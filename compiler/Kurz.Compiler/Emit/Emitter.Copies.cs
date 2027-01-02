using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using FunctionType = Kurz.Compiler.Semantics.FunctionType;
using UnionType = Kurz.Compiler.Semantics.UnionType;
using VoidType = Kurz.Compiler.Semantics.VoidType;

namespace Kurz.Compiler.Emit;

/// <summary> U12: the copy of a value that crosses into an actor, at each argument of a message and of <c>spawn</c>, and back to the caller as a message's result, and of a value after <c>copy</c> at any call. A crossing copies every
/// counted block the value reaches into the heap of the actor it crosses into, or of the caller its result goes to, the sender making the copy (section 6), so that the heap of an actor holds every block its code reaches and is freed
/// whole at the actor's end (section 3): a value arrives as a copy of its own, with a count of one, made before the message is queued, a string's block, a list's, a map's, a <c>data</c> block, an instance and the environment of a
/// lambda among them; a value after <c>copy</c> at a call that is no crossing has every block on a path to a class instance that passes through no function value and no actor's reference copied, the instance among them, and shares by
/// its count every other block. The copy is made by the type's helpers: a new block for each block on the way, each count an instance's block holds at one; a class with derived classes copies through the copy slot of the instance's
/// table (K6); whether a block that reaches no instance is copied is the session's, which the runtime's <c>CopyWhole</c> reads. The copies one call makes, of its arguments, share one memo, the call's session in the caller's frame, so
/// that two paths that reach one block, in one argument or in two, reach one copy, and a result has a session of its own; each argument is copied where it is evaluated, or, of a message with an argument that can
/// raise after one that crosses, after its last (<see cref="Arguments"/>), left to right, and the memo holds a count of each block it maps until the call's last copy (section 6). A <c>weak</c> reference points at the copy of
/// its target where the call's copies hold the target, else null, set at the call's last copy, so that each copy of a call of more than one is read after its last, or made in the place its callee reads
/// (CrossInto), one that holds a <c>weak</c> reference in its own bytes among them; and the blocks whose items or fields wait to be copied go on the runtime's work list, so that a chain of any length crosses with no deeper stack than
/// the nesting of its types (<c>runtime/common/runtime.kz</c>, "the copy of a value that crosses"). The copy of a map whose keys reach a class instance places each key again under its copy's hash once the run's work list is empty
/// (<see cref="FillMap"/>). A copy runs no program code.
/// </summary>
public sealed partial class Emitter
{
    // K6 with U12: the classes whose values a copy reads through their tables, whose tables then hold each class's copy
    private readonly HashSet<ClassSymbol> copiedThroughTable = new(ReferenceEqualityComparer.Instance);

    // U12: the session of the call each argument after `copy` stands in, where the call makes more than one copy (CallSession)
    private readonly Dictionary<Expression, string> copySessions = new(ReferenceEqualityComparer.Instance);

    // U12: the sessions of more than one copy begun in each region, which its end, or a jump out of it, ends (LetGo)
    private readonly Dictionary<List<(string Value, KurzType Type)>, List<string>> regionSessions = new(ReferenceEqualityComparer.Instance);

    // U12: the slots of the copies each session of more than one copy made so far, which its call reads after its last copy (Late), keyed
    // by the function that runs the session and its name, which is unique only in that function: a guarded block's function, begun in the
    // middle of an argument with a count of its own, can name a session as the function around it named the call's open one (LateKey)
    private readonly Dictionary<(IrFunction Function, string Session), List<(string Slot, KurzType Type, bool Held)>> lateCopies = new();

    /// <summary>
    /// U12: whether a value of the type reaches a class instance through a block a copy makes anew: an instance, an interface's value and a
    /// <c>weak</c> reference, and a list, a map, a union and a <c>data</c> value that hold one, but no function value, whose environment
    /// crosses by its count, and no actor's reference.
    /// </summary>
    private bool ReachesInstance(KurzType type) => ReachesInstance(type, new HashSet<string>(StringComparer.Ordinal));

    private bool ReachesInstance(KurzType type, HashSet<string> seen) => type switch
    {
        ClassType or InterfaceType or WeakRefType => true,
        ListType l => ReachesInstance(l.Element, seen),
        MapType m => ReachesInstance(m.Key, seen) || ReachesInstance(m.Value, seen),
        UnionType { Named: not null } u when !seen.Add(Lower.Mangle(u)) => false, // D22: one that holds itself through a list or a map ends
        UnionType u => u.Cases.Any(c => ReachesInstance(c, seen)),
        DataType d when layout.IsBlock(d) => layout.Derived(d).Any(x => seen.Add(x.Linked) && Layout.Fields(x).Any(f => ReachesInstance(f, seen))),
        DataType d => seen.Add(d.Linked) && Layout.Fields(d).Any(f => ReachesInstance(f, seen)),
        _ => false,
    };

    /// <summary>
    /// U12: the copy of a value, a value of its own with one count of each block it holds: the type's copy run from a slot that holds the
    /// value into the slot <paramref name="into"/>, in the call's session <paramref name="session"/>, else in a session of its own
    /// (<see cref="CopyRun"/>), whose copies go into the heap <paramref name="heap"/> of a crossing, every counted block among them, or,
    /// for null, after <c>copy</c> at a call that is no crossing, into the heap the allocation entry serves, every block on a path to a
    /// class instance that passes through no function value and no actor's reference among them. A function value crosses by
    /// <paramref name="copyInto"/>, the copy of the environment of its lambda
    /// (<see cref="CopyEnvironmentInto"/>). A session of more than one copy points the <c>weak</c> references of its copies at its last
    /// copy, the ones the slot holds itself among them, a <c>weak T?</c> and a plain <c>data</c> value or a union that holds one, so that
    /// the slot is read after the call's last copy (<see cref="Late"/>), or is the place the callee reads.
    /// </summary>
    private void CrossInto(string into, string value, KurzType type, string? session, string? heap, string? copyInto = null)
    {
        var source = fn.Alloca(Ir(type), "crossing");
        fn.Emit($"store {Ir(type)} {value}, ptr {source}");
        fn.Emit($"call void {CopyRun()}(ptr {into}, ptr {source}, ptr {copyInto ?? CopyInto(type)}, ptr {session ?? CopySession(1, heap)})");
    }

    /// <summary>U12: the copy of a value in a session of its own, read at once, since its one copy ends the session (<see cref="CrossInto"/>).</summary>
    private string Crossed(string value, KurzType type, string? heap, string? copyInto = null)
    {
        var copy = fn.Alloca(Ir(type), "copy");
        CrossInto(copy, value, type, null, heap, copyInto);
        return fn.Value($"load {Ir(type)}, ptr {copy}");
    }

    /// <summary>
    /// U12: the copy of a value in the session <paramref name="session"/> of a call of more than one copy, made where it is evaluated, into
    /// a slot of its own that the call reads after its last copy, which ends the session and points the <c>weak</c> references the slot
    /// holds itself (<see cref="CrossInto"/>); the slot is listed for the session, so that an exit before that read lets go of it where
    /// <paramref name="held"/>, a copy of a message that its callee borrows, as of a temporary of the region (<see cref="EndSessions"/>),
    /// and a copy at a call that is no message is a temporary of the region itself (<see cref="CopiedLate"/>).
    /// </summary>
    private string Late(string value, KurzType type, string session, string? heap, bool held, string? copyInto = null)
    {
        var slot = fn.Alloca(Ir(type), "copy");
        CrossInto(slot, value, type, session, heap, copyInto);
        if (!lateCopies.TryGetValue(LateKey(session), out var listed))
        {
            lateCopies[LateKey(session)] = listed = [];
        }

        listed.Add((slot, type, held));
        return slot;
    }

    /// <summary>
    /// U12: the value of the argument <paramref name="e"/> after <c>copy</c> at a call that is no message, the copy of a value that
    /// reaches a class instance, made in a session of its own, a temporary of the region, and any other value as it is, which no copy
    /// could tell apart from its source. An argument of a call of more than one copy is copied by its
    /// call, which reads it after its last copy (<see cref="CopiedLate"/>).
    /// </summary>
    private string Copied(Expression e, string value, KurzType type)
    {
        if (!ReachesInstance(type))
        {
            return value;
        }

        if (copySessions.ContainsKey(e))
        {
            throw new InvalidOperationException($"the argument after `copy` at line {e.Line} of a call of more than one copy, which its call reads before its last copy (U12)");
        }

        CopySiteOf(e, type);
        return Temp(Crossed(value, type, null), type);
    }

    private void CopySiteOf(Expression e, KurzType type) => Site(e.Line, "copy", $"{Types.A(type)}: `copy` makes a new one, and a new one of each instance it reaches");

    /// <summary>
    /// U12: the argument <paramref name="e"/> after <c>copy</c> in a call of more than one copy, evaluated where it is written and copied
    /// there in the call's session (<see cref="Late"/>): the slot of its copy, which the call reads after its last copy. The slot is a
    /// temporary of the region from its copy to that read (<see cref="ReadLate"/>), whether the slot of the call takes the copy or the
    /// callee borrows it, so that a jump out of the call before the read lets go of the copy with the region's other temporaries, the
    /// last made first (R1), as Rust drops the operands it had evaluated (<see cref="Taken"/>; issue K569), after the session's end has pointed
    /// the <c>weak</c> references the slot holds itself (<see cref="EndSessions"/>).
    /// </summary>
    private string CopiedLate(Expression e)
    {
        var value = EmitUncopied(e);
        copySessions.Remove(e, out var session);
        var type = Sub(Model.TypeOf(e).Type);
        CopySiteOf(e, type);
        var slot = Late(value, type, session!, null, held: false);
        standIns[(fn, slot)] = () => fn.Value($"load {Ir(type)}, ptr {slot}");
        regions[^1].Add((slot, type));
        return slot;
    }

    /// <summary>
    /// U12: the session the copies of a call share where it makes <paramref name="copies"/> of them, more than one, into the heap
    /// <paramref name="heap"/> of a crossing, else null, the one copy then working in a session of its own (<see cref="Crossed"/>): the
    /// memo of a call is the call's, not the argument's. <paramref name="noExit"/> where no code that can leave runs
    /// between its copies, as in the helpers of a restart and of a crash's messages, which open no region (<see cref="CopySession"/>).
    /// </summary>
    private string? CallSession(int copies, string? heap, bool noExit = false) => copies > 1 ? CopySession(copies, heap, noExit) : null;

    /// <summary>
    /// U12: the session begun that the arguments after <c>copy</c> of the call <paramref name="c"/>, which is no message, share where more
    /// than one is copied (<see cref="Copied"/>), before its arguments are read: a call an expression writes, and the call of a constructor
    /// that a class or a constructor writes after its <c>:</c> (K10, K14).
    /// </summary>
    private void ShareCopies(CallExpression c)
    {
        var copied = c.Arguments.Where(a => Model.IsCopied(a.Value) && ReachesInstance(Sub(Model.TypeOf(a.Value).Type))).ToList();
        if (CallSession(copied.Count, null) is { } session)
        {
            foreach (var a in copied)
            {
                copySessions[a.Value] = session;
            }
        }
    }

    /// <summary>
    /// U12: the session of <paramref name="copies"/> copies begun, the runtime's eleven words in the caller's frame (<c>runtime/common/
    /// runtime.kz</c>, "the copy of a value that crosses"), zero from the function's start, so that the end of a region whose code did
    /// not reach the session's start finds none under way: an empty memo, no <c>weak</c> reference, the copies left to make, whether
    /// every block goes into the memo, as it does in a session of more than one copy, where a later argument may reach a block by a
    /// path that holds no count of it, the heap <paramref name="heap"/> of a crossing, null for a <c>copy</c> at a call that is no
    /// crossing, and the two words of the list of the open sessions of the activation that runs it. Such a session ends at its last
    /// copy, or, where the code leaves the region before it, at the region's end (<see cref="LetGo"/>), and a session of more than one
    /// copy is listed among the running activation's open ones, which a crash between two of its copies ends (the runtime's
    /// <c>CopyOpen</c>; U19). A session of more than one copy is begun in a region, whose end ends it, but where <paramref name="noExit"/>
    /// says that nothing leaves between its copies: a call that every statement, expression body, field default and constructor's call
    /// opens a region for, and a helper, which opens none, whose copies follow one another.
    /// </summary>
    private string CopySession(int copies, string? heap, bool noExit = false)
    {
        var session = fn.Alloca("[11 x i64]", "session", "zeroinitializer");
        fn.Emit($"store [11 x i64] [i64 0, i64 0, i64 0, i64 0, i64 0, i64 0, i64 {Number(copies)}, i64 {(copies > 1 ? 1 : 0)}, i64 0, i64 0, i64 0], ptr {session}");
        if (heap is not null)
        {
            fn.Emit($"store ptr {heap}, ptr {fn.Value($"getelementptr [11 x i64], ptr {session}, i32 0, i32 8")}");
        }

        if (copies > 1)
        {
            fn.Emit($"call void {RuntimeFunction("CopyOpen")}(ptr {session})");
        }

        if (copies > 1 && !noExit)
        {
            if (regions.Count == 0)
            {
                throw new InvalidOperationException("a call of more than one copy outside a region, which no exit before its last copy would end (U12)");
            }

            if (!regionSessions.TryGetValue(regions[^1], out var begun))
            {
                regionSessions[regions[^1]] = begun = [];
            }

            begun.Add(session);
        }

        return session;
    }

    /// <summary> U12: at a region's end, or a jump out of it, the sessions begun in it ended where their calls' code did not reach
    /// their last copy, a case propagated out of a later argument among them, before the region lets go of the copies, so that their
    /// <c>weak</c> references are pointed as a whole call's are and the memo's counts let go of (the runtime's <c>CopyAbort</c>); then
    /// the copies of a message that its callee borrows and had not read yet (<see cref="Late"/>) let go of, as the temporaries of the
    /// region they would have been. The copies of a call that is no message are temporaries of the region from their copy to their
    /// read (<see cref="CopiedLate"/>), which the region lets go of after this, with its other temporaries, the last made first, a
    /// copy a slot takes among them, as every value a slot took from an argument before the one that left (<see cref="Taken"/>; issue
    /// K569). A copy a slot of a message takes is not held here: a message with an argument that can wait after one that crosses is
    /// built in a heap of its own, which the region frees after this with the copies in it (<see cref="EndHeaps"/>), and one with an
    /// argument that can raise with no call in it after one that crosses copies its crossing arguments after its last, so that no copy
    /// is made before the raise (<see cref="Arguments"/>; section 6).
    /// </summary>
    private void EndSessions(List<(string Value, KurzType Type)> temporaries)
    {
        if (regionSessions.TryGetValue(temporaries, out var begun))
        {
            foreach (var session in begun)
            {
                fn.Emit($"call void {RuntimeFunction("CopyAbort")}(ptr {session})");
                foreach (var (slot, type, _) in lateCopies.GetValueOrDefault(LateKey(session), []).Where(l => l.Held))
                {
                    Release(fn.Value($"load {Ir(type)}, ptr {slot}"), type);
                }
            }
        }
    }

    /// <summary>
    /// U12: the copies of the session <paramref name="session"/> read once the call's last copy ended it (<see cref="Late"/>), each by
    /// <paramref name="read"/> with its place among the copies the session listed, and the list let go of.
    /// </summary>
    private void ReadLate(string? session, Action<int, string> read)
    {
        if (session is not null && lateCopies.Remove(LateKey(session), out var listed))
        {
            for (var i = 0; i < listed.Count; i++)
            {
                if (standIns.Remove((fn, listed[i].Slot)))
                {
                    Take(listed[i].Slot); // the copy is read, and the call holds it
                }

                read(i, fn.Value($"load {Ir(listed[i].Type)}, ptr {listed[i].Slot}"));
            }
        }
    }

    /// <summary>U12: the key of the session <paramref name="session"/> of the function being emitted among the listed copies (<see cref="Late"/>).</summary>
    private (IrFunction Function, string Session) LateKey(string session) => (fn, session);

    /// <summary>
    /// The run of a copy in the session <c>%a3</c>, which it names to the runtime first (<c>CopyUse</c>), since another call's session
    /// may have run since its last: the function of the value's type copies the value at <c>%a1</c> into <c>%a0</c>, then each block the
    /// work list holds is filled by its function, the last put on it first, until the list is empty, then each copy of a map whose keys
    /// reach a class instance is placed again by its function (<c>CopyAfter</c>, <see cref="FillMap"/>), and the runtime's
    /// <c>CopyLeft</c> counts the copy made, the session's last pointing each <c>weak</c> reference of its copies and emptying the memo.
    /// </summary>
    private string CopyRun() => Helper("copy.run", "void", ["ptr", "ptr", "ptr", "ptr"], () =>
    {
        fn.Emit($"call void {RuntimeFunction("CopyUse")}(ptr %a3)");
        fn.Emit("call void %a2(ptr %a0, ptr %a1)");
        var next = fn.Label("next");
        var fill = fn.Label("fill");
        var done = fn.Label("done");
        fn.Block(next);
        var entry = fn.Value($"call ptr {RuntimeFunction("CopyNext")}()");
        fn.CondBranch(fn.Value($"icmp eq ptr {entry}, null"), done, fill);
        fn.Block(fill);
        var source = fn.Value($"load ptr, ptr {entry}");
        var copy = fn.Value($"load ptr, ptr {fn.Value($"getelementptr i8, ptr {entry}, i64 8")}");
        var filler = fn.Value($"load ptr, ptr {fn.Value($"getelementptr i8, ptr {entry}, i64 16")}");
        fn.Emit($"call void {filler}(ptr {copy}, ptr {source})");
        fn.Branch(next);
        fn.Block(done);
        var place = fn.Label("place");
        var placed = fn.Label("placed");
        var waiting = fn.Value($"call ptr {RuntimeFunction("CopyAfterNext")}()");
        fn.CondBranch(fn.Value($"icmp eq ptr {waiting}, null"), placed, place);
        fn.Block(place);
        var map = fn.Value($"load ptr, ptr {waiting}");
        var placer = fn.Value($"load ptr, ptr {fn.Value($"getelementptr i8, ptr {waiting}, i64 8")}");
        fn.Emit($"call void {placer}(ptr {map})");
        fn.Branch(done);
        fn.Block(placed);
        fn.Emit($"call void {RuntimeFunction("CopyLeft")}(ptr %a3)");
        fn.Return(null);
    });

    /// <summary>
    /// U12: the function the runtime calls at a session's end with a block's address and, for a <c>weak</c> reference of a class with
    /// derived classes, its table: the count the memo held of a block of the type let go of, an instance's by its own class's release,
    /// or the weak count the session held of a <c>weak</c> reference's target.
    /// </summary>
    private string CopyLetGo(KurzType type) => Helper($"copy.let.go.{Lower.Mangle(type)}", "void", ["ptr", "ptr"], () =>
    {
        switch (type)
        {
            case ClassType c:
                fn.Emit($"call void {ReleaseInstance(c.Symbol)}(ptr %a0)");
                break;
            case WeakRefType w when Layout.Fat(w.Target.Symbol):
                fn.Emit($"call void {ReleaseWeakThroughTable()}(%kz.obj {Pair("%a0", "%a1")})");
                break;
            case WeakRefType w:
                fn.Emit($"call void {ReleaseWeak(w.Target.Symbol)}(ptr %a0)");
                break;
            default:
                Release("%a0", type);
                break;
        }

        fn.Return(null);
    });

    /// <summary>The function that copies a value of the type from the slot <c>%a1</c> into the slot <c>%a0</c> (<see cref="CopyAt"/>).</summary>
    private string CopyInto(KurzType type) => Helper($"copy.into.{Lower.Mangle(type)}{ForKept}", "void", ["ptr", "ptr"], () =>
    {
        CopyAt("%a0", "%a1", type);
        fn.Return(null);
    });

    /// <summary>
    /// The value of the type in the slot <paramref name="from"/> copied into the slot <paramref name="into"/>, which may be the same
    /// slot: a value that holds no block as it is; one that holds a block but reaches no instance copied in a crossing's session,
    /// else with one more count; an instance as its copy, a <c>weak</c> reference kept for the copy's end, a string, a list, a map or a
    /// block as its copy, and a plain <c>data</c> value and a union part by part.
    /// </summary>
    private void CopyAt(string into, string from, KurzType type)
    {
        if (!Counted(type))
        {
            fn.Emit($"store {Ir(type)} {fn.Value($"load {Ir(type)}, ptr {from}")}, ptr {into}");
            return;
        }

        if (ReachesInstance(type))
        {
            CopyParts(into, from, type);
            return;
        }

        var whole = fn.Label("whole");
        var shared = fn.Label("shared");
        var done = fn.Label("copied");
        fn.CondBranch(fn.Value($"call i1 {RuntimeFunction("CopyWhole")}()"), whole, shared);
        fn.Block(whole);
        CopyParts(into, from, type);
        fn.Branch(done);
        fn.Block(shared);
        var value = fn.Value($"load {Ir(type)}, ptr {from}");
        Retain(value, type);
        fn.Emit($"store {Ir(type)} {value}, ptr {into}");
        fn.Branch(done);
        fn.Block(done);
    }

    /// <summary>The value of a counted type in the slot <paramref name="from"/> copied into the slot <paramref name="into"/> as <see cref="CopyAt"/> copies it, block by block.</summary>
    private void CopyParts(string into, string from, KurzType type)
    {
        switch (type)
        {
            case ClassType c when !Layout.Fat(c.Symbol):
                fn.Emit($"store ptr {fn.Value($"call ptr {CopyClass(c.Symbol)}(ptr {fn.Value($"load ptr, ptr {from}")})")}, ptr {into}");
                return;
            case ClassType c:
                copiedThroughTable.Add(c.Symbol);
                CopyThroughTable(into, from);
                return;
            case WeakRefType weak:
                {
                    var value = fn.Value($"load {Ir(type)}, ptr {from}");
                    fn.Emit($"store {Ir(type)} {value}, ptr {into}");
                    var address = Address(value, weak.Target.Symbol);
                    var kept = fn.Label("weak");
                    var done = fn.Label("weak.done");
                    fn.CondBranch(fn.Value($"icmp eq ptr {address}, null"), done, kept);
                    fn.Block(kept);
                    fn.Emit($"call void {RuntimeFunction("CopyWeak")}(ptr {into}, ptr {address}, i1 {(Layout.Fat(weak.Target.Symbol) ? "true" : "false")}, ptr {CopyLetGo(weak)})");
                    fn.Block(done);
                    return;
                }

            case ListType list:
                CopyBlockAt(into, from, CopyList(list));
                return;
            case TextBuilderType:
                CopyAt(into, from, BuilderBytes); // X15: a builder crosses as `Bytes` does, a copy of its block (M3)
                return;
            case MapType map:
                CopyBlockAt(into, from, CopyMap(map));
                return;
            case DataType d when layout.IsBlock(d):
                fn.Emit($"store ptr {fn.Value($"call ptr {CopyDataBlock(Family(d))}(ptr {fn.Value($"load ptr, ptr {from}")})")}, ptr {into}");
                return;
            case DataType d:
                {
                    var fields = Layout.Fields(d);
                    for (var i = 0; i < fields.Count; i++)
                    {
                        CopyAt(PartAt(d, into, i), PartAt(d, from, i), fields[i]);
                    }

                    return;
                }

            case UnionType u when layout.Niche(u) is not null:
                {
                    var value = fn.Value($"load {Ir(type)}, ptr {from}");
                    var done = fn.Label("case.done");
                    ByCase(Tag(value, u), u, u.Cases, c =>
                    {
                        if (c is NullType)
                        {
                            fn.Emit($"store {Ir(type)} {value}, ptr {into}");
                        }
                        else
                        {
                            CopyAt(into, from, c); // a union with a niche is laid out as its one case that holds a value
                        }

                        fn.Branch(done);
                    });
                    fn.Block(done);
                    return;
                }

            case UnionType u:
                {
                    var value = fn.Value($"load {Ir(type)}, ptr {from}");
                    fn.Emit($"store {Ir(type)} {value}, ptr {into}");
                    var done = fn.Label("case.done");
                    ByCase(Tag(value, u), u, u.Cases, c =>
                    {
                        if (c is not (VoidType or NullType) && Counted(c))
                        {
                            CopyAt(PartAt(u, into, 1), PartAt(u, from, 1), c);
                        }

                        fn.Branch(done);
                    });
                    fn.Block(done);
                    return;
                }

            case PrimitiveType { Kind: Primitive.String }:
                fn.Emit($"store %kz.str {fn.Value($"call %kz.str {CopyString()}(%kz.str {fn.Value($"load %kz.str, ptr {from}")})")}, ptr {into}");
                return;
            case FunctionType:
                {
                    // U47: a function value that a parameter of an actor's method holds, which the block of an `attempt` takes: the one function
                    // value that reaches a copy here, since the checker refuses every other inside what crosses or what a `copy` reaches (U12,
                    // `CrossingOf`), and one given as the argument crosses with its lambda's environment (`CrossingEnvironment`). Its lambda
                    // crossed, so that the function that lets go of its environment copies it too (`Enclosed`); one with no environment is its own copy
                    var held = fn.Value($"load {Ir(type)}, ptr {from}");
                    var environment = fn.Value($"extractvalue %kz.fn {held}, 1");
                    var empty = fn.Label("empty");
                    var some = fn.Label("environment");
                    var copied = fn.Label("copied");
                    fn.CondBranch(fn.Value($"icmp eq ptr {environment}, null"), empty, some);
                    fn.Block(empty);
                    fn.Emit($"store {Ir(type)} {held}, ptr {into}");
                    fn.Branch(copied);
                    fn.Block(some);
                    var pair = fn.Alloca("[2 x ptr]", "pair");
                    fn.Emit($"store ptr {into}, ptr {pair}");
                    fn.Emit($"store ptr {from}, ptr {fn.Value($"getelementptr ptr, ptr {pair}, i64 1")}");
                    fn.Emit($"call void {fn.Value($"load ptr, ptr {fn.Value($"getelementptr i8, ptr {environment}, i64 8")}")}(ptr {pair}, i32 {Number(CopiedOn)})");
                    fn.Branch(copied);
                    fn.Block(copied);
                    return;
                }

            case HandleType:
                fn.Emit($"store ptr {fn.Value($"call ptr {CopyHandle(type)}(ptr {fn.Value($"load ptr, ptr {from}")})")}, ptr {into}");
                return;
            case HasherType or CommandType or ChildProcessType:
                {
                    // a hasher, a command or a child process reaches it in no program the checker reads clean: the checker refuses each
                    // where it crosses, after `move` as with no word, and a value of a type parameter on its function's text, which a copy
                    // of the function can make one of them (`not supported`, `SharedByCount` in `CrossingErrors`), since this
                    // arm would give the receiver a count of a block of the sender's heap, which the sender's restart or end frees
                    var value = fn.Value($"load {Ir(type)}, ptr {from}");
                    Retain(value, type);
                    fn.Emit($"store {Ir(type)} {value}, ptr {into}");
                    return;
                }

            default:
                throw new InvalidOperationException($"a copy of {Types.A(type)}, which no word makes cross and the checker refuses (U12)");
        }
    }

    /// <summary>
    /// the copy of a string in a block of its own of the heap the allocation entry serves, by the runtime's <c>CopyBytes</c>; a literal,
    /// which holds no block, as it is. The copy a <c>static</c> field keeps is a literal to every reader (K20).
    /// </summary>
    private string CopyString() => Helper($"copy.string{ForKept}", "%kz.str", ["%kz.str"], () =>
    {
        var count = fn.Value("extractvalue %kz.str %a0, 1");
        var held = fn.Label("held");
        var literal = fn.Label("literal");
        fn.CondBranch(fn.Value($"icmp slt i64 {count}, 0"), held, literal); // the mark: a block
        fn.Block(literal);
        fn.Return("%kz.str %a0");
        fn.Block(held);
        var length = fn.Value($"and i64 {count}, 9223372036854775807");
        var bytes = fn.Value($"call ptr {RuntimeFunction("CopyBytes")}(ptr {fn.Value("extractvalue %kz.str %a0, 0")}, i64 {length})");
        var copy = fn.Value($"insertvalue %kz.str %a0, ptr {bytes}, 0");
        fn.Return($"%kz.str {(keeping ? fn.Value($"insertvalue %kz.str {copy}, i64 {length}, 1") : copy)}");
    });

    /// <summary>
    /// U12: the function that copies a function value whose lambda captures values of the types <paramref name="captures"/> from the
    /// slot <c>%a1</c> into the slot <c>%a0</c>, a value of its own: a new environment, held by one value, with the function that lets go
    /// of it, each value it captured copied as <see cref="CopyAt"/> copies it; a lambda that captures nothing has no environment to copy.
    /// The captures at <paramref name="moved"/>, which a statement of a <c>parallel</c> block takes with <c>move</c>, are held once more
    /// as they are, for the block to walk (<see cref="TakeMoved"/>; Z5).
    /// </summary>
    private string CopyEnvironmentInto(List<KurzType> captures, IReadOnlyCollection<int>? moved = null) => Helper($"copy.into.env{string.Concat(captures.Select(t => "." + Lower.Mangle(t)))}{(moved is { Count: > 0 } ? ".moved." + string.Join(".", moved) : "")}", "void", ["ptr", "ptr"], () =>
    {
        var value = fn.Value("load %kz.fn, ptr %a1");
        var environment = fn.Value($"extractvalue %kz.fn {value}, 1");
        var none = fn.Label("none");
        var some = fn.Label("environment");
        fn.CondBranch(fn.Value($"icmp eq ptr {environment}, null"), none, some);
        fn.Block(none);
        fn.Emit($"store %kz.fn {value}, ptr %a0");
        fn.Return(null);
        fn.Block(some);
        var shape = $"{{ i64, ptr{string.Concat(captures.Select(t => ", " + Ir(t)))} }}";
        var copy = Allocate(shape);
        fn.Emit($"store i64 1, ptr {copy}");
        fn.Emit($"store ptr {fn.Value($"load ptr, ptr {fn.Value($"getelementptr {shape}, ptr {environment}, i32 0, i32 1")}")}, ptr {fn.Value($"getelementptr {shape}, ptr {copy}, i32 0, i32 1")}");
        for (var i = 0; i < captures.Count; i++)
        {
            if (moved?.Contains(i) == true)
            {
                var held = fn.Value($"load {Ir(captures[i])}, ptr {Capture(shape, environment, i)}");
                Retain(held, captures[i]);
                fn.Emit($"store {Ir(captures[i])} {held}, ptr {Capture(shape, copy, i)}");
                continue;
            }

            CopyAt(Capture(shape, copy, i), Capture(shape, environment, i), captures[i]);
        }

        fn.Emit($"store %kz.fn {fn.Value($"insertvalue %kz.fn {value}, ptr {copy}, 1")}, ptr %a0");
        fn.Return(null);
    });

    /// <summary>
    /// Z5: the function that walks the value of the type in the slot <c>%a0</c>, which a statement of a <c>parallel</c> block takes with
    /// <c>move</c>, before the statement starts (<see cref="AdoptAt"/>); <c>%a1</c> is the same slot, as <see cref="CopyRun"/> passes it.
    /// </summary>
    private string AdoptInto(KurzType type) => Helper($"adopt.into.{Lower.Mangle(type)}", "void", ["ptr", "ptr"], () =>
    {
        AdoptAt("%a0", type);
        fn.Return(null);
    });

    /// <summary> Z5 with U12: the walk at the start of a statement that takes the value in the slot with <c>move</c> (section 6): a block that one count holds, an instance whose
    /// strong count is one, its weak count too where its block holds one, a list or a string whose count is one, stays where it is, and the walk goes on into its fields or items
    /// on the work list (<see cref="AdoptFillClass"/>, <see cref="AdoptFillList"/>); a constant list and a literal stay as they are; a block that another value also holds is
    /// copied into the statement's heap in the walk's session and the slot's count of it let go of, so that no count the statement changes is a count another thread reads. An
    /// instance of a class with derived classes, a map, a <c>data</c> block and a <c>weak</c> reference are copied whole, the copy of a <c>weak</c> reference pointing at the
    /// copy of its target, null where the moved value does not hold its target (Z5); so is a handle, which is a handle of the statement's own then (<see cref="CopyHandle"/>);
    /// the other counted values the default branch would copy whole, a function value and an interface's value, reach no moved value, since the checker says <c>not supported</c>
    /// to a statement that takes one (Z5, U12).
    /// </summary>
    private void AdoptAt(string slot, KurzType type)
    {
        if (!Counted(type))
        {
            return;
        }

        switch (type)
        {
            case ClassType c when !Layout.Fat(c.Symbol):
                {
                    var p = fn.Value($"load ptr, ptr {slot}");
                    var alone = fn.Value($"icmp eq i64 {fn.Value($"load i64, ptr {p}")}, 1");
                    if (layout.CountsWeak(c.Symbol))
                    {
                        var weak = fn.Value($"icmp eq i64 {fn.Value($"load i64, ptr {WeakCount(c.Symbol, p)}")}, 1");
                        alone = fn.Value($"and i1 {alone}, {weak}");
                    }

                    AdoptOrCopy(slot, type, alone, () => fn.Emit($"call void {RuntimeFunction("CopyPush")}(ptr {p}, ptr {p}, ptr {AdoptFillClass(c.Symbol)})"));
                    return;
                }

            case ListType list:
                {
                    var p = fn.Value($"load ptr, ptr {slot}");
                    var some = fn.Label("adopt.list");
                    var done = fn.Label("adopt.list.done");
                    fn.CondBranch(fn.Value($"icmp eq ptr {p}, null"), done, some);
                    fn.Block(some);
                    var count = fn.Value($"load i64, ptr {p}");
                    var counted = fn.Label("adopt.counted");
                    fn.CondBranch(fn.Value($"icmp slt i64 {count}, 0"), done, counted); // a constant, held for ever, whose count never changes
                    fn.Block(counted);
                    AdoptOrCopy(slot, type, fn.Value($"icmp eq i64 {count}, 1"), () =>
                    {
                        if (Counted(list.Element))
                        {
                            fn.Emit($"call void {RuntimeFunction("CopyPush")}(ptr {p}, ptr {p}, ptr {AdoptFillList(list)})");
                        }
                    });
                    fn.Branch(done);
                    fn.Block(done);
                    return;
                }

            case TextBuilderType:
                AdoptAt(slot, BuilderBytes); // X15: a builder is taken as `Bytes` is
                return;
            case PrimitiveType { Kind: Primitive.String }:
                {
                    var value = fn.Value($"load %kz.str, ptr {slot}");
                    var held = fn.Label("adopt.string");
                    var done = fn.Label("adopt.string.done");
                    fn.CondBranch(fn.Value($"icmp slt i64 {fn.Value($"extractvalue %kz.str {value}, 1")}, 0"), held, done); // the mark: a block
                    fn.Block(held);
                    var bytes = fn.Value($"extractvalue %kz.str {value}, 0");
                    AdoptOrCopy(slot, type, fn.Value($"icmp eq i64 {fn.Value($"load i64, ptr {fn.Value($"getelementptr i8, ptr {bytes}, i64 -16")}")}, 1"), () => { });
                    fn.Branch(done);
                    fn.Block(done);
                    return;
                }

            case DataType d when !layout.IsBlock(d):
                {
                    var fields = Layout.Fields(d);
                    for (var i = 0; i < fields.Count; i++)
                    {
                        AdoptAt(PartAt(d, slot, i), fields[i]);
                    }

                    return;
                }

            case UnionType u when layout.Niche(u) is not null:
                {
                    var value = fn.Value($"load {Ir(type)}, ptr {slot}");
                    var done = fn.Label("adopt.case.done");
                    ByCase(Tag(value, u), u, u.Cases, c =>
                    {
                        if (c is not NullType)
                        {
                            AdoptAt(slot, c); // a union with a niche is laid out as its one case that holds a value
                        }

                        fn.Branch(done);
                    });
                    fn.Block(done);
                    return;
                }

            case UnionType u:
                {
                    var value = fn.Value($"load {Ir(type)}, ptr {slot}");
                    var done = fn.Label("adopt.case.done");
                    ByCase(Tag(value, u), u, u.Cases, c =>
                    {
                        if (c is not (VoidType or NullType) && Counted(c))
                        {
                            AdoptAt(PartAt(u, slot, 1), c);
                        }

                        fn.Branch(done);
                    });
                    fn.Block(done);
                    return;
                }

            default:
                CopyWholeAt(slot, type);
                return;
        }
    }

    /// <summary>
    /// Z5: where <paramref name="alone"/> holds, the block one count holds stays, and <paramref name="adopt"/> walks on into it; else the
    /// value in the slot is copied whole (<see cref="CopyWholeAt"/>).
    /// </summary>
    private void AdoptOrCopy(string slot, KurzType type, string alone, Action adopt)
    {
        var stays = fn.Label("adopt.stays");
        var copies = fn.Label("adopt.copies");
        var done = fn.Label("adopt.done");
        fn.CondBranch(alone, stays, copies);
        fn.Block(stays);
        adopt();
        fn.Branch(done);
        fn.Block(copies);
        CopyWholeAt(slot, type);
        fn.Branch(done);
        fn.Block(done);
    }

    /// <summary>
    /// Z5: the value in the slot copied into the walk's heap in its session, in its place (<see cref="CopyAt"/>), and the count the slot
    /// held of what it was let go of; the session's memo holds each block it copied until the session ends, so that no fill reads a freed one.
    /// </summary>
    private void CopyWholeAt(string slot, KurzType type)
    {
        var old = fn.Value($"load {Ir(type)}, ptr {slot}");
        CopyAt(slot, slot, type);
        Release(old, type);
    }

    /// <summary>Z5: the walk of the fields of the instance <c>%a0</c> of the class that stays where it is (<see cref="AdoptAt"/>), in their order.</summary>
    private string AdoptFillClass(ClassSymbol symbol) => Helper($"adopt.fill.class.{Lower.Mangle(new ClassType(symbol))}", "void", ["ptr", "ptr"], () =>
    {
        for (var i = 0; i < symbol.Fields.Count; i++)
        {
            AdoptAt(InstanceFieldPointer(symbol, "%a0", i), symbol.Fields[i].Type);
        }

        fn.Return(null);
    });

    /// <summary>Z5: the walk of the items of the list's block <c>%a0</c> that stays where it is (<see cref="AdoptAt"/>), in their order.</summary>
    private string AdoptFillList(ListType type) => Helper($"adopt.fill.list.{Lower.Mangle(type)}", "void", ["ptr", "ptr"], () =>
    {
        var count = fn.Value($"sext i32 {fn.Value($"load i32, ptr {fn.Value("getelementptr i8, ptr %a0, i64 8")}")} to i64");
        var items = fn.Value("getelementptr i8, ptr %a0, i64 16");
        var index = fn.Alloca("i64", "item");
        fn.Emit($"store i64 0, ptr {index}");
        var check = fn.Label("item.check");
        var body = fn.Label("item");
        var done = fn.Label("items.done");
        fn.Block(check);
        var i = fn.Value($"load i64, ptr {index}");
        fn.CondBranch(fn.Value($"icmp slt i64 {i}, {count}"), body, done);
        fn.Block(body);
        AdoptAt(fn.Value($"getelementptr {Ir(type.Element)}, ptr {items}, i64 {i}"), type.Element);
        fn.Emit($"store i64 {fn.Value($"add i64 {i}, 1")}, ptr {index}");
        fn.Branch(check);
        fn.Block(done);
        fn.Return(null);
    });

    /// <summary>The address of part <paramref name="index"/> of a value of the type in the slot: a plain <c>data</c> value's field, a union's room at 1.</summary>
    private string PartAt(KurzType type, string slot, int index) =>
        fn.Value($"getelementptr {Ir(type)}, ptr {slot}, i32 0, i32 {Number(index)}");

    /// <summary>A list or a map in the slot <paramref name="from"/> copied by <paramref name="copy"/> into <paramref name="into"/>; the null of an empty one stays null.</summary>
    private void CopyBlockAt(string into, string from, string copy)
    {
        var block = fn.Value($"load ptr, ptr {from}");
        var made = fn.Alloca("ptr", "copied");
        fn.Emit($"store ptr null, ptr {made}");
        var some = fn.Label("block");
        var done = fn.Label("block.done");
        fn.CondBranch(fn.Value($"icmp eq ptr {block}, null"), done, some);
        fn.Block(some);
        fn.Emit($"store ptr {fn.Value($"call ptr {copy}(ptr {block})")}, ptr {made}");
        fn.Block(done);
        fn.Emit($"store ptr {fn.Value($"load ptr, ptr {made}")}, ptr {into}");
    }

    /// <summary>
    /// K6 with U12: the instance of a pair of an address and a table, of a class with derived classes, copied by the copy slot of its
    /// table, the pair of the copy and the same table stored into the slot <paramref name="into"/>.
    /// </summary>
    private void CopyThroughTable(string into, string from)
    {
        layout.Pair();
        var pair = fn.Value($"load %kz.obj, ptr {from}");
        var table = fn.Value($"extractvalue %kz.obj {pair}, 1");
        var copy = fn.Value($"load ptr, ptr {fn.Value($"getelementptr ptr, ptr {table}, i64 {Number(CopySlot)}")}");
        var made = fn.Value($"call ptr {copy}(ptr {fn.Value($"extractvalue %kz.obj {pair}, 0")})");
        fn.Emit($"store %kz.obj {Pair(made, table)}, ptr {into}");
    }

    /// <summary>
    /// In a copy helper over the block <c>%a0</c> of the type, held more than once where <paramref name="shared"/> holds, and in a session
    /// where every block goes into the memo: such a block that the session's copies already copied gives that copy, one count more by
    /// <paramref name="retain"/>; else <paramref name="make"/> makes the new block, which such a block leaves in the memo, with the
    /// function that lets go of the memo's count of the block (<see cref="CopyLetGo"/>), and which goes on the work list with
    /// <paramref name="fill"/>.
    /// </summary>
    private void Memo(KurzType type, string shared, Action<string> retain, Func<string> make, string fill)
    {
        shared = fn.Value($"or i1 {shared}, {fn.Value($"call i1 {RuntimeFunction("CopyEvery")}()")}");
        var look = fn.Label("memo");
        var fresh = fn.Label("fresh");
        fn.CondBranch(shared, look, fresh);
        fn.Block(look);
        var hit = fn.Value($"call ptr {RuntimeFunction("CopyFind")}(ptr %a0)");
        var found = fn.Label("found");
        fn.CondBranch(fn.Value($"icmp eq ptr {hit}, null"), fresh, found);
        fn.Block(found);
        retain(hit);
        fn.Return($"ptr {hit}");
        fn.Block(fresh);
        var copy = make();
        var keep = fn.Label("keep");
        var push = fn.Label("push");
        fn.CondBranch(shared, keep, push);
        fn.Block(keep);
        fn.Emit($"call void {RuntimeFunction("CopyKeep")}(ptr %a0, ptr {copy}, ptr {CopyLetGo(type)})");
        fn.Block(push);
        fn.Emit($"call void {RuntimeFunction("CopyPush")}(ptr %a0, ptr {copy}, ptr {fill})");
        fn.Return($"ptr {copy}");
    }

    /// <summary> U12, S5: the handle that crosses for the one at <c>%a0</c>, a file, a listener, a stream or a half of one, which crosses with
    /// <c>move</c> alone: a new handle of the heap it crosses into, by the runtime's <c>HandleMoved</c>, which takes the descriptor and the
    /// bytes its buffer holds and leaves the old one closed, so that one heap closes the descriptor; one that more than one value of the
    /// session's copies holds through the memo, as <see cref="Memo"/> copies a block, with no field to fill.
    /// </summary>
    private string CopyHandle(KurzType type) => Helper("copy.File", "ptr", ["ptr"], () =>
    {
        var shared = fn.Value($"or i1 {fn.Value($"icmp sgt i64 {fn.Value("load i64, ptr %a0")}, 1")}, {fn.Value($"call i1 {RuntimeFunction("CopyEvery")}()")}");
        var look = fn.Label("memo");
        var fresh = fn.Label("fresh");
        fn.CondBranch(shared, look, fresh);
        fn.Block(look);
        var hit = fn.Value($"call ptr {RuntimeFunction("CopyFind")}(ptr %a0)");
        var found = fn.Label("found");
        fn.CondBranch(fn.Value($"icmp eq ptr {hit}, null"), fresh, found);
        fn.Block(found);
        fn.Emit($"call void {RetainHandle()}(ptr {hit})");
        fn.Return($"ptr {hit}");
        fn.Block(fresh);
        var moved = fn.Value($"call ptr {RuntimeFunction("HandleMoved")}(ptr %a0)");
        var keep = fn.Label("keep");
        var done = fn.Label("moved");
        fn.CondBranch(shared, keep, done);
        fn.Block(keep);
        fn.Emit($"call void {RuntimeFunction("CopyKeep")}(ptr %a0, ptr {moved}, ptr {CopyLetGo(type)})");
        fn.Branch(done);
        fn.Block(done);
        fn.Return($"ptr {moved}");
    });

    /// <summary>
    /// K1 with U12: the copy of an instance of the class, each count its block holds at one, its fields filled from the work list; an instance held more
    /// than once, by its strong or its weak count, through the memo (<see cref="Memo"/>). A class with derived classes reaches it through
    /// the copy slot of its table (<see cref="CopyThroughTable"/>).
    /// </summary>
    private string CopyClass(ClassSymbol symbol) => Helper($"copy.class.{symbol.Linked}", "ptr", ["ptr"], () =>
    {
        var block = layout.ClassBlock(symbol);
        var shared = fn.Value($"icmp sgt i64 {fn.Value("load i64, ptr %a0")}, 1");
        if (layout.CountsWeak(symbol))
        {
            var weak = fn.Value($"load i64, ptr {WeakCount(symbol, "%a0")}");
            shared = fn.Value($"or i1 {shared}, {fn.Value($"icmp sgt i64 {weak}, 1")}");
        }

        Memo(new ClassType(symbol), shared, hit => fn.Emit($"call void {RetainInstance()}(ptr {hit})"), () =>
        {
            var copy = Allocate(block);
            FirstCounts(symbol, copy);
            return copy;
        }, FillClass(symbol));
    });

    /// <summary>The fields of the copy <c>%a0</c> of an instance of the class filled from the instance <c>%a1</c>, in their order.</summary>
    private string FillClass(ClassSymbol symbol) => Helper($"fill.class.{symbol.Linked}", "void", ["ptr", "ptr"], () =>
    {
        for (var i = 0; i < symbol.Fields.Count; i++)
        {
            CopyAt(InstanceFieldPointer(symbol, "%a0", i), InstanceFieldPointer(symbol, "%a1", i), symbol.Fields[i].Type);
        }

        fn.Return(null);
    });

    /// <summary>
    /// M3 with U12: the copy of a list's block, held by one list, with room for its items alone, which the work list fills; a constant
    /// held for ever, the list a keyword's uses fill (J12) or a <c>static</c> field holds (K20), stays as it is, since no count of it
    /// changes and every write copies it first.
    /// </summary>
    private string CopyList(ListType type) => Helper($"copy.list.{Lower.Mangle(type)}{ForKept}", "ptr", ["ptr"], () =>
    {
        var count = fn.Value("load i64, ptr %a0");
        var constant = fn.Label("constant");
        var counted = fn.Label("counted");
        fn.CondBranch(fn.Value($"icmp slt i64 {count}, 0"), constant, counted);
        fn.Block(constant);
        fn.Return("ptr %a0");
        fn.Block(counted);
        var shared = fn.Value($"icmp sgt i64 {count}, 1");
        Memo(type, shared, hit => fn.Emit($"call void {StdFunction("ListRetain")}(ptr {hit})"), () =>
        {
            var count = fn.Value($"load i32, ptr {fn.Value("getelementptr i8, ptr %a0, i64 8")}");
            var size = fn.Value($"add i64 16, {fn.Value($"mul i64 {fn.Value($"sext i32 {count} to i64")}, {ItemSize(type.Element)}")}");
            var copy = fn.Value($"call ptr {RuntimeFunction("Allocate")}(i64 {size})");
            fn.Emit($"store i64 {FirstCount}, ptr {copy}");
            fn.Emit($"store i32 {count}, ptr {fn.Value($"getelementptr i8, ptr {copy}, i64 8")}");
            fn.Emit($"store i32 {count}, ptr {fn.Value($"getelementptr i8, ptr {copy}, i64 12")}");
            return copy;
        }, FillList(type));
    });

    /// <summary>The items of the copy <c>%a0</c> of a list's block filled from the block <c>%a1</c>, in their order.</summary>
    private string FillList(ListType type) => Helper($"fill.list.{Lower.Mangle(type)}{ForKept}", "void", ["ptr", "ptr"], () =>
    {
        var count = fn.Value($"sext i32 {fn.Value($"load i32, ptr {fn.Value("getelementptr i8, ptr %a1, i64 8")}")} to i64");
        var into = fn.Value("getelementptr i8, ptr %a0, i64 16");
        var from = fn.Value("getelementptr i8, ptr %a1, i64 16");
        var index = fn.Alloca("i64", "item");
        fn.Emit($"store i64 0, ptr {index}");
        var check = fn.Label("item.check");
        var body = fn.Label("item");
        var done = fn.Label("items.done");
        fn.Block(check);
        var i = fn.Value($"load i64, ptr {index}");
        fn.CondBranch(fn.Value($"icmp slt i64 {i}, {count}"), body, done);
        fn.Block(body);
        var element = Ir(type.Element);
        CopyAt(fn.Value($"getelementptr {element}, ptr {into}, i64 {i}"), fn.Value($"getelementptr {element}, ptr {from}, i64 {i}"), type.Element);
        fn.Emit($"store i64 {fn.Value($"add i64 {i}, 1")}, ptr {index}");
        fn.Branch(check);
        fn.Block(done);
        fn.Return(null);
    });

    /// <summary>
    /// M9 with U12: the copy of a map's block, its slots' bytes as they stand, with its source's hash and keys (<c>MapCopy</c>), which the
    /// work list fills, each key and each value copied in its place, and which the run places again where its keys reach a class instance
    /// (<see cref="FillMap"/>); a constant held for ever, the map a <c>static</c> field holds (K20), stays as it is, as a list's does.
    /// </summary>
    private string CopyMap(MapType type) => Helper($"copy.map.{Lower.Mangle(type)}{ForKept}", "ptr", ["ptr"], () =>
    {
        var count = fn.Value("load i64, ptr %a0");
        if (KeptTypes.Count > 0)
        {
            var constant = fn.Label("constant");
            var counted = fn.Label("counted");
            fn.CondBranch(fn.Value($"icmp slt i64 {count}, 0"), constant, counted);
            fn.Block(constant);
            fn.Return("ptr %a0");
            fn.Block(counted);
        }

        var shared = fn.Value($"icmp sgt i64 {count}, 1");
        Memo(type, shared, hit => fn.Emit($"call void {StdFunction("MapRetain")}(ptr {hit})"), () =>
        {
            var asked = fn.Alloca("i64", "asked");
            fn.Emit($"store i64 0, ptr {asked}");
            fn.Emit($"call void {StdFunction("MapRetain")}(ptr %a0)");
            var copy = fn.Value($"call ptr {StdFunction("MapCopy")}(ptr %a0, i64 {EntrySize(type)}, ptr {asked})"); // which lowers the block's count again
            var failed = fn.Label("failed");
            var made = fn.Label("made");
            fn.CondBranch(fn.Value($"icmp eq ptr {copy}, null"), failed, made);
            fn.Block(failed);
            fn.Emit($"call void {RuntimeFunction("AllocationFailed")}(i64 {fn.Value($"load i64, ptr {asked}")})");
            fn.Unreachable();
            fn.Block(made);
            if (keeping)
            {
                fn.Emit($"store i64 {FirstCount}, ptr {copy}");
            }

            return copy;
        }, FillMap(type));
    });

    /// <summary> The entries of the copy <c>%a0</c> of a map's block, which holds the block's bytes: each key and each value copied in its
    /// slot. A key that reaches no class instance keeps the hash of its bytes, which its copy has too. The copy of a map whose keys reach one
    /// is placed again, each key under its copy's hash, by identity or by content as its class compares (K4, K5), by the helper a lookup past
    /// the bound rehashes with (<see cref="Rehash"/>), once the run's work list is empty, since a key's hash reads the fields of the instances
    /// it reaches, and a copy the memo gave can still wait there to be filled (the runtime's <c>CopyAfter</c>; section 6). The maps are placed
    /// before the session's last copy points the <c>weak</c> references of its copies (the runtime's <c>CopyLeft</c>), and no key the checker
    /// admits hashes a <c>weak</c> slot: a <c>weak T?</c> as a map's key, and a key type that reaches one through what <c>==</c> compares by
    /// content, a <c>data</c> value's field, an item or a case, is <c>weak-key</c> (R3; the checker's <c>KeyOf</c>), and a class with a
    /// <c>weak</c> field compares, and hashes, by identity (K4, <c>ComparesByIdentity</c>), by its copy's address, which the pointing does not
    /// change, and an <c>equal by</c> that names such a field is <c>equal-by-weak</c> (K8). No two keys are compared: two keys of the source
    /// are two of the copy, since a copy gives each block of its source one copy, and a key the checker admits reaches no <c>weak</c>
    /// reference through what it compares, the one thing a copy can set to null (those checks).
    /// </summary>
    private string FillMap(MapType type) => Helper($"fill.map.{Lower.Mangle(type)}{ForKept}", "void", ["ptr", "ptr"], () =>
    {
        var next = fn.Label("slot.next");
        var done = fn.Label("slots.done");
        EachSlot("%a0", EntryType(type), next, done, slot =>
        {
            var key = KeyAt(type, slot);
            CopyAt(key, key, type.Key);
            var value = ValueAt(type, slot);
            CopyAt(value, value, type.Value);
        });
        fn.Block(done);
        if (ReachesInstance(type.Key))
        {
            fn.Emit($"call void {RuntimeFunction("CopyAfter")}(ptr %a0, ptr {Rehash(type)})");
        }

        fn.Return(null);
    });

    /// <summary>
    /// D7 with U12: the copy of a block of the family, by the number of the type it holds, with one count, which the work list fills;
    /// a constant held for ever, the one value of a type without fields and a block that a list keywords fill or a <c>static</c> field
    /// holds, stays as it is (<see cref="HeldForEver"/>). An instance of a generic type that holds its own type is a family of its own (<c>Layout.Derived</c>).
    /// </summary>
    private string CopyDataBlock(DataType family) => Helper($"copy.block.{Lower.Mangle(family)}{ForKept}", "ptr", ["ptr"], () =>
    {
        var count = fn.Value("load i64, ptr %a0");
        if (HoldsConstants(family))
        {
            var constant = fn.Label("constant");
            var counted = fn.Label("counted");
            fn.CondBranch(fn.Value($"icmp slt i64 {count}, 0"), constant, counted);
            fn.Block(constant);
            fn.Return("ptr %a0");
            fn.Block(counted);
        }

        var shared = fn.Value($"or i1 {fn.Value($"icmp sgt i64 {count}, 1")}, {fn.Value($"call i1 {RuntimeFunction("CopyEvery")}()")}");
        var look = fn.Label("memo");
        var fresh = fn.Label("fresh");
        fn.CondBranch(shared, look, fresh);
        fn.Block(look);
        var hit = fn.Value($"call ptr {RuntimeFunction("CopyFind")}(ptr %a0)");
        var found = fn.Label("found");
        fn.CondBranch(fn.Value($"icmp eq ptr {hit}, null"), fresh, found);
        fn.Block(found);
        fn.Emit($"call void {RetainBlock(family)}(ptr {hit})");
        fn.Return($"ptr {hit}");
        fn.Block(fresh);
        ByNumber("%a0", family, held =>
        {
            var block = layout.Block(held);
            var copy = Allocate(block);
            fn.Emit($"store i64 {FirstCount}, ptr {copy}");
            fn.Emit($"store i32 {Number(layout.Number(held))}, ptr {fn.Value($"getelementptr {block}, ptr {copy}, i32 0, i32 1")}");
            var keep = fn.Label("keep");
            var push = fn.Label("push");
            fn.CondBranch(shared, keep, push);
            fn.Block(keep);
            fn.Emit($"call void {RuntimeFunction("CopyKeep")}(ptr %a0, ptr {copy}, ptr {CopyLetGo(family)})");
            fn.Block(push);
            fn.Emit($"call void {RuntimeFunction("CopyPush")}(ptr %a0, ptr {copy}, ptr {FillDataBlock(held)})");
            fn.Return($"ptr {copy}");
        });
    });

    /// <summary>The fields of the copy <c>%a0</c> of a block of the type filled from the block <c>%a1</c>, in their order.</summary>
    private string FillDataBlock(DataType held) => Helper($"fill.block.{Lower.Mangle(held)}{ForKept}", "void", ["ptr", "ptr"], () =>
    {
        var block = layout.Block(held);
        var types = Layout.Fields(held);
        for (var i = 0; i < types.Count; i++)
        {
            CopyAt(FieldPointer(block, "%a0", i), FieldPointer(block, "%a1", i), types[i]);
        }

        fn.Return(null);
    });
}
