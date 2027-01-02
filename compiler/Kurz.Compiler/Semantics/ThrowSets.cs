using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary> Section 5 of the design record: what the code of a program can throw, found over the whole program. The <c>Reason</c> of an actor is the union of every type its code can throw and the runtime's
/// error type, <c>RuntimeError</c> of <c>std/</c>, which is a member of every <c>Reason</c>; the set of a <c>pub</c> function is what a call of it can raise, which the compiler lists. An actor's code is its
/// construction, its constructors and every method it declares, with what they reach: a call of a function; of a method, with every override of it and, through an interface, every implementer's method; a
/// construction of a class or of a <c>data</c> value, with the defaults and the constructors it runs; a read of a property; a call of a function value, which reaches every lambda of the program whose type
/// fits, and of a value of a C function type, which reaches every function of the C calling convention that a name gives as a value of that type (R17); the test of <c>Where</c> and the key of <c>SortBy</c>,
/// which they call (M9, X8), where another built-in call that takes a function value keeps it; the <c>Text()</c> that <c>print</c>, <c>eprint</c>, a hole of an interpolation, <c>string.Join</c> and a
/// builder's <c>Append</c>, <c>AppendLine</c> and <c>Insert</c> (X15) call on the types they make text of, and for a generic <c>data</c> type derived from such a type the text of each instantiation of it that
/// the program builds (section 5); the construction of an actor it spawns, whose throw is its crash (U3); and the code of an actor it spawns under <c>escalate</c>, whose crash passes up whole (U25). The
/// instantiations a program builds are found as Rust's monomorphization finds its instances: from the roots, the top-level code, every <c>pub</c> function, a generic one and each actor's <c>pub</c> methods
/// among them, and every test (Y5), through the type arguments each call gives, with the fixed point's edges, a lambda's in the unit that makes it, and each with no type parameter left, read again with the
/// text of each instantiation found until they grow no more. A call through an actor's reference reaches none of the callee's code, whose crash its caller gets as <c>callee-crashed</c> (U20). The text of a
/// thrown value adds nothing, since a raise while it is made ends the process (section 6), and <c>==</c>, <c>equal by</c> and a hash run no code of the program, which declares no <c>Equals</c> and no
/// <c>GetHashCode</c> (K5, K8, D16). A set is in the order of the first <c>throw</c> of each type that the code reaches, the program's file before <c>std/</c> and by line, with the runtime's type last
/// (section 5, assumed there). No build reads the sets; the tests do. The same walk is what layer 2 of section 6's deadlocks reads of what the code of an actor reaches (U56, <see cref="ActorsCode"/>): each
/// unit holds the calls through an actor's reference and the <c>spawn</c>s its own code makes, with where each receiver and argument comes from, and every edge into a function or a method where each argument
/// comes from, so that the code an actor's message runs is one definition for the sets and for the loops.
/// </summary>
public sealed partial class ThrowSets
{
    private readonly Checker program;
    private readonly Checker? std;
    private readonly bool blocks;
    private readonly IReadOnlySet<CrashPolicy>? skipped;
    private readonly IReadOnlySet<AttemptExpression>? skippedArms;
    private readonly bool reach;
    private readonly Dictionary<object, Unit> units = new(new UnitKeys());
    private readonly List<Unit> order = [];
    private KurzType? runtimeError;
    private List<(LambdaExpression Lambda, FunctionType Type, SemanticModel Model, int File)>? lambdas;
    private Dictionary<FunctionSymbol, List<FunctionSymbol>>? overrides;
    private List<DataType>? instantiations;
    private List<(object Key, Unit Unit)>? waiting;
    private Dictionary<ActorSite, Unit>? owners;

    /// <summary>
    /// The sets of the code of <paramref name="program"/>, which sees the types of <paramref name="std"/> (W1); null where the program is
    /// <c>std/</c> itself. Where <paramref name="blocks"/> does not hold, the bodies of the blocks of <c>on crash</c> are left out, as at the
    /// checker's first reading of such a program, which reads them with no <c>Reason</c> found yet (U30), and so are those of the blocks
    /// <paramref name="skipped"/> names, which reported errors at a reading whose <c>Reason</c>s may not have settled; so are the arms of
    /// the <c>else</c> of every <c>attempt</c> there, and of those <paramref name="skippedArms"/> names, for the same reasons (U46). Where
    /// <paramref name="reach"/> holds, the walk reads what the code reaches and no throw, for <see cref="ActorsCode"/>, on a program that
    /// may have reported errors: a node the checker did not record, a call that reported its own error among them, reaches nothing. Where
    /// <paramref name="pure"/> holds too, it reads for <see cref="NotPure"/> what the code reaches outside of it (F19).
    /// </summary>
    public ThrowSets(Checker program, Checker? std, bool blocks = true, IReadOnlySet<CrashPolicy>? skipped = null, IReadOnlySet<AttemptExpression>? skippedArms = null, bool reach = false, bool pure = false)
    {
        ArgumentNullException.ThrowIfNull(program);
        this.program = program;
        this.std = std;
        this.blocks = blocks;
        this.skipped = skipped;
        this.skippedArms = skippedArms;
        this.reach = reach;
        this.pure = pure;
    }

    // the runtime's error type, which only the sets read
    private KurzType RuntimeError
    {
        get
        {
            if (runtimeError is null)
            {
                var error = (std ?? program).Model.DataTypes.FirstOrDefault(d => d.Name == "RuntimeError")
                    ?? throw new InvalidOperationException("std/ declares no `RuntimeError`, the runtime's error type of section 5");
                runtimeError = new DataType(error, []);
            }

            return runtimeError;
        }
    }

    // the function of `std/` that the emitted code of `SecureRandom.Key` and `SecureRandom.Bytes` calls by its name (H11)
    private FunctionSymbol SecureBytes => (std ?? program).Model.Functions.Single(f => f.Name == "SecureBytes");

    /// <summary>
    /// Every kind of node of the tree that the walk reads, with what it can run. A kind missing here is a defect of the walk: a test holds
    /// this table to every kind the tree declares, so that a new kind cannot be added without its edge.
    /// </summary>
    public static IReadOnlyDictionary<Type, string> Kinds { get; } = new Dictionary<Type, string>
    {
        [typeof(IntegerLiteral)] = "no code",
        [typeof(RealLiteral)] = "no code",
        [typeof(UnitLiteral)] = "no code",
        [typeof(StringLiteral)] = "its holes, and the Text() of each hole's type",
        [typeof(CharLiteral)] = "no code",
        [typeof(BoolLiteral)] = "no code",
        [typeof(NullLiteral)] = "no code",
        [typeof(NameExpression)] = "a property's read",
        [typeof(ThisExpression)] = "no code",
        [typeof(MemberAccess)] = "its target, and a property's read",
        [typeof(TypeMemberAccess)] = "a property's read",
        [typeof(CallExpression)] = "its callee, its arguments, the bound of its clause and what it calls, after `?.` what the call it is read as calls; through an actor's reference none of the callee's code, and the call or the send it is, its word vouch running nothing (U56)",
        [typeof(ChainValue)] = "no code: the value of the chain before a call after `?.`, which the chain's target ran (N5)",
        [typeof(DefaultRead)] = "the default value the declaration writes for the field (T33, D11)",
        [typeof(AttributeRead)] = "the value the declaration writes for the attribute (T33, D25)",
        [typeof(ExcludedSide)] = "no code: the pass does not read it (T33)",
        [typeof(ListLiteral)] = "its items",
        [typeof(IndexExpression)] = "its target and its index",
        [typeof(UnaryExpression)] = "its operand",
        [typeof(BinaryExpression)] = "its operands",
        [typeof(ConditionalExpression)] = "its condition and its sides",
        [typeof(RangeExpression)] = "its ends",
        [typeof(LambdaExpression)] = "nothing where it is made but what its body builds: its body where a value of its type is called",
        [typeof(MatchExpression)] = "its subject and its arms",
        [typeof(WithExpression)] = "its target, its values, and the fields of the data type's body",
        [typeof(ElseExpression)] = "its call and its arms",
        [typeof(ParenthesizedExpression)] = "its inner expression",
        [typeof(SpawnExpression)] = "the actor's construction, its code under escalate or a block, and the block's body; for the loops the spawn it is, the construction being the spawned actor's code (U56)",
        [typeof(AttemptExpression)] = "nothing where it runs but what its block builds, whose throws its child's crash holds; for the loops its block, as the code that runs it (U49, U56); `retry`: no code, the checker refuses it",
        [typeof(LoopExpression)] = "its body",
        [typeof(KeywordExpression)] = "the statements of the block its use fills (J11)",
        [typeof(CachedExpression)] = "its key and its body, which runs where the cache holds no value of the key (J16)",
        [typeof(Block)] = "its statements",
        [typeof(VariableDeclaration)] = "its value",
        [typeof(AssignOrDeclare)] = "its value",
        [typeof(Assignment)] = "its place and its value",
        [typeof(ExpressionStatement)] = "its expression",
        [typeof(IfStatement)] = "its condition and its branches",
        [typeof(WhileStatement)] = "its condition and its body",
        [typeof(ForInStatement)] = "its collection, its body or its passes, and its arms",
        [typeof(MatchStatement)] = "its subject and its arms",
        [typeof(BreakStatement)] = "its value",
        [typeof(ContinueStatement)] = "no code",
        [typeof(ReturnStatement)] = "its value",
        [typeof(ThrowStatement)] = "its value, and the throw",
        [typeof(FailStatement)] = "no code: the call it ends raises callee-crashed, which the runtime's own error type covers (U72)",
        [typeof(RawBlock)] = "its body",
        [typeof(UseStatement)] = "no code",
        [typeof(SendStatement)] = "its call's arguments",
        [typeof(WithinStatement)] = "its bound, where it has one, and its body",
        [typeof(DecisionStatement)] = "no code: the runtime acts on the decision",
        [typeof(AsmStatement)] = "its operands, and the function a sym operand names",
        [typeof(ConstAssertStatement)] = "no code: the compiler reads it",
        [typeof(TestDeclaration)] = "no code where it stands: its body is the code of the test's own actor under kurz test",
        [typeof(AssertionStatement)] = "its condition, and the Text() of each side of the comparison its failure shows",
        [typeof(SnapshotStatement)] = "its value, and the Text() of it",
        [typeof(MockStatement)] = "no code: the swap is made in the tree of the test's own program (Y9)",
        [typeof(AdvanceStatement)] = "its duration",
        [typeof(RunValueDeclaration)] = "its value, which the program's start computes under kurz test (Y15)",
        [typeof(CacheDeclaration)] = "its time to live, its idle time and its bound, which the program's start reads (J16)",
        [typeof(ExternBlock)] = "no code",
        [typeof(KeywordDeclaration)] = "no code, and in no list of statements: each use is the block its template fills (J4)",
        [typeof(FunctionDeclaration)] ="no code where it stands: its body where it is called",
        [typeof(FieldDeclaration)] = "no code where it stands: its value where its type is made",
        [typeof(ConstructorDeclaration)] = "no code where it stands: its body where its class is made",
        [typeof(TypeDeclaration)] = "no code where it stands",
        [typeof(TypePattern)] = "no code",
        [typeof(ValuePattern)] = "its value",
        [typeof(ElsePattern)] = "no code",
    };

    /// <summary>The count of the units of code the walk has read: functions, constructors, lambdas and constructions.</summary>
    public int Walked => order.Count;

    /// <summary>The <c>Reason</c> of the actor (section 5): every type its code can throw, then the runtime's error type.</summary>
    public IReadOnlyList<KurzType> ReasonOf(ClassSymbol actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return actor.IsActor ? Solved(new Root(actor)) : throw new ArgumentException($"`{actor.Name}` is no actor", nameof(actor));
    }

    /// <summary>
    /// U46: the <c>Reason</c> of the <c>Crashed</c> of an <c>attempt</c> of the program's file: every type the code of its block can throw,
    /// with what that code reaches, then the runtime's error type.
    /// </summary>
    public IReadOnlyList<KurzType> ReasonOf(AttemptExpression attempt)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        return program.Model.HasAttempt(attempt) ? Solved(attempt) : throw new ArgumentException($"no `attempt` the checker read stands at line {attempt.Line}", nameof(attempt));
    }

    /// <summary>What a call of the function can raise (section 5): every type its code can throw, then the runtime's error type.</summary>
    public IReadOnlyList<KurzType> RaisedBy(FunctionSymbol function)
    {
        ArgumentNullException.ThrowIfNull(function);
        return Solved(function);
    }

    /// <summary>Each <c>pub</c> function of the program's file that has a body, its methods and those of its data types among them, by line, with what a call of it can raise.</summary>
    public IReadOnlyDictionary<FunctionSymbol, IReadOnlyList<KurzType>> PubFunctions() => Pub().ToDictionary(f => f, RaisedBy);

    // the `pub` functions of the program's file that have a body, its methods and those of its data types among them, by line
    private IEnumerable<FunctionSymbol> Pub()
    {
        var model = program.Model;
        var copies = new HashSet<FunctionSymbol>(model.Copies, ReferenceEqualityComparer.Instance);
        return model.Functions.Where(f => f.DataOwner is null && f.UnionOwner is null && !copies.Contains(f))
            .Concat(model.DataTypes.SelectMany(d => d.Methods.Values.SelectMany(list => list)))
            .Concat(model.Unions.SelectMany(u => u.Methods.Values.SelectMany(list => list))) // D24
            .Where(f => f.Declaration is { } d && (d.Modifiers & Modifiers.Pub) != 0 && (d.BlockBody is not null || d.ExpressionBody is not null))
            .Distinct()
            .OrderBy(f => f.Line);
    }

    /// <summary> Section 6, "Deadlocks", layer 2 (U56, U57): the code of each actor of the program, by its entries, the construction first, then each method it
    /// declares, with each call through an actor's reference and each <c>spawn</c> that entry's code reaches by the walk of the sets, and the origins the receiver
    /// of each, and each of its arguments, can have in the entry's terms: a call of a function or a method passes each origin of an argument to the parameter it
    /// fills, through a local without <c>mut</c> too, to the method it picks and to each of its overrides and of the methods that implement it, a data type's method
    /// taking the value it is called on first (D16), and any other edge, a lambda's or a construction's among them, passes none, which reads as no callback. A
    /// <c>spawn</c> reaches the construction of the actor it makes, whose code is that actor's, and the code under <c>escalate</c> is the child's: neither is the
    /// spawner's; a message to the name of a <c>per node</c> actor reaches its construction as a <c>spawn</c> does (U52), and its receiver is that actor, named,
    /// which passes through every edge as the actor itself does, so that in the code of its own messages, a function's and a lambda's they run among it, it reads as
    /// through <c>this</c> (U55), and the block of an <c>attempt</c> is the code of the code that runs it, which waits on it as on a call (U49) (per node 1 and
    /// attempt 1). Each entry holds too the writes of its actor's fields that its code reaches, with the origins each value can have in its terms, passed as an
    /// argument's are. The walk reads each unit once over all the actors, from the roots of the sets and every actor's code, and the reach of each unit is
    /// its own sites and writes and those of the units it runs, read again as long as one grows.
    /// </summary>
    public IReadOnlyList<ActorCode> ActorsCode()
    {
        Instantiations();
        var actors = Checkers().SelectMany(c => c.Checker.Model.Classes).Where(c => c.IsActor).ToList();
        foreach (var actor in actors)
        {
            Discover(new Root(actor));
        }

        Close();
        var direct = units.Where(u => u.Key is not Root).SelectMany(u => u.Value.Edges).Where(e => e.Runs).Select(e => e.Unit).ToHashSet(new UnitKeys());
        return actors.Select(actor => new ActorCode(actor, units[new Root(actor)].Edges.Select(e => Entry(e, direct.Contains(e.Unit))).ToList())).ToList();
    }

    /// <summary>
    /// Y9: the code that <paramref name="runs"/>, the functions of a test, reach, and each use in it of a type that one of
    /// <paramref name="mocks"/> swaps: through every edge of the sets, a message to an actor and a <c>spawn</c> among them, where a lambda
    /// counts where it is made and a function where a name gives it as a value, so that a call of a function value adds no code of its own.
    /// The members of <c>X</c> are part of it only where the code of <c>X</c> or of <c>Y</c> uses them, but for an instance of a generic
    /// class, whose code its other instances run, so that a use of it enters it all the same, and from the first use of <c>X</c>
    /// all of <c>Y</c> is.
    /// </summary>
    internal ReachedCode ReachedBy(IReadOnlyList<FunctionSymbol> runs, IReadOnlyList<Mock> mocks)
    {
        var declarations = new HashSet<Statement>(ReferenceEqualityComparer.Instance);
        var uses = new List<(Mock Mock, CodeUse Use)>();
        var entered = new HashSet<Mock>(ReferenceEqualityComparer.Instance);
        var seen = new HashSet<object>(new UnitKeys());
        var pending = new Queue<(object Key, ClassSymbol? Holder)>(runs.Select(r => ((object)r, (ClassSymbol?)null)));
        while (pending.TryDequeue(out var next))
        {
            var (key, holder) = next;
            if (!seen.Add(key))
            {
                continue;
            }

            declarations.UnionWith(DeclarationsOf(key));
            var unit = Discover(key);
            foreach (var (use, mock) in unit.Uses.SelectMany(u => mocks.Where(m => !m.Keeps(holder) && Swaps(m, u)).Select(m => (u, m))))
            {
                uses.Add((mock, use));
                if (entered.Add(mock))
                {
                    var with = mock.With.Declared;
                    foreach (var part in with.Constructors.Concat<object>(with.Methods.Values.SelectMany(list => list)).Prepend(new Construction(with)))
                    {
                        pending.Enqueue((part, with));
                    }
                }
            }

            foreach (var to in unit.Edges.Select(e => e.Unit).Where(k => k is not (Valued or Native or Root)).Concat(unit.Named).Concat(unit.Sites.Select(s => s.Method).OfType<FunctionSymbol>()))
            {
                var owner = to switch
                {
                    FunctionSymbol f => f.Owner,
                    ConstructorSymbol k => k.Owner,
                    Construction c => c.Class,
                    _ => null,
                };
                if (!mocks.Any(m => m.Of.Generic is null && ReferenceEquals(owner, m.Of) && !m.Keeps(holder)))
                {
                    pending.Enqueue((to, owner ?? (to is LambdaExpression or AttemptExpression ? holder : null)));
                }
            }
        }

        return new ReachedCode(declarations, uses);
    }

    // Y9: whether the use is one of the type the mock swaps, or one of its generic class whose type arguments the code's caller gives
    private static bool Swaps(Mock mock, CodeUse use) =>
        ReferenceEquals(use.Type, mock.Of)
        || (mock.Of.Generic is not null && ReferenceEquals(use.Type.Declared, mock.Of.Declared) && (use.Type.Generic is null || use.Type.Map.Values.Any(Open)));

    // Y9: the declarations whose code a unit is
    private static IEnumerable<Statement> DeclarationsOf(object key) => key switch
    {
        // D16: a call of a `static` method of a data type names the function it is emitted as, whose own declaration is made and stands in no source
        FunctionSymbol f => new Statement?[] { f.Declaration, f.Real?.Declaration, f.DataOwner?.Methods.Values.SelectMany(list => list).FirstOrDefault(m => ReferenceEquals(m.Real, f))?.Declaration }.OfType<Statement>(),
        ConstructorSymbol k => [k.Declaration],
        Construction c => [c.Class.Declaration],
        Made m => [m.Data.Declaration],
        Making k => [k.Use],
        _ => [],
    };

    /// <summary>Every call through an actor's reference and every <c>spawn</c> of every unit the walk read, in the order it read them.</summary>
    public IReadOnlyList<ActorSite> Sites() => order.SelectMany(u => u.Sites).ToList();

    /// <summary>Every write of a field of an actor that a unit the walk read makes, a lambda's that no code runs among them.</summary>
    public IReadOnlyList<FieldWrite> Writes() => order.SelectMany(u => u.Writes).ToList();

    /// <summary>
    /// U69: one <c>when-effect</c> at each condition of a <c>when</c> whose code does more than read, in the condition or in any code it
    /// reaches by the walk, naming what stands nearest to the condition: a write of a field of an instance, a <c>mut</c> argument or receiver
    /// among them, since a value of the code's own is no one else's, nor is an instance of a type the library keeps to itself, as the states
    /// a <c>Regex</c> makes while it reads are; what another actor, the system, a clock or a random number is asked for; a wait; and code of
    /// the C calling convention. What a block <c>raw</c> writes through a pointer is the program's own duty (R1).
    /// </summary>
    public IReadOnlyList<Diagnostic> Conditions()
    {
        var errors = new List<Diagnostic>();
        foreach (var (key, unit) in units.Where(u => u.Key is Asked).ToList())
        {
            var asked = (Asked)key;
            var met = new HashSet<Unit>(ReferenceEqualityComparer.Instance) { unit };
            var pending = new Queue<Unit>([unit]);
            while (pending.TryDequeue(out var at))
            {
                if (at.Deeds is [var (line, what), ..])
                {
                    var where = ReferenceEquals(at, unit) ? $"it {what}" : $"{at.Name}, which it reaches, {what}{(line > 0 ? $" at {program.Lined(line)}" : "")}";
                    var when = (asked.Message.Real ?? asked.Message).Declaration!.When!;
                    errors.Add(Diagnostic.Error(ErrorIds.WhenEffect, when.Line,
                        $"the condition of `{asked.Message.Owner!.Name}.{asked.Message.Name}` is asked again and again and only reads (U69): {where}; do it in the body, or let a message set a field that the condition reads"));
                    break;
                }

                foreach (var edge in at.Edges.Where(e => e.Runs && units.ContainsKey(e.Unit)))
                {
                    if (met.Add(units[edge.Unit]))
                    {
                        pending.Enqueue(units[edge.Unit]);
                    }
                }
            }
        }

        return errors.OrderBy(e => e.Line).ToList();
    }

    /// <summary> U57: every site that code outside the messages of the program's actor types reaches after <see cref="ActorsCode"/>:
    /// the top-level code, and each root of the sets that no code of an actor reaches, a <c>pub</c> function or a <c>pub</c> method of a
    /// class or a data type that only a caller outside the program could call (assumed: a reading), through every function, method
    /// and lambda they run; a method of a class, an interface or a data type that the actors' code alone calls runs in their messages, as
    /// their own methods do.
    /// </summary>
    public IReadOnlySet<ActorSite> Outside()
    {
        var inside = new HashSet<object>(new UnitKeys());
        var pending = new Queue<object>(units.Where(u => u.Key is Root).SelectMany(u => u.Value.Edges).Select(e => e.Unit).Where(k => k is not FunctionSymbol { IsStatic: true }));
        while (pending.TryDequeue(out var key))
        {
            if (inside.Add(key))
            {
                foreach (var edge in units[key].Edges.Where(e => e.Runs && !e.Crosses))
                {
                    pending.Enqueue(edge.Unit);
                }
            }
        }

        return Roots().Where(r => r is not FunctionSymbol { Owner.IsActor: true, IsStatic: false } && !inside.Contains(r))
            .SelectMany(r => units[r].Reach.Keys).ToHashSet(ReferenceEqualityComparer.Instance as IEqualityComparer<ActorSite>);
    }

    // an entry of an actor's code: its construction, or a method; a site that stands in another unit names it
    private ActorEntry Entry(Edge edge, bool direct)
    {
        var unit = units[edge.Unit];
        var sites = unit.Reach.Select(p => new ReachedSite(p.Key, ReferenceEquals(owners![p.Key], unit) ? null : owners[p.Key].Name, p.Value[0], p.Value[1..])).ToList();
        var writes = unit.Written.Select(p => new ReachedWrite(p.Key, p.Value)).ToList();
        return new ActorEntry(unit.Name, edge.Unit as FunctionSymbol, sites, writes, direct);
    }

    // each unit's reach: its own sites, then those of every unit it runs through an edge that does not cross into another actor's code (U56), each origin of the receiver and
    // of each argument passed through the edge, as long as one grows; the units were found from the callers to the callees, so the
    // reverse order reads most callees first
    private void Close()
    {
        if (owners is not null)
        {
            return;
        }

        owners = new Dictionary<ActorSite, Unit>(ReferenceEqualityComparer.Instance);
        foreach (var unit in order)
        {
            foreach (var site in unit.Sites)
            {
                unit.Reach[site] = [[site.Receiver], .. site.Arguments.Select(a => new HashSet<Origin> { a })];
                owners[site] = unit;
            }

            foreach (var write in unit.Writes)
            {
                unit.Written[write] = [write.Value];
            }
        }

        for (var grew = true; grew;)
        {
            grew = false;
            for (var i = order.Count - 1; i >= 0; i--)
            {
                var unit = order[i];
                foreach (var edge in unit.Edges.Where(e => e.Runs && !e.Crosses))
                {
                    foreach (var (site, origins) in units[edge.Unit].Reach.ToList())
                    {
                        if (!unit.Reach.TryGetValue(site, out var into))
                        {
                            unit.Reach[site] = into = origins.Select(_ => new HashSet<Origin>()).ToArray();
                        }

                        for (var k = 0; k < origins.Length; k++)
                        {
                            foreach (var origin in origins[k].ToList())
                            {
                                grew |= into[k].Add(Passed(edge, origin));
                            }
                        }
                    }

                    foreach (var (write, values) in units[edge.Unit].Written.ToList())
                    {
                        if (!unit.Written.TryGetValue(write, out var into))
                        {
                            unit.Written[write] = into = [];
                        }

                        foreach (var value in values.ToList())
                        {
                            grew |= into.Add(Passed(edge, value));
                        }
                    }
                }
            }
        }
    }

    // U57: an origin of the unit an edge reaches in the terms of the unit it leaves: a parameter takes its argument's, and the actor
    // itself, a field of it, an item of a field's list and anything else stay
    private static Origin Passed(Edge edge, Origin origin) =>
        origin.Parameter < 0 ? origin
        : edge.Arguments is { } arguments && origin.Parameter < arguments.Count ? arguments[origin.Parameter]
        : Origin.Other;

    private List<KurzType> Solved(object root)
    {
        Instantiations();
        var unit = Discover(root);
        Solve();
        var types = unit.Set.OrderBy(t => (t.File, t.Line)).Select(t => t.Type).ToList();
        types.RemoveAll(t => Types.Same(t, RuntimeError));
        types.Add(RuntimeError);
        return types;
    }

    // ---- the units and their fixed point ----------------------------------------------------------------------------------

    /// <summary>A thrown type, with the place of the first <c>throw</c> of it that the code reaches: the file, 0 for the program's and 1 for <c>std/</c>, and the line.</summary>
    private sealed record Thrown(KurzType Type, int File, int Line);

    /// <summary>
    /// An edge from a unit to a unit it runs, with the type arguments the call gives the type parameters of that unit (T19); or, where it
    /// does not run it, from a unit to a lambda it makes, which brings what the lambda builds and nothing it throws (section 5), as Rust
    /// collects a closure's instance in the instance of the function that makes it.
    /// <c>Arguments</c> says where each argument of a call of a function or a method comes from, by the callee's parameter, null where the
    /// edge passes none that the loops follow (U57); an edge that <c>Crosses</c> runs the code of another actor, the construction of one
    /// that a <c>spawn</c> makes or its code under <c>escalate</c>, which its crash brings and no loop of the spawner holds (U56).
    /// One that is not <c>Sure</c> runs a unit that the value at run time picks: a method of a <c>virtual</c> call or of one through an
    /// interface, a lambda or a function a function value may be, the text of a type the value may be (K20).
    /// </summary>
    private sealed record Edge(object Unit, IReadOnlyDictionary<TypeParameterSymbol, KurzType>? Map, bool Runs = true, IReadOnlyList<Origin>? Arguments = null, bool Crosses = false, bool Sure = true)
    {
        /// <summary>The node whose code runs the unit, which the pass of F19 alone writes down; null for a part of what a unit makes and for a copy.</summary>
        public Node? At { get; set; }
    }

    /// <summary>The code of an actor (section 5): its construction, its constructors and every method it declares.</summary>
    private sealed record Root(ClassSymbol Actor);

    /// <summary>What a construction of a class runs besides a constructor of its body: the defaults of its primary constructor and of its body's fields, and its base's construction (K7, K10).</summary>
    private sealed record Construction(ClassSymbol Class);

    /// <summary>What a construction of a <c>data</c> value runs: the defaults of its primary constructor, and the fields of its body computed (D11, D16), its base's among them.</summary>
    private sealed record Made(DataSymbol Data);

    /// <summary>A call of a function value of this type, which runs a lambda of the program whose type fits (F11).</summary>
    private sealed record Valued(FunctionType Type);

    /// <summary>A call of a value of this C function type, which runs a function of the C calling convention that a name gives as a value of that type (R17).</summary>
    private sealed record Native(CFunctionType Type);

    /// <summary>The top-level code of a file, the root actor's (O6): a root of what the program builds, as Rust's <c>main</c> is.</summary>
    private sealed record TopLevel(SemanticModel Model);

    /// <summary>Y9: the use of a keyword at the top level of a file that makes a declared name, whose code the program's start runs (J17).</summary>
    private sealed record Making(Block Use);

    /// <summary>The text of every instantiation of a generic <c>data</c> type that the program builds (section 5).</summary>
    private sealed record Each(DataSymbol Data);

    /// <summary>The condition of the clause <c>when</c> of a message (U67), a unit of its own that the message runs, so that what it reaches is read apart (U69).</summary>
    private sealed record Asked(FunctionSymbol Message);
    /// <summary>
    /// A unit of code: what it throws itself, what it runs, and the set the fixed point gives it; and the generic <c>data</c> types it
    /// builds itself, in the terms of its own type parameters, with those the fixed point gives it.
    /// </summary>
    private sealed class Unit
    {
        /// <summary>What the unit is, as a text of <c>call-loop</c> names the code a call stands in: a function's name, <c>a lambda</c>.</summary>
        public string Name { get; set; } = "";

        public List<Thrown> Own { get; } = [];

        /// <summary>The calls through an actor's reference and the <c>spawn</c>s the unit's own code makes (U56).</summary>
        public List<ActorSite> Sites { get; } = [];

        /// <summary>Each site the unit's code reaches, its own and those of the units it runs, with the origins its receiver, then each of its arguments by the parameter it fills, can have in the unit's terms (U57).</summary>
        public Dictionary<ActorSite, HashSet<Origin>[]> Reach { get; } = new(ReferenceEqualityComparer.Instance);

        /// <summary>The writes of an actor's fields the unit's own code makes (U57).</summary>
        public List<FieldWrite> Writes { get; } = [];

        /// <summary>Each write the unit's code reaches, its own and those of the units it runs, with the origins its value can have in the unit's terms (U57).</summary>
        public Dictionary<FieldWrite, HashSet<Origin>> Written { get; } = new(ReferenceEqualityComparer.Instance);

        /// <summary>What the unit's own code does besides reading, each with its line, 0 for one of the library's (U69), noted where the walk reads what code reaches.</summary>
        public List<(int Line, string What)> Deeds { get; } = [];

        /// <summary>What the unit's own code waits for, each with its line as in <see cref="Deeds"/> (K20), noted where the walk reads what code reaches.</summary>
        public List<(int Line, string What)> Waits { get; } = [];
        public List<Edge> Edges { get; } = [];

        /// <summary>Y9: the uses of a class or an actor that the unit's own code makes, read in the reach mode alone.</summary>
        public List<CodeUse> Uses { get; } = [];

        /// <summary>Y9: the code a name in the unit stands for: a function given as a value (R17), and the use that makes a declared name (J17), read in the reach mode alone.</summary>
        public List<object> Named { get; } = [];

        public List<Thrown> Set { get; } = [];

        public List<DataType> Builds { get; } = [];

        public List<DataType> Built { get; } = [];

        private Flow? flow;

        /// <summary>Where the unit's values come from, for the pass of F19 alone.</summary>
        public Flow Flow => flow ??= new Flow();
    }

    /// <summary>The keys of the units: a lambda and an <c>attempt</c> by its node, never by its text, and every other key by its own equality.</summary>
    private sealed class UnitKeys : IEqualityComparer<object>
    {
        public new bool Equals(object? x, object? y) =>
            x is LambdaExpression or AttemptExpression || y is LambdaExpression or AttemptExpression ? ReferenceEquals(x, y) : object.Equals(x, y);

        public int GetHashCode(object obj) =>
            obj is LambdaExpression or AttemptExpression ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj) : obj.GetHashCode();
    }

    private Unit Discover(object key)
    {
        if (units.TryGetValue(key, out var found))
        {
            return found;
        }

        var first = Added(key);
        Read(key, first);
        return first;
    }

    // the unit's code, and the code of every unit it reaches that no read took before
    private void Read(object key, Unit unit)
    {
        var pending = new Queue<(object Key, Unit Unit)>();
        pending.Enqueue((key, unit));
        while (pending.TryDequeue(out var next))
        {
            Scan(next.Key, next.Unit);
            foreach (var edge in next.Unit.Edges.Where(edge => !units.ContainsKey(edge.Unit)))
            {
                pending.Enqueue((edge.Unit, Added(edge.Unit)));
            }
        }
    }

    private Unit Added(object key)
    {
        var unit = new Unit();
        units[key] = unit;
        order.Add(unit);
        return unit;
    }

    /// <summary>
    /// Each unit's set made of its own throws and of the sets of the units it runs, and the generic data types it builds made of its own and
    /// of those the units it runs build, each put through each edge's type arguments, as long as a set grows. No program the checker reads
    /// reaches the bound: a thrown or a built type grows only through an edge's type arguments, and a cycle of generic calls whose type
    /// argument grows, <c>void Deep&lt;T&gt;(T x, int n)</c> calling itself with <c>[x]</c>, is the compile error
    /// <c>growing-type-argument</c> whether or not a call reaches it (T34); of a cycle through the <c>Text()</c> of a generic data type,
    /// which a text calls and no call of the program, a type nested past <see cref="ClassSymbol.NestsTooDeep"/> is in no set, and the
    /// emitter says <c>not supported</c> to the program (D16).
    /// </summary>
    private void Solve()
    {
        for (var round = 0; ; round++)
        {
            if (round > 10_000)
            {
                throw new InvalidOperationException("the throw sets did not settle: a thrown or a built type grows at each call");
            }

            var grew = false;
            foreach (var unit in order)
            {
                foreach (var thrown in unit.Own)
                {
                    grew |= Add(unit.Set, thrown);
                }

                foreach (var made in unit.Builds)
                {
                    grew |= Add(unit.Built, made);
                }

                foreach (var edge in unit.Edges)
                {
                    List<Thrown> reached = edge.Runs ? units[edge.Unit].Set.ToList() : []; // the making of a lambda throws nothing
                    foreach (var thrown in reached)
                    {
                        foreach (var one in Cases(Through(edge, thrown.Type)))
                        {
                            grew |= Add(unit.Set, thrown with { Type = one });
                        }
                    }

                    foreach (var made in units[edge.Unit].Built.ToList())
                    {
                        if (Through(edge, made) is DataType d)
                        {
                            grew |= Add(unit.Built, d);
                        }
                    }
                }
            }

            if (!grew)
            {
                return;
            }
        }
    }

    // a type of the unit an edge reaches, in the terms of the unit it leaves: the type arguments of the call put in (T19)
    private static KurzType Through(Edge edge, KurzType type) => edge.Map is null ? type : Types.Substitute(type, edge.Map);

    private static IReadOnlyList<KurzType> Cases(KurzType type) => type is UnionType u ? u.Cases : new[] { type };

    // a built type once; one with a type argument nested past the bound at which the emitter says `not supported` to a method of it is
    // left out (T19, T34)
    private static bool Add(List<DataType> built, DataType made)
    {
        if (built.Any(d => Types.Same(d, made)) || ClassSymbol.HoldsTooDeep(made))
        {
            return false;
        }

        built.Add(made);
        return true;
    }

    /// <summary> Section 5: every instantiation of a generic data type that the program builds, as Rust's monomorphization collects its
    /// instances, from the roots through the type arguments each call gives, each with no type parameter left; read before the code of
    /// any set, and read again with each text: the text of an instantiation runs code that can build more, a <c>Text()</c> of a type
    /// argument among it, so each <see cref="Each"/> unit reads the text of every instantiation as it is found, and the roots are solved
    /// again, until the list grows no more. The order of the reads does not change what the list and the sets hold, since both only grow
    /// and each <see cref="Each"/> unit has read every instantiation of its type before the method returns, so that a set does not
    /// depend on the order of the questions.
    /// </summary>
    private List<DataType> Instantiations()
    {
        if (instantiations is null)
        {
            instantiations = [];
            waiting = [];
            var roots = Roots().Select(Discover).ToList();
            var eaches = new List<(Each Key, Unit Unit, Walk Walk)>();
            var read = new List<int>(); // for each of them, how many of the instantiations it read

            // the loop ends: a text that builds a larger instantiation of the type it is read for, as a `Text()` of `Wrap<T>` that builds a
            // `Wrap<List<T>>` does (D16), builds none past the nesting at which the emitter says `not supported` to the program (`Add`,
            // `ClassSymbol.NestsTooDeep`), and the type arguments of a call grow no more than `Solve` lets them (T34)
            for (var more = true; more;)
            {
                Solve();
                foreach (var made in roots.SelectMany(root => root.Built).Where(d => !Open(d)).ToList())
                {
                    Add(instantiations, made);
                }

                foreach (var (key, unit) in waiting)
                {
                    var (model, file) = Site(((Each)key).Data);
                    eaches.Add(((Each)key, unit, new Walk(this, model, file, unit)));
                    read.Add(0);
                }

                more = false;
                waiting.Clear();
                for (var i = 0; i < eaches.Count; i++)
                {
                    for (; read[i] < instantiations.Count; read[i]++)
                    {
                        if (ReferenceEquals(instantiations[read[i]].Symbol, eaches[i].Key.Data))
                        {
                            eaches[i].Walk.TextOf(instantiations[read[i]]);
                            more = true;
                        }
                    }

                    foreach (var edge in eaches[i].Unit.Edges.ToList())
                    {
                        Discover(edge.Unit); // a unit the text reaches that no read took before, which can build more
                    }
                }

                more |= waiting.Count > 0;
            }

            waiting = null;
        }

        return instantiations;
    }

    /// <summary>Section 5, D6: the instantiations that the program builds of the generic data types that have a base, each of which a value of the base can be.</summary>
    public IReadOnlyList<DataType> Derived() => Instantiations().Where(d => d.Symbol.Base is not null).ToList();

    // the roots of what the program builds, as Rust's are `main` and its `pub` items: the top-level code and every `pub` function the
    // list holds, a generic one among them, whose instantiations with every type argument named are built whatever type argument a
    // call gives it (section 5); the list holds each actor's `pub` methods, which alone take messages (U9), so that what an actor
    // builds is built: its other methods run from its own code alone, and its construction from a `spawn` that a root reaches; and
    // each test of the file, which the build of `kurz test` runs as a function of its own (Y5), as Rust's `cargo test` builds each
    // `#[test]` function as a root of its harness, which Rust does in the test build alone, where Kurz takes the tests as roots in
    // every reading, since the checker reads every test whatever command the build is for (Y7), so that a `Reason` is one set under
    // every command
    private IEnumerable<object> Roots() => Pub().Concat(program.Model.Tests.SelectMany(program.Model.RunsOf)).Prepend<object>(new TopLevel(program.Model));

    // Y17: the `data` types whose values the generated inputs of a test hold, each made as its construction makes it, in the test's actor; none
    // for a function that is no test's
    private IEnumerable<DataType> InputsOf(FunctionSymbol f)
    {
        inputs ??= program.Model.Tests.Where(program.Model.HasInputs).Select(program.Model.TestOf).ToHashSet<FunctionSymbol>(ReferenceEqualityComparer.Instance);
        return inputs.Contains(f) ? f.Parameters.SelectMany(p => InputTypes.Reached(p.Type).Prepend(p.Type)).OfType<DataType>() : [];
    }

    private HashSet<FunctionSymbol>? inputs;

    /// <summary>
    /// T19, T34: the line of the program's file at which the earliest type is thrown that has a type argument nested past the bound of
    /// <see cref="ClassSymbol.NestsTooDeep"/>, 1 for one of <c>std/</c>, and null where none is: it is in no set, so the checker says
    /// <c>not supported</c> to the program, whether a method of it is called or not.
    /// </summary>
    public int? TooDeep { get; private set; }

    // a type once, at the earliest place that throws it
    private bool Add(List<Thrown> set, Thrown thrown)
    {
        var at = set.FindIndex(t => Types.Same(t.Type, thrown.Type));
        if (at < 0)
        {
            if (ClassSymbol.HoldsTooDeep(thrown.Type))
            {
                var line = thrown.File == 0 ? thrown.Line : 1;
                TooDeep = TooDeep is { } before && before < line ? before : line;
                return false;
            }

            set.Add(thrown);
            return true;
        }

        if ((thrown.File, thrown.Line).CompareTo((set[at].File, set[at].Line)) < 0)
        {
            set[at] = thrown;
            return true;
        }

        return false;
    }

    // ---- what each unit runs ----------------------------------------------------------------------------------------------

    private void Scan(object key, Unit unit)
    {
        unit.Name = NameOf(key);
        switch (key)
        {
            case Root { Actor.Generic: { } generic } r:
                unit.Edges.Add(new Edge(new Root(generic), r.Actor.Map)); // T19: an instance's code is its generic actor's, with the type arguments put in
                break;
            case Root r:
                unit.Edges.Add(new Edge(new Construction(r.Actor), null));
                unit.Edges.AddRange(r.Actor.Constructors.Select(k => new Edge(k, null)));
                // T33: of a message that reads its type, each copy, which is what a call of it names
                unit.Edges.AddRange(r.Actor.Methods.Values.SelectMany(list => list).SelectMany(m => Copies(m) is { Count: > 0 } copies ? copies : [m]).Select(m => new Edge(m, null)));
                break;
            case Construction c:
                {
                    var walk = WalkOf(c.Class, unit);
                    foreach (var slot in c.Class.Constructor.Where(slot => ReferenceEquals(slot.Owner, c.Class)))
                    {
                        walk.Optional(slot.Declaration.Default);
                    }

                    foreach (var field in c.Class.Fields.Where(f => f.Body is { } body && (c.Class.Declaration.Members ?? []).Any(m => ReferenceEquals(m, body))))
                    {
                        walk.Optional(field.Body!.Value);
                        if (field.Body.Value is { } value)
                        {
                            walk.Default(c.Class, field, value);
                        }
                    }

                    if (c.Class.BaseCall is { } call)
                    {
                        walk.Expression(call);
                    }
                    else if (c.Class.Base is { } b)
                    {
                        unit.Edges.Add(new Edge(new Construction(b), null));
                    }

                    break;
                }

            case ConstructorSymbol k:
                {
                    var walk = WalkOf(k.Owner, unit, making: true);
                    foreach (var parameter in k.Declaration.Parameters)
                    {
                        walk.Optional(parameter.Default);
                    }

                    foreach (var clause in k.Declaration.Contracts ?? [])
                    {
                        walk.Statement(clause.Check); // I4: a `requires` before what the constructor runs, an `ensures` at each return
                    }

                    if (k.ThisCall is { } self)
                    {
                        walk.Expression(self);
                    }
                    else
                    {
                        if (k.BaseCall is { } baseCall)
                        {
                            walk.Expression(baseCall);
                        }

                        unit.Edges.Add(new Edge(new Construction(k.Owner), null));
                    }

                    walk.Statement(k.Declaration.Body);
                    break;
                }

            case Made m:
                {
                    var (model, file) = Site(m.Data);
                    var walk = new Walk(this, model, file, unit);
                    foreach (var parameter in m.Data.Declaration.PrimaryConstructor ?? [])
                    {
                        walk.Optional(parameter.Default);
                    }

                    unit.Edges.AddRange(m.Data.Initializers.Values.Select(f => new Edge(f, null)));
                    if (m.Data.Base is { } b)
                    {
                        unit.Edges.Add(new Edge(new Made(b), null));
                    }

                    break;
                }

            case FunctionSymbol f:
                Function(f, unit);
                foreach (var made in InputsOf(f))
                {
                    unit.Edges.Add(new Edge(new Made(made.Symbol), MapOf(made)));
                    if (made.Symbol.IsGeneric)
                    {
                        unit.Builds.Add(made);
                    }
                }

                break;
            case LambdaExpression l:
                {
                    var (_, _, model, file) = Lambdas().First(x => ReferenceEquals(x.Lambda, l));
                    var walk = new Walk(this, model, file, unit, lambda: true);
                    walk.Optional(l.ExpressionBody);
                    if (l.BlockBody is { } block)
                    {
                        walk.Statement(block);
                    }

                    break;
                }

            case AttemptExpression a:
                {
                    // U46: the block's code, which its child runs; an `attempt` stands in the program's file alone, `std/` holding none
                    var block = program.Model.AttemptOf(a).Lambda;
                    var walk = new Walk(this, program.Model, 0, unit);
                    walk.Optional(block.ExpressionBody);
                    if (block.BlockBody is { } body)
                    {
                        walk.Statement(body);
                    }

                    break;
                }

            case Lone l:
                new Walk(this, l.Model, 0, unit).Expression(l.Code);
                break;
            case Valued v:
                unit.Edges.AddRange(Lambdas().Where(x => Fits(x.Type, v.Type)).Select(x => new Edge(x.Lambda, null)));
                break;
            case Native n:
                unit.Edges.AddRange(Checkers()
                    .SelectMany(c => c.Checker.Model.FunctionNames.Where(x => c.Checker.Model.HasType(x.Name) && Types.Same(c.Checker.Model.TypeOf(x.Name).Type, n.Type)))
                    .Select(x => x.Function)
                    .Distinct()
                    .Select(f => new Edge(f, null)));
                break;
            case TopLevel t:
                {
                    var walk = new Walk(this, t.Model, Checkers().First(c => ReferenceEquals(c.Checker.Model, t.Model)).File, unit);
                    foreach (var statement in t.Model.TopLevel)
                    {
                        walk.Statement(statement);
                    }

                    break;
                }

            case Making k:
                new Walk(this, program.Model, 0, unit).Statement(k.Use);
                break;
            case Each e:
                if (waiting is not null)
                {
                    waiting.Add((e, unit)); // read once every instantiation is known
                    break;
                }

                {
                    var (model, file) = Site(e.Data);
                    var walk = new Walk(this, model, file, unit);
                    foreach (var made in Instantiations().Where(d => ReferenceEquals(d.Symbol, e.Data)))
                    {
                        walk.TextOf(made);
                    }
                }

                break;
            case Asked q:
                {
                    var site = Site(q.Message)!.Value;
                    var declared = (q.Message.Real ?? q.Message).Declaration!;
                    SyntaxCopy.Walk(new ExpressionStatement(declared.Line, declared.When!.Condition), e =>
                    {
                        if (e is CallExpression c && c.Arguments.Any(a => a.Word == ArgumentWord.Move))
                        {
                            unit.Deeds.Add((c.Line, "gives a value away by `move`")); // the condition asked once more would find it gone
                        }
                    });
                    new Walk(this, site.Model, site.File, unit, declared.Parameters.Select(p => site.Model.Declares(p) ? site.Model.DeclarationOf(p) : null).ToList(), inside: q.Message.Owner)
                        .Expression(declared.When!.Condition);
                    break;
                }

            default:
                throw new InvalidOperationException($"no unit of code is a `{key.GetType().Name}`");
        }
    }

    /// <summary>T33: the copies that calls made of a function that reads its type, in every checker of the build; a data type's method as the function it is emitted as (D16).</summary>
    private List<FunctionSymbol> Copies(FunctionSymbol f) => Checkers().SelectMany(c => c.Checker.Model.CopiesOf(f.Real ?? f)).ToList();

    private void Function(FunctionSymbol f, Unit unit)
    {
        var declaration = (f.Real ?? f).Declaration;
        if (f.TakesC)
        {
            unit.Deeds.Add((f.Line, "is of the C calling convention, whose code the build does not read"));
        }

        if (declaration is null || Site(f) is not { } site)
        {
            return; // a function of C, or of a folder of the runtime, whose code throws nothing: a test holds that the runtime has no `throw`
        }

        var read = f.Real ?? f; // D16: a data type's method is read as the function it is emitted as
        var copies = Copies(f);
        if (copies.Count > 0 || site.Model.ReadsItsType(read))
        {
            unit.Edges.AddRange(copies.Select(copy => new Edge(copy, null))); // T33: the copies, each read for its type arguments, run in its place
            return;
        }

        // U57: the parameters the arguments of a call of the function fill, each by its place, where the checker read it
        var parameters = declaration.Parameters.Select(p => site.Model.Declares(p) ? site.Model.DeclarationOf(p) : null).ToList();
        var walk = new Walk(this, site.Model, site.File, unit, parameters, inside: f.Owner);
        foreach (var parameter in declaration.Parameters)
        {
            walk.Optional(parameter.Default);
        }

        if (declaration.When is not null && f.Owner is { IsActor: true })
        {
            unit.Edges.Add(new Edge(new Asked(f), null)); // U67: the condition runs in the message, before its contracts
        }

        foreach (var clause in declaration.Contracts ?? [])
        {
            walk.Statement(clause.Check); // I2: a condition of a contract runs in the function, a `requires` on entry and an `ensures` at each return
        }

        // I4: the clauses the method takes from the methods it implements or overrides, at any depth, which run in it as its own do,
        // each read with the parameters of the method that writes it, which the method's arguments fill by their places
        var seen = new HashSet<FunctionSymbol>(ReferenceEqualityComparer.Instance) { f };
        var pending = new Queue<FunctionSymbol>(TakesFrom(site.Model, f));
        while (pending.TryDequeue(out var g))
        {
            if (!seen.Add(g))
            {
                continue;
            }

            foreach (var next in TakesFrom(site.Model, g))
            {
                pending.Enqueue(next);
            }

            if ((g.Real ?? g).Declaration is { Contracts: { } clauses } taken)
            {
                var from = new Walk(this, site.Model, site.File, unit, taken.Parameters.Select(p => site.Model.Declares(p) ? site.Model.DeclarationOf(p) : null).ToList(), inside: g.Owner);
                foreach (var clause in clauses)
                {
                    from.Statement(clause.Check);
                }
            }
        }

        walk.Gives = declaration.ExpressionBody;
        walk.Optional(declaration.ExpressionBody);
        if (declaration.BlockBody is { } block)
        {
            walk.Statement(block);
        }
    }

    // I4: the methods whose clauses a method takes at first hand, those of interfaces it implements and the one it overrides
    private static IEnumerable<FunctionSymbol> TakesFrom(SemanticModel model, FunctionSymbol f) =>
        f.Overridden is { } overridden ? [.. model.InheritsOf(f), overridden] : model.InheritsOf(f);

    // what a unit of code is, as a text of `call-loop` names where a call stands (U56)
    private static string NameOf(object key) => key switch
    {
        FunctionSymbol { Owner.Name: "DirectoryWatcher", Name: "Watch" } => "`Directory.Watch`", // S40: the call a program writes for it
        FunctionSymbol { Owner: { } owner } f => $"`{owner.Name}.{f.Name}`",
        FunctionSymbol f => $"`{f.Name}`",
        LambdaExpression => "a lambda",
        Construction c => $"the construction of `{c.Class.Name}`",
        ConstructorSymbol k => $"a constructor of `{k.Owner.Name}`",
        Made m => $"the construction of `{m.Data.Name}`",
        Each e => $"the text of `{e.Data.Name}`",
        TopLevel => "the top-level code",
        Asked q => $"the condition of `{q.Message.Owner!.Name}.{q.Message.Name}`",
        _ => "",
    };

    // the model that read the function's body, and the file's place in the order of a set; null for a function of neither file
    private (SemanticModel Model, int File)? Site(FunctionSymbol f)
    {
        foreach (var (checker, file) in Checkers())
        {
            if ((f.Declaration is { } d && checker.Model.HasFunction(d)) || (f.Real?.Declaration is { } r && checker.Model.HasFunction(r)))
            {
                // H15: the part of the library that is compiled with the program is the library's code all the same
                return (checker.Model, file == 0 && checker.OfLibraryPart((f.Declaration ?? f.Real!.Declaration!).Line) ? 1 : file);
            }
        }

        return null;
    }

    private Walk WalkOf(ClassSymbol c, Unit unit, bool making = false)
    {
        foreach (var (checker, file) in Checkers())
        {
            if (checker.Model.Classes.Contains(c))
            {
                return new Walk(this, checker.Model, file, unit, making: making);
            }
        }

        throw new InvalidOperationException($"the class `{c.Name}` is of no file the sets read");
    }

    private (SemanticModel Model, int File) Site(DataSymbol d) => Site(d.Declaration);

    private (SemanticModel Model, int File) Site(TypeDeclaration d)
    {
        foreach (var (checker, file) in Checkers())
        {
            if (checker.Model.Declares(d))
            {
                return (checker.Model, file);
            }
        }

        throw new InvalidOperationException($"the type `{d.Name}` is of no file the sets read");
    }

    private IEnumerable<(Checker Checker, int File)> Checkers()
    {
        yield return (program, 0);
        if (std is not null)
        {
            yield return (std, 1);
        }
    }

    private List<(LambdaExpression Lambda, FunctionType Type, SemanticModel Model, int File)> Lambdas() =>
        lambdas ??= Checkers().SelectMany(c => c.Checker.Model.Lambdas.Select(l => (l.Lambda, l.Info.Type, c.Checker.Model, c.File))).ToList();

    private IEnumerable<ClassSymbol> AllClasses() => Checkers().SelectMany(c => c.Checker.Model.Classes);

    private IEnumerable<DataSymbol> AllData() => Checkers().SelectMany(c => c.Checker.Model.DataTypes);

    // F11: a lambda fits a call of a function value that has its parameters and its result; where either type holds a type parameter,
    // whose argument the call does not show, the two fit where one type could be both
    private static bool Fits(FunctionType lambda, FunctionType call) => Open(lambda) || Open(call) ? Meets(lambda, call) : Types.Assignable(lambda, call);

    // Whether some type arguments make one type of the two: a type parameter meets every type, and a union with one, `R | GivenUp`,
    // meets a type that has each of its other cases.
    private static bool Meets(KurzType a, KurzType b) => (a, b) switch
    {
        (TypeParameterType, _) or (_, TypeParameterType) => true,
        _ when !Open(a) && !Open(b) => Types.Same(a, b),
        (UnionType { Named: null }, _) or (_, UnionType { Named: null }) =>
            Cases(a).All(c => Cases(b).Any(d => Meets(c, d))) && Cases(b).All(d => Cases(a).Any(c => Meets(c, d))),
        (FunctionType f, FunctionType g) => AllMeet(f.Parameters, g.Parameters) && Meets(f.Result, g.Result),
        (DataType d, DataType e) => ReferenceEquals(d.Symbol, e.Symbol) && AllMeet(d.TypeArguments, e.TypeArguments),
        (ListType l, ListType m) => Meets(l.Element, m.Element),
        (MapType m, MapType n) => Meets(m.Key, n.Key) && Meets(m.Value, n.Value),
        (PointerType p, PointerType q) => Meets(p.Pointee, q.Pointee),
        (ClassType c, ClassType d) => InstancesMeet(c.Symbol, d.Symbol), // T19
        (ActorType c, ActorType d) => InstancesMeet(c.Symbol, d.Symbol),
        (WeakRefType v, WeakRefType w) => InstancesMeet(v.Target.Symbol, w.Target.Symbol),
        _ => a.GetType() == b.GetType(),
    };

    private static bool InstancesMeet(ClassSymbol a, ClassSymbol b) =>
        ReferenceEquals(a.Declared, b.Declared) && AllMeet(Types.ClassArguments(a).ToList(), Types.ClassArguments(b).ToList());

    private static bool AllMeet(IReadOnlyList<KurzType> a, IReadOnlyList<KurzType> b) => a.Count == b.Count && a.Zip(b).All(p => Meets(p.First, p.Second));

    internal static bool Open(KurzType type) => type switch
    {
        TypeParameterType => true,
        ClassType c => Types.ClassArguments(c.Symbol).Any(Open), // T19
        ActorType c => Types.ClassArguments(c.Symbol).Any(Open),
        WeakRefType w => Types.ClassArguments(w.Target.Symbol).Any(Open),
        ListType l => Open(l.Element),
        MapType m => Open(m.Key) || Open(m.Value),
        DataType d => d.TypeArguments.Any(Open),
        UnionType { Named: not null } => false, // D22: one the build reads holds no type parameter (Types.Substitute), and one that holds itself through a list ends here
        UnionType u => u.Cases.Any(Open),
        FunctionType f => f.Parameters.Any(Open) || Open(f.Result),
        PointerType p => Open(p.Pointee),
        _ => false,
    };

    // K7, D16: every override of the method, the overrides of its overrides among them
    private List<FunctionSymbol> Overrides(FunctionSymbol method)
    {
        if (overrides is null)
        {
            overrides = new Dictionary<FunctionSymbol, List<FunctionSymbol>>(ReferenceEqualityComparer.Instance);
            var all = AllClasses().SelectMany(c => c.Methods.Values).Concat(AllData().SelectMany(d => d.Methods.Values)).SelectMany(list => list);
            foreach (var g in all)
            {
                for (var up = g.Overridden; up is not null; up = up.Overridden)
                {
                    if (!overrides.TryGetValue(up, out var list))
                    {
                        overrides[up] = list = [];
                    }

                    list.Add(g);
                }
            }
        }

        return overrides.TryGetValue(method, out var found) ? found : [];
    }

    // K7: the method of an interface runs the method of that name and arity of each class that implements the interface; an actor that implements it runs its
    // method in itself, as a message (U1), which is no code of the caller's but a site (`ActorImplementers`)
    private IEnumerable<FunctionSymbol> Implementers(FunctionSymbol method) =>
        method.Interface is not { } face
            ? []
            : AllClasses().Where(c => !c.IsActor && c.Implements(face))
                .SelectMany(c => c.Chain)
                .SelectMany(c => c.Methods.TryGetValue(method.Name, out var list) ? list : [])
                .Where(g => !g.IsStatic && g.Parameters.Count == method.Parameters.Count);

    // U1, U56: the actors that implement the interface of the method, each with its method of that name and arity, which a call through the interface reaches as a
    // message, an edge to every implementer
    private IEnumerable<(ClassSymbol Actor, FunctionSymbol Method)> ActorImplementers(FunctionSymbol method) =>
        method.Interface is not { } face
            ? []
            : AllClasses().Where(c => c.IsActor && c.Implements(face))
                .SelectMany(c => (c.Methods.TryGetValue(method.Name, out var list) ? list : []).Where(g => !g.IsStatic && g.Parameters.Count == method.Parameters.Count).Select(g => (c, g)));

    private static Dictionary<TypeParameterSymbol, KurzType> Merged(IReadOnlyDictionary<TypeParameterSymbol, KurzType>? map, DataType d)
    {
        var merged = map is null ? [] : new Dictionary<TypeParameterSymbol, KurzType>(map);
        foreach (var (parameter, argument) in d.Symbol.TypeParameters.Zip(d.TypeArguments))
        {
            merged.TryAdd(parameter, argument);
        }

        return merged;
    }

    private static Dictionary<TypeParameterSymbol, KurzType>? MapOf(DataType d) => d.TypeArguments.Count > 0 ? Merged(null, d) : null;

    // ---- the walk of a unit's code ------------------------------------------------------------------------------------------

    // `inside`: the type whose method the walk reads, null for any other code (U55)
    /// <summary>
    /// The walk of one unit's code: <paramref name="parameters"/> are those of the function it is, by their place, null for any other
    /// unit, and <paramref name="lambda"/> holds for a lambda's body, whose <c>this</c> and parameters are no origin the loops follow
    /// (U57). <paramref name="written"/> holds for a constant that a declaration writes, a default or an attribute's value, which the code of the unit reads:
    /// its nodes are of the declaration's file and do nothing outside, so that the reading of F19 takes none of them for the unit's own (<see cref="Meet"/>).
    /// </summary>
    private sealed partial class Walk(ThrowSets sets, SemanticModel model, int file, Unit unit, List<VariableSymbol?>? parameters = null, bool lambda = false, ClassSymbol? inside = null, bool making = false, bool written = false)
    {
        // U69: the kinds of calls that only read, or that change nothing but the value they are made on, which `ChangesReceiver` tells; any other
        // asks another actor, the system, a file, a socket, a child, a cache or a random number, writes something out, waits, or reads an atomic,
        // which changes with no message of the actor, so that a kind no list names counts as one that does more than read. What a `pure` function may
        // call (F19) is no second list here: a kind is named once, in `Calculating` or in `Changing`, and the eight here are those that F19 keeps apart
        private static readonly HashSet<CallKind> ReadingKinds =
        [
            .. Calculating, .. Changing,
            CallKind.PointerConversion, CallKind.FromRaw, CallKind.StringAllocate, CallKind.ListAllocate,
            CallKind.ViewOpen, CallKind.ViewForEach, CallKind.EnvironmentArgs, CallKind.RetryCount,
            CallKind.FileEmbed, CallKind.FileEmbedText, CallKind.DirectoryEmbed,
        ];

        // O7: the cases a bare `throw` throws in the arm of `else` being walked, innermost on top
        private readonly Stack<IReadOnlyList<KurzType>> bare = new();

        // U57: each local without `mut` the walk declared so far, with where its value comes from
        private readonly Dictionary<VariableSymbol, Origin> locals = new(ReferenceEqualityComparer.Instance);

        public void Optional(Expression? e)
        {
            if (e is not null)
            {
                Expression(e);
            }
        }

        private void Reads(Expression e)
        {
            switch (e)
            {
                case IntegerLiteral or RealLiteral or UnitLiteral or CharLiteral or BoolLiteral or NullLiteral or ThisExpression or ExcludedSide:
                    break;
                case DefaultRead passed:
                    {
                        var (value, declaring) = passed.Walked.Symbol.DefaultOf(passed.Slot);
                        var (declared, at) = sets.Site(declaring);
                        new Walk(sets, declared, at, unit, written: true).Optional(value); // D7, D11: read in the declaration that writes it
                        break;
                    }

                case AttributeRead asked:
                    if (model.AttributeOf(asked) is { } mark)
                    {
                        var (declared, at) = sets.Site(mark.Declaring);
                        new Walk(sets, declared, at, unit, written: true).Optional(mark.Value); // D25: read in the declaration that writes it
                    }

                    break;
                case LambdaExpression l:
                    if (model.HasLambda(l))
                    {
                        unit.Edges.Add(new Edge(l, null, Runs: false)); // section 5: what its body builds, in the terms of this unit's type parameters
                    }

                    break;
                case StringLiteral s:
                    foreach (var hole in s.Segments.OfType<HoleSegment>())
                    {
                        Expression(hole.Expression);
                        if (Typed(hole.Expression) is { } type)
                        {
                            Text(type); // L6, A1: the text of a hole
                        }
                    }

                    break;
                case NameExpression or TypeMemberAccess:
                    Property(e);
                    Used(e);
                    break;
                case MemberAccess m:
                    Expression(m.Target);
                    Property(e);
                    if (model.IsClockRead(m) || model.IsMonotonicRead(m) || (m.Member == "Elapsed" && OfInstant(m.Target)))
                    {
                        Does(m.Line, $"reads the clock by `{m.Member}`");
                    }

                    if (model.IsProcessorRead(m))
                    {
                        Does(m.Line, "asks the system by `Environment.ProcessorCount`"); // S34: a limit can change with no message
                    }

                    if (model.TerminalReadOf(m) is { } stream)
                    {
                        Does(m.Line, $"asks the system by `{(stream == 0 ? "Stdin" : stream == 1 ? "Stdout" : "Stderr")}.IsTerminal`"); // S42
                    }

                    Used(e);
                    break;
                case CallExpression c:
                    Call(c);
                    break;
                case ListLiteral l:
                    foreach (var item in l.Items)
                    {
                        Expression(item);
                    }

                    break;
                case IndexExpression i:
                    Expression(i.Target);
                    Expression(i.Index);
                    break;
                case UnaryExpression u:
                    Expression(u.Operand);
                    break;
                case BinaryExpression b:
                    Expression(b.Left);
                    Expression(b.Right);
                    break;
                case ConditionalExpression c:
                    Expression(c.Condition); // T40: either side can run
                    Expression(c.Then);
                    Expression(c.Else);
                    break;
                case RangeExpression r:
                    Optional(r.Start);
                    Optional(r.End);
                    break;
                case MatchExpression m:
                    Match(m.Subject, m.Arms);
                    break;
                case WithExpression w:
                    Expression(w.Target);
                    foreach (var assignment in w.Assignments)
                    {
                        Expression(assignment.Value);
                    }

                    if (Typed(w) is DataType d)
                    {
                        // D16: the fields of the body, computed again for the new value, of its type or of a type derived from it
                        foreach (var x in sets.AllData().Where(x => x.Chain.Contains(d.Symbol)).SelectMany(x => x.Chain).Distinct())
                        {
                            unit.Edges.AddRange(x.Initializers.Values.Select(f => new Edge(f, ReferenceEquals(x, d.Symbol) ? MapOf(d) : null)));
                        }
                    }

                    break;
                case ElseExpression el when (el.Call is ParenthesizedExpression p ? p.Inner : el.Call) is AttemptExpression a:
                    Expression(a);
                    if (sets.blocks && sets.skippedArms?.Contains(a) != true && model.HasAttempt(a))
                    {
                        Arms(el.Arms, model.AttemptOf(a).Type); // U46: the arms are the code of the actor that waits, at a reading whose `Reason`s may settle
                    }

                    break;
                case ElseExpression el:
                    Expression(el.Call);
                    Arms(el.Arms, Result(el.Call));
                    break;
                case ParenthesizedExpression p:
                    Expression(p.Inner);
                    break;
                case KeywordExpression k:
                    Statement(k.Expansion); // J11
                    break;
                case CachedExpression c:
                    Does(c.Line, "uses a cache, whose fill others wait for");
                    Waits(c.Line, "uses a cache");
                    Expression(c.Key);
                    Statement(c.Body); // J16: what a fill runs, a case it propagates leaving the use
                    break;
                case AttemptExpression a when sets.reach:
                    Does(a.Line, "runs an `attempt`, which waits for its child");
                    Waits(a.Line, "runs an `attempt`");
                    // U49, U56: the block's code, its calls that wait among it, is the code of the unit that runs the `attempt`, which waits on
                    // its child as on a call (attempt 1)
                    if (model.HasAttempt(a))
                    {
                        var block = model.AttemptOf(a).Lambda;
                        Optional(block.ExpressionBody);
                        if (block.BlockBody is { } body)
                        {
                            Statement(body);
                        }
                    }

                    break;
                case AttemptExpression a:
                    if (model.HasAttempt(a))
                    {
                        unit.Edges.Add(new Edge(a, null, Runs: false)); // U46: what its block builds, and nothing it throws, which `Crashed` holds
                    }

                    break;
                case LoopExpression l:
                    Statement(l.Body); // C11: its body, whose breaks give its value
                    break;
                case SpawnExpression s:
                    Does(s.Line, "spawns an actor");
                    Call(s.Call);
                    if ((sets.reach && !model.HasCall(s.Call)) || model.CallOf(s.Call).Target is not ClassType { Symbol: var actor })
                    {
                        break; // in the reach mode, a spawn that reported its own error
                    }

                    // U56: the spawn's edge: each argument by the parameter of the primary constructor it fills, which gives its field
                    unit.Sites.Add(new ActorSite(s.Call, actor, null, SiteKind.Spawn, Origin.Other, Slots(s.Call, model.CallOf(s.Call)), file, s.Line));
                    if (Policy(s, actor) is { Word: "escalate" or "block" } policy)
                    {
                        unit.Edges.Add(new Edge(new Root(actor), null, Crosses: true)); // U25, U28: the child's crash passes up whole, as a block can pass it up
                        if (policy.Block is { } block && sets.blocks && sets.skipped?.Contains(policy) != true)
                        {
                            Statement(block.BlockBody!); // U32: the block runs as a message of the actor whose code spawns, and its throw is that actor's crash
                        }
                    }

                    break;
                default:
                    throw new InvalidOperationException($"the throw sets read no expression `{e.GetType().Name}` (line {e.Line})");
            }
        }

        private void Reads(Statement s)
        {
            switch (s)
            {
                case Block b:
                    if (b.Parallel)
                    {
                        Does(b.Line, "runs a `parallel` block, which waits for its statements");
                        Waits(b.Line, "runs a `parallel` block");
                    }

                    foreach (var statement in b.Statements)
                    {
                        Statement(statement);
                    }

                    break;
                case VariableDeclaration v:
                    Optional(v.Value);
                    if (v.Value is { } value)
                    {
                        Local(v, value);
                    }

                    break;
                case AssignOrDeclare a:
                    Expression(a.Value);
                    Local(a, a.Value);
                    if (model.IsImplicitField(a, out var self, out var assigned) && assigned is not null)
                    {
                        if (!making && self.Type is ClassType or ActorType && !Kept(self.Type))
                        {
                            Does(a.Line, $"writes the field `{a.Name}`");
                        }

                        if (ActorOf(self.Type) is not null)
                        {
                            Write(assigned, a.Value);
                        }
                    }

                    break;
                case Assignment a:
                    Expression(a.Target);
                    Expression(a.Value);
                    if (Shared(a.Target))
                    {
                        Does(a.Line, "writes a field of an instance");
                    }
                    if (a.Target is IndexExpression { Target: var list } && FieldOf(list) is { Type: ListType } held)
                    {
                        Record(held, item: true, a.Value); // an item of the list a field holds
                    }
                    else
                    {
                        Write(FieldOf(a.Target), a.Value); // a field through `this`
                    }

                    break;
                case ExpressionStatement x:
                    Expression(x.Expression);
                    break;
                case IfStatement i:
                    Expression(i.Condition);
                    Statement(i.Then);
                    if (i.Else is { } otherwise)
                    {
                        Statement(otherwise);
                    }

                    break;
                case WhileStatement w:
                    Expression(w.Condition);
                    Statement(w.Body);
                    break;
                case ForInStatement f:
                    Expression(f.Collection);
                    if (sets.reach && model.Declares(f))
                    {
                        locals[model.DeclarationOf(f)] = ItemOf(OriginOf(f.Collection)); // the variable of a loop over a field's list holds its items
                    }

                    foreach (var body in model.PassesOf(f) ?? new[] { f.Body })
                    {
                        Statement(body); // T33: in a copy, a pass of the body for each field of the type
                    }

                    Arms(f.Arms ?? [], Result(f.Collection));
                    break;
                case MatchStatement m:
                    Match(m.Subject, m.Arms);
                    break;
                case BreakStatement b:
                    Optional(b.Value); // C11: the value of `break v`
                    break;
                case ContinueStatement or UseStatement or ConstAssertStatement or ExternBlock or FunctionDeclaration or FieldDeclaration or ConstructorDeclaration or TypeDeclaration or DecisionStatement:
                    break;
                case TestDeclaration or MockStatement:
                    break;
                case SnapshotStatement c:
                    Expression(c.Value);
                    Text(model.TypeOf(c.Value).Type); // Y20: its text, made by the actor that runs the test
                    break;
                case AdvanceStatement a:
                    Expression(a.Duration);
                    break;
                case RunValueDeclaration d:
                    Statement(d.Declaration); // Y15: run at the start of the build of `kurz test`, as the top-level code of that build
                    break;
                case CacheDeclaration d:
                    Expression(d.Life); // J16: read at the program's start
                    Optional(d.Idle);
                    Optional(d.Max);
                    break;
                case AssertionStatement a:
                    Expression(a.Condition);
                    if (model.AssertionOf(a) is { Left: { } left, Right: { } right })
                    {
                        Text(left); // Y6: the text of each side its failure shows, made by the actor that runs it
                        Text(right);
                    }

                    break;
                case ReturnStatement r:
                    Optional(r.Value);
                    break;
                case ThrowStatement t:
                    Throw(t);
                    break;
                case FailStatement:
                    break; // U72: the call it ends raises an error of the runtime, which each call that waits can
                case RawBlock r:
                    Statement(r.Body);
                    break;
                case SendStatement send:
                    Call(send.Call);
                    break;
                case WithinStatement w:
                    Optional(w.Bound);
                    Statement(w.Body);
                    break;
                case AsmStatement a:
                    foreach (var operand in a.Operands)
                    {
                        Optional(operand.Value);
                        Optional(operand.Output);
                        if (operand.Body is { } body)
                        {
                            Statement(body);
                        }

                        if (operand.Word == "sym" && operand.Value is NameExpression n && model.IsFunctionName(n))
                        {
                            unit.Edges.Add(new Edge(model.FunctionNameOf(n), null)); // R11: the instructions may call the function a `sym` operand names
                        }
                    }

                    break;
                default:
                    throw new InvalidOperationException($"the throw sets read no statement `{s.GetType().Name}` (line {s.Line})");
            }
        }

        // O5, S16: the whole result of the call before `else` or of a loop's collection, whose cases after the success the arms take
        private UnionType? Result(Expression e) =>
            (e is ParenthesizedExpression p ? p.Inner : e) is CallExpression c && model.HasCall(c) && model.CallOf(c).Result is UnionType { Named: null } u ? u : null; // D23: a named union is one value

        // C4, T33: the arms of a `match`; in a copy, the one arm of a `match` on `T.Kind` that the checker read
        private void Match(Expression subject, IReadOnlyList<MatchArm> arms)
        {
            Expression(subject);
            Arms(model.KindArmOf(subject) is { } taken ? [taken] : arms, null);
        }

        // the arms of a `match`, or of an `else` over the cases after the success of `result`, whose bare `throw` throws the case its arm took (O7)
        private void Arms(IReadOnlyList<MatchArm> arms, UnionType? result)
        {
            var taken = new List<KurzType>();
            foreach (var arm in arms)
            {
                IReadOnlyList<KurzType>? cases = null;
                switch (arm.Pattern)
                {
                    case ValuePattern v:
                        Expression(v.Value);
                        break;
                    case TypePattern tp:
                        if (result is not null && !sets.reach)
                        {
                            cases = [model.PatternTypeOf(tp)];
                            taken.Add(model.PatternTypeOf(tp));
                        }

                        break;
                    case ElsePattern:
                        if (result is not null && !sets.reach)
                        {
                            cases = result.Cases.Skip(1).Where(c => !taken.Any(t => Types.Same(t, c))).ToList();
                        }

                        break;
                    default:
                        throw new InvalidOperationException($"the throw sets read no pattern `{arm.Pattern.GetType().Name}` (line {arm.Line})");
                }

                if (cases is not null)
                {
                    bare.Push(cases);
                }

                Statement(arm.Body);
                if (cases is not null)
                {
                    bare.Pop();
                }
            }
        }

        // O6, O7: the type a `throw` throws, or for a bare one the case its arm took; the text of the value adds nothing (section 6)
        private void Throw(ThrowStatement t)
        {
            if (sets.reach)
            {
                Optional(t.Value); // what the value's code reaches, and no throw
                return;
            }

            if (t.Value is { } value)
            {
                Expression(value);
                Thrown(model.TypeOf(value).Type, t.Line);
                return;
            }

            if (!bare.TryPeek(out var cases))
            {
                throw new InvalidOperationException($"a bare `throw` outside an arm of `else` at line {t.Line}: the checker reports it (O7)");
            }

            foreach (var type in cases)
            {
                Thrown(type, t.Line);
            }
        }

        private void Thrown(KurzType type, int line)
        {
            foreach (var one in Cases(type))
            {
                if (!unit.Own.Any(x => Types.Same(x.Type, one)))
                {
                    unit.Own.Add(new Thrown(one, file, line));
                }
            }
        }

        // Y9: the instance of a generic class (T19) a method is called on, whose symbol is its class's
        private ClassSymbol Through(CallExpression c, ClassSymbol owner) =>
            owner.IsGeneric && c.Callee is MemberAccess { Target: var target } && Typed(target) is { } type && ClassOf(type) is { } instance && ReferenceEquals(instance.Declared, owner) ? instance : owner;

        // the class or the actor of a value, one that can be null or is weak among them; null for any other type
        private static ClassSymbol? ClassOf(KurzType type) => (Types.NonNull(type) ?? type) switch
        {
            ClassType c => c.Symbol,
            ActorType a => a.Symbol,
            WeakRefType w => w.Target.Symbol,
            _ => null,
        };

        // Y9: the field of a class a read or an assignment names, and the code a name stands for
        private void Used(Expression e)
        {
            if (!sets.reach)
            {
                return;
            }

            if (model.IsStaticField(e, out var constant))
            {
                unit.Uses.Add(new CodeUse(e, constant.Owner, constant));
            }
            else if (e is MemberAccess m && Typed(m.Target) is { } through && ClassOf(through) is { } owner && model.PropertyCallOf(e) is null && owner.Field(m.Member) is { } field)
            {
                unit.Uses.Add(new CodeUse(e, owner, field));
            }
            else if (e is NameExpression function && model.IsFunctionName(function))
            {
                unit.Named.Add(model.FunctionNameOf(function));
            }
            else if (model.IsDeclaredName(e, out var name) && model.Makings.FirstOrDefault(k => k.Names.Any(n => ReferenceEquals(n.Name, name))).Use is { } use)
            {
                unit.Named.Add(new Making(use));
            }
        }

        // S25: whether the value is an `instant`, or is one where it is not null, which `?.` reads a member of (N5, issue K1327)
        private bool OfInstant(Expression e) => Typed(e) is { } type && (Types.NonNull(type) ?? type) is PrimitiveType { Kind: Primitive.Instant };

        // K7: a read of a property is a call of its method, whose callee is the read itself, its target walked already
        private void Property(Expression read)
        {
            if (model.PropertyCallOf(read) is { } call)
            {
                Calls(call);
            }
        }

        private void Call(CallExpression c)
        {
            if (!model.HasCall(c) && model.HasType(c) && model.TypeOf(c).Constant is not null)
            {
                return; // D25, T33: `f.Has<A>()`, `f.Is<A>()` and `T.Fields.Count(...)`, constants of the copy, which run nothing
            }

            Expression(c.Callee);
            if (model.ChangesReceiver(c) && c.Callee is MemberAccess { Target: var changed } && Shared(changed))
            {
                Does(c.Line, $"changes a field of an instance by `{((MemberAccess)c.Callee).Member}`");
            }

            foreach (var argument in c.Arguments)
            {
                Expression(argument.Value);
                if (argument.Word == ArgumentWord.Mut && Shared(argument.Value))
                {
                    Does(argument.Line, "gives a field of an instance as `mut`");
                }
                if (sets.reach && argument.Word == ArgumentWord.Mut && FieldOf(argument.Value) is { } field)
                {
                    unit.Writes.Add(new FieldWrite(field, false, Origin.Other, argument.Value.Line)); // a field the callee can write
                }
            }

            foreach (var bound in c.Clause())
            {
                Expression(bound); // U39: the clause's bound, after the arguments
            }

            Calls(c);
        }

        // U69: what the unit's code does besides reading
        private void Does(int line, string what)
        {
            if (sets.reach)
            {
                unit.Deeds.Add((file == 0 ? line : 0, what));
            }
        }

        // K20: what the unit's code waits for
        private void Waits(int line, string what)
        {
            if (sets.reach)
            {
                unit.Waits.Add((file == 0 ? line : 0, what));
            }
        }

        // U69: whether the type is a class the library keeps to itself, whose instances no program holds
        private bool Kept(KurzType type) => type is ClassType { Symbol: var s } && (s.Declaration.Modifiers & Modifiers.Pub) == 0 && sets.std is { } library && library.Model.Classes.Contains(s);

        // U69: whether a place that is written stands in an instance, which others hold too, and not in a value of the code's own: a path
        // through a field of a class or of the actor, but in a constructor one through the instance it makes, and none of a class Kept
        private bool Shared(Expression place) => sets.reach && place switch
        {
            ParenthesizedExpression p => Shared(p.Inner),
            IndexExpression i => Shared(i.Target),
            NameExpression n => !making && model.IsImplicitField(n, out var self, out _) && self.Type is ClassType or ActorType && !Kept(self.Type),
            MemberAccess m => Typed(m.Target) is { } type && (Types.NonNull(type) ?? type) is var held and (ClassType or ActorType) ? !(making && m.Target is ThisExpression) && !Kept(held) : Shared(m.Target),
            _ => false,
        };

        // what the call runs, its callee and its arguments aside
        private void Calls(CallExpression c)
        {
            if (model.IsMade(c, out var construction))
            {
                if (construction is not null)
                {
                    Call(construction); // T33: `T.Make(f => ...)` in a copy is the construction it became, its arguments the body for each field
                }

                return;
            }

            if (model.IsChainCall(c, out var chain))
            {
                Property(chain.Call.Callee); // K7: the property whose function is called, recorded for the call read in the chain's place (issue K1327)
                Calls(chain.Call); // N5: what the call after `?.` runs where the chain did not stop
                return;
            }

            if (sets.reach && !model.HasCall(c))
            {
                return; // a call that reported its own error
            }

            var info = model.CallOf(c);
            var map = info.Map.Count > 0 ? info.Map : null;
            var called = c.Callee is MemberAccess { Target: NameExpression of } member ? $"{of.Name}.{member.Member}" : c.Callee is MemberAccess last ? last.Member : c.Callee is NameExpression named ? named.Name : info.Kind.ToString();
            if (sets.reach && !ReadingKinds.Contains(info.Kind))
            {
                Does(c.Line, info.Kind switch
                {
                    CallKind.ActorCall => $"waits for the actor `{info.Function!.Owner!.Name}` in `{called}`",
                    CallKind.ActorSend => $"sends to the actor `{info.Function!.Owner!.Name}` in `{called}`",
                    _ => $"calls `{called}`, which does more than read",
                });
            }

            if (Waiting.Contains(info.Kind))
            {
                Waits(c.Line, info.Kind == CallKind.ActorCall ? $"waits for the actor `{info.Function!.Owner!.Name}` in `{called}`" : $"calls `{called}`");
            }

            if (sets.reach && (info.Kind == CallKind.ClassNew ? ((ClassType)info.Target!).Symbol : info.Function?.Owner) is { } used)
            {
                unit.Uses.Add(info.Kind == CallKind.ClassNew ? new CodeUse(c, used, null) : new CodeUse(c, Through(c, used), info.Function));
            }

            switch (info.Kind)
            {
                case CallKind.Function:
                    unit.Edges.Add(new Edge(info.Function!, map, Arguments: Slots(c, info)));
                    break;
                case CallKind.Method or CallKind.DataMethod:
                    {
                        if (sets.reach && info.Kind == CallKind.Method && c.Callee is MemberAccess { Target: var through } && Typed(through) is ActorType)
                        {
                            break; // a call through an actor's reference that reported its own error, recorded as the method it picked
                        }

                        if (info.Target is DataType { TypeArguments.Count: > 0 } d)
                        {
                            map = Merged(map, d);
                        }

                        var method = info.Function!;
                        if (method.Interface is { TextOnly: true } && c.Callee is MemberAccess { Target: var receiver })
                        {
                            Text(model.TypeOf(receiver).Type); // T19, A10: a call of the text through a limit of a text alone is the text of the value
                        }

                        var targets = sets.Overrides(method).Prepend(method)
                            .Concat(sets.Implementers(method).SelectMany(g => sets.Overrides(g).Prepend(g)))
                            .Distinct();
                        // D16: a data method's function takes the value first, a value of a data type, which is no actor's reference
                        Origin[] arguments = info.Kind == CallKind.Method ? Slots(c, info) : [Origin.Other, .. Slots(c, info)];
                        var picked = !method.IsVirtual && method.Interface is null; // K20: the one method the call names
                        unit.Edges.AddRange(targets.Select(target => new Edge(target, map, Arguments: arguments, Sure: picked)));
                        foreach (var (actor, implementing) in sets.ActorImplementers(method))
                        {
                            Does(c.Line, $"calls `{method.Name}` of an interface that the actor `{actor.Name}` implements, and waits for it");
                            unit.Sites.Add(new ActorSite(c, actor, implementing, SiteKind.Wait, Origin.Other, Slots(c, info), file, c.Line, method)); // U56: its receiver from anywhere, through the interface's method
                        }

                        break;
                    }

                case CallKind.ClassNew:
                    {
                        var made = ((ClassType)info.Target!).Symbol.Declared; // T19: an instance of a generic class, as its class with the call's type arguments
                        unit.Edges.Add(new Edge(new Construction(made), map, Crosses: made.IsActor)); // U56: an actor's construction is the spawned actor's code
                        if (info.Constructor is { } constructor)
                        {
                            unit.Edges.Add(new Edge(constructor, null, Crosses: made.IsActor));
                        }

                        break;
                    }

                case CallKind.DataNew:
                    {
                        var made = Typed(c) as DataType ?? new DataType(info.Data!, []);
                        unit.Edges.Add(new Edge(new Made(made.Symbol), MapOf(made)));
                        if (made.Symbol.IsGeneric)
                        {
                            unit.Builds.Add(made); // section 5: an instantiation the code builds, in the terms of its own type parameters
                        }

                        break;
                    }

                case CallKind.Value:
                    if (Typed(c.Callee) is { } callee)
                    {
                        unit.Edges.AddRange(Functions(callee).Select(type => new Edge(new Valued(type), null, Sure: false)));
                        unit.Edges.AddRange(CFunctions(callee).Select(type => new Edge(new Native(type), null, Sure: false))); // R17
                    }

                    break;
                case CallKind.Print or CallKind.ErrorPrint or CallKind.TextBuilderAppend or CallKind.TextBuilderAppendLine or CallKind.TextBuilderInsert:
                    foreach (var argument in c.Arguments)
                    {
                        if (Typed(argument.Value) is { } type)
                        {
                            Text(type); // A1, A17; X15: the text of a builder's value, as a hole's
                        }
                    }

                    break;
                case CallKind.SecureRandom:
                    unit.Edges.Add(new Edge(sets.SecureBytes, null)); // H11: a count below 0 ends the call
                    break;
                case CallKind.StringJoin or CallKind.TextBuilderAppendJoin:
                    foreach (var argument in c.Arguments)
                    {
                        if (Typed(argument.Value) is ListType list)
                        {
                            Text(list.Element); // X6: the text of each item; X15: a builder's `AppendJoin` as it
                        }
                    }

                    break;
                case CallKind.ActorCall or CallKind.ActorSend:
                    var target = ((ActorType)info.Target!).Symbol.Declared; // T19: an instance of a generic actor, as its actor
                    if (info.ByName && !ReferenceEquals(((ActorType)info.Target!).Symbol, inside))
                    {
                        // U52: a message to the name of a `per node` actor starts it where none stands, its constructor run on the caller's stack,
                        // whose throw is the caller's crash, as at a `spawn`; a method of that actor runs in it while it stands, so that a message
                        // to its own name there starts none (U55, U17); for the loops the construction is the started actor's code, which no loop
                        // of the caller holds, and the start an edge into it, as a `spawn`'s (U56, per node 1), from the actor named, which the
                        // code of its own messages is (U55, U57)
                        unit.Edges.Add(new Edge(new Construction(target), null, Crosses: true));
                        if (sets.reach && c.Vouch > 0)
                        {
                            break; // U58: `vouch` before it is `syntax`, the call's own error, which makes no edge
                        }

                        unit.Sites.Add(new ActorSite(c, target, null, SiteKind.Start, Origin.Named(target), [], file, c.Line));
                    }

                    // U20: the callee's code runs in the callee, whose crash its caller gets as `callee-crashed`; U56: the call's edge, with where
                    // its receiver comes from, the actor's own for a `send` of its own method (U11), the actor named for a call through the name
                    // of a `per node` actor, in a lambda too, which reaches that actor wherever it stands (U55), and each argument by its
                    // parameter
                    unit.Sites.Add(new ActorSite(c, target, info.Function, info.Kind == CallKind.ActorCall ? SiteKind.Wait : SiteKind.Send,
                        info.ByName ? Origin.Named(target) : c.Callee is MemberAccess m ? OriginOf(m.Target) : Origin.Self, Slots(c, info), file, c.Line));
                    break;
                case CallKind.ListAdd or CallKind.ListInsert:
                    // M9, X11: `Add` and `Insert` keep the function value they take and run none of it, so a lambda there brings what its
                    // walk gave it, what it builds and nothing it throws, and a call of the value it became reaches the lambda: the
                    // item they put into the list a field holds, the last argument
                    if (sets.reach && c.Callee is MemberAccess { Target: var addedTo } && FieldOf(addedTo) is { } added && c.Arguments.Count > 0)
                    {
                        Record(added, item: true, c.Arguments[^1].Value);
                    }

                    break;
                case CallKind.ListAddRange when sets.reach && c.Callee is MemberAccess { Target: var rangedTo } && FieldOf(rangedTo) is { } ranged:
                    unit.Writes.Add(new FieldWrite(ranged, true, Origin.Other, c.Line)); // the items of another list
                    goto default;
                default:
                    // M9, X8: a built-in call that takes a function value calls it, as `Where` calls its test and `SortBy` its key for each
                    // item, but `Add` and `Insert` above, so that a kind no arm names counts what the function throws, too much rather than
                    // too little
                    foreach (var argument in c.Arguments)
                    {
                        if (argument.Value is LambdaExpression lambda && model.HasLambda(lambda))
                        {
                            unit.Edges.Add(new Edge(lambda, null));
                        }
                        else if (model.HasType(argument.Value))
                        {
                            unit.Edges.AddRange(Functions(model.TypeOf(argument.Value).Type).Select(type => new Edge(new Valued(type), null, Sure: false)));
                        }
                    }

                    break;
            }
        }

        // the type the checker gave an expression; in the reach mode null where it gave none, a node of a reported error
        private KurzType? Typed(Expression e) => !sets.reach || model.HasType(e) ? model.TypeOf(e).Type : null;

        // U57: a local that a declaration makes holds its value's origin, which a read of it takes where it has no `mut` (OriginOf)
        private void Local(object declaration, Expression value)
        {
            if (model.Declares(declaration) && model.DeclarationOf(declaration) is { Kind: VariableKind.Local } variable)
            {
                locals[variable] = OriginOf(value);
            }
        }

        /// <summary> U57: where a reference comes from: <c>this</c> as a value inside an actor, its own reference (U10), or a local without <c>mut</c> that holds it, is the
        /// actor itself; a parameter of the function, which no <c>mut</c> lets change, is that parameter, by its place; a field of the actor, read by its name or through
        /// <c>this</c>, is that field, and an item of the list it holds, read by an index or as the variable of a <c>for</c> over it, an item of it; anything else, a
        /// field of a class, a capture in a lambda, a call's result, is other. In a lambda nothing is the actor's, a parameter, a field or a local of the code around it, since
        /// its body is a unit read by a walk of its own, whose locals hold none of that code's: <c>this</c> inside a lambda and a capture are none, and so are a parameter and
        /// a field read in a lambda (assumed: a reading).
        /// </summary>
        private Origin OriginOf(Expression e)
        {
            switch (e)
            {
                case ParenthesizedExpression p:
                    return OriginOf(p.Inner);
                case ThisExpression t when !lambda && Typed(t) is ActorType:
                    return Origin.Self;
                case NameExpression n when model.IsVariable(n) && model.VariableOf(n) is { Mut: false } v:
                    var at = parameters?.IndexOf(v) ?? -1;
                    return at >= 0 && !lambda ? new Origin(at) : locals.TryGetValue(v, out var held) ? held : Origin.Other;
                case NameExpression or MemberAccess when !lambda && FieldOf(e) is { } field:
                    return Origin.Of(field);
                case IndexExpression i:
                    return ItemOf(OriginOf(i.Target));
                default:
                    return Origin.Other;
            }
        }

        // an item of the list a field of the actor's body holds, other for anything else
        private static Origin ItemOf(Origin list) => list is { Field.Type: ListType, Item: false } ? Origin.Of(list.Field!, item: true) : Origin.Other;

        // the field of the actor an expression names, by its name inside a method or through `this`, in a lambda too; null for any
        // other expression, a field of a class among them
        private FieldSymbol? FieldOf(Expression e)
        {
            switch (e)
            {
                case ParenthesizedExpression p:
                    return FieldOf(p.Inner);
                case NameExpression n when model.IsImplicitField(n, out var self, out var field) && field is not null && ActorOf(self.Type) is not null:
                    return field;
                case MemberAccess { Target: ThisExpression t } m when Typed(t) is { } type && ActorOf(type)?.Field(m.Member) is { } field:
                    return field;
                default:
                    return null;
            }
        }

        private static ClassSymbol? ActorOf(KurzType type) => type switch
        {
            ActorType a => a.Symbol,
            ClassType { Symbol.IsActor: true } c => c.Symbol,
            _ => null,
        };

        /// <summary>
        /// the default of a field of an actor's body, a write of it in the construction, which reads no <c>this</c> (V10).
        /// </summary>
        public void Default(ClassSymbol owner, FieldSymbol field, Expression value)
        {
            if (sets.pure)
            {
                unit.Flow.Fields.Add(value);
            }

            if (owner.IsActor && field.Body is not null)
            {
                Write(field, value);
            }
        }

        // a write of a field of the actor with the value: a list literal puts each of its items into the list, an empty list
        // and `null` hold no reference, and a list of another origin is other; in a lambda every value is other
        private void Write(FieldSymbol? field, Expression value)
        {
            if (!sets.reach || field is null)
            {
                return;
            }

            if (field.Type is ListType)
            {
                switch (value)
                {
                    case ListLiteral l:
                        foreach (var item in l.Items)
                        {
                            Record(field, item: true, item);
                        }

                        return;
                    case CallExpression c when model.HasCall(c) && model.CallOf(c).Kind == CallKind.ListNew: // no item, whatever room it has
                        return;
                    default:
                        unit.Writes.Add(new FieldWrite(field, false, Origin.Other, value.Line));
                        return;
                }
            }

            if (value is not NullLiteral)
            {
                Record(field, item: false, value);
            }
        }

        // a write of the field or of an item of its list, with where the value comes from; in a lambda, other
        private void Record(FieldSymbol field, bool item, Expression value) =>
            unit.Writes.Add(new FieldWrite(field, item, lambda ? Origin.Other : OriginOf(value), value.Line));

        // U57: where each argument of the call comes from, by the parameter it fills (D11), other for a parameter it leaves to its default
        private Origin[] Slots(CallExpression c, CallInfo info)
        {
            var slots = Enumerable.Repeat(Origin.Other, info.SlotCount).ToArray();
            for (var i = 0; i < c.Arguments.Count && i < info.Binding.Count; i++)
            {
                if (info.Binding[i] is var slot && slot >= 0 && slot < slots.Length)
                {
                    slots[slot] = OriginOf(c.Arguments[i].Value);
                }
            }

            return slots;
        }

        private static IEnumerable<FunctionType> Functions(KurzType type) => type switch
        {
            FunctionType f => [f],
            UnionType u => u.Cases.OfType<FunctionType>(),
            _ => [],
        };

        private static IEnumerable<CFunctionType> CFunctions(KurzType type) => type switch
        {
            CFunctionType f => [f],
            UnionType u => u.Cases.OfType<CFunctionType>(),
            _ => [],
        };

        // A3, A4, A5, A9, A10: the Text() that the text of a value of the type calls, of the type, of every type derived from it, and of
        // every type its text reads
        private void Text(KurzType type) => Text(type, [], []);

        /// <summary>The Text() that the text of a value of an instantiation the program builds calls (section 5).</summary>
        public void TextOf(DataType made) => Text(made);

        // `seen` holds each data type the text read, an instantiation with its type arguments, so that a second instantiation of one
        // generic type in one text, `Box<int>` and `Box<Quiet>`, is read too (section 5)
        private void Text(KurzType type, List<DataType> seen, HashSet<UnionSymbol> entered)
        {
            switch (type)
            {
                case ClassType c:
                    TextMethods(sets.AllClasses().Where(x => x.HasBaseOrIs(c.Symbol)).Select(x => x.TextMethod), named: true);
                    break;
                case InterfaceType face:
                    TextMethods(sets.AllClasses().Where(x => x.Implements(face.Symbol)).Select(x => x.TextMethod), named: false);
                    break;
                case WeakRefType w:
                    Text(w.Target, seen, entered);
                    break;
                case DataType d:
                    foreach (var x in sets.AllData().Where(x => x.Chain.Contains(d.Symbol)))
                    {
                        var read = ReferenceEquals(x, d.Symbol) ? d : new DataType(x, []);
                        if (seen.Any(s => Types.Same(s, read)))
                        {
                            continue;
                        }

                        seen.Add(read);
                        if (!ReferenceEquals(x, d.Symbol) && x.IsGeneric)
                        {
                            unit.Edges.Add(new Edge(new Each(x), null)); // section 5: the text of each instantiation of it that the program builds
                            continue;
                        }

                        var map = ReferenceEquals(x, d.Symbol) ? MapOf(d) : null;
                        if (x.TextMethod is { } own)
                        {
                            unit.Edges.Add(new Edge(own, own.Real is { IsGeneric: true } real ? real.MapOf(read) : map, Sure: ReferenceEquals(x, d.Symbol) && !sets.AllData().Any(y => ReferenceEquals(y.Base, x)))); // T19: the method's type parameters are its own
                        }
                        else
                        {
                            foreach (var field in x.Fields)
                            {
                                Text(map is null ? field.Type : Types.Substitute(field.Type, map), seen, entered);
                            }
                        }
                    }

                    break;
                case UnionType { Named: { } n } when !entered.Add(n):
                    break; // D22: a named union entered already adds nothing, so one that holds itself through a list or a map ends here
                case UnionType u:
                    foreach (var one in u.Cases)
                    {
                        Text(one, seen, entered);
                    }

                    break;
                case ListType l:
                    Text(l.Element, seen, entered);
                    break;
                case MapType m:
                    Text(m.Key, seen, entered);
                    Text(m.Value, seen, entered);
                    break;
                case TypeParameterType p when p.Symbol.Limits.Any(face => face.TextOnly):
                    // T19 with A10: a limit that every type with a text meets, whose argument the walk does not see: the Text() of every
                    // class, and the text of every data type, each instantiation of a generic one the program builds (section 5)
                    TextMethods(sets.AllClasses().Select(x => x.TextMethod), named: false);
                    foreach (var x in sets.AllData())
                    {
                        if (x.IsGeneric)
                        {
                            unit.Edges.Add(new Edge(new Each(x), null));
                        }
                        else
                        {
                            Text(new DataType(x, []), seen, entered);
                        }
                    }

                    break;
                case TypeParameterType { Symbol.ClassLimit: { } limit }:
                    Text(new ClassType(limit), seen, entered); // T19, A9: the Text() of the class limit and of every class derived from it (K6)
                    break;
                case TypeParameterType p when p.Symbol.Limits.Any(face => face.TextMethod is not null):
                    foreach (var face in p.Symbol.Limits.Where(face => face.TextMethod is not null))
                    {
                        Text(new InterfaceType(face), seen, entered); // T19, A10: the Text() of every class that implements a limit that declares it (K6)
                    }

                    break;
                case TypeParameterType when sets.reach:
                    break; // A10: `no-text`, which the checker reported
                case TypeParameterType p:
                    throw new InvalidOperationException($"the text of the type parameter `{p.Symbol.Name}`, whose argument the walk does not see: no program the checker reads reaches it, since the checker reports the text of a type parameter whose limits declare no `string Text()` as `no-text` (A10), and the walk reads a generic data type derived from the type it makes text of only for each instantiation the program builds, which names every type argument (section 5)");
                default:
                    break; // a text the runtime makes, which runs no code of the program
            }
        }

        // `named`: the methods are those of a class and of the classes derived from it, so that a single one is the one that runs (K20)
        private void TextMethods(IEnumerable<FunctionSymbol?> methods, bool named)
        {
            var each = methods.OfType<FunctionSymbol>().Distinct().ToList();
            unit.Edges.AddRange(each.Select(m => new Edge(m, null, Sure: named && each.Count == 1)));
        }

        // U25, U27: the policy a spawn gives its actor: its own, else the type's default, null where none is written, the default `restart`
        private static CrashPolicy? Policy(SpawnExpression s, ClassSymbol actor) =>
            s.Policy ?? actor.Declaration.Clauses?.FirstOrDefault(c => c.Policy is not null)?.Policy;
    }
}

/// <summary>
/// U57: where the reference a call goes through, or an argument it passes, comes from in the unit of code that holds it: the actor
/// itself (<see cref="Self"/>), a parameter of the unit's function by its place, a field of the actor or an item of the list
/// such a field holds (<see cref="Of"/>), the one actor of a <c>per node</c> type through its name (<see cref="Named"/>), or anything
/// else (<see cref="Other"/>).
/// </summary>
public readonly record struct Origin(int Parameter, FieldSymbol? Field = null, bool Item = false, ClassSymbol? Actor = null)
{
    /// <summary><c>this</c> as a value inside an actor, its own reference (U10), or a local without <c>mut</c> that holds it.</summary>
    public static readonly Origin Self = new(-1);

    /// <summary>A field of a class or a data type, an item of a collection a field of an actor does not hold, a capture in a lambda, a call's result, or a local with <c>mut</c>.</summary>
    public static readonly Origin Other = new(-2);

    /// <summary>A field of the actor, or with <paramref name="item"/> an item of the list it holds.</summary>
    public static Origin Of(FieldSymbol field, bool item = false) => new(-3, field, item);

    /// <summary> U55: the one actor of a <c>per node</c> type, named through its name, the same in every unit, so that it passes through
    /// every edge as <see cref="Self"/> does, a lambda's among them, and is the actor itself in the code of that actor's messages.
    /// </summary>
    public static Origin Named(ClassSymbol actor) => new(-4, Actor: actor);
}

/// <summary>
/// U57: a write of a field of an actor that the actor's code makes: an assignment of the field, or with
/// <see cref="Item"/> an item put into the list it holds, by <c>Add</c>, <c>Insert</c>, an assignment of an item or a list literal
/// assigned to it, and where the value comes from in the unit's terms; a write the loops cannot follow, a field passed to a <c>mut</c>
/// parameter or <c>AddRange</c> among them, takes <see cref="Origin.Other"/>.
/// </summary>
public sealed record FieldWrite(FieldSymbol Field, bool Item, Origin Value, int Line);

/// <summary>
/// What a site of an actor's code is (U56): a call that waits (U4), a <c>send</c> (U6), a <c>spawn</c> (U2) or the start of a
/// <c>per node</c> actor that a message to its name can make (U52), an edge into its construction as a <c>spawn</c>'s is.
/// </summary>
public enum SiteKind
{
    Wait,
    Send,
    Spawn,
    Start,
}

/// <summary>
/// A call through an actor's reference, or a <c>spawn</c>, as the walk met it in a unit of code (U56): the call, the actor it reaches or
/// makes, the method it calls (null for a <c>spawn</c> and a start), where its receiver and each of its arguments, by the parameter it fills, of the
/// primary constructor for a <c>spawn</c>, come from in that unit (U57), the file it stands in, 0 for the program's and 1 for
/// <c>std/</c>, its line, and the method of the interface a call through one names, null for any other site (U1).
/// </summary>
public sealed record ActorSite(CallExpression Call, ClassSymbol Actor, FunctionSymbol? Method, SiteKind Kind, Origin Receiver, IReadOnlyList<Origin> Arguments, int File, int Line, FunctionSymbol? Face = null)
{
    /// <summary>U58: the line of the word <c>vouch</c> before the call, 0 where none stands.</summary>
    public int Vouch => Call.Vouch;
}

/// <summary>A site an entry of an actor's code reaches: <see cref="Through"/> names the unit it stands in where that is not the entry itself, <see cref="Receivers"/> holds the origins its receiver can have in the entry's terms, and <see cref="Arguments"/> those of each of its arguments, by the parameter it fills (U57).</summary>
public sealed record ReachedSite(ActorSite Site, string? Through, IReadOnlyCollection<Origin> Receivers, IReadOnlyList<IReadOnlyCollection<Origin>> Arguments);

/// <summary>A write of a field an entry reaches, with the origins its value can have in the entry's terms (U57).</summary>
public sealed record ReachedWrite(FieldWrite Write, IReadOnlyCollection<Origin> Values);

/// <summary>
/// An entry of an actor's code (U56): its construction, whose <see cref="Method"/> is null, or a method it declares, with the sites its code
/// reaches, the writes of its actor's fields it reaches, and whether code of the program calls it directly, as its own actor's code calls
/// its method (U10).
/// </summary>
public sealed record ActorEntry(string Name, FunctionSymbol? Method, IReadOnlyList<ReachedSite> Sites, IReadOnlyList<ReachedWrite> Writes, bool Direct);

/// <summary>Y9: a use of a class or an actor in the code: its construction, where <paramref name="Member"/> is null, or a call, a read or an assignment of the method, the property or the field that is.</summary>
internal sealed record CodeUse(Expression At, ClassSymbol Type, object? Member);

/// <summary>Y9: what a test reaches (<see cref="ThrowSets.ReachedBy"/>): the declarations whose code it runs, and the uses of the types its <c>mock</c>s swap.</summary>
internal sealed record ReachedCode(IReadOnlySet<Statement> Declarations, IReadOnlyList<(Mock Mock, CodeUse Use)> Uses);

/// <summary>The code of an actor by its entries (U56).</summary>
public sealed record ActorCode(ClassSymbol Actor, IReadOnlyList<ActorEntry> Entries);
