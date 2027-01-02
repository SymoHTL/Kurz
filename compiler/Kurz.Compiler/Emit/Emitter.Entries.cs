using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using FunctionType = Kurz.Compiler.Semantics.FunctionType;
using UnionType = Kurz.Compiler.Semantics.UnionType;

namespace Kurz.Compiler.Emit;

/// <summary> J12: the list a keyword's uses fill, laid out as constant data of the module, as Rust's <c>linkme</c> lays out its static
/// array, so that it costs nothing at run time but its bytes (record section 9). The list is a block that is never freed, whose
/// count carries the highest bit, as D8's constant of a type without fields does: no count of it changes (the standard library's
/// <c>ListRetain</c> and <c>ListRelease</c>), every list value reads it as held by others (<c>ListShared</c>), so that a write copies it
/// first, and a copy into an actor's heap gives it as it is (<see cref="CopyList"/>). Its entries are the values the checker holds them to
/// (<c>Checker.CheckEntries</c>): a constant (T6), a <c>data</c> value of such values, a plain one written in the list's items and a block
/// a constant of its own with the same mark, a name the use's expansion bound to such a value, and the pair of a lambda's code and no
/// environment for a lambda that captures nothing.
/// </summary>
public sealed partial class Emitter
{
    // J12: the families of the data blocks a list keywords fill can hold as constants, read from the trees before any helper is built
    private HashSet<DataType>? constantFamilies;

    // J12: the item types of the lists keywords fill with entries, by their mangled names
    private HashSet<string>? constantItems;
    private int constantCount;

    // J12: the line of the use whose entry is laid out, which a function its entry makes is queued with and a refusal of its entry names
    private int entryLine;

    /// <summary>
    /// An entry's value as constant data: its IR text, written as an operand is, without its type, its type, the constant it holds, if any,
    /// and the IR type of the text where it is not the type's own but a structure of the same layout (<see cref="Layout.Fill"/>).
    /// </summary>
    private sealed record Fixed(string Text, KurzType Type, Constant? Value, string? Shape = null);

    /// <summary>J12: a constant as an operand is written, its IR type and its text.</summary>
    private readonly record struct Laid(string Ir, string Text);

    /// <summary>J12: the address of the list's block laid out as constant data, or null for a list no use fills, as <c>[]</c> takes no block.</summary>
    private string EntryList(ListLiteral entries, ListType list)
    {
        if (entries.Items.Count == 0)
        {
            return "null";
        }

        // T19, T34: an item type the emitter does not lay out, one whose fields name it with ever larger type arguments, is `not supported`
        // at the first use, as it is where code makes or lays out a value of it
        RequireSupported(list.Element, entries.Items[0].Line);
        var names = new Dictionary<string, Fixed>(StringComparer.Ordinal);
        var element = Ir(list.Element);
        var items = entries.Items.Select(e =>
        {
            entryLine = e.Line;
            return FixedAs(FixedValue(e, names), list.Element, e.Line);
        }).ToList();
        var count = Number(items.Count);
        var name = $"@\"{unit.Prefix}.entries.{Number(++constantCount)}\"";

        // an item laid out as a structure of the item's layout and another IR type makes the items a structure of their types, which LLVM
        // lays out as the array of items, each item as large and as aligned as the item type
        var (type, text) = items.All(i => i.Ir == element)
            ? ($"[{count} x {element}]", $"[{string.Join(", ", items.Select(i => $"{element} {i.Text}"))}]")
            : ($"{{ {string.Join(", ", items.Select(i => i.Ir))} }}", $"{{ {string.Join(", ", items.Select(i => $"{i.Ir} {i.Text}"))} }}");
        module.Global($"{name} = private unnamed_addr constant {{ i64, i32, i32, {type} }} {{ i64 {Number(long.MinValue)}, i32 {count}, i32 {count}, {type} {text} }}");
        return name;
    }

    /// <summary>J12: the IR type of a constant laid out for a <paramref name="type"/>, where it is not the type's own.</summary>
    private string? Shape(Laid laid, KurzType type) => laid.Ir == Ir(type) ? null : laid.Ir;

    /// <summary>J12: the value of an entry, or of a part of one, as constant data, with the names its expansion bound before it.</summary>
    private Fixed FixedValue(Expression e, Dictionary<string, Fixed> names)
    {
        var typed = Model.TypeOf(e);
        var type = Sub(typed.Type);
        if (typed.Constant is { } constant)
        {
            return new Fixed(Constant(constant, type, entryLine), type, constant); // a refusal of an entry stands at its use's line (J12)
        }

        switch (e)
        {
            case KeywordExpression { Expansion.Statements: [.., ExpressionStatement last] } k:
                foreach (var s in k.Expansion.Statements.SkipLast(1))
                {
                    var (node, name, value) = s switch
                    {
                        VariableDeclaration { Value: { } v } d => ((object)d, d.Name, v),
                        AssignOrDeclare a => (a, a.Name, a.Value),
                        _ => throw new InvalidOperationException($"an entry at line {e.Line} binds no name before its value: the checker reports it (`keyword-entry-value`)"),
                    };
                    var bound = FixedValue(value, names);
                    var declared = Sub(Model.DeclarationOf(node).Type);
                    var laid = FixedAs(bound, declared, entryLine);
                    names[name] = new Fixed(laid.Text, declared, bound.Value, Shape(laid, declared));
                }

                return FixedValue(last.Expression, names);
            case NameExpression n when names.TryGetValue(n.Name, out var named):
                return named;
            case LambdaExpression l when Model.LambdaOf(l).Captures.Count == 0:
                {
                    // its code's address and no environment, which allocates nothing; the function is queued with the line of the use whose
                    // entry made it, which a guarded side in its code carries (T40, R18), not the line of the list's declaration
                    var outer = origin;
                    origin = entryLine;
                    try
                    {
                        return new Fixed(EmitLambda(l, (FunctionType)type), type, null);
                    }
                    finally
                    {
                        origin = outer;
                    }
                }
            case CallExpression c when Model.CallOf(c) is { Kind: CallKind.DataNew } info:
                return FixedData(c, info, names);
            default:
                throw new InvalidOperationException($"an entry at line {e.Line} needs code at run time: the checker reports it (`keyword-entry-value`)");
        }
    }

    /// <summary>
    /// J12: a <c>data</c> value of constant fields, each the argument bound to its slot or its default (D11), and each field of its body
    /// the constant its initializer folds to, which the checker read (D16, <c>Checker.FoldBody</c>): a plain value written in place, a
    /// block a constant of the module whose count carries the mark, then the number of its type and its fields.
    /// </summary>
    private Fixed FixedData(CallExpression c, CallInfo info, Dictionary<string, Fixed> names)
    {
        var type = (DataType)Sub(info.Result);
        RequireSupported(type, entryLine); // D6, T19: a case of the item type the emitter does not lay out, at the use of the entry that makes it
        var fields = Layout.Fields(type);
        var slots = Enumerable.Range(0, fields.Count).Where(i => type.Symbol.Fields[i].Body is null).ToList(); // D16: no slot gives a field of the body
        var values = new Laid?[fields.Count];
        for (var i = 0; i < c.Arguments.Count; i++)
        {
            var field = slots[info.Binding[i]];
            values[field] = FixedAs(FixedValue(c.Arguments[i].Value, names), fields[field], entryLine);
        }

        for (var slot = 0; slot < slots.Count; slot++)
        {
            if (values[slots[slot]] is null)
            {
                // D11: the default, read in the file that declares the field, a constant or a `data` value of such values (F12)
                var (written, file) = FieldDefault(type.Symbol, slot);
                var caller = unit;
                unit = file;
                try
                {
                    values[slots[slot]] = FixedAs(FixedValue(written, new Dictionary<string, Fixed>(StringComparer.Ordinal)), fields[slots[slot]], entryLine);
                }
                finally
                {
                    unit = caller;
                }
            }
        }

        var folded = Model.FoldedBodyOf(c);
        for (var i = 0; i < fields.Count; i++)
        {
            if (values[i] is null)
            {
                // a default of another file that makes a value with a body: the checker of the entry's file folds the bodies its calls make
                // alone, so the build says `not supported` at the use, a limit of the build (J12; assumed: the build's reading)
                var (value, read) = folded.TryGetValue(type.Symbol.Fields[i].Name, out var f) ? f : throw Unsupported(entryLine, $"an entry of a list keywords fill of `{type}`, whose fields of its body are computed at run time (J12, D16)");
                values[i] = FixedAs(new Fixed(Constant(value, Sub(read), entryLine), Sub(read), value), fields[i], entryLine);
            }
        }

        var laid = values.Select(v => v!.Value).ToList();
        var parts = string.Join(", ", laid.Select(v => $"{v.Ir} {v.Text}"));
        var shaped = laid.Where((v, i) => v.Ir != Ir(fields[i])).Any();
        if (!layout.IsBlock(type))
        {
            return new Fixed(fields.Count == 0 ? "zeroinitializer" : $"{{ {parts} }}", type, null, shaped ? $"{{ {string.Join(", ", laid.Select(v => v.Ir))} }}" : null);
        }

        // a field laid out as a structure of its layout and another IR type makes the block a structure of the same layout (Layout.Block)
        var block = shaped ? $"{{ i64, i32{string.Concat(laid.Select(v => ", " + v.Ir))} }}" : layout.Block(type);
        var name = $"@\"{unit.Prefix}.entry.{Number(++constantCount)}\"";
        module.Global($"{name} = private unnamed_addr constant {block} {{ i64 {Number(long.MinValue)}, i32 {Number(layout.Number(type))}{(parts.Length == 0 ? "" : ", " + parts)} }}");
        return new Fixed(name, type, null);
    }

    /// <summary> J12: the constant <paramref name="value"/> where a <paramref name="to"/> is required, as <see cref="Convert"/> converts a value: the
    /// same text for the same type, a function value of the same moves, a derived block as its base and a <c>T?</c> held through an address; an
    /// integer constant written again in a wider integer or a floating-point type; <c>null</c> as the address no value has, or as the tag of
    /// <c>null</c> with an empty room; a value of a case of a union that keeps its tag as the case's number and the value in the room (<see
    /// cref="Layout.Fill"/>). Any other conversion, a union into another, is <c>not supported</c>.
    /// </summary>
    private Laid FixedAs(Fixed value, KurzType to, int line)
    {
        var from = value.Type;
        if (Types.Same(from, to) || (from is FunctionType ff && to is FunctionType tf && Types.SameMoves(ff, tf))
            || (from is DataType && to is DataType && Types.Assignable(from, to)))
        {
            return new Laid(value.Shape ?? Ir(to), value.Text);
        }

        if (value.Value is IntegerConstant i && (Types.IsInteger(to) || Types.IsFloating(to)))
        {
            return new Laid(Ir(to), Constant(Types.IsFloating(to) ? new RealConstant((double)i.Value) : i, to, line));
        }

        if (value.Value is RealConstant r && Types.IsFloating(to))
        {
            return new Laid(Ir(to), Constant(r, to, line));
        }

        if (to is UnionType union && layout.Niche(union) is { } niche)
        {
            return new Laid(Ir(union), value.Value is NullConstant ? niche : FixedAs(value, Types.NonNull(union)!, line).Text);
        }

        if (to is UnionType tagged && value.Value is NullConstant && tagged.Cases.Any(c => c is NullType))
        {
            // D9: the number of `null` as the tag and an empty room, as MakeUnion stores them
            var ir = Ir(tagged);
            return new Laid(ir, $"{{ i{Number(layout.TagBits(tagged))} {Number(layout.Number(Types.Null))}, {ir[(ir.IndexOf(", ", StringComparison.Ordinal) + 2)..^2]} zeroinitializer }}");
        }

        if (to is UnionType cases && from is not UnionType && Types.CasesFor(from, cases.Cases).SingleOrDefault() is { } held and not NullType and not Semantics.VoidType)
        {
            // D9: the number of the case as the tag and the value in the room, as MakeUnion stores them, the case read as Convert reads it
            var laid = FixedAs(value, held, line);
            var (ir, text) = layout.Fill(cases, held, laid.Ir, laid.Text);
            return new Laid(ir, text);
        }

        throw Unsupported(line, $"an entry of a list keywords fill, {Types.A(from)} where {Types.A(to)} is required, which the build does not lay out as data (J12)");
    }

    /// <summary>
    /// J12: whether a block of the family may be a constant whose count carries the mark, held for ever, which a count's change tests for:
    /// the one value of a type without fields (D8), a block a list keywords fill holds as data, of the type of its items or of a field
    /// that such a block or value holds, and a block that a <c>static</c> field computed at its first read holds (K20).
    /// </summary>
    private bool HoldsConstants(DataType family)
    {
        if (layout.Derived(family).Any(d => Layout.Fields(d).Count == 0))
        {
            return true;
        }

        if (constantFamilies is null)
        {
            constantFamilies = [];
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var list in ConstantLists())
            {
                Holding(list.Element, seen);
            }

            var within = new HashSet<string>(StringComparer.Ordinal);
            constantFamilies.UnionWith(KeptTypes.SelectMany(t => Within(t, within)).OfType<DataType>().Where(layout.IsBlock).Select(Family));
        }

        return constantFamilies.Contains(family);
    }

    /// <summary>J12: the type of each list keywords fill with entries in the program, which the module holds as constant data.</summary>
    private IEnumerable<ListType> ConstantLists() => units.SelectMany(u => u.Tree.Statements.OfType<VariableDeclaration>()
        .Where(v => v is { Filled: true, Value: ListLiteral { Items.Count: > 0 } })
        .Select(v => u.Model.DeclarationOf(v).Type)
        .OfType<ListType>());

    /// <summary>
    /// J12, U12: the list a loop that takes it empties the places of: a copy where it is constant data, which nothing writes, each item's
    /// block held once more by the copy, as a write to a list other values hold copies it first (M3); any other list as it is. The test
    /// stands only in a program with a list of the same item type that keywords fill or a <c>static</c> field computed at its first read holds (K20).
    /// </summary>
    private string Unmarked(string list, ListType type)
    {
        var within = new HashSet<string>(StringComparer.Ordinal);
        constantItems ??= ConstantLists().Concat(KeptTypes.SelectMany(t => Within(t, within)).OfType<ListType>()).Select(l => Lower.Mangle(l.Element)).ToHashSet(StringComparer.Ordinal);
        if (!constantItems.Contains(Lower.Mangle(type.Element)))
        {
            return list;
        }

        var slot = fn.Alloca("ptr", "taken");
        var asked = fn.Alloca("i64", "asked");
        var some = fn.Label("some");
        var constant = fn.Label("constant");
        var held = fn.Label("held");
        fn.Emit($"store ptr {list}, ptr {slot}");
        fn.CondBranch(fn.Value($"icmp eq ptr {list}, null"), held, some);
        fn.Block(some);
        fn.CondBranch(fn.Value($"icmp slt i64 {fn.Value($"load i64, ptr {list}")}, 0"), constant, held);
        fn.Block(constant);
        var copied = fn.Value($"call ptr {StdFunction("ListCopy")}(ptr {list}, i64 {ItemSize(type.Element)}, ptr {asked})"); // which leaves the constant's count as it is
        Refused(fn.Value($"icmp eq ptr {copied}, null"), asked);
        if (Counted(type.Element))
        {
            EachItem(copied, type.Element, item => Retain(item, type.Element)); // the copy holds the items' blocks too
        }

        fn.Emit($"store ptr {copied}, ptr {slot}");
        fn.Branch(held);
        fn.Block(held);
        return fn.Value($"load ptr, ptr {slot}");
    }

    /// <summary>J12: the families of the blocks a value of the type holds, it, its derived types and their fields, into <see cref="constantFamilies"/>.</summary>
    private void Holding(KurzType type, HashSet<string> seen)
    {
        switch (type)
        {
            case DataType d when seen.Add(Lower.Mangle(d)):
                IEnumerable<DataType> types = [d];
                if (layout.IsBlock(d))
                {
                    constantFamilies!.Add(Family(d));
                    types = layout.Derived(Family(d));
                }

                foreach (var field in types.SelectMany(Layout.Fields))
                {
                    Holding(field, seen);
                }

                break;
            case UnionType u:
                foreach (var c in u.Cases)
                {
                    Holding(c, seen);
                }

                break;
        }
    }
}
