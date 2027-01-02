using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Emit;

/// <summary>
/// Chapter 7: an instance of a class is the address of its block, as Rust's <c>Rc&lt;T&gt;</c> is the address of its <c>RcBox</c>
/// (section 3): the count of the references that hold it, where a <c>weak</c> reference can point at its class the count of the weak
/// ones, one for all the strong ones together (<see cref="Layout.CountsWeak"/>), then its fields in their order, a base's first (<see cref="Layout.ClassBlock"/>); a nullable instance of a class that nothing derives from
/// is the address alone, null its <c>null</c>. A value of a class that another class derives from is the pair of the address and the
/// table of the instance's class, as Rust's <c>Rc&lt;dyn Trait&gt;</c> is the address and its vtable (K6, <see cref="Layout.Fat"/>),
/// and a nullable one is the pair too, its <c>null</c> the pair of zeros (N1): the table holds the helpers that end the instance and
/// free its block, its equality and its hash where the program uses them, and its <c>virtual</c> methods, the base's first
/// (<see cref="EmitTables"/>). The instance is counted as a list is (K2): every place that holds one holds a count, a
/// variable lets go of it at the end of its block, and the last count lets go of the fields in their order, as Rust drops them, and
/// then frees the block, or, where a <c>weak</c> reference can point at the class, lets go of the weak count the strong ones held, whose last frees it. An instance whose last count a release lets go of
/// waits on a work list until that release ends (<see cref="ReleaseInstance"/>). No count is elided. A method is a function of the
/// module whose first parameter is the instance, <c>this</c>, which it borrows from the caller as a function borrows its arguments
/// (K7), with its table where its class has a base or derived classes. A read of a counted field through an instance takes a count of
/// its own, a temporary of the region, since a call can assign the field through another reference while the value is still in use
/// (K2, K9). A constructor of a class's body is a function of the module that fills the block it takes, as C#'s <c>.ctor</c> fills
/// the object <c>new</c> allocated: first what its <c>: this(...)</c> calls, or the base's construction, or for a class without a base
/// the defaults of the body, then its body, whose first assignment of a field stores into a field that holds nothing yet (K14). A class
/// with a base has no field in its body (<c>not supported</c>), whose defaults section 4 puts before the base's construction, as C#
/// runs the field initializers of a derived class first.
/// </summary>
public sealed partial class Emitter
{
    private readonly Dictionary<ClassSymbol, Unit> classOwners = new(ReferenceEqualityComparer.Instance);

    // each class whose instances are released, and each family of data types whose blocks are: the helper that ends one, and its work
    // list
    private readonly List<(string Drop, string List)> released = [];

    // whether a helper holds the work lists while it lets go of several values (`Hold`), which reads the flag of a release under way
    // and calls the function that works the lists off, so that both are emitted even when no class and no family was released
    private bool holds;

    // K6: the classes whose tables the program names, in the order first named, and the classes whose values `==` and a map's hash
    // read through the table (K13)
    private readonly List<ClassSymbol> tabled = [];
    private readonly HashSet<ClassSymbol> comparedThroughTable = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<ClassSymbol> hashedThroughTable = new(ReferenceEqualityComparer.Instance);

    // K6: the pairs of a class and an interface it implements whose tables the program names, in the order first named, and the
    // interfaces whose values `==` and a map's hash read through those tables (K13)
    private readonly List<(ClassSymbol Class, InterfaceSymbol Face)> interfaceTabled = [];
    private readonly HashSet<InterfaceSymbol> comparedThroughInterface = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<InterfaceSymbol> hashedThroughInterface = new(ReferenceEqualityComparer.Instance);

    // K6: the slots of a table before its methods: the release, the weak release, the equality, the hash, the link, which in a
    // class's table is its base's table and in a class's table for an interface the class's own table, where it has one, and the copy
    // of an instance (U12)
    private const int MethodSlots = 6;
    private const int LinkSlot = 4;
    private const int CopySlot = 5;

    // O7: the text of a thrown value is being made, in which an instance of a class that neither declares nor inherits a `Text()` has its
    // class's name, and one held as such a class the text of its own class where that class has one; everywhere else the
    // checker reports such an instance's text as `no-text` (A4, A7), so that a helper this text builds for a type that holds one is built
    // for a throw alone
    private bool namesClasses;

    // each class whose body's defaults are queued for their function, with its name and the program's statement that first needed
    // it, which a guarded side in its code carries (K7, T40, R18)
    private readonly Queue<(ClassSymbol Class, string Name, int From)> defaultsPending = new();

    // each constructor of a class's body queued for its function, with its name and the program's statement that first needed it,
    // which a guarded side in its code carries (K14, T40, R18)
    private readonly Queue<(ConstructorSymbol Constructor, string Name, int From)> constructorsPending = new();

    /// <summary>
    /// K1, K7, K10, K14: an instance with each count its block holds at one, filled as <see cref="Construct"/> fills it. A class with derived classes
    /// gives the pair of the address and its table.
    /// </summary>
    private string EmitClassNew(CallExpression c, CallInfo info)
    {
        var symbol = ((ClassType)Sub(info.Target!)).Symbol; // T19: of a generic class, the instance its type arguments give
        var block = layout.ClassBlock(symbol);
        Site(c.Line, "allocation", $"{Types.A(new ClassType(symbol))}: a new instance");
        var p = Construct(symbol, c, info, () =>
        {
            var allocated = Allocate(block);
            FirstCounts(symbol, allocated);
            return allocated;
        });
        return Layout.Fat(symbol) ? Pair(p, Table(symbol)) : p;
    }

    /// <summary>Section 3: the counts of a new instance of the class at one, the strong one and, where its block holds one (<see cref="Layout.CountsWeak"/>), the weak one.</summary>
    private void FirstCounts(ClassSymbol symbol, string instance)
    {
        fn.Emit($"store i64 1, ptr {instance}");
        if (layout.CountsWeak(symbol))
        {
            fn.Emit($"store i64 1, ptr {WeakCount(symbol, instance)}");
        }
    }

    /// <summary>R3: the address of the weak count in the block of an instance of a class whose block holds one (<see cref="Layout.CountsWeak"/>).</summary>
    private string WeakCount(ClassSymbol symbol, string instance) =>
        fn.Value($"getelementptr {layout.ClassBlock(symbol)}, ptr {instance}, i32 0, i32 1");

    /// <summary>
    /// R3, K6: the weak release of a class as its tables hold it, null for a class whose block holds no weak count, through whose table no
    /// <c>weak</c> reference reads it (<see cref="Layout.CountsWeak"/>).
    /// </summary>
    private string WeakSlot(ClassSymbol symbol) => layout.CountsWeak(symbol) ? ReleaseWeak(symbol) : "null";

    /// <summary>
    /// K1, K7, K10, K14: the arguments of the construction read, then the block <paramref name="block"/> gives filled. A constructor
    /// of the body fills it by its function (<see cref="EmitConstructor"/>). The primary constructor, and the empty one of a class
    /// without one, store each field of the primary constructor, which owns the argument bound to it or its default; where a class
    /// of the chain has a call of its base, the fields of each class from its constructor's arguments (<see cref="FillFields"/>);
    /// then each field of the body with an <c>=</c> its default, in their order, read in the class's file through the instance being
    /// built, as C# runs a field's initializer before the constructor's body; a class in a chain declares none (K6, K7, K18). With
    /// <paramref name="making"/>, which makes the heap of the actor whose state <c>spawn</c> makes where its first crossing argument
    /// is evaluated next (<see cref="Arguments"/>), the arguments cross into it (U12), and
    /// <paramref name="kept"/> is given them, with their types, before the block is made (U22).
    /// </summary>
    private string Construct(ClassSymbol symbol, CallExpression c, CallInfo info, Func<string> block, Func<int, string>? making = null, Action<List<string>, List<KurzType>>? kept = null)
    {
        string p;
        if (info.Constructor is { } made)
        {
            var arguments = Arguments(c, info, j => made.Parameters[j].Type, _ => false, j => Default(made.Declaration.Parameters[j].Default, classOwners[symbol]), cConvention: false, owned: false, making: making);
            kept?.Invoke(arguments, made.Parameters.Select(x => Sub(x.Type)).ToList());
            p = block();
            fn.Emit($"call void {Constructor(made)}({string.Join(", ", arguments.Prepend($"ptr {p}"))})");
        }
        else if (symbol.Chain.All(x => x.BaseCall is null))
        {
            // each parameter of the constructor is a field, which owns the argument bound to it
            var arguments = Arguments(c, info, j => symbol.Constructor[j].Field.Type, _ => false, j => ClassFieldDefault(symbol, j), cConvention: false, owned: true, making: making);
            kept?.Invoke(arguments, symbol.Constructor.Select(x => Sub(x.Field.Type)).ToList());
            p = block();
            for (var i = 0; i < arguments.Count; i++)
            {
                fn.Emit($"store {arguments[i]}, ptr {InstanceFieldPointer(symbol, p, symbol.Fields.IndexOf(symbol.Constructor[i].Field))}");
            }

            // K7: the fields of the body follow the primary constructor's, each given its default by the class's function of
            // them (ClassDefaults); a class in a chain declares none
            if (symbol.Fields.Any(f => f.Body?.Value is not null))
            {
                fn.Emit($"call void {ClassDefaults(symbol)}(ptr {p})");
            }
        }
        else
        {
            var arguments = Arguments(c, info, j => symbol.Constructor[j].Field.Type, _ => false, j => ClassFieldDefault(symbol, j), cConvention: false, owned: false, making: making);
            p = block();
            FillFields(symbol, arguments, p);
        }

        return p;
    }

    /// <summary>
    /// K10, K11: the fields of class <paramref name="x"/> in the block <paramref name="p"/> of an instance being made, from the arguments
    /// bound to its constructor, which it borrows: the base's first, from the arguments the explicit form computes over the parameters
    /// or from those the short form passes on, or by the base's constructor that takes no arguments, for a class without a primary
    /// constructor (K14), then the class's own, each with a count of its own.
    /// </summary>
    private void FillFields(ClassSymbol x, List<string> arguments, string p)
    {
        var own = x.Base?.Fields.Count ?? 0;
        if (x.Base is { } b && x.BaseCall is { } call)
        {
            for (var i = 0; i < x.Constructor.Count; i++)
            {
                // the parameters, as variables the arguments of the base read
                var slot = fn.Alloca(Ir(x.Constructor[i].Field.Type), x.Constructor[i].Declaration.Name);
                fn.Emit($"store {arguments[i]}, ptr {slot}");
                slots[Model.DeclarationOf(x.Constructor[i].Declaration)] = slot;
            }

            var info = Model.CallOf(call);
            ShareCopies(call);
            if (info.Constructor is not null)
            {
                // K14: a constructor of the base's body, before the class's own fields take theirs, which it cannot read: the checker
                // refuses `this` and a method of the instance in a constructor of a class with derived classes
                Construct(b, call, info, () => p);
            }
            else
            {
                FillFields(b, Arguments(call, info, j => b.Constructor[j].Field.Type, _ => false, j => ClassFieldDefault(b, j), cConvention: false, owned: false), p);
            }
        }
        else if (x.Base is { } shortBase)
        {
            FillFields(shortBase, arguments.Take(shortBase.Constructor.Count).ToList(), p);
        }

        for (var i = 0; i < x.Constructor.Count; i++)
        {
            var field = x.Constructor[i].Field;
            var index = x.Fields.IndexOf(field);
            if (index < own)
            {
                continue; // the base's field, which the base's arguments gave (K11)
            }

            if (Counted(field.Type))
            {
                Retain(arguments[i][(Ir(field.Type).Length + 1)..], field.Type);
            }

            fn.Emit($"store {arguments[i]}, ptr {InstanceFieldPointer(x, p, index)}");
        }
    }

    /// <summary> K7: the function that gives each field of a class's body its default, in their order, through the instance it
    /// takes, queued on first use and emitted once per class, which every construction calls, as C# runs the initializers in the
    /// constructor; a default that builds an instance of its own class, or of a class whose default builds this one, calls it
    /// again, so the build ends and the run recurses into <c>stack-overflow</c> (against a refusal of such a default).
    /// </summary>
    private string ClassDefaults(ClassSymbol symbol)
    {
        var key = $"{classOwners[symbol.Declared].Prefix}.{Lower.InName(symbol.Name)}.{Number(symbol.Declaration.Line)}";
        if (!instances.TryGetValue(key, out var name))
        {
            name = $"@\"{key}\"";
            instances[key] = name;
            defaultsPending.Enqueue((symbol, name, origin));
        }

        return name;
    }

    /// <summary>The function <see cref="ClassDefaults"/> names: a trace names its frame by the class, as the construction is written.</summary>
    private void EmitClassDefaults(ClassSymbol symbol, string name)
    {
        var caller = unit;
        unit = classOwners[symbol.Declared];
        try
        {
            features = NoFeatures; // one function serves every construction, so what it calls is compiled for the CPU alone (R18)
            Begin(new IrFunction($"internal void {name}(ptr %this)", FeatureAttributes(features)), symbol.Map, Types.Void); // T19: an instance's type arguments
            Trace(symbol.Name, Symbol(name), symbol.Declaration.Line);
            var self = fn.Alloca("ptr", "this");
            fn.Emit($"store ptr %this, ptr {self}");
            slots[Model.FieldsThisOf(symbol)] = self;
            for (var i = symbol.Fields.Count(f => f.Body is null); i < symbol.Fields.Count; i++)
            {
                var field = symbol.Fields[i];
                if (field.Body!.Value is not { } d)
                {
                    continue; // K14: a field a constructor's body assigns
                }

                var index = i;
                At(d.Line);
                InRegion(() => fn.Emit($"store {Ir(field.Type)} {EmitDefault(unit, d, field.Type, owned: true)}, ptr {InstanceFieldPointer(symbol, "%this", index)}"));
            }

            fn.Return(null);
            End();
        }
        finally
        {
            unit = caller;
        }
    }

    /// <summary>K14: the function of a constructor of a class's body, queued on first use and emitted once (<see cref="EmitConstructor"/>).</summary>
    private string Constructor(ConstructorSymbol made)
    {
        var key = $"{classOwners[made.Owner].Prefix}.{Lower.InName(made.Owner.Name)}.new.{Number(made.Line)}";
        if (!instances.TryGetValue(key, out var name))
        {
            name = $"@\"{key}\"";
            instances[key] = name;
            constructorsPending.Enqueue((made, name, origin));
        }

        return name;
    }

    /// <summary>
    /// K14: the function <see cref="Constructor"/> names, which takes the block of the instance and the parameters, which it borrows:
    /// what its <c>: this(...)</c> calls, a construction into the same block; without one the base's construction into that block,
    /// the one <c>: base(...)</c> picks or C#'s implied <c>base()</c>, or for a class without a base the defaults of the body
    /// (<see cref="ClassDefaults"/>), since a class with a base has no field in its body (<c>not supported</c>); then
    /// its body, with the instance as <c>this</c>, whose table no code there reads, since the checker refuses <c>this</c> and a method
    /// of it in a class with derived classes. A trace names its frame by the class, as the construction is written.
    /// </summary>
    private void EmitConstructor(ConstructorSymbol made, string name)
    {
        var caller = unit;
        var symbol = made.Owner;
        unit = classOwners[symbol];
        try
        {
            features = NoFeatures; // one function serves every construction, so what it calls is compiled for the CPU alone (R18)
            var d = made.Declaration;
            foreach (var p in made.Parameters)
            {
                RequireSupported(p.Type, p.Line);
            }

            var parameters = made.Parameters.Select((p, i) => $"{Ir(p.Type)} %p{i}").Prepend("ptr %this");
            Begin(new IrFunction($"internal void {name}({string.Join(", ", parameters)})", FeatureAttributes(features)), NoMap, Types.Void);
            Trace(symbol.Name, Symbol(name), d.Line);
            var type = Ir(new ClassType(symbol));
            var self = fn.Alloca(type, "this");
            fn.Emit($"store {type} {(Layout.Fat(symbol) ? Pair("%this", "null") : "%this")}, ptr {self}");
            slots[Model.ThisOf(made)] = self;
            for (var i = 0; i < made.Parameters.Count; i++)
            {
                var p = made.Parameters[i];
                var slot = fn.Alloca(Ir(p.Type), p.Name);
                fn.Emit($"store {Ir(p.Type)} %p{i}, ptr {slot}");
                slots[Model.DeclarationOf(d.Parameters[i])] = slot;
                if (i < made.InitializerParameters.Count)
                {
                    slots[made.InitializerParameters[i]] = slot; // the same parameter, as the arguments of `: this(...)` read it
                }
            }

            Count(d.Span); // Y26
            EmitClauses([.. (d.Contracts ?? []).Select(c => (c, symbol.Name))]); // I4: every `requires` before what the constructor runs, the `ensures` at each return
            At(d.Line);
            if (made.ThisCall is { } call)
            {
                InRegion(() =>
                {
                    ShareCopies(call);
                    Construct(symbol, call, Model.CallOf(call), () => "%this");
                });
            }
            else
            {
                if (made.BaseCall is { } baseCall)
                {
                    // `: base(...)` or C#'s implied `base()`: the base's part of the block, before the body; the class has no defaults of
                    // its body to run, a field there being `not supported` where a base is, whose defaults section 4 puts first (K14)
                    InRegion(() =>
                    {
                        ShareCopies(baseCall);
                        Construct(symbol.Base!, baseCall, Model.CallOf(baseCall), () => "%this");
                    });
                }

                if (symbol.Fields.Any(f => f.Body?.Value is not null))
                {
                    fn.Emit($"call void {ClassDefaults(symbol)}(ptr %this)");
                }
            }

            EmitBody(null, d.Body, d.Line);
            ensuring.Remove(fn);
            End();
        }
        finally
        {
            unit = caller;
        }
    }

    /// <summary>The default written for the parameter of the primary constructor in the slot, and the file of the class that writes it.</summary>
    private (Expression Value, Unit File) ClassFieldDefault(ClassSymbol symbol, int slot) =>
        (symbol.Constructor[slot].Declaration.Default ?? throw new InvalidOperationException($"the parameter {slot} of `{symbol.Name}` has no argument and no default"), classOwners[symbol.Constructor[slot].Owner.Declared]);

    /// <summary>K6: the address of the block a value of the class holds, the first of the pair where the class has derived classes.</summary>
    private string Address(string value, ClassSymbol symbol) => Layout.Fat(symbol) ? fn.Value($"extractvalue %kz.obj {value}, 0") : value;

    /// <summary>K6: the pair of an instance's address and its class's table.</summary>
    private string Pair(string address, string table) =>
        fn.Value($"insertvalue %kz.obj {fn.Value($"insertvalue %kz.obj undef, ptr {address}, 0")}, ptr {table}, 1");

    /// <summary>K6: the table of the class, emitted after the last function (<see cref="EmitTables"/>).</summary>
    private string Table(ClassSymbol symbol)
    {
        if (!tabled.Contains(symbol))
        {
            tabled.Add(symbol);
        }

        layout.Pair();
        return $"@\"table.{Lower.InName(symbol.Linked)}\"";
    }

    /// <summary>
    /// K6: the table of the class for an interface it implements, emitted after the last function (<see cref="EmitTables"/>): the
    /// release, the weak release, the equality and the hash of the class, as its own table holds them, then the method of the class
    /// that implements each method of the interface, in the order the interface writes them, as Rust's vtable of a type for a trait.
    /// </summary>
    private string InterfaceTable(ClassSymbol symbol, InterfaceSymbol face)
    {
        if (!interfaceTabled.Contains((symbol, face)))
        {
            interfaceTabled.Add((symbol, face));
        }

        layout.Pair();
        return $"@\"table.{Lower.InName(symbol.Linked)}.{Lower.InName(face.Linked)}\"";
    }

    /// <summary>
    /// K6: the slots of a class's table after the release, the weak release, the equality and the hash: its base's first, then the
    /// methods it marks <c>virtual</c>, in the order written, then the table for each interface it names that its bases do not, so
    /// that a base's slot has one place in every derived class's table.
    /// </summary>
    private static List<object> Slots(ClassSymbol symbol) =>
        [
            .. symbol.Base is { } b ? Slots(b) : [],
            .. symbol.Methods.Values.SelectMany(list => list).Where(m => (m.Declaration!.Modifiers & Modifiers.Virtual) != 0).OrderBy(m => m.Line),
            .. symbol.Interfaces.Where(face => symbol.Base is not { } b || !b.Implements(face)),
        ];

    /// <summary>
    /// K6: an instance of the class, held by a value of its type, as a value of an interface it implements: the pair of its address and
    /// its class's table for the interface, which a class with derived classes reads from the table of the instance's class.
    /// </summary>
    private string AsInterface(string value, ClassSymbol symbol, InterfaceSymbol face)
    {
        if (!Layout.Fat(symbol))
        {
            return Pair(value, InterfaceTable(symbol, face));
        }

        var owner = symbol.Chain.Last(c => c.Interfaces.Contains(face));
        var slot = MethodSlots + Slots(owner).IndexOf(face);
        var table = fn.Value($"extractvalue %kz.obj {value}, 1");
        var faceTable = fn.Value($"load ptr, ptr {fn.Value($"getelementptr ptr, ptr {table}, i64 {Number(slot)}")}");
        return Pair(fn.Value($"extractvalue %kz.obj {value}, 0"), faceTable);
    }

    /// <summary> U1: the reference of an actor, held by a value of an interface the actor implements: a block of the heap the code
    /// allocates in, counted as an instance's is (section 3), that holds the reference's two words, paired with the actor's table for
    /// the interface, whose slots build a message to the actor (<see cref="ActorSlot"/>), as Rust boxes an actor's handle behind
    /// <c>dyn Trait</c> (the box a reading of the build).
    /// </summary>
    private string ActorAsInterface(string reference, ClassSymbol actor, InterfaceSymbol face)
    {
        var block = ActorBox();
        var allocated = Allocate(block);
        fn.Emit($"store i64 1, ptr {allocated}");
        fn.Emit($"store i64 1, ptr {fn.Value($"getelementptr {block}, ptr {allocated}, i32 0, i32 1")}");
        fn.Emit($"store %kz.actor {reference}, ptr {fn.Value($"getelementptr {block}, ptr {allocated}, i32 0, i32 2")}");
        return Pair(allocated, InterfaceTable(actor, face));
    }

    /// <summary>U1: the IR type of the block that holds an actor's reference for an interface: the strong count, the weak count, then the reference (<see cref="ActorAsInterface"/>).</summary>
    private string ActorBox()
    {
        if (!actorBoxed)
        {
            actorBoxed = true;
            module.Global("%\"c.actor.box\" = type { i64, i64, %kz.actor }");
        }

        return "%\"c.actor.box\"";
    }

    private bool actorBoxed;

    private bool faceSited;

    /// <summary>U1: the thread's place of the last call through an interface an actor implements, its file and its line, declared once (<see cref="CallThrough"/>, <see cref="ActorSlot"/>).</summary>
    private string FaceSite()
    {
        if (!faceSited)
        {
            faceSited = true;
            module.Global("@\"kz.face.site\" = internal thread_local(localexec) global { %kz.str, i32 } zeroinitializer");
        }

        return "@\"kz.face.site\"";
    }

    /// <summary>U1: the reference the block of a value of an interface holds, where the value is an actor's (<see cref="ActorAsInterface"/>).</summary>
    private string BoxedReference(string box) => fn.Value($"load %kz.actor, ptr {fn.Value($"getelementptr {ActorBox()}, ptr {box}, i32 0, i32 2")}");

    /// <summary>
    /// U1: one strong count less of an actor's block for an interface; the last lets go of the weak count all the strong ones held, whose
    /// last frees the block, as <see cref="ReleaseInstance"/> and <see cref="ReleaseWeak"/> end an instance with no counted field.
    /// </summary>
    private string ReleaseActorBox() => Helper("release.actor.box", "void", ["ptr"], () =>
    {
        var strong = fn.Value($"sub i64 {fn.Value("load i64, ptr %a0")}, 1");
        fn.Emit($"store i64 {strong}, ptr %a0");
        var last = fn.Label("last");
        var held = fn.Label("held");
        fn.CondBranch(fn.Value($"icmp eq i64 {strong}, 0"), last, held);
        fn.Block(last);
        fn.Emit($"call void {ReleaseWeakActorBox()}(ptr %a0)");
        fn.Return(null);
        fn.Block(held);
        fn.Return(null);
    });

    /// <summary>U1, R3: one weak count less of an actor's block for an interface, none for <c>null</c>; the last frees the block.</summary>
    private string ReleaseWeakActorBox() => Helper("release.weak.actor.box", "void", ["ptr"], () =>
    {
        var count = fn.Label("count");
        var none = fn.Label("none");
        fn.CondBranch(fn.Value("icmp eq ptr %a0, null"), none, count);
        fn.Block(count);
        var block = ActorBox();
        var weakCount = fn.Value($"getelementptr {block}, ptr %a0, i32 0, i32 1");
        var weak = fn.Value($"sub i64 {fn.Value($"load i64, ptr {weakCount}")}, 1");
        fn.Emit($"store i64 {weak}, ptr {weakCount}");
        var free = fn.Label("free");
        fn.CondBranch(fn.Value($"icmp eq i64 {weak}, 0"), free, none);
        fn.Block(free);
        var end = fn.Value($"getelementptr {block}, ptr null, i32 1");
        fn.Emit($"call void {StdFunction("Free")}(ptr %a0, i64 {fn.Value($"ptrtoint ptr {end} to i64")})");
        fn.Return(null);
        fn.Block(none);
        fn.Return(null);
    });

    /// <summary>U1, U2: two actors' blocks for an interface are equal where their references name one actor, the slot and the number.</summary>
    private string ActorBoxEqual() => Helper("equal.actor.box", "i1", ["ptr", "ptr"], () =>
    {
        var a = BoxedReference("%a0");
        var b = BoxedReference("%a1");
        var slot = fn.Value($"icmp eq i64 {fn.Value($"extractvalue %kz.actor {a}, 0")}, {fn.Value($"extractvalue %kz.actor {b}, 0")}");
        var number = fn.Value($"icmp eq i64 {fn.Value($"extractvalue %kz.actor {a}, 1")}, {fn.Value($"extractvalue %kz.actor {b}, 1")}");
        fn.Return($"i1 {fn.Value($"and i1 {slot}, {number}")}");
    });

    /// <summary>U1, K13: the hash of an actor's block for an interface, <c>%a1</c>, under the keys of a map's block, <c>%a0</c>: that of the two words of its reference (assumed: the box and its two words).</summary>
    private string ActorBoxHash() => Helper("hash.actor.box", "i64", ["ptr", "ptr"], () =>
    {
        var words = fn.Value($"getelementptr {ActorBox()}, ptr %a1, i32 0, i32 2");
        fn.Return($"i64 {fn.Value($"call i64 {StdFunction("MapHash")}(ptr %a0, ptr {words}, i64 16)")}");
    });

    /// <summary> U1, U4: what the slot of the interface's method holds in an actor's table for it: a function that takes the actor's
    /// block, reads its reference and sends the actor's method that implements the interface's as a message, which waits for its reply,
    /// an argument of a parameter the interface's method writes <c>move</c> the slot's own (<see cref="EmitMessageOf"/>), with the
    /// place of the call through the interface the thread's site holds (<see cref="CallThrough"/>), as a
    /// Rust trait implemented for an actor's handle sends in each method.
    /// </summary>
    private string ActorSlot(ClassSymbol actor, InterfaceSymbol face, FunctionSymbol method)
    {
        var implementation = Implementing(actor, method);
        var result = Ir(method.ReturnType);
        var parameters = method.Parameters.Select(p => Ir(p.Type)).ToList();
        return Helper($"face.actor.{actor.Linked}.{face.Linked}.{Number(face.Methods.IndexOf(method))}", result, ["ptr", .. parameters], () =>
        {
            var reference = BoxedReference("%a0");
            var site = fn.Value($"load {{ %kz.str, i32 }}, ptr {FaceSite()}");
            var file = fn.Value($"extractvalue {{ %kz.str, i32 }} {site}, 0");
            var line = fn.Value($"extractvalue {{ %kz.str, i32 }} {site}, 1");
            EmitStaticWaits($"%kz.str {file}, i32 {line}"); // K20
            var arguments = implementation.Parameters.Select((p, i) => ($"%a{Number(i + 1)}", p.Type)).ToList();
            var answer = EmitMessageOf(implementation, method, reference, arguments, file, line);
            fn.Return(Types.IsVoid(method.ReturnType) ? null : $"{result} {answer}");
        });
    }

    /// <summary>
    /// T19: the method of <paramref name="receiver"/> that <paramref name="f"/> is, where the receiver is an instance of a generic class and
    /// <paramref name="f"/> a method of that class or of another instance of it, which the checker records as the class declares it;
    /// <paramref name="f"/> itself for every other class.
    /// </summary>
    private static FunctionSymbol MethodOf(ClassSymbol receiver, FunctionSymbol f) =>
        receiver.Generic is null || ReferenceEquals(f.Owner, receiver) ? f
            : receiver.Methods[f.Name].First(m => ReferenceEquals(m.Declared, f.Declared));

    /// <summary>K6, K7: the method of the class that implements the interface's method: the nearest of its chain with the method's name, parameter types and words before its parameters, <c>mut</c> and <c>move</c>, which a call on an instance of the class runs.</summary>
    private static FunctionSymbol Implementing(ClassSymbol symbol, FunctionSymbol method) =>
        symbol.Chain.SelectMany(c => c.Methods.TryGetValue(method.Name, out var list) ? list : [])
            .First(m => !m.IsGeneric && m.Parameters.Count == method.Parameters.Count && m.Parameters.Zip(method.Parameters).All(p => Types.Same(p.First.Type, p.Second.Type)) && Checker.SameWords(m, method));

    /// <summary>
    /// K6, K7: what the slot of the interface's method in the class's table for it holds: the method itself, whose instance is its
    /// address, or, for a class whose methods take the instance with its table, a function that takes the address and calls the
    /// method with the class's own table, which is the instance's, since the table for the interface is the class's own.
    /// </summary>
    private string InterfaceSlot(ClassSymbol symbol, InterfaceSymbol face, FunctionSymbol method)
    {
        var implementation = Implementing(symbol, method);
        var name = Instance(implementation, NoMap);
        if (!Related(implementation.Owner!))
        {
            return name;
        }

        var result = Ir(method.ReturnType);
        var parameters = method.Parameters.Select(p => p.Mut ? "ptr" : Ir(p.Type)).ToList();
        return Helper($"face.{symbol.Linked}.{face.Linked}.{Number(face.Methods.IndexOf(method))}", result, ["ptr", .. parameters], () =>
        {
            var self = Pair("%a0", Table(symbol));
            var arguments = parameters.Select((type, i) => $"{type} %a{Number(i + 1)}").Prepend($"%kz.obj {self}");
            var call = $"call {result} {name}({string.Join(", ", arguments)})";
            if (Types.IsVoid(method.ReturnType))
            {
                fn.Emit(call);
                fn.Return(null);
            }
            else
            {
                fn.Return($"{result} {fn.Value(call)}");
            }
        });
    }

    /// <summary> C4 with K6: whether the instance a value of <paramref name="from"/> holds, a class some class derives from or an
    /// interface, is of the arm's class or of a class derived from it, and that value as the arm's type (as C#'s <c>is</c>). A class's
    /// table links its base's, as the CLR's method table its parent, and the test walks from the table of the instance's class to the
    /// arm's (<see cref="Descends"/>); through an interface it reads that table from the class's table for the interface, and a class
    /// with no base and no derived class is that table for the interface itself, one comparison.
    /// </summary>
    private (string Holds, string Value) ClassArm(string value, KurzType from, ClassSymbol arm)
    {
        var address = fn.Value($"extractvalue %kz.obj {value}, 0");
        var table = fn.Value($"extractvalue %kz.obj {value}, 1");
        if (from is InterfaceType face)
        {
            if (!Related(arm))
            {
                return (fn.Value($"icmp eq ptr {table}, {InterfaceTable(arm, face.Symbol)}"), address);
            }

            table = fn.Value($"load ptr, ptr {fn.Value($"getelementptr ptr, ptr {table}, i64 {Number(LinkSlot)}")}");
        }

        return (Descends(table, arm), Layout.Fat(arm) ? Pair(address, table) : address);
    }

    /// <summary> C4 with K6: whether the instance a value of the interface <paramref name="from"/> holds is of a class that implements the
    /// interface <paramref name="arm"/> too, and that value as the arm's interface (section 5). The table a value of an interface carries is
    /// its instance's class's own for the interface, so the test is a search: the table is compared with the one for <paramref name="from"/>
    /// of each class of the program that implements both, and the value takes that class's table for <paramref name="arm"/>.
    /// </summary>
    private (string Holds, string Value) FaceArm(string value, InterfaceSymbol from, InterfaceSymbol arm)
    {
        var address = fn.Value($"extractvalue %kz.obj {value}, 0");
        var table = fn.Value($"extractvalue %kz.obj {value}, 1");
        var holds = "false";
        var found = "null";
        if (Model.Classes.FirstOrDefault(c => c.IsGeneric && c.Implements(from) && c.Implements(arm)) is { } generic)
        {
            // an instance of a generic class gets its tables where the emitter first needs them, so no walk here finds them all (T19)
            throw new NotSupportedException($"an arm of the interface `{arm.Name}` on a value of the interface `{from.Name}`, which the generic class `{generic.Name}` implements (C4, T19)");
        }

        foreach (var symbol in Model.Classes.Where(c => c.Implements(from) && c.Implements(arm)))
        {
            var same = fn.Value($"icmp eq ptr {table}, {InterfaceTable(symbol, from)}");
            holds = fn.Value($"or i1 {holds}, {same}");
            found = fn.Value($"select i1 {same}, ptr {InterfaceTable(symbol, arm)}, ptr {found}");
        }

        return (holds, Pair(address, found));
    }

    /// <summary> C4 with U1: branches to <paramref name="take"/> with the reference stored in <paramref name="slot"/> where the value of the interface <paramref
    /// name="from"/> holds a reference to the actor <paramref name="arm"/>, else to <paramref name="other"/>. The actor's table for the interface is
    /// its own, so the test is one comparison, and the reference is read from the box only once the test held, since a class instance has no such field (<see
    /// cref="ActorAsInterface"/>).
    /// </summary>
    private void ActorArm(string value, InterfaceSymbol from, ClassSymbol arm, string slot, string take, string other)
    {
        var table = fn.Value($"extractvalue %kz.obj {value}, 1");
        fn.CondBranch(fn.Value($"icmp eq ptr {table}, {InterfaceTable(arm, from)}"), take, other);
        fn.Block(take);
        fn.Emit($"store %kz.actor {BoxedReference(fn.Value($"extractvalue %kz.obj {value}, 0"))}, ptr {slot}");
    }

    /// <summary>
    /// C4 with K6: whether the class whose table <paramref name="table"/> is, null for none, is <paramref name="arm"/> or derives from
    /// it: one comparison where nothing derives from the arm's class, else a walk through the tables' links.
    /// </summary>
    private string Descends(string table, ClassSymbol arm)
    {
        if (!arm.Derived)
        {
            return fn.Value($"icmp eq ptr {table}, {Table(arm)}");
        }

        var walk = Helper("class.descends", "i1", ["ptr", "ptr"], () =>
        {
            var at = fn.Alloca("ptr", "table");
            fn.Emit($"store ptr %a0, ptr {at}");
            var loop = fn.Label("loop");
            var check = fn.Label("check");
            var up = fn.Label("up");
            var yes = fn.Label("yes");
            var no = fn.Label("no");
            fn.Branch(loop);
            fn.Block(loop);
            var current = fn.Value($"load ptr, ptr {at}");
            fn.CondBranch(fn.Value($"icmp eq ptr {current}, %a1"), yes, check);
            fn.Block(check);
            fn.CondBranch(fn.Value($"icmp eq ptr {current}, null"), no, up);
            fn.Block(up);
            fn.Emit($"store ptr {fn.Value($"load ptr, ptr {fn.Value($"getelementptr ptr, ptr {current}, i64 {Number(LinkSlot)}")}")}, ptr {at}");
            fn.Branch(loop);
            fn.Block(yes);
            fn.Return("i1 true");
            fn.Block(no);
            fn.Return("i1 false");
        });
        return fn.Value($"call i1 {walk}(ptr {table}, ptr {Table(arm)})");
    }

    /// <summary>K6, K7: whether the methods of the class take the instance with its table: a class with a base or with derived classes.</summary>
    private static bool Related(ClassSymbol symbol) => symbol.Base is not null || symbol.Derived;

    /// <summary>K7: the method a chain of overrides starts from, the one marked <c>virtual</c>, whose slot each override fills.</summary>
    private static FunctionSymbol Root(FunctionSymbol method) => method.Overridden is { } overridden ? Root(overridden) : method;

    /// <summary>K7: what a call of the <c>virtual</c> method runs on an instance of the class: the override nearest the class, or the method itself.</summary>
    private static FunctionSymbol Implementation(ClassSymbol symbol, FunctionSymbol root) =>
        symbol.Chain.SelectMany(c => c.Methods.TryGetValue(root.Name, out var list) ? list : []).First(m => ReferenceEquals(Root(m), root));

    /// <summary>The address of field <paramref name="index"/> in the block of an instance: its counts come first (<see cref="Layout.FirstField"/>).</summary>
    private string InstanceFieldPointer(ClassSymbol symbol, string pointer, int index) =>
        fn.Value($"getelementptr {layout.ClassBlock(symbol)}, ptr {pointer}, i32 0, i32 {Number(index + layout.FirstField(symbol))}");

    /// <summary>K1, K2: a field of an instance, of a counted type with a count of its own that the region lets go of.</summary>
    private string InstanceField(string instance, ClassSymbol symbol, int index)
    {
        var type = symbol.Fields[index].Type;
        var value = fn.Value($"load {Ir(type)}, ptr {InstanceFieldPointer(symbol, Address(instance, symbol), index)}");
        if (type is WeakRefType weak)
        {
            return Upgrade(value, weak); // R3: a strong `T?`, held to the end of the statement
        }

        if (Counted(type) && borrowing != fn && !Model.IsLent(symbol, symbol.Fields[index].Name)) // U71: a lent field holds the address of a heap, which has no count, and only a test of `null` reads it
        {
            Retain(value, type);
            Read(value, type);
        }

        return value;
    }

    /// <summary>K7: <c>this</c> of the method being emitted, or of the method a lambda in it was made in, which the lambda holds.</summary>
    private string This(object node, int line)
    {
        if (!Model.IsImplicitField(node, out var self, out _))
        {
            throw new InvalidOperationException($"`this` that the checker did not read at line {line}");
        }

        return fn.Value($"load {Ir(Sub(self.Type))}, ptr {Place(self, line)}");
    }

    /// <summary>K7: a field of the instance read by its name inside a method.</summary>
    private string ImplicitField(NameExpression n, FieldSymbol field, KurzType type)
    {
        var symbol = ClassOfThis(n, n.Line).Symbol;
        var index = symbol.FieldIndex(field.Name);
        return Narrowed(InstanceField(This(n, n.Line), symbol, index), symbol.Fields[index].Type, type); // T19: of a generic class, the type the instance gives it
    }

    /// <summary>The class whose method holds the implicit field or method <paramref name="node"/>, as the type of its <c>this</c>.</summary>
    private ClassType ClassOfThis(object node, int line) =>
        Model.IsImplicitField(node, out var self, out _) && Sub(self.Type) is ClassType c ? c : throw new InvalidOperationException($"no `this` at line {line}"); // T19: of a generic class, the instance

    /// <summary> K2, K9, M4: an assignment into a <c>mut</c> field of an instance, the value read first, then the instance the field
    /// is in, then the field, which lets go of its old value after it holds the new one.
    /// </summary>
    private void EmitFieldAssignment(Expression value, KurzType targetType, Func<(string Pointer, ClassSymbol Symbol)> instance, string field, bool first = false)
    {
        var owned = Convert(Owned(value), TypeOf(value), targetType, value.Line);
        var (pointer, symbol) = instance();
        var index = symbol.FieldIndex(field);
        var place = InstanceFieldPointer(symbol, Address(pointer, symbol), index);
        if (first)
        {
            fn.Emit($"store {Ir(symbol.Fields[index].Type)} {owned}, ptr {place}"); // K14: a constructor's first assignment, into a field that holds nothing
        }
        else if (Model.IsLent(symbol, field))
        {
            EmitLentNull(place, (Semantics.UnionType)symbol.Fields[index].Type); // U71: `null`, the one value the checker lets the actor's code assign to it
        }
        else
        {
            Store(owned, symbol.Fields[index].Type, place, TypeOf(value));
        }
    }

    /// <summary>
    /// M5, M9: the place of a list, a map or a hasher held by a field of an instance, for a <c>mut</c> member; null for any other receiver.
    /// <paramref name="narrowed"/> takes an instance read as a nullable value too, after <c>?.</c> or as a member of a chain, where the
    /// chain's test of <c>null</c> ran before (<see cref="EmitChainCall"/>, N5, issue K630).
    /// </summary>
    private string? InstanceFieldPlace(Expression receiver, bool narrowed = false, bool held = false) =>
        InstanceFieldStored(receiver, narrowed, held) is var (place, stored) ? NarrowedPlace(place, stored, TypeOf(receiver), receiver.Line).Place : null;

    /// <summary>
    /// The place of a field of an instance and the type the field has, as <see cref="InstanceFieldPlace"/> finds it. <paramref name="held"/>, for a call
    /// that runs code of the program, holds an instance read from a <c>mut</c> variable or an item of its list to the end of the statement,
    /// since an argument after <c>mut</c>, or code that reaches what a <c>mut</c> parameter names, can take the instance out of it; one read
    /// through a field of an instance is held so by its read.
    /// </summary>
    private (string Place, KurzType Stored)? InstanceFieldStored(Expression receiver, bool narrowed, bool held)
    {
        if (narrowed && Unwrap(receiver) is MemberAccess { Target: var target } read && TypeOf(target) is Semantics.UnionType union && Types.NonNull(union) is ClassType nullable)
        {
            var at = nullable.Symbol.FieldIndex(read.Member);
            var instance = WithoutNull(InstanceRead(target, held), union);
            return (InstanceFieldPointer(nullable.Symbol, Address(instance, nullable.Symbol), at), nullable.Symbol.Fields[at].Type);
        }

        switch (Unwrap(receiver))
        {
            case NameExpression n when Model.IsImplicitField(n, out _, out var field) && field is not null:
                {
                    var symbol = ClassOfThis(n, n.Line).Symbol;
                    var index = symbol.FieldIndex(field.Name);
                    return (InstanceFieldPointer(symbol, Address(This(n, n.Line), symbol), index), symbol.Fields[index].Type); // T19: as ImplicitField
                }

            case MemberAccess m when TypeOf(m.Target) is ClassType c:
                {
                    var index = c.Symbol.FieldIndex(m.Member);
                    return (InstanceFieldPointer(c.Symbol, Address(InstanceRead(m.Target, held), c.Symbol), index), c.Symbol.Fields[index].Type);
                }

            default:
                return null;
        }
    }

    /// <summary>
    /// K7: a call of a method, the instance before the dot, or <c>this</c> where the call names the method alone, passed first and
    /// borrowed for the call, then the arguments as a function's (F13).
    /// </summary>
    private string EmitMethodCall(CallExpression c, CallInfo info)
    {
        var f = info.Function!;
        if (f.Interface is { TextOnly: true } && c.Callee is MemberAccess { Target: var texted })
        {
            // T19 with A10: the method of a limit that a type meets by its text alone is, in each copy, the text of the type the copy
            // binds, as `print` makes it; a call's result is its own count, so a string, which is its own text, is counted once
            // more
            var type = TypeOf(texted);
            var text = TextOf(EmitExpression(texted), type, c.Line);
            if (!MakesText(type) && type is PrimitiveType { Kind: Primitive.String })
            {
                Retain(text, type);
            }

            return text;
        }

        if (c.Callee is MemberAccess { Target: var target } && TypeOf(target) is InterfaceType face)
        {
            // the receiver is borrowed past the arguments, as a class's is below: one read from a field holds a count of its own to the end
            // of the statement (InstanceField), and one in a variable cannot change while they run (M7, F15, F16); one read from an item
            // is kept by what keeps its list: a list read from a field holds a count of its own (InstanceField), and a `mut` method of a
            // list in a variable, an assignment of the variable and a call that takes it as `mut`, each while its item is in use, are
            // `changed-while-held` (M7)
            var value = EmitExpression(target);
            var passed = Arguments(
                c,
                info,
                j => Sub(f.Parameters[j].Type),
                j => f.Parameters[j].Mut,
                j => throw new InvalidOperationException($"a default of the method `{f.Name}` of an interface at line {c.Line}"),
                cConvention: false,
                owned: false);
            return CallThrough(f, value, face.Symbol, passed, c.Line);
        }

        var (receiver, receiverType) = c.Callee switch
        {
            MemberAccess m => (EmitExpression(m.Target), (ClassType)TypeOf(m.Target)),
            NameExpression n => (This(n, n.Line), ClassOfThis(n, n.Line)),
            _ => throw new InvalidOperationException($"a method called through `{c.Callee.GetType().Name}` at line {c.Line}"),
        };
        if (f.Interface is null && f.Owner is { } owner && ReferenceEquals(owner.Declared, receiverType.Symbol.Declared))
        {
            f = MethodOf(receiverType.Symbol, f); // T19: of a generic class, the method of the instance the receiver holds
        }
        else if (f.Interface is not null || !(ReferenceEquals(f.Owner, receiverType.Symbol) || f.IsGeneric || f.Copied)) // section 4: one with type parameters of its own overrides none and is overridden by none
        {
            // T19: a call through a limit, in a copy that binds a class: the class's method, as a call on the class's value runs it,
            // directly or through the class's own table (K7); of a class limit, the method of the class the copy binds that overrides
            // the limit's, which is the limit's where none does (issue K605)
            f = Implementing(receiverType.Symbol, f);
        }

        var own = InstanceMap(f, info.Map); // section 4: the method's own type parameters, put in before those of the code around the call, which is the method itself where it calls itself
        var arguments = Arguments(
            c,
            info,
            j => Sub(Types.Substitute(f.Parameters[j].Type, own)),
            j => f.Parameters[j].Mut,
            j => Default(f.Declaration!.Parameters[j].Default, owners[f.Declared]),
            cConvention: false,
            owned: false);
        var result = CallOn(f, receiver, receiverType, arguments, own);
        if (Fails(f))
        {
            fn.Emit($"call void {RuntimeFunction("FailRaised")}({Site(c.Line)})"); // U72: before the result, which the method left unmade, is read
        }

        return result;
    }

    /// <summary>
    /// K7: a call of the method on an instance held by a value of <paramref name="receiverType"/>, the instance first, with its table
    /// where the method's class has a base or derived classes. A <c>virtual</c> method called through a value that can be an instance of
    /// a derived class runs what the table of the instance's class holds (K6, A9); every other call is direct.
    /// </summary>
    private string CallOn(FunctionSymbol f, string receiver, ClassType receiverType, IEnumerable<string> arguments, IReadOnlyDictionary<TypeParameterSymbol, KurzType>? own = null)
    {
        var self = $"ptr {receiver}";
        var callee = Instance(f, own ?? NoMap);
        if (Related(f.Owner!))
        {
            var pair = Layout.Fat(receiverType.Symbol) ? receiver : Pair(receiver, Table(receiverType.Symbol));
            self = $"%kz.obj {pair}";
            if (f.IsVirtual && Layout.Fat(receiverType.Symbol))
            {
                var root = Root(f);
                var slot = MethodSlots + Slots(root.Owner!).IndexOf(root);
                var table = fn.Value($"extractvalue %kz.obj {pair}, 1");
                callee = fn.Value($"load ptr, ptr {fn.Value($"getelementptr ptr, ptr {table}, i64 {Number(slot)}")}");
            }
        }

        var result = Sub(Types.Substitute(f.ReturnType, own ?? NoMap));
        var call = $"call {Ir(result)} {callee}({string.Join(", ", arguments.Prepend(self))})";
        return Types.IsVoid(result) ? Emitted(call) : fn.Value(call);
    }

    /// <summary>Whether an actor of the program implements an interface (U1), so that the text of a value can be a message that waits (<see cref="TextFunction"/>).</summary>
    private bool SitesTexts => sitesTexts ??= units.Any(u => u.Model.Classes.Any(c => c.IsActor && c.Interfaces.Count > 0));

    private bool? sitesTexts;

    // the place the function of a type's text read at its start (TextFunction), null in the code of a statement, which knows its line
    private string? textPlace;

    /// <summary>U1: the place of the call that follows stored in the thread's site (<see cref="FaceSite"/>): that of the line, and in the function of a type's text the one its caller stored.</summary>
    private void StorePlace(int line)
    {
        if (textPlace is { } held)
        {
            fn.Emit($"store {{ %kz.str, i32 }} {held}, ptr {FaceSite()}");
            return;
        }

        var place = Placed(line);
        fn.Emit($"store %kz.str {StringValue(place.File)}, ptr {FaceSite()}");
        fn.Emit($"store i32 {Number(place.Line)}, ptr {fn.Value($"getelementptr {{ %kz.str, i32 }}, ptr {FaceSite()}, i32 0, i32 1")}");
    }

    /// <summary>
    /// A4, U20: the text of a value by the function of the module for its type, which every statement that shows such a value calls. In a program
    /// with an actor that implements an interface the call stores its place first, as a call through that interface does, and the function
    /// reads it at its start and stores it again before each call it makes, since a <c>Text()</c> it ran may have called through an interface
    /// too: a crash of an actor whose <c>Text()</c> the function calls is one of the statement that waits, whichever needed the function first
    /// (issue K1137).
    /// </summary>
    private string TextFunction(string value, KurzType type, int line, Action body)
    {
        var name = Helper($"text.{Lower.Mangle(type)}", "%kz.str", [Ir(type)], () =>
        {
            textPlace = SitesTexts ? fn.Value($"load {{ %kz.str, i32 }}, ptr {FaceSite()}") : null;
            body();
        });
        if (SitesTexts)
        {
            StorePlace(line);
        }

        return fn.Value($"call %kz.str {name}({Ir(type)} {value})");
    }

    /// <summary>
    /// K6, K7: a call of the interface's method on a value of it: the instance's address first, then the arguments, to what the slot of
    /// the method holds in the instance's class's table for the interface (<see cref="InterfaceSlot"/>), as Rust calls through a
    /// <c>dyn Trait</c>'s vtable.
    /// </summary>
    private string CallThrough(FunctionSymbol method, string value, InterfaceSymbol face, IEnumerable<string> arguments, int line)
    {
        if (face.ByActor)
        {
            // U1: an actor implements the interface, whose slot builds a message that names the call's place, for `call-timeout`,
            // `actor-gone` and the wait's line (U4, U37), read from the thread's site the call stores first (`ActorSlot`)
            StorePlace(line);
        }

        var slot = MethodSlots + face.Methods.IndexOf(method);
        var table = fn.Value($"extractvalue %kz.obj {value}, 1");
        var callee = fn.Value($"load ptr, ptr {fn.Value($"getelementptr ptr, ptr {table}, i64 {Number(slot)}")}");
        var self = $"ptr {fn.Value($"extractvalue %kz.obj {value}, 0")}";
        var result = Sub(method.ReturnType);
        var call = $"call {Ir(result)} {callee}({string.Join(", ", arguments.Prepend(self))})";
        return Types.IsVoid(result) ? Emitted(call) : fn.Value(call);
    }

    /// <summary>
    /// A5, A9: the text of an instance, which its <c>Text()</c> gives, the override of the instance's class where it is <c>virtual</c>; the
    /// caller holds a count of it. In the text of a thrown value an instance held as a class with none has the text of its own class, or
    /// that class's name (O7, <see cref="ClassText"/>).
    /// </summary>
    private string InstanceText(string value, ClassType type) =>
        type.Symbol.TextMethod is { } text ? CallOn(text, value, type, [])
        : namesClasses ? ClassText(value, type)
        : throw new InvalidOperationException($"`{type}` has no `Text()`: `no-text`, which the checker reports (A4)");

    /// <summary> O7: the text a thrown value gives an instance held as a class with no <c>Text()</c>: what the <c>Text()</c> of the
    /// instance's own class gives, its own or the nearest base's, found when the program runs, as C#'s virtual <c>ToString()</c> is, and
    /// where that class's chain declares none, the bare name of the instance's own class, a literal, which no count holds. Where a class
    /// derives from the value's, the table the value carries is compared with the table of each class of the program that derives from it,
    /// as <see cref="FaceArm"/> searches.
    /// </summary>
    private string ClassText(string value, ClassType type)
    {
        var symbol = type.Symbol;
        var name = NameValue(symbol.Name);
        if (!Layout.Fat(symbol))
        {
            return name;
        }

        var table = fn.Value($"extractvalue %kz.obj {value}, 1");
        var derived = Model.Classes.Where(c => !ReferenceEquals(c, symbol) && c.HasBaseOrIs(symbol)).ToList();
        foreach (var named in derived.Where(c => c.TextMethod is null))
        {
            name = fn.Value($"select i1 {fn.Value($"icmp eq ptr {table}, {Table(named)}")}, %kz.str {NameValue(named.Name)}, %kz.str {name}");
        }

        var texted = derived.Where(c => c.TextMethod is not null).ToList();
        if (texted.Count == 0)
        {
            return name;
        }

        // each class whose chain declares a `Text()` below the value's: its call on the branch the instance's table takes, the name on the rest
        var made = fn.Alloca("%kz.str", "thrown");
        var done = fn.Label("thrown");
        fn.Emit($"store %kz.str {name}, ptr {made}");
        foreach (var own in texted)
        {
            var call = fn.Label("own");
            var next = fn.Label("next");
            fn.CondBranch(fn.Value($"icmp eq ptr {table}, {Table(own)}"), call, next);
            fn.Block(call);
            fn.Emit($"store %kz.str {CallOn(own.TextMethod!, value, type, [])}, ptr {made}");
            fn.Branch(done);
            fn.Block(next);
        }

        fn.Block(done);
        return fn.Value($"load %kz.str, ptr {made}");
    }

    /// <summary> O7: the text a thrown value gives an instance held as an interface that declares no <c>Text()</c>, that of a thrown class
    /// instance: what the <c>Text()</c> of the instance's own class gives, its own or the nearest base's, found when the program runs, and
    /// where that class's chain declares none, the bare name of the class, a literal, which no count holds. The table a value of the
    /// interface carries is its instance's class's own for the interface, so the class is found as <see cref="FaceArm"/> finds it: the table
    /// is compared with the one for the interface of each class of the program that implements it.
    /// </summary>
    private string FaceText(string value, InterfaceSymbol face)
    {
        var address = fn.Value($"extractvalue %kz.obj {value}, 0");
        var table = fn.Value($"extractvalue %kz.obj {value}, 1");
        if (Model.Classes.FirstOrDefault(c => c.IsGeneric && c.Implements(face)) is { } generic)
        {
            // as in FaceArm: no walk here finds every instance of a generic class (T19)
            throw new NotSupportedException($"the text of a thrown value of the interface `{face.Name}`, which the generic class `{generic.Name}` implements (O7, T19)");
        }

        var made = fn.Alloca("%kz.str", "thrown");
        var done = fn.Label("thrown");
        foreach (var symbol in Model.Classes.Where(c => c.Implements(face)))
        {
            var own = fn.Label("own");
            var next = fn.Label("next");
            fn.CondBranch(fn.Value($"icmp eq ptr {table}, {InterfaceTable(symbol, face)}"), own, next);
            fn.Block(own);
            var text = symbol.TextMethod is { } method ? CallOn(method, Layout.Fat(symbol) ? Pair(address, Table(symbol)) : address, new ClassType(symbol), []) : NameValue(symbol.Name);
            fn.Emit($"store %kz.str {text}, ptr {made}");
            fn.Branch(done);
            fn.Block(next);
        }

        fn.Unreachable(); // the table is the one of a class of the program that implements the interface
        fn.Block(done);
        return fn.Value($"load %kz.str, ptr {made}");
    }

    /// <summary>One more strong count of an instance.</summary>
    private string RetainInstance() => Helper("retain.instance", "void", ["ptr"], () =>
    {
        fn.Emit($"store i64 {fn.Value($"add i64 {fn.Value("load i64, ptr %a0")}, 1")}, ptr %a0");
        fn.Return(null);
    });

    /// <summary> One strong count less of an instance of the class. The last puts the instance on its class's work list, linked
    /// through its strong count, which is no count from there on, and, unless a release is already working the lists off, works
    /// them off (<see cref="EmitDrain"/>): so an instance freed while another one's fields are let go of waits on its list instead
    /// of being freed inside that release, and a chain of any length is freed with no deeper stack than the nesting of the types
    /// in it.
    /// </summary>
    private string ReleaseInstance(ClassSymbol symbol) => Helper($"release.class.{symbol.Linked}", "void", ["ptr"], () =>
    {
        var list = WorkList($"class.{symbol.Linked}", () => DropInstance(symbol));
        var strong = fn.Value($"sub i64 {fn.Value("load i64, ptr %a0")}, 1");
        fn.Emit($"store i64 {strong}, ptr %a0");
        var last = fn.Label("last");
        var held = fn.Label("held");
        fn.CondBranch(fn.Value($"icmp eq i64 {strong}, 0"), last, held);
        fn.Block(last);
        Enlist(list);
        fn.Block(held);
        fn.Return(null);
    });

    /// <summary>
    /// The number among <see cref="released"/> of the work list of the values the helper <paramref name="drop"/> makes ends, a global of the
    /// thread's own, which <see cref="EmitDrain"/> works off; the flag of a release under way and the bits of the lists that hold a value,
    /// which every list shares, are declared once, by <see cref="EmitDrain"/>.
    /// </summary>
    private int WorkList(string name, Func<string> drop)
    {
        var list = $"@\"pending.{Lower.InName(name)}\"";
        module.Global($"{list} = internal thread_local(localexec) global ptr null");
        released.Add((drop(), list));
        return released.Count - 1;
    }

    /// <summary>The place of the 64 bits of <c>kz.waiting</c> among which the bit of the work list of the number given stands.</summary>
    private string WaitingWord(int list) => list < 64 ? "@\"kz.waiting\"" : fn.Value($"getelementptr i64, ptr @\"kz.waiting\", i64 {Number(list / 64)}");

    /// <summary>
    /// In a release helper, the value <c>%a0</c> whose last count was let go of put on its work list, linked through that count at its
    /// start, which is no count from there on, the list's bit set, by which the drain finds it, and, unless a release is already working
    /// the lists off, the lists worked off (<see cref="EmitDrain"/>); then the return.
    /// </summary>
    private void Enlist(int list)
    {
        var head = released[list].List;
        fn.Emit($"store ptr {fn.Value($"load ptr, ptr {head}")}, ptr %a0");
        fn.Emit($"store ptr %a0, ptr {head}");
        var word = WaitingWord(list);
        fn.Emit($"store i64 {fn.Value($"or i64 {fn.Value($"load i64, ptr {word}")}, {Number(1L << (list % 64))}")}, ptr {word}");
        var drain = fn.Label("drain");
        var waits = fn.Label("waits");
        fn.CondBranch(fn.Value("load i1, ptr @\"kz.releasing\""), waits, drain);
        fn.Block(drain);
        fn.Emit("store i1 true, ptr @\"kz.releasing\"");
        fn.Emit("call void @\"kz.drain\"()");
        fn.Emit("store i1 false, ptr @\"kz.releasing\"");
        fn.Return(null);
        fn.Block(waits);
        fn.Return(null);
    }

    /// <summary> In a release helper that may run outside a release under way: <paramref name="walk"/>, which lets go of several
    /// values, with the work lists held, so that each value whose last count it lets go of waits on its list, and then, unless a
    /// release was already under way, the lists worked off (<see cref="EmitDrain"/>): the values end in the order of their lists, as
    /// they do inside a release, not each one at its last count (R1).
    /// </summary>
    private void Hold(Action walk)
    {
        holds = true;
        var under = fn.Value("load i1, ptr @\"kz.releasing\"");
        fn.Emit("store i1 true, ptr @\"kz.releasing\"");
        walk();
        var drain = fn.Label("held.drain");
        var done = fn.Label("held.done");
        fn.CondBranch(under, done, drain);
        fn.Block(drain);
        fn.Emit("call void @\"kz.drain\"()");
        fn.Emit("store i1 false, ptr @\"kz.releasing\"");
        fn.Branch(done);
        fn.Block(done);
    }

    /// <summary>
    /// R3: one more weak count of the block a <c>weak</c> reference points at, none for <c>null</c>, as Rust's <c>Weak::clone</c>
    /// counts: the block stays while a weak reference to it is held, for the reference's read to find its strong count.
    /// </summary>
    private string RetainWeak() => Helper("retain.weak", "void", ["ptr"], () =>
    {
        var count = fn.Label("count");
        var none = fn.Label("none");
        fn.CondBranch(fn.Value("icmp eq ptr %a0, null"), none, count);
        fn.Block(count);
        var weak = fn.Value("getelementptr i64, ptr %a0, i64 1");
        fn.Emit($"store i64 {fn.Value($"add i64 {fn.Value($"load i64, ptr {weak}")}, 1")}, ptr {weak}");
        fn.Return(null);
        fn.Block(none);
        fn.Return(null);
    });

    /// <summary>
    /// R3: one weak count less of the block of an instance of the class, none for <c>null</c>; the last frees the block, whose
    /// instance was ended when its last strong count went, as Rust's <c>Weak</c> drops (section 3).
    /// </summary>
    private string ReleaseWeak(ClassSymbol symbol) => Helper($"release.weak.{symbol.Linked}", "void", ["ptr"], () =>
    {
        var count = fn.Label("count");
        var none = fn.Label("none");
        fn.CondBranch(fn.Value("icmp eq ptr %a0, null"), none, count);
        fn.Block(count);
        var weakCount = WeakCount(symbol, "%a0");
        var weak = fn.Value($"sub i64 {fn.Value($"load i64, ptr {weakCount}")}, 1");
        fn.Emit($"store i64 {weak}, ptr {weakCount}");
        var free = fn.Label("free");
        fn.CondBranch(fn.Value($"icmp eq i64 {weak}, 0"), free, none);
        fn.Block(free);
        FreeInstance(symbol);
        fn.Block(none);
        fn.Return(null);
    });

    /// <summary> R3: the read of a <c>weak</c> place, a strong <c>T?</c> that holds its target to the end of the statement: one more
    /// strong count where the target lives, and <c>null</c> where the reference is <c>null</c> or its target's strong count is 0, as
    /// Rust's <c>Weak::upgrade</c>. A target on its class's work list is never read here: no code of the program runs while the lists
    /// are worked off (<see cref="EmitDrain"/>).
    /// </summary>
    private string Upgrade(string value, WeakRefType type) => Temp(Upgraded(value, type), Types.Read(type));

    /// <summary>R3: the strong <c>T?</c> a <c>weak</c> reference reads as (<see cref="Upgrade"/>), whose count the caller holds; with K6 the table goes with the address.</summary>
    private string Upgraded(string value, WeakRefType type)
    {
        if (Layout.Fat(type.Target.Symbol))
        {
            return fn.Value($"insertvalue %kz.obj {value}, ptr {Upgraded(fn.Value($"extractvalue %kz.obj {value}, 0"))}, 0");
        }

        return Upgraded(value);
    }

    private string Upgraded(string value)
    {
        var name = Helper("upgrade.instance", "ptr", ["ptr"], () =>
        {
            var load = fn.Label("load");
            var none = fn.Label("none");
            fn.CondBranch(fn.Value("icmp eq ptr %a0, null"), none, load);
            fn.Block(load);
            var strong = fn.Value("load i64, ptr %a0");
            var live = fn.Label("live");
            fn.CondBranch(fn.Value($"icmp eq i64 {strong}, 0"), none, live);
            fn.Block(live);
            fn.Emit($"store i64 {fn.Value($"add i64 {strong}, 1")}, ptr %a0");
            fn.Return("ptr %a0");
            fn.Block(none);
            fn.Return("ptr null");
        });
        return fn.Value($"call ptr {name}(ptr {value})");
    }

    /// <summary>R3, D3: the address of the instance a <c>weak</c> reference reaches, null where it is <c>null</c> or its target's strong count is 0, with no count of it, for a comparison that runs no code.</summary>
    private string Reached(string value, WeakRefType type)
    {
        var name = Helper("reached.instance", "ptr", ["ptr"], () =>
        {
            var load = fn.Label("load");
            var none = fn.Label("none");
            fn.CondBranch(fn.Value("icmp eq ptr %a0, null"), none, load);
            fn.Block(load);
            var gone = fn.Value($"icmp eq i64 {fn.Value("load i64, ptr %a0")}, 0");
            fn.Return($"ptr {fn.Value($"select i1 {gone}, ptr null, ptr %a0")}");
            fn.Block(none);
            fn.Return("ptr null");
        });
        return fn.Value($"call ptr {name}(ptr {Address(value, type.Target.Symbol)})");
    }

    /// <summary>
    /// R3: a <c>T</c>, a <c>T?</c> or <c>null</c> where a <c>weak T?</c> stands, with a weak count of its own. With
    /// <paramref name="owned"/> the strong count the value came with goes back to the region, which lets go of it at the end of the
    /// statement, so that a temporary target lives as long as R3 says, and the place holds the weak count; else the value is borrowed,
    /// and the region lets go of the weak count, as a callee borrows its arguments for the call.
    /// </summary>
    private string Weaken(string value, KurzType from, WeakRefType to, bool owned)
    {
        if (from is NullType)
        {
            return Layout.Fat(to.Target.Symbol) ? "zeroinitializer" : "null";
        }

        // a `T` or a `T?`, whose class is the target's or derived from it (K6): its address, and the pair with its table where the
        // target's class has derived classes
        var symbol = ((ClassType)(Types.NonNull(from) ?? from)).Symbol;
        var address = Address(value, symbol);
        fn.Emit($"call void {RetainWeak()}(ptr {address})");
        var weak = Layout.Fat(to.Target.Symbol) && !Layout.Fat(symbol) ? Pair(address, Table(symbol)) : value;
        Temp(owned ? value : weak, owned ? from : to);
        return weak;
    }

    /// <summary>
    /// K6: one strong count less of an instance held through a value of a class with derived classes: the release of the instance's
    /// class, which its table holds.
    /// </summary>
    private void ReleaseThroughTable(string value)
    {
        var table = fn.Value($"extractvalue %kz.obj {value}, 1");
        fn.Emit($"call void {fn.Value($"load ptr, ptr {table}")}(ptr {fn.Value($"extractvalue %kz.obj {value}, 0")})");
    }

    /// <summary>R3 with K6: one weak count less of the block a <c>weak</c> reference of a class with derived classes points at, none for <c>null</c>, by the weak release of the instance's class, which its table holds.</summary>
    private string ReleaseWeakThroughTable() => Helper("release.weak.instance", "void", ["%kz.obj"], () =>
    {
        var count = fn.Label("count");
        var none = fn.Label("none");
        var address = fn.Value("extractvalue %kz.obj %a0, 0");
        fn.CondBranch(fn.Value($"icmp eq ptr {address}, null"), none, count);
        fn.Block(count);
        var slot = fn.Value($"getelementptr ptr, ptr {fn.Value("extractvalue %kz.obj %a0, 1")}, i64 1");
        fn.Emit($"call void {fn.Value($"load ptr, ptr {slot}")}(ptr {address})");
        fn.Return(null);
        fn.Block(none);
        fn.Return(null);
    });

    /// <summary>
    /// K13: <c>==</c> on two values of a class with derived classes: false where the instances' classes differ, which their tables tell,
    /// else the equality of that class, which its table holds (<see cref="ClassEqual"/>).
    /// </summary>
    private string EqualThroughTable(string left, string right, ClassSymbol symbol)
    {
        comparedThroughTable.Add(symbol);
        return EqualPairs(left, right);
    }

    /// <summary>K13: <c>==</c> on two pairs of an instance and its class's table, for the class or for an interface: false where the tables differ, else the equality in the table.</summary>
    private string EqualPairs(string left, string right)
    {
        var name = Helper("equal.instance", "i1", ["%kz.obj", "%kz.obj"], () =>
        {
            var table = fn.Value("extractvalue %kz.obj %a0, 1");
            var same = fn.Label("same");
            var differ = fn.Label("differ");
            fn.CondBranch(fn.Value($"icmp eq ptr {table}, {fn.Value("extractvalue %kz.obj %a1, 1")}"), same, differ);
            fn.Block(differ);
            fn.Return("i1 false");
            fn.Block(same);
            var slot = fn.Value($"load ptr, ptr {fn.Value($"getelementptr ptr, ptr {table}, i64 2")}");
            fn.Return($"i1 {fn.Value($"call i1 {slot}(ptr {fn.Value("extractvalue %kz.obj %a0, 0")}, ptr {fn.Value("extractvalue %kz.obj %a1, 0")})")}");
        });
        return fn.Value($"call i1 {name}(%kz.obj {left}, %kz.obj {right})");
    }

    /// <summary>K13 with M9: the hash of a key of a class with derived classes, by the hash of the instance's class, which its table holds (<see cref="ClassHash"/>).</summary>
    private string HashThroughTable(string block, string key, ClassSymbol symbol)
    {
        hashedThroughTable.Add(symbol);
        return HashPair(block, key);
    }

    /// <summary>K13 with M9: the hash of a key that is a pair of an instance and its class's table, for the class or for an interface, by the hash in the table.</summary>
    private string HashPair(string block, string key)
    {
        var name = Helper("hash.instance", "i64", ["ptr", "%kz.obj"], () =>
        {
            var slot = fn.Value($"load ptr, ptr {fn.Value($"getelementptr ptr, ptr {fn.Value("extractvalue %kz.obj %a1, 1")}, i64 3")}");
            fn.Return($"i64 {fn.Value($"call i64 {slot}(ptr %a0, ptr {fn.Value("extractvalue %kz.obj %a1, 0")})")}");
        });
        return fn.Value($"call i64 {name}(ptr {block}, %kz.obj {key})");
    }

    /// <summary>
    /// K6: the helpers and methods a table of each class the program names holds, made while functions are still emitted: the release,
    /// the weak release and the method each <c>virtual</c> slot runs (<see cref="Implementation"/>).
    /// </summary>
    private void PrepareTable(ClassSymbol symbol)
    {
        ReleaseInstance(symbol);
        WeakSlot(symbol);
        if (symbol.Base is { } b)
        {
            Table(b); // the link: a class test walks from the instance's class through its bases (C4, K6)
        }

        foreach (var slot in Slots(symbol))
        {
            _ = slot is FunctionSymbol root ? Instance(Implementation(symbol, root), NoMap) : InterfaceTable(symbol, (InterfaceSymbol)slot);
        }
    }

    /// <summary>K6: the helpers and methods the class's table for the interface holds, made while functions are still emitted.</summary>
    private void PrepareInterfaceTable(ClassSymbol symbol, InterfaceSymbol face)
    {
        if (symbol.IsActor)
        {
            // U1: an actor's block for the interface, and a message for each method (`ActorAsInterface`, `ActorSlot`), built at the line
            // that names the interface after the actor's name, the line the checker reports the crossing at, which the functions the
            // slots queue carry, as a queued function carries the line that queued it (`Emitter.cs`)
            var outer = origin;
            origin = symbol.Declaration.Bases.FirstOrDefault(b => b.Type is NamedType n && n.Name == face.Name)?.Line ?? symbol.Line;
            ReleaseActorBox();
            foreach (var method in face.Methods)
            {
                ActorSlot(symbol, face, method);
            }

            origin = outer;
            return;
        }

        ReleaseInstance(symbol);
        WeakSlot(symbol);
        if (Related(symbol))
        {
            Table(symbol); // the link: a class test reads the instance's class from the table for the interface (C4, K6)
        }

        foreach (var method in face.Methods)
        {
            InterfaceSlot(symbol, face, method);
        }
    }

    /// <summary>
    /// K13: the equality and the hash in the table of each class the program names, where <c>==</c> or a map's key reads a base of the
    /// class through the table, and U12: its copy, where a copy does; returns whether it made one not made before, which can name more
    /// functions.
    /// </summary>
    private bool TableFacets(HashSet<string> made)
    {
        var more = false;
        foreach (var symbol in tabled.ToList())
        {
            if (symbol.Chain.Any(comparedThroughTable.Contains) && made.Add($"equal {symbol.Linked}"))
            {
                ClassEqual(symbol);
                more = true;
            }

            if (symbol.Chain.Any(hashedThroughTable.Contains) && made.Add($"hash {symbol.Linked}"))
            {
                ClassHash(symbol);
                more = true;
            }

            if (symbol.Chain.Any(copiedThroughTable.Contains) && made.Add($"copy {symbol.Linked}"))
            {
                CopyClass(symbol);
                more = true;
            }
        }

        foreach (var (symbol, face) in interfaceTabled.ToList())
        {
            if (symbol.IsActor)
            {
                // U1: an actor's block compares and hashes by its reference (`ActorBoxEqual`, `ActorBoxHash`), made while functions are
                // still emitted, as a class's equality is
                if (comparedThroughInterface.Contains(face) && made.Add("equal actor box"))
                {
                    ActorBoxEqual();
                    more = true;
                }

                if (hashedThroughInterface.Contains(face) && made.Add("hash actor box"))
                {
                    ActorBoxHash();
                    more = true;
                }

                continue;
            }

            if (comparedThroughInterface.Contains(face) && made.Add($"equal {symbol.Linked}"))
            {
                ClassEqual(symbol);
                more = true;
            }

            if (hashedThroughInterface.Contains(face) && made.Add($"hash {symbol.Linked}"))
            {
                ClassHash(symbol);
                more = true;
            }
        }

        return more;
    }

    /// <summary>
    /// K6, K13: the table of each class the program names, a constant array of addresses: the release of an instance, its weak
    /// release, its equality where `==` reads a base of the class through the table and its hash where a map's key does, else null,
    /// the table of its base, null for a class with none, its copy where a copy reads a base of the class through the table, else null
    /// (U12), and the method each <c>virtual</c> slot runs, the base's slots first, so that a base's slot has one place in every derived
    /// class's table; and of each class's table for an interface, the same four, the class's own table where the class has a base or
    /// derived classes, else null, then null, since no copy reads an interface's value (U12), then its methods. Emitted after the last
    /// function, when every use is known.
    /// </summary>
    private void EmitTables()
    {
        foreach (var symbol in tabled)
        {
            var compared = symbol.Chain.Any(comparedThroughTable.Contains);
            var hashed = symbol.Chain.Any(hashedThroughTable.Contains);
            var entries = new List<string>
            {
                ReleaseInstance(symbol),
                WeakSlot(symbol),
                compared ? ClassEqual(symbol) : "null",
                hashed ? ClassHash(symbol) : "null",
                symbol.Base is { } b ? Table(b) : "null",
                symbol.Chain.Any(copiedThroughTable.Contains) ? CopyClass(symbol) : "null",
            };
            entries.AddRange(Slots(symbol).Select(slot => slot is FunctionSymbol root ? Instance(Implementation(symbol, root), NoMap) : InterfaceTable(symbol, (InterfaceSymbol)slot)));
            module.Global($"{Table(symbol)} = internal constant [{Number(entries.Count)} x ptr] [{string.Join(", ", entries.Select(e => "ptr " + e))}]");
        }

        foreach (var (symbol, face) in interfaceTabled)
        {
            if (symbol.IsActor)
            {
                // U1: an actor's table for the interface: its block's release and weak release, the equality and the hash of its reference (assumed: the
                // mechanism), null for the link a class's arm reads, which so answers false for an actor's table (`ClassArm`, `Descends`), an arm of another interface finding the actor's
                // table by `FaceArm`'s search of the implementers, and null for the copy, since `CrossingOf` refuses every value of an interface, which no word makes cross, so that no
                // copy reads it, as a class's table for an interface holds null there, then a message for each method (`ActorSlot`)
                List<string> actorEntries =
                [
                    ReleaseActorBox(),
                    ReleaseWeakActorBox(),
                    comparedThroughInterface.Contains(face) ? ActorBoxEqual() : "null",
                    hashedThroughInterface.Contains(face) ? ActorBoxHash() : "null",
                    "null",
                    "null",
                    .. face.Methods.Select(method => ActorSlot(symbol, face, method)),
                ];
                module.Global($"{InterfaceTable(symbol, face)} = internal constant [{Number(actorEntries.Count)} x ptr] [{string.Join(", ", actorEntries.Select(e => "ptr " + e))}]");
                continue;
            }

            var entries = new List<string>
            {
                ReleaseInstance(symbol),
                WeakSlot(symbol),
                comparedThroughInterface.Contains(face) ? ClassEqual(symbol) : "null",
                hashedThroughInterface.Contains(face) ? ClassHash(symbol) : "null",
                Related(symbol) ? Table(symbol) : "null",
                "null", // U12: no copy reads an interface's value, which no word makes cross
            };
            entries.AddRange(face.Methods.Select(method => InterfaceSlot(symbol, face, method)));
            module.Global($"{InterfaceTable(symbol, face)} = internal constant [{Number(entries.Count)} x ptr] [{string.Join(", ", entries.Select(e => "ptr " + e))}]");
        }
    }

    /// <summary>
    /// The end of an instance whose last strong count was let go of: its fields let go of in their order, as Rust drops them, those
    /// that put a value on a work list in the reverse order, which ends those values in the fields' order (<see cref="ReleaseInOrder"/>),
    /// and then the weak count all the strong ones held, whose last frees the block, as Rust's <c>Rc</c> and <c>Weak</c> do (section 3); the
    /// block of a class whose blocks hold no weak count is freed at once (<see cref="Layout.CountsWeak"/>).
    /// </summary>
    private string DropInstance(ClassSymbol symbol) => Helper($"drop.class.{symbol.Linked}", "void", ["ptr"], () =>
    {
        var types = symbol.Fields.Select(f => f.Type).ToList();
        ReleaseInOrder(types, i => fn.Value($"load {Ir(types[i])}, ptr {InstanceFieldPointer(symbol, "%a0", i)}"));

        if (!layout.CountsWeak(symbol))
        {
            FreeInstance(symbol);
            return;
        }

        var weakCount = WeakCount(symbol, "%a0");
        var weak = fn.Value($"sub i64 {fn.Value($"load i64, ptr {weakCount}")}, 1");
        fn.Emit($"store i64 {weak}, ptr {weakCount}");
        var free = fn.Label("free");
        var held = fn.Label("held");
        fn.CondBranch(fn.Value($"icmp eq i64 {weak}, 0"), free, held);
        fn.Block(free);
        FreeInstance(symbol);
        fn.Block(held);
        fn.Return(null);
    });

    /// <summary>In a helper over the block <c>%a0</c> of an instance of the class, the block given back to <c>Free</c> with its size, then the return.</summary>
    private void FreeInstance(ClassSymbol symbol)
    {
        var end = fn.Value($"getelementptr {layout.ClassBlock(symbol)}, ptr null, i32 1");
        fn.Emit($"call void {StdFunction("Free")}(ptr %a0, i64 {fn.Value($"ptrtoint ptr {end} to i64")})");
        fn.Return(null);
    }

    /// <summary>
    /// The function that works the lists off: each instance on a class's list, each block on its family's, and each block of a list or a
    /// map of a chain on its type's, is taken off, its count set back to 0, and ended (<see cref="DropInstance"/>, <see cref="DropBlock"/>,
    /// <see cref="DropChained"/>), which may put more on the lists, until
    /// every list is empty. The lists are worked off in their order, round after round (R1). A list that holds a value has its bit set in
    /// <c>kz.waiting</c> (<see cref="Enlist"/>), so that the first one at or after the list worked off last, or else the first of all, is
    /// found without a read of the lists between them, in one word of bits for each 64 lists (issue K1090).
    /// Emitted after the last function, when every class whose instances are released and every family whose
    /// blocks are is known, or a helper holds the lists (<see cref="Hold"/>); it calls only the helpers made with them.
    /// </summary>
    private void EmitDrain()
    {
        // declared here, once: the first release built, a class's or a family's of blocks, builds the releases of its fields' types
        // before it is in `released`
        module.Global("@\"kz.releasing\" = internal thread_local(localexec) global i1 false");
        fn = new IrFunction("internal void @\"kz.drain\"()");
        (regions, scopes) = ([], []);
        if (released.Count > 0)
        {
            WorkOffLists();
        }

        fn.Return(null);
        emitted.Add(fn);
    }

    /// <summary>The body of <see cref="EmitDrain"/> where the program has a work list, up to its return.</summary>
    private void WorkOffLists()
    {
        var words = (released.Count + 63) / 64;
        module.Global($"@\"kz.waiting\" = internal thread_local(localexec) global [{Number(words)} x i64] zeroinitializer");
        module.Declare("declare i64 @llvm.cttz.i64(i64, i1)");
        var at = fn.Alloca("i64", "at", "0"); // the list worked off last
        var word = fn.Alloca("i64", "word");
        var bits = fn.Alloca("i64", "bits");
        var turns = fn.Alloca("i64", "turns");
        string Bits(string index) => fn.Value($"load i64, ptr {fn.Value($"getelementptr i64, ptr @\"kz.waiting\", i64 {index}")}");
        var look = fn.Label("look");
        fn.Block(look);
        var from = fn.Value($"load i64, ptr {at}");
        var own = fn.Value($"lshr i64 {from}, 6");
        fn.Emit($"store i64 {own}, ptr {word}");
        var after = fn.Value($"shl i64 -1, {fn.Value($"and i64 {from}, 63")}");
        fn.Emit($"store i64 {fn.Value($"and i64 {Bits(own)}, {after}")}, ptr {bits}");
        fn.Emit($"store i64 0, ptr {turns}");
        var test = fn.Label("test");
        var around = fn.Label("around");
        var found = fn.Label("found");
        fn.Block(test);
        var waiting = fn.Value($"load i64, ptr {bits}");
        fn.CondBranch(fn.Value($"icmp eq i64 {waiting}, 0"), around, found);
        fn.Block(around); // the words after it, then the first ones, up to its own, read whole
        var turn = fn.Value($"add i64 {fn.Value($"load i64, ptr {turns}")}, 1");
        fn.Emit($"store i64 {turn}, ptr {turns}");
        var more = fn.Label("more");
        var done = fn.Label("done");
        fn.CondBranch(fn.Value($"icmp ugt i64 {turn}, {Number(words)}"), done, more);
        fn.Block(more);
        var following = fn.Value($"urem i64 {fn.Value($"add i64 {fn.Value($"load i64, ptr {word}")}, 1")}, {Number(words)}");
        fn.Emit($"store i64 {following}, ptr {word}");
        fn.Emit($"store i64 {Bits(following)}, ptr {bits}");
        fn.Branch(test);
        fn.Block(found);
        var first = fn.Value($"call i64 @llvm.cttz.i64(i64 {waiting}, i1 true)");
        var number = fn.Value($"or i64 {fn.Value($"shl i64 {fn.Value($"load i64, ptr {word}")}, 6")}, {first}");
        fn.Emit($"store i64 {number}, ptr {at}");
        var ones = released.Select(_ => fn.Label("one")).ToList();
        var none = fn.Label("none");
        fn.Terminate($"switch i64 {number}, label %{none} [{string.Concat(ones.Select((one, i) => $" i64 {Number(i)}, label %{one}"))} ]");
        for (var i = 0; i < released.Count; i++)
        {
            var (drop, list) = released[i];
            fn.Block(ones[i]);
            var value = fn.Value($"load ptr, ptr {list}");
            var rest = fn.Value($"load ptr, ptr {value}");
            fn.Emit($"store ptr {rest}, ptr {list}");
            fn.Emit($"store i64 0, ptr {value}");
            var place = WaitingWord(i);
            var held = fn.Value($"load i64, ptr {place}");
            var cleared = fn.Value($"and i64 {held}, {Number(~(1L << (i % 64)))}");
            fn.Emit($"store i64 {fn.Value($"select i1 {fn.Value($"icmp eq ptr {rest}, null")}, i64 {cleared}, i64 {held}")}, ptr {place}");
            fn.Emit($"call void {drop}(ptr {value})");
            fn.Branch(look);
        }

        fn.Block(none);
        fn.Unreachable();
        fn.Block(done);
    }
}
