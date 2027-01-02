using System.Globalization;
using System.Numerics;
using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

public sealed partial class Checker
{
    private static readonly BigInteger DecimalMax = new(decimal.MaxValue);

    /// <summary> The type of an expression, and its value where it is a constant. <paramref name="expected"/> is the type written or expected around it, which reaches its literals (L10, L17); with <paramref
    /// name="keepCases"/> a call keeps every case of its result instead of being unwrapped (O4), and so does one on a side of <c>c ? a : b</c> or in an arm of a <c>match</c>; <paramref name="given"/> are the
    /// types a call passes the parameters of a lambda it takes, whose result the lambda's body gives (X8's <c>SortBy</c>); with <paramref name="asBody"/> the expression is the body after <c>=&gt;</c> of a
    /// result that is <c>void</c> or whose first case is, where a call with an <c>else</c> is the statement it is in a block, so that its success may be <c>void</c> (O10).
    /// </summary>
    private Typed CheckExpression(Expression expression, KurzType? expected, bool keepCases = false, IReadOnlyList<KurzType>? given = null, bool asBody = false)
    {
        if (expressionDepth > 0)
        {
            inline.Add(expression);
        }

        var outside = place;
        Enter(expression);
        expressionDepth++;
        var typed = madeArguments.TryGetValue(expression, out var made)
            ? CheckMadeArgument(expression, made, () => CheckExpressionCore(expression, expected, keepCases, given, asBody)) // T33: in its field's pass
            : CheckExpressionCore(expression, expected, keepCases, given, asBody);
        typed = SeenHere(expression, ViewStands(expression, typed)); // Z10; F9
        expressionDepth--;
        place = outside;
        model.RecordType(expression, typed); // the last reading stands: a call's literal argument is read a second time, against the parameter of the function picked
        if (expression is NameExpression or MemberAccess)
        {
            endsAtRead[expression] = (changeableEnds, weakEnds, changedPaths.Count); // N7, N9: a change or a call after this read can change what it read
        }

        if (expressionDepth == 0)
        {
            CheckReads(expression); // M7, over the whole expression once its parts are read
        }

        return typed;
    }

    private Typed CheckExpressionCore(Expression expression, KurzType? expected, bool keepCases, IReadOnlyList<KurzType>? given, bool asBody)
    {
        if (lentReads.Contains(expression))
        {
            return Typed.Error; // U71: reported where the actor's text was read
        }

        switch (expression)
        {
            case IntegerLiteral i:
                return CheckInteger(i.Value, i.Line, expected, negative: false);
            case RealLiteral r:
                return CheckReal(r.Value, r.Line, expected, negative: false);
            case UnitLiteral u:
                return CheckUnit(u.Value, u.Line, expected, negative: false);
            case StringLiteral s:
                return CheckString(s);
            case CharLiteral c:
                return new Typed(Types.Char, new CharConstant(c.CodePoint));
            case BoolLiteral b:
                return new Typed(Types.Bool, new BoolConstant(b.Value));
            case NullLiteral when expected is PointerType p:
                return new Typed(p, new NullConstant()); // R10: a pointer can be `null`
            case NullLiteral when expected is not null && Types.IsError(expected):
                return Typed.Error; // the type it stands for was the error, which was reported (E1)
            case NullLiteral when expected is WeakRefType:
                return new Typed(Types.Null, new NullConstant()); // R3: a `weak T?` is nullable (R5)
            case NullLiteral when expected is not null && (Types.NonNull(expected) is not null || Types.NullableSuccess(expected) is not null):
                return new Typed(Types.Null, new NullConstant()); // N1: the value of a nullable type's case `null`, which the site makes a value of that type, or of the success of a `User? | IoError` (D9)
            case NullLiteral n:
                // N6: `null` is a value of nullable types and of pointers only, and has no type of its own that a value without one could take
                Report(ErrorIds.TypeMismatch, n.Line, expected is null
                    ? "`null` has no type of its own: a nullable type takes it, `string? name = null` (N6)"
                    : $"`null` where {Types.A(expected)} is required: `null` is a value of nullable types and pointers only (N6, N1)");
                return Typed.Error;
            case NameExpression n:
                return CheckName(n, expected);
            case ThisExpression t:
                return CheckThis(t); // K7
            case MemberAccess m:
                return CheckMember(m);
            case ChainValue v:
                return chainValues[v]; // N5: read with its chain (CheckChainCall)
            case DefaultRead d:
                return new Typed(Types.Read(d.Type)); // T33: the default the declaration checked (CheckDefault), a value of the field's type; R3
            case AttributeRead a:
                return CheckAttributeRead(a); // T33, D25
            case CallExpression c:
                return StrongRead(CheckCall(c, expected, keepCases)); // R3: a `weak T?` result reads as a strong `T?`
            case IndexExpression i:
                return CheckIndex(i);
            case ListLiteral l when expected is not null && Types.IsError(expected):
                foreach (var item in l.Items)
                {
                    if (Unwrap(item) is ListLiteral)
                    {
                        CheckExpression(item, Types.Error); // its item type is the error too: `[]` of `[[]]`, which gave a type slot none (J5), adds no error of its own
                    }
                    else
                    {
                        CheckArgumentLoosely(item); // the type it stands for was the error, which was reported (E1)
                    }
                }

                return Typed.Error;
            case ListLiteral l:
                return CheckListLiteral(l, expected);
            case UnaryExpression u:
                return CheckUnary(u, expected);
            case BinaryExpression b:
                return CheckBinary(b, expected);
            case ConditionalExpression c:
                return CheckConditional(c, expected, keepCases); // T40
            case RangeExpression r:
                foreach (var end in new[] { r.Start, r.End }.OfType<Expression>())
                {
                    CheckExpression(end, null); // what the ends are together says nothing here: `0..<c ? 1 : 2` asks for parentheses (issue K1243)
                }

                Report(ErrorIds.Syntax, r.Line, "a range stands in a `for` loop (C8)");
                return Typed.Error;
            case LambdaExpression l when expected is not null && Types.IsError(expected):
                // a lambda where a type stands that was reported or is not read, the type of a C function (R17) among them: its misfit and
                // the missing types of its parameters come from that type and are not reported beside its line (E1); a parameter of no type
                // is error-typed, and the body is checked as any lambda's
                CheckLambda(l, null, atUnreadType: true);
                return Typed.Error;
            case LambdaExpression l when expected is CFunctionType:
                // R17: a lambda takes Kurz's calling convention and captures, so it is no value of a C function type; its body is checked as any lambda's
                Report(ErrorIds.TypeMismatch, l.Line, $"a lambda where {Types.A(expected)} is required: a value of a C function type is the name of a function of the C calling convention (R17, T1)");
                CheckLambda(l, null, atUnreadType: true);
                return Typed.Error;
            case LambdaExpression l:
                // a lambda where a nullable function type is required takes the types of that function type (N1)
                return CheckLambda(l, (expected is null ? null : Types.NonNull(expected) ?? expected) as FunctionType, given: given);
            case MatchExpression m:
                return new Typed(CheckMatch(m.Subject, m.Arms, isExpression: true, expected, m.Line, keepCases ? m : null).Type);
            case LoopExpression l:
                return CheckLoopExpression(l, expected, statement: false).Type; // C11
            case WithExpression w:
                return CheckWith(w);
            case ElseExpression e:
                return CheckElse(e, isStatement: asBody, expected);
            case ParenthesizedExpression p:
                return CheckExpression(p.Inner, expected, keepCases, given, asBody);
            case SpawnExpression s:
                return CheckSpawn(s); // U2
            case AttemptExpression a:
                return CheckAttempt(a, expected, keepCases); // U46
            case KeywordExpression k:
                return CheckKeywordExpression(k, expected, keepCases, given); // J11
            case CachedExpression c:
                return CheckCached(c, expected); // J16
            default:
                throw new InvalidOperationException(expression.GetType().Name);
        }
    }

    /// <summary>Whether an expression is made only of literals and the operators of T18, T22 and T12, which a written or expected type reaches whole (L17).</summary>
    private static bool IsLiteralOnly(Expression e) => e switch
    {
        IntegerLiteral or RealLiteral or UnitLiteral or CharLiteral or BoolLiteral => true,
        StringLiteral s => s.IsPlain,
        UnaryExpression u => IsLiteralOnly(u.Operand),
        BinaryExpression b => b.Operator != TokenKind.QuestionQuestion && IsLiteralOnly(b.Left) && IsLiteralOnly(b.Right),
        ParenthesizedExpression p => IsLiteralOnly(p.Inner),
        _ => false,
    };

    /// <summary> The number or time type an expected type reaches a literal with: the type itself (L10, L17, T29), or, by the literal's
    /// kind, the one case of a union that is a number type for a number literal and the one that is a time type for a <paramref
    /// name="duration"/> literal, whatever cases of the other kind the union has (T8 with D9 and L17).
    /// </summary>
    private static PrimitiveType? Reach(KurzType? expected, bool duration = false) => expected switch
    {
        PrimitiveType p when Types.IsNumber(p) || Types.IsTime(p) => p,
        DataType d when Types.SecretOf(d) is { } held => Reach(held, duration), // H8: a literal beside a secret takes the type beside the plain value
        UnionType u => Types.ArmCases(u).Cases.OfType<PrimitiveType>().Where(c => duration ? Types.IsTime(c) : Types.IsNumber(c)).ToList() is [var one] ? one : null,
        _ => null,
    };

    // ---- literals --------------------------------------------------------------------------------

    private Typed CheckInteger(IntegerLiteralValue literal, int line, KurzType? expected, bool negative)
    {
        var value = ParseInteger(literal.Digits, literal.Radix);
        if (negative)
        {
            value = -value;
        }

        return IntegerValue(value, literal.Suffix, line, expected);
    }

    private static BigInteger ParseInteger(string digits, int radix)
    {
        if (radix == 10)
        {
            return BigInteger.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture);
        }

        var value = BigInteger.Zero;
        foreach (var c in digits)
        {
            var digit = c is >= '0' and <= '9' ? c - '0' : char.ToUpperInvariant(c) - 'A' + 10;
            value = value * radix + digit;
        }

        return value;
    }

    /// <summary>L10: the type of an integer value by its suffix and its size, or the type the context reaches it with; <c>constant-overflow</c> where it fits neither.</summary>
    private Typed IntegerValue(BigInteger value, string suffix, int line, KurzType? expected)
    {
        var target = Reach(expected);
        if (suffix.Length == 0 && target is not null)
        {
            if (Types.IsInteger(target))
            {
                if (!Types.Fits(value, target))
                {
                    Report(ErrorIds.ConstantOverflow, line, $"{value} does not fit {Types.A(target)} (L10, T6)");
                    return Typed.Error;
                }

                return new Typed(target, new IntegerConstant(value));
            }

            if (Types.IsFloating(target))
            {
                var d = DoubleOf(value);
                if (double.IsInfinity(d))
                {
                    Report(ErrorIds.ConstantOverflow, line, "the literal lies outside the range of `double` (T6, L11)");
                    return Typed.Error;
                }

                return RealValue(d, target, line, value.ToString(CultureInfo.InvariantCulture));
            }

            if (Types.IsDecimal(target))
            {
                if (BigInteger.Abs(value) > DecimalMax)
                {
                    Report(ErrorIds.ConstantOverflow, line, $"{value} does not fit a `decimal` (T6)");
                    return Typed.Error;
                }

                return new Typed(Types.Decimal, new DecimalConstant((decimal)value));
            }
        }

        PrimitiveType[] ladder = suffix switch
        {
            "U" => [Types.UInt, Types.ULong],
            "L" => [Types.Long, Types.ULong],
            "UL" => [Types.ULong],
            _ => [Types.Int, Types.Long, Types.ULong],
        };
        foreach (var type in ladder)
        {
            if (Types.Fits(value, type))
            {
                return new Typed(type, new IntegerConstant(value));
            }
        }

        Report(ErrorIds.ConstantOverflow, line, suffix.Length == 0 ? $"{value} fits no integer type (L10, T6)" : $"{value} fits none of the types the suffix `{suffix}` names (L10, T6)");
        return Typed.Error;
    }

    private Typed CheckReal(RealLiteralValue literal, int line, KurzType? expected, bool negative)
    {
        var target = realKeepsOwnType ? null : Reach(expected);
        if (literal.Suffix == "m" || (literal.Suffix.Length == 0 && target is not null && Types.IsDecimal(target)))
        {
            if (!decimal.TryParse(literal.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var m))
            {
                Report(ErrorIds.ConstantOverflow, line, "the literal lies outside the range of `decimal` (T6, L11)");
                return Typed.Error;
            }

            return new Typed(Types.Decimal, new DecimalConstant(negative ? -m : m));
        }

        if (!double.TryParse(literal.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) || double.IsInfinity(d))
        {
            Report(ErrorIds.ConstantOverflow, line, "the literal lies outside the range of `double` (T6, L11)");
            return Typed.Error;
        }

        var type = literal.Suffix == "f" ? Types.Float : literal.Suffix.Length == 0 && target is not null && Types.IsFloating(target) ? target : Types.Double;
        return RealValue(negative ? -d : d, type, line, negative ? "-" + literal.Text : literal.Text);
    }

    /// <summary>
    /// A floating-point value in its type, rounded to <c>float</c> from the <paramref name="digits"/> that write it where that is the
    /// type (<see cref="FloatOf(string)"/>); <c>constant-overflow</c> for a literal beyond the range (L11).
    /// </summary>
    private Typed RealValue(double value, PrimitiveType type, int line, string digits)
    {
        if (type.Kind == Primitive.Float)
        {
            var f = FloatOf(digits);
            if (float.IsInfinity(f) && !double.IsInfinity(value))
            {
                Report(ErrorIds.ConstantOverflow, line, "the literal lies outside the range of `float` (T6, L11)");
                return Typed.Error;
            }

            return new Typed(Types.Float, new RealConstant(f));
        }

        return new Typed(type, new RealConstant(value));
    }

    /// <summary>
    /// T23, L11, L17: the <c>float</c> nearest the value the digits write, rounded once, from the digits, as C# folds an integer
    /// constant or a literal with <c>f</c> into <c>float</c> and as its <c>float.Parse</c> reads digits since .NET Core 3.0; a fraction
    /// literal without a suffix that a <c>float</c> reaches takes that type first (L17), as one with <c>f</c>, where C# refuses it
    /// (CS0664). The <c>double</c> of the digits rounded again to <c>float</c> is another value where that <c>double</c> lands on the
    /// midpoint of two <c>float</c> values, 2^53 + 2^29 + 1 among them. Beyond the range it is an infinity.
    /// </summary>
    private static float FloatOf(string digits) => float.Parse(digits, NumberStyles.Float, CultureInfo.InvariantCulture);

    /// <summary>The <c>float</c> nearest an integer, rounded once (<see cref="FloatOf(string)"/>).</summary>
    private static float FloatOf(BigInteger value) => FloatOf(value.ToString(CultureInfo.InvariantCulture));

    /// <summary>
    /// T23, L11: the <c>double</c> nearest an integer, rounded once, from its digits, as C# folds an integer constant into
    /// <c>double</c> and as the conversion of a <c>long</c> at run time gives it; <c>(double)</c> of a <c>BigInteger</c> drops the
    /// bits past the 53rd on .NET 10, so 2^53 + 3 became 2^53 + 2 where the nearest even is 2^53 + 4. Beyond the range it is an
    /// infinity.
    /// </summary>
    private static double DoubleOf(BigInteger value) =>
        double.Parse(value.ToString(CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);

    private Typed CheckUnit(UnitLiteralValue literal, int line, KurzType? expected, bool negative)
    {
        var (factor, isTime) = literal.Unit switch
        {
            "ns" => (BigInteger.One, true),
            "us" => (new BigInteger(1_000), true),
            "ms" => (new BigInteger(1_000_000), true),
            "s" => (new BigInteger(1_000_000_000), true),
            "min" => (new BigInteger(60_000_000_000), true),
            "h" => (new BigInteger(3_600_000_000_000), true),
            "days" => (new BigInteger(86_400_000_000_000), true),
            "kb" => (new BigInteger(1024), false),
            "mb" => (new BigInteger(1024 * 1024), false),
            "gb" => (new BigInteger(1024L * 1024 * 1024), false),
            _ => throw new InvalidOperationException(literal.Unit),
        };
        var dot = literal.Number.IndexOf('.', StringComparison.Ordinal);
        var digits = literal.Number.Replace(".", "", StringComparison.Ordinal);
        var fraction = dot < 0 ? 0 : literal.Number.Length - dot - 1;
        var scaled = BigInteger.Parse(digits.Length == 0 ? "0" : digits, NumberStyles.None, CultureInfo.InvariantCulture) * factor;
        var divisor = BigInteger.Pow(10, fraction);
        if (!scaled.IsZero && scaled % divisor != 0)
        {
            Report(ErrorIds.InexactLiteral, line, isTime ? "the fraction does not fall on a whole nanosecond (L14)" : "the fraction does not fall on a whole byte (L14)");
            return Typed.Error;
        }

        var value = scaled / divisor;
        if (negative)
        {
            value = -value;
        }

        if (!isTime)
        {
            return IntegerValue(value, "", line, expected);
        }

        var target = Reach(expected, duration: true);
        if (target is not null && Types.IsDuration(target))
        {
            if (!Types.Fits(value, target))
            {
                Report(ErrorIds.ConstantOverflow, line, $"the duration does not fit {Types.A(target)} (T6, T29)");
                return Typed.Error;
            }

            return new Typed(target, new IntegerConstant(value));
        }

        if (Types.Fits(value, Types.Duration))
        {
            return new Typed(Types.Duration, new IntegerConstant(value));
        }

        if (Types.Fits(value, Types.LongDuration))
        {
            return new Typed(Types.LongDuration, new IntegerConstant(value));
        }

        Report(ErrorIds.ConstantOverflow, line, "the duration fits neither `duration` nor `longduration` (T6, T29)");
        return Typed.Error;
    }

    /// <summary>L6: every hole holds a value with a text (A2 to A15).</summary>
    private Typed CheckString(StringLiteral s)
    {
        var text = s.IsPlain ? new System.Text.StringBuilder() : null;
        foreach (var segment in s.Segments)
        {
            if (segment is HoleSegment hole)
            {
                var t = CheckExpression(hole.Expression, null);
                if (Types.IsVoid(t.Type))
                {
                    Report(ErrorIds.Syntax, hole.Expression.Line, "a call with a `void` success used as a value (O10)");
                }
                else if (hole.Format is { } format)
                {
                    if (!t.IsError)
                    {
                        CheckFormat(format, t.Type, hole.Expression.Line);
                    }
                }
                else
                {
                    HoleValue(t.Type, hole.Expression.Line);
                }
            }
            else
            {
                text?.Append(((TextSegment)segment).Text);
            }
        }

        return new Typed(Types.String, text is null ? null : new StringConstant(text.ToString()));
    }

    /// <summary> L6, A2 to A15: whether a value of the type takes a hole without a format, each error at <paramref name="line"/>: a vector
    /// is <c>not supported</c>, a type with no text <c>no-text</c>, a text that is a <c>Text()</c> without <c>pub</c> <c>not-visible</c>,
    /// and a raw pointer or a C function value <c>not supported</c>; an instance's text is a call (N9). The one reading of a hole's value,
    /// which a builder's <c>Append</c> and <c>Insert</c> take too (X15).
    /// </summary>
    private bool HoleValue(KurzType type, int line)
    {
        if (HoldsVector(type))
        {
            NotSupported(line, VectorText);
            return false;
        }

        if (RefusesSecretText(type, line))
        {
            return false;
        }

        if (!HasText(type))
        {
            Report(ErrorIds.NoText, line, $"{Types.A(type)} has no text to put into a string{WithoutText(type)} (A4, A7, A10)");
            return false;
        }

        if (PrivateText(type, line))
        {
            return false; // A9, A15: reported
        }

        var instance = HoldsInstance(type, []);
        if (instance || TextRuns(type, [], []))
        {
            // N9: the text of an instance is its `Text()`, a call (A5), and so is that of a `data` value whose type, or one derived from it,
            // declares one (D16), and of a type parameter whose limit does (A10)
            CallRan();
        }

        if (!instance && HoldsRaw(type, []))
        {
            NotSupported(line, "the text of a raw pointer or of a C function value, which no rule gives (A4, R10, R17)");
            return false;
        }

        return true;
    }

    /// <summary>A2 to A15: whether a value of the type has a text for <c>print</c> and an interpolation. The error type has one, so that nothing more is reported.</summary>
    private bool HasText(KurzType type) => HasText(type, []);

    /// <summary> O7, A7: a <c>throw</c> that nothing takes shows the text of its value, so that a value whose text would show a <c>void</c>
    /// case, which has none, is <c>no-text</c> at the <c>throw</c>, as at a <c>print</c>.
    /// </summary>
    private void CheckThrownText(KurzType type, int line)
    {
        if (ShowsVoid(type, [], []))
        {
            Report(ErrorIds.NoText, line, $"{Types.A(type)} has a `void` case, which has no text to show where nothing takes the `throw` (A7, O7)");
        }
    }

    /// <summary>
    /// O7, A7: a bare <c>throw</c> in an arm of <c>else</c> without a name, as <see cref="CheckThrownText"/> reads a value: <c>no-text</c> where
    /// the text of a case that reaches the arm would show a <c>void</c> case. The emitter throws the call's whole result after most arms
    /// <c>else</c> (<c>ElseArms</c>), so where only a case that never reaches the arm would show one, the <c>throw</c> is <c>not supported</c>.
    /// </summary>
    private void CheckBareThrow(int line)
    {
        if (elseArmCases.Reaching.FirstOrDefault(c => ShowsVoid(c, [], [])) is { } shown)
        {
            CheckThrownText(shown, line);
        }
        else if (elseArmCases.Thrown.Any(c => ShowsVoid(c, [], [])))
        {
            NotSupported(line, "a bare `throw` in an arm `else` of a call with another case whose text would show a `void` case (O7, A7)");
        }
    }

    /// <summary>
    /// The walk of <see cref="CheckThrownText"/>: whether the text of a thrown value reaches a <c>void</c> case. An instance shows its class's
    /// <c>Text()</c> or the class's name (O7) and a value whose type declares <c>Text()</c> that text (D16), so neither is entered; the type
    /// arguments of a data type are read at each use, and its fields once, with those of every type derived from it (D6); a named union
    /// entered already adds nothing (D22).
    /// </summary>
    private bool ShowsVoid(KurzType type, HashSet<DataSymbol> seen, HashSet<UnionSymbol> entered) => type switch
    {
        _ when Types.IsVoid(type) => true,
        ListType l => ShowsVoid(l.Element, seen, entered),
        MapType m => ShowsVoid(m.Key, seen, entered) || ShowsVoid(m.Value, seen, entered),
        UnionType { Named: { } n } when !entered.Add(n) => false,
        UnionType u => u.Cases.Any(c => ShowsVoid(c, seen, entered)),
        DataType { Symbol.TextMethod: not null } => false,
        DataType d => HeldArguments(d).Any(a => ShowsVoid(a, seen, entered)) || (seen.Add(d.Symbol) && PartsOf(d).Any(p => ShowsVoid(p, seen, entered))),
        _ => false,
    };
    /// <summary>
    /// A4, A7: what a message adds for a type that has no text: the part of it that has none, which can stand several types deep, the derived
    /// type a value of it can be where the part is held by that one alone (D6), and what would give the part a text.
    /// </summary>
    private string WithoutText(KurzType type)
    {
        if (PartWithoutText(type, null, []) is not { } found)
        {
            return "";
        }

        var (part, derived) = found;
        if (derived is null && Types.Same(part, type))
        {
            return part switch
            {
                ClassType => ": its class declares no `Text()`",
                InterfaceType => ": the interface declares no `Text()`",
                TypeParameterType => ": no limit of it declares `Text()`",
                _ => "",
            };
        }

        var holds = derived is null ? "it holds" : type is DataType above && Types.HasBaseOrIs(derived.Symbol, above.Symbol) ? $"its derived type `{derived}` holds" : $"it may hold a value of `{derived}`, which holds";
        return Types.IsVoid(part)
            ? $": {holds} a `void` case, which has none"
            : $": {holds} {Types.A(part)}, {part switch { ClassType => "whose class declares no `Text()`", InterfaceType or TypeParameterType => "which declares no `Text()`", _ => "which has none" }}";
    }

    /// <summary>
    /// The walk of <see cref="WithoutText"/>: the first part of a type that <see cref="HasText(KurzType)"/> finds without a text, and the
    /// derived type whose own field holds it, or null where the type has a text. A type entered already is not entered again.
    /// </summary>
    private (KurzType Part, DataType? Derived)? PartWithoutText(KurzType type, DataType? derived, HashSet<KurzType> entered)
    {
        if (HasText(type))
        {
            return null;
        }

        IEnumerable<KurzType> held = type switch
        {
            ListType l => [l.Element],
            MapType m => [m.Key, m.Value],
            UnionType u => u.Cases,
            WeakRefType w => [w.Target],
            DataType d => d.Symbol.Fields.Select(f => SubstituteData(d, f.Type)),
            _ => [],
        };
        if (!entered.Add(type))
        {
            return null;
        }

        var found = held.Select(h => PartWithoutText(h, derived, entered)).FirstOrDefault(f => f is not null);
        found ??= type is DataType of ? DerivedFrom(of.Symbol).Select(x => PartWithoutText(x, x, entered)).FirstOrDefault(f => f is not null) : null;
        return found ?? (type is DataType or ListType or MapType or UnionType or WeakRefType ? null : (type, derived));
    }

    /// <summary>
    /// A data type has a text when each type argument that a field reaches has one, and its fields have one with its own
    /// type parameters standing for those arguments, and so does each type derived from it (<see cref="PartsOf"/>). The fields of a type are read once for the
    /// whole question, so that a type that holds itself ends, and each use of it is still judged on its own type arguments.
    /// </summary>
    private bool HasText(KurzType type, List<DataSymbol> seen) => HasText(type, seen, []);

    /// <summary>
    /// The walk of <see cref="HasText(KurzType, List{DataSymbol})"/>: a named union entered already adds nothing, so one that holds itself
    /// through a list or a map ends (D22), and neither do the fields of a data type read already, since one without a text ends the question
    /// (issue K928). <paramref name="seen"/> holds the data types whose fields the walk stands in.
    /// </summary>
    private bool HasText(KurzType type, List<DataSymbol> seen, HashSet<object> entered) => type switch
    {
        PrimitiveType or EnumType or NullType => true, // A4: null shows `null`
        ActorType => true, // U2: its actor's name and number
        FlagsType => true, // A13: the names it holds, or `None`
        HasherType => true, // H6: the name of its type
        TextBuilderType => true, // X15: the text it holds
        ErrorType => true,
        ListType l => HasText(l.Element, seen, entered),
        MapType m => HasText(m.Key, seen, entered) && HasText(m.Value, seen, entered), // A6, M9: a key may be an instance of a class (K4), which has its class's text or none
        UnionType { Named: { } n } when !entered.Add(n) => true,
        UnionType u => u.Cases.All(c => HasText(c, seen, entered)),
        DataType { Symbol.TextMethod: not null } => true, // A5, D16: the text its body declares, and not its fields'
        DataType d when Types.SecretOf(d) is not null => true, // H8: `[secret]`, whatever it holds
        DataType d => ArgumentsHaveText(d, seen, entered) && (!entered.Add(d.Symbol) || Fields(d.Symbol, seen, entered)),
        ClassType c => c.Symbol.TextMethod is not null, // A4, A5: an instance has the text its class declares, and none else
        InterfaceType face => face.Symbol.TextMethod is not null, // A10: a value of an interface that declares `string Text()`
        WeakRefType w => HasText(w.Target, seen, entered), // A4 with R3: the text of what its read gives
        PointerType or CFunctionType => true, // its text is not read (HoldsRaw), and decides nothing here
        TypeParameterType p => p.Symbol.LimitUnread || p.Symbol.Limits.Any(face => face.TextMethod is not null) // A10: a limit that declares `string Text()`
            || p.Symbol.ClassLimit?.TextMethod is not null // A9, A10: a class limit whose chain declares it
            || seen.Any(s => s.TypeParameters.Contains(p.Symbol.Written)), // a parameter of a data type whose fields are read: its argument is judged where the type is used
        _ => false, // a function value
    };

    // D22: the named unions entered already go along, so that a union reached again through a type argument or a field ends the walk
    private bool ArgumentsHaveText(DataType d, List<DataSymbol> seen, HashSet<object> entered) =>
        HeldArguments(d).All(a => HasText(a, seen, entered));

    private bool Fields(DataSymbol symbol, List<DataSymbol> seen, HashSet<object> entered)
    {
        seen.Add(symbol);
        var result = symbol.Fields.All(f => HasText(f.Type, seen, entered)) && DerivedFrom(symbol).All(x => HasText(x, seen, entered));
        seen.RemoveAt(seen.Count - 1);
        return result;
    }

    private static KurzType SubstituteData(DataType d, KurzType type)
    {
        if (d.TypeArguments.Count == 0)
        {
            return type;
        }

        var map = d.Symbol.TypeParameters.Zip(d.TypeArguments).ToDictionary(p => p.First, p => p.Second);
        return Types.Substitute(type, map);
    }

    // ---- names and members -----------------------------------------------------------------------

    /// <summary>A name as a value: a variable, the one value of a data type without fields (D8), or the name of a function of the C calling convention as a value of its C function type (R17).</summary>
    private Typed CheckName(NameExpression n, KurzType? expected = null)
    {
        if (LeftOutSlot(n.Name, out var part))
        {
            Report(ErrorIds.UnknownName, n.Line, $"`{n.Name}` is a slot of the optional part `{part}`, which a use may leave out: read it inside a group of that part, `[{part} ...]` (J2, J5)");
            return Typed.Error;
        }

        var (variable, _) = Lookup(n.Name);
        if (variable is not null && passVariables.TryGetValue(variable, out var pass))
        {
            return FieldVariableAsValue(pass, n.Line); // T33: `f` of a loop over `T.Fields` is no value
        }

        if (variable is null && BoundConstant(n.Name) is { } constant)
        {
            return new Typed(constant.Of, constant.Value); // T35: in a copy, the constant its call gave, known while it compiles
        }

        if (variable is null && TypeParameter(n.Name)?.Constant is { } unread && Types.IsError(unread))
        {
            return Typed.Error; // T35: a constant whose type was not read has its diagnostic already, and its uses none (E1)
        }

        if (variable is not null)
        {
            variable.Read = true;
            model.RecordName(n, variable);
            SiblingRead(n, variable); // Z3
            UseOfMoved(n, variable, n.Line); // U12
            stateRead |= readingConstant && variable.Kind == VariableKind.Static;
            RequireRawForState(variable, n.Line);
            return Narrowed(n, new Typed(Types.Read(variable.Type))); // N3; R3: a `weak` place reads as a strong `T?`
        }

        if (ImplicitField(n.Name) is { } implicitField)
        {
            return ReadImplicitField(n, implicitField); // K7: the field of `this`
        }

        if (ImplicitStaticField(n.Name) is { } staticField)
        {
            return ReadStaticField(n, staticField); // K18: a `static` field of the class
        }

        if (InstanceFieldInStatic(n.Name, n.Line))
        {
            return Typed.Error; // K19
        }

        if (ImplicitMethods(n.Name) is { } methods)
        {
            if (InStaticMember() && !methods.Any(f => f.IsStatic))
            {
                InstanceMethodInStatic(n.Name, n.Line); // K19, with a call or without one
                return Typed.Error;
            }

            if (ImplicitPropertyOf(n.Name) is { } property)
            {
                return ReadImplicitProperty(n, property); // K7: the property of `this`
            }

            NotSupported(n.Line, "a method as a value, named without a call (K7, F11)");
            return Typed.Error;
        }

        if (OutOfReachInDefault(n.Name, n.Line) || MethodOfUnionAround(n.Name, n.Line))
        {
            return Typed.Error; // K7, V10: a member of the class hides a name outside it in a default, as in a method (C#'s CS0236)
        }

        if (standingIn is null && declaredNames.TryGetValue(n.Name, out var declaredName))
        {
            // J17: a name a use at the top level declares, which every function reads; a template's own name reads a function or a type
            // alone (J7, issue K667), and the check at its declaration finds no such name
            return ReadDeclaredName(n, declaredName);
        }

        if (runNames.ContainsKey(n.Name))
        {
            Report(ErrorIds.UnknownName, n.Line, $"`{n.Name}` is a value for the run, which the tests and the values for the run declared after it read, and no other code (Y15, V10)");
            return Typed.Error;
        }

        if (frame.Reserved is not null && frame.Reserved.Contains(n.Name))
        {
            Report(ErrorIds.UnknownName, n.Line, IsAround(n.Name)
                ? $"`{n.Name}` is a variable of the code around `{InnerPlaceHere()!.Name}`, which a function declared in a block does not read: give it a parameter, or write a lambda (F20, V10)"
                : $"`{n.Name}` is a top-level variable, which a top-level function does not read (F16, V10)");
            return Typed.Error;
        }

        if (refused.Exists(f => f.Name == n.Name))
        {
            return Typed.Error; // E1: the function's declaration, `redeclared`, is the one error (V9), whatever its name stands for, as at a call of it (issue K156)
        }

        if (caches.ContainsKey(n.Name))
        {
            // J16: a cache's name stands after `cached` and before `.Remove(key)` and `.Clear()` alone (assumed: as a class's name, K1, E4)
            Report(ErrorIds.Syntax, n.Line, $"`{n.Name}` is a cache, and no value stands here: its entry is read by `cached {n.Name}[key] {{ ... }}`, and `{n.Name}.Remove(key)` and `{n.Name}.Clear()` drop entries (J16; E4)");
            return Typed.Error;
        }

        if (classes.TryGetValue(n.Name, out var perNode) && perNode.PerNode)
        {
            // U51, T31 and T32 (assumed): the name of a `per node` actor stands before a call or a `send` alone
            Report(ErrorIds.Syntax, n.Line, $"`{n.Name}` is declared `per node`, and its name stands before a call of its method, `{n.Name}.M(...)`, and no value stands here: inside it, `this` is its reference (U51, U10; E4)");
            return Typed.Error;
        }

        if (classes.ContainsKey(n.Name))
        {
            Report(ErrorIds.Syntax, n.Line, $"`{n.Name}` is a class, and no value stands here: an instance is made by `{n.Name}(...)` (K1; E4)");
            return Typed.Error;
        }

        if (interfaces.ContainsKey(n.Name))
        {
            NotSupported(n.Line, $"the interface `{n.Name}` named where a value stands (K6)");
            return Typed.Error;
        }

        if (dataTypes.TryGetValue(n.Name, out var data))
        {
            if (!data.HasFields)
            {
                return ClosedMade(data.Name, data.IsClosed, null, n.Line) ? Typed.Error : new Typed(new DataType(data, []), new UnitConstant()); // D8: the bare name is the one value, K21
            }

            Report(ErrorIds.Syntax, n.Line, $"`{n.Name}` is a type, and no value stands here (D2; E4)");
            return Typed.Error;
        }

        if (enums.ContainsKey(n.Name))
        {
            var example = enums[n.Name].Values is [var first, ..] ? $"`{n.Name}.{first}`" : "as its name, a dot and a value's name";
            Report(ErrorIds.Syntax, n.Line, $"`{n.Name}` is a type, and no value stands here: a value of it is written {example} (D12; E4)");
            return Typed.Error;
        }

        if (flagsTypes.ContainsKey(n.Name))
        {
            Report(ErrorIds.Syntax, n.Line, $"`{n.Name}` is a type, and no value stands here: a set of it is written `{n.Name}.None` or with the name it holds, a dot before it (D13, D17; E4)");
            return Typed.Error;
        }

        if (IsUnreadName(n.Name))
        {
            return Typed.Error;
        }

        if (cFunctions.TryGetValue(n.Name, out var cFunction))
        {
            model.RecordFunctionName(n, cFunction);
            return CFunctionValue(cFunction, n.Line);
        }

        if (functions.TryGetValue(n.Name, out var named) && named is [{ TakesC: true } own])
        {
            model.RecordFunctionName(n, own);
            return CFunctionValue(own, n.Line); // a function of the package's own in the C calling convention (R12, R16)
        }

        if (expected is CFunctionType && functions.ContainsKey(n.Name))
        {
            Report(ErrorIds.TypeMismatch, n.Line, $"`{n.Name}` takes Kurz's calling convention, and {Types.A(expected)} is required: a value of a C function type is the name of a function of the C calling convention (R17, T1)");
            return Typed.Error;
        }

        if (functions.ContainsKey(n.Name) || n.Name is "print" or "eprint" || IsFenceName(n.Name))
        {
            Report(ErrorIds.Syntax, n.Line, $"`{n.Name}` is a function, and no value stands here (F11)");
            return Typed.Error;
        }

        if (Types.ByName.ContainsKey(n.Name) || n.Name is "List" or "Map" or "Bytes" or "TextBuilder" || IsAtomicName(n.Name))
        {
            Report(ErrorIds.Syntax, n.Line, $"`{n.Name}` is a type, and no value stands here (T10; E4)");
            return Typed.Error;
        }

        if (n.Name == "args")
        {
            Report(ErrorIds.UnknownName, n.Line, "`args` is seen by the top-level code alone: a function takes it as a parameter, or reads `Environment.Args()`, the list with the program's name first (S13, V10)");
            return Typed.Error;
        }

        if (n.Name == "Stdin")
        {
            Report(ErrorIds.UnknownName, n.Line, $"`Stdin` is no value: its functions are called on it, {StdinFunctions} (S22, V10)");
            return Typed.Error;
        }

        if (FunctionsOnly(n.Name) is { } rules)
        {
            Report(ErrorIds.UnknownName, n.Line, $"`{n.Name}` is no value: its functions are called on it ({rules}, V10)");
            return Typed.Error;
        }

        if (IntrinsicNameAsValue(n) || ProcessNameAsValue(n.Name, n.Line) || ImplNameRead(n.Name, n.Line))
        {
            return Typed.Error;
        }

        NothingVisible(n);
        return Typed.Error;
    }

    /// <summary> V10: no <paramref name="n"/> is visible here, <c>unknown-name</c>. Where it is the name a use gives a name slot that its
    /// template reads, standing on the use's line, the text names the use and the slot, once for the use (J7; record section 9; assumed: issue K713's text
    /// with the slot's name).
    /// </summary>
    private void NothingVisible(NameExpression n)
    {
        if (droppedNames.Exists(d => d.Contains(n.Name)))
        {
            Report(ErrorIds.UnknownName, n.Line, $"`{n.Name}` has no one value after `group by`; `list {n.Name}` gives the rows of the group (Q6)");
            return;
        }
        if (slotReads.TryGetValue(n.Name, out var read) && read.Line == n.Line)
        {
            if (!read.Reported)
            {
                read.Reported = true;
                Report(ErrorIds.UnknownName, n.Line, $"no `{n.Name}` is visible where this use of `{read.Word}` stands, the name it gives the slot `{read.Slot}`, which its template reads: declare `{n.Name}` before the use (J7, V10)");
            }

            return;
        }

        // D16, K7: the initializer of a field of a data body sees the fields declared above it alone
        if (checking is { DataOwner: { } data, DataField: { } being } && data.Field(n.Name) is not null)
        {
            Report(ErrorIds.UnknownName, n.Line, $"`{n.Name}` is not declared above `{being.Name}`: a field's default reads the fields declared above it (K7, V10)");
            return;
        }

        var member = ReferenceEquals(place.Read, n) ? place.Around switch { MemberAccess m => m, CallExpression { Callee: MemberAccess m } => m, _ => null } : null;
        var instead = ReferenceEquals(member?.Target, n) ? MathFunction.Instead(n.Name, member!.Member) : null;
        Add(Diagnostic.Error(ErrorIds.UnknownName, n.Line, $"no `{n.Name}` is visible here (V10)") with { OwnHelp = instead });
    }

    /// <summary> T2: the largest or the smallest value of a number type, C#'s <c>MaxValue</c> and <c>MinValue</c> (section 4): the
    /// ends of an integer type's range (T3), the largest finite <c>float</c> or <c>double</c> and its negation, and <c>decimal</c>'s, each
    /// a constant, which folds as a literal does (T6).
    /// </summary>
    private static Typed Limit(PrimitiveType type, bool max) => type.Kind switch
    {
        Primitive.Float => new Typed(type, new RealConstant(max ? float.MaxValue : float.MinValue)),
        Primitive.Double => new Typed(type, new RealConstant(max ? double.MaxValue : double.MinValue)),
        Primitive.Decimal => new Typed(type, new DecimalConstant(max ? decimal.MaxValue : decimal.MinValue)),
        _ => new Typed(type, new IntegerConstant(max ? Types.Range(type).Max : Types.Range(type).Min)),
    };

    /// <summary>
    /// T44: <c>double.Pi</c>, <c>double.E</c> and <c>double.Tau</c>, the nearest <c>double</c> to pi, to e and to twice pi, and the nearest
    /// <c>float</c> on <c>float</c>, constants as a limit is one; null for another name.
    /// </summary>
    internal static double? Constant(string name) => name switch
    {
        "Pi" => Math.PI,
        "E" => Math.E,
        "Tau" => Math.Tau,
        _ => null,
    };

    /// <summary>
    /// F11, V10: whether <paramref name="m"/>, a member of a name of the library that no value is, is a function of it, named without a call
    /// (issue K1412): a call of it with no argument, read into a list nobody sees, finds another error than that there is no such name, or none.
    /// </summary>
    private bool NamesFunction(MemberAccess m)
    {
        var call = new CallExpression(m.Line, m, [], []);
        model.RecordStandIn(call); // the copy no program runs, as one of StandIn
        Push(drops: true);
        CheckExpression(call, null);
        return !Pop(commit: false).Exists(d => d.Id == ErrorIds.UnknownName);
    }

    private Typed CheckMember(MemberAccess m)
    {
        if (fieldGets.TryGetValue(m, out var pass))
        {
            return CheckFieldGet(m, pass); // T33: what `f.Get(value)` became in a pass
        }

        if (PassMember(m) is { } member)
        {
            return member; // T33: `f.Name`, `f.HasDefault`, `f.InConstructor`
        }

        if (DefaultOfText(m) is { } onText)
        {
            return onText; // T34: `f.Default` on a function's text
        }

        if (m.Conditional || InChain(m.Target))
        {
            return CheckChainMember(m); // N5
        }

        if (HalfNames.Contains(m.Member) && Unwrap(m.Target) is NameExpression whole)
        {
            halfReads[whole] = m.Member; // S9: a read of one half of a `TcpHalves`, which a `move` of the other half does not end
        }

        if (CheckIntrinsicMember(m) is { } test)
        {
            return test; // R18
        }

        if (AtomicMemberAsValue(m))
        {
            return Typed.Error; // R19
        }

        // K7: a field of the class named alone in its method is the field before a name every file sees, and so is a property named
        // `Log` (MemberBeforeName) unless its type is the type that the name means and has the member behind the `.` (AsItsType)
        var meant = AsItsType(m.Target, m.Member);
        if ((meant ?? m.Target) is NameExpression n && (meant is not null
            || (Lookup(n.Name).Variable is null && !(frame.Reserved?.Contains(n.Name) ?? false) && !LeftOutSlot(n.Name, out _) && !MemberBeforeName(n.Name))))
        {
            if (KindOfCopy(n.Name, m.Member, m.Line) is { } kind)
            {
                return kind; // T33: `T.Kind` in a copy, a constant
            }

            if (IsUnreadName(n.Name) || UnreadTypeMember(n.Name, m.Member, m.Line) || TypeParameterMember(n.Name, m.Member, m.Line))
            {
                return Typed.Error;
            }

            if (enums.TryGetValue(n.Name, out var enumSymbol))
            {
                return EnumValue(enumSymbol, m.Member, m.Line);
            }

            if (flagsTypes.TryGetValue(n.Name, out var flagsSymbol))
            {
                return FlagsValue(flagsSymbol, m.Member, m.Line);
            }

            if (classes.TryGetValue(n.Name, out var classSymbol))
            {
                return classSymbol.PerNode
                    ? ActorMember(new ActorType(classSymbol), m.Member, m.Line) // U51: a member of a `per node` actor's name, as of its reference (U8)
                    : ClassStaticMember(classSymbol, m); // K7, K18, K19
            }

            if (interfaces.ContainsKey(n.Name))
            {
                NotSupported(m.Line, $"a member of the interface `{n.Name}` read through its name (K6, K7)");
                return Typed.Error;
            }

            if (dataTypes.TryGetValue(n.Name, out var data) && data.HasFields)
            {
                return StaticDataMember(data, m); // D1, D16, K19
            }

            if (n.Name == "timestamp" && m.Member == "Now")
            {
                model.RecordClockRead(m); // S15: the wall clock (section 12)
                return new Typed(Types.Timestamp);
            }

            if (n.Name == "instant" && m.Member == "Now")
            {
                model.RecordMonotonicRead(m); // S25: the monotonic clock (section 12, the monotonic clock)
                return new Typed(Types.Instant);
            }

            if (n.Name == "Environment" && m.Member == "ProcessorCount")
            {
                model.RecordProcessorRead(m); // S34: the processors the process may use
                return new Typed(Types.Int);
            }

            if (n.Name is "Stdin" or "Stdout" or "Stderr" && m.Member == "IsTerminal")
            {
                model.RecordTerminalRead(m, n.Name switch { "Stdin" => 0, "Stdout" => 1, _ => 2 }); // S42
                return new Typed(Types.Bool);
            }

            if (m.Member is "MaxValue" or "MinValue" && Types.ByName.TryGetValue(n.Name, out var number) && Types.IsNumber(number))
            {
                return Limit(number, m.Member == "MaxValue"); // T2
            }

            if (Types.ByName.TryGetValue(n.Name, out var real) && Types.IsFloating(real) && Constant(m.Member) is { } constant)
            {
                return new Typed(real, new RealConstant(Types.LaneBits(real) == 32 ? (float)constant : constant)); // T44
            }

            if (Types.ByName.TryGetValue(n.Name, out var type) && Types.IsNumber(type) && MathFunction.Forms(type, m.Member).Count > 0)
            {
                Report(ErrorIds.Syntax, m.Line, $"`{n.Name}.{m.Member}` is a function, and no value stands here (T43, F11)");
                return Typed.Error;
            }

            if (IsBuiltInName(n.Name) || functions.ContainsKey(n.Name))
            {
                if (IsBuiltInName(n.Name) && NamesFunction(m))
                {
                    Report(ErrorIds.Syntax, m.Line, $"`{n.Name}.{m.Member}` is a function, and no value stands here (F11)");
                    return Typed.Error;
                }

                Report(ErrorIds.UnknownName, m.Line, $"`{n.Name}` has no member `{m.Member}` (V10)");
                return Typed.Error;
            }
        }

        var target = CheckExpression(m.Target, null);
        if (!target.IsError && ViewedLimit(m.Target, target.Type) is { } viewed)
        {
            return MemberOf(new TypeParameterType(viewed), m.Member, m.Line); // T19, T33: in a copy, the limits' members alone
        }

        if (target.Type is ClassType owner && Property(owner.Symbol, m.Member) is { } property)
        {
            return ReadProperty(m, owner, property); // K7: a call at every read, which no test narrows (N9)
        }

        if (Types.SecretOf(target.Type) is { } held)
        {
            return SecretMember(m, (DataType)target.Type, held); // H8
        }

        return Narrowed(m, MemberOf(target.Type, m.Member, m.Line)); // N3
    }

    /// <summary>D12: <c>Plan.Free</c>, a value of the enum, a constant (section 4); <c>From</c> is called (D18), and any other name is no value of it (V10).</summary>
    private Typed EnumValue(EnumSymbol symbol, string member, int line)
    {
        var index = symbol.IndexOf(member);
        if (index >= 0)
        {
            return new Typed(new EnumType(symbol), new EnumConstant(index));
        }

        if (member == "From")
        {
            Report(ErrorIds.Syntax, line, $"`{symbol.Name}.From` is a function, and no value stands here: it is called, `{symbol.Name}.From(n)` (D18, F11)");
            return Typed.Error;
        }

        if (symbol.Refused && symbol.Declaration.Values.Any(v => v.Name == member))
        {
            return Typed.Error; // a value its declaration wrote and that was reported there (E1)
        }

        Report(ErrorIds.UnknownName, line, $"`{symbol.Name}` has no value `{member}` (D12, V10)");
        return Typed.Error;
    }

    /// <summary>
    /// D13, D17: <c>Access.Read</c>, the set that holds that name, and <c>Access.None</c>, the set that holds nothing, each a constant;
    /// <c>From</c> is called (D19), and any other name is no name of the type (V10).
    /// </summary>
    private Typed FlagsValue(FlagsSymbol symbol, string member, int line)
    {
        var index = symbol.IndexOf(member);
        if (symbol.Refused && (index >= 0 || member == "None" || symbol.Declaration.Values.Any(v => v.Name == member)))
        {
            return Typed.Error; // the declaration's error was reported there, and the names have no bits (E1)
        }

        if (index >= 0)
        {
            // D19: the numbers of a type that names itself in one of them, `All = P.R | P.W`, are not read there, and its error says what stands for a number
            return new Typed(new FlagsType(symbol), new FlagsConstant(index < symbol.Bits.Count ? symbol.Bits[index] : 0));
        }

        if (member == "None")
        {
            return new Typed(new FlagsType(symbol), new FlagsConstant(0));
        }

        if (member == "From")
        {
            Report(ErrorIds.Syntax, line, $"`{symbol.Name}.From` is a function, and no value stands here: it is called, `{symbol.Name}.From(n)` (D19, F11)");
            return Typed.Error;
        }

        Report(ErrorIds.UnknownName, line, $"`{symbol.Name}` has no name `{member}` (D13, V10)");
        return Typed.Error;
    }

    /// <summary>
    /// The members the reference gives a type: a string's <c>Bytes</c> and <c>Chars</c> (T15), a list's
    /// <c>Count</c> (M9), a data value's fields (D1), a listener's <c>Port</c> (S9). A member no rule gives the type is a name that is not
    /// visible here, V10's <c>unknown-name</c> (the reading in <c>compiler/README.md</c>); a member of a
    /// union is <c>type-mismatch</c>, since a union is one of its cases only after a <c>match</c> (D9). A
    /// type parameter has members only through a limit (T19), so a member of one without a limit is
    /// <c>unknown-name</c>, and of one with a limit, which the checker does not read, <c>not supported</c>.
    /// </summary>
    private Typed MemberOf(KurzType type, string member, int line)
    {
        switch (type)
        {
            case ErrorType:
                return Typed.Error;
            case PrimitiveType { Kind: Primitive.String }:
                if (member == "Bytes")
                {
                    return new Typed(new ListType(Types.Byte));
                }

                if (member == "Chars")
                {
                    return new Typed(new ListType(Types.Char));
                }

                if (member == "Pointer")
                {
                    RequireRaw(line, "`s.Pointer`", "R15");
                    return new Typed(new PointerType(Types.Byte)); // R15: the string's UTF-8 bytes
                }

                break;
            case TextBuilderType when member == "Bytes":
                return new Typed(new ListType(Types.Byte)); // X15: the bytes of its text, as a string's (T15)
            case TextBuilderType when member == "Chars":
                return new Typed(new ListType(Types.Char)); // X15: its characters, as a string's (T15)
            case TextBuilderType when member == "Capacity":
                return new Typed(Types.Int); // X15: the bytes its block has room for, as C#'s `Capacity`
            case ListType list:
                if (member == "Count")
                {
                    return new Typed(Types.Int);
                }

                if (member == "Pointer")
                {
                    var pointer = PointerTo(list.Element, line, "`l.Pointer`"); // R15: a list of a type a pointer points to
                    if (!Types.IsError(pointer))
                    {
                        RequireRaw(line, "`l.Pointer`", "R15");
                    }

                    return new Typed(pointer);
                }

                break;
            case PrimitiveType { Kind: Primitive.Duration or Primitive.LongDuration } when TotalScale(member) is not null:
                return new Typed(Types.Double); // T39: the count in the unit, as C#'s `TimeSpan.TotalSeconds` (section 4)
            case PrimitiveType { Kind: Primitive.Duration } when member == "WholeNanoseconds":
                return new Typed(Types.Long); // T39: the exact count, which no integer type holds of a `longduration`
            case PrimitiveType when member == "Bits" && BitsOf(type) is { } bits:
                return new Typed(bits); // T41
            case PrimitiveType { Kind: Primitive.Instant } when member == "Elapsed":
                return new Typed(Types.Duration); // S25: `instant.Now - t` (section 12, assumed with the monotonic clock)
            case MapType when member == "Count":
                return new Typed(Types.Int); // M9: the count of its entries, as C#'s `Dictionary.Count` (section 4)
            case DataType d:
                {
                    var field = d.Symbol.Field(member);
                    if (field is not null && !MethodOverPrivateField(d.Symbol, member))
                    {
                        return DataFieldVisible(field, d.Symbol, line) ? new Typed(Types.Read(SubstituteData(d, field.Type))) : Typed.Error; // R3
                    }

                    if (BodyDeclares(d.Symbol, member))
                    {
                        if (d.Symbol.Chain.Any(s => dataMethodErrors.Contains((s, member))) && DataMethodsOf(d.Symbol, member) is null)
                        {
                            return Typed.Error; // its declaration reported the error (E1)
                        }

                        NotSupported(line, DataMethodsOf(d.Symbol, member) is not null
                            ? "a method of a data type named without a call (D16, F11)"
                            : "a member of the body of a data type that the checker does not read (D16)"); // refused where it is declared
                        return Typed.Error;
                    }

                    break;
                }

            case ClassType c:
                return ClassMember(c, member, line); // K1, F9
            case ActorType actor:
                return ActorMember(actor, member, line); // U8
            case InterfaceType face:
                return InterfaceMember(face, member, line); // K6, K7
            case EnumType e when member == "Number":
                if (e.Symbol.Refused)
                {
                    return new Typed(Types.Int); // the declaration's error was reported there (E1)
                }

                if (!e.Symbol.Numbered)
                {
                    Report(ErrorIds.EnumNumber, line, $"`{e}` numbers none of its values, so a value of it has no `Number` (D20)");
                    return Typed.Error;
                }

                return new Typed(Types.Int); // D18
            case FlagsType when member == "Number":
                return new Typed(Types.Int); // D19: the sum of the bits the set holds
            case HandleType { Kind: Handle.TcpListener } when member == "Port":
                return new Typed(Types.Int); // S9
            case ChildProcessType when member is "Stdin" or "Stdout" or "Stderr":
                return new Typed(Types.Nullable(Types.File)); // S19: a stream where the command set it to `Stdio.Piped`, else `null`
            case ChildProcessType when member == "Id":
                return new Typed(Types.Int); // S19: its process's number
            case UnionType { Named: { } named } when UnionDeclares(named, member) || UnionDeclaresField(named, member):
                if (!named.Methods.ContainsKey(member))
                {
                    return Typed.Error; // its declaration reported the error (E1)
                }

                NotSupported(line, "a method of a named union named without a call (D24, F11)");
                return Typed.Error;
            case UnionType { Named: { } named }:
                // D24: no member common to every case is a member of the union
                Report(ErrorIds.TypeMismatch, line, $"`{named.Name}` declares no member `{member}`, and a value of it is one of its cases only after a `match` (D24, D9)");
                return Typed.Error;
            case UnionType when Types.NonNull(type) is not null:
                Report(ErrorIds.NullableUnchecked, line, $"`{member}` is read from {Types.A(type)} without a check (N2)");
                return Typed.Error;
            case UnionType:
                Report(ErrorIds.TypeMismatch, line, $"{Types.A(type)} is one of its cases only after a `match` (D9)");
                return Typed.Error;
            case TypeParameterType p:
                return MemberOfParameter(p.Symbol, member, line); // T19
            default:
                break;
        }

        Report(ErrorIds.UnknownName, line, $"{Types.A(type)} has no member `{member}` (V10)");
        return Typed.Error;
    }

    /// <summary>D16: whether the body of the type or of a base of it declares a member of the name, one the checker refused among them.</summary>
    private static bool BodyDeclares(DataSymbol symbol, string member)
    {
        for (DataSymbol? s = symbol; s is not null; s = s.Base)
        {
            if (BodyNames(s).Contains(member))
            {
                return true;
            }
        }

        return false;
    }

    private Typed CheckIndex(IndexExpression i)
    {
        if (i.Conditional)
        {
            return CheckConditionalIndex(i); // N5
        }

        if (InChain(i.Target))
        {
            // N5: C# reads an index after `?.` inside the chain, which section 4 does not say
            NotSupported(i.Line, "an index after `?.` or `?[` (N5)");
            CheckLoosely(i.Target, i.Index);
            return Typed.Error;
        }

        var target = CheckExpression(i.Target, null);
        if (Types.SecretOf(target.Type) is { } held)
        {
            return SecretIndex(i, (DataType)target.Type, held); // H8
        }

        if (i.Index is RangeExpression range)
        {
            if (Unchecked(target, i.Line, "sliced"))
            {
                CheckLoosely(range);
                return Typed.Error;
            }

            return CheckPart(i, target, range);
        }

        if (target.Type is MapType map)
        {
            return CheckMapRead(i, map);
        }

        var index = CheckExpression(i.Index, target.Type is PointerType ? null : Types.Int); // R10: an offset is an `int` or a `long`, so a literal takes the type L10 gives it
        if (target.Type is PointerType)
        {
            return CheckPointerIndex(i, target, index); // R10
        }

        if (target.Type is ListType && Unchecked(index, i.Line, "used as an index"))
        {
            return Typed.Error;
        }

        if (target.Type is ListType && !index.IsError && !Types.IsInteger(index.Type))
        {
            Report(ErrorIds.TypeMismatch, i.Line, $"an index is an integer, not {Types.A(index.Type)} (M9, T2)");
        }

        if (Unchecked(target, i.Line, "indexed"))
        {
            return Typed.Error;
        }

        switch (target.Type)
        {
            case ErrorType:
                return Typed.Error;
            case PrimitiveType { Kind: Primitive.String }:
                Report(ErrorIds.StringIndex, i.Line, "a string is indexed through `.Bytes` or `.Chars` (T15)");
                return Typed.Error;
            case TextBuilderType:
                Report(ErrorIds.StringIndex, i.Line, BuilderIndexText);
                return Typed.Error;
            case ListType l:
                return new Typed(Types.Read(l.Element)); // R3: a `weak` item reads as a strong `T?`
            default:
                Report(ErrorIds.TypeMismatch, i.Line, $"{Types.A(target.Type)} is not indexed (M9)");
                return Typed.Error;
        }
    }

    /// <summary> M9: <c>map[key]</c>, the value of the key's entry or <c>null</c>, of the nullable type of the map's values (N1),
    /// which is the values' own type where they are nullable, so that a missing entry and a <c>null</c> one read alike (section 4).
    /// </summary>
    private Typed CheckMapRead(IndexExpression i, MapType map)
    {
        CheckKey(i.Index, map);
        return new Typed(map.Entry);
    }

    /// <summary> M9: the key of an index into the map, read or written. Where the key's type compares by a clause, the access
    /// runs that <c>==</c> and the key's hash, a call that ends N9's narrowing.
    /// </summary>
    private void CheckKey(Expression index, MapType map)
    {
        var key = CheckExpression(index, map.Key);
        if (!key.IsError && !Types.Assignable(key.Type, map.Key))
        {
            ReportMismatch(key.Type, map.Key, index.Line, $"{Types.A(key.Type)} where a key of `{map}`, {Types.A(map.Key)}, is required", "M9");
        }

        if (ComparesByClause(map.Key, new HashSet<object>(ReferenceEqualityComparer.Instance)))
        {
            EndChangeableNarrowing(); // N9: the access runs the key's `==` and hash, a call where its class names its fields (K5)
        }
    }

    /// <summary> M9: <c>xs[a..&lt;b]</c> and <c>xs[a..b]</c>, a new list of the items from position <c>a</c> to <c>b</c>, whose ends
    /// are read as C8 reads a range's, <c>reversed-range</c> among them (section 4); a part of a string is <c>string-index</c>, as its
    /// index is (T15).
    /// </summary>
    private Typed CheckPart(IndexExpression i, Typed target, RangeExpression range)
    {
        RecordThrough(i.Index, new Typed(CheckRange(range))); // a range has the type of its numbers (C8)
        switch (target.Type)
        {
            case ErrorType:
                return Typed.Error;
            case PrimitiveType { Kind: Primitive.String }:
                Report(ErrorIds.StringIndex, i.Line, "a string is indexed through `.Bytes` or `.Chars` (T15)");
                return Typed.Error;
            case TextBuilderType:
                Report(ErrorIds.StringIndex, i.Line, BuilderIndexText);
                return Typed.Error;
            case ListType l:
                return new Typed(l); // an end that is no integer was reported by the range, and the part is still a list (E1)
            default:
                Report(ErrorIds.TypeMismatch, i.Line, $"a part is taken of a list, not of {Types.A(target.Type)} (M9)");
                return Typed.Error;
        }
    }

    // ---- operators -------------------------------------------------------------------------------

    private Typed CheckUnary(UnaryExpression u, KurzType? expected)
    {
        if (u.Operator == TokenKind.Star)
        {
            return CheckDeref(u); // R10
        }

        if (u.Operator == TokenKind.Ampersand)
        {
            return CheckAddress(u); // R10
        }

        if (u.Operator == TokenKind.Minus)
        {
            // L17: a `-` written directly before a literal belongs to the literal
            switch (u.Operand)
            {
                case IntegerLiteral i:
                    return CheckInteger(i.Value, i.Line, expected, negative: true);
                case RealLiteral r:
                    return CheckReal(r.Value, r.Line, expected, negative: true);
                case UnitLiteral l:
                    return CheckUnit(l.Value, l.Line, expected, negative: true);
                default:
                    break;
            }
        }

        // L17: an operand made of literals takes the type the context reaches it with and folds in it, without T28's promotion, which is
        // for the operand of a run-time operation; so `short s = -(5)` is a `short`, as `short s = -5` is
        var literal = IsLiteralOnly(u.Operand);
        var operand = CheckExpression(u.Operand, u.Operator != TokenKind.Bang && literal ? expected : null);
        if (u.Operator == TokenKind.Tilde && Types.SecretOf(operand.Type) is PrimitiveType bits && Types.IsInteger(bits))
        {
            return new Typed(SecretType(Types.IsNarrow(bits) ? Types.Int : bits)); // H8, T28
        }

        return operand.IsError || Unchecked(operand, u.Line, $"under `{Operator(u.Operator)}`") ? Typed.Error : Unary(u, operand, literal);
    }

    /// <summary>T18, T22: `-`, `!` and `~` on a value, folded where it is a constant; <paramref name="literal"/> where the operand is made of literals, which no promotion reaches (L17).</summary>
    private Typed Unary(UnaryExpression u, Typed operand, bool literal)
    {
        switch (u.Operator)
        {
            case TokenKind.Minus:
                if (Types.IsUnsigned(operand.Type) && !Types.IsNarrow(operand.Type))
                {
                    // T9 and T23 judge two operands; whether `-` on one `uint` or `ulong` value is an error or wraps no rule says. `-5U` and
                    // `uint u = -1` are no such value: the `-` belongs to the literal (L17)
                    NotSupported(u.Line, $"`-` on {Types.A(operand.Type)}, which no rule gives a meaning");
                    return Typed.Error;
                }

                if (Types.IsNumber(operand.Type) || Types.IsDuration(operand.Type))
                {
                    var type = Types.IsNarrow(operand.Type) && !literal ? Types.Int : (PrimitiveType)operand.Type; // T28: a narrow operand is promoted under every operator
                    return Fold(type, u.Line, operand.Constant switch
                    {
                        IntegerConstant c => new IntegerConstant(-c.Value),
                        RealConstant c => new RealConstant(-c.Value),
                        DecimalConstant c => new DecimalConstant(-c.Value),
                        _ => null,
                    });
                }

                break;
            case TokenKind.Bang:
                if (operand.Type is PrimitiveType { Kind: Primitive.Bool })
                {
                    return new Typed(Types.Bool, operand.Constant is BoolConstant b ? new BoolConstant(!b.Value) : null);
                }

                break;
            case TokenKind.Tilde:
                if (operand.Type is FlagsType flags)
                {
                    // D17: the names of the type that the set does not hold, and no bit that no name has (section 4, assumed there)
                    return new Typed(flags, operand.Constant is FlagsConstant set ? new FlagsConstant(~set.Bits & flags.Symbol.All) : null);
                }

                if (Types.IsInteger(operand.Type))
                {
                    var type = Types.IsNarrow(operand.Type) && !literal ? Types.Int : (PrimitiveType)operand.Type;
                    return new Typed(type, operand.Constant is IntegerConstant c ? new IntegerConstant(Types.IsUnsigned(type) ? Types.Range(type).Max - c.Value : -c.Value - 1) : null);
                }

                break;
            default:
                throw new InvalidOperationException(u.Operator.ToString());
        }

        Report(ErrorIds.TypeMismatch, u.Line, $"`{Operator(u.Operator)}` takes no `{operand.Type}` (T18, T22)");
        return Typed.Error;
    }

    /// <summary>The operator as its line writes it, <c>+=</c> among them (M12).</summary>
    private static string Operator(BinaryExpression b) => b.Compound ? $"{Operator(b.Operator)}=" : Operator(b.Operator);

    /// <summary>M12, T18: the help line of <c>s += "x"</c>, which no text takes.</summary>
    private static string? JoinHelp(BinaryExpression b, Typed left) => b is { Compound: true, Operator: TokenKind.Plus } && Types.Same(left.Type, Types.String) && SourceOf(b.Left) is { } target
        ? $"write `{target} = \"{{{target}}}...\"`, with what the text gains in place of the dots" : null;

    private static string Operator(TokenKind kind) => kind switch
    {
        TokenKind.Plus => "+",
        TokenKind.Minus => "-",
        TokenKind.Star => "*",
        TokenKind.Slash => "/",
        TokenKind.Percent => "%",
        TokenKind.PlusPercent => "+%",
        TokenKind.MinusPercent => "-%",
        TokenKind.StarPercent => "*%",
        TokenKind.EqualEqual => "==",
        TokenKind.NotEqual => "!=",
        TokenKind.Less => "<",
        TokenKind.LessEqual => "<=",
        TokenKind.Greater => ">",
        TokenKind.GreaterEqual => ">=",
        TokenKind.AmpersandAmpersand => "&&",
        TokenKind.BarBar => "||",
        TokenKind.Bang => "!",
        TokenKind.Ampersand => "&",
        TokenKind.Bar => "|",
        TokenKind.Caret => "^",
        TokenKind.Tilde => "~",
        TokenKind.LessLess => "<<",
        TokenKind.GreaterGreater => ">>",
        TokenKind.QuestionQuestion => "??",
        _ => kind.ToString(),
    };

    private enum OperatorClass
    {
        Arithmetic,
        Wrapping,
        Comparison,
        Logical,
        Bits,
        Shift,
    }

    private static OperatorClass ClassOf(TokenKind kind) => kind switch
    {
        TokenKind.Plus or TokenKind.Minus or TokenKind.Star or TokenKind.Slash or TokenKind.Percent => OperatorClass.Arithmetic,
        TokenKind.PlusPercent or TokenKind.MinusPercent or TokenKind.StarPercent => OperatorClass.Wrapping,
        TokenKind.EqualEqual or TokenKind.NotEqual or TokenKind.Less or TokenKind.LessEqual or TokenKind.Greater or TokenKind.GreaterEqual => OperatorClass.Comparison,
        TokenKind.AmpersandAmpersand or TokenKind.BarBar => OperatorClass.Logical,
        TokenKind.Ampersand or TokenKind.Bar or TokenKind.Caret => OperatorClass.Bits,
        TokenKind.LessLess or TokenKind.GreaterGreater => OperatorClass.Shift,
        _ => throw new InvalidOperationException(kind.ToString()),
    };

    /// <summary>
    /// The two operands, with L17's reach: a written or expected type reaches both when both are
    /// made of literals; a literal operand takes the type of the other operand when that one has
    /// one; the count of a shift is an <c>int</c>.
    /// </summary>
    private (Typed Left, Typed Right) Operands(Expression left, Expression right, KurzType? expected, OperatorClass cls)
    {
        var leftLiteral = IsLiteralOnly(left);
        var rightLiteral = IsLiteralOnly(right);
        var reach = cls is OperatorClass.Comparison or OperatorClass.Logical ? null : expected;
        if (cls == OperatorClass.Shift)
        {
            var l = CheckExpression(left, leftLiteral ? reach : null);
            var r = CheckExpression(right, Types.Int);
            return (l, r);
        }

        if (cls == OperatorClass.Logical)
        {
            return (CheckExpression(left, Types.Bool), CheckExpression(right, Types.Bool));
        }

        if (leftLiteral && !rightLiteral)
        {
            var r = CheckExpression(right, null);
            var l = CheckExpression(left, Reach(r.Type));
            return (l, r);
        }

        if (rightLiteral && !leftLiteral)
        {
            var l = CheckExpression(left, null);
            var r = CheckExpression(right, Reach(l.Type));
            return (l, r);
        }

        return (CheckExpression(left, leftLiteral ? reach : null), CheckExpression(right, rightLiteral ? reach : null));
    }

    private Typed CheckBinary(BinaryExpression b, KurzType? expected)
    {
        if (b.Operator == TokenKind.QuestionQuestion)
        {
            return CheckCoalesce(b); // N4
        }

        var cls = ClassOf(b.Operator);
        if (cls == OperatorClass.Comparison && CompareWithNull(b) is { } withNull)
        {
            return withNull; // R10: a pointer compares with `null`; N3: a nullable value does
        }

        var (left, right) = cls == OperatorClass.Logical ? Logical(b) : Operands(b.Left, b.Right, expected, cls);
        if (cls == OperatorClass.Comparison)
        {
            endsAtComparison[b] = (changeableEnds, weakEnds, changedPaths.Count); // N3, N7, N9: what a test of the two sides shows held up to here
        }

        if (b.Operator is TokenKind.EqualEqual or TokenKind.NotEqual && !left.IsError && !right.IsError && (Types.NonNull(left.Type) is not null || Types.NonNull(right.Type) is not null))
        {
            // section 4: `null` equals `null` alone, and two values compare as their types do (N10)
            return Comparison(b, left with { Type = Types.NonNull(left.Type) ?? left.Type }, right with { Type = Types.NonNull(right.Type) ?? right.Type });
        }

        if (!left.IsError && !right.IsError && Types.NonNull(left.Type) is null && Types.NonNull(right.Type) is null && SecretOperation(b, cls, left, right) is { } secret)
        {
            return secret; // H8
        }

        // N2, H8: beside a secret the nullable side is the fault, on either side, and what the operator gives is no plain `bool`
        var secretLeft = Types.SecretOf(left.Type) is not null;
        var (first, second) = secretLeft ? (right, left) : (left, right);
        if (left.IsError || right.IsError || Unchecked(first, b.Line, $"under `{Operator(b)}`") || Unchecked(second, b.Line, $"under `{Operator(b)}`"))
        {
            return cls is OperatorClass.Comparison or OperatorClass.Logical && !secretLeft && Types.SecretOf(right.Type) is null ? new Typed(Types.Bool) : Typed.Error;
        }

        if ((left.Type is PointerType || right.Type is PointerType) && PointerOperation(b, left, right) is { } pointer)
        {
            return pointer; // R10, R14
        }

        if ((left.Type is VectorType || right.Type is VectorType) && cls != OperatorClass.Logical)
        {
            // R18: C# gives a vector operators on its lanes, which wrap where Kurz's `+` checks (T5); no rule says which Kurz takes
            NotSupported(b.Line, $"`{Operator(b)}` on {Types.A(left.Type is VectorType ? left.Type : right.Type)}, as C# has it, which the compiler does not build (R18)");
            return cls == OperatorClass.Comparison ? new Typed(Types.Bool) : Typed.Error;
        }

        return b.Compound && Types.IsNarrow(left.Type) ? InTarget(b, cls, left, right) : Operation(b, cls, left, right);
    }

    /// <summary>
    /// M12: the value of <c>b += 10</c> on a target narrower than <c>int</c>, which has the target's type where T28 gives <c>int</c>: the right side
    /// has to widen into it, or be a constant it holds, but for the count of a shift.
    /// </summary>
    private Typed InTarget(BinaryExpression b, OperatorClass cls, Typed left, Typed right)
    {
        if (cls != OperatorClass.Shift && Types.IsInteger(right.Type) && !Types.Assignable(right.Type, left.Type)
            && !(right.Constant is IntegerConstant { Value: var value } && Types.Range((PrimitiveType)left.Type) is var (min, max) && value >= min && value <= max))
        {
            ReportMismatch(right.Type, left.Type, b.Right.Line, $"{Types.A(right.Type)} where {Types.A(left.Type)} is required");
            return Typed.Error;
        }

        var sum = Operation(b, cls, left, right);
        return Types.IsInteger(sum.Type) ? new Typed(left.Type) : sum; // `b += 1.5` gives a `double`, which the target does not take (T7)
    }
    /// <summary>The type of an operator on two operands that are neither nullable nor secret nor a vector, and the fold of two constants.</summary>
    private Typed Operation(BinaryExpression b, OperatorClass cls, Typed left, Typed right)
    {
        var op = Operator(b);
        switch (cls)
        {
            case OperatorClass.Arithmetic:
                return Arithmetic(b, left, right);
            case OperatorClass.Wrapping:
                {
                    if (!Types.IsInteger(left.Type) || !Types.IsInteger(right.Type))
                    {
                        Report(ErrorIds.TypeMismatch, b.Line, $"`{op}` takes integer operands, not `{left.Type}` and `{right.Type}` (T12)");
                        return Typed.Error;
                    }

                    var common = Types.CommonWrapping((PrimitiveType)left.Type, (PrimitiveType)right.Type);
                    if (common is null)
                    {
                        Report(ErrorIds.SignMix, b.Line, $"`{op}` between {Types.A(left.Type)} and {Types.A(right.Type)} mixes the signedness (T9, T28)");
                        return Typed.Error;
                    }

                    common = ConstantType(common, b, left, right); // L17: two literals of one type wrap in that type, `byte b = 200 +% 100` is 44
                    if (left.Constant is IntegerConstant l && right.Constant is IntegerConstant r)
                    {
                        var raw = b.Operator switch
                        {
                            TokenKind.PlusPercent => l.Value + r.Value,
                            TokenKind.MinusPercent => l.Value - r.Value,
                            _ => l.Value * r.Value,
                        };
                        return new Typed(common, new IntegerConstant(Wrap(raw, common)));
                    }

                    return new Typed(common);
                }

            case OperatorClass.Comparison:
                return Comparison(b, left, right);
            case OperatorClass.Logical:
                {
                    if (left.Type is not PrimitiveType { Kind: Primitive.Bool } || right.Type is not PrimitiveType { Kind: Primitive.Bool })
                    {
                        Report(ErrorIds.TypeMismatch, b.Line, $"`{op}` takes two `bool`s, not `{left.Type}` and `{right.Type}` (T18)");
                        return new Typed(Types.Bool);
                    }

                    if (left.Constant is BoolConstant l && right.Constant is BoolConstant r)
                    {
                        return new Typed(Types.Bool, new BoolConstant(b.Operator == TokenKind.AmpersandAmpersand ? l.Value && r.Value : l.Value || r.Value));
                    }

                    return new Typed(Types.Bool);
                }

            case OperatorClass.Bits:
                {
                    if (left.Type is FlagsType flags && Types.Same(left.Type, right.Type))
                    {
                        // D17: `|` holds the names of both sets, `&` the names they share, `^` the names one of them holds, as C# combines a
                        // `[Flags]` enum's values
                        if (left.Constant is FlagsConstant ls && right.Constant is FlagsConstant rs)
                        {
                            return new Typed(flags, new FlagsConstant(b.Operator switch
                            {
                                TokenKind.Ampersand => ls.Bits & rs.Bits,
                                TokenKind.Bar => ls.Bits | rs.Bits,
                                _ => ls.Bits ^ rs.Bits,
                            }));
                        }

                        return new Typed(flags);
                    }

                    if (!Types.IsInteger(left.Type) || !Types.IsInteger(right.Type))
                    {
                        Report(ErrorIds.TypeMismatch, b.Line, $"`{op}` works on the bits of integers, not on `{left.Type}` and `{right.Type}` (T22)");
                        return Typed.Error;
                    }

                    var common = Types.CommonInteger((PrimitiveType)left.Type, (PrimitiveType)right.Type);
                    if (common is null)
                    {
                        Report(ErrorIds.SignMix, b.Line, $"`{op}` between {Types.A(left.Type)} and {Types.A(right.Type)} mixes the signedness (T9)");
                        return Typed.Error;
                    }

                    common = ConstantType(common, b, left, right);
                    if (left.Constant is IntegerConstant l && right.Constant is IntegerConstant r)
                    {
                        var value = b.Operator switch
                        {
                            TokenKind.Ampersand => l.Value & r.Value,
                            TokenKind.Bar => l.Value | r.Value,
                            _ => l.Value ^ r.Value,
                        };
                        return new Typed(common, new IntegerConstant(value));
                    }

                    return new Typed(common);
                }

            case OperatorClass.Shift:
                {
                    if (!Types.IsInteger(left.Type) || !Types.IsInteger(right.Type))
                    {
                        Report(ErrorIds.TypeMismatch, b.Line, $"`{op}` shifts the bits of an integer by an integer count, not `{left.Type}` by `{right.Type}` (T22)");
                        return Typed.Error;
                    }

                    // T22, T28: a narrow left operand is promoted to `int`, so its width is 32 and the count is taken modulo 32; two operands
                    // made of literals fold in the type they take (L17). A shift is not arithmetic in the sense of T4 to T6: the bits that
                    // leave the type are dropped at every width, and no fold of one is `constant-overflow`
                    var type = IsLiteralOnly(b.Left) && IsLiteralOnly(b.Right) ? (PrimitiveType)left.Type : Types.IsNarrow(left.Type) ? Types.Int : (PrimitiveType)left.Type;
                    if (left.Constant is IntegerConstant l && right.Constant is IntegerConstant r)
                    {
                        var width = Types.IsNarrow(type) ? 32 : Types.Width(type);
                        var count = (int)(((r.Value % width) + width) % width);
                        var value = b.Operator == TokenKind.LessLess ? Wrap(l.Value << count, type) : l.Value >> count;
                        return new Typed(type, new IntegerConstant(value));
                    }

                    return new Typed(type);
                }

            default:
                throw new InvalidOperationException(cls.ToString());
        }
    }

    /// <summary>T18, T28, T9, T23, T13, T29: the type of <c>+ - * / %</c> on two operands, and the fold of two constants (T6, T25).</summary>
    private Typed Arithmetic(BinaryExpression b, Typed left, Typed right)
    {
        var op = Operator(b);
        PrimitiveType? type = null;
        if (Types.IsNumber(left.Type) && Types.IsNumber(right.Type))
        {
            var l = (PrimitiveType)left.Type;
            var r = (PrimitiveType)right.Type;
            if (Types.IsInteger(l) && Types.IsInteger(r))
            {
                type = Types.CommonInteger(l, r);
                if (type is null)
                {
                    Report(ErrorIds.SignMix, b.Line, $"`{op}` between {Types.A(l)} and {Types.A(r)} mixes the signedness (T9)");
                    return Typed.Error;
                }
            }
            else if (Types.IsDecimal(l) || Types.IsDecimal(r))
            {
                if (Types.IsFloating(l) || Types.IsFloating(r))
                {
                    Report(ErrorIds.TypeMismatch, b.Line, $"`{op}` takes no `decimal` beside {Types.A((Types.IsFloating(l) ? l : r))} (T18, T23)");
                    return Typed.Error;
                }

                type = Types.Decimal;
            }
            else
            {
                type = l.Kind == Primitive.Double || r.Kind == Primitive.Double ? Types.Double : Types.Float;
            }
        }
        else if (Types.IsTime(left.Type) && Types.IsTime(right.Type))
        {
            type = TimeArithmetic(b.Operator, (PrimitiveType)left.Type, (PrimitiveType)right.Type);
        }

        if (type is null)
        {
            Add(Diagnostic.Error(ErrorIds.TypeMismatch, b.Line, $"`{op}` takes no `{left.Type}` and `{right.Type}` (T18, {(Types.IsInstant(left.Type) || Types.IsInstant(right.Type) ? "T36" : "T13")})")
                with { OwnHelp = b.Operator == TokenKind.Slash && Types.IsDuration(left.Type) && Types.IsDuration(right.Type) ? DurationHelp(left.Type, right.Type) : JoinHelp(b, left) }); // T39
            return Typed.Error;
        }

        type = ConstantType(type, b, left, right);
        if (right.Constant is IntegerConstant { Value.IsZero: true } or DecimalConstant { Value: 0m } && b.Operator is TokenKind.Slash or TokenKind.Percent && (Types.IsInteger(type) || Types.IsDecimal(type)))
        {
            Report(ErrorIds.ConstantDivideByZero, b.Line, $"`{op}` by a constant zero can never succeed (T25)");
            return Typed.Error;
        }

        if (left.Constant is null || right.Constant is null)
        {
            return new Typed(type);
        }

        switch (left.Constant, right.Constant)
        {
            case (IntegerConstant l, IntegerConstant r):
                {
                    var value = b.Operator switch
                    {
                        TokenKind.Plus => l.Value + r.Value,
                        TokenKind.Minus => l.Value - r.Value,
                        TokenKind.Star => l.Value * r.Value,
                        TokenKind.Slash => BigInteger.Divide(l.Value, r.Value),
                        _ => BigInteger.Remainder(l.Value, r.Value),
                    };
                    return Fold(type, b.Line, new IntegerConstant(value));
                }

            case (RealConstant l, RealConstant r):
                {
                    var value = b.Operator switch
                    {
                        TokenKind.Plus => l.Value + r.Value,
                        TokenKind.Minus => l.Value - r.Value,
                        TokenKind.Star => l.Value * r.Value,
                        TokenKind.Slash => l.Value / r.Value,
                        _ => Math.IEEERemainder(l.Value, r.Value) is var rem && double.IsNaN(rem) ? rem : l.Value % r.Value,
                    };
                    return new Typed(type, new RealConstant(type.Kind == Primitive.Float ? (float)value : value));
                }

            case (DecimalConstant l, DecimalConstant r):
                try
                {
                    var value = b.Operator switch
                    {
                        TokenKind.Plus => l.Value + r.Value,
                        TokenKind.Minus => l.Value - r.Value,
                        TokenKind.Star => l.Value * r.Value,
                        TokenKind.Slash => l.Value / r.Value,
                        _ => Remainder(l.Value, r.Value),
                    };

                    // a zero these compute has no sign, where System.Decimal can set it
                    return new Typed(type, new DecimalConstant(value == 0m && decimal.IsNegative(value) ? decimal.Negate(value) : value));
                }
                catch (OverflowException)
                {
                    Report(ErrorIds.ConstantOverflow, b.Line, $"the result of `{op}` leaves the range of `decimal` (T6)");
                    return Typed.Error;
                }

            default:
                return new Typed(type); // a mixed pair after a reach that left one side its own type: typed, not folded
        }
    }

    /// <summary> <c>%</c> on two <c>decimal</c>s (T30): the exact remainder at the larger scale, with the dividend's sign, which
    /// always fits; System.Decimal raises <c>OverflowException</c> for some that fit, <c>4294967295m %
    /// 0.9999999999999999999999999999m</c> among them, and those are computed here.
    /// </summary>
    private static decimal Remainder(decimal a, decimal b)
    {
        try
        {
            return a % b;
        }
        catch (OverflowException)
        {
            static BigInteger Magnitude(decimal d)
            {
                var bits = decimal.GetBits(d);
                return (new BigInteger((uint)bits[2]) << 64) | (new BigInteger((uint)bits[1]) << 32) | (uint)bits[0];
            }

            var scale = Math.Max(a.Scale, b.Scale);
            var r = BigInteger.Remainder(Magnitude(a) * BigInteger.Pow(10, scale - a.Scale), Magnitude(b) * BigInteger.Pow(10, scale - b.Scale));
            var mask = new BigInteger(uint.MaxValue);
            return new decimal((int)(uint)(r & mask), (int)(uint)((r >> 32) & mask), (int)(uint)(r >> 64), decimal.IsNegative(a), (byte)scale);
        }
    }

    /// <summary>L17: an expression made of literals is folded in the type its literals take, without T28's promotion, which is for the operands of a run-time operation; a conversion or another constant that is no literal is promoted (T28).</summary>
    private static PrimitiveType ConstantType(PrimitiveType promoted, BinaryExpression b, Typed left, Typed right) =>
        IsLiteralOnly(b.Left) && IsLiteralOnly(b.Right) && left.Constant is IntegerConstant && right.Constant is IntegerConstant && Types.IsInteger(left.Type) && Types.Same(left.Type, right.Type) ? (PrimitiveType)left.Type : promoted;

    /// <summary>C8 judges <c>reversed-range</c> on ends that are expressions made only of literals; a named constant or a call is left to the run time (<c>reversed-range-at-run-time</c>).</summary>
    private static bool IsLiteralEnd(Expression e) => IsLiteralOnly(e);

    private static PrimitiveType? TimeArithmetic(TokenKind op, PrimitiveType l, PrimitiveType r)
    {
        var wide = Types.IsWideTime(l) || Types.IsWideTime(r);
        var (ld, rd) = (Types.IsDuration(l), Types.IsDuration(r));
        if (Types.IsInstant(l) || Types.IsInstant(r))
        {
            // T36: two readings give their signed difference, and a reading and a narrow duration a reading; a reading has no wide variant
            return (op, Types.IsInstant(l), Types.IsInstant(r)) switch
            {
                (TokenKind.Minus, true, true) => Types.Duration,
                (TokenKind.Plus or TokenKind.Minus, true, false) when rd && !wide => Types.Instant,
                (TokenKind.Plus, false, true) when ld && !wide => Types.Instant,
                _ => null,
            };
        }

        return (op, ld, rd) switch
        {
            (TokenKind.Plus, true, true) or (TokenKind.Minus, true, true) => wide ? Types.LongDuration : Types.Duration,
            (TokenKind.Plus, false, true) or (TokenKind.Plus, true, false) or (TokenKind.Minus, false, true) => wide ? Types.LongTimestamp : Types.Timestamp,
            (TokenKind.Minus, false, false) => wide ? Types.LongDuration : Types.Duration,
            _ => null,
        };
    }

    /// <summary>An integer or time constant in its type: <c>constant-overflow</c> when it leaves the range (T6).</summary>
    private Typed Fold(PrimitiveType type, int line, Constant? constant)
    {
        if (constant is IntegerConstant c && (Types.IsInteger(type) || Types.IsTime(type)) && !Types.Fits(c.Value, type))
        {
            Report(ErrorIds.ConstantOverflow, line, $"the result leaves the range of `{type}` (T6)");
            return Typed.Error;
        }

        return new Typed(type, constant);
    }

    private static BigInteger Wrap(BigInteger value, PrimitiveType type)
    {
        var width = Types.Width(type);
        var modulus = BigInteger.One << width;
        var wrapped = ((value % modulus) + modulus) % modulus;
        if (Types.IsSigned(type) && wrapped >= (modulus >> 1))
        {
            wrapped -= modulus;
        }

        return wrapped;
    }

    private Typed Comparison(BinaryExpression b, Typed left, Typed right)
    {
        var op = Operator(b.Operator);
        var equality = b.Operator is TokenKind.EqualEqual or TokenKind.NotEqual;
        var ok = false;
        if (Types.IsNumber(left.Type) && Types.IsNumber(right.Type))
        {
            var l = (PrimitiveType)left.Type;
            var r = (PrimitiveType)right.Type;
            if (Types.IsInteger(l) && Types.IsInteger(r))
            {
                if (Types.CommonInteger(l, r) is null)
                {
                    Report(ErrorIds.SignMix, b.Line, $"`{op}` between {Types.A(l)} and {Types.A(r)} mixes the signedness (T9)");
                    return new Typed(Types.Bool);
                }

                ok = true;
            }
            else
            {
                ok = !((Types.IsDecimal(l) && Types.IsFloating(r)) || (Types.IsFloating(l) && Types.IsDecimal(r)));
            }
        }
        else if (Types.IsTime(left.Type) && Types.IsTime(right.Type))
        {
            ok = Types.IsDuration(left.Type) == Types.IsDuration(right.Type) && Types.IsInstant(left.Type) == Types.IsInstant(right.Type); // T36: a reading beside a reading alone
        }
        else if (left.Type is PrimitiveType { Kind: Primitive.Char } && right.Type is PrimitiveType { Kind: Primitive.Char })
        {
            ok = true;
        }
        else if (left.Type is EnumType e && Types.Same(left.Type, right.Type))
        {
            // D12: equal when the same value; D18: in order by their numbers, as C# orders them (section 4), and an enum that numbers none
            // has no order (D20, section 4, an assumption there)
            if (!equality && !e.Symbol.Numbered && !e.Symbol.Refused)
            {
                Report(ErrorIds.EnumNumber, b.Line, $"`{op}` orders values by their numbers, and `{e}` numbers none of its values (D18, D20)");
                return new Typed(Types.Bool);
            }

            ok = true;
        }
        else if (!equality && left.Type is PrimitiveType { Kind: Primitive.String } && right.Type is PrimitiveType { Kind: Primitive.String })
        {
            ok = true; // T32: two strings in the order of their code points
        }
        else if (!equality && Types.IsUuid(left.Type) && Types.IsUuid(right.Type))
        {
            ok = true; // H12: two ids in the order of their 16 bytes
        }
        else if (equality && (left.Type is ActorType || right.Type is ActorType))
        {
            if (!Types.Same(left.Type, right.Type))
            {
                Report(ErrorIds.TypeMismatch, b.Line, $"`{op}` takes no `{left.Type}` and `{right.Type}`: it compares two references to actors of one type (T18, U2)");
                return new Typed(Types.Bool);
            }

            ok = true; // U2: by the actor each names, as Erlang compares two pids
        }
        else if (equality && left.Type is FlagsType && Types.Same(left.Type, right.Type))
        {
            ok = true; // D13: two sets of one flags type are equal when they hold the same names, and have no order (section 4)
        }
        else if (equality)
        {
            ok = (left.Type is PrimitiveType { Kind: Primitive.String or Primitive.Bool } && Types.Same(left.Type, right.Type))
                || (left.Type is DataType && right.Type is DataType && (Types.Assignable(left.Type, right.Type) || Types.Assignable(right.Type, left.Type)))
                || (left.Type is ListType && Types.Same(left.Type, right.Type))
                || (left.Type is TextBuilderType && right.Type is TextBuilderType) // X15: two builders by their text
                || (left.Type is ClassType or InterfaceType && right.Type is ClassType or InterfaceType && (Types.Assignable(left.Type, right.Type) || Types.Assignable(right.Type, left.Type)))
                || (left.Type is UnionType lu && right.Type is UnionType ru
                    && (lu.Named is null && ru.Named is null ? Types.Assignable(left.Type, right.Type) || Types.Assignable(right.Type, left.Type) : Types.Same(left.Type, right.Type)));
            var refused = !ok ? null : left.Type switch
            {
                // M9: two lists compare by their counts and their items (section 4); D3: a data value that holds a map or a function value,
                // at any depth, compares by no field (section 4)
                ListType list => ItemEquality(list.Element) is { } item ? item with { Why = $"its items: {item.Why}" } : null,
                ClassType or InterfaceType => HeldEquality(Types.Assignable(left.Type, right.Type) ? right.Type : left.Type, new(), []), // K13: the two as the base, whose derived classes it reads, or as the interface, whose implementers it reads
                DataType => HeldEquality(left.Type, new(), []) ?? HeldEquality(right.Type, new(), []),
                // two values of a union, as the union the other side goes to: by the case, then by the value (section 4); a union
                // beside a value of one of its cases is no such pair, as Rust refuses `Some(5) == 5` (section 4)
                _ => ItemEquality(Types.Assignable(left.Type, right.Type) ? right.Type : left.Type),
            };
            switch (refused)
            {
                case (true, var why):
                    // K4: a class compares each field as its type does, K5: a clause each field it names
                    var rules = left.Type is ClassType c ? (c.Symbol.EqualBy.Count > 0 ? "T18, K5, D3, M9" : "T18, K4, D3, M9") : "T18, D3, M9";
                    Report(ErrorIds.TypeMismatch, b.Line, $"`{op}` takes no `{left.Type}` and `{right.Type}`: {why} ({rules})");
                    return new Typed(Types.Bool);
                case (false, var why):
                    NotSupported(b.Line, $"`{op}` on {Types.A(left.Type)}: {why} (D3, M9)");
                    return new Typed(Types.Bool);
            }

            if (ok && ComparesByClause(left.Type, new HashSet<object>(ReferenceEqualityComparer.Instance)))
            {
                EndChangeableNarrowing(); // N9: `==` on instances of a class that names its fields is a call (K5)
            }
        }

        if (!ok)
        {
            Report(ErrorIds.TypeMismatch, b.Line, $"`{op}` takes no `{left.Type}` and `{right.Type}` (T18, {(Types.IsInstant(left.Type) || Types.IsInstant(right.Type) ? "T36" : left.Type is FlagsType || right.Type is FlagsType ? "D13" : "D3")})");
            return new Typed(Types.Bool);
        }

        var result = (left.Constant, right.Constant) switch
        {
            (IntegerConstant l, IntegerConstant r) => Compare(b.Operator, l.Value.CompareTo(r.Value), true),
            (RealConstant l, RealConstant r) => double.IsNaN(l.Value) || double.IsNaN(r.Value) ? b.Operator == TokenKind.NotEqual : Compare(b.Operator, l.Value.CompareTo(r.Value), true),
            (DecimalConstant l, DecimalConstant r) => Compare(b.Operator, l.Value.CompareTo(r.Value), true),
            (CharConstant l, CharConstant r) => Compare(b.Operator, l.Value.CompareTo(r.Value), true),
            // T32: by their code points, the order of their UTF-8 bytes, where C#'s ordinal order of UTF-16 units puts U+FFFF after U+1F600
            (StringConstant l, StringConstant r) => Compare(b.Operator, System.Text.Encoding.UTF8.GetBytes(l.Value).AsSpan().SequenceCompareTo(System.Text.Encoding.UTF8.GetBytes(r.Value)), true),
            (BoolConstant l, BoolConstant r) => Compare(b.Operator, l.Value.CompareTo(r.Value), true),
            (EnumConstant l, EnumConstant r) when left.Type is EnumType { Symbol: { Numbered: true } numbered } =>
                Compare(b.Operator, numbered.Numbers[l.Index].CompareTo(numbered.Numbers[r.Index]), true),
            (EnumConstant l, EnumConstant r) when equality => Compare(b.Operator, l.Index.CompareTo(r.Index), true),
            _ => (bool?)null,
        };
        return new Typed(Types.Bool, result is null ? null : new BoolConstant(result.Value));
    }

    /// <summary>
    /// N9 with K5: whether <c>==</c> on two values of the type compares instances of a class that names its fields, which N9 counts
    /// among the calls: the instances themselves, or instances the values hold where they compare by their fields or their items. A
    /// data type met again is read through the arguments its fields hold (<see cref="HeldArguments"/>), so that the inner
    /// <c>Pair&lt;K&gt;</c> of a <c>Pair&lt;Pair&lt;K&gt;&gt;</c> is read with its own argument, and the walk of a type that holds itself
    /// with other arguments ends.
    /// </summary>
    private bool ComparesByClause(KurzType type, HashSet<object> seen) => type switch
    {
        ClassType c => seen.Add(c.Symbol)
            && (c.Symbol.EqualBy.Count > 0 || c.Symbol.FieldsThatCount.Any(f => ComparesByClause(f.Type, seen))
                || classDeclared.Where(x => ReferenceEquals(x.Base, c.Symbol)).Any(x => ComparesByClause(new ClassType(x), seen))),
        InterfaceType face => classDeclared.Where(x => x.Interfaces.Contains(face.Symbol)).Any(x => ComparesByClause(new ClassType(x), seen)),
        ListType l => ComparesByClause(l.Element, seen),
        UnionType { Named: { } n } when !seen.Add(n) => false, // D22: one that holds itself through a list ends
        UnionType u => u.Cases.Any(x => ComparesByClause(x, seen)),
        DataType d when seen.Contains(d.Symbol) => HeldArguments(d).Any(a => ComparesByClause(a, seen)),
        DataType d => seen.Add(d.Symbol)
            && (d.Symbol.Fields.Any(f => ComparesByClause(SubstituteData(d, f.Type), seen))
                || DerivedFrom(d.Symbol).Any(x => ComparesByClause(x, seen))),
        _ => false,
    };

    private static bool? Compare(TokenKind op, int comparison, bool known) => !known ? null : op switch
    {
        TokenKind.EqualEqual => comparison == 0,
        TokenKind.NotEqual => comparison != 0,
        TokenKind.Less => comparison < 0,
        TokenKind.LessEqual => comparison <= 0,
        TokenKind.Greater => comparison > 0,
        _ => comparison >= 0,
    };

    /// <summary>C8: the type of a range's numbers, and <c>reversed-range</c> for ends in the wrong order where both are expressions made only of literals, as the rule says.</summary>
    private KurzType CheckRange(RangeExpression r)
    {
        if (r is not { Start: { } from, End: { } to })
        {
            return CheckOpenRange(r);
        }

        var outside = place;
        Enter(r); // the ends are parts of the range, that of a loop's head too (Q1)
        var (start, end) = Operands(from, to, null, OperatorClass.Arithmetic);
        place = outside;
        if (start.IsError || end.IsError)
        {
            return Types.Error;
        }

        if (RefusesSecret(start, r.Line, "as an end of a range") || RefusesSecret(end, r.Line, "as an end of a range"))
        {
            return Types.Error; // H8
        }

        if (!Types.IsInteger(start.Type) || !Types.IsInteger(end.Type))
        {
            Report(ErrorIds.TypeMismatch, r.Line, $"the ends of a range are integers, not `{start.Type}` and `{end.Type}` (C8)");
            return Types.Error;
        }

        var type = Types.CommonInteger((PrimitiveType)start.Type, (PrimitiveType)end.Type);
        if (type is null)
        {
            Report(ErrorIds.SignMix, r.Line, $"the ends of a range, {Types.A(start.Type)} and {Types.A(end.Type)}, mix the signedness (C8, T9)");
            return Types.Error;
        }

        if (IsLiteralEnd(from) && IsLiteralEnd(to) && start.Constant is IntegerConstant s && end.Constant is IntegerConstant e && e.Value < s.Value)
        {
            Report(ErrorIds.ReversedRange, r.Line, $"the range ends at {e.Value}, below its start {s.Value} (C8)");
        }

        return type;
    }

    /// <summary>M9: the type of the one end that a part <c>xs[a..]</c>, <c>xs[..&lt;b]</c> or <c>xs[..b]</c> writes, an integer as both ends of a range are (C8).</summary>
    private KurzType CheckOpenRange(RangeExpression r)
    {
        var end = CheckExpression((r.Start ?? r.End)!, Types.Int);
        if (end.IsError || Unchecked(end, r.Line, "used as an end of a range") || RefusesSecret(end, r.Line, "as an end of a range"))
        {
            return Types.Error; // N2, H8
        }

        if (Types.IsInteger(end.Type))
        {
            return end.Type;
        }

        Report(ErrorIds.TypeMismatch, r.Line, $"an end of a range is an integer, not {Types.A(end.Type)} (C8)");
        return Types.Error;
    }

    // ---- lambdas and with --------------------------------------------------------------------------

    /// <summary>
    /// F7, F11, F15: a lambda under the function type expected of it, or with its own type where its parameters are typed, or are
    /// <paramref name="given"/>, the types a call passes them, whose result the lambda's body gives (X8's <c>SortBy</c>), where a call infers
    /// its type arguments from it into <paramref name="results"/>, which gives the lambda no type here (T27); the block of
    /// <paramref name="attempt"/> where it is one (U46), which holds each variable it <paramref name="takes"/> with <c>move</c> as a region
    /// of its own (U47 with Z5), and the field <paramref name="lent"/> to it as a <c>mut</c> parameter (U71).
    /// </summary>
    private Typed CheckLambda(LambdaExpression l, FunctionType? expected, bool atUnreadType = false, IReadOnlyList<KurzType>? given = null, AttemptExpression? attempt = null, IReadOnlyList<(VariableSymbol Variable, Argument Argument)>? takes = null, BodyResults? results = null, VariableSymbol? lent = null)
    {
        var text = TakeText(l) as FunctionType; // T19, T33 (issue K1095)
        writtenLambdas.Remove(l);
        var gave = pickReads; // F13: this lambda's, and no lambda's inside it
        pickReads = null;
        // after an error on the parameters the body is still read, with them error-typed, so that its own defects and the variables it reads count (E1)
        var parameterTypes = new List<KurzType>();
        var failed = false;
        if (expected is not null && expected.Parameters.Count != l.Parameters.Count)
        {
            Report(ErrorIds.TypeMismatch, l.Line, $"the lambda takes {l.Parameters.Count} parameters where `{expected}` takes {expected.Parameters.Count} (F11)");
            failed = true;
            expected = null;
        }

        if (expected is not null || given is not null)
        {
            foreach (var (p, type) in l.Parameters.Zip(expected?.Parameters ?? given!))
            {
                if (p.Type is null)
                {
                    parameterTypes.Add(type);
                    continue;
                }

                var written = Resolve(p.Type);
                if (!Types.IsError(written) && !Types.Same(written, type))
                {
                    Report(ErrorIds.TypeMismatch, p.Line, $"the parameter `{p.Name}` is {Types.A(written)} where {(expected is null ? "the call" : $"`{expected}`")} passes {Types.A(type)} (F11)");
                    written = Types.Error; // and the lambda with it, so that the call reports nothing more about it (E1)
                }

                parameterTypes.Add(written);
            }
        }
        else
        {
            if (!failed && !atUnreadType && l.Parameters.Any(p => p.Type is null))
            {
                Report(ErrorIds.CannotInfer, l.Line, "the parameters of the lambda have no type, and nothing around it gives one (F7, T27)");
                failed = true;
            }

            parameterTypes.AddRange(l.Parameters.Select(p => failed || p.Type is null ? Types.Error : Resolve(p.Type)));
        }

        // U12: a parameter whose type is not written takes `move` from the function type the lambda is given for, one whose type is
        // written takes the word it is written with, and one written `move` where that type has none is `type-mismatch` (section 6)
        var moves = l.Parameters.Select((p, i) => p.Move || (p.Type is null && ((expected ?? results?.Function)?.MovesAt(i) ?? false))).ToList();
        foreach (var (p, i) in l.Parameters.Select((p, i) => (p, i)).Where(x => x.p.Move && expected is not null && !expected.MovesAt(x.i)))
        {
            Report(ErrorIds.TypeMismatch, p.Line, $"the parameter `{p.Name}` is written `move` where `{expected}` passes it without the word (U12, F11)");
            failed = true;
        }

        LambdaReadings++;
        var ran = (callsRun, codeRun);
        var outer = frame;
        frame = new Frame
        {
            IsLambda = true,
            Outer = outer,
            CapturedScope = outer.Scope,
            ReturnType = expected?.Result,
            AtUnreadType = atUnreadType,
            ResultText = text?.Result,
            Line = l.Line,
            TypeParameters = outer.TypeParameters,
            Reserved = outer.Reserved,
            Known = Unchangeable(outer.Known), // N3 with F15: the lambda takes the values its variables have where it is made, and what was known of them; N9: not of a path a call can change before the lambda runs
            Moves = MoveState.Empty.With(moved: outer.Moves.Moved, tags: TakenRegions(takes)), // U12: what was moved where it is made; what it captures is outside its body, but what an `attempt`'s block takes with `move` (U47)
            Attempt = attempt,
            Results = results,
            Gave = gave,
            Takes = takes is null ? null : new HashSet<VariableSymbol>(takes.Select(t => t.Variable), ReferenceEqualityComparer.Instance),
        };
        var parameters = new List<VariableSymbol>();
        foreach (var (p, type, move) in l.Parameters.Zip(parameterTypes, moves))
        {
            parameters.Add(DeclareParameter(p.Name, type, p.Mut, p.Line, p, move));
            ViewLocal(p.Name, p.Type, null); // T19, T33: a parameter written with a type parameter of the copy's function
        }

        if (lent is not null)
        {
            frame.Scope.Variables[lent.Name] = lent; // U71: over the field's name, which means the same value
        }

        ViewLambdaParameters(l, text); // T19, T33

        // O7: the body is code of its own, which can run after the arm of `else` that makes it, so a bare `throw` there is
        // `throw-needs-value` (section 5, assumed there)
        var wasInElseArm = inElseArm;
        inElseArm = false;
        KurzType result;
        if (l.ExpressionBody is not null)
        {
            GiveText(l.ExpressionBody, text?.Result);
            if (results is not null)
            {
                Gives(l.ExpressionBody, results);
                result = Types.Error;
            }
            else if (expected is null)
            {
                // the body gives the result, which is `void` where it gives nothing; a `null` where the type was the error, which was reported, has none (E1)
                var body = atUnreadType && Unwrap(l.ExpressionBody) is NullLiteral ? Typed.Error : CheckExpression(l.ExpressionBody, null, asBody: true);
                result = body.Type;
                Gave(l.ExpressionBody, result, result);
            }
            else
            {
                result = expected.Result;
                if (Types.IsVoid(result))
                {
                    // F11 types the lambda by its parameter, whose result is `void`: a value standing as its body is text no rule gives a
                    // meaning, E4's `syntax`, as for the expression body of a `void` function (F2, F4; the reading in compiler/README.md)
                    var body = CheckExpression(l.ExpressionBody, null, asBody: true);
                    if (!Types.IsVoid(body.Type) && !body.IsError && Unwrap(l.ExpressionBody) is not CallExpression and not ElseExpression)
                    {
                        Report(ErrorIds.Syntax, l.Line, "the body of a lambda with a `void` result is a call or a call with `else` (E4, F11, F4)");
                    }
                }
                else
                {
                    var body = CheckExpression(l.ExpressionBody, result, keepCases: Types.KeepsCases(result), asBody: SuccessIsVoid(result));
                    Collect(l.ExpressionBody);
                    if (Types.IsVoid(body.Type))
                    {
                        // O10: under a result whose first case is `void`, `void | IoError`, a call with a `void` success is the body its block
                        // form `() => { print(x) }` already is, and the lambda gives that case; the refusal elsewhere names that rule
                        if (!SuccessIsVoid(result))
                        {
                            Report(ErrorIds.TypeMismatch, l.Line, $"the lambda's result is `void` where `{expected}` requires {Types.A(result)}; a `void` call fits only where the first case is `void` (F11, O10, T1)");
                        }
                    }
                    else if (!body.IsError && !Types.IsError(result) && !Types.Assignable(body.Type, result))
                    {
                        ReportMismatch(body.Type, result, l.Line, $"the lambda's result is {Types.A(body.Type)} where `{expected}` requires {Types.A(result)}", "F11");
                    }
                    else
                    {
                        Gave(l.ExpressionBody, body.Type, result);
                    }
                }
            }
        }
        else
        {
            var flow = CheckBlock(l.BlockBody!);
            result = results is not null ? Types.Error : frame.ReturnType ?? Types.Void;
            if (flow == Flow.Completes && !SuccessIsVoid(result) && !Types.IsError(result))
            {
                Report(ErrorIds.MissingReturn, l.Line, "the end of the lambda can be reached without a `return` (F3, F7)");
            }
        }

        inElseArm = wasInElseArm;
        ReportUnused(frame.Scope);
        var lambda = frame;
        frame = outer;
        if (attempt is null)
        {
            (callsRun, codeRun) = ran; // N9: a lambda that is made runs none of its calls: the call that calls it counts itself; an `attempt` runs its body here
        }

        if (failed || parameterTypes.Any(Types.IsError) || Types.IsError(result))
        {
            return Typed.Error;
        }

        if (expected is null)
        {
            result = One(lambda.Texts) is TypeParameterType ? Types.Result(result, []) : Types.Listed(result); // O1, issue 76: in a copy, a body of the type `V` gives all of it
        }

        var lambdaType = new FunctionType(parameterTypes, result, moves.Contains(true) ? moves : null, expected?.Pure ?? false); // F19: the word comes from the place the lambda stands at
        RecordWritten(l, parameters, lambda.Texts, lambdaType); // T19, T33 (issue K1095)
        foreach (var captured in lambda.Captures.Where(v => lambda.Takes?.Contains(v) != true)) // but what an `attempt` takes with `move`, which `HeldElsewhere` judges
        {
            NamedAgain(captured, null);
        }

        model.RecordLambda(l, Lambda(parameters, lambda.Captures.ToList(), lambdaType, BuiltInstance(lambda)), checking); // the symbols declared here: a reader of the model never runs while the checker does
        return new Typed(lambdaType);
    }

    /// <summary>D5: a copy of a data value with fields replaced.</summary>
    private Typed CheckWith(WithExpression w)
    {
        var target = CheckExpression(w.Target, null);
        if (target.IsError)
        {
            foreach (var a in w.Assignments)
            {
                CheckExpression(a.Value, Untyped(a.Value));
            }

            return Typed.Error;
        }

        if (target.Type is not DataType d || Types.SecretOf(target.Type) is not null)
        {
            if (Types.SecretOf(target.Type) is not null || !Unchecked(target, w.Line, "copied by `with`"))
            {
                Report(ErrorIds.TypeMismatch, w.Line, $"`with` copies a data value, not {Types.A(target.Type)} (D5)");
            }

            foreach (var a in w.Assignments)
            {
                CheckExpression(a.Value, Untyped(a.Value));
            }

            return Typed.Error;
        }

        var given = new HashSet<string>(StringComparer.Ordinal);
        foreach (var a in w.Assignments)
        {
            var field = d.Symbol.Field(a.Field);
            if (field is not null && field.Body is null && !given.Add(a.Field))
            {
                // the first value would be gone without a word, as Rust (E0062) and C# (CS1912) refuse it (issue 45)
                Report(ErrorIds.ArgumentMismatch, a.Line, $"the field `{a.Field}` gets two values (D5, D11)");
                CheckExpression(a.Value, Untyped(a.Value));
                continue;
            }

            if (field is null)
            {
                Report(ErrorIds.UnknownName, a.Line, $"`{d.Symbol.Name}` has no field `{a.Field}` (D5)");
                CheckExpression(a.Value, Untyped(a.Value));
                continue;
            }

            if (field.Body is not null)
            {
                // D5, D16: `with` computes the fields of the body again from the copy's
                Report(ErrorIds.AssignImmutable, a.Line, $"`{a.Field}` is a field of the body, which its initializer gives (D16)");
                CheckExpression(a.Value, Untyped(a.Value));
                continue;
            }

            var type = SubstituteData(d, field.Type);
            GiveText(a.Value, View(w.Target, d) is DataType text ? SubstituteData(text, field.Type) : null); // T19, T33 (issue K1095)
            var value = CheckExpression(a.Value, type, keepCases: Types.KeepsCases(type)); // O4
            if (!value.IsError && !Types.IsError(type) && !Types.Assignable(value.Type, type))
            {
                ReportMismatch(value.Type, type, a.Line, $"{Types.A(value.Type)} where the field `{a.Field}` is {Types.A(type)}", "D5");
            }
        }

        if (dataTypes.Values.Any(x => Types.HasBaseOrIs(x, d.Symbol) && x.Fields.Any(f => f.Body is not null)))
        {
            CallRan(); // N9, D16: the copy computes the fields of the body again, of the type the value holds, whose initializers can call any function
        }

        return new Typed(d);
    }
}
