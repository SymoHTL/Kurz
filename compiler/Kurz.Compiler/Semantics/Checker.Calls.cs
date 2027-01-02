using System.Numerics;
using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

public sealed partial class Checker
{
    private static readonly IReadOnlyDictionary<TypeParameterSymbol, KurzType> NoMap = new Dictionary<TypeParameterSymbol, KurzType>();

    /// <summary>
    /// A parameter as a call binds it: of a function (F12), a primary constructor (D1) or a function value (F11); <paramref name="Text"/> is, in
    /// a copy, the type of a parameter that takes a function as the function's text writes it, where the value the member is called on gives
    /// it (T19, T33, issue K1095).
    /// </summary>
    private sealed record Slot(string Name, KurzType Type, bool Mut, bool HasDefault, bool GenericPosition, KurzType? Text = null)
    {
        /// <summary>H8: the parameter takes a secret of its type beside the plain value.</summary>
        public bool TakesSecret { get; init; }
    }

    /// <summary>What an argument is before a candidate is picked: its own type, or that it is a lambda to be typed by the parameter it lands on (F13, F14, T27).</summary>
    private sealed class Pre
    {
        public Argument Argument { get; init; } = null!;

        public Typed Typed { get; set; }

        public List<Diagnostic> Diagnostics { get; set; } = [];

        public bool LiteralOnly { get; init; }

        public LambdaExpression? Lambda { get; init; }

        /// <summary>A construct the checker does not read stands as the argument: it was <c>not supported</c> before the pick, and the pick checks nothing of it (E1).</summary>
        public bool Unread { get; init; }

        /// <summary>The argument has no type of its own and is typed by the parameter it lands on: <c>null</c>, which a pointer takes (R10), or the name of a function of Kurz, which a C function type refuses (R17).</summary>
        public bool BySlot { get; init; }

        /// <summary>A list literal (M11): its own type, from its items, where the others fix nothing; read again under the parameter's type, as a literal is (L17).</summary>
        public bool ListLiteral { get; init; }

        /// <summary>
        /// A call with cases beside its success, or a conditional or a <c>match</c> over such calls (<see cref="WholeOf"/>): its whole result,
        /// which a parameter of a written union keeps, where <see cref="Typed"/> is the success every other parameter takes (O4, O2).
        /// </summary>
        public UnionType? Whole { get; init; }

        /// <summary>T40, C9: the argument was read under its parameter's type already (<see cref="ParameterOf"/>), so that <see cref="Commit"/> reads it no more.</summary>
        public bool UnderParameter { get; init; }

        /// <summary>O4, O10: a call whose success is <c>void</c>, which a parameter takes with the call's cases or not at all.</summary>
        public bool VoidSuccess => Whole is not null && Types.IsVoid(Whole.Cases[0]);

        /// <summary>Of a list literal, the whole result of each item that is a call with cases beside its success, null for every other item, which a parameter's item type keeps or unwraps as it does a call's (O4).</summary>
        public IReadOnlyList<UnionType?> ItemWholes { get; init; } = [];

        /// <summary>Of a list literal, its items as the reading for its own type found them, which a reading of it under a parameter's type takes (<see cref="UnderType"/>, issue K1107).</summary>
        public List<Pre> Items { get; init; } = [];

        /// <summary>
        /// T40 (issue K1184): a conditional, a <c>match</c>, a <c>loop</c> or a keyword's use, whose values take the parameter's type, read before that type
        /// was known: what the code before it showed not null and moved, from where it is read again under that type (<see cref="UnderSides"/>).
        /// </summary>
        public (System.Collections.Immutable.ImmutableHashSet<NullPath> Known, MoveState Moves)? Sides { get; init; }
    }

    private sealed class Candidate
    {
        public FunctionSymbol? Function { get; init; }

        public List<Slot> Slots { get; init; } = [];

        public List<TypeParameterSymbol> TypeParameters { get; init; } = [];

        /// <summary>J5: whether the type parameters are the type slots of a keyword, which take no base of two classes for their type.</summary>
        public bool Use { get; init; }

        /// <summary>The slot each argument lands on, after binding (D11).</summary>
        public int[] Binding { get; set; } = [];

        public Dictionary<TypeParameterSymbol, KurzType> Map { get; set; } = [];

        public bool DefaultUsed { get; set; }

        /// <summary>The arguments whose call keeps every case of its result, as the parameter each lands on is a written union (O4).</summary>
        public bool[] Keeps { get; set; } = [];

        public bool KeepsAny => Keeps.Contains(true);

        /// <summary>H14: whether the call has an error of its own where its success holds a case that its signature writes beside it (<see cref="CheckSameBuildFunction"/>).</summary>
        public bool RefusesTwice { get; init; }
        public string? BindingError { get; set; }

        /// <summary>The id the binding error carries: <c>argument-mismatch</c> (D11), or <c>syntax</c> for a count of type arguments no rule gives a meaning (T19, E4).</summary>
        public string BindingErrorId { get; set; } = ErrorIds.ArgumentMismatch;

        public bool CannotInfer { get; set; }

        /// <summary> T27: the type parameter at which <see cref="Infer"/> ended in <c>cannot-infer</c>, the one an argument named in its
        /// text gives nothing; null where it ended at no one type parameter, and the text names no argument.
        /// </summary>
        public TypeParameterSymbol? Uninferred { get; set; }

        /// <summary>T27 with F7: whether nothing gave <see cref="Uninferred"/> a type, as two arguments that differ do, so that a lambda whose parameter waits for it is why the call ends there.</summary>
        public bool Ungiven { get; set; }

        /// <summary>T27 with F7: two types the lambdas of the call give <see cref="Uninferred"/>; null where it is not they that differ.</summary>
        public (KurzType One, KurzType Other)? Differing { get; set; }

        /// <summary>
        /// T27 with F7: of each lambda read for what its body gives (<see cref="InferResults"/>) that gave nothing, the errors of that reading,
        /// which <see cref="Commit"/> reports where nothing else gave its result a type and the lambda's reading under its parameter's type
        /// finds none (E1).
        /// </summary>
        public Dictionary<int, List<Diagnostic>> Unreadable { get; private set; } = [];

        /// <summary>This candidate, not weighed yet, once more, for a second weighing of its call (<see cref="LeftToTheOthers"/>).</summary>
        public Candidate Again()
        {
            var again = (Candidate)MemberwiseClone();
            again.Map = new Dictionary<TypeParameterSymbol, KurzType>(Map);
            again.Unreadable = [];
            return again;
        }

        /// <summary>The message of <c>cannot-infer</c> where this candidate is the call's one: a list literal's (M11); null for a call's, whose message <see cref="GivesNothing"/> completes (T27).</summary>
        public string? CannotInferText { get; init; }

        /// <summary>The first argument whose own type does not fit its parameter, with the parameter's type after substitution.</summary>
        public (int Argument, KurzType Parameter)? Misfit { get; set; }

        /// <summary>T19: the first limit that a type argument, inferred or written, does not meet, with the parameter and the argument; null where each meets all.</summary>
        public UnmetLimit? Unmet { get; set; }

        /// <summary>The name of the data type a construction builds, which an unmet limit's message names where no function stands (T19).</summary>
        public string? Of { get; init; }

        /// <summary>T19, T33: in a copy, the type arguments that the arguments read through a view give, as the function's text writes them; null for none.</summary>
        public Dictionary<TypeParameterSymbol, KurzType>? Written { get; set; }

        /// <summary>T19, T33: in a copy, the type arguments the call writes that name the function's type parameters, as written; null for none.</summary>
        public Dictionary<TypeParameterSymbol, KurzType>? WrittenTypeArguments { get; set; }

        /// <summary>T19, T33 (issue K1095): in a copy, the type arguments that the bodies of the lambdas among the arguments give (T27), as the function's text writes them.</summary>
        public Dictionary<TypeParameterSymbol, KurzType> GivenTexts { get; } = [];

        public bool Fits => BindingError is null && !CannotInfer && Misfit is null && Unmet is null;

        public bool Exact { get; set; }

        public KurzType Result { get; set; } = Types.Error;

        /// <summary>A built-in member's form as a declaration would write it, for the message of a call that fits none of its forms, where no function stands (F13).</summary>
        public string? Form { get; init; }
    }

    private Typed CheckCall(CallExpression c, KurzType? expected, bool keepCases)
    {
        var outer = reading;
        reading = c; // O12
        var typed = CheckCallRead(c, expected, keepCases);
        reading = outer;
        return typed;
    }

    private Typed CheckCallRead(CallExpression c, KurzType? expected, bool keepCases)
    {
        if (c.Read && MemberBeforeName("Environment"))
        {
            // K7: the field, whose member the parser took for the directory of the process (S36)
            NotSupported(c.Line, "a member `CurrentDirectory` of a field named `Environment`");
            return Typed.Error;
        }

        if (c.Callee is MemberAccess m && (m.Conditional || InChain(m.Target)))
        {
            // N5: the call where the chain did not stop, read as every call is, its other cases among it
            return CheckChainCall(m, c, call => CheckExpression(call, null, keepCases));
        }

        var result = CallResult(c, expected);
        if (result.Constant is null || !ReadsFields(c))
        {
            Ran(c); // N9; a question to a type or a field is answered while the program compiles (T33)
        }

        if (result.IsError || Types.Outcomes(result.Type) is not { } u || keepCases && (expected is null || Types.KeepsCases(expected, u)))
        {
            return result; // N8: a `T?` is no outcome list, and a call that returns one yields it whole; D23: so does a named union, one value
        }

        if (model.HasCall(c) && model.CallOf(c).Kind is CallKind.FileLines or CallKind.StdinLines)
        {
            return result; // S16, S22: the loop takes the cases of `f.Lines()` and `Stdin.Lines()`, after its `else` (CheckForIn)
        }

        // O2: the success case is the value; every other case leaves the calling function (O3, O9)
        Propagate(u.Others, c.Line);
        return new Typed(u.Success);
    }

    private Typed CallResult(CallExpression c, KurzType? expected)
    {
        var result = CalleeResult(c, expected);
        if (c.Callee is MemberAccess m && (m.Conditional || InChain(m.Target)))
        {
            return result; // N5: its words and its clause are the call's it is read as (CheckChainCall)
        }

        if (!result.IsError && PlainCallWords(c))
        {
            result = Typed.Error;
        }

        if (c.Vouch > 0 && !result.IsError && !Vouched(c))
        {
            result = Typed.Error; // E1: the call's one error, and a clause after it read with no diagnostic
        }

        if (c.Within is { } bound)
        {
            CallClause(c, bound, result);
        }

        return result;
    }

    /// <summary> U12: <c>copy</c> and <c>move</c> before an argument of a call that is no message and makes no actor, after the call's own
    /// errors (E1), the words of a message and of a <c>spawn</c> being read with its crossing (<see cref="CrossingErrors"/>): <c>copy</c>
    /// is a deep copy wherever it is written, a plain call among them, as Rust's <c>.clone()</c> stands anywhere, recorded for the code
    /// generator, unless the value reaches what the build does not copy (<see cref="CrossingOf"/>), a function value and an interface's
    /// value among them, which no word makes cross, which is <c>not supported</c>; then <c>move</c> and the regions the call merges (<see
    /// cref="PlainCallMoves"/>); whether it reported one.
    /// </summary>
    private bool PlainCallWords(CallExpression c)
    {
        if (ReferenceEquals(c, spawning) || ReferenceEquals(c, sending) || model.TryCallOf(c) is { Kind: CallKind.ActorCall or CallKind.ActorSend })
        {
            return false;
        }

        foreach (var a in c.Arguments)
        {
            if (a.Word == ArgumentWord.Copy)
            {
                var (kind, why, limit, _) = CrossingOf(model.TypeOf(a.Value).Type);
                if ((limit ?? (kind is ActorCrossing.Never or ActorCrossing.MoveAlone ? why : null)) is { } refused)
                {
                    NotSupported(a.Line, $"`copy` of {refused} (U12)");
                    return true;
                }

                model.RecordCopied(a.Value);
            }
        }

        if (model.TryCallOf(c) is { } info)
        {
            return PlainCallMoves(c, info, $"`{CalleeText(c.Callee)}`");
        }

        // a call that typed clean has its callee recorded, a call of a function value as `CallKind.Value`, which `PlainCallMoves` reads by
        // the words of its type (`MoveSlot`), so that what stands here is a call typed with no recorded callee
        if (c.Arguments.FirstOrDefault(a => a.Word == ArgumentWord.Move) is { } moved)
        {
            Report(ErrorIds.MoveAtCall, moved.Line, $"`move` stands before an argument of `{CalleeText(c.Callee)}`, whose parameter is not written `move` (U12)");
            return true;
        }

        return false;
    }

    private Typed CalleeResult(CallExpression c, KurzType? expected)
    {
        if (CheckMake(c) is { } made)
        {
            return made; // T33: `T.Make(f => ...)` in a copy
        }

        if (CheckFromNumber(c) is { } numbered)
        {
            return numbered; // T33, D18: `T.From(n)` in a copy
        }

        if ((CheckFieldQuestion(c) ?? CheckFieldsCount(c) ?? CheckUsesCount(c)) is { } known)
        {
            return known; // T33, D25: `f.Has<KeyAttribute>()`, `f.Is<int>()`, `T.Fields.Count(f => ...)` and `Table.Uses.Count(t => ...)` in a copy
        }

        if ((FieldGetOfText(c) ?? AttributeOfText(c)) is { } got)
        {
            return got; // T34: `f.Get(value)` of a loop over `T.Fields` on a function's text
        }

        if (NamedAlone(c.Callee) is { } alone && TypeCalled(alone, c) is { } type)
        {
            if (CallOfType(type.Name, c, expected) is { } its)
            {
                return its; // K7, W1: the type of the name, whichever member around the place has the name too
            }

            if (EnumCalled(type.Name, c))
            {
                return Typed.Error;
            }
        }

        switch (c.Callee)
        {
            case NameExpression n when IsQueryCall(n.Name):
                return CheckQueryCall(c, n.Name);
            case NameExpression n:
                {
                    if (LeftOutSlot(n.Name, out _))
                    {
                        CheckName(n); // J2, J5: a call of a slot of a part left out reads it, whatever function of the file has its name
                        CheckArgumentsLoosely(c);
                        return Typed.Error;
                    }

                    var (variable, _) = Lookup(n.Name);
                    if (variable is not null)
                    {
                        variable.Read = true;
                        model.RecordName(n, variable);
                        UseOfMoved(n, variable, n.Line); // U12: a call of a function value is a use of it
                        var value = Narrowed(n, new Typed(variable.Type)); // N3: a nullable C function known not null (R17)
                        model.RecordType(n, value);
                        return CallValue(value.Type, c);
                    }

                    var named = BesideField(ImplicitMethods(n.Name), ImplicitField(n.Name) is not null);
                    if (ImplicitPropertyOf(n.Name) is { } property && !InStaticMember())
                    {
                        var read = ReadImplicitProperty(n, property);
                        if (read.IsError)
                        {
                            CheckArgumentsLoosely(c);
                            return Typed.Error;
                        }

                        model.RecordType(n, read);
                        return CallValue(read.Type, c, property); // K7, F11: the property's value is called, as a field's value is
                    }

                    if (named is not null)
                    {
                        return CallImplicitMethod(named, n, c, expected); // K7: a method of `this`
                    }

                    if (CurrentImpl() is not null && ImplNameRead(n.Name, n.Line))
                    {
                        CheckArgumentsLoosely(c); // K7, K21: a member goes before a function of the name, which the call would mean without a word
                        return Typed.Error;
                    }

                    if (ImplicitField(n.Name) is { } implicitField)
                    {
                        var field = ReadImplicitField(n, implicitField);
                        model.RecordType(n, field);
                        return CallValue(field.Type, c); // F11: a field of function type
                    }

                    if (ImplicitStaticField(n.Name) is not null || InstanceFieldInStatic(n.Name, n.Line))
                    {
                        var value = CheckName(n); // K18, K19: what a call of a `static` field's value says
                        if (!value.IsError)
                        {
                            model.RecordType(n, value);
                            return CallValue(value.Type, c);
                        }

                        CheckArgumentsLoosely(c);
                        return Typed.Error;
                    }

                    if (OutOfReachInDefault(n.Name, n.Line) || MethodOfUnionAround(n.Name, n.Line))
                    {
                        // K7, V10: a member of the class hides a name outside it in a default as in a method, as C# refuses it there
                        // (CS0236), so a method of the instance is refused before a top-level function of its name is looked up
                        CheckArgumentsLoosely(c);
                        return Typed.Error;
                    }

                    if (frame.Reserved is not null && frame.Reserved.Contains(n.Name))
                    {
                        CheckName(n);
                        CheckArgumentsLoosely(c);
                        return Typed.Error;
                    }

                    if (n.Name.StartsWith(Parser.StdName, StringComparison.Ordinal))
                    {
                        return CheckStdName(c, n.Name[Parser.StdName.Length..], expected); // J14: a function or an actor of `std/` that its keyword's template names
                    }

                    if (n.Name is "print" or "eprint")
                    {
                        return CheckPrint(c, n.Name);
                    }

                    if (IsFenceName(n.Name))
                    {
                        return CheckFence(c); // R19
                    }

                    if (Types.ByName.TryGetValue(n.Name, out var primitive))
                    {
                        return CheckConversion(primitive, c);
                    }

                    if (CallOfType(n.Name, c, expected) is { } constructed)
                    {
                        return constructed;
                    }

                    if (cFunctions.TryGetValue(n.Name, out var cFunction))
                    {
                        return CallC(cFunction, c, expected); // R16
                    }

                    if (functions.TryGetValue(n.Name, out var candidates))
                    {
                        return ResolveCall(VisibleAt(candidates, n.Name, n.Line), c, expected);
                    }

                    if (refused.Exists(f => f.Name == n.Name))
                    {
                        // E1: the declaration refused as `redeclared` is the one error (V9), and a call of it reports nothing more, as a read of a variable refused so
                        CheckArgumentsLoosely(c);
                        return Typed.Error;
                    }

                    if (interfaces.ContainsKey(n.Name))
                    {
                        NotSupported(n.Line, $"a call of the interface `{n.Name}`, which has no constructor (K6)");
                        CheckArgumentsLoosely(c);
                        return Typed.Error;
                    }

                    if (EnumCalled(n.Name, c))
                    {
                        return Typed.Error;
                    }

                    if (IsUnreadName(n.Name) || ProcessNameAsValue(n.Name, n.Line))
                    {
                        CheckArgumentsLoosely(c);
                        return Typed.Error;
                    }

                    if (n.Name == "asm")
                    {
                        Report(ErrorIds.Syntax, n.Line, "`asm` is a statement of its own and no value (R11, E4)");
                        CheckArgumentsLoosely(c);
                        return Typed.Error;
                    }

                    if (n.Name is "Ptr" or "SizeOf")
                    {
                        // R14 states `Ptr<T>(x)` and `SizeOf<T>()`; another count of type arguments or arguments is text no rule gives a meaning (E4)
                        var shaped = c.TypeArguments.Count == 1 && c.Arguments.Count == (n.Name == "Ptr" ? 1 : 0);
                        if (shaped)
                        {
                            return n.Name == "Ptr" ? CheckPtr(c) : CheckSizeOf(c);
                        }

                        Report(ErrorIds.Syntax, n.Line, $"R14 writes `{n.Name}` as `{(n.Name == "Ptr" ? "Ptr<T>(x)" : "SizeOf<T>()")}` (E4)");
                        CheckArgumentsLoosely(c);
                        return Typed.Error;
                    }

                    if (standingIn is null && declaredNames.TryGetValue(n.Name, out var declaredName))
                    {
                        return CallValue(ReadDeclaredName(n, declaredName).Type, c); // J17: its value is called, as a field's value is (F11)
                    }

                    if (!ImplNameRead(n.Name, n.Line))
                    {
                        NothingVisible(n);
                    }

                    CheckArgumentsLoosely(c);
                    return Typed.Error;
                }

            case TypeMemberAccess t:
                return CheckTypeMemberCall(t, c); // R15
            case MemberAccess { Target: NameExpression cacheName, Conditional: false } m when caches.TryGetValue(cacheName.Name, out var cache) && Lookup(cacheName.Name).Variable is null && !IsMemberName(cacheName.Name):
                return CheckCacheCall(c, m, cache); // J16: a cache's `Remove(key)` and `Clear()`
            case MemberAccess { Target: NameExpression folderName } m when used.TryGetValue(folderName.Name, out var folder) && Lookup(folderName.Name).Variable is null:
                return CheckFolderCall(folder, folderName.Name, m, c, expected);
            case MemberAccess m:
                return CheckMethodCall(m, c);
            default:
                {
                    var callee = CheckExpression(c.Callee, null);
                    return CallValue(callee.Type, c);
                }
        }
    }

    /// <summary>
    /// K7, W1: the type that a call of a name alone makes a value of. Behind <c>spawn</c>, and before written type arguments where no method has the name, it is the type
    /// whether or not a member has it; elsewhere the type of a member of its name, null where the name means the member alone, a method among them, or no member has it.
    /// </summary>
    private NameExpression? TypeCalled(NameExpression n, CallExpression c)
    {
        var method = CurrentClass() is { } owner ? MethodsOf(owner, n.Name)?.Exists(f => !f.IsProperty) ?? false : CurrentData() is { } data && BodyDeclares(data, n.Name) && data.Field(n.Name) is null;
        return ReferenceEquals(spawning, c) || (c.TypeArguments.Count > 0 && !method) ? AsAnyType(n) : method ? null : AsItsType(n, null);
    }

    /// <summary>A call of the name of a type that makes a value of it: a list, bytes, a text builder, a map, a <c>data</c> type, a class; null where no such type has the name.</summary>
    private Typed? CallOfType(string name, CallExpression c, KurzType? expected) => name switch
    {
        "List" => CheckListConstruction(c),
        "Bytes" => CheckBytesConstruction(c),
        "TextBuilder" => CheckTextBuilderConstruction(c), // X15
        "Map" => CheckMapConstruction(c),
        _ when dataTypes.TryGetValue(name, out var data) => ClosedMade(data.Name, data.IsClosed, c) ? Typed.Error : CheckConstruction(data, c, expected), // K21, D2
        _ when classes.TryGetValue(name, out var symbol) =>
            ClosedMade(symbol.Name, symbol.IsClosed, c) || SpawnRequired(symbol, c) ? Typed.Error : CheckClassConstruction(symbol, c, expected), // K21, U2, K1
        _ => null,
    };

    /// <summary> D18, D19: the name of an enum or a flags type with a call, which makes no value of it: that of a number is
    /// <c>Plan.From(n)</c>, against C#'s cast, which the option wrote <c>Plan(2)</c> and C# writes <c>(Plan)2</c> (section 4).
    /// </summary>
    private bool EnumCalled(string name, CallExpression c)
    {
        if (!enums.ContainsKey(name) && !flagsTypes.ContainsKey(name))
        {
            return false;
        }

        Report(ErrorIds.Syntax, c.Callee.Line, enums.ContainsKey(name)
            ? $"`{name}` is an enum, and the value of a number is `{name}.From(n)` (D18)"
            : $"`{name}` is a flags type, and the set of a number is `{name}.From(n)` (D19)");
        CheckArgumentsLoosely(c);
        return true;
    }

    /// <summary> A call of a function of a folder a `use` brought in (F10), qualified by the folder's name, `sys.Write(...)`, as the
    /// design record's section 2 states it, among the functions of the folder's file and of the file read beside it, the architecture's in
    /// <c>sys</c>; a function of the folder that is not `pub` is not visible here (F9).
    /// </summary>
    private Typed CheckFolderCall(Checker folder, string name, MemberAccess m, CallExpression c, KurzType? expected)
    {
        var all = (folder.functions.TryGetValue(m.Member, out var list) ? list : [])
            .Concat(folder.Beside is { } beside && beside.functions.TryGetValue(m.Member, out var besideList) ? besideList : [])
            .ToList();
        var visible = all.Where(f => f.Declaration is { } d && d.Modifiers.HasFlag(Modifiers.Pub)).ToList();
        if (visible.Count == 0)
        {
            if (all.Count > 0)
            {
                Report(ErrorIds.NotVisible, m.Line, $"`{m.Member}` of the folder `{name}` is not `pub` (F9)");
            }
            else
            {
                Report(ErrorIds.UnknownName, m.Line, $"the folder `{name}` has no function `{m.Member}` (V10)");
            }

            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        var result = ResolveCall(visible, c, expected, out var picked);
        if (picked is not null)
        {
            folderCalls.Add(picked);
        }

        return result;
    }

    /// <summary>The arguments checked for their own defects, where the call itself is already wrong.</summary>
    private void CheckArgumentsLoosely(CallExpression c)
    {
        foreach (var a in c.Arguments)
        {
            CheckArgumentLoosely(a.Value);
        }
    }

    /// <summary>A lambda whose parameters nothing types is read with its diagnostics dropped: its own error would stand beside the call's (E1), and the variables it reads still count.</summary>
    private void CheckArgumentLoosely(Expression value)
    {
        if (Unwrap(value) is LambdaExpression l && l.Parameters.Any(p => p.Type is null))
        {
            CheckLoosely(value);
            return;
        }

        CheckExpression(value, Untyped(value));
    }

    /// <summary>
    /// The type a value is read with where its site's type is unknown, the error: none, but for a <c>null</c>, which takes its type from the site
    /// (N6) and so stands for the error (E1), and for a lambda whose parameters have types, whose body can give a <c>null</c> (issue K1126).
    /// </summary>
    private static ErrorType? Untyped(Expression value) =>
        Unwrap(value) is NullLiteral || (Unwrap(value) is LambdaExpression l && l.Parameters.All(p => p.Type is not null)) ? Types.Error : null;

    /// <summary>T19: a callee without type parameters, <c>print</c>, a conversion, a function value or a list's method, takes no type argument; one written is a count no rule gives a meaning (E4).</summary>
    private bool RefusesTypeArguments(CallExpression c, string callee)
    {
        if (c.TypeArguments.Count == 0)
        {
            return false;
        }

        Report(ErrorIds.Syntax, c.Line, $"{callee} takes no type arguments (T19; E4 for another count)");
        CheckArgumentsLoosely(c);
        return true;
    }

    /// <summary>
    /// F11: a call of a function value, by position; of a nullable one, N2's error, as a member read from it is. A value of another type that
    /// <paramref name="property"/> gives is called where the program takes the property for a method (K7), so its text says that it is one.
    /// </summary>
    private Typed CallValue(KurzType type, CallExpression c, FunctionSymbol? property = null)
    {
        if (Types.IsError(type))
        {
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        if (Types.NonNull(type) is FunctionType or CFunctionType)
        {
            Report(ErrorIds.NullableUnchecked, c.Line, $"{Types.A(type)} is called without a check (N2)");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        if (type is CFunctionType cf)
        {
            RequireRaw(c.Line, "a call through a value of a C function type", "R17");
            if (RefusesTypeArguments(c, $"{Types.A(type)}"))
            {
                return Typed.Error;
            }

            var cSlots = cf.Parameters.Select((p, i) => new Slot($"#{i}", p, false, false, false)).ToList();
            return Record(c, CallKind.Value, Call([new Candidate { Slots = cSlots, Result = cf.Result }], c, null, out var cPicked), cPicked);
        }

        if (type is not FunctionType f)
        {
            Report(ErrorIds.TypeMismatch, c.Line, property is null
                ? $"{Types.A(type)} is no function and cannot be called (F11)"
                : $"`{property.Name}` is a property{(property.Owner is { } owner ? $" of `{owner.Name}`" : "")}, whose value is {Types.A(type)} and no function, and cannot be called: read it without `()` (K7, F11)");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        if (RefusesTypeArguments(c, $"{Types.A(type)}"))
        {
            return Typed.Error;
        }

        var text = View(c.Callee, f) as FunctionType; // T19, T33 (issue K1095): the parameters as the function's text writes them
        var slots = f.Parameters.Select((p, i) => new Slot($"#{i}", p, false, false, false, text?.Parameters[i])).ToList();
        var candidate = new Candidate { Slots = slots, Result = f.Result };
        return Record(c, CallKind.Value, Call([candidate], c, null, out var picked), picked);
    }

    /// <summary>A1, A17: <c>print(value)</c> and <c>eprint(value)</c>, which the same rules hold; <paramref name="name"/> is the one called.</summary>
    private Typed CheckPrint(CallExpression c, string name)
    {
        if (RefusesTypeArguments(c, $"`{name}`"))
        {
            return new Typed(Types.Void);
        }

        if (c.Arguments.Count != 1 || c.Arguments[0].Name is not null)
        {
            Report(ErrorIds.ArgumentMismatch, c.Line, $"`{name}` takes one value (A1)");
            CheckArgumentsLoosely(c);
            return new Typed(Types.Void);
        }

        var argument = c.Arguments[0];
        if (argument.Mut)
        {
            Report(ErrorIds.MutAtCall, argument.Line, $"`{name}` changes nothing: no `mut` before its argument (M7)");
            CheckArgumentsLoosely(c); // the call's own error: nothing more about it (E1)
            return new Typed(Types.Void);
        }

        var t = CheckExpression(argument.Value, null);
        if (Types.IsVoid(t.Type))
        {
            Report(ErrorIds.Syntax, c.Line, "a call with a `void` success used as a value (O10)");
        }
        else if (!t.IsError && HoldsVector(t.Type))
        {
            NotSupported(c.Line, VectorText);
        }
        else if (!t.IsError && RefusesSecretText(t.Type, c.Line))
        {
            // H8: reported
        }
        else if (!t.IsError && !HasText(t.Type))
        {
            Report(ErrorIds.NoText, c.Line, $"{Types.A(t.Type)} has no text to print{WithoutText(t.Type)} (A4, A7, A10)");
        }
        else if (PrivateText(t.Type, c.Line))
        {
            // A9, A15: reported
        }
        else if (HoldsRaw(t.Type, []))
        {
            NotSupported(c.Line, "the text of a raw pointer or of a C function value, which no rule gives (A4, R10, R17)");
        }

        model.RecordCall(c, new CallInfo(name == "print" ? CallKind.Print : CallKind.ErrorPrint, null, null, null, NoMap, [0], 1, Types.Void));
        return new Typed(Types.Void);
    }

    /// <summary> J15: whether a use of <c>every</c> in the code that <paramref name="f"/> reads starts a job: the top-level code, a block
    /// of it among it, an <c>if</c>'s or a loop's (record section 10), and a statement of a <c>parallel</c> block there (assumed:
    /// the build's reading, a case F1 does not name); the block of an <c>attempt</c> that stands where a use starts a job, the
    /// block of another such <c>attempt</c> among them, whose job the root supervises as it does the top-level code's (B1 there;
    /// assumed: the build's reading of a block in a block), but for the block of an <c>attempt</c> of <c>retry</c>'s template, which
    /// runs the body of a use up to its count of times; and a keyword's template read where the keyword is declared, whose every use
    /// decides it where the use stands (B1).
    /// </summary>
    private bool StartsJobs(Frame f) => f switch
    {
        { IsTopLevel: true, Class: null } or { Template: true } => true,
        { Attempt: { } a, Outer: { } outer } => !retryFirsts.ContainsKey(a) && StartsJobs(outer),
        _ => false,
    };

    /// <summary> J14: the call of <c>RetryCount(times)</c> that the template of <c>retry</c> makes, a function of <c>std/</c> with no <c>pub</c>, which no file names
    /// and which its keyword's template reaches all the same (record section 9), lowered where it stands, so that a count under 1 is <c>retry-count</c> at the use's
    /// file and line (section 9, rule 7; assumed). A name of <c>std/</c>'s templates that names no such function is the parser's
    /// defect. The call of <c>EveryInterval(interval)</c> that the template of <c>every</c> makes is lowered so too, an interval of zero or less
    /// <c>every-interval</c> at the use's file and line (record section 10, assumed: E5), and <c>EveryJob(...)</c>, the actor of <c>std/</c> that the template
    /// spawns, is constructed as an actor of the file is (E3), in the top-level code alone (J15). In a file read without <c>std/</c> the use is <c>not supported</c>,
    /// and its block is read with what it reports dropped (<see cref="WithoutStd"/>).
    /// </summary>
    private Typed CheckStdName(CallExpression c, string name, KurzType? expected)
    {
        if (std is null)
        {
            NotSupported(c.Line, name == "RetryCount"
                ? "`retry`, a keyword of `std/`, in a file read without `std/`, which declares what its template calls (J14)"
                : "`every`, a keyword of `std/`, in a file read without `std/`, which declares what its template calls (J15)");
            return Typed.Error;
        }

        if (std.classes.TryGetValue(name, out var actor) && actor.IsActor)
        {
            if (!StartsJobs(frame))
            {
                // section 10: a use starts no job in a function, a method, a lambda, the body of another `every` or of `retry`, or the block
                // of an `attempt` that stands in one of them (StartsJobs), so that one there is not read (for where it builds), and one
                // inside an actor, whose job belongs to each instance, with it (E4)
                NotSupported(c.Line, "`every` outside the top-level code, which alone starts a job of `every` (section 10, J15)");
                CheckArgumentsLoosely(c);
                return Typed.Error;
            }

            model.RecordRootJob(c); // B1: the root supervises the job wherever the code that spawns it runs
            return SpawnRequired(actor, c) ? Typed.Error : CheckClassConstruction(actor, c, expected); // U2: the job of `every`
        }

        var (kind, type, what) = name switch
        {
            "RetryCount" => (CallKind.RetryCount, (KurzType)Types.Int, "the count of `retry`"),
            "EveryInterval" => (CallKind.EveryInterval, Types.Duration, "the interval of `every`"),
            _ => throw new InvalidOperationException($"the template of a keyword of `std/` names `{name}` at {Lined(c.Line)}, which `std/` declares as no check of a keyword and no actor"),
        };

        if (!std.functions.TryGetValue(name, out var declared) || declared is not [{ Parameters: [{ Type: var parameter }] } function]
            || !Types.Same(parameter, type) || !Types.IsVoid(function.ReturnType) || c.Arguments is not [{ Name: null, Word: ArgumentWord.None } argument])
        {
            throw new InvalidOperationException($"the template of a keyword of `std/` calls `{name}` at {Lined(c.Line)}, which `std/` declares as no `void {name}({type} ...)`");
        }

        var t = CheckExpression(argument.Value, type);
        if (!t.IsError && !Types.Assignable(t.Type, type))
        {
            throw new InvalidOperationException($"{what} at {Lined(c.Line)} is {Types.A(t.Type)}, which its template binds to {Types.A(type)} (J5)");
        }

        model.RecordCall(c, new CallInfo(kind, function, null, null, NoMap, [0], 1, Types.Void));
        return new Typed(Types.Void);
    }

    /// <summary>T10: a conversion written as a call of a number type or a time type (T29); the constant folded as T6 and T26 say.</summary>
    private Typed CheckConversion(PrimitiveType target, CallExpression c)
    {
        if (!Types.IsNumber(target) && !Types.IsTime(target))
        {
            NotSupported(c.Line, $"a conversion to `{target}`, a type that is neither a number type nor a time type (T10, T29)");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        if (RefusesTypeArguments(c, $"a conversion to `{target}`"))
        {
            return Typed.Error;
        }

        if (c.Arguments.Count != 1 || c.Arguments[0].Name is not null)
        {
            Report(ErrorIds.ArgumentMismatch, c.Line, $"a conversion to `{target}` takes one value (T10)");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        if (c.Arguments[0].Mut)
        {
            Report(ErrorIds.MutAtCall, c.Arguments[0].Line, "a conversion changes nothing: no `mut` before its argument (M7)");
            CheckArgumentsLoosely(c); // the call's own error: nothing more about it (E1)
            return Typed.Error;
        }

        var argument = c.Arguments[0].Value;
        Typed source;
        if (IsLiteralOnly(argument))
        {
            // L17: the conversion reaches the integer literals inside it, whatever number or time type it names; a fraction or
            // exponent literal keeps its own type, so that `float(1e300)` converts a double (T26) instead of reading the literal as a float
            var kept = realKeepsOwnType;
            realKeepsOwnType = true;
            source = CheckExpression(argument, target);
            realKeepsOwnType = kept;
        }
        else
        {
            source = CheckExpression(argument, null);
        }

        if (source.IsError)
        {
            return Typed.Error;
        }

        var converted = SecretConversion(target, argument, source, c.Line) ?? ConvertKind(target, c, source);
        if (!converted.IsError)
        {
            model.RecordCall(c, new CallInfo(CallKind.Conversion, null, null, target, NoMap, [0], 1, converted.Type));
        }

        return converted;
    }

    /// <summary>T10, T13, R14: a value that typed, converted to a number type, a time type or, from a pointer, a <c>long</c>.</summary>
    private Typed ConvertKind(PrimitiveType target, CallExpression c, Typed source)
    {
        if (Types.IsNumber(source.Type) && Types.IsNumber(target))
        {
            return ConvertNumber(source, target, c.Line);
        }

        if (Types.IsTime(source.Type) && Types.IsTime(target))
        {
            if (Types.IsDuration(source.Type) != Types.IsDuration(target) || Types.IsInstant(source.Type) != Types.IsInstant(target)) // T36
            {
                Report(ErrorIds.TypeMismatch, c.Line, $"{Types.A(source.Type)} is no `{target}` ({(Types.IsInstant(source.Type) || Types.IsInstant(target) ? "T36" : "T13")})");
                return Typed.Error;
            }

            if (source.Constant is IntegerConstant k && !Types.Fits(k.Value, target))
            {
                Report(ErrorIds.ConstantOverflow, c.Line, $"the constant does not fit {Types.A(target)} (T6, T29)");
                return Typed.Error;
            }

            return new Typed(target, source.Constant);
        }

        if (source.Type is PointerType && target.Kind == Primitive.Long)
        {
            return new Typed(Types.Long); // R14: the address a pointer holds
        }

        Add(Diagnostic.Error(ErrorIds.TypeMismatch, c.Line, $"{Types.A(source.Type)} is not converted to {Types.A(target)} (T10, {(Types.IsInstant(source.Type) || Types.IsInstant(target) ? "T36" : "T13")})")
            with { OwnHelp = Types.IsDuration(source.Type) && Types.IsNumber(target) ? DurationHelp(source.Type) : null });
        return Typed.Error;
    }

    private Typed ConvertNumber(Typed source, PrimitiveType target, int line)
    {
        switch (source.Constant)
        {
            case IntegerConstant k:
                if (Types.IsInteger(target))
                {
                    if (!Types.Fits(k.Value, target))
                    {
                        Report(ErrorIds.ConstantOverflow, line, $"{k.Value} does not fit {Types.A(target)} (T6)");
                        return Typed.Error;
                    }

                    return new Typed(target, k);
                }

                if (Types.IsDecimal(target))
                {
                    if (BigInteger.Abs(k.Value) > DecimalMax)
                    {
                        Report(ErrorIds.ConstantOverflow, line, $"{k.Value} does not fit a `decimal` (T6)");
                        return Typed.Error;
                    }

                    return new Typed(target, new DecimalConstant((decimal)k.Value));
                }

                return new Typed(target, new RealConstant(target.Kind == Primitive.Float ? FloatOf(k.Value) : DoubleOf(k.Value))); // T23: rounded once; an integer constant of its own type lies inside the range of both
            case RealConstant r:
                if (Types.IsInteger(target))
                {
                    if (double.IsNaN(r.Value) || double.IsInfinity(r.Value))
                    {
                        Report(ErrorIds.ConstantOverflow, line, $"`{r.Value}` fits no integer type (T6)");
                        return Typed.Error;
                    }

                    var truncated = new BigInteger(Math.Truncate(r.Value));
                    if (!Types.Fits(truncated, target))
                    {
                        Report(ErrorIds.ConstantOverflow, line, $"{truncated} does not fit {Types.A(target)} (T6)");
                        return Typed.Error;
                    }

                    return new Typed(target, new IntegerConstant(truncated));
                }

                if (Types.IsDecimal(target))
                {
                    // (double)decimal.MaxValue rounds up to 2^96, one above the range, so a value equal to it is outside too
                    if (double.IsNaN(r.Value) || double.IsInfinity(r.Value) || Math.Abs(r.Value) >= (double)decimal.MaxValue)
                    {
                        Report(ErrorIds.ConstantOverflow, line, "the value does not fit a `decimal` (T6)");
                        return Typed.Error;
                    }

                    return new Typed(target, new DecimalConstant(ToDecimal(r.Value)));
                }

                // T26: a `double` into a `float` beyond its range becomes an infinity and loses nothing the rule names, so no error
                return new Typed(target, new RealConstant(target.Kind == Primitive.Float ? (float)r.Value : r.Value));
            case DecimalConstant m:
                if (Types.IsInteger(target))
                {
                    var truncated = new BigInteger(decimal.Truncate(m.Value));
                    if (!Types.Fits(truncated, target))
                    {
                        Report(ErrorIds.ConstantOverflow, line, $"{truncated} does not fit {Types.A(target)} (T6)");
                        return Typed.Error;
                    }

                    return new Typed(target, new IntegerConstant(truncated));
                }

                return Types.IsDecimal(target) ? new Typed(target, m) : new Typed(target, new RealConstant(target.Kind == Primitive.Float ? (float)m.Value : (double)m.Value));
            default:
                return new Typed(target);
        }
    }

    /// <summary> T6, T26: a <c>double</c> inside decimal's range rounded to decimal's precision: its exact
    /// binary value at the largest scale up to 28 whose digits fit decimal's 96 bits, rounded half to even, and
    /// its zeros at the end removed down to the scale 0, a zero's among them, which has no sign. The conversion
    /// of the runtime library keeps 15 significant digits, so that <c>decimal(0.1) - 0.1m</c> would be 0.
    /// </summary>
    private static decimal ToDecimal(double value)
    {
        var bits = BitConverter.DoubleToInt64Bits(value);
        var exponent = (int)((bits >> 52) & 0x7FF);
        var fraction = bits & 0xFFFFFFFFFFFFFL;
        var mantissa = new BigInteger(exponent == 0 ? fraction : fraction | (1L << 52));
        var power = Math.Max(exponent, 1) - 1075; // the value is mantissa * 2^power
        var numerator = power >= 0 ? mantissa << power : mantissa;
        var denominator = power >= 0 ? BigInteger.One : BigInteger.One << -power;
        var limit = BigInteger.One << 96;
        for (var scale = 28; scale >= 0; scale--)
        {
            var digits = BigInteger.DivRem(numerator * BigInteger.Pow(10, scale), denominator, out var remainder);
            var twice = remainder * 2;
            if (twice > denominator || (twice == denominator && !digits.IsEven))
            {
                digits += 1;
            }

            if (digits >= limit)
            {
                continue;
            }

            while (scale > 0 && digits % 10 == 0)
            {
                digits /= 10;
                scale--;
            }

            var mask = new BigInteger(uint.MaxValue);
            return new decimal((int)(uint)(digits & mask), (int)(uint)((digits >> 32) & mask), (int)(uint)(digits >> 64), bits < 0 && !digits.IsZero, (byte)scale);
        }

        throw new InvalidOperationException("the value is outside decimal's range"); // the caller reported it: `constant-overflow` (T6)
    }

    /// <summary>M9: <c>Bytes()</c>, an empty list of bytes, through the second name of <c>List&lt;byte&gt;</c> (section 4).</summary>
    private Typed CheckBytesConstruction(CallExpression c)
    {
        if (RefusesTypeArguments(c, "`Bytes()`"))
        {
            return Typed.Error;
        }

        if (c.Arguments.Count != 0)
        {
            Report(ErrorIds.ArgumentMismatch, c.Line, "`Bytes()` takes no arguments (M9)");
            CheckArgumentsLoosely(c);
        }

        var list = new ListType(Types.Byte);
        model.RecordCall(c, new CallInfo(CallKind.ListNew, null, null, null, NoMap, [], 0, list));
        return new Typed(list);
    }

    /// <summary> T15: <c>string.FromUtf8(b)</c>, a string of the bytes of <c>b</c> or the case <c>InvalidUtf8</c>, and
    /// <c>string.FromUtf8Lossy(b)</c>, a string with each sequence that is not UTF-8 read as U+FFFD (section 4).
    /// </summary>
    private Typed CheckFromUtf8(CallExpression c, bool lossy)
    {
        var form = lossy ? "`string.FromUtf8Lossy`" : "`string.FromUtf8`";
        if (RefusesTypeArguments(c, form))
        {
            return Typed.Error;
        }

        KurzType result = lossy ? Types.String : new UnionType([Types.String, new DataType(dataTypes["InvalidUtf8"], [])]);
        var candidate = new Candidate { Slots = [new Slot("b", new ListType(Types.Byte), false, false, false)], Result = result };
        var typed = Call([candidate], c, null, out var picked);
        if (picked is not null && !typed.IsError)
        {
            model.RecordCall(c, new CallInfo(lossy ? CallKind.FromUtf8Lossy : CallKind.FromUtf8, null, null, result, NoMap, picked.Binding, 1, result));
        }

        return typed;
    }

    /// <summary> X7: <c>long.Parse(s)</c>, and the same call on each number type, the number the string holds or the case
    /// <c>ParseError</c>, an outcome (O1), as Rust's <c>parse</c> (section 12); the parameter takes C#'s name.
    /// </summary>
    private Typed CheckParse(CallExpression c, string name, PrimitiveType number)
    {
        if (RefusesTypeArguments(c, $"`{name}.Parse`"))
        {
            return Typed.Error;
        }

        KurzType result = new UnionType([number, new DataType(dataTypes["ParseError"], [])]);
        var candidate = new Candidate { Slots = [new Slot("s", Types.String, false, false, false)], Result = result };
        var typed = Call([candidate], c, null, out var picked);
        if (picked is not null && !typed.IsError)
        {
            model.RecordCall(c, new CallInfo(CallKind.Parse, null, null, result, NoMap, picked.Binding, 1, result));
        }

        return typed;
    }

    /// <summary> T38: the constructors of a time of a count, with the nanoseconds of one unit of each: one for each unit of a duration
    /// literal (L14), as C#'s <c>TimeSpan.FromSeconds</c> and its siblings, and on a <c>timestamp</c> the seconds and the milliseconds
    /// since 1970, as C#'s <c>DateTimeOffset.FromUnixTimeSeconds</c> and <c>FromUnixTimeMilliseconds</c> (section 4; the units, those of a
    /// duration literal, assumed).
    /// </summary>
    private static readonly Dictionary<(string Type, string Member), long> TimeFrom = new()
    {
        [("duration", "FromNanoseconds")] = 1,
        [("duration", "FromMicroseconds")] = 1_000,
        [("duration", "FromMilliseconds")] = 1_000_000,
        [("duration", "FromSeconds")] = 1_000_000_000,
        [("duration", "FromMinutes")] = 60_000_000_000,
        [("duration", "FromHours")] = 3_600_000_000_000,
        [("duration", "FromDays")] = 86_400_000_000_000,
        [("timestamp", "FromUnixSeconds")] = 1_000_000_000,
        [("timestamp", "FromUnixMilliseconds")] = 1_000_000,
    };

    /// <summary>
    /// T39: the nanoseconds of the unit a duration's <c>TotalX</c> member counts in, the unit of <c>duration.FromX</c> in <see cref="TimeFrom"/>,
    /// or null where <paramref name="member"/> names no such member.
    /// </summary>
    internal static long? TotalScale(string member) =>
        member.StartsWith("Total", StringComparison.Ordinal) && TimeFrom.TryGetValue(("duration", "From" + member["Total".Length..]), out var scale) ? scale : null;

    /// <summary> T39: the help line of a refusal that asked for the count of a duration, divided by a duration or converted to a number,
    /// naming the members that give it (section 4), the operands <paramref name="types"/>; <c>WholeNanoseconds</c> where none is a
    /// <c>longduration</c>, which has no such member.
    /// </summary>
    private static string DurationHelp(params KurzType[] types) => types.All(t => t is PrimitiveType { Kind: Primitive.Duration })
        ? "read its count with a member: `.TotalMilliseconds` or another unit's, a `double`, or `.WholeNanoseconds`, the exact `long`"
        : "read its count with a member: `.TotalMilliseconds` or another unit's, a `double`";

    /// <summary> T38: <c>duration.FromSeconds(n)</c> and the other constructors of <see cref="TimeFrom"/>, the time of a count, a
    /// <c>long</c> or a <c>double</c> (section 4). A count of an integer type that widens to <c>long</c> (T8) takes the <c>long</c> form and
    /// any other number the <c>double</c> form, as C# picks <c>TimeSpan.FromSeconds(long)</c> for an integer by its better conversion from
    /// .NET 9 on; a constant count whose time does not fit is <c>constant-overflow</c> (T6), a <c>ulong</c> constant decided by the
    /// <c>double</c> the program computes of it.
    /// </summary>
    private Typed CheckTimeFrom(CallExpression c, KurzType result, long scale, string form)
    {
        if (RefusesTypeArguments(c, form))
        {
            return Typed.Error;
        }

        var own = Typed.Error;
        if (c.Arguments is [{ Mut: false } only])
        {
            Push(); // the count's own type picks the form; the call types it again with the form's parameter
            own = CheckExpression(only.Value, null);
            Pop(commit: false);
        }

        var real = !own.IsError && own.Type is PrimitiveType { Kind: var kind } && Types.IsNumber(own.Type) && !(Types.IsInteger(own.Type) && Types.Widens(kind, Primitive.Long));
        KurzType count = real ? Types.Double : Types.Long;
        var candidate = new Candidate { Slots = [new Slot("count", count, false, false, false)], Result = result };
        var typed = Call([candidate], c, null, out var picked);
        if (picked is null || typed.IsError)
        {
            return typed;
        }

        var fits = own.Constant switch
        {
            // the integer of the `double` form is a `ulong` (T8), which the emitter's `uitofp` rounds to the nearest double, ties to even, as
            // C#'s conversion of a `ulong` does; C#'s conversion of a BigInteger cuts, 2^63 - 1 to 2^63 - 1024, where the program has 2^63
            IntegerConstant k when real => NanosecondsOf((double)(ulong)k.Value, scale) is not null,
            IntegerConstant k => Types.Fits(k.Value * scale, Types.Long),
            RealConstant r => NanosecondsOf(r.Value, scale) is not null,
            _ => true,
        };
        if (!fits)
        {
            // a `ulong` constant is refused for the double it rounds to: where the exact count fits, the text names the rounding and `long(...)`
            var rounded = real && own.Constant is IntegerConstant { Value: var exact } && Types.Fits(exact * scale, Types.Long) ? ", rounded to the nearest `double` first; `long(...)` keeps a count that fits a `long` exact" : "";
            Report(ErrorIds.ConstantOverflow, c.Arguments[0].Line, $"{form} of the constant does not fit {Types.A(result)}{rounded} (T6, T38)");
            return Typed.Error;
        }

        model.RecordCall(c, new CallInfo(CallKind.TimeFrom, null, null, count, NoMap, picked.Binding, 1, result) { TimeScale = scale });
        return typed;
    }

    /// <summary>
    /// T38: the nanoseconds of <paramref name="count"/> units of <paramref name="scale"/> nanoseconds each, the double's exact value rounded
    /// to the nearest nanosecond, ties to even, as Rust's <c>Duration::from_secs_f64</c> rounds; null for NaN, an infinity and a time that
    /// does not fit 64 bits. The emitter computes the same at run time (<c>Emitter.EmitTimeFrom</c>).
    /// </summary>
    internal static long? NanosecondsOf(double count, long scale)
    {
        if (!double.IsFinite(count))
        {
            return null;
        }

        var bits = BitConverter.DoubleToInt64Bits(count);
        var exponent = (int)((bits >> 52) & 0x7FF);
        var mantissa = bits & 0xFFFFFFFFFFFFFL;
        if (exponent == 0)
        {
            exponent = 1; // a subnormal: no hidden bit
        }
        else
        {
            mantissa |= 1L << 52;
        }

        var product = new BigInteger(mantissa) * scale; // the count is the mantissa times 2 to the power exponent - 1075
        var shift = exponent - 1075;
        BigInteger nanoseconds;
        if (shift >= 0)
        {
            nanoseconds = product << shift;
        }
        else
        {
            var whole = product >> -shift;
            var rest = product - (whole << -shift);
            var half = BigInteger.One << (-shift - 1);
            nanoseconds = rest > half || (rest == half && !whole.IsEven) ? whole + 1 : whole;
        }

        nanoseconds = bits < 0 ? -nanoseconds : nanoseconds;
        return Types.Fits(nanoseconds, Types.Long) ? (long)nanoseconds : null;
    }

    /// <summary>
    /// D18: <c>Plan.From(n)</c>, the value whose number is <c>n</c>, an <c>int</c>, or the case <c>Invalid</c>, an outcome (O1); on an enum that
    /// numbers none it is <c>enum-number</c> (D20).
    /// </summary>
    private Typed CheckEnumFrom(EnumSymbol symbol, CallExpression c)
    {
        var form = $"`{symbol.Name}.From`";
        if (RefusesTypeArguments(c, form))
        {
            return Typed.Error;
        }

        if (!symbol.Numbered && !symbol.Refused)
        {
            Report(ErrorIds.EnumNumber, c.Line, $"`{symbol.Name}` numbers none of its values, so no number gives one (D20)");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        var type = new EnumType(symbol);
        var result = new UnionType([type, new DataType(dataTypes["Invalid"], [])]);
        var candidate = new Candidate { Slots = [new Slot("number", Types.Int, false, false, false)], Result = result };
        var typed = Call([candidate], c, null, out var picked);
        if (picked is not null && !typed.IsError)
        {
            model.RecordCall(c, new CallInfo(CallKind.EnumFrom, null, null, type, NoMap, picked.Binding, 1, result));
        }

        return symbol.Refused ? Typed.Error : typed;
    }

    /// <summary>
    /// D19: <c>Access.From(n)</c>, the set whose number is <c>n</c>, an <c>int</c>, or the case <c>Invalid</c> where <c>n</c> has a bit
    /// that no name has, an outcome (O1); 0 has no such bit, so it gives the set that holds nothing.
    /// </summary>
    private Typed CheckFlagsFrom(FlagsSymbol symbol, CallExpression c)
    {
        if (RefusesTypeArguments(c, $"`{symbol.Name}.From`"))
        {
            return Typed.Error;
        }

        var type = new FlagsType(symbol);
        var result = new UnionType([type, new DataType(dataTypes["Invalid"], [])]);
        var candidate = new Candidate { Slots = [new Slot("number", Types.Int, false, false, false)], Result = result };
        var typed = Call([candidate], c, null, out var picked);
        if (picked is not null && !typed.IsError)
        {
            model.RecordCall(c, new CallInfo(CallKind.FlagsFrom, null, null, type, NoMap, picked.Binding, 1, result));
        }

        return symbol.Refused ? Typed.Error : typed;
    }

    /// <summary>D13, D17: <c>set.Has(flag)</c>, true when the set holds every name of <c>flag</c>, as C#'s <c>HasFlag</c>, whose parameter's name it takes.</summary>
    private Typed CheckFlagsHas(CallExpression c, FlagsType flags)
    {
        if (RefusesTypeArguments(c, "`Has`"))
        {
            return Typed.Error;
        }

        var candidate = new Candidate { Slots = [new Slot("flag", flags, false, false, false)], Result = Types.Bool, Form = $"bool Has({flags} flag)" };
        return Record(c, CallKind.FlagsHas, Call([candidate], c, null, out var picked), picked);
    }

    /// <summary> M9: <c>List&lt;T&gt;()</c> makes an empty list, and <c>List&lt;T&gt;(capacity)</c> one with room for that many items, as C#'s
    /// (section 4).
    /// </summary>
    private Typed CheckListConstruction(CallExpression c)
    {
        if (c.TypeArguments.Count != 1)
        {
            Report(c.TypeArguments.Count == 0 ? ErrorIds.CannotInfer : ErrorIds.Syntax, c.Line, "`List` takes one type argument (M9, T17; E4 for a second one)");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        var element = ResolveTypeArgument(c.TypeArguments[0], "`List`");
        if (Types.IsError(element))
        {
            CheckArgumentsLoosely(c);
            return Typed.Error; // a type it cannot find comes first, and nothing more (E1; §8)
        }

        var list = new ListType(element);
        if (!TakesCapacity(c, CallKind.ListNew, list))
        {
            return Typed.Error; // after the call's own error nothing more (E1)
        }

        RecordEmpty(c, [element], texts => new ListType(texts[0]));
        return new Typed(list);
    }

    /// <summary>
    /// M9: whether the arguments of <c>List&lt;T&gt;(…)</c> or <c>Map&lt;K, V&gt;(…)</c> are none, or the one <c>int</c> named <c>capacity</c>, as C#'s
    /// constructors name it; every other is an error of any call (D11).
    /// </summary>
    private bool TakesCapacity(CallExpression c, CallKind kind, KurzType type)
    {
        if (c.Arguments.Count == 0)
        {
            model.RecordCall(c, new CallInfo(kind, null, null, null, NoMap, [], 0, type));
            return true;
        }

        var candidate = new Candidate { Slots = [new Slot("capacity", Types.Int, false, false, false)], Result = type };
        return !Record(c, kind, Call([candidate], c, null, out var picked), picked).IsError;
    }

    /// <summary> M11: <c>[a, b, c]</c> is read as a call of one function <c>List&lt;T&gt; Of&lt;T&gt;(T a, T b, T c)</c>, so that its
    /// items are typed as a call's arguments are: where a list type stands, written or required, <c>T</c> is its item type and each
    /// item is read under it, a literal taking it (L17) and a lambda its parameters (F11); where none stands, the items infer
    /// <c>T</c> as T27 infers a type parameter, as Rust's <c>vec![1, 2]</c> is a <c>Vec&lt;i32&gt;</c>, and <c>[]</c> infers nothing
    /// (section 4).
    /// </summary>
    private Typed CheckListLiteral(ListLiteral l, KurzType? expected)
    {
        ListReadings++;
        var held = heldItems is { } h && ReferenceEquals(h.Of, l) ? h.Items : null;
        heldItems = null;
        var parameter = new TypeParameterSymbol("T", l.Line);
        var item = new TypeParameterType(parameter);
        var target = ListTarget(expected);
        var text = ListTarget(TakeText(l))?.Element; // T19, T33 (issue K1095)
        var candidate = new Candidate
        {
            Slots = l.Items.Select((_, i) => new Slot($"item {i + 1}", item, Mut: false, HasDefault: false, GenericPosition: true, text)).ToList(),
            TypeParameters = [parameter],
            Map = target is null ? [] : new() { [parameter] = target.Element },
            Result = new ListType(item),
            CannotInferText = l.Items.Count == 0
                ? "`[]` has no item type, and no list type stands where it does: `List<int> xs = []` (M11, T27)"
                : "the items have no one type, and no list type stands where the list does (M11, T27)",
        };
        var call = new CallExpression(l.Line, l, [], l.Items.Select(e => new Argument(e.Line, null, ArgumentWord.None, e)).ToList());
        var items = held ?? ReadArguments(call, [candidate]);
        var typed = PickAmong([candidate], call, items.ToList(), out _);
        readItems = (l, items); // after the items, each list literal among which leaves its own here
        return typed;
    }

    /// <summary>How many times the checker read a list literal, for a test to hold to the depth of a nest of them.</summary>
    internal int ListReadings { get; private set; }

    /// <summary>The list literal read last, with its items as arguments without a parameter (<see cref="ReadArguments"/>).</summary>
    private (ListLiteral Of, List<Pre> Items)? readItems;

    /// <summary>The list literal to read under a type, with its items as the reading for its own type found them (<see cref="UnderType"/>).</summary>
    private (ListLiteral Of, List<Pre> Items)? heldItems;

    /// <summary>
    /// L17, M11: an argument that is a literal or a list literal, read under the type of a parameter. A list literal was read for its own type
    /// before the pick, and what each of its items is without a parameter does not depend on the type that stands around the list, so that
    /// reading's items are taken: the calls in them, read once more under each parameter's type, would double the readings for every list
    /// literal inside another (issue K1107). An argument made in the pass of a field (T33) is read anew, since each reading declares the pass's
    /// name in a scope of its own.
    /// </summary>
    private Typed UnderType(Pre pre, KurzType type)
    {
        heldItems = pre.ListLiteral && !madeArguments.ContainsKey(pre.Argument.Value) ? ((ListLiteral)Unwrap(pre.Argument.Value), pre.Items) : null;
        var typed = CheckExpression(pre.Argument.Value, type);
        heldItems = null; // a type that is an error reads the items loosely and takes none
        return typed;
    }

    /// <summary>
    /// T40 (issue K1184): an argument whose values take the parameter's type, read again under it, where its own reading found no type or one that does
    /// not fit: from what held where it stands, and with what holds after the arguments left as it is, since both readings show and move the same.
    /// Where that reading found nothing wrong but that its values have no one type (<see cref="OfItsValues"/>), and each fits the parameter's by its own, it stands: the
    /// calls in them, read once more, would double the readings for every such argument inside another, as they would in a list literal
    /// (<see cref="UnderType"/>). A union may keep the cases of a call among them (O4), so that its values are read anew.
    /// </summary>
    private Typed UnderSides(Pre pre, KurzType type)
    {
        if ((Types.NonNull(type) ?? type) is not UnionType && OfItsValues(pre.Argument.Value, pre.Diagnostics) && ValuesFit(pre.Argument.Value, type))
        {
            Dropped(pre.Diagnostics);
            return new Typed(type);
        }

        var (known, moves) = (frame.Known, frame.Moves);
        (frame.Known, frame.Moves) = pre.Sides!.Value;
        Dropped(pre.Diagnostics);
        var typed = CheckExpression(pre.Argument.Value, type, keepCases: Types.KeepsCases(type));
        (frame.Known, frame.Moves) = (known, moves);
        return typed;
    }

    /// <summary>
    /// T40 (issue K1184): the type of the parameter that argument <paramref name="i"/> of the call stands for, where the call has one function and nothing
    /// the arguments give is part of that type; null where the pick or the inference has to come first (F13, T27), and for a parameter that takes a
    /// secret beside the plain value (H8), which the argument's own type decides.
    /// </summary>
    private static KurzType? ParameterOf(IReadOnlyList<Candidate> candidates, CallExpression c, int i)
    {
        if (candidates is not [var only] || only.BindingError is not null)
        {
            return null;
        }

        Bind(only, c.Arguments);
        if (only.BindingError is not null || only.Slots[only.Binding[i]] is not { TakesSecret: false } slot)
        {
            return null;
        }

        var type = Types.Substitute(slot.Type, only.Map);
        return Types.IsError(type) || Types.LateNullable(type) is not null || only.TypeParameters.Any(p => Types.Mentions(type, p)) ? null : type;
    }

    /// <summary>The list type a list literal takes where <paramref name="expected"/> stands: the type itself, or the one list case of a union, a nullable list's among them, as a number literal takes the one number case (L17, D9).</summary>
    private static ListType? ListTarget(KurzType? expected) => expected switch
    {
        ListType list => list,
        UnionType u => Types.ArmCases(u).Cases.OfType<ListType>().ToList() is [var one] ? one : null,
        _ => null,
    };

    /// <summary> M9: <c>Map&lt;K, V&gt;()</c>, a map without entries, and <c>Map&lt;K, V&gt;(capacity)</c>, one with room for that
    /// many, as C#'s <c>Dictionary</c> (section 4).
    /// </summary>
    private Typed CheckMapConstruction(CallExpression c)
    {
        if (c.TypeArguments.Count != 2)
        {
            Report(c.TypeArguments.Count == 0 ? ErrorIds.CannotInfer : ErrorIds.Syntax, c.Line, "`Map` takes two type arguments (M9, T17; E4 for another count)");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        var key = ResolveTypeArgument(c.TypeArguments[0], "`Map`");
        var value = ResolveTypeArgument(c.TypeArguments[1], "`Map`");
        if (Types.IsError(key) || Types.IsError(value) || RefusesWrittenKey(c.TypeArguments[0], c.Line))
        {
            CheckArgumentsLoosely(c);
            return Typed.Error; // a type it cannot find comes first, as for `List<T>()` above, and nothing more (E1)
        }

        if (c.Arguments.Count > 1)
        {
            TakesCapacity(c, CallKind.MapNew, new MapType(key, value));
            return Typed.Error; // after the call's own error nothing more (E1), a key no map takes among it
        }

        var map = MapOf(key, value, c.Line);
        if (Types.IsError(map))
        {
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        if (!TakesCapacity(c, CallKind.MapNew, map))
        {
            return Typed.Error;
        }

        RecordEmpty(c, [key, value], texts => new MapType(texts[0], texts[1]));
        return new Typed(map);
    }

    /// <summary> M9: the type of a map the checker reads. A key is a value of a type that compares by content (section 4): a string, an integer, a <c>double</c> or a
    /// <c>float</c>, a <c>char</c>, a <c>bool</c>, a time, an enum, a <c>data</c> value of such fields, a union of them, alone, in a field or as an item, by its case and
    /// its value (D3; section 4), and a list of such items; a <c>double</c> or a <c>float</c>, alone or in a field, compares as C#'s <c>double.Equals</c> does in a
    /// <c>Dictionary</c> (section 4), and so do the items of a list of them in a key (section 4). A key of a nullable type of such a type compares as <c>==</c> compares
    /// two nullable values, <c>null</c> equal to <c>null</c> alone (N10), a <c>double?</c> or a <c>float?</c> one's value as a <c>double</c> key's (section 4; for the
    /// other types an assumption there). A map, a function value, a file and a socket take no <c>==</c>, and nor does a <c>data</c> value that holds one of them, so they
    /// are no key (<c>type-mismatch</c>, T18; section 4); the rest are <c>not supported</c>: a <c>decimal</c>, a pointer and a type parameter. An instance of a class is
    /// a key by its equality and its hash (K4, K5); one whose <c>equal by</c> names a <c>mut</c> field is <c>mutable-key</c> as the key type itself (K12), and <c>not
    /// supported</c> in a key type that holds it, which section 14 of the record leaves open. A value is any type whose nullable type the checker reads (N1, N11), a
    /// union and a function type among them (section 4), and a nullable one, which <c>map[key]</c> reads as it is.
    /// </summary>
    private KurzType MapOf(KurzType key, KurzType value, int line)
    {
        if (RefusesMapKey(key, line))
        {
            return Types.Error;
        }

        unresolvedKeys?.Add((key, line));
        var read = Types.Read(value); // R3: what an entry gives of a `weak` value
        if (!CanBeNullable(read) && !(Types.NonNull(read) is { } inner && CanBeNullable(inner)))
        {
            NotSupported(line, $"a map with values of type `{value}` (M9, N1)");
            return Types.Error;
        }

        return new MapType(key, value);
    }

    /// <summary>
    /// The keys of the maps a declaration names before every class has its fields, its clause and the interfaces it names, each with its
    /// line; null once they are read. A key that reaches a class is judged again then (<see cref="JudgeUnresolvedKeys"/>).
    /// </summary>
    private List<(KurzType Key, int Line)>? unresolvedKeys = [];

    /// <summary>
    /// K12, M9: the keys of the maps in the fields of the file's types once every class is read, so that the order of two declarations
    /// decides nothing (issue K899); a key refused at its first reading is not among them.
    /// </summary>
    private void JudgeUnresolvedKeys()
    {
        var keys = unresolvedKeys ?? [];
        unresolvedKeys = null;
        foreach (var (key, line) in keys.Distinct())
        {
            RefusesMapKey(key, line);
        }
    }

    /// <summary>The copy whose text a type is resolved on, each name of a type parameter of its function that parameter (<see cref="RefusesWrittenKey"/>, <see cref="AsWritten"/>); null elsewhere.</summary>
    private Copy? onText;

    /// <summary> M9, T19, T33: in a copy of a function that reads its type, whether the key as the function's text writes it is or
    /// holds a type parameter whose limits do not name <c>Key</c>, reported at the line as on a text that is checked once, whatever
    /// the copy binds (assumed, as issue K605 has it for a call).
    /// </summary>
    private bool RefusesWrittenKey(TypeSyntax written, int line)
    {
        if (onText is not null || CurrentCopy() is not { } copy)
        {
            return false;
        }

        Push();
        onText = copy;
        var key = Resolve(written);
        onText = null;
        var refused = Types.IsError(key) || (copy.Original.TypeParameters.Any(t => t.Constant is null && Types.Mentions(key, t)) && RefusesMapKey(key, line));
        Pop(commit: refused);
        return refused;
    }

    /// <summary>
    /// M9, T19: what to write where a type parameter keys a map and its limits do not name <c>Key</c>; a type of the program of that name
    /// is what the limit would name, so it takes another first.
    /// </summary>
    private string WriteKey(string name) => DeclaresType(KeyLimit)
        ? $"`{KeyLimit}` names a type of the program here, so rename that one and write `{name}: {KeyLimit}` where `{name}` is declared"
        : $"write `{name}: {KeyLimit}` where it is declared";

    /// <summary>M9, K12: whether a type is no key of a map, reported at the line.</summary>
    private bool RefusesMapKey(KurzType key, int line)
    {
        if (key is TypeParameterType { Symbol: { Keys: false, LimitUnread: false, Slot: false } bare } && !textFieldTypes.ContainsValue(key))
        {
            Report(ErrorIds.TypeMismatch, line, $"`{bare.Name}` keys a map only where its limits name `{KeyLimit}`: {WriteKey(bare.Name)} (M9, T19)");
            return true;
        }

        if (key is ClassType { Symbol: var tag } && tag.EqualBy.FirstOrDefault(f => f.Mut) is { } changing)
        {
            Report(ErrorIds.MutableKey, line, $"`{key}` names the `mut` field `{changing.Name}` in its `equal by`, so a key's hash changes where the field is assigned: key the map by a copy of the field (K12)");
            return true;
        }

        if (key is TextBuilderType)
        {
            // X15: the one value made to change in place, refused as a key whose hash changes is
            Report(ErrorIds.MutableKey, line, "a `TextBuilder` is made to change in place, and a map holds its key by its hash: key the map by the text `ToString()` gives (K12, X15)");
            return true;
        }

        switch (KeyOf(key))
        {
            case (KeyFault.Mismatch, var why):
                Report(ErrorIds.TypeMismatch, line, $"a map's key is compared with `==`, which `{key}` does not take: {why} (M9, T18)");
                return true;
            case (KeyFault.Weak, var why):
                Report(ErrorIds.WeakKey, line, $"{why}, so a map would not find its entry again: key it by a value of the instance (R3, M9)");
                return true;
            case (KeyFault.Unbuilt, var why):
                NotSupported(line, $"a map with keys of type `{key}`: {why} (M9)");
                return true;
            default:
                return false;
        }
    }

    /// <summary>What keeps a type from being a key: <c>==</c> does not take it (T18), it is or reaches a <c>weak</c> reference through what <c>==</c> compares (R3), or the build reads no key of it.</summary>
    private enum KeyFault
    {
        Mismatch,
        Weak,
        Unbuilt,
    }

    /// <summary>M9, R3: why a value of the type is no key, null where it is one; of a type that holds both a part <c>==</c> does not take and a <c>weak</c> reference the former, wherever the two stand in it.</summary>
    private (KeyFault Fault, string Why)? KeyOf(KurzType type)
    {
        var weak = new List<WeakRefType>();
        return KeyOf(type, new(), [], weak) switch
        {
            (true, var why) => (KeyFault.Mismatch, why),
            _ when weak.Count > 0 => (KeyFault.Weak, $"`{type}` {(type is WeakRefType ? "is" : "holds")} a `weak` reference, which reads as `null` once its instance is gone"),
            (false, var why) => (KeyFault.Unbuilt, why),
            _ => null,
        };
    }

    /// <summary> M9: why a value of the type is no key of a map, null where it is one: <c>Mismatch</c> for a type that takes no <c>==</c>, else a key the checker does not read; a <c>weak</c> reference it meets it
    /// adds to <paramref name="weak"/> and passes. A union, <c>null</c> among its cases or not, is a key where each of its cases is one, and compares by its case and its value (D3; section 4). A field of a map or a
    /// function value is <c>type-mismatch</c> (section 4), and so is one of a file or a socket (section 4). <paramref name="seen"/> holds the data types on the way, each with its type arguments, whose fields are read
    /// at the first meeting (<see cref="MetData"/>); a named union entered already adds nothing, so one that holds itself through a list ends (D22).
    /// </summary>
    private (bool Mismatch, string Why)? KeyOf(KurzType type, MetData seen, HashSet<UnionSymbol> entered, List<WeakRefType> weak)
    {
        switch (type)
        {
            case ErrorType or EnumType or FlagsType: // D13: a set by the names it holds (section 4)
                return null;
            case ActorType: // U12: by the actor it names, its hash its actor's number's (section 6)
                return null;
            case WeakRefType reference:
                weak.Add(reference);
                return null;
            case TypeParameterType when textFieldTypes.ContainsValue(type):
                return null; // T34: the field's type on a function's text, which the walk alone reads (KeepFieldTypeOfText)
            case TypeParameterType { Symbol.Slot: true }:
                return (false, $"a type slot of a keyword takes no limit, and so not `{KeyLimit}` (J2, T19)");
            case TypeParameterType { Symbol.FieldOf: not null }:
                return (false, $"no limit says that `{type.Text}` can be a key (T33)");
            case TypeParameterType { Symbol: var p }:
                return p.Keys || p.LimitUnread ? null : (true, $"the limits of `{p.Name}` do not name `{KeyLimit}`: {WriteKey(p.Name)} (T19)");
            case PrimitiveType p when Types.IsInteger(p) || Types.IsTime(p) || Types.IsFloating(p) || p.Kind is Primitive.String or Primitive.Char or Primitive.Bool:
                return null;
            case PrimitiveType p:
                return (false, $"the hash of {Types.A(p)}, which reads 1.5 and 1.50 as one value, is not built");
            case MapType m:
                return (true, $"`==` between two `{m}` is `type-mismatch`");
            case FunctionType or HandleType or HasherType or CommandType or ChildProcessType or CFunctionType or VoidType:
                return (true, $"`==` takes no `{type}`");
            case TextBuilderType:
                return (false, "a `TextBuilder` is made to change in place, and a key type that holds one is not read (K12, X15)");
            case ClassType c when c.Symbol.EqualBy.Any(f => f.Mut):
                return (false, $"`{c}` names a `mut` field in its `equal by`, and whether `mutable-key` reaches a key type that holds it is open (K12, section 14)");
            case ClassType c:
                return ByFieldsThatCount(c, held => KeyOf(held, seen, entered, weak));
            case InterfaceType face:
                return ByImplementers(face, held => KeyOf(held, seen, entered, weak));
            case UnionType { Named: { } n } when !entered.Add(n):
                return null;
            case UnionType u:
                return u.Cases.Where(c => c is not NullType).Select(c => KeyOf(c, seen, entered, weak)).FirstOrDefault(w => w is not null); // N10: `null` equals `null` alone
            case ListType l:
                return KeyOf(l.Element, seen, entered, weak) is { } item ? item with { Why = $"its items: {item.Why}" } : null;
            case DataType when Types.SecretOf(type) is not null:
                return SecretEquality(type);
            case DataType d:
                {
                    if (seen.Holds(d))
                    {
                        return null; // its fields are read where the data type was met first
                    }

                    foreach (var field in d.Symbol.Fields)
                    {
                        if (KeyOf(SubstituteData(d, field.Type), seen, entered, weak) is { } why)
                        {
                            return why with { Why = $"its field `{field.Name}`: {why.Why}" };
                        }
                    }

                    foreach (var derived in dataTypes.Values.Where(x => x.Base == d.Symbol))
                    {
                        if (KeyOf(new DataType(derived, derived.TypeParameters.Select(t => (KurzType)new TypeParameterType(t)).ToList()), seen, entered, weak) is { } inherited)
                        {
                            return inherited with { Why = $"its derived type `{derived.Name}`: {inherited.Why}" };
                        }
                    }

                    return null;
                }

            default:
                return (false, $"{Types.A(type)} is no key the checker reads");
        }
    }

    /// <summary>
    /// The data types a walk over types has met, each with its type arguments. A generic one is met once for each of its instances, so that
    /// <c>Box&lt;int&gt;</c> does not stand for <c>Box&lt;Map&lt;int, int&gt;&gt;</c>, nor <c>Outer&lt;int&gt;</c> for the
    /// <c>Outer&lt;Map&lt;int, int&gt;&gt;?</c> that its field holds. The first instance whose type arguments nest deeper than the build
    /// reads counts as met, and every other of its type from then on: the fields of a type that names itself with ever larger type arguments
    /// lead to it, by more ways than can be walked where two fields do, and the build says <c>not supported</c> to each value of that type
    /// (T19, T34, <c>Layout.Growing</c>).
    /// </summary>
    private sealed class MetData
    {
        private readonly List<DataType> read = [];
        private readonly HashSet<DataSymbol> growing = new(ReferenceEqualityComparer.Instance);

        /// <summary>Whether the walk met the type already; else it is met from now on.</summary>
        public bool Holds(DataType d)
        {
            if (growing.Contains(d.Symbol) || read.Any(r => Types.Same(r, d)))
            {
                return true;
            }

            read.Add(d);
            return ClassSymbol.HoldsTooDeep(d) && growing.Add(d.Symbol);
        }
    }

    /// <summary> D3 with M9: why <c>==</c> does not take a <c>data</c> value whose field, at any depth, is of the type, null where it does:
    /// a field compares by the equality Kurz gives its type (D3), a union's by its case and its value (D9), a list's by its items (section
    /// 4), a <c>double</c> or a <c>float</c> item as C#'s <c>Equals</c> compares it (section 4). A map, a function value, a file or a socket
    /// there is <c>type-mismatch</c> (section 4, twice); a pointer and a type parameter are <c>not supported</c>. <paramref name="seen"/>
    /// holds the data types on the way, each with its type arguments (<see cref="MetData"/>), and <paramref name="entered"/> the named
    /// unions met, each of which adds nothing when met again, so that one that holds itself through a list ends (D22).
    /// </summary>
    private (bool Mismatch, string Why)? HeldEquality(KurzType type, MetData seen, HashSet<UnionSymbol> entered)
    {
        switch (type)
        {
            case ErrorType or EnumType or FlagsType or NullType or VoidType:
                return null;
            case PrimitiveType:
                return null;
            case MapType m:
                return (true, $"`==` between two `{m}` is `type-mismatch`");
            case FunctionType or CFunctionType or HandleType or HasherType or CommandType or ChildProcessType:
                return (true, $"`==` takes no `{type}`");
            case TextBuilderType:
                return null; // X15: by its text
            case WeakRefType:
                return null; // D3, R3: by the instance it reaches, `null` once that is gone (section 3)
            case ClassType c:
                return ByFieldsThatCount(c, held => HeldEquality(held, seen, entered));
            case InterfaceType face:
                return ByImplementers(face, held => HeldEquality(held, seen, entered));
            case ListType l:
                return HeldEquality(l.Element, seen, entered) is { } item ? item with { Why = $"its items: {item.Why}" } : null;
            case UnionType { Named: { } n } when !entered.Add(n):
                return null;
            case UnionType u:
                return u.Cases.Select(c => HeldEquality(c, seen, entered)).FirstOrDefault(w => w is not null);
            case DataType when Types.SecretOf(type) is not null:
                return SecretEquality(type);
            case DataType d:
                {
                    if (seen.Holds(d))
                    {
                        return null; // its fields are read where the data type was met first
                    }

                    foreach (var field in d.Symbol.Fields)
                    {
                        if (HeldEquality(SubstituteData(d, field.Type), seen, entered) is { } why)
                        {
                            return why with { Why = $"its field `{field.Name}`: {why.Why}" };
                        }
                    }

                    foreach (var derived in DerivedFrom(d.Symbol))
                    {
                        if (HeldEquality(derived, seen, entered) is { } inherited)
                        {
                            return inherited with { Why = $"its derived type `{derived}`: {inherited.Why}" };
                        }
                    }

                    return null;
                }

            default:
                return (false, $"`==` on {Types.A(type)} is not read");
        }
    }

    /// <summary> M9: why <c>==</c> does not take two lists of the type, null where it does: equal counts and equal items in order, each
    /// pair by <c>==</c>, as Rust's <c>Vec</c> compares (section 4). Items of a type <c>==</c> does not take are <c>type-mismatch</c>;
    /// a nullable item compares as <c>==</c> compares two nullable values, <c>null</c> equal to <c>null</c> alone (N10), a
    /// <c>double?</c> or a <c>float?</c> one's value by IEEE's <c>==</c> (section 4; for the other types an assumption there), and an
    /// item of a union by its case and its value, where each of its cases takes <c>==</c> (section 4). It is also why <c>==</c> does
    /// not take two values of a union.
    /// </summary>
    private (bool Mismatch, string Why)? ItemEquality(KurzType item) => ItemEquality(item, []);

    /// <summary>
    /// X9, X14: why <c>IndexOf</c> and <c>Contains</c> do not look an item of the type up, null where they do: as <see cref="ItemEquality(KurzType)"/>,
    /// but for a <c>weak</c> item, of which no rule says whether it is found by the instance or by what its read compares as (R3).
    /// </summary>
    private (bool Mismatch, string Why)? FoundEquality(KurzType item) =>
        item is WeakRefType ? (false, $"whether {Types.A(item)} is found by its instance or by what `==` compares of it is not said") : ItemEquality(item);
    /// <summary>The walk of <see cref="ItemEquality(KurzType)"/>: a named union entered already adds nothing, so one that holds itself through a list ends (D22).</summary>
    private (bool Mismatch, string Why)? ItemEquality(KurzType item, HashSet<UnionSymbol> entered)
    {
        switch (item)
        {
            case ErrorType or EnumType or FlagsType:
                return null;
            case PrimitiveType:
                return null;
            case ListType l:
                return ItemEquality(l.Element, entered) is { } inner ? inner with { Why = $"its items: {inner.Why}" } : null;
            case DataType:
                return HeldEquality(item, new(), []);
            case UnionType { Named: { } n } when !entered.Add(n):
                return null;
            case UnionType u:
                return u.Cases.Where(c => c is not NullType).Select(c => ItemEquality(c, entered)).FirstOrDefault(w => w is not null); // N10: `null` equals `null` alone
            case MapType m:
                return (true, $"`==` between two `{m}` is `type-mismatch`");
            case FunctionType or CFunctionType or HandleType or HasherType or CommandType or ChildProcessType or VoidType:
                return (true, $"`==` takes no `{item}`");
            case TextBuilderType:
                return null; // X15: by its text
            case ClassType or InterfaceType or WeakRefType:
                return HeldEquality(item, new(), []);
            default:
                return (false, $"`==` on {Types.A(item)} is not read");
        }
    }

    /// <summary>
    /// K13 with K6: why <c>==</c> or a key does not take a value of the interface, from each class that names it, whose instance the
    /// value can be, read by <paramref name="why"/> with the classes derived from it, as a base's derived classes are read *(assumed)*.
    /// An actor's reference compares and hashes by the actor's number, whatever its fields hold (U2, issue K1101).
    /// </summary>
    private (bool Mismatch, string Why)? ByImplementers(InterfaceType face, Func<KurzType, (bool Mismatch, string Why)?> why)
    {
        foreach (var x in classDeclared.Where(x => !x.IsActor && x.Interfaces.Contains(face.Symbol)))
        {
            if (why(new ClassType(x)) is { } refused)
            {
                return refused with { Why = $"its implementer `{x.Name}`: {refused.Why}" };
            }
        }

        return null;
    }

    /// <summary>
    /// K4, K5: why <c>==</c> or a key does not take an instance of the class, from the types of the fields that count, each read by
    /// <paramref name="why"/>: none for a class that compares by identity, those its <c>equal by</c> names, or every field of a class that
    /// compares by content; and from each class derived from it, whose instance a value of the class can be, as D3 reads a data
    /// type's derived types (K13 with D3, a reading <c>compiler/README.md</c> marks assumed). A class met again inside its own
    /// fields was read where the walk met it first.
    /// </summary>
    private (bool Mismatch, string Why)? ByFieldsThatCount(ClassType c, Func<KurzType, (bool Mismatch, string Why)?> why)
    {
        if (!classesCompared.Add(c.Symbol))
        {
            return null;
        }

        try
        {
            foreach (var field in c.Symbol.FieldsThatCount)
            {
                if (why(field.Type) is { } refused)
                {
                    return refused with { Why = $"its field `{field.Name}`: {refused.Why}" };
                }
            }

            foreach (var derived in classDeclared.Where(x => ReferenceEquals(x.Base, c.Symbol)))
            {
                if (why(new ClassType(derived)) is { } refused)
                {
                    return refused with { Why = $"its derived class `{derived.Name}`: {refused.Why}" };
                }
            }

            return null;
        }
        finally
        {
            classesCompared.Remove(c.Symbol);
        }
    }

    /// <summary>
    /// D2, D7, D11: a data value made by the type's name with the base's fields first; <paramref name="typeArguments"/>, where given,
    /// are a generic type's own, as the call <c>T.Make</c> became binds them (T33), and none is written.
    /// </summary>
    private Typed CheckConstruction(DataSymbol data, CallExpression c, KurzType? expected, IReadOnlyList<KurzType>? typeArguments = null)
    {
        if (!data.HasFields)
        {
            // D8 writes the value as the bare name: `Name()` is text no rule gives a meaning (E4); an argument is D11's error
            if (c.Arguments.Count != 0)
            {
                Report(ErrorIds.ArgumentMismatch, c.Line, $"`{data.Name}` has no fields and takes no argument: its value is the bare name (D8, D11)");
                CheckArgumentsLoosely(c);
            }
            else
            {
                Report(ErrorIds.Syntax, c.Line, $"the value of `{data.Name}` is the bare name, with no `()` (D8)");
            }

            return Typed.Error;
        }

        var slots = data.ConstructorFields.Select(f => new Slot(f.Name, f.Type, false, f.HasDefault, data.TypeParameters.Any(p => Types.Mentions(f.Type, p)))).ToList();
        var candidate = new Candidate { Slots = slots, TypeParameters = data.TypeParameters, Result = Types.Void, Of = data.Name }; // the result is built below from the type arguments
        if (c.TypeArguments.Count > 0)
        {
            if (c.TypeArguments.Count != data.TypeParameters.Count)
            {
                Report(ErrorIds.Syntax, c.Line, $"`{data.Name}` takes {data.TypeParameters.Count} type arguments (T19; E4 for another count)");
                CheckArgumentsLoosely(c);
                return Typed.Error;
            }

            var written = c.TypeArguments.Select(t => ResolveTypeArgument(t, $"`{data.Name}`")).ToList();
            if (WeakUnread(c.Line, "a type argument of a data type", [.. written]))
            {
                CheckArgumentsLoosely(c);
                return Typed.Error;
            }

            if (!written.Any(Types.IsError) && !HoldsFieldTypes(new DataType(data, written), c.Line)) // T33, D25: before its fields' types are read
            {
                CheckArgumentsLoosely(c);
                return Typed.Error;
            }

            candidate.Map = data.TypeParameters.Zip(written).ToDictionary(p => p.First, p => p.Second);
            candidate.WrittenTypeArguments = WrittenTypeArguments(c, data.TypeParameters, written); // T19, T33
        }

        if (typeArguments is not null)
        {
            candidate.Map = data.TypeParameters.Zip(typeArguments).ToDictionary(p => p.First, p => p.Second);
        }

        var typed = Call([candidate], c, expected);
        if (typed.IsError)
        {
            return typed;
        }

        var arguments = data.TypeParameters.Select(p => candidate.Map.TryGetValue(p, out var t) ? t : Types.Error).ToList();
        if (arguments.Any(Types.IsError))
        {
            return Typed.Error;
        }

        var made = new DataType(data, arguments);
        if (c.TypeArguments.Count == 0 && !HoldsFieldTypes(made, c.Line))
        {
            return Typed.Error; // T33, D25: the type arguments that the arguments gave
        }

        model.RecordCall(c, new CallInfo(CallKind.DataNew, null, data, null, candidate.Map, candidate.Binding, candidate.Slots.Count, made));
        RecordWritten(c, candidate, new DataType(data, [.. data.TypeParameters.Select(p => new TypeParameterType(p))]), NoMap); // T19, T33
        return new Typed(made);
    }

    /// <summary>M5, M9, T15, S2 to S8, X1, X3 to X6, X9: a call of a member: a list's <c>Add</c>, <c>Where</c>, <c>Clear</c>, <c>IndexOf</c>, <c>AddRange</c> and <c>Reverse</c>; a string's searches, trims, <c>Split</c>, <c>Replace</c> and change of ASCII case; <c>string.Join</c>; a function of <c>File</c> and <c>Directory</c>, and a file's methods; a data value's field of function type.</summary>
    private Typed CheckMethodCall(MemberAccess m, CallExpression c)
    {
        if (m.Conditional || InChain(m.Target))
        {
            // N5: after `send` (U6) or before `else` (O5), the call's whole result, where the chain did not stop
            return CheckChainCall(m, c, call =>
            {
                var whole = CallResult(call, null);
                model.RecordType(call, whole);
                return whole;
            });
        }

        if (CheckIntrinsicCall(m, c) is { } intrinsic)
        {
            return intrinsic; // R18
        }

        if (CheckAtomicFunction(m, c) is { } view)
        {
            return view; // R19: `AtomicLong.FromPtr(p)`
        }

        // K7: a field of the class named alone in its method is the field before a name every file sees, `Log.Add(note)` on a field
        // `Log` among them, as C#'s lookup of a simple name finds a member of the enclosing type first (§4), and so is a property
        // named `Log` (MemberBeforeName) unless its type is the type that the name means and has the function behind the `.`
        // (AsItsType)
        var type = AsItsType(m.Target, m.Member);
        if ((type ?? m.Target) is NameExpression n && (type is not null
            || (Lookup(n.Name).Variable is null && !(frame.Reserved?.Contains(n.Name) ?? false) && !LeftOutSlot(n.Name, out _) && !MemberBeforeName(n.Name))))
        {
            if (IsUnreadName(n.Name) || ProcessNameAsValue(n.Name, n.Line) || UnreadTypeMember(n.Name, m.Member, m.Line) || TypeParameterMember(n.Name, m.Member, m.Line))
            {
                CheckArgumentsLoosely(c);
                return Typed.Error;
            }

            if (dataTypes.TryGetValue(n.Name, out var data) && data.Field(m.Member) is null && (data.HasFields ? BodyDeclares(data, m.Member) : DeclaresStatic(data, m.Member)))
            {
                return CallStaticData(data, m, c); // D16, K7: `T.M(args)`; the name of a type without fields is its one value too (D8)
            }

            if (TimeFrom.TryGetValue((n.Name, m.Member), out var scale))
            {
                return CheckTimeFrom(c, n.Name == "duration" ? Types.Duration : Types.Timestamp, scale, $"`{n.Name}.{m.Member}`"); // T38
            }

            if (n.Name == "string" && m.Member == "FromRaw")
            {
                return CheckFromRaw(c, Types.String, Types.Byte, "string.FromRaw"); // R15
            }

            if (n.Name == "string" && m.Member == "Allocate")
            {
                return CheckStringAllocate(c); // R15
            }

            if (n.Name == "string" && m.Member is "FromUtf8" or "FromUtf8Lossy")
            {
                return CheckFromUtf8(c, m.Member == "FromUtf8Lossy"); // T15
            }

            if (n.Name == "Bytes" && m.Member == "FromRaw")
            {
                return CheckFromRaw(c, new ListType(Types.Byte), Types.Byte, "Bytes.FromRaw"); // R15, through the second name of `List<byte>` (M9)
            }

            if (n.Name == "Bytes" && m.Member == "Allocate")
            {
                return CheckListAllocate(c, new ListType(Types.Byte), "Bytes.Allocate"); // R15, as above
            }

            if (n.Name == "string" && m.Member == "Join")
            {
                return CheckStringJoin(c);
            }

            if (m.Member == "Parse" && Types.ByName.TryGetValue(n.Name, out var parsed) && (Types.IsNumber(parsed) || Types.IsTimestamp(parsed)))
            {
                return CheckParse(c, n.Name, parsed); // X7, T46
            }

            if (m.Member == "FromBits" && Types.ByName.TryGetValue(n.Name, out var ofBits) && BitsOf(ofBits) is { } bits)
            {
                return CheckFromBits(c, ofBits, bits); // T41
            }

            if (m.Member == "MultiplyHigh" && Types.ByName.TryGetValue(n.Name, out var multiplied) && (Types.Same(multiplied, Types.Long) || Types.Same(multiplied, Types.ULong)))
            {
                return CheckMultiplyHigh(c, multiplied); // T42
            }

            if (Types.ByName.TryGetValue(n.Name, out var calculated) && Types.IsNumber(calculated) && MathFunction.Forms(calculated, m.Member) is { Count: > 0 } forms)
            {
                return CheckMath(c, calculated, forms); // T43 to T45
            }

            if (m.Member is "FromLittleEndian" or "FromBigEndian" && Types.ByName.TryGetValue(n.Name, out var ofBytes) && WiderThanAByte.Contains(ofBytes))
            {
                return CheckFromEndian(c, m, ofBytes); // X17
            }

            if (n.Name is "File" or "Directory" or "TcpListener" or "TcpStream" or "TcpReader" or "TcpWriter")
            {
                return CheckFileFunction(n.Name, m, c); // S2, S6 to S9, S15
            }

            if (n.Name == "Path")
            {
                return CheckPathFunction(m, c); // S35
            }

            if (n.Name == "Environment")
            {
                return CheckEnvironmentFunction(m, c); // S13, S14
            }

            if (n.Name == "Stdin")
            {
                return CheckStdinFunction(m, c); // S22
            }

            if (n.Name is "Stdout" or "Stderr")
            {
                return CheckOutputFunction(n.Name, m, c); // S42
            }

            if (n.Name == "Command")
            {
                return CheckCommandFunction(m, c); // S17
            }

            if (n.Name == "Log")
            {
                return CheckLogFunction(m, c); // P1, P2
            }

            if (IsHashName(n.Name))
            {
                return CheckHashFunction(n.Name, m, c); // H1 to H4
            }

            if (n.Name == "Hint")
            {
                return CheckHintFunction(m, c); // F18
            }

            if (n.Name == "SameBuild")
            {
                return CheckSameBuildFunction(m, c); // H13
            }

            if (n.Name == "Secret")
            {
                return CheckSecretFunction(m, c); // H8
            }

            if (n.Name == "Regex" && IsStdRegex())
            {
                return CheckRegexFunction(m, c); // G3
            }

            if (enums.TryGetValue(n.Name, out var enumSymbol))
            {
                if (m.Member == "From")
                {
                    return CheckEnumFrom(enumSymbol, c); // D18
                }

                Report(ErrorIds.UnknownName, m.Line, $"`{n.Name}` has no function `{m.Member}`: an enum's one is `From` (D18, V10)");
                CheckArgumentsLoosely(c);
                return Typed.Error;
            }

            if (flagsTypes.TryGetValue(n.Name, out var flagsSymbol))
            {
                if (m.Member == "From")
                {
                    return CheckFlagsFrom(flagsSymbol, c); // D19
                }

                Report(ErrorIds.UnknownName, m.Line, $"`{n.Name}` has no function `{m.Member}`: a flags type's one is `From` (D19, V10)");
                CheckArgumentsLoosely(c);
                return Typed.Error;
            }

            if (classes.TryGetValue(n.Name, out var classSymbol))
            {
                return classSymbol.PerNode
                    ? CallByName(classSymbol, m, c, null) // U51: `Cache.Get(1)`, a message to the one actor of a `per node` type
                    : CallStatic(classSymbol, m, c, null); // K7: `T.M(args)`, as a method on an instance is read (CallMethod)
            }

            if ((data is not null && data.HasFields) || IsBuiltInName(n.Name) || functions.ContainsKey(n.Name))
            {
                Report(ErrorIds.UnknownName, m.Line, $"`{n.Name}` has no member `{m.Member}` (V10)");
                CheckArgumentsLoosely(c);
                return Typed.Error;
            }
        }

        ViewPlace(m.Target, may: true); // Z10: a parallel view stands before its member
        var target = CheckExpression(m.Target, null);
        ViewPlace(m.Target, may: false);
        if (target.IsError)
        {
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        if (target.Type is ParallelViewType parallelView)
        {
            return CheckViewMember(parallelView, m, c); // Z9
        }

        if (target.Type is TypeParameterType { Symbol: { } limited })
        {
            return CallThroughLimits(limited, m, c); // T19
        }

        if (ViewedLimit(m.Target, target.Type) is { } viewed)
        {
            return CallThroughLimits(viewed, m, c); // T19, T33: in a copy, through a parameter or a local of a type parameter with limits
        }

        if (Types.SecretOf(target.Type) is { } held)
        {
            return CheckSecretMethod(m, c, (DataType)target.Type, held); // H8
        }

        if (target.Type is VectorType vector)
        {
            return CheckVectorMethod(vector, m, c); // R18
        }

        if (target.Type is AtomicType atomic)
        {
            return CheckAtomicMethod(atomic, m, c); // R19
        }

        if (target.Type is ClassType classType)
        {
            return CallMethod(classType, m, c, null); // K7
        }

        if (target.Type is ActorType actor)
        {
            return CallActor(actor, m, c, null); // U4, U6
        }

        if (target.Type is DataType dataType && (dataType.Symbol.Field(m.Member) is null || MethodOverPrivateField(dataType.Symbol, m.Member)) && BodyDeclares(dataType.Symbol, m.Member))
        {
            return CallDataMethod(dataType, m, c, null); // D16
        }

        if (target.Type is UnionType { Named: { } namedUnion } && UnionDeclares(namedUnion, m.Member))
        {
            return CallUnionMethod(namedUnion, m, c, null); // D24
        }

        if (target.Type is InterfaceType face)
        {
            return CallInterfaceMethod(face, m, c); // K6, K7
        }

        if (target.Type is PrimitiveType { Kind: Primitive.String } && m.Member is "Contains" or "StartsWith" or "EndsWith" or "IndexOf")
        {
            return CheckStringSearch(c, m);
        }

        if (target.Type is FlagsType flags && m.Member == "Has")
        {
            return CheckFlagsHas(c, flags); // D13, D17
        }

        if (target.Type is PrimitiveType { Kind: Primitive.String } && m.Member is "Trim" or "TrimStart" or "TrimEnd" or "TrimAscii" or "TrimStartAscii" or "TrimEndAscii" or "Split" or "Replace" or "ToLower" or "ToUpper" or "ToLowerAscii" or "ToUpperAscii" or "Substring")
        {
            return CheckStringMember(c, m);
        }

        if (target.Type is ListType list)
        {
            if (QueryInstead(c, m, list) is { } query)
            {
                return query; // V10, Q1
            }

            switch (m.Member)
            {
                case "IndexOf":
                    {
                        // X9: an item or a run of items, two forms, so that a literal argument keeps its own type (F14) and `[]`,
                        // which only one list type standing where it does would type, is its own `cannot-infer` (M11, E1); the
                        // parameters take C#'s names, as `Add`'s does
                        if (RefusesTypeArguments(c, "`IndexOf`"))
                        {
                            return Typed.Error;
                        }

                        if (FoundEquality(list.Element) is { } refused)
                        {
                            // an item is equal as `==` finds two items of a list equal (M9), so a type `==` does not take finds none
                            if (refused.Mismatch)
                            {
                                Report(ErrorIds.TypeMismatch, c.Line, $"`IndexOf` compares the items of {Types.A(list)} by `==`: {refused.Why} (X9, M9)");
                            }
                            else
                            {
                                NotSupported(c.Line, $"`IndexOf` on {Types.A(list)}: {refused.Why} (X9, M9)");
                            }

                            CheckArgumentsLoosely(c);
                            return Typed.Error;
                        }

                        var position = Types.Nullable(Types.Int);
                        var item = new Candidate { Slots = [new Slot("item", list.Element, false, false, false)], Result = position, Form = $"int? IndexOf({list.Element} item)" };
                        var run = new Candidate { Slots = [new Slot("value", list, false, false, false)], Result = position, Form = $"int? IndexOf({list} value)" };
                        var typed = Call([item, run], c, null, out var picked);
                        return Record(c, ReferenceEquals(picked, run) ? CallKind.ListIndexOfRun : CallKind.ListIndexOf, typed, picked);
                    }

                case "Contains":
                    {
                        // X14: whether an item is in the list, C#'s `List<T>.Contains(T item)`, by the `==` `IndexOf` compares by (X9)
                        if (RefusesTypeArguments(c, "`Contains`"))
                        {
                            return Typed.Error;
                        }

                        if (FoundEquality(list.Element) is { } refused)
                        {
                            if (refused.Mismatch)
                            {
                                Report(ErrorIds.TypeMismatch, c.Line, $"`Contains` compares the items of {Types.A(list)} by `==`: {refused.Why} (X14, X9, M9)");
                            }
                            else
                            {
                                NotSupported(c.Line, $"`Contains` on {Types.A(list)}: {refused.Why} (X14, X9, M9)");
                            }

                            CheckArgumentsLoosely(c);
                            return Typed.Error;
                        }

                        var item = new Candidate { Slots = [new Slot("item", list.Element, false, false, false)], Result = Types.Bool, Form = $"bool Contains({list.Element} item)" };
                        return Record(c, CallKind.ListContains, Call([item], c, null, out var picked), picked);
                    }

                case "AddRange":
                    {
                        if (RefusesTypeArguments(c, "`AddRange`"))
                        {
                            return Typed.Error;
                        }

                        var text = ItemText(c, list.Element) is { } own ? new ListType(own) : null; // T19, T33 (issue K1095)
                        var candidate = new Candidate { Slots = [new Slot("collection", list, false, false, false, text)], Result = Types.Void };
                        var result = Record(c, CallKind.ListAddRange, Call([candidate], c, null, out var picked), picked);
                        if (!result.IsError)
                        {
                            MutReceiver(c, m.Target, c.Line, "`AddRange` changes the list it is called on"); // after the call's own error nothing more (E1)
                        }

                        return result;
                    }

                case "AddLittleEndian" or "AddBigEndian" when Types.Same(list.Element, Types.Byte):
                    return CheckAddEndian(c, m); // X17

                case "Insert":
                    {
                        // X11: C#'s names, `index` and `item`; the item stored before the list changes, as `Add` stores it (M7)
                        if (RefusesTypeArguments(c, "`Insert`"))
                        {
                            return Typed.Error;
                        }

                        var candidate = new Candidate { Slots = [new Slot("index", Types.Int, false, false, false), new Slot("item", list.Element, false, false, false, ItemText(c, list.Element))], Result = Types.Void };
                        var result = Record(c, CallKind.ListInsert, Call([candidate], c, null, out var picked), picked);
                        if (!result.IsError)
                        {
                            MutReceiver(c, m.Target, c.Line, "`Insert` changes the list it is called on"); // after the call's own error nothing more (E1)
                        }

                        return result;
                    }

                case "RemoveAt":
                    {
                        // X11: the item taken out, as Rust's `Vec::remove` gives it and the map's `Remove` gives its value (section 12)
                        if (RefusesTypeArguments(c, "`RemoveAt`"))
                        {
                            return Typed.Error;
                        }

                        var candidate = new Candidate { Slots = [new Slot("index", Types.Int, false, false, false)], Result = list.Element };
                        var result = Record(c, CallKind.ListRemoveAt, Call([candidate], c, null, out var picked), picked);
                        if (!result.IsError)
                        {
                            MutReceiver(c, m.Target, c.Line, "`RemoveAt` changes the list it is called on"); // after the call's own error nothing more (E1)
                        }

                        return result;
                    }

                case "Reverse":
                    {
                        if (RefusesTypeArguments(c, "`Reverse`"))
                        {
                            return Typed.Error;
                        }

                        var candidate = new Candidate { Slots = [], Result = Types.Void };
                        var result = Record(c, CallKind.ListReverse, Call([candidate], c, null, out var picked), picked);
                        if (!result.IsError)
                        {
                            MutReceiver(c, m.Target, c.Line, "`Reverse` changes the list it is called on"); // after the call's own error nothing more (E1)
                        }

                        return result;
                    }

                case "Sort" or "SortUnstable":
                    {
                        if (RefusesTypeArguments(c, $"`{m.Member}`"))
                        {
                            return Typed.Error;
                        }

                        var candidate = new Candidate { Slots = [], Result = Types.Void };
                        var result = Record(c, m.Member == "Sort" ? CallKind.ListSort : CallKind.ListSortUnstable, Call([candidate], c, null, out var picked), picked);
                        if (!result.IsError && Orders(list.Element, c.Line, $"`{m.Member}` orders the items of {Types.A(list)}"))
                        {
                            MutReceiver(c, m.Target, c.Line, $"`{m.Member}` changes the list it is called on"); // after the call's own error nothing more (E1)
                        }

                        return result;
                    }

                case "SortBy":
                    {
                        if (RefusesTypeArguments(c, "`SortBy`"))
                        {
                            return Typed.Error;
                        }

                        // X8: the key is what a function of an item gives, as C#'s `OrderBy` infers its `TKey` from its `keySelector`: a
                        // lambda takes the item type for a parameter it does not type (F11) and its result from its body, which T27's
                        // inference, from the arguments alone, does not reach; any other argument is a function value of one item. A
                        // form of the call that fits none is `argument-mismatch`, and a key of another type `type-mismatch` (section 12)
                        if (c.Arguments.Count != 1 || (c.Arguments[0].Name is { } named && named != "keySelector")
                            || (Unwrap(c.Arguments[0].Value) is LambdaExpression { Parameters.Count: not 1 }))
                        {
                            Report(ErrorIds.ArgumentMismatch, c.Line, $"`SortBy` takes one argument, `keySelector`, a function of one item, {Types.A(list.Element)} (X8, D11, F11)");
                            CheckArgumentsLoosely(c);
                            return Typed.Error;
                        }

                        var argument = c.Arguments[0].Value;
                        var key = CheckItemFunction(c, list.Element);
                        if (key.IsError)
                        {
                            return Typed.Error;
                        }

                        if (key.Type is not FunctionType f || f.Parameters.Count != 1 || !Types.Same(f.Parameters[0], list.Element) || Types.IsVoid(f.Result))
                        {
                            Report(ErrorIds.TypeMismatch, argument.Line, $"`SortBy` takes a function of {Types.A(list.Element)} that gives a key, where {Types.A(key.Type)} stands (X8, F11)");
                            return Typed.Error;
                        }

                        if (!Orders(f.Result, c.Line, $"`SortBy` orders the items of {Types.A(list)} by a key of {Types.A(f.Result)}"))
                        {
                            return Typed.Error;
                        }

                        var keySelector = new Candidate { Slots = [new Slot("keySelector", f, false, false, false)], Binding = [0], Result = Types.Void };
                        Record(c, CallKind.ListSortBy, new Typed(Types.Void), keySelector);
                        MutReceiver(c, m.Target, c.Line, "`SortBy` changes the list it is called on");
                        return new Typed(Types.Void);
                    }

                case "Add":
                    {
                        if (RefusesTypeArguments(c, "`Add`"))
                        {
                            return Typed.Error;
                        }

                        var candidate = new Candidate { Slots = [new Slot("item", list.Element, false, false, false, ItemText(c, list.Element))], Result = Types.Void };
                        var result = Record(c, CallKind.ListAdd, Call([candidate], c, null, out var picked), picked);
                        if (!result.IsError)
                        {
                            MutReceiver(c, m.Target, c.Line, "`Add` changes the list it is called on"); // after the call's own error nothing more (E1)
                        }

                        return result;
                    }

                case "Parallel":
                    return CheckParallelView(list, c); // Z9

                case "Clear":
                    {
                        if (RefusesTypeArguments(c, "`Clear`"))
                        {
                            return Typed.Error;
                        }

                        var candidate = new Candidate { Slots = [], Result = Types.Void };
                        var result = Record(c, CallKind.ListClear, Call([candidate], c, null, out var picked), picked);
                        if (!result.IsError)
                        {
                            MutReceiver(c, m.Target, c.Line, "`Clear` changes the list it is called on"); // after the call's own error nothing more (E1)
                        }

                        return result;
                    }

                default:
                    break;
            }
        }

        if (target.Type is MapType map && m.Member is "ContainsKey" or "Remove" or "Clear")
        {
            return CheckMapMethod(c, m, map);
        }

        if (target.Type is HandleType handle && !(handle.Kind == Handle.TcpListener && m.Member == "Port"))
        {
            return CheckFileMethod(handle, m, c); // S3 to S5, S9
        }

        if (target.Type is HasherType hasher)
        {
            return CheckHasherMethod(hasher, m, c); // H3
        }

        if (target.Type is TextBuilderType)
        {
            return CheckTextBuilderMethod(m, c); // X15
        }

        if (target.Type is CommandType)
        {
            return CheckCommandMethod(m, c); // S17 to S21
        }

        if (target.Type is ChildProcessType)
        {
            return CheckChildMethod(m, c); // S19
        }

        var member = Narrowed(m, MemberOf(target.Type, m.Member, m.Line)); // N3: a nullable C function known not null (R17)
        if (member.IsError)
        {
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        model.RecordType(m, member); // the callee is the field's value (F11)
        return CallValue(member.Type, c);
    }

    /// <summary>
    /// X1: a string's <c>Contains</c>, <c>StartsWith</c> and <c>EndsWith</c>, each a <c>bool</c>, and <c>IndexOf</c>, an <c>int?</c>, of a
    /// <c>string</c> or of a <c>char</c>: two forms, so that a literal argument keeps its own type (F14) and an argument that fits
    /// neither is <c>argument-mismatch</c> with a line for each form (F13). The parameter takes C#'s name.
    /// </summary>
    private Typed CheckStringSearch(CallExpression c, MemberAccess m)
    {
        if (RefusesTypeArguments(c, $"`{m.Member}`"))
        {
            return Typed.Error;
        }

        KurzType result = m.Member == "IndexOf" ? Types.Nullable(Types.Int) : Types.Bool;
        var text = new Candidate { Slots = [new Slot("value", Types.String, false, false, false)], Result = result, Form = $"{result} {m.Member}(string value)" };
        var single = new Candidate { Slots = [new Slot("value", Types.Char, false, false, false)], Result = result, Form = $"{result} {m.Member}(char value)" };
        return Record(c, CallKind.StringSearch, Call([text, single], c, null, out var picked), picked);
    }

    /// <summary> X3 to X5: a string's trims, a <c>string</c> each (X4): <c>Trim</c>, <c>TrimStart</c> and <c>TrimEnd</c>, each with no argument or with a <c>char
    /// trimChar</c>, two forms, and the ASCII forms; <c>Split</c>, a <c>List&lt;string&gt;</c>, of a <c>string</c> or of a <c>char</c>, and <c>Replace</c>, a
    /// <c>string</c>, of two strings, of a <c>char</c> by a string or of a <c>char</c> by a <c>char</c>, three forms (X5); <c>ToLower()</c>, <c>ToUpper()</c>,
    /// <c>ToLowerAscii()</c> and <c>ToUpperAscii()</c> (X3); and <c>Substring(startIndex, length)</c>, a <c>string</c> of two <c>int</c>s, the form the record names (X2).
    /// A member of two forms or three takes a literal argument at its own type (F14) and gives a call that fits none of them <c>argument-mismatch</c> with a line for each
    /// form (F13), as X1's searches do; the parameters take C#'s names (section 12).
    /// </summary>
    private Typed CheckStringMember(CallExpression c, MemberAccess m)
    {
        if (RefusesTypeArguments(c, $"`{m.Member}`"))
        {
            return Typed.Error;
        }

        static Slot Of(string name, KurzType type) => new(name, type, false, false, false);
        var pieces = new ListType(Types.String);
        var (kind, candidates) = m.Member switch
        {
            "Trim" or "TrimStart" or "TrimEnd" => (CallKind.StringTrim, new List<Candidate>
            {
                new() { Slots = [], Result = Types.String, Form = $"string {m.Member}()" },
                new() { Slots = [Of("trimChar", Types.Char)], Result = Types.String, Form = $"string {m.Member}(char trimChar)" },
            }),
            "Split" => (CallKind.StringSplit, new List<Candidate>
            {
                new() { Slots = [Of("separator", Types.String)], Result = pieces, Form = "List<string> Split(string separator)" },
                new() { Slots = [Of("separator", Types.Char)], Result = pieces, Form = "List<string> Split(char separator)" },
            }),
            "Replace" => (CallKind.StringReplace, new List<Candidate>
            {
                new() { Slots = [Of("oldValue", Types.String), Of("newValue", Types.String)], Result = Types.String, Form = "string Replace(string oldValue, string newValue)" },
                new() { Slots = [Of("oldChar", Types.Char), Of("newValue", Types.String)], Result = Types.String, Form = "string Replace(char oldChar, string newValue)" },
                new() { Slots = [Of("oldChar", Types.Char), Of("newChar", Types.Char)], Result = Types.String, Form = "string Replace(char oldChar, char newChar)" },
            }),
            "ToLower" or "ToUpper" or "ToLowerAscii" or "ToUpperAscii" => (CallKind.StringCase, new List<Candidate> { new() { Slots = [], Result = Types.String } }),
            "Substring" => (CallKind.StringSubstring, new List<Candidate> { new() { Slots = [Of("startIndex", Types.Int), Of("length", Types.Int)], Result = Types.String } }),
            _ => (CallKind.StringTrim, new List<Candidate> { new() { Slots = [], Result = Types.String } }),
        };
        return Record(c, kind, Call(candidates, c, null, out var picked), picked);
    }

    /// <summary> X6: <c>string.Join(separator, values)</c>, a <c>string</c>, of a list of any item type, with a <c>string</c> or a
    /// <c>char</c> separator: <c>Join&lt;T&gt;(string separator, List&lt;T&gt; values)</c> and <c>Join&lt;T&gt;(char separator, List&lt;T&gt;
    /// values)</c>, two forms, picked as F13 picks one; an item type that has no text, the text <c>print</c> writes (A4, A7), is
    /// <c>no-text</c>, and one whose text is a <c>Text()</c> without <c>pub</c> is <c>not-visible</c>, as <c>print</c> of it is (A9, A15).
    /// The parameters take C#'s names.
    /// </summary>
    private Typed CheckStringJoin(CallExpression c)
    {
        if (RefusesTypeArguments(c, "`string.Join`"))
        {
            return Typed.Error;
        }

        Candidate Form(KurzType separator)
        {
            var parameter = new TypeParameterSymbol("T", c.Line);
            return new Candidate
            {
                Slots = [new Slot("separator", separator, false, false, false), new Slot("values", new ListType(new TypeParameterType(parameter)), false, false, true)],
                TypeParameters = [parameter],
                Result = Types.String,
                Form = $"string Join<T>({separator} separator, List<T> values)",
            };
        }

        var typed = Call([Form(Types.String), Form(Types.Char)], c, null, out var picked);
        if (typed.IsError || picked is null)
        {
            return typed;
        }

        if (!JoinsItems(Types.Substitute(new TypeParameterType(picked.TypeParameters[0]), picked.Map), c.Line, "`string.Join`"))
        {
            return Typed.Error;
        }

        return Record(c, CallKind.StringJoin, typed, picked);
    }

    /// <summary>
    /// X6: whether the items of the list that <c>string.Join</c>, or a builder's <c>AppendJoin</c> as it (X15), joins have a text to write:
    /// an item type that has no text, the text <c>print</c> writes (A4, A7), is <c>no-text</c>, and one whose text is a <c>Text()</c>
    /// without <c>pub</c> is <c>not-visible</c>, as <c>print</c> of it is (A9, A15), each at <paramref name="line"/>, naming
    /// <paramref name="callee"/>.
    /// </summary>
    private bool JoinsItems(KurzType item, int line, string callee)
    {
        if (RefusesSecretText(item, line))
        {
            return false;
        }

        if (!HasText(item))
        {
            Report(ErrorIds.NoText, line, $"{Types.A(item)} has no text for {callee} to write{WithoutText(item)} (X6, A4, A7, A10)");
            return false;
        }

        if (PrivateText(item, line, join: callee))
        {
            return false;
        }

        if (HoldsRaw(item, []))
        {
            NotSupported(line, "the text of a raw pointer or of a C function value, which no rule gives (A4, R10, R17)");
            return false;
        }

        return true;
    }

    /// <summary> F18: <c>Hint.BlackBox(value)</c>, the value itself, of any type, <c>T BlackBox&lt;T&gt;(T value)</c>, which the optimiser
    /// cannot see through, as Rust's <c>std::hint::black_box</c> in Kurz's casing (section 12); any other member of <c>Hint</c> is no name
    /// (V10). It takes no type arguments, as <c>string.Join</c> takes none (assumed).
    /// </summary>
    private Typed CheckHintFunction(MemberAccess m, CallExpression c)
    {
        if (m.Member != "BlackBox")
        {
            Report(ErrorIds.UnknownName, m.Line, $"`Hint` has no function `{m.Member}` (F18, V10)");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        if (RefusesTypeArguments(c, "`Hint.BlackBox`"))
        {
            return Typed.Error;
        }

        var parameter = new TypeParameterSymbol("T", c.Line);
        var value = new TypeParameterType(parameter);
        var candidate = new Candidate
        {
            Slots = [new Slot("value", value, false, false, true)],
            TypeParameters = [parameter],
            Result = value,
            Form = "T BlackBox<T>(T value)",
        };
        return Record(c, CallKind.BlackBox, Call([candidate], c, null, out var picked), picked);
    }

    /// <summary> M9: a map's members beside <c>Count</c>, with C#'s names and Rust's <c>Remove</c> (section 4):
    /// <c>ContainsKey(key)</c>, a <c>bool</c>; <c>mut Remove(key)</c>, the value of the key's entry, moved out of the map, or
    /// <c>null</c>, of the type <c>map[key]</c> has; and <c>mut Clear()</c>.
    /// </summary>
    private Typed CheckMapMethod(CallExpression c, MemberAccess m, MapType map)
    {
        if (RefusesTypeArguments(c, $"`{m.Member}`"))
        {
            return Typed.Error;
        }

        var (kind, slots, result) = m.Member switch
        {
            "ContainsKey" => (CallKind.MapContainsKey, (List<Slot>)[new Slot("key", map.Key, false, false, false)], (KurzType)Types.Bool),
            "Remove" => (CallKind.MapRemove, [new Slot("key", map.Key, false, false, false)], map.Entry),
            _ => (CallKind.MapClear, [], Types.Void),
        };
        var candidate = new Candidate { Slots = slots, Result = result };
        var typed = Record(c, kind, Call([candidate], c, null, out var picked), picked);
        if (!typed.IsError && kind != CallKind.MapContainsKey)
        {
            MutReceiver(c, m.Target, c.Line, $"`{m.Member}` changes the map it is called on"); // after the call's own error nothing more (E1)
        }

        return typed;
    }

    /// <summary> X8: whether a sort orders values of <paramref name="type"/>, the items of a list or the keys of <c>SortBy</c>: a type <c>&lt;</c> orders, a
    /// number, a <c>char</c>, a <c>string</c>, a time, a <c>Uuid</c> and an enum that numbers its values (T18, T32, H12, D18), and one of them that may be
    /// <c>null</c>, which sorts before every value (section 12); an enum that numbers none is <c>enum-number</c>, as <c>&lt;</c> on it is (D20), and any
    /// other type <c>type-mismatch</c> (T18). Reports the error and gives false where the type is not ordered.
    /// </summary>
    private bool Orders(KurzType type, int line, string what)
    {
        var value = Types.NonNull(type) ?? type;
        if (Types.IsError(value) || (value is EnumType { Symbol.Refused: true }))
        {
            return false; // its own error stands (E1)
        }

        if (value is EnumType e && !e.Symbol.Numbered)
        {
            Report(ErrorIds.EnumNumber, line, $"{what} by their numbers, and `{e}` numbers none of its values (X8, D20)");
            return false;
        }

        if (OrderedByLess(value))
        {
            return true;
        }

        Report(ErrorIds.TypeMismatch, line, $"{what} by `<`, which does not order {Types.A(value)} (X8, T18)");
        return false;
    }

    /// <summary>T18, T32, H12, D18: whether <c>&lt;</c> orders two values of a type that is not nullable, each enum among them: the caller refuses one that numbers none (D20).</summary>
    private static bool OrderedByLess(KurzType type) =>
        Types.IsNumber(type) || Types.IsTime(type) || Types.IsUuid(type) || type is EnumType or PrimitiveType { Kind: Primitive.Char or Primitive.String };

    /// <summary>
    /// M5: the receiver of a <c>mut</c> method is a <c>mut</c> variable or a path of data fields from one; in a lambda, such a variable
    /// is not changed (F11). A path through an item of a list is <see cref="ChangesPlace"/>'s (M9). The call changes what it takes as <c>mut</c> (M7). After
    /// <c>?.</c> it is the place the chain names (<see cref="ChainReceiver"/>, N5); a path a call can change, known not null where it was
    /// read and left nullable by a call in the arguments, is N2's (<see cref="NarrowingEnded"/>, N9), the path itself or a nullable
    /// variable or field on the way to it, the first one from its root (issue K630).
    /// </summary>
    private void MutReceiver(CallExpression call, Expression receiver, int line, string what)
    {
        model.RecordChange(call); // U69
        if (Unwrap(receiver) is ChainValue chain)
        {
            ChainReceiver(call, chain, line, what); // N5
            return;
        }

        MutPlace(call, receiver, line, what);
        // N9, issue K1282: a `mut` argument, or one in the arguments, that took a variable on the way ended what was known of it, but where the
        // receiver is held as a value that is not copied, or as an item of a list, whose change is `changed-while-held` (M7)
        var held = HeldBy(receiver);
        var place = model.HasType(receiver) && (held.Count == 0 || (Copied(model.TypeOf(receiver).Type) && !held.Any(h => h.Item)));
        if (StepEnded(receiver, line, place, call))
        {
            return; // N9: a nullable step on the way, read known not null, which a call in the arguments left nullable
        }

        if (!NarrowingEnded(receiver, declared => $"`{((MemberAccess)call.Callee).Member}` is read from {Types.A(declared)}", line, place: place, own: call) // N9
            && PathOf(receiver) is { } path)
        {
            EndNarrowing(path, through: true); // N7: the method can assign every field of the value
        }
    }

    /// <summary> M5: the receiver of a <c>mut</c> method as <see cref="MutReceiver"/> reads it, a place its path reaches. A path through a
    /// nullable variable or field, read where the checker knew it not null (N3) or after <c>?.</c> (N5, <see cref="ChainReceiver"/>), reaches
    /// the place in the case other than <c>null</c>, as Rust's <c>if let Some(c) = &amp;mut cfg { c.items.push(2) }</c> and
    /// <c>cfg.as_mut().map(|c| c.items.push(3))</c> reach it (section 4: the build of both forms, and the place,
    /// assumed); a step the checker did not know not null was reported where the path was read (N2).
    /// </summary>
    private void MutPlace(CallExpression call, Expression receiver, int line, string what)
    {
        if (StaticStart(receiver) is { } shared)
        {
            if (!shared.Refused)
            {
                Report(ErrorIds.MutRequired, line, $"{what}, and `{shared.Name}` is a `static` field, which holds one immutable value for the program (M5, K18)");
            }

            return;
        }

        var members = new List<MemberAccess>();
        var root = Unwrap(receiver);
        while (root is MemberAccess m)
        {
            members.Insert(0, m);
            root = Unwrap(m.Target);
        }

        // J7: the template's call changes the use's variable through a name slot it reads; a field that a method of a data type names alone stands
        // in its body as `this.Items` (OnThis), so the name the use gave is the first member there (issue K1010)
        var ofThis = root is NameExpression { Name: "this" } && members.Count > 0;
        if (root is NameExpression slot && ChangedThroughSlot(ofThis ? new NameExpression(members[0].Line, members[0].Member) : slot, call, what, ofThis))
        {
            return;
        }

        if (PlaceType(receiver) is not null && StandsInValue(receiver))
        {
            ChangesPlace(receiver, call, line, what); // M5, M9: an item of a list, or a value a field of an instance holds
            return;
        }

        if (root is IndexExpression)
        {
            ItemOfNoPlace(receiver, line, what);
            return;
        }

        if (MutReceiverThroughInstance(receiver, members, line, what, narrowed: true))
        {
            return; // K2, M5: a `mut` field of an instance
        }

        if (root is not NameExpression name)
        {
            Report(ErrorIds.MutRequired, line, $"{what}, and only a value reachable through a `mut` variable changes (M5)");
            return;
        }

        var (variable, captured) = Lookup(name.Name);
        if (variable is null && ImplicitProperty(name.Name))
        {
            PropertyReceiver(name.Name, line, what); // K7: a property named alone, or the root of the path
            return;
        }

        if (variable is null && dataTypes.TryGetValue(name.Name, out var unit) && !unit.HasFields)
        {
            Report(ErrorIds.MutRequired, line, $"{what}, and only a value reachable through a `mut` variable changes (M5)"); // D8: the type's one value
            return;
        }

        if (variable is null || Types.IsError(variable.Type))
        {
            return; // reported where the receiver was read
        }

        if (!IsFieldPath(variable.Type, members, out var notField, narrowed: true))
        {
            Report(ErrorIds.MutRequired, line, $"{what}, and `{notField}` is no field of a data value: only a path of data fields from a `mut` variable reaches a value that changes (M5, M4)");
            return;
        }

        if (Taken(variable, captured, name.Name, "change @") is { } taken)
        {
            Report(ErrorIds.CaptureAssign, line, taken);
        }
        else if (!variable.Mut)
        {
            Report(ErrorIds.MutRequired, line, IsDataThis(variable)
                ? $"{what}, and a method without `mut` changes nothing of the value it was called on (M5, D16)"
                : $"{what}, and `{name.Name}` was declared without `mut` (M5)");
        }
        else if (GivenOnce(variable.Type, members) is { } given)
        {
            Report(ErrorIds.MutRequired, line, $"{what}, and `{given}` is a field of the body without `mut`, which its initializer alone gives (M5, D16)");
        }
        else
        {
            var path = string.Join(".", members.Select(m => m.Member).Prepend(name.Name));
            changes[call] = new Change(variable, path, line, $"`{((MemberAccess)call.Callee).Member}` changes `{path}`");
        }

        variable.Changed = true;
    }

    /// <summary> M7: the text of a path after <c>mut</c> that leaves its <c>data</c> fields through a form the build leaves out, a
    /// <c>weak</c> reference (R3) or a field of a class instance, each naming its form; null where the step it leaves at is neither, a
    /// property of a class (K7) among them, which stays <c>mut-at-call</c>.
    /// </summary>
    private static string? LeftOutStep(KurzType type, List<MemberAccess> members)
    {
        var current = type;
        foreach (var m in members)
        {
            if (current is WeakRefType weak)
            {
                return HasField(weak.Target, m.Member) ? "a path through a `weak` reference passed as `mut` (M7, R3)" : null;
            }

            var plain = Types.NonNull(current) ?? current;
            if (plain is ClassType instance)
            {
                return HasField(instance, m.Member) ? "a path through a class instance passed as `mut` (M7)" : null;
            }

            if (plain is not DataType d || d.Symbol.Field(m.Member) is not { } field)
            {
                return null;
            }

            current = SubstituteData(d, field.Type);
        }

        return null;
    }

    /// <summary>K1: whether the member is a field of the class or of a base, which a property (K7) is not.</summary>
    private static bool HasField(ClassType type, string member) => type.Symbol.Chain.Any(c => c.Field(member) is not null);

    /// <summary>
    /// M4: whether every member of the path from a value of <paramref name="type"/> is a field of a data type; a type the checker could not
    /// tell passes. <paramref name="narrowed"/> reads each nullable step as the case other than <c>null</c>, for a path the checker read known
    /// not null or after <c>?.</c> (<see cref="MutPlace"/>, N3, N5).
    /// </summary>
    private static bool IsFieldPath(KurzType type, List<MemberAccess> members, out string notField, bool narrowed = false)
    {
        notField = "";
        var current = type;
        foreach (var m in members)
        {
            current = narrowed ? Types.NonNull(current) ?? current : current;
            if (Types.IsError(current))
            {
                return true;
            }

            if (current is DataType d && d.Symbol.Field(m.Member) is { } field)
            {
                current = SubstituteData(d, field.Type);
                continue;
            }

            notField = m.Member;
            return false;
        }

        return true;
    }

    /// <summary>
    /// D16: the first field on a path <see cref="IsFieldPath"/> passed that a body declares without <c>mut</c>, which its initializer
    /// alone gives, so that nothing changes the value it holds, not an assignment and not a <c>mut</c> method, a <c>mut</c> argument or
    /// a write of an item (issue K889); null where the path has none.
    /// </summary>
    private static string? GivenOnce(KurzType type, List<MemberAccess> members)
    {
        var current = type;
        foreach (var m in members)
        {
            if ((Types.NonNull(current) ?? current) is not DataType d || d.Symbol.Field(m.Member) is not { } field)
            {
                return null;
            }

            if (field is { Body: not null, Mut: false })
            {
                return m.Member;
            }

            current = SubstituteData(d, field.Type);
        }

        return null;
    }

    // ---- overloads, binding and inference ----------------------------------------------------------

    /// <summary>F12 to F14, T27: the one function of the name a call picks.</summary>
    private Typed ResolveCall(List<FunctionSymbol> candidates, CallExpression c, KurzType? expected) => ResolveCall(candidates, c, expected, out _);

    /// <summary>As above, with the function picked, or null where the call is wrong.</summary>
    private Typed ResolveCall(List<FunctionSymbol> candidates, CallExpression c, KurzType? expected, out FunctionSymbol? function) =>
        ResolveCall(candidates, c, expected, out function, CallKind.Function);

    /// <summary>As above, recorded as a call of <paramref name="kind"/>: of a function, or of a method of a class (K7).</summary>
    private Typed ResolveCall(List<FunctionSymbol> candidates, CallExpression c, KurzType? expected, out FunctionSymbol? function, CallKind kind)
    {
        // once: an error in one is one diagnostic, whatever the number of overloads (E1); where a type parameter holds a constant, the
        // type argument is its value (T35)
        var typeArguments = c.TypeArguments.Select((t, i) => TypeArgument(candidates, t, i, c.Line)).ToList();
        if (WeakUnread(c.Line, "a type argument of a function", [.. typeArguments]))
        {
            function = null;
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }
        var list = new List<Candidate>();
        foreach (var f in candidates)
        {
            var candidate = CandidateOf(f, WrittenReceiver(c, f));
            var own = f.TypeParameters;
            if (f.Declaration?.Inner is not null && f.Own.Count() < own.Count)
            {
                own = [.. f.Own];
                candidate = InnerCandidate(f, own, c.Line);
            }

            var left = own.Skip(typeArguments.Count).ToList();
            if (typeArguments.Count > 0)
            {
                if (typeArguments.Count > own.Count || left.Any(p => !p.HasDefault))
                {
                    candidate.BindingError = $"`{f.FullName}` takes {TypeArgumentCount(f)} type arguments (T19; E4 for another count)";
                    candidate.BindingErrorId = ErrorIds.Syntax;
                }
                else
                {
                    // T35: a type parameter the call leaves out takes its default, one that was not read the error type, since its
                    // diagnostic stands at the default (E1)
                    foreach (var (parameter, argument) in own.Zip(typeArguments.Concat(left.Select(p => (KurzType?)p.Default ?? Types.Error))))
                    {
                        candidate.Map[parameter] = argument;
                    }

                    foreach (var (parameter, text) in WrittenTypeArguments(c, own, typeArguments) ?? []) // T19, T33
                    {
                        (candidate.WrittenTypeArguments ??= [])[parameter] = text;
                    }
                }
            }

            list.Add(candidate);
        }

        var typed = Record(c, kind, Call(list, c, expected, out var picked), picked);
        function = typed.IsError ? null : picked?.Function;
        return typed;
    }

    /// <summary>T19, T35: how many type arguments a call of the function writes, "2", "2 or 3" or "1 to 3", where it may leave out those with a default.</summary>
    private static string TypeArgumentCount(FunctionSymbol f)
    {
        var own = f.Own.ToList();
        var all = own.Count;
        var least = own.FindLastIndex(p => !p.HasDefault) + 1;
        return all == 0 ? "no" : least == all ? $"{all}" : least + 1 == all ? $"{least} or {all}" : $"{least} to {all}";
    }

    /// <summary>
    /// T35: a call's type argument at a place, a constant where the candidates' type parameter there holds one, else a type; overloads
    /// that hold a type there and a constant, or constants of two types, are not supported, since the argument is read before the
    /// overload is picked.
    /// </summary>
    private KurzType TypeArgument(List<FunctionSymbol> candidates, TypeSyntax argument, int place, int line)
    {
        var there = candidates.Select(f => f.TypeParameters.ElementAtOrDefault(place)).OfType<TypeParameterSymbol>().ToList();
        if (there.Count == 0 || there.Any(p => p.Constant is { } c && Types.IsError(c)))
        {
            return Types.Error; // T19: an argument past every candidate's type parameters carries the call's count, and one for a constant whose type was not read that type's error, and no error of its own (E1)
        }

        var kinds = there.Select(p => p.Constant is { } c && !Types.IsError(c) ? $"a constant of `{c.Text}`" : "a type").Distinct().ToList();
        if (kinds.Count > 1)
        {
            NotSupported(line, $"overloads of `{candidates[0].Name}` that hold {string.Join(" and ", kinds)} at type argument {place + 1} (T35, F12)");
            return Types.Error;
        }

        return there.FirstOrDefault(p => p.Constant is { } c && !Types.IsError(c)) is { } holds
            ? ResolveConstantArgument(argument, holds)
            : ResolveTypeArgument(argument, $"`{candidates.FirstOrDefault()?.Name}`");
    }

    /// <summary>
    /// T35: the constant a call gives a type parameter that holds one: a literal of an integer type, <c>bool</c> or <c>char</c>,
    /// <c>Buffer&lt;64&gt;</c>, checked against the parameter's type as an argument is, a value of its enum by name,
    /// <c>JsonKeys.SnakeCase</c>, or, in a copy, the name of a type parameter of its own that holds one, passed on, which widens where a
    /// value of its type would (T8). A type there, or a value of another type, is <c>type-mismatch</c>, as a value of another type for a
    /// parameter is (T1).
    /// </summary>
    private KurzType ResolveConstantArgument(TypeSyntax argument, TypeParameterSymbol holds)
    {
        var of = holds.Constant!;
        if (argument is ConstantTypeArgument literal)
        {
            var t = CheckExpression(literal.Value, of);
            if (t.IsError || Types.IsError(of))
            {
                return Types.Error;
            }

            if (!Types.Assignable(t.Type, of) || t.Constant is null)
            {
                ReportMismatch(t.Type, of, literal.Line, $"`{holds.Name}` takes a constant of `{of.Text}`, not {Types.A(t.Type)}", "T35");
                return Types.Error;
            }

            return new ConstantArgument(of, t.Constant);
        }

        if (argument is NamedType { TypeArguments.Count: 0 } n)
        {
            if (BoundConstant(n.Name) is { } bound)
            {
                if (Types.Assignable(bound.Of, of))
                {
                    // T8: a constant passed on widens as a value of its type does where a wider type is required, an `int` where a
                    // `long` is, and rustc's refusal (E0308), from a language that widens nothing, is not taken
                    return bound.Of.Equals(of) ? bound : new ConstantArgument(of, bound.Value);
                }

                Report(ErrorIds.TypeMismatch, n.Line, $"`{n.Name}` holds a value of `{bound.Of.Text}`, where `{holds.Name}` takes one of `{of.Text}` (T35, T1)");
                return Types.Error;
            }

            var dot = n.Name.LastIndexOf('.');
            if (dot > 0 && enums.TryGetValue(n.Name[..dot], out var named))
            {
                var value = n.Name[(dot + 1)..];
                var index = named.Values.IndexOf(value);
                if (index < 0)
                {
                    Report(ErrorIds.UnknownName, n.Line, $"`{named.Name}` has no value `{value}` (D12, V10)");
                    return Types.Error;
                }

                if (of is EnumType ofEnum && ReferenceEquals(named, ofEnum.Symbol))
                {
                    return new ConstantArgument(of, new EnumConstant(index));
                }

                Report(ErrorIds.TypeMismatch, n.Line, $"`{n.Name}` is a value of `{named.Name}`, where `{holds.Name}` takes one of `{of.Text}` (T35, T1)");
                return Types.Error;
            }
        }

        var type = Resolve(argument); // a name that is no type has its own error (E1)
        if (!Types.IsError(type))
        {
            Report(ErrorIds.TypeMismatch, argument.Line, $"the type `{type.Text}` stands where `{holds.Name}` takes a value of `{of.Text}` (T35, T1)");
        }

        return Types.Error;
    }

    /// <summary>Binds the arguments to each candidate, picks one (F13) and checks the arguments against it.</summary>
    private Typed Call(List<Candidate> candidates, CallExpression c, KurzType? expected) => Call(candidates, c, expected, out _);

    /// <summary>As above, with the candidate picked, or null where none was.</summary>
    private Typed Call(List<Candidate> candidates, CallExpression c, KurzType? expected, out Candidate? picked) => PickAmong(candidates, c, ReadArguments(c, candidates), out picked);

    /// <summary>
    /// What each argument of a call is without a parameter, for the pick (F13), with what its reading reports kept back; but a conditional, a
    /// <c>match</c>, a <c>loop</c> and a keyword's use are read under the type of the parameter where one is known before the arguments are (T40),
    /// so that a union there keeps the cases of the calls among their values, as it keeps those of a call alone (O4, issue K1267).
    /// </summary>
    private List<Pre> ReadArguments(CallExpression c, IReadOnlyList<Candidate> candidates)
    {
        var pres = new List<Pre>();
        foreach (var a in c.Arguments)
        {
            if (Unwrap(a.Value) is LambdaExpression l)
            {
                pres.Add(new Pre { Argument = a, Lambda = l });
                continue;
            }

            if (Unwrap(a.Value) is NullLiteral || (Unwrap(a.Value) is NameExpression kurz && Lookup(kurz.Name).Variable is null && functions.TryGetValue(kurz.Name, out var named) && named is not [{ TakesC: true }]))
            {
                pres.Add(new Pre { Argument = a, Typed = Typed.Error, BySlot = true }); // fits every parameter, which Commit types it by
                continue;
            }

            if (a.Mut && IsElementPath(a.Value))
            {
                NotSupported(a.Line, "an item of a list or an entry of a map, or a path through one, passed as `mut` (M7, M9)"); // before the pick, so that no misfit of its type is reported beside it (E1)
                Push(drops: true);
                CheckExpression(a.Value, null);
                Pop(commit: false);
                pres.Add(new Pre { Argument = a, Typed = Typed.Error, Unread = true });
                continue;
            }

            if (!a.Mut && Unwrap(a.Value) is ListLiteral)
            {
                // M11: typed by its items for the pick, with what that reports kept back, since the parameter's type reaches it
                Push();
                var own = CheckExpression(a.Value, null);
                var items = readItems!.Value.Items;
                pres.Add(new Pre { Argument = a, Typed = own, Diagnostics = Pop(commit: false), ListLiteral = true, Items = items, ItemWholes = items.Select(p => p.VoidSuccess ? null : p.Whole).ToList() });
                continue;
            }

            var sided = !a.Mut && Unwrap(a.Value) is ConditionalExpression or MatchExpression or LoopExpression or KeywordExpression;
            var parameter = sided ? ParameterOf(candidates, c, pres.Count) : null;
            var before = (frame.Known, frame.Moves);
            MutArgumentRead(a); // N7
            Push();
            if (parameter is not null)
            {
                GiveText(a.Value, LambdaText(candidates[0], candidates[0].Slots[candidates[0].Binding[pres.Count]])); // T19, T33 (issue K1095)
            }

            var typed = CheckExpression(a.Value, parameter, keepCases: parameter is null ? !a.Mut : Types.KeepsCases(parameter));
            UnionType? whole = null;
            if (!a.Mut && parameter is null && WholeOf(a.Value, typed) is { } read)
            {
                // O4: the call's whole result, which Commit keeps where the parameter picked is a written union and unwraps elsewhere (O2)
                whole = read.Whole;
                typed = new Typed(read.Success);
            }

            var captured = Pop(commit: false);
            if (whole is null && !typed.IsError && Types.IsVoid(typed.Type))
            {
                // O10: a `void` call where a value stands is `syntax`, whatever the parameter (the reading in compiler/README.md), and it is
                // the argument's own error, so that it fits no parameter and contradicts none (E1)
                captured.Add(Diagnostic.Error(ErrorIds.Syntax, a.Line, "a call with a `void` success used as a value (E4, O10)"));
                typed = Typed.Error;
            }

            pres.Add(new Pre { Argument = a, Typed = typed, Diagnostics = captured, LiteralOnly = IsLiteralOnly(a.Value), Whole = whole, Sides = sided && parameter is null ? before : null, UnderParameter = parameter is not null });
        }

        return pres;
    }

    /// <summary>Picks one of the candidates for a call whose arguments were read (F13) and checks the arguments against it, with the candidate picked, or null where none was.</summary>
    private Typed PickAmong(List<Candidate> candidates, CallExpression c, List<Pre> pres, out Candidate? picked)
    {
        for (var i = 0; i < pres.Count; i++)
        {
            if (pres[i] is { VoidSuccess: true } pre && !candidates.Any(x => KeepsVoid(x, pres, i)))
            {
                // O10: no function of the name has a parameter there that keeps the call's cases, so the call stands for its `void` success
                Push();
                Settle(pre.Argument.Value, keeps: false);
                var captured = pre.Diagnostics.Concat(Pop(commit: false)).ToList();
                captured.Add(Diagnostic.Error(ErrorIds.Syntax, pre.Argument.Line, "a call with a `void` success used as a value (E4, O10)"));
                pres[i] = new Pre { Argument = pre.Argument, Typed = Typed.Error, Diagnostics = captured };
            }
        }

        var again = candidates.Count > 1 && pres.Any(p => p.Sides is not null) ? candidates.ConvertAll(x => x.Again()) : [];
        foreach (var candidate in candidates)
        {
            Weigh(candidate, pres, candidates.Count == 1);
        }

        // E1: an argument with an error of its own may have been meant for any of the functions of the name, so neither
        // `ambiguous-call` nor a misfit is reported beside its error, which the arguments' diagnostics below carry
        var open = candidates.Count > 1 && pres.Any(p => p.Lambda is null && p.Typed.IsError);
        var decided = pres.All(p => p.Lambda is not null || !p.Typed.IsError || p.Sides is not null); // T40: a conditional with no type of its own leaves the pick to the others
        var fitting = candidates.Where(x => x.Fits).ToList();
        var own = pres;
        if (fitting.Count == 0 && decided)
        {
            (fitting, pres) = LeftToTheOthers(again, pres);
        }

        if (fitting.Count > 1 && decided)
        {
            fitting = ByBodies(fitting, pres, out var unread);
            open |= unread; // of a body with an error of its own, which leaves no function
        }

        picked = decided ? OneOf(fitting) : fitting is [var single] ? single : null; // an argument's own error leaves the pick between several open (E1)
        if (picked is null && !ReferenceEquals(own, pres))
        {
            (fitting, pres) = ([], own); // T40: the others leave none or more than one, so that the call has the error it has by its arguments' own types
        }

        if (picked is null && fitting.Count > 1 && !open)
        {
            var exact = Exactly(fitting);
            Report(ErrorIds.AmbiguousCall, c.Line, (exact.Count > 1 ? "the call fits more than one function exactly (F13)" : "the call fits more than one function, none of them exactly (F13)") + (pres.Index().Any(p => p.Item.Lambda is not null && Differ(exact.Count > 1 ? exact : fitting, p.Index)) ? "; a variable of a written function type, `() => int f = () => 5`, passed in place of the lambda picks one" : ""));
        }
        else if (fitting.Count == 0 && !open)
        {
            ReportNoFit(candidates, c, pres);
        }

        if (picked is not null && LateNullable(picked) is { } late)
        {
            NotSupported(c.Line, late);
            picked = null;
        }
        else if (picked is { RefusesTwice: false } && ResultOf(picked) is UnionType { Twice: { } twice } both)
        {
            HeldTwice(c.Line, both, twice);
            picked = null;
        }
        if (picked is null)
        {
            foreach (var pre in pres)
            {
                foreach (var d in pre.Diagnostics)
                {
                    Add(d);
                }

                if (pre.Lambda is not null)
                {
                    CheckArgumentLoosely(pre.Lambda);
                }

                if (pre.BySlot)
                {
                    CheckExpression(pre.Argument.Value, null); // `null` or a function's name with no parameter to type it
                }
            }

            return Typed.Error;
        }

        if (!Commit(picked, pres))
        {
            return Typed.Error; // E1: an argument that does not fit is the call's one error, as where it fits no parameter by its own type, so no case of the call's result is passed on
        }

        return new Typed(ResultOf(picked));
    }

    /// <summary>Records what a call that typed calls: the candidate picked, its type arguments, its binding and its whole result.</summary>
    private Typed Record(CallExpression c, CallKind kind, Typed typed, Candidate? picked, IReadOnlyList<int>? binding = null)
    {
        if (picked is not null && !typed.IsError)
        {
            var map = picked.Map.Count == 0 ? NoMap : picked.Map;
            var function = picked.Function;
            if (function?.Owner is { Generic: not null } instance)
            {
                // T19: a method of an instance of a generic class, recorded as the method its class declares, with the instance's type
                // arguments, as a generic data type's method is called with its value's
                function = function.Declared;
                map = instance.Map.Concat(picked.Map).ToDictionary(p => p.Key, p => p.Value);
            }
            else if (function is { Filled.Count: > 0 })
            {
                map = function.Filled.Concat(picked.Map).ToDictionary(p => p.Key, p => p.Value); // T19, D16: a method on a value of a generic data type, as the method its type declares, with the call's type arguments for its own
                function = function.Declared;
            }

            var recorded = kind is CallKind.Method or CallKind.DataMethod && picked.Function is { IsStatic: true } ? CallKind.Function : kind; // K7: a `static` method has no instance
            if (recorded == CallKind.Function && kind == CallKind.DataMethod)
            {
                function = function!.Real; // D16: the function a `static` method of a data type is checked and emitted as takes the call's arguments alone
            }

            model.RecordCall(c, new CallInfo(recorded, function, null, null, map, binding ?? picked.Binding, picked.Slots.Count, ResultOf(picked)));
            KeepAbsent(c, function, map); // O12
            RecordWritten(c, picked, picked.Result, map); // T19, T33: the call's result as the function's text writes it
            if (kind is CallKind.Function or CallKind.Method)
            {
                KeepGenericCall(c, function); // T33: a call that may make a copy, of a method with type parameters of its own among them (section 4)
            }
            else if (kind == CallKind.DataMethod)
            {
                KeepGenericCall(c, function!.Real ?? function); // T34: a call of a generic function, which the walk of the cycles reads; of a `static` method, the function itself
            }
        }

        return typed;
    }

    /// <summary> O4: whether an argument keeps the cases of a call on a parameter of this type: a call whose cases the written union names,
    /// and a list literal with an item call whose cases the item type of the list that stands there names.
    /// </summary>
    private static bool KeepsAt(KurzType parameter, Pre pre) =>
        pre.Whole is not null
            ? Types.KeepsCases(parameter, pre.Whole)
            : ListTarget(parameter) is { } list && pre.ItemWholes.Any(w => w is not null && Types.KeepsCases(list.Element, w));

    /// <summary> O4, O10: whether the argument, a call whose success is <c>void</c>, lands on a parameter that keeps the call's cases. One
    /// whose union names no <c>void</c> and a type parameter the call infers does not: it would be <c>void</c>, which no type parameter is
    /// (T17). Beside a written <c>void</c> the type parameter takes nothing of the call.
    /// </summary>
    private static bool KeepsVoid(Candidate candidate, List<Pre> pres, int i)
    {
        if (candidate.BindingError is null)
        {
            Bind(candidate, pres.ConvertAll(p => p.Argument));
        }

        return candidate.BindingError is null && Types.Substitute(candidate.Slots[candidate.Binding[i]].Type, candidate.Map) is var type
            && (HoldsVoid(type) || !candidate.TypeParameters.Any(p => !candidate.Map.ContainsKey(p) && Types.Mentions(type, p))) && KeepsAt(type, pres[i]);
    }

    /// <summary> F13 with O4: whether a list literal fits a list type exactly: an item call by its whole result where the item type keeps its
    /// cases, and every other item, a call the item type unwraps among them, by the literal's own item type, as the exact fit of a list literal
    /// without such a call reads it (assumed, section
    /// 5).
    /// </summary>
    private static bool ItemsExact(Pre pre, KurzType type)
    {
        if (pre.Typed.IsError || type is not ListType list || pre.Typed.Type is not ListType own)
        {
            return !pre.Typed.IsError && Types.Same(pre.Typed.Type, type);
        }

        return pre.ItemWholes.All(w => w is not null && Types.KeepsCases(list.Element, w) ? Types.Same(w, list.Element) : Types.Same(own.Element, list.Element));
    }

    /// <summary>O4: the type an argument has on the parameter it lands on: a call's whole result where the parameter keeps its cases, its own type elsewhere.</summary>
    private static KurzType ArgumentType(Candidate candidate, List<Pre> pres, int i) =>
        pres[i].Whole is { } whole && candidate.Keeps.Length > i && candidate.Keeps[i] ? whole : pres[i].Typed.Type;

    /// <summary>D9: what the build says where a type argument gives a parameter of the call or its result a union with a nullable case after the first (<see cref="Types.LateNullable"/>), null for none.</summary>
    private static string? LateNullable(Candidate candidate) =>
        candidate.Slots.Select(s => Types.Substitute(s.Type, candidate.Map)).Append(ResultOf(candidate)).Select(Types.LateNullable).FirstOrDefault(t => t is not null);

    /// <summary> O1 (section 5): a call whose success, the whole union a type argument gives, holds a case that the signature writes beside it,
    /// so that the function's own could not be told from it: <c>type-mismatch</c> (assumed: the id), and <c>not supported</c>
    /// in a copy, whose text the caller may not have written.
    /// </summary>
    private void HeldTwice(int line, UnionType result, KurzType twice)
    {
        if (CurrentCopy() is null)
        {
            Report(ErrorIds.TypeMismatch, line, $"`{twice}` is a case of this call's success, {Types.A(Types.Given(result))}, and one its signature writes beside it, so no value tells the two apart (O1, T19)");
            return;
        }

        NotSupported(line, Types.HeldTwice(result, twice));
    }

    /// <summary>The result of a call of the candidate, with its type arguments put in and without the cases whose conditions do not hold for them (O12).</summary>
    private static KurzType ResultOf(Candidate candidate) => Types.Substitute(Types.CasesOf(candidate.Result, candidate.Map), candidate.Map);

    /// <summary>
    /// A function's candidate for a call: its parameters are the slots the arguments bind to (D11), its type parameters what they infer (T27);
    /// in a copy, a parameter has the text of its type by the type arguments of the value the method is called on, <paramref name="receiver"/>
    /// (<see cref="WrittenReceiver"/>).
    /// </summary>
    private static Candidate CandidateOf(FunctionSymbol f, IReadOnlyDictionary<TypeParameterSymbol, KurzType>? receiver = null) => new()
    {
        Function = f,
        Slots = f.Parameters.Select((p, i) => new Slot(p.Name, p.Type, p.Mut, p.HasDefault, f.TypeParameters.Any(t => Types.Mentions(p.Type, t)),
            receiver is not null ? Types.Substitute(f.Declared.Parameters[i].Type, receiver) : null) { TakesSecret = TakesSecretKey(f, p.Name) }).ToList(),
        TypeParameters = f.TypeParameters,
        Result = f.ReturnType,
    };

    /// <summary> F20: a call's candidate for a function that a block of generic code declares, which reads the type parameters around the block:
    /// each of them is the one of its name in the code that calls it, code of the same block or of the function itself, and the call gives those it
    /// declares itself, <paramref name="own"/>, alone.
    /// </summary>
    private Candidate InnerCandidate(FunctionSymbol f, List<TypeParameterSymbol> own, int line)
    {
        var map = new Dictionary<TypeParameterSymbol, KurzType>();
        Dictionary<TypeParameterSymbol, KurzType>? written = null;
        foreach (var (p, place) in f.TypeParameters.Select((p, i) => (p, i)).Skip(own.Count))
        {
            var name = new NamedType(line, p.Name, []);
            map[p] = TypeArgument([f], name, place, line);
            if (Written(name, map[p]) is { } text)
            {
                (written ??= [])[p] = text;
            }
        }

        return new Candidate
        {
            Function = f,
            Slots = [.. f.Parameters.Select(p => p with { Type = Types.Substitute(p.Type, map) }).Select(p =>
                new Slot(p.Name, p.Type, p.Mut, p.HasDefault, own.Any(t => Types.Mentions(p.Type, t))) { TakesSecret = TakesSecretKey(f, p.Name) })],
            TypeParameters = own,
            Map = map,
            WrittenTypeArguments = written,
            Result = f.ReturnType,
        };
    }

    /// <summary>
    /// F13: the one of the functions that fit a call which it picks: the only one, the only one that fits exactly, or of several such the
    /// only one without type parameters; null where none of these holds.
    /// </summary>
    private static Candidate? OneOf(List<Candidate> fitting) => fitting is [var one] ? one
        : Exactly(fitting) is var exact && exact is [var only] ? only
        : exact.Where(x => x.TypeParameters.Count == 0).ToList() is [var plain] ? plain
        : null;

    /// <summary> The functions of these that fit exactly: of several, those whose parameter keeps a call's cases where there are such,
    /// since they fit the call's whole result and win over those that take its success (O4 with F13).
    /// </summary>
    private static List<Candidate> Exactly(List<Candidate> fitting)
    {
        var exact = fitting.Where(x => x.Exact).ToList();
        return exact.Any(x => x.KeepsAny) ? exact.Where(x => x.KeepsAny).ToList() : exact;
    }

    /// <summary>
    /// T40 (issue K1184): the functions of the name that the other arguments leave where none fits the own type of a conditional, a <c>match</c>,
    /// a <c>loop</c> or a keyword's use among them, as they leave them for one whose values have no type in common, with the arguments as
    /// they are given to those: each value of such an argument then has to fit the parameter (<see cref="UnderSides"/>). An argument of
    /// these forms whose own type fits one of the functions beside the arguments of other forms keeps that type. None, with the arguments
    /// as they are, where no argument is left out.
    /// </summary>
    private (List<Candidate> Fitting, List<Pre> Given) LeftToTheOthers(List<Candidate> again, List<Pre> pres)
    {
        var sided = pres.Index().Where(p => p.Item.Sides is not null && !p.Item.Typed.IsError).Select(p => p.Index).ToList();
        if (again.Count == 0 || sided.Count == 0)
        {
            return ([], pres);
        }

        var without = pres.Select((p, i) => sided.Contains(i) ? new Pre { Argument = p.Argument, Typed = Typed.Error, Diagnostics = p.Diagnostics, Sides = p.Sides } : p).ToList();
        var left = without;
        if (sided.Count > 1) // one alone fits none, as the first weighing found
        {
            left = without.ToList();
            foreach (var i in sided.Where(i => Fitting(without.Select((p, k) => k == i ? pres[i] : p).ToList()).Count > 0))
            {
                left[i] = pres[i];
            }
        }

        return left.SequenceEqual(pres) ? ([], pres) : (Fitting(left), left);

        List<Candidate> Fitting(List<Pre> given)
        {
            var weighed = again.ConvertAll(x => x.Again());
            weighed.ForEach(x => Weigh(x, given, only: false));
            return weighed.Where(x => x.Fits).ToList();
        }
    }

    /// <summary>
    /// One candidate of a call weighed against the arguments (D11, T27, F13): bound to them, its type arguments inferred, and each
    /// argument fitted to the parameter it lands on, where <paramref name="only"/> says that it is the call's one function.
    /// </summary>
    private void Weigh(Candidate candidate, List<Pre> pres, bool only)
    {
        if (candidate.BindingError is null)
        {
            Bind(candidate, pres.ConvertAll(p => p.Argument));
        }

        if (candidate.BindingError is null)
        {
            // O4: read before the inference, with the type arguments written or given, so that a type parameter the arguments infer is no
            // written union and takes the success
            candidate.Keeps = pres.Select((p, i) => KeepsAt(Types.Substitute(candidate.Slots[candidate.Binding[i]].Type, candidate.Map), p)).ToArray();
            for (var i = 0; i < pres.Count; i++)
            {
                if (pres[i].VoidSuccess && !KeepsVoid(candidate, pres, i))
                {
                    candidate.Misfit ??= (i, Types.Substitute(candidate.Slots[candidate.Binding[i]].Type, candidate.Map)); // no parameter takes a `void` (O10)
                }
            }
        }

        if (candidate.BindingError is null && candidate.TypeParameters.Any(p => !candidate.Map.ContainsKey(p)))
        {
            Infer(candidate, pres, only);
        }

        if (candidate.Fits)
        {
            Fit(candidate, pres, only);
        }

        if (candidate.Fits)
        {
            // T19: the types inferred or written are checked against the limits after the inference (T27), and a function whose limit
            // they do not meet does not fit the call (F13); in a copy, a type argument that an argument read through the copy's
            // type parameter gives is that type parameter, as the function's text writes it
            var written = candidate.Written = WrittenArguments(candidate, pres);
            candidate.Unmet = Unmet(candidate.TypeParameters.Where(candidate.Map.ContainsKey).Select(p => (p, written?.GetValueOrDefault(p) ?? candidate.Map[p])));
        }
    }

    /// <summary> C6: whether the call of a method with one <c>int</c> argument, the index of the walk of a class, fits the method,
    /// weighed as that call is, so that a default for a second parameter and a widening of the <c>int</c> count (section 4).
    /// </summary>
    private bool FitsAnIndex(FunctionSymbol method)
    {
        var candidate = CandidateOf(method);
        Weigh(candidate, [new Pre { Argument = new Argument(method.Line, null, ArgumentWord.None, new NameExpression(method.Line, "i")), Typed = new Typed(Types.Int) }], only: false);
        return candidate.Fits;
    }

    /// <summary>D11: arguments without a name fill the parameters in order, arguments by name follow them; what does not fit is <c>argument-mismatch</c>.</summary>
    private static void Bind(Candidate candidate, IReadOnlyList<Argument> arguments)
    {
        var binding = new int[arguments.Count];
        var taken = new bool[candidate.Slots.Count];
        var named = false;
        for (var i = 0; i < arguments.Count; i++)
        {
            var a = arguments[i];
            if (a.Name is null)
            {
                if (named)
                {
                    candidate.BindingError = "an argument without a name stands after a named one: it comes first, or gets a name (D11)";
                    return;
                }

                if (i >= candidate.Slots.Count)
                {
                    candidate.BindingError = $"the call passes {Types.Count(arguments.Count, "argument")} to {Types.Count(candidate.Slots.Count, "parameter")} (D11)";
                    return;
                }

                binding[i] = i;
                taken[i] = true;
                continue;
            }

            named = true;
            var slot = candidate.Slots.FindIndex(s => s.Name == a.Name);
            if (slot < 0)
            {
                candidate.BindingError = $"no parameter is named `{a.Name}` (D11)";
                return;
            }

            if (taken[slot])
            {
                candidate.BindingError = $"the parameter `{a.Name}` gets two arguments (D11)";
                return;
            }

            binding[i] = slot;
            taken[slot] = true;
        }

        for (var s = 0; s < candidate.Slots.Count; s++)
        {
            if (!taken[s])
            {
                if (!candidate.Slots[s].HasDefault)
                {
                    candidate.BindingError = $"the parameter `{candidate.Slots[s].Name}` gets no argument and has no default (D11)";
                    return;
                }

                candidate.DefaultUsed = true;
            }
        }

        candidate.Binding = binding;
    }

    /// <summary> T27: a type parameter takes the one type every argument in its positions has, with no widening
    /// between them; where one argument's data type is the base of the others', the base; literals take the type
    /// the others fix, and literals alone take the type a constant of them has. The arguments of a position are
    /// gathered first, so that their order makes no difference; an argument the checker could not type fixes
    /// nothing and contradicts nothing (E1). The lambdas come last, as in C#: each takes its parameters' types from
    /// what the other arguments gave and gives its result's type (section 4), where the types it writes for its
    /// parameters count before the literals. <paramref name="only"/> says that this is the call's one function.
    /// </summary>
    private void Infer(Candidate candidate, List<Pre> pres, bool only)
    {
        var map = new Dictionary<TypeParameterSymbol, KurzType>(candidate.Map);
        var direct = candidate.TypeParameters.ToDictionary(p => p, _ => new List<KurzType>());
        // E1: a type parameter whose fault the declaration carries: one that is `redeclared`, and, where a parameter's type is an error, each that
        // no other parameter names, since the type that is an error may be the one that names it; no argument gives it a type (issue K1079)
        var broken = candidate.Slots.Any(s => Types.IsError(s.Type));
        var erred = candidate.TypeParameters.Where(p => p.Redeclared || (broken && !candidate.Slots.Any(s => Types.Mentions(s.Type, p)))).ToHashSet();
        for (var i = 0; i < pres.Count; i++)
        {
            var pre = pres[i];
            if (pre.Lambda is not null || pre.LiteralOnly || pre.ListLiteral)
            {
                continue;
            }

            var slot = candidate.Slots[candidate.Binding[i]].Type;
            // O4: a call whose cases a union with a type parameter keeps fills the type parameter with its success alone, and a case the
            // union does not name is the fit's misfit
            var read = pre.Whole is { } whole && candidate.Keeps[i] && slot is UnionType ? whole.Success : ArgumentType(candidate, pres, i);
            if (slot is TypeParameterType tp && direct.TryGetValue(tp.Symbol, out var types) && !(pre.Sides is not null && pre.Typed.IsError)) // T40: what the others give it types such an argument
            {
                types.Add(ArgumentType(candidate, pres, i));
            }
            else if (Types.IsError(ArgumentType(candidate, pres, i)))
            {
                // its own error stands in a nested position as in a direct one, the `T` of a `List<T>`: what nothing else gives a type is
                // inferred as nothing, and no `cannot-infer` is reported beside it (E1)
                erred.UnionWith(candidate.TypeParameters.Where(p => Types.Mentions(slot, p)));
            }
            else if (!Unify(slot, read, map))
            {
                // the type parameter that failed is the one whose type an argument before bound and this one contradicts, the `T` of a
                // `List<T>` bound to `int` that a `List<string>` meets
                candidate.CannotInfer = true;
                var own = new Dictionary<TypeParameterSymbol, KurzType>();
                Unify(slot, read, own);
                // where none differs so, the position contradicts itself, a `Pair<T, T>` that a `Pair<int, string>` meets, or an earlier
                // binding at an occurrence after its first: the one named is the first in the order of declaration whose occurrences there
                // still fail with every other type parameter left open
                candidate.Uninferred = candidate.TypeParameters.FirstOrDefault(p => own.TryGetValue(p, out var mine) && map.TryGetValue(p, out var bound) && !Types.Same(mine, bound))
                    ?? candidate.TypeParameters.FirstOrDefault(p => !Unify(slot, read, Alone(candidate, p)));
                return;
            }
        }

        foreach (var (p, types) in direct)
        {
            var known = types.Where(t => !Types.IsError(t)).ToList();
            if (known.Count == 0)
            {
                // an argument with no error of its own that gives `p` nothing in another position, the `5` of a `List<T>`, leaves the
                // `cannot-infer` standing, which names it (T27), and so does a lambda that fits no function type its parameter could
                // be
                if (types.Count > 0 && GivingNothing(candidate, pres, p) is null && !FitsNoFunction(candidate, pres, p))
                {
                    map[p] = Types.Error; // every argument of the position carries its own error: nothing is inferred and nothing more is reported (E1)
                }

                continue;
            }

            // a type a nested position bound already, `List<T>` of a `List<User>`, is the one the direct arguments meet: each is that
            // type or one derived from it (D6, K6), whatever order the arguments stand in; the values of a use give its type slot one class
            // and not the base of two (J5)
            var nested = map.TryGetValue(p, out var bound) && !Types.IsError(bound);
            var common = nested ? bound : Common(known);
            if (common is null || !known.All(u => candidate.Use && common is ClassType ? Types.Same(u, common) : IsOrDerives(u, common)))
            {
                candidate.CannotInfer = true;
                candidate.Uninferred = p;
                return;
            }

            map[p] = common;
        }

        // M11: a list literal takes the type the other arguments fix, and fixes what they leave open by the type its items give it,
        // the list literals of one position by one type, as the arguments of a position (T27); one of literal items in a `List<T>` gives
        // them to the literals of `T`, below
        var listed = new Dictionary<TypeParameterSymbol, List<KurzType>>();
        var untypedLists = new HashSet<TypeParameterSymbol>();
        for (var i = 0; i < pres.Count; i++)
        {
            var slot = candidate.Slots[candidate.Binding[i]].Type;
            if (pres[i].ListLiteral && pres[i].Typed.IsError)
            {
                untypedLists.UnionWith(candidate.TypeParameters.Where(p => Types.Mentions(slot, p))); // its own error stands, `[]`'s (E1)
                continue;
            }

            var found = new Dictionary<TypeParameterSymbol, KurzType>();
            if (!pres[i].ListLiteral || LiteralItems(pres[i], slot) is not null || !Unify(slot, pres[i].Typed.Type, found))
            {
                continue; // a literal that does not fit its parameter is the fit's misfit
            }

            foreach (var (p, type) in found.Where(f => candidate.TypeParameters.Contains(f.Key) && !map.ContainsKey(f.Key)))
            {
                if (!listed.TryGetValue(p, out var types))
                {
                    listed[p] = types = [];
                }

                types.Add(type);
            }
        }

        foreach (var (p, types) in listed)
        {
            if (!types.All(t => Types.Same(t, types[0])))
            {
                candidate.CannotInfer = true;
                candidate.Uninferred = p;
                return;
            }

            map[p] = types[0];
        }

        if (!InferWritten(candidate, pres, map, erred))
        {
            return;
        }

        var differing = new HashSet<TypeParameterSymbol>(); // the literals in its positions have no type in common, which no lambda settles (T27)
        foreach (var p in candidate.TypeParameters)
        {
            if (map.ContainsKey(p))
            {
                continue;
            }

            if (p.HasDefault)
            {
                // T35: no argument fixes a constant, so a call that writes no type arguments gives it its default, one that was not
                // read the error type, since its diagnostic stands at the default (E1)
                map[p] = (KurzType?)p.Default ?? Types.Error;
                continue;
            }

            // literals alone in its positions, the items of a list literal of literals in a `List<T>` among them: the type a constant
            // expression of them has, so that `Pair(1L, [1])` is `long` as `Pick(1, 2L)` is (L10, L17, T27, M11)
            KurzType? fixedType = null;
            var untypable = false;
            for (var i = 0; i < pres.Count; i++)
            {
                var pre = pres[i];
                var slot = candidate.Slots[candidate.Binding[i]].Type;
                KurzType literal;
                if (LiteralItems(pre, slot) is { } items && ReferenceEquals(items.Parameter, p))
                {
                    literal = items.Item;
                }
                else if (!pre.LiteralOnly || !LiteralPosition(slot, p, pre))
                {
                    continue;
                }
                else if (pre.Typed.IsError)
                {
                    untypable = true; // its own error stands; no second one for the inference (E1)
                    continue;
                }
                else
                {
                    literal = pre.Typed.Type;
                }

                fixedType = fixedType is null ? literal : LiteralCommon(fixedType, literal);
                if (fixedType is null)
                {
                    differing.Add(p);
                    break;
                }
            }

            if (fixedType is not null)
            {
                map[p] = fixedType;
            }
            else if (untypable || untypedLists.Contains(p))
            {
                erred.Add(p);
            }
        }

        var lambdasRead = new HashSet<int>();
        while (InferResults(candidate, pres, map, erred, differing, lambdasRead, only))
        {
            // as in a direct position, an argument with no error of its own that gives `p` nothing leaves the `cannot-infer` standing
            // (T27), and so does a lambda that fits no function type its parameter could be
            var unread = candidate.TypeParameters.FirstOrDefault(p => !map.ContainsKey(p) && erred.Contains(p) && GivingNothing(candidate, pres, p) is null && !FitsNoFunction(candidate, pres, p));
            if (unread is not null)
            {
                map[unread] = Types.Error;
                continue;
            }

            if (candidate.TypeParameters.FirstOrDefault(p => !map.ContainsKey(p)) is { } open)
            {
                candidate.CannotInfer = true;
                candidate.Uninferred = open;
                candidate.Ungiven = !differing.Contains(open);
                return;
            }

            candidate.Map = map;
            return;
        }
    }

    /// <summary>T27 with D6 and K6: the type of <paramref name="types"/> that every other is or derives from; null for none.</summary>
    private static KurzType? Common(List<KurzType> types) => types.FirstOrDefault(t => types.All(u => IsOrDerives(u, t)));

    /// <summary>
    /// T27: whether <paramref name="type"/> is <paramref name="common"/>, a data type derived from it (D6) or a class derived from it (K6).
    /// An interface a class implements is no base of it and is never the type two arguments have together, and neither is what a type
    /// parameter's limit names.
    /// </summary>
    private static bool IsOrDerives(KurzType type, KurzType common) =>
        Types.Same(type, common) || ((type, common) is (DataType, DataType) or (ClassType, ClassType) && Types.Assignable(type, common));

    /// <summary>T27 with F11: the lambdas among the arguments that stand where a function type with as many parameters does, each with its place among the arguments and that type.</summary>
    private static List<(int Argument, LambdaExpression Lambda, FunctionType Function)> Lambdas(Candidate candidate, List<Pre> pres)
    {
        var lambdas = new List<(int, LambdaExpression, FunctionType)>();
        for (var i = 0; i < pres.Count; i++)
        {
            var slot = candidate.Slots[candidate.Binding[i]].Type;
            if (pres[i].Lambda is { } lambda && (Types.NonNull(slot) ?? slot) is FunctionType f && f.Parameters.Count == lambda.Parameters.Count)
            {
                lambdas.Add((i, lambda, f));
            }
        }

        return lambdas;
    }

    /// <summary>T27: whether the type names a type parameter of the candidate that nothing gave a type so far.</summary>
    private static bool Open(Candidate candidate, Dictionary<TypeParameterSymbol, KurzType> map, KurzType type) =>
        candidate.TypeParameters.Any(p => !map.ContainsKey(p) && Types.Mentions(type, p));

    /// <summary>
    /// T27 (issue 45): <paramref name="map"/> with each type parameter that is open bound to a form of its own, one for each
    /// (<see cref="openForms"/>). In a function that calls itself a type bound already can name the type parameter of the function around the
    /// call, the same symbol as the open one, <c>U</c> for the <c>T</c> of <c>Pair&lt;T, U&gt;</c>, and what the lambda gives binds the open one alone.
    /// </summary>
    private Dictionary<TypeParameterSymbol, KurzType> OpenApart(Candidate candidate, Dictionary<TypeParameterSymbol, KurzType> map)
    {
        var apart = new Dictionary<TypeParameterSymbol, KurzType>(map);
        foreach (var p in candidate.TypeParameters.Where(p => !map.ContainsKey(p)))
        {
            if (!openForms.TryGetValue(p, out var form))
            {
                openForms[p] = form = p.ForMethod();
            }

            apart[p] = new TypeParameterType(form);
        }

        return apart;
    }

    /// <summary>T27: the form of each type parameter that <see cref="OpenApart"/> made, one for all its calls, so that two questions of one lambda are the same (issue K1086).</summary>
    private readonly Dictionary<TypeParameterSymbol, TypeParameterSymbol> openForms = [];

    /// <summary>T27: adds to <paramref name="given"/> what a value of <paramref name="type"/> in the position <paramref name="slot"/> gives the type parameters that are open, which stand there as <see cref="OpenApart"/> writes them where <paramref name="apart"/> is set.</summary>
    private void Gather(Candidate candidate, Dictionary<TypeParameterSymbol, KurzType> map, Dictionary<TypeParameterSymbol, List<KurzType>> given, KurzType slot, KurzType type, bool apart = false)
    {
        var found = new Dictionary<TypeParameterSymbol, KurzType>();
        if (!Unify(slot, type, found))
        {
            return; // a position that contradicts itself gives nothing; the lambda's reading under its parameter's type says what does not fit
        }

        foreach (var p in candidate.TypeParameters.Where(p => !map.ContainsKey(p)))
        {
            if (!found.TryGetValue(apart ? openForms[p] : p, out var part))
            {
                continue;
            }

            if (!given.TryGetValue(p, out var types))
            {
                given[p] = types = [];
            }

            types.Add(part);
        }
    }

    /// <summary>T27: binds each type parameter to the one type that what gave it has; false, with <c>cannot-infer</c>, where two differ (assumed).</summary>
    private static bool Settle(Candidate candidate, Dictionary<TypeParameterSymbol, KurzType> map, Dictionary<TypeParameterSymbol, List<KurzType>> given, Func<List<KurzType>, KurzType?> common)
    {
        foreach (var (p, types) in given.Where(g => !map.ContainsKey(g.Key)))
        {
            if (common(types) is not { } type)
            {
                candidate.CannotInfer = true;
                candidate.Uninferred = p;
                candidate.Differing = (types[0], types.Find(t => common([types[0], t]) is null) ?? types[^1]);
                return false;
            }

            map[p] = type;
        }

        return true;
    }

    /// <summary>
    /// T27 with F7: the types a lambda writes for its parameters, <c>(int x) => ...</c>, give the type parameters that no argument with a type of
    /// its own gives; one that such an argument gives another type is the lambda's own error, where its parameter's type passes it (F11).
    /// False where two lambdas give one type parameter two types.
    /// </summary>
    private bool InferWritten(Candidate candidate, List<Pre> pres, Dictionary<TypeParameterSymbol, KurzType> map, HashSet<TypeParameterSymbol> erred)
    {
        var given = new Dictionary<TypeParameterSymbol, List<KurzType>>();
        foreach (var (_, lambda, function) in Lambdas(candidate, pres))
        {
            foreach (var (parameter, slot) in lambda.Parameters.Zip(function.Parameters).Where(x => x.First.Type is not null && Open(candidate, map, x.Second)))
            {
                Push(drops: true);
                var written = Resolve(parameter.Type!);
                Pop(commit: false); // the lambda's own reading reports a type that is none (E1)
                if (Types.IsError(written))
                {
                    erred.UnionWith(candidate.TypeParameters.Where(p => Types.Mentions(slot, p)));
                }
                else
                {
                    Gather(candidate, map, given, slot, written);
                }
            }
        }

        return Settle(candidate, map, given, Common);
    }

    /// <summary> T27 with F7 (section 4): each lambda whose parameters' types are known is read with them, and what its body gives binds the type
    /// parameters of its result; what one gives can be the parameter of another, <c>Chain(4, x => "n{x}", s => s.Bytes.Count)</c>, so they are
    /// read in rounds, in whatever order they stand. A literal a body gives takes the type another lambda gives (T27), so the literals fix a type
    /// parameter when no type of a value completes another lambda, and first one that no lambda still unread gives, as C# fixes it: in <c>G(() =>
    /// k, x => x, () => 5)</c> the <c>5</c> takes the type of <c>k</c>. Of a body with several <c>return</c>s the first one's type counts, a
    /// literal's where it does not take the type of the ones after it. A body with an error gives nothing, and neither does one that reads a
    /// parameter whose type is one, since the lambda that gives it has an error: of the call's one function its error is the one reported (E1),
    /// and of one among several the function does not fit (assumed). False where two lambdas give one type parameter two types.
    /// </summary>
    private bool InferResults(Candidate candidate, List<Pre> pres, Dictionary<TypeParameterSymbol, KurzType> map, HashSet<TypeParameterSymbol> erred, HashSet<TypeParameterSymbol> differing, HashSet<int> read, bool only)
    {
        var literal = new Dictionary<TypeParameterSymbol, List<KurzType>>();
        while (true)
        {
            var given = new Dictionary<TypeParameterSymbol, List<KurzType>>();
            var before = read.Count;
            candidate.Written = WrittenArguments(candidate, pres); // T19, T33 (issue K1095): what the arguments and the bodies read so far give
            foreach (var (i, lambda, function) in Lambdas(candidate, pres))
            {
                if (read.Contains(i) || !Open(candidate, map, function.Result) || function.Parameters.Any(p => Open(candidate, map, p)))
                {
                    continue;
                }

                read.Add(i);
                var slot = Types.Substitute(function.Result, OpenApart(candidate, map));
                GiveText(lambda, LambdaText(candidate, candidate.Slots[candidate.Binding[i]], map)); // T19, T33 (issue K1095)
                var (body, errors) = LambdaGives(lambda, function.Parameters.Select(p => Types.Substitute(p, map)).ToList(), slot, function);
                if (One(body.Texts) is { } text)
                {
                    Unify(function.Result, text, candidate.GivenTexts);
                }
                var own = new Dictionary<TypeParameterSymbol, List<KurzType>>();
                var ownLiterals = new Dictionary<TypeParameterSymbol, List<KurzType>>();
                var led = new HashSet<TypeParameterSymbol>(); // those whose first `return` gives a literal
                foreach (var (type, isLiteral) in body.Given)
                {
                    Gather(candidate, map, isLiteral ? ownLiterals : own, slot, type, apart: true);
                    led.UnionWith(ownLiterals.Keys.Where(p => !own.ContainsKey(p)));
                }

                foreach (var p in candidate.TypeParameters.Where(p => !map.ContainsKey(p) && !differing.Contains(p) && Types.Mentions(function.Result, p)))
                {
                    // F7: a `return` whose type differs from the first one's is the error of its line, which the lambda's reading reports
                    if (own.TryGetValue(p, out var types) && (Common(types) ?? types[0]) is var common && (!led.Contains(p) || TakesType(ownLiterals[p][0], common)))
                    {
                        Gather(candidate, map, given, new TypeParameterType(p), common);
                    }
                    else if (ownLiterals.TryGetValue(p, out var literals))
                    {
                        Gather(candidate, map, literal, new TypeParameterType(p), CommonLiteral(literals) ?? literals[0]);
                    }
                    else if (only && errors.Count > 0)
                    {
                        erred.Add(p);
                        candidate.Unreadable[i] = errors;
                    }
                    else if (only && body is { Null: { } none, Given.Count: 0 } && Types.NullableIn(slot) is null)
                    {
                        // E1, N6 (issue K1126): a body that gives a `null` alone where the result it stands for takes none has the one error of its
                        // `null`, as an argument `null` has
                        erred.Add(p);
                        Push(drops: true);
                        _ = CheckExpression(none, null);
                        candidate.Unreadable[i] = Pop(commit: false);
                    }
                    else if (only && candidate.TypeParameters.Any(q => map.TryGetValue(q, out var bound) && Types.IsError(bound) && function.Parameters.Any(x => Types.Mentions(x, q))))
                    {
                        erred.Add(p);
                    }
                }
            }

            if (read.Count > before)
            {
                if (!Settle(candidate, map, given, Common))
                {
                    return false;
                }

                continue;
            }

            var left = literal.Where(l => !map.ContainsKey(l.Key)).ToList();
            if (left.Count == 0)
            {
                return true;
            }

            var free = left.Where(l => !Lambdas(candidate, pres).Any(x => !read.Contains(x.Argument) && Types.Mentions(x.Function.Result, l.Key))).ToList();
            if (!Settle(candidate, map, (free.Count > 0 ? free : left).ToDictionary(), CommonLiteral))
            {
                return false;
            }
        }
    }

    /// <summary>
    /// T27, F7: whether a literal of the type <paramref name="literal"/> takes the type of a value: an integer takes that of every number, whose
    /// reading says where it does not fit (L17), one with a fraction that of every number but an integer, and any other the type it goes to; a
    /// type that may be <c>null</c> as the one under it (N1).
    /// </summary>
    private static bool TakesType(KurzType literal, KurzType type)
    {
        var held = Types.NonNull(type) ?? type;
        return (Types.IsNumber(literal) && Types.IsNumber(held) && (Types.IsInteger(literal) || !Types.IsInteger(held))) || Types.Assignable(literal, type);
    }

    /// <summary>T27: the type that literals alone have together (<see cref="LiteralCommon"/>), null for none.</summary>
    private static KurzType? CommonLiteral(List<KurzType> types) => types.Skip(1).Aggregate((KurzType?)types[0], (a, b) => a is null ? null : LiteralCommon(a, b));

    /// <summary>
    /// What the body of a lambda gives where the call around it infers its result's type (<see cref="InferResults"/>): <paramref name="slot"/>
    /// is the result its parameter's type writes, whose cases after the first can leave the body (O3), <paramref name="function"/> that type, whose
    /// word <c>move</c> a parameter of the lambda takes (U12, issue K1106), and <see cref="Given"/> the type of each value the body gives, with
    /// whether it is of literals alone.
    /// </summary>
    private sealed class BodyResults(KurzType slot, FunctionType function)
    {
        public KurzType Slot { get; } = slot;

        public FunctionType Function { get; } = function;

        public List<(KurzType Type, bool Literal)> Given { get; } = [];

        /// <summary>T19, T33 (issue K1095): in a copy, the type of each value as the function's text writes it, null for one it writes none of.</summary>
        public List<KurzType?> Texts { get; } = [];

        /// <summary>The first <c>null</c> the body gives, which has no type of its own (N6); null where it gives none.</summary>
        public Expression? Null { get; set; }
    }

    /// <summary>T27 with F7: a value the body of a lambda gives, for <see cref="BodyResults"/>: of a call with cases its success (O4), and nothing of a <c>null</c>, which has no type of its own (N6), and of a call without a value.</summary>
    private void Gives(Expression value, BodyResults results)
    {
        if (Unwrap(value) is NullLiteral)
        {
            results.Null ??= value;
            return;
        }

        var call = Unwrap(value) is CallExpression;
        var typed = CheckExpression(value, null, keepCases: call);
        var type = call && Types.Outcomes(typed.Type) is { } u ? u.Success : typed.Type;
        if (!typed.IsError && !Types.IsVoid(type))
        {
            results.Given.Add((type, IsLiteralOnly(value)));
            results.Texts.Add(View(value, type));
        }
    }

    /// <summary> T27: whether a literal stands in a position of <paramref name="p"/>: a parameter that is <paramref name="p"/> itself, or, O4, a
    /// union of <paramref name="p"/> and types none of which is the literal's own, <c>5</c> in <c>T | string</c>; a literal of a case the union
    /// names, <c>"a"</c> there, gives <paramref name="p"/> nothing, as a variable of its type does (assumed, section
    /// 5).
    /// </summary>
    private static bool LiteralPosition(KurzType slot, TypeParameterSymbol p, Pre pre) => slot switch
    {
        TypeParameterType tp => ReferenceEquals(tp.Symbol, p),
        UnionType u when Types.NullableSuccess(u) is { } success => LiteralPosition(success, p, pre), // D9: the literal is the success
        UnionType u => u.Cases.Count(c => c is TypeParameterType) == 1
            && u.Cases.Any(c => c is TypeParameterType tp && ReferenceEquals(tp.Symbol, p))
            && (pre.Typed.IsError || !u.Cases.Any(c => Types.Same(c, pre.Typed.Type))),
        _ => false,
    };

    /// <summary>T27: the list type that a list literal stands for in a position: the position itself, or the one case of a union that is a list, <c>List&lt;T&gt;?</c>.</summary>
    private static ListType? ListIn(KurzType slot) => slot switch
    {
        ListType l => l,
        UnionType { Named: null } u when u.Cases.Count(c => c is ListType) == 1 => (ListType)u.Cases.First(c => c is ListType),
        _ => null,
    };

    /// <summary>
    /// M11 with T27: a list literal whose items are literals alone, <c>[1, 2]</c>, in a parameter of a list of a type parameter,
    /// <c>List&lt;T&gt;</c>: the parameter and the type its items give, which count as literal arguments of it; null for any other argument.
    /// </summary>
    private static (TypeParameterSymbol Parameter, KurzType Item)? LiteralItems(Pre pre, KurzType slot) =>
        pre.ListLiteral && !pre.Typed.IsError && pre.Typed.Type is ListType own && ListIn(slot) is { Element: TypeParameterType tp }
            && Unwrap(pre.Argument.Value) is ListLiteral { Items.Count: > 0 } l && l.Items.All(IsLiteralOnly)
            ? (tp.Symbol, own.Element)
            : null;

    /// <summary>The type two literal arguments of one type parameter fix together: the type the constant expression of them would have (L10, L17, T18, T23).</summary>
    private static KurzType? LiteralCommon(KurzType a, KurzType b)
    {
        if (a is not PrimitiveType pa || b is not PrimitiveType pb)
        {
            return Types.Same(a, b) ? a : null;
        }

        if (Types.IsInteger(pa) && Types.IsInteger(pb))
        {
            return Types.CommonInteger(pa, pb);
        }

        if (Types.IsDecimal(pa) || Types.IsDecimal(pb))
        {
            // T23: an integer literal beside a decimal takes decimal; a floating-point literal beside one meets no type (T18)
            return (Types.IsInteger(pa) || Types.IsDecimal(pa)) && (Types.IsInteger(pb) || Types.IsDecimal(pb)) ? Types.Decimal : null;
        }

        if (Types.IsNumber(pa) && Types.IsNumber(pb))
        {
            return pa.Kind == Primitive.Double || pb.Kind == Primitive.Double ? Types.Double : Types.Float;
        }

        return Types.Same(pa, pb) ? pa : null;
    }

    /// <summary>The map under which a position is read for <paramref name="p"/> alone: every other type parameter of the candidate is
    /// bound to the error type, which <see cref="Unify"/> lets meet any part, and <paramref name="p"/> is left open. So
    /// <see cref="Unify"/> reaches every occurrence of <paramref name="p"/>, and the position fails under it only where those occurrences
    /// disagree. <see cref="Infer"/> asks only where no first occurrence differs from the type an argument before bound, so a failure
    /// there is where the position contradicts itself; <see cref="GivingNothing"/> asks whether an argument gives <paramref name="p"/> a
    /// type.</summary>
    private static Dictionary<TypeParameterSymbol, KurzType> Alone(Candidate candidate, TypeParameterSymbol p) =>
        candidate.TypeParameters.Where(q => !ReferenceEquals(q, p)).ToDictionary(q => q, _ => (KurzType)Types.Error);

    /// <summary>Binds the type parameters inside a list, data or function type to the parts of the argument's type; a part bound already has to be the same (T27).</summary>
    private static bool Unify(KurzType parameter, KurzType argument, Dictionary<TypeParameterSymbol, KurzType> map)
    {
        switch (parameter)
        {
            case TypeParameterType p:
                if (Types.IsError(argument))
                {
                    return true; // an argument the checker could not type fixes nothing and contradicts nothing (E1)
                }

                if (p.Symbol.FieldOf is not null)
                {
                    return true; // T33: `V.FieldType<A>` follows from `V`, which no field's type gives, since many types can have a field of it
                }

                if (map.TryGetValue(p.Symbol, out var bound))
                {
                    return Types.Same(bound, argument) || Types.IsError(bound);
                }

                map[p.Symbol] = argument;
                return true;
            case ListType l when argument is ListType la:
                return Unify(l.Element, la.Element, map);
            case MapType m when argument is MapType ma:
                return Unify(m.Key, ma.Key, map) && Unify(m.Value, ma.Value, map);
            case DataType d when argument is DataType da && ReferenceEquals(d.Symbol, da.Symbol):
                return d.TypeArguments.Zip(da.TypeArguments).All(pair => Unify(pair.First, pair.Second, map));
            case ClassType { Symbol: var c } when argument is ClassType { Symbol: var ca } && SameGenericClass(c, ca):
                return Types.ClassArguments(c).Zip(Types.ClassArguments(ca)).All(pair => Unify(pair.First, pair.Second, map)); // T19: as a data type's
            case ActorType { Symbol: var c } when argument is ActorType { Symbol: var ca } && SameGenericClass(c, ca):
                return Types.ClassArguments(c).Zip(Types.ClassArguments(ca)).All(pair => Unify(pair.First, pair.Second, map));
            case FunctionType f when argument is FunctionType fa && f.Parameters.Count == fa.Parameters.Count:
                return f.Parameters.Zip(fa.Parameters).All(pair => Unify(pair.First, pair.Second, map)) && Unify(f.Result, fa.Result, map);
            case UnionType u when Types.NullableSuccess(u) is { } success:
                // D9 with O4: `T? | E` takes the success of a union beside other cases for its `T?`, and those cases for the others; a union that
                // is nullable itself, and any other value, is the success
                return argument is UnionType { Named: null } list && Types.NonNull(list) is null
                    ? Unify(success, list.Cases[0], map) && Unify(Types.Union(u.Cases.Skip(1)), Types.Union(list.Cases.Skip(1)), map)
                    : Unify(success, argument, map);
            case UnionType { Named: null } u when !u.Cases.Any(c => c is TypeParameterType):
                {
                    // T27 (issue 45): a union that holds a type parameter inside of a case alone, `List<V>?` or `List<V> | Missing`: each
                    // case of the argument is read through the case the union writes alike, which gives a type where the function calls itself
                    // with its own `List<V>?`, else through the first case of its shape that holds one
                    IEnumerable<KurzType> cases = argument is UnionType { Named: null } ua ? ua.Cases : [argument];
                    return cases.All(c => (u.Cases.FirstOrDefault(w => Types.Same(w, c)) ?? u.Cases.FirstOrDefault(w => HoldsParameter(w) && SameShape(w, c)))
                        is not { } shaped || Unify(shaped, c, map));
                }
            case UnionType u when u.Cases.Count(c => c is TypeParameterType) == 1:
                {
                    // O4: in `T | NotFound` the type parameter takes the cases of the argument the union does not name: of a call that keeps
                    // its cases its success alone, which Infer passes here, of any other argument its own type less the named cases; a case
                    // of the argument whose shape another case of the union has, a case that holds the type parameter, is read through that
                    // case first (every shape read here, assumed, section 5)
                    var bare = (TypeParameterType)u.Cases.First(c => c is TypeParameterType);
                    IEnumerable<KurzType> cases = argument is UnionType { Named: null } ua ? ua.Cases : [argument]; // D23: a named union is one value
                    var rest = new List<KurzType>();
                    foreach (var c in cases)
                    {
                        // a case the union writes alike holds a type parameter where the function calls itself with its own `V | Missing`: it gives that type
                        var same = u.Cases.FirstOrDefault(w => Types.Same(w, c));
                        if (same is not null && !HoldsParameter(same))
                        {
                            continue;
                        }

                        var shaped = same is not null
                            ? same is TypeParameterType ? null : same
                            : u.Cases.FirstOrDefault(w => w is not TypeParameterType && Types.Mentions(w, bare.Symbol) && SameShape(w, c));
                        if (shaped is null)
                        {
                            rest.Add(c);
                        }
                        else if (!Unify(shaped, c, map))
                        {
                            return false;
                        }
                    }

                    return rest.Count == 0 || Unify(bare, rest.Count == 1 ? rest[0] : new UnionType(rest), map);
                }
            default:
                return true; // nothing to bind here; whether the types fit is the fit's question
        }
    }

    /// <summary>T19: whether two classes are the same generic class, each as declared or an instance of it, whose type arguments <see cref="Unify"/> reads.</summary>
    private static bool SameGenericClass(ClassSymbol a, ClassSymbol b) => ReferenceEquals(a.Declared, b.Declared) && a.Declared.IsGeneric;

    /// <summary>T27: whether a type of a shape <see cref="SameShape"/> knows holds a type parameter at any depth.</summary>
    private static bool HoldsParameter(KurzType type) => type switch
    {
        TypeParameterType => true,
        ListType l => HoldsParameter(l.Element),
        MapType m => HoldsParameter(m.Key) || HoldsParameter(m.Value),
        DataType d => d.TypeArguments.Any(HoldsParameter),
        ClassType c => Types.ClassArguments(c.Symbol).Any(HoldsParameter),
        ActorType c => Types.ClassArguments(c.Symbol).Any(HoldsParameter),
        UnionType { Named: null } u => u.Cases.Any(HoldsParameter), // D22: a named union holds none
        FunctionType f => f.Parameters.Any(HoldsParameter) || HoldsParameter(f.Result),
        _ => false,
    };

    /// <summary>O4 with T27: whether an argument's case has the shape of a written case, the shapes <see cref="Unify"/> reads inside a type (assumed, section 5).</summary>
    private static bool SameShape(KurzType written, KurzType argument) => (written, argument) switch
    {
        (ListType, ListType) => true,
        (MapType, MapType) => true,
        (DataType d, DataType da) => ReferenceEquals(d.Symbol, da.Symbol),
        (ClassType c, ClassType ca) => SameGenericClass(c.Symbol, ca.Symbol), // T19
        (ActorType c, ActorType ca) => SameGenericClass(c.Symbol, ca.Symbol),
        (FunctionType f, FunctionType fa) => f.Parameters.Count == fa.Parameters.Count,
        _ => false,
    };

    /// <summary>
    /// F13, F14: whether every argument fits its parameter by its own type, and whether all do exactly.
    /// A literal argument of an overloaded function has its own type for the pick (F14: `Show(4)` fits
    /// `Show(long)` and not `Show(short)`); where the function is not overloaded, or the position is
    /// generic, the parameter's type reaches the literal (L17, T27) and the literal fits when it is read
    /// under that type without an error. A <c>mut</c> parameter takes an argument of its own type only:
    /// the callee writes a value of the parameter's type back into the variable (M7).
    /// </summary>
    private void Fit(Candidate candidate, List<Pre> pres, bool only)
    {
        var exact = !candidate.DefaultUsed;
        for (var i = 0; i < pres.Count; i++)
        {
            var pre = pres[i];
            var slot = candidate.Slots[candidate.Binding[i]];
            var type = Types.Substitute(slot.Type, candidate.Map);
            if (Types.LateNullable(type) is not null)
            {
                continue; // the call says that the build does not read it, where this function is picked
            }

            if (pre.Lambda is not null)
            {
                if (!Types.IsError(type) && !((Types.NonNull(type) ?? type) switch
                {
                    FunctionType f => f.Parameters.Count == pre.Lambda.Parameters.Count,
                    UnionType u => FitsCase(pre.Lambda, u, only),
                    _ => false,
                }))
                {
                    candidate.Misfit ??= (i, type);
                }

                exact &= (Types.NonNull(type) ?? type) is not UnionType; // the lambda's own type, a case, becomes the union's: a function that takes that type fits exactly (F13)
                continue;
            }

            if (pre.ListLiteral)
            {
                // M11: the literal takes the parameter's type, as a literal does (L17): where the function is the call's one, what does
                // not fit is the literal's own error, reported by Commit at its item; among several, a literal whose items do not fit
                // the parameter's type is a misfit, so that the function whose parameter they fit is picked (F13)
                if (!only)
                {
                    Push();
                    var under = UnderType(pre, type);
                    var errors = Pop(commit: false).FindAll(Fails);
                    if (errors.Count > 0 || under.IsError || !Types.Assignable(under.Type, type))
                    {
                        candidate.Misfit ??= (i, type);
                    }
                }

                exact &= ItemsExact(pre, type);
                continue;
            }

            if (pre.Typed.IsError || (pre.Sides is not null && only))
            {
                continue; // T40: the call's one function gives the values its parameter's type, and one that does not fit it is its own error, which Commit reports
            }

            if (pre.LiteralOnly && (slot.GenericPosition || only) && Types.IsNumber(type) && Types.IsNumber(pre.Typed.Type))
            {
                // the literal takes the parameter's type: it fits, and a value it cannot hold there (`300` as a `byte`, `1.5` as an `int`) is
                // the error of the literal under that type, reported by Commit at the argument (L17, T6); only a literal that keeps its own type
                // there and does not widen into the parameter's is a misfit
                Push();
                var under = CheckExpression(pre.Argument.Value, type);
                var errors = Pop(commit: false).FindAll(Fails);
                if (errors.Count == 0 && !under.IsError && !Types.Assignable(under.Type, type))
                {
                    candidate.Misfit ??= (i, type);
                }

                exact &= Types.Same(pre.Typed.Type, type);
                continue;
            }

            var own = SecretTaken(slot, ArgumentType(candidate, pres, i));
            if (!(slot.Mut ? Types.Same(own, type) : Types.Assignable(own, type)))
            {
                candidate.Misfit ??= (i, type);
            }

            exact &= Types.Same(own, type);
        }

        candidate.Exact = exact;
    }

    /// <summary>
    /// F7 with D9: whether a lambda fits a union by a type of its own, which it has where each of its parameters has a written type, as it
    /// does in a declaration and a <c>return</c> (issue K996). Where the function is the call's one, a case of a function type with as many
    /// parameters is enough, since <see cref="Commit"/> reports a type that is no case; among several, the lambda is read for the pick
    /// with what that reports kept back, and one whose body has an error of its own fits by its parameters' types (E1). A case that is a
    /// union gives its own cases (D24).
    /// </summary>
    private bool FitsCase(LambdaExpression lambda, UnionType union, bool only)
    {
        var cases = lambda.Parameters.Any(p => p.Type is null) ? [] : FunctionCases(union);
        if (!cases.Any(f => f.Parameters.Count == lambda.Parameters.Count))
        {
            return false;
        }

        if (only)
        {
            return true;
        }

        Push(drops: true);
        var parameters = lambda.Parameters.Select(p => Resolve(p.Type!)).ToList();
        Pop(commit: false);
        var own = LambdaOwn(lambda, parameters);
        return own.IsError
            ? cases.Any(f => f.Parameters.Count == parameters.Count && f.Parameters.Zip(parameters).All(p => Types.IsError(p.Second) || Types.Same(p.First, p.Second)))
            : Types.Assignable(own.Type, union);
    }

    /// <summary>
    /// The function types among the cases of a union and of the unions that are its cases, each of which a lambda of that type is a value of
    /// (D9). Each named union (D22) is read once, however many of the others list it.
    /// </summary>
    private static List<FunctionType> FunctionCases(UnionType union)
    {
        var found = new List<FunctionType>();
        var met = new HashSet<UnionSymbol>();
        var open = new Queue<UnionType>([union]);
        while (open.TryDequeue(out var one))
        {
            if (one.Named is { } named && !met.Add(named))
            {
                continue;
            }

            foreach (var c in one.Cases)
            {
                switch (Types.NonNull(c) ?? c)
                {
                    case FunctionType f:
                        found.Add(f);
                        break;
                    case UnionType u:
                        open.Enqueue(u);
                        break;
                }
            }
        }

        return found;
    }

    /// <summary> F13 with F7: of the functions a call with a lambda fits by the count of the lambda's parameters, those whose function type its body fits too, <c>() => 5</c> no <c>() => void</c>,
    /// and of two that differ in nothing but the lambda's result the one whose result is a value, as C# picks them (assumed). A body is read once for each function type its place has among the
    /// functions, its values once more (<see cref="Collect"/>), and only where the functions differ there. <paramref name="open"/> where a body fits none of them and has an error of its
    /// own, one without a function type or the same one under each, which is the one reported (E1).
    /// </summary>
    private List<Candidate> ByBodies(List<Candidate> fitting, List<Pre> pres, out bool open)
    {
        open = false;
        var near = new Dictionary<(Candidate, int), int>();
        for (var i = 0; i < pres.Count; i++)
        {
            if (pres[i].Lambda is not { } lambda || !Differ(fitting, i))
            {
                continue;
            }

            var read = new List<(FunctionType Type, bool Fits, int Near, List<Diagnostic> Errors)>();
            foreach (var x in fitting)
            {
                if (FunctionAt(x, i) is not { } type)
                {
                    continue; // a union, whose case the lambda was read for (FitsCase)
                }

                var at = read.FindIndex(r => Types.Same(r.Type, type));
                if (at < 0)
                {
                    at = read.Count;
                    var (fits, nearness) = ReadUnder(lambda, type, out var errors);
                    read.Add((type, fits, nearness, errors));
                }

                if (!read[at].Fits)
                {
                    x.Misfit = (i, type);
                }

                near[(x, i)] = read[at].Near;
            }

            fitting = fitting.Where(x => x.Fits).ToList();
            if (fitting.Count == 0)
            {
                Push(drops: true);
                CheckArgumentLoosely(lambda); // as the call reads it once no function is picked
                open = Pop(commit: false).Exists(Fails);
                foreach (var d in read.Count > 0 && !open && read.All(r => r.Errors.Count > 0 && r.Errors[0].Equals(read[0].Errors[0])) ? read[0].Errors.Where(d => read.All(r => r.Errors.Contains(d))).ToList() : [])
                {
                    Add(d); // the error a body meets first under each function, with what else each of them has
                    open = true;
                }

                return fitting;
            }
        }

        fitting = fitting.Where(x => !fitting.Any(y => TakesTheValue(y, x, pres))).ToList();

        // of several that fit exactly by the other arguments, the one that no other is nearer to what a body gives; none where two lambdas differ in it
        var exact = fitting.Where(x => x.Exact).ToList();
        var nearest = exact.Where(x => near.Where(n => ReferenceEquals(n.Key.Item1, x)).All(n => exact.All(y => near.GetValueOrDefault((y, n.Key.Item2), n.Value) <= n.Value))).ToList();
        foreach (var x in exact.Where(x => nearest.Count > 0 && !nearest.Contains(x)))
        {
            x.Exact = false;
        }

        return fitting;
    }

    /// <summary>The type of the parameter that the argument at <paramref name="i"/> lands on, with the type arguments put in.</summary>
    private static KurzType TypeAt(Candidate candidate, int i) => Types.Substitute(candidate.Slots[candidate.Binding[i]].Type, candidate.Map);

    /// <summary>The function type of that parameter, without its <c>null</c>; null where it is none.</summary>
    private static FunctionType? FunctionAt(Candidate candidate, int i) => (Types.NonNull(TypeAt(candidate, i)) ?? TypeAt(candidate, i)) as FunctionType;

    /// <summary>Whether two of the functions have another type where the argument at <paramref name="i"/> lands.</summary>
    private static bool Differ(List<Candidate> fitting, int i) => fitting.Skip(1).Any(x => !Types.Same(TypeAt(x, i), TypeAt(fitting[0], i)));

    /// <summary>F13: the list <see cref="CheckLambda"/> puts the types of the values its body gives into, set by <see cref="ReadUnder"/> alone.</summary>
    private BodyResults? pickReads;

    /// <summary> F13 with F14: whether a lambda builds with no error under a function type of an overload, and how near what its body gives is to the type's result: 2 where each value is of
    /// the result's type itself, or of its success case where the result has error cases, read without that type around it, 1 where each widens to it so, and 0 where one, a literal or a
    /// list of them, is of the result's type only because the result asks for it, so that <c>() => 5</c> picks <c>() => int</c> before <c>() => long</c> and that before <c>() => short</c>
    /// (assumed).
    /// </summary>
    private (bool Fits, int Near) ReadUnder(LambdaExpression lambda, FunctionType type, out List<Diagnostic> errors)
    {
        var body = pickReads = new BodyResults(type.Result, type);
        Push(drops: true);
        var typed = CheckExpression(lambda, type);
        errors = Pop(commit: false).FindAll(Fails);
        var fits = errors.Count == 0 && !typed.IsError && Types.Assignable(typed.Type, type);
        pickReads = null;
        var success = Types.Outcomes(type.Result)?.Success ?? type.Result;
        return (fits, body.Given.All(g => Types.Same(g.Type, success) || Types.Same(g.Type, type.Result)) ? 2 : body.Given.All(g => Types.Assignable(g.Type, type.Result)) ? 1 : 0);
    }

    /// <summary>F13: puts the type that a value of the body of a lambda has on its own, a literal's among them (F14), where <see cref="ReadUnder"/> reads it.</summary>
    private void Collect(Expression value)
    {
        if (frame.Gave is { } gave)
        {
            Push(drops: true);
            Gives(value, gave);
            Pop(commit: false);
        }
    }

    /// <summary> F13: whether <paramref name="value"/> takes a value of a lambda where <paramref name="none"/> takes none and the two differ in
    /// nothing else an argument lands on, so that no other argument prefers <paramref name="none"/> (assumed).
    /// </summary>
    private static bool TakesTheValue(Candidate value, Candidate none, List<Pre> pres)
    {
        if (value.DefaultUsed && !none.DefaultUsed)
        {
            return false;
        }

        var takes = false;
        for (var i = 0; i < pres.Count; i++)
        {
            if (Types.Same(TypeAt(value, i), TypeAt(none, i)))
            {
                continue;
            }

            if (pres[i].Lambda is null || FunctionAt(value, i) is not { } gives || FunctionAt(none, i) is not { } drops
                || SuccessIsVoid(gives.Result) || !SuccessIsVoid(drops.Result) || !gives.Parameters.Zip(drops.Parameters).All(p => Types.Same(p.First, p.Second)))
            {
                return false;
            }

            takes = true;
        }

        return takes;
    }

    /// <summary>
    /// F13 with F14: a call of a name with more than one function that fits none of them is <c>argument-mismatch</c> at the
    /// call's first line, the line E1 gives an error of the whole construct (the record's reading), with a
    /// line of the message per function and why it does not fit. A call of one function, a constructor or a function value
    /// reports its own error: its binding error, its <c>cannot-infer</c>, or the misfit of its first argument that does not
    /// fit, at that argument's line.
    /// </summary>
    private void ReportNoFit(List<Candidate> candidates, CallExpression c, List<Pre> pres)
    {
        if (candidates.Count > 1)
        {
            var reasons = candidates.Select(x => x.Form is { } form ? $"  `{form}`: {WhyNot(x, pres)}" : $"  `{Signature(x.Function!)}` at {DeclaredAt(x.Function!.Line, x.Function.Declaration is { } d && std is not null && std.model.HasFunction(d))}: {WhyNot(x, pres)}");
            var named = candidates[0].Function is { } f ? $"the functions named `{f.Name}`" : $"the forms of `{(c.Callee is NameExpression type ? type.Name : ((MemberAccess)c.Callee).Member)}`"; // X15: a constructor's forms, `TextBuilder`'s
            Report(ErrorIds.ArgumentMismatch, c.Line, $"the call fits none of {named} (F13):\n{string.Join("\n", reasons)}");
            return;
        }

        var bound = candidates.FirstOrDefault(x => x.BindingError is null);
        if (bound is null)
        {
            Report(candidates[0].BindingErrorId, c.Line, candidates[0].BindingError!);
            return;
        }

        if (bound.CannotInfer)
        {
            Report(ErrorIds.CannotInfer, c.Line, bound.CannotInferText ?? $"the type arguments are neither written nor inferable from the arguments{GivesNothing(bound, pres)} (T27)");
            return;
        }

        if (bound.Unmet is { } unmet)
        {
            ReportUnmet(unmet, c.Line, bound.Function?.FullName ?? bound.Of!); // T19: at the line of the call
            return;
        }

        var (index, parameter) = bound.Misfit!.Value;
        var pre = pres[index];
        var own = ArgumentType(bound, pres, index);
        if (pre.Lambda is null && bound.Slots[bound.Binding[index]].Mut && Types.Assignable(Types.NonNull(own) ?? own, parameter))
        {
            // a nullable variable among them, which no check makes a variable of the parameter's type (N7)
            Report(ErrorIds.TypeMismatch, pre.Argument.Line, $"{Types.A(own)} passed as `mut` where a `mut {parameter}` is required: a `mut` parameter takes a variable of its own type, since the callee writes {Types.A(parameter)} back into it (M7, T1)");
            return;
        }

        if (pre.Lambda is not null)
        {
            Report(ErrorIds.TypeMismatch, pre.Argument.Line, $"a lambda where {Types.A(parameter)} is required (T1)");
            return;
        }

        ReportMismatch(own, parameter, pre.Argument.Line, $"{Types.A(own)} where {Types.A(parameter)} is required{LambdaAtTheCall(c, pre.Argument, own, parameter)}");
    }

    /// <summary> T1 with F11 and O10: the hint for a function value whose result is <c>void</c>, passed by its name where a function
    /// type whose result's first case is <c>void</c> is required, <c>Run(say)</c> for a <c>() => void</c> where a <c>() => void |
    /// Oops</c> is: the lambda written at the call fits, <c>Run(() => say())</c>. Its parameters take the first names nothing here
    /// takes (V9), the call's other arguments are written as a default is (F13), and <c>...</c> stands for a callee or type arguments
    /// of another form (assumed).
    /// </summary>
    private string LambdaAtTheCall(CallExpression c, Argument argument, KurzType own, KurzType parameter)
    {
        if (argument.Value is not NameExpression name || own is not FunctionType from || !Types.IsVoid(from.Result)
            || (Types.NonNull(parameter) ?? parameter) is not FunctionType to || !SuccessIsVoid(to.Result) || to.Parameters.Count != from.Parameters.Count
            || to.Parameters.Where((p, i) => !Types.Assignable(p, from.Parameters[i])).Any() || !c.Arguments.Any(a => ReferenceEquals(a, argument)))
        {
            return "";
        }

        var names = FreeNames(to.Parameters.Count);
        var lambda = $"{(names.Count == 1 ? names[0] : $"({string.Join(", ", names)})")} => {name.Name}({string.Join(", ", names)})";
        var arguments = c.Arguments.Select(a => $"{(a.Name is null ? "" : a.Name + ": ")}{(a.Mut ? "mut " : "")}{(ReferenceEquals(a, argument) ? lambda : DefaultText(a.Value))}");
        return $"; write a lambda at the call: `{CalleeText(c.Callee)}{(c.TypeArguments.Count > 0 ? "<...>" : "")}({string.Join(", ", arguments)})`";
    }

    private static readonly string[] FirstNames = ["x", "y", "z"];

    /// <summary>The names of <paramref name="count"/> lambda parameters that no variable or declaration here takes (V9, F16): <c>x</c>, <c>y</c>, <c>z</c>, then <c>x1</c>, <c>x2</c> and on.</summary>
    private List<string> FreeNames(int count) =>
        FirstNames.Concat(Enumerable.Range(1, int.MaxValue - 1).Select(i => $"x{i}"))
            .Where(n => Lookup(n, capture: false).Variable is null && !IsDeclaredName(n) && frame.Reserved?.Contains(n) != true).Take(count).ToList();

    /// <summary>A callee for a message: a name or a member of one, <c>HttpResponse.Stream</c>; <c>...</c> for another form.</summary>
    private static string CalleeText(Expression e) => e switch
    {
        NameExpression n => n.Name,
        MemberAccess m => $"{CalleeText(m.Target)}{(m.Conditional ? "?." : ".")}{m.Member}",
        _ => "...",
    };

    /// <summary>A function as its declaration writes it, for a message: <c>void Show(int n)</c>, each default after its parameter (<c>int b = 0</c>).</summary>
    private static string Signature(FunctionSymbol f)
    {
        var typeParameters = f.TypeParameters.Count == 0 ? "" : $"<{string.Join(", ", f.TypeParameters.Select(p => p.Name))}>";
        var defaults = f.Declaration?.Parameters.Select(p => p.Default).ToList() ?? [];
        return $"{f.ReturnType} {f.Name}{typeParameters}({string.Join(", ", f.Parameters.Select((p, i) => $"{(p.Mut ? "mut " : "")}{p.Type} {p.Name}{(defaults.ElementAtOrDefault(i) is { } d ? " = " + DefaultText(d) : "")}"))})";
    }

    /// <summary>A default value for a message, from its tree: a literal, a name and the operators of a constant expression over them (F12); <c>...</c> for another form.</summary>
    private static string DefaultText(Expression e) => e switch
    {
        IntegerLiteral i => (i.Value.Radix == 16 ? "0x" : i.Value.Radix == 2 ? "0b" : "") + i.Value.Digits + i.Value.Suffix,
        RealLiteral r => r.Value.Text + r.Value.Suffix,
        UnitLiteral u => u.Value.Number + u.Value.Unit,
        BoolLiteral b => b.Value ? "true" : "false",
        CharLiteral c => System.Text.Rune.IsValid(c.CodePoint) ? Quoted(new System.Text.Rune(c.CodePoint).ToString(), '\'') : "...",
        StringLiteral { IsPlain: true } s => Quoted(string.Concat(s.Segments.Cast<TextSegment>().Select(t => t.Text)), '"'),
        NameExpression n => n.Name,
        ParenthesizedExpression p => $"({DefaultText(p.Inner)})",
        UnaryExpression u => Operator(u.Operator) + DefaultText(u.Operand),
        BinaryExpression b => $"{DefaultText(b.Left)} {Operator(b.Operator)} {DefaultText(b.Right)}",
        _ => "...",
    };

    /// <summary>A char or string default in its quotes, or <c>...</c> where the source writes it with an escape (L7, L16), so that the message keeps one line per function.</summary>
    private static string Quoted(string text, char quote) =>
        text.Any(ch => char.IsControl(ch) || ch == '\\' || ch == quote || (quote == '"' && ch == '{')) ? "..." : $"{quote}{text}{quote}";

    /// <summary>F13: why a function does not fit a call, as far as the checker knows it: its binding error (D11, T19), type arguments it cannot infer (T27), or its first argument that does not fit.</summary>
    private static string WhyNot(Candidate candidate, List<Pre> pres)
    {
        if (candidate.BindingError is not null)
        {
            return candidate.BindingError;
        }

        if (candidate.CannotInfer)
        {
            return $"its type arguments are neither written nor inferable from the arguments{GivesNothing(candidate, pres)} (T27)";
        }

        if (candidate.Unmet is { } unmet)
        {
            return UnmetText(unmet, candidate.Function?.FullName ?? candidate.Of!); // T19
        }

        var (index, parameter) = candidate.Misfit!.Value;
        var pre = pres[index];
        if (pre.Lambda is not null)
        {
            return $"argument {index + 1}, a lambda, does not fit {Types.A(parameter)} (F11)";
        }

        var own = ArgumentType(candidate, pres, index);
        if (candidate.Slots[candidate.Binding[index]].Mut && Types.Assignable(own, parameter))
        {
            return $"argument {index + 1}, {Types.A(own)}, is no variable of the type `{parameter}` that a `mut` parameter writes back into (M7)";
        }

        var why = Types.MismatchId(own, parameter) switch
        {
            ErrorIds.NarrowingConversion => "a narrowing conversion",
            ErrorIds.SignMix => "a type of the other signedness",
            ErrorIds.NullableUnchecked => "a nullable value without a check",
            _ => "a value of another type",
        };
        return $"argument {index + 1} is {Types.A(own)}{(pre.LiteralOnly ? ", the literal's own type for the pick (F14)," : "")} where {Types.A(parameter)} is required: {why} ({Types.MismatchRule(own, parameter)})";
    }

    /// <summary> T27: the clause of a <c>cannot-infer</c> that names the first argument whose type has no part where the type parameter that
    /// failed, <see cref="Candidate.Uninferred"/>, stands in its parameter, so that it gives that type parameter nothing, a <c>5</c> where a
    /// <c>List&lt;T&gt;</c> is required, or the two types its lambdas give it, or the lambda whose parameter waits for it; empty where every
    /// argument gives that type parameter a type, and the types differ or no argument stands in a position.
    /// </summary>
    private static string GivesNothing(Candidate candidate, List<Pre> pres)
    {
        if (candidate.Uninferred is not { } failed)
        {
            return "";
        }

        if (GivingNothing(candidate, pres, failed) is { } index)
        {
            return $": argument {index + 1} is {Types.A(ArgumentType(candidate, pres, index))} where {Types.A(candidate.Slots[candidate.Binding[index]].Type)} is required, and gives `{failed.Name}` nothing";
        }

        if (candidate.Differing is { } differing)
        {
            return $": the lambdas give `{failed.Name}` {Types.A(differing.One)} and {Types.A(differing.Other)}; write the type arguments";
        }

        // F7: a lambda whose parameter waits for the type parameter, `Twice(x => x)`, with the two ways out
        foreach (var (_, lambda, function) in candidate.Ungiven ? Lambdas(candidate, pres) : [])
        {
            if (lambda.Parameters.Zip(function.Parameters).FirstOrDefault(x => x.First.Type is null && Types.Mentions(x.Second, failed)).First is { } waiting)
            {
                return $": nothing gives `{failed.Name}`, which the lambda's parameter `{waiting.Name}` takes its type from; write the parameter's type or the type arguments";
            }
        }

        return "";
    }

    /// <summary>
    /// T27: the first argument whose type has no part where <paramref name="p"/> stands in its parameter, so that it gives
    /// <paramref name="p"/> nothing; null where every argument gives <paramref name="p"/> a type. A lambda (F11) and an argument with an
    /// error of its own (E1) are passed over: neither has a type to name.
    /// </summary>
    private static int? GivingNothing(Candidate candidate, List<Pre> pres, TypeParameterSymbol p)
    {
        for (var i = 0; i < pres.Count; i++)
        {
            var pre = pres[i];
            if (pre.Lambda is not null || pre.Typed.IsError)
            {
                continue; // a lambda has no type of its own before the pick (F11), and an argument the checker could not type gives nothing and fits (E1)
            }

            var slot = candidate.Slots[candidate.Binding[i]].Type;
            // read for `p` alone: another type parameter whose parts disagree would end `Unify` before it reaches `p`, and such an argument
            // still gives `p` its type, the `T` of a `Quad<U, U, T, T>` that a `Quad<int, string, int, string>` meets
            var found = Alone(candidate, p);
            Unify(slot, ArgumentType(candidate, pres, i), found);
            if (Types.Mentions(slot, p) && !found.ContainsKey(p))
            {
                return i;
            }
        }

        return null;
    }

    /// <summary> T27 with F11: whether a lambda stands where <paramref name="p"/> stands in its parameter and fits no function type that
    /// parameter could be, one where a <c>List&lt;T&gt;</c> is required or one with another count of parameters, as <see cref="Fit"/> reads
    /// it: such a lambda is wrong whatever <paramref name="p"/> is, so beside another argument's own error the <c>cannot-infer</c> stands,
    /// and it names no argument, since a lambda has no type of its own before the pick. A lambda that could fit, under a function type with
    /// as many parameters, leaves the own error alone (E1), and so does one under a type parameter, which can be a function type (assumed).
    /// </summary>
    private static bool FitsNoFunction(Candidate candidate, List<Pre> pres, TypeParameterSymbol p) => pres.Where((pre, i) => pre.Lambda is { } lambda
        && candidate.Slots[candidate.Binding[i]].Type is var slot && Types.Mentions(slot, p)
        && (Types.NonNull(slot) ?? slot) switch
        {
            FunctionType f => f.Parameters.Count != lambda.Parameters.Count,
            TypeParameterType => false,
            _ => true,
        }).Any();

    /// <summary>The picked candidate: literals and lambdas typed by their parameters (L17, F11), the <c>mut</c> markers checked (M7); false where an argument typed so does not fit its parameter.</summary>
    private bool Commit(Candidate candidate, List<Pre> pres)
    {
        var fits = true;
        var mutPaths = new List<string>();
        for (var i = 0; i < pres.Count; i++)
        {
            var pre = pres[i];
            if (pre.Unread)
            {
                continue;
            }

            var slot = candidate.Slots[candidate.Binding[i]];
            var type = Types.Substitute(slot.Type, candidate.Map);
            var a = pre.Argument;
            if (pre.Lambda is not null)
            {
                // E1, M11 (issue K1130): what its body reported stands where nothing gave its result a type, `() => []` alone, and not where another
                // lambda gave it one, under which it is read here
                var unreadable = candidate.Unreadable.GetValueOrDefault(i);
                if (unreadable is not null && !candidate.TypeParameters.Any(p => candidate.Map.TryGetValue(p, out var bound) && Types.IsError(bound) && Types.Mentions(((FunctionType)(Types.NonNull(slot.Type) ?? slot.Type)).Result, p)))
                {
                    unreadable = null;
                }

                if (unreadable is not null)
                {
                    Push();
                }

                GiveText(pre.Lambda, LambdaText(candidate, slot)); // T19, T33
                var typed = CheckExpression(a.Value, type);
                if (unreadable is not null && !Pop(commit: true).Exists(Fails))
                {
                    foreach (var d in unreadable)
                    {
                        Add(d); // a body that is an error only where nothing gives its type, `() => []` (M11, E1)
                    }
                }

                if (!typed.IsError && !Types.IsError(type) && !Types.Assignable(typed.Type, type))
                {
                    Report(ErrorIds.TypeMismatch, a.Line, $"{Types.A(typed.Type)} where {Types.A(type)} is required (F11, T1)");
                }
            }
            else if (pre.BySlot)
            {
                // a `null` on a type parameter that nothing inferred is chapter 4's `null`, which the checker does not read (N1); one on a
                // parameter whose type was an error carries none of its own (E1)
                var typed = CheckExpression(a.Value, Unwrap(a.Value) is NullLiteral && Types.IsError(type) && !Types.IsError(slot.Type) ? null : type);
                if (!typed.IsError && !Types.IsError(type) && !Types.Assignable(typed.Type, type))
                {
                    ReportMismatch(typed.Type, type, a.Line, $"{Types.A(typed.Type)} where {Types.A(type)} is required");
                }

                fits &= !typed.IsError; // a `null` or a function's name has no type of its own: the error of its reading under the parameter's type is its misfit (N6, F11)
            }
            else if (pre.ListLiteral && pre.Typed.IsError && Types.IsError(type))
            {
                foreach (var d in pre.Diagnostics)
                {
                    Add(d); // a literal its items do not type, on a parameter that nothing else typed: its own error, `[]`'s (E1)
                }
            }
            else if (pre.LiteralOnly || pre.ListLiteral)
            {
                GiveText(a.Value, LambdaText(candidate, slot)); // T19, T33 (issue K1095): a lambda among the items
                var typed = UnderType(pre, type);
                if (!typed.IsError && !Types.IsError(type) && !Types.Assignable(typed.Type, type))
                {
                    ReportMismatch(typed.Type, type, a.Line, $"{Types.A(typed.Type)} where {Types.A(type)} is required");
                    fits = false;
                }
                else if (typed.IsError && !pre.Typed.IsError)
                {
                    fits = false; // a literal its own type reads and the parameter's does not, `300` for a `byte`, which its reading reported (L17)
                }
            }
            else if (pre.Sides is not null && !Types.IsError(type) && (pre.Typed.IsError || !Types.Assignable(SecretTaken(slot, pre.Typed.Type), type)))
            {
                // T40 (issue K1184): the pick and the other arguments gave the parameter its type, which each value of the argument has to fit
                var typed = UnderSides(pre, type);
                if (!typed.IsError && !Types.Assignable(typed.Type, type))
                {
                    ReportMismatch(typed.Type, type, a.Line, $"{Types.A(typed.Type)} where {Types.A(type)} is required");
                    fits = false;
                }
                else if (typed.IsError && !pre.Typed.IsError)
                {
                    fits = false;
                }
            }
            else
            {
                foreach (var d in pre.Diagnostics)
                {
                    Add(d);
                }

                if (pre.Whole is not null)
                {
                    // O4, O2: the parameter keeps the cases or takes the success; an item whose success the list literal's own type took is the
                    // whole result here (UnderType)
                    Settle(a.Value, candidate.Keeps[i]);
                }

                fits &= !pre.UnderParameter || !pre.Diagnostics.Any(d => d.IsError); // T40, C9: a side or an arm that does not fit the parameter has its error there, as a literal under its type (L17)
            }

            if (slot.Mut && !a.Mut)
            {
                Report(ErrorIds.MutAtCall, a.Line, $"the parameter `{slot.Name}` is `mut`: the call writes `mut` before the argument (M7)");
            }
            else if (!slot.Mut && a.Mut)
            {
                Report(ErrorIds.MutAtCall, a.Line, $"the parameter `{slot.Name}` is not `mut`: no `mut` before the argument (M7)");
            }
            else if (slot.Mut)
            {
                MutArgument(a, mutPaths);
            }
        }

        // N9: a call among the arguments ended what a test showed of a path after `mut`, whose place is found once they ran; a value passed
        // twice has the error of M7 alone
        var once = !mutPaths.Where((path, i) => mutPaths.Take(i).Any(other => Overlaps(other, path))).Any();
        foreach (var a in pres.Select(p => p.Argument).Where(a => once && changes.ContainsKey(a) && PassesNull(a.Value)))
        {
            if (StepEnded(a.Value, a.Line, place: true))
            {
                break;
            }
        }

        return fits;
    }

    /// <summary>M7, M9: whether the path after <c>mut</c> starts at an item of a list or an entry of a map, which the checker does not read.</summary>
    private static bool IsElementPath(Expression value)
    {
        var root = Unwrap(value);
        while (root is MemberAccess { Conditional: false } m)
        {
            root = Unwrap(m.Target);
        }

        return root is IndexExpression;
    }

    /// <summary>
    /// M7: what stands after <c>mut</c> at a call is a <c>mut</c> variable or a path of data fields from
    /// one, and each path once: the same path twice, or a path and one it is a prefix of, would reach one
    /// value through two parameters; two fields of one variable are two values. A path through an index
    /// is not read (M9), and was refused before the pick.
    /// </summary>
    private void MutArgument(Argument a, List<string> paths)
    {
        var members = new List<MemberAccess>();
        var root = Unwrap(a.Value);
        while (root is MemberAccess { Conditional: false } m)
        {
            members.Insert(0, m);
            root = Unwrap(m.Target);
        }

        if (root is not NameExpression name || PassOf(name.Name) is not null) // T33: what `f` reads of a field is no place either
        {
            Report(ErrorIds.MutAtCall, a.Line, "after `mut` stands a `mut` variable or a path from one, not a call result or a literal (M7)");
            return;
        }

        var (variable, captured) = Lookup(name.Name);
        if (variable is null && members.Count == 0 && ImplicitField(name.Name) is { } field)
        {
            // M7, K7: a `mut` field of the instance, named alone in its method; one without `mut` is `mut-required`, as a variable is.
            // Inside a lambda it is passed too, through the reference to the instance the lambda holds (F11 with K2)
            if (!field.Mut)
            {
                Report(ErrorIds.MutRequired, a.Line, $"`{name.Name}` is a field without `mut` and cannot be passed as `mut` (M7, K1)");
            }
            else if (paths.Contains(name.Name))
            {
                Report(ErrorIds.MutAtCall, a.Line, $"`{name.Name}` is passed as `mut` twice (M7)");
            }

            paths.Add(name.Name);
            return;
        }

        if (variable is null && ImplicitProperty(name.Name))
        {
            // K7: a property named alone, or the root of a path, is a call's value and no place (the trap of a name without a variable)
            Report(ErrorIds.MutAtCall, a.Line, $"`{name.Name}` is a property, whose value is no place: after `mut` stands a `mut` variable or a path from one (M7, K7)");
            return;
        }

        if (variable is null && declaredNames.TryGetValue(name.Name, out var declaredName) && !IsMemberName(name.Name) && !declaredName.Refused)
        {
            // J17: a name a use at the top level declares has no `mut`, and a read gives its value, the trap of a name without a variable
            Report(ErrorIds.MutRequired, a.Line, $"`{name.Name}` is declared by a use of `{declaredName.Word}`, whose value nothing changes, and cannot be passed as `mut` (J17, M7)");
            return;
        }

        if (variable is null && members.Count == 0 && (BoundConstant(name.Name) is not null || TypeParameter(name.Name)?.Constant is not null))
        {
            // T35: the constant a type parameter holds is a value the program knows while it compiles, as a name J17 declares is (issue K938)
            Report(ErrorIds.MutRequired, a.Line, $"`{name.Name}` is a type parameter that holds a constant, which nothing changes, and cannot be passed as `mut` (T35, M7)");
            return;
        }

        if (variable is null)
        {
            NoPlaceAfterMut(a, name, members);
            return;
        }

        if (Types.IsError(variable.Type))
        {
            return;
        }

        if (PassesNull(a.Value) && model.TryTypeOf(a.Value) is not { IsError: false })
        {
            return; // N2: a nullable step on the way that nothing shows not null, reported where the path was read
        }

        if (!IsFieldPath(variable.Type, members, out var notField, narrowed: true))
        {
            if (LeftOutStep(variable.Type, members) is { } leftOut)
            {
                NotSupported(a.Line, leftOut);
                return;
            }

            Report(ErrorIds.MutAtCall, a.Line, $"`{notField}` is no field of a data value: after `mut` stands a `mut` variable or a path of data fields from one (M7)");
            return;
        }

        var path = string.Join(".", members.Select(m => m.Member).Prepend(name.Name));
        if (Taken(variable, captured, name.Name, "pass @ as `mut`") is { } taken)
        {
            Report(ErrorIds.CaptureAssign, a.Line, taken);
        }
        else if (!variable.Mut)
        {
            Report(ErrorIds.MutRequired, a.Line, $"`{name.Name}` was declared without `mut` and cannot be passed as `mut` (M7)");
        }
        else if (GivenOnce(variable.Type, members) is { } given)
        {
            Report(ErrorIds.MutRequired, a.Line, $"`{given}` is a field of the body without `mut`, which its initializer alone gives, and cannot be passed as `mut` (M7, D16)");
        }
        else if (paths.Any(other => Overlaps(other, path)))
        {
            Report(ErrorIds.MutAtCall, a.Line, $"`{path}` is passed as `mut` twice (M7)");
        }
        else
        {
            changes[a] = new Change(variable, path, a.Line, $"the call that takes `mut {path}` runs");
        }

        paths.Add(path);
        variable.Changed = true;
    }

    /// <summary>
    /// M7: a name after <c>mut</c> that no variable of the code carries and that is no field of the instance: a <c>static</c> field, alone or at
    /// the start of a path, holds one immutable value for the program (K18) and is <c>mut-required</c>, and a constant of a type,
    /// <c>int.MaxValue</c>, a value of an <c>enum</c> or <c>T.Kind</c> is no place, as a literal is none. A path from a field of the instance is
    /// the emitter's to refuse, and an argument that has an error of its own, a function's name among them (F11), reports that one alone (E1).
    /// </summary>
    private void NoPlaceAfterMut(Argument a, NameExpression name, List<MemberAccess> members)
    {
        if (ImplicitField(name.Name) is not null || declaredNames.ContainsKey(name.Name) || model.TryTypeOf(a.Value) is not { IsError: false })
        {
            return;
        }

        if (members.Cast<Expression>().Prepend(name).FirstOrDefault(e => model.IsStaticField(e, out _)) is { } shared)
        {
            var field = shared is MemberAccess m ? m.Member : name.Name;
            Report(ErrorIds.MutRequired, a.Line, $"`{field}` is a `static` field, which holds one immutable value for the program, and cannot be passed as `mut` (K18, M7)");
            return;
        }

        var written = string.Join(".", members.Select(m => m.Member).Prepend(name.Name));
        Report(ErrorIds.MutAtCall, a.Line, $"`{written}` is a value and no place: after `mut` stands a `mut` variable or a path from one (M7)");
    }
}
