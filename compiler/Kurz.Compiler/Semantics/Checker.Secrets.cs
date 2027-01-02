using System.Globalization;
using System.Numerics;
using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary>
/// H8: <c>Secret&lt;T&gt;</c>, a value whose use the checker holds to what takes the same time for every value. The type is a data type of the
/// compiler (<see cref="BuiltInTypes"/>) with one field no program can name, so its copies, its release, its place in a message, in a list and
/// behind a <c>?</c> are those of any data value, and what this file adds is what a program can do with one and what it cannot.
/// </summary>
public sealed partial class Checker
{
    /// <summary>
    /// The name of the one field of <c>Secret&lt;T&gt;</c>, which is no name a program can write, so that no place that looks a field up by the
    /// name a program wrote finds it: a read after <c>?.</c>, an assignment and an argument by its name among them.
    /// </summary>
    internal const string SecretField = "the value";

    /// <summary>The type <c>Secret&lt;T&gt;</c> of a value of the type.</summary>
    private DataType SecretType(KurzType held) => new(dataTypes["Secret"], [held]);

    /// <summary>H8: whether the value is a secret, which stands where the time a program takes would follow it; reported as <c>secret-timing</c> at the line.</summary>
    private bool RefusesSecret(Typed value, int line, string where)
    {
        if (Types.SecretOf(value.Type) is null)
        {
            return false;
        }

        Report(ErrorIds.SecretTiming, line, $"{Types.A(value.Type)} {where}, whose time would follow its value: `Declassify()` gives the plain value (H8)");
        return true;
    }

    /// <summary> H8: whether a text is asked of a secret itself, a nullable one among them, reported as <c>secret-logged</c> at the line; a
    /// secret inside a larger value is written as <c>[secret]</c>.
    /// </summary>
    private bool RefusesSecretText(KurzType type, int line)
    {
        if (Types.SecretOf(Types.NonNull(type) ?? type) is null)
        {
            return false;
        }

        Report(ErrorIds.SecretLogged, line, $"{Types.A(type)} is not written: a value that holds one shows `[secret]` in its place, and `Declassify()` gives the plain value (H8)");
        return true;
    }

    /// <summary>The read of the field no program can name, which the emitter takes in place of what the program wrote.</summary>
    private MemberAccess SecretValue(Expression secret, KurzType held)
    {
        var read = new MemberAccess(secret.Line, secret, SecretField, false);
        RecordThrough(read, new Typed(held));
        return read;
    }

    /// <summary> H8: a member of a secret: the <c>Count</c> of a secret list, a plain <c>int</c>, the <c>Pointer</c> of a secret list or string
    /// in a <c>raw</c> block, a pointer to secrets, and no other, as the value's own members would be the way out that <c>Declassify()</c> is.
    /// </summary>
    private Typed SecretMember(MemberAccess m, DataType secret, KurzType held)
    {
        if (m.Member == "Count" && held is ListType)
        {
            var count = new MemberAccess(m.Line, SecretValue(m.Target, held), "Count", false);
            RecordThrough(count, new Typed(Types.Int));
            model.RecordSecretRead(m, count);
            return new Typed(Types.Int);
        }

        if (m.Member == "Pointer" && (held is ListType || Types.Same(held, Types.String)))
        {
            var element = held is ListType list ? list.Element : Types.Byte;
            RequireRaw(m.Line, "`s.Pointer`", "R15");
            var pointer = PointerTo(SecretType(element), m.Line, "`s.Pointer`");
            if (Types.IsError(pointer))
            {
                return Typed.Error;
            }

            var address = new MemberAccess(m.Line, SecretValue(m.Target, held), "Pointer", false);
            RecordThrough(address, new Typed(new PointerType(element)));
            model.RecordSecretRead(m, address);
            return new Typed(pointer);
        }

        if (m.Member == "Declassify")
        {
            Report(ErrorIds.Syntax, m.Line, "`Declassify` is a method, and no value stands here: it is called, `s.Declassify()` (H8, F11)");
            return Typed.Error;
        }

        Report(ErrorIds.UnknownName, m.Line, $"`{secret}` has no member `{m.Member}`: `Declassify()` gives the plain value (H8, V10)");
        return Typed.Error;
    }

    /// <summary>H8: an item or a part of a secret list at a plain place, a secret again.</summary>
    private Typed SecretIndex(IndexExpression i, DataType secret, KurzType held)
    {
        if (held is not ListType list)
        {
            CheckLoosely(i.Index);
            Report(ErrorIds.TypeMismatch, i.Line, $"{Types.A(secret)} is not indexed: `Declassify()` gives the plain value (M9, H8)");
            return Typed.Error;
        }

        KurzType read;
        if (i.Index is RangeExpression range)
        {
            var ends = CheckRange(range);
            RecordThrough(i.Index, new Typed(ends)); // a range has the type of its numbers (C8)
            if (Types.IsError(ends))
            {
                return Typed.Error;
            }

            read = list;
        }
        else
        {
            var index = CheckExpression(i.Index, Types.Int);
            if (index.IsError || Unchecked(index, i.Line, "used as an index"))
            {
                return Typed.Error;
            }

            if (!Types.IsInteger(index.Type))
            {
                Report(ErrorIds.TypeMismatch, i.Line, $"an index is an integer, not {Types.A(index.Type)} (M9, T2)");
                return Typed.Error;
            }

            read = Types.Read(list.Element);
        }

        var plain = new IndexExpression(i.Line, SecretValue(i.Target, held), i.Index);
        RecordThrough(plain, new Typed(read));
        model.RecordSecretRead(i, plain);
        return new Typed(SecretType(read));
    }

    /// <summary>H8: a method of a secret, <c>s.Declassify()</c>, which gives the plain value, and of a secret vector its lane operations (R18).</summary>
    private Typed CheckSecretMethod(MemberAccess m, CallExpression c, DataType secret, KurzType held)
    {
        if (m.Member != "Declassify")
        {
            if (held is VectorType vector && Intrinsics.Methods(vector, m.Member).Count > 0)
            {
                return CheckVectorMethod(vector, m, c, onSecret: true);
            }

            Report(ErrorIds.UnknownName, m.Line, $"`{secret}` has no method `{m.Member}`: `Declassify()` gives the plain value (H8, V10)");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        if (RefusesTypeArguments(c, "`Declassify`"))
        {
            return Typed.Error;
        }

        model.RecordSecretRead(c, SecretValue(m.Target, held));
        return Record(c, CallKind.SecretDeclassify, Call([new Candidate { Slots = [], Result = held, Form = $"{held} Declassify()" }], c, null, out var picked), picked);
    }

    /// <summary>
    /// H8: <c>Secret.Select(condition, a, b)</c>, <c>a</c> where the secret condition holds and <c>b</c> where it does not, computed from both, as
    /// Rust's <c>subtle</c> chooses, of two secret integers of one type or two secret <c>bool</c>s (assumed).
    /// </summary>
    private Typed CheckSecretFunction(MemberAccess m, CallExpression c)
    {
        if (m.Member != "Select")
        {
            Report(ErrorIds.UnknownName, m.Line, $"`Secret` has no function `{m.Member}`: its one function is `Secret.Select(condition, a, b)` (H8, V10)");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        if (RefusesTypeArguments(c, "`Secret.Select`"))
        {
            return Typed.Error;
        }

        var parameter = new TypeParameterSymbol("T", c.Line);
        var side = SecretType(new TypeParameterType(parameter));
        var candidate = new Candidate
        {
            Slots = [new Slot("condition", SecretType(Types.Bool), false, false, false), new Slot("a", side, false, false, true), new Slot("b", side, false, false, true)],
            TypeParameters = [parameter],
            Result = side,
            Form = "Secret<T> Select<T>(Secret<bool> condition, Secret<T> a, Secret<T> b)",
        };
        var chosen = Record(c, CallKind.SecretSelect, Call([candidate], c, null, out var picked), picked);
        if (!chosen.IsError && Types.SecretOf(chosen.Type) is { } held && !Types.IsInteger(held) && held is not PrimitiveType { Kind: Primitive.Bool })
        {
            Report(ErrorIds.TypeMismatch, c.Line, $"`Secret.Select` chooses between two integers or two `bool`s, not between two values of `{chosen.Type}` (H8)");
            return Typed.Error;
        }

        return chosen;
    }

    /// <summary>
    /// H8: an operator with a secret side, null where neither is one: <c>+%</c>, <c>-%</c>, <c>*%</c>, the bitwise operators, a shift by a plain
    /// count and a comparison, of integers alone, give a secret of what they give two plain values; every other is <c>secret-timing</c>, <c>+</c>,
    /// <c>-</c> and <c>*</c> among them, as a test build looks for an overflow and branches (T4).
    /// </summary>
    private Typed? SecretOperation(BinaryExpression b, OperatorClass cls, Typed left, Typed right)
    {
        var (l, r) = (Types.SecretOf(left.Type), Types.SecretOf(right.Type));
        if (l is null && r is null)
        {
            return null;
        }

        var secret = l is not null ? left : right;
        var under = $"under `{Operator(b)}`";
        if (cls == OperatorClass.Shift && r is not null)
        {
            RefusesSecret(right, b.Line, "as the count of a shift");
            return Typed.Error;
        }

        if (cls is not (OperatorClass.Wrapping or OperatorClass.Bits or OperatorClass.Shift or OperatorClass.Comparison))
        {
            var wrapping = b.Operator is TokenKind.Plus or TokenKind.Minus or TokenKind.Star && Types.IsInteger(l ?? left.Type) && Types.IsInteger(r ?? right.Type);
            if (wrapping)
            {
                var op = Operator(b.Operator);
                Report(ErrorIds.SecretTiming, b.Line, $"{Types.A(secret.Type)} under `{op}`, which looks for an overflow: `{op}%` wraps in the same time for every value (H8, T12)");
            }
            else
            {
                RefusesSecret(secret, b.Line, under);
            }

            return Typed.Error;
        }

        if (!Types.IsInteger(l ?? left.Type) || !Types.IsInteger(r ?? right.Type))
        {
            if (b.Operator is TokenKind.EqualEqual or TokenKind.NotEqual && (l ?? left.Type) is ListType && (r ?? right.Type) is ListType)
            {
                Report(ErrorIds.SecretTiming, b.Line, $"{Types.A(secret.Type)} {under}, whose time would follow its value: `FixedTime.Equal` compares two secret `Bytes` (H8, H4)");
            }
            else
            {
                RefusesSecret(secret, b.Line, under);
            }

            return Typed.Error;
        }

        var plain = Operation(b, cls, left with { Type = l ?? left.Type }, right with { Type = r ?? right.Type });
        return plain.IsError ? plain : new Typed(SecretType(plain.Type));
    }

    /// <summary>H8: why no <c>==</c> compares a value that holds a secret, and no map takes one in its key (assumed).</summary>
    private static (bool Mismatch, string Why)? SecretEquality(KurzType secret) =>
        (true, $"`==` on {Types.A(secret)} would take a time that follows its value, and `FixedTime.Equal` compares two secret `Bytes` (H8)");

    /// <summary>
    /// H8, T10: a conversion of a secret integer to an integer type, a secret again, where every value of the source fits: by its type, or by a
    /// constant that <c>&amp;</c> leaves the bits of or <c>&gt;&gt;</c> moves the others out by, <c>byte(word &gt;&gt; 24 &amp; 0xFFU)</c>. Any other one
    /// is <c>secret-timing</c>, since a test build looks whether the value fits, and branches (T20). Null where the source is no secret.
    /// </summary>
    private Typed? SecretConversion(PrimitiveType target, Expression argument, Typed source, int line)
    {
        if (Types.SecretOf(source.Type) is not { } held)
        {
            return null;
        }

        if (!Types.IsInteger(held) || !Types.IsInteger(target))
        {
            RefusesSecret(source, line, $"converted to {Types.A(target)}");
            return Typed.Error;
        }

        if (!Types.Assignable(held, target) && !(Most(argument, held) is { } most && Types.Fits(most, target)))
        {
            Report(ErrorIds.SecretTiming, line, $"{Types.A(source.Type)} converted to {Types.A(target)}, which looks whether it fits: `{target}(s & {BitsOfBoth(held, target)})` keeps the bits that do, in the same time for every value (H8, T20)");
            return Typed.Error;
        }

        return new Typed(SecretType(target));
    }

    /// <summary>H8: the bits that a value of each of two integer types can have, as a constant of the first: <c>0x7FFFFFFFU</c> of a <c>uint</c> and an <c>int</c>.</summary>
    private static string BitsOfBoth(KurzType held, KurzType target)
    {
        var bits = BigInteger.Min(Types.Range(held).Max, Types.Range(target).Max).ToString("X", CultureInfo.InvariantCulture).TrimStart('0');
        return $"0x{bits}{(Types.Width(held) < 32 ? "" : (Types.IsUnsigned(held) ? "U" : "") + (Types.Width(held) == 64 ? "L" : ""))}";
    }

    /// <summary>H8: the largest value of a secret that a constant bounds: of <c>s &amp; c</c>, or of <c>s &gt;&gt; n</c> of a type without a sign; null of any other.</summary>
    private BigInteger? Most(Expression e, KurzType held)
    {
        if (Unwrap(e) is not BinaryExpression b)
        {
            return null;
        }

        var constant = model.TypeOf(b.Right).Constant as IntegerConstant ?? (b.Operator == TokenKind.Ampersand ? model.TypeOf(b.Left).Constant as IntegerConstant : null);
        return b.Operator switch
        {
            TokenKind.Ampersand when constant is { Value.Sign: >= 0 } => constant.Value,
            TokenKind.GreaterGreater when constant is { Value: var places } && places >= 0 && places < Types.Width(held) && Types.IsUnsigned(held) => (BigInteger.One << (Types.Width(held) - (int)places)) - 1,
            _ => null,
        };
    }

    /// <summary>H8: whether a loop walks a secret, a list of a program's secrets being no secret itself; the build reads none.</summary>
    private bool SecretLoop(Typed walked, int line)
    {
        if (Types.SecretOf(walked.Type) is not ListType)
        {
            return false;
        }

        NotSupported(line, $"a loop over {Types.A(walked.Type)} (H8): `for i in 0..<key.Count` reads each item as `key[i]`");
        return true;
    }

    /// <summary> H8, T33: whether a copy of generic code walks the fields or the cases of a secret, or of a type that holds one anywhere, makes one from its fields or names a
    /// part of it: a library that writes JSON among them, which refuses a secret alone and inside a value alike, whatever its code does with the field; reported at the call that
    /// made the copy, once for that call, whose library may ask the type for its fields at many places (issue 22).
    /// </summary>
    private bool SecretInCopy(Copy copy, KurzType bound, string parameter, string member)
    {
        var itself = Types.SecretOf(bound) is not null;
        if (!itself && !((bound is DataType || member is not ("Fields" or "Make")) && Holds(bound, t => Types.SecretOf(t) is not null, [])))
        {
            return false;
        }

        var outermost = copy.Outermost;
        if (!secretSaid.Add(outermost))
        {
            return true;
        }

        Report(
            ErrorIds.SecretLogged,
            outermost.Origin.Line,
            $"`{outermost.Symbol.FullName}`: {Named(copy, bound)} {(itself ? "is" : "holds")} a secret, and `{parameter}.{member}` in `{copy.Original.FullName}` reads no secret: `Declassify()` gives the plain value (H8, T33)");
        return true;
    }

    /// <summary> H8, H4, H9, H10: whether the parameter of a function of <c>std/</c> takes a <c>Secret&lt;Bytes&gt;</c> beside plain <c>Bytes</c>:
    /// the key of <c>AesGcm</c> and <c>XAesGcm</c>.
    /// </summary>
    private static bool TakesSecretKey(FunctionSymbol f, string parameter) => parameter == "key" && f.Owner is { Name: "AesGcm" or "XAesGcm" };

    /// <summary>
    /// H8: the type an argument is held to its parameter by: where the parameter takes a secret beside the plain value, that of the value the
    /// secret holds, and of a pointer to secrets the pointer to what they hold (R18: the address an instruction loads from).
    /// </summary>
    private static KurzType SecretTaken(Slot slot, KurzType argument) => slot.TakesSecret ? Types.SecretOf(argument) ?? PlainPointer(argument) ?? argument : argument;

    /// <summary>H8: of a pointer to secrets the pointer to what they hold, null for any other type.</summary>
    private static PointerType? PlainPointer(KurzType type) => type is PointerType p && Types.SecretOf(p.Pointee) is { } held ? new PointerType(held) : null;

    /// <summary> H8, R18: a call of an instruction or a lane operation with a secret among its values gives a secret, of the instructions whose
    /// time does not follow what they are given (<see cref="Intrinsics.TakesSecrets"/>); the index of a lane is none of those values, and a secret
    /// goes to no plain address. Null where the call has none.
    /// </summary>
    private Typed? SecretInstruction(Intrinsic intrinsic, CallExpression c, int[] binding, VectorType? receiver, bool onSecret)
    {
        var secrets = c.Arguments.Select((a, i) => (Argument: a, Parameter: intrinsic.Parameters[binding[i]], model.TypeOf(a.Value).Type))
            .Where(x => Types.SecretOf(x.Type) is not null || PlainPointer(x.Type) is not null).ToList();
        if (!onSecret && secrets.Count == 0)
        {
            return null;
        }

        var named = receiver is null ? $"`{intrinsic.Owner}.{intrinsic.Name}`" : $"`{intrinsic.Name}`";
        if (!Intrinsics.TakesSecrets(intrinsic))
        {
            RefusesSecret(new Typed(onSecret ? SecretType(receiver!) : secrets[0].Type), c.Line, $"in {named}");
            return Typed.Error;
        }

        // the place that is read is seen in the time, or in the cache, whichever instruction reads it
        if (secrets.FirstOrDefault(x => Types.SecretOf(x.Type) is not null && (x.Parameter.Name == "index" || x.Parameter.Type is PointerType)) is { Argument: { } place } at)
        {
            RefusesSecret(new Typed(at.Type), place.Line, $"as the {at.Parameter.Name} of {named}");
            return Typed.Error;
        }

        if (intrinsic.Op == "store" && secrets is [{ Parameter.Name: "source" } source])
        {
            Report(ErrorIds.TypeMismatch, c.Line, $"{Types.A(source.Type)} goes to no `{intrinsic.Parameters[0].Type}`, whose bytes are plain: a pointer to a `Secret<T>` takes it, and `Declassify()` gives the plain value (H8, R18)");
            return Typed.Error;
        }

        return new Typed(Types.IsVoid(intrinsic.Result) ? intrinsic.Result : SecretType(intrinsic.Result));
    }

    /// <summary>
    /// H8, R14: whether <c>Ptr&lt;T&gt;(p)</c> of a pointer to secrets, or to a value that holds one, would read them as plain values, reported as
    /// <c>type-mismatch</c>: such a pointer gives one to a <c>Secret&lt;T&gt;</c> or of its own type alone. The address it holds is no secret, and a pointer made of
    /// that number is the business of <c>raw</c>, as every pointer's place is.
    /// </summary>
    private bool RefusesPlainPointer(KurzType source, KurzType pointee, int line)
    {
        if (source is not PointerType from || Types.SecretOf(pointee) is not null || Types.Same(from.Pointee, pointee) || !Holds(from.Pointee, t => Types.SecretOf(t) is not null, []))
        {
            return false;
        }

        Report(ErrorIds.TypeMismatch, line, $"`Ptr<{pointee}>` of {Types.A(from)} would read a secret as a plain value: `Ptr<Secret<{(Types.IsVoid(pointee) ? "byte" : pointee)}>>(p)`, or `Declassify()` gives the plain value (H8, R14)");
        return true;
    }
}
