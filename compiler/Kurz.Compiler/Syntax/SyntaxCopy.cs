namespace Kurz.Compiler.Syntax;

/// <summary>
/// T33: a copy of a function's syntax in which every node is new, so that the checker can type each copy of a generic function that
/// reads its type apart from the others (its model keys a node by its reference), and a walk of a function's syntax that shows each
/// expression to a visitor. The tree is the parser's and is never changed. A declaration nested in a body, a type's, a function's,
/// a block of C functions' and a <c>use</c>, is kept as it is: the checker says <c>not supported</c> to it there (F1) and keeps no
/// type of it.
/// </summary>
public static class SyntaxCopy
{
    /// <summary>
    /// A new declaration with the same text, every node of its parameters, its result and its body new; <paramref name="copied"/>, where
    /// given, is shown each expression with its copy.
    /// </summary>
    public static FunctionDeclaration Copy(FunctionDeclaration d, Action<Expression, Expression>? copied = null) => new Copier(null, null, copied).Function(d);

    /// <summary>
    /// A new block with the same text, every node of it new, but where <paramref name="rewrite"/> gives an expression its own: it is
    /// shown each expression before its copy, with the copier for the expressions inside it, and returns the expression to stand in
    /// its place or null for the copy. T33: a pass of a loop over <c>T.Fields</c>, in which <c>f.Get(value)</c> reads the field.
    /// <paramref name="copied"/> is shown each expression the copier copies, and not one the rewrite gives, whose expressions inside are
    /// copies the rewrite asks of the copier and are shown in turn: T34, a call inside <c>f.Get(value)</c> keeps its origin so.
    /// </summary>
    public static Block Copy(Block b, Func<Expression, Func<Expression, Expression>, Expression?> rewrite, Action<Expression, Expression>? copied = null) =>
        (Block)new Copier(null, rewrite, copied).Statement(b);

    /// <summary>
    /// As the block's copy above, where <paramref name="statements"/> also gives a statement its own: it is shown each statement before
    /// its copy, with the copier for the expressions inside it, and returns the statement to stand in its place or null for the copy.
    /// D16: the body of a method of a <c>data</c> type, in which <c>Count = Count + 1</c> assigns the field of the value it was called on.
    /// </summary>
    public static Block Copy(Block b, Func<Expression, Func<Expression, Expression>, Expression?> rewrite, Func<Statement, Func<Expression, Expression>, Statement?> statements) =>
        (Block)new Copier(null, rewrite, statementRewrite: statements).Statement(b);

    /// <summary>As the block's copy above, of an expression: T33, an argument of the call <c>T.Make(f => ...)</c> becomes, its lambda's body for one field.</summary>
    public static Expression Copy(Expression e, Func<Expression, Func<Expression, Expression>, Expression?> rewrite, Action<Expression, Expression>? copied = null) =>
        new Copier(null, rewrite, copied).Expression(e);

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

    private sealed class Copier(Action<Expression>? visit, Func<Expression, Func<Expression, Expression>, Expression?>? rewrite = null, Action<Expression, Expression>? copied = null, Action<Statement>? statements = null, Func<Statement, Func<Expression, Expression>, Statement?>? statementRewrite = null)
    {
        public FunctionDeclaration Function(FunctionDeclaration d) => d with
        {
            ReturnType = Type(d.ReturnType),
            TypeParameters = d.TypeParameters.Select(p => p with { Limits = p.Limits.Select(Type).ToList(), Constant = OptionalType(p.Constant), Default = Optional(p.Default) }).ToList(),
            Parameters = d.Parameters.Select(Parameter).ToList(),
            ExpressionBody = Optional(d.ExpressionBody),
            BlockBody = d.BlockBody is null ? null : Block(d.BlockBody),
            Within = Optional(d.Within),
            Contracts = d.Contracts?.Select(c => c with { Check = (AssertionStatement)Statement(c.Check) }).ToList(),
        };

        private Parameter Parameter(Parameter p) => p with { Type = OptionalType(p.Type), Default = Optional(p.Default) };

        private TypeSyntax? OptionalType(TypeSyntax? t) => t is null ? null : Type(t);

        private TypeSyntax Type(TypeSyntax t) => t switch
        {
            NamedType n => n with { TypeArguments = n.TypeArguments.Select(Type).ToList() },
            ConstantTypeArgument c => c with { Value = Expression(c.Value) },
            NullableType n => n with { Inner = Type(n.Inner) },
            UnionType u => u with { Cases = u.Cases.Select(Type).ToList() },
            FunctionType f => f with { Parameters = f.Parameters.Select(Type).ToList(), Result = Type(f.Result) },
            WeakType w => w with { Inner = Type(w.Inner) },
            VoidType v => v with { },
            PointerType p => p with { Pointee = Type(p.Pointee) },
            ExternFunctionType f => f with { Parameters = f.Parameters.Select(Type).ToList(), Result = Type(f.Result) },
            _ => throw new InvalidOperationException($"the type syntax `{t.GetType().Name}` has no copy"),
        };

        private Expression? Optional(Expression? e) => e is null ? null : Expression(e);

        public Expression Expression(Expression e)
        {
            visit?.Invoke(e);
            if (rewrite?.Invoke(e, Expression) is { } rewritten)
            {
                return rewritten;
            }

            var copy = Copied(e);
            copied?.Invoke(e, copy);
            return copy;
        }

        private Expression Copied(Expression e)
        {
            return e switch
            {
                IntegerLiteral or RealLiteral or UnitLiteral or CharLiteral or BoolLiteral or NullLiteral or NameExpression or ThisExpression => e with { },
                StringLiteral s => s with { Segments = s.Segments.Select(Segment).ToList() },
                MemberAccess m => m with { Target = Expression(m.Target) },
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
                RangeExpression r => r with { Start = Expression(r.Start), End = Expression(r.End) },
                LambdaExpression l => l with
                {
                    Parameters = l.Parameters.Select(Parameter).ToList(),
                    ExpressionBody = Optional(l.ExpressionBody),
                    BlockBody = l.BlockBody is null ? null : Block(l.BlockBody),
                },
                MatchExpression m => m with { Subject = Expression(m.Subject), Arms = m.Arms.Select(Arm).ToList() },
                WithExpression w => w with { Target = Expression(w.Target), Assignments = w.Assignments.Select(a => a with { Value = Expression(a.Value) }).ToList() },
                ElseExpression el => el with { Call = Expression(el.Call), Arms = el.Arms.Select(Arm).ToList() },
                ParenthesizedExpression p => p with { Inner = Expression(p.Inner) },
                SpawnExpression s => s with { Call = (CallExpression)Expression(s.Call), Policy = s.Policy is { Block: { } block } p ? p with { Block = (LambdaExpression)Expression(block) } : s.Policy },
                AttemptExpression a => a with { Body = Block(a.Body) },
                LoopExpression l => l with { Body = Block(l.Body) },
                KeywordExpression k => k with { Expansion = Block(k.Expansion) },
                CachedExpression c => c with { Key = Expression(c.Key), Body = Block(c.Body) },
                _ => throw new InvalidOperationException($"the expression `{e.GetType().Name}` has no copy"),
            };
        }

        private StringSegment Segment(StringSegment s) => s switch
        {
            HoleSegment h => h with { Expression = Expression(h.Expression) },
            _ => s, // text, which no model keys
        };

        private MatchArm Arm(MatchArm a) => a with { Pattern = Pattern(a.Pattern), Body = Statement(a.Body) };

        private Pattern Pattern(Pattern p) => p switch
        {
            TypePattern t => t with { Type = Type(t.Type) },
            ValuePattern v => v with { Value = Expression(v.Value) },
            ElsePattern e => e with { },
            _ => throw new InvalidOperationException($"the pattern `{p.GetType().Name}` has no copy"),
        };

        private Block Block(Block b) => b with { Statements = b.Statements.Select(Statement).ToList() };

        public Statement Statement(Statement s) => statementRewrite?.Invoke(s, Expression) ?? Copied(Seen(s));

        private Statement Copied(Statement s) => s switch
        {
            Block b => Block(b),
            VariableDeclaration v => v with { Type = OptionalType(v.Type), Value = Optional(v.Value) },
            AssignOrDeclare a => a with { Value = Expression(a.Value) },
            Assignment a => a with { Target = Expression(a.Target), Value = Expression(a.Value) },
            ExpressionStatement e => e with { Expression = Expression(e.Expression) },
            SendStatement e => e with { Call = (CallExpression)Expression(e.Call) },
            WithinStatement w => w with { Bound = Expression(w.Bound), Body = Block(w.Body) },
            DecisionStatement d => d with { },
            IfStatement i => i with { Condition = Expression(i.Condition), Then = Block(i.Then), Else = i.Else is null ? null : Statement(i.Else) },
            WhileStatement w => w with { Condition = Expression(w.Condition), Body = Block(w.Body) },
            ForInStatement f => f with { Collection = Expression(f.Collection), Body = Block(f.Body), Second = f.Second is null ? null : f.Second with { } },
            MatchStatement m => m with { Subject = Expression(m.Subject), Arms = m.Arms.Select(Arm).ToList() },
            BreakStatement b => b with { Value = Optional(b.Value) },
            ContinueStatement => s with { },
            ReturnStatement r => r with { Value = Optional(r.Value) },
            ThrowStatement t => t with { Value = Optional(t.Value) },
            RawBlock r => r with { Body = Block(r.Body) },
            ConstAssertStatement c => c with { Condition = Expression(c.Condition), Text = (StringLiteral)Expression(c.Text) },
            AssertionStatement a => a with { Condition = Expression(a.Condition) },
            AdvanceStatement a => a with { Duration = Expression(a.Duration) },
            MockStatement m => m with { Target = Type(m.Target), Replacement = Type(m.Replacement) },
            AsmStatement a => a with
            {
                Operands = a.Operands.Select(o => o with { Value = Optional(o.Value), Output = Optional(o.Output), Body = o.Body is null ? null : Block(o.Body) }).ToList(),
            },
            FunctionDeclaration or TypeDeclaration or ExternBlock or UseStatement or FieldDeclaration or ConstructorDeclaration => s, // not supported in a body (F1)
            TestDeclaration => s, // `syntax` in a body (Y1)
            CacheDeclaration => s, // `syntax` in a body (J16)
            _ => throw new InvalidOperationException($"the statement `{s.GetType().Name}` has no copy"),
        };

        private Statement Seen(Statement s)
        {
            statements?.Invoke(s);
            return s;
        }
    }
}
