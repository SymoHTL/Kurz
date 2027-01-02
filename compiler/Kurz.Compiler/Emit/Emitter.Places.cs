using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using UnionType = Kurz.Compiler.Semantics.UnionType;

namespace Kurz.Compiler.Emit;

/// <summary>
/// M4, M5, M9 with K2: the place of a value that stands in an item of a list, <c>ps[0].X = 7</c>, or in a <c>data</c> value a field of an
/// instance holds, <c>b.P.X = 7</c> (issue K1279). The way is walked from what holds all of it, and each list and each <c>data</c> value in a
/// block of its own that another value holds too is copied on it first (M3), so that a copy of the list keeps the item it had. No code of
/// the program runs during the walk: the indexes on the way have their positions before it (<see cref="IndexesFirst"/>, <see cref="IndexesRead"/>).
/// </summary>
public sealed partial class Emitter
{
    /// <summary>The positions that the indexes on the way to a place gave before the walk, while the statement or the call that changes the place is emitted.</summary>
    private readonly Dictionary<IndexExpression, string> positions = new(ReferenceEqualityComparer.Instance);

    /// <summary>The instances on the ways to the places that calls change, by the expression that read each before its call's arguments ran (<see cref="IndexesRead"/>).</summary>
    private readonly Dictionary<Expression, string> instancesTaken = new(ReferenceEqualityComparer.Instance);

    /// <summary>The value the index gives as the position of an item, not held to the count of a list.</summary>
    private string Position(IndexExpression index)
    {
        var type = TypeOf(index.Index);
        return Resize(EmitExpression(index.Index), type, Types.IsSigned(type) ? Types.Long : Types.ULong);
    }

    /// <summary>The indexes into lists on the way to <paramref name="place"/>, its own among them, from its start, or from an instance on it that its call took.</summary>
    private List<IndexExpression> ItemSteps(Expression place)
    {
        var steps = new List<IndexExpression>();
        for (var e = Unwrap(place); ;)
        {
            switch (e)
            {
                case MemberAccess m when Model.HasType(m.Target) && Model.PropertyCallOf(m) is null && !instancesTaken.ContainsKey(Unwrap(m.Target)):
                    e = Unwrap(m.Target);
                    break;
                case IndexExpression { Conditional: false, Index: not RangeExpression } i when Model.HasType(i.Target) && TypeOf(i.Target) is ListType:
                    steps.Insert(0, i);
                    e = Unwrap(i.Target);
                    break;
                default:
                    return steps;
            }
        }
    }

    /// <summary>
    /// M4: of an assignment, each index on the way to <paramref name="holder"/>, what its last step stands in, run once from the left after
    /// the assignment's value; the walk that follows holds each position to the count its list has then (T14).
    /// </summary>
    private void IndexesFirst(Expression holder)
    {
        foreach (var index in ItemSteps(holder))
        {
            positions[index] = Position(index);
        }
    }

    /// <summary>The last instance on the way to <paramref name="place"/>, whose field the rest of the way starts from; null where no instance is read on it by an expression.</summary>
    private Expression? InstanceOnWay(Expression place)
    {
        for (var e = Unwrap(place); ;)
        {
            switch (e)
            {
                case MemberAccess m when Model.HasType(m.Target) && Model.PropertyCallOf(m) is null:
                    e = Unwrap(m.Target);
                    if (TypeOf(m.Target) is ClassType)
                    {
                        return e;
                    }

                    break;
                case IndexExpression { Conditional: false, Index: not RangeExpression } i when Model.HasType(i.Target) && TypeOf(i.Target) is ListType:
                    e = Unwrap(i.Target);
                    break;
                default:
                    return null;
            }
        }
    }

    /// <summary>
    /// M5: of a call that changes what stands before its dot, the way to it read before the arguments run, as C# reads it: each index once from the
    /// left, its position held to the count of its list (T14). The call takes the place after its arguments, where the position is held to the count
    /// again. Where nothing between the two can run code of the program or end it, the walk alone reads the way.
    /// The call takes the instance on the way with it, held to the end of the statement, so that an argument that replaces the instance leaves the
    /// call its place in the old one (D16): a <c>mut</c> method on a value past an instance's field, as one on the field itself does, and a member
    /// that changes a list, a map, a builder or a hasher (issue K1304), where such an argument is among the call's (<see cref="MayBeReplaced"/>).
    /// </summary>
    private void IndexesRead(CallExpression c, Expression receiver)
    {
        if (ItemSteps(receiver).All(i => RunsNoCode(i.Index)) && c.Arguments.All(a => a.Mut || IsRead(a.Value)))
        {
            return;
        }

        if (InstanceOnWay(receiver) is { } instance && (Model.CallOf(c).Kind == CallKind.DataMethod ? StandsInValue(receiver) : MayBeReplaced(instance, c, receiver)))
        {
            instancesTaken[instance] = InstanceRead(instance, held: true);
        }

        IndexesHeld(ItemSteps(receiver));
    }

    /// <summary>
    /// Whether code that runs in the arguments of the call, or in an index on the way to what it changes, can give the place that
    /// <paramref name="instance"/> is read from another instance: a field of an instance and a <c>mut</c> parameter by any code, another <c>mut</c>
    /// variable by code that names it, and a variable without <c>mut</c> by none. A call and a property that give the instance run before that code
    /// as well (F12), so they count as such a place.
    /// </summary>
    private bool MayBeReplaced(Expression instance, CallExpression c, Expression receiver)
    {
        var code = ItemSteps(receiver).Select(i => i.Index).Concat(c.Arguments.Select(a => a.Value)).Where(e => !RunsNoCode(e)).ToList();
        if (code.Count == 0 || ValueRoot(instance) is ThisExpression)
        {
            return false;
        }

        if (ValueRoot(instance) is not NameExpression root || Model.IsImplicitField(root, out _, out _))
        {
            return true;
        }

        var variable = Model.VariableOf(root);
        return variable.Mut && (variable.Kind == VariableKind.Parameter || code.Any(e => Names(e, variable)));
    }

    /// <summary>Whether the expression names the variable, in a block or a lambda in it too.</summary>
    private bool Names(Expression e, VariableSymbol variable)
    {
        var found = false;
        SyntaxCopy.Walk(new ExpressionStatement(e.Line, e), x => found |= x is NameExpression n && Model.IsVariable(n) && Model.VariableOf(n) == variable);
        return found;
    }

    /// <summary>
    /// An instance whose field a call changes; <paramref name="held"/>, one read from a <c>mut</c> variable or an item of its list, to the end of the
    /// statement (<see cref="InstanceFieldStored"/>). One that the call took before its arguments is that one.
    /// </summary>
    private string InstanceRead(Expression of, bool held)
    {
        if (instancesTaken.TryGetValue(Unwrap(of), out var taken))
        {
            return taken;
        }

        var value = EmitExpression(of);
        return held && ValueRoot(of) is NameExpression n && !Model.IsImplicitField(n, out _, out _) && Model.VariableOf(n).Mut ? Temp(Retained(value, TypeOf(of)), TypeOf(of)) : value;
    }

    /// <summary>The position of each index on a way, read once from the left and held to the count of its list (T14).</summary>
    private void IndexesHeld(List<IndexExpression> steps)
    {
        foreach (var index in steps)
        {
            var position = "";
            InRegion(() => position = ItemPosition(EmitPath(index.Target), index)); // a list an instance holds, held for this read alone: the call changes it where its field alone holds it
            positions[index] = position;
        }
    }

    /// <summary>Whether the expression is a constant or a read of a name or of a path of fields, which neither runs code of the program nor ends it.</summary>
    private bool IsRead(Expression e)
    {
        if (!RunsNoCode(e))
        {
            return false;
        }

        while (Model.TypeOf(e).Constant is null && Unwrap(e) is MemberAccess m && Model.HasType(m.Target))
        {
            e = m.Target;
        }

        return Model.TypeOf(e).Constant is not null || Unwrap(e) is NameExpression or ThisExpression or NullLiteral;
    }

    /// <summary>The positions of the indexes on the way to <paramref name="place"/> and the instance taken on it given up, once the statement or the call that changed it is emitted.</summary>
    private void IndexesDone(Expression place)
    {
        foreach (var index in positions.Count > 0 ? ItemSteps(place) : [])
        {
            positions.Remove(index);
        }

        if (instancesTaken.Count > 0 && InstanceOnWay(place) is { } instance)
        {
            instancesTaken.Remove(instance);
        }
    }

    /// <summary>The members at the end of a path that name fields of <c>data</c> values, from the first of them, and what they are read from.</summary>
    private (Expression Root, List<MemberAccess> Members) DataSteps(Expression path)
    {
        var members = new List<MemberAccess>();
        var root = Unwrap(path);
        while (root is MemberAccess m && Model.HasType(m.Target) && (Types.NonNull(TypeOf(m.Target)) ?? TypeOf(m.Target)) is DataType)
        {
            members.Insert(0, m);
            root = Unwrap(m.Target);
        }

        return (root, members);
    }

    /// <summary>
    /// Whether the way to a place passes an item of a list, or goes on in a <c>data</c> value after a field of an instance
    /// (<see cref="ValuePlace"/>); every other way is one of <c>data</c> fields from a variable, or ends at a field of an instance.
    /// </summary>
    private bool StandsInValue(Expression place)
    {
        var (root, members) = DataSteps(place);
        return ItemSteps(root).Count > 0
            || (members.Count > 0 && (root is MemberAccess || (root is NameExpression n && Model.IsImplicitField(n, out _, out var field) && field is not null)));
    }

    /// <summary>
    /// The place at the end of a way whose last <c>data</c> fields stand in an item of a list or in a field of an instance, and the type it holds;
    /// null for a way of another kind. The list is made one that no other value holds, as a change after <c>?.</c> makes it
    /// (<see cref="ItemPlace"/>, M3), and each block on the way after it too, copied where another value holds it (<see cref="OwnDataBlock"/>).
    /// <paramref name="within"/>, for a call whose code can change or replace what the place stands in, takes those blocks where other code
    /// reaches them, and the instance the field is of is held to the end of the statement where the way to it holds no count of it (issue K888).
    /// </summary>
    private (string Place, KurzType Type)? ValuePlace(Expression path, PlaceBlocks? within)
    {
        var (root, members) = DataSteps(path);
        var blocks = new List<(string Block, DataType Type)>();
        var nullable = new List<(string Place, KurzType Type)>();
        string place;
        KurzType type;
        Action? holdList = null;
        if (root is IndexExpression { Conditional: false, Index: not RangeExpression } item && TypeOf(item.Target) is ListType list)
        {
            var holder = CollectionPlace(item.Target, within?.Around());
            var position = "";
            InRegion(() => position = ItemPosition(fn.Value($"load ptr, ptr {holder}"), item));
            place = fn.Value($"call ptr {ItemPlace(list)}(ptr {holder}, i64 {position})");
            type = list.Element;
            holdList = () => StandsOn(within!, () => fn.Value($"load ptr, ptr {holder}"), list, last: blocks.Count == 0);
        }
        else if (members.Count > 0 && InstanceFieldStored(root, narrowed: true, held: within is not null) is var (field, stored))
        {
            (place, type) = NarrowedPlace(field, stored, TypeOf(root), root.Line);
            if (!Types.Same(stored, type))
            {
                nullable.Add((field, stored));
            }
        }
        else
        {
            return null;
        }

        (place, type) = FieldPlace(place, type, members, shared: true, blocks, nullable);
        if (within is not null && ReachedByOthers(path))
        {
            holdList?.Invoke();
            Hold(within, blocks, nullable);
        }

        return (place, type);
    }

    /// <summary>The blocks on the way to a place of a call and the nullable places it lies in, put into <paramref name="within"/>.</summary>
    private void Hold(PlaceBlocks within, List<(string Block, DataType Type)> blocks, List<(string Place, KurzType Type)> nullable)
    {
        foreach (var (block, data) in blocks)
        {
            StandsOn(within, () => block, data, last: block == blocks[^1].Block);
        }

        foreach (var (at, stored) in nullable)
        {
            LiesIn(within, at, stored);
        }
    }
}
