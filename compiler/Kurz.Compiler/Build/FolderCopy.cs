namespace Kurz.Compiler.Build;

/// <summary> Y21: the copies of the command's folder in which <c>kurz test --mutate</c> runs a changed program, one for each job, so that a relative path of the program
/// reaches a copy; a path from the root, or one that climbs out of the folder, reaches what it names. <see cref="Of"/> reads the folder into a first copy, which nothing runs
/// in, and <see cref="Fresh"/> puts a job's copy back to it, so that what one changed program did to its files fails no test of another. Assumed, each: the copies stand in
/// the run's place, which goes with the run; left out are <c>.git</c>, a folder or a worktree's file, a folder whose <c>CACHEDIR.TAG</c> marks it as a cache, as cargo marks
/// <c>target</c>, and the folder of the places itself; a link that stays in the folder is a link in the copy, and one that leads out of it is left out and named (<see
/// cref="Out"/>), since a write through it would reach the person's file; a file of no bytes is made and not read, so that a pipe, which .NET shows as one, holds nothing up.
/// </summary>
internal sealed class FolderCopy
{
    private const string Tag = "Signature: 8a477f597d28d172789f06886806bc55";

    private static readonly StringComparison Paths = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private readonly string first;
    private readonly List<string> outside = [];

    private FolderCopy(string first) => this.first = first;

    /// <summary>The links that lead out of the folder, by their paths in it, in the order of their names; no copy holds them.</summary>
    public IReadOnlyList<string> Out => outside;

    /// <summary>
    /// Copies <paramref name="folder"/> into <paramref name="place"/>, without <paramref name="places"/>, the folder every place stands in.
    /// Throws <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> where a file cannot be read or the disk is full.
    /// </summary>
    public static FolderCopy Of(string folder, string place, string places)
    {
        var made = new FolderCopy(Path.Combine(place, "copy"));
        var root = Path.GetFullPath(folder);
        made.Copy(new DirectoryInfo(root), made.first, root, Path.TrimEndingDirectorySeparator(Path.GetFullPath(places)));
        made.outside.Sort(StringComparer.Ordinal);
        return made;
    }

    /// <summary>The copy of one job, as the first copy holds it: made where it is not there, and put back where a run changed it.</summary>
    public string Fresh(int job)
    {
        var copy = $"{first}-{job}";
        try
        {
            Restore(new DirectoryInfo(first), new DirectoryInfo(copy));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // what a program left cannot be put back name by name, a folder it closed among it: the whole copy is made again
            Place.Remove(copy);
            if (Directory.Exists(copy))
            {
                throw;
            }

            Restore(new DirectoryInfo(first), new DirectoryInfo(copy));
        }

        return copy;
    }

    /// <summary>Ends what the run is at with <see cref="OperationCanceledException"/> where a signal ended the run (<see cref="Processes.Signalled"/>).</summary>
    internal static void Go()
    {
        if (Processes.Signalled != 0)
        {
            throw new OperationCanceledException();
        }
    }

    private void Copy(DirectoryInfo from, string to, string root, string places)
    {
        Directory.CreateDirectory(to);
        foreach (var entry in from.EnumerateFileSystemInfos("*", Every))
        {
            Go();
            var target = Path.Combine(to, entry.Name);
            if (entry.Name.Equals(".git", Paths))
            {
                continue; // a worktree's is a file that names its repository, which git started in the copy would act on
            }

            if (entry.LinkTarget is { } link)
            {
                if (Inside(from.FullName, link, root) is { } kept)
                {
                    Link(entry, target, kept);
                }
                else
                {
                    outside.Add(Path.GetRelativePath(root, entry.FullName).Replace('\\', '/'));
                }
            }
            else if (entry is DirectoryInfo directory)
            {
                if (!entry.FullName.Equals(places, Paths) && !Cache(directory))
                {
                    Copy(directory, target, root, places);
                }
            }
            else
            {
                Put((FileInfo)entry, target);
            }
        }

        Mode(from, to);
    }

    private static readonly EnumerationOptions Every = new() { AttributesToSkip = 0, IgnoreInaccessible = false, RecurseSubdirectories = false };

    /// <summary>Makes <paramref name="copy"/> hold what <paramref name="from"/> holds: what is not there goes, and what is missing or changed is copied.</summary>
    private static void Restore(DirectoryInfo from, DirectoryInfo copy)
    {
        copy.Create();
        if (!OperatingSystem.IsWindows())
        {
            copy.UnixFileMode |= UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute; // its own mode comes last
        }

        var there = copy.EnumerateFileSystemInfos("*", Every).ToDictionary(e => e.Name, StringComparer.Ordinal);
        var entries = from.GetFileSystemInfos("*", Every);
        foreach (var name in there.Keys.Except(entries.Select(e => e.Name), StringComparer.Ordinal).ToList())
        {
            there.Remove(name, out var left);
            Delete(left!); // before the entries come back: on Windows one whose name changed in case alone stands under the path of its entry
        }

        foreach (var entry in entries)
        {
            Go();
            var target = Path.Combine(copy.FullName, entry.Name);
            there.TryGetValue(entry.Name, out var old);
            if (old is not null && (old.LinkTarget != entry.LinkTarget || old is DirectoryInfo != entry is DirectoryInfo))
            {
                Delete(old);
                old = null;
            }

            if (entry.LinkTarget is { } link)
            {
                if (old is null)
                {
                    Link(entry, target, link);
                }
            }
            else if (entry is DirectoryInfo directory)
            {
                Restore(directory, new DirectoryInfo(target));
            }
            else if (entry is FileInfo file && !(old is FileInfo same && same.Length == file.Length && same.LastWriteTimeUtc == file.LastWriteTimeUtc && Same(file, same)))
            {
                if (old is not null)
                {
                    Delete(old);
                }

                Put(file, target);
            }
        }

        Mode(from, copy.FullName);
    }

    /// <summary>Copies a file with its times and its mode; one of no bytes is made, since a pipe or a socket shows as one and an open of it waits.</summary>
    private static void Put(FileInfo file, string target)
    {
        if (file.Length > 0)
        {
            file.CopyTo(target);
        }
        else
        {
            File.WriteAllBytes(target, []);
            Mode(file, target);
        }

        File.SetLastWriteTimeUtc(target, file.LastWriteTimeUtc);
    }

    private static void Delete(FileSystemInfo entry)
    {
        if (entry is DirectoryInfo directory && entry.LinkTarget is null)
        {
            directory.Delete(recursive: true); // removes a link inside and not what it leads to
        }
        else
        {
            entry.Delete();
        }
    }

    private static void Link(FileSystemInfo entry, string target, string to)
    {
        if (entry is DirectoryInfo)
        {
            Directory.CreateSymbolicLink(target, to);
        }
        else
        {
            File.CreateSymbolicLink(target, to);
        }
    }

    /// <summary>What a link that stays in the folder leads to, relative to the link's own folder, so that it stays in the copy; null for one that leads out.</summary>
    private static string? Inside(string holder, string link, string root)
    {
        var full = Path.GetFullPath(link, holder);
        return full.Equals(root, Paths) || full.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, Paths) ? Path.GetRelativePath(holder, full) : null;
    }

    private static bool Cache(DirectoryInfo directory)
    {
        var tag = new FileInfo(Path.Combine(directory.FullName, "CACHEDIR.TAG"));
        if (!tag.Exists || tag.Length < Tag.Length)
        {
            return false;
        }

        using var read = tag.OpenText();
        var start = new char[Tag.Length];
        return read.ReadBlock(start) == Tag.Length && start.AsSpan().SequenceEqual(Tag);
    }

    private static bool Same(FileInfo one, FileInfo two) => OperatingSystem.IsWindows() || one.UnixFileMode == two.UnixFileMode;

    private static void Mode(FileSystemInfo from, string to)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(to, from.UnixFileMode);
        }
    }
}
