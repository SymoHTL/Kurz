using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary>
/// Chapter 22: the parallel view <c>xs.Parallel()</c> of a list (Z9), which its <c>ForEach</c>, a query (Q2) and a <c>for</c> loop read. A view
/// stands only before that member, as the source of a query and as the collection of a <c>for</c> loop, so that it is read where it is written
/// and once (Z10). A body takes a mutable class instance, captured or as its item, only after <c>copy</c>, by the crossing rule of a message's
/// arguments (Z12, U12).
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

        NotSupported(expression.Line, "a parallel view that stands where nothing reads it: this build reads a view in the expression that makes it, before `ForEach`, as the source of a query or as the collection of a `for` loop (Z10)");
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

    /// <summary> Z9: a member of a parallel view: <c>ForEach(action)</c>, which gives nothing, its action a body (Z12). What gives a
    /// value is a query over the view (Q2), which the error of C#'s names writes.
    /// </summary>
    private Typed CheckViewMember(ParallelViewType view, MemberAccess m, CallExpression c)
    {
        if (parallel is null)
        {
            parallelReported.Clear(); // Z12: a body read again, as the checker reads some, reports again
        }

        if (m.Member != "ForEach")
        {
            if (QueryInstead(c, m, view) is { } query)
            {
                return query;
            }

            Report(ErrorIds.UnknownName, m.Line, $"{Types.A(view)} has no member `{m.Member}` (Z9, V10)");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        if (RefusesTypeArguments(c, "`ForEach`"))
        {
            return Typed.Error;
        }

        var action = new FunctionType([view.Element], Types.Void);
        List<Slot> slots = [new Slot("action", action, false, false, false, ItemFunctionText(c, view.Element, Types.Void))];
        var candidate = new Candidate { Slots = slots, Result = Types.Void, Form = $"void ForEach({action} action)" };
        var typed = Record(c, CallKind.ViewForEach, Call([candidate], c, null, out var picked), picked);
        if (!typed.IsError)
        {
            ViewBody(c.Arguments.Single().Value);
        }

        return typed;
    }

    /// <summary>
    /// Z12: a body takes what it captures and its item as a message's arguments cross (U12): a mutable class instance only where each
    /// read of it is an argument after <c>copy</c>, else <c>capture-needs-word</c>. A body that is no lambda written at the call, a
    /// variable's function among them, whose captures nothing here reads, is <c>not supported</c>; a function's name is no value (F11).
    /// </summary>
    private void ViewBody(Expression body)
    {
        if (Unwrap(body) is not LambdaExpression l)
        {
            NotSupported(body.Line, "a body of a parallel view's `ForEach` that is no lambda written at the call, whose captured values this build does not read (Z12)");
            return;
        }

        if (!model.HasLambda(l))
        {
            return; // the call named what is wrong with it, a parameter of another type than the item's
        }

        var info = model.LambdaOf(l);
        var takes = new HashSet<VariableSymbol>(info.Captures.Concat(info.Parameters), ReferenceEqualityComparer.Instance);
        Crossings(visit => SyntaxCopy.Walk(new ExpressionStatement(l.Line, l), visit), takes.Contains, ViewWords);
    }
}
