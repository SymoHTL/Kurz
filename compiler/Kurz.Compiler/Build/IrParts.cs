using System.Buffers;
using System.Text;

namespace Kurz.Compiler.Build;

/// <summary>
/// The parts of a test build's machine code (design record, section 2; issue K1233): the text of a program's module as several texts, which
/// clang compiles beside one another into an object each and the linker puts together, as rustc gives LLVM the codegen units of a crate.
/// The functions keep their order: each part holds a run of them, and the runs are of about one length. The split reads the text alone, so
/// that the same program gives the same parts on every machine.
/// <para>
/// What a part names and another holds is declared in it: a function or a global, whose own <c>internal</c> or <c>private</c> becomes
/// <c>hidden</c>, a name the linker knows and the executable does not give out. A global stands in the first part that names it. A string's
/// bytes, but for one whose line is longer than <see cref="CopiedText"/> characters, and a function LLVM puts into each caller (<c>alwaysinline</c>)
/// stand in every part that names them, as rustc puts a function of <c>#[inline]</c> into each unit that calls it. The assembly at the
/// module's level stands in the first part, and with it each function that calls what it defines, whose symbol is its object's own (R12).
/// The line tables of a part hold the nodes its functions name.
/// </para>
/// </summary>
internal sealed class IrParts
{
    /// <summary> The characters of functions a part holds at most, on average. The text of the compiler written in Kurz, 62 MB, cut into eight by
    /// LLVM's `llvm-split` took 8.1 s of processor time where one part took 8.7 s and sixteen took 9.3 s; a program of a few thousand lines, whose
    /// text holds about 2 MB of the runtime and the standard library, stays one part and starts one clang.
    /// </summary>
    public const int Size = 8_000_000;

    /// <summary>The characters of the line of a string's bytes up to which every part that names them holds them; the bytes of a longer one, as a page the program takes in (S43), stand in the executable once.</summary>
    public const int CopiedText = 4096;

    /// <summary>What a line outside of the functions, or a function, is.</summary>
    private enum Kind
    {
        /// <summary>A line every part holds: a type, a flag of the module, a named list of nodes, the version of a C function that LLVM calls (T18), which an object without the call passes over.</summary>
        Every,

        /// <summary>A line of the first part alone: assembly at the module's level.</summary>
        First,

        /// <summary>A function or an intrinsic declared alone: the parts that name it hold the line.</summary>
        Declared,

        /// <summary>
        /// A string's bytes, which each part that names them holds, and so the name a function counts under (Y26): LLVM reads it where it counts, and the
        /// copies of a generic function, which count under one name, can stand in several parts (issue K1358). LLVM's tool adds their counts up by it.
        /// </summary>
        Copied,

        Global,
        Function,
    }

    /// <summary>A line outside of the functions, or a function: its text from <c>Start</c> to <c>End</c>, its line's end with it.</summary>
    private sealed class Item(Kind kind, int start, int end)
    {
        public Kind Kind => kind;

        public int Start => start;

        public int End => end;

        /// <summary>The part that holds it, -1 for a global no part named so far.</summary>
        public int Home { get; set; } = -1;

        /// <summary>Whether each part that names the function holds a copy of it (<c>alwaysinline</c>).</summary>
        public bool Inlined { get; init; }

        /// <summary>Whether a part names it that does not hold it.</summary>
        public bool Shared { get; set; }
    }

    private static readonly SearchValues<char> Marks = SearchValues.Create("@!\"");

    /// <summary>The words that make a symbol its object's own, each with the space after it.</summary>
    private static readonly string[] OwnWords = ["internal ", "private "];

    private readonly string ir;
    private readonly List<Item> items = [];
    private readonly Dictionary<string, Item> named = new(StringComparer.Ordinal);
    private readonly Dictionary<int, (int Start, int End)> nodes = [];
    private readonly List<HashSet<Item>> held = [];
    private readonly List<SortedSet<int>> nodesHeld = [];

    private IrParts(string ir) => this.ir = ir;

    /// <summary>
    /// The texts of the parts of the module <paramref name="ir"/>, each made when it is read, of at most about <paramref name="size"/> characters of
    /// functions, or one that is the module where its functions fit into one.
    /// </summary>
    public static IReadOnlyList<Func<string>> Of(string ir, int size = Size)
    {
        ArgumentNullException.ThrowIfNull(ir);
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);
        if (ir.Length <= size)
        {
            return [() => ir];
        }

        var parts = new IrParts(ir);
        parts.Read();
        var count = parts.Place(size);
        if (count < 2)
        {
            return [() => ir];
        }

        for (var part = 0; part < count; part++)
        {
            parts.Reach(part);
        }

        parts.Rest();
        return [.. Enumerable.Range(0, count).Select(part => new Func<string>(() => parts.Text(part)))];
    }

    /// <summary>Reads the module: each line outside of the functions and each function, and what each defines or declares.</summary>
    private void Read()
    {
        for (var at = 0; at < ir.Length;)
        {
            var end = LineEnd(at);
            var line = ir.AsSpan(at, end - at).TrimEnd("\r\n");
            if (line.StartsWith("define ", StringComparison.Ordinal))
            {
                // a function ends at the first line that is `}` alone: each line inside of it is a label or starts with two spaces
                var close = ir.IndexOf("\n}", at, StringComparison.Ordinal);
                end = close < 0 ? ir.Length : LineEnd(close + 1);
                Define(new Item(Kind.Function, at, end) { Inlined = line.Contains(" alwaysinline", StringComparison.Ordinal) });
            }
            else if (line.StartsWith('@'))
            {
                var value = line[(NameEnd(at) - at)..];
                var bytes = end - at <= CopiedText && value.StartsWith(" = private unnamed_addr constant [", StringComparison.Ordinal) && value.Contains(" x i8] c\"", StringComparison.Ordinal);
                Define(new Item(bytes || line.StartsWith("@__profn_", StringComparison.Ordinal) ? Kind.Copied : Kind.Global, at, end));
            }
            else if (line.StartsWith("declare ", StringComparison.Ordinal))
            {
                Define(new Item(Kind.Declared, at, end));
            }
            else if (line is ['!', >= '0' and <= '9', ..])
            {
                nodes[Number(at + 1)] = (at, end);
            }
            else if (!line.IsEmpty)
            {
                items.Add(new Item(line.StartsWith("module asm ", StringComparison.Ordinal) && !line.StartsWith("module asm \".symver ", StringComparison.Ordinal) ? Kind.First : Kind.Every, at, end));
            }

            at = end;
        }
    }

    /// <summary>Adds an item under the first name of its text, the one a function, a global or a declaration gives.</summary>
    private void Define(Item item)
    {
        items.Add(item);
        named[Name(ir.IndexOf('@', item.Start)).ToString()] = item;
    }

    /// <summary>
    /// Gives each function its part, a run of the functions in their order, and gives the count of the parts. A function that names a symbol the module's
    /// assembly defines, which the emitter declares <c>dso_local</c> and nothing else so (R12), goes to the first part.
    /// </summary>
    private int Place(int size)
    {
        var functions = items.Where(i => i.Kind == Kind.Function).ToList();
        var total = functions.Sum(f => (long)(f.End - f.Start));
        var count = (int)((total + size - 1) / size);
        var before = 0L;
        foreach (var f in functions)
        {
            f.Home = (int)(before * count / total);
            before += f.End - f.Start;
        }

        foreach (var (name, item) in named.Where(n => n.Value.Kind == Kind.Declared && ir.AsSpan(n.Value.Start).StartsWith("declare dso_local ", StringComparison.Ordinal)))
        {
            var written = ir.AsSpan(ir.IndexOf('@', item.Start) + 1)[0] == '"' ? $"@\"{name}\"" : $"@{name}";
            for (var at = ir.IndexOf(written, StringComparison.Ordinal); at >= 0; at = ir.IndexOf(written, at + 1, StringComparison.Ordinal))
            {
                if (NameEnd(at) == at + written.Length && functions.Find(f => f.Start <= at && at < f.End) is { } caller)
                {
                    caller.Home = 0;
                }
            }
        }

        return count;
    }

    /// <summary>Reads what the functions of a part name, and what the globals name that stand in it for that.</summary>
    private void Reach(int part)
    {
        held.Add([]);
        nodesHeld.Add([]);
        foreach (var f in items.Where(i => i.Kind == Kind.Function && i.Home == part && !i.Inlined))
        {
            Take(f, part);
        }

        foreach (var list in items.Where(i => i.Kind == Kind.Every && ir[i.Start] == '!'))
        {
            Names(list.Start, list.End, part, null); // the compile unit, whose file stands with it, and the flags
        }
    }

    /// <summary>The globals no function names, LLVM's own lists and the maps of a coverage among them, stand in the first part.</summary>
    private void Rest()
    {
        foreach (var item in items.Where(i => i.Kind == Kind.Global && i.Home < 0))
        {
            item.Home = 0;
            Take(item, 0);
        }
    }

    /// <summary>A part names an item: the first time, what the item's own text names is read where the part holds that text.</summary>
    private void Take(Item item, int part)
    {
        var waiting = new Stack<Item>([item]);
        while (waiting.TryPop(out var next))
        {
            if (!held[part].Add(next))
            {
                continue;
            }

            if (next.Kind == Kind.Global && next.Home < 0)
            {
                next.Home = part;
            }

            if (next.Kind is Kind.Declared or Kind.Copied)
            {
                continue;
            }

            if (next.Home != part && !next.Inlined)
            {
                next.Shared = true;
                continue;
            }

            Names(next.Start, next.End, part, waiting);
        }
    }

    /// <summary>Reads the names and the nodes a piece of the text holds: the names onto <paramref name="waiting"/>, the nodes with those they name into the part.</summary>
    private void Names(int start, int end, int part, Stack<Item>? waiting)
    {
        var lookup = named.GetAlternateLookup<ReadOnlySpan<char>>();
        for (var at = start; at < end;)
        {
            var step = ir.AsSpan(at, end - at).IndexOfAny(Marks);
            if (step < 0)
            {
                return;
            }

            at += step;
            if (ir[at] == '"')
            {
                at = ir.IndexOf('"', at + 1) + 1; // a quote inside of a text is written \22
            }
            else if (ir[at] == '@')
            {
                if (waiting is not null && lookup.TryGetValue(Name(at), out var item) && !held[part].Contains(item))
                {
                    waiting.Push(item);
                }

                at = NameEnd(at);
            }
            else if (at + 1 < end && char.IsAsciiDigit(ir[at + 1]))
            {
                var node = Number(at + 1);
                if (nodesHeld[part].Add(node) && nodes.TryGetValue(node, out var text))
                {
                    Names(text.Start, text.End, part, null);
                }

                at += 2;
            }
            else
            {
                at++;
            }
        }
    }

    /// <summary>The text of a part, in the order of the module.</summary>
    private string Text(int part)
    {
        var text = new StringBuilder();
        foreach (var item in items)
        {
            var mine = item.Inlined ? held[part].Contains(item) : item.Home == part;
            if (item.Kind == Kind.Every || (item.Kind == Kind.First && part == 0) || (item.Kind is Kind.Declared or Kind.Copied && held[part].Contains(item)))
            {
                text.Append(ir, item.Start, item.End - item.Start);
            }
            else if (item.Kind == Kind.Global && mine)
            {
                Linked(text, item, NameEnd(item.Start) + " = ".Length);
            }
            else if (item.Kind == Kind.Function && mine)
            {
                Linked(text, item, item.Start + "define ".Length);
            }
            else if (item.Kind == Kind.Global && held[part].Contains(item))
            {
                // a pointer to it is all a part reads, whatever its type, which LLVM does not hold against the one of its definition. The declaration says
                // `dso_local`, for the same code, and not `hidden`: LLVM writes a hidden name into the object where no code is left that reads it, with
                // no type, which the linker refuses beside a thread's global. A thread's global is declared one, by the model its definition has: with no
                // such word the linker refuses the two parts, and with another model the parts would find it in two ways
                text.Append(ir, item.Start, NameEnd(item.Start) - item.Start).Append(" = external dso_local ").Append(ThreadWord(item)).Append("global i8\n");
            }
            else if (item.Kind == Kind.Function && held[part].Contains(item))
            {
                var from = item.Start + "define ".Length;
                var own = Own(from);
                text.Append("declare ").Append(own > 0 ? "dso_local " : "").Append(ir, from + own, Signature(item.Start) - from - own).Append('\n');
            }
        }

        foreach (var node in nodesHeld[part])
        {
            if (nodes.TryGetValue(node, out var line))
            {
                text.Append(ir, line.Start, line.End - line.Start);
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// The word that gives each thread a global of its own, with its model where one stands behind it, <c>thread_local(localexec)</c>, and the space
    /// after it; empty for a global of the process. It stands before the word <c>global</c> or <c>constant</c>, so that a text's bytes are not read.
    /// </summary>
    private string ThreadWord(Item item)
    {
        for (var at = NameEnd(item.Start) + " = ".Length; at < item.End;)
        {
            var end = ir.IndexOf(' ', at, item.End - at) + 1;
            var word = end > 0 ? ir[at..end] : "";
            if (word is "" or "global " or "constant " || word.StartsWith("thread_local", StringComparison.Ordinal))
            {
                return word.StartsWith('t') ? word : "";
            }

            at = end;
        }

        return "";
    }

    /// <summary>The text of an item its part holds, its linkage word at <paramref name="at"/>, <c>hidden</c> in its place where another part names it.</summary>
    private void Linked(StringBuilder text, Item item, int at)
    {
        var own = item is { Shared: true, Inlined: false } ? Own(at) : 0;
        text.Append(ir, item.Start, at - item.Start).Append(own > 0 ? "hidden " : "").Append(ir, at + own, item.End - at - own);
    }

    /// <summary>The length of the word at <paramref name="at"/> that makes a symbol its object's own, with the space after it, 0 where none stands there.</summary>
    private int Own(int at) =>
        OwnWords.FirstOrDefault(w => string.CompareOrdinal(ir, at, w, 0, w.Length) == 0)?.Length ?? 0;

    /// <summary>Where the parameters of the function at <paramref name="start"/> end, their closing parenthesis with them.</summary>
    private int Signature(int start)
    {
        var depth = 0;
        for (var at = NameEnd(ir.IndexOf('@', start)); ; at++)
        {
            switch (ir[at])
            {
                case '"':
                    at = ir.IndexOf('"', at + 1);
                    break;
                case '(':
                    depth++;
                    break;
                case ')' when --depth == 0:
                    return at + 1;
            }
        }
    }

    /// <summary>The name behind the <c>@</c> at <paramref name="at"/>, without the quotes it can stand in.</summary>
    private ReadOnlySpan<char> Name(int at) => ir.AsSpan(at + 1, NameEnd(at) - at - 1).Trim('"');

    /// <summary>Where the name ends whose <c>@</c> stands at <paramref name="at"/>.</summary>
    private int NameEnd(int at)
    {
        if (at + 1 < ir.Length && ir[at + 1] == '"')
        {
            return ir.IndexOf('"', at + 2) + 1;
        }

        var end = at + 1;
        while (end < ir.Length && (char.IsAsciiLetterOrDigit(ir[end]) || ir[end] is '.' or '_' or '$' or '-'))
        {
            end++;
        }

        return end;
    }

    private int Number(int at)
    {
        var number = 0;
        for (; at < ir.Length && char.IsAsciiDigit(ir[at]); at++)
        {
            number = checked((number * 10) + ir[at] - '0');
        }

        return number;
    }

    private int LineEnd(int at)
    {
        var end = ir.IndexOf('\n', at);
        return end < 0 ? ir.Length : end + 1;
    }
}
