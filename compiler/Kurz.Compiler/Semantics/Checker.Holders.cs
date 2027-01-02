using System.Collections.Immutable;
using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary>
/// U12: a value that a variable of the function holds and that a statement on <paramref name="Line"/> put into <paramref name="Holder"/>, another
/// variable of it, on every path to here, with no read since then through which the holder could have let go of it.
/// </summary>
internal sealed record HeldValue(VariableSymbol Value, VariableSymbol Holder, int Line);

/// <summary> The lint <c>move-copies</c> where another variable holds what a <c>move</c> gives away (U12, U47, Z5; design record, section 3): a <c>move</c> into an
/// actor, into the block of an <c>attempt</c> or into a statement of a <c>parallel</c> block copies an instance whose count is more than one. The proof is one of the
/// paths and not of the regions: every path here ran a statement that put the value into the holder, and nothing since has named the holder, or, where the holder is an
/// instance, which another name can reach, any value of its region, or, where the value is no instance and its variable is <c>mut</c>, the value, whose change gives it
/// a block of its own (M3), but for an <c>Add</c> or <c>Insert</c> of the holder and the <c>move</c> itself. A copy that the proof does not reach draws no warning.
/// </summary>
public sealed partial class Checker
{
    /// <summary>The arguments whose <c>move-copies</c> stands for a holder, which a round of a loop read after it can take back, each with the expression of the source it is a copy of.</summary>
    private readonly Dictionary<Expression, Expression> heldLints = new(ReferenceEqualityComparer.Instance);

    /// <summary>The variables of the function that <paramref name="holder"/> holds once a statement put the value into it: the one the value names, and those that a list's items, a construction's arguments and the value of a <c>data</c> field name.</summary>
    private void PutInto(VariableSymbol holder, Expression value, int line)
    {
        if (OutsideVariable(holder) || !JoinsRegion(holder.Type))
        {
            return;
        }

        var held = frame.Moves.Held;
        foreach (var name in Direct(value))
        {
            if (model.VariableOf(name) is var variable && !ReferenceEquals(variable, holder) && !OutsideVariable(variable) && JoinsRegion(variable.Type))
            {
                held = [.. held.Where(h => !ReferenceEquals(h.Value, variable) || !ReferenceEquals(h.Holder, holder)), new HeldValue(variable, holder, line)];
            }
        }

        frame.Moves = frame.Moves.With(held: held);
    }

    /// <summary>The names whose values stand in the value itself, and not in what a call makes of them.</summary>
    private IEnumerable<NameExpression> Direct(Expression value) => Unwrap(value) switch
    {
        NameExpression n when model.IsVariable(n) => [n],
        ListLiteral l => l.Items.SelectMany(Direct),
        CallExpression c when model.HasCall(c) && Keeps(model.CallOf(c)) => c.Arguments.Where(a => a.Word == ArgumentWord.None).SelectMany(a => Direct(a.Value)),
        _ => [],
    };

    /// <summary>Whether the call makes a value that holds each of its arguments in a field: one of a <c>data</c> type, or of a class with no constructor in its body (D2, K1, K14).</summary>
    private static bool Keeps(CallInfo info) => info.Kind == CallKind.DataNew || info is { Kind: CallKind.ClassNew, Target: ClassType { Symbol.Constructors.Count: 0 } };

    /// <summary>The value an assignment puts into a field or an item of <paramref name="target"/>, where the path starts at a variable of the function (<see cref="PutInto"/>).</summary>
    private void PutAt(Expression target, Expression value, int line)
    {
        if (RootOf(target) is { Root: { } holder, Outside: false } && Unwrap(target) is NameExpression)
        {
            PutInto(holder, value, line);
        }
    }

    /// <summary>What a call puts into the list it is called on, <c>Add</c> and <c>Insert</c>; neither lets go of an item, so that a proof about another item of the list goes on past it.</summary>
    private void PutByCall(CallExpression c, CallInfo info)
    {
        if (info.Kind is not (CallKind.ListAdd or CallKind.ListInsert) || c.Arguments[^1].Word == ArgumentWord.Copy
            || Unwrap(c.Callee) is not MemberAccess { Target: var target } || Unwrap(target) is not NameExpression list || !model.IsVariable(list))
        {
            return;
        }

        PutInto(model.VariableOf(list), c.Arguments[^1].Value, c.Line);
    }

    /// <summary>
    /// A read of <paramref name="variable"/>, after which its value may hold no more what was put into it: a list, a map and a <c>data</c> value change through
    /// their own name alone, and an instance through every name of its region. What holds the variable's own value holds it no more where the read changed it, unless it
    /// is an instance, which stays the one the holder has but where a <c>mut</c> parameter may put another in its place (M7).
    /// </summary>
    private void NamedAgain(VariableSymbol variable, Expression? read)
    {
        if (frame.Moves.Held.Count == 0 || (read is not null && reading is { } c && c.Arguments.Any(a => a.Word == ArgumentWord.Move && ReferenceEquals(Unwrap(a.Value), read))))
        {
            return; // the argument of a `move`, which HeldElsewhere judges
        }

        if (variable.Mut && (variable.Type is not ClassType || (read is not null && reading is { } call && call.Arguments.Any(a => a.Word == ArgumentWord.Mut && ReferenceEquals(Unwrap(a.Value), read)))))
        {
            frame.Moves = frame.Moves.With(held: [.. frame.Moves.Held.Where(h => !ReferenceEquals(h.Value, variable))]);
        }

        if (AddsTo(variable, read))
        {
            // M3: a second name of a list gets a block of its own with the item, and holds the other list no more
            frame.Moves = frame.Moves.With(held: [.. frame.Moves.Held.Where(h => !ReferenceEquals(h.Holder, variable) || !Types.Same(h.Value.Type, variable.Type))]);
            return;
        }

        var reached = Component(TagsOf(variable));
        frame.Moves = frame.Moves.With(held: [.. frame.Moves.Held.Where(h => h.Holder.Type is ListType or MapType or DataType
            ? !ReferenceEquals(h.Holder, variable)
            : !TagsOf(h.Holder).Overlaps(reached))]);
    }

    /// <summary>Whether <paramref name="read"/> is the list that the call being read adds an item to, which lets go of none.</summary>
    private bool AddsTo(VariableSymbol variable, Expression? read) => read is not null && reading is { } c
        && variable.Type is ListType && Unwrap(c.Callee) is MemberAccess { Member: "Add" or "Insert" } m && ReferenceEquals(Unwrap(m.Target), read);

    /// <summary>
    /// The lint at the <c>move</c> of <paramref name="moved"/>, which names <paramref name="variable"/>, for the holder that took the value first, where one is proven to
    /// hold it still. A site inside a loop is read more than once, and its last reading counts; one that copies for each run of a <c>retry</c> has its own text (U47).
    /// </summary>
    private void HeldElsewhere(Expression moved, VariableSymbol? variable)
    {
        var at = moved.Origin;
        if (NoCopy(moved) || (lints.ContainsKey(at) && !heldLints.ContainsValue(at)))
        {
            return; // a handle has no copy to write in the place of the `move`
        }

        var held = frame.Moves.Held.Where(h => ReferenceEquals(h.Value, variable)).MinBy(h => (h.Line, h.Holder.Line));
        if (held is null)
        {
            if (heldLints.Remove(moved) && !heldLints.ContainsValue(at))
            {
                lints.Remove(at);
            }

            return;
        }

        heldLints[moved] = at;
        lints[at] = Diagnostic.Warning(LintIds.MoveCopies, moved.Line,
            $"`{held.Value.Name}` is still held by `{held.Holder.Name}`, which took it at {Lined(held.Line)}, so this `move` copies it: write `copy {held.Value.Name}`, or take it out of `{held.Holder.Name}` first (U12)");
    }
}
