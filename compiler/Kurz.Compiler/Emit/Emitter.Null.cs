using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using UnionType = Kurz.Compiler.Semantics.UnionType;
using VoidType = Kurz.Compiler.Semantics.VoidType;

namespace Kurz.Compiler.Emit;

/// <summary>
/// Chapter 4: a <c>T?</c> is the union <c>T | null</c>, laid out as every union is, its <c>null</c> a case of no size, or of a list or a
/// block the address alone, its <c>null</c> an address no value has (<see cref="Layout.Niche"/>) (N1); a read the
/// checker found known not null is the value of the case <c>T</c> (N3); <c>x == null</c> tests the case (N3), <c>a ?? b</c> runs
/// <c>b</c> only where <c>a</c> is null (N4), and a chain of <c>?.</c> reads each member only where the value before it is not null (N5).
/// </summary>
public sealed partial class Emitter
{
    /// <summary>N3: a value read from a place of the type <paramref name="stored"/> as <paramref name="type"/>: where the place is nullable and the read is not, the value without its <c>null</c>.</summary>
    private string Narrowed(string value, KurzType stored, KurzType type) =>
        !Types.Same(stored, type) && stored is UnionType union && Types.NonNull(union) is not null ? WithoutNull(value, union) : value;

    /// <summary>N3: the place of a variable as the type the checker read at <paramref name="n"/> (<see cref="NarrowedPlace(string, KurzType, KurzType, int)"/>).</summary>
    private string NarrowedPlace(NameExpression n) => NarrowedPlace(Place(Model.VariableOf(n), n.Line), Sub(Model.VariableOf(n).Type), TypeOf(n), n.Line).Place;

    /// <summary>
    /// N3: a place of the type <paramref name="stored"/> read as <paramref name="type"/>, and the type it holds: where the place is
    /// nullable and the read is not, the room of its case, which is the place itself where the union has a niche, and that case; where
    /// the type it makes nullable is a union, whose cases keep their numbers in the same room (<see cref="WithoutNull"/>), the place
    /// itself and that union.
    /// </summary>
    private (string Place, KurzType Type) NarrowedPlace(string place, KurzType stored, KurzType type, int line)
    {
        if (Types.Same(stored, type) || stored is not UnionType union || Types.NonNull(union) is not { } inner)
        {
            return (place, stored);
        }

        if (layout.Niche(union) is not null)
        {
            return (place, inner);
        }

        if (inner is UnionType { Named: null } cases)
        {
            return Ir(union) == Ir(cases) ? (place, inner) : throw Unsupported(line, $"the place of {Types.A(union)} read as {Types.A(cases)} by `&x` or by a `mut` member of a list or a map, whose tags differ in width (N1, N3, R10, M5)");
        }

        return (fn.Value($"getelementptr {Ir(union)}, ptr {place}, i32 0, i32 1"), inner);
    }

    /// <summary> N1: a value of <paramref name="inner"/> as a value of its nullable type: the case of its type, and of a union each of
    /// its cases as the same case of the nullable union, whose tag holds the same number of the case's type (section 4), the value itself
    /// where the two are laid out alike.
    /// </summary>
    private string WithNull(UnionType nullable, KurzType inner, string value, int line)
    {
        if (inner is not UnionType { Named: null } cases)
        {
            return MakeUnion(nullable, inner, value); // D23: a named union is one case of its nullable type
        }

        return Ir(nullable) == Ir(cases) ? value : ConvertUnion(value, cases, nullable, line);
    }

    /// <summary>
    /// N3: a value of a nullable type known not null, as the type it makes nullable: the value of its case, and of a nullable union the
    /// union of its other cases, each with the same number in its tag, the value itself where the two are laid out alike.
    /// </summary>
    private string WithoutNull(string value, UnionType nullable)
    {
        var inner = Types.NonNull(nullable)!;
        if (inner is not UnionType { Named: null } cases)
        {
            return Payload(value, nullable, inner); // D23: a named union is one case of its nullable type
        }

        if (Ir(nullable) == Ir(cases))
        {
            return value;
        }

        var result = fn.Alloca(Ir(cases), "union");
        var done = fn.Label("narrowed");
        ByCase(Tag(value, nullable), nullable, cases.Cases, c =>
        {
            fn.Emit($"store {Ir(cases)} {MakeUnion(cases, c, c is VoidType ? null : Payload(value, nullable, c))}, ptr {result}");
            fn.Branch(done);
        });
        fn.Block(done);
        return fn.Value($"load {Ir(cases)}, ptr {result}");
    }

    /// <summary>A value made where it is read, for a place that holds it: counted once more, since what it was read from keeps its own count.</summary>
    private string Retained(string value, KurzType type)
    {
        if (Counted(type))
        {
            Retain(value, type);
        }

        return value;
    }

    /// <summary>N3: <c>x == null</c>, and <c>x != null</c> turned around: whether the value is of the case <c>null</c>.</summary>
    private string EmitNullTest(Expression other, bool isNull)
    {
        var union = (UnionType)TypeOf(other);
        var test = IsCase(Tag(EmitPath(other), union), union, Types.Null);
        return isNull ? test : fn.Value($"xor i1 {test}, true");
    }

    /// <summary>
    /// N4: <c>a ?? b</c>, a value of its own that the caller makes a temporary of: the value of <c>a</c>'s case where it is not null,
    /// counted once more, since <c>a</c> keeps its count to the end of its statement, and <c>b</c> otherwise, which runs only there and
    /// lets go of what it makes there.
    /// </summary>
    private string EmitCoalesce(BinaryExpression b, KurzType type)
    {
        var leftType = (UnionType)TypeOf(b.Left);
        var left = EmitExpression(b.Left);
        var slot = fn.Alloca(Ir(type), "coalesce");
        var value = fn.Label("value");
        var other = fn.Label("other");
        var done = fn.Label("coalesced");
        fn.CondBranch(IsCase(Tag(left, leftType), leftType, Types.Null), other, value);
        fn.Block(value);
        var inner = Types.NonNull(leftType)!;
        var kept = Types.Same(type, leftType) ? Retained(left, leftType) : Convert(Retained(WithoutNull(left, leftType), inner), inner, type, b.Line);
        fn.Emit($"store {Ir(type)} {kept}, ptr {slot}");
        fn.Branch(done);
        fn.Block(other);
        InBranch(type, () => fn.Emit($"store {Ir(type)} {Convert(Owned(b.Right), TypeOf(b.Right), type, b.Right.Line)}, ptr {slot}"));
        fn.Branch(done);
        fn.Block(done);
        return fn.Value($"load {Ir(type)}, ptr {slot}");
    }

    /// <summary>
    /// N5: a member of a chain of <c>?.</c>, a value of its own that the caller makes a temporary of: <c>null</c> where the value it is
    /// read from is null, which stops the rest of the chain, and otherwise the member of that value's case, of its own type
    /// <paramref name="member"/>, made a value of the chain's nullable type. Without <paramref name="retain"/> the member is borrowed from
    /// the value it was read from, for a <c>mut</c> call on its place (<see cref="EmitChainCall"/>), so that the call finds a list or a map
    /// no other value holds and changes it where it is (M3, issue K630).
    /// </summary>
    private string EmitChainMember(MemberAccess m, KurzType member, UnionType result, bool retain = true)
    {
        var targetType = (UnionType)TypeOf(m.Target);
        var inner = Types.NonNull(targetType)!;
        var target = EmitPath(m.Target);
        var slot = fn.Alloca(Ir(result), "chain");
        var read = fn.Label("read");
        var stop = fn.Label("stop");
        var done = fn.Label("chained");
        fn.CondBranch(IsCase(Tag(target, targetType), targetType, Types.Null), stop, read);
        fn.Block(stop);
        fn.Emit($"store {Ir(result)} {MakeUnion(result, Types.Null, "zeroinitializer")}, ptr {slot}");
        fn.Branch(done);
        fn.Block(read);
        InBranch(result, () =>
        {
            var payload = Payload(target, targetType, inner);
            var (from, held) = Plain(payload, inner); // H8: `key?.Count` of a secret list
            var value = MemberOf(m, () => from, held, member);
            var owned = retain && Counted(member) && !Take(value) ? Retained(value, member) : value;
            fn.Emit($"store {Ir(result)} {Convert(owned, member, result, m.Line)}, ptr {slot}");
        });
        fn.Branch(done);
        fn.Block(done);
        return fn.Value($"load {Ir(result)}, ptr {slot}");
    }

    // N5: while a call after `?.` or `?[` is emitted, the value it is called on, and of a `mut` call the place it changes, taken when the call takes it
    private readonly Dictionary<ChainValue, string> chainPayloads = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<ChainValue, Func<PlaceBlocks?, string>> chainPlaces = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// N5: a call after <c>?.</c> or <c>?[</c>, a value of its own that the caller makes a temporary of, none of a <c>void</c> call:
    /// <c>null</c> where the value before it is null, its arguments not run, which stops the rest of the chain, and otherwise the call it
    /// is read as on that value's case, its result made a value of the chain's nullable type. A call that changes its receiver tests the
    /// place the chain names in place, a variable, a path of fields, an item of a list or an entry of a map, holding no count of its
    /// value, and takes the place where the call takes it, after its arguments (M3, issue K891), an item's or an entry's in a block
    /// no other value holds (<see cref="ItemPlace"/>, <see cref="EntryPlace"/>), so that a list or a map no other value holds is changed
    /// where it is, as Rust's <c>get_mut</c> reaches it; the index or the key runs once, before the arguments. A place held without a count is
    /// that one alone: N9 makes such a call on a path a call can change, whose arguments run a call, <c>nullable-unchecked</c>. Every other call is made on the value the chain's target gave,
    /// kept as the value before the dot of any call is (<see cref="EmitDataMethodCall"/>): one read through a field of an instance holds a
    /// count of its own to the end of its statement (<c>InstanceField</c>, K2), so that an argument that sets the field to <c>null</c>
    /// frees nothing the call reads (the line <c>chain-receiver-fenced</c> of the fenced program), and one read from a variable or a path
    /// of data fields from one is held, a change of it in the arguments being <c>changed-while-held</c> (M7).
    /// </summary>
    private string? EmitChainCall(CallExpression c, ChainCall chain)
    {
        var target = Unwrap(((MemberAccess)Unwrap(c.Callee)).Target);
        var result = TypeOf(c) as UnionType;
        var own = TypeOf(chain.Call);
        var slot = result is null ? null : fn.Alloca(Ir(result), "chain");
        var read = fn.Label("read");
        var stop = fn.Label("stop");
        var done = fn.Label("chained");
        var stored = (UnionType)TypeOf(target);
        string value;
        Func<PlaceBlocks?, string>? place = null;
        var way = !chain.Place ? null : target switch
        {
            IndexExpression reached when StandsInValue(reached.Target) => reached.Target,
            MemberAccess when StandsInValue(target) => target, // issue K1303
            _ => null,
        };
        if (way is not null)
        {
            IndexesHeld(ItemSteps(way)); // M5: the way to what the call changes, or to the list or the map that holds it, which the call takes after its arguments
        }

        if (chain.Place && target is IndexExpression { Target: var map } entry && TypeOf(map) is MapType mapType)
        {
            var key = Convert(EmitExpression(entry.Index), TypeOf(entry.Index), mapType.Key, entry.Index.Line);
            var at = "";
            InRegion(() => at = fn.Value($"call ptr {EntryPeek(mapType)}(ptr {EmitPath(map)}, {Ir(mapType.Key)} {key})")); // a map an instance holds, held for this read alone: the call changes it where its field alone holds it
            var found = fn.Label("found");
            fn.CondBranch(fn.Value($"icmp eq ptr {at}, null"), stop, found);
            fn.Block(found);
            value = AsResult(stored, mapType.Value, fn.Value($"load {Ir(mapType.Value)}, ptr {at}"), entry.Line);
            place = within =>
            {
                var holder = CollectionPlace(map, within?.Around());
                var own = fn.Value($"call ptr {EntryPlace(mapType)}(ptr {holder}, {Ir(mapType.Key)} {key})");
                StandsIn(within, map, holder, mapType);
                return SteppedPlace(within, map, own, mapType.Value, TypeOf(chain.Receiver), entry.Line);
            };
        }
        else if (chain.Place && target is IndexExpression { Target: var list } item && TypeOf(list) is ListType listType)
        {
            var (position, borrowed) = ("", "");
            InRegion(() =>
            {
                var items = EmitPath(list); // a list an instance holds, held for this read alone: the call changes it where its field alone holds it
                position = ItemPosition(items, item);
                borrowed = ListItem(items, position, listType);
            });
            value = borrowed;
            place = within =>
            {
                var holder = CollectionPlace(list, within?.Around());
                var own = fn.Value($"call ptr {ItemPlace(listType)}(ptr {holder}, i64 {position})");
                StandsIn(within, list, holder, listType);
                return SteppedPlace(within, list, own, listType.Element, TypeOf(chain.Receiver), item.Line);
            };
        }
        else if (chain.Place)
        {
            // issue K630: after a member of the chain, `cfg?.Items`, the place holds the member's own type, which the chain made nullable,
            // and the member is borrowed for the test of `null`, so that the call changes a list no temporary holds
            KurzType held = stored;
            if (target is MemberAccess member && Model.IsChainMember(member, out var memberType))
            {
                held = Sub(memberType);
                value = Read(() => EmitChainMember(member, held, stored, retain: false));
            }
            else
            {
                value = Read(() => InstanceFieldPlace(target) is { } field ? fn.Value($"load {Ir(stored)}, ptr {field}") : EmitPath(target));
            }

            // what stands on a longer way is held for this read alone: the call changes it where its place alone holds it
            string Read(Func<string> borrowed)
            {
                var there = "";
                if (way is null)
                {
                    return borrowed();
                }

                InRegion(() => there = borrowed());
                return there;
            }

            place = within => SteppedPlace(within, target, CollectionPlace(target, within), held, TypeOf(chain.Receiver), target.Line);
        }
        else
        {
            value = EmitExpression(target);
        }

        fn.CondBranch(IsCase(Tag(value, stored), stored, Types.Null), stop, read);
        fn.Block(stop);
        if (slot is not null)
        {
            fn.Emit($"store {Ir(result!)} {MakeUnion(result!, Types.Null, "zeroinitializer")}, ptr {slot}");
        }

        fn.Branch(done);
        fn.Block(read);
        chainPayloads[chain.Receiver] = WithoutNull(value, stored);
        if (place is not null)
        {
            chainPlaces[chain.Receiver] = place;
        }

        InBranch(own, () =>
        {
            if (slot is null)
            {
                EmitCall(chain.Call);
                return;
            }

            var made = EmitExpression(chain.Call);
            var owned = Counted(own) && !Take(made) ? Retained(made, own) : made;
            fn.Emit($"store {Ir(result!)} {Convert(owned, own, result!, c.Line)}, ptr {slot}");
        });
        chainPayloads.Remove(chain.Receiver);
        chainPlaces.Remove(chain.Receiver);
        fn.Branch(done);
        fn.Block(done);
        if (way is not null)
        {
            IndexesDone(way);
        }

        return slot is null ? null : fn.Value($"load {Ir(result!)}, ptr {slot}");
    }

    /// <summary>
    /// Issue K1148: the block of the list or the map at <paramref name="holder"/>, in which a place of a call stands, put into
    /// <paramref name="within"/> where code the call runs can change or replace it: where <paramref name="path"/>, the way to it, starts
    /// at a <c>mut</c> parameter or passes a field of an instance. Nothing else reaches the list of a variable of the function, which
    /// stays without a count of the call's.
    /// </summary>
    private void StandsIn(PlaceBlocks? within, Expression path, string holder, KurzType type)
    {
        if (within is not null && ReachedByOthers(path))
        {
            StandsOn(within, () => fn.Value($"load ptr, ptr {holder}"), type, last: true);
        }
    }

    /// <summary>Whether the place at the end of the path can be reached by code that a call of the function runs: from a <c>mut</c> parameter, or through a field of an instance.</summary>
    private bool ReachedByOthers(Expression path) =>
        ValueRoot(path) is not NameExpression n || Model.IsImplicitField(n, out _, out _) || Model.VariableOf(n) is { Kind: VariableKind.Parameter, Mut: true };

    /// <summary>What a path of fields of <c>data</c> values and of items of lists starts from: a variable, or the read of a field of an instance among others.</summary>
    private Expression ValueRoot(Expression path)
    {
        var root = Unwrap(path);
        while (root is MemberAccess or IndexExpression { Conditional: false, Index: not RangeExpression })
        {
            var from = root is MemberAccess m ? m.Target : ((IndexExpression)root).Target;
            var held = Types.NonNull(TypeOf(from)) ?? TypeOf(from);
            if (held is not DataType && !(root is IndexExpression && held is ListType))
            {
                break;
            }

            root = Unwrap(from);
        }

        return root;
    }

    /// <summary>
    /// N5: <c>xs?[i]</c>, a value of its own that the caller makes a temporary of: <c>null</c> where the list is null, which stops the
    /// rest of the chain, and otherwise its item at the index, counted once more, or a <c>weak</c> item's read (R3), made a value of the chain's nullable type; the index
    /// runs only where the list is not null, as C#'s <c>?[]</c> runs it. The list is read without a count of its own past the index:
    /// an index that changes it, <c>names?[Pop(mut names)]</c>, is the checker's <c>changed-while-held</c> (M7).
    /// </summary>
    private string EmitConditionalIndex(IndexExpression i, UnionType result)
    {
        var targetType = (UnionType)TypeOf(i.Target);
        var list = (ListType)Types.NonNull(targetType)!;
        var target = EmitPath(i.Target);
        var slot = fn.Alloca(Ir(result), "chain");
        var read = fn.Label("read");
        var stop = fn.Label("stop");
        var done = fn.Label("chained");
        fn.CondBranch(IsCase(Tag(target, targetType), targetType, Types.Null), stop, read);
        fn.Block(stop);
        fn.Emit($"store {Ir(result)} {MakeUnion(result, Types.Null, "zeroinitializer")}, ptr {slot}");
        fn.Branch(done);
        fn.Block(read);
        InBranch(result, () =>
        {
            var stored = ListItem(Payload(target, targetType, list), i, list);
            var item = list.Element is WeakRefType ? Upgraded(stored) : Retained(stored, list.Element); // R3: a `weak` item's read, a strong `T?`
            fn.Emit($"store {Ir(result)} {Convert(item, Types.Read(list.Element), result, i.Line)}, ptr {slot}");
        });
        fn.Branch(done);
        fn.Block(done);
        return fn.Value($"load {Ir(result)}, ptr {slot}");
    }
}
