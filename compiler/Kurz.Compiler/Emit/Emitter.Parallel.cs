using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using FunctionType = Kurz.Compiler.Semantics.FunctionType;
using UnionType = Kurz.Compiler.Semantics.UnionType;

namespace Kurz.Compiler.Emit;

/// <summary>
/// Chapter 22: the block <c>parallel { ... }</c>, each of its statements run as the block of an <c>attempt</c> runs (section 6,
/// "Copy in, take over out": the owner, 2026-11-29, issue 525, comment 7253577417), as rayon's <c>join</c> runs its closures on the
/// threads of its pool: a child of its own (the runtime's <c>ParallelNew</c>), a heap of its own (<c>ParallelHeapNew</c>), and a
/// function of its own, whose environment holds what it takes from before the block (<see cref="Enclosed"/>), copied deep into that
/// heap at its start (<see cref="CopyEnvironmentInto"/>), but for what it takes with <c>move</c>, which is handed to it with no copy where
/// the code around the block is the top-level code, and copied in the code of an actor or of a statement, a limit of this build (Z5;
/// <see cref="TakeMoved"/>), and which writes what it declares into its values. The code around the block
/// waits for every statement in the order they are written (<c>ParallelWaited</c>); where one did not end, the first in that order
/// raises its crash (Z7; <c>ParallelCrashed</c>), else the heap of the code takes over each statement's heap with no copy
/// (<c>std.HeapTake</c>), the error case of the first statement that gave one leaves the function (Z6), and the values each declared
/// stand in variables of the code (Z2). The one statement of a block of one runs so too, as a child that an actor it spawns ends with
/// (Z1; section 6, "Reads and memory", comment 7254363008), while such a block splits no work, so that it alone makes a program read no
/// <c>KURZ_THREADS</c> (U35).
/// </summary>
public sealed partial class Emitter
{
    private readonly Queue<PendingStatement> parallelStatements = new();
    private int parallelCount;

    /// <summary>
    /// Z5: the variables the statement's function being emitted takes from its environment, whose drop lets go of each with no test for the
    /// empty value, so that a <c>move</c> of one neither empties its place (<see cref="MovedValue"/>) nor hands it to a block inside the
    /// statement (<see cref="TakeMoved"/>), which counts it once more; so too the variables the block of an <c>attempt</c> takes (U47); empty
    /// for every other function (<see cref="Begin"/>).
    /// </summary>
    private HashSet<VariableSymbol> heldCaptures = new(ReferenceEqualityComparer.Instance);

    /// <summary>The global of the name the child of every statement carries, declared once.</summary>
    private string? parallelName;

    /// <summary>
    /// A statement of a <c>parallel</c> block, emitted as a function of its own after the function it stands in: the file it is in, the
    /// type arguments of that function and its result, which an error case of the statement leaves it with (Z6), the function's IR name,
    /// the IR type of its environment, none where it takes nothing, the variables it takes, in the order of the environment's fields, the
    /// variables it declares and the IR type of its values, the mark that it ran to its end, then those variables' values, and the name a
    /// trace shows for the function it stands in.
    /// </summary>
    private sealed record PendingStatement(Unit Unit, Statement Statement, IReadOnlyDictionary<TypeParameterSymbol, KurzType> Map, KurzType Result, string Name, string? Environment, IReadOnlyList<VariableSymbol> Captures, IReadOnlyList<VariableSymbol> Declares, string Values, string Display)
    {
        /// <summary>The sets of the function the block stands in (R18).</summary>
        public System.Collections.Immutable.ImmutableSortedSet<string> Features { get; init; } = NoFeatures;

        /// <summary>The program's statement the block stands in, or that reached the function it stands in (S11, W1).</summary>
        public int Origin { get; init; }
    }

    /// <summary>
    /// A statement of a <c>parallel</c> block once queued: its reply in the frame, its IR type and that of its values, its message, its heap,
    /// its line, and whether it takes a variable with <c>move</c>, whose heap may hold the frees it put off (<see cref="TakeMoved"/>).
    /// </summary>
    private sealed record StartedStatement(string Reply, string ReplyType, string Values, string Message, string Heap, int Line, bool Takes);

    /// <summary>
    /// Z1, Z2, Z6, Z7: the block <c>parallel { ... }</c>. Each statement's child is made, its function value with what it takes copied
    /// into its heap, its reply linked to the one before it (<see cref="ParallelReply"/>), and its message queued with the one clock the
    /// block read (<c>ParallelNow</c>, <c>ParallelQueued</c>), before the first wait, so that the statements run at once and none is left
    /// unstarted.
    /// </summary>
    private void EmitParallel(Block p)
    {
        if (p.Statements.Count == 0)
        {
            return; // an empty block emits nothing
        }

        var read = Model.ParallelOf(p);
        var result = returnType is UnionType { Named: null } outcomes ? outcomes : null; // D23: a named union is one value, no case of which leaves
        if (parallelName is null)
        {
            parallelName = "@\"parallel.name\"";
            module.Global($"{parallelName} = private unnamed_addr constant %kz.str {StringValue("parallel")}");
        }

        var block = new FunctionType([], Types.Void);
        var now = fn.Value($"call i64 {RuntimeFunction("ParallelNow")}()");
        var stop = fn.Value($"call i64 {RuntimeFunction("ParallelDeadline")}()"); // Z15: the deadline of the `within` block that bounds the statements, 0 for none
        var bounded = fn.Value($"icmp ne i64 {stop}, 0");
        var started = new List<StartedStatement>();
        for (var i = 0; i < p.Statements.Count; i++)
        {
            var statement = p.Statements[i];
            var s = read[i];
            var types = s.Captures.Select(v => Sub(v.Type)).ToList();
            if (types.OfType<VectorType>().FirstOrDefault() is { } vector)
            {
                throw Unsupported(statement.Line, $"a statement of a `parallel` block that takes a variable of type `{vector}`, whose environment is not aligned to it (R18)");
            }

            var again = nestedKeys is not null && nestedAt >= 0; // Z15: the second copy of the statement around the block, which queues nothing
            var key = again ? nestedKeys![nestedAt++] : $"{unit.Prefix}.{display.Replace('"', '\'')}.parallel.{Number(statement.Line)}.{Number(++parallelCount)}";
            var name = $"@\"{key}\"";
            var values = $"{{ i1{string.Concat(s.Declares.Select(v => ", " + Ir(Sub(v.Type))))} }}";
            var (made, environment) = types.Count == 0 ? ($"{{ ptr {name}, ptr null }}", null) : Enclosed(key, name, s.Captures, types, statement.Line, declared: again);
            if (!again)
            {
                nestedKeys?.Add(key);
                parallelStatements.Enqueue(new PendingStatement(unit, statement, map, returnType, name, environment, s.Captures, s.Declares, values, display) { Features = features, Origin = origin });
            }

            var heap = fn.Value($"call ptr {RuntimeFunction("ParallelHeapNew")}()");
            var child = fn.Value($"call ptr {RuntimeFunction("ParallelNew")}(ptr {parallelName}, i64 {stop})");
            var reference = Reference(child);
            var childHeap = fn.Value($"load ptr, ptr {fn.Value($"getelementptr i8, ptr {child}, i64 -64")}"); // the child's heap, its record's word at -64
            var message = ParallelMessage();
            var queued = fn.Value($"call ptr {RuntimeFunction("AllocateIn")}(ptr {childHeap}, i64 {IrSize(message)})");
            var replyType = ParallelReply(result, values);
            var table = $"@\"parallel.table.{Number(++actorSites)}\"";
            module.Global($"{table} = private unnamed_addr constant [3 x ptr] [ptr {ParallelRun(key, name, result, values, replyType)}, ptr {ParallelCopy()}, ptr {ParallelDrop()}]");
            fn.Emit($"store ptr {table}, ptr {MessageField(message, queued, 1)}");
            var taken = Enumerable.Range(0, types.Count).Where(j => s.Moves.Contains(s.Captures[j]) && Counted(types[j])).ToList();
            if (environment is null)
            {
                fn.Emit($"store %kz.fn {made}, ptr {MessageField(message, queued, MessageArguments)}");
            }
            else
            {
                var crossed = Crossed(made, block, heap, CopyEnvironmentInto(types, taken));
                fn.Emit($"store %kz.fn {crossed}, ptr {MessageField(message, queued, MessageArguments)}");
                Release(made, block); // the environment the copy was made from, in the heap of the code around the block
                if (taken.Count > 0)
                {
                    TakeMoved(fn.Value($"extractvalue %kz.fn {crossed}, 1"), environment, s.Captures, types, taken, heap);
                }
            }

            fn.Emit($"store ptr {heap}, ptr {MessageField(message, queued, MessageArguments + 1)}");
            var reply = fn.Alloca(replyType, "reply");
            fn.Emit($"store i32 0, ptr {reply}");
            fn.Emit($"store ptr {fn.Value($"call ptr {StdFunction("HeapCurrent")}()")}, ptr {ReplyField(replyType, reply, ReplyHeap)}");
            fn.Emit($"store ptr null, ptr {ReplyField(replyType, reply, ReplyHeap + 1)}");
            fn.Emit($"store ptr null, ptr {ReplyField(replyType, reply, ReplyHeap + 2)}");
            fn.Emit($"store ptr {queued}, ptr {ReplyField(replyType, reply, ReplyHeap + 3)}");
            fn.Emit($"store i64 0, ptr {ReplyField(replyType, reply, ReplyHeap + 4)}");
            if (started.Count > 0)
            {
                // the reply after the one before it, which a fall of the code that waits on that one takes off its message too
                fn.Emit($"store ptr {reply}, ptr {ReplyField(started[^1].ReplyType, started[^1].Reply, ReplyHeap + 2)}");
            }

            fn.Emit($"call void {RuntimeFunction("ReplyWaiter")}(ptr {reply})"); // the waiter before the message is queued
            fn.Emit($"store ptr {reply}, ptr {MessageField(message, queued, 2)}");
            OwnHeapStored(message, queued, null); // built in the child's heap, which no `ActorHeap` gave
            var (blockIn, blockAt) = Placed(p.Line);
            var (statementIn, statementAt) = Placed(statement.Line);
            var queuedAt = fn.Value($"select i1 {bounded}, i32 {Number(blockAt)}, i32 {Number(statementAt)}"); // Z15: a deadline of the block passed raises at the block's line
            var queuedIn = blockIn == statementIn ? StringValue(blockIn) : fn.Value($"select i1 {bounded}, %kz.str {StringValue(blockIn)}, %kz.str {StringValue(statementIn)}");
            fn.Emit($"call void {RuntimeFunction("ParallelQueued")}({ReferenceWords(reference)}, ptr {queued}, %kz.str {queuedIn}, i32 {queuedAt}, i64 {now})");
            started.Add(new StartedStatement(reply, replyType, values, queued, heap, statement.Line, taken.Count > 0));
        }

        // each wait, and each raise of a statement that did not end, at the statement's line, which a trace names
        var location = fn.Location;
        var kinds = new List<string>();
        foreach (var w in started)
        {
            At(w.Line);
            kinds.Add(fn.Value($"call i32 {RuntimeFunction("ParallelWaited")}(ptr {w.Reply}, ptr {w.Message}, {Site(w.Line)})"));
        }

        fn.Location = location;
        var into = fn.Value($"call ptr {StdFunction("HeapCurrent")}()");
        var failed = "false";
        foreach (var kind in kinds)
        {
            failed = fn.Value($"or i1 {failed}, {fn.Value($"icmp ne i32 {kind}, 1")}");
        }

        var fell = fn.Label("parallel.fell");
        var ran = fn.Label("parallel.ran");
        fn.CondBranch(failed, fell, ran);

        // Z7: a statement that did not end: the heap of each statement that ended taken over, its values dying with the code's crash, the
        // heap of every other freed, which no thread writes any more, and the first in the written order raised
        fn.Block(fell);
        for (var i = 0; i < started.Count; i++)
        {
            var took = fn.Label("parallel.took");
            var freed = fn.Label("parallel.freed");
            var next = fn.Label("parallel.next");
            PutOff(started[i]);
            fn.CondBranch(fn.Value($"icmp eq i32 {kinds[i]}, 1"), took, freed);
            fn.Block(took);
            fn.Emit($"call void {StdFunction("HeapTake")}(ptr {into}, ptr {started[i].Heap})");
            fn.Branch(next);
            fn.Block(freed);
            fn.Emit($"call void {StdFunction("HeapFree")}(ptr {started[i].Heap})");
            fn.Branch(next);
            fn.Block(next);
        }

        for (var i = 0; i < started.Count; i++)
        {
            var raise = fn.Label("parallel.raise");
            var on = fn.Label("parallel.on");
            fn.CondBranch(fn.Value($"icmp eq i32 {kinds[i]}, 1"), on, raise);
            fn.Block(raise);
            At(started[i].Line);
            var crashed = fn.Label("parallel.crashed");
            var other = fn.Label("parallel.ended");
            fn.CondBranch(fn.Value($"icmp eq i32 {kinds[i]}, 2"), crashed, other);
            fn.Block(crashed);
            var crash = fn.Value($"load ptr, ptr {ReplyField(started[i].ReplyType, started[i].Reply, ReplyHeap + 1)}");
            var stopped = fn.Label("parallel.stopped");
            var own = fn.Label("parallel.own");
            fn.CondBranch(fn.Value($"icmp ne i64 {fn.Value($"load i64, ptr {ReplyField(started[i].ReplyType, started[i].Reply, ReplyHeap + 4)}")}, 0"), stopped, own);
            fn.Block(stopped);
            fn.Emit($"call void {RuntimeFunction("PendingLeft")}(ptr {crash})"); // Z15: the statement's raise at its deadline gives way to the block's
            TimedOutAt(stop, p.Line);
            fn.Block(own);
            At(started[i].Line);
            fn.Emit($"call void {RuntimeFunction("ParallelCrashed")}(ptr {crash})");
            fn.Unreachable();
            fn.Block(other);
            var gone = fn.Label("parallel.gone");
            var late = fn.Label("parallel.late");
            fn.CondBranch(fn.Value($"icmp eq i32 {kinds[i]}, 3"), gone, late);
            fn.Block(gone);
            Raise("actor-gone", started[i].Line);
            fn.Block(late);
            var dropped = fn.Label("parallel.dropped");
            var unbounded = fn.Label("parallel.unbounded");
            fn.CondBranch(bounded, dropped, unbounded);
            fn.Block(dropped);
            TimedOutAt(stop, p.Line); // Z15: a statement whose message its block's deadline dropped
            fn.Block(unbounded);
            At(started[i].Line);
            Raise("call-timeout", started[i].Line);
            fn.Block(on);
        }

        fn.Unreachable();

        // Z2: every statement ended: its heap taken over
        fn.Location = location;
        fn.Block(ran);
        foreach (var s in started)
        {
            PutOff(s);
            fn.Emit($"call void {StdFunction("HeapTake")}(ptr {into}, ptr {s.Heap})");
        }

        // Z6: the error case of the first statement in the written order that gave one leaves the function, the values of every other
        // statement that ran to its end and the error cases of the later ones let go of first
        if (result is not null)
        {
            var ends = started.Select(s => fn.Value($"load i1, ptr {fn.Value($"getelementptr {s.Values}, ptr {ReplyField(s.ReplyType, s.Reply, ReplyHeap + 6)}, i32 0, i32 0")}")).ToList();
            for (var i = 0; i < started.Count; i++)
            {
                var leave = fn.Label("parallel.leave");
                var on = fn.Label("parallel.on");
                fn.CondBranch(ends[i], on, leave);
                fn.Block(leave);
                for (var k = 0; k < started.Count; k++)
                {
                    if (k != i)
                    {
                        LetGoOfStatement(started[k], read[k].Declares, ends[k], k > i ? result : null);
                    }
                }

                Leave(fn.Value($"load {Ir(result)}, ptr {ReplyField(started[i].ReplyType, started[i].Reply, ReplyHeap + 5)}"), result, result.Cases.Skip(1).ToList(), started[i].Line);
                fn.Block(on);
            }
        }

        // Z2: the values each statement declared in variables of the code around the block, which is no scope
        for (var i = 0; i < started.Count; i++)
        {
            var values = ReplyField(started[i].ReplyType, started[i].Reply, ReplyHeap + 6);
            var declares = read[i].Declares;
            for (var j = 0; j < declares.Count; j++)
            {
                var v = declares[j];
                var type = Sub(v.Type);
                var slot = fn.Alloca(Ir(type), v.Name);
                fn.Emit($"store {Ir(type)} {fn.Value($"load {Ir(type)}, ptr {fn.Value($"getelementptr {started[i].Values}, ptr {values}, i32 0, i32 {Number(j + 1)}")}")}, ptr {slot}");
                slots[v] = slot;
                Declare(slot, type);
            }
        }
    }

    /// <summary>
    /// Z5 with U12: the variables a statement takes with <c>move</c>, at the indexes <paramref name="taken"/> of its captures, handed to it
    /// (section 6, the owner, 2026-12-03, issue 717, comments 7372016977, "No copy, as Rust", and 7374631941, "Walk at start"). The copy of
    /// the environment <paramref name="environment"/> at <paramref name="copy"/> holds each such value as it was, one count more
    /// (<see cref="CopyEnvironmentInto"/>); the place of each variable is emptied and its count let go of, so that the count goes with the
    /// value to the statement, but where the place is a capture of the function being emitted, whose environment lets go of it without a test
    /// for the empty value: such a place stands in a statement's code alone, where the value is copied. Then, in the top-level code, the
    /// runtime's <c>ParallelInPlace</c>, the statement's heap <paramref name="heap"/>
    /// puts off each free of a block of another heap (<c>HeapDefers</c>) and each value is walked where it stands (<see cref="AdoptAt"/>), so
    /// that a block one count holds stays in the heap of the code around the block and a block another value holds is copied; in the code
    /// of an actor, whose heap a fall can free while the statement runs, and in the code of a statement, which runs as an actor's child, a
    /// block nested in a statement and a function a statement calls among it, each value is copied into the statement's heap and let go of,
    /// as a statement copies what it takes with no word, a limit of this build (Z5). Both run in one session in which every block goes into
    /// the memo, so that no copy is filled from a block a let-go freed.
    /// </summary>
    private void TakeMoved(string copy, string environment, IReadOnlyList<VariableSymbol> captures, List<KurzType> types, List<int> taken, string heap)
    {
        foreach (var j in taken)
        {
            var v = captures[j];
            if (EmptyValue(types[j]) is { } empty && v.Kind != VariableKind.Loop && !heldCaptures.Contains(v) && slots.TryGetValue(v, out var slot))
            {
                var value = fn.Value($"load {Ir(types[j])}, ptr {slot}");
                fn.Emit($"store {Ir(types[j])} {empty}, ptr {slot}");
                ReleaseHeld(value, types[j]);
            }
        }

        var session = CopySession(taken.Count, heap, noExit: true);
        fn.Emit($"store i64 1, ptr {fn.Value($"getelementptr [11 x i64], ptr {session}, i32 0, i32 7")}"); // every block into the memo
        var inPlace = fn.Label("parallel.in.place");
        var copied = fn.Label("parallel.copied");
        var done = fn.Label("parallel.taken");
        fn.CondBranch(fn.Value($"call i1 {RuntimeFunction("ParallelInPlace")}()"), inPlace, copied);
        fn.Block(inPlace);
        fn.Emit($"call void {StdFunction("HeapDefers")}(ptr {heap})");
        foreach (var j in taken)
        {
            var slot = Capture(environment, copy, j);
            fn.Emit($"call void {CopyRun()}(ptr {slot}, ptr {slot}, ptr {AdoptInto(types[j])}, ptr {session})");
        }

        fn.Branch(done);
        fn.Block(copied);
        foreach (var j in taken)
        {
            var slot = Capture(environment, copy, j);
            var old = fn.Value($"load {Ir(types[j])}, ptr {slot}");
            fn.Emit($"call void {CopyRun()}(ptr {slot}, ptr {slot}, ptr {CopyInto(types[j])}, ptr {session})");
            Release(old, types[j]);
        }

        fn.Branch(done);
        fn.Block(done);
    }

    /// <summary>
    /// Z5: the frees a statement that takes a variable with <c>move</c> put off while it ran (<see cref="TakeMoved"/>), made by the code around
    /// the block before it takes over or frees the statement's heap, which no thread writes any more (the standard library's <c>HeapDeferred</c>).
    /// </summary>
    private void PutOff(StartedStatement s)
    {
        if (s.Takes)
        {
            fn.Emit($"call void {StdFunction("HeapDeferred")}(ptr {s.Heap})");
        }
    }

    /// <summary>
    /// Z6: what a statement lets go of where its block leaves by another statement's error case: where it ran to its end, the values it
    /// declared, else, where <paramref name="result"/> names the function's result, the error case it left with.
    /// </summary>
    private void LetGoOfStatement(StartedStatement s, IReadOnlyList<VariableSymbol> declares, string ended, UnionType? result)
    {
        var counted = declares.Select((v, j) => (Type: Sub(v.Type), Index: j + 1)).Where(x => Counted(x.Type)).ToList();
        var outcome = result is not null && Counted(result);
        if (counted.Count == 0 && !outcome)
        {
            return;
        }

        var values = fn.Label("parallel.values");
        var left = fn.Label("parallel.left");
        var done = fn.Label("parallel.done");
        fn.CondBranch(ended, values, left);
        fn.Block(values);
        foreach (var (type, index) in counted)
        {
            Release(fn.Value($"load {Ir(type)}, ptr {fn.Value($"getelementptr {s.Values}, ptr {ReplyField(s.ReplyType, s.Reply, ReplyHeap + 6)}, i32 0, i32 {Number(index)}")}"), type);
        }

        fn.Branch(done);
        fn.Block(left);
        if (outcome)
        {
            Release(fn.Value($"load {Ir(result!)}, ptr {ReplyField(s.ReplyType, s.Reply, ReplyHeap + 5)}"), result!);
        }

        fn.Branch(done);
        fn.Block(done);
    }

    /// <summary>
    /// Z1: a statement's function: its environment in <c>%env</c>, each variable it takes the value the environment holds, and its values in
    /// <c>%out</c>, into which it writes, where it runs to its end, the variables it declared, which it then holds no longer, and the mark
    /// that it ran to its end. Its result is the result of the function the block stands in, a case of whose error side it leaves with as
    /// that function would (Z6, O3); it gives no value where it runs to its end, which the mark says. Z15: the statement is emitted
    /// twice (the owner, 2026-12-08, issue 39, comment 7519822150, "Two copies, zero cost", against one copy whose every turn tests
    /// whether a deadline stands, and against a test only where the block stands in a <c>within</c> block of its own function): the
    /// function itself, whose loops test nothing, so that a block no deadline bounds runs what a function outside any block runs, and
    /// the copy <see cref="Bounded"/> names, which takes the statement's flag as <c>%stop</c> and loads it at each turn of each loop
    /// written in the statement (<see cref="Turn"/>); the function of the statement's message picks between them
    /// (<see cref="ParallelRun"/>). A statement of a block inside the statement is queued once, by the first of the two, and the second
    /// names the same two functions (<see cref="nestedKeys"/>), so that each statement is emitted twice at any depth and the copy with
    /// the test runs the nested statements' copies with the test, which the function of each one's message picks by the deadline it took
    /// on (the owner, 2026-12-08, issue 39, comment 7524666027, "Two copies at any depth").
    /// </summary>
    private void EmitParallelStatement(PendingStatement pending)
    {
        nestedKeys = [];
        try
        {
            nestedAt = -1;
            EmitParallelStatement(pending, bounded: false);
            nestedAt = 0;
            EmitParallelStatement(pending, bounded: true);
            if (nestedAt != nestedKeys.Count)
            {
                throw new InvalidOperationException($"the two copies of the statement at line {pending.Statement.Line} hold different blocks");
            }
        }
        finally
        {
            nestedKeys = null;
        }
    }

    /// <summary>
    /// Z15: while the two functions of a statement are emitted, the keys of the statements of the <c>parallel</c> blocks written in it,
    /// in the order the first function met them, and the place of the second function in them, -1 while the first is emitted; null in
    /// every other function, whose blocks queue each statement as they meet it (<see cref="EmitParallel"/>).
    /// </summary>
    private List<string>? nestedKeys;
    private int nestedAt;

    /// <summary>Z15: the name of the copy of the statement's function <paramref name="name"/> that a block a deadline bounds runs.</summary>
    private static string Bounded(string name) => $"{name[..^1]}.bounded\"";

    /// <summary>One of the two functions of a statement (<see cref="EmitParallelStatement(PendingStatement)"/>).</summary>
    private void EmitParallelStatement(PendingStatement pending, bool bounded)
    {
        var caller = unit;
        unit = pending.Unit;
        try
        {
            features = pending.Features;
            var result = pending.Result is UnionType { Named: null } outcomes ? outcomes : null; // D23: a named union is one value, no case of which leaves
            var name = bounded ? Bounded(pending.Name) : pending.Name;
            Begin(new IrFunction($"internal {(result is null ? "void" : Ir(result))} {name}(ptr %env, ptr %out{(bounded ? ", ptr %stop" : "")})", FeatureAttributes(features)), pending.Map, pending.Result);
            statementFunction = bounded ? fn : null;
            Trace($"{pending.Display}.parallel", Symbol(name), pending.Statement.Line);
            for (var i = 0; i < pending.Captures.Count; i++)
            {
                slots[pending.Captures[i]] = Capture(pending.Environment!, "%env", i);
                heldCaptures.Add(pending.Captures[i]);
            }

            scopes.Add([]);
            EmitStatements([pending.Statement]);
            if (!fn.Terminated)
            {
                var kept = new HashSet<string>(StringComparer.Ordinal);
                for (var j = 0; j < pending.Declares.Count; j++)
                {
                    var type = Sub(pending.Declares[j].Type);
                    var slot = slots[pending.Declares[j]];
                    kept.Add(slot);
                    fn.Emit($"store {Ir(type)} {fn.Value($"load {Ir(type)}, ptr {slot}")}, ptr {fn.Value($"getelementptr {pending.Values}, ptr %out, i32 0, i32 {Number(j + 1)}")}");
                }

                LetGoOf(scopes[^1].Where(x => !kept.Contains(x.Slot)).ToList());
                fn.Emit($"store i1 true, ptr {fn.Value($"getelementptr {pending.Values}, ptr %out, i32 0, i32 0")}");
                fn.Return(result is null ? null : $"{Ir(result)} {Zero(result)}");
            }

            End();
        }
        finally
        {
            unit = caller;
            statementFunction = null;
        }
    }

    /// <summary>
    /// Z15: the copy of the function of a statement of a <c>parallel</c> block being emitted that a block a deadline bounds runs, whose
    /// parameter <c>%stop</c> holds the address of the statement's flag (the runtime's <c>StatementFlag</c>); null while any other function
    /// is emitted, the statement's function with no test, a lambda's, a guarded block's and a helper's among them, whose loops test nothing
    /// (the owner, 2026-12-08, issue 39, comment 7519822150, "As built", against a test in every loop of every function and against a
    /// second copy of each function a statement reaches).
    /// </summary>
    private IrFunction? statementFunction;

    /// <summary>
    /// Z15: the label a turn of a loop goes back to its head <paramref name="head"/> by, a <c>continue</c> among them: in a statement's
    /// function (<see cref="statementFunction"/>) a block of its own, which <see cref="Turned"/> starts, else the head itself.
    /// </summary>
    private string TurnLabel(string head) => statementFunction is not null && statementFunction == fn ? fn.Label("turn") : head;

    /// <summary>
    /// Z15: the block <paramref name="turn"/> of <see cref="TurnLabel"/>, where it is no head, started after the loop's body, which falls
    /// into it, with the test of the deadline (<see cref="Turn"/>) of the loop at <paramref name="line"/>; the caller branches on to the head.
    /// </summary>
    private void Turned(string turn, string head, int line)
    {
        if (turn != head)
        {
            fn.Block(turn);
            Turn(line);
        }
    }

    /// <summary>
    /// Z15: a turn of a loop of a statement of a <c>parallel</c> block, at the loop's line <paramref name="line"/>, where the statement stops
    /// once the deadline of the <c>within</c> block that bounds it passed (the owner, 2026-12-04, issue 39, comment 7406997097, Q22b, "a
    /// check of the deadline ... at each turn of a loop"): a load of the statement's flag and a branch (the
    /// owner, 2026-12-08, issue 39, comment 7519822150, "Flag set by a timer", against a read of the clock at each turn and against one at
    /// every so many turns), and only where the flag is set, the runtime's <c>ParallelTurn</c>, which raises <c>call-timeout</c>. The load
    /// is atomic, since the timer's thread writes the flag, which also keeps the load at its turn, where a plain one is moved out of a
    /// loop that writes no memory. Nothing in any other function.
    /// </summary>
    private void Turn(int line)
    {
        if (statementFunction is null || statementFunction != fn)
        {
            return;
        }

        var check = fn.Label("turn.check");
        var on = fn.Label("turn.on");
        fn.CondBranch(fn.Value($"icmp ne i64 {fn.Value("load atomic i64, ptr %stop monotonic, align 8")}, 0"), check, on);
        fn.Block(check);
        fn.Emit($"call void {RuntimeFunction("ParallelTurn")}({Site(line)})");
        fn.Branch(on);
        fn.Block(on);
    }

    /// <summary>
    /// Z15: <c>call-timeout</c> raised at the block's line <paramref name="line"/> where the deadline <paramref name="stop"/> of the block
    /// stopped a statement, through the runtime's <c>TimedOut</c>, which marks the statement the block stands in stopped too where that
    /// deadline is its own (the owner, 2026-12-04, issue 39, comment 7406997097, Q22c).
    /// </summary>
    private void TimedOutAt(string stop, int line)
    {
        At(line);
        fn.Emit($"call void {RuntimeFunction("TimedOut")}(i64 {stop}, {Site(line)})");
        fn.Unreachable();
    }

    /// <summary>
    /// Z1: the IR type of the message of a statement, a message's seven words (<see cref="MessageType"/>), the statement's function value at
    /// <see cref="MessageArguments"/>, and the statement's heap after it.
    /// </summary>
    private static string ParallelMessage() => "{ ptr, ptr, ptr, i64, i64, i64, i64, %kz.fn, ptr }";

    /// <summary>
    /// Z1, Z6, Z15: the IR type of the reply of a statement, an <c>attempt</c>'s (<see cref="AttemptReply"/>) to the slot of the crash's
    /// message, then the reply of the statement after it, null for the last, and the statement's message, which the runtime's <c>Fall</c>
    /// reads at bytes 96 and 104 where the code that waits falls (<c>ParallelUnhooked</c>), then the mark that the deadline of the block
    /// stopped the statement, which the runtime's <c>StopMarked</c> writes at byte 112 beside the crash, then the case its function left
    /// with, of the result of the function the block stands in, a byte where that is no union, and the statement's values.
    /// </summary>
    private string ParallelReply(UnionType? result, string values) =>
        $"{{ i32, ptr, i64, ptr, ptr, i64, ptr, i64, i64, ptr, ptr, ptr, ptr, ptr, i64, {(result is null ? "i8" : Ir(result))}, {values} }}";

    /// <summary>The address of the field <paramref name="index"/> of the reply <paramref name="reply"/> of the IR type <paramref name="replyType"/>.</summary>
    private string ReplyField(string replyType, string reply, int index) => fn.Value($"getelementptr {replyType}, ptr {reply}, i32 0, i32 {Number(index)}");

    /// <summary>
    /// Z1: the function of the message of a statement, which the runtime calls in the child with its state and the message: the statement's
    /// function called with the statement's heap the one the allocation entry serves, the copy whose loops load the statement's flag where
    /// a deadline bounds the statement and the copy with no test where none does (Z15; the runtime's <c>StatementFlag</c>), the function
    /// value let go of, then, as an
    /// <c>attempt</c>'s message (<see cref="AttemptRun"/>), the children of the child ended (the runtime's <c>ChildrenEnded</c>; U13), the
    /// reply taken off the message by the runtime's <c>ReplyTaken</c>, the case the
    /// function left with and the values moved beside it, with no copy, since the code around the block takes over the heap they stand in,
    /// and the reply set (<c>Replied</c>); where the code that waits fell meanwhile, which took the reply off the message, the heap freed.
    /// The message's block stays in the child's heap, which the child's end frees, so that the swap of that fall finds it.
    /// </summary>
    private string ParallelRun(string key, string name, UnionType? result, string values, string replyType) => Helper($"parallel.run.{key}", "void", ["ptr", "ptr"], () =>
    {
        var message = ParallelMessage();
        var made = fn.Value($"load %kz.fn, ptr {MessageField(message, "%a1", MessageArguments)}");
        var heap = fn.Value($"load ptr, ptr {MessageField(message, "%a1", MessageArguments + 1)}");
        var outcome = fn.Alloca(result is null ? "i8" : Ir(result), "outcome");
        var held = fn.Alloca(values, "values");
        fn.Emit($"store i1 false, ptr {fn.Value($"getelementptr {values}, ptr {held}, i32 0, i32 0")}");
        var before = fn.Value($"call ptr {StdFunction("HeapUse")}(ptr {heap})");
        var environment = fn.Value($"extractvalue %kz.fn {made}, 1");
        var stop = fn.Value($"call ptr {RuntimeFunction("StatementFlag")}()"); // Z15: the statement's flag, null where no deadline bounds it
        var bounded = fn.Label("parallel.bounded");
        var free = fn.Label("parallel.free");
        var ran = fn.Label("parallel.ran");
        fn.CondBranch(fn.Value($"icmp ne ptr {stop}, null"), bounded, free);
        foreach (var (label, call) in new[]
        {
            (bounded, $"{Bounded(name)}(ptr {environment}, ptr {held}, ptr {stop})"), // the copy whose loops load the flag
            (free, $"{name}(ptr {environment}, ptr {held})"), // the copy with no test
        })
        {
            fn.Block(label);
            if (result is null)
            {
                fn.Emit($"call void {call}");
            }
            else
            {
                fn.Emit($"store {Ir(result)} {fn.Value($"call {Ir(result)} {call}")}, ptr {outcome}");
            }

            fn.Branch(ran);
        }

        fn.Block(ran);

        Release(made, new FunctionType([], Types.Void));
        fn.Emit($"call ptr {StdFunction("HeapUse")}(ptr {before})");
        fn.Emit($"call void {RuntimeFunction("ChildrenEnded")}(ptr %a0)");
        var reply = fn.Value($"call ptr {RuntimeFunction("ReplyTaken")}(ptr %a1)");
        var answered = fn.Label("answered");
        var dropped = fn.Label("dropped");
        var joined = fn.Label("joined");
        fn.CondBranch(fn.Value($"icmp ne ptr {reply}, null"), answered, dropped);
        fn.Block(dropped);
        fn.Emit($"call void {StdFunction("HeapFree")}(ptr {heap})");
        fn.Branch(joined);
        fn.Block(answered);
        if (result is not null)
        {
            fn.Emit($"store {Ir(result)} {fn.Value($"load {Ir(result)}, ptr {outcome}")}, ptr {ReplyField(replyType, reply, ReplyHeap + 5)}");
        }

        fn.Emit($"store {values} {fn.Value($"load {values}, ptr {held}")}, ptr {ReplyField(replyType, reply, ReplyHeap + 6)}");
        fn.Emit($"call void {RuntimeFunction("Replied")}(ptr {reply})");
        fn.Branch(joined);
        fn.Block(joined);
        fn.Return(null);
    });

    /// <summary>
    /// U21, Z1: the function that copies the message of a statement into a heap, the second of its table: its words as they are, the
    /// function value among them, whose environment stands in the statement's heap and not in the message's.
    /// </summary>
    private string ParallelCopy() => Helper("parallel.copy", "ptr", ["ptr", "ptr"], () =>
    {
        var message = ParallelMessage();
        var moved = fn.Value($"call ptr {RuntimeFunction("AllocateIn")}(ptr %a1, i64 {IrSize(message)})");
        fn.Emit($"store {message} {fn.Value($"load {message}, ptr %a0")}, ptr {moved}");
        fn.Emit($"store ptr null, ptr {MessageField(message, moved, 0)}");
        fn.Return($"ptr {moved}");
    });

    /// <summary>
    /// U37, Z1: the function that drops the message of a statement unrun, the third of its table: the message's block freed, which
    /// <c>std.Free</c> gives back to the heap it came from, the child's, and not to the heap of the thread that drops it, and nothing of
    /// the statement's heap, which holds the function value's environment and which the code around the block frees whole as it reads the
    /// drop (<c>ParallelWaited</c>), so that no thread writes it after that code read the reply.
    /// </summary>
    private string ParallelDrop() => Helper("parallel.drop", "void", ["ptr"], () =>
    {
        fn.Emit($"call void {StdFunction("Free")}(ptr %a0, i64 {IrSize(ParallelMessage())})");
        fn.Return(null);
    });
}
