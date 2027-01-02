using System.Reflection;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary> The help line under an error (N2, N9, T39, V10; section 4 of the record): one program a row, with the line under each of
/// its errors, or null for an error without one. The rows hold for both compilers: this one is held to them here, and stage 1 by <see
/// cref="SelfHostTests"/>, since no case of the corpus names a help line (E2).
/// </summary>
public sealed class HelpLineTests
{
    private const string Check = "check it with `!= null`, or give a value for null with `??`";

    private const string Count = "read its count with a member: `.TotalMilliseconds` or another unit's, a `double`";

    private const string Bag = """
        class Bag(mut List<int>? Items, mut Map<string, List<int>> M) {
            pub int Size => 3

            pub int Off(int m) {
                Items = null
                return m
            }
        }

        class Note {
            pub string Text() => "n"
        }

        class Low(weak Note? Up)
        data Far(Bag? B)

        List<int> All(Bag b) {
            b.Items = null
            return [1]
        }

        int Drop(Bag b, int m = 0) {
            b.Items = null
            return 5 + m
        }

        int Named(Bag b, string s, char k = 'a') => 1

        int Wait(Bag b, duration d) => 1

        int Maybe(Bag b, int? m) => 1

        int Two() => 2

        T Same<T>(T x) => x

        c = Bag([1], Map<string, List<int>>())
        n = 3
        xs = [1, 2, 3]
        note = Note()
        bags = [c]
        low = Low(note)
        mut many = 1
        cache kept<int, int> for 1h
        print(n + xs.Count + bags.Count + many)
        print(low.Up == null)
        print(note)

        """;

    private const string Seats = """
        data Seat(int N) {
            pub mut void Up(int n) {
                N = N + n
            }
        }
        class Hall(mut List<Seat>? Seats)

        int Clear(Hall h) {
            h.Seats = null
            return 0
        }

        hall = Hall([Seat(1)])

        """;

    private const string Desks = """
        data Seat(int N) {
            pub mut void Up(int n) {
                N = N + n
            }
        }
        data Row(Seat? Left, List<int>? Ns)
        class Desk(mut List<Row> All, mut Row One, mut Row? Two)

        int Emptied(Desk d) {
            d.All[0] = Row(null, null)
            d.One = Row(null, null)
            d.Two = null
            return 0
        }

        desk = Desk([Row(Seat(1), [1])], Row(Seat(2), [2]), Row(Seat(3), [3]))

        """;

    private const string Way = """
        data In(List<int> Xs, Map<int, int> M)
        data Mid(In? I)

        int Clear(mut Mid m) {
            m.I = null
            return 1
        }

        mut Mid mid = Mid(In([1], Map<int, int>()))

        """;

    private const string Boxes = """
        data In(List<int>? Items)
        data Out(In I)
        class Tray(mut List<int> Plain)
        class Shelf(mut List<int> Plain, mut Tray? Inner)
        class Box(mut Shelf? Next)

        int Drop(Box b) {
            b.Next = null
            return 5
        }

        int Empty(mut Out o) {
            o.I.Items = null
            return 2
        }

        box = Box(Shelf([1], Tray([1])))
        mut Out held = Out(In([1]))
        print(held.I.Items == null)
        print(box.Next == null)

        """;

    private const string Kept = """
        class Own(mut List<int>? Items)
        class Pet(weak Own? Keeper)

        int Drop(Own o) {
            o.Items = null
            return 1
        }

        own = Own([1])
        pet = Pet(own)
        xs = [1]
        print(own.Items == null)

        """;

    private const string Point = """
        data P(int V) {
            pub mut int Up(int n) {
                V = V + n
                return V
            }

            pub mut int In(int n, mut P? x) {
                x = null
                return n
            }
        }

        int Cleared(mut P? x) {
            x = null
            return 1
        }

        mut P? one = P(1)

        """;

    private const string Nodes = """
        class Leaf(mut List<int>? Xs)
        class Node(mut Leaf? Next)

        int Drop(Leaf l) {
            l.Xs = null
            return 1
        }

        leaf = Leaf([1])
        node = Node(leaf)
        print(node.Next == null)

        """;

    private const string Deep = """
        class In(mut List<int>? Xs)
        class Mid(mut In? G)
        class Top(mut Mid? F)

        int Drop(Top top) {
            top.F = null
            return 1
        }

        t = Top(Mid(In([1])))
        print(t.F == null)

        """;

    /// <summary>A keyword with a change in its template, whose argument is <paramref name="argument"/>.</summary>
    private static string Push(string argument) => $"keyword push <Bag b> count <int n> {{\n    if b.Items != null {{\n        b.Items.Add({argument})\n    }}\n    print(n)\n}}\n";

    /// <summary>What a call is written as in the arguments of <c>c.Items.Add</c>, and what the help line names, the call or "a call in this line".</summary>
    private static readonly (string Written, string Named)[] Calls =
    [
        ("Drop(c)", "`Drop(c)`"),
        ("Drop(c,1+2)", "`Drop(c, 1 + 2)`"),
        ("Drop(c,\n        2)", "`Drop(c, 2)`"),
        ("Drop(c, (1 + n) * 2)", "`Drop(c, (1 + n) * 2)`"),
        ("Drop((c), n - (2 - 1))", "`Drop((c), n - (2 - 1))`"),
        ("Drop(c, 0xFf)", "`Drop(c, 0xFf)`"),
        ("Drop(c, 0b101)", "`Drop(c, 0b101)`"),
        ("Drop(c, 1_000)", "`Drop(c, 1000)`"),
        ("Drop(b: c, m: -1)", "`Drop(b: c, m: -1)`"),
        ("Drop(c, n >> 1 | ~n)", "`Drop(c, n >> 1 | ~n)`"),
        ("Drop(c, xs[n - 1])", "`Drop(c, xs[n - 1])`"),
        ("Drop(c, xs.Count)", "`Drop(c, xs.Count)`"),
        ("Drop(c, Two())", "`Drop(c, Two())`"),
        ("Named(c, \"x y\", 'b')", "`Named(c, \"x y\", 'b')`"),
        ("Wait(c, 1.5s)", "`Wait(c, 1.5s)`"),
        ("c.Off(1)", "`c.Off(1)`"),
        ("1 + (Drop(c)) * 2", "`Drop(c)`"),
        ("Drop(c) + Two()", "`Two()`"),
        ("\"{Drop(c)}\".Bytes.Count", "`Drop(c)`"),
        ("Drop((c)) + Drop(c)", "`Drop(c)`"),
        ("Drop(c) + Drop((c))", "`Drop((c))`"),
        ("Drop(c, 0x1) + Drop(c, 1)", "`Drop(c, 1)`"),
        ("\"{Drop(c, 1)}{Drop(c, 0x1)}\".Bytes.Count", "`Drop(c, 0x1)`"),
        ("Bag(xs, c.M).M.Count", "`Bag(xs, c.M)`"),
        ("xs.Contains(Drop(c)) ? 1 : 2", "`Drop(c)`"),
        ("bags.Contains(c) ? 1 : 2", "`bags.Contains(c)`"),
        ("xs.Contains(bags.Contains(c) ? 1 : 2) ? 1 : 2", "`bags.Contains(c)`"),
        ("Drop(c) + (low.Up != null && xs.Contains(1) ? 1 : 2)", "`Drop(c)`"),
        ("Drop(c) + (xs.Contains(1) ? 1 : 2)", "`Drop(c)`"),
        ("cached kept[1] { Drop(c) }", "`Drop(c)`"),
        ("loop {\n        for x in All(c) {\n            print(x)\n        }\n        break 1\n    }", "`All(c)`"),
        ("Drop(c) + (loop {\n        if low.Up != null {\n            many = 2\n        }\n        break many\n    })", "`Drop(c)`"),
        ("Drop(c, n > 2 ? 1 : 2)", "`Drop(c, n > 2 ? 1 : 2)`"),
        ("Drop(c, xs.Count - 1)", "`Drop(c, xs.Count - 1)`"),
        ("Drop(c, Same<int>(1))", "a call in this line"),
        ("Named(c, \"x\\ny\")", "a call in this line"),
        ("Named(c, \"{n}\")", "`Named(c, \"{n}\")`"),
        ("Maybe(c, null)", "`Maybe(c, null)`"),
        ("\"{note}\".Bytes.Count", "a call in this line"),
        ("c.Size", "a call in this line"),
    ];

    /// <summary>Calls of C#'s names on a list or a view, in the program <see cref="Listed"/>, with the query in the help line, beside the rows of the checker's own test.</summary>
    private static readonly (string Call, string Query)[] Asked =
    [
        ("print(xs.Take((k + 1)))", "from x in xs take k + 1"),
        ("print(xs.Skip(1_000))", "from x in xs skip 1000"),
        ("print(xs.LastOrDefault(x => x > 0x1))", "from x in xs where x > 0x1 last"),
        ("print(xs.GroupBy(x => x % 2))", "from x in xs group by x % 2 select ..."),
        ("print(xs.OrderByDescending(predicate: x => (x)))", "from x in xs order by (x) descending"),
        ("print(xs.Parallel().Distinct())", "from x in xs.Parallel() distinct"),
        ("print(xs.Count<int>(x => x > 1))", "from x in xs where x > 1 count"),
        ("print(xs.Parallel().Count())", "from x in xs.Parallel() count"),
        ("print(octets.Any())", "from x in octets any"),
        ("print(\"ab\".Chars.Any())", "from x in \"ab\".Chars any"),
        // the function: a value called on the row, a lambda in its names, and what no help line writes
        ("print(xs.Where((f)))", "from x in xs where f(x)"),
        ("print(xs.Where(s.All(n: 1)))", "from x in xs where s.All(n: 1)(x)"),
        ("print(xs.Where(Same<int>(1)))", "from x in xs where ...(x)"),
        ("print(xs.Where(true))", "from x in xs where ..."),
        ("print(xs.Select(x => y => x + y))", "from x in xs select (y) => x + y"),
        ("print(xs.Select(x => { return x }))", "from x in xs select ..."),
        ("print(xs.Select(x => [x]))", "from x in xs select ..."),
        ("print(xs.Select(x => x > 1 ? \"{x:N2} a\" : \"b\"))", "from x in xs select x > 1 ? \"{x:N2} a\" : \"b\""),
        ("print(xs.Select(x => maybe?[0] ?? x))", "from x in xs select maybe?[0] ?? x"),
        ("print(xs.Aggregate(0,\n    (a, b) => a + b))", "from x in xs aggregate 0, (a, b) => a + b"),
        ("print(xs.Aggregate(seed: 0, (a, b) => { return a }))", "from x in xs aggregate 0, ..."),
        // F11: a call of the function that a call gives, as the function and as the list
        ("made = (int one) => () => one > 0\nprint(xs.Where(made(1)()))", "from x in xs where made(1)()(x)"),
        ("both = () => () => xs\nprint(both()().Any())", "from x in both()() any"),
        // the list, its type arguments and the ones of the call
        ("print(xs.Where<int>(x => x > 1))", "from x in xs where x > 1"),
        ("xs.ForEach<int>(x => print(x))", "for x in xs { print(x) }"),
        ("print(xs.Take<int>(2))", "from x in xs take 2"),
        ("print(maybe?.Take<int>(2) == null)", "(from x in ... take 2)"),
        ("print((xs).Any())", "from x in (xs) any"),
        ("print(s.All(1).Any())", "from x in s.All(1) any"),
        ("print(k > 1 && Same<List<int>>(xs).Any())", "(from x in ... any)"),
        ("print((maybe ?? [1]).Any())", "from x in ... any"),
        ("print(xs\n    .Where(x => x > 1)\n    .Count)", "(from x in xs where x > 1)"),
        // N5: behind a `?.` the list has no source, and the call is a part of its chain
        ("print(maybe?.Where(x => x > 1) == null)", "(from x in ... where x > 1)"),
        ("print(deep?[0].Any() == null)", "(from x in ... any)"),
        ("maybe?.ForEach(x => print(x))", "for x in ... { print(x) }"),
        // a comma between type arguments parts no arguments, and ends no conditional (E4)
        ("print(xs.Aggregate(Map<int, string>(), (a, x) => a))", "from item in xs aggregate ..., (a, x) => a"),
        ("print(xs.Aggregate(Pair<int, List<int>>(1, xs), (a, x) => a))", "from item in xs aggregate ..., (a, x) => a"),
        ("print(k > 1 ? Pair<int, List<int>>(1, xs) : xs.Sum())", "(from x in xs sum x)"),
        // a line that goes on behind an operator stands in the conditional
        ("r = k > 1 ? k +\n    k : xs.Sum()\nprint(r)", "(from x in xs sum x)"),
        // a comma behind a lambda's body and behind a field of `with`
        ("print(Later(() => xs.OrderBy(x => x), 2))", "(from x in xs order by x)"),
        ("print(Twice(() => () => xs.OrderBy(x => x), 2))", "(from x in xs order by x)"),
        ("print(Before(2, () => xs.OrderBy(x => x)))", "from x in xs order by x"),
        ("print((held with { Xs = xs.OrderBy(x => x), N = 2 }).N)", "(from x in xs order by x)"),
        ("print((held with { N = 2, Xs = xs.OrderBy(x => x) }).N)", "from x in xs order by x"),
        // a name for the row that no variable has
        ("x = 1\nprint(xs.Sum() + x)", "(from item in xs sum item)"),
        ("x = 1\nitem = 2\nrow = 3\nprint(xs.Sum())\nprint(x + item + row)", "from ... in xs sum ..."),
        // where a query is a part of a larger expression, and where a sign ends it
        ("print(k > 1 ? xs.Sum() : 1)", "(from x in xs sum x)"),
        ("print(k > 1 ? 1 : xs.Sum())", "(from x in xs sum x)"),
        ("print(k > 1 ? Same(t: xs.Sum()) : 1)", "from x in xs sum x"),
        ("r = 1 +\n    xs.Sum()\nprint(r)", "(from x in xs sum x)"),
        ("print(1)\nxs.ForEach(x => print(x))", "for x in xs { print(x) }"),
        ("if xs.Any() {\n    print(1)\n}", "from x in xs any"),
        // arguments a query has no place for, and the value C# gives where no row is left
        ("print(xs.First<int>(1, 2, 3))", "from x in xs where ... first ..."),
        ("print(xs.LastOrDefault(defaultValue: (k)))", "(from x in xs where ... last) ?? k"),
        ("print(xs.FirstOrDefault(x => x > 1, 0) + 1)", "((from x in xs where x > 1 first) ?? 0)"),
        // a comma behind an argument, which the keys of a query would read
        ("print(k > 1 ? Pair(a: xs.OrderByDescending(x => x), b: 1) : 1)", "(from x in xs order by x descending)"),
        ("print(Pair(xs.Where(x => x > 1), 1))", "from x in xs where x > 1"),
        ("print(Pair(1, xs.OrderBy(x => x)))", "from x in xs order by x"),
    ];

    /// <summary>The rows of the test of this compiler's checker, so that stage 1 is held to each of them too.</summary>
    private static IEnumerable<(string Call, string Query)> AskedOfTheChecker =>
        typeof(CheckerTests).GetMethod(nameof(CheckerTests.A_call_that_queries_took_the_place_of_is_unknown_and_its_help_writes_the_query)) is { } test
            ? test.GetCustomAttributes<InlineDataAttribute>().SelectMany(a => a.GetData(test)).Select(d => ((string)d[0], (string)d[1])) : [];

    private const string Listed = """
        class Shelf(List<int> Items) {
            pub List<int> All(int n) => Items
        }

        T Same<T>(T t) => t

        int Pair<A, B>(A a, B b) => 1

        int Later(() => List<int> giver, int more) => giver().Count + more

        int Twice(() => () => List<int> giver, int more) => giver()().Count + more

        int Before(int more, () => List<int> giver) => giver().Count + more

        data Held(List<int> Xs, int N)

        xs = [1, 2]
        f = (int one) => one * 2
        s = Shelf([1])
        octets = Bytes()
        List<int>? maybe = args.Count > 5 ? null : [1]
        List<List<int>>? deep = args.Count > 5 ? null : [[1]]
        k = f(1)
        held = Held(xs, k)
        print(xs.Count + s.Items.Count + octets.Count + Same(k) + held.N)
        print(maybe == null || deep == null)

        """;

    /// <summary>Programs of several errors, by names of their own, with the line under each, in the order of the errors.</summary>
    private static readonly (string What, string Program, string?[] Help)[] Several =
    [
        ("a call before the error of its statement", Bag + "other = Bag([2], c.M)\nif other.Items != null {\n    print(Drop(c) + nope)\n    print(other.Items.Count)\n}\n", [null, Check]),
        ("a call with no code beside an error", Bag + "other = Bag([2], c.M)\nif other.Items != null {\n    print(\"{c.M.Count}\" + nope)\n    other.Items.Add(Drop(other))\n}\n", [null, Ended("`Drop(other)`", "other.Items")]),
        ("three errors, the last without a help line", Bag + "if c.Items != null {\n    c.Items.Add(Drop(c))\n}\nint? gap = args.Count > 5 ? 1 : null\nprint(gap + 1)\nprint(nope)\n", [Ended("`Drop(c)`", "c.Items"), Check, null]),
        ("a chain, an argument that a check shows", Bag + "other = Bag([1], c.M)\nif other.Items != null {\n    c.Items?.Add(other.Items.Count)\n    other.Items.Add(Drop(other))\n}\nc.Items.Add(1)\n", [Ended("`Drop(other)`", "other.Items"), Check]),
        ("a chain, an argument with an error of its own", Bag + "other = Bag([1], c.M)\nc.Items?.Add(other.Items.Count)\nc.Items.Add(1)\n", [Check, Check]),
        ("a loop read again in a statement that stops at its first error, behind two errors", Bag + "print(1 + \"a\")\nprint(1 + \"b\")\nif c.Items != null {\n    v = loop {\n        for x in xs {\n            if c.Items != null {\n                c.Items.Add(Drop(c))\n            }\n        }\n        break 1\n    }\n    print(v)\n}\n", [null, null, Ended("`Drop(c)`", "c.Items")]),
    ];

    /// <summary>Each program, by a name of its own, with the line under each of its errors.</summary>
    internal static IReadOnlyList<(string What, string Program, string?[] Help)> All => [.. Single.Select(r => (r.What, r.Program, (string?[])[r.Help])), .. Several];

    private static readonly IReadOnlyList<(string What, string Program, string? Help)> Single =
    [
        .. Calls.Select(c => ($"the call {c.Written}", $"{Bag}if c.Items != null {{\n    c.Items.Add({c.Written})\n}}\n", (string?)Ended(c.Named, "c.Items"))),
        .. AskedOfTheChecker.Concat(Asked).Select(q => ($"the query of {q.Call}", $"{Listed}{q.Call}\n", (string?)$"write `{q.Query}`")),
        ("a call that ends the check of a weak reference alone, on a path through it", Kept + "if pet.Keeper != null && pet.Keeper.Items != null {\n    pet.Keeper.Items.Add(xs.Contains(1) ? 1 : 2)\n}\n", Ended("`xs.Contains(1)`", "pet.Keeper")),
        ("one behind a call that ended every check, on a path through a weak reference", Kept + "if pet.Keeper != null && pet.Keeper.Items != null {\n    pet.Keeper.Items.Add(Drop(own) + (xs.Contains(1) ? 1 : 2))\n}\n", Ended("`Drop(own)`", "pet.Keeper")),
        ("a field of an item, whose index ends the check of the list", Seats + "if hall.Seats != null {\n    hall.Seats[Clear(hall)].N = 1\n}\n", Ended("`Clear(hall)`", "hall.Seats")),
        ("a mut method on an item, whose index ends the check of the list", Seats + "if hall.Seats != null {\n    hall.Seats[Clear(hall)].Up(1)\n}\n", Ended("`Clear(hall)`", "hall.Seats")),
        ("a field of an item of a list never checked, its index a call", Seats + "hall.Seats[Clear(hall)].N = 1\n", Check),
        ("a write of an item, whose value ends the check of a step", $"{Desks}if desk.Two != null && desk.Two.Ns != null {{\n    desk.Two.Ns[0] = Emptied(desk)\n}}\n", Ended("`Emptied(desk)`", "desk.Two")),
        ("a path after `mut`, whose check another argument ends", "data In(int N)\nint Set(mut In? x) {\n    x = null\n    return 1\n}\nint Two(mut int n, int m) {\n    n = n + m\n    return n\n}\nmut In? v = In(2)\nif v != null {\n    print(Two(mut v.N, Set(mut v)))\n}\n", Ended("`Set(mut v)`", "v")),
        ("a call of the function that a call gives, which ends the check", $"{Bag}later = (int m) => () => Drop(c) + m\nif c.Items != null {{\n    c.Items.Add(1 + later(2)())\n}}\n", Ended("`later(2)()`", "c.Items")),
        ("a call of an item in an index, which ends the check", $"{Bag}List<() => int> fs = [() => Drop(c)]\nif c.Items != null {{\n    c.Items[fs[0]()] = 1\n}}\n", Ended("`fs[0]()`", "c.Items")),
        ("no name of a query", $"{Listed}print(xs.Extend([1]))\n", null),
        ("no name of a query of a list", $"{Listed}print(xs.Count())\n", null),
        ("no name of a query with one argument", $"{Listed}print(xs.Distinct(1))\n", null),
        ("a query's name on a name of nothing", $"{Listed}print(nope.First<int>())\n", null),
        ("a query's name on a member of nothing", $"{Listed}print(s.Nope.First<int>())\n", null),
        ("a query in a template", "keyword asks <List<int> l> {\n    print(l.Sum() + 1)\n}\nasks [1]\n", "write `(from x in l sum x)`"),
        ("a query in a copy", "int N<T>(List<T> ys) => ys.Count(y => true)\n\nprint(N([1]) + N([\"a\"]))\n", "write `from y in ys where true count`"),
        ("a query on a field", "class C(List<int> Items) {\n    pub int N() => Items.Sum() + 1\n}\n\nprint(C([1]).N())\n", "write `(from x in Items sum x)`"),
        ("never checked", "int? n = args.Count > 5 ? 1 : null\nprint(n + 1)\n", Check),
        ("never checked, a call in the arguments", Bag + "c.Items.Add(Drop(c))\n", Check),
        ("never checked, a call in the value written", Bag + "c.Items[0] = Drop(c)\n", Check),
        ("never checked, a step on the way", Boxes + "box.Next.Plain[0] = Drop(box)\n", Check),
        ("never checked, a call in the statement before", "data B(List<int> Items)\n\nB? Find() => null\n\nmut b = Find()\nb.Items.Add(1)\n", Check),
        ("read behind a call", Bag + "print(Drop(c) + c.Items.Count)\n", Check),
        ("parentheses around the list", Bag + "if c.Items != null {\n    (c.Items).Add(Drop(c))\n}\n", Ended("`Drop(c)`", "c.Items")),
        ("parentheses around the instance", Bag + "if c.Items != null {\n    (c).Items.Add(Drop(c))\n}\n", Ended("`Drop(c)`", "(c).Items")),
        ("a chain", Bag + "c.Items?.Add(Drop(c))\n", Ended("`Drop(c)`", "c.Items")),
        ("an item written", Bag + "if c.Items != null {\n    c.Items[0] = Drop(c)\n}\n", Ended("`Drop(c)`", "c.Items")),
        ("an item written at a call", Bag + "if c.Items != null {\n    c.Items[Drop(c)] = 1\n}\n", Ended("`Drop(c)`", "c.Items")),
        ("an item written at a call, past a value", Way + "if mid.I != null {\n    mid.I.Xs[Clear(mut mid)] = 1\n}\n", Ended("`Clear(mut mid)`", "mid.I")),
        ("an entry written at a call, past a value", Way + "if mid.I != null {\n    mid.I.M[Clear(mut mid)] = 1\n}\n", Ended("`Clear(mut mid)`", "mid.I")),
        ("an item written, past a value in parentheses", Way + "if mid.I != null {\n    (mid.I).Xs[0] = Clear(mut mid)\n}\n", Ended("`Clear(mut mid)`", "mid.I")),
        ("an entry", Bag + "c.M[\"k\"]?.Add(Drop(c))\n", Ended("`Drop(c)`", "c.M[\"k\"]")),
        ("an entry at a call", Bag + "c.M[\"{Drop(c)}\"]?.Add(1)\n", Ended("`Drop(c)`", "c.M[\"{Drop(c)}\"]")),
        ("on the way", Boxes + "if box.Next != null {\n    box.Next.Plain.Add(Drop(box))\n}\n", Ended("`Drop(box)`", "box.Next")),
        ("a chain on the way", Boxes + "box.Next?.Plain.Add(Drop(box))\n", Ended("`Drop(box)`", "box.Next")),
        ("two chains on the way", Boxes + "box.Next?.Inner?.Plain.Add(Drop(box))\n", Ended("`Drop(box)`", "box.Next")),
        ("two checked steps on the way", Boxes + "if box.Next != null {\n    if box.Next.Inner != null {\n        box.Next.Inner.Plain.Add(Drop(box))\n    }\n}\n", Ended("`Drop(box)`", "box.Next")),
        ("a field of data", Boxes + "if held.I.Items != null {\n    held.I.Items[0] = Empty(mut held)\n}\n", Ended("`Empty(mut held)`", "held.I.Items")),
        ("an argument's call", Point + "if one != null {\n    print(one.Up(Cleared(mut one)))\n}\n", Ended("`Cleared(mut one)`", "one")),
        ("an argument of its own", Point + "if one != null {\n    print(one.In(1, mut one))\n}\n", Taken("one")),
        ("an argument of its own by its name", Point + "if one != null {\n    print(one.In(x: mut (one), n: 1))\n}\n", Taken("(one)")),
        ("a call behind the one that fails", Point + "if one != null {\n    print((one).Up(1) + one.Up(Cleared(mut one)) + Cleared(mut (one)))\n}\n", Ended("`Cleared(mut one)`", "one")),
        ("a chain in a chain", Nodes + "node.Next?.Xs?.Add(Drop(leaf))\n", Ended("`Drop(leaf)`", "node.Next?.Xs")),
        ("a chain that a test showed", Nodes + "if node.Next?.Xs != null {\n    node.Next?.Xs.Add(Drop(leaf))\n}\n", Ended("`Drop(leaf)`", "node.Next")),
        ("a chain behind a test", Nodes + "if node.Next != null {\n    node.Next.Xs?.Add(Drop(leaf))\n}\n", Ended("`Drop(leaf)`", "node.Next")),
        ("a chain whose first step a test showed", Deep + "if t.F != null {\n    t.F.G?.Xs?.Add(Drop(t))\n}\n", Ended("`Drop(t)`", "t.F")),
        ("a chain with a step between two marks", Deep + "if t.F?.G != null {\n    t.F?.G.Xs?.Add(Drop(t))\n}\n", Ended("`Drop(t)`", "t.F?.G.Xs")),
        ("a chain, the last member behind no mark", Deep + "if t.F?.G?.Xs != null {\n    t.F?.G?.Xs.Add(Drop(t))\n}\n", Ended("`Drop(t)`", "t.F")),
        ("a chain through data", Bag + "far = Far(c)\nfar.B?.Items?.Add(Drop(c))\n", Ended("`Drop(c)`", "far.B?.Items")),
        ("a chain through data, the last member never checked", Bag + "far = Far(c)\nfar.B?.Items.Add(Drop(c))\n", Check),
        ("a list in an item", Desks + "if desk.All[0].Ns != null {\n    desk.All[0].Ns.Add(Emptied(desk))\n}\n", Check),
        ("a list in a value that an instance holds", Desks + "if desk.One.Ns != null {\n    desk.One.Ns.Add(Emptied(desk))\n}\n", Ended("`Emptied(desk)`", "desk.One.Ns")),
        ("a list in an item, never checked", Desks + "desk.All[0].Ns.Add(Emptied(desk))\n", Check),
        ("a write into a list in an item, its value a call", Desks + "if desk.All[0].Ns != null {\n    desk.All[0].Ns[0] = Emptied(desk)\n}\n", Check),
        ("a write into a list in an item, its index a call", Desks + "if desk.All[0].Ns != null {\n    desk.All[0].Ns[Emptied(desk)] = 2\n}\n", Check),
        ("a write into a list in a value that an instance holds, its index a call", Desks + "if desk.One.Ns != null {\n    desk.One.Ns[Emptied(desk)] = 2\n}\n", Ended("`Emptied(desk)`", "desk.One.Ns")),
        ("a write into a list in a value that an instance holds, never checked", Desks + "desk.One.Ns[0] = Emptied(desk)\n", Check),
        ("a mut method on a value that an instance's value holds", Desks + "if desk.One.Left != null {\n    desk.One.Left.Up(Emptied(desk))\n}\n", Ended("`Emptied(desk)`", "desk.One.Left")),
        ("a mut method, a step on the way ended", Desks + "if desk.Two != null && desk.Two.Left != null {\n    desk.Two.Left.Up(Emptied(desk))\n}\n", Ended("`Emptied(desk)`", "desk.Two")),
        ("a mut method, a step on the way ended, the value never checked", Desks + "if desk.Two != null {\n    desk.Two.Left.Up(Emptied(desk))\n}\n", Check),
        ("a mut method on a value that an instance's value holds, never checked", Desks + "desk.One.Left.Up(Emptied(desk))\n", Check),
        ("a mut method on a value in an item", Desks + "if desk.All[0].Left != null {\n    desk.All[0].Left.Up(Emptied(desk))\n}\n", Check),
        ("the path before the value written", Bag + "c.Items[0] = nope\n", Check),
        ("an item through data, never checked", Boxes + "held.I.Items[0] = Empty(mut held)\n", Check),
        ("a loop behind the check", Bag + "if c.Items != null {\n    for i in 0..3 {\n        c.Items.Add(Drop(c))\n    }\n}\n", Check),
        ("a loop that gives the path a value again", Bag + "if c.Items != null {\n    for i in 0..3 {\n        c.Items.Add(Drop(c))\n        c.Items = [i]\n    }\n}\n", Ended("`Drop(c)`", "c.Items")),
        ("a loop that gives the path a value again in a block", Bag + "if c.Items != null {\n    for i in 0..3 {\n        if i > 1 {\n            c.Items.Add(Drop(c))\n            c.Items = [i]\n        }\n    }\n}\n", Ended("`Drop(c)`", "c.Items")),
        ("a loop that checks again", Bag + "if c.Items != null {\n    while many < 3 {\n        c.Items.Add(Drop(c))\n        if c.Items == null {\n            break\n        }\n    }\n}\n", Ended("`Drop(c)`", "c.Items")),
        ("a loop that the call's branch leaves", Bag + "if c.Items != null {\n    for i in 0..3 {\n        if i > 1 {\n            c.Items.Add(Drop(c))\n            break\n        }\n    }\n}\n", Ended("`Drop(c)`", "c.Items")),
        ("a loop whose next round starts behind the call", Bag + "if c.Items != null {\n    while many < 5 {\n        many = many + 1\n        if many > 2 {\n            c.Items.Add(Drop(c))\n            continue\n        }\n        c.Items = [many]\n    }\n}\n", Check),
        ("a loop that gives the path a value in one branch", Bag + "if c.Items != null {\n    while many < 5 {\n        many = many + 1\n        c.Items.Add(Drop(c))\n        if many > 2 {\n            c.Items = [many]\n        }\n    }\n}\n", Check),
        ("a loop that gives another instance's path a value", Bag + "other = Bag([1], Map<string, List<int>>())\nif c.Items != null && other.Items != null {\n    for i in 0..3 {\n        c.Items.Add(Drop(c))\n        other.Items = [i]\n    }\n}\n", Check),
        ("a loop in a loop, the outer one gives the path a value", Bag + "if c.Items != null {\n    for i in 0..3 {\n        for k in 0..3 {\n            c.Items.Add(Drop(c))\n        }\n        c.Items = [i]\n    }\n}\n", Check),
        ("a loop in a loop, the inner one leaves", Bag + "if c.Items != null {\n    for i in 0..3 {\n        for k in 0..3 {\n            c.Items.Add(Drop(c))\n            break\n        }\n        c.Items = [i]\n    }\n}\n", Ended("`Drop(c)`", "c.Items")),
        ("a loop with the check in it", Bag + "for i in 0..3 {\n    if c.Items != null {\n        c.Items.Add(Drop(c))\n    }\n}\n", Ended("`Drop(c)`", "c.Items")),
        ("two copies of a function", Bag + "T Kept<T>(T x, Bag b) {\n    if b.Items != null {\n        b.Items.Add(Drop((b)))\n    }\n    return x\n}\nprint(Kept(1, c))\nprint(Kept(\"a\", c))\n", Ended("`Drop((b))`", "b.Items")),
        ("a method, by names alone", "class Bag(mut List<int>? Items) {\n    pub int Drop() {\n        Items = null\n        return 1\n    }\n\n    pub void Grow() {\n        if Items != null {\n            Items.Add(Drop())\n        }\n    }\n}\nBag([1]).Grow()\n", Ended("`Drop()`", "Items")),
        ("a template", Push("Drop((b), 0x2 * (1 + 2))") + Bag + "push c count 0x1F\n", Ended("`Drop((b), 0x2 * (1 + 2))`", "b.Items")),
        ("a template, the slot by its name", Push("Drop(b, n)") + Bag + "push (c) count 0x1F\n", Ended("`Drop(b, n)`", "b.Items")),
        ("a template, a call in a string", Push("\"{Drop((b))}\".Bytes.Count") + Bag + "push c count 1\n", Ended("`Drop((b))`", "b.Items")),
        ("a template in a template", Push("Drop((b))") + "keyword outer <Bag o> {\n    push o count 1\n}\n" + Bag + "outer c\n", Ended("`Drop((b))`", "b.Items")),
        ("a block of a use", "keyword held <block body> {\n    body\n}\n" + Bag + "if c.Items != null {\n    held {\n        c.Items.Add(Drop((c), 0x1))\n    }\n}\n", Ended("`Drop((c), 0x1)`", "c.Items")),
        ("a duration by a duration", "d = 1s\nprint(d / 1ms)\n", $"{Count}, or `.WholeNanoseconds`, the exact `long`"),
        ("a longduration by a duration", "longduration w = 1s\nprint(w / 1ms)\n", Count),
        ("a duration by a longduration", "longduration w = 1s\nprint(1ms / w)\n", Count),
        ("a duration as a long", "d = 1s\nprint(long(d))\n", $"{Count}, or `.WholeNanoseconds`, the exact `long`"),
        ("a duration as a decimal", "d = 1s\nprint(decimal(d))\n", $"{Count}, or `.WholeNanoseconds`, the exact `long`"),
        ("a longduration as a double", "longduration w = 1s\nprint(double(w))\n", Count),
        ("a remainder of durations", "d = 1s\nprint(d % 1ms)\n", null),
        ("a timestamp as a long", "t = timestamp.FromUnixSeconds(5)\nprint(long(t))\n", null),
        ("a name of nothing", "print(nope)\n", null),
    ];

    public static TheoryData<string> Rows => [.. All.Select(r => r.What)];

    [Theory]
    [MemberData(nameof(Rows))]
    public void An_error_has_the_help_line_of_its_row(string what)
    {
        var (_, program, help) = Assert.Single(All, r => r.What == what);
        Assert.Equal(help, Errors(program).Select(e => e.Help));
    }

    /// <summary>The errors of a program, which has no other diagnostic, in their order, as a build with the grant <c>keywords</c> finds them with the types of <c>std/</c> (W1).</summary>
    internal static IReadOnlyList<Diagnostic> Errors(string program)
    {
        var diagnostics = new DiagnosticBag();
        var tree = Parser.Parse(SourceText.FromString("test.kz", program), diagnostics);
        if (!diagnostics.HasErrors)
        {
            Checker.Check(tree, diagnostics, ["keywords"], CorpusTests.StdChecker.Value);
        }

        Assert.All(diagnostics.Items, d => Assert.True(d.IsError, d.ToString()));
        return diagnostics.Sorted;
    }

    private static string Ended(string call, string path) => $"{call} can set `{path}` to `null`: run it into a variable before this line";

    private static string Taken(string written) => $"`mut {written}` lets the method set `one` to `null` while it works in it: call the method on a variable that holds the value";
}
