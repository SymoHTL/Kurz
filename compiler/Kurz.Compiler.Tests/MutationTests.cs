using System.Diagnostics;
using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// Y21: <c>kurz test --mutate</c> as a person runs it, in a folder of its own, and the copies of that folder it runs in. No case of the
/// corpus shows it, since a case's command has no option.
/// </summary>
public sealed class MutationTests(Toolchain toolchain) : IClassFixture<Toolchain>, IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("kurz-mutate-").FullName;
    private readonly string cache = Directory.CreateTempSubdirectory("kurz-mutate-cache-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        Directory.Delete(cache, recursive: true);
    }

    private void Written(string name, string text)
    {
        var path = Path.Combine(root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private Dictionary<string, string?> Variables => new() { ["XDG_CACHE_HOME"] = cache, ["LOCALAPPDATA"] = cache, ["CI"] = null };

    private (int Code, string Output, string Error) Kurz(params string[] arguments)
    {
        var (code, output, error) = Processes.Capture(CommandTests.Host, [CommandTests.Dll, "test", "--seed", "5", "--mutate", .. arguments], root, TimeSpan.FromMinutes(5), Variables);
        Assert.Empty(Directory.EnumerateDirectories(cache, Place.Prefix + "*", SearchOption.AllDirectories)); // the copies go with the run
        return (code, output.ReplaceLineEndings("\n"), System.Text.RegularExpressions.Regex.Replace(error.ReplaceLineEndings("\n"), "took [0-9]+ ms", "took N ms"));
    }

    [Fact]
    public void Each_change_has_its_line_a_survivor_ends_with_1_and_the_same_tests_with_the_missing_check_end_with_0()
    {
        const string Program = "bool Adult(int age) => age >= Limit(age)\n\nint Limit(int age) {\n    n = age / 1000\n    return 18 + n\n}\n\n";
        Written("a.kz", Program + "test \"adult\" {\n    check Adult(30)\n    check !Adult(3)\n}\n");
        Assert.Equal((1, """
            mutant a.kz:1:28 survived: `>=` changed to `>`
                bool Adult(int age) => age >= Limit(age)
                no test failed
            mutant a.kz:1:28 caught by test "adult": `>=` changed to `<`
            mutant a.kz:4:5 refused: `n = age / 1000` taken out
                a.kz:5: unknown-name: no `n` is visible here (V10)
            mutant a.kz:4:13 caught by test "adult": `/` changed to `*`
            mutant a.kz:4:15 refused: `1000` changed to `0`
                a.kz:4: constant-divide-by-zero: `/` by a constant zero can never succeed (T25)
            mutant a.kz:5:12 caught by test "adult": `18` changed to `0`
            mutant a.kz:5:15 survived: `+` changed to `-`
                return 18 + n
                no test failed
            7 mutants: 3 caught, 2 survived, 2 refused, 0 failed to run, 0 not run (seed 5)

            """.ReplaceLineEndings("\n"), "7 mutants; the tests took N ms with no change\nhelp: `kurz test --mutate --seed 5 a.kz` repeats this run\n"), Kurz("a.kz"));

        Written("b.kz", "bool Adult(int age) => age >= 18\n\ntest \"adult\" {\n    check Adult(18)\n    check !Adult(17)\n}\n");
        var (code, output, _) = Kurz("--format", "json", "b.kz");
        Assert.Equal(0, code);
        Assert.Contains("\"type\":\"mutant\",\"name\":\"b.kz:1:28: `\\u003E=` changed to `\\u003E`\",\"result\":\"caught\"".Replace("\\u003E", ">", StringComparison.Ordinal), output.Replace("\\u003E", ">", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains("\"output\":\"3 mutants: 3 caught, 0 survived, 0 refused, 0 failed to run, 0 not run (seed 5)\"", output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_change_that_leaves_a_variable_unread_builds_and_its_tests_run()
    {
        // V5, Y21: the default build warns of the variable that the change leaves, so the change is no refused one
        Written("a.kz", "void Told(int n) => print(n)\n\nint Two() {\n    n = Seven()\n    Told(n)\n    return 2\n}\n\nint Seven() => 7\n\ntest \"two\" {\n    check Two() == 2\n}\n");
        var (code, output, error) = Kurz("a.kz");
        Assert.True(code == 1, output + error);
        Assert.Contains("mutant a.kz:5:5 survived: `Told(n)` taken out\n", output, StringComparison.Ordinal);
    }

    [Fact]
    public void The_program_of_a_change_has_the_grants_of_the_folder()
    {
        Written("project.kz", "allow raw\n");
        Written("a.kz", "int One() {\n    x = 1\n    raw {\n        return *&x\n    }\n}\n\ntest \"one\" {\n    check One() == 1\n}\n");
        var (code, output, _) = Kurz();
        Assert.Equal((0, "2 mutants: 1 caught, 0 survived, 1 refused, 0 failed to run, 0 not run (seed 5)"), (code, output.TrimEnd().Split('\n')[^1]));
    }

    [Fact]
    public void A_run_that_checked_nothing_or_whose_tests_fail_with_no_change_ends_with_1_and_no_mutant()
    {
        Written("none.kz", "int Same(int a) => a\n\ntest \"same\" {\n    check Same(2) == 2\n}\n");
        Assert.Equal((1, "", "error: nothing to mutate in none.kz\n  note: a run that checked nothing is no pass (Y4, Y21)\n"), Kurz("none.kz"));

        Written("red.kz", "int Two() => 2\n\ntest \"two\" {\n    check Two() == 3\n}\n");
        Assert.Equal((1, "", "error: a test fails with no change made, so no mutant ran\ntest \"two\" ... FAILED (seed 5)\n    check-failed \"Two() == 3 (2 == 3)\" at red.kz:4\n"), Kurz("red.kz"));

        Written("skip.kz", "int Two() => 2\n\ntest \"two\" skip \"slow\" {\n    check Two() == 2\n}\n");
        Assert.Equal((1, "", "error: every picked test is skipped, so no mutant ran\n"), Kurz("--allow-skips", "skip.kz"));

        Written("half.kz", "int Two() => 2\n\ntest \"two\" {\n    check Two() == 2\n}\n\ntest \"slow\" skip \"not here\" {\n    check false\n}\n");
        Assert.Equal((1, "", "error: a picked test is skipped, so no mutant ran\ntest \"slow\" ... skipped (not here)\n  help: --allow-skips runs the mutants against the other tests\n"), Kurz("half.kz"));
        Assert.Equal((0, "mutant half.kz:1:14 caught by test \"two\": `2` changed to `0`\n1 mutant: 1 caught, 0 survived, 0 refused, 0 failed to run, 0 not run (seed 5)\n", "1 mutant; the tests took N ms with no change\n"), Kurz("--allow-skips", "half.kz"));

        Written("cases/a.kz", "test \"a\" {\n    check true\n}\n");
        Assert.Equal((1, "", "error: --mutate takes a program, not case files\n  help: name one file with `test` blocks, or a folder that holds project.kz\n"), Kurz("cases"));
        Assert.Equal((1, "", "error: accept (not with --mutate)\n  note: the text of a changed program is never stored\n  help: store the texts with --accept first, then run --mutate\n"), Kurz("--accept", "none.kz"));
    }

    [Fact]
    public void What_a_changed_program_does_to_its_files_reaches_no_file_of_the_person_and_no_other_change()
    {
        // the guard turned, the program writes over the file it reads: a copy not put back would fail the test of every change after it
        Written("a.kz", "bool Never() => false\n\nint Read() {\n    if Never() {\n        File.WriteAll(\"data.txt\", \"gone\".Bytes) else {\n            IoError e => return 1\n        }\n    }\n\n    bytes = File.ReadAll(\"data.txt\") else {\n        IoError e => return 2\n    }\n\n    return bytes.Count\n}\n\nint Unused() => 7\n\ntest \"reads\" {\n    check Read() == 5\n}\n");
        Written("data.txt", "hello");
        var (code, output, error) = Kurz("--jobs", "1", "a.kz");
        Assert.True(code == 1, output + error);
        Assert.Contains("caught by test \"reads\": `false` changed to `true`\n", output, StringComparison.Ordinal);
        Assert.Contains("caught by test \"reads\": the condition `Never()` turned\n", output, StringComparison.Ordinal);
        Assert.Contains("survived: `7` changed to `0`\n", output, StringComparison.Ordinal);
        Assert.Equal("hello", File.ReadAllText(Path.Combine(root, "data.txt")));
    }

    [Fact]
    public void A_sample_catches_what_every_test_let_pass_and_a_program_of_samples_alone_is_mutated()
    {
        Written("a.kz", "/// ```\n/// check Two() == 2\n/// ```\nint Two() => 2\n");
        var (code, output, error) = Kurz("a.kz");
        Assert.True(code == 0, output + error);
        Assert.StartsWith("mutant a.kz:4:14 caught by test \"Two (line 1)\": `2` changed to `0`\n", output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_lint_of_a_sample_fails_the_run_with_no_change_under_warnings_as_errors()
    {
        Written("a.kz", "/// ```\n/// check Md5.Hash(Bytes()).Count == 16 * One()\n/// ```\nint One() => 1\n");
        Assert.Equal(0, Kurz("a.kz").Code);
        var (code, output, error) = Kurz("--warnings-as-errors", "a.kz");
        Assert.Equal((1, ""), (code, output));
        Assert.StartsWith("error: a test fails with no change made, so no mutant ran\n", error, StringComparison.Ordinal);
        Assert.Contains("a.kz:2: md5-insecure: ", error, StringComparison.Ordinal);
    }

    [Fact]
    public void The_help_line_quotes_a_filter_as_the_shell_reads_it()
    {
        Written("a.kz", "int Two() => 2\n\ntest \"it's $two\" {\n    check Two() < 3\n}\n");
        var quoted = OperatingSystem.IsWindows() ? "\"it's $two\"" : "'it'\\''s $two'";
        Assert.EndsWith($"help: `kurz test --mutate --seed 5 --filter {quoted} a.kz` repeats this run\n", Kurz("--filter", "it's $two", "a.kz").Error, StringComparison.Ordinal);
    }

    [Fact]
    public void A_snapshot_that_differs_and_a_value_for_the_run_that_fails_catch_a_change()
    {
        Written("a.kz", "int Two() => 2\n\ndata Halves(int Of)\n\nper run Halves Start = Halves(10 / Two())\n\ntest \"two\" {\n    check snapshot(Start.Of, \"5\")\n}\n");
        var (code, output, error) = Kurz("a.kz");
        Assert.True(code == 0, output + error);
        Assert.Contains("caught by the value for the run `Start`: `2` changed to `0`\n", output, StringComparison.Ordinal);
        Assert.Contains("caught by test \"two\": `/` changed to `*`\n", output, StringComparison.Ordinal);
    }

    [Fact]
    public void An_interrupt_ends_the_run_with_its_counts_removes_the_copies_and_catches_nothing()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // no call sends one process an interrupt there
        }

        Written("a.kz", "int Turns() => 1\n\nvoid Wait(int turns) {\n    mut i = 0\n    while i < turns {\n        i = i + 1\n    }\n}\n\ntest \"waits\" {\n    Wait(Turns())\n}\n");
        using var run = Started();
        Assert.Matches("^7 mutants; ", run.StandardError.ReadLine()); // the changes run from here; two of them never end
        var lines = new List<string>();
        while (run.StandardOutput.ReadLine() is { } line)
        {
            lines.Add(line);
            if (lines.Count == 1)
            {
                Interrupt(run);
            }
        }

        run.WaitForExit();
        Assert.Equal(130, run.ExitCode);
        Assert.Matches("^7 mutants: .* [1-9] not run \\(seed 5\\)$", lines[^1]);
        Assert.DoesNotContain(lines, l => l.Contains("taken out", StringComparison.Ordinal) && l.Contains("caught", StringComparison.Ordinal));
        Assert.Empty(Directory.EnumerateDirectories(cache, Place.Prefix + "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void An_interrupt_of_the_tests_with_no_change_says_that_no_mutant_ran_and_blames_no_test()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // no call sends one process an interrupt there
        }

        // the first test says that it runs and never ends; the second would run for its whole bound too
        Written("a.kz", "int Step() => 0\n\nvoid Wait() {\n    mut i = 0\n    while i < 1 {\n        i = i + Step()\n    }\n}\n\ntest \"first\" {\n    File.WriteAll(\"started\", \"x\".Bytes) else {\n        IoError e => return\n    }\n    Wait()\n}\n\ntest \"second\" {\n    Wait()\n}\n");
        using var run = Started("--jobs", "1");
        Assert.True(SpinWait.SpinUntil(() => Directory.EnumerateFiles(cache, "started", SearchOption.AllDirectories).Any(), TimeSpan.FromMinutes(1)));
        var clock = Stopwatch.StartNew();
        Interrupt(run);
        Assert.Matches("^[0-9]+ mutants: 0 caught, 0 survived, 0 refused, 0 failed to run, [1-9][0-9]* not run \\(seed 5\\)\n$", run.StandardOutput.ReadToEnd());
        run.WaitForExit();
        Assert.Equal((130, ""), (run.ExitCode, run.StandardError.ReadToEnd()));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(50), "the second test ran after the interrupt"); // its bound is 60 s
        Assert.Empty(Directory.EnumerateDirectories(cache, Place.Prefix + "*", SearchOption.AllDirectories));
    }

    private Process Started(params string[] options)
    {
        var start = new ProcessStartInfo(CommandTests.Host) { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in (string[])[CommandTests.Dll, "test", "--seed", "5", "--mutate", .. options.Length > 0 ? options : ["--jobs", "2"], "a.kz"])
        {
            start.ArgumentList.Add(argument);
        }

        foreach (var (name, value) in Variables)
        {
            start.Environment[name] = value;
        }

        return Process.Start(start)!;
    }

    private static void Interrupt(Process run)
    {
        using var sent = Process.Start("kill", ["-INT", run.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
        sent.WaitForExit();
    }

    [Theory]
    [InlineData(60, 1, 20_000)] // at least 20 s
    [InlineData(60, 10_000, 50_000)] // five times what it took
    [InlineData(60, 30_000, 60_000)] // never more than its own bound
    [InlineData(5, 1, 5_000)]
    public void A_test_has_five_times_its_time_with_no_change_at_least_20_s_and_never_more_than_its_own_bound(long bound, long took, long within) =>
        Assert.Equal(within * 1_000_000, MutationRun.Within(bound * 1_000_000_000, took));

    [Fact]
    public void A_test_that_outlasts_its_bound_catches_a_change_by_it_and_the_first_test_that_fails_is_the_one_named()
    {
        Written("a.kz", "int Count(int limit) {\n    mut n = 0\n    while n < limit {\n        n = n + 1\n    }\n\n    return n\n}\n\ntest \"counts\" within 2s {\n    check Count(3) == 3\n}\n\ntest \"again\" {\n    check Count(3) == 3\n}\n");
        var (code, output, error) = Kurz("--filter", "counts", "a.kz");
        Assert.True(code == 1, output + error);
        Assert.Contains("mutant a.kz:4:9 caught by the bound of time of test \"counts\": `n = n + 1` taken out\n", output, StringComparison.Ordinal);
        Assert.Contains("mutant a.kz:3:13 caught by test \"counts\": `<` changed to `>=`\n", output, StringComparison.Ordinal);
        Assert.Contains("note: 1 of the 2 tests did not run, and one of them may catch a mutant that survived\nhelp: `kurz test --mutate --seed 5 --filter \"counts\" a.kz` repeats this run\n", error, StringComparison.Ordinal);
        (_, output, error) = Kurz("a.kz");
        Assert.DoesNotContain("\"again\"", output, StringComparison.Ordinal); // the first test that fails ended the run of each change
        Assert.DoesNotContain("did not run", error, StringComparison.Ordinal);
    }

    [Fact]
    public void A_run_whose_every_change_the_checker_refuses_ends_with_1()
    {
        Written("a.kz", "int Same(int a) {\n    n = a\n    return n\n}\n\ntest \"same\" {\n    check Same(2) == 2\n}\n");
        Assert.Equal(
            (1, "mutant a.kz:2:5 refused: `n = a` taken out\n    a.kz:3: unknown-name: no `n` is visible here (V10)\n1 mutant: 0 caught, 0 survived, 1 refused, 0 failed to run, 0 not run (seed 5)\n", "1 mutant; the tests took N ms with no change\nerror: no mutant ran in a.kz, the checker refused all 1\n"),
            Kurz("a.kz"));
    }

    /// <summary>The run of <paramref name="text"/>'s changes itself, its programs built by <paramref name="building"/> and its samples made with <paramref name="change"/>.</summary>
    private (int Code, string Output, string Error) Run(string text, Action<EmittedProgram, string, string> building, Func<ProgramSyntax, ProgramSyntax>? change = null, string? folder = null, StringWriter? taking = null)
    {
        var source = SourceText.FromString("a.kz", text);
        var samples = DocSamples.Of(source, files: false);
        Compilation Compiled(Mutant? mutant) => Builder.Compile(source, [], toolchain.Runtime, testBuild: true, tests: true, change: mutant is null ? null : tree => Mutants.With(tree, mutant));
        var program = Compiled(null).Program;
        var place = Directory.CreateDirectory(Path.Combine(cache, "place")).FullName;
        var build = new MutationBuild(Compiled, building, samples.Count == 0 ? null : (m, copy) => new DocSamples(source, toolchain.Runtime, toolchain.Clang, new CaseOptions(false, false, Builder.HostCpu, false, 5, 1, TestOptions.None), place, m is null ? null : change, copy));
        using var output = taking ?? new StringWriter();
        using var error = new StringWriter();
        var code = MutationRun.Write(source, [.. program?.Tests ?? [], .. samples], program?.RunValues, program?.Snapshots ?? [], build, program is null ? "" : toolchain.Build(program, "mutation"), folder ?? root, place, cache, 5, 1, TestOptions.None, "a.kz", output, error);
        return (code, output.ToString(), System.Text.RegularExpressions.Regex.Replace(error.ToString(), "took [0-9]+ ms", "took N ms"));
    }

    [Theory]
    [InlineData(0, "error: the run of the mutants ended before its last mutant\n  note: the output is full\n  help: check where standard output is sent\n")]
    [InlineData(1, "error: standard output takes no bytes\n  note: the output is full\n  help: check where standard output is sent; the run of the mutants had ended\n")]
    public void An_output_that_stays_full_ends_the_run_of_the_mutants_with_one_error_and_1(int kept, string said)
    {
        // section 2, issue K1060, as of the tests of a file: the output takes the first `kept` writes, the line of the one mutant and the counts
        var full = new TestRunnerTests.Full(kept);
        var (code, _, error) = Run("int Two() => 2\n\ntest \"two\" {\n    check Two() == 2\n}\n", (_, _, _) => throw new ToolchainException("clang stopped\n"), taking: full);
        Assert.Equal((1, "1 mutant; the tests took N ms with no change\n" + said), (code, error));
    }

    [Fact]
    public void A_change_that_cannot_be_built_is_caught_by_nothing_and_a_folder_that_cannot_be_copied_runs_none()
    {
        const string Two = "int Two() => 2\n\ntest \"two\" {\n    check Two() == 2\n}\n";
        Assert.Equal(
            (1, "mutant a.kz:1:14 failed to run: `2` changed to `0`\n    clang stopped\n    here\n1 mutant: 0 caught, 0 survived, 0 refused, 1 failed to run, 0 not run (seed 5)\n", "1 mutant; the tests took N ms with no change\n"),
            Run(Two, (_, _, _) => throw new ToolchainException("clang stopped\nhere\n")));
        Assert.Equal( // built, and no program stands there to start
            (1, "1 mutant: 0 caught, 0 survived, 0 refused, 1 failed to run, 0 not run (seed 5)"),
            Run(Two, (_, _, _) => { }) is var (code, output, _) ? (code, output.TrimEnd('\n').Split('\n')[^1]) : default);
        (code, output, var error) = Run(Two, (_, _, _) => { }, folder: Path.Combine(root, "gone"));
        Assert.Equal((1, ""), (code, output));
        Assert.StartsWith("error: the folder cannot be copied for --mutate\n  note: ", error, StringComparison.Ordinal);
        Assert.Contains("\n  help: each of the 1 jobs runs in a copy of ", error, StringComparison.Ordinal);
    }

    [Fact]
    public void A_sample_the_checker_refuses_with_the_change_made_catches_nothing()
    {
        // the program with the change is one the checker takes, and only the sample's build is refused
        Assert.Equal(
            (1, "mutant a.kz:4:14 refused: `2` changed to `0`\n    in the sample of test \"Two (line 1)\": a.kz:2: unknown-name: no `Two` is visible here (V10)\n1 mutant: 0 caught, 0 survived, 1 refused, 0 failed to run, 0 not run (seed 5)\n", "1 mutant; the tests took N ms with no change\nerror: no mutant ran in a.kz, the checker refused all 1\n"),
            Run("/// ```\n/// check Two() == 2\n/// ```\nint Two() => 2\n", (_, _, _) => { }, tree => tree with { Statements = [.. tree.Statements.Where(s => s is not FunctionDeclaration)] }));
    }

    [Fact]
    public void A_copy_leaves_out_what_no_program_reads_and_is_put_back_to_the_folder()
    {
        Written("a.txt", "one");
        Written("empty.txt", "");
        Written("sub/b.txt", "two");
        Written(".git/HEAD", "ref");
        Written("sub/.git", "gitdir: ../../elsewhere\n"); // a worktree's or a submodule's
        Written("target/CACHEDIR.TAG", "Signature: 8a477f597d28d172789f06886806bc55\n# a cache\n");
        Written("target/big.o", "x");
        Written("notes/CACHEDIR.TAG", "no tag\n");
        var place = Directory.CreateDirectory(Path.Combine(root, "cache", "place-1")).FullName;
        if (!OperatingSystem.IsWindows())
        {
            File.CreateSymbolicLink(Path.Combine(root, "in"), "sub/b.txt");
            File.CreateSymbolicLink(Path.Combine(root, "in-full"), Path.Combine(root, "a.txt"));
            File.CreateSymbolicLink(Path.Combine(root, "sub", "out"), "../../elsewhere");
            Directory.CreateSymbolicLink(Path.Combine(root, "up"), "..");
            File.SetUnixFileMode(Path.Combine(root, "a.txt"), UnixFileMode.UserRead | UnixFileMode.UserExecute);
            using var pipe = Process.Start("mkfifo", [Path.Combine(root, "pipe")]);
            pipe.WaitForExit();
        }

        var copies = FolderCopy.Of(root, place, Path.Combine(root, "cache"));
        var copy = copies.Fresh(0);
        string[] Names() => [.. Directory.EnumerateFileSystemEntries(copy, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }).Select(p => Path.GetRelativePath(copy, p).Replace('\\', '/')).Order(StringComparer.Ordinal)];
        string[] expected = OperatingSystem.IsWindows()
            ? ["a.txt", "empty.txt", "notes", "notes/CACHEDIR.TAG", "sub", "sub/b.txt"]
            : ["a.txt", "empty.txt", "in", "in-full", "notes", "notes/CACHEDIR.TAG", "pipe", "sub", "sub/b.txt"];
        Assert.Equal(expected.Distinct(), Names());
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(["sub/out", "up"], copies.Out);
            Assert.Equal("one", File.ReadAllText(Path.Combine(copy, "in-full")));
            File.SetUnixFileMode(Path.Combine(copy, "a.txt"), UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.WriteAllText(Path.Combine(copy, "in-full"), "ONE");
            Assert.Equal("one", File.ReadAllText(Path.Combine(root, "a.txt")));
            File.SetUnixFileMode(Path.Combine(copy, "notes"), UnixFileMode.None);
        }

        File.WriteAllText(Path.Combine(copy, "sub", "b.txt"), "TWO");
        File.Delete(Path.Combine(copy, "empty.txt"));
        Directory.CreateDirectory(Path.Combine(copy, "empty.txt", "deep"));
        File.WriteAllText(Path.Combine(copy, "left.txt"), "x");
        Assert.Equal(copy, copies.Fresh(0));
        Assert.Equal(expected.Distinct(), Names());
        Assert.Equal(("one", "two", ""), (File.ReadAllText(Path.Combine(copy, "a.txt")), File.ReadAllText(Path.Combine(copy, "sub", "b.txt")), File.ReadAllText(Path.Combine(copy, "empty.txt"))));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserExecute, File.GetUnixFileMode(Path.Combine(copy, "a.txt")));
        }

        // a name changed in case alone, which on Windows still leads to the folder
        Directory.Move(Path.Combine(copy, "sub"), Path.Combine(copy, "Sub"));
        Assert.Equal(copy, copies.Fresh(0));
        Assert.Equal(expected.Distinct(), Names());
        Assert.Equal("two", File.ReadAllText(Path.Combine(copy, "sub", "b.txt")));
    }
}
