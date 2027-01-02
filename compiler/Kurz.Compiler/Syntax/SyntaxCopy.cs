namespace Kurz.Compiler.Syntax;

/// <summary>
/// T33: a copy of a function's syntax in which every node is new, so that the checker can type each copy of a generic function that
/// reads its type apart from the others (its model keys a node by its reference), and a walk of a function's syntax that shows each
/// expression to a visitor. The tree is the parser's and is never changed. A declaration nested in a body, a type's, a function's,
/// a block of C functions' and a <c>use</c>, is kept as it is: the checker says <c>not supported</c> to it there (F1) and keeps no
/// type of it. Each copied expression names the one of the text it comes from (<see cref="Expression.Origin"/>).
/// </summary>
public static class SyntaxCopy
{
    /// <summary>A new declaration with the same text, every node of its parameters, its result and its body new.</summary>
    public static FunctionDeclaration Copy(FunctionDeclaration d) => new Copier(null).Function(d);

    /// <summary>Y21: as the block's copy with <c>statements</c>, of a whole declaration of a function, its parameters' default values and its contracts among it.</summary>
    internal static FunctionDeclaration Copy(FunctionDeclaration d, Func<Expression, Func<Expression, Expression>, Expression?> rewrite, Func<Statement, Func<Expression, Expression>, Statement?> statements) =>
        new Copier(null, rewrite, statementRewrite: statements).Function(d);

    /// <summary>
    /// A new block with the same text, every node of it new, but where <paramref name="rewrite"/> gives an expression its own: it is
    /// shown each expression before its copy, with the copier for the expressions inside it, and returns the expression to stand in
    /// its place or null for the copy. T33: a pass of a loop over <c>T.Fields</c>, in which <c>f.Get(value)</c> reads the field.
    /// </summary>
    public static Block Copy(Block b, Func<Expression, Func<Expression, Expression>, Expression?> rewrite) =>
        (Block)new Copier(null, rewrite).Statement(b);

    /// <summary>
    /// As the block's copy above, where <paramref name="statements"/> also gives a statement its own: it is shown each statement before
    /// its copy, with the copier for the expressions inside it, and returns the statement to stand in its place or null for the copy.
    /// D16: the body of a method of a <c>data</c> type, in which <c>Count = Count + 1</c> assigns the field of the value it was called on.
    /// </summary>
    public static Block Copy(Block b, Func<Expression, Func<Expression, Expression>, Expression?> rewrite, Func<Statement, Func<Expression, Expression>, Statement?> statements) =>
        (Block)new Copier(null, rewrite, statementRewrite: statements).Statement(b);

    /// <summary>As the block's copy above, of an expression: T33, an argument of the call <c>T.Make(f => ...)</c> becomes, its lambda's body for one field.</summary>
    public static Expression Copy(Expression e, Func<Expression, Func<Expression, Expression>, Expression?> rewrite) =>
        new Copier(null, rewrite).Expression(e);

    /// <summary>
    /// As the block's copy with <paramref name="statements"/> above, of an expression: D16, the expression body of a method of a
    /// <c>data</c> type, whose lambdas' blocks are read as a block body's are.
    /// </summary>
    public static Expression Copy(Expression e, Func<Expression, Func<Expression, Expression>, Expression?> rewrite, Func<Statement, Func<Expression, Expression>, Statement?> statements) =>
        new Copier(null, rewrite, statementRewrite: statements).Expression(e);

    /// <summary>
    /// Shows <paramref name="visit"/> every expression of the declaration, its parameters' default values among them, and
    /// <paramref name="statements"/> every statement of its body and of its lambdas' bodies.
    /// </summary>
    public static void Walk(FunctionDeclaration d, Action<Expression> visit, Action<Statement>? statements = null) => new Copier(visit, statements: statements).Function(d);

    /// <summary>Shows <paramref name="visit"/> every expression of a statement, and <paramref name="statements"/> the statement and every statement in it.</summary>
    public static void Walk(Statement s, Action<Expression> visit, Action<Statement>? statements = null) => new Copier(visit, statements: statements).Statement(s);

    /// <summary>
    /// Y9: a copy of a whole declaration or statement of a file, where <paramref name="rewrite"/> and <paramref name="statements"/> give an
    /// expression and a statement their own as the block's copy has them, and <paramref name="types"/> a type its own; a type's members and
    /// the C functions of a block stay the nodes they are.
    /// </summary>
    internal static Statement CopyWhole(Statement s, Func<Expression, Func<Expression, Expression>, Expression?> rewrite, Func<Statement, Statement?> statements, Func<TypeSyntax, TypeSyntax?> types) =>
        new Copier(null, rewrite, statementRewrite: (inner, _) => statements(inner), types: types).Whole(s);

    /// <summary>
    /// Y26: shows <paramref name="spans"/> the text of everything in a statement or a declaration whose runs <c>kurz test --coverage</c> counts
    /// apart: the statement, those in it, each block, each arm, each side of <c>c ? a : b</c> and the body of each lambda. A name that stands
    /// alone as a statement is none of them, since it is a value or the place of a block a keyword is given (J6); a type's members are not walked.
    /// </summary>
    internal static void Spans(Statement s, Action<SourceSpan> spans) => new Copier(null, spans: span =>
    {
        if (span.Start >= 0)
        {
            spans(span);
        }
    }).Whole(s);

    /// <summary>
    /// F10: as the copy of a whole declaration or statement above, where <paramref name="names"/> gives each name that a variable, a parameter, a
    /// type parameter, a loop, a pattern or the use of a cache writes its own, by the line where it stands.
    /// </summary>
    internal static Statement CopyWhole(Statement s, Func<Expression, Func<Expression, Expression>, Expression?> rewrite, Func<TypeSyntax, TypeSyntax?> types, Func<string, int, string> names) =>
        new Copier(null, rewrite, types: types, names: names).Whole(s);

    /// <summary>F20: as the copy of a whole declaration or statement above, where <paramref name="scopes"/> is told what each block, loop, arm and lambda binds, and gives each name its own.</summary>
    internal static Statement CopyWhole(Statement s, IScopes scopes) =>
        new Copier(null, (e, _) => e is NameExpression n ? scopes.Read(n) : null, names: (name, _) => scopes.Bound(name), scopes: scopes).Whole(s);

    /// <summary>F20: what a copy tells of the scopes it walks through.</summary>
    internal interface IScopes
    {
        /// <summary>The copy of a block, each of whose statements <paramref name="copy"/> copies.</summary>
        public Block Block(Block b, Func<Statement, Statement> copy);

        /// <summary>What <paramref name="copy"/> gives, of the code in which the names of a loop, an arm or a lambda stand.</summary>
        public T Under<T>(IEnumerable<string?> names, Func<T> copy);

        /// <summary>The name a variable, a parameter, a loop or a pattern binds, as the copy has it.</summary>
        public string Bound(string name);

        /// <summary>The expression that stands for a name read, null for the name as it is.</summary>
        public Expression? Read(NameExpression n);
    }

    /// <summary>F10: a copy of a type whose own name stays, with each type and each expression inside it as the two others give them.</summary>
    internal static NamedType CopyType(NamedType t, Func<Expression, Func<Expression, Expression>, Expression?> rewrite, Func<TypeSyntax, TypeSyntax?> types) =>
        t with { TypeArguments = t.TypeArguments.Select(new Copier(null, rewrite, types: types).Type).ToList() };

    private sealed class Copier(Action<Expression>? visit, Func<Expression, Func<Expression, Expression>, Expression?>? rewrite = null, Action<Statement>? statements = null, Func<Statement, Func<Expression, Expression>, Statement?>? statementRewrite = null, Func<TypeSyntax, TypeSyntax?>? types = null, Func<string, int, string>? names = null, Action<SourceSpan>? spans = null, IScopes? scopes = null)
    {
        /// <summary>F10: a name that a node binds or a cache's use writes, as <c>names</c> has it.</summary>
        private string Name(string name, int line) => names?.Invoke(name, line) ?? name;

        /// <summary>F20: the copy of code in which <paramref name="bound"/> stand, told to <c>scopes</c>.</summary>
        private T Under<T>(IEnumerable<string?> bound, Func<T> copy) => scopes is null ? copy() : scopes.Under(bound, copy);

        public Statement Whole(Statement s) => s switch
        {
            FunctionDeclaration f => Function(f),
            FieldDeclaration f => f with { Type = OptionalType(f.Type), Value = Optional(f.Value) },
            ConstructorDeclaration c => c with
            {
                Parameters = c.Parameters.Select(Parameter).ToList(),
                ThisArguments = Arguments(c.ThisArguments),
                BaseArguments = Arguments(c.BaseArguments),
                Body = Block(c.Body),
                Contracts = c.Contracts?.Select(r => r with { Check = (AssertionStatement)Statement(r.Check) }).ToList(),
            },
            RunValueDeclaration r => r with { Declaration = (VariableDeclaration)Statement(r.Declaration) },
            KeywordDeclaration k => k with { Template = Block(k.Template) }, // a pattern holds no text that runs
            CacheDeclaration c => c with { Name = Name(c.Name, c.Line), Key = Type(c.Key), Value = Type(c.Value), Life = Expression(c.Life), Idle = Optional(c.Idle), Max = Optional(c.Max) },
            TestDeclaration t => t with
            {
                Body = Block(t.Body),
                Bound = Optional(t.Bound),
                Parameters = t.Parameters?.Select(Parameter).ToList(),
                Rows = t.Rows?.Select(r => r with { Arguments = Arguments(r.Arguments)! }).ToList(),
            },
            TypeDeclaration t => t with
            {
                TypeParameters = t.TypeParameters.Select(TypeParameter).ToList(),
                PrimaryConstructor = t.PrimaryConstructor?.Select(Parameter).ToList(),
                Bases = t.Bases.Select(b => b with { Type = Type(b.Type), Arguments = Arguments(b.Arguments) }).ToList(),
                Clauses = t.Clauses?.Select(c => c with { Policy = Policy(c.Policy) }).ToList(),
                Cases = t.Cases?.Select(Type).ToList(),
                CaseAttributes = t.CaseAttributes?.Select(Attributes).ToList(), // D25
                Target = OptionalType(t.Target),
            },
            _ => Statement(s),
        };

        private List<Argument>? Arguments(IReadOnlyList<Argument>? all) => all?.Select(a => a with { Value = Expression(a.Value) }).ToList();

        private IReadOnlyList<AttributeSyntax> Attributes(IReadOnlyList<AttributeSyntax> all) => all.Count == 0 ? all : all.Select(a => a with { Arguments = Arguments(a.Arguments) }).ToList();

        private TypeParameter TypeParameter(TypeParameter p) => p with { Name = Name(p.Name, p.Line), Limits = p.Limits.Select(Type).ToList(), Constant = OptionalType(p.Constant), Default = Optional(p.Default) };

        public FunctionDeclaration Function(FunctionDeclaration d) => d with
        {
            ReturnType = Type(d.ReturnType),
            TypeParameters = d.TypeParameters.Select(TypeParameter).ToList(),
            Parameters = d.Parameters.Select(Parameter).ToList(),
            ExpressionBody = Optional(d.ExpressionBody),
            BlockBody = d.BlockBody is null ? null : Block(d.BlockBody),
            Within = Optional(d.Within),
            Contracts = d.Contracts?.Select(c => c with { Check = (AssertionStatement)Statement(c.Check) }).ToList(),
            When = d.When is { } when ? when with { Condition = Expression(when.Condition) } : null,
        };

        private Parameter Parameter(Parameter p) => p with
        {
            Name = Name(p.Name, p.Line),
            Type = OptionalType(p.Type),
            Default = Optional(p.Default),
            Attributes = Attributes(p.Attributes), // D25
        };

        private TypeSyntax? OptionalType(TypeSyntax? t) => t is null ? null : Type(t);

        public TypeSyntax Type(TypeSyntax t) => types?.Invoke(t) ?? t switch
        {
            NamedType n => n with { TypeArguments = n.TypeArguments.Select(Type).ToList() },
            ConstantTypeArgument c => c with { Value = Expression(c.Value) },
            NullableType n => n with { Inner = Type(n.Inner) },
            UnionType u => u with { Cases = u.Cases.Select(Type).ToList() },
            ConditionalCase c => c with { Case = Type(c.Case), Condition = Expression(c.Condition) }, // O12
            FunctionType f => f with { Parameters = f.Parameters.Select(Type).ToList(), Result = Type(f.Result) },
            WeakType w => w with { Inner = Type(w.Inner) },
            VoidType v => v with { },
            Semantics.ReadType => t,
            PointerType p => p with { Pointee = Type(p.Pointee) },
            ExternFunctionType f => f with { Parameters = f.Parameters.Select(Type).ToList(), Result = Type(f.Result) },
            _ => throw new InvalidOperationException($"the type syntax `{t.GetType().Name}` has no copy"),
        };

        private Expression? Optional(Expression? e) => e is null ? null : Expression(e);

        public Expression Expression(Expression e)
        {
            if (inClauses && copies!.TryGetValue(e, out var known))
            {
                return (Expression)known;
            }

            visit?.Invoke(e);
            if (e is ConditionalExpression sides)
            {
                spans?.Invoke(sides.Then.Span);
                spans?.Invoke(sides.Else.Span);
            }
            else if (e is LambdaExpression { ExpressionBody: { } body })
            {
                spans?.Invoke(body.Span);
            }

            if (rewrite?.Invoke(e, Expression) is { } rewritten)
            {
                if (rewritten.Span.Start < 0)
                {
                    rewritten.Span = e.Span; // Y26: `f.Default` that became the default is the side or the body it was, and counts as that text
                }

                copies?.TryAdd(e, rewritten);
                return rewritten;
            }

            var copy = Copied(e);
            copy.ComesFrom(e);
            copies?.TryAdd(e, copy);
            return copy;
        }

        /// <summary>Q10: in a query, the copy of each expression and each statement of its loops, among them the clauses' own; null outside of one.</summary>
        private Dictionary<Node, Node>? copies;

        /// <summary>Q10: whether what is copied is a query's clause: a node that its loops hold too is the copy there, and is shown to no caller a second time.</summary>
        private bool inClauses;

        /// <summary>Q10: a query's loops, and its clauses with the same expressions as the loops have.</summary>
        private KeywordExpression Query(KeywordExpression k)
        {
            if (k.Written is null || visit is not null || spans is not null)
            {
                return k with { Expansion = Block(k.Expansion) };
            }

            var (expansion, written) = Both(() => Block(k.Expansion), () => k.Written.Copy(Expression));
            return k with { Expansion = expansion, Written = written };
        }

        /// <summary>Q10: the copies of a query's <paramref name="loops"/>, and then of its <paramref name="clauses"/>, whose nodes stand in them.</summary>
        private (TLoops Loops, TClauses Clauses) Both<TLoops, TClauses>(Func<TLoops> loops, Func<TClauses> clauses)
        {
            var around = (copies, inClauses);
            (copies, inClauses) = (new(ReferenceEqualityComparer.Instance), false);
            var first = loops();
            inClauses = true;
            var second = clauses();
            (copies, inClauses) = around;
            return (first, second);
        }

        private Expression Copied(Expression e)
        {
            return e switch
            {
                IntegerLiteral or RealLiteral or UnitLiteral or CharLiteral or BoolLiteral or NullLiteral or NameExpression or ThisExpression or PassExpression => e with { },
                StringLiteral s => s with { Segments = s.Segments.Select(Segment).ToList() },
                MemberAccess m => m with { Target = Expression(m.Target), ByName = m.ByName is { } alone ? alone with { } : null },
                TypeMemberAccess t => t with { Type = Type(t.Type) },
                CallExpression c => c with
                {
                    Callee = Expression(c.Callee),
                    TypeArguments = c.TypeArguments.Select(Type).ToList(),
                    Arguments = c.Arguments.Select(a => a with { Value = Expression(a.Value) }).ToList(),
                    Within = Optional(c.Within),
                },
                ListLiteral l => l with { Items = l.Items.Select(Expression).ToList() },
                IndexExpression i => i with { Target = Expression(i.Target), Index = Expression(i.Index) },
                UnaryExpression u => u with { Operand = Expression(u.Operand) },
                BinaryExpression b => b with { Left = Expression(b.Left), Right = Expression(b.Right) },
                ConditionalExpression c => c with { Condition = Expression(c.Condition), Then = Expression(c.Then), Else = Expression(c.Else) }, // T40
                RangeExpression r => r with { Start = Optional(r.Start), End = Optional(r.End) },
                LambdaExpression l => Under(l.Parameters.Select(p => p.Name), () => l with
                {
                    Parameters = l.Parameters.Select(Parameter).ToList(),
                    ExpressionBody = Optional(l.ExpressionBody),
                    BlockBody = l.BlockBody is null ? null : Block(l.BlockBody),
                }),
                MatchExpression m => m with { Subject = Expression(m.Subject), Arms = m.Arms.Select(Arm).ToList() },
                WithExpression w => w with { Target = Expression(w.Target), Assignments = w.Assignments.Select(a => a with { Value = Expression(a.Value) }).ToList() },
                ElseExpression el => el with { Call = Expression(el.Call), Arms = el.Arms.Select(Arm).ToList() },
                ParenthesizedExpression p => p with { Inner = Expression(p.Inner) },
                SpawnExpression s => s with { Call = (CallExpression)Expression(s.Call), Policy = Policy(s.Policy) },
                AttemptExpression a => a with { Body = Block(a.Body) },
                LoopExpression l => l with { Body = Block(l.Body) },
                KeywordExpression k => Query(k),
                CachedExpression c => c with { Name = Name(c.Name, c.Line), Key = Expression(c.Key), Body = Block(c.Body) },
                _ => throw new InvalidOperationException($"the expression `{e.GetType().Name}` has no copy"),
            };
        }

        private StringSegment Segment(StringSegment s) => s switch
        {
            HoleSegment h => h with { Expression = Expression(h.Expression) },
            _ => s, // text, which no model keys
        };

        private CrashPolicy? Policy(CrashPolicy? p) => p is null ? null : p with
        {
            After = Optional(p.After),
            Max = Optional(p.Max),
            Within = Optional(p.Within),
            Block = p.Block is null ? null : (LambdaExpression)Expression(p.Block),
        };

        private MatchArm Arm(MatchArm a)
        {
            spans?.Invoke(a.Span);
            return a with { Pattern = Pattern(a.Pattern), Body = Under([(a.Pattern as TypePattern)?.Binding ?? (a.Pattern as ElsePattern)?.Binding], () => Statement(a.Body)) };
        }

        private Pattern Pattern(Pattern p) => p switch
        {
            TypePattern t => t with { Type = Type(t.Type), Binding = t.Binding is { } b ? Name(b, t.Line) : null },
            ValuePattern v => v with { Value = Expression(v.Value) },
            ElsePattern e => e with { Binding = e.Binding is { } b ? Name(b, e.Line) : null },
            _ => throw new InvalidOperationException($"the pattern `{p.GetType().Name}` has no copy"),
        };

        private Block Block(Block b)
        {
            spans?.Invoke(b.Span);
            if (visit is not null || statements is not null)
            {
                return b with { Statements = b.Statements.Select(Statement).ToList() };
            }

            if (b.Loop is not { } loop || spans is not null)
            {
                return Parsed(b);
            }

            var (parsed, written) = Both(() => Parsed(b), () => loop with { Query = loop.Query.Copy(Expression), Body = Block(loop.Body) });
            return parsed with { Loop = written };
        }

        /// <summary>The copy of a block as the parser wrote it. F20: a function that the body of a <c>for</c> over a query declares is taken out with the query's loops, and once.</summary>
        private Block Parsed(Block b) => scopes is null ? b with { Statements = b.Parsed.Select(Statement).ToList() }
            : inClauses ? b with { Statements = b.Parsed.Where(s => s is not FunctionDeclaration).Select(Statement).ToList() }
            : scopes.Block(b, Statement);

        public Statement Statement(Statement s)
        {
            if (inClauses && copies!.TryGetValue(s, out var known))
            {
                return (Statement)known;
            }

            var copy = statementRewrite?.Invoke(s, Expression) ?? Copied(Seen(s));
            copies?.TryAdd(s, copy);
            return copy;
        }

        private Statement Copied(Statement s) => s switch
        {
            Block b => Block(b),
            VariableDeclaration v => v with { Name = Name(v.Name, v.Line), Type = OptionalType(v.Type), Value = Optional(v.Value) },
            AssignOrDeclare a => a with { Name = Name(a.Name, a.Line), Value = Expression(a.Value), Query = a.Query is { Type: { } row } query ? query with { Type = Type(row) } : a.Query },
            Assignment a => a with { Target = Expression(a.Target), Value = Expression(a.Value) },
            ExpressionStatement e => e with { Expression = Expression(e.Expression) },
            SendStatement e => e with { Call = (CallExpression)Expression(e.Call) },
            WithinStatement w => w with { Bound = w.Bound is null ? null : Expression(w.Bound), Body = Block(w.Body) },
            DecisionStatement d => d with { },
            IfStatement i => i with { Condition = Expression(i.Condition), Then = Block(i.Then), Else = i.Else is null ? null : Statement(i.Else) },
            WhileStatement w => w with { Condition = Expression(w.Condition), Body = Block(w.Body) },
            ForInStatement f => f with { Variable = Name(f.Variable, f.VariableLine), Collection = Expression(f.Collection), Body = Under([f.Variable, f.Second?.Name], () => Block(f.Body)), Second = f.Second is null ? null : f.Second with { Name = Name(f.Second.Name, f.Second.Line) }, Arms = f.Arms?.Select(Arm).ToList() },
            MatchStatement m => m with { Subject = Expression(m.Subject), Arms = m.Arms.Select(Arm).ToList() },
            BreakStatement b => b with { Value = Optional(b.Value) },
            ContinueStatement => s with { },
            ReturnStatement r => r with { Value = Optional(r.Value) },
            ThrowStatement t => t with { Value = Optional(t.Value) },
            FailStatement f => f with { Crash = Expression(f.Crash) as NameExpression ?? f.Crash },
            RawBlock r => r with { Body = Block(r.Body) },
            ConstAssertStatement c => c with { Condition = Expression(c.Condition), Text = (StringLiteral)Expression(c.Text) },
            AssertionStatement a => a with { Condition = Expression(a.Condition) },
            SnapshotStatement c => c with { Value = Expression(c.Value), Stored = Optional(c.Stored) },
            AdvanceStatement a => a with { Duration = Expression(a.Duration) },
            MockStatement m => m with { Target = Type(m.Target), Replacement = Type(m.Replacement) },
            AsmStatement a => a with
            {
                Operands = a.Operands.Select(o => o with { Value = Optional(o.Value), Output = Optional(o.Output), Body = o.Body is null ? null : Block(o.Body) }).ToList(),
            },
            FunctionDeclaration or TypeDeclaration or ExternBlock or UseStatement or FieldDeclaration or ConstructorDeclaration => s, // not supported in a body (F1)
            TestDeclaration => s, // `syntax` in a body (Y1)
            RunValueDeclaration => s, // `syntax` in a body (Y15)
            CacheDeclaration => s, // `syntax` in a body (J16)
            _ => throw new InvalidOperationException($"the statement `{s.GetType().Name}` has no copy"),
        };

        private Statement Seen(Statement s)
        {
            statements?.Invoke(s);
            if (s is not (Syntax.Block or ExpressionStatement { Expression: NameExpression }))
            {
                spans?.Invoke(s.Span);
            }

            return s;
        }
    }
}
