using Kurz.Compiler.Text;

namespace Kurz.Compiler.Syntax;

/// <summary> Q1: a query, <c>from o in orders where o.Paid select o.Total</c>, C#'s query expression with the words that end one in a
/// value and those that change rows (section 12). The parser reads the clauses and writes the loops the query stands for, which the
/// checker reads and the emitter emits as any loops: one loop from the source to the result, and a second one where <c>order by</c> or
/// <c>group by</c> needs every row first. The names it adds hold a <c>$</c>, which no name of a program does.
/// </summary>
public sealed partial class Parser
{
    /// <summary>Q8: the words that end a query in one value.</summary>
    private static readonly HashSet<string> EndingWords = new(StringComparer.Ordinal) { "count", "sum", "min", "max", "average", "first", "last", "any", "all", "aggregate" };

    /// <summary>Q1: the core words that a clause's value can start with, beside the names of the built-in types (L18).</summary>
    private static readonly HashSet<string> ValueWords = new(StringComparer.Ordinal) { "true", "false", "null", "this", "match", "spawn", "Ptr", "SizeOf" };

    /// <summary>Q1: what the queries of a program share, a string's holes among them, which a parser of their own reads, and what else is known once for a program.</summary>
    private QueryNames queries = new();

    private sealed class QueryNames
    {
        /// <summary>The counter behind the names the lowering adds.</summary>
        public int Hidden { get; set; }

        /// <summary>F20: whether a block of the program declares a function, a parse that was taken back among them (<see cref="Syntax.InnerFunctions"/>).</summary>
        public bool InnerFunctions { get; set; }

        /// <summary>The types of the rows <c>select { ... }</c> gives, one for each list of field names, declared once for the program.</summary>
        public SortedDictionary<string, TypeDeclaration> Rows { get; } = new(StringComparer.Ordinal);
    }

    /// <summary>Q1: the reading of a clause's expression, in which a <c>break</c> or a <c>continue</c> with no label would name a loop of the query, not one the program wrote; a loop, a lambda and a block of a function inside it start anew.</summary>
    private bool inClause;

    /// <summary>V9, Q2: the names of the row in the clause at the cursor, which <c>group by</c> starts anew.</summary>
    private HashSet<string> rowNames = new(StringComparer.Ordinal);

    /// <summary>Q6: the group whose rows <c>count</c>, <c>sum</c> and the other words read in the clause at the cursor, null outside a query's clauses after <c>group by</c>.</summary>
    private GroupClause? grouped;

    internal abstract record Clause(int Line);

    internal sealed record FromClause(int Line, Token Name, Token? Second, Expression Source) : Clause(Line)
    {
        /// <summary>Q11: a loop over the values that the query looks for, which the checker put in front of a table and the program did not write.</summary>
        public bool Hidden { get; init; }
    }

    internal sealed record WhereClause(int Line, Expression Condition) : Clause(Line);

    internal sealed record LetClause(int Line, Token Name, Expression Value) : Clause(Line);

    internal sealed record JoinClause(int Line, Token Name, bool Optional, Expression Source, Expression Outer, Expression Inner) : Clause(Line);

    internal sealed record OrderClause(int Line, IReadOnlyList<(Expression Key, bool Descending)> Keys) : Clause(Line);

    internal sealed record GroupClause(int Line, IReadOnlyList<(string Name, int Line, Expression Key)> Keys, GroupClause? Around) : Clause(Line)
    {
        /// <summary>What the clauses after it count within each group, in the order they were met.</summary>
        public List<GroupValue> Values { get; } = [];
    }

    /// <summary>Q6: a word that counts within a group, the argument after it, and the name its value takes; <paramref name="Text"/> tells two of the same text to be one.</summary>
    internal sealed record GroupValue(int Line, string Word, Expression? Value, string Name, string Text);

    internal sealed record TakeClause(int Line, Expression Count) : Clause(Line);

    internal sealed record SkipClause(int Line, Expression Count) : Clause(Line);

    internal sealed record DistinctClause(int Line) : Clause(Line);

    internal sealed record SelectClause(int Line, Expression Value) : Clause(Line);

    /// <summary>Q8, Q9: the word that ends the query, <c>count</c> to <c>aggregate</c>, <c>delete</c> or <c>update</c>, with what follows it.</summary>
    internal sealed record EndClause(int Line, string Word, Expression? Value, Expression? Function = null) : Clause(Line);

    /// <summary>
    /// Q10: a <c>from</c> or a <c>join</c> over a table of a store, which the checker writes: <paramref name="Rows"/> makes the cursor
    /// <paramref name="Cursor"/>, and <paramref name="Reads"/> are the names that the
    /// clauses after it read of the row under the cursor, each a variable where the first clause that reads it stands.
    /// </summary>
    internal sealed record TableClause(int Line, Token Name, Expression Rows, string Cursor, IReadOnlyList<TableValue> Reads) : Clause(Line)
    {
        /// <summary>
        /// Q3: of a <c>join o?</c> the name of the variable that is 1 while the cursor stands on a row, and 2 in the one round without any; null for
        /// every other source.
        /// </summary>
        public string? State { get; init; }

        /// <summary>Q3: the variable without whose value no row is a partner; null where it has one always.</summary>
        public string? Asked { get; init; }
    }

    /// <summary>Q10: the names that the clauses after it read of the row in front of it, each a variable where the first clause that reads it stands.</summary>
    internal sealed record ReadsClause(int Line, IReadOnlyList<TableValue> Reads) : Clause(Line);

    /// <summary>Q11: a variable in front of a cursor, whose value is worked out once.</summary>
    internal sealed record ValueClause(TableValue Value) : Clause(Value.Line);

    /// <summary>Q10: a variable in front of a cursor or a part of the row under it, with its type where the value does not give it.</summary>
    internal sealed record TableValue(int Line, string Name, TypeSyntax? Type, Expression Value)
    {
        /// <summary>Q15: whether it is what an <c>update</c> puts in the place of a row.</summary>
        public bool NewRow { get; init; }
    }

    /// <summary>Q1: whether a query starts at the cursor: <c>from</c>, one or two names, and <c>in</c>; the word is a name everywhere else (L12), and a file's own keyword where the file declares one (J1).</summary>
    private bool AtQuery() => At(TokenKind.Name) && Current.Text == "from" && !table.ByWord.ContainsKey("from") && Peek().Kind is TokenKind.Name or TokenKind.Keyword && !Peek().IsKeyword("in")
        && (Peek(2).IsKeyword("in") || (Peek(2).Kind == TokenKind.Comma && Peek(3).Kind is TokenKind.Name or TokenKind.Keyword && Peek(4).IsKeyword("in")));

    /// <summary>
    /// Q1: the word of the clause that goes on with the query, or null where the query ends. On the line of the text before it any clause's
    /// word goes on, since no name follows an expression; on a line of its own a word goes on where what follows it can follow the word and
    /// cannot follow a name that starts a statement, so that <c>count = 3</c>, <c>first.Save()</c> and <c>take(x)</c> are statements, and
    /// so is one that starts with a word the file declares as a keyword; a <c>(</c> goes on after <c>where</c>, <c>select</c> and
    /// <c>aggregate</c> alone, whose value can begin with one.
    /// </summary>
    private string? NextClause(bool selected)
    {
        var i = index;
        var ownLine = false;
        while (tokens[i].Kind == TokenKind.Newline)
        {
            ownLine |= suppressNewlines == 0;
            i++;
        }

        if (tokens[i].Kind != TokenKind.Name)
        {
            return null;
        }

        var word = tokens[i].Text;
        if (ownLine && table.ByWord.ContainsKey(word))
        {
            return null; // J1: a line that starts with a keyword of the file is a use of it
        }

        var next = tokens[Math.Min(i + 1, tokens.Count - 1)];
        if (word is "order" or "group" && next.IsKeyword("by"))
        {
            return word;
        }

        if (word == "from")
        {
            var names = i + 2 < tokens.Count && tokens[i + 2].IsKeyword("in");
            var two = i + 4 < tokens.Count && tokens[i + 2].Kind == TokenKind.Comma && tokens[i + 4].IsKeyword("in");
            return (names || two) && !(selected && ownLine) ? word : null; // after a `select`, a line that starts with `from` is a query of its own
        }

        if (word is not ("where" or "let" or "join" or "take" or "skip" or "distinct" or "select" or "delete" or "update") && !EndingWords.Contains(word))
        {
            return null;
        }

        if (!ownLine)
        {
            return word;
        }

        var ends = next.Kind is TokenKind.Newline or TokenKind.EndOfFile or TokenKind.RightBrace or TokenKind.RightParen or TokenKind.RightBracket or TokenKind.Comma;
        return word switch
        {
            "let" => next.Kind == TokenKind.Name && tokens[Math.Min(i + 2, tokens.Count - 1)].Kind == TokenKind.Assign ? word : null,
            "join" => next.Kind == TokenKind.Name && tokens[Math.Min(i + 2, tokens.Count - 1)] is var after && (after.IsKeyword("in") || after.Kind == TokenKind.Question) ? word : null,
            "count" or "first" or "last" or "distinct" or "delete" => ends || next.Kind is TokenKind.Name or TokenKind.Keyword ? word : null,
            "where" or "select" or "aggregate" => next.Kind is TokenKind.LeftParen or TokenKind.LeftBrace || Goes(next) ? word : null,
            "any" or "sum" or "min" or "max" or "average" => ends || Goes(next) ? word : null,
            _ => Goes(next) ? word : null,
        };

        static bool Goes(Token t) => StartsValue(t) && t.Kind is not (TokenKind.LeftParen or TokenKind.LeftBracket or TokenKind.Minus or TokenKind.Star or TokenKind.Ampersand);
    }

    /// <summary>Q1: whether a clause's value can start with the token: what starts an expression, but for a core word that none starts with, <c>else</c> among them.</summary>
    private static bool StartsValue(Token t) => t.Kind == TokenKind.Keyword ? ValueWords.Contains(t.Text) || CoreWords.TypeNames.Contains(t.Text) : CanStartExpression(t.Kind);

    /// <summary>Q1: the query at the cursor, which takes the longest expression it can, as C#'s does: parentheses around it end it.</summary>
    private KeywordExpression ParseQuery()
    {
        var line = Current.Line;
        var clauses = ParseClauses();
        return new QueryWriter(this, line, clauses).Write() with { Written = new WrittenQuery(this, line, clauses) };
    }

    /// <summary>Q10: the loops of a query whose clauses the checker wrote anew.</summary>
    internal KeywordExpression WriteQuery(int line, IReadOnlyList<Clause> clauses) => new QueryWriter(this, line, [.. clauses]).Write();

    /// <summary>Q10: the loops of a <c>for</c> over such a query, around a body that was read already, whose <c>break</c> names <paramref name="label"/>.</summary>
    internal Block WriteQueryLoop(int line, IReadOnlyList<Clause> clauses, Token variable, Block body, string? label) =>
        new QueryWriter(this, line, [.. clauses], new RowLoop(label ?? Hidden("rows"), string.Empty, null) { Left = label is not null }).Write(variable, body);

    private List<Clause> ParseClauses()
    {
        var clauses = new List<Clause>();
        var around = (inClause, grouped, rowNames);
        (inClause, rowNames) = (true, new(StringComparer.Ordinal));
        try
        {
            clauses.Add(ParseFrom()); // Q6: the first source of a query in a clause of a group reads the words of that group, `from p in list o`
            grouped = null;
            var selected = false;
            while (NextClause(selected) is { } word)
            {
                SkipNewlines();
                var at = Current.Line;
                if (selected && word is not ("take" or "skip" or "distinct") && !EndingWords.Contains(word))
                {
                    throw new ParseError(at, word is "delete" or "update"
                        ? $"`{word}` changes the rows the query reads, so that no `select` stands in it (Q9)"
                        : $"`{(word is "order" or "group" ? word + " by" : word)}` stands before `select`, which only `take`, `skip`, `distinct` and a word that ends the query follow (Q7)");
                }

                if (word == "from")
                {
                    clauses.Add(ParseFrom());
                    continue;
                }

                Advance();
                switch (word)
                {
                    case "where": clauses.Add(new WhereClause(at, ClauseValue(word))); break;
                    case "take": clauses.Add(new TakeClause(at, ClauseValue(word))); break;
                    case "skip": clauses.Add(new SkipClause(at, ClauseValue(word))); break;
                    case "distinct": clauses.Add(new DistinctClause(at)); break;
                    case "let":
                    {
                        var name = ExpectName("a name");
                        Expect(TokenKind.Assign, "`=`");
                        SkipNewlines();
                        clauses.Add(new LetClause(at, name, ClauseValue(word)));
                        RowName(name);
                        break;
                    }

                    case "join": clauses.Add(ParseJoin(at)); break;
                    case "order": Advance(); clauses.Add(ParseOrder(at)); break;
                    case "group":
                        Advance();
                        grouped = ParseGroup(at);
                        clauses.Add(grouped);
                        break;
                    case "select":
                        clauses.Add(new SelectClause(at, At(TokenKind.LeftBrace) ? ParseRow(at) : ClauseValue(word)));
                        selected = true;
                        break;
                    default:
                        clauses.Add(ParseEnd(at, word, selected));
                        return Ended(clauses);
                }
            }

            return Ended(clauses);
        }
        finally
        {
            (inClause, grouped, rowNames) = around;
        }
    }

    /// <summary>C7, Q1: the body of a loop, a lambda or a function inside a clause, in which a <c>break</c> names what stands there again.</summary>
    private T OutOfClause<T>(Func<T> parse)
    {
        var around = (inClause, rowLoop);
        (inClause, rowLoop) = (false, null);
        try
        {
            return parse();
        }
        finally
        {
            (inClause, rowLoop) = around;
        }
    }

    // ---- a loop over a query --------------------------------------------------------------------

    /// <summary> Q1: a <c>for</c> over a query, whose body runs for each row inside the query's own loop, so that no list of the rows is
    /// made. A <c>break</c> in the body names the query's loop, <paramref name="label"/>, and a <c>continue</c> leaves a loop of one
    /// round around the body, <paramref name="next"/>; <paramref name="written"/> is the label the program gave the <c>for</c>.
    /// </summary>
    private sealed class RowLoop(string label, string next, string? written)
    {
        public string Label { get; } = label;

        public string Next { get; } = next;

        public string? Written { get; } = written;

        /// <summary>Whether a <c>break</c> leaves the loop.</summary>
        public bool Left { get; set; }

        /// <summary>Whether a <c>continue</c> goes on with the row after it.</summary>
        public bool Continued { get; set; }
    }

    /// <summary>The loop over a query whose body is being read, where no other loop stands between; null otherwise.</summary>
    private RowLoop? rowLoop;

    /// <summary>The loops over queries around the code being read, in the function or the lambda being read, the innermost last.</summary>
    private readonly List<RowLoop> rowLoops = [];

    /// <summary>C12: where the loop behind the label read last starts, a position among the tokens.</summary>
    private int labelledAt = -1;

    /// <summary>The loop over a query a <c>break</c> or a <c>continue</c> with this label, or with none, names; null for any other loop.</summary>
    private RowLoop? RowsLoop(string? label) => label is null ? rowLoop : rowLoops.FindLast(r => r.Written == label);

    /// <summary>Whether the query gives a list of its rows, which the body of a loop can run for one by one: no word ends it, and no source is a parallel view, whose clauses run away from the body (Z12).</summary>
    private static bool GivesRows(List<Clause> clauses) => clauses[^1] is not EndClause && !clauses.Exists(c => c switch
    {
        FromClause f => IsParallel(f.Source),
        JoinClause j => IsParallel(j.Source),
        _ => false,
    });

    // Z9: a view is what a call of `Parallel` gives, and no variable, field or list holds one
    private static bool IsParallel(Expression source) => Unparenthesized(source) is CallExpression { Callee: MemberAccess { Member: "Parallel" } };

    private Block ParseRowsBody(RowLoop? rows)
    {
        if (rows is null)
        {
            return ParseBlockAfter(tokens[index - 1].Line, "`for`");
        }

        rowLoop = rows;
        rowLoops.Add(rows);
        try
        {
            return ParseBlockAfter(tokens[index - 1].Line, "`for`");
        }
        finally
        {
            rowLoops.Remove(rows);
        }
    }

    /// <summary>C7, Q1: a <c>break</c> or a <c>continue</c> in a clause, in an arm of <c>else</c> for one, names the loop it leaves, since the loops of the query are none that the program wrote.</summary>
    private void LeavesNoClause(Token word, string? label)
    {
        if (inClause && label is null)
        {
            throw new ParseError(word.Line, $"a `{word.Text}` in a query names the loop around the query, `{word.Text} outer` (Q1, C12)");
        }
    }

    /// <summary>V9, Q2: a name the query gives a value of its row, which no other name of the row is.</summary>
    private Token RowName(Token name)
    {
        if (!rowNames.Add(name.Text))
        {
            Report(ErrorIds.Redeclared, name.Line, $"`{name.Text}` is a name of the row already (Q2, V9)");
            throw new ParseError(name.Line, "two of one name") { Reported = true };
        }

        return name;
    }

    /// <summary>Q1: a query whose clauses are read, which nothing goes on after but what ends an expression around it.</summary>
    private List<Clause> Ended(List<Clause> clauses)
    {
        if (!At(TokenKind.Newline) && NextClause(selected: false) is { } more && clauses[^1] is EndClause end)
        {
            throw new ParseError(Current.Line, $"`{end.Word}` ends the query, so that no `{more}` follows it (Q8)");
        }

        if (clauses[^1] is EndClause { Value: null, Word: not "aggregate" } last && (GoesOnAfter(Current.Kind) && Current.Kind is not (TokenKind.Colon or TokenKind.Arrow) || At(TokenKind.Dot) || At(TokenKind.QuestionDot)))
        {
            throw new ParseError(Current.Line, $"the query stands in parentheses before `{Current.Text}`, `(from ... {last.Word}){(At(TokenKind.Dot) || At(TokenKind.QuestionDot) ? "" : " ")}{Current.Text}`{(last.Word is "count" or "first" or "last" or "delete" || !CanStartExpression(Current.Kind) || clauses.Exists(c => c is SelectClause) ? "" : $", and a value that starts with it does too, `{last.Word} ({Current.Text}...)`")} (Q1)");
        }

        return clauses;
    }

    private FromClause ParseFrom()
    {
        var word = Advance();
        var name = RowName(ExpectName("the name of a row"));
        Token? second = null;
        if (Match(TokenKind.Comma))
        {
            second = RowName(ExpectName("the name of a row")); // C6: `from name, age in ages`, an entry's key and its value
        }

        Advance(); // the `in`, which AtQuery and NextClause saw
        SkipNewlines();
        return new FromClause(word.Line, name, second, ParseExpression());
    }

    /// <summary>Q1: the expression of a clause, which begins on the line of its word.</summary>
    private Expression ClauseValue(string word)
    {
        if (At(TokenKind.Newline) || At(TokenKind.EndOfFile) || At(TokenKind.RightBrace) || At(TokenKind.RightParen))
        {
            throw new ParseError(ErrorLine(), $"expected {(word == "where" ? "a condition" : word is "take" or "skip" ? "a number of rows" : "a value")} after `{word}` (Q1)");
        }

        return ParseExpression();
    }

    private JoinClause ParseJoin(int at)
    {
        var name = RowName(ExpectName("the name of a row"));
        var optional = Match(TokenKind.Question);
        if (!MatchKeyword("in"))
        {
            throw Fail("`in`");
        }

        var source = ParseExpression();
        if (At(TokenKind.Newline) && PeekPastNewlines() is { Kind: TokenKind.Name or TokenKind.Keyword, Text: "on" })
        {
            SkipNewlines();
        }

        if (!AtWord("on"))
        {
            throw new ParseError(ErrorLine(), "`join` takes `on a == b`, one side from each source (Q3)");
        }

        Advance();
        var condition = ParseExpression();
        if (Unparenthesized(condition) is not BinaryExpression { Operator: TokenKind.EqualEqual } equal || Reads(equal.Left, name.Text) == Reads(equal.Right, name.Text))
        {
            throw new ParseError(at, "`join` takes `on a == b`, one side from each source (Q3)");
        }

        return Reads(equal.Left, name.Text) ? new JoinClause(at, name, optional, source, equal.Right, equal.Left) : new JoinClause(at, name, optional, source, equal.Left, equal.Right);
    }

    private static Expression Unparenthesized(Expression e) => e is ParenthesizedExpression p ? Unparenthesized(p.Inner) : e;

    /// <summary>The source of a <c>from</c> or a <c>join</c>, and the name of its row; null for every other clause.</summary>
    internal static Expression? SourceOf(Clause clause) => clause switch
    {
        FromClause f => f.Source,
        JoinClause j => j.Source,
        _ => null,
    };

    internal static Token? NameOf(Clause clause) => clause switch
    {
        FromClause f => f.Name,
        JoinClause j => j.Name,
        _ => null,
    };

    /// <summary>The expressions of a clause.</summary>
    internal static IEnumerable<Expression> ReadBy(Clause clause) => QueryWriter.Read(clause);

    /// <summary>Q1: whether the expression names <paramref name="name"/>, a lambda's parameter of that name counted too, which V9 refuses there.</summary>
    internal static bool Reads(Expression e, string name)
    {
        var found = false;
        SyntaxCopy.Walk(new ExpressionStatement(e.Line, e), x => found |= x is NameExpression n && n.Name == name);
        return found;
    }

    private OrderClause ParseOrder(int at)
    {
        var keys = new List<(Expression, bool)>();
        do
        {
            SkipNewlinesAfterComma(keys.Count);
            var key = ClauseValue("order by");
            var descending = AtWord("descending");
            if (descending)
            {
                Advance();
            }

            keys.Add((key, descending));
        }
        while (Match(TokenKind.Comma));
        return new OrderClause(at, keys);
    }

    /// <summary>L4: a line that ends in a comma goes on.</summary>
    private void SkipNewlinesAfterComma(int read)
    {
        if (read > 0)
        {
            SkipNewlines();
        }
    }

    private GroupClause ParseGroup(int at)
    {
        var keys = new List<(string Name, int Line, Expression Key)>();
        do
        {
            SkipNewlinesAfterComma(keys.Count);
            keys.Add(ParseField("group by"));
        }
        while (Match(TokenKind.Comma));
        NoTwo(keys.Select(k => (k.Name, k.Line)), "keys");
        rowNames = keys.Select(k => k.Name).ToHashSet(StringComparer.Ordinal); // Q6: a row is a group from here on
        return new GroupClause(at, keys, grouped);
    }

    /// <summary>Q7: <c>Name = value</c>, or a value whose last name is the field's, <c>o.Id</c> and <c>city</c>, as C#'s <c>new { o.Id }</c> names it.</summary>
    private (string Name, int Line, Expression Value) ParseField(string word)
    {
        var line = Current.Line;
        if (At(TokenKind.Name) && Peek().Kind == TokenKind.Assign)
        {
            var name = ExpectName("a field");
            Advance();
            SkipNewlines();
            return (name.Text, name.Line, ClauseValue(word));
        }

        var value = ClauseValue(word);
        return value switch
        {
            MemberAccess m => (m.Member, line, value),
            NameExpression n when !n.Name.Contains('$') => (n.Name, line, value),
            _ => throw new ParseError(line, "name this field, as in `Name = ...` (Q7)"),
        };
    }

    private void NoTwo(IEnumerable<(string Name, int Line)> fields, string what)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (name, line) in fields)
        {
            if (!seen.Add(name))
            {
                Report(ErrorIds.Redeclared, line, $"two {what} are named `{name}` (Q7, V9)");
                throw new ParseError(line, "two of one name") { Reported = true };
            }
        }
    }

    /// <summary>Q7: the fields in braces after <c>select</c>, a value of the type they make, C#'s <c>select new { ... }</c>.</summary>
    private CallExpression ParseRow(int line)
    {
        Advance(); // the `{`
        suppressNewlines++;
        openBraces++;
        var fields = new List<(string Name, int Line, Expression Value)>();
        do
        {
            fields.Add(Unheaded(() => ParseField("select")));
        }
        while (Match(TokenKind.Comma));
        suppressNewlines--;
        Expect(TokenKind.RightBrace, "`}`");
        openBraces--;
        NoTwo(fields.Select(f => (f.Name, f.Line)), "fields");
        return RowOf(line, fields);
    }

    /// <summary>Q7: a value of the row type with these field names, which is declared where the program holds none of them yet; two queries with the same fields of the same types give the same type.</summary>
    private CallExpression RowOf(int line, IReadOnlyList<(string Name, int Line, Expression Value)> fields)
    {
        var name = "Row$" + string.Join('$', fields.Select(f => f.Name));
        if (!queries.Rows.ContainsKey(name))
        {
            queries.Rows[name] = new TypeDeclaration(line, Modifiers.None, TypeDeclarationKind.Data, name,
                [.. fields.Select((_, i) => new TypeParameter(line, $"T${i}", []))],
                [.. fields.Select((f, i) => new Parameter(line, false, new NamedType(line, $"T${i}", []), f.Name, null))], [], [], null, []);
        }

        return new CallExpression(line, new NameExpression(line, name), [], [.. fields.Select(f => new Argument(f.Line, null, ArgumentWord.None, f.Value))]);
    }

    /// <summary>
    /// Q8: what follows a word that ends the query; after <c>select</c> the word reads the value it gave and takes none of its own, but for
    /// the start value and the function of <c>aggregate</c>.
    /// </summary>
    private EndClause ParseEnd(int at, string word, bool selected)
    {
        // `sum - 1` reads two ways, so that the operator, not a value, is what follows the word (Ended)
        var bare = !StartsValue(Current) || Current.Kind is TokenKind.Minus or TokenKind.Star or TokenKind.Ampersand;
        switch (word)
        {
            case "count" or "first" or "last" or "delete":
                return bare ? new EndClause(at, word, null) : throw new ParseError(at, $"`{word}` takes no value: a `where` before it says which rows it reads (Q8)");
            case "aggregate":
            {
                var value = ClauseValue(word);
                if (!Match(TokenKind.Comma))
                {
                    return new EndClause(at, word, null, value);
                }

                SkipNewlines();
                return new EndClause(at, word, value, ClauseValue(word));
            }

            case "all" when selected:
                throw new ParseError(at, "`all` takes a condition on a row, so it stands in the place of `select`, not after it (Q8)");
            case "all" or "update":
                return new EndClause(at, word, ClauseValue(word));
            default:
                return selected && !bare ? throw new ParseError(at, $"`{word}` after `select` reads what `select` gives, and takes no value of its own (Q8)") : new EndClause(at, word, bare ? null : ParseExpression());
        }
    }

    /// <summary> Q6: a word that counts within a group, where the cursor stands in a clause after <c>group by</c>: <c>count</c> alone,
    /// and the others before a value. The value is read as a clause before the group reads it, and one that stands twice is counted
    /// once.
    /// </summary>
    private NameExpression? GroupWord()
    {
        if (grouped is not { } group || !At(TokenKind.Name) || !(EndingWords.Contains(Current.Text) || Current.Text == "list"))
        {
            return null;
        }

        var word = Current;
        if (word.Text != "count" && !(StartsValue(Peek()) && Peek().Kind is not (TokenKind.Minus or TokenKind.Star or TokenKind.Ampersand or TokenKind.LeftBracket)))
        {
            return null;
        }

        if (word.Text == "aggregate")
        {
            throw new ParseError(word.Line, "`aggregate` reads the rows of a query, not those of a group: `list` gives the rows of the group (Q6)");
        }

        Advance();
        var start = index;
        Expression? value = null;
        if (word.Text != "count")
        {
            grouped = group.Around;
            try
            {
                value = ParseExpression();
            }
            finally
            {
                grouped = group;
            }
        }

        var text = word.Text + string.Concat(tokens.Skip(start).Take(index - start).Where(t => t.Kind != TokenKind.Newline).Select(t => $" {t.Kind} {t.Text}"));
        if (group.Values.Find(v => v.Text == text) is not { } counted)
        {
            counted = new GroupValue(word.Line, word.Text, value, Hidden(word.Text), text);
            group.Values.Add(counted);
        }

        return new NameExpression(word.Line, counted.Name);
    }

    /// <summary>Q1: a name no program can write, for a variable of the loops a query stands for.</summary>
    internal string Hidden(string what) => $"{what}${++queries.Hidden}";
}
