using System.Globalization;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Text;

namespace Kurz.Compiler.Syntax;

/// <summary>
/// Keywords that transform code (record section 9, chapter 21). A declaration, <c>keyword repeat &lt;int times&gt; &lt;block body&gt; { ... }</c>,
/// stands at the top level of a file (J1) and is read before the file's statements, its pattern (J2) and then its template, so that a use
/// can stand before it and in another keyword's template. A use stands where a statement does and matches the pattern (J3); the parser
/// puts the block its template fills in its place (J4). The template is read again from its tokens at each use: every token stands on
/// the use's line, so that an error inside the expansion points at the use (record section 9, rule 4), and every name the template
/// declares is renamed to one no identifier of the file holds, so that the use's names and the template's never meet (J7, rule 6). An
/// expression slot is bound once, in front, to a variable of the slot's type (J5); a block slot is the use's block, and its jumps act on
/// the function and the loop around the use (J6).
/// </summary>
public sealed partial class Parser
{
    /// <summary>J8: the depth of keywords used inside expansions (record section 9).</summary>
    public const int KeywordDepthLimit = 64;

    /// <summary>
    /// J9: the words the parser reads as forms where a statement starts, which no keyword can be declared as, beside the core words of L18
    /// and the types of L19, and the words of the keywords of <c>std/</c> (<see cref="StdKeywordWords"/>), which no keyword can be declared
    /// as either, as another keyword (rule 8).
    /// </summary>
    private static readonly HashSet<string> StatementWords =new HashSet<string>(StringComparer.Ordinal)
    {
        "keyword", "within", "without", "test", "check", "advance", "mock", "const", "attempt", "fail", "retry", "every", "restart", "stop", "escalate", "parallel", "allow",
    };

    /// <summary> J9, J14, J15: the words of the keywords of <c>std/</c>, <c>retry</c> (J14; record section 9) and <c>every</c> (J15),
    /// which are no names in any file.
    /// </summary>
    internal static readonly HashSet<string> StdKeywordWords = new(StringComparer.Ordinal) { "retry", "every" };

    /// <summary> J14: what a name that the template of a keyword of <c>std/</c> reads and does not declare stands as at a use, a
    /// function of <c>std/</c> that no file names and that needs no <c>pub</c> (record section 9): a spelling no token of a file
    /// has, so that no name of the file takes it.
    /// </summary>
    internal const string StdName = "std/";

    /// <summary>
    /// J7, F10: what stands between a name that a template reads and does not declare and the line of its keyword, at a use in another file
    /// of a project with folders: the name is one that the keyword's file sees, which <see cref="Semantics.Folders"/> finds. No token of a
    /// file holds it, and the name keeps its first character, by which an arm tells a type.
    /// </summary>
    internal const char SeenFrom = '\u0002';

    /// <summary>J14: the keywords the file of <c>std/</c> declares, read once from it, which every other file uses as its own.</summary>
    private static readonly Lazy<IReadOnlyList<Keyword>> StdKeywords = new(ReadStdKeywords);

    /// <summary>J14: the declarations of <see cref="StdKeywords"/>, whose free names are <c>std/</c>'s and no file's (<see cref="StdName"/>).</summary>
    private static readonly Lazy<IReadOnlyList<KeywordDeclaration>> StdDeclarations =
        new(() => [.. StdKeywords.Value.Select(k => k.Declaration with { Free = new Dictionary<string, int>() })]);

    private static IReadOnlyList<Keyword> ReadStdKeywords()
    {
        using var timed = Timings.In(Phase.Parse); // `kurz build --timings` (section 2): `std/` in the rows of the program
        var file = Runtime.Files.Single(f => f.Path == "std/std.kz");
        var bag = new DiagnosticBag();
        var source = SourceText.FromBytes(file.Path, file.Bytes, out var invalid) ?? throw new InvalidOperationException($"std/std.kz: {invalid}");
        var parser = new Parser(source, new Lexer(source, bag).Lex(), bag) { stdFile = true };
        parser.ReadKeywords(); // an error of a declaration is the runtime's check's to report, with the file's other errors
        return [.. parser.table.ByWord.Values];
    }

    /// <summary> J9: a word of a keyword of <c>std/</c>, or of a keyword a file of the program declares, where a name stands is <c>reserved-word</c>,
    /// the two in the same places (record section 9), and the word stands as the name, so that the rest is read (E1).
    /// </summary>
    private void NoKeywordName(Token token, string what)
    {
        if (token.Kind != TokenKind.Name)
        {
            return;
        }

        if (StdKeywordWords.Contains(token.Text))
        {
            Report(ErrorIds.ReservedWord, token.Line, $"`{token.Text}` is the word of a keyword of `std/`, and cannot be {what} (J9, J14)");
        }
        else if (table.ByWord.TryGetValue(token.Text, out var keyword))
        {
            // F10: the uses in every file of a program read it, and the text names the place where the declaration stands in another one
            var here = source.Place(keyword.Word.Line).File == source.Place(token.Line).File;
            var declared = here ? "a keyword this file declares" : $"a keyword declared at {source.Lined(keyword.Word.Line)}";
            Report(ErrorIds.ReservedWord, token.Line, $"`{token.Text}` is {declared}, and cannot be {what} (J9)");
        }
    }

    private KeywordTable table = KeywordTable.None;
    private Func<IReadOnlyList<Token>, IReadOnlyList<Token>>? expansion; // J4: how the tokens of a hole of the template being read stand at the use
    private int home; // S43: the line of the keyword whose template this parser reads at a use, 0 elsewhere
    private int expansionDepth; // J8: the templates being read around the cursor
    private Keyword? reading; // J17: the keyword whose template this parser reads where it is declared, null elsewhere
    private bool file; // the parser of the file's own tokens, whose indexes the table's declarations name
    private bool stdFile; // J14: the parser of the file of `std/`, which declares the keywords of `std/`
    private bool stdTemplate; // Y21: the parser of a template of `std/` at a use, whose tokens stand in another text than the file's

    [GeneratedRegex(@"[\p{L}_][\p{L}\p{N}_]*")]
    private static partial Regex Identifier();

    /// <summary>The keywords of one file, by their word and by the index of their declaration's first token, and the names an expansion takes.</summary>
    private sealed class KeywordTable(string text)
    {
        public static readonly KeywordTable None = new(string.Empty);

        private HashSet<string>? names;
        private int count;

        public Dictionary<string, Keyword> ByWord { get; } = new(StringComparer.Ordinal);

        public Dictionary<int, Keyword> ByStart { get; } = new();

        /// <summary>Each name an expansion took, to the name its template wrote: <c>attempt_3</c> to <c>attempt</c>.</summary>
        public Dictionary<string, string> Taken { get; } = new(StringComparer.Ordinal);

        /// <summary>J12: the lists the keywords' <c>into</c> clauses name, which a declaration with its type and no value takes.</summary>
        public HashSet<string> Lists { get; } = new(StringComparer.Ordinal);

        /// <summary>
        /// J12: the entries each list takes, by the index of the use's first token, so that the order is the uses' and a use read again by a
        /// speculative parse puts its entry in the same place.
        /// </summary>
        public Dictionary<string, SortedDictionary<int, KeywordExpression>> Entries { get; } = new(StringComparer.Ordinal);

        /// <summary>J7: the names taken for the name slots that a use in the file's own text, or in a template's where it is declared, leaves out.</summary>
        public HashSet<string> LeftOut { get; } = new(StringComparer.Ordinal);

        /// <summary>J7: a name that no identifier of the file holds and no expansion took before, <c>attempt_3</c>.</summary>
        public string Fresh(string name)
        {
            names ??= Identifier().Matches(text).Select(m => m.Value).ToHashSet(StringComparer.Ordinal);
            while (true)
            {
                count++;
                var fresh = $"{name}_{count}";
                if (names.Add(fresh))
                {
                    Taken[fresh] = name;
                    return fresh;
                }
            }
        }
    }

    /// <summary>
    /// Gives the bag each name the file's expansions took, so that a diagnostic names it as the template wrote it (J7; record section 9,
    /// rule 4): an error inside an expansion points at what the developer wrote, at the use's line.
    /// </summary>
    private void HandTaken()
    {
        foreach (var (fresh, written) in table.Taken)
        {
            diagnostics.Took(fresh, written, table.LeftOut.Contains(fresh));
        }
    }

    /// <summary>A declared keyword: its tokens as the file has them, its pattern and its template once read, and what its template does with its slots.</summary>
    private sealed class Keyword
    {
        public required Token Word { get; init; }

        public required SourceText Source { get; init; } // the text its tokens stand in, `std/`'s for a keyword of `std/` (J14)

        public bool Std { get; init; } // J14: a keyword of `std/`, whose template's free names are `std/`'s (StdName)

        public required int Start { get; init; } // the index of `keyword` among the file's tokens

        public required int Close { get; init; } // the index of the template's `}`

        public required Token Open { get; init; }

        public required Token CloseToken { get; init; }

        public required IReadOnlyList<Token> PatternTokens { get; init; } // with an end of file

        public required List<Token> TemplateTokens { get; init; } // between the braces

        public Token? Into { get; init; } // J12: the name of the list after `into`, between the pattern and the template

        public IReadOnlyList<KeywordElement> Pattern { get; set; } = [];

        public Block? Template { get; set; }

        public bool Broken { get; set; } // an error of the declaration was reported: a use reads its slots and stands as an empty block (E1)

        public bool Unread { get; set; } // its pattern was not read: a use is passed over to the end of its statement and stands as an empty block (E1)

        public bool EndsInNoExpression { get; set; } // J12: broken as its template with `into` ends in no expression, which leaves a use as an expression its own `keyword-entry`

        public HashSet<string> Functions { get; } = new(StringComparer.Ordinal); // F20: the functions its blocks declare, whose parameters are names of the template too

        public Dictionary<string, int> Free { get; } = new(StringComparer.Ordinal); // J7: the names the template reads and does not declare, each at its first line

        public HashSet<string> Types { get; } = new(StringComparer.Ordinal); // J7: the names the template writes where a type stands, but for its slots

        public int State { get; set; } // 0: the template is unread, 1: being read, 2: read

        public HashSet<string> Binders { get; } = new(StringComparer.Ordinal); // the names the template declares, renamed at each use (J7)

        public HashSet<string> Reads { get; } = new(StringComparer.Ordinal); // the name slots the template reads and does not declare (J7)

        public List<string> Declares { get; } = []; // J17: the name slots the template declares at its own outermost level, whose names a use at the top level of a file declares there

        public HashSet<string> InLoop { get; } = new(StringComparer.Ordinal); // the block slots the template puts inside a loop of its own (J6)

        public List<(int Open, int Close, KeywordOptional Part)> Groups { get; } = []; // J2: the template's groups, by the indexes of their `[` and `]`

        public List<(string LeftOut, IReadOnlySet<string> Unbound, Block Template)> Omissions { get; } = []; // J2: the template read with each set of parts left out

        public KeywordDeclaration Declaration => new(Word.Line, Word.Text, Pattern, Template ?? new Block(Open.Line, [], CloseToken.Line)) { Free = Free, Reads = Reads, Fills = Into is not null, Omissions = Omissions, Broken = Broken || Unread, Span = Text };

        /// <summary>Y26: the text of the declaration, <see cref="SourceSpan.None"/> for one of <c>std/</c>.</summary>
        public SourceSpan Text => Std ? SourceSpan.None : new SourceSpan(Word.Offset, CloseToken.End);
    }

    internal static IEnumerable<KeywordSlot> Slots(IReadOnlyList<KeywordElement> pattern) =>
        pattern.SelectMany(e => e switch
        {
            KeywordSlot slot => [slot],
            KeywordOptional optional => Slots(optional.Elements),
            _ => Enumerable.Empty<KeywordSlot>(),
        });

    /// <summary>
    /// J1: every declaration at the top level of the file, <c>keyword</c> first on its line, then the keyword's word on that line and a
    /// <c>{</c> after the pattern there; each word registered (J9), each pattern read (J2), then each template (J4).
    /// </summary>
    private List<KeywordDeclaration> ReadKeywords()
    {
        file = true;
        table = new KeywordTable(source.Text);
        if (!stdFile)
        {
            foreach (var keyword in StdKeywords.Value)
            {
                table.ByWord[keyword.Word.Text] = keyword; // J14: a keyword of `std/` reaches every file, as the types of the prelude do (W1)
            }
        }

        var found = new List<Keyword>();
        var depth = 0;
        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (token.Kind == TokenKind.EndOfFile)
            {
                depth = 0; // F10: a bracket one file leaves open hides no declaration of the file after it
                continue;
            }

            if (token.Kind is TokenKind.LeftParen or TokenKind.LeftBracket or TokenKind.LeftBrace)
            {
                depth++;
                continue;
            }

            if (token.Kind is TokenKind.RightParen or TokenKind.RightBracket or TokenKind.RightBrace)
            {
                depth = Math.Max(0, depth - 1);
                continue;
            }

            if (depth != 0 || token is not { Kind: TokenKind.Name, Text: "keyword" } || (i > 0 && tokens[i - 1].Kind is not (TokenKind.Newline or TokenKind.EndOfFile))
                || tokens[i + 1].Kind is not (TokenKind.Name or TokenKind.Keyword) || tokens[i + 1].Line != token.Line)
            {
                continue;
            }

            var open = i + 2;
            while (tokens[open].Kind is not (TokenKind.LeftBrace or TokenKind.Newline or TokenKind.EndOfFile))
            {
                open++;
            }

            var close = open + 1;
            for (var braces = 1; tokens[open].Kind == TokenKind.LeftBrace && tokens[close].Kind != TokenKind.EndOfFile; close++)
            {
                braces += tokens[close].Kind switch { TokenKind.LeftBrace => 1, TokenKind.RightBrace => -1, _ => 0 };
                if (braces == 0)
                {
                    break;
                }
            }

            if (tokens[open].Kind != TokenKind.LeftBrace || tokens[close].Kind != TokenKind.RightBrace)
            {
                continue; // the statement's parse says what is missing (TryKeyword)
            }

            // J12: `into routes` after the pattern names the list the uses add to, and is no part of the pattern (record section 9)
            var into = open - 2 >= i + 2 && tokens[open - 2] is { Kind: TokenKind.Name, Text: "into" } && tokens[open - 1].Kind == TokenKind.Name
                ? tokens[open - 1]
                : null;
            var patternEnd = into is null ? open : open - 2;
            found.Add(new Keyword
            {
                Word = tokens[i + 1],
                Source = source,
                Std = stdFile,
                Start = i,
                Close = close,
                Open = tokens[open],
                CloseToken = tokens[close],
                PatternTokens = [.. tokens.Skip(i + 2).Take(patternEnd - i - 2), new Token(TokenKind.EndOfFile, string.Empty, tokens[open].Line, tokens[open].Offset)],
                TemplateTokens = tokens.Skip(open + 1).Take(close - open - 1).ToList(),
                Into = into,
            });
            if (into is not null)
            {
                table.Lists.Add(into.Text);
            }
            i = close;
        }

        foreach (var keyword in found)
        {
            table.ByStart[keyword.Start] = keyword;
            var word = keyword.Word.Text;
            if (StdKeywordWords.Contains(word) && !stdFile)
            {
                Report(ErrorIds.KeywordRedefined, keyword.Word.Line, $"`{word}` is the word of a keyword of `std/`, and no file declares it again (J9, J14)");
                keyword.Broken = true;
            }
            else if (word is "cache" or "cached")
            {
                // J16: the words of the forms, which no keyword takes, so that a file's keyword and the forms never meet, with J9's id for
                // the word of a form (record section 9)
                var form = word == "cache" ? "a cache's declaration" : "a cache's use";
                Report(ErrorIds.KeywordRedefined, keyword.Word.Line, $"`{word}` is the word of a form of the language, {form}, and no keyword can be declared as it (J16, J9)");
                keyword.Broken = true;
            }
            else if (!StdKeywordWords.Contains(word) && (keyword.Word.Kind == TokenKind.Keyword || CoreWords.IsReserved(word) || StatementWords.Contains(word)))
            {
                Report(ErrorIds.KeywordRedefined, keyword.Word.Line, $"`{word}` is a word of the language, and no keyword can be declared as it (J9)");
                keyword.Broken = true;
            }
            else if (!table.ByWord.TryAdd(word, keyword))
            {
                Report(ErrorIds.KeywordRedefined, keyword.Word.Line, $"`{word}` is a keyword already: a keyword cannot be declared again (J9)");
                keyword.Broken = true;
            }
        }

        foreach (var keyword in found.Where(k => !k.Broken))
        {
            keyword.Pattern = ReadPattern(keyword);
        }

        foreach (var keyword in found.Where(k => !k.Broken))
        {
            ReadTemplate(keyword);
        }

        foreach (var keyword in found.Where(k => k is { Into: not null, Broken: false }))
        {
            // J12: the template's value is the entry, so a template with `into` ends in an expression, `keyword-place` at the declaration
            // with J11's text where it ends in a declaration, a loop or a block slot (record section 9); a use of it as an
            // expression reports its own `keyword-entry` beside it
            if (EndingInValue(keyword.Template!).Statements is not [.., ExpressionStatement])
            {
                Declared(ErrorIds.KeywordPlace, keyword.Word.Line, $"`{keyword.Word.Text}` cannot stand as an expression: its template ends in no expression (J11)");
                keyword.Broken = true;
                keyword.EndsInNoExpression = true;
            }
        }

        return found.Select(k => k.Declaration).ToList();
    }

    /// <summary> J12: each list a keyword's <c>into</c> names, declared at the top level of the file with its type and no value (record section 9),
    /// takes the entries of the uses in the order they stand, as a list literal of the uses' values, which the checker holds
    /// to values the build computes and the emitter lays out as constant data (<c>Emitter.EntryList</c>). The list is a <c>List</c> of
    /// the entries' type and read-only: a <c>mut</c> on it, another type, a list declared with a value and a list the file does not
    /// declare are <c>keyword-entry</c> (assumed: the build's reading, its id that of the list J12 names).
    /// </summary>
    private List<Statement> FillLists(List<Statement> statements)
    {
        var filled = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<Statement>(statements.Count);
        foreach (var s in statements)
        {
            if (s is not VariableDeclaration { Filled: true } v)
            {
                result.Add(s);
                continue;
            }

            filled.Add(v.Name); // a second declaration of the name is the checker's `redeclared`

            if (v.Mut)
            {
                Report(ErrorIds.KeywordEntry, v.Line, $"`{v.Name}` is a list keywords fill, which is read-only: it is declared with no `mut` (J12)");
            }

            if (v.Type is not NamedType { Name: "List", TypeArguments: [_] })
            {
                Report(ErrorIds.KeywordEntry, v.Line, $"`{v.Name}` is a list keywords fill, declared as a `List` of its entries' type, `List<T> {v.Name}` (J12)");
                result.Add(v); // no value: the checker declares it unreadable, and its uses report nothing more (E1)
                continue;
            }

            IReadOnlyList<Expression> entries = table.Entries.TryGetValue(v.Name, out var e) ? [.. e.Values] : [];
            result.Add(v with { Value = new ListLiteral(v.Line, entries) });
        }

        foreach (var keyword in table.ByWord.Values.Where(k => k is { Into: not null, Broken: false } && !filled.Contains(k.Into.Text)))
        {
            var list = keyword.Into!.Text;
            var declared = statements.Any(s => s is VariableDeclaration { Name: var n } && n == list || s is AssignOrDeclare { Name: var m } && m == list);
            Report(ErrorIds.KeywordEntry, keyword.Into.Line, declared
                ? $"`{keyword.Word.Text}` adds to `{list}`, which is declared with a value: a list keywords fill is declared with its type and no value, `List<T> {list}` (J12)"
                : $"`{keyword.Word.Text}` adds to `{list}`, which no file of the program declares: a list keywords fill is declared at the top level of a file with its type and no value, `List<T> {list}` (J12)");
        }

        return result;
    }

    /// <summary>
    /// J12: a use of a keyword with <c>into</c>, which adds its template's value to the list as an entry and stands as no statement; it
    /// stands at the top level of the file alone, and a use in a function, a block, a loop or another keyword's template is
    /// <c>keyword-entry</c> (record section 9). A use whose declaration reported its error adds nothing (E1).
    /// </summary>
    private Block ParseEntry(Keyword keyword)
    {
        var start = index;
        var line = Current.Line;
        var top = file && statementDepth == 1 && expansionDepth == 0;
        var use = ParseKeywordUse(keyword);
        if (keyword.Broken || keyword.Unread)
        {
            return new Block(line, [], use.EndLine);
        }

        if (!top)
        {
            Report(ErrorIds.KeywordEntry, line, $"a use of `{keyword.Word.Text}` adds to a list and stands only at the top level of a file (J12)");
            return new Block(line, [], use.EndLine);
        }

        if (!table.Entries.TryGetValue(keyword.Into!.Text, out var entries))
        {
            entries = [];
            table.Entries[keyword.Into.Text] = entries;
        }

        entries[start] = new KeywordExpression(line, EndingInValue(use));
        return new Block(line, [], use.EndLine) { Entry = true };
    }

    /// <summary>J2: the parts of a pattern, from after the keyword's word to the template's <c>{</c>.</summary>
    private List<KeywordElement> ReadPattern(Keyword keyword)
    {
        var reader = new Parser(source, keyword.PatternTokens, diagnostics) { table = table, queries = queries };
        try
        {
            var pattern = reader.PatternElements(keyword, new HashSet<string>(StringComparer.Ordinal), optional: false);
            Adjacent(keyword, pattern, []);
            var slots = Slots(pattern).ToList();
            if (slots.FirstOrDefault(t => t.Kind == KeywordSlotKind.Type && !slots.Any(s => s.Kind == KeywordSlotKind.Expression && Names(s.Type!, t.Name))) is { } given)
            {
                // J2, J5: a use writes no type, so a type slot that no expression slot's type names would take none (assumed)
                throw new ParseError(given.Line, $"the type slot `{given.Name}` of `{keyword.Word.Text}` is named in the type of no expression slot, from which a use would give it its type: write `{given.Name}` in the type of an expression slot, `<{given.Name} x>` or `<List<{given.Name}> xs>` (J2, J5)");
            }

            return pattern;
        }
        catch (ParseError e)
        {
            if (!e.Reported)
            {
                Report(ErrorIds.Syntax, e.Line, e.Message);
            }

            keyword.Broken = true;
            keyword.Unread = true;
            return [];
        }
    }

    private List<KeywordElement> PatternElements(Keyword keyword, HashSet<string> names, bool optional)
    {
        var elements = new List<KeywordElement>();
        while (!At(TokenKind.EndOfFile) && !(optional && At(TokenKind.RightBracket)))
        {
            var token = Current;
            if (Match(TokenKind.Less))
            {
                var kind = KeywordSlotKind.Expression;
                TypeSyntax? type = null;
                if (Current is { Kind: TokenKind.Name, Text: "block" } && Peek().Kind == TokenKind.Name)
                {
                    Advance();
                    kind = KeywordSlotKind.Block;
                }
                else if (Current is { Kind: TokenKind.Name, Text: "detached" } && Peek() is { Kind: TokenKind.Name, Text: "block" })
                {
                    Advance();
                    Advance();
                    kind = KeywordSlotKind.DetachedBlock; // record section 9
                }
                else if (Current is { Kind: TokenKind.Name, Text: "name" } && Peek().Kind == TokenKind.Name)
                {
                    Advance();
                    kind = KeywordSlotKind.Name;
                }
                else if (Current is { Kind: TokenKind.Name, Text: "type" } && Peek().Kind is TokenKind.Name or TokenKind.Keyword)
                {
                    // J2: `type` is a word as the first word of a slot alone, and a name everywhere else, as `block` and `name` are (record
                    // section 9, issue K713; assumed); before a core word too, `<type int>`, which the
                    // slot's name refuses as `reserved-word` (J7), so that the slot stays a type slot and no second error of two expression
                    // slots follows
                    Advance();
                    kind = KeywordSlotKind.Type;
                }
                else
                {
                    type = ParseType();
                }

                if (At(TokenKind.Ellipsis))
                {
                    Unsupported(token.Line, "a repeated part of a keyword's pattern, `<int... codes>` (J2)");
                }

                var name = ExpectName("the name of the slot");
                if (kind == KeywordSlotKind.Type && At(TokenKind.Colon))
                {
                    // J2: a type slot takes no limit, so that the template reaches no member of its type (T19; assumed)
                    Unsupported(token.Line, $"a limit on the type slot `{name.Text}` of a keyword's pattern, as T19 writes one on a type parameter: write `<type {name.Text}>` with no limit, or an expression slot of the limit's type, whose members the template reaches (J2, T19)");
                }

                ExpectGreater();
                if (!names.Add(name.Text))
                {
                    throw new ParseError(name.Line, $"the slot `{name.Text}` is named twice in the pattern of `{keyword.Word.Text}` (J2)");
                }

                if (optional && kind == KeywordSlotKind.Type)
                {
                    // J2: a type slot in an optional part is `not supported` at the line of the pattern (record section 9)
                    Unsupported(token.Line, $"a type slot in an optional part of a keyword's pattern: write `<type {name.Text}>` among the slots outside the part (J2)");
                }

                // J2: a slot of an optional part is of any kind but a type slot, refused just before, an expression slot among them
                // (record section 9; for the type slot)
                elements.Add(new KeywordSlot(token.Line, kind, type, name.Text));
            }
            else if (Match(TokenKind.LeftBracket))
            {
                if (optional)
                {
                    Unsupported(token.Line, "an optional part inside an optional part of a keyword's pattern (J2)");
                }

                var inner = PatternElements(keyword, names, optional: true);
                Expect(TokenKind.RightBracket, "`]`");
                if (inner is [KeywordToken first, ..])
                {
                    // J2: a quoted token starts no optional part
                    throw new ParseError(token.Line, $"an optional part of a pattern starts with a fixed word, which tells a use that the part is written, and the quoted token \"{first.Text}\" is none: write a word before it (J2)");
                }

                if (inner is not [KeywordWord, ..])
                {
                    throw new ParseError(token.Line, "an optional part of a pattern starts with a fixed word, which tells a use that the part is written (J2)");
                }

                elements.Add(new KeywordOptional(token.Line, inner));
            }
            else if (token.Kind is TokenKind.Name or TokenKind.Keyword)
            {
                Advance();
                elements.Add(new KeywordWord(token.Line, token.Text));
            }
            else if (token.Kind == TokenKind.StringLiteral)
            {
                Advance();
                elements.Add(Quoted(token));
            }
            else
            {
                throw new ParseError(token.Line, $"a pattern holds fixed words, quoted tokens, slots between `<` and `>` and optional parts between `[` and `]`; found {token} (J2)");
            }
        }

        return elements;
    }

    /// <summary>J2, J5: whether a slot's type names the type slot <paramref name="name"/>, <c>K</c> in <c>K</c>, <c>List&lt;K&gt;</c> or <c>K?</c>.</summary>
    private static bool Names(TypeSyntax type, string name) => type switch
    {
        NamedType n => n.Name == name || n.TypeArguments.Any(t => Names(t, name)),
        NullableType n => Names(n.Inner, name),
        UnionType u => u.Cases.Any(c => Names(c, name)),
        FunctionType f => f.Parameters.Any(p => Names(p, name)) || Names(f.Result, name),
        WeakType w => Names(w.Inner, name),
        _ => false,
    };

    /// <summary>J5, J7: a slot's type at a use, each type slot it names by the fresh name the use gave that slot (<see cref="Block.TypeSlots"/>).</summary>
    private static TypeSyntax Retyped(TypeSyntax type, IReadOnlyDictionary<string, string> types) => type switch
    {
        NamedType n => n with { Name = types.GetValueOrDefault(n.Name, n.Name), TypeArguments = [.. n.TypeArguments.Select(t => Retyped(t, types))] },
        NullableType n => n with { Inner = Retyped(n.Inner, types) },
        UnionType u => u with { Cases = [.. u.Cases.Select(c => Retyped(c, types))] },
        FunctionType f => f with { Parameters = [.. f.Parameters.Select(p => Retyped(p, types))], Result = Retyped(f.Result, types) },
        WeakType w => w with { Inner = Retyped(w.Inner, types) },
        _ => type,
    };

    /// <summary> J2: a quoted token, a string of the pattern that holds one token of the language, which a use writes bare, as Rust's
    /// <c>macro_rules!</c> matches the tokens its matcher writes (record section 9). A string that holds no token, <c>""</c> among them, or more
    /// than one is <c>syntax</c> at the declaration (assumed), and a quoted word is that word, a fixed word as a
    /// bare one is (assumed: issue K713, default (a)).
    /// </summary>
    private KeywordElement Quoted(Token quoted)
    {
        var text = ((StringLiteralValue)quoted.Value!).PlainText;
        var bag = new DiagnosticBag();
        var lexed = text is null ? null : new Lexer(SourceText.FromString(source.Name, text), bag).Lex().Where(t => t.Kind is not (TokenKind.Newline or TokenKind.EndOfFile)).ToList();
        if (lexed is not null && (lexed.Count == 0 || bag.Items.Count > 0 || lexed.Any(t => t.Kind == TokenKind.Bad)))
        {
            throw new ParseError(quoted.Line, $"a quoted token holds one token of the language, and {quoted.Text} holds none: write the token a use writes, as \"[\" (J2)");
        }

        if (lexed is not [var token])
        {
            throw new ParseError(quoted.Line, $"a quoted token holds one token of the language, and {quoted.Text} holds more: write one quoted token for each (J2)");
        }

        return token.Kind is TokenKind.Name or TokenKind.Keyword ? new KeywordWord(quoted.Line, token.Text) : new KeywordToken(quoted.Line, token.Kind, token.Text);
    }

    /// <summary>A form of a pattern the record names and this build does not read: <c>not supported</c>, and the declaration is given up.</summary>
    private void Unsupported(int line, string construct)
    {
        Keep(Diagnostic.NotSupported(line, construct));
        throw new ParseError(line, construct) { Reported = true };
    }

    /// <summary> J2: where an expression slot ends, a use must see it end: after it stands no other expression slot, also past an optional
    /// part, and no fixed word that goes on from an expression, <c>else</c> after a call or <c>with</c>, nor a quoted token that goes on
    /// from one (<see cref="GoesOn"/>). A slot of an optional part is followed by the rest of its part and, where it ends the part, by what
    /// follows the part, <paramref name="after"/> (record section 9; assumed: the build's reading of J2's end of a slot).
    /// </summary>
    private static void Adjacent(Keyword keyword, IReadOnlyList<KeywordElement> pattern, IReadOnlyList<KeywordElement> after)
    {
        var row = pattern.Concat(after).ToList();
        for (var i = 0; i < pattern.Count; i++)
        {
            if (pattern[i] is KeywordOptional part)
            {
                Adjacent(keyword, part.Elements, row.GetRange(i + 1, row.Count - i - 1));
                continue;
            }

            if (pattern[i] is not KeywordSlot { Kind: KeywordSlotKind.Expression } slot)
            {
                continue;
            }

            for (var j = i + 1; j < row.Count; j++)
            {
                if (row[j] is KeywordSlot { Kind: KeywordSlotKind.Type })
                {
                    continue; // a use writes nothing for a type slot, so what follows it follows the expression slot
                }

                var next = row[j] is KeywordOptional optional ? optional.Elements[0] : row[j];
                if (next is KeywordSlot { Kind: KeywordSlotKind.Expression } other)
                {
                    throw new ParseError(other.Line, $"the expression slots `{slot.Name}` and `{other.Name}` of `{keyword.Word.Text}` follow each other, with no fixed word to end the first (J2)");
                }

                if (next is KeywordWord { Word: "else" or "with" } word)
                {
                    throw new ParseError(word.Line, $"the fixed word `{word.Word}` after the expression slot `{slot.Name}` goes on from an expression, so the slot would not end there (J2)");
                }

                // J2: a quoted token that goes on from an expression ends no expression slot, as `else` ends none (assumed: issue K713,
                // its text)
                if (next is KeywordToken token && GoesOn(token.Kind) is { } how)
                {
                    throw new ParseError(token.Line, $"the quoted token \"{token.Text}\" after the expression slot `{slot.Name}` goes on from an expression {how}, so the slot would not end there: put a fixed word between them (J2)");
                }

                if (row[j] is not KeywordOptional)
                {
                    break; // past an optional part, the part after it may follow the slot too
                }
            }
        }
    }

    /// <summary> J2: how a token goes on from an expression that stands before it, as the parser reads an expression: <c>(</c> as a call,
    /// <c>.</c> and <c>?.</c> as a member, <c>[</c> as an index and each binary operator, <c>??</c> among them, as an operator, and
    /// <c>?</c> as <c>c ? a : b</c> (assumed: the build's reading); null for a token
    /// that goes on from none.
    /// </summary>
    private static string? GoesOn(TokenKind kind) => kind switch
    {
        TokenKind.LeftParen => "as a call",
        TokenKind.Dot or TokenKind.QuestionDot => "as a member",
        TokenKind.LeftBracket => "as an index",
        TokenKind.Question => "as `c ? a : b`",
        TokenKind.QuestionQuestion => "as an operator",
        _ => BinaryLevels.Any(level => Array.IndexOf(level, kind) >= 0) ? "as an operator" : null,
    };

    /// <summary> J4: the template read once at its declaration, its lines its own, to report its errors there and to learn what it
    /// declares and where it runs its blocks. It is read as a use one level deep, and a use inside it is read too, so that a chain past
    /// the depth and a keyword used in its own template are found here, whether or not the file uses the keyword (J8; record section 9).
    /// </summary>
    private void ReadTemplate(Keyword keyword)
    {
        if (keyword.State != 0)
        {
            return;
        }

        keyword.State = 1;
        if (!ReadGroups(keyword))
        {
            keyword.Broken = true;
            keyword.State = 2;
            return;
        }

        var before = diagnostics.Items.Count;
        var reader = new Parser(source, [.. Grouped(keyword, _ => true), new Token(TokenKind.EndOfFile, string.Empty, keyword.CloseToken.Line, keyword.CloseToken.Offset)], diagnostics)
        {
            table = table, expansionDepth = 1, statementDepth = 1, reading = keyword, queries = queries,
        };
        keyword.Template = new Block(keyword.Open.Line, reader.ParseStatementsUntil(TokenKind.EndOfFile), keyword.CloseToken.Line);
        if (keyword.Broken || diagnostics.Items.Skip(before).Any(d => d.IsError))
        {
            keyword.Broken = true;
        }
        else
        {
            Learn(keyword);
            ReadOmissions(keyword);
        }

        keyword.State = 2;
    }

    /// <summary> J2: the template read again with each set of its parts left out, the parts a group names or that hold an expression slot, as a
    /// use that leaves them out fills it, so that the code of such a use is read where the keyword is declared (record section 9):
    /// 2^n - 1 reads for n parts that groups name or that hold an expression slot, the smallest sets first, the checker
    /// binding no expression slot of a part a set leaves out, nor a name slot of such a part that the template reads, whose parts the sets take
    /// too. An error that a read finds is the declaration's, at its line in the template, once, naming the parts of the first set that found
    /// it, and the template is broken (E1); each read that finds none is kept for the checker, which reads it as it reads the template (<see
    /// cref="KeywordDeclaration.Omissions"/>). The language sets no bound on the parts; this build says <c>not supported</c> at the declaration
    /// where there are more than <see cref="OmittedPartsLimit"/> of them, at most 255 reads with parts left out beside the read with every
    /// group, 256 checks of the checker in all (J2), a limit of this build (counts the parts that hold an expression slot too), and the
    /// template is broken (E1).
    /// </summary>
    private void ReadOmissions(Keyword keyword)
    {
        bool Unbound(KeywordSlot s) => s.Kind == KeywordSlotKind.Expression || keyword.Reads.Contains(s.Name); // a slot no left-out part binds
        var parts = keyword.Groups.Select(g => g.Part)
            .Concat(keyword.Pattern.OfType<KeywordOptional>().Where(p => Slots(p.Elements).Any(Unbound)))
            .Distinct<KeywordOptional>(ReferenceEqualityComparer.Instance).ToList();
        if (parts.Count > OmittedPartsLimit)
        {
            diagnostics.Add(Diagnostic.NotSupported(keyword.Word.Line, $"a template with {parts.Count} optional parts that its groups name or that hold an expression slot or a name slot the template reads, where this build checks every set of at most {OmittedPartsLimit} (J2)"));
            keyword.Broken = true;
            return;
        }

        var reported = new HashSet<Diagnostic>();
        foreach (var set in Enumerable.Range(1, (1 << parts.Count) - 1).OrderBy(s => System.Numerics.BitOperations.PopCount((uint)s)))
        {
            var left = parts.Where((_, i) => (set & (1 << i)) != 0).ToList();
            var leftOut = LeftOut(left);
            var bag = new DiagnosticBag();
            var reader = new Parser(source, [.. Grouped(keyword, p => !left.Any(l => ReferenceEquals(l, p))), new Token(TokenKind.EndOfFile, string.Empty, keyword.CloseToken.Line, keyword.CloseToken.Offset)], bag)
            {
                table = table, expansionDepth = 1, statementDepth = 1, queries = queries,
            };
            var template = new Block(keyword.Open.Line, reader.ParseStatementsUntil(TokenKind.EndOfFile), keyword.CloseToken.Line);
            var errors = bag.Items.Where(d => d.IsError || d.IsNotSupported).ToList();
            if (errors.Count == 0 && !keyword.Broken && keyword.Declares.FirstOrDefault(d => !template.Statements.Any(s => s is VariableDeclaration v ? v.Name == d : s is AssignOrDeclare a && a.Name == d)) is { } inGroup)
            {
                // J17: a declared slot whose declaration a use can leave out with a group, `syntax` (assumed: the id), but in a template with
                // a block slot, which stays a block, as J7 reads it (LearnDeclared)
                if (HasBlockSlot(keyword))
                {
                    keyword.Declares.Clear();
                }
                else
                {
                    diagnostics.Add(Diagnostic.Error(ErrorIds.Syntax, Slots(keyword.Pattern).First(s => s.Name == inGroup).Line, $"the template of `{keyword.Word.Text}` declares the name slot `{inGroup}` in the code of a group, which a use can leave out: declare it outside the group (J17, J2)"));
                    keyword.Broken = true;
                    return;
                }
            }

            if (errors.Count == 0)
            {
                keyword.Omissions.Add((leftOut, left.SelectMany(p => Slots(p.Elements)).Where(Unbound).Select(s => s.Name).ToHashSet(StringComparer.Ordinal), template));
                continue;
            }

            keyword.Broken = true;
            foreach (var d in errors.Where(reported.Add))
            {
                diagnostics.Add(d with { Message = $"{d.Message}, where a use leaves out {leftOut} (J2)" });
            }
        }
    }

    /// <summary>J2: the most optional parts a template's groups name whose sets this build checks.</summary>
    internal const int OmittedPartsLimit = 8;

    /// <summary>J2: the optional parts a set of groups leaves out, by their first words: <c>the part `else`</c>, <c>the parts `as` and `then`</c>.</summary>
    internal static string LeftOut(IReadOnlyList<KeywordOptional> parts)
    {
        var words = parts.Select(p => $"`{((KeywordWord)p.Elements[0]).Word}`").ToList();
        return words.Count == 1 ? $"the part {words[0]}" : $"the parts {string.Join(", ", words.SkipLast(1))} and {words[^1]}";
    }

    /// <summary> J2: the groups of a template, each a <c>[</c> whose first word is the first fixed word of an optional part of the pattern,
    /// to the <c>]</c> that closes it: the code of that part, which a use that wrote the part fills and any other use leaves out, as Rust's
    /// <c>$( ... )?</c> in a macro's transcriber (record section 9), but for a <c>[</c> right after an expression, which is an index (<see
    /// cref="IndexAt"/>). Any other <c>[</c> is a list or an index, as anywhere, and a group names that one part, one level
    /// (assumed). A group that names no optional part is <c>syntax</c>, and a group inside a group is <c>not
    /// supported</c>, as an optional part inside another; that a <c>[</c> whose first word is a core word no expression starts
    /// with names no part, and that a group no <c>]</c> closes is <c>syntax</c> too, are the build's readings (assumed); a word two parts
    /// start with names none, <c>syntax</c> at the group. False where the template has such an error, reported at the line of its <c>[</c>.
    /// </summary>
    private bool ReadGroups(Keyword keyword)
    {
        var parts = new Dictionary<string, KeywordOptional?>(StringComparer.Ordinal); // null where two parts start with the word
        foreach (var optional in keyword.Pattern.OfType<KeywordOptional>())
        {
            if (optional.Elements is [KeywordWord first, ..])
            {
                parts[first.Word] = parts.ContainsKey(first.Word) ? null : optional;
            }
        }

        var tokens = keyword.TemplateTokens;
        var end = -1; // the `]` of the group the walk stands in
        for (var i = 0; i + 1 < tokens.Count; i++)
        {
            var open = tokens[i];
            var word = tokens[i + 1];
            if (open.Kind != TokenKind.LeftBracket || word.Kind is not (TokenKind.Name or TokenKind.Keyword) || IndexAt(tokens, i))
            {
                continue;
            }

            if (!parts.TryGetValue(word.Text, out var part))
            {
                if (word.Kind == TokenKind.Keyword && NoExpressionWords.Contains(word.Text))
                {
                    Declared(ErrorIds.Syntax, open.Line, $"the group `[{word.Text}` of the template of `{keyword.Word.Text}` names no optional part of its pattern: a group starts with the first fixed word of one (J2)");
                    return false;
                }

                continue; // a list or an index
            }

            if (part is null)
            {
                Declared(ErrorIds.Syntax, open.Line, $"the group `[{word.Text}` of the template of `{keyword.Word.Text}` names no one optional part of its pattern: two of them start with `{word.Text}` (J2)");
                return false;
            }

            if (i < end)
            {
                diagnostics.Add(Diagnostic.NotSupported(open.Line, "a group inside a group of a keyword's template (J2)"));
                return false;
            }

            end = Closing(tokens, i);
            if (end < 0)
            {
                Declared(ErrorIds.Syntax, open.Line, $"the group `[{word.Text}` of the template of `{keyword.Word.Text}` is closed by no `]` (J2)");
                return false;
            }

            keyword.Groups.Add((i, end, part));
        }

        return true;
    }

    /// <summary> J2: whether the <c>[</c> at <paramref name="open"/> stands right after an expression, as the parser reads an index (M9,
    /// N5): after a name, a literal, <c>)</c>, <c>]</c> or one of the words <c>this</c>, <c>true</c>, <c>false</c> and <c>null</c>, or after
    /// a <c>?</c> that follows one. Such a <c>[</c> is an index, as anywhere, or after a <c>?</c> the list literal of a conditional's first
    /// side (T40), and starts no group (record section 9); a line break is a token, so the token before
    /// stands on the <c>[</c>'s line.
    /// </summary>
    private static bool IndexAt(List<Token> tokens, int open)
    {
        var before = open - 1;
        if (before >= 1 && tokens[before].Kind == TokenKind.Question)
        {
            before--;
        }

        return before >= 0 && tokens[before] is var t && (t.Kind is TokenKind.Name or TokenKind.IntegerLiteral or TokenKind.RealLiteral
            or TokenKind.UnitLiteral or TokenKind.StringLiteral or TokenKind.CharLiteral or TokenKind.RightParen or TokenKind.RightBracket
            || (t.Kind == TokenKind.Keyword && t.Text is "this" or "true" or "false" or "null"));
    }

    /// <summary>The index of the <c>]</c> that closes the <c>[</c> at <paramref name="open"/>, past the brackets and braces inside; -1 where another token closes it or none does.</summary>
    private static int Closing(List<Token> tokens, int open)
    {
        var depth = 0;
        for (var i = open; i < tokens.Count; i++)
        {
            if (tokens[i].Kind is TokenKind.LeftParen or TokenKind.LeftBracket or TokenKind.LeftBrace)
            {
                depth++;
            }
            else if (tokens[i].Kind is TokenKind.RightParen or TokenKind.RightBracket or TokenKind.RightBrace)
            {
                depth--;
                if (depth == 0)
                {
                    return tokens[i].Kind == TokenKind.RightBracket ? i : -1;
                }
            }
        }

        return -1;
    }

    /// <summary>
    /// J2: the template's tokens with each group's <c>[</c> and <c>]</c> taken out, its code kept where <paramref name="written"/> holds its
    /// part and left out where it does not: at the declaration every group's code, at a use the code of the parts the use wrote.
    /// </summary>
    private static List<Token> Grouped(Keyword keyword, Func<KeywordOptional, bool> written)
    {
        var kept = new List<Token>(keyword.TemplateTokens.Count);
        var group = 0;
        for (var i = 0; i < keyword.TemplateTokens.Count; i++)
        {
            if (group < keyword.Groups.Count && i == keyword.Groups[group].Open)
            {
                if (!written(keyword.Groups[group].Part))
                {
                    i = keyword.Groups[group].Close;
                    group++;
                }

                continue;
            }

            if (group < keyword.Groups.Count && i == keyword.Groups[group].Close)
            {
                group++;
                continue;
            }

            kept.Add(keyword.TemplateTokens[i]);
        }

        return kept;
    }

    /// <summary> J6, J7: the names the template declares, each slot's use, and where a block slot runs: a block slot stands alone as a
    /// statement, a plain one in no <c>attempt</c> of the template (its <c>return</c> would end the attempt's block; record section 9)
    /// and in no lambda or function of it (its <c>return</c> would leave that code; assumed in record section 9: the build's reading),
    /// and every slot is named in the template; and the names the template reads and does not declare.
    /// </summary>
    private void Learn(Keyword keyword)
    {
        var slots = Slots(keyword.Pattern).ToDictionary(s => s.Name, StringComparer.Ordinal);
        var named = new HashSet<string>(StringComparer.Ordinal);
        var alone = new Dictionary<string, int>(StringComparer.Ordinal);
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var inLambda = new HashSet<string>(StringComparer.Ordinal);
        var declaredSlots = new HashSet<string>(StringComparer.Ordinal); // J7: the name slots the template declares
        var readFirst = new HashSet<string>(StringComparer.Ordinal); // J7: the name slots the template reads before it declares them
        var assigned = new Dictionary<string, int>(StringComparer.Ordinal); // J7: a `c = ...` of a name slot after its first read, at its line

        void Declare(string name)
        {
            named.Add(name);
            if (!slots.ContainsKey(name))
            {
                keyword.Binders.Add(name);
            }
            else
            {
                declaredSlots.Add(name);
            }
        }

        bool IsBlock(string name) => slots.TryGetValue(name, out var slot) && slot.Kind is KeywordSlotKind.Block or KeywordSlotKind.DetachedBlock;

        bool IsName(string name) => slots.TryGetValue(name, out var slot) && slot.Kind == KeywordSlotKind.Name;

        // the name a path of items and fields starts at, `c` of `c[0].f`; null for a path that starts at no name
        static string? Root(Expression path) => path switch
        {
            NameExpression n => n.Name,
            IndexExpression i => Root(i.Target),
            MemberAccess m => Root(m.Target),
            _ => null,
        };

        new KeywordWalk(
            (s, loops, lambda) =>
            {
                switch (s)
                {
                    case AssignOrDeclare a when IsName(a.Name) && (readFirst.Contains(a.Name) || a.Value is BinaryExpression { Compound: true }) && !declaredSlots.Contains(a.Name):
                        named.Add(a.Name); // an assignment of the name the template read, which declares nothing (V1, V8), as `c += 1` never does (M12)
                        assigned.TryAdd(a.Name, a.Line);
                        break;
                    case AssignOrDeclare a:
                        Declare(a.Name);
                        break;
                    case Assignment { Target: var target } when Root(target) is { } root && IsName(root) && !declaredSlots.Contains(root):
                        named.Add(root);
                        assigned.TryAdd(root, s.Line); // an item or a field assigned through the name the use gives (issue 39)
                        break;
                    case VariableDeclaration v:
                        Declare(v.Name);
                        break;
                    case ForInStatement f:
                        Declare(f.Variable);
                        if (f.Second is { } second)
                        {
                            Declare(second.Name);
                        }

                        break;
                    case FunctionDeclaration f:
                        keyword.Functions.Add(f.Name);
                        Declare(f.Name);
                        foreach (var own in f.TypeParameters.Where(p => !slots.ContainsKey(p.Name)))
                        {
                            Declare(own.Name); // T19: a use in generic code can have one of that name around it
                        }

                        foreach (var parameter in f.Parameters)
                        {
                            Declare(parameter.Name);
                        }

                        break;
                    case ExpressionStatement { Expression: NameExpression n } when IsBlock(n.Name):
                        alone[n.Name] = alone.GetValueOrDefault(n.Name) + 1;
                        if (lambda && slots[n.Name].Kind == KeywordSlotKind.Block)
                        {
                            inLambda.Add(n.Name);
                        }

                        if (loops > 0)
                        {
                            keyword.InLoop.Add(n.Name);
                        }

                        break;
                }
            },
            e =>
            {
                switch (e)
                {
                    case NameExpression n:
                        named.Add(n.Name);
                        if (IsBlock(n.Name))
                        {
                            seen[n.Name] = seen.GetValueOrDefault(n.Name) + 1;
                        }

                        if (IsName(n.Name) && !declaredSlots.Contains(n.Name))
                        {
                            readFirst.Add(n.Name);
                        }

                        break;
                    case LambdaExpression l:
                        foreach (var parameter in l.Parameters)
                        {
                            Declare(parameter.Name);
                        }

                        break;
                    case CallExpression c:
                        foreach (var argument in c.Arguments.Where(a => a.Word == ArgumentWord.Mut))
                        {
                            if (Root(argument.Value) is { } root && IsName(root) && !declaredSlots.Contains(root))
                            {
                                assigned.TryAdd(root, argument.Line); // the name the use gives, handed to a `mut` parameter
                            }
                        }

                        break;
                }
            },
            p =>
            {
                if (((p as TypePattern)?.Binding ?? (p as ElsePattern)?.Binding) is { } binding)
                {
                    Declare(binding);
                }
            }).Statements(keyword.Template!.Statements);

        // J2: a type slot is named where an expression slot's type names it, `<type K> <K x>`, as every type slot of a pattern read here
        // is (ReadPattern), and the template need not write it (record section 9)
        foreach (var typeSlot in slots.Values.Where(t => t.Kind == KeywordSlotKind.Type))
        {
            named.Add(typeSlot.Name);
        }

        foreach (var slot in slots.Values)
        {
            if (!named.Contains(slot.Name))
            {
                Declared(ErrorIds.Syntax, slot.Line, $"the slot `{slot.Name}` is named nowhere in the template of `{keyword.Word.Text}` (J2)");
                keyword.Broken = true;
            }
            else if (seen.GetValueOrDefault(slot.Name) != alone.GetValueOrDefault(slot.Name))
            {
                Declared(ErrorIds.Syntax, slot.Line, $"the block `{slot.Name}` is named in the template of `{keyword.Word.Text}` other than as a statement of its own; a block slot stands alone as a statement, where it runs (J2)");
                keyword.Broken = true;
            }
            else if (inLambda.Contains(slot.Name))
            {
                Declared(ErrorIds.KeywordJump, slot.Line, $"the block `{slot.Name}` stands in a lambda, a function or an `attempt` of the template of `{keyword.Word.Text}`, where a `return` in it would leave that code: a block the template runs apart is `<detached block {slot.Name}>` (J6)");
                keyword.Broken = true;
            }
        }

        // J7: a name slot that the template reads and does not declare reads what the use's name names where the use stands (record section
        // 9); the template declares it where it declares its name, with a type or `mut`, as a parameter, a loop variable or a binding, or
        // with `c = ...` before its first read, which declares where nothing is read (V1), and reads it otherwise, a template that does both
        // declaring it; its `c = ...` after a read assigns the use's name, `syntax` at the declaration;
        // one of an optional part is read where the use writes the part, and the check of the template with the part left
        // out binds it to nothing (ReadOmissions)
        foreach (var slot in slots.Values.Where(s => s.Kind == KeywordSlotKind.Name && named.Contains(s.Name) && !declaredSlots.Contains(s.Name)))
        {
            keyword.Reads.Add(slot.Name);
            if (assigned.TryGetValue(slot.Name, out var line))
            {
                Declared(ErrorIds.Syntax, line, $"the template of `{keyword.Word.Text}` assigns `{slot.Name}`, a name slot it reads and does not declare, which stands for the name a use gives and is no variable of the template: declare `{slot.Name}` before its first read to make it the template's own (J7)");
                keyword.Broken = true;
            }
        }

        // J7: a name the template reads and neither declares nor takes as a slot, written in the template's own tokens (a use inside it
        // brings the names of its template, which are that template's), at its first line, for the checker (record section 9)
        for (var i = 0; i < keyword.TemplateTokens.Count; i++)
        {
            var token = keyword.TemplateTokens[i];
            if (token.Kind == TokenKind.Name && named.Contains(token.Text) && !slots.ContainsKey(token.Text) && !keyword.Binders.Contains(token.Text)
                && !NamedByItsPlace(keyword.TemplateTokens, i, inWith: false))
            {
                keyword.Free.TryAdd(token.Text, token.Line);
            }
        }

        SyntaxCopy.CopyWhole(keyword.Template!, (_, _) => null, t =>
        {
            if (t is NamedType { Name: var name } && name.Split('.')[0] is var first && !slots.ContainsKey(first))
            {
                keyword.Types.Add(first);
            }

            return null;
        }, (name, _) => name);
        if (!keyword.Broken)
        {
            LearnDeclared(keyword, slots);
        }
    }

    /// <summary>J17: whether the pattern holds a block slot, whose template's declared name slot J7 reads as a variable for the use's block.</summary>
    private static bool HasBlockSlot(Keyword keyword) => Slots(keyword.Pattern).Any(s => s.Kind is KeywordSlotKind.Block or KeywordSlotKind.DetachedBlock);

    /// <summary> J17: the name slots a template declares at its own outermost level, whose names a use at the top level of a file declares
    /// there (record section 9): every template with a name slot so declares, one with a block slot among them, whose block slot's statements
    /// run where the name is made, as the statements beside the declaration do. A template that declares none stays a block at every use
    /// (assumed: issue K713). A declared slot written <c>mut</c>, or one of an optional part, is <c>syntax</c> at the declaration (assumed:
    /// the id). A template with a block slot whose declared slot is so written stays a
    /// block at every use, as J7 reads <c>retry</c>'s <c>as n</c> (J14), and one with <c>into</c> that declares a name slot is <c>not
    /// supported</c> at the declaration (assumed: the build's readings, which those rules leave open together).
    /// </summary>
    private void LearnDeclared(Keyword keyword, Dictionary<string, KeywordSlot> slots)
    {
        var optional = keyword.Pattern.OfType<KeywordOptional>().SelectMany(p => Slots(p.Elements)).Select(s => s.Name).ToHashSet(StringComparer.Ordinal);
        var outermost = new HashSet<string>(StringComparer.Ordinal);
        VariableDeclaration? mutable = null;
        foreach (var s in keyword.Template!.Statements)
        {
            var name = s switch { VariableDeclaration v => v.Name, AssignOrDeclare a => a.Name, _ => null };
            if (name is not null && outermost.Add(name) && s is VariableDeclaration { Mut: true } m && slots.TryGetValue(name, out var slot) && slot.Kind == KeywordSlotKind.Name)
            {
                mutable ??= m;
            }
        }

        var declared = slots.Values.Where(s => s.Kind == KeywordSlotKind.Name && outermost.Contains(s.Name)).ToList();
        if (declared.Count == 0)
        {
            return;
        }

        var word = keyword.Word.Text;
        var part = declared.FirstOrDefault(s => optional.Contains(s.Name));
        if (keyword.Into is not null)
        {
            diagnostics.Add(Diagnostic.NotSupported(declared[0].Line, $"a name slot that a template with `into` declares at its outermost level, `{declared[0].Name}` of `{word}`, whose use would add an entry and declare a name (J17, J12)"));
            keyword.Broken = true;
            return;
        }

        if (HasBlockSlot(keyword) && (mutable is not null || part is not null))
        {
            return; // J7: a name for the use's block, as `retry`'s `as n` (J14)
        }

        var refusal = mutable is not null
            ? Diagnostic.Error(ErrorIds.Syntax, mutable.Line, $"the template of `{word}` declares the name slot `{mutable.Name}` with `mut`, and the name a use at the top level declares by it is immutable: declare it without `mut` (J17)")
            : part is not null
            ? Diagnostic.Error(ErrorIds.Syntax, part.Line, $"the template of `{word}` declares `{part.Name}`, a name slot of an optional part, and a use that leaves the part out would declare no name: take the slot out of the optional part (J17)")
            : null;
        keyword.Declares.AddRange(declared.Select(s => s.Name)); // a use of a refused template declares them too, so that their reads carry nothing more (E1)
        if (refusal is not null)
        {
            diagnostics.Add(refusal);
            keyword.Broken = true;
        }
    }

    /// <summary>An error of a declaration, which reaches the bag whatever becomes of a speculative parse around the use that read its template.</summary>
    private void Declared(string id, int line, string message) => diagnostics.Add(Diagnostic.Error(id, line, message));

    /// <summary>J12: the text of <c>keyword-entry</c> at a use of a keyword with <c>into</c> as an expression, the parser's and the checker's.</summary>
    internal static string EntryAsExpression(string word) => $"a use of `{word}` adds to a list and has no value: it stands as a statement at the top level of a file (J12)";

    /// <summary>
    /// J1, J3, J9 where a statement starts with a name: the declaration the file's first read took, which the statements skip; a use of a
    /// keyword the file declares; or <c>keyword</c> and a word that start no declaration there. False where the word is none of these.
    /// </summary>
    private bool TryKeyword(out Statement? statement)
    {
        statement = null;
        var token = Current;
        if (IsWrite(Peek().Kind) && (StdKeywordWords.Contains(token.Text) || table.ByWord.ContainsKey(token.Text)))
        {
            NoKeywordName(token, "a variable's name");
            return false; // the word stands as the name, so that the rest of the line is read (E1)
        }

        if (table.ByWord.TryGetValue(token.Text, out var used))
        {
            statement = used.Into is null ? ParseKeywordUse(used) : ParseEntry(used);
            return true;
        }

        if (token.Text != "keyword" || Peek().Kind is not (TokenKind.Name or TokenKind.Keyword) || Peek().Line != token.Line)
        {
            return false;
        }

        if (file && statementDepth == 1 && table.ByStart.TryGetValue(index, out var declared))
        {
            index = declared.Close + 1;
            statement = declared.Declaration;
            return true;
        }

        throw new ParseError(token.Line, file && statementDepth == 1
            ? "a keyword's template opens with `{` on the line of its pattern, and closes with `}` (J1)"
            : "a keyword is declared at the top level of a file alone (J1)");
    }

    /// <summary>
    /// J11 where an expression starts with a keyword's word: a use, matched against its pattern to the pattern's end, so that an operator
    /// after it goes on from its value (assumed: the build's reading), whose value is its expansion's last statement where that is an
    /// expression (record section 9), and <c>keyword-place</c> at the use where the expansion ends in anything else.
    /// A use starts where a <c>{</c>, or an expression on the word's line, follows the word, and at the word alone where the pattern
    /// is empty (J2; assumed: the build's reading); elsewhere the word alone is no name, which <see cref="NoKeywordName"/> says where the
    /// name stands (J9). A use whose declaration or depth reported its error stands as an empty expansion, which reports nothing more (E1).
    /// Null where the word starts no use.
    /// </summary>
    private KeywordExpression? KeywordInExpression()
    {
        var token = Current;
        if (!table.ByWord.TryGetValue(token.Text, out var keyword) || !UseStarts(keyword))
        {
            return null;
        }

        var opensArm = index == armAt;
        var deep = expansionDepth >= KeywordDepthLimit;
        if (keyword.Into is not null)
        {
            // J12: a use of a keyword with `into` adds an entry and has no value (record section 9), `keyword-entry` at the use
            // beside the declaration's `keyword-place` where the template ends in no value: here where it ends in no expression, which
            // the declaration reported, and in the checker where it ends in an expression, whose type says whether it is a call with no
            // value
            var use = ParseKeywordUse(keyword, asExpression: true);
            var empty = new Block(use.Line, [], use.EndLine);
            if (keyword.EndsInNoExpression)
            {
                Report(ErrorIds.KeywordEntry, token.Line, EntryAsExpression(token.Text));
            }

            return keyword.Broken || keyword.Unread ? new KeywordExpression(token.Line, empty) : new KeywordExpression(token.Line, empty) { Entry = token.Text };
        }

        var expansion = EndingInValue(ParseKeywordUse(keyword, asExpression: true));
        if (expansion.Statements is [.., ExpressionStatement] || keyword.Unread || keyword.Broken || deep)
        {
            return new KeywordExpression(token.Line, expansion);
        }

        if (opensArm && EndsStatement())
        {
            armUse = expansion;
            return new KeywordExpression(token.Line, expansion);
        }

        Report(ErrorIds.KeywordPlace, token.Line, $"`{token.Text}` cannot stand as an expression: its template ends in no expression (J11)");
        return new KeywordExpression(token.Line, new Block(expansion.Line, [], expansion.EndLine));
    }

    private int armAt = -1; // the token at which the use that opens an arm of a `match` used as a value stands (ParseValuedArmBody)
    private Block? armUse; // that use where it is the whole arm and its template ends in no expression

    /// <summary>J2, J11: whether the word at the cursor, the word of <paramref name="keyword"/>, starts a use where an expression stands.</summary>
    private bool UseStarts(Keyword keyword)
    {
        var next = Peek();
        return (!keyword.Unread && keyword.Pattern is []) || next.Kind == TokenKind.LeftBrace || (next.Line == Current.Line && CanStartExpression(next.Kind));
    }

    /// <summary>
    /// J11, C9: whether a use that can have a value opens the arm at the cursor: no word given a value, which J9 refuses, and no use that adds
    /// to a list, which stands as a statement alone (J12).
    /// </summary>
    private bool UseOpens() =>
        !IsWrite(Peek().Kind) && table.ByWord.TryGetValue(Current.Text, out var keyword) && keyword.Into is null && UseStarts(keyword);

    /// <summary> J11: an expansion whose last statement is a use of another keyword, read as a statement where the template writes it,
    /// ends in that use's value where the use's own expansion ends in an expression, as a block's last expression gives its value (record
    /// section 9). The use then stands as an expression at the end of the block, and the block is unchanged otherwise.
    /// </summary>
    internal static Block EndingInValue(Block expansion)
    {
        if (expansion.Statements is not [.., Block { Expands: not null } use])
        {
            return expansion;
        }

        var valued = EndingInValue(use);
        return valued.Statements is [.., ExpressionStatement]
            ? expansion with { Statements = [.. expansion.Statements.SkipLast(1), new ExpressionStatement(use.Line, new KeywordExpression(use.Line, valued)) { Span = use.Span }] }
            : expansion;
    }

    /// <summary>
    /// J3, J4: a use, matched against its pattern, and the block its template fills in its place; a use as an expression ends where its
    /// pattern does (J11), a use as a statement with its line.
    /// </summary>
    private Block ParseKeywordUse(Keyword keyword, bool asExpression = false)
    {
        var word = Advance();
        if (keyword.Unread)
        {
            // E1: the declaration's pattern has its error; the use is passed over to the end of its statement, with the brackets and
            // braces that open on its line, and stands as an empty block; a use as an expression is passed over to a `,` or a closing
            // bracket of the expression around it too, so that the arguments after it stay that expression's (J11)
            for (var depth = 0; !At(TokenKind.EndOfFile) && (depth > 0 || !At(TokenKind.Newline)); Advance())
            {
                if (Current.Kind is TokenKind.LeftParen or TokenKind.LeftBracket or TokenKind.LeftBrace)
                {
                    depth++;
                }
                else if (Current.Kind is TokenKind.RightParen or TokenKind.RightBracket or TokenKind.RightBrace)
                {
                    if (depth == 0)
                    {
                        break; // the brace of a block around the use
                    }

                    depth--;
                }
                else if (asExpression && depth == 0 && Current.Kind == TokenKind.Comma)
                {
                    break; // the `,` before another argument or item of the expression around the use
                }
            }

            return new Block(word.Line, [], tokens[index - 1].Line);
        }

        var values = new Dictionary<string, object>(StringComparer.Ordinal);
        var written = new HashSet<KeywordOptional>(ReferenceEqualityComparer.Instance); // J2: the optional parts the use wrote, whose groups it fills
        MatchPattern(keyword, keyword.Pattern, values, written);
        if (!asExpression && !EndsStatement())
        {
            throw NoMatch(keyword, $"the line goes on after its pattern, with {Current}");
        }

        var last = tokens[index - 1].Line;
        if (keyword.State == 1)
        {
            // J8: a use inside the template being read, through that template or another's, would have no end; the error is the
            // declaration's, so it reaches the bag whatever becomes of a speculative parse around it
            diagnostics.Add(Diagnostic.Error(ErrorIds.KeywordDepth, word.Line, $"this use of `{keyword.Word.Text}` stands inside the expansion of its own template, through that template or another keyword's, so its expansions have no end and reach a depth past {KeywordDepthLimit} (J8)"));
            keyword.Broken = true;
        }

        ReadTemplate(keyword); // a keyword whose declaration's turn has not come, used in another's template
        var names = keyword.Declares.Where(values.ContainsKey).Select(s => ((Token)values[s]).Text).ToList();
        var top = file && statementDepth == 1 && expansionDepth == 0 && !asExpression;
        if (keyword.Broken)
        {
            // E1: a use at the top level of a refused template that declares names declares them still, refused, so that their reads
            // report nothing more (J17)
            return top && names.Count > 0 ? new Block(word.Line, [], last) { Expands = keyword.Word.Text, Declares = names } : new Block(word.Line, [], last);
        }

        if (keyword.Declares.Count == 0 || asExpression || (!top && HasBlockSlot(keyword)))
        {
            // a use as an expression is `keyword-place` where its template ends in no expression; a use elsewhere than the top level
            // of a template with a block slot stays a block, its name slot a variable for the use's block, as J7 reads it (assumed: the
            // build's reading, which Q44 and Q54, leave open together)
            return Expand(keyword, word.Line, values, written, last);
        }

        if (top)
        {
            return Expand(keyword, word.Line, values, written, last) with { Declares = names };
        }

        DeclaresElsewhere(word, names[0]);
        return new Block(word.Line, [], last);
    }

    /// <summary> J17: a use of a keyword whose template declares a name, standing elsewhere than at the outermost level of a file's
    /// top-level code, which is <c>keyword-place</c> at the use; in a template read where it is declared, found once there, at the line the
    /// template writes it, and <c>not supported</c> where it stands at that template's own outermost level, a use that a reading could make
    /// declare at the top level in its turn, and the template is broken (E1).
    /// </summary>
    private void DeclaresElsewhere(Token word, string name)
    {
        var text = $"`{word.Text}` declares the name `{name}`, so it stands at the top level of a file (J17)";
        if (reading is null)
        {
            Report(ErrorIds.KeywordPlace, word.Line, text);
            return;
        }

        diagnostics.Add(statementDepth == 2
            ? Diagnostic.NotSupported(word.Line, $"a use of `{word.Text}`, which declares the name `{name}`, at the outermost level of the template of `{reading.Word.Text}` (J17)")
            : Diagnostic.Error(ErrorIds.KeywordPlace, word.Line, text));
        reading.Broken = true;
    }

    private void MatchPattern(Keyword keyword, IReadOnlyList<KeywordElement> elements, Dictionary<string, object> values, HashSet<KeywordOptional> written)
    {
        foreach (var element in elements)
        {
            switch (element)
            {
                case KeywordWord fixedWord:
                    if (!AtWord(fixedWord.Word))
                    {
                        throw NoMatch(keyword, $"the word `{fixedWord.Word}` was expected, and {Current} stands there");
                    }

                    Advance();
                    break;
                case KeywordToken quoted:
                    // J3: a quoted token of the pattern is matched against the token the use writes bare (record section 9), so that the
                    // token written in quotes is another token and no match
                    if (Current.Kind != quoted.Kind || Current.Text != quoted.Text)
                    {
                        throw NoMatch(keyword, $"the token `{quoted.Text}` was expected, and {Current} stands there");
                    }

                    Advance();
                    break;
                case KeywordOptional optional:
                    if (AtWord(((KeywordWord)optional.Elements[0]).Word))
                    {
                        written.Add(optional);
                        MatchPattern(keyword, optional.Elements, values, written);
                    }

                    break;
                case KeywordSlot { Kind: KeywordSlotKind.Expression } slot:
                    if (!CanStartExpression(Current.Kind))
                    {
                        throw NoMatch(keyword, $"an expression for `{slot.Name}` was expected, and {Current} stands there");
                    }

                    values[slot.Name] = Header(); // a `{` after it opens the block of the slot that follows in the pattern
                    break;
                case KeywordSlot { Kind: KeywordSlotKind.Name } slot:
                    if (!At(TokenKind.Name))
                    {
                        throw NoMatch(keyword, $"a name for `{slot.Name}` was expected, and {Current} stands there");
                    }

                    values[slot.Name] = Advance();
                    break;
                case KeywordSlot { Kind: KeywordSlotKind.Type }:
                    break; // J5: a use writes no type; its expression slots give it (assumed)
                case KeywordSlot slot:
                    if (keyword.Std && keyword.Word.Text == "every" && Current is { Kind: TokenKind.Name or TokenKind.Keyword, Text: "after" or "overlap" or "catchup" or "on" } form
                        && form.Line == tokens[index - 1].Line)
                    {
                        // section 10: `after done`, `overlap queue`, `catchup` and `on split run`, the forms of section 10 beside the pattern
                        // of `every`, on the line of the interval or of `per node`, where the block was expected, are `not supported` at the
                        // use, as a use of `every` was while `std/` declared it not, and the rest of the use is passed over with its block
                        // (E1); such a word on a line of its own starts no form
                        Keep(Diagnostic.NotSupported(form.Line, $"the form `{form.Text}` of `every`, which its pattern does not hold (section 10, J15)"));
                        throw new ParseError(form.Line, string.Empty) { Reported = true };
                    }

                    if (!At(TokenKind.LeftBrace) && !BraceOnNextLine())
                    {
                        throw NoMatch(keyword, $"the block `{slot.Name}` was expected, and {Current} stands there");
                    }

                    // a block of its own, whatever the use stands in: a `loop { }` or an `attempt { }` in it is that form where the use stands
                    // in a header too (C11, U46, issue K1093)
                    values[slot.Name] = Unheaded(() => ParseBlockAfter(tokens[index - 1].Line, $"the block `{slot.Name}` of `{keyword.Word.Text}`"));
                    break;
            }
        }
    }

    private bool AtWord(string word) => Current.Kind is TokenKind.Name or TokenKind.Keyword && Current.Text == word;

    private ParseError NoMatch(Keyword keyword, string what)
    {
        var line = ErrorLine();
        Report(ErrorIds.KeywordNoMatch, line, $"this use of `{keyword.Word.Text}` matches no pattern of it: {what} (J3)");
        return new ParseError(line, what) { Reported = true };
    }

    /// <summary>
    /// J4 to J7: the block of one use. The expression slots are bound in the pattern's order to variables of their types in front, the
    /// template is read again from its tokens, each on the use's line, with the code of the groups whose parts the use wrote and of no
    /// other group (J2), the names it declares and its slots renamed, and each block slot, alone on its line of the template, is replaced
    /// by the use's block, a copy of it where it stands a second time.
    /// </summary>
    private Block Expand(Keyword keyword, int line, Dictionary<string, object> values, HashSet<KeywordOptional> written, int last)
    {
        if (expansionDepth >= KeywordDepthLimit)
        {
            Report(ErrorIds.KeywordDepth, line, $"keywords used inside expansions reach a depth past {KeywordDepthLimit} at this use of `{keyword.Word.Text}` (J8)");
            return new Block(line, [], last);
        }

        var renames = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var binder in keyword.Binders)
        {
            renames[binder] = table.Fresh(binder);
        }

        // J5, J7: each type slot takes a fresh name, in the template's code and in the expression slots' types, which the checker binds to
        // the type it infers at this use, so that no type of the use's code takes it (assumed)
        var types = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var slot in Slots(keyword.Pattern).Where(s => s.Kind == KeywordSlotKind.Type))
        {
            renames[slot.Name] = types[slot.Name] = table.Fresh(slot.Name);
        }

        var front = new List<Statement>();
        var blocks = new Dictionary<string, Block>(StringComparer.Ordinal);
        var reads = new Dictionary<string, string>(StringComparer.Ordinal); // J7: the use's name of each name slot the template reads, to the slot
        var gives = new Dictionary<string, string>(StringComparer.Ordinal); // J7: the use's name of each name slot the template declares, to the slot
        foreach (var slot in Slots(keyword.Pattern))
        {
            values.TryGetValue(slot.Name, out var value);
            switch (slot.Kind)
            {
                case KeywordSlotKind.Expression:
                    // J5: evaluated once, where the keyword stands, as an argument is (record section 9); a slot of an optional part the use
                    // leaves out is evaluated not at all and binds nothing, its name a fresh one that no code declares, so that no name around the
                    // use reaches the template (J5, J7; record section 9; for a name the file declares too)
                    var bound = table.Fresh(slot.Name);
                    renames[slot.Name] = bound;
                    if (value is Expression given)
                    {
                        front.Add(new VariableDeclaration(line, Modifiers.None, Retyped(slot.Type!, types), bound, given) { Slot = true });
                    }

                    break;
                case KeywordSlotKind.Type:
                    break; // named before the loop
                case KeywordSlotKind.Block or KeywordSlotKind.DetachedBlock:
                    var marker = table.Fresh(slot.Name);
                    renames[slot.Name] = marker;
                    var block = value as Block ?? new Block(line, [], line); // an optional part the use does not write runs nothing (assumed)
                    Jumps(keyword, slot, block);
                    blocks[marker] = (expansion is null ? block with { Written = true } : block) with { Given = true }; // J14: code read from its own text, the file's or a template's where it is declared; J7: code around the use
                    break;
                default:
                    renames[slot.Name] = value is Token name ? name.Text : table.Fresh(slot.Name); // J7: a name the use does not give is the template's own
                    if (value is null && expansion is null)
                    {
                        table.LeftOut.Add(renames[slot.Name]); // V5: unread, it is the use's own, not one of a use inside a template
                    }

                    if (value is Token read && keyword.Reads.Contains(slot.Name))
                    {
                        reads[read.Text] = slot.Name; // J7: the use's name stands where the template reads the slot, read where the use stands
                    }
                    else if (value is Token own)
                    {
                        gives[own.Text] = slot.Name; // J7: the name the template declares, which nothing where the use stands may name
                    }

                    break;
            }
        }

        if (keyword.Std)
        {
            foreach (var free in keyword.Free.Keys)
            {
                renames[free] = StdName + free; // J14: a function of `std/` that the template calls, which no name of the file takes
            }
        }
        else if (source.Files.Any(f => f.Folder.Length > 0) && source.PartOf(line) != source.PartOf(keyword.Word.Line))
        {
            foreach (var free in keyword.Free.Keys.Concat(keyword.Types).Where(n => !Semantics.Folders.EveryFile.Contains(n)))
            {
                renames[free] = string.Create(CultureInfo.InvariantCulture, $"{free}{SeenFrom}{keyword.Word.Line}"); // J7: what the keyword's file sees
            }
        }

        IReadOnlyList<Token> Stand(IReadOnlyList<Token> written) => Renamed(written, renames, keyword.Functions, line);
        var reader = new Parser(keyword.Source, [.. Stand(Grouped(keyword, written.Contains)), new Token(TokenKind.EndOfFile, string.Empty, line, keyword.CloseToken.Offset)], diagnostics)
        {
            table = table, expansion = Stand, home = keyword.Word.Line, stdTemplate = keyword.Std, expansionDepth = expansionDepth + 1, statementDepth = statementDepth, deciding = deciding,
            speculating = speculating, pending = pending, queries = queries,
        };
        var statements = reader.ParseStatementsUntil(TokenKind.EndOfFile);
        var placed = new HashSet<Block>(ReferenceEqualityComparer.Instance);
        var filled = SyntaxCopy.Copy(new Block(line, statements, line), (_, _) => null, (s, _) =>
            s is ExpressionStatement { Expression: NameExpression n } && blocks.TryGetValue(n.Name, out var b)
                ? placed.Add(b) ? b : SyntaxCopy.Copy(b, (_, _) => null)
                : null);
        return new Block(line, [.. front, .. filled.Statements], last) { Expands = keyword.Word.Text, TypeSlots = [.. types.Values], Reads = reads.Count == 0 ? null : reads, Gives = gives.Count == 0 ? null : gives, Depth = expansionDepth + 1, Declared = keyword.Text }; // J7: the checker reads its free names, its read names and its given names
    }

    /// <summary> J6: a jump of the use's block that would land elsewhere than where it is written: in a block the template runs apart, any
    /// <c>return</c>, <c>break</c> or <c>continue</c> that leaves it, <c>keyword-jump</c>; in a block the template puts inside a loop of
    /// its own, a <c>break</c> or <c>continue</c> that leaves it, which ends the loop around the use and which this build's expansion
    /// would make act on the template's loop, <c>not supported</c> (record section 9).
    /// </summary>
    private void Jumps(Keyword keyword, KeywordSlot slot, Block block)
    {
        var detached = slot.Kind == KeywordSlotKind.DetachedBlock;
        if (!detached && !keyword.InLoop.Contains(slot.Name))
        {
            return;
        }

        new KeywordWalk((s, loops, lambda) =>
        {
            var jump = lambda ? null : s switch
            {
                ReturnStatement when detached => "return",
                BreakStatement when loops == 0 => "break",
                ContinueStatement when loops == 0 => "continue",
                _ => null,
            };
            if (jump is not null && detached)
            {
                Report(ErrorIds.KeywordJump, s.Line, $"`{jump}` cannot leave the block of `{keyword.Word.Text}`, which its template runs apart (J6)");
            }
            else if (jump is not null)
            {
                Keep(Diagnostic.NotSupported(s.Line, $"a `{jump}` in the block of `{keyword.Word.Text}` that ends the loop around the use, from inside a loop of its template (J6)"));
            }
        }).Statements(block.Statements);
    }

    /// <summary>
    /// J4, J7: the tokens of a template as they stand at a use: each on the use's line, and each name the template declares or a slot
    /// names renamed, but a member's after <c>.</c> or <c>?.</c>, a parameter's before <c>:</c> in a call, and a field's before
    /// <c>=</c> in the braces of <c>with</c>. A name between <c>(</c> or <c>,</c> and <c>:</c> is a call's argument name wherever an
    /// expansion can stand, since a call's arguments are the one expression that writes <c>name:</c>; a form that writes <c>name:</c>
    /// outside a call's parentheses needs those parentheses tracked here, as <c>withs</c> tracks the braces of <c>with</c>. The argument
    /// name in a call of one of <paramref name="functions"/>, those the template declares (F20), is renamed as the parameter is.
    /// </summary>
    private static List<Token> Renamed(IReadOnlyList<Token> written, Dictionary<string, string> renames, HashSet<string> functions, int line)
    {
        var stood = new List<Token>(written.Count);
        var withs = new Stack<bool>(); // for each open brace, whether it is the brace of a `with`
        for (var i = 0; i < written.Count; i++)
        {
            var token = written[i];
            if (token.Kind == TokenKind.LeftBrace)
            {
                withs.Push(i > 0 && written[i - 1].IsKeyword("with"));
            }
            else if (token.Kind == TokenKind.RightBrace && withs.Count > 0)
            {
                withs.Pop();
            }
            else if (token.Kind == TokenKind.Name && renames.TryGetValue(token.Text, out var renamed)
                && (!NamedByItsPlace(written, i, withs.Count > 0 && withs.Peek()) || functions.Contains(ArgumentOf(written, i))))
            {
                token = token with { Text = renamed };
            }

            stood.Add(token with { Line = line });
        }

        return stood;
    }

    /// <summary>The function that the argument named at a place is given to, <c>Of</c> for the <c>k</c> of <c>Of(k: n)</c> and of <c>Of&lt;int&gt;(1, k: n)</c>; empty for another name, and for a method's, <c>box.Of(k: n)</c>, whose parameters are none of the template's.</summary>
    private static string ArgumentOf(IReadOnlyList<Token> written, int i)
    {
        if (KindBeside(written, i, 1) != TokenKind.Colon || KindBeside(written, i, -1) is not (TokenKind.LeftParen or TokenKind.Comma))
        {
            return string.Empty;
        }

        var deep = 0;
        var at = i - 1;
        for (; at >= 0 && deep >= 0; at--)
        {
            deep += written[at].Kind switch
            {
                TokenKind.RightParen or TokenKind.RightBracket or TokenKind.RightBrace => 1,
                TokenKind.LeftParen or TokenKind.LeftBracket or TokenKind.LeftBrace => -1,
                _ => 0,
            };
        }

        for (var angles = 0; at >= 0 && (angles > 0 || written[at].Kind is TokenKind.Greater or TokenKind.GreaterGreater); at--)
        {
            angles += written[at].Kind switch { TokenKind.Greater => 1, TokenKind.GreaterGreater => 2, TokenKind.Less => -1, _ => 0 };
        }

        return at >= 0 && written[at].Kind == TokenKind.Name && KindBeside(written, at, -1) is not (TokenKind.Dot or TokenKind.QuestionDot)
            ? written[at].Text : string.Empty;
    }

    /// <summary>The kind of the token before a place, by -1, or behind it, by 1, past the ends of lines; <see cref="TokenKind.Newline"/> where none stands there.</summary>
    private static TokenKind KindBeside(IReadOnlyList<Token> written, int i, int step)
    {
        var at = i + step;
        while (at >= 0 && at < written.Count && written[at].Kind == TokenKind.Newline)
        {
            at += step;
        }

        return at >= 0 && at < written.Count ? written[at].Kind : TokenKind.Newline;
    }

    private static bool NamedByItsPlace(IReadOnlyList<Token> written, int i, bool inWith)
    {
        var previous = KindBeside(written, i, -1);
        var next = KindBeside(written, i, 1);
        return previous is TokenKind.Dot or TokenKind.QuestionDot
            || (next == TokenKind.Colon && previous is TokenKind.LeftParen or TokenKind.Comma)
            || (inWith && next == TokenKind.Assign && previous is TokenKind.LeftBrace or TokenKind.Comma);
    }
}
