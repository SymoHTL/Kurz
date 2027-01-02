using Kurz.Compiler.Build;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary> V5: a variable that nothing reads is the warning <c>unused-variable</c> of the default build, which builds the program, and the error of that
/// id and text in a release build. <c>SelfHostTests</c> holds the compiler written in Kurz to the same lines of <see cref="Programs"/>.
/// </summary>
public sealed class UnreadVariableTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    /// <summary>Each program by its name, and the line and the name of each variable that the default build warns of.</summary>
    internal static readonly (string Name, string Program, string Warned)[] Programs =
    [
        ("everywhere", """
            data Point(int X, int Y)

            actor Counter(mut int N) {
                pub int Up() {
                    was = N
                    N = N + 1
                    return N
                }
            }

            p = Point(1, 2)
            Map<string, int> m = Map<string, int>()
            r = from i in [1, 2] select i * 2
            mut written = 1
            written = 2
            k = spawn Counter(0)
            print(k.Up())
            f = (int n) => {
                inside = n
                return 1
            }
            print(f(2))

            test "t" {
                there = 4
            }

            """, "5 was, 11 p, 12 m, 13 r, 14 written, 19 inside, 25 there"),
        // one warning for each declaration in the text: two on one line are two, and the copies of generic code have the one of its text (T19)
        ("one line", "c = true\nif c { a = 1 } else { a = 2 }\n", "2 a, 2 a"),
        ("generic", """
            void Of<T>(T x) {
                y = 1
                z = x
            }

            string Kinds<T>(T x) {
                match T.Kind {
                    TypeKind.Int => {
                        w = 3
                        return "int"
                    }
                    else => return "other"
                }
            }

            Of(1)
            Of("a")
            print(Kinds(1))
            print(Kinds(2u))

            """, "2 y, 3 z, 9 w"),
        // an overload picked by a lambda whose body is read for each of them (T20)
        ("lambda", "void Do(() => int f) => print(f())\nvoid Do(() => string f) => print(f())\n\nDo(() => {\n    x = 4\n    return 5\n})\n", "5 x"),
        // J7: a variable of a template has its one warning where the keyword is declared, whether and how often a use stands
        ("template", "keyword once <block body> {\n    left = 5\n    body\n}\n\nonce {\n    print(1)\n}\n\nonce {\n    print(2)\n}\n", "2 left"),
        ("template, no use", "keyword once <block body> {\n    left = 5\n    body\n}\n\nprint(0)\n", "2 left"),
        ("template, a type slot", "keyword held <type T> <T t> <block body> {\n    List<T> all = [t]\n    body\n}\n\nheld 5 {\n    print(1)\n}\n\nheld \"a\" {\n    print(2)\n}\n", "2 all"),
        ("template in a template", """
            keyword inner <block body> {
                kept = 1
                body
            }

            keyword outer <block body> {
                inner {
                    mine = 2
                    body
                }
            }

            outer {
                own = 3
            }

            print(0)

            """, "2 kept, 8 mine, 14 own"),
        // J7: the variable of a name slot is the use's, so each use that leaves it out has one, and each that names it and reads it not
        ("name slot", "keyword hold <int n> [as <name v>] <block body> {\n    v = n\n    body\n}\n\nc = args.Count == 0\n"
            + "if c { hold 5 { print(1) } } else { hold 6 { print(2) } }\nhold 7 as w {\n    print(w)\n}\nhold 8 as w {\n    print(3)\n}\n", "7 v, 7 v, 11 w"),
        ("name slot, a use in a template", "keyword hold <int n> [as <name v>] <block body> {\n    v = n\n    body\n}\n\nkeyword outer <block body> {\n    hold 5 {\n        body\n    }\n}\n\n"
            + "outer {\n    print(1)\n}\n\nouter {\n    print(2)\n}\n", "7 v"),
        // J4: a block that the template holds twice is one text
        ("block placed twice", "keyword twice <block body> {\n    body\n    body\n}\n\ntwice {\n    x = 3\n}\n\nprint(0)\n", "7 x"),
        // E5, E6: a mark silences it, before a statement and before a block, and one over a variable that is read silences nothing
        ("marks", "allow unused-variable x = 1\nallow unused-variable {\n    y = 2\n}\nz = 3\nprint(1)\n", "5 z"),
    ];

    public static TheoryData<string> Names => [.. Programs.Select(p => p.Name)];

    private Compilation Compile(string program, bool release = false, bool tests = false) =>
        Builder.Compile(SourceText.FromString("program.kz", program), ["keywords"], toolchain.Runtime, testBuild: !release, tests: tests);

    /// <summary>The lines that stage 1's <c>check</c> writes of a program in <paramref name="file"/>, as this compiler's default build does.</summary>
    internal static string Said(string program, string file, CheckedRuntime runtime) =>
        string.Concat(Builder.Compile(SourceText.FromString(file, program), ["keywords"], runtime, testBuild: true).Diagnostics.Sorted.Select(d => d.At(file) + "\n"));

    [Theory]
    [MemberData(nameof(Names))]
    public void The_default_build_warns_of_a_variable_nothing_reads_and_a_release_build_refuses_the_program(string name)
    {
        var (_, program, warned) = Programs.Single(p => p.Name == name);
        var built = Compile(program);
        Assert.NotNull(built.Program);
        Assert.Equal(warned, string.Join(", ", built.Diagnostics.Sorted.Select(d => $"{d.Line} {d.Message.Split('`')[1]}")));
        Assert.All(built.Diagnostics.Items, d => Assert.Equal((DiagnosticKind.Warning, "unused-variable"), (d.Kind, d.Id)));

        // the release build names the first variables of a program alone, each where the default build names it, in the same words
        var released = Compile(program, release: true);
        Assert.Null(released.Program);
        Assert.NotEmpty(released.Diagnostics.Items);
        var texts = Compile(program.Replace("allow unused-variable ", "", StringComparison.Ordinal)).Diagnostics.Items;
        Assert.All(released.Diagnostics.Items, d => Assert.True(d.IsError && texts.Any(w => (w.Line, w.Id, w.Message) == (d.Line, d.Id, d.Message)), d.ToString()));
    }

    [Fact]
    public void A_warning_of_an_unread_variable_stands_beside_the_error_that_left_it_unread()
    {
        // V5: the reason of the warning is a name written wrong, which leaves the variable unread and the read without one
        const string program = "lenght = 3\nprint(length)\n";
        Assert.Equal(["1: warning unused-variable: `lenght` is never read (V5)", "2: error unknown-name: no `length` is visible here (V10)"],
            Compile(program).Diagnostics.Sorted.Select(d => d.ToString().Split("; ")[0]));
        Assert.Equal(["1: error unused-variable: `lenght` is never read (V5)", "2: error unknown-name: no `length` is visible here (V10)"],
            Compile(program, release: true).Diagnostics.Sorted.Select(d => d.ToString().Split("; ")[0]));
    }

    [Fact]
    public void A_mark_silences_the_warning_and_not_the_error_of_a_release_build()
    {
        // E5, E6 (assumed: a mark silences a lint, and the release build has an error there)
        const string program = "allow unused-variable x = 1\nallow unused-variable y = 2\nprint(y)\n";
        Assert.Equal([(DiagnosticKind.Warning, "allow-unneeded", 2)], Compile(program).Diagnostics.Sorted.Select(d => (d.Kind, d.Id, d.Line)));
        Assert.Contains((DiagnosticKind.Error, "unused-variable", 1), Compile(program, release: true).Diagnostics.Sorted.Select(d => (d.Kind, d.Id, d.Line)));
    }

    [Fact]
    public void A_value_for_the_run_that_no_test_reads_is_the_warning_and_in_a_release_build_the_error()
    {
        // Y15, V5
        const string program = "data Config(int Port)\n\nper run Config config = Config(1)\n\ntest \"reads nothing\" {\n    check 1 + 1 == 2\n}\n";
        Assert.Equal([(DiagnosticKind.Warning, "unused-variable", 3)], Compile(program, tests: true).Diagnostics.Sorted.Select(d => (d.Kind, d.Id, d.Line)));
        Assert.Equal([(DiagnosticKind.Error, "unused-variable", 3)], Compile(program, release: true, tests: true).Diagnostics.Sorted.Select(d => (d.Kind, d.Id, d.Line)));
    }
}
