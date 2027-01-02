using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Emit;

/// <summary>
/// K20, section 4 (issue K1299): a <c>static</c> field whose initial value is no constant, computed at its first read as Rust computes a
/// <c>static</c> of a <c>LazyLock</c>: the field is a global with an entry of the runtime's beside it, whose word each read loads with
/// acquire and, where the global holds the value, compares and goes on; any other read calls the field's own function, kept out of line,
/// which asks the runtime who computes (<c>StaticEntered</c>), runs the code of the initial value and copies what it gives into a heap that
/// no actor owns, each of its counts the mark of a constant held for ever, so that a read shares the value and no thread changes a count.
/// </summary>
public sealed partial class Emitter
{
    /// <summary>K20: the global of each field computed at its first read that the program reads, its entry, and the function a read calls that finds no value.</summary>
    private readonly Dictionary<StaticFieldSymbol, (string Value, string Entry, string Compute)> firstReads = new(ReferenceEqualityComparer.Instance);

    /// <summary>K20: the types of the fields of the program computed at their first read, whose values hold blocks of constants made while the program runs.</summary>
    private List<KurzType> KeptTypes => keptTypes ??= [.. units.SelectMany(u => u.Tree.Statements.OfType<TypeDeclaration>()
        .Where(t => t.Kind is TypeDeclarationKind.Class or TypeDeclarationKind.Actor)
        .SelectMany(t => u.Model.ClassOf(t).StaticFields))
        .Where(s => s.First is not null)
        .Select(s => s.Type)];

    private List<KurzType>? keptTypes;

    /// <summary>
    /// K20: whether the copies being written are of a value that a <c>static</c> field keeps: each block of the copy holds the mark of a
    /// constant in the place of a count, and a string's bytes stand as a literal's, which no value counts.
    /// </summary>
    private bool keeping;

    /// <summary>The end of the name of a function that copies, apart where it copies what a <c>static</c> field keeps.</summary>
    private string ForKept => keeping ? ".kept" : string.Empty;

    /// <summary>The count a block of a copy starts at: one value, or the mark of a constant (<see cref="keeping"/>).</summary>
    private string FirstCount => keeping ? Number(long.MinValue) : "1";

    /// <summary>K20: a read of the field at the line: its value, a constant to every reader, computed before it where no read did.</summary>
    private string EmitFirstRead(StaticFieldSymbol s, KurzType type, int line)
    {
        var (value, entry, compute) = FirstRead(s);
        var stands = fn.Label("static.stands");
        var first = fn.Label("static.first");
        fn.CondBranch(fn.Value($"icmp eq i32 {fn.Value($"load atomic i32, ptr {entry} acquire, align 8")}, 1"), stands, first);
        fn.Block(first);
        fn.Emit($"call void {compute}({Site(line)})");
        fn.Branch(stands);
        fn.Block(stands);
        return Narrowed(fn.Value($"load {Ir(s.Type)}, ptr {value}"), s.Type, type);
    }

    /// <summary>
    /// K20: the global of the field, its entry and the function a read calls that finds no value, made at the first read the build meets. The
    /// function computes the value where the runtime says that this read does, copies it into a heap of its own where it holds a block, and
    /// lets go of what the code gave.
    /// </summary>
    private (string Value, string Entry, string Compute) FirstRead(StaticFieldSymbol s)
    {
        if (firstReads.TryGetValue(s, out var made))
        {
            return made;
        }

        var n = Number(firstReads.Count);
        var type = s.Type;
        firstReads[s] = made = ($"@\"static.value.{n}\"", $"@\"static.entry.{n}\"", $"@\"static.first.{n}\"");
        module.Global($"{made.Value} = internal global {Ir(type)} {Zero(type)}");
        module.Global($"{made.Entry} = internal global {{ i32, ptr, ptr, %kz.str, ptr, ptr, i64 }} {{ i32 0, ptr null, ptr null, %kz.str {NameValue($"{s.Owner.Name}.{s.Name}")}, ptr null, ptr null, i64 0 }}, align 8");
        Helper($"static.first.{n}", "void", ["%kz.str", "i32"], () =>
        {
            var computes = fn.Label("computes");
            var stands = fn.Label("stands");
            fn.CondBranch(fn.Value($"call i1 {RuntimeFunction("StaticEntered")}(ptr {made.Entry}, %kz.str %a0, i32 %a1)"), computes, stands);
            fn.Block(computes);
            var given = fn.Value($"call {Ir(type)} {Instance(s.First!, NoMap)}()");
            if (Counted(type))
            {
                Keep(made.Value, given, type);
            }
            else
            {
                fn.Emit($"store {Ir(type)} {given}, ptr {made.Value}");
            }

            fn.Emit($"call void {RuntimeFunction("StaticLanded")}(ptr {made.Entry})");
            fn.Branch(stands);
            fn.Block(stands);
            fn.Return(null);
        }, "noinline", "cold");
        return made;
    }

    /// <summary>K20: the value <paramref name="given"/> copied into the global <paramref name="place"/> as constants of a heap of its own (<see cref="keeping"/>), and let go of.</summary>
    private void Keep(string place, string given, KurzType type)
    {
        keeping = true;
        try
        {
            CrossInto(place, given, type, null, fn.Value($"call ptr {RuntimeFunction("StaticHeapNew")}()"));
        }
        finally
        {
            keeping = false;
        }

        Release(given, type);
    }

    /// <summary>
    /// K20: before a wait at the line, the runtime's test that no <c>static</c> field is being computed by the code that runs, which only
    /// computes (<c>StaticWaits</c>): the checker refuses a wait that a path of calls leads to, and the runtime one that a call through an
    /// interface, a function value or a <c>virtual</c> method reaches. The test stands only in a program with such a field.
    /// </summary>
    private void EmitStaticWaits(int line)
    {
        if (KeptTypes.Count > 0)
        {
            EmitStaticWaits(Site(line));
        }
    }

    /// <summary>The test of <see cref="EmitStaticWaits(int)"/> at a place known when the program runs, its file and its line: that of a call to an actor behind an interface (U1).</summary>
    private void EmitStaticWaits(string site)
    {
        if (KeptTypes.Count > 0)
        {
            fn.Emit($"call void {RuntimeFunction("StaticWaits")}({site})");
        }
    }

    /// <summary>The type and those of the parts a value of it holds that a <c>static</c> field keeps: a list's items, a map's entries, a data value's fields and a union's cases.</summary>
    private IEnumerable<KurzType> Within(KurzType type, HashSet<string> seen)
    {
        if (!seen.Add(Lower.Mangle(type)))
        {
            return [];
        }

        IEnumerable<KurzType> parts = type switch
        {
            ListType l => [l.Element],
            MapType m => [m.Key, m.Value],
            Semantics.UnionType u => u.Cases,
            DataType d when layout.IsBlock(d) => layout.Derived(Family(d)).SelectMany(Layout.Fields),
            DataType d => Layout.Fields(d),
            _ => [],
        };
        return parts.SelectMany(p => Within(p, seen)).Prepend(type);
    }
}
