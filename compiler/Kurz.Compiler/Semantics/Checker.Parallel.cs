using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary> Chapter 22: the block <c>parallel { ... }</c>, whose statements run at once (Z1). It is no scope: a statement declares the names no
/// variable before the block holds, and they stand after it (Z2). A statement that reads a variable another statement of the block assigns is
/// <c>sibling-read</c> (Z3); one that assigns a variable declared before the block or by another statement is <c>capture-assign</c>, as a lambda's
/// assignment of a variable around it (Z4, F11); and what a statement takes from around the block crosses as a message's arguments do, a mutable class
/// instance only after <c>copy</c>, else <c>capture-needs-word</c> (Z5, U12). The emitter runs each statement of the block, the one of a block of one
/// among them, as the block of an <c>attempt</c> runs, which the model records of it (<see cref="ParallelStatement"/>; <c>compiler/README.md</c>), and
/// the checker says <c>not supported</c> to a jump that leaves a statement (Z1), to a statement that names the type around it, to a value no word makes
/// cross or that the build does not copy (Z5), and to <c>move</c> of the variable a <c>for</c> loop around the block declares (Z5, U12). <c>move</c>
/// before a variable declared before the block hands the one statement it stands in the instance itself, with no copy, and ends the variable at the
/// block (Z5), but for the blocks the instance shares with other code, its own among them where another holder holds it too, which are copied whole at
/// the statement's start (Z5); the emitter decides where the copy is left out, in the top-level code alone, and copies the instance elsewhere, a limit
/// of this build (Z5).
/// </summary>
public sealed partial class Checker
{
    /// <summary>Z2 to Z5: the innermost <c>parallel</c> block being read, null outside one.</summary>
    private ParallelRead? parallel;

    /// <summary>Z1, Z5: what a <c>parallel</c> block reported, so that a block inside a statement of another reports it once.</summary>
    private readonly HashSet<object> parallelReported = new(ReferenceEqualityComparer.Instance);

    /// <summary>Z5: the reads in a statement that a <c>move</c> in a statement after it reported, so that a block inside a statement and the block around it report each once.</summary>
    private readonly HashSet<NameExpression> handedReported = new(ReferenceEqualityComparer.Instance);

    /// <summary>A <c>parallel</c> block being read.</summary>
    private sealed class ParallelRead
    {
        public ParallelRead? Outer { get; init; }

        /// <summary>Z4, Z5: the variables visible where the block starts.</summary>
        public HashSet<VariableSymbol> Around { get; } = new(ReferenceEqualityComparer.Instance);

        /// <summary>Z3, Z4: the variables another statement declares, those of the statements read before and a stand-in for each name a statement after declares.</summary>
        public HashSet<VariableSymbol> Siblings { get; } = new(ReferenceEqualityComparer.Instance);

        /// <summary>Z2, Z3: the stand-ins among <see cref="Siblings"/>, each of which gives way to a declaration of its name in a scope of the statement being read.</summary>
        public HashSet<VariableSymbol> StandIns { get; } = new(ReferenceEqualityComparer.Instance);
    }

    /// <summary>
    /// Z1 to Z5: the statements of the block in the order they are written, in the scope around it (Z2). While a statement is read, each
    /// name a statement after it declares stands for a variable of the error type that counts as another statement's, so that a read of
    /// it is <c>sibling-read</c> and no <c>unknown-name</c> (E1); the names of a statement read before it are the variables it declared.
    /// A stand-in gives way inside a block or a lambda of the statement that declares its name there, a loop's variable, a binding of an
    /// arm and a lambda's parameter among them, so that a read in another branch of the statement is still <c>sibling-read</c> (Z3).
    /// What each statement takes from before the block and what it declares are recorded for the emitter (<see cref="ParallelStatement"/>).
    /// </summary>
    private Flow CheckParallel(Block block)
    {
        if (parallel is null)
        {
            parallelReported.Clear(); // a body read again, as the checker reads some, reports again
            handedReported.Clear();
        }

        var read = new ParallelRead { Outer = parallel };
        read.Around.UnionWith(Visible());
        JumpsOut(block);
        var declares = block.Statements.Select(s => Declared(s).ToHashSet(StringComparer.Ordinal)).ToList();
        var flow = Flow.Completes;
        var unreached = frame.Unreached;
        var start = frame.Known;
        var shown = start; // N3: what holds after the block
        parallel = read;
        var recorded = new List<ParallelStatement>();
        var reads = new List<Dictionary<VariableSymbol, NameExpression>>(); // each statement's first read of each variable it takes
        for (var i = 0; i < block.Statements.Count; i++)
        {
            var statement = block.Statements[i];
            var standIns = new List<VariableSymbol>();
            foreach (var name in declares.Skip(i + 1).SelectMany(d => d).Distinct(StringComparer.Ordinal).Where(n => !declares[i].Contains(n) && Declarable(n)).ToList())
            {
                var standIn = new VariableSymbol(name, Types.Error, false, VariableKind.Local, statement.Line) { Read = true };
                frame.Scope.Variables[name] = standIn;
                read.Siblings.Add(standIn);
                read.StandIns.Add(standIn);
                standIns.Add(standIn);
            }

            var before = new HashSet<VariableSymbol>(frame.Scope.Variables.Values, ReferenceEqualityComparer.Instance);
            frame.Unreached = unreached; // F3, N3: every statement starts with the block, so one that ends leaves the others reached
            frame.Known = start; // and a check in one says nothing in another (issue K962)
            if (CheckStatement(statement) == Flow.Ends)
            {
                flow = Flow.Ends; // the block's flow ends as a whole, at its end
            }

            shown = shown.Except(start.Except(frame.Known)).Union(frame.Known.Except(start)); // the block ends where every statement did

            foreach (var standIn in standIns)
            {
                if (frame.Scope.Variables.TryGetValue(standIn.Name, out var held) && ReferenceEquals(held, standIn))
                {
                    frame.Scope.Variables.Remove(standIn.Name);
                }

                read.Siblings.Remove(standIn);
                read.StandIns.Remove(standIn);
            }

            var declared = frame.Scope.Variables.Values.Where(v => !before.Contains(v)).ToList();
            read.Siblings.UnionWith(declared); // Z3: what this statement declared
            var moves = new List<(VariableSymbol Variable, NameExpression Move)>();
            var firsts = new Dictionary<VariableSymbol, NameExpression>(ReferenceEqualityComparer.Instance);
            var captures = Crossings(statement, read, moves, firsts);
            recorded.Add(new ParallelStatement(captures, declared, TakenWithMove(moves, reads, recorded)));
            reads.Add(firsts);
        }

        model.RecordParallel(block, recorded);
        parallel = read.Outer;
        frame.Unreached = unreached;
        frame.Known = shown;
        return flow;
    }

    /// <summary>The variables visible here, those of the functions around a lambda the code stands in among them, as <c>Lookup</c> finds them.</summary>
    private IEnumerable<VariableSymbol> Visible()
    {
        var around = frame;
        var scope = around.Scope;
        while (true)
        {
            for (var s = scope; s is not null; s = s.Parent)
            {
                foreach (var v in s.Variables.Values)
                {
                    yield return v;
                }
            }

            if (!around.IsLambda || around.Outer is null)
            {
                yield break;
            }

            scope = around.CapturedScope;
            around = around.Outer;
        }
    }

    /// <summary>Z2: the names a statement of the block declares at its own level, a <c>parallel</c> block in it among that level.</summary>
    private static IEnumerable<string> Declared(Statement statement) => statement switch
    {
        AssignOrDeclare a => [a.Name],
        VariableDeclaration v when !IsState(v) => [v.Name],
        Block { Parallel: true } inner => inner.Statements.SelectMany(Declared),
        _ => [],
    };

    /// <summary>
    /// Z2, Z3: the variable a declaration of <paramref name="name"/> meets here, where a stand-in of a <c>parallel</c> block around it
    /// gives way, since the statement being read declares the name in a scope of its own (<see cref="CheckParallel"/>).
    /// </summary>
    private VariableSymbol? MetByDeclaration(string name) =>
        Lookup(name, capture: false).Variable is { } v && StandsIn(v) ? null : Lookup(name).Variable;

    /// <summary>Z2, Z3: whether <paramref name="variable"/> is the stand-in of a <c>parallel</c> block around the code being read.</summary>
    private bool StandsIn(VariableSymbol variable)
    {
        for (var p = parallel; p is not null; p = p.Outer)
        {
            if (p.StandIns.Contains(variable))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Z2 with V9 and F16: whether a statement's <c>name = value</c> or declaration of <paramref name="name"/> declares a variable here.</summary>
    private bool Declarable(string name) =>
        Lookup(name, capture: false).Variable is null && !IsDeclaredName(name) && !IsTypeParameterName(name) && frame.Reserved?.Contains(name) != true;

    /// <summary> Z1: a <c>return</c>, <c>break</c> or <c>continue</c> that would leave a statement of the block is <c>not supported</c>, a
    /// jump inside a lambda or a loop of the statement excepted.
    /// </summary>
    private void JumpsOut(Block block) =>
        new KeywordWalk((s, loops, lambda) =>
        {
            if (!lambda && (s is ReturnStatement || (loops == 0 && s is BreakStatement or ContinueStatement)) && parallelReported.Add(s))
            {
                NotSupported(s.Line, "a `return`, `break` or `continue` that leaves a statement of a `parallel` block (Z1)");
            }
        }).Statements(block.Statements);

    /// <summary>
    /// Z5, U12: what a statement takes from around the block crosses as a message's arguments do: a value, an immutable class instance
    /// and an actor's reference with no word, and a value that needs a word only where each read of it in the statement is the argument
    /// of a call after <c>copy</c> or <c>move</c>, else <c>capture-needs-word</c> at the first other read that no <c>used-after-move</c>
    /// names. A value that reaches a pointer or a view, one no word makes cross, one the build does not copy, and <c>this</c> or a member
    /// of the type around it are <c>not supported</c>. The variables it takes, in the order of their first read, which the emitter copies
    /// into the statement's heap, but for those it takes with <c>move</c>, put into <paramref name="moves"/> at each <c>move</c>, whose
    /// instance the emitter hands it, with no copy where the code around the block is the top-level code, but for a block the instance
    /// shares with other code, its own among them where another holder holds it too, which it copies whole (Z5); the first read of each
    /// in <paramref name="firsts"/>.
    /// </summary>
    private List<VariableSymbol> Crossings(Statement statement, ParallelRead read, List<(VariableSymbol Variable, NameExpression Move)> moves, Dictionary<VariableSymbol, NameExpression> firsts) =>
        Crossings(visit => SyntaxCopy.Walk(statement, visit), read.Around.Contains, BlockWords, moves, firsts);

    /// <summary>
    /// The words a refusal of <see cref="Crossings(Action{Action{Expression}}, Func{VariableSymbol, bool}, CrossingWords, List{ValueTuple{VariableSymbol, NameExpression}}?, Dictionary{VariableSymbol, NameExpression}?)"/>
    /// names its taker with: who takes, what it takes into, the rule, and why <c>move</c> is <c>not supported</c>, null where the taker
    /// takes the instance a <c>move</c> names.
    /// </summary>
    private sealed record CrossingWords(string Taker, string Into, string Rule, string? Moved);

    /// <summary>Z5: the words of a statement of a <c>parallel</c> block, which takes the instance a <c>move</c> names.</summary>
    private static readonly CrossingWords BlockWords = new("a statement of a `parallel` block", "statement", "Z5", null);

    /// <summary>U47 with Z5: the words of the block of an <c>attempt</c>, which takes the instance a <c>move</c> names (<see cref="TakenAtBlock"/>).</summary>
    private static readonly CrossingWords AttemptWords = new("the block of an `attempt`", "block", "U47", null);

    /// <summary>Z5, U47: the words of <c>capture-needs-word</c> where the taker takes the instance a <c>move</c> names.</summary>
    private const string HandsWithMove = ", or with `move` before it, which hands it the instance and ends the variable at the block";

    /// <summary>
    /// Z5, Z12, U12: what the code <paramref name="walk"/> visits takes of the variables <paramref name="takes"/> names crosses as a
    /// message's arguments do, the refusals named by <paramref name="words"/>.
    /// </summary>
    private List<VariableSymbol> Crossings(Action<Action<Expression>> walk, Func<VariableSymbol, bool> takes, CrossingWords words, List<(VariableSymbol Variable, NameExpression Move)>? moves = null, Dictionary<VariableSymbol, NameExpression>? firsts = null)
    {
        var names = new List<NameExpression>();
        var worded = new HashSet<NameExpression>(ReferenceEqualityComparer.Instance);
        var moved = new List<NameExpression>();
        ThisExpression? self = null;
        walk(e =>
        {
            switch (e)
            {
                case NameExpression n:
                    names.Add(n);
                    break;
                case ThisExpression t:
                    self ??= t;
                    break;
                case CallExpression c:
                    foreach (var x in c.Arguments)
                    {
                        if (Unwrap(x.Value) is NameExpression argument && x.Word == ArgumentWord.Copy)
                        {
                            worded.Add(argument);
                        }
                        else if (Unwrap(x.Value) is NameExpression taken && x.Word == ArgumentWord.Move)
                        {
                            worded.Add(taken);
                            moved.Add(taken);
                        }
                    }

                    break;
                default:
                    break;
            }
        });
        var member = names.FirstOrDefault(n => !model.IsVariable(n) && IsMemberName(n.Name));
        if ((self ?? (Node?)member) is { } named && parallelReported.Add(named))
        {
            NotSupported(named.Line, $"{words.Taker} that names `this`, a field, a method or a property of the type around it, which this build does not take into the {words.Into} ({words.Rule})");
        }

        foreach (var n in moved.Where(n => model.IsVariable(n) && takes(model.VariableOf(n))))
        {
            if (words.Moved is null)
            {
                moves?.Add((model.VariableOf(n), n)); // Z5: the statement takes the instance itself
            }
            else if (parallelReported.Add(n))
            {
                NotSupported(n.Line, $"`move {n.Name}` in {words.Taker}, {words.Moved} ({words.Rule}, U12)");
            }
        }

        var taken = new List<VariableSymbol>();
        foreach (var group in names.Where(n => model.IsVariable(n) && takes(model.VariableOf(n))).GroupBy(model.VariableOf))
        {
            var v = group.Key;
            taken.Add(v);
            if (Types.IsError(v.Type))
            {
                continue;
            }

            var reads = group.OrderBy(n => n.Line).ToList();
            if (firsts is not null)
            {
                firsts[v] = reads[0];
            }

            var (kind, why, limited, raw) = CrossingOf(v.Type);
            if (raw is not null)
            {
                Once(reads[0], () => NotSupported(reads[0].Line, $"{words.Taker} that takes `{v.Name}`, which reaches {raw} ({words.Rule}, U12)"));
            }
            else if (kind == ActorCrossing.MoveAlone && words.Moved is null && reads.FirstOrDefault(n => !moved.Contains(n) && !readsAfterMove.Contains(n)) is { } held)
            {
                // U12, S5: a handle, which `move` alone takes into the statement
                Once(held, () => Report(ErrorIds.CaptureNeedsWord, held.Line, $"{words.Taker} takes `{v.Name}`, which reaches {why}, only with `move` before it, which hands it over and ends the variable at the block ({words.Rule}, U12)"));
            }
            else if (kind == ActorCrossing.NeedsWord && reads.FirstOrDefault(n => !worded.Contains(n) && !readsAfterMove.Contains(n)) is { } bare)
            {
                var hands = words.Moved is null ? HandsWithMove : "";
                if (words.Moved is null && RetryMovedBefore(names, reads, bare) is { } retried)
                {
                    Once(bare, () => Report(ErrorIds.UsedAfterMove, bare.Line, UsedAfterRetry(v, retried, words.Taker)));
                    continue;
                }

                Once(bare, () => Report(ErrorIds.CaptureNeedsWord, bare.Line, $"{words.Taker} takes `{v.Name}`, which reaches {why}, only with `copy` before it, for a deep copy{hands} ({words.Rule}, U12)"));
            }
            else if (limited is not null || kind is ActorCrossing.Never || (kind is ActorCrossing.MoveAlone && words.Moved is not null))
            {
                Once(reads[0], () => NotSupported(reads[0].Line, $"{limited ?? why}, taken by {words.Taker} ({words.Rule}, U12)"));
            }
        }

        return taken;
    }

    /// <summary> Z5: the variables a statement takes with <c>move</c>, from its <paramref name="moves"/>, each of which it takes alone and which ends at the block: a read of it in a statement written before this one, its
    /// first read there, is <c>used-after-move</c> naming the line of the first <c>move</c>, as one statement alone takes it (assumed), and the flow ends it at that <c>move</c>, so that a read in a
    /// statement after this one or after the block is <c>used-after-move</c> as after any <c>move</c> (<see cref="UseOfMoved"/>). An earlier statement that took it with <c>move</c> took it first, so that this statement's
    /// <c>move</c> is the read the flow reports, once. <c>move</c> of the variable of a loop, whose list holds the instance too, is <c>not supported</c>, but inside the body of a <c>retry</c> that took it, a copy for each
    /// run (assumed: the build's reading, for a variable from outside the retry).
    /// </summary>
    private HashSet<VariableSymbol> TakenWithMove(List<(VariableSymbol Variable, NameExpression Move)> moves, List<Dictionary<VariableSymbol, NameExpression>> earlier, List<ParallelStatement> takers)
    {
        var taken = new HashSet<VariableSymbol>(ReferenceEqualityComparer.Instance);
        foreach (var (v, at) in moves.OrderBy(m => m.Move.Line))
        {
            if (taken.Contains(v))
            {
                continue;
            }

            if (model.LoopOf(v) is not null && !RetryCopies(v)) // assumed, a reading: but that run's copy, inside the body of a `retry` that took it
            {
                if (parallelReported.Add(at))
                {
                    NotSupported(at.Line, $"`move {at.Name}` of the variable of a loop in a statement of a `parallel` block, whose list holds the instance too (Z5, U12)");
                }

                continue;
            }

            taken.Add(v); // a block inside a statement takes it from the statement, which takes it from the code around the block
            model.RecordTaken(v);
            for (var k = 0; k < earlier.Count; k++)
            {
                if (earlier[k].TryGetValue(v, out var read) && !takers[k].Moves.Contains(v) && handedReported.Add(read))
                {
                    var diagnostic = Diagnostic.Error(ErrorIds.UsedAfterMove, read.Line, $"`{v.Name}` is used in a statement of a `parallel` block, and `move {at.Name}` at {Lined(at.Line)} hands it to another statement, which alone takes it; `copy` in place of that `move` keeps `{v.Name}` (Z5, U12)");
                    Add(diagnostic);
                    movedUses.Add((diagnostic, v, at.Line.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                }
            }

            HeldElsewhere(at, v);
            var site = new MoveSite(at.Line, at.Name, at, false);
            var moved = frame.Moves.Moved;
            if (!moved.TryGetValue(v, out var sites) || !sites.Any(s => s.Line == at.Line && !s.Earlier))
            {
                frame.Moves = frame.Moves.With(moved: moved.SetItem(v, sites is null ? [site] : sites.Add(site)));
            }
        }

        return taken;
    }

    /// <summary>Reports at <paramref name="at"/> once, whichever <c>parallel</c> block reads it first.</summary>
    private void Once(NameExpression at, Action report)
    {
        if (parallelReported.Add(at))
        {
            report();
        }
    }

    /// <summary>Z3: a read of a variable another statement of a <c>parallel</c> block around the read declares, that block's or an outer one's.</summary>
    private void SiblingRead(NameExpression n, VariableSymbol variable)
    {
        for (var p = parallel; p is not null; p = p.Outer)
        {
            if (p.Siblings.Contains(variable))
            {
                Report(ErrorIds.SiblingRead, n.Line, $"a statement of a `parallel` block reads `{n.Name}`, which another statement of the block assigns, while the statements run at once: read it after the block (Z3)");
                return;
            }
        }
    }

    /// <summary>
    /// F11, Z4: the text of <c>capture-assign</c> for a change of <paramref name="variable"/>, which <paramref name="change"/> names with
    /// <c>@</c> for the variable, where a lambda reads it from around it, or a statement of a <c>parallel</c> block changes one from before
    /// the block or of another statement; null where the change is the code's own.
    /// </summary>
    private string? Taken(VariableSymbol variable, bool captured, string name, string change) =>
        captured ? $"a lambda reads `{name}` and cannot {change.Replace("@", "it", StringComparison.Ordinal)} (F11)"
        : parallel is { } p && (p.Around.Contains(variable) || p.Siblings.Contains(variable))
        ? $"a statement of a `parallel` block cannot {change.Replace("@", $"`{name}`", StringComparison.Ordinal)}, which is declared before the block or by another of its statements, since the statements run at once: give the statement a variable of its own, or change `{name}` after the block (Z4, F11)"
        : clauseAround?.Contains(variable) == true
        ? $"a clause of a query over a parallel view cannot {change.Replace("@", $"`{name}`", StringComparison.Ordinal)}, which is declared before the query, since its rows are read at once (Z12, F11)"
        : null;
}
