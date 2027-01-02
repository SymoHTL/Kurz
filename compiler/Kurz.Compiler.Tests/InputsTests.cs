using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary> Y17: the generated inputs of a test with parameters (assumed there): the types that have a generator, the inputs of a run,
/// the smallest one that fails and the row it is printed as, and the runs of <c>kurz test</c> with each of its options.
/// </summary>
public sealed class InputsTests(Toolchain toolchain) : IClassFixture<Toolchain>, IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("kurz-inputs-").FullName;

    public void Dispose() => Directory.Delete(root, recursive: true);

    private void Written(string name, string text)
    {
        var path = Path.Combine(root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text.ReplaceLineEndings("\n"));
    }

    private (int Code, string Output, string Error) Kurz(params string[] arguments)
    {
        var (code, output, error) = Processes.Capture(CommandTests.Host, [CommandTests.Dll, .. arguments], root, TimeSpan.FromMinutes(5), new Dictionary<string, string?> { ["CI"] = null, ["KURZ_TRACE"] = "0" });
        return (code, output.ReplaceLineEndings("\n"), error.ReplaceLineEndings("\n"));
    }

    private static List<string> Errors(string program)
    {
        var bag = new DiagnosticBag();
        var tree = Parser.Parse(SourceText.FromString("app.kz", program.ReplaceLineEndings("\n")), bag);
        Assert.False(bag.HasErrors, string.Join("; ", bag.Sorted));
        Checker.Check(tree, bag, [], CorpusTests.StdChecker.Value);
        return [.. bag.Sorted.Where(d => d.Kind != DiagnosticKind.Warning).Select(d => $"{d.Line} {d.Id}: {d.Message}")];
    }

    // ---- the types that have a generator -----------------------------------------------------------------

    private const string Types = """
        class Cart(int n) { pub int N() => n }
        actor Bot { pub int F() => 1 }
        interface Sized { int Size() }
        closed data Shape
        data Circle(int R) : Shape
        data Loop(int N, Loop Next)
        data Tree(int N, List<Tree> Kids)
        data Chain(int N, Chain? Next)
        data Held(string Name, List<Cart> Carts)
        data Box<T>(T Item)
        flags Set { A, B }
        enum Color { Red, Green }
        union Expr(Num, Add)
        data Num(int N)
        data Add(Expr Left, Expr Right)
        union Json(string, double, bool, List<Json>, Map<string, Json>)

        """;

    [Theory]
    [InlineData("Cart c", "`c` of the test: `Cart` is none of the numbers")]
    [InlineData("Bot b", "`b` of the test: `Bot` is none of the numbers")]
    [InlineData("Sized s", "`s` of the test: `Sized` is none of the numbers")]
    [InlineData("(int) => int f", "`f` of the test: `(int) => int` is none of the numbers")]
    [InlineData("List<Cart?> c", "`c` of the test: `Cart`, inside `List<Cart?>`, is none of the numbers")]
    [InlineData("int | Cart u", "`u` of the test: `Cart`, inside `int | Cart`, is none of the numbers")]
    [InlineData("Box<Cart> b", "`b` of the test: `Cart`, inside `Box<Cart>`, is none of the numbers")]
    [InlineData("int n, Held h", "`h` of the test: `Cart`, inside `Held`, is none of the numbers")]
    [InlineData("Shape? s", "`s` of the test: `Shape`, inside `Shape?`, is `closed`")]
    [InlineData("Loop l", "`l` of the test: `Loop` holds another of its own type in every value")]
    [InlineData("Set s", "`s` of the test: `Set` is none of the numbers")]
    [InlineData("instant i", "`i` of the test: `instant` is none of the numbers")]
    [InlineData("timestamp t", "`t` of the test: `timestamp` is none of the numbers")]
    [InlineData("longduration d", "`d` of the test: `longduration` is none of the numbers")]
    [InlineData("Secret<string> s", "`s` of the test: `Secret<string>` is none of the numbers")]
    public void A_parameter_no_input_is_made_for_is_an_error_at_the_line_of_a_test_without_rows(string parameters, string error)
    {
        foreach (var words in new[] { "", " tags slow" })
        {
            Assert.StartsWith($"18 no-generator: no input is made for the parameter {error}", Assert.Single(Errors($"{Types}\ntest \"t\" ({parameters}){words} {{\n    check true\n}}\n")), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_test_whose_rows_give_the_values_needs_no_generator_and_without_them_each_parameter_that_has_none_is_named()
    {
        string Test(string rows) => $"{Types}\ntest \"t\" (Cart a, int b,\n    Bot c){rows} {{\n    check b == 2\n}}\n";
        Assert.Empty(Errors(Test(" rows (Cart(1), 2, spawn Bot())")));
        Assert.Empty(Errors($"{Types}\ntest \"t\" (Shape a, Set b, instant c, Secret<string> d, (int) => int e) rows (Circle(1), Set.A, instant.Now, Secret(\"x\"), n => n) {{\n    check e(1) == 1\n}}\n"));
        Assert.StartsWith("19 type-mismatch: ", Assert.Single(Errors(Test(" rows (Cart(1), 2, 3)"))), StringComparison.Ordinal); // the row is a call of the test all the same
        var errors = Errors(Test(string.Empty));
        Assert.Equal(2, errors.Count);
        Assert.StartsWith("18 no-generator: no input is made for the parameter `a` ", errors[0], StringComparison.Ordinal);
        Assert.StartsWith("18 no-generator: no input is made for the parameter `c` ", errors[1], StringComparison.Ordinal);
    }

    [Fact]
    public void A_union_whose_every_case_holds_another_value_of_these_types_is_the_type_the_error_names()
    {
        var error = Assert.Single(Errors("data A(B Of)\ndata B((A | B) Next)\ntest \"t\" (A a) {\n    check true\n}\n"));
        Assert.StartsWith("3 no-generator: no input is made for the parameter `a` of the test: `A | B`, inside `A`, ", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("sbyte a, byte b, short c, ushort d, int e, uint f, long g, ulong h")]
    [InlineData("float a, double b, decimal c, duration d, bool e, char f, string g")]
    [InlineData("Color a, Color? b, int? c, int | string d, List<int?> e, Map<string, List<Color>> f")]
    [InlineData("Circle a, Tree b, Chain c, Box<Box<int>> d, Expr e, Json f")]
    public void The_types_that_have_a_generator_are_checked_with_no_error(string parameters)
    {
        Assert.Empty(Errors($"{Types}\ntest \"t\" ({parameters}) {{\n    check true\n}}\n"));
    }

    // ---- the run -----------------------------------------------------------------------------------------

    private const string Reverse = """
        List<int> Reversed(List<int> xs) {
            mut ys = List<int>()
            mut i = xs.Count - 1
            while i > 0 {
                ys.Add(xs[i])
                i = i - 1
            }

            return ys
        }

        test "adds" (int a, int b) {
            check a +% b == b +% a
        }

        test "small" (int a) rows (1), (2) {
            print("a is {a}")
            check a < 1000
        }

        test "reverse" (List<int> xs) {
            check Reversed(xs).Count == xs.Count
        }

        """;

    [Fact]
    public void A_test_with_parameters_runs_on_100_inputs_after_its_rows_and_shows_the_smallest_that_fails_as_a_row()
    {
        Written("users.kz", Reverse);
        var (code, output, error) = Kurz("test", "--seed", "1234", "users.kz");
        Assert.Equal((1, ""), (code, error));
        Assert.Equal("""
            test "adds" ... ok (100 inputs)
            test "small" (1) ... ok
                a is 1
            test "small" (2) ... ok
                a is 2
            test "small" ... FAILED (seed 1234)
                check-failed "a < 1000 (1000 < 1000)" at users.kz:18
                input: (1000), the smallest found, at input N of 100
                help: add `(1000)` to the rows of the test
                help: `kurz test --seed 1234 --filter "small" users.kz` repeats this run
                a is 1000
            test "reverse" ... FAILED (seed 1234)
                check-failed "Reversed(xs).Count == xs.Count (0 == 1)" at users.kz:22
                input: ([0]), the smallest found, at input N of 100
                help: add `rows ([0])` to the test
                help: `kurz test --seed 1234 --filter "reverse" users.kz` repeats this run
            5 tests: 3 passed, 2 failed, 0 not run

            """.ReplaceLineEndings("\n"), Regex.Replace(output, "at input [0-9]+ of", "at input N of"));
        Assert.Equal((code, output, error), Kurz("test", "--seed", "1234", "users.kz")); // the seed gives every input again (Y11)
    }

    /// <summary>A test for each kind of input, that fails on some: what makes it fail holds a few values apart from the others.</summary>
    private const string Failing = """
        data Point(int X, long Y)
        data Tree(int Value, List<Tree> Kids)
        enum Color { Red, Green, Blue }
        union Two(List<int>, List<string>)
        union Under(List<int>, string)
        union Over(List<byte>, Under)
        union Flag(int, bool)
        union Word(string, Flag)
        union Near(int, Word)
        data Y(int N)
        data X(Y Of)
        data P(X Of)
        data Z(int N)
        data Q(Z Of)
        union U(P, Q)
        union M(Second, First)
        data First(List<Y> Ys, List<X> Xs, U Of, List<M> More)
        data Second(P Of, List<M> More)

        int Size(Tree t) {
            mut n = 1
            for k in t.Kids {
                n = n + Size(k)
            }
            return n
        }

        test "sum" (int a, int b) {
            check a < 100 || b < 7
        }

        test "text" (string s) {
            check !s.Contains("\{")
        }

        test "letter" (char c) {
            check c != '\u0000' && c != '\''
        }

        test "map" (Map<string, List<int>> m, int n) {
            check m.Count < 2 || n < 10
        }

        test "tree" (Tree t) {
            check Size(t) < 4
        }

        test "point" (Point p, double d) {
            check p.Y > -1000 || d < 2.5
        }

        test "infinite" (float f) {
            check f - f == f - f
        }

        test "two" (Two t, sbyte? n) {
            if n != null {
                match t {
                    List<int> _ => { }
                    List<string> s => { check s.Count == 0 }
                }
            }
        }

        test "color" (Color c, bool b) {
            check c != Color.Blue || !b
        }

        test "over" (Over o) {
            match o {
                List<byte> _ => { }
                Under _ => { check false }
            }
        }

        test "near" (Near n) {
            match n {
                int _ => { }
                Word w => {
                    match w {
                        string _ => { }
                        Flag f => {
                            match f {
                                int _ => { check false }
                                bool _ => { }
                            }
                        }
                    }
                }
            }
        }

        test "least" (M m) {
            check false
        }

        test "time" (duration d, decimal e) {
            check d < 5min || e < 3
        }

        test "divide" (int a, int b) {
            check a / b * b + a % b == a
        }

        test "smallest" (long a) {
            check a != long.MinValue
        }

        """;

    [Fact]
    public void The_program_of_the_rule_writes_what_the_rule_says_and_its_row_of_a_map_is_the_one_of_the_case()
    {
        var chapter = File.ReadAllText(Path.Combine(CorpusTests.Root, "reference", "20-tests.md")).ReplaceLineEndings("\n");
        var rule = chapter[(chapter.IndexOf("\n### Y17 ", StringComparison.Ordinal) + 1)..];
        rule = rule[..rule.IndexOf("\n### ", StringComparison.Ordinal)];
        var texts = Regex.Matches(rule, "\n```text\n(.*?\n)```\n", RegexOptions.Singleline).Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(4, texts.Count); // the program, what its run writes, the run of rows alone, and the lines of a value that no literal writes
        Assert.Contains("\nwrite under `kurz test --seed 1234 users.kz`\n", rule, StringComparison.Ordinal);
        Written("users.kz", texts[0]);
        Assert.Equal((1, texts[1], ""), Kurz("test", "--seed", "1234", "users.kz"));
        foreach (var (text, name) in new[] { (texts[2], "test-rows-alone.kz"), (texts[3], "test-inputs-smallest.kz") })
        {
            var written = string.Concat(text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => $"// | {l}\n"));
            Assert.Contains(written, File.ReadAllText(Path.Combine(CorpusTests.Root, "corpus", "tests", name)).ReplaceLineEndings("\n"), StringComparison.Ordinal); // which the corpus holds to its run
        }
    }

    [Fact]
    public void The_row_a_failure_prints_pasted_into_the_source_gives_the_same_failure()
    {
        Written("found.kz", Failing);
        var (code, output, error) = Kurz("test", "--seed", "1", "found.kz");
        Assert.Equal((1, ""), (code, error));
        var names = Regex.Matches(Failing, "test \"([a-z]+)\"").Select(m => m.Groups[1].Value).ToList();
        var found = Regex.Matches(output, "test \"([a-z]+)\" \\.\\.\\. FAILED \\(seed 1\\)\n    ([^\n]*) at found\\.kz:[0-9]+\n    input: [^\n]*, the smallest found, at input [0-9]+ of 100\n    help: add `(rows [^`]*)` to the test\n");
        Assert.True(names.SequenceEqual(found.Select(m => m.Groups[1].Value)), output);

        // as a person pastes it, the lines of a map's value among them, with the spaces before each
        var pasted = Failing;
        foreach (Match m in found)
        {
            pasted = Regex.Replace(pasted, $"(test \"{m.Groups[1].Value}\" .*) \\{{\n", l => $"{l.Groups[1].Value} {m.Groups[3].Value} {{\n");
        }

        Written("pasted.kz", pasted);
        var again = Kurz("test", "--seed", "1", "--inputs", "1", "pasted.kz").Output;
        var rows = Regex.Matches(again, "test \"([a-z]+)\" \\(.*\\) \\.\\.\\. FAILED \\(seed 1\\)\n    ([^\n]*) at pasted\\.kz:[0-9]+\n");
        Assert.True(found.Select(m => (m.Groups[1].Value, m.Groups[2].Value)).SequenceEqual(rows.Select(m => (m.Groups[1].Value, m.Groups[2].Value))), $"{output}\n{pasted}\n{again}");
    }

    [Theory]
    [InlineData("sum", "(100, 7)")]
    [InlineData("text", "(\"\\{\")")]
    [InlineData("tree", "(Tree(0, [Tree(0, [Tree(0, [Tree(0, [])])])]))")]
    [InlineData("color", "(Color.Blue, true)")]
    [InlineData("time", "(300s, 3)")]
    [InlineData("divide", "(0, 0)")]
    [InlineData("smallest", "(-9223372036854775808)")]
    [InlineData("over", "((() => { Under v1 = [] return v1 })())")] // `[]` alone is the `List<byte>` too
    [InlineData("near", "((() => { Word v1 = 0 return v1 })())")] // and `0` the `int`, two unions up
    [InlineData("least", "(First([], [], P(X(Y(0))), []))")] // `Q` holds one value less than `P`, so that `First` holds fewer inside another than `Second`
    public void A_failing_input_is_made_as_small_as_it_fails_whatever_the_seed(string test, string smallest)
    {
        Written("found.kz", Failing);
        foreach (var seed in new[] { "1", "2", "3" })
        {
            Assert.Contains($"\n    input: {smallest}, the smallest found, at input ", Kurz("test", "--seed", seed, "--filter", test, "found.kz").Output, StringComparison.Ordinal);
        }
    }

    /// <summary>A test whose last of 40 inputs fails, which the runner gives as it was drawn where it makes none smaller.</summary>
    private const string Last = """
        data Box<T>(T Item)
        data Point(int X, long Y)
        data Tree(int Value, List<Tree> Kids)
        enum Color { Red, Green, Blue }
        union Two(List<int>, List<string>)
        union Json(string, double, bool, List<Json>, Map<string, Json>)

        TESTS
        """;

    private static readonly string[] Shown =
    [
        "sbyte a, byte b, short c, ushort d, int e, uint f, long g, ulong h",
        "float a, double b, decimal c, duration d, bool e, char f, string g",
        "Color a, Color? b, int? c, int | string d, List<byte?> e, Map<string, List<Color>> f",
        "Point a, Tree b, List<Tree> c, Two d, Json e, Map<int, float?> f, (sbyte | decimal)? g, Box<short> h",
    ];

    private static string Body(string parameters) => $"    print(\"{string.Join(" ", parameters.Split(", ").SelectMany(p => p.Split(' ')[^1] is var n && n.Length == 1 ? new[] { $"{{{n}}}" } : []))}\")\n";

    [Fact]
    public void The_text_of_an_input_is_its_value_in_the_source_for_every_type_that_has_a_generator()
    {
        var search = string.Concat(Shown.Select((p, i) => $"static mut int seen{i} = 0\n\ntest \"t{i}\" ({p}) {{\n{Body(p)}    raw {{\n        seen{i} = seen{i} + 1\n        check seen{i} < 40\n    }}\n}}\n\n"));
        var last = Last.Replace("TESTS", search, StringComparison.Ordinal).ReplaceLineEndings("\n");
        var compilation = Builder.Compile(SourceText.FromString("last.kz", last), ["raw"], toolchain.Runtime, testBuild: true, tests: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, "inputs-last");
        var values = Shown.Select(_ => new List<(string Row, string Output)>()).ToArray();
        for (var seed = 1UL; seed <= 12; seed++)
        {
            var results = TestRunner.Run(executable, compilation.Program.Tests, "last.kz", seed, 2, null, new Dictionary<string, string?> { ["KURZ_TRACE"] = "0" }, (_, _) => { }, inputs: new GeneratedInputs(40, Smaller: false));
            foreach (var (i, result) in results.Index())
            {
                Assert.Equal((false, 40), (result.Passed, result.Inputs ?? -1));
                Assert.Contains(result.Words, w => w.StartsWith("note: run alone, this input passes", StringComparison.Ordinal)); // alone it is the first the process runs
                values[i].Add((result.Input!, result.Output.ReplaceLineEndings("\n")));
            }
        }

        // each input as a row, all rows of one program
        var rows = Last.Replace("TESTS", string.Concat(Shown.Select((p, i) => $"test \"t{i}\" ({p}) rows {string.Join(", ", values[i].Select(v => v.Row))} {{\n{Body(p)}}}\n\n")), StringComparison.Ordinal).ReplaceLineEndings("\n");
        var pasted = Builder.Compile(SourceText.FromString("rows.kz", rows), [], toolchain.Runtime, testBuild: true, tests: true);
        Assert.True(pasted.Program is not null, string.Join("; ", pasted.Diagnostics.Sorted));
        var ran = TestRunner.Run(toolchain.Build(pasted.Program, "inputs-rows"), pasted.Program.Tests, "rows.kz", 1, 2, null, new Dictionary<string, string?> { ["KURZ_TRACE"] = "0" }, (_, _) => { }, picks: t => !t.Inputs);
        Assert.Equal(values.SelectMany(v => v.Select(x => x.Output)), ran.Select(r => r.Output.ReplaceLineEndings("\n")));
        Assert.True(values.Sum(v => v.Select(x => x.Row).Distinct().Count()) > 40, string.Join("\n", values.SelectMany(v => v.Select(x => x.Row)))); // the inputs differ
    }

    // ---- an input that does not fail as others do --------------------------------------------------------

    private const string Ends = """
        data Odd(int N) {
            pub int Half = Halved(N)
        }

        int Halved(int n) {
            check n % 2 != 0
            return n / 2
        }

        data Never(int N) {
            pub int Bad = Fails(N)
        }

        int Fails(int n) {
            check n != n
            return n
        }

        int Deep(int n) => n == 0 ? 0 : Deep(n +% 1) +% 1

        actor Worker {
            pub void Fail() {
                throw "down"
            }

            pub int Get() => 1
        }

        test "odd" (Odd o) {
            check o.N < 50
        }

        test "never" (Never n) {
            check n.N == 0
        }

        test "ends" (int n) {
            if n > 500 {
                mut s = "a"
                for i in 1..16 {
                    s = "{s}{s}"
                }

                print(s.Replace("a", s).Bytes.Count)
            }
        }

        test "deep" (int n) {
            if n == 2 {
                print(Deep(1))
            }
        }

        test "late" (int n) within 1s {
            while n > 3 {
            }
        }

        test "asks" (int n) {
            worker = spawn Worker() on crash (c) {
                restart
            }

            if n > 5 {
                send worker.Fail()
            }

            check worker.Get() == 1
        }

        test "says" (int n) {
            print("n is {n}")
            check n > -5
        }

        """;

    [Theory]
    [InlineData("odd", "    check-failed \"o.N < 50 (51 < 50)\" at ends.kz:LINE\n    input: (Odd(51)), the smallest found, at input N of 100\n    help: add `rows (Odd(51))` to the test\n")] // Odd(50) and Odd(0) crash as they are made
    [InlineData("never", "    no input was made for the test: each of 1000 crashed while its values were made, the last with\n    check-failed \"n != n (VALUE != VALUE)\" at ends.kz:LINE\n")]
    [InlineData("ends", "    callee-crashed \"the test's process ended with exit code 1\" at ends.kz:LINE\n    input: (2147483647), at input N of 100\n    help: add `rows (2147483647)` to the test\n    AGAIN\n    error: allocation-failed (4294967296 bytes)\n")]
    [InlineData("deep", "    stack-overflow at ends.kz:LINE\n    input: (2), the smallest found, at input N of 100\n    help: add `rows (2)` to the test\n")]
    [InlineData("late", "    call-timeout \"timed out after 1s\" at ends.kz:LINE\n    input: (2147483647), at input N of 100\n    help: add `rows (2147483647)` to the test\n")]
    [InlineData("asks", "    deadlock \"QUOTED\" at ends.kz:LINE\n    input: (2147483647), at input N of 100\n    help: add `rows (2147483647)` to the test\n")]
    [InlineData("says", "    check-failed \"n > -5 (-5 > -5)\" at ends.kz:LINE\n    input: (-5), the smallest found, at input N of 100\n    help: add `rows (-5)` to the test\n    AGAIN\n    n is -5\n")] // what the other inputs printed is left out
    public void An_input_whose_values_crash_is_none_and_one_that_ends_its_process_is_named_as_it_was_drawn(string test, string lines)
    {
        Written("ends.kz", Ends);
        var (code, output, error) = Kurz("test", "--seed", "1", "--filter", test, "ends.kz");
        Assert.Equal((1, ""), (code, error));
        var again = $"help: `kurz test --seed 1 --filter \"{test}\" ends.kz` repeats this run";
        if (test == "deep" && !OperatingSystem.IsLinux())
        {
            lines = "    callee-crashed \"the test's process ended with exit code -1073741571\" at ends.kz:LINE\n    input: (2), at input N of 100\n    help: add `rows (2)` to the test\n"; // there a stack overflow ends the process (Y12)
        }

        var expected = $"test \"{test}\" ... FAILED (seed 1)\n{(lines.Contains("AGAIN", StringComparison.Ordinal) ? lines.Replace("AGAIN", again, StringComparison.Ordinal) : test == "never" ? lines : $"{lines}    {again}\n")}7 tests: 0 passed, 1 failed, 6 not run\n";
        var seen = Regex.Replace(Regex.Replace(output, "at ends\\.kz:[0-9]+", "at ends.kz:LINE"), "at input [0-9]+ of", "at input N of");
        seen = Regex.Replace(Regex.Replace(seen, "deadlock \".*\" at", "deadlock \"QUOTED\" at"), "\\((-?[0-9]+) != \\1\\)", "(VALUE != VALUE)");
        Assert.Equal(expected, seen);
    }

    [Theory]
    [InlineData("Environment.Exit(3)")]
    [InlineData("Environment.Sleep(60s)")]
    public void The_smallest_found_stands_where_the_process_ends_while_an_input_is_made_smaller(string ends)
    {
        Written("during.kz", $"test \"late\" (List<int> xs) within 5s {{\n    if xs.Count == 2 {{\n        {ends}\n    }}\n\n    check xs.Count < 6\n}}\n");
        var (code, output, error) = Kurz("test", "--seed", "1", "during.kz");
        Assert.Equal((1, ""), (code, error));
        Assert.Matches("^test \"late\" \\.\\.\\. FAILED \\(seed 1\\)\n    check-failed \"xs\\.Count < 6 \\(6 < 6\\)\" at during\\.kz:6\n    input: \\(\\[.*\\]\\), the smallest found, at input 10 of 100\n", output);
        Assert.DoesNotContain("([0, 0, 0, 0, 0, 0])", output, StringComparison.Ordinal); // the search went no further
    }

    [Theory]
    [InlineData("while n > 3 {\n    }", "call-timeout \"timed out after 1s\"", "")]
    [InlineData("if n > 3 {\n        Environment.Exit(3)\n    }", "callee-crashed \"the test's process ended with exit code 3\"", "    ran\n    ran\n    ran\n    ran\n")]
    public void An_end_while_the_values_are_made_names_the_input_by_its_number_and_gives_no_row(string made, string words, string wrote)
    {
        Written("made.kz", $"data Half(int N) {{\n    pub int Value = Halved(N)\n}}\n\nint Halved(int n) {{\n    {made}\n\n    return n / 2\n}}\n\ntest \"made\" (Half h) within 1s {{\n    print(\"n is {{h.N}}\")\n    eprint(\"ran\")\n}}\n");
        var (code, output, error) = Kurz("test", "--seed", "1", "made.kz");
        Assert.Equal((1, ""), (code, error));
        Assert.Equal($"test \"made\" ... FAILED (seed 1)\n    {words} at made.kz:LINE\n    the values of input 5 of 100 were being made\n{wrote}1 test: 0 passed, 1 failed, 0 not run\n",
            Regex.Replace(output, "at made\\.kz:[0-9]+", "at made.kz:LINE"));
    }

    [Fact]
    public void Nothing_that_an_input_past_the_bound_or_one_before_it_wrote_stands_in_its_block()
    {
        Written("late.kz", "test \"late\" (int n) within 1s {\n    print(\"n is {n}\")\n    eprint(\"n was {n}\")\n    while n > 3 {\n    }\n}\n");
        Assert.Equal((1, "test \"late\" ... FAILED (seed 1)\n    call-timeout \"timed out after 1s\" at late.kz:1\n    input: (2147483647), at input 5 of 100\n    help: add `rows (2147483647)` to the test\n    help: `kurz test --seed 1 --filter \"late\" late.kz` repeats this run\n1 test: 0 passed, 1 failed, 0 not run\n", ""),
            Kurz("test", "--seed", "1", "late.kz"));
    }

    [Fact]
    public void A_type_that_refuses_most_values_runs_on_fewer_inputs_than_asked_and_by_hand_the_first_refused_fails_the_test()
    {
        const string few = "data Seven(int N) {\n    pub int Same = Checked(N)\n}\n\nint Checked(int n) {\n    check n == 7\n    return n\n}\n\ntest \"seven\" (Seven s) {\n    check s.N == 7\n}\n";
        Written("few.kz", few);
        var (code, output, error) = Kurz("test", "--seed", "1", "few.kz");
        Assert.Equal((0, ""), (code, error));
        Assert.Matches("^test \"seven\" \\.\\.\\. ok \\([1-9][0-9]? inputs\\)\n1 test: 1 passed, 0 failed, 0 not run\n$", output); // of the 100 asked, once 1000 crashed
        var compilation = Builder.Compile(SourceText.FromString("few.kz", few), [], toolchain.Runtime, testBuild: true, tests: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var run = Processes.Capture(toolchain.Build(compilation.Program, "inputs-few"), [], root, TimeSpan.FromSeconds(60), new Dictionary<string, string?> { ["KURZ_TRACE"] = "0", ["KURZ_LOG"] = null, ["KURZ_THREADS"] = null, [TestRunner.Variable] = null, [TestRunner.InputsVariable] = null });
        Assert.Equal((1, "test \"seven\" ... FAILED (seed 0)\n    check-failed \"n == 7 (0 == 7)\" at few.kz:6\n1 test: 0 passed, 1 failed\n", ""), (run.Code, run.Output.ReplaceLineEndings("\n"), run.Error.ReplaceLineEndings("\n")));
    }

    [Fact]
    public void An_input_that_fails_by_what_one_before_it_left_says_so_and_gives_no_row()
    {
        var compilation = Builder.Compile(SourceText.FromString("left.kz", "static mut int seen = 0\n\ntest \"left\" (int n) {\n    raw {\n        seen = seen + 1\n        check seen < 20\n    }\n}\n"), ["raw"], toolchain.Runtime, testBuild: true, tests: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        using var output = new StringWriter();
        var code = TestRunner.Write(toolchain.Build(compilation.Program, "inputs-left"), compilation.Program.Tests, "left.kz", 1, 1, null, new Dictionary<string, string?> { ["KURZ_TRACE"] = "0" }, TestOptions.None, output);
        Assert.Equal(1, code);
        Assert.Matches("^test \"left\" \\.\\.\\. FAILED \\(seed 1\\)\n    check-failed \"seen < 20 \\([0-9]+ < 20\\)\" at left\\.kz:6\n    input: \\(0\\), the smallest found, at input 20 of 100\n"
            + "    note: run alone, this input passes: something outside the input decided it, such as a `static` or a file that an input before it left, or the time\n    help: `kurz test --seed 1 --filter \"left\" left\\.kz` repeats this run\n1 test: 0 passed, 1 failed, 0 not run\n$", output.ToString());
    }

    // ---- the options, and a program run by hand -----------------------------------------------------------

    private const string Two = "test \"adds\" (int a, int b) {\n    check a +% b == b +% a\n}\n\ntest \"small\" (int a) rows (1) {\n    check a < 1000\n}\n";

    [Fact]
    public void Inputs_N_is_the_count_and_the_event_of_a_test_has_it_and_the_input_that_failed()
    {
        Written("two.kz", Two);
        var events = Kurz("test", "--seed", "1", "--inputs", "7", "--format", "json", "two.kz").Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(4, events.Length);
        Assert.Matches("^\\{\"type\":\"test\",\"name\":\"adds\",\"result\":\"passed\",\"ms\":[0-9]+,\"seed\":\"1\",\"output\":\"\",\"inputs\":7\\}$", events[0]);
        Assert.Matches("^\\{\"type\":\"test\",\"name\":\"small \\(1\\)\",\"result\":\"passed\",\"ms\":[0-9]+,\"seed\":\"1\",\"output\":\"\"\\}$", events[1]);
        Assert.StartsWith("{\"type\":\"test\",\"name\":\"small\",\"result\":\"failed\",", events[2], StringComparison.Ordinal);
        Assert.Contains("help: `kurz test --seed 1 --filter \\\"small\\\" --inputs 7 two.kz` repeats this run", events[2], StringComparison.Ordinal);
        Assert.Matches(",\"inputs\":[1-7],\"input\":\"\\(1000\\)\"\\}$", events[2]);
        Assert.StartsWith("test \"adds\" ... ok (1 input)\n", Kurz("test", "--inputs", "1", "--filter", "adds", "two.kz").Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1000000001")]
    [InlineData("")]
    [InlineData("two.kz")]
    public void A_count_of_inputs_that_is_none_ends_the_command_before_its_build(string value)
    {
        Written("two.kz", "no program");
        Assert.Equal((1, "", $"error: inputs ({value})\n  help: give the count of the generated inputs of a test with parameters, 1 to 1000000000\n"), Kurz("test", "--inputs", value, "two.kz"));
        Assert.StartsWith("usage: ", Kurz("test", "--inputs", "1", "--inputs", "1", "two.kz").Error, StringComparison.Ordinal);
        Assert.StartsWith("usage: ", Kurz("run", "--inputs", "1", "two.kz").Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Each_seed_of_a_sweep_has_inputs_of_its_own_and_a_walk_of_the_orders_runs_them_once()
    {
        Written("two.kz", Two);
        Assert.Equal((0, "test \"adds\" ... ok (3 seeds of 20 inputs)\n3 tests: 1 passed, 0 failed, 2 not run\n", ""), Kurz("test", "--seeds", "3", "--inputs", "20", "--filter", "adds", "two.kz"));
        var failed = Kurz("test", "--seed", "5", "--seeds", "3", "--filter", "small", "two.kz").Output;
        Assert.Matches("^test \"small\" \\(1\\) \\.\\.\\. ok \\(3 seeds\\)\ntest \"small\" \\.\\.\\. FAILED \\(seed 5\\)\n    check-failed .*\n    input: \\(1000\\), .*\n    help: add `\\(1000\\)` to the rows of the test\n    help: `kurz test --seed 5 --filter \"small\" two\\.kz` repeats this run\n3 tests: 1 passed, 1 failed, 1 not run\n$", failed);
        Assert.Equal((0, "test \"adds\" ... ok (100 inputs)\n    note: `--explore` runs the generated inputs in the plain order alone\n3 tests: 1 passed, 0 failed, 2 not run\n", ""), Kurz("test", "--explore", "--filter", "adds", "two.kz"));
        Assert.Contains("\n    help: `kurz test --explore --seed 5 --filter \"small\" two.kz` repeats this run\n", Kurz("test", "--seed", "5", "--explore", "--filter", "small", "two.kz").Output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_mutant_is_caught_by_the_inputs_of_a_test_and_one_they_do_not_reach_survives()
    {
        Written("mutants.kz", "int Twice(int n) => n +% n\n\nint Unread(int n) => n +% n\n\ntest \"twice\" (int n) {\n    check Twice(n) == n *% 2\n}\n");
        var (code, output, _) = Kurz("test", "--mutate", "--seed", "1", "mutants.kz");
        Assert.Equal(1, code);
        Assert.Contains("mutant mutants.kz:1:23 caught by test \"twice\": ", output, StringComparison.Ordinal);
        Assert.Contains("mutant mutants.kz:3:24 survived", output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_program_run_by_hand_runs_the_inputs_of_each_test_up_to_the_first_that_fails_and_refuses_a_variable_it_cannot_read()
    {
        var compilation = Builder.Compile(SourceText.FromString("two.kz", Two), [], toolchain.Runtime, testBuild: true, tests: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, "inputs-by-hand");
        (int Code, string Output, string Error) Run(string? test, string? inputs)
        {
            var run = Processes.Capture(executable, [], root, TimeSpan.FromSeconds(60), new Dictionary<string, string?> { ["KURZ_TRACE"] = "0", ["KURZ_LOG"] = null, ["KURZ_THREADS"] = null, [TestRunner.Variable] = test, [TestRunner.InputsVariable] = inputs });
            return (run.Code, run.Output.ReplaceLineEndings("\n"), run.Error.ReplaceLineEndings("\n"));
        }

        Assert.Equal((1, "test \"adds\" ... ok\ntest \"small\" (1) ... ok\ntest \"small\" ... FAILED (seed 0)\n    check-failed \"a < 1000 (2147483647 < 1000)\" at two.kz:6\n3 tests: 2 passed, 1 failed\n", ""), Run(null, null));
        Assert.Equal((0, "test \"adds\" ... ok\n", ""), Run("0.0", null));
        foreach (var refused in new[] { "x", "", "100", "s100", "s0:a", "s:a", "g:" })
        {
            Assert.Equal((1, "", $"error: inputs-variable ({refused})\n"), Run("0.0", refused));
        }

        Assert.Matches("^error: test-inputs \\([0-9]+\\)\n$", Run("0.0", $"s5:{Path.Combine(root, "none", "file")}").Error);
        Assert.Equal((1, "", "error: test-variable (0)\n"), Run("0", null)); // the index alone of a test with parameters
    }

    // ---- rows alone ---------------------------------------------------------------------------------------

    /// <summary>Two tests with a parameter that has no generator, the second with it after one that has and inside a list, and a test with no parameter behind them.</summary>
    private const string Alone = """
        class Cart(int items) {
            pub int Items() => items
        }

        int Twice(int n) => n +% n

        test "total" (Cart cart, int most) rows (Cart(2), 1), (Cart(0), 0) {
            check cart.Items() <= Twice(most)
        }

        test "named" (int n, List<Cart> carts) tags lists rows (1, [Cart(1)]) {
            check carts.Count == n
        }

        test "plain" {
            check Twice(2) == 4
        }

        """;

    private const string AloneLines = """
        test "total" (Cart(2), 1) ... ok
        test "total" (Cart(0), 0) ... ok
        test "total" ... no inputs (`Cart` has no generator)
        test "named" (1, [Cart(1)]) ... ok
        test "named" ... no inputs (`Cart` has no generator)
        test "plain" ... ok
        6 tests: 4 passed, 0 failed, 2 not run

        """;

    [Fact]
    public void Rows_run_alone_where_a_type_has_no_generator_and_a_line_says_so_that_counts_as_not_run_and_leaves_the_exit_code()
    {
        // Y17 (§13; the line and the count, the reading of the build)
        Written("alone.kz", Alone);
        var lines = AloneLines.ReplaceLineEndings("\n");
        Assert.Equal((0, lines, ""), Kurz("test", "alone.kz"));
        Assert.Equal((0, lines, ""), Kurz("test", "--allow-skips", "alone.kz"));

        // a row that fails fails the run, and the line stands after it all the same
        Written("fails.kz", Alone.Replace("(Cart(0), 0)", "(Cart(1), 0)", StringComparison.Ordinal));
        Assert.Equal((1, lines.Replace("(Cart(0), 0) ... ok\n", "(Cart(1), 0) ... FAILED (seed 3)\n    check-failed \"cart.Items() <= Twice(most) (1 <= 0)\" at fails.kz:8\n", StringComparison.Ordinal)
            .Replace("4 passed, 0 failed", "3 passed, 1 failed", StringComparison.Ordinal), ""), Kurz("test", "--seed", "3", "fails.kz"));

        // a test that writes `skip` has its line there, and fails the run unless `--allow-skips` is given
        Written("off.kz", Alone.Replace("tags lists", "tags lists skip \"why\"", StringComparison.Ordinal));
        var off = lines.Replace("(1, [Cart(1)]) ... ok", "(1, [Cart(1)]) ... skipped (why)", StringComparison.Ordinal).Replace("\"named\" ... no inputs (`Cart` has no generator)", "\"named\" ... skipped (why)", StringComparison.Ordinal)
            .Replace("4 passed, 0 failed, 2 not run", "3 passed, 0 failed, 3 not run", StringComparison.Ordinal);
        Assert.Equal((1, off, ""), Kurz("test", "off.kz"));
        Assert.Equal((0, off, ""), Kurz("test", "--allow-skips", "off.kz"));
    }

    [Fact]
    public void The_event_of_rows_alone_is_skipped_with_the_words_of_the_line_and_no_inputs_and_the_summary_passed()
    {
        Written("alone.kz", Alone);
        var (code, output, error) = Kurz("test", "--seed", "3", "--format", "json", "alone.kz");
        Assert.Equal((0, ""), (code, error));
        var events = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(7, events.Length);
        Assert.Equal("{\"type\":\"test\",\"name\":\"total\",\"result\":\"skipped\",\"ms\":0,\"seed\":\"3\",\"output\":\"no inputs (`Cart` has no generator)\",\"inputs\":0}", events[2]);
        Assert.Contains("\"name\":\"named\",\"result\":\"skipped\",\"ms\":0,", events[4], StringComparison.Ordinal);
        Assert.Equal(4, events.Count(e => e.Contains("\"type\":\"test\"", StringComparison.Ordinal) && e.Contains("\"result\":\"passed\"", StringComparison.Ordinal) && e.EndsWith("\"output\":\"\"}", StringComparison.Ordinal)));
        Assert.Matches("^\\{\"type\":\"summary\",\"name\":\"alone\\.kz\",\"result\":\"passed\",.*\"output\":\"6 tests: 4 passed, 0 failed, 2 not run\"\\}$", events[6]);

        // the event of a test that writes `skip` has the same result, its reason and no count of inputs, and the summary of its run failed
        Written("off.kz", Alone.Replace("tags lists", "skip \"why\"", StringComparison.Ordinal));
        (code, output, _) = Kurz("test", "--seed", "3", "--format", "json", "--filter", "named", "off.kz");
        Assert.Equal(1, code);
        Assert.Contains("{\"type\":\"test\",\"name\":\"named\",\"result\":\"skipped\",\"ms\":0,\"seed\":\"3\",\"output\":\"why\"}\n", output, StringComparison.Ordinal);
        Assert.Contains("{\"type\":\"summary\",\"name\":\"off.kz\",\"result\":\"failed\",", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Each_option_picks_the_line_of_rows_alone_with_the_rows_and_starts_nothing_for_it()
    {
        Written("alone.kz", Alone);
        string Named(string counted) => $"test \"named\" (1, [Cart(1)]) ... ok{counted}\ntest \"named\" ... no inputs (`Cart` has no generator)\n6 tests: 1 passed, 0 failed, 5 not run\n";
        Assert.Equal((0, Named(""), ""), Kurz("test", "--filter", "named", "alone.kz"));
        Assert.Equal((0, Named(""), ""), Kurz("test", "--only", "lists", "alone.kz"));
        Assert.DoesNotContain("named", Kurz("test", "--exclude", "lists", "alone.kz").Output, StringComparison.Ordinal);
        Assert.Equal((0, Named(""), ""), Kurz("test", "--inputs", "5", "--filter", "named", "alone.kz"));

        // one line under every seed and every order, with no count, where the row has one
        Assert.Equal((0, Named(" (3 seeds)"), ""), Kurz("test", "--seeds", "3", "--filter", "named", "alone.kz"));
        Assert.Equal((0, Named(" (1 schedule)"), ""), Kurz("test", "--explore", "--filter", "named", "alone.kz"));
        Assert.Matches("\"name\":\"named\",\"result\":\"skipped\",\"ms\":0,\"seed\":\"3\",\"output\":\"no inputs \\(`Cart` has no generator\\)\",\"inputs\":0\\}\n", Kurz("test", "--seed", "3", "--seeds", "3", "--format", "json", "alone.kz").Output);

        // `--schedule` names a row, and never the inputs, as of a test that has them
        string Order(string name) => ActorOrder.Plain.Text((TestRunner.SeedOf(0, name) >> 32).ToString("x8", CultureInfo.InvariantCulture));
        Assert.Equal((0, "test \"named\" (1, [Cart(1)]) ... ok\n6 tests: 1 passed, 0 failed, 5 not run\n", ""), Kurz("test", "--schedule", Order("named (1, [Cart(1)])"), "alone.kz"));
        var (code, _, error) = Kurz("test", "--schedule", Order("named"), "alone.kz");
        Assert.Equal((1, $"error: schedule ({Order("named")})"), (code, error.Split('\n')[0]));
    }

    [Fact]
    public void Under_mutate_the_rows_alone_hold_a_mutant_and_a_survivor_has_no_note_of_the_line_which_catches_none()
    {
        const string test = "class Cart(int n) {\n    pub int Items() => n\n}\n\nint Twice(int n) => n +% n\n\ntest \"total\" (Cart cart) rows (Cart(2)) {\n    check Twice(cart.Items()) == 4\n}\n";
        Written("caught.kz", test);
        var (code, output, error) = Kurz("test", "--mutate", "--seed", "1", "caught.kz");
        Assert.Equal((0, ""), (code, Regex.Replace(error, "^1 mutant; the tests took [0-9]+ ms with no change\n", "")));
        Assert.Equal("mutant caught.kz:5:23 caught by test \"total\" (Cart(2)): `+%` changed to `-%`\n1 mutant: 1 caught, 0 survived, 0 refused, 0 failed to run, 0 not run (seed 1)\n", output);
        Written("left.kz", test.Replace("cart.Items()) == 4", "0) == 0", StringComparison.Ordinal));
        (code, output, error) = Kurz("test", "--mutate", "--seed", "1", "left.kz");
        Assert.Equal(1, code);
        Assert.StartsWith("mutant left.kz:5:23 survived", output, StringComparison.Ordinal);
        Assert.DoesNotContain("did not run", error, StringComparison.Ordinal);
    }

    [Fact]
    public void A_program_run_by_hand_runs_the_rows_alone_and_its_table_has_no_inputs()
    {
        var compilation = Builder.Compile(SourceText.FromString("alone.kz", Alone.ReplaceLineEndings("\n")), [], toolchain.Runtime, testBuild: true, tests: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        Assert.Equal(new TestEntry("\"total\"", 7, TestRunner.DefaultBound, "total", [], null) { Index = "0.2", Inputs = true, Ungenerated = "Cart" }, compilation.Program.Tests[2]);
        Assert.Equal(new TestEntry("\"named\"", 11, TestRunner.DefaultBound, "named", ["lists"], null) { Index = "1.1", Inputs = true, Ungenerated = "Cart" }, compilation.Program.Tests[4]);
        Assert.Equal([null, null, "Cart", null, "Cart", null], compilation.Program.Tests.Select(t => t.Ungenerated));
        Assert.DoesNotContain("kz.inputs", compilation.Program.Ir, StringComparison.Ordinal);
        var executable = toolchain.Build(compilation.Program, "rows-alone-by-hand");
        (int Code, string Output, string Error) Run(string? test)
        {
            var run = Processes.Capture(executable, [], root, TimeSpan.FromSeconds(60), new Dictionary<string, string?> { ["KURZ_TRACE"] = "0", ["KURZ_LOG"] = null, ["KURZ_THREADS"] = null, [TestRunner.Variable] = test });
            return (run.Code, run.Output.ReplaceLineEndings("\n"), run.Error.ReplaceLineEndings("\n"));
        }

        Assert.Equal((0, "test \"total\" (Cart(2), 1) ... ok\ntest \"total\" (Cart(0), 0) ... ok\ntest \"named\" (1, [Cart(1)]) ... ok\ntest \"plain\" ... ok\n4 tests: 4 passed, 0 failed\n", ""), Run(null));
        Assert.Equal((0, "test \"named\" (1, [Cart(1)]) ... ok\n", ""), Run("1.0"));
        Assert.Equal((1, "", "error: test-variable (1.1)\n"), Run("1.1"));
    }

    [Fact]
    public void A_run_of_many_inputs_holds_no_more_than_one_of_a_few()
    {
        // among 5000 inputs some dozens are empty, which hold the same themselves: what stands beside them rises a few times, as the search
        // takes its own blocks, and a block that each input left would raise it at every one of them
        const string program = "data Even(string Pad, int N) {\n    pub int Half = Halved(N)\n}\n\nint Halved(int n) {\n    check n % 2 == 0\n    return n / 2\n}\n\ntest \"held\" (Even e, Map<string, List<string>> m) {\n    print(Allocator.Held())\n    if e.Pad == \"\" && m.Count == 0 {\n        check Allocator.Held() < LIMIT\n    }\n}\n";
        var rises = new List<long>();
        string output;
        for (output = Under(0); rises.Count < 5 && Regex.Match(output, "\\(([0-9]+) < [0-9]+\\)\" at held\\.kz") is { Success: true } held; output = Under(rises[^1] + 1))
        {
            rises.Add(long.Parse(held.Groups[1].Value, CultureInfo.InvariantCulture));
        }

        Assert.NotEmpty(rises);
        Assert.True(output == "test \"held\" ... ok (5000 inputs)\n1 test: 1 passed, 0 failed, 0 not run\n", $"{string.Join(", ", rises)}\n{output}");

        string Under(long limit)
        {
            Written("held.kz", program.Replace("LIMIT", limit.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));
            return Kurz("test", "--allocator", "counted", "--seed", "1", "--inputs", "5000", "held.kz").Output;
        }
    }

    [Fact]
    public void The_file_of_a_search_holds_one_record_however_many_inputs_run()
    {
        var compilation = Builder.Compile(SourceText.FromString("file.kz", "test \"one\" (bool b) {\n    check b == b\n}\n\ntest \"even\" (int n, string s) {\n    check n % 2 == 0\n}\n"), [], toolchain.Runtime, testBuild: true, tests: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, "inputs-file");
        var path = Path.Combine(root, "inputs");
        byte[] File(string test, string inputs)
        {
            System.IO.File.WriteAllBytes(path, []);
            var run = Processes.Capture(executable, [], root, TimeSpan.FromSeconds(60), new Dictionary<string, string?> { ["KURZ_TRACE"] = "0", ["KURZ_LOG"] = null, ["KURZ_THREADS"] = null, [TestRunner.Variable] = test, [TestRunner.InputsVariable] = $"{inputs}:{path}" });
            Assert.Equal((0, ""), (run.Code, run.Error));
            return System.IO.File.ReadAllBytes(path);
        }

        var (few, many) = (File("0.0", "s3"), File("0.0", "s5000"));
        Assert.Equal(few.Length, many.Length);
        Assert.Equal((InputRecord.End, 3L), (InputRecord.Read(few)!.Kind, InputRecord.Read(few)!.Number));
        Assert.Equal((InputRecord.End, 5000L), (InputRecord.Read(many)!.Kind, InputRecord.Read(many)!.Number));

        // the last word of the search is the smallest input that fails, whatever stood in the file before it
        var failed = InputRecord.Read(File("1.0", "s100"))!;
        Assert.Equal((InputRecord.Failed, "1, \"\"", "check-failed \"n % 2 == 0 (1 == 0)\" at file.kz:6"), (failed.Kind, failed.Text, failed.Words));
    }

    [Fact]
    public void A_record_that_a_process_ended_in_its_write_is_none()
    {
        static byte[] Record(long first, long number, string draws, string text, string words, long last) =>
            [.. new[] { first, number, draws.Length / 8, text.Length, words.Length }.SelectMany(n => BitConverter.GetBytes(n)), .. Encoding.UTF8.GetBytes(text + draws + words), .. BitConverter.GetBytes(last)];

        var before = Record('i', 4, new string('a', 160), "a longer text", "", 'i');
        var after = Record('f' + 256, 5, "bbbbbbbb", "7", "words", 'f' + 256);
        var read = InputRecord.Read([.. after, .. before.AsSpan(after.Length)])!; // the end of a longer one behind it
        Assert.Equal((InputRecord.Failed, 5L, "bbbbbbbb", "7", "words"), (read.Kind, read.Number, Encoding.UTF8.GetString(read.Draws), read.Text, read.Words));
        foreach (var written in new[] { 40, 41, 50, after.Length - 1 })
        {
            Assert.Null(InputRecord.Read([.. after.AsSpan(0, written), .. before.AsSpan(written)]));
            Assert.Null(InputRecord.Read(after.AsSpan(0, written)));
        }

        Assert.Null(InputRecord.Read([]));
    }

    [Fact]
    public void Every_type_s_inputs_and_the_smaller_ones_are_the_same_under_the_fenced_allocator()
    {
        var tests = string.Concat(Shown.Select((p, i) => $"test \"t{i}\" ({p}) {{\n{Body(p)}}}\n\n"))
            + $"test \"small\" ({Shown[2]}) {{\n{Body(Shown[2])}    check e.Count + f.Count < 3\n}}\n\ntest \"deep\" ({Shown[3]}) {{\n{Body(Shown[3])}    check b.Kids.Count == 0 || c.Count == 0 || f.Count == 0\n}}\n";
        Written("fenced.kz", Last.Replace("TESTS", tests, StringComparison.Ordinal));
        var plain = Kurz("test", "--seed", "3", "fenced.kz");
        Assert.Equal((1, "", 2), (plain.Code, plain.Error, Regex.Count(plain.Output, "the smallest found, at input ")));
        Assert.EndsWith("6 tests: 4 passed, 2 failed, 0 not run\n", plain.Output, StringComparison.Ordinal);
        var fenced = Kurz("test", "--allocator", "fenced", "--seed", "3", "fenced.kz");
        Assert.Equal((plain.Code, plain.Output, plain.Error), (fenced.Code, fenced.Output.Replace(" --allocator fenced", "", StringComparison.Ordinal), fenced.Error));
    }

    [Fact]
    public void A_program_whose_tests_have_no_parameters_holds_nothing_of_the_inputs()
    {
        string Ir(string source) => Builder.Compile(SourceText.FromString("a.kz", source), [], toolchain.Runtime, testBuild: true, tests: true).Program!.Ir;
        var plain = Ir("test \"a\" {\n    check 1 + 1 == 2\n}\n");
        Assert.DoesNotContain("kz.inputs", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("Input", string.Join('\n', plain.Split('\n').Where(l => l.StartsWith("define ", StringComparison.Ordinal))), StringComparison.Ordinal);
        Assert.Contains("kz.inputs", Ir("test \"a\" (int n) {\n    check n == n\n}\n"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_snapshot_in_a_test_with_parameters_is_snapshot_outside()
    {
        Assert.StartsWith("2 snapshot-outside: `check snapshot(...)` stands in no test with parameters", Assert.Single(Errors("test \"a\" (int n) {\n    check snapshot(n)\n}\n")), StringComparison.Ordinal);
    }
}
