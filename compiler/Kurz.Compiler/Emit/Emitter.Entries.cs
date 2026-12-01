using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using FunctionType = Kurz.Compiler.Semantics.FunctionType;
using UnionType = Kurz.Compiler.Semantics.UnionType;

namespace Kurz.Compiler.Emit;

/// <summary>
/// J12: the list a keyword's uses fill, laid out as constant data of the module, as Rust's <c>linkme</c> lays out its static array, so that
/// it costs nothing at run time but its bytes (record section 9, Q27 (a); the owner, 2026-12-01, issue 39, comment 7326739204, "Build it
/// as data now"). The list is a block that is never freed, whose count carries the highest bit, as D8's constant of a type without fields
/// does: no count of it changes (the standard library's <c>ListRetain</c> and <c>ListRelease</c>), every list value reads it as held by
/// others (<c>ListShared</c>), so that a write copies it first, and a copy into an actor's heap gives it as it is (<see cref="CopyList"/>).
/// Its entries are the values the checker holds them to (<c>Checker.CheckEntries</c>): a constant (T6), a <c>data</c> value of such
/// values, a plain one written in the list's items and a block a constant of its own with the same mark, a name the use's expansion
/// bound to such a value, and the pair of a lambda's code and no environment for a lambda that captures nothing.
/// </summary>
public sealed partial class Emitter
{
    // J12: the families of the data blocks a list keywords fill can hold as constants, read from the trees before any helper is built
    private HashSet<DataSymbol>? constantFamilies;

    // J12: the item types of the lists keywords fill with entries, by their mangled names
    private HashSet<string>? constantItems;
    private int constantCount;

    /// <summary>An entry's value as constant data: its IR text, written as an operand is, without its type, its type, and the constant it holds, if any.</summary>
    private sealed record Fixed(string Text, KurzType Type, Constant? Value);

    /// <summary>J12: the address of the list's block laid out as constant data, or null for a list no use fills, as <c>[]</c> takes no block.</summary>
    private string EntryList(ListLiteral entries, ListType list)
    {
        if (entries.Items.Count == 0)
        {
            return "null";
        }

        var names = new Dictionary<string, Fixed>(StringComparer.Ordinal);
        var element = Ir(list.Element);
        var items = entries.Items.Select(e => $"{element} {FixedAs(FixedValue(e, names), list.Element, e.Line)}").ToList();
        var count = Number(items.Count);
        var name = $"@\"{unit.Prefix}.entries.{Number(++constantCount)}\"";
        module.Global($"{name} = private unnamed_addr constant {{ i64, i32, i32, [{count} x {element}] }} {{ i64 {Number(long.MinValue)}, i32 {count}, i32 {count}, [{count} x {element}] [{string.Join(", ", items)}] }}");
        return name;
    }

    /// <summary>J12: the value of an entry, or of a part of one, as constant data, with the names its expansion bound before it.</summary>
    private Fixed FixedValue(Expression e, Dictionary<string, Fixed> names)
    {
        var typed = Model.TypeOf(e);
        var type = Sub(typed.Type);
        if (typed.Constant is { } constant)
        {
            return new Fixed(Constant(constant, type, e.Line), type, constant);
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
                    names[name] = new Fixed(FixedAs(bound, declared, value.Line), declared, bound.Value);
                }

                return FixedValue(last.Expression, names);
            case NameExpression n when names.TryGetValue(n.Name, out var named):
                return named;
            case LambdaExpression l when Model.LambdaOf(l).Captures.Count == 0:
                return new Fixed(EmitLambda(l, (FunctionType)type), type, null); // its code's address and no environment, which allocates nothing
            case CallExpression c when Model.CallOf(c) is { Kind: CallKind.DataNew } info:
                return FixedData(c, info, names);
            default:
                throw new InvalidOperationException($"an entry at line {e.Line} needs code at run time: the checker reports it (`keyword-entry-value`)");
        }
    }

    /// <summary>
    /// J12: a <c>data</c> value of constant fields, each the argument bound to its slot or its default (D11): a plain value written in
    /// place, a block a constant of the module whose count carries the mark, then the number of its type and its fields.
    /// </summary>
    private Fixed FixedData(CallExpression c, CallInfo info, Dictionary<string, Fixed> names)
    {
        var type = (DataType)Sub(info.Result);
        if (type.Symbol.Fields.Any(f => f.Body is not null))
        {
            throw Unsupported(c.Line, $"an entry of a list keywords fill of `{type}`, whose fields of its body are computed at run time (J12, D16)");
        }

        var fields = Layout.Fields(type);
        var values = new string?[fields.Count];
        for (var i = 0; i < c.Arguments.Count; i++)
        {
            var slot = info.Binding[i];
            values[slot] = FixedAs(FixedValue(c.Arguments[i].Value, names), fields[slot], c.Arguments[i].Value.Line);
        }

        for (var slot = 0; slot < fields.Count; slot++)
        {
            if (values[slot] is null)
            {
                // D11: the default, read in the file that declares the field, a constant or a `data` value of such values (F12)
                var (written, file) = FieldDefault(type.Symbol, slot);
                var caller = unit;
                unit = file;
                try
                {
                    values[slot] = FixedAs(FixedValue(written, new Dictionary<string, Fixed>(StringComparer.Ordinal)), fields[slot], c.Line);
                }
                finally
                {
                    unit = caller;
                }
            }
        }

        var parts = string.Join(", ", fields.Select((f, i) => $"{Ir(f)} {values[i]}"));
        if (!layout.IsBlock(type))
        {
            return new Fixed(fields.Count == 0 ? "zeroinitializer" : $"{{ {parts} }}", type, null);
        }

        var name = $"@\"{unit.Prefix}.entry.{Number(++constantCount)}\"";
        module.Global($"{name} = private unnamed_addr constant {layout.Block(type.Symbol)} {{ i64 {Number(long.MinValue)}, i32 {Number(layout.Number(type))}{(parts.Length == 0 ? "" : ", " + parts)} }}");
        return new Fixed(name, type, null);
    }

    /// <summary>
    /// J12: the constant <paramref name="value"/> where a <paramref name="to"/> is required, as <see cref="Convert"/> converts a value: the
    /// same text for the same type, a function value of the same moves, a derived block as its base and a <c>T?</c> held through an address;
    /// an integer constant written again in a wider integer or a floating-point type; <c>null</c> as the address no value has, or as the
    /// tag of <c>null</c> with an empty room. Any other conversion, a value into a union's room among them, is <c>not supported</c>.
    /// </summary>
    private string FixedAs(Fixed value, KurzType to, int line)
    {
        var from = value.Type;
        if (Types.Same(from, to) || (from is FunctionType ff && to is FunctionType tf && Types.SameMoves(ff, tf))
            || (from is DataType && to is DataType && Types.Assignable(from, to)))
        {
            return value.Text;
        }

        if (value.Value is IntegerConstant i && (Types.IsInteger(to) || Types.IsFloating(to)))
        {
            return Constant(Types.IsFloating(to) ? new RealConstant((double)i.Value) : i, to, line);
        }

        if (value.Value is RealConstant r && Types.IsFloating(to))
        {
            return Constant(r, to, line);
        }

        if (to is UnionType union && layout.Niche(union) is { } niche)
        {
            return value.Value is NullConstant ? niche : FixedAs(value, Types.NonNull(union)!, line);
        }

        if (to is UnionType tagged && value.Value is NullConstant && tagged.Cases.Any(c => c is NullType))
        {
            // D9: the number of `null` as the tag and an empty room, as MakeUnion stores them
            var ir = Ir(tagged);
            return $"{{ i{Number(layout.TagBits(tagged))} {Number(layout.Number(Types.Null))}, {ir[(ir.IndexOf(", ", StringComparison.Ordinal) + 2)..^2]} zeroinitializer }}";
        }

        throw Unsupported(line, $"an entry of a list keywords fill, {Types.A(from)} where {Types.A(to)} is required, which the build does not lay out as data (J12)");
    }

    /// <summary>
    /// J12: whether a block of the family may be a constant whose count carries the mark, held for ever, which a count's change tests for:
    /// the one value of a type without fields (D8), and a block a list keywords fill holds as data, of the type of its items or of a field
    /// that such a block or value holds.
    /// </summary>
    private bool HoldsConstants(DataSymbol family)
    {
        if (layout.Derived(family).Any(d => Layout.Fields(new DataType(d, [])).Count == 0))
        {
            return true;
        }

        if (constantFamilies is null)
        {
            constantFamilies = new HashSet<DataSymbol>(ReferenceEqualityComparer.Instance);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var list in ConstantLists())
            {
                Holding(list.Element, seen);
            }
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
    /// stands only in a program with a list keywords fill of the same item type.
    /// </summary>
    private string Unmarked(string list, ListType type)
    {
        constantItems ??= ConstantLists().Select(l => Lower.Mangle(l.Element)).ToHashSet(StringComparer.Ordinal);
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
                    constantFamilies!.Add(Family(d.Symbol));
                    types = layout.Derived(Family(d.Symbol)).Select(s => new DataType(s, []));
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
