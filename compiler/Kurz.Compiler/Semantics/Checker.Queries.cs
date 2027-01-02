using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary> V10, Q1: the names C# gives the queries of a list, which are no members of a list or of a parallel view here, since a
/// query has one form (section 12). The error of such a call writes the query that does its work, in the names the call has.
/// </summary>
public sealed partial class Checker
{
    /// <summary>The names a help line gives a row where the call names none, the first of them that names no variable.</summary>
    private static readonly string[] RowNames = ["x", "item", "row"];

    /// <summary>
    /// V10: the error of a call of a member of <paramref name="source"/>, a list or a parallel view, whose work a query does, its help
    /// line the query; null where the member is no such name.
    /// </summary>
    private Typed? QueryInstead(CallExpression c, MemberAccess m, KurzType source)
    {
        if (QueryOf(c, m, source is ParallelViewType) is not { } query)
        {
            return null;
        }

        var takes = m.Member == "Count" && source is ListType ? " that takes a condition" : ""; // a list has the property (M3)
        Add(Diagnostic.Error(ErrorIds.UnknownName, m.Line, $"{Types.A(source)} has no member `{m.Member}`{takes} (V10)") with { OwnHelp = $"write `{query}`" });
        CheckArgumentsLoosely(c);
        return Typed.Error;
    }

    /// <summary>
    /// Q1: whether the call is a part of a larger expression, in which a query stands in parentheses: an operand, a condition or a side of a
    /// conditional, an end of a range, or what a member, an index, <c>with</c> or a call reads. An argument, an item, a key and a hole end at
    /// a sign of their own.
    /// </summary>
    private bool InLarger(CallExpression c) => ReferenceEquals(place.Read, c) && place.Around switch
    {
        UnaryExpression or BinaryExpression or ConditionalExpression or RangeExpression or MemberAccess => true,
        IndexExpression i => ReferenceEquals(i.Target, c),
        WithExpression w => ReferenceEquals(w.Target, c),
        CallExpression outer => outer.Arguments.All(a => !ReferenceEquals(a.Value, c)),
        _ => false,
    };

    /// <summary>Q1: whether a comma follows the call, which the keys of <c>order by</c> and the function of <c>aggregate</c> would read as theirs.</summary>
    private bool BeforeComma(CallExpression c) => ReferenceEquals(place.Read, c) && place.Holder switch
    {
        CallExpression outer => outer.Arguments.SkipLast(1).Any(a => ReferenceEquals(a.Value, place.Held)),
        ListLiteral list => list.Items.SkipLast(1).Any(i => ReferenceEquals(i, place.Held)),
        WithExpression changed => changed.Assignments.SkipLast(1).Any(a => ReferenceEquals(a.Value, place.Held)),
        _ => false,
    };

    /// <summary>
    /// The query, or for <c>ForEach</c> the loop, that does what C#'s <c>Enumerable</c> does under the member's name, over the source and
    /// with the function the call writes, its first argument or the one C# names so, in parentheses where it needs them
    /// (<see cref="InLarger"/>, <see cref="BeforeComma"/>); <c>...</c> stands for what <see cref="SourceOf"/> does not write, for the body
    /// of a function that does not take one row, for a function the call leaves out, and for an argument a query has no place for. Null for
    /// another name.
    /// </summary>
    private string? QueryOf(CallExpression c, MemberAccess m, bool view)
    {
        var over = SourceOf(m.Target) ?? "...";
        var function = Given(0, "predicate", "selector", "keySelector", "action", "count");
        var lambda = function as LambdaExpression;
        var inside = m.Member == "Aggregate" ? c.Arguments.Select(a => Unwrap(a.Value)).OfType<LambdaExpression>().SelectMany(l => l.Parameters).Select(p => p.Name).ToList() : [];
        var row = lambda is { Parameters.Count: 1 } ? lambda.Parameters[0].Name : RowNames.FirstOrDefault(n => !inside.Contains(n) && Lookup(n, capture: false).Variable is null) ?? "...";
        // a value that is no function, as the 1 of `xs.Any(1, 2)`, is not called on the row
        var each = lambda is not null ? (lambda.Parameters.Count == 1 ? Written(lambda.ExpressionBody) : "...")
            : function is null ? (c.Arguments.Count == 0 && m.Member is "Sum" or "Min" or "Max" or "Average" ? row : "...")
            : function is NameExpression or MemberAccess or IndexExpression or CallExpression ? $"{Written(function)}({row})"
            : "...";
        var clause = (m.Member, c.Arguments.Count) switch
        {
            ("Where", _) => $"where {each}",
            ("Select", _) => $"select {each}",
            ("OrderBy", _) => $"order by {each}",
            ("OrderByDescending", _) => $"order by {each} descending",
            // `max -x` takes `x` from the largest row, since `max` may stand without a value (Q8)
            ("Sum" or "Min" or "Max" or "Average", _) => each.StartsWith('-') ? $"{Word()} ({each})" : $"{Word()} {each}",
            ("All", _) => $"all {each}",
            ("Any", 0) => "any",
            ("Any", _) => $"any {each}",
            ("Aggregate", < 2) => $"aggregate {Written(Given(0, "func"))}",
            ("Aggregate", _) => $"aggregate {Written(Given(0, "seed"))}, {Written(Given(1, "func"))}",
            ("First" or "Last" or "Distinct", 0) => Word(),
            ("Count", 0) => view ? "count" : null,
            ("First" or "Last" or "Count", _) => $"where {each} {Word()}",
            ("FirstOrDefault" or "LastOrDefault", 0) => Word()[..^"OrDefault".Length],
            ("FirstOrDefault" or "LastOrDefault", _) => $"where {each} {Word()[..^"OrDefault".Length]}",
            ("Take" or "Skip", 1) => $"{Word()} {Written(function)}",
            ("GroupBy", _) => $"group by {each} select ...",
            ("ToList", 0) when view => $"select {row}",
            ("ForEach", _) when !view => "",
            _ => null,
        };
        // Q8: `first` and `last` give null where C# gives the value its call names
        var otherwise = m.Member is "FirstOrDefault" or "LastOrDefault" ? Given(1, "defaultValue") : null;
        var places = m.Member == "Aggregate" || otherwise is not null ? 2 : 1;
        var query = $"from {row} in {over} {clause}{(c.Arguments.Count > places && clause?.EndsWith("...", StringComparison.Ordinal) == false ? " ..." : "")}";
        return clause switch
        {
            null => null,
            "" => $"for {row} in {over} {{ {each} }}",
            _ when otherwise is not null => InLarger(c) ? $"(({query}) ?? {Written(otherwise)})" : $"({query}) ?? {Written(otherwise)}",
            _ when InLarger(c) || (BeforeComma(c) && (m.Member is "OrderBy" or "OrderByDescending" || (m.Member == "Aggregate" && c.Arguments.Count < 2))) => $"({query})",
            _ => query,
        };

        // the argument C# gives one of the names, or the one at the place where it has none
        Expression? Given(int at, params string[] names) =>
            (c.Arguments.FirstOrDefault(a => a.Name is not null && names.Contains(a.Name)) ?? (at < c.Arguments.Count && c.Arguments[at].Name is null ? c.Arguments[at] : null)) is { } given ? Unwrap(given.Value) : null;

        string Word() => m.Member.ToLowerInvariant();

        static string Written(Expression? e) => e is LambdaExpression { ExpressionBody: { } body } l ? $"({string.Join(", ", l.Parameters.Select(p => p.Name))}) => {Written(body)}" : e is null ? "..." : SourceOf(e) ?? "...";
    }
}
