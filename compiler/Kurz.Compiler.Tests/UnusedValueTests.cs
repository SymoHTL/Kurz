using Kurz.Compiler.Build;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary> The lint <c>unused-value</c> (E9; design record, section 12): a call that stands as a statement, gives a value and reaches nothing
/// outside of it. Each program says at the end of a line what the build says of it: <c>// unused</c>, <c>// only fails</c>, and <c>, not in stage
/// 1</c> behind either where the compiler written in Kurz gives no warning; a line without one draws none. <c>SelfHostTests</c> holds that
/// compiler to the same programs, and <c>AllowTests</c> the mark's form.
/// </summary>
public sealed class UnusedValueTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    internal const string Unused = "nobody takes the value of this call, and it changes nothing else: use the value or take the call out (E9)";
    internal const string OnlyFails = "nobody takes the value of this call, which can only fail (E9)";

    /// <summary>What a call makes, reads or asks, and what it changes of its own.</summary>
    internal const string Values = """
        data Point(int X, int Y)
        class Box(mut int Size)
        class Counter(mut int N) {
            pub int Up() {
                N = N + 1
                return N
            }

            pub int Now() => N
        }

        int Twice(int x) => x * 2

        int Built() {
            b = Box(1)
            b.Size = 5
            c = Counter(0)
            c.Up()
            return b.Size + c.Now()
        }

        int Grown(int n) {
            mut own = List<int>()
            own.Add(n)
            return own.Count
        }

        string Joined(List<int> list) {
            mut b = TextBuilder()
            for x in list {
                b.Append(x)
            }

            return b.ToString()
        }

        name = " a "
        xs = [1, 2, 3]
        name.Trim() // unused
        name.Replace("a", "b") // unused
        Twice(2) // unused
        Twice(8 / xs.Count) // unused
        Point(1, 2) // unused
        Box(3) // unused
        Built() // unused, not in stage 1
        Grown(1) // unused
        Joined(xs) // unused
        Command.New("true").Arg("--release") // unused
        Uuid.New() // unused
        File.Exists("a") else { // unused
            IoError => false
        }
        Environment.Variable("A") else { // unused
            EnvError => ""
        }
        print("done")
        """;

    /// <summary>What a call changes, writes or hands on outside of it: no line draws the lint.</summary>
    internal const string Reaches = """
        class Counter(mut int N) {
            pub int Up() {
                N = N + 1
                return N
            }
        }

        class Holder(Counter Inner) {
            pub int Up() => Inner.Up()
        }

        int Says(int x) {
            print(x)
            return x
        }

        int Fills(mut List<int> list) {
            list.Add(1)
            return list.Count
        }

        int Runs(int x, (int) => int g) => g(x)

        data Step(int N) {
            pub mut int Up() {
                N = N + 1
                return N
            }
        }

        data Pair(Step Left, Step? Right)

        class Desk {
            pub mut Step? At = Step(1)
            pub mut Pair Both = Pair(Step(1), Step(1))
        }

        mut Step? step = Step(1)
        step?.Up()
        mut pair = Pair(Step(1), Step(1))
        pair.Right?.Up()
        mut List<Step?> steps = [step]
        steps[0]?.Up()
        mut pairs = [Pair(Step(1), Step(1))]
        pairs[0].Left.Up()
        pairs[0].Right?.Up()
        desk = Desk()
        desk.At?.Up()
        desk.Both.Right?.Up()
        print("{step} {pair} {steps} {pairs} {desk.At} {desk.Both}")
        c = Counter(0)
        c.Up()
        Holder(c).Up()
        Says(1)
        mut xs = [3, 1]
        Fills(mut xs)
        mut m = Map<string, int>()
        m["a"] = 1
        m.Remove("a")
        Runs(2, x => Says(x))
        f = (int x) => x + 1
        f(2)
        Runs(2, x => c.Up() + x)
        File.Exists("a") else {
            IoError => {
                print("no")
                false
            }
        }
        print("{c.N} {xs.Count} {m.Count}")
        """;

    /// <summary>Calls that can leave the code around them.</summary>
    internal const string Fails = """
        data Bad(string Why)

        int | Bad Checked(string text) {
            if text == "" {
                return Bad("empty")
            }

            return 1
        }

        int Must(int x) {
            if x < 0 {
                throw "below"
            }

            return x
        }

        // a `throw` of a lambda counts where the call runs the lambda, and not where it makes it alone
        (int) => int Maker(int most) {
            return x => {
                if x > most {
                    throw "above"
                }

                return x
            }
        }

        int Sorted(List<int> xs) {
            mut own = xs
            own.SortBy(x => {
                if x < 0 {
                    throw "below"
                }

                return x
            })
            return own.Count
        }

        int | Bad | ParseError All(string text) {
            Checked(text) // only fails
            int.Parse(text) // only fails
            Checked(text) else { // unused
                Bad => 0
            }
            Checked(text) else {
                Bad b => return b
            }
            Must(3) // only fails
            Maker(3) // unused
            Sorted([1]) // only fails
            allow unused-value int.Parse(text)
            return 1
        }

        n = All("12") else {
            Bad b => 1
            ParseError p => 2
        }
        print(n)
        for i in 0..<2 {
            Checked("a") else {
                Bad => continue
            }
        }
        allow unused-value {
            "a".Trim()
            Must(1)
        }
        """;

    /// <summary>What can run at a call, and where a statement stands.</summary>
    internal const string Shapes = """
        interface IShape {
            int Area()
        }

        class Square(int Side) : IShape {
            pub int Area() => Side * Side
        }

        class Loud(int Side) : IShape {
            pub int Area() {
                print("area")
                return Side
            }
        }

        interface IQuiet {
            int Size()
        }

        class One : IQuiet {
            pub int Size() => 1
        }

        actor Sum {
            mut int held = 0

            pub int Take(int n) {
                held = held + n
                Twice(n) // unused
                Up()
                return held
            }

            int Up() {
                held = held + 1
                return held
            }

            int Twice(int n) => n * 2
        }

        void Go(IShape s, IQuiet q, One? maybe) {
            s.Area()
            q.Size() // unused
            maybe?.Size() // unused
            if true {
                q.Size() // unused
            }

            match q.Size() {
                1 => q.Size() // unused
                else => print("x")
            }

            for i in 0..<1 {
                q.Size() // unused
            }

            g = () => {
                q.Size() // unused
                print("in")
            }
            g()
        }

        void Drops(IQuiet q) => q.Size()

        void Two(IQuiet q) {
            () => void drop = () => q.Size()
            drop()
        }

        Go(Square(2), One(), One())
        Drops(One())
        Two(One())
        sum = spawn Sum()
        sum.Take(2)
        print(sum.Take(1))
        """;

    /// <summary>Each other way in which a call reaches outside: a log, a file, a network, a program, the input, a wait, a cache, a pointer, C, an actor.</summary>
    internal const string Outside = """
        cache squares<int, int> for 60s max 10

        extern "C" {
            int abs(int x)
        }

        actor Tally {
            mut int count = 0

            pub int Add(int n) {
                count = count + n
                return count
            }

            pub int Get() => count
        }

        int Logs(int x) {
            Log.Information("logs")
            return x
        }

        class Held(int N) {
            pub (() => int) Handler => () => Logs(N)
        }

        int Handles(Held? of) => of?.Handler() ?? 0

        int Writes(int x) {
            File.WriteAll("unused-value.txt", "a".Bytes) else { else => print("no") }
            return x
        }

        int Dials(int x) {
            match TcpStream.Connect("127.0.0.1:1") {
                TcpStream s => return 1
                else => return x
            }
        }

        int Starts(int x) {
            match Command.New("true").Status() {
                IoError => return 0
                else => return x
            }
        }

        int Reads(int x) {
            match Stdin.ReadLine() {
                string s => return s.Bytes.Count
                else => return x
            }
        }

        int Naps(int x) {
            Environment.Sleep(1ms)
            return x
        }

        int Keeps(int x) => cached squares[x] { x * x }

        int Pokes(int x) {
            mut n = x
            raw {
                int* p = &n
                *p = 3
            }
            return n
        }

        int Foreign(int x) {
            raw {
                return abs(x)
            }
        }

        tally = spawn Tally()
        Logs(1)
        Writes(1)
        Dials(1)
        Starts(1)
        Reads(1)
        Naps(1)
        Keeps(1)
        Pokes(1)
        Foreign(1)
        tally.Add(1)
        tally.Get()
        print("done")
        """;

    /// <summary>Overrides of a class, a keyword's template, whose own call is the lint of each use, an arm of an <c>else</c> and a <c>test</c>.</summary>
    internal const string Places = """
        class Calm {
            pub virtual int Size() => 1
        }

        class Calmer : Calm {
            pub override int Size() => 2
        }

        class Plain {
            pub virtual int Size() => 1
        }

        class Loud : Plain {
            pub override int Size() {
                print("size")
                return 2
            }
        }

        int Twice(int x) => x * 2

        keyword noted <int n> {
            Twice(n)
            print(n)
        }

        void Ask(Calm c, Plain p, (int) => int g) {
            c.Size() // unused
            p.Size()
            g(1)
        }

        Ask(Calmer(), Loud(), x => x)
        noted 1 // unused
        noted 2 // unused
        n = int.Parse("a") else {
            ParseError => {
                Twice(2) // unused
                0
            }
        }
        print(n)

        test "a call in a test is one of the program" {
            Twice(3) // unused
            check(Twice(3) == 6)
        }
        """;

    /// <summary>What a function says of itself, <c>pure</c> or <c>vouch pure</c>, which the lint does not ask: it reads the code (issue K1325).</summary>
    internal const string Vouched = """
        actor Tally(mut int Lines) {
            pub int Write() {
                Lines = Lines + 1
                return Lines
            }
        }

        class Shelf(mut int Held) {
            vouch pure pub int Get() => Held

            pure pub int Read() => Held

            vouch pure pub int Up() {
                Held = Held + 1
                return Held
            }
        }

        vouch pure int Noted(Tally into) => into.Write()

        pure int Through(Tally into) => Noted(into)

        vouch pure int Twice(int n) => n * 2

        pure int Doubled(int n) => Twice(n)

        vouch pure int Said(int n) {
            print(n)
            return n
        }

        vouch pure int Peeked(int* at) {
            raw {
                return *at
            }
        }

        tally = spawn Tally(0)
        shelf = Shelf(1)
        Noted(tally)
        Through(tally)
        Twice(2) // unused
        Doubled(2) // unused
        Said(2)
        shelf.Get() // unused
        shelf.Read() // unused
        shelf.Up()
        mut left = 4
        Peeked(&left)
        left = 5
        print(tally.Write() + left)
        """;

    /// <summary>A method that says <c>pure</c> and that a class of the program overrides with <c>vouch pure</c>: what can run there decides (E9).</summary>
    internal const string VouchedBehind = """
        class Counts(int N) {
            pub virtual pure int Next() => N

            pub virtual pure int Sum() => N
        }

        class Told(int M) : Counts(M) {
            pub override vouch pure int Next() {
                print(M)
                return M
            }

            pub override pure int Sum() => M
        }

        void Ask(Counts c) {
            c.Next()
            c.Sum() // unused
        }

        Ask(Told(1))
        Ask(Counts(1))
        """;

    internal static readonly string[] Programs = [Values, Reaches, Fails, Shapes, Outside, Places, Vouched, VouchedBehind];

    /// <summary>The lines that a program marks, each with the text its mark asks for; those of <paramref name="ofStage1"/> alone where it is set.</summary>
    internal static List<(int Line, string Text)> Asked(string program, bool ofStage1 = false) =>
        program.Split('\n').Select((text, i) => (Line: i + 1, Mark: text.LastIndexOf(" // ", StringComparison.Ordinal) is var at and >= 0 ? text[(at + 4)..] : string.Empty))
            .Where(l => l.Mark.Length > 0 && !(ofStage1 && l.Mark.EndsWith(", not in stage 1", StringComparison.Ordinal)))
            .Select(l => (l.Line, l.Mark.StartsWith("only fails", StringComparison.Ordinal) ? OnlyFails : Unused))
            .ToList();

    private List<Diagnostic> Given(string program)
    {
        var compilation = Builder.Compile(SourceText.FromString("program.kz", program), ["raw", "native", "keywords"], toolchain.Runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("\n", compilation.Diagnostics.Sorted));
        return compilation.Diagnostics.Sorted.ToList();
    }

    [Theory]
    [InlineData(Values, 13)]
    [InlineData(Reaches, 0)]
    [InlineData(Fails, 6)]
    [InlineData(Shapes, 7)]
    [InlineData(Outside, 0)]
    [InlineData(Places, 5)]
    [InlineData(Vouched, 4)]
    [InlineData(VouchedBehind, 1)]
    public void A_call_whose_value_nobody_takes_and_that_changes_nothing_else_is_a_lint(string program, int count)
    {
        var asked = Asked(program);
        Assert.Equal(count, asked.Count);
        var given = Given(program);
        Assert.All(given, d => Assert.Equal((DiagnosticKind.Warning, LintIds.UnusedValue), (d.Kind, d.Id)));
        Assert.Equal(asked, given.Select(d => (d.Line, d.Message)));
    }

    [Fact]
    public void A_text_that_is_read_more_than_once_is_the_lint_once_and_only_where_each_reading_reaches_nothing()
    {
        // E9 with T33: `Kinds` is read once for each type, and a call through its limit runs the method of each type that meets the limit
        const string program = """
            interface Speaks {
                int Say()
            }

            class Quiet(int N) : Speaks {
                pub int Say() => N
            }

            class Noisy(int N) : Speaks {
                pub int Say() => @
            }

            int Loud(int x) {
                print(x)
                return x
            }

            int Twice(int x) => x * 2

            string Kinds<T : Speaks>(T x) {
                Twice(1)
                x.Say()
                return "{T.Kind}"
            }

            print(Kinds(Quiet(1)))
            print(Kinds(Noisy(2)))
            """;
        Assert.Equal([21, 22], Given(program.Replace("@", "N", StringComparison.Ordinal)).Select(d => d.Line));
        Assert.Equal([21], Given(program.Replace("@", "Loud(N)", StringComparison.Ordinal)).Select(d => d.Line));
    }

    [Fact]
    public void A_function_value_whose_type_says_pure_reaches_nothing_and_a_program_with_an_error_draws_no_lint()
    {
        // F19: the compiler written in Kurz reads no `pure` type of a function
        const string program = "void Ask(pure (int) => int f, (int) => int g) {\n    f(1)\n    g(1)\n}\n\nAsk(x => x, x => x)\n";
        Assert.Equal([2], Given(program).Select(d => d.Line));
        foreach (var (line, kind) in new[] { ("int n = \"a\"\nprint(n)\n", DiagnosticKind.Error), ("uint u = 1\nprint(-u)\n", DiagnosticKind.NotSupported) })
        {
            var compilation = Builder.Compile(SourceText.FromString("program.kz", $"\" a \".Trim()\n{line}"), [], toolchain.Runtime, testBuild: true);
            Assert.Null(compilation.Program);
            Assert.All(compilation.Diagnostics.Sorted, d => Assert.Equal(kind, d.Kind));
        }
    }

    [Fact]
    public void What_only_asks_is_a_part_of_what_a_pure_function_may_not_do()
    {
        // F19: a kind that is in `Asking` alone would be one that no set of the pass names
        Assert.Subset(ThrowSets.Reaching.ToHashSet(), ThrowSets.Asking.ToHashSet());
        Assert.True(ThrowSets.Asking.Count >= 15, $"only {ThrowSets.Asking.Count} kinds");
        Assert.Subset(ThrowSets.OfTheRuntime.Keys.ToHashSet(), ThrowSets.AskingTheRuntime.ToHashSet());
        Assert.NotEmpty(ThrowSets.AskingTheRuntime);
    }
}
