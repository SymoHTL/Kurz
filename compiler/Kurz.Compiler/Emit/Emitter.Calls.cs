using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using FunctionType = Kurz.Compiler.Semantics.FunctionType;
using PointerType = Kurz.Compiler.Semantics.PointerType;
using UnionType = Kurz.Compiler.Semantics.UnionType;

namespace Kurz.Compiler.Emit;

public sealed partial class Emitter
{
    // ---- calls -----------------------------------------------------------------------------------

    /// <summary>The value of a call, null for a <c>void</c> one; of a call whose result is a union and that stands for its success, the success, with every other case leaving the function (O2, O3).</summary>
    private string? EmitCall(CallExpression c)
    {
        if (Model.IsMade(c, out var construction))
        {
            return construction is null ? null : EmitCall(construction); // T33: `T.Make` is the constructor's call it became; a type with no fields, its constant
        }

        if (Model.IsChainCall(c, out var chain))
        {
            return EmitChainCall(c, chain); // N5
        }

        if (BuildAnswer(c) is { } answer)
        {
            return answer; // Y14
        }

        var info = Model.CallOf(c);
        var result = Sub(info.Result);
        if (info.Kind == CallKind.Function && result is not Semantics.VoidType)
        {
            RequireSupported(result, c.Line); // T19, T34: before the walks of what lets go of the result, which have no end over a type that grows
        }

        if (result is UnionType { Twice: { } twice } both)
        {
            throw Unsupported(c.Line, Types.HeldTwice(both, twice)); // O1, issue 76: a copy alone shows it, where the text was read for a type parameter
        }

        ShareCopies(c);
        var changed = Model.ChangesReceiver(c) && Unwrap(c.Callee) is MemberAccess { Target: var before } ? before : null;
        if (changed is not null)
        {
            IndexesRead(c, changed); // M5
        }

        if (ThrowSets.Waiting.Contains(info.Kind))
        {
            EmitStaticWaits(c.Line); // K20
        }

        var value = info.Kind switch
        {
            CallKind.Print => EmitPrint(c, 1),
            CallKind.CacheRemove => EmitCacheRemove(c), // J16
            CallKind.CacheClear => EmitCacheClear(c),
            CallKind.ErrorPrint => EmitPrint(c, 2),
            CallKind.Log => EmitLog(c),
            CallKind.Intrinsic => EmitIntrinsic(c, info),
            CallKind.Conversion => EmitConversion(c, info.Target!),
            CallKind.Function => EmitFunctionCall(c, info),
            CallKind.CFunction => EmitCFunctionCall(c, info),
            CallKind.Value => EmitValueCall(c),
            CallKind.PointerConversion => EmitPointerConversion(c),
            CallKind.SizeOf => SizeOf(Sub(info.Target!), c.Line),
            CallKind.AtomicFromPtr => EmitAtomicFromPtr(c, info),
            CallKind.Atomic => EmitAtomic(c, info),
            CallKind.Fence => EmitFence(c, info),
            CallKind.FromRaw when info.Target is PrimitiveType { Kind: Primitive.String } => EmitStringFromRaw(c),
            CallKind.StringAllocate => EmitStringAllocate(c),
            CallKind.ListAllocate => EmitListAllocate(c, info),
            CallKind.FromUtf8 => EmitFromUtf8(c, info, lossy: false),
            CallKind.FromUtf8Lossy => EmitFromUtf8(c, info, lossy: true),
            CallKind.EnumFrom => EmitEnumFrom(c, info),
            CallKind.FlagsFrom => EmitFlagsFrom(c, info),
            CallKind.FlagsHas => EmitFlagsHas(c),
            CallKind.ListNew => c.Arguments.Count == 0 ? "null" : ListWithRoom(((ListType)TypeOf(c)).Element, CapacityOf(c, info)), // M9: a list without items, which takes no block for no room
            CallKind.MapNew => c.Arguments.Count == 0 ? "null" : MapWithRoom((MapType)TypeOf(c), CapacityOf(c, info)), // M9: a map without entries, as a list
            CallKind.ListAdd => EmitListAddCall(c),
            CallKind.QueryOrder => EmitQueryOrder(c), // Q4
            CallKind.QueryBefore => EmitQueryBefore(c),
            CallKind.QuerySum => EmitQuerySum(c),
            CallKind.QueryMean => EmitQueryMean(c, result),
            CallKind.QueryAverage => EmitQueryAverage(c),
            CallKind.QueryAt => EmitQueryAt(c),
            CallKind.FromRaw => EmitListFromRaw(c, info),
            CallKind.DataNew => EmitConstruction(c, info),
            CallKind.ClassNew => EmitClassNew(c, info),
            CallKind.Method => EmitMethodCall(c, info),
            CallKind.ActorCall or CallKind.ActorSend => EmitMessage(c, info), // U4, U6
            CallKind.RetryCount => EmitRetryCount(c), // J14
            CallKind.EveryInterval => EmitEveryInterval(c), // J15
            CallKind.DataMethod => EmitDataMethodCall(c, info),
            CallKind.ListClear => EmitListClear(c),
            CallKind.ListIndexOf or CallKind.ListIndexOfRun => EmitListIndexOf(c, info.Kind == CallKind.ListIndexOfRun),
            CallKind.ListContains => fn.Value($"icmp sge i32 {EmitListFind(c, run: false)}, 0"), // X14: found where `IndexOf` finds it (X9)
            CallKind.ListAddRange => EmitListAddRange(c),
            CallKind.ListReverse => EmitListReverse(c),
            CallKind.ListInsert => EmitListInsert(c, info),
            CallKind.ListRemoveAt => EmitListRemoveAt(c, info),
            CallKind.ListSort => EmitListSort(c, stable: true),
            CallKind.ListSortUnstable => EmitListSort(c, stable: false),
            CallKind.ListSortBy => EmitListSortBy(c, info),
            CallKind.ViewOpen => throw new InvalidOperationException($"a parallel view stands at line {c.Line} where no member reads it: the checker reports it (Z10)"),
            CallKind.ViewForEach => EmitViewForEach(c, info),
            CallKind.StringSearch => EmitStringSearch(c),
            CallKind.StringTrim => EmitStringTrim(c),
            CallKind.StringSplit => EmitStringSplit(c),
            CallKind.StringReplace => EmitStringReplace(c, info),
            CallKind.StringCase => EmitStringCase(c),
            CallKind.StringSubstring => EmitStringSubstring(c, info),
            CallKind.PathDirectoryName or CallKind.PathFileName or CallKind.PathExtension => EmitPathPart(c, info), // S35
            CallKind.PathCombine => EmitPathCombine(c, info), // S35
            CallKind.Parse => EmitParse(c, info),
            CallKind.TimeFrom => EmitTimeFrom(c, info),
            CallKind.FromBits => EmitFromBits(c, info), // T41
            CallKind.MultiplyHigh => EmitMultiplyHigh(c, info), // T42
            CallKind.Math => EmitMath(c, info), // T43 to T45
            CallKind.FromEndian => EmitFromEndian(c, info), // X17
            CallKind.ListAddEndian => EmitAddEndian(c, info), // X17
            CallKind.HexDecode => EmitHexDecode(c, info),
            CallKind.SecureRandom => EmitSecureRandom(c, info),
            CallKind.RegexNew => EmitRegexNew(c, info),
            CallKind.StringJoin => EmitStringJoin(c, info),
            CallKind.BlackBox => EmitBlackBox(c, info),
            CallKind.LayoutWrite => EmitLayoutWrite(c, info), // H13
            CallKind.LayoutRead => EmitLayoutRead(c, info), // H13
            CallKind.SecretDeclassify => Owned(Model.SecretReadOf(c)!), // H8
            CallKind.SecretSelect => EmitSecretSelect(c, info),
            CallKind.MapRemove => EmitMapRemove(c),
            CallKind.MapContainsKey => EmitMapContainsKey(c),
            CallKind.MapClear => EmitMapClear(c),
            CallKind.FileOpen or CallKind.FileCreate or CallKind.FileReadAll or CallKind.FileWriteAll or CallKind.FileDelete or CallKind.FileRename
                or CallKind.FileSize or CallKind.FileExists or CallKind.FileModified or CallKind.DirectoryCreate or CallKind.DirectoryCreateOne or CallKind.DirectoryList or CallKind.DirectoryDelete
                or CallKind.FileKindOf or CallKind.FileLinkTarget or CallKind.FileCreateLink or CallKind.DirectoryCreateLink or CallKind.FileGetMode or CallKind.FileSetMode
                or CallKind.DirectoryWatchNew or CallKind.DirectoryWatchAdded or CallKind.DirectoryWatchTaken or CallKind.DirectoryWatchEnded
                or CallKind.FileOpenOrCreate or CallKind.FileCreateOne or CallKind.FileFlush or CallKind.DirectoryFlush or CallKind.FileLock or CallKind.FileTryLock or CallKind.FileSetLength
                or CallKind.FileRead or CallKind.FileFill or CallKind.FileConsume or CallKind.FileSeek or CallKind.FileWrite or CallKind.FileClose or CallKind.TcpBind or CallKind.TcpConnect or CallKind.TcpAccept or CallKind.TcpSetReadTimeout or CallKind.TcpSetWriteTimeout or CallKind.TcpSetAcceptTimeout
                or CallKind.TcpShutdownWrite or CallKind.TcpSplit or CallKind.TcpSetNoDelay or CallKind.TcpWriteWithin => EmitFileCall(c, info),
            CallKind.FileReadAllLines => EmitReadAllLines(c, info),
            CallKind.FileEmbed => EmbeddedList(Model.EmbeddedFile(c)), // S43
            CallKind.DirectoryEmbed => EmitDirectoryEmbed(c, info), // S43
            CallKind.StdinRead or CallKind.StdinReadLine or CallKind.StdinReadAll or CallKind.StdinReadKey => EmitStdinCall(c, info),
            CallKind.StdoutClearScreen => EmitClearScreen(),
            CallKind.CommandNew or CallKind.CommandAdd or CallKind.CommandArgs or CallKind.CommandStream or CallKind.CommandInput or CallKind.CommandTimeout or CallKind.CommandOutput or CallKind.CommandStatus or CallKind.CommandSpawn => EmitCommandCall(c, info),
            CallKind.ChildWait or CallKind.ChildWaitWithOutput or CallKind.ChildKill => EmitChildCall(c, info),
            CallKind.EnvironmentArgs => EmitArguments(0, c.Line),
            CallKind.EnvironmentVariable => EmitVariable(c, info),
            CallKind.EnvironmentCurrentDirectory => EmitProcessText(info, "CurrentDirectory"),
            CallKind.EnvironmentProcessPath => EmitProcessText(info, "ProcessPath"),
            CallKind.EnvironmentExit => EmitExit(c, info),
            CallKind.EnvironmentSleep => EmitSleep(c, info),
            CallKind.EnvironmentNextSignal => EmitNextSignal(c, info),
            CallKind.Hash or CallKind.HmacHash or CallKind.HexEncode or CallKind.HasherNew or CallKind.HmacNew or CallKind.HasherUpdate or CallKind.HasherFinish
                or CallKind.HmacVerify or CallKind.FixedTimeEqual => EmitHashCall(c, info),
            CallKind.TextBuilderNew => EmitTextBuilderNew(c, info), // X15
            CallKind.TextBuilderAppend when info.SlotCount == 2 => EmitBuilderAppendRepeated(c, info),
            CallKind.TextBuilderAppend or CallKind.TextBuilderAppendLine => EmitBuilderAppend(c, info),
            CallKind.TextBuilderAppendJoin => EmitBuilderAppendJoin(c, info),
            CallKind.TextBuilderInsert when info.SlotCount == 3 => EmitBuilderInsertRepeated(c, info),
            CallKind.TextBuilderInsert => EmitBuilderInsert(c, info),
            CallKind.TextBuilderRemove => EmitBuilderRemove(c, info),
            CallKind.TextBuilderReplace => EmitBuilderReplace(c, info),
            CallKind.TextBuilderClear => EmitListClear(c),
            CallKind.TextBuilderToString => EmitBuilderToString(c, info),
            CallKind.TextBuilderEnsureCapacity => EmitBuilderEnsureCapacity(c, info),
            _ => throw new InvalidOperationException(info.Kind.ToString()),
        };
        if (changed is not null)
        {
            IndexesDone(changed);
        }

        if (result is UnionType union && !Types.Same(TypeOf(c), union))
        {
            return Propagate(value ?? throw new InvalidOperationException($"a call at line {c.Line} without a value"), union, c.Line); // the checker typed the call as its success (O2)
        }

        return Types.IsVoid(result) ? null : value;
    }

    private string? EmitListAddCall(CallExpression c)
    {
        EmitListAdd(c);
        return null;
    }

    /// <summary> J14: the count check of <c>retry</c>, the call its template makes of <c>RetryCount</c> of <c>std/</c>, lowered where it
    /// stands: a count under 1 is <c>retry-count</c> at the use's file and line, which the expansion's line is (record section 9, rule 7;
    /// assumed: R1 and R2). Gives no value.
    /// </summary>
    private string? EmitRetryCount(CallExpression c)
    {
        var count = EmitExpression(c.Arguments[0].Value);
        var under = fn.Label("retry.count");
        var counted = fn.Label("retry.counted");
        fn.CondBranch(fn.Value($"icmp sge i32 {count}, 1"), counted, under);
        fn.Block(under);
        Raise(ErrorIds.RetryCount, c.Line);
        fn.Block(counted);
        return null;
    }

    /// <summary> J15: the interval check of <c>every</c>, the call its template makes of <c>EveryInterval</c> of <c>std/</c> (J14), lowered where it
    /// stands, as the count check of <c>retry</c> is: an interval of zero or less is <c>every-interval</c> at the use's file and line (record section
    /// 10, assumed: E5). Gives no value.
    /// </summary>
    private string? EmitEveryInterval(CallExpression c)
    {
        var interval = EmitExpression(c.Arguments[0].Value);
        var under = fn.Label("every.interval");
        var timed = fn.Label("every.timed");
        fn.CondBranch(fn.Value($"icmp sgt i64 {interval}, 0"), timed, under);
        fn.Block(under);
        Raise(ErrorIds.EveryInterval, c.Line);
        fn.Block(timed);
        return null;
    }

    /// <summary>A1, A17: the text of the value, with the file and the line of the `print` or the `eprint`, to the runtime's <c>Print</c>, which writes it to <paramref name="fd"/>, standard output (1) or standard error (2), and raises <c>print-failed</c> at that place.</summary>
    private string? EmitPrint(CallExpression c, int fd)
    {
        var argument = c.Arguments[0].Value;
        var text = Text(EmitExpression(argument), TypeOf(argument), argument.Line);
        fn.Emit($"call void {RuntimeFunction("Print")}(i32 {fd}, %kz.str {text}, {Site(c.Line)})");
        return null;
    }

    /// <summary> F18: <c>Hint.BlackBox(value)</c>, lowered as Rust lowers <c>black_box</c>: the value goes to a slot of its own, an empty
    /// <c>asm</c> with a side effect takes the slot's address and clobbers memory, and the value is read back from the slot, so the
    /// optimiser must have made the value before the call and knows nothing of it after (section 12). The value read back is the call's,
    /// which holds the argument's count, and the call's expression makes it a temporary of the statement, as of every call.
    /// </summary>
    private string EmitBlackBox(CallExpression c, CallInfo info)
    {
        var type = Sub(info.Result);
        var value = Owned(c.Arguments[0].Value);
        var slot = fn.Alloca(Ir(type), "hint");
        fn.Emit($"store {Ir(type)} {value}, ptr {slot}");
        fn.Emit($"call void asm sideeffect \"\", \"r,~{{memory}}\"(ptr {slot}) nounwind");
        return fn.Value($"load {Ir(type)}, ptr {slot}");
    }

    /// <summary>The type arguments of a call, in the terms of the function being emitted (T19, T27).</summary>
    private Dictionary<TypeParameterSymbol, KurzType> InstanceMap(FunctionSymbol f, IReadOnlyDictionary<TypeParameterSymbol, KurzType> callMap) =>
        f.TypeParameters.ToDictionary(p => p, p => Sub(callMap.TryGetValue(p, out var t) ? t : throw new InvalidOperationException($"`{p.Name}` of `{f.Name}` is unbound")));

    /// <summary>
    /// The function of std's <c>LeadingZeros(ulong)</c>, a name the compiler knows (<c>EmitFunctionCall</c>): null until the first call of
    /// a function is emitted.
    /// </summary>
    private FunctionSymbol? leadingZeros;

    /// <summary>
    /// The one top-level <c>LeadingZeros</c> of std whose parameters are one <c>ulong</c>, so that an overload for another type is a
    /// function of its own; none, or more than one, is the compiler's own error, which names <c>LeadingZeros(ulong)</c>.
    /// </summary>
    private FunctionSymbol StdLeadingZeros()
    {
        var found = std.Tree.Statements.OfType<FunctionDeclaration>()
            .Where(d => d.Name == "LeadingZeros")
            .Select(d => std.Model.FunctionOf(d))
            .Where(f => f.Parameters is [{ Type: PrimitiveType { Kind: Primitive.ULong } }])
            .ToList();
        return found.Count == 1
            ? found[0]
            : throw new InvalidOperationException($"{std.File} has {found.Count} functions `LeadingZeros(ulong)` where the emitter needs one, whose call it makes LLVM's `ctlz`");
    }

    private string EmitFunctionCall(CallExpression c, CallInfo info)
    {
        var f = info.Function!;
        if (ReferenceEquals(f, leadingZeros ??= StdLeadingZeros()))
        {
            // #K694: a call of std's `LeadingZeros` is LLVM's `ctlz` of its 64 bits, as .NET's JIT turns a call of a method marked
            // [Intrinsic] into its instruction; std keeps the Kurz body, which no build emits. `i1 false` keeps the result defined at 0,
            // 64 as the body gives: one instruction where the target has `lzcnt`, and on Arm64, whose `clz` every Arm64 CPU has, and
            // three on the baseline x86-64 CPU, `mov`, `bsr` and `xor`, since `bsr` leaves its target as it was at 0. The argument is
            // converted to the parameter's `ulong` as `Arguments` converts the argument of every call, so that a narrower one reaches
            // `ctlz` widened.
            module.Declare("declare i64 @llvm.ctlz.i64(i64, i1)");
            var a = c.Arguments[0].Value;
            var w = Convert(EmitExpression(a), TypeOf(a), f.Parameters[0].Type, a.Line);
            return fn.Value($"trunc i64 {fn.Value($"call i64 @llvm.ctlz.i64(i64 {w}, i1 false)")} to i32");
        }

        var instanceMap = InstanceMap(f, info.Map);
        var name = Instance(f, instanceMap);
        var arguments = Arguments(
            c,
            info,
            j => Types.Substitute(f.Parameters[j].Type, instanceMap),
            j => f.Parameters[j].Mut,
            j => Default(f.Declaration!.Parameters[j].Default, owners[f]),
            f.TakesC,
            owned: false);
        var result = Types.Substitute(f.ReturnType, instanceMap);
        var call = $"call {Ir(result)} {name}({string.Join(", ", arguments)})";
        return Types.IsVoid(result) ? Emitted(call) : fn.Value(call);
    }

    /// <summary>
    /// D16: a method of a data type, called as the function it was checked as, with the value before the dot first: the place that holds
    /// it where the method is <c>mut</c> (M5), which the call changes as a <c>mut</c> argument's (M7), and else the value, borrowed as an
    /// argument is: one read from a variable or a path of data fields from one is held while the call runs, so that a change of it in the
    /// call's arguments is <c>changed-while-held</c> (M7) and the method, a function, reaches no variable of its caller; one read from an
    /// item of a list is kept by what keeps its list, so that a <c>mut</c> argument of the call that changes the list is
    /// <c>changed-while-held</c> (M7); and one read through a field of an instance holds a count of its own to the end of its statement
    /// (<c>InstanceField</c>, K2), so that the method may replace that field while it runs; a new value, a construction or the result of
    /// a call, is a temporary of its statement, which the statement's end lets go of, as a call's result is (K7). The place of a
    /// <c>mut</c> receiver inside an instance's block is kept so too: the instance it is taken from is read through
    /// <c>InstanceField</c>, whose count holds the block to the end of the statement, so that a method that replaces the field that held
    /// the instance writes into a block still alive, and the block a path of data fields from a <c>mut</c> parameter runs through is
    /// held to there too (<see cref="HoldBlocks"/>, issue K888), as is the list or the map of an item or an entry after <c>?.</c> that
    /// such a parameter or a field of an instance holds (<see cref="StandsIn"/>, issue K1148).
    /// </summary>
    private string EmitDataMethodCall(CallExpression c, CallInfo info)
    {
        var method = info.Function!;
        var f = method.Real!;
        var instanceMap = InstanceMap(f, info.Map); // T19: of a generic type's method, the type arguments of its value
        var target = ((MemberAccess)Unwrap(c.Callee)).Target;
        // M5: a path of data fields from a variable, one through an item or into a value of an instance, and what a chain names, are placed after the arguments
        var late = f.Parameters[0].Mut && (Unwrap(target) is ChainValue || FieldPath(Unwrap(target)) is not null || StandsInValue(target));
        var receiver = late ? null : f.Parameters[0].Mut ? $"ptr {CollectionPlace(target)}" : $"{Ir(Types.Substitute(f.Parameters[0].Type, instanceMap))} {EmitExpression(target)}";
        var arguments = Arguments(
            c,
            info,
            j => Types.Substitute(method.Parameters[j].Type, instanceMap),
            j => method.Parameters[j].Mut,
            j => Default(f.Declaration!.Parameters[j + 1].Default, owners[f]),
            cConvention: false,
            owned: false,
            receiver: late ? target : null);
        if (receiver is not null)
        {
            arguments.Insert(0, receiver);
        }

        var result = Types.Substitute(f.ReturnType, instanceMap);
        var call = $"call {Ir(result)} {DataMethodTarget(method, TypeOf(target), instanceMap)}({string.Join(", ", arguments)})";
        return Types.IsVoid(result) ? Emitted(call) : fn.Value(call);
    }

    /// <summary> D16, K7: the function a call of a method of a data type runs: the method's own, or, for a <c>virtual</c> or
    /// <c>override</c> method called on a block of a type that a type overriding it derives from, a helper that branches on the number
    /// the block holds to the override nearest that type, as a class's call goes through its table (§4). The helper takes the method's
    /// parameters as they are, a <c>mut</c> receiver as the place that holds the block. No type derives from a generic one (T19), so its
    /// method is the copy for its type arguments, a block's of an instance that holds its own type too.
    /// </summary>
    private string DataMethodTarget(FunctionSymbol method, KurzType receiver, IReadOnlyDictionary<TypeParameterSymbol, KurzType> instanceMap)
    {
        var real = method.Real!;
        if (!method.IsVirtual || receiver is not DataType type || !layout.IsBlock(type) || layout.Derived(type).All(d => ReferenceEquals(NearestOverride(d.Symbol, method), method)))
        {
            return Instance(real, instanceMap);
        }

        var own = Instance(real, NoMap);
        var parameters = real.Parameters.Select(p => p.Mut ? "ptr" : Ir(p.Type)).ToList();
        var result = Ir(real.ReturnType);
        return Helper($"virtual.{Lower.Mangle(type)}.{own.Trim('@', '"')}", result, parameters, () =>
        {
            var block = real.Parameters[0].Mut ? fn.Value("load ptr, ptr %a0") : "%a0";
            ByNumber(block, type, held =>
            {
                var call = $"call {result} {Instance(NearestOverride(held.Symbol, method).Real!, NoMap)}({string.Join(", ", parameters.Select((p, i) => $"{p} %a{i}"))})";
                if (Types.IsVoid(real.ReturnType))
                {
                    fn.Emit(call);
                    fn.Return(null);
                }
                else
                {
                    fn.Return($"{result} {fn.Value(call)}");
                }
            });
        });
    }

    /// <summary>K7, D16: the method a value of <paramref name="held"/> runs for <paramref name="method"/>: the nearest up its chain that is the method or overrides it.</summary>
    private static FunctionSymbol NearestOverride(DataSymbol held, FunctionSymbol method) =>
        held.Chain.SelectMany(s => s.Methods.TryGetValue(method.Name, out var list) ? list : []).First(m => Overrides(m, method));

    /// <summary>K7: whether <paramref name="m"/> is <paramref name="method"/> or an override of it, through the overrides between.</summary>
    private static bool Overrides(FunctionSymbol m, FunctionSymbol method)
    {
        for (var x = m; x is not null; x = x.Overridden)
        {
            if (ReferenceEquals(x, method))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>R16: a call of a declaration of a block of C functions, by its own name, the library it comes from added to the link; an argument in the place of <c>...</c> is passed as C passes it, an integer narrower than an <c>int</c> widened to one.</summary>
    private string EmitCFunctionCall(CallExpression c, CallInfo info)
    {
        var f = info.Function!;
        var declaration = f.CDeclaration!;
        var callee = CDeclared(f, declaration);
        var arguments = Arguments(c, info, j => f.Parameters[j].Type, _ => false, j => Default(declaration.Parameters[j].Default, owners[f]), cConvention: true, owned: false);
        for (var i = 0; i < c.Arguments.Count; i++)
        {
            if (info.Binding[i] < 0)
            {
                arguments.Add(VariadicArgument(c.Arguments[i].Value));
            }
        }

        var result = Ir(f.ReturnType);
        var type = declaration.Variadic ? $"{result} ({string.Join(", ", f.Parameters.Select(p => Ir(p.Type)).Append("..."))})" : result; // a type of a function holds no attribute
        var call = $"call {type} {callee}({string.Join(", ", arguments)})";
        return Types.IsVoid(f.ReturnType) ? Emitted(call) : fn.Value(call);
    }

    /// <summary>R16, R17: the address of a C function the program declares, whose declaration the module and whose library the link then hold.</summary>
    private string CDeclared(FunctionSymbol f, ExternFunction declaration)
    {
        var parameters = f.Parameters.Select(p => Lower.CType(p.Type)).ToList();
        module.Declare($"declare {Ir(f.ReturnType)} @{declaration.Name}({string.Join(", ", declaration.Variadic ? parameters.Append("...") : parameters)})");
        if (cLibraries.TryGetValue(f, out var library) && library is not null)
        {
            libraries.Add(library);
        }

        return $"@{declaration.Name}";
    }

    /// <summary>An argument in the place of a C declaration's <c>...</c>: C's default promotion widens an integer narrower than an <c>int</c>, and a <c>bool</c>, to an <c>int</c>.</summary>
    private string VariadicArgument(Expression a)
    {
        var type = TypeOf(a);
        var value = EmitExpression(a);
        if (type is PrimitiveType { Kind: Primitive.Bool })
        {
            return $"i32 {fn.Value($"zext i1 {value} to i32")}";
        }

        if (Types.IsInteger(type) && Lower.Size(type) < 4)
        {
            return $"i32 {Resize(value, type, Types.IsSigned(type) ? Types.Int : Types.UInt)}";
        }

        return $"{Ir(type)} {value}";
    }

    private string Emitted(string instruction)
    {
        fn.Emit(instruction);
        return "void";
    }

    /// <summary>R17: a call of a value of a C function type, through its address, in the C calling convention; F11: a call of a function value, through its code, with its environment.</summary>
    private string EmitValueCall(CallExpression c)
    {
        if (TypeOf(c.Callee) is FunctionType function)
        {
            return EmitFunctionValueCall(c, function);
        }

        var type = TypeOf(c.Callee) as CFunctionType ?? throw Unsupported(c.Line, $"a call of a value of type `{TypeOf(c.Callee)}` (F11)");
        var callee = EmitExpression(c.Callee);
        var arguments = new List<string>();
        for (var i = 0; i < c.Arguments.Count; i++)
        {
            var a = c.Arguments[i].Value;
            arguments.Add($"{Lower.CType(type.Parameters[i])} {Convert(EmitExpression(a), TypeOf(a), type.Parameters[i], a.Line)}");
        }

        var call = $"call {Ir(type.Result)} {callee}({string.Join(", ", arguments)})";
        return Types.IsVoid(type.Result) ? Emitted(call) : fn.Value(call);
    }

    /// <summary> The arguments of a call in the order of the parameter slots (D11): the argument bound to the slot, converted to its type,
    /// or the slot's default; a <c>mut</c> slot gets the address of the caller's variable (M7). The arguments are evaluated in the order
    /// they are written; an argument in the place of a C declaration's <c>...</c> (binding -1) is the caller's to add. A default is read in
    /// the file that declares it, which <paramref name="slotDefault"/> gives with it and which the call may stand outside of. With
    /// <paramref name="owned"/> the slots hold the values, as a data value's fields do, and so does a slot of a parameter written
    /// <c>move</c>, each value a temporary of the region until the call has its last argument, so that a jump out of the call a later
    /// argument takes lets go of it (<see cref="Taken"/>; issue K569); else the callee borrows them for the call, which no <c>mut</c> slot
    /// of the call or of a call inside its arguments changes, since the checker refuses a read of what a call takes as <c>mut</c> while the
    /// expression still holds its value (M7), and the read of a copied type it takes is a value of its own (<see cref="HeldCopy"/>). With
    /// <paramref name="into"/>, the heap of an actor, the arguments cross into it (U12): a value that holds a block is its copy there,
    /// every block it reaches copied (<see cref="Crossed"/>), which the slot owns, or which is a temporary where the callee borrows it.
    /// With <paramref name="after"/>, the copies of a message with an argument that can raise after one that crosses, each crossing
    /// argument is held as it was evaluated, a value read from a name with no copy, and copied after the last argument, so that a raise
    /// leaves no copy (section 6); no argument of such a message runs a call, which can wait and builds the message in a heap of its own
    /// (<see cref="EmitMessage"/>), so that nothing but a raise runs between a crossing argument and its copy, and a read of what an
    /// argument after it changes is <c>changed-while-held</c> (M7). With <paramref name="making"/>, the heap of a <c>spawn</c>'s actor,
    /// which <paramref name="into"/> then names once it is made, is made by it, given the place of the argument evaluated next, just before
    /// the first argument that crosses into it, or after the last argument where none crosses, the call's session begun with it (section
    /// 6). <paramref name="receiver"/>, the path of data fields or the chain's value a <c>mut</c> method of a data type is called on, comes
    /// first, its place taken with the <c>mut</c> arguments', after every argument ran, so that an argument that replaces the value leaves
    /// no place in a block it freed (issue K888) and one that keeps a copy of it keeps it unchanged (M3, issue K891).
    /// </summary>
    private List<string> Arguments(CallExpression c, CallInfo info, Func<int, KurzType> slotType, Func<int, bool> slotMut, Func<int, (Expression Value, Unit File)?> slotDefault, bool cConvention, bool owned, string? into = null, bool after = false, Func<int, string>? making = null, Expression? receiver = null)
    {
        var values = new string?[c.Arguments.Count];
        var copies = Enumerable.Range(0, c.Arguments.Count).Count(i => info.Binding[i] >= 0 && !slotMut(info.Binding[i]) && Counted(Sub(slotType(info.Binding[i]))));
        var session = into is null ? null : CallSession(copies, into);
        var late = new List<(int Index, Func<string, string> Read)>(); // U12: the copies read after the call's last copy (Late)
        var taken = new List<string>(); // the values the slots took, temporaries of the region until the last argument (Taken)
        var held = new List<Action>(); // the copies of the crossing arguments, made after the last argument where `after`
        string? copied = null;

        // U12: a function value crosses with the environment of the lambda the checker saw for it, the argument itself or the one an
        // immutable local variable is declared with (`SeenLambda`), since every other function value is `send-needs-word` by its written
        // type (`CrossingErrors`), so that no program that checks clean reaches the throw
        string? CrossingEnvironment(Expression a, KurzType type) => (Types.NonNull(type) ?? type) is FunctionType
            ? CopyEnvironmentInto(Model.LambdaOf(Model.CrossingLambda(a) ?? throw new InvalidOperationException($"a function value crosses at line {a.Line} with no lambda the checker saw")).Captures.Select(v => Sub(v.Type)).ToList())
            : null;

        // a crossing argument's copy, made where it is evaluated, or after the last argument where `after`
        void Copying(Action copy)
        {
            if (after)
            {
                held.Add(copy);
                return;
            }

            copy();
        }

        // the heap of a `spawn` made where the argument at `from` is evaluated next, and the call's session in it
        void MakeHeap(int from)
        {
            if (making is not null && into is null)
            {
                into = making(from);
                session = CallSession(copies, into);
            }
        }

        void Cross(int i, string value, KurzType type, string? environment, bool keep)
        {
            // U12: a copy into the actor's heap, read at once where it is the call's one copy, else after its last
            if (session is null)
            {
                var copy = Crossed(value, type, into, environment);
                values[i] = keep ? copy : Temp(copy, type);
                return;
            }

            Late(value, type, session, into, !keep, environment);
            late.Add((i, v => keep ? v : Temp(v, type)));
        }

        for (var i = 0; i < c.Arguments.Count; i++)
        {
            var slot = info.Binding[i];
            if (slot >= 0 && !slotMut(slot))
            {
                var a = c.Arguments[i].Value;
                var type = Sub(slotType(slot));
                var takes = owned || TakesSlot(c, info, slot); // U12: a parameter written `move` owns its argument
                var crosses = (into is not null || making is not null) && Counted(type);
                if (crosses)
                {
                    CrossingSite(a, info, slot, type);
                    MakeHeap(i);
                }

                if (Model.IsMove(a))
                {
                    // U12: the value goes to a parameter's place with no copy and, of a value whose place it empties, no count
                    // changed; across into an actor's heap, a copy there, and the moved value let go of, which frees it (section 6,
                    // assumed)
                    var moved = Convert(MovedValue(a), TypeOf(a), type, a.Line, owned: true);
                    if (crosses)
                    {
                        // a function value with its environment copied, as an argument with no word crosses
                        var (at, environment) = (i, CrossingEnvironment(a, type));
                        Copying(() =>
                        {
                            Cross(at, moved, type, environment, takes);

                            // in a session of more than one copy, the memo holds a count of every block it maps until the session's end
                            // (`CopyKeep`, runtime/common/runtime.kz), so that this frees no block whose address a later argument's copy
                            // could take
                            Release(moved, type);
                        });
                        continue;
                    }

                    values[i] = takes ? Taken(moved, type, taken) : Temp(moved, type);
                    continue;
                }

                if (crosses)
                {
                    // U12: each argument copied where it is evaluated, or after the last where `after`, left to right, in the
                    // call's session; a function value with the environment of the lambda the checker saw for it
                    var crossing = Convert(EmitExpression(a), TypeOf(a), type, a.Line, owned: false);
                    var (at, environment) = (i, CrossingEnvironment(a, type));
                    Copying(() => Cross(at, crossing, type, environment, owned));
                    continue;
                }

                if (copySessions.TryGetValue(a, out var shared))
                {
                    // U12: an argument after `copy` in a call of more than one copy, read after the call's last copy
                    var own = TypeOf(a);
                    var line = a.Line;
                    copied = shared;
                    CopiedLate(a);
                    late.Add((i, v => Convert(takes ? v : Temp(v, own), own, type, line, takes)));
                    continue;
                }

                var value = takes ? Owned(a) : EmitExpression(a);
                values[i] = Convert(value, TypeOf(a), type, a.Line, takes);
                if (takes)
                {
                    Taken(values[i]!, type, taken);
                }
            }
        }

        MakeHeap(c.Arguments.Count); // where no argument crossed, the heap after the last

        foreach (var copy in held)
        {
            copy(); // the call has its last argument, and its crossing ones are copied
        }

        ReadLate(session ?? copied, (k, v) => values[late[k].Index] = late[k].Read(v));
        foreach (var name in taken)
        {
            Take(name); // the call has its last argument, and its slots hold what they took
            standIns.Remove((fn, name));
        }

        var arguments = new List<string>();
        var within = Blocks(() => ReachesInstances(c, info, slotType));
        if (receiver is not null)
        {
            arguments.Add($"ptr {CollectionPlace(receiver, within)}"); // M5: taken as a `mut` argument's place is
        }

        for (var j = 0; j < info.SlotCount; j++)
        {
            var argument = -1;
            for (var i = 0; i < info.Binding.Count; i++)
            {
                if (info.Binding[i] == j)
                {
                    argument = i;
                }
            }

            var type = Sub(slotType(j));
            if (slotMut(j))
            {
                var given = argument < 0 ? null : Unwrap(c.Arguments[argument].Value);
                if (FieldPath(given) is (var root, var members))
                {
                    if (EndsAtWeakField(members[^1]))
                    {
                        // M7: a `weak` reference on the path stays out; the checker types the path as the strong `T?` its read gives
                        // (R3), so a callee of `mut T?` would write a strong reference into the field's weak place
                        throw Unsupported(c.Line, "a path to a `weak` field passed as `mut` (M7, R3)");
                    }

                    // M7: a path of `data` fields from a `mut` variable or parameter, the place at its end, taken after the other
                    // arguments ran; a block on the path that another value holds is copied first (M4) and one the variable holds alone
                    // is written where it stands, so that the place of the first of two paths of one variable, `Two(mut p.A, mut p.B)`,
                    // stays where the second is taken
                    arguments.Add($"ptr {WritablePath(root, members, shared: true, within).Place}");
                    continue;
                }

                if (given is not NameExpression n)
                {
                    throw Unsupported(c.Line, MutArgumentLeftOut(given));
                }

                if (Model.IsImplicitField(n, out _, out var field) && field is not null)
                {
                    if (field.Type is WeakRefType)
                    {
                        // M7 (assumed): a `weak` field named alone stays out as a path to one does; the checker types it as the strong
                        // `T?` its read gives (R3), so a callee of `mut T?` would write a strong reference into the field's weak place
                        throw Unsupported(c.Line, "a `weak` field named alone passed as `mut` (M7, R3)");
                    }

                    // M7, K7: a `mut` field of the instance named alone in its method, given as the field's own place
                    var symbol = ClassOfThis(n, n.Line).Symbol;
                    arguments.Add($"ptr {InstanceFieldPointer(symbol, This(n, n.Line), symbol.FieldIndex(field.Name))}");
                    continue;
                }

                arguments.Add($"ptr {Place(Model.VariableOf(n), n.Line)}");
                continue;
            }

            string value;
            if (argument >= 0)
            {
                value = values[argument]!;
            }
            else
            {
                var (d, declaredIn) = slotDefault(j) ?? throw new InvalidOperationException($"the slot {j} of the call at line {c.Line} has no argument and no default");
                value = EmitDefault(declaredIn, d, type, owned); // a constant, which reaches no class instance (F12)
            }

            arguments.Add($"{(cConvention ? Lower.CType(type) : Ir(type))} {value}");
        }

        HoldBlocks(within);
        return arguments;
    }

    private static (Expression Value, Unit File)? Default(Expression? d, Unit declaredIn) => d is null ? null : (d, declaredIn);

    /// <summary>
    /// M7 (issue K646): the root and the members of a path of <c>data</c> fields from a variable or a parameter, <c>b.Home.Tags</c>, each
    /// member read on a <c>data</c> value; null for a name alone and for any other argument, a path through an item, an entry, a call's
    /// result, a field of the instance named alone or a class instance among them.
    /// </summary>
    private (NameExpression Root, List<MemberAccess> Members)? FieldPath(Expression? given)
    {
        var members = new List<MemberAccess>();
        var target = given;
        while (target is MemberAccess m)
        {
            if (m.Conditional || (Types.NonNull(TypeOf(m.Target)) ?? TypeOf(m.Target)) is not DataType)
            {
                return null;
            }

            members.Insert(0, m);
            target = Unwrap(m.Target);
        }

        return members.Count > 0 && target is NameExpression root && !Model.IsImplicitField(root, out _, out _) ? (root, members) : null;
    }

    /// <summary>M7, R3: whether the last member of a path of <c>data</c> fields names a <c>weak</c> field.</summary>
    private bool EndsAtWeakField(MemberAccess last)
    {
        var data = (DataType)(Types.NonNull(TypeOf(last.Target)) ?? TypeOf(last.Target));
        return Layout.Fields(data)[Layout.FieldIndex(data, last.Member)] is WeakRefType;
    }

    /// <summary> M7: the text of a <c>mut</c> argument the build does not pass, naming its form, leaves a path from a field of the
    /// instance named alone in its method (K7) out. The checker refuses an item, an entry, a path through a class instance reached from a
    /// variable and a path through a `weak` reference before the emitter.
    /// </summary>
    private string MutArgumentLeftOut(Expression? given)
    {
        var at = given;
        while (at is MemberAccess m)
        {
            at = Unwrap(m.Target);
        }

        return given is MemberAccess && at is NameExpression root && Model.IsImplicitField(root, out _, out _)
            ? "a path through a class instance passed as `mut` (M7)"
            : "a `mut` parameter given anything but a variable or a path of `data` fields from one (M7)";
    }

    /// <summary>A parameter's or a field's default (D11), read in the file that declares it.</summary>
    private string EmitDefault(Unit declaredIn, Expression d, KurzType type, bool owned)
    {
        var caller = unit;
        unit = declaredIn;
        try
        {
            return Convert(owned ? Owned(d) : EmitExpression(d), TypeOf(d), type, d.Line, owned);
        }
        finally
        {
            unit = caller;
        }
    }

    // ---- conversions written as calls ------------------------------------------------------------

    /// <summary>
    /// T10, T20: a conversion written as a call of an integer type or of <c>char</c>; a value that does not fit raises
    /// <c>overflow</c> in a test build and wraps in a release build. T23, T26: one written as a call of <c>float</c> or <c>double</c>
    /// rounds; one from a floating-point value or a <c>decimal</c> into an integer type drops the fraction, and a value that does not
    /// fit raises <c>overflow</c> in a test build and saturates in a release build; one into a <c>decimal</c> takes an integer as it is
    /// and a floating-point value's exact value, rounded, and raises <c>overflow</c> in every build where that value does not fit. A
    /// <c>char</c> takes none of these, which the checker refuses. R14: <c>long(p)</c> is the address a pointer holds.
    /// </summary>
    private string EmitConversion(CallExpression c, KurzType target)
    {
        var source = c.Arguments[0].Value;
        var sourceType = TypeOf(source);
        if (Types.SecretOf(sourceType) is { } held)
        {
            return SecretResult(Resize(PlainSide(source).Value, held, target), Model.CallOf(c).Result)!; // H8: every value fits, so nothing looks whether it does
        }

        var value = EmitExpression(source);
        if (sourceType is PointerType or CFunctionType && target is PrimitiveType { Kind: Primitive.Long })
        {
            return fn.Value($"ptrtoint ptr {value} to i64");
        }

        if (Types.IsFloating(target) && (Types.IsInteger(sourceType) || Types.IsFloating(sourceType)))
        {
            return ToFloating(value, sourceType, target);
        }

        if (Types.IsFloating(sourceType) && Types.IsInteger(target))
        {
            return FromFloating(value, sourceType, target, c.Line);
        }

        if (Types.IsTime(target))
        {
            return TimeConversion(value, sourceType, target, c.Line); // T29, T31
        }

        if (Types.IsDecimal(target))
        {
            return Types.IsDecimal(sourceType) ? value
                : Types.IsInteger(sourceType) ? DecimalFromInteger(value, sourceType)
                : Types.IsFloating(sourceType) ? DecimalFromFloating(value, sourceType, c.Line)
                : throw Unsupported(c.Line, $"a conversion from `{sourceType}` to `{target}`");
        }

        if (Types.IsDecimal(sourceType))
        {
            return Types.IsFloating(target) ? DecimalToFloating(value, target)
                : Types.IsInteger(target) ? DecimalToInteger(value, target, c.Line)
                : throw Unsupported(c.Line, $"a conversion from `{sourceType}` to `{target}`");
        }

        var from = sourceType is PrimitiveType { Kind: Primitive.Char } ? Types.UInt : sourceType;
        var to = target is PrimitiveType { Kind: Primitive.Char } ? Types.UInt : target;

        if (!Types.IsInteger(from) || !Types.IsInteger(to))
        {
            throw Unsupported(c.Line, $"a conversion from `{sourceType}` to `{target}`");
        }

        var fromWidth = Lower.Size(from);
        var toWidth = Lower.Size(to);
        var fromSigned = Types.IsSigned(from);
        var toSigned = Types.IsSigned(to);
        if (test)
        {
            string? misfit = null;
            if (toWidth >= fromWidth)
            {
                if (fromSigned && !toSigned)
                {
                    misfit = fn.Value($"icmp slt {Ir(from)} {value}, 0"); // a negative value fits no unsigned type
                }
                else if (!fromSigned && toSigned && toWidth == fromWidth)
                {
                    misfit = fn.Value($"icmp slt {Ir(from)} {value}, 0"); // the high bit set: above the signed maximum
                }
            }
            else
            {
                var cut = fn.Value($"trunc {Ir(from)} {value} to {Ir(to)}");
                var back = fn.Value($"{(toSigned ? "sext" : "zext")} {Ir(to)} {cut} to {Ir(from)}");
                var same = fn.Value($"icmp eq {Ir(from)} {back}, {value}");
                misfit = fn.Value($"xor i1 {same}, true");
                if (fromSigned != toSigned)
                {
                    // negative, or from an unsigned type the high bit set, which the cut and its sign extension give back unchanged
                    misfit = fn.Value($"or i1 {misfit}, {fn.Value($"icmp slt {Ir(from)} {value}, 0")}");
                }
            }

            if (misfit is not null)
            {
                var fail = fn.Label("overflow");
                var ok = fn.Label("fits");
                fn.CondBranch(misfit, fail, ok);
                fn.Block(fail);
                Raise(ErrorIds.Overflow, c.Line);
                fn.Block(ok);
            }
        }

        return Resize(value, from, to);
    }

    /// <summary>R14: the bytes a value of a number, <c>bool</c>, <c>char</c>, a string or a pointer takes; the layout of a data value and of a union is the compiler's, which a program does not read, but for a secret, which is as long as what it holds (H8).</summary>
    private static string SizeOf(KurzType type, int line) => (Types.SecretOf(type) ?? type) is DataType or UnionType
        ? throw Unsupported(line, $"the size of {Types.A(type)} (R14)")
        : Number(Lower.Size(Types.SecretOf(type) ?? type));

    /// <summary>R14: <c>Ptr&lt;T&gt;(x)</c> of a pointer is the same address, and of a <c>long</c> the address the number holds.</summary>
    private string EmitPointerConversion(CallExpression c)
    {
        var source = c.Arguments[0].Value;
        var sourceType = TypeOf(source);
        var value = EmitExpression(source);
        if (sourceType is PointerType or CFunctionType)
        {
            return value;
        }

        return fn.Value($"inttoptr i64 {Convert(value, sourceType, Types.Long, source.Line)} to ptr");
    }

    /// <summary> R15: <c>string.FromRaw(p, n)</c>, the string of the <c>n</c> bytes at <c>p</c>, which it takes over with the block
    /// <c>string.Allocate</c> gave, its count of bytes marked in its highest bit as a string that holds a block; an <c>n</c> above the
    /// largest <c>int</c> ends the process as a refused allocation does (T15).
    /// </summary>
    private string EmitStringFromRaw(CallExpression c)
    {
        var info = Model.CallOf(c);
        var arguments = Arguments(c, info, j => j == 0 ? new PointerType(Types.Byte) : Types.Long, _ => false, _ => null, cConvention: false, owned: false);
        var pointer = arguments[0]["ptr ".Length..];
        var count = arguments[1]["i64 ".Length..];
        var tooLong = fn.Label("too.long");
        var fits = fn.Label("fits");
        fn.CondBranch(fn.Value($"icmp sgt i64 {count}, 2147483647"), tooLong, fits);
        fn.Block(tooLong);
        fn.Emit($"call void {RuntimeFunction("AllocationFailed")}(i64 {count})");
        fn.Unreachable();
        fn.Block(fits);
        return TakenOver(pointer, count);
    }

    /// <summary>
    /// The string of the <paramref name="count"/> bytes at <paramref name="pointer"/>, in a block <c>string.Allocate</c> gave, which it
    /// takes over, its count of bytes marked in its highest bit as a string that holds a block (R15, T15).
    /// </summary>
    private string TakenOver(string pointer, string count)
    {
        fn.Emit($"call void {StdFunction("StringTakeOver")}(ptr {pointer}, i64 {count})"); // the count in the block, which `s.Bytes` shares (T15)
        var withPointer = fn.Value($"insertvalue %kz.str undef, ptr {pointer}, 0");
        return fn.Value($"insertvalue %kz.str {withPointer}, i64 {fn.Value($"or i64 {count}, -9223372036854775808")}, 1");
    }

    /// <summary>R15: <c>string.Allocate(n)</c>, the runtime's room for <c>n</c> bytes in a block that holds a string's count.</summary>
    private string EmitStringAllocate(CallExpression c)
    {
        var info = Model.CallOf(c);
        var size = Arguments(c, info, _ => Types.Long, _ => false, _ => null, cConvention: false, owned: false).Single();
        Site(c.Line, "allocation", "a `string`: room that `Allocate` gives");
        return fn.Value($"call ptr {RuntimeFunction("AllocateString")}({size})");
    }

    /// <summary> R15: <c>List&lt;T&gt;.Allocate(n)</c>, the address of room for <c>n</c> items in a list's block, which
    /// <c>List&lt;T&gt;.FromRaw</c> takes over; more items than the largest <c>int</c> end the process as a longer list does, with the
    /// bytes of those items, and a block the system refuses with the bytes asked for (M9).
    /// </summary>
    private string EmitListAllocate(CallExpression c, CallInfo info)
    {
        var list = (ListType)Sub(info.Target!);
        var count = Arguments(c, info, _ => Types.Long, _ => false, _ => null, cConvention: false, owned: false).Single();
        Site(c.Line, "allocation", $"{Types.A(list)}: room that `Allocate` gives");
        var asked = fn.Alloca("i64", "asked");
        var items = fn.Value($"call ptr {StdFunction("ListAllocate")}({count}, i64 {ItemSize(list.Element)}, ptr {asked})");
        Refused(fn.Value($"icmp eq ptr {items}, null"), asked);
        return items;
    }

    /// <summary> R15: <c>List&lt;T&gt;.FromRaw(p, n)</c>, the list of the <c>n</c> items at <c>p</c>, which takes over the block
    /// <c>List&lt;T&gt;.Allocate</c> gave; an <c>n</c> above the largest <c>int</c> ends the process as a longer list does, with the bytes
    /// of its items (M9).
    /// </summary>
    private string EmitListFromRaw(CallExpression c, CallInfo info)
    {
        var list = (ListType)Sub(info.Target!);
        var arguments = Arguments(c, info, j => j == 0 ? new PointerType(list.Element) : Types.Long, _ => false, _ => null, cConvention: false, owned: false);
        var pointer = arguments[0]["ptr ".Length..];
        var count = arguments[1]["i64 ".Length..];
        var tooLong = fn.Label("too.long");
        var fits = fn.Label("fits");
        fn.CondBranch(fn.Value($"icmp sgt i64 {count}, 2147483647"), tooLong, fits);
        fn.Block(tooLong);
        fn.Emit($"call void {RuntimeFunction("AllocationFailed")}(i64 {fn.Value($"mul i64 {count}, {ItemSize(list.Element)}")})");
        fn.Unreachable();
        fn.Block(fits);
        return fn.Value($"call ptr {StdFunction("ListTakeOver")}(ptr {pointer}, i64 {count})");
    }

    /// <summary> T15: <c>string.FromUtf8(b)</c>, the string of the bytes of <c>b</c>, which shares their block, or the case
    /// <c>InvalidUtf8</c> with the count of the bytes in front of the first sequence that is not UTF-8; and
    /// <c>string.FromUtf8Lossy(b)</c>, that string, or where a sequence is not UTF-8 a new one with U+FFFD for each maximal part of one
    /// (section 4).
    /// </summary>
    private string EmitFromUtf8(CallExpression c, CallInfo info, bool lossy)
    {
        var list = Arguments(c, info, _ => new ListType(Types.Byte), _ => false, _ => null, cConvention: false, owned: false).Single()["ptr ".Length..];
        var count = fn.Value($"zext i32 {ListCount(list)} to i64");
        var items = fn.Value($"call ptr {StdFunction("ListItems")}(ptr {list})");
        var invalid = fn.Value($"call i64 {RuntimeFunction("Utf8Invalid")}(ptr {items}, i64 {count})");
        var result = Sub(info.Result);
        var slot = fn.Alloca(Ir(result), "text");
        var valid = fn.Label("utf8");
        var bad = fn.Label("not.utf8");
        var done = fn.Label("utf8.done");
        fn.CondBranch(fn.Value($"icmp slt i64 {invalid}, 0"), valid, bad);
        fn.Block(valid);
        var shared = SharedText(list, count);
        fn.Emit($"store {Ir(result)} {(lossy ? shared : MakeUnion((UnionType)result, Types.String, shared))}, ptr {slot}");
        fn.Branch(done);
        fn.Block(bad);
        string other;
        if (lossy)
        {
            other = fn.Value($"call %kz.str {RuntimeFunction("Utf8Lossy")}(ptr {items}, i64 {count})");
        }
        else
        {
            var union = (UnionType)result;
            var data = union.Cases[1];
            var at = fn.Value($"insertvalue {Ir(data)} undef, i32 {fn.Value($"trunc i64 {invalid} to i32")}, 0");
            other = MakeUnion(union, data, at);
        }

        fn.Emit($"store {Ir(result)} {other}, ptr {slot}");
        fn.Branch(done);
        fn.Block(done);
        return fn.Value($"load {Ir(result)}, ptr {slot}");
    }
}
