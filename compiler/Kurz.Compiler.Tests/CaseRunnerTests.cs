using Kurz.Compiler.Build;
using Kurz.Compiler.Corpus;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// Y13: <c>kurz test</c> of a folder of case files and of one file with a case header: what each file of the folder gives, the text and the
/// events, the exit codes, what the options leave out, and the words of each way a case fails. A corpus case is one file, so a folder's
/// run stands here; the verdict on a run is the one <see cref="RunTests"/> holds every corpus case to.
/// </summary>
public sealed class CaseRunnerTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("kurz-cases-").FullName;

    public void Dispose() => Directory.Delete(root, recursive: true);

    /// <summary>A folder <c>cases</c> with these files; its path, with <c>/</c> in it on every system.</summary>
    private string Cases(params (string Name, string Text)[] files)
    {
        var folder = Path.Combine(root, "cases");
        Directory.CreateDirectory(folder);
        foreach (var (name, text) in files)
        {
            var path = Path.Combine(folder, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }

        return folder.Replace('\\', '/');
    }

    private static (int Code, string Output, string Error) Kurz(params string[] arguments)
    {
        var (code, output, error) = Processes.Capture(CommandTests.Host, [CommandTests.Dll, "test", .. arguments], null, TimeSpan.FromMinutes(3));
        return (code, output.Replace("\r\n", "\n", StringComparison.Ordinal), error.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    private const string Nine = "// expect: output\n// | 9\n\nprint(4 + 5)\n";

    private static string Elsewhere => OperatingSystem.IsWindows() ? "linux" : "windows";

    private static CaseHeader Header(string text)
    {
        var header = CaseHeader.Parse(text, out var problem, corpus: false);
        Assert.Null(problem);
        return header!;
    }

    [Fact]
    public void Each_file_of_a_folder_gives_its_result_in_the_order_of_the_paths()
    {
        var folder = Cases(
            ("b.kz", Nine.Replace("\n", "\r\n", StringComparison.Ordinal)), // a checkout of Windows ends its lines so
            ("a/wrong.kz", "// expect: output\n// | 9\n// | 10\n\nprint(9)\nprint(8)\n"),
            ("a/deep/refused.kz", "// expect: error assign-immutable at 4\n\nx = 4\nx = 5\nprint(x)\n"),
            ("a-c.kz", "// expect: throws thrown at 5\n// | 1\n\nprint(1)\nthrow \"no\"\n"),
            ("math.kz", "int Add(int a, int b) => a + b\n\ntest \"adds\" {\n    check Add(1, 2) == 3\n}\n\ntest \"slow\" tags slow {\n    check Add(1, 2) == 4\n}\n"),
            ("plain.kz", "print(1)\n"),
            ("shop/project.kz", ""), ("shop/lib.kz", "int Two() => 2\n"), ("shop/main.kz", "test \"two\" {\n    check Two() == 2\n}\n"),
            ("typo.kz", "// expects: output\n\nprint(1)\n"),
            ("system.kz", $"// expect: output\n// | 1\n// system: {Elsewhere}\n\nprint(1)\n"),
            ("tested.kz", "// expect: output\n// | test \"a\" ... ok\n// | 1 test: 1 passed, 0 failed, 0 not run\n// command: test\n\ntest \"a\" {\n    check 1 == 1\n}\n"),
            ("release.kz", "// expect: output\n// | 1\n// build: release\n\nprint(1)\n"),
            (".hidden/x.kz", "x"), (".y.kz", "x"), ("notes.txt", "x"));
        Assert.Equal((1, $$"""
            test "a-c.kz" ... ok
            test "a/deep/refused.kz" ... ok
            test "a/wrong.kz" ... FAILED
                output line 2: expected "10", got "8"
            test "b.kz" ... ok
            test math.kz: "adds" ... ok
            test math.kz: "slow" ... FAILED (seed 5)
                check-failed "Add(1, 2) == 4 (3 == 4)" at math.kz:8
            test "plain.kz" ... FAILED
                the file has no case header and no test
            test "release.kz" ... not run (build: release)
            test shop: "two" ... ok
            test "system.kz" ... not run (system: {{Elsewhere}})
            test "tested.kz" ... ok
            test "typo.kz" ... FAILED
                the header cannot be read: the first line is not `// expect: output`, `// expect: throws <id> at <line>` or `// expect: error <id> at <line>`
            12 tests: 6 passed, 4 failed, 2 not run

            """.ReplaceLineEndings("\n"), ""), Kurz("--seed", "5", folder));

        // --filter reads the path of a case, a tag leaves every case with a header out, and --release turns the two kinds of build around
        File.Delete(Path.Combine(folder, "plain.kz"));
        var (code, output, error) = Kurz("--seed", "5", "--format", "json", "--filter", "a/", folder);
        Assert.Equal((1, ""), (code, error));
        var events = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, events.Length);
        Assert.Contains("\"name\":\"a/deep/refused.kz\",\"result\":\"passed\"", events[0], StringComparison.Ordinal);
        Assert.Contains("\"name\":\"a/wrong.kz\",\"result\":\"failed\"", events[1], StringComparison.Ordinal);
        Assert.Contains("\"output\":\"output line 2: expected \\\"10\\\", got \\\"8\\\"\\n\"", events[1], StringComparison.Ordinal);
        Assert.Contains("11 tests: 1 passed, 1 failed, 9 not run", events[2], StringComparison.Ordinal);
        Assert.Equal((0, "test \"release.kz\" ... ok\n11 tests: 1 passed, 0 failed, 10 not run\n", ""), Kurz("--release", "--filter", "release", folder));
        var tagged = Kurz("--seed", "5", "--only", "slow", folder);
        Assert.Equal(1, tagged.Code);
        Assert.EndsWith("11 tests: 0 passed, 1 failed, 10 not run\n", tagged.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// E3, U37: a case that expects <c>call-timeout</c> on one thread, where the crash of an actor by a deadline of its own comes before the case's
    /// error in every run, as the crash of a callee that the case's own deadline cuts can on several threads (issue K1373).
    /// </summary>
    internal const string Cut = "// expect: throws call-timeout at 23\n// threads: 1\n// rules: U36\n\nactor Napper {\n    pub int Nap(duration d) {\n        Environment.Sleep(d)\n        return 1\n    }\n}\n\n"
        + "actor Early {\n    pub void Fall() {\n        own = spawn Napper()\n        print(own.Nap(5s) within 1ms)\n    }\n}\n\ne = spawn Early()\nsend e.Fall()\nEnvironment.Sleep(50ms)\nn = spawn Napper()\nprint(n.Nap(5s) within 20ms)\n";

    [Fact]
    public void A_crash_by_call_timeout_fails_no_case_that_expects_it_and_another_crash_does()
    {
        var thrown = Cut.Replace("        own = spawn Napper()\n        print(own.Nap(5s) within 1ms)\n", "\n        throw \"b crashed: call-timeout at a.kz:1\"\n", StringComparison.Ordinal);
        Assert.NotEqual(Cut, thrown);
        var folder = Cases(("cut.kz", Cut), ("thrown.kz", thrown), ("sound.kz", Cut.Replace("throws call-timeout at 23", "output", StringComparison.Ordinal).Replace("n = spawn Napper()\nprint(n.Nap(5s) within 20ms)\n", "", StringComparison.Ordinal)));
        var (code, output, error) = Kurz("--seed", "5", folder);
        Assert.Equal((1, ""), (code, error));
        // the crash by its deadline is none that a case with an output shows, so that one fails by it
        Assert.Matches("^test \"cut.kz\" ... ok\ntest \"sound.kz\" ... FAILED\n    expected nothing on standard error, got:\n(?:[^\n]* crashed: call-timeout at sound.kz:(?:15|7)\n){2}test \"thrown.kz\" ... FAILED\n    expected call-timeout at thrown.kz:23, got [^\n]*"
            + ": Kurz.Actor: Early#1 crashed: thrown \"b crashed: call-timeout at a.kz:1\" at thrown.kz:15\n3 tests: 1 passed, 2 failed, 0 not run\n$", output);
    }

    [Theory]
    [InlineData(1, "error: the run of the tests ended before its last test\n  note: the output is full\n  help: check where standard output is sent\n")]
    [InlineData(2, "error: standard output takes no bytes\n  note: the output is full\n  help: check where standard output is sent; the run of the tests had ended\n")]
    [InlineData(3, "")]
    public void An_output_that_stays_full_ends_the_run_of_the_cases_with_one_error_and_1(int kept, string said)
    {
        // section 2, issue K1060, as of the tests of one file: the output takes the first `kept` writes, two blocks and the counts, none after them
        var folder = Cases(("a.kz", Nine), ("b.kz", Nine));
        using var output = new TestRunnerTests.Full(kept);
        using var error = new StringWriter();
        Assert.Equal((said.Length == 0 ? 0 : 1, said), (Command.Run(["test", "--jobs", "1", folder], output, error), error.ToString()));
        Assert.Equal(kept == 1 ? 1 : 2, output.ToString().Split(" ... ok\n").Length - 1); // the blocks it took
    }

    [Fact]
    public void The_rows_of_a_test_in_a_folder_of_cases_are_tests_of_their_file()
    {
        // Y13, Y17: each row a line of its file, the generated inputs one more, and the counts of a case that runs tests its own
        var folder = Cases(
            ("math.kz", "test \"adds\" (int a, int b) rows (1, 1), (1, 2) {\n    check a == b\n}\n"),
            ("tested.kz", "// expect: output\n// | test \"a\" (1) ... ok\n// | test \"a\" ... ok (100 inputs)\n// | 2 tests: 2 passed, 0 failed, 0 not run\n// command: test\n\ntest \"a\" (int a) rows (1) {\n    check a == a\n}\n"));
        var file = folder.Contains('~', StringComparison.Ordinal) ? $"\"{folder}/math.kz\"" : $"{folder}/math.kz"; // the short name of a folder on Windows holds a `~`
        Assert.Equal((1, "test math.kz: \"adds\" (1, 1) ... ok\ntest math.kz: \"adds\" (1, 2) ... FAILED (seed 5)\n    check-failed \"a == b (1 == 2)\" at math.kz:2\n"
            + "test math.kz: \"adds\" ... FAILED (seed 5)\n    check-failed \"a == b (1 == 0)\" at math.kz:2\n    input: (1, 0), the smallest found, at input 8 of 100\n    help: add `(1, 0)` to the rows of the test\n"
            + $"    help: `kurz test --seed 5 --filter \"adds\" {file}` repeats this run\ntest \"tested.kz\" ... ok\n4 tests: 2 passed, 2 failed, 0 not run\n", ""), Kurz("--seed", "5", folder));
        Assert.Contains("\"name\":\"math.kz: adds (1, 2)\",\"result\":\"failed\"", Kurz("--format", "json", folder).Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Rows_that_run_alone_in_a_folder_of_cases_fail_neither_their_file_nor_the_run()
    {
        // Y13, Y17: the line names its file and counts as not run, and a case that runs tests has it among its lines and ends with 0
        const string test = "class Cart(int n) {\n    pub int Items() => n\n}\n\ntest \"cart\" (Cart cart) rows (Cart(1)) {\n    check cart.Items() == 1\n}\n";
        var folder = Cases(
            ("math.kz", test),
            ("tested.kz", "// expect: output\n// | test \"cart\" (Cart(1)) ... ok\n// | test \"cart\" ... no inputs (`Cart` has no generator)\n// | 2 tests: 1 passed, 0 failed, 1 not run\n// command: test\n\n" + test));
        Assert.Equal((0, "test math.kz: \"cart\" (Cart(1)) ... ok\ntest math.kz: \"cart\" ... no inputs (`Cart` has no generator)\ntest \"tested.kz\" ... ok\n3 tests: 2 passed, 0 failed, 1 not run\n", ""), Kurz(folder));
        Assert.Contains("\"name\":\"math.kz: cart\",\"result\":\"skipped\",\"ms\":0,", Kurz("--format", "json", folder).Output, StringComparison.Ordinal);
        Cases(("math.kz", test.Replace("== 1", "== 2", StringComparison.Ordinal)));
        Assert.Equal(1, Kurz(folder).Code);
    }

    [Fact]
    public void A_folder_or_a_choice_with_no_case_to_run_is_a_failure()
    {
        var folder = Cases(("notes.txt", "x"));
        Assert.Equal((1, "", $"error: no case in the folder\n  note: {folder} holds no .kz file and no project.kz\n  help: put a case file in the folder, or a project.kz beside the files of a program\n"), Kurz(folder));
        Cases(("a.kz", $"// expect: output\n// | 1\n// system: {Elsewhere}\n\nprint(1)\n"));
        Assert.Equal((1, $"test \"a.kz\" ... not run (system: {Elsewhere})\n1 test: 0 passed, 0 failed, 1 not run\n", $"error: no case of {folder} runs here\n  note: each is for another system or another kind of build\n"), Kurz(folder));
        Assert.Equal((1, "1 test: 0 passed, 0 failed, 1 not run\n", "error: no test matches the filter (zzz)\n"), Kurz("--filter", "zzz", folder));

        // what the options leave out is not said to be for another system
        Cases(("math.kz", "test \"slow\" tags slow {\n    check 1 == 1\n}\n"));
        Assert.Equal((1, "2 tests: 0 passed, 0 failed, 2 not run\n", $"error: no case of {folder} runs here\n  note: the options leave 1 out, and the rest are for another system or another kind of build\n"), Named(Kurz("--exclude", "slow", folder)));
        Assert.Equal((0, "test \"slow\" ... ok\n1 test: 1 passed, 0 failed, 0 not run\n", ""), Kurz($"{folder}/math.kz"));
    }

    /// <summary>The run with the line of each case that is not run taken off.</summary>
    private static (int Code, string Output, string Error) Named((int Code, string Output, string Error) run) =>
        (run.Code, string.Concat(run.Output.Split((char)10).Where(l => l.Length > 0 && !l.Contains(" ... not run (", StringComparison.Ordinal)).Select(l => l + "\n")), run.Error);

    [Fact]
    public void A_file_named_alone_is_read_by_its_header()
    {
        var folder = Cases(("nine.kz", Nine), ("inner/throws.kz", "// expect: throws thrown at 4\n\nx = 4\nthrow \"no {x}\"\n"),
            ("raw.kz", "// expect: output\n// | 104\n// allow: raw\n\nb = \"hi\".Bytes\nraw {\n    print(b.Pointer[0])\n}\n"),
            ("denied.kz", "// expect: output\n// | 9\n// allow: native\n\nprint(8)\n"), ("comment.kz", "// expects a sum\ntest \"adds\" {\n    check 1 + 1 == 2\n}\n"),
            ("compiles.kz", "// expect: error assign-immutable at 4\n\nx = 4\nprint(x)\n"));
        Assert.Equal((0, $"test \"{folder}/nine.kz\" ... ok\n1 test: 1 passed, 0 failed, 0 not run\n", ""), Kurz($"{folder}/nine.kz"));
        Assert.Equal(0, Kurz("--allocator", "fenced", $"{folder}/inner/throws.kz").Code);
        Assert.Equal((1, $"test \"{folder}/compiles.kz\" ... FAILED\n    expected: error assign-immutable at 4\n    got: the program compiles\n1 test: 0 passed, 1 failed, 0 not run\n", ""), Kurz($"{folder}/compiles.kz"));

        Assert.Equal((0, "test \"adds\" ... ok\n1 test: 1 passed, 0 failed, 0 not run\n", ""), Kurz($"{folder}/comment.kz")); // a comment, and no header
        Assert.Contains("    output line 1: expected \"9\", got \"8\"\n    the line `// allow: native` grants nothing", Kurz($"{folder}/denied.kz").Output, StringComparison.Ordinal);

        // R7: the line grants nothing outside the corpus, and the case that fails for it says so
        var raw = Kurz($"{folder}/raw.kz");
        Assert.Equal(1, raw.Code);
        Assert.Contains("    the program does not compile:\n", raw.Output, StringComparison.Ordinal);
        Assert.Contains(" raw-not-allowed: ", raw.Output, StringComparison.Ordinal);
        Assert.Contains("    the line `// allow: raw` grants nothing outside the corpus: a grant is one of the package's `project.kz`\n", raw.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Each_option_of_a_build_reaches_the_build_of_a_case()
    {
        var folder = Cases(("grows.kz", "// expect: output\n// | 100000\n\nmut xs = List<int>()\nfor i in 1..100000 {\n    xs.Add(i)\n}\n\nprint(xs.Count)\n"),
            ("lint.kz", "// expect: output\n// | 16\n\nprint(Md5.Hash(Bytes()).Count)\n"));
        Assert.Equal((0, "test \"grows.kz\" ... ok\ntest \"lint.kz\" ... ok\n2 tests: 2 passed, 0 failed, 0 not run\n", ""), Kurz("--lines", "--jobs", "1", folder));
        var limited = Kurz("--allocator", "counted", "--limit", "200000", "--filter", "grows", folder);
        Assert.Equal(1, limited.Code);
        Assert.Contains("allocation-failed", limited.Output, StringComparison.Ordinal);
        var fatal = Kurz("--warnings-as-errors", folder);
        Assert.Equal(1, fatal.Code);
        Assert.StartsWith("test \"grows.kz\" ... ok\ntest \"lint.kz\" ... FAILED\n    the program does not compile:\n        lint.kz:4: md5-insecure: ", fatal.Output, StringComparison.Ordinal);
        var cpu = Kurz("--cpu", "no-such-cpu", folder);
        Assert.Equal((1, ""), (cpu.Code, cpu.Output)); // asked once, before the first case
    }

    [Fact]
    public void A_case_runs_in_a_directory_of_its_own_with_nothing_on_its_standard_input()
    {
        var folder = Cases(("reads.kz", "// expect: output\n// | 0 lines\n\nvoid | IoError | InvalidUtf8 Main() {\n    mut count = 0\n    for line in Stdin.Lines() {\n        count = count + line.Bytes.Count\n    }\n\n"
            + "    File.WriteAll(\"made-by-a-case.txt\", Bytes())\n    print(\"{count} lines\")\n}\n\nMain() else {\n    IoError e => print(e)\n    InvalidUtf8 e => print(e)\n}\n"));
        Assert.Equal((0, "test \"reads.kz\" ... ok\n1 test: 1 passed, 0 failed, 0 not run\n", ""), Kurz(folder));
        Assert.False(File.Exists("made-by-a-case.txt"));
        Assert.Equal(["reads.kz"], Directory.EnumerateFileSystemEntries(folder).Select(Path.GetFileName));
    }

    [Fact]
    public void A_file_of_a_program_in_the_folder_is_named_from_the_folder()
    {
        var folder = Cases(("shop/project.kz", ""), ("shop/main.kz", "test \"two\" {\n    check 1 == 2\n}\n"), ("yard/project.kz", ""), ("yard/main.kz", "x = 4\nx = 5\n"));
        var (code, output, _) = Kurz(folder);
        Assert.Equal(1, code);
        Assert.Contains(" at shop/main.kz:2\n", output, StringComparison.Ordinal);
        Assert.Contains("        yard/main.kz:2: assign-immutable: ", output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_program_in_the_folder_has_the_grants_of_its_own_project_file()
    {
        const string Tested = "test \"reads\" {\n    b = \"hi\".Bytes\n    raw {\n        check b.Pointer[0] == 104\n    }\n}\n";
        var folder = Cases(("given/project.kz", "allow raw\n"), ("given/main.kz", Tested), ("lacks/project.kz", ""), ("lacks/main.kz", Tested));
        var (code, output, _) = Kurz(folder);
        Assert.Equal(1, code);
        Assert.StartsWith("test given: \"reads\" ... ok\ntest \"lacks\" ... FAILED\n    the program does not compile:\n        lacks/main.kz:3: raw-not-allowed: ", output, StringComparison.Ordinal);
        Assert.EndsWith("\n2 tests: 1 passed, 1 failed, 0 not run\n", output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_folder_that_a_link_names_is_not_read()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // a link takes a right there that an account may lack
        }

        var folder = Cases(("nine.kz", Nine), ("inner/nine.kz", Nine));
        Directory.CreateSymbolicLink(Path.Combine(folder, "link"), Path.Combine(folder, "inner"));
        Assert.Equal(["inner/nine.kz", "nine.kz"], CaseRunner.Files(folder));
    }

    [Fact]
    public void A_folder_of_the_corpus_passes_under_the_command()
    {
        var (code, output, error) = Kurz("--filter", "tests/test-tag", Path.Combine(CorpusTests.Root, "corpus").Replace('\\', '/'));
        Assert.True(code == 0, output + error);
        Assert.Contains("test \"tests/test-tag-twice.kz\" ... ok\n", output, StringComparison.Ordinal);
    }

    [Fact]
    public void The_words_of_a_run_that_is_not_the_header_s_name_each_difference()
    {
        var output = Header(Nine);
        Assert.Empty(CaseRunner.Ended(output, "a.kz", 0, "9\n", ""));
        Assert.Equal(["output line 1: expected \"9\", got the end of the output", "expected exit code 0, got 1", "expected nothing on standard error, got:", "    error: thrown at a.kz:4"],
            CaseRunner.Ended(output, "a.kz", 1, "", "error: thrown at a.kz:4\n"));
        Assert.Equal(["output line 2: expected the end of the output, got \"8\""], CaseRunner.Ended(output, "a.kz", 0, "9\n8\n", ""));

        var throws = Header("// expect: throws thrown at 4\n\nx = 4\nthrow \"no\"\n");
        Assert.Empty(CaseRunner.Ended(throws, "a.kz", 1, "", "error: thrown at a.kz:4:\nno\n"));
        Assert.Equal(["expected thrown at a.kz:4, got error: thrown at a.kz:40:"], CaseRunner.Ended(throws, "a.kz", 1, "", "error: thrown at a.kz:40:\nno\n"));
        Assert.Equal(["expected thrown at a.kz:4, got nothing on standard error", "expected exit code 1, got 0"], CaseRunner.Ended(throws, "a.kz", 0, "", ""));

        var tested = Header("// expect: throws check-failed at 7\n// | test \"a\" ... FAILED (seed 0)\n// |     check-failed \"1 == 2\" at a.kz:7\n// command: test\n\ntest \"a\" {\n    check 1 == 2\n}\n");
        const string Written = "test \"a\" ... FAILED (seed 0)\n    check-failed \"1 == 2\" at a.kz:7\n";
        Assert.Empty(CaseRunner.Tested(tested, "a.kz", 1, Written));
        Assert.Equal(["expected exit code 1, got 0"], CaseRunner.Tested(tested, "a.kz", 0, Written));
        Assert.Equal(["expected check-failed at b.kz:7 under a failed test, got check-failed \"1 == 2\" at a.kz:7"], CaseRunner.Tested(tested, "b.kz", 1, Written));
    }

    [Fact]
    public void A_place_in_the_header_names_the_file_by_the_end_of_its_path_that_the_header_writes()
    {
        var header = Header("// expect: output\n// | failed at tests/a.kz:4\n\nprint(1)\n");
        Assert.Equal("tests/a.kz", CaseRunner.Named(header, "/x/corpus/tests/a.kz", "a.kz"));
        Assert.Equal("a.kz", CaseRunner.Named(header, "/x/corpus/mytests/a.kz", "a.kz")); // whole names alone
        Assert.Equal("a.kz", CaseRunner.Named(Header(Nine), "/x/corpus/tests/a.kz", "a.kz"));
    }

    [Fact]
    public void A_case_outside_the_corpus_may_leave_its_rules_line_out_and_a_wrong_one_is_refused()
    {
        Assert.Empty(Header(Nine).Rules);
        Assert.Equal(["V1"], Header("// expect: output\n// rules: V1\n\nprint(1)\n").Rules);
        Assert.Null(CaseHeader.Parse(Nine, out _));
        Assert.Null(CaseHeader.Parse("// expect: error syntax at \u0665\n\nx\n", out _, corpus: false)); // a digit, and none of 0 to 9
        Assert.Null(CaseHeader.Parse("// expect: output\n// rules: none\n\nprint(1)\n", out var problem, corpus: false));
        Assert.Equal("the header does not end in one `// rules: A1, B2` line", problem);
        Assert.Null(CaseHeader.Parse("// expect: output\nprint(1)\n", out problem, corpus: false));
        Assert.Equal("an empty line separates the header from the program", problem);
    }
}
