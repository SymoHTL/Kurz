using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// The decisions on <c>Directory.Watch</c> (S40; design record, section 12) that no corpus case pins, since they hang on Linux's calls, on its
/// settings or on time: a folder with another name is watched on; what went with the folder itself is told, or said to be more than is told; a name that is no UTF-8 is told as <c>Missed</c>; so are the changes the system
/// lost, after which every folder is looked at anew; a watch the system refuses is a failure of the wait that loses no change; a folder that
/// changes without a pause gives an answer all the same; a watcher that nobody holds gives its descriptors back; and a link inside is not
/// followed, while a folder that comes, goes or comes again under its name is. On Linux each program runs under the runtime of this machine and
/// under the fenced allocator of <see cref="ListTests.Fenced"/>, but for those with a runtime of their own and the one whose error line is read; on Windows it runs once where neither
/// a call nor a setting of Linux stands in it, and is read alone where one does.
/// </summary>
public sealed class DirectoryWatchTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private static readonly Target[] OnLinux = [Target.Linux];

    private static readonly Target[] OnWindows = [Target.Windows];

    private static readonly Target[] OnBoth = [Target.Linux, Target.Windows];

    /// <summary>The program built for this machine, where it is one of <paramref name="systems"/>, prints <paramref name="lines"/> under each of <paramref name="runtimes"/>.</summary>
    private void Ran(Target[] systems, string text, string name, string[] lines, params CheckedRuntime[] runtimes)
    {
        foreach (var (runtime, at) in (runtimes.Length == 0 ? [toolchain.Runtime, ListTests.Fenced] : runtimes).Select((r, i) => (r, i)))
        {
            if (Builder.HostTarget == Target.Windows && at > 0)
            {
                return;
            }

            var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], runtime, testBuild: true);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            if (!systems.Contains(Builder.HostTarget!.Value))
            {
                return;
            }

            var run = Toolchain.Run(toolchain.Build(compilation.Program, $"{name}-{at}"));
            Assert.Equal(lines, run.Output);
            Assert.Equal((0, ""), (run.Code, run.Error));
        }
    }

    [Fact]
    public void A_folder_that_gets_another_name_is_watched_on_and_once_it_is_deleted_each_wait_fails() => Ran(OnBoth, """
        void | IoError Moves() {
            Directory.Create("moved/in")
            watcher = Directory.Watch("moved", quiet: 250ms)
            File.Rename("moved", "other")
            File.WriteAll("other/in/a.md", "1".Bytes)
            Directory.Create("other/new")
            print(watcher.WaitForChange())
            File.WriteAll("other/new/b.md", "1".Bytes)
            print(watcher.WaitForChange())
            File.Delete("other/new/b.md")
            File.Delete("other/in/a.md")
            Directory.Delete("other/new")
            Directory.Delete("other/in")
            print(watcher.WaitForChange())
            Directory.Delete("other")
            for i in 0..1 {
                match watcher.WaitForChange() {
                    DirectoryChange change => print(change)
                    IoError e => print(e)
                }
            }
        }

        Moves() else {
            IoError e => print(e)
        }

        """, "watch-moved", ["DirectoryChange { Names = [in/a.md, new], Missed = false }", "DirectoryChange { Names = [new/b.md], Missed = false }",
            "DirectoryChange { Names = [in, in/a.md, new, new/b.md], Missed = false }", "not found: moved", "not found: moved"]);

    /// <summary>S40: the answer before the failure tells on Linux all that went with the folder, and says on Windows, which lets go of it, that there was more.</summary>
    [Fact]
    public void A_folder_deleted_with_all_that_stood_in_it_gives_an_answer_before_the_wait_fails()
    {
        const string Program = """
            void | IoError Goes() {
                Directory.Create("goes/in")
                watcher = Directory.Watch("goes", quiet: 250ms)
                File.WriteAll("goes/a.md", "1".Bytes)
                File.Delete("goes/a.md")
                Directory.Delete("goes/in")
                Directory.Delete("goes")
                change = watcher.WaitForChange()
                print(change.Missed ? "more than {change.Names.Count > 0}" : string.Join(" ", change.Names))
                watcher.WaitForChange()
            }

            Goes() else {
                IoError e => print(e)
            }

            """;
        Ran(OnLinux, Program, "watch-goes", ["a.md in", "not found: goes"]);
        Ran(OnWindows, Program, "watch-goes", ["more than true", "not found: goes"]);
    }
    [Fact]
    public void A_name_that_is_no_utf_8_is_told_as_missed_and_one_that_stood_there_before_is_not() => Ran(OnLinux, """
        void | IoError | ExitError Odd() {
            Directory.Create("odd")
            Command.New("sh").Args(["-c", "printf 1 > \"$(printf 'odd/\\377')\""]).Status()
            watcher = Directory.Watch("odd", quiet: 250ms)
            File.WriteAll("odd/a.md", "1".Bytes)
            print(watcher.WaitForChange())
            Command.New("sh").Args(["-c", "mkdir \"$(printf 'odd/\\376')\""]).Status()
            File.WriteAll("odd/b.md", "1".Bytes)
            print(watcher.WaitForChange())

            // a folder that comes with such a name in it
            Command.New("sh").Args(["-c", "mkdir come && printf 1 > \"$(printf 'come/\\375')\" && mv come odd/come"]).Status()
            print(watcher.WaitForChange())
            File.WriteAll("odd/b.md", "2".Bytes)
            print(watcher.WaitForChange())
            Command.New("rm").Args(["-r", "odd"]).Status()
        }

        Odd() else {
            IoError e => print(e)
            ExitError e => print(e.Program)
        }

        """, "watch-odd", ["DirectoryChange { Names = [a.md], Missed = false }", "DirectoryChange { Names = [b.md], Missed = true }",
            "DirectoryChange { Names = [come], Missed = true }", "DirectoryChange { Names = [b.md], Missed = false }"]);

    [Fact]
    public void After_changes_the_system_lost_an_answer_says_so_and_a_folder_that_came_among_them_is_watched() => Ran(OnLinux, """
        void | IoError Lost(int most) {
            Directory.Create("lost/old")
            watcher = Directory.Watch("lost", quiet: 300ms) // so that an answer has six seconds to read all that the system kept
            for i in 0..<most / 2 + 10 {
                Directory.Create("lost/a")
                Directory.Delete("lost/a")
            }

            // nobody tells of these two any more
            Directory.Create("lost/late")
            Directory.Delete("lost/old")
            first = watcher.WaitForChange()
            print("{first.Missed} {first.Names}")
            File.WriteAll("lost/late/b.md", "1".Bytes)
            print(watcher.WaitForChange())
            File.Delete("lost/late/b.md")
            Directory.Delete("lost/late")
            Directory.Delete("lost")
        }

        kept = string.FromUtf8Lossy(File.ReadAll("/proc/sys/fs/inotify/max_queued_events") else {
            IoError => "0".Bytes
        }).Trim()
        Lost(int.Parse(kept) else { ParseError => 0 }) else {
            IoError e => print(e)
        }

        """, "watch-lost", ["true [a]", "DirectoryChange { Names = [late/b.md], Missed = false }"]);

    /// <summary>The same on Windows, which keeps the changes between two reads in a room of the watch's size: 8000 with a long name are more.</summary>
    [Fact]
    public void After_changes_Windows_lost_an_answer_says_so_and_a_folder_that_came_among_them_is_watched() => Ran(OnWindows, """
        void | IoError Lost() {
            Directory.Create("lost/old")
            watcher = Directory.Watch("lost", quiet: 300ms)
            for i in 0..<4000 {
                Directory.Create("lost/a folder whose name fills what the system keeps of the changes")
                Directory.Delete("lost/a folder whose name fills what the system keeps of the changes")
            }

            // nobody tells of these two any more
            Directory.Create("lost/late")
            Directory.Delete("lost/old")
            print(watcher.WaitForChange().Missed)
            File.WriteAll("lost/late/b.md", "1".Bytes)
            print(watcher.WaitForChange())
            File.Delete("lost/late/b.md")
            Directory.Delete("lost/late")
            Directory.Delete("lost")
        }

        Lost() else {
            IoError e => print(e)
        }

        """, "watch-lost-windows", ["true", "DirectoryChange { Names = [late/b.md], Missed = false }"]);

    [Fact]
    public void Where_the_account_has_no_watch_left_the_watch_or_the_wait_fails_and_the_wait_after_it_goes_on() => Ran(OnLinux, """
        void Said(DirectoryWatcher | IoError given) {
            match given {
                DirectoryWatcher => print("watched")
                IoError e => print("{e} {e.Kind} {e.Code}")
            }
        }

        void Waited(DirectoryWatcher watcher) {
            match watcher.WaitForChange() {
                DirectoryChange change => print(change)
                IoError e => print(e)
            }
        }

        void | IoError Few() {
            Directory.Create("few")
            File.WriteAll("refused", "1".Bytes)
            Said(Directory.Watch("few"))
            File.Delete("refused")
            watcher = Directory.Watch("few", quiet: 250ms)
            File.WriteAll("refused", "1".Bytes)
            Directory.Create("few/new")
            File.WriteAll("few/new/a.md", "1".Bytes)
            Waited(watcher)
            Waited(watcher)
            File.Delete("refused")
            Waited(watcher)
            File.WriteAll("few/new/b.md", "1".Bytes)
            Waited(watcher)
            File.Delete("few/new/a.md")
            File.Delete("few/new/b.md")
            Directory.Delete("few/new")
            Directory.Delete("few")
        }

        Few() else {
            IoError e => print(e)
        }

        """, "watch-few", ["too many watches: few TooManyWatches 28", "too many watches: few", "too many watches: few",
            "DirectoryChange { Names = [new], Missed = true }", "DirectoryChange { Names = [new/b.md], Missed = false }"],
        ListTests.Edited(("runtime/linux/linux.kz", // the system refuses a watch while a file `refused` stands there
            "        mut long result = long(inotify_add_watch(fd, text, mask))\n        if result < 0 {\n",
            "        int refused = open(\"refused\\0\".Pointer, 0)\n        mut long result = refused >= 0 ? -28 : long(inotify_add_watch(fd, text, mask))\n"
            + "        if refused >= 0 {\n            close(refused)\n        } else if result < 0 {\n")));

    [Fact]
    public void A_folder_that_changes_without_a_pause_gives_an_answer_all_the_same() => Ran(OnBoth, """
        actor Writer {
            pub void Writes() {
                for i in 0..<700 {
                    File.WriteAll("busy/a.md", "{i}".Bytes) else {
                        IoError e => print(e)
                    }

                    Environment.Sleep(10ms)
                }
            }
        }

        void | IoError Busy() {
            Directory.Create("busy")
            watcher = Directory.Watch("busy", quiet: 1s)
            writer = spawn Writer()
            send writer.Writes()
            start = instant.Now
            print("{watcher.WaitForChange()} {start.Elapsed < 5s}")
        }

        Busy() else {
            IoError e => print(e)
        }

        """, "watch-busy", ["DirectoryChange { Names = [a.md], Missed = false } true"],
        ListTests.Edited(("std/std.kz", "calm * 20", "calm * 2"))); // a second of quiet, which no loaded machine keeps, and two seconds at most

    /// <summary>
    /// U13: the end of an actor ends its wait, and no line after it runs, so that what the wait holds there is lost. The program counts the memory mapped
    /// before and after 150 actors whose supervisor ends while they wait, three times; 64 KiB for each would be 9,600 KiB each time. It runs on Linux alone, which tells
    /// the count, and not under the fenced allocator, which gives no address a second time.
    /// </summary>
    [Fact]
    public void An_actor_that_ends_while_it_waits_for_a_change_leaves_no_memory_behind() => Ran(OnLinux, """
        actor Watcher {
            pub void Look() {
                w = Directory.Watch("ended") else {
                    IoError e => {
                        print(e)
                        return
                    }
                }

                match w.WaitForChange() {
                    DirectoryChange change => print(change)
                    IoError e => print(e)
                }
            }
        }

        int | IoError | InvalidUtf8 | ParseError Mapped() {
            for line in File.ReadAllLines("/proc/self/status") {
                if line.StartsWith("VmSize:") {
                    return int.Parse(line.Replace("VmSize:", "").Replace("kB", "").Trim())
                }
            }

            return 0
        }

        void Ends(int count) {
            for i in 1..count {
                attempt {
                    one = spawn Watcher()
                    send one.Look()
                    Environment.Sleep(3ms)
                } else {
                    Crashed c => print(c)
                }
            }
        }

        void | IoError | InvalidUtf8 | ParseError Counts() {
            Directory.Create("ended")
            Ends(50)
            mut more = int.MaxValue
            for i in 1..3 {
                before = Mapped()
                Ends(150)
                now = Mapped() - before
                more = now < more ? now : more // a thread that starts late maps its stack once
            }

            print(more < 2400 ? "no memory" : "{more} KiB more")
            Directory.Delete("ended")
        }

        Counts() else {
            IoError e => print(e)
            InvalidUtf8 => print("no text")
            ParseError => print("no count")
        }

        """, "watch-ended", ["no memory"], toolchain.Runtime);

    /// <summary>The wait stands in a class of std/std.kz, whose line the error names, and the trace, which a program on Windows has none of, names the program's call behind it.</summary>
    [Fact]
    public void A_wait_that_its_deadline_cuts_names_the_line_in_the_library_and_the_program_s_call_in_the_trace()
    {
        var compilation = Builder.Compile(SourceText.FromString("program.kz", """
            void | IoError Pages() {
                Directory.Create("cut")
                within 50ms {
                    watcher = Directory.Watch("cut")
                    print(watcher.WaitForChange())
                }
            }

            Pages() else {
                IoError e => print(e)
            }

            """), [], toolchain.Runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, "watch-cut");
        var (code, output, error) = Processes.Capture(executable, [], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30), new Dictionary<string, string?> { ["KURZ_TRACE"] = "1" });
        var lines = Toolchain.Lines(error);
        Assert.Equal((1, "", Builder.HostTarget == Target.Windows ? 1 : 4), (code, output, lines.Count));
        Assert.StartsWith("error: call-timeout at std/std.kz:", lines[0], StringComparison.Ordinal);
        if (lines.Count == 1)
        {
            return;
        }

        Assert.StartsWith("  at DirectoryWatcher.WaitForChange in std/std.kz:", lines[1], StringComparison.Ordinal);
        Assert.Equal(["  at Pages in program.kz:5", "  at main in program.kz:9"], lines.Skip(2));
    }

    [Fact]
    public void A_watcher_gives_its_descriptors_back_with_close_and_without_and_a_closed_one_fails() => Ran(OnLinux, """
        int Open() => (Directory.List("/proc/self/fd") else { IoError => List<string>() }).Count

        void | IoError Many() {
            Directory.Create("many/in")
            before = Open()
            for i in 0..<300 {
                watcher = Directory.Watch("many", quiet: 0ms)
                File.WriteAll("many/in/a.md", "{i}".Bytes)
                if watcher.WaitForChange().Names.Count != 1 {
                    print("other names")
                }

                if i % 2 == 0 {
                    watcher.Close()
                }
            }

            print(Open() - before)
            closed = Directory.Watch("many")
            closed.Close()
            match closed.WaitForChange() {
                DirectoryChange change => print(change)
                IoError e => print(e)
            }
            closed.Close() else {
                IoError e => print(e)
            }
            File.Delete("many/in/a.md")
            Directory.Delete("many/in")
            Directory.Delete("many")
        }

        Many() else {
            IoError e => print(e)
        }

        """, "watch-many", ["0", "other (os error 9): many", "other (os error 9): many"]);

    [Fact]
    public void A_link_inside_is_not_followed_and_a_folder_that_comes_goes_or_comes_again_is_watched_as_it_stands() => Ran(OnBoth, """
        void | IoError Links() {
            Directory.Create("links/root/a")
            Directory.Create("links/out/b")
            Directory.CreateSymbolicLink("links/root/l", "../out")
            Directory.CreateSymbolicLink("links/to", "root")
            watcher = Directory.Watch("links/to", quiet: 250ms)
            File.WriteAll("links/out/x", "1".Bytes)
            File.WriteAll("links/root/z", "1".Bytes)
            print(watcher.WaitForChange().Names)

            // a folder moved in tells what is in it, and one moved out is watched no more
            File.WriteAll("links/out/b/c", "1".Bytes)
            File.Rename("links/out/b", "links/root/b")
            File.Rename("links/root/a", "links/out/a")
            File.WriteAll("links/out/a/y", "1".Bytes)
            print(watcher.WaitForChange().Names)
            File.WriteAll("links/root/b/d", "1".Bytes)
            File.WriteAll("links/out/a/y", "2".Bytes)
            print(watcher.WaitForChange().Names)

            // a folder deleted and made again under its name is another one
            File.Delete("links/root/b/c")
            File.Delete("links/root/b/d")
            Directory.Delete("links/root/b")
            Directory.Create("links/root/b/e")
            print(watcher.WaitForChange().Names)
            File.WriteAll("links/root/b/e/f", "1".Bytes)
            print(watcher.WaitForChange().Names)
            for path in ["links/root/b/e/f", "links/root/z", "links/out/x", "links/out/a/y", "links/root/l", "links/to"] {
                File.Delete(path)
            }

            for path in ["links/root/b/e", "links/root/b", "links/root", "links/out/a", "links/out", "links"] {
                Directory.Delete(path)
            }
        }

        Links() else {
            IoError e => print(e)
        }

        """, "watch-links", ["[z]", "[a, b, b/c]", "[b/d]", "[b, b/c, b/d, b/e]", "[b/e/f]"]);

    [Fact]
    public void A_build_for_each_system_watches_by_that_system_s_calls_alone()
    {
        // S40 (issue K1363): `inotify` on Linux and `ReadDirectoryChangesW` on Windows, whose calls the corpus's cases make on each system
        const string text = "w = Directory.Watch(\"a\") else {\n    IoError e => return\n}\nprint(w.WaitForChange() else {\n    IoError => DirectoryChange([], true)\n})\n";
        foreach (var (target, own, other) in new[] { (Target.Linux, "@inotify_add_watch(", "@ReadDirectoryChangesW("), (Target.Windows, "@ReadDirectoryChangesW(", "@inotify_add_watch(") })
        {
            var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], Builder.CheckRuntime(target), true);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            Assert.Contains(own, compilation.Program.Ir, StringComparison.Ordinal);
            Assert.DoesNotContain(other, compilation.Program.Ir, StringComparison.Ordinal);
        }
    }
}
