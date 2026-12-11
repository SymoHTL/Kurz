using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary>
/// X12: the queries of a list beside its <c>Where</c> (M9), the members of the parallel view (section 6) on a list, each giving a new
/// list or a value at once (section 12, the owner, 2026-11-29, issue 626, comment 7253279344, Q2): <c>Select</c>, <c>ForEach</c>,
/// <c>Sum</c>, <c>Min</c>, <c>Max</c>, <c>Any</c>, <c>All</c>, <c>Aggregate</c> and <c>OrderBy</c>. A function an argument gives is
/// called once for each item, in order, as <c>Where</c>'s test is; none of them changes the list.
/// </summary>
public sealed partial class Checker
{
    /// <summary>X12: a query of <paramref name="list"/> named by the member, or null where the member is none of them.</summary>
    private Typed? CheckListQuery(CallExpression c, MemberAccess m, ListType list)
    {
        if (m.Member is not ("Select" or "ForEach" or "Sum" or "Min" or "Max" or "Any" or "All" or "Aggregate" or "OrderBy"))
        {
            return null;
        }

        if (RefusesTypeArguments(c, $"`{m.Member}`"))
        {
            return Typed.Error;
        }

        var element = list.Element;
        switch (m.Member)
        {
            case "Select":
                {
                    // X12: C#'s `Select`, its `TResult` the result of the function, as `SortBy` reads its key's type (X8)
                    if (ItemFunction(c, list, "Select", "selector", gives: true) is not { } f)
                    {
                        return Typed.Error;
                    }

                    var result = new ListType(f.Result);
                    return Record(c, CallKind.ListSelect, new Typed(result), new Candidate { Slots = [new Slot("selector", f, false, false, false)], Binding = [0], Result = result });
                }

            case "ForEach":
                {
                    // X12: C#'s `List.ForEach`, an action of each item that gives nothing (Q-C of issue 626, comment 7256204901)
                    var action = new FunctionType([element], Types.Void);
                    var candidate = new Candidate { Slots = [new Slot("action", action, false, false, false)], Result = Types.Void };
                    return Record(c, CallKind.ListForEach, Call([candidate], c, null, out var picked), picked);
                }

            case "Any" or "All":
                {
                    // X12: C#'s `Any()`, `Any(test)` and `All(test)`, the test named as `Where`'s is (M9)
                    var test = new FunctionType([element], Types.Bool);
                    var tested = new Candidate { Slots = [new Slot("test", test, false, false, false)], Result = Types.Bool, Form = $"bool {m.Member}({test} test)" };
                    List<Candidate> forms = m.Member == "Any" ? [new Candidate { Slots = [], Result = Types.Bool, Form = "bool Any()" }, tested] : [tested];
                    return Record(c, m.Member == "Any" ? CallKind.ListAny : CallKind.ListAll, Call(forms, c, null, out var picked), picked);
                }

            case "Sum":
                {
                    // X12: C#'s `Sum()` and `Sum(selector)`, of a number type, which the sum keeps (Q-D2 of comment 7256204901)
                    if (c.Arguments.Count == 0)
                    {
                        return Summed(element, c.Line, "`Sum` adds the items of " + Types.A(list))
                            ? Record(c, CallKind.ListSum, new Typed(element), new Candidate { Slots = [], Result = element })
                            : Typed.Error;
                    }

                    if (ItemFunction(c, list, "Sum", "selector", gives: true) is not { } f || !Summed(f.Result, c.Line, "`Sum` adds the values its selector gives"))
                    {
                        return Typed.Error;
                    }

                    return Record(c, CallKind.ListSum, new Typed(f.Result), new Candidate { Slots = [new Slot("selector", f, false, false, false)], Binding = [0], Result = f.Result });
                }

            case "Min" or "Max":
                {
                    // X12: C#'s `Min()` and `Min(selector)`, null for an empty list (section 6, #525, Q16), ordered as `Sort` orders (X8)
                    var kind = m.Member == "Min" ? CallKind.ListMin : CallKind.ListMax;
                    if (c.Arguments.Count == 0)
                    {
                        if (!Ranked(element, c.Line, $"`{m.Member}` orders the items of {Types.A(list)}"))
                        {
                            return Typed.Error;
                        }

                        var least = Types.Nullable(element);
                        return Record(c, kind, new Typed(least), new Candidate { Slots = [], Result = least });
                    }

                    if (ItemFunction(c, list, m.Member, "selector", gives: true) is not { } f || !Ranked(f.Result, c.Line, $"`{m.Member}` orders the values its selector gives"))
                    {
                        return Typed.Error;
                    }

                    var result = Types.Nullable(f.Result);
                    return Record(c, kind, new Typed(result), new Candidate { Slots = [new Slot("selector", f, false, false, false)], Binding = [0], Result = result });
                }

            case "Aggregate":
                return CheckAggregate(c, list);

            default:
                {
                    // X12: C#'s `OrderBy`, a new list sorted by a key as `SortBy` sorts the list it is called on (X8; Q-D3 of comment 7256204901)
                    if (ItemFunction(c, list, "OrderBy", "keySelector", gives: true) is not { } f || !Orders(f.Result, c.Line, $"`OrderBy` orders the items of {Types.A(list)} by a key of {Types.A(f.Result)}"))
                    {
                        return Typed.Error;
                    }

                    return Record(c, CallKind.ListOrderBy, new Typed(list), new Candidate { Slots = [new Slot("keySelector", f, false, false, false)], Binding = [0], Result = list });
                }
        }
    }

    /// <summary>
    /// X12: the one argument of a query that takes a function of an item, by its name or by its place, as <c>SortBy</c> takes its key
    /// (X8): a lambda takes the item type for a parameter it does not type (F11) and its result from its body, any other argument is a
    /// function value of one item. A form of the call that fits none is <c>argument-mismatch</c> (D11), and an argument that is no such
    /// function, or one that gives nothing, <c>type-mismatch</c> (F11). Null where the argument is refused.
    /// </summary>
    private FunctionType? ItemFunction(CallExpression c, ListType list, string member, string name, bool gives)
    {
        if (c.Arguments.Count != 1 || (c.Arguments[0].Name is { } named && named != name)
            || Unwrap(c.Arguments[0].Value) is LambdaExpression { Parameters.Count: not 1 })
        {
            Report(ErrorIds.ArgumentMismatch, c.Line, $"`{member}` takes one argument, `{name}`, a function of one item, {Types.A(list.Element)} (X12, D11, F11)");
            CheckArgumentsLoosely(c);
            return null;
        }

        var argument = c.Arguments[0].Value;
        var typed = CheckExpression(argument, null, given: [list.Element]);
        if (typed.IsError)
        {
            return null;
        }

        if (typed.Type is not FunctionType f || f.Parameters.Count != 1 || !Types.Same(f.Parameters[0], list.Element) || (gives && Types.IsVoid(f.Result)))
        {
            Report(ErrorIds.TypeMismatch, argument.Line, $"`{member}` takes a function of {Types.A(list.Element)} that gives a value, where {Types.A(typed.Type)} stands (X12, F11)");
            return null;
        }

        return f;
    }

    /// <summary>
    /// X12: whether <c>Sum</c> adds values of <paramref name="type"/>: a number type of T2, which the sum keeps, with no widening, as C#'s
    /// <c>Sum</c> keeps it (Q-D2 of issue 626, comment 7256204901, at its default). A nullable number is no number. Reports
    /// <c>type-mismatch</c> and gives false for any other type.
    /// </summary>
    private bool Summed(KurzType type, int line, string what)
    {
        if (Types.IsError(type))
        {
            return false; // its own error stands (E1)
        }

        if (Types.IsNumber(type))
        {
            return true;
        }

        Report(ErrorIds.TypeMismatch, line, $"{what}, and {Types.A(type)} is no number: `Sum` takes a selector that gives one (X12, T2)");
        return false;
    }

    /// <summary>
    /// X12: whether <c>Min</c> and <c>Max</c> order values of <paramref name="type"/>: a type <c>Sort</c> orders (<see cref="Orders"/>, X8),
    /// but no nullable one, since the result is null for an empty list alone. Reports the error and gives false where it is refused.
    /// </summary>
    private bool Ranked(KurzType type, int line, string what)
    {
        if (Types.NonNull(type) is not null)
        {
            Report(ErrorIds.TypeMismatch, line, $"{what}, {Types.A(type)}: the result is null for an empty list, so a value that may be null is none it orders, and a selector that gives a value that is not nullable is one (X12, N1)");
            return false;
        }

        return Orders(type, line, what);
    }

    /// <summary>
    /// X12: C#'s two forms of <c>Aggregate</c> (section 12, the owner, 2026-11-29, issue 626, comment 7258003647, Q-D):
    /// <c>Aggregate(func)</c>, the items folded from the first, a <c>T?</c> that is null for an empty list, and <c>Aggregate(seed, func)</c>,
    /// folded from the seed, whose type the accumulator and the result take, as C#'s <c>TAccumulate</c> is the seed's. The form with no
    /// seed on a list of a nullable item type is <c>type-mismatch</c>, as <see cref="Ranked"/> refuses that list for <c>Min</c> and
    /// <c>Max</c> (the owner, 2026-12-01, issue 39, comment 7316469315, "Refuse, as Min/Max (Recommended)").
    /// A parallel view's <c>Aggregate</c> takes the same two forms and the same refusal (Z9; assumed: X12's reading for a view, from
    /// that answer's reason), recorded as <paramref name="kind"/> and naming <paramref name="rule"/> in its errors.
    /// </summary>
    private Typed CheckAggregate(CallExpression c, ListType list, CallKind kind = CallKind.ListAggregate, string rule = "X12")
    {
        var element = list.Element;
        if (c.Arguments.Count != 2)
        {
            var folded = Types.Nullable(element);
            var func = new FunctionType([element, element], element);
            var candidate = new Candidate { Slots = [new Slot("func", func, false, false, false)], Result = folded };
            var called = Call([candidate], c, null, out var picked);
            if (!called.IsError && Types.NonNull(element) is not null)
            {
                Report(ErrorIds.TypeMismatch, c.Line, rule == "X12"
                    ? $"`Aggregate` with no seed folds the items of {Types.A(list)}: the result is null for an empty list, so an item that may be null is none it folds, as for `Min` and `Max`, and `Aggregate(seed, func)` folds one (X12, N1)"
                    : $"`Aggregate` with no seed folds the items of a parallel view, each {Types.A(element)}: the result is null for a view with no items, so an item that may be null is none it folds, as for `Min` and `Max`, and `Aggregate(seed, func)` folds one ({rule}, X12, N1)");
                return Typed.Error;
            }

            return Record(c, kind, called, picked);
        }

        // by place, `seed` and then `func`, or by name in either order, as C#'s named arguments (F12)
        var names = (c.Arguments[0].Name, c.Arguments[1].Name);
        var swapped = names is ("func", "seed");
        if (!swapped && (names.Item1 is not (null or "seed") || names.Item2 is not (null or "func")))
        {
            Report(ErrorIds.ArgumentMismatch, c.Line, $"`Aggregate` takes `func`, or `seed` and then `func` ({rule}, D11)");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        // the seed is read first, since the function's type is the seed's, whichever is written first
        var seed = CheckExpression(c.Arguments[swapped ? 1 : 0].Value, null);
        if (seed.IsError)
        {
            CheckArgumentLoosely(c.Arguments[swapped ? 0 : 1].Value);
            return Typed.Error;
        }

        var accumulator = seed.Type;
        var step = new FunctionType([accumulator, element], accumulator);
        var argument = c.Arguments[swapped ? 0 : 1].Value;
        var typed = CheckExpression(argument, step);
        if (typed.IsError)
        {
            return Typed.Error;
        }

        if (!Types.Assignable(typed.Type, step))
        {
            Report(ErrorIds.TypeMismatch, argument.Line, $"`Aggregate` takes a function of {Types.A(accumulator)}, the seed's type, and {Types.A(element)} that gives {Types.A(accumulator)}, where {Types.A(typed.Type)} stands ({rule}, F11)");
            return Typed.Error;
        }

        return Record(c, kind, new Typed(accumulator), new Candidate { Slots = [new Slot("seed", accumulator, false, false, false), new Slot("func", step, false, false, false)], Binding = swapped ? [1, 0] : [0, 1], Result = accumulator });
    }
}
