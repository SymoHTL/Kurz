using System.Globalization;

namespace Kurz.Compiler.Syntax;

public sealed partial class Parser
{
    /// <summary>
    /// Q1: writes the loops of one query. Each row goes through every clause before the row after it is read, as with Rust's iterators and
    /// C#'s LINQ, so that nothing is made on the way: a <c>where</c> is an <c>if</c>, a second <c>from</c> a loop in the loop, <c>take</c>
    /// a count that leaves the loop. <c>order by</c> and <c>group by</c> need every row first: the loop ends there, its rows kept in lists
    /// of their own, one for each name the clauses after it read, and a second loop runs over them. <c>join</c> reads its second source
    /// into a map once, in front of the loop, as C#'s and Rust's hash joins do.
    /// </summary>
    private sealed class QueryWriter(Parser parser, int line, List<Clause> clauses, RowLoop? rows = null)
    {
        /// <summary>The statements in front of the loop being written, in the query's own block.</summary>
        private readonly List<Statement> front = [];

        /// <summary>The blocks open around the row, the innermost last: what stands in each so far and what it becomes once it is full.</summary>
        private readonly List<(List<Statement> Statements, Func<List<Statement>, IEnumerable<Statement>> Close)> open = [];

        /// <summary>The names of a row the clauses at this place read, in the order they were declared.</summary>
        private List<(string Name, int Line)> names = [];

        /// <summary>The loop being written: its label, which a jump out of it names, and the counts that let it start at all.</summary>
        private Loop loop = new(string.Empty);

        /// <summary>The statements in front of the loop being written, behind the conditions that name no row (Q11).</summary>
        private List<Statement> outside = [];

        /// <summary>What <c>select</c> gives for a row, or null before it.</summary>
        private Expression? selected;

        /// <summary>The one name whose value a row is, so that the query needs no <c>select</c>; null after a second source or a <c>group by</c>.</summary>
        private string? row;

        private sealed class Loop(string label)
        {
            public string Label { get; } = label;

            /// <summary>Whether a jump leaves the loop by its label.</summary>
            public bool Left { get; set; }

            /// <summary>The names of the counts of <c>take</c>, each of which has to be above 0 for the loop to run.</summary>
            public List<string> Limits { get; } = [];

            /// <summary>Whether every row <c>order by</c> gives still reaches the clause being written, so that a count there bounds the rows it has to sort.</summary>
            public bool Whole { get; set; }

            /// <summary>The count of rows a <c>skip</c> passes over in front of <see cref="Most"/>; null for none.</summary>
            public Expression? Skipped { get; set; }

            /// <summary>The count of rows read of those <c>order by</c> gives, so that it sorts no others; null where all are read.</summary>
            public Expression? Most { get; set; }
        }

        public KeywordExpression Write()
        {
            var end = clauses[^1] as EndClause;
            if (end is { Word: "delete" or "update" })
            {
                return Change(end);
            }

            Clauses();
            Need([.. new[] { selected ?? (row is { } one && TakesRow(clauses.Count) ? Name(line, one) : null), end?.Value, end?.Function }.OfType<Expression>()]);
            return Query(end is null ? List() : End(end));
        }

        /// <summary>
        /// The loops of a <c>for</c> over the query, whose <paramref name="body"/> stands where the row would go into the list: the row's
        /// value is <paramref name="variable"/>'s, and the body sees no name of the query (<see cref="Block.Hides"/>).
        /// </summary>
        public Block Write(Token variable, Block body)
        {
            Clauses();
            var value = Value(line);
            Need([value]);
            var same = value is NameExpression row && row.Name == variable.Text;
            var run = body with { Hides = new HiddenRow([.. names.Select(n => n.Name).Where(n => n != variable.Text)], clauses.Exists(c => c is GroupClause)) };
            Here.Add(EachRow(rows!, same ? run : Statements(variable.Line, [Declare(variable.Line, variable.Text, value, "for"), run])));
            loop.Left |= rows!.Left;
            Close();
            return Statements(line, front);
        }

        /// <summary>The body for one row, in a loop of one round where a <c>continue</c> leaves it.</summary>
        public static Block EachRow(RowLoop rows, Block body) => !rows.Continued ? body
            : Statements(body.Line, [new ExpressionStatement(body.Line, new LoopExpression(body.Line, Statements(body.Line, [body, new BreakStatement(body.Line)])) { Label = rows.Next })]);

        private void Clauses()
        {
            for (var i = 0; i < clauses.Count; i++)
            {
                loop.Whole &= clauses[i] is LetClause or SelectClause or SkipClause or TakeClause or EndClause { Word: "first" };
                if (pending.Count > 0 && clauses[i] is not (SelectClause or EndClause))
                {
                    Need(clauses[i] is DistinctClause ? [Value(line)] : [.. Read(clauses[i])]);
                }

                if (i > 0 && pending.Count > 0 && clauses[i] is TableClause or FromClause or JoinClause)
                {
                    Need([.. pending.Where(p => IsRead(p.Name, i)).Select(p => Name(p.Line, p.Name))]); // once, and not for each row of the loop inside
                }

                switch (clauses[i])
                {
                    case ReadsClause r: pending.AddRange(r.Reads); break;
                    case TableClause t: Table(t, first: !clauses.Take(i).Any(c => c is TableClause or FromClause), alone: !clauses.Take(i).Any(c => c is TableClause or FromClause { Hidden: false })); break;
                    case ValueClause { Value: { Type: null } v }: Here.Add(Declare(v.Line, v.Name, v.Value, "row")); break;
                    case ValueClause { Value: { NewRow: true } v }: Here.Add(new AssignOrDeclare(v.Line, v.Name, v.Value) { Query = new QueryLet("new row", []) { Type = v.Type } }); break;
                    case ValueClause { Value: var v }: Here.Add(new VariableDeclaration(v.Line, Modifiers.None, v.Type, v.Name, v.Value) { Slot = true }); break;
                    case FromClause f: From(f, first: !clauses.Take(i).Any(c => c is TableClause or FromClause)); break;
                    case WhereClause w: Where(w); break;
                    case LetClause l: Let(l); break;
                    case JoinClause j: Join(j); break;
                    case OrderClause o: Order(o, i); break;
                    case GroupClause g: Group(g); break;
                    case TakeClause t: Take(t); break;
                    case SkipClause s: Skip(s); break;
                    case DistinctClause d: Distinct(d); break;
                    case SelectClause s: selected = s.Value; break;
                    default: break; // the end, which Write puts behind them
                }
            }
        }

        // ---- the parts of the loops -------------------------------------------------------------

        private List<Statement> Here => open.Count == 0 ? front : open[^1].Statements;

        private void Open(Func<List<Statement>, IEnumerable<Statement>> close) => open.Add(([], close));

        /// <summary>Closes the blocks around the row, the innermost first, and puts the loop behind the statements in front of it.</summary>
        private void Close()
        {
            while (open.Count > 0)
            {
                var (statements, close) = open[^1];
                open.RemoveAt(open.Count - 1);
                var made = close(statements);
                if (open.Count == 0)
                {
                    foreach (var limit in loop.Limits)
                    {
                        made = [If(line, Binary(line, TokenKind.Greater, Name(line, limit), Number(line, 0)), [.. made])];
                    }
                }

                Here.AddRange(made);
            }
        }

        private void StartLoop() => (loop, outside) = (new Loop(rows?.Label ?? parser.Hidden("rows")), Here);

        private BreakStatement Leave(int at)
        {
            loop.Left = true;
            return new BreakStatement(at) { Label = loop.Label };
        }

        private KeywordExpression Query(Expression value)
        {
            Close();
            front.Add(new ExpressionStatement(line, value));
            return new KeywordExpression(line, Statements(line, front)) { Query = true };
        }

        private static Block Statements(int at, List<Statement> statements) => new(at, statements, at);

        private static NameExpression Name(int at, string name) => new(at, name);

        /// <summary>A variable read for the last time: its value goes on with the count it holds.</summary>
        private static NameExpression Last(int at, string name) => new(at, name) { Last = true };

        private static IntegerLiteral Number(int at, int value) => new(at, new IntegerLiteralValue(value.ToString(CultureInfo.InvariantCulture), 10, string.Empty));

        private static BinaryExpression Binary(int at, TokenKind op, Expression left, Expression right) => new(at, op, left, right);

        private static IfStatement If(int at, Expression condition, List<Statement> then, List<Statement>? other = null) =>
            new(at, condition, Statements(at, then), other is null ? null : Statements(at, other));

        private static AssignOrDeclare Set(int at, string name, Expression value) => new(at, name, value);

        /// <summary>A variable of the row that <paramref name="value"/> declares, whose type gives the lists and the values it feeds theirs.</summary>
        private static AssignOrDeclare Declare(int at, string name, Expression value, string word, params QueryFeed[] feeds) => new(at, name, value) { Query = new QueryLet(word, feeds) };

        /// <summary>A variable in front of the loop whose type the first value that feeds it gives.</summary>
        private string Cell(string what)
        {
            var name = parser.Hidden(what);
            front.Add(new VariableDeclaration(line, Modifiers.Mut, null, name, null) { Cell = true });
            return name;
        }

        private string Variable(List<Statement> to, int at, string what, string? type, Expression value)
        {
            var name = parser.Hidden(what);
            to.Add(new VariableDeclaration(at, Modifiers.Mut, type is null ? null : new NamedType(at, type, []), name, value) { Slot = true });
            return name;
        }

        /// <summary>A list of <c>int</c> in front of the loop.</summary>
        private string Numbers(string what)
        {
            var name = parser.Hidden(what);
            front.Add(new VariableDeclaration(line, Modifiers.Mut, new NamedType(line, "List", [new NamedType(line, "int", [])]), name, new ListLiteral(line, [])) { Slot = true });
            return name;
        }

        private static ExpressionStatement Add(int at, string list, Expression value) =>
            new(at, new CallExpression(at, new MemberAccess(at, Name(at, list), "Add", false), [], [new Argument(at, null, ArgumentWord.None, value)]));

        private static IndexExpression At(int at, string list, Expression index) => new(at, Name(at, list), index);

        private static Assignment Write(int at, string list, Expression index, Expression value) => new(at, At(at, list, index), value);

        private static MemberAccess Count(int at, string list) => new(at, Name(at, list), "Count", false);

        private static CallExpression Built(int at, string name, params Expression[] values) =>
            new(at, Name(at, name), [], [.. values.Select(v => new Argument(at, null, ArgumentWord.None, v))]);

        /// <summary><c>name = name + 1</c>.</summary>
        private static AssignOrDeclare Step(int at, string name) => Set(at, name, Binary(at, TokenKind.Plus, Name(at, name), Number(at, 1)));

        // ---- a table of a store -----------------------------------------------------------------

        /// <summary>Q10: what the clauses at this place can read of the rows under the cursors and none before it did.</summary>
        private readonly List<TableValue> pending = [];

        /// <summary>Q10: declares what these expressions are the first to read of a row under a cursor.</summary>
        private void Need(IReadOnlyList<Expression> read)
        {
            foreach (var value in pending.Where(p => read.Any(e => Reads(e, p.Name))).ToList())
            {
                if (!pending.Remove(value))
                {
                    continue; // another value of the row is made of it
                }

                Need([value.Value]);
                Here.Add(Declare(value.Line, value.Name, value.Value, "row"));
                names.Add((value.Name, value.Line));
            }
        }

        /// <summary>Q10: the loop over the rows of a table, <c>while cursor.Move() { }</c> in the place of one over a list, <paramref name="alone"/> where the query names no row in front of it, whose loops can go over the values that it looks for.</summary>
        private void Table(TableClause t, bool first, bool alone)
        {
            if (first)
            {
                StartLoop();
            }

            row = alone ? t.Name.Text : null;
            Here.Add(Declare(t.Line, t.Cursor, t.Rows, "row"));
            var current = loop;
            Expression move = new CallExpression(t.Line, new MemberAccess(t.Line, Name(t.Line, t.Cursor), "Move", false), [], []);
            if (t.State is { } state)
            {
                // Q3: the rows in front that have no partner go on once, the row of this source being null
                Here.Add(new VariableDeclaration(t.Line, Modifiers.Mut, new NamedType(t.Line, "int", []), state, Number(t.Line, 0)) { Slot = true });
                move = t.Asked is { } asked ? Binary(t.Line, TokenKind.AmpersandAmpersand, Binary(t.Line, TokenKind.NotEqual, Name(t.Line, asked), new NullLiteral(t.Line)), move) : move;
                Open(body => [new WhileStatement(t.Line, Binary(t.Line, TokenKind.NotEqual, Name(t.Line, state), Number(t.Line, 2)), Statements(t.Line,
                [
                    If(t.Line, move, [Set(t.Line, state, Number(t.Line, 1))],
                    [
                        If(t.Line, Binary(t.Line, TokenKind.EqualEqual, Name(t.Line, state), Number(t.Line, 1)), [new BreakStatement(t.Line)]),
                        Set(t.Line, state, Number(t.Line, 2)),
                    ]),
                    .. body,
                ]))]);
            }
            else
            {
                Open(body => [new WhileStatement(t.Line, move, Statements(t.Line, body)) { Label = first && current.Left ? current.Label : null }]);
            }

            pending.AddRange(t.Reads);
        }

        // ---- the clauses ------------------------------------------------------------------------

        private void From(FromClause f, bool first)
        {
            if (first)
            {
                StartLoop();
                row = f.Second is null ? f.Name.Text : null;
            }
            else
            {
                row = null;
            }

            var current = loop;
            var source = first ? Sourced(f.Source) : f.Source;
            Open(body => [new ForInStatement(f.Line, f.Name.Text, f.Name.Line, source, Statements(f.Line, body), f.Second is null ? null : new LoopName(f.Second.Line, f.Second.Text)) { Label = first && current.Left ? current.Label : null, Query = true }]);
            names.Add((f.Name.Text, f.Name.Line));
            if (f.Second is { } second)
            {
                names.Add((second.Text, second.Line));
            }
        }

        /// <summary>
        /// Q1, Q3, Q5, Q8: the first source, which is evaluated before a <c>join</c>'s source, the count of a <c>take</c> or a <c>skip</c>, and
        /// the start value and the function of <c>aggregate</c>, as C# evaluates the receiver of a call before its arguments *(assumed)*. They
        /// stand in front of the loop, so where one of them can do more than give a value, a source that can too stands in a variable in front
        /// of it, and so does the end of a range. A list that a variable or a field holds is read as it is when the loop starts, with what they
        /// changed in it.
        /// </summary>
        private Expression Sourced(Expression source)
        {
            if (!clauses.Skip(1).TakeWhile(c => c is not (OrderClause or GroupClause)).Any(Evaluates))
            {
                return source;
            }

            return Unparenthesized(source) switch
            {
                RangeExpression { Start: { } start, End: { } end } r => r with { Start = First(start), End = First(end) },
                CallExpression { Callee: MemberAccess { Member: "Parallel" } view } c => IsRead(view.Target) ? c : c with { Callee = view with { Target = First(view.Target) } }, // Z9: no variable holds a view
                _ => IsRead(source) ? source : First(source),
            };

            Expression First(Expression e) => IsLiteral(e) ? e : Name(e.Line, Variable(front, e.Line, "source", null, e));

            static bool Evaluates(Clause c) => c switch
            {
                JoinClause { Source: RangeExpression { Start: { } start, End: { } end } } => !IsRead(start) || !IsRead(end),
                JoinClause j => !IsRead(j.Source),
                TakeClause t => !IsRead(t.Count),
                SkipClause s => !IsRead(s.Count),
                EndClause { Word: "aggregate" } e => (e.Value is { } start && !IsRead(start)) || !IsFolded(e.Function!),
                _ => false,
            };
        }

        private static bool IsLiteral(Expression e) => Unparenthesized(e) is IntegerLiteral or RealLiteral or UnitLiteral or CharLiteral or BoolLiteral or NullLiteral or StringLiteral { Segments: [] or [TextSegment] };

        /// <summary>Whether evaluating the expression only reads: a literal, a variable or a field.</summary>
        private static bool IsRead(Expression e) => IsLiteral(e) || Unparenthesized(e) switch
        {
            NameExpression or ThisExpression or TypeMemberAccess => true,
            MemberAccess m => IsRead(m.Target),
            _ => false,
        };

        /// <summary>Whether the function of <c>aggregate</c> is a lambda, whose body stands in the loop, or a name that a call can take.</summary>
        private static bool IsFolded(Expression function) => Unparenthesized(function) is LambdaExpression || IsRead(function);

        private void Where(WhereClause w) => Open(body => [If(w.Line, w.Condition, body) with { Query = "where" }]);

        private void Let(LetClause l)
        {
            Here.Add(Declare(l.Name.Line, l.Name.Text, l.Value, "let"));
            names.Add((l.Name.Text, l.Name.Line));
        }

        /// <summary>
        /// The rows of the second source in a list, those of one key in a ring of <c>int</c> places, and a map from the key to the last of
        /// them, so that they come in the order of their source; a row with a key of null is in no ring, as in C#'s <c>join</c>.
        /// </summary>
        private void Join(JoinClause j)
        {
            var at = j.Line;
            var (items, ends, ring) = (Cell("items"), Cell("ends"), Numbers("ring"));
            var (item, key, end) = (parser.Hidden("item"), parser.Hidden("key"), parser.Hidden("end"));
            var place = parser.Hidden("place");
            outside.Add(new ForInStatement(at, j.Name.Text, j.Name.Line, j.Source, Statements(at,
            [
                Declare(at, item, Name(at, j.Name.Text), "list", new QueryFeed(items, QueryShape.List)),
                Declare(at, key, j.Inner, "join", new QueryFeed(ends, QueryShape.Places)),
                Declare(at, place, Count(at, items), "place"),
                Add(at, items, Last(at, item)),
                If(at, Binary(at, TokenKind.NotEqual, Name(at, key), new NullLiteral(at)),
                [
                    Declare(at, end, At(at, ends, Name(at, key)), "place"),
                    If(at, Binary(at, TokenKind.EqualEqual, Name(at, end), new NullLiteral(at)), [Add(at, ring, Name(at, place))],
                    [
                        Add(at, ring, At(at, ring, Name(at, end))),
                        Write(at, ring, Name(at, end), Name(at, place)),
                    ]),
                    Write(at, ends, Last(at, key), Name(at, place)),
                ],
                [
                    Add(at, ring, Name(at, place)),
                ]) with { Query = "join" },
            ])) { Query = true, Fills = [items, ends, ring] });

            var (outer, last, now) = (parser.Hidden("key"), parser.Hidden("last"), parser.Hidden("at"));
            Here.Add(Declare(at, outer, j.Outer, "join", new QueryFeed(ends, QueryShape.Asks)));
            Expression After(string from) => At(at, ring, Name(at, from));
            if (!j.Optional)
            {
                Open(body =>
                [
                    If(at, Binary(at, TokenKind.NotEqual, Name(at, outer), new NullLiteral(at)),
                    [
                        Declare(at, last, At(at, ends, Last(at, outer)), "place"),
                        If(at, Binary(at, TokenKind.NotEqual, Name(at, last), new NullLiteral(at)),
                        [
                            new VariableDeclaration(at, Modifiers.Mut, new NamedType(at, "int", []), now, Name(at, last)) { Slot = true },
                            new ExpressionStatement(at, new LoopExpression(at, Statements(at,
                            [
                                Set(at, now, After(now)),
                                Declare(j.Name.Line, j.Name.Text, At(at, items, Name(at, now)), "row"),
                                .. body,
                                .. Ends(body) ? [] : new Statement[] { If(at, Binary(at, TokenKind.EqualEqual, Name(at, now), Name(at, last)), [new BreakStatement(at)]) },
                            ]))),
                        ]),
                    ]) with { Query = "join" },
                ]);
            }
            else
            {
                // `join o? in orders on ...`: a row of the first source with none of the second one's goes on once, `o` being null
                Open(body =>
                [
                    new VariableDeclaration(at, Modifiers.Mut, new NullableType(at, new NamedType(at, "int", [])), last, new NullLiteral(at)) { Slot = true },
                    If(at, Binary(at, TokenKind.NotEqual, Name(at, outer), new NullLiteral(at)), [Set(at, last, At(at, ends, Last(at, outer)))]) with { Query = "join" },
                    new VariableDeclaration(at, Modifiers.Mut, new NamedType(at, "int", []), now, Binary(at, TokenKind.QuestionQuestion, Name(at, last), new UnaryExpression(at, TokenKind.Minus, Number(at, 1)))) { Slot = true },
                    new ExpressionStatement(at, new LoopExpression(at, Statements(at,
                    [
                        If(at, Binary(at, TokenKind.NotEqual, Name(at, last), new NullLiteral(at)), [Set(at, now, After(now))]),
                        Declare(j.Name.Line, j.Name.Text, Built(at, "at$", Name(at, items), Name(at, now)), "row"),
                        .. body,
                        .. Ends(body) ? [] : new Statement[] { If(at, Binary(at, TokenKind.BarBar, Binary(at, TokenKind.EqualEqual, Name(at, last), new NullLiteral(at)), Binary(at, TokenKind.EqualEqual, Name(at, now), Name(at, last))), [new BreakStatement(at)]) },
                    ]))),
                ]);
            }

            names.Add((j.Name.Text, j.Name.Line));
            row = null;
        }

        /// <summary>Whether the statements end in a jump out of the loop, so that nothing after them is reached: a <c>break</c>, or a <c>loop</c> whose own body ends so.</summary>
        private static bool Ends(IReadOnlyList<Statement> body) => body is [.., BreakStatement] || (body is [.., ExpressionStatement { Expression: LoopExpression l }] && Ends(l.Body.Statements));

        /// <summary>A list of each key and one of each name the clauses after it read, and the loop over the rows in the keys' order, equal ones in the order they came.</summary>
        private void Order(OrderClause o, int index)
        {
            var keys = new List<string>();
            foreach (var (key, _) in o.Keys)
            {
                var (kept, value) = (Cell("keys"), parser.Hidden("key"));
                Here.Add(Declare(key.Line, value, key, "order by", new QueryFeed(kept, QueryShape.List)));
                Here.Add(Add(key.Line, kept, Last(key.Line, value)));
                keys.Add(kept);
            }

            KeepPending(index + 1);
            var after = names.Where(n => IsRead(n.Name, index + 1)).ToList();
            var lists = Keep(after);
            Close();
            StartLoop();
            var place = parser.Hidden("place");
            var current = loop;
            current.Whole = true;
            Open(body =>
            [
                new ForInStatement(o.Line, place, o.Line, Built(o.Line, "order$" + string.Concat(o.Keys.Select(k => k.Descending ? 'd' : 'a')),
                [
                    .. keys.Select(k => Name(o.Line, k)),
                    .. current.Most is { } most ? [most] : Array.Empty<Expression>(),
                    .. current is { Most: not null, Skipped: { } skipped } ? [skipped] : Array.Empty<Expression>(),
                ]), Statements(o.Line, body)) { Label = current.Left ? current.Label : null },
            ]);
            names = after;
            Restore(lists, place);
        }

        /// <summary>Q10: reads of the row under a cursor what a clause from <paramref name="from"/> on reads, since the loop over the cursor ends here.</summary>
        private void KeepPending(int from)
        {
            foreach (var value in pending.Where(p => IsRead(p.Name, from)).ToList())
            {
                Need([Name(value.Line, value.Name)]);
            }

            pending.Clear();
        }

        /// <summary>Keeps the names' values of each row in lists, one for each name.</summary>
        private List<(string Name, int Line, string List)> Keep(List<(string Name, int Line)> kept)
        {
            var lists = new List<(string, int, string)>();
            foreach (var (name, at) in kept)
            {
                var (list, value) = (Cell("kept"), parser.Hidden("value"));
                Here.Add(Declare(at, value, Name(at, name), "list", new QueryFeed(list, QueryShape.List)));
                Here.Add(Add(at, list, Last(at, value)));
                lists.Add((name, at, list));
            }

            return lists;
        }

        private void Restore(List<(string Name, int Line, string List)> lists, string place)
        {
            foreach (var (name, at, list) in lists)
            {
                Here.Add(Declare(at, name, At(at, list, Name(at, place)), "row"));
            }
        }

        /// <summary>Whether something from this clause on takes the row of a query without <c>select</c>: these words at the end ask only whether there is one, and <c>distinct</c> compares it.</summary>
        private bool TakesRow(int from) => clauses[^1] is not EndClause { Word: "count" or "any" or "all" } || clauses.Skip(from).Any(c => c is DistinctClause);

        /// <summary>Whether a clause from <paramref name="from"/> on names it, or the row itself is what the query gives.</summary>
        private bool IsRead(string name, int from)
        {
            if (row == name && selected is null && TakesRow(from) && !clauses.Skip(from).Any(c => c is SelectClause or GroupClause))
            {
                return true;
            }

            return clauses.Skip(from).SelectMany(Read).Any(e => Reads(e, name));
        }

        internal static IEnumerable<Expression> Read(Clause clause) => clause switch
        {
            FromClause f => [f.Source],
            TableClause t => [t.Rows],
            ValueClause v => [v.Value.Value],
            WhereClause w => [w.Condition],
            LetClause l => [l.Value],
            JoinClause j => [j.Source, j.Outer, j.Inner],
            OrderClause o => o.Keys.Select(k => k.Key),
            GroupClause g => [.. g.Keys.Select(k => k.Key), .. g.Values.Select(v => v.Value).OfType<Expression>()],
            TakeClause t => [t.Count],
            SkipClause s => [s.Count],
            SelectClause s => [s.Value],
            EndClause e => [.. new[] { e.Value, e.Function }.OfType<Expression>()],
            _ => [],
        };

        /// <summary>
        /// A map from the key to the number of its group, in the order their first rows came, a list of each key and one of each value the
        /// clauses after it count, and the loop over the groups.
        /// </summary>
        private void Group(GroupClause g)
        {
            var at = g.Line;
            var (numbers, groups, group) = (Cell("groups"), Variable(front, at, "count", "int", Number(at, 0)), parser.Hidden("group"));
            var keys = new List<(string Name, int Line, string List, string Value)>();
            foreach (var (name, keyLine, key) in g.Keys)
            {
                var (list, value) = (Cell("keys"), parser.Hidden("key"));
                QueryFeed[] feeds = g.Keys.Count == 1 ? [new(list, QueryShape.List), new(numbers, QueryShape.Places)] : [new(list, QueryShape.List)];
                Here.Add(Declare(keyLine, value, key, "group by", feeds));
                keys.Add((name, keyLine, list, value));
            }

            var whole = keys[0].Value;
            if (keys.Count > 1)
            {
                whole = parser.Hidden("key");
                Here.Add(Declare(at, whole, parser.RowOf(at, [.. keys.Select(k => (k.Name, k.Line, (Expression)Name(k.Line, k.Value)))]), "group by", new QueryFeed(numbers, QueryShape.Places)));
            }

            Here.Add(Declare(at, group, Binary(at, TokenKind.QuestionQuestion, At(at, numbers, Name(at, whole)), Name(at, groups)), "place"));
            Here.Add(If(at, Binary(at, TokenKind.EqualEqual, Name(at, group), Name(at, groups)),
            [
                Step(at, groups),
                Write(at, numbers, Name(at, whole), Name(at, group)),
                .. keys.Select(k => Add(k.Line, k.List, Name(k.Line, k.Value))),
            ]));

            var values = g.Values.Select(v => (Value: v, Read: Counted(v, group))).ToList();
            pending.Clear();
            Close();
            StartLoop();
            var current = loop;
            var dropped = names.Select(n => n.Name).ToList();
            Open(body => [new ForInStatement(at, group, at, new RangeExpression(at, Number(at, 0), Name(at, groups), Inclusive: false), Statements(at, body)) { Label = current.Left ? current.Label : null, Dropped = dropped }]);
            names = [];
            foreach (var key in keys)
            {
                Here.Add(Declare(key.Line, key.Name, At(key.Line, key.List, Name(key.Line, group)), "key"));
                names.Add((key.Name, key.Line));
            }

            foreach (var (value, read) in values)
            {
                Here.AddRange(read.Before);
                Here.Add(Declare(value.Line, value.Name, read.Value, value.Word == "count" ? "group count" : "row"));
                names.Add((value.Name, value.Line));
            }

            row = null;
        }

        /// <summary>Counts one row into the value of its group, and gives what reads the value in the loop over the groups: an expression, with statements before it for a list.</summary>
        private (List<Statement> Before, Expression Value) Counted(GroupValue v, string group) => v.Word == "list" ? Listed(v, group) : ([], Summed(v, group));

        /// <summary>
        /// The rows of each group: the rows of all in one list, those of one group in a ring of <c>int</c> places as <see cref="Join"/> keeps
        /// them, and the place of the last of each. The loop over the groups makes the group's list of them, in the order they came.
        /// </summary>
        private (List<Statement> Before, Expression Value) Listed(GroupValue v, string group)
        {
            var at = v.Line;
            var (rows, ring, ends) = (Cell("list"), Numbers("ring"), Numbers("ends"));
            var (value, place) = (parser.Hidden("value"), parser.Hidden("place"));
            Expression End() => At(at, ends, Name(at, group));
            Here.Add(Declare(at, value, v.Value!, "list", new QueryFeed(rows, QueryShape.List)));
            Here.Add(Declare(at, place, Count(at, rows), "place"));
            Here.Add(Add(at, rows, Last(at, value)));
            Here.Add(If(at, Binary(at, TokenKind.EqualEqual, Name(at, group), Count(at, ends)),
            [
                Add(at, ring, Name(at, place)),
                Add(at, ends, Name(at, place)),
            ],
            [
                Add(at, ring, At(at, ring, End())),
                Write(at, ring, End(), Name(at, place)),
                Write(at, ends, Name(at, group), Name(at, place)),
            ]));

            var (made, now, item) = (parser.Hidden("list"), parser.Hidden("at"), parser.Hidden("item"));
            return ([
                new VariableDeclaration(at, Modifiers.Mut, null, made, null) { Cell = true },
                new VariableDeclaration(at, Modifiers.Mut, new NamedType(at, "int", []), now, End()) { Slot = true },
                new ExpressionStatement(at, new LoopExpression(at, Statements(at,
                [
                    Set(at, now, At(at, ring, Name(at, now))),
                    Declare(at, item, At(at, rows, Name(at, now)), "row", new QueryFeed(made, QueryShape.List)),
                    Add(at, made, Last(at, item)),
                    If(at, Binary(at, TokenKind.EqualEqual, Name(at, now), End()), [new BreakStatement(at)]),
                ]))),
            ], Last(at, made));
        }

        /// <summary>Counts one row into the number or the value its group has so far, and gives the expression that reads it.</summary>
        private Expression Summed(GroupValue v, string group)
        {
            var at = v.Line;
            var here = Here;
            Expression Of(string list) => At(at, list, Name(at, group));
            IfStatement FirstOr(string list, Expression first, List<Statement>? other) =>
                If(at, Binary(at, TokenKind.EqualEqual, Name(at, group), Count(at, list)), [Add(at, list, first)], other);
            string Counts()
            {
                var counts = Numbers("counts");
                here.Add(FirstOr(counts, Number(at, 1), [Write(at, counts, Name(at, group), Binary(at, TokenKind.Plus, Of(counts), Number(at, 1)))]));
                return counts;
            }

            if (v.Word == "count")
            {
                return Of(Counts());
            }

            var value = parser.Hidden("value");
            if (v.Word is "any" or "all")
            {
                var held = parser.Hidden(v.Word);
                front.Add(new VariableDeclaration(at, Modifiers.Mut, new NamedType(at, "List", [new NamedType(at, "bool", [])]), held, new ListLiteral(at, [])) { Slot = true });
                here.Add(FirstOr(held, new BoolLiteral(at, v.Word == "all"), null));
                here.Add(v.Word == "any"
                    ? If(at, v.Value!, [Write(at, held, Name(at, group), new BoolLiteral(at, true))]) with { Query = "any" }
                    : If(at, v.Value!, [], [Write(at, held, Name(at, group), new BoolLiteral(at, false))]) with { Query = "all" });
                return Of(held);
            }

            var list = Cell(v.Word);
            here.Add(Declare(at, value, v.Value!, v.Word, new QueryFeed(list, v.Word is "sum" or "average" ? QueryShape.Sums : QueryShape.List)));
            switch (v.Word)
            {
                case "sum":
                    here.Add(FirstOr(list, Name(at, value), [Write(at, list, Name(at, group), Binary(at, TokenKind.Plus, Of(list), Name(at, value)))]));
                    return Built(at, "sum$", Of(list));
                case "average":
                    here.Add(FirstOr(list, Name(at, value), [Write(at, list, Name(at, group), Binary(at, TokenKind.Plus, Of(list), Name(at, value)))]));
                    return Built(at, "mean$", Of(list), Of(Counts()));
                case "min" or "max":
                    here.Add(FirstOr(list, Name(at, value), [If(at, Better(at, v.Word, Name(at, value), Of(list)), [Write(at, list, Name(at, group), Name(at, value))])]));
                    return Of(list);
                case "first":
                    here.Add(FirstOr(list, Name(at, value), null));
                    return Of(list);
                default: // `last`
                    here.Add(FirstOr(list, Name(at, value), [Write(at, list, Name(at, group), Name(at, value))]));
                    return Of(list);
            }
        }

        /// <summary>X8's order: whether the value takes the place of the least or the greatest so far, of equal ones the first staying.</summary>
        private static CallExpression Better(int at, string word, Expression value, Expression best) =>
            word == "min" ? Built(at, "before$", value, best) : Built(at, "before$", best, value);

        private void Take(TakeClause t)
        {
            var current = loop;
            var (limit, taken) = (Variable(front, t.Line, "take", "int", t.Count), Variable(front, t.Line, "taken", "int", Number(t.Line, 0)));
            current.Limits.Add(limit);
            if (current.Whole)
            {
                (current.Most, current.Whole) = (Name(t.Line, limit), false);
            }

            Open(body => Ends(body) ? body :
            [
                .. body,
                Step(t.Line, taken),
                If(t.Line, Binary(t.Line, TokenKind.EqualEqual, Name(t.Line, taken), Name(t.Line, limit)), [Leave(t.Line)]),
            ]);
        }

        private void Skip(SkipClause s)
        {
            var (limit, skipped) = (Variable(front, s.Line, "skip", "int", s.Count), Variable(front, s.Line, "skipped", "int", Number(s.Line, 0)));
            loop.Whole &= loop.Skipped is null; // one `skip` is counted, as a second one's count could overflow with it
            loop.Skipped ??= Name(s.Line, limit);
            Open(body => [If(s.Line, Binary(s.Line, TokenKind.Less, Name(s.Line, skipped), Name(s.Line, limit)), [Step(s.Line, skipped)], body)]);
        }

        private void Distinct(DistinctClause d)
        {
            var (seen, value) = (Cell("seen"), parser.Hidden("value"));
            Here.Add(Declare(d.Line, value, Value(d.Line), "distinct", new QueryFeed(seen, QueryShape.Places)));
            if (selected is not null)
            {
                selected = Name(selected.Line, value);
            }

            Open(body => [If(d.Line, Binary(d.Line, TokenKind.EqualEqual, At(d.Line, seen, Name(d.Line, value)), new NullLiteral(d.Line)), [Write(d.Line, seen, Name(d.Line, value), Number(d.Line, 1)), .. body])]);
        }

        /// <summary>What a row gives: what <c>select</c> says, or the one name it has.</summary>
        private Expression Value(int at) => selected ?? (row is { } name ? Name(at, name) : throw new ParseError(at, "say what to `select` (Q7)"));

        // ---- the end ----------------------------------------------------------------------------

        private NameExpression List()
        {
            var value = Value(line);
            var (list, item) = (Cell("list"), parser.Hidden("value"));
            Here.Add(Declare(value.Line, item, value, "select", new QueryFeed(list, QueryShape.List)));
            Here.Add(Add(value.Line, list, Last(value.Line, item)));
            return Last(line, list);
        }

        private Expression End(EndClause e)
        {
            var at = e.Line;
            var value = parser.Hidden("value");
            switch (e.Word)
            {
                case "count":
                {
                    var count = Variable(front, at, "count", "int", Number(at, 0));
                    Unread();
                    Here.Add(Step(at, count));
                    return Name(at, count);
                }

                case "any" or "all":
                {
                    var held = Variable(front, at, e.Word, "bool", new BoolLiteral(at, e.Word == "all"));
                    List<Statement> decided = [Set(at, held, new BoolLiteral(at, e.Word == "any")), Leave(at)];
                    if (e.Value is null)
                    {
                        Unread();
                        Here.AddRange(decided);
                    }
                    else
                    {
                        Here.Add((e.Word == "any" ? If(at, e.Value, decided) : If(at, e.Value, [], decided)) with { Query = e.Word });
                    }

                    return Name(at, held);
                }

                case "sum":
                {
                    var sum = Cell("sum");
                    Here.Add(Declare(at, value, e.Value ?? Value(at), "sum", new QueryFeed(sum, QueryShape.Sum)));
                    Here.Add(Set(at, sum, Binary(at, TokenKind.Plus, Name(at, sum), Name(at, value))));
                    return Built(at, "sum$", Name(at, sum));
                }

                case "average":
                {
                    var (sum, count) = (Cell("sum"), Variable(front, at, "count", "int", Number(at, 0)));
                    Here.Add(Declare(at, value, e.Value ?? Value(at), "average", new QueryFeed(sum, QueryShape.Sum)));
                    Here.Add(Set(at, sum, Binary(at, TokenKind.Plus, Name(at, sum), Name(at, value))));
                    Here.Add(Step(at, count));
                    return Built(at, "average$", Name(at, sum), Name(at, count));
                }

                case "min" or "max":
                {
                    var best = Cell(e.Word);
                    Here.Add(Declare(at, value, e.Value ?? Value(at), e.Word, new QueryFeed(best, QueryShape.Value)));
                    Here.Add(If(at, Binary(at, TokenKind.BarBar, Binary(at, TokenKind.EqualEqual, Name(at, best), new NullLiteral(at)), Better(at, e.Word, Name(at, value), Name(at, best))), [Set(at, best, Last(at, value))]));
                    return Last(at, best);
                }

                case "first" or "last":
                {
                    var found = Cell(e.Word);
                    Here.Add(Declare(at, value, Value(at), e.Word, new QueryFeed(found, QueryShape.Value)));
                    Here.Add(Set(at, found, Last(at, value)));
                    if (e.Word == "first")
                    {
                        Here.Add(Leave(at));
                        loop.Most ??= loop.Whole ? Number(at, 1) : null;
                    }

                    return Last(at, found);
                }

                default:
                    return Aggregate(e, value);
            }

            // Q8: what `select` gives is made for each row that the word counts, as C#'s `Count` runs the function of a `Select` before it
            void Unread()
            {
                if (selected is not null && !(selected is NameExpression { Name: var name } && name.Contains('$')))
                {
                    Here.Add(Declare(selected.Line, value, selected, "row"));
                }
            }
        }

        /// <summary>C#'s two forms of <c>Aggregate</c>: from the first value, null where there is none, and from a start value, whose type the result takes.</summary>
        private NameExpression Aggregate(EndClause e, string value)
        {
            var at = e.Line;
            string so;
            if (e.Value is { } start)
            {
                so = Variable(front, at, "so", null, start);
                var function = Once(e.Function!);
                Here.Add(Declare(at, value, Value(at), "row"));
                Here.AddRange(Folded(function, so, value, at));
                return Last(at, so);
            }

            so = Cell("so");
            var folds = Once(e.Function!);
            Here.Add(Declare(at, value, Value(at), "aggregate", new QueryFeed(so, QueryShape.Value)));
            Here.Add(If(at, Binary(at, TokenKind.EqualEqual, Name(at, so), new NullLiteral(at)), [Set(at, so, Last(at, value))], Folded(folds, so, value, at)));
            return Last(at, so);

            // Q8: a function that an expression gives is evaluated once, in front of the loop, as C# evaluates an argument, and so is the value whose method is the function
            Expression Once(Expression function) => IsFolded(function) ? function
                : Unparenthesized(function) is MemberAccess m ? m with { Target = Held(m.Target) }
                : Held(function);

            Expression Held(Expression x) => Name(x.Line, Variable(front, x.Line, "with", null, x));
        }

        /// <summary>The value so far and a row's, put into the function: into the body of a lambda with an expression, whose parameters are variables of the row, or a call of the function.</summary>
        private static List<Statement> Folded(Expression function, string so, string value, int at)
        {
            if (Unparenthesized(function) is not LambdaExpression lambda)
            {
                return [Set(at, so, new CallExpression(function.Line, function, [], [new Argument(at, null, ArgumentWord.None, Name(at, so)), new Argument(at, null, ArgumentWord.None, Name(at, value))]))];
            }

            if (lambda is not { Parameters: [{ Type: null, Mut: false, Move: false } a, { Type: null, Mut: false, Move: false } b], ExpressionBody: { } body })
            {
                throw new ParseError(lambda.Line, "`aggregate` takes a function of two values, `(a, b) => a + b`, whose body is an expression (Q8)");
            }

            return [Declare(a.Line, a.Name, Name(at, so), "key"), Declare(b.Line, b.Name, Name(at, value), "key"), Set(at, so, body)];
        }

        /// <summary>Q15: the table that <c>Scan()</c> and <c>By(...)</c> stand behind; the source itself where neither does.</summary>
        private static Expression BehindTable(Expression source) =>
            source is CallExpression { Callee: MemberAccess { Conditional: false, Member: "Scan" or "By" } word } ? BehindTable(word.Target) : source;

        /// <summary> <c>delete</c> and <c>update</c>: a list of the rows that stay and the new values, in their order, which takes the place
        /// of the source once every row was read, so that a crash in a condition or a value leaves the source as it was. The source is a
        /// variable or a field, or a path of fields to one, which the parser holds it to (Q9), so that naming it a second time evaluates
        /// nothing again.
        /// </summary>
        private KeywordExpression Change(EndClause end)
        {
            var at = end.Line;
            var from = (FromClause)clauses[0];
            var changedPlace = BehindTable(from.Source);
            if (from.Second is not null || !IsPlace(changedPlace) || changedPlace is not (NameExpression or MemberAccess)
                || clauses.Skip(1).SkipLast(1).FirstOrDefault(c => c is not (WhereClause or LetClause or TakeClause or SkipClause)) is not null)
            {
                throw new ParseError(at, $"`{end.Word}` changes the rows of one list that is a variable or a field, after `where`, `let`, `take` and `skip` alone (Q9)");
            }

            StartLoop();
            var (list, kept, changed) = (Cell("list"), parser.Hidden("kept"), Variable(front, at, "changed", "int", Number(at, 0)));
            var hit = parser.Hidden("hit");
            Open(body =>
            [
                new ForInStatement(from.Line, from.Name.Text, from.Name.Line, from.Source, Statements(from.Line,
                [
                    Declare(from.Name.Line, kept, Name(from.Name.Line, from.Name.Text), end.Word, new QueryFeed(list, QueryShape.List)),
                    new VariableDeclaration(at, Modifiers.Mut, new NamedType(at, "bool", []), hit, new BoolLiteral(at, false)) { Slot = true },
                    .. body,
                    If(at, Name(at, hit), [Step(at, changed)], [Add(at, list, Last(at, kept))]),
                ])) { Query = true },
            ]);
            foreach (var clause in clauses.Skip(1).SkipLast(1))
            {
                switch (clause)
                {
                    case WhereClause w: Where(w); break;
                    case LetClause l: Let(l); break;
                    case SkipClause s: Skip(s); break;
                    case TakeClause t:
                    {
                        var (limit, taken) = (Variable(front, t.Line, "take", "int", t.Count), Variable(front, t.Line, "taken", "int", Number(t.Line, 0)));
                        Open(body => [If(t.Line, Binary(t.Line, TokenKind.Less, Name(t.Line, taken), Name(t.Line, limit)), [Step(t.Line, taken), .. body])]);
                        break;
                    }

                    default: break;
                }
            }

            if (end.Value is { } value)
            {
                var made = parser.Hidden("value");
                Here.Add(Declare(at, made, value, "update", new QueryFeed(list, QueryShape.List)));
                Here.Add(Add(at, list, Last(at, made)));
            }

            Here.Add(Set(at, hit, new BoolLiteral(at, true)));
            Close();
            Statement written = changedPlace is NameExpression name
                ? new AssignOrDeclare(at, name.Name, Last(at, list)) { Query = new QueryLet(end.Word, []) }
                : new Assignment(at, changedPlace, Last(at, list));
            front.Add(If(at, Binary(at, TokenKind.Greater, Name(at, changed), Number(at, 0)), [written]));
            front.Add(new ExpressionStatement(at, Name(at, changed)));
            return new KeywordExpression(line, Statements(line, front)) { Query = true, Changes = end.Word };
        }
    }
}
