using Kurz.Compiler.Build;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// Y23: what a test reaches (<see cref="Reach"/>), held on programs that differ in one place: a test that a change can reach gets another
/// text, and one that none can keeps its own. A missed change skips a test that would fail, so each form of code by which one could be
/// missed has a line here.
/// </summary>
public sealed class ReachTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private const string Program = """
        closed interface Shape {
            int Area()
        }

        class Square(int Side) : Shape {
            pub int Area() => Side * Side
        }

        class Disc(int R)

        impl Shape for Disc {
            pub int Area() => 12
        }

        data Money(int Cents) {
            pub string Text() => "{Cents} cents"
        }

        enum Plan { Free, Pro }

        int Price(Plan p) => match p {
            Plan.Free => 0
            Plan.Pro => 7
        }

        int Size(Shape s) => s.Area()

        int Pass<T: Shape>(T item) => Size(item)

        int Twice(int n) => n * 2

        int Thrice(int n) => n * 3

        int Apply((int) => int f, int n) => f(n)

        string Shown(int n) => "is {Thrice(n)}"

        actor Counter {
            mut int count = 0

            pub void Add(int n) {
                count = count + Twice(n)
            }

            pub int Count() => count
        }

        int Typed() {
            for line in Stdin.Lines() {
                return 1
            } else {
                IoError => { return Failed(1) }
                InvalidUtf8 => { return Failed(2) }
            }

            return 0
        }

        int Failed(int n) => 0 - n

        void Failing(int n) {
            if n > 1 {
                throw "too many"
            }
        }

        test "plain" {
            check 1 + 1 == 2
        }

        test "call" {
            check Twice(2) == 4
        }

        test "value" {
            check Apply(x => Twice(x), 2) == 4
        }

        test "hole" {
            check Shown(2) == "is 6"
        }

        test "interface" {
            check Size(Disc(2)) == 12
        }

        test "generic" {
            check Pass(Square(2)) == 4
        }

        test "text" {
            check "{Money(3)}" == "3 cents"
        }

        test "enum" {
            check Price(Plan.Pro) == 7
        }

        test "message" {
            c = spawn Counter()
            send c.Add(2)
            check c.Count() == 4
        }

        test "arm" {
            check Typed() == 0
        }

        test "crash" {
            attempt { Failing(2) } else {
                Crashed c => check c.Place.Line > 0
            }
        }

        """;

    private static readonly string[] All = ["plain", "call", "value", "hole", "interface", "generic", "text", "enum", "message", "arm", "crash"];

    private static SourceText Source(string text, string name = "a.kz") => SourceText.FromString(name, text.ReplaceLineEndings("\n"));

    /// <summary>The text each test of a program reaches, by the test's name; the entries are read off the parsed tree, so a program that no build takes gets them too.</summary>
    private static Dictionary<string, string> Texts(SourceText source)
    {
        var reach = new Reach(source);
        return Parser.Parse(source, new DiagnosticBag()).Statements.OfType<TestDeclaration>()
            .ToDictionary(t => t.Name!, t => reach.Of(new TestEntry(t.Written!, source.Place(t.Line).Line, TestRunner.DefaultBound, t.Name!, [], null) { File = source.Place(t.Line).File is var f && f == source.Name ? null : f }));
    }

    private static List<string> Differing(SourceText before, SourceText after)
    {
        var (a, b) = (Texts(before), Texts(after));
        Assert.NotEmpty(a);
        return [.. b.Where(t => a.GetValueOrDefault(t.Key) != t.Value).Select(t => t.Key)];
    }

    private static List<string> Differing(string before, string after)
    {
        Assert.NotEqual(before, after);
        return Differing(Source(before), Source(after));
    }

    /// <summary>The program with its one <paramref name="old"/> written as <paramref name="text"/>.</summary>
    private static string With(string old, string text, string program = Program)
    {
        program = program.ReplaceLineEndings("\n");
        Assert.Equal(2, program.Split(old).Length);
        return program.Replace(old, text, StringComparison.Ordinal);
    }

    [Fact]
    public void The_program_of_these_tests_compiles_and_each_of_its_tests_is_found()
    {
        var made = Builder.Compile(Source(Program), [], toolchain.Runtime, testBuild: true, tests: true);
        Assert.True(made.Program is not null, string.Join("; ", made.Diagnostics.Sorted));
        var (first, second) = (new Reach(Source(Program)), new Reach(Source(Program)));
        Assert.Equal(All, made.Program.Tests.Select(t => t.Name));
        Assert.All(made.Program.Tests, t => Assert.Equal(first.Of(t), second.Of(t)));
        var lost = made.Program.Tests[0] with { Line = 1 };
        Assert.NotEqual(first.Of(lost), first.Of(lost)); // no test stands on that line, so it runs each time
    }

    [Theory]
    [InlineData("n * 2", "n * 2 + 0", "call", "value", "message")] // a call, a function made a value, and a message's handler
    [InlineData("n * 3", "n + n + n", "hole")] // a call in a string's hole
    [InlineData("Side * Side", "Side + Side", "interface", "generic")] // each type of an interface, wherever a call goes through it
    [InlineData("=> 12", "=> 13", "interface", "generic")] // the same of an `impl` block
    [InlineData("{Cents} cents", "{Cents} ct", "text")] // `Text()`, which no code calls by its name
    [InlineData("enum Plan { Free, Pro }", "enum Plan { Free, Team, Pro }", "enum")] // a type
    [InlineData("0 - n", "0 - n * 1", "arm")] // a call in an arm after the block of a loop
    [InlineData("n > 1", "n > 2", "crash")]
    [InlineData("check 1 + 1 == 2", "check 1 + 1 == 3", "plain")] // the test itself
    [InlineData("test \"plain\" {", "test \"plain\" within 5s {", "plain")]
    public void A_change_runs_the_tests_that_reach_it_and_no_other(string old, string text, params string[] tests) =>
        Assert.Equal(tests, Differing(Program, With(old, text)));

    [Theory]
    [InlineData("Now() => 1", "Now() => 3", "real", "swapped")]
    [InlineData("Now() => 2", "Now() => 3", "swapped")]
    [InlineData("mock Clock with Fake", "mock Clock with Other", "swapped")]
    [InlineData("Now() => 4", "Now() => 5")]
    public void A_test_with_a_mock_reaches_both_of_its_types(string old, string text, params string[] tests)
    {
        // Y9: the code of the real type can stand behind the one that takes its place, which can wrap it
        const string program = "class Clock() { pub int Now() => 1 }\nclass Fake() { pub int Now() => 2 }\nclass Other() { pub int Now() => 4 }\nint Tick() => Clock().Now()\n"
            + "test \"real\" {\n    check Tick() == 1\n}\ntest \"swapped\" {\n    mock Clock with Fake\n    check Tick() == 2\n}\n";
        Assert.Equal(tests, Differing(program, With(old, text, program)));
    }

    [Theory]
    [InlineData("int Twice(int n)", "// Thrice and Size\n\nint Twice(int n)", true)]
    [InlineData("n * 2", "n  *  2 // doubled", false)]
    [InlineData("Plan.Pro => 7\n", "Plan.Pro => 7\n\n\n", true)]
    [InlineData("test \"call\" {\n", "\n\ntest \"call\" {\n\n    // two\n\n", true)]
    public void A_comment_a_space_and_a_moved_line_run_the_tests_alone_that_can_read_a_line(string old, string text, bool moves)
    {
        // "crash" takes a crash as a value, and with it the place that raised it
        Assert.Equal(moves ? ["crash"] : Array.Empty<string>(), Differing(Program, With(old, text)));
        var program = Program.ReplaceLineEndings("\n");
        var alone = program[..program.IndexOf("test \"crash\"", StringComparison.Ordinal)];
        Assert.Empty(Differing(alone, With(old, text, alone)));
    }

    [Fact]
    public void A_line_break_that_ends_a_statement_and_a_space_in_the_text_of_a_check_are_changes()
    {
        Assert.Equal(["t"], Differing("test \"t\" {\n    a = 1\n    check a == 1\n}\n", "test \"t\" {\n    a = 1 check a == 1\n}\n"));
        Assert.Equal(["t"], Differing("test \"t\" {\n    check 1 == 1\n}\n", "test \"t\" {\n    check 1==1\n}\n"));
    }

    [Fact]
    public void A_function_added_or_taken_away_runs_the_tests_that_hold_its_name()
    {
        // at the end, so that no line moves
        var added = Program + "string Twice(string s) => s + s\n";
        Assert.Equal(["call", "value", "message"], Differing(Program, added));
        Assert.Equal(["call", "value", "message"], Differing(added, Program));
        Assert.Empty(Differing(Program, Program + "int Unused(int n) => Twice(n)\n"));
    }

    [Fact]
    public void A_new_type_of_an_interface_runs_the_tests_that_reach_the_interface() =>
        Assert.Equal(["interface", "generic"], Differing(Program, Program + "class Dot : Shape {\n    pub int Area() => 1\n}\n"));

    [Fact]
    public void A_new_test_runs_and_a_test_of_another_name_or_file_too()
    {
        Assert.Equal(["new"], Differing(Program, Program + "test \"new\" {\n    check true\n}\n"));
        Assert.Equal(["simple"], Differing(Program, With("\"plain\"", "\"simple\"")));

        // the file of a test is in the name of the file that stores its snapshots
        static SourceText Folder(string a, string b) => SourceText.FromFiles("shop", [Source("// shop\n", "shop/project.kz"), Source(a, "shop/a.kz"), Source(b, "shop/b.kz")]);
        const string t = "test \"t\" {\n    check One() == 1\n}\n";
        const string one = "int One() => 1\n";
        Assert.Equal(["t"], Differing(Folder(t + one, ""), Folder(one, t)));
        Assert.Empty(Differing(Folder(t + one, ""), Folder(t, one)));
        Assert.Equal(["t"], Differing(Folder(t, one), Folder(t, "int One() => 2\n")));
    }

    [Theory]
    [InlineData("per run Base b = Load()\n\nint Load() => 1\n", "=> 1", "=> 2")] // a value for the run is computed before every test, and its failure fails each
    [InlineData("cache users<int, string> for 5min max Most()\n\nint Most() => 1\n", "=> 1", "=> 2")] // the start computes a cache's bounds
    [InlineData("static mut long total = 0\n", "= 0", "= 1")]
    [InlineData("keyword top into xs {\n    1\n}\n\nList<int> xs\n\ntop\n", "    1", "    2")] // a use that fills a list
    [InlineData("keyword top into xs {\n    1\n}\n\nList<int> xs\n\ntop\n", "\ntop\n", "\ntop\ntop\n")]
    [InlineData("const assert(1 + 1 == 2, \"one\")\n", "one", "two")]
    [InlineData("extern \"C\" {\n    int abs(int n)\n}\n", "abs", "labs")]
    [InlineData("keyword table <name n> from <int start> {\n    int n = start\n}\n\ntable users from 2\n", "users from 2", "users from 3")] // a use that declares a name
    public void What_the_start_of_every_test_computes_runs_every_test(string held, string old, string text)
    {
        const string tests = "\ntest \"a\" {\n    check true\n}\n\ntest \"b\" {\n    check true\n}\n";
        Assert.Equal(["a", "b"], Differing(held + tests, With(old, text, held + tests)));
    }

    [Theory]
    [InlineData("class Animal {\n    pub virtual string Sound() => \"quiet\"\n}\n\nclass Dog : Animal {\n    pub override string Sound() => \"woof\"\n}\n\nstring Heard(Animal a) => a.Sound()\n", "Heard(Animal()) != \"\"", "woof", "waf")]
    [InlineData("data Cat(int Lives)\n\ndata Dog(int Age)\n\nunion Pet(Cat, Dog)\n\nint Of(Pet p) => match p {\n    Cat c => c.Lives\n    Dog d => d.Age\n}\n", "Of(Cat(9)) == 9", "(Cat, Dog)", "(Dog, Cat)")]
    [InlineData("flags Access { Read, Write }\n", "\"{Access.Read}\" != \"\"", "Read, Write }", "Read, Write, Run }")]
    [InlineData("class Unit {\n    pub static int Cents = 100\n}\n", "Unit.Cents > 0", "100", "200")]
    public void An_override_a_union_flags_and_a_field_of_a_class_run_the_tests_that_name_them_or_their_base(string held, string condition, string old, string text)
    {
        var program = $"{held}\ntest \"uses\" {{\n    check {condition}\n}}\n\ntest \"other\" {{\n    check true\n}}\n";
        var made = Builder.Compile(Source(program), [], toolchain.Runtime, testBuild: true, tests: true);
        Assert.True(made.Program is not null, string.Join("; ", made.Diagnostics.Sorted));
        Assert.Equal(["uses"], Differing(program, With(old, text, program)));
    }

    [Fact]
    public void A_test_that_runs_a_program_runs_at_any_change_and_one_with_a_policy_at_a_moved_line()
    {
        const string runs = "int One() => 1\n\ntest \"runs\" {\n    Command.New(\"ls\").Status() else {\n        IoError e => return\n        ExitError e => return\n    }\n}\n\ntest \"other\" {\n    check true\n}\n";
        Assert.Equal(["runs"], Differing(runs, With("=> 1", "=> 1 // one", runs)));
        const string policy = "actor Worker {\n    pub void Fail() {\n        throw \"no\"\n    }\n}\n\ntest \"policy\" {\n    w = spawn Worker() on crash (c) {\n        print(c.Place)\n        stop\n    }\n    send w.Fail()\n}\n\ntest \"other\" {\n    check true\n}\n";
        Assert.Equal(["policy"], Differing(policy, "\n\n" + policy));
    }

    [Fact]
    public void The_order_of_the_values_for_the_run_is_part_of_what_every_test_reaches()
    {
        const string t = "test \"a\" {\n    check true\n}\n";
        Assert.Equal(["a"], Differing("per run int x = 1\nper run int y = 2\n" + t, "per run int y = 2\nper run int x = 1\n" + t));
    }

    [Fact]
    public void A_keywords_template_reaches_the_tests_that_use_its_word_and_top_level_code_none()
    {
        const string text = "keyword twice <block body> {\n    body\n    body\n}\n\ntest \"used\" {\n    twice {\n        print(1)\n    }\n}\n\ntest \"other\" {\n    check true\n}\n\nprint(5)\n";
        Assert.Equal(["used"], Differing(text, With("    body\n    body\n", "    body\n", text)));
        Assert.Empty(Differing(text, With("print(5)", "print(6)", text))); // no test runs it (Y2)
    }

    [Fact]
    public void A_test_that_can_read_the_programs_files_as_text_runs_at_any_change_of_them()
    {
        const string text = "int One() => 1\n\ntest \"reads\" {\n    check File.Exists(\"a.kz\")\n}\n\ntest \"joins\" {\n    name = \"a\"\n    check File.Exists(\"{name}.k\" + \"z\")\n}\n\ntest \"lists\" {\n    check Directory.Exists(\".\")\n}\n\ntest \"names\" {\n    check \"a.kz\" != \"\"\n}\n\ntest \"not\" {\n    check true\n}\n";
        Assert.Equal(["reads", "joins", "lists", "names"], Differing(text, With("One() => 1", "One() => 1 // one", text)));
    }

    [Fact]
    public void A_sample_runs_by_its_text_and_what_it_names_and_one_of_an_error_at_any_change()
    {
        const string text = "/// ```\n/// check Twice(2) == 4\n/// ```\nint Twice(int n) => n * 2\n\n/// ```error unknown-name\n/// Nothing()\n/// ```\nint One() => 1\n";
        static List<bool> Same(string before, string after)
        {
            var (a, b) = (new Reach(Source(before)), new Reach(Source(after)));
            return [.. DocSamples.Of(Source(before), false).Zip(DocSamples.Of(Source(after), false), (x, y) => a.Of(x) == b.Of(y))];
        }

        Assert.Equal([true, true], Same(text, text));
        Assert.Equal([false, false], Same(text, With("n * 2", "n + n", text)));
        Assert.Equal([true, false], Same(text, With("One() => 1", "One() => 2", text)));
        Assert.Equal([false, false], Same(text, With("== 4", "== 5", text)));
        Assert.Equal([true, false], Same(text, "\n\n" + text)); // the line in a sample's name is no change of the sample
    }
}
