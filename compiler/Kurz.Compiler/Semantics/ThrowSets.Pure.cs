using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary> F19: what the code that has to be <c>pure</c> reaches, a lambda whose type says <c>pure</c> and a function that says it
/// (assumed). The walk of the sets finds the code such a unit runs, the bodies of the lambdas it makes in it, and each unit says what it
/// does to what stands outside of it: a fact, which is one under a condition where it stands in what the unit was handed. A change of a
/// parameter's instance is no fact of the function that makes it, and is one of the caller that hands it an instance from outside. So every
/// unit has, beside its facts, where each of its values comes from, in its own terms: from outside, from the instance a parameter holds,
/// from what that instance reaches, and from a function value a parameter holds; an instance the unit makes has none of them. Both are read
/// until nothing grows, over the units that code which has to be pure reaches.
/// </summary>
public sealed partial class ThrowSets
{
    /// <summary>
    /// F19: the built-in calls that reach outside of the code that makes them, wherever they stand. Together with <see cref="Changing"/>,
    /// <see cref="Trusted"/> and <see cref="Calculating"/> it holds every <see cref="CallKind"/>, each once: a test holds the four to that,
    /// so that a new kind cannot be added without a decision.
    /// </summary>
    public static IReadOnlySet<CallKind> Reaching { get; } = new HashSet<CallKind>
    {
        CallKind.CacheRemove, CallKind.CacheClear, CallKind.Print, CallKind.ErrorPrint, CallKind.Log, CallKind.ActorCall, CallKind.ActorSend,
        CallKind.ViewOpen, CallKind.ViewForEach,
        CallKind.FileOpen, CallKind.FileCreate, CallKind.FileReadAll, CallKind.FileReadAllLines, CallKind.FileWriteAll, CallKind.FileDelete,
        CallKind.FileRename, CallKind.FileSize, CallKind.FileExists, CallKind.FileModified, CallKind.FileRead, CallKind.FileFill,
        CallKind.FileConsume, CallKind.FileSeek, CallKind.FileOpenOrCreate, CallKind.FileCreateOne, CallKind.FileFlush, CallKind.FileLock, CallKind.FileTryLock,
        CallKind.FileSetLength, CallKind.FileWrite, CallKind.FileClose, CallKind.FileLines,
        CallKind.FileKindOf, CallKind.FileLinkTarget, CallKind.FileCreateLink, CallKind.FileGetMode, CallKind.FileSetMode,
        CallKind.DirectoryCreate, CallKind.DirectoryCreateOne, CallKind.DirectoryList, CallKind.DirectoryDelete, CallKind.DirectoryFlush, CallKind.DirectoryCreateLink,
        CallKind.DirectoryWatchNew, CallKind.DirectoryWatchAdded, CallKind.DirectoryWatchTaken, CallKind.DirectoryWatchEnded,
        CallKind.StdinLines, CallKind.StdinRead, CallKind.StdinReadLine, CallKind.StdinReadAll, CallKind.StdinReadKey, CallKind.StdoutClearScreen,
        CallKind.CommandNew, CallKind.CommandAdd, CallKind.CommandArgs, CallKind.CommandStream, CallKind.CommandInput, CallKind.CommandTimeout,
        CallKind.CommandOutput, CallKind.CommandStatus, CallKind.CommandSpawn, CallKind.ChildWait, CallKind.ChildWaitWithOutput, CallKind.ChildKill,
        CallKind.TcpBind, CallKind.TcpConnect, CallKind.TcpAccept, CallKind.TcpSetReadTimeout, CallKind.TcpSetWriteTimeout,
        CallKind.TcpSetAcceptTimeout, CallKind.TcpShutdownWrite, CallKind.TcpSplit, CallKind.TcpSetNoDelay, CallKind.TcpWriteWithin,
        CallKind.EnvironmentArgs, CallKind.EnvironmentVariable, CallKind.EnvironmentExit, CallKind.EnvironmentSleep, CallKind.EnvironmentNextSignal, CallKind.EnvironmentCurrentDirectory, CallKind.EnvironmentProcessPath,
        CallKind.SecureRandom, CallKind.RetryCount, CallKind.EveryInterval,
    };

    /// <summary>F19: the built-in calls that change the value they are called on, which is a change outside where that value stands in an instance from there.</summary>
    public static IReadOnlySet<CallKind> Changing { get; } = new HashSet<CallKind>
    {
        CallKind.ListAdd, CallKind.ListAddRange, CallKind.ListInsert, CallKind.ListRemoveAt, CallKind.ListClear, CallKind.ListReverse,
        CallKind.ListSort, CallKind.ListSortUnstable, CallKind.ListSortBy, CallKind.ListAddEndian, CallKind.MapRemove, CallKind.MapClear,
        CallKind.HasherUpdate, CallKind.HasherFinish, CallKind.TextBuilderAppend, CallKind.TextBuilderAppendLine, CallKind.TextBuilderAppendJoin,
        CallKind.TextBuilderInsert, CallKind.TextBuilderRemove, CallKind.TextBuilderReplace, CallKind.TextBuilderClear,
        CallKind.TextBuilderEnsureCapacity,
    };

    /// <summary>F19: the built-in calls on raw memory, which nobody can look into: they reach outside in a program and are the library's own business in <c>std/</c>.</summary>
    public static IReadOnlySet<CallKind> Trusted { get; } = new HashSet<CallKind>
    {
        CallKind.CFunction, CallKind.PointerConversion, CallKind.AtomicFromPtr, CallKind.Atomic, CallKind.Fence, CallKind.FromRaw,
        CallKind.StringAllocate, CallKind.ListAllocate,
    };

    /// <summary>F19: the calls that reach nothing of their own: those the walk follows into their code, and the built-in ones that give a value made of their arguments.</summary>
    public static IReadOnlySet<CallKind> Calculating { get; } = new HashSet<CallKind>
    {
        CallKind.Function, CallKind.Value, CallKind.Method, CallKind.DataMethod, CallKind.ClassNew, CallKind.DataNew,
        CallKind.Conversion, CallKind.ListNew, CallKind.MapNew, CallKind.QueryOrder, CallKind.QueryBefore, CallKind.QuerySum,
        CallKind.QueryMean, CallKind.QueryAverage, CallKind.QueryAt, CallKind.SizeOf,
        CallKind.FromUtf8, CallKind.FromUtf8Lossy, CallKind.EnumFrom, CallKind.FlagsFrom, CallKind.FlagsHas, CallKind.ListIndexOf,
        CallKind.ListIndexOfRun, CallKind.ListContains, CallKind.StringSearch, CallKind.StringTrim, CallKind.StringSplit, CallKind.StringReplace,
        CallKind.StringCase, CallKind.StringSubstring, CallKind.Parse, CallKind.TimeFrom, CallKind.FromBits, CallKind.FromEndian,
        CallKind.MultiplyHigh, CallKind.Math, CallKind.StringJoin, CallKind.BlackBox, CallKind.LayoutWrite, CallKind.LayoutRead, CallKind.SecretDeclassify, CallKind.SecretSelect, CallKind.MapContainsKey,
        CallKind.Hash, CallKind.HmacHash, CallKind.HexEncode, CallKind.HexDecode, CallKind.RegexNew, CallKind.HasherNew, CallKind.HmacNew,
        CallKind.HmacVerify, CallKind.FixedTimeEqual, CallKind.TextBuilderNew, CallKind.TextBuilderToString, CallKind.Intrinsic,
        CallKind.PathDirectoryName, CallKind.PathFileName, CallKind.PathExtension, CallKind.PathCombine,
        CallKind.FileEmbed, CallKind.FileEmbedText, CallKind.DirectoryEmbed, // S43: the build read them
    };

    /// <summary>
    /// F19: the functions of the runtime that <c>std/</c> calls by the folder's name, each with what it does outside, or null where it is
    /// the library's own business, its memory and its locks. A test holds the table to the calls of <c>std/</c>.
    /// </summary>
    public static IReadOnlyDictionary<string, string?> OfTheRuntime { get; } = new Dictionary<string, string?>
    {
        ["Unguessable"] = "draws random bytes",
        ["Random"] = "draws random bytes",
        ["CloseFile"] = "closes a file",
        ["FirstNote"] = "counts the notes of the process",
        ["Left"] = null,
        ["Entered"] = null,
        ["Memory"] = null,
        ["Resize"] = null,
        ["Release"] = null,
        ["JobFell"] = null,
        // what the build answers as a constant (Y14)
        ["FencedBuild"] = null,
        ["CountedBuild"] = null,
        ["ReleaseBuild"] = null,
        ["HeldLimit"] = null,
        // the line of a fenced block freed with another size, before the process ends as at any crash
        ["Write"] = null,
        // how the system the program runs on writes a path, read from the path's bytes alone (S35)
        ["Separator"] = null,
        ["RootBytes"] = null,
        ["PrefixBytes"] = null,
        ["SlashIsName"] = null,
    };

    /// <summary>F19: the classes of <c>std/</c> whose fields keep what a pattern was compiled into, so that a change of them is seen by no caller.</summary>
    public static IReadOnlySet<string> Caching { get; } = new HashSet<string> { "Regex", "RegexThreads", "RegexDfa" };

    private readonly bool pure;
    private readonly Dictionary<KurzType, (bool Instances, bool Functions)> holds = [];
    private readonly Dictionary<KurzType, bool> reaches = [];

    // the places a value can come from, as bits: outside of the code that has to be pure, a lambda that the unit writes itself, a function value of
    // any unit whose type says `pure`, and three for each parameter, the value a method is called on first: the instances it holds, those that
    // these reach, and the function values in both. A function with more parameters than there are bits has its last ones as one, which refuses
    // too much rather than too little
    private static readonly UInt128 Nowhere = UInt128.Zero;
    private static readonly UInt128 Elsewhere = UInt128.One;
    private static readonly UInt128 Written = UInt128.One << 1;
    private static readonly UInt128 Promised = UInt128.One << 2;
    private const int MostSlots = 41;

    private static UInt128 OwnOf(int slot) => UInt128.One << (3 + (3 * Math.Min(slot, MostSlots - 1)));

    private static UInt128 BelowOf(int slot) => OwnOf(slot) << 1;

    private static UInt128 CallsOf(int slot) => OwnOf(slot) << 2;

    /// <summary>Where a value comes from: the instances it holds, the instances these reach, and the function values in either.</summary>
    private readonly record struct From(UInt128 Own, UInt128 Below, UInt128 Calls)
    {
        public static readonly From Outside = new(Elsewhere, Elsewhere, Elsewhere);

        public UInt128 All => Own | Below;

        /// <summary>The value where it is not told which of its instances is meant.</summary>
        public From Flat => new(All, All, Calls);

        public static From Slot(int slot) => new(OwnOf(slot), BelowOf(slot), CallsOf(slot));

        public static From operator |(From a, From b) => new(a.Own | b.Own, a.Below | b.Below, a.Calls | b.Calls);
    }

    /// <summary>What a unit does to what stands where <paramref name="Where"/> says, at a line of it, in words that follow its name.</summary>
    private sealed record Fact(UInt128 Where, int Line, string Does);

    /// <summary>What the pass knows of a unit: the nodes its walk met, and where its values come from.</summary>
    private sealed class Flow
    {
        public SemanticModel? Model { get; set; }

        public int File { get; set; }

        public ClassSymbol? Owner { get; set; }

        /// <summary>The nodes of the unit's code, each with whether it stands in a lambda the unit writes, and in one that it gives as its result.</summary>
        public List<(Node Node, bool InLambda, bool InGiven)> Nodes { get; } = [];

        /// <summary>The edges each node added, by the node.</summary>
        public Dictionary<Node, List<Edge>> At { get; } = new(ReferenceEqualityComparer.Instance);

        /// <summary>The parameters of the unit's function by their slots, the value a method is called on having 0.</summary>
        public Dictionary<VariableSymbol, int> Slots { get; } = new(ReferenceEqualityComparer.Instance);

        /// <summary>What the variables that the unit declares hold.</summary>
        public Dictionary<VariableSymbol, From> Held { get; } = new(ReferenceEqualityComparer.Instance);

        /// <summary>The values that go into the fields of the instance the unit makes.</summary>
        public List<Expression> Fields { get; } = [];

        /// <summary>The nodes that reach an actor through an interface.</summary>
        public HashSet<Node> Messages { get; } = new(ReferenceEqualityComparer.Instance);

        public Dictionary<Expression, From> Read { get; } = new(ReferenceEqualityComparer.Instance);

        public From Returned { get; set; }

        public From FromLambdas { get; set; }

        public From Broken { get; set; }

        /// <summary>What the unit hands to the function values it calls, the parameters of the lambdas it writes among them.</summary>
        public From Handed { get; set; }

        /// <summary>
        /// What of <see cref="Handed"/> goes to a function value whose type does not say <c>pure</c>. One that says it goes there too
        /// (F19), and what a pure function is handed it can change.
        /// </summary>
        public From HandedOn { get; set; }

        /// <summary>What the unit writes into a field of any instance: every instance it reads one from can have it.</summary>
        public From Stored { get; set; }

        /// <summary>What a <c>mut</c> parameter holds at the end, by its slot.</summary>
        public Dictionary<int, From> Out { get; } = [];

        /// <summary>The places where the unit changes something or calls a function value: it reaches outside where one of them is there.</summary>
        public UInt128 Breaks { get; set; }
    }

    // ---- the walk, which keeps the nodes it meets -----------------------------------------------------------------------------

    private sealed partial class Walk
    {
        private int lambdas;
        private int given; // how many lambdas around the code are the unit's result or stand in it
        private bool begun;
        private int sitesBound; // how many of the unit's sites have the node that sends the message

        /// <summary>The lambda that the unit gives as its result, which it makes and does not run.</summary>
        public Expression? Gives { get; set; }

        public void Expression(Expression e)
        {
            if (!sets.pure)
            {
                Reads(e);
                return;
            }

            Meet(e);
            var edges = unit.Edges.Count;
            var sites = unit.Sites.Count;
            switch (e)
            {
                case LambdaExpression l:
                    if (!model.HasLambda(l))
                    {
                        break;
                    }

                    foreach (var parameter in model.LambdaOf(l).Parameters)
                    {
                        unit.Flow.Held.TryAdd(parameter, default);
                    }

                    if (!model.LambdaOf(l).Type.Pure)
                    {
                        // the body of a lambda is read as code of the unit that writes it, whoever calls it; one whose type says `pure` is read by itself
                        var gives = given > 0 || ReferenceEquals(l, Gives);
                        lambdas++;
                        given += gives ? 1 : 0;
                        Optional(l.ExpressionBody);
                        if (l.BlockBody is { } body)
                        {
                            Statement(body);
                        }

                        given -= gives ? 1 : 0;
                        lambdas--;
                    }

                    break;
                case SpawnExpression or AttemptExpression or CachedExpression:
                    break; // each reaches outside itself, whatever its code does
                default:
                    Reads(e);
                    break;
            }

            Bind(e, edges, sites);
        }

        public void Statement(Statement s)
        {
            if (!sets.pure)
            {
                Reads(s);
                return;
            }

            Meet(s);
            if (s is ReturnStatement { Value: LambdaExpression made } && lambdas == 0)
            {
                Gives = made;
            }

            var edges = unit.Edges.Count;
            var sites = unit.Sites.Count;
            if (s is not (SendStatement or WithinStatement or Block { Parallel: true }) && !(s is RawBlock or AsmStatement && file == 0))
            {
                Reads(s);
            }

            Bind(s, edges, sites);
        }

        private void Meet(Node node)
        {
            if (written)
            {
                return;
            }

            var flow = unit.Flow;
            if (!begun)
            {
                begun = true;
                flow.Model = model;
                flow.File = file;
                flow.Owner ??= inside;
                var first = parameters is [{ Name: "this" }, ..] ? 0 : 1; // D16: a data type's method has its value as its first parameter
                for (var i = 0; i < (parameters?.Count ?? 0); i++)
                {
                    if (parameters![i] is { } parameter)
                    {
                        flow.Slots[parameter] = i + first;
                    }
                }
            }

            flow.Nodes.Add((node, lambdas > 0, given > 0));
            Declared(node);
            foreach (var arm in ArmsOf(node))
            {
                Declared(arm.Pattern);
            }

            if (node is ForInStatement { Second: { } second })
            {
                Declared(second);
            }
        }

        private void Declared(Node node)
        {
            if (model.Declares(node))
            {
                unit.Flow.Held.TryAdd(model.DeclarationOf(node), default);
            }
        }

        // the edges the node added are its own, but for those of function values, which the pass follows by where the value comes from, and those into another actor's code
        private void Bind(Node node, int edges, int sites)
        {
            var flow = unit.Flow;
            for (var i = unit.Edges.Count - 1; i >= edges; i--)
            {
                var edge = unit.Edges[i];
                if (edge.At is not null)
                {
                    continue; // of a node in this one
                }

                if (edge.Unit is Valued or Native or LambdaExpression or Root || edge.Crosses)
                {
                    unit.Edges.RemoveAt(i);
                    continue;
                }

                edge.At = node;
                if (!flow.At.TryGetValue(node, out var at))
                {
                    flow.At[node] = at = [];
                }

                at.Add(edge);
            }

            if (node is Expression && unit.Sites.Skip(Math.Max(sites, sitesBound)).Any(s => !s.Call.OfQuery))
            {
                flow.Messages.Add(node); // the innermost node around the call, which is bound before those around it
                sitesBound = unit.Sites.Count;
            }
        }
    }

    private static IReadOnlyList<MatchArm> ArmsOf(Node node) => node switch
    {
        MatchExpression m => m.Arms,
        MatchStatement m => m.Arms,
        ElseExpression e => e.Arms,
        ForInStatement { Arms: { } arms } => arms,
        _ => [],
    };

    // ---- what holds what ------------------------------------------------------------------------------------------------------

    // whether a value of the type can hold an instance of a class or an actor, and whether it can hold a function value
    private (bool Instances, bool Functions) Holds(KurzType type)
    {
        if (!holds.TryGetValue(type, out var found))
        {
            holds[type] = found = Holds(type, []);
        }

        return found;
    }

    // whether a value of the type can lead to an instance behind the one it is: a class none of whose fields can hold one keeps nothing that it is handed
    private bool Reaches(KurzType type)
    {
        if (!reaches.TryGetValue(type, out var found))
        {
            reaches[type] = found = (Types.NonNull(type) ?? type) is ClassType { Symbol: { IsActor: false } symbol }
                ? FieldsOf(symbol, []).ToList().Any(f => Holds(f).Instances)
                : Holds(type).Instances;
        }

        return found;
    }

    // K7, T19: an instance can be of a class derived from the one, whose fields are more, and one of a generic class for any of its instances
    private IEnumerable<KurzType> FieldsOf(ClassSymbol symbol, HashSet<object> seen)
    {
        var declared = symbol.Declared;
        return AllClasses().Where(x => x.Chain.Any(b => ReferenceEquals(b.Declared, declared))).Append(symbol).SelectMany(x => x.Chain).Where(seen.Add)
            .SelectMany(x => x.Fields).Select(f => f.Type).Concat(symbol.TypeArguments);
    }

    private (bool Instances, bool Functions) Holds(KurzType type, HashSet<object> seen)
    {
        switch (type)
        {
            case ClassType { Symbol: { IsActor: false } symbol }:
                return (true, Any(FieldsOf(symbol, seen)).Functions);

            case ActorType:
                return (true, false); // a method that is vouched for sends to it, whatever holds it
            case WeakRefType w:
                return Holds(w.Target, seen);
            case ClassType or InterfaceType or FunctionType:
                return (true, true);
            case TypeParameterType p:
                return p.Symbol.Constant is null ? (true, true) : (false, false);
            case ListType l:
                return Holds(l.Element, seen);
            case ParallelViewType v:
                return Holds(v.Element, seen);
            case MapType m:
                return Any([m.Key, m.Value]);
            case UnionType { Named: { } named } when !seen.Add(named):
                return (false, false);
            case UnionType u:
                return Any(u.Cases);
            case DataType d:
                {
                    // D16: a value of the type can be one of a type derived from it, whose fields are more, those of type parameters of its own among them. What
                    // a field takes of the type's own, the parameter or `V.FieldType<A>` of it (T33), its arguments say
                    var map = MapOf(d);
                    var fields = AllData().Where(x => x.Chain.Contains(d.Symbol) && seen.Add(x)).SelectMany(x => x.Fields).Select(f => f.Type);
                    return Any(d.TypeArguments.Concat(map is null ? fields : fields.Select(t => Types.Substitute(t, map))));
                }

            default:
                return (false, false);
        }

        (bool Instances, bool Functions) Any(IEnumerable<KurzType> types)
        {
            var (instances, functions) = (false, false);
            foreach (var one in types.ToList())
            {
                var held = Holds(one, seen);
                instances |= held.Instances;
                functions |= held.Functions;
            }

            return (instances, functions);
        }
    }

    // what is read from a field of a value: a class's instance gives what it reaches, and any other value what it holds itself
    private static From Down(From v, KurzType type) => type switch
    {
        ClassType or ActorType or InterfaceType => new From(v.Below, v.Below, v.Calls),
        UnionType u => u.Cases.Select(c => Down(v, c)).Aggregate(default(From), (a, b) => a | b),
        TypeParameterType => v.Flat,
        _ => v,
    };

    // ---- the pass over one unit -----------------------------------------------------------------------------------------------

    /// <summary>
    /// One reading of a unit's nodes with what is known of the units it runs: what grows of its flow, and, where <paramref name="facts"/> is given,
    /// the facts of its own code.
    /// </summary>
    private sealed class Reading(ThrowSets sets, object key, Unit unit, List<Fact>? facts = null)
    {
        private readonly Flow flow = unit.Flow;
        private bool grew;

        // the variable an instance's code reads its fields through, and one the unit's own code does not declare: a lambda that is read by
        // itself has it from outside, and the code that makes a value has the arguments it is made of
        private From Of(VariableSymbol v)
        {
            if (flow.Slots.TryGetValue(v, out var slot))
            {
                return From.Slot(slot) | flow.Held.GetValueOrDefault(v);
            }

            if (flow.Held.TryGetValue(v, out var held))
            {
                return held;
            }

            return key is LambdaExpression or Lone ? From.Outside
                : v.Name == "this" ? From.Slot(0)
                : key is Construction or ConstructorSymbol or Made ? new From(BelowOf(0), BelowOf(0), CallsOf(0))
                : From.Outside;
        }

        private KurzType? Typed(Expression e) => flow.Model!.HasType(e) ? flow.Model.TypeOf(e).Type : null;

        private From Of(Expression e)
        {
            if (flow.Read.TryGetValue(e, out var known))
            {
                return known;
            }

            flow.Read[e] = default; // an expression that reads itself through a loop's value is read again at the reading after this one
            var from = e is ThisExpression ? This(e) : Held(Typed(e), Raw(e));
            flow.Read[e] = from;
            return from;
        }

        private From This(Expression e) => flow.Model!.IsImplicitField(e, out var self, out _) ? Of(self) : key is LambdaExpression or Lone ? From.Outside : From.Slot(0);

        // what a value of the type can hold of that: a number holds nothing, and what an instance reaches is what anybody wrote into one, too, where a field of
        // it can hold that
        private From Held(KurzType? type, From v)
        {
            if (type is null)
            {
                return v;
            }

            var (instances, functions) = sets.Holds(type);
            return new From(
                instances && type is not FunctionType ? v.Own : Nowhere,
                sets.Reaches(type) ? v.Below | flow.Stored.All : Nowhere,
                (functions ? v.Calls | (type is FunctionType ? Nowhere : flow.Stored.Calls) : Nowhere) | (Functions(type).Any(f => f.Pure) ? Promised : Nowhere));
        }

        private From Raw(Expression e)
        {
            var model = flow.Model!;
            switch (e)
            {
                case ParenthesizedExpression p:
                    return Of(p.Inner);
                case NameExpression or MemberAccess or TypeMemberAccess when model.PropertyCallOf(e) is not null:
                    return Result(e);
                case NameExpression n when model.IsImplicitField(n, out var self, out var field) && field is not null:
                    return Down(Of(self), self.Type);
                case NameExpression n when model.IsVariable(n):
                    return Of(model.VariableOf(n));
                case MemberAccess m when Typed(m.Target) is { } target:
                    return Down(Of(m.Target), target);
                case NameExpression or MemberAccess or TypeMemberAccess:
                    return From.Outside; // a value the whole program shares, which holds something where its type can
                case CallExpression:
                    return Result(e);
                case ChainValue c:
                    return Of(c.Of);
                case ListLiteral l:
                    return Together(l.Items);
                case IndexExpression i:
                    return Of(i.Target);
                case UnaryExpression u:
                    return Typed(u.Operand) is PointerType ? From.Outside : Of(u.Operand);
                case BinaryExpression b:
                    return Of(b.Left) | Of(b.Right);
                case ConditionalExpression c:
                    return Of(c.Then) | Of(c.Else);
                case WithExpression w:
                    return Of(w.Target) | Together(w.Assignments.Select(a => a.Value)) | Ended(w);
                case LambdaExpression l when model.HasLambda(l):
                    {
                        var captured = model.LambdaOf(l).Captures.Select(v => Held(v.Type, Of(v))).Aggregate(flow.FromLambdas, (a, b) => a | b);
                        return new From(Nowhere, captured.All, captured.Calls | (model.LambdaOf(l).Type.Pure ? Promised : Written));
                    }

                case MatchExpression m:
                    return m.Arms.Select(a => Last(a.Body)).Aggregate(default(From), (a, b) => a | b);
                case ElseExpression x:
                    return x.Arms.Select(a => Last(a.Body)).Aggregate(Of(x.Call), (a, b) => a | b);
                case LoopExpression:
                    return flow.Broken;
                case KeywordExpression k:
                    return Last(k.Expansion);
                default:
                    return default;
            }
        }

        // the value a statement gives where one is wanted: that of its last expression, on each way through it
        private From Last(Statement s) => s switch
        {
            ExpressionStatement x => Of(x.Expression),
            Block { Statements: [.., var last] } => Last(last),
            IfStatement i => Last(i.Then) | (i.Else is { } otherwise ? Last(otherwise) : default),
            MatchStatement m => m.Arms.Select(a => Last(a.Body)).Aggregate(default(From), (a, b) => a | b),
            _ => default,
        };

        private From Together(IEnumerable<Expression> list) => list.Select(Of).Aggregate(default(From), (a, b) => a | b);

        /// <summary>The call a node is: a read of a property is one, and so is what a call after <c>?.</c> and <c>T.Make</c> became.</summary>
        private CallExpression? CallAt(Node node)
        {
            var model = flow.Model!;
            var call = node switch
            {
                CallExpression c => c,
                Expression e => model.PropertyCallOf(e),
                _ => null,
            };
            while (call is not null)
            {
                if (model.IsMade(call, out var construction))
                {
                    call = construction;
                }
                else if (model.IsChainCall(call, out var chain))
                {
                    call = chain.Call;
                }
                else
                {
                    return model.HasCall(call) ? call : null;
                }
            }

            return null;
        }

        // the value a method is called on, where the call names one, and through which its place is written
        private static Expression? On(CallExpression c) => c.Callee is MemberAccess m ? m.Target : null;

        private From Receiver(CallExpression c, CallInfo info)
        {
            if (info.Function is { IsStatic: true } || info.Kind is CallKind.Function)
            {
                return default;
            }

            var on = On(c) is { } target ? Of(target) : flow.Slots.Keys.FirstOrDefault(v => v.Name == "this") is { } self ? Of(self) : key is LambdaExpression or Lone ? From.Outside : From.Slot(0);
            return info.Function is { Interface.TextOnly: true } ? on.Flat : on;
        }

        // what a function value gives: what it holds, which is what it took with it and what its body returns, and what it was handed
        private static From Given(From function) => new(function.Below, function.Below, function.Calls);

        private From Arguments(CallExpression c) =>
            c.Arguments.Select(a => IsFunction(a.Value) ? Given(Of(a.Value)) : Of(a.Value)).Aggregate(default(From), (a, b) => a | b);

        private bool IsFunction(Expression e) => Typed(e) is { } type && Functions(type).Any();

        private static IEnumerable<FunctionType> Functions(KurzType type) => type switch
        {
            FunctionType f => [f],
            UnionType u => u.Cases.OfType<FunctionType>(),
            _ => [],
        };

        // what the units a node runs return, in the terms of this one
        private From Ended(Node node) =>
            (flow.At.GetValueOrDefault(node) ?? []).Select(e => Through(e, sets.units[e.Unit].Flow.Returned)).Aggregate(default(From), (a, b) => a | b);

        private From Result(Expression e)
        {
            if (CallAt(e) is not { } c)
            {
                return e is CallExpression made ? Arguments(made) : default;
            }

            var info = flow.Model!.CallOf(c);
            switch (info.Kind)
            {
                case CallKind.Function or CallKind.Method or CallKind.DataMethod:
                    return Ended(e);
                case CallKind.ClassNew:
                    {
                        var into = Arguments(c);
                        return new From(Nowhere, into.All, into.Calls);
                    }

                case CallKind.DataNew:
                    return Arguments(c) | Ended(e);
                case CallKind.Value:
                    return (Given(Of(c.Callee)) | Arguments(c)).Flat;
                default:
                    return (On(c) is { } on && Typed(on) is not null ? Of(on) : default) | Arguments(c);
            }
        }

        // ---- a place in the terms of another unit ----------------------------------------------------------------------------

        // what the parameter in the slot of the unit an edge reaches holds, in the terms of this one
        private From Bound(Edge edge, int slot)
        {
            switch (edge.At)
            {
                case null:
                    return From.Slot(slot) | From.Slot(0).Flat; // a copy of the function, or a part of what the unit makes
                case Node node when CallAt(node) is { } c:
                    {
                        var info = flow.Model!.CallOf(c);
                        switch (info.Kind)
                        {
                            case CallKind.Function or CallKind.Method or CallKind.DataMethod:
                                return slot == 0 ? Receiver(c, info) : Argument(c, info, slot - 1);
                            case CallKind.ClassNew when slot > 0 && edge.Unit is ConstructorSymbol:
                                return Argument(c, info, slot - 1);
                            case CallKind.ClassNew:
                                {
                                    var made = Arguments(c);
                                    return slot == 0 ? new From(Nowhere, made.All, made.Calls) : made.Flat;
                                }

                            default:
                                return ((On(c) is { } on && Typed(on) is not null ? Of(on) : default) | Arguments(c)).Flat;
                        }
                    }

                case StringLiteral s:
                    return Together(s.Segments.OfType<HoleSegment>().Select(h => h.Expression)).Flat;
                case WithExpression w:
                    return (Of(w.Target) | Together(w.Assignments.Select(a => a.Value))).Flat;
                default:
                    return From.Outside;
            }
        }

        private From Argument(CallExpression c, CallInfo info, int parameter)
        {
            var from = default(From);
            for (var i = 0; i < c.Arguments.Count && i < info.Binding.Count; i++)
            {
                if (info.Binding[i] == parameter)
                {
                    from |= Of(c.Arguments[i].Value);
                }
            }

            return from;
        }

        public UInt128 Through(Edge edge, UInt128 where)
        {
            var from = where & (Elsewhere | Promised); // a pure function is one in every unit
            for (var slot = 0; slot < MostSlots && (where >> 3) != Nowhere; slot++)
            {
                if ((where & (OwnOf(slot) | BelowOf(slot) | CallsOf(slot))) == Nowhere)
                {
                    continue;
                }

                var bound = Bound(edge, slot);
                from |= ((where & OwnOf(slot)) != Nowhere ? bound.Own : Nowhere) | ((where & BelowOf(slot)) != Nowhere ? bound.Below : Nowhere) | ((where & CallsOf(slot)) != Nowhere ? bound.Calls : Nowhere);
            }

            return from;
        }

        private From Through(Edge edge, From v) => new(Through(edge, v.Own), Through(edge, v.Below), Through(edge, v.Calls));

        /// <summary>
        /// Where the unit an edge reaches has to stand outside for this one to: what one that promises to be pure does to the outside by itself is reported there. The lint of E9
        /// reads what the code does, whatever it promises (issue K1325).
        /// </summary>
        public UInt128 Broken(Edge edge)
        {
            var breaks = sets.units[edge.Unit].Flow.Breaks;
            return Through(edge, !sets.alone && edge.Unit is FunctionSymbol f && Promises(f) ? breaks & ~Elsewhere : breaks) & ~(Written | Promised);
        }

        // ---- what a reading adds -------------------------------------------------------------------------------------------------

        private void Report(UInt128 where, int line, Func<string> does)
        {
            where &= ~(Written | Promised);
            if (where == Nowhere)
            {
                return;
            }

            grew |= (flow.Breaks | where) != flow.Breaks;
            flow.Breaks |= where;
            facts?.Add(new Fact(where, line, does()));
        }

        private void Put(VariableSymbol v, From value)
        {
            var held = flow.Held.GetValueOrDefault(v);
            var more = held | Held(v.Type, value);
            if (more != held)
            {
                flow.Held[v] = more;
                grew = true;
            }
        }

        private void Store(From value)
        {
            var more = flow.Stored | new From(value.All, value.All, value.Calls);
            grew |= more != flow.Stored;
            flow.Stored = more;
        }

        private void Change(From instance, From value, int line, Func<string> what)
        {
            Store(value);
            if (flow.File != 1 || flow.Owner is not { } owner || !Caching.Contains(owner.Declared.Name))
            {
                Report(instance.Own, line, () => $"changes `{what()}` of an instance that stands outside");
            }
        }

        // the value goes to that place: into a variable, or into the instance that the place stands in
        private void To(Expression place, From value, int line)
        {
            var model = flow.Model!;
            switch (place)
            {
                case ParenthesizedExpression p:
                    To(p.Inner, value, line);
                    break;
                case ChainValue c:
                    To(c.Of, value, line); // N5: a change after `?.` stands where the chain's value does (issue K1310)
                    break;
                case NameExpression n when model.IsImplicitField(n, out var self, out var field) && field is not null:
                    Into(self, field.Name, value, line);
                    break;
                case NameExpression n when model.IsVariable(n):
                    To(model.VariableOf(n), value, line);
                    break;
                case MemberAccess m when Typed(m.Target) is { } type:
                    if (IsInstance(type))
                    {
                        Change(Of(m.Target), value, line, () => m.Member);
                    }
                    else if (type is not PointerType)
                    {
                        To(m.Target, value, line);
                    }
                    else
                    {
                        Store(value);
                    }

                    break;
                case IndexExpression i when Typed(i.Target) is not PointerType:
                    To(i.Target, value, line);
                    break;
                case ThisExpression t when model.IsImplicitField(t, out var self, out _):
                    To(self, value, line);
                    break;
                default:
                    Store(value); // memory behind a pointer, or a value nobody holds
                    break;
            }
        }

        private void To(VariableSymbol v, From value, int line)
        {
            if (v.Kind == VariableKind.Static)
            {
                Store(value);
                if (flow.File == 0)
                {
                    Report(Elsewhere, line, () => $"changes `{v.Name}`, which the whole program shares");
                }

                return;
            }

            if (Foreign(v))
            {
                Report(Elsewhere, line, () => $"changes `{v.Name}`"); // E9
                return;
            }

            Put(v, value);
        }

        // E9: whether a call alone on a line is read by itself and does not declare the variable, so that a change of it is seen by the code around
        private bool Foreign(VariableSymbol v) => key is Lone && !flow.Held.ContainsKey(v);

        private void Into(VariableSymbol self, string field, From value, int line)
        {
            if (IsInstance(self.Type))
            {
                Change(Of(self), value, line, () => field);
            }
            else if (Foreign(self))
            {
                Report(Elsewhere, line, () => $"changes `{field}`"); // E9
            }
            else
            {
                Put(self, value); // D16: a field of a data type's value, which the method has as its `mut` parameter
            }
        }

        private static bool IsInstance(KurzType type) => type is ClassType or ActorType or InterfaceType || (type is UnionType u && u.Cases.Any(IsInstance));

        // ---- the nodes ------------------------------------------------------------------------------------------------------------

        /// <summary>Reads the unit once; true where something of it grew.</summary>
        public bool Once()
        {
            flow.Read.Clear();
            if (flow.Model is null)
            {
                if (key is FunctionSymbol { Declaration: not null } f && sets.Site(f) is null)
                {
                    // a function of the runtime, which `std/` alone can call
                    var known = OfTheRuntime.TryGetValue(f.Name, out var does);
                    if (!known || (does is not null && !(sets.alone && AskingTheRuntime.Contains(f.Name))))
                    {
                        Report(Elsewhere, 0, () => does ?? $"calls `{f.Name}` of the runtime");
                    }
                }
            }
            else
            {
                foreach (var (node, inLambda, _) in flow.Nodes)
                {
                    Read(node, inLambda);
                }

                Defaults();
            }

            // nobody looks into what a function with `vouch pure` changes, so a method counts as one that changes what it is called on and all that this reaches;
            // the lint of E9 reads its code
            if (!sets.alone && key is FunctionSymbol vouched && Vouches(vouched))
            {
                Report(OwnOf(0) | BelowOf(0), vouched.Line, () => "says `vouch pure`, which counts as a change of what it is called on and of what that reaches, and some of it stands outside");
            }

            foreach (var edge in unit.Edges)
            {
                Run(edge);
            }

            // a lambda that leaves the unit is called by whoever has it, with anything
            if (((flow.Returned.Calls | flow.Stored.Calls | flow.Out.Values.Aggregate(Nowhere, (a, o) => a | o.Calls)) & Written) != Nowhere)
            {
                Hand(From.Outside);
            }

            foreach (var (parameter, slot) in flow.Slots.Where(p => p.Key.Mut))
            {
                Leave(slot, Of(parameter));
            }

            return grew;
        }

        private void Hand(From value)
        {
            grew |= (flow.Handed | value) != flow.Handed;
            flow.Handed |= value;
        }

        private void HandOn(From value)
        {
            grew |= (flow.HandedOn | value) != flow.HandedOn;
            flow.HandedOn |= value;
        }

        private void Leave(int slot, From value)
        {
            var held = flow.Out.GetValueOrDefault(slot);
            grew |= (held | value) != held;
            flow.Out[slot] = held | value;
        }

        private void Return(From value)
        {
            grew |= (flow.Returned | value) != flow.Returned;
            flow.Returned |= value;
        }

        // the values no call gives: the default of a parameter, the first value of a field, and what the body is where it is an expression
        private void Defaults()
        {
            foreach (var value in flow.Fields)
            {
                Store(Of(value));
            }

            if (key is FunctionSymbol f && (f.Real ?? f).Declaration is { } d)
            {
                foreach (var parameter in d.Parameters.Where(p => p.Default is not null && flow.Model!.Declares(p)))
                {
                    Put(flow.Model!.DeclarationOf(parameter), Of(parameter.Default!));
                }

                if (d.ExpressionBody is { } body)
                {
                    Return(Of(body));
                }
            }
            else if (key is LambdaExpression { ExpressionBody: { } value })
            {
                Return(Of(value));
            }
        }

        private void Read(Node node, bool inLambda)
        {
            var model = flow.Model!;
            foreach (var arm in ArmsOf(node))
            {
                if (model.Declares(arm.Pattern))
                {
                    Put(model.DeclarationOf(arm.Pattern), node switch
                    {
                        MatchExpression m => Of(m.Subject),
                        MatchStatement m => Of(m.Subject),
                        ElseExpression e => Of(e.Call),
                        ForInStatement l => Of(l.Collection),
                        _ => default,
                    });
                }
            }

            switch (node)
            {
                case VariableDeclaration { Value: { } value } v when model.Declares(v):
                    Put(model.DeclarationOf(v), Of(value));
                    break;
                case AssignOrDeclare a when model.IsImplicitField(a, out var self, out var field) && field is not null:
                    Into(self, field.Name, Of(a.Value), a.Line);
                    break;
                case AssignOrDeclare a when model.Declares(a):
                    Put(model.DeclarationOf(a), Of(a.Value));
                    break;
                case AssignOrDeclare a when model.Assigns(a):
                    To(model.AssignedVariableOf(a), Of(a.Value), a.Line);
                    break;
                case Assignment a:
                    To(a.Target, Of(a.Value), a.Line);
                    break;
                case ForInStatement l:
                    if (model.Declares(l))
                    {
                        Put(model.DeclarationOf(l), Of(l.Collection));
                    }

                    if (l.Second is { } second && model.Declares(second))
                    {
                        Put(model.DeclarationOf(second), Of(l.Collection));
                    }

                    break;
                case ReturnStatement { Value: { } value }:
                    if (inLambda)
                    {
                        Gives(Of(value));
                    }
                    else
                    {
                        Return(Of(value));
                    }

                    break;
                case BreakStatement { Value: { } value }:
                    grew |= (flow.Broken | Of(value)) != flow.Broken;
                    flow.Broken |= Of(value);
                    break;
                case LambdaExpression l when model.HasLambda(l) && !model.LambdaOf(l).Type.Pure:
                    foreach (var parameter in model.LambdaOf(l).Parameters)
                    {
                        Put(parameter, flow.Handed);
                    }

                    if (l.ExpressionBody is { } body)
                    {
                        Gives(Of(body));
                    }

                    break;
                case NameExpression n when !sets.alone && flow.File == 0 && model.IsVariable(n) && model.VariableOf(n) is { Kind: VariableKind.Static, Mut: true } shared:
                    Report(Elsewhere, n.Line, () => $"reads `{shared.Name}`, which the whole program can change");
                    break;
                case MemberAccess m when !sets.alone && (model.IsClockRead(m) || model.IsMonotonicRead(m) || (m.Member == "Elapsed" && Typed(m.Target) is { } read && (Types.NonNull(read) ?? read) is PrimitiveType { Kind: Primitive.Instant })): // S25: `t.Elapsed` is `instant.Now - t`
                    Report(Elsewhere, m.Line, () => "reads the clock");
                    break;
                case MemberAccess m when !sets.alone && model.IsProcessorRead(m):
                    Report(Elsewhere, m.Line, () => "reads `Environment.ProcessorCount`, which a limit can change"); // S34
                    break;
                case MemberAccess { Target: NameExpression stream } m when !sets.alone && model.TerminalReadOf(m) is not null:
                    Report(Elsewhere, m.Line, () => $"reads `{stream.Name}.IsTerminal`, which the start of the program decides"); // S42
                    break;
                case SpawnExpression s:
                    Report(Elsewhere, s.Line, () => "starts an actor");
                    break;
                case SendStatement s:
                    Report(Elsewhere, s.Line, () => "sends a message to an actor");
                    break;
                case AttemptExpression a:
                    Report(Elsewhere, a.Line, () => $"holds {(a.Word == "attempt" ? "an" : "a")} `{a.Word}`, whose block another actor runs");
                    break;
                case CachedExpression c:
                    Report(Elsewhere, c.Line, () => $"uses the cache `{c.Name}`");
                    break;
                case WithinStatement w:
                    Report(Elsewhere, w.Line, () => "holds a `within`, which reads the clock");
                    break;

                case Block { Parallel: true } b:
                    Report(Elsewhere, b.Line, () => "holds a `parallel` block, whose statements other actors run");
                    break;
                case RawBlock or AsmStatement when flow.File == 0:
                    Report(Elsewhere, node.Line, () => "holds raw code, which nobody looks into");
                    break;
            }

            if (CallAt(node) is { } call)
            {
                Call(node, call);
            }
        }

        private void Gives(From value)
        {
            grew |= (flow.FromLambdas | value) != flow.FromLambdas;
            flow.FromLambdas |= value;
        }

        private void Call(Node node, CallExpression c)
        {
            if (c.OfQuery)
            {
                // Q10: what a query asks of its table, in a block or of an actor of the store, counts as a change of it, as the package's own calls of a table do, which say `vouch pure`
                if (c.Callee is MemberAccess { Member: "Asked", Target: var of })
                {
                    Report(Of(of).All, node.Line, () => "asks a table that stands outside");
                }

                return;
            }

            var info = flow.Model!.CallOf(c);
            if (key is Lone)
            {
                Gone(c, info);
            }

            if (sets.alone && Asking.Contains(info.Kind))
            {
                return; // E9: it leaves what it asks as it was
            }

            if (Reaching.Contains(info.Kind))
            {
                Report(Elsewhere, node.Line, () => flow.File == 0 && info.Kind is not (CallKind.ActorCall or CallKind.ActorSend or CallKind.RetryCount or CallKind.EveryInterval)
                    ? $"calls `{Text(c.Callee)}`"
                    : Words(info.Kind, On(c) is { } handle ? Typed(handle) : null));
                return;
            }

            if (Trusted.Contains(info.Kind))
            {
                if (flow.File == 0)
                {
                    Report(Elsewhere, node.Line, () => $"calls `{Text(c.Callee)}`, which nobody looks into");
                }

                return;
            }

            if (flow.Messages.Contains(node))
            {
                Report(Elsewhere, node.Line, () => "can send a message to an actor");
            }

            if (info.Kind == CallKind.Value)
            {
                var given = Together(c.Arguments.Select(a => a.Value));
                var function = Of(c.Callee);
                if (Typed(c.Callee) is { } type && Functions(type).ToList() is { Count: > 0 } functions)
                {
                    if (functions.All(f => f.Pure))
                    {
                        // what a pure function is handed it can change, as this one can
                        Report(given.All, node.Line, () => $"hands an instance that stands outside to `{Text(c.Callee)}`, which can change it");
                    }
                    else
                    {
                        Report(function.Calls, node.Line, () => $"calls `{Text(c.Callee)}`, a function from outside that does not say `pure`");
                        HandOn(given);
                        if ((function.Calls & Promised) != Nowhere)
                        {
                            Report(given.All, node.Line, () => $"hands an instance that stands outside to `{Text(c.Callee)}`, which can be a pure function and change it");
                        }
                    }
                }
                else if (flow.File == 0)
                {
                    Report(Elsewhere, node.Line, () => $"calls `{Text(c.Callee)}`, which nobody looks into"); // R17
                }

                Hand(given);
                if (c.Arguments.Any(a => Typed(a.Value) is { } t && sets.Holds(t).Instances))
                {
                    Store(new From(function.Below | given.All, Nowhere, given.Calls));
                }

                return;
            }

            if (info.Kind is CallKind.Function or CallKind.Method or CallKind.DataMethod or CallKind.ClassNew or CallKind.DataNew)
            {
                return; // the edges of the node are read with every edge
            }

            var on = On(c);
            var values = c.Arguments.Where(a => !IsFunction(a.Value) || info.Kind is CallKind.ListAdd or CallKind.ListInsert).Select(a => a.Value).ToList();
            if (Changing.Contains(info.Kind) && on is not null)
            {
                To(on, Together(values), node.Line);
            }

            // M9, X8: a built-in call that takes a function value calls it, with what it is called on, but for `Add` and `Insert`, which keep it
            foreach (var argument in c.Arguments.Where(a => IsFunction(a.Value) && info.Kind is not (CallKind.ListAdd or CallKind.ListInsert)))
            {
                var handed = (on is not null && Typed(on) is not null ? Of(on) : default) | Together(values);
                Hand(handed | flow.FromLambdas | Given(Of(argument.Value)));
                if (Functions(Typed(argument.Value)!).All(f => f.Pure))
                {
                    Report(handed.All, node.Line, () => $"hands an instance that stands outside to `{Text(argument.Value)}`, which can change it");
                }
                else
                {
                    Report(Of(argument.Value).Calls, node.Line, () => $"calls `{Text(argument.Value)}`, a function from outside that does not say `pure`");
                    HandOn(handed);
                    if ((Of(argument.Value).Calls & Promised) != Nowhere)
                    {
                        Report(handed.All, node.Line, () => $"hands an instance that stands outside to `{Text(argument.Value)}`, which can be a pure function and change it");
                    }
                }
            }
        }

        // E9: what a call alone on a line takes from the code around it beside what its callee does: a value it moves, a place it can write, and a
        // value that `Benchmark.BlackBox` keeps the build from taking out
        private void Gone(CallExpression c, CallInfo info)
        {
            if (info.Kind == CallKind.BlackBox || c.Arguments.Any(a => a.Word == ArgumentWord.Move))
            {
                Report(Elsewhere, c.Line, () => "takes a value away");
            }

            foreach (var argument in c.Arguments.Where(a => a.Word == ArgumentWord.Mut))
            {
                To(argument.Value, default, c.Line);
            }
        }

        // what the unit an edge reaches does, in the terms of this one
        private void Run(Edge edge)
        {
            if (!Followed(edge))
            {
                return;
            }

            var reached = sets.units[edge.Unit].Flow;
            var breaks = Broken(edge);
            grew |= (flow.Breaks | breaks) != flow.Breaks;
            flow.Breaks |= breaks;
            Store(Through(edge, reached.Stored));
            Hand(Through(edge, reached.Handed));
            var handedOn = Through(edge, reached.HandedOn);
            HandOn(handedOn);
            if ((Through(edge, reached.Breaks) & Promised) != Nowhere)
            {
                // the unit calls a function value of this one through a type without the word, and that value's own type says `pure`
                Report(handedOn.All, LineOf(edge, key), () => $"hands {NameWithType(edge.Unit)} an instance that stands outside, beside a pure function, which can change it");
            }

            if (edge.At is null)
            {
                Return(Through(edge, reached.Returned));
                foreach (var (slot, value) in reached.Out)
                {
                    Leave(slot, Through(edge, value));
                }

                return;
            }

            if (reached.Out.Count == 0 || CallAt(edge.At) is not { } c)
            {
                return;
            }

            var info = flow.Model!.CallOf(c);
            foreach (var (slot, value) in reached.Out.ToList())
            {
                if (slot == 0)
                {
                    // D16: a `mut` method of a data type changes the value it is called on, in its place
                    if (On(c) is { } on)
                    {
                        To(on, Through(edge, value), edge.At.Line);
                    }
                    else if (flow.Slots.Keys.FirstOrDefault(v => v.Name == "this") is { } self)
                    {
                        Put(self, Through(edge, value));
                    }
                    else if (key is Lone)
                    {
                        Report(Elsewhere, edge.At.Line, () => "changes the value whose method it is"); // E9
                    }

                    continue;
                }

                for (var i = 0; i < c.Arguments.Count && i < info.Binding.Count; i++)
                {
                    if (info.Binding[i] == slot - 1 && c.Arguments[i].Word == ArgumentWord.Mut)
                    {
                        To(c.Arguments[i].Value, Through(edge, value), edge.At.Line);
                    }
                }
            }
        }

        // what is called, as the program writes it
        private static string Text(Expression e) => e switch
        {
            NameExpression n => n.Name,
            MemberAccess { Target: NameExpression or MemberAccess or ThisExpression } m => $"{Text(m.Target)}.{m.Member}",
            MemberAccess m => m.Member,
            TypeMemberAccess t => t.Member,
            ThisExpression => "this",
            ParenthesizedExpression p => Text(p.Inner),
            _ => "a function value",
        };
    }

    // what a call of the library does outside, in words that need none of its names
    private static string Words(CallKind kind, KurzType? on) => kind switch
    {
        CallKind.Print or CallKind.ErrorPrint => "prints",
        CallKind.Log => "writes to the log",
        CallKind.ActorCall or CallKind.ActorSend => "sends a message to an actor",
        CallKind.SecureRandom => "draws random bytes",
        CallKind.EnvironmentArgs or CallKind.EnvironmentVariable or CallKind.EnvironmentExit or CallKind.EnvironmentSleep
            or CallKind.EnvironmentNextSignal or CallKind.EnvironmentCurrentDirectory or CallKind.EnvironmentProcessPath => "reaches the process it runs in",
        CallKind.CacheRemove or CallKind.CacheClear => "changes a cache",
        CallKind.RetryCount => "holds a `retry`, which waits between its runs", // J14: its template calls it
        CallKind.EveryInterval => "holds an `every`, whose runs the clock starts", // J15: its template calls it
        _ when kind.ToString().StartsWith("Tcp", StringComparison.Ordinal) || on is HandleType { Kind: Handle.TcpListener or Handle.TcpStream or Handle.TcpReader or Handle.TcpWriter } => "reaches the network", // S9: a connection is read and written by the calls of a file
        CallKind.StdoutClearScreen => "clears the screen",
        _ when kind.ToString().StartsWith("Stdin", StringComparison.Ordinal) => "reads the standard input",
        _ when kind.ToString() is var name && (name.StartsWith("File", StringComparison.Ordinal) || name.StartsWith("Directory", StringComparison.Ordinal)) => "reaches the disk",
        _ when kind.ToString() is var name && (name.StartsWith("Command", StringComparison.Ordinal) || name.StartsWith("Child", StringComparison.Ordinal)) => "runs another program",
        _ => "runs on other actors",
    };

    // a method of a `data` type or of a named union by its function's name, which has the type in it
    private static string NameWithType(object key) => key is FunctionSymbol { Owner: null, Real: { } real } ? $"`{real.Name}`" : NameOf(key);

    // F19: whether an edge leads to code that the unit runs, but for a message's, which its own actor runs, and what a query over a table calls of the store (Q10)
    private static bool Followed(Edge edge) => edge.Runs && !edge.Crosses && edge.At is not CallExpression { OfQuery: true };

    // F19: whether the function says `vouch pure` itself, so that its own code is held to nothing; what overrides it is held
    private static bool Vouches(FunctionSymbol f) => (((f.Real ?? f).Declaration?.Modifiers | f.Declaration?.Modifiers) & Modifiers.Vouched) == Modifiers.Vouched;

    // F19: whether the function says `pure`, or overrides one that does
    private static bool Promises(FunctionSymbol f)
    {
        // D16: a method of a data type is a function that takes its value, and what it overrides stands on the method as it is written
        for (var g = f.DataOwner?.Methods.Values.SelectMany(list => list).FirstOrDefault(m => ReferenceEquals(m.Real, f)) ?? f; g is not null; g = g.Overridden)
        {
            if (((g.Real ?? g).Declaration?.Modifiers & Modifiers.Pure) == Modifiers.Pure || (g.Declaration?.Modifiers & Modifiers.Pure) == Modifiers.Pure)
            {
                return true;
            }
        }

        return false;
    }

    // ---- the errors -------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// F19: an error <c>not-pure</c> for each line of code that has to be pure at which it reaches outside, by the shortest way there: a
    /// lambda of the program whose type says <c>pure</c>, and a function that says it or overrides one that does, but for one with <c>vouch pure</c>.
    /// </summary>
    public IReadOnlyList<Diagnostic> NotPure()
    {
        Instantiations();
        var roots = new List<(object Key, string Must)>();
        foreach (var (lambda, _) in program.Model.Lambdas.Where(l => l.Info.Type.Pure && !program.Model.IsAttemptLambda(l.Lambda)))
        {
            roots.Add((lambda, ""));
        }

        foreach (var f in Checkers().SelectMany(c => c.Checker.Model.Functions).Where(f => Site(f)?.File == 0 && Promises(f) && !Vouches(f)))
        {
            if (!program.Model.ReadsItsType(f))
            {
                roots.Add((f, $"{NameOf(f)} has to be pure, since {((f.Declaration!.Modifiers & Modifiers.Pure) != 0 ? "it says so" : "the method it overrides says so")}"));
            }
        }

        var read = Settle(roots.Select(r => r.Key).ToList());
        var ways = Ways(read);
        var takers = Takers();
        var errors = new List<Diagnostic>();
        foreach (var (key, must) in roots)
        {
            var says = key is LambdaExpression l
                ? $"this lambda has to be pure, since {(takers.TryGetValue(l, out var taker) ? $"`{taker}` takes a pure function" : "it stands where a pure function is wanted")}"
                : must;
            foreach (var (line, way) in FromRoot(key, ways))
            {
                errors.Add(Diagnostic.Error(ErrorIds.NotPure, line, $"{says}, and {way}"));
            }
        }

        return errors.OrderBy(e => e.Line).ToList();
    }

    // the units and those they reach
    private HashSet<object> Reached(IEnumerable<object> roots)
    {
        var reached = new HashSet<object>(new UnitKeys());
        var pending = new Queue<object>(roots);
        while (pending.TryDequeue(out var key))
        {
            if (reached.Add(key))
            {
                foreach (var edge in units[key].Edges.Where(Followed))
                {
                    pending.Enqueue(edge.Unit);
                }
            }
        }

        return reached;
    }

    // reads the units and those they reach until nothing of any of them grows; with `whether`, which asks of each root only whether it reaches
    // anything outside, until nothing grows of those that a root leads to that reaches nothing outside so far
    private List<(object Key, Unit Unit)> Settle(List<object> roots, bool whether = false)
    {
        foreach (var key in roots)
        {
            Discover(key);
        }

        // the units that the roots reach, those found from the last to the first, so that most callees are read before their callers
        var reached = Reached(roots);
        var read = units.Where(u => reached.Contains(u.Key)).Select(u => (u.Key, Unit: u.Value)).Reverse().ToList();
        foreach (var (key, unit) in read)
        {
            Prepare(key, unit.Flow);
        }

        // what a reading takes from another unit it takes over an edge to it, so that a unit is read again where it grew itself or one it has an edge to did
        var at = new Dictionary<object, int>(new UnitKeys());
        for (var i = 0; i < read.Count; i++)
        {
            at[read[i].Key] = i;
        }

        var readers = read.Select(_ => new HashSet<int>()).ToList();
        for (var i = 0; i < read.Count; i++)
        {
            foreach (var edge in read[i].Unit.Edges)
            {
                if (at.TryGetValue(edge.Unit, out var to))
                {
                    readers[to].Add(i);
                }
            }
        }

        var due = Enumerable.Repeat(true, read.Count).ToArray();
        for (var grew = true; grew;)
        {
            grew = false;
            for (var i = 0; i < read.Count; i++)
            {
                if (!due[i])
                {
                    continue;
                }

                due[i] = false;
                if (new Reading(this, read[i].Key, read[i].Unit).Once())
                {
                    grew = due[i] = true;
                    foreach (var reader in readers[i])
                    {
                        due[reader] = true;
                    }
                }
            }

            if (whether)
            {
                var asked = Reached(roots.Where(r => units[r].Flow.Breaks == Nowhere));
                for (var i = 0; i < read.Count; i++)
                {
                    due[i] &= asked.Contains(read[i].Key);
                }
            }
        }

        return read;
    }

    // the parameters of the code that is no function: those of a constructor, by its declaration and by the call of another one it starts with, and those of a lambda that is read by itself
    private static void Prepare(object key, Flow flow)
    {
        switch (key)
        {
            case ConstructorSymbol k when flow.Model is { } model:
                for (var i = 0; i < k.Declaration.Parameters.Count; i++)
                {
                    if (model.Declares(k.Declaration.Parameters[i]))
                    {
                        flow.Slots[model.DeclarationOf(k.Declaration.Parameters[i])] = i + 1;
                    }

                    if (i < k.InitializerParameters.Count)
                    {
                        flow.Slots[k.InitializerParameters[i]] = i + 1;
                    }
                }

                break;
            case LambdaExpression l when flow.Model is { } model:
                for (var i = 0; i < model.LambdaOf(l).Parameters.Count; i++)
                {
                    flow.Slots[model.LambdaOf(l).Parameters[i]] = i + 1;
                }

                break;
        }
    }

    // the function a lambda is an argument of, for the words of its error
    private Dictionary<LambdaExpression, string> Takers()
    {
        var takers = new Dictionary<LambdaExpression, string>(ReferenceEqualityComparer.Instance);
        foreach (var unit in order.Where(u => u.Flow.File == 0))
        {
            foreach (var call in unit.Flow.Nodes.Select(n => n.Node).OfType<CallExpression>())
            {
                foreach (var lambda in call.Arguments.Select(a => a.Value).OfType<LambdaExpression>())
                {
                    var name = call.Callee switch
                    {
                        NameExpression n => n.Name,
                        MemberAccess m => m.Member,
                        _ => null,
                    };
                    if (name is not null)
                    {
                        takers.TryAdd(lambda, name);
                    }
                }
            }
        }

        return takers;
    }

    /// <summary>The shortest way from a unit, where one of its places stands outside, to what it does there: its own fact, or the edge that leads on and the place in the unit behind it.</summary>
    private sealed record Way(int Length, Fact? Ends, Edge? Next, UInt128 Place);

    private Dictionary<(Unit Unit, UInt128 Place), Way> Ways(List<(object Key, Unit Unit)> read)
    {
        var ways = new Dictionary<(Unit, UInt128), Way>();
        var readings = new Dictionary<Unit, Reading>(ReferenceEqualityComparer.Instance);
        foreach (var (key, unit) in read)
        {
            var facts = new List<Fact>();
            var reading = readings[unit] = new Reading(this, key, unit, facts);
            reading.Once();
            foreach (var fact in facts.OrderBy(f => f.Line))
            {
                foreach (var place in Places(fact.Where))
                {
                    ways.TryAdd((unit, place), new Way(0, fact, null, Nowhere));
                }
            }
        }

        for (var (length, more) = (0, true); more; length++)
        {
            more = false;
            foreach (var (_, unit) in read)
            {
                foreach (var edge in unit.Edges.Where(Followed))
                {
                    var next = units[edge.Unit];
                    foreach (var behind in Places(next.Flow.Breaks))
                    {
                        if (!ways.TryGetValue((next, behind), out var way) || way.Length != length || (behind == Elsewhere && edge.Unit is FunctionSymbol f && Promises(f)))
                        {
                            continue;
                        }

                        foreach (var place in Places(readings[unit].Through(edge, behind) & ~(Written | Promised)))
                        {
                            more |= ways.TryAdd((unit, place), new Way(length + 1, null, edge, behind));
                        }
                    }
                }
            }
        }

        this.readings = readings;
        return ways;
    }

    private Dictionary<Unit, Reading>? readings;

    private static IEnumerable<UInt128> Places(UInt128 where)
    {
        for (var place = UInt128.One; where != Nowhere; place <<= 1)
        {
            if ((where & place) != Nowhere)
            {
                yield return place;
                where &= ~place;
            }
        }
    }

    // each line of a root at which it reaches outside, with the shortest way there
    private IEnumerable<(int Line, string Way)> FromRoot(object key, Dictionary<(Unit Unit, UInt128 Place), Way> ways)
    {
        var unit = units[key];
        var found = new SortedDictionary<int, (int Length, string Way)>();
        void Take(int line, int length, string way)
        {
            if (!found.TryGetValue(line, out var known) || length < known.Length)
            {
                found[line] = (length, way);
            }
        }

        var facts = new List<Fact>();
        new Reading(this, key, unit, facts).Once();
        foreach (var fact in facts.Where(f => (f.Where & Elsewhere) != Nowhere))
        {
            Take(fact.Line, 0, $"it {fact.Does}");
        }

        foreach (var edge in unit.Edges.Where(Followed))
        {
            var next = units[edge.Unit];
            foreach (var behind in Places(next.Flow.Breaks))
            {
                if ((behind == Elsewhere && edge.Unit is FunctionSymbol f && Promises(f)) || (readings![unit].Through(edge, behind) & Elsewhere) == Nowhere || !ways.TryGetValue((next, behind), out var way))
                {
                    continue;
                }

                Take(LineOf(edge, key), way.Length + 1, Told(edge.Unit, next, behind, ways));
            }
        }

        return found.Select(p => (p.Key, p.Value.Way));
    }

    // the line of what runs the unit an edge reaches, or that of the unit the edge goes from where no node of it does
    private static int LineOf(Edge edge, object from) => edge.At?.Line ?? (from as FunctionSymbol)?.Line ?? (from as LambdaExpression)?.Line ?? 0;

    // `Greets` calls `Second`, which calls `print`: the way by the names of the program's units, up to the first one of the library
    private string Told(object key, Unit unit, UInt128 place, Dictionary<(Unit Unit, UInt128 Place), Way> ways)
    {
        var told = NameWithType(key);
        var inLibrary = unit.Flow.File == 1;
        var first = true;
        for (var way = ways[(unit, place)]; ; way = ways[(unit, place)])
        {
            if (way.Ends is { } fact)
            {
                return $"{told}{(first ? " " : ", which ")}{fact.Does}";
            }

            (key, unit, place) = (way.Next!.Unit, units[way.Next.Unit], way.Place);
            if (!inLibrary && way.Next.At is not null)
            {
                told += $"{(first ? " " : ", which ")}calls {NameWithType(key)}";
                first = false;
                inLibrary = unit.Flow.File == 1;
            }
        }
    }
}
