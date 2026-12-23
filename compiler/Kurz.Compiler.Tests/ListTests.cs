using System.Globalization;
using System.Text;
using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// The emitter's decisions on lists and strings that no corpus case pins (M9; design record, section 3; the owner, 2026-10-24, "Full
/// counting now" and "Items after the Add"): a list is a value whose storage is shared until one side writes (M3), the counting frees
/// a block nothing holds, which the allocator gives out again, and a lambda's environment as it frees a list's block (the owner,
/// 2026-10-25, "Pair + heap env"), and a string's block, which a literal does not have (the owner, 2026-10-29, "Bit in the count"
/// and "string.Allocate, take over"), no block is read after it is freed, the number `allocation-failed`
/// reports past the limit and for a refused growth, an integer's digits in a print, a hole, a list and a `data` value, against what
/// .NET writes (A2),
/// and what the emitter says `not supported` to; what the checker refuses of a
/// read beside a `mut` call (M7) the corpus pins.
/// </summary>
public sealed class ListTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    // nested lists, a list in a data value and in `with`, a path assignment, a list of strings, a loop's `continue`, a list in a
    // value laid out as a block, the texts, and list literals (M11) whose items an item after them changes the variables of or that
    // leave their function after a counted item
    private const string Values = """
        data Cart(string Owner, List<int> Items)
        data Leaf
        data Tree(List<int> Items, Tree | Leaf Next)
        data TooBig

        List<int> Range(int n) {
            mut xs = List<int>()
            mut i = 0
            while i < n {
                xs.Add(i)
                i = i + 1
            }
            return xs
        }

        int Sum(List<int> xs) {
            mut total = 0
            for x in xs {
                total = total + x
            }
            return total
        }

        List<int> Grow(mut List<int> list) {
            list.Add(5)
            return list
        }

        string Relabel(mut string s) {
            s = "m{s}"
            return s
        }

        List<int> | TooBig Checked(int n) {
            if n > 3 {
                return TooBig
            }
            return Range(n)
        }

        List<List<int>> | TooBig Pair(int n) => [Range(n), Checked(n)]

        mut grid = List<List<int>>()
        grid.Add(Range(3))
        grid.Add(Range(0))
        grid.Add(Range(2))
        print(grid)
        mut row = grid[0]
        row.Add(9)
        print(row)
        print(grid)
        c = Cart("Ann", Range(4))
        print(c)
        d = c with { Owner = "Bea" }
        print(d.Items.Count)
        print(Sum(d.Items))
        mut e = c
        e.Items = Range(1)
        print(c)
        print(e)
        mut names = List<string>()
        names.Add("a")
        names.Add("b")
        print(names)
        for r in grid {
            if r.Count == 0 {
                continue
            }
            print(Sum(r))
        }
        t = Tree(Range(2), Leaf)
        mut ts = t.Items
        ts.Add(9)
        print(t)
        print(ts)
        mut held = Range(2)
        print([held, Grow(mut held), held])
        mut label = "n{Sum(Range(3))}"
        print([label, Relabel(mut label)])
        print(Pair(2) else { TooBig => List<List<int>>() })
        print(Pair(5) else { TooBig => List<List<int>>() })
        """;

    private static readonly string[] ValuesPrint =
    [
        "[[0, 1, 2], [], [0, 1]]",
        "[0, 1, 2, 9]", // the row's own value: the grid keeps its list (M3)
        "[[0, 1, 2], [], [0, 1]]",
        "Cart { Owner = Ann, Items = [0, 1, 2, 3] }",
        "4",
        "6",
        "Cart { Owner = Ann, Items = [0, 1, 2, 3] }",
        "Cart { Owner = Ann, Items = [0] }",
        "[a, b]",
        "3",
        "1",
        "Tree { Items = [0, 1], Next = Leaf }", // a list a block holds: the block keeps it (M3)
        "[0, 1, 9]",
        "[[0, 1], [0, 1, 5], [0, 1, 5]]", // the first item keeps the list it was read with, counted as it was made (M11)
        "[n3, mn3]",
        "[[0, 1], [0, 1]]",
        "[]", // the second item left `Pair`, which let go of the first (O3)
    ];

    // a `mut` parameter beside a parameter given a copy of the same list, a loop over a list that the loop adds to, the name an arm
    // binds while the arm changes the subject's variable, an arm's type's and that of `else v`, many short lists, a function value and
    // a data value that holds one read beside a call that changes their variables, a lambda's list whose variable changed, and the
    // items `Where` keeps
    private const string Sharing = """
        data Empty
        data Row(List<int> Cells)
        data Rule(() => int Step, int Limit)

        void Fill(mut List<int> xs, List<int> seen) {
            xs.Add(7)
            print(seen.Count)
        }

        int Keep(() => int f, int ignored) => f()

        int Swap(mut () => int f) {
            f = () => 0
            return 0
        }

        int SwapStep(mut (int) => int f) {
            f = delta => 0
            return 0
        }

        int KeepRule(Rule r, int ignored) => r.Step()

        int SwapRule(mut Rule r) {
            r = Rule(() => 0, 0)
            return 0
        }

        List<int> | Empty Pair() {
            mut xs = List<int>()
            xs.Add(1)
            xs.Add(2)
            return xs
        }

        mut a = List<int>()
        a.Add(1)
        before = a
        Fill(mut a, before)
        print(a.Count)
        mut b = a
        for x in b {
            b.Add(x)
        }
        print(a)
        print(b)
        mut List<int> | Empty u = Pair()
        match u {
            List<int> l => {
                u = Empty
                mut ys = List<int>()
                ys.Add(7)
                ys.Add(8)
                print(l)
            }
            Empty => print(0)
        }
        mut List<int> | Empty w = Pair()
        match w {
            Empty => print(0)
            else v => {
                w = Empty
                mut zs = List<int>()
                zs.Add(9)
                zs.Add(10)
                print(v)
            }
        }
        mut i = 0
        while i < 1000 {
            mut t = List<int>()
            t.Add(i)
            t.Add(i)
            i = i + 1
        }
        print(i)
        mut rows = List<List<int>>()
        mut row = List<int>()
        row.Add(3)
        rows.Add(row)
        row = List<int>()
        mut k = 0
        while k < 8 {
            rows.Add(rows[0])
            k = k + 1
        }
        print(rows[8])
        mut cells = List<Row>()
        mut kept = List<int>()
        kept.Add(4)
        cells.Add(Row(kept))
        kept = List<int>()
        mut c = 0
        while c < 8 {
            cells.Add(cells[0])
            c = c + 1
        }
        print(cells[8].Cells)
        mut held = List<int>()
        held.Add(5)
        held.Add(6)
        mut read = () => held.Count
        held = List<int>()
        print(Keep(read, Swap(mut read)))
        mut steps = List<int>()
        steps.Add(1)
        mut rule = Rule(() => steps.Count, 1)
        steps = List<int>()
        print(KeepRule(rule, SwapRule(mut rule)))
        mut nested = List<List<int>>()
        mut one = List<int>()
        one.Add(9)
        nested.Add(one)
        nested.Add(List<int>())
        one = List<int>()
        survivors = nested.Where(inner => inner.Count > 0)
        nested = List<List<int>>()
        print(survivors)
        mut counted = List<int>()
        counted.Add(3)
        counted.Add(4)
        counted.Add(5)
        mut step = (int delta) => delta + counted.Count
        counted = List<int>()
        print(step(SwapStep(mut step)))
        """;

    private static readonly string[] SharingPrint =
    [
        "1", // the parameter keeps the value it was given (M3, M7)
        "2",
        "[1, 7]",
        "[1, 7, 1, 7]", // the loop walks the list as it was when it started (C6)
        "[1, 2]", // the name keeps the value it was bound to (M3), and the freed block the next lists take is not its own
        "[1, 2]", // the name of `else v` too, which holds the case left with a count of its own (C9, issue 706)
        "1000",
        "[3]", // an item read for its own list's `Add` across two growths, held by the list's slot alone (M7)
        "[4]", // the same for an item that holds a list
        "2", // the value a call is given beside a `mut` call that replaces it, a function value whose environment it alone held (M7, "Copied")
        "1", // the same for a data value that holds one ("Copied too"), and a lambda's list that only its environment holds (F15)
        "[[9]]", // an item `Where` keeps, which only the source list held before the source was let go of
        "3", // the function value a call calls, beside a `mut` call that replaces it, whose environment it alone held (M7, "Copied")
    ];

    // every way out of a block a list is held in, round after round: the end of a block, a `return`, a `break`, a `continue`, a
    // result nothing holds, the body of a `void` function, a `with`, a copy written to, and a lambda's environment in a variable and
    // in a list
    private const string Rounds = """
        data Pair(List<int> A, int B)

        List<int> Make(int n) {
            mut xs = List<int>()
            mut i = 0
            while i < n {
                xs.Add(i)
                i = i + 1
            }
            return xs
        }

        int Early(int n) {
            xs = Make(n)
            if n > 0 {
                return xs.Count
            }
            return 0
        }

        void Drop(int n) => Make(n)

        mut round = 0
        mut total = 0
        while round < 3000 {
            round = round + 1
            a = Make(1000)
            mut b = a
            b.Add(1)
            p = Pair(Make(1000), 1)
            q = p with { B = 2 }
            for x in Make(1000) {
                if x == 3 {
                    break
                }
            }
            for j in 0..<3 {
                c = Make(1000)
                if j == 1 {
                    continue
                }
                total = total + c.Count
            }
            Make(1000)
            Drop(1000)
            l = Make(1000)
            h = () => l.Count
            mut hs = List<() => int>()
            hs.Add(h)
            hs.Add(() => Make(1000).Count)
            total = total + Early(1000) + q.A.Count + b.Count - a.Count + hs[0]() + hs[1]() - 2000
        }
        print(round)
        print(total)
        """;

    // strings in variables, fields, a `with`, a path assignment, an arm's name while the arm changes the subject's variable, a
    // lambda's environment, a list that copies and grows, the items `Where` keeps, a loop over a list its variable lets go of, the
    // parameters of a call, an interpolation, one of several texts in one block that a variable holds past its statement, one of no
    // bytes, the empty string with no block, and a hole of it, integers whose digits the block takes in place, the text of a value
    // laid out as a block, literals, a string made in a `raw` block,
    // an interpolation of one hole beside a call that changes the place the hole read, the values `??` and `?.` give, a read of a
    // nullable variable known not null, an `Add` through the place of one, the item `?[` reads, a list without items in a nullable
    // variable, a `match` with a `null` arm on one whose arm changes it, a nullable parameter read in the arm of its case and after
    // a `match` whose `null` arm leaves, and a call's whole result, a string read from a list, on a parameter of a written union (O4),
    // which the callee adds to a list that outlives the call and the source list's next value
    private const string Strings = """
        data Person(string Name, int Age)
        data Tag(string Label)
        data Leaf
        data Node(string Label, Node | Leaf Next)
        data Contact(string? Email)
        data Reading(long Low, ulong High, List<int> Xs, double D)

        string Same(string s) => s

        string Made(int n) => "n{n}"

        string Shown(string? s) {
            match s {
                null => return "none"
                string inner => print(s)
            }
            return s
        }

        string Raw(int n) {
            mut string s = ""
            raw {
                byte* p = string.Allocate(3)
                p[0] = byte(48 + n)
                p[1] = byte(33)
                s = string.FromRaw(p, 2)
            }
            return s
        }

        void Show(string a, string b) {
            print(a)
            print(b)
        }

        string Rename(mut string t) {
            t = Made(21)
            return Made(22)
        }

        string First(string a, string b) => a

        string | InvalidUtf8 Wrapped(Bytes b) {
            inner = string.FromUtf8(b)
            return "<{inner}>"
        }

        string | Leaf Pick(List<string> xs, int i) {
            if i < xs.Count {
                return xs[i]
            }
            return Leaf
        }

        void Kept(string | Leaf x, mut List<string | Leaf> into) {
            into.Add(x)
            print(x)
        }

        mut first = Made(1)
        second = first
        first = Made(2)
        print(second)
        print(first)
        person = Person(Made(3), 30)
        older = person with { Age = 31 }
        mut renamed = older
        renamed.Name = Made(4)
        print(person)
        print(older)
        print(renamed)
        mut Tag | Leaf u = Tag(Made(5))
        match u {
            Tag g => {
                u = Leaf
                w = Made(6)
                print(g.Label)
                print(w)
            }
            Leaf => print(0)
        }
        mut string | Leaf v = Made(7)
        match v {
            string x => {
                v = Leaf
                y = Made(8)
                print(x)
                print(y)
            }
            Leaf => print(0)
        }
        mut held = Made(9)
        f = () => held
        held = Made(10)
        print(f())
        mut names = List<string>()
        names.Add(Made(11))
        mut k = 0
        while k < 8 {
            names.Add(names[0])
            k = k + 1
        }
        mut copy = names
        copy.Add(Made(100))
        copy.Add("lit")
        names = List<string>()
        print(copy)
        kept = copy.Where(x => x.Bytes.Count == 4)
        copy = List<string>()
        print(kept)
        mut words = List<string>()
        words.Add(Made(12))
        words.Add(Made(13))
        for word in words {
            words = List<string>()
            z = Made(14)
            print("{word} {z}")
        }
        Show(Made(15), Same(Made(16)))
        e = ""
        print("{Made(17)}{e}{Made(18)}")
        joined = "<{Made(40)}|{e}|{Made(41)}>"
        blank = "{e}{e}"
        print("{joined}{blank}[{blank}]")
        raw {
            print(blank.Pointer == "".Pointer)
        }
        long smallest = -9223372036854775807 - 1
        ulong largest = 18446744073709551615
        print("{smallest}|{largest}|{byte(255)}|{-7}|{0}:{Made(42)}")
        print(Reading(smallest, largest, [-1, 22], 2.5))
        node = Node(Made(19), Node(Made(20), Leaf))
        print(node)
        print(Raw(1))
        print(Raw(2).Bytes.Count)
        mut named = Made(23)
        print(First("{named}", Rename(mut named)))
        print(named)
        mut bytes = Made(24).Bytes
        print(bytes)
        text = string.FromUtf8Lossy(bytes)
        bytes.Add(33)
        print(text)
        print(bytes)
        mut parts = List<string>()
        parts.Add(Made(25))
        parts.Add(Made(26))
        part = parts[1..<2]
        parts = List<string>()
        print(part)
        print("{Made(27)}".Bytes[1])
        match Wrapped(Made(28).Bytes) {
            string inner => print(inner)
            InvalidUtf8 bad => print(bad.At)
        }
        mut string? maybe = Made(29)
        fallback = maybe ?? "none"
        maybe = null
        print(fallback)
        print(maybe ?? Made(30))
        mut Contact? holder = Contact(Made(31))
        email = holder?.Email ?? "none"
        holder = null
        print(email)
        print(holder?.Email ?? "none")
        maybe = Made(32)
        if maybe != null {
            known = maybe
            maybe = null
            print(known)
        }
        mut List<string>? items = List<string>()
        items.Add(Made(33))
        print(items)
        mut List<string>? labels = List<string>()
        labels.Add(Made(36))
        first = labels?[0] ?? "none"
        labels = null
        print(first)
        print(labels?[0] ?? "none")
        mut List<string>? empty = List<string>()
        print(empty == null)
        maybe = Made(34)
        match maybe {
            null => print("none")
            string present => {
                maybe = null
                print(present)
            }
        }
        print(Shown(Made(35)))
        print(Shown(null))
        print(Contact(null))
        raw {
            room = Bytes.Allocate(4)
            room[0] = 104
            room[1] = 105
            made = Bytes.FromRaw(room, 2)
            print(string.FromUtf8Lossy(made))
            print(made.Pointer[1])
        }
        print(Made(37) < Same(Made(38)))
        mut pile = List<string | Leaf>()
        mut sources = List<string>()
        sources.Add(Made(39))
        Kept(Pick(sources, 0), mut pile)
        Kept(Pick(sources, 1), mut pile)
        sources = List<string>()
        print(pile)
        """;

    private static readonly string[] StringsPrint =
    [
        "n1", // the variable keeps the string it was given
        "n2",
        "Person { Name = n3, Age = 30 }",
        "Person { Name = n3, Age = 31 }",
        "Person { Name = n4, Age = 31 }",
        "n5", // the name keeps the string it was bound to, and the freed block the next string takes is not its own
        "n6",
        "n7", // the same for a case that is a string
        "n8",
        "n9", // the environment keeps the string its lambda read
        "[n11, n11, n11, n11, n11, n11, n11, n11, n11, n100, lit]", // an item read for its own list's `Add` across growths
        "[n100]", // an item `Where` keeps, which only the source list held before the source was let go of
        "n12 n14", // the loop walks the list as it was when it started (C6)
        "n13 n14",
        "n15",
        "n16",
        "n17n18",
        "<n40||n41>[]", // texts in one block, which the variable takes over from the statement, and the empty string as a hole
        "true", // pieces of no bytes together are the empty string, the constant of no bytes, with no block
        "-9223372036854775808|18446744073709551615|255|-7|0:n42", // digits written in the block, a `-` before a negative number's
        "Reading { Low = -9223372036854775808, High = 18446744073709551615, Xs = [-1, 22], D = 2.5 }", // a value's text in one block
        "Node { Label = n19, Next = Node { Label = n20, Next = Leaf } }", // strings a value laid out as a block holds
        "1!",
        "2",
        "n23", // one hole of a string is a new value, which the call that changes the place it read leaves whole
        "n21",
        "[110, 50, 52]", // the bytes of a string a call made, which share its block past the statement
        "n24", // a string of the bytes, which shares their block, and an `Add` that copies it
        "[110, 50, 52, 33]",
        "[n26]", // a part holds its items' blocks
        "50", // a byte read in place
        "<n28>", // a string of bytes in a function, through the success of its union
        "n29", // the value `??` gives, which the variable's next value leaves whole
        "n30", // the right side of `??`, made where the left is null
        "n31", // the member `?.` reads, which the variable's next value leaves whole
        "none",
        "n32", // a read of a variable known not null, the string of its case
        "[n33]", // an `Add` through the place of a list in a nullable variable
        "n36", // the item `?[` reads, which the variable's next value leaves whole
        "none",
        "false", // a list without items, the address 0, beside the `null` of a nullable list, the address 1
        "n34", // the name of a `null` arm's `match` on a variable known not null, which the arm's assignment leaves whole
        "n35", // a parameter read in the arm of its case
        "n35", // and after a `match` whose `null` arm leaves
        "none",
        "Contact { Email = null }",
        "hi", // a list that took over the room `Bytes.Allocate` gave
        "105",
        "true", // two strings calls made, ordered by their bytes (T32) and let go of after the statement
        "n39", // a call's whole result on a parameter of a written union (O4), let go of after the call
        "Leaf",
        "[n39, Leaf]", // and the count the callee's list took of it, past the source list's next value
    ];

    // every way out of a block a string is held in, round after round: the end of a block, a `return`, a `break`, a `continue`, a
    // result nothing holds, the body of a `void` function, a `with`, an assignment over a variable, a lambda's environment in a
    // variable and in a list, a list of strings, an interpolation of one hole of 4096 bytes, the bytes of such a string, a string of
    // them, which shares their block, and a part of them; each other string of 1024 bytes, joined from halves the join lets go of
    private const string StringRounds = """
        data Pair(string A, int B)
        data Wrap(Pair P, List<int> Xs)

        string Make(int n) {
            mut s = "x"
            mut i = 0
            while i < n {
                s = "{s}{s}"
                i = i + 1
            }
            return s
        }

        int Early(int n) {
            s = Make(n)
            if n > 0 {
                return s.Bytes.Count
            }
            return 0
        }

        void Drop(int n) => Make(n)

        mut big = List<int>()
        for n in 0..<1000 {
            big.Add(n)
        }

        mut round = 0
        mut total = 0
        while round < 3000 {
            round = round + 1
            a = Make(10)
            w = Wrap(Pair("a", 1), big)
            wrapped = "{w}"
            mut b = a
            b = "{b}!"
            p = Pair(Make(10), 1)
            q = p with { B = 2 }
            for x in 0..<3 {
                c = Make(10)
                if x == 1 {
                    continue
                }
                total = total + c.Bytes.Count
                if x == 2 {
                    break
                }
            }
            Make(10)
            Drop(10)
            l = Make(10)
            h = () => l.Bytes.Count
            mut hs = List<() => int>()
            hs.Add(h)
            hs.Add(() => Make(10).Bytes.Count)
            mut ss = List<string>()
            ss.Add(Make(10))
            ss.Add(a)
            lone = "{Make(12)}"
            bb = Make(12).Bytes
            tt = string.FromUtf8Lossy(bb)
            pp = bb[0..<4000]
            total = total + Early(10) + q.A.Bytes.Count + b.Bytes.Count - a.Bytes.Count + hs[0]() + hs[1]() + ss[0].Bytes.Count - 4096 + lone.Bytes.Count - 4096 + bb.Count - 4096 + tt.Bytes.Count - 4096 + pp.Count - 4000 + wrapped.Bytes.Count - 4931
        }
        print(round)
        print(total)
        """;

    // maps (M9): a read that is a value of its own, a write over a key, a copy written to (M3), a value read from the map it is
    // written into, a key the map keeps after its variable changes, a `mut` parameter, a missing key, growth, a map in a data value
    // and in `with`, a map of lists, a list of maps, a map of maps, a lambda's copy, integer, `bool`, `char` and `string` keys (the
    // other kinds in `MapMembers`), a map in a union, a block replaced by growth under a `mut` parameter and under a lambda that read
    // it, strings equal by their bytes with and without a block, and the texts
    private const string Maps = """
        data Box(string Name, Map<string, string> Tags)

        enum Plan { Free, Pro }

        T Id<T>(T x) => x

        string Made(int n) => "made {n}"

        int Total(Map<int, int> m, int n) {
            mut total = 0
            for i in 0..<n {
                total = total + (m[i] ?? 0)
            }
            return total
        }

        void Fill(mut Map<string, string> m, string k) {
            m[k] = "{k}!"
        }

        data NotFound
        data Holder(Map<string, string> M, int N)

        Map<string, int> | NotFound Lookup(int n) {
            if n == 0 {
                return NotFound
            }
            mut m = Map<string, int>()
            m["n"] = n
            return m
        }

        void Grow(mut Map<int, string> m, int n) {
            for i in 0..<n {
                m[i] = "v{i}"
            }
        }

        Map<string, int> Plus(Map<string, int> m) {
            mut copied = m
            copied["z"] = 26
            return copied
        }

        string Joined(string x, string y) => "{x}{y}"

        mut names = Map<string, string>()
        for i in 0..<20 {
            names[Made(i)] = Made(i + 100)
        }
        kept = names[Made(3)] ?? "none"
        names[Made(3)] = "over"
        print(kept)
        print(names[Made(3)] ?? "none")
        copy = names
        names[Made(4)] = "changed"
        print(copy[Made(4)] ?? "none")
        print(names[Made(4)] ?? "none")
        names[Made(5)] = names[Made(6)] ?? "none"
        print(names[Made(5)] ?? "none")
        mut key = Made(7)
        names[key] = "by key"
        key = "other"
        print(names[Made(7)] ?? "none")
        Fill(mut names, Made(8))
        print(names[Made(8)] ?? "none")
        print(names["missing"] ?? "none")
        mut squares = Map<int, int>()
        for i in 0..<100 {
            squares[i] = i * i
        }
        print(Total(squares, 100))
        mut tags = Map<string, string>()
        tags[Made(1)] = Made(2)
        b = Box("box", tags)
        tags[Made(1)] = "blue"
        c = b with { Name = "other" }
        print(b.Tags[Made(1)] ?? "none")
        print(c)
        mut lists = Map<string, List<string>>()
        mut xs = List<string>()
        xs.Add(Made(9))
        lists["a"] = xs
        xs.Add(Made(10))
        print(lists["a"] ?? List<string>())
        mut maps = List<Map<string, string>>()
        maps.Add(tags)
        tags[Made(1)] = "green"
        print(maps[0][Made(1)] ?? "none")
        mut nested = Map<string, Map<string, string>>()
        nested["in"] = tags
        tags = Map<string, string>()
        print(nested["in"] ?? Map<string, string>())
        f = () => names[Made(0)] ?? "none"
        names[Made(0)] = "after"
        print(f())
        mut wide = Map<long, string>()
        int minus = -1
        wide[minus] = "minus one"
        print(wide[-1] ?? "none")
        mut small = Map<byte, int>()
        small[200] = 7
        print(small[200] ?? 0)
        mut big = Map<ulong, int>()
        big[18446744073709551615UL] = 8
        print(big[18446744073709551615UL] ?? 0)
        print(big[0] ?? 0)
        mut answers = Map<bool, string>()
        answers[true] = "yes"
        answers[false] = "no"
        print(answers[true] ?? "none")
        print(answers[false] ?? "none")
        mut chars = Map<char, int>()
        chars['ü'] = 9
        print(chars['ü'] ?? 0)
        print(chars['u'] ?? 0)
        empty = Map<string, int>()
        print(empty)
        mut one = Map<int, string>()
        one[1] = "a"
        one[1] = "b"
        print(one)

        // a value read and written back to its own key
        mut words = Map<string, string>()
        words["a"] = "x"
        words["a"] = Joined(words["a"] ?? "", "y")
        print(words["a"] ?? "none")

        // a map in a union
        match Lookup(3) {
            NotFound => print("none")
            Map<string, int> found => print(found["n"] ?? -1)
        }
        match Lookup(0) {
            NotFound => print("none")
            Map<string, int> found => print(found["n"] ?? -1)
        }

        // a mut parameter whose block the callee replaces by growth
        mut grown = Map<int, string>()
        grown[0] = "first"
        Grow(mut grown, 50)
        print(grown[49] ?? "none")
        print(grown[0] ?? "none")

        // a lambda keeps the block it captured while the variable grows
        mut seen = Map<int, string>()
        seen[1] = "one"
        look = () => seen[1] ?? "gone"
        Grow(mut seen, 40)
        print(look())
        print(seen[1] ?? "none")

        // a copy made inside a function, the parameter untouched
        base = Map<string, int>()
        more = Plus(base)
        print(base)
        print(more)

        // keys equal by their bytes, from a literal and from a join; the empty string
        mut keys = Map<string, int>()
        keys["ab"] = 1
        print(keys[Joined("a", "b")] ?? 0)
        keys[Joined("c", "d")] = 2
        print(keys["cd"] ?? 0)
        keys[""] = 3
        print(keys[""] ?? 0)
        keys[Joined("a", "b")] = 4
        print(keys["ab"] ?? 0)

        // narrow and wide integer keys of both signs, and a char beyond 16 bits
        mut shorts = Map<short, int>()
        short neg = -5
        shorts[neg] = 5
        print(shorts[-5] ?? 0)
        mut uints = Map<uint, int>()
        uints[4294967295U] = 7
        print(uints[4294967295U] ?? 0)
        mut emoji = Map<char, string>()
        emoji['😀'] = "smile"
        print(emoji['😀'] ?? "none")

        // a map of maps written through a copy of the inner map
        mut outer = Map<string, Map<string, int>>()
        mut inner = Map<string, int>()
        inner["x"] = 1
        outer["a"] = inner
        mut changed = outer["a"] ?? Map<string, int>()
        changed["x"] = 2
        outer["a"] = changed
        print(inner["x"] ?? 0)
        print((outer["a"] ?? Map<string, int>())["x"] ?? 0)

        // a map in a data value, and `with`
        h = Holder(words, 1)
        words["a"] = "changed"
        h2 = h with { N = 2 }
        print(h2.M["a"] ?? "none")

        // texts
        mut listed = Map<int, List<int>>()
        mut items = List<int>()
        items.Add(1)
        items.Add(2)
        listed[7] = items
        print(listed)
        mut deep = Map<int, Map<int, int>>()
        mut single = Map<int, int>()
        single[1] = 2
        deep[3] = single
        print(deep)

        // a write into a nullable map known not null reaches the map in the union's room
        mut Map<string, int>? maybe = Map<string, int>()
        if maybe != null {
            maybe["a"] = 1
            print(maybe["a"] ?? 0)
        }
        print(maybe)

        // a map through a generic function, a map of enum values, `Where` over maps, and a read of a call's map
        same = Id(words)
        words["a"] = "again"
        print(same["a"] ?? "none")
        mut plans = Map<string, Plan>()
        plans["ann"] = Plan.Pro
        print(plans)
        mut several = List<Map<string, int>>()
        several.Add(Plus(base))
        several.Add(Map<string, int>())
        print(several.Where(x => (x["z"] ?? 0) > 0))
        print(Plus(base)["z"] ?? 0)
        """;

    private static readonly string[] MapsPrint =
    [
        "made 103",
        "over",
        "made 104", // the copy keeps what it had (M3)
        "changed",
        "made 106",
        "by key",
        "made 8!",
        "none",
        "328350", // 100 entries, which grow the map from 8 slots to 128
        "made 2",
        "Box { Name = other, Tags = [made 1: made 2] }",
        "[made 9]",
        "blue",
        "[made 1: green]",
        "made 100", // the lambda's copy of `names` (F15)
        "minus one", // an `int` key widened to the `long` of the map (T8)
        "7",
        "8",
        "0",
        "yes",
        "no",
        "9",
        "0",
        "[]",
        "[1: b]", // a write over a key keeps one entry
        "xy", // a value read from its own key and written back to it
        "3", // a map in a union
        "none",
        "v49", // a `mut` parameter whose block the callee replaced as it grew
        "v0",
        "one", // a lambda keeps the block it read while the variable grows
        "v1",
        "[]", // a copy written to inside a function, the argument as it was
        "[z: 26]",
        "1", // keys equal by their bytes, a literal's and a joined string's, whose count carries the mark of a block
        "2",
        "3", // the empty string
        "4",
        "5", // a negative `short`, widened with its sign
        "7",
        "smile", // a `char` beyond 16 bits
        "1", // a map of maps written through a copy of its entry
        "2",
        "xy", // a map in a data value and in `with`
        "[7: [1, 2]]",
        "[3: [1: 2]]",
        "1", // a write into a nullable map known not null
        "[a: 1]",
        "changed", // a map through a generic function
        "[ann: Pro]",
        "[[z: 26]]",
        "26",
    ];

    // a map's members, its loops, its keys and its nullable values (M9, C6, M10; section 4, the owner, 2026-10-30): `Count`,
    // `ContainsKey`, `Remove` of an entry whose value a variable holds and of one a copy holds, a `Remove` whose result nothing holds,
    // removals and writes over many rounds, whose slots are taken again, `Clear` of a block the map alone holds and of one a copy
    // holds, loops with one name and two, a `break` and a `continue`, a write, a `Remove` and a `Clear` inside a loop over the same map,
    // the names read after them, keys of enums, `data` values, lists, a type that holds itself and a time, and values of a union and
    // function values; the texts print one entry, since the order of several differs between runs (M10)
    private const string MapMembers = """
        data P(int X, string Name)
        data Tag(string? Note, List<int> Ids)
        data Tree(int V, List<Tree> Kids)
        enum Tier { Free, Pro }
        data Pt(double X)
        data Samples(List<double> Xs)
        data Maybes(List<double?> Xs)

        void ShowEntry(Entry<string, List<int>> entry) {
            print(entry.Value.Count)
        }

        T? ValueAt<T>(Map<string, T> src, string k) => src[k]

        int Twice<T>(T x) {
            mut tm = Map<string, T>()
            tm["a"] = x
            tm["b"] = x
            tm.Remove("a")
            return tm.Count
        }

        string Made(int n) => "made {n}"

        int Sum(Map<int, int> sm) {
            mut acc = 0
            for a, b in sm {
                acc = acc + a * 1000 + b
            }
            return acc
        }

        mut m = Map<string, string>()
        print(m.Count)
        print(m.ContainsKey("a"))
        print(m.Remove("a") ?? "none")
        for i in 0..<20 {
            m[Made(i)] = Made(i + 100)
        }
        print(m.Count)
        print(m.ContainsKey(Made(3)))
        held = m[Made(3)] ?? "none"
        removed = m.Remove(Made(3)) ?? "none"
        print(m.Count)
        print(m.ContainsKey(Made(3)))
        print(m[Made(3)] ?? "none")
        print(m.Remove(Made(3)) ?? "none")
        m[Made(3)] = "back"
        print(m[Made(3)] ?? "none")
        print(m.Count)

        // a `Remove` from a map a copy holds: the copy keeps its entry (M3)
        copy = m
        m.Remove(Made(4))
        print(copy[Made(4)] ?? "none")
        print(m[Made(4)] ?? "none")
        print(copy.Count)
        print(m.Count)
        m.Clear()
        print(removed)
        print(held)
        made = Made(5)
        m[made] = made
        print(m.Remove(m[made] ?? "") ?? "none")
        print(m.Count)

        // removals and writes, round after round
        mut ints = Map<int, int>()
        for round in 0..<50 {
            for i in 0..<100 {
                ints[i] = round
            }
            for i in 0..<100 {
                if i % 3 != 0 {
                    ints.Remove(i)
                }
            }
        }
        print(ints.Count)
        mut found = 0
        for i in 0..<100 {
            if ints.ContainsKey(i) {
                found = found + 1
            }
        }
        print(found)
        print(ints[99] ?? -1)
        print(ints[98] ?? -1)
        mut left = 0
        for k, v in ints {
            left = left + 1 + v - 49
        }
        print(left)

        // `Clear` of a block a copy holds and of one the map alone holds
        mut c = Map<string, List<int>>()
        mut l = List<int>()
        l.Add(1)
        c["a"] = l
        c["b"] = l
        other = c
        c.Clear()
        print(c.Count)
        print(other.Count)
        c["x"] = l
        print(c)
        mut own = Map<int, string>()
        own[1] = Made(1)
        own.Clear()
        print(own)
        own[2] = Made(2)
        print(own)
        mut none = Map<int, int>()
        none.Clear()
        print(none.Count)

        // loops, with one name and with two
        mut sums = Map<int, int>()
        for i in 0..<10 {
            sums[i] = i * 2
        }
        print(Sum(sums))
        mut total = 0
        for e in sums {
            total = total + e.Key + e.Value
        }
        print(total)
        for k, v in Map<int, int>() {
            print("never")
        }
        mut reached = 0
        for k, v in sums {
            if k == 3 {
                continue
            }
            reached = reached + 1
        }
        print(reached)
        mut seen = 0
        for k, v in sums {
            if k == 3 {
                continue
            }
            if seen == 5 {
                break
            }
            seen = seen + 1
        }
        print(seen)

        // the loop walks the map as it was when it started (C6): a `Remove`, a write and a `Clear` inside it
        mut walked = 0
        for k, v in sums {
            sums.Remove(k)
            sums[k + 100] = v
            walked = walked + 1
        }
        print(walked)
        print(sums.Count)
        print(sums.ContainsKey(105))
        mut cleared = 0
        for e in sums {
            sums.Clear()
            cleared = cleared + e.Key + e.Value
        }
        print(cleared)
        print(sums.Count)
        mut words = Map<string, string>()
        for i in 0..<10 {
            words[Made(i)] = Made(i * 2)
        }
        mut bytes = 0
        for k, v in words {
            words.Remove(k)
            words.Clear()
            bytes = bytes + k.Bytes.Count + v.Bytes.Count
        }
        print(bytes)

        // keys: an enum, `data` values equal by content, lists equal by their items, a type that holds itself, a time
        mut tiers = Map<Tier, int>()
        tiers[Tier.Pro] = 2
        tiers[Tier.Free] = 1
        print(tiers[Tier.Pro] ?? 0)
        mut points = Map<P, string>()
        points[P(1, Made(1))] = "one"
        points[P(2, "b")] = "two"
        print(points[P(1, "made 1")] ?? "none")
        print(points[P(1, "made 2")] ?? "none")
        points[P(1, Made(1))] = "uno"
        print(points.Count)
        print(points[P(1, "made 1")] ?? "none")
        mut lists = Map<List<int>, int>()
        mut k1 = List<int>()
        k1.Add(1)
        k1.Add(2)
        lists[k1] = 12
        mut k2 = List<int>()
        k2.Add(1)
        k2.Add(2)
        print(lists[k2] ?? 0)
        k2.Add(3)
        print(lists[k2] ?? 0)
        print(lists[k2[0..<2]] ?? 0)
        lists[List<int>()] = 5
        print(lists[List<int>()] ?? 0)
        k1.Add(9)
        print(lists[k1] ?? 0)
        print(lists[k2[0..<2]] ?? 0)
        mut tags = Map<Tag, int>()
        tags[Tag(null, k1)] = 1
        tags[Tag("n", k1)] = 2
        print(tags[Tag(null, k1)] ?? 0)
        print(tags[Tag("n", k1)] ?? 0)
        print(tags[Tag("m", k1)] ?? 0)
        mut trees = Map<Tree, int>()
        mut kids = List<Tree>()
        kids.Add(Tree(2, List<Tree>()))
        trees[Tree(1, kids)] = 7
        print(trees[Tree(1, kids)] ?? 0)
        print(trees[Tree(1, List<Tree>())] ?? 0)
        mut times = Map<duration, int>()
        times[90min] = 1
        print(times[90min] ?? 0)

        // nullable values: a missing entry and a null one read alike
        mut maybe = Map<string, int?>()
        maybe["a"] = null
        maybe["b"] = 2
        print(maybe.ContainsKey("a"))
        print(maybe["a"] ?? -1)
        print(maybe["c"] ?? -1)
        print(maybe["b"] ?? -1)
        print(maybe.Remove("b") ?? -1)
        print(maybe.Remove("a") ?? -1)
        print(maybe.Count)
        mut notes = Map<int, string?>()
        notes[1] = Made(1)
        notes[2] = null
        print(notes[1] ?? "null")
        print(notes[2] ?? "null")
        print(notes.Remove(1) ?? "null")
        print(notes)

        // `double` and `float` keys, alone and in a field, as C#'s `double.Equals`: NaN finds NaN, a NaN of other bits among them, and
        // -0.0 finds 0.0
        double z = 0.0
        nan = z / z
        mut reals = Map<double, string>()
        reals[nan] = "nan"
        reals[z] = "zero"
        reals[-z] = "minus zero"
        print(reals.Count)
        print(reals[nan] ?? "none")
        print(reals[-nan] ?? "none")
        print(reals[z] ?? "none")
        print(reals.ContainsKey(-z))
        mut floats = Map<float, int>()
        floats[float(nan)] = 1
        floats[float(-z)] = 2
        print(floats[float(z)] ?? 0)
        print(floats[float(nan)] ?? 0)
        mut pts = Map<Pt, int>()
        pts[Pt(nan)] = 1
        pts[Pt(-z)] = 2
        print(pts[Pt(nan)] ?? 0)
        print(pts[Pt(z)] ?? 0)
        print(pts.Count)

        // a list of `double` or `float` items in a key and in a `data` value, as C#'s `Equals`: NaN equal to NaN, a NaN of other bits
        // among them, and -0.0 to 0.0, so the key is found again and the value equals itself, while two lists alone compare by IEEE's
        // `==` (section 4, the owner, 2026-10-30, "Equals inside data/keys")
        mut ws = List<double>()
        ws.Add(nan)
        ws.Add(z)
        mut vs = List<double>()
        vs.Add(-nan)
        vs.Add(-z)
        mut byList = Map<List<double>, string>()
        byList[ws] = "found"
        print(byList[vs] ?? "none")
        mut bySamples = Map<Samples, int>()
        bySamples[Samples(ws)] = 1
        bySamples[Samples(vs)] = 2
        print(bySamples.Count)
        print(Samples(ws) == Samples(vs))
        print(ws == vs)
        mut fls = List<float>()
        fls.Add(float(nan))
        mut flls = List<List<float>>()
        flls.Add(fls)
        mut byLists = Map<List<List<float>>, int>()
        byLists[flls] = 3
        print(byLists[flls] ?? 0)

        // keys of a nullable type, `null` among them, and lists of nullable items: `null` equal to `null` alone (N10), a `double?` key's
        // value and a `double?` item's in a `data` value as C#'s `Equals`, NaN equal to NaN and -0.0 to 0.0, and two lists alone by IEEE's
        // `==` (section 4, the owner, 2026-10-30, "As plain double"; for the other types an assumption there)
        mut byMaybe = Map<int?, string>()
        byMaybe[null] = Made(0)
        byMaybe[1] = "one"
        int? noKey = null
        print(byMaybe[noKey] ?? "missing")
        print(byMaybe[1] ?? "missing")
        print(byMaybe[2] ?? "missing")
        print(byMaybe.Count)
        print(byMaybe.Remove(1) ?? "missing")
        print(byMaybe)
        mut byNote = Map<string?, int>()
        byNote[Made(1)] = 1
        byNote[null] = 2
        print(byNote[Made(1)] ?? 0)
        print(byNote[null] ?? 0)
        mut byReal = Map<double?, int>()
        byReal[nan] = 1
        byReal[null] = 2
        byReal[-z] = 3
        print(byReal[-nan] ?? 0)
        print(byReal[null] ?? 0)
        print(byReal[z] ?? 0)
        print(byReal.Count)
        mut maybes = List<double?>()
        maybes.Add(nan)
        maybes.Add(null)
        print(maybes == maybes)
        print(Maybes(maybes) == Maybes(maybes))
        mut nulls = List<double?>()
        nulls.Add(null)
        nulls.Add(-z)
        mut zeros = List<double?>()
        zeros.Add(null)
        zeros.Add(z)
        print(nulls == zeros)

        // the entry, a value of `Entry<K, V>`: kept in a list, read in a lambda, passed and compared, past a `Clear` of the map
        mut book = Map<string, List<int>>()
        mut pages = List<int>()
        pages.Add(1)
        book[Made(7)] = pages
        mut kept = List<Entry<string, List<int>>>()
        for e in book {
            kept.Add(e)
            book.Clear()
            kept.Add(Entry(e.Key, e.Value))
            kept.Add(e with { Value = List<int>() })
            f = () => e.Key
            print(f())
            ShowEntry(e)
            print(e == e)
        }
        print(kept)
        print(book.Count)

        // an entry a program makes and copies (section 4, the owner, 2026-10-30, "Both, as a data type")
        pair = Entry(Made(1), 2)
        print(pair)
        print(pair == Entry("made 1", 2))
        print(pair with { Value = 3 })

        // values of a type parameter, `T?` of a nullable `T` being `T` (N11)
        mut ages = Map<string, int?>()
        ages["a"] = null
        ages["b"] = 2
        print(ValueAt(ages, "a") ?? -1)
        print(ValueAt(ages, "b") ?? -1)
        print(ValueAt(ages, "c") ?? -1)
        mut names = Map<string, string>()
        names["x"] = Made(9)
        print(ValueAt(names, "x") ?? "none")
        print(Twice(Made(8)))
        print(Twice(List<int>()))

        // values of a union and function values: `taken` and `f` read and kept past a write over their key and a `Clear`, `gone` and
        // `g` removed after that write and kept past the `Clear` (N1; section 4, the owner, 2026-10-30, "Nullable form, as Option")
        mut mixed = Map<string, int | string>()
        mixed["n"] = 5
        mixed["s"] = Made(6)
        taken = mixed["s"]
        mixed["s"] = Made(7)
        gone = mixed.Remove("s")
        mixed.Clear()
        print(taken ?? 0)
        print(gone ?? 0)
        suffix = Made(8)
        mut ops = Map<string, (int) => string>()
        ops["tag"] = x => "{x} {suffix}"
        f = ops["tag"]
        ops["tag"] = x => "{x}"
        g = ops.Remove("tag")
        ops.Clear()
        if f != null {
            print(f(1))
        }
        if g != null {
            print(g(2))
        }
        print(ops.Count)
        """;

    private static readonly string[] MapMembersPrint =
    [
        "0", // a map without a block
        "false",
        "none",
        "20",
        "true",
        "19", // a `Remove`
        "false",
        "none",
        "none", // a second `Remove` of the key
        "back",
        "20",
        "made 104", // a copy keeps the entry a `Remove` took out of the map (M3)
        "none",
        "20",
        "19",
        "made 103", // the value `Remove` gave, after a `Clear` of the map
        "made 103", // the value a read gave
        "made 5", // a `Remove` whose key is a value read from the map, the key's block and the value's one block
        "0",
        "34", // the multiples of 3 below 100
        "34",
        "49",
        "-1",
        "34", // a loop over the entries the removals left, past the slots they marked
        "0", // a `Clear` of a block a copy holds
        "2",
        "[x: [1]]",
        "[]", // a `Clear` of a block the map alone holds
        "[2: made 2]",
        "0",
        "45090", // a loop with two names
        "135", // a loop with one
        "9", // a `continue`
        "5", // and a `break` after five entries, whatever the order of the slots
        "10", // a loop that removes and writes the map it walks
        "10",
        "true",
        "1135", // a loop that clears the map it walks, the keys from 100 to 109 and the values from 0 to 18
        "0",
        "125", // the names read after a `Remove` and a `Clear` of the map the loop walks
        "2", // an enum key
        "one", // `data` keys equal by content, a joined string's and a literal's
        "none",
        "2",
        "uno",
        "12", // list keys equal by their items
        "0",
        "12", // a part of a list
        "5", // a list without items
        "0", // the map's key is a value of its own (M3): `k1` changed, and no entry is found under its items
        "12", // and the entry is still found under the items the key had
        "1", // a `data` key with a nullable field and a list
        "2",
        "0",
        "7", // a key of a type that holds itself through a list
        "0",
        "1", // a `duration` key
        "true", // a null entry
        "-1",
        "-1",
        "2",
        "2",
        "-1",
        "0",
        "made 1",
        "null",
        "made 1",
        "[2: null]",
        "2", // `double` keys: NaN, and 0.0 written over by -0.0
        "nan",
        "nan",
        "minus zero",
        "true",
        "2", // `float` keys
        "1",
        "1", // a `data` key with a `double` field
        "2",
        "2",
        "found", // a list key with a NaN and -0.0 among its items
        "1", // a `data` key that holds such a list
        "true",
        "false", // the two lists alone, by IEEE's `==`
        "3", // a list of lists of `float` items as a key
        "made 0", // an `int?` key: `null` finds `null`
        "one",
        "missing",
        "2",
        "one",
        "[null: made 0]",
        "1", // a `string?` key
        "2",
        "1", // a `double?` key: NaN finds NaN, `null` finds `null`, 0.0 finds -0.0
        "2",
        "3",
        "3",
        "false", // a `List<double?>` alone, by IEEE's `==`
        "true", // the same list in a `data` value, as C#'s `Equals`
        "true", // `null` equal to `null`, -0.0 to 0.0
        "made 7", // the entry read in a lambda, passed and compared, after a `Clear` of the map
        "1",
        "true",
        "[Entry { Key = made 7, Value = [1] }, Entry { Key = made 7, Value = [1] }, Entry { Key = made 7, Value = [] }]", // one made, one copied
        "0",
        "Entry { Key = made 1, Value = 2 }",
        "true",
        "Entry { Key = made 1, Value = 3 }",
        "-1", // values of a type parameter
        "2",
        "-1",
        "made 9",
        "1",
        "1",
        "made 6", // values of a union and function values, read and removed
        "made 7",
        "1 made 8",
        "2",
        "0",
    ];

    // `AddRange` and `Reverse` (X9): a list appended to itself, beside a copy and alone, a list made for the call, a list of one item, a
    // path of fields beside a copy of the data value; `IndexOf` of an item and of a run (X9), on a list of lists (F13), of `double` items
    // by IEEE's `==` and of `data` items as D3 compares them (M9); the searches of a string made while the program runs, with arguments
    // made in the call and read from a variable, a field and an item, and of `char`s of three and four bytes (X1); a list of bytes that
    // shares a string's block, grown while the string keeps its bytes (M3); `AddRange` of a list read from an item and from a field; a
    // list of `int`s appended to itself in its room and grown, the block it alone holds with the argument (`ListWithin`), then beside a
    // copy with another argument, which copies the block (M3); and more than `SmallCopy`'s bytes of `int`s and of strings appended, to
    // another list and to the list itself
    private const string Searches = """
        data Bag(List<string> Items)
        data P(string Name, double X)

        string Made(int n) => "made {n}"

        mut words = [Made(0), Made(1)]
        copy = words
        words.AddRange(words)
        print(words)
        print(copy)
        mut alone = List<string>()
        for i in 0..<3 {
            alone.Add(Made(i + 2))
        }
        alone.AddRange(alone)
        print(alone)
        alone.AddRange(List<string>())
        alone.AddRange([Made(5)])
        print(alone.Count)
        held = alone
        alone.Reverse()
        print(alone)
        print(held)
        alone.Reverse()
        print(alone == held)
        mut one = [Made(9)]
        one.Reverse()
        print(one)
        mut bag = Bag([Made(6)])
        other = bag
        bag.Items.AddRange(bag.Items)
        bag.Items.Reverse()
        print(bag.Items)
        print(other.Items)

        mut grid = [[1], [2, 3]]
        grid.AddRange([[4]])
        grid.AddRange(grid)
        print(grid)
        print(grid.IndexOf([2, 3]) ?? -1)
        print(grid.IndexOf([[4], [1]]) ?? -1)
        print(grid.IndexOf([[4], [2]]) ?? -1)
        double z = 0.0
        nan = z / z
        ds = [1.0, nan, -z]
        print(ds.IndexOf(nan) ?? -1)
        print(ds.IndexOf(z) ?? -1)
        print(ds.IndexOf([nan]) ?? -1)
        ps = [P(Made(7), nan), P(Made(8), 1.0)]
        print(ps.IndexOf(P(Made(7), nan)) ?? -1)
        print(ps.IndexOf(P(Made(8), 2.0)) ?? -1)
        print(words.IndexOf(Made(1)) ?? -1)
        print(words.IndexOf([Made(1), Made(0)]) ?? -1)

        s = "{Made(1)}-{Made(2)}"
        print(s.IndexOf("-") ?? -1)
        print(s.IndexOf(Made(2)) ?? -1)
        print(s.Contains(Made(3)))
        print(s.StartsWith(Made(1)))
        print(s.EndsWith('2'))
        print(s.IndexOf('ä') ?? -1)
        mut bs = s.Bytes
        bs.AddRange("!".Bytes)
        print(bs.IndexOf(byte(33)) ?? -1)
        print(bs.IndexOf("e 2!".Bytes) ?? -1)
        print(s)
        needle = Made(2)
        print(s.IndexOf(needle) ?? -1)
        print(s.StartsWith(words[1]))
        print(s.Contains(bag.Items[0]))
        mut flat = [0]
        flat.AddRange(grid[1])
        print(flat)
        mut more = [Made(3)]
        more.AddRange(bag.Items)
        print(more)
        t = "a€😀"
        euro = '€'
        print(t.IndexOf(euro) ?? -1)
        print(t.IndexOf('😀') ?? -1)
        print(t.Contains('😁'))
        mut ns = List<int>()
        ns.Add(1)
        ns.Add(2)
        ns.AddRange(ns)
        print(ns)
        ns.AddRange(ns)
        print(ns)
        seen = ns
        ns.AddRange([3])
        print(ns)
        print(seen)
        mut wide = [0]
        for i in 0..<600 {
            wide.Add(i)
        }

        mut far = [-1]
        far.AddRange(wide)
        print(far.Count)
        print(far[2] + far[601])
        wide.AddRange(wide)
        print(wide.Count)
        print(wide[601])
        print(wide[1200] + wide[1201])
        mut many = List<string>()
        for i in 0..<130 {
            many.Add(Made(i))
        }

        many.AddRange(many)
        print(many.Count)
        print(many[130] == many[0])
        print(many[259])
        """;

    private static readonly string[] SearchesPrint =
    [
        "[made 0, made 1, made 0, made 1]", // a list appended to itself beside a copy, which keeps its items (M3)
        "[made 0, made 1]",
        "[made 2, made 3, made 4, made 2, made 3, made 4]", // a list it alone holds, appended to itself
        "7",
        "[made 5, made 4, made 3, made 2, made 4, made 3, made 2]", // reversed beside a copy, which keeps its order
        "[made 2, made 3, made 4, made 2, made 3, made 4, made 5]",
        "true",
        "[made 9]",
        "[made 6, made 6]", // through a field, beside a copy of the data value
        "[made 6]",
        "[[1], [2, 3], [4], [1], [2, 3], [4]]",
        "1", // an item of a list of lists
        "2", // a run of it
        "-1",
        "-1", // NaN is no item of a list of `double`: IEEE's `==`
        "2", // 0.0 is -0.0
        "-1",
        "0", // a `data` item with a NaN field is equal to itself (D3)
        "-1",
        "1",
        "1",
        "6",
        "7",
        "false",
        "true",
        "true",
        "-1",
        "13", // a list of bytes that shares the string's block, grown
        "10",
        "made 1-made 2", // the string keeps its bytes (M3)
        "7",
        "true",
        "false",
        "[0, 2, 3]",
        "[made 3, made 6, made 6]",
        "1", // a `char` of three bytes
        "4", // of four
        "false", // a `char` whose four bytes differ from the string's in the last
        "[1, 2, 1, 2]", // appended in its room
        "[1, 2, 1, 2, 1, 2, 1, 2]", // grown
        "[1, 2, 1, 2, 1, 2, 1, 2, 3]", // beside a copy, another argument: the block copied (M3)
        "[1, 2, 1, 2, 1, 2, 1, 2]",
        "602", // 601 `int`s, past `SmallCopy`
        "599",
        "1202", // the list itself, past `SmallCopy`
        "0",
        "1197",
        "260", // strings, past `SmallCopy`, appended to the list itself
        "true",
        "made 129",
    ];

    // `Insert` and `RemoveAt` (X11): an item inserted beside a copy, which keeps its items (M3), and one read from the list it goes into,
    // which `Insert` holds before the list moves (M7); the item `RemoveAt` gives, kept, printed and dropped, from a list beside a copy;
    // a list it alone holds grown by inserts at the end and at the front and emptied from its middle; through a path of fields beside a
    // copy of the data value, with an item read from the same path; and a list of lists, whose item is a block
    private const string Edits = """
        data Bag(List<string> Items)

        string Made(int n) => "made {n}"

        mut words = [Made(1), Made(3)]
        held = words
        words.Insert(1, Made(2))
        print(words)
        print(held)
        words.Insert(0, words[2])
        print(words)
        gone = words.RemoveAt(1)
        print(gone)
        print(words)
        copy = words
        print(words.RemoveAt(2))
        print(copy)
        words.RemoveAt(0)
        print(words)
        mut alone = List<string>()
        for i in 0..<5 {
            alone.Insert(alone.Count, Made(i))
        }
        for i in 0..<5 {
            alone.Insert(0, Made(10 + i))
        }
        print(alone.Count)
        print(alone[0])
        print(alone[9])
        mut total = 0
        while alone.Count > 0 {
            s = alone.RemoveAt(alone.Count / 2)
            total = total + s.Bytes.Count
        }
        print(total)
        mut bag = Bag([Made(6)])
        other = bag
        bag.Items.Insert(0, bag.Items[0])
        print(bag.Items)
        print(other.Items)
        print(bag.Items.RemoveAt(1))
        mut grid = [[1], [2, 3]]
        grid.Insert(1, grid[1])
        print(grid)
        row = grid.RemoveAt(0)
        print(row)
        print(grid)
        """;

    private static readonly string[] EditsPrint =
    [
        "[made 1, made 2, made 3]", // inserted beside a copy, which keeps its items (M3)
        "[made 1, made 3]",
        "[made 3, made 1, made 2, made 3]", // the item read from the list before it moves
        "made 1",
        "[made 3, made 2, made 3]",
        "made 3", // removed from a list beside a copy
        "[made 3, made 2, made 3]",
        "[made 2]", // an item given and dropped
        "10",
        "made 14",
        "made 4",
        "65", // five items of 6 bytes and five of 7
        "[made 6, made 6]", // through a field, beside a copy of the data value
        "[made 6]",
        "made 6",
        "[[1], [2, 3], [2, 3]]",
        "[1]",
        "[[2, 3], [2, 3]]",
    ];

    // The sorts of X8: a list of strings sorted beside a copy, which keeps its order (M3), and one it alone holds, longer than a run,
    // sorted stable and unstable; `SortBy` with keys the call makes, strings let go of after the sort, with a key that reads a copy of
    // the list it sorts, which the lambda holds (F11), so that the sort copies its block, and on a list of one item; and a sort through a
    // field of a data value beside a copy
    private const string Sorts = """
        data Bag(List<string> Items)

        string Made(int n) => "made {n}"

        mut words = [Made(3), Made(1), Made(2), Made(1)]
        held = words
        words.Sort()
        print(words)
        print(held)
        mut many = List<string>()
        for i in 0..<45 {
            many.Add(Made((i * 7) % 45))
        }

        mut other = many
        many.Sort()
        other.SortUnstable()
        print(many == other)
        print(many[0])
        print(many[44])
        mut keyed = [Made(2), Made(10), Made(1)]
        keyed.SortBy(x => Made(x.Bytes.Count))
        print(keyed)
        mut own = [3, 1, 2]
        same = own
        own.SortBy(x => same.Count - x)
        print(own)
        print(same)
        mut one = [Made(9)]
        one.SortBy(x => x)
        print(one)
        mut bag = Bag([Made(2), Made(1)])
        copy = bag
        bag.Items.Sort()
        print(bag.Items)
        print(copy.Items)
        """;

    private static readonly string[] SortsPrint =
    [
        "[made 1, made 1, made 2, made 3]", // sorted beside a copy, which keeps its order (M3)
        "[made 3, made 1, made 2, made 1]",
        "true",
        "made 0",
        "made 9",
        "[made 2, made 1, made 10]", // by the keys made 6, made 7 and made 6, of items of 6, 7 and 6 bytes, equal keys in their order
        "[3, 2, 1]", // by keys of 0, 2 and 1, the block the lambda holds copied first
        "[3, 1, 2]",
        "[made 9]",
        "[made 1, made 2]", // through a field, beside a copy of the data value
        "[made 2, made 1]",
    ];

    // The trims, splits, replaces, changes of case and joins of X3 to X6 on strings made while the program runs, each source given a
    // new value after its result is taken, with the result printed after that: a trim that copies, one that keeps the whole string,
    // which shares it, and one of a literal, which keeps its bytes in place, a trim of a `char` from the start and from the end, and
    // the ASCII trims of the start and of the end; a
    // split into copies, into the whole string and of a literal, an item of a split read after its list is gone; a replace that finds
    // nothing, which shares the string, one with arguments made in the call, one into an empty string and one into the variable it
    // reads, and a replace of a `char` by a `char` of three bytes into the variable it reads and one that finds nothing; a change of
    // case that changes nothing and one that changes the string, by ASCII's letters and by Unicode's mapping, which grows it; a join of a list in a field of a data value given a new value, of a
    // list made for the call, of items whose text is made for the join (A4), and with a `char` separator read from a variable and
    // written in the call; and a cut of X2 that copies, one that keeps the whole string, one of a literal, one of nothing and one
    // through a field, and a parse and a decode (X7, H7) of a variable given a new value after it, of a cut made in the call and of a
    // field, and a parse of a `double`, a `float` and a `decimal` of the same and of an interpolation, the data value of the field
    // given a new value after its cut, its decode and its parse
    private const string Pieces = """
        data Bag(List<string> Items)
        data Name(string Value)

        string Made(int n) => "made {n}"

        mut t = "  {Made(1)}\t"
        a = t.Trim()
        t = Made(2)
        print(a)
        mut w = Made(3)
        b = w.Trim()
        w = Made(4)
        print(b)
        print("  lit  ".Trim())
        print("x{Made(5)}xx".Trim('x'))
        mut q = "\u3000{Made(6)}\u00A0 "
        print(q.TrimAscii())
        q = q.Trim()
        print(q)
        name = Name("  {Made(7)} ")
        start = name.Value.TrimStart()
        end = name.Value.TrimEnd()
        print("[{start}]")
        print("[{end}]")
        mut v = "xx{Made(8)}xx"
        lead = v.TrimStart('x')
        tail = v.TrimEnd('x')
        v = Made(0)
        print(lead)
        print(tail)
        mut z = "  {Made(9)}  "
        front = z.TrimStartAscii()
        back = z.TrimEndAscii()
        z = Made(0)
        print("[{front}]")
        print("[{back}]")

        mut s = "{Made(1)},{Made(2)},"
        parts = s.Split(',')
        s = Made(0)
        print(parts)
        print(parts.Count)
        mut s2 = Made(8)
        whole = s2.Split(";")
        s2 = Made(9)
        print(whole)
        print("a b".Split(' '))
        first = "{Made(1)}:{Made(2)}".Split(':')[0]
        print(first)
        print("{Made(3)}::".Split("::"))

        mut r = Made(7)
        same = r.Replace("zz", "y")
        r = Made(8)
        print(same)
        print(r.Replace("made", "M"))
        print(r.Replace(Made(8), Made(9)))
        none = ""
        gone = r.Replace(Made(8), none)
        print("[{gone}]")
        print(r.Replace(' ', "_"))
        r = r.Replace('e', "ee")
        print(r)
        r = r.Replace('e', '€')
        print(r)
        print(r.Replace('z', 'y'))

        mut u = Made(1)
        low = u.ToLowerAscii()
        u = Made(2)
        print(low)
        up = low.ToUpperAscii()
        print(up)
        print(up.ToLowerAscii())

        mut greek = "ŉΣ{Made(3)}xΣ"
        lowered = greek.ToLower()
        greek = Made(4)
        print(lowered)
        raised = lowered.ToUpper()
        print(raised)
        print(raised.ToUpper())

        mut bag = Bag([Made(1), Made(2)])
        j = string.Join(", ", bag.Items)
        bag = Bag([Made(3)])
        print(j)
        print(string.Join("-", [1, 2, 3]))
        print(string.Join(Made(0), bag.Items))
        words = [Made(4), Made(5)]
        print(string.Join(Made(0), words))
        print(string.Join("+", "{Made(1)} {Made(2)}".Split(' ')))
        print(string.Join("; ", [[1], [2, 3]]))
        print(string.Join(",", [true, false]))
        sep = '€'
        print(string.Join(sep, words))
        print(string.Join(';', [1, 2]))
        empty = string.Join(", ", List<string>())
        print("[{empty}]")

        mut cut = " {Made(9)}ä"
        piece = cut.Substring(1, 6)
        cut = Made(0)
        print(piece)
        print(piece.Substring(0, piece.Bytes.Count))
        print("lit cut".Substring(4, 3))
        print("[{Made(1).Substring(3, 0)}]")
        mut named = Name("{Made(2)}ä")
        inField = named.Value.Substring(5, 3)
        named = Name("{Made(2)}ä")
        print(inField)
        mut digits = " {40 + 2}\t"
        long | ParseError number = long.Parse(digits)
        digits = Made(0)
        print(number)
        byte | ParseError half = byte.Parse(Made(1).Substring(5, 1))
        print(half)
        Bytes | HexError hexed = Hex.Decode("{Made(1).Substring(5, 1)}f")
        print(hexed)
        Bytes | HexError wrong = Hex.Decode(named.Value)
        named = Name("{Made(2)}ä")
        print(wrong)
        mut real = " {1}.5e1 "
        double | ParseError scaled = double.Parse(real)
        real = Made(0)
        print(scaled)
        float | ParseError single = float.Parse(Made(1).Substring(5, 1))
        print(single)
        decimal | ParseError money = decimal.Parse("-{Made(2).Substring(5, 1)}.50")
        print(money)
        double | ParseError fielded = double.Parse(named.Value)
        named = Name(Made(0))
        print(fielded)
        """;

    private static readonly string[] PiecesPrint =
    [
        "made 1", // a trim that copies, its source given a new value
        "made 3", // a trim that keeps the whole string shares it
        "lit", // a literal's bytes in place
        "made 5",
        "\u3000made 6\u00A0", // the ASCII form keeps whitespace outside ASCII (X4)
        "made 6", // into the variable it reads
        "[made 7 ]",
        "[  made 7]",
        "made 8xx", // a `char` from the start
        "xxmade 8", // from the end
        "[made 9  ]", // the ASCII form of the start, its source given a new value
        "[  made 9]", // of the end
        "[made 1, made 2, ]", // copies, an empty piece kept
        "3",
        "[made 8]", // the whole string, shared
        "[a, b]",
        "made 1", // an item read from a list that is gone after the statement
        "[made 3, ]",
        "made 7", // a replace that finds nothing shares the string
        "M 8",
        "made 9",
        "[]",
        "made_8",
        "madee 8", // into the variable it reads
        "mad€€ 8", // a `char` of one byte by one of three
        "mad€€ 8", // a `char` it does not find
        "made 1", // a change of case that changes nothing shares the string
        "MADE 1",
        "made 1",
        "ŉσmade 3xς", // a change of case by Unicode's mapping, its source given a new value, a sigma that ends a word lowered to `ς`
        "ʼNΣMADE 3XΣ", // a string that grows, `ŉ` raised to two code points
        "ʼNΣMADE 3XΣ", // one that changes nothing shares the string
        "made 1, made 2", // the field's list, its data value given a new value after the join
        "1-2-3",
        "made 3",
        "made 4made 0made 5",
        "made+1+made+2",
        "[1]; [2, 3]",
        "true,false",
        "made 4€made 5", // a `char` separator
        "1;2",
        "[]",
        "made 9", // a cut that copies, its source given a new value
        "made 9", // the whole string, shared
        "cut", // a literal's bytes in place
        "[]",
        "2ä", // through a field, its data value given a new value
        "42", // a parse of a variable given a new value after it
        "1",
        "[31]",
        "invalid digit at 0", // a decode of a field
        "15", // a parse of a `double` from a variable given a new value after it
        "1", // of a `float` from a cut that is gone after the statement
        "-2.50", // of a `decimal` from an interpolation
        "invalid digit", // of a field
    ];

    // `xs[i] = v` (M9, M4; section 4, the owner, 2026-10-30, "As C# and Rust"): a write into a list a copy holds (M3), an item read from
    // the list it is written into, over another item and over itself, a value that changes the list through a `mut` argument before the
    // write (M4), a `mut` parameter, an index of a narrow type, a list of lists, a list known not null, and a value made before the index
    // (M4); then `==` on two lists, which reads both while a call can change one (M7)
    private const string ListWrites = """
        string Made(int n) => "made {n}"

        int Swap(mut List<int> t) {
            t = List<int>()
            t.Add(5)
            return 7
        }

        void SetAll(mut List<string> t, string s) {
            for i in 0..<t.Count {
                t[i] = s
            }
        }

        List<int> Grown(mut List<int> t) {
            t.Add(9)
            return t
        }

        int Shown(string what, int n) {
            print("{what} {n}")
            return n
        }

        mut xs = List<int>()
        xs.Add(1)
        xs.Add(2)
        xs.Add(3)
        ys = xs
        xs[0] = 10
        print(xs)
        print(ys)
        xs[2] = xs[0] + xs[1]
        print(xs)
        mut ss = List<string>()
        ss.Add(Made(1))
        ss.Add(Made(2))
        ss[0] = ss[1]
        ss[1] = ss[1]
        print(ss)
        mut ls = List<List<string>>()
        ls.Add(ss)
        ls.Add(List<string>())
        ls[1] = ls[0]
        ls[0] = ls[0]
        ss[0] = "changed"
        print(ls)
        xs[0] = Swap(mut xs)
        print(xs)
        SetAll(mut ss, Made(9))
        print(ss)
        byte b = 1
        xs.Add(8)
        xs[b] = 9
        print(xs)
        mut List<string>? maybe = List<string>()
        if maybe != null {
            maybe.Add("a")
            maybe[0] = Made(3)
        }
        print(maybe)
        xs[Shown("index", 0)] = Shown("value", 4)
        print(xs)

        // `==` on two lists, by their counts and items, `double` items by IEEE's `==` (section 4, the owner, 2026-10-30, "By items, as Rust")
        print(xs == ys)
        mut same = List<int>()
        same.Add(4)
        same.Add(9)
        print(xs == same)
        print(xs != same)
        print(ls[0] == ls[1])
        double z = 0.0
        nan = z / z
        mut ds = List<double>()
        ds.Add(nan)
        print(ds == ds)
        mut zs = List<double>()
        zs.Add(z)
        mut ns = List<double>()
        ns.Add(-z)
        print(zs == ns)
        print(Grown(mut same) == same)
        print(List<List<int>>() == List<List<int>>())
        mut dds = List<List<double>>()
        dds.Add(ds)
        print(dds == dds)
        """;

    private static readonly string[] ListWritesPrint =
    [
        "[10, 2, 3]",
        "[1, 2, 3]", // the copy keeps its items (M3)
        "[10, 2, 12]",
        "[made 2, made 2]", // an item written over another and over itself
        "[[made 2, made 2], [made 2, made 2]]",
        "[7]", // the value first: `Swap` gave the variable a new list, and the write wrote it (M4)
        "[made 9, made 9]",
        "[7, 9]",
        "[made 3]",
        "value 4", // the value first, then the index (M4)
        "index 0",
        "[4, 9]",
        "false", // `==` on two lists
        "true",
        "false",
        "true",
        "false", // NaN unequal to NaN, as Rust's `Vec<f64>`
        "true", // -0.0 equal to 0.0
        "true", // a list a call changed, compared with the result the call gave
        "true",
        "false", // NaN unequal to NaN in the lists among the items too
    ];

    // a list and a map in a field, written through a path from a `mut` variable (M4, M5, M9) by each `mut` member, an item and an entry
    // written, `Add`, `Clear` and `Remove`: beside a copy taken before (M3), in a `mut` parameter, after a value that replaced the variable
    // (M4), nested, in a data type that holds itself, whose block another variable holds, with a key `Remove` reads from that block,
    // grown past its first block, and in a nullable field known not null (N3), of a plain value and of a block; and each field read by
    // `f.Get(value)` in the passes of a loop over `T.Fields` and kept past an assignment that replaces the value (T33), and each field
    // read by `f.Get(value)` into the value `T.Make` makes, kept past a change of the value it was read from (T33)
    private const string Fields = """
        data Store(List<string> Names, Map<string, string> Etags, int Hits)
        data Shelf(Store Main, string Label)
        data Node(string Name, List<string> Tags, Map<string, int> Counts, Node? Next)
        data Pocket(List<string>? Items, Map<string, int>? Counts)
        data Bag(List<int>? Xs, Bag? Next)

        void Tag(mut Store store, string name) {
            store.Names.Add(name)
            store.Etags[name] = "e-{name}"
        }

        string Reset(mut Store store) {
            store = Store(List<string>(), Map<string, string>(), 0)
            return "after"
        }

        T Remade<T>(T value) => T.Make(f => f.Get(value))

        void Keep<T>(mut T value, T replaced, T back) {
            for f in T.Fields {
                read = f.Get(value)
                value = replaced
                print(read)
                value = back
            }
        }

        mut s = Store(List<string>(), Map<string, string>(), 0)
        copy = s
        s.Names.Add("a")
        s.Etags["a"] = "e1"
        print(copy)
        print(s)
        Tag(mut s, "b")
        print(s.Names)
        print(s.Etags["b"] ?? "none")
        before = s
        s.Names.Clear()
        print(s.Names)
        print(before.Names)
        s.Names.Add("c")
        s.Etags["k"] = Reset(mut s)
        print(s.Etags)
        print(s.Names)
        mut shelf = Shelf(Store(List<string>(), Map<string, string>(), 0), "top")
        kept = shelf
        shelf.Main.Names.Add("x")
        shelf.Main.Etags["x"] = "y"
        print(shelf)
        print(kept)
        top = shelf
        shelf.Main.Names[0] = "z"
        shelf.Main.Etags.Clear()
        print(shelf)
        print(top)
        mut n = Node("a", List<string>(), Map<string, int>(), null)
        held = n
        n.Tags.Add("t")
        n.Counts["c"] = 1
        print(n.Tags)
        print(held.Tags)
        print(n.Counts)
        print(held.Counts)
        again = n
        n.Tags.Clear()
        print(n.Tags)
        print(again.Tags)
        old = n
        print(n.Counts.Remove("c") ?? 0)
        print(n.Counts)
        print(old.Counts)
        n.Counts[n.Name] = 3
        named = n
        print(n.Counts.Remove(n.Name) ?? 0)
        print(n.Counts)
        print(named.Counts)
        mut built = Node("k{n.Tags.Count}", List<string>(), Map<string, int>(), null)
        built.Counts[built.Name] = 4
        other = built
        print(built.Counts.Remove(built.Name) ?? 0)
        print(built.Counts)
        print(other.Counts)
        mut i = 0
        while i < 40 {
            s.Names.Add("n{i}")
            s.Etags["n{i}"] = "v{i}"
            i = i + 1
        }
        print(s.Names.Count)
        print(s.Etags["n39"] ?? "none")
        print(s.Etags["k"] ?? "none")
        written = s
        s.Names[0] = "w"
        print(s.Names[0])
        print(written.Names[0])
        mut p = Pocket(List<string>(), Map<string, int>())
        pc = p
        if p.Items != null {
            p.Items.Add("i")
            p.Items.Add("j")
        }
        if p.Counts != null {
            p.Counts["c"] = 2
        }
        print(p)
        print(pc)
        if p.Items != null {
            p.Items.Clear()
        }
        print(p.Items)
        if p.Counts != null {
            p.Counts.Clear()
        }
        print(p.Counts)
        mut bag = Bag(List<int>(), null)
        stash = bag
        if bag.Xs != null {
            bag.Xs.Add(3)
        }
        print(bag.Xs)
        print(stash.Xs)
        prior = bag
        if bag.Xs != null {
            bag.Xs[0] = 4
        }
        print(bag.Xs)
        print(prior.Xs)
        mut keep = Store(List<string>(), Map<string, string>(), 7)
        keep.Names.Add("kept")
        keep.Etags["k"] = "v"
        spare = keep
        Keep(mut keep, Store(List<string>(), Map<string, string>(), 8), spare)
        print(keep)
        mut made = Store(List<string>(), Map<string, string>(), 9)
        made.Names.Add("m")
        made.Etags["e"] = "f"
        twin = Remade(made)
        made.Names.Add("n")
        made.Etags["e"] = "g"
        print(twin)
        print(made)
        """;

    private static readonly string[] FieldsPrint =
    [
        "Store { Names = [], Etags = [], Hits = 0 }", // the copy keeps what it had (M3)
        "Store { Names = [a], Etags = [a: e1], Hits = 0 }",
        "[a, b]", // through a `mut` parameter
        "e-b",
        "[]",
        "[a, b]", // a `Clear` beside a copy
        "[k: after]", // the value first, then the map of the variable it replaced (M4)
        "[]",
        "Shelf { Main = Store { Names = [x], Etags = [x: y], Hits = 0 }, Label = top }", // nested
        "Shelf { Main = Store { Names = [], Etags = [], Hits = 0 }, Label = top }",
        "Shelf { Main = Store { Names = [z], Etags = [], Hits = 0 }, Label = top }", // an item written and a map's `Clear`, nested
        "Shelf { Main = Store { Names = [x], Etags = [x: y], Hits = 0 }, Label = top }",
        "[t]", // a data type that holds itself, whose block another variable holds
        "[]",
        "[c: 1]",
        "[]",
        "[]",
        "[t]",
        "1", // a `Remove`
        "[]",
        "[c: 1]",
        "3", // a `Remove` whose key is read from the block the path copies, which the other variable keeps
        "[]",
        "[a: 3]",
        "4", // the same with a key made while the program runs, which holds a block of its own
        "[]",
        "[k0: 4]",
        "40", // grown past the first block
        "v39",
        "after",
        "w", // an item written beside a copy
        "n0",
        "Pocket { Items = [i, j], Counts = [c: 2] }", // a nullable field known not null
        "Pocket { Items = [], Counts = [] }",
        "[]",
        "[]",
        "[3]", // the same in a block another variable holds
        "[]",
        "[4]",
        "[3]",
        "[kept]", // T33: `f.Get(value)` of each field of a pass, kept past the change of the value it was read from
        "[k: v]",
        "7",
        "Store { Names = [kept], Etags = [k: v], Hits = 7 }",
        "Store { Names = [m], Etags = [e: f], Hits = 9 }", // T33: `T.Make(f => f.Get(value))` holds what it read, past the changes after it
        "Store { Names = [m, n], Etags = [e: g], Hits = 9 }",
    ];

    // instances of classes (chapter 7): a method that changes its fields by their names and through `this`, a second reference, a
    // list and an instance read from fields while a method replaces them, also inside one interpolation, a nullable field, an
    // instance in a `data` value, in a lambda's environment and in a list, a method on a list's item, a chain of 1000 links
    // made and let go of, which the release frees off its work list, and lambdas that assign and write into the fields of the
    // instances they captured (F11 with K2), `this` among them, while an interpolation holds the list one of them replaces
    private const string Classes = """
        class Counter(mut int Count, string Name) {
            pub void Add(int n) {
                Count = Count + n
                this.Count = this.Count + 1
            }

            pub string Text() => "{Name}={Count}"

            pub void Later(int n) {
                f = () => { Count = n }
                f()
            }
        }

        class Holder(mut List<string> Items, mut Counter? Current) {
            pub void Replace() {
                Items = List<string>()
                Items.Add("new")
                Current = null
            }

            pub int Size() => Items.Count
        }

        class Link(int V, Link? Next)

        class Note(mut string Title, mut Map<string, int> Counts) {
            pub void Reset() {
                Title = "{Title}!"
                Counts = Map<string, int>()
            }

            pub void Mark() {
                Counts["m"] = 2
            }
        }

        data Pair(Counter Left, int Right)

        int Sum(Link? head) {
            mut total = 0
            mut cur = head
            while cur != null {
                total = total + cur.V
                cur = cur.Next
            }

            return total
        }

        string Touch(Holder x) {
            x.Replace()
            return "t"
        }

        string Clear(Note n) {
            n.Reset()
            return "r"
        }

        c = Counter(0, "c")
        c.Add(2)
        print(c)
        alias = c
        alias.Count = 10
        print(c.Count)
        h = Holder(List<string>(), Counter(5, "k"))
        h.Items.Add("a")
        items = h.Items
        kept = h.Current
        h.Replace()
        print(items)
        print(h.Items)
        print(h.Size())
        print(kept?.Name ?? "gone")
        print(h.Current?.Name ?? "gone")
        h.Items.Add("b")
        print("{h.Items} {Touch(h)} {h.Items}")
        p = Pair(Counter(1, "p"), 2)
        p.Left.Add(1)
        print(p)
        bump = () => c.Add(1)
        bump()
        bump()
        print(c)
        mut cs = List<Counter>()
        cs.Add(Counter(1, "a"))
        cs.Add(c)
        cs[0].Add(1)
        print(cs)
        mut Link? links = null
        for i in 0..<1000 {
            links = Link(i, links)
        }

        print(Sum(links))
        links = null
        print(alias)
        note = Note("{c.Count}n", Map<string, int>())
        note.Counts["a"] = 1
        print("{note.Title} {note.Counts} {Clear(note)} {note.Title} {note.Counts}")
        note.Mark()
        print(note.Counts)
        swap = () => {
            h.Items = ["s"]
            h.Items.Add("t")
            h.Items[0] = "u"
            c.Count = 30
            p.Left.Count = 7
        }
        swap()
        c.Later(40)
        print("{c.Count} {h.Items} {p.Left.Count}")
        g = () => {
            h.Items = ["g"]
            return "g"
        }
        print("{h.Items} {g()} {h.Items}")
        """;

    private static readonly string[] ClassesPrint =
    [
        "c=3",
        "10", // K3: one instance through two references
        "[a]", // the list the variable took a count of, which the field let go of
        "[new]",
        "1",
        "k",
        "gone",
        "[new, b] t [new]", // the first hole took a count of the list the call replaced (K2)
        "Pair { Left = p=3, Right = 2 }",
        "c=14",
        "[a=3, c=14]",
        "499500",
        "c=14",
        "14n [a: 1] r 14n! []", // the string and the map the first holes took a count of, which the call replaced (K2)
        "[m: 2]",
        "40 [u, t] 7",
        "[u, t] g [g]", // the list the first hole took a count of, which the lambda replaced (K2)
    ];

    // the methods of a `data` type (D16): a `mut` method that changes a field by its name, one that replaces a string field, which lets
    // go of the string it held, while a string another method gave is held in a variable, one that calls another on its value, a value
    // copied before the changes, which keeps its fields (M3), a method that reads a field from a lambda, one that makes a new value with
    // `with`, overloads, a private method called from a public one, a `mut` method through a path of data fields (M4, M5), the text
    // the body declares in `print`, in an interpolation, in the text of a value that holds one and of a list (A5), a `mut` method on a
    // `mut` field of an instance (K2), a method on a value read from that field that replaces the field while it runs, and a `mut`
    // method on a value inside an instance's block that replaces the instance holding it while it runs, whose place that instance's read
    // keeps (K2), and one on a `mut` field of an instance that assigns that field while it runs, whose writes land in the new value
    // (D16), and one whose argument replaces the instance that holds the field it was called on, so that nothing but the call's count
    // keeps that instance while the method writes into it (D16)
    private const string DataBodies = """
        data Counter(int Count, string Name) {
            pub mut void Increment() {
                Count = Count + 1
            }

            pub mut void Rename(string name) {
                Name = "{name}!"
            }

            pub mut void Add(int n) {
                for i in 0..<n {
                    Increment()
                }
            }

            pub string Show() => "{Name}={Count}"

            pub string Show(string prefix) => "{prefix}{Show()}"

            pub string Label() => Name

            pub int Twice() {
                f = () => Count * 2
                return f()
            }

            pub Counter Bumped() => this with { Count = this.Count + 1 }

            pub mut int Next() {
                Count = Count + 1
                return Count
            }

            int Hidden() => Count

            pub int Peek() => Hidden()

            pub string Swapped(Box b) {
                b.D = Counter(0, "x")
                return "{Name}={Count}"
            }

            pub string Text() => "<{Show()}>"

            pub mut void Moved(Holder h) {
                h.In = Box(Counter(9, "m"))
                Count = Count + 1
            }

            pub mut void Reset(Box b) {
                keep = Name
                b.D = Counter(5, "r{1}")
                Count = Count + 1
                Name = "{Name}+{keep}"
            }
        }

        data Outer(Counter C, List<string> Tags)

        mut c = Counter(0, "a")
        before = c
        c.Add(3)
        c.Rename("b")
        print(c.Show())
        print(before.Show())
        print(c.Show("p:"))
        label = c.Label()
        c.Rename("c")
        print(label)
        print(c.Twice())
        print(c.Bumped())
        print(c.Next())
        print(c.Peek())
        mut o = Outer(Counter(5, "o"), ["t"])
        o.C.Increment()
        o.C.Rename("p")
        print(o)
        print("{c} and {o.C}")
        xs = [Counter(1, "l"), c]
        print(xs)
        print(xs[0].Show())

        class Box(mut Counter D)

        bx = Box(Counter(1, "a"))
        bx.D.Increment()
        bx.D.Rename("z")
        print(bx.D.Swapped(bx))
        print(bx.D.Name)

        class Holder(mut Box In)

        int Swap(Holder h) {
            h.In = Box(Counter(7, "s{1}"))
            return 1
        }

        hd = Holder(Box(Counter(1, "h")))
        hg = hd
        hd.In.D.Moved(hg)
        print(hd.In.D)
        bx.D.Reset(bx)
        print(bx.D)
        hd.In.D.Add(Swap(hd))
        print(hd.In.D)
        """;

    private static readonly string[] DataBodiesPrint =
    [
        "b!=3",
        "a=0", // the value copied before the changes (M3)
        "p:b!=3",
        "b!", // the string the method gave, which the variable holds after the field let go of it
        "6",
        "<c!=4>",
        "4",
        "4",
        "Outer { C = <p!=6>, Tags = [t] }",
        "<c!=4> and <p!=6>",
        "[<l=1>, <c!=4>]",
        "l=1",
        "z!=2", // the value read from the instance's field, which the read holds while the method replaces the field (K2)
        "x",
        "<m=9>", // the instance the method put in place of the one that held its receiver, whose block the read kept for the write (K2)
        "<r1+x=6>", // the value the method assigned to the field it was called on, which its writes reach through the place its call took (D16)
        "<s1=7>", // the instance the argument put in place of the one whose field the call took, which the method's writes did not reach (D16)
    ];

    // R11: the outputs of an `asm` into the fields of a value of a derived `data` type, a block whose path of fields is found by copying
    // it: two outputs into two fields of one variable, whose second copy lets go of the first, and while a copy made before holds the
    // block; and an output into a field next to an input whose call takes the variable as `mut` and gives it another block (R11, the
    // owner's answer: the store goes into the variable as the call left it). Each place is found as its output is stored, after the call
    private const string AsmPlaces = """
        data Base(long X)
        data Point(long Y) : Base

        long Bump(mut Point point) {
            point = Point(10, 20)
            return 5
        }

        mut Point p = Point(0, 0)
        Point q = p
        mut long n = 0
        raw {
            asm("mov {x}, 1", "mov {y}, 2", x = out(reg) p.X, y = out(reg) p.Y)
        }
        print(p)
        print(q)
        raw {
            asm("mov {x}, 7", "mov {n}, {k}", x = out(reg) p.X, n = out(reg) n, k = in(reg) Bump(mut p))
        }
        print(n)
        print(p.X)
        """;

    private static readonly string[] AsmPlacesPrint =
    [
        "Point { X = 1, Y = 2 }",
        "Point { X = 0, Y = 0 }", // the copy made before keeps its own (M3)
        "5",
        "7",
    ];

    // the fields of a `data` body (D16): strings and lists each initializer makes, from the primary fields and the fields above it, a
    // `mut` one a method replaces, which lets go of the string it held while a copy made before keeps its own, a `with` that computes
    // them again, in a plain value and in a block (a type that holds a value of its own type), whose copy lets go of the values its slots
    // of the body held, and a field of the body that shares the list a primary field holds, computed again by a `with` that replaces it;
    // and bodies under inheritance (D16, section 4, H1 to H4): strings of a base's body and of a derived type's, a `mut` override called
    // through a `mut` variable of the base, which writes into the block a copy made before shares no more, a `virtual` method that reads
    // both bodies, and a `with` through the base whose copy keeps the type the block holds and lets go of the strings of both bodies
    private const string DataBodyFields = """
        data Tag(string Name, int N) {
            pub string Label = "{Name}#{N}"
            pub List<string> Parts = [Name, Label]
            pub mut string Note = Label

            pub mut void Mark(string s) {
                Note = "{Note}+{s}"
            }
        }

        data Node(string V, Node? Next) {
            pub string Label = "n{V}"
            pub List<string> Seen = [Label, V]
        }

        data Bag(List<string> Items) {
            pub List<string> Same = Items
            pub int Count = Same.Count
        }

        mut t = Tag("a", 1)
        kept = t
        t.Mark("x")
        t.Mark("y")
        print(t)
        print(kept)
        u = t with { N = 2 }
        print(u)
        print(t.Note)
        n = Node("a", Node("b", null))
        print(n)
        m = n with { V = "c" }
        print(m)
        print(n.Label)
        items = ["p", "q"]
        b = Bag(items)
        c = b with { Items = ["r"] }
        print(b)
        print(c)
        print(b == Bag(["p", "q"]))

        data Pen(string Ink) {
            pub string Tip = "{Ink}-tip"
            pub mut string Log = Tip

            pub virtual string Say() => Tip

            pub virtual mut void Mark(string s) {
                Log = "{Log}+{s}"
            }
        }

        data Brush(string Hair) : Pen {
            pub string Head = "{Hair}/{Ink}"

            pub override string Say() => "{Head} {Tip}"

            pub override mut void Mark(string s) {
                Log = "{Log}*{s}"
            }
        }

        mut Pen pen = Brush("red", "fox")
        before = pen
        pen.Mark("a")
        print(pen)
        print(before)
        print(pen.Say())
        bluer = pen with { Ink = "blue" }
        print(bluer)
        print(pen)
        Pen plain = Pen("ink")
        print(plain.Say())
        """;

    private static readonly string[] DataBodyFieldsPrint =
    [
        "Tag { Name = a, N = 1, Label = a#1, Parts = [a, a#1], Note = a#1+x+y }",
        "Tag { Name = a, N = 1, Label = a#1, Parts = [a, a#1], Note = a#1 }", // the copy made before the changes keeps its note (M3)
        "Tag { Name = a, N = 2, Label = a#2, Parts = [a, a#2], Note = a#2 }", // `with` computes the body again, the note among it (B4)
        "a#1+x+y",
        "Node { V = a, Next = Node { V = b, Next = null, Label = nb, Seen = [nb, b] }, Label = na, Seen = [na, a] }",
        "Node { V = c, Next = Node { V = b, Next = null, Label = nb, Seen = [nb, b] }, Label = nc, Seen = [nc, c] }",
        "na",
        "Bag { Items = [p, q], Same = [p, q], Count = 2 }",
        "Bag { Items = [r], Same = [r], Count = 1 }",
        "true",
        "Brush { Ink = red, Tip = red-tip, Log = red-tip*a, Hair = fox, Head = fox/red }", // the override the block's type gives (H1, H2)
        "Brush { Ink = red, Tip = red-tip, Log = red-tip, Hair = fox, Head = fox/red }", // the copy made before keeps its log (M3)
        "fox/red red-tip",
        "Brush { Ink = blue, Tip = blue-tip, Log = blue-tip, Hair = fox, Head = fox/blue }", // a value of the type the block holds, both bodies again (H3)
        "Brush { Ink = red, Tip = red-tip, Log = red-tip*a, Hair = fox, Head = fox/red }",
        "ink-tip",
    ];

    // fields of a function type (R9, F11): a lambda stored by the primary constructor, called through the field and replaced, which lets
    // go of the environment it held; a field without `mut`; one of a class body, called by its name inside a method; a lambda that
    // replaces the field it is called through while it runs, which the call holds to the end of its statement; a nullable one, a
    // list of them, and an instance freed with the environment its field holds
    private const string FunctionFields = """
        class Button(string Name, mut () => string OnClick)

        class Timer(() => int Tick)

        class Panel {
            pub mut (int) => int Step = (int x) => x + 1

            pub int Twice(int x) => Step(Step(x))
        }

        class Relay(mut (Relay) => string Call)

        class Slot(mut (() => string)? Run)

        class Bus(mut List<() => string> Handlers)

        () => string Words(int n) {
            mut xs = List<string>()
            for i in 0..<n {
                xs.Add("w{i}")
            }

            return () => "{xs}"
        }

        (Relay) => string Swapping(int n) {
            mut xs = List<int>()
            for i in 0..<n {
                xs.Add(i)
            }

            return (Relay self) => {
                self.Call = (Relay q) => "second"
                return "first {xs}"
            }
        }

        b = Button("ok", Words(2))
        print(b.OnClick())
        b.OnClick = Words(3)
        print(b.OnClick())
        t = Timer(() => 7)
        print(t.Tick())
        p = Panel()
        print(p.Twice(1))
        p.Step = (int x) => x * 10
        print(p.Twice(2))
        r = Relay(Swapping(3))
        print(r.Call(r))
        print(r.Call(r))
        s = Slot(null)
        print(s.Run == null)
        s.Run = Words(1)
        f = s.Run
        print(f())
        bus = Bus(List<() => string>())
        bus.Handlers.Add(Words(1))
        bus.Handlers.Add(() => "h")
        for h in bus.Handlers {
            print(h())
        }
        mut Button? last = Button("tmp", Words(4))
        print(last?.Name ?? "none")
        last = null
        print("freed")
        """;

    private static readonly string[] FunctionFieldsPrint =
    [
        "[w0, w1]",
        "[w0, w1, w2]", // the list of the first lambda let go of with its environment
        "7",
        "3",
        "200",
        "first [0, 1, 2]", // the environment the call holds, which the field no longer does
        "second",
        "true",
        "[w0]",
        "[w0]",
        "h",
        "tmp",
        "freed",
    ];

    // U12, F11 (issue 587): calls of a function value whose type writes `move` at a parameter, which its lambda owns and lets go of at
    // its end (`OwningMoved`), so that the call hands the argument over as a direct call does: a new value, a moved variable, the item
    // of a loop that takes its list, a moved value whose place is not emptied (an inline `data` value), one copy, the first of two
    // copies, a lambda that moves its parameter on into a function's parameter written `move`, and a call left by the case an argument
    // after them propagates, after a new value, a moved variable and a copy of a call of two copies; a function value whose parameters
    // borrow, the control; `Run` gives each row's value, the rows of `ActorTests` and of the fenced program the same
    internal const string ValueMoves = """
        data Missing

        class Box(mut int N)
        class Holder(mut Box B)
        data Tag(Box B)

        Box | Missing Lose() {
            return Missing
        }

        int Add(move Box a, Box b) => a.N + b.N

        int Through((move Box, Box) => int f) {
            return f(move Box(5), Box(6))
        }

        int Variable((move Box, Box) => int f) {
            b = Box(5)
            return f(move b, Box(6))
        }

        int Item((move Box, Box) => int f) {
            mut total = 0
            boxes = [Box(5), Box(7)]
            for k in boxes {
                total = total + f(move k, Box(6))
            }

            return total
        }

        int Inline((move Tag, Box) => int g) {
            t = Tag(Box(5))
            return g(move t, Box(6))
        }

        int Copied((move Box, Box) => int f, Holder held) {
            return f(copy held.B, Box(6))
        }

        int Copies((move Box, Box) => int f, Holder held, Box other) {
            return f(copy held.B, copy other)
        }

        int | Missing Left((move Box, Box) => int f) {
            return f(move Box(5), Lose())
        }

        int | Missing LeftVariable((move Box, Box) => int f) {
            b = Box(5)
            return f(move b, Lose())
        }

        int | Missing LeftCopy((move Box, Box) => int f, Holder held) {
            return f(copy held.B, copy Lose())
        }

        int Borrowed((Box, Box) => int g) {
            b = Box(5)
            return g(b, Box(6)) + g(Box(1), b)
        }

        int Score(int | Missing r) {
            match r {
                int k => return k
                Missing => return 100
            }
        }

        int Run(int row, Holder held, Box other) {
            adder = (move Box a, Box b) => a.N + b.N
            if row == 0 {
                return Through(adder)
            }

            if row == 1 {
                return Variable(adder)
            }

            if row == 2 {
                return Item(adder)
            }

            if row == 3 {
                return Inline((move Tag a, Box b) => a.B.N + b.N)
            }

            if row == 4 {
                return Copied(adder, held)
            }

            if row == 5 {
                return Copies(adder, held, other)
            }

            if row == 6 {
                return Through((move Box a, Box b) => Add(move a, b))
            }

            if row == 7 {
                return Score(Left(adder))
            }

            if row == 8 {
                return Score(LeftVariable(adder))
            }

            if row == 9 {
                return Score(LeftCopy(adder, held))
            }

            return Borrowed((Box a, Box b) => a.N + b.N)
        }

        """;

    // O5, C4: the arms of a postfix `else` over the case a call gave, which no place holds: an arm that reads the case and gives another
    // value, one that returns it, one that binds no name, an interface's arm and a base class's arm over a class case, a method's call
    // and a function value's, a case a `move` hands on, of a fat reference, which the move counts once more, and of a thin one, whose
    // place it empties, the arm of `else`, an `else` that stands as a statement, a plain data case with a list, and one whose union field
    // holds such a case; a `match` statement and a `match` as a value over the same unions, the controls; `Run` gives each row's sum
    // over a call of each case, the rows of the counting test and of the fenced program the same
    internal const string ArmCases = """
        data Missing

        data Inner(List<int> Xs)

        data Outer(Inner | Missing U)

        interface Sized {
            int Size()
        }

        class Note(string Text, List<int> Marks) : Sized {
            pub int Size() => Text.Bytes.Count + Marks.Count
        }

        class Letter(int Stamp) : Note

        class Card(string Text, List<int> Marks)

        class Shelf(int Base) {
            pub int | Note | Missing Find(int id) {
                if id == 1 {
                    return Note("shelf {id}", [id, Base])
                }

                if id == 2 {
                    return Missing
                }

                return id + Base
            }
        }

        int | Note | Missing Find(int id) {
            if id == 1 {
                return Note("note {id}", [id, id])
            }

            if id == 2 {
                return Missing
            }

            return id
        }

        int | Letter | Missing Mail(int id) {
            if id == 1 {
                return Letter("letter {id}", [id], 9)
            }

            if id == 2 {
                return Missing
            }

            return id
        }

        int | Card | Missing Deal(int id) {
            if id == 1 {
                return Card("card {id}", [id, id])
            }

            if id == 2 {
                return Missing
            }

            return id
        }

        int | Inner | Missing Plain(int id) {
            if id == 1 {
                return Inner([id, id])
            }

            if id == 2 {
                return Missing
            }

            return id
        }

        int | Outer | Missing Nested(int id) {
            if id == 1 {
                return Outer(Inner([id]))
            }

            if id == 2 {
                return Missing
            }

            return id
        }

        void | Note | Missing Act(int id) {
            if id == 1 {
                return Note("act {id}", [id])
            }

            if id == 2 {
                return Missing
            }
        }

        int Take(move Note k) => k.Marks.Count

        int Keep(move Card k) => k.Marks.Count + k.Text.Bytes.Count

        int Of(Inner | Missing u) {
            match u {
                Inner n => return n.Xs.Count
                Missing => return 0
            }
        }

        int Read(int id) {
            v = Find(id) else {
                Note n => n.Text.Bytes.Count
                Missing => 0
            }

            return v
        }

        Note Back(int id) {
            v = Find(id) else {
                Note n => return n
                Missing => 0
            }

            return Note("made {v}", [v])
        }

        int Ignored(int id) {
            v = Find(id) else {
                Note => 5
                Missing => 0
            }

            return v
        }

        int Faced(int id) {
            v = Find(id) else {
                Sized s => s.Size()
                Missing => 0
            }

            return v
        }

        int Based(int id) {
            v = Mail(id) else {
                Note n => n.Marks.Count
                Missing => 0
            }

            return v
        }

        int Method(Shelf s, int id) {
            v = s.Find(id) else {
                Note n => n.Marks.Count
                Missing => 0
            }

            return v
        }

        int Valued((int) => int | Note | Missing f, int id) {
            v = f(id) else {
                Note n => n.Marks.Count
                Missing => 0
            }

            return v
        }

        int Moved(int id) {
            v = Find(id) else {
                Note n => Take(move n)
                Missing => 0
            }

            return v
        }

        int MovedThin(int id) {
            v = Deal(id) else {
                Card c => Keep(move c)
                Missing => 0
            }

            return v
        }

        int Rest(int id) {
            v = Find(id) else {
                else => 7
            }

            return v
        }

        int Effect(int id) {
            mut t = 0
            Act(id) else {
                Note n => {
                    t = n.Marks.Count
                }

                Missing => {
                    t = 1
                }
            }

            return t
        }

        int PlainCase(int id) {
            v = Plain(id) else {
                Inner n => n.Xs.Count
                Missing => 0
            }

            return v
        }

        int NestedCase(int id) {
            v = Nested(id) else {
                Outer o => Of(o.U)
                Missing => 0
            }

            return v
        }

        int Matched(int id) {
            mut v = 0
            match Find(id) {
                int k => v = k
                Note n => v = n.Text.Bytes.Count
                Missing => v = 0
            }

            return v
        }

        int MatchValue(int id) {
            v = match Nested(id) {
                int k => k
                Outer o => Of(o.U)
                Missing => 0
            }

            return v
        }

        int Pick(int row, Shelf shelf, int id) {
            if row == 0 {
                return Read(id)
            }

            if row == 1 {
                return Back(id).Marks.Count
            }

            if row == 2 {
                return Ignored(id)
            }

            if row == 3 {
                return Faced(id)
            }

            if row == 4 {
                return Based(id)
            }

            if row == 5 {
                return Method(shelf, id)
            }

            if row == 6 {
                return Valued((int i) => Find(i), id)
            }

            if row == 7 {
                return Moved(id)
            }

            if row == 8 {
                return MovedThin(id)
            }

            if row == 9 {
                return Rest(id)
            }

            if row == 10 {
                return Effect(id)
            }

            if row == 11 {
                return PlainCase(id)
            }

            if row == 12 {
                return NestedCase(id)
            }

            if row == 13 {
                return Matched(id)
            }

            return MatchValue(id)
        }

        int Run(int row, Shelf shelf) {
            mut total = 0
            for id in 1..<4 {
                total = total + Pick(row, shelf, id)
            }

            return total
        }

        """;

    // D9 with section 3: a `data` value whose union field holds a counted case, a plain data case with a list and a string, an instance
    // and a list, let go of at its variable's end, on its variable's reassignment, with the list that holds it as an item and as the
    // copy a call makes of it, and the same field in a class, the control; `Run` gives each row's value, the rows of the counting test
    // and of the fenced program the same
    internal const string UnionFields = """
        data Missing

        data Inner(List<int> Xs, string Name)

        class Pen(string Name)

        data Outer(Inner | Pen | List<int> | Missing U)

        class Holder(Inner | Pen | List<int> | Missing U)

        int Held(Inner | Pen | List<int> | Missing u) {
            match u {
                Inner n => return n.Xs.Count + n.Name.Bytes.Count
                Pen p => return p.Name.Bytes.Count
                List<int> l => return l.Count
                Missing => return 0
            }
        }

        Outer Make(int kind, int i) {
            if kind == 0 {
                return Outer(Inner([i, i], "inner {i}"))
            }

            if kind == 1 {
                return Outer(Pen("pen {i}"))
            }

            return Outer([i, i + 1])
        }

        Holder Hold(int kind, int i) {
            if kind == 0 {
                return Holder(Inner([i, i], "inner {i}"))
            }

            if kind == 1 {
                return Holder(Pen("pen {i}"))
            }

            return Holder([i, i + 1])
        }

        int Size(Outer o) => Held(o.U)

        int Scope(int kind) {
            o = Make(kind, 1)
            return Size(o)
        }

        int Reassigned(int kind) {
            mut o = Make(kind, 1)
            n = Size(o)
            o = Make(kind, 2)
            return n + Size(o)
        }

        int Item(int kind) {
            xs = [Make(kind, 1), Make(kind, 2)]
            return Size(xs[0]) + Size(xs[1])
        }

        int Copied(int kind) {
            o = Make(kind, 1)
            return Size(copy o)
        }

        int Classed(int kind) {
            h = Hold(kind, 1)
            return Held(h.U)
        }

        int Run(int row, int kind) {
            if row == 0 {
                return Scope(kind)
            }

            if row == 1 {
                return Reassigned(kind)
            }

            if row == 2 {
                return Item(kind)
            }

            if row == 3 {
                return Copied(kind)
            }

            return Classed(kind)
        }

        """;

    // O5, O7: an arm of a postfix `else` that reads the case it holds and throws it with a bare `throw`, a list case and a plain data
    // case with a list: the throw reads the case before any end of the arm lets go of it; a throw ends the program, so a program of
    // it throws once
    private const string ArmRethrows = """
        data Missing

        data Inner(List<int> Xs)

        int | List<int> | Missing Listed(int id) {
            if id == 1 {
                return [id, 7, 9]
            }

            if id == 2 {
                return Missing
            }

            return id
        }

        int | Inner | Missing Plain(int id) {
            if id == 1 {
                return Inner([id, 7, 9])
            }

            if id == 2 {
                return Missing
            }

            return id
        }

        int ListRethrown(int id) {
            v = Listed(id) else {
                List<int> n => {
                    print("seen {n.Count}")
                    throw
                }
                Missing => 0
            }

            return v
        }

        int PlainRethrown(int id) {
            v = Plain(id) else {
                Inner n => {
                    print("seen {n.Xs.Count}")
                    throw
                }
                Missing => 0
            }

            return v
        }

        """;

    // what each program of `ArmRethrows` prints before its throw: the success, the case no arm throws, and the arm's read of its case
    private static readonly string[] RethrownPrint = ["3", "0", "seen 3"];

    // the environments of fields of a function type, made, replaced and let go of with their instances each round
    private const string FunctionFieldRounds = """
        class Button(string Name, mut () => int OnClick)

        () => int Counting(int n) {
            mut xs = List<int>()
            for i in 0..<n {
                xs.Add(i)
            }

            return () => xs.Count
        }

        mut round = 0
        mut total = 0
        while round < 3000 {
            round = round + 1
            b = Button("b", Counting(1000))
            b.OnClick = Counting(1000)
            total = total + b.OnClick()
        }

        print(round)
        print(total)
        """;

    // `weak` references (R3): a field, a variable, a parameter, a result, a list's item and a data value's field; a target freed while
    // weak references to it are held, whose block stays until the last of them lets go; a temporary target, null once its statement
    // ends; a read held in a variable, which keeps its target; a test that narrows a field; the text of a list of weak references; the
    // read of a `weak` item through `?[`
    private const string Weak = """
        class Owner(string Name) {
            pub string Text() => Name
        }

        class Pet(string Name, mut weak Owner? Keeper)

        class Club(mut List<weak Owner?> Members)

        data Tag(string Label, weak Owner? By)

        weak Owner? Remember(weak Owner? w) {
            return w
        }

        string NameOf(weak Owner? w) => w?.Name ?? "gone"

        Pet Adopt() {
            ann = Owner("Ann")
            return Pet("Rex", ann)
        }

        o = Owner("Bob")
        p = Pet("Tom", o)
        print(NameOf(p.Keeper))
        lost = Adopt()
        print(NameOf(lost.Keeper))
        p.Keeper = Owner("Cy")
        print(NameOf(p.Keeper))
        held = Remember(o)
        print(held?.Name ?? "none")
        p.Keeper = o
        if p.Keeper != null {
            print(p.Keeper.Name)
        }

        c = Club(List<weak Owner?>())
        c.Members.Add(o)
        c.Members.Add(Owner("Eve"))
        c.Members.Add(null)
        print(c.Members)
        for m in c.Members {
            print(m?.Name ?? "gone")
        }

        print("{p.Keeper} {c.Members[1]}")
        List<weak Owner?>? maybe = c.Members
        print(maybe?[0]?.Name ?? "gone")
        print(maybe?[1] != null)
        print("{maybe?[0]} {maybe?[2]}")
        t = Tag("x", o)
        print(NameOf(t.By))
        mut Owner? strong = Owner("Fay")
        weak Owner? faint = strong
        print(NameOf(faint))
        strong = null
        print(NameOf(faint))
        print(strong?.Name ?? "freed")
        mut Owner? gus = Owner("Gus")
        pg = Pet("Max", gus)
        Owner? kept = pg.Keeper
        gus = null
        print(NameOf(pg.Keeper))
        print(kept?.Name ?? "freed")
        """;

    private static readonly string[] WeakPrint =
    [
        "Bob",
        "gone", // R3: `Ann` was freed at the end of `Adopt`, and the block stayed for the weak reference to read
        "gone", // a temporary, freed at the end of its statement
        "Bob",
        "Bob",
        "[Bob, null, null]", // A4 with R3: the text of what each read gives
        "Bob",
        "gone",
        "gone",
        "Bob null",
        "Bob",
        "false", // R3 with N5: `?[` reads a `weak` item, so the freed `Eve` is null there as in `c.Members[1]`
        "Bob null",
        "Bob",
        "Fay",
        "gone",
        "freed",
        "Gus", // R3: the read `kept` stored holds its target after its other holder let go of it
        "Gus",
    ];

    // K4, K5, K8 with K12: instances compared by identity, by content and by the fields a clause names, in a list, a data value, a
    // nullable value and a chain, and kept as map keys: a key equal to one the map holds replaces its value and is let go of
    private const string Equality = """
        class Point(int X, int Y)
        class Box(mut int N)
        class User(int Id, mut string Name) equal by Id
        class Link(int V, Link? Next)
        class Mark
        data Pair(Point A, Box B)
        class Owner(string Name)
        class Club(List<weak Owner?> Members)

        a = Point(1, 2)
        print(a == Point(1, 2))
        print(a != Point(2, 1))
        b = Box(1)
        c = b
        print("{b == Box(1)} {b == c}")
        u = User(1, "a")
        print(u == User(1, "b"))
        u.Name = "c"
        print(u == User(2, "c"))
        print(Link(1, Link(2, null)) == Link(1, Link(2, null)))
        print(Link(1, Link(2, null)) == Link(1, null))
        print([Point(1, 2), Point(3, 4)] == [Point(1, 2), Point(3, 4)])
        print(Pair(a, b) == Pair(Point(1, 2), c))
        print(Pair(a, b) == Pair(a, Box(1)))
        Point? n = null
        print("{n == a} {Mark() == Mark()}")
        mut m = Map<Point, string>()
        m[Point(1, 2)] = "one"
        m[Point(1, 2)] = "uno"
        m[Point(2, 1)] = "two"
        print("{m.Count} {m[a] ?? "-"} {m[Point(9, 9)] ?? "-"}")
        mut boxes = Map<Box, int>()
        boxes[b] = 1
        boxes[Box(1)] = 2
        print("{boxes.Count} {boxes[c] ?? 0}")
        mut users = Map<User, string>()
        users[u] = "first"
        users[User(1, "z")] = "second"
        print("{users.Count} {users[User(1, "q")] ?? "-"}")
        mut links = Map<Link, int>()
        links[Link(1, Link(2, null))] = 3
        print(links[Link(1, Link(2, null))] ?? 0)
        ann = Owner("Ann")
        club = Club([ann])
        print("{club == Club([ann])} {club == club}")
        mut clubs = Map<Club, int>()
        clubs[club] = 1
        clubs[Club([ann])] = 2
        print("{clubs.Count} {clubs[club] ?? 0}")
        """;

    private static readonly string[] EqualityPrint =
    [
        "true",
        "true",
        "false true", // K4: a class with a `mut` field compares by identity
        "true", // K5: by the field the clause names
        "false",
        "true", // a chain compares link by link
        "false",
        "true",
        "true",
        "false",
        "false true", // a class with no fields: every instance has the same content *(assumed)*
        "2 uno -",
        "2 1", // a key that compares by identity hashes its address
        "1 second",
        "3",
        "false true", // K4: a field whose type reaches a `weak` reference makes the class compare by identity (the owner, 2026-11-02)
        "2 1", // and hash by its address
    ];

    // classes derived from a base, each instance a reference whose second word names its class's table (K6, K7): calls through the
    // table, a base's method that calls an override, a `prot` method, base arguments computed from the derived class's parameters,
    // a nullable and a `weak` reference of the base type, map keys whose class decides their equality (K13), and a list of `weak`
    private const string Inheritance = """
        class Shape(string Name) {
            pub virtual int Area() => 0
            pub virtual string Text() => "{Name} {Area()}"
            prot int Twice(int x) => x * 2
        }

        class Square(int Side) : Shape("square") {
            pub override int Area() => Side * Side
        }

        class Rect(int W, int H, List<string> Tags) : Shape("rect") {
            pub override int Area() => W * H
            pub int Double() => Twice(Area())
        }

        class Big(int Scale) : Rect(Scale * 10, Scale, ["big"]) {
            pub override int Area() => W * H * 100
        }

        class Quiet(int K) : Shape("quiet") {
            override int Area() => K
            pub int Own() => Area() + 1
        }

        class Key(int Id) equal by Id
        class Sub(string Tag) : Key
        class Other(string Tag) : Key equal by Tag
        class Box(mut int N)
        class Lid(int Size) : Box
        class Holder(mut Shape? Current, weak Shape? Seen, weak Rect? Last)

        int Sum(List<Shape> all) {
            mut total = 0
            for s in all {
                total = total + s.Area()
            }
            return total
        }

        int Read(Shape? s) {
            if s == null {
                return -1
            }
            return s.Area()
        }

        List<Shape> shapes = [Square(3), Rect(2, 5, ["a", "b"]), Shape("dot"), Big(1)]
        print(Sum(shapes))
        for s in shapes {
            print(s)
        }
        print(Rect(4, 4, []).Double())
        Shape big = Big(2)
        print(big)
        mut r = Rect(1, 2, ["x"])
        mut h = Holder(Square(2), r, r)
        print(Read(h.Current))
        h.Current = shapes[1]
        print(Read(h.Current))
        h.Current = null
        print(Read(h.Current))
        print(Read(h.Seen))
        r = Rect(3, 3, [])
        print("{Read(h.Seen)} {Read(h.Last)}")
        mut counts = Map<Key, int>()
        counts[Key(1)] = 10
        counts[Sub(1, "a")] = 20
        counts[Other(1, "b")] = 30
        counts[Sub(1, "c")] = 21
        print("{counts.Count} {counts[Key(1)] ?? 0} {counts[Sub(1, "z")] ?? 0} {counts[Other(1, "b")] ?? 0} {counts[Other(1, "c")] ?? 0}")
        Key a = Sub(1, "x")
        Key c = Key(1)
        print("{a == Sub(1, "y")} {a == c} {c == a} {Other(1, "q") == Other(5, "q")}")
        mut lids = Map<Box, string>()
        l = Lid(0, 4)
        lids[l] = "lid"
        Box asBox = l
        print("{lids[asBox] ?? "none"} {lids[Lid(0, 4)] ?? "none"} {asBox == l}")
        List<weak Shape?> seen = [shapes[0], Square(9)]
        for w in seen {
            print(Read(w))
        }
        Shape q = Quiet(5)
        print("{q.Area()} {Quiet(5).Own()} {q}")
        """;

    private static readonly string[] InheritancePrint =
    [
        "1019", // each item's own `Area`, called through the table
        "square 9", // the base's `Text` calls the override of the instance's class
        "rect 10",
        "dot 0",
        "rect 1000", // an override of an override
        "32", // a `prot` method of the base, called from the derived class
        "rect 4000",
        "4",
        "10",
        "-1",
        "2", // a `weak` reference of the base type to a derived instance
        "-1 -1", // both `weak` references let go of with the last count
        "3 10 21 30 0", // K13: a derived class's instance is never equal to the base's, and `Other` compares by `Id` and `Tag`
        "true false false false",
        "lid none true", // a `mut` field of the base makes the derived class compare by identity
        "9",
        "-1",
        "5 6 quiet 5", // an override without `pub`, called through the base, inside its class and by the base's `Text`
    ];

    // interfaces (K6, K7), each value of one the instance's address and its class's table for the interface: calls through that
    // table, a class whose base names the interface, a base that names two, a `void` method with parameters, a `mut` one among them,
    // an own `pub` method where the base has a private one, an interface value printed by its `Text` (A10), held by a `data` value's
    // field, in a list, nullable, compared and used as a map's key, whose class decides its equality (K13), and a case of a union
    private const string Interfaces = """
        interface Shape {
            int Area()
            string Text()
        }

        interface Named {
            string Name()
            void Rename(string to, int times)
        }

        interface Bumper {
            void Bump(mut int m)
        }

        class Base(mut string Label) : Shape, Bumper {
            pub virtual int Area() => 1
            pub string Text() => "{Label} {Area()}"
            pub virtual void Bump(mut int m) {
                m = m + 1
            }
        }

        class Square(int Side) : Base, Named {
            pub override int Area() => Side * Side
            pub override void Bump(mut int m) {
                m = m + Side
            }
            pub string Name() => "square {Side}"
            pub void Rename(string to, int times) {
                for i in 0..<times {
                    Label = "{Label}{to}"
                }
            }
        }

        class Dot(int X) : Shape {
            pub int Area() => 0
            pub string Text() => "dot {X}"
        }

        class Step(int By) : Bumper {
            pub void Bump(mut int m) {
                m = m + By
            }
        }

        class Hidden {
            int Area() => 100

            pub int Use() => Area()
        }

        class Shown : Hidden, Shape {
            pub int Area() => 5
            pub string Text() => "shown"
        }

        class Tag(string V) : Named equal by V {
            pub string Name() => V
            pub void Rename(string to, int times) {
                print("tag {to} {times}")
            }
        }

        interface Greeter {
            string Greet(int times)
        }

        class Hello(string N) : Greeter {
            pub string Greet(int times) => "{N} {times}"
        }

        class Keep(mut Greeter Item) {
            pub int Reset() {
                Item = Hello("other")
                return 1
            }
        }

        data Holder(Shape S, int K)

        int Total(List<Shape> all) {
            mut t = 0
            for s in all {
                t = t + s.Area()
            }
            return t
        }

        string Show(Named? x) {
            if x == null {
                return "none"
            }
            return x.Name()
        }

        int | Shape Pick(int k) {
            if k > 1 {
                return Square("p", k)
            }

            if k > 0 {
                return Dot(k)
            }

            return k
        }

        Base b = Square("sq", 3)
        Shape fromBase = b
        List<Shape> shapes = [Base("b"), Square("s", 2), Dot(7), fromBase]
        print(Total(shapes))
        for s in shapes {
            print(s)
        }
        print("{shapes[2]} and {shapes[1].Area()}")
        sq = Square("x", 4)
        Named n = sq
        n.Rename("!", 2)
        print(sq.Label)
        print(Show(n))
        print(Show(null))
        print(Show(Tag("t")))
        Tag("u").Rename("v", 3)
        h = Holder(Dot(1), 5)
        print(h)
        Named a = Tag("k")
        Named c = Tag("k")
        Named d = sq
        print("{a == c} {a == d} {d == n} {a == Tag("z")}")
        mut names = Map<Named, int>()
        names[a] = 1
        names[c] = 2
        names[d] = 3
        names[Tag("other")] = 4
        print("{names.Count} {names[Tag("k")] ?? 0} {names[n] ?? 0} {names[Square("x", 4)] ?? 0}")
        mut Shape? maybe = null
        print(maybe == null)
        maybe = Dot(3)
        print(maybe)
        for i in 0..<3 {
            print(match Pick(i) {
                int v => "int {v}"
                Shape s => "{s} {s.Area()}"
            })
        }
        y = Pick(3) else {
            Shape s => s.Area()
        }
        print(y)
        mut count = 1
        List<Bumper> bumpers = [Step(2), Base("q"), b, sq]
        for bump in bumpers {
            bump.Bump(mut count)
        }
        print(count)
        Shape shown = Shown()
        print("{shown.Area()} {Shown().Use()}")
        mut j = 7
        keep = Keep(Hello("first {j}"))
        print(keep.Item.Greet(keep.Reset()))
        """;

    private static readonly string[] InterfacesPrint =
    [
        "14", // each item's `Area` through its interface's table, the derived class's override among them
        "b 1", // the base's `Text` calls the override of the instance's class
        "s 4",
        "dot 7",
        "sq 9", // a value of the base type made one of the interface, through the table of the instance's class
        "dot 7 and 4",
        "x!!", // a `void` method called through the interface writes the instance's field
        "square 4",
        "none",
        "t",
        "tag v 3",
        "Holder { S = dot 1, K = 5 }",
        "true false true false", // K13: `Tag` compares by `V`, `Square` by identity, through the interface
        "3 2 3 0",
        "true",
        "dot 3",
        "int 0", // an interface as a case of a union
        "dot 1 0",
        "p 4 4",
        "9",
        "11", // a `mut` parameter through the second interface a base names, a leaf's method and a derived class's override among them
        "5 100", // K7: the class's own `pub` method implements the interface where its base has a private one of that signature
        "first 7 1", // the receiver of a call through an interface, read from a field the argument assigns: its own count keeps it
    ];

    // arms of a class over a value of an interface, of a base class, of a `T?`, of a union and of a call's other cases (C4, O5, K6;
    // the owner, 2026-11-02, #110): the instance's class is the arm's or derives from it, one comparison with the class's table for
    // the interface where the arm's class has no base and no derived class, one with the class's table where nothing derives from
    // it, and else a walk through the tables' links, two steps from a leaf up to its base's base among them; the arm's name holds
    // the instance past the end of a temporary subject and past an assignment over the field the subject was read from
    private const string ClassArms = """
        interface Shape {
            int Area()
        }

        class Dot : Shape {
            pub int Area() => 1
        }

        class Base(int N) : Shape {
            pub virtual int Area() => N
        }

        class Mid(int M) : Base(M) {
            pub override int Area() => M * 10
        }

        class Leaf(int L) : Mid(L)

        class Other(int O) : Base(O)

        class Box(mut Shape? Held)

        string Kind(Shape s) => match s {
            Dot d => "dot {d.Area()}"
            Leaf l => "leaf {l.L} {l.Area()}"
            Mid m => "mid {m.M} {m.Area()}"
            Base b => "base {b.N}"
            else => "other"
        }

        string Root(Shape s) => match s {
            Base b => "base {b.N} {b.Area()}"
            else => "not"
        }

        string Of(Base b) => match b {
            Leaf l => "leaf {l.L}"
            Mid m => "mid {m.M}"
            else => "base {b.N}"
        }

        string Opt(Base? b) => match b {
            null => "none"
            Mid m => "mid {m.M}"
            else => "some"
        }

        string Either(int | Shape v) => match v {
            int n => "int {n}"
            Mid m => "mid {m.M}"
            else => "shape"
        }

        int | Shape Pick(int n) {
            if n == 0 {
                return 5
            }

            if n == 1 {
                return Mid(6)
            }

            return Dot()
        }

        int Got(int n) {
            x = Pick(n) else {
                Mid m => m.M
                Dot => 1
                else => -1
            }
            return x
        }

        Shape Make(int k) => Leaf(k)

        List<Shape> all = [Dot(), Base(2), Mid(3), Leaf(4), Other(5)]
        for s in all {
            print(Kind(s))
        }
        print("{Root(Leaf(6))} {Root(Dot())}")
        print("{Of(Base(2))} {Of(Mid(3))} {Of(Leaf(4))} {Of(Other(5))}")
        print("{Opt(null)} {Opt(Leaf(8))} {Opt(Other(9))}")
        print("{Either(1)} {Either(Leaf(2))} {Either(Dot())}")
        print("{Got(0)} {Got(1)} {Got(2)}")
        print(match Make(7) {
            Mid m => "made {m.M}"
            else => "none"
        })
        box = Box(Mid(4))
        match box.Held {
            null => print("empty")
            Mid m => {
                box.Held = null
                print("kept {m.M} {m.Area()} {box.Held == null}")
            }
            else => print("other")
        }
        """;

    private static readonly string[] ClassArmsPrint =
    [
        "dot 1", // a class with no base and no derived class, by its table for the interface
        "base 2", // a walk from the instance's class to the arm's
        "mid 3 30",
        "leaf 4 40", // a class nothing derives from, by its own table read from its table for the interface
        "base 5",
        "base 6 60 not", // two steps up, and the override of the instance's class through the arm's name
        "base 2 mid 3 leaf 4 base 5", // over a base class
        "none mid 8 some", // over a `T?`
        "int 1 mid 2 shape", // over a union
        "5 6 1", // over a call's other cases
        "made 7", // a temporary subject
        "kept 4 40 true", // the arm's name holds the instance the field let go of
    ];

    // instances made and let go of through every way out of a block, as the lists' rounds take them: a variable, a field assigned
    // over, a `return` and a `break` and a `continue` that leave a block, a call's result nothing holds, a `data` value's field, a
    // lambda's environment and a list's item, each holding a chain of links
    private const string ClassRounds = """
        class Link(int V, Link? Next)

        class Box(mut List<int> Xs, mut Link? Chain) {
            pub void Fill(int n) {
                for i in 0..<n {
                    Xs.Add(i)
                    Chain = Link(i, Chain)
                }
            }

            pub int Count() => Xs.Count
        }

        data Pair(Box Left, int Right)

        Box Make(int n) {
            b = Box(List<int>(), null)
            b.Fill(n)
            return b
        }

        int Early(int n) {
            b = Make(n)
            if n > 0 {
                return b.Count()
            }

            return 0
        }

        mut round = 0
        mut total = 0
        while round < 3000 {
            round = round + 1
            a = Make(100)
            a.Chain = Link(0, null)
            p = Pair(Make(100), 1)
            for j in 0..<3 {
                c = Make(100)
                if j == 1 {
                    continue
                }

                total = total + c.Count()
            }

            for x in 0..<5 {
                d = Make(100)
                total = total + d.Count() - 100
                if x == 2 {
                    break
                }
            }

            Make(100)
            h = () => a.Count()
            mut bs = List<Box>()
            bs.Add(Make(100))
            total = total + Early(100) + p.Left.Count() + h() + bs[0].Count() - 400
        }

        print(round)
        print(total)
        """;

    // instances of a derived class made and let go of as the base type, through every way out of a block: a variable, a field
    // assigned over and a `weak` one, a `return`, a `break`, a `continue`, a result nothing holds, a lambda's environment, a list's
    // item and a map's key, each holding a chain of links
    private const string InheritanceRounds = """
        class Link(int V, Link? Next)

        class Shape(mut Link? Chain) {
            pub virtual int Size() => 0

            pub void Fill(int n) {
                for i in 0..<n {
                    Chain = Link(i, Chain)
                }
            }
        }

        class Square(List<int> Xs) : Shape {
            pub override int Size() => Xs.Count
        }

        class Holder(mut Shape? Current, weak Shape? Seen)

        Shape Make(int n) {
            mut xs = List<int>()
            for i in 0..<n {
                xs.Add(i)
            }

            s = Square(null, xs)
            s.Fill(n)
            return s
        }

        int Early(int n) {
            Shape s = Make(n)
            if n > 0 {
                return s.Size()
            }

            return 0
        }

        mut round = 0
        mut total = 0
        while round < 3000 {
            round = round + 1
            a = Make(100)
            h = Holder(a, a)
            h.Current = Make(100)
            h.Current = null
            for j in 0..<3 {
                c = Make(100)
                if j == 1 {
                    continue
                }

                total = total + c.Size()
            }

            for x in 0..<5 {
                d = Make(100)
                total = total + d.Size() - 100
                if x == 2 {
                    break
                }
            }

            Make(100)
            f = () => a.Size()
            mut all = List<Shape>()
            all.Add(Make(100))
            all.Add(Shape(null))
            mut keys = Map<Shape, int>()
            keys[a] = 1
            keys[Make(10)] = 2
            total = total + Early(100) + f() + all[0].Size() + all[1].Size() + keys.Count - 302
        }

        print(round)
        print(total)
        """;

    // values of data types laid out as blocks made and let go of through every way out of a block, as the lists' rounds take them: a
    // variable, a variable assigned over, a `return`, a `break` and a `continue` that leave a block, a call's result nothing holds,
    // the body of a `void` function, a lambda's environment, a list's item written over, a map's value written over, a plain value's
    // field, a `with` of a block and of a plain value, a path assignment through a block, a union's case, a derived value through its
    // base, the one value of a type without fields, and the string and the list a block holds
    private const string DataRounds = """
        data Shape
        data Circle(string Name, List<int> Rs) : Shape
        data Dot : Shape
        data Tree(int V, Tree? Left, Tree? Right)
        data Pair(Tree Left, int Right)

        Tree Make(int depth) {
            if depth == 0 {
                return Tree(0, null, null)
            }

            return Tree(depth, Make(depth - 1), Make(depth - 1))
        }

        int Count(Tree t) {
            mut n = 1
            if t.Left != null {
                n = n + Count(t.Left)
            }

            if t.Right != null {
                n = n + Count(t.Right)
            }

            return n
        }

        int Early(int depth) {
            t = Make(depth)
            if depth > 0 {
                return Count(t)
            }

            return 0
        }

        void Drop(int depth) => Make(depth)

        Shape Pick(int i) {
            if i % 3 == 0 {
                return Dot
            }

            if i % 3 == 1 {
                return Circle("c{i}", [i, i + 1])
            }

            return Shape
        }

        int Size(Shape s) => match s {
            Circle c => c.Rs.Count
            Dot => 0
            Shape => 1
        }

        mut round = 0
        mut total = 0
        while round < 3000 {
            round = round + 1
            a = Make(5)
            mut b = Make(5)
            b = Make(4)
            p = Pair(Make(4), 1)
            for j in 0..<3 {
                c = Make(3)
                if j == 1 {
                    continue
                }

                total = total + Count(c)
            }

            for x in 0..<5 {
                d = Make(3)
                total = total + Count(d) - 15
                if x == 2 {
                    break
                }
            }

            Make(4)
            Drop(4)
            h = () => Count(a)
            mut ts = List<Tree>()
            ts.Add(Make(3))
            ts.Add(Make(2))
            ts[0] = ts[1]
            mut m = Map<int, Tree>()
            m[1] = Make(3)
            m[1] = Make(2)
            w = a with { V = 9 }
            mut q = Make(7)
            q.Left = Make(2)
            Tree | Shape u = Make(2)
            s = Pick(round)
            k = Pair(Make(2), 2) with { Left = Make(1) }
            total = total + Early(4) + Count(p.Left) + h() + Count(ts[0]) + Count(m[1] ?? a) + Count(w) + Count(q) + Size(s) + Count(b) + Count(k.Left) - 300
            total = total + match u {
                Tree t => Count(t)
                Shape => 0
            }
        }

        print(round)
        print(total)
        """;

    // instances of a class held by data values laid out as blocks, a chain of 200 made and dropped each round, each instance holding
    // a list
    private const string HeldInstanceRounds = """
        class Box(mut List<int> Xs)
        data Tree(Box Item, Tree? Next)

        Tree? Chain(int n) {
            mut Tree? t = null
            for i in 0..<n {
                b = Box(List<int>())
                b.Xs.Add(i)
                t = Tree(b, t)
            }

            return t
        }

        int Count(Tree? t) {
            mut Tree? at = t
            mut n = 0
            while at != null {
                n = n + at.Item.Xs.Count
                at = at.Next
            }

            return n
        }

        mut round = 0
        mut total = 0
        while round < 3000 {
            round = round + 1
            total = total + Count(Chain(200))
        }

        print(round)
        print(total)
        """;

    // the same rounds, each tree also holding a `weak` reference to its box, read through it (R3): the end of a block lets go of the
    // weak count as it lets go of the strong one
    private static readonly string WeakHeldRounds = HeldInstanceRounds
        .Replace("data Tree(Box Item, Tree? Next)", "data Tree(Box Item, weak Box? Seen, Tree? Next)", StringComparison.Ordinal)
        .Replace("t = Tree(b, t)", "t = Tree(b, b, t)", StringComparison.Ordinal)
        .Replace("n = n + at.Item.Xs.Count", "n = n + (at.Seen?.Xs.Count ?? 0)", StringComparison.Ordinal);

    // copies of blocks that hold a list of 2000 items, round after round: a `with` of a block another variable holds too, whose copy
    // starts at one count, a `with` that replaces the list, which the copy lets go of, and a write into the list through a path, whose
    // copied block takes no count of the list beyond the copy's own: each count kept too many keeps a list of 8000 bytes each round
    private const string BlockCopyRounds = """
        data Big(List<int> Xs, Big? Next)

        List<int> Fill(int n) {
            mut xs = List<int>()
            for i in 0..<n {
                xs.Add(i)
            }

            return xs
        }

        mut round = 0
        mut total = 0
        while round < 3000 {
            round = round + 1
            a = Big(Fill(2000), null)
            b = a
            c = a with { Next = null }
            d = Big(Fill(2000), null) with { Xs = Fill(10) }
            mut e = Big(Fill(2000), null)
            e.Xs.Add(1)
            total = total + b.Xs.Count + c.Xs.Count + d.Xs.Count + e.Xs.Count
        }

        print(round)
        print(total)
        """;

    // instances made and let go of as an interface, through every way out of a block: a variable, a field assigned over, a `return`,
    // a `continue`, a result nothing holds, a lambda's environment, a list's item and a map's key, each holding a chain of links
    private const string InterfaceRounds = """
        interface Sized {
            int Size()
        }

        class Link(int V, Link? Next)

        class Bag(mut Link? Chain, List<int> Xs) : Sized {
            pub virtual int Size() => Xs.Count
        }

        class Pack(int Extra) : Bag {
            pub override int Size() => Xs.Count + Extra
        }

        class Box(mut Sized? Inner)

        Sized Make(int n) {
            mut xs = List<int>()
            mut Link? chain = null
            for i in 0..<n {
                xs.Add(i)
                chain = Link(i, chain)
            }

            if n % 2 == 0 {
                return Bag(chain, xs)
            }

            Bag b = Pack(chain, xs, 0)
            return b
        }

        mut round = 0
        mut total = 0
        while round < 3000 {
            round = round + 1
            a = Make(100)
            box = Box(a)
            box.Inner = Make(101)
            box.Inner = null
            for j in 0..<3 {
                c = Make(100)
                if j == 1 {
                    continue
                }

                total = total + c.Size()
            }

            Make(100)
            f = () => a.Size()
            mut all = List<Sized>()
            all.Add(Make(100))
            mut keys = Map<Sized, int>()
            keys[a] = 1
            keys[Make(10)] = 2
            total = total + f() + all[0].Size() + keys.Count - 202
        }

        print(round)
        print(total)
        """;

    // every way out of a block a map is held in, round after round: the end of a block, a `return`, a `break`, a `continue`, a
    // result nothing holds, the body of a `void` function, a `with`, a copy written to, a lambda's environment, a list of maps, a map
    // of maps whose entry is written over, a map of strings whose value and key a write over a key lets go of, and entries kept, made
    // and copied
    private const string MapRounds = """
        data Pair(Map<int, int> A, int B)

        Map<int, int> Make(int n) {
            mut m = Map<int, int>()
            for i in 0..<n {
                m[i] = i
            }
            return m
        }

        int Seven(Map<int, int> m) => m[7] ?? 0

        int Early(int n) {
            m = Make(n)
            if n > 0 {
                return Seven(m)
            }
            return 0
        }

        void Drop(int n) => Make(n)

        mut round = 0
        mut total = 0
        while round < 3000 {
            round = round + 1
            a = Make(1000)
            mut b = a
            b[7] = 8
            p = Pair(Make(1000), 1)
            q = p with { B = 2 }
            for x in 0..<3 {
                c = Make(1000)
                if x == Seven(c) - 6 {
                    break
                }
            }
            for j in 0..<3 {
                c = Make(1000)
                if j == 1 {
                    continue
                }
                total = total + Seven(c)
            }
            Make(1000)
            Drop(1000)
            l = Make(1000)
            h = () => Seven(l)
            mut ms = List<Map<int, int>>()
            ms.Add(Make(1000))
            mut nested = Map<int, Map<int, int>>()
            nested[0] = Make(1000)
            nested[0] = Make(10)
            mut words = Map<string, string>()
            words["{round}"] = "{round}"
            words["a"] = "b"
            words["a"] = "{round}"
            mut held = Map<string, Map<int, int>>()
            held["{round}"] = Make(100)
            held["b"] = Make(100)
            kept = held
            out = held.Remove("{round}") ?? Map<int, int>()
            held.Remove("b")
            for k, v in kept {
                held[k] = v
            }
            mut ents = List<Entry<string, Map<int, int>>>()
            for e in kept {
                total = total + e.Value.Count - 100
                ents.Add(e)
                ents.Add(Entry(e.Key, Make(10)))
                ents.Add(e with { Key = "{round} {e.Key}" })
            }
            other = held
            held.Clear()
            held["c"] = Make(100)
            held.Clear()
            mut ls = List<Map<int, int>>()
            ls.Add(Make(10))
            ls.Add(Make(10))
            ls[0] = ls[1]
            ls[1] = Make(100)
            total = total + Early(1000) + Seven(q.A) + Seven(b) - Seven(a) + h() + Seven(ms[0]) + Seven(nested[0] ?? Map<int, int>()) + (words["a"] ?? "").Bytes.Count - (words["{round}"] ?? "").Bytes.Count - 36
            total = total + Seven(out) + Seven(ls[1]) - 14 + other.Count + kept.Count - 4 + ents.Count - 6
        }
        print(round)
        print(total)
        """;

    private static Compilation Compile(string text, CheckedRuntime runtime, params string[] grants) =>
        Builder.Compile(SourceText.FromString("program.kz", text), grants, runtime, testBuild: true);

    private (int Code, IReadOnlyList<string> Output, string Error) BuildAndRun(string text, CheckedRuntime runtime, string name, params string[] grants)
    {
        var compilation = Compile(text, runtime, grants);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        return Toolchain.Run(toolchain.Build(compilation.Program, name));
    }

    // A program built as `BuildAndRun` builds it and run with `KURZ_THREADS` set to 1, on one thread (U35), for a program whose
    // expectation follows that thread's order of the actors, first in, first out, as a corpus case marked `// threads: 1` does, and with
    // `KURZ_TRACE` set to 0, where `BuildAndRun` leaves the trace on, so that the error line stands alone on standard error, as
    // `ActorTests` runs its programs.
    private (int Code, IReadOnlyList<string> Output, string Error) BuildAndRunOne(string text, CheckedRuntime runtime, string name)
    {
        var compilation = Compile(text, runtime);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        return Toolchain.Run(toolchain.Build(compilation.Program, name), "0", "1");
    }

    private static void Ran((int Code, IReadOnlyList<string> Output, string Error) run, int code, string[] lines, string error)
    {
        Assert.Equal(lines, run.Output);
        Assert.Equal((code, error), (run.Code, run.Error));
    }

    /// <summary>The run ended with the system's signal before it printed: neither 0 nor the runtime's error exit 1, and no error line of the runtime.</summary>
    private static void Crashed((int Code, IReadOnlyList<string> Output, string Error) run)
    {
        Assert.True(run.Code is not 0 and not 1, $"exit {run.Code}");
        Assert.Empty(run.Output);
        Assert.DoesNotContain("error:", run.Error, StringComparison.Ordinal);
    }

    /// <summary>The runtime and the standard library of this machine's target with each file's text edited where <paramref name="edits"/> names its path; each text it replaces is there.</summary>
    internal static CheckedRuntime Edited(params (string Path, string Old, string New)[] edits) => EditedFor(Builder.HostTarget!.Value, edits);

    /// <summary>As <see cref="Edited"/>, the runtime and the standard library of <paramref name="target"/>.</summary>
    internal static CheckedRuntime EditedFor(Target target, (string Path, string Old, string New)[] edits)
    {
        var files = Runtime.Files.Select(f =>
        {
            var text = Encoding.UTF8.GetString(f.Bytes);
            foreach (var (path, old, @new) in edits.Where(e => e.Path == f.Path))
            {
                Assert.Contains(old, text, StringComparison.Ordinal);
                text = text.Replace(old, @new, StringComparison.Ordinal);
            }

            return new RuntimeFile(f.Path, Encoding.UTF8.GetBytes(text));
        }).ToList();
        Assert.All(edits, e => Assert.Contains(files, f => f.Path == e.Path));
        var errors = new List<string>();
        var runtime = Runtime.Check(files, target, errors);
        Assert.Empty(errors);
        return runtime;
    }

    private static string TargetFile => $"runtime/{Runtime.Directory(Builder.HostTarget!.Value)}/{Runtime.Directory(Builder.HostTarget!.Value)}.kz";

    /// <summary>The runtime of this machine's target whose system gives 16 pieces of memory and refuses every request after them.</summary>
    internal static CheckedRuntime Budget() => Edited(BudgetIn(TargetFile));

    /// <summary>The edit of <see cref="Budget"/>, of the runtime's file <paramref name="file"/>.</summary>
    private static (string Path, string Old, string New) BudgetIn(string file) => (file, "pub byte* Memory(long bytes) {", """
        thread static mut long pieces = 0

        pub byte* Memory(long bytes) {
            mut long taken = 0
            raw {
                pieces = pieces + 1
                taken = pieces
            }

            if taken > 16 {
                return null
            }

            return Granted(bytes)
        }

        byte* Granted(long bytes) {
        """);

    /// <summary>
    /// The runtime of this machine's target whose system gives the mappings of 2 mebibytes the allocator takes its aligned pieces of a
    /// mebibyte from, which it carves the pages of its blocks of up to 262144 bytes from, and refuses every other request: a block of its
    /// own, which a larger request takes, is refused.
    /// </summary>
    private static CheckedRuntime PiecesOnly() => Edited((TargetFile, "pub byte* Memory(long bytes) {", """
        pub byte* Memory(long bytes) {
            if bytes != 2097152 {
                return null
            }

            return Granted(bytes)
        }

        byte* Granted(long bytes) {
        """));

    /// <summary>
    /// The runtime of this machine's target whose system refuses a request that would take what it gave and was not given back past
    /// 64 mebibytes; its own `Memory`, `Release` and `Resize` run behind the count, a `Resize` counted by what it adds, with the edits
    /// <paramref name="more"/> beside them.
    /// </summary>
    internal static CheckedRuntime Bytes(params (string Path, string Old, string New)[] more) => Edited([.. Counting, .. more]);

    /// <summary>The edits of <see cref="Bytes"/>: the target's `Memory`, `Release` and `Resize` behind the count.</summary>
    private static (string Path, string Old, string New)[] Counting => CountingIn(TargetFile);

    /// <summary>The edits of <see cref="Counting"/>, of the runtime's file <paramref name="file"/>.</summary>
    private static (string Path, string Old, string New)[] CountingIn(string file) =>
    [
        (file, "pub byte* Memory(long bytes) {", """
            thread static mut long live = 0

            pub byte* Memory(long bytes) {
                mut long total = 0
                raw {
                    live = live + bytes
                    total = live
                }

                if total > 67108864 {
                    return null
                }

                return Granted(bytes)
            }

            byte* Granted(long bytes) {
            """),
        (file, "pub void Release(byte* p, long bytes) {", """
            pub void Release(byte* p, long bytes) {
                raw {
                    live = live - bytes
                }

                Released(p, bytes)
            }

            void Released(byte* p, long bytes) {
            """),
        (file, "pub byte* Resize(byte* p, long bytes, long grown) {", """
            pub byte* Resize(byte* p, long bytes, long grown) {
                mut long total = 0
                raw {
                    live = live + grown - bytes
                    total = live
                }

                mut byte* q = null
                if total <= 67108864 {
                    q = Resized(p, bytes, grown)
                }

                if q == null {
                    raw {
                        live = live - grown + bytes
                    }
                }

                return q
            }

            byte* Resized(byte* p, long bytes, long grown) {
            """),
    ];

    /// <summary>The edit that has the thread keep no freed block of more than 262144 bytes, so that each one's `Free` gives it back to the system.</summary>
    private static readonly (string Path, string Old, string New) KeptNone = ("std/std.kz", "keptBytes + bytes <= 33554432", "keptBytes + bytes <= 0");

    /// <summary>
    /// The edit of the runtime that has <c>eprint("end actors")</c> end every actor of the program, its heap freed whole as at the end of the
    /// program (U13; design record, section 3), and write nothing, so that the top-level code reads after it what it holds of the actors.
    /// </summary>
    internal static readonly (string Path, string Old, string New) EndingActors = ("runtime/common/runtime.kz", "pub void Print(int fd, string text, string file, int line) {\n", """
        bool Ending(string text) {
            ending = "end actors"
            if text.Bytes.Count != ending.Bytes.Count {
                return false
            }

            raw {
                mut long i = 0
                while i < 10 {
                    if text.Pointer[i] != ending.Pointer[i] {
                        return false
                    }

                    i = i + 1
                }
            }

            return true
        }

        pub void Print(int fd, string text, string file, int line) {
            if fd == 2 && Ending(text) {
                EndActors()
                return
            }

        """);

    /// <summary>
    /// The runtime of this machine's target whose `Memory` and `Resize` count the bytes the system gives, by a `Memory` and by the
    /// growth of a `Resize`, none of them counted back by `Release`, and whose `Memory` refuses a request that takes them past
    /// <paramref name="limit"/>; a `Resize` is counted and not refused, since `Reallocate` takes a kept block after a refused one.
    /// </summary>
    private static CheckedRuntime Taking(long limit) => Edited(TakingIn(TargetFile, limit));

    /// <summary>The edits of <see cref="Taking"/>, of the runtime's file <paramref name="file"/>.</summary>
    private static (string Path, string Old, string New)[] TakingIn(string file, long limit) =>
    [
        (file, "pub byte* Memory(long bytes) {", $$"""
            thread static mut long taken = 0

            pub byte* Memory(long bytes) {
                mut long total = 0
                raw {
                    total = taken + bytes
                }

                if total > {{limit}} {
                    return null
                }

                byte* p = Granted(bytes)
                if p != null {
                    raw {
                        taken = total
                    }
                }

                return p
            }

            byte* Granted(long bytes) {
            """),
        (file, "pub byte* Resize(byte* p, long bytes, long grown) {", """
            pub byte* Resize(byte* p, long bytes, long grown) {
                byte* q = Resized(p, bytes, grown)
                if q != null {
                    raw {
                        taken = taken + grown - bytes
                    }
                }

                return q
            }

            byte* Resized(byte* p, long bytes, long grown) {
            """),
    ];

    [Fact]
    public void A_test_s_edit_of_the_runtime_builds_against_the_runtime_of_windows_on_every_system()
    {
        // Three edits of the target's runtime that add a name of their own, a `thread static mut` count, `BudgetIn`, `CountingIn` and
        // `TakingIn`, are checked against the runtime of Windows on every system, so that a local of `windows.kz` that takes such a name is red on Linux too and not first in the job
        // `compiler-windows` (knowledge/a-local-of-the-runtime-takes-no-name-a-test-s-edit-adds.md); the positive control is the check
        // of each edit against this machine's own runtime, which the tests that use them run
        const string windows = "runtime/windows/windows.kz";
        EditedFor(Target.Windows, [BudgetIn(windows)]);
        EditedFor(Target.Windows, CountingIn(windows));
        EditedFor(Target.Windows, TakingIn(windows, 1));
    }

    /// <summary>
    /// The fenced allocator gives the memory of a freed block's pages back to the system (<see cref="Fence"/>, Linux): a program that
    /// grows 2,000 lists of 512 items, one at a time, peaks under the fence at less than 32 MiB, the line <c>VmHWM</c> of its
    /// <c>/proc/self/status</c>, where a fence that makes a freed block's pages inaccessible and keeps them, its edit without the
    /// <c>madvise</c>, holds every page it ever gave and peaks at more than twice as much, the positive control.
    /// </summary>
    [Fact]
    public void The_fence_gives_the_memory_of_a_freed_block_back_to_the_system()
    {
        if (!OperatingSystem.IsLinux())
        {
            return; // the fence decommits a freed block's pages on Windows, where no `/proc/self/status` reads the peak
        }

        const string text = """
            long | IoError Peak() {
                bytes = File.ReadAll("/proc/self/status")
                text = string.FromUtf8(bytes) else {
                    InvalidUtf8 => ""
                }

                for line in text.Split('\n') {
                    if line.StartsWith("VmHWM:") {
                        return long.Parse(line.Replace("VmHWM:", "").Replace("kB", "").Trim()) else {
                            ParseError => -1
                        }
                    }
                }

                return -1
            }

            mut total = 0
            for round in 0..<2000 {
                mut xs = List<int>()
                for i in 0..<512 {
                    xs.Add(i)
                }

                total = total + xs.Count
            }

            print(total)
            match Peak() {
                long kb => print(kb)
                IoError e => print(e)
            }

            """;
        var given = BuildAndRun(text, Fenced, "fence-given-back");
        Assert.Equal((0, ""), (given.Code, given.Error));
        Assert.Equal("1024000", given.Output[0]);
        var kept = Fence.Select(e => e.New.Contains("madvise(Ptr<void>", StringComparison.Ordinal) ? (e.Path, e.Old, e.New[..e.New.IndexOf('\n', StringComparison.Ordinal)]) : e).ToArray();
        Assert.Single(Fence, e => e.New.Contains("madvise(Ptr<void>", StringComparison.Ordinal));
        var held = BuildAndRun(text, Edited(kept), "fence-kept");
        Assert.Equal((0, ""), (held.Code, held.Error));
        var (givenPeak, heldPeak) = (long.Parse(given.Output[1], CultureInfo.InvariantCulture), long.Parse(held.Output[1], CultureInfo.InvariantCulture));
        Assert.True(givenPeak is > 0 and < 32 * 1024, $"the fenced run peaked at {givenPeak} kB");
        Assert.True(heldPeak > 2 * givenPeak, $"the run that keeps the pages peaked at {heldPeak} kB, the fenced one at {givenPeak} kB");
    }

    /// <summary>The line the fenced allocator's `Free` writes to the error stream before it ends the process (<see cref="Fence"/>).</summary>
    private const string FreeSizeLine = "fence: Free was given a size other than its block was allocated with\n";

    /// <summary>
    /// The edits that make the allocator take every block from pages of its own, which end at a page the system makes inaccessible,
    /// as Electric Fence places a block by default, and make them unreachable when the block is freed, so that a write past a
    /// block's end and a read or a write of a freed block end the process with the system's signal; nothing is used again, and the
    /// memory of a freed block's pages goes back to the system while its addresses stay inaccessible, so that a run holds the memory
    /// of the blocks it has not freed alone: a program that makes and frees millions of blocks, as the searches of a `Regex` do,
    /// runs in the memory a program of its live blocks takes. A block
    /// ends where its size rounded up to 16 ends, so that its address stays a multiple of 16, as the allocation entry gives it: a
    /// write past the size asked for that stays within that rounding is not seen by the page after it. The block's header holds the
    /// size the allocation asked for, and `Free` holds the size it is given against it: another size writes
    /// <see cref="FreeSizeLine"/> to the error stream and ends the process as a write past the block's end does. The check at `Free`
    /// sees a size written by hand whose block is too small within the rounding, as HMAC-SHA256's state made 1288 bytes where its
    /// code writes 1296, seen only by the `Free` of 1312 bytes against the 1304 asked for, and so 264 where the form of pull request
    /// 159 writes 272, the mutation its judge named. The thread keeps no freed block: a kept block stays readable so that a request can take it, so the fence gives
    /// every block back to the system; and the target's `Resize` grows none, since a block grown in place would reach past the page
    /// after its end.
    /// </summary>
    internal static (string Path, string Old, string New)[] Fence => FenceOf(Builder.HostTarget!.Value);

    /// <summary>The edits of <see cref="Fence"/> for the runtime of <paramref name="target"/>.</summary>
    private static (string Path, string Old, string New)[] FenceOf(Target target)
    {
        var file = $"runtime/{Runtime.Directory(target)}/{Runtime.Directory(target)}.kz";
        (string Path, string Old, string New)[] allocator =
        [
            ("std/std.kz", "if size > 262144 {", "if size >= 0 {"),
            ("std/std.kz", "keptBytes + bytes <= 33554432", "keptBytes + bytes <= 0"),
            // the size the allocation asked for, in the header's fifth word, which no field takes
            ("std/std.kz", "            if p != null {\n                Enlist(heap, p)\n", "            if p != null {\n                *Ptr<long>(p + 32) = size\n                Enlist(heap, p)\n"),
            ("std/std.kz", "                moved = p\n", "                *Ptr<long>(block + 32) = grown\n                moved = p\n"),
            ("std/std.kz", "            long bytes = *Ptr<long>(block)\n",
                "            long bytes = *Ptr<long>(block)\n" +
                "            if *Ptr<long>(block + 32) != size {\n" +
                $"                string line = \"{FreeSizeLine.Replace("\n", "\\n", StringComparison.Ordinal)}\"\n" +
                $"                sys.Write(2, line.Pointer, {Encoding.UTF8.GetByteCount(FreeSizeLine)})\n" +
                "                block[bytes] = 1\n" + // the first byte of the page after the block's end
                "            }\n\n"),
        ];
        return target == Target.Windows
            ?
            [
                .. allocator,
                // the block's pages, by the one call of MEM_COMMIT | MEM_RESERVE that `Memory` makes, in the 65536 bytes a reservation is
                // placed in at a time, whose rest after them no other reservation can take, so that it is not accessible; where the pages
                // fill whole pieces of 65536, MEM_RESERVE and PAGE_NOACCESS for them and one page after them, then MEM_COMMIT and
                // PAGE_READWRITE for the block's
                (file, "        p = Ptr<byte>(VirtualAlloc(null, ulong(bytes), 12288, 4))",
                    "        long pages = (bytes + 4095) / 4096 * 4096\n" +
                    "        mut byte* start = null\n" +
                    "        if pages % 65536 != 0 {\n" +
                    "            start = Ptr<byte>(VirtualAlloc(null, ulong(pages), 12288, 4))\n" +
                    "        } else {\n" +
                    "            start = Ptr<byte>(VirtualAlloc(null, ulong(pages + 4096), 8192, 1))\n" +
                    "            if start != null && VirtualAlloc(Ptr<void>(start), ulong(pages), 4096, 4) == null {\n" +
                    "                start = null\n" +
                    "            }\n" +
                    "        }\n\n" +
                    "        if start != null {\n" +
                    "            p = start + pages - bytes\n" +
                    "        }"),
                (file, "VirtualFree(Ptr<void>(p), 0, 32768)", "VirtualFree(Ptr<void>(p), ulong(bytes), 16384)"), // MEM_DECOMMIT: the pages stay reserved
            ]
            :
            [
                .. allocator,
                // the block's pages and one page after them, which `mprotect` makes inaccessible (PROT_NONE)
                (file, "pub byte* Memory(long bytes) {",
                    "pub byte* Memory(long bytes) {\n" +
                    "    long pages = (bytes + 4095) / 4096 * 4096\n" +
                    "    mut byte* p = Mapped(pages + 4096)\n" +
                    "    raw {\n" +
                    "        if p != null {\n" +
                    "            if mprotect(Ptr<void>(p + pages), 4096, 0) == 0 {\n" +
                    "                p = p + pages - bytes\n" +
                    "            } else {\n" +
                    "                p = null\n" +
                    "            }\n" +
                    "        }\n" +
                    "    }\n\n" +
                    "    return p\n" +
                    "}\n\n" +
                    "byte* Mapped(long bytes) {"),
                // the block's pages, from the first, made inaccessible (`mprotect` with `PROT_NONE`) and then given back to the system
                // (`madvise` with `MADV_DONTNEED`, 4): the pages stay mapped, as MEM_DECOMMIT keeps them reserved on Windows, in a
                // mapping with the flags of its neighbours, which the system joins with them, so that the count of mappings stays low
                (file, "    int mprotect(void* address, long length, int protection)", "    int mprotect(void* address, long length, int protection)\n    int madvise(void* address, long length, int advice)"),
                (file, "munmap(Ptr<void>(p), bytes)",
                    "mprotect(Ptr<void>(p + bytes - (bytes + 4095) / 4096 * 4096), (bytes + 4095) / 4096 * 4096, 0)\n" +
                    "        madvise(Ptr<void>(p + bytes - (bytes + 4095) / 4096 * 4096), (bytes + 4095) / 4096 * 4096, 4)"),
                (file, "pub byte* Resize(byte* p, long bytes, long grown) {", "pub byte* Resize(byte* p, long bytes, long grown) {\n    return null\n}\n\nbyte* Resized(byte* p, long bytes, long grown) {"),
            ];
    }

    private static readonly Lazy<CheckedRuntime> FencedRuntime = new(() => Edited(Fence));

    /// <summary>The runtime of this machine's target with the allocator <see cref="Fence"/> makes, which the corpus runner builds every case with too.</summary>
    internal static CheckedRuntime Fenced => FencedRuntime.Value;

    [Fact]
    public void Lists_are_values_whose_storage_is_shared_until_one_side_writes()
    {
        Ran(BuildAndRun(Values, toolchain.Runtime, "list-values"), 0, ValuesPrint, "");
        Ran(BuildAndRun(Sharing, toolchain.Runtime, "list-sharing"), 0, SharingPrint, "");
        Ran(BuildAndRun(Strings, toolchain.Runtime, "string-values", "raw"), 0, StringsPrint, "");
        Ran(BuildAndRun(Maps, toolchain.Runtime, "map-values"), 0, MapsPrint, "");
        Ran(BuildAndRun(MapMembers, toolchain.Runtime, "map-members"), 0, MapMembersPrint, "");
        Ran(BuildAndRun(Searches, toolchain.Runtime, "list-searches"), 0, SearchesPrint, "");
        Ran(BuildAndRun(Edits, toolchain.Runtime, "list-edits"), 0, EditsPrint, "");
        Ran(BuildAndRun(Sorts, toolchain.Runtime, "list-sorts"), 0, SortsPrint, "");
        Ran(BuildAndRun(Pieces, toolchain.Runtime, "string-pieces"), 0, PiecesPrint, "");
        Ran(BuildAndRun(ListWrites, toolchain.Runtime, "list-writes"), 0, ListWritesPrint, "");
        Ran(BuildAndRun(Fields, toolchain.Runtime, "field-collections"), 0, FieldsPrint, "");
        Ran(BuildAndRun(Weak, toolchain.Runtime, "weak-values"), 0, WeakPrint, "");
        Ran(BuildAndRun(Equality, toolchain.Runtime, "class-equality"), 0, EqualityPrint, "");
        Ran(BuildAndRun(Inheritance, toolchain.Runtime, "class-inheritance"), 0, InheritancePrint, "");
        Ran(BuildAndRun(FunctionFields, toolchain.Runtime, "function-fields"), 0, FunctionFieldsPrint, "");
        Ran(BuildAndRun(Interfaces, toolchain.Runtime, "class-interfaces"), 0, InterfacesPrint, "");
        Ran(BuildAndRun(ClassArms, toolchain.Runtime, "class-arms"), 0, ClassArmsPrint, "");
    }

    [Fact]
    public void An_integer_shows_the_digits_dotnet_writes_in_a_print_a_hole_a_list_and_a_data_value()
    {
        // both signs of every length, each side of each power of ten, the ends of the range, and a xorshift sequence whose groups of
        // four and of two digits take every pair of the runtime's table
        var longs = new List<long> { long.MinValue, long.MaxValue, 0 };
        for (var p = 1L; ; p *= 10)
        {
            longs.AddRange([p - 1, p, p + 1, -p, 1 - p, p * 9]);
            if (p > long.MaxValue / 10)
            {
                break;
            }
        }

        var ulongs = new List<ulong> { ulong.MaxValue, 0 };
        for (var p = 1UL; ; p *= 10)
        {
            ulongs.AddRange([p - 1, p, p + 1]);
            if (p <= ulong.MaxValue / 9)
            {
                ulongs.Add(p * 9);
            }

            if (p > ulong.MaxValue / 10)
            {
                break;
            }
        }

        var x = 88172645463325252UL;
        for (var i = 0; i < 400; i++)
        {
            x ^= x << 13;
            x ^= x >> 7;
            x ^= x << 17;
            longs.Add((long)x >> (int)(x % 61));
            ulongs.Add(x >> (int)(x % 61));
        }

        static string Literal(long v) => v == long.MinValue ? "-9223372036854775807 - 1" : v.ToString(CultureInfo.InvariantCulture);
        var text = $$"""
            data Pair(long L, ulong U)

            List<long> ls = [{{string.Join(", ", longs.Select(Literal))}}]
            List<ulong> us = [{{string.Join(", ", ulongs.Select(u => u.ToString(CultureInfo.InvariantCulture)))}}]
            for v in ls {
                print(v)
                print("<{v}>")
                print([v])
                print(Pair(v, 0))
            }
            for u in us {
                print(u)
                print("<{u}>")
                print([u])
                print(Pair(0, u))
            }
            """;
        string[] Shown(string digits, string pair) => [digits, $"<{digits}>", $"[{digits}]", $"Pair {{ {pair} }}"];
        var lines = longs.SelectMany(v => Shown(v.ToString(CultureInfo.InvariantCulture), $"L = {v.ToString(CultureInfo.InvariantCulture)}, U = 0"))
            .Concat(ulongs.SelectMany(u => Shown(u.ToString(CultureInfo.InvariantCulture), $"L = 0, U = {u.ToString(CultureInfo.InvariantCulture)}")))
            .ToArray();
        Ran(BuildAndRun(text, toolchain.Runtime, "integer-texts"), 0, lines, "");
    }

    /// <summary>D5, K2: <c>with</c> on a block read from a field of an instance through its path, while a method gives the field another block.</summary>
    private const string WithFieldPath = """
        data Big(List<int> Xs, Big? Next)

        class Holder(mut Big B) {
            pub List<int> Change() {
                B = Big([9], null)
                return [7]
            }
        }

        h = Holder(Big([1, 2, 3], null))
        b = h.B with { Xs = h.Change() }
        print(b.Xs)
        print(h.B.Xs)

        """;

    /// <summary>D5, K2, K7: <c>with</c> on a block read from a field by its name alone in a method, while a method gives the field another block.</summary>
    private const string WithFieldName = """
        data Big(List<int> Xs, Big? Next)

        class Holder(mut Big B) {
            pub List<int> Change() {
                B = Big([9], null)
                return [7]
            }

            pub Big Copy() => B with { Xs = Change() }
        }

        h = Holder(Big([1, 2, 3], null))
        b = h.Copy()
        print(b.Xs)
        print(h.B.Xs)

        """;

    /// <summary>D5, K2, F11: <c>with</c> on a block read from a field of an instance through its path, while a lambda gives the field another block.</summary>
    private const string WithFieldLambda = """
        data Big(List<int> Xs, Big? Next)

        class Holder(mut Big B)

        h = Holder(Big([1, 2, 3], null))
        f = () => {
            h.B = Big([9], null)
            return [7]
        }
        b = h.B with { Xs = f() }
        print(b.Xs)
        print(h.B.Xs)

        """;

    private const string HandleTarget = """
        class Journal(mut File Out) {
            pub int Swap(File next) {
                Out = next
                return 2
            }

            pub Bytes Again(File next) {
                Out = next
                return "xy".Bytes
            }

            pub int | IoError ReadOwn(mut Bytes into, File next) => Out.Read(mut into, this.Swap(next))
        }

        void | IoError Run() {
            File.WriteAll("held-read.txt", "abc".Bytes)
            log = Journal(File.Open("held-read.txt"))
            mut buffer = Bytes()
            print(log.Out.Read(mut buffer, log.Swap(File.Open("held-read.txt"))))
            print(log.Out.Read(mut buffer, 5))
            print(log.ReadOwn(mut buffer, File.Open("held-read.txt")))
            print(log.Out.Read(mut buffer, 5))
            out = Journal(File.Create("held-write.txt"))
            out.Out.Write(out.Again(File.Create("held-other.txt")))
            print(File.ReadAll("held-write.txt").Count)
            print(File.ReadAll("held-other.txt").Count)
            File.Delete("held-read.txt")
            File.Delete("held-write.txt")
            File.Delete("held-other.txt")
        }

        Run() else {
            IoError e => print(e)
        }

        """;

    /// <summary>
    /// S5, issue 799: files the code of an <c>attempt</c> holds where it crashes, which the free of its heap closes by the list of its
    /// handles (<c>std.HandlesClosed</c>), beside one let go of in the middle of that list by an assignment, and the files of a
    /// <c>parallel</c> block's statements, whose heaps that code's heap takes over with their lists (<c>std.HandlesTaken</c>), beside
    /// one let go of at the end of the joined list; the count of the descriptors of the process after the runs is the count before them.
    /// </summary>
    private const string HandleWalk = """
        void Fail(bool fail) {
            xs = List<int>()
            if fail {
                print(xs[1])
            }
        }

        void | IoError Hold(bool fail) {
            first = File.Create("walk-a.txt")
            mut moved = File.Create("walk-b.txt")
            last = File.Create("walk-c.txt")
            moved = File.Create("walk-d.txt")
            first.Write("a".Bytes)
            moved.Write("d".Bytes)
            last.Write("c".Bytes)
            Fail(fail)
        }

        void | IoError Taken(bool fail) {
            mut kept = File.Create("walk-e.txt")
            parallel {
                f = File.Create("walk-f.txt")
                g = File.Create("walk-g.txt")
            }

            kept = File.Create("walk-h.txt")
            f.Write("f".Bytes)
            g.Write("g".Bytes)
            kept.Write("h".Bytes)
            Fail(fail)
        }

        int Run(bool taken, bool fail) {
            v = attempt {
                if taken {
                    Taken(fail) else {
                        IoError e => print(e)
                    }
                } else {
                    Hold(fail) else {
                        IoError e => print(e)
                    }
                }

                return 0
            } else {
                Crashed c => -1
            }

            return v
        }

        void | IoError Main() {
            warm = Run(false, true) + Run(true, true)
            before = Directory.List("/proc/self/fd").Count
            print("{warm} {Run(false, true)} {Run(false, false)} {Run(true, true)} {Run(true, false)}")
            Environment.Sleep(1s)
            after = Directory.List("/proc/self/fd").Count
            print("{after - before} descriptors more")
            print(File.ReadAll("walk-d.txt").Count + File.ReadAll("walk-h.txt").Count)
            for name in ["a", "b", "c", "d", "e", "f", "g", "h"] {
                File.Delete("walk-{name}.txt")
            }
        }

        Main() else {
            IoError e => print(e)
        }

        """;

    /// <summary>
    /// M7, D16 (issue 888): what code reads through a <c>mut</c> parameter, the place of its caller's it names, stays while a call it is
    /// given to runs, though that call replaces the value through the instance that holds it: the whole value given to a method without
    /// <c>mut</c> and to a function, a field of it, the instance it holds, a value whose text a method makes, by <c>print</c> and in a
    /// hole; and the block a place stands in stays while a <c>mut</c> method or a <c>mut</c> argument writes into it, one whose argument
    /// replaces the value before the place is taken among them; and the instance a property is read from and a function value that is
    /// called, each replaced by what it runs. Each string a round replaces is of 256 KiB, under the fenced allocator
    /// and behind the count.
    /// </summary>
    [Fact]
    public void What_is_read_through_a_mut_parameter_outlives_the_call_that_replaces_it()
    {
        foreach (var (name, runtime) in new[] { ("fenced", Fenced), ("counted", Bytes()) })
        {
            Ran(BuildAndRun(ReplacedWhileRead, runtime, "replaced-while-read-" + name), 0, ["y", "whole 40", "field 20", "instance 20", "text 20 20", "block 40", "late 20", "property 20", "called 20"], "");
        }
    }

    private const string ReplacedWhileRead = """
        data Page(string S) {
            pub mut bool Ask(Shop shop, string t) => Is(shop, t)

            pub bool Is(Shop shop, string t) {
                Replaced(shop)
                return S == t
            }
        }

        class Shop(mut Page Item, mut Clerk By, mut Note Paper) {
            pub bool Given(string t) => Asked(mut Item, this, t)

            pub bool Part(string t) => AskedPart(mut Item, this, t)

            pub bool Served(string t) => AskedClerk(mut By, this, t)

            pub int Printed() => Shown(mut Paper)

            pub void Said() {
                SaidBy(mut Paper)
            }

            pub void Renew() {
                Paper = Note(Grown("r", 18), null)
            }
        }

        class Clerk(string Name) {
            pub bool Is(Shop shop, string t) {
                shop.By = Clerk(Grown("r", 18))
                return Name == t
            }
        }

        data Note(string S, weak Shop? Of) {
            pub string Text() {
                shop = Of
                if shop != null {
                    shop.Renew()
                }

                if S == Grown("n", 18) {
                    return "y"
                }

                return ""
            }
        }

        data Leaf(string S) {
            pub mut void Grow(Tree tree) {
                S = "{S}+"
                tree.Item = Wrap(Leaf(Grown("w", 18)), null)
                S = "{S}*"
            }

            pub mut void Add(int n) {
                S = "{S}{n}"
            }
        }

        data Wrap(Leaf In, Wrap? Rest) {
            pub mut void Run(Tree tree) {
                In.Grow(tree)
                In.S = "{In.S}."
            }

            pub mut void Give(Tree tree) {
                GrownIn(mut In, tree)
                In.S = "{In.S}."
            }

            pub mut void Late(Tree tree) {
                In.Add(Swapped(tree))
            }
        }

        class Tree(mut Wrap Item)

        class Desk(mut Lamp On, mut (Desk) => int Run) {
            pub int Lit() => LitBy(mut On)

            pub int Ran() => RanBy(mut Run, this)

            pub void Renew() {
                On = Lamp(Grown("r", 18), null)
            }
        }

        class Lamp(string Name, weak Desk? Of) {
            pub int Size => Dimmed(Of) + Name.Bytes.Count
        }

        int Dimmed(Desk? desk) {
            if desk != null {
                desk.Renew()
            }

            return 0
        }

        int LitBy(mut Lamp lamp) => lamp.Size

        int RanBy(mut (Desk) => int run, Desk desk) => run(desk)

        (Desk) => int Counting(string seed) {
            return desk => Rerun(desk) + seed.Bytes.Count
        }

        int Rerun(Desk desk) {
            desk.Run = Counting("z")
            return 0
        }

        string Grown(string seed, int times) {
            mut s = seed
            for i in 0..<times {
                s = "{s}{s}"
            }

            return s
        }

        void Replaced(Shop shop) {
            shop.Item = Page(Grown("r", 18))
        }

        bool Same(Page p, Shop shop, string t) {
            Replaced(shop)
            return p.S == t
        }

        bool SameText(string s, Shop shop, string t) {
            Replaced(shop)
            return s == t
        }

        bool Asked(mut Page p, Shop shop, string t) => Same(p, shop, t)

        bool AskedPart(mut Page p, Shop shop, string t) => SameText(p.S, shop, t)

        bool AskedClerk(mut Clerk c, Shop shop, string t) => c.Is(shop, t)

        int Shown(mut Note n) => "{n}".Bytes.Count

        void SaidBy(mut Note n) {
            print(n)
        }

        void GrownIn(mut Leaf leaf, Tree tree) {
            leaf.S = "{leaf.S}+"
            tree.Item = Wrap(Leaf(Grown("w", 18)), null)
            leaf.S = "{leaf.S}*"
        }

        int Swapped(Tree tree) {
            tree.Item = Wrap(Leaf(Grown("w", 18)), null)
            return 7
        }

        int One(bool b) {
            if b {
                return 1
            }

            return 0
        }

        Shop Made() => Shop(Page(Grown("b", 18)), Clerk(Grown("c", 18)), Note(Grown("n", 18), null))

        mut whole = 0
        mut field = 0
        mut instance = 0
        mut text = 0
        mut left = 0
        mut block = 0
        mut late = 0
        mut property = 0
        mut called = 0
        for round in 0..<20 {
            asked = Made()
            whole = whole + One(asked.Item.Ask(asked, Grown("b", 18)))
            given = Made()
            whole = whole + One(given.Given(Grown("b", 18)))
            part = Made()
            field = field + One(part.Part(Grown("b", 18)))
            served = Made()
            instance = instance + One(served.Served(Grown("c", 18)))
            noted = Made()
            noted.Paper = Note(Grown("n", 18), noted)
            text = text + noted.Printed()
            left = left + One(noted.Paper.S == Grown("r", 18))
            tree = Tree(Wrap(Leaf(Grown("f", 18)), null))
            tree.Item.Run(tree)
            block = block + tree.Item.In.S.Bytes.Count - 262144
            other = Tree(Wrap(Leaf(Grown("f", 18)), null))
            other.Item.Give(other)
            block = block + other.Item.In.S.Bytes.Count - 262144
            last = Tree(Wrap(Leaf(Grown("f", 18)), null))
            last.Item.Late(last)
            late = late + last.Item.In.S.Bytes.Count - 262144
            stand = Desk(Lamp("", null), Counting(Grown("k", 18)))
            stand.On = Lamp(Grown("l", 18), stand)
            property = property + stand.Lit() - 262143
            called = called + stand.Ran() - 262143
        }

        said = Made()
        said.Paper = Note(Grown("n", 18), said)
        said.Said()
        print("whole {whole}")
        print("field {field}")
        print("instance {instance}")
        print("text {text} {left}")
        print("block {block}")
        print("late {late}")
        print("property {property}")
        print("called {called}")

        """;

    [Fact]
    public void No_block_is_read_or_written_after_it_is_freed()
    {
        var fenced = Fenced;
        Ran(BuildAndRun(Values, fenced, "list-values-fenced"), 0, ValuesPrint, "");
        Ran(BuildAndRun(Sharing, fenced, "list-sharing-fenced"), 0, SharingPrint, "");
        Ran(BuildAndRun(Strings, fenced, "string-values-fenced", "raw"), 0, StringsPrint, "");
        Ran(BuildAndRun(Maps, fenced, "map-values-fenced"), 0, MapsPrint, "");
        Ran(BuildAndRun(MapMembers, fenced, "map-members-fenced"), 0, MapMembersPrint, "");
        Ran(BuildAndRun(Searches, fenced, "list-searches-fenced"), 0, SearchesPrint, "");
        Ran(BuildAndRun(Edits, fenced, "list-edits-fenced"), 0, EditsPrint, "");
        Ran(BuildAndRun(Sorts, fenced, "list-sorts-fenced"), 0, SortsPrint, "");
        Ran(BuildAndRun(Pieces, fenced, "string-pieces-fenced"), 0, PiecesPrint, "");
        Ran(BuildAndRun(ListWrites, fenced, "list-writes-fenced"), 0, ListWritesPrint, "");
        Ran(BuildAndRun(Fields, fenced, "field-collections-fenced"), 0, FieldsPrint, "");
        Ran(BuildAndRun(Classes, fenced, "classes-fenced"), 0, ClassesPrint, "");
        Ran(BuildAndRun(DataBodies, fenced, "data-bodies-fenced"), 0, DataBodiesPrint, "");
        Ran(BuildAndRun(DataBodyFields, fenced, "data-body-fields-fenced"), 0, DataBodyFieldsPrint, "");
        Ran(BuildAndRun(AsmPlaces, fenced, "asm-places-fenced", "raw"), 0, AsmPlacesPrint, "");
        // X16, M7, A5 (issue 811): the same hole in an append in place to a `mut` parameter that names the field the method assigns: the
        // first piece borrows the bytes the field holds, which the method frees before the append reads the count of the block, and the
        // run ends with 139 where the read of the parameter takes no count of its own
        const string textHoleAppend = """
            class Doc(mut string Body) {
                pub string Text() {
                    Body = "new"
                    return "?"
                }

                pub void Run() {
                    Grow(mut Body, this)
                }
            }

            void Grow(mut string text, Doc d) {
                text = "{text}{d}"
            }

            doc = Doc("o")
            doc.Body = "{doc.Body}ld"
            doc.Body = "{doc.Body}er and older still"
            doc.Run()
            print(doc.Body)

            """;
        Ran(BuildAndRun(textHoleAppend, fenced, "text-hole-append-fenced"), 0, ["older and older still?"], "");
        // M7, A5 (issue 811): a hole whose text a class's `Text()` makes runs that method, which assigns the field an earlier hole reads
        // through a `mut` parameter; that read takes a count of its own, as before any other call, so that the bytes the interpolation
        // copies stay alive. Without it the block the first hole read loses its last holder before the copy, and the run ends with 139
        const string textHole = """
            class Doc(mut string Body) {
                pub string Text() {
                    Body = "new"
                    return "?"
                }

                pub void Run() {
                    Show(mut Body, this)
                }
            }

            void Show(mut string text, Doc d) {
                t = "{text}{d}"
                print(t)
            }

            doc = Doc("o")
            doc.Body = "{doc.Body}ld"
            doc.Body = "{doc.Body}er and older still"
            doc.Run()
            print(doc.Body)

            """;
        Ran(BuildAndRun(textHole, fenced, "text-hole-fenced"), 0, ["older and older still?", "new"], "");
        // the other values whose text runs that method (A3, A4, A10): a list, a nullable, a map, a field of a `data` value, an interface
        // and a type parameter limited to it, a data type's second use with other type arguments, `Box<Doc>` after `Box<int>`, and a
        // weak reference (A4 with R3), each a hole after the read of a `mut` parameter that names the field the method assigns,
        // which takes a count of its own; each line ends the run with 139 without its arm of `TextRuns`
        const string textHoleKinds = """
            interface Named {
                string Text()
            }

            data Wrap(Doc Inner)

            data Box<T>(T Value)

            data Two(Box<int> A, Box<Doc> B)

            data Link(weak Doc? To)

            class Doc(mut string Body) : Named {
                pub string Text() {
                    Body = "new"
                    return "?"
                }

                pub void Kinds() {
                    Body = "{Body} list"
                    InList(mut Body, [this])
                    Body = "{Body} maybe"
                    InMaybe(mut Body, this)
                    Body = "{Body} map"
                    mut m = Map<string, Doc>()
                    m["k"] = this
                    InMap(mut Body, m)
                    Body = "{Body} data"
                    InData(mut Body, Wrap(this))
                    Body = "{Body} named"
                    InNamed(mut Body, this)
                    Body = "{Body} limit"
                    InLimit(mut Body, this)
                    Body = "{Body} two"
                    InTwo(mut Body, Two(Box<int>(1), Box<Doc>(this)))
                    Body = "{Body} weak"
                    InLink(mut Body, Link(this))
                }
            }

            void InList(mut string text, List<Doc> ds) {
                t = "{text}{ds}"
                print(t)
            }

            void InMaybe(mut string text, Doc? d) {
                t = "{text}{d}"
                print(t)
            }

            void InMap(mut string text, Map<string, Doc> m) {
                t = "{text}{m}"
                print(t)
            }

            void InData(mut string text, Wrap w) {
                t = "{text}{w}"
                print(t)
            }

            void InTwo(mut string text, Two w) {
                t = "{text}{w}"
                print(t)
            }

            void InLink(mut string text, Link w) {
                t = "{text}{w}"
                print(t)
            }

            void InNamed(mut string text, Named n) {
                t = "{text}{n}"
                print(t)
            }

            void InLimit<T: Named>(mut string text, T x) {
                t = "{text}{x}"
                print(t)
            }

            doc = Doc("o")
            doc.Body = "{doc.Body}ld"
            doc.Kinds()
            print(doc.Body)

            """;
        Ran(BuildAndRun(textHoleKinds, fenced, "text-hole-kinds-fenced"), 0,
            ["old list[?]", "new maybe?", "new map[k: ?]", "new dataWrap { Inner = ? }", "new named?", "new limit?",
                "new twoTwo { A = Box { Value = 1 }, B = Box { Value = ? } }", "new weakLink { To = ? }", "new"], "");
        // a key of `SortBy` that changes the list it sorts through the instance whose field holds it, by a replacement, by an `Add` and
        // from inside a method, and of strings, whose items the replaced block lets go of: the list read is held across the keys and the
        // change stands (X8, section 12, the owner, 2026-11-01, "Change stands, as C#"); a key that frees the instance whose field holds
        // the list, which the read of `h.B` holds as a temporary to the end of its statement (R3, section 3); a key that changes nothing
        // sorts, which the item it moves shows; a key that reads the list through the instance sorts, and one that reads it before a
        // change and after it reads the list the field holds at that moment, the list read and then the new one; and a key that gives the
        // field on the way to the list another instance while a variable holds the one read sorts the list of the one read, and the new
        // one keeps its own (X8, assumed, as C# evaluates a call's receiver once)
        const string sortByChange = """
            class Bag(mut List<int> Items) {
                pub int Reset(int x) {
                    Items = [0]
                    return x
                }

                pub int Push(int x) {
                    Items.Add(x * 10)
                    return x
                }

                pub void SortMe() {
                    Items.SortBy(x => Reset(x))
                }
            }

            class Names(mut List<string> Items) {
                pub string Reset(string x) {
                    Items = ["z"]
                    return x
                }
            }

            class Journal(mut List<int> Items, mut List<int> Seen) {
                pub int Read(int x) {
                    Seen.Add(Items.Count)
                    if x == 3 {
                        Items = [0]
                    }
                    return x
                }
            }

            class Holder(mut Bag B) {
                pub int Swap(int x) {
                    B = Bag([0])
                    return x
                }
            }

            b = Bag([3, 1, 2])
            b.Items.SortBy(x => b.Reset(x))
            print(b.Items.Count)
            print(b.Items[0])
            c = Bag([3, 1, 2])
            c.Items.SortBy(x => c.Push(x))
            print(c.Items.Count)
            print(c.Items[0])
            print(c.Items[5])
            d = Bag([3, 1, 2])
            d.SortMe()
            print(d.Items[0])
            n = Names(["c", "a", "b"])
            n.Items.SortBy(x => n.Reset(x))
            print(n.Items[0])
            e = Bag([3, 1, 2])
            e.Items.SortBy(x => 0 - x)
            print(e.Items[1])
            h = Holder(Bag([3, 1, 2]))
            h.B.Items.SortBy(x => h.Swap(x))
            print(h.B.Items[0])
            g = Holder(Bag([3, 1, 2]))
            old = g.B
            g.B.Items.SortBy(x => g.Swap(x))
            print(old.Items)
            print(g.B.Items)
            r = Bag([3, 1, 2])
            r.Items.SortBy(x => r.Items.Count - x)
            print(r.Items[1])
            l = Journal([3, 1, 2], [9])
            l.Items.SortBy(x => l.Read(x))
            print(l.Seen)
            print(l.Items[0])

            """;
        Ran(BuildAndRun(sortByChange, fenced, "sortby-change-fenced"), 0, ["1", "0", "6", "3", "20", "0", "z", "2", "0", "[1, 2, 3]", "[0]", "2", "[9, 3, 1, 1]", "0"], "");

        // X12: a function a query of a list calls that changes the list through the instance whose field holds it, by a replacement, by an
        // `Add`, of ints and of strings, whose items the replaced block lets go of: the query reads the list as it was read, which it holds
        // with a count of its own across the calls, and the change stands; and an argument that replaces the list before the call, which
        // gives the function, while the list read before it is the one the query reads, read from the field, which the statement holds to
        // its end (InstanceField), and from a `mut` parameter that names the field, which no field read of the statement holds and whose
        // read takes a count of its own where an argument after it calls (`Calls` of the checker; issue 39, comment 7310839439)
        const string queryChange = """
            class Bag(mut List<int> Items) {
                pub int Reset(int x) {
                    Items = [0]
                    return x
                }

                pub bool Test(int x) {
                    Items = [0]
                    return x > 1
                }

                pub void Push(int x) {
                    Items.Add(x * 10)
                }

                pub (int) => int Selector() {
                    Items = [0]
                    return x => x + 1
                }

                pub List<int> Through() => Selected(mut Items)

                List<int> Selected(mut List<int> xs) => xs.Select(Selector())
            }

            class Names(mut List<string> Items) {
                pub string Reset(string x) {
                    Items = ["z"]
                    return x
                }

                pub string Join(string p, string q) {
                    Items = ["z"]
                    return "{p}{q}"
                }
            }

            a = Bag([3, 1, 2])
            print(a.Items.Select(x => a.Reset(x)))
            print(a.Items)
            b = Bag([3, 1, 2])
            b.Items.ForEach(x => b.Push(x))
            print(b.Items)
            c = Bag([3, 1, 2])
            print(c.Items.Any(x => c.Test(x)))
            d = Bag([3, 1, 2])
            print(d.Items.All(x => d.Test(x)))
            e = Bag([3, 1, 2])
            print(e.Items.Sum(x => e.Reset(x)))
            f = Names(["c", "a", "b"])
            print(f.Items.Max(x => f.Reset(x)))
            print(f.Items)
            g = Names(["c", "a", "b"])
            print(g.Items.Aggregate((x, y) => g.Join(x, y)))
            h = Names(["c", "a", "b"])
            print(h.Items.Aggregate("", (x, y) => h.Join(x, y)))
            i = Bag([3, 1, 2])
            print(i.Items.OrderBy(x => i.Reset(x)))
            print(i.Items)
            j = Names(["c", "a", "b"])
            print(j.Items.OrderBy(x => j.Reset(x)))
            print(j.Items)
            k = Names(["c", "a", "b"])
            print(k.Items.Select(x => k.Reset(x)))
            m = Bag([3, 1, 2])
            print(m.Items.Select(m.Selector()))
            n = Bag([3, 1, 2])
            print(n.Through())
            print(n.Items)

            """;
        Ran(BuildAndRun(queryChange, fenced, "query-change-fenced"), 0, ["[3, 1, 2]", "[0]", "[3, 1, 2, 30, 10, 20]", "true", "false", "6", "c", "[z]", "cab", "cab", "[1, 2, 3]", "[0]", "[a, b, c]", "[z]", "[c, a, b]", "[4, 2, 3]", "[4, 2, 3]", "[0]"], "");

        // Y6: the failure of a `check` shows each side after its text, and the `Text()` of the left side replaces the field the right
        // side was read through, a `mut` parameter, the place of its caller's, whose read takes no count of its own where nothing after it
        // in the statement calls (a field read holds its block to the statement's end); the path of the failure counts each side before it
        // makes a text, so that the right side's text reads the instance the field held, and lets go of both after
        const string checkOperands = """
            class Box(mut Probe Right) {
                pub void Run(Probe left) {
                    Check(left, mut Right)
                }

                void Check(Probe left, mut Probe right) {
                    check left == right
                }

                pub void Swap() {
                    Right = Probe(null, 9)
                }
            }

            class Probe(mut weak Box? Home, int N) {
                pub string Text() {
                    if Home != null {
                        Home.Swap()
                    }

                    return "probe {N}"
                }
            }

            first = Probe(null, 1)
            box = Box(Probe(null, 2))
            first.Home = box
            box.Run(first)

            """;
        Ran(BuildAndRun(checkOperands, fenced, "check-operands-fenced"), 1, [], "error: check-failed at program.kz:7:\nleft == right (probe 1 == probe 2)\n");
        // U17, M7: a call that waits parks its message, and a call of its chain runs the actor's own methods while it waits (section 6,
        // "Deadlocks", layer 1), so that one assigns a field the parked message read: a field passed to a `mut` parameter and read before
        // the wait, or before a direct call of the method that assigns it, which the count of such a read holds to its statement's end; a
        // field as an argument before the wait, a `for` over a field whose body waits and a key of `SortBy` that waits, which hold what
        // they read as they hold it across any call; `this` inside the key's lambda is no callback of U57, since a lambda can cross into
        // another actor's message (U12; the owner, 2026-11-20, #519, comment 7051071630, T49 (c) and T61 (a)), and `vouch`
        // takes `Valid`'s call out of U56's loop, a promise nothing checks (U58)
        const string actorWaits = """
            actor Store(Checker Check) {
                mut List<int> items = [1, 2, 3]

                pub int Waits() => Waited(mut items)

                pub int Direct() => Cleared(mut items)

                int Waited(mut List<int> xs) => Sum(xs, Check.Valid(this))

                int Cleared(mut List<int> xs) => Sum(xs, Clear())

                pub int Passed() => Sum(items, Check.Valid(this))

                pub int Looped() {
                    mut total = 0
                    for x in items {
                        total = total + x + Check.Valid(this)
                    }

                    return total
                }

                pub List<int> Sorted() {
                    items.SortBy(x => Check.Valid(this) - x)
                    return items
                }

                int Sum(List<int> xs, int k) => xs[0] + xs[1] + xs[2] + k

                pub void Reset() {
                    items = [7, 8, 9, 10]
                }

                int Clear() {
                    items = [7, 8, 9, 10]
                    return 0
                }
            }

            actor Checker {
                pub int Valid(Store store) {
                    vouch store.Reset()
                    return 0
                }
            }

            c = spawn Checker()
            print(spawn Store(c).Waits())
            print(spawn Store(c).Direct())
            print(spawn Store(c).Passed())
            print(spawn Store(c).Looped())
            print(spawn Store(c).Sorted())

            """;
        Ran(BuildAndRun(actorWaits, fenced, "actor-waits-fenced"), 0, ["6", "6", "6", "6", "[7, 8, 9, 10]"], "");
        // U12 (the owner, 2026-11-15, #519, comment 6896192351, Q2, Q3): a field's list copied as it crosses, beside a later argument's call
        // that waits and lets in a call of its chain that replaces the field, a read the statement holds to its end, so that the
        // replacement frees nothing the statement reads, before the copy or after it (the order is what
        // `corpus/actors/copy-left-to-right.kz` shows); the copy keeps the instance two items hold as one, and the weak link of another item points at it; and a field's instance given as a
        // result, copied before the method's count of it is let go of, which the field keeps for the next call, and a result's weak link to
        // an instance the result does not hold, null on arrival as the copy holds no copy of its target (Q3); and two arguments of one
        // message that reach one instance, between which a call that waits lets in a call of the chain whose result crosses in a session of
        // its own, arrive as one copy, the call's memo unharmed by the crossing in between (section 6)
        const string actorCrossing = """
            class Item(string Name, mut int V, mut weak Item? Twin)
            class Label(string Text)
            class Pin(weak Label? L)

            actor Sink(Label Kept) {
                pub string Take(List<Item> got, int k) {
                    first = got[0]
                    first.V = first.V + 1
                    t = got[1].Twin
                    if t != null {
                        return "{got[2].V} {t.Name} {t == got[0]} {k}"
                    }

                    return "none"
                }

                pub Label Give() => Kept

                pub Pin Mark() => Pin(Kept)

                pub string Both(Item x, string k, Item y) {
                    x.V = x.V + 100
                    return "{y.V} {k}"
                }
            }

            actor Store(Checker Check, Sink Target) {
                mut List<Item> items = []

                pub string Pass() {
                    a = Item("a {Check.Name()}", 1, null)
                    items = [a, Item("b", 2, a), a]
                    return Target.Take(copy items, Check.Valid(this))
                }

                pub void Reset() {
                    items = []
                }

                pub string Twice() {
                    one = Item("one", 1, null)
                    return Target.Both(copy one, Check.Fresh(this), copy one)
                }

                pub Label Made() => Label("made")
            }

            actor Checker {
                pub string Name() => "x"

                pub int Valid(Store store) {
                    store.Reset()
                    return 0
                }

                pub string Fresh(Store store) {
                    m = store.Made()
                    return m.Text
                }
            }

            word = "label"
            sink = spawn Sink(Label("kept {word}"))
            print(spawn Store(spawn Checker(), sink).Pass())
            print(sink.Give().Text)
            print(sink.Give().Text)
            print(sink.Mark().L == null)
            print(spawn Store(spawn Checker(), sink).Twice())

            """;
        Ran(BuildAndRun(actorCrossing, fenced, "actor-crossing-fenced"), 0, ["2 a x true 0", "kept label", "kept label", "true", "101 made"], "");
        // U12, U21: a message whose list crossed into its callee's heap before the call of the argument after it, which waits, while the callee
        // crashes, which frees that heap, and restarts (U22): built in a heap of its own and copied into the callee's heap of the moment
        // it is queued (Emitter.EmitMessage), so that the new instance reads the list the call gave it
        const string actorCrashWait = """
            actor Slow {
                pub int Get() => 7
            }

            actor Box {
                pub void Boom() {
                    throw "boom"
                }

                pub int Sum(List<int> xs, int k) {
                    mut total = k
                    for x in xs {
                        total = total + x
                    }

                    return total
                }
            }

            b = spawn Box()
            s = spawn Slow()
            send b.Boom()
            print(b.Sum([10, 20, 30], s.Get()))

            """;
        var crashWait = BuildAndRun(actorCrashWait, fenced, "actor-crash-wait-fenced");
        var (crashed, others) = ActorTests.Logged(crashWait.Error);
        Assert.Equal(["Box#1 crashed: thrown \"boom\" at program.kz:7"], crashed);
        Ran((crashWait.Code, crashWait.Output, others), 0, ["67"], "");
        // U12, U21: the same where the argument that waits comes before the list that crosses, to a callee that crashed once before the
        // call, so that the crash during the wait empties its first heap instead of freeing a later one: the heap taken before the wait
        // took the message and the list's copy (the review of pull request 554, T4), so the message is built in a heap of its own
        // wherever any argument can wait (Emitter.EmitMessage)
        const string actorCrashWaitFirst = """
            actor Slow {
                pub int Get() => 7
            }

            actor Box {
                pub void Boom() {
                    throw "boom"
                }

                pub int Ping() => 1

                pub int Sum(int k, List<int> xs) {
                    mut total = k
                    for x in xs {
                        total = total + x
                    }

                    return total
                }
            }

            b = spawn Box()
            s = spawn Slow()
            send b.Boom()
            print(b.Ping())
            send b.Boom()
            print(b.Sum(s.Get(), [10, 20, 30]))

            """;
        var crashWaitFirst = BuildAndRun(actorCrashWaitFirst, fenced, "actor-crash-wait-first-fenced");
        var (crashedFirst, othersFirst) = ActorTests.Logged(crashWaitFirst.Error);
        Assert.Equal(["Box#1 crashed: thrown \"boom\" at program.kz:7", "Box#1 crashed: thrown \"boom\" at program.kz:7"], crashedFirst);
        Ran((crashWaitFirst.Code, crashWaitFirst.Output, othersFirst), 0, ["1", "67"], "");
        // U6, U12, U20, U21: a message whose callee ends during the wait of an argument, as the child of a supervisor that crashed, which
        // frees its heap whole, its first page with it, and its slot of the table (section 6, the owner, 2026-11-16, #519, comment
        // 6919351399): built in a heap of its own (Emitter.EmitMessage) and copied at its queueing into the heap the top-level code
        // allocates in, since the reference finds no actor (the runtime's `ActorHeap`), so that no block of the freed heap is written, and
        // the call raises `actor-gone` at its line; on one thread, whose order runs `Boom` in the wait of the argument, where worker threads
        // can run `Sum` before the crash of `Parent` ends its child
        const string actorEndWait = """
            actor Slow {
                pub int Get() => 7
            }

            actor Box {
                pub int Sum(List<int> xs, int k, List<int> ys) => xs[0] + k + ys[2]
            }

            actor Parent {
                mut Box? kid = null

                pub void Make() {
                    kid = spawn Box()
                }

                pub Box? Kid() => kid

                pub void Boom() {
                    throw "parent"
                }
            }

            p = spawn Parent()
            p.Make()
            kid = p.Kid()
            s = spawn Slow()
            items = [10, 20, 30]
            if kid != null {
                print(kid.Sum(items, s.Get(), items))
                send p.Boom()
                print(kid.Sum(items, s.Get(), items))
            }

            """;
        var endWait = BuildAndRunOne(actorEndWait, fenced, "actor-end-wait-fenced");
        var (endCrashed, endOthers) = ActorTests.Logged(endWait.Error);
        Assert.Equal(["Parent#1 crashed: thrown \"parent\" at program.kz:19"], endCrashed);
        Ran((endWait.Code, endWait.Output, endOthers), 1, ["47"], "error: actor-gone at program.kz:31\n");
        // U12 (the owner, 2026-11-15, #519, comment 6895076937): a variable moved on one branch only, whose place the scope's end lets go of
        // through the test for the empty address, and on the other branch let go of as it is; a loop that takes its list, which lets go of
        // the items it did not move and of no moved one, as the list's last holder lets go of it (comment 6897778812, Q1 (b)); a variable
        // moved and assigned again in a loop, whose assignment lets go of no emptied place; and a parameter written `move`, which the
        // function lets go of where it leaves, after a `return` too, unless it moved it on
        const string actorMove = """
            class Cart(mut int Items, List<int> Marks)

            actor Shop {
                mut int total = 0

                pub void Add(Cart c) {
                    total = total + c.Items + c.Marks.Count
                }

                pub int Total() => total
            }

            void Branch(Shop s, bool give) {
                cart = Cart(1, [1])
                if give {
                    send s.Add(move cart)
                }
            }

            void Loop(Shop s) {
                carts = [Cart(10, [1]), Cart(20, [2, 2]), Cart(30, [3])]
                for c in carts {
                    if c.Items != 20 {
                        send s.Add(move c)
                    }
                }
            }

            void Again(Shop s) {
                mut cart = Cart(100, [0])
                for i in 0..<2 {
                    send s.Add(move cart)
                    cart = Cart(200, [i])
                }
            }

            int Keep(move Cart c, bool early) {
                if early {
                    return c.Items
                }

                return c.Marks.Count
            }

            void Pass(Shop s, move Cart c) {
                send s.Add(move c)
            }

            shop = spawn Shop()
            Branch(shop, true)
            Branch(shop, false)
            Loop(shop)
            Again(shop)
            print(Keep(move Cart(5, [1, 2]), true))
            print(Keep(move Cart(5, [1, 2]), false))
            Pass(shop, move Cart(1000, []))
            print(shop.Total())

            """;
        Ran(BuildAndRun(actorMove, fenced, "actor-move-fenced"), 0, ["5", "2", "1346"], "");
        // Z15 (section 6, the owner, 2026-12-04, issue 39, comment 7406997097, Q22c): a statement that the deadline of a `within` block
        // stops at a turn of its loop while it holds an item of the list it took and the instance it took with `move`, which it grew: in
        // the code of an `attempt`'s child, where the instance is a copy in the statement's heap, that heap and the crash's message are
        // freed before the block raises, and the code after the `attempt` reads and makes what it prints; in the top-level code, where the
        // statement is handed the instance with no copy, the frees the statement put off are made and its heap freed before the raise
        // that ends the process
        const string parallelStop = """
            class Cart(mut List<int> Marks)

            Cart Take(move Cart c) => c

            bool Spinning() => true

            words = ["ab", "c"]
            v = attempt {
                cart = Cart([1, 2])
                within 50ms {
                    parallel {
                        if Spinning() {
                            k = Take(move cart)
                            for w in words {
                                while Spinning() {
                                    if k.Marks.Count < 100 {
                                        k.Marks.Add(w.Bytes.Count)
                                    }
                                }
                            }
                        }

                        b = words.Count
                    }

                    print(b)
                }

                return 0
            } else {
                Crashed c => c.Place.Line
            }

            print(v)
            print(words)
            rest = [3, 4]
            print(rest)

            """;
        var stopped = BuildAndRun(parallelStop, fenced, "parallel-stop-fenced");
        Ran((stopped.Code, stopped.Output, RunTests.LeftOut(stopped.Error, ["Z15"])), 0, ["11", "[ab, c]", "[3, 4]"], "");
        const string parallelStopRoot = """
            class Cart(mut List<int> Marks)

            Cart Take(move Cart c) => c

            bool Spinning() => true

            cart = Cart([1, 2])
            print(cart.Marks)
            within 50ms {
                parallel {
                    if Spinning() {
                        k = Take(move cart)
                        while Spinning() {
                            if k.Marks.Count < 100 {
                                k.Marks.Add(k.Marks.Count)
                            }
                        }
                    }

                    b = 1
                }

                print(b)
            }

            """;
        Ran(BuildAndRun(parallelStopRoot, fenced, "parallel-stop-root-fenced"), 1, ["[1, 2]"], "error: call-timeout at program.kz:10\n");
        // U47 with Z5 (the owner, 2026-12-04, issue 519, comment 7406725057, AM1, "Follow Z5"; the copy of a shared instance draws no warning
        // in this build, where AM5's reading, said back and not answered, gives it the warning of issue 736): an instance the block of an `attempt` takes with `move`, read
        // and changed in the child after the caller's variable ended where the block starts and let go of it, from a variable of a function,
        // from one whose list a parameter holds too, which the child takes whole, from a parameter written `move`, and from a variable a loop
        // assigns again after each `attempt`
        const string attemptMove = """
            class Cart(mut int Items, List<int> Marks)

            int Grow(move Cart c) {
                c.Items = c.Items + 1
                return c.Items * 10 + c.Marks.Count
            }

            int Count(Cart c) => c.Items + c.Marks.Count

            int Local() {
                cart = Cart(1, [5, 6])
                n = attempt { Grow(move cart) } else {
                    Crashed c => -1
                }

                return n
            }

            int Shared(List<int> marks) {
                cart = Cart(3, marks)
                n = attempt { Count(move cart) } else {
                    Crashed c => -1
                }

                return n + marks.Count
            }

            int Handed(move Cart cart) {
                n = attempt { Grow(move cart) } else {
                    Crashed c => -1
                }

                return n
            }

            int Rounds() {
                mut total = 0
                mut cart = Cart(0, [])
                for i in 0..<3 {
                    n = attempt { Grow(move cart) } else {
                        Crashed c => -1
                    }

                    total = total + n
                    cart = Cart(i, [i])
                }

                return total + cart.Items
            }

            print(Local())
            kept = [1, 2, 3]
            print(Shared(kept))
            print(kept)
            print(Handed(move Cart(7, [])))
            print(Rounds())

            """;
        Ran(BuildAndRun(attemptMove, fenced, "attempt-move-fenced"), 0, ["22", "9", "[1, 2, 3]", "80", "44"], "");
        // the same in a method of an actor, whose moved instance holds the list of a field of the actor: the child takes it whole, and the
        // caller's variable lets go of the instance and not of the list the field holds, which the method reads after the `attempt`
        const string attemptMoveActor = """
            class Cart(mut int Items, List<int> Marks)

            int Grow(move Cart c) {
                c.Items = c.Items + 1
                return c.Items * 10 + c.Marks.Count
            }

            actor Shop {
                mut Cart box = Cart(1, [1, 2])
                mut int total = 0

                pub int Go() {
                    cart = Cart(box.Items, box.Marks)
                    n = attempt { Grow(move cart) } else {
                        Crashed c => -1
                    }

                    total = total + n
                    return total + box.Items + box.Marks.Count
                }

                pub List<int> Marks() => box.Marks
            }

            s = spawn Shop()
            print(s.Go())
            print(s.Go())
            print(s.Marks())

            """;
        Ran(BuildAndRun(attemptMoveActor, fenced, "attempt-move-actor-fenced"), 0, ["25", "47", "[1, 2]"], "");
        // U47 with Z5 (the owner, 2026-12-04, issue 519, comment 7406725057, AM6 and AM8, "Chained block to block"): an instance handed on
        // from block to block, read and changed in the inner child after the caller's variable ended where the outer block starts and the
        // outer child handed it on, through an `attempt` in an `attempt`, whose instance holds the list a parameter holds too, which each
        // level takes whole, through a statement of a `parallel` block in an `attempt`, and through an `attempt` in a statement; and (AM4, "A
        // copy for each run") an instance the body of a `retry` reads as `copy`, which the caller's variable keeps and reads after it; and
        // (comment 7408462055, Q1, Q2 and Q3) through three `attempt`s, in the body of a `retry` inside the block of an `attempt`, which
        // copies from the instance the block took, and in an `attempt` inside the body of a `retry`, which takes that run's copy
        const string attemptMoveChain = """
            class Cart(mut int Items, List<int> Marks)

            int Grow(move Cart c) {
                c.Items = c.Items + 1
                return c.Items * 10 + c.Marks.Count
            }

            int Nested(List<int> marks) {
                cart = Cart(1, marks)
                n = attempt {
                    w = attempt { Grow(move cart) } else {
                        Crashed c => -1
                    }

                    return w + 100
                } else {
                    Crashed c => -1
                }

                return n + marks.Count
            }

            int InParallel() {
                cart = Cart(2, [7])
                n = attempt {
                    parallel {
                        w = Grow(move cart)
                        z = 1
                    }

                    return w + z
                } else {
                    Crashed c => -1
                }

                return n
            }

            int InStatement(move Cart cart) {
                parallel {
                    n = attempt { Grow(move cart) } else {
                        Crashed c => -1
                    }
                    m = 5
                }

                return n + m
            }

            int Retried() {
                cart = Cart(5, [1])
                v = retry 2 as k {
                    Grow(move cart) + k
                } else {
                    -1
                }

                return v + cart.Items + cart.Marks.Count
            }

            int Deep(List<int> marks) {
                cart = Cart(1, marks)
                n = attempt {
                    w = attempt {
                        u = attempt { Grow(move cart) } else {
                            Crashed c => -1
                        }

                        return u + 1000
                    } else {
                        Crashed c => -1
                    }

                    return w + 100
                } else {
                    Crashed c => -1
                }

                return n + marks.Count
            }

            int RetriedInBlock() {
                cart = Cart(4, [1, 2])
                n = attempt {
                    w = retry 2 as k {
                        Grow(move cart) + k
                    } else {
                        -1
                    }

                    return w
                } else {
                    Crashed c => -1
                }

                return n
            }

            int BlockInRetry() {
                cart = Cart(6, [3])
                v = retry 2 as k {
                    attempt { Grow(move cart) + k } else {
                        Crashed c => -1
                    }
                } else {
                    -1
                }

                return v + cart.Items + cart.Marks.Count
            }

            kept = [1, 2, 3]
            print(Nested(kept))
            print(kept)
            print(InParallel())
            print(InStatement(move Cart(3, [4, 4])))
            print(Retried())
            print(Deep(kept))
            print(kept)
            print(RetriedInBlock())
            print(BlockInRetry())

            """;
        Ran(BuildAndRun(attemptMoveChain, fenced, "attempt-move-chain-fenced"), 0, ["126", "[1, 2, 3]", "32", "47", "68", "1126", "[1, 2, 3]", "53", "79"], "");
        // section 3, U12 (the owner, 2026-11-15, #519, comment 6902210646, Q5, "Copy all, share big unbuilt"): the results of an actor's
        // methods, a string, a list of strings, a map, a data value and an instance, each a copy in the caller's heap, read after every
        // actor's heap was freed whole (EndingActors), so that no block of a freed heap is reachable from the top-level code
        const string actorHeaps = """
            class Box(string Label, List<int> Xs)
            data Pair(string A, List<string> B)

            actor Maker {
                pub string Text(int n) => "text {n}"

                pub List<string> Words(int n) {
                    mut made = List<string>()
                    for i in 0..<n {
                        made.Add("w{i}")
                    }

                    return made
                }

                pub Map<string, int> Table(int n) {
                    mut m = Map<string, int>()
                    m["k{n}"] = n
                    return m
                }

                pub Pair Both(int n) => Pair("a{n}", ["b{n}"])

                pub Box Made(int n) => Box("box {n}", [n])
            }

            maker = spawn Maker()
            t = maker.Text(1)
            ws = maker.Words(3)
            table = maker.Table(2)
            p = maker.Both(4)
            b = maker.Made(5)
            eprint("end actors")
            print(t)
            print(ws)
            print(table["k2"] ?? 0)
            print(p.A)
            print(p.B)
            print(b.Label)
            print(b.Xs)

            """;
        Ran(BuildAndRun(actorHeaps, Edited([.. Fence, EndingActors]), "actor-heaps-fenced"), 0, ["text 1", "[w0, w1, w2]", "2", "a4", "[b4]", "box 5", "[5]"], "");
        Ran(BuildAndRun(Weak, fenced, "weak-fenced"), 0, WeakPrint, "");
        Ran(BuildAndRun(Equality, fenced, "class-equality-fenced"), 0, EqualityPrint, "");
        Ran(BuildAndRun(Inheritance, fenced, "class-inheritance-fenced"), 0, InheritancePrint, "");
        // K7, K2, section 3 (#286's round, M7): a property and a method whose body replaces the list a field holds, called in a statement that
        // read an item of that list before the call, an argument the call does not take as `mut`: the item read is held across the call,
        // and the list read after it is the new one
        const string propertyChange = """
            int Size(List<int> xs, int n) => xs.Count + n

            class Bag(mut List<List<int>> Items) {
                pub int Reset => Swap()

                pub int Swap() {
                    Items = [[7]]
                    return 0
                }
            }

            b = Bag([[1, 2, 3]])
            print(Size(b.Items[0], b.Reset))
            print(b.Items[0])
            c = Bag([[1, 2]])
            print(Size(c.Items[0], c.Swap()))
            print(c.Items[0])

            """;
        Ran(BuildAndRun(propertyChange, fenced, "property-change-fenced"), 0, ["3", "[7]", "2", "[7]"], "");
        Ran(BuildAndRun(FunctionFields, fenced, "function-fields-fenced"), 0, FunctionFieldsPrint, "");
        // U12, F11 (issue 587): the issue's program, a function value whose type writes `move` given a new value three times, then each
        // row of `ValueMoves` once: no argument a call hands over is let go of by the call's statement after the lambda let go of it
        const string valueMoveMain = """
            issue = (move Box a, Box b) => a.N + b.N
            mut n = 0
            for i in 0..<3 {
                n = n + Through(issue)
            }

            print(n)
            h = Holder(Box(5))
            o = Box(7)
            for row in 0..<11 {
                print(Run(row, h, o))
            }

            """;
        Ran(BuildAndRun(ValueMoves + valueMoveMain, fenced, "value-move-fenced"), 0, ["33", "11", "11", "24", "11", "11", "12", "11", "100", "100", "100", "17"], "");
        // O5, C4: each row of `ArmCases` twice, an arm's case let go of at the arm's end: none before a read of it in the arm, a return
        // of it or a `move` that hands it on; D9: each row of `UnionFields` and each case of the field twice
        const string armCasesMain = """
            held = Shelf(4)
            for row in 0..<15 {
                print("{Run(row, held)} {Run(row, held)}")
            }

            """;
        Ran(BuildAndRun(ArmCases + armCasesMain, fenced, "arm-cases-fenced"), 0, ["9 9", "4 4", "8 8", "11 11", "4 4", "9 9", "5 5", "5 5", "11 11", "17 17", "2 2", "5 5", "4 4", "9 9", "4 4"], "");
        const string unionFieldsMain = """
            for row in 0..<5 {
                print("{Run(row, 0)} {Run(row, 0)} {Run(row, 1)} {Run(row, 1)} {Run(row, 2)} {Run(row, 2)}")
            }

            """;
        Ran(BuildAndRun(UnionFields + unionFieldsMain, fenced, "union-fields-fenced"), 0, ["9 9 5 5 2 2", "18 18 10 10 4 4", "18 18 10 10 4 4", "9 9 5 5 2 2", "9 9 5 5 2 2"], "");
        // O5, O7: the case an arm holds, read and thrown with a bare `throw` (`ArmRethrows`)
        var listThrown = BuildAndRun(ArmRethrows + "print(ListRethrown(3))\nprint(ListRethrown(2))\nprint(ListRethrown(1))\n", fenced, "arm-rethrows-list-fenced");
        Assert.Equal(1, listThrown.Code);
        Assert.Equal(RethrownPrint, listThrown.Output);
        Assert.StartsWith("error: thrown at program.kz:33:\n[1, 7, 9]\n", listThrown.Error, StringComparison.Ordinal);
        var plainThrown = BuildAndRun(ArmRethrows + "print(PlainRethrown(3))\nprint(PlainRethrown(2))\nprint(PlainRethrown(1))\n", fenced, "arm-rethrows-plain-fenced");
        Assert.Equal(1, plainThrown.Code);
        Assert.Equal(RethrownPrint, plainThrown.Output);
        Assert.StartsWith("error: thrown at program.kz:45:\nInner { Xs = [1, 7, 9] }\n", plainThrown.Error, StringComparison.Ordinal);
        Ran(BuildAndRun(Interfaces, fenced, "class-interfaces-fenced"), 0, InterfacesPrint, "");
        Ran(BuildAndRun(ClassArms, fenced, "class-arms-fenced"), 0, ClassArmsPrint, "");
        // the first release a program lays out is of a class that holds another, whose release it lays out inside its own: the flag of
        // a release under way stands once in the program
        Ran(BuildAndRun("class A(B Inner)\nclass B(int N)\n\nvoid Show(A a) {\n    print(a.Inner.N)\n}\n\nShow(A(B(2)))\n", fenced, "class-holds-class-fenced"), 0, ["2"], "");
        // every way out of a block, as the budget's program takes them, in rounds few enough for a mapping per block
        Ran(BuildAndRun(Rounds.Replace("while round < 3000", "while round < 20", StringComparison.Ordinal), fenced, "list-rounds-fenced"), 0, ["20", "80020"], "");
        Ran(BuildAndRun(StringRounds.Replace("while round < 3000", "while round < 20", StringComparison.Ordinal), fenced, "string-rounds-fenced"), 0, ["20", "61460"], "");
        Ran(BuildAndRun(MapRounds.Replace("while round < 3000", "while round < 20", StringComparison.Ordinal), fenced, "map-rounds-fenced"), 0, ["20", "280"], "");
        Ran(BuildAndRun(ClassRounds.Replace("while round < 3000", "while round < 20", StringComparison.Ordinal), fenced, "class-rounds-fenced"), 0, ["20", "4000"], "");
        Ran(BuildAndRun(InheritanceRounds.Replace("while round < 3000", "while round < 20", StringComparison.Ordinal), fenced, "inheritance-rounds-fenced"), 0, ["20", "4000"], "");
        Ran(BuildAndRun(DataRounds.Replace("while round < 3000", "while round < 20", StringComparison.Ordinal), fenced, "data-rounds-fenced"), 0, ["20", "2181"], "");
        Ran(BuildAndRun(HeldInstanceRounds.Replace("while round < 3000", "while round < 20", StringComparison.Ordinal), fenced, "held-instance-rounds-fenced"), 0, ["20", "4000"], "");
        Ran(BuildAndRun(WeakHeldRounds.Replace("while round < 3000", "while round < 20", StringComparison.Ordinal), fenced, "weak-held-rounds-fenced"), 0, ["20", "4000"], "");
        Ran(BuildAndRun(BlockCopyRounds.Replace("while round < 3000", "while round < 20", StringComparison.Ordinal), fenced, "block-copy-rounds-fenced"), 0, ["20", "120220"], "");
        Ran(BuildAndRun(FunctionFieldRounds.Replace("while round < 3000", "while round < 20", StringComparison.Ordinal), fenced, "function-field-rounds-fenced"), 0, ["20", "20000"], "");
        Ran(BuildAndRun(InterfaceRounds.Replace("while round < 3000", "while round < 20", StringComparison.Ordinal), fenced, "interface-rounds-fenced"), 0, ["20", "4000"], "");
        // lists of more than 262144 bytes made and dropped, blocks the thread keeps and gives out again outside the fence: a `Where`
        // over 100000 items in five rounds
        const string where = "mut xs = List<long>()\nfor i in 0..<100000 {\n    xs.Add(long(i))\n}\nmut long total = 0\nfor r in 0..<5 {\n    total = total + long(xs.Where(x => x % 3 == 0).Count)\n}\nprint(total)\n";
        Ran(BuildAndRun(where, fenced, "list-where-fenced"), 0, ["166670"], "");
        // a call on a handle reads its target before its arguments (D11), and the read of a field of a class instance, by its path or
        // by its name in a method (K7), takes a count held to the statement's end, so that an argument that gives the field another
        // file lets go of none the call uses: each read reads the file the field held when the call began, and the write writes it (S5)
        Ran(BuildAndRun(HandleTarget, fenced, "handle-target-fenced"), 0, ["2", "3", "0", "3", "2", "0"], "");
        // the free of a heap reads the handles of its list before it frees a block of the heap, and the last count of a handle takes
        // it off that list before it frees its block, so that no walk of the list reads a freed handle (S5, issue 799); Windows has no
        // `/proc/self/fd` to count, so that there the program counts nothing and holds the walks alone
        var walk = BuildAndRunOne(Builder.HostTarget == Target.Linux ? HandleWalk : HandleWalk.Replace("Directory.List(\"/proc/self/fd\").Count", "0", StringComparison.Ordinal), fenced, "handle-walk-fenced");
        var (walkCrashed, walkOthers) = ActorTests.Logged(walk.Error);
        Assert.Equal(4, walkCrashed.Count);
        Assert.All(walkCrashed, c => Assert.EndsWith(" crashed: index-out-of-range at program.kz:4", c, StringComparison.Ordinal));
        Ran((walk.Code, walk.Output, walkOthers), 0, ["-2 -1 0 -1 0", "0 descriptors more", "2"], "");

        // `cmd = cmd.Arg(s).Arg(Take(mut s))`, a chain appended in place (S17), whose second argument gives `s` another block while
        // the first argument still holds the one it read: the read is counted for the statement (`Emitter.EmitCommandInPlace`), so the
        // child gets the string the first member read; the run is Linux's alone, whose `printf` the child runs
        if (Builder.HostTarget == Target.Linux)
        {
            const string commandChain = """
                string Take(mut string t) {
                    t = "{t}!"
                    return "b"
                }

                void | IoError | ExitError | InvalidUtf8 Show() {
                    mut s = "a{1}"
                    mut cmd = Command.New("printf").Arg("[%s][%s]")
                    cmd = cmd.Arg(s).Arg(Take(mut s))
                    print(string.FromUtf8(cmd.Output().Stdout))
                    print(s)
                }

                Show() else {
                    IoError e => print(e)
                    ExitError e => print(e)
                    InvalidUtf8 e => print(e)
                }

                """;
            Ran(BuildAndRun(commandChain, fenced, "command-chain-fenced"), 0, ["[a1][b]", "a1!"], "");
        }

        // `with` on a block read from a field of a class instance, while a replaced value gives the field another block: through the
        // instance's path by a method, by the field's name alone in a method (K7), and through the path by a lambda that assigns it
        // (F11); the read takes a count held to the statement's end (K2), so the copy reads the block the field held when the `with`
        // began, and the field keeps the new one (D5)
        Ran(BuildAndRun(WithFieldPath, fenced, "with-field-path-fenced"), 0, ["[7]", "[9]"], "");
        Ran(BuildAndRun(WithFieldName, fenced, "with-field-name-fenced"), 0, ["[7]", "[9]"], "");
        Ran(BuildAndRun(WithFieldLambda, fenced, "with-field-lambda-fenced"), 0, ["[7]", "[9]"], "");
        // N5: a call after `?.` on a field of an instance whose argument sets the field to `null` and makes a string of the same size:
        // the value the call is made on holds a count of its own to the end of the statement (InstanceField, K2), as before a dot
        const string ChainReceiver = """
            class Box(mut string? Name, mut string? Other)

            string Drop(Box b) {
                b.Name = null
                b.Other = "zzzzzzzzzzzzzzzz{3 + 3}"
                return "abcdefghijklmnop"
            }

            Box x = Box("abcdefghijklmnop{1 + 1}", null)
            bool? r = x.Name?.StartsWith(Drop(x))
            print("{r}")
            print("{x.Name == null}")
            """;
        Ran(BuildAndRun(ChainReceiver, fenced, "chain-receiver-fenced"), 0, ["true", "true"], "");
        // issue 630: a `mut` call after `?.` on a path through a nullable variable borrows the field's list for the chain's test of
        // `null` alone and takes the place where the call takes it, after its argument, which gives the field another list and frees
        // the one the test read: the call writes the field's new list, and nothing reads the freed one
        const string ChainPath = """
            class Box {
                pub mut List<int> Items = [1, 2, 3]
            }

            int Swap(Box b) {
                b.Items = [7]
                return 5
            }

            box = Box()
            Box? c = box
            c?.Items.Add(Swap(box))
            print(box.Items)
            """;
        Ran(BuildAndRun(ChainPath, fenced, "chain-path-fenced"), 0, ["[7, 5]"], "");
        // issue 646: two paths of one variable passed as `mut` give the callee two places in the variable's block; the place of the
        // second, taken after the first, copies no block the variable holds alone and copies a shared one once, so the place of the
        // first is in the block the variable holds when the callee writes through it, whether another variable held the block or not;
        // `Pair` is a block because a type derives from it (D7), where a data type with no base and none derived from it is laid out in
        // the variable's own place and no block is copied
        const string MutPath = """
            data Pair(List<int> A, List<int> B)
            data Tagged(int Tag) : Pair

            void Two(mut List<int> a, mut List<int> b) {
                a.Add(5)
                b.Add(6)
            }

            mut p = Pair([1], [2])
            held = p
            Two(mut p.A, mut p.B)
            print(p.A)
            print(p.B)
            print(held.A)
            mut q = Pair([3], [4])
            Two(mut q.A, mut q.B)
            print(q.A)
            print(q.B)
            """;
        Ran(BuildAndRun(MutPath, fenced, "mut-path-fenced"), 0, ["[1, 5]", "[2, 6]", "[1]", "[3, 5]", "[4, 6]"], "");

        // X15: the builder's borrows. `tb.Append(tb.ToString())` and an `Insert` of the text `ToString()` gave read the builder's own
        // bytes while the write copies or grows its block: the text is made and held first, which shares the block, so that the write
        // copies it (M3) and reads the old one, which the text keeps; and a `ToString()` held across an `Append`, a `Remove`, a
        // `Replace` and a `Clear` keeps its text, and `tb.Bytes` held across a `Remove` its bytes, each write copying the shared block
        // first, or letting go of it, on a block with no room and on one with room; and `tb.Append(tb)` and `tb.Insert(1, tb)`, whose
        // text shares the block as `ToString()` does (the owner, 2026-12-13, issue 766, comment 7671177573, TB2, "The text it holds")
        const string BuilderBorrows = """
            mut tb = TextBuilder()
            tb.Append("ab")
            tb.Append(tb.ToString())
            print(tb.ToString())
            tb.Insert(1, tb.ToString())
            print(tb.ToString())
            s = tb.ToString()
            tb.Append("!")
            tb.Remove(0, 1)
            print(s)
            t = tb.ToString()
            tb.Replace("a", "xyz")
            print(t)
            u = tb.ToString()
            tb.Clear()
            tb.Append('c')
            print(u)
            print(tb.ToString())
            tb.Append("de")
            v = tb.ToString()
            bytes = tb.Bytes
            tb.Remove(0, 1)
            print(v)
            print(bytes.Count)
            print(tb.ToString())
            mut room = TextBuilder(64)
            room.Append("hä")
            room.Insert(0, room.ToString(1, 2))
            held = room.ToString()
            room.Append(held)
            room.Remove(0, 2)
            print(held)
            print(room.ToString())
            copy = room
            room.Append(1234567)
            print(copy.ToString())
            print(room.Bytes.Count)
            room.Append(room)
            room.Insert(1, room)
            print(room.Bytes.Count)
            print(room.ToString(0, 4))
            """;
        Ran(BuildAndRun(BuilderBorrows, fenced, "builder-borrows-fenced"), 0, ["abab", "aababbab", "aababbab", "ababbab!", "xyzbxyzbbxyzb!", "c", "cde", "3", "de", "ähä", "häähä", "häähä", "15", "60", "hhä"], "");

        // X15: the members of issue 39, comment 7674963409, on a block other values hold. A text held across `Append(value, repeatCount)`,
        // an `Insert(index, value, count)` of the builder's own text, a `Replace` with a start and a count, a set `Capacity` and an
        // `EnsureCapacity` that grows keeps its text, each write copying the shared block first or letting go of it (M3); a `Capacity`
        // of 0 lets go of a block a copy holds; the separator of `AppendJoin` the builder's own text; and `TextBuilder(value)` holds the
        // block of a string made while the program runs, or a new one for a literal, which the builder's write copies
        const string BuilderMembers = """
            mut tb = TextBuilder("ab")
            s = tb.ToString()
            tb.Append('-', 3)
            print(s)
            print(tb)
            t = tb.ToString()
            tb.Insert(1, tb.ToString(), 2)
            print(t)
            print(tb)
            u = tb.ToString()
            tb.Replace("-", "+", 0, tb.Bytes.Count)
            print(u)
            print(tb)
            v = tb.ToString()
            tb.Capacity = 64
            print(v)
            print(tb.Capacity)
            w = tb.ToString()
            print(tb.EnsureCapacity(128))
            tb.Append('!')
            print(w)
            x = tb.ToString()
            tb.Capacity = tb.Bytes.Count
            print(x)
            print(tb)
            mut empty = TextBuilder(8)
            kept = empty
            empty.Capacity = 0
            print(kept.Capacity)
            mut joined = TextBuilder("<")
            joined.AppendJoin(joined.ToString(), [1, 2])
            print(joined)
            literal = TextBuilder("lit")
            mut more = literal
            more.Append('!')
            print(literal)
            print(more)
            made = "{s}c"
            mut owned = TextBuilder(made)
            owned.Append('?')
            print(made)
            print(owned)
            """;
        Ran(BuildAndRun(BuilderMembers, fenced, "builder-members-fenced"), 0,
            ["ab", "ab---", "ab---", "aab---ab---b---", "aab---ab---b---", "aab+++ab+++b+++", "aab+++ab+++b+++", "64", "128", "aab+++ab+++b+++",
                "aab+++ab+++b+++!", "aab+++ab+++b+++!", "8", "<1<2", "lit", "lit!", "abc", "abc?"], "");

        // X16: an append in place writes only a block the variable alone holds. A second variable, a field, an item, a map's key, a
        // lambda's capture, `s.Bytes`, a string `string.FromUtf8` made of those bytes, the string a builder's `ToString()` gave and a
        // literal each keep their text, the append making a block of its own; a growth at every append and a holder taken at every tenth;
        // `s = "{s}{s}"` and a part that reads the variable in a call, which read the bytes a growth would free; a `mut` parameter; a field,
        // as built; and a field passed as `mut` in its method, whose place a call in a part after the first assigns through the instance,
        // so that the block the first part read is no longer the parameter's while another variable holds it alone, and the field's own
        // block goes while that variable is read again; and a message's argument, which the actor reads after the sender appended to
        // the string it sent, in the room of the block, and before the sender's call that waits on the same actor
        const string Appends = """
            class Box(string Text)

            class Doc(mut string Text) {
                pub string Reset() {
                    Text = "new"
                    return "?"
                }

                pub void Run() {
                    Grow(mut Text, this)
                }
            }

            void Exclaim(mut string text) {
                text = "{text}!"
            }

            void Grow(mut string text, Doc d) {
                text = "{text}{d.Reset()}"
            }

            string Echo(string text) => text

            actor Shelf {
                pub void Keep(string text) {
                    print("got {text}")
                }

                pub int Done() => 1
            }

            mut s = "ab"
            s = "{s}c"
            kept = s
            s = "{s}d"
            print(kept)
            box = Box(s)
            items = [s]
            doc = Doc(s)
            s = "{s}e"
            print(box.Text)
            print(items[0])
            print(doc.Text)
            mut keys = Map<string, int>()
            keys[s] = 1
            s = "{s}f"
            print(keys)
            f = () => s
            s = "{s}g"
            print(f())
            bytes = s.Bytes
            s = "{s}h"
            print(bytes.Count)
            match string.FromUtf8(bytes) {
                string t => {
                    mut shared = t
                    shared = "{shared}i"
                    print(shared)
                }
                InvalidUtf8 e => print(e.At)
            }
            print(bytes.Count)
            mut tb = TextBuilder()
            tb.Append("tb")
            mut made = tb.ToString()
            made = "{made}1"
            tb.Append("2")
            print(made)
            print(tb.ToString())
            mut lit = "x"
            lit = "{lit}y"
            print("x")
            print(lit)
            mut grown = ""
            mut held = ""
            for i in 0..<100 {
                grown = "{grown}{i}"
                if i % 10 == 0 {
                    held = grown
                }
            }
            print(held)
            print(grown.Bytes.Count)
            mut twice = "ab"
            twice = "{twice}c"
            for i in 0..<6 {
                twice = "{twice}{twice}"
            }
            print(twice.Bytes.Count)
            twice = "{twice}{Echo(twice)}"
            print(twice.Bytes.Count)
            Exclaim(mut s)
            print(s)
            doc.Text = "{doc.Text}?"
            print(doc.Text)
            print(box.Text)
            mut mine = "o"
            mine = "{mine}l"
            mine = "{mine}d"
            other = Doc(mine)
            other.Run()
            print(other.Text)
            print(mine)
            other.Text = "x"
            print(mine)
            shelf = spawn Shelf()
            mut sent = "ab"
            sent = "{sent}c"
            sent = "{sent}d"
            send shelf.Keep(sent)
            sent = "{sent}e"
            print(shelf.Done())
            print(sent)
            """;
        Ran(BuildAndRun(Appends, fenced, "string-append-fenced"), 0, ["abc", "abcd", "abcd", "abcd", "[abcde: 1]", "abcdef", "7", "abcdefgi", "7", "tb1", "tb2", "x", "xy", string.Concat(Enumerable.Range(0, 91)), "190", "192", "384", "abcdefgh!", "abcd?", "abcd", "old?", "old", "old", "got abcd", "1", "abcde"], "");

        // the positive control: a write into a freed block under the same allocator ends the process, and so does one into a freed
        // block of more than 262144 bytes, which the thread keeps outside the fence
        const string start = "pub void Start(int count, byte* values) {\n    sys.Start(count, values)\n";
        const string write = "    byte* p = Allocate(16)\n    raw {\n        std.Free(p, 16)\n        p[0] = 1\n    }\n";
        Crashed(BuildAndRun("print(1)\n", Edited([.. Fence, ("runtime/common/runtime.kz", start, start + write)]), "list-fence-control"));
        const string large = "    byte* p = Allocate(300000)\n    raw {\n        std.Free(p, 300000)\n        p[0] = 1\n    }\n";
        Crashed(BuildAndRun("print(1)\n", Edited([.. Fence, ("runtime/common/runtime.kz", start, start + large)]), "list-fence-control-large"));

        // and a write one byte past a block's end, of a block within a page, of one over many pages and of one whose pages fill 65536
        // bytes, for which the fence on Windows reserves a page more, ends the process; a `Free`
        // given 8 bytes more or 8 bytes less than the block was allocated with writes its line and ends the process as such a write
        // does, as does the `Free` of a block `Reallocate` grew in place given the size before, and `Reallocate` given another size
        // than the block's, whose `Free` of it holds it; and a write past a block that `Reallocate` gave as a new one, a block that
        // starts at its page among them
        CheckedRuntime Starting(string code) => Edited([.. Fence, ("runtime/common/runtime.kz", start, start + "    raw {\n" + code + "    }\n")]);
        const string allocated = "        byte* p = Allocate(16)\n";
        const string larger = "        byte* p = Allocate(300000)\n";
        const string inPlace = "        byte* p = std.Reallocate(Allocate(20), 20, 24)\n";
        Crashed(BuildAndRun("print(1)\n", Starting(allocated + "        p[16] = 1\n"), "list-fence-past-end"));
        Crashed(BuildAndRun("print(1)\n", Starting(larger + "        p[300000] = 1\n"), "list-fence-past-end-large"));
        Crashed(BuildAndRun("print(1)\n", Starting("        byte* p = Allocate(65520)\n        p[65520] = 1\n"), "list-fence-past-end-whole"));
        Crashed(BuildAndRun("print(1)\n", Starting("        byte* p = std.Reallocate(Allocate(16), 16, 300000)\n        p[300000] = 1\n"), "list-fence-past-end-moved"));
        Crashed(BuildAndRun("print(1)\n", Starting("        byte* p = std.Reallocate(Allocate(4080), 4080, 300000)\n        p[300000] = 1\n"), "list-fence-past-end-grown"));
        FreedWithAnotherSize(BuildAndRun("print(1)\n", Starting(allocated + "        std.Free(p, 24)\n"), "list-fence-free-more"));
        FreedWithAnotherSize(BuildAndRun("print(1)\n", Starting(allocated + "        std.Free(p, 8)\n"), "list-fence-free-less"));
        FreedWithAnotherSize(BuildAndRun("print(1)\n", Starting(inPlace + "        std.Free(p, 20)\n"), "list-fence-free-before-growth"));
        FreedWithAnotherSize(BuildAndRun("print(1)\n", Starting(allocated + "        std.Reallocate(p, 8, 300000)\n"), "list-fence-reallocate-less"));
        // the positive control: the last byte of each block written, each freed with its own size, a block grown in place freed with
        // the grown size, and a block grown into a new one freed with its size, runs
        Ran(BuildAndRun("print(1)\n", Starting(
            "        byte* a = Allocate(16)\n        a[15] = 1\n        std.Free(a, 16)\n" +
            "        byte* b = Allocate(300000)\n        b[299999] = 1\n        std.Free(b, 300000)\n" +
            "        byte* e = Allocate(65520)\n        e[65519] = 1\n        std.Free(e, 65520)\n" +
            "        byte* c = std.Reallocate(Allocate(20), 20, 24)\n        c[23] = 1\n        std.Free(c, 24)\n" +
            "        byte* d = std.Reallocate(Allocate(16), 16, 300000)\n        d[299999] = 1\n        std.Free(d, 300000)\n"), "list-fence-within"), 0, ["1"], "");
    }

    /// <summary>The run ended as the fenced allocator's `Free` ends it for a size other than the block's: its line, then the system's signal, before the program printed.</summary>
    private static void FreedWithAnotherSize((int Code, IReadOnlyList<string> Output, string Error) run)
    {
        Assert.True(run.Code is not 0 and not 1, $"exit {run.Code}");
        Assert.Empty(run.Output);
        Assert.Equal(FreeSizeLine, run.Error);
    }

    [Fact]
    public void The_fenced_allocator_checks_clean_for_every_target()
    {
        foreach (var target in new[] { Target.Linux, Target.Windows })
        {
            Assert.NotEmpty(EditedFor(target, FenceOf(target)).Std.Statements);
        }
    }

    [Fact]
    public void What_no_value_holds_is_freed_and_given_out_again()
    {
        Ran(BuildAndRun(Rounds, Budget(), "list-rounds"), 0, ["3000", "12003000"], "");
        Ran(BuildAndRun(StringRounds, Budget(), "string-rounds"), 0, ["3000", "9219000"], "");
        Ran(BuildAndRun(MapRounds, Budget(), "map-rounds"), 0, ["3000", "42000"], "");
        Ran(BuildAndRun(ClassRounds, Budget(), "class-rounds"), 0, ["3000", "600000"], "");
        Ran(BuildAndRun(InheritanceRounds, Budget(), "inheritance-rounds"), 0, ["3000", "600000"], "");
        Ran(BuildAndRun(DataRounds, Budget(), "data-rounds"), 0, ["3000", "327000"], "");
        Ran(BuildAndRun(HeldInstanceRounds, Budget(), "held-instance-rounds"), 0, ["3000", "600000"], "");
        Assert.Contains("n = n + (at.Seen?.Xs.Count ?? 0)", WeakHeldRounds, StringComparison.Ordinal); // the variant reads through the weak field
        Ran(BuildAndRun(WeakHeldRounds, Budget(), "weak-held-rounds"), 0, ["3000", "600000"], "");
        Ran(BuildAndRun(BlockCopyRounds, Budget(), "block-copy-rounds"), 0, ["3000", "18033000"], "");
        Ran(BuildAndRun(FunctionFieldRounds, Budget(), "function-field-rounds"), 0, ["3000", "3000000"], "");
        Ran(BuildAndRun(InterfaceRounds, Budget(), "interface-rounds"), 0, ["3000", "600000"], "");

        // the positive control: the same lists, all of them held, outgrow the same memory
        const string held = "mut all = List<List<int>>()\nmut round = 0\nwhile round < 3000 {\n    round = round + 1\n    mut xs = List<int>()\n    mut i = 0\n    while i < 1000 {\n        xs.Add(i)\n        i = i + 1\n    }\n    all.Add(xs)\n}\nprint(all.Count)\n";
        var run = BuildAndRun(held, Budget(), "list-rounds-held");
        Assert.Equal(1, run.Code);
        Assert.StartsWith("error: allocation-failed (", run.Error, StringComparison.Ordinal);

        // and five of the rounds' strings of 1024 bytes held each round, a block of 1040 bytes in the size class of 2048: 30 megabytes
        const string strings = "string Make(int n) {\n    mut s = \"x\"\n    mut i = 0\n    while i < n {\n        s = \"{s}{s}\"\n        i = i + 1\n    }\n    return s\n}\n\nmut all = List<string>()\nmut round = 0\nwhile round < 3000 {\n    round = round + 1\n    all.Add(Make(10))\n    all.Add(Make(10))\n    all.Add(Make(10))\n    all.Add(Make(10))\n    all.Add(Make(10))\n}\nprint(all.Count)\n";
        var kept = BuildAndRun(strings, Budget(), "string-rounds-held");
        Assert.Equal(1, kept.Code);
        Assert.StartsWith("error: allocation-failed (", kept.Error, StringComparison.Ordinal);

        // and a map of 1000 entries held each round, a block of 34864 bytes, 2048 slots, in the size class of 65536: 196 megabytes
        const string maps = "Map<int, int> Make(int n) {\n    mut m = Map<int, int>()\n    for i in 0..<n {\n        m[i] = i\n    }\n    return m\n}\n\nmut all = List<Map<int, int>>()\nmut round = 0\nwhile round < 3000 {\n    round = round + 1\n    all.Add(Make(1000))\n}\nprint(all.Count)\n";
        var full = BuildAndRun(maps, Budget(), "map-rounds-held");
        Assert.Equal(1, full.Code);
        Assert.StartsWith("error: allocation-failed (", full.Error, StringComparison.Ordinal);

        // and the rounds' boxes, each with a chain of 1000 links, all held: about 100 megabytes
        var boxes = BuildAndRun(ClassRounds.Replace("    a = Make(100)\n", "    a = Make(100)\n    all.Add(Make(1000))\n", StringComparison.Ordinal).Replace("mut round = 0\n", "mut all = List<Box>()\nmut round = 0\n", StringComparison.Ordinal).Replace("print(round)", "print(all.Count)", StringComparison.Ordinal), Budget(), "class-rounds-held");
        Assert.Equal(1, boxes.Code);
        Assert.StartsWith("error: allocation-failed (", boxes.Error, StringComparison.Ordinal);

        // and the derived instances, each with a chain of 1000 links, all held as the base type
        var shapes = BuildAndRun(InheritanceRounds.Replace("    a = Make(100)\n", "    a = Make(100)\n    held.Add(Make(1000))\n", StringComparison.Ordinal).Replace("mut round = 0\n", "mut held = List<Shape>()\nmut round = 0\n", StringComparison.Ordinal).Replace("print(round)", "print(held.Count)", StringComparison.Ordinal), Budget(), "inheritance-rounds-held");
        Assert.Equal(1, shapes.Code);
        Assert.StartsWith("error: allocation-failed (", shapes.Error, StringComparison.Ordinal);

        // and the rounds' trees, each with a tree of 1023 nodes of 32 bytes, all held: about 100 megabytes
        var trees = BuildAndRun(DataRounds.Replace("    a = Make(5)\n", "    a = Make(5)\n    all.Add(Make(9))\n", StringComparison.Ordinal).Replace("mut round = 0\n", "mut all = List<Tree>()\nmut round = 0\n", StringComparison.Ordinal).Replace("print(round)", "print(all.Count)", StringComparison.Ordinal), Budget(), "data-rounds-held");
        Assert.Equal(1, trees.Code);
        Assert.StartsWith("error: allocation-failed (", trees.Error, StringComparison.Ordinal);

        // and the instances the trees hold, kept by a list of their boxes while each tree is dropped: about 40 megabytes
        var instances = BuildAndRun(HeldInstanceRounds.Replace("        b.Xs.Add(i)\n", "        b.Xs.Add(i)\n        boxes.Add(b)\n", StringComparison.Ordinal).Replace("Tree? Chain(int n) {", "Tree? Chain(mut List<Box> boxes, int n) {", StringComparison.Ordinal).Replace("Count(Chain(200))", "Count(Chain(mut all, 200))", StringComparison.Ordinal).Replace("mut round = 0\n", "mut all = List<Box>()\nmut round = 0\n", StringComparison.Ordinal), Budget(), "held-instance-rounds-held");
        Assert.Equal(1, instances.Code);
        Assert.StartsWith("error: allocation-failed (", instances.Error, StringComparison.Ordinal);

        // and the rounds' buttons, all held, each with the list of 1000 items its field's environment holds: about 25 megabytes
        var buttons = BuildAndRun(FunctionFieldRounds.Replace("mut round = 0\n", "mut all = List<Button>()\nmut round = 0\n", StringComparison.Ordinal).Replace("    total = total + b.OnClick()\n", "    total = total + b.OnClick()\n    all.Add(b)\n", StringComparison.Ordinal), Budget(), "function-field-rounds-held");
        Assert.Equal(1, buttons.Code);
        Assert.StartsWith("error: allocation-failed (", buttons.Error, StringComparison.Ordinal);

        // and the instances, each with a chain of 1000 links, all held as the interface
        var sized = BuildAndRun(InterfaceRounds.Replace("    a = Make(100)\n", "    a = Make(100)\n    held.Add(Make(1000))\n", StringComparison.Ordinal).Replace("mut round = 0\n", "mut held = List<Sized>()\nmut round = 0\n", StringComparison.Ordinal).Replace("print(round)", "print(held.Count)", StringComparison.Ordinal), Budget(), "interface-rounds-held");
        Assert.Equal(1, sized.Code);
        Assert.StartsWith("error: allocation-failed (", sized.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void The_case_an_arm_of_a_postfix_else_takes_is_let_go_of_once_at_the_arm_s_end_and_not_where_a_move_emptied_its_place()
    {
        // O5, C4: each row of `ArmCases` takes the case of its call in an arm, which holds it as a variable of its block and lets go of
        // it at its end, as a `match` arm's name lets go of its count (`HeldByArm`), where a `move` that emptied the name's place leaves
        // nothing to let go of; the blocks live across a second call of each row, after one that warmed it up, and the sum of every
        // row's value twice
        const string main = """
            names = ["Read", "Returned", "Ignored", "Faced", "Based", "Method", "Valued", "Moved", "MovedThin", "Rest", "Effect", "PlainCase", "NestedCase", "Matched", "MatchValue"]
            held = Shelf(4)
            mut sum = 0
            for row in 0..<15 {
                sum = sum + Run(row, held)
                before = HttpServer.Live()
                sum = sum + Run(row, held)
                n = HttpServer.Live() - before
                print("{names[row]} {n}")
            }

            print(sum)

            """;
        Ran(
            BuildAndRun(ArmCases + main, ActorTests.Blocks.Value, "arm-cases-freed"),
            0,
            ["Read 0", "Returned 0", "Ignored 0", "Faced 0", "Based 0", "Method 0", "Valued 0", "Moved 0", "MovedThin 0", "Rest 0", "Effect 0", "PlainCase 0", "NestedCase 0", "Matched 0", "MatchValue 0", "214"],
            "");
    }

    [Fact]
    public void A_data_value_lets_go_of_the_case_its_union_field_holds_once_wherever_it_is_let_go_of()
    {
        // D9, section 3: each row of `UnionFields` lets go of a `data` value whose union field holds a plain data case with a list and a
        // string, an instance or a list, which its release lets go of by the case it holds (`EachHeld`); the blocks live across a second
        // call of each row and case, after one that warmed it up, and the sum of every value twice
        const string main = """
            names = ["Scope", "Reassigned", "Item", "Copied", "Classed"]
            kinds = ["Inner", "Pen", "List"]
            mut sum = 0
            for row in 0..<5 {
                for kind in 0..<3 {
                    sum = sum + Run(row, kind)
                    before = HttpServer.Live()
                    sum = sum + Run(row, kind)
                    n = HttpServer.Live() - before
                    print("{names[row]} {kinds[kind]} {n}")
                }
            }

            print(sum)

            """;
        Ran(
            BuildAndRun(UnionFields + main, ActorTests.Blocks.Value, "union-fields-freed"),
            0,
            [
                "Scope Inner 0", "Scope Pen 0", "Scope List 0", "Reassigned Inner 0", "Reassigned Pen 0", "Reassigned List 0",
                "Item Inner 0", "Item Pen 0", "Item List 0", "Copied Inner 0", "Copied Pen 0", "Copied List 0",
                "Classed Inner 0", "Classed Pen 0", "Classed List 0", "224",
            ],
            "");
    }

    [Fact]
    public void A_chain_of_a_million_instances_is_freed_off_the_work_list_where_a_recursive_walk_of_it_overflows_the_stack()
    {
        // section 3 with the owner's answer of 2026-11-01, "Iterative, never crashes": the last count of a link that a release lets go
        // of waits on its class's work list, so no release calls itself once for each link
        const string chain = "class Link(int V, Link? Next)\n\nLink? Build(int n) {\n    mut Link? head = null\n    for i in 0..<n {\n        head = Link(i, head)\n    }\n\n    return head\n}\n\nmut Link? all = Build(1000000)\nprint(all?.V ?? -1)\nall = null\nprint(\"freed\")\n";
        Ran(BuildAndRun(chain, toolchain.Runtime, "class-chain-freed"), 0, ["999999", "freed"], "");

        // the positive control: a function that walks the same chain by calling itself for each link ends with `stack-overflow`
        var walked = BuildAndRun(chain.Replace("print(\"freed\")", "print(Depth(Build(1000000)))", StringComparison.Ordinal) + "\nint Depth(Link? l) {\n    if l == null {\n        return 0\n    }\n\n    return 1 + Depth(l.Next)\n}\n", toolchain.Runtime, "class-chain-walked");
        Assert.NotEqual(0, walked.Code);
        if (OperatingSystem.IsLinux())
        {
            Assert.StartsWith("error: stack-overflow", walked.Error, StringComparison.Ordinal); // on Windows the system ends it (section 6)
        }
    }

    [Fact]
    public void A_chain_of_a_million_data_values_is_freed_off_the_work_list_where_a_recursive_walk_of_it_overflows_the_stack()
    {
        // section 4, a reading of the owner's answer on classes of 2026-11-01, "Iterative, never crashes": the last count of a link's
        // block that a release lets go of waits on its family's work list, as an instance's does, so no release calls itself once for
        // each link
        const string chain = "data Link(int V, Link? Next)\n\nLink? Build(int n) {\n    mut Link? head = null\n    for i in 0..<n {\n        head = Link(i, head)\n    }\n\n    return head\n}\n\nmut Link? all = Build(1000000)\nprint(all?.V ?? -1)\nall = null\nprint(\"freed\")\n";
        Ran(BuildAndRun(chain, toolchain.Runtime, "data-chain-freed"), 0, ["999999", "freed"], "");

        // the positive control: a function that walks the same chain by calling itself for each link ends with `stack-overflow`
        var walked = BuildAndRun(chain.Replace("print(\"freed\")", "print(Depth(Build(1000000)))", StringComparison.Ordinal) + "\nint Depth(Link? l) {\n    if l == null {\n        return 0\n    }\n\n    return 1 + Depth(l.Next)\n}\n", toolchain.Runtime, "data-chain-walked");
        Assert.NotEqual(0, walked.Code);
        if (OperatingSystem.IsLinux())
        {
            Assert.StartsWith("error: stack-overflow", walked.Error, StringComparison.Ordinal); // on Windows the system ends it (section 6)
        }
    }

    [Fact]
    public void The_first_block_a_program_releases_may_hold_a_block_of_another_family()
    {
        // the release of `Outer`'s family, the first one built, builds `Inner`'s for its field before `Outer`'s work list is in the
        // emitter's list of released families: the flag of a release under way is declared once all the same, as for a class
        // (The_first_class_a_program_releases_may_hold_a_field_of_another_class)
        Ran(BuildAndRun("data Inner(int V, Inner? Next)\ndata Outer(Inner I, Outer? Next)\n\nprint(Outer(Inner(1, null), null).I.V)\n", toolchain.Runtime, "release-nested-blocks"), 0, ["1"], "");
    }

    [Fact]
    public void A_mut_field_of_the_instance_passed_as_mut_is_written_in_its_place()
    {
        // M7 with K7: a `mut` field named alone in a method and passed as `mut` is the field's own place, so the callee's write is the
        // field's, and the block the list field held before is let go of once, which the fence holds; a lambda that passes the field
        // writes it through the reference to the instance it holds, inside the method and after it returned (F11 with K2)
        const string box = "class Box(mut int N, mut List<int> Items) {\n    pub void Fill() {\n        Bump(mut N)\n        Grow(mut Items, N)\n        Grow(mut Items, N)\n    }\n\n    pub void Later() {\n        f = () => Bump(mut N)\n        g = () => Grow(mut Items, N)\n        f()\n        g()\n    }\n\n    pub () => void Bumper() => () => Bump(mut N)\n\n    pub string Text() => \"{N} {Items}\"\n}\n\nvoid Bump(mut int n) {\n    n = n + 1\n}\n\nvoid Grow(mut List<int> xs, int n) {\n    xs = [n]\n    for i in 0..<n {\n        xs.Add(i)\n    }\n}\n\nb = Box(1, [7])\nb.Fill()\nprint(b)\nb.Later()\nprint(b)\nk = b.Bumper()\nk()\nk()\nprint(b)\n";
        Ran(BuildAndRun(box, Fenced, "class-mut-field-argument-fenced"), 0, ["2 [2, 0, 1]", "3 [3, 0, 1, 2]", "5 [3, 0, 1, 2]"], "");
    }

    [Fact]
    public void The_first_class_a_program_releases_may_hold_a_field_of_another_class()
    {
        // the release of `Outer`, the first one built, builds `Inner`'s for its field before `Outer` is in the emitter's list of
        // released classes: the flag of a release at work is declared once all the same, with the function that works the lists off
        const string outer = "class Inner(int N)\n\nclass Outer(Inner? I, int N)\n\nvoid Show() {\n    o = Outer(null, 1)\n    print(o.N)\n}\n\nShow()\n";
        Ran(BuildAndRun(outer, toolchain.Runtime, "class-first-released-holds-a-class"), 0, ["1"], "");
    }

    [Fact]
    public void A_constructor_of_a_class_body_fills_its_instance_after_the_base_and_before_its_body()
    {
        // K14 with C#'s constructors: the base's constructor runs before the body, the one that takes no arguments for a class without a
        // primary constructor and the one the explicit form picks; `: this(...)` runs what it calls first, the primary constructor
        // or another of the body; a field's first assignment stores into a field that holds nothing, and a later one lets go of the
        // list or the string it held, after it read the string, which the fence holds; the defaults of the body run before the body, a
        // lambda of the body reads a field once every field is assigned, a `return` leaves the body, and a private constructor is
        // called from a `static` method of its class; `: base(...)` passes the base a string it builds, one its `: this(...)` builds
        // and a parameter it borrows, and C#'s implied `base()` gives the base the default of its parameter
        const string constructors = "class A {\n    pub A() {\n        print(\"A body\")\n    }\n}\n\nclass B : A {\n    pub B() {\n        print(\"B body\")\n    }\n}\n\nclass C : A\n\nclass D(int N) : A() {\n    pub D() : this(7) {\n        print(\"D further {N}\")\n    }\n}\n\nclass Animal(string Name) {\n    pub Animal(int legs) : this(\"legs {legs}\") {\n        print(\"Animal {legs}\")\n    }\n}\n\nclass Dog : Animal {\n    pub Dog(int legs) : base(legs) {\n        print(\"Dog {Name}\")\n    }\n\n    pub Dog(string name) : base(name) { }\n\n    pub Dog(string name, int n) : base(\"{name}{n}\") { }\n}\n\nclass Pet(string Name = \"pet\")\n\nclass Cat : Pet\n\nclass Named {\n    string name\n    mut string tag\n    mut List<int> items\n    int count = 3\n\n    pub Named(string n) {\n        name = \"{n}!\"\n        tag = \"t{n}\"\n        tag = \"{tag}+\"\n        items = [1, 2]\n        items = [count]\n        items.Add(4)\n        show = () => \"{name}?\"\n        print(show())\n    }\n\n    pub Named() : this(\"anon\") {\n        items.Add(5)\n        tag = \"{tag}-\"\n    }\n\n    pub string Text() => \"{name} {items} {tag}\"\n}\n\nclass Counter(int Start) {\n    pub Counter() : this(0) { }\n\n    Counter(string s) : this(9) {\n        if s == \"\" {\n            return\n        }\n\n        print(s)\n    }\n\n    pub static Counter Of(string s) => Counter(s)\n\n    pub int Value() => Start\n}\n\nB()\nC()\nd = D()\nprint(d.N)\nprint(D(2).N)\nprint(Named(\"x\"))\nprint(Named())\nprint(Counter().Value())\nprint(Counter(5).Value())\nprint(Counter.Of(\"abc\").Value())\nprint(Counter.Of(\"\").Value())\nbase = Dog(4)\nprint(base.Name)\nwho = \"rex\"\nprint(Dog(who).Name)\nprint(who)\nprint(Dog(\"kim\", 2).Name)\nprint(Cat().Name)\n";
        Ran(BuildAndRun(constructors, Fenced, "class-constructors-fenced"), 0, ["A body", "B body", "A body", "A body", "D further 7", "7", "A body", "2", "x!?", "x! [3, 4] tx+", "anon!?", "anon! [3, 4, 5] tanon+-", "0", "5", "abc", "9", "9", "Animal 4", "Dog legs 4", "legs 4", "rex", "rex", "kim2", "pet"], "");
    }

    /// <summary>
    /// std/ whose <c>HttpServer</c> holds a probe, true where it holds, of each place that sets the heap the allocation entry serves and
    /// that heap's table of size classes (<c>serving</c>, <c>servingHeads</c>): the entry serves the heap <c>HeapUse</c> names, the thread's
    /// own after null and from its first use on, and gives the free block of a class the table of that heap holds, the table a heap
    /// makes, resets or is made without where it serves and no other. A heap freed or reset gives its pages to the thread's pools, where
    /// the fence does not see a read of them (knowledge/a-freed-heap-page-stays-readable-under-the-fence.md), so each probe that frees or
    /// resets the heap that served writes the address 16 into the words of its record and its table the entry would read, before it
    /// allocates again: a read of them ends the run with the system's signal.
    /// </summary>
    private static readonly Lazy<CheckedRuntime> Serving = new(() => Edited(("std/std.kz", "pub class HttpServer {\n", """
        pub class HttpServer {
            pub static bool UsedHeap() {
                mut bool served = false
                raw {
                    byte* mine = Allocate(16)
                    Free(mine, 16)
                    byte* heap = HeapNew(0)
                    byte* before = HeapUse(heap)
                    served = Owner(Allocate(16), 16) == heap
                    HeapUse(before)
                    HeapFree(heap)
                }

                return served
            }

            pub static bool UsedHeapsTable() {
                mut bool taken = false
                raw {
                    byte* heap = HeapNew(0)
                    byte* before = HeapUse(heap)
                    byte* p = Allocate(16)
                    Free(p, 16)
                    HeapUse(before)
                    HeapUse(heap)
                    taken = Allocate(16) == p
                    HeapUse(before)
                    HeapFree(heap)
                }

                return taken
            }

            pub static bool FreedWhileAnotherServes() {
                mut bool held = false
                raw {
                    byte* mine = Allocate(16)
                    Free(mine, 16)
                    byte* heap = HeapNew(0)
                    byte* before = HeapUse(heap)
                    byte* p = Allocate(16)
                    Free(p, 16)
                    byte* q = Allocate(16)
                    HeapUse(before)
                    Free(q, 16)
                    held = Allocate(16) == mine
                    HeapUse(heap)
                    held = held && Allocate(16) == q
                    HeapUse(before)
                    HeapFree(heap)
                }

                return held
            }

            pub static bool UsedNull() {
                mut bool served = false
                raw {
                    byte* mine = HeapCurrent()
                    byte* heap = HeapNew(0)
                    byte* before = HeapUse(heap)
                    byte* p = Allocate(16)
                    Free(p, 16)
                    long* table = *Ptr<long*>(heap + 32)
                    HeapUse(null)
                    HeapFree(heap)
                    mut long i = 0
                    while i < 16 {
                        table[i] = 16
                        i = i + 1
                    }

                    *Ptr<long>(heap) = 16
                    *Ptr<long>(heap + 8) = 16
                    *Ptr<long>(heap + 16) = 16
                    *Ptr<long>(heap + 32) = 16
                    served = Owner(Allocate(16), 16) == mine
                    HeapUse(before)
                }

                return served
            }

            pub static bool FirstOwn() {
                mut bool served = false
                raw {
                    byte* ownBefore = own
                    byte* currentBefore = current
                    byte* servingBefore = serving
                    long* headsBefore = servingHeads
                    own = null
                    current = null
                    serving = null
                    servingHeads = null
                    byte* p = Allocate(16)
                    byte* q = Allocate(16)
                    byte* made = own
                    served = made != null && Owner(p, 16) == made && Owner(q, 16) == made
                    own = ownBefore
                    current = currentBefore
                    serving = servingBefore
                    servingHeads = headsBefore
                    HeapFree(made)
                }

                return served
            }

            pub static bool MadeTable() {
                mut bool held = false
                raw {
                    byte* heap = HeapNew(0)
                    byte* before = HeapUse(heap)
                    byte* p = Allocate(16)
                    Free(p, 16)
                    held = Allocate(16) == p
                    byte* other = HeapNew(0)
                    HeapUse(other)
                    byte* q = Allocate(16)
                    HeapUse(before)
                    Free(q, 16)
                    held = held && Owner(Allocate(16), 16) == HeapCurrent()
                    HeapFree(heap)
                    HeapFree(other)
                }

                return held
            }

            pub static bool ResetTable() {
                mut bool held = false
                raw {
                    byte* heap = HeapNew(0)
                    byte* before = HeapUse(heap)
                    byte* p = Allocate(16)
                    Free(p, 16)
                    long* table = *Ptr<long*>(heap + 32)
                    HeapReset(heap)
                    mut long i = 0
                    while i < 16 {
                        table[i] = 16
                        i = i + 1
                    }

                    held = Owner(Allocate(16), 16) == heap
                    HeapUse(before)
                    byte* mine = Allocate(16)
                    Free(mine, 16)
                    HeapReset(heap)
                    held = held && Allocate(16) == mine
                    HeapFree(heap)
                }

                return held
            }

            pub static bool NewTable() {
                mut bool held = false
                raw {
                    byte* heap = HeapNew(0)
                    byte* before = HeapUse(heap)
                    byte* p = Allocate(16)
                    Free(p, 16)
                    long* table = *Ptr<long*>(heap + 32)
                    HeapFree(heap)
                    byte* again = HeapNew(0)
                    mut long i = 0
                    while i < 16 {
                        table[i] = 16
                        i = i + 1
                    }

                    held = again == heap && Owner(Allocate(16), 16) == again
                    HeapUse(before)
                    HeapFree(again)
                    byte* mine = Allocate(16)
                    Free(mine, 16)
                    byte* other = HeapNew(0)
                    held = held && Allocate(16) == mine
                    HeapFree(other)
                }

                return held
            }

        """)));

    [Theory]
    [InlineData("UsedHeap")] // `HeapUse` with a heap: the entry serves it, not the thread's own heap, whose table holds a free block of the class
    [InlineData("UsedHeapsTable")] // `HeapUse` with a heap: the entry gives the block that heap's table holds, read where it comes to serve again
    [InlineData("FreedWhileAnotherServes")] // a block of a heap freed while the thread's own heap serves goes to the table of its heap, not to the one the entry serves
    [InlineData("UsedNull")] // `HeapUse` with null: the entry serves the thread's own heap again and reads nothing of the heap that served, freed
    [InlineData("FirstOwn")] // the thread's own heap made at its first use, as on a thread that never allocated: the entry serves it from then on
    [InlineData("MadeTable")] // the table a heap makes where it serves is the entry's; one made while another serves is not
    [InlineData("ResetTable")] // a heap reset where it serves leaves the entry no table, so nothing it held is given; one reset while another serves leaves that one's
    [InlineData("NewTable")] // a heap made where the heap that served stood, freed while it served, leaves the entry no table; one made while another serves leaves that one's
    public void The_heap_the_allocation_entry_serves_and_its_table_are_set_where_either_changes(string probe)
    {
        // the allocation entry finds the heap that serves and its table by one load of the thread, as mimalloc's `_mi_heap_default`
        // (std/std.kz, `serving`): each probe is true where it is set where the heap that serves or its table changes
        Ran(BuildAndRun($"print(HttpServer.{probe}())\n", Serving.Value, "heap-serving-" + probe), 0, ["true"], "");
    }

    [Fact]
    public void The_allocation_entry_stays_a_call_where_its_size_is_a_constant()
    {
        // `Emitter.OutOfLine` marks `std.Allocate` `noinline`, as Rust's `__rust_alloc` is a call into the global allocator: a program
        // that makes an instance of a class of one size in a loop calls the entry there once its IR is optimised as a release build
        // optimises it, where LLVM put the entry into such a caller without the mark (LLVM writes a name without its quotes where it
        // needs none)
        const string text = """
            class Point(int X, int Y)

            mut total = 0
            for i in 0..<1000 {
                p = Point(i, i + 1)
                total = total + p.X + p.Y
            }

            print(total)

            """;
        var program = Builder.Compile(SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild: false).Program!;
        var main = OptimisedMain(program, "allocate-out-of-line");
        // the instance's 16 bytes, a constant at the call; the slow path of an entry put into its caller would call `HeapCurrent`
        Assert.Contains(main, l => l.Contains(" call ", StringComparison.Ordinal) && l.Contains("std.Allocate.", StringComparison.Ordinal) && l.Contains("(i64 16)", StringComparison.Ordinal));
        Assert.DoesNotContain(main, l => l.Contains("std.HeapCurrent.", StringComparison.Ordinal));
        var define = program.Ir.Split('\n').Single(l => l.StartsWith("define internal ptr @\"std.Allocate.", StringComparison.Ordinal));
        Assert.Contains(") noinline ", define, StringComparison.Ordinal);
    }

    // lists of 70000 items made and dropped for 200 rounds, which grow through blocks of 262160 and 524304 bytes, and the same lists
    // all held
    private const string LargeRounds = "long Fill(int n) {\n    mut xs = List<int>()\n    mut i = 0\n    while i < n {\n        xs.Add(i)\n        i = i + 1\n    }\n    return long(xs.Count)\n}\n\nmut round = 0\nmut long total = 0\nwhile round < 200 {\n    round = round + 1\n    total = total + Fill(70000)\n}\nprint(total)\n";
    private const string LargeHeld = "mut all = List<List<int>>()\nmut round = 0\nwhile round < 200 {\n    round = round + 1\n    mut xs = List<int>()\n    mut i = 0\n    while i < 70000 {\n        xs.Add(i)\n        i = i + 1\n    }\n    all.Add(xs)\n}\nprint(all.Count)\n";

    [Fact]
    public void A_block_of_more_than_262144_bytes_that_the_thread_does_not_keep_goes_back_to_the_system()
    {
        // the target's own `Release`: a write into a block of 33554432 bytes, more than the thread keeps with its header, after its
        // `Free` ends the process with the system's signal
        const string start = "pub void Start(int count, byte* values) {\n    sys.Start(count, values)\n";
        const string write = "    byte* p = Allocate(33554432)\n    raw {\n        p[0] = 1\n        std.Free(p, 33554432)\n        p[0] = 2\n    }\n";
        Crashed(BuildAndRun("print(1)\n", Edited(("runtime/common/runtime.kz", start, start + write)), "list-large-freed"));
        const string notFreed = "    byte* p = Allocate(33554432)\n    raw {\n        p[0] = 1\n        p[0] = 2\n    }\n";
        Ran(BuildAndRun("print(1)\n", Edited(("runtime/common/runtime.kz", start, start + notFreed)), "list-large-not-freed"), 0, ["1"], ""); // the positive control: the block not freed

        // the lists of 70000 items, with the thread keeping no freed block, so that each `Free` of a large block gives it back: 150
        // mebibytes in 200 rounds were none of them given back
        Ran(BuildAndRun(LargeRounds, Bytes(KeptNone), "list-large-rounds"), 0, ["14000000"], "");
        var run = BuildAndRun(LargeHeld, Bytes(KeptNone), "list-large-held"); // the positive control: the same lists, all of them held
        Assert.Equal(1, run.Code);
        Assert.StartsWith("error: allocation-failed (", run.Error, StringComparison.Ordinal);

        // strings of 524288 bytes joined from halves of 262144, blocks of 524304 and 262160 bytes with their counts, with the thread
        // keeping none of them: 150 mebibytes in 200 rounds were none of them given back
        const string fill = "string Fill(int n) {\n    mut s = \"x\"\n    mut i = 0\n    while i < n {\n        s = \"{s}{s}\"\n        i = i + 1\n    }\n    return s\n}\n\n";
        Ran(BuildAndRun(fill + "mut round = 0\nmut long total = 0\nwhile round < 200 {\n    round = round + 1\n    total = total + long(Fill(19).Bytes.Count)\n}\nprint(total)\n", Bytes(KeptNone), "string-large-rounds"), 0, ["104857600"], "");
        var strings = BuildAndRun(fill + "mut all = List<string>()\nmut round = 0\nwhile round < 200 {\n    round = round + 1\n    all.Add(Fill(19))\n}\nprint(all.Count)\n", Bytes(KeptNone), "string-large-held");
        Assert.Equal(1, strings.Code); // the positive control: the same strings, all of them held
        Assert.StartsWith("error: allocation-failed (", strings.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void A_freed_block_of_more_than_262144_bytes_is_given_out_again()
    {
        // the lists of 70000 items within the system's 16 pieces of memory: the first round asks the system for a block of 262208
        // bytes with its header, which grows to 524352, and each round after it takes that block back from the thread; blocks given
        // back at their `Free` would ask the system for one in each of the 200 rounds
        Ran(BuildAndRun(LargeRounds, Budget(), "list-large-reused"), 0, ["14000000"], "");
        var run = BuildAndRun(LargeHeld, Budget(), "list-large-reused-held"); // the positive control: the same lists, all of them held
        Assert.Equal(1, run.Code);
        Assert.StartsWith("error: allocation-failed (", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void A_thread_keeps_the_freed_blocks_of_more_than_262144_bytes_that_fit_within_33554432_bytes()
    {
        // five blocks of 8388544 bytes, 8388592 with their headers, freed in turn: the first four take 33554368 bytes and stay the
        // thread's, so a write into the fourth after its `Free` ends nothing; the fifth would take the kept bytes past 33554432 and goes
        // back to the system, where a write into it ends the process with the system's signal
        const string start = "pub void Start(int count, byte* values) {\n    sys.Start(count, values)\n";
        const string blocks = "    byte* a = Allocate(8388544)\n    byte* b = Allocate(8388544)\n    byte* c = Allocate(8388544)\n    byte* d = Allocate(8388544)\n    byte* e = Allocate(8388544)\n    raw {\n        std.Free(a, 8388544)\n        std.Free(b, 8388544)\n        std.Free(c, 8388544)\n        std.Free(d, 8388544)\n        std.Free(e, 8388544)\n";
        Ran(BuildAndRun("print(1)\n", Edited(("runtime/common/runtime.kz", start, start + blocks + "        d[0] = 1\n    }\n")), "list-kept-within"), 0, ["1"], "");
        Crashed(BuildAndRun("print(1)\n", Edited(("runtime/common/runtime.kz", start, start + blocks + "        e[0] = 1\n    }\n")), "list-kept-past"));
    }

    [Fact]
    public void A_kept_block_is_given_out_only_to_a_request_of_at_least_half_its_bytes()
    {
        // the owner, 2026-10-30, "Only if at least half used": a block of 33554384 bytes, 33554432 with its header, freed and kept,
        // which fills the 33554432 the thread keeps. A request of 16777152 bytes, 16777200 with its header, less than half of the kept
        // block's, takes memory of its own from the system, which its `Free` gives back, as the kept block leaves no room for it, so a
        // write into it after its `Free` ends the process with the system's signal
        const string start = "pub void Start(int count, byte* values) {\n    sys.Start(count, values)\n";
        static string Request(long size) => $"    byte* a = Allocate(33554384)\n    raw {{\n        std.Free(a, 33554384)\n    }}\n    byte* q = Allocate({size})\n    raw {{\n        std.Free(q, {size})\n        q[0] = 1\n    }}\n";
        Crashed(BuildAndRun("print(1)\n", Edited(("runtime/common/runtime.kz", start, start + Request(16777152))), "list-kept-below-half"));
        // the positive control: a request of 16777168 bytes, 16777216 with its header, half of them, takes the kept block, which its
        // `Free` keeps again, so a write into it after its `Free` ends nothing
        Ran(BuildAndRun("print(1)\n", Edited(("runtime/common/runtime.kz", start, start + Request(16777168))), "list-kept-half"), 0, ["1"], "");
    }

    [Fact]
    public void A_block_of_more_than_262144_bytes_grows_by_the_targets_Resize()
    {
        // two lists of `long`s within 64 mebibytes, the first of 2^21 items in a block of 16 mebibytes; the second grows from 16
        // mebibytes to 32. Grown in place, as Linux's `mremap` grows it, the two take 48 mebibytes; copied into a new block, as on
        // Windows, the old and the new block of the second are held together beside the first, 64 mebibytes and 192 bytes with their
        // headers before the pieces the small blocks are carved from and the blocks the thread keeps
        const string fill = "mut a = List<long>()\nfor i in 0..<2097152 {\n    a.Add(long(i))\n}\nmut b = List<long>()\nfor i in 0..<2097153 {\n    b.Add(long(i))\n}\nmut long total = 0\nfor i in 0..<b.Count {\n    total = total + b[i]\n}\nprint(a.Count)\nprint(b.Count)\nprint(total)\n";
        var run = BuildAndRun(fill, Bytes(), "list-grown-in-place");
        if (Builder.HostTarget == Target.Windows)
        {
            Assert.Equal(1, run.Code);
            Assert.StartsWith("error: allocation-failed (", run.Error, StringComparison.Ordinal);
        }
        else
        {
            Ran(run, 0, ["2097152", "2097153", "2199024304128"], "");
        }

        // the positive control: the first list one item longer, in a block of 32 mebibytes, beside the second's 32, outgrows them
        var over = BuildAndRun(fill.Replace("0..<2097152 {", "0..<2097153 {", StringComparison.Ordinal), Bytes(), "list-grown-over");
        Assert.Equal(1, over.Code);
        Assert.StartsWith("error: allocation-failed (", over.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void A_block_of_more_than_262144_bytes_that_outgrows_its_room_takes_a_kept_block_before_the_targets_Resize()
    {
        // the owner, 2026-11-01, "Kept block first": a list of 2^21 `long`s made and dropped for 20 rounds, its block growing from
        // 262208 bytes with its header to 16777280, the bytes the system gives counted with none given back. On Linux the first round
        // takes 20971584 bytes, two mappings of 2 mebibytes whose aligned mebibytes the pages of the small blocks are carved from among
        // them, as the page of 524288 bytes of the list's last small block does not fit beside the smaller pages in one; in the second
        // the block of 8388672 takes the kept one of 16777280, which it uses at least half of, and the growths below it, too small for
        // it, take 4194368 by `Resize`; the third takes 1048640 and the fourth 262208 so, and each round after them none, its growths
        // all served by kept blocks, 26476800 bytes in all. Grown by `Resize` before the kept blocks, each round takes 16777280 bytes
        // again, past the 28 mebibytes in its second, and the first `Memory` of the third is refused. On Windows, whose `Resize` gives
        // none, each growth of the first round takes a block of its own, 37487040 bytes with the two mappings by the sizes above, and
        // each round after it the kept blocks of its sizes, within 40 mebibytes
        const string fill = "long Fill(int n) {\n    mut xs = List<long>()\n    mut i = 0\n    while i < n {\n        xs.Add(long(i))\n        i = i + 1\n    }\n    return long(xs.Count)\n}\n\nmut round = 0\nmut long total = 0\nwhile round < 20 {\n    round = round + 1\n    total = total + Fill(2097152)\n}\nprint(total)\n";
        long limit = Builder.HostTarget == Target.Windows ? 41943040 : 29360128;
        Ran(BuildAndRun(fill, Taking(limit), "list-grown-kept"), 0, ["41943040"], "");

        // the positive control: the same lists, all of them held, take memory of their own in the second round, past the limit, and a
        // `Memory` after it is refused
        var held = BuildAndRun("mut all = List<List<long>>()\nmut round = 0\nwhile round < 20 {\n    round = round + 1\n    mut xs = List<long>()\n    mut i = 0\n    while i < 2097152 {\n        xs.Add(long(i))\n        i = i + 1\n    }\n    all.Add(xs)\n}\nprint(all.Count)\n", Taking(limit), "list-grown-kept-held");
        Assert.Equal(1, held.Code);
        Assert.StartsWith("error: allocation-failed (", held.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("long", "1", 32)]
    [InlineData("byte", "byte(1)", 4)]
    [InlineData("string", "\"a\"", 64)] // its bytes' address and their count
    [InlineData("List<int>", "List<int>()", 32)] // the address of its block
    [InlineData("Padded", "Padded(1, byte(2))", 64)] // 9 bytes of fields, padded to the `long`'s alignment
    [InlineData("Tree", "Tree(1, Leaf)", 32)] // a block: the list holds its address
    public void An_Add_past_the_limit_reports_the_bytes_of_the_items_after_it(string type, string item, int bytes)
    {
        // the owner, 2026-10-24, "Items after the Add": the limit of the largest `int` lowered to 3 in the library's text, so that a
        // fourth `Add` asks for 4 times the bytes one item takes in the list
        var add = $"xs.Add({item})\n";
        var text = $"data Padded(long A, byte B)\ndata Leaf\ndata Tree(int V, Tree | Leaf Next)\n\nmut xs = List<{type}>()\n{add}{add}{add}{add}print(xs.Count)\n";
        var name = new string(type.Where(char.IsLetter).ToArray());
        Ran(BuildAndRun(text, Edited(("std/std.kz", "2147483647", "3")), "list-limit-" + name), 1, [], $"error: allocation-failed ({bytes} bytes)\n");
        Ran(BuildAndRun(text, toolchain.Runtime, "list-below-limit-" + name), 0, ["4"], ""); // the positive control
    }

    [Fact]
    public void A_string_asked_of_more_bytes_than_the_limit_ends_with_the_count_it_asked_for_and_a_refused_one_with_its_block()
    {
        // T15: the limit of the largest `int` lowered to 3 in the runtime's text, so that `string.Allocate(4)` asks past it; the
        // bytes of a refused block are those the allocator was asked for, the 16 of its counts among them, as for a list's growth
        const string text = "raw {\n    p = string.Allocate(3)\n    print(p != null)\n    q = string.Allocate(4)\n    print(q != null)\n}\n";
        Ran(BuildAndRun(text, Edited(("runtime/common/runtime.kz", "    if size > 2147483647 {\n        AllocationFailed(size)", "    if size > 3 {\n        AllocationFailed(size)")), "string-limit", "raw"), 1, ["true"], "error: allocation-failed (4 bytes)\n");
        Ran(BuildAndRun(text, toolchain.Runtime, "string-below-limit", "raw"), 0, ["true", "true"], ""); // the positive control
        Ran(BuildAndRun(text, EmitterTests.RuntimeWithoutMemory(Builder.HostTarget!.Value), "string-refused", "raw"), 1, [], "error: allocation-failed (19 bytes)\n");
    }

    [Fact]
    public void A_string_member_whose_block_the_system_refuses_reports_the_bytes_the_allocator_was_asked_for()
    {
        // M9, X3, X5: a literal's `Split` asks for the block of its list, 16 bytes of counts and two pieces of 16; `Replace` and a
        // change of case ask for the block of their result, 16 bytes of counts and its bytes, the 7 of `STRASSE` for the 7 of `straße`
        var none = EmitterTests.RuntimeWithoutMemory(Builder.HostTarget!.Value);
        Ran(BuildAndRun("print(\"a,b\".Split(\",\"))\n", none, "split-refused"), 1, [], "error: allocation-failed (48 bytes)\n");
        Ran(BuildAndRun("print(\"abc\".Replace(\"b\", \"xy\"))\n", none, "replace-refused"), 1, [], "error: allocation-failed (20 bytes)\n");
        Ran(BuildAndRun("print(\"abc\".ToUpperAscii())\n", none, "upper-refused"), 1, [], "error: allocation-failed (19 bytes)\n");
        Ran(BuildAndRun("print(\"ABC\".ToLowerAscii())\n", none, "lower-refused"), 1, [], "error: allocation-failed (19 bytes)\n");
        Ran(BuildAndRun("print(\"straße\".ToUpper())\n", none, "unicode-upper-refused"), 1, [], "error: allocation-failed (23 bytes)\n");
        const string granted = "print(\"a,b\".Split(\",\"))\nprint(\"abc\".Replace(\"b\", \"xy\"))\nprint(\"abc\".ToUpperAscii())\nprint(\"ABC\".ToLowerAscii())\nprint(\"straße\".ToUpper())\n";
        Ran(BuildAndRun(granted, toolchain.Runtime, "string-members-granted"), 0, ["[a, b]", "axyc", "ABC", "abc", "STRASSE"], ""); // the positive control

        // X6: the list `Join` reads takes a block, so this system gives the pieces small blocks are carved from and refuses a block of
        // its own; a result of 262145 bytes asks for one, 16 bytes of counts and its bytes
        const string join = "mut s = \"ab\"\nmut i = 0\nwhile i < 16 {\n    s = \"{s}{s}\"\n    i = i + 1\n}\n\nt = string.Join(\",\", [s, s])\nprint(t.Bytes.Count)\n";
        Ran(BuildAndRun(join, PiecesOnly(), "join-refused"), 1, [], "error: allocation-failed (262161 bytes)\n");
        Ran(BuildAndRun(join, toolchain.Runtime, "join-granted"), 0, ["262145"], ""); // the positive control

        // X5: the second of two pieces copied out of a string's block refused, `StringOf` refusing 2 bytes or more in the library's
        // text: the piece made before it and the list are given back, in the fenced runtime, and the run ends with the piece's bytes
        const string piece = "x = \"a\"\nprint(\"{x},bb\".Split(\",\"))\n";
        Ran(BuildAndRun(piece, Edited([.. Fence, ("std/std.kz", "    byte* text = StringBlock(count)\n", "    mut byte* text = null\n    if count < 2 {\n        text = StringBlock(count)\n    }\n\n")]), "split-piece-refused"), 1, [], "error: allocation-failed (18 bytes)\n");
        Ran(BuildAndRun(piece, Fenced, "split-piece-granted"), 0, ["[a, bb]"], ""); // the positive control

        // X4: a trim of a string made while the program runs copies the 3 bytes it keeps, `StringOf` refusing 2 bytes or more as
        // above, which reports 16 bytes of counts and the 3, a trim of whitespace and one of a `char` alike
        var copies = Edited([.. Fence, ("std/std.kz", "    byte* text = StringBlock(count)\n", "    mut byte* text = null\n    if count < 2 {\n        text = StringBlock(count)\n    }\n\n")]);
        const string trims = "x = \"a\"\nprint(\" {x}bc \".Trim())\nprint(\"xx{x}bc\".TrimStart('x'))\n";
        Ran(BuildAndRun(trims, copies, "trim-refused"), 1, [], "error: allocation-failed (19 bytes)\n");
        Ran(BuildAndRun("x = \"a\"\nprint(\"xx{x}bc\".TrimStart('x'))\n", copies, "trim-char-refused"), 1, [], "error: allocation-failed (19 bytes)\n");
        Ran(BuildAndRun(trims, Fenced, "trims-granted"), 0, ["abc", "abc"], ""); // the positive control
    }

    [Fact]
    public void A_Join_whose_buffer_of_texts_the_system_refuses_reports_the_bytes_the_allocator_was_asked_for()
    {
        // X6, O11: the texts of 100 `int` items take a buffer of 100 strings of 16 bytes from the runtime's `Allocate`, which ends
        // the process itself where the system refuses it, the runtime refusing 1000 to 4095 bytes as for the sorts; a list of
        // strings of as many items is its own texts and takes no buffer
        var refusing = RefusingSmallBlocks;
        const string texts = "mut xs = List<int>()\nfor i in 0..<100 {\n    xs.Add(i)\n}\n\nprint(string.Join(\",\", xs).Bytes.Count)\n";
        Ran(BuildAndRun(texts, refusing, "join-texts-refused"), 1, [], "error: allocation-failed (1600 bytes)\n");
        Ran(BuildAndRun(texts, toolchain.Runtime, "join-texts-granted"), 0, ["289"], ""); // the positive control
        const string strings = "mut xs = List<string>()\nfor i in 0..<100 {\n    xs.Add(\"a\")\n}\n\nprint(string.Join(\",\", xs).Bytes.Count)\n";
        Ran(BuildAndRun(strings, refusing, "join-strings-granted"), 0, ["199"], "");
    }

    /// <summary>
    /// The runtime of this machine's target whose `Allocate` refuses 1000 to 4095 bytes in its text, below the 4096 bytes `print` takes,
    /// while the lists' own blocks do not go through it.
    /// </summary>
    private static CheckedRuntime RefusingSmallBlocks => Edited(("runtime/common/runtime.kz", "    byte* p = std.Allocate(size)\n", "    mut byte* p = null\n    if size < 1000 || size >= 4096 {\n        p = std.Allocate(size)\n    }\n\n"));

    [Fact]
    public void A_cut_or_a_decode_whose_block_the_system_refuses_reports_the_bytes_the_allocator_was_asked_for()
    {
        // M9, X2: a cut of 2 bytes copied out of a string's block, `StringOf` refusing 2 bytes or more in the library's text, in the
        // fenced runtime, reports 16 bytes of counts and the cut's; H7: a decode of two digits asks for a list of one byte
        const string cut = "x = \"a\"\nprint(\"{x}bcd\".Substring(1, 2))\n";
        Ran(BuildAndRun(cut, Edited([.. Fence, ("std/std.kz", "    byte* text = StringBlock(count)\n", "    mut byte* text = null\n    if count < 2 {\n        text = StringBlock(count)\n    }\n\n")]), "cut-refused"), 1, [], "error: allocation-failed (18 bytes)\n");
        Ran(BuildAndRun(cut, Fenced, "cut-granted"), 0, ["bc"], ""); // the positive control
        const string decode = "match Hex.Decode(\"00\") {\n    Bytes b => print(b)\n    HexError e => print(e)\n}\n";
        Ran(BuildAndRun(decode, EmitterTests.RuntimeWithoutMemory(Builder.HostTarget!.Value), "decode-refused"), 1, [], "error: allocation-failed (17 bytes)\n");
        Ran(BuildAndRun(decode, toolchain.Runtime, "decode-granted"), 0, ["[0]"], ""); // the positive control
    }

    /// <summary>The runtime of this machine's target whose `Allocate` refuses <paramref name="least"/> bytes and more, in its text, while the lists' own blocks do not go through it; the first `print` asks it for 4096 bytes.</summary>
    private static CheckedRuntime RefusingFrom(int least) => Edited(("runtime/common/runtime.kz", "    byte* p = std.Allocate(size)\n", $"    mut byte* p = null\n    if size < {least} {{\n        p = std.Allocate(size)\n    }}\n\n"));

    [Fact]
    public void A_sort_whose_buffer_or_keys_the_system_refuses_reports_the_bytes_the_allocator_was_asked_for()
    {
        // M9, X8: the runtime's `Allocate` refusing more than 4096 bytes (<see cref="RefusingFrom"/>), and the sizes Rust's stable sort
        // asks for: a stable sort of 512 `long` items takes its scratch of every item from 4096 bytes on the stack and asks for nothing,
        // which a runtime that refuses 4096 bytes shows with a program that prints nothing; one of 513 asks for every item, 4104 bytes; one
        // of 1,500,000 for the 8,000,000 bytes that hold every item up to them, and one of 2,200,000 for half of them, 1,100,000 of 8 bytes;
        // `SortBy` of 600 items with `int` keys asks for the pairs of a key and a 4-byte position, 600 of 8 bytes, and with `long` keys for
        // pairs of a key and an 8-byte position, which a 4-byte one does not make smaller, 600 of 16 bytes; an unstable sort asks for nothing
        var refusing = RefusingFrom(4097);
        static string Longs(int count, string then) => $"mut xs = List<long>()\nfor i in 0..<{count} {{\n    xs.Add(long({count - 1} - i))\n}}\n\n{then}";
        const string sort = "xs.Sort()\nprint(xs[0])\n";
        Ran(BuildAndRun(Longs(512, "xs.Sort()\n"), RefusingFrom(4096), "sort-on-stack"), 0, [], "");
        Ran(BuildAndRun(Longs(512, sort), toolchain.Runtime, "sort-on-stack-granted"), 0, ["0"], "");
        Ran(BuildAndRun(Longs(513, "xs.Sort()\n"), RefusingFrom(4096), "sort-past-stack"), 1, [], "error: allocation-failed (4104 bytes)\n"); // the runtime refuses
        foreach (var (count, bytes) in new[] { (513, 4104), (1_500_000, 8_000_000), (2_200_000, 8_800_000) })
        {
            Ran(BuildAndRun(Longs(count, sort), refusing, $"sort-refused-{count}"), 1, [], $"error: allocation-failed ({bytes} bytes)\n");
            Ran(BuildAndRun(Longs(count, sort), toolchain.Runtime, $"sort-granted-{count}"), 0, ["0"], ""); // the positive control
        }

        const string ints = "mut ys = List<int>()\nfor i in 0..<600 {\n    ys.Add(599 - i)\n}\n\nys.SortBy(y => y * 2)\nprint(ys[0])\n";
        Ran(BuildAndRun(ints, refusing, "int-keys-refused"), 1, [], "error: allocation-failed (4800 bytes)\n");
        Ran(BuildAndRun(ints, toolchain.Runtime, "int-keys-granted"), 0, ["0"], "");
        var longs = Longs(600, "xs.SortBy(x => x * 2L)\nprint(xs[0])\n");
        Ran(BuildAndRun(longs, refusing, "long-keys-refused"), 1, [], "error: allocation-failed (9600 bytes)\n");
        Ran(BuildAndRun(longs, toolchain.Runtime, "long-keys-granted"), 0, ["0"], "");
        Ran(BuildAndRun(Longs(2_200_000, "xs.SortUnstable()\nprint(xs[0])\n"), refusing, "unstable-granted"), 0, ["0"], "");
    }

    [Fact]
    public void A_Split_Replace_or_Join_past_the_limit_reports_the_bytes_it_counted()
    {
        // M9, T15: the limit of the largest `int` lowered to 3 in the library's text, `Replace`'s and `Join`'s on the bytes of the
        // result, so that results of 4 and 5 bytes ask past it, and `ListAllocate`'s on the items, so that a `Split` into 4 pieces asks
        // past it with 4 pieces of 16 bytes; a change of case keeps the string's length, which a string holds below the limit
        const string replace = "print(\"abc\".Replace(\"b\", \"xy\"))\n";
        const string join = "print(string.Join(\",\", [\"ab\", \"cd\"]))\n";
        const string split = "print(\"a,b,c,d\".Split(\",\"))\n";
        const string limit = "if size > 2147483647 {\n        asked = size\n        return null\n    }\n\n    if size == 0 {\n        ";
        Ran(BuildAndRun(replace, Edited(("std/std.kz", limit + "made = 0", limit.Replace("2147483647", "3") + "made = 0")), "replace-limit"), 1, [], "error: allocation-failed (4 bytes)\n");
        Ran(BuildAndRun(join, Edited(("std/std.kz", limit + "return null", limit.Replace("2147483647", "3") + "return null")), "join-limit"), 1, [], "error: allocation-failed (5 bytes)\n");
        Ran(BuildAndRun(split, Edited(("std/std.kz", "if count > 2147483647 {\n        asked = count * item", "if count > 3 {\n        asked = count * item")), "split-limit"), 1, [], "error: allocation-failed (64 bytes)\n");
        Ran(BuildAndRun(replace + join + split, toolchain.Runtime, "split-replace-join-below-limit"), 0, ["axyc", "ab,cd", "[a, b, c, d]"], ""); // the positive control
    }

    [Theory]
    [InlineData("-1", "minus")]
    [InlineData("2", "count")]
    [InlineData("100000", "far")]
    [InlineData("-2147483648", "smallest")]
    public void An_index_below_0_or_at_Count_or_beyond_raises_index_out_of_range_at_its_line(string index, string name)
    {
        // T14, M9: the read before it is the positive control, an index inside the list
        var text = $"mut xs = List<int>()\nxs.Add(4)\nxs.Add(5)\nprint(xs[1])\nprint(xs[{index}])\n";
        Ran(BuildAndRun(text, toolchain.Runtime, "list-index-" + name), 1, ["5"], "error: index-out-of-range at program.kz:5\n");
    }

    [Theory]
    [InlineData("-1", "minus")]
    [InlineData("2", "count")]
    [InlineData("100000", "far")]
    [InlineData("-2147483648", "smallest")]
    public void A_write_at_an_index_below_0_or_at_Count_or_beyond_raises_index_out_of_range_at_its_line(string index, string name)
    {
        // T14, M9 (section 4, the owner, 2026-10-30, "As C# and Rust"): the write before it is the positive control, and the value is
        // made before the index is read (M4), so its `print` runs
        var text = $"int Seven() {{\n    print(7)\n    return 7\n}}\n\nmut xs = List<int>()\nxs.Add(4)\nxs.Add(5)\nxs[1] = 6\nprint(xs[1])\nxs[{index}] = Seven()\nprint(xs)\n";
        Ran(BuildAndRun(text, toolchain.Runtime, "list-write-" + name), 1, ["6", "7"], "error: index-out-of-range at program.kz:11\n");
    }

    [Theory]
    [InlineData("Insert", "-1, 9", "minus")]
    [InlineData("Insert", "3, 9", "past")]
    [InlineData("Insert", "-2147483648, 9", "smallest")]
    [InlineData("RemoveAt", "-1", "minus")]
    [InlineData("RemoveAt", "2", "count")]
    [InlineData("RemoveAt", "2147483647", "largest")]
    public void An_Insert_or_a_RemoveAt_outside_the_list_raises_index_out_of_range_at_its_line(string member, string arguments, string name)
    {
        // X11: the call before it is the positive control, at the edge inside the list: an `Insert` at `Count`, a `RemoveAt` of the last item
        var inside = member == "Insert" ? "xs.Insert(2, 6)\nxs.RemoveAt(2)\n" : "xs.Add(6)\nprint(xs.RemoveAt(2))\n";
        var text = $"mut xs = List<int>()\nxs.Add(4)\nxs.Add(5)\n{inside}print(xs)\nxs.{member}({arguments})\nprint(xs)\n";
        var printed = member == "Insert" ? new[] { "[4, 5]" } : ["6", "[4, 5]"];
        Ran(BuildAndRun(text, toolchain.Runtime, $"list-{member.ToLowerInvariant()}-{name}"), 1, printed, "error: index-out-of-range at program.kz:7\n");
    }

    [Fact]
    public void An_Insert_past_the_limit_reports_the_bytes_of_the_items_after_it()
    {
        // X11, M9: as `Add`, with the limit of the largest `int` lowered to 3 in the library's text, so that a fourth `Insert` asks for
        // 4 times the 16 bytes of a string; the count printed after each of the first three shows that the fourth is the one refused
        const string text = "mut xs = List<string>()\nxs.Insert(0, \"a\")\nprint(xs.Count)\nxs.Insert(0, \"b\")\nprint(xs.Count)\nxs.Insert(1, \"c\")\nprint(xs.Count)\nxs.Insert(1, \"d\")\nprint(xs)\n";
        Ran(BuildAndRun(text, Edited(("std/std.kz", "2147483647", "3")), "list-insert-limit"), 1, ["1", "2", "3"], "error: allocation-failed (64 bytes)\n");
        Ran(BuildAndRun(text, toolchain.Runtime, "list-insert-below-limit"), 0, ["1", "2", "3", "[b, d, c, a]"], ""); // the positive control
    }

    [Fact]
    public void A_write_into_a_list_without_items_raises_index_out_of_range()
    {
        Ran(BuildAndRun("mut xs = List<string>()\nxs[0] = \"a\"\nprint(xs)\n", toolchain.Runtime, "list-write-empty"), 1, [], "error: index-out-of-range at program.kz:2\n");
    }

    [Theory]
    [InlineData("-1", "1", false, "index-out-of-range", "minus")]
    [InlineData("0", "4", false, "index-out-of-range", "past")]
    [InlineData("0", "3", true, "index-out-of-range", "past-last")]
    [InlineData("4", "4", false, "index-out-of-range", "start-past")]
    [InlineData("2", "1", false, "reversed-range-at-run-time", "reversed")]
    [InlineData("5", "1", false, "reversed-range-at-run-time", "reversed-past")] // the order before the count, as C8 checks it first
    public void A_part_outside_the_list_or_with_its_ends_reversed_raises_at_its_line(string start, string end, bool inclusive, string id, string name)
    {
        // M9 (section 4, the owner, 2026-10-29, "A List<T>, a value"): the part before it is the positive control
        var text = $"mut xs = List<int>()\nxs.Add(1)\nxs.Add(2)\nxs.Add(3)\na = {start}\nb = {end}\nprint(xs[1..<3])\nprint(xs[a..{(inclusive ? "" : "<")}b])\n";
        Ran(BuildAndRun(text, toolchain.Runtime, "list-part-" + name), 1, ["[2, 3]"], $"error: {id} at program.kz:8\n");
    }

    [Fact]
    public void A_part_reaches_both_ends_of_the_list_with_ends_of_any_integer_type()
    {
        // M9: a part that ends at the count, an empty one there, one item of `a..b`, and ends of `uint` and of `long`
        const string text = "mut xs = List<int>()\nxs.Add(1)\nxs.Add(2)\nxs.Add(3)\nprint(xs[0..<3])\nprint(xs[3..<3])\nprint(xs[2..2])\nuint a = 1\nuint b = 3\nprint(xs[a..<b])\nlong c = 0\nprint(xs[c..c])\nprint(List<int>()[0..<0])\n";
        Ran(BuildAndRun(text, toolchain.Runtime, "list-part-ends"), 0, ["[1, 2, 3]", "[]", "[3]", "[2, 3]", "[1]", "[]"], "");
    }

    [Fact]
    public void FromUtf8_reads_bytes_as_Rust_s_from_utf8_and_from_utf8_lossy_do()
    {
        // T15 (section 4, the owner, 2026-10-29, "Union, as Rust"): for each sequence, what Rust 1.82's `str::from_utf8` gave on
        // 2026-10-29, `ok` or the error's `valid_up_to`, and the bytes of its `String::from_utf8_lossy`: overlong forms, surrogates, code
        // points past U+10FFFF, bytes that begin no sequence, and sequences cut short inside the bytes and at their end
        (byte[] Bytes, string Valid, string Lossy)[] cases =
        [
            ([], "ok", "[]"),
            ([0x41], "ok", "[65]"),
            ([0x80], "0", "[239, 191, 189]"),
            ([0xC2, 0x80], "ok", "[194, 128]"),
            ([0xC1, 0xBF], "0", "[239, 191, 189, 239, 191, 189]"),
            ([0xE0, 0x80, 0x80], "0", "[239, 191, 189, 239, 191, 189, 239, 191, 189]"),
            ([0xE0, 0xA0, 0x80], "ok", "[224, 160, 128]"),
            ([0xED, 0xA0, 0x80], "0", "[239, 191, 189, 239, 191, 189, 239, 191, 189]"),
            ([0xED, 0x9F, 0xBF], "ok", "[237, 159, 191]"),
            ([0xEF, 0xBF, 0xBF], "ok", "[239, 191, 191]"),
            ([0xF0, 0x8F, 0xBF, 0xBF], "0", "[239, 191, 189, 239, 191, 189, 239, 191, 189, 239, 191, 189]"),
            ([0xF0, 0x90, 0x80, 0x80], "ok", "[240, 144, 128, 128]"),
            ([0xF4, 0x8F, 0xBF, 0xBF], "ok", "[244, 143, 191, 191]"),
            ([0xF4, 0x90, 0x80, 0x80], "0", "[239, 191, 189, 239, 191, 189, 239, 191, 189, 239, 191, 189]"),
            ([0xF5, 0x80, 0x80, 0x80], "0", "[239, 191, 189, 239, 191, 189, 239, 191, 189, 239, 191, 189]"),
            ([0xFF], "0", "[239, 191, 189]"),
            ([0xC2], "0", "[239, 191, 189]"),
            ([0xE2, 0x82], "0", "[239, 191, 189]"),
            ([0xF0, 0x90, 0x80], "0", "[239, 191, 189]"),
            ([0x61, 0xE2, 0x82, 0x61], "1", "[97, 239, 191, 189, 97]"),
            ([0xF0, 0x90, 0x80, 0x41], "0", "[239, 191, 189, 65]"),
            ([0x68, 0x69, 0xC3, 0x28, 0x21], "2", "[104, 105, 239, 191, 189, 40, 33]"),
            ([0xE2, 0x82, 0xAC, 0xC3, 0xA4, 0x80, 0xBF, 0x7A], "5", "[226, 130, 172, 195, 164, 239, 191, 189, 239, 191, 189, 122]"),
        ];
        var program = new StringBuilder("void Show(Bytes b) {\n    match string.FromUtf8(b) {\n        InvalidUtf8 e => print(e.At)\n        else => print(\"ok\")\n    }\n    print(string.FromUtf8Lossy(b).Bytes)\n}\n\n");
        for (var i = 0; i < cases.Length; i++)
        {
            program.Append(cases[i].Bytes.Length == 0 ? $"c{i} = Bytes()\n" : $"mut c{i} = Bytes()\n");
            foreach (var b in cases[i].Bytes)
            {
                program.Append($"c{i}.Add({b})\n");
            }

            program.Append($"Show(c{i})\n");
        }

        string[] lines = [.. cases.SelectMany(c => new[] { c.Valid, c.Lossy })];
        Ran(BuildAndRun(program.ToString(), toolchain.Runtime, "utf8-table"), 0, lines, "");
        Ran(BuildAndRun(program.ToString(), Fenced, "utf8-table-fenced"), 0, lines, "");
    }

    /// <summary>
    /// What .NET's decoder reads of <paramref name="bytes"/>: "ok", or the count of the bytes in front of the first sequence it cannot
    /// read, which is Rust's `valid_up_to`, what `string.FromUtf8` puts into `InvalidUtf8`.
    /// </summary>
    private static string Valid(byte[] bytes) =>
        System.Text.Unicode.Utf8.ToUtf16(bytes, new char[bytes.Length], out var read, out _, replaceInvalidSequences: false)
            == System.Buffers.OperationStatus.Done
            ? "ok"
            : read.ToString(System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void FromUtf8_finds_the_first_sequence_that_is_not_UTF_8_wherever_it_stands_among_the_words_its_ASCII_skip_reads()
    {
        // T15: the runtime reads the first 16 bytes of a run of ASCII byte by byte and skips the rest as Rust 1.82's
        // `run_utf8_validation` does, two words of 8 bytes at a time from an address that is a multiple of 8, then byte by byte.
        // Each case is 0 to 7 bytes of ASCII and a letter of two bytes, which put the run that follows at every distance from such
        // an address, a run of 0 to 63 bytes of ASCII, then a byte that begins no sequence (128, 255), a sequence cut short at the
        // end, a letter of three bytes, or nothing, and 20 bytes of ASCII after the first two and the letter: so the first byte of
        // 128 or more stands among the first 16 bytes, in the first word of a pair, in the second, past the last pair and among the
        // bytes read one at a time after it. What each case gives is what .NET's decoder reads of the same bytes, the count of the
        // bytes in front of the first sequence it cannot read, which is Rust's `valid_up_to` (<see cref="Valid"/>).

        // the positive control: the decoder reads as Rust 1.82's `str::from_utf8` read these on 2026-10-29 (the table above)
        Assert.Equal("1", Valid([0x61, 0xE2, 0x82, 0x61]));
        Assert.Equal("2", Valid([0x68, 0x69, 0xC3, 0x28, 0x21]));
        Assert.Equal("5", Valid([0xE2, 0x82, 0xAC, 0xC3, 0xA4, 0x80, 0xBF, 0x7A]));
        Assert.Equal("0", Valid([0xED, 0xA0, 0x80]));
        Assert.Equal("0", Valid([0xF0, 0x90, 0x80]));
        Assert.Equal("ok", Valid([0xF4, 0x8F, 0xBF, 0xBF]));

        byte[][] ends = [[128], [255], [226, 130], [226, 130, 172], []];
        var lines = new List<string>();
        for (var lead = 0; lead < 8; lead++)
        {
            for (var run = 0; run < 64; run++)
            {
                foreach (var end in ends)
                {
                    byte[] after = end.Length is 1 or 3 ? [.. Enumerable.Repeat((byte)67, 20)] : [];
                    lines.Add(Valid([.. Enumerable.Repeat((byte)65, lead), 195, 169, .. Enumerable.Repeat((byte)66, run), .. end, .. after]));
                }
            }
        }

        // the floor: 2560 cases, of which the 1536 that end in a byte that begins no sequence or in a cut one give the error
        Assert.Equal(2560, lines.Count);
        Assert.Equal(1024, lines.Count(l => l == "ok"));

        const string text = """
            void Show(Bytes b) {
                match string.FromUtf8(b) {
                    InvalidUtf8 e => print(e.At)
                    else => print("ok")
                }
            }

            for lead in 0..<8 {
                for run in 0..<64 {
                    for end in 0..<5 {
                        mut b = Bytes()
                        for i in 0..<lead {
                            b.Add(65)
                        }

                        b.Add(195)
                        b.Add(169)
                        for j in 0..<run {
                            b.Add(66)
                        }

                        if end == 0 {
                            b.Add(128)
                        } else if end == 1 {
                            b.Add(255)
                        } else if end == 2 {
                            b.Add(226)
                            b.Add(130)
                        } else if end == 3 {
                            b.Add(226)
                            b.Add(130)
                            b.Add(172)
                        }

                        if end == 0 || end == 1 || end == 3 {
                            for k in 0..<20 {
                                b.Add(67)
                            }
                        }

                        Show(b)
                    }
                }
            }

            """;
        Ran(BuildAndRun(text, toolchain.Runtime, "utf8-words"), 0, [.. lines], "");
        Ran(BuildAndRun(text, Fenced, "utf8-words-fenced"), 0, [.. lines], "");

        // no pair of words is read past the bytes: under the fence a part of 4064 bytes is a block that ends where its page ends,
        // the system maps it right below the block made before it (on Linux), which the fence makes inaccessible when it is freed,
        // and after the letter of two bytes and 16 bytes of ASCII the words start 8 bytes past an address that is a multiple of 16,
        // so that a pair read where fewer than 16 bytes are left reads into the freed page
        const string edge = """
            mut source = Bytes()
            source.Add(195)
            source.Add(169)
            while source.Count < 4064 {
                source.Add(65)
            }

            mut freed = source[0..<4064]
            held = source[0..<4064]
            freed = Bytes()
            print(freed.Count)
            match string.FromUtf8(held) {
                string s => print(s.Bytes.Count)
                InvalidUtf8 e => print(e.At)
            }

            """;
        Ran(BuildAndRun(edge, Fenced, "utf8-words-edge-fenced"), 0, ["0", "4064"], "");
    }

    [Fact]
    public void Copy_writes_every_byte_of_0_to_17_and_24_wherever_it_reads_them_and_writes_them()
    {
        // The standard library's `Copy`, whose form for small counts the speed escape of issue 156 (comment 6575718942) kept: up to
        // 16 bytes as the C library's `memcpy` copies a small count, two words of 8, two words of 4 or three bytes, overlapping where
        // the count is no power of two, and more byte by byte. `Substring` copies through it from the offset it starts at, and `Join`
        // to the offset of each part: for each count 0 to 17 and 24, bytes of 128 and above in every place of a word (letters of two
        // bytes, after one byte of ASCII where the count is odd), cut 0, 1, 3 and 7 bytes into a string that holds a block, with 0 or 5
        // bytes after them, so that a cut ends where its string ends; and the cut joined after the bytes before it, so that `Join`
        // writes it at that offset. Under the fence too, where a block ends where its page ends
        const string text = """
            Bytes Content(int count) {
                mut b = Bytes()
                if count % 2 == 1 {
                    b.Add(90)
                }

                for j in 0..<count / 2 {
                    c = 128 + (41 * j + 7 * count) % 1920
                    b.Add(byte(192 + c / 64))
                    b.Add(byte(128 + c % 64))
                }

                return b
            }

            void Cut(string s, int at, int count) {
                cut = s.Substring(at, count)
                print(cut.Bytes)
                print(string.Join("", [s.Substring(0, at), cut]).Bytes)
            }

            for n in 0..<19 {
                mut count = n
                if n == 18 {
                    count = 24
                }

                content = Content(count)
                for at in [0, 1, 3, 7] {
                    for end in [0, 5] {
                        mut b = Bytes()
                        for i in 0..<at {
                            b.Add(byte(97 + i))
                        }

                        b.AddRange(content)
                        for i in 0..<end {
                            b.Add(byte(65 + i))
                        }

                        match string.FromUtf8(b) {
                            string s => Cut(s, at, count)
                            InvalidUtf8 e => print(e.At)
                        }
                    }
                }
            }

            """;
        var lines = new List<string>();
        foreach (var count in Enumerable.Range(0, 18).Append(24))
        {
            var content = new List<int>();
            if (count % 2 == 1)
            {
                content.Add(90);
            }

            for (var j = 0; j < count / 2; j++)
            {
                var c = 128 + (((41 * j) + (7 * count)) % 1920);
                content.Add(192 + (c / 64));
                content.Add(128 + (c % 64));
            }

            foreach (var at in new[] { 0, 1, 3, 7 })
            {
                foreach (var _ in new[] { 0, 5 })
                {
                    lines.Add("[" + string.Join(", ", content) + "]");
                    lines.Add("[" + string.Join(", ", Enumerable.Range(97, at).Concat(content)) + "]");
                }
            }
        }

        Ran(BuildAndRun(text, toolchain.Runtime, "copy-counts"), 0, [.. lines], "");
        Ran(BuildAndRun(text, Fenced, "copy-counts-fenced"), 0, [.. lines], "");
    }

    [Fact]
    public void FromUtf8_reads_a_letter_with_three_bytes_after_it_in_place_as_it_reads_one_nearer_the_end()
    {
        // T15: a letter with three bytes after it is read in place, its bytes held to the ranges `Utf8Sequence` holds them to, and a
        // letter nearer the end through `Utf8Sequence`. Each case is a first byte of 128 to 255, a second byte at an end of the ranges
        // a second byte takes (127, 128, 143, 144, 159, 160, 191, 192), a third byte that continues a sequence or does not (128, 127,
        // 192) and a fourth (191, 192), with two bytes of ASCII after them, so that the letter has three bytes after it; then the same
        // first three bytes, the first two and the first alone at the end of the bytes, nearer it. What each case gives is what .NET's
        // decoder reads of the same bytes (<see cref="Valid"/>).
        byte[] seconds = [127, 128, 143, 144, 159, 160, 191, 192];
        byte[] thirds = [128, 127, 192];
        byte[] fourths = [191, 192];
        var cases = new List<byte[]>();
        for (var first = 128; first < 256; first++)
        {
            foreach (var second in seconds)
            {
                foreach (var third in thirds)
                {
                    foreach (var fourth in fourths)
                    {
                        cases.Add([(byte)first, second, third, fourth, 65, 65]);
                    }
                }
            }
        }

        for (var first = 128; first < 256; first++)
        {
            foreach (var second in seconds)
            {
                foreach (var third in thirds)
                {
                    cases.Add([(byte)first, second, third]);
                }

                cases.Add([(byte)first, second]);
            }

            cases.Add([(byte)first]);
        }

        string[] lines = [.. cases.Select(Valid)];

        // the floor: 10368 cases. With three bytes after the letter, 24 are UTF-8 whole, the letters of four bytes whose third byte
        // continues them and whose fourth is 191; nearer the end, 450, the letters of two bytes that end the bytes or stand before
        // 127, and of three bytes that end them
        Assert.Equal(10368, lines.Length);
        Assert.Equal(24, lines[..6144].Count(l => l == "ok"));
        Assert.Equal(450, lines[6144..].Count(l => l == "ok"));

        const string text = """
            void Show(Bytes b) {
                match string.FromUtf8(b) {
                    InvalidUtf8 e => print(e.At)
                    else => print("ok")
                }
            }

            mut seconds = Bytes()
            seconds.Add(127)
            seconds.Add(128)
            seconds.Add(143)
            seconds.Add(144)
            seconds.Add(159)
            seconds.Add(160)
            seconds.Add(191)
            seconds.Add(192)
            mut thirds = Bytes()
            thirds.Add(128)
            thirds.Add(127)
            thirds.Add(192)
            mut fourths = Bytes()
            fourths.Add(191)
            fourths.Add(192)
            for first in 128..<256 {
                for s in 0..<seconds.Count {
                    for t in 0..<thirds.Count {
                        for u in 0..<fourths.Count {
                            mut b = Bytes()
                            b.Add(byte(first))
                            b.Add(seconds[s])
                            b.Add(thirds[t])
                            b.Add(fourths[u])
                            b.Add(65)
                            b.Add(65)
                            Show(b)
                        }
                    }
                }
            }

            for first in 128..<256 {
                for s in 0..<seconds.Count {
                    for t in 0..<thirds.Count {
                        mut b = Bytes()
                        b.Add(byte(first))
                        b.Add(seconds[s])
                        b.Add(thirds[t])
                        Show(b)
                    }

                    mut c = Bytes()
                    c.Add(byte(first))
                    c.Add(seconds[s])
                    Show(c)
                }

                mut d = Bytes()
                d.Add(byte(first))
                Show(d)
            }

            """;
        Ran(BuildAndRun(text, toolchain.Runtime, "utf8-letters"), 0, lines, "");
        Ran(BuildAndRun(text, Fenced, "utf8-letters-fenced"), 0, lines, "");

        // no letter is read in place where fewer than three bytes follow it: under the fence a part of 4064 bytes ends where its
        // page ends, below the page of the part freed before it, as above, and its last three bytes are a letter of three bytes,
        // whose read in place would read the byte past the part
        const string edge = """
            mut source = Bytes()
            while source.Count < 4061 {
                source.Add(65)
            }

            source.Add(226)
            source.Add(130)
            source.Add(172)
            mut freed = source[0..<4064]
            held = source[0..<4064]
            freed = Bytes()
            print(freed.Count)
            match string.FromUtf8(held) {
                string s => print(s.Bytes.Count)
                InvalidUtf8 e => print(e.At)
            }

            """;
        Ran(BuildAndRun(edge, Fenced, "utf8-letters-edge-fenced"), 0, ["0", "4064"], "");
    }

    /// <summary>
    /// The runtime of this machine's target whose <c>Utf8Invalid</c> ends the process with the exit code 70 where it would read a
    /// word at an address that is no multiple of 8. The read through a pointer is emitted with no alignment written, which LLVM's
    /// language reference reads as the ABI alignment of the type ("An omitted `align` argument means that the operation has the
    /// ABI alignment for the target", LLVM 23, the `load` instruction), 8 for a <c>ulong</c>, and "Overestimating the alignment
    /// results in undefined behavior"; a word read at any address reads right on x86-64, so only such a check shows one.
    /// </summary>
    private static CheckedRuntime WordsAligned => Edited(("runtime/common/runtime.kz", "                            ulong u = *Ptr<ulong>(bytes + at)\n", """
                                    if (long(bytes + at) & 7) != 0 {
                                        WriteError("error: a word read at an address that is no multiple of 8\n")
                                        sys.Exit(70)
                                    }

                                    ulong u = *Ptr<ulong>(bytes + at)

        """));

    [Fact]
    public void FromUtf8_reads_a_word_only_at_an_address_that_is_a_multiple_of_8()
    {
        // T15: the letters of two, three and four bytes stand at every position from 0 to 15, each followed by a run of 1 to 40 bytes
        // of ASCII, so that the walk finds its address that is a multiple of 8 again after each letter; the runtime that ends the
        // process at a word read anywhere else (<see cref="WordsAligned"/>) prints what the runtime does, the positive control
        var lines = new List<string>();
        for (var lead = 0; lead < 16; lead++)
        {
            for (var run = 1; run <= 40; run++)
            {
                lines.Add((lead + 9 + 3 * run).ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        Assert.Equal(640, lines.Count);
        const string text = """
            long Count(Bytes b) {
                match string.FromUtf8(b) {
                    string s => return s.Bytes.Count
                    InvalidUtf8 => return -1
                }
            }

            for lead in 0..<16 {
                for run in 1..40 {
                    mut b = Bytes()
                    for i in 0..<lead {
                        b.Add(65)
                    }

                    for k in 0..<3 {
                        if k == 0 {
                            b.Add(195)
                            b.Add(169)
                        } else if k == 1 {
                            b.Add(226)
                            b.Add(130)
                            b.Add(172)
                        } else {
                            b.Add(240)
                            b.Add(159)
                            b.Add(152)
                            b.Add(128)
                        }

                        for j in 0..<run {
                            b.Add(66)
                        }
                    }

                    print(Count(b))
                }
            }

            """;
        Ran(BuildAndRun(text, toolchain.Runtime, "utf8-aligned-plain"), 0, [.. lines], "");
        Ran(BuildAndRun(text, WordsAligned, "utf8-aligned"), 0, [.. lines], "");
    }

    [Fact]
    public void A_list_takes_over_the_room_Allocate_gave_and_shows_its_memory_in_raw()
    {
        // R15 (section 3, the owner, 2026-10-29, "List.Allocate, take over"): the list holds the room `Allocate` gave and grows from it;
        // the pointer of a list without a block is not null
        const string text = "raw {\n    p = List<long>.Allocate(4)\n    p[0] = 7\n    p[1] = 8\n    mut xs = List<long>.FromRaw(p, 2)\n    xs.Add(9)\n    print(xs)\n    print(xs.Pointer == p)\n    xs.Add(10)\n    xs.Add(11)\n    print(xs)\n    empty = List<int>()\n    print(empty.Pointer != null)\n}\n";
        string[] lines = ["[7, 8, 9]", "true", "[7, 8, 9, 10, 11]", "true"];
        Ran(BuildAndRun(text, toolchain.Runtime, "list-from-raw", "raw"), 0, lines, "");
        Ran(BuildAndRun(text, Fenced, "list-from-raw-fenced", "raw"), 0, lines, "");
    }

    [Fact]
    public void A_list_asked_of_more_items_than_the_limit_ends_with_their_bytes_and_a_refused_one_with_its_block()
    {
        // M9, R15: the limit of the largest `int` lowered to 3 in the library's text, so that `List<long>.Allocate(4)` asks past it with
        // the bytes of 4 items of 8; a refused block reports the bytes the allocator was asked for, the 16 of its counts among them
        const string text = "raw {\n    p = List<long>.Allocate(3)\n    print(p != null)\n    q = List<long>.Allocate(4)\n    print(q != null)\n}\n";
        Ran(BuildAndRun(text, Edited(("std/std.kz", "if count > 2147483647 {\n        asked = count * item", "if count > 3 {\n        asked = count * item")), "list-allocate-limit", "raw"), 1, ["true"], "error: allocation-failed (32 bytes)\n");
        Ran(BuildAndRun(text, toolchain.Runtime, "list-allocate-below-limit", "raw"), 0, ["true", "true"], ""); // the positive control
        Ran(BuildAndRun(text, EmitterTests.RuntimeWithoutMemory(Builder.HostTarget!.Value), "list-allocate-refused", "raw"), 1, [], "error: allocation-failed (40 bytes)\n");

        // a count past the largest `int` handed to `FromRaw`, the bytes of its items, and the bytes of a literal the system refuses
        Ran(BuildAndRun("raw {\n    p = List<long>.Allocate(1)\n    xs = List<long>.FromRaw(p, 2147483648)\n    print(xs.Count)\n}\n", toolchain.Runtime, "list-from-raw-limit", "raw"), 1, [], "error: allocation-failed (17179869184 bytes)\n");
        Ran(BuildAndRun("b = \"abc\".Bytes\nprint(b)\n", EmitterTests.RuntimeWithoutMemory(Builder.HostTarget!.Value), "bytes-refused"), 1, [], "error: allocation-failed (19 bytes)\n");
        Ran(BuildAndRun("b = \"abc\".Bytes\nprint(b)\n", toolchain.Runtime, "bytes-granted"), 0, ["[97, 98, 99]"], ""); // the positive control
    }

    [Fact]
    public void An_AddRange_past_the_limit_reports_the_bytes_of_the_items_after_it()
    {
        // M9, X9: the limit of the largest `int` lowered to 3 in the library's `ListReserve`, so that `AddRange` of four items to a list
        // of one, past its room of 4, asks past it with the bytes of 5 `long`s, as an `Add` past the limit does; a list with room for the
        // items takes them without `ListReserve` (`ListHasRoomFor`), as no count past the limit fits a room. A block the system refuses
        // ends the same way through the emitter's `Refused`, as every growth's does
        const string text = "mut xs = List<long>()\nxs.Add(1)\nxs.AddRange([2, 3, 4, 5])\nprint(xs.Count)\n";
        Ran(BuildAndRun(text, Edited(("std/std.kz", "if count + more > 2147483647 {\n        asked = (count + more) * item", "if count + more > 3 {\n        asked = (count + more) * item")), "add-range-limit"), 1, [], "error: allocation-failed (40 bytes)\n");
        Ran(BuildAndRun(text, toolchain.Runtime, "add-range-below-limit"), 0, ["5"], ""); // the positive control
    }

    [Fact]
    public void An_AddRange_asks_for_the_room_twice_the_old_or_of_its_items()
    {
        // X9, M9: `ListReserve` refuses every growth past 64 bytes, so the error names the bytes of the room the growth asked for: twice
        // the room of 4 `long`s where that holds the items (Rust's `grow_amortized`, section 12, assumed), else the count and the items;
        // `xs.AddRange(xs)` grows its own block (`ListReserveWithin`) to the same room as a copy beside another value makes; and past the
        // limit of the largest `int`, lowered to 3, the bytes of the items after it, as the list's own block asks them
        const string four = "mut xs = List<long>()\nxs.Add(1)\nxs.Add(2)\nxs.Add(3)\nxs.Add(4)\n";
        var past64 = Edited(("std/std.kz", "    long bytes = 16 + grown * item\n    if block != null && !shared {", "    long bytes = 16 + grown * item\n    if bytes > 64 {\n        asked = bytes\n        return null\n    }\n\n    if block != null && !shared {"));
        (string Name, string Text, string Bytes, string Count)[] rows =
        [
            ("twice", four + "xs.AddRange([5, 6, 7])\nprint(xs.Count)\n", "80", "7"),
            ("items", "mut xs = List<long>()\nxs.Add(1)\nxs.AddRange([2, 3, 4, 5, 6, 7, 8, 9])\nprint(xs.Count)\n", "88", "9"),
            ("itself", four + "xs.AddRange(xs)\nprint(xs.Count)\n", "80", "8"),
            ("beside-a-copy", four + "ys = xs\nxs.AddRange(xs)\nprint(xs.Count + ys.Count)\n", "80", "12"),
        ];
        foreach (var (name, text, bytes, count) in rows)
        {
            Ran(BuildAndRun(text, past64, $"add-range-room-{name}"), 1, [], $"error: allocation-failed ({bytes} bytes)\n");
            Ran(BuildAndRun(text, toolchain.Runtime, $"add-range-room-{name}-granted"), 0, [count], ""); // the positive control
        }

        const string itself = "mut xs = List<long>()\nxs.Add(1)\nxs.Add(2)\nxs.AddRange(xs)\nprint(xs.Count)\n";
        Ran(BuildAndRun(itself, Edited(("std/std.kz", "if count + more > 2147483647 {\n        asked = (count + more) * item", "if count + more > 3 {\n        asked = (count + more) * item")), "add-range-itself-limit"), 1, [], "error: allocation-failed (32 bytes)\n");
        Ran(BuildAndRun(itself, toolchain.Runtime, "add-range-itself-below-limit"), 0, ["4"], ""); // the positive control
    }

    [Fact]
    public void A_string_appended_to_in_a_loop_moves_its_block_at_a_growth_alone_and_takes_time_near_a_Bytes()
    {
        // X16 (section 12, the owner, 2026-12-11, "Grow in place", recorded on issue 763, comment 7630313591, and then "Both", issue
        // 764, comment 7631531410; Q5 of comment 7666880466): 20,000 appends of 5 bytes to a
        // string no other value holds move its block at its first block and at a growth alone, the room doubled from 5 bytes to 163840, so
        // 16 times at most, where a new string at each append moved it 20,000 times; and the best of 5 runs of that loop takes at most 10
        // times the best of 5 runs of the same appends to a `Bytes`, and 20 ms more, a wide bound of time beside the count of moves, where
        // a new string at each append took 628.7 ms against 1.7 ms (issue 764). An append to a string another value holds makes a block of
        // the text's size, as a copy takes the text alone (Q2 of that comment), so that the append after it grows the block, which moves it
        // on the standard library's allocator, where a block of 262144 bytes or fewer grows into a new one
        const string moves = """
            mut s = ""
            mut moved = 0
            raw {
                mut byte* at = s.Pointer
                for i in 0..<20000 {
                    s = "{s}abcde"
                    if s.Pointer != at {
                        moved = moved + 1
                        at = s.Pointer
                    }
                }
            }

            print(moved)
            print(s.Bytes.Count)
            mut t = "a"
            t = "{t}b"
            t = "{t}c"
            t = "{t}d"
            kept = t
            t = "{t}e"
            raw {
                made = t.Pointer
                t = "{t}f"
                print(t.Pointer == made)
            }

            print(kept)
            """;
        var run = BuildAndRun(moves, toolchain.Runtime, "string-append-moves", "raw");
        Assert.Equal((0, ""), (run.Code, run.Error));
        Assert.Equal(4, run.Output.Count);
        Assert.Equal(["false", "abcd"], run.Output.Skip(2));
        Assert.Equal("100000", run.Output[1]);
        Assert.InRange(int.Parse(run.Output[0], System.Globalization.CultureInfo.InvariantCulture), 1, 16);

        const string time = """
            int Appended(string piece) {
                mut s = ""
                for i in 0..<20000 {
                    s = "{s}{piece}"
                }

                return s.Bytes.Count
            }

            int Added(string piece) {
                mut b = Bytes()
                for i in 0..<20000 {
                    b.AddRange(piece.Bytes)
                }

                return b.Count
            }

            for round in 0..<5 {
                instant a = instant.Now
                appended = Appended("abcde")
                print(a.Elapsed.WholeNanoseconds)
                instant b = instant.Now
                added = Added("abcde")
                print(b.Elapsed.WholeNanoseconds)
                print(appended + added)
            }
            """;
        var timed = BuildAndRun(time, toolchain.Runtime, "string-append-time");
        Assert.Equal((0, ""), (timed.Code, timed.Error));
        Assert.Equal(15, timed.Output.Count);
        var rounds = Enumerable.Range(0, 5).Select(r => timed.Output.Skip(3 * r).Take(3).ToList()).ToList();
        Assert.All(rounds, r => Assert.Equal("200000", r[2]));
        var appending = rounds.Min(r => long.Parse(r[0], System.Globalization.CultureInfo.InvariantCulture));
        var adding = rounds.Min(r => long.Parse(r[1], System.Globalization.CultureInfo.InvariantCulture));
        Assert.True(appending <= 10 * adding + 20_000_000, $"appends {appending} ns, a Bytes {adding} ns");
    }

    [Fact]
    public void An_append_to_a_string_that_grows_its_block_fails_as_a_list_s_growth_fails()
    {
        // X16, M9, T15 (the owner, 2026-12-13, comment 7671177721, Q4 of comment 7666880466, "As a list's growth"): the growth of a
        // string's block at an append is the growth of
        // a list's block, through its one helper. `ListReserve` refusing every growth past 64 bytes, the error names the bytes the
        // allocator was asked for, the 16 of the block's counts among them: twice the room of 31 bytes where that holds the appended
        // bytes, else the count and those bytes; and past the limit of the largest `int`, lowered to 3, the count of the bytes after the
        // append, as a list's own block names the bytes of its items there
        const string start = "mut s = \"abcdefghijklmnopqrstuvwxyz0123\"\ns = \"{s}x\"\n";
        var past64 = Edited(("std/std.kz", "    long bytes = 16 + grown * item\n    if block != null && !shared {", "    long bytes = 16 + grown * item\n    if bytes > 64 {\n        asked = bytes\n        return null\n    }\n\n    if block != null && !shared {"));
        (string Name, string Text, string Bytes, string Count)[] rows =
        [
            ("twice", start + "s = \"{s}y\"\nprint(s.Bytes.Count)\n", "78", "32"),
            ("pieces", start + "tail = \"abcdefghijklmnopqrstuvwxyz0123456789abcd\"\ns = \"{s}{tail}\"\nprint(s.Bytes.Count)\n", "87", "71"),
        ];
        foreach (var (name, text, bytes, count) in rows)
        {
            Ran(BuildAndRun(text, past64, $"string-append-room-{name}"), 1, [], $"error: allocation-failed ({bytes} bytes)\n");
            Ran(BuildAndRun(text, toolchain.Runtime, $"string-append-room-{name}-granted"), 0, [count], ""); // the positive control
        }

        const string limit = "mut s = \"ab\"\ns = \"{s}c\"\ns = \"{s}d\"\nprint(s)\n";
        Ran(BuildAndRun(limit, Edited(("std/std.kz", "if count + more > 2147483647 {\n        asked = (count + more) * item", "if count + more > 3 {\n        asked = (count + more) * item")), "string-append-limit"), 1, [], "error: allocation-failed (4 bytes)\n");
        Ran(BuildAndRun(limit, toolchain.Runtime, "string-append-within-limit"), 0, ["abcd"], ""); // the positive control
    }

    [Fact]
    public void An_AddRange_of_a_list_to_itself_keeps_no_block_it_grew_from()
    {
        // X9, M3: 3000 rounds of a list of 2000 `int`s appended to itself, the block of 8208 bytes it alone holds with the argument grown
        // (`ListReserveWithin`), run in the 16 mebibytes of `Budget`; a block that stayed behind each round, 24 megabytes, would outgrow them
        const string rounds = "mut total = 0\nfor round in 0..<3000 {\n    mut xs = List<int>()\n    for i in 0..<2000 {\n        xs.Add(i)\n    }\n\n    xs.AddRange(xs)\n    total = total + xs.Count\n}\n\nprint(total)\n";
        Ran(BuildAndRun(rounds, Budget(), "add-range-itself-rounds"), 0, ["12000000"], "");

        // the positive control: the block of each round held before the append outgrows the same memory
        var held = BuildAndRun(rounds.Replace("mut total = 0\n", "mut total = 0\nmut all = List<List<int>>()\n", StringComparison.Ordinal).Replace("    xs.AddRange(xs)\n", "    all.Add(xs)\n    xs.AddRange(xs)\n", StringComparison.Ordinal), Budget(), "add-range-itself-rounds-held");
        Assert.Equal(1, held.Code);
        Assert.StartsWith("error: allocation-failed (", held.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void A_growth_the_system_refuses_reports_the_bytes_the_allocator_was_asked_for()
    {
        // the first block of a list of `long`: 16 bytes of counts and room for 4 items, as Rust's `Vec` takes 4 of up to a kibibyte
        const string text = "mut xs = List<long>()\nxs.Add(1)\nprint(xs.Count)\n";
        Ran(BuildAndRun(text, EmitterTests.RuntimeWithoutMemory(Builder.HostTarget!.Value), "list-refused"), 1, [], "error: allocation-failed (48 bytes)\n");
        Ran(BuildAndRun(text, toolchain.Runtime, "list-granted"), 0, ["1"], ""); // the positive control
    }

    [Fact]
    public void A_list_literal_whose_block_the_system_refuses_reports_the_bytes_the_allocator_was_asked_for()
    {
        // M11, M9: the one block of a literal of three `long` items, 16 bytes of counts and room for the three
        const string text = "List<long> xs = [1, 2, 3]\nprint(xs)\n";
        Ran(BuildAndRun(text, EmitterTests.RuntimeWithoutMemory(Builder.HostTarget!.Value), "literal-refused"), 1, [], "error: allocation-failed (40 bytes)\n");
        Ran(BuildAndRun(text, toolchain.Runtime, "literal-granted"), 0, ["[1, 2, 3]"], ""); // the positive control
    }

    [Fact]
    public void A_map_block_the_system_refuses_reports_the_bytes_the_allocator_was_asked_for()
    {
        // the first block of a `Map<long, long>`: 48 bytes of counts and keys, 16 of the control bytes of its 8 slots, padded, and 8
        // entries of a key and a value, 16 bytes each, since a key of one word keeps no hash in its slot (`KeepsHash`, issue 157, item
        // 14: 256 bytes before, with the hash); of a `Map<string, long>` 8 entries of a hash, a key and a value, 32 bytes each, since a
        // string's hash reads its bytes
        const string text = "mut m = Map<long, long>()\nm[1] = 1\nprint(m[1] ?? 0)\n";
        Ran(BuildAndRun(text, EmitterTests.RuntimeWithoutMemory(Builder.HostTarget!.Value), "map-refused"), 1, [], "error: allocation-failed (192 bytes)\n");
        Ran(BuildAndRun(text, toolchain.Runtime, "map-granted"), 0, ["1"], ""); // the positive control
        const string strings = "mut m = Map<string, long>()\nm[\"a\"] = 1\nprint(m[\"a\"] ?? 0)\n";
        Ran(BuildAndRun(strings, EmitterTests.RuntimeWithoutMemory(Builder.HostTarget!.Value), "map-string-refused"), 1, [], "error: allocation-failed (320 bytes)\n");
        Ran(BuildAndRun(strings, toolchain.Runtime, "map-string-granted"), 0, ["1"], "");
    }

    [Fact]
    public void A_first_map_on_a_system_that_gives_no_randomness_ends_the_program_with_random_failed()
    {
        // M9 (the owner, 2026-10-30, "End with an error, as Rust"): the target's `Random` reports that it filled no bytes, as a
        // Linux whose `getrandom` and `/dev/urandom` both fail or a Windows without `ProcessPrng` would, and the first map ends the program before its block
        var refused = Edited((TargetFile, "pub bool Random(byte* bytes, long count) {", """
            pub bool Random(byte* bytes, long count) {
                return false
            }

            bool Given(byte* bytes, long count) {
            """));
        const string text = "mut m = Map<long, long>()\nm[1] = 1\nprint(m[1] ?? 0)\n";
        Ran(BuildAndRun(text, refused, "map-no-random"), 1, [], "error: random-failed\n");
        Ran(BuildAndRun(text, toolchain.Runtime, "map-random"), 0, ["1"], ""); // the positive control
        Ran(BuildAndRun("print(1)\n", refused, "no-map-no-random"), 0, ["1"], ""); // a program without a map asks for no randomness
    }

    [Fact]
    public void On_linux_a_first_map_where_the_system_refuses_getrandom_takes_its_keys_from_dev_urandom()
    {
        if (!OperatingSystem.IsLinux())
        {
            return; // Windows' `Random` calls `ProcessPrng` alone, with no file to fall back to
        }

        // M9 (the owner, 2026-10-30, "Rust's full path"): each `getrandom` of the runtime is a system call of a number the kernel does
        // not have, 100000, which it refuses with ENOSYS (seen on x86_64), as a kernel before 3.17 refuses `getrandom`; the keys come
        // from `/dev/urandom`; the runtime declares `syscall` for the lock of a file's reader (S16)
        (string Path, string Old, string New)[] enosys =
        [
            (TargetFile, "getrandom(bytes, count, 4)", "syscall(100000, bytes, count, 4)"),
            (TargetFile, "getrandom(bytes, count, 1)", "syscall(100000, bytes, count, 1)"),
        ];
        const string text = "mut m = Map<long, long>()\nm[1] = 1\nprint(m[1] ?? 0)\n";
        Ran(BuildAndRun(text, Edited(enosys), "map-urandom"), 0, ["1"], "");

        // the control: the same runtime with a file that is not there in the place of `/dev/urandom` ends where Rust panics
        Ran(BuildAndRun(text, Edited([.. enosys, (TargetFile, @"""/dev/urandom\0""", @"""/dev/no-urandom\0""")]), "map-no-urandom"), 1, [], "error: random-failed\n");
    }

    [Fact]
    public void A_map_finds_each_key_it_holds_and_no_other_through_its_growth()
    {
        // 20000 entries grow the block from 8 slots to 32768, through groups of 8 control bytes and probes past full groups; half the
        // keys asked for are missing, and each probe for one ends at a group with a slot without an entry
        const string text = "mut m = Map<int, int>()\nfor i in 0..<20000 {\n    m[i * 2] = i\n}\nmut long found = 0\nmut missing = 0\nfor i in 0..<40000 {\n    v = m[i] ?? -1\n    if v < 0 {\n        missing = missing + 1\n    } else {\n        found = found + long(v)\n    }\n}\nprint(found)\nprint(missing)\n";
        Ran(BuildAndRun(text, toolchain.Runtime, "map-many"), 0, ["199990000", "20000"], "");
        Ran(BuildAndRun(text, Fenced, "map-many-fenced"), 0, ["199990000", "20000"], "");
    }

    [Fact]
    public void A_slot_holds_an_entry_by_its_control_byte_not_by_the_bytes_a_block_held_before()
    {
        // a new block's slots are as the allocator gave them, as hashbrown leaves its buckets: the second map takes the block the
        // first gave back, whose slots still hold its five entries, and holds the one entry written into it
        const string text = "void Fill() {\n    mut m = Map<int, int>()\n    for i in 0..<5 {\n        m[i] = i + 10\n    }\n}\n\nFill()\nmut n = Map<int, int>()\nn[7] = 1\nprint(n)\nprint(n[3] ?? -1)\n";
        Ran(BuildAndRun(text, toolchain.Runtime, "map-used-block"), 0, ["[7: 1]", "-1"], "");

        // the positive control: a new block that keeps the control bytes the first map left in it holds the first map's entries too
        var stale = BuildAndRun(text, Edited(("std/std.kz", "                p[48 + i] = 255\n", "")), "map-used-block-stale");
        Assert.False(stale.Output.SequenceEqual(["[7: 1]", "-1"]), string.Join(" | ", stale.Output));
    }

    [Fact]
    public void SipHash_1_3_gives_the_vectors_of_the_reference()
    {
        // M9 (section 4): the hash Rust's `HashMap` takes by default, which a map moves onto past the bound: the two vectors under keys of 0
        // are CPython's `siphash13` of the same bytes, the third is under the reference implementation's keys, from the same code in
        // Python, which gives the reference's SipHash-2-4 vectors with two and four rounds
        const string start = "pub void Start(int count, byte* values) {\n    sys.Start(count, values)\n";
        const string hash = "    byte* p = Allocate(15)\n    raw {\n        p[0] = 97\n        p[1] = 98\n        p[2] = 99\n    }\n    WriteNumber(std.SipHash13(0, 0, p, 3))\n    WriteError(\"\\n\")\n    raw {\n        for i in 0..<15 {\n            p[i] = byte(i)\n        }\n    }\n    WriteNumber(std.SipHash13(0, 0, p, 15))\n    WriteError(\"\\n\")\n    WriteNumber(std.SipHash13(506097522914230528UL, 1084818905618843912UL, p, 15))\n    WriteError(\"\\n\")\n";
        var runtime = Edited(("std/std.kz", "\nulong SipHash13(", "\npub ulong SipHash13("), ("runtime/common/runtime.kz", start, start + hash));
        Ran(BuildAndRun("print(1)\n", runtime, "map-siphash"), 0, ["1"], "13851880170939887858\n17514137373579004394\n15213397504630561110\n");
    }

    [Fact]
    public void A_key_has_the_fast_hash_of_foldhash_s_fixed_state_and_a_map_prints_one_order_in_every_run()
    {
        // section 4 (the owner, 2026-11-01, "Switch, as .NET"; the pick assumed there): foldhash 0.2.0's `fast::FixedState`, its folded
        // multiply in the crate's form for a target without a product of 128 bits. The values are the crate's own: its source at the tag
        // v0.2.0, built with that form forced, `write` of the bytes (i * 37 + 200) % 256 of each count and then `finish`, through each of
        // its paths, 0 to 3 bytes, 4 to 7, 8 to 16, two lanes past 16, four past 128 and six past 256; and `write_u64` of 0 to 5 words
        // and then `finish`, the sponge folded into the accumulator at the third and the fifth. The fourth word, 0, goes into the
        // sponge's high word, which held 0, so that four words hash as the first three, in the crate as here.
        int[] counts = [.. Enumerable.Range(0, 25), 31, 32, 33, 63, 64, 65, 95, 96, 97, 127, 128, 129, 200, 256, 257, 300];
        ulong[] bytes =
        [
            18381908264018682402UL, 10313515915333765677UL, 1929429560286372662UL, 3654902873879048536UL, 13737300313343162903UL,
            14615724446555654224UL, 6818008286726094372UL, 4015009889731994202UL, 16611864332146022195UL, 8677002230768383255UL,
            14855835650959486829UL, 13318177731941119817UL, 2137668317467798322UL, 1268008852833601159UL, 15454146103877839619UL,
            14084194896136060238UL, 1034229071626006353UL, 12363388824720602842UL, 4844350055151983448UL, 11438981068341899001UL,
            14547473599202013301UL, 4048246751756763233UL, 15937682811256106777UL, 14157417799970833427UL, 14295417949404985957UL,
            9179077512255625425UL, 509270408215261943UL, 5655969144459170779UL, 7590674684585511704UL, 12808656483676525743UL,
            8708528239955626882UL, 2991818355018454276UL, 5076192079195121934UL, 1748880783929899074UL, 2769889656097390526UL,
            502028113298308887UL, 5898250822708355634UL, 14916995925869765630UL, 8332800458142957887UL, 16664090395458995668UL,
            18242600445215221827UL,
        ];
        ulong[] words = [1UL, 18446744073709551615UL, 81985529216486895UL, 0UL, 42UL];
        ulong[] wordHashes =
        [
            589684135938649225UL, 11635162890515786560UL, 16422133183253862721UL, 10749504763468978905UL, 10749504763468978905UL,
            2957822281828288061UL,
        ];
        const string start = "pub void Start(int count, byte* values) {\n    sys.Start(count, values)\n";
        var hash = new StringBuilder("    byte* p = Allocate(300)\n    byte* b = Allocate(48)\n    byte* s = Allocate(40)\n    raw {\n        for i in 0..<300 {\n            p[i] = byte((i * 37 + 200) % 256)\n        }\n\n        for i in 0..<48 {\n            b[i] = 0\n        }\n    }\n");
        foreach (var n in counts)
        {
            hash.Append(CultureInfo.InvariantCulture, $"    WriteNumber(std.FoldHash(p, {n}))\n    WriteError(\"\\n\")\n");
        }

        // a block whose byte 36 is 0, a map's on the fast hash
        hash.Append("    std.HashStart(b, s)\n    WriteNumber(std.HashEnd(s))\n    WriteError(\"\\n\")\n");
        foreach (var word in words)
        {
            hash.Append(CultureInfo.InvariantCulture, $"    std.HashWord(s, {word}UL)\n    WriteNumber(std.HashEnd(s))\n    WriteError(\"\\n\")\n");
        }

        var runtime = Edited(("std/std.kz", "\nulong FoldHash(", "\npub ulong FoldHash("), ("runtime/common/runtime.kz", start, start + hash));
        var expected = string.Concat(bytes.Concat(wordHashes).Select(h => $"{h}\n"));
        Ran(BuildAndRun("print(1)\n", runtime, "map-fast-hash"), 0, ["1"], expected);

        // with no keys of the system's in the hash, two runs of one program print a map's 20 entries in one order (M10)
        var (first, second) = RunTwice("mut m = Map<int, int>()\nfor i in 0..<20 {\n    m[i] = i\n}\nprint(m)\n", toolchain.Runtime, "map-order");
        Assert.Equal(first, second);
        Assert.Equal(Enumerable.Range(0, 20).Select(i => $"{i}: {i}").Order(), Assert.Single(first).Trim('[', ']').Split(", ").Order());
    }

    [Fact]
    public void A_map_whose_insert_passes_more_than_512_slots_moves_onto_SipHash_1_3_and_keeps_every_entry()
    {
        // section 4 (the owner, 2026-11-01, "Switch, as .NET"; the bound assumed there): keys whose fast hash starts their probe at the
        // first group of every block of up to 1024 slots. In the block of 1024 slots that 449 to 896 entries take, the k-th of them passes
        // the full groups of the k - 1 before it: the 520th passes 64 groups, 512 slots, and stays on the fast hash, so that two runs
        // print one order; the 521st passes 65 and moves the map onto SipHash-1-3 under the keys the system gives each process, so that
        // two runs print two orders, and the map gives every entry, before the move and after it. 1000 keys more after the 521 grow the
        // switched map from 1024 slots to 2048, which stays on SipHash-1-3.
        var keys = SameGroupKeys(521);
        Assert.Equal(521, keys.Count); // the floor: the keys the cases take
        var grown = keys.Concat(Enumerable.Range(1000000, 1000).Select(k => (long)k)).ToList();
        foreach (var (name, set) in new[] { ("520", keys.Take(520).ToList()), ("521", keys), ("grown", grown) })
        {
            var (first, second) = RunTwice(Filled("int", set.Select(k => k.ToString(CultureInfo.InvariantCulture))), toolchain.Runtime, $"map-switch-{name}");
            Assert.Equal($"{set.Count} {set.Count} -1", string.Join(" ", first.Take(3)));
            Assert.Equal(set.Select((k, i) => $"{k}: {i}").Order(), first[3].Trim('[', ']').Split(", ").Order());
            if (name == "520")
            {
                Assert.Equal(first, second);
            }
            else
            {
                Assert.NotEqual(first, second);
            }
        }

        // the positive control: the same 1521 keys under a bound no insert passes, with no lookup that rehashes, stay on the fast hash, one
        // order in two runs, every entry
        var held = RunTwice(Filled("int", grown.Select(k => k.ToString(CultureInfo.InvariantCulture))), Edited(NoBound, NoLookupRehash), "map-switch-none");
        Assert.Equal(held.First, held.Second);
        Assert.Equal("1521 1521 -1", string.Join(" ", held.First.Take(3)));

        // a switch moves its own map alone (section 4, assumed there): a map of 20 keys made before the switched one and one made after
        // it print one order in two runs, while the switched map prints two; and a write to a map value that shares the switched map's
        // block copies the block with its hash (M3), so that the copy finds every entry and the map it was copied from keeps its count
        var alone = RunTwice(
            "mut before = Map<int, int>()\nfor i in 0..<20 {\n    before[i] = i\n}\n" +
            Filled("int", keys.Select(k => k.ToString(CultureInfo.InvariantCulture))) +
            "mut after = Map<int, int>()\nfor i in 0..<20 {\n    after[i] = i\n}\nmut twin = m\ntwin[-5] = -5\nmut kept = 0\n" +
            "for i in 0..<keys.Count {\n    w = twin[keys[i]] ?? -1\n    if w == i {\n        kept = kept + 1\n    }\n}\n" +
            "print(kept)\nprint(twin.Count)\nprint(m.Count)\nprint(before)\nprint(after)\n",
            toolchain.Runtime,
            "map-switch-alone");
        Assert.Equal(9, alone.First.Count);
        Assert.Equal("521 521 -1", string.Join(" ", alone.First.Take(3)));
        Assert.NotEqual(alone.First[3], alone.Second[3]);
        Assert.Equal("521 522 521", string.Join(" ", alone.First.Skip(4).Take(3)));
        Assert.Equal(alone.First.Skip(7), alone.Second.Skip(7));
        Assert.All(alone.First.Skip(7), line => Assert.Equal(Enumerable.Range(0, 20).Select(i => $"{i}: {i}").Order(), line.Trim('[', ']').Split(", ").Order()));

        // an insert into the slot of a removed entry counts the walk its lookup of the key pays (section 4, assumed there, as .NET counts
        // the chain its insert walks): 512 and 520 of the keys, one of them removed, which leaves the slot of a removed entry in a group
        // with no slot of 255, and then the next key added, which takes that slot. Its lookup passes 64 groups, 512 slots, of the first
        // map, which stays on the fast hash, and 65, 520 slots, of the second, which moves onto SipHash-1-3; each gives every entry
        foreach (var count in new[] { 512, 520 })
        {
            var (first, second) = RunTwice(Removed(keys.Take(count + 1)), toolchain.Runtime, $"map-switch-removed-{count}");
            Assert.Equal($"{count} {count} 0", string.Join(" ", first.Take(3)));
            Assert.Equal(keys.Skip(1).Take(count).Select((k, i) => $"{k}: {i + 1}").Order(), first[3].Trim('[', ']').Split(", ").Order());
            if (count == 512)
            {
                Assert.Equal(first, second);
            }
            else
            {
                Assert.NotEqual(first, second);
            }
        }

        // keys of 8 bytes hash as the word of their bytes: strings, whose blocks the move carries into the new block without a count
        // more or less, under the allocator that makes every freed block inaccessible
        var strings = SameGroupKeys(600, k => $"k{k:D7}");
        Assert.Equal(600, strings.Count); // the floor: the keys the case takes
        var fenced = RunTwice(Filled("string", strings.Select(s => $"\"{s}\"")), Fenced, "map-switch-strings-fenced");
        Assert.Equal("600 600 -1", string.Join(" ", fenced.First.Take(3)));
        Assert.NotEqual(fenced.First, fenced.Second);
    }

    [Fact]
    public void A_map_whose_read_passes_more_than_512_slots_rehashes_in_place_onto_SipHash_1_3_and_keeps_every_entry()
    {
        // section 4 (the owner, 2026-11-02, "lookups count too"; the bound assumed there): 520 keys whose fast hash starts their probe
        // at the first group fill 65 groups of a block of 1024 slots, and the 520th insert passes 64, 512 slots, so the map stays on
        // the fast hash and two runs print one order. A read of a 521st such key, which the map does not hold, passes all 65 groups,
        // 520 slots, and rehashes the block in place onto SipHash-1-3 under the keys the system gives each process, so that two runs
        // print two orders after it; the map gives every entry after the read, and 1000 keys more grow it, the slots entries can take
        // counted again from its capacity
        var keys = SameGroupKeys(521);
        Assert.Equal(521, keys.Count); // the floor: the keys the cases take
        var held = keys.Take(520).ToList();
        var absent = keys[520].ToString(CultureInfo.InvariantCulture);
        var (first, second) = RunTwice(ReadPast(held, absent, []), toolchain.Runtime, "map-read-past");
        Assert.Equal(first[0], second[0]);
        Assert.Equal("-1", first[1]);
        Assert.NotEqual(first[2], second[2]);
        Assert.Equal(held.Select((k, i) => $"{k}: {i}").Order(), first[2].Trim('[', ']').Split(", ").Order());
        Assert.Equal(["520", "520", "1000", "1520", "0"], first.Skip(3));

        // removed entries first: their slots, of 128 in groups with no slot of 255, do not end the read's probe, which passes the 65
        // groups as before; after the rehash the map gives every entry left, and 1000 keys more grow it
        var removed = Enumerable.Range(100, 10).ToList();
        var (gone, goneAgain) = RunTwice(ReadPast(held, absent, removed), toolchain.Runtime, "map-read-past-removed");
        Assert.Equal(gone[0], goneAgain[0]); // the removals rehashed nothing: the read did
        Assert.Equal("-1", gone[1]);
        Assert.NotEqual(gone[2], goneAgain[2]);
        Assert.Equal(held.Select((k, i) => (k, i)).Where(e => !removed.Contains(e.i)).Select(e => $"{e.k}: {e.i}").Order(), gone[2].Trim('[', ']').Split(", ").Order());
        Assert.Equal(["510", "510", "1000", "1510", "1045"], gone.Skip(3));

        // the slots entries can take after the rehash, counted again from the capacity: 896 of the block's 1024 slots less its 510
        // entries, 386, the removed entries' 10 among them. Under an allocator that refuses a block of more than 16384 bytes, which
        // the block of 2048 slots a growth takes is, 386 keys more fill the block of 1024 and the 387th grows it
        var room = Edited(("std/std.kz", "pub byte* Allocate(long size) {\n    mut byte* p = null\n", "pub byte* Allocate(long size) {\n    if size > 16384 {\n        return null\n    }\n\n    mut byte* p = null\n"));
        Ran(BuildAndRun(Refilled(held, absent, removed, 386), room, "map-read-past-room"), 0, ["-1", "896", "1045"], "");
        var over = BuildAndRun(Refilled(held, absent, removed, 387), room, "map-read-past-room-over");
        Assert.StartsWith("error: allocation-failed (", over.Error, StringComparison.Ordinal);

        // the positive control: the same program with no lookup that rehashes stays on the fast hash, one order in two runs
        var still = RunTwice(ReadPast(held, absent, []), Edited(NoLookupRehash), "map-read-past-none");
        Assert.Equal(still.First, still.Second);
        Assert.Equal(["520", "520", "1000", "1520", "0"], still.First.Skip(3));

        // the rehash moves the entries within the block with nothing allocated, as hashbrown's `rehash_in_place` moves them: under an
        // allocator that refuses every block of 8192 bytes or more after the first, which the block of 1024 slots is, the read rehashes
        // the block and the map gives every entry. The positive control: under the same allocator, 400 keys more grow the block, and the
        // block of 2048 slots the growth asks for is refused
        var oneBlock = Edited(("std/std.kz", "pub byte* Allocate(long size) {\n    mut byte* p = null\n", "thread static mut long largeAsked = 0\n\npub byte* Allocate(long size) {\n    if size >= 8192 {\n        mut long seen = 0\n        raw {\n            largeAsked = largeAsked + 1\n            seen = largeAsked\n        }\n\n        if seen > 1 {\n            return null\n        }\n    }\n\n    mut byte* p = null\n"));
        Ran(BuildAndRun(InPlace(held, absent, 0), oneBlock, "map-read-past-in-place"), 0, ["-1", "520", "520"], "");
        var grownPast = BuildAndRun(InPlace(held, absent, 400), oneBlock, "map-read-past-in-place-grown");
        Assert.StartsWith("error: allocation-failed (", grownPast.Error, StringComparison.Ordinal);

        // `ContainsKey` looks its key up as a read does (section 4, the owner, 2026-11-02, "lookups count too"): its lookup of the 521st
        // key passes the 65 groups and rehashes the block, so that two runs print one order before it and two after it, and the map
        // gives every entry. The positive control: with no lookup that rehashes, two runs print one order after it as well
        var contains = $"List<int> keys = [{string.Join(", ", held.Select(k => k.ToString(CultureInfo.InvariantCulture)))}]\nmut m = Map<int, int>()\n" +
            "for i in 0..<keys.Count {\n    m[keys[i]] = i\n}\nprint(m)\n" + $"print(m.ContainsKey({absent}))\n" + "print(m)\n";
        var (asked, askedAgain) = RunTwice(contains, toolchain.Runtime, "map-contains-past");
        Assert.Equal(asked[0], askedAgain[0]);
        Assert.Equal("false", asked[1]);
        Assert.NotEqual(asked[2], askedAgain[2]);
        Assert.Equal(held.Select((k, i) => $"{k}: {i}").Order(), asked[2].Trim('[', ']').Split(", ").Order());
        var unasked = RunTwice(contains, Edited(NoLookupRehash), "map-contains-past-none");
        Assert.Equal(unasked.First, unasked.Second);
        Assert.Equal("false", unasked.First[1]);

        // keys of 8 bytes hash as the word of their bytes: strings, whose blocks the rehash moves within the block without a count
        // more or less, under the allocator that makes every freed block inaccessible
        var strings = SameGroupKeys(521, k => $"k{k:D7}");
        Assert.Equal(521, strings.Count); // the floor: the keys the case takes
        var text = $"List<string> keys = [{string.Join(", ", strings.Take(520).Select(k => $"\"{k}\""))}]\nmut m = Map<string, int>()\n" +
            "for i in 0..<keys.Count {\n    m[keys[i]] = i\n}\n" + $"print(m)\nprint(m[\"{strings[520]}\"] ?? -1)\nprint(m)\n" +
            "mut found = 0\nfor i in 0..<keys.Count {\n    v = m[keys[i]] ?? -1\n    if v == i {\n        found = found + 1\n    }\n}\nprint(found)\n";
        var fenced = RunTwice(text, Fenced, "map-read-past-strings-fenced");
        Assert.Equal(fenced.First[0], fenced.Second[0]);
        Assert.Equal("-1", fenced.First[1]);
        Assert.NotEqual(fenced.First[2], fenced.Second[2]);
        Assert.Equal("520", fenced.First[3]);

        // a key of one word keeps no hash in its slot, so that the rehash takes each entry's hash from its key: an entry of an `int` and
        // a `data` value of two `int`s takes 12 bytes, which change places byte by byte; after the read every key is found with its
        // value, the walk sums them, and two runs walk the map in two orders
        var wide = $"data D(int A, int B)\n\nList<int> keys = [{string.Join(", ", held.Select(k => k.ToString(CultureInfo.InvariantCulture)))}]\n" +
            "mut m = Map<int, D>()\nfor i in 0..<keys.Count {\n    m[keys[i]] = D(i, i * 2)\n}\n" + $"gone = m[{absent}] ?? D(-1, -1)\nprint(gone.A)\n" +
            "mut found = 0\nfor i in 0..<keys.Count {\n    d = m[keys[i]] ?? D(-1, -1)\n    if d.A == i && d.B == i * 2 {\n        found = found + 1\n    }\n}\nprint(found)\n" +
            "mut sum = 0\nmut long order = 0\nfor k, v in m {\n    sum = sum + v.B - v.A\n    order = (order * 31 + k) % 1000000007\n}\nprint(sum)\nprint(order)\n";
        var (one, two) = RunTwice(wide, toolchain.Runtime, "map-read-past-wide");
        Assert.Equal(["-1", "520", "134940"], one.Take(3));
        Assert.NotEqual(one[3], two[3]);
    }

    [Fact]
    public void A_read_inside_a_loop_over_the_map_rehashes_no_block_the_loop_holds()
    {
        // section 4 (the owner, 2026-11-03): a loop over a map walks its block's slots by their index, so a read past the bound inside
        // it leaves the block on the fast hash, and the loop gives every entry once: 520 entries, their values' sum. The loop's end, a
        // `return` inside a loop and a `break` each let go of the loop's hold, so that the read after them, outside every loop,
        // rehashes the block: two runs print one order before it and two after it. A write inside the loop to a map value that shares
        // the block copies it (M3), and no loop holds the copy, which a read past the bound rehashes. A loop over a map with no block
        // yet counts nothing. The program runs under the allocator that makes every freed block inaccessible.
        var keys = SameGroupKeys(521);
        Assert.Equal(521, keys.Count); // the floor: the keys the case takes
        var absent = keys[520].ToString(CultureInfo.InvariantCulture);
        var text = $"List<int> keys = [{string.Join(", ", keys.Take(520).Select(k => k.ToString(CultureInfo.InvariantCulture)))}]\nmut m = Map<int, int>()\n" +
            "for i in 0..<keys.Count {\n    m[keys[i]] = i\n}\nmut seen = 0\nmut sum = 0\nfor k, v in m {\n" +
            $"    x = m[{absent}] ?? -1\n    seen = seen + 1\n    sum = sum + v + x + 1\n}}\nprint(seen)\nprint(sum)\nprint(m)\n" +
            "print(First(m))\nmut broke = 0\nfor k, v in m {\n    broke = broke + 1\n    break\n}\nprint(broke)\n" +
            $"mut twin = m\nfor k, v in m {{\n    twin[-7] = -7\n}}\nprint(twin[{absent}] ?? -1)\nprint(twin)\nprint(twin.Count)\n" +
            $"print(m[{absent}] ?? -1)\nprint(m)\nmut none = Map<int, int>()\nfor k, v in none {{\n    print(k)\n}}\nprint(none.Count)\n\nint First(Map<int, int> fm) {{\n    for k, v in fm {{\n        return v\n    }}\n\n    return -1\n}}\n";
        var (first, second) = RunTwice(text, Fenced, "map-read-in-loop-fenced");
        Assert.Equal(["520", "134940"], first.Take(2));
        Assert.Equal(first.Take(4), second.Take(4));
        Assert.Equal(11, first.Count);
        Assert.Equal("1", first[4]);
        Assert.Equal(["-1", "521", "-1"], new[] { first[5], first[7], first[8] });
        Assert.NotEqual(first[6], second[6]);
        Assert.Equal(keys.Take(520).Select((k, i) => $"{k}: {i}").Append("-7: -7").Order(), first[6].Trim('[', ']').Split(", ").Order());
        Assert.NotEqual(first[9], second[9]);
        Assert.Equal(keys.Take(520).Select((k, i) => $"{k}: {i}").Order(), first[9].Trim('[', ']').Split(", ").Order());
        Assert.Equal("0", first[10]); // the loop over the map with no block
    }

    [Fact]
    public void A_read_inside_the_text_of_a_map_rehashes_no_block_the_text_walks()
    {
        // section 4 (the answer of 2026-11-03 read for the text of a map, assumed there): the text of a map walks its block's slots by
        // their index, as a loop over it does, and a class's `Text()` runs inside the walk for each value, so a read past the bound that
        // the `Text()` makes, through a weak reference to the holder of the map, leaves the block on the fast hash, and the text gives
        // every entry one time: 520 entries. The text lets go of its hold at its end, so that the read after it, outside every walk,
        // rehashes the block: two runs print one text before it and two after it. The program runs under the allocator that makes every
        // freed block inaccessible.
        var keys = SameGroupKeys(521);
        Assert.Equal(521, keys.Count); // the floor: the keys the case takes
        var held = keys.Take(520).ToList();
        var absent = keys[520].ToString(CultureInfo.InvariantCulture);
        var text = "class Holder(mut Map<int, Node> M)\n\nclass Node(int I, int Far, weak Holder? Back) {\n    pub string Text() {\n" +
            "        back = Back\n        if back == null {\n            return \"{I}\"\n        }\n\n        x = back.M[Far]\n        if x == null {\n" +
            "            return \"{I}\"\n        }\n\n        return \"{I}!\"\n    }\n}\n\n" +
            $"List<int> keys = [{string.Join(", ", held.Select(k => k.ToString(CultureInfo.InvariantCulture)))}]\n" +
            "h = Holder(Map<int, Node>())\nfor i in 0..<keys.Count {\n" + $"    h.M[keys[i]] = Node(i, {absent}, h)\n" + "}\n\nprint(h.M)\n" +
            $"gone = h.M[{absent}]\n" + "print(gone == null)\nprint(h.M)\n";
        var (first, second) = RunTwice(text, Fenced, "map-read-in-text-fenced");
        Assert.Equal(3, first.Count);
        Assert.Equal(first[0], second[0]);
        Assert.Equal(held.Select((k, i) => $"{k}: {i}").Order(), first[0].Trim('[', ']').Split(", ").Order());
        Assert.Equal("true", first[1]);
        Assert.NotEqual(first[2], second[2]);
        Assert.Equal(held.Select((k, i) => $"{k}: {i}").Order(), first[2].Trim('[', ']').Split(", ").Order());
    }

    [Fact]
    public void A_loop_over_a_map_that_a_case_propagates_out_of_lets_go_of_the_block()
    {
        // section 4 (the owner, 2026-11-03): a loop over a map lets go of its hold where a case propagates out of its body, as at its
        // end, a `break` and a `return`: the loop of `Scan` propagates `NotFound` out of its first turn, so that the read past the bound
        // after it, outside every loop, rehashes the block, and two runs print one order before it and two after it; the map gives every
        // entry and takes one more. The program runs under the allocator that makes every freed block inaccessible.
        var keys = SameGroupKeys(521);
        Assert.Equal(521, keys.Count); // the floor: the keys the case takes
        var held = keys.Take(520).ToList();
        var absent = keys[520].ToString(CultureInfo.InvariantCulture);
        var text = "data NotFound\n\nint | NotFound Find(int id) {\n    if id < 0 {\n        return NotFound\n    }\n\n    return id\n}\n\n" +
            "int | NotFound Scan(Map<int, int> sm) {\n    mut total = 0\n    for k, v in sm {\n        x = Find(-1)\n        total = total + x\n    }\n\n    return total\n}\n\n" +
            $"List<int> keys = [{string.Join(", ", held.Select(k => k.ToString(CultureInfo.InvariantCulture)))}]\nmut m = Map<int, int>()\n" +
            "for i in 0..<keys.Count {\n    m[keys[i]] = i\n}\nprint(m)\nmatch Scan(m) {\n    int t => print(t)\n    NotFound => print(\"not found\")\n}\n" +
            $"print(m[{absent}] ?? -1)\nprint(m)\nm[{absent}] = 5\nprint(m.Count)\n";
        var (first, second) = RunTwice(text, Fenced, "map-loop-propagated-fenced");
        Assert.Equal(5, first.Count);
        Assert.Equal(first[0], second[0]);
        Assert.Equal(["not found", "-1"], first.Skip(1).Take(2));
        Assert.NotEqual(first[3], second[3]);
        Assert.Equal(held.Select((k, i) => $"{k}: {i}").Order(), first[3].Trim('[', ']').Split(", ").Order());
        Assert.Equal("521", first[4]);

        // the positive control: with the loop's count never lowered, the same read rehashes nothing, one order in two runs
        (string Path, string Old, string New) kept = ("std/std.kz", "            *Ptr<int>(block + 44) = *Ptr<int>(block + 44) + change", "            *Ptr<int>(block + 44) = 1");
        var (still, stillAgain) = RunTwice(text, Edited([.. Fence, kept]), "map-loop-propagated-kept");
        Assert.Equal(5, still.Count);
        Assert.Equal(still[3], stillAgain[3]);
    }

    [Fact]
    public void A_write_inside_the_text_of_a_map_copies_the_block_the_text_walks()
    {
        // section 4 with K2: the text of a map walks a value that holds the block with a count of its own besides the map a write
        // reaches, a read of a field taking one (K2), so a write that a class's `Text()` makes inside the text, through a weak reference
        // to the holder of the map, finds the block shared and copies it first (M3), 2000 keys that grow the copy, and the text walks
        // the block it holds: its 520 entries, then the map's 2520. The text of the field, of a local copy and of a parameter, under the
        // allocator that makes every freed block inaccessible
        const string Classes = "class Holder(mut Map<int, Node> M, mut int Done)\n\nclass Node(int I, weak Holder? Back) {\n    pub string Text() {\n" +
            "        back = Back\n        if back == null {\n            return \"{I}\"\n        }\n\n        Holder held = back\n" +
            "        if held.Done == 0 {\n            held.Done = 1\n            for j in 0..<2000 {\n                held.M[3000000 + j] = Node(-1, null)\n            }\n        }\n\n" +
            "        return \"{I}\"\n    }\n}\n\n";
        const string Fill = "h = Holder(Map<int, Node>(), 0)\nfor i in 0..<520 {\n    h.M[i * 7 + 1] = Node(i, h)\n}\n\nprint(h.M.Count)\n";
        var forms = new (string Name, string Functions, string Use)[]
        {
            ("field", "", "print(h.M)\n"),
            ("local-copy", "", "m2 = h.M\nprint(m2)\n"),
            ("parameter", "void Show(Map<int, Node> m) {\n    print(m)\n}\n\n", "Show(h.M)\n"),
        };
        foreach (var (name, functions, use) in forms)
        {
            var run = BuildAndRun(Classes + functions + Fill + use + "print(h.M.Count)\n", Fenced, $"map-write-in-text-{name}-fenced");
            Assert.True(run.Code == 0, $"{name}: exit {run.Code}, {run.Error}");
            Assert.Equal(3, run.Output.Count);
            Assert.Equal(["520", "2520"], new[] { run.Output[0], run.Output[2] });
            Assert.Equal(Enumerable.Range(0, 520).Select(i => $"{i * 7 + 1}: {i}").Order(), run.Output[1].Trim('[', ']').Split(", ").Order());
        }

        // the positive control: a write that never finds a block shared grows the block in place under the walk, which the fence ends
        (string Path, string Old, string New) never = ("std/std.kz", "pub bool MapShared(byte* block) {\n    return ListShared(block)\n}", "pub bool MapShared(byte* block) {\n    return false\n}");
        var bad = BuildAndRun(Classes + Fill + "print(h.M)\nprint(h.M.Count)\n", Edited([.. Fence, never]), "map-write-in-text-never-shared");
        Assert.NotEqual(0, bad.Code);
        Assert.Equal(["520"], bad.Output);
    }

    /// <summary>The lookup's rehash turned off, which leaves every map that no insert moved on the fast hash.</summary>
    private static readonly (string Path, string Old, string New) NoLookupRehash = ("std/std.kz", "        if *Ptr<int>(block + 36) == 0 && ", "        if false && ");

    /// <summary>
    /// A program that puts each of <paramref name="keys"/> into a map with its index as its value, removes the keys at the indexes
    /// <paramref name="removed"/>, prints the map, reads the key <paramref name="absent"/>, which it does not hold, prints what the read
    /// gave and the map, then how many of the keys the map gives back with their index and its count, then puts 1000 keys more in and
    /// prints how many of those it gives back, its count and the sum of the values the removals gave.
    /// </summary>
    private static string ReadPast(IEnumerable<long> keys, string absent, IEnumerable<int> removed) =>
        $"List<int> keys = [{string.Join(", ", keys.Select(k => k.ToString(CultureInfo.InvariantCulture)))}]\nList<int> removed = [{string.Join(", ", removed)}]\n" +
        "mut m = Map<int, int>()\nfor i in 0..<keys.Count {\n    m[keys[i]] = i\n}\nmut taken = 0\nfor i in 0..<removed.Count {\n    t = m.Remove(keys[removed[i]]) ?? -1\n    taken = taken + t\n}\n" +
        $"print(m)\nprint(m[{absent}] ?? -1)\nprint(m)\n" +
        "mut found = 0\nfor i in 0..<keys.Count {\n    v = m[keys[i]] ?? -1\n    if v == i {\n        found = found + 1\n    }\n}\nprint(found)\nprint(m.Count)\n" +
        "for i in 1000000..<1001000 {\n    m[i] = i\n}\nmut more = 0\nfor i in 1000000..<1001000 {\n    w = m[i] ?? -1\n    if w == i {\n        more = more + 1\n    }\n}\nprint(more)\nprint(m.Count)\nprint(taken)\n";

    /// <summary>
    /// A program that puts each of <paramref name="keys"/> into a map with its index as its value, removes the keys at the indexes
    /// <paramref name="removed"/>, prints what a read of the key <paramref name="absent"/>, which it does not hold, gave, puts
    /// <paramref name="more"/> keys more in and prints its count and the sum of the values the removals gave.
    /// </summary>
    private static string Refilled(IEnumerable<long> keys, string absent, IEnumerable<int> removed, int more) =>
        $"List<int> keys = [{string.Join(", ", keys.Select(k => k.ToString(CultureInfo.InvariantCulture)))}]\nList<int> removed = [{string.Join(", ", removed)}]\n" +
        "mut m = Map<int, int>()\nfor i in 0..<keys.Count {\n    m[keys[i]] = i\n}\nmut taken = 0\nfor i in 0..<removed.Count {\n    t = m.Remove(keys[removed[i]]) ?? -1\n    taken = taken + t\n}\n" +
        $"print(m[{absent}] ?? -1)\nfor i in 0..<{more} {{\n    m[2000000 + i] = i\n}}\nprint(m.Count)\nprint(taken)\n";

    /// <summary>
    /// A program that puts each of <paramref name="keys"/> into a map with its index as its value, prints what a read of the key
    /// <paramref name="absent"/>, which it does not hold, gave, then how many of the keys the map gives back with their index, puts
    /// <paramref name="more"/> keys more in and prints its count.
    /// </summary>
    private static string InPlace(IEnumerable<long> keys, string absent, int more) =>
        $"List<int> keys = [{string.Join(", ", keys.Select(k => k.ToString(CultureInfo.InvariantCulture)))}]\nmut m = Map<int, int>()\n" +
        "for i in 0..<keys.Count {\n    m[keys[i]] = i\n}\n" + $"print(m[{absent}] ?? -1)\n" +
        "mut found = 0\nfor i in 0..<keys.Count {\n    v = m[keys[i]] ?? -1\n    if v == i {\n        found = found + 1\n    }\n}\nprint(found)\n" +
        $"for i in 0..<{more} {{\n    m[2000000 + i] = i\n}}\nprint(m.Count)\n";

    [Fact]
    public void The_map_programs_print_the_same_with_every_map_moved_onto_SipHash_1_3_at_its_first_insert()
    {
        // the bound of `MapEmpty` edited so that the first insert into each map passes it: every key type of the maps' programs is hashed
        // by SipHash-1-3 from the map's second entry on, through growth, copies of a shared block, `Remove` and `Clear`; under the
        // allocator that makes every freed block inaccessible, the block the move frees is not read again
        (string Path, string Old, string New) first = ("std/std.kz", "if step - 8 > 512 && ", "if step - 8 > -1 && ");
        var switched = Edited(first);
        Ran(BuildAndRun(Maps, switched, "map-values-switched"), 0, MapsPrint, "");
        Ran(BuildAndRun(MapMembers, switched, "map-members-switched"), 0, MapMembersPrint, "");
        Ran(BuildAndRun(Fields, switched, "field-collections-switched"), 0, FieldsPrint, "");
        var fenced = Edited([.. Fence, first]);
        Ran(BuildAndRun(Maps, fenced, "map-values-switched-fenced"), 0, MapsPrint, "");
        Ran(BuildAndRun(MapMembers, fenced, "map-members-switched-fenced"), 0, MapMembersPrint, "");
        Ran(BuildAndRun(Fields, fenced, "field-collections-switched-fenced"), 0, FieldsPrint, "");
        Ran(BuildAndRun(MapRounds.Replace("while round < 3000", "while round < 20", StringComparison.Ordinal), fenced, "map-rounds-switched-fenced"), 0, ["20", "280"], "");

        // the positive control that the edit moved them: two runs print a map's 20 entries in two orders
        var (one, two) = RunTwice("mut m = Map<int, int>()\nfor i in 0..<20 {\n    m[i] = i\n}\nprint(m)\n", switched, "map-order-switched");
        Assert.NotEqual(one, two);
    }

    /// <summary>The bound of <c>MapEmpty</c> edited to one no probe passes, which no map switches at.</summary>
    private static readonly (string Path, string Old, string New) NoBound = ("std/std.kz", "if step - 8 > 512 && ", "if step - 8 > 1000000000 && ");

    /// <summary>
    /// A program that puts each of <paramref name="keys"/>, literals of the map's key type <paramref name="type"/>, into a map with its
    /// index as its value, then prints how many of them the map gives back with that value, the map's count, what it gives for a key it
    /// does not hold, and the map.
    /// </summary>
    private static string Filled(string type, IEnumerable<string> keys) =>
        $"List<{type}> keys = [{string.Join(", ", keys)}]\nmut m = Map<{type}, int>()\nfor i in 0..<keys.Count {{\n    m[keys[i]] = i\n}}\n" +
        "mut found = 0\nfor i in 0..<keys.Count {\n    v = m[keys[i]] ?? -1\n    if v == i {\n        found = found + 1\n    }\n}\n" +
        $"print(found)\nprint(m.Count)\nprint(m[{(type == "string" ? "\"\"" : "-1")}] ?? -1)\nprint(m)\n";

    /// <summary>
    /// A program that puts each of <paramref name="keys"/> but the last into a map with its index as its value, removes the first,
    /// puts the last in, then prints how many of the keys after the first the map gives back with their index, the map's count, the
    /// value the removal gave, and the map.
    /// </summary>
    private static string Removed(IEnumerable<long> keys) =>
        $"List<int> keys = [{string.Join(", ", keys.Select(k => k.ToString(CultureInfo.InvariantCulture)))}]\nn = keys.Count - 1\nmut m = Map<int, int>()\n" +
        "for i in 0..<n {\n    m[keys[i]] = i\n}\nremoved = m.Remove(keys[0]) ?? -1\nm[keys[n]] = n\nmut found = 0\n" +
        "for i in 1..<keys.Count {\n    v = m[keys[i]] ?? -1\n    if v == i {\n        found = found + 1\n    }\n}\n" +
        "print(found)\nprint(m.Count)\nprint(removed)\nprint(m)\n";

    /// <summary>
    /// The first <paramref name="count"/> keys from 0 up whose fast hash has bits 3 to 9 of 0, so that their probe starts at the first
    /// group of a block of up to 1024 slots, each as <paramref name="shape"/> writes it, 8 bytes whose word is hashed (the number's
    /// <c>long</c> where no shape is given).
    /// </summary>
    private static List<string> SameGroupKeys(int count, Func<int, string> shape) =>
        [.. Enumerable.Range(0, int.MaxValue).Select(shape).Where(k => (FastHashOfWord(BitConverter.ToUInt64(Encoding.ASCII.GetBytes(k))) & 1016UL) == 0).Take(count)];

    private static List<long> SameGroupKeys(int count) =>
        [.. Enumerable.Range(0, int.MaxValue).Select(k => (long)k).Where(k => (FastHashOfWord((ulong)k) & 1016UL) == 0).Take(count)];

    /// <summary>
    /// The fast hash of a key of 8 bytes whose word is <paramref name="word"/>, as std's <c>FoldHash</c> takes it and as the test of the
    /// fast hash's values holds it to foldhash 0.2.0: the accumulator turned right by 8, the word into both halves, one folded multiply
    /// in the crate's form for a target without a product of 128 bits.
    /// </summary>
    private static ulong FastHashOfWord(ulong word)
    {
        unchecked
        {
            const ulong seed = 0x082efa98ec4e6c89UL;
            var x = ((seed >> 8) | (seed << 56)) ^ word;
            var y = 0x3f84d5b5b5470917UL ^ word;
            ulong lx = x & 0xFFFFFFFFUL, hx = x >> 32, ly = y & 0xFFFFFFFFUL, hy = y >> 32;
            var across = (hx * ly) ^ (lx * hy);
            return (hx * hy) ^ (lx * ly) ^ ((across >> 32) | (across << 32));
        }
    }

    /// <summary>Builds the program once and runs it twice, each run ending with 0 and no error line: what each run printed.</summary>
    private (IReadOnlyList<string> First, IReadOnlyList<string> Second) RunTwice(string text, CheckedRuntime runtime, string name)
    {
        var compilation = Compile(text, runtime);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var program = toolchain.Build(compilation.Program, name);
        var first = Toolchain.Run(program);
        var second = Toolchain.Run(program);
        Assert.Equal((0, ""), (first.Code, first.Error));
        Assert.Equal((0, ""), (second.Code, second.Error));
        return (first.Output, second.Output);
    }

    [Fact]
    public void A_key_of_every_count_of_bytes_from_0_to_24_has_the_SipHash_1_3_of_the_reference()
    {
        // M9 (section 4): SipHash13, the hash of a map that switched, reads each whole word of 8 bytes in one read and the bytes after the
        // last one four, two and one at a time, as Rust's SipHasher13 reads them (`load_int_le` and `u8to64_le`): the bytes
        // (i * 37 + 200) % 256, 14 of the 24 of them 128 or more, of every count from 0 to 24, under keys of 0 and under the reference
        // implementation's keys, against SipHash-1-3 in Python, which gives CPython's `hash` of the same bytes under keys of 0
        // (`PYTHONHASHSEED=0`) for the counts 1 to 24, CPython hashing no bytes as 0 without SipHash, and the three vectors of the test above
        ulong[] zero =
        [
            15130871412783076140UL, 12449551661063549815UL, 18410336655117930453UL, 14036337907613256389UL, 8188850183964244334UL,
            3177195191231020720UL, 11112996053577049341UL, 12494225358345731408UL, 3712373850883526462UL, 12892607951876773325UL,
            12632183819240295938UL, 2608151670788947609UL, 15991896908241025576UL, 3217457963781418757UL, 5175628169687003164UL,
            324940683844405139UL, 4078673874090109879UL, 15226221049046578814UL, 11307112605383110513UL, 9713625952335163347UL,
            15212928445191759854UL, 10622023044703524569UL, 13280180098544721076UL, 4160088133271530178UL, 14255749407410980665UL,
        ];
        ulong[] reference =
        [
            12370263754033579228UL, 7382509910418742475UL, 2494721049683813306UL, 11620750396190661065UL, 5010687366671536750UL,
            14218513396531960822UL, 11621134531688062575UL, 17244704406219703104UL, 12416751392242888934UL, 421987831323517835UL,
            10723776196378657725UL, 13352898446040941761UL, 6124211783992107166UL, 18243523408008742371UL, 119414829251180199UL,
            5538372403305982465UL, 1478129454238627121UL, 2867072306180843416UL, 1984877967642593061UL, 8806513419543075307UL,
            16461867054457208225UL, 6477134911588130379UL, 7484306140281614234UL, 7636386497915317409UL, 11166856279661420457UL,
        ];
        const string start = "pub void Start(int count, byte* values) {\n    sys.Start(count, values)\n";
        const string hash = "    byte* p = Allocate(24)\n    raw {\n        for i in 0..<24 {\n            p[i] = byte((i * 37 + 200) % 256)\n        }\n    }\n    for n in 0..<25 {\n        WriteNumber(std.SipHash13(0, 0, p, long(n)))\n        WriteError(\" \")\n        WriteNumber(std.SipHash13(506097522914230528UL, 1084818905618843912UL, p, long(n)))\n        WriteError(\"\\n\")\n    }\n";
        var runtime = Edited(("std/std.kz", "\nulong SipHash13(", "\npub ulong SipHash13("), ("runtime/common/runtime.kz", start, start + hash));
        var expected = string.Concat(zero.Zip(reference, (z, r) => $"{z} {r}\n"));
        Ran(BuildAndRun("print(1)\n", runtime, "map-siphash-counts"), 0, ["1"], expected);
    }

    [Fact]
    public void Two_strings_are_equal_where_every_byte_is_compared_in_words_the_last_of_which_ends_where_the_bytes_end()
    {
        // T18: the runtime's `Same` compares the first bytes first, then 1 to 3 bytes as their first, middle and last byte, 4 to 16 as
        // four words of 4, and more as 16 bytes at a time in words of 8 and the 16 bytes that end them: a string of every count from 0 to
        // 40 against the same count of bytes with one byte changed at each place, which never equals it (a count of 1 each), and against
        // an interpolation of the same bytes, which does (a count of 1000 each); then the same of 0 to 20 letters of two bytes each, every
        // byte 128 or more, against one letter changed at each place, which changes its second byte alone; and the same under the fence,
        // where a changed string of 16 or 32 bytes ends where its page ends, so that a word read past its end ends the process
        const string text = "s = \"abcdefghijklmnopqrstuvwxyz0123456789ABCDE\"\nmut long n = 0\nfor count in 0..<41 {\n    a = s.Substring(0, count)\n    for k in 0..<count {\n        b = \"{s.Substring(0, k)}#{s.Substring(k + 1, count - k - 1)}\"\n        if a == b {\n            n = n + 1\n        }\n    }\n\n    if a == \"{s.Substring(0, count)}\" {\n        n = n + 1000\n    }\n}\nprint(n)\nt = \"àáâãäåæçèéêëìíîïðñòó\"\nmut long m = 0\nfor count in 0..<21 {\n    a = t.Substring(0, 2 * count)\n    for k in 0..<count {\n        b = \"{t.Substring(0, 2 * k)}ÿ{t.Substring(2 * k + 2, 2 * (count - k - 1))}\"\n        if a == b {\n            m = m + 1\n        }\n    }\n\n    if a == \"{t.Substring(0, 2 * count)}\" {\n        m = m + 1000\n    }\n}\nprint(m)\n";
        Ran(BuildAndRun(text, toolchain.Runtime, "string-same-words"), 0, ["41000", "21000"], "");
        Ran(BuildAndRun(text, Fenced, "string-same-words-fenced"), 0, ["41000", "21000"], "");
    }

    [Fact]
    public void Two_strings_with_no_bytes_are_equal_whatever_the_blocks_they_share_hold()
    {
        // T18: the runtime's `Same` reads no byte of two strings with no bytes: two such strings, each sharing the block of a list of
        // bytes whose one byte was removed, `a` in one and `b` in the other, are equal to each other and to the literal "", although a
        // read of the first byte of each would find the two bytes that differ
        const string text = """
            mut a = Bytes()
            a.Add(byte(97))
            first = a.RemoveAt(0)
            mut b = Bytes()
            b.Add(byte(98))
            second = b.RemoveAt(0)
            x = string.FromUtf8(a) else {
                InvalidUtf8 => "?"
            }

            y = string.FromUtf8(b) else {
                InvalidUtf8 => "?"
            }

            print(long(first) + long(second))
            print(x.Bytes.Count + y.Bytes.Count)
            if x == y {
                print("x == y")
            }

            if x == "" && "" == y {
                print("both equal the literal")
            }

            """;
        Ran(BuildAndRun(text, toolchain.Runtime, "string-same-no-bytes"), 0, ["195", "0", "x == y", "both equal the literal"], "");
    }

    [Fact]
    public void Two_strings_are_ordered_by_the_first_byte_in_which_they_differ_read_in_words_with_their_first_byte_highest()
    {
        // T32: the runtime's `Order` compares the first byte, whose difference is the order where it differs, then the shared bytes as
        // words read with their first byte highest, each an unsigned number: 1 to 3 as their first, middle and last byte, 4 to 16 as four
        // words of 4, more as 16 bytes at a time and then four words of 8, the first word that differs giving the order, and where the
        // shared bytes agree the lengths: a string of every count from 0
        // to 72, so that the loop of 16 bytes runs up to three steps, against the same bytes with, at each place, the byte raised and the one after it lowered, the byte lowered and the one
        // after it raised, and the byte replaced by `é`, whose first byte, 195, is above every byte of ASCII; then against itself one
        // byte longer, itself, and a copy of itself. Each pair is read both ways through `<`, `==` and `>`, and gives the sign of the
        // order of its UTF-8 bytes; and the same under the fence, where a changed string of 16 or 32 bytes ends where its page ends, so
        // that a word read past its end ends the process
        const string text = """
            string Sign(string x, string y) {
                mut t = ""
                if x < y {
                    t = "{t}<"
                }

                if x == y {
                    t = "{t}="
                }

                if x > y {
                    t = "{t}>"
                }

                return t
            }

            s = "abcdefghijklmnopqrstuvwxyz0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijk"
            for count in 0..<73 {
                a = s.Substring(0, count)
                mut line = ""
                for k in 0..<count {
                    head = s.Substring(0, k)
                    mut up = "{head}~"
                    mut down = "{head} "
                    if k + 1 < count {
                        rest = s.Substring(k + 2, count - k - 2)
                        up = "{head}~ {rest}"
                        down = "{head} ~{rest}"
                    }

                    wide = "{head}é{s.Substring(k + 1, count - k - 1)}"
                    line = "{line}{Sign(a, up)}{Sign(up, a)}{Sign(a, down)}{Sign(down, a)}{Sign(a, wide)}{Sign(wide, a)}"
                }

                longer = s.Substring(0, count + 1)
                padded = "{a}!"
                again = padded.Substring(0, count)
                print("{line}{Sign(a, longer)}{Sign(longer, a)}{Sign(a, a)}{Sign(a, again)}")
            }

            """;
        const string s = "abcdefghijklmnopqrstuvwxyz0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijk";
        var lines = new List<string>();
        for (var count = 0; count <= 72; count++)
        {
            var a = s[..count];
            var line = new StringBuilder();
            for (var k = 0; k < count; k++)
            {
                var head = s[..k];
                var (up, down) = k + 1 < count ? (head + "~ " + s[(k + 2)..count], head + " ~" + s[(k + 2)..count]) : (head + "~", head + " ");
                var wide = head + "é" + s[(k + 1)..count];
                foreach (var b in new[] { up, down, wide })
                {
                    line.Append(Sign(a, b)).Append(Sign(b, a));
                }
            }

            var longer = s[..(count + 1)];
            lines.Add($"{line}{Sign(a, longer)}{Sign(longer, a)}{Sign(a, a)}{Sign(a, a)}");
        }

        Assert.Contains("<>><<>", lines[40], StringComparison.Ordinal); // a raised, a lowered and a wider byte each give their sign
        Ran(BuildAndRun(text, toolchain.Runtime, "string-order-words"), 0, [.. lines], "");
        Ran(BuildAndRun(text, Fenced, "string-order-words-fenced"), 0, [.. lines], "");
    }

    [Fact]
    public void Two_strings_of_one_count_are_compared_by_their_first_bytes_before_a_word_of_either_is_read()
    {
        // T18: the runtime's `Same` tests the first bytes of two strings of one count before it reads a word of either or calls
        // `SameBytes`, which reads the words of more than 16 bytes, since two different strings of one count most often differ there.
        // No result tells that order from the other, so the IR holds it: in a program that compares two strings, the body of `Same` as
        // the emitter writes it, in the order of its source, reads a byte (`load i8`) before its first call that reads a word of 4 and
        // before its call of `SameBytes`, and the body of `SameBytes` reads words of 8
        var ir = Compile("a = \"ab\"\nb = \"ac\"\nprint(a == b)\n", toolchain.Runtime).Program!.Ir;
        string Body(string definition)
        {
            var start = ir.IndexOf(definition, StringComparison.Ordinal);
            Assert.True(start >= 0, $"the program holds {definition}");
            var body = ir[start..];
            return body[..body.IndexOf("\n}", StringComparison.Ordinal)];
        }

        var same = Body("define internal i1 @\"rt.common.Same.");
        var bytes = same.IndexOf("= load i8, ptr", StringComparison.Ordinal);
        int[] later = [same.IndexOf("call i32 @\"std.LittleEndianWord.", StringComparison.Ordinal), same.IndexOf("call i1 @\"rt.common.SameBytes.", StringComparison.Ordinal)];
        Assert.True(bytes >= 0, $"`Same` reads a byte:\n{same}");
        Assert.All(later, at => Assert.True(at >= 0, $"`Same` reads words of 4 and calls `SameBytes`:\n{same}"));
        Assert.True(bytes < later.Min(), $"`Same` reads the first bytes before a word and before it calls `SameBytes`:\n{same}");
        var rest = Body("define internal i1 @\"rt.common.SameBytes.");
        Assert.True(rest.Contains("call i64 @\"std.WordAt.", StringComparison.Ordinal), $"`SameBytes` reads words of 8:\n{rest}");
    }

    [Fact]
    public void Two_strings_of_up_to_16_bytes_are_compared_in_each_caller_and_longer_ones_by_a_call()
    {
        // T18: the runtime's `Same` holds the test of the counts, of the first bytes and of up to 16 bytes, small enough that clang
        // inlines it into each caller, and `SameBytes` the bytes of longer strings, a call, as Rust's `==` of `str` calls `bcmp` for
        // the bytes (the owner, 2026-11-02, pull request 232, comment 6578274207, and the answer after it); the emitter marks
        // `SameBytes` `noinline` (`Emitter.OutOfLine`), so that LLVM does not inline it into `Same`, its one caller, and keep `Same`
        // a call. No result tells that from one function of both, so the IR clang optimises as a release build is optimised holds
        // it: a program that compares strings in three places, whose IR calls `Same` in each, calls `Same` nowhere once optimised,
        // and `SameBytes` in more than one place (LLVM writes a name without its quotes where it needs none)
        const string text = """
            bool Equal(string x, string y) {
                return x == y
            }

            bool Differ(string x, string y) {
                return x != y
            }

            mut words = List<string>()
            for i in 0..<6 {
                words.Add("w{i % 3}")
            }

            mut count = 0
            for i in 0..<6 {
                if Equal(words[i], words[(i + 1) % 6]) {
                    count = count + 1
                }

                if Differ(words[i], words[(i + 2) % 6]) {
                    count = count + 10
                }

                if words[i] == words[(i + 3) % 6] {
                    count = count + 100
                }
            }

            print(count)

            """;
        var program = Builder.Compile(SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild: false).Program!;
        static int Calls(IEnumerable<string> lines, string name) =>
            lines.Count(l => l.Contains("call ", StringComparison.Ordinal)
                && (l.Contains($"@\"rt.common.{name}.", StringComparison.Ordinal) || l.Contains($"@rt.common.{name}.", StringComparison.Ordinal)));
        Assert.True(Calls(program.Ir.Split('\n'), "Same") >= 3, "the IR as the emitter writes it calls `Same` in each place");
        var directory = Path.Combine(toolchain.Directory, "string-same-inlined");
        Directory.CreateDirectory(directory);
        var input = Path.Combine(directory, "program.ll");
        var output = Path.Combine(directory, "optimised.ll");
        File.WriteAllText(input, program.Ir);
        List<string> arguments = ["-O2", "-S", "-emit-llvm", input, "-o", output];
        if (program.CpuFlag is { } cpu)
        {
            arguments.Add(cpu);
        }

        var (code, _, error) = Processes.Capture(toolchain.Clang.Path, arguments, null, TimeSpan.FromMinutes(2));
        Assert.True(code == 0, error);
        var optimised = File.ReadAllLines(output);
        Assert.Equal(0, Calls(optimised, "Same"));
        Assert.True(Calls(optimised, "SameBytes") >= 2, string.Join('\n', optimised.Where(l => l.Contains("rt.common.Same", StringComparison.Ordinal))));
    }

    [Fact]
    public void A_piece_of_a_string_whose_count_is_a_constant_is_made_in_its_caller()
    {
        // X2, X4: the emitter passes the helper that makes a part of a string the part's count, not its end, so that LLVM puts the
        // helper into a caller that passes the count as a constant (`Piece`; the owner, 2026-11-20, issue 157, comment 7051500158,
        // S1). The top-level code of a program takes parts of 8 and of 4 bytes of a string it built, in a loop: its IR calls the
        // helper in both places, two calls, so that LLVM's bonus for the sole call of a function puts nothing in
        // (knowledge/a-helper-of-several-callers-stays-a-call.md), and once optimised as a release build is optimised that code calls
        // the helper nowhere (LLVM writes a name without its quotes where it needs none)
        const string text = """
            mut string text = ""
            for i in 0..<64 {
                text = "{text}{i % 10}"
            }

            mut long total = 0
            for i in 0..<40 {
                total = total + text.Substring(i, 8).Bytes[0] + text.Substring(i + 2, 4).Bytes[3]
            }

            print(total)

            """;
        var program = Builder.Compile(SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild: false).Program!;
        Assert.Equal(2, program.Ir.Split('\n').Count(l => l.Contains(" call ", StringComparison.Ordinal) && l.Contains("@\"piece.string\"(", StringComparison.Ordinal)));
        var main = OptimisedMain(program, "piece-count-inlined");
        Assert.DoesNotContain(main, l => l.Contains("piece.string", StringComparison.Ordinal));
        // the parts are made in it: the blocks of 8 and of 4 bytes behind their 16 bytes of counts, each size a constant at its call
        foreach (var size in new[] { 24, 20 })
        {
            Assert.Contains(main, l => l.Contains(" call ", StringComparison.Ordinal) && l.Contains("std.Allocate.", StringComparison.Ordinal) && l.Contains($"(i64 {size})", StringComparison.Ordinal));
        }
    }

    /// <summary>
    /// The lines of the top-level code, <c>kz.main</c>, in the IR of <paramref name="program"/> as clang optimises it at <c>-O2</c>, the level of a
    /// release build (<c>Clang.Arguments</c>), written under the toolchain's directory as <paramref name="name"/>.
    /// </summary>
    private string[] OptimisedMain(EmittedProgram program, string name)
    {
        var directory = Path.Combine(toolchain.Directory, name);
        Directory.CreateDirectory(directory);
        var input = Path.Combine(directory, "program.ll");
        var output = Path.Combine(directory, "optimised.ll");
        File.WriteAllText(input, program.Ir);
        List<string> arguments = ["-O2", "-S", "-emit-llvm", input, "-o", output];
        if (program.CpuFlag is { } cpu)
        {
            arguments.Add(cpu);
        }

        var (code, _, error) = Processes.Capture(toolchain.Clang.Path, arguments, null, TimeSpan.FromMinutes(2));
        Assert.True(code == 0, error);
        var optimised = File.ReadAllLines(output);
        var start = Array.FindIndex(optimised, l => l.StartsWith("define ", StringComparison.Ordinal) && l.Contains(" @kz.main(", StringComparison.Ordinal));
        Assert.True(start >= 0, "the optimised IR holds the program's top-level code");
        return optimised[start..Array.IndexOf(optimised, "}", start)];
    }

    /// <summary>The sign of the order of the UTF-8 bytes of two strings (T32), as the program's <c>Sign</c> writes it.</summary>
    private static string Sign(string x, string y)
    {
        var order = Encoding.UTF8.GetBytes(x).AsSpan().SequenceCompareTo(Encoding.UTF8.GetBytes(y));
        return order < 0 ? "<" : order == 0 ? "=" : ">";
    }

    [Fact]
    public void A_piece_of_up_to_40_bytes_is_copied_whole_from_each_place_in_a_word()
    {
        // the standard library's `Copy`, with which `StringOf` copies a piece of a string's block: 8 to 16 bytes as two words of 8, the
        // second ending where the bytes end, 4 to 7 as two words of 4, 1 to 3 as their first, middle and last byte, more byte by byte:
        // every count from 0 to 40, copied from each of the 8 places of a word; and the same under the fence, where a piece of 16 or
        // 32 bytes ends where its page ends, so that a byte written past its end ends the process
        const string text = """
            t = "abcdefghijklmnopqrstuvwxyz0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ"
            s = "{t}{t}"
            for count in 0..<41 {
                mut line = ""
                for at in 0..<8 {
                    line = "{line}{s.Substring(at, count)}|"
                }

                print(line)
            }

            """;
        const string t = "abcdefghijklmnopqrstuvwxyz0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        var lines = Enumerable.Range(0, 41).Select(count => string.Concat(Enumerable.Range(0, 8).Select(at => string.Concat((t + t).AsSpan(at, count), "|")))).ToArray();
        Ran(BuildAndRun(text, toolchain.Runtime, "string-copy-counts"), 0, lines, "");
        Ran(BuildAndRun(text, Fenced, "string-copy-counts-fenced"), 0, lines, "");
    }

    [Fact]
    public void A_replace_of_one_byte_by_one_byte_takes_no_block_where_it_finds_none()
    {
        // X5: a `Replace` of a character of one byte by another, given as `char`s or as strings, gives the string itself where it finds
        // none, held once more, where Rust's `replace_ascii` makes a copy: 15000 such results of a string of 1024 bytes, all of them
        // held, fit the 16 pieces of memory of `Budget`, where 15000 copies, each a block of 1040 bytes in the size class of 2048, are
        // 30 megabytes and outgrow them, as the same replaces that find the byte do (the positive control); where it finds one it asks
        // for the block of its result, 16 bytes of counts and the 3 of `axc`
        const string held = "string Make(int n) {\n    mut s = \"x\"\n    mut i = 0\n    while i < n {\n        s = \"{s}{s}\"\n        i = i + 1\n    }\n    return s\n}\n\ntext = Make(10)\nmut all = List<string>()\nmut round = 0\nwhile round < 7500 {\n    round = round + 1\n    all.Add(text.Replace('q', 'y'))\n    all.Add(text.Replace(\"q\", \"y\"))\n}\nprint(all.Count)\n";
        Ran(BuildAndRun(held, Budget(), "replace-byte-absent-held"), 0, ["15000"], "");
        var copied = BuildAndRun(held.Replace("'q'", "'x'", StringComparison.Ordinal).Replace("\"q\"", "\"x\"", StringComparison.Ordinal), Budget(), "replace-byte-present-held");
        Assert.Equal(1, copied.Code);
        Assert.StartsWith("error: allocation-failed (", copied.Error, StringComparison.Ordinal);

        var none = EmitterTests.RuntimeWithoutMemory(Builder.HostTarget!.Value);
        Ran(BuildAndRun("print(\"abc\".Replace('b', 'x'))\n", none, "replace-byte-refused"), 1, [], "error: allocation-failed (19 bytes)\n");
        Ran(BuildAndRun("print(\"abc\".Replace('b', 'x'))\nprint(\"abc\".Replace(\"c\", \"x\"))\n", toolchain.Runtime, "replace-byte-granted"), 0, ["axc", "abx"], ""); // the positive control
    }

    [Theory]
    [InlineData("s = \"ab\"\nprint(s.Chars[0])\n", 2, "`s.Chars` as a list (T15)", null)]
    [InlineData("data Config(List<int> Items)\n\nvoid Grow(mut List<int> xs) {\n    xs.Add(4)\n}\n\nclass H(mut Config Cfg) {\n    pub void Run() {\n        Grow(mut Cfg.Items)\n    }\n}\n\nh = H(Config([1]))\nh.Run()\n", 9, "a path through a class instance passed as `mut` (M7)", null)]
    [InlineData("data Inner(List<int> A)\n\nvoid Pair(mut Inner i, mut List<int> a) {\n    a.Add(i.A.Count)\n}\n\nclass Box(mut Inner In) {\n    pub void Grow() {\n        Pair(mut In, mut In.A)\n    }\n}\n\nBox(Inner([])).Grow()\n", 9, "a path through a class instance passed as `mut` (M7)", null)] // M7: a field named alone meets no longer path into it
    [InlineData("class Box(List<int> Items)\ndata Link(weak Box? To)\n\nvoid Set(mut Box? x) {\n    x = Box([9])\n}\n\nb = Box([1])\nmut l = Link(b)\nSet(mut l.To)\n", 10, "a path to a `weak` field passed as `mut` (M7, R3)", null)]
    [InlineData("class Owner(string Name)\n\nvoid Set(mut Owner? x) {\n    x = Owner(\"b\")\n}\n\nclass Pet(mut weak Owner? Keeper) {\n    pub void Swap() {\n        Set(mut Keeper)\n    }\n}\n\no = Owner(\"a\")\np = Pet(o)\np.Swap()\n", 9, "a `weak` field named alone passed as `mut` (M7, R3)", null)]
    public void What_the_emitter_does_not_lay_out_of_a_list_is_not_supported_at_its_line(string text, int line, string message, string? grant)
    {
        var compilation = Compile(text, toolchain.Runtime, grant is null ? [] : [grant]);
        Assert.Null(compilation.Program);
        var diagnostic = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal((line, message), (diagnostic.Line, diagnostic.Message));
        Assert.False(diagnostic.IsError);
    }

    [Fact]
    public void Where_calls_its_test_once_for_each_item_in_order()
    {
        // M9: `Where` calls its test once for each item, in order (section 4, the owner, 2026-10-28, "Once each, in order"), as Rust's
        // `filter` and `collect` run it
        const string text = "mut xs = List<int>()\nxs.Add(3)\nxs.Add(1)\nxs.Add(2)\nkept = xs.Where(x => {\n    print(x)\n    return x > 1\n})\nprint(kept)\n";
        Ran(BuildAndRun(text, toolchain.Runtime, "list-where-order"), 0, ["3", "1", "2", "[3, 2]"], "");
    }

    [Fact]
    public void An_environment_the_system_refuses_reports_its_bytes()
    {
        // the count, the address of the function that lets go of it, and the `int` the lambda read, padded to the count's alignment
        const string text = "n = 1\nf = () => n\nprint(f())\n";
        Ran(BuildAndRun(text, EmitterTests.RuntimeWithoutMemory(Builder.HostTarget!.Value), "lambda-refused"), 1, [], "error: allocation-failed (24 bytes)\n");
        Ran(BuildAndRun(text, toolchain.Runtime, "lambda-granted"), 0, ["1"], ""); // the positive control
    }

    [Fact]
    public void What_Add_s_argument_made_besides_the_item_is_let_go_of_before_the_list_grows()
    {
        // the lambda given to `Count` holds a count of the list (F15) until its environment is let go of: before the `Add`, so that
        // the list is not seen as shared and copied at each `Add`
        var ir = Compile("int Count(() => int f) => f()\n\nmut xs = List<int>()\nxs.Add(Count(() => xs.Count))\nprint(xs)\n", toolchain.Runtime).Program!.Ir;
        var main = ir[ir.IndexOf("define internal void @kz.main()", StringComparison.Ordinal)..];
        main = main[..main.IndexOf("\n}", StringComparison.Ordinal)];
        var release = main.IndexOf("call void @\"release.fn\"", StringComparison.Ordinal);
        Assert.True(release >= 0, "the environment is let go of in the top-level code");
        Assert.True(release < main.IndexOf("call void @\"add.List<int>\"", StringComparison.Ordinal), "the environment is let go of after the `Add`");
    }

    [Fact]
    public void A_mut_parameter_of_a_lambda_is_not_supported_at_its_line()
    {
        // a function type passes no `mut` (F11), so no caller's variable sees what such a parameter is given (M7)
        var compilation = Compile("void Run((int) => int f) {\n    print(f(1))\n}\n\nRun((mut int x) => x)\n", toolchain.Runtime);
        Assert.Null(compilation.Program);
        var diagnostic = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal((5, "a `mut` parameter of a lambda (M7)"), (diagnostic.Line, diagnostic.Message));
        Assert.False(diagnostic.IsError);
        Assert.NotNull(Compile("void Run((int) => int f) {\n    print(f(1))\n}\n\nRun((int x) => x)\n", toolchain.Runtime).Program); // the positive control
    }
}
