using System.Collections.Immutable;
using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary>
/// T27 with F7: what the body of a lambda gave the call that infers its type arguments from it (<see cref="InferResults"/>), kept for a second
/// question of the same call, and the type of its own that a lambda with written types has where a call weighs it beside a union
/// (<see cref="FitsCase"/>). Such a lambda is read for that and then under the type it gets, and each of the two reads the
/// calls in the body, so that without what is kept each lambda inside another would double the readings (issue K1086). The reading under the
/// type is always made: it records what the program means and reports what is wrong, and a literal takes the type given there (L17).
/// </summary>
public sealed partial class Checker
{
    /// <summary>How many times the checker read the body of a lambda, for a test to hold to the depth of a nest of them.</summary>
    internal int LambdaReadings { get; private set; }

    /// <summary>
    /// What a body was read with and what came of it. A body read again under the same types, the same knowledge of its variables (N3) and the
    /// same moves (U12) gives the same types and has the same errors. <paramref name="Parameters"/> are the types the call passes and <paramref name="Text"/>
    /// the lambda's type in the text of a copy (T33); <paramref name="Scope"/> is the scope in the function around every lambda, whose variables the
    /// second question sees as they were, and <paramref name="Inside"/> the variables of the lambdas around this one, made anew at each reading of those.
    /// <paramref name="Body"/> is null where the question is the lambda's own type.
    /// </summary>
    private sealed record LambdaResult(
        IReadOnlyList<KurzType> Parameters,
        KurzType? Text,
        Scope Scope,
        List<(VariableSymbol Variable, KurzType? Text)> Inside,
        ImmutableHashSet<NullPath> Known,
        ImmutableDictionary<VariableSymbol, ImmutableHashSet<MoveSite>> Moved,
        BodyResults? Body)
    {
        /// <summary>The type the lambda has of its own, an error where its body has one, or where the question was what the body gives.</summary>
        public Typed Own { get; init; } = Typed.Error;
        /// <summary>What the body reported, which stands where nothing gave its type (<see cref="Candidate.Unreadable"/>).</summary>
        public List<Diagnostic> Errors { get; init; } = [];
    }

    /// <summary>
    /// T27 with F7: what the body of <paramref name="lambda"/> gives where the call passes it values of <paramref name="parameters"/>, and what
    /// it reports: <paramref name="function"/> is the type its parameter of the call writes, and <paramref name="slot"/> that type's result.
    /// </summary>
    private (BodyResults Body, List<Diagnostic> Errors) LambdaGives(LambdaExpression lambda, IReadOnlyList<KurzType> parameters, KurzType slot, FunctionType function)
    {
        var read = LambdaRead(lambda, parameters, new BodyResults(slot, function));
        return (read.Body!, read.Errors);
    }

    /// <summary>F7 (issue K1109): the type of its own that a lambda has whose parameters are written with the types <paramref name="parameters"/>.</summary>
    private Typed LambdaOwn(LambdaExpression lambda, IReadOnlyList<KurzType> parameters) => LambdaRead(lambda, parameters, null).Own;

    /// <summary>
    /// What a reading of the lambda found whose diagnostics are dropped, or the one kept that read it with the same. The kept ones go with the
    /// frame of the function around every lambda, so that another reading of the program (U46), another copy of the function (T33) and
    /// another method keep their own.
    /// </summary>
    private LambdaResult LambdaRead(LambdaExpression lambda, IReadOnlyList<KurzType> parameters, BodyResults? body)
    {
        var inside = new List<(VariableSymbol, KurzType?)>();
        var function = frame;
        for (; function.Outer is { } outer; function = outer)
        {
            for (var scope = function.Scope; scope is not null; scope = scope.Parent)
            {
                inside.AddRange(scope.Variables.Values.Select(v => (v, views.GetValueOrDefault(v))));
            }
        }

        var asked = new LambdaResult(parameters, givenTexts.GetValueOrDefault(lambda), function.Scope, inside, frame.Known, frame.Moves.Moved, body);
        if (!function.LambdaResults.TryGetValue(lambda, out var results))
        {
            function.LambdaResults[lambda] = results = [];
        }

        if (results.Find(r => SameQuestion(r, asked)) is { } kept)
        {
            TakeText(lambda); // as the lambda's check takes it
            return kept;
        }

        Push(drops: true);
        var own = CheckLambda(lambda, null, given: parameters, results: body);
        results.Add(asked with { Own = own, Errors = Pop(commit: false).FindAll(Fails) });
        return results[^1];
    }

    /// <summary>Whether two questions for what one lambda's body gives, or for the lambda's own type, read it with the same (<see cref="LambdaResult"/>).</summary>
    private static bool SameQuestion(LambdaResult a, LambdaResult b) =>
        ReferenceEquals(a.Scope, b.Scope)
        && Types.AllSame(a.Parameters, b.Parameters)
        && SameText(a.Text, b.Text)
        && SameBody(a.Body, b.Body)
        && a.Inside.Count == b.Inside.Count
        && a.Inside.Zip(b.Inside).All(v => SameVariable(v.First.Variable, v.Second.Variable) && SameText(v.First.Text, v.Second.Text))
        && a.Known.Select(p => (Place(a, p.Root), p.Fields)).ToHashSet().SetEquals(b.Known.Select(p => (Place(b, p.Root), p.Fields)))
        && a.Moved.SelectMany(m => m.Value.Select(s => (Place(a, m.Key), s))).ToHashSet().SetEquals(b.Moved.SelectMany(m => m.Value.Select(s => (Place(b, m.Key), s))));

    private static bool SameText(KurzType? a, KurzType? b) => a is null || b is null ? a is null && b is null : Types.Same(a, b);

    /// <summary>A lambda's variable at one reading and at another: the same declaration, with the same type and the same word <c>move</c>, which the lambda's type gives (U12).</summary>
    private static bool SameVariable(VariableSymbol a, VariableSymbol b) =>
        ReferenceEquals(a, b) || (a.Name == b.Name && a.Line == b.Line && a.Move == b.Move && a.Mut == b.Mut && a.Kind == b.Kind && Types.Same(a.Type, b.Type));

    /// <summary>Whether two questions ask a body for the same: for the lambda's own type both, or for what it gives where the same cases can leave it (O3) and its parameters take the same word (U12).</summary>
    private static bool SameBody(BodyResults? a, BodyResults? b) =>
        a is null || b is null ? a is null && b is null : SameCases(a.Slot, b.Slot) && Types.SameMoves(a.Function, b.Function);

    /// <summary>
    /// O3: whether the same cases can leave a body whose result is written so: the same type, or two of which neither is a union nor has an
    /// error, so that two functions of one name whose lambdas take the same share a reading (F13).
    /// </summary>
    private static bool SameCases(KurzType a, KurzType b) => Types.Same(a, b) || (a is not (UnionType or ErrorType) && b is not (UnionType or ErrorType));

    /// <summary>A variable for a comparison of two readings: its place among those of the lambdas around, else itself.</summary>
    private static object Place(LambdaResult of, VariableSymbol variable) =>
        of.Inside.FindIndex(v => ReferenceEquals(v.Variable, variable)) is >= 0 and var at ? at : variable;
}
