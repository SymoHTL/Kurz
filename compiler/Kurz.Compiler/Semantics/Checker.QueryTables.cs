using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;

namespace Kurz.Compiler.Semantics;

/// <summary>Q10: a type that the checker found, in the place of a written one in the statements that it writes for a query over a table.</summary>
internal sealed record ReadType(int Line, KurzType Type) : TypeSyntax(Line);

/// <summary>
/// Q10 to Q13: a query over a table of a store, a <c>data</c> type with a field marked <c>[Queried]</c>. The parser wrote the query's loops for a
/// list; here they are written again from the clauses, with a cursor of the package over the rows whose keys or whose index the conditions
/// name, and with a read of each field where the first clause needs it. The statements take the place of the parser's in the query's block
/// (<see cref="Block.ReadsAs"/>), so that every pass after this one reads loops like any others.
/// </summary>
public sealed partial class Checker
{
    private bool? queriesTables;

    /// <summary>Whether the program declares a table at all, so that a query of a program without one costs nothing more.</summary>
    private bool QueriesTables => queriesTables ??= dataDeclared.Exists(d => QueriedField(d) is not null);

    /// <summary>Q10: by a name of the statements written here, the field of the program that it reads, for the texts of errors.</summary>
    private readonly Dictionary<string, string> tableNames = new(StringComparer.Ordinal);

    /// <summary>Q10: the field of a table's type that says where its rows are: the one marked <c>[Queried]</c>, of a type with a key's and a row's type.</summary>
    private static FieldSymbol? QueriedField(DataSymbol type) => type.TypeParameters.Count == 2 ? type.Fields.Find(f => MarksOf(f, "QueriedAttribute").Any()) : null;

    /// <summary>Q16: the fields by whose index a query goes, or can go as it runs.</summary>
    private readonly HashSet<(DataSymbol Row, string Field)> askedIndexes = [];

    /// <summary>
    /// Q16: the lint of each field with <c>[Index]</c> by whose index no query goes, of the rows that a table in the program has. The index of a
    /// field with <c>[Unique]</c> and of a <c>Ref</c> holds the rows to something, whoever asks it, and is none.
    /// </summary>
    private IEnumerable<Diagnostic> UnusedIndexes()
    {
        if (!QueriesTables)
        {
            return [];
        }

        var rows = dataDeclared.SelectMany(d => d.Fields).Select(f => f.Type is DataType { TypeArguments: [_, DataType row] } t && QueriedField(t.Symbol) is not null ? row.Symbol : null)
            .OfType<DataSymbol>().Distinct();
        return rows.SelectMany(r => r.ConstructorFields.Where(f => Marked(f, "IndexAttribute") && !Marked(f, "UniqueAttribute") && !TableQuery.IsRef(f) && !askedIndexes.Contains((r, f.Name)))
            .Select(f => Diagnostic.Warning(LintIds.UnusedIndex, f.Line, $"no query goes by the index of `{f.Name}` of `{r.Name}`, which every write of a row keeps up: take `[Index]` off (Q16)")));
    }

    /// <summary>The attributes of a name before a field, or those that one before it derives from, by the folders that declare them (F10).</summary>
    private static IEnumerable<string> MarksOf(FieldSymbol field, string mark) => field.Attributes.SelectMany(a => a.Type.Chain).Where(c => Folders.Bare(c.Name) == mark).Select(c => Folders.Of(c.Name));

    /// <summary>F10: the folders that declare a table, whose marks are the package's: one of such a name in another folder is an attribute of the program's own.</summary>
    private HashSet<string> TableFolders => tableFolders ??= [.. dataDeclared.Where(d => QueriedField(d) is not null).Select(d => Folders.Of(d.Name))];

    private HashSet<string>? tableFolders;

    private bool Marked(FieldSymbol field, string mark) => MarksOf(field, mark).Any(TableFolders.Contains);

    /// <summary>
    /// A table as the source of a query: the expression that gives it, whether <c>Scan()</c> behind it lets the query read every row, and the
    /// calls of <c>By(u => u.Age)</c> behind it, one of which names the index to go by.
    /// </summary>
    private sealed record QueriedTable(Expression Place, DataType Type, bool Scan, List<CallExpression> By)
    {
        public KurzType Key => Type.TypeArguments[0];

        public DataType Row => (DataType)Type.TypeArguments[1];
    }

    private QueriedTable? TableOf(Expression source)
    {
        var (inner, scan, by) = (Unwrap(source), false, new List<CallExpression>());
        while (inner is CallExpression { Callee: MemberAccess { Conditional: false } word, TypeArguments.Count: 0, Within: null } call)
        {
            if (word.Member == "Scan" && call.Arguments.Count == 0)
            {
                scan = true;
            }
            else if (word.Member == "By")
            {
                by.Add(call);
            }
            else
            {
                break;
            }

            inner = Unwrap(word.Target);
        }

        return Queried(inner) is { } table ? new QueriedTable(inner, table, scan, by) : null;

        DataType? Queried(Expression e) => Quietly(() => CheckExpression(e, null).Type).Value is DataType { TypeArguments: [_, DataType] } d && QueriedField(d.Symbol) is not null ? d : null;
    }

    /// <summary>A reading that changes nothing of what is known, with the errors that it found.</summary>
    private (T Value, List<Diagnostic> Found) Quietly<T>(Func<T> read)
    {
        var (known, moves) = (frame.Known, frame.Moves);
        Push(drops: true);
        var value = read();
        var found = Pop(commit: false);
        (frame.Known, frame.Moves) = (known, moves);
        return (value, found);
    }

    /// <summary>Q10: the first source of the query that is a table of a store.</summary>
    private Expression? FirstTable(WrittenQuery written) => written.Clauses.Select(Parser.SourceOf).OfType<Expression>().FirstOrDefault(s => TableOf(s) is not null);

    /// <summary>Q10: writes the query for the tables that it reads, where it reads one. False where it cannot be, which was reported.</summary>
    private bool WriteOverTable(KeywordExpression k, KurzType? expected, bool keepCases)
    {
        k.Expansion.ReadsAs(null);
        if (FirstTable(k.Written!) is null)
        {
            return true;
        }

        return TablesOf(k.Written!, null) is { } tables && new TableQuery(this, k, tables, expected, keepCases, null).Write();
    }

    /// <summary>Q10: the tables among the sources of the query, by their clauses; null where one cannot be read, or not beside <paramref name="first"/>, the first table of the query around it, which was reported.</summary>
    private Dictionary<Parser.Clause, QueriedTable>? TablesOf(WrittenQuery written, Expression? first)
    {
        var tables = new Dictionary<Parser.Clause, QueriedTable>(ReferenceEqualityComparer.Instance);
        foreach (var clause in written.Clauses)
        {
            if (Parser.SourceOf(clause) is not { } source || TableOf(source) is not { } table)
            {
                continue;
            }

            tables.Add(clause, table);
            if (!TableQuery.Knows(QueriedField(table.Type.Symbol)!.Type) || !table.Type.Symbol.Fields.Exists(f => f.Name == "Name" && Types.Same(f.Type, Types.String)))
            {
                NotSupported(clause.Line, $"`{table.Type.Symbol.Name}` as a table: its field with `[Queried]` or its name is not as a query needs them (Q10)");
                return null;
            }

            if (clause is Parser.FromClause { Second: { } two })
            {
                var field = table.Row.Symbol.ConstructorFields.Find(f => Marked(f, "KeyAttribute"));
                NotSupported(two.Line, $"two names over a table of a store: name the row alone, `{field?.Name ?? "the key"}` of it is the key (Q10)");
                return null;
            }

            if (table.Row.TypeArguments.Count > 0)
            {
                NotSupported(clause.Line, $"a query over a table whose rows are of the generic type `{table.Row}`: give them a `data` type of their own, without type parameters (Q10)");
                return null;
            }

            var name = Parser.NameOf(clause)!;
            if (Redeclares(name.Text, name.Line))
            {
                return null;
            }
        }

        return OfOneStore([.. first is null ? [] : new[] { first }, .. tables.Values.Select(t => t.Place)]) ? tables : null;
    }

    /// <summary>Q10: a query reads its tables at one moment, so all of them are fields of one value, <c>shop.Users</c> and <c>shop.Orders</c>.</summary>
    private bool OfOneStore(List<Expression> tables)
    {
        static string? Store(Expression table) => table is MemberAccess { Conditional: false, Target: var of } ? SourceOf(of) : null;
        var (first, one) = (tables[0], Store(tables[0]));
        if (tables.Skip(1).FirstOrDefault(t => one is null || Store(t) != one) is not { } other)
        {
            return true;
        }

        var (a, b) = (SourceOf(first) ?? "the first table", SourceOf(other) ?? "the second table");
        Add(Diagnostic.Error(ErrorIds.TwoStores, other.Line, $"`{a}` and `{b}` do not name two tables of one value, and a query reads one store at one moment (Q10)")
            with { OwnHelp = "name each of them as a field of one value, as `shop.Users` and `shop.Orders`" });
        return false;
    }

    /// <summary>The stores whose tables are known to be those of a block, or known not to be, where the code being checked stands.</summary>
    private readonly List<(LoopOverTable Loop, Frame In, bool InBlock)> stores = [];

    /// <summary>
    /// Q10: the loops of a <c>for</c> over a query over a table. Those of a block read a row and run the body with it, and the rows of any other
    /// table come from an actor as a list. The body stands in both, and once where a loop around it over the same store says which one it is.
    /// </summary>
    private void WriteLoopOverTable(Block block, WrittenLoop loop)
    {
        block.ReadsAs(null);
        if (FirstTable(loop.Query) is not { } first)
        {
            return;
        }

        var (query, at) = (loop.Query, block.Line);
        if (query.Over is not { } over)
        {
            var rows = new ForInStatement(at, loop.Variable.Text, loop.Variable.Line, query.Write(query.Clauses) with { Written = query }, loop.Body) { Label = loop.Label };
            over = new LoopOverTable(loop, rows, new Block(at, [rows], at), new Block(at, [], at));
            (over.Listed.WayOf, over.Streamed.WayOf, query.Over) = (over, over, over);
        }

        var table = TableOf(first)!;
        over.Streamed.ReadsAs(null);
        over.Store = StoreOf(table.Place);
        if (over.Store is { } store && stores.FindLast(s => ReferenceEquals(s.In, frame) && s.Loop.Store is { } o && ReferenceEquals(o.Root, store.Root) && o.Path == store.Path) is { Loop: { } around } known)
        {
            over.Names = around.Names;
            var streams = known.InBlock && Quietly(() => WriteOverTable((KeywordExpression)over.Collection.Collection, null, false)).Value;
            block.ReadsAs([streams ? over.Streamed : over.Listed]);
            return;
        }

        if (!IsPath(table.Place))
        {
            block.ReadsAs([over.Listed]);
            return;
        }

        if (over.Statements is null)
        {
            var (on, here, ways) = (query.Hidden("on"), query.Hidden("here"), query.Hidden("known"));
            over.Names = (here, ways);
            var field = QueriedField(table.Type.Symbol)!.Name;
            NameExpression Name(string of) => new(at, of);
            AssignOrDeclare Let(string of, Expression value) => new(at, of, value) { Query = new QueryLet("row", []) };
            BinaryExpression IsNull(string of) => new(at, TokenKind.EqualEqual, Name(of), new NullLiteral(at));
            over.Statements =
            [
                Let(on, new MemberAccess(at, SyntaxCopy.Copy(table.Place, (_, _) => null), field, false) { OfQuery = true }),
                Let(here, new CallExpression(at, new MemberAccess(at, Name(on), "Here", false), [], [])),
                Let(ways, new CallExpression(at, new MemberAccess(at, Name(on), "Known", false), [], [])),
                new IfStatement(at, new BinaryExpression(at, TokenKind.BarBar, IsNull(here), IsNull(ways)), over.Listed, over.Streamed),
            ];
        }

        block.ReadsAs(over.Statements);
    }

    /// <summary>One of the two ways of a <c>for</c> over a table. The body of the second is a copy, whose errors and warnings are those of the first.</summary>
    private Flow CheckWay(Block block, LoopOverTable loop)
    {
        var streams = ReferenceEquals(block, loop.Streamed);
        stores.Add((loop, frame, streams));

        Push(drops: streams && loop.Fails);
        var flow = CheckStatements(block);
        var found = Pop(commit: !streams);
        if (!streams)
        {
            loop.Fails = found.Exists(d => d.IsError);
        }
        else if (!loop.Fails)
        {
            found.Where(d => d.IsError).ToList().ForEach(Add);
        }

        stores.RemoveAt(stores.Count - 1);
        return flow;
    }

    /// <summary>O3, O9: the cases of a query over a table leave the code around it as those of a call; false where it does not list one of them, which was reported.</summary>
    private bool LeaveQuery(IReadOnlyList<KurzType> cases, int line)
    {
        Push();
        Propagate(cases, line);
        var found = Pop(commit: false);
        found.ForEach(d => Add(d with { OwnHelp = $"handle it behind the query, `(from ...) else {{ {(cases.Count == 1 ? $"{cases[0]} f => " : string.Empty)}... }}`" }));
        return found.Count == 0;
    }

    /// <summary>Whether the text is a path of fields, which gives the same value where it is read twice.</summary>
    private static bool IsPath(Expression e) => e is NameExpression or ThisExpression || (e is MemberAccess { Conditional: false } m && IsPath(m.Target));

    /// <summary>The variable that the path to a table starts at, where nothing changes it, and the path to the value that holds the table.</summary>
    private (object Root, string Path)? StoreOf(Expression table)
    {
        if (table is not MemberAccess { Conditional: false, Target: var of } || !IsPath(of) || SourceOf(of) is not { } path)
        {
            return null;
        }

        var root = of;
        while (root is MemberAccess m)
        {
            root = m.Target;
        }

        return root is NameExpression n && Lookup(n.Name, capture: false).Variable is { Mut: false, Type: not ClassType } v ? (v, path) : null;
    }

    /// <summary>One query over tables of a store: what of its conditions names the keys to read of each, and the statements that read them.</summary>
    private sealed class TableQuery
    {
        /// <summary>What the statements of a query over a table rest on. Two checkers that read one program have a symbol each for a type of it.</summary>
        private sealed record Resting(Checker By, bool Keeps, bool Unplaced, IReadOnlyList<KurzType> Types)
        {
            /// <summary>Whether the statements end as these do, whatever the types.</summary>
            public bool IsForm(object other) => other is Resting o && o.Keeps == Keeps && o.Unplaced == Unplaced;

            public bool Same(object other) => other is Resting o && IsForm(o) && ReferenceEquals(o.By, By) && o.Types.Count == Types.Count
                && Types.Zip(o.Types).All(t => Semantics.Types.Same(t.First, t.Second));
        }

        private enum Asks
        {
            Nothing,
            Equal,
            Null,
            NotNull,
            From,
            Behind,
            Before,
            UpTo,

            /// <summary><c>u.Name.StartsWith(s)</c>, both ends of a range.</summary>
            Begins,
        }

        /// <summary>
        /// A table that the query reads: the name of its row, the variable that holds the table's name, and by field the variable that holds the
        /// row's. The row of a <c>join o?</c> can be null, so its fields are read of the row alone.
        /// </summary>
        private sealed class Rows(Token row, QueriedTable table, string named, bool optional)
        {
            public Token Row => row;

            public QueriedTable Table => table;

            public string Named => named;

            public bool Optional => optional;

            /// <summary>Q3: of a <c>join</c> its clause, whose <c>Inner</c> reads the row itself.</summary>
            public Parser.JoinClause? Join { get; set; }

            /// <summary>Q3: the row's side of its <c>on</c> with the fields as the variables that hold them, and the <c>on</c> as a condition.</summary>
            public Expression? Inner { get; set; }

            public Test? On { get; set; }

            /// <summary>Q11: the rows that the conditions name, null for all of them, and whether they are read once into a list.</summary>
            public Way? Way { get; set; }

            /// <summary>Q11: the ways that go before <see cref="Way"/>, each where its condition asks for something, <c>city == null || u.City == city</c>, which the query knows as it runs.</summary>
            public List<Way> Picks { get; } = [];

            /// <summary>What the rows are asked for by.</summary>
            public IEnumerable<Ask> By => Picks.SelectMany(p => p.By).Concat(Way?.By ?? []).Distinct();

            public bool Listed { get; set; }

            public Dictionary<FieldSymbol, string> NameOf { get; } = [];

            public IEnumerable<string> Names => NameOf.Values.Append(row.Text);
        }

        /// <summary>A part of a <c>where</c> between two <c>&amp;&amp;</c>, or the <c>on</c> of a <c>join</c>: whether it names no row, and what it asks of which tables.</summary>
        private sealed class Test(Expression condition, int line, bool free)
        {
            public Expression Condition => condition;

            public int Line => line;

            public bool Free => free;

            public List<Ask> Asks { get; } = [];
        }

        /// <summary>
        /// Q11: which values a condition asks a field for; <paramref name="Pairs"/> for an <c>on</c>, where null is no partner of null, and
        /// <paramref name="OfKey"/> for the key of the row that a <c>Ref</c> names (Q14).
        /// </summary>
        private sealed record Ask(Test Of, Rows Rows, FieldSymbol Field, Asks Kind, Expression? Value = null, bool Pairs = false, bool OfKey = false)
        {
            /// <summary>The type of the value where it is an integer with values that the field's type does not have.</summary>
            public KurzType? Wide { get; init; }

            /// <summary><c>ids.Contains(u.Id)</c>, <c>u.Age == 3 || u.Age == 4</c>: the value is a list of values, and the type of one.</summary>
            public KurzType? OneOf { get; init; }

            /// <summary><c>city == null || u.City == city</c>: the condition in front, which names no row and where it holds asks for nothing.</summary>
            public Expression? Unless { get; init; }

            public bool IsEqual => Kind is Asks.Equal or Asks.Null;
        }

        /// <summary>The rows to go over: by the index of <paramref name="Field"/>, or by the keys where it is the key or null.</summary>
        private sealed record Way(FieldSymbol? Field, List<Ask> By)
        {
            public Ask? Equal => By.Find(t => t.IsEqual);

            public Ask? Low => By.Find(IsLow);

            // the lower end stands in front of the upper one, and a text's beginning can be either
            public Ask? High => By.FindLast(IsHigh);

            /// <summary>Whether each row of the way holds what this asks. The beginning of a text does it with both of its ends alone.</summary>
            public bool Holds(Ask a) => a.Unless is null && (a.Kind != Asks.Begins || (ReferenceEquals(Low, a) && ReferenceEquals(High, a)));

            public static bool IsLow(Ask a) => a.Kind is Asks.From or Asks.Behind or Asks.Begins;

            public static bool IsHigh(Ask a) => a.Kind is Asks.Before or Asks.UpTo or Asks.Begins;
        }

        private readonly Checker checker;
        private readonly KeywordExpression query;
        private readonly WrittenQuery written;
        private readonly KurzType? expected;
        private readonly bool keepCases;
        private readonly int line;

        /// <summary>The clauses of the query with the names of variables in the place of the rows' fields; a table's own is its <see cref="Rows"/>.</summary>
        private readonly List<object> parts = [];
        private readonly List<Rows> tables = [];

        /// <summary>By the name of a variable, of one that holds a field and of a <c>let</c> that is the field alone, the field.</summary>
        private readonly Dictionary<string, (Rows Of, FieldSymbol Field)> fieldOf = new(StringComparer.Ordinal);

        private readonly HashSet<string> keyNames = new(StringComparer.Ordinal); // of `fieldOf`, the names that a `let` gave to the key of a `Ref`

        /// <summary>By the name of a variable that holds a <c>Ref</c>, a field's, a <c>let</c>'s or the key's of a group, the type of the row that it names.</summary>
        private readonly Dictionary<string, DataType> refs = new(StringComparer.Ordinal);

        /// <summary>By that variable, and the field of the row that it names or null for the row itself, the variable that holds it: null where <c>?.</c> found no <c>Ref</c>.</summary>
        private readonly Dictionary<(string Ref, FieldSymbol? Field, bool OrNull), string> looked = [];

        /// <summary>By the type of the rows, what looks one of them up in its table.</summary>
        private readonly Dictionary<DataType, string> looks;
        private readonly Dictionary<string, string> nameOfLook;

        /// <summary>The variables that hold the names of tables, each with the table.</summary>
        private readonly List<(string Of, Expression Place)> named;
        private readonly List<Diagnostic> problems;

        /// <summary>The names that the clauses declare, which hold another value for each row.</summary>
        private readonly HashSet<string> ofRow = new(StringComparer.Ordinal);

        /// <summary>Statements in front of the query's code, each a part of an instance around it, which does not cross into another actor.</summary>
        private readonly List<Statement> front;
        private readonly Dictionary<string, string> taken;

        /// <summary>The query that this one stands in, on whose state it runs, in a clause of its own; null for the outermost one.</summary>
        private readonly TableQuery? outer;

        /// <summary>By their place in the clauses, with every table whole, the queries inside this one that read tables themselves.</summary>
        private readonly Dictionary<Expression, TableQuery> inner = new(ReferenceEqualityComparer.Instance);
        private KeywordExpression? planned;

        /// <summary>The types that the plan was made by, in its order, those of the tables among them.</summary>
        private readonly List<KurzType> rests;

        /// <summary>The queries inside whose tables cannot be read, which was reported.</summary>
        private readonly List<KeywordExpression> refused;

        /// <summary>Q15: the word of a query that changes the rows it finds; null for every other one.</summary>
        private readonly Parser.EndClause? change;
        private readonly string inside;
        private readonly string ways;
        private readonly ClassType place;

        public TableQuery(Checker checker, KeywordExpression query, Dictionary<Parser.Clause, QueriedTable> of, KurzType? expected, bool keepCases, TableQuery? outer)
        {
            (this.checker, this.query, this.expected, this.keepCases, this.outer) = (checker, query, expected, keepCases, outer);
            written = query.Written!;
            line = written.Line;
            (inside, ways) = outer is null ? (written.Hidden("inside"), written.Hidden("ways")) : (outer.inside, outer.ways);
            (front, taken, named, problems) = (outer?.front ?? [], outer?.taken ?? new(StringComparer.Ordinal), outer?.named ?? [], outer?.problems ?? []);
            (refused, rests) = (outer?.refused ?? [], outer?.rests ?? []);
            (looks, nameOfLook) = (outer?.looks ?? [], outer?.nameOfLook ?? new(StringComparer.Ordinal));
            foreach (var clause in written.Clauses)
            {
                ofRow.UnionWith(NamesOf(clause));
                if (of.TryGetValue(clause, out var table))
                {
                    named.Add((written.Hidden("name"), table.Place));
                    tables.Add(new Rows(Parser.NameOf(clause)!, table, named[^1].Of, clause is Parser.JoinClause { Optional: true }));
                    rests.AddRange([table.Key, table.Row]);
                }
            }

            place = (ClassType)QueriedField(tables[0].Table.Type.Symbol)!.Type;
            var next = 0;
            foreach (var clause in written.Clauses)
            {
                if (clause is Parser.EndClause { Word: "delete" or "update" } end)
                {
                    change = end;
                    parts.AddRange(ChangeOf(end));
                    continue;
                }

                if (!of.ContainsKey(clause))
                {
                    var part = WrittenQuery.Copy(clause, e => SyntaxCopy.Copy(e, Read));
                    parts.Add(part);
                    foreach (var (name, value) in part switch
                    {
                        Parser.LetClause l => [(l.Name.Text, l.Value)],
                        Parser.GroupClause g => g.Keys.Select(k => (k.Name, k.Key)),
                        _ => Array.Empty<(string, Expression)>(),
                    })
                    {
                        if (Unwrap(value) is NameExpression held && NamedIn(held.Name) is { } to)
                        {
                            refs[name] = to;
                        }
                    }

                    continue;
                }

                var rows = tables[next++];
                parts.Add(rows);
                if (clause is Parser.JoinClause j)
                {
                    whole = rows;
                    rows.Join = j with { Outer = SyntaxCopy.Copy(j.Outer, Read), Inner = SyntaxCopy.Copy(j.Inner, Read) };
                    (whole, single) = (null, rows);
                    rows.Inner = SyntaxCopy.Copy(j.Inner, Read);
                    single = null;
                }
            }
        }

        /// <summary>
        /// Q15: what stands in the place of <c>delete</c> or <c>update</c>, so that the query finds rows as any other does: a <c>select</c> of the
        /// key of each row that goes, or of its key and the row that takes its place, which the package makes and the store changes together.
        /// </summary>
        private IEnumerable<Parser.Clause> ChangeOf(Parser.EndClause end)
        {
            var (at, r) = (end.Line, tables[0]);
            if (!KnowsChanges(place) || r.Table.Row.Symbol.ConstructorFields.FirstOrDefault(f => IsKey(r, f)) is not { } field)
            {
                problems.Add(Diagnostic.NotSupported(at, $"`{end.Word}` at the end of a query over `{r.Table.Type.Symbol.Name}`, which does not say how its rows are changed: change them by its own calls (Q15)"));
                yield break;
            }

            var key = SyntaxCopy.Copy(new MemberAccess(at, Name(at, r.Row.Text), field.Name, false), Read);
            if (end.Value is not { } value)
            {
                yield return new Parser.SelectClause(at, Call(at, Name(at, inside), "Goes", [r.Table.Key], key));
                yield break;
            }

            if (KeySet(value, r.Row.Text, field.Name) is { } set)
            {
                problems.Add(Diagnostic.Error(ErrorIds.UpdateKey, set.Line, $"`{field.Name}` is the key of `{r.Row.Text}`, which an `update` does not change (Q15)")
                    with { OwnHelp = "delete the row, and put another one with the other key" });
                yield break;
            }

            var now = written.Hidden("new");
            yield return new Parser.ValueClause(new Parser.TableValue(at, now, new ReadType(at, r.Table.Row), SyntaxCopy.Copy(value, Read)) { NewRow = true });
            yield return new Parser.SelectClause(at, Call(at, Name(at, inside), "Comes", [r.Table.Key, r.Table.Row], Name(at, r.Named), Name(at, ways), key, Name(at, now)));
        }

        /// <summary>Q15: where the value of an <c>update</c>, the row with other fields, gives it another key.</summary>
        private static FieldAssignment? KeySet(Expression value, string row, string key)
        {
            switch (Unwrap(value))
            {
                case ConditionalExpression c:
                    return KeySet(c.Then, row, key) ?? KeySet(c.Else, row, key);
                case WithExpression w:
                    Expression of = w;
                    FieldAssignment? set = null;
                    while (of is WithExpression one)
                    {
                        set = one.Assignments.FirstOrDefault(a => a.Field == key) ?? set;
                        of = Unwrap(one.Target);
                    }

                    return of is NameExpression n && n.Name == row ? set : null;
                default:
                    return null;
            }
        }

        /// <summary>The names that a clause declares for the clauses behind it.</summary>
        private static IEnumerable<string> NamesOf(Parser.Clause clause) => clause switch
        {
            Parser.FromClause f => f.Second is { } second ? [f.Name.Text, second.Text] : [f.Name.Text],
            Parser.JoinClause j => [j.Name.Text],
            Parser.LetClause l => [l.Name.Text],
            Parser.GroupClause g => [.. g.Keys.Select(k => k.Name), .. g.Values.Select(v => v.Name)],
            Parser.TableClause t => [t.Name.Text, .. t.Reads.Select(r => r.Name)],
            Parser.ReadsClause r => r.Reads.Select(v => v.Name),
            _ => [],
        };

        // ---- the types of the package ---------------------------------------------------------------------------------------

        /// <summary>Whether a type is the one of the package with this name, in whatever folder the package stands (F10).</summary>
        private static bool IsOf(KurzType type, string name) => type is DataType d && Folders.Bare(d.Symbol.Name) == name;

        /// <summary>Whether a type has the calls that the statements make: the package's part of what this class writes.</summary>
        public static bool Knows(KurzType place) =>
            Result(place, "Here") is { } here && Types.NonNull(here) is ClassType inside && Result(inside, "RowsFrom") is not null && Result(inside, "RowsFromBy") is not null
            && Result(place, "Known") is { } known && Types.NonNull(known) is not null
            && Result(place, "Asked") is ActorType actor && actor.Symbol.Methods.TryGetValue("Ask", out var asks) && asks[0].ReturnType is UnionType { Cases: var cases }
            && cases.Count == 3 && cases.Any(c => IsOf(c, "Waits")) && cases.Any(c => IsOf(c, "StoreFailed"));

        /// <summary>Q15: whether the package says how the rows that a query finds are changed, in a block and by an actor of the store.</summary>
        private static bool KnowsChanges(KurzType place) =>
            Types.NonNull(Result(place, "Here")!) is { } inside && Result(inside, "Goes") is not null && Result(inside, "Comes") is not null
            && Result(place, "Change") is not null && Result(place, "Lasts") is not null
            && Result(place, "Asked") is ActorType actor && actor.Symbol.Methods.TryGetValue("Change", out var changes) && changes[0].ReturnType is UnionType { Cases: var cases }
            && cases.Count == 4 && cases[0] is DataType { TypeArguments: [DataType] } && cases.Any(c => IsOf(c, "Unsure"));

        private static KurzType? Result(KurzType type, string method) => type is ClassType c && c.Symbol.Methods.TryGetValue(method, out var of) ? of[0].ReturnType : null;

        private FunctionSymbol OfPlace(string method) => place.Symbol.Methods[method][0];

        private ClassType Inside => (ClassType)Types.NonNull(OfPlace("Here").ReturnType)!;

        private KurzType Ways => Types.NonNull(OfPlace("Known").ReturnType)!;

        private IReadOnlyList<KurzType> Asked => ((UnionType)((ActorType)OfPlace("Asked").ReturnType).Symbol.Methods["Ask"][0].ReturnType).Cases;

        private KurzType Case(string of) => Asked.First(c => IsOf(c, of));

        // ---- the parts of the statements ------------------------------------------------------------------------------------

        private static NameExpression Name(int at, string of) => new(at, of);

        private static CallExpression Call(int at, Expression on, string method, IReadOnlyList<KurzType> types, params Expression[] values) =>
            new(at, new MemberAccess(at, on, method, false), [.. types.Select(t => new ReadType(at, t))], [.. values.Select(v => new Argument(at, null, ArgumentWord.None, v))]);

        private static IntegerLiteral Number(int at, int value) => new(at, new IntegerLiteralValue(value.ToString(System.Globalization.CultureInfo.InvariantCulture), 10, string.Empty));

        private static StringLiteral Text(int at, string value) => new(at, [new TextSegment(value)]);

        private static AssignOrDeclare Let(int at, string of, Expression value) => new(at, of, value) { Query = new QueryLet("row", []) };

        private static VariableDeclaration Held(int at, string of, KurzType type, Expression? value, Modifiers words = Modifiers.None) =>
            new(at, words, new ReadType(at, type), of, value) { Slot = true };

        private static BinaryExpression Is(int at, Expression value, bool isNull) => new(at, isNull ? TokenKind.EqualEqual : TokenKind.NotEqual, value, new NullLiteral(at));

        /// <summary>O3: whether the query gives its value and its cases together, <paramref name="all"/>, as a call does where a type that lists them is wanted.</summary>
        private bool Keeps(KurzType all) => keepCases && (expected is null || Types.KeepsCases(expected, all));

        /// <summary>O4: whether the query is read before its place is known, an argument of a generic function, which keeps its cases or takes its value as of a call.</summary>
        private bool Unplaced => keepCases && expected is null;

        /// <summary>Q15: what an actor of the store says of a change, with what the caller waits for, and what of it the package says to the program.</summary>
        private DataType Served => (DataType)((UnionType)((ActorType)OfPlace("Asked").ReturnType).Symbol.Methods["Change"][0].ReturnType).Cases[0];

        private KurzType Unsure => ((UnionType)((ActorType)OfPlace("Asked").ReturnType).Symbol.Methods["Change"][0].ReturnType).Cases.First(c => IsOf(c, "Unsure"));

        private CallExpression Says(Expression said) => Call(line, said, change!.Word == "delete" ? "Deleted" : "Updated", [tables[0].Table.Row]) with { OfQuery = true };

        /// <summary>Q15: the count of the rows, and the cases that a <c>Delete</c> or a <c>Put</c> of such a row has.</summary>
        private KurzType AllSaid()
        {
            var said = written.Hidden("said");
            var (type, _) = checker.Quietly(() =>
            {
                checker.PushScope();
                Known(said, Served.TypeArguments[0]);
                var read = checker.CheckExpression(Says(Name(line, said)), null, keepCases: true);
                checker.PopScope();
                return read.Type;
            });
            return Types.Union([.. type is UnionType { Named: null } u ? u.Cases : [type], Case("StoreFailed"), Unsure]);
        }

        private void Known(string of, KurzType type)
        {
            checker.Declare(of, type, false, VariableKind.Local, line, new object());
            checker.frame.Scope.Variables[of].Read = true;
        }

        // ---- the clauses ----------------------------------------------------------------------------------------------------

        public bool Write()
        {
            if (problems.Count > 0 || refused.Count > 0)
            {
                problems.ForEach(checker.Add);
                return false;
            }

            // each table whole, so that the type of the result, the types of the values and the errors of the clauses are known
            var probe = Whole(Looks());
            var (typed, found) = checker.Quietly(() =>
            {
                checker.PushScope();
                Known(inside, Inside);
                Known(ways, Ways);
                named.ForEach(t => Known(t.Of, Types.String));
                front.ForEach(s => checker.CheckStatement(s));
                var read = checker.CheckExpression(probe, change is null ? expected : null);
                checker.PopScope();
                return read;
            });
            var errors = found.Where(d => d.IsError && d.Id != ErrorIds.UnlistedCase).ToList();
            if (errors.Count > 0 || typed.IsError)
            {
                if (errors.Count == 0)
                {
                    var lacking = found.Where(d => d.IsNotSupported).ToList();
                    lacking.ForEach(checker.Add);
                    if (lacking.Count == 0)
                    {
                        checker.NotSupported(line, "this query over a table of a store: write its clauses over a list of the rows (Q10)");
                    }
                }

                errors.ForEach(checker.Add);
                return false;
            }

            var all = change is null ? Types.Union([typed.Type, Case("StoreFailed")]) : AllSaid();
            if (query.Handled is null && !Keeps(all))
            {
                // O3, O9: the case leaves the code around the query as that of a call, and is reported once, whatever calls the query is made of
                if (checker.Quietly(() => checker.LeaveQuery(change is null ? [Case("StoreFailed")] : [.. ((UnionType)all).Cases.Skip(1)], line)).Found.Find(d => d.IsError) is { } unlisted)
                {
                    checker.Add(unlisted);
                    return false;
                }
            }

            var clauses = Clauses(Looks());
            var on = new Resting(checker, Keeps(all), Unplaced, [typed.Type, all, .. rests]);
            var last = written.Forms.Find(f => on.Same(f.On));
            if (last.On is null)
            {
                last = (on, Around(written.Write(clauses), typed.Type, all), written.Over is { } over ? Streamed(over, clauses) : []);
                written.Forms.RemoveAll(f => on.IsForm(f.On));
                written.Forms.Add(last);
            }

            query.Expansion.ReadsAs(last.Statements);
            written.Over?.Streamed.ReadsAs(last.Streamed);
            return true;
        }

        /// <summary>
        /// Q10: the query's loops in the block that they read, with a copy of the loop's body inside. What a clause takes from the code around the
        /// query is copied in front, as a function that runs in an actor takes it, so that the body changes no condition.
        /// </summary>
        private List<Statement> Streamed(LoopOverTable loop, List<Parser.Clause> clauses)
        {
            var copies = new Dictionary<string, string>(StringComparer.Ordinal);
            var own = clauses.ConvertAll(c => WrittenQuery.Copy(c, e => SyntaxCopy.Copy(e, (x, _) => x is NameExpression n && CopyOf(n.Name) is { } copy ? Name(n.Line, copy) : null)));
            return
            [
                .. SyntaxCopy.Copy(new Block(line, front, line), (_, _) => null).Statements,
                .. named.Select(t => Let(line, t.Of, new MemberAccess(line, SyntaxCopy.Copy(t.Place, (_, _) => null), "Name", false))),
                Held(line, inside, Inside, Name(line, loop.Names.Here)),
                Held(line, ways, Ways, Name(line, loop.Names.Ways)),
                .. copies.Select(c => Let(line, c.Value, Name(line, c.Key))),
                written.Write(own, loop.Loop, SyntaxCopy.Copy(loop.Loop.Body, (_, _) => null)),
            ];

            string? CopyOf(string name)
            {
                if (!copies.TryGetValue(name, out var copy) && !IsOfRow(name) && checker.Lookup(name, capture: false).Variable is { Mut: true })
                {
                    copies[name] = copy = written.Hidden("held");
                    checker.tableNames[copy] = name;
                }

                return copy;
            }
        }

        /// <summary>While the <c>on</c> of a <c>join</c> is copied: the table whose fields stay those of the row, and the optional one whose fields do not.</summary>
        private Rows? whole;
        private Rows? single;

        /// <summary>The query with every table read whole.</summary>
        private KeywordExpression Whole(IEnumerable<Parser.Clause> first) => written.Write([.. first, .. parts.SelectMany(p => p switch
        {
            Rows { Join: null } r => [Over(r, new Way(null, []), back: false, Bounds([]))],
            Rows r => Joined(r, new Way(null, []), []),
            _ => WithReads((Parser.Clause)p),
        })]);

        /// <summary>The query by its plan, and the queries inside it by theirs.</summary>
        private KeywordExpression Planned(IEnumerable<Parser.Clause> first) => written.Write(Clauses(first));

        private List<Parser.Clause> Clauses(IEnumerable<Parser.Clause> first)
        {
            List<Parser.Clause> clauses = [.. first, .. Plan()];
            return inner.Count == 0 ? clauses : clauses.ConvertAll(c => WrittenQuery.Copy(c, e => SyntaxCopy.Copy(e, (x, _) =>
                inner.TryGetValue(x, out var query) ? SyntaxCopy.Copy(query.planned ??= query.Planned([]), (_, _) => null) : null)));
        }

        /// <summary>A copy of an expression that stands at a second place, but for the queries in it, which have their plan last.</summary>
        private Expression Anew(Expression e) => SyntaxCopy.Copy(e, (x, _) => inner.ContainsKey(x) ? x : null);

        /// <summary>A query in a clause of this one, over tables of the same store: it reads the state that this one reads.</summary>
        private KeywordExpression? Inner(KeywordExpression k)
        {
            if (checker.FirstTable(k.Written!) is null)
            {
                return null;
            }

            if (k.Handled is not null)
            {
                problems.Add(Diagnostic.NotSupported(k.Line, "`else` behind a query within one over a table of a store: a table that cannot be read ends both, so write it behind the outer one (Q10)"));
                return null;
            }

            if (k.Written!.Clauses[^1] is Parser.EndClause { Word: "delete" or "update" } changes)
            {
                problems.Add(Diagnostic.NotSupported(changes.Line, $"`{changes.Word}` in a query within one over a table of a store: write the change as a statement of its own, in a `for` over the outer one (Q15)"));
                return null;
            }

            if (checker.TablesOf(k.Written!, named[0].Place) is not { } of)
            {
                refused.Add(k);
                return null;
            }

            var query = new TableQuery(checker, k, of, null, false, this);
            var whole = query.Whole([]);
            inner.Add(whole, query);
            return whole;
        }

        /// <summary>
        /// A field of the row becomes the variable that holds it. A part of an instance around the query is read in front of it, since the instance
        /// does not cross into the actor that runs the query: <c>this.Limit</c>, and <c>settings.Limit</c> of a class.
        /// </summary>
        private Expression? Read(Expression e, Func<Expression, Expression> copy)
        {
            if (e is KeywordExpression { Written: not null } within)
            {
                return Inner(within);
            }

            return OfAnyRows(e, copy) ?? OfInstance(e);
        }

        /// <summary>The variable that holds a field of a row of this query or of one around it; null for anything else, for which nothing is written.</summary>
        private Expression? OfAnyRows(Expression e, Func<Expression, Expression> copy)
        {
            for (var around = this; around is not null; around = around.outer)
            {
                if (around.OfRows(e, copy) is { } of)
                {
                    return of;
                }
            }

            return null;
        }

        private Expression? OfRows(Expression e, Func<Expression, Expression> copy)
        {
            if (e is MemberAccess { Member: not "Key" } of && RefOf(of.Target) is { } by && Looked(by, of) is { } found)
            {
                return found;
            }

            if (e is MemberAccess { Target: NameExpression { Name: var row }, Conditional: false } m && tables.Find(t => t.Row.Text == row) is { } rows)
            {
                return !ReferenceEquals(rows, whole) && (!rows.Optional || ReferenceEquals(rows, single)) && rows.Table.Row.Symbol.ConstructorFields.Find(f => f.Name == m.Member) is { } field
                    ? Name(m.Line, NameOf(rows, field)) : null;
            }

            return null;
        }

        private NameExpression? OfInstance(Expression e)
        {
            if (Path(e) is not { } path)
            {
                return null;
            }

            if (!taken.TryGetValue(path, out var held))
            {
                var (type, errors) = checker.Quietly(() => checker.CheckExpression(e, null).Type);
                if (errors.Exists(d => d.IsError) || type is ErrorType or ClassType || Types.IsVoid(type))
                {
                    return null;
                }

                taken[path] = held = written.Hidden("held");
                checker.tableNames[held] = path;
                front.Add(Let(e.Line, held, SyntaxCopy.Copy(e, (_, _) => null)));
            }

            return Name(e.Line, held);
        }

        /// <summary>The text of a path of fields that starts at an instance around the query; null for anything else.</summary>
        private string? Path(Expression e)
        {
            var fields = 0;
            var root = e;
            for (; root is MemberAccess { Conditional: false } m; root = m.Target)
            {
                fields++;
            }

            var starts = root switch
            {
                ThisExpression => fields > 0,
                NameExpression n when IsOfRow(n.Name) => false,
                NameExpression n => checker.Lookup(n.Name, capture: false).Variable is { } v ? fields > 0 && v.Type is ClassType : checker.ImplicitField(n.Name) is not null || checker.ImplicitPropertyOf(n.Name) is not null,
                _ => false,
            };
            return starts ? SourceOf(e) : null;
        }

        private bool IsOfRow(string name) => ofRow.Contains(name) || (outer?.IsOfRow(name) ?? false);

        /// <summary>Q14: the type of the row that a variable's <c>Ref</c> names, a variable of a query around this one too.</summary>
        private DataType? NamedIn(string of) => refs.GetValueOrDefault(of) ?? outer?.NamedIn(of);

        private string NameOf(Rows rows, FieldSymbol field)
        {
            if (!rows.NameOf.TryGetValue(field, out var of))
            {
                rows.NameOf[field] = of = written.Hidden("field");
                fieldOf[of] = (rows, field);
                Held(of, field.Type, $"{rows.Row.Text}.{field.Name}");
            }

            return of;
        }

        private void Held(string of, KurzType type, string shown)
        {
            ofRow.Add(of);
            checker.tableNames[of] = shown;
            if ((Types.NonNull(type) ?? type) is DataType { TypeArguments: [DataType to] } named && IsOf(named, "Ref"))
            {
                refs[of] = to;
            }
        }

        // ---- the row that a `Ref` names -------------------------------------------------------------------------------------

        /// <summary>Q14: the variable that holds the <c>Ref</c> that an expression of the query gives, a field of a row or of a row that is named itself; null for any other.</summary>
        private string? RefOf(Expression e) => (Unwrap(e) is MemberAccess m ? OfAnyRows(m, x => x) : Unwrap(e)) is NameExpression n && refs.ContainsKey(n.Name) ? n.Name : null;

        /// <summary>Q14: <c>o.Buyer.City</c>, a field of the row that a <c>Ref</c> names, or that row where it is asked for anything else that its type has.</summary>
        private Expression? Looked(string by, MemberAccess m)
        {
            var to = refs[by];
            var field = to.Symbol.ConstructorFields.Find(f => f.Name == m.Member);
            if (field is null && !to.Symbol.Methods.ContainsKey(m.Member) && !to.Symbol.Fields.Exists(f => f.Name == m.Member))
            {
                return null; // no name of the row, which the reading of the clause reports
            }

            var shown = checker.tableNames.GetValueOrDefault(by, by);
            if (!looks.ContainsKey(to) && !Finds(to, m.Line, shown))
            {
                return null;
            }

            if (!looked.TryGetValue((by, field, m.Conditional), out var of))
            {
                looked[(by, field, m.Conditional)] = of = written.Hidden(field is null ? "named" : "field");
                Held(of, field?.Type ?? to, field is null ? shown : $"{shown}{(m.Conditional ? "?." : ".")}{field.Name}");
            }

            return field is null ? new MemberAccess(m.Line, Name(m.Line, of), m.Member, m.Conditional) : Name(m.Line, of);
        }

        /// <summary>Q14: whether the store has the table of the rows that a <c>Ref</c> names, one field of the value that the query's own tables are fields of.</summary>
        private bool Finds(DataType to, int at, string shown)
        {
            var store = named[0].Place is MemberAccess { Conditional: false, Target: var of } ? of : null;
            var type = store is null ? null : checker.Quietly(() => checker.CheckExpression(store, null).Type).Value as DataType;
            var one = type?.Symbol.ConstructorFields.Where(f => f.Type is DataType { TypeArguments: [_, var row] } d && QueriedField(d.Symbol) is not null && Types.Same(row, to)).ToList();
            if (one is not [var table] || Result(Inside, "Named") is null || to.TypeArguments.Count > 0)
            {
                var refusal = Diagnostic.NotSupported(at, $"a field of the row that `{shown}` names, where the query's own table is no field of a store with one table of `{to}`: `join` that table on the `Ref` (Q14)");
                if (!problems.Contains(refusal))
                {
                    problems.Add(refusal); // the whole path is asked for first, and then its front
                }

                return false;
            }

            var place = new MemberAccess(line, store!, table.Name, false);
            var same = named.Find(n => SourceOf(n.Place) == SourceOf(place)).Of;
            if (same is null)
            {
                named.Add((same = written.Hidden("name"), place));
            }

            looks[to] = written.Hidden("look");
            nameOfLook[looks[to]] = same;
            return true;
        }

        private FieldSymbol KeyOf(DataType row) => row.Symbol.ConstructorFields.First(f => checker.Marked(f, "KeyAttribute"));

        /// <summary>Q14: what looks a row up, one for each table, in front of the loops: it has the row that it found last.</summary>
        private IEnumerable<Parser.Clause> Looks() => looks.Select(l => new Parser.ValueClause(new Parser.TableValue(line, l.Value, null,
            Call(line, Name(line, inside), "Named", [KeyOf(l.Key).Type, l.Key], Name(line, nameOfLook[l.Value]), Name(line, ways)))));

        /// <summary>Q14: what the clauses behind these variables read of the rows that they name.</summary>
        private IEnumerable<Parser.TableValue> LookedBy(IReadOnlyCollection<string> variables, int at)
        {
            foreach (var ((by, field, orNull), of) in looked.Where(l => variables.Contains(l.Key.Ref)))
            {
                var key = new MemberAccess(at, Name(at, by), "Key", false);
                var look = Name(at, looks[refs[by]]);
                Expression value = field is null ? Call(at, look, "Row", [], key) : Call(at, look, "Field", [field.Type], key, Number(at, refs[by].Symbol.ConstructorFields.IndexOf(field)));
                yield return new Parser.TableValue(at, of, null, orNull ? new ConditionalExpression(at, Is(at, Name(at, by), isNull: true), new NullLiteral(at), value) : value);
                foreach (var behind in LookedBy([of], at))
                {
                    yield return behind;
                }
            }
        }

        /// <summary>The clause, and behind a <c>let</c> or a <c>group by</c> with a <c>Ref</c> what is read of the row that it names.</summary>
        private IEnumerable<Parser.Clause> WithReads(Parser.Clause clause) =>
            clause is Parser.LetClause or Parser.GroupClause && LookedBy([.. NamesOf(clause)], clause.Line).ToList() is { Count: > 0 } reads ? [clause, new Parser.ReadsClause(clause.Line, reads)] : [clause];

        // ---- which rows are read --------------------------------------------------------------------------------------------

        private bool IsKey(Rows r, FieldSymbol f) => checker.Marked(f, "KeyAttribute") && Types.Same(f.Type, r.Table.Key);

        public static bool IsRef(FieldSymbol f) => IsOf(Types.NonNull(f.Type) ?? f.Type, "Ref");

        private bool IsUnique(FieldSymbol f) => checker.Marked(f, "UniqueAttribute");

        private bool Ordered(Rows r, FieldSymbol f) => IsKey(r, f) || IsUnique(f) || checker.Marked(f, "IndexAttribute") || IsRef(f);

        private bool NamesRow(Expression e) => ofRow.Any(n => Parser.Reads(e, n));

        private HashSet<string> NamesIn(Expression e) => ofRow.Where(n => Parser.Reads(e, n)).ToHashSet(StringComparer.Ordinal);

        private static IEnumerable<Expression> Parts(Expression condition) => Unwrap(condition) is BinaryExpression { Operator: TokenKind.AmpersandAmpersand } both
            ? Parts(both.Left).Concat(Parts(both.Right)) : [condition];

        private (Rows Of, FieldSymbol Field)? FieldAt(Expression e) => Unwrap(e) is NameExpression n && fieldOf.TryGetValue(n.Name, out var field) ? field : KeyAt(e);

        /// <summary>Q14: the field whose <c>Ref</c> has the key <c>o.Buyer.Key</c>, which stands in the order of its keys.</summary>
        private (Rows Of, FieldSymbol Field)? KeyAt(Expression e) =>
            Unwrap(e) is NameExpression { Name: var name } && keyNames.Contains(name) ? fieldOf[name]
            : Unwrap(e) is MemberAccess { Member: "Key", Target: var of } && Unwrap(of) is NameExpression n && refs.ContainsKey(n.Name) && fieldOf.TryGetValue(n.Name, out var field) ? field : null;

        /// <summary>Q11: what a condition asks of a field: a value, or an end of a range.</summary>
        private Test TestOf(Expression condition, int at)
        {
            var test = new Test(condition, at, !NamesRow(condition));
            var e = Unwrap(condition);
            var not = false;
            while (e is UnaryExpression { Operator: TokenKind.Bang } u)
            {
                (e, not) = (Unwrap(u.Operand), !not);
            }

            if (FieldAt(e) is { } flag && KeyAt(e) is null)
            {
                test.Asks.Add(new Ask(test, flag.Of, flag.Field, Asks.Equal, new BoolLiteral(e.Line, !not)));
            }
            else if (e is BinaryExpression { Operator: TokenKind.BarBar } either)
            {
                if (!not && !test.Free)
                {
                    Either(either);
                }
            }
            else if (e is BinaryExpression b)
            {
                Side(b.Left, b.Right, b.Operator);
                Side(b.Right, b.Left, Turned(b.Operator));
            }
            else if (!not && e is CallExpression { Callee: MemberAccess { Conditional: false } m, Arguments: [{ Word: ArgumentWord.None, Value: var given }] } && !NamesFields(m.Target, given))
            {
                OfCall(m, given);
            }

            return test;

            // `ids.Contains(u.Id)`, `u.Name.StartsWith(s)`
            void OfCall(MemberAccess m, Expression given)
            {
                if (m.Member == "Contains" && FieldAt(given) is var (of, field) && TypeAt(m.Target) is ListType { Element: var one } && Fits(one, field, KeyAt(given) is not null) is var (fits, wide) && fits)
                {
                    test.Asks.Add(new Ask(test, of, field, Asks.Equal, m.Target, OfKey: KeyAt(given) is not null) { OneOf = one, Wide = wide });
                }
                else if (m.Member == "StartsWith" && FieldAt(m.Target) is var (named, text) && Types.Same(Types.NonNull(text.Type) ?? text.Type, Types.String) && KeyAt(m.Target) is null)
                {
                    test.Asks.Add(new Ask(test, named, text, Asks.Begins, given));
                }
            }

            // `a || b`: one of several values of one field, or a condition that names no row in front of one that asks for something
            void Either(BinaryExpression either)
            {
                var sides = Sides(either).ToLookup(NamesRow);
                var asked = sides[true].Select(s => TestOf(s, at).Asks).ToList();
                var free = sides[false].Aggregate((Expression?)null, (a, b) => a is null ? b : new BinaryExpression(at, TokenKind.BarBar, a, b));
                if (asked is [var alone])
                {
                    test.Asks.AddRange(alone.Where(a => a is { Value: not null, OneOf: null, Unless: null }).Select(a => a with { Of = test, Unless = free }));
                }
                else if (free is null && asked[0].Find(a => IsOne(a) && asked.TrueForAll(o => o.Exists(b => IsOne(b) && ReferenceEquals(b.Field, a.Field) && ReferenceEquals(b.Rows, a.Rows) && b.OfKey == a.OfKey))) is { } first)
                {
                    var values = asked.Select(o => o.Find(b => IsOne(b) && ReferenceEquals(b.Field, first.Field) && ReferenceEquals(b.Rows, first.Rows))!.Value ?? new NullLiteral(at)).ToList();
                    var field = first.OfKey ? KeyOf(NamedBy(first.Field)).Type : first.Field.Type;
                    test.Asks.Add(new Ask(test, first.Rows, first.Field, Asks.Equal, new ListLiteral(at, values), OfKey: first.OfKey)
                    {
                        OneOf = values.Exists(v => Unwrap(v) is NullLiteral || CanBeNull(v)) ? Types.Nullable(Types.NonNull(field) ?? field) : Types.NonNull(field) ?? field,
                    });
                }
            }

            static bool IsOne(Ask a) => a is { IsEqual: true, OneOf: null, Unless: null, Wide: null };

            void Side(Expression side, Expression value, TokenKind op)
            {
                if (FieldAt(side) is not var (of, field))
                {
                    return;
                }

                op = not ? Opposite(op) : op;
                if (Unwrap(value) is NullLiteral)
                {
                    if (op is TokenKind.EqualEqual or TokenKind.NotEqual)
                    {
                        test.Asks.Add(new Ask(test, of, field, op is TokenKind.EqualEqual ? Asks.Null : Asks.NotNull));
                    }

                    return;
                }

                var asks = op switch
                {
                    TokenKind.EqualEqual => Asks.Equal,
                    TokenKind.Greater => Asks.Behind,
                    TokenKind.GreaterEqual => Asks.From,
                    TokenKind.Less => Asks.Before,
                    TokenKind.LessEqual => Asks.UpTo,
                    _ => Asks.Nothing,
                };
                if (asks != Asks.Nothing && Fits(value, field, KeyAt(side) is not null) is var (fits, wide) && fits)
                {
                    test.Asks.Add(new Ask(test, of, field, asks, value, OfKey: KeyAt(side) is not null) { Wide = wide });
                }
            }
        }

        /// <summary>Q3: the <c>on</c> of a <c>join</c> as a condition, in which null is no partner of null.</summary>
        private Test On(Rows r)
        {
            var (at, outer) = (r.Join!.Line, r.Join.Outer);
            var test = new Test(new BinaryExpression(at, TokenKind.EqualEqual, r.Inner!, outer), at, free: false);
            if (FieldAt(r.Inner!) is var (of, field) && ReferenceEquals(of, r) && Fits(outer, field, KeyAt(r.Inner!) is not null) is var (fits, wide) && fits)
            {
                test.Asks.Add(new Ask(test, r, field, Asks.Equal, outer, Pairs: true, OfKey: KeyAt(r.Inner!) is not null) { Wide = wide });
            }

            return test;
        }

        private (bool Fits, KurzType? Wide) Fits(Expression value, FieldSymbol field, bool ofKey) =>
            Unwrap(value) is IntegerLiteral { Value.Suffix: "" } or UnaryExpression { Operator: TokenKind.Minus, Operand: IntegerLiteral { Value.Suffix: "" } } ? (true, null) : Fits(TypeAt(value), field, ofKey);

        /// <summary>Whether an index of the field finds a value of this type: one of the field's own, or an integer of a wider type, which it has or not.</summary>
        private (bool Fits, KurzType? Wide) Fits(KurzType value, FieldSymbol field, bool ofKey)
        {
            var of = ofKey ? KeyOf(NamedBy(field)).Type : field.Type;
            var (from, to) = (Types.NonNull(value) ?? value, Types.NonNull(of) ?? of);
            return Types.Assignable(value, Types.Nullable(of)) ? (true, null) : Types.IsInteger(from) && Types.IsInteger(to) ? (true, from) : (false, null);
        }

        private bool NamesFields(Expression a, Expression b) => NamesRow(a) && NamesRow(b);

        private static IEnumerable<Expression> Sides(Expression condition) => Unwrap(condition) is BinaryExpression { Operator: TokenKind.BarBar } either
            ? Sides(either.Left).Concat(Sides(either.Right)) : [condition];

        private static DataType NamedBy(FieldSymbol field) => (DataType)((DataType)(Types.NonNull(field.Type) ?? field.Type)).TypeArguments[0];

        private static TokenKind Turned(TokenKind op) => op switch
        {
            TokenKind.Less => TokenKind.Greater,
            TokenKind.LessEqual => TokenKind.GreaterEqual,
            TokenKind.Greater => TokenKind.Less,
            TokenKind.GreaterEqual => TokenKind.LessEqual,
            _ => op,
        };

        private static TokenKind Opposite(TokenKind op) => op switch
        {
            TokenKind.Less => TokenKind.GreaterEqual,
            TokenKind.LessEqual => TokenKind.Greater,
            TokenKind.Greater => TokenKind.LessEqual,
            TokenKind.GreaterEqual => TokenKind.Less,
            TokenKind.EqualEqual => TokenKind.NotEqual,
            TokenKind.NotEqual => TokenKind.EqualEqual,
            _ => op,
        };

        /// <summary>
        /// Q11, the fixed order: the key asked for one value, a unique field asked for one, another index asked for one, the key asked for a
        /// range, another index asked for a range; of two at one place the one that the query names first.
        /// </summary>
        private int Rank(Ask a) => a.Kind switch
        {
            Asks.Nothing => int.MaxValue,
            _ when !Ordered(a.Rows, a.Field) => int.MaxValue,
            Asks.Equal when IsKey(a.Rows, a.Field) => 1,
            Asks.Equal when IsUnique(a.Field) => 2,
            Asks.Equal or Asks.Null => 3,
            _ when IsKey(a.Rows, a.Field) => 4,
            _ => 5,
        };

        /// <summary>Q11: the field of <c>By(u => u.Age)</c>, whose index the query goes by; null where it names none, which was reported.</summary>
        private FieldSymbol? IndexOf(Rows r)
        {
            var (of, by) = (SourceOf(r.Table.Place) ?? "the table", r.Table.By[0]);
            if (r.Table.By.Count > 1)
            {
                checker.Add(Diagnostic.Error(ErrorIds.NoIndex, by.Line, $"a query goes by one index of `{of}`, and `By` stands behind it {r.Table.By.Count} times (Q11)") with { OwnHelp = "leave one `By`, with the index that finds the fewest rows" });
                return null;
            }

            if (by.Arguments is not [{ Word: ArgumentWord.None, Name: null, Value: LambdaExpression { Parameters: [{ Name: var named }], ExpressionBody: { } body } }]
                || Unwrap(body) is not MemberAccess { Conditional: false, Target: NameExpression row } m || row.Name != named)
            {
                checker.Add(Diagnostic.Error(ErrorIds.NoIndex, by.Line, "`By` takes a lambda that gives a field of the row alone, which names its index (Q11)") with { OwnHelp = $"write `{of}.By({r.Row.Text} => {r.Row.Text}.Field)` with the field of the index" });
                return null;
            }

            var field = r.Table.Row.Symbol.ConstructorFields.Find(f => f.Name == m.Member);
            if (field is null)
            {
                checker.Report(ErrorIds.UnknownName, m.Line, $"a `{r.Table.Row}` has no field `{m.Member}` (V10)");
            }
            else if (!Ordered(r, field))
            {
                checker.Add(Diagnostic.Error(ErrorIds.NoIndex, by.Line, $"`{field.Name}` of `{of}` has no index that `By` could name (Q11)") with { OwnHelp = $"mark the field, `[Index] {field.Type} {field.Name}`" });
                return null;
            }

            return field;
        }

        /// <summary>Q11: the way that the conditions name, or null where none goes by the key or an index.</summary>
        private Way? WayOf(List<Ask> asks)
        {
            var best = asks.Where(t => t.Unless is null && Rank(t) < int.MaxValue).MinBy(Rank);
            if (best is null)
            {
                return null;
            }

            return best.IsEqual ? new Way(best.Field, [best]) : RangeOf(best.Field, asks);
        }

        private static Way RangeOf(FieldSymbol field, List<Ask> asks)
        {
            var same = asks.Where(t => ReferenceEquals(t.Field, field) && !t.IsEqual).OrderBy(t => t.Unless is not null).ToList();
            return new Way(field, [.. new[] { same.Find(Way.IsLow), same.Find(Way.IsHigh) }.OfType<Ask>().Distinct(), .. same.Where(t => t.Kind == Asks.NotNull)]);
        }

        /// <summary>Q11: the ways that go before the one that is always there, in the fixed order, by the conditions that ask for something only where the one in front of them does not hold.</summary>
        private IEnumerable<Way> PicksOf(List<Ask> asks, Way? always)
        {
            var most = always?.By.Min(Rank) ?? int.MaxValue;
            var fields = new List<FieldSymbol>();
            foreach (var ask in asks.Where(a => a.Unless is not null && Rank(a) < most).OrderBy(Rank))
            {
                if (ask.IsEqual)
                {
                    yield return new Way(ask.Field, [ask]);
                }
                else if (!fields.Contains(ask.Field))
                {
                    fields.Add(ask.Field);
                    yield return RangeOf(ask.Field, asks);
                }
            }
        }

        /// <summary>
        /// Q12: whether the rows of the way come in the order of these keys, and whether from the last one on. A field that is asked for one value
        /// is the same in every row; behind the field of an index its rows come in the order of their keys. With another source behind the table
        /// (<paramref name="alone"/> is false) each key has to be a field of its row, since one row of it can stand in more than one of the query.
        /// </summary>
        private bool? Backward(Rows r, Way way, List<((Rows Of, FieldSymbol Field)? At, bool Descending)> keys, List<Test> tests, bool alone)
        {
            if (!alone && keys.Exists(k => !ReferenceEquals(k.At?.Of, r)))
            {
                return null;
            }

            var fixedOnes = tests.SelectMany(t => t.Asks).Where(a => ReferenceEquals(a.Rows, r) && a is { IsEqual: true, OneOf: null, Unless: null } && (a.Value is null || !NamesRow(a.Value))).Select(a => a.Field).ToHashSet();
            var left = keys.Select(k => (Field: ReferenceEquals(k.At?.Of, r) ? k.At!.Value.Field : null, k.Descending)).Where(k => k.Field is null || !fixedOnes.Contains(k.Field)).ToList();
            if (r.Picks.Count > 0 || way.Equal is { OneOf: not null })
            {
                return left.Count == 0 ? false : null; // no order of one index
            }

            if (way.Equal is { Kind: Asks.Equal } one && (IsKey(r, way.Field!) || (IsUnique(way.Field!) && !MayAskNull(one))))
            {
                return false; // one row
            }

            var key = r.Table.Row.Symbol.ConstructorFields.Find(f => IsKey(r, f));
            var order = new[] { way.Equal is null && way.Field is { } f && !IsKey(r, f) ? f : null, key }.OfType<FieldSymbol>().ToList();
            for (var i = 0; i < left.Count && i < order.Count; i++)
            {
                if (!ReferenceEquals(left[i].Field, order[i]) || left[i].Descending != left[0].Descending)
                {
                    return null;
                }
            }

            return left.Count == 0 ? false : left[0].Descending;
        }

        // ---- the plan -------------------------------------------------------------------------------------------------------

        /// <summary>The clauses in front of the loops, which name no row, of the first part of the query.</summary>
        private readonly List<Parser.Clause> ahead = [];

        /// <summary>The names declared so far, and whether an <c>order by</c> or a <c>group by</c> ended the loops that <see cref="ahead"/> stands around.</summary>
        private readonly HashSet<string> declared = new(StringComparer.Ordinal);
        private bool closed;

        /// <summary>The clauses with a cursor for each table. A condition reaches the tables up to the clause that counts, groups or drops rows in front of it, so each part between two such clauses has a plan of its own.</summary>
        private List<Parser.Clause> Plan()
        {
            // `any c` is `where c any`, whose condition can go by an index
            if (parts is [.., Parser.EndClause { Word: "any", Value: { } condition } any] && !parts.Exists(c => c is Parser.SelectClause))
            {
                parts[^1] = new Parser.WhereClause(any.Line, condition);
                parts.Add(any with { Value = null });
            }

            var planned = new List<Parser.Clause>();
            var rest = parts;
            while (rest.Count > 0)
            {
                var head = rest.TakeWhile(IsOfLoops).ToList();
                var tail = rest.Skip(head.Count).ToList();
                if (head.Count > 0)
                {
                    tail = PlanLoops(head, tail, planned);
                }

                var ends = tail.TakeWhile(p => !IsOfLoops(p)).Cast<Parser.Clause>().ToList();
                planned.AddRange(ends.SelectMany(WithReads));
                declared.UnionWith(ends.SelectMany(NamesOf));
                closed |= ends.Exists(c => c is Parser.GroupClause);
                rest = tail.Skip(ends.Count).ToList();
            }

            return planned;

            static bool IsOfLoops(object part) => part is Rows or Parser.WhereClause or Parser.LetClause or Parser.OrderClause or Parser.FromClause or Parser.JoinClause;
        }

        /// <summary>The sources, conditions and names up to a clause that counts, groups or drops rows; gives what stands behind them.</summary>
        private List<object> PlanLoops(List<object> head, List<object> tail, List<Parser.Clause> planned)
        {
            var first = planned.Count == 0;
            var asWritten = head.Concat(tail).SelectMany(ReadBy).ToList();
            var items = new List<object>(); // each a table, a clause, or a part of a `where`
            foreach (var part in head)
            {
                if (part is Parser.WhereClause w)
                {
                    items.AddRange(Parts(w.Condition).Select(c => TestOf(c, w.Line)));
                    continue;
                }

                items.Add(part);
                if (part is Parser.LetClause l)
                {
                    if (FieldAt(l.Value) is { } same)
                    {
                        fieldOf[l.Name.Text] = same;
                        if (KeyAt(l.Value) is not null)
                        {
                            keyNames.Add(l.Name.Text);
                        }
                    }
                    else if (first && !NamesRow(l.Value))
                    {
                        ofRow.Remove(l.Name.Text); // the same for every row, so it stands in front of the loops
                    }
                }
                else if (part is Rows { Join: not null } joined)
                {
                    joined.On = On(joined);
                    if (!joined.Optional)
                    {
                        items.Add(joined.On);
                    }
                }
            }

            if (items.FindIndex(p => p is Parser.OrderClause) is >= 0 and var sorted && items.FindLastIndex(p => p is Rows) > sorted)
            {
                // the rows of a table behind an `order by` keep the places of the row in front of them, so sorting them all is the same
                items = [.. items.Where(p => p is not Parser.OrderClause), .. items.OfType<Parser.OrderClause>()];
            }

            var tests = items.OfType<Test>().ToList();
            var ofTables = items.OfType<Rows>().ToList();
            var seen = new HashSet<string>(declared, StringComparer.Ordinal);
            for (var i = 0; i < items.Count; i++)
            {
                if (items[i] is Rows r)
                {
                    var asks = r.Optional ? r.On!.Asks : [.. tests.SelectMany(t => t.Asks).Where(a => ReferenceEquals(a.Rows, r) && Usable(a, items, i, seen))];
                    var named = r.Table.By.Count > 0 ? IndexOf(r) : null;
                    asks = r.Table.By.Count == 0 ? asks : [.. asks.Where(a => ReferenceEquals(a.Field, named))];
                    r.Way = WayOf(asks);
                    if (r.Join is null)
                    {
                        r.Picks.AddRange(PicksOf(asks, r.Way));
                    }

                    if (named is not null && r.Way is null && r.Picks.Count == 0)
                    {
                        checker.Add(Diagnostic.Error(ErrorIds.NoIndex, r.Table.By[0].Line, $"no condition of this query goes by the index of `{named.Name}`, which `By` names (Q11)")
                            with { OwnHelp = $"compare `{r.Row.Text}.{named.Name}` with a value, or leave `By` out" });
                    }

                    r.Listed = r.Join is not null && (r.Way is null || r.Way.By.TrueForAll(a => a.Value is null || !NamesRow(a.Value)));
                    seen.UnionWith(r.Names);
                }
                else if (items[i] is Parser.Clause c)
                {
                    seen.UnionWith(NamesOf(c));
                }
            }

            var main = first ? items[0] as Rows : null;
            var alone = !items.Skip(1).Any(c => c is Rows or Parser.FromClause or Parser.JoinClause);
            var back = false;

            // the order that the query asks for, by `order by`, `min` or `max`, where the way has it
            var orders = items.OfType<Parser.OrderClause>().ToList();
            var end = tail.Count > 0 ? tail[^1] as Parser.EndClause : null;
            var ends = tail.TrueForAll(c => c is Parser.SelectClause or Parser.EndClause);
            if (orders.Count == 1)
            {
                if (InOrder([.. orders[0].Keys.Select(k => (FieldAt(k.Key), k.Descending))]) is { } turned)
                {
                    back = turned;
                    items.Remove(orders[0]);
                    orders.Clear();
                }
            }
            else if (orders.Count == 0 && ends && end is { Word: "min" or "max" }
                && (end.Value ?? tail.OfType<Parser.SelectClause>().FirstOrDefault()?.Value) is { } best && FieldAt(best) is var (of, least) && Types.NonNull(least.Type) is null
                && InOrder([((of, least), end.Word == "max")]) is { } turned)
            {
                back = turned;
                tail = [new Parser.SelectClause(end.Line, best), new Parser.EndClause(end.Line, "first", null)];
            }

            if (orders.Count == 0 && alone && main is not null && ends && end is { Word: "last" } && tail[^1] is Parser.EndClause { Word: "last" } last
                && main.Way?.Equal?.OneOf is null && !main.Picks.Exists(p => p.Equal?.OneOf is not null)) // the rows of several values stand in no one order
            {
                back = !back;
                tail = [.. tail.SkipLast(1), new Parser.EndClause(last.Line, "first", null)];
            }

            var kept = tests.Where(t => !(first && t.Free) && (!ofTables.Exists(r => Answers(r, t)) || (!ofTables.Exists(r => ReferenceEquals(r.On, t)) && Checks(t, items, tail)))).ToList();
            foreach (var r in ofTables.Where(r => r.Way?.By.Count is null or 0 && !r.Table.Scan && (r.Table.By.Count == 0 || r.Picks.Count > 0)))
            {
                if (!ReferenceEquals(r, main) || ReadsAll(items, kept, orders.Count > 0, tail))
                {
                    NoIndex(r, main, tests, ofTables, orders.Count > 0);
                }
            }

            // a name that nothing reads but what the way of a table answers, a condition or an order, goes too: V5 is for one that the query never reads
            var left = kept.Select(t => t.Condition).Concat(ofTables.SelectMany(r => r.By).Select(a => a.Value).OfType<Expression>()).Concat(tail.SelectMany(ReadBy)).ToList();
            foreach (var l in items.OfType<Parser.LetClause>().Where(l => fieldOf.ContainsKey(l.Name.Text)).Reverse().ToList())
            {
                bool IsRead(IEnumerable<Expression> by) => by.Any(e => Parser.Reads(e, l.Name.Text));
                if (!IsRead(left) && !IsRead(items.Where(p => p is not Test).SelectMany(ReadBy)) && IsRead(asWritten))
                {
                    items.Remove(l);
                }
            }

            // what names no row stands in front of the cursors, in its order, and so does each value of that kind that a way asks for
            var loops = new List<Parser.Clause>();
            var values = Bounds(ofTables.SelectMany(r => r.By));
            foreach (var item in items)
            {
                switch (item)
                {
                    case Rows { Listed: true } r:
                        var own = r.Optional ? [] : kept.Where(t => IsPlain(t.Condition) && NamesIn(t.Condition) is { Count: > 0 } names && names.IsSubsetOf(r.Names)).ToList();
                        loops.AddRange(Joined(r, r.Way ?? new Way(null, []), own));
                        kept.RemoveAll(t => own.Contains(t) && !Checks(t, items, tail));
                        break;
                    case Rows r:
                        foreach (var ask in r.By.Where(a => a.Value is { } value && (!first || a.OneOf is not null || NamesRow(value))))
                        {
                            loops.AddRange(ValueOf(ask, values[ask]));
                        }

                        loops.Add(Over(r, r.Way ?? new Way(null, []), back && ReferenceEquals(r, main), values));
                        break;
                    case Test { Free: true } free when first:
                        ahead.Add(new Parser.WhereClause(free.Line, free.Condition));
                        break;
                    case Test t:
                        foreach (var ask in ofTables.Where(r => !r.Listed).SelectMany(r => r.By).Where(a => ReferenceEquals(a.Of, t) && first && a is { Value: { } value, OneOf: null } && !NamesRow(value)))
                        {
                            ahead.AddRange(ValueOf(ask, values[ask]));
                        }

                        if (kept.Contains(t))
                        {
                            Place(loops, t);
                        }

                        break;
                    case Parser.LetClause l when first && !ofRow.Contains(l.Name.Text):
                        ahead.Add(l);
                        break;
                    default:
                        loops.AddRange(WithReads((Parser.Clause)item));
                        break;
                }
            }

            planned.AddRange([.. first ? ahead : [], .. loops]);
            declared.UnionWith(loops.SelectMany(NamesOf));
            closed |= orders.Count > 0;
            return tail;

            bool? InOrder(List<((Rows Of, FieldSymbol Field)? At, bool Descending)> keys)
            {
                if (main is null)
                {
                    return null;
                }

                if (main.Way is { } way)
                {
                    return Backward(main, way, keys, tests, alone);
                }

                if (keys[0].At is not var (of, field) || !ReferenceEquals(of, main) || !Ordered(main, field) || Backward(main, new Way(field, []), keys, tests, alone) is not { } turned)
                {
                    return null;
                }

                main.Way = new Way(field, []);
                return turned;
            }
        }

        /// <summary>Q11: whether the value that a condition asks for is known where the rows of the table come: it names rows of the sources in front of it alone, and no condition in between has to hold for it.</summary>
        private bool Usable(Ask ask, List<object> items, int at, HashSet<string> seen)
        {
            if (ask.Value is null || NamesIn(ask.Value) is not { Count: > 0 } names)
            {
                return true;
            }

            return names.IsSubsetOf(seen) && !items.Skip(at + 1).TakeWhile(p => !ReferenceEquals(p, ask.Of)).OfType<Test>().Any(t => !IsPlain(t.Condition) && names.Overlaps(NamesIn(t.Condition)));
        }

        private static bool Answers(Rows r, Test t) => (r.Listed && ReferenceEquals(r.On, t)) || (r.Picks.Count == 0 && (r.Way is { } way && way.By.Exists(a => ReferenceEquals(a.Of, t) && way.Holds(a))));

        /// <summary>Whether a condition compares names and literals and nothing else, so that it ends in no crash and can stand in front of what the query has written before it.</summary>
        private static bool IsPlain(Expression e) => Unwrap(e) switch
        {
            NameExpression or IntegerLiteral or BoolLiteral or NullLiteral => true,
            StringLiteral s => s.Segments.All(p => p is TextSegment),
            UnaryExpression { Operator: TokenKind.Bang } u => IsPlain(u.Operand),
            UnaryExpression { Operator: TokenKind.Minus, Operand: IntegerLiteral } => true,
            BinaryExpression b => b.Operator is TokenKind.EqualEqual or TokenKind.NotEqual or TokenKind.Less or TokenKind.LessEqual or TokenKind.Greater or TokenKind.GreaterEqual
                or TokenKind.AmpersandAmpersand or TokenKind.BarBar && IsPlain(b.Left) && IsPlain(b.Right),
            _ => false,
        };

        /// <summary>Puts a condition behind the last clause that it needs, so that a row is dropped before the loops inside run for it.</summary>
        private void Place(List<Parser.Clause> loops, Test t)
        {
            var condition = t.Asks is [{ Pairs: true, Value: { } outer }] && CanBeNull(outer)
                ? new BinaryExpression(t.Line, TokenKind.AmpersandAmpersand, t.Condition, Is(t.Line, outer, isNull: false)) : t.Condition;
            var names = NamesIn(condition);
            var at = IsPlain(t.Condition) ? loops.FindLastIndex(c => NamesOf(c).Any(names.Contains) || (c is Parser.WhereClause w && names.Overlaps(NamesIn(w.Condition)))) + 1 : loops.Count;
            loops.Insert(at, new Parser.WhereClause(t.Line, condition));
        }

        /// <summary>
        /// Whether a condition that a way answers stays a condition: where a field of it can be <c>null</c> and a clause behind reads it, which the
        /// check for it is needed for (N3).
        /// </summary>
        private bool Checks(Test t, List<object> items, List<object> tail)
        {
            if (t.Asks.Exists(a => a.Kind == Asks.Null))
            {
                return false;
            }

            var fields = fieldOf.Where(f => Types.NonNull(f.Value.Field.Type) is not null && Parser.Reads(t.Condition, f.Key)).Select(f => f.Value).ToHashSet();
            var names = fieldOf.Where(f => fields.Contains(f.Value)).Select(f => f.Key).ToList();
            names.AddRange([.. LookedBy(names, t.Line).Select(v => v.Name)]); // `p.Boss.Name` reads the row that `p.Boss` names
            return names.Count > 0 && items.Where(p => !ReferenceEquals(p, t)).Concat(tail).SelectMany(ReadBy).Any(e => names.Exists(n => Parser.Reads(e, n)));
        }

        private static IEnumerable<Expression> ReadBy(object part) => part switch
        {
            Test t => [t.Condition],
            Rows r => r.Join is { } join ? [join.Outer] : [],
            _ => Parser.ReadBy((Parser.Clause)part),
        };

        /// <summary>Q13: whether the loop over the first table can go over every row of it: nothing ends it before a condition, another source, an order in memory or the end needs them all.</summary>
        private static bool ReadsAll(List<object> items, List<Test> kept, bool sorts, List<object> tail)
        {
            if (kept.Count > 0 || sorts || items.Skip(1).Any(p => p is Rows or Parser.JoinClause or Parser.FromClause))
            {
                return true;
            }

            foreach (var clause in tail)
            {
                switch (clause)
                {
                    case Parser.TakeClause or Parser.EndClause { Word: "first" } or Parser.EndClause { Word: "any", Value: null }: return false;
                    case Parser.SelectClause or Parser.SkipClause: break;
                    default: return true;
                }
            }

            return true;
        }

        /// <summary>By what a way asks for, the name of the variable that holds the value.</summary>
        private Dictionary<Ask, string> Bounds(IEnumerable<Ask> asks) => asks.Where(a => a.Value is not null).ToDictionary(a => a, _ => written.Hidden("bound"));

        private IEnumerable<Parser.Clause> ValueOf(Ask a, string of)
        {
            var at = a.Of.Line;
            var given = Anew(a.Value!);
            if (a.OneOf is { } one)
            {
                // a row comes once, so each value does
                var (list, each, next) = (written.Hidden("values"), written.Hidden("value"), written.Hidden("value"));
                yield return new Parser.ValueClause(new Parser.TableValue(at, list, a.Value is ListLiteral ? new ReadType(at, new ListType(one)) : null, given));
                yield return new Parser.FromClause(at, Named(at, next), null, written.Write([new Parser.FromClause(at, Named(at, each), null, Name(at, list)), new Parser.DistinctClause(at)])) { Hidden = true };
                given = Name(at, next);
            }

            // a value that the type of the field does not have is in no row, and is no end of a range where every row has a lesser or a greater one
            var wide = new List<Expression>();
            if (a.Wide is { } type)
            {
                var name = written.Hidden("wide");
                yield return new Parser.ValueClause(new Parser.TableValue(at, name, new ReadType(at, CanBeNull(a) || a.Unless is not null ? Types.Nullable(type) : type), Guarded(a, given)));
                var field = a.OfKey ? KeyOf(NamedBy(a.Field)).Type : a.Field.Type;
                field = Types.NonNull(field) ?? field;
                var (least, most) = Types.Range(field);
                var (under, over) = (Types.Range(type).Min < least ? Compared(TokenKind.Less, least) : null, Types.Range(type).Max > most ? Compared(TokenKind.Greater, most) : null);
                given = Name(at, name);
                if (CanBeNull(a) || a.Unless is not null)
                {
                    given = new ConditionalExpression(at, Is(at, Name(at, name), isNull: true), new NullLiteral(at), Narrowed());
                }
                else
                {
                    given = Narrowed();
                }

                if (!a.Rows.Optional)
                {
                    foreach (var beyond in new[] { Way.IsHigh(a) || a.IsEqual ? under : null, Way.IsLow(a) || a.IsEqual ? over : null }.OfType<Expression>())
                    {
                        wide.Add(CanBeNull(a) || a.Unless is not null ? new BinaryExpression(at, TokenKind.AmpersandAmpersand, Is(at, Name(at, name), isNull: false), beyond) : beyond);
                    }
                }

                Expression Compared(TokenKind op, System.Numerics.BigInteger end) => new BinaryExpression(at, op, Name(at, name), Literal(at, end));

                Expression Narrowed() => new[] { under, over }.OfType<Expression>().Aggregate((Expression)Call(at, field.ToString()!, Name(at, name)), (value, beyond) => new ConditionalExpression(at, beyond, new NullLiteral(at), value));
            }
            else
            {
                given = Guarded(a, given);
            }

            foreach (var beyond in wide)
            {
                yield return new Parser.WhereClause(at, new UnaryExpression(at, TokenKind.Bang, new ParenthesizedExpression(at, beyond)));
            }

            var value = a.OfKey ? Call(at, Name(at, inside), "RefOf", [NamedBy(a.Field)], given) : given;
            yield return new Parser.ValueClause(new Parser.TableValue(at, of, new ReadType(at, Types.Nullable(Types.NonNull(a.Field.Type) ?? a.Field.Type)), value));
            if (a.Kind == Asks.Begins)
            {
                Expression end = Call(at, Name(at, inside), "EndOf", [], a.Unless is null ? Anew(a.Value!) : new BinaryExpression(at, TokenKind.QuestionQuestion, Name(at, of), Text(at, string.Empty)));
                yield return new Parser.ValueClause(new Parser.TableValue(at, EndOf(of), new ReadType(at, Types.Nullable(Types.String)), end));
            }

            if ((IsKey(a.Rows, a.Field) || a.Pairs) && !a.Rows.Optional && a.IsEqual && CanBeNull(a))
            {
                var there = Is(at, Name(at, of), isNull: false); // no key is `null`, and no partner has it
                yield return new Parser.WhereClause(at, a.Unless is { } unless ? new BinaryExpression(at, TokenKind.BarBar, Anew(unless), there) : there);
            }
        }

        private Expression Guarded(Ask a, Expression value) => a.Unless is { } unless ? new ConditionalExpression(a.Of.Line, Anew(unless), new NullLiteral(a.Of.Line), value) : value;

        /// <summary>The variable of the other end of the texts that begin so.</summary>
        private static string EndOf(string start) => start + "$end";

        private static Token Named(int at, string of) => new(TokenKind.Name, of, at, 0);

        private static Expression Literal(int at, System.Numerics.BigInteger value) => value.Sign < 0
            ? new UnaryExpression(at, TokenKind.Minus, Literal(at, -value)) : new IntegerLiteral(at, new IntegerLiteralValue(value.ToString(System.Globalization.CultureInfo.InvariantCulture), 10, string.Empty));

        private static CallExpression Call(int at, string function, Expression value) => new(at, Name(at, function), [], [new Argument(at, null, ArgumentWord.None, value)]);

        /// <summary>Whether the rows without a value in this field can be asked for: any number of them stand in an index that no two rows may share.</summary>
        private bool MayAskNull(Ask a) => Types.NonNull(a.Field.Type) is not null && (a.Value is null || Unwrap(a.Value) is NullLiteral || CanBeNull(a.Value));

        /// <summary>Whether what a condition asks for can be <c>null</c>, for which there are rows only where the field can be.</summary>
        private bool CanBeNull(Ask a) => a.OneOf is { } one ? Types.NonNull(one) is not null : CanBeNull(a.Value!);

        private bool CanBeNull(Expression value) => value is not BoolLiteral && Types.NonNull(TypeAt(value)) is not null;

        /// <summary>The type of an expression where every table was read whole, on which the plan rests.</summary>
        private KurzType TypeAt(Expression value)
        {
            var type = checker.model.TypeOf(value).Type;
            rests.Add(type);
            return type;
        }

        /// <summary>The cursor over the rows of the way, and what the clauses can read of the row under it.</summary>
        private Parser.TableClause Over(Rows r, Way way, bool back, Dictionary<Ask, string> values)
        {
            var (at, fields) = (r.Row.Line, r.Table.Row.Symbol.ConstructorFields);
            var cursor = written.Hidden("cursor");
            var low = way.Equal is { Kind: Asks.Equal } one ? one : way.Low;
            var index = r.Picks.Count == 0 && way.Field is { } f && !IsKey(r, f) ? f : null;
            Expression rows = RowsBy(r, way, back, values);
            if (r.Picks.Count > 0)
            {
                // the first way whose condition asks for something, and a cursor that is the same for each
                rows = Enumerable.Reverse(r.Picks).Aggregate((Expression)Call(at, rows, "Any", []), (others, pick) => new ConditionalExpression(at,
                    pick.By.Select(a => a.Unless is { } unless ? new UnaryExpression(at, TokenKind.Bang, new ParenthesizedExpression(at, Anew(unless))) : (Expression)new BoolLiteral(at, true))
                        .Aggregate((a, b) => new BinaryExpression(at, TokenKind.BarBar, a, b)),
                    Call(at, RowsBy(r, pick, back, values), "Any", []), others));
            }

            var on = Name(at, cursor);
            Expression row = Call(at, on, "Row", []);
            if (r.Optional && !r.Listed && r.Way is not null)
            {
                // Q3: `join o?`, whose row is null in the one round of a row in front that has no partner
                var state = written.Hidden("state");
                row = new ConditionalExpression(at, new BinaryExpression(at, TokenKind.EqualEqual, Name(at, state), Number(at, 1)), row, new NullLiteral(at));
                return new Parser.TableClause(at, r.Row, rows, cursor, [new Parser.TableValue(at, r.Row.Text, null, row)]) { State = state, Asked = CanBeNull(low!.Value!) ? values[low] : null };
            }

            var reads = r.NameOf.Select(n => new Parser.TableValue(at, n.Value, null,
                ReferenceEquals(n.Key, index) ? Call(at, on, "Value", []) : index is not null && IsKey(r, n.Key) ? Call(at, on, "Key", []) : Call(at, on, "Field", [n.Key.Type], Number(at, fields.IndexOf(n.Key))))).ToList();
            reads.AddRange(LookedBy(r.NameOf.Values, at));
            reads.Add(new Parser.TableValue(at, r.Row.Text, null, row));
            return new Parser.TableClause(at, r.Row, rows, cursor, reads);
        }

        /// <summary>The call that gives the rows of one way.</summary>
        private CallExpression RowsBy(Rows r, Way way, bool back, Dictionary<Ask, string> values)
        {
            var at = r.Row.Line;
            var (low, high) = (way.Equal is { Kind: Asks.Equal } one ? one : way.Low, way.Equal is { Kind: Asks.Equal } same ? same : way.High);
            Expression[] ends =
            [
                low is null ? new NullLiteral(at) : Name(at, values[low]), new BoolLiteral(at, low?.Kind == Asks.Behind),
                high is null ? new NullLiteral(at) : Name(at, high.Kind == Asks.Begins ? EndOf(values[high]) : values[high]), new BoolLiteral(at, high?.Kind is Asks.UpTo or Asks.Equal), new BoolLiteral(at, back),
            ];
            if (way.Field is not { } index || IsKey(r, index))
            {
                return Call(at, Name(at, inside), "RowsFrom", [r.Table.Key, r.Table.Row], [Name(at, r.Named), Name(at, ways), .. ends]);
            }

            checker.askedIndexes.Add((r.Table.Row.Symbol, index.Name));
            Expression nulls = way.Equal is { Kind: Asks.Null } ? Number(at, 1)
                : low is { Kind: Asks.Equal, Pairs: false } && CanBeNull(low) ? new ConditionalExpression(at, Is(at, Name(at, values[low]), isNull: true), Number(at, 1), Number(at, 2))
                : Number(at, way.By.Count > 0 ? 2 : 0);
            return Call(at, Name(at, inside), "RowsFromBy", [r.Table.Key, r.Table.Row, index.Type, Types.NonNull(index.Type) ?? index.Type],
                [Name(at, r.Named), Text(at, index.Name), Name(at, ways), .. ends, nulls]);
        }

        /// <summary>
        /// Q3: a <c>join</c> whose rows are read once, into a list in front of the loops, since nothing finds the partners of one row in the table:
        /// the rows of the way that are known there, less those that the conditions <paramref name="own"/> on them alone drop.
        /// </summary>
        private List<Parser.Clause> Joined(Rows r, Way way, List<Test> own)
        {
            var (at, listed) = (r.Row.Line, r.Listed);
            r.Listed = true;
            var values = Bounds(way.By);
            var list = written.Write(
            [
                .. closed ? ahead.Select(c => WrittenQuery.Copy(c, Anew)) : [],
                .. values.SelectMany(v => ValueOf(v.Key, v.Value)),
                Over(r, way, back: false, values),
                .. own.Select(t => new Parser.WhereClause(t.Line, Anew(t.Condition))),
                new Parser.SelectClause(at, Name(at, r.Row.Text)),
            ]);
            r.Listed = listed;
            var reads = r.NameOf.Select(n => new Parser.TableValue(at, n.Value, null, new MemberAccess(at, Name(at, r.Row.Text), n.Key.Name, false)));
            return [r.Join! with { Source = list }, new Parser.ReadsClause(at, r.Optional ? [] : [.. reads, .. LookedBy(r.NameOf.Values, at)])];
        }

        // ---- the error ------------------------------------------------------------------------------------------------------

        /// <summary>Q13: a query that can read every row says so with <c>Scan()</c>; the text names the condition that a mark or another way to write it would help.</summary>
        private void NoIndex(Rows r, Rows? main, List<Test> tests, List<Rows> ofTables, bool sorts)
        {
            var source = SourceOf(r.Table.Place) ?? "the table";
            var of = r.Table.Place is MemberAccess m ? m.Member : source;
            var (what, scan) = (r.Join is null ? "query" : "`join`", $"write `{source}.Scan()`");
            var (at, why, help) = (r.Row.Line, sorts && ReferenceEquals(r, main) ? $"this query sorts every row of `{of}`"
                : tests.TrueForAll(t => t.Free) ? $"this query has no condition, so it reads every row of `{of}`" : $"no condition of this query asks for rows of `{of}`, so it reads every one", scan);
            var names = r.Names.Concat(LookedBy(r.NameOf.Values, at).Select(v => v.Name)).ToList();
            var asked = r.Optional ? r.On : tests.Find(t => !t.Free && names.Exists(n => Parser.Reads(t.Condition, n)) && !ofTables.Exists(o => !ReferenceEquals(o, r) && ReferenceEquals(o.On, t)));
            var start = ofTables.Where(t => !ReferenceEquals(t, r))
                .Select(t => (t.Table, Way: WayOf([.. tests.SelectMany(x => x.Asks).Where(a => ReferenceEquals(a.Rows, t) && (a.Value is null || !NamesRow(a.Value)))])))
                .FirstOrDefault(t => t.Way is not null);
            if (asked is not null)
            {
                var text = Shown(asked.Condition);
                at = asked.Line;
                if (asked.Asks.Find(a => ReferenceEquals(a.Rows, r)) is { } ask)
                {
                    (why, help) = Ordered(r, ask.Field)
                        ? ($"{text} asks for a value that is not known where `{r.Row.Text}` stands, so this {what} reads every row of `{of}`", $"write the source of the value in front of `{r.Row.Text}`, or {scan}")
                        : ($"no index of `{of}` answers {text}, so this {what} reads every row", $"mark the field, `[Index] {ask.Field.Type} {ask.Field.Name}`, or {scan}");
                }
                else if (looked.Where(l => Parser.Reads(asked.Condition, l.Value) && LookedBy(r.NameOf.Values, at).Any(v => v.Name == l.Value)).Select(l => l.Value).FirstOrDefault() is { } far)
                {
                    var shown = checker.tableNames[far];
                    (why, help) = ($"`{shown}` is a field of the row that `{shown[..shown.LastIndexOf('.')].TrimEnd('?')}` names and not of `{of}`, so this {what} reads every row of `{of}`",
                        $"start at the table of that row and `join` `{source}` on its `Ref`, or {scan}");
                }
                else if (r.NameOf.Where(n => Ordered(r, n.Key) && Parser.Reads(asked.Condition, n.Value)).Select(n => n.Key).FirstOrDefault() is { } made)
                {
                    (why, help) = ($"`{made.Name}` has an index, but it does not answer {text}, so this {what} reads every row of `{of}`",
                        $"{(Unwrap(asked.Condition) is BinaryExpression { Operator: TokenKind.BarBar } ? "compare one field with `==` on each side of `||`" : "have the field alone on one side of `==`, `<`, `<=`, `>` or `>=`")}, or {scan}");
                }
                else if ((asked.Condition is UnaryExpression { Operator: TokenKind.Bang } not ? Unwrap(not.Operand) : asked.Condition) is CallExpression { Callee: NameExpression called } call
                    && call.Arguments.Any(a => Unwrap(a.Value) is NameExpression row && row.Name == r.Row.Text))
                {
                    (why, help) = ($"the compiler does not look into `{called.Name}`, so this {what} reads every row of `{of}`", $"write the condition into the query, or {scan}");
                }
                else
                {
                    (why, help) = ($"no index of `{of}` answers {text}, so this {what} reads every row", scan);
                }
            }

            if (ReferenceEquals(r, main) && start.Way is { Field: { } field })
            {
                help = $"start at `{SourceOf(start.Table.Place)}`, whose `{field.Name}` the query asks for, or {scan}";
            }

            // each of these conditions asks for rows unless its value is left out, so that only all of them left out read every row
            if (asked is not null && r.Picks.SelectMany(p => p.By).Where(a => a.Unless is not null).DistinctBy(a => Shown(a.Unless!)).ToList() is [var unless, ..] all)
            {
                (at, why, help) = (unless.Of.Line, $"where {string.Join(" and ", all.Select(a => Shown(a.Unless!)))} {(all.Count == 1 ? "holds" : "hold")}, this query reads every row of `{of}`",
                    $"{scan}, which goes by {string.Join(" or ", r.Picks.Select(p => $"`{p.Field!.Name}`").Distinct())} all the same where {(all.Count == 1 ? "it does" : "one of them does")} not hold");
            }

            checker.Add(Diagnostic.Error(ErrorIds.NoIndex, at, $"{why} (Q13)") with { OwnHelp = help });
        }

        /// <summary>A condition as the query has it, with the row's fields in the place of the names written for them.</summary>
        private string Shown(Expression condition)
        {
            var text = SourceOf(SyntaxCopy.Copy(condition, (e, _) => e is NameExpression n && checker.tableNames.TryGetValue(n.Name, out var shown) ? Name(n.Line, shown) : null));
            return text is null ? "the condition" : $"`{text}`";
        }

        // ---- around the loops -----------------------------------------------------------------------------------------------

        /// <summary>
        /// Q10: the code of the query as a function that runs on the state of the block around it, or where there is none in an actor of the store,
        /// which is asked again while it is at work for the same caller.
        /// </summary>
        private List<Statement> Around(KeywordExpression body, KurzType result, KurzType cases)
        {
            var (of, on, ask, here, known, tries) = (written.Hidden("table"), written.Hidden("on"), written.Hidden("ask"), written.Hidden("here"), written.Hidden("known"), written.Hidden("tries"));
            var (all, why) = (written.Hidden("all"), written.Hidden("why"));
            var failed = Case("StoreFailed");
            var type = new FunctionType([Inside, Ways], Types.Union([result, failed]), Pure: true);
            var code = new LambdaExpression(line, [new Parameter(line, false, new ReadType(line, Inside), inside, null), new Parameter(line, false, new ReadType(line, Ways), ways, null)], body, null);
            var direct = new CallExpression(line, Name(line, ask), [], [new Argument(line, null, ArgumentWord.None, Name(line, here)), new Argument(line, null, ArgumentWord.None, Name(line, known))]) { OfQuery = true };
            var actor = Call(line, Name(line, on), "Asked", [], Name(line, tries)) with { OfQuery = true };
            var bound = new UnitLiteral(line, new UnitLiteralValue("1", "h"));
            var asked = Call(line, actor, "Ask", [result], Name(line, ask)) with { Within = bound, OfQuery = true };
            var whole = change is not null || query.Handled is not null || Keeps(cases); // the value and the cases as one value
            var again = new MatchArm(line, new TypePattern(line, new ReadType(line, Case("Waits")), null), new Block(line,
            [
                new AssignOrDeclare(line, tries, new BinaryExpression(line, TokenKind.Plus, Name(line, tries), Number(line, 1))),
                new ContinueStatement(line),
            ], line));
            IReadOnlyList<MatchArm> arms = whole ? [again, new MatchArm(line, new TypePattern(line, new ReadType(line, failed), why), new BreakStatement(line) { Value = Name(line, why) })] : [again];
            var within = change is null ? [new BreakStatement(line) { Value = direct }] : InBlock();
            var value = new LoopExpression(line, new Block(line,
            [
                new IfStatement(line, new BinaryExpression(line, TokenKind.AmpersandAmpersand, Is(line, Name(line, here), isNull: false), Is(line, Name(line, known), isNull: false)),
                    new Block(line, within, line), null),
                .. change is null ? [new BreakStatement(line) { Value = new ElseExpression(line, asked, arms) }] : Outside(),
            ], line));
            return
            [
                .. front,
                Let(line, of, tables[0].Table.Place),
                Let(line, on, new MemberAccess(line, Name(line, of), QueriedField(tables[0].Table.Type.Symbol)!.Name, false) { OfQuery = true }),
                .. named.Select((t, i) => Let(line, t.Of, new MemberAccess(line, i == 0 ? Name(line, of) : t.Place, "Name", false))),
                Held(line, ask, type, code),
                Let(line, here, Call(line, Name(line, on), "Here", [])),
                Let(line, known, Call(line, Name(line, on), "Known", [])),
                Held(line, tries, Types.Int, Number(line, 0), Modifiers.Mut),
                .. whole ? [Held(line, all, cases, value)] : Array.Empty<Statement>(),
                .. query.Handled is not null || Unplaced || (change is not null && !Keeps(cases)) ? Given(all, cases)
                    : [new ExpressionStatement(line, whole ? Name(line, all) : value)],
            ];

            // Q15: the rows that the query finds, which the block changes in its own state
            Statement[] InBlock()
            {
                var (them, said) = (written.Hidden("them"), written.Hidden("said"));
                return
                [
                    Held(line, them, result, Or(direct, failed)),
                    Held(line, said, Served.TypeArguments[0], Or(Call(line, Name(line, on), "Change", [], Name(line, named[0].Of), Name(line, them)) with { OfQuery = true }, failed)),
                    new BreakStatement(line) { Value = Says(Name(line, said)) },
                ];
            }

            // Q15: an actor of the store finds and changes them as one block, and its answer counts once the disk has what it stands on
            Statement[] Outside()
            {
                var (served, lasts) = (written.Hidden("served"), written.Hidden("lasts"));
                var sent = Call(line, actor, "Change", [], Name(line, named[0].Of), Name(line, ask), new BoolLiteral(line, true)) with { Within = bound, OfQuery = true };
                var once = Call(line, Name(line, on), "Lasts", [], new MemberAccess(line, Name(line, served), "Once", false)) with { OfQuery = true };
                return
                [
                    Held(line, served, Served, new ElseExpression(line, sent, [again, .. ((ElseExpression)Or(sent, failed, Unsure)).Arms])),
                    Held(line, lasts, Types.Bool, Or(once, Unsure)),
                    new IfStatement(line, new UnaryExpression(line, TokenKind.Bang, Name(line, lasts)), new Block(line, [new ContinueStatement(line)], line), null),
                    new BreakStatement(line) { Value = Says(new MemberAccess(line, Name(line, served), "Said", false)) },
                ];
            }

            // the call, whose cases are those of the whole statement
            ElseExpression Or(CallExpression call, params KurzType[] leave) =>
                new(line, call, [.. leave.Select(c => new MatchArm(line, new TypePattern(line, new ReadType(line, c), why), new BreakStatement(line) { Value = Name(line, why) }))]);
        }

        /// <summary>Q10, Q15: the value and the cases as those of a call, so that the arms behind the query handle some of them, by a value or by a jump, and the others leave the code around it.</summary>
        private List<Statement> Given(string all, KurzType cases)
        {
            var give = written.Hidden("give");
            var given = new CallExpression(line, Name(line, give), [], []) { OfQuery = true };
            return
            [
                Held(line, give, new FunctionType([], cases), new LambdaExpression(line, [], Name(line, all), null)),
                new ExpressionStatement(line, query.Handled is { } handled ? new ElseExpression(line, given, handled.Arms) : given),
            ];
        }
    }
}
