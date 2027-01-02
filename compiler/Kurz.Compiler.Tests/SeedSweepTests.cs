using System.Diagnostics;
using Kurz.Compiler.Build;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// Y22: <c>kurz test --seeds N</c> as a person runs it, and the order its runs are taken and read in. No case of the corpus shows it,
/// since a case's command has no option.
/// </summary>
public sealed class SeedSweepTests(Toolchain toolchain) : IClassFixture<Toolchain>, IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("kurz-seeds-").FullName;
    private readonly string cache = Directory.CreateTempSubdirectory("kurz-seeds-cache-").FullName;

    /// <summary>A test that three actors' order fails, the last sent running first, a value for the run, and a sample.</summary>
    private const string Orders = """
        data Base(int Value)

        actor Journal {
            mut string said = ""

            pub void Say(string word) {
                said = "{said}{word}"
            }

            pub string All() => said
        }

        actor Speaker(string word, Journal journal) {
            pub void Speak() {
                journal.Say(word)
            }
        }

        per run Base base = Base(42)

        /// ```
        /// check Twice(2) == 4
        /// ```
        int Twice(int n) => n * 2

        test "always" {
            print("ran")
            check Twice(3) == 6
        }

        test "a before b" {
            journal = spawn Journal()
            a = spawn Speaker("a", journal)
            b = spawn Speaker("b", journal)
            c = spawn Speaker("c", journal)
            send a.Speak()
            send b.Speak()
            send c.Speak()
            advance 1s
            check base.Value == 42
            check journal.All() != "cba"
        }

        """;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        Directory.Delete(cache, recursive: true);
    }

    private Dictionary<string, string?> Variables => new() { ["XDG_CACHE_HOME"] = cache, ["LOCALAPPDATA"] = cache, ["CI"] = null, ["KURZ_TRACE"] = "0", ["KURZ_THREADS"] = "2" };

    private (int Code, string Output, string Error) Kurz(Dictionary<string, string?> variables, params string[] arguments)
    {
        var (code, output, error) = Processes.Capture(CommandTests.Host, [CommandTests.Dll, "test", .. arguments], root, TimeSpan.FromMinutes(5), variables);
        Assert.Empty(Directory.EnumerateDirectories(cache, Place.Prefix + "*", SearchOption.AllDirectories));
        return (code, output.ReplaceLineEndings("\n"), error.ReplaceLineEndings("\n"));
    }

    private (int Code, string Output, string Error) Kurz(params string[] arguments) => Kurz(Variables, arguments);

    private void Written(string name, string text) => File.WriteAllText(Path.Combine(root, name), text.ReplaceLineEndings("\n"));

    /// <summary>The run of the test of the order alone under one seed, which the seeds 1 and 3 fail and 2 passes (Y11, by the test's name).</summary>
    private int Code(int seed) => Kurz("--seed", $"{seed}", "--filter", "a before b", "a.kz").Code;

    [Fact]
    public void A_sweep_names_the_first_seed_that_fails_alone_and_the_command_it_gives_repeats_that_run()
    {
        Written("a.kz", Orders);
        const int passing = 2;
        const int next = 3;
        Assert.Equal((0, 1), (Code(passing), Code(next)));
        var line = Array.IndexOf(Orders.ReplaceLineEndings("\n").Split('\n'), "    check journal.All() != \"cba\"") + 1;
        var words = $"    check-failed \"journal.All() != \\\"cba\\\" (cba != cba)\" at a.kz:{line}\n";
        var expected = $"test \"a before b\" ... FAILED (seed {next})\n{words}    help: `kurz test --seed {next} --filter \"a before b\" a.kz` repeats this run\n";
        foreach (var jobs in new[] { "1", "7" })
        {
            Assert.Equal((1, $"test \"always\" ... ok (100 seeds)\n    ran\n{expected}test \"Twice (line 21)\" ... ok (100 seeds)\n3 tests: 2 passed, 1 failed, 0 not run\n", ""), Kurz("--seed", $"{passing}", "--seeds", "100", "--jobs", jobs, "a.kz"));
        }

        Assert.Equal((1, $"test \"a before b\" ... FAILED (seed {next})\n{words}3 tests: 0 passed, 1 failed, 2 not run\n", ""), Kurz("--seed", $"{next}", "--filter", "a before b", "a.kz"));
        var (_, json, _) = Kurz("--seed", $"{passing}", "--seeds", "100", "--format", "json", "a.kz");
        Assert.Contains($"\"seed\":\"{next}\",\"output\":", json, StringComparison.Ordinal);
        Assert.Contains($",\"runs\":{next - passing + 1}}}\n", json, StringComparison.Ordinal);
        Assert.Contains(",\"output\":\"ran\\n\",\"runs\":100}\n", json, StringComparison.Ordinal);
    }

    [Fact]
    public void With_a_count_of_threads_of_1_no_seed_changes_the_order_and_a_callers_KURZ_SEED_reaches_no_test()
    {
        Written("a.kz", Orders);
        const int failing = 1;
        const int passing = 2;
        Assert.Equal((1, 0), (Code(failing), Code(passing)));
        var one = Variables;
        one["KURZ_THREADS"] = "1";
        Assert.Equal((0, "test \"a before b\" ... ok (100 seeds)\n3 tests: 1 passed, 0 failed, 2 not run\n", ""), Kurz(one, "--seed", "1", "--seeds", "100", "--filter", "a before b", "a.kz"));
        var stray = Variables;
        stray["KURZ_SEED"] = $"{failing}";
        Assert.Equal(0, Kurz(stray, "--seed", $"{passing}", "--filter", "a before b", "a.kz").Code);
    }

    [Fact]
    public void A_skipped_test_and_a_sample_its_build_decides_name_no_seeds()
    {
        Written("a.kz", "/// ```error unknown-name\n/// Nothing()\n/// ```\nint Two() => 2\n\ntest \"away\" skip \"no server\" {\n    check false\n}\n\ntest \"two\" {\n    check Two() == 2\n}\n");
        Assert.Equal((0, "test \"away\" ... skipped (no server)\ntest \"two\" ... ok (1 seed)\ntest \"Two (line 1)\" ... ok\n3 tests: 2 passed, 0 failed, 1 not run\n", ""), Kurz("--seeds", "1", "--allow-skips", "a.kz"));
    }

    [Fact]
    public void A_value_for_the_run_is_computed_again_for_each_seed_and_its_failure_under_one_fails_the_test_there()
    {
        // the second time it is computed, under the seed 6, the value finds the file that the first time left
        Written("a.kz", "data Base(int Value)\n\nBase Load() {\n    made = File.Exists(\"made\") else {\n        IoError e => throw \"no answer\"\n    }\n    if made {\n        throw \"made already\"\n    }\n\n    File.WriteAll(\"made\", \"x\".Bytes) else {\n        IoError e => throw \"no file\"\n    }\n    return Base(1)\n}\n\nper run Base base = Load()\n\ntest \"reads\" {\n    check base.Value == 1\n}\n");
        var (code, output, error) = Kurz("--seed", "5", "--seeds", "3", "--jobs", "1", "a.kz");
        Assert.Equal((1, ""), (code, error));
        Assert.StartsWith("test \"reads\" ... FAILED (seed 6)\n    the value for the run `base` failed under this seed, so the test did not run:\n", output, StringComparison.Ordinal);
        Assert.Contains("made already", output, StringComparison.Ordinal);
        Assert.EndsWith("    help: `kurz test --seed 6 --filter \"reads\" a.kz` repeats this run\n1 test: 0 passed, 1 failed, 0 not run\n", output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_name_a_shell_would_read_is_not_put_into_the_command_that_repeats_the_run()
    {
        Written("a.kz", "test \"costs $HOME\" {\n    check false\n}\n");
        var (code, output, _) = Kurz("--seed", "18446744073709551615", "--seeds", "3", "--filter", "costs", "a.kz");
        Assert.Equal(1, code);
        Assert.Contains("    help: `kurz test --seed 18446744073709551615 --filter \"costs\" a.kz` repeats this run\n", output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("2147483648")]
    [InlineData("ten")]
    public void A_count_that_is_none_is_refused(string count) => Assert.Equal((1, "", $"error: seeds ({count})\n"), Kurz("--seeds", count, "a.kz"));

    [Fact]
    public void What_does_not_go_with_a_sweep_is_refused_before_the_build()
    {
        Directory.CreateDirectory(Path.Combine(root, "cases"));
        Written("cases/a.kz", "test \"a\" {\n    check true\n}\n");
        Assert.Equal((1, "", "error: --seeds takes a program, not case files\n  help: name one file with `test` blocks, or a folder that holds project.kz\n"), Kurz("--seeds", "2", "cases"));
        Assert.Equal((1, "", "error: seeds (not with --mutate)\n  note: a sweep holds the program as it is to many seeds, and --mutate holds changed programs to one\n  help: run the two one after the other\n"), Kurz("--mutate", "--seeds", "2", "a.kz"));
        Assert.Equal((1, "", "error: accept (not with --seeds)\n  note: a snapshot stores one text, and a test can give another under each seed\n  help: store the texts under one seed with --accept, and run --seeds against them\n"), Kurz("--seeds", "2", "--accept", "a.kz"));
    }

    /// <summary>
    /// Y22: the counts of what ended and the number of the signal, whether the interrupt comes while a test runs or while a value for the run (Y15) is
    /// computed, which is not blamed (issue K1368); what the code of the value wrote before it is shown.
    /// </summary>
    [Theory]
    [InlineData("", "2", "test \"quick\" ... ok (2 seeds)\n2 tests: 1 passed, 0 failed, 1 not run\n", "")]
    [InlineData("per run", "2", "1 test: 0 passed, 0 failed, 1 not run\n", "computing\n")]
    [InlineData("per run", "2 --format json", "{\"type\":\"summary\",\"name\":\"a.kz\",\"result\":\"failed\",\"ms\":N,\"seed\":\"5\",\"output\":\"1 test: 0 passed, 0 failed, 1 not run\"}\n", "computing\n")]
    public void An_interrupt_ends_a_sweep_with_the_counts_of_what_ended(string at, string options, string counts, string said)
    {
        if (OperatingSystem.IsWindows())
        {
            return; // no signal reaches one process there
        }

        Written("a.kz", at.Length == 0
            ? "test \"quick\" {\n    check true\n}\n\ntest \"slow\" {\n    File.WriteAll(\"started\", \"x\".Bytes) else {\n        IoError e => return\n    }\n    Environment.Sleep(50s)\n}\n"
            : "data Waits(int Of)\n\nWaits Waited() {\n    eprint(\"computing\")\n    File.WriteAll(\"started\", \"x\".Bytes) else {\n        IoError e => return Waits(0)\n    }\n    Environment.Sleep(50s)\n    return Waits(1)\n}\n\nper run Waits Slow = Waited()\n\ntest \"one\" {\n    check Slow.Of == 1\n}\n");
        var start = new ProcessStartInfo(CommandTests.Host) { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in (string[])[CommandTests.Dll, "test", "--seed", "5", "--jobs", "1", "--seeds", .. options.Split(' '), "a.kz"])
        {
            start.ArgumentList.Add(argument);
        }

        foreach (var (name, value) in Variables)
        {
            start.Environment[name] = value;
        }

        using var run = Process.Start(start)!;
        Assert.True(SpinWait.SpinUntil(() => File.Exists(Path.Combine(root, "started")), TimeSpan.FromMinutes(1)));
        using var sent = Process.Start("kill", ["-INT", run.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
        Assert.Equal(counts, System.Text.RegularExpressions.Regex.Replace(run.StandardOutput.ReadToEnd(), "\"ms\":[0-9]+", "\"ms\":N"));
        run.WaitForExit();
        Assert.Equal((130, said), (run.ExitCode, run.StandardError.ReadToEnd()));
        Assert.Empty(Directory.EnumerateDirectories(cache, Place.Prefix + "*", SearchOption.AllDirectories));
    }

    private static TestEntry Entry(string name) => new($"\"{name}\"", 1, TestRunner.DefaultBound, name, [], null);

    [Fact]
    public void The_lowest_failing_seed_is_read_though_a_higher_one_failed_before_it_and_no_seed_after_a_failure_starts()
    {
        // eight jobs: the seed 5 fails first, and 3 and the seeds after 5 end once the second test runs, which starts only where that failure
        // ended the first one's seeds, so that no count hangs on how fast the threads are
        using var second = new ManualResetEventSlim();
        var started = 0;
        var shown = new List<(int, TestResult)>();
        new SeedSweep(1000, 10, "a.kz", "").Run([Entry("a"), Entry("b")], 8, (test, k) =>
        {
            Interlocked.Increment(ref started);
            if (test == 1)
            {
                second.Set();
            }
            else if (k is 3 or > 5)
            {
                Assert.True(second.Wait(TimeSpan.FromSeconds(30)));
            }

            var fails = test == 0 && k is 3 or 5;
            return new TestResult(!fails, [$"{k}"], "", "", 2);
        }, (i, result) => shown.Add((i, result)));
        Assert.Equal([0, 1], shown.Select(s => s.Item1));
        var (failed, passed) = (shown[0].Item2, shown[1].Item2);
        Assert.Equal((false, 13UL, 4), (failed.Passed, failed.Seed, failed.Runs));
        Assert.Equal(["3", "help: `kurz test --seed 13 --filter \"a\" a.kz` repeats this run"], failed.Words);
        Assert.Equal((true, 10UL, 1000, "0", 2000L), (passed.Passed, passed.Seed, passed.Runs, passed.Words[0], passed.Ms));
        Assert.InRange(started, 1004, 1200); // the seeds of the first test end soon after its failure
    }

    [Fact]
    public void The_values_for_the_run_are_computed_once_for_each_seed()
    {
        var asked = new List<ulong>();
        using var values = new SweepValues(seed =>
        {
            lock (asked)
            {
                asked.Add(seed);
            }

            return null;
        });
        Parallel.For(0, 64, i => values.Of((ulong)(i % 4)));
        Assert.Equal([0UL, 1, 2, 3], asked.Order().ToList());
    }

    [Fact]
    public void The_built_program_reads_the_runs_seed_from_KURZ_SEED_and_the_builds_without_it()
    {
        var compilation = Builder.Compile(SourceText.FromString("program.kz", "test \"b\" {\n    throw \"b fails\"\n}\n"), [], toolchain.Runtime, testBuild: true, tests: true, seed: 9);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, "seed-variable");
        (int, string, string) Run(string? seed)
        {
            var run = Processes.Capture(executable, [], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30),
                new Dictionary<string, string?> { ["KURZ_TRACE"] = "0", ["KURZ_LOG"] = null, ["KURZ_THREADS"] = null, [TestRunner.Variable] = "0", [TestRunner.SeedVariable] = seed });
            return (run.Code, run.Output, run.Error);
        }

        Assert.Equal((1, "test \"b\" ... FAILED (seed 9)\n    thrown \"b fails\" at program.kz:2\n", ""), Run(null));
        Assert.Equal((1, "test \"b\" ... FAILED (seed 18446744073709551615)\n    thrown \"b fails\" at program.kz:2\n", ""), Run("18446744073709551615"));
        foreach (var refused in new[] { "18446744073709551616", "99999999999999999999", "-1", "1 ", "x" })
        {
            Assert.Equal((1, "", $"error: seed-variable ({refused})\n"), Run(refused));
        }
    }
}
