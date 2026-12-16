using Kurz.Compiler.Build;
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
        // Y3 (the reading of issue 39, comment 7762969548; assumed: the words): the write of the second test's block throws, which ends the
        // schedule; the command writes its own error, the counts of the one test whose block stands with none not run, and ends with 1
        var compilation = Builder.Compile(SourceText.FromString("program.kz", "test \"a\" {\n}\n\ntest \"b\" {\n}\n\ntest \"c\" {\n}\n"), [], toolchain.Runtime, testBuild: true, tests: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, "run-throws");
        using var output = new ThrowsOnce(1);
        using var error = new StringWriter();
        var code = Command.Tested(compilation.Program.Tests, executable, "program.kz", 5, 1, output, error);
        Assert.Equal(
            (1, "test \"a\" ... ok\n1 test: 1 passed, 0 failed, 0 not run\n", "error: the run of the tests ended before its last test\n  note: the output is closed\n  help: the counts are those of the tests run before it\n"),
            (code, output.ToString(), error.ToString()));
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

    private static readonly TestEntry Seventh = new("\"a\"", 7, TestRunner.DefaultBound);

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
        Assert.Equal(["call-timeout \"timed out after 2s500ms\" at f.kz:7"], own.Words);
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
        Assert.Equal("1 test: 1 passed, 0 failed, 0 not run\n", TestRunner.Summary(1, 1));
        Assert.Equal("3 tests: 1 passed, 2 failed, 0 not run\n", TestRunner.Summary(3, 1));
    }

    [Theory]
    [InlineData(60_000_000_000, "1min")]
    [InlineData(90_000_000_000, "1min30s")]
    [InlineData(2_000_000_000, "2s")]
    [InlineData(300_000_000, "300ms")]
    [InlineData(600_000_000_000, "10min")]
    [InlineData(1, "1ns")]
    [InlineData(1_001_000, "1ms1us")]
    [InlineData(90_000_000_000_000, "1days1h")]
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
    public void Each_test_of_the_build_carries_its_line_and_its_bound_60_s_where_it_writes_none()
    {
        // Y16: the bound by default and the one a test writes after `within`, read from the build
        var compilation = Builder.Compile(SourceText.FromString("program.kz", "test \"a\" {\n}\n\ntest \"b\" within 10min {\n}\n"), [], toolchain.Runtime, testBuild: true, tests: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        Assert.Equal([new TestEntry("\"a\"", 1, 60_000_000_000), new TestEntry("\"b\"", 4, 600_000_000_000)], compilation.Program.Tests);
        Assert.Empty(Builder.Compile(SourceText.FromString("program.kz", "test \"a\" {\n}\n"), [], toolchain.Runtime, testBuild: true).Program!.Tests); // a build of `run` runs no test
    }

    [Theory]
    [InlineData("test \"a\" within 0s {\n}\n", "bound-not-positive", 1)]
    [InlineData("test \"a\" within -1ms {\n}\n", "bound-not-positive", 1)]
    [InlineData("test \"a\" within 5 {\n}\n", "type-mismatch", 1)]
    [InlineData("test \"a\" within {\n}\n", "syntax", 1)]
    [InlineData("d = 1s\n\ntest \"a\" within d {\n}\n", "syntax", 3)]
    [InlineData("test \"a\" tags slow {\n}\n", "braces-required", 1)]
    public void A_tests_bound_is_a_positive_duration_written_as_a_literal(string text, string id, int line)
    {
        // Y16, Y27 (assumed there: a literal alone, as the clause of U41 takes one), U40: another word after the name is C1's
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
        foreach (var refused in new[] { "2", "x", "-1", "1 ", "18446744073709551616" })
        {
            Assert.Equal((1, "", $"error: test-variable ({refused})\n"), Run(refused));
        }
    }
}
