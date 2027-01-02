using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using FunctionType = Kurz.Compiler.Semantics.FunctionType;

namespace Kurz.Compiler.Emit;

/// <summary> U12, section 6: <c>move</c> into a parameter on one thread copies nothing and, of a value whose place it empties, changes no
/// count: the value of a variable written <c>move</c> leaves its place, which is emptied, and the count it held goes with
/// it to the parameter written <c>move</c>, which the function owns and lets go of at its end; a value whose place is not emptied, inline data, a fat class reference
/// and a function value, has each counted block it holds counted once more (section 6, assumed). Into a message or a <c>spawn</c>, the actor's heap being its own, the
/// moved value is copied into that heap and let go of, which frees it, as an argument with no word crosses (section 6, "What a <c>move</c> ends, and where it stands",
/// assumed, which narrows to a parameter; <see cref="Arguments"/>). A place a <c>move</c> may have emptied is let go of through a test for the empty value, as
/// rustc keeps a drop flag, and a loop that takes its list (for an item that crosses with no word) empties the item's place in the list where the item's place has an
/// empty value, so that the list lets go of every item it still holds and of no moved one, and has each counted block any other moved item holds counted once more
/// (section 6, assumed).
/// </summary>
public sealed partial class Emitter
{
    // the items and the counter of each loop that takes its list, by the loop's variable; the list's block where its items cross with no word,
    // and the slot of the variable the loop names that holds a count of its list (LeavesPlace)
    private readonly Dictionary<VariableSymbol, (string Items, string Counter, KurzType Element, string? List, string? Owner)> takenItems = new(ReferenceEqualityComparer.Instance);

    // the item types of the lists a loop of the program takes, by their mangled names, read from the models before any helper is built
    private HashSet<string>? takenElements;

    /// <summary>Whether a parameter of the call's slot is written <c>move</c>, so that the callee owns its argument.</summary>
    private bool TakesSlot(CallExpression c, CallInfo info, int slot) => info.Kind == CallKind.Value
        ? TypeOf(c.Callee) is FunctionType f && f.MovesAt(slot)
        : info.Function is { } function && slot < function.Parameters.Count && function.Parameters[slot].Move;

    /// <summary>
    /// The value of an argument written <c>move</c>, which the place it goes to owns: a variable's, whose place is emptied with no count
    /// changed; the item of a loop that takes its list, whose place in the list is emptied; any other value as a place takes it, a
    /// temporary taken over and a read counted once more.
    /// </summary>
    private string MovedValue(Expression e)
    {
        if (Unwrap(e) is NameExpression n && Model.IsVariable(n) && Model.VariableOf(n) is var variable)
        {
            var type = TypeOf(e);
            if (!heldCaptures.Contains(variable) && takenItems.TryGetValue(variable, out var taken)) // J14: a `retry`'s run moves its copy, no item of the loop's list
            {
                var item = fn.Value($"load {Ir(type)}, ptr {Place(variable, n.Line)}");
                LeavesPlace(item, taken.Element, taken.List, taken.Owner, () =>
                {
                    var at = fn.Value($"sext i32 {fn.Value($"load i32, ptr {taken.Counter}")} to i64");
                    fn.Emit($"store {Ir(taken.Element)} {EmptyValue(taken.Element)}, ptr {fn.Value($"getelementptr {Ir(taken.Element)}, ptr {taken.Items}, i64 {at}")}");
                });
                return item;
            }

            if (Counted(type) && EmptyValue(variable.Type) is { } empty && variable.Kind != VariableKind.Loop && !heldCaptures.Contains(variable) && slots.TryGetValue(variable, out var slot))
            {
                var value = fn.Value($"load {Ir(variable.Type)}, ptr {slot}");
                fn.Emit($"store {Ir(variable.Type)} {empty}, ptr {slot}");
                return value;
            }
        }

        return Owned(e);
    }

    /// <summary>
    /// U12, M3: a moved item leaves its place in the list its loop takes, which <paramref name="empties"/> empties. An item that joins a
    /// region leaves it always, since the <c>move</c> ends every variable that reaches the list. Of an item that crosses with no word the
    /// <c>move</c> ends the list's variable alone, and another variable, a field or an item of another list can hold the block, which keeps
    /// its items, a list being a value: the place is emptied where the loop's count, with that of the variable at <paramref name="owner"/>
    /// that still names the block, is every count of the <paramref name="list"/>, and where it is not the item is counted once more (issue K999).
    /// </summary>
    private void LeavesPlace(string item, KurzType type, string? list, string? owner, Action empties)
    {
        if (list is null)
        {
            empties();
            return;
        }

        var own = owner is null ? "1" : fn.Value($"select i1 {fn.Value($"icmp eq ptr {fn.Value($"load ptr, ptr {owner}")}, {list}")}, i64 2, i64 1");
        var alone = fn.Label("alone");
        var shared = fn.Label("shared");
        var left = fn.Label("left");
        fn.CondBranch(fn.Value($"icmp eq i64 {fn.Value($"load i64, ptr {list}")}, {own}"), alone, shared);
        fn.Block(alone);
        empties();
        fn.Branch(left);
        fn.Block(shared);
        Retain(item, type);
        fn.Branch(left);
        fn.Block(left);
    }

    /// <summary>The slot of the variable the expression names, where the variable holds a count of its value to its block's end; null for a borrowed one, a loop's or a parameter's, and for any other expression.</summary>
    private string? OwnSlot(Expression e) =>
        Unwrap(e) is NameExpression n && Model.IsVariable(n) && slots.TryGetValue(Model.VariableOf(n), out var slot) && scopes.Any(s => s.Any(v => v.Slot == slot)) ? slot : null;

    /// <summary>The empty value of a place a <c>move</c> leaves: the address 0, and a string of no block, which holds nothing to let go of; null for a type whose place is not emptied, which a <c>move</c> counts once more.</summary>
    private string? EmptyValue(KurzType type) => Ir(type) switch
    {
        "ptr" => "null",
        "%kz.str" => "zeroinitializer",
        _ => null,
    };

    /// <summary>Lets go of a value a <c>move</c> may have taken, through a test for the empty address.</summary>
    private void ReleaseHeld(string value, KurzType type)
    {
        if (Ir(type) != "ptr")
        {
            Release(value, type); // a string of no block holds nothing (EmptyValue)
            return;
        }

        var held = fn.Label("held");
        var done = fn.Label("moved");
        fn.CondBranch(fn.Value($"icmp eq ptr {value}, null"), done, held);
        fn.Block(held);
        Release(value, type);
        fn.Branch(done);
        fn.Block(done);
    }

    /// <summary>Whether a <c>move</c> may have emptied the place: the slot of a variable a <c>move</c> names, or one a query read for the last time (Q1).</summary>
    private bool MovedSlot(string slot) => slots.Any(p => p.Value == slot && (Model.IsMoved(p.Key) || emptied.Contains(p.Key)));

    /// <summary>Whether a loop of the program takes a list of the item type, so that the list's release tests each item for the empty address.</summary>
    private bool TakenItems(KurzType element)
    {
        takenElements ??= units
            .SelectMany(u => u.Model.TakingLoops.Select(f => u.Model.TypeOf(f.Collection).Type))
            .OfType<ListType>()
            .Select(l => Lower.Mangle(l.Element))
            .ToHashSet(StringComparer.Ordinal);
        return takenElements.Contains(Lower.Mangle(element));
    }

    /// <summary>The body of a function with the parameters written <c>move</c> it owns, each let go of where the function leaves, through the test where a <c>move</c> may have taken it.</summary>
    private void OwningMoved(IEnumerable<(VariableSymbol Variable, KurzType Type)> owned, Action body)
    {
        var counted = owned.Where(o => Counted(o.Type)).ToList();
        if (counted.Count == 0)
        {
            body();
            return;
        }

        InScope(() =>
        {
            foreach (var (variable, type) in counted)
            {
                Declare(slots[variable], type);
            }

            body();
        });
    }
}
