using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;

namespace Kurz.Compiler.Semantics;

/// <summary> The bits of a number and back (T41), and a whole number in a list of bytes in a byte order the call names (X17) (section 4 and
/// section 12); and the upper half of a product (T42; assumed, section 4).
/// </summary>
public sealed partial class Checker
{
    /// <summary>X17: the types of whole numbers wider than a byte, which a list of bytes takes in a byte order the call names, in T2's order.</summary>
    private static readonly PrimitiveType[] WiderThanAByte = [Types.Short, Types.UShort, Types.Int, Types.UInt, Types.Long, Types.ULong];

    /// <summary>X17: the types of <see cref="WiderThanAByte"/> as an error names them.</summary>
    private const string WiderNamed = "a `short`, a `ushort`, an `int`, a `uint`, a `long` or a `ulong`";

    /// <summary>
    /// T41: the type of the bits of a value of <paramref name="type"/>, a <c>ulong</c> for a <c>double</c>, a <c>uint</c> for a <c>float</c>,
    /// as Rust's <c>to_bits</c> gives them, and <c>DecimalBits</c>, four <c>uint</c> in the order of C#'s <c>decimal.GetBits</c>, for a
    /// <c>decimal</c>; null for every other type.
    /// </summary>
    private KurzType? BitsOf(KurzType type) => type switch
    {
        PrimitiveType { Kind: Primitive.Double } => Types.ULong,
        PrimitiveType { Kind: Primitive.Float } => Types.UInt,
        PrimitiveType { Kind: Primitive.Decimal } => new DataType(dataTypes["DecimalBits"], []),
        _ => null,
    };

    /// <summary>
    /// T41: <c>double.FromBits(n)</c> and <c>float.FromBits(n)</c>, the number of these bits, which every pattern has, and
    /// <c>decimal.FromBits(bits)</c>, the <c>decimal</c> or the case <c>Invalid</c>, an outcome (O1), for a scale over 28 and for a bit that
    /// no <c>decimal</c> sets.
    /// </summary>
    private Typed CheckFromBits(CallExpression c, PrimitiveType number, KurzType bits)
    {
        if (RefusesTypeArguments(c, $"`{number}.FromBits`"))
        {
            return Typed.Error;
        }

        KurzType result = number.Kind == Primitive.Decimal ? new UnionType([number, new DataType(dataTypes["Invalid"], [])]) : number;
        var candidate = new Candidate { Slots = [new Slot("bits", bits, false, false, false)], Result = result };
        var typed = Call([candidate], c, null, out var picked);
        if (picked is not null && !typed.IsError)
        {
            model.RecordCall(c, new CallInfo(CallKind.FromBits, null, null, number, NoMap, picked.Binding, 1, result));
        }

        return typed;
    }

    /// <summary>
    /// T42: <c>ulong.MultiplyHigh(a, b)</c> and <c>long.MultiplyHigh(a, b)</c>, the upper 64 bits of the product, which 128 bits always hold.
    /// A secret beside a plain value or another secret gives a secret, as under <c>*%</c> (H8, <see cref="SecretOperation"/>).
    /// </summary>
    private Typed CheckMultiplyHigh(CallExpression c, PrimitiveType number)
    {
        if (RefusesTypeArguments(c, $"`{number}.MultiplyHigh`"))
        {
            return Typed.Error;
        }

        Slot Side(string name) => new(name, number, false, false, false) { TakesSecret = true };
        var typed = Call([new Candidate { Slots = [Side("a"), Side("b")], Result = number }], c, null, out var picked);
        if (picked is null || typed.IsError)
        {
            return typed;
        }

        KurzType result = c.Arguments.Any(a => Types.SecretOf(model.TypeOf(a.Value).Type) is not null) ? SecretType(number) : number;
        model.RecordCall(c, new CallInfo(CallKind.MultiplyHigh, null, null, number, NoMap, picked.Binding, 2, result));
        return new Typed(result);
    }

    /// <summary>
    /// X17: <c>row.AddLittleEndian(n)</c> and <c>row.AddBigEndian(n)</c>, the bytes of a whole number put after the items of a list of bytes:
    /// the argument's own type, one of <see cref="WiderThanAByte"/>, says how many, so that a literal without a suffix is an <c>int</c>
    /// where it fits one (L10), and an argument of another type is <c>argument-mismatch</c>.
    /// </summary>
    private Typed CheckAddEndian(CallExpression c, MemberAccess m)
    {
        if (RefusesTypeArguments(c, $"`{m.Member}`"))
        {
            return Typed.Error;
        }

        KurzType width = Types.Int;
        if (c.Arguments is [var only])
        {
            Push(); // the argument's own type picks the width; the call types it again with the parameter's
            var own = CheckExpression(only.Value, null);
            Pop(commit: false);
            if (!own.IsError)
            {
                var type = Types.NonNull(own.Type) ?? own.Type; // N2: a value that may be `null` meets the parameter of its type, which refuses it
                if (WiderThanAByte.FirstOrDefault(t => Types.Same(t, type)) is not { } wide)
                {
                    CheckArgumentsLoosely(c);
                    Report(ErrorIds.ArgumentMismatch, only.Line, $"`{m.Member}` takes {WiderNamed}, whose type says how many bytes it adds, and not {Types.A(own.Type)} (X17)");
                    return Typed.Error;
                }

                width = wide;
            }
        }

        var candidate = new Candidate { Slots = [new Slot("value", width, false, false, false)], Result = Types.Void };
        var typed = Call([candidate], c, null, out var picked);
        if (picked is not null && !typed.IsError)
        {
            model.RecordCall(c, new CallInfo(CallKind.ListAddEndian, null, null, width, NoMap, picked.Binding, 1, Types.Void));
            MutReceiver(c, m.Target, c.Line, $"`{m.Member}` changes the list it is called on"); // after the call's own error nothing more (E1)
        }

        return typed;
    }

    /// <summary>
    /// X17: <c>long.FromLittleEndian(row, at)</c> and <c>long.FromBigEndian(row, at)</c>, on each type of <see cref="WiderThanAByte"/>, the
    /// number whose bytes stand in the list from <c>at</c> on, which raises <c>index-out-of-range</c> where the list does not hold them all.
    /// </summary>
    private Typed CheckFromEndian(CallExpression c, MemberAccess m, PrimitiveType number)
    {
        if (RefusesTypeArguments(c, $"`{number}.{m.Member}`"))
        {
            return Typed.Error;
        }

        var candidate = new Candidate { Slots = [new Slot("bytes", new ListType(Types.Byte), false, false, false), new Slot("at", Types.Int, false, false, false)], Result = number };
        var typed = Call([candidate], c, null, out var picked);
        if (picked is not null && !typed.IsError)
        {
            model.RecordCall(c, new CallInfo(CallKind.FromEndian, null, null, number, NoMap, picked.Binding, 2, number));
        }

        return typed;
    }
}
