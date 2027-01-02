using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;

namespace Kurz.Compiler.Emit;

/// <summary> Y26: what a build of <c>kurz test --coverage</c> counts, on LLVM's source-based coverage: the functions of the program's
/// own files, each with its counters and the texts they count, in the mapping <c>llvm-cov</c> reads. A function is one of the source:
/// every use of a generic one, and every program of a run with <c>mock</c> (Y9), counts into the one function, so the mapping is made
/// from the tree as the source writes it and is the same in each program. The top-level code is the function <c>main</c>, which no
/// test runs; the code of a keyword's template is the keyword's; a test, a <c>naked</c> function and the code of <c>std/</c> have no
/// counter.
/// <para>
/// Each statement, block and arm, each side of <c>c ? a : b</c> and each lambda's body has a counter of its own, and none is worked out from
/// others as clang does it, since every call can crash and every statement after it then stays unrun. A line with no code, blank or a comment, is
/// mapped as skipped, as clang maps it, and what stands between two texts on lines of their own is a gap with the count of the second.
/// </para>
/// </summary>
public sealed class Coverage
{
    /// <summary>A function the report counts: its name there, its first line in its file and the file, the count of its counters, the hash of its mapping and the mapping.</summary>
    public sealed record CountedFunction(string Name, string Unique, string File, int Line, int Counters, long Hash, byte[] Mapping);

    private readonly IReadOnlyList<SourcePart> parts;
    private readonly Dictionary<(int Start, int End), (int Function, int Counter)> counters;
    private readonly HashSet<int> reached = [];

    private Coverage(IReadOnlyList<SourcePart> parts, Dictionary<(int Start, int End), (int Function, int Counter)> counters)
    {
        this.parts = parts;
        this.counters = counters;
        Files = [.. parts.Select(f => Path.GetFullPath(f.Path ?? f.Name))];
        Names = [.. parts.Select(f => f.Name)];
    }

    /// <summary>The functions, in the order of the source.</summary>
    public IReadOnlyList<CountedFunction> Functions { get; private set; } = [];

    /// <summary>The files of the program by their full paths, in the order of <see cref="SourceText.Files"/>.</summary>
    public IReadOnlyList<string> Files { get; }

    /// <summary>The same files by their names in a compile error.</summary>
    public IReadOnlyList<string> Names { get; }

    /// <summary>The counter of each text, for the test that holds the emitter to them.</summary>
    internal IReadOnlyDictionary<(int Start, int End), (int Function, int Counter)> Counters => counters;

    /// <summary>The same functions for one program of the run, whose code has reached none of them.</summary>
    public Coverage Again() => new(parts, counters) { Functions = Functions };

    /// <summary>
    /// What the program counts, read from the tree its files gave, before a <c>mock</c> changes a copy of it. A text inside one of
    /// <paramref name="answered"/> (<see cref="SemanticModel.Answered"/>) is no code that runs, and counts as the text around it.
    /// </summary>
    public static Coverage Of(ProgramSyntax program, SourceText source, IReadOnlySet<(int Start, int End)> answered)
    {
        var made = new Coverage(source.Files, []);
        var bodies = Bodies(program);
        var spans = new SortedSet<(int Start, int Back)>(); // the end negated, so that a text stands before those inside it
        foreach (var statement in program.Statements.Concat(program.Keywords).SelectMany(WithMembers))
        {
            SyntaxCopy.Spans(statement, s =>
            {
                if (!answered.Any(a => a.Start <= s.Start && s.End <= a.End))
                {
                    spans.Add((s.Start, -s.End));
                }
            });
        }

        var tokens = source.Files.Select(f => new Lexer(source, new DiagnosticBag(), f).Lex().Where(t => t.Kind is not (TokenKind.Newline or TokenKind.EndOfFile)).ToList()).ToList();
        var taken = new HashSet<string>(StringComparer.Ordinal);
        var functions = new List<CountedFunction>();
        var all = spans.Select(s => (s.Start, End: -s.Back)).ToList();
        var inner = bodies.Where(b => b.Inner).Select(b => b.Extents[0]).Distinct().Order().ToList();
        foreach (var body in bodies.OrderBy(b => b.Extents[0].Start))
        {
            // F20: what a function declared in a block of this one holds is that function's
            var nested = body.Extents.SelectMany(e => Within(inner, e)).Where(e => !body.Whole || e != body.Extents[0]).ToList();
            var texts = body.Extents.SelectMany(e => Within(all, e)).Distinct().Where(t => !nested.Any(n => n.Start <= t.Start && t.End <= n.End)).ToList();
            if (body.Whole)
            {
                texts.Remove(body.Extents[0]);
                texts.Insert(0, body.Extents[0]);
            }

            if (texts.Count == 0)
            {
                continue;
            }

            var file = source.Files.Index().Last(f => f.Item.Start <= texts[0].Start).Index;
            var line = source.Place(source.LineOf(texts[0].Start)).Line;
            foreach (var (i, text) in texts.Index())
            {
                made.counters.TryAdd(text, (functions.Count, i));
            }

            var unique = body.Name;
            for (var more = 0; !taken.Add(unique); more++)
            {
                unique = string.Create(CultureInfo.InvariantCulture, $"{body.Name} ({source.Files[file].Name}:{line}{(more == 0 ? string.Empty : $":{more}")})");
            }

            var mapping = Mapping(source, file, texts, body.Whole, body.Inner, tokens[file]);
            functions.Add(new CountedFunction(body.Name, unique, source.Files[file].Name, line, texts.Count, Low(mapping), mapping));
        }

        made.Functions = functions;
        return made;
    }

    /// <summary>The counter of the text, whose function the code then reaches; null for a text the report does not count.</summary>
    internal (int Function, int Counter)? Reached(SourceSpan span)
    {
        if (span.Start < 0 || !counters.TryGetValue((span.Start, span.End), out var found))
        {
            return null;
        }

        reached.Add(found.Function);
        return found;
    }

    /// <summary>
    /// The counter of the program's start, in no mapping and so in no report. LLVM defines the word its continuous mode moves the counters by in a module
    /// that counts something, and without it a test that calls no counted function would leave no file, as one whose counts were lost.
    /// </summary>
    internal const string Start = $"call void @llvm.instrprof.increment(ptr {StartName}, i64 0, i32 1, i32 0)";

    private const string StartName = "@__profn_start";

    /// <summary>
    /// The globals of the module, as clang writes them for the mapping (LLVM's "Code Coverage Mapping Format"): a name for each function, a
    /// record for each with its mapping, the names of the files, and the list of the functions no code of this module reaches, whose
    /// names LLVM would leave out. Each record holds its function's own hash, one that nothing reaches too, since the first record of
    /// a name is the one <c>llvm-cov</c> takes.
    /// </summary>
    public IEnumerable<string> Globals(bool windows)
    {
        yield return $"{StartName} = private constant [9 x i8] c\"kurz test\"";
        var files = new List<byte>();
        List<string> names = [Path.TrimEndingDirectorySeparator(Path.GetFullPath(".")), .. Files]; // the first is the directory of the build
        Leb(files, (uint)names.Count);
        var text = new List<byte>();
        foreach (var name in names)
        {
            var bytes = Encoding.UTF8.GetBytes(name);
            Leb(text, (uint)bytes.Length);
            text.AddRange(bytes);
        }

        Leb(files, (uint)text.Count);
        Leb(files, 0); // the names are not compressed
        files.AddRange(text);
        byte[] listed = [.. files];

        foreach (var (i, f) in Functions.Index())
        {
            var name = Encoding.UTF8.GetByteCount(f.Unique);
            yield return $"@__profn_{Number(i)} = private constant [{Number(name)} x i8] c{IrModule.Quote(f.Unique)}";
        }

        foreach (var (i, f) in Functions.Index())
        {
            var type = $"<{{ i64, i32, i64, i64, [{Number(f.Mapping.Length)} x i8] }}>";
            yield return $"@__covrec_{Number(i)} = private constant {type} <{{ i64 {Number(Low(Encoding.UTF8.GetBytes(f.Unique)))}, i32 {Number(f.Mapping.Length)}, i64 {Number(f.Hash)}, "
                + $"i64 {Number(Low(listed))}, [{Number(f.Mapping.Length)} x i8] c{Quote(f.Mapping)} }}>, section \"{(windows ? ".lcovfun$M" : "__llvm_covfun")}\", align 8";
        }

        yield return $"@__llvm_coverage_mapping = private constant {{ {{ i32, i32, i32, i32 }}, [{Number(listed.Length)} x i8] }} {{ {{ i32, i32, i32, i32 }} {{ i32 0, i32 {Number(listed.Length)}, i32 0, i32 {Number(Version)} }}, "
            + $"[{Number(listed.Length)} x i8] c{Quote(listed)} }}, section \"{(windows ? ".lcovmap$M" : "__llvm_covmap")}\", align 8";
        var unreached = Enumerable.Range(0, Functions.Count).Where(i => !reached.Contains(i)).ToList();
        if (unreached.Count > 0)
        {
            yield return $"@__llvm_coverage_names = internal constant [{Number(unreached.Count)} x ptr] [{string.Join(", ", unreached.Select(i => $"ptr @__profn_{Number(i)}"))}]";
        }

        yield return $"@llvm.used = appending global [{Number(Functions.Count + 1)} x ptr] [{string.Join(", ", Enumerable.Range(0, Functions.Count).Select(i => $"ptr @__covrec_{Number(i)}").Append("ptr @__llvm_coverage_mapping"))}], section \"llvm.metadata\"";
        yield return "declare void @llvm.instrprof.increment(ptr, i64, i32, i32)";
    }

    /// <summary>The version of the mapping this writes, LLVM's <c>CovMapVersion::Version7</c>, which clang 23 writes.</summary>
    private const int Version = 6;

    /// <summary>A function of the source or code that stands in none, as the report names it: the texts that hold its code, one that is its whole declaration where <paramref name="Whole"/> says so.</summary>
    private sealed record Body(string Name, IReadOnlyList<(int Start, int End)> Extents, bool Whole, bool Inner = false);

    private static List<Body> Bodies(ProgramSyntax program)
    {
        var bodies = new List<Body>();
        var templates = program.Statements.OfType<FunctionDeclaration>().Where(f => f.Inner is { Template: true }).Select(f => (f.Span.Start, f.Span.End)).ToHashSet();
        var written = new HashSet<(int Start, int End)>(); // of a template read once for each set of parts left out
        foreach (var statement in program.Statements.Where(s => s is not TestDeclaration && !Checker.IsTopLevelCode(s)).Concat(program.Keywords))
        {
            Declared(statement, null);
        }

        var main = program.Statements.Where(s => Checker.IsTopLevelCode(s) && s.Span.Start >= 0).Select(s => (s.Span.Start, s.Span.End)).ToList();
        if (main.Count > 0)
        {
            bodies.Add(new Body("main", main, false));
        }

        return bodies;

        void Declared(Statement s, string? type)
        {
            switch (s)
            {
                case FunctionDeclaration { ExpressionBody: null, BlockBody: null }:
                    break; // an interface's, or a C function's
                case FunctionDeclaration { Inner: { Template: true } } f:
                    // F20, J7: counted where the template is declared, as the template is, and under its word, also where another template uses it
                    if (program.Keywords.Any(k => k.Span.Start <= f.Span.Start && f.Span.End <= k.Span.End && InnerFunctions.Traced(f.Name).StartsWith($"{k.Word}.", StringComparison.Ordinal))
                        && written.Add((f.Span.Start, f.Span.End)))
                    {
                        Whole(f, f.Name, true);
                    }

                    break;
                case FunctionDeclaration { Inner: { } inner } f when inner.InTest || templates.Contains((f.Span.Start, f.Span.End)):
                    break; // F20: of a test, which is no code of the program, and of a template at a use, which adds to the counters of the template's
                case FunctionDeclaration f when f.Modifiers.HasFlag(Modifiers.Naked):
                    break; // R12: its code is the assembly it writes, and nothing else
                case FunctionDeclaration f:
                    Whole(f, type is null ? f.Name : $"{type}.{f.Name}", f.Inner is not null);
                    break;
                case ConstructorDeclaration c:
                    Whole(c, type ?? c.Name);
                    break;
                case KeywordDeclaration k:
                    Whole(k, k.Word);
                    break;
                case TypeDeclaration t:
                    var name = t.Target is NamedType target ? target.Name : t.Name;
                    foreach (var member in t.Members ?? [])
                    {
                        Declared(member, name);
                    }

                    Loose(t, name);
                    break;
                case FieldDeclaration f:
                    Loose(f, type is null ? f.Name : $"{type}.{f.Name}");
                    break;
                case RunValueDeclaration r:
                    Loose(r, r.Declaration.Name);
                    break;
                case VariableDeclaration v:
                    Loose(v, v.Name);
                    break;
                case CacheDeclaration c:
                    Loose(c, c.Name);
                    break;
            }
        }

        void Whole(Statement s, string name, bool inner = false)
        {
            if (s.Span.Start >= 0)
            {
                bodies.Add(new Body(Folders.Bare(name), [(s.Span.Start, s.Span.End)], true, inner)); // F10: a report names the file beside it
            }
        }

        // the lambdas and the blocks of a declaration that is no function: a field's value, the `on crash` of an actor
        void Loose(Statement s, string name)
        {
            var texts = new List<(int Start, int End)>();
            SyntaxCopy.Spans(s, span => texts.Add((span.Start, span.End)));
            texts.RemoveAll(t => t.Start < s.Span.Start || t.End > s.Span.End); // the text of a keyword it uses is the keyword's
            texts.RemoveAll(t => t == (s.Span.Start, s.Span.End) || texts.Any(o => o != t && o != (s.Span.Start, s.Span.End) && o.Start <= t.Start && t.End <= o.End));
            if (texts.Count > 0)
            {
                bodies.Add(new Body(Folders.Bare(name), [.. texts.Distinct().Order()], false));
            }
        }
    }

    private static IEnumerable<Statement> WithMembers(Statement s) => s switch
    {
        TestDeclaration => [],
        TypeDeclaration { Members: { } members } => members.SelectMany(WithMembers).Prepend(s),
        _ => [s],
    };

    /// <summary>The texts, in their order, that stand inside <paramref name="extent"/> or are it.</summary>
    private static IEnumerable<(int Start, int End)> Within(List<(int Start, int End)> all, (int Start, int End) extent)
    {
        var low = 0;
        for (var high = all.Count; low < high;)
        {
            var middle = (low + high) / 2;
            (low, high) = all[middle].Start < extent.Start ? (middle + 1, high) : (low, middle);
        }

        return all.Skip(low).TakeWhile(t => t.Start < extent.End).Where(t => t.End <= extent.End);
    }

    /// <summary>The mapping of a function whose counter i counts text i: one file, no expression, and the regions in the order of their starts.</summary>
    private static byte[] Mapping(SourceText source, int file, List<(int Start, int End)> texts, bool whole, bool inner, List<Token> tokens)
    {
        var regions = new List<(int Line, int Column, int LastLine, int LastColumn, int Counter, Kind Kind)>();
        foreach (var (i, (start, end)) in texts.Index())
        {
            var (line, column) = At(start);
            var (lastLine, lastColumn) = At(end);
            regions.Add((line, column, lastLine, lastColumn, i, Kind.Code));

            // what stands between the token before it, on a line before its own, and the text counts as the text does, so that its line
            // shows its own count and not that of what is around it
            var before = Before(tokens, start);
            if (before is not null && (whole ? inner || texts[0].Start < before.End : texts.Any(t => t.Start < before.End && end <= t.End && t != (start, end))) && At(before.End) is var (from, after) && from < line)
            {
                regions.Add((from, after, line, column, i, Kind.Gap));
            }
        }

        foreach (var (first, last) in Empty(source, texts, tokens))
        {
            regions.Add((first, 0, last, 0, 0, Kind.Skipped)); // the columns 0 and 0 stand for whole lines
        }

        var data = new List<byte>();
        Leb(data, 1); // one file
        Leb(data, (uint)file + 1); // the first name is the directory's
        Leb(data, 0); // no expression
        Leb(data, (uint)regions.Count);
        var lineBefore = 0;
        foreach (var r in regions.OrderBy(r => (r.Line, r.Column)).ThenByDescending(r => (r.LastLine, r.LastColumn)).ThenBy(r => r.Kind))
        {
            Leb(data, r.Kind == Kind.Skipped ? (uint)Kind.Skipped << 3 : ((uint)r.Counter << 2) | 1); // a counter's number, tagged 1
            Leb(data, (uint)(r.Line - lineBefore));
            Leb(data, (uint)r.Column);
            Leb(data, (uint)(r.LastLine - r.Line));
            Leb(data, (uint)r.LastColumn | (r.Kind == Kind.Gap ? 1u << 31 : 0));
            lineBefore = r.Line;
        }

        return [.. data];

        // the line in the file and the column in bytes, as LLVM counts it, both from 1
        (int Line, int Column) At(int offset)
        {
            var line = source.LineOf(offset);
            return (source.Place(line).Line, Encoding.UTF8.GetByteCount(source.Text.AsSpan(source.Start(line)..offset)) + 1);
        }
    }

    /// <summary>What a region of the mapping is, by LLVM's number for it.</summary>
    private enum Kind
    {
        Code = 0,
        Skipped = 2,
        Gap = 3,
    }

    /// <summary>The last token that ends at or before the offset.</summary>
    private static Token? Before(List<Token> tokens, int offset)
    {
        var low = 0;
        for (var high = tokens.Count; low < high;)
        {
            var middle = (low + high) / 2;
            (low, high) = tokens[middle].Offset < offset ? (middle + 1, high) : (low, middle);
        }

        return low == 0 ? null : tokens[low - 1];
    }

    /// <summary>The runs of lines inside the texts on which no token stands, each by its first line in the file and its last.</summary>
    private static IEnumerable<(int First, int Last)> Empty(SourceText source, List<(int Start, int End)> texts, List<Token> tokens)
    {
        var end = 0;
        foreach (var text in texts)
        {
            if (text.End <= end)
            {
                continue; // inside the one before it
            }

            end = text.End;
            var line = source.LineOf(text.Start);
            foreach (var token in tokens.SkipWhile(t => t.Offset < text.Start).TakeWhile(t => t.Offset < text.End))
            {
                var at = source.LineOf(token.Offset);
                if (at > line + 1)
                {
                    yield return (source.Place(line + 1).Line, source.Place(at - 1).Line);
                }

                line = source.LineOf(token.End);
            }
        }
    }

    private static void Leb(List<byte> data, uint value)
    {
        for (; value >= 0x80; value >>= 7)
        {
            data.Add((byte)(value | 0x80));
        }

        data.Add((byte)value);
    }

#pragma warning disable CA5351 // LLVM names a function and a list of files by the low half of its MD5: a name, and no secret
    private static long Low(byte[] data) => BinaryPrimitives.ReadInt64LittleEndian(MD5.HashData(data));
#pragma warning restore CA5351

    private static string Quote(byte[] data) => $"\"{string.Concat(data.Select(b => "\\" + b.ToString("X2", CultureInfo.InvariantCulture)))}\"";

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
}
