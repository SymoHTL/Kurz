using Kurz.Compiler.Build;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// The places of <c>kurz run</c> and <c>kurz exec</c> (design record, section 2), each under a directory of the test's own: where
/// the directory of the places is, what a place is made of and who may read it, which places a start removes and which it leaves
/// alone, that no child inherits the lock file, and that a removal that fails is passed over.
/// </summary>
public sealed class PlaceTests : IDisposable
{
    private static readonly UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    private readonly string root = Directory.CreateTempSubdirectory("kurz-place-").FullName;

    public void Dispose() => Directory.Delete(root, recursive: true);

    private string Places => Path.Combine(root, "kurz");

    [Fact]
    public void The_directory_of_the_places_is_kurz_in_the_cache_directory_rusts_dirs_names()
    {
        // as Rust's `dirs`: XDG_CACHE_HOME where it is absolute, else .cache under the home; LocalAppData on Windows
        var cache = Path.Combine(root, "cache");
        var home = Path.Combine(root, "home");
        var local = Path.Combine(root, "local");
        Assert.Equal(Path.Combine(cache, "kurz"), Place.Root(false, cache, home, local));
        Assert.Equal(Path.Combine(home, ".cache", "kurz"), Place.Root(false, "cache", home, local)); // a relative path is passed over
        Assert.Equal(Path.Combine(home, ".cache", "kurz"), Place.Root(false, "", home, local));
        Assert.Equal(Path.Combine(home, ".cache", "kurz"), Place.Root(false, null, home, local));
        Assert.Null(Place.Root(false, "cache", "", local)); // no home, and LocalAppData is not Linux's
        Assert.Equal(Path.Combine(local, "kurz"), Place.Root(true, cache, home, local)); // the variables are not Windows'
        Assert.Null(Place.Root(true, cache, home, ""));
    }

    [Fact]
    public void A_place_is_a_directory_of_its_own_with_its_marked_lock_file_held_and_the_user_alone_reads_it()
    {
        string directory;
        using (var place = Place.Make(Places))
        {
            directory = place.Directory;
            Assert.Equal(Places, Path.GetDirectoryName(directory));
            Assert.Matches("^place-[0-9a-f]{32}$", Path.GetFileName(directory));
            var lockFile = Path.Combine(directory, Place.LockName);
            Assert.Equal([lockFile], Directory.EnumerateFileSystemEntries(directory));
            if (!OperatingSystem.IsWindows())
            {
                // .NET opens a file with a lock of its own, which the held lock refuses; Windows refuses another handle the locked byte
                Assert.Equal((0, "kurz place 1\n", ""), Processes.Capture("cat", [lockFile], null, TimeSpan.FromMinutes(1)));

                // open to its owner alone, 0700
                Assert.Equal((OwnerOnly, OwnerOnly, UnixFileMode.UserRead | UnixFileMode.UserWrite), (File.GetUnixFileMode(Places), File.GetUnixFileMode(directory), File.GetUnixFileMode(lockFile)));
            }

            Place.RemoveLeft(Places); // the lock is held: a start leaves the place alone
            Assert.True(Directory.Exists(directory));
            File.WriteAllText(Path.Combine(directory, "program"), "");
            Directory.CreateDirectory(Path.Combine(directory, "work", "deeper"));
        }

        Assert.False(Directory.Exists(directory), "the place stayed after its run");
        Assert.True(Directory.Exists(Places));
    }

    [Fact]
    public void A_start_removes_the_places_whose_lock_it_takes_and_whose_lock_file_holds_the_mark_and_no_other()
    {
        var left = Make("place-left", Place.Mark);
        File.WriteAllText(Path.Combine(left, "program"), "");
        Directory.CreateDirectory(Path.Combine(left, "work"));
        File.WriteAllText(Path.Combine(left, "work", "program.ll"), "");
        var outside = Path.Combine(root, "outside");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "kept"), "");
        var linked = Path.Combine(root, "linked");
        Directory.CreateDirectory(linked);
        File.WriteAllText(Path.Combine(linked, Place.LockName), Place.Mark);
        File.WriteAllText(Path.Combine(linked, "kept"), "");
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(Path.Combine(left, "link"), outside); // a link is removed, never followed
            Directory.CreateSymbolicLink(Path.Combine(Places, "place-link"), linked); // a link among the places is never followed either
        }

        var empty = Make("place-empty", "");
        var unmarked = Make("place-other", "kurz place 2\n");
        var longer = Make("place-longer", Place.Mark + "x");
        var other = Make("other", Place.Mark);
        var noLock = Path.Combine(Places, "place-nolock");
        Directory.CreateDirectory(noLock);
        File.WriteAllText(Path.Combine(noLock, "program"), "");
        var file = Path.Combine(Places, "place-file");
        File.WriteAllText(file, Place.Mark);
        using var held = Place.Make(Places);

        Place.RemoveLeft(Places);

        Assert.False(Directory.Exists(left), "a left place stayed");
        Assert.True(File.Exists(Path.Combine(outside, "kept")));
        Assert.True(File.Exists(Path.Combine(linked, "kept")), "a link among the places was followed");
        Assert.All([empty, unmarked, longer, other, noLock, held.Directory], d => Assert.True(Directory.Exists(d), $"{d} was removed"));
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void On_linux_no_child_inherits_the_lock_file()
    {
        if (!OperatingSystem.IsLinux())
        {
            return; // a child's handles are read from /proc: nothing checks it on Windows
        }

        using var place = Place.Make(Places);
        var lockFile = Path.Combine(place.Directory, Place.LockName);
        var (code, output, error) = Processes.Capture("/bin/sh", ["-c", "ls -l /proc/self/fd"], null, TimeSpan.FromMinutes(1));
        Assert.Equal((0, ""), (code, error));
        Assert.DoesNotContain(lockFile, output, StringComparison.Ordinal);
        var control = Processes.Capture("/bin/sh", ["-c", "exec 3<\"$0\"; ls -l /proc/self/fd", lockFile], null, TimeSpan.FromMinutes(1));
        Assert.Contains(lockFile, control.Output, StringComparison.Ordinal); // what an inherited file looks like in that list
    }

    [Fact]
    public void A_removal_that_fails_is_passed_over_and_the_next_start_removes_the_place()
    {
        // a start removes a left place without a word
        var place = Place.Make(Places);
        var program = Path.Combine(place.Directory, "program");
        File.WriteAllText(program, "");
        var work = Path.Combine(place.Directory, "work");
        Directory.CreateDirectory(work);
        if (OperatingSystem.IsWindows())
        {
            using (new FileStream(program, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                place.Dispose(); // the program's file is open without delete sharing, as a program that outlives its command holds it
            }
        }
        else
        {
            // a path longer than the system takes in one call (4096 bytes on Linux), made of two trees of 3000 bytes, one moved under
            // the other: the removal leaves such a path, as a call on the whole path fails there, which no permission makes it do for a
            // root user, and a shell's rm, which walks the tree, removes it
            const string deep = "cd \"$0\" && n=$(printf '%0200d' 0) && p=$n && i=1 && while [ $i -lt 15 ]; do p=$p/$n; i=$((i+1)); done && mkdir -p a/$p b/$p && touch b/$p/file && mv b a/$p/b";
            Assert.Equal(0, Processes.Capture("/bin/sh", ["-c", deep, work], null, TimeSpan.FromMinutes(1)).Code);
            place.Dispose();
            Assert.True(Directory.Exists(work), "the removal did not fail");
            Assert.Equal(0, Processes.Capture("/bin/sh", ["-c", "rm -r \"$0\"/*", work], null, TimeSpan.FromMinutes(1)).Code);
        }

        Assert.Equal("kurz place 1\n", File.ReadAllText(Path.Combine(place.Directory, Place.LockName))); // the removal failed, the lock file last
        Place.RemoveLeft(Places);
        Assert.False(Directory.Exists(place.Directory));
    }

    [Fact]
    public void On_windows_what_is_read_only_goes_with_its_place_and_what_a_link_leads_to_stays_so()
    {
        if (!OperatingSystem.IsWindows())
        {
            return; // the attribute stops a removal on Windows alone
        }

        var outside = Path.Combine(root, "outside");
        var kept = Path.Combine(outside, "kept");
        Directory.CreateDirectory(outside);
        File.WriteAllText(kept, "");
        var place = Place.Make(Places);
        var folder = Path.Combine(place.Directory, "folder");
        var file = Path.Combine(folder, "file");
        var link = Path.Combine(folder, "link");
        var held = Path.Combine(place.Directory, "held");
        Directory.CreateDirectory(folder);
        File.WriteAllText(file, "");
        File.WriteAllText(held, "");
        Assert.Equal(0, Processes.Capture("cmd", ["/d", "/c", "mklink", "/J", link, outside], null, TimeSpan.FromMinutes(1)).Code); // a junction, which takes no right
        File.SetAttributes(file, FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System);
        foreach (var path in new[] { kept, link, folder, held })
        {
            File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.ReadOnly);
        }

        try
        {
            using (new FileStream(held, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                place.Dispose(); // a file another program holds stays with the lock file, and all else goes
            }

            Assert.Equal([held, Path.Combine(place.Directory, Place.LockName)], Directory.EnumerateFileSystemEntries(place.Directory).Order(StringComparer.Ordinal));
            Place.RemoveLeft(Places);
            Assert.False(Directory.Exists(place.Directory));
            Assert.True(File.GetAttributes(kept).HasFlag(FileAttributes.ReadOnly), "a link was followed");
        }
        finally
        {
            File.SetAttributes(kept, FileAttributes.Normal);
        }
    }

    [Fact]
    public void On_linux_a_name_that_is_no_utf_8_goes_with_its_place_and_a_link_is_not_followed()
    {
        if (!OperatingSystem.IsLinux())
        {
            return; // a name on Windows is UTF-16, which .NET reads as it is
        }

        // knowledge/dotnet-cannot-remove-a-name-that-is-not-utf-8.md: .NET's own removal leaves such a name, a file's, a link's or a directory's
        var outside = Path.Combine(root, "outside");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "kept"), "");
        var place = Place.Make(Places);
        const string names = "b=$(printf '\\377') && touch \"$0/$b\" && mkdir \"$0/d$b\" && touch \"$0/d$b/in$b\" && ln -s \"$1\" \"$0/l$b\" && ln -s \"$1\" \"$0/d$b/l\"";
        Assert.Equal(0, Processes.Capture("/bin/sh", ["-c", names, place.Directory, outside], null, TimeSpan.FromMinutes(1)).Code);
        Assert.Equal(4, Directory.EnumerateFileSystemEntries(place.Directory).Count()); // the lock file and the three names
        place.Dispose();
        Assert.False(Directory.Exists(place.Directory), "the place stayed");
        Assert.True(File.Exists(Path.Combine(outside, "kept")), "a link in the place was followed");
    }

    [Fact]
    public void On_linux_a_directory_swapped_for_a_link_while_its_place_is_removed_is_not_followed()
    {
        if (!OperatingSystem.IsLinux())
        {
            return; // the walk by descriptors is Linux's
        }

        // a program that outlives its command swaps a directory of its place for a link between the refused unlink of its name and the
        // open of it as a directory: the removal opens it in its parent with O_NOFOLLOW, and leaves the link and what it names
        var outside = Path.Combine(root, "outside");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "kept"), "");
        using var place = Place.Make(Places);
        var inner = Path.Combine(place.Directory, "work", "inner");
        Directory.CreateDirectory(inner);
        File.WriteAllText(Path.Combine(inner, "program"), "");
        var swapped = 0;
        Place.Remove(place.Directory, name =>
        {
            if (name == "inner")
            {
                Directory.Move(inner, Path.Combine(root, "moved"));
                Directory.CreateSymbolicLink(inner, outside);
                swapped++;
            }
        });
        Assert.Equal(1, swapped);
        Assert.True(File.Exists(Path.Combine(outside, "kept")), "a link put in place of a directory during the removal was followed");
        Assert.True(File.Exists(Path.Combine(place.Directory, Place.LockName)), "the removal that left the link took the lock file");
    }

    [Theory]
    [InlineData("555")]
    [InlineData("000")]
    public void On_linux_a_directory_whose_permissions_let_nobody_remove_what_is_in_it_goes_with_its_place(string mode)
    {
        if (!OperatingSystem.IsLinux())
        {
            return; // the walk by descriptors is Linux's
        }

        // root removes such a directory whatever its permissions are, so the mode that the directory has once the walk is in it is read too; a
        // file with a second name outside, and a directory that a link names, put there in place of another during the walk, keep theirs
        var outside = Path.Combine(root, "outside");
        var place = Place.Make(Places);
        const string made = "mkdir -p \"$0/closed/inner\" \"$0/closed/swapped\" \"$1\" && touch \"$1/kept\" && ln \"$1/kept\" \"$0/closed/inner/second\" && chmod 440 \"$1/kept\" && chmod $2 \"$0/closed/inner\" \"$0/closed\" && chmod 511 \"$1\"";
        Assert.Equal(0, Processes.Capture("/bin/sh", ["-c", made, place.Directory, outside, mode], null, TimeSpan.FromMinutes(1)).Code);
        var closed = Path.Combine(place.Directory, "closed");
        var seen = new List<UnixFileMode>();
        Place.Remove(place.Directory, name =>
        {
            if (name is "inner" or "swapped")
            {
                seen.Add(OperatingSystem.IsWindows() ? UnixFileMode.None : File.GetUnixFileMode(closed));
            }

            if (name == "swapped")
            {
                Directory.Delete(Path.Combine(closed, name));
                Directory.CreateSymbolicLink(Path.Combine(closed, name), outside);
            }
        });
        const UnixFileMode Owner = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        Assert.Equal([Owner, Owner], seen);
        Assert.Equal([Path.Combine(closed, "swapped")], Directory.EnumerateFileSystemEntries(closed)); // the link alone, which the walk met as a directory
        Assert.Equal(Owner | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute, File.GetUnixFileMode(outside) | UnixFileMode.UserWrite);
        Assert.False(File.GetUnixFileMode(outside).HasFlag(UnixFileMode.UserWrite), "the directory a link names was given to its owner");
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.GroupRead, File.GetUnixFileMode(Path.Combine(outside, "kept")));
        place.Dispose();
        Assert.False(Directory.Exists(place.Directory), "the place stayed");
        File.SetUnixFileMode(outside, Owner);
    }

    /// <summary>A directory of the given name under the places, with a lock file of the text given, as a run cut short leaves one.</summary>
    private string Make(string name, string lockText)
    {
        var directory = Path.Combine(Places, name);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, Place.LockName), lockText);
        return directory;
    }
}
