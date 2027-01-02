using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// Y15, Y27: a value for the run, <c>per run Config config = Load()</c>: its form, who reads it, the types it takes, the start of the
/// program that computes it, the bytes each test's process reads it from, and what a run says where a value fails. No case of the
/// corpus shows one, since the compiler written in Kurz reads no <c>per run</c>, so the rule stands on these tests alone.
/// </summary>
public sealed class RunValueTests(Toolchain toolchain) : IClassFixture<Toolchain>, IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("kurz-values-").FullName;

    public void Dispose() => Directory.Delete(root, recursive: true);

    internal const string Config = "data Config(int Port)\n\n";

    internal const string Reads = "\n\ntest \"reads\" {\n    check config.Port == 1\n}\n";

    private Compilation Compile(string program, bool tests = true, CheckedRuntime? runtime = null, ulong seed = 0) =>
        Builder.Compile(SourceText.FromString("app.kz", program), [], runtime ?? toolchain.Runtime, testBuild: true, tests: tests, seed: seed);

    private EmittedProgram Program(string program, CheckedRuntime? runtime = null)
    {
        var compilation = Compile(program, runtime: runtime);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        return compilation.Program;
    }

    /// <summary>What a run of the program's tests writes: the exit code, its standard output and its standard error.</summary>
    private static (int Code, string Output, string Error) Ran(EmittedProgram program, string executable, TestOptions? options = null, ulong seed = 7, string file = "app.kz")
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var code = Command.Tested(program.Tests, program.RunValues, executable, file, seed, 2, options ?? TestOptions.None, output, error);
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(executable)!, "values-*")); // the bytes go with the run
        return (code, output.ToString(), error.ToString());
    }

    private (int Code, string Output, string Error) Ran(string program, string name, TestOptions? options = null)
    {
        var emitted = Program(program);
        return Ran(emitted, toolchain.Build(emitted, name), options);
    }

    /// <summary>One process of the built program, with these two variables.</summary>
    private static (int Code, string Output, string Error) Process(string executable, string? test, string? values)
    {
        var run = Processes.Capture(executable, [], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30), new Dictionary<string, string?>
        {
            ["KURZ_TRACE"] = "0", ["KURZ_LOG"] = null, ["KURZ_THREADS"] = null, [TestRunner.Variable] = test, [TestRunner.ValuesVariable] = values,
        });
        return (run.Code, run.Output, run.Error);
    }

    // ---- the form ---------------------------------------------------------------------------------

    [Fact]
    public void Per_run_before_a_declaration_on_its_line_is_a_value_for_the_run_and_each_word_a_name_elsewhere()
    {
        var diagnostics = new DiagnosticBag();
        var tree = Parser.Parse(SourceText.FromString("app.kz", "per run Config a = Load()\nper run b = Load()\nper = 1\nrun = per\nper\nrun\nrun(per)\n"), diagnostics);
        Assert.Empty(diagnostics.Items);
        Assert.Equal([typeof(RunValueDeclaration), typeof(RunValueDeclaration), typeof(AssignOrDeclare), typeof(AssignOrDeclare), typeof(ExpressionStatement), typeof(ExpressionStatement), typeof(ExpressionStatement)],
            tree.Statements.Select(s => s.GetType()));
        Assert.Equal([("a", true, 1), ("b", false, 2)], tree.Statements.OfType<RunValueDeclaration>().Select(r => (r.Declaration.Name, r.Declaration.Type is not null, r.Line)));
    }

    [Theory]
    [InlineData("per run mut c = Load()", 1, "`per run` stands before the declaration")]
    [InlineData("per run Config c", 1, "")]
    [InlineData("per run print(1)", 1, "`per run` stands before the declaration")]
    [InlineData("per run test \"a\" {\n}", 1, "`per run` stands before the declaration")]
    [InlineData("void F() {\n    per run Config c = Load()\n}", 2, "at the top level of a file alone")]
    [InlineData("test \"a\" {\n    per run c = Load()\n}", 2, "at the top level of a file alone")]
    [InlineData("if true {\n    per run c = Load()\n}", 2, "at the top level of a file alone")]
    public void A_value_for_the_run_written_another_way_is_one_syntax_error(string program, int line, string text)
    {
        // Y15 (proposed): `mut`, no value and any other statement after the words, and a value in a block; the file is read on after it
        var diagnostics = new DiagnosticBag();
        var tree = Parser.Parse(SourceText.FromString("app.kz", program + "\nint x = 1\n"), diagnostics);
        Assert.Equal([(ErrorIds.Syntax, line)], diagnostics.Items.Select(d => (d.Id, d.Line)));
        Assert.Contains(text, diagnostics.Items.Single().Message, StringComparison.Ordinal);
        Assert.IsType<VariableDeclaration>(tree.Statements[^1]);
    }

    // ---- who reads it, and its type ------------------------------------------------------------------

    [Theory]
    [InlineData("per run Config config = Config(1)" + Reads)]
    [InlineData("per run config = Config(1)" + Reads)]
    [InlineData("per run Config first = Config(1)\nper run Config config = Config(first.Port)" + Reads)]
    [InlineData("per run Config config = Config(1)\n\ntest \"rows\" (int port) rows (config.Port), (1) {\n    check port == config.Port\n}\n")]
    [InlineData("per run Config config = Config(1)\n\ntest \"copies\" {\n    mut mine = config\n    mine = Config(2)\n    check mine.Port == 2 && config.Port == 1\n}\n")]
    [InlineData("test \"before\" {\n    check config.Port == 1\n}\n\nper run Config config = Config(1)\n")]
    public void A_test_its_rows_and_a_value_after_it_read_a_value_for_the_run(string program)
    {
        Assert.Empty(Compile(Config + program).Diagnostics.Sorted);
        Assert.Empty(Compile(Config + program + "\nprint(1)\n", tests: false).Diagnostics.Sorted); // every command checks it
    }

    [Theory]
    [InlineData("int Port() => config.Port\nper run Config config = Config(1)" + Reads, "unknown-name", 3, "a value for the run")]
    [InlineData("per run Config config = Config(1)" + Reads + "print(config.Port)\n", "unknown-name", 8, "a value for the run")]
    [InlineData("per run Config first = Config(config.Port)\nper run Config config = Config(1)\n\ntest \"reads\" {\n    check first.Port == config.Port\n}\n", "unknown-name", 3, "declared after it")]
    [InlineData("per run Config config = Config(config.Port)" + Reads, "unknown-name", 3, "")]
    [InlineData("port = 1\nper run Config config = Config(port)" + Reads + "print(port)\n", "unknown-name", 4, "")]
    [InlineData("per run Config config = Config(1)\nper run Config config = Config(2)" + Reads, "redeclared", 4, "the value for the run at line 3")]
    [InlineData("int config() => 1\nper run Config config = Config(1)\n\ntest \"calls\" {\n    check config() == 1\n}\n", "redeclared", 4, "")]
    [InlineData("config = Config(2)\nper run Config config = Config(1)\nprint(config)\n", "redeclared", 4, "")]
    [InlineData("per run Config config = Config(1)\n\ntest \"writes\" {\n    config = Config(2)\n    check config.Port == 2\n}\n", "assign-immutable", 6, "")]
    [InlineData("per run Config config = Config(1)\n\ntest \"declares\" {\n    Config config = Config(2)\n    check config.Port == 2\n}" + Reads, "redeclared", 6, "")]
    [InlineData("per run Config config = Config(1)\n\nint F() {\n    int config = 2\n    return config\n}" + Reads, "redeclared", 6, "is a value for the run")]
    [InlineData("per run Config config = Config(1)", "unused-variable", 3, "no test reads this value for the run")]
    [InlineData("data Gone\n\nConfig | Gone Find(int x) {\n    if x > 1 {\n        return Gone\n    }\n\n    return Config(1)\n}\n\nper run Config config = Find(1)" + Reads, "unlisted-case", 13, "")]
    public void Any_other_use_of_a_value_for_the_run_is_one_error(string program, string id, int line, string text)
    {
        // Y15 (proposed): the ids of a variable's own rules, V8, V9, V10, V5 and O9
        var found = Compile(Config + program).Diagnostics.Sorted;
        Assert.Equal([(id, line)], found.Select(d => (d.Id, d.Line)));
        Assert.Contains(text, found[0].Message, StringComparison.Ordinal);
    }

    /// <summary>Y15: the types <see cref="A_value_for_the_run_is_an_immutable_data_value_with_no_identity_in_it"/> writes a value of.</summary>
    private const string Types = "class Box {\n    pub mut int N = 0\n}\n\nclass Seal {\n    pub int N = 0\n}\n\nclass Outer {\n    pub Box Inner = Box()\n}\n\nactor Counter {\n    pub int One() => 1\n}\n\n"
        + "data Boxes(List<Box> All)\ndata Keyed(Map<int, Box?> All)\ndata Plain(int X)\ndata Derived(Box Inner) : Plain\ndata Held(Plain Value)\ndata Around(Outer Value)\n"
        + "data Fixed(Seal Value)\ndata Calls((int) => int Value)\ndata Asks(Counter? Value)\ndata Opens(List<File> Files)\n"
        + "interface Named {\n    int N()\n}\n\ndata Speaks(Named? Value)\ndata Points(List<byte*> All)\n\n";

    /// <summary>A program whose value for the run is of the type, and a test that reads it.</summary>
    internal static string Typed(string type, string value) =>
        Config + Types + $"per run {type} value = {value}\n\ntest \"reads\" {{\n    mine = value\n    other = mine\n    print(1)\n    other2 = other\n}}\n";

    [Theory]
    [InlineData("int", "1", "type-mismatch", "takes a `data` type")]
    [InlineData("string", "\"a\"", "type-mismatch", "takes a `data` type")]
    [InlineData("List<Config>", "[Config(1)]", "type-mismatch", "takes a `data` type")]
    [InlineData("Config?", "Config(1)", "type-mismatch", "takes a `data` type")]
    [InlineData("Box", "Box()", "type-mismatch", "takes a `data` type")]
    [InlineData("Boxes", "Boxes([Box()])", "per-run-mutable", "an instance of `Box`, whose field `N` is `mut`")]
    [InlineData("Keyed", "Keyed(Map<int, Box?>())", "per-run-mutable", "an instance of `Box`, whose field `N` is `mut`")]
    [InlineData("Held", "Held(Plain(1))", "per-run-mutable", "an instance of `Box`, whose field `N` is `mut`")]
    [InlineData("Around", "Around(Outer())", "per-run-mutable", "an instance of `Box`, whose field `N` is `mut`")]
    [InlineData("Fixed", "Fixed(Seal())", "per-run-identity", "an instance of the class `Seal`")]
    [InlineData("Calls", "Calls((int x) => x)", "per-run-identity", "`(int) => int`")]
    [InlineData("Asks", "Asks(null)", "per-run-identity", "a `Counter`")]
    [InlineData("Speaks", "Speaks(null)", "per-run-identity", "a `Named`")]
    [InlineData("Points", "Points([])", "per-run-identity", "a `byte*`")]
    [InlineData("Opens", "Opens([])", "per-run-identity", "a `File`")]
    public void A_value_for_the_run_is_an_immutable_data_value_with_no_identity_in_it(string type, string value, string id, string text)
    {
        // Y15 (proposed: the id of a type that is no `data` type and `per-run-identity`): read through lists, maps, nullable types, a derived
        // `data` type and a class's own fields
        var program = Typed(type, value);
        var line = (Config + Types).Split('\n').Length;
        Assert.Equal((id, line), Compile(program).Diagnostics.Sorted.Where(d => d.Id != ErrorIds.UnusedVariable).Select(d => (d.Id, d.Line)).Single());
        Assert.Contains(text, Compile(program).Diagnostics.Sorted.Single(d => d.Id == id).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_build_that_runs_no_tests_computes_no_value_for_the_run()
    {
        const string program = Config + "per run Config config = Config(1)" + Reads + "print(2)\n";
        Assert.Contains("@\"v.", Program(program).Ir, StringComparison.Ordinal); // the positive control
        var built = Compile(program, tests: false).Program!;
        Assert.DoesNotContain("@\"v.", built.Ir, StringComparison.Ordinal);
        Assert.Empty(built.RunValues);
        var executable = toolchain.Build(built, "values-unbuilt");
        Assert.Equal((0, "2\n", ""), Process(executable, null, null));
    }

    // ---- the run ----------------------------------------------------------------------------------

    /// <summary>A value that says when it is computed, a second that reads it, and tests that read both.</summary>
    internal const string Two = Config + "Config Load(int port) {\n    print(\"loading {port}\")\n    return Config(port)\n}\n\n"
        + "per run Config config = Load(1)\nper run Config other = Load(config.Port + 1)\n\n"
        + "test \"first\" {\n    print(config.Port)\n    check other.Port == 2\n}\n\ntest \"second\" tags slow {\n    check config.Port == 1\n}\n\ntest \"off\" skip \"why\" {\n    check config.Port == 3\n}\n";

    [Fact]
    public void The_values_for_the_run_are_computed_once_before_the_first_test_and_every_test_reads_them()
    {
        // Y15: `loading` once for each value, on standard error (proposed), and in no test's block, whose process reads the bytes
        var program = Program(Two);
        Assert.Equal([new RunValueEntry("config", 8), new RunValueEntry("other", 9)], program.RunValues);
        var executable = toolchain.Build(program, "values-once");
        Assert.Equal((1, "test \"first\" ... ok\n    1\ntest \"second\" ... ok\ntest \"off\" ... skipped (why)\n3 tests: 2 passed, 0 failed, 1 not run\n", "loading 1\nloading 2\n"), Ran(program, executable));

        // a filter that picks one test computes every value all the same, and one that picks a skipped test alone starts nothing (proposed)
        Assert.Equal((0, "test \"second\" ... ok\n3 tests: 1 passed, 0 failed, 2 not run\n", "loading 1\nloading 2\n"), Ran(program, executable, new TestOptions(null, ["slow"], [], false, false)));
        Assert.Equal((0, "test \"off\" ... skipped (why)\n3 tests: 0 passed, 0 failed, 3 not run\n", ""), Ran(program, executable, new TestOptions("off", [], [], true, false)));
    }

    [Fact]
    public void A_process_started_by_hand_computes_the_values_itself()
    {
        // Y15 (proposed): with no KURZ_VALUES, one test's process and the program's run of every test each compute them, once
        var executable = toolchain.Build(Program(Two), "values-by-hand");
        Assert.Equal((0, "loading 1\nloading 2\ntest \"second\" ... ok\n", ""), Process(executable, "1", null));
        Assert.Equal((1, "loading 1\nloading 2\n1\ntest \"first\" ... ok\ntest \"second\" ... ok\ntest \"off\" ... FAILED (seed 0)\n    check-failed \"config.Port == 3 (1 == 3)\" at app.kz:21\n3 tests: 2 passed, 1 failed\n", ""), Process(executable, null, null));
        Assert.Equal((1, "loading 1\nloading 2\n", "error: test-variable (values)\n"), Process(executable, "values", null));

        // a program with no value for the run has no such start, whatever file is named
        var without = toolchain.Build(Program("test \"one\" {\n    print(1)\n}\n"), "values-without");
        Assert.Equal((0, "1\ntest \"one\" ... ok\n", ""), Process(without, "0", Path.Combine(root, "none"))); // the positive control
        Assert.Equal((1, "", "error: test-variable (values)\n"), Process(without, "values", Path.Combine(root, "none")));
    }

    [Fact]
    public void The_bytes_stand_in_a_file_the_account_alone_reads_and_missing_or_short_bytes_end_a_test_s_process()
    {
        var executable = toolchain.Build(Program(Two), "values-bytes");
        string path;
        using (var start = ValuesStart.Of(executable, [new("config", 8), new("other", 9)], "app.kz", null, new Dictionary<string, string?>()))
        {
            Assert.Equal((null, "loading 1\nloading 2\n"), (start.Failed, start.Said));
            path = start.Environment[TestRunner.ValuesVariable]!;
            Assert.Equal(Path.GetDirectoryName(executable), Path.GetDirectoryName(path));
            if (!OperatingSystem.IsWindows())
            {
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
            }

            Assert.Equal((0, "test \"second\" ... ok\n", ""), Process(executable, "1", path));
            var bytes = File.ReadAllBytes(path);
            Assert.Equal(2, ValuesStart.Whole(bytes));
            Assert.Equal(1, ValuesStart.Whole(bytes.AsSpan(0, bytes.Length - 1)));
            File.WriteAllBytes(path, bytes[..^1]);
            Assert.Equal((1, "", "error: test-values (cut short)\n"), Process(executable, "1", path));
            File.WriteAllBytes(path, []);
            Assert.Equal((1, "", "error: test-values (cut short)\n"), Process(executable, "1", path));
        }

        Assert.False(File.Exists(path));
        Assert.Equal((1, "", "error: test-values (2)\n"), Process(executable, "1", path)); // the system's number of a file that is not there, on both systems
        if (!OperatingSystem.IsWindows())
        {
            // a path that is no UTF-8 ends the process before any value is computed or read; .NET hands on no such text, so the shell does
            var (code, output, error) = Processes.Capture("/bin/sh", ["-c", "export KURZ_VALUES=\"$(printf 'a\\377')\"; exec \"$0\"", executable], null, TimeSpan.FromSeconds(30));
            Assert.Equal((1, "", "error: values-variable (not unicode)\n"), (code, output, error));
        }
    }

    // ---- a value that fails ---------------------------------------------------------------------------

    private const string Unrun = "2 tests: 0 passed, 0 failed, 2 not run\n";

    private static string Notes(string value) =>
        $"  note: the value for the run `{value}` failed, so no test ran (seed 7)\n  help: `kurz test --seed 7 app.kz` computes it with the same seed\n";

    internal static string Failing(string body) => Config + "Config Load(int port) {\n" + body + "    return Config(port)\n}\n\n"
        + "per run Config config = Config(1)\nper run Config other = Load(2)\n\ntest \"first\" {\n    check config.Port == 1\n}\n\ntest \"second\" {\n    check other.Port == 2\n}\n";

    [Fact]
    public void A_value_that_fails_ends_the_run_before_the_first_test()
    {
        // Y15: the error's lines as `kurz run` writes them, then which value failed and how to run it again, and every test not run
        // (proposed: the words and the counts)
        var program = Program(Failing("    List<int> ports = [1]\n    print(ports[port])\n"));
        var executable = toolchain.Build(program, "values-crash");
        var trace = OperatingSystem.IsLinux() ? "  at Load in app.kz:5\n  at main in app.kz:10\n" : "";
        Assert.Equal((1, Unrun, "error: index-out-of-range at app.kz:5\n" + trace + Notes("other")), Ran(program, executable));

        // the command of the help line holds the options of the build, which a failure under them needs, and quotes a path with a space
        Assert.EndsWith("  help: `kurz test --seed 7 --allocator counted --limit 4096 \"two words.kz\"` computes it with the same seed\n",
            Ran(program, executable, TestOptions.None with { Built = "--allocator counted --limit 4096 " }, file: "two words.kz").Error, StringComparison.Ordinal);

        var (code, json, _) = Ran(program, executable, new TestOptions(null, [], [], false, true));
        Assert.Equal(1, code);
        var line = Assert.Single(json.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.StartsWith("{\"type\":\"summary\",\"name\":\"app.kz\",\"result\":\"failed\",", line, StringComparison.Ordinal);
        Assert.EndsWith("\"seed\":\"7\",\"output\":\"2 tests: 0 passed, 0 failed, 2 not run\"}", line, StringComparison.Ordinal);
    }

    [Fact]
    public void A_start_that_ends_without_its_values_or_runs_past_its_bound_fails_at_the_value_that_was_running()
    {
        // Y15 (proposed): `callee-crashed` with the exit code, and `call-timeout` with the bound, each at the line of the value
        Assert.Equal((1, Unrun, "error: callee-crashed \"the process of the values for the run ended with exit code 3\" at app.kz:12\n" + Notes("other")),
            Ran(Failing("    if port == 2 {\n        Environment.Exit(3)\n    }\n\n"), "values-exit"));

        var program = Program(Failing("    print(\"waiting\")\n    while port == 2 {\n    }\n\n"));
        using var start = ValuesStart.Of(toolchain.Build(program, "values-bound"), program.RunValues, "app.kz", null, new Dictionary<string, string?>(), bound: 2_000_000_000);
        Assert.Equal(("other", "waiting\nerror: call-timeout \"timed out after 2s\" at app.kz:12\n"), (start.Failed, start.Said));
    }

    /// <summary>A value whose failure case throws.</summary>
    internal const string Throwing = Config + "data Gone\n\nConfig | Gone Find(int x) {\n    if x > 0 {\n        return Gone\n    }\n\n    return Config(x)\n}\n\n"
        + "per run Config config = Find(1) else {\n    Gone => throw \"no config\"\n}" + Reads;

    [Fact]
    public void An_arm_that_throws_is_a_value_that_fails()
    {
        // Y15 (proposed), O9: the failure case an expression handles by a `throw` ends the run with the thrown text, at the line of the throw
        var (code, output, error) = Ran(Throwing, "values-throw");
        Assert.Equal((1, "1 test: 0 passed, 0 failed, 1 not run\n"), (code, output));
        Assert.StartsWith("error: thrown at app.kz:14:\nno config\n", error, StringComparison.Ordinal);
        Assert.EndsWith(Notes("config"), error, StringComparison.Ordinal);
    }

    /// <summary>A value whose code runs four actors at one turn, each of which prints its name.</summary>
    internal const string Speakers = Config + "actor Speaker(string Name) {\n    pub void Say() {\n        print(Name)\n    }\n\n    pub int Said() => 1\n}\n\n"
        + "Config Load() {\n    a = spawn Speaker(\"a\")\n    b = spawn Speaker(\"b\")\n    c = spawn Speaker(\"c\")\n    d = spawn Speaker(\"d\")\n"
        + "    send a.Say()\n    send b.Say()\n    send c.Say()\n    send d.Say()\n    return Config(a.Said() + b.Said() + c.Said() + d.Said())\n}\n\n"
        + "per run Config config = Load()\n\ntest \"one\" {\n    check config.Port == 4\n}\n\ntest \"two\" {\n    check config.Port == 4\n}\n";

    [Fact]
    public void A_value_draws_from_the_seed_of_the_run_whatever_tests_are_picked()
    {
        // Y15 (proposed), Y11: the order of four actors ready at one turn is drawn from the run's seed, and no test's name goes into it
        string Order(ulong seed, TestOptions options)
        {
            var emitted = Compile(Speakers).Program!; // one build for each seed, which the runner hands to the process (Y22)
            var (code, _, error) = Ran(emitted, toolchain.Build(emitted, $"values-seed-{seed}"), options, seed);
            Assert.Equal(0, code);
            return error;
        }

        var whole = Order(1, TestOptions.None);
        Assert.Equal(["a", "b", "c", "d"], whole.Split('\n', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal));
        Assert.Equal(whole, Order(1, new TestOptions("two", [], [], false, false)));
        Assert.NotEqual(whole, Order(2, TestOptions.None)); // the seeds 1 and 2 draw two orders
    }

    [Fact]
    public void A_start_under_a_seed_of_a_sweep_that_cannot_write_its_file_blames_no_value()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // as in the test of a run with one seed
        }

        var program = Path.Combine(root, "program"); // under the seed 7 it writes the one value, which has no bytes, and its test passes
        File.WriteAllText(program, "#!/bin/sh\nif [ \"$KURZ_SEED\" != 7 ]; then echo 'error: test-values (28)' >&2; exit 1; fi\nif [ \"$KURZ_TEST\" = values ]; then printf '\\0\\0\\0\\0\\0\\0\\0\\0' > \"$KURZ_VALUES\"; else echo 'test \"reads\" ... ok'; fi\n");
        File.SetUnixFileMode(program, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        using var output = new StringWriter();
        using var error = new StringWriter();
        var code = TestRunner.Write(program, [new TestEntry("\"reads\"", 5, TestRunner.DefaultBound, "reads", [], null)], "app.kz", 7, 1, null, new Dictionary<string, string?>(), TestOptions.None with { Seeds = 2 }, output, error: error, values: [new("config", 3)]);
        Assert.Equal((1, ""), (code, error.ToString()));
        Assert.StartsWith($"test \"reads\" ... FAILED (seed 8)\n    the values for the run could not be written to a file in {root}, so the test did not run; free space there, or let this account write there:\n    error: test-values (28)\n",
            output.ToString().ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_start_that_cannot_write_its_file_blames_no_value()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // a script stands for the program, whose start finds no room on the disk
        }

        var program = Path.Combine(root, "program");
        File.WriteAllText(program, "#!/bin/sh\necho 'error: test-values (28)' >&2\nexit 1\n");
        File.SetUnixFileMode(program, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        using var output = new StringWriter();
        using var error = new StringWriter();
        var code = TestRunner.Write(program, [new TestEntry("\"reads\"", 5, TestRunner.DefaultBound, "reads", [], null)], "app.kz", 7, 1, null, new Dictionary<string, string?>(), TestOptions.None, output, error: error, values: [new("config", 3)]);
        Assert.Equal((1, "1 test: 0 passed, 0 failed, 1 not run\n", $"error: test-values (28)\n  note: the values for the run could not be written to a file in {root}, so no test ran\n  help: free space there, or let this account write there\n"), (code, output.ToString(), error.ToString()));
    }

    [Fact]
    public void A_folder_s_files_each_compute_their_own_values_and_a_failing_one_fails_its_file_alone()
    {
        // Y15 (proposed), Y13, F10: the values of a program of several files are computed in the order of its files, and every file's tests read them
        void Put(string name, string text)
        {
            var path = Path.Combine(root, "cases", name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }

        Put("bad.kz", Failing("    List<int> ports = [1]\n    print(ports[port])\n"));
        Put("good.kz", Config + "Config Load() {\n    print(\"loading\")\n    return Config(1)\n}\n\nper run Config config = Load()" + Reads);
        Put("shop/project.kz", "");
        Put("shop/a.kz", "data Config(int Port)\n\nper run Config config = Config(1)\n");
        Put("shop/b.kz", "per run Config next = Config(config.Port + 1)\n\ntest \"both\" {\n    check next.Port == config.Port + 1\n}\n");
        Put("early/project.kz", ""); // a value read in a file before its own
        Put("early/a.kz", "data Config(int Port)\n\nper run Config first = Config(config.Port)\n");
        Put("early/b.kz", "per run Config config = Config(1)\n\ntest \"reads\" {\n    check first.Port == config.Port\n}\n");
        Put("twice/project.kz", ""); // one name in two files
        Put("twice/a.kz", "data Config(int Port)\n\nper run Config config = Config(1)\n");
        Put("twice/b.kz", "per run Config config = Config(2)" + Reads);
        var folder = Path.Combine(root, "cases").Replace('\\', '/');
        var (code, output, error) = Processes.Capture(CommandTests.Host, [CommandTests.Dll, "test", "--seed", "7", folder], null, TimeSpan.FromMinutes(3));
        output = output.Replace("\r\n", "\n", StringComparison.Ordinal);
        Assert.StartsWith("test \"bad.kz\" ... FAILED\n    error: index-out-of-range at bad.kz:5\n", output, StringComparison.Ordinal);
        Assert.Contains("      note: the value for the run `other` failed, so no test of the file ran (seed 7)\n      help: `kurz test --seed 7 ", output, StringComparison.Ordinal);
        Assert.Contains("test \"early\" ... FAILED\n    the program does not compile:\n        early/a.kz:3: unknown-name: `config` is a value for the run, ", output, StringComparison.Ordinal);
        Assert.Contains("test good.kz: \"reads\" ... ok\ntest shop: \"both\" ... ok\ntest \"twice\" ... FAILED\n    the program does not compile:\n        twice/b.kz:1: redeclared: `config` ", output, StringComparison.Ordinal);
        Assert.EndsWith("\n7 tests: 2 passed, 3 failed, 2 not run\n", output, StringComparison.Ordinal); // `bad.kz` one failed and its two tests not run (proposed)
        Assert.Equal((1, "loading\n"), (code, error.Replace("\r\n", "\n", StringComparison.Ordinal)));
    }

    // ---- the bytes --------------------------------------------------------------------------------

    /// <summary>A value of every shape a value for the run may have: plain and block `data` types, a family, one without fields, and lists, maps and unions of them.</summary>
    internal const string Every = """
enum Plan { Free, Pro }

flags Access { Read, Write, Run }

data Address(string Street, int Number)

data Node(string Name, Node? Next)

data Shape(string Label)

data Circle(double Radius) : Shape

data Group(List<Shape> Parts) : Shape

data Nothing

data Mark

data Star : Mark

union Setting(Address, int, string, Node, Nothing)

data Texts(string Host, string Empty, List<string> Names, string? Maybe, string? Missing, char Sign)

data Numbers(int Port, long Big, double Ratio, decimal Price, List<int> Many, List<int> None, List<List<int>> Deep, bool Live, List<byte> Bytes, timestamp At, duration Wait)

data Config(Texts Text, Numbers Number, Address Home, List<Address> Homes, Node Chain, List<Shape> Shapes, Nothing Unit, List<Mark> Marks, List<Setting> Settings, List<int>? Some, List<int>? NoList, Node? NoNode, Plan Plan, Access Rights, Map<string, int> Ages, Map<Address, List<Node>> Owners, Map<int, Map<int, string>> Nested, Map<string, int> NoAges)

string Made(string text) => "{text}!"

Node Chain(int count) {
    mut Node chain = Node("last", null)
    for i in 0..count {
        chain = Node("n{i}", chain)
    }

    return chain
}

int Depth(Node node) {
    mut Node at = node
    mut int depth = 1
    loop {
        match at.Next {
            Node n => {
                depth = depth + 1
                at = n
            }
            null => return depth
        }
    }
}

Config Load() {
    home = Address(Made("Main"), 7)
    mut ages = Map<string, int>()
    for i in 0..100 {
        ages["name {i}"] = i * i
    }

    mut owners = Map<Address, List<Node>>()
    owners[home] = [Chain(3), Chain(1)]
    owners[Address("", 0)] = []
    mut inner = Map<int, string>()
    inner[5] = Made("five")
    mut nested = Map<int, Map<int, string>>()
    nested[1] = inner
    nested[2] = Map<int, string>()
    return Config(
        Texts(Made("host"), "", ["a", "", Made("üö€")], Made("maybe"), null, 'x'),
        Numbers(8080, 9223372036854775807, 0.1, 12.50m, [1, 2, 3], [], [[1], [], [2, 3]], true, [1, 255], timestamp.FromUnixSeconds(1798419723), 90s),
        home, [home, Address("Side", 2)], Chain(50000),
        [Shape(Made("s")), Circle("c", 1.5), Group("g", [Circle("in", 2.5), Shape("side")])],
        Nothing, [Mark, Star],
        [1, Made("two"), home, Chain(2), Nothing], [4, 5], null, null, Plan.Pro, Access.Read | Access.Run,
        ages, owners, nested, Map<string, int>())
}

per run Config config = Load()

test "holds" {
    print("{config.Text} {config.Number}")
    print("{config.Home} {config.Homes} {config.Shapes} {config.Unit} {config.Marks} {config.Settings}")
    print("{Depth(config.Chain)} {config.Some} {config.NoList} {config.NoNode} {config.Plan} {config.Rights}")
    print("{config.Ages.Count} {config.Ages["name 99"]} {config.Owners.Count} {config.Owners[config.Home]} {config.Owners[Address("", 0)]} {config.Nested[1]} {config.Nested[2]?.Count ?? -1} {config.NoAges.Count}")
}

test "changes a copy" {
    mut ages = config.Ages
    ages["name 1"] = 7
    mut names = config.Text.Names
    names.Add("more")
    check config.Ages["name 1"] == 1 && ages["name 1"] == 7
    check config.Text.Names.Count == 3 && names.Count == 4
    check config.Shapes[2] == Group("g", [Circle("in", 2.5), Shape("side")])
    Setting nothing = Nothing
    check config.Settings[4] == nothing && config.Settings[0] != nothing
}

""";

    [Fact]
    public void A_test_reads_the_value_the_start_computed_whatever_it_holds()
    {
        // Y15: the bytes read back are the value: a test's process that reads them writes what one that computes the value writes,
        // under each allocator, a chain of 50000 blocks among them, which no stack holds, and a map's entries found under the hash of
        // the process that reads them
        foreach (var (runtime, name) in new[] { (toolchain.Runtime, "plain"), (ListTests.Fenced, "fenced"), (ListTests.Bytes(), "counted") })
        {
            var program = Program(Every, runtime);
            var executable = toolchain.Build(program, $"values-every-{name}");
            var (code, output, error) = Process(executable, "0", null);
            Assert.Equal((0, ""), (code, error));
            Assert.Contains("Radius = 2.5", output, StringComparison.Ordinal); // the positive control: the lines hold the value
            Assert.Contains("50002 [4, 5] null null Pro Read | Run", output, StringComparison.Ordinal);
            using var start = ValuesStart.Of(executable, program.RunValues, "app.kz", null, new Dictionary<string, string?>());
            Assert.Equal((null, ""), (start.Failed, start.Said));
            Assert.Equal((0, output, ""), Process(executable, "0", start.Environment[TestRunner.ValuesVariable]));
            Assert.Equal((0, "test \"changes a copy\" ... ok\n", ""), Process(executable, "1", start.Environment[TestRunner.ValuesVariable]));
        }
    }

    [Fact]
    public void A_chain_through_the_values_of_maps_is_written_and_read_whatever_its_length()
    {
        // Y15: each link is the value of a map in the link before it, so a drain at each entry took a stack frame for each link
        const string Chain = """
            data Node(int Number, Map<string, Node> Next)

            Node Links(int count) {
                mut Node at = Node(0, Map<string, Node>())
                for i in 1..count {
                    mut next = Map<string, Node>()
                    next["k"] = at
                    at = Node(i, next)
                }

                return at
            }

            per run Node chain = Links(200000)

            test "reads every link" {
                mut at = chain
                mut links = 0
                while at.Next.Count == 1 {
                    next = at.Next["k"] ?? chain
                    check next.Number == at.Number - 1
                    at = next
                    links = links + 1
                }

                check links == 200000 && at.Number == 0
            }

            """;
        Assert.Equal((0, "test \"reads every link\" ... ok\n1 test: 1 passed, 0 failed, 0 not run\n", ""), Ran(Chain.ReplaceLineEndings("\n"), "values-chain"));
    }
}
