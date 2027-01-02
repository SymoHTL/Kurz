using System.Text.RegularExpressions;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;

namespace Kurz.Compiler.Semantics;

/// <summary>
/// Q1 to Q9: a query, whose clauses the parser wrote as loops (<c>Parser.Queries.cs</c>). The statements are checked as any others; what
/// stands here is what no program can write: a variable in front of a loop whose type the first value that feeds it gives, the texts of
/// the clauses' own errors, and the calls behind <c>order by</c>, <c>sum</c> and the other words, whose names hold a <c>$</c>.
/// </summary>
public sealed partial class Checker
{
    /// <summary>Q7: the item type of the list the place around the query expects, to which the values of its <c>select</c> are held; null where it expects none.</summary>
    private KurzType? queryItem;

    /// <summary>Q6: the names of the rows before a <c>group by</c>, in the clauses after it, the innermost query's last.</summary>
    private readonly List<IReadOnlyList<string>> droppedNames = [];

    /// <summary>T19, T33: in a copy, what a query gives as the function's text writes it, where that names a type parameter.</summary>
    private readonly Dictionary<KeywordExpression, KurzType> queryViews = new(ReferenceEqualityComparer.Instance);

    /// <summary>N3, Q4: by the list that keeps a name's values across <c>order by</c>, the paths of fields from the name that the clauses before it found not null.</summary>
    private readonly Dictionary<string, List<string>> keptKnown = new(StringComparer.Ordinal);

    /// <summary>Q1: the query's statements in a scope of its own, and the value they end in.</summary>
    private Typed CheckQuery(KeywordExpression k, KurzType? expected, bool keepCases, IReadOnlyList<KurzType>? given)
    {
        if (k.Written is not null && QueriesTables && !WriteOverTable(k, expected, keepCases))
        {
            return Typed.Error;
        }

        if (k.Handled is { } handled && ReferenceEquals(k.Expansion.Statements, k.Expansion.Parsed))
        {
            Report(ErrorIds.Syntax, handled.Line, "`else` follows a call or a query over a table of a store, and this query is over a list (O5, Q10)");
            return Typed.Error;
        }

        var statements = k.Expansion.Statements;
        var last = (ExpressionStatement)statements[^1];
        var item = queryItem;
        var around = clauseAround;
        if (parallel is null && around is null)
        {
            parallelReported.Clear(); // Z12: a query read again, as the checker reads some, reports again
        }
        queryItem = expected is null ? null : ((Types.NonNull(expected) ?? expected) as ListType)?.Element;
        PushScope();
        var unreached = frame.Unreached;
        var ends = false;
        foreach (var s in statements.SkipLast(1))
        {
            if (CheckStatement(s) == Flow.Ends)
            {
                ends = true;
                frame.Unreached = true; // F3, N3: what follows it is never reached
            }
        }

        var typed = CheckExpression(last.Expression, expected, keepCases, given);
        if (CurrentCopy() is not null && View(last.Expression, typed.Type) is { } written)
        {
            queryViews[k] = written;
        }
        if (clauseAround is { } taken && !ReferenceEquals(taken, around))
        {
            CheckClauses(statements, taken);
            clauseAround = around;
        }

        frame.Unreached = unreached;
        if (ends)
        {
            usesThatEnd.Add(k);
        }

        PopScope();
        queryItem = item;
        return typed;
    }

    // ---- a parallel view as a source ------------------------------------------------------------

    /// <summary>Z12: the variables around the query over a parallel view whose clauses are being read, which none of them changes; null outside one.</summary>
    private HashSet<VariableSymbol>? clauseAround;

    /// <summary>Z12: the words of a refusal in a clause of a query over a parallel view.</summary>
    private static readonly CrossingWords ClauseWords = new("a clause of a query over a parallel view", "clause", "Z12", "which this build does not take into a clause");

    /// <summary>Z12: from here on the query's clauses are read as bodies of a parallel view.</summary>
    private ParallelViewType ReadsAtOnce(ParallelViewType view)
    {
        clauseAround = new(Visible().Where(v => !v.Name.Contains('$')), ReferenceEqualityComparer.Instance);
        return view;
    }

    /// <summary>
    /// Z12: every clause of a query over a parallel view takes what stands around the query, and the values of its rows, as a body of a
    /// view does (<see cref="ViewBody"/>), but for a row that goes on whole, which no clause reads, and for what a <c>let</c> made. A
    /// source that is read once, in front of the loops, is no clause. No jump leaves a clause, as none leaves a lambda.
    /// </summary>
    private void CheckClauses(IReadOnlyList<Statement> statements, HashSet<VariableSymbol> around)
    {
        var rows = new HashSet<string>(StringComparer.Ordinal);
        var whole = new HashSet<Expression>(ReferenceEqualityComparer.Instance);
        var clauses = Bodies(statements).ToList();
        foreach (var s in statements)
        {
            RowNames(s);
        }

        new KeywordWalk((s, loops, lambda) =>
        {
            var label = s switch { BreakStatement b => b.Label, ContinueStatement c => c.Label, _ => null };
            if (!lambda && (s is ReturnStatement || (loops == 0 && label?.Contains('$') == false)) && parallelReported.Add(s)) // a loop of a clause holds no `return`
            {
                NotSupported(s.Line, "a `return`, `break` or `continue` that leaves a query over a parallel view (Z12)");
            }
        }).Statements(clauses);
        Crossings(
            visit =>
            {
                foreach (var s in clauses)
                {
                    SyntaxCopy.Walk(s, e =>
                    {
                        if (!whole.Contains(e))
                        {
                            visit(e);
                        }
                    });
                }
            },
            v => around.Contains(v) || rows.Contains(v.Name),
            ClauseWords);

        static IEnumerable<Statement> Bodies(IEnumerable<Statement> statements) => statements.SelectMany(s => s switch
        {
            ForInStatement f => [f.Body],
            IfStatement { Query: null } i => Bodies(i.Then.Statements),
            _ => (IEnumerable<Statement>)[s],
        });

        void RowNames(Statement s)
        {
            switch (s)
            {
                case ForInStatement { Query: true } f:
                    rows.Add(f.Variable);
                    if (f.Second is { } second)
                    {
                        rows.Add(second.Name);
                    }

                    RowNames(f.Body);
                    break;
                case ForInStatement f:
                    RowNames(f.Body);
                    break;
                case WhileStatement w:
                    RowNames(w.Body);
                    break;
                case IfStatement i:
                    RowNames(i.Then);
                    if (i.Else is { } other)
                    {
                        RowNames(other);
                    }

                    break;
                case Block b:
                    foreach (var inner in b.Statements)
                    {
                        RowNames(inner);
                    }

                    break;
                case AssignOrDeclare { Query.Word: "list" or "select" or "first" or "last", Value: NameExpression n } when rows.Contains(n.Name):
                    whole.Add(n);
                    break;
                default:
                    break;
            }
        }
    }

    /// <summary>Q1, Q9: a query alone on its line: one that changes rows is run for that, and any other gives a value nothing takes.</summary>
    private void CheckQueryStatement(ExpressionStatement e, KeywordExpression k)
    {
        if (k.Changes is null)
        {
            Report(ErrorIds.Syntax, k.Line, "nothing takes the value of this query (Q1)");
        }

        RecordThrough(e.Expression, CheckWhole(e.Expression, () => CheckQuery(k, null, keepCases: false, given: null)));
    }

    /// <summary>
    /// Q1: the body of a loop over a query, which stands inside the query's own loop and sees none of its names, so that a name it reads
    /// is what stands around the <c>for</c>, and one it declares is no second of the row's (V9).
    /// </summary>
    private Flow CheckRowsBody(Block body, HiddenRow hidden)
    {
        var taken = new List<(Dictionary<string, VariableSymbol> From, VariableSymbol Variable)>();
        foreach (var name in hidden.Names)
        {
            for (var scope = frame.Scope; scope is not null; scope = scope.Parent)
            {
                if (scope.Variables.Remove(name, out var variable))
                {
                    taken.Add((scope.Variables, variable));
                    break;
                }
            }
        }

        var dropped = hidden.Grouped && droppedNames.Count > 0 ? droppedNames[^1] : null;
        if (dropped is not null)
        {
            droppedNames.RemoveAt(droppedNames.Count - 1);
        }

        var flow = CheckBlock(body);
        if (dropped is not null)
        {
            droppedNames.Add(dropped);
        }

        foreach (var (from, variable) in taken)
        {
            from[variable.Name] = variable;
        }

        return flow;
    }

    /// <summary>Q1: a text without the names the parser gave the variables in front of a query's loop, which no program wrote.</summary>
    private Diagnostic WithoutQueryNames(Diagnostic d) => d.Message.Contains('$')
        ? d with
        {
            Message = QueryName().Replace(d.Message, name =>
                tableNames.TryGetValue(name.Value[1..^1], out var shown) ? $"`{shown}`"
                : name.Value.StartsWith("`source$", StringComparison.Ordinal) ? "the source of the query"
                : name.Value.StartsWith("`with$", StringComparison.Ordinal) ? "the function of `aggregate`" : "a row of the query"),
        }
        : d;

    [GeneratedRegex(@"`[a-z]+\$[0-9]+`", RegexOptions.CultureInvariant)]
    private static partial Regex QueryName();

    // ---- the variables of the loops -------------------------------------------------------------

    /// <summary>A variable of a query's row, checked by the word it stands for; false for an assignment to be checked as any other.</summary>
    private bool CheckQueryLet(AssignOrDeclare a, QueryLet q)
    {
        if (q is { Word: "delete" or "update", Feeds.Count: 0 })
        {
            return CheckWrittenBack(a, q.Word);
        }

        if (q.Word is "let" or "key" && Redeclares(a.Name, a.Line))
        {
            DeclareUnreadable(a.Name, VariableKind.Local, a.Line, a);
            CheckExpression(a.Value, null);
            return true;
        }

        if (q.Word == "group count" && Lookup("count", capture: false).Variable is { } count && !count.Name.Contains('$'))
        {
            Report(ErrorIds.Redeclared, a.Line, "`count` is a variable here and the count of the group (Q6, V9)");
        }

        var expected = q.Word switch
        {
            "select" => queryItem,
            "update" => (Cell(q.Feeds[0].Cell).Variables[q.Feeds[0].Cell].Type as ListType)?.Element,
            "new row" => ((ReadType)q.Type!).Type,
            _ => null,
        };
        var typed = CheckExpression(a.Value, expected, keepCases: Types.KeepsCases(expected));
        var type = typed.Type;
        if (Types.IsVoid(type))
        {
            Report(ErrorIds.Syntax, a.Value.Line, "a call with a `void` success used as a value (O10)");
            type = Types.Error;
        }
        else if (expected is not null && !typed.IsError)
        {
            if (!Types.Assignable(type, expected))
            {
                ReportMismatch(type, expected, a.Value.Line, q.Word is "update" or "new row" ? $"`update` gives {Types.A(type)} for a row of type `{expected}`" : $"`select` gives {Types.A(type)} where {Types.A(expected)} is required", q.Word is "update" or "new row" ? "Q9" : "Q7");
            }

            type = expected;
        }
        else if (!typed.IsError && !((q.Feeds is [{ Shape: QueryShape.Asks }] || TakesValue(q.Word, type, a.Value.Line, cell: q.Feeds.Any(f => f.Shape == QueryShape.Value))) && FitsKey(q, type, a.Line)))
        {
            // Q3: what a `join` holds by its hash is the key of its second source, read before the first one's, which is held to its type
            type = Types.Error;
        }

        var given = type;
        type = q.Word is "sum" or "average" ? Wide(type, q.Word) : type;
        Declare(a.Name, type, false, VariableKind.Local, a.Line, a);
        var variable = model.DeclarationOf(a);
        variable.Read |= q.Word != "let";
        ViewLocal(a.Name, null, a.Value);
        BindRegion(variable, a.Value, a); // U12
        KeepKnown(a, q, variable);
        if (!Types.IsError(type))
        {
            foreach (var feed in q.Feeds)
            {
                Feed(a, q.Word, feed, type, given);
            }
        }

        return true;
    }

    /// <summary>N3, Q4: a name's value goes into a list and comes out again in the second loop, with the paths known not null that no code between the two can change.</summary>
    private void KeepKnown(AssignOrDeclare a, QueryLet q, VariableSymbol variable)
    {
        if (q is { Word: "list", Feeds: [{ Cell: var list }] } && a.Value is NameExpression n && model.IsVariable(n))
        {
            var name = model.VariableOf(n);
            keptKnown[list] = Unweak(Unchangeable(frame.Known)).Where(p => ReferenceEquals(p.Root, name) && p.Fields.Length > 0).Select(p => p.Fields).ToList();
        }
        else if (q.Word == "row" && a.Value is IndexExpression { Target: NameExpression from } && keptKnown.TryGetValue(from.Name, out var known))
        {
            frame.Known = frame.Known.Union(known.Select(f => new NullPath(variable, f)));
        }
    }

    /// <summary>
    /// Q9: the list with the rows changed, written to the source. A name the loop over it did not find has its error there (E1).
    /// </summary>
    private bool CheckWrittenBack(AssignOrDeclare a, string word)
    {
        var variable = Lookup(a.Name, capture: false).Variable;
        if (variable is null && ImplicitField(a.Name) is null && ImplicitPropertyOf(a.Name) is null && ImplicitStaticField(a.Name) is null)
        {
            CheckExpression(a.Value, null);
            return true;
        }

        if (variable is not null && (Types.NonNull(variable.Type) ?? variable.Type) is not (ListType or ErrorType)) // N3: the loop over it found it not null
        {
            Report(ErrorIds.TypeMismatch, a.Line, $"`{word}` changes the rows of a list, not of {Types.A(variable.Type)} (Q9)");
            CheckExpression(a.Value, null);
            return true;
        }

        if (variable is { Mut: false })
        {
            Report(ErrorIds.MutRequired, a.Line, $"`{word}` changes `{a.Name}`, which is not `mut` (Q9, M5)");
            CheckExpression(a.Value, null);
            return true;
        }

        return false;
    }

    /// <summary>Q3: whether the key of a <c>join</c>'s first source is one of the map its second source filled, whose key's type the second one's gave.</summary>
    private bool FitsKey(QueryLet q, KurzType type, int line)
    {
        if (q.Feeds is not [{ Shape: QueryShape.Asks, Cell: var cell }] || Cell(cell).Variables[cell].Type is not MapType { Key: var key } || Types.Assignable(Types.NonNull(type) ?? type, key))
        {
            return true;
        }

        Report(ErrorIds.TypeMismatch, line, $"`join` compares {Types.A(type)} with {Types.A(key)} (Q3)");
        return false;
    }

    // ---- the types the values give the variables in front of the loop ----------------------------

    /// <summary>The scope that declares a variable in front of the loops around the place.</summary>
    private Scope Cell(string name)
    {
        for (var scope = frame.Scope; scope is not null; scope = scope.Parent)
        {
            if (scope.Variables.ContainsKey(name))
            {
                return scope;
            }
        }

        throw new InvalidOperationException($"no `{name}` stands in front of a query's loop");
    }

    /// <summary>
    /// The value gives the variable in front of the loop its type. A loop's body is read again where what is known not null changes
    /// (N3), and the reading that stands is the last, so that a node whose value has another type then gives it anew.
    /// </summary>
    private void Feed(AssignOrDeclare a, string word, QueryFeed feed, KurzType type, KurzType given)
    {
        var scope = Cell(feed.Cell);
        var cell = scope.Variables[feed.Cell];
        if (feed.Shape == QueryShape.Asks)
        {
            return; // FitsKey read it
        }

        KurzType Made(KurzType of) => feed.Shape switch
        {
            QueryShape.List => new ListType(of),
            QueryShape.Value => Types.Nullable(of),
            QueryShape.Sum => of,
            QueryShape.Sums => new ListType(of),
            _ => new MapType(word == "join" ? Types.NonNull(of) ?? of : of, Types.Int),
        };
        var made = Made(type);
        if (Types.Same(cell.Type, made))
        {
            return;
        }

        var node = model.DeclaringNode(cell) ?? throw new InvalidOperationException($"`{feed.Cell}` has no declaration");
        var symbol = new VariableSymbol(cell.Name, made, true, VariableKind.Local, cell.Line) { Slot = true, Read = true, Changed = true, Summed = given };
        scope.Variables[cell.Name] = symbol;
        if (Types.Same(type, given) && Lookup(a.Name, capture: false).Variable is { } value && views.TryGetValue(value, out var written))
        {
            views[symbol] = Made(written); // T19, T33: as the function's text writes it
        }

        var at = declared.LastIndexOf(cell);
        if (at >= 0)
        {
            declared[at] = symbol;
        }

        model.RecordDeclaration(node, symbol);
        BindRegion(symbol, null, node); // U12: a region of its own, which each value put into it joins
    }

    /// <summary>Q8: the type a sum of the values adds in: an <c>int</c> for the narrower integers, a <c>double</c> for <c>float</c>; an average of integers adds in <c>long</c>, of <c>ulong</c> in <c>double</c> *(assumed)*.</summary>
    private static KurzType Wide(KurzType type, string word) =>
        Types.IsError(type) || Types.IsDecimal(type) ? type
        : Types.IsFloating(type) ? Types.Double
        : word == "average" ? (type is PrimitiveType { Kind: Primitive.ULong } ? Types.Double : Types.Long)
        : Types.IsNarrow(type) ? Types.Int : type;

    /// <summary>Q8: the type of a sum of values of the type.</summary>
    private static KurzType SumOf(KurzType type) => Types.IsNarrow(type) ? Types.Int : type;

    /// <summary>Q8: the type of an average of values of the type: a <c>float</c>'s and a <c>decimal</c>'s own, a <c>double</c> of any other.</summary>
    private static KurzType MeanOf(KurzType type) => Types.IsDecimal(type) || type is PrimitiveType { Kind: Primitive.Float } ? type : Types.Double;

    // ---- what each word takes --------------------------------------------------------------------

    /// <summary>Whether the clause's word takes a value of the type, its error reported; <paramref name="cell"/> where <c>null</c> says that there was no row.</summary>
    private bool TakesValue(string word, KurzType type, int line, bool cell)
    {
        switch (word)
        {
            case "sum" or "average" when !Types.IsNumber(type):
                Report(ErrorIds.TypeMismatch, line, $"`{word}` adds numbers, not `{type}` (Q8)");
                return false;
            case "min" or "max" when Types.NonNull(type) is not null:
            case "first" or "last" or "aggregate" when cell && Types.NonNull(type) is not null:
                Report(ErrorIds.TypeMismatch, line, $"`{word}` of `{type}` cannot tell an empty source from a null (Q8)");
                return false;
            case "min" or "max" or "order by":
                return IsOrdered(type, line, word);
            case "group by" or "distinct" or "join":
                return IsCompared(type, line, word);
            case "select" or "let" or "key" or "for" when type is NullType:
                Report(ErrorIds.TypeMismatch, line, $"`{(word == "key" ? "aggregate" : word == "for" ? "select" : word)}` takes a value, and `null` alone has no type (Q2, N1)");
                return false;
            default:
                return true;
        }
    }

    /// <summary>Q4, Q8, X8: whether <c>min</c>, <c>max</c> and <c>order by</c> order values of the type, as <c>Sort</c> does.</summary>
    private bool IsOrdered(KurzType type, int line, string word)
    {
        var rule = word == "order by" ? "Q4" : "Q8";
        var value = Types.NonNull(type) ?? type;
        if (value is EnumType { Symbol.Refused: true })
        {
            return false; // its own error stands (E1)
        }

        if (value is EnumType { Symbol.Numbered: false } e)
        {
            Report(ErrorIds.EnumNumber, line, $"`{word}` orders the values of an enum by their numbers, and `{e}` numbers none (X8, {rule}, D20)");
            return false;
        }

        if (OrderedByLess(value))
        {
            return true;
        }

        Report(ErrorIds.TypeMismatch, line, $"`{word}` does not order `{type}` (X8, {rule}, T18)");
        return false;
    }

    /// <summary>Q3, Q5, Q6, M9: whether <c>join</c>, <c>distinct</c> and <c>group by</c> tell values of the type apart, as a map's keys.</summary>
    private bool IsCompared(KurzType type, int line, string word)
    {
        var rule = word switch { "join" => "Q3", "distinct" => "Q5", _ => "Q6" };
        var held = Types.NonNull(type) ?? type;
        if (held is ClassType { Symbol: var tag } && tag.EqualBy.FirstOrDefault(f => f.Mut) is { } changing)
        {
            Report(ErrorIds.MutableKey, line, $"`{word}` holds a `{type}` by its hash, which an assignment of its field `{changing.Name}` changes: take a copy of the field ({rule}, K12)");
            return false;
        }

        if (held is TextBuilderType)
        {
            Report(ErrorIds.MutableKey, line, $"`{word}` holds a value by its hash, and a `TextBuilder` is made to change in place: take the text `ToString()` gives ({rule}, K12, X15)");
            return false;
        }

        switch (KeyOf(type))
        {
            case (KeyFault.Mismatch, var why):
                Report(ErrorIds.TypeMismatch, line, $"`{word}` compares with `==`, which `{type}` does not take: {why} ({rule}, T18)");
                return false;
            case (KeyFault.Weak or KeyFault.Unbuilt, var why):
                NotSupported(line, $"`{word}` over values of type `{type}`: {why} ({rule})");
                return false;
            default:
                return true;
        }
    }

    /// <summary>
    /// The condition of a clause: a <c>bool</c>, as an <c>if</c>'s, with the clause's own text. The test of a <c>join</c>'s key against
    /// <c>null</c> is true where the key's type has no <c>null</c>.
    /// </summary>
    private void CheckQueryCondition(IfStatement i)
    {
        if (i.Query == "join")
        {
            var test = (BinaryExpression)i.Condition;
            var key = CheckExpression(test.Left, null);
            if (key.IsError || Types.NonNull(key.Type) is null)
            {
                model.RecordType(test.Right, new Typed(Types.Null, new NullConstant()));
                model.RecordType(test, new Typed(Types.Bool, new BoolConstant(true)));
                return;
            }

            CheckCondition(i.Condition);
            return;
        }

        var typed = CheckExpression(i.Condition, Types.Bool);
        if (Types.IsVoid(typed.Type))
        {
            Report(ErrorIds.Syntax, i.Condition.Line, "a call with a `void` success used as a value (O10)");
        }
        else if (!typed.IsError && typed.Type is not PrimitiveType { Kind: Primitive.Bool })
        {
            Report(ErrorIds.TypeMismatch, i.Condition.Line, $"`{i.Query}` takes a `bool`, not `{typed.Type}` ({(i.Query == "where" ? "Q2" : "Q8")})");
        }
    }

    // ---- the calls the clauses stand for ---------------------------------------------------------

    /// <summary>Whether the parser wrote the call: its name holds a <c>$</c>, and it makes no row (Q7) and is no function in front of the loop (Q8).</summary>
    private static bool IsQueryCall(string name) => name.IndexOf('$') is > 0 and var at && !(at + 1 < name.Length && char.IsAsciiDigit(name[at + 1])) // Q10: `ask$3` is a variable
        && !DataType.NamesRow(name) && !name.StartsWith("with$", StringComparison.Ordinal);

    /// <summary>
    /// A call the parser wrote for a word: <c>order$ad(keys..., most, skipped)</c>, the positions of the rows in the order of their keys,
    /// one letter for each key, ascending or descending, and of no more rows than are read where a count of them follows, with a count
    /// of those passed over in front of them; <c>before$(a, b)</c>, whether <c>a</c> sorts before <c>b</c>; <c>sum$(x)</c>, a sum as the type of its result;
    /// <c>mean$(x, n)</c> and <c>average$(x, n)</c>, a sum divided by a count, the second null for a count of 0; and
    /// <c>at$(items, i)</c>, the item at a position, or null for -1.
    /// </summary>
    private Typed CheckQueryCall(CallExpression c, string name)
    {
        var types = c.Arguments.Select(a => CheckExpression(a.Value, null).Type).ToList();
        if (types.Exists(Types.IsError))
        {
            return Typed.Error;
        }

        (CallKind Kind, KurzType Result) call = name[..name.IndexOf('$')] switch
        {
            "order" => (CallKind.QueryOrder, new ListType(Types.Int)),
            "before" => (CallKind.QueryBefore, Types.Bool),
            "sum" => (CallKind.QuerySum, SumOf(Summed())),
            "mean" => (CallKind.QueryMean, MeanOf(Summed())),
            "average" => (CallKind.QueryAverage, Types.Nullable(MeanOf(Summed()))),
            _ => (CallKind.QueryAt, Types.Nullable(((ListType)types[0]).Element)),
        };
        if (call.Kind == CallKind.QueryAt && View(c.Arguments[0].Value) is ListType { Element: var item })
        {
            writtenResults[c] = Types.Nullable(item);
        }
        else if (call.Kind == CallKind.QuerySum && Types.Same(call.Result, types[0]) && View(c.Arguments[0].Value) is { } sum)
        {
            writtenResults[c] = sum; // T19, T33: as the function's text writes what it adds
        }

        return Record(c, call.Kind, new Typed(call.Result), new Candidate
        {
            Slots = [.. types.Select((t, i) => new Slot($"value{i}", t, false, false, false))],
            Binding = [.. types.Select((_, i) => i)],
            Result = call.Result,
        });

        KurzType Summed()
        {
            var cell = c.Arguments[0].Value is IndexExpression i ? i.Target : c.Arguments[0].Value;
            return model.VariableOf((NameExpression)cell).Summed ?? throw new InvalidOperationException($"nothing fed the sum at {Lined(c.Line)}");
        }
    }
}
