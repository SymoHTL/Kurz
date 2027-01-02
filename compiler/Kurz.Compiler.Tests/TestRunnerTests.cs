using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// Y3, Y11, Y12, Y16: the runner of <c>kurz test</c> (<see cref="TestRunner"/>): the order its results reach their reader in, the count
/// of runs at once, its reading of a test's process, its block and counts, the seed a test's process starts from, a test's bound of time,
/// the built program's run of the one test <c>KURZ_TEST</c> names, and the command's end where the run itself throws. <c>CommandTests</c>
/// holds the command's run of them.
/// </summary>
public sealed class TestRunnerTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    [Fact]
    public void The_results_reach_their_reader_in_the_order_of_the_tests_whatever_order_the_runs_end_in()
    {
        // Y3, Y12: four runs at once, each but the last waiting for the one after it, so that they end in the reverse of their order; each
        // result is handed on once every one before it has its own
        var ended = Enumerable.Range(0, 4).Select(_ => new ManualResetEventSlim()).ToArray();
        var finished = new List<int>();
        var handed = new List<(int, string)>();
        var results = TestRunner.Dispatch(4, 4, i =>
        {
            Assert.True(i == 3 || ended[i + 1].Wait(TimeSpan.FromSeconds(30)), $"run {i + 1} did not end");
            lock (finished)
            {
                finished.Add(i);
            }

            ended[i].Set();
            return $"r{i}";
        }, (i, r) => handed.Add((i, r)));
        Assert.Equal([3, 2, 1, 0], finished); // the positive control: the runs ended in the reverse of their order
        Assert.Equal([(0, "r0"), (1, "r1"), (2, "r2"), (3, "r3")], handed);
        Assert.Equal(["r0", "r1", "r2", "r3"], results);
    }

    [Fact]
    public void At_most_the_count_of_jobs_runs_at_once()
    {
        // Y12: six runs on two jobs, each run meeting another inside its run, so that two run at once and never more
        using var met = new Barrier(2);
        var inside = 0;
        var most = 0;
        TestRunner.Dispatch(6, 2, i =>
        {
            var now = Interlocked.Increment(ref inside);
            lock (met)
            {
                most = Math.Max(most, now);
            }

            Assert.True(met.SignalAndWait(TimeSpan.FromSeconds(30)), $"run {i} met no other run");
            Thread.Sleep(20);
            Interlocked.Decrement(ref inside);
            return string.Empty;
        }, (_, _) => { });
        Assert.Equal(2, most);
    }

    [Fact]
    public void A_run_that_throws_ends_the_schedule_with_its_exception()
    {
        // the runner's own failure, a process that did not start among them, is no test's result
        var thrown = Assert.Throws<InvalidOperationException>(() => TestRunner.Dispatch<string>(3, 2, i => i == 1 ? throw new InvalidOperationException("run 1") : "r", (_, _) => { }));
        Assert.Equal("run 1", thrown.Message);
    }

    [Fact]
    public void A_run_that_throws_ends_the_command_with_its_own_error_the_counts_of_the_tests_it_reached_and_1()
    {
        // Y3 (the reading; assumed: the words): the write of the second test's block throws, which ends the schedule; the command writes
        // its own error, the counts of the one test whose block stands with none not run, and ends with 1
        var compilation = Builder.Compile(SourceText.FromString("program.kz", "test \"a\" {\n}\n\ntest \"b\" {\n}\n\ntest \"c\" {\n}\n"), [], toolchain.Runtime, testBuild: true, tests: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, "run-throws");
        using var output = new ThrowsOnce(1);
        using var error = new StringWriter();
        var code = Command.Tested(compilation.Program.Tests, compilation.Program.RunValues, executable, "program.kz", 5, 1, TestOptions.None, output, error);
        Assert.Equal(
            (1, "test \"a\" ... ok\n1 test: 1 passed, 0 failed, 0 not run\n", "error: the run of the tests ended before its last test\n  note: the output is closed\n  help: the counts are those of the tests run before it\n"),
            (code, output.ToString(), error.ToString()));
    }

    [Fact]
    public void The_counts_of_a_run_that_ends_early_hold_the_test_without_inputs_whose_line_stands()
    {
        // Y17, Y3: the third block finds the output closed, and the two lines written before it are a row that passed and a test that runs no inputs
        var compilation = Builder.Compile(SourceText.FromString("program.kz", "class Cart(int n) {\n    pub int N() => n\n}\n\ntest \"cart\" (Cart c) rows (Cart(1)) {\n    check c.N() == 1\n}\n\ntest \"b\" {\n}\n"), [], toolchain.Runtime, testBuild: true, tests: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, "run-throws-idle");
        using var output = new ThrowsOnce(2);
        using var error = new StringWriter();
        Assert.Equal(1, Command.Tested(compilation.Program.Tests, compilation.Program.RunValues, executable, "program.kz", 5, 1, TestOptions.None, output, error));
        Assert.Equal("test \"cart\" (Cart(1)) ... ok\ntest \"cart\" ... no inputs (`Cart` has no generator)\n2 tests: 1 passed, 0 failed, 1 not run\n", output.ToString());
        Assert.Contains("the output is closed", error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, 1, "", "error: the run of the tests ended before its last test\n  note: the output is full\n  help: the counts are those of the tests run before it\n")]
    [InlineData(2, 1, "test \"a\" ... ok\ntest \"b\" ... ok\n", "error: standard output takes no bytes\n  note: the output is full\n  help: check where standard output is sent; the run of the tests had ended\n")]
    [InlineData(3, 0, "test \"a\" ... ok\ntest \"b\" ... ok\n2 tests: 2 passed, 0 failed, 0 not run\n", "")]
    public void An_output_that_stays_full_ends_the_run_of_the_tests_with_one_error_and_1(int kept, int code, string written, string said)
    {
        // Y3, issue K1060: the output takes the first `kept` writes, two blocks and the counts, and none after them; the block that finds it full
        // ends the schedule, whose counts are lost with it, and counts that find it full after every block are the command's error for its output
        var compilation = Builder.Compile(SourceText.FromString("program.kz", "test \"a\" {\n}\n\ntest \"b\" {\n}\n"), [], toolchain.Runtime, testBuild: true, tests: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, "run-full");
        using var output = new Full(kept);
        using var error = new StringWriter();
        Assert.Equal((code, written, said), (Command.Tested(compilation.Program.Tests, compilation.Program.RunValues, executable, "program.kz", 5, 1, TestOptions.None, output, error), output.ToString(), error.ToString()));
        if (kept == 2)
        {
            using var thrown = new Full(kept); // with no writer for the command's error, as the corpus's runner calls it, the refusal is thrown
            Assert.Equal("the output is full", Assert.Throws<IOException>(() =>
                TestRunner.Write(executable, compilation.Program.Tests, "program.kz", 5, 1, null, new Dictionary<string, string?>(), TestOptions.None, thrown)).Message);
        }
    }

    [Fact]
    public void The_error_of_an_output_that_takes_no_counts_says_no_more_than_the_run_did()
    {
        // Y18, issue K1060: a run that skips one test and leaves another out ran neither, so the error says that the run had ended, not that every
        // test ran; the two blocks are the skipped test's and the one that ran
        var compilation = Builder.Compile(SourceText.FromString("program.kz", "test \"one a\" {\n}\n\ntest \"one b\" skip \"needs a server\" {\n}\n\ntest \"two\" {\n}\n"), [], toolchain.Runtime, testBuild: true, tests: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, "run-full-skip");
        using var output = new Full(2);
        using var error = new StringWriter();
        Assert.Equal(1, Command.Tested(compilation.Program.Tests, compilation.Program.RunValues, executable, "program.kz", 5, 1, new TestOptions("one", [], [], true, false), output, error));
        Assert.Equal("error: standard output takes no bytes\n  note: the output is full\n  help: check where standard output is sent; the run of the tests had ended\n", error.ToString());
        Assert.Contains("needs a server", output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("two", output.ToString(), StringComparison.Ordinal);
    }

    /// <summary>A writer that takes the first <c>kept</c> writes and none after them, as a device that fills does.</summary>
    internal sealed class Full(int kept) : StringWriter
    {
        private int left = kept;

        public override void Write(string? value)
        {
            if (left == 0)
            {
                throw new IOException("the output is full");
            }

            left--;
            base.Write(value);
        }
    }

    /// <summary>A writer whose write after the first <c>kept</c> throws, as a write to a closed output does, and whose writes after it go on.</summary>
    private sealed class ThrowsOnce(int kept) : StringWriter
    {
        private int left = kept;

        public override void Write(string? value)
        {
            if (left-- == 0)
            {
                throw new IOException("the output is closed");
            }

            base.Write(value);
        }
    }

    private static readonly TestEntry Seventh = new("\"a\"", 7, TestRunner.DefaultBound, "a", [], null);

    [Fact]
    public void A_process_that_wrote_its_ok_line_last_and_ended_with_0_passed_and_what_it_wrote_before_is_its_output()
    {
        // Y3, Y12: the result line comes off the end of the output, the rest stays, a line like it before the end among it
        var result = TestRunner.Read(new Processes.BoundedRun(0, "hello\ntest \"a\" ... ok\nmore\ntest \"a\" ... ok\n", "err\n", true, ""), Seventh, "f.kz", 5);
        Assert.Equal((true, "hello\ntest \"a\" ... ok\nmore\n", "err\n"), (result.Passed, result.Output, result.Error));
        Assert.Empty(result.Words);
    }

    [Fact]
    public void A_process_that_wrote_its_FAILED_line_and_its_words_last_and_ended_with_1_failed_with_those_words()
    {
        var result = TestRunner.Read(new Processes.BoundedRun(1, "x\ntest \"a\" ... FAILED (seed 5)\n    thrown \"down\" at f.kz:8\n    kept out at f.kz:9\n", "", true, ""), Seventh, "f.kz", 5);
        Assert.Equal((false, "x\n", ""), (result.Passed, result.Output, result.Error));
        Assert.Equal(["thrown \"down\" at f.kz:8", "kept out at f.kz:9"], result.Words);
    }

    [Theory]
    [InlineData(0, "test \"a\" ... ok\n", "")]
    [InlineData(1, "test \"a\" ... FAILED (seed 5)\n    thrown \"down\" at f.kz:8\n", "thrown \"down\" at f.kz:8")]
    public void A_result_line_after_output_with_no_line_feed_at_its_end_is_taken_where_it_starts(int code, string line, string words)
    {
        // Y3, Y12: a program the test started with `Stdout(Stdio.Inherit)` (S17), or a write through `extern "C"` (R16), leaves `abc` with
        // no line feed before the line the runtime writes; the test passed or failed as that line says, and `abc` is its output
        var result = TestRunner.Read(new Processes.BoundedRun(code, "abc" + line, "", true, ""), Seventh, "f.kz", 5);
        Assert.Equal((code == 0, "abc", words), (result.Passed, result.Output, string.Join('\n', result.Words)));
    }

    [Fact]
    public void A_process_past_its_bound_fails_with_call_timeout_at_the_tests_line_and_its_bound_in_the_words()
    {
        // Y16 (assumed there: the words of that error's log line): what the process wrote before its end stands, and the run's own note of
        // the end, which the words say, does not
        var result = TestRunner.Read(new Processes.BoundedRun(-1, "spinning\n", "", false, "\n`program` gave no answer within 60 s and was ended"), Seventh, "f.kz", 5);
        Assert.Equal((false, "spinning\n", ""), (result.Passed, result.Output, result.Error));
        Assert.Equal(["call-timeout \"timed out after 1min\" at f.kz:7"], result.Words);
        var own = TestRunner.Read(new Processes.BoundedRun(-1, "", "", false, "\n`program` gave no answer"), Seventh with { Bound = 2_500_000_000 }, "f.kz", 5);
        Assert.Equal(["call-timeout \"timed out after 2s 500ms\" at f.kz:7"], own.Words);
    }

    [Fact]
    public void A_process_the_test_started_whose_parent_ended_first_ends_at_the_tests_bound()
    {
        if (!OperatingSystem.IsLinux())
        {
            return; // the job object of Windows is built there and run by no test here
        }

        // Y16: a test's program whose child starts `sleep` and ends at once, so that `sleep` outlives its parent, holds no pipe of the run
        // and stands in no walk of the program's tree; the program then waits past its bound of 2 s, which ends its process group whole
        var directory = Directory.CreateTempSubdirectory("kurz-group-").FullName;
        var orphan = string.Empty;
        try
        {
            var program = Path.Combine(directory, "program");
            File.WriteAllText(program, "#!/bin/sh\n(sleep 300 </dev/null >/dev/null 2>&1 & echo $!)\nsleep 300\n");
            File.SetUnixFileMode(program, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var result = Assert.Single(TestRunner.Run(program, [Seventh with { Bound = 2_000_000_000 }], "f.kz", 5, 1, null, new Dictionary<string, string?>(), (_, _) => { }));
            orphan = result.Output.Trim();
            Assert.True(orphan.Length > 0 && orphan.All(char.IsAsciiDigit), $"the program wrote no pid: [{result.Output}]");
            Assert.Equal(["call-timeout \"timed out after 2s\" at f.kz:7"], result.Words);
            var since = System.Diagnostics.Stopwatch.StartNew();
            while (CaptureTests.Lives(orphan) && since.Elapsed < TimeSpan.FromSeconds(10))
            {
                Thread.Sleep(50);
            }

            Assert.False(CaptureTests.Lives(orphan), $"the process {orphan}, whose parent ended first, still runs {since.Elapsed} after the bound");
        }
        finally
        {
            if (orphan.Length > 0 && CaptureTests.Lives(orphan))
            {
                using var left = System.Diagnostics.Process.GetProcessById(int.Parse(orphan, System.Globalization.CultureInfo.InvariantCulture));
                left.Kill();
            }

            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void A_process_that_ended_before_its_job_took_it_runs_without_one_and_one_that_runs_ends_where_its_job_is_refused()
    {
        // Windows joins a test's process to its job only after the process started: a refusal of a process that has ended by then reads
        // it as a run with no job, not as a program that did not start; a refusal of one that runs ends it and throws. The hold stands in
        // for the job, so that every system runs the three ends
        var windows = OperatingSystem.IsWindows();
        System.Diagnostics.Process Started(string command)
        {
            // its streams are the test's own pipes, so that a process left running holds none of the suite's
            var info = new System.Diagnostics.ProcessStartInfo(windows ? "cmd.exe" : "/bin/sh")
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            info.ArgumentList.Add(windows ? "/c" : "-c");
            info.ArgumentList.Add(command);
            return System.Diagnostics.Process.Start(info)!;
        }

        Func<System.Diagnostics.Process, object> refused = _ => throw new System.ComponentModel.Win32Exception(5);
        var job = new object();

        using var ended = Started("exit 0");
        ended.WaitForExit();
        Assert.Null(Processes.Joined(ended, refused));

        using var held = Started(windows ? "ping -n 30 127.0.0.1" : "sleep 30");
        Assert.Same(job, Processes.Joined(held, _ => job)); // a join that holds gives the job
        Assert.Throws<System.ComponentModel.Win32Exception>(() => Processes.Joined(held, refused));
        Assert.True(held.HasExited, "a process whose join was refused while it ran still runs");
    }

    [Fact]
    public void A_signal_the_command_passes_on_reaches_the_process_group_of_a_run_under_way()
    {
        if (!OperatingSystem.IsLinux())
        {
            return; // a process group is Linux's: on Windows a test's process ends with the command, whose end closes its job
        }

        // the terminal's interrupt reaches the command's group alone, and the command passes it on to the group of each test's process;
        // a continue signal, 18, which every other process takes as nothing, so that its passing to the groups of the other tests of the
        // suite under way leaves them as they are, ends this program with 7
        Processes.BoundedRun? run = null;
        var waiting = new Thread(() => run = Processes.Bounded("/bin/sh", ["-c", "trap 'exit 7' CONT; while true; do sleep 0.1; done"], null, TimeSpan.FromSeconds(20), whole: true));
        waiting.Start();
        var since = System.Diagnostics.Stopwatch.StartNew();
        while (!waiting.Join(TimeSpan.FromMilliseconds(200)) && since.Elapsed < TimeSpan.FromSeconds(15))
        {
            Processes.Group.Forward(18);
        }

        waiting.Join();
        Assert.Equal((7, true), (run!.Code, run.Answered));
    }

    [Fact]
    public void A_run_of_the_whole_group_or_job_refuses_an_input_before_it_starts()
    {
        // the group gives the program no pipe of input to write, so an input with `whole` is refused before any start, where its write
        // would throw out of the run (the round of pull request K861); the file is never started, so the refusal holds on every system
        var refused = Assert.Throws<ArgumentException>(() => Processes.Bounded("no-such-program", [], null, TimeSpan.FromSeconds(5), input: "x", whole: true));
        Assert.Equal("input", refused.ParamName);
        if (OperatingSystem.IsLinux())
        {
            // the same input without `whole` is written to the program
            Assert.Equal("x", Processes.Bounded("/bin/sh", ["-c", "cat"], null, TimeSpan.FromSeconds(20), input: "x").Output);
        }
    }

    [Theory]
    [InlineData(1, "before\n")] // an error that ends the process, `allocation-failed` among them (U19, O11)
    [InlineData(0, "")] // a process that ended with 0 and wrote no line
    [InlineData(134, "test \"a\" ... ok\n")] // a line written, and a signal that ended the process after it
    [InlineData(-1073741571, "")] // a stack overflow on Windows, which ends the process
    public void A_process_that_ended_with_no_line_of_its_result_and_its_code_failed_with_callee_crashed_and_its_exit_code(int code, string output)
    {
        // Y12 (assumed there: the error and its words): the test's call found its process ended, and the words name its exit code
        var result = TestRunner.Read(new Processes.BoundedRun(code, output, "error: allocation-failed (4294967296 bytes)\n", true, ""), Seventh, "f.kz", 5);
        Assert.Equal((false, "error: allocation-failed (4294967296 bytes)\n"), (result.Passed, result.Error));
        Assert.Equal([$"callee-crashed \"the test's process ended with exit code {code}\" at f.kz:7"], result.Words);
    }

    [Fact]
    public void A_block_is_the_line_then_the_words_then_the_output_then_the_errors_each_indented_and_the_counts_write_each_count()
    {
        // Y3 (assumed there: the order and the indent): an empty line stays empty
        Assert.Equal("test \"a\" ... ok\n    x\n\n    y\n    e\n", TestRunner.Block(Seventh, new TestResult(true, [], "x\n\ny", "e\n"), 5));
        Assert.Equal("test \"a\" ... FAILED (seed 18446744073709551615)\n    thrown \"down\" at f.kz:8\n    x\n", TestRunner.Block(Seventh, new TestResult(false, ["thrown \"down\" at f.kz:8"], "x\n", ""), ulong.MaxValue));
        Assert.Equal("1 test: 1 passed, 0 failed, 0 not run\n", TestRunner.Summary(1, 1, 0));
        Assert.Equal("3 tests: 1 passed, 2 failed, 0 not run\n", TestRunner.Summary(3, 1, 2));
    }

    private static readonly TestEntry[] Picked =
    [
        new("\"adds\"", 1, TestRunner.DefaultBound, "adds", ["fast"], null),
        new("\"renames a user\"", 5, TestRunner.DefaultBound, "renames a user", ["slow", "db"], null),
        new("\"Renames twice\"", 9, TestRunner.DefaultBound, "Renames twice", [], "flaky"),
        new("\"counts\"", 13, TestRunner.DefaultBound, "counts", ["slow"], null),
    ];

    private static string PickedBy(string? filter, string[] only, string[] exclude) =>
        string.Join(", ", Picked.Where(new TestOptions(filter, only, exclude, false, false).Picks).Select(t => t.Name));

    [Fact]
    public void A_run_picks_the_tests_whose_name_holds_the_filter_that_carry_a_tag_of_only_and_none_of_exclude()
    {
        // Y18 (§13, assumed): the part of the name's value, case-sensitive; a union of the tags of
        // `--only` given more than once; `--exclude` wins over `--only`; and the three joined as an and
        Assert.Equal("adds, renames a user, Renames twice, counts", PickedBy(null, [], []));
        Assert.Equal("renames a user", PickedBy("rename", [], []));
        Assert.Equal("Renames twice", PickedBy("Rename", [], []));
        Assert.Equal("adds, renames a user", PickedBy(null, ["fast", "db"], []));
        Assert.Equal("counts", PickedBy(null, ["slow"], ["db"]));
        Assert.Equal("adds, Renames twice, counts", PickedBy(null, [], ["db"]));
        Assert.Equal("counts", PickedBy("s", ["slow"], ["db"]));
    }

    [Theory]
    [InlineData("nothing", new string[0], new string[0], "error: no test matches the filter (nothing)\n")]
    [InlineData(null, new[] { "net" }, new string[0], "error: no test matches the tags (--only net)\n")]
    [InlineData(null, new[] { "fast", "net" }, new string[0], "error: no test matches the tags (--only fast --only net)\n")]
    [InlineData(null, new[] { "slow" }, new[] { "slow" }, "error: no test matches the tags (--only slow --exclude slow)\n")]
    [InlineData("adds", new string[0], new[] { "net" }, "error: no test matches the filter (adds) and the tags (--exclude net)\n")]
    [InlineData("adds", new string[0], new[] { "fast" }, "error: no test matches the filter (adds) and the tags (--exclude fast)\n")]
    [InlineData("twice", new string[0], new string[0], null)]
    [InlineData(null, new[] { "fast" }, new[] { "db" }, null)]
    [InlineData(null, new string[0], new string[0], null)]
    public void A_run_whose_options_leave_every_test_out_or_name_a_tag_no_test_carries_ends_with_the_line_that_names_what_was_given(string? filter, string[] only,
        string[] exclude, string? line)
    {
        // Y18 (§13, assumed: the words of the tags and of both, the reading of the build): a tag nobody wrote
        // ends the run though a test is left; a run that picks only a skipped test is no such end; and a run with neither option never ends so
        Assert.Equal(line, TestRunner.Unmatched(Picked, new TestOptions(filter, only, exclude, false, false)));
    }

    [Fact]
    public void A_skipped_test_starts_no_process_and_fails_the_run_unless_skips_are_allowed_and_a_test_left_out_writes_nothing()
    {
        // Y3, Y18 (§13, assumed): no program stands at the executable's path, so a test that started a process would fail with
        // `callee-crashed`; the skipped test's line in its place, the test left out no line, both not run, and the exit code 1 where skips
        // are not allowed, else 0; the event of a skipped test names its reason and 0 ms
        var missing = Path.Combine(Path.GetTempPath(), "kurz-tests-no-such-program");
        var tests = Picked[1..3];
        (int, string) Ran(TestOptions options)
        {
            using var output = new StringWriter();
            var code = TestRunner.Write(missing, tests, "f.kz", 5, 2, null, new Dictionary<string, string?>(), options, output);
            return (code, output.ToString());
        }

        var (refused, events) = Ran(new TestOptions("twice", [], [], false, true)); // the summary's result follows the exit code, not the count of failed tests
        Assert.Equal(1, refused);
        Assert.Contains("{\"type\":\"summary\",\"name\":\"f.kz\",\"result\":\"failed\",", events, StringComparison.Ordinal);
        const string text = "test \"Renames twice\" ... skipped (flaky)\n2 tests: 0 passed, 0 failed, 2 not run\n";
        Assert.Equal((1, text), Ran(new TestOptions("twice", [], [], false, false)));
        Assert.Equal((0, text), Ran(new TestOptions("twice", [], [], true, false)));
        var (code, json) = Ran(new TestOptions("twice", [], [], true, true));
        Assert.Equal(0, code);
        Assert.Matches("^\\{\"type\":\"test\",\"name\":\"Renames twice\",\"result\":\"skipped\",\"ms\":0,\"seed\":\"5\",\"output\":\"flaky\"\\}\n"
            + "\\{\"type\":\"summary\",\"name\":\"f\\.kz\",\"result\":\"passed\",\"ms\":[0-9]+,\"seed\":\"5\",\"output\":\"2 tests: 0 passed, 0 failed, 2 not run\"\\}\n$", json);
        var (all, written) = Ran(TestOptions.None); // the positive control: the test that is not skipped starts a process, which is not there
        Assert.Equal(1, all);
        Assert.Contains("test \"renames a user\" ... FAILED (seed 5)\n    callee-crashed", written, StringComparison.Ordinal);
    }

    [Fact]
    public void An_event_is_a_line_of_json_with_six_fields_the_lines_under_a_tests_line_unindented_and_quotes_backslashes_and_control_characters_alone_escaped()
    {
        // Y18 (assumed: the output, and the escapes of `Quoted`, the reading of the build, where System.Text.Json's encoders escape a character
        // outside the BMP and U+2028 too; the seed a string of its decimal digits, the greatest `ulong` among them, which a number beyond 2^53 would
        // not keep in JavaScript: assumed, the default of pull request K859, in its description, for RFC 8259 section 6)
        Assert.Equal("{\"type\":\"test\",\"name\":\"a\",\"result\":\"passed\",\"ms\":12,\"seed\":\"5\",\"output\":\"x\\n\\ny\\ne\\n\"}\n",
            TestRunner.Event(Seventh, new TestResult(true, [], "x\n\ny", "e\n", 12), 5));
        Assert.Equal("{\"type\":\"test\",\"name\":\"a\",\"result\":\"failed\",\"ms\":3,\"seed\":\"18446744073709551615\",\"output\":\"thrown \\\"down\\\" at f.kz:8\\nx\\n\"}\n",
            TestRunner.Event(Seventh, new TestResult(false, ["thrown \"down\" at f.kz:8"], "x\n", "", 3), ulong.MaxValue));
        Assert.Equal("{\"type\":\"test\",\"name\":\"a\",\"result\":\"skipped\",\"ms\":0,\"seed\":\"5\",\"output\":\"needs a server\"}\n",
            TestRunner.Event(Seventh, new TestResult(false, [], "", "", 0, "needs a server"), 5));
        var outside = char.ConvertFromUtf32(0x1F600);
        var text = string.Concat("a\"b\\c", (char)1, "\n\t\r\b\f", (char)0x7F, (char)0x85, "é", outside, (char)0x2028, (char)0xFFFD);
        Assert.Equal(string.Concat("\"a\\\"b\\\\c\\u0001\\n\\t\\r\\b\\f\\u007F\\u0085é", outside, (char)0x2028, (char)0xFFFD, "\""), TestRunner.Quoted(text));
        using var parsed = System.Text.Json.JsonDocument.Parse(TestRunner.Event("summary", text, "failed", 0, 0, text));
        Assert.Equal(["type", "name", "result", "ms", "seed", "output"], parsed.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.Equal(text, parsed.RootElement.GetProperty("output").GetString());
        // a test's output is read as UTF-8 (`Processes`), whose bytes that are no UTF-8 .NET makes U+FFFD as Rust's `from_utf8_lossy`
        // does, one for the three bytes of a cut sequence of four, the example of its documentation
        byte[] cut = [.. "Hello "u8, 0xF0, 0x90, 0x80, .. "World"u8];
        Assert.Equal("Hello " + (char)0xFFFD + "World", System.Text.Encoding.UTF8.GetString(cut));
    }

    [Fact]
    public void A_skipped_tests_block_is_its_line_with_its_reason_and_the_counts_write_the_tests_not_run()
    {
        // Y3, Y18 (§13, assumed): `skipped (reason)` and nothing under it; every test of the file counted, those neither passed nor failed not
        // run
        Assert.Equal("test \"a\" ... skipped (needs a server)\n", TestRunner.Block(Seventh, new TestResult(false, ["x"], "y\n", "", 0, "needs a server"), 5));
        Assert.Equal("3 tests: 1 passed, 0 failed, 2 not run\n", TestRunner.Summary(3, 1, 0));
        Assert.Equal("1 test: 0 passed, 0 failed, 1 not run\n", TestRunner.Summary(1, 0, 0));
    }

    [Theory]
    [InlineData(60_000_000_000, "1min")]
    [InlineData(90_000_000_000, "1min 30s")]
    [InlineData(2_000_000_000, "2s")]
    [InlineData(300_000_000, "300ms")]
    [InlineData(600_000_000_000, "10min")]
    [InlineData(1, "1ns")]
    [InlineData(1_001_000, "1ms 1us")]
    [InlineData(90_000_000_000_000, "1days 1h")]
    public void A_bound_is_written_as_a_program_writes_its_duration(long nanoseconds, string text) =>
        // A12, as the runtime's `TextOfDuration` writes it
        Assert.Equal(text, TestRunner.DurationText(nanoseconds));

    [Fact]
    public void A_tests_seed_is_the_runs_made_exclusive_or_with_the_fnv_1a_hash_of_its_name()
    {
        // Y11, Y12 (assumed there): the offset basis of FNV-1a for an empty name, and the hash of "a" its authors list
        Assert.Equal(0xCBF29CE484222325UL, TestRunner.SeedOf(0, ""));
        Assert.Equal(5UL ^ 0xAF63DC4C8601EC8CUL, TestRunner.SeedOf(5, "a"));
    }

    [Fact]
    public void Each_test_of_the_build_carries_its_line_its_bound_60_s_where_it_writes_none_its_name_its_tags_and_its_skip()
    {
        // Y16: the bound by default and the one a test writes after `within`, read from the build; Y18, Y27: the value of its name, which
        // `--filter` reads, its tags in the order written, none where it writes none, and the reason of its skip, the words in any order
        var compilation = Builder.Compile(SourceText.FromString("program.kz", "test \"a\" {\n}\n\ntest \"b\\u0041\" within 10min tags slow, net {\n}\n\n"
            + "test \"c\" skip \"needs a server\" tags net {\n}\n"), [], toolchain.Runtime, testBuild: true, tests: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        Assert.Equal([new TestEntry("\"a\"", 1, 60_000_000_000, "a", [], null), new TestEntry("\"b\\u0041\"", 4, 600_000_000_000, "bA", ["slow", "net"], null) { Index = "1" },
            new TestEntry("\"c\"", 7, 60_000_000_000, "c", ["net"], "needs a server") { Index = "2" }], compilation.Program.Tests);
        Assert.NotEqual(new TestEntry("\"a\"", 1, 1, "a", ["x", "y"], null), new TestEntry("\"a\"", 1, 1, "a", ["y", "x"], null)); // the tags in their order
        Assert.Empty(Builder.Compile(SourceText.FromString("program.kz", "test \"a\" {\n}\n"), [], toolchain.Runtime, testBuild: true).Program!.Tests); // a build of `run` runs no test
    }

    [Theory]
    [InlineData("test \"a\" within 0s {\n}\n", "bound-not-positive", 1)]
    [InlineData("test \"a\" within -1ms {\n}\n", "bound-not-positive", 1)]
    [InlineData("test \"a\" within 5 {\n}\n", "type-mismatch", 1)]
    [InlineData("test \"a\" within {\n}\n", "syntax", 1)]
    [InlineData("d = 1s\n\ntest \"a\" within d {\n}\n", "syntax", 3)]
    [InlineData("test \"a\" tags slow skip \"x\" within 0s {\n}\n", "bound-not-positive", 1)]
    [InlineData("test \"a\" slow {\n}\n", "braces-required", 1)]
    public void A_tests_bound_is_a_positive_duration_written_as_a_literal(string text, string id, int line)
    {
        // Y16, Y27 (assumed there: a literal alone, as the clause of U41 takes one), U40: after the other words too; a word after the name
        // that is none of the three is C1's
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild: true, tests: true);
        Assert.Contains((id, line), compilation.Diagnostics.Sorted.Select(d => (d.Id, d.Line)));
    }

    [Fact]
    public void The_built_program_runs_the_one_test_KURZ_TEST_names_by_its_index_and_every_test_without_it()
    {
        // Y12 (assumed there: the variable, its index, and the run of every test without it): the test's line and words, no counts, the
        // exit code 0 where it passed and 1 where it failed; a value that names no test ends the process before any test
        const string text = "test \"a\" {\n    print(\"in a\")\n}\n\ntest \"b\" {\n    print(\"in b\")\n    throw \"b fails\"\n}\n";
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild: true, tests: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, "test-variable");
        (int, string, string) Run(string? test)
        {
            var run = Processes.Capture(executable, [], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30),
                new Dictionary<string, string?> { ["KURZ_TRACE"] = "0", ["KURZ_LOG"] = null, ["KURZ_THREADS"] = null, [TestRunner.Variable] = test });
            return (run.Code, run.Output, run.Error);
        }

        Assert.Equal((0, "in a\ntest \"a\" ... ok\n", ""), Run("0"));
        Assert.Equal((1, "in b\ntest \"b\" ... FAILED (seed 0)\n    thrown \"b fails\" at program.kz:7\n", ""), Run("1"));
        Assert.Equal((1, "in a\ntest \"a\" ... ok\nin b\ntest \"b\" ... FAILED (seed 0)\n    thrown \"b fails\" at program.kz:7\n2 tests: 1 passed, 1 failed\n", ""), Run(null));
        foreach (var refused in new[] { "2", "x", "-1", "1 ", "18446744073709551616", "0.0", "0." })
        {
            Assert.Equal((1, "", $"error: test-variable ({refused})\n"), Run(refused));
        }
    }

    /// <summary>
    /// Issue K1224: a wait on the system that an actor of a test left is taken back at that test's end, in a process that runs every test. The
    /// call of the last test has no answer left to come, since an actor's restart waits for a call its own start keeps out (U22), and it is
    /// `deadlock` at once, where a wait still counted made it wait for its bound; a read of the pool that ends in the test after its own ends no
    /// wait, where it ended one in a heap that was freed. Windows has no `mkfifo` and no `sleep`, so the row of the accept alone runs there.
    /// </summary>
    [Theory]
    [InlineData("accept", "listener = TcpListener.Bind(\"127.0.0.1:0\") else {\n            IoError => return\n        }\n        match listener.Accept() {\n            TcpStream s => print(\"accepted\")\n            IoError e => print(e.Kind)\n        }", "")]
    [InlineData("child", "match Command.New(\"sleep\").Args([\"1\"]).Output() {\n            ProcessOutput o => print(\"ended\")\n            else => print(\"refused\")\n        }", "Environment.Sleep(1200ms)")]
    [InlineData("read", "match File.ReadAll(\"left.pipe\") {\n            Bytes b => print(\"read\")\n            IoError e => print(e.Kind)\n        }", "match File.WriteAll(\"left.pipe\", \"first\".Bytes) {\n        void => Environment.Sleep(50ms)\n        IoError e => check(e.Kind == IoKind.BrokenPipe)\n    }")]
    public void A_wait_that_a_test_left_is_none_of_the_tests_after_it_in_one_process(string name, string left, string then)
    {
        if (OperatingSystem.IsWindows() && name != "accept")
        {
            return;
        }

        var text = $$"""
            actor Left {
                pub void Go() {
                    {{left}}
                }
            }

            test "leaves a wait" {
                left = spawn Left()
                send left.Go()
                Environment.Sleep(300ms)
            }

            test "goes on" {
                {{then}}
            }

            actor Asked {
                mut Restarted? asker = null

                pub void Set(Restarted r) {
                    asker = r
                }

                pub int Ask() {
                    r = asker
                    if r != null {
                        return vouch r.Peek()
                    }

                    return 0
                }
            }

            actor Restarted(Asked Other) {
                int first = Other.Ask()

                pub int Peek() => 1

                pub void Fail() {
                    throw "fails"
                }

                pub int Get() => first
            }

            test "waits with nothing left to run" {
                asked = spawn Asked()
                restarted = spawn Restarted(asked)
                check(restarted.Get() == 0)
                asked.Set(restarted)
                send restarted.Fail()
                check(restarted.Get() == 0)
            }

            """.ReplaceLineEndings("\n");
        var compilation = Builder.Compile(SourceText.FromString("left.kz", text), [], toolchain.Runtime, testBuild: true, tests: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var folder = Directory.CreateTempSubdirectory("kurz-left-").FullName;
        try
        {
            if (!OperatingSystem.IsWindows())
            {
                using var pipe = System.Diagnostics.Process.Start("mkfifo", [Path.Combine(folder, "left.pipe")]);
                pipe.WaitForExit();
            }

            var run = Processes.Capture(toolchain.Build(compilation.Program, $"test-left-{name}"), [], folder, TimeSpan.FromSeconds(30),
                new Dictionary<string, string?> { ["KURZ_TRACE"] = "0", ["KURZ_LOG"] = null, ["KURZ_THREADS"] = null, [TestRunner.Variable] = null });
            var line = text[..text.IndexOf("return vouch", StringComparison.Ordinal)].Count(c => c == '\n') + 1; // the call that no answer can come to
            Assert.Equal($"test \"leaves a wait\" ... ok\ntest \"goes on\" ... ok\ntest \"waits with nothing left to run\" ... FAILED (seed 0)\n    deadlock at left.kz:{line}\n3 tests: 2 passed, 1 failed\n", run.Output.ReplaceLineEndings("\n"));
            Assert.Equal(1, run.Code);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void A_crash_an_attempt_holds_writes_its_log_line_where_the_one_test_of_the_process_failed_and_a_crash_none_holds_in_each()
    {
        // Y25: an `attempt` of the block, one inside another, of a function, of an actor and of a `retry`, in a test that passes and in one that
        // fails, and with a filter that names the category; the crash of the actor whose policy stops it is held by none, and is the control
        const string text = """
            int Fail(string why) {
                throw why
            }

            int Held() => attempt { return Fail("in a function") } else { Crashed c => 1 }

            actor Worker {
                pub int Holds() => attempt { return Fail("in an actor") } else { Crashed c => 1 }

                pub void Fails() {
                    throw "held by none"
                }
            }

            test "holds" {
                n = attempt {
                    m = attempt { return Fail("inner") } else { Crashed c => 1 }
                    return m + Held()
                } else {
                    Crashed c => 0
                }
                retry 3 as k {
                    if k < 3 {
                        throw "a try"
                    }

                    print("try {k}")
                } else {
                    print("no try")
                }
                w = spawn Worker()
                check n == 2 && w.Holds() == 1
            }

            test "fails" {
                attempt {
                    throw "held"
                } else {
                    Crashed c => throw "again"
                }
            }

            test "control" {
                w = spawn Worker() on crash stop
                send w.Fails()
                advance 1s
            }
            """;
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild: true, tests: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, "test-held-crashes");
        (int Code, string Output, string Error) Run(string? test, string? filter = null) => Processes.Capture(executable, [], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30),
            new Dictionary<string, string?> { ["KURZ_TRACE"] = "0", ["KURZ_LOG"] = filter, ["KURZ_THREADS"] = null, [TestRunner.Variable] = test });

        foreach (var filter in new[] { null, "Kurz.Actor=Debug" })
        {
            var holds = Run("0", filter);
            Assert.Equal((0, "try 3\ntest \"holds\" ... ok\n", ""), (holds.Code, holds.Output, holds.Error));
            var fails = Run("1", filter);
            Assert.Equal(1, fails.Code);
            Assert.Matches("^[^\n]*Z Error attempt\\{chain=[0-9a-f]{32}\\}: Kurz\\.Actor: attempt#[0-9]+ crashed: thrown \"held\" at program\\.kz:[0-9]+\n$", fails.Error);
            Assert.Contains("thrown \"again\"", fails.Output, StringComparison.Ordinal);
            var control = Run("2", filter);
            Assert.Equal(0, control.Code);
            Assert.Contains("Worker#", control.Error, StringComparison.Ordinal);
            Assert.Contains("crashed: thrown \"held by none\"", control.Error, StringComparison.Ordinal);
        }

        // P4: a filter that turns the category off keeps no line, a held crash's or another's
        Assert.Equal((1, "", ""), (Run("1", "Kurz.Actor=None").Code, Run("1", "Kurz.Actor=None").Error, Run("2", "Kurz.Actor=None").Error));

        // Y12: every test in one process, which no `KURZ_TEST` asked for: six crashes that an `attempt` held, and the control's
        Assert.Equal(7, Run(null).Error.Split('\n').Count(l => l.Contains("attempt#", StringComparison.Ordinal) || l.Contains("Worker#", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_held_crash_of_a_last_try_a_parallel_statement_or_a_child_is_silent_where_the_test_passes_and_one_of_the_values_or_of_a_started_program_is_not()
    {
        // Y25: the readings beside the ones of the test before; the values for the run (Y15) are computed in a process that runs no test
        var plain = Builder.Compile(SourceText.FromString("plain.kz", "attempt {\n    throw \"in a program\"\n} else {\n    Crashed c => print(\"held\")\n}\n"), [], toolchain.Runtime, testBuild: false);
        Assert.True(plain.Program is not null, string.Join("; ", plain.Diagnostics.Sorted));
        var started = toolchain.Build(plain.Program, "held-crash-started").Replace('\\', '/');
        var text = """
            int Fail(string why) {
                throw why
            }

            int Held() => attempt { return Fail("for the run") } else { Crashed c => 1 }

            data Config(int N)

            per run Config config = Config(Held())

            actor Passes {
                pub int Fails() {
                    return Fail("passed up")
                }
            }

            test "last try" {
                retry 2 {
                    throw "each try"
                } else {
                    print("no try")
                }
                check config.N == 1
            }

            test "parallel" {
                n = attempt {
                    parallel {
                        Fail("in a statement")
                        print("beside")
                    }

                    return 0
                } else {
                    Crashed c => 7
                }
                check n == 7
            }

            test "passed up" {
                n = attempt {
                    w = spawn Passes() on crash escalate
                    return w.Fails()
                } else {
                    Crashed c => 8
                }
                check n == 8
            }

            test "starts a program" {
                out = Command.New("STARTED").Output() else {
                    IoError e => throw "not started"
                    ExitError e => throw "ended with an error"
                }
                check out.Stderr.Count > 0
            }
            """.Replace("STARTED", started, StringComparison.Ordinal);
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild: true, tests: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, "test-held-shapes");
        using var output = new StringWriter();
        using var error = new StringWriter();

        // the JSON form, whose events hold what a test that passes wrote on both its streams, `no try` the control
        var code = Command.Tested(compilation.Program.Tests, compilation.Program.RunValues, executable, "program.kz", 5, 1, new TestOptions(null, [], [], false, true), output, error);
        Assert.Contains("4 tests: 4 passed, 0 failed, 0 not run", output.ToString(), StringComparison.Ordinal);
        Assert.Equal(0, code);
        Assert.Contains("no try", output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("crashed", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("crashed: thrown \"for the run\"", error.ToString(), StringComparison.Ordinal);
    }

    /// <summary>Y17: a test before the rows and one after them, a row that passes, one whose <c>check</c> fails and one whose value crashes.</summary>
    private const string Rows = "int Zero() => 0\n\ntest \"first\" {\n    check true\n}\n\ntest \"adds\" (int a, int b) tags math rows (1, 1), (1, 2),\n    (1 / Zero(), 0) {\n"
        + "    check a == b\n}\n\ntest \"off\" (string s) rows (\"x\"), (\"y\") skip \"why\" {\n    check s != \"\"\n}\n\ntest \"last\" {\n    check true\n}\n";

    private EmittedProgram RowsProgram()
    {
        var compilation = Builder.Compile(SourceText.FromString("rows.kz", Rows), [], toolchain.Runtime, testBuild: true, tests: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        return compilation.Program;
    }

    [Fact]
    public void Each_row_of_a_test_is_a_test_of_its_own_with_the_tags_and_the_bound_of_its_test()
    {
        // Y17: an entry for each row, named by the test's index and the row's (Y12), and one after them for the generated inputs, so that the test after the rows keeps its own index
        Assert.Equal([
            new TestEntry("\"first\"", 3, 60_000_000_000, "first", [], null) { Index = "0" },
            new TestEntry("\"adds\" (1, 1)", 7, 60_000_000_000, "adds", ["math"], null) { Index = "1.0", Row = "(1, 1)" },
            new TestEntry("\"adds\" (1, 2)", 7, 60_000_000_000, "adds", ["math"], null) { Index = "1.1", Row = "(1, 2)" },
            new TestEntry("\"adds\" (1 / Zero(), 0)", 7, 60_000_000_000, "adds", ["math"], null) { Index = "1.2", Row = "(1 / Zero(), 0)" },
            new TestEntry("\"adds\"", 7, 60_000_000_000, "adds", ["math"], null) { Index = "1.3", Inputs = true },
            new TestEntry("\"off\" (\"x\")", 12, 60_000_000_000, "off", [], "why") { Index = "2.0", Row = "(\"x\")" },
            new TestEntry("\"off\" (\"y\")", 12, 60_000_000_000, "off", [], "why") { Index = "2.1", Row = "(\"y\")" },
            new TestEntry("\"off\"", 12, 60_000_000_000, "off", [], "why") { Index = "2.2", Inputs = true },
            new TestEntry("\"last\"", 16, 60_000_000_000, "last", [], null) { Index = "3" }], RowsProgram().Tests);
        Assert.NotEqual(new TestEntry("\"a\" (1)", 1, 1, "a", [], null) { Index = "0.0", Row = "(1)" }, new TestEntry("\"a\" (1)", 1, 1, "a", [], null) { Index = "0.1", Row = "(1)" });
    }

    [Fact]
    public void KURZ_TEST_names_a_row_by_its_test_s_index_a_full_stop_and_its_own()
    {
        // Y12: both from 0; a row the test has not, a row of a test without rows, the index alone of a test with rows and any other text
        // is `test-variable`
        var executable = toolchain.Build(RowsProgram(), "row-variable");
        (int, string, string) Run(string? test)
        {
            var run = Processes.Capture(executable, [], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30),
                new Dictionary<string, string?> { ["KURZ_TRACE"] = "0", ["KURZ_LOG"] = null, ["KURZ_THREADS"] = null, [TestRunner.Variable] = test });
            return (run.Code, run.Output, run.Error);
        }

        Assert.Equal((0, "test \"first\" ... ok\n", ""), Run("0"));
        Assert.Equal((0, "test \"adds\" (1, 1) ... ok\n", ""), Run("1.0"));
        Assert.Equal((1, "test \"adds\" (1, 2) ... FAILED (seed 0)\n    check-failed \"a == b (1 == 2)\" at rows.kz:9\n", ""), Run("1.1"));
        Assert.Equal((1, "test \"adds\" (1 / Zero(), 0) ... FAILED (seed 0)\n    divide-by-zero at rows.kz:8\n", ""), Run("01.02"));
        Assert.Matches("^test \"adds\" \\.\\.\\. FAILED \\(seed 0\\)\n    check-failed \"a == b \\(-?[0-9]+ == -?[0-9]+\\)\" at rows\\.kz:9\n$", Run("1.3").Item2); // the generated inputs, by hand up to the first that fails
        Assert.Equal((0, "test \"last\" ... ok\n", ""), Run("3"));
        Assert.EndsWith("\n9 tests: 5 passed, 4 failed\n", Run(null).Item2, StringComparison.Ordinal); // each row and the inputs in one process, a skipped test's too
        foreach (var refused in new[] { "1", "2", "1.4", "0.0", "3.0", "4", "4.0", "1.", ".1", "1.1.1", "1..1", "1,1", "1.-1", "1.18446744073709551616", "" })
        {
            Assert.Equal((1, "", $"error: test-variable ({refused})\n"), Run(refused));
        }
    }

    [Fact]
    public void The_rows_of_a_test_each_give_a_line_and_its_generated_inputs_one_after_them()
    {
        // Y17 (proposed there): a skipped test's rows each a line, `--filter` by the test's name alone, which picks every row, an event's
        // name with the row after the test's, and the generated inputs one test with the name of theirs
        var program = RowsProgram();
        var executable = toolchain.Build(program, "row-lines");
        (int, string) Ran(TestOptions options)
        {
            using var output = new StringWriter();
            var code = TestRunner.Write(executable, program.Tests, "rows.kz", 0, 2, null, new Dictionary<string, string?> { ["KURZ_TRACE"] = "0" }, options, output);
            return (code, output.ToString());
        }

        Assert.Equal((1, """
            test "first" ... ok
            test "adds" (1, 1) ... ok
            test "adds" (1, 2) ... FAILED (seed 0)
                check-failed "a == b (1 == 2)" at rows.kz:9
            test "adds" (1 / Zero(), 0) ... FAILED (seed 0)
                divide-by-zero at rows.kz:8
            test "adds" ... FAILED (seed 0)
                check-failed "a == b (1 == 0)" at rows.kz:9
                input: (1, 0), the smallest found, at input 6 of 100
                help: add `(1, 0)` to the rows of the test
                help: `kurz test --seed 0 --filter "adds" rows.kz` repeats this run
            test "off" ("x") ... skipped (why)
            test "off" ("y") ... skipped (why)
            test "off" ... skipped (why)
            test "last" ... ok
            9 tests: 3 passed, 3 failed, 3 not run

            """.ReplaceLineEndings("\n")), Ran(TestOptions.None));
        Assert.Equal((0, "test \"last\" ... ok\n9 tests: 1 passed, 0 failed, 8 not run\n"), Ran(new TestOptions("last", [], [], false, false)));
        var (code, json) = Ran(new TestOptions("adds", [], [], false, true));
        var events = json.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal((1, 5), (code, events.Length));
        Assert.StartsWith("{\"type\":\"test\",\"name\":\"adds (1, 1)\",\"result\":\"passed\",", events[0], StringComparison.Ordinal);
        Assert.StartsWith("{\"type\":\"test\",\"name\":\"adds (1, 2)\",\"result\":\"failed\",", events[1], StringComparison.Ordinal);
        Assert.StartsWith("{\"type\":\"test\",\"name\":\"adds\",\"result\":\"failed\",", events[3], StringComparison.Ordinal);
        Assert.EndsWith(",\"inputs\":6,\"input\":\"(1, 0)\"}", events[3], StringComparison.Ordinal);
        Assert.EndsWith("\"output\":\"9 tests: 1 passed, 3 failed, 5 not run\"}", events[4], StringComparison.Ordinal);
        Assert.Equal("error: no test matches the filter ((1, 1))\n", TestRunner.Unmatched(program.Tests, new TestOptions("(1, 1)", [], [], false, false)));
    }

    [Theory]
    [InlineData("two words", "\"two words\"")]
    [InlineData(@"a\b c", @"""a\b c""")]
    [InlineData(@"ends in \", @"""ends in \\""")]
    [InlineData("a \"b\"", @"""a \""b\""""")]
    [InlineData("a \\\"b", @"""a \\\""b""")]
    public void A_word_in_a_command_for_Windows_is_read_whole_there(string word, string quoted) => Assert.Equal(quoted, TestOptions.QuotedOnWindows(word));

    [Fact]
    public void Equal_rows_each_run_and_a_row_names_a_value_or_leaves_one_to_its_default()
    {
        // Y17 (proposed there): a row is the arguments of a call (D11), and two equal rows are two tests
        var compilation = Builder.Compile(SourceText.FromString("pairs.kz", "test \"pairs\" (int a, int b = 1) rows (1, 1), (1, 1), (b: 2, a: 3), (1), (5) {\n    check a == b\n}\n"),
            [], toolchain.Runtime, testBuild: true, tests: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        using var output = new StringWriter();
        var code = TestRunner.Write(toolchain.Build(compilation.Program, "row-pairs"), compilation.Program.Tests, "pairs.kz", 0, 2, null, new Dictionary<string, string?> { ["KURZ_TRACE"] = "0" }, TestOptions.None, output);
        Assert.Equal((1, """
            test "pairs" (1, 1) ... ok
            test "pairs" (1, 1) ... ok
            test "pairs" (b: 2, a: 3) ... FAILED (seed 0)
                check-failed "a == b (3 == 2)" at pairs.kz:2
            test "pairs" (1) ... ok
            test "pairs" (5) ... FAILED (seed 0)
                check-failed "a == b (5 == 1)" at pairs.kz:2
            test "pairs" ... FAILED (seed 0)
                check-failed "a == b (1 == 0)" at pairs.kz:2
                input: (1, 0), the smallest found, at input 6 of 100
                help: add `(1, 0)` to the rows of the test
                help: `kurz test --seed 0 --filter "pairs" pairs.kz` repeats this run
            6 tests: 3 passed, 3 failed, 0 not run

            """.ReplaceLineEndings("\n")), (code, output.ToString()));
    }
}
