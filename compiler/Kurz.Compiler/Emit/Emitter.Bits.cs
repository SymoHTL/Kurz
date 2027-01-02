using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using UnionType = Kurz.Compiler.Semantics.UnionType;

namespace Kurz.Compiler.Emit;

/// <summary>
/// The bits of a number and back (T41), the upper half of a product (T42), and a whole number in a list of bytes in a byte order the call
/// names (X17). Every target stores a number with its lowest byte first, so a number in that order is stored and loaded as it is, and one
/// in the other order has its bytes turned round.
/// </summary>
public sealed partial class Emitter
{
    /// <summary>
    /// T41: <c>d.Bits</c>, the same bits as a <c>ulong</c> or a <c>uint</c>, as Rust's <c>to_bits</c> gives them, a NaN's among them; of a
    /// <c>decimal</c> its two words split into the four parts of <c>DecimalBits</c>, in the order of C#'s <c>decimal.GetBits</c>.
    /// </summary>
    private string NumberBits(string value, KurzType number, KurzType bits)
    {
        if (!Types.IsDecimal(number))
        {
            return fn.Value($"bitcast {Ir(number)} {value} to {Ir(bits)}");
        }

        var (low, high) = DecimalWords(value);
        var made = "undef";
        var part = 0;
        foreach (var word in new[] { low, high })
        {
            foreach (var half in new[] { word, fn.Value($"lshr i64 {word}, 32") })
            {
                made = fn.Value($"insertvalue {Ir(bits)} {made}, i32 {fn.Value($"trunc i64 {half} to i32")}, {part}");
                part++;
            }
        }

        return made;
    }

    /// <summary>
    /// T41: <c>double.FromBits(n)</c> and <c>float.FromBits(n)</c>, the number of these bits, and <c>decimal.FromBits(bits)</c>, the
    /// <c>decimal</c> of the four parts, or the case <c>Invalid</c> where the scale is over 28 or a bit of <c>Flags</c> that is neither the
    /// scale's nor the sign's is set, as C#'s constructor of a <c>decimal</c> from its bits refuses them.
    /// </summary>
    private string EmitFromBits(CallExpression c, CallInfo info)
    {
        var number = info.Target!;
        var bits = TypeOf(c.Arguments[0].Value);
        var slot = number switch
        {
            PrimitiveType { Kind: Primitive.Double } => Types.ULong,
            PrimitiveType { Kind: Primitive.Float } => Types.UInt,
            _ => bits,
        };
        var argument = Arguments(c, info, _ => slot, _ => false, _ => null, cConvention: false, owned: false).Single();
        if (!Types.IsDecimal(number))
        {
            return fn.Value($"bitcast {argument} to {Ir(number)}");
        }

        var parts = new List<string>();
        for (var part = 0; part < 4; part++)
        {
            parts.Add(fn.Value($"extractvalue {argument}, {part}"));
        }

        string Word(string under, string over) =>
            fn.Value($"or i64 {fn.Value($"zext i32 {under} to i64")}, {fn.Value($"shl i64 {fn.Value($"zext i32 {over} to i64")}, 32")}");

        var union = (UnionType)Sub(info.Result);
        var made = DecimalOf(Word(parts[0], parts[1]), Word(parts[2], parts[3]));
        var none = fn.Value($"icmp eq i32 {fn.Value($"and i32 {parts[3]}, {Number(0x7F00FFFF)}")}, 0"); // no bit but the sign's, bit 31, and the scale's, bits 16 to 23
        var scale = fn.Value($"icmp ule i32 {fn.Value($"and i32 {parts[3]}, {Number(0x00FF0000)}")}, {Number(28 << 16)}");
        var value = MakeUnion(union, number, made);
        var invalid = MakeUnion(union, union.Cases.Single(k => !Types.Same(k, number)), "zeroinitializer");
        return fn.Value($"select i1 {fn.Value($"and i1 {none}, {scale}")}, {Ir(union)} {value}, {Ir(union)} {invalid}");
    }

    /// <summary>
    /// T42: the upper 64 bits of the product of two 64-bit numbers, from their product in 128 bits, of which LLVM makes one <c>mul</c> or <c>imul</c>
    /// on x86-64, together with the lower half where the program has that too, and <c>umulh</c> or <c>smulh</c> on 64-bit Arm. A secret's
    /// numbers passed a barrier where they became secret, and what they give passes one (H8).
    /// </summary>
    private string EmitMultiplyHigh(CallExpression c, CallInfo info)
    {
        var number = info.Target!;
        var signed = Types.Same(number, Types.Long);
        var sides = Arguments(c, info, _ => number, _ => false, _ => null, cConvention: false, owned: false).Select(side => fn.Value($"{(signed ? "sext" : "zext")} {side} to i128")).ToList();
        var product = fn.Value($"mul {(signed ? "nsw" : "nuw")} i128 {sides[0]}, {sides[1]}");
        var high = fn.Value($"trunc i128 {fn.Value($"lshr i128 {product}, 64")} to i64");
        return Sub(info.Result) is DataType secret ? Make(secret, [Barrier(high, number)]) : high;
    }

    /// <summary>X17: the number with its bytes in the order the member <paramref name="member"/> names, turned round for the highest first.</summary>
    private string InByteOrder(string value, KurzType number, string member)
    {
        if (!member.EndsWith("BigEndian", StringComparison.Ordinal))
        {
            return value;
        }

        var ir = Ir(number);
        module.Declare($"declare {ir} @llvm.bswap.{ir}({ir})");
        return fn.Value($"call {ir} @llvm.bswap.{ir}({ir} {value})");
    }

    /// <summary>
    /// X17: <c>row.AddLittleEndian(n)</c> and <c>row.AddBigEndian(n)</c>: the number is read first, then the list as it left it, as <c>Add</c>
    /// reads its item (<see cref="EmitListAdd"/>); room for all its bytes is made at once, as for the bytes a builder takes
    /// (<see cref="BuilderRoom"/>), and they are written by one store.
    /// </summary>
    private string? EmitAddEndian(CallExpression c, CallInfo info)
    {
        var member = (MemberAccess)Unwrap(c.Callee);
        var number = info.Target!;
        var argument = c.Arguments[0].Value;
        string value = null!;
        InRegion(() => value = Convert(EmitExpression(argument), TypeOf(argument), number, argument.Line));
        value = InByteOrder(value, number, member.Member);
        var place = CollectionPlace(member.Target);
        var size = ItemSize(number);
        fn.Emit($"call void {BuilderRoom()}(ptr {place}, i64 {size})");
        var block = fn.Value($"load ptr, ptr {place}");
        fn.Emit($"store {Ir(number)} {value}, ptr {fn.Value($"call ptr {StdFunction("BytesEnd")}(ptr {block})")}, align 1");
        fn.Emit($"call void {StdFunction("BytesAdded")}(ptr {block}, i64 {size})");
        return null;
    }

    /// <summary>
    /// X17: <c>long.FromLittleEndian(bytes, at)</c> and <c>long.FromBigEndian(bytes, at)</c>, the number whose bytes stand in the list from
    /// <c>at</c> on, read by one load. Where the list does not hold them all, an <c>at</c> below 0 among them, which unsigned is past every
    /// count, the actor ends with <c>index-out-of-range</c>, in every build, as an index of a list does (M9).
    /// </summary>
    private string EmitFromEndian(CallExpression c, CallInfo info)
    {
        var member = (MemberAccess)Unwrap(c.Callee);
        var number = info.Target!;
        var ir = Ir(number);
        var arguments = Arguments(c, info, j => j == 0 ? new ListType(Types.Byte) : Types.Int, _ => false, _ => null, cConvention: false, owned: false);
        var bytes = arguments[0]["ptr ".Length..];
        var at = fn.Value($"zext {arguments[1]} to i64");
        var last = fn.Value($"sub i64 {fn.Value($"zext i32 {ListCount(bytes)} to i64")}, {ItemSize(number)}");
        var outside = fn.Label("outside");
        var inside = fn.Label("inside");
        fn.CondBranch(fn.Value($"icmp sgt i64 {at}, {last}"), outside, inside);
        fn.Block(outside);
        Raise(ErrorIds.IndexOutOfRange, c.Line);
        fn.Block(inside);
        var from = fn.Value($"getelementptr i8, ptr {fn.Value($"call ptr {StdFunction("ListItems")}(ptr {bytes})")}, i64 {at}");
        return InByteOrder(fn.Value($"load {ir}, ptr {from}, align 1"), number, member.Member);
    }
}
