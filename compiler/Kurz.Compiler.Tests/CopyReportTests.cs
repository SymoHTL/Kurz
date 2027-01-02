using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary> The report of the copies, <c>kurz build --report copies</c> (E10; record section 3): a line for each place in the program's own
/// code that copies, hands to another heap, captures or allocates, after a build that succeeded and with the word alone.
/// </summary>
public sealed class CopyReportTests
{
    /// <summary>A program with a site of each kind, which <see cref="SelfHostTests"/> has the compiler written in Kurz report too.</summary>
    internal const string Program = """"
        class Box(mut int N) {
            pub mut List<int> Items = []
        }

        data Tree(int N, Tree? Left)

        actor Keeper {
            mut List<Box> boxes = []

            pub void Take(move Box b, string name) {
                boxes.Add(b)
                print(name)
            }

            pub int Count() => boxes.Count

            pub List<int> First() => boxes[0].Items
        }

        int Read(Box b) => b.N

        List<T> One<T>(T x) {
            return [x]
        }

        void Unused() {
            print([1, 2].Count)
        }

        first = Box(1)
        k = spawn Keeper()
        k.Take(copy first, "one")
        k.Take(move first, "two")
        print(k.Count())
        print(k.First())
        c = Box(2)
        print(Read(copy c))
        c.Items.Add(3)
        mut xs = [3, 1, 2]
        ys = xs
        xs[0] = 5
        xs.Sort()
        print(ys[1..].Count)
        print("{One(1).Count}{One("a").Count}")
        f = (int x) => x + xs.Count + c.N
        print(f(1))
        mut t = Tree(1, Tree(2, null))
        t.N = 4
        words = "a b".Split(" ")
        parallel {
            print(words.Count)
            print(t.N)
        }
        r = attempt {
            words[0]
        } else {
            Crashed => ""
        }
        print(r)
        mut counts = Map<string, int>()
        counts["a"] = 1
        counts.Remove("b")
        mut tb = TextBuilder()
        tb.Append("x")
        print(tb.ToString())
        sorted = from x in xs order by x select x
        print(sorted)
        lines = File.ReadAllLines("none.txt") else {
            IoError => List<string>()
            InvalidUtf8 => List<string>()
        }
        print(lines.Count)

        enum Side { Left, Right }

        actor Shelf<T: Crosses>(mut T held) {
            pub int Size(T next, (int) => (int | Side) pick) => match pick(1) {
                Side => 0
                int => 1
            }

            pub R Same<R: Crosses>(R x) => x
        }

        shelf = spawn Shelf("a")
        print(shelf.Size("b", (int n) => n))
        print(shelf.Same([1]).Count)
        side = Side.Left
        print("{side}")
        print("{ys}")
        mut said = "a"
        said = "{said}{ys.Count}"
        print(said)
        u = t with { N = 5 }
        print(u.N)
        mut h = Sha256.New()
        h.Update("ab".Bytes)
        print(h.Finish().Count)
        void Show(move Box b) => print(b.N)
        own = Box(3)
        parallel {
            Show(move own)
            print(1)
        }
        last = Box(4)
        attempt {
            Show(move last)
        } else {
            Crashed => print("crashed")
        }
        """";

    private const string Writes = "a write copies it first where something else still holds it";

    /// <summary>What the report says of <see cref="Program"/>, without the file's name in front of each line.</summary>
    private static readonly string[] Expected =
    [
        $"11: copy: a `List<Box>`: {Writes}",
        "23: allocation: a `List<int>`: a list of 1 item", // a line for each set of types `One` is called with, and none for `Unused`, which nothing calls
        "23: allocation: a `List<string>`: a list of 1 item",
        "30: allocation: a `Box`: a new instance",
        "31: allocation: a `Keeper`: an actor with a heap of its own",
        "32: crossing: the argument `b` of `Keeper.Take`, a `Box`: written into the heap of `Keeper`",
        "32: crossing: the argument `name` of `Keeper.Take`, a `string`: written into the heap of `Keeper`",
        "33: copy: the argument `b` of `Keeper.Take`, a `Box`: `move` copies what something else still holds",
        "33: crossing: the argument `name` of `Keeper.Take`, a `string`: written into the heap of `Keeper`",
        "35: crossing: the result of `Keeper.First`, a `List<int>`: written into the caller's heap", // and none at 34, whose result is a number
        "36: allocation: a `Box`: a new instance",
        "37: copy: a `Box`: `copy` makes a new one, and a new one of each instance it reaches",
        $"38: copy: a `List<int>`: {Writes}",
        "39: allocation: a `List<int>`: a list of 3 items",
        $"41: copy: a `List<int>`: {Writes}",
        $"42: copy: a `List<int>`: {Writes}",
        "43: allocation: a `List<int>`: a part of a list",
        "44: allocation: a `string`: a text with holes",
        "45: capture: `c`, `xs`: held in the lambda's own block",
        "47: allocation: a `Tree`: a `data` value in a block",
        "48: copy: a `Tree`: a write into a field of it may copy its block",
        "49: allocation: a `List<string>`: the parts of a text",
        "51: crossing: `words`, a `List<string>`: written into the heap of the statement of `parallel`",
        "52: crossing: `t`, a `Tree`: written into the heap of the statement of `parallel`",
        "54: crossing: `words`, a `List<string>`: written into the heap of the block of `attempt`",
        "54: crossing: the result of `attempt`, a `string`: written into the caller's heap",
        $"61: copy: a `Map<string, int>`: {Writes}",
        $"62: copy: a `Map<string, int>`: {Writes}",
        $"64: copy: a `TextBuilder`: {Writes}",
        "66: allocation: a `List<int>`: made by a query",
        "68: allocation: a `List<string>`: the lines of a file",
        "85: crossing: the argument `held` of `Shelf<string>`, a `string`: written into the heap of `Shelf<string>`",
        "85: allocation: a `Shelf<string>`: an actor with a heap of its own",
        "86: crossing: the argument `next` of `Shelf<string>.Size`, a `string`: written into the heap of `Shelf<string>`",
        "86: crossing: the argument `pick` of `Shelf<string>.Size`, a `(int) => (int | Side)`: written into the heap of `Shelf<string>`",
        "87: crossing: the argument `x` of `Shelf<string>.Same<List<int>>`, a `List<int>`: written into the heap of `Shelf<string>`",
        "87: crossing: the result of `Shelf<string>.Same<List<int>>`, a `List<int>`: written into the caller's heap",
        "87: allocation: a `List<int>`: a list of 1 item",
        "90: allocation: a `string`: a text with holes", // and none at 89, whose text is the name of a case
        "92: allocation: a `string`: a text with holes, added to the variable's own block where that has room",
        "94: allocation: a `Tree`: a `data` value in a block",
        $"97: copy: a `Sha256`: {Writes}",
        $"98: copy: a `Sha256`: {Writes}",
        "100: allocation: a `Box`: a new instance",
        "102: copy: `own`, a `Box`: `move` copies what something else still holds", // as at 33, where the lint can name it too
        "105: allocation: a `Box`: a new instance",
        "106: copy: `last`, a `Box`: `move` copies what something else still holds",
    ];

    [Fact]
    public void The_report_of_the_copies_names_each_site_in_the_order_of_the_source_and_stands_after_that_of_the_caches()
    {
        var root = Directory.CreateTempSubdirectory("kurz-copy-report-").FullName;
        try
        {
            string Written(string name, string text)
            {
                var path = Path.Combine(root, name);
                File.WriteAllText(path, text);
                return path;
            }

            var source = Written("report.kz", Program);
            var output = Path.Combine(root, "report");
            var report = string.Concat(Expected.Select(l => $"{source}:{l}\n"));
            Assert.Equal((0, report, ""), CommandTests.Kurz("build", "--report", "copies", source, "-o", output));
            Assert.Equal((0, "", ""), CommandTests.Kurz("build", source, "-o", output)); // the control: nothing without the word
            Assert.Equal((0, "", ""), CommandTests.Kurz("build", "--report", source, "-o", output)); // the report of the caches alone, of which the program has none

            // the caches first, whichever word stands first
            var cached = Written("cached.kz", "cache users<int, string> for 1h\nprint(cached users[1] { \"a\" })\nprint([1].Count)\n");
            const string Cache = "cache users (line 1): key int, value string, bound 10000 entries; a hit copies the value\n";
            var both = Cache + $"{cached}:3: allocation: a `List<int>`: a list of 1 item\n";
            Assert.Equal((0, both, ""), CommandTests.Kurz("build", "--report", "copies", "--report", cached, "-o", output));
            Assert.Equal((0, both, ""), CommandTests.Kurz("build", "--report", "--report", "copies", cached, "-o", output));

            // a program that does not build has no report
            var wrong = Written("wrong.kz", "print([1].Count)\nprint(gone)\n");
            var (code, written, error) = CommandTests.Kurz("build", "--report", "copies", wrong, "-o", output);
            Assert.Equal((1, ""), (code, written));
            Assert.StartsWith($"{wrong}:2: unknown-name: ", error, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
