using System.Collections.Immutable;
using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary>A variable, or a path of fields from one, <c>u.Email</c>, as the flow of the code knows it not null (N3): the fields joined by dots, empty for the variable itself.</summary>
internal readonly record struct NullPath(VariableSymbol Root, string Fields)
{
    /// <summary>Whether this path is <paramref name="other"/> or runs through it, so that a change of <paramref name="other"/> changes it.</summary>
    public bool Within(NullPath other) =>
        ReferenceEquals(Root, other.Root) && (other.Fields.Length == 0 || Fields == other.Fields || Fields.StartsWith(other.Fields + ".", StringComparison.Ordinal));
}

/// <summary>N3: what held at each <c>break</c> and <c>continue</c> of one loop, where that <c>break</c> or <c>continue</c> can be reached.</summary>
internal sealed class LoopExits
{
    public List<ImmutableHashSet<NullPath>> Breaks { get; } = [];

    public List<ImmutableHashSet<NullPath>> Continues { get; } = [];

    /// <summary>U12: the moves at each <c>break</c> and <c>continue</c> of <see cref="Breaks"/> and <see cref="Continues"/>, in their order.</summary>
    public List<MoveState> BreakMoves { get; } = [];

    public List<MoveState> ContinueMoves { get; } = [];

    /// <summary>T33: a loop over <c>T.Fields</c>, unrolled into a pass for each field, whose <c>break</c> and <c>continue</c> are <c>not supported</c>.</summary>
    public bool Unrolled { get; init; }

    /// <summary>C11: a <c>loop</c>, the one loop whose <c>break</c> takes a value.</summary>
    public bool Valued { get; init; }

    /// <summary>C12: the label the loop carries, which a <c>break</c> or a <c>continue</c> inside it names; null without one.</summary>
    public string? Label { get; init; }

    /// <summary>C11: the type written or expected around a <c>loop</c> used as a value, which each <c>break</c>'s value fits.</summary>
    public KurzType? Expected { get; init; }

    /// <summary>T19, T33 (issue K1095): in a copy, <see cref="Expected"/> as the function's text writes it.</summary>
    public KurzType? Text { get; init; }

    /// <summary>
    /// C11: a <c>loop</c> used as a statement, which drops its value, so that a <c>break</c> whose value is a call, an <c>attempt</c> or an
    /// <c>else</c> after one, with a <c>void</c> success, gives none.
    /// </summary>
    public bool Dropped { get; init; }

    /// <summary>C11: the type and the line of each <c>break v</c> of a <c>loop</c>, in their order.</summary>
    public List<(KurzType Type, int Line)> Values { get; } = [];

    /// <summary>C11: the line of each <c>break</c> with no value of a <c>loop</c>.</summary>
    public List<int> Bare { get; } = [];

    /// <summary>C11: the value of each <c>break v</c> of <see cref="Values"/>, in their order.</summary>
    public List<Expression> Given { get; } = [];

    /// <summary>C11: a <c>break v</c> of the <c>loop</c> whose value was reported, so that the loop reports nothing more of its value (E1).</summary>
    public bool Reported { get; set; }

    /// <summary>U12, C11: the regions of the values of a <c>loop</c>'s breaks, which its value joins, as a <c>match</c>'s value joins its arms'.</summary>
    public ImmutableHashSet<int> Regions { get; set; } = [];

    /// <summary>
    /// C12: the way back to the exits the loop has now, for a loop inside it whose body is read again (<c>CheckLoop</c>): a jump by a label
    /// in a reading that does not stand is no exit of this loop, and what holds there names variables of that reading alone (issue K931).
    /// </summary>
    public Action Mark()
    {
        var (breaks, continues, values, bare, reported, regions) = (Breaks.Count, Continues.Count, Values.Count, Bare.Count, Reported, Regions);
        var given = Given.Count;
        return () =>
        {
            Breaks.RemoveRange(breaks, Breaks.Count - breaks);
            BreakMoves.RemoveRange(breaks, BreakMoves.Count - breaks);
            Continues.RemoveRange(continues, Continues.Count - continues);
            ContinueMoves.RemoveRange(continues, ContinueMoves.Count - continues);
            Values.RemoveRange(values, Values.Count - values);
            Bare.RemoveRange(bare, Bare.Count - bare);
            Given.RemoveRange(given, Given.Count - given);
            Reported = reported;
            Regions = regions;
        };
    }
}

/// <summary>
/// Chapter 4: <c>T?</c>, <c>null</c>, <c>??</c>, <c>?.</c>, <c>?[</c>, <c>==</c> with a nullable side and the flow of the code that
/// makes a nullable variable or path of <c>data</c> fields a value of the type it makes nullable (N1 to N8, N10). What the code shows
/// is kept as the set of paths known not null where the checker reads (<see cref="Frame.Known"/>): a test adds its paths to the branch
/// it guards, an assignment of a value whose type has no <c>null</c> adds its target, any other assignment and a <c>mut</c> argument
/// take away what runs through their target, and where branches or the rounds of a loop meet only what every path that reaches the
/// point keeps is kept, the join C#'s nullable analysis makes (section 4, an assumption there). A path through a <c>mut</c> field of a
/// class instance is known up to the next call or assignment (N9, <see cref="EndChangeableNarrowing"/>); a <c>weak</c> reference is not read.
/// </summary>
public sealed partial class Checker
{
    // N5: the type of each member, and of each item of `?[`, of a chain before the chain makes it nullable, which the next member of the chain reads
    private readonly Dictionary<Expression, KurzType> chainMembers = new(ReferenceEqualityComparer.Instance);

    // N5: the value each call after `?.` or `?[` is called on, of the type the chain makes nullable; each such call by the call it is
    // read as, with its member and the calls read before its arguments; and those of them that write the place their chain names
    private readonly Dictionary<ChainValue, Typed> chainValues = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<CallExpression, (CallExpression Chain, MemberAccess Member, (int Calls, int Code) Ran)> chainCalls = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<CallExpression> placeCalls = new(ReferenceEqualityComparer.Instance);

    // N3, N7: what was known after the right side of each `&&` and `||`, which a path the left side showed must still be in
    private readonly Dictionary<BinaryExpression, ImmutableHashSet<NullPath>> afterRight = new(ReferenceEqualityComparer.Instance);

    // N9: how many calls and assignments have ended what was known of every path a call can change, and N7: the targets of the
    // assignments and the `mut` arguments read, in their order; and how many of both there were when each name or member was read and
    // when each comparison had both its sides, so that a test shows a path only where none that changes it came between the two
    private int changeableEnds;
    // those and what ended the paths through a `weak` reference alone, a call or an assignment that assigns no field (EndWeakNarrowing)
    private int weakEnds;
    // a change of the value alone, a `mut` method's, leaves the path itself as it was and changes those through it
    private readonly List<(NullPath Target, bool Through)> changedPaths = [];
    private readonly Dictionary<Expression, (int Ends, int Weak, int Changed)> endsAtRead = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<BinaryExpression, (int Ends, int Weak, int Changed)> endsAtComparison = new(ReferenceEqualityComparer.Instance);

    /// <summary> N1: <c>T?</c>, the union <c>T | null</c>. A type parameter's <c>T?</c> is the type that fills it where that type is
    /// nullable already, <c>T??</c> being <c>T?</c> (section 4), which <see cref="Types.Substitute"/> makes. A union and a function type
    /// have their nullable form, <c>(int | string)?</c> being <c>int | string | null</c> (section 4). A pointer, which <c>null</c> is a
    /// value of already (R10), and <c>void</c> are <c>not supported</c>: section 4 says nothing of them.
    /// </summary>
    private KurzType ResolveNullable(NullableType n)
    {
        var inner = Resolve(n.Inner);
        if (inner is ErrorType)
        {
            return Types.Error;
        }

        if (!CanBeNullable(inner))
        {
            NotSupported(n.Line, $"a nullable `{inner}` (N1)");
            return Types.Error;
        }

        return Types.Nullable(inner);
    }

    /// <summary>N1: whether the checker reads <paramref name="inner"/> made nullable, which <see cref="ResolveNullable"/> names; a map's read takes the same (M9).</summary>
    private static bool CanBeNullable(KurzType inner) => inner is not (PointerType or VoidType);

    /// <summary>
    /// The path an expression reads, where it is a variable that is no state outside a function (R13, which another function changes),
    /// a <c>static</c> field, or a path of members from one; null for any other expression, a path through a property among them, whose body runs at every read
    /// (K7), so that a test of one read shows nothing of the next (N9, issue K893). A property is known as one once it is read. Another
    /// member that is no field makes a path of which nothing is ever known, since only a nullable field's read looks a path up.
    /// </summary>
    private NullPath? PathOf(Expression e)
    {
        switch (Unwrap(e))
        {
            case NameExpression n when Lookup(n.Name).Variable is { Kind: not VariableKind.Static } v:
                return new NullPath(v, string.Empty);
            case NameExpression n when ImplicitField(n.Name) is not null:
                return new NullPath(ThisVariable(capture: false), n.Name); // K7: a field of `this` by its name
            case ThisExpression when CurrentClass() is not null:
                return new NullPath(ThisVariable(capture: false), string.Empty);
            case (NameExpression or MemberAccess) and var read when model.IsStaticField(read, out var shared):
                return new NullPath(shared.Place, string.Empty); // K18: one immutable value for the program
            case MemberAccess m when model.PropertyCallOf(m) is null && PathOf(m.Target) is { } target:
                return target with { Fields = target.Fields.Length == 0 ? m.Member : target.Fields + "." + m.Member };
            default:
                return null;
        }
    }

    /// <summary>N3: the paths that are not null where the value of <paramref name="e"/> is not: its own, and each value a member of it was read from or a <c>?[</c> indexed, so that a test of <c>a?.b != null</c> or of <c>xs?[0] != null</c> shows <c>a</c> or <c>xs</c> too, as C# reads them, but for a path that a call in <paramref name="b"/> after its read can change (<see cref="HeldTo"/>).</summary>
    private ImmutableHashSet<NullPath> NonNullPaths(Expression e, BinaryExpression b)
    {
        var paths = ImmutableHashSet<NullPath>.Empty;
        for (var x = Unwrap(e); x is not null; x = x switch { MemberAccess m => Unwrap(m.Target), IndexExpression { Conditional: true } i => Unwrap(i.Target), _ => null })
        {
            if (PathOf(x) is { } path && HeldTo(b, x, path))
            {
                paths = paths.Add(path);
            }
        }

        return paths;
    }

    /// <summary>
    /// N9: whether nothing the comparison <paramref name="b"/> runs after its read of <paramref name="read"/> can change its path: no
    /// call, for a path a call can change, as the other side's in <c>a.Email == Clear(a)</c> and the index's in
    /// <c>b.Xs?[Clear(b)] != null</c> can, which set the field after the test read it; and N7, for every path, no <c>mut</c> argument and
    /// no assignment in an arm whose target it runs through, as in <c>a?.Email == Clear(mut a)</c>, which M7 refuses for
    /// <c>a.Email</c> and not for the new value a chain makes.
    /// </summary>
    private bool HeldTo(BinaryExpression b, Expression read, NullPath path) =>
        endsAtRead.TryGetValue(read, out var from) && endsAtComparison.TryGetValue(b, out var to)
            ? (!Changeable(path) || (ThroughWeak(path) ? from.Weak == to.Weak : from.Ends == to.Ends)) && !changedPaths.Skip(from.Changed).Take(to.Changed - from.Changed).Any(c => Changes(c, path))
            : !Changeable(path);

    /// <summary>
    /// N3: what a condition shows where it is true and where it is false: <c>x != null</c> and <c>x == null</c> the paths of
    /// <see cref="NonNullPaths"/>, <c>!</c> the two turned around, and <c>&amp;&amp;</c> and <c>||</c> what holds on every way
    /// they can come out so (the reading C# takes), where what the left side showed holds past the right side only if the right side
    /// did not change it (N7).
    /// </summary>
    private (ImmutableHashSet<NullPath> True, ImmutableHashSet<NullPath> False) Tests(Expression condition)
    {
        var none = ImmutableHashSet<NullPath>.Empty;
        switch (Unwrap(condition))
        {
            case UnaryExpression { Operator: TokenKind.Bang } u:
                {
                    var (t, f) = Tests(u.Operand);
                    return (f, t);
                }

            case BinaryExpression { Operator: TokenKind.AmpersandAmpersand } b:
                {
                    var (lt, lf) = Tests(b.Left);
                    var (rt, rf) = Tests(b.Right);
                    var kept = KeptPastRight(b, lt);
                    return (kept.Union(rt), lf.Intersect(kept.Union(rf)));
                }

            case BinaryExpression { Operator: TokenKind.BarBar } b:
                {
                    var (lt, lf) = Tests(b.Left);
                    var (rt, rf) = Tests(b.Right);
                    var kept = KeptPastRight(b, lf);
                    return (lt.Intersect(kept.Union(rt)), kept.Union(rf));
                }

            case MemberAccess when ClassTested(condition) is { } tested:
                return (tested, none); // R18: a test of a class's `IsSupported` guards where it is true, as a test of `null` narrows

            case BinaryExpression { Operator: TokenKind.EqualEqual or TokenKind.NotEqual } b when Unwrap(b.Left) is NullLiteral != Unwrap(b.Right) is NullLiteral:
                {
                    var paths = NonNullPaths(Unwrap(b.Left) is NullLiteral ? b.Right : b.Left, b);
                    return b.Operator == TokenKind.NotEqual ? (paths, none) : (none, paths);
                }

            case BinaryExpression { Operator: TokenKind.EqualEqual or TokenKind.NotEqual } b:
                {
                    // the lifted `==` (N10): equal to a value that is not nullable, a nullable side is not null, as C#'s analysis reads it (section 4)
                    var paths = NonNullBeside(b.Left, b.Right, b).Union(NonNullBeside(b.Right, b.Left, b));
                    return b.Operator == TokenKind.EqualEqual ? (paths, none) : (none, paths);
                }

            default:
                return (none, none);
        }
    }

    /// <summary>N3, N10: the paths <paramref name="e"/> shows not null where it equals <paramref name="other"/>: those of a nullable <paramref name="e"/> beside a value whose type has no <c>null</c>.</summary>
    private ImmutableHashSet<NullPath> NonNullBeside(Expression e, Expression other, BinaryExpression b) =>
        model.HasType(e) && model.HasType(other) && Types.NonNull(model.TypeOf(e).Type) is not null && model.TypeOf(other) is { IsError: false } o && Types.NonNull(o.Type) is null && o.Type is not NullType
            ? NonNullPaths(e, b)
            : ImmutableHashSet<NullPath>.Empty;

    /// <summary>N7: of what the left side of <paramref name="b"/> showed, what the right side left as it was; nothing where the right side was not read.</summary>
    private ImmutableHashSet<NullPath> KeptPastRight(BinaryExpression b, ImmutableHashSet<NullPath> shown) =>
        afterRight.TryGetValue(b, out var after) ? shown.Intersect(after) : ImmutableHashSet<NullPath>.Empty;

    /// <summary>The join where paths meet: what each of them keeps; <paramref name="otherwise"/> where no path reaches the point.</summary>
    private static ImmutableHashSet<NullPath> Join(IEnumerable<ImmutableHashSet<NullPath>> reaching, ImmutableHashSet<NullPath> otherwise)
    {
        ImmutableHashSet<NullPath>? joined = null;
        foreach (var state in reaching)
        {
            joined = joined is null ? state : joined.Intersect(state);
        }

        return joined ?? otherwise;
    }

    /// <summary>
    /// N7: a change of <paramref name="target"/>, an assignment or a <c>mut</c> argument, ends what was known about it and every path
    /// through it; a call of a <c>mut</c> method on the value it holds (M5, <paramref name="through"/>) ends what was known of the paths
    /// through it alone, since the value stays one of its type (issue K886).
    /// </summary>
    private void EndNarrowing(NullPath target, bool through = false)
    {
        changedPaths.Add((target, through));
        frame.Known = frame.Known.Where(p => !Changes((target, through), p)).ToImmutableHashSet();
    }

    /// <summary>N7: whether a change that <see cref="EndNarrowing"/> read changes a path.</summary>
    private static bool Changes((NullPath Target, bool Through) change, NullPath path) =>
        path.Within(change.Target) && !(change.Through && path.Fields == change.Target.Fields);

    /// <summary>N7: after an assignment to <paramref name="target"/> of a nullable type, a value whose type has no <c>null</c> makes it known not null.</summary>
    private void Assigned(NullPath? target, KurzType declared, Typed value)
    {
        if (target is not { } path)
        {
            return;
        }

        EndNarrowing(path);
        if (Types.NonNull(declared) is not null && !value.IsError && Types.NonNull(value.Type) is null && value.Type is not NullType && !ThroughWeak(path))
        {
            frame.Known = frame.Known.Add(path);
        }
    }

    /// <summary>N7, M7: what stands after <c>mut</c> at a call is changed by it, so that nothing known about it holds from the argument on, and it is read as its own type.</summary>
    private void MutArgumentRead(Argument a)
    {
        if (a.Mut && PathOf(a.Value) is { } path)
        {
            EndNarrowing(path);
        }
    }

    /// <summary>
    /// The operands of <c>&amp;&amp;</c> and <c>||</c> (T18), each a <c>bool</c>; N3: the right side runs where the left is true, of
    /// <c>||</c> where it is false, with what that shows, and after both holds what held before the right side and was not changed in it.
    /// </summary>
    private (Typed Left, Typed Right) Logical(BinaryExpression b)
    {
        var left = CheckExpression(b.Left, Types.Bool);
        var before = frame.Known;
        var (whenTrue, whenFalse) = Tests(b.Left);
        frame.Known = before.Union(b.Operator == TokenKind.AmpersandAmpersand ? whenTrue : whenFalse);
        RecordGuards(b.Right); // R18: the right side runs where the left showed what it shows
        var right = CheckExpression(b.Right, Types.Bool);
        afterRight[b] = frame.Known;
        frame.Known = before.Intersect(frame.Known);
        return (left, right);
    }

    /// <summary>N2: a nullable value where an operator, an index, a loop or a condition needs a value of the type it makes nullable is <c>nullable-unchecked</c>, reported here.</summary>
    private bool Unchecked(Typed value, int line, string where)
    {
        if (value.IsError || Types.NonNull(value.Type) is null)
        {
            return RefusesSecret(value, line, where); // H8: a place that takes no nullable value takes no secret either
        }

        Report(ErrorIds.NullableUnchecked, line, $"{Types.A(value.Type)} {where} without a check (N2)");
        return true;
    }

    /// <summary>
    /// N3: a value a test, a <c>match</c> with a <c>null</c> arm, <c>??</c> or <c>?.</c> reads the case of: a variable or a path of fields known not null is read as the nullable
    /// type it has, so that a second test, or a <c>??</c> or <c>?.</c> after a test, reads as the first did.
    /// </summary>
    private Typed CheckNullable(Expression e, bool keepCases = false)
    {
        var known = frame.Known;
        if (PathOf(e) is { } path && Unwrap(e) is NameExpression or MemberAccess { Conditional: false })
        {
            frame.Known = frame.Known.Remove(path); // a variable or a path of fields, which runs nothing that could change what is known
            var read = CheckExpression(e, null, keepCases);
            if (PathOf(e) is not null)
            {
                frame.Known = known; // no path once the read found a property in it, whose body ended what a call ends (N9, issue K893)
            }

            return read;
        }

        return CheckExpression(e, null, keepCases); // anything else keeps what it changed: a `mut` argument in it ends a narrowing (N7)
    }

    /// <summary>N3: <c>x == null</c> and <c>x != null</c> on a nullable value test its case (<see cref="CheckNullable"/>). On any other type <c>null</c> is <c>type-mismatch</c> (N6).</summary>
    private Typed CompareNullable(BinaryExpression b, Expression other, Expression literal)
    {
        var typed = CheckNullable(other);
        endsAtComparison[b] = (changeableEnds, weakEnds, changedPaths.Count);
        if (typed.IsError)
        {
            return new Typed(Types.Bool);
        }

        if (typed.Type is PointerType)
        {
            RecordThrough(literal, new Typed(typed.Type, new NullConstant())); // R10: the `null` of the other side's pointer type
            return new Typed(Types.Bool);
        }

        if (Types.NonNull(typed.Type) is not null && b.Operator is TokenKind.EqualEqual or TokenKind.NotEqual)
        {
            RecordThrough(literal, new Typed(Types.Null, new NullConstant()));
            return new Typed(Types.Bool, KnownOf(other) is { } known ? new BoolConstant((known is NullConstant) == (b.Operator == TokenKind.EqualEqual)) : null); // T33, D25
        }

        Report(ErrorIds.TypeMismatch, b.Line, Types.NonNull(typed.Type) is not null
            ? $"`{Operator(b.Operator)}` orders no `null`: a nullable value is tested with `==` and `!=` (N3, T18)"
            : $"`null` compares with a nullable value or a pointer, not with {Types.A(typed.Type)} (N6, N1)");
        return new Typed(Types.Bool);
    }

    /// <summary>N5: <c>?[</c> on a value that is not nullable.</summary>
    private void NotNullable(IndexExpression i, Typed target) =>
        Report(ErrorIds.TypeMismatch, i.Line, $"`?[` needs a nullable left side; `{target.Type}` is not one (N5)");

    /// <summary>N3: a read of a variable or a field of a nullable type, as the type it makes nullable where its path is known not null.</summary>
    private Typed Narrowed(Expression read, Typed typed) =>
        Types.NonNull(typed.Type) is { } inner && PathOf(read) is { } path && frame.Known.Contains(path) ? new Typed(inner) : typed;

    /// <summary>
    /// A loop (C6, C8): its body, and its condition before each round, are read with what holds at its head: what held before it, less
    /// what a round leaves nullable at the end of its body or at a <c>continue</c>, the join C# makes where the paths around a loop meet
    /// (section 4, an assumption there). Where a reading ends with less known than it began with, it is read again from that, its
    /// diagnostics dropped, until a reading keeps what it began with; that reading's diagnostics are the loop's. After the loop holds
    /// what the condition leaves where it is false, joined with what held at each <c>break</c> that can be reached, and a <c>while true</c>
    /// what held at those <c>break</c>s alone; a <c>break</c> or a <c>continue</c> that is never reached adds nothing, one after a statement
    /// whose end cannot be reached, in the branch a constant condition never takes or in the body of <c>while false</c> (the frame's
    /// <c>Unreached</c>); a <c>for</c> (C8), which has no condition and can run no round, leaves with what the head holds as well.
    /// Returns whether the loop can end: a <c>while</c> whose condition is the constant <c>true</c> ends only through a <c>break</c> of its
    /// own that can be reached, as the end point of C#'s <c>while (true)</c> is reached only through one (F3), and the same constant decides
    /// both; the body of one whose condition is the constant <c>false</c> is never reached, as in C#.
    /// </summary>
    private bool CheckLoop(Expression? condition, Block body, Action? round = null, string? label = null) => CheckLoop(condition, body, round, endless: false, expected: null, out _, label: label);

    /// <summary>
    /// <see cref="CheckLoop(Expression?, Block, Action?, string?)"/>, and for a <c>loop</c> (C11, <paramref name="endless"/>), which has no
    /// condition and ends only through a <c>break</c> of its own that can be reached, as a <c>while true</c> does; <paramref name="final"/>
    /// is what the reading that stands found at its <c>break</c>s, their values among them; <paramref name="label"/> is the label the loop
    /// carries (C12), whose <c>break</c>s and <c>continue</c>s inside loops within it count as its own; <paramref name="text"/> is
    /// <paramref name="expected"/> as the text of a copy's function writes it (T33).
    /// </summary>
    private bool CheckLoop(Expression? condition, Block body, Action? round, bool endless, KurzType? expected, out LoopExits final, bool dropped = false, string? label = null, KurzType? text = null)
    {
        var head = frame.Known;
        var before = frame.Moves; // U12: a round starts with what the rounds before it may have moved, which a read meets as moved in an earlier round
        var headMoves = before;
        while (true)
        {
            var variables = declared.Count;
            var around = frame.Loops.Select(l => l.Mark()).ToList();
            frame.Known = head;
            frame.Moves = headMoves;
            round?.Invoke();
            Push();
            var tested = head;
            var testedMoves = frame.Moves;
            var (whenTrue, whenFalse) = (ImmutableHashSet<NullPath>.Empty, ImmutableHashSet<NullPath>.Empty);
            bool? constant = null;
            if (condition is not null)
            {
                var calls = callsRun;
                var outer = frame.ConditionLoops;
                frame.ConditionLoops = frame.LoopDepth; // O5: a jump with no label in the condition leaves no loop (Checker.cs, `BreakStatement`)
                CheckCondition(condition);
                frame.ConditionLoops = outer;
                constant = ConstantCondition(condition);
                tested = frame.Known; // what the condition's `mut` arguments changed, while the head stays what a round comes back to
                testedMoves = frame.Moves;
                (whenTrue, whenFalse) = ConditionTests(condition, calls);
            }

            var exits = new LoopExits { Valued = endless, Expected = expected, Text = text, Dropped = dropped, Label = label };
            frame.Loops.Add(exits);
            frame.Known = tested.Union(whenTrue);
            frame.LoopDepth++;
            var unreached = frame.Unreached;
            frame.Unreached = unreached || constant == false;
            var flow = CheckBlock(body);
            frame.Unreached = unreached;
            frame.LoopDepth--;
            frame.Loops.RemoveAt(frame.Loops.Count - 1);
            var rounds = exits.Continues.ToList();
            var movesRounds = exits.ContinueMoves.ToList();
            if (flow == Flow.Completes && constant != false)
            {
                rounds.Add(frame.Known);
                movesRounds.Add(frame.Moves);
            }

            var next = head.Intersect(Join(rounds, head));
            var fresh = declared.Skip(variables).ToList(); // a variable declared in the body is new each round
            var nextMoves = headMoves.Union(MoveState.Join(movesRounds, headMoves).Without(fresh).Rounds(before, earlier: true));
            if (next.Count == head.Count && nextMoves.Same(headMoves))
            {
                Pop(commit: true);
                final = exits;
                var forever = endless || constant == true;
                var leaves = forever ? exits.Breaks : exits.Breaks.Prepend(tested.Union(whenFalse));
                frame.Known = Join(leaves, tested);
                var movesLeaving = forever ? exits.BreakMoves : exits.BreakMoves.Prepend(testedMoves);
                frame.Moves = MoveState.Join(movesLeaving, testedMoves).Without(fresh).Rounds(before, earlier: false);
                return !forever || exits.Breaks.Count > 0;
            }

            Pop(commit: false);
            declared.RemoveRange(variables, declared.Count - variables); // the variables of a reading that does not stand
            around.ForEach(back => back()); // C12: and its jumps by a label out of the loops around this one
            head = next;
            headMoves = nextMoves;
        }
    }

    /// <summary> N4: <c>a ?? b</c> is <c>a</c> where it is not null and <c>b</c> otherwise, as in C#: the type <c>a</c> makes nullable where
    /// <c>b</c> fits it, else <c>a</c>'s nullable type where <c>b</c> fits that. <c>b</c> runs only where <c>a</c> is null, so only what held
    /// before it is known after. A left side that is not nullable is <c>type-mismatch</c> (section 4). A conditional, a <c>match</c>, a
    /// <c>loop</c> and a keyword's use there have <c>a</c>'s type without <c>null</c> where each value they can give fits that (<see
    /// cref="ValuesFit"/>).
    /// </summary>
    private Typed CheckCoalesce(BinaryExpression b)
    {
        var left = CheckNullable(b.Left);
        if (left.IsError)
        {
            CheckLoosely(b.Right);
            return Typed.Error;
        }

        if (Types.NonNull(left.Type) is not { } inner)
        {
            Report(ErrorIds.TypeMismatch, b.Line, $"`??` needs a nullable left side; `{left.Type}` is not one (N4)");
            CheckLoosely(b.Right);
            return Typed.Error;
        }

        var before = frame.Known;
        GiveText(b.Right, View(b.Left, left.Type)); // T19, T33 (issue K1095)
        var right = CheckExpression(b.Right, left.Type);
        frame.Known = before.Intersect(frame.Known);
        if (right.IsError)
        {
            return Typed.Error;
        }

        if (ValuesFit(b.Right, inner) || Types.Assignable(right.Type, inner))
        {
            return new Typed(inner, KnownOf(b.Left) switch // T33, D25: what `f.Attribute<A>()?.Number ?? 0` gives is known while the program compiles
            {
                null or MadeConstant => null,
                NullConstant => Types.Same(right.Type, inner) ? right.Constant : null,
                var held => held,
            });
        }

        if (Types.Assignable(right.Type, left.Type))
        {
            return new Typed(left.Type);
        }

        if (Types.IsVoid(right.Type))
        {
            Report(ErrorIds.Syntax, b.Right.Line, "a call with a `void` success used as a value (O10)");
        }
        else
        {
            ReportMismatch(right.Type, inner, b.Right.Line, $"{Types.A(right.Type)} on the right of `??` where {Types.A(inner)} is required", "N4");
        }

        return Typed.Error;
    }

    /// <summary> T40, N4: whether a conditional on the right of <c>??</c>, in parentheses or not, has two sides that each fit the left side's type
    /// without <c>null</c>, a conditional among them that has two such sides itself; it is of that type then, and not of the nullable type it was read
    /// with (section 4). The other forms that pass the type around them on follow it: a <c>match</c> by its arms that give a value (C9), a <c>loop</c>
    /// by its breaks (C11) and a keyword's use by its value (J11) (issue K1200). An argument of these forms is of its parameter's type so (<see
    /// cref="UnderSides"/>).
    /// </summary>
    private bool ValuesFit(Expression e, KurzType inner)
    {
        var values = ValuesOf(e);
        var fits = values.Count > 0 && values.All(value => ValuesFit(value, inner)
            || (model.HasType(value) && model.TypeOf(value) is { IsError: false } own && Types.Assignable(own.Type, inner)));
        if (fits)
        {
            model.RecordType(e, new Typed(inner));
        }

        return fits;
    }

    /// <summary>
    /// T40, C9, C11, J11: the values one of which is the value of a form that passes the type around it on to them: the sides of a
    /// conditional, the arms' values of a <c>match</c>, the breaks' of a <c>loop</c>, the value of a keyword's use, and what stands in
    /// parentheses; none of another expression.
    /// </summary>
    private List<Expression> ValuesOf(Expression e) => e switch
    {
        ParenthesizedExpression p => [p.Inner],
        ConditionalExpression c => new[] { c.Then, c.Else }.Where(side => side is not ExcludedSide).ToList(), // T33: the side a pass reads
        MatchExpression m => ArmValues(m.Arms).ToList(),
        LoopExpression l => LoopValues(l),
        KeywordExpression k => ValueOf(k.Expansion).ToList(),
        _ => [],
    };

    /// <summary>What <see cref="ReportApart"/> names a form by: a <c>match</c> by its arms, which its check is given, any other by itself.</summary>
    private static object FormOf(Expression e) => e is MatchExpression m ? m.Arms : e;

    /// <summary>
    /// T40: whether each error is one of values with no one type (<see cref="ReportApart"/>) of the expression itself or of a form whose value
    /// is one of its values, so that a type around the expression answers it; not one of a variable in the body of its <c>loop</c>.
    /// </summary>
    private bool OfItsValues(Expression e, List<Diagnostic> errors)
    {
        var forms = new HashSet<object>(ReferenceEqualityComparer.Instance);
        Gather(e);
        return errors.Where(Fails).All(d => apart.TryGetValue(d, out var form) && forms.Contains(form));

        void Gather(Expression x)
        {
            forms.Add(FormOf(x));
            ValuesOf(x).ForEach(Gather);
        }
    }

    /// <summary> T40: <c>c ? a : b</c> is <c>a</c> where the condition holds and <c>b</c> where it does not, as in C# (section 4). The
    /// condition is a <c>bool</c> (C3); each side runs on its branch alone, read with what the condition shows there (N3, R18) and with
    /// what was moved before the conditional (U12), as a branch of an <c>if</c> is; after it a variable stays narrowed where both sides
    /// narrow it, and a value moved on either side counts as moved. A side made of literals alone beside a side of a number type takes
    /// that type as a literal operand does (L17): an integer literal takes it, while a fraction literal beside a side of an integer type
    /// keeps its own type, which that side widens to; two sides of literals alone each keep their own type. The type is <see
    /// cref="SidesType"/>'s. With <paramref name="keepCases"/> a call on a side keeps its cases as it does alone there (O4; section 5), by
    /// the type around the conditional or, where none is, in the type of both sides together (<see cref="Joined"/>).
    /// </summary>
    private Typed CheckConditional(ConditionalExpression c, KurzType? expected, bool keepCases)
    {
        ConditionalReadings++;
        CheckCondition(c.Condition);
        var whole = keepCases && expected is null;
        if (c.Then is ExcludedSide || c.Else is ExcludedSide)
        {
            var side = c.Then is ExcludedSide ? c.Else : c.Then;
            var taken = CheckTakenSide(side, expected, keepCases); // T33
            return whole ? new Typed(Joined(c, SuccessOf(side, taken).Type, [(side, taken.Type)])) : taken;
        }

        var start = frame.Known;
        var startMoves = frame.Moves;
        var (whenTrue, whenFalse) = Tests(c.Condition);
        var thenFirst = expected is not null || !TakesOther(c.Then, c.Else);
        var first = thenFirst ? c.Then : c.Else;
        var second = thenFirst ? c.Else : c.Then;
        var (firstRead, firstKnown, firstMoves) = Side(first, start.Union(thenFirst ? whenTrue : whenFalse), startMoves, expected, keepCases);
        var firstValue = whole ? SuccessOf(first, firstRead) : firstRead;
        var reach = expected is not null ? expected
            : IsNull(second) ? (firstValue.IsError ? Types.Error // the other side's error was reported, a `null` there N6's among them (E1)
                : firstValue.Type is PointerType ? firstValue.Type // R10: a pointer takes `null` itself
                : Types.Nullable(firstValue.Type)) // N1: `null` beside a side of a type is that type's case `null`
            : TakesOther(second, first) ? Reach(firstValue.Type)
            : null;
        var (secondRead, secondKnown, secondMoves) = Side(second, start.Union(thenFirst ? whenFalse : whenTrue), startMoves, reach, keepCases);
        var secondValue = whole ? SuccessOf(second, secondRead) : secondRead;
        frame.Known = Join([firstKnown, secondKnown], start);
        frame.Moves = MoveState.Join([firstMoves, secondMoves], startMoves);
        var type = Types.IsVoid(firstValue.Type) && Types.IsVoid(secondValue.Type) && !Types.IsVoid(firstRead.Type) && !Types.IsVoid(secondRead.Type)
            ? Types.Void // O10: two calls whose cases the place can keep with their `void` success
            : thenFirst ? SidesType(c, firstValue, secondValue, expected) : SidesType(c, secondValue, firstValue, expected);
        return new Typed(whole ? Joined(c, type, [(first, firstRead.Type), (second, secondRead.Type)]) : type);
    }

    /// <summary>O4: a value read with its cases kept and no type around it: its whole type, the type of its success, and the cases beside it that its calls add.</summary>
    private sealed record WholeValue(UnionType Whole, KurzType Success, IReadOnlyList<KurzType> Others);

    /// <summary>
    /// O4: the calls, the <c>attempt</c>s, the conditionals and the <c>match</c>es read so last, by the expression without its parentheses,
    /// which <see cref="Settle"/> takes for a place that keeps their cases or for one that takes their success.
    /// </summary>
    private readonly Dictionary<Expression, WholeValue> wholes = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// O4: what a value read with its cases kept and no type around it is apart from them, null where it holds none: a call's result, that of
    /// an <c>attempt</c> (U46), the sides of a conditional and the arms of a <c>match</c> together (<see cref="Joined"/>), and the value a
    /// use of a keyword gives (J11). A union that no call gave, a variable's, is one value and holds no such case.
    /// </summary>
    private WholeValue? WholeOf(Expression value, Typed typed)
    {
        var e = Unwrap(value);
        var found = e switch
        {
            _ when typed.IsError => null,
            CallExpression or AttemptExpression => typed.Type is UnionType { Named: null } u && Types.NonNull(u) is null ? new WholeValue(u, u.Cases[0], u.Cases.Skip(1).ToList()) : null,
            KeywordExpression { Expansion.Statements: [.., ExpressionStatement last] } => WholeOf(last.Expression, typed),
            _ => wholes.GetValueOrDefault(e),
        };
        wholes.Remove(e);
        if (found is not null)
        {
            wholes.Add(e, found);
        }

        return found;
    }

    /// <summary>O4: the type of the success of a value read with its cases kept and no type around it (<see cref="WholeOf"/>).</summary>
    private Typed SuccessOf(Expression value, Typed typed) => WholeOf(value, typed) is { } read ? new Typed(read.Success) : typed;

    /// <summary>
    /// O4, T40, C9: the type of a conditional or a <c>match</c> read with its cases kept and no type around it: the one type of its values'
    /// successes, then every other case of the calls among them. Where a value does not go into that union as T1 reads two unions, a
    /// <c>string | TooLong</c> beside a variable of an <c>int | string</c>, each call stands for its success and its other cases leave the
    /// function, as with an operand (O2; assumed).
    /// </summary>
    private KurzType Joined(Expression node, KurzType success, IReadOnlyList<(Expression Value, KurzType Type)> values)
    {
        wholes.Remove(node);
        var others = values.SelectMany(v => wholes.GetValueOrDefault(Unwrap(v.Value))?.Others ?? []).ToList();
        if (others.Count == 0 || Types.IsError(success))
        {
            return success;
        }

        if (Types.Union([success, .. others]) is UnionType { Named: null } whole && values.All(v => Types.Assignable(v.Type, whole)))
        {
            wholes.Add(node, new WholeValue(whole, success, others));
            return whole;
        }

        foreach (var (value, _) in values)
        {
            Settle(value, keeps: false);
        }

        return success;
    }

    /// <summary>
    /// O4, O2: a value read with its cases kept and no type around it, once its place is known: where the place keeps them each call in it has
    /// its whole result, else it stands for its success, and every other case leaves the calling function (O3, O9), as <see cref="CheckCall"/>
    /// reads a call no place keeps.
    /// </summary>
    private void Settle(Expression value, bool keeps)
    {
        var e = Unwrap(value);
        if (!wholes.TryGetValue(e, out var read))
        {
            return;
        }

        RecordThrough(value, new Typed(keeps ? read.Whole : read.Success));
        switch (e)
        {
            case ConditionalExpression c:
                Settle(c.Then, keeps);
                Settle(c.Else, keeps);
                break;
            case MatchExpression m:
                foreach (var arm in m.Arms)
                {
                    if (arm.Body is ExpressionStatement given)
                    {
                        Settle(given.Expression, keeps);
                    }
                }

                break;
            case KeywordExpression { Expansion.Statements: [.., ExpressionStatement last] }:
                Settle(last.Expression, keeps);
                break;
            case CallExpression { OfQuery: true } when !keeps: // Q10
                LeaveQuery(read.Others, e.Line);
                break;
            default:
                if (!keeps)
                {
                    Propagate(read.Others, e.Line);
                }

                break;
        }
    }

    /// <summary>How many times the checker read a conditional, for a test to hold to the depth of a nest of them.</summary>
    internal int ConditionalReadings { get; private set; }

    /// <summary>
    /// T33: the one side of a conditional that a pass over the fields of a type reads, where <c>f.HasDefault</c> or <c>f.InConstructor</c>
    /// decides the condition (<see cref="Decided"/>): it fits the type written or expected around the conditional as each side of any other
    /// does (<see cref="SidesType"/>), and its own type is the conditional's, so that a <c>string</c> after <c>??</c> gives a
    /// <c>string</c> (N4); <c>null</c> alone takes the type around it (N6).
    /// </summary>
    private Typed CheckTakenSide(Expression side, KurzType? expected, bool keepCases)
    {
        var value = CheckExpression(side, expected, keepCases);
        if (value.IsError)
        {
            return Typed.Error;
        }

        if (Types.IsVoid(value.Type))
        {
            Report(ErrorIds.Syntax, BoundLine(side), "a call with a `void` success used as a value (O10)");
            return Typed.Error;
        }

        if (expected is not null && !Types.IsError(expected) && !Types.Assignable(value.Type, expected))
        {
            ReportMismatch(value.Type, expected, BoundLine(side), $"a side of `c ? a : b` is {Types.A(value.Type)} where {Types.A(expected)} is required", "T40");
            return Typed.Error;
        }

        return new Typed(value.Type is NullType && expected is not null ? expected : value.Type);
    }

    /// <summary>
    /// T40: whether a side is read after the other and takes its type: <c>null</c> beside a side that is not <c>null</c> (N6, which gives
    /// <c>null</c> no type of its own), and a side of literals alone beside one that is neither literals alone nor <c>null</c> (L17).
    /// </summary>
    private static bool TakesOther(Expression side, Expression other) =>
        IsNull(side) ? !IsNull(other) : IsLiteralOnly(side) && !IsLiteralOnly(other) && !IsNull(other);

    /// <summary>T40: the literal <c>null</c>, in parentheses or not.</summary>
    private static bool IsNull(Expression e) => e is NullLiteral || (e is ParenthesizedExpression p && IsNull(p.Inner));

    /// <summary>T40: one side of a conditional, read from what holds on its branch; what holds at its end.</summary>
    private (Typed Value, ImmutableHashSet<NullPath> Known, MoveState Moves) Side(Expression side, ImmutableHashSet<NullPath> known, MoveState moves, KurzType? expected, bool keepCases)
    {
        frame.Known = known;
        frame.Moves = moves;
        RecordGuards(side); // R18: the side runs where the condition showed what it shows, as the right side of `&&` does
        var value = CheckExpression(side, expected, keepCases);
        return (value, frame.Known, frame.Moves);
    }

    /// <summary> T40: the type of <c>c ? a : b</c>: the one written or expected around it, which each side fits (T1); where none is, the
    /// type of the side the other widens to (T8, T23), and beside <c>null</c> the other side's nullable type (N1), so that <c>c ? 1 :
    /// null</c> is an <c>int?</c> (section 4). Two sides neither of which widens to the other are <c>type-mismatch</c> at the side
    /// after the <c>:</c>, and a side of no value, a call with a <c>void</c> success, is O10's <c>syntax</c>; each error of a whole side
    /// stands at the line where the side starts (E1, <see cref="BoundLine"/>).
    /// </summary>
    private KurzType SidesType(ConditionalExpression c, Typed then, Typed other, KurzType? expected)
    {
        if (then.IsError || other.IsError)
        {
            return Types.Error;
        }

        if (Types.IsVoid(then.Type) || Types.IsVoid(other.Type))
        {
            Report(ErrorIds.Syntax, BoundLine(Types.IsVoid(then.Type) ? c.Then : c.Else), "a call with a `void` success used as a value (O10)");
            return Types.Error;
        }

        if (expected is not null && !Types.IsError(expected))
        {
            var fits = true;
            foreach (var (value, side) in new[] { (then, c.Then), (other, c.Else) })
            {
                if (!Types.Assignable(value.Type, expected))
                {
                    ReportMismatch(value.Type, expected, BoundLine(side), $"a side of `c ? a : b` is {Types.A(value.Type)} where {Types.A(expected)} is required", "T40");
                    fits = false;
                }
            }

            return fits ? expected : Types.Error;
        }

        if (Types.Assignable(then.Type, other.Type))
        {
            return other.Type;
        }

        if (Types.Assignable(other.Type, then.Type))
        {
            return then.Type;
        }

        if (then.Type is NullType || other.Type is NullType)
        {
            return Types.Nullable(then.Type is NullType ? other.Type : then.Type);
        }

        ReportApart(c, BoundLine(c.Else), $"the side after `:` is {Types.A(other.Type)} where the side after `?` is {Types.A(then.Type)}: one side of `c ? a : b` widens to the other's type (T40)");
        return Types.Error;
    }

    /// <summary>N5: whether the member is read in a chain of <c>?.</c> or <c>?[</c>: the chain goes on through members and the calls of members until a parenthesis ends it.</summary>
    private static bool InChain(Expression e) =>
        e is IndexExpression { Conditional: true }
        || (e is MemberAccess m && (m.Conditional || InChain(m.Target)))
        || (e is CallExpression { Callee: MemberAccess c } && (c.Conditional || InChain(c.Target)));

    /// <summary> N5: <c>a?.M</c> is null where <c>a</c> is and <c>a.M</c> otherwise, and each member after it in the chain is read only where the chain did not stop, as in C#: the chain's value is the nullable
    /// type of the member read, or the member's own type where that is nullable. A member after it in the chain is read from the member before as that member's own type, so a nullable one there is N2's, unless
    /// the member's path is known not null (N3), which it is then read as. <c>?.</c> on a value that is not nullable is <c>type-mismatch</c> (section 4), and to a member whose type no <c>?</c> makes nullable (a
    /// pointer, a C function type, <c>void</c>) <c>not supported</c> (section 4 says nothing of it); a union's and a function type's nullable form is N1's (section 4).
    /// </summary>
    private Typed CheckChainMember(MemberAccess m)
    {
        var target = m.Conditional ? CheckNullable(m.Target) : CheckExpression(m.Target, null);
        if (target.IsError)
        {
            return Typed.Error;
        }

        KurzType from;
        if (m.Conditional)
        {
            if (Types.NonNull(target.Type) is not { } inner)
            {
                Report(ErrorIds.TypeMismatch, m.Line, $"`?.` needs a nullable left side; `{target.Type}` is not one (N5)");
                return Typed.Error;
            }

            from = inner;
        }
        else
        {
            from = chainMembers[m.Target];
            if (Types.NonNull(from) is { } known && PathOf(m.Target) is { } path && frame.Known.Contains(path))
            {
                from = known; // N3: a test showed the member's path not null, as C# narrows `u?.Email` after `u?.Email != null`
            }
            else if (Types.NonNull(from) is not null)
            {
                Report(ErrorIds.NullableUnchecked, m.Line, $"`{m.Member}` is read from {Types.A(from)} without a check (N2)");
                return Typed.Error;
            }
        }

        if (from is ClassType owner && Property(owner.Symbol, m.Member) is not null)
        {
            NotSupported(m.Line, "a property read after `?.` (K7, N5)");
            return Typed.Error;
        }

        Typed member;
        if (Types.SecretOf(from) is not { } held)
        {
            member = MemberOf(from, m.Member, m.Line);
        }
        else if (m.Member == "Count" && held is ListType)
        {
            member = new Typed(Types.Int); // H8: the plain length, which the emitter reads of the list the secret holds
        }
        else
        {
            member = SecretMember(m, (DataType)from, held); // H8: reported, but for a pointer
        }

        if (member.IsError)
        {
            return Typed.Error;
        }

        if (Types.NonNull(member.Type) is null && member.Type is PointerType or CFunctionType or VoidType)
        {
            NotSupported(m.Line, $"`?.` to {Types.A(member.Type)}, which no `?` makes nullable (N1, N5)");
            return Typed.Error;
        }

        chainMembers[m] = member.Type;
        model.RecordChainMember(m, member.Type);
        KnowMember(m); // T33, D25
        return new Typed(Types.NonNull(member.Type) is null ? Types.Nullable(member.Type) : member.Type);
    }

    /// <summary> N5: <c>a?.M(x)</c> is null where <c>a</c> is, its arguments not run, and otherwise the call <c>M(x)</c> on <c>a</c>'s case
    /// other than <c>null</c>, of its result made nullable, a <c>T?</c> as it is and a union with <c>null</c> among its cases, and the rest
    /// of the chain is skipped at null, as C# reads a call after <c>?.</c> (section 4); a call in the chain, after a member or <c>?[</c>, is
    /// read from the value before it as a member is (<see cref="CheckChainMember"/>). The call is read as the same call on a <see
    /// cref="ChainValue"/>, so it is every call's reading (<paramref name="read"/>), its errors among it: a <c>void</c> call gives
    /// <c>void</c>, which as a value is O10's, and a <c>mut</c> one writes the place the chain names (<see cref="ChainReceiver"/>).
    /// </summary>
    private Typed CheckChainCall(MemberAccess m, CallExpression c, Func<CallExpression, Typed> read)
    {
        // N9: a call in the chain's index or key runs before the place is taken, as one in the arguments does, so it is counted with
        // them
        var before = (callsRun, codeRun);
        var target = m.Conditional ? CheckNullable(m.Target) : CheckExpression(m.Target, null);
        if (target.IsError)
        {
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        KurzType from;
        if (m.Conditional)
        {
            if (Types.NonNull(target.Type) is not { } inner)
            {
                Report(ErrorIds.TypeMismatch, m.Line, $"`?.` needs a nullable left side; `{target.Type}` is not one (N5)");
                CheckArgumentsLoosely(c);
                return Typed.Error;
            }

            from = inner;
        }
        else
        {
            from = chainMembers[m.Target];
            if (Types.NonNull(from) is { } known && PathOf(m.Target) is { } path && frame.Known.Contains(path))
            {
                from = known; // N3, as a member after it reads
            }
            else if (Types.NonNull(from) is not null)
            {
                Report(ErrorIds.NullableUnchecked, m.Line, $"`{m.Member}` is read from {Types.A(from)} without a check (N2)");
                CheckArgumentsLoosely(c);
                return Typed.Error;
            }
        }

        var receiver = new ChainValue(m.Target.Line, m.Target);
        chainValues[receiver] = new Typed(from);
        var call = c with { Callee = new MemberAccess(m.Line, receiver, m.Member, false) };
        call.ComesFrom(c);
        chainCalls[call] = (c, m, before);
        var outer = sending;
        if (ReferenceEquals(c, sending))
        {
            sending = call; // U6: `send a?.M()`, a message where the chain did not stop
        }

        var result = read(call);
        sending = outer;
        if (result.IsError)
        {
            return Typed.Error;
        }

        if (Types.NonNull(result.Type) is null && result.Type is PointerType or CFunctionType)
        {
            NotSupported(m.Line, $"`?.` to {Types.A(result.Type)}, which no `?` makes nullable (N1, N5)");
            return Typed.Error;
        }

        if (writtenResults.TryGetValue(call, out var written))
        {
            writtenResults[c] = written; // T19, T33: what the function's text writes for the call read in the chain's place
        }

        chainMembers[c] = result.Type;
        model.RecordChainCall(c, new ChainCall(call, receiver, result.Type, placeCalls.Contains(c)));
        return new Typed(Types.IsVoid(result.Type) || Types.NonNull(result.Type) is not null ? result.Type : Types.Nullable(result.Type));
    }

    /// <summary> N5, M5: the receiver of a <c>mut</c> method after <c>?.</c> (<see cref="CheckChainCall"/>). Where the chain names a place,
    /// a variable, a path of fields from one, or an item of a list or an entry of a map such a path holds, the call changes that place, so
    /// that <c>groups[key]?.Add(n)</c> adds to the map's list, as Rust's <c>get_mut</c> and <c>push</c> do (section 4); the place is read as
    /// M5 reads the receiver of the same call without <c>?.</c>, so that a value that is no place is the error that call gets. A place a
    /// call can change (N9) whose call's arguments run a call is N2's <c>nullable-unchecked</c>, the error the call gets in a test's branch
    /// with that call on the line before it. After a member of the chain on a path of fields from a variable, <c>cfg?.Items.Add(3)</c>, the
    /// call changes the field's place in the value the chain read, as the same call in a test's branch does (<see cref="MutPlace"/>), and a
    /// call in its arguments that can set a nullable variable or field on the way to <c>null</c> is <c>nullable-unchecked</c>, as in that
    /// branch (<see cref="NullableStepOnTheWay"/>). After an item or a call of the chain, the receiver is what the same call in a test's
    /// branch reaches: an item of a list, a value.
    /// </summary>
    private void ChainReceiver(CallExpression call, ChainValue value, int line, string what)
    {
        var (chain, member, before) = chainCalls[call];
        var of = Unwrap(value.Of);
        if (!member.Conditional && of is MemberAccess && (PathRoot(of) is NameExpression or ThisExpression || PlaceType(of) is not null))
        {
            Push();
            MutReceiver(chain, of, line, what);
            if (Pop(commit: true).Exists(Fails))
            {
                return;
            }

            if (NullableStepOnTheWay(of, before) is var (step, declared))
            {
                Add(Diagnostic.Error(ErrorIds.NullableUnchecked, step.Line, $"`{step.Member}` is read from {Types.A(declared)} without a check (N2)") with { OwnHelp = EndedHelp(step.Target) });
                return;
            }

            if (PlaceType(of) is { } held && Behind(held) is not null && RanOverPlace(of, before))
            {
                // the last value, which a test around the statement showed not null (issue K1312)
                Add(Diagnostic.Error(ErrorIds.NullableUnchecked, member.Line, $"`{member.Member}` is read from {Types.A(held)} without a check (N2)") with { OwnHelp = EndedHelp(of) });
                return;
            }

            placeCalls.Add(chain);
            return;
        }

        if (!member.Conditional)
        {
            if (of is IndexExpression)
            {
                NotSupported(line, "a `mut` method on an item of a list behind `?.` or `?[` (N5, M5, M9)");
            }
            else if (of is MemberAccess)
            {
                NotSupported(line, "a `mut` method on a path through a nullable entry or call's result (N5, M5)");
            }
            else
            {
                Report(ErrorIds.MutRequired, line, $"{what}, and only a value reachable through a `mut` variable changes (M5)");
            }

            return;
        }

        var place = of is IndexExpression { Conditional: false } i && model.HasType(i.Target) && model.TypeOf(i.Target).Type is ListType or MapType ? Unwrap(i.Target) : of;
        Push();
        MutReceiver(chain, place, line, what);
        if (Pop(commit: true).Exists(Fails))
        {
            return;
        }

        if (RanOverPlace(place, before))
        {
            Add(Diagnostic.Error(ErrorIds.NullableUnchecked, member.Line, $"`{member.Member}` is read from {Types.A(model.TypeOf(of).Type)} without a check (N2)") with { OwnHelp = EndedHelp(of) });
            return;
        }

        placeCalls.Add(chain);
    }

    /// <summary>
    /// N5, N9: whether a call that can change what stands at <paramref name="place"/> ran since <paramref name="before"/>, as <see cref="RanOver"/>
    /// reads it of a path, read across each item of a list on the way too (issue K1303, assumed): the way passes a <c>mut</c> field of an instance or
    /// a <c>weak</c> reference, or starts at a <c>mut</c> parameter. Nothing else reaches the list of a variable of the function.
    /// </summary>
    private bool RanOverPlace(Expression place, (int Calls, int Code) before)
    {
        var (weak, changeable) = (false, false);
        for (var e = Unwrap(place); ;)
        {
            if (PathOf(e) is { } path)
            {
                return weak || ThroughWeak(path) ? callsRun > before.Calls : (changeable || Changeable(path)) && codeRun > before.Code;
            }

            weak |= PlaceType(e) is WeakRefType;
            switch (e)
            {
                case IndexExpression i:
                    e = Unwrap(i.Target);
                    break;
                case MemberAccess m:
                    changeable |= PlaceHeld(m.Target) is ClassType c && c.Symbol.Field(m.Member) is { Mut: true };
                    e = Unwrap(m.Target);
                    break;
                default:
                    return false; // no place, which MutReceiver reported
            }
        }
    }

    /// <summary>N9, R3: whether the way to a place passes a <c>weak</c> reference, across each item of a list on it too (<see cref="RanOverPlace"/>).</summary>
    private bool PassesWeak(Expression place)
    {
        var e = Unwrap(place);
        return PathOf(e) is { } path ? ThroughWeak(path) : PlaceType(e) is WeakRefType || e switch
        {
            IndexExpression i => PassesWeak(i.Target),
            MemberAccess m => PassesWeak(m.Target),
            _ => false,
        };
    }

    /// <summary>The root of a path of members, conditional or not: the expression the first member is read from.</summary>
    private static Expression PathRoot(Expression e)
    {
        var root = Unwrap(e);
        while (root is MemberAccess m)
        {
            root = Unwrap(m.Target);
        }

        return root;
    }

    /// <summary>
    /// N9: the first member, from the root, of the path to a <c>mut</c> method's receiver after <c>?.</c> that is read from a nullable
    /// variable or field a call that ran since <paramref name="before"/> can change, with that step's declared type: a call in the
    /// arguments can set it to <c>null</c> before the call takes the place (issue K630); null where no step is so.
    /// </summary>
    private (MemberAccess Step, KurzType Declared)? NullableStepOnTheWay(Expression place, (int Calls, int Code) before)
    {
        var steps = new List<MemberAccess>();
        for (var e = Unwrap(place); e is MemberAccess m; e = Unwrap(m.Target))
        {
            steps.Insert(0, m);
        }

        foreach (var m in steps)
        {
            if (PlaceType(m.Target) is { } declared && Behind(declared) is not null && RanOverPlace(m.Target, before))
            {
                return (m, declared);
            }
        }

        return null;
    }

    /// <summary> N9: a write into a path a call can change, a <c>mut</c> method on it or an item or an entry written into it, read where
    /// the path was known not null, after a call in the write's arguments or value ended that (<see cref="EndChangeableNarrowing"/>): the
    /// write meets what it meets with that call on the line before it, N2's <c>nullable-unchecked</c>, <paramref name="written"/> naming
    /// the write. A longer path through such a field is refused before (K2, M4, M5). <paramref name="throughNullable"/> reads the declared
    /// type of a path that runs through a nullable step before it (<see cref="NarrowedPathType"/>), for a step on the way to a <c>mut</c>
    /// method's receiver (issue K630). <paramref name="place"/>, for a write of an item or an entry, reads a path no call can change too, a
    /// variable's among them: a call in the write that takes the variable as <c>mut</c> ends what was known of it (N7, issue K951), and so
    /// does one in the arguments of a <c>mut</c> method on a value of a copied type (issue K1282), where one on a value the expression
    /// holds is <c>changed-while-held</c> (M7). <paramref name="own"/> is the method's call, whose own <c>mut</c> argument can be what
    /// ended it. Returns whether it reported.
    /// </summary>
    private bool NarrowingEnded(Expression receiver, Func<KurzType, string> written, int line, bool throughNullable = false, bool place = false, CallExpression? own = null)
    {
        var e = Unwrap(receiver);
        if (PathOf(e) is { } path && (place || Changeable(path)) && !frame.Known.Contains(path) && model.HasType(e) && Types.NonNull(model.TypeOf(e).Type) is null
            && (throughNullable ? NarrowedPathType(e) : PathType(e)) is { } declared && Behind(declared) is not null)
        {
            Add(Diagnostic.Error(ErrorIds.NullableUnchecked, line, $"{written(declared)} without a check (N2)") with { OwnHelp = GivenHelp(own, path, e) ?? EndedHelp(e) });
            return true;
        }

        return false;
    }

    /// <summary>N9: the help line where the call's own argument after <c>mut</c> takes the path, or what holds it, which no call before this line can take its place for; null where none does.</summary>
    private string? GivenHelp(CallExpression? own, NullPath path, Expression written) =>
        own?.Arguments.FirstOrDefault(a => a.Word == ArgumentWord.Mut && PathOf(a.Value) is { } given && path.Within(given)) is { } taken
            && SourceOf(taken.Value) is { } text && SourceOf(written) is { } name
            ? $"`mut {text}` lets the method set `{name}` to `null` while it works in it: call the method on a variable that holds the value"
            : null;

    /// <summary> N9: the help line of a write that a call in its arguments or its value refused (<see cref="ChainReceiver"/>, <see
    /// cref="NarrowingEnded"/>): that call can set the path to <c>null</c>, and it runs into a variable first (section 4), the call and
    /// the path as the source writes them, or "a call in this line" where the last call to end the check is no call of a function or a
    /// method (section 4, an assumption there).
    /// </summary>
    private string EndedHelp(Expression path) =>
        $"{((PassesWeak(path) ? weakEndedBy : endedBy) is { } call && SourceOf(call) is { } text ? $"`{text}`" : "a call in this line")} can set {(SourceOf(path) is { } p ? $"`{p}`" : "the path")} to `null`: run it into a variable before this line";

    /// <summary>
    /// N9, V10: an expression as its source writes it, for a help line: a name, a member, an item, a call, a string with holes, an operator over
    /// such expressions, a <c>? :</c> of them and the forms of <see cref="DefaultText"/>; null for another form.
    /// </summary>
    private static string? SourceOf(Expression e) => e switch
    {
        NameExpression n => n.Name,
        ThisExpression => "this",
        NullLiteral => "null",
        UnaryExpression u => SourceOf(u.Operand) is { } operand ? Operator(u.Operator) + operand : null,
        BinaryExpression b => SourceOf(b.Left) is { } left && SourceOf(b.Right) is { } right ? $"{left} {Operator(b.Operator)} {right}" : null,
        ConditionalExpression t => SourceOf(t.Condition) is { } test && SourceOf(t.Then) is { } then && SourceOf(t.Else) is { } other ? $"{test} ? {then} : {other}" : null,
        StringLiteral { IsPlain: false } s => HolesSource(s),
        ParenthesizedExpression p => SourceOf(p.Inner) is { } inner ? $"({inner})" : null,
        MemberAccess m => SourceOf(m.Target) is { } target ? $"{target}{(m.Conditional ? "?." : ".")}{m.Member}" : null,
        IndexExpression i => SourceOf(i.Target) is { } target && SourceOf(i.Index) is { } index ? $"{target}{(i.Conditional ? "?[" : "[")}{index}]" : null,
        CallExpression { TypeArguments.Count: 0, Within: null } c => SourceOf(c.Callee) is { } callee && c.Arguments.Select(ArgumentSource).ToList() is var arguments && arguments.All(a => a is not null)
            ? $"{callee}({string.Join(", ", arguments)})" : null,
        _ => DefaultText(e) is var text && !text.Contains("...", StringComparison.Ordinal) ? text : null,
    };

    /// <summary>V10: a string with holes as its source writes it, or null where its text holds a character that its source writes as an escape.</summary>
    private static string? HolesSource(StringLiteral s)
    {
        var text = "";
        foreach (var part in s.Segments)
        {
            switch (part)
            {
                case HoleSegment { Source: not "" } hole:
                    text += $"{{{hole.Source}{(hole.Format is null ? "" : $":{hole.Format}")}}}";
                    break;
                case TextSegment plain when !plain.Text.Any(c => char.IsControl(c) || c is '"' or '\\' or '{' or '}'):
                    text += plain.Text;
                    break;
                default:
                    return null;
            }
        }

        return $"\"{text}\"";
    }

    /// <summary>An argument as its source writes it, its name and its word in front (D11, M7, U12), or null (<see cref="SourceOf"/>).</summary>
    private static string? ArgumentSource(Argument a) =>
        SourceOf(a.Value) is { } value
            ? (a.Name is null ? "" : $"{a.Name}: ") + a.Word switch { ArgumentWord.Mut => "mut ", ArgumentWord.Copy => "copy ", ArgumentWord.Move => "move ", _ => "" } + value
            : null;

    /// <summary> N5: <c>xs?[i]</c> is null where <c>xs</c> is and its item at <c>i</c> otherwise, and the rest of the chain is skipped with it, as C#'s <c>?[]</c> (section 4): the type of the
    /// item made nullable, or the item's own where it is nullable, and of a <c>weak</c> item its read, a strong <c>T?</c> (R3). The index runs only where the list is not null, so only what
    /// held before it is known after. On a value that is not nullable it is <c>type-mismatch</c>, as <c>?.</c> is (section 4, an assumption there), with a part in it as well; a part,
    /// <c>xs?[a..b]</c>, on a nullable list is <c>not supported</c> (section 4 names the item), and so is <c>m?[key]</c> on a nullable map.
    /// </summary>
    private Typed CheckConditionalIndex(IndexExpression i)
    {
        var target = CheckNullable(i.Target);
        if (i.Index is RangeExpression)
        {
            if (target.IsError)
            {
                // the target's own error, and nothing more (E1)
            }
            else if (Types.NonNull(target.Type) is null)
            {
                NotNullable(i, target);
            }
            else
            {
                NotSupported(i.Line, "a part after `?[` (N5, M9)");
            }

            CheckLoosely(i.Index);
            return Typed.Error;
        }

        if (Types.NonNull(target.Type) is MapType)
        {
            NotSupported(i.Line, "`?[` on a map (N5, M9)"); // a map's entry by `?[`, which the emitter does not lay out
            CheckLoosely(i.Index);
            return Typed.Error;
        }

        var before = frame.Known;
        var index = CheckExpression(i.Index, Types.Int);
        frame.Known = before.Intersect(frame.Known);
        if (target.IsError)
        {
            return Typed.Error;
        }

        if (Types.NonNull(target.Type) is not { } inner)
        {
            NotNullable(i, target);
            return Typed.Error;
        }

        if (Types.SecretOf(inner) is ListType)
        {
            NotSupported(i.Line, $"`?[` on {Types.A(inner)} (N5, H8)"); // an item of a secret list by `?[`, which the emitter does not lay out
            return Typed.Error;
        }

        if (inner is not ListType list)
        {
            Report(inner is PrimitiveType { Kind: Primitive.String } or TextBuilderType ? ErrorIds.StringIndex : ErrorIds.TypeMismatch, i.Line, inner is PrimitiveType { Kind: Primitive.String }
                ? "a string is indexed through `.Bytes` or `.Chars` (T15)"
                : inner is TextBuilderType ? BuilderIndexText : $"{Types.A(inner)} is not indexed (M9)");
            return Typed.Error;
        }

        if (Unchecked(index, i.Line, "used as an index"))
        {
            return Typed.Error;
        }

        if (!index.IsError && !Types.IsInteger(index.Type))
        {
            Report(ErrorIds.TypeMismatch, i.Line, $"an index is an integer, not {Types.A(index.Type)} (M9, T2)");
            return Typed.Error;
        }

        if (Types.NonNull(list.Element) is null && list.Element is PointerType or CFunctionType or VoidType)
        {
            NotSupported(i.Line, $"`?[` to {Types.A(list.Element)}, which no `?` makes nullable (N1, N5)");
            return Typed.Error;
        }

        var item = Types.Read(list.Element); // R3: a `weak` item reads as a strong `T?`, as `xs[i]` reads it
        chainMembers[i] = item;
        return new Typed(Types.Nullable(item));
    }
}
