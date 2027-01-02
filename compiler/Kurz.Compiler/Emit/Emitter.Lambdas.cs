using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using FunctionType = Kurz.Compiler.Semantics.FunctionType;

namespace Kurz.Compiler.Emit;

/// <summary> Lambdas and function values (F7, F11, F15; design record, section 4). A function value is the pair <c>%kz.fn</c> of
/// the address of its lambda's code and the address of its environment; a lambda is a function of the module whose first parameter
/// is that environment. A lambda that reads no variable has no environment, null, and allocates nothing. One that reads variables
/// allocates its environment where it is made: the count of the function values that hold it, 8 bytes, the address of the function
/// that lets go of it, then the values it read, each held once more, as an assignment holds them (M3, F15). The environment is
/// counted as a list's block is: a copy raises the count, the end of a holder lowers it, and the last holder's end lets go of the
/// values and frees it.
/// </summary>
public sealed partial class Emitter
{
    private readonly Queue<PendingLambda> lambdas = new();
    private int lambdaCount;

    /// <summary>
    /// A lambda made in the function being emitted, emitted after it: the file it is in, the type arguments of that function, its IR
    /// name, the IR type of its environment, none where it reads no variable, the variables it reads, in the order of the
    /// environment's fields, and the name a trace shows for that function.
    /// </summary>
    private sealed record PendingLambda(Unit Unit, LambdaExpression Lambda, IReadOnlyDictionary<TypeParameterSymbol, KurzType> Map, string Name, string? Environment, IReadOnlyList<VariableSymbol> Captures, string Display)
    {
        /// <summary>The sets of the function the lambda is made in, which a test there guarded it with (R18).</summary>
        public System.Collections.Immutable.ImmutableSortedSet<string> Features { get; init; } = NoFeatures;

        /// <summary>The program's statement the lambda is made in, or that reached the function it is made in, which a guarded side in its code carries (T40, R18, W1).</summary>
        public int Origin { get; init; }
    }

    /// <summary>
    /// The function value of a lambda where it is made: its code, and an environment of the values it reads (F15), a temporary of the region.
    /// <paramref name="attempted"/> is the block of an <c>attempt</c>, whose environment crosses into its child's heap (<see cref="TakenSites"/>).
    /// </summary>
    private string EmitLambda(LambdaExpression l, FunctionType type, bool attempted = false)
    {
        if (l.Parameters.Any(p => p.Mut))
        {
            throw Unsupported(l.Line, "a `mut` parameter of a lambda (M7)");
        }

        var again = SecondCopy; // Z15: the first copy of the statement of a `parallel` block the lambda stands in queued its function
        var key = again ? nestedKeys![nestedAt++] : $"{unit.Prefix}.{Lower.InName(display)}.lambda.{Number(l.Line)}.{Number(++lambdaCount)}";
        var name = $"@\"{key}\"";
        var info = Model.LambdaOf(l);
        var captures = info.Captures;
        if (!again)
        {
            nestedKeys?.Add(key);
        }

        if (captures.Count == 0)
        {
            Queue(null);
            return $"{{ ptr {name}, ptr null }}";
        }

        var types = captures.Select(v => Sub(v.Type)).ToList();
        if (!attempted)
        {
            Site(l.Line, "capture", $"{string.Join(", ", captures.Select(v => $"`{v.Name}`").Order(StringComparer.Ordinal))}: held in the lambda's own block");
        }
        var (made, environment) = Enclosed(key, name, captures, types, l.Line, declared: again, listed: Checker.CapturesFunction(types), crosses: Model.Crosses(l));
        Queue(environment);
        return Temp(made, type);

        void Queue(string? environment)
        {
            if (!again)
            {
                lambdas.Enqueue(new PendingLambda(unit, l, map, name, environment, captures, display) { Features = features, Origin = origin });
            }
        }
    }

    /// <summary> F15: the function value of the code <paramref name="name"/> with an environment of the values of <paramref
    /// name="captures"/>, of the types <paramref name="types"/>, allocated where it is made: its count, 1, the function that lets go of it,
    /// then the values, each held once more; the IR type of that environment beside it, named after <paramref name="key"/>. A lambda's
    /// (<see cref="EmitLambda"/>) and a statement's of a <c>parallel</c> block (<see cref="EmitParallel"/>), each of which the second copy
    /// of the statement around it makes again with the type <paramref name="declared"/> already (Z15). Where <paramref name="listed"/> says
    /// that a capture can hold a function value, as <see cref="Checker.CapturesFunction"/> reads the types of this instantiation, the
    /// environment's last count puts it on the work list of closures (<see cref="EnlistEnvironment"/>), so that a chain of closures is
    /// freed with no stack deeper than the nesting of the types in it (R1; section 3, "A long chain"); every other environment is let go of
    /// as it was. Where <paramref name="crosses"/> says that the value crosses into an actor, the same function copies the environment too,
    /// at <see cref="CopiedOn"/>, since the code of an actor that holds the value in a parameter knows nothing of what it captured (U47,
    /// U12).
    /// </summary>
    private (string Value, string Environment) Enclosed(string key, string name, IReadOnlyList<VariableSymbol> captures, List<KurzType> types, int line, bool declared = false, bool listed = false, bool crosses = false)
    {
        var environment = $"%\"env.{key}\"";
        if (!declared)
        {
            module.Global($"{environment} = type {{ i64, ptr{string.Concat(types.Select(t => ", " + Ir(t)))} }}");
        }

        var drop = Helper($"drop.{key}", "void", ["ptr", "i32"], () =>
        {
            // R1: the captures that end at once in their order, then, back to front, those that put a value on a work list, then the
            // split containers, freed with the environment: all three walks at 0, and the one walk a split release asks for at 1 to 3
            // (SplitBody)
            string Load(int i) => fn.Value($"load {Ir(types[i])}, ptr {Capture(environment, "%a0", i)}");
            void FreeEnvironment()
            {
                var end = fn.Value($"getelementptr {environment}, ptr null, i32 1");
                fn.Emit($"call void {StdFunction("Free")}(ptr %a0, i64 {fn.Value($"ptrtoint ptr {end} to i64")})");
            }

            var all = fn.Label("all");
            var walks = Walks.Select(w => fn.Label(w.ToString().ToLowerInvariant())).ToList();
            var copied = crosses ? fn.Label("copied") : null;
            var copies = copied is null ? string.Empty : $" i32 {Number(CopiedOn)}, label %{copied}";
            void Copies()
            {
                if (copied is not null)
                {
                    // U47: `%a0` is the address of a pair, the slot of the copy and the slot of the value
                    fn.Block(copied);
                    fn.Emit($"call void {CopyEnvironmentInto(types)}(ptr {fn.Value("load ptr, ptr %a0")}, ptr {fn.Value($"load ptr, ptr {fn.Value("getelementptr ptr, ptr %a0, i64 1")}")})");
                    fn.Return(null);
                }
            }

            if (listed)
            {
                // issue K829: at 0, the last count, and at 3, the last meeting of the third walk of a split release, the environment goes
                // on the work list of closures, and nothing of it ends at once at 1 and 2, as with a block; the drain gives it back at 4,
                // where the three walks let go of the captures and it is freed (DropListedEnvironment)
                var drained = fn.Label("drained");
                fn.Terminate($"switch i32 %a1, label %{all} [{string.Concat(walks.Select((w, i) => $" i32 {Number(i + 1)}, label %{w}"))} i32 {Number(Drained)}, label %{drained}{copies} ]");
                Copies();
                fn.Block(all);
                fn.Emit($"call void {EnlistEnvironment()}(ptr %a0)");
                fn.Return(null);
                for (var w = 0; w < Walks.Length; w++)
                {
                    fn.Block(walks[w]);
                    if (Walks[w] == Walk.Free)
                    {
                        fn.Emit($"call void {EnlistEnvironment()}(ptr %a0)");
                    }

                    fn.Return(null);
                }

                fn.Block(drained);
                ReleaseInOrder(types, Load);
                FreeEnvironment();
                fn.Return(null);
                return;
            }

            fn.Terminate($"switch i32 %a1, label %{all} [{string.Concat(walks.Select((w, i) => $" i32 {Number(i + 1)}, label %{w}"))}{copies} ]");
            Copies();
            fn.Block(all);
            if (types.Any(t => Holds(t, Walk.Listed)))
            {
                Hold(() => ReleaseInOrder(types, Load));
            }
            else
            {
                ReleaseInOrder(types, Load);
            }

            FreeEnvironment();
            fn.Return(null);
            for (var w = 0; w < Walks.Length; w++)
            {
                fn.Block(walks[w]);
                ReleaseWalk(types, Load, Walks[w]);
                if (Walks[w] == Walk.Free)
                {
                    FreeEnvironment();
                }

                fn.Return(null);
            }
        });
        var read = ReadHeldFields(captures, line);
        var p = Allocate(environment);
        fn.Emit($"store i64 1, ptr {p}");
        fn.Emit($"store ptr {drop}, ptr {fn.Value($"getelementptr {environment}, ptr {p}, i32 0, i32 1")}");
        for (var i = 0; i < types.Count; i++)
        {
            var value = fn.Value($"load {Ir(types[i])}, ptr {Place(captures[i], line)}");
            if (Counted(types[i]))
            {
                Retain(value, types[i]);
            }

            fn.Emit($"store {Ir(types[i])} {value}, ptr {Capture(environment, p, i)}");
        }

        foreach (var variable in read)
        {
            slots.Remove(variable); // another lambda reads the field where it is made
        }

        return (fn.Value($"insertvalue %kz.fn {{ ptr {name}, ptr null }}, ptr {p}, 1"), environment);
    }

    /// <summary>
    /// F15 with K14: the values of the fields among <paramref name="captures"/> that a lambda made while an instance is built takes, read out
    /// of the instance into temporaries of the region; inside such a lambda they are the captures of its own environment (issue K1085).
    /// </summary>
    private List<VariableSymbol> ReadHeldFields(IReadOnlyList<VariableSymbol> captures, int line)
    {
        var read = new List<VariableSymbol>();
        foreach (var variable in captures)
        {
            if (slots.ContainsKey(variable) || !Model.IsHeldField(variable, out var self, out var field))
            {
                continue;
            }

            var symbol = ((ClassType)Sub(self.Type)).Symbol;
            var instance = fn.Value($"load {Ir(Sub(self.Type))}, ptr {Place(self, line)}");
            var type = Ir(Sub(variable.Type));
            var slot = fn.Alloca(type, variable.Name);
            fn.Emit($"store {type} {InstanceField(instance, symbol, symbol.FieldIndex(field.Name))}, ptr {slot}");
            slots[variable] = slot;
            read.Add(variable);
        }

        return read;
    }

    /// <summary>The address of the value of the variable at <paramref name="index"/> that the environment holds.</summary>
    private string Capture(string environment, string pointer, int index) =>
        fn.Value($"getelementptr {environment}, ptr {pointer}, i32 0, i32 {Number(index + 2)}");

    /// <summary>
    /// A lambda's function: its environment in <c>%env</c>, then its parameters, which it borrows from the caller as a function does;
    /// a variable it reads is the value its environment holds.
    /// </summary>
    private void EmitLambdaFunction(PendingLambda pending)
    {
        var caller = unit;
        unit = pending.Unit;
        try
        {
            var l = pending.Lambda;
            var info = Model.LambdaOf(l);
            var type = (FunctionType)Types.Substitute(info.Type, pending.Map);
            var parameters = type.Parameters.Select((t, i) => $"{Ir(t)} %p{Number(i)}").Prepend("ptr %env");
            features = pending.Features;
            Begin(new IrFunction($"internal {Ir(type.Result)} {pending.Name}({string.Join(", ", parameters)})", FeatureAttributes(features)), pending.Map, type.Result);
            Trace($"{pending.Display}.lambda", Symbol(pending.Name), l.Line); // design record, section 6
            for (var i = 0; i < pending.Captures.Count; i++)
            {
                slots[pending.Captures[i]] = Capture(pending.Environment!, "%env", i);
            }

            if (Model.LentOf(l) is { } lent)
            {
                slots[lent] = LentPlace(fn.Value($"call ptr {StdFunction("HeapCurrent")}()")); // U71: the block runs in the lent value's heap
            }

            if (Model.IsAttemptLambda(l))
            {
                heldCaptures.UnionWith(pending.Captures); // U47: a `move` in the block of what it takes counts it once more, as a statement's (Z5)
            }

            for (var i = 0; i < info.Parameters.Count; i++)
            {
                var ir = Ir(type.Parameters[i]);
                var slot = fn.Alloca(ir, info.Parameters[i].Name);
                fn.Emit($"store {ir} %p{Number(i)}, ptr {slot}");
                slots[info.Parameters[i]] = slot;
            }

            foreach (var text in l.Texts)
            {
                Count(text); // Y26
            }

            // U12: a parameter its function type writes `move` is the lambda's (section 6)
            OwningMoved(info.Parameters.Select((p, i) => (p, i)).Where(x => type.MovesAt(x.i)).Select(x => (x.p, type.Parameters[x.i])), () => EmitBody(l.ExpressionBody, l.BlockBody, l.Line));
            End();
        }
        finally
        {
            unit = caller;
        }
    }

    /// <summary>
    /// F11: a call of a function value, its code given its environment and the arguments, taken as a direct call takes them
    /// (<see cref="Arguments"/>): an argument of a parameter its type writes <c>move</c> is handed over to the lambda, which owns it
    /// and lets go of it at its end (<see cref="OwningMoved"/>), a value <see cref="Taken"/> lists to the call's last
    /// argument, so that a jump out of the call that an argument after it takes lets go of it there (issue K587); every other argument it
    /// borrows for the call. The value it calls and each argument it borrows are borrowed across the arguments after them: the
    /// checker holds them there (M7), refuses a change of a list among them, <c>f(xs, Push(mut xs))</c>, and marks a read of a copied
    /// type that a change meets, <c>f</c> in <c>f(Swap(mut f))</c>, which <see cref="HeldCopy"/> counts.
    /// </summary>
    private string EmitFunctionValueCall(CallExpression c, FunctionType type)
    {
        var callee = EmitExpression(c.Callee);
        var environment = $"ptr {fn.Value($"extractvalue %kz.fn {callee}, 1")}";
        var arguments = Arguments(c, Model.CallOf(c), j => type.Parameters[j], _ => false, _ => null, cConvention: false, owned: false);
        arguments.Insert(0, environment);

        var call = $"call {Ir(type.Result)} {fn.Value($"extractvalue %kz.fn {callee}, 0")}({string.Join(", ", arguments)})";
        return Types.IsVoid(type.Result) ? Emitted(call) : fn.Value(call);
    }

    /// <summary>One more holder of the environment of a function value; none for a lambda that reads no variable.</summary>
    private string RetainEnvironment() => Helper("retain.fn", "void", ["%kz.fn"], () =>
    {
        var environment = Environment("%a0");
        fn.Emit($"store i64 {fn.Value($"add i64 {fn.Value($"load i64, ptr {environment}")}, 1")}, ptr {environment}");
        fn.Return(null);
    });

    /// <summary>One holder less of the environment of a function value; the last one calls the function that lets go of it.</summary>
    private string ReleaseEnvironment() => Helper("release.fn", "void", ["%kz.fn"], () =>
    {
        var environment = Environment("%a0");
        var count = fn.Value($"sub i64 {fn.Value($"load i64, ptr {environment}")}, 1");
        fn.Emit($"store i64 {count}, ptr {environment}");
        var last = fn.Label("last");
        var held = fn.Label("held");
        fn.CondBranch(fn.Value($"icmp eq i64 {count}, 0"), last, held);
        fn.Block(last);
        var drop = fn.Value($"load ptr, ptr {fn.Value($"getelementptr {{ i64, ptr }}, ptr {environment}, i32 0, i32 1")}");
        fn.Emit($"call void {drop}(ptr {environment}, i32 0)");
        fn.Return(null);
        fn.Block(held);
        fn.Return(null);
    });

    /// <summary>
    /// The argument with which the drain calls the function that lets go of an environment on the work list of closures, after 0 for
    /// all three walks and 1 to 3 for one walk each (<see cref="Enclosed"/>, <see cref="DropListedEnvironment"/>).
    /// </summary>
    private const int Drained = 4;

    /// <summary>U47: the number at which the function that lets go of an environment copies it, where its lambda crosses into an actor (<see cref="Enclosed"/>).</summary>
    private const int CopiedOn = 5;

    /// <summary>
    /// In the function that lets go of the environment of a closure whose captures can hold a function value, at its last count: the
    /// environment <c>%a0</c> put on the work list of closures, linked through its count, which is no count from there on, as the last
    /// count of an instance puts it on its class's (<see cref="ReleaseInstance"/>), and the lists worked off unless a release is already
    /// under way (<see cref="Enlist"/>). One list holds every such closure, whose drain calls the function each environment holds
    /// (<see cref="DropListedEnvironment"/>), so that a chain of closures of any length is freed with no stack deeper than the nesting of
    /// the types in it (R1; section 3, "A long chain"; issue K829).
    /// </summary>
    private string EnlistEnvironment() => Helper("enlist.fn", "void", ["ptr"], () => Enlist(WorkList("fn", DropListedEnvironment)));

    /// <summary>
    /// The end of an environment the work list of closures gives (<see cref="EnlistEnvironment"/>): the function that lets go of it, which
    /// the environment holds, called with <see cref="Drained"/>, so that it lets go of the captures in the three walks of R1 and frees it.
    /// </summary>
    private string DropListedEnvironment() => Helper("drop.fn", "void", ["ptr"], () =>
    {
        var drop = fn.Value($"load ptr, ptr {fn.Value("getelementptr { i64, ptr }, ptr %a0, i32 0, i32 1")}");
        fn.Emit($"call void {drop}(ptr %a0, i32 {Number(Drained)})");
        fn.Return(null);
    });

    /// <summary>In a helper over a function value: its environment, after a branch that returns where it has none.</summary>
    private string Environment(string value)
    {
        var environment = fn.Value($"extractvalue %kz.fn {value}, 1");
        var none = fn.Label("none");
        var some = fn.Label("environment");
        fn.CondBranch(fn.Value($"icmp eq ptr {environment}, null"), none, some);
        fn.Block(none);
        fn.Return(null);
        fn.Block(some);
        return environment;
    }
}
