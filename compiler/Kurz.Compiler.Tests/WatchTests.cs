using System.Diagnostics;
using System.Globalization;
using System.Text;
using Kurz.Compiler.Build;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// Y23: <c>kurz test --watch</c> as a person runs it, what a save of a file comes to (<see cref="Saves"/>), and which tests a watch has left
/// to run (<see cref="WatchedTests"/>). The watch runs in a process of its own: it ends the programs its own process runs.
/// </summary>
public sealed class WatchTests : IDisposable
{
    private const string Program = "int One() => 1\n\nint Two() => 2\n\ntest \"one\" {\n    check One() == 1\n}\n\ntest \"two\" {\n    check Two() == 2\n}\n";
    private const string Both = "test \"one\" ... ok\ntest \"two\" ... ok\n2 tests: 2 passed, 0 failed, 0 not run\n";
    private const string OnlyOne = "test \"one\" ... ok\n2 tests: 1 passed, 0 failed, 1 not run\n";
    private const string NoTest = "no test reaches this change: 0 of 2 run\n";

    private readonly string[] command = [CommandTests.Host, CommandTests.Dll]; // and the words of `test` that name what it builds with
    private readonly string[] own = [];
    private readonly string root = Directory.CreateTempSubdirectory("kurz-watch-").FullName;
    private readonly string cache = Directory.CreateTempSubdirectory("kurz-watch-cache-").FullName;

    public WatchTests()
    {
    }

    /// <summary>The same scenes for the compiler written in Kurz (issue 31).</summary>
    internal WatchTests(string executable, string[] words)
    {
        command = [executable];
        own = words;
    }

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        Directory.Delete(cache, recursive: true);
    }

    private Dictionary<string, string?> Variables => new() { ["XDG_CACHE_HOME"] = cache, ["LOCALAPPDATA"] = cache, ["CI"] = null, ["KURZ_TRACE"] = "0", ["TERM"] = "xterm" };

    private void Written(string name, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(root, name))!);
        File.WriteAllText(Path.Combine(root, name), text);
    }

    private static string Changed(string old, string text) => Program.Replace(old, text, StringComparison.Ordinal);

    /// <summary>A watch under way, ended with its test; what it wrote is read as it comes, its two streams apart, since no order holds between them.</summary>
    private sealed class Watching : IDisposable
    {
        private sealed class Stream
        {
            public StringBuilder Seen { get; } = new();

            public int Read { get; set; }
        }

        private readonly Process process;
        private readonly Stream output = new(), error = new();
        private readonly Task[] readers;

        public Watching(string file, IEnumerable<string> arguments, string root, Dictionary<string, string?> variables)
        {
            var start = new ProcessStartInfo(file, arguments) { WorkingDirectory = root, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var (name, value) in variables)
            {
                start.Environment[name] = value;
            }

            process = Process.Start(start)!;
            readers = [Read(process.StandardOutput, output), Read(process.StandardError, error)];
        }

        public int Id => process.Id;

        private static Task Read(StreamReader from, Stream to) => Task.Run(() =>
        {
            var buffer = new char[4096];
            while (from.Read(buffer) is > 0 and var count)
            {
                lock (to)
                {
                    to.Seen.Append(buffer, 0, count).Replace("\r\n", "\n", to.Read, to.Seen.Length - to.Read);
                }
            }
        });

        /// <summary>What the watch wrote since the last call, up to <paramref name="end"/>, which has a minute to come.</summary>
        public string Until(string end) => Until(output, end);

        /// <summary>The same of its standard error.</summary>
        public string Said(string end) => Until(error, end);

        private string Until(Stream of, string end)
        {
            var text = string.Empty;
            var came = SpinWait.SpinUntil(() =>
            {
                lock (of)
                {
                    text = of.Seen.ToString(of.Read, of.Seen.Length - of.Read);
                }

                return text.Contains(end, StringComparison.Ordinal);
            }, TimeSpan.FromMinutes(1));
            Assert.True(came, $"no `{end}` in: {text}{(process.HasExited ? $"\nthe watch ended with {process.ExitCode}: {error.Seen}" : string.Empty)}");
            text = text[..(text.IndexOf(end, StringComparison.Ordinal) + end.Length)];
            of.Read += text.Length;
            return text;
        }

        public void Press(string keys)
        {
            process.StandardInput.Write(keys);
            process.StandardInput.Flush();
        }

        /// <summary>The exit code, and what was written since the last <see cref="Until(string)"/> and the last <see cref="Said"/>.</summary>
        public (int Code, string After) Ended()
        {
            Assert.True(process.WaitForExit(TimeSpan.FromMinutes(1)), "the watch did not end");
            Task.WaitAll(readers);
            return (process.ExitCode, string.Concat(new[] { output, error }.Select(s => s.Seen.ToString(s.Read, s.Seen.Length - s.Read))));
        }

        public (int Code, string After) Interrupted()
        {
            if (OperatingSystem.IsWindows())
            {
                process.Kill(entireProcessTree: true); // no signal reaches one process there, so the exit code alone is taken as read
                return (130, Ended().After);
            }

            using var sent = Process.Start("kill", ["-INT", Id.ToString(CultureInfo.InvariantCulture)]);
            return Ended();
        }

        public void Dispose()
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit();
            }

            process.Dispose();
        }
    }

    private Watching Watch(params string[] arguments) => new(command[0], [.. command[1..], "test", "--watch", .. own, .. arguments], root, Variables);

    /// <summary>The watch of <c>a.kz</c> on a terminal, which <c>script</c> gives it.</summary>
    private Watching OnTerminal() => new("script", ["-qec", string.Join(' ', command.Concat(["test", "--watch"]).Concat(own).Append("a.kz").Select(w => $"'{w}'")), "/dev/null"], root, Variables);

    private void NothingLeft()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Empty(own.Length == 0 ? Directory.EnumerateDirectories(cache, Place.Prefix + "*", SearchOption.AllDirectories) : Folders());
        }
    }

    /// <summary>The folders in the cache of the compiler written in Kurz, which keeps nothing there but those of its runs.</summary>
    private IEnumerable<string> Folders() => Directory.EnumerateDirectories(Path.Combine(cache, "kurz"));

    /// <summary>The processes that name a file or a folder of the cache in their words: the programs of the tests, and the run of a watch of the compiler written in Kurz.</summary>
    private int Running() => Directory.EnumerateDirectories("/proc").Count(process =>
    {
        try
        {
            return File.ReadAllText(Path.Combine(process, "cmdline")).Contains(cache, StringComparison.Ordinal);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false; // no process, or one that ended meanwhile
        }
    });

    /// <summary>
    /// A watch that is killed can tell its run nothing. The run of the compiler written in Kurz is a process of its own, which finds its watch gone, on Linux, and
    /// leaves neither its folder nor a program, one that a lane started meanwhile among them.
    /// </summary>
    internal void A_watch_that_is_killed_while_its_tests_run_leaves_neither_a_program_nor_a_folder()
    {
        if (!OperatingSystem.IsLinux())
        {
            return; // such a run ends with its own tests on Windows, and its folder stays
        }

        Written("a.kz", string.Concat(Enumerable.Range(0, 24).Select(i => $"test \"slow {i}\" {{\n    Environment.Sleep(50s)\n}}\n\n")));
        for (var round = 0; round < 3; round++)
        {
            using var watch = Watch("--jobs", "8", "a.kz");
            Assert.True(SpinWait.SpinUntil(() => Running() >= 9, TimeSpan.FromMinutes(1)), "no eight tests run at once"); // and the run itself
            using var sent = Process.Start("kill", ["-KILL", watch.Id.ToString(CultureInfo.InvariantCulture)]);
            sent.WaitForExit(); // not for the streams of the watch, which what is left of the run would hold open
            Assert.True(SpinWait.SpinUntil(() => Running() == 0 && !Folders().Any(), TimeSpan.FromSeconds(30)), $"{Running()} processes and {Folders().Count()} folders are left");
        }
    }

    [Fact]
    public void A_save_runs_the_tests_it_reaches_and_a_failed_test_until_it_passes()
    {
        Written("a.kz", Program);
        using var watch = Watch("a.kz");
        Assert.Equal(Both, watch.Until("not run\n"));
        Written("a.kz", Changed("=> 1", "=> 2 - 1"));
        Assert.Equal(OnlyOne, watch.Until("not run\n"));
        Written("a.kz", "// first\n\n" + Changed("=> 1", "=> 2 - 1"));
        Assert.Equal(NoTest, watch.Until("run\n"));
        Written("a.kz", Changed("=> 2", "=> 3"));
        Assert.EndsWith("2 tests: 1 passed, 1 failed, 0 not run\n", watch.Until("not run\n"), StringComparison.Ordinal);
        Written("a.kz", "// first\n" + Changed("=> 2", "=> 3"));
        Assert.StartsWith("test \"two\" ... FAILED", watch.Until("2 tests: 0 passed, 1 failed, 1 not run\n"), StringComparison.Ordinal);
        Written("a.kz", "int One() =>\n");
        Assert.StartsWith("a.kz:", watch.Said("syntax"), StringComparison.Ordinal);
        watch.Said("\n");
        Written("a.kz", Program); // what "two" reached when it passed first, and it failed since
        Assert.EndsWith("test \"two\" ... ok\n2 tests: 1 passed, 0 failed, 1 not run\n", watch.Until("not run\n"), StringComparison.Ordinal);
        Assert.Equal((130, ""), watch.Interrupted());
        NothingLeft();
    }

    [Fact]
    public void A_save_while_the_tests_run_ends_them_and_no_process_of_theirs_is_left()
    {
        Written("a.kz", "test \"slow\" {\n    File.WriteAll(\".started\", \"x\".Bytes) else {\n        IoError e => return\n    }\n    Environment.Sleep(50s)\n}\n");
        using var watch = Watch("a.kz");
        Assert.True(SpinWait.SpinUntil(() => File.Exists(Path.Combine(root, ".started")), TimeSpan.FromMinutes(1)));
        var clock = Stopwatch.StartNew();
        Written("a.kz", "test \"quick\" {\n    check true\n}\n");
        Assert.Equal("test \"quick\" ... ok\n1 test: 1 passed, 0 failed, 0 not run\n", watch.Until("not run\n")); // nothing of the run that was ended
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(50), "the watch waited for the test"); // what the test alone sleeps
        Assert.Equal((130, ""), watch.Interrupted());
        NothingLeft();
    }

    [Fact]
    public void The_generated_inputs_of_a_test_run_on_a_save_that_reaches_them_and_a_save_ends_them()
    {
        const string both = "int One() => 1\n\nint Two() => 2\n\ntest \"one\" (int n) {\n    check n * 0 == One() - 1\n}\n\ntest \"two\" {\n    check Two() == 2\n}\n";
        Written("a.kz", both);
        using var watch = Watch("a.kz");
        Assert.Equal("test \"one\" ... ok (100 inputs)\ntest \"two\" ... ok\n2 tests: 2 passed, 0 failed, 0 not run\n", watch.Until("not run\n"));
        Written("a.kz", both.Replace("=> 2", "=> 3 - 1", StringComparison.Ordinal));
        Assert.Equal("test \"two\" ... ok\n2 tests: 1 passed, 0 failed, 1 not run\n", watch.Until("not run\n"));
        Written("a.kz", both.Replace("=> 2", "=> 3 - 1", StringComparison.Ordinal).Replace("=> 1", "=> 2 - 1", StringComparison.Ordinal));
        Assert.Equal("test \"one\" ... ok (100 inputs)\n2 tests: 1 passed, 0 failed, 1 not run\n", watch.Until("not run\n"));
        Written("a.kz", "test \"slow\" (int n) {\n    File.WriteAll(\".started\", \"x\".Bytes) else {\n        IoError e => return\n    }\n    Environment.Sleep(50s)\n}\n");
        Assert.True(SpinWait.SpinUntil(() => File.Exists(Path.Combine(root, ".started")), TimeSpan.FromMinutes(1)));
        var clock = Stopwatch.StartNew();
        Written("a.kz", "test \"quick\" (bool b) {\n    check b == b\n}\n");
        Assert.Equal("test \"quick\" ... ok (100 inputs)\n1 test: 1 passed, 0 failed, 0 not run\n", watch.Until("not run\n")); // nothing of the run that was ended
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(50), "the watch waited for the input"); // what one input alone sleeps
        Assert.Equal((130, ""), watch.Interrupted());
        NothingLeft();
    }

    [Fact]
    public void The_line_of_rows_that_run_alone_is_settled_once_it_stands_and_fails_no_watch()
    {
        const string program = "class Cart(int n) {\n    pub int Items() => n\n}\n\nint Other() => 1\n\ntest \"cart\" (Cart cart) rows (Cart(1)) {\n    check cart.Items() > 0\n}\n\ntest \"other\" {\n    check Other() > 0\n}\n";
        Written("a.kz", program);
        using (var watch = Watch("a.kz"))
        {
            Assert.Equal("test \"cart\" (Cart(1)) ... ok\ntest \"cart\" ... no inputs (`Cart` has no generator)\ntest \"other\" ... ok\n3 tests: 2 passed, 0 failed, 1 not run\n", watch.Until("not run\n"));
            Written("a.kz", program.Replace("=> 1", "=> 2", StringComparison.Ordinal));
            Assert.Equal("test \"other\" ... ok\n3 tests: 1 passed, 0 failed, 2 not run\n", watch.Until("not run\n")); // the line does not stand again, as one of a failed test does
            Written("a.kz", "// first\n" + program.Replace("=> 1", "=> 2", StringComparison.Ordinal));
            Assert.Equal("no test reaches this change: 0 of 3 run\n", watch.Until("run\n"));
            Written("a.kz", program.Replace("=> n", "=> n + 0", StringComparison.Ordinal).Replace("=> 1", "=> 2", StringComparison.Ordinal));
            Assert.Equal("test \"cart\" (Cart(1)) ... ok\ntest \"cart\" ... no inputs (`Cart` has no generator)\n3 tests: 1 passed, 0 failed, 2 not run\n", watch.Until("not run\n"));
            Assert.Equal((130, ""), watch.Interrupted());
        }

        if (!OperatingSystem.IsWindows()) // `script` gives the command a terminal, and Windows has none
        {
            Written("a.kz", program);
            using var ended = OnTerminal();
            ended.Until("watching a.kz: 0 failing; Enter runs all, q ends\n");
            ended.Press("q");
            Assert.Equal(0, ended.Ended().Code);
        }

        NothingLeft();
    }

    [Fact]
    public void A_program_that_a_test_started_is_gone_after_a_save_and_after_an_interrupt()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // the program is a script of `sh`
        }

        const string slow = "test \"slow\" {\n    Command.New(\"sh\").Args([\"-c\", \"echo $$ > .child; exec sleep 50\"]).Status() else {\n        IoError e => return\n        ExitError e => return\n    }\n}\n";
        var file = Path.Combine(root, ".child");
        Written("a.kz", slow);
        using var watch = Watch("a.kz");
        var first = Child();
        Written("a.kz", "test \"quick\" {\n    check true\n}\n");
        Assert.Equal("test \"quick\" ... ok\n1 test: 1 passed, 0 failed, 0 not run\n", watch.Until("not run\n"));
        Gone(first);
        Written("a.kz", slow);
        var second = Child();
        Assert.Equal(130, watch.Interrupted().Code);
        Gone(second);

        int Child()
        {
            var id = 0;
            Assert.True(SpinWait.SpinUntil(() => File.Exists(file) && File.ReadAllText(file) is var text && text.EndsWith('\n') && int.TryParse(text, CultureInfo.InvariantCulture, out id), TimeSpan.FromMinutes(1)), "the test started no program");
            Assert.True(Runs(id));
            File.Delete(file);
            return id;
        }

        // by its state, not by `kill -0`, which finds the zombie of an ended program too, where the first process of a container reaps none
        static bool Runs(int id)
        {
            try
            {
                var stat = File.ReadAllText(string.Create(CultureInfo.InvariantCulture, $"/proc/{id}/stat"));
                return stat[stat.LastIndexOf(')') + 2] is not ('Z' or 'X');
            }
            catch (IOException)
            {
                return false;
            }
        }

        static void Gone(int id) => Assert.True(SpinWait.SpinUntil(() => !Runs(id), TimeSpan.FromSeconds(10)), $"process {id} is left");
    }

    [Fact]
    public void A_file_that_Git_ignores_starts_no_run()
    {
        Written("a.kz", Program);
        Written(".gitignore", "*.log\n");
        Assert.Equal(0, Processes.Capture("git", ["init", "-q"], root, TimeSpan.FromMinutes(1)).Code);
        using var watch = Watch("a.kz");
        Assert.Equal(Both, watch.Until("not run\n"));
        Written("x.log", "1");
        Thread.Sleep(1000); // a run that the file started would write its lines
        Written("a.kz", Changed("=> 1", "=> 2 - 1"));
        Assert.Equal(OnlyOne, watch.Until("not run\n"));
        Assert.Equal((130, ""), watch.Interrupted());
    }

    [Fact]
    public void One_drawn_seed_holds_for_the_whole_watch()
    {
        Written("a.kz", Program);
        using var watch = Watch("--format", "json", "a.kz");
        var said = watch.Until("2 passed, 0 failed, 0 not run\"}\n");
        Written("a.kz", Changed("=> 1", "=> 2 - 1"));
        said += watch.Until("1 passed, 0 failed, 1 not run\"}\n");
        var seeds = said.Split("\"seed\":\"").Skip(1).Select(s => s[..s.IndexOf('\"', StringComparison.Ordinal)]).ToList();
        Assert.Equal(5, seeds.Count); // three tests and two summaries
        Assert.Single(seeds.Distinct());
        Assert.Equal((130, ""), watch.Interrupted());
    }

    [Fact]
    public void A_file_a_test_writes_starts_no_run_and_is_named_and_one_a_person_writes_runs_every_test()
    {
        // another text at the second run than at the first
        Written("a.kz", "test \"writes\" {\n    there = File.Exists(\"out.txt\") else {\n        IoError e => return\n    }\n    File.WriteAll(\"out.txt\", \"{there}\".Bytes) else {\n        IoError e => return\n    }\n}\n");
        const string run = "test \"writes\" ... ok\n1 test: 1 passed, 0 failed, 0 not run\n";
        const string note = "note: written while the tests ran, so no run starts for it: out.txt\n";
        using var watch = Watch("a.kz");
        Assert.Equal(run, watch.Until("not run\n"));
        Assert.Equal(note, watch.Said("\n"));
        Written("in.txt", "1");
        Assert.Equal(run, watch.Until("not run\n"));
        Assert.Equal(note, watch.Said("\n"));
        Thread.Sleep(1000); // a run that the file started would write its lines
        Assert.Equal((130, ""), watch.Interrupted());
    }

    [Fact]
    public void A_folders_program_takes_a_new_file_and_JSON_has_a_summary_for_each_run()
    {
        Written("project.kz", "// shop\n");
        Written("a.kz", "test \"one\" {\n    check true\n}\n");
        using var watch = Watch("--format", "json", "--seed", "7");
        Assert.Contains("\"name\":\"one\",\"result\":\"passed\"", watch.Until("1 passed, 0 failed, 0 not run\"}\n"), StringComparison.Ordinal);
        Written("b.kz", "test \"two\" {\n    check true\n}\n");
        var second = watch.Until("1 passed, 0 failed, 1 not run\"}\n");
        Assert.Contains("\"name\":\"two\",\"result\":\"passed\"", second, StringComparison.Ordinal);
        Assert.DoesNotContain("\"name\":\"one\"", second, StringComparison.Ordinal);
        Assert.Contains("\"seed\":\"7\"", second, StringComparison.Ordinal);
        Written("b.kz", "test \"two\" {\n    check true // yes\n}\n");
        Assert.Contains("\"result\":\"passed\",\"ms\":0,\"seed\":\"7\",\"output\":\"2 tests: 0 passed, 0 failed, 2 not run\"}\n", watch.Until("not run\"}\n"), StringComparison.Ordinal);
        Assert.Equal((130, ""), watch.Interrupted());
    }

    [Fact]
    public void A_folder_inside_a_folders_program_is_watched_from_its_first_file_on()
    {
        Written("project.kz", "");
        Written("a.kz", "test \"one\" {\n    check true\n}\n");
        using var watch = Watch("--format", "json", "--seed", "7");
        watch.Until("1 passed, 0 failed, 0 not run\"}\n");
        Written("text/b.kz", "int Two() => 2\n\ntest \"two\" {\n    check Two() == 2\n}\n"); // F10
        Assert.Contains("\"name\":\"two\",\"result\":\"passed\"", watch.Until("1 passed, 0 failed, 1 not run\"}\n"), StringComparison.Ordinal);
        Written("text/b.kz", "int Two() => 3\n\ntest \"two\" {\n    check Two() == 2\n}\n");
        Assert.Contains("text/b.kz:4", watch.Until("0 passed, 1 failed, 1 not run\"}\n"), StringComparison.Ordinal);
        Assert.Equal((130, ""), watch.Interrupted());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_watch_whose_folder_is_deleted_says_so_and_ends_with_1(bool again)
    {
        if (again && OperatingSystem.IsWindows())
        {
            return; // the name is free there only once the watch let go of the folder that is gone
        }

        Written("shop/a.kz", Program); // Windows deletes no folder that a command stands in
        using var watch = Watch("--seed", "7", "shop/a.kz");
        Assert.Equal(Both, watch.Until("not run\n"));
        Thread.Sleep(1000); // the run ended, and the watch waits
        Directory.Delete(Path.Combine(root, "shop"), recursive: true);
        if (again)
        {
            Written("shop/a.kz", Program); // another folder, of which the watch of the first one tells nothing (issue K1374)
        }

        var (code, after) = watch.Ended();
        Assert.Equal(1, code);
        Assert.EndsWith("error: watch (the folder cannot be watched)\n  note: not found: shop\n  help: run `kurz test` after each change; on Linux, fs.inotify.max_user_watches bounds how many folders can be watched\n",
            after, StringComparison.Ordinal);
    }

    // Issue 39, the round of pull request K1421: a folder that is given another name, or another place, is gone from the path the command was given.
    [Theory]
    [InlineData("sold")]
    [InlineData("elsewhere/shop")]
    public void A_watch_whose_folder_gets_another_name_or_place_says_so_and_ends_with_1(string to)
    {
        Written("shop/a.kz", Program);
        Written("elsewhere/b.txt", "");
        using var watch = Watch("--seed", "7", "shop/a.kz");
        Assert.Equal(Both, watch.Until("not run\n"));
        Thread.Sleep(1000); // the run ended, and the watch waits
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(Path.Combine(root, "shop"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); // a change of the folder that leaves it there
        }

        Written("other.txt", ""); // and one beside it
        Written("shop/a.kz", Changed("=> 1", "=> 2 - 1"));
        Assert.Equal(OnlyOne, watch.Until("not run\n"));
        Thread.Sleep(1000); // as after the first run
        Directory.Move(Path.Combine(root, "shop"), Path.Combine(root, to));
        var (code, after) = watch.Ended();
        Assert.Equal(1, code);
        Assert.Contains("error: watch (the folder cannot be watched)\n  note: not found: shop\n", after, StringComparison.Ordinal);
    }

    [Fact]
    public void A_folder_outside_that_project_kz_names_is_watched_from_the_run_that_reads_it_on()
    {
        // S43: the folder that holds the program's stands beside another, `data`
        Written("data/in.txt", "a");
        Written("shop/project.kz", "");
        Written("shop/a.kz", "test \"one\" {\n    check true\n}\n");
        using var watch = Watch("--format", "json", "--seed", "7", "shop");
        watch.Until("1 passed, 0 failed, 0 not run\"}\n");
        Written("shop/project.kz", "embed \"../data\" as \"data\"\n");
        Written("shop/a.kz", "test \"one\" {\n    check File.EmbedText(\"data/in.txt\") == \"a\"\n}\n");
        watch.Until("1 passed, 0 failed, 0 not run\"}\n");
        Thread.Sleep(1000); // the run ended, so that no test of it can have written the file
        Written("data/in.txt", "b");
        Assert.Contains("a.kz:2", watch.Until("0 passed, 1 failed, 0 not run\"}\n"), StringComparison.Ordinal);

        // another folder under the same name: its files alone count, and one that holds what the old folder's held is another file
        Thread.Sleep(1000); // as after the run before
        Written("data/in.txt", "a");
        watch.Until("1 passed, 0 failed, 0 not run\"}\n");
        Written("other/in.txt", "c");
        Written("shop/project.kz", "embed \"../other\" as \"data\"\n");
        Assert.Contains("a.kz:2", watch.Until("0 passed, 1 failed, 0 not run\"}\n"), StringComparison.Ordinal);
        Thread.Sleep(1000);
        Written("other/in.txt", "a");
        watch.Until("1 passed, 0 failed, 0 not run\"}\n");
        Assert.Equal((130, ""), watch.Interrupted());
    }

    [Fact]
    public void A_folder_outside_that_is_deleted_and_made_again_at_its_path_is_watched_anew()
    {
        Written("data/in.txt", "a");
        Written("shop/project.kz", "embed \"../data\" as \"data\"\n");
        Written("shop/a.kz", "test \"one\" {\n    check File.EmbedText(\"data/in.txt\") == \"a\"\n}\n");
        using var watch = Watch("--format", "json", "--seed", "7", "shop");
        watch.Until("1 passed, 0 failed, 0 not run\"}\n");
        Thread.Sleep(1000); // as in the test of a folder outside that `project.kz` names
        Directory.Delete(Path.Combine(root, "data"), recursive: true);
        Written("data/in.txt", "b");
        Assert.Contains("a.kz:2", watch.Until("0 passed, 1 failed, 0 not run\"}\n"), StringComparison.Ordinal);

        // the folder that stands there is another one than the first run watched
        Thread.Sleep(1000);
        Written("data/in.txt", "a");
        watch.Until("1 passed, 0 failed, 0 not run\"}\n");
        Assert.Equal((130, ""), watch.Interrupted());
    }

    [Fact]
    public void A_folder_that_a_link_names_is_passed_over_one_that_leads_back_into_its_own_among_them()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // a link takes a right there that an account may lack
        }

        Written("a.kz", Program);
        Written("inner/data.txt", "1");
        var elsewhere = Directory.CreateDirectory(Path.Combine(cache, "elsewhere")).FullName;
        Directory.CreateSymbolicLink(Path.Combine(root, "out"), elsewhere);
        foreach (var name in (string[])["up", "over", "back"])
        {
            Directory.CreateSymbolicLink(Path.Combine(root, "inner", name), root); // a walk through three of them has no end
        }

        using var watch = Watch("a.kz");
        Assert.Equal(Both, watch.Until("not run\n"));
        Thread.Sleep(1000); // the run ended, so that no test of it can have written the file
        File.WriteAllText(Path.Combine(elsewhere, "data.txt"), "1");
        Thread.Sleep(1000); // a run that the file started would write its lines
        Written("a.kz", Changed("=> 1", "=> 2 - 1"));
        Assert.Equal(OnlyOne, watch.Until("not run\n"));
        Thread.Sleep(1000); // as after the first run
        Written("inner/data.txt", "2");
        Assert.Equal(Both, watch.Until("not run\n"));
        Assert.Equal((130, ""), watch.Interrupted());
    }

    [Fact]
    public void On_a_terminal_a_line_waits_for_the_keys_Enter_runs_every_test_and_q_ends_the_watch_by_its_state()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // `script` gives the command a terminal, and Windows has none
        }

        Written("a.kz", Program);
        using var watch = OnTerminal();
        var passing = "watching a.kz: 0 failing; Enter runs all, q ends\n";
        Assert.Contains(Both, watch.Until(passing), StringComparison.Ordinal);
        watch.Press("\r");
        Assert.Contains(Both, watch.Until(passing), StringComparison.Ordinal);
        Written("a.kz", Changed("=> 2", "=> 3"));
        watch.Until("watching a.kz: 1 failing; Enter runs all, q ends\n");
        watch.Press("q");
        Assert.Equal(1, watch.Ended().Code);

        Written("a.kz", Program);
        using var passed = OnTerminal();
        passed.Until(passing);
        passed.Press("q");
        Assert.Equal(0, passed.Ended().Code);

        using var refused = OnTerminal();
        refused.Until(passing);
        Written("a.kz", "int One() =>\n");
        refused.Until("watching a.kz: no test ran");
        refused.Press("q");
        Assert.Equal(1, refused.Ended().Code); // the program of the last save has no test that passed
        NothingLeft();
    }

    [Theory]
    [InlineData(null, "error: watch (not with --changed)\n", "--changed", "a.kz")]
    [InlineData(null, "error: watch (not with --mutate)\n", "--mutate", "a.kz")]
    [InlineData(null, "error: watch (not with --accept)\n", "--accept", "a.kz")]
    [InlineData("true", "error: watch (CI is set)\n", "a.kz")]
    [InlineData(null, "error: --watch takes a program, not case files\n", "cases")]
    [InlineData(null, "error: the source cannot be read\n", "missing.kz")]
    public void What_a_watch_does_not_go_with_ends_the_command_at_once(string? ci, string line, params string[] arguments)
    {
        Written("a.kz", Program);
        Directory.CreateDirectory(Path.Combine(root, "cases"));
        var variables = Variables;
        variables["CI"] = ci;
        var (code, output, error) = Processes.Capture(command[0], [.. command[1..], "test", "--watch", .. own, .. arguments], root, TimeSpan.FromMinutes(1), variables);
        Assert.Equal((1, ""), (code, output));
        Assert.StartsWith(line, error.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    // ---- what a save comes to ----

    private sealed class Folder
    {
        public string Text { get; set; } = "a";

        public Dictionary<string, string> Files { get; } = [];

        public HashSet<string> Ignored { get; } = [];

        public Saves Saves() => new(() => Text, p => !p.EndsWith(".kz", StringComparison.Ordinal), p => Files.GetValueOrDefault(p), _ => Ignored);
    }

    [Fact]
    public void A_save_of_the_same_text_is_none_and_another_text_is_one_whoever_told_of_it()
    {
        var folder = new Folder();
        var saves = folder.Saves();
        Assert.Equal(Saved.Nothing, saves.Read([new Change("a.kz", false, false)]));
        folder.Text = "b";
        Assert.Equal(Saved.Program, saves.Read([new Change("a.kz", false, true)]));
        Assert.Equal(Saved.Nothing, saves.Read([new Change("a.kz", false, false)]));
        folder.Text = "c";
        Assert.Equal(Saved.Program, saves.Read([]));
    }

    [Fact]
    public void Another_file_counts_by_its_contents_but_for_one_made_and_gone_and_one_ignored()
    {
        var folder = new Folder { Files = { ["in.txt"] = "1", ["x.log"] = "1" }, Ignored = { "x.log" } };
        var saves = folder.Saves();
        Assert.Equal(Saved.Beside, saves.Read([new Change("in.txt", false, false)])); // what it held before is not known
        Assert.Equal(Saved.Nothing, saves.Read([new Change("in.txt", false, false)]));
        folder.Files["in.txt"] = "2";
        Assert.Equal(Saved.Beside, saves.Read([new Change("in.txt", false, false)]));
        Assert.Equal(Saved.Nothing, saves.Read([new Change("x.log", false, false)]));
        Assert.Equal(Saved.Nothing, saves.Read([new Change("4913", true, false), new Change("4913", false, false)]));
        Assert.Equal(Saved.Beside, saves.Read([new Change("gone.txt", false, false)])); // it was there before
        folder.Text = "b";
        folder.Files["in.txt"] = "3";
        Assert.Equal(Saved.Program | Saved.Beside, saves.Read([new Change("in.txt", false, false), new Change("a.kz", false, false)]));
        Assert.Empty(saves.During());
    }

    [Fact]
    public void A_file_written_while_the_tests_ran_starts_no_run_and_is_named_once()
    {
        var folder = new Folder { Files = { ["out.txt"] = "1", ["in.txt"] = "1" } };
        var saves = folder.Saves();
        Assert.Equal(Saved.Nothing, saves.Read([new Change("out.txt", true, true), new Change("out.txt", false, false)]));
        Assert.Equal(Saved.Beside, saves.Read([new Change("in.txt", true, false)]));
        Assert.Equal(["out.txt"], saves.During());
        Assert.Empty(saves.During());
        Assert.Equal(Saved.Nothing, saves.Read([new Change(null, false, true)]));
        Assert.Single(saves.During());
        Assert.Equal(Saved.Beside, saves.Read([new Change(null, false, false)])); // the system lost count, so every test runs
    }

    // ---- which tests a watch has left ----

    [Fact]
    public void A_test_is_left_out_once_it_passed_with_what_it_reaches_and_not_where_the_run_was_ended_before_it()
    {
        var source = SourceText.FromString("a.kz", Program + "\ntest \"off\" skip \"no\" {\n    check true\n}\n");
        List<TestEntry> tests = [Entry("one", 5), Entry("two", 9), Entry("off", 13) with { Skip = "no" }];
        static TestEntry Entry(string name, int line) => new($"\"{name}\"", line, TestRunner.DefaultBound, name, [], null);
        var watched = new WatchedTests(7);
        var options = TestOptions.None with { Affected = watched };
        List<string> Chosen(bool all, out string said, out int? code)
        {
            watched.Begin(all);
            using var output = new StringWriter(CultureInfo.InvariantCulture);
            code = watched.Choose(source, tests, options, _ => throw new InvalidOperationException(), output, TextWriter.Null);
            said = output.ToString();
            return [.. tests.Where(options.Picks).Select(t => t.Name)];
        }

        static TestResult Result(bool passed, string? skip = null) => new(passed, [], "", "", Skip: skip);
        Assert.Equal(1, watched.Code(options)); // nothing ran
        Assert.Equal(["one", "two", "off"], Chosen(true, out _, out var first));
        Assert.Null(first);
        watched.Ended(tests[0], Result(true));
        watched.Ended(tests[2], Result(false, "no"));
        Assert.Equal((1, 1, 1), (watched.Failing, watched.Skipped, watched.Code(options)));
        Assert.Equal("watching a.kz: 1 failing, 1 skipped; Enter runs all, q ends\n", Build.Watch.Status("a.kz", watched, true));
        Assert.Equal(["two"], Chosen(false, out _, out _));
        watched.Ended(tests[1], Result(true));
        Assert.Empty(Chosen(false, out var said, out var none));
        Assert.Equal(("no test reaches this change: 0 of 3 run\n", 1), (said, none)); // a skipped test is no pass
        Assert.Equal(0, watched.Code(options with { AllowSkips = true }));
        Assert.Equal(["one", "two", "off"], Chosen(true, out _, out _));
        watched.Begin(false);
        Assert.Equal((false, 1, "watching a.kz: no test ran\n"), (watched.Ran, watched.Code(options), Build.Watch.Status("a.kz", watched, false)));
    }
}
