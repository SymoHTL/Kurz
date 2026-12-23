using Kurz.Compiler.Build;
using Kurz.Compiler.Text;

namespace Kurz.Compiler.Syntax;

/// <summary>
/// Builds the syntax tree of one file from its tokens. A line break ends a statement (L2) except
/// inside an open <c>(</c>, <c>[</c>, the <c>&lt; &gt;</c> of type arguments or the braces of an
/// <c>enum</c>, <c>flags</c> or <c>with</c> body, after a binary operator, a comma, <c>=</c>,
/// <c>=&gt;</c> or the <c>:</c> of a base list, and before a line that starts with the <c>.</c> or
/// <c>?.</c> of a member access, where a line that starts with a fraction literal such as <c>.5</c>
/// starts a statement (L4); a block between braces holds statements of its own, each on its line,
/// also inside an open bracket. Text no rule gives a meaning is the one error <c>syntax</c> (E4),
/// reported on the line where the text stops making sense, and a case holds one error (E1): after
/// it the rest of the statement is skipped.
/// </summary>
public sealed partial class Parser
{
    private readonly SourceText source;
    private readonly List<Token> tokens;
    private readonly DiagnosticBag diagnostics;
    private int index;
    private int suppressNewlines;
    private int speculating;

    private readonly HashSet<int> badLines;
    private int openBraces; // braces a construct of the statement opened (`with { }`, an enum body): recovery closes them
    private List<Diagnostic> pending = new(); // reported while speculating: kept when that parse succeeds, dropped when it is rewound
    private bool committed; // the speculative parse has seen the shape of a declaration: an error after that is reported, not rewound
    private bool noLambda; // the value of an operand of `asm`, where `=>` splits the operand (R11) and starts no lambda
    private int statementDepth; // the statements being parsed around the cursor: 1 at the top level of a file, more inside a block of code (R12, R16)
    private bool deciding; // U29: inside the block of `on crash (c) { ... }`, outside a lambda in it, where `restart`, `stop` and `escalate` are statements
    private int headers; // the conditions, collections and subjects being parsed before their blocks, where a name before `{` is no `attempt`, outside brackets and braces (U28; assumed: section 6, comment 6847932993, Q10; inside them the form, section 6, the owner, 2026-11-17, #570, comment 6961064167, Q3, "Block's words"; Unheaded)
    private readonly List<(int Index, Token Original)> tokenEdits = new(); // tokens a speculative parse rewrote (`>>`): undone with the rewind
    private readonly Dictionary<int, AllowMark> allows = new(); // E5: the file's marks, by the index of the word, so that a statement read again keeps one

    private Parser(SourceText source, IEnumerable<Token> tokens, DiagnosticBag diagnostics)
    {
        this.source = source;
        this.tokens = tokens.ToList();
        this.diagnostics = diagnostics;
        // the lexer has reported `syntax` for every Bad token; a second report on that line would be a second error for one text
        badLines = this.tokens.Where(t => t.Kind == TokenKind.Bad).Select(t => t.Line).ToHashSet();
    }

    /// <summary>Lexes and parses a whole file, or the files of a folder (<see cref="SourceText.FromFiles"/>) as one program, the statements of each after those of the one before it (F10).</summary>
    public static ProgramSyntax Parse(SourceText source, DiagnosticBag diagnostics) => Parse(source, diagnostics, std: false);

    /// <summary>
    /// Lexes and parses a whole file, where the file of <c>std/</c>, <paramref name="std"/>, declares the keywords of <c>std/</c>, which
    /// every other file uses (J14).
    /// </summary>
    internal static ProgramSyntax Parse(SourceText source, DiagnosticBag diagnostics, bool std)
    {
        using var timed = Timings.In(Phase.Parse); // `kurz build --timings` (section 2): the lexing inside counts in its own row
        var tokens = source.Files.SelectMany(f => new Lexer(source, diagnostics, f).Lex()); // F10: the end of each file is a token no statement reads past
        var parser = new Parser(source, tokens, diagnostics) { stdFile = std };
        var keywords = parser.ReadKeywords(); // J1: before the statements, so that a use may stand before its declaration and in a template
        var read = parser.ParseStatementsUntil(TokenKind.EndOfFile);
        while (parser.index < parser.tokens.Count - 1)
        {
            parser.index++;
            read.AddRange(parser.ParseStatementsUntil(TokenKind.EndOfFile));
        }

        var statements = parser.FillLists(read); // J12: after every use, wherever it stands
        parser.HandTaken(); // J7, rule 4: the diagnostics name what a template wrote, not the names its expansions took
        return new ProgramSyntax(statements) { Source = source, Keywords = keywords, StdKeywords = std ? [] : StdDeclarations.Value, Std = std, Allows = [.. parser.allows.Values.OrderBy(m => m.Line)] };
    }

    private sealed class ParseError(int line, string message) : Exception(message)
    {
        public int Line { get; } = line;

        /// <summary>The error reached the bag under its own id already (C1's <c>braces-required</c>); the statement is given up without a <c>syntax</c>.</summary>
        public bool Reported { get; init; }
    }

    // ---- tokens --------------------------------------------------------------------------------

    private Token Current
    {
        get
        {
            if (suppressNewlines > 0)
            {
                while (tokens[index].Kind == TokenKind.Newline)
                {
                    index++;
                }
            }

            return tokens[index];
        }
    }

    private Token Peek(int ahead = 1)
    {
        _ = Current;
        var i = index;
        var seen = 0;
        while (true)
        {
            i++;
            if (i >= tokens.Count)
            {
                return tokens[^1];
            }

            if (suppressNewlines > 0 && tokens[i].Kind == TokenKind.Newline)
            {
                continue;
            }

            seen++;
            if (seen == ahead || tokens[i].Kind == TokenKind.EndOfFile) // F10: the file's end is what stands after it too
            {
                return tokens[i];
            }
        }
    }

    /// <summary>The first token after the line breaks in front of the cursor, when line breaks count.</summary>
    private Token PeekPastNewlines()
    {
        var i = index;
        while (tokens[i].Kind == TokenKind.Newline)
        {
            i++;
        }

        return tokens[i];
    }

    /// <summary><c>else =></c> or <c>else v =></c> after the line breaks is the default arm of an enclosing <c>match</c> (C9), not an
    /// <c>else</c> clause.</summary>
    private bool ElseStartsAnArm()
    {
        var i = index;
        while (tokens[i].Kind == TokenKind.Newline)
        {
            i++;
        }

        return (i + 1 < tokens.Count && tokens[i + 1].Kind == TokenKind.Arrow)
            || (i + 2 < tokens.Count && tokens[i + 1].Kind is TokenKind.Name or TokenKind.Keyword && tokens[i + 2].Kind == TokenKind.Arrow);
    }

    private bool At(TokenKind kind) => Current.Kind == kind;

    private bool AtKeyword(string word) => Current.IsKeyword(word);

    private Token Advance()
    {
        var token = Current;
        if (token.Kind != TokenKind.EndOfFile)
        {
            index++;
        }

        return token;
    }

    private bool Match(TokenKind kind)
    {
        if (At(kind))
        {
            Advance();
            return true;
        }

        return false;
    }

    private bool MatchKeyword(string word)
    {
        if (AtKeyword(word))
        {
            Advance();
            return true;
        }

        return false;
    }

    private void SkipNewlines()
    {
        while (tokens[index].Kind == TokenKind.Newline)
        {
            index++;
        }
    }

    /// <summary>The line an error at the cursor names: the cursor's token, or the token before a line break or the end.</summary>
    private int ErrorLine()
    {
        _ = Current;
        var i = index;
        while (i > 0 && tokens[i].Kind is TokenKind.Newline or TokenKind.EndOfFile)
        {
            i--; // past the line breaks and the end: an empty line is never where the error is
        }

        return tokens[i].Line;
    }

    private ParseError Fail(string expected) => new(ErrorLine(), $"expected {expected}, found {Current}");

    private Token Expect(TokenKind kind, string expected)
    {
        if (!At(kind))
        {
            throw Fail(expected);
        }

        return Advance();
    }

    /// <summary>A closing <c>&gt;</c> of type arguments; a <c>&gt;&gt;</c> closes two lists, so its first half is taken and the second left, as C# reads <c>List&lt;List&lt;int&gt;&gt;</c> (T17: generic types are written as in C#).</summary>
    private void ExpectGreater()
    {
        if (At(TokenKind.Greater))
        {
            Advance();
            return;
        }

        if (At(TokenKind.GreaterGreater))
        {
            var token = Current;
            if (speculating > 0)
            {
                tokenEdits.Add((index, token)); // a rewound speculation puts the `>>` back
            }

            tokens[index] = new Token(TokenKind.Greater, ">", token.Line, token.Offset + 1);
            return;
        }

        throw Fail("`>`");
    }

    /// <summary>A name where one is required. A core word there is <c>reserved-word</c> (L12), and the word stands as the name.</summary>
    private Token ExpectName(string what)
    {
        if (At(TokenKind.Name))
        {
            NoKeywordName(Current, what); // J9: the word of a keyword of `std/` is no name in any file (Q25 (a)), a file's keyword none in it (Q30 (a))
            return Advance();
        }

        if (At(TokenKind.Keyword))
        {
            var word = Advance();
            Report(ErrorIds.ReservedWord, word.Line, $"`{word.Text}` is a core word and cannot be {what}");
            return word with { Kind = TokenKind.Name };
        }

        throw Fail(what);
    }

    private void Report(string id, int line, string message) => Keep(Diagnostic.Error(id, line, message));

    /// <summary>
    /// A diagnostic reaches the bag at once, or, while a speculative parse runs, when that parse
    /// succeeds (<see cref="Try"/>): a declaration whose type is a user type is parsed speculatively,
    /// and an error inside it is an error all the same.
    /// </summary>
    private void Keep(Diagnostic diagnostic)
    {
        if (speculating == 0)
        {
            diagnostics.Add(diagnostic);
        }
        else
        {
            pending.Add(diagnostic);
        }
    }

    private void ReportSyntax(int line, string message)
    {
        if (!badLines.Contains(line))
        {
            Report(ErrorIds.Syntax, line, message);
        }
    }

    /// <summary>
    /// Runs a parse that may fail: false rewinds to where it started and drops what the parse
    /// reported; true keeps the reports, which reach the bag once no speculation is left. A parse
    /// that fails after it committed (a declaration whose shape was seen) is not rewound: its
    /// error is the statement's error, reported where it stands, and its reports are kept.
    /// </summary>
    private bool Try(Action parse)
    {
        var saved = index;
        var savedSuppress = suppressNewlines;
        var savedBraces = openBraces;
        var savedPending = pending.Count;
        var savedBad = new HashSet<int>(badLines);
        var savedEdits = tokenEdits.Count;
        var savedCommitted = committed;
        var savedNoLambda = noLambda;
        committed = false;
        var ok = false;
        speculating++;
        try
        {
            parse();
            ok = true;
        }
        catch (ParseError) when (!committed)
        {
            index = saved;
            suppressNewlines = savedSuppress;
            noLambda = savedNoLambda;
            openBraces = savedBraces;
            pending.RemoveRange(savedPending, pending.Count - savedPending);
            badLines.Clear();
            badLines.UnionWith(savedBad);
            for (var i = tokenEdits.Count - 1; i >= savedEdits; i--)
            {
                tokens[tokenEdits[i].Index] = tokenEdits[i].Original;
            }

            tokenEdits.RemoveRange(savedEdits, tokenEdits.Count - savedEdits);
            foreach (var mark in allows.Keys.Where(k => k >= saved).ToList())
            {
                allows.Remove(mark); // E5: a mark the rewound parse read is read again, or not at all
            }
        }
        finally
        {
            speculating--;
            committed = savedCommitted;
        }

        if (ok)
        {
            FlushPending();
        }

        return ok;
    }

    /// <summary>What was reported during speculation reaches the bag once no speculation is left.</summary>
    private void FlushPending()
    {
        if (speculating != 0)
        {
            return;
        }

        foreach (var diagnostic in pending)
        {
            diagnostics.Add(diagnostic);
        }

        pending.Clear();
        tokenEdits.Clear(); // what the kept parse rewrote stays rewritten
    }

    /// <summary>
    /// After a statement's parse failed: report it, skip the rest of its line (and a block the line
    /// opened), and make sure the cursor moved, so that a token no statement can start with is
    /// passed over and the loop around it ends. The line-break suppression of the construct that
    /// failed is dropped with it.
    /// </summary>
    private void FailStatement(ParseError error, int startIndex, int suppression)
    {
        // the parentheses, brackets and braces the failing construct left open; a construct gives its count back before it expects
        // its `)` or `]`, so the tokens it read are counted too where their closers stand after the cursor, or a `)` missing on the
        // line before its closer draws a second error on the closer's line (E1, issue 702); a closer that stands nowhere leaves the
        // count as it was, so that the rest of the file is not passed over with it
        var counted = suppressNewlines - suppression;
        var read = OpenedSince(startIndex);
        var open = read > counted && ClosedAhead(read) ? read : counted;
        var braces = openBraces;
        suppressNewlines = suppression;
        openBraces = 0;
        FlushPending(); // what a committed declaration reported before it failed
        if (!error.Reported)
        {
            ReportSyntax(error.Line, error.Message);
        }

        Recover(open, braces);
        if (index == startIndex && !At(TokenKind.EndOfFile))
        {
            index++;
        }
    }

    // ---- statements ----------------------------------------------------------------------------

    private List<Statement> ParseStatementsUntil(TokenKind closer)
    {
        var saved = suppressNewlines;
        var savedBraces = openBraces;
        suppressNewlines = 0;
        openBraces = 0;
        var statements = new List<Statement>();
        while (true)
        {
            SkipNewlines();
            if (At(closer) || At(TokenKind.EndOfFile))
            {
                break;
            }

            if (At(TokenKind.Semicolon))
            {
                // L5: a `;` where a statement starts; a run of them is one error
                SkipSemicolons();
                continue;
            }

            var startIndex = index;
            try
            {
                var statement = ParseStatement();
                if (statement is not KeywordDeclaration)
                {
                    statements.Add(statement); // J1: a declaration stands in the program's list of keywords alone
                }

                EndStatement();
            }
            catch (ParseError e)
            {
                FailStatement(e, startIndex, 0);
            }
        }

        suppressNewlines = saved;
        openBraces = savedBraces;
        return statements;
    }

    /// <summary>After a statement: a line break, the end, the closing brace of its block, or a <c>;</c> (L5).</summary>
    private void EndStatement()
    {
        if (At(TokenKind.Semicolon))
        {
            SkipSemicolons();
            return;
        }

        if (At(TokenKind.Newline) || At(TokenKind.EndOfFile) || At(TokenKind.RightBrace))
        {
            return;
        }

        throw new ParseError(Current.Line, $"a statement ends where its line ends; found {Current}");
    }

    /// <summary>One <c>semicolon</c> error for a <c>;</c> and every <c>;</c> right after it (L5).</summary>
    private void SkipSemicolons()
    {
        Report(ErrorIds.Semicolon, Current.Line, "there is no `;`: a statement ends where its line ends");
        while (At(TokenKind.Semicolon))
        {
            Advance();
        }
    }

    /// <summary>
    /// The parentheses and brackets the tokens from <paramref name="start"/> to the cursor opened and did not close; one opened
    /// inside a block those tokens hold counts in that block alone, whose statements recover on their own.
    /// </summary>
    private int OpenedSince(int start)
    {
        var open = 0;
        var outside = new Stack<int>();
        for (var i = start; i < index; i++)
        {
            switch (tokens[i].Kind)
            {
                case TokenKind.LeftParen or TokenKind.LeftBracket:
                    open++;
                    break;
                case TokenKind.RightParen or TokenKind.RightBracket:
                    open = Math.Max(0, open - 1);
                    break;
                case TokenKind.LeftBrace:
                    outside.Push(open);
                    open = 0;
                    break;
                case TokenKind.RightBrace when outside.Count > 0:
                    open = outside.Pop();
                    break;
            }
        }

        return open;
    }

    /// <summary>
    /// Whether <paramref name="open"/> parentheses and brackets close after the cursor, before the block around them ends; a block
    /// opened after the cursor is passed over.
    /// </summary>
    private bool ClosedAhead(int open)
    {
        var depth = 0;
        for (var i = index; i < tokens.Count && tokens[i].Kind != TokenKind.EndOfFile; i++)
        {
            switch (tokens[i].Kind)
            {
                case TokenKind.LeftParen or TokenKind.LeftBracket:
                    open++;
                    break;
                case TokenKind.RightParen or TokenKind.RightBracket:
                    if (--open == 0)
                    {
                        return true;
                    }

                    break;
                case TokenKind.LeftBrace:
                    depth++;
                    break;
                case TokenKind.RightBrace:
                    if (depth-- == 0)
                    {
                        return false; // the closing brace of the block around the statement
                    }

                    break;
            }
        }

        return false;
    }

    /// <summary>
    /// After an error: skips to the end of the statement, which is the end of its line once every
    /// parenthesis, bracket and brace the statement opened is closed again, and past a block the
    /// statement opened, with an `else` clause that follows it, so that the next statement parses on
    /// its own and the error stays one.
    /// </summary>
    private void Recover(int open, int braces)
    {
        var depth = 0;
        while (!At(TokenKind.EndOfFile))
        {
            var token = tokens[index];
            if (token.Kind is TokenKind.LeftParen or TokenKind.LeftBracket)
            {
                open++;
            }
            else if (token.Kind is TokenKind.RightParen or TokenKind.RightBracket)
            {
                open = Math.Max(0, open - 1);
            }
            else if (token.Kind == TokenKind.LeftBrace)
            {
                depth++;
            }
            else if (token.Kind == TokenKind.RightBrace)
            {
                if (depth == 0)
                {
                    if (braces == 0)
                    {
                        return; // the closing brace of the block around the statement
                    }

                    // the closing brace of a construct the statement opened, `with { }` or an enum body
                    braces--;
                    open = Math.Max(0, open - 1);
                    index++;
                    continue;
                }

                depth--;
                if (depth == 0)
                {
                    index++;
                    if (open > 0 || AtKeyword("else"))
                    {
                        continue; // the block belongs to a construct that is still open, or an `else` clause follows it
                    }

                    return;
                }
            }
            else if (token.Kind == TokenKind.Newline && depth == 0 && open == 0)
            {
                return;
            }

            index++;
        }
    }

    private Statement ParseStatement()
    {
        statementDepth++;
        try
        {
            return ParseOneStatement();
        }
        finally
        {
            statementDepth--;
        }
    }

    /// <summary>
    /// C12: the labels of the loops around the code being read, in the function or the lambda being read, the innermost last, against
    /// which a name after <c>break</c> is read as a label or as its value; the checker reads which loop of the function or the lambda
    /// carries it. A lambda's or a function's body starts with none (<see cref="Detached"/>).
    /// </summary>
    private readonly List<string> labels = [];

    /// <summary>
    /// C7, C12: a lambda's or a function's body, which no loop around it reaches into, so no label of one either, as
    /// <see cref="KeywordWalk"/> reads it: a name after <c>break</c> there that only a loop outside it carries starts the value.
    /// </summary>
    private T Detached<T>(Func<T> parse)
    {
        var around = labels.ToList();
        labels.Clear();
        try
        {
            return parse();
        }
        finally
        {
            labels.Clear();
            labels.AddRange(around);
        }
    }

    /// <summary>
    /// C12: <c>outer:</c> before a loop on its line, read with its <c>:</c>, and the loop after it, read by <paramref name="loop"/> while
    /// the label stands for the code inside it, which <paramref name="label"/> puts on the loop: <c>label-not-loop</c> where no
    /// <c>for</c>, <c>while</c> or <c>loop</c> follows on the line, which is then read without it.
    /// </summary>
    private T Labelled<T>(Func<T> loop, Func<T, string, T> label)
    {
        var name = Advance();
        Advance(); // the `:`
        if (Current is not ({ Kind: TokenKind.Keyword, Text: "for" or "while" } or { Kind: TokenKind.Name, Text: "loop" }) || (Current.Text == "loop" && Peek().Kind != TokenKind.LeftBrace))
        {
            Report(ErrorIds.LabelNotLoop, name.Line, $"the label `{name.Text}` stands before what is no loop: a label names the `for`, the `while` or the `loop` after it on its line (C12)");
            return loop();
        }

        labels.Add(name.Text);
        try
        {
            return label(loop(), name.Text);
        }
        finally
        {
            labels.RemoveAt(labels.Count - 1);
        }
    }

    /// <summary>
    /// C12: a label before a <c>loop</c> that starts a longer expression, <c>outer: loop { ... } + 1</c>, which no jump can name:
    /// <c>label-not-loop</c> at the label's line, and the code read without it (C12, the owner, 2026-12-04, issue 39, comment 7406616704,
    /// Q7a, "Limit in C12, as built"). Only code that starts with <c>for</c>, <c>while</c> or <c>loop {</c> reaches it: <see cref="Labelled{T}"/>
    /// reports every other label, one alone on its line among them, with its own text and never calls it.
    /// </summary>
    private T Unlabelled<T>(T read, string label, int line)
    {
        Report(ErrorIds.LabelNotLoop, line, $"the label `{label}` stands before a `loop` that starts a longer expression: a label names a `for`, a `while` or a `loop` that is the whole statement, or the whole value after `name =` (C12)");
        return read;
    }

    private Statement ParseOneStatement()
    {
        var token = Current;
        if (token.Kind == TokenKind.Name && Peek().Kind == TokenKind.Colon)
        {
            // C12: `outer: for ... { }`, a label before a loop on its line (the owner, 2026-12-03, issue 720, Q3, "C# 15 spelling"); a label
            // alone on its line stands before nothing, `label-not-loop` alone, reported by `Labelled` before the arms below are read (the
            // owner, 2026-12-04, issue 39, comment 7406616704, Q8, "One id each, with a case"); the last arm takes a statement that starts
            // with `for`, `while` or `loop {` and is none of them, a `loop` that starts a longer expression
            return Labelled(() => EndsStatement() ? new Block(token.Line, [], token.Line) : ParseOneStatement(), (s, label) => s switch
            {
                WhileStatement w => w with { Label = label },
                ForInStatement f => f with { Label = label },
                ExpressionStatement { Expression: LoopExpression l } e => e with { Expression = l with { Label = label } },
                _ => Unlabelled(s, label, token.Line),
            });
        }

        if (token.Kind == TokenKind.Keyword && Peek().Kind == TokenKind.Assign)
        {
            // L12, L19: a core word as the name of a variable, `if = 1` as much as `equal = 1`. The parser does not know whether the line
            // declares or assigns (V8), so a second `equal = 2` gets the error again: an uneven shape the README lists
            var word = ExpectName("a name");
            Advance(); // the `=`
            SkipNewlines();
            return new AssignOrDeclare(word.Line, word.Text, ParseExpression());
        }

        if (token.Kind == TokenKind.Keyword)
        {
            switch (token.Text)
            {
                case "if": return ParseIf();
                case "while": return ParseWhile();
                case "for": return ParseFor();
                case "match" when CanStartExpression(Peek().Kind): return ParseMatchStatement();
                // `match` with no value after it is a variable of that name (L12), an expression statement below
                case "break":
                {
                    // C7, C11, C12: a name after `break` that a loop around it carries, in the function or the lambda being read, is its
                    // label, and a value elsewhere (assumed: the build's reading, as `break` in C# takes no value)
                    Advance();
                    var label = At(TokenKind.Name) && labels.Contains(Current.Text) ? Advance().Text : null;
                    return new BreakStatement(token.Line) { Label = label, Value = EndsStatement() ? null : ParseExpression() };
                }

                case "continue":
                    // C7, C12: a name after `continue` is its label, which the checker finds on a loop around it or reports
                    Advance();
                    return new ContinueStatement(token.Line) { Label = At(TokenKind.Name) ? Advance().Text : null };
                case "return" when deciding:
                    // U29: the block decides with its words, and a path of it ends with one (assumed: S3 of issue 519, comment 6907441402)
                    throw new ParseError(token.Line, "`return` in the block of `on crash`, which ends a path with `restart`, `stop` or `escalate` (U29)");
                case "return": Advance(); return new ReturnStatement(token.Line, EndsStatement() ? null : ParseExpression());
                case "throw":
                    // O7: `throw` takes a value, and stands bare in an arm of `else`; a bare one anywhere else is the checker's `throw-needs-value`
                    Advance();
                    return new ThrowStatement(token.Line, EndsStatement() ? null : ParseExpression());
                case "raw": Advance(); return new RawBlock(token.Line, ParseBlockAfter(token.Line, "the `raw` block"));
                case "extern" when Peek().Kind == TokenKind.StringLiteral
                    && (Peek(2).Kind is TokenKind.LeftBrace or TokenKind.Newline or TokenKind.EndOfFile || Peek(2).IsKeyword("in")):
                    if (statementDepth > 1)
                    {
                        // R16: a block stands at the top level of a file alone; anywhere else it is `syntax` (E4), and it is read all the same,
                        // so that the rest of the file is read. In the body of a type the declaration's parse refuses it (ParseModifiers)
                        ReportSyntax(token.Line, "a block of C functions stands at the top level of a file alone (R16)");
                    }

                    return ParseExternBlock(); // R16: `extern "C" {` and `extern "C" in "lib" {`; a declaration does not end its line after `extern "C"`
                case "asm" when Peek().Kind == TokenKind.LeftParen:
                    return ParseAsm(); // R11: a statement of its own
                case "use": return ParseUse();
                case "data": case "class": case "interface": case "enum": case "flags": case "impl":
                    return ParseTypeDeclaration(Modifiers.None);
                case "actor" when Peek().Kind is TokenKind.Name or TokenKind.Keyword:
                    return ParseTypeDeclaration(Modifiers.None); // U1: an actor's declaration; `actor` alone is a name (the reading on L12)
                case "send" when CanStartExpression(Peek().Kind):
                    return ParseSend(); // U6
                case "else":
                    // C2: `else` follows the closing brace on its line; one on a line of its own is `syntax` (E4 lists it; decided)
                    ReportSyntax(token.Line, "`else` follows the closing brace of the `if` block on the same line");
                    Advance();
                    return ParseStrayElseClause(token.Line);
                case "pub": case "prot": case "internal": case "static": case "mut": case "virtual": case "override": case "void": case "weak": case "naked": case "extern":
                    if (TryDeclaration(out var modified))
                    {
                        return modified!;
                    }

                    break; // the reading on L12 (README): a core word read as a name where no declaration follows it, `mut.Add(1)` on a variable named `mut`
                case "true": case "false": case "null": case "this":
                    break; // an expression
                default:
                    if (CoreWords.TypeNames.Contains(token.Text) && TryDeclaration(out var typed))
                    {
                        return typed!;
                    }

                    break; // `int.Parse(s)`: the type's name as the target of a member access, read as a name (the reading on L12; T10 writes a conversion as a call of the type)
            }
        }

        if (token.Kind == TokenKind.Name)
        {
            if (token.Text == "cache" && Peek().Kind == TokenKind.Name && Peek(2).Kind == TokenKind.Less)
            {
                return ParseCache(); // J16: `cache users<...` declares a cache; the word is a name everywhere else (K2)
            }

            if (token.Text == "cached" && Peek().Kind == TokenKind.Name && Peek(2).Kind == TokenKind.LeftBracket)
            {
                return new ExpressionStatement(token.Line, ParseExpression()); // J16: a `cached` use that stands as a statement, for its fill
            }

            if (TryKeyword(out var keyword))
            {
                return keyword!; // J1, J3: a keyword's declaration, or a use of a keyword the file declares
            }

            if (deciding && token.Text is "restart" or "stop" or "escalate" && Peek().Kind != TokenKind.Assign)
            {
                return ParseDecision(); // U29: a decision of the block; the words stay names elsewhere, and before `=` there too, as `send` does (U6)
            }

            if (token.Text == "within" && TryWithin(out var within))
            {
                return within!; // U38: the block `within d { ... }`; the word stays a name elsewhere (U40)
            }

            if (token.Text == "allow" && Peek() is { Kind: TokenKind.Name or TokenKind.Keyword } id && id.Line == token.Line)
            {
                return ParseAllow(); // E5: the mark before a statement or a block, where a lint's id follows the word on its line; a name elsewhere
            }

            if (token.Text == "parallel" && Peek().Kind == TokenKind.LeftBrace)
            {
                Advance();
                return ParseBlock() with { Parallel = true }; // Z1: the block `parallel { ... }`; the word stays a name elsewhere (Z1, L12)
            }

            if (token.Text == "const" && Peek() is { Kind: TokenKind.Name, Text: "assert" } && Peek(2).Kind == TokenKind.LeftParen
                && !BodyFollowsTheParentheses())
            {
                return ParseConstAssert(); // T37: a statement of its own; `const` and `assert` are names everywhere else (L18)
            }

            if (token.Text == "test" && (Peek().Kind == TokenKind.StringLiteral
                || (Peek() is { Kind: TokenKind.Name, Text: "cluster" } && CanStartExpression(Peek(2).Kind) && Peek(2).Kind != TokenKind.LeftBracket)))
            {
                return ParseTest(); // Y1, Y8: `test` before a string, or `test cluster`, and a name everywhere else (L18)
            }

            if (token.Text is "check" or "advance" && CanStartExpression(Peek().Kind) && Peek().Kind != TokenKind.LeftBracket)
            {
                // Y6, Y10: `check(x)` among them, as `const assert(` is the statement (L18); before `=`, `.` and `[` the word is a name
                return token.Text == "check" ? ParseAssertion() : ParseAdvance();
            }

            if (token.Text == "mock" && Peek().Kind == TokenKind.Name && TryMock(out var mock))
            {
                return mock!; // Y9: `mock X with Y`; the word is a name where no `with` and type follow its type (L18)
            }

            if (Peek().Kind == TokenKind.Assign)
            {
                Advance();
                Advance();
                SkipNewlines();
                if (At(TokenKind.Name) && Peek().Kind == TokenKind.Colon && Peek(2) is { Kind: TokenKind.Name, Text: "loop" } && Peek(3).Kind == TokenKind.LeftBrace)
                {
                    // C12: `n = outer: loop { ... break outer v ... }`, a labelled `loop` whose value the statement takes (C11)
                    var at = Current.Line;
                    return new AssignOrDeclare(token.Line, token.Text, Labelled(ParseExpression, (e, label) => e is LoopExpression l ? l with { Label = label } : Unlabelled(e, label, at))) { Depth = expansionDepth };
                }

                return new AssignOrDeclare(token.Line, token.Text, ParseExpression()) { Depth = expansionDepth }; // V1, V8: a declaration or an assignment
            }

            if (TryDeclaration(out var named))
            {
                return named!; // a declaration whose type is a user type
            }
        }

        if (token.Kind == TokenKind.LeftParen && TryDeclaration(out var functionTyped))
        {
            // F1 with F11: a declaration whose type is a function type, `(int) => int Make()` or `(int) => int f = ...`, starts
            // with `(` as an expression does, so the declaration is tried first, speculatively like one with a user type
            return functionTyped!;
        }

        var expression = ParseExpression();
        if (At(TokenKind.Assign))
        {
            var assign = Advance();
            // V8: a name on the left declares or assigns (above); M4: a path; M9: an index, `map[key] = value`; R10: a write through a
            // pointer, `*p = v`; any other left side is text no rule gives a meaning (E4)
            if (expression is not (MemberAccess or IndexExpression or UnaryExpression { Operator: TokenKind.Star }))
            {
                throw new ParseError(assign.Line, "only a variable, a path, an index or what a pointer points to can be assigned");
            }

            SkipNewlines();
            return new Assignment(token.Line, expression, ParseExpression());
        }

        return new ExpressionStatement(token.Line, expression);
    }

    /// <summary>The condition, the collection or the subject before the block of an <c>if</c>, a <c>while</c>, a <c>for</c> or a <c>match</c>.</summary>
    private Expression Header()
    {
        headers++;
        try
        {
            return ParseExpression();
        }
        finally
        {
            headers--;
        }
    }

    /// <summary>
    /// What <paramref name="parse"/> reads between brackets or braces of an expression, where no <c>{</c> can open the block of a header
    /// around it, so that <c>attempt { ... }</c> and a use of <c>retry</c> are the form there again, as Rust reads a struct literal inside
    /// parentheses, brackets and braces of a condition (U28; assumed: section 6, comment 6847932993, Q10).
    /// </summary>
    private T Unheaded<T>(Func<T> parse)
    {
        var saved = headers;
        headers = 0;
        try
        {
            return parse();
        }
        finally
        {
            headers = saved;
        }
    }

    private bool EndsStatement() => At(TokenKind.Newline) || At(TokenKind.EndOfFile) || At(TokenKind.RightBrace) || At(TokenKind.Semicolon);

    /// <summary>
    /// A declaration tried speculatively (<see cref="Try"/>), because its first token is also how an expression statement can
    /// start: a plain name (a user type), a modifier or a built-in type's name, which the reading on L12 lets stand as a name,
    /// or the `(` of a function type (F11). False, with the cursor back where it was, when it is no declaration.
    /// </summary>
    private bool TryDeclaration(out Statement? declaration)
    {
        Statement? parsed = null;
        var ok = Try(() => parsed = ParseDeclaration(typeName: null));
        declaration = parsed;
        return ok;
    }

    /// <summary><c>use</c> brings in another folder or a package (F10), named by its path with <c>/</c> between its names, <c>use a/util</c>
    /// (section 8); a core word in the path is <c>reserved-word</c> (L12), and a <c>.</c> or <c>..</c> where a name stands is <c>syntax</c>.</summary>
    private UseStatement ParseUse()
    {
        var use = Advance();
        var parts = new List<string> { ExpectName("a folder or package name").Text };
        while (Match(TokenKind.Slash))
        {
            parts.Add(ExpectName("a name").Text);
        }

        if (At(TokenKind.Dot))
        {
            throw new ParseError(ErrorLine(), $"a `use` path has `/` between its names, found {Current}");
        }

        return new UseStatement(use.Line, string.Join('/', parts));
    }

    /// <summary>The string after <c>extern</c>: the C calling convention, <c>"C"</c>, the one R16 and R17 write; another is text no rule gives a meaning (E4).</summary>
    private void ExpectConvention()
    {
        committed = true; // `extern` and a string: a declaration, a block of them or a type, whatever follows
        var convention = Current;
        if (convention.Kind != TokenKind.StringLiteral || convention.Value is not StringLiteralValue { PlainText: "C" })
        {
            throw new ParseError(ErrorLine(), $"`extern` takes the convention \"C\" (R16, R17), found {convention}");
        }

        Advance();
    }

    /// <summary>
    /// R16: a block of the functions of a C library, <c>extern "C" { long write(int fd, byte* buf, long n) }</c>, with the library
    /// after <c>in</c> where one is named, <c>extern "C" in "dbghelp" { ... }</c>. Its body opens on the line of <c>extern</c> (C1)
    /// and holds a declaration with no body on each line; which modifiers, types and defaults a declaration may take is the checker's.
    /// </summary>
    private ExternBlock ParseExternBlock()
    {
        var keyword = Advance();
        ExpectConvention();
        string? library = null;
        if (MatchKeyword("in"))
        {
            if (Current.Kind != TokenKind.StringLiteral || Current.Value is not StringLiteralValue { PlainText: { } name })
            {
                throw Fail("the name of the library as a string, `in \"dbghelp\"`");
            }

            library = name;
            Advance();
        }

        ExpectOpeningBrace(keyword.Line, "the block of `extern`");
        var saved = suppressNewlines;
        suppressNewlines = 0;
        var functions = new List<ExternFunction>();
        while (true)
        {
            SkipNewlines();
            if (At(TokenKind.RightBrace) || At(TokenKind.EndOfFile))
            {
                break;
            }

            var startIndex = index;
            try
            {
                functions.Add(ParseExternFunction());
                EndStatement();
            }
            catch (ParseError e)
            {
                FailStatement(e, startIndex, 0);
            }
        }

        Expect(TokenKind.RightBrace, "`}`");
        suppressNewlines = saved;
        return new ExternBlock(keyword.Line, library, functions);
    }

    /// <summary>A function of a block of R16: its signature, which ends its line, with no body, its last parameter <c>...</c> where it takes a variable count of arguments.</summary>
    private ExternFunction ParseExternFunction()
    {
        var start = Current;
        var modifiers = ParseModifiers();
        var returnType = ParseType();
        var name = ExpectName("the name of the C function");
        Expect(TokenKind.LeftParen, "`(`");
        suppressNewlines++;
        var parameters = new List<Parameter>();
        var variadic = false;
        if (!At(TokenKind.RightParen))
        {
            do
            {
                if (Match(TokenKind.Ellipsis))
                {
                    variadic = true; // R16: `...` is the last parameter, so what follows it is text no rule gives a meaning (E4)
                    break;
                }

                parameters.Add(ParseParameter(typesOptional: false));
            }
            while (Match(TokenKind.Comma));
        }

        suppressNewlines--;
        Expect(TokenKind.RightParen, "`)`");
        return new ExternFunction(start.Line, modifiers, returnType, name.Text, parameters, variadic);
    }

    /// <summary>
    /// R11: <c>asm("add {r}, 1", r = inout(reg) count)</c>, a statement of its own: its templates, string literals the lexer read
    /// with no hole, then its operands as Rust writes them (<see cref="ParseAsmOperand"/>).
    /// </summary>
    private AsmStatement ParseAsm()
    {
        var keyword = Advance();
        Expect(TokenKind.LeftParen, "`(`");
        suppressNewlines++;
        var templates = new List<AsmTemplate>();
        var operands = new List<AsmOperand>();
        do
        {
            if (Current.Kind == TokenKind.StringLiteral && Current.Value is StringLiteralValue { IsTemplate: true } template)
            {
                templates.Add(new AsmTemplate(Advance().Line, template.PlainText!, template.LineStarts));
            }
            else if (templates.Count == 0)
            {
                throw Fail("the template of the `asm`, a string literal");
            }
            else
            {
                operands.Add(ParseAsmOperand());
            }
        }
        while (Match(TokenKind.Comma));

        suppressNewlines--;
        Expect(TokenKind.RightParen, "`)`");
        return new AsmStatement(keyword.Line, templates, operands);
    }

    /// <summary>
    /// L18 with T37: whether the first <c>(</c> from the cursor closes on a <c>)</c> that <c>=&gt;</c> or <c>{</c> follows, the
    /// shape of a function's parameters before its body, so that <c>const assert(int x) =&gt; const(x)</c> declares a function
    /// named <c>assert</c> whose type is named <c>const</c>, as it did before <c>const assert</c> was a statement, and every other
    /// <c>const assert(</c> is the statement (§4, the owner, 2026-11-06); an <c>=&gt;</c> inside the
    /// parentheses, of a lambda in the condition or of a parameter's function type, decides nothing.
    /// </summary>
    private bool BodyFollowsTheParentheses()
    {
        var depth = 0;
        for (var i = index; i < tokens.Count && tokens[i].Kind != TokenKind.EndOfFile; i++)
        {
            if (tokens[i].Kind == TokenKind.LeftParen)
            {
                depth++;
            }
            else if (tokens[i].Kind == TokenKind.RightParen && --depth == 0)
            {
                var next = i + 1;
                while (suppressNewlines > 0 && next < tokens.Count && tokens[next].Kind == TokenKind.Newline)
                {
                    next++;
                }

                return next < tokens.Count && tokens[next].Kind is TokenKind.Arrow or TokenKind.LeftBrace;
            }
        }

        return false;
    }

    /// <summary>
    /// T37: <c>const assert(condition, text)</c>, the text a string literal, whose holes the checker fills while the program compiles
    /// *(assumed, §4: as Rust's <c>assert!</c> takes its message as a literal)*.
    /// </summary>
    private ConstAssertStatement ParseConstAssert()
    {
        var keyword = Advance(); // `const`
        Advance(); // `assert`
        Expect(TokenKind.LeftParen, "`(`");
        suppressNewlines++;
        var condition = ParseExpression();
        Expect(TokenKind.Comma, "`,` and the text of the `const assert`");
        var text = Expect(TokenKind.StringLiteral, "the text of the `const assert`, a string literal");
        suppressNewlines--;
        SkipNewlines();
        Expect(TokenKind.RightParen, "`)`");
        return new ConstAssertStatement(keyword.Line, condition, ParseStringLiteral(text));
    }

    /// <summary>
    /// Y1: <c>test "name" { ... }</c>, its name a string literal of one line, plain or raw, with at least one character, a hole in it, a
    /// <c>"""</c> block and the empty name <c>syntax</c>, its block opening on the line of its name
    /// as C1 has an <c>if</c>'s, after its words where it writes them (<see cref="TestWords"/>); it stands at the top level of a file alone, and inside a block it is <c>syntax</c> (E4), read all the same, as R16's
    /// block is, so that the rest of the file is read. Y8: <c>test cluster N seed S { ... }</c> of section 13, whose words and body are
    /// passed over, as an actor's <c>per</c> is (U1), and kept for the checker's <c>not supported</c>.
    /// </summary>
    private TestDeclaration ParseTest()
    {
        var word = Advance(); // `test`
        if (statementDepth > 1)
        {
            ReportSyntax(word.Line, "a `test` block stands at the top level of a file alone (Y1)");
        }

        if (!At(TokenKind.StringLiteral))
        {
            Advance(); // `cluster`
            return new TestDeclaration(word.Line, null, null, PassOverClusterTest(), Cluster: true);
        }

        var name = Advance();
        var text = ((StringLiteralValue)name.Value!).PlainText;
        if (text is null && statementDepth == 1)
        {
            ReportSyntax(name.Line, "the name of a test is a plain string, with no interpolation (Y1)");
        }
        else if (name.Text.Contains('\n') && statementDepth == 1)
        {
            // Y1: a literal of one line, plain or raw, so that a name fits its result line; a `"""` block, raw or not, is none (L13, L20)
            ReportSyntax(name.Line, "the name of a test is a string literal of one line, not a `\"\"\"` block (Y1)");
        }
        else if (text is "" && statementDepth == 1)
        {
            ReportSyntax(name.Line, "the name of a test has at least one character (Y1)");
        }

        var (bound, tags, skip) = TestWords(word.Line);
        return new TestDeclaration(word.Line, text, name.Text, ParseBlockAfter(tokens[index - 1].Line, "a `test`"), Bound: bound, Tags: tags, Skip: skip);
    }

    /// <summary>
    /// Y16, Y18, Y27: the words after a test's name and before its block, in any order, each once (§13, the owner, 2026-12-16, issue 833,
    /// comment 7772341891, "Any order, once each"): <c>within</c> and a number literal, its sign included, as the declaration's clause of
    /// U41 takes one (<see cref="PolicyValue"/>), so that the runner reads the bound from the build (assumed: the literal alone, the reading
    /// of the build); <c>tags</c> and one name or more, separated by commas, none twice, a word of a test, <c>within</c>, <c>skip</c>,
    /// <c>tags</c> or <c>rows</c>, being no tag's name, since it is read as its word wherever the words after a test's name stand, as C#
    /// reads a reserved keyword, <c>class</c> among them, as its word, so that one right after <c>tags</c> starts its own
    /// form and leaves <c>tags</c> with no name (§13, the owner, 2026-12-17, issue 833, comment 7798503359, "Ends the tag list"), and
    /// one after a comma leaves the comma with none (assumed: the answer's reason, read for a comma); and <c>skip</c> and its reason, a string literal of
    /// one line, plain or raw, with no hole and at least one character, as a test's name is (Y1). A word written twice, <c>tags</c> with no
    /// name or a comma with none after it, a name written twice among the tags and a <c>skip</c> with no such literal after it are
    /// <c>syntax</c> at the line of the <c>test</c>, <paramref name="line"/>, the statement given up (E4; §13, assumed: issue 833, comment
    /// 7772341891, which lists the defaults of the product pass of comment 7772358161, and for the reason the form of a name, Y1, the
    /// default of pull request 859, in its description). The words are words only here, so that a
    /// variable may be named <c>tags</c> or <c>skip</c> (Y27), and a word that is none of them is no word, which the block's C1 reads.
    /// </summary>
    private (Expression? Bound, IReadOnlyList<string>? Tags, string? Skip) TestWords(int line)
    {
        Expression? bound = null;
        List<string>? tags = null;
        string? skip = null;
        while (Current is { Kind: TokenKind.Name, Text: "within" or "tags" or "skip" } word)
        {
            if (word.Text switch { "within" => bound is not null, "tags" => tags is not null, _ => skip is not null })
            {
                throw new ParseError(line, $"the word `{word.Text}` stands once after a test's name (Y27)");
            }

            Advance();
            switch (word.Text)
            {
                case "within":
                    bound = PolicyValue("a number literal after `within`, `test \"x\" within 10min { ... }` (Y16)");
                    break;
                case "tags":
                    tags = [];
                    do
                    {
                        if (!At(TokenKind.Name) || Current.Text is "within" or "skip" or "tags" or "rows")
                        {
                            throw new ParseError(line, "`tags` takes the names of the test's tags, separated by commas, `tags slow, net`, and a word of a test is none (Y27)");
                        }

                        var tag = Advance().Text;
                        if (tags.Contains(tag))
                        {
                            throw new ParseError(line, $"the tag `{tag}` stands once among a test's tags (Y27)");
                        }

                        tags.Add(tag);
                    }
                    while (Match(TokenKind.Comma));
                    break;
                default:
                    if (!At(TokenKind.StringLiteral) || ((StringLiteralValue)Current.Value!).PlainText is not { Length: > 0 } reason || Current.Text.Contains('\n'))
                    {
                        throw new ParseError(line, "`skip` takes its reason, a string literal of one line with no hole and at least one character, `skip \"why\"` (Y18)");
                    }

                    Advance();
                    skip = reason;
                    break;
            }
        }

        return (bound, tags, skip);
    }

    /// <summary>Y8: the words of <c>test cluster</c> up to the block that opens on their line, and the block, passed over; an empty block that ends on the line of its closing brace.</summary>
    private Block PassOverClusterTest()
    {
        var open = 0;
        while (!(At(TokenKind.LeftBrace) && open == 0))
        {
            if (At(TokenKind.EndOfFile) || (At(TokenKind.Newline) && open == 0))
            {
                throw Fail("the block of `test cluster`, on its line (Y8, C1)");
            }

            open = Current.Kind is TokenKind.LeftParen or TokenKind.LeftBracket ? open + 1
                : Current.Kind is TokenKind.RightParen or TokenKind.RightBracket ? Math.Max(0, open - 1)
                : open;
            Advance();
        }

        var brace = Advance();
        for (var depth = 1; depth > 0;)
        {
            if (At(TokenKind.EndOfFile))
            {
                throw Fail("`}`");
            }

            var token = Advance();
            depth += token.Kind == TokenKind.LeftBrace ? 1 : token.Kind == TokenKind.RightBrace ? -1 : 0;
        }

        return new Block(brace.Line, [], tokens[index - 1].Line);
    }

    /// <summary>Y6: <c>check condition</c>, the condition read as any expression is, with its text as written (<see cref="WrittenBetween"/>).</summary>
    private AssertionStatement ParseAssertion()
    {
        var word = Advance(); // `check`
        var first = index;
        var condition = ParseExpression();
        return new AssertionStatement(word.Line, condition, WrittenBetween(first, index - 1));
    }

    /// <summary>Y10: <c>advance d</c>, its duration read as any expression is.</summary>
    private AdvanceStatement ParseAdvance()
    {
        var word = Advance(); // `advance`
        return new AdvanceStatement(word.Line, ParseExpression());
    }

    /// <summary>
    /// Y9: <c>mock X with Y</c>, two types; tried, so that where no <c>with</c> and type follow the first type, the word is a name, a type
    /// named <c>mock</c> in <c>mock x = 1</c> among such uses (L18). False, with the cursor back where it was, when it is no <c>mock</c>.
    /// </summary>
    private bool TryMock(out Statement? statement)
    {
        var word = Current;
        TypeSyntax? target = null;
        TypeSyntax? replacement = null;
        var ok = Try(() =>
        {
            Advance();
            target = ParseType();
            if (!AtKeyword("with"))
            {
                throw Fail("`with` and the type that stands in for the first (Y9)");
            }

            Advance();
            replacement = ParseType();
        });
        statement = ok ? new MockStatement(word.Line, target!, replacement!) : null;
        return ok;
    }

    /// <summary>
    /// F10's text of the tokens from <paramref name="first"/> to <paramref name="last"/>, the line breaks after the last passed over: each
    /// token as the source writes it, and what stands between two tokens, spaces, line breaks and comments, one space, so that a condition
    /// over several lines reads as one line; a <c>&gt;</c> of a <c>&gt;&gt;</c> the type arguments took apart (<see cref="ExpectGreater"/>)
    /// stands between its two tokens as written.
    /// </summary>
    private string WrittenBetween(int first, int last)
    {
        while (last > first && tokens[last].Kind is TokenKind.Newline or TokenKind.EndOfFile)
        {
            last--;
        }

        var text = new System.Text.StringBuilder();
        var end = -1;
        for (var i = first; i <= last; i++)
        {
            var token = tokens[i];
            if (token.Kind is TokenKind.Newline or TokenKind.EndOfFile)
            {
                continue;
            }

            if (end >= 0 && token.Offset > end)
            {
                var gap = System.Text.RegularExpressions.Regex.Replace(source.Text[end..token.Offset], "//[^\n]*", " ");
                text.Append(System.Text.RegularExpressions.Regex.Replace(gap, "[ \t\r\n]+", " "));
            }

            text.Append(source.Text, token.Offset, token.Text.Length);
            end = token.Offset + token.Text.Length;
        }

        return text.ToString();
    }

    /// <summary>
    /// An operand of an <c>asm</c> in Rust's shape (R11): <c>name =</c> where it has a name, a word, then a list in parentheses
    /// (<c>in(reg)</c>, <c>out("eax")</c>, <c>clobber_abi("C")</c>, <c>options(nostack)</c>), then the value and a place after
    /// <c>=&gt;</c>, or a block (<c>label { ... }</c>). Which words, register classes and shapes are Rust's is the checker's
    /// (<c>asm-operand</c>), so a word the parser does not know parses as any other.
    /// </summary>
    private AsmOperand ParseAsmOperand()
    {
        var start = Current;
        string? name = null;
        if ((At(TokenKind.Name) || At(TokenKind.Keyword)) && Peek().Kind == TokenKind.Assign)
        {
            name = Advance().Text;
            Advance(); // `=`
        }

        if (!At(TokenKind.Name) && !At(TokenKind.Keyword))
        {
            throw Fail("an operand of the `asm`, `in(reg) x`, `const 1` or `options(nostack)`");
        }

        var word = Advance();
        if (At(TokenKind.LeftBrace))
        {
            if (Current.Line != word.Line)
            {
                Report(ErrorIds.BracesRequired, word.Line, $"the block of `{word.Text}` opens on its line, not on the next (C1)");
            }

            return new AsmOperand(start.Line, name, word.Text, null, null, null, ParseBlock());
        }

        List<AsmArgument>? arguments = null;
        if (word.Text is not ("const" or "sym") && Match(TokenKind.LeftParen)) // Rust's `const` takes a value, `const (N * 2)`, and `sym` a path, both read as a value the checker judges
        {
            arguments = [];
            if (!At(TokenKind.RightParen))
            {
                do
                {
                    var argument = Current;
                    if (argument.Kind == TokenKind.StringLiteral && argument.Value is StringLiteralValue { PlainText: { } text })
                    {
                        arguments.Add(new AsmArgument(Advance().Line, text, Quoted: true));
                    }
                    else if (argument.Kind is TokenKind.Name or TokenKind.Keyword)
                    {
                        arguments.Add(new AsmArgument(Advance().Line, argument.Text, Quoted: false));
                    }
                    else
                    {
                        throw Fail("a register class, a register, an ABI or an option");
                    }
                }
                while (Match(TokenKind.Comma));
            }

            Expect(TokenKind.RightParen, "`)`");
            if (At(TokenKind.Comma) || At(TokenKind.RightParen))
            {
                return new AsmOperand(start.Line, name, word.Text, arguments, null, null, null); // `clobber_abi(...)`, `options(...)`
            }
        }

        var value = ParseAsmValue();
        var output = Match(TokenKind.Arrow) ? ParseAsmValue() : null;
        return new AsmOperand(start.Line, name, word.Text, arguments, value, output, null);
    }

    /// <summary>The value of an operand of an <c>asm</c>, where <c>x =&gt; y</c> is the operand split into what goes in and where the result goes (R11), no lambda.</summary>
    private Expression ParseAsmValue()
    {
        var saved = noLambda;
        noLambda = true;
        try
        {
            return ParseExpression();
        }
        finally
        {
            noLambda = saved;
        }
    }

    // ---- blocks and control flow ---------------------------------------------------------------

    /// <summary>
    /// A block that must open on <paramref name="line"/> (C1): a line break before the brace, or no brace, is <c>braces-required</c>
    /// there, and the body is read all the same. <paramref name="reported"/> says whether the error was reported, so that the
    /// construct adds none for what follows it (E1). A statement in place of the block is read as the block's one statement
    /// (recovery, README); what else stands on the line, a <c>;</c> or text after that statement, goes with the one error.
    /// </summary>
    private Block ParseBlockAfter(int line, string what, out bool reported)
    {
        reported = false;
        if (At(TokenKind.LeftBrace))
        {
            return ParseBlock();
        }

        reported = true;
        if (At(TokenKind.Newline) && PeekPastNewlines().Kind == TokenKind.LeftBrace)
        {
            Report(ErrorIds.BracesRequired, line, $"the block of {what} opens on its line, not on the next (C1)");
            SkipNewlines();
            return ParseBlock();
        }

        Report(ErrorIds.BracesRequired, line, $"{what} takes a block between braces");
        while (At(TokenKind.Semicolon))
        {
            Advance(); // `if x;`: the `;` goes with the missing block's error, not a `semicolon` of its own (E1)
        }

        if (EndsStatement())
        {
            return new Block(line, [], line);
        }

        try
        {
            var statement = ParseStatement();
            if (!EndsStatement() && !AtKeyword("else"))
            {
                throw new ParseError(ErrorLine(), $"the rest of the line after {what} is given up");
            }

            return new Block(line, [statement], statement.Line);
        }
        catch (ParseError e) when (!e.Reported)
        {
            // `if x y {` or `if x = 1 {`: the text after the missing block is given up under the one `braces-required`, as
            // ExpectOpeningBrace gives up a construct whose brace is missing
            throw new ParseError(e.Line, e.Message) { Reported = true };
        }
    }

    private Block ParseBlockAfter(int line, string what) => ParseBlockAfter(line, what, out _);

    /// <summary>
    /// The <c>{</c> of a body that opens on the line of its construct (C1): one on the next line is <c>braces-required</c> at the
    /// construct's line, and the body still parses; one that is missing altogether is the same error there, and the statement is given up.
    /// </summary>
    private void ExpectOpeningBrace(int line, string what)
    {
        if (At(TokenKind.LeftBrace) && index > 0 && tokens[index - 1].Kind == TokenKind.Newline)
        {
            Report(ErrorIds.BracesRequired, line, $"{what} opens on its own line"); // the line break was passed over inside parentheses or brackets (L4)
        }

        if (BraceOnNextLine())
        {
            Report(ErrorIds.BracesRequired, line, $"{what} opens on its own line");
            SkipNewlines();
        }

        if (!At(TokenKind.LeftBrace))
        {
            Report(ErrorIds.BracesRequired, line, $"{what} takes a block between braces");
            throw new ParseError(line, $"{what} takes a block between braces") { Reported = true };
        }

        Advance();
    }

    private bool BraceOnNextLine() => At(TokenKind.Newline) && PeekPastNewlines().Kind == TokenKind.LeftBrace;

    private Block ParseBlock()
    {
        var open = Expect(TokenKind.LeftBrace, "`{`");
        var statements = ParseStatementsUntil(TokenKind.RightBrace);
        var saved = suppressNewlines;
        suppressNewlines = 0;
        var close = Expect(TokenKind.RightBrace, "`}`");
        suppressNewlines = saved;
        return new Block(open.Line, statements, close.Line);
    }

    private IfStatement ParseIf()
    {
        var keyword = Advance();
        var condition = Header();
        // C1: the block opens where the condition ends, and E1: a block that is missing or opens on the next line is an error of the
        // whole `if`, reported on the line of its condition, its last line when the condition runs over several lines (the two rules
        // record the owner's choices of 2026-10-10 and 2026-10-11); a statement in its place is read as the block's one statement
        var then = ParseBlockAfter(tokens[index - 1].Line, "`if`", out var reported);
        Statement? elseClause = null;
        if (AtKeyword("else"))
        {
            Advance();
            elseClause = ParseElseClause(reported);
        }
        else if (At(TokenKind.Newline) && PeekPastNewlines().IsKeyword("else") && !ElseStartsAnArm())
        {
            // C2, E4: `else` on a line of its own is `syntax` at its line; the branch still parses, so that the one error stands. An
            // `if` whose block already drew `braces-required` adds none for it: the C# brace style, every brace on a line of its
            // own, is one error per `if` (E1)
            SkipNewlines();
            var token = Advance();
            if (!reported)
            {
                ReportSyntax(token.Line, "`else` follows the closing brace of the `if` block on the same line");
            }

            elseClause = ParseStrayElseClause(token.Line);
        }

        return new IfStatement(keyword.Line, condition, then, elseClause);
    }

    /// <summary>The clause after <c>else</c> (C2): an <c>if</c>, or a block, whose <c>{</c> on the next line is <c>braces-required</c> at the line of the word <c>else</c> (C1) unless <paramref name="reported"/> says the construct has its one error already (E1).</summary>
    private Statement ParseElseClause(bool reported)
    {
        if (AtKeyword("if"))
        {
            return ParseIf();
        }

        if (reported && BraceOnNextLine())
        {
            SkipNewlines();
            return ParseBlock();
        }

        return ParseBlockAfter(tokens[index - 1].Line, "`else`");
    }

    /// <summary>The clause of a stray <c>else</c>, whose error is reported: a block, on this line or the next, or an <c>if</c> parses; anything else is given up under that one error (E1).</summary>
    private Statement ParseStrayElseClause(int line)
    {
        if (At(TokenKind.LeftBrace) || AtKeyword("if") || BraceOnNextLine())
        {
            return ParseElseClause(reported: true);
        }

        throw new ParseError(line, "`else` takes a block") { Reported = true };
    }

    private WhileStatement ParseWhile()
    {
        var keyword = Advance();
        var condition = Header();
        return new WhileStatement(keyword.Line, condition, ParseBlockAfter(tokens[index - 1].Line, "`while`")); // C1: the last line of the header
    }

    private ForInStatement ParseFor()
    {
        var keyword = Advance();
        if (At(TokenKind.LeftParen))
        {
            throw new ParseError(keyword.Line, "a loop is `for name in collection { }`; the three-part `for` does not exist (C8)");
        }

        var variable = ExpectName("the loop variable");
        LoopName? second = null;
        if (Match(TokenKind.Comma))
        {
            var value = ExpectName("the loop variable"); // C6: `for key, value in map`, an entry's key and its value under two names
            second = new LoopName(value.Line, value.Text);
        }

        if (!MatchKeyword("in"))
        {
            throw Fail("`in`");
        }

        var collection = Header();
        var body = ParseBlockAfter(tokens[index - 1].Line, "`for`");
        List<MatchArm>? arms = null;
        var elseLine = 0;
        if (AtKeyword("else"))
        {
            var elseKeyword = Advance(); // S16: `for line in f.Lines() { } else { Case => ... }` handles the loop's failures as O5 handles a call's
            elseLine = elseKeyword.Line;
            arms = ParseArms(elseKeyword.Line, "`else`");
        }
        else if (At(TokenKind.Newline) && PeekPastNewlines().IsKeyword("else") && !ElseStartsAnArm())
        {
            // C2, E4: as after an `if`, `else` on a line of its own is `syntax` at its line; its arms still parse, so that the one error stands (E1)
            SkipNewlines();
            var stray = Advance();
            ReportSyntax(stray.Line, "`else` follows the closing brace of the loop's block on the same line");
            elseLine = stray.Line;
            arms = ParseArms(stray.Line, "`else`");
        }

        return new ForInStatement(keyword.Line, variable.Text, variable.Line, collection, body, second, arms, elseLine);
    }

    private MatchStatement ParseMatchStatement()
    {
        var keyword = Advance();
        var subject = Header();
        return new MatchStatement(keyword.Line, subject, ParseArms(keyword.Line, "`match`"));
    }

    /// <summary>The arms of a <c>match</c> or of a postfix <c>else</c>, one per line between braces, which a header's reading does not reach (<see cref="Unheaded"/>);
    /// <paramref name="valued"/> arms are those of a <c>match</c> used as a value and of a postfix <c>else</c>, whose bodies can give a value (C9, O5).</summary>
    private List<MatchArm> ParseArms(int line, string what, bool valued = false) => Unheaded(() => ParseArmsBetweenBraces(line, what, valued));

    /// <summary>
    /// C9, O5: the body of an arm that can give a value. One that opens with <c>match</c> is a <c>match</c> used as a value, with what follows it,
    /// as the value of a declaration reads it, where a statement's reading takes it as a <c>match</c> used as a statement (issue 709, comment
    /// 7354292191: the arms of a <c>match</c> used as a value and of a postfix <c>else</c>). Where the arm of a postfix <c>else</c> gives no value,
    /// its success being <c>void</c> or no arm of such a <c>match</c> giving one (<c>MatchExpression.GivesValue</c>), the checker and the emitter
    /// read such a <c>match</c> as a statement (<c>Checker.CheckStatement</c>).
    /// </summary>
    private Statement ParseValuedArmBody()
    {
        if (!AtKeyword("match") || !CanStartExpression(Peek().Kind))
        {
            return ParseStatement();
        }

        statementDepth++;
        try
        {
            var line = Current.Line;
            return new ExpressionStatement(line, ParseExpression());
        }
        finally
        {
            statementDepth--;
        }
    }

    private List<MatchArm> ParseArmsBetweenBraces(int line, string what, bool valued)
    {
        if (At(TokenKind.LeftBrace) && index > 0 && tokens[index - 1].Kind == TokenKind.Newline)
        {
            // C1 inside parentheses or brackets: the line break before the brace was passed over (L4), and the arms still open on the next line
            Report(ErrorIds.BracesRequired, line, $"the arms of {what} open on its line");
        }

        if (!At(TokenKind.LeftBrace))
        {
            if (At(TokenKind.Newline) && PeekPastNewlines().Kind == TokenKind.LeftBrace)
            {
                Report(ErrorIds.BracesRequired, line, $"the arms of {what} open on its line");
                SkipNewlines();
            }
            else
            {
                // C1: arms that are missing, or a statement in their place, are an error of the whole construct at its line (the record, 2026-10-10)
                Report(ErrorIds.BracesRequired, line, $"the arms of {what} stand between braces");
                throw new ParseError(line, $"the arms of {what} stand between braces") { Reported = true };
            }
        }

        var saved = suppressNewlines;
        suppressNewlines = 0;
        Advance(); // `{`
        var arms = new List<MatchArm>();
        var sawElse = false;
        while (true)
        {
            SkipNewlines();
            if (At(TokenKind.RightBrace) || At(TokenKind.EndOfFile))
            {
                break;
            }

            var armLine = Current.Line;
            var armIndex = index;
            try
            {
                var pattern = ParsePattern();
                Expect(TokenKind.Arrow, "`=>`");
                SkipNewlines();
                var body = At(TokenKind.LeftBrace) ? ParseBlock() : valued ? ParseValuedArmBody() : ParseStatement();
                if (sawElse)
                {
                    ReportSyntax(armLine, "no arm follows `else`, which matches whatever the arms before it did not (C9); an arm after it is `syntax` (E4)");
                }

                sawElse |= pattern is ElsePattern;
                arms.Add(new MatchArm(armLine, pattern, body));
                EndStatement();
            }
            catch (ParseError e)
            {
                FailStatement(e, armIndex, 0);
            }
        }

        Expect(TokenKind.RightBrace, "`}`");
        suppressNewlines = saved;
        return arms;
    }

    private Pattern ParsePattern()
    {
        var token = Current;
        if (token.IsKeyword("else"))
        {
            Advance();

            // C9: `else v` binds what no arm before it matched, as Rust's `v =>` (section 5, the owner, 2026-12-02, issue 706, comment
            // 7353285204); a word that is no name there is refused as one after an arm's type is
            string? name = null;
            if (At(TokenKind.Name) || (At(TokenKind.Keyword) && Peek().Kind == TokenKind.Arrow))
            {
                name = ExpectName("the name of the value").Text;
            }

            return new ElsePattern(token.Line, name);
        }

        // C9: an arm names a literal, `true`, `false` or `null`; D12: a value by its path, `Plan.Free`. The front end takes a `-`
        // before a number literal as part of it, as L17 reads the `-100` of `sbyte low = -100` as one literal with its sign. Nothing else is a value
        // pattern: `-y`, `"a".Length` or `Plan.Free(1)` there is text no rule gives a meaning (E4)
        if (token.Kind == TokenKind.Minus)
        {
            Advance();
            if (Current.Kind is not (TokenKind.IntegerLiteral or TokenKind.RealLiteral or TokenKind.UnitLiteral))
            {
                throw new ParseError(token.Line, "an arm names a literal; `-` stands before a number literal only (C9)");
            }

            return new ValuePattern(token.Line, new UnaryExpression(token.Line, TokenKind.Minus, ParsePrimary()));
        }

        if (token.Kind is TokenKind.IntegerLiteral or TokenKind.RealLiteral or TokenKind.StringLiteral or TokenKind.CharLiteral
            or TokenKind.UnitLiteral || token.IsKeyword("true") || token.IsKeyword("false") || token.IsKeyword("null"))
        {
            return new ValuePattern(token.Line, ParsePrimary());
        }

        if ((token.Kind == TokenKind.Name || token.Kind == TokenKind.Keyword) && Peek().Kind == TokenKind.Dot)
        {
            var path = ParsePrimary();
            while (At(TokenKind.Dot))
            {
                var dot = Advance();
                var member = At(TokenKind.Keyword) ? Advance() : ExpectName("a member name");
                path = new MemberAccess(dot.Line, path, member.Text, false);
            }

            return new ValuePattern(token.Line, path);
        }

        // C4: an arm names a case type, optionally followed by a name for the value as that type; a bare name is a type, never a constant
        var type = ParseType();
        string? binding = null;
        if (At(TokenKind.Name))
        {
            binding = Advance().Text;
        }
        else if (At(TokenKind.Keyword) && !AtKeyword("else") && Peek().Kind == TokenKind.Arrow)
        {
            binding = ExpectName("the name of the value").Text;
        }

        return new TypePattern(token.Line, type, binding);
    }

    // ---- declarations --------------------------------------------------------------------------

    private Modifiers ParseModifiers()
    {
        var modifiers = Modifiers.None;
        while (true)
        {
            var flag = Current switch
            {
                // R13: `thread` is a word only before `static`, and a name everywhere else (L18)
                { Kind: TokenKind.Name, Text: "thread" } when Peek().IsKeyword("static") => Modifiers.Thread,
                // K21: `closed` is a word only right before `class`, `data` or `interface`, and a name everywhere else (L18)
                { Kind: TokenKind.Name, Text: "closed" } when Peek().IsKeyword("class") || Peek().IsKeyword("data") || Peek().IsKeyword("interface") => Modifiers.Closed,
                // `extern "C"` before a function, its C calling convention (R16), or before a data type, C's layout (R17); before `(`
                // it starts the type of a C function (R17), which the type is read as
                { Kind: TokenKind.Keyword, Text: "extern" } when Peek().Kind == TokenKind.StringLiteral && Peek(2).Kind != TokenKind.LeftParen => Modifiers.Extern,
                { Kind: TokenKind.Keyword } => Current.Text switch
                {
                    "pub" => Modifiers.Pub,
                    "prot" => Modifiers.Prot,
                    "internal" => Modifiers.Internal,
                    "static" => Modifiers.Static,
                    "mut" => Modifiers.Mut,
                    "virtual" => Modifiers.Virtual,
                    "override" => Modifiers.Override,
                    "naked" => Modifiers.Naked, // R12
                    _ => Modifiers.None,
                },
                _ => Modifiers.None,
            };
            if (flag == Modifiers.None)
            {
                break;
            }

            if ((modifiers & flag) != 0)
            {
                // a reading under E4's general clause (README; a question for a design round): no rule gives a modifier written twice a
                // meaning, in a type body (K7: class bodies follow C#, which refuses it, CS1004) or outside one, and the id could be the
                // checker's; the front end reports `syntax`
                throw new ParseError(Current.Line, $"`{Current.Text}` is written twice");
            }

            if (((modifiers | flag) & (Modifiers.Pub | Modifiers.Internal)) == (Modifiers.Pub | Modifiers.Internal))
            {
                // F9: `pub` shows a member everywhere and `internal` in its folder alone, so the two contradict each other, as C# refuses two
                // access modifiers (CS0107); a reading under E4's general clause, as a modifier written twice is above
                throw new ParseError(Current.Line, "`pub` and `internal` both stand before one declaration: it takes one of them (F9)");
            }

            modifiers |= flag;
            Advance();
            if (flag == Modifiers.Extern)
            {
                ExpectConvention();
            }
        }

        return modifiers;
    }

    /// <summary>
    /// A declaration that starts with modifiers or a type: a variable (V2 to V4), a function (F1), or
    /// in a type body a field, a method or a constructor (K7, K14). <paramref name="typeName"/> is the
    /// name of the type whose body is parsed, or null outside one.
    /// </summary>
    private Statement ParseDeclaration(string? typeName)
    {
        var start = Current;
        var modifiers = ParseModifiers();
        if (At(TokenKind.Keyword) && Current.Text is "data" or "class" or "interface" or "enum" or "flags" or "actor" or "impl")
        {
            committed = true; // `pub class`: a type declaration, whatever follows; an error in its body is reported where it stands
            return ParseTypeDeclaration(modifiers);
        }

        if (Current is { Kind: TokenKind.Name, Text: "union" } && Peek().Kind == TokenKind.Name && Peek(2).Kind is TokenKind.LeftParen or TokenKind.Less
            && TryUnion(modifiers, out var union))
        {
            return union!; // D22: `union` is a word at the start of a declaration of a named union alone, and a name everywhere else (L18)
        }

        // `mut x = 1`: a declaration without a written type (V2); in a type body a field without one, the reading on K7 with V2 the
        // README lists (K7 shows a field as `Type name`, V2 speaks of variables, and the record's actor bodies write
        // `mut users = Map<int, User>()`). The modifiers beside `mut` stay on the node: which of them apply is the checker's.
        if ((modifiers & Modifiers.Mut) != 0 && (At(TokenKind.Name) || At(TokenKind.Keyword)) && Peek().Kind == TokenKind.Assign)
        {
            var name = ExpectName("the name of the variable");
            committed = true; // `mut name =`: a declaration, whatever follows
            Advance(); // `=`
            SkipNewlines();
            var untypedValue = ParseExpression();
            return typeName is null
                ? new VariableDeclaration(start.Line, modifiers, null, name.Text, untypedValue)
                : new FieldDeclaration(start.Line, modifiers, null, name.Text, untypedValue);
        }

        // a constructor: the type's own name before `(`
        if (typeName is not null && At(TokenKind.Name) && Current.Text == typeName && Peek().Kind == TokenKind.LeftParen)
        {
            var name = Advance();
            var parameters = ParseParameters(typesOptional: false);
            IReadOnlyList<Argument>? thisArguments = null;
            IReadOnlyList<Argument>? baseArguments = null;
            if (Match(TokenKind.Colon))
            {
                if (MatchKeyword("this"))
                {
                    thisArguments = ParseArguments();
                }
                else if (At(TokenKind.Name) && Current.Text == "base")
                {
                    // K14, L18: `base` is a word right after a constructor's `:` and a name everywhere else, as `as` in a `use` line (F10)
                    Advance();
                    baseArguments = ParseArguments();
                }
                else
                {
                    throw Fail("`this` or `base`");
                }
            }

            var contracts = ParseContracts(); // I4: before the body, as a function's
            var body = Detached(() => ParseBlockAfter(name.Line, "the constructor"));
            return new ConstructorDeclaration(start.Line, modifiers, name.Text, parameters, thisArguments, baseArguments, body, contracts);
        }

        var type = ParseType();
        var declared = ExpectName("a name after the type");
        if (At(TokenKind.Assign))
        {
            committed = true; // `Type name =`: a declaration, whatever follows
            Advance();
            SkipNewlines();
            var value = ParseExpression();
            return typeName is null
                ? new VariableDeclaration(start.Line, modifiers, type, declared.Text, value) // every modifier written stays on the node (the checker judges them)
                : new FieldDeclaration(start.Line, modifiers, type, declared.Text, value);
        }

        if (At(TokenKind.LeftParen) || At(TokenKind.Less))
        {
            committed = true; // `Type name(`: a function, whatever follows
            return Detached(() => ParseFunctionRest(start.Line, modifiers, type, declared, typeName));
        }

        if (typeName is not null && At(TokenKind.Arrow))
        {
            // K7: `pub int Count => names.Count` in a type body, a read-only property whose body is one expression (section 4: the
            // owner, 2026-11-03); which kind of body may hold one is the checker's
            committed = true; // `Type name =>`: a property, whatever follows
            Advance();
            SkipNewlines();
            return new FunctionDeclaration(start.Line, modifiers, type, declared.Text, [], [], Detached(ParseExpression), null, Property: true);
        }

        if (typeName is null && file && statementDepth == 1 && expansionDepth == 0 && table.Lists.Contains(declared.Text) && EndsStatement())
        {
            // J12: the list a keyword's `into` names, declared at the top level with its type and no value (record section 9, the owner,
            // 2026-11-29, issue 667, comment 7255855111, Q40); the uses' entries become its value once the file is read (FillLists)
            return new VariableDeclaration(start.Line, modifiers, type, declared.Text, null) { Filled = true };
        }

        if (typeName is null && (modifiers & (Modifiers.Static | Modifiers.Mut)) == (Modifiers.Static | Modifiers.Mut) && EndsStatement())
        {
            return new VariableDeclaration(start.Line, modifiers, type, declared.Text, null); // R13: state without an initial value, the checker's `static-state`
        }

        if (typeName is not null && EndsStatement())
        {
            // K7, K14: `int x` in a class body, a field a constructor assigns; whether another kind of body may hold one is the checker's
            return new FieldDeclaration(start.Line, modifiers, type, declared.Text, null);
        }

        if (EndsStatement())
        {
            // issue 696: a type and a name, two names in a row, are no expression, so the shape of a declaration is seen: its one error
            // (E1) is the value it lacks, `syntax` naming J12's list, the one declaration with its type and no value (the owner,
            // 2026-12-02, issue 696, comment 7342054272), where the statement read again as values gave an error for each part
            committed = true;
            throw new ParseError(start.Line, $"`{declared.Text}` is declared with its type and no value, which only a list a keyword's `into` names may be (J12): a variable takes its value at its declaration, `Type name = value` (V3, E4)");
        }

        throw Fail(typeName is null
            ? "`=` with the variable's value, or the parameters of a function"
            : "`=` with the field's value, `=>` with the property's, or the parameters of a method"); // K7: a property is `Type Name => expression` alone
    }

    private FunctionDeclaration ParseFunctionRest(int line, Modifiers modifiers, TypeSyntax returnType, Token name, string? typeName)
    {
        if ((modifiers & Modifiers.Naked) != 0 && (typeName is not null || statementDepth > 1))
        {
            // R12: `naked` stands before a function at the top level of a file alone; before a method or a function declared inside a
            // block of code it is `syntax` (E4), and the function is read all the same
            ReportSyntax(line, "`naked` stands before a function at the top level of a file alone (R12)");
        }

        var typeParameters = ParseTypeParameters();
        var parameters = ParseParameters(typesOptional: false);
        Expression? within = null;
        if (Current is { Kind: TokenKind.Name, Text: "within" })
        {
            // U39, U41: the declaration clause `pub T M(...) within d` bounds every call of the method (U39); its operand is a number
            // literal alone, its sign included, as a knob of a policy takes one (U26), anything else there being `syntax` (U41;
            // assumed: T13 of comment 6967625156, the literal alone), its type read as U40 reads a bound by the checker (U41; assumed:
            // a reading of the build, any number literal and its sign); whether the declaration is one a clause applies to is the
            // checker's (U41; assumed: T11 of comment 6967625156)
            Advance();
            within = PolicyValue("a number literal after `within`, `within 2s` (U41)");
            if (!At(TokenKind.Arrow) && !At(TokenKind.LeftBrace) && !EndsStatement() && !AtContract())
            {
                throw Fail("the body after the number literal of `within`, which stands alone (U41)");
            }
        }

        var contracts = ParseContracts();
        if (Match(TokenKind.Arrow))
        {
            SkipNewlines();
            return new FunctionDeclaration(line, modifiers, returnType, name.Text, typeParameters, parameters, ParseExpression(), null, Within: within, Contracts: contracts);
        }

        if (At(TokenKind.LeftBrace))
        {
            return new FunctionDeclaration(line, modifiers, returnType, name.Text, typeParameters, parameters, null, ParseBlock(), Within: within, Contracts: contracts);
        }

        if (typeName is not null && EndsStatement())
        {
            // C1, last sentence, which records the owner's choice of 2026-10-10: "A method signature inside a type body that ends its
            // line is the bodiless form of an interface member (K7), so its `{` on the next line is `syntax` (E4)"; whether this kind
            // of body may hold the form is the checker's
            return new FunctionDeclaration(line, modifiers, returnType, name.Text, typeParameters, parameters, null, null, Within: within, Contracts: contracts);
        }

        // C1: the body of a function outside a type body opens on the first line of its signature; one on the next line, one that
        // is missing (E1: an error of the whole construct) or a statement in its place is `braces-required` there
        return new FunctionDeclaration(line, modifiers, returnType, name.Text, typeParameters, parameters, null, ParseBlockAfter(line, "the body of a function"), Within: within, Contracts: contracts);
    }

    /// <summary>I1: whether the word of a contract, <c>requires</c> or <c>ensures</c>, stands here, after a signature's parameters.</summary>
    private bool AtContract() => Current is { Kind: TokenKind.Name, Text: "requires" or "ensures" };

    /// <summary>
    /// I1: the contracts after a function's parameters, on the line of its signature and before its body, <c>requires condition</c>
    /// and <c>ensures condition</c>, any number of each in any order, null where none stands. Each condition is read as a
    /// <c>check</c>'s is, with its text as written (Y6), and as the condition of a header is (<see cref="Header"/>), so that the
    /// <c>{</c> after it opens the body, and with no lambda at its top, so that the <c>=&gt;</c> after it opens an expression body as
    /// the <c>=&gt;</c> after the operand of an <c>asm</c> splits it (R11); inside brackets a lambda stands as anywhere. The words
    /// are names everywhere else (I1; assumed: section 13, words only where their form stands).
    /// </summary>
    private List<ContractClause>? ParseContracts()
    {
        List<ContractClause>? contracts = null;
        while (AtContract())
        {
            var word = Advance();
            var first = index;
            var savedNoLambda = noLambda;
            noLambda = true;
            headers++;
            Expression condition;
            try
            {
                condition = ParseExpression();
            }
            finally
            {
                headers--;
                noLambda = savedNoLambda;
            }

            (contracts ??= []).Add(new ContractClause(word.Line, word.Text == "ensures", new AssertionStatement(word.Line, condition, WrittenBetween(first, index - 1))));
        }

        return contracts;
    }

    private List<TypeParameter> ParseTypeParameters()
    {
        var result = new List<TypeParameter>();
        if (!At(TokenKind.Less))
        {
            return result;
        }

        Advance();
        suppressNewlines++;
        do
        {
            if (Current is { Kind: TokenKind.Name, Text: "const" } && Peek().Kind is TokenKind.Name or TokenKind.Keyword)
            {
                // T35: `const` before a type parameter's type is the word of a parameter that holds a constant, and a name elsewhere,
                // as `thread` is a word before `static` alone (L18); its default is a value as a unary operator reads one, before `,` or `>`
                var line = Advance().Line;
                var constant = ParseCoreType();
                var named = ExpectName("a type parameter");
                var value = Match(TokenKind.Assign) ? ParseUnary() : null;
                result.Add(new TypeParameter(line, named.Text, [], constant, value));
                continue;
            }

            var name = ExpectName("a type parameter");
            var limits = new List<TypeSyntax>();
            if (Match(TokenKind.Colon))
            {
                // T19: several limits are joined by `+` (Q4 of issue 605, comment 7051071380), and `&` there is text no rule gives a
                // meaning (E4) as any other token; a limit is read as a type, so that one that names no interface and no class, a union
                // and a function type among them, is the checker's `limit-not-interface` (Q6)
                do
                {
                    limits.Add(ParseType());
                }
                while (Match(TokenKind.Plus));
            }

            result.Add(new TypeParameter(name.Line, name.Text, limits));
        }
        while (Match(TokenKind.Comma));
        suppressNewlines--;
        ExpectGreater();
        return result;
    }

    private List<Parameter> ParseParameters(bool typesOptional)
    {
        Expect(TokenKind.LeftParen, "`(`");
        suppressNewlines++;
        var parameters = new List<Parameter>();
        if (!At(TokenKind.RightParen))
        {
            do
            {
                parameters.Add(ParseParameter(typesOptional));
            }
            while (Match(TokenKind.Comma));
        }

        suppressNewlines--;
        Expect(TokenKind.RightParen, "`)`");
        return parameters;
    }

    private Parameter ParseParameter(bool typesOptional)
    {
        var start = Current;
        var mut = MatchKeyword("mut");
        var move = MoveWord(); // U12: `move` before the type, or before an untyped lambda parameter, read as `mut` is
        if ((mut && move) || (At(TokenKind.Name) && Current.Text == "move" && Peek().IsKeyword("mut")))
        {
            // U12: a parameter takes one of `mut` and `move`, `syntax` for both, in either order (assumed, section 6)
            throw new ParseError(start.Line, "a parameter takes one of `mut` and `move`, not both (U12)");
        }

        TypeSyntax? type = null;
        if (typesOptional && At(TokenKind.Name) && Peek().Kind is TokenKind.Comma or TokenKind.RightParen)
        {
            NoKeywordName(Current, "a parameter's name"); // J9: a lambda's parameter, `(every) => 1` (Q25 (a), Q30 (a))
            var only = Advance();
            return new Parameter(start.Line, mut, null, only.Text, null, move);
        }

        type = ParseType();
        var name = ExpectName("the name of the parameter");
        Expression? defaultValue = null;
        if (Match(TokenKind.Assign))
        {
            defaultValue = ParseExpression(); // D11, F12: a default value after the name, `int Count = 1`
        }

        return new Parameter(start.Line, mut, type, name.Text, defaultValue, move);
    }

    /// <summary>
    /// U12: <c>move</c> before a parameter's type or before a parameter of a function type (section 6, a parameter written <c>move</c>),
    /// taken where a type or a name follows it, as <c>mut</c> stands there; before anything else it is a name, so that a parameter or a
    /// type named <c>move</c> reads as before, <c>(move) => void</c> and <c>int move</c>.
    /// </summary>
    private bool MoveWord()
    {
        if (!At(TokenKind.Name) || Current.Text != "move" || !(Peek().Kind is TokenKind.Name or TokenKind.LeftParen || (Peek().Kind == TokenKind.Keyword && CoreWords.TypeNames.Contains(Peek().Text))))
        {
            return false;
        }

        Advance();
        return true;
    }

    private TypeDeclaration ParseTypeDeclaration(Modifiers modifiers)
    {
        var keyword = Advance();
        if (keyword.Text == "impl")
        {
            return ParseImpl(keyword, modifiers);
        }

        var kind = keyword.Text switch
        {
            "data" => TypeDeclarationKind.Data,
            "class" => TypeDeclarationKind.Class,
            "interface" => TypeDeclarationKind.Interface,
            "enum" => TypeDeclarationKind.Enum,
            "actor" => TypeDeclarationKind.Actor,
            _ => TypeDeclarationKind.Flags,
        };
        var name = ExpectName("the name of the type");
        if (kind is TypeDeclarationKind.Enum or TypeDeclarationKind.Flags && At(TokenKind.Less))
        {
            // D12, D13 give an enum and a flags type a name and a body; type parameters there are text no rule gives a meaning (E4)
            throw new ParseError(name.Line, "an `enum` or `flags` type has no type parameters");
        }

        var typeParameters = ParseTypeParameters(); // T19: a generic type lists its type parameters after its name
        IReadOnlyList<Parameter>? primary = null;
        var bases = new List<BaseSpecifier>();
        var equalBy = new List<string>();
        List<Statement>? members = null; // null where no body is written; an empty list for `{ }`
        var values = new List<EnumMember>();
        List<ActorClause>? clauses = null;
        if (kind is TypeDeclarationKind.Data or TypeDeclarationKind.Class or TypeDeclarationKind.Actor)
        {
            if (At(TokenKind.LeftParen))
            {
                primary = ParseParameters(typesOptional: false); // D1: a data type's primary constructor and its fields; K1: a class's
            }

            if (Match(TokenKind.Colon))
            {
                // K6, K10: the base class and the interfaces after `:`, the base's arguments in the explicit form; D7: a data type's base
                do
                {
                    SkipNewlines(); // L4: a line break after the `:` of a base list, or after its comma, continues the declaration
                    var baseType = ParseType();
                    IReadOnlyList<Argument>? arguments = At(TokenKind.LeftParen) ? ParseArguments() : null;
                    bases.Add(new BaseSpecifier(baseType.Line, baseType, arguments));
                }
                while (Match(TokenKind.Comma));
            }

            if (MatchKeyword("equal"))
            {
                // K8: the fields that count, named after the head, `equal by Id`; K15: one or more of them with a comma between
                if (!MatchKeyword("by"))
                {
                    throw Fail("`by`");
                }

                while (true)
                {
                    equalBy.Add(ExpectName("a field").Text);
                    if (!Match(TokenKind.Comma))
                    {
                        break;
                    }

                    SkipNewlines(); // L4: a line that ends in a comma continues
                }
            }

            if (kind == TypeDeclarationKind.Actor)
            {
                clauses = ParseActorClauses();
                members = ParseTypeBody(name.Text, name.Line); // U1: an actor has a body, as an interface has one
            }
            else if (At(TokenKind.LeftBrace) || BraceOnNextLine())
            {
                members = ParseTypeBody(name.Text, name.Line);
            }
        }
        else if (kind == TypeDeclarationKind.Interface)
        {
            if (Match(TokenKind.Colon))
            {
                // K21: the interfaces an interface extends after `:`, read as a class's list is, which the checker judges (the owner,
                // 2026-12-04, issue 39, comment 7406616704, Q5 of comment 7394845821, "A direct descendant")
                do
                {
                    SkipNewlines(); // L4: as after the `:` of a class
                    var baseType = ParseType();
                    IReadOnlyList<Argument>? arguments = At(TokenKind.LeftParen) ? ParseArguments() : null;
                    bases.Add(new BaseSpecifier(baseType.Line, baseType, arguments));
                }
                while (Match(TokenKind.Comma));
            }

            members = ParseTypeBody(name.Text, name.Line);
        }
        else
        {
            ExpectOpeningBrace(name.Line, $"the body of `{name.Text}`");
            suppressNewlines++;
            openBraces++;
            if (!At(TokenKind.RightBrace))
            {
                do
                {
                    var member = ExpectName("a value of the type");
                    Expression? number = null;
                    if (Match(TokenKind.Assign))
                    {
                        number = ParseExpression();
                    }

                    values.Add(new EnumMember(member.Line, member.Text, number));
                }
                while (Match(TokenKind.Comma) && !At(TokenKind.RightBrace)); // L4 (decided): "a trailing comma is accepted in an `enum` or `flags` body and refused in the braces of `with`" (the owner, 2026-10-10)
            }

            // an empty body parses; whether a type without a value is allowed is the checker's (D12)
            suppressNewlines--;
            SkipNewlines();
            Expect(TokenKind.RightBrace, "`}`");
            openBraces--; // after the `}`: an error at the `}` leaves the brace for recovery to close
        }

        return new TypeDeclaration(keyword.Line, modifiers, kind, name.Text, typeParameters, primary, bases, equalBy, members, values, clauses);
    }

    /// <summary>
    /// Section 4: <c>impl Shape for Circle { ... }</c>, the interface, <c>for</c>, the type and a body of methods, as Rust's
    /// <c>impl Trait for Type</c> (the owner, 2026-10-30, "Rust's impl block"), with <c>impl</c> a core word (L18, assumed there); the
    /// modifiers before it stay on the node for the checker to judge.
    /// </summary>
    private TypeDeclaration ParseImpl(Token keyword, Modifiers modifiers)
    {
        var face = ParseType();
        if (!MatchKeyword("for"))
        {
            throw Fail("`for` after the interface of an `impl` block");
        }

        var target = ParseType();
        var members = ParseTypeBody("impl", keyword.Line);
        return new TypeDeclaration(keyword.Line, modifiers, TypeDeclarationKind.ImplBlock, "", [], null, [new BaseSpecifier(face.Line, face, null)], [], members, [], Target: target);
    }

    /// <summary>
    /// D22: <c>union Pet(Cat, Dog, Bird)</c>, the types it lists between its parentheses, with a body of methods where a brace opens on its
    /// line or on the line after it, as a <c>data</c> body's (D24), tried, so that where no list of types follows the name the line is read as before, <c>union Make(int x) =&gt; ...</c> a
    /// function whose type is named <c>union</c> (L18): a case is a type alone and a parameter a type and a name, so the declaration is
    /// seen once its first case ends at <c>,</c> or <c>)</c>, and an error after that is the declaration's.
    /// </summary>
    private bool TryUnion(Modifiers modifiers, out TypeDeclaration? declaration)
    {
        TypeDeclaration? parsed = null;
        var ok = Try(() => parsed = ParseUnion(modifiers));
        declaration = parsed;
        return ok;
    }

    private TypeDeclaration ParseUnion(Modifiers modifiers)
    {
        var keyword = Advance(); // `union`
        var name = ExpectName("the name of the union");
        var typeParameters = ParseTypeParameters(); // T17: which the checker says `not supported` to (D22)
        Expect(TokenKind.LeftParen, "`(`");
        suppressNewlines++;
        var cases = new List<TypeSyntax>();
        do
        {
            cases.Add(ParseType());
            if (!At(TokenKind.Comma) && !At(TokenKind.RightParen))
            {
                throw Fail("`,` or `)` after a case of the union, which is a type alone (D22)");
            }

            committed = true; // `union Name(Type,` or `union Name(Type)`: a named union, whatever follows
        }
        while (Match(TokenKind.Comma));

        suppressNewlines--;
        Expect(TokenKind.RightParen, "`)`");
        List<Statement>? members = null; // null where no body is written, as for a `data` type
        if (At(TokenKind.LeftBrace) || BraceOnNextLine())
        {
            members = ParseTypeBody(name.Text, name.Line);
        }

        return new TypeDeclaration(keyword.Line, modifiers, TypeDeclarationKind.Union, name.Text, typeParameters, null, [], [], members, [], Cases: cases);
    }

    /// <summary>
    /// U1: the clauses after an actor's name, before its body, in any order (section 6, the owner, 2026-11-13, #519, comment 6847932993,
    /// Q10): each starts with <c>per</c>, <c>yield</c>, <c>inbox</c>, <c>stack</c> or <c>on crash</c>, words only there, which the parser
    /// keeps with their lines, and passes over the words that follow each, which the checker says <c>not supported</c> to, but for a
    /// <c>:</c>, whose list stands in the head before the clauses (U1), and keeps the words after <c>per</c> as its own, which the checker
    /// reads, <c>per node</c> among them (U51). <c>stack</c> takes one literal of bytes, <c>stack 8mb</c>, and a
    /// size written another way, or a second <c>stack</c>, is <c>syntax</c>, as C# refuses a modifier written twice (U1; section 6, the
    /// owner, 2026-11-15, #519, comment 6892812780, Q3, "Build it now"). <c>on crash</c> takes the words of a policy, the type's default
    /// (U27, <see cref="ParseCrashPolicy"/>), its block <c>on crash (c) { ... }</c> among them (U28), so that the braces after the block
    /// are the body, and a second <c>on crash</c> is <c>syntax</c>, as a second <c>stack</c> is (assumed). Any other text before the body
    /// is <c>syntax</c> (E4).
    /// </summary>
    private List<ActorClause> ParseActorClauses()
    {
        var clauses = new List<ActorClause>();
        var passing = false; // whether the words after the last clause are its own, which the parser passes over
        List<string>? words = null; // the words of the last clause where it is `per`, which the parser keeps (U51)
        while (!At(TokenKind.LeftBrace) && !At(TokenKind.Newline) && !At(TokenKind.EndOfFile))
        {
            if (Current is { Kind: TokenKind.Name, Text: "stack" })
            {
                var word = Advance();
                if (clauses.Any(c => c.Word == "stack"))
                {
                    throw new ParseError(word.Line, "a second `stack` clause after the actor's name: one sets the size of its stack (U1)");
                }

                if (Current is not { Kind: TokenKind.UnitLiteral, Value: UnitLiteralValue { Unit: "kb" or "mb" or "gb" } })
                {
                    throw new ParseError(word.Line, "the size of an actor's stack after `stack` is a literal of bytes, `stack 8mb` (U1, L14)");
                }

                var size = Advance();
                clauses.Add(new ActorClause(word.Line, word.Text, new UnitLiteral(size.Line, (UnitLiteralValue)size.Value!)));
                passing = false;
            }
            else if (Current is { Kind: TokenKind.Name, Text: "per" or "yield" or "inbox" })
            {
                var word = Advance();
                words = word.Text == "per" ? [] : null;
                clauses.Add(new ActorClause(word.Line, word.Text, Words: words));
                passing = true;
            }
            else if (Current is { Kind: TokenKind.Name, Text: "on" } && Peek() is { Kind: TokenKind.Name, Text: "crash" })
            {
                if (clauses.Any(c => c.Word == "on crash"))
                {
                    throw new ParseError(Current.Line, "a second `on crash` clause after the actor's name: one gives the type's policy (U27)");
                }

                var on = Advance();
                Advance();
                clauses.Add(new ActorClause(on.Line, "on crash", Policy: ParseCrashPolicy(on.Line)));
                passing = false;
            }
            else if (clauses.Count == 0)
            {
                throw Fail("a clause after the actor's name, `per`, `yield`, `inbox`, `stack` or `on crash`, or its body (U1)");
            }
            else if (At(TokenKind.Colon))
            {
                throw new ParseError(Current.Line, "the `:` list of an actor stands in its head, before its clauses (U1, K7)"); // no clause's words hold a `:`
            }
            else if (!passing)
            {
                throw Fail("a clause after the actor's name, `per`, `yield`, `inbox`, `stack` or `on crash`, or its body (U1)"); // `stack` takes its literal alone
            }
            else
            {
                var passed = Advance(); // a word of the clause before it
                words?.Add(passed.Text); // kept where the clause is `per` (U51)
            }
        }

        return clauses;
    }

    /// <summary>
    /// U38, U40: <c>within d { ... }</c>, the word, its bound read as the condition of an <c>if</c> is (<see cref="Header"/>), and a block
    /// that opens on the line where the bound ends, as C1 has an <c>if</c>'s, or, with nothing but line breaks between, on a following line,
    /// which is the statement still and <c>braces-required</c> (U40's reading, assumed in section 6); tried, so that where no block
    /// follows the bound the word is a name, <c>within(3)</c> a call and <c>within + 1</c> a sum, as <c>on crash</c>, <c>attempt</c> and
    /// <c>vouch</c> are words only where they stand (section 6, comment 6847932993, Q10). False, with the cursor back where it was, when
    /// no block follows.
    /// </summary>
    private bool TryWithin(out Statement? statement)
    {
        var word = Current;
        Expression? bound = null;
        var ok = Try(() =>
        {
            Advance();
            bound = Header();
            if (!At(TokenKind.LeftBrace) && !BraceOnNextLine())
            {
                throw Fail("the block of `within`");
            }
        });
        statement = ok ? new WithinStatement(word.Line, bound!, ParseBlockAfter(tokens[index - 1].Line, "`within`")) : null;
        return ok;
    }

    /// <summary>
    /// E5: <c>allow md5-insecure print(x)</c>, the word, the ids of one lint or more apart by commas on its line, and the statement after
    /// them, or <c>allow md5-insecure { ... }</c>, a block that opens on their line, a scope as a <c>within</c> block is (U38), each id the
    /// words of a lint joined by <c>-</c> with no space; the statement or the block is what the parse gives, and the mark is kept beside the
    /// file's statements (<see cref="ProgramSyntax.Allows"/>). An id that names no lint of <see cref="LintIds.All"/> is <c>unknown-lint</c>
    /// (E7). The build reads no mark in a keyword's template or in <c>std/</c>, none before a declaration, none of <c>allow-unneeded</c>
    /// (E6) and none on a line that holds code outside its statement or its block, each <c>not supported</c> at the word, so that every
    /// line a mark covers is a line of its statement or its block alone (assumed: the narrowest form of the answers of issue 736, comment
    /// 7407329705).
    /// </summary>
    private Statement ParseAllow()
    {
        var start = index;
        var word = Advance();
        var ids = new List<string>();
        do
        {
            ids.Add(LintId());
        }
        while (Match(TokenKind.Comma));

        var block = At(TokenKind.LeftBrace);
        if (!block && EndsStatement())
        {
            throw new ParseError(word.Line, "`allow` and its lints' ids stand before a statement or a block on their line (E5)");
        }

        if (At(TokenKind.Assign))
        {
            // E5: a declaration with a type named `allow` reads as the mark, the cost of the contextual word (Q-b of comment 7521616278),
            // `syntax` alone, its text naming the mark (the owner's instruction, issue 39, comment 7543506745, for Q-c of comment 7537849984)
            throw new ParseError(word.Line, $"`allow {ids[0]}` is the mark that silences a lint before a statement (E5), and `=` starts no statement: a variable of a type named `allow` cannot be declared");
        }

        var statement = block ? ParseBlock() : ParseOneStatement();
        var unknown = ids.Where(i => !LintIds.All.Contains(i)).ToList();
        foreach (var id in unknown)
        {
            Report(ErrorIds.UnknownLint, word.Line, $"`{id}` names no lint: the lints are {string.Join(", ", LintIds.All.SkipLast(1).Select(l => $"`{l}`"))} and `{LintIds.All[^1]}` (E7)");
        }

        var declaration = statement is FunctionDeclaration or TypeDeclaration or KeywordDeclaration or TestDeclaration or ExternBlock or UseStatement
            || (statement is VariableDeclaration v && (v.Modifiers & Modifiers.Static) != 0);
        var refused = unknown.Count > 0 ? null
            : expansionDepth > 0 ? "an `allow` mark in the template of a keyword (E5)"
            : stdFile ? "an `allow` mark in `std/` (E5)"
            : ids.Contains(LintIds.AllowUnneeded) ? "`allow allow-unneeded`, a mark that silences the lint of the marks (E6)"
            : declaration ? "an `allow` mark before a declaration of a function, a type, a keyword, a test, C functions, state or a `use` (E5)"
            : (start > 0 && tokens[start - 1].Kind != TokenKind.Newline) || At(TokenKind.RightBrace)
                ? "an `allow` mark on a line that holds code outside its statement or its block (E5)"
            : null;
        if (refused is not null)
        {
            Keep(Diagnostic.NotSupported(word.Line, refused));
        }
        else if (unknown.Count == 0)
        {
            allows[start] = new AllowMark(word.Line, tokens[index - 1].Line, ids, block);
        }

        return statement;
    }

    /// <summary>E5: the id of a lint after <c>allow</c>, its words joined by <c>-</c> with no space, <c>md5-insecure</c> read from three tokens.</summary>
    private string LintId()
    {
        if (Current.Kind is not (TokenKind.Name or TokenKind.Keyword) || Current.Line != tokens[index - 1].Line)
        {
            throw Fail("the id of a lint after `allow` (E5)");
        }

        var part = Advance();
        var id = part.Text;
        while (Current is { Kind: TokenKind.Minus } dash && dash.Offset == part.Offset + part.Text.Length
            && Peek() is { Kind: TokenKind.Name or TokenKind.Keyword } next && next.Offset == dash.Offset + 1)
        {
            Advance();
            part = Advance();
            id += "-" + part.Text;
        }

        return id;
    }

    /// <summary><c>send c.Add(1)</c> (U6): the call that follows is the statement's; anything but a call there is <c>syntax</c> (U14).</summary>
    private SendStatement ParseSend()
    {
        var send = Advance();
        var value = ParseExpression();
        if (value is not CallExpression call)
        {
            throw new ParseError(send.Line, "`send` stands before a call of an actor's method, `send c.Add(1)` (U6, U14)");
        }

        return new SendStatement(send.Line, call);
    }

    /// <summary>
    /// <c>spawn Counter(1)</c> (U2): the actor's name, its type arguments where it writes them, <c>spawn Pair&lt;int&gt;(1)</c>, as a
    /// generic class's construction takes them (T19, U14), and the arguments of its constructor, which bind as C#'s <c>new</c> does, so
    /// that a member after them is the new reference's, <c>spawn Counter(1).Get()</c>. The words of a policy after the arguments,
    /// <c>on crash stop</c>, or its block, <c>on crash (c) { ... }</c>, end the expression, so that anything but its end after them is
    /// <c>syntax</c> (U25, U28).
    /// </summary>
    private SpawnExpression ParseSpawn()
    {
        var spawn = Advance();
        var name = Advance();
        var typeArguments = new List<TypeSyntax>();
        if (At(TokenKind.Less))
        {
            Advance();
            suppressNewlines++;
            do
            {
                typeArguments.Add(AtConstantTypeArgument() ? new ConstantTypeArgument(Current.Line, ParseUnary()) : ParseType());
            }
            while (Match(TokenKind.Comma));
            suppressNewlines--;
            ExpectGreater();
        }

        if (!At(TokenKind.LeftParen))
        {
            throw Fail("the arguments of the actor's constructor, `spawn Counter(1)` (U2)");
        }

        var call = new CallExpression(name.Line, new NameExpression(name.Line, name.Text), typeArguments, ParseArguments());
        if (Current is { Kind: TokenKind.Name, Text: "on" } && Peek() is { Kind: TokenKind.Name, Text: "crash" })
        {
            var line = Advance().Line;
            Advance();
            var policy = ParseCrashPolicy(line);
            if (!At(TokenKind.Newline) && !At(TokenKind.Comma) && !At(TokenKind.RightParen) && !At(TokenKind.RightBracket) && !At(TokenKind.RightBrace) && !At(TokenKind.EndOfFile))
            {
                throw Fail("the end of the expression after the policy of `spawn` (U25)");
            }

            return new SpawnExpression(spawn.Line, call, policy);
        }

        return new SpawnExpression(spawn.Line, call);
    }

    /// <summary>
    /// U25, U26: the words of a policy after <c>on crash</c>, at <c>spawn</c> and after an actor's name (U27): <c>restart</c>, <c>stop</c> or
    /// <c>escalate</c>, and after <c>restart</c> the knobs <c>after &lt;duration&gt;</c> and <c>max N in &lt;duration&gt;</c>, each at most once,
    /// in either order, each value a number literal, which the checker reads (section 6, "Policy at <c>spawn</c>"); or, where a <c>(</c>
    /// follows, the block (U28, <see cref="ParseCrashBlock"/>). Any other word after <c>on crash</c>, a knob after <c>stop</c> or
    /// <c>escalate</c> (which the caller meets after the policy), a knob written twice, <c>max</c> without its <c>in</c> and a value that is
    /// no number literal are <c>syntax</c> (E4).
    /// </summary>
    private CrashPolicy ParseCrashPolicy(int line)
    {
        if (At(TokenKind.LeftParen))
        {
            return ParseCrashBlock(line);
        }

        if (Current is not { Kind: TokenKind.Name, Text: "restart" or "stop" or "escalate" })
        {
            throw Fail("`restart`, `stop`, `escalate` or the block after `on crash` (U25)");
        }

        var word = Advance().Text;
        if (word != "restart")
        {
            return new CrashPolicy(line, word);
        }

        Expression? after = null, max = null, within = null;
        while (Current is { Kind: TokenKind.Name, Text: "after" or "max" })
        {
            var knob = Advance();
            if (knob.Text == "after")
            {
                if (after is not null)
                {
                    throw new ParseError(knob.Line, "a second `after` after `on crash restart`: one sets the first pause (U26)");
                }

                after = PolicyValue("a duration after `after`, `after 1ms` (U26)");
            }
            else
            {
                if (max is not null)
                {
                    throw new ParseError(knob.Line, "a second `max` after `on crash restart`: one sets the limit (U26)");
                }

                max = PolicyValue("a count after `max`, `max 10 in 1min` (U26)");
                if (!MatchKeyword("in"))
                {
                    throw Fail("`in` and a duration after the count of `max`, `max 10 in 1min` (U26)");
                }

                within = PolicyValue("a duration after `in`, `max 10 in 1min` (U26)");
            }
        }

        return new CrashPolicy(line, word, after, max, within);
    }

    /// <summary>
    /// U28, U29: the block of a policy, <c>on crash (c) { ... }</c>, after <c>on crash</c>: its one parameter in parentheses, a name with no
    /// type, which names the crash, and the block on the same line, whose statements <c>restart</c>, <c>stop</c> and <c>escalate</c> are
    /// its decisions (<see cref="ParseDecision"/>), held as a lambda of that parameter (section 6, the owner, 2026-11-15, #519, comment
    /// 6902210646, Q2). No name, a second one, a written type, a block on the next line and a <c>return</c> in it are <c>syntax</c> (E4;
    /// assumed: S3 of issue 519, comment 6907441402, a typed parameter and <c>return</c> among it).
    /// </summary>
    private CrashPolicy ParseCrashBlock(int line)
    {
        var open = Advance();
        if (Current.Kind != TokenKind.Name)
        {
            throw Fail("the name of the crash in the parentheses after `on crash`, `on crash (c) { ... }` (U28)");
        }

        var name = Advance();
        if (!At(TokenKind.RightParen))
        {
            throw new ParseError(name.Line, "one name with no type in the parentheses after `on crash`, `on crash (c) { ... }` (U28, U29)");
        }

        Advance();
        if (!At(TokenKind.LeftBrace))
        {
            throw Fail("the block after `on crash (c)`, opened on its line, `on crash (c) { ... }` (U28)");
        }

        var saved = deciding;
        deciding = true;
        try
        {
            var block = Unheaded(() => Detached(ParseBlock)); // a block at a `spawn` in a header, as a lambda's (ParseLambdaBody)
            return new CrashPolicy(line, "block", Block: new LambdaExpression(open.Line, [new Parameter(name.Line, false, null, name.Text, null)], null, block));
        }
        finally
        {
            deciding = saved;
        }
    }

    /// <summary>
    /// U29: <c>restart</c>, <c>stop</c> or <c>escalate</c> as a statement of the block of <c>on crash</c>, which ends its statement: a word
    /// after it, a knob of <c>restart</c> among them, is <c>syntax</c> (assumed: S3 of issue 519, comment 6907441402, <c>restart</c> with no
    /// knobs, as Akka's directive carries none).
    /// </summary>
    private DecisionStatement ParseDecision()
    {
        var word = Advance();
        if (!EndsStatement())
        {
            throw new ParseError(word.Line, word.Text == "restart"
                ? "`restart` in the block of `on crash` takes no knobs: the default pause and no limit (U29)"
                : $"`{word.Text}` in the block of `on crash` ends its statement (U29)");
        }

        return new DecisionStatement(word.Line, word.Text);
    }

    /// <summary>
    /// U26: the number literal a knob of a policy takes, with its sign where it has one, as an arm's literal (C9, L17), so that the
    /// checker reads a value below its bound; anything else is <c>syntax</c> (E4).
    /// </summary>
    private Expression PolicyValue(string expected)
    {
        if (At(TokenKind.Minus) && Peek() is { Kind: TokenKind.IntegerLiteral or TokenKind.RealLiteral or TokenKind.UnitLiteral })
        {
            var minus = Advance();
            return new UnaryExpression(minus.Line, minus.Kind, ParsePrimary());
        }

        return Current.Kind is TokenKind.IntegerLiteral or TokenKind.RealLiteral or TokenKind.UnitLiteral ? ParsePrimary() : throw Fail(expected);
    }

    private List<Statement> ParseTypeBody(string typeName, int line)
    {
        ExpectOpeningBrace(line, $"the body of `{typeName}`");
        var saved = suppressNewlines;
        suppressNewlines = 0;
        var members = new List<Statement>();
        while (true)
        {
            SkipNewlines();
            if (At(TokenKind.RightBrace) || At(TokenKind.EndOfFile))
            {
                break;
            }

            var startIndex = index;
            try
            {
                members.Add(ParseDeclaration(typeName));
                EndStatement();
            }
            catch (ParseError e)
            {
                FailStatement(e, startIndex, 0);
            }
        }

        Expect(TokenKind.RightBrace, "`}`");
        suppressNewlines = saved;
        return members;
    }

    // ---- types ---------------------------------------------------------------------------------

    /// <summary>
    /// J16: <c>cache users&lt;int, User&gt; for 5min idle 1min max 5000</c>, the words <c>idle</c> and <c>max</c> each in an optional part,
    /// in that order, as <c>per node</c> is in <c>every</c>'s pattern (record section 9, Q7), each value any expression (K1). A
    /// declaration that writes no <c>for</c> is <c>syntax</c>, its text naming the time to live, and one that is no statement of a
    /// file's top level is <c>syntax</c> and read all the same, so that the rest of the file is read (record section 9, assumed: C4 of
    /// issue 713, comment 7544154434, and a reading of Q1).
    /// </summary>
    private CacheDeclaration ParseCache()
    {
        var word = Advance();
        var name = Advance();
        Advance(); // `<`
        suppressNewlines++;
        var key = ParseType();
        Expect(TokenKind.Comma, "`,` and the type of the cache's values");
        var value = ParseType();
        suppressNewlines--;
        ExpectGreater();
        if (!AtKeyword("for"))
        {
            throw new ParseError(ErrorLine(), $"the cache `{name.Text}` writes its time to live after `for`, `cache {name.Text}<...> for 5min`, and found {Current} (J16)");
        }

        Advance();
        var life = ParseExpression();
        Expression? idle = null;
        Expression? max = null;
        if (Current is { Kind: TokenKind.Name, Text: "idle" })
        {
            Advance();
            idle = ParseExpression();
        }

        if (Current is { Kind: TokenKind.Name, Text: "max" })
        {
            Advance();
            max = ParseExpression();
        }

        if (statementDepth > 1)
        {
            ReportSyntax(word.Line, $"a `cache` declaration stands at the top level of a file alone, and `{name.Text}` stands inside a block (J16)");
        }

        return new CacheDeclaration(word.Line, name.Text, key, value, life, idle, max);
    }

    /// <summary>J16: <c>cached users[id] { ... }</c>, the key between the brackets and the body, a block, after them.</summary>
    private CachedExpression ParseCached()
    {
        var word = Advance();
        var name = Advance();
        Advance(); // `[`
        suppressNewlines++;
        var key = ParseExpression();
        suppressNewlines--;
        Expect(TokenKind.RightBracket, "`]` after the key of `cached`");
        if (!At(TokenKind.LeftBrace))
        {
            throw Fail($"the body of `cached {name.Text}[...]`, a block whose last statement gives the value");
        }

        return new CachedExpression(word.Line, name.Text, key, ParseBlock());
    }

    private TypeSyntax ParseType()
    {
        var first = ParseNonUnionType();
        if (!At(TokenKind.Bar))
        {
            return first;
        }

        var cases = new List<TypeSyntax> { first };
        while (Match(TokenKind.Bar))
        {
            SkipNewlines();
            cases.Add(ParseNonUnionType());
        }

        return new UnionType(first.Line, cases);
    }

    private TypeSyntax ParseNonUnionType()
    {
        if (AtKeyword("weak"))
        {
            var weak = Advance();
            if (AtKeyword("weak"))
            {
                // a reading under E4's general clause (README; a question for a design round): R3 and R5 write one `weak` before a
                // type, so a second is text no rule gives a meaning, as a second `?` is under N1; the id could be the checker's
                throw new ParseError(Current.Line, "`weak` is written twice");
            }

            return new WeakType(weak.Line, ParseNonUnionType()); // R3, R5: `weak T?`
        }

        var type = ParseCoreType();
        // R10: `int*`, a raw pointer, and `int**`, a pointer to one, `void*` the untyped one (R14), as C# writes them; a pointer holds
        // `null` itself, so a `?` after one is text no rule gives a meaning (E4), while `int?*` points to an `int?`, a pointee the
        // checker judges
        while (At(TokenKind.Star) || (At(TokenKind.Question) && type is not NullableType))
        {
            var suffix = Advance();
            if (suffix.Kind == TokenKind.Star)
            {
                type = new PointerType(suffix.Line, type);
                continue;
            }

            if (type is PointerType)
            {
                throw new ParseError(suffix.Line, "a pointer holds `null` itself and takes no `?` (R10)");
            }

            // N1: `T?`; a second `?` is text no rule gives a meaning, which the caller's next expectation reports (E4)
            type = new NullableType(suffix.Line, type);
        }

        return type;
    }

    private TypeSyntax ParseCoreType()
    {
        var token = Current;
        if (token.Kind == TokenKind.LeftParen)
        {
            Advance();
            suppressNewlines++;
            var parameters = new List<TypeSyntax>();
            var moves = new List<bool>();
            if (!At(TokenKind.RightParen))
            {
                do
                {
                    moves.Add(MoveWord()); // U12: `(move Cart) => void`
                    parameters.Add(ParseType());
                }
                while (Match(TokenKind.Comma));
            }

            suppressNewlines--;
            Expect(TokenKind.RightParen, "`)`");
            if (Match(TokenKind.Arrow))
            {
                SkipNewlines(); // L4: a trailing `=>` continues, a function type's as much as a lambda's
                // F11: the `=>` of a function type reaches to the end of the type, so `(int) => int | NotFound` returns the union, and a
                // union of a function type and another type is written `((int) => int) | NotFound` (the rule records the owner's choice of
                // 2026-10-11)
                return new FunctionType(token.Line, parameters, ParseType(), moves.Contains(true) ? moves : null);
            }

            if (moves.Contains(true))
            {
                throw new ParseError(token.Line, "`move` stands before a parameter of a function type, `(move Cart) => void` (U12)");
            }

            if (parameters.Count == 1)
            {
                return parameters[0];
            }

            throw new ParseError(token.Line, "a type in parentheses is one type, or the parameters of a function type before `=>`");
        }

        if (token.IsKeyword("void"))
        {
            Advance();
            return new VoidType(token.Line);
        }

        if (token.IsKeyword("extern"))
        {
            // R17: `extern "C" (int) => void`, the type of a function that takes the C calling convention, F11's function type after
            // `extern "C"`; its nullable form is written in parentheses, `(extern "C" (int) => void)?`
            Advance();
            ExpectConvention();
            if (!At(TokenKind.LeftParen))
            {
                throw Fail("the parameter types of the C function, `(int) => void`");
            }

            if (ParseCoreType() is not FunctionType function)
            {
                throw new ParseError(token.Line, "`extern \"C\"` before a type takes a function type, `extern \"C\" (int) => void` (R17)");
            }

            if (function.Moves is not null)
            {
                throw new ParseError(token.Line, "a C function's parameter takes no `move`, which a function type of F11 writes (R17, U12)");
            }

            return new ExternFunctionType(token.Line, function.Parameters, function.Result);
        }

        if (token.Kind == TokenKind.Name || (token.Kind == TokenKind.Keyword && CoreWords.TypeNames.Contains(token.Text)))
        {
            Advance();
            var name = token.Text;
            while (token.Kind == TokenKind.Name && At(TokenKind.Dot) && Peek().Kind == TokenKind.Name)
            {
                Advance();
                name += "." + Advance().Text; // T33: a dotted name, `f.Type` in a loop over `T.Fields`; which the checker binds is its own
            }

            var arguments = new List<TypeSyntax>();
            if (At(TokenKind.Less))
            {
                Advance();
                suppressNewlines++;
                do
                {
                    arguments.Add(ParseType());
                }
                while (Match(TokenKind.Comma));
                suppressNewlines--;
                ExpectGreater();
            }

            return new NamedType(token.Line, name, arguments);
        }

        throw Fail("a type");
    }

    // ---- expressions ---------------------------------------------------------------------------

    private Expression ParseExpression() => ParseConditional();

    // T40: C#'s `c ? a : b`, binding less tightly than N4's `??` and grouping to the right, as in C#, so `a ?? b ? c : d` is `(a ?? b) ? c : d` and
    // `c ? x : d ? y : z` is `c ? x : (d ? y : z)`; its side after `?` is any expression, a conditional among them. A `?` that `.`,
    // `?` or `[` follows is N5's or N4's, `?.`, `??` and `?[` (ParsePostfix), as C# reads them, and the line goes on after the `?` and
    // after the `:`, as after an operator at a line's end (L4) *(assumed: Q-B2 of issue 626, comment 7256204901, at its default)*
    private Expression ParseConditional()
    {
        var condition = ParseCoalesce();
        if (!At(TokenKind.Question))
        {
            return condition;
        }

        var question = Advance();
        SkipNewlines();
        var then = ParseConditional();
        Expect(TokenKind.Colon, "the `:` of `c ? a : b` (T40)");
        SkipNewlines();
        var other = ParseConditional();
        return new ConditionalExpression(question.Line, condition, then, other);
    }

    private Expression ParseCoalesce()
    {
        var left = ParseBinary(0);
        if (At(TokenKind.QuestionQuestion))
        {
            var op = Advance();
            SkipNewlines();
            var right = ParseCoalesce();
            return new BinaryExpression(op.Line, op.Kind, left, right);
        }

        return left;
    }

    // The levels, lowest first, as C# binds them: T18 (`+ - * / %`, the comparisons, `&& ||`), T22 (`& | ^ << >>`) and T12 (`+% -%`
    // with `+ -`, `*%` with `*`) give the operators "the precedence they have in C#", and N4's `??` sits below `||`, grouping to the
    // right (ParseCoalesce), as there; comparisons and equality chain to the left as there. Where `..` and `..<` bind is a reading
    // C8 leaves open (README): below `+ -` and `<< >>` and above the comparisons, so `1..n + 1` runs to `n + 1` and `1..n << 1` to
    // `n << 1`, and a range chains with nothing.
    private static readonly TokenKind[][] BinaryLevels =
    [
        [TokenKind.BarBar],
        [TokenKind.AmpersandAmpersand],
        [TokenKind.Bar],
        [TokenKind.Caret],
        [TokenKind.Ampersand],
        [TokenKind.EqualEqual, TokenKind.NotEqual],
        [TokenKind.Less, TokenKind.LessEqual, TokenKind.Greater, TokenKind.GreaterEqual],
        [TokenKind.DotDot, TokenKind.DotDotLess],
        [TokenKind.LessLess, TokenKind.GreaterGreater],
        [TokenKind.Plus, TokenKind.Minus, TokenKind.PlusPercent, TokenKind.MinusPercent],
        [TokenKind.Star, TokenKind.Slash, TokenKind.Percent, TokenKind.StarPercent],
    ];

    private Expression ParseBinary(int level)
    {
        if (level == BinaryLevels.Length)
        {
            return ParseUnary();
        }

        var left = ParseBinary(level + 1);
        while (Array.IndexOf(BinaryLevels[level], Current.Kind) >= 0)
        {
            var op = Advance();
            SkipNewlines();
            var right = ParseBinary(level + 1);
            left = op.Kind is TokenKind.DotDot or TokenKind.DotDotLess
                ? new RangeExpression(op.Line, left, right, op.Kind == TokenKind.DotDot)
                : new BinaryExpression(op.Line, op.Kind, left, right);
            if (op.Kind is TokenKind.DotDot or TokenKind.DotDotLess)
            {
                break; // a range has two ends
            }
        }

        return left;
    }

    private static bool CanStartExpression(TokenKind kind) => kind is TokenKind.Name or TokenKind.Keyword
        or TokenKind.IntegerLiteral or TokenKind.RealLiteral or TokenKind.UnitLiteral or TokenKind.StringLiteral or TokenKind.CharLiteral
        or TokenKind.LeftParen or TokenKind.LeftBracket or TokenKind.Minus or TokenKind.Bang or TokenKind.Tilde or TokenKind.Star or TokenKind.Ampersand;

    /// <summary>
    /// L12: the core words that start no expression, each a <c>syntax</c> error where an expression stands, and the words for which a
    /// <c>[</c> of a keyword's template that names no optional part is refused as <c>syntax</c> at the group's line (J2).
    /// </summary>
    private static readonly HashSet<string> NoExpressionWords = new(StringComparer.Ordinal)
    {
        "if", "while", "for", "else", "return", "throw", "break", "continue", "data", "class", "interface", "enum", "flags", "raw", "use", "with", "in",
    };

    /// <summary>
    /// T35: a literal among a call's type arguments: an integer, with a `-` before it as Rust takes `f::&lt;-1&gt;()`, `true`, `false`
    /// or a <c>char</c>; read as a unary expression, which stops before the `,` or the `>` after it.
    /// </summary>
    private bool AtConstantTypeArgument() =>
        Current.Kind is TokenKind.IntegerLiteral or TokenKind.CharLiteral
        || Current.IsKeyword("true") || Current.IsKeyword("false")
        || (Current.Kind == TokenKind.Minus && Peek().Kind == TokenKind.IntegerLiteral);

    private Expression ParseUnary()
    {
        // T18: `-` and `!`, T22: `~`, prefix operators that bind tighter than every binary operator, as in C#
        if (At(TokenKind.Minus) || At(TokenKind.Bang) || At(TokenKind.Tilde))
        {
            var op = Advance();
            return new UnaryExpression(op.Line, op.Kind, ParseUnary());
        }

        // R10: `*p` reads through a pointer and `&x` takes the address of a variable, a field or an element, prefix operators as C#
        // writes them in `unsafe` code, binding as `-` does, so `*p.Next` reads through `p.Next`; the front end reads a place as a
        // name, a path with no `?.` or `?[`, an element or what a pointer points to, in parentheses or not (IsPlace), and `&` of anything
        // else is text no rule gives a meaning (E4)
        if (At(TokenKind.Star) || At(TokenKind.Ampersand))
        {
            var op = Advance();
            var operand = ParseUnary();
            if (op.Kind == TokenKind.Ampersand && !IsPlace(operand))
            {
                throw new ParseError(op.Line, "`&` takes a variable, a field, an element or what a pointer points to (R10)");
            }

            return new UnaryExpression(op.Line, op.Kind, operand);
        }

        // U58: `vouch c.Size()`, the word before a call that waits, where a name, `this` or `spawn` follows it on its line, as no name of
        // an expression is followed, so that `vouch` is a word only where it stands and a name elsewhere, `vouch(3)` a call and `vouch + 1` a sum
        // (section 6, comment 6847932993, Q10); it takes the postfix expression after it, as C#'s `await` does, which is a call, its
        // clause and its postfix `else` among it, and the word is the call's; before anything else it is `syntax` (E4)
        if (Current is { Kind: TokenKind.Name, Text: "vouch" } && Peek() is var next && next.Line == Current.Line
            && (next.Kind == TokenKind.Name || next.IsKeyword("this") || next.IsKeyword("spawn")))
        {
            var word = Advance();
            return ParsePostfix() switch
            {
                CallExpression call => call with { Vouch = word.Line },
                ElseExpression { Call: CallExpression call } e => e with { Call = call with { Vouch = word.Line } },
                _ => throw new ParseError(word.Line, "`vouch` stands before a call of an actor's method through a reference, `vouch c.Size()` (U58)"),
            };
        }

        return ParsePostfix();
    }

    /// <summary>The operand <c>&amp;</c> takes: a name, a path with no <c>?.</c> or <c>?[</c>, an element or what a pointer points to, in parentheses or not.</summary>
    private static bool IsPlace(Expression expression) => expression switch
    {
        NameExpression or UnaryExpression { Operator: TokenKind.Star } => true,
        IndexExpression { Conditional: false } i => HasNoConditionalLink(i.Target),
        MemberAccess { Conditional: false } m => HasNoConditionalLink(m.Target),
        ParenthesizedExpression p => IsPlace(p.Inner),
        _ => false,
    };

    /// <summary>A path whose every link is <c>.</c> or an index without <c>?</c>: <c>a?.b.c</c> holds a <c>?.</c> below its last link.</summary>
    private static bool HasNoConditionalLink(Expression expression) => expression switch
    {
        MemberAccess m => !m.Conditional && HasNoConditionalLink(m.Target),
        IndexExpression i => !i.Conditional && HasNoConditionalLink(i.Target),
        _ => true,
    };

    private Expression ParsePostfix()
    {
        var expression = ParsePrimary();
        while (true)
        {
            if (At(TokenKind.Newline) && PeekPastNewlines().Kind is TokenKind.Dot or TokenKind.QuestionDot)
            {
                SkipNewlines(); // L4: a chain broken before the dot
            }

            if (At(TokenKind.Dot) || At(TokenKind.QuestionDot))
            {
                var dot = Advance();
                // the reading on L12 (README; a question for a design round): a core word after the dot is a member name, `match.Add(1)`,
                // `x.match(1)` and `x.int` alike, with no error at the use, so that the one error stays the declaration's (E1)
                var member = At(TokenKind.Keyword) ? Advance() : ExpectName("a member name");
                expression = new MemberAccess(dot.Line, expression, member.Text, dot.Kind == TokenKind.QuestionDot);
                continue;
            }

            if (At(TokenKind.LeftParen))
            {
                expression = new CallExpression(expression.Line, expression, [], ParseArguments());
                continue;
            }

            // T19: a call names its type arguments, `First<int>(xs)` and `xs.Map<int>(f)` alike. How they are told from comparisons is
            // a reading (README): the list is kept when `(` follows the `>`, so `f(a < b, c > (d))` is the call `a<b, c>(d)` and
            // `a < b, c > d` is two comparisons, and after a name when a member and its `(` follow the `>`, R15's
            // `List<T>.FromRaw(p, n)`, the one form the reference gives a generic name that is not called; C# (T17: generics as in C#)
            // also keeps it before `)`, `]`, `,`, `?` and a few more, where this front end reads a comparison. T35: a literal stands in
            // the list where `(` follows it, `Buffer<64>()`, as Rust reads `f::<64>()` (the owner, 2026-11-02), so `f(a < 64, c > (d))`
            // is the call `a<64, c>(d)` too
            if (At(TokenKind.Less) && expression is NameExpression or MemberAccess)
            {
                List<TypeSyntax>? typeArguments = null;
                Token? dot = null;
                Token? member = null;
                if (Try(() =>
                    {
                        Advance();
                        suppressNewlines++;
                        var list = new List<TypeSyntax>();
                        do
                        {
                            list.Add(AtConstantTypeArgument() ? new ConstantTypeArgument(Current.Line, ParseUnary()) : ParseType());
                        }
                        while (Match(TokenKind.Comma));
                        suppressNewlines--;
                        ExpectGreater();
                        if (expression is NameExpression && !list.Any(t => t is ConstantTypeArgument) && At(TokenKind.Dot) && Peek().Kind is TokenKind.Name or TokenKind.Keyword && Peek(2).Kind == TokenKind.LeftParen)
                        {
                            dot = Advance();
                            member = Advance();
                        }
                        else if (!At(TokenKind.LeftParen))
                        {
                            throw Fail("`(`");
                        }

                        typeArguments = list;
                    }))
                {
                    if (member is not null)
                    {
                        var name = (NameExpression)expression;
                        expression = new TypeMemberAccess(dot!.Line, new NamedType(name.Line, name.Name, typeArguments!), member.Text);
                        continue; // the `(` that follows makes the call
                    }

                    expression = new CallExpression(expression.Line, expression, typeArguments!, ParseArguments());
                    continue;
                }
            }

            if (At(TokenKind.LeftBracket) || (At(TokenKind.Question) && Peek().Kind == TokenKind.LeftBracket))
            {
                // M9: `list[i]`, `map[key]`; N5: `list?[i]`, as C#'s `?[]` (section 4, the owner, 2026-10-30, "Add, as C#"), a `?` no
                // expression takes otherwise
                var conditional = Match(TokenKind.Question);
                var open = Advance();
                suppressNewlines++;
                var indexValue = Unheaded(ParseExpression);
                suppressNewlines--;
                Expect(TokenKind.RightBracket, "`]`");
                expression = new IndexExpression(open.Line, expression, indexValue, conditional);
                continue;
            }

            if (AtKeyword("with"))
            {
                var with = Advance(); // D5: `value with { Field = expression }`; its braces open on the line of `with` (C1) and take no trailing comma (L4)
                expression = new WithExpression(with.Line, expression, ParseFieldAssignments(with.Line));
                continue;
            }

            if (Current is { Kind: TokenKind.Name, Text: "within" } && expression is CallExpression { Within: null } bounded)
            {
                // U39, U41: the call clause `x.M() within d` bounds the one call (U39); its operand is a unary expression, as T35's
                // constant operand is, and the clause stands before a postfix `else` (U41; assumed: T12 of comment 6967625156); a call
                // takes one clause, the token right after the call, so that outside brackets it stands on the line where the call
                // ends (U41; assumed: a reading of the build); whether the call is one a clause applies to is the checker's (U41;
                // assumed: T11 of comment 6967625156)
                Advance();
                expression = bounded with { Within = ParseUnary() };
                continue;
            }

            if (AtKeyword("else") && expression is CallExpression or AttemptExpression)
            {
                var elseKeyword = Advance(); // O5: `call else { Case => ... }` handles the listed cases at the call, so only a call takes the postfix `else`, and an `attempt`, whose value is a union as a call's (U46)
                expression = new ElseExpression(elseKeyword.Line, expression, ParseArms(elseKeyword.Line, "`else`", valued: true));
                continue;
            }

            return expression;
        }
    }

    private List<FieldAssignment> ParseFieldAssignments(int line)
    {
        ExpectOpeningBrace(line, "the `{` of `with`");
        suppressNewlines++;
        openBraces++;
        var assignments = new List<FieldAssignment>();
        if (!At(TokenKind.RightBrace))
        {
            do
            {
                var field = ExpectName("a field");
                Expect(TokenKind.Assign, "`=`");
                assignments.Add(new FieldAssignment(field.Line, field.Text, ParseExpression()));
            }
            while (Match(TokenKind.Comma));
        }

        suppressNewlines--;
        Expect(TokenKind.RightBrace, "`}`");
        openBraces--; // after the `}`, as in an enum body
        return assignments;
    }

    private List<Argument> ParseArguments()
    {
        Expect(TokenKind.LeftParen, "`(`");
        suppressNewlines++;
        var savedNoLambda = noLambda;
        noLambda = false; // an argument of a call inside an operand of `asm` takes a lambda as any argument does
        var arguments = new List<Argument>();
        if (!At(TokenKind.RightParen))
        {
            do
            {
                var start = Current;
                string? name = null;
                if (At(TokenKind.Name) && Peek().Kind == TokenKind.Colon)
                {
                    name = Advance().Text;
                    Advance();
                }

                // M7: the caller writes `mut` in front of an argument for a `mut` parameter. A `mut` with nothing that can start an
                // expression after it, `f(mut)` or `f(mut, 1)`, is a name (the reading on L12), so a variable of that name is used
                // without a second error (E1). U12: `copy` and `move`, the contextual words of section 6, are read as `mut` is, so
                // that `copy(x)` is the word before `(x)` and a variable named `copy` is called as `(copy)(x)`; before a token that
                // also goes on from a name, `[`, `-`, `*`, `&` and `with`, the one core word that does (CoreWords.Syntax; `else` goes on
                // from a call alone), each is the name, so that `copy[i]` and `copy - 1` read a variable, and a list written after the
                // word stands in parentheses, `copy ([a])`
                var word = ArgumentWord.None;
                if (CanStartExpression(Peek().Kind))
                {
                    if (MatchKeyword("mut"))
                    {
                        word = ArgumentWord.Mut;
                    }
                    else if (At(TokenKind.Name) && Current.Text is "copy" or "move"
                        && Peek().Kind is not (TokenKind.LeftBracket or TokenKind.Minus or TokenKind.Star or TokenKind.Ampersand) && !Peek().IsKeyword("with"))
                    {
                        word = Advance().Text == "copy" ? ArgumentWord.Copy : ArgumentWord.Move;
                    }
                }

                arguments.Add(new Argument(start.Line, name, word, Unheaded(ParseExpression)));
            }
            while (Match(TokenKind.Comma));
        }

        suppressNewlines--;
        noLambda = savedNoLambda;
        Expect(TokenKind.RightParen, "`)`");
        return arguments;
    }

    private Expression ParsePrimary()
    {
        var token = Current;
        switch (token.Kind)
        {
            case TokenKind.IntegerLiteral:
                Advance();
                return new IntegerLiteral(token.Line, (IntegerLiteralValue)token.Value!);
            case TokenKind.RealLiteral:
                Advance();
                return new RealLiteral(token.Line, (RealLiteralValue)token.Value!);
            case TokenKind.UnitLiteral:
                Advance();
                return new UnitLiteral(token.Line, (UnitLiteralValue)token.Value!);
            case TokenKind.CharLiteral:
                Advance();
                return new CharLiteral(token.Line, (int)token.Value!);
            case TokenKind.StringLiteral:
                Advance();
                return ParseStringLiteral(token);
            case TokenKind.Name:
                if (token.Text == "cached" && Peek().Kind == TokenKind.Name && Peek(2).Kind == TokenKind.LeftBracket && headers == 0)
                {
                    return ParseCached(); // J16: `cached users[id] { ... }`; the word is a name everywhere else (K2)
                }

                if (KeywordInExpression() is { } used)
                {
                    return used; // J11: a use of a keyword the file declares, as an expression
                }

                Advance();
                if (At(TokenKind.Arrow) && !noLambda)
                {
                    NoKeywordName(token, "a parameter's name"); // J9 (Q25 (a), Q30 (a))
                    Advance(); // F7: `x => ...`, a lambda written as in C#
                    return ParseLambdaBody(token.Line, [new Parameter(token.Line, false, null, token.Text, null)]);
                }

                if (token.Text == "attempt" && At(TokenKind.LeftBrace) && headers == 0)
                {
                    // section 6: `attempt { ... }`, its block, which the checker reads (U46); `attempt` stays a name elsewhere, and before the
                    // block of an `if`, a `while`, a `for` or a `match` outside brackets and braces, so that a variable of that name stands in
                    // a condition (U28; assumed: section 6, comment 6847932993, Q10, as Rust reads a struct literal in a condition); a use of
                    // `retry` is a use of the keyword of `std/` (J14), which `KeywordInExpression` reads
                    return new AttemptExpression(token.Line, token.Text, ParseBlock());
                }

                if (token.Text == "loop" && At(TokenKind.LeftBrace) && headers == 0)
                {
                    // C11: `loop { ... }`, Rust's loop, which stands as a statement and where a value does (section 8, the owner, 2026-11-29,
                    // through the session's question form at about 15:30Z, recorded in issue 667, comment 7258771307, Q1 of comment
                    // 7258061080); `loop` is a word only where a `{` follows it, which a `{` on the line after it does inside brackets alone,
                    // where the line break ends no statement, while a statement ends at the line break before it, and a name elsewhere
                    // and before the block of an `if`, a `while`, a `for` or a `match`, as `attempt` is (assumed: the reading of the
                    // answer, and the build's reading before such a block)
                    return new LoopExpression(token.Line, ParseBlock());
                }

                NoKeywordName(token, "a name"); // J9: `retry(3)`, `while every {` (Q25 (a)) and a file's keyword alone (Q30 (a))
                return new NameExpression(token.Line, token.Text);
            case TokenKind.Keyword:
                switch (token.Text)
                {
                    case "true": Advance(); return new BoolLiteral(token.Line, true);
                    case "false": Advance(); return new BoolLiteral(token.Line, false);
                    case "null": Advance(); return new NullLiteral(token.Line);
                    case "this": Advance(); return new ThisExpression(token.Line);
                    case "match" when !CanStartExpression(Peek().Kind):
                        // no value follows: a variable or parameter named `match`, declared with `reserved-word` (L12)
                        Advance();
                        return new NameExpression(token.Line, token.Text);
                    case "match":
                        Advance();
                        var subject = Header();
                        return new MatchExpression(token.Line, subject, ParseArms(token.Line, "`match`", valued: true));
                    case "asm" when Peek().Kind == TokenKind.LeftParen:
                        throw new ParseError(token.Line, "`asm` is a statement of its own (R11)");
                    case "spawn" when Peek().Kind == TokenKind.Name:
                        return ParseSpawn(); // U2
                    case "send" when CanStartExpression(Peek().Kind):
                        throw new ParseError(token.Line, "`send` is a statement of its own (U6)");
                    default:
                        if (NoExpressionWords.Contains(token.Text))
                        {
                            throw new ParseError(token.Line, $"`{token.Text}` is a core word and cannot stand here");
                        }

                        // a type's name used as a conversion (T10), or a core word where a name was declared with
                        // `reserved-word` (L12): the name stands, so that the one error stays the declaration's
                        Advance();
                        return new NameExpression(token.Line, token.Text);
                }

            case TokenKind.LeftParen:
            {
                // F7: `(x, y) => ...` and `(int x, int y) => ...`, the parameters tried speculatively, since `(` also opens a
                // parenthesized expression (C1)
                List<Parameter>? parameters = null;
                if (!noLambda && Try(() =>
                    {
                        parameters = ParseParameters(typesOptional: true);
                        Expect(TokenKind.Arrow, "`=>`");
                    }))
                {
                    return ParseLambdaBody(token.Line, parameters!);
                }

                Advance();
                suppressNewlines++;
                var inner = Unheaded(ParseExpression);
                suppressNewlines--;
                Expect(TokenKind.RightParen, "`)`");
                return new ParenthesizedExpression(token.Line, inner);
            }

            case TokenKind.LeftBracket:
            {
                // M11: `[1, 2, 3]`, a list written by its items, as C# 12's collection expression (section 4, the owner, 2026-10-30,
                // "[1, 2, 3], as C#"), with a comma after the last item accepted, as C# 12 and Rust accept it ("Accept, as C# 12 and
                // Rust"); a `[` after an expression is its index, and a line that starts with `[` continues no statement (L4)
                Advance();
                suppressNewlines++;
                var savedNoLambda = noLambda;
                noLambda = false; // an item takes a lambda as an argument does
                var items = new List<Expression>();
                while (!At(TokenKind.RightBracket))
                {
                    items.Add(Unheaded(ParseExpression));
                    if (!Match(TokenKind.Comma))
                    {
                        break;
                    }
                }

                suppressNewlines--;
                noLambda = savedNoLambda;
                Expect(TokenKind.RightBracket, "`]`");
                return new ListLiteral(token.Line, items);
            }

            case TokenKind.Bad:
                Advance();
                throw new ParseError(token.Line, "text no rule gives a meaning");
            default:
                throw Fail("an expression");
        }
    }

    /// <summary>
    /// The body of a lambda (F7): a block, or an expression. The reading on F7 with L4 and C1 (README; a question for a design
    /// round): a <c>=&gt;</c> that ends its line continues the statement (L4), so the block or the expression may start on the
    /// next line without C1's error, which names no line for a lambda's block.
    /// </summary>
    private LambdaExpression ParseLambdaBody(int line, List<Parameter> parameters)
    {
        SkipNewlines();
        var saved = deciding;
        var savedHeaders = headers;
        deciding = false; // U29: a lambda inside the block of `on crash` decides nothing, its `restart` a name (assumed: S3 of comment 6907441402)
        headers = 0;
        try
        {
            if (At(TokenKind.LeftBrace))
            {
                return new LambdaExpression(line, parameters, null, Detached(ParseBlock));
            }

            return new LambdaExpression(line, parameters, Detached(ParseExpression), null);
        }
        finally
        {
            deciding = saved;
            headers = savedHeaders;
        }
    }

    /// <summary>The segments of a string literal; each hole is parsed as an expression of its own (L6).</summary>
    private StringLiteral ParseStringLiteral(Token token)
    {
        var value = (StringLiteralValue)token.Value!;
        var segments = new List<StringSegment>();
        foreach (var part in value.Parts)
        {
            if (part is TextPart text)
            {
                segments.Add(new TextSegment(text.Text));
                continue;
            }

            var hole = (HolePart)part;
            // X13: a `:` token outside parentheses, brackets and braces starts the hole's format, as in C#, so that a `:` in a string or a
            // char literal, a part of the literal's token, starts none; the format is no Kurz text, so the hole is lexed once into a bag
            // nobody reads to find that `:`, and the expression before it is lexed again for its parse
            var end = hole.Offset + hole.Source.Length;
            string? format = null;
            if (FormatColon(new Lexer(source, new DiagnosticBag(), hole.Offset, end).Lex()) is { } colon)
            {
                format = hole.Source[(colon.Offset - hole.Offset + 1)..];
                end = colon.Offset;
            }

            // the hole's lexer reports into a bag of its own, and its errors go the way of every report: a
            // speculative parse that is rewound lexes the hole again, so they wait in `pending` with the rest;
            // a line it flagged is a bad line of this parser too, so that the inner parse failing on that
            // token adds no second `syntax`
            var holeBag = new DiagnosticBag();
            var holeTokens = new Lexer(source, holeBag, hole.Offset, end).Lex();
            foreach (var diagnostic in holeBag.Items)
            {
                Keep(diagnostic);
            }

            if (expansion is not null)
            {
                holeTokens = expansion(holeTokens); // J4, J7: a hole of a template stands at the use, with the template's names renamed
            }

            var inner = new Parser(source, holeTokens, diagnostics)
            {
                speculating = speculating, pending = pending, table = table, expansion = expansion, expansionDepth = expansionDepth,
            };
            badLines.UnionWith(inner.badLines);
            inner.suppressNewlines = 1;
            var expression = format is null ? inner.ParseExpression() : inner.ParseCoalesce();
            if (format is not null && inner.At(TokenKind.Question))
            {
                // T40: the expression before the format's `:` is read up to where `ParseConditional` meets a conditional's `?`, past N5's
                // `?.` and `?[` and a nullable type's `?`, which it reads as theirs; that `:` starts the format in C#, so a conditional
                // stands there in parentheses, `{(c ? a : b)}` *(assumed: Q-A of issue 626, comment 7256204901, at its default)*
                throw new ParseError(inner.Current.Line, "a conditional in an interpolation stands in parentheses, `{(c ? a : b)}`, as in C#, where a `:` in a hole starts its format (T40)");
            }

            if (!inner.At(TokenKind.EndOfFile))
            {
                throw new ParseError(inner.Current.Line, $"an interpolation holds one expression; found {inner.Current}"); // E1: the line of that token
            }

            segments.Add(new HoleSegment(expression, hole.Source[..(end - hole.Offset)], format));
        }

        return new StringLiteral(token.Line, segments);
    }

    /// <summary>
    /// X13: the first `:` of a hole's tokens outside parentheses, brackets and braces, which starts the hole's format; null for a hole
    /// with no such `:`.
    /// </summary>
    private static Token? FormatColon(IReadOnlyList<Token> tokens)
    {
        var depth = 0;
        foreach (var token in tokens)
        {
            switch (token.Kind)
            {
                case TokenKind.LeftParen or TokenKind.LeftBracket or TokenKind.LeftBrace:
                    depth++;
                    break;
                case TokenKind.RightParen or TokenKind.RightBracket or TokenKind.RightBrace:
                    depth--;
                    break;
                case TokenKind.Colon when depth == 0:
                    return token;
            }
        }

        return null;
    }
}
