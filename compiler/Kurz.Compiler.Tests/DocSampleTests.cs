using Kurz.Compiler.Build;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// Y19: the fenced blocks of the <c>///</c> comments of a program under <c>kurz test</c>: which blocks are samples, what each is named and
/// sees, what its mark asks of its build, and what a run says of one that fails. No case of the corpus shows one, since a case with a
/// header runs no block, so the rule stands on these tests.
/// </summary>
public sealed class DocSampleTests : IDisposable
{
    private readonly string[] command = [CommandTests.Host, CommandTests.Dll]; // and the words that name what it builds with
    private readonly string[] own = [];
    private readonly string[] fenced = []; // those under `--allocator fenced`, which takes a runtime of its own (Y14)
    private readonly string root = Directory.CreateTempSubdirectory("kurz-samples-").FullName.Replace('\\', '/');

    public DocSampleTests()
    {
    }

    /// <summary>The same scenes for the compiler written in Kurz (issue K1321).</summary>
    internal DocSampleTests(string executable, string[] words, string[] fencedWords)
    {
        command = [executable];
        own = words;
        fenced = fencedWords;
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    private (int Code, string Output, string Error) Ran(params string[] arguments) =>
        Processes.Capture(command[0], [.. command[1..], arguments[0], .. arguments.Contains("fenced") ? fenced : own, .. arguments[1..]], null, TimeSpan.FromMinutes(3));

    private string Written(string name, string text)
    {
        var path = $"{root}/{name}";
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text.ReplaceLineEndings("\n"));
        return path;
    }

    /// <summary>What the command writes, the folder of the test's files taken off the names.</summary>
    private (int Code, string Output, string Error) Kurz(params string[] arguments)
    {
        var (code, output, error) = Ran(["test", "--seed", "5", .. arguments]);
        string Named(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace($"{root}/", string.Empty, StringComparison.Ordinal);
        return (code, Named(output), Named(error));
    }

    private const string Math = """
        /// Adds two numbers.
        ///
        /// ```
        /// check Add(1, 2) == 3
        /// ```
        ///
        /// ```kurz
        /// print("wrong")
        /// check Add(1, 2) == 4
        /// ```
        ///
        /// ```text
        /// no Kurz (
        /// ```
        int Add(int a, int b) => a + b

        test "adds" {
            check Add(2, 2) == 4
        }

        data Point(int X, int Y) {
            /// ```
            /// check Point(1, 2).Sum() == 3
            /// ```
            pub int Sum() => X + Y
        }

        """;

    [Fact]
    public void Each_block_is_a_test_after_the_tests_of_its_file_named_after_what_it_documents()
    {
        var file = Written("math.kz", Math);
        Assert.Equal((1, """
            test "adds" ... ok
            test "Add (line 3)" ... ok
            test "Add (line 7)" ... FAILED (seed 5)
                check-failed "Add(1, 2) == 4 (3 == 4)" at math.kz:9
                wrong
            test "Point.Sum (line 22)" ... ok
            4 tests: 3 passed, 1 failed, 0 not run

            """.ReplaceLineEndings("\n"), ""), Kurz(file));
        Assert.Equal((0, "test \"Point.Sum (line 22)\" ... ok\n4 tests: 1 passed, 0 failed, 3 not run\n", ""), Kurz("--filter", "Point", file));
        Assert.Contains("\"name\":\"Add (line 3)\",\"result\":\"passed\"", Kurz("--format", "json", "--filter", "line 3", file).Output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_block_marked_error_passes_where_its_build_gives_that_error_alone()
    {
        var file = Written("errors.kz", """
            /// ```error assign-immutable
            /// x = One()
            /// x = 2
            /// print(x)
            /// ```
            /// ```kurz error assign-immutable
            /// print(One())
            /// ```
            /// ```error unknown-name
            /// x = One()
            /// x = 2
            /// print(x)
            /// ```
            /// ```error
            /// ```
            /// ```kurz ignore
            /// ```
            /// ```
            /// print(Two())
            /// ```
            /// ```error syntax
            /// test "inner" {
            /// }
            /// ```
            int One() => 1

            """);
        var (code, output, error) = Kurz(file);
        Assert.Equal((1, ""), (code, error));
        var lines = output.Split('\n');
        Assert.Equal("test \"One (line 1)\" ... ok", lines[0]);
        Assert.Equal(["test \"One (line 6)\" ... FAILED (seed 5)", "    expected: error assign-immutable", "    got: the sample compiles"], lines[1..4]);
        Assert.Equal(["test \"One (line 9)\" ... FAILED (seed 5)", "    expected: error unknown-name"], lines[4..6]);
        Assert.StartsWith("    got: errors.kz:11: assign-immutable: ", lines[6], StringComparison.Ordinal);
        Assert.Equal(["test \"One (line 14)\" ... FAILED (seed 5)", "    the mark `error` is not `kurz`, `error <id>` or `kurz error <id>`"], lines[7..9]);
        Assert.Equal(["test \"One (line 16)\" ... FAILED (seed 5)", "    the mark `kurz ignore` is not `kurz`, `error <id>` or `kurz error <id>`"], lines[9..11]);
        Assert.Equal(["test \"One (line 18)\" ... FAILED (seed 5)", "    the sample does not compile:"], lines[11..13]);
        Assert.StartsWith("        errors.kz:19: unknown-name: ", lines[13], StringComparison.Ordinal);
        Assert.Equal(["test \"One (line 21)\" ... ok", "7 tests: 2 passed, 5 failed, 0 not run", ""], lines[14..]);
    }

    [Fact]
    public void A_sample_declares_at_the_top_level_and_sees_what_a_test_of_its_file_sees_but_no_value_for_the_run()
    {
        var file = Written("sees.kz", """"
            /// ```
            /// data Pair(int A, int B)
            /// int Both(Pair p) => p.A + p.B
            /// p = Pair(One(), 2)
            /// check Both(p) == 3
            /// ```
            /// ```error unknown-name
            /// check config.Port == 1
            /// ```
            int One() => 1

            data Config(int Port)

            per run Config config = Config(One())

            test "reads" {
                check config.Port == 1
            }

            //// ```
            //// check One() == 2
            //// ```
            string Text() => """
                /// ```
                /// check One() == 2
                /// ```
                """

            print(Text()) /// ```

            """");
        Assert.Equal((0, "test \"reads\" ... ok\ntest \"One (line 1)\" ... ok\ntest \"One (line 7)\" ... ok\n3 tests: 3 passed, 0 failed, 0 not run\n", ""), Kurz(file));
        Assert.Equal((0, "test \"One (line 1)\" ... ok\n3 tests: 1 passed, 0 failed, 2 not run\n", ""), Kurz("--allocator", "fenced", "--filter", "line 1", file));
    }

    [Fact]
    public void A_folder_names_each_sample_after_its_file_and_a_file_of_samples_alone_has_tests()
    {
        var project = $"{root}/shop";
        Written("shop/project.kz", "");
        Written("shop/lib.kz", "/// ~~~~\n/// check Two() == 2\n/// ~~~\n/// ~~~~\nint Two() => 2\n");
        Written("shop/main.kz", "/// ```\n/// check Two() == 3\n/// ```\nprint(Two())\n");
        var (code, output, error) = Kurz(project);
        Assert.Equal((1, ""), (code, error));
        Assert.Contains("lib.kz: \"Two (line 1)\" ... FAILED (seed 5)\n    the sample does not compile:\n", output, StringComparison.Ordinal); // the shorter fence is a line of the block
        Assert.Contains("main.kz: \"line 1\" ... FAILED (seed 5)\n    check-failed \"Two() == 3 (2 == 3)\" at ", output, StringComparison.Ordinal);
        Assert.EndsWith("2 tests: 0 passed, 2 failed, 0 not run\n", output, StringComparison.Ordinal);

        Written("cases/math.kz", Math);
        Written("cases/only.kz", "/// ```\n/// retry 3 {\n///     check One() == 1\n/// } else {\n///     print(\"no\")\n/// }\n/// ```\nint One() => 1\n");
        Written("cases/nine.kz", "// expect: output\n// | 9\n\n/// ```\n/// check 1 == 2\n/// ```\nprint(9)\n");
        Assert.Equal((1, """
            test math.kz: "adds" ... ok
            test math.kz: "Add (line 3)" ... ok
            test math.kz: "Add (line 7)" ... FAILED (seed 5)
                check-failed "Add(1, 2) == 4 (3 == 4)" at math.kz:9
                wrong
            test math.kz: "Point.Sum (line 22)" ... ok
            test "nine.kz" ... ok
            test only.kz: "One (line 1)" ... ok
            6 tests: 5 passed, 1 failed, 0 not run

            """.ReplaceLineEndings("\n"), ""), Kurz($"{root}/cases"));
    }

    [Fact]
    public void A_misspelt_kurz_fails_its_block_and_the_name_of_another_language_leaves_it_out()
    {
        string[] misspelt = ["Kurz", "KURZ", "kz", "KZ", "kurs", "Kutz", "krz", "urz", "kur", "kurzz", "ckurz", "kuurz", "ukrz", "kruz", "kuzr", "kürz", "KURŽ", "kurzé", "кurz"];
        string[] others = ["text", "sh", "csharp", "rust", "kotlin", "kt", "sql", "kql", "krl", "k", "z", "ku", "kuzu", "zurk", "short", "kü", "日本", "kürž"];
        var lines = string.Concat(misspelt.Concat(others).Select(w => $"/// ```{w}\n/// check 1 == 2\n/// ```\n"));
        var words = string.Concat(misspelt.Select((w, i) => $"test \"One (line {(3 * i) + 1})\" ... FAILED (seed 5)\n    the mark `{w}` is a misspelt `kurz`: write `kurz`, or no mark at all\n"));
        Assert.Equal((1, words + "19 tests: 0 passed, 19 failed, 0 not run\n", ""), Kurz(Written("misspelt.kz", lines + "int One() => 1\n")));
        Assert.StartsWith("test \"One (line 1)\" ... FAILED (seed 5)\n    the mark `kz` is a misspelt `kurz`: write", Kurz(Written("error.kz", "/// ```kz error syntax\n/// if {\n/// ```\nint One() => 1\n")).Output, StringComparison.Ordinal);
    }

    [Fact]
    public void No_check_of_a_block_is_passed_over_where_its_comment_ends_before_its_fence_or_its_fence_stands_deep()
    {
        var file = Written("gap.kz", "/// ```\n/// check 1 == 1\n\n/// check 1 == 2\n/// ```\nint One() => 1\n\n/// -   deep:\n///\n///     ```\n///     check One() == 2\n///     ```\nint Two() => 2\n");
        const string Open = "    no line of the comment closes the fence of this sample: each line of a sample starts with `///`, an empty one too\n";
        Assert.Equal((1, "test \"One (line 1)\" ... FAILED (seed 5)\n" + Open + "test \"One (line 5)\" ... FAILED (seed 5)\n" + Open
            + "test \"Two (line 10)\" ... FAILED (seed 5)\n    check-failed \"One() == 2 (1 == 2)\" at gap.kz:11\n3 tests: 0 passed, 3 failed, 0 not run\n", ""), Kurz(file));
    }

    [Fact]
    public void A_sample_that_does_not_compile_says_what_a_sample_cannot_hold()
    {
        var file = Written("help.kz", """
            data Config(int Port)

            per run Config config = Config(1)

            /// ```
            /// check config.Port == 1
            /// ```
            ///
            /// ```
            /// if true {
            /// ```
            ///
            /// ```error syntax
            /// per run Config other = Config(2)
            /// ```
            class Box

            test "adds" tags fast {
                check config.Port == 1
            }

            """);
        var (code, output, error) = Kurz(file);
        Assert.Equal((1, ""), (code, error));
        Assert.Contains("test \"Box (line 5)\" ... FAILED (seed 5)\n    the sample does not compile:\n        help.kz:6: unknown-name: ", output, StringComparison.Ordinal);
        Assert.Contains("\n    help: `config` is a value for the run (`per run`), which the tests read and a sample does not\ntest \"Box (line 9)\" ... FAILED (seed 5)\n", output, StringComparison.Ordinal);
        Assert.EndsWith("\n    help: a block that is no Kurz carries the name of its language after the fence, as in ```text\ntest \"Box (line 13)\" ... ok\n4 tests: 2 passed, 2 failed, 0 not run\n", output, StringComparison.Ordinal);
        Assert.Equal((0, "test \"adds\" ... ok\n4 tests: 1 passed, 0 failed, 3 not run\n", ""), Kurz("--only", "fast", file));
        Assert.StartsWith("test \"Box (line 5)\" ", Kurz("--exclude", "fast", file).Output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_mark_s_words_stand_apart_by_tabs_and_commas_and_each_error_of_the_block_has_its_id()
    {
        var file = Written("marks.kz", "/// ```kurz,error\tunknown-name\n/// print(no)\n/// print(none)\n/// ```\n/// ```error unknown-name\n/// print(no)\n/// x = 1\n/// x = 2\n/// ```\nint One() => 1\n");
        var (code, output, _) = Kurz(file);
        Assert.Equal(1, code);
        Assert.StartsWith("test \"One (line 1)\" ... ok\ntest \"One (line 5)\" ... FAILED (seed 5)\n    expected: error unknown-name\n    got: marks.kz:6: unknown-name: ", output, StringComparison.Ordinal);
        Assert.Contains("\n    got: marks.kz:8: assign-immutable: ", output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_lint_of_a_sample_fails_it_where_a_lint_fails_a_build()
    {
        var file = Written("lint.kz", "/// ```\n/// print(Md5.Hash(\"a\".Bytes).Count)\n/// ```\nint One() => 1\n\nprint(One())\n");
        Assert.Equal((0, "test \"One (line 1)\" ... ok\n    16\n1 test: 1 passed, 0 failed, 0 not run\n", ""), Kurz(file));
        var fatal = Kurz("--warnings-as-errors", file);
        Assert.Equal(1, fatal.Code);
        Assert.Contains("    the sample does not compile:\n        lint.kz:2: md5-insecure: ", fatal.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Other_commands_read_the_blocks_as_comments()
    {
        var file = Written("math.kz", Math + "print(Add(1, 1))\n");
        var (code, output, _) = Ran("run", file);
        Assert.Equal((0, "2\n"), (code, output.Replace("\r\n", "\n", StringComparison.Ordinal)));
    }
}
