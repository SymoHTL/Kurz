using System.Collections.Immutable;
using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary> M4, M5, M9 with K2: a change of a value that stands in an item of a list, <c>ps[0].X = 7</c> and <c>ps[0].Move()</c>, or in a
/// <c>data</c> value that a field of an instance holds, <c>b.P.X = 7</c> (issue K1279). An item stands in its list as a field stands in its
/// <c>data</c> value, so that the path is read through both, from its end to what holds all of it: a variable, which has to be <c>mut</c>
/// (section 4), or a field of an instance, which has to be <c>mut</c> and which every reference to the instance reaches, however the
/// instance itself was found (K1, K2).
/// </summary>
public sealed partial class Checker
{
    /// <summary>
    /// The type of a path of names, fields and items of lists as <see cref="PathType"/> reads one, each step taken from the case other than
    /// <c>null</c> of the step before it, which the read of the path holds to N2 and a <c>?.</c> on the way leaves the chain at (N5); null for any
    /// other expression.
    /// </summary>
    private KurzType? PlaceType(Expression e) => Unwrap(e) switch
    {
        IndexExpression { Conditional: false, Index: not RangeExpression } i => PlaceHeld(i.Target) is ListType l ? l.Element : null,
        MemberAccess m => PlaceHeld(m.Target) switch
        {
            DataType d when d.Symbol.Field(m.Member) is { } field => SubstituteData(d, field.Type),
            ClassType c when c.Symbol.Field(m.Member) is { } field => field.Type,
            _ => null,
        },
        IndexExpression => null,
        _ => PathType(e),
    };

    /// <summary>The same as a test that shows it not <c>null</c> leaves it, a <c>weak</c> reference as the instance it gives.</summary>
    private KurzType? PlaceHeld(Expression e) => PlaceType(e) is { } type ? Behind(type) ?? type : null;

    /// <summary>N3, R3: what a value of a nullable type or a <c>weak</c> reference is where it is not <c>null</c>; null for a type that is neither.</summary>
    private static KurzType? Behind(KurzType type) => Types.NonNull(Types.Read(type));

    /// <summary>What a step of a way is read from.</summary>
    private static Expression StepFrom(Expression step) => step is MemberAccess m ? m.Target : ((IndexExpression)step).Target;

    /// <summary>
    /// N2, N3, R3: whether a step on the way to a place is read from a nullable value or through a <c>weak</c> reference, which a test has to
    /// show not <c>null</c> before a change goes through it (issues K639 and K1311).
    /// </summary>
    private bool PassesNull(Expression place) => PlaceSteps(place).Any(s => PlaceType(StepFrom(s)) is { } type && Behind(type) is not null);

    /// <summary>N5: whether a <c>?.</c> stands on the way, which a <c>mut</c> call passes (issue K1303) and an assignment does not (M4).</summary>
    private static bool PassesQuestion(Expression place)
    {
        for (var e = Unwrap(place); ;)
        {
            switch (e)
            {
                case MemberAccess { Conditional: false } m:
                    e = Unwrap(m.Target);
                    break;
                case IndexExpression { Conditional: false } i:
                    e = Unwrap(i.Target);
                    break;
                default:
                    return e is MemberAccess or IndexExpression;
            }
        }
    }

    /// <summary>
    /// Whether the way to a place passes an item of a list, or goes on in a <c>data</c> value after a field of an instance, so that
    /// <see cref="ChangesPlace"/> reads it; every other path is one of <c>data</c> fields from a variable, or a field of an instance itself.
    /// </summary>
    private bool StandsInValue(Expression place)
    {
        var (inValue, inInstance) = (false, false);
        for (var e = Unwrap(place); ;)
        {
            switch (e)
            {
                case IndexExpression:
                    return true;
                case MemberAccess m:
                    if (PlaceHeld(m.Target) is not ClassType)
                    {
                        inValue |= !inInstance;
                    }
                    else if (inValue)
                    {
                        return true;
                    }
                    else
                    {
                        inInstance = true;
                    }

                    e = Unwrap(m.Target);
                    break;
                default:
                    return inValue && e is NameExpression n && Lookup(n.Name).Variable is null && ImplicitField(n.Name) is not null; // K7
            }
        }
    }

    /// <summary>
    /// M4, M9: an assignment into such a path, its value read first, then each index on the path from the left, and then the path itself as
    /// they left it, which holds nothing while they run (M7). Returns false for a target of another kind, which is read elsewhere.
    /// </summary>
    private bool AssignsIntoValue(Assignment a)
    {
        var end = Unwrap(a.Target);
        var (holder, index) = end switch
        {
            IndexExpression { Conditional: false, Index: not RangeExpression } i => (i.Target, i),
            MemberAccess { Conditional: false } m => (m.Target, null),
            _ => (null, (IndexExpression?)null),
        };
        if (holder is null || PassesQuestion(holder) || PlaceHeld(holder) is not { } held || (index is not null && held is not (ListType or MapType)))
        {
            return false;
        }

        var place = index is null ? end : holder;
        if (!StandsInValue(place) && !PassesNull(place))
        {
            return false;
        }

        if (AssignedType(held, end) is not { } type)
        {
            var of = CheckExpression(holder, null);
            if (!of.IsError && Types.NonNull(of.Type) is not null)
            {
                WrittenUnchecked(of.Type, end, a.Line);
            }
            else if (!of.IsError)
            {
                NoFieldAssigned(held, (MemberAccess)end);
            }

            CheckExpression(a.Value, Untyped(a.Value));
            return true;
        }

        var before = frame.Known;
        var value = CheckWrittenValue(a, end, type);
        if (EndedByValue(end, before))
        {
            return true;
        }

        var read = CheckHolder(holder);
        if (index is not null && held is MapType map)
        {
            CheckKey(index.Index, map);
        }
        else if (index is not null)
        {
            CheckPosition(index);
        }

        if (read.IsError || Types.IsError(type))
        {
            return true;
        }

        if (Types.NonNull(read.Type) is not null)
        {
            WrittenUnchecked(read.Type, end, a.Line);
            return true;
        }

        if (StepEnded(holder, a.Line, place: true) || (index is not null && NarrowingEnded(holder, declared => $"{Written(end, held)} {Types.A(declared)}", a.Line, place: true)))
        {
            return true; // N9: a call in a later index ended what the read of a step was known by
        }

        var inInstance = ChangesPlace(place, a, a.Line, index is null ? null : held is MapType ? "an entry is written into the map" : "an item is written into the list");
        if (inInstance || index is null)
        {
            EndChangeableNarrowing(); // N9: the write, which runs after its value and its indexes, ends what was known of a path through a `mut` field
        }

        frame.Known = Unweak(frame.Known); // N9: the write lets go of what the place held, whose count can be a `weak` target's last
        if (index is null && !value.IsError && Types.Assignable(value.Type, type))
        {
            Assigned(PathOf(end), type, value); // N7, N9
        }

        Merge([RegionOf(holder), held is MapType ? RegionOf(index!.Index) : [], RegionOf(a.Value)]); // U12 (assumed): the value joins the region of what holds the place
        return true;
    }

    /// <summary>K1: the words of an assignment of a field without <c>mut</c> itself.</summary>
    private static string FieldAssigned(string name) => $"`{name}` is a field without `mut`, which nothing assigns (K1)";

    /// <summary>The words of a write at the end of a way into a value of <paramref name="held"/>, before the type it goes through.</summary>
    private static string Written(Expression end, KurzType held) =>
        end is MemberAccess m ? $"`{m.Member}` is written through" : held is MapType ? "an entry is written into" : "an item is written into";

    /// <summary>N2: the error of a write through a value of <paramref name="type"/> that nothing shows not <c>null</c>.</summary>
    private void WrittenUnchecked(KurzType type, Expression end, int line) =>
        Report(ErrorIds.NullableUnchecked, line, $"{Written(end, Behind(type) ?? type)} {Types.A(type)} without a check (N2)");

    /// <summary>
    /// N9: whether the value of an assignment, which runs before the way to its place is read (M4), ended what a test had shown of a step on
    /// the way, <paramref name="before"/>, with the error of the first such step and the help line that names the call.
    /// </summary>
    private bool EndedByValue(Expression end, ImmutableHashSet<NullPath> before)
    {
        foreach (var step in PlaceSteps(end))
        {
            var from = StepFrom(step);
            if (PathOf(from) is { } path && before.Contains(path) && !frame.Known.Contains(path) && PlaceType(from) is { } declared && Behind(declared) is { } held)
            {
                var what = ReferenceEquals(step, end) ? Written(end, held) : step is MemberAccess m ? $"`{m.Member}` is read from" : "an item is read from";
                Add(Diagnostic.Error(ErrorIds.NullableUnchecked, step.Line, $"{what} {Types.A(declared)} without a check (N2)") with { OwnHelp = EndedHelp(Unwrap(from)) });
                return true;
            }
        }

        return false;
    }

    /// <summary>The type of the place at the end of a path into a value of <paramref name="held"/>: the entry's, the item's or the field's; null where the last member is no field that is assigned.</summary>
    private KurzType? AssignedType(KurzType held, Expression end) => (held, end) switch
    {
        (MapType map, IndexExpression) => map.Value,
        (ListType list, IndexExpression) => list.Element,
        (DataType d, MemberAccess m) when d.Symbol.Field(m.Member) is { } field => DataFieldVisible(field, d.Symbol, m.Line) ? SubstituteData(d, field.Type) : Types.Error,
        (ClassType c, MemberAccess m) when c.Symbol.Field(m.Member) is { } field => FieldVisible(field, c.Symbol, m.Line) ? field.Type : Types.Error,
        (TextBuilderType, MemberAccess { Member: "Capacity" }) => Types.Int, // X15
        _ => null,
    };

    /// <summary>
    /// M5: the receiver of a <c>mut</c> method that stands in an item no place holds, as <see cref="MutPlace"/> meets it: an item of a list a
    /// call gives, whose value no change reaches; an item of a part of a list, of a property's list and of another value is <c>not supported</c>.
    /// </summary>
    private void ItemOfNoPlace(Expression receiver, int line, string what)
    {
        var steps = PlaceSteps(receiver);
        var start = Unwrap(steps[0] is MemberAccess m ? m.Target : ((IndexExpression)steps[0]).Target);
        if (start is CallExpression && steps.All(s => s is IndexExpression { Conditional: false, Index: not RangeExpression } i ? model.TypeOf(i.Target).Type is ListType : s is MemberAccess f && FieldOf(f) is not null))
        {
            Report(ErrorIds.MutRequired, line, $"{what}, and only a value reachable through a `mut` variable changes (M5)");
            return;
        }

        NotSupported(line, "a `mut` method on an item of a value that is no variable and no field (M5, M9)");
    }

    /// <summary>The error of an assignment whose path ends at a member that is no field: a property, a member of another kind, or one the type does not have (M4, V10).</summary>
    private void NoFieldAssigned(KurzType held, MemberAccess m)
    {
        if (held is ClassType c && Property(c.Symbol, m.Member) is not null)
        {
            AssignProperty(c.Symbol, m.Member, m.Line);
        }
        else if (held is ClassType owner)
        {
            ClassMember(owner, m.Member, m.Line);
        }
        else if (!MemberOf(held, m.Member, m.Line).IsError)
        {
            Report(ErrorIds.AssignImmutable, m.Line, $"`{m.Member}` is no field of a data value and cannot be assigned (M4)");
        }
    }

    /// <summary>
    /// The path before the last step of an assignment, read as a value for what its steps are. The write reads each index first and walks
    /// the path after the last one, so that an index that changes the list, <c>ps[Drop(mut ps)].X = 7</c>, finds nothing held (M7): the
    /// indexes alone are read for what they hold.
    /// </summary>
    private Typed CheckHolder(Expression holder)
    {
        expressionDepth++;
        var read = CheckExpression(holder, null);
        expressionDepth--;
        foreach (var step in PlaceSteps(holder).OfType<IndexExpression>())
        {
            CheckReads(step.Index);
        }

        return read;
    }

    /// <summary>The members and the indexes on the path, from its start.</summary>
    private static List<Expression> PlaceSteps(Expression place)
    {
        var steps = new List<Expression>();
        for (var e = Unwrap(place); e is MemberAccess or IndexExpression; e = Unwrap(e is MemberAccess m ? m.Target : ((IndexExpression)e).Target))
        {
            steps.Insert(0, e);
        }

        return steps;
    }

    /// <summary>
    /// N9: whether a nullable step on the way to a place, read known not null, was left nullable by a call that ran after its read, in a
    /// later index or an argument, with the error of the first such step from the root (<see cref="NarrowingEnded"/>, issue K630).
    /// </summary>
    private bool StepEnded(Expression path, int line, bool place = false, CallExpression? own = null)
    {
        foreach (var step in PlaceSteps(path))
        {
            var what = step is MemberAccess m ? $"`{m.Member}` is read from" : "an item is read from";
            if (NarrowingEnded(StepFrom(step), declared => $"{what} {Types.A(declared)}", line, throughNullable: true, place, own))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// M4, M5: the place an assignment writes, or that a <c>mut</c> method or a write of an item or an entry changes, <paramref name="what"/>
    /// naming that change, read from its end to what holds it: each field of a <c>data</c> value and each item on the way changes with it, a
    /// field of a body without <c>mut</c> being given once (D16), until a field of an instance, which has to be <c>mut</c> (K1), or a variable,
    /// which has to be <c>mut</c> too (D4) and of which M7 reads the path up to the first item as changed. Returns whether an instance holds the place.
    /// </summary>
    private bool ChangesPlace(Expression place, object node, int line, string? what)
    {
        var call = node as CallExpression;
        var id = call is null ? ErrorIds.AssignImmutable : ErrorIds.MutRequired;
        string? given = null;
        var fields = new List<string>();
        for (var e = Unwrap(place); ;)
        {
            switch (e)
            {
                case IndexExpression i:
                    fields.Clear();
                    e = Unwrap(i.Target);
                    break;
                case MemberAccess m when PlaceHeld(m.Target) is ClassType c:
                    FieldChanged(c.Symbol.Field(m.Member)!, itself: ReferenceEquals(m, Unwrap(place)));
                    return true;
                case MemberAccess m:
                    if (PlaceHeld(m.Target) is DataType d && d.Symbol.Field(m.Member) is { Body: not null, Mut: false })
                    {
                        given = m.Member;
                    }

                    fields.Insert(0, m.Member);
                    e = Unwrap(m.Target);
                    break;
                case NameExpression n when Lookup(n.Name) is ({ } variable, var captured):
                    VariableChanged(variable, captured, n);
                    return false;
                default:
                    FieldChanged(ImplicitField(((NameExpression)e).Name)!); // K7: a field of `this` by its name
                    return true;
            }
        }

        void FieldChanged(FieldSymbol field, bool itself = false)
        {
            if (!field.Mut)
            {
                Report(what is null ? ErrorIds.AssignImmutable : ErrorIds.MutRequired, line, what is null
                    ? itself ? FieldAssigned(field.Name) : $"`{field.Name}` is a field without `mut`: nothing in the value it holds is assigned (K1, M4)"
                    : $"{what}, and `{field.Name}` is a field without `mut` (M5, K1)");
            }
            else if (given is not null)
            {
                GivenChanged();
            }
        }

        void GivenChanged() =>
            Report(id, line, call is null
                ? $"`{given}` is a field of the body without `mut`, which its initializer alone gives (D16)"
                : $"{what}, and `{given}` is a field of the body without `mut`, which its initializer alone gives (M5, D16)");

        void VariableChanged(VariableSymbol variable, bool captured, NameExpression root)
        {
            // J7: a template's call changes the use's variable through a name slot it reads (<see cref="MutPlace"/>)
            var ofThis = root.Name == "this" && fields.Count > 0;
            if (call is not null && ChangedThroughSlot(ofThis ? new NameExpression(root.Line, fields[0]) : root, call, what!, ofThis))
            {
                return;
            }

            if (Taken(variable, captured, root.Name, "change @") is { } taken)
            {
                Report(ErrorIds.CaptureAssign, line, taken);
            }
            else if (!variable.Mut)
            {
                var ofData = IsDataThis(variable);
                Report(id, line, call is null
                    ? NothingChanges(variable)
                    : ofData ? $"{what}, and a method without `mut` changes nothing of the value it was called on (M5, D16)" : $"{what}, and `{root.Name}` was declared without `mut` (M5)");
            }
            else if (given is not null)
            {
                GivenChanged();
            }
            else
            {
                var path = string.Join(".", fields.Prepend(root.Name));
                changes[node] = new Change(variable, path, line, call is null ? $"an assignment changes `{path}`" : $"`{((MemberAccess)call.Callee).Member}` changes `{path}`"); // M7
            }

            variable.Changed = true;
        }
    }
}
