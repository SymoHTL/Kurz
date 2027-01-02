using Kurz.Compiler.Text;

namespace Kurz.Compiler.Syntax;

/// <summary>
/// Y21: one change of the program's code, at <paramref name="Offset"/> in its text, and the <paramref name="Words"/> of it in the lines of
/// a run, <c>`&lt;` changed to `&lt;=`</c> or <c>`total = 0` taken out</c> (proposed).
/// </summary>
internal sealed record Mutant(int Offset, string Words)
{
    /// <summary>The node that stands for one at the place, null for a node the change leaves alone.</summary>
    public required Func<Node, Node?> Change { get; init; }
}

/// <summary>
/// The changes <c>kurz test --mutate</c> makes (chapter 20, Y21): an operator, a condition, a constant or a statement taken out, in the
/// functions, the types' bodies and the values for the run of the program, one at a time (<see cref="Of"/>), and the program with one of
/// them (<see cref="With"/>). A test, a sample and the top-level code, which no test runs (Y2), stay as they are, and so does the code of
/// <c>std/</c>. A place of the source is changed wherever its code stands, in every expansion of a keyword and every copy of a generic
/// function, so that it is one change.
/// </summary>
internal static class Mutants
{
    /// <summary>The changes of the program, in the order of the source, those of one place in the order of the table.</summary>
    public static IReadOnlyList<Mutant> Of(ProgramSyntax program, SourceText source)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(source);
        var tokens = new Lexer(source, new DiagnosticBag()).Lex();
        var found = new Dictionary<(int Offset, string Words), Mutant>();
        _ = Rewritten(program, node =>
        {
            foreach (var mutant in node.At.Offset < 0 ? [] : Changes(node, tokens, source.Text))
            {
                found.TryAdd((mutant.Offset, mutant.Words), mutant);
            }

            return null;
        });
        return [.. found.Values.OrderBy(m => m.Offset)];
    }

    /// <summary>The program with the change made; every declaration the change does not reach is the one of <paramref name="program"/>, which stays as it is.</summary>
    public static ProgramSyntax With(ProgramSyntax program, Mutant mutant)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(mutant);
        return Rewritten(program, node => node.At.Offset == mutant.Offset ? mutant.Change(node) : null);
    }

    private static IEnumerable<Mutant> Changes(Node node, IReadOnlyList<Token> tokens, string text)
    {
        var at = node.At.Offset;
        switch (node)
        {
            case BinaryExpression b:
                foreach (var to in Others(b.Operator))
                {
                    var end = b.Compound ? "=" : string.Empty; // M12: `+=` becomes `-=`
                    yield return new Mutant(at, Becomes(Written(b.Operator) + end, Written(to) + end)) { Change = n => n is BinaryExpression x && x.Operator == b.Operator ? x with { Operator = to } : null };
                }

                break;
            case UnaryExpression { Operator: TokenKind.Bang or TokenKind.Minus } u:
                yield return new Mutant(at, $"`{Written(u.Operator)}` taken out") { Change = n => n is UnaryExpression x && x.Operator == u.Operator ? x.Operand : null };
                break;
            case BoolLiteral b:
                yield return new Mutant(at, b.Value ? Becomes("true", "false") : Becomes("false", "true")) { Change = n => n is BoolLiteral x ? x with { Value = !b.Value } : null };
                break;
            case IntegerLiteral i:
                var whole = Zero(i.Value.Digits) ? "1" : "0";
                yield return new Mutant(at, Becomes(i.Value.Radix switch { 16 => "0x", 2 => "0b", _ => string.Empty } + i.Value.Digits, whole)) { Change = n => n is IntegerLiteral x ? x with { Value = new IntegerLiteralValue(whole, 10, i.Value.Suffix) } : null };
                break;
            case RealLiteral r:
                var real = Zero(r.Value.Text.Split('e', 'E')[0]) ? "1.0" : "0.0";
                yield return new Mutant(at, Becomes(r.Value.Text, real)) { Change = n => n is RealLiteral x ? x with { Value = new RealLiteralValue(real, r.Value.Suffix) } : null };
                break;
            case StringLiteral s:
                var put = s.Segments.Any(p => p is not TextSegment { Text: "" }) ? string.Empty : "mutant";
                yield return new Mutant(at, $"the string changed to `\"{put}\"`") { Change = n => n is StringLiteral x ? x with { Segments = put.Length == 0 ? [] : [new TextSegment(put)] } : null };
                break;
            case ConditionalExpression c when Turns(c.Condition):
                yield return new Mutant(at, "the condition of `?` turned") { Change = n => n is ConditionalExpression x ? x with { Condition = Not(x.Condition) } : null };
                break;
            case IfStatement i when Turns(i.Condition):
                yield return Turned(n => n is IfStatement x ? x with { Condition = Not(x.Condition) } : null);
                break;
            case WhileStatement w when Turns(w.Condition):
                yield return Turned(n => n is WhileStatement x ? x with { Condition = Not(x.Condition) } : null);
                break;
            case ExpressionStatement or SendStatement or Assignment or AssignOrDeclare or Block: // a block that has a place is a `+=` with the variables of its line (M12), and no other has one
                yield return new Mutant(at, $"`{Line(tokens, text, at)}` taken out") { Change = n => n is ExpressionStatement or SendStatement or Assignment or AssignOrDeclare or Block ? new Block(n.Line, [], n.Line) : null };
                break;
        }

        Mutant Turned(Func<Node, Node?> change) => new(at, $"the condition `{Line(tokens, text, at, condition: true)}` turned") { Change = change };

        static string Becomes(string from, string to) => $"`{from}` changed to `{to}`";
    }

    /// <summary>What an operator becomes; an ordered comparison takes the one that differs at the bound and the opposite, <c>==</c> and <c>!=</c> each other, so their condition needs no turn of its own.</summary>
    private static TokenKind[] Others(TokenKind op) => op switch
    {
        TokenKind.Plus => [TokenKind.Minus],
        TokenKind.Minus => [TokenKind.Plus],
        TokenKind.PlusPercent => [TokenKind.MinusPercent],
        TokenKind.MinusPercent => [TokenKind.PlusPercent],
        TokenKind.Star => [TokenKind.Slash],
        TokenKind.Slash or TokenKind.Percent => [TokenKind.Star],
        TokenKind.Less => [TokenKind.LessEqual, TokenKind.GreaterEqual],
        TokenKind.LessEqual => [TokenKind.Less, TokenKind.Greater],
        TokenKind.Greater => [TokenKind.GreaterEqual, TokenKind.LessEqual],
        TokenKind.GreaterEqual => [TokenKind.Greater, TokenKind.Less],
        TokenKind.EqualEqual => [TokenKind.NotEqual],
        TokenKind.NotEqual => [TokenKind.EqualEqual],
        TokenKind.AmpersandAmpersand => [TokenKind.BarBar],
        TokenKind.BarBar => [TokenKind.AmpersandAmpersand],
        _ => [],
    };

    private static string Written(TokenKind op) => op switch
    {
        TokenKind.Plus => "+",
        TokenKind.Minus => "-",
        TokenKind.PlusPercent => "+%",
        TokenKind.MinusPercent => "-%",
        TokenKind.Star => "*",
        TokenKind.Slash => "/",
        TokenKind.Percent => "%",
        TokenKind.Less => "<",
        TokenKind.LessEqual => "<=",
        TokenKind.Greater => ">",
        TokenKind.GreaterEqual => ">=",
        TokenKind.EqualEqual => "==",
        TokenKind.NotEqual => "!=",
        TokenKind.AmpersandAmpersand => "&&",
        TokenKind.BarBar => "||",
        TokenKind.Bang => "!",
        _ => throw new InvalidOperationException($"the operator {op} has no change"),
    };

    /// <summary>Whether a condition is turned: not where a change of its own does it already, a comparison, a <c>!</c> or a constant.</summary>
    private static bool Turns(Expression condition) => condition switch
    {
        ParenthesizedExpression p => Turns(p.Inner),
        BinaryExpression b => b.Operator is TokenKind.AmpersandAmpersand or TokenKind.BarBar || Others(b.Operator).Length == 0,
        UnaryExpression { Operator: TokenKind.Bang } or BoolLiteral => false,
        _ => true,
    };

    private static UnaryExpression Not(Expression condition) => new(condition.Line, TokenKind.Bang, new ParenthesizedExpression(condition.Line, condition));

    private static bool Zero(string digits) => digits.All(c => c is '0' or '.' or '_');

    /// <summary>
    /// The code from the place to the end of its line, as the words of a change name it: without a comment after it, without the brace that
    /// closes a block around it, and for the condition of an <c>if</c> or a <c>while</c> without the brace that opens its block.
    /// </summary>
    private static string Line(IReadOnlyList<Token> tokens, string text, int at, bool condition = false)
    {
        var (first, after) = (0, tokens.Count);
        while (first < after)
        {
            var middle = (first + after) / 2;
            (first, after) = tokens[middle].Offset < at ? (middle + 1, after) : (first, middle);
        }

        var (end, depth) = (at, 0);
        for (var i = first; tokens[i].Kind is not (TokenKind.Newline or TokenKind.EndOfFile); i++)
        {
            var opens = tokens[i].Kind is TokenKind.LeftParen or TokenKind.LeftBracket or TokenKind.LeftBrace;
            var closes = tokens[i].Kind is TokenKind.RightParen or TokenKind.RightBracket or TokenKind.RightBrace;
            if (depth == 0 && (closes || (condition && tokens[i].Kind == TokenKind.LeftBrace && !(tokens[i - 1].IsKeyword("with") || tokens[i - 1].IsKeyword("else")))))
            {
                break;
            }

            depth += opens ? 1 : closes ? -1 : 0;
            end = tokens[i].Offset + tokens[i].Text.Length;
        }

        return text[at..end];
    }

    private static ProgramSyntax Rewritten(ProgramSyntax program, Func<Node, Node?> change) =>
        program with { Statements = [.. program.Statements.Select(s => Declaration(s, change))] };

    private static Statement Declaration(Statement s, Func<Node, Node?> change)
    {
        var reached = false;
        Expression? OnExpression(Expression e, Func<Expression, Expression> copy)
        {
            var put = (Expression?)change(e);
            reached |= put is not null;
            return put;
        }

        Statement? OnStatement(Statement e, Func<Expression, Expression> copy)
        {
            var put = (Statement?)change(e);
            reached |= put is not null;
            return put;
        }

        Expression Value(Expression e) => SyntaxCopy.Copy(e, OnExpression, OnStatement);
        IReadOnlyList<Parameter> Parameters(IReadOnlyList<Parameter> all) => [.. all.Select(p => p.Default is null ? p : p with { Default = Value(p.Default) })];
        IReadOnlyList<Argument>? Arguments(IReadOnlyList<Argument>? all) => all is null ? null : [.. all.Select(a => a with { Value = Value(a.Value) })];
        Statement made = s switch
        {
            FunctionDeclaration { Inner: { Template: true } or { InTest: true } or { InTopLevel: true } } => s, // F20: it is as the code that holds it
            FunctionDeclaration f => SyntaxCopy.Copy(f, OnExpression, OnStatement),
            FieldDeclaration { Value: { } value } f => f with { Value = Value(value) },
            ConstructorDeclaration c => c with
            {
                Parameters = Parameters(c.Parameters),
                ThisArguments = Arguments(c.ThisArguments),
                BaseArguments = Arguments(c.BaseArguments),
                Body = SyntaxCopy.Copy(c.Body, OnExpression, OnStatement),
                Contracts = c.Contracts is null ? null : [.. c.Contracts.Select(r => r with { Check = r.Check with { Condition = Value(r.Check.Condition) } })],
            },
            RunValueDeclaration { Declaration.Value: { } value } r => r with { Declaration = r.Declaration with { Value = Value(value) } },
            TypeDeclaration t => t with
            {
                PrimaryConstructor = t.PrimaryConstructor is null ? null : Parameters(t.PrimaryConstructor),
                Bases = [.. t.Bases.Select(b => b.Arguments is null ? b : b with { Arguments = Arguments(b.Arguments) })],
                Members = t.Members is null ? null : [.. t.Members.Select(Member)],
            },
            _ => s, // a test, the top-level code, and a declaration with no code
        };
        return reached ? made : s;

        Statement Member(Statement m)
        {
            var put = Declaration(m, change);
            reached |= !ReferenceEquals(put, m);
            return put;
        }
    }
}
