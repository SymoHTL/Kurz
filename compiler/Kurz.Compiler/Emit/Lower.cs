using System.Globalization;
using System.Numerics;
using Kurz.Compiler.Semantics;

namespace Kurz.Compiler.Emit;

/// <summary> How each Kurz type is laid out in the emitted IR. Integers are the LLVM integer of their width, signed and unsigned alike (the operations tell them apart); a <c>bool</c> is <c>i1</c>; a
/// <c>char</c> is its code point as <c>i32</c>; a <c>float</c> and a <c>double</c> are LLVM's <c>float</c> and <c>double</c>, IEEE 754's binary32 and binary64 (T2); a <c>decimal</c> is <c>%kz.dec</c>,
/// System.Decimal's 16 bytes as two 64-bit words, the low 64 bits of its integer, then its high 32 bits with its flags above them (T2, <see cref="Emitter"/>); a <c>duration</c> and a <c>timestamp</c>
/// are the <c>i64</c> of their nanoseconds, a <c>longduration</c> and a <c>longtimestamp</c> the <c>i128</c>, 16 bytes aligned to 16 as LLVM lays it out (T24, T29); a string is <c>%kz.str</c>, a
/// pointer to UTF-8 bytes and their count, whose highest bit marks a string that holds a block of the standard library in front of the bytes, which a literal does not, the pointer of an empty string
/// pointing at a constant of no bytes and never <c>null</c> (R15; design record, section 3, and section 4, the counter); a pointer and a C function value are <c>ptr</c> (R10, R17), and so are a list,
/// the address of its block (M9), and a file, the address of its handle's block (S5); an actor's reference is <c>%kz.actor</c>, the index of its actor's slot in the runtime's table and the actor's
/// number, two words, 16 bytes aligned to 8 (U2, section 6, assumed there, <see cref="Emitter"/>); a function value is <c>%kz.fn</c>, the address of its code and of its environment, null for a lambda
/// that reads no variable (F11, F15); a value of an enum is its number, or its place among the values where the declaration writes none, in the smallest of <c>i8</c>, <c>i16</c> and <c>i32</c> that
/// holds every one, signed where a number is negative, as Rust stores the value of an enum without fields (D12, D18; section 4, an assumption there). Every other type is not emitted: <see
/// cref="Supported"/> says so.
/// </summary>
internal static class Lower
{
    public static string IrType(KurzType type) => type switch
    {
        PrimitiveType p => p.Kind switch
        {
            Primitive.SByte or Primitive.Byte => "i8",
            Primitive.Short or Primitive.UShort => "i16",
            Primitive.Int or Primitive.UInt or Primitive.Char => "i32",
            Primitive.Long or Primitive.ULong or Primitive.Duration or Primitive.Timestamp or Primitive.Instant => "i64",
            Primitive.LongDuration or Primitive.LongTimestamp => "i128",
            Primitive.Bool => "i1",
            Primitive.Float => "float",
            Primitive.Double => "double",
            Primitive.Decimal => "%kz.dec",
            Primitive.String => "%kz.str",
            _ => throw new NotSupportedException(Refusal(p)),
        },
        VoidType => "void",
        NullType => "{}", // N1: one value, of no size
        EnumType e => $"i{EnumBits(e.Symbol).ToString(CultureInfo.InvariantCulture)}",
        FlagsType => "i32", // D13, D19: the bits of its names, 31 at most, below the sign of an `int`
        PointerType or CFunctionType or ListType or MapType or HandleType or HasherType or TextBuilderType or CommandType or ChildProcessType or AtomicType => "ptr", // R19: a view holds the pointer to its word; X15: a builder, its block
        ActorType => "%kz.actor", // U2: the index of the actor's slot and its number (section 6)
        UnionType u when Types.NonNull(u) is CFunctionType => "ptr", // R17: its `null` is the address 0 (Layout.Niche)
        UnionType u when Types.NonNull(u) is FunctionType => "%kz.fn", // N1: its `null` is the pair of no code and no environment (Layout.Niche)
        FunctionType => "%kz.fn",
        WeakRefType => "ptr", // R3: the address of its target's block, its `null` the address 0
        VectorType { Bits: > 128 } v => $"[2 x {IrType(new VectorType(v.Lane, v.Bits / 2))}]", // R18: two halves, whose alignment every block has: LLVM's vector of 256 bits is aligned to 32
        VectorType v => $"<{v.Count.ToString(CultureInfo.InvariantCulture)} x {IrType(v.Lane)}>", // R18: LLVM's vector of the lanes
        TypeParameterType t => throw new InvalidOperationException($"the type parameter `{t}` was not substituted"),
        _ => throw new NotSupportedException(Refusal(type)),
    };

    /// <summary>The bytes a value of the type takes in memory, which <c>SizeOf</c> gives (R14) and a pointer's offset counts in (R10).</summary>
    public static int Size(KurzType type) => type is VectorType v ? v.Bits / 8 : IrType(type) switch
    {
        "{}" => 0,
        "i1" or "i8" => 1,
        "i16" => 2,
        "i32" or "float" => 4,
        "i64" or "double" or "ptr" => 8,
        "%kz.str" or "%kz.fn" or "%kz.dec" or "%kz.actor" or "i128" => 16,
        var other => throw new InvalidOperationException($"no size for `{other}`"),
    };

    /// <summary>The alignment of a value of the type in memory, as LLVM lays out its IR type: 16 for an <c>i128</c> (T29), a vector's size up to 16 (R18), 1 for a type of no size, <c>null</c>'s <c>{}</c> (N1), else its size up to 8.</summary>
    public static int Align(KurzType type) => type is VectorType v ? Math.Min(v.Bits / 8, 16) : IrType(type) == "i128" ? 16 : Math.Clamp(Size(type), 1, 8);

    /// <summary>Whether the type is one the emitter lays out: the integers, <c>float</c>, <c>double</c>, <c>decimal</c>, the time types, <c>bool</c>, <c>char</c>, <c>string</c>, <c>void</c>, <c>null</c>, of no size (N1), an enum's value (D12, D18), a set of a <c>flags</c> type (D13), a file or a socket, a hasher, a vector (R18), an actor's reference (U2), pointers to them and C function types over them.</summary>
    public static bool Supported(KurzType type) => type switch
    {
        PrimitiveType p => p.Kind is Primitive.SByte or Primitive.Byte or Primitive.Short or Primitive.UShort or Primitive.Int or Primitive.UInt
            or Primitive.Long or Primitive.ULong or Primitive.Float or Primitive.Double or Primitive.Decimal or Primitive.Bool or Primitive.Char or Primitive.String
            or Primitive.Duration or Primitive.Timestamp or Primitive.LongDuration or Primitive.LongTimestamp or Primitive.Instant,
        VoidType or NullType or EnumType or FlagsType or HandleType or HasherType or TextBuilderType or CommandType or ChildProcessType or VectorType or ActorType => true,
        PointerType p => Supported(p.Pointee),
        AtomicType a => a.Pointee is null || Supported(a.Pointee), // R19
        CFunctionType f => f.Parameters.All(Supported) && Supported(f.Result),
        _ => false,
    };

    /// <summary>A type the emitter does not lay out, as its <c>not supported</c> names it: with the rule that states the type, as the checker's name theirs.</summary>
    public static string Refusal(KurzType type)
    {
        var rule = type switch
        {
            ListType or MapType => "M9",
            DataType => "D1",
            ClassType => "K1",
            UnionType => "D9",
            FunctionType => "F11",
            _ => null,
        };
        return $"a value of type `{type}`" + (rule is null ? string.Empty : $" ({rule})");
    }

    /// <summary>The value an enum's value is stored as: its number, or its place where the declaration writes no number.</summary>
    public static BigInteger EnumStored(EnumSymbol symbol, int index) => symbol.Numbered ? symbol.Numbers[index] : index;

    /// <summary>Whether the stored values of an enum are read as signed: one of its numbers is negative.</summary>
    public static bool EnumSigned(EnumSymbol symbol) => symbol.Numbers.Any(n => n.Sign < 0);

    /// <summary>The width of the smallest integer that holds every stored value of the enum, eight bits for one without values.</summary>
    private static int EnumBits(EnumSymbol symbol)
    {
        var stored = Enumerable.Range(0, symbol.Values.Count).Select(i => EnumStored(symbol, i)).ToList();
        if (stored.Count == 0)
        {
            return 8;
        }

        var signed = EnumSigned(symbol);
        foreach (var bits in (int[])[8, 16])
        {
            var low = signed ? -(BigInteger.One << (bits - 1)) : BigInteger.Zero;
            var high = (BigInteger.One << (signed ? bits - 1 : bits)) - 1;
            if (stored.All(v => v >= low && v <= high))
            {
                return bits;
            }
        }

        return 32;
    }

    /// <summary>
    /// The attribute that extends a type narrower than a C <c>int</c> in its register (issue K916): a signed integer by its sign, an unsigned
    /// one and a <c>bool</c>, C's <c>_Bool</c>, by zeros; null for every other type. What the program gives C carries it, an argument and the
    /// result of a function of the program, since C code of x86-64 Linux reads the whole register, where clang extends each. What C gives
    /// the program, a result and a parameter of a function of the program, is written as its <see cref="IrType"/>, since the attribute would say that C
    /// extended it: clang extends a <c>bool</c> alone on Windows and nothing on Arm, and the low bits are the value everywhere.
    /// </summary>
    private static string? Extension(KurzType type) => type is not PrimitiveType p ? null : p.Kind switch
    {
        Primitive.Bool or Primitive.Byte or Primitive.UShort => "zeroext",
        Primitive.SByte or Primitive.Short => "signext",
        _ => null,
    };

    /// <summary>The type of an argument that crosses to C, at a call and in the declaration the call names, its attribute (<see cref="Extension"/>) after the type.</summary>
    public static string CType(KurzType type) => Extension(type) is { } extension ? $"{IrType(type)} {extension}" : IrType(type);

    /// <summary>The type of the result in the definition of a function of the C calling convention, as <see cref="CType"/>, its attribute before the type, where LLVM reads a result's (issue K906).</summary>
    public static string CResult(KurzType type) => Extension(type) is { } extension ? $"{extension} {IrType(type)}" : IrType(type);

    /// <summary>A text that names a type inside a quoted IR identifier.</summary>
    public static string Mangle(KurzType type) => InName(type.Linked);

    /// <summary>
    /// A text as it stands inside a quoted IR identifier: the quote, which ends the identifier, the backslash, which starts an escape in it,
    /// and the character 0, which LLVM takes in no name, by their numbers. A text that went through it comes out as it is. Two types never
    /// come out as one: the first two stand in a constant of the type <c>char</c>, <c>F&lt;'"'&gt;</c> and <c>F&lt;'\''&gt;</c> (T35), which is
    /// one character, and the quote around the <c>C</c> of a C function's type (R17). The third stands in the name of a <c>test</c> block
    /// alone (Y1), whose functions have their line and a number beside it. The folder of a name (F10) stands between two <c>u+0001</c>, the character that
    /// no name of a source holds (<see cref="Folders.InSymbol"/>), so that two folders' types of one name are two here too. The trace on Linux, which reads the symbols, has each as the source
    /// does (<c>Shown</c> in <c>runtime/linux</c>), and so the words <see cref="Mangle"/> gives a type of <c>std/</c>.
    /// </summary>
    public static string InName(string text) => Folders.InSymbol(text).Replace("\"", "u+0022", StringComparison.Ordinal).Replace("\\", "u+005C", StringComparison.Ordinal).Replace("\0", "u+0000", StringComparison.Ordinal);
}
