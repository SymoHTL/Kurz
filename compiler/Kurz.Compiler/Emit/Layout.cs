using System.Globalization;
using Kurz.Compiler.Semantics;
using PointerType = Kurz.Compiler.Semantics.PointerType;
using UnionType = Kurz.Compiler.Semantics.UnionType;

namespace Kurz.Compiler.Emit;

/// <summary>
/// The layout of the types of one program, which the whole program decides. Every type has a number in the program, which a
/// union's tag holds for the case of that type (design record, section 5, round 19, "Program-wide type number"); the numbers are
/// given out as the emitter meets the types, those of the data types in a relation of inheritance first, and are seen by no form
/// of the language outside <c>raw</c>. A data type in no relation of inheritance that holds no value of its own type is a plain
/// value, the structure of its fields (section 4: small data values are plain values without counts); a data type with a base or
/// with a type derived from it, and one that holds a value of its own type through its fields, which no structure of a fixed size
/// holds, is a pointer to a block that starts with the count of the values that hold it, then the number of the value's own type,
/// then its fields, the base's first (D7), so that the block of a derived value reads as a block of its base (D6). A union is its
/// tag, as wide as the largest number among its cases needs, a byte while those numbers are below 256 (section 5), then room for
/// its largest case, aligned as its most aligned case; a <c>T?</c> of a list or of a block is the address alone, with an address no value of <c>T</c> has as its <c>null</c>
/// (<see cref="Niche"/>).
/// </summary>
internal sealed class Layout(IrModule module)
{
    private readonly List<(KurzType Type, int Number)> numbers = [];
    private readonly List<DataSymbol> related = [];
    private readonly List<DataSymbol> recursive = [];
    private readonly List<DataSymbol> blocks = [];
    private readonly HashSet<string> defined = new(StringComparer.Ordinal);
    private readonly List<KurzType> walking = [];
    private readonly HashSet<KurzType> walked = [];
    private readonly HashSet<KurzType> laidOut = [];

    /// <summary>
    /// The data types of the module, read before any is laid out: those in a relation of inheritance and those that reach
    /// themselves through the types of their fields are blocks, and get their numbers first.
    /// </summary>
    public void Register(IEnumerable<DataSymbol> symbols)
    {
        var all = symbols.ToList();
        foreach (var d in all)
        {
            if (d.Base is not null || all.Any(other => ReferenceEquals(other.Base, d)))
            {
                related.Add(d);
            }

            if (Reaches(d, d, []))
            {
                recursive.Add(d);
            }
        }

        blocks.AddRange(all.Where(d => related.Contains(d) || recursive.Contains(d)));
        foreach (var d in blocks)
        {
            if (!d.IsGeneric)
            {
                Number(new DataType(d, []));
            }
        }
    }

    /// <summary>
    /// Whether a value of <paramref name="from"/> holds one of <paramref name="target"/> through the types of its fields, unions and
    /// the type arguments of a generic type among them, read as written, so that a type argument counts whether or not a field
    /// holds it.
    /// </summary>
    private static bool Reaches(DataSymbol from, DataSymbol target, HashSet<DataSymbol> seen)
    {
        if (!seen.Add(from))
        {
            return false;
        }

        foreach (var symbol in from.Fields.SelectMany(f => Held(f.Type)))
        {
            if (ReferenceEquals(symbol, target) || Reaches(symbol, target, seen))
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<DataSymbol> Held(KurzType type) => type switch
    {
        DataType d => d.TypeArguments.SelectMany(Held).Prepend(d.Symbol),
        UnionType u => u.Cases.SelectMany(Held),
        _ => [],
    };

    /// <summary>
    /// The number of a type in this program, given out on first use. A data type has the number of its name, as the IR names it
    /// (<see cref="Lower.Mangle"/>): the runtime's files are checked apart from the program's, so that a built-in type every file
    /// sees, <c>IoError</c> or <c>ExitError</c>, is one symbol in the runtime and another in the program, and a union the runtime
    /// gives a program, as <c>CommandOutput</c> does (S18), holds the tag the program reads.
    /// </summary>
    public int Number(KurzType type)
    {
        foreach (var (t, n) in numbers)
        {
            if (Types.Same(t, type) || (t is DataType && type is DataType && Lower.Mangle(t) == Lower.Mangle(type)))
            {
                return n;
            }
        }

        numbers.Add((type, numbers.Count));
        return numbers.Count - 1;
    }

    /// <summary>Each type numbered so far, with its number, in the order of the numbers (<see cref="EmittedProgram.Types"/>).</summary>
    public IReadOnlyList<(KurzType Type, int Number)> Numbered => numbers;

    /// <summary>Whether a value of the data type is a pointer to a block: the type has a base or a type derived from it, or holds a value of its own type.</summary>
    public bool IsBlock(DataType type) => blocks.Contains(type.Symbol);

    /// <summary>
    /// The data type and every data type derived from it, directly or through others: the types a block of it may hold, among which a
    /// generic one is not, since it is <c>not supported</c> where it is laid out (<see cref="Refusal"/>), which can be after the code that
    /// lets go of a block of its base.
    /// </summary>
    public IReadOnlyList<DataSymbol> Derived(DataSymbol symbol) => blocks.Where(d => !d.IsGeneric && Types.HasBaseOrIs(d, symbol)).ToList();

    /// <summary>The types of a data type's fields, the base's first (D7), with its type arguments put in (T19).</summary>
    public static IReadOnlyList<KurzType> Fields(DataType type)
    {
        if (type.TypeArguments.Count == 0)
        {
            return type.Symbol.Fields.Select(f => f.Type).ToList();
        }

        var map = type.Symbol.TypeParameters.Zip(type.TypeArguments).ToDictionary(p => p.First, p => p.Second);
        return type.Symbol.Fields.Select(f => Types.Substitute(f.Type, map)).ToList();
    }

    public static int FieldIndex(DataType type, string name)
    {
        var index = type.Symbol.Fields.FindIndex(f => f.Name == name);
        return index >= 0 ? index : throw new InvalidOperationException($"`{type}` has no field `{name}`");
    }

    /// <summary>
    /// The <c>not supported</c> of the part of the type the emitter does not lay out, or null where it lays out all of it: what
    /// <see cref="Lower.Supported"/> takes, data whose fields it lays out, unless the type is generic and a block, unions of such
    /// cases, lists of such items and function types over such types. A walk reads each type once, and one that refuses nothing keeps
    /// every type it read, since what they hold it read too: the emitter asks for the type of most expressions, and the classes of a
    /// large program hold one another (issue 966).
    /// </summary>
    public string? Refusal(KurzType type)
    {
        if (laidOut.Contains(type) || walked.Contains(type) || walking.Any(t => Types.Same(t, type)))
        {
            return null;
        }

        var outermost = walking.Count == 0;
        walked.Add(type);
        walking.Add(type);
        try
        {
            var refusal = type switch
            {
                DataType d when d.Symbol.IsGeneric && related.Contains(d.Symbol) => $"a generic data type in a relation of inheritance, `{d}` (D6, T19)",
                DataType d when d.Symbol.IsGeneric && recursive.Contains(d.Symbol) => $"a generic data type that holds a value of its own type, `{d}` (D1, T19)",
                ClassType c => c.Symbol.Fields.Select(f => Inner(type, f.Type)).FirstOrDefault(r => r is not null),
                InterfaceType => null, // K6: each class that implements it is laid out where its instance is made
                WeakRefType w => Refusal(w.Target),
                DataType d => Fields(d).Select(f => Inner(type, f)).FirstOrDefault(r => r is not null),
                UnionType u => u.Cases.Where(c => c is not VoidType).Select(c => Inner(type, c)).FirstOrDefault(r => r is not null),
                ListType l => Inner(type, l.Element),
                MapType m => Inner(type, m.Key) ?? Inner(type, m.Value),
                FunctionType f => f.Parameters.Append(f.Result).Where(t => t is not VoidType).Select(Refusal).FirstOrDefault(r => r is not null),
                _ => Lower.Supported(type) ? null : Lower.Refusal(type),
            };
            if (outermost && refusal is null)
            {
                laidOut.UnionWith(walked);
            }

            return refusal;
        }
        finally
        {
            walking.RemoveAt(walking.Count - 1);
            if (outermost)
            {
                walked.Clear();
            }
        }
    }

    /// <summary>
    /// The refusal of a part of <paramref name="whole"/>: a vector is a variable's, a parameter's or a result's alone, and the type that
    /// holds one in a field, a case, an item or an entry is <c>not supported</c>, since its block is not aligned to the vector's size (R18).
    /// </summary>
    private string? Inner(KurzType whole, KurzType part) => part is VectorType ? Lower.Refusal(whole) : Refusal(part);

    /// <summary>
    /// The <c>null</c> of a <c>T?</c> whose <c>T</c> is held through an address, an address no value of <c>T</c> has, as Rust lays out
    /// <c>Option&lt;Box&lt;T&gt;&gt;</c> and <c>Option&lt;Vec&lt;T&gt;&gt;</c> (section 4, the owner, 2026-10-30, "Rust's niche"): a block's is the
    /// address 0, as an instance's is, as Rust lays out <c>Option&lt;Rc&lt;T&gt;&gt;</c>, and a list's the address 1, since a list without items is the address 0; a C function's is the address 0, which no
    /// function has, as Rust lays out <c>Option&lt;extern "C" fn()&gt;</c> (R17); a function value's is the pair of no code and no
    /// environment, the address 0 in its code, which no function value has, as Rust lays out <c>Option&lt;fn()&gt;</c> (section 4, the
    /// owner, 2026-10-30, "Nullable form, as Option", whose cost names "a <c>null</c> niche in a function value"; that the niche is the
    /// code address 0 is the record's assumption there, as Rust's). Null for every other union, which keeps its tag.
    /// </summary>
    public string? Niche(UnionType union) => Types.NonNull(union) switch
    {
        ListType => "inttoptr (i64 1 to ptr)",
        DataType d when IsBlock(d) => "null",
        ClassType { Symbol.Derived: true } => "zeroinitializer", // K6: the pair of the address 0 and no table, as Rust lays out `Option<Rc<dyn Trait>>`
        InterfaceType => "zeroinitializer", // K6: the pair of the address 0 and no table, as for a class with derived classes
        ClassType => "null",
        CFunctionType => "null",
        FunctionType => "zeroinitializer",
        _ => null,
    };

    /// <summary>The IR type of a union with a <see cref="Niche"/>: the function value's pair for a nullable function value, the pair of an instance's address and its table for a nullable class that has derived classes, else an address.</summary>
    public static string NicheIr(UnionType union) => Types.NonNull(union) switch
    {
        FunctionType => "%kz.fn",
        ClassType { Symbol.Derived: true } => "%kz.obj",
        InterfaceType => "%kz.obj",
        _ => "ptr",
    };

    /// <summary>
    /// K6: whether a value of the class's type is the pair of the instance's address and the table of its class (<c>%kz.obj</c>), as Rust
    /// lays out an <c>Rc&lt;dyn Trait&gt;</c>: a class that another class derives from, whose value can be an instance of that one. A
    /// class nothing derives from is the address alone, and its table is known where it is used.
    /// </summary>
    public static bool Fat(ClassSymbol symbol) => symbol.Derived;

    /// <summary>The IR type of the pair of an instance's address and its class's table, declared once.</summary>
    public string Pair()
    {
        if (defined.Add("%kz.obj"))
        {
            module.Global("%kz.obj = type { ptr, ptr }");
        }

        return "%kz.obj";
    }

    /// <summary>The IR type of a value: <see cref="Lower.IrType"/>, a data type's structure or <c>ptr</c> for a block, and a union's structure of its tag and its room, or <c>ptr</c> where it has a <see cref="Niche"/>.</summary>
    public string Ir(KurzType type)
    {
        switch (type)
        {
            case DataType d when IsBlock(d):
                return "ptr";
            case ClassType c:
                return Fat(c.Symbol) ? Pair() : "ptr"; // K2: an instance is the address of its block, K6: with its class's table where a class derives from its type
            case WeakRefType w when Fat(w.Target.Symbol):
                return Pair(); // R3 with K6: the address of the target's block and the table of its class
            case InterfaceType:
                return Pair(); // K6: the address of the instance's block and the table of its class for the interface, as Rust lays out `Rc<dyn Trait>`
            case UnionType u when Niche(u) is not null:
                return NicheIr(u) == "%kz.obj" ? Pair() : NicheIr(u);
            case DataType d:
                {
                    var name = $"%\"d.{Lower.Mangle(d)}\"";
                    if (defined.Add(name))
                    {
                        module.Global($"{name} = type {{ {string.Join(", ", Fields(d).Select(Ir))} }}");
                    }

                    return name;
                }

            case UnionType u:
                {
                    var (size, align) = Room(u);
                    return $"{{ i{TagBits(u).ToString(CultureInfo.InvariantCulture)}, [{(size / align).ToString(CultureInfo.InvariantCulture)} x i{(align * 8).ToString(CultureInfo.InvariantCulture)}] }}";
                }

            default:
                return Lower.IrType(type);
        }
    }

    /// <summary>
    /// The IR type of the block of a data type laid out as a block: the count of the values that hold it, 8 bytes, in front of the
    /// number of the value's type, as Rust's <c>Rc</c> holds its count in front of its value, then the fields (section 4, assumed, as the
    /// owner's answer of 2026-11-01, "Implements section 3", issue 180, comment 6561898721, marks the counting of immutable data).
    /// </summary>
    public string Block(DataSymbol symbol)
    {
        var type = new DataType(symbol, []);
        var name = $"%\"b.{Lower.Mangle(type)}\"";
        if (defined.Add(name))
        {
            module.Global($"{name} = type {{ i64, i32{string.Concat(Fields(type).Select(f => ", " + Ir(f)))} }}");
        }

        return name;
    }

    /// <summary>
    /// Section 3, R3: the classes a <c>weak</c> reference of the module can point at, read before a block is laid out: those that the
    /// program, the runtime and <c>std/</c> write <c>weak</c> before (<see cref="SemanticModel.WeakTargets"/>), each kept as the class its
    /// chain of bases ends in, since the block of a derived class reads as a block of its base (K6), so that every class derived from that
    /// one counts too, and an instance of a generic class as the class it is made of, whose code can name another instance (T19).
    /// </summary>
    public void RegisterWeak(IEnumerable<ClassSymbol> targets) => weakRoots.UnionWith(targets.Select(Root));

    private readonly HashSet<ClassSymbol> weakRoots = new(ReferenceEqualityComparer.Instance);

    private static ClassSymbol Root(ClassSymbol symbol) => symbol.Declared.Chain.Last().Declared;

    /// <summary>
    /// Section 3, R3: whether the block of an instance of the class holds a weak count: only where a <c>weak</c> reference can point at the
    /// class (the owner, 2026-12-23, issue 901, comment 7985093885, "Only where weak is used (Recommended)").
    /// </summary>
    public bool CountsWeak(ClassSymbol symbol) => weakRoots.Contains(Root(symbol));

    /// <summary>The place of the first field in the block of an instance of the class (<see cref="ClassBlock"/>), after its one count or its two.</summary>
    public int FirstField(ClassSymbol symbol) => CountsWeak(symbol) ? 2 : 1;

    /// <summary>
    /// The IR type of the block of an instance of a class (section 3): the count of the references that hold it, then, where a <c>weak</c>
    /// reference can point at the class (<see cref="CountsWeak"/>), the count of the weak ones, one for all the strong ones together, as
    /// Rust lays out an <c>RcBox</c>, then the fields in their order (K1).
    /// </summary>
    public string ClassBlock(ClassSymbol symbol)
    {
        var name = $"%\"c.{symbol.Name}\"";
        if (defined.Add(name))
        {
            module.Global($"{name} = type {{ i64{(CountsWeak(symbol) ? ", i64" : string.Empty)}{string.Concat(symbol.Fields.Select(f => ", " + Ir(f.Type)))} }}");
        }

        return name;
    }

    /// <summary>The width of a union's tag in bits: what the largest number among its cases needs.</summary>
    public int TagBits(UnionType union)
    {
        var largest = union.Cases.Max(Number);
        return largest < 1 << 8 ? 8 : largest < 1 << 16 ? 16 : 32;
    }

    /// <summary>The bytes a value of the type takes and its alignment, as LLVM lays out the IR type.</summary>
    public (int Size, int Align) Measure(KurzType type)
    {
        switch (type)
        {
            case VoidType:
                return (0, 1);
            case DataType d when IsBlock(d):
                return (8, 8);
            case ClassType c:
                return Fat(c.Symbol) ? (16, 8) : (8, 8);
            case WeakRefType w when Fat(w.Target.Symbol):
                return (16, 8);
            case InterfaceType:
                return (16, 8);
            case UnionType u when Niche(u) is not null:
                return NicheIr(u) == "ptr" ? (8, 8) : (16, 8);
            case DataType d:
                return Structure(Fields(d).Select(Measure));
            case UnionType u:
                {
                    var tag = TagBits(u) / 8;
                    var room = Room(u);
                    return Structure([(tag, tag), room]);
                }

            default:
                return (Lower.Size(type), Lower.Align(type));
        }
    }

    /// <summary>
    /// J12: a constant of the union that holds <paramref name="text"/>, a constant of the IR type <paramref name="ir"/>, as the case
    /// <paramref name="c"/>: the case's number as the tag and the value at the room's offset, as <c>MakeUnion</c> stores them, in a
    /// structure of the union's size and alignment, since a constant of the union's own IR type holds no value of another type in its room;
    /// an empty array of the room's item gives the structure the room's alignment and puts the value where the room starts.
    /// </summary>
    public (string Ir, string Text) Fill(UnionType union, KurzType c, string ir, string text)
    {
        var bits = TagBits(union).ToString(CultureInfo.InvariantCulture);
        var (_, align) = Room(union);
        var tail = (Measure(union).Size - RoundUp(TagBits(union) / 8, align) - Measure(c).Size).ToString(CultureInfo.InvariantCulture);
        var room = $"[0 x i{(align * 8).ToString(CultureInfo.InvariantCulture)}]";
        return ($"{{ i{bits}, {room}, {ir}, [{tail} x i8] }}", $"{{ i{bits} {Number(c).ToString(CultureInfo.InvariantCulture)}, {room} zeroinitializer, {ir} {text}, [{tail} x i8] zeroinitializer }}");
    }

    /// <summary>The room of a union: the size of its largest case rounded up to the alignment of its most aligned case, and that alignment.</summary>
    private (int Size, int Align) Room(UnionType union)
    {
        var cases = union.Cases.Select(Measure).ToList();
        var align = cases.Max(c => c.Align);
        var size = cases.Max(c => c.Size);
        return (RoundUp(size, align), align);
    }

    /// <summary>A structure of these members in order, each at the next offset its alignment allows, its size rounded up to its largest alignment.</summary>
    private static (int Size, int Align) Structure(IEnumerable<(int Size, int Align)> members)
    {
        var offset = 0;
        var align = 1;
        foreach (var (size, a) in members)
        {
            offset = RoundUp(offset, a) + size;
            align = Math.Max(align, a);
        }

        return (RoundUp(offset, align), align);
    }

    private static int RoundUp(int value, int align) => (value + align - 1) / align * align;
}
