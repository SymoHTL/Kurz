namespace Kurz.Compiler.Syntax;

/// <summary>
/// M12: <c>target += right</c> and its kin, read as <c>target = target + right</c> whose sum is marked (<see cref="BinaryExpression.Compound"/>). What the
/// line runs, it runs once, the right side first and then the target's indexes, as an assignment does (M4): each but a literal is put in a variable of
/// the line's own in front of it. A name is no exception, since it may be that of a property, whose code can change what the line reads (K7).
/// </summary>
public sealed partial class Parser
{
    /// <summary>Whether the token behind a name writes the variable of that name: <c>=</c>, or <c>+=</c> and its kin.</summary>
    private static bool IsWrite(TokenKind kind) => kind is TokenKind.Assign or TokenKind.CompoundAssign;

    /// <summary>The statement whose target ends before the operator, which stands here.</summary>
    private Statement ParseCompound(Token start, Expression target)
    {
        var op = Advance();
        SkipNewlines();
        var right = ParseExpression();
        var held = new List<Statement>();
        right = IsNumber(right) ? right : Held(right, held); // M4: the value is evaluated before the path
        var place = Placed(target, held);
        var value = new BinaryExpression(op.Line, (TokenKind)op.Value!, SyntaxCopy.Copy(place, (_, _) => null), right) { Compound = true, At = PlaceOf(op) };
        Statement written = place is NameExpression name
            ? new AssignOrDeclare(start.Line, name.Name, value) { Depth = expansionDepth, At = PlaceOf(start) }
            : new Assignment(start.Line, place, value) { At = PlaceOf(start) };
        if (held.Count == 0)
        {
            return written;
        }

        held.Add(written);
        return new Block(start.Line, held, right.Line) { At = PlaceOf(start) }; // Y21: the line is taken out whole
    }

    /// <summary>The target with each index and each pointer in a variable of its own, which <paramref name="held"/> declares.</summary>
    private Expression Placed(Expression target, List<Statement> held) => target switch
    {
        ParenthesizedExpression p => Placed(p.Inner, held),
        MemberAccess m => m with { Target = Placed(m.Target, held) },
        IndexExpression { Index: RangeExpression r } => throw new ParseError(r.Line, "a range stands in a `for` loop (C8)"), // as an assignment to one is
        IndexExpression i => i with { Target = Placed(i.Target, held), Index = IsNumber(i.Index) ? i.Index : Held(i.Index, held) },
        UnaryExpression { Operator: TokenKind.Star } u => u with { Operand = Held(u.Operand, held) },
        _ => target,
    };

    private NameExpression Held(Expression value, List<Statement> held)
    {
        var name = Hidden("once");
        held.Add(new VariableDeclaration(value.Line, Modifiers.None, null, name, value) { Slot = true });
        return new NameExpression(value.Line, name);
    }

    /// <summary>A value of literals alone, which is read as often as it stands.</summary>
    private static bool IsNumber(Expression e) => e is IntegerLiteral or RealLiteral or UnitLiteral or CharLiteral or StringLiteral { IsPlain: true }
        || (e is UnaryExpression { Operator: TokenKind.Minus or TokenKind.Tilde } u && IsNumber(u.Operand)) || (e is ParenthesizedExpression p && IsNumber(p.Inner))
        || (e is BinaryExpression b && IsNumber(b.Left) && IsNumber(b.Right));

    /// <summary>C#'s <c>++</c> and <c>--</c> in front of a value, which Kurz has not (M12): the sign, twice with nothing between.</summary>
    private void RefuseStep(Token sign)
    {
        if (sign.Kind is TokenKind.Plus or TokenKind.Minus && Peek().Kind == sign.Kind && Peek().Offset == sign.End)
        {
            throw NoStep(sign);
        }
    }

    /// <summary>The same behind a value: the sign that <paramref name="op"/> is stands once more, and no value follows it.</summary>
    private void RefuseStepAfter(Token op)
    {
        if (op.Kind is TokenKind.Plus or TokenKind.Minus && Current.Kind == op.Kind && Current.Offset == op.End && !CanStartExpression(Peek().Kind))
        {
            throw NoStep(op);
        }
    }

    private static ParseError NoStep(Token sign) => new(sign.Line, sign.Kind == TokenKind.Plus
        ? "`++` is no operator: write `n += 1` (M12)"
        : "`--` is no operator: write `n -= 1`, or `-(-n)` for a value negated twice (M12)");
}
