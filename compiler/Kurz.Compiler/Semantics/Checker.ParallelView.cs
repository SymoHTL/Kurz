using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary>
/// Chapter 22: the parallel view <c>xs.Parallel()</c> of a list (Z9). <c>Select</c>, <c>Where</c> and <c>OrderBy</c> give a view, and
/// <c>ToList</c>, <c>ForEach</c>, <c>Sum</c>, <c>Any</c>, <c>All</c>, <c>Aggregate</c> and a <c>for</c> loop read it. A view stands
/// only before one of its members and as the collection of a <c>for</c> loop, so that it is read where it is written and once (Z10).
/// A body takes a mutable class instance, captured or as its item, only after <c>copy</c>, by the crossing rule of a message's
/// arguments (Z12, U12), and a body whose result is a union, whose error case the read would take out, is <c>not supported</c> (Z13).
/// </summary>
public sealed partial class Checker
{
    /// <summary>Z10: the expressions being read where a parallel view may stand, the receiver of a member and a loop's collection.</summary>
    private readonly HashSet<Expression> viewPlaces = new(ReferenceEqualityComparer.Instance);

    /// <summary>Z12: the words of a body of a parallel view.</summary>
    private static readonly CrossingWords ViewWords = new("a body of a parallel view", "body", "Z12", "which this build does not take into a body");

    /// <summary>Z10: <paramref name="e"/> and the expressions inside its parentheses as places where a view may stand, or no longer.</summary>
    private void ViewPlace(Expression e, bool may)
    {
        for (var x = e; ; x = ((ParenthesizedExpression)x).Inner)
        {
            if (may)
            {
                viewPlaces.Add(x);
            }
            else
            {
                viewPlaces.Remove(x);
            }

            if (x is not ParenthesizedExpression)
            {
                return;
            }
        }
    }

    /// <summary>
    /// Z10: a parallel view that stands anywhere but before a member and as a loop's collection, a variable's value, an argument, a
    /// result among them, is <c>not supported</c>, so that every view is read where it is written, once, and section 12's check of a
    /// second read has nothing to read in this build.
    /// </summary>
    private Typed ViewStands(Expression expression, Typed typed)
    {
        if (typed.Type is not ParallelViewType || viewPlaces.Contains(expression))
        {
            return typed;
        }

        NotSupported(expression.Line, "a parallel view that stands where no member reads it: this build reads a view in the expression that makes it, before one of its members or as the collection of a `for` loop (Z10)");
        return Typed.Error;
    }

    /// <summary>Z9: <c>xs.Parallel()</c>, the parallel view of the list.</summary>
    private Typed CheckParallelView(ListType list, CallExpression c)
    {
        if (RefusesTypeArguments(c, "`Parallel`"))
        {
            return Typed.Error;
        }

        var view = new Candidate { Slots = [], Result = new ParallelViewType(list.Element), Form = "Parallel()" };
        return Record(c, CallKind.ViewOpen, Call([view], c, null, out var picked), picked);
    }

    /// <summary>
    /// Z9: a member of a parallel view of <paramref name="view"/>'s items, each of section 4's meaning or, where section 4 has none,
    /// LINQ's (issue 525, comment 7250308116): <c>Select(selector)</c>, <c>Where(test)</c> and <c>OrderBy(keySelector)</c> give a view;
    /// <c>ToList()</c> a list; <c>ForEach(action)</c> nothing; <c>Sum()</c> of numbers and <c>Sum(selector)</c> a number; <c>Any(test)</c>
    /// and <c>All(test)</c> a <c>bool</c>; <c>Aggregate(func)</c>, a <c>T?</c>, and <c>Aggregate(seed, func)</c>, a value of the seed's type, a list's two forms (X12); <c>Min()</c>
    /// and <c>Max()</c> of the items, and <c>Min(selector)</c> and <c>Max(selector)</c> of each item's result, a <c>T?</c>, <c>null</c> for
    /// a view with no items (issue 525, comment 7253279135, Q16).
    /// </summary>
    private Typed CheckViewMember(ParallelViewType view, MemberAccess m, CallExpression c)
    {
        if (parallel is null)
        {
            parallelReported.Clear(); // Z12: a body read again, as the checker reads some, reports again
        }

        if (RefusesTypeArguments(c, $"`{m.Member}`"))
        {
            return Typed.Error;
        }

        var item = view.Element;
        var test = new FunctionType([item], Types.Bool);
        switch (m.Member)
        {
            case "Select":
                return ViewFunctionMember(view, c, "Select", "selector", CallKind.ViewSelect, f => ViewResult(f.Result, c, "Select") ? new ParallelViewType(f.Result) : null);
            case "OrderBy":
                return ViewFunctionMember(view, c, "OrderBy", "keySelector", CallKind.ViewOrderBy, f => ViewResult(f.Result, c, "OrderBy") && Orders(f.Result, c.Line, $"`OrderBy` orders the items of {Types.A(view)} by a key of {Types.A(f.Result)}") ? view : null);
            case "Sum" when c.Arguments.Count == 0:
                return Summed(item, c) ? ViewSlots(c, CallKind.ViewSum, [], item, "Sum()") : Typed.Error;
            case "Sum":
                return ViewFunctionMember(view, c, "Sum", "selector", CallKind.ViewSum, f => ViewResult(f.Result, c, "Sum") && Summed(f.Result, c) ? f.Result : null);
            case "Where":
                return ViewSlots(c, CallKind.ViewWhere, [new Slot("test", test, false, false, false)], view, $"Where({test} test)");
            case "Any":
                return ViewSlots(c, CallKind.ViewAny, [new Slot("test", test, false, false, false)], Types.Bool, $"bool Any({test} test)");
            case "All":
                return ViewSlots(c, CallKind.ViewAll, [new Slot("test", test, false, false, false)], Types.Bool, $"bool All({test} test)");
            case "ForEach":
                var action = new FunctionType([item], Types.Void);
                return ViewSlots(c, CallKind.ViewForEach, [new Slot("action", action, false, false, false)], Types.Void, $"void ForEach({action} action)");
            case "Aggregate":
                return ViewAggregate(item, c);
            case "ToList":
                return ViewSlots(c, CallKind.ViewToList, [], new ListType(item), $"List<{item}> ToList()");
            case "Min" or "Max" when c.Arguments.Count == 0:
                return Least(item, c, m.Member) ? ViewSlots(c, m.Member == "Min" ? CallKind.ViewMin : CallKind.ViewMax, [], Types.Nullable(item), $"{item}? {m.Member}()") : Typed.Error;
            case "Min" or "Max":
                var kind = m.Member == "Min" ? CallKind.ViewMin : CallKind.ViewMax;
                return ViewFunctionMember(view, c, m.Member, "selector", kind, f => ViewResult(f.Result, c, m.Member) && Least(f.Result, c, m.Member) ? Types.Nullable(f.Result) : null);
            default:
                Report(ErrorIds.UnknownName, m.Line, $"{Types.A(view)} has no member `{m.Member}` (Z9, V10)");
                CheckArgumentsLoosely(c);
                return Typed.Error;
        }
    }

    /// <summary>
    /// Z9: <c>Aggregate</c> in C#'s two forms, read as a list's are (X12; section 6, "Forms", the owner, 2026-11-29, issue 626, comment
    /// 7258003647, Q-D), its function a body (Z12); <c>Aggregate(func)</c> of a nullable item type is <c>not supported</c>, as <c>Min</c>
    /// and <c>Max</c> of one are, since its <c>null</c> would not tell a view with no items.
    /// </summary>
    private Typed ViewAggregate(KurzType item, CallExpression c)
    {
        if (c.Arguments.Count == 1 && Types.NonNull(item) is not null)
        {
            NotSupported(c.Line, $"`Aggregate` with no seed of {Types.A(item)} on a parallel view, whose `null` this build neither gives nor passes over (Z9)");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        var folded = CheckAggregate(c, new ListType(item), CallKind.ViewAggregate, "Z9");
        if (!folded.IsError)
        {
            // the function is the one argument, or the one named `func`, or the second
            var func = c.Arguments.Count == 1 ? c.Arguments[0] : c.Arguments.FirstOrDefault(a => a.Name == "func") ?? c.Arguments[1];
            ViewBody(func.Value, CallKind.ViewAggregate);
        }

        return folded;
    }

    /// <summary>Z9: a member whose slots the call's arguments fit as any call's do (F13), each function among them a body (Z12).</summary>
    private Typed ViewSlots(CallExpression c, CallKind kind, List<Slot> slots, KurzType result, string form)
    {
        var candidate = new Candidate { Slots = slots, Result = result, Form = form };
        var typed = Record(c, kind, Call([candidate], c, null, out var picked), picked);
        if (!typed.IsError && picked is not null)
        {
            for (var i = 0; i < c.Arguments.Count; i++)
            {
                if (picked.Binding[i] >= 0 && slots[picked.Binding[i]].Type is FunctionType)
                {
                    ViewBody(c.Arguments[i].Value, kind);
                }
            }
        }

        return typed;
    }

    /// <summary>
    /// Z9: a member of one argument, a function of one item whose result its body gives, as C#'s <c>Select</c> infers its <c>TResult</c>
    /// from its <c>selector</c> (X8's <c>SortBy</c>); <paramref name="result"/> gives the call's type, or null where it reported why not.
    /// </summary>
    private Typed ViewFunctionMember(ParallelViewType view, CallExpression c, string member, string slot, CallKind kind, Func<FunctionType, KurzType?> result)
    {
        if (c.Arguments.Count != 1 || (c.Arguments[0].Name is { } named && named != slot) || (Unwrap(c.Arguments[0].Value) is LambdaExpression { Parameters.Count: not 1 }))
        {
            Report(ErrorIds.ArgumentMismatch, c.Line, $"`{member}` takes one argument, `{slot}`, a function of one item, {Types.A(view.Element)} (Z9, F11)");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        var argument = c.Arguments[0].Value;
        var made = CheckExpression(argument, null, given: [view.Element]);
        if (made.IsError)
        {
            return Typed.Error;
        }

        if (made.Type is not FunctionType f || f.Parameters.Count != 1 || !Types.Same(f.Parameters[0], view.Element) || Types.IsVoid(f.Result))
        {
            Report(ErrorIds.TypeMismatch, argument.Line, $"`{member}` takes a function of {Types.A(view.Element)} that gives a value, where {Types.A(made.Type)} stands (Z9, F11)");
            return Typed.Error;
        }

        if (result(f) is not { } type)
        {
            return Typed.Error;
        }

        var candidate = new Candidate { Slots = [new Slot(slot, f, false, false, false)], Binding = [0], Result = type };
        Record(c, kind, new Typed(type), candidate);
        ViewBody(argument, kind);
        return new Typed(type);
    }

    /// <summary>Z13: a body's result that is a union is <c>not supported</c>, as the read would take its error case out (section 5's unwrap rule).</summary>
    private bool ViewResult(KurzType result, CallExpression c, string member)
    {
        if (result is UnionType)
        {
            NotSupported(c.Line, $"a body of `{member}` whose result is {Types.A(result)}, whose cases this build does not take out at the read of a parallel view (Z13)");
            return false;
        }

        return true;
    }

    /// <summary>Z9: what <c>Sum</c> adds, an integer type of at least 32 bits or a floating-point type, with the overflow of <c>+</c> (T4, T5).</summary>
    private bool Summed(KurzType type, CallExpression c)
    {
        if ((Types.IsInteger(type) && !Types.IsNarrow(type)) || Types.IsFloating(type))
        {
            return true;
        }

        if (Types.IsNumber(type))
        {
            NotSupported(c.Line, $"`Sum` of {Types.A(type)} on a parallel view, which this build does not add (Z9)");
        }
        else if (!Types.IsError(type))
        {
            Report(ErrorIds.TypeMismatch, c.Line, $"`Sum` adds numbers, and {Types.A(type)} is none (Z9, T2)");
        }

        return false;
    }

    /// <summary>
    /// Z9: what <c>Min</c> and <c>Max</c> compare, a type a sort orders (X8), of which a nullable one is <c>not supported</c>, as whether
    /// its <c>null</c> is a value they give or one they pass over is no answer's (issue 525, comment 7253279135, Q16, answers the empty view
    /// alone).
    /// </summary>
    private bool Least(KurzType type, CallExpression c, string member)
    {
        if (Types.NonNull(type) is not null)
        {
            NotSupported(c.Line, $"`{member}` of {Types.A(type)} on a parallel view, whose `null` this build neither gives nor passes over (Z9)");
            return false;
        }

        return Orders(type, c.Line, $"`{member}` compares the values of {Types.A(type)}");
    }

    /// <summary>
    /// Z12: a body takes what it captures and its item as a message's arguments cross (U12): a mutable class instance only where each
    /// read of it is an argument after <c>copy</c>, else <c>capture-needs-word</c>. A body that is no lambda written at the call, a
    /// variable's function among them, whose captures nothing here reads, is <c>not supported</c>; a function's name is no value (F11).
    /// </summary>
    private void ViewBody(Expression body, CallKind kind)
    {
        if (Unwrap(body) is not LambdaExpression l)
        {
            NotSupported(body.Line, $"a body of a parallel view's `{kind.ToString()[4..]}` that is no lambda written at the call, whose captured values this build does not read (Z12)");
            return;
        }

        var info = model.LambdaOf(l);
        var takes = new HashSet<VariableSymbol>(info.Captures.Concat(info.Parameters), ReferenceEqualityComparer.Instance);
        Crossings(visit => SyntaxCopy.Walk(new ExpressionStatement(l.Line, l), visit), takes.Contains, ViewWords);
    }
}
