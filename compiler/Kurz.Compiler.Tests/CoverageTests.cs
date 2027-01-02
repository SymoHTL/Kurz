using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// Y26: <c>kurz test --coverage</c>, the lines and the functions its report counts, by the command, with the tools and the profile runtime of LLVM that the
/// machine has beside its clang, which the images of the jobs have.
/// </summary>
public sealed partial class CoverageTests(Toolchain toolchain) : IClassFixture<Toolchain>, IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("kurz-coverage-").FullName;

    public void Dispose() => Directory.Delete(root, recursive: true);

    /// <summary>The code and the two streams of <c>kurz test</c> on the files of the class's folder, with <paramref name="options"/> before <paramref name="path"/>.</summary>
    private (int Code, string Output, string Error) Kurz(string path, params string[] options)
    {
        var (code, output, error) = Processes.Capture(CommandTests.Host, [CommandTests.Dll, "test", .. options.Contains("--seed") ? Array.Empty<string>() : ["--seed", "5"], .. options, path], root, TimeSpan.FromMinutes(5),
            new Dictionary<string, string?> { ["CI"] = null, ["KURZ_LOG"] = null, ["LLVM_PROFILE_FILE"] = Path.Combine(root, "of-the-caller.profraw") });
        return (code, output.ReplaceLineEndings("\n"), error.ReplaceLineEndings("\n"));
    }

    private void Write(string name, string text)
    {
        var path = Path.Combine(root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text.ReplaceLineEndings("\n") + "\n");
    }

    /// <summary>What the command wrote after the counts of the tests.</summary>
    private static string Report(string output) => output[(output.IndexOf("\n\n", StringComparison.Ordinal) + 2)..];

    /// <summary>A line of each kind that a report tells apart, by its number: 2 is a method no test calls, 7 a loop, 14 a branch no test takes, 24 a function no test calls, 32 the code after a crash and 36 the top-level code.</summary>
    internal const string Shop = """
        data User(string Name) {
            pub string Short() => "{Name}!"
        }

        int Total(List<int> xs) {
            mut total = 0
            for x in xs {
                total = total + x

                // a comment, and the blank line before it, are no code
            }

            if total > 100 {
                print("much")
                return 100
            } else if total < 0 {
                return 0
            }

            return total
        }

        // no test calls it
        int Never(int x) {
            return x + 1
        }

        T First<T>(List<T> xs, T other) => xs.Count == 0 ? other : xs[0]

        int Crash(int n) {
            a = 10 / n
            print("not reached")
            return a
        }

        print("the top-level code")

        test "adds" {
            check Total([1, 2]) == 3
            check First([1], 2) == 1
        }

        test "crashes" {
            check First([], "b") == "b"
            check Crash(0) == 1
        }
        """;

    [Fact]
    public void The_report_shows_what_ran_of_each_function_and_keeps_the_counts_of_a_test_that_crashed()
    {
        Write("shop.kz", Shop);
        var (code, output, error) = Kurz("shop.kz", "--coverage");
        Assert.Equal((1, string.Empty), (code, error));
        Assert.StartsWith("test \"adds\" ... ok\ntest \"crashes\" ... FAILED (seed 5)\n", output, StringComparison.Ordinal);
        Assert.Equal("""
            coverage     lines        functions
            shop.kz      13/24  54%   3/6
              not run: 2, 14-15, 17-18, 24-26, 32-33, 36; never called: `User.Short` (line 2), `Never` (line 24), `main` (line 36)
            total        13/24  54%   3/6

            """.ReplaceLineEndings("\n"), Report(output));
        Assert.Equal(["shop.kz"], Directory.GetFileSystemEntries(root).Select(Path.GetFileName)); // nothing left, and nothing where the caller's variable names
    }

    [Fact]
    public void The_program_of_the_rule_writes_what_the_rule_says()
    {
        var chapter = File.ReadAllText(Path.Combine(CorpusTests.Root, "reference", "20-tests.md")).ReplaceLineEndings("\n");
        var rule = chapter[(chapter.IndexOf("\n### Y26 ", StringComparison.Ordinal) + 1)..];
        rule = rule[..rule.IndexOf("\n`kurz test --fuzz", StringComparison.Ordinal)]; // the rule goes on with the search, whose program is another one
        var texts = Regex.Matches(rule, "\n```text\n(.*?\n)```\n", RegexOptions.Singleline).Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(2, texts.Count); // the program and what its run writes
        Assert.Contains("\n`kurz test --coverage --seed 1234 users.kz` writes\n", rule, StringComparison.Ordinal);
        Write("users.kz", texts[0].TrimEnd());
        Assert.Equal((1, texts[1], string.Empty), Kurz("users.kz", "--coverage", "--seed", "1234"));
        Assert.Contains($"`{Kurz("users.kz", "--coverage", "--format", "json", "--seed", "1234").Output.Split('\n')[2]}`", rule, StringComparison.Ordinal);
    }

    [Fact]
    public void Each_file_and_the_total_is_an_event_before_the_summary_and_no_count_changes_the_exit_code()
    {
        Write("shop.kz", Shop);
        var (code, output, error) = Kurz("shop.kz", "--coverage", "--format", "json", "--filter", "adds");
        Assert.Equal((0, string.Empty), (code, error));
        var events = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(["test", "coverage", "coverage", "summary"], events.Select(e => JsonDocument.Parse(e).RootElement.GetProperty("type").GetString()));
        Assert.Equal(
            """{"type":"coverage","name":"shop.kz","lines":{"count":24,"covered":10},"functions":{"count":6,"covered":2},"notRun":[[2,2],[14,15],[17,18],[24,26],[30,36]],"neverCalled":[{"name":"User.Short","line":2},{"name":"Never","line":24},{"name":"Crash","line":30},{"name":"main","line":36}]}""",
            events[1]);
        Assert.Equal("""{"type":"coverage","name":"total","lines":{"count":24,"covered":10},"functions":{"count":6,"covered":2}}""", events[2]);
    }
    /// <summary>A test that its bound ends in a loop, one that ends its process and one that crashes.</summary>
    internal const string Late = """
        int Spin(int n) {
            mut i = n
            while i != 5 {
                i = i * 3 % 1000
            }

            return i
        }

        int Out() {
            Environment.Exit(3)
            return 1
        }

        int Crash(int n) {
            a = 10 / n
            return a
        }

        test "spins" within 1s {
            check Spin(1) == 1
        }

        test "leaves" {
            check Out() == 1
        }

        test "crashes" {
            check Crash(0) == 1
        }
        """;


    [Fact]
    public void A_function_of_a_folder_inside_the_project_is_named_as_its_file_declares_it()
    {
        Write("p/project.kz", string.Empty);
        Write("p/main.kz", "use text\n\ntest \"up\" {\n    check text.Up(1) == 2\n}");
        Write("p/text/up.kz", "pub int Up(int n) => n + 1\n\npub data Word(string Text) {\n    pub string Loud() => \"{Text}!\"\n}"); // F10
        var (code, output, error) = Kurz("p", "--coverage", "--format", "json");
        Assert.Equal((0, string.Empty), (code, error));
        Assert.Contains("""{"type":"coverage","name":"p/text/up.kz","lines":{"count":2,"covered":1},"functions":{"count":2,"covered":1},"notRun":[[4,4]],"neverCalled":[{"name":"Word.Loud","line":4}]}""", output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_function_declared_in_a_block_counts_apart_from_the_function_around_it_and_one_of_a_test_not_at_all()
    {
        Write("total.kz", """
            int Total(List<int> of) {
                int Twice(int n) => n * 2
                int Never(int n) {
                    return n
                }
                int Short(int n) => n
                mut sum = 0
                for n in of {
                    sum = sum + Twice(n)
                }
                return sum
            }

            test "a" {
                int Half(int n) => n / 2
                check Total([1, 2]) == 6
                check Half(4) == 2
            }
            """);
        var (code, output, error) = Kurz("total.kz", "--coverage"); // F20
        Assert.Equal((0, string.Empty), (code, error));
        Assert.Equal("""
            coverage     lines       functions
            total.kz     8/12  66%   2/4
              not run: 3-6; never called: `Total.Never` (line 3), `Total.Short` (line 6)
            total        8/12  66%   2/4

            """.ReplaceLineEndings("\n"), Report(output));
    }

    [Fact]
    public void The_lines_of_the_library_that_a_program_is_compiled_with_are_none_of_its_lines()
    {
        Write("form.kz", """
            data Line([DataId(Number: 1)] int Count)

            int Size(Line line) {
                if line.Count < 0 {
                    return 0
                }
                return Binary.Write(line).Count
            }

            test "a" {
                check Size(Line(2)) == 6
            }
            """);
        var (code, output, error) = Kurz("form.kz", "--coverage"); // H15
        Assert.Equal((0, string.Empty), (code, error));
        Assert.Equal("""
            coverage     lines      functions
            form.kz      4/6  66%   1/1
              not run: 5-6
            total        4/6  66%   1/1

            """.ReplaceLineEndings("\n"), Report(output));
    }

    [Theory]
    [InlineData]
    [InlineData("--release")]
    public void A_test_that_its_bound_ends_one_that_ends_its_process_and_one_that_crashes_keep_their_counts(params string[] build)
    {
        // the loop's counts reach memory at each round, so that its body shows as run though nothing after it did, and LLVM cannot tell that it never ends
        Write("late.kz", Late);
        var (code, output, error) = Kurz("late.kz", ["--coverage", .. build]);
        Assert.Equal((1, string.Empty), (code, error));
        Assert.Equal("""
            coverage     lines        functions
            late.kz      12/15  80%   3/3
              not run: 7, 12, 17
            total        12/15  80%   3/3

            """.ReplaceLineEndings("\n"), Report(output));
    }
    /// <summary>Each of three texts is reached by one run alone: <c>Clock</c> without the mock, <c>Morning</c> with it, and <c>-</c> by the second row.</summary>
    internal const string Mocked = """
        class Clock() {
            pub int Hour() => 23
        }

        class Morning() {
            pub int Hour() => 8
        }

        bool Open() => Clock().Hour() < 20

        string Sign(int n) {
            if n == -7777 {
                return "-"
            }

            return "+"
        }

        T Same<T>(T a) => a

        test "closed" {
            check Open() == false
            check Same(1) == 1
        }

        test "open" {
            mock Clock with Morning
            check Open()
            check Same("a") == "a"
        }

        test "sign" (int n) rows (1), (-7777) {
            check Sign(n) != ""
        }
        """;


    [Fact]
    public void The_program_of_a_mock_the_rows_and_the_uses_of_a_generic_function_add_up_to_one_count()
    {
        Write("mocked.kz", Mocked);
        var (code, output, error) = Kurz("mocked.kz", "--coverage", "--lcov", "mocked.lcov");
        Assert.Equal((0, string.Empty), (code, error));
        Assert.Equal("""
            coverage      lines        functions
            mocked.kz     10/10 100%   5/5
            total         10/10 100%   5/5

            """.ReplaceLineEndings("\n"), Report(output));
        var written = File.ReadAllLines(Path.Combine(root, "mocked.lcov"));
        Assert.Equal($"SF:{Path.Combine(root, "mocked.kz")}", written[0]);
        Assert.Contains("FNDA:2,Same", written);
    }

    /// <summary>Every construct whose code the emitter writes at a place of its own; the test runs each, so that a text it does not count shows as not run.</summary>
    internal const string Everything = """
        data Point(int X, int Y) {
            pub int Sum() => X + Y

            pub string Kind() {
                return match X {
                    0 => "zero"
                    else => "other"
                }
            }
        }

        interface Shape {
            int Area()
        }

        class Square(int side) : Shape {
            mut int seen = 0
            (int) => int twice = x => x * 2

            pub int Area() {
                seen = seen + 1
                return side * side
            }

            pub int Twice(int x) => twice(x)
        }

        enum Color { Red, Green }

        actor Counter {
            mut int n = 0

            pub void Add(int more) {
                n = n + more
            }

            pub int Get() => n
        }

        int Pick(bool b) => b ? 1 : 2

        int Loops(int n) {
            mut total = 0
            for i in 0..n {
                if i == 1 {
                    continue
                }

                total = total + i
            }

            while total > 3 {
                total = total - 1
                if total == 4 {
                    break
                }
            }

            return total
        }

        int Parsed(string s) {
            m = int.Parse(s) else {
                ParseError => return -1
            }

            return m
        }

        int Falls(int n) {
            r = attempt {
                10 / n
            } else {
                Crashed c => 7
            }

            return r
        }

        int Tried(int n) {
            return retry 2 {
                10 / n
            } else {
                -1
            }
        }

        data Size(int Wide, int High) {
            pub mut void Grow() {
                Wide = Wide + 1
            }
        }

        T Copied<T>(T value) => T.Make(f =>
            f.Get(value))

        int Numbers<T>(T value) {
            const assert(T.Fields.Count(f =>
                f.Is<int>()) > 0, "{T} has no number")
            return T.Fields.Count(f =>
                f.Is<int>())
        }

        data Row<K>(K Key)

        data Rows(Row<int> ByNumber, Row<string> ByName)

        int Keyed<T>(T value) {
            return Row.Uses.Count(r =>
                r.K.Kind == TypeKind.Int)
        }

        U Read<U>(() => U run) => run()

        string Listed<T>(T value, bool all) {
            mut text = ""
            for f in T.Fields {
                one = Read(() =>
                    f.Get(value))
                other = all ?
                    f.Get(value) :
                    f.Get(value)
                text = "{text}{one}{other}"
            }

            return text
        }

        int Both(int n) {
            parallel {
                a = Pick(true)
                b = Pick(false)
            }

            return a + b + n
        }

        int Colored(Color c) => match c {
            Color.Red => 1
            Color.Green => 4
        }

        cache kept<int, int> for 5min

        int Kept(int n) => cached kept[n] {
            m = n + 1
            m * 2
        }

        data Base(int N)

        Base Loaded() {
            return Base(9)
        }

        per run Base base = Loaded()

        test "all" {
            check base.N == 9
            p = Point(1, 2)
            check p.Sum() == 3
            check p.Kind() == "other"
            check Point(0, 0).Kind() == "zero"
            s = Square(3)
            check s.Area() == 9
            check s.Twice(2) == 4
            c = spawn Counter()
            c.Add(2)
            check c.Get() == 2
            check Pick(true) + Pick(false) == 3
            check Loops(4) == 4
            check Parsed("x") == -1
            check Parsed("5") == 5
            check Falls(0) == 7
            check Falls(5) == 2
            check Tried(5) == 2
            check Tried(0) == -1
            mut size = Size(1, 2)
            size.Grow()
            check Copied(size) == Size(2, 2)
            check Numbers(size) == 2
            check Keyed(1) == 1
            check Listed(size, true) == "2222"
            check Listed(size, false) == "2222"
            check Both(1) == 4
            check Colored(Color.Red) == 1
            check Colored(Color.Green) == 4
            check Kept(1) == 4
        }
        """;

    [Theory]
    [InlineData]
    [InlineData("--release")]
    public void A_program_whose_every_text_ran_shows_a_hundred_percent(params string[] build)
    {
        Write(Path.Combine("all", "project.kz"), string.Empty);
        Write(Path.Combine("all", "all.kz"), Everything);
        Write(Path.Combine("all", "more.kz"), "int More(int n) => n + 1\n\ntest \"more\" {\n    check More(1) == 2\n}");
        var (code, output, error) = Kurz("all", ["--coverage", "--html", "pages", .. build]);
        Assert.Equal((0, string.Empty), (code, error));
        Assert.Matches(@"\Acoverage +lines +functions\nall[/\\]all\.kz +([0-9]+)/\1 100% +22/22\nall[/\\]more\.kz +1/1 100% +1/1\ntotal +([0-9]+)/\2 100% +23/23\n\z", Report(output));
        var index = File.ReadAllText(Path.Combine(root, "pages", "index.html"));
        Assert.Contains("all.kz", index, StringComparison.Ordinal);
        Assert.Contains("Line Coverage", index, StringComparison.Ordinal);
        Assert.DoesNotContain("Region Coverage", index, StringComparison.Ordinal); // lines and functions, as the table says, and no branches
        Assert.DoesNotContain("Branch Coverage", index, StringComparison.Ordinal);
    }

    [Fact]
    public void A_test_that_calls_nothing_of_the_program_leaves_its_counts_all_the_same()
    {
        // LLVM gives a program without a counter no word that its continuous mode moves the counters by, and its runtime then writes no file
        Write("apart.kz", "int F(int x) {\n    return x\n}\n\ntest \"calls nothing\" {\n    check 1 == 1\n}");
        var (code, output, error) = Kurz("apart.kz", "--coverage");
        Assert.Equal((0, string.Empty), (code, error));
        Assert.Equal("test \"calls nothing\" ... ok\n1 test: 1 passed, 0 failed, 0 not run\n\ncoverage     lines      functions\napart.kz     0/3   0%   0/1\n  not run: 1-3; never called: `F` (line 1)\ntotal        0/3   0%   0/1\n", output);
    }

    [Fact]
    public void What_no_test_runs_counts_as_not_run_a_function_that_a_sample_of_documentation_alone_calls_among_it()
    {
        // the test is skipped, so that no process of the program ran, and the sample of `Half` runs as a program of its own
        Write("sample.kz", """
            /// The half of a number.
            /// ```
            /// check Half(4) == 2
            /// ```
            int Half(int n) => n / 2

            test "skipped" skip "no server" {
                check Half(4) == 2
            }
            """);
        var (code, output, error) = Kurz("sample.kz", "--coverage", "--allow-skips");
        Assert.Equal((0, string.Empty), (code, error));
        Assert.Contains("1 passed, 0 failed, 1 not run\n", output, StringComparison.Ordinal);
        Assert.Equal("""
            coverage      lines      functions
            sample.kz     0/1   0%   0/1
              not run: 5; never called: `Half` (line 5)
            total         0/1   0%   0/1

            """.ReplaceLineEndings("\n"), Report(output));
    }

    /// <summary>The program of a test build that counts, built, with its counts and the tools of this machine.</summary>
    private (Coverage Counted, string Executable, CoverageTools Tools) Built(string text, string name, params string[] grants) => Built(text, name, IrParts.Size, grants);

    private (Coverage Counted, string Executable, CoverageTools Tools) Built(string text, string name, int part, params string[] grants)
    {
        Write("program.kz", text); // the pages of `--html` show the file's own lines
        var source = SourceText.FromString("program.kz", text).From(Path.Combine(root, "program.kz"));
        var program = Builder.Compile(source, grants, toolchain.Runtime, testBuild: true, tests: true, coverage: true).Program!;
        using var error = new StringWriter();
        var tools = CoverageTools.Find(toolchain.Clang, Environment.GetEnvironmentVariable("PATH"), OperatingSystem.IsWindows(), CoverageTools.Ask, error);
        Assert.True(tools is not null, error.ToString());
        Assert.Equal(part < IrParts.Size, IrParts.Of(program.Ir, part).Count > 1); // the build with a small part is one in parts
        return (program.Coverage!, toolchain.Build(program, name, part), tools);
    }

    /// <summary>What <see cref="CoverageRun.Around"/> gives the process of the first test of a program.</summary>
    private static Dictionary<string, string?> First { get; } = new() { [TestRunner.Variable] = "0", [TestRunner.SeedVariable] = "5" };

    private int Ran(string executable, IReadOnlyDictionary<string, string?> environment) => Processes.Capture(executable, [], root, TimeSpan.FromMinutes(1), environment).Code;

    [Fact]
    public void A_program_compiled_in_parts_counts_what_it_counts_compiled_whole()
    {
        // section 2 (assumed, question 6): each object has counters and names of its own functions, and the map of the functions stands in one; the
        // function that no test calls and the side that did not run, the control, show that the report is no empty one. The copies of a generic function
        // count under one name, and each part that holds one has the name (issue K1358)
        const string text = """
            int Used(int x) {
                if x > 100 {
                    return 1
                }

                return x * 2
            }

            int Never(int x) => x + 1

            data Item(string Name, int Price)

            T Same<T>(T x) => x

            test "a" {
                items = [Item("a", 1), Item("b", 2)]
                check Used(items[1].Price) == 4
                check Same(1) == 1
            }

            test "b" {
                mut names = Map<string, List<string>>()
                names["a"] = ["b", "c"]
                check string.Join(", ", names["a"] ?? []) == "b, c"
                check Same("a") == "a"
            }
            """;
        const int small = 100_000; // the two copies of `Same` stand in two parts of this size
        var ir = Builder.Compile(SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild: true, tests: true, coverage: true).Program!.Ir;
        Assert.Equal(2, IrParts.Of(ir, small).Count(p => p().Contains(" = private constant [4 x i8] c\"Same\"", StringComparison.Ordinal)));
        var reports = new List<CoverageRun.Result>();
        foreach (var part in new[] { IrParts.Size, 300_000, small })
        {
            var (counted, executable, tools) = Built(text, $"coverage-parts-{part}", part);
            var run = new CoverageRun(counted, tools, new CoverageOptions(null, null), executable, Path.Combine(root, $"parts-{part}"));
            Assert.Equal(0, run.Around(0, "the test \"a\"", First, e => Ran(executable, e)));
            Assert.Equal(0, run.Around(1, "the test \"b\"", new Dictionary<string, string?>(First) { [TestRunner.Variable] = "1" }, e => Ran(executable, e)));
            reports.Add(run.Report());
        }

        Assert.Equal((false, ""), (reports[0].Failed, reports[0].Error));
        Assert.Contains("Never", reports[0].Text, StringComparison.Ordinal);
        Assert.All(reports[1..], r => Assert.Equal((reports[0].Text, reports[0].Events, reports[0].Error), (r.Text, r.Events, r.Error)));
    }

    [Fact]
    public void The_template_of_a_keyword_counts_at_its_lines_and_a_naked_function_not_at_all()
    {
        // both need a grant, which the build is given here
        var (counted, executable, tools) = Built("""
            keyword again <int times> <block body> {
                for i in 0..<times {
                    body
                }
            }

            keyword never <block body> {
                if false {
                    body
                }
            }

            int Twice(int n) {
                mut total = n
                again 2 {
                    total = total + n
                }

                never {
                    total = 0
                }

                return total
            }

            naked long One() {
                asm("ret")
            }

            test "t" {
                check Twice(1) == 3
            }
            """, "coverage-granted", "keywords", "raw");
        var run = new CoverageRun(counted, tools, new CoverageOptions(null, null), executable, root);
        Assert.Equal(0, run.Around(0, "the test \"t\"", First, e => Ran(executable, e)));
        var report = run.Report();
        Assert.Equal(string.Empty, report.Error);
        Assert.Equal("\ncoverage       lines        functions\nprogram.kz     16/20  80%   3/3\n  not run: 9-10, 20-21\ntotal          16/20  80%   3/3\n", report.Text); // the two templates are functions
    }

    [Fact]
    public void The_template_of_a_keyword_whose_use_is_the_whole_arm_of_a_postfix_else_counts()
    {
        var (counted, executable, tools) = Built("""
            keyword noted <int n> {
                print(n)
            }

            data Missing

            void | Missing Find(int n) {
                if n < 2 {
                    return Missing
                }
            }

            void Held(int n) {
                Find(n) else {
                    Missing => noted n
                }
            }

            test "t" {
                Held(1)
            }
            """, "coverage-arm", "keywords");
        var run = new CoverageRun(counted, tools, new CoverageOptions(null, null), executable, root);
        Assert.Equal(0, run.Around(0, "the test \"t\"", First, e => Ran(executable, e)));
        Assert.Equal(("\ncoverage       lines        functions\nprogram.kz     13/13 100%   3/3\ntotal          13/13 100%   3/3\n", string.Empty), (run.Report().Text, run.Report().Error));
    }

    /// <summary>Uses of keywords in the holes of a string, beside holes with none.</summary>
    internal const string Holes = """
        keyword twice <int n> {
            n * 2
        }

        int Of(bool big, int n) {
            rest = n - 1

            text = "{(big ? twice n : rest)} of {rest}, {(big ? n : twice rest)}{(big ? rest : 0)}"
            return text.Bytes.Count
        }

        test "holes" {
            check Of(true, 3) == 10
        }

        """;

    /// <summary>The texts of <see cref="Holes"/> that did not run, as its page marks them.</summary>
    internal const string HolesNotRun = "rest, twice rest, 0";

    /// <summary>The texts that the pages under a folder mark as not run.</summary>
    internal static string NotRun(string pages) =>
        string.Join(", ", Directory.GetFiles(pages, "*.kz.html", SearchOption.AllDirectories).SelectMany(p => Regex.Matches(File.ReadAllText(p), "<span class='region red'>([^<]*)</span>")).Select(m => m.Groups[1].Value));

    [Fact]
    public void A_use_of_a_keyword_in_a_hole_of_a_string_counts_where_the_file_has_it()
    {
        var (counted, executable, tools) = Built(Holes, "coverage-holes", "keywords");
        var pages = Path.Combine(root, "holes");
        var run = new CoverageRun(counted, tools, new CoverageOptions(null, pages), executable, root);
        Assert.Equal(0, run.Around(0, "the test \"holes\"", First, e => Ran(executable, e)));
        Assert.Equal(string.Empty, run.Report().Error);
        Assert.Equal(HolesNotRun, NotRun(pages));
    }

    [Fact]
    public void A_function_in_the_template_of_a_keyword_counts_once_under_the_keyword_s_word_whichever_use_runs_it()
    {
        var (counted, executable, tools) = Built("""
            keyword gives <int n> {
                int Of(int m) => m * 2
                int Idle(int m) {
                    return m
                }
                print(Of(n))
            }

            keyword twice <int n> {
                gives n
                gives n + 1
            }

            int One(int k) {
                gives k
                return 1
            }

            int Two(int k) {
                twice k
                return 2
            }

            test "t" {
                check Two(1) == 2
                gives 4
            }
            """, "coverage-template-function", "keywords");
        var run = new CoverageRun(counted, tools, new CoverageOptions(null, null), executable, root);
        Assert.Equal(0, run.Around(0, "the test \"t\"", First, e => Ran(executable, e)));
        Assert.Equal( // F20, J7
            ("\ncoverage       lines        functions\nprogram.kz     12/19  63%   4/6\n  not run: 3-5, 14-17; never called: `gives.Idle` (line 3), `One` (line 14)\ntotal          12/19  63%   4/6\n", string.Empty),
            (run.Report().Text, run.Report().Error));
    }

    [Fact]
    public void A_process_whose_counts_are_missing_is_named_where_others_counted_into_the_file_of_its_place()
    {
        var (counted, executable, tools) = Built("int F(int x) => x\n\ntest \"a\" {\n    check F(1) == 1\n}\n", "coverage-lost");
        var run = new CoverageRun(counted, tools, new CoverageOptions(null, null), executable, root);
        Assert.Equal(0, run.Around(0, "the test \"a\"", First, e => Ran(executable, e)));
        run.Around(0, "the test \"b\"", First, _ => 0); // it ended before it counted
        Assert.Equal(0, run.Around(0, "the test \"c\"", First, e => Ran(executable, e)));
        var report = run.Report();
        Assert.True(report.Failed);
        Assert.StartsWith("error: coverage (no counts from the test \"b\")\n  note: its process ended before it could count, ", report.Error, StringComparison.Ordinal);
        Assert.EndsWith($"\n  help: see that {Path.Combine(root, "coverage")} has room, and run it again\n", report.Error, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(report.Error, "error: "));
        Assert.Contains("\ntotal          1/1 100%   1/1\n", report.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_tool_that_fails_or_writes_an_error_ends_the_report_with_what_it_wrote()
    {
        var (counted, executable, tools) = Built("int F(int x) => x\n\ntest \"a\" {\n    check F(1) == 1\n}\n", "coverage-of");
        var (_, other, _) = Built("int F(int x) => x > 1 ? x : 1\n\ntest \"a\" {\n    check F(1) == 1\n}\n", "coverage-other");

        // counts of a program whose `F` is another one, which `llvm-cov` leaves out with a warning and the code 0
        var mixed = new CoverageRun(counted, tools, new CoverageOptions(null, null), other, root);
        mixed.Around(0, "the test \"a\"", First, e => Ran(executable, e));
        var said = mixed.Report();
        Assert.StartsWith($"error: coverage ({Path.GetFileNameWithoutExtension(tools.Cov)} failed)\n  note: {tools.Cov} exited with 0 and wrote:\n    ", said.Error, StringComparison.Ordinal);
        Assert.Contains($"\n  help: see that {Path.Combine(root, "coverage")} has room, and install LLVM ", said.Error, StringComparison.Ordinal);
        Assert.Equal((true, string.Empty, string.Empty), (said.Failed, said.Text, said.Events));

        // clang in the place of the tool, which knows none of its words
        var failing = new CoverageRun(counted, tools with { Profdata = toolchain.Clang.Path }, new CoverageOptions(null, null), executable, Path.Combine(root, "failing"));
        failing.Around(0, "the test \"a\"", First, e => Ran(executable, e));
        Assert.StartsWith($"error: coverage ({Path.GetFileNameWithoutExtension(toolchain.Clang.Path)} failed)\n  note: {toolchain.Clang.Path} exited with 1 and wrote:\n    ", failing.Report().Error, StringComparison.Ordinal);
    }

    [Fact]
    public void A_release_build_counts_by_atomic_adds_and_a_test_build_by_plain_ones()
    {
        // the counts of a loop that LLVM kept in a register would be lost where the bound of its test ends it; what LLVM does with a plain add differs
        // from release to release, so that the add itself is read, in the IR clang makes of the program's
        var program = Builder.Compile(SourceText.FromString("program.kz", "int F(int x) => x\n\ntest \"a\" {\n    check F(1) == 1\n}\n"), [], toolchain.Runtime, testBuild: true, tests: true, coverage: true).Program!;
        Assert.Contains("atomicrmw add ptr", Adds(true), StringComparison.Ordinal);
        Assert.DoesNotContain("atomicrmw add ptr", Adds(false), StringComparison.Ordinal);

        // the lines that change a counter, whose addresses come from the globals `__profc_`
        string Adds(bool release)
        {
            List<string> arguments = [];
            toolchain.Clang.Watched(a => arguments = [.. a]).Compile(program.Ir, Path.Combine(root, "program.o"), release, lines: false, cpuFlag: null, counts: program.Counts);
            var (code, ir, error) = Processes.Capture(toolchain.Clang.Path, [.. arguments.Select(a => a == "-c" ? "-S" : a.EndsWith("program.o", StringComparison.Ordinal) ? "-" : a), "-emit-llvm"], root, TimeSpan.FromMinutes(1), input: program.Ir);
            Assert.True(code == 0, error);
            var lines = ir.Split('\n');
            Assert.Contains(lines, l => l.Contains("@__profc_", StringComparison.Ordinal));
            return string.Join('\n', lines.Index().Where(l => l.Item.Contains("atomicrmw", StringComparison.Ordinal) && lines[Math.Max(0, l.Index - 5)..l.Index].Any(b => b.Contains("__profc_", StringComparison.Ordinal))).Select(l => l.Item));
        }
    }

    [Fact]
    public void A_file_that_cannot_be_written_fails_the_run_and_leaves_its_report()
    {
        Write("shop.kz", Shop);
        var (code, output, error) = Kurz("shop.kz", "--coverage", "--filter", "adds", "--lcov", Path.Combine("absent", "shop.lcov"));
        Assert.Equal(1, code);
        Assert.StartsWith($"error: coverage ({Path.Combine("absent", "shop.lcov")} cannot be written)\n  note: ", error, StringComparison.Ordinal);
        Assert.Contains("\ntotal        10/24  41%   2/6\n", output, StringComparison.Ordinal);

        // a folder whose first page cannot be written, where `llvm-cov` would fail and take the table with it
        Directory.CreateDirectory(Path.Combine(root, "pages", "index.html"));
        (code, output, error) = Kurz("shop.kz", "--coverage", "--filter", "adds", "--html", "pages");
        Assert.Equal(1, code);
        Assert.StartsWith("error: coverage (pages cannot be written)\n  note: ", error, StringComparison.Ordinal);
        Assert.Contains("\ntotal        10/24  41%   2/6\n", output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--mutate")]
    [InlineData("--seeds", "3")]
    [InlineData("--explore")]
    [InlineData("--schedule", "7f3a9c21-4.1-9.2")]
    [InlineData("--watch")]
    [InlineData("--changed")]
    public void Coverage_goes_with_no_option_that_runs_the_tests_more_than_once_or_on_other_programs(params string[] mode)
    {
        Write("shop.kz", Shop);
        Assert.Equal((1, string.Empty, $"error: coverage (not with {mode[0]})\n  note: --coverage reports one run of the program as it is\n  help: run the two one after the other\n"), Kurz("shop.kz", ["--coverage", .. mode]));
    }

    [Fact]
    public void What_coverage_cannot_count_is_refused_before_the_build()
    {
        Write("alone.kz", "test \"calls nothing\" {\n    check 1 == 1\n}");
        Write("case.kz", "// expect: stdout\n// | 1\n// rules: F1\n\nprint(1)");
        const string Nothing = "\n  note: --coverage counts what `test` blocks run of the code outside them, and nothing that a sample of documentation runs\n";
        Assert.Equal((1, string.Empty, $"error: coverage (nothing to count in alone.kz){Nothing}"), Kurz("alone.kz", "--coverage"));
        Assert.Equal((1, string.Empty, "error: --coverage takes a program, not case files\n  help: name one file with `test` blocks, or a folder that holds project.kz\n"), Kurz("case.kz", "--coverage"));
        Assert.Equal((1, string.Empty, "error: lcov (only with --coverage)\n  note: it writes the report of --coverage\n"), Kurz("alone.kz", "--lcov", "a.lcov"));
        Assert.Equal((1, string.Empty, "error: html (only with --coverage)\n  note: it writes the report of --coverage\n"), Kurz("alone.kz", "--html", "pages"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_tools_are_taken_beside_clang_then_on_the_path_and_everything_missing_is_named_together(bool windows)
    {
        string File(string folder, string name)
        {
            var path = Path.Combine(root, folder, windows && !name.Contains('.', StringComparison.Ordinal) ? name + ".exe" : name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            System.IO.File.WriteAllBytes(path, []);
            return path;
        }

        var clang = Clang.Find(Path.GetDirectoryName(File("beside", "clang-23"))!, null, windows, _ => new Processes.BoundedRun(0, "clang version 23.1.8\n", string.Empty, true, string.Empty)).Found!;
        var runtime = File("beside", "libclang_rt.profile.a");
        var (cov, profdata) = (File("beside", "llvm-cov"), File("path", "llvm-profdata-23"));
        File("path", "llvm-cov-23");
        File("old", "llvm-profdata");
        string Ask(string file, string[] arguments) => file == clang.Path
            ? $"\"ld\" \"--dependent-lib=clang_rt.profile.lib\" \"{runtime.Replace(@"\", @"\\", StringComparison.Ordinal)}\"\n"
            : $"LLVM (http://llvm.org/):\n  LLVM version {(Path.GetFileName(Path.GetDirectoryName(file)) == "old" ? "22.1.0" : "23.1.8")}\n";
        (CoverageTools? Tools, string Error) Find(string folder)
        {
            using var error = new StringWriter { NewLine = "\n" };
            return (CoverageTools.Find(clang, Path.Combine(root, folder), windows, Ask, error), error.ToString());
        }

        var help = windows ? "  help: install LLVM 23 with LLVM's installer, which holds its tools and the profile runtime\n"
            : "  help: install LLVM 23's tools and profile runtime, on Debian and Ubuntu the packages llvm-23 and libclang-rt-23-dev\n";
        Assert.Equal((new CoverageTools(profdata, cov), string.Empty), Find("path"));
        Assert.Equal((null, $"error: coverage (llvm-profdata 22.1.0 is not LLVM 23)\n  note: found at {Path.Combine(root, "old", windows ? "llvm-profdata.exe" : "llvm-profdata")}\n{help}"), Find("old"));
        System.IO.File.Delete(cov);
        System.IO.File.Delete(runtime);
        Assert.Equal((null, Missing("llvm-profdata") + Missing("llvm-cov") + $"error: coverage (the profile runtime of clang was not found)\n  note: {clang.Path} links {runtime}, which does not exist\n{help}"), Find("none"));

        string Missing(string tool) => $"error: coverage ({tool} was not found)\n  note: looked beside {clang.Path}, then for {tool}-23 and {tool} on the path\n";
    }

    /// <summary>The texts of the corpus's programs that a build counts and whose code it never emits, though it emits the function around them: each by its file and line, with the reason.</summary>
    private static readonly Dictionary<string, string> Unemitted = new(StringComparer.Ordinal)
    {
        ["actors/message-type-parameter-kind.kz:36"] = "an arm on `T.Kind` that no copy of the function takes (T33)",
        ["functions/while-true-break-not-reached.kz:8"] = "the `break` after a `return`, which no run reaches",
        ["hashing/secret-instructions.kz:23"] = "the side of a test of a set that every processor of x86-64 has, `true` in a build for one (R18)",
        ["hashing/secret-instructions.kz:25"] = "a statement in it",
        ["hashing/secret-instructions.kz:26"] = "a statement in it",
        ["hashing/secret-instructions.kz:27"] = "a statement in it",
        ["hashing/secret-instructions.kz:28"] = "a statement in it",
        ["hashing/secret-instructions.kz:29"] = "a statement in it",
        ["memory/intrinsic-carryless.kz:14"] = "the side of a test of a set of `Arm`, `false` in a build for x86-64 (R18)",
        ["memory/intrinsic-carryless.kz:15"] = "the statement in it",
        ["memory/intrinsic-other-target.kz:7"] = "the side of a test of a set of `Arm`, `false` in a build for x86-64 (R18)",
        ["memory/intrinsic-other-target.kz:8"] = "the statement in it",
        ["memory/intrinsic-shift.kz:16"] = "the statement behind the side of a test of a set that every processor of x86-64 has, `true` in a build for one (R18)",
        ["memory/intrinsic-shift.kz:25"] = "the same",
        ["memory/intrinsic-shift.kz:35"] = "the same",
        ["memory/intrinsic-widening.kz:9"] = "the side of a test of a set of `Arm`, `false` in a build for x86-64 (R18)",
        ["memory/intrinsic-widening.kz:10"] = "the statement in it",
        ["memory/intrinsic-widening.kz:17"] = "the side of a test of a set of `Arm`, `false` in a build for x86-64 (R18)",
        ["memory/intrinsic-widening.kz:18"] = "the statement in it",
        ["memory/intrinsic-widening.kz:25"] = "the side of a test of a set of `Arm`, `false` in a build for x86-64 (R18)",
        ["memory/intrinsic-widening.kz:26"] = "the statement in it",
        ["memory/intrinsic-widening.kz:33"] = "the side of a test of a set of `Arm`, `false` in a build for x86-64 (R18)",
        ["memory/intrinsic-widening.kz:34"] = "the statement in it",
        ["memory/intrinsic-widening.kz:41"] = "the side of a test of a set of `Arm`, `false` in a build for x86-64 (R18)",
        ["memory/intrinsic-widening.kz:42"] = "the statement in it",
        ["memory/intrinsic-widening.kz:49"] = "the side of a test of a set of `Arm`, `false` in a build for x86-64 (R18)",
        ["memory/intrinsic-widening.kz:50"] = "the statement in it",
        ["null/unreached-continue-adds-nothing.kz:15"] = "the `continue` after a `return`, which no run reaches",
        ["types/generic-growing-cycle-fields-arm.kz:12"] = "an arm on `T.Kind` that no copy of the function takes (T33)",
        ["types/generic-limit-reader-values.kz:138"] = "an arm on `T.Kind` that no copy takes",
        ["types/generic-type-table.kz:18"] = "an arm on `T.Kind` that no copy takes",
        ["types/kind-with-equality.kz:15"] = "an arm on `T.Kind` that no copy takes",
        ["types/kind-with-equality.kz:26"] = "an arm on `T.Kind` that no copy takes",
        ["types/kind-with-equality.kz:39"] = "an arm on `T.Kind` that no copy takes",
        ["types/method-type-parameter-kind.kz:41"] = "an arm on `T.Kind` that no copy takes",
        ["types/type-fields-default.kz:38"] = "the side of a conditional on `f.HasDefault` that no copy takes, since no field of its type has a default (T33)",
        ["types/type-from.kz:14"] = "an arm on `T.Kind` that no copy takes",
        ["types/type-from.kz:16"] = "an arm on `T.Kind` that no copy takes",
        ["types/type-from.kz:22"] = "an arm on `T.Kind` that no copy takes",
        ["types/type-from.kz:24"] = "an arm on `T.Kind` that no copy takes",
        ["types/type-kind-default.kz:12"] = "an arm on `T.Kind` that no copy takes",
        ["types/type-kind-default.kz:19"] = "an arm on `T.Kind` that no copy takes",
    };

    [Fact]
    public void Every_text_of_a_function_that_a_build_emits_counts_its_runs()
    {
        // a construct whose emission has no counter would show each of its lines as not run, whatever its test does
        var holes = new List<string>();
        var (texts, functions) = (0, 0);
        foreach (var file in CorpusTests.CaseFiles())
        {
            var path = Path.Combine(CorpusTests.Root, "corpus", file);
            var source = SourceText.FromBytes(file, File.ReadAllBytes(path), out _)!.From(path);
            var header = CorpusTests.ReadCase(file).Header;
            if (header.Expectation == Corpus.Expectation.Error || Builder.Compile(source, header.Grants, toolchain.Runtime, testBuild: true, tests: header.Tests, coverage: true).Program is not { Coverage: { } coverage } program)
            {
                continue;
            }

            var counted = Increment().Matches(program.Ir).Select(m => (Number(m.Groups[1]), Number(m.Groups[2]))).ToHashSet();
            var emitted = counted.Select(c => c.Item1).ToHashSet();
            foreach (var (text, counter) in coverage.Counters.Where(c => emitted.Contains(c.Value.Function)))
            {
                texts++;
                if (!counted.Contains(counter))
                {
                    holes.Add($"{file}:{source.Place(source.LineOf(text.Start)).Line}");
                }
            }

            // a function whose code is emitted with no counter at all is a hole at its own line
            var defined = Emitted().Matches(program.Ir).Select(m => (m.Groups[1].Value, Number(m.Groups[2]))).ToHashSet();
            foreach (var (i, f) in coverage.Functions.Index().Where(f => defined.Contains((f.Item.Name.Split('.')[^1], f.Item.Line))))
            {
                functions++;
                if (!emitted.Contains(i))
                {
                    holes.Add($"{file}:{f.Line}");
                }
            }
        }

        Assert.True(texts > 5000 && functions > 1000, $"{texts} texts and {functions} functions were read");
        var found = holes.ToHashSet(StringComparer.Ordinal);
        Assert.True(
            found.SetEquals(Unemitted.Keys),
            $"no counter: {string.Join(", ", found.Except(Unemitted.Keys).Order(StringComparer.Ordinal))}; listed, yet counted or gone: {string.Join(", ", Unemitted.Keys.Except(found).Order(StringComparer.Ordinal))}");

        static int Number(Group digits) => int.Parse(digits.Value, CultureInfo.InvariantCulture);
    }

    [GeneratedRegex(@"@llvm\.instrprof\.increment\(ptr @__profn_([0-9]+), i64 -?[0-9]+, i32 [0-9]+, i32 ([0-9]+)\)")]
    private static partial Regex Increment();

    /// <summary>The definition of a function of the program, <c>@"f.Box&lt;int&gt;.Get.2"</c>: its name and the line it is declared on.</summary>
    [GeneratedRegex(@"^define [^@\r\n]*@""f\.(?:[^""\r\n]*\.)?([A-Za-z_][A-Za-z0-9_]*)(?:<[^""\r\n]*>)?\.([0-9]+)""", RegexOptions.Multiline)]
    private static partial Regex Emitted();
}
