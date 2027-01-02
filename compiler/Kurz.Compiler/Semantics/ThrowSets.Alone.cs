using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary> E9: the calls alone on a line whose value nobody takes and which reach nothing outside of them. Each such statement is read by the
/// pass of F19 as a unit of its own, for which every variable that the statement does not declare stands outside, so that a change of one is a
/// reach as a change of an instance from there is. The pass is F19's but for one thing: what only asks something, the clock, a file's bytes, a
/// random number, reaches nothing here, since nobody sees that it was asked.
/// </summary>
public sealed partial class ThrowSets
{
    private bool alone;

    /// <summary>
    /// E9: the kinds of <see cref="Reaching"/> that ask something outside and leave it as it was, and those that make a <c>Command</c>, which
    /// runs nothing before one of its members does.
    /// </summary>
    public static IReadOnlySet<CallKind> Asking { get; } = new HashSet<CallKind>
    {
        CallKind.FileOpen, CallKind.FileReadAll, CallKind.FileReadAllLines, CallKind.FileSize, CallKind.FileExists, CallKind.FileModified,
        CallKind.FileKindOf, CallKind.FileLinkTarget, CallKind.FileGetMode, CallKind.DirectoryList, CallKind.EnvironmentArgs, CallKind.EnvironmentVariable, CallKind.EnvironmentCurrentDirectory, CallKind.EnvironmentProcessPath, CallKind.SecureRandom,
        CallKind.CommandNew, CallKind.CommandAdd, CallKind.CommandArgs, CallKind.CommandStream, CallKind.CommandInput, CallKind.CommandTimeout,
    };

    /// <summary>E9: the functions of <see cref="OfTheRuntime"/> that ask something outside and leave it as it was.</summary>
    public static IReadOnlySet<string> AskingTheRuntime { get; } = new HashSet<string> { "Unguessable", "Random" };

    /// <summary>A statement that is a call whose value nobody takes, read by itself; one node of the tree is one unit, whatever its text.</summary>
    private sealed class Lone(SemanticModel model, Expression code)
    {
        public SemanticModel Model { get; } = model;

        public Expression Code { get; } = code;
    }

    /// <summary>
    /// E9: the lint <c>unused-value</c> at each of the statements, calls of the program alone on a line, that gives a value and reaches nothing
    /// outside, with a text of its own where the call can leave the code by a case it passes on (<paramref name="statements"/> says of each whether
    /// it does) or by a <c>throw</c> it reaches. A statement that is read more than once, in the copies of a function that reads its type (T33) or in
    /// the block of a keyword's use that its template holds twice (J4), is one lint, and only where each of its readings reaches nothing.
    /// </summary>
    public IReadOnlyList<Diagnostic> Unused(IReadOnlyList<(ExpressionStatement Statement, bool PassesOn)> statements)
    {
        var model = program.Model;
        var roots = statements.Where(s => model.HasType(s.Statement.Expression) && !Types.IsVoid(model.TypeOf(s.Statement.Expression).Type))
            .Select(s => (s.Statement, s.PassesOn, Key: new Lone(model, s.Statement.Expression)))
            .ToList();
        if (roots.Count == 0)
        {
            return [];
        }

        alone = true;
        Instantiations();
        Settle(roots.Select(r => (object)r.Key).ToList(), whether: true);
        return roots.GroupBy(r => r.Statement.Expression.Origin, ReferenceEqualityComparer.Instance)
            .Where(g => g.All(r => units[r.Key].Flow.Breaks == Nowhere && !Leaves(units[r.Key].Flow)))
            .Select(g => Diagnostic.Warning(LintIds.UnusedValue, g.First().Statement.Line, g.Any(r => r.PassesOn || Throws(r.Key))
                ? "nobody takes the value of this call, which can only fail (E9)"
                : "nobody takes the value of this call, and it changes nothing else: use the value or take the call out (E9)"))
            .OrderBy(d => d.Line)
            .ToList();
    }

    // whether the statement has code of its own, the arms of its `else`, that leaves the code around it: what it is written for is that way out
    private static bool Leaves(Flow flow) =>
        flow.Nodes.Any(n => !n.InLambda && n.Node is ReturnStatement or BreakStatement or ContinueStatement or ThrowStatement or FailStatement or DecisionStatement);

    // whether the program's code that the unit runs holds a `throw` (O6), one of a lambda too, but for a lambda that a function gives as its result, which
    // it makes and does not run, where no code here calls a function value; one of `std/`, where the system gives no random byte, is as an error of the
    // runtime, which no text here names
    private bool Throws(object key, bool given = false)
    {
        var calls = false;
        var met = new HashSet<object>(new UnitKeys()) { key };
        var pending = new Queue<object>([key]);
        while (pending.TryDequeue(out var next))
        {
            var flow = units[next].Flow;
            var made = flow.Nodes.Where(n => n.InGiven && !given).Select(n => n.Node).ToHashSet(ReferenceEqualityComparer.Instance);
            var run = flow.Nodes.Select(n => n.Node).Where(n => !made.Contains(n)).ToList();
            if (flow.File == 0 && run.Any(n => n is ThrowStatement))
            {
                return true;
            }

            calls |= run.OfType<CallExpression>().Any(c => (flow.Model!.HasCall(c) ? c : flow.Model.IsChainCall(c, out var chain) ? chain.Call : null) is { } call
                && flow.Model.HasCall(call) && flow.Model.CallOf(call).Kind == CallKind.Value);
            var apart = new HashSet<object>(made.SelectMany(n => flow.At.GetValueOrDefault((Node)n!) ?? []), ReferenceEqualityComparer.Instance);
            foreach (var edge in units[next].Edges.Where(e => e.Runs && !e.Crosses && !apart.Contains(e) && met.Add(e.Unit)))
            {
                pending.Enqueue(edge.Unit);
            }
        }

        return !given && calls && Throws(key, given: true);
    }
}
