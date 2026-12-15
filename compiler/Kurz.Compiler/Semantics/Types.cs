using System.Numerics;

#pragma warning disable CA1720 // the members carry the names the reference gives the types (T2, L19); a C# type name is no concern of a Kurz type

namespace Kurz.Compiler.Semantics;

/// <summary>The built-in types of T2, T13, T15, T21, T24, T29 and L8, by name.</summary>
public enum Primitive
{
    SByte,
    Byte,
    Short,
    UShort,
    Int,
    UInt,
    Long,
    ULong,
    Float,
    Double,
    Decimal,
    Bool,
    String,
    Char,
    Duration,
    Timestamp,
    LongDuration,
    LongTimestamp,
    Instant,
}

/// <summary>
/// A type of the checker. The text is how the reference writes it. Two types are the same when
/// <see cref="Types.Same"/> says so; the records compare by structure through it.
/// </summary>
public abstract record KurzType
{
    public abstract string Text { get; }

    public sealed override string ToString() => Text;
}

/// <summary>A built-in type (T2, T13, T15, T21, T24, T29, L8).</summary>
public sealed record PrimitiveType(Primitive Kind) : KurzType
{
    public override string Text => Kind switch
    {
        Primitive.SByte => "sbyte",
        Primitive.Byte => "byte",
        Primitive.Short => "short",
        Primitive.UShort => "ushort",
        Primitive.Int => "int",
        Primitive.UInt => "uint",
        Primitive.Long => "long",
        Primitive.ULong => "ulong",
        Primitive.Float => "float",
        Primitive.Double => "double",
        Primitive.Decimal => "decimal",
        Primitive.Bool => "bool",
        Primitive.String => "string",
        Primitive.Char => "char",
        Primitive.Duration => "duration",
        Primitive.Timestamp => "timestamp",
        Primitive.LongDuration => "longduration",
        Primitive.LongTimestamp => "longtimestamp",
        Primitive.Instant => "instant",
        _ => Kind.ToString(),
    };
}

/// <summary><c>void</c>: the result of a function without one (F4), or the success case of O10.</summary>
public sealed record VoidType : KurzType
{
    public override string Text => "void";
}

/// <summary>
/// The type of an expression the checker could not type: a name it did not find, a construct it does
/// not read, an operand that was already wrong. Nothing is reported about a value of this type, so
/// that one defect is one error (E1).
/// </summary>
public sealed record ErrorType : KurzType
{
    public override string Text => "?";
}

/// <summary>The type of <c>null</c>, the case of a nullable type that is no value of the type it makes nullable (N1): one value, of no size.</summary>
public sealed record NullType : KurzType
{
    public override string Text => "null";
}

/// <summary><c>List&lt;T&gt;</c> (M9, T17).</summary>
public sealed record ListType(KurzType Element) : KurzType
{
    /// <summary>M9: a list of bytes is named <c>Bytes</c>, its second name (section 4, the owner, 2026-10-29, "Bytes = List&lt;byte&gt;").</summary>
    public override string Text => Element is PrimitiveType { Kind: Primitive.Byte } ? "Bytes" : $"List<{Element.Text}>";

    public bool Equals(ListType? other) => other is not null && Types.Same(Element, other.Element);

    public override int GetHashCode() => HashCode.Combine(nameof(ListType), Element);
}

/// <summary><c>Map&lt;K, V&gt;</c> (M9, T17).</summary>
public sealed record MapType(KurzType Key, KurzType Value) : KurzType
{
    public override string Text => $"Map<{Key.Text}, {Value.Text}>";

    public bool Equals(MapType? other) => other is not null && Types.Same(Key, other.Key) && Types.Same(Value, other.Value);

    public override int GetHashCode() => HashCode.Combine(nameof(MapType), Key, Value);
}

/// <summary>A <c>data</c> type (D1), with its type arguments where it is generic (T19).</summary>
public sealed record DataType(DataSymbol Symbol, IReadOnlyList<KurzType> TypeArguments) : KurzType
{
    public override string Text => TypeArguments.Count == 0 ? Symbol.Name : $"{Symbol.Name}<{string.Join(", ", TypeArguments.Select(t => t.Text))}>";

    public bool Equals(DataType? other) => other is not null && ReferenceEquals(Symbol, other.Symbol) && Types.AllSame(TypeArguments, other.TypeArguments);

    public override int GetHashCode() => HashCode.Combine(Symbol.Name, TypeArguments.Count);
}

/// <summary>A <c>class</c> (K1): a reference to a counted instance with identity (K3), one type per declaration.</summary>
public sealed record ClassType(ClassSymbol Symbol) : KurzType
{
    public override string Text => Types.ClassText(Symbol);

    public bool Equals(ClassType? other) => other is not null && ReferenceEquals(Symbol, other.Symbol);

    public override int GetHashCode() => Symbol.Name.GetHashCode(StringComparison.Ordinal);
}

/// <summary>
/// U1, U4: a reference to an actor, which <c>spawn</c> gives (U2): a call of a <c>pub</c> method through it is a message (U4, U6), and
/// nothing outside the actor reaches its fields (U8). Its <see cref="Symbol"/> is the actor's state, a class's body, whose instance
/// is <c>this</c> inside its methods and a <see cref="ClassType"/> there.
/// </summary>
public sealed record ActorType(ClassSymbol Symbol) : KurzType
{
    public override string Text => Types.ClassText(Symbol);

    public bool Equals(ActorType? other) => other is not null && ReferenceEquals(Symbol, other.Symbol);

    public override int GetHashCode() => Symbol.Name.GetHashCode(StringComparison.Ordinal);
}

/// <summary>K6: an <c>interface</c>: a reference to a counted instance of any class that implements it, one type per declaration.</summary>
public sealed record InterfaceType(InterfaceSymbol Symbol) : KurzType
{
    public override string Text => Symbol.Name;

    public bool Equals(InterfaceType? other) => other is not null && ReferenceEquals(Symbol, other.Symbol);

    public override int GetHashCode() => Symbol.Name.GetHashCode(StringComparison.Ordinal);
}

/// <summary>
/// R3, R5: <c>weak T?</c>, a reference to an instance of the class <c>T</c> that does not keep it alive, null once the instance is
/// freed. It is the type of a place, a variable, a parameter, a result, a field or a list's item, which takes a <c>T</c>, a
/// <c>T?</c> or <c>null</c>; a read of the place gives a strong <c>T?</c> (<see cref="Types.Read"/>).
/// </summary>
public sealed record WeakRefType(ClassType Target) : KurzType
{
    public override string Text => $"weak {Target.Text}?";
}

/// <summary>An <c>enum</c> (D12), one type per declaration.</summary>
public sealed record EnumType(EnumSymbol Symbol) : KurzType
{
    public override string Text => Symbol.Name;

    public bool Equals(EnumType? other) => other is not null && ReferenceEquals(Symbol, other.Symbol);

    public override int GetHashCode() => Symbol.Name.GetHashCode(StringComparison.Ordinal);
}

/// <summary>A <c>flags</c> type (D13), one type per declaration, whose value is a set of its names, held as the bits of an <c>int</c>.</summary>
public sealed record FlagsType(FlagsSymbol Symbol) : KurzType
{
    public override string Text => Symbol.Name;

    public bool Equals(FlagsType? other) => other is not null && ReferenceEquals(Symbol, other.Symbol);

    public override int GetHashCode() => Symbol.Name.GetHashCode(StringComparison.Ordinal);
}

/// <summary>The handles of chapter 13, each a name every file sees.</summary>
public enum Handle
{
    File,
    TcpListener,
    TcpStream,
}

/// <summary>
/// A handle (S5, S9): a file or a socket of the system, held by every copy of the value and closed when the last lets go of it, as a
/// list's block is freed (section 12, the owner, 2026-10-29, "At the last count, as Rust Drop").
/// </summary>
public sealed record HandleType(Handle Kind) : KurzType
{
    public override string Text => Kind.ToString();
}

/// <summary>The hashers of the standard library, each a name every file sees (H1, H3).</summary>
public enum Hasher
{
    Sha256,
    Md5,
    Crc32,
    Hmac,
}

/// <summary>
/// A hasher (H3): the state of a hash over a message taken in pieces (design record, section 12, the owner, 2026-10-31, "Yes, as
/// Rust"), a value that a copy goes on from where it stood, as a list's copy does (H6, assumed), laid out as a list of bytes (the
/// emitter's choice). Its text is the name of its type (H6).
/// </summary>
public sealed record HasherType(Hasher Kind) : KurzType
{
    public override string Text => Kind.ToString();
}

/// <summary>
/// X15: <c>TextBuilder</c>, a text built in place, a value as <c>Bytes</c> is (M3, M9; section 12, the owner, 2026-12-11, issue 766,
/// answer 1), laid out as the block of a list of bytes that holds UTF-8 alone, as Rust's <c>String</c> holds a <c>Vec&lt;u8&gt;</c>.
/// </summary>
public sealed record TextBuilderType : KurzType
{
    public override string Text => "TextBuilder";
}

/// <summary>
/// A command (S17): a program to run with its arguments, its working directory, the changes of its environment and its streams, each
/// member giving a new command (section 12, the owner, 2026-11-01, "Chain, each step a new value"), laid out as a list of strings (the
/// emitter's choice): the program, then three strings for each member in the order of the calls. It has no text and no <c>==</c> (S17,
/// assumed), as a file has none.
/// </summary>
public sealed record CommandType : KurzType
{
    public override string Text => "Command";
}

/// <summary>
/// A child beside the program (S19), which a command's <c>Spawn()</c> gives: held by every copy of the value, as a file is (S5), its
/// pipes <c>File</c> values of their own, and let go of with neither a wait nor a kill (S19). It has no text and no <c>==</c>, as a
/// file has none.
/// </summary>
public sealed record ChildProcessType : KurzType
{
    public override string Text => "ChildProcess";
}

/// <summary>
/// Z9: the parallel view <c>xs.Parallel()</c> of a list of <paramref name="Element"/>, and what its <c>Select</c>, <c>Where</c> and
/// <c>OrderBy</c> give: a chain consumed by its read (section 6, "What a view gives"). It stands only before a member of the view and as
/// the collection of a <c>for</c> loop (Z10), so that no variable, field, argument or result holds one.
/// </summary>
public sealed record ParallelViewType(KurzType Element) : KurzType
{
    public override string Text => $"parallel view of {Element.Text}";
}

/// <summary>
/// A union (D9). The cases are flat and distinct, in the order written; the first is the success
/// case of a result (O1). Two unions are one type when they have the same first case and the same
/// other cases, in whatever order (D9, the owner, 2026-10-21): <c>List&lt;A | B | C&gt;</c> and
/// <c>List&lt;A | C | B&gt;</c> are one type, and <c>List&lt;int | string&gt;</c> and
/// <c>List&lt;string | int&gt;</c> two. A value of one union stands where another is required when
/// its first case goes to the first case and each other case to one case after the first (D9 with O1,
/// <see cref="Types.Assignable"/>). <paramref name="Named"/> is the symbol of a named union (D22, <see cref="UnionSymbol"/>),
/// whose cases are its symbol's and which is one type by its name alone, one value and one case of a
/// union that lists it (D23); null for a union written with <c>|</c>.
/// </summary>
public sealed record UnionType(IReadOnlyList<KurzType> Cases, UnionSymbol? Named = null) : KurzType
{
    /// <summary>A named union is written with its name (D22); a nullable type with its <c>?</c>, <c>string?</c> (N1); any other union with its cases.</summary>
    public override string Text => Named is { } named ? named.Name : Types.NonNull(this) is { } inner
        ? (inner is FunctionType or CFunctionType or UnionType { Named: null } ? "(" + inner.Text + ")?" : inner.Text + "?")
        : string.Join(" | ", Cases.Select(c => c is FunctionType or UnionType { Named: null } or CFunctionType ? "(" + c.Text + ")" : c.Text));

    public bool Equals(UnionType? other) => other is not null && Types.Same(this, other);

    public override int GetHashCode() => Named is { } named ? HashCode.Combine(nameof(UnionType), named.Name) : HashCode.Combine(Cases[0], Cases.Count);
}

/// <summary>
/// The type of a function value (F11): <c>(int) => bool</c>, with <c>move</c> on a parameter the function may send where
/// <paramref name="Moves"/> says so, <c>(move Cart) => void</c> (U12; section 6, a parameter written <c>move</c>); null where no
/// parameter has it.
/// </summary>
public sealed record FunctionType(IReadOnlyList<KurzType> Parameters, KurzType Result, IReadOnlyList<bool>? Moves = null) : KurzType
{
    public override string Text => $"({string.Join(", ", Parameters.Select((p, i) => (MovesAt(i) ? "move " : "") + p.Text))}) => {(Result is UnionType { Named: null } ? "(" + Result.Text + ")" : Result.Text)}";

    /// <summary>U12: whether the parameter at <paramref name="index"/> is written <c>move</c>.</summary>
    public bool MovesAt(int index) => Moves is { } moves && index < moves.Count && moves[index];

    public bool Equals(FunctionType? other) => other is not null && Types.AllSame(Parameters, other.Parameters) && Types.Same(Result, other.Result) && Types.SameMoves(this, other);

    public override int GetHashCode() => HashCode.Combine(Parameters.Count, Result);
}

/// <summary>
/// A raw pointer (R10): <c>int*</c>, written as C# writes it in <c>unsafe</c> code, and <c>void*</c>, the untyped pointer, whose
/// pointee is <c>void</c> (R14). Its pointee holds no counted reference: the checker builds one only for such a pointee (R10).
/// </summary>
public sealed record PointerType(KurzType Pointee) : KurzType
{
    public override string Text => Pointee is FunctionType or UnionType or CFunctionType ? $"({Pointee.Text})*" : Pointee.Text + "*";

    public bool Equals(PointerType? other) => other is not null && Types.Same(Pointee, other.Pointee);

    public override int GetHashCode() => HashCode.Combine(nameof(PointerType), Pointee);
}

/// <summary>The type of a C function (R17): <c>extern "C" (int) =&gt; void</c>, whose value is the name of a function of the C calling convention; it captures nothing, and the checker keeps it apart from a function type of F11.</summary>
public sealed record CFunctionType(IReadOnlyList<KurzType> Parameters, KurzType Result) : KurzType
{
    public override string Text => $"extern \"C\" ({string.Join(", ", Parameters.Select(p => p.Text))}) => {(Result is UnionType ? "(" + Result.Text + ")" : Result.Text)}";

    public bool Equals(CFunctionType? other) => other is not null && Types.AllSame(Parameters, other.Parameters) && Types.Same(Result, other.Result);

    public override int GetHashCode() => HashCode.Combine(nameof(CFunctionType), Parameters.Count, Result);
}

/// <summary>
/// <c>Vector128&lt;T&gt;</c> or <c>Vector256&lt;T&gt;</c> (R18): the lanes of a CPU's vector register, as C#'s
/// <c>System.Runtime.Intrinsics</c> holds them (section 13, the owner, 2026-11-01, "C#'s shape"); <paramref name="Lane"/> is one of
/// the ten number types C# admits there, T2's numbers but <c>decimal</c>, and <paramref name="Bits"/> 128 or 256.
/// </summary>
public sealed record VectorType(KurzType Lane, int Bits) : KurzType
{
    public override string Text => $"Vector{Bits.ToString(System.Globalization.CultureInfo.InvariantCulture)}<{Lane.Text}>";

    /// <summary>The count of lanes: the bits over the lane's width.</summary>
    public int Count => Bits / Types.LaneBits(Lane);

    public bool Equals(VectorType? other) => other is not null && Bits == other.Bits && Types.Same(Lane, other.Lane);

    public override int GetHashCode() => HashCode.Combine(nameof(VectorType), Lane, Bits);
}

/// <summary>The atomic types of R19, each Rust's type of <c>core::sync::atomic</c> for the word it views.</summary>
public enum Atomic
{
    Bool,
    Int,
    Long,
    Ptr,
}

/// <summary>
/// <c>AtomicBool</c>, <c>AtomicInt</c>, <c>AtomicLong</c> or <c>AtomicPtr&lt;T&gt;</c> (R19): a view of a word through a pointer, as
/// Rust's <c>AtomicI64::from_ptr</c> gives one (design record, section 6, the owner, 2026-11-17, #519, comment 6946657505, answer 1,
/// "Rust's set"), laid out as the pointer it holds; <paramref name="Pointee"/> is the <c>T</c> of <c>AtomicPtr&lt;T&gt;</c>, whose word
/// is a <c>T*</c>, and null for the others.
/// </summary>
public sealed record AtomicType(Atomic Kind, KurzType? Pointee = null) : KurzType
{
    public override string Text => Kind == Atomic.Ptr ? $"AtomicPtr<{Pointee!.Text}>" : "Atomic" + Kind;

    /// <summary>The type of the word the view reads and writes: a <c>bool</c>, an <c>int</c>, a <c>long</c> or a <c>T*</c>.</summary>
    public KurzType Word => Kind switch
    {
        Atomic.Bool => Types.Bool,
        Atomic.Int => Types.Int,
        Atomic.Long => Types.Long,
        _ => new PointerType(Pointee!),
    };

    public bool Equals(AtomicType? other) => other is not null && Kind == other.Kind && (Kind != Atomic.Ptr || Types.Same(Pointee!, other.Pointee!));

    public override int GetHashCode() => HashCode.Combine(nameof(AtomicType), Kind);
}

/// <summary>A type parameter inside the generic function or type that declares it (T19).</summary>
public sealed record TypeParameterType(TypeParameterSymbol Symbol) : KurzType
{
    public override string Text => Symbol.Name;

    public bool Equals(TypeParameterType? other) => other is not null && ReferenceEquals(Symbol, other.Symbol);

    public override int GetHashCode() => Symbol.Name.GetHashCode(StringComparison.Ordinal);
}

/// <summary>
/// T35: the constant a call gives a type parameter that holds one, of the parameter's type: a value of an <c>enum</c> by its place
/// among the enum's values, an integer, a <c>bool</c> or a <c>char</c>; it stands in a copy's list of type arguments beside the
/// types, and is never the type of a value.
/// </summary>
public sealed record ConstantArgument(KurzType Of, Constant Value) : KurzType
{
    public override string Text => Value switch
    {
        EnumConstant e when Of is EnumType en => $"{en.Symbol.Name}.{en.Symbol.Values[e.Index]}",
        IntegerConstant i => i.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
        BoolConstant b => b.Value ? "true" : "false",
        CharConstant c => $"'{char.ConvertFromUtf32(c.Value)}'",
        _ => throw new InvalidOperationException($"a constant argument of `{Of.Text}`"),
    };
}

/// <summary>The one instance of each built-in type, and what the chapters say about them.</summary>
public static class Types
{
    /// <summary>K4, K8, R3: whether a value of the type holds a <c>weak</c> reference in what <c>==</c> compares by content: the type itself,
    /// an item, a key or a value, a case of a union, a field of a <c>data</c> value or a type argument of one. An instance of a class
    /// compares as its own class does, so the walk ends there (the owner, 2026-11-02, #110, comments 6580085338 and 6580137405).</summary>
    public static bool ReachesWeak(KurzType type) => ReachesWeak(type, []);

    private static bool ReachesWeak(KurzType type, HashSet<DataSymbol> path) => type switch
    {
        WeakRefType => true,
        ListType l => ReachesWeak(l.Element, path),
        MapType m => ReachesWeak(m.Key, path) || ReachesWeak(m.Value, path),
        UnionType u => u.Cases.Any(c => ReachesWeak(c, path)),
        DataType d => d.TypeArguments.Any(a => ReachesWeak(a, path)) || (path.Add(d.Symbol) && d.Symbol.Fields.Any(f => ReachesWeak(f.Type, path))),
        _ => false,
    };

    public static readonly PrimitiveType SByte = new(Primitive.SByte);
    public static readonly PrimitiveType Byte = new(Primitive.Byte);
    public static readonly PrimitiveType Short = new(Primitive.Short);
    public static readonly PrimitiveType UShort = new(Primitive.UShort);
    public static readonly PrimitiveType Int = new(Primitive.Int);
    public static readonly PrimitiveType UInt = new(Primitive.UInt);
    public static readonly PrimitiveType Long = new(Primitive.Long);
    public static readonly PrimitiveType ULong = new(Primitive.ULong);
    public static readonly PrimitiveType Float = new(Primitive.Float);
    public static readonly PrimitiveType Double = new(Primitive.Double);
    public static readonly PrimitiveType Decimal = new(Primitive.Decimal);
    public static readonly PrimitiveType Bool = new(Primitive.Bool);
    public static readonly PrimitiveType String = new(Primitive.String);
    public static readonly PrimitiveType Char = new(Primitive.Char);
    public static readonly PrimitiveType Duration = new(Primitive.Duration);
    public static readonly PrimitiveType Timestamp = new(Primitive.Timestamp);
    public static readonly PrimitiveType LongDuration = new(Primitive.LongDuration);
    public static readonly PrimitiveType LongTimestamp = new(Primitive.LongTimestamp);
    public static readonly PrimitiveType Instant = new(Primitive.Instant);
    public static readonly VoidType Void = new();
    public static readonly ErrorType Error = new();
    public static readonly NullType Null = new();
    public static readonly HandleType File = new(Handle.File);
    public static readonly HandleType TcpListener = new(Handle.TcpListener);
    public static readonly HandleType TcpStream = new(Handle.TcpStream);
    public static readonly CommandType Command = new();
    public static readonly ChildProcessType ChildProcess = new();

    /// <summary>The built-in types by the names L19 reserves.</summary>
    public static readonly IReadOnlyDictionary<string, PrimitiveType> ByName = new Dictionary<string, PrimitiveType>(StringComparer.Ordinal)
    {
        ["sbyte"] = SByte, ["byte"] = Byte, ["short"] = Short, ["ushort"] = UShort, ["int"] = Int, ["uint"] = UInt, ["long"] = Long, ["ulong"] = ULong,
        ["float"] = Float, ["double"] = Double, ["decimal"] = Decimal, ["bool"] = Bool, ["string"] = String, ["char"] = Char,
        ["duration"] = Duration, ["timestamp"] = Timestamp, ["longduration"] = LongDuration, ["longtimestamp"] = LongTimestamp,
        ["instant"] = Instant,
    };

    public static bool IsError(KurzType type) => type is ErrorType;

    public static bool IsVoid(KurzType type) => type is VoidType;

    /// <summary>
    /// The type a read of a place of the type gives: a strong <c>T?</c> for a <c>weak T?</c>, held at least to the end of its statement
    /// (R3, the owner, 2026-11-01, "A strong T?, held"); the type itself for any other.
    /// </summary>
    public static KurzType Read(KurzType type) => type is WeakRefType weak ? Nullable(weak.Target) : type;

    /// <summary>
    /// N1: the type a nullable type makes nullable, the cases of a union beside its <c>null</c>: the one case of <c>T | null</c>, and the
    /// union of the others where they are more, <c>int | string</c> of <c>(int | string)?</c>, which is <c>int | string | null</c>
    /// (section 4, the owner, 2026-10-30, "Nullable form, as Option"); null for any other type.
    /// </summary>
    public static KurzType? NonNull(KurzType type)
    {
        if (type is not UnionType { Named: null } u || !u.Cases.Skip(1).Any(c => c is NullType))
        {
            return null;
        }

        var rest = u.Cases.Where(c => c is not NullType).ToList();
        return rest.Count == 1 ? rest[0] : new UnionType(rest);
    }

    /// <summary>
    /// O4: whether a call keeps every case of its result where this type is written for its value, a variable's, a parameter's, a
    /// field's, a list's item type or a result: a union, with or without a <c>null</c> beside its cases, that names a case of the
    /// call's <paramref name="whole"/> result beyond its success (the owner, 2026-10-10, for a variable; 2026-10-31, for a parameter, "Keep,
    /// like a variable", a constructor's field, "Keep, as any parameter", a list literal's items, "Keep, as the item type", and a
    /// written union that holds a type parameter, "Keep, infer T = int"; at the other places the reading section 5 marks as assumed), or any union while that result is not read yet; a <c>T?</c> of one type is no list of cases (N8),
    /// and a union that names none of the call's other cases, <c>int | string</c> for an <c>int | NotFound</c> call, is a type the
    /// success converts to (D9), so the call stands for its success there, as for any other such type. A named union as the whole is
    /// one value and no list of cases (D23), so a written type keeps none of its cases. The one test of every place that keeps a call's
    /// cases.
    /// </summary>
    public static bool KeepsCases(KurzType? written, KurzType? whole = null) =>
        written is UnionType { Named: null } && (NonNull(written) ?? written) is UnionType { Named: null } kept && whole is not UnionType { Named: not null }
        && (whole is not UnionType u || u.Cases.Skip(1).Any(c => kept.Cases.Any(w => Same(w, c))));

    /// <summary>
    /// N1: whether a <c>null</c> arm over a subject of these cases is an arm no value reaches: none of them is <c>null</c>, a pointer, which
    /// takes <c>null</c> itself (section 3), or a type parameter, which a nullable type can fill (N11). The one test of the checker, which
    /// reads such an arm with no diagnostic, and of the emitter, which branches past it, so that the two cannot read it apart.
    /// </summary>
    public static bool NullArmReachesNothing(IReadOnlyList<KurzType> cases) => !cases.Any(c => c is NullType or PointerType or TypeParameterType);

    /// <summary>
    /// N1: <c>T?</c>, the union <c>T | null</c>, of a union its cases and <c>null</c> (section 4, "Nullable form, as Option"); of a type
    /// that is nullable already, that type (section 4, "Flatten, as C#").
    /// </summary>
    public static UnionType Nullable(KurzType inner) =>
        NonNull(inner) is not null ? (UnionType)inner : new(inner is UnionType { Named: null } u ? [.. u.Cases, Null] : [inner, Null]);

    public static bool IsInteger(KurzType type) => type is PrimitiveType { Kind: <= Primitive.ULong };

    public static bool IsSigned(KurzType type) => type is PrimitiveType { Kind: Primitive.SByte or Primitive.Short or Primitive.Int or Primitive.Long };

    public static bool IsUnsigned(KurzType type) => type is PrimitiveType { Kind: Primitive.Byte or Primitive.UShort or Primitive.UInt or Primitive.ULong };

    /// <summary>T28: narrower than <c>int</c>, promoted before an operation.</summary>
    public static bool IsNarrow(KurzType type) => type is PrimitiveType { Kind: Primitive.SByte or Primitive.Byte or Primitive.Short or Primitive.UShort };

    public static bool IsFloating(KurzType type) => type is PrimitiveType { Kind: Primitive.Float or Primitive.Double };

    public static bool IsDecimal(KurzType type) => type is PrimitiveType { Kind: Primitive.Decimal };

    /// <summary>T2: the integer types, the floating-point types and <c>decimal</c>.</summary>
    public static bool IsNumber(KurzType type) => type is PrimitiveType { Kind: <= Primitive.Decimal };

    public static bool IsTime(KurzType type) => type is PrimitiveType { Kind: >= Primitive.Duration };

    public static bool IsDuration(KurzType type) => type is PrimitiveType { Kind: Primitive.Duration or Primitive.LongDuration };

    public static bool IsTimestamp(KurzType type) => type is PrimitiveType { Kind: Primitive.Timestamp or Primitive.LongTimestamp };

    public static bool IsWideTime(KurzType type) => type is PrimitiveType { Kind: Primitive.LongDuration or Primitive.LongTimestamp };

    /// <summary>T36: a reading of the monotonic clock, which has no wide variant.</summary>
    public static bool IsInstant(KurzType type) => type is PrimitiveType { Kind: Primitive.Instant };

    /// <summary>The width of an integer type in bits; of a time type the width of its count (T24, T29).</summary>
    public static int Width(KurzType type) => type is PrimitiveType p ? p.Kind switch
    {
        Primitive.SByte or Primitive.Byte => 8,
        Primitive.Short or Primitive.UShort => 16,
        Primitive.Int or Primitive.UInt => 32,
        Primitive.Long or Primitive.ULong or Primitive.Duration or Primitive.Timestamp or Primitive.Instant => 64,
        Primitive.LongDuration or Primitive.LongTimestamp => 128,
        _ => 0,
    } : 0;

    /// <summary>The range of an integer type, or of the count of a time type.</summary>
    public static (BigInteger Min, BigInteger Max) Range(KurzType type)
    {
        var width = Width(type);
        if (width == 0)
        {
            throw new ArgumentException($"{type} has no integer range", nameof(type));
        }

        if (IsUnsigned(type))
        {
            return (BigInteger.Zero, (BigInteger.One << width) - 1);
        }

        var half = BigInteger.One << (width - 1);
        return (-half, half - 1);
    }

    public static bool Fits(BigInteger value, KurzType type)
    {
        var (min, max) = Range(type);
        return value >= min && value <= max;
    }

    /// <summary>
    /// The cases among <paramref name="cases"/> a value of <paramref name="from"/> goes to: the case
    /// that is its type, and no other, for a value, a <c>data</c> value, a case of a union after its
    /// first and a propagated case alike (T8 with D9, D9, O3, the owner, 2026-10-21); else every case
    /// it widens into (T8) or derives from (D6). One is a fit; none is no fit, and two or more are the
    /// error a conversion or a <c>match</c> resolves, as a call that fits two functions is (F13), for a
    /// value and a propagated case (T8 with D9, D9 with D6 and O3, the owner, 2026-10-21) and for a
    /// case of a union after its first (the record's reading).
    /// </summary>
    public static IReadOnlyList<KurzType> CasesFor(KurzType from, IReadOnlyList<KurzType> cases)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(cases);
        var same = cases.FirstOrDefault(c => Same(from, c));
        return same is not null ? [same] : cases.Where(c => Assignable(from, c)).ToList();
    }

    public static bool Same(KurzType a, KurzType b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        return (a, b) switch
        {
            (PrimitiveType x, PrimitiveType y) => x.Kind == y.Kind,
            (VoidType, VoidType) => true,
            (NullType, NullType) => true,
            (ErrorType, ErrorType) => true,
            (ListType x, ListType y) => Same(x.Element, y.Element),
            (MapType x, MapType y) => Same(x.Key, y.Key) && Same(x.Value, y.Value),
            (DataType x, DataType y) => ReferenceEquals(x.Symbol, y.Symbol) && AllSame(x.TypeArguments, y.TypeArguments),
            (EnumType x, EnumType y) => ReferenceEquals(x.Symbol, y.Symbol),
            (FlagsType x, FlagsType y) => ReferenceEquals(x.Symbol, y.Symbol),
            (ClassType x, ClassType y) => ReferenceEquals(x.Symbol, y.Symbol),
            (ActorType x, ActorType y) => ReferenceEquals(x.Symbol, y.Symbol), // U1
            (InterfaceType x, InterfaceType y) => ReferenceEquals(x.Symbol, y.Symbol),
            (WeakRefType x, WeakRefType y) => ReferenceEquals(x.Target.Symbol, y.Target.Symbol),
            (HandleType x, HandleType y) => x.Kind == y.Kind,
            (HasherType x, HasherType y) => x.Kind == y.Kind,
            (TextBuilderType, TextBuilderType) => true, // X15
            (CommandType, CommandType) => true,
            (ChildProcessType, ChildProcessType) => true,
            (UnionType { Named: not null } x, UnionType y) => ReferenceEquals(x.Named, y.Named), // D23: a named union is the same type by its name alone
            (UnionType, UnionType { Named: not null }) => false,
            (UnionType x, UnionType y) => x.Cases.Count == y.Cases.Count && Same(x.Cases[0], y.Cases[0]) && x.Cases.Skip(1).All(c => y.Cases.Skip(1).Any(d => Same(c, d))),
            (FunctionType x, FunctionType y) => AllSame(x.Parameters, y.Parameters) && Same(x.Result, y.Result) && SameMoves(x, y),
            (PointerType x, PointerType y) => Same(x.Pointee, y.Pointee),
            (CFunctionType x, CFunctionType y) => AllSame(x.Parameters, y.Parameters) && Same(x.Result, y.Result),
            (TypeParameterType x, TypeParameterType y) => ReferenceEquals(x.Symbol, y.Symbol),
            (VectorType x, VectorType y) => x.Bits == y.Bits && Same(x.Lane, y.Lane),
            (AtomicType x, AtomicType y) => x.Kind == y.Kind && (x.Kind != Atomic.Ptr || Same(x.Pointee!, y.Pointee!)), // R19
            _ => false,
        };
    }

    /// <summary>R18: whether a vector's lanes take the type: C#'s ten, T2's integers, <c>float</c> and <c>double</c>.</summary>
    public static bool IsLane(KurzType type) => type is PrimitiveType { Kind: <= Primitive.Double };

    /// <summary>R18: the width of a lane of the type in bits.</summary>
    public static int LaneBits(KurzType lane) => lane is PrimitiveType { Kind: Primitive.Float } ? 32 : lane is PrimitiveType { Kind: Primitive.Double } ? 64 : Width(lane);

    /// <summary>U12: whether two function types write <c>move</c> on the same parameters.</summary>
    public static bool SameMoves(FunctionType a, FunctionType b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        return Enumerable.Range(0, Math.Max(a.Parameters.Count, b.Parameters.Count)).All(i => a.MovesAt(i) == b.MovesAt(i));
    }

    public static bool AllSame(IReadOnlyList<KurzType> a, IReadOnlyList<KurzType> b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        return a.Count == b.Count && a.Zip(b).All(pair => Same(pair.First, pair.Second));
    }

    /// <summary>
    /// A union of these cases, flat and without a case listed twice (D9); the one case alone when
    /// only one is left. The order is the order given, so that the first case stays the success case (O1).
    /// A union with the error type among its cases is the error type (E1).
    /// </summary>
    public static KurzType Union(IEnumerable<KurzType> cases)
    {
        ArgumentNullException.ThrowIfNull(cases);
        var flat = new List<KurzType>();
        foreach (var c in cases)
        {
            foreach (var one in c is UnionType { Named: null } u ? u.Cases : [c]) // D23: a named union stays one case (Q9 of the product pass of issue 720, comment 7373853594, assumed)
            {
                if (!flat.Any(f => Same(f, one)))
                {
                    flat.Add(one);
                }
            }
        }

        return flat.Any(f => f is ErrorType) ? Error : flat.Count == 1 ? flat[0] : new UnionType(flat);
    }

    /// <summary>
    /// Whether a value of <paramref name="from"/> stands where <paramref name="to"/> is required
    /// without a word: the same type; an integer into a wider one of its signedness (T8); an unsigned
    /// integer into a signed one that holds all its values, <c>byte</c> into <c>short</c>, <c>int</c>
    /// and <c>long</c>, <c>ushort</c> into <c>int</c> and <c>long</c>, <c>uint</c> into <c>long</c>
    /// (T23); every integer into <c>float</c>, <c>double</c> or <c>decimal</c>, rounded where the type
    /// does not hold the value (T23); <c>float</c> into <c>double</c>; the narrow time type into its
    /// wide one (T29); a derived <c>data</c> type where its base is required (D6); a value where a union
    /// is required that goes to exactly one of its cases (<see cref="CasesFor"/>: D9, T8 with D9); a
    /// union where a union is required whose first case its first case goes to, and each of whose other
    /// cases goes to exactly one of its cases after the first (D9 with O1). A union stands only where a union is
    /// required, since it is one of its cases only after a <c>match</c> (D9). A value of the error
    /// type stands anywhere, and anything stands where the error type is
    /// required (E1: one defect, one error). No type has the error type inside it: a list, data,
    /// union or function type with an error in a part is the error type as a whole, as
    /// <see cref="Checker"/> resolves them and <see cref="Substitute"/> and <see cref="Union"/> build
    /// them, so the test on the whole is the whole test.
    /// </summary>
    public static bool Assignable(KurzType from, KurzType to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        if (from is ErrorType || to is ErrorType || Same(from, to))
        {
            return true;
        }

        if (from is FunctionType ff && to is FunctionType tf)
        {
            // U12: the word goes one way, a parameter without `move` fitting one with it, whose caller's paths end at the call, and a
            // parameter written `move` fitting none without it, whose callers keep theirs (section 6, the owner, 2026-11-05, issue 156,
            // comment 6657251688, Q4)
            return AllSame(ff.Parameters, tf.Parameters) && Same(ff.Result, tf.Result) && Enumerable.Range(0, ff.Parameters.Count).All(i => !ff.MovesAt(i) || tf.MovesAt(i));
        }

        if (to is WeakRefType weak)
        {
            // R3: a `T`, a `T?` or `null` where a `weak T?` stands, and with K6 a weak reference to a class derived from `T`
            return from is NullType || (from is WeakRefType fw && Assignable(fw.Target, weak.Target)) || Assignable(from, Read(weak));
        }

        if (from is UnionType { Named: null } fu)
        {
            // D9 with O1 (the owner, 2026-10-21): the first case goes to the first case, the success, and each other case to a case after
            // the first, so that no case becomes a success it was not; one that is a case there goes to it (the owner, 2026-10-21), and that
            // one that would otherwise go to two is no fit is the record's reading; never into a named union, which takes a value of a
            // case and no union (D23, the owner, 2026-12-03, issue 720, Q4, "Strictly nominal")
            return to is UnionType { Named: null } tu && Assignable(fu.Cases[0], tu.Cases[0]) && fu.Cases.Skip(1).All(c => CasesFor(c, tu.Cases.Skip(1).ToList()).Count == 1);
        }

        // D23: a named union is one value, so it stands where it is required and where a union that lists it is required (the case
        // below), and nowhere its cases are (the owner, 2026-12-03, issue 720, Q4, "Strictly nominal", and Q5, "One value")

        if (to is UnionType union)
        {
            return CasesFor(from, union.Cases).Count == 1;
        }

        if (from is PrimitiveType f && to is PrimitiveType t)
        {
            return Widens(f.Kind, t.Kind);
        }

        if (from is DataType fd && to is DataType td)
        {
            for (var b = fd.Symbol.Base; b is not null; b = b.Base)
            {
                if (ReferenceEquals(b, td.Symbol) && td.TypeArguments.Count == 0)
                {
                    return true;
                }
            }

            return false;
        }

        if (from is ClassType fc && to is ClassType tc)
        {
            return fc.Symbol.HasBaseOrIs(tc.Symbol); // K6: an instance of a derived class where its base is required
        }

        if (from is ClassType ic && to is InterfaceType face)
        {
            return ic.Symbol.Implements(face.Symbol); // K6: an instance of a class that implements the interface where it is required
        }

        if (from is ActorType ia && to is InterfaceType actorFace)
        {
            return ia.Symbol.Implements(actorFace.Symbol); // U1: an actor's reference where an interface it implements is required, whose calls are messages (I1 (a) of #519, comment 7211586386, chosen 2026-11-27, comment 7215317481)
        }

        if (from is TypeParameterType limited && to is InterfaceType limit)
        {
            // T19: a value of a type parameter where an interface among its limits is required, as C# converts it; not one that a type
            // meets by its text alone (A10), whose value a type without the interface can be; and one that its class limit implements
            return (limited.Symbol.Limits.Contains(limit.Symbol) && !limit.Symbol.TextOnly) || (limited.Symbol.ClassLimit?.Implements(limit.Symbol) ?? false);
        }

        if (from is TypeParameterType based && to is ClassType required && based.Symbol.ClassLimit is { } classLimit)
        {
            return classLimit.HasBaseOrIs(required.Symbol); // T19, K6: a value of a type parameter where its class limit or a base of it is required
        }

        if (from is ListType fl && to is ListType tl)
        {
            return Same(fl.Element, tl.Element);
        }

        if (from is MapType fm && to is MapType tm)
        {
            return Same(fm.Key, tm.Key) && Same(fm.Value, tm.Value);
        }

        return false;
    }

    /// <summary>T8, T23, T29: the widening conversions between built-in types that need no word.</summary>
    public static bool Widens(Primitive from, Primitive to)
    {
        if (from == to)
        {
            return true;
        }

        if (to is Primitive.Float or Primitive.Double or Primitive.Decimal)
        {
            return from <= Primitive.ULong || (from == Primitive.Float && to == Primitive.Double);
        }

        return (from, to) switch
        {
            (Primitive.SByte, Primitive.Short or Primitive.Int or Primitive.Long) => true,
            (Primitive.Byte, Primitive.Short or Primitive.UShort or Primitive.Int or Primitive.UInt or Primitive.Long or Primitive.ULong) => true,
            (Primitive.Short, Primitive.Int or Primitive.Long) => true,
            (Primitive.UShort, Primitive.Int or Primitive.UInt or Primitive.Long or Primitive.ULong) => true,
            (Primitive.Int, Primitive.Long) => true,
            (Primitive.UInt, Primitive.Long or Primitive.ULong) => true,
            (Primitive.Duration, Primitive.LongDuration) => true,
            (Primitive.Timestamp, Primitive.LongTimestamp) => true,
            _ => false,
        };
    }

    /// <summary>
    /// The id a value of <paramref name="from"/> gets where <paramref name="to"/> is required and
    /// <see cref="Assignable"/> says no: <c>narrowing-conversion</c> for an integer or time type put
    /// into a narrower one, whatever the signedness (T7, T23, T29); <c>sign-mix</c> for an integer
    /// put where a type of the other signedness and at least its width is required (T23);
    /// <c>nullable-unchecked</c> for a nullable value where the type it makes nullable would fit (N2);
    /// <c>type-mismatch</c> for everything else (T1).
    /// </summary>
    public static string MismatchId(KurzType from, KurzType to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        if (NonNull(from) is { } inner && NonNull(to) is null && Assignable(inner, to))
        {
            return ErrorIds.NullableUnchecked; // N2: a `T?` where a `T` is required, which a check would make fit
        }

        if (IsInteger(from) && IsInteger(to))
        {
            return Width(to) < Width(from) ? ErrorIds.NarrowingConversion : ErrorIds.SignMix;
        }

        if ((IsDuration(from) && IsDuration(to)) || (IsTimestamp(from) && IsTimestamp(to)))
        {
            return ErrorIds.NarrowingConversion;
        }

        return ErrorIds.TypeMismatch;
    }

    /// <summary>
    /// The rule a message of the id <see cref="MismatchId"/> gives cites, as its summary names them: N2, T7 for an integer type and T29
    /// for a time type, T23 or T1.
    /// </summary>
    public static string MismatchRule(KurzType from, KurzType to) => MismatchId(from, to) switch
    {
        ErrorIds.NullableUnchecked => "N2",
        ErrorIds.NarrowingConversion => IsInteger(from) ? "T7" : "T29",
        ErrorIds.SignMix => "T23",
        _ => "T1",
    };

    /// <summary>
    /// A name in code with its article, as a text writes it (E2 leaves the text free): "an `int`" before a vowel letter, "a `uint`"
    /// before a <c>u</c>, which the names of the built-in types say as a consonant, and "a `string`" before the rest.
    /// </summary>
    public static string A(object name)
    {
        var text = name.ToString() ?? "";
        return (text.Length > 0 && text[0] is 'a' or 'e' or 'i' or 'o' or 'A' or 'E' or 'I' or 'O' ? "an `" : "a `") + text + "`";
    }

    /// <summary>A count with its noun, as a text writes it: "1 argument", "0 parameters".</summary>
    public static string Count(int count, string noun) => $"{count} {noun}{(count == 1 ? "" : "s")}";

    /// <summary>
    /// The common type of two integer operands under <c>+ - * / %</c>, the comparisons and
    /// <c>&amp; | ^</c> (T9, T18, T28): null for <c>sign-mix</c>. T28: two operands narrower than
    /// <c>int</c> are promoted to <c>int</c>, whatever their signedness; a narrow operand beside a
    /// <c>long</c> takes that type, and an unsigned narrow one beside a <c>uint</c> or a <c>ulong</c>
    /// too, so <c>byte + uint</c> is a <c>uint</c>; otherwise the type the other operand widens into
    /// (T23: <c>uint</c> widens into <c>long</c>), and where neither widens into the other the error
    /// (T9): <c>uint</c> beside <c>int</c>, <c>ulong</c> beside any signed type, and a signed narrow
    /// operand beside a <c>uint</c> or a <c>ulong</c>, since T9 judges the operands as written and a
    /// signed type never becomes unsigned without a word (T23): <c>sbyte + uint</c> is the error.
    /// </summary>
    public static PrimitiveType? CommonInteger(PrimitiveType a, PrimitiveType b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        if (IsNarrow(a) && IsNarrow(b))
        {
            return Int;
        }

        if (Widens(a.Kind, b.Kind))
        {
            return b;
        }

        if (Widens(b.Kind, a.Kind))
        {
            return a;
        }

        return null;
    }

    /// <summary>
    /// The common type of two integer operands under the wrapping operators (T12, T28), which do not
    /// promote: the wider of the two within one signedness, null for <c>sign-mix</c> across it.
    /// </summary>
    public static PrimitiveType? CommonWrapping(PrimitiveType a, PrimitiveType b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        if (IsSigned(a) != IsSigned(b))
        {
            return null;
        }

        return Width(a) >= Width(b) ? a : b;
    }

    public static bool HasBaseOrIs(DataSymbol derived, DataSymbol maybeBase)
    {
        ArgumentNullException.ThrowIfNull(derived);
        for (DataSymbol? d = derived; d is not null; d = d.Base)
        {
            if (ReferenceEquals(d, maybeBase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary><paramref name="type"/> with each type parameter <paramref name="map"/> holds put in its place; a parameter the map lacks stays. A type a part of which becomes the error type is the error type (E1).</summary>
    public static KurzType Substitute(KurzType type, IReadOnlyDictionary<TypeParameterSymbol, KurzType> map)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(map);
        switch (type)
        {
            case TypeParameterType p:
                return map.TryGetValue(p.Symbol, out var t) ? t : type;
            case ListType l:
                {
                    var element = Substitute(l.Element, map);
                    return element is ErrorType ? Error : new ListType(element);
                }

            case MapType m:
                {
                    var key = Substitute(m.Key, map);
                    var value = Substitute(m.Value, map);
                    return key is ErrorType || value is ErrorType ? Error : new MapType(key, value);
                }

            case DataType d:
                {
                    var arguments = d.TypeArguments.Select(a => Substitute(a, map)).ToList();
                    return arguments.Any(a => a is ErrorType) ? Error : new DataType(d.Symbol, arguments);
                }

            case ClassType { Symbol: var c } when c.IsGeneric || c.Generic is not null:
                return SubstituteClass(c, map) is { } made ? new ClassType(made) : Error; // T19: the instance its type arguments give
            case ActorType { Symbol: var c } when c.IsGeneric || c.Generic is not null:
                return SubstituteClass(c, map) is { } actor ? new ActorType(actor) : Error;
            case WeakRefType { Target.Symbol: var c } when c.IsGeneric || c.Generic is not null:
                return SubstituteClass(c, map) is { } held ? new WeakRefType(new ClassType(held)) : Error;
            case UnionType { Named: not null }:
                return type; // D22: the build refuses a named union with type parameters (`not supported`), so one it reads holds none
            case UnionType u:
                return Union(u.Cases.Select(c => Substitute(c, map)));
            case FunctionType f:
                {
                    var parameters = f.Parameters.Select(p => Substitute(p, map)).ToList();
                    var result = Substitute(f.Result, map);
                    return parameters.Any(p => p is ErrorType) || result is ErrorType ? Error : new FunctionType(parameters, result, f.Moves);
                }

            case PointerType p:
                {
                    var pointee = Substitute(p.Pointee, map);
                    return pointee is ErrorType ? Error : new PointerType(pointee);
                }

            case AtomicType { Kind: Atomic.Ptr } a:
                {
                    var pointee = Substitute(a.Pointee!, map);
                    return pointee is ErrorType ? Error : new AtomicType(Atomic.Ptr, pointee); // R19
                }

            case CFunctionType f:
                {
                    var parameters = f.Parameters.Select(p => Substitute(p, map)).ToList();
                    var result = Substitute(f.Result, map);
                    return parameters.Any(p => p is ErrorType) || result is ErrorType ? Error : new CFunctionType(parameters, result);
                }

            default:
                return type;
        }
    }

    /// <summary>T19: of a generic class or an instance of one, the instance its type arguments give with <paramref name="map"/>'s put in; null where one becomes the error type (E1).</summary>
    private static ClassSymbol? SubstituteClass(ClassSymbol c, IReadOnlyDictionary<TypeParameterSymbol, KurzType> map)
    {
        var arguments = c.Generic is not null ? c.TypeArguments.Select(a => Substitute(a, map)).ToList()
            : c.TypeParameters.Select(p => map.TryGetValue(p, out var t) ? t : new TypeParameterType(p)).ToList();
        return arguments.Any(a => a is ErrorType) ? null : c.Declared.Instance(arguments);
    }

    /// <summary>T19: the type arguments a type of a class names: an instance's own, a generic class's type parameters; empty for any other class.</summary>
    public static IEnumerable<KurzType> ClassArguments(ClassSymbol c) =>
        c.Generic is not null ? c.TypeArguments : c.TypeParameters.Select(p => (KurzType)new TypeParameterType(p));

    /// <summary>T19: the text of a type of a class: its name, with its type parameters for a generic class, <c>Box&lt;T&gt;</c>, as an instance's name holds its type arguments.</summary>
    public static string ClassText(ClassSymbol c) =>
        c.IsGeneric ? $"{c.Name}<{string.Join(", ", c.TypeParameters.Select(p => p.Name))}>" : c.Name;

    public static bool Mentions(KurzType type, TypeParameterSymbol parameter)
    {
        ArgumentNullException.ThrowIfNull(type);
        return type switch
        {
            TypeParameterType p => ReferenceEquals(p.Symbol, parameter),
            ListType l => Mentions(l.Element, parameter),
            MapType m => Mentions(m.Key, parameter) || Mentions(m.Value, parameter),
            DataType d => d.TypeArguments.Any(a => Mentions(a, parameter)),
            ClassType c => ClassArguments(c.Symbol).Any(a => Mentions(a, parameter)), // T19
            ActorType c => ClassArguments(c.Symbol).Any(a => Mentions(a, parameter)),
            WeakRefType w => ClassArguments(w.Target.Symbol).Any(a => Mentions(a, parameter)),
            UnionType { Named: not null } => false, // D22: one the build reads holds no type parameter (Substitute), and one that holds itself through a list ends here
            UnionType u => u.Cases.Any(c => Mentions(c, parameter)),
            FunctionType f => f.Parameters.Any(p => Mentions(p, parameter)) || Mentions(f.Result, parameter),
            PointerType p => Mentions(p.Pointee, parameter),
            AtomicType { Pointee: { } pointee } => Mentions(pointee, parameter), // R19
            CFunctionType f => f.Parameters.Any(p => Mentions(p, parameter)) || Mentions(f.Result, parameter),
            _ => false,
        };
    }
}
