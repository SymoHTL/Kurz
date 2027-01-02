using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary> F20 (design record, section 8): a function declared in a block reads no variable around it, hides no name, and is seen by its whole
/// block alone. Each program says at the end of a line the id of the error the build gives it there, <c>// redeclared</c>, two of them apart by a
/// comma; a program without one builds.
/// </summary>
public sealed partial class InnerFunctionTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private const string Reads = """
        limit = 3

        int F(int a) {
            before = 1
            int G() => a // unknown-name
            int H() => before // unknown-name
            int I() => after // unknown-name
            int J() => limit // unknown-name
            int K() {
                f = () => a // unknown-name
                return f()
            }
            after = 2
            for x in 1..3 {
                int L() => x // unknown-name
                print(L())
            }
            g = (int p) => {
                int M() => p // unknown-name
                return M()
            }
            return G() + H() + I() + J() + K() + g(1)
        }

        if limit > 1 {
            inside = 2
            int N() => limit + inside // unknown-name, unknown-name
            print(N())
        }
        print(F(1))
        """;

    private const string Hides = """
        limit = 3

        int Twice(int n) => n * 2

        data Pair(int A, int B)

        int F(int a) {
            before = 1
            int G(int a) => a // redeclared
            int H() {
                before = 2 // redeclared
                return before
            }
            int I() {
                after = 2 // redeclared
                return after
            }
            int J() {
                for limit in 1..2 { // redeclared
                    print(limit)
                }
                return 1
            }
            int K() {
                f = (int a) => a // redeclared
                return f(1)
            }
            int L(int limit) => limit // F16: no variable around it has the name
            after = 2
            return G(1) + H() + I() + J() + K() + L(1) + before + after
        }

        int Taken(int Free) {
            int Twice(int a, int b) => a // redeclared
            int Pair() => 1 // redeclared
            int Free() => 1 // redeclared
            int Own() => 1
            Own = 2 // redeclared
            return 1
        }

        print(F(1) + Taken(2) + Pair(1, 2).A + Twice(1) + limit)
        if limit > 2 {
            int M(int limit) => limit // redeclared
            print(M(1))
        }
        """;

    private const string Members = """
        class Counter(mut int Count) {
            static int Step() => 3
            static int Base = 10

            pub int Up() {
                int By(int from) => from + Step() + Base
                return By(Count)
            }

            pub int Bad() {
                int A() => Count // static-mismatch
                int B() => this.Count // static-mismatch
                int C() => Up() // static-mismatch
                return A() + B() + C()
            }
        }

        data Money(int Cents) {
            static int Rate() => 3

            pub int Up() {
                int By(int from) => from * Rate()
                return By(Cents)
            }

            pub int Bad() {
                int A() => Cents // static-mismatch
                int B() => this.Cents // static-mismatch
                int C() => Up() // static-mismatch
                return A() + B() + C()
            }
        }

        union Shape(int, string) {
            pub int Up() {
                int By(int from) => from + 1
                return match this {
                    int n => By(n)
                    string s => 0
                }
            }

            pub int Bad() {
                int C() => Up() // static-mismatch
                return C()
            }
        }

        actor Desk {
            mut int count = 0

            pub int Up() {
                int By(int from) => from + 1
                count = By(count)
                return count
            }

            pub int Bad() {
                int A() => count // static-mismatch
                return A()
            }
        }

        Shape shape = 4
        desk = spawn Desk()
        print(Counter(1).Up() + Counter(1).Bad() + Money(1).Up() + Money(1).Bad() + shape.Up() + shape.Bad() + desk.Up() + desk.Bad())
        """;

    private const string Forms = """
        int F(int n) {
            pure int Pure(int k) => k + 1
            int Named(int k, int factor = 2) => k * factor
            void Up(mut int k) {
                k = k + 1
            }
            T Same<T>(T of) => of
            int | string Checked(int k) {
                if k > 2 {
                    return "big"
                }
                return k
            }
            int Deep(int k) {
                int Deeper(int j) => j + 1
                return Deeper(k) * 2
            }
            mut m = Pure(n)
            Up(mut m)
            f = (int k) => Named(k)
            big = Checked(5) else {
                string s => 7
            }
            return Named(m) + Named(m, factor: 3) + Same(n) + Same("ab").Bytes.Count + big + Deep(1) + f(1)
        }

        // two blocks have one name each, and so have two functions of one block whose parameters differ
        string Both(int n) {
            if n > 1 {
                string Say() => "more"
                return Say()
            } else {
                string Say() => "less"
                return Say()
            }
        }

        string Kinds() {
            string Kind(int n) => "number"
            string Kind(string s) => "text"
            return "{Kind(1)} {Kind("a")}"
        }

        print(F(1))
        print(Both(2))
        print(Both(1))
        print(Kinds())
        """;

    private const string Block = """
        int Even(int n) {
            bool Is(int k) => k == 0 || Not(k - 1)
            bool Not(int k) => k != 0 && Is(k - 1)
            return Is(n) ? 1 : 0
        }

        int Value() {
            int G(int n) => n
            f = G // syntax
            return f(1)
        }

        void Outside() {
            if true {
                int G() => 1
                print(G())
            }
            print(G()) // unknown-name
        }

        T Of<T>(T x) {
            T G<T>(T y) => y // redeclared
            return G(x)
        }

        print(Even(4) + Value() + Of(1))
        Outside()
        """;

    /// <summary>Two functions of one name and the same parameter types in one block.</summary>
    private const string Twice = """
        int Same() {
            int G(int n) => n
            int G(int m) => m // duplicate-function
            return G(1)
        }

        print(Same())
        """;

    private const string Words = """
        int F() {
            pub int A() => 1 // syntax
            static int B() => 2 // syntax
            vouch pure int C() => 3 // syntax
            extern "C" int D() => 4 // syntax
            virtual int E() => 5 // syntax
            data P(int A) // syntax
            class Q { // syntax
                int x = 1
            }
            enum R { A, B } // syntax
            interface S { // syntax
                void M()
            }
            impl S for Q { // syntax
                void M() {
                }
            }
            data T = int | string // syntax
            actor U { // syntax
            }
            use text // syntax
            return 1
        }

        print(F())
        """;

    /// <summary>A function in a block of generic code names the type parameters around it, and declares others beside them.</summary>
    private const string Generic = """
        T Largest<T>(List<T> of, T least, (T, T) => bool above) {
            T Pick(T a, T b, bool first) => first ? a : b
            U Other<U>(U one, T two) {
                List<T> held = [two]
                return held.Count > 0 ? one : one
            }
            mut top = least
            for x in of {
                top = Pick(x, top, above(x, top))
            }
            return Other(top, least)
        }

        int Filled<const int N>(int more) {
            int All() => N * 2
            return All() + more
        }

        data Pair<A, B>(A One, B Two) {
            pub Pair<B, A> Turned() {
                Pair<B, A> Of(B b, A a) => Pair(b, a)
                return Of(Two, One)
            }
        }

        data Kept<T>(T Held) {
            static T Same(T of) => of
            static string Named(T of) => match T.Kind {
                else => "a value"
            }
            pub string Told() {
                string Of(T a) => Named(Same(a))
                return Of(Held)
            }
        }

        class Box<T>(mut T Held) {
            pub T Swap(T now) {
                List<T> Both(T a, T b) => [a, b]
                both = Both(Held, now)
                Held = now
                return both[0]
            }
        }

        int Deep<T>(T of) {
            int Down(T held, int n) {
                T Same(T x) => x
                List<T> one = [Same(held)]
                return one.Count + n
            }
            return Down(of, 1)
        }

        print(Largest([3, 9, 4], 0, (a, b) => a > b))
        print(Largest(["b", "abc"], "", (a, b) => a.Bytes.Count > b.Bytes.Count))
        print(Filled<4>(1))
        print(Pair(1, "a").Turned())
        print(Kept(1).Told())
        box = Box("a")
        print(box.Swap("b"))
        print(Deep(1))
        """;

    private const string Types = """
        T Of<T>(T of) {
            T Id(T x) => x
            U Other<U>(U x, T y) => x
            int one = 1
            a = Id<T>(of) // syntax
            b = Other<int>(1, of)
            c = Id(b) // type-mismatch
            return Id(one) // type-mismatch
        }

        int Size<const int N>() {
            int All(int x) => x
            int N(int x) => x // redeclared
            return All(1)
        }

        class Box<T>(T Held) {
            pub T Same() {
                T Id(T x) => x
                T Mine() => Held // static-mismatch
                return Id(Held)
            }
        }

        data Pair<T>(T A) {
            static T Same(T of) => of
            pub T First() {
                T Mine() => A // static-mismatch
                T Kept(T x) => Same(x)
                int First() => 1 // redeclared
                f = Mine // syntax
                return Kept(A)
            }
        }

        print(Pair(1).First())
        print(Of(1))
        print(Size<2>())
        print(Box(1).Same())
        """;

    // J7: `Of` of the template and `Of` of the block given to it are two functions, and a block that stands at two places of a template has one at each
    private const string Uses = """
        keyword counted <block b> {
            int Of(int n) => n * 100
            b
            print(Of(3))
        }

        keyword doubled <block b> {
            b
            b
        }

        doubled {
            int Two(int n) => n * 2
            print(Two(4))
        }
        counted {
            int Of(int n) => n + 1
            print(Of(1))
        }
        """;

    // F20: a function in the arms of a `match`, in a `loop`, a `while`, a block of its own, a lambda and the statements of a `parallel` block, the second of which prints nothing, since the two run at once
    private const string Kinds = """
        string Kinds(int of) {
            mut said = List<string>()
            match of {
                1 => {
                    int InArm(int n) => n + 10
                    said.Add("arm {InArm(of)}")
                }
                else => {
                    int InArm(int n) => n + 20
                    said.Add("else {InArm(of)}")
                }
            }
            loop {
                int Loop(int n) => n + 30
                said.Add("loop {Loop(of)}")
                break
            }
            mut left = 1
            while left > 0 {
                int While(int n) => n - 1
                left = While(left)
            }
            {
                int Own(int n) => n + 40
                said.Add("own {Own(of)}")
            }
            shown = (int n) => {
                int Lambda(int m) => m + 50
                return Lambda(n)
            }
            said.Add("lambda {shown(of)}")
            parallel {
                {
                    int First(int n) => n + 60
                    print("parallel {First(of)}")
                }
                {
                    int Second(int n) => n + 70
                    if Second(of) < 0 {
                        print("never")
                    }
                }
            }
            return string.Join(", ", said)
        }

        print(Kinds(1))
        print(Kinds(2))
        """;

    // J7: a template's functions with names of their own at each use, their parameters and type parameters among them (`U` stands around a use), named arguments, two of one
    // name, which stand on one line at a use, and a type slot around them; the names of the file's variables are free in it, and the arguments of a method with the
    // name of one of them keep the names of its parameters (issue 39, the round of pull request K1421)
    private const string InTemplates = """
        data At(int m)

        data Sums(int By) {
            pub int Of(int m, int times = 0) => m + times + By
        }

        keyword gives <int n> {
            int Of(int m, int times = 2) {
                q = m * times
                return q
            }
            at = At(n)
            r = Of(m: n)
            print(r + Of(times: 3, m: n) + Of(n > 0 ? at.m : 3,
                times: 1))
            sums = Sums(1)
            print(sums.Of(m: n) + sums
                .Of(n, times: 1))
        }

        keyword loud <int n> {
            void Say(int k) {
                print(k)
                if k > 0 {
                    Say(k - 1)
                }
            }
            void Say(string k) {
                print("s {k}")
            }
            Say(n)
            Say("a")
        }

        keyword held <type T> <T x> <block b> {
            T Pick(T a, T beside, bool first) => first ? a : beside
            U Id<U>(U a, T beside) => a
            List<T> both = [Pick(x, x, true), Pick(x, x, false)]
            print(Id<int>(both.Count, x))
            b
        }

        int Twice<U>(U one) {
            held one {
                print("in")
            }
            return 2
        }

        m = 1
        q = 6
        r = 7
        gives m + q + r
        loud 1
        held 1 {
            held "s" {
                int Own() => 7
                print(Own())
            }
        }
        print(Twice("t"))
        """;

    private const string Templates = """
        int Taken() => 1

        keyword reads <int n> {
            int Of(int k) => k + n // unknown-name
            print(Of(1))
        }

        keyword detached <detached block b> {
            void Go() {
                b // unknown-name
            }
            Go()
        }

        keyword pures <int n> {
            pure int Of(int k) {
                print(k) // not-pure
                return k
            }
            print(Of(n))
        }

        keyword takes <int n> {
            int Taken(int k) => k // redeclared
            print(Taken(n))
        }

        keyword shares <int n> {
            k = n
            int Of(int k) => k // redeclared
            print(Of(k))
        }

        keyword types <type T> <T x> {
            T Of<T>(T a) => a // redeclared
            List<T> of = [Of(x)]
            print(of.Count)
        }

        reads Taken() // unknown-name
        """;

    private const string Slots = """
        keyword twice <block b> { // keyword-jump
            void Go() {
                b
            }
            Go()
        }
        """;

    /// <summary>The programs by a name, to which <c>SelfHostTests</c> holds the compiler written in Kurz too.</summary>
    internal static readonly IReadOnlyDictionary<string, string> Programs = new Dictionary<string, string>
    {
        ["reads"] = Reads, ["hides"] = Hides, ["members"] = Members, ["forms"] = Forms, ["block"] = Block, ["words"] = Words,
        ["twice"] = Twice, ["types"] = Types, ["templates"] = Templates, ["slots"] = Slots,
    };

    /// <summary>The programs without an error, each with what it prints, which <c>SelfHostTests</c> holds the compiler written in Kurz to as well.</summary>
    internal static readonly IReadOnlyList<(string Name, string Text, string Prints)> Runs =
    [
        ("forms", Forms, "31\nmore\nless\nnumber text"),
        ("generic", Generic, "9\nabc\n9\nPair { One = a, Two = 1 }\na value\na\n2"),
        ("templates", InTemplates, "84\n31\n1\n0\ns a\n2\n2\n7\n2\nin\n2"),
        ("uses", Uses, "8\n8\n2\n300"),
        ("kinds", Kinds, "parallel 61\narm 11, loop 31, own 41, lambda 51\nparallel 62\nelse 22, loop 32, own 42, lambda 52"),
    ];

    [GeneratedRegex(@" // ([a-z-]+(?:, [a-z-]+)*)$")]
    private static partial Regex Mark();

    internal static List<(string Id, int Line)> Marked(string program) => program.ReplaceLineEndings("\n").Split('\n')
        .SelectMany((text, i) => Mark().Match(text) is { Success: true } m ? m.Groups[1].Value.Split(", ").Select(id => (id, i + 1)) : []).ToList();

    private static (ProgramSyntax Tree, List<Diagnostic> Said) Read(string program)
    {
        var diagnostics = new DiagnosticBag();
        var tree = Parser.Parse(SourceText.FromString("program.kz", program), diagnostics);
        if (!diagnostics.HasErrors)
        {
            Checker.Check(tree, diagnostics, ["keywords"], CorpusTests.StdChecker.Value);
        }

        return (tree, diagnostics.Sorted.ToList());
    }

    [Theory]
    [InlineData("reads")]
    [InlineData("hides")]
    [InlineData("members")]
    [InlineData("forms")]
    [InlineData("block")]
    [InlineData("twice")]
    [InlineData("words")]
    [InlineData("types")]
    [InlineData("templates")]
    [InlineData("slots")]
    public void Each_line_of_the_programs_gets_the_error_it_names(string name)
    {
        var said = Read(Programs[name]).Said;
        Assert.Equal(Marked(Programs[name]), said.Select(d => (d.Id, d.Line)));
        Assert.All(said, d => Assert.DoesNotContain(InnerFunctions.Mark, d.ToString()));
    }

    [Fact]
    public void A_function_of_a_block_runs_as_one_of_the_file_and_the_ir_names_it_behind_the_function_around_it()
    {
        foreach (var (name, text, prints) in Runs)
        {
            var compilation = Compiled(text);
            Assert.DoesNotContain(InnerFunctions.Mark, compilation.Program!.Ir);
            Assert.Equal((name, 0, prints, string.Empty), Named(name, Ran(compilation, "inner-" + name)));
        }

        Assert.Contains("F.Deep.Deeper", Compiled(Forms).Program!.Ir, StringComparison.Ordinal);
    }

    private static (string Name, int Code, string Output, string Error) Named(string name, (int Code, string Output, string Error) ran) => (name, ran.Code, ran.Output, ran.Error);

    [Fact]
    public void A_trace_names_a_function_of_a_block_behind_the_function_around_it()
    {
        // design record, section 6: in generic code with the type arguments of the copy that ran, in a method behind its type and in the top-level code behind `main`
        const string text = """
            int Run<T>(T of, int part) {
                int Div(T x, int n) {
                    List<T> held = [x]
                    return held.Count / n
                }
                return Div(of, part)
            }

            class Meter(int Of) {
                pub int Read(int part) {
                    int Down(int n) => Run("a", n)
                    return Down(part) * Of
                }
            }

            if true {
                int Last(int n) => Meter(1).Read(n)
                print(Last(1))
                print(Last(0))
            }
            """;
        var (code, output, error) = Ran(Compiled(text), "inner-trace");
        Assert.Equal((1, "1"), (code, output));
        Assert.Equal("error: divide-by-zero at program.kz:4\n" + (OperatingSystem.IsLinux()
            ? "  at Run.Div<string> in program.kz:4\n  at Run<string> in program.kz:6\n  at Meter.Read.Down in program.kz:11\n  at Meter.Read in program.kz:12\n  at main.Last in program.kz:17\n  at main in program.kz:19\n"
            : string.Empty), error);
    }

    [Fact]
    public void A_function_of_a_test_or_of_the_top_level_code_has_no_change_of_mutate_and_one_of_the_program_has()
    {
        const string text = """
            int F(int n) {
                int G(int k) => k * 2
                return G(n)
            }

            if F(1) > 1 {
                int H(int k) => k * 3
                print(H(1))
            }

            test "a" {
                int T(int k) => k * 4
                check F(1) == T(1) - 2
            }
            """;
        var source = SourceText.FromString("program.kz", text);
        Assert.Equal(["`*` changed to `/`", "`2` changed to `0`"], Mutants.Of(Parser.Parse(source, new DiagnosticBag()), source).Select(m => m.Words));
    }

    [Fact]
    public void A_sample_of_documentation_before_a_function_of_a_block_is_named_as_a_trace_names_the_function()
    {
        const string text = """
            int F(int n) {
                /// ```kurz
                /// check F(1) == 2
                /// ```
                int G(int k) => k * 2
                return G(n)
            }

            test "a" {
                /// ```kurz
                /// check F(2) == 4
                /// ```
                int T(int k) => k * 4
                check F(2) == T(1)
            }
            """;
        Assert.Equal(["\"F.G (line 2)\"", "\"line 10\""], DocSamples.Of(SourceText.FromString("program.kz", text), false).Select(t => t.Written));

        // the function of a template stands on the line of each use, whose sample is the use's
        const string used = """
            keyword gives <int n> {
                /// ```kurz
                /// check 1 == 1
                /// ```
                int Of(int m) => m
                print(Of(n))
            }
            /// ```kurz
            /// check 2 == 2
            /// ```
            gives 1
            """;
        Assert.Equal(["\"gives.Of (line 2)\"", "\"line 8\""], DocSamples.Of(SourceText.FromString("program.kz", used), false).Select(t => t.Written));
    }

    private Compilation Compiled(string program)
    {
        var compilation = Builder.Compile(SourceText.FromString("program.kz", program), ["keywords"], toolchain.Runtime, true, false);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        return compilation;
    }

    private (int Code, string Output, string Error) Ran(Compilation compilation, string name)
    {
        var run = Toolchain.Run(toolchain.Build(compilation.Program!, name), null);
        return (run.Code, string.Join('\n', run.Output), run.Error);
    }
}
