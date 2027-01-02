using System.Security.Cryptography;
using System.Text;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;

namespace Kurz.Compiler.Build;

/// <summary>
/// What each test of a program reaches (chapter 20, Y23), as one text for each test (<see cref="Of"/>): where two programs give a test the
/// same text, no change between them can change its result. It is the one place that decides that.
/// A piece is one statement of the top level, held by its tokens, without its comments and its lines. A piece uses every function and type
/// whose name its tokens hold, whatever the name means there, and a name of an interface or a base uses every type that names it as its own:
/// so too many pieces are taken where a name is common, and a call through a function value, an interface, an override or a message
/// reaches each function it can run, since the value it goes through was made by code that names the function or its type.
/// Read without a name are what the program's start computes before every test, and what no name reaches (<see cref="Always"/>).
/// </summary>
internal sealed class Reach
{
    /// <summary>The names by which code gets a crash and with it the line and the file that raised it (U30, U46), so that a moved line can change what it computes.</summary>
    private static readonly string[] Placing = ["attempt", "crash", "Crashed", "Place"];

    /// <summary>The names by which code reads a file or a folder or runs a program, each of which can read the program's own files as text, by a path made as it runs.</summary>
    private static readonly string[] Reading = ["File", "Directory", "Command"];

    private sealed record Piece(string File, string Folder, int First, int Last, Statement? Statement, string Text, string Lines, IReadOnlySet<string> Names, bool ReadsSources)
    {
        /// <summary>The names by which other pieces use this one.</summary>
        public IEnumerable<string> Declares => Statement switch
        {
            FunctionDeclaration f => [f.Name],
            KeywordDeclaration k => [k.Word],
            TypeDeclaration t => [t.Name, .. t.Bases.Select(b => b.Type).Append(t.Target).OfType<NamedType>().Select(n => n.Name)],
            _ => [],
        };

        /// <summary>
        /// Whether every test uses the piece: a value for the run, a cache, whose bounds the start computes, a use that declares a name (J17),
        /// a list that uses fill and their entries (J12), state outside a function, the functions of a C library, and any other statement
        /// that is neither a function, a type, a test nor top-level code, which a test does not run and nothing it calls reads (Y2, F16).
        /// </summary>
        public bool Always => Statement is not (null or FunctionDeclaration or TypeDeclaration or KeywordDeclaration or TestDeclaration)
            && (!Checker.IsTopLevelCode(Statement) || Statement is VariableDeclaration { Value: null });
    }

    private readonly SourceText source;
    private readonly List<Piece> pieces = [];
    private readonly Dictionary<string, List<int>> declaring = new(StringComparer.Ordinal);
    private readonly int[]?[] used;

    /// <summary>The pieces of <paramref name="source"/>, a program the checker accepted.</summary>
    public Reach(SourceText source)
    {
        this.source = source;
        var tops = Parser.Parse(source, new DiagnosticBag()).Tops;
        var next = 0;
        foreach (var part in source.Files)
        {
            var tokens = new Lexer(source, new DiagnosticBag(), part).Lex();
            for (var at = 0; next < tops.Count && tops[next].Offset <= part.End; next++)
            {
                var end = next + 1 < tops.Count && tops[next + 1].Offset <= part.End ? tops[next + 1].Offset : int.MaxValue;
                var from = at;
                while (at < tokens.Count && tokens[at].Offset < end)
                {
                    at++;
                }

                pieces.Add(Read(part.Name, part.Folder, tokens.Skip(from).Take(at - from), line => source.Place(line).Line, tops[next].Statement));
            }
        }

        foreach (var (i, piece) in pieces.Index())
        {
            foreach (var name in piece.Declares.Distinct())
            {
                (declaring.TryGetValue(name, out var those) ? those : declaring[name] = []).Add(i);
            }
        }

        used = new int[pieces.Count][];
    }

    /// <summary>
    /// The text of what <paramref name="test"/> reaches, a hash in hexadecimal: its own piece and its row, or the text of a sample of
    /// documentation, and every piece they use, through the pieces those use, in the order of the source. The lines of all of them stand in
    /// it where one can read a crash's place, and the whole source where one can read a file of the program, or the sample expects an error
    /// (Y19). A test whose piece is not found gets a text no other has, so that it runs.
    /// </summary>
    public string Of(TestEntry test)
    {
        ArgumentNullException.ThrowIfNull(test);
        var file = test.File ?? source.Name;
        var own = test.Sample is { } sample
            ? Read(file, source.Files.FirstOrDefault(f => f.Name == file)?.Folder ?? string.Empty, new Lexer(SourceText.FromString(file, sample.Text), new DiagnosticBag()).Lex(), line => sample.Line + line, null)
            : pieces.Find(p => p.Statement is TestDeclaration && p.File == file && p.First <= test.Line && test.Line <= p.Last);
        if (own is null)
        {
            return Guid.NewGuid().ToString("N");
        }

        var reached = Reached(own);
        List<string> texts = test.Sample is { } s
            ? ["sample", own.Folder, .. pieces.Where(p => p.File == file && p.Statement is UseStatement).Select(p => p.Text), s.Text, s.ErrorId ?? string.Empty, s.Problem ?? string.Empty]
            : ["test", file, test.Written, own.Text];
        texts.AddRange(reached.SelectMany(p => new[] { p.Statement is UseStatement ? p.File : p.Folder, p.Text })); // F10: a name means what its folder and its file's `use` lines give it
        if (reached.Prepend(own).Any(p => Placing.Any(p.Names.Contains)))
        {
            texts.AddRange(reached.Prepend(own).Select(p => p.Lines));
        }

        if (test.Sample?.ErrorId is not null || reached.Prepend(own).Any(p => p.ReadsSources))
        {
            texts.AddRange(source.Files.SelectMany(f => new[] { f.Name, source.Text[f.Start..f.End] }).Append(source.Project ?? string.Empty));
        }

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var text in texts)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            hash.AppendData(BitConverter.GetBytes(bytes.Length)); // so that no two lists of texts are one run of bytes
            hash.AppendData(bytes);
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private List<Piece> Reached(Piece own)
    {
        var met = new bool[pieces.Count];
        var open = new Stack<int>(Used(own.Names).Concat(Enumerable.Range(0, pieces.Count).Where(i => pieces[i].Always)));
        while (open.TryPop(out var i))
        {
            if (!met[i])
            {
                met[i] = true;
                foreach (var next in used[i] ??= [.. Used(pieces[i].Names)])
                {
                    open.Push(next);
                }
            }
        }

        return [.. pieces.Where((_, i) => met[i])];
    }

    private IEnumerable<int> Used(IReadOnlySet<string> names) => names.SelectMany(n => declaring.GetValueOrDefault(n) ?? []).Distinct();

    /// <summary>
    /// The piece of <paramref name="tokens"/>. A space stands in its text where one or a comment stands in the source, since the text of a
    /// failed <c>check</c> has one there (Y6), and a line break, which can end a statement (L2), once for all in a row.
    /// </summary>
    private static Piece Read(string file, string folder, IEnumerable<Token> tokens, Func<int, int> lineOf, Statement? statement)
    {
        var text = new StringBuilder();
        var lines = new List<int>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        var end = 0;
        var sources = false;
        foreach (var token in tokens.Where(t => t.Kind != TokenKind.EndOfFile))
        {
            if (token.Kind == TokenKind.Newline)
            {
                if (text.Length > 0 && text[^1] != '\n')
                {
                    text.Append('\n');
                }

                continue;
            }

            if (text.Length > 0 && text[^1] != '\n' && token.Offset > end)
            {
                text.Append(' ');
            }

            text.Append(token.Text);
            lines.Add(lineOf(token.Line));
            end = token.Offset + token.Text.Length;
            if (token.Kind == TokenKind.Name)
            {
                names.Add(token.Text);
            }
            else if (token.Kind == TokenKind.StringLiteral)
            {
                names.UnionWith(Words(token.Text)); // a hole holds code (L6)
                sources |= token.Text.Contains(".kz", StringComparison.OrdinalIgnoreCase);
            }
        }

        return new Piece(file, folder, lines.FirstOrDefault(), lines.LastOrDefault(), statement, text.ToString().TrimEnd('\n'), $"{file}:{string.Join(',', lines)}", names, sources || Reading.Any(names.Contains));
    }

    /// <summary>Each run of letters, digits and <c>_</c> in a text, and one after a backslash without its first letter too, which can be the escape's.</summary>
    private static IEnumerable<string> Words(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            var start = i;
            while (i < text.Length && (char.IsAsciiLetterOrDigit(text[i]) || text[i] == '_'))
            {
                i++;
            }

            if (i > start)
            {
                yield return text[start..i];
                if (start > 0 && text[start - 1] == '\\')
                {
                    yield return text[(start + 1)..i];
                }
            }
        }
    }
}
