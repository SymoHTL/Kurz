using System.Text.RegularExpressions;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary> F19 (the rest assumed): what code that has to be <c>pure</c> may reach. A program marks each line that is to be <c>not-pure</c> with
/// <c>// !</c> and what it reaches there, which is for the reader: a test holds the id and the line (E2), so that a line with no mark is one that
/// has to pass, and <see cref="The_error_names_the_way_to_what_the_code_reaches"/> alone reads texts. Every kind of a built-in call stands in one
/// of four sets, and the table of the runtime's functions is held to the calls of <c>std/</c>.
/// </summary>
public sealed partial class PureTests
{
    // what the programs share: two functions that take a pure one, one that takes any, and classes whose instances change
    private const string Shared = """
        int Both(pure (int) => int f) => f(1) + f(2)

        void Twice(pure () => void f) {
            f()
            f()
        }

        int Apply((int) => int f, int x) => f(x)

        class Total {
            mut int count = 0

            pub void Add(int more) {
                count = count + more
            }

            pub int Count => count
        }

        class Holder(mut Total At) {
            pub Total Own() => At
        }

        int Counted(Total of, int more) {
            of.Add(more)
            return of.Count
        }

        void Greets() {
            print("hi")
        }

        int Square(int x) => x * x

        """;

    [GeneratedRegex(@"// !( |$)")]
    private static partial Regex Mark();

    private static (List<Diagnostic> Found, List<string> Lines) Read(string program, bool shared = true, params string[] grants)
    {
        var text = shared ? Shared + program : program;
        var diagnostics = new DiagnosticBag();
        var tree = Parser.Parse(SourceText.FromString("test.kz", text), diagnostics);
        Assert.Empty(diagnostics.Items);
        Checker.Check(tree, diagnostics, grants, CorpusTests.StdChecker.Value);
        return (diagnostics.Sorted.ToList(), text.ReplaceLineEndings("\n").Split('\n').ToList());
    }

    // every line with a mark has the error, and no other line has one
    private static void Holds(string program, params string[] grants)
    {
        var (found, lines) = Read(program, true, grants);
        var marked = lines.Select((l, i) => (Line: i + 1, Marked: Mark().IsMatch(l))).Where(m => m.Marked).Select(m => (ErrorIds.NotPure, m.Line));
        Assert.Equal(marked, found.Select(d => (d.Id, d.Line)));
    }

    [Theory]
    [InlineData("arithmetic", "print(Both(x => x * 2 + 7 % x))")]
    [InlineData("a captured number, and the arguments of the program", "n = args.Count\nprint(Both(x => x + n + args.Count))")]
    [InlineData("a function of the program, and one that calls itself", "int Fib(int n) => n < 2 ? n : Fib(n - 1) + Fib(n - 2)\nprint(Both(x => Square(x) + Fib(x)))")]
    [InlineData("a list it made", "print(Both(x => {\n    mut xs = [x, 2, 3]\n    xs.Add(4)\n    xs.Sort()\n    xs[0] = 7\n    return from i in xs where i > 1 sum i * x\n}))")]
    [InlineData("a map it made", "print(Both(x => {\n    mut m = Map<string, int>()\n    m[\"a\"] = x\n    m.Remove(\"b\")\n    return m.Count\n}))")]
    [InlineData("text it made", "print(Both(x => {\n    mut b = TextBuilder()\n    b.Append(\"{x}\")\n    return b.ToString().Bytes.Count\n}))")]
    [InlineData("a pattern it made, and one from outside", "word = Regex.New(\"[a-z]+\")\nprint(Both(x => Regex.New(\"a+\").IsMatch(\"caat\") && word.IsMatch(\"b\") ? x : 0))")]
    [InlineData("a hash, a parse and the parts of a text", "print(Both(x => Hex.Encode(Sha256.Hash(\"abc\".Bytes)).Bytes.Count + \"a,b\".Split(\",\").Count + (int.Parse(\"12\") else {\n    ParseError => x\n})))")]
    [InlineData("the functions of a number", "print(Both(x => int.Max(x, long.Sqrt(90L) > 9L ? 1 : 2) + int.PopCount(x) + (double.Cos(double.Round(1.25, 1)) < 1.0 ? x : 0)))")]
    [InlineData("an instance it made", "print(Both(x => {\n    mine = Total()\n    mine.Add(x)\n    return Counted(mine, 1)\n}))")]
    [InlineData("an instance in an instance it made", "print(Both(x => {\n    h = Holder(Total())\n    h.Own().Add(x)\n    h.At = Total()\n    h.At.Add(2)\n    return h.At.Count\n}))")]
    [InlineData("a value of its own behind a question mark", "data Step(int N) {\n    pub mut void Up() {\n        N = N + 1\n    }\n}\nclass Desk {\n    pub mut Step? At = Step(1)\n}\nprint(Both(x => {\n    mut Step? own = Step(x)\n    own?.Up()\n    desk = Desk()\n    desk.At?.Up()\n    return own?.N ?? 0\n}))")]
    [InlineData("a read of an instance outside", "total = Total()\ntotal.Add(1)\nprint(Both(x => total.Count + x))")]
    [InlineData("a function it wrote", "print(Both(x => {\n    f = (int y) => y + x\n    return f(2) + Apply(f, 3) + Apply(i => i * i, x)\n}))")]
    [InlineData("a function it wrote that holds a variable from outside", "many = args.Count + 3\nprint(Both(x => {\n    f = (int y) => y + many\n    return f(2) + Apply(i => i + many, x) + (from i in [x, 2] sum i * many)\n}))")]
    [InlineData("a function in an instance it made, beside an instance from outside", "class Ring(Total At, (int) => bool Test) {\n    pub int Next(int i) => Test(i) ? At.Count : 0\n}\ntotal = Total()\nprint(Both(x => {\n    r = Ring(total, i => i > 0)\n    return r.Next(x)\n}))")]
    [InlineData("what it was handed", "void Change(pure (Total) => void f, Total to) => f(to)\ntotal = Total()\nChange(x => {\n    x.Add(1)\n    Counted(x, 2)\n}, total)\nprint(total.Count)")]
    [InlineData("a crash", "Twice(() => {\n    if args.Count > 3 {\n        throw \"negative\"\n    }\n})")]
    [InlineData("a data value and its text", "data Point(int X, int Y) {\n    pub int Sum() => X + Y\n    pub mut void Move(int by1) {\n        X = X + by1\n    }\n}\nprint(Both(x => {\n    mut p = Point(x, 2)\n    p.Move(3)\n    return p.Sum() + \"{p}\".Bytes.Count\n}))")]
    [InlineData("a promise it calls", "pure int Area(int a, int b) => Square(a) * b\nprint(Both(x => Area(x, 2)))")]
    [InlineData("the bytes of a value of this build", "print(Both(x => (SameBuild.Read<int>(SameBuild.Write(x)) else { else => 0 })))")]
    [InlineData("the parts of a path", "print(Both(x => Path.GetFileName(Path.Combine(Path.GetDirectoryName(\"a/b.c\"), \"d{x}\")).Bytes.Count + Path.GetExtension(\"a.b\").Bytes.Count))")]
    [InlineData("a promise that takes a function", "pure int Fold((int) => int f, int n) => f(n) + f(n + 1)\nprint(Both(x => Fold(i => i + x, 2)))")]
    public void Code_that_reaches_nothing_outside_is_pure(string what, string program)
    {
        Assert.NotEmpty(what);
        Assert.DoesNotContain("// !", program, StringComparison.Ordinal);
        Holds(program);
    }

    [Theory]
    [InlineData("print", "Twice(() => print(\"a\")) // ! this lambda has to be pure, since `Twice` takes a pure function, and it calls `print`")]
    [InlineData("the log", "Twice(() => Log.Information(\"a\")) // ! it calls `Log.Information`")]
    [InlineData("a file", "print(Both(x => {\n    text = File.ReadAll(\"a\") else { // ! it calls `File.ReadAll`\n        IoError => return 0\n    }\n    return text.Count\n}))")]
    [InlineData("a watched folder", "print(Both(x => {\n    w = Directory.Watch(\"a\") else { // ! `Directory.Watch` reaches the disk\n        IoError => return 0\n    }\n    w.Close() else { // ! `DirectoryWatcher.Close` reaches the disk\n        IoError => return 0\n    }\n    return x\n}))")]
    [InlineData("the clock", "print(Both(x => {\n    start = instant.Now // ! it reads the clock\n    return start.Elapsed > 1s ? x : 0 // ! it reads the clock\n}))")]
    [InlineData("random bytes", "print(Both(x => {\n    id = Uuid.New() // ! it draws random bytes\n    return id == Uuid(0UL, 0UL) ? 1 : 0\n}))")]
    [InlineData("the environment", "print(Both(x => Environment.Args().Count + x)) // ! `Environment.Args`")]
    [InlineData("the processors", "print(Both(x => Environment.ProcessorCount + x)) // ! it reads `Environment.ProcessorCount`")]
    [InlineData("a signal", "print(Both(x => Environment.NextSignal().Number + x)) // ! `Environment.NextSignal`")]
    [InlineData("a key", "print(Both(x => {\n    key = Stdin.ReadKey() else { // ! it calls `Stdin.ReadKey`\n        IoError => return 0\n    }\n    return key.Char == null ? x : 0\n}))")]
    [InlineData("a terminal", "print(Both(x => Stdout.IsTerminal ? x : 0)) // ! it reads `Stdout.IsTerminal`, which the start of the program decides")]
    [InlineData("a cleared screen", "Twice(() => Stdout.ClearScreen()) // ! it calls `Stdout.ClearScreen`")]
    [InlineData("the current directory", "print(Both(x => (Environment.CurrentDirectory else { IoError => \"\" }).Bytes.Count + x)) // ! `Environment.CurrentDirectory`")]
    [InlineData("the program's path", "print(Both(x => (Environment.ProcessPath() else { IoError => \"\" }).Bytes.Count + x)) // ! `Environment.ProcessPath`")]
    [InlineData("a function that prints", "Twice(() => Greets()) // ! and `Greets` calls `print`")]
    [InlineData("a function behind two others", "void Second() => Greets()\nvoid Third() => Second()\nTwice(() => Third()) // ! and `Third` calls `Second`, which calls `Greets`, which calls `print`")]
    [InlineData("an instance outside", "total = Total()\nTwice(() => total.Add(1)) // ! `count`")]
    [InlineData("an instance outside that a function changes", "total = Total()\nprint(Both(x => Counted(total, x))) // ! `Counted`")]
    [InlineData("an instance outside behind a data value", "data Held(Total T)\ntotal = Total()\nprint(Both(x => {\n    h = Held(total)\n    h.T.Add(1) // ! `count`\n    return x\n}))")]
    [InlineData("an instance outside behind one it made", "total = Total()\nprint(Both(x => {\n    h = Holder(total)\n    h.At.Add(1) // ! `count`\n    h.Own().Add(1) // ! `count`\n    return x\n}))")]
    [InlineData("an instance outside in a list", "all = [Total(), Total()]\nTwice(() => {\n    for t in all {\n        t.Add(1) // ! `count`\n    }\n    if (from t in all sum Counted(t, 2)) > 5 { // ! `Counted`\n        return\n    }\n})")]
    [InlineData("an instance outside that it puts into what it was handed", "void Change(pure (Holder) => void f) => f(Holder(Total()))\ntotal = Total()\nChange(h => {\n    h.At = total\n    h.At.Add(1) // ! `count`\n})")]
    [InlineData("a field of an instance outside", "h = Holder(Total())\nTwice(() => {\n    h.At = Total() // ! it changes `At` of an instance that stands outside\n})")]
    [InlineData("a value of an instance outside behind a question mark", "data Step(int N) {\n    pub mut void Up() {\n        N = N + 1\n    }\n}\nclass Desk {\n    pub mut Step? At = Step(1)\n    pub mut List<int>? Ns = [1]\n    pub mut List<Step?> All = [Step(1)]\n}\ndesk = Desk()\nTwice(() => {\n    desk.At?.Up() // ! it changes `At` of an instance that stands outside\n    desk.Ns?.Add(1) // ! `Ns`\n    desk.All[0]?.Up() // ! `All`\n})")]
    [InlineData("the clock behind a question mark", "bool Late(instant? start) => Both(x => (start?.Elapsed ?? 0ms) > 1ms ? x : 0) > 1 // ! it reads the clock\nprint(Late(instant.Now))")]
    [InlineData("a property's function behind a question mark", "class Held(Total Of) {\n    pub (() => void) Handler => () => Of.Add(1)\n    pub pure void Run(Held? other) {\n        other?.Handler()\n    }\n}\nHeld? outside = Held(Total())\nTwice(() => {\n    outside?.Handler() // ! `Held.Handler` calls `Total.Add`\n})\nTwice(() => {\n    Held(Total()).Run(outside) // ! `Held.Run`\n    fresh = Held(Total())\n    fresh.Run(Held(Total()))\n})")]
    [InlineData("the lambda it hands on", "print(Both(x => Apply(i => {\n    print(i) // ! it calls `print`\n    return i\n}, x)))")]
    [InlineData("a function value from outside", "int F((int) => int g) => Both(x => g(x)) // ! it calls `g`, a function from outside that does not say `pure`\nprint(F(x => x + 1))")]
    [InlineData("a function value from outside that it hands on", "int F((int) => int g) => Both(x => Apply(g, x)) // ! `Apply`\nprint(F(x => x + 1))")]
    [InlineData("the text of a value", "class Loud(int N) {\n    pub string Text() {\n        print(\"asked\")\n        return \"{N}\"\n    }\n}\nprint(Both(x => \"{Loud(x)}\".Bytes.Count)) // ! `Loud.Text` calls `print`")]
    [InlineData("a function in an instance of a derived class", "int Tells(int i) {\n    Greets()\n    return i\n}\nclass Quiet() {\n    pub virtual int N() => 1\n}\nclass Loud((int) => int way) : Quiet() {\n    pub override int N() => way(1)\n}\ndata Kept(Quiet In)\nQuiet q = Loud(i => Tells(i))\nk = Kept(q)\nprint(Both(x => q.N() + x)) // ! `way`\nprint(Both(x => k.In.N() + x)) // ! `way`")]
    [InlineData("a constructor", "class Loud {\n    pub Loud(int n) {\n        print(n)\n    }\n    pub int N => 1\n}\nprint(Both(x => Loud(x).N)) // ! a constructor of `Loud` calls `print`")]
    [InlineData("the first value of a field", "int Asked() {\n    print(\"asked\")\n    return 1\n}\nclass D(int N) {\n    pub int M = Asked()\n}\nprint(Both(x => D(x).M + x)) // ! `Asked`")]
    [InlineData("an override", "class Quiet {\n    pub virtual int N() => 1\n}\nclass Loud : Quiet {\n    pub override int N() {\n        print(\"n\")\n        return 2\n    }\n}\nprint(Loud().N())\nq = Quiet()\nprint(Both(x => q.N() + x)) // ! `Loud.N` calls `print`")]
    [InlineData("an attempt", "print(Both(x => {\n    r = attempt { x + 1 } else { // ! it holds an `attempt`\n        Crashed => 0\n    }\n    return r\n}))")]
    public void Code_that_reaches_outside_is_not_pure_at_its_own_line(string what, string program)
    {
        Assert.NotEmpty(what);
        Assert.Contains("// !", program, StringComparison.Ordinal);
        Holds(program);
    }

    [Fact]
    public void A_message_and_a_new_actor_reach_outside_and_a_method_of_the_same_actor_is_a_function_as_any_other()
    {
        Holds("""
            actor Counter {
                mut int n = 0

                pub int Next() {
                    n = n + 1
                    return n
                }

                pub void Note() {
                    n = n + 1
                }
            }

            actor Reader {
                mut int n = 0

                int Doubled(int x) => x * 2

                pub int Reads() => Both(x => Doubled(x) + n)

                pub int Changes() => Both(x => {
                    n = n + x // ! it changes `n` of an instance that stands outside
                    return x
                })
            }

            c = spawn Counter()
            print(Both(x => c.Next() + x)) // ! it sends a message to an actor
            r = spawn Reader()
            print(r.Reads() + r.Changes())
            print(Both(x => {
                send c.Note() // ! it sends a message to an actor
                return x
            }))
            print(Both(x => {
                other = spawn Counter() // ! it starts an actor
                return other.Next() // ! it sends a message to an actor
            }))
            """);
    }

    [Fact]
    public void Raw_code_is_the_library_s_own_business_and_reaches_outside_in_a_program()
    {
        Holds("""
            print(Both(x => {
                raw { // ! it holds raw code, which nobody looks into
                    mut n = x
                    p = Ptr<int>(&n)
                    *p = 3
                }
                return x
            }))
            """, "raw");
    }

    /// <summary>
    /// F19, T33: the attribute and the default that a pass over the fields of a type of <c>std/</c> reads are constants of its declaration, and the code around them
    /// stays the program's own: a change of an instance made there reaches nothing outside, and one of an instance outside does.
    /// </summary>
    [Fact]
    public void Code_that_reads_an_attribute_or_a_default_of_a_type_of_the_library_is_followed_as_any_other()
    {
        Holds("""
            pure int Numbers<T>() {
                total = Total()
                for f in T.Fields {
                    total.Add(f.Attribute<DataIdAttribute>()?.Number ?? 0)
                }
                return total.Count
            }
            pure int Left<T>(T from) {
                total = Total()
                for f in T.Fields {
                    total.Add(f.HasDefault && f.Get(from) == f.Default ? 1 : 0)
                }
                return total.Count
            }
            void Into<T>(Total of) {
                for f in T.Fields {
                    of.Add(f.Attribute<DataIdAttribute>()?.Number ?? 0)
                }
            }
            print(Numbers<Uuid>())
            print(Left(DataIdAttribute("a")))
            kept = Total()
            Twice(() => Into<Uuid>(kept)) // ! the instance stands outside
            """);
    }

    [Fact]
    public void A_promise_is_held_where_it_is_made_and_a_caller_does_not_pay_for_it()
    {
        // the error stands in the function that says `pure`, and the lambda that calls it has none
        Holds("""
            pure int Loud(int n) {
                Greets() // ! `Loud` has to be pure, since it says so, and `Greets` calls `print`
                return n
            }

            class Base {
                pub pure virtual int N() => 1
            }

            class Derived : Base {
                pub override int N() {
                    print("n") // ! `Derived.N` has to be pure, since the method it overrides says so, and it calls `print`
                    return 2
                }
            }

            print(Both(x => Loud(x) + Derived().N()))
            """);
    }

    [Fact]
    public void A_method_of_each_kind_of_type_can_say_it()
    {
        Holds("""
            data Point(int X, int Y) {
                pub pure int Sum() => X + Y

                pub pure int Loud() {
                    print(X) // ! `Point.Loud` has to be pure, since it says so, and it calls `print`
                    return X
                }

                pub pure virtual int Name() => 1
            }

            data Point3(int Z) : Point {
                pub override int Name() {
                    print(Z) // ! `Point3.Name` has to be pure, since the method it overrides says so, and it calls `print`
                    return 3
                }
            }

            union Shape(Point, int) {
                pub pure int Size() => match this {
                    Point p => p.Sum()
                    int n => n
                }

                pub pure int Told() {
                    print("told") // ! `Shape.Told` has to be pure, since it says so, and it calls `print`
                    return 1
                }
            }

            actor Teller {
                pub int Tells(int n) => Doubled(n)

                pure int Doubled(int n) => n * 2

                pure int Kept(int n) {
                    Greets() // ! `Teller.Kept` has to be pure, since it says so, and `Greets` calls `print`
                    return n
                }

                pub int Both2() => Kept(1)
            }

            Shape s = 3
            t = spawn Teller()
            print(Point(1, 2).Sum() + Point(1, 2).Loud() + s.Size() + t.Tells(1))
            """);
    }

    [Fact]
    public void A_function_from_outside_is_found_in_a_list_a_map_a_field_and_what_a_call_gives()
    {
        Holds("""
            int Tells(int i) {
                Greets()
                return i
            }
            data Way((int) => int To)
            class Box2((int) => int To, mut List<int> Items, mut Map<string, int> Names) {
                pub mut int Kept = 0
            }
            (int) => int Make(int n) => (y => Tells(y + n))
            List<(int) => int> ways = [y => Tells(y)]
            print(Both(x => ways[0](x))) // ! outside
            names = Map<string, (int) => int>()
            print(Both(x => {
                w = names["a"]
                return w == null ? 0 : w(x) // ! outside
            }))
            way = Way(y => Tells(y))
            print(Both(x => way.To(x))) // ! outside
            b = Box2(y => Tells(y), [1], Map<string, int>())
            print(Both(x => b.To(x))) // ! outside
            print(Both(x => Make(1)(x))) // ! print
            print(Both(x => {
                b.Items.Add(x) // ! changes
                b.Items[0] = x // ! changes
                b.Names["a"] = x // ! changes
                b.Kept = b.Kept + x // ! changes
                return x
            }))
            print(Both(x => {
                mut own = b.Items
                own.Add(x)
                return own.Count
            }))
            """);
    }

    [Fact]
    public void A_change_is_found_through_a_call_that_calls_itself_an_instance_it_is_put_into_and_each_way_to_choose_one()
    {
        Holds("""
            void Rec(Total t, int n) {
                if n > 0 {
                    Rec(t, n - 1)
                } else {
                    t.Add(1)
                }
            }
            void Put(Holder h, Total t) {
                h.At = t
            }
            Total Or(Total? a, Total b) => a ?? b
            data Pair(Total A, Total B)
            total = Total()
            Total? some = total
            pair = Pair(total, total)
            print(Both(x => {
                Rec(Total(), 3)
                Rec(total, 3) // ! `Rec`
                return x
            }))
            print(Both(x => {
                h = Holder(Total())
                Put(h, total)
                h.At.Add(1) // ! changes
                return x
            }))
            print(Both(x => {
                mine = [total]
                mine[0].Add(1) // ! changes
                Or(null, total).Add(1) // ! changes
                (x > 1 ? total : Total()).Add(1) // ! changes
                p = pair with { A = Total() }
                p.B.Add(1) // ! changes
                if some != null {
                    some.Add(1) // ! changes
                }
                return x
            }))
            print(Both(x => Apply(i => {
                total.Add(i) // ! changes
                return i
            }, x)))
            """);
    }

    [Fact]
    public void A_text_that_code_of_the_program_makes_is_found_in_a_list_a_join_and_a_builder_and_a_static_field_is_read_freely()
    {
        Holds("""
            class Loud(int N) {
                pub string Text() {
                    print("asked")
                    return "{N}"
                }
            }
            class Numbers {

                pub static int Fixed = 3
            }
            loud = Loud(1)
            print(Both(x => "{[loud]}".Bytes.Count)) // ! print
            print(Both(x => string.Join(",", [loud]).Bytes.Count)) // ! print
            print(Both(x => {
                mut t = TextBuilder()
                t.Append(loud) // ! print
                return x
            }))
            print(Both(x => {
                return Numbers.Fixed + x
            }))
            """);
    }

    [Fact]
    public void An_instance_is_told_from_another_through_a_mut_parameter_and_a_result()
    {
        Holds("""
            Total Pick(Total a, Total b, bool first) => first ? a : b

            void Swap(mut Total a, Total b) {
                a = b
            }

            total = Total()
            print(Both(x => {
                mine = Total()
                Pick(mine, Total(), true).Add(1)
                Pick(mine, total, true).Add(1) // ! `count`
                return mine.Count
            }))
            print(Both(x => {
                mut mine = Total()
                mine.Add(1)
                Swap(mut mine, Total())
                return mine.Count
            }))
            print(Both(x => {
                mut mine = Total()
                Swap(mut mine, total)
                mine.Add(1) // ! `count`
                return mine.Count
            }))
            """);
    }

    [Fact]
    public void A_promise_does_not_cover_a_change_of_what_the_function_was_handed()
    {
        Holds("""
            class C {
                mut int n = 0
                pub pure int Next() {
                    n = n + 1
                    return n
                }
            }

            pure int Adds(Total t) {
                t.Add(1)
                return t.Count
            }

            pure int Third(Total t) => Adds(t)

            c = C()
            total = Total()
            print(Both(x => c.Next() + x)) // ! `n`
            print(Both(x => Adds(total) + x)) // ! `count`
            print(Both(x => Third(total) + x)) // ! `count`
            print(Both(x => C().Next() + Third(Total()) + x))
            """);
    }

    // an actor that keeps the count of a class's method, as a store keeps a table's rows, and the class whose methods are vouched for
    private const string Vouched = """
        actor Kept {
            mut int n = 0

            pub int Next(int by1) {
                n = n + by1
                return n
            }
        }

        class Tally(Kept In) {
            pub vouch pure int Next(int by1) => In.Next(by1)

            pub vouch pure int Read() => In.Next(0)

            pub int Bare() => In.Next(0)
        }

        class Tx(Tally Of) {
            pub int Twice() => Of.Next(1) + Of.Next(1)
        }

        data Pair(Kept At, int N) {
            pub Tally Made() => Tally(At)
        }

        void Write(pure (Tx) => int f, Tx tx) {
            print(f(tx))
        }

        """;

    [Fact]
    public void A_promise_that_is_vouched_for_reaches_nothing_outside_and_changes_what_it_is_called_on()
    {
        // a block may call it on what it was handed or made, at any depth, and on nothing from outside, a call that only reads among them
        Holds(Vouched + """
            to = Tx(Tally(spawn Kept()))
            other = Tally(spawn Kept())
            Write(t => t.Of.Next(1) + t.Of.Read() + t.Twice(), to)
            Write(t => t.Of.Bare(), to) // ! and `Tally.Bare` sends a message to an actor
            Write(t => other.Next(1), to) // ! and `Tally.Next` says `vouch pure`, which counts as a change of what it is called on and of what that reaches, and some of it stands outside
            Write(t => other.Read(), to) // ! and `Tally.Read` says `vouch pure`
            Write(t => to.Twice(), to) // ! and `Tx.Twice` calls `Tally.Next`, which says `vouch pure`
            // an instance that the block makes around an actor from outside, held by itself, in a list and in a value
            kept = spawn Kept()
            all = [kept]
            pair = Pair(kept, 1)
            Write(t => Tally(kept).Next(1), to) // ! and `Tally.Next` says `vouch pure`
            Write(t => Tally(all[0]).Next(1), to) // ! and `Tally.Next` says `vouch pure`
            Write(t => pair.Made().Next(1), to) // ! and `Tally.Next` says `vouch pure`
            Write(t => pair.N + all.Count, to)
            """, "raw");
    }

    [Fact]
    public void A_function_that_is_vouched_for_is_held_to_nothing_and_what_it_is_handed_is_looked_into()
    {
        // its own code prints; the lambda it is handed is the caller's, and an instance that it changes is seen as in any function, one from
        // outside among them and not one that the code made
        Holds("""
            vouch pure int Told(int n) {
                print(n)
                return n
            }

            vouch pure int Calls((int) => int f, int n) {
                Greets()
                return f(n)
            }

            pure int Uses(int n) => Told(n) + Calls(i => i * 2, n)

            vouch pure int Fills(Total of, int n) {
                of.Add(n)
                return of.Count
            }

            outside = Total()
            print(Both(x => Fills(outside, x))) // ! `Fills` changes it
            print(Both(x => Fills(Total(), x)))
            print(Both(x => Told(x) + Calls(i => i + x, x) + Uses(x)))
            print(Both(x => Calls(i => {
                print(i) // ! it calls `print`
                return i
            }, x)))
            """, "raw");
    }

    [Fact]
    public void An_override_is_held_to_the_word_unless_it_is_vouched_for_itself()
    {
        Holds("""
            class Base {
                pub vouch pure virtual int N() {
                    print("n")
                    return 1
                }
            }

            class Held : Base {
                pub override int N() {
                    print("n") // ! `Held.N` has to be pure, since the method it overrides says so, and it calls `print`
                    return 2
                }
            }

            class Free : Base {
                pub vouch pure override int N() {
                    print("n")
                    return 3
                }
            }

            print(Both(x => Free().N() + Held().N() + x))
            """, "raw");
    }

    [Fact]
    public void A_method_of_each_kind_of_type_can_be_vouched_for()
    {
        Holds("""
            data Point(int X, int Y) {
                pub vouch pure int Loud() {
                    print(X)
                    return X
                }
            }

            data Pair<T>(T A, Total In) {
                pub vouch pure int Loud(int n) {
                    Greets()
                    return n
                }
            }

            class Box<T>(T A) {
                pub vouch pure int Size => Told(1)

                int Told(int n) {
                    Greets()
                    return n
                }
            }

            union Shape(Point, int) {
                pub vouch pure int Loud() {
                    print("a")
                    return 1
                }
            }

            total = Total()
            pair = Pair(1, total)
            box = Box("a")
            Shape shape = Point(1, 2)
            print(Both(x => Point(x, 2).Loud() + Pair("a", Total()).Loud(x) + Box(x).Size + shape.Loud()))
            print(Both(x => box.Size + x)) // ! `Box.Size` says `vouch pure`
            print(Both(x => pair.Loud(x))) // ! `vouch pure`
            """, "raw");
    }

    [Fact]
    public void The_word_vouch_before_pure_needs_the_grant_raw_at_each_declaration()
    {
        const string Program = """
            vouch pure int F(int n) => n

            class C {
                pub vouch pure int M() => 1
            }

            class G<T>(T A) {
                pub vouch pure int M() => 1
            }

            data D(int N) {
                pub vouch pure int M() => N
            }

            data E<T>(T A) {
                pub vouch pure int M() => 1
            }

            actor A {
                pub vouch pure int M() => 1
            }

            print(F(1) + C().M() + G(1).M() + G("a").M() + D(1).M() + E(1).M() + E("a").M())
            """;
        var (found, lines) = Read(Program, shared: false);
        Assert.Equal(lines.Select((l, i) => (Line: i + 1, Text: l)).Where(l => l.Text.Contains("vouch pure", StringComparison.Ordinal)).Select(l => (ErrorIds.RawNotAllowed, l.Line)), found.Select(d => (d.Id, d.Line)));
        Assert.Empty(Read(Program, shared: false, "raw").Found);
    }

    [Fact]
    public void The_word_vouch_is_one_of_a_declaration_before_pure_alone()
    {
        // a type of that name, a call, a sum, and the word before a call that waits (U58), before a variable named `pure` too
        var (found, _) = Read("""
            data vouch(int N)

            actor Node {
                pub int Size() => 1
            }

            vouch Make(int n) => vouch(n)

            pub vouch pure vouch Made(int n) => vouch(n)

            int Of(Node pure) => vouch pure.Size()

            vouch one = Make(1)
            print(one.N + Made(2).N + Of(spawn Node()))
            """, shared: false, "raw");
        Assert.Empty(found.Where(d => d.Id != LintIds.VouchUnneeded).Select(d => d.Message)); // the call is on no loop (U59)
        // a variable named `pure` of a type named `vouch`
        Assert.Empty(Read("data vouch(int N)\n\nvouch pure = vouch(1)\nprint(pure.N)\n", shared: false).Found.Select(d => d.Message));
    }

    [Fact]
    public void A_static_method_a_generic_type_and_a_union_are_looked_into()
    {
        Holds("""
            class S {
                pub static int Told(int n) {
                    print(n)
                    return n
                }
            }

            data Box<T>(T Item) {
                pub int Told() {
                    print("box")
                    return 1
                }

                pub T Own() => Item
            }

            class Keep<T>(mut T At) {
                pub void Put(T n) {
                    At = n
                }

                pub T Got() => At
            }

            data P(int N) {
                pub string Text() {
                    print("text")
                    return "p"
                }
            }

            union Either(Total, int) {
                pub int Up() => match this {
                    Total t => Counted(t, 1)
                    int n => n
                }
            }

            keep = Keep<int>(1)
            Either outside = Total()
            print(Both(x => S.Told(x))) // ! `S.Told` calls `print`
            print(Both(x => Box(x).Told())) // ! calls `print`
            print(Both(x => "{P(x)}".Bytes.Count)) // ! `P.Text` calls `print`
            print(Both(x => outside.Up() + x)) // ! `count`
            print(Both(x => {
                keep.Put(x) // ! `At`
                return keep.Got()
            }))
            print(Both(x => {
                mine = Keep<int>(1)
                mine.Put(x)
                Either own = Total()
                return mine.Got() + own.Up() + Box(x).Own()
            }))
            """);
    }

    [Fact]
    public void A_list_and_a_map_in_an_instance_outside_are_its_places_and_a_copy_of_one_is_none()
    {
        Holds("""
            class Many {
                pub mut List<int> Xs = [1, 2]
                pub mut Map<string, int> M = Map<string, int>()
                pub mut Total? T = null
            }

            many = Many()
            totals = [[Total()], [Total()]]
            Twice(() => {
                many.Xs[0] = 3 // ! `Xs`
                many.Xs.Add(3) // ! `Xs`
                many.M["a"] = 3 // ! `M`
                many.T?.Add(1) // ! `count`
                totals[0][0].Add(1) // ! `count`
            })
            Twice(() => {
                mine = Many()
                mine.Xs[0] = 3
                mine.M["a"] = 3
                mine.T = Total()
                mine.T?.Add(1)
                mut xs = many.Xs
                xs.Add(1)
                xs[0] = 9
            })
            """);
    }

    [Fact]
    public void A_wait_and_a_block_with_a_limit_reach_outside()
    {
        Holds("""
            int Slow() {
                Environment.Sleep(1ms)
                return 1
            }

            int Checked(int n) requires Slow() > 0 => n

            print(Both(x => Slow() + x)) // ! `Slow` calls `Environment.Sleep`
            print(Both(x => Checked(x))) // ! `Checked` calls `Slow`
            print(Both(x => {
                mut n = 0
                within 1s { // ! `within`
                    n = Square(x)
                }
                return n
            }))
            print(Both(x => {
                parallel { // ! `parallel`
                    a = Square(x)
                    b = Square(2)
                }
                return a + b
            }))
            """);
    }

    [Fact]
    public void What_runs_with_no_call_written_there_an_actor_behind_an_interface_and_the_forms_that_wait_count()
    {
        Holds("""
            int Asked(int n) {
                print(n)
                return n
            }

            int After(int n) ensures Asked(result) > 0 => n

            interface Priced {
                int Price(int n)
            }

            actor Desk : Priced {
                pub int Price(int n) => n
            }

            class Plain : Priced {
                pub int Price(int n) => n * 2
            }

            cache squares<int, int> for 60s max 10
            Priced plain = Plain()
            print((spawn Desk()).Price(1))
            print(Both(x => After(x))) // ! `After` calls `Asked`, which calls `print`
            print(Both(x => plain.Price(x))) // ! it can send a message to an actor
            print(Both(x => cached squares[x] { Square(x) })) // ! it uses the cache `squares`
            print(Both(x => {
                retry 2 as k { // ! it holds a `retry`, which waits between its runs
                    Square(k)
                } else {
                    Square(1)
                }
                return x
            }))
            """);

        // `every` starts a job in the top-level code alone, so that a lambda with one has a second error
        var (found, lines) = Read("Twice(() => {\n    every 1h {\n        Greets()\n    }\n})");
        Assert.Equal([(ErrorIds.NotPure, "    every 1h {"), ("", "    every 1h {")], found.Select(d => (d.Id, lines[d.Line - 1])));
    }

    [Fact]
    public void The_network_and_another_program_are_outside()
    {
        Holds("""
            print(Both(x => {
                TcpStream.Connect("localhost:1") else { // ! it calls `TcpStream.Connect`
                    IoError => return 0
                }
                return x
            }))
            print(Both(x => {
                Command.New("ls").Output() else { // ! it calls `Output`
                    ExitError => return 1
                    IoError => return 0
                }
                return x
            }))
            """);
    }

    [Fact]
    public void A_pure_function_fits_one_without_the_word_and_never_the_other_way_round()
    {
        var (found, lines) = Read("""
            int Goes(pure (int) => int f) => Apply(f, 1)

            int Not((int) => int f) => Both(f)

            print(Goes(x => x) + Not(x => x))
            """);
        var error = Assert.Single(found);
        Assert.Equal((ErrorIds.TypeMismatch, "int Not((int) => int f) => Both(f)"), (error.Id, lines[error.Line - 1]));
    }

    /// <summary>
    /// A <c>pure</c> function can change what it is handed, and one that goes where a plain one is wanted still can: it is called there by the
    /// code itself, by a function that it is passed to, by a built-in call, out of a field and out of what a call gave.
    /// </summary>
    [Fact]
    public void A_pure_function_in_the_place_of_a_plain_one_can_still_change_what_it_is_handed()
    {
        Holds("""
            class Kept((Total) => int Test) {
                pub int Of(Total t) => Test(t)
            }

            int Run((Total) => int f, Total to) => f(to)

            int Behind((Total) => int f, Total to) => Run(f, to)

            pure (Total) => int Made() => t => {
                t.Add(1)
                return t.Count
            }

            total = Total()
            all = [total]
            print(Both(x => {
                pure (Total) => int grow = t => {
                    t.Add(x)
                    return t.Count
                }
                (Total) => int plain = grow
                a = plain(total) // ! `plain` is `grow`
                b = Run(grow, total) // ! `Run` calls the one with the other
                c = Behind(plain, total) // ! and so does what it calls
                mut own = all
                own.SortBy(plain) // ! as a built-in call does
                e = Kept(grow).Of(total) // ! out of a field
                (Total) => int made = Made()
                f = made(total) // ! out of what a call gave
                return a + b + c + own.Count + e + f
            }))

            // an instance that the code made can be changed by either, and a function that is none of the pure ones only reads
            print(Both(x => {
                pure (Total) => int grow = t => {
                    t.Add(x)
                    return t.Count
                }
                (Total) => int plain = grow
                mine = Total()
                mut own = [Total()]
                own.SortBy(plain)
                return plain(mine) + Run(grow, mine) + Behind(plain, mine) + own.Count + Kept(grow).Of(mine)
            }))
            print(Both(x => {
                read = (Total t) => t.Count + x
                mut own = all
                own.SortBy(read)
                return read(total) + Run(read, total) + Behind(read, total) + own.Count + Kept(read).Of(total)
            }))
            """);
    }

    /// <summary>A lambda that leaves the code is called by whoever has it, whether the code gives it by a <c>return</c> or is an expression.</summary>
    [Theory]
    [InlineData("a block", "{\n    return (Total t) => {\n        t.Add(i) // !\n        return t.Count\n    }\n}")]
    [InlineData("an expression", "(Total t) => {\n    t.Add(i) // !\n    return t.Count\n}")]
    [InlineData("a read, in a block", "{\n    return (Total t) => t.Count + i\n}")]
    [InlineData("a read, in an expression", "(Total t) => t.Count + i")]
    public void A_lambda_that_a_pure_lambda_gives_is_read_the_same_in_both_forms_of_a_body(string what, string body)
    {
        Assert.NotEmpty(what);
        Holds($"pure (int) => (Total) => int adding = (int i) => {body}\nadder = adding(1)\nprint(adder(Total()))");
    }

    /// <summary>
    /// F19: with the word on the type of what a <c>pure</c> function gives, that one can change what it is handed, and the call of it is held to the word.
    /// </summary>
    [Theory]
    [InlineData("a block", "{\n    return (Total t) => {\n        t.Add(i)\n        return t.Count\n    }\n}")]
    [InlineData("an expression", "(Total t) => {\n    t.Add(i)\n    return t.Count\n}")]
    public void A_pure_lambda_gives_one_that_changes_what_it_is_handed_where_the_type_says_pure(string what, string body)
    {
        Assert.NotEmpty(what);
        Holds($"""
            pure (int) => pure (Total) => int adding = (int i) => {body}
            total = Total()
            print(adding(1)(total))
            print(Both(x => adding(x)(Total())))
            print(Both(x => adding(x)(total))) // ! the call hands it an instance that stands outside
            """);
    }

    /// <summary>
    /// F19: a function from outside can keep what it holds in an instance that it is handed, where a field of that one can hold it, and in no other.
    /// </summary>
    [Fact]
    public void An_instance_that_can_keep_nothing_stays_the_code_s_own_after_a_call_of_a_function_from_outside()
    {
        Holds("""
            class Plain(mut int N)

            class Wide(int n, mut Total At) : Plain(n)

            class Bare {
                pub mut int N = 0
            }

            total = Total()
            pure (Bare) => int counts = b => {
                b.N = b.N + 1
                return b.N
            }
            pure (Holder) => int fills = h => {
                h.At = total
                return 1
            }
            pure (Plain) => int widens = p => {
                p.N = 1
                return p.N
            }
            print(Both(x => {
                mine = Bare()
                return counts(mine) + counts(mine)
            }))
            print(Both(x => {
                h = Holder(Total())
                n = fills(h) // ! read as one that has it already, as in a loop
                h.At.Add(1) // ! `fills` can have put one from outside there
                return n
            }))
            print(Both(x => {
                p = Plain(1)
                return widens(p) + widens(p) // ! a `Wide` is a `Plain`, and its field can hold one
            }))
            """);
    }

    /// <summary>A call that sends a message is the one node that does, and none of those around it.</summary>
    [Fact]
    public void A_message_behind_an_interface_has_its_error_at_the_call_alone()
    {
        Holds("""
            interface Reads {
                int Get()
            }

            actor Counter : Reads {
                mut int n = 0

                pub int Get() {
                    n = n + 1
                    return n
                }
            }

            int Use(int a, int b) => a + b

            pure int F(Reads from) => Use(
                1,
                from.Get()) // ! a message

            print(F(spawn Counter()))
            """);
    }

    /// <summary>
    /// F19, T33: a value whose field has the type of another type's field holds what that one says, and neither an instance nor a function
    /// where it is a number. Issue 39 has the program that was refused.
    /// </summary>
    [Fact]
    public void A_field_of_the_type_of_a_field_holds_what_the_type_argument_gives_it()
    {
        Holds("""
            data KeyAttribute : Attribute
            data User([Key] int Id, string Name)
            data Summed([Key] Total Of)
            data Names<V>(V.FieldType<KeyAttribute> Key)

            class Asks(Names<User> Of) {
                pub vouch pure int N() => Of.Key
            }

            class AsksSummed(Names<Summed> Of) {
                pub vouch pure int N() => Of.Key.Count
            }

            number = Names<User>(3)
            print(Both(x => Asks(number).N() + x))

            total = Names<Summed>(Total())
            print(Both(x => AsksSummed(total).N() + x)) // ! `N` counts as a change of what it is called on and of what that reaches
            print(Both(x => AsksSummed(Names<Summed>(Total())).N() + x))
            """, "raw");
    }

    /// <summary>F19: the text names the calls on the way to what the code reaches, in their order; its other words are free (E2).</summary>
    [Theory]
    [InlineData("Twice(() => print(\"a\"))", "Twice", "print")]
    [InlineData("pure int F(int x) {\n    print(x)\n    return x\n}\nprint(F(1))", "F", "print")]
    [InlineData("void Second() => Greets()\nvoid Third() => Second()\nTwice(() => Third())", "Twice", "Third", "Second", "Greets", "print")]
    [InlineData("total = Total()\nprint(Both(x => Counted(total, x)))", "Both", "Counted", "Total.Add", "count")]
    [InlineData("int F((int) => int g) => Both(x => g(x))\nprint(F(x => x + 1))", "Both", "g", "pure")]
    public void The_error_names_the_way_to_what_the_code_reaches(string program, params string[] names)
    {
        var error = Assert.Single(Read(program).Found);
        Assert.Equal(ErrorIds.NotPure, error.Id);
        var at = 0;
        Assert.All(names, name =>
        {
            at = error.Message.IndexOf($"`{name}`", at, StringComparison.Ordinal);
            Assert.True(at >= 0, $"no `{name}`, or not behind the one before it: {error.Message}");
            at++;
        });
    }

    /// <summary>F19, S9: a connection is read by the calls of a file, and pure code calls neither.</summary>
    [Fact]
    public void A_read_of_a_connection_is_refused_in_pure_code()
    {
        Holds("""
            pure int F(TcpStream from) {
                HttpRequest.Read(from) else { // !
                    IoError => return 1
                    HttpError => return 2
                }
                return 0
            }
            """);
    }

    [Fact]
    public void The_word_is_a_name_everywhere_but_before_a_function_and_its_type()
    {
        var (found, _) = Read("""
            data pure(int N)

            pure Make(int n) => pure(n)

            // a function whose result is that type and which has type parameters, beside a promise whose result has type arguments
            pure Made<T>(T x, List<List<T>> all) => pure(all.Count)

            pure List<List<int>> Lists(int n) => [[n]]

            int Of(pure p) => p.N

            pure one = Make(1)
            print(Of(one) + Made(1, Lists(2)).N)
            """, shared: false);
        Assert.Empty(found.Select(d => d.Message));
        Assert.Empty(Read("mut pure = 3\npure = pure + 1\nprint(pure)", shared: false).Found.Select(d => d.Message));
        Assert.Empty(Read("bool pure(int n) => n > 1\nint F(int n) requires n > 0 && pure(n) => n\nint G(int n) requires !pure(n) => n\nprint(F(2) + G(1))", shared: false).Found.Select(d => d.Message));
    }

    [Theory]
    [InlineData("pure int x = 3")]
    [InlineData("class C {\n    pure int n = 3\n}")]
    [InlineData("class C {\n    pure C(int n) {\n    }\n}")]
    [InlineData("pure class C {\n}")]
    [InlineData("pure data D(int N)")]
    [InlineData("pure actor A {\n}")]
    [InlineData("pure union U(int, string)")]
    [InlineData("vouch pure int x = 3")]
    [InlineData("class C {\n    vouch pure C(int n) {\n    }\n}")]
    [InlineData("vouch pure class C {\n}")]
    [InlineData("vouch pure pure int F() => 1", "`vouch`")] // the second `pure` is read as a type, before which the first one is no promise
    [InlineData("vouch pure vouch pure int F() => 1", "`vouch`")]
    public void The_word_before_another_declaration_is_syntax(string program, string named = "`pure`")
    {
        var diagnostics = new DiagnosticBag();
        Parser.Parse(SourceText.FromString("test.kz", program), diagnostics);
        var error = Assert.Single(diagnostics.Items);
        Assert.Equal(ErrorIds.Syntax, error.Id);
        Assert.Contains(named, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Each_kind_of_a_call_stands_in_one_of_the_four_sets()
    {
        // a kind added without a decision would count as one that reaches nothing
        IReadOnlySet<CallKind>[] sets = [ThrowSets.Reaching, ThrowSets.Changing, ThrowSets.Trusted, ThrowSets.Calculating];
        Assert.All(sets, s => Assert.True(s.Count >= 8, $"only {s.Count} kinds in a set"));
        Assert.DoesNotContain(Enum.GetValues<CallKind>(), k => sets.Count(s => s.Contains(k)) != 1);
    }

    [Fact]
    public void The_table_of_the_runtime_names_each_function_that_the_library_calls()
    {
        // a call of a function without a line there would count as one that reaches outside, and an instance made through it as no pure code
        var folder = Path.Combine(CorpusTests.Root, "std");
        var called = Directory.EnumerateFiles(folder, "*.kz", SearchOption.AllDirectories)
            .SelectMany(f => RuntimeCall().Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value)).ToHashSet();
        Assert.True(called.Count >= 5, $"only {called.Count} functions found");
        Assert.Equal(called.Order(StringComparer.Ordinal), ThrowSets.OfTheRuntime.Keys.Order(StringComparer.Ordinal));
    }

    [GeneratedRegex(@"\bsys\.([A-Z]\w*)")]
    private static partial Regex RuntimeCall();
}
