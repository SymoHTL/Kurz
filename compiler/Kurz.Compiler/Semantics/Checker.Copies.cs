using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary> T33: reading a type in generic code. A generic function that reads its type, and one that passes its type parameter to
/// such a function, is checked only in the copies that calls make (section 4): each copy is a function of its own, with a copy of the
/// body whose every node is new (<see cref="SyntaxCopy"/>), the names of the type parameters bound to the call's type arguments, and
/// no type parameters, so that the emitter emits it as any function of the file.
/// </summary>
public sealed partial class Checker
{
    /// <summary>The members of a type parameter that read its type (T33; section 4, the parts assumed).</summary>
    private static bool IsTypeMember(string member) => member is "Kind" or "IsFlags" or "Fields" or "Make" or "Values" or "Item" or "Key" or "Value" or "Inner" or "Cases";

    /// <summary>The deepest chain of copies, each made by a call in the one before, that a build reads.</summary>
    private const int CopyDepth = 64;

    /// <summary>A copy of a generic function that reads its type, for one list of type arguments.</summary>
    private sealed class Copy(FunctionSymbol symbol, FunctionSymbol original, IReadOnlyDictionary<TypeParameterSymbol, KurzType> map, CallExpression origin, Copy? outer)
    {
        public FunctionSymbol Symbol { get; } = symbol;

        public FunctionSymbol Original { get; } = original;

        public IReadOnlyDictionary<TypeParameterSymbol, KurzType> Map { get; } = map;

        /// <summary>D16: of a copy of a method of a <c>data</c> type, the method a call on a value picks, with the copy as its function; null for any other copy, a <c>static</c> method's among them, which takes no value.</summary>
        public FunctionSymbol? Method { get; } = original.DataOwner is null || !TakesThis(original) ? null : MethodOf(symbol);

        /// <summary>The call that made the copy, and the copy whose body holds that call, null where the call stands outside every copy.</summary>
        public CallExpression Origin { get; } = origin;

        public Copy? Outer { get; } = outer;

        public int Depth => Outer is null ? 1 : Outer.Depth + 1;

        /// <summary>F9: the declarations of the types that the copy has from its caller, once they were asked for.</summary>
        public HashSet<TypeDeclaration>? Brought { get; set; }

        /// <summary>The copy that a call outside every copy made, at the end of the chain: where the build stops on a fault in a copy (F-R7).</summary>
        public Copy Outermost => Outer?.Outermost ?? this;

        /// <summary>The path of fields, from the type of the outermost copy, that led to a type argument of this copy: <c>Order.Source</c>.</summary>
        public Dictionary<TypeParameterSymbol, string> Paths { get; } = [];

        public KurzType? Bound(string name) => Map.FirstOrDefault(p => p.Key.Name == name).Value;

        /// <summary>The path of fields that led to a type this copy binds, null where none did.</summary>
        public string? PathOf(KurzType type) => Map.Where(p => p.Value.Text == type.Text && Paths.ContainsKey(p.Key)).Select(p => Paths[p.Key]).FirstOrDefault();

        // the method as a call sees it (MakeDataMethodViews): the copy's name after its type, and its parameters after `this`
        private static FunctionSymbol MethodOf(FunctionSymbol real)
        {
            var method = new FunctionSymbol(real.Name[(real.Name.LastIndexOf('.') + 1)..], real.Declaration) { DataOwner = real.DataOwner, Real = real, ReturnType = real.ReturnType };
            method.Parameters.AddRange(real.Parameters.Skip(1));
            return method;
        }
    }

    /// <summary>
    /// T33: a pass of a loop over <c>T.Fields</c>, <c>T.Cases</c> or <c>T.Values</c> in a copy: the name the loop gives a field, the data type it walks, the field, and the
    /// field's type there. Of a loop over a union's cases it walks no data type, and the field is the case, by its type's name (<see cref="CasesOf"/>); of one over
    /// the values of an <c>enum</c> or a flags type the field is the value, by its name, and <paramref name="At"/> its place among them, -1 in any other pass.
    /// </summary>
    private sealed record FieldPass(string Variable, string TypeName, DataType? Walked, FieldSymbol Field, KurzType Type, int At = -1)
    {
        /// <summary>What the pass is of, by the word a message takes.</summary>
        public string Kind => At >= 0 ? "value" : Walked is null ? "case" : "field";
        /// <summary><c>f.InConstructor</c>: the primary constructor takes the field, one the type inherits among them (D7), and its body does not compute it (D16).</summary>
        public bool InConstructor => Field.Body is null;

        /// <summary><c>f.HasDefault</c>: the constructor's field has a default value (D11); the initializer of a field of the body is none.</summary>
        public bool HasDefault => InConstructor && Field.HasDefault;

        /// <summary>The names that the code the pass excludes names (<see cref="Decided"/>): a variable of the pass with one of them counts as read.</summary>
        public HashSet<string> Excluded { get; } = new(StringComparer.Ordinal);
    }

    /// <summary>The variable of each pass, which stands in a member of a field alone (<see cref="FieldVariableAsValue"/>).</summary>
    private readonly Dictionary<VariableSymbol, FieldPass> passVariables = new(ReferenceEqualityComparer.Instance);

    /// <summary>What <c>f.Get(value)</c> became in a pass, <c>(value).Field</c>, with its pass: its value is held to the type the loop walks.</summary>
    private readonly Dictionary<MemberAccess, FieldPass> fieldGets = new(ReferenceEqualityComparer.Instance);

    /// <summary>The passes being checked, innermost last: a call of a function that reads its type keeps the one it stands in, for the path of fields.</summary>
    private readonly List<FieldPass> activePasses = [];

    /// <summary>T33: the arguments of the calls <c>T.Make</c> became, each its lambda's body for one field, with that field's pass.</summary>
    private readonly Dictionary<Expression, (FieldPass Pass, Parameter Parameter)> madeArguments = new(ReferenceEqualityComparer.Instance);

    /// <summary>The generic functions that read their type, and those that pass their type parameter to one: never checked on their own.</summary>
    private readonly HashSet<FunctionSymbol> readers = new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<FunctionSymbol, Copy> copies = new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<(FunctionSymbol Original, string Arguments), Copy> copiesByArguments = [];

    /// <summary>T33: the outermost copies one of whose chains reached the bound, under which no copy is made after it.</summary>
    private readonly HashSet<Copy> boundReached = new(ReferenceEqualityComparer.Instance);

    /// <summary>Each call of a generic function of the file the checker typed, with the function whose body holds it, null in the top-level code, and the pass of a loop over <c>T.Fields</c> it stands in.</summary>
    private readonly List<(FunctionSymbol? Caller, CallExpression Call, FieldPass? Pass)> genericCalls = [];

    private readonly HashSet<CallExpression> genericCallSeen = new(ReferenceEqualityComparer.Instance);

    /// <summary>T19: the generic calls that stand in the body of a generic class, each with the class, whose methods without type parameters of their own are no functions of <see cref="genericCalls"/>.</summary>
    private readonly Dictionary<CallExpression, ClassSymbol> genericClassCalls = new(ReferenceEqualityComparer.Instance);

    /// <summary>T34: the generic calls that stand in a loop over <c>T.Fields</c> of a function's text, which the walk reads in a function that reads its type.</summary>
    private readonly HashSet<CallExpression> fieldsLoopCalls = new(ReferenceEqualityComparer.Instance);

    /// <summary>The loops over <c>T.Fields</c> of a function's text around the statement the checker reads, outside a copy.</summary>
    private int fieldsLoopDepth;

    /// <summary>T34: the type <c>f.Type</c> stands for on a function's text, for the variable of each loop over <c>T.Fields</c> there.</summary>
    private readonly Dictionary<VariableSymbol, KurzType> textFieldTypes = new(ReferenceEqualityComparer.Instance);

    /// <summary>T34: the type of <c>v.Value</c> of a loop over <c>T.Values</c> on a function's text, the type parameter itself.</summary>
    private readonly Dictionary<VariableSymbol, KurzType> textValueTypes = new(ReferenceEqualityComparer.Instance);

    /// <summary>T34: the calls of the text it refused, at which the chain of copies stops, so that the bound of T33 does not report the cycle a second time.</summary>
    private readonly HashSet<Expression> refusedCalls = new(ReferenceEqualityComparer.Instance);

    /// <summary>The diagnostics of each generic function's body, which leave the build where the function turns out to read its type.</summary>
    private readonly Dictionary<FunctionSymbol, List<Diagnostic>> genericDiagnostics = new(ReferenceEqualityComparer.Instance);

    /// <summary>What a copy reported, so that a fault of the function's text is reported once and not once for each copy.</summary>
    private readonly HashSet<(string? Id, int Line, string Message)> copyReported = [];

    /// <summary>H8, T33: the calls of a program that gave generic code a type with a secret, and were refused (<see cref="SecretInCopy"/>).</summary>
    private readonly HashSet<Copy> secretSaid = [];

    /// <summary>The function whose body the checker reads, null in the top-level code.</summary>
    private FunctionSymbol? checking;

    /// <summary>The type a copy binds to the name of one of its function's type parameters, in the copy's body and its lambdas.</summary>
    private KurzType? BoundType(string name) => Binding(name) is { } bound and not ConstantArgument ? bound : null;

    /// <summary>T35: the constant a copy binds to the name of a type parameter that holds one.</summary>
    private ConstantArgument? BoundConstant(string name) => Binding(name) as ConstantArgument;

    private KurzType? Binding(string name)
    {
        if (usesBound.TryGetValue(name, out var used))
        {
            return used; // T33: `t.V` in a condition of `Table.Uses.Count`
        }

        for (var f = frame; f is not null; f = f.Outer)
        {
            if (f.Copy?.Bound(name) is { } bound)
            {
                return bound;
            }

            if (f.Folding?.GetValueOrDefault(name) is { } folded)
            {
                return folded; // J12, D16: a field's constant, as a copy binds a constant parameter's (T35)
            }
        }

        return null;
    }

    /// <summary>The copy whose body is read, from a lambda of it too.</summary>
    private Copy? CurrentCopy()
    {
        for (var f = frame; f is not null; f = f.Outer)
        {
            if (f.Copy is { } copy)
            {
                return copy;
            }
        }

        return null;
    }

    /// <summary><c>T.Kind</c> in a copy: the value of <c>TypeKind</c> for the type the copy binds to <c>T</c>, a constant; and <c>T.IsFlags</c>, whether that is a flags type, which has the kind of an <c>enum</c>.</summary>
    private Typed? KindOfCopy(string name, string member, int line)
    {
        if (member is not ("Kind" or "IsFlags") || TypeParameter(name) is not null || BoundType(name) is not { } bound)
        {
            return null;
        }

        if (member == "IsFlags")
        {
            return Types.IsError(bound) ? Typed.Error : new Typed(Types.Bool, new BoolConstant(bound is FlagsType));
        }
        if (HasNoKind(name, member, bound, line))
        {
            return Typed.Error;
        }

        var kinds = enums["TypeKind"];
        return new Typed(new EnumType(kinds), new EnumConstant(kinds.IndexOf(KindOf(bound))));
    }

    /// <summary> T33 with T19: an interface type, which a value whose type is the interface gives a type parameter (issue K605), is of no kind T33 names, and so are an actor and
    /// a vector (issue K1445), so <c>T.Kind</c>, a loop over <c>T.Fields</c> and <c>T.Make</c> in a copy that binds one are <c>not supported</c>, with a text that names the type
    /// *(assumed: a reading of the build, proposed)*; a copy for a type parameter without a limit takes it as well.
    /// </summary>
    private bool HasNoKind(string name, string member, KurzType bound, int line)
    {
        if (Types.IsError(bound) || (bound is not InterfaceType && NamedKind(bound) is not null))
        {
            return Types.IsError(bound); // a type argument of a count that no field gives, or one that was reported: nothing of it is said (E1)
        }

        NotSupported(line, $"`{name}.{member}` where `{name}` is {(bound is InterfaceType ? "the interface type " : bound is ActorType ? "the actor type " : "")}`{bound.Text}`, whose kind T33 does not name (T33)");
        return true;
    }

    /// <summary>The name of the value of <c>TypeKind</c> for a type (T33; section 4, assumed). No copy binds <c>void</c>, which has none: it is
    /// <c>not supported</c> as a type argument where it is written, and a type argument that was reported makes no copy.</summary>
    private static string KindOf(KurzType type) => NamedKind(type) ?? throw new InvalidOperationException($"`{type.Text}` has no kind of type");

    /// <summary>The name of the kind, null of a type that has none (<see cref="HasNoKind"/>).</summary>
    private static string? NamedKind(KurzType type) => type switch
    {
        PrimitiveType p => p.Kind.ToString(),
        ListType or TextBuilderType => "List", // a builder of the kind of its layout, a block as a `Bytes` (M9, X15; section 12)
        MapType => "Map",
        UnionType u when u.Cases.Any(c => c is NullType) => "Nullable",
        UnionType => "Union",
        DataType => "Data",
        EnumType or FlagsType => "Enum", // a flags type as C#'s `[Flags]` enum (T33, section 4)
        ClassType or HandleType or HasherType or CommandType or ChildProcessType => "Class", // a file, a socket, a hasher, a command and a child (T33)
        FunctionType or CFunctionType => "Function",
        PointerType => "Pointer",
        _ => null,
    };

    /// <summary>
    /// The generic functions whose own text reads their type: a member of <see cref="IsTypeMember"/> on the name of one of their type
    /// parameters, a type parameter that holds a constant (T35), which each copy binds to its value, a <c>const assert</c>, which
    /// each copy checks (T37), or a call of <c>SameBuild</c>, which writes or reads some types alone (H14).
    /// </summary>
    private void FindReaders()
    {
        foreach (var f in functions.Values.SelectMany(list => list).Concat(duplicates).Concat(refused).Concat(unreadOverloads).Concat(GenericMethods()))
        {
            if (!f.IsGeneric || f.Declaration is not { } d)
            {
                continue;
            }

            var names = f.TypeParameters.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
            var reads = f.TypeParameters.Any(p => p.Constant is { } c && !Types.IsError(c)) // T35: its body reads the constant a copy binds
                || Types.HasConditions(f.ReturnType); // O12: its cases differ from copy to copy
            SyntaxCopy.Walk(d, e => reads |= (e is MemberAccess { Target: NameExpression n, Member: var m } && names.Contains(n.Name) && IsTypeMember(m)) || e is MemberAccess { Target: NameExpression { Name: "SameBuild" } } || UsesNamed(e) is not null, s => reads |= s is ConstAssertStatement);
            if (reads)
            {
                readers.Add(f);
            }
        }
    }

    /// <summary>Section 4: the methods of the file's classes with type parameters of their own, in the order of the classes and of their names.</summary>
    private IEnumerable<FunctionSymbol> GenericMethods() => classDeclared.SelectMany(c => c.Methods.Values.SelectMany(list => list)).Where(f => f.IsGeneric);

    /// <summary>
    /// A body as the loop over the functions checks it, and that of a method with type parameters of its own: one that reads its type is
    /// checked in its copies alone (T33, section 4), and its calls in a loop over <c>T.Fields</c> are read for the
    /// walk of the cycles (T34).
    /// </summary>
    private void CheckGeneric(FunctionSymbol f)
    {
        if (!readers.Contains(f))
        {
            ReadBody(f, () => CheckBody(f));
            return;
        }

        Unread(f, () => RefuseParametersNamedLikeTypeParameters(f));
        if (ReadsFields(f))
        {
            ReadForCycles(f);
        }
    }

    /// <summary>The body of a function of the file, or of a method of a class (K7).</summary>
    private void CheckBodyOf(FunctionSymbol f)
    {
        if (f.Owner is null)
        {
            CheckFunctionBody(f);
        }
        else
        {
            CheckMethodBody(f);
        }
    }

    /// <summary>A body as the loop over the functions checks it: a generic one's diagnostics kept apart, so that they can leave the build.</summary>
    private void CheckBody(FunctionSymbol f)
    {
        checking = f;
        if (f.IsGeneric)
        {
            Push();
            Unread(f, () => CheckBodyOf(f));
            genericDiagnostics[f] = Pop(commit: true);
        }
        else
        {
            Unread(f, () => CheckBodyOf(f));
        }

        checking = null;
    }

    /// <summary>A call of a generic function of the file, kept for <see cref="JoinPassingReaders"/> and <see cref="MakeCopies"/>.</summary>
    private void KeepGenericCall(CallExpression c, FunctionSymbol? callee)
    {
        if (callee is { IsGeneric: true } && genericCallSeen.Add(c))
        {
            genericCalls.Add((checking, c, activePasses.Count == 0 ? null : activePasses[^1]));
            if (CurrentClass() is { IsGeneric: true } owner)
            {
                genericClassCalls[c] = owner;
            }

            if (fieldsLoopDepth > 0)
            {
                fieldsLoopCalls.Add(c);
            }
        }
    }

    /// <summary>
    /// T34: the text of a function that reads its type, read for the calls in its loops over <c>T.Fields</c>, which <see cref="FindGrowingCycles"/>
    /// reads; what the reading reports leaves the build, since the function keeps its check in its copies (T33).
    /// </summary>
    private void ReadForCycles(FunctionSymbol f)
    {
        checking = f;
        Push(drops: true);
        CheckBodyOf(f);
        Pop(commit: false);
        checking = null;
    }

    /// <summary>A loop over <c>T.Fields</c>, <c>T.Cases</c> or <c>T.Values</c> of a type parameter, as the text of a generic function writes it.</summary>
    private bool WalksFieldsOfTypeParameter(ForInStatement f) =>
        Unwrap(f.Collection) is MemberAccess { Target: NameExpression n, Member: var member, Conditional: false } && IsWalked(member) && TypeParameter(n.Name) is not null;

    /// <summary> T34: <c>f.Type</c> of a loop over <c>T.Fields</c> on a function's text, a type of its own that is no type parameter of the
    /// function, so that a type argument that holds it beside one holds that one and grows by it, and the field's type alone takes no part.
    /// </summary>
    private void KeepFieldTypeOfText(ForInStatement f)
    {
        if (frame.Scope is { } scope && scope.Variables.TryGetValue(f.Variable, out var variable))
        {
            if (Unwrap(f.Collection) is MemberAccess { Target: NameExpression { Name: var name }, Member: "Values" })
            {
                textValueTypes[variable] = new TypeParameterType(TypeParameter(name)!);
                return;
            }
            textFieldTypes[variable] = new TypeParameterType(new TypeParameterSymbol($"{f.Variable}.Type", f.VariableLine));
        }
    }

    /// <summary>
    /// T34: <c>f.Get(value)</c> of a loop over <c>T.Fields</c> on a function's text, a value of the type of its own that <c>f.Type</c> has
    /// there (<see cref="KeepFieldTypeOfText"/>), so that a type argument inferred from it holds the field's type as a written one does, a
    /// written type argument as an inferred one; null for any other call.
    /// </summary>
    private Typed? FieldGetOfText(CallExpression c)
    {
        if (c is not { Callee: MemberAccess { Target: NameExpression target, Member: "Get", Conditional: false }, TypeArguments.Count: 0, Arguments: [{ Name: null, Mut: false } argument] }
            || Lookup(target.Name, capture: false).Variable is not { } variable || !textFieldTypes.TryGetValue(variable, out var onText))
        {
            return null;
        }

        CheckExpression(argument.Value, null);
        return new Typed(onText);
    }

    /// <summary>T34: <c>f.Default</c> of a loop over <c>T.Fields</c> on a function's text, a value of the field's type as <c>f.Get(value)</c> is there (<see cref="FieldGetOfText"/>); null for any other member.</summary>
    private Typed? DefaultOfText(MemberAccess m) =>
        m is { Target: NameExpression n, Member: "Default" or "Value", Conditional: false } && Lookup(n.Name, capture: false).Variable is { } variable
            && (m.Member == "Default" ? textFieldTypes : textValueTypes).TryGetValue(variable, out var onText)
            ? new Typed(onText)
            : null;

    /// <summary> T34: the subject <c>T.Kind</c> of a type parameter, as the text of a generic function writes it: a call in one of its arms
    /// is read in the copies alone, where the <c>match</c> lies inside a loop over <c>T.Fields</c> as outside it, since each copy takes the
    /// one arm of its kind; a loop over <c>T.Fields</c> opened inside the arm is read again.
    /// </summary>
    private bool KindOfTypeParameter(Expression subject) =>
        Unwrap(subject) is MemberAccess { Target: NameExpression n, Member: "Kind", Conditional: false } && TypeParameter(n.Name) is not null;

    /// <summary>T34: whether a function's text walks the parts of one of its type parameters, where alone the walk reads a call of a function that reads its type.</summary>
    private static bool ReadsFields(FunctionSymbol f)
    {
        var names = f.TypeParameters.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        var reads = false;
        SyntaxCopy.Walk(f.Declaration!, e => reads |= e is MemberAccess { Target: NameExpression n, Member: var member } && IsWalked(member) && names.Contains(n.Name));
        return reads;
    }

    /// <summary>
    /// A generic function that passes its type parameter to a function that reads its type, in a type argument it writes or one the
    /// checker inferred, reads it too, until no function joins; what the generic check of a function that joined reported leaves the build.
    /// </summary>
    private void JoinPassingReaders()
    {
        var named = readers.Where(genericDiagnostics.ContainsKey).ToList(); // T33: the text was read before it named the type of a field of its type parameter
        var joined = new List<FunctionSymbol>();
        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var (caller, c, _) in genericCalls)
            {
                if (caller is not { IsGeneric: true } || readers.Contains(caller) || CalledReader(c) is not { } info)
                {
                    continue;
                }

                if (info.Map.Values.Any(t => caller.TypeParameters.Any(p => Types.Mentions(t, p))))
                {
                    readers.Add(caller);
                    joined.Add(caller);
                    changed = true;
                }
            }
        }

        foreach (var f in joined.Concat(named))
        {
            foreach (var d in genericDiagnostics.GetValueOrDefault(f) ?? [])
            {
                diagnostics.Remove(d);
            }
        }

        foreach (var f in readers)
        {
            model.RecordReader(f);
            if (f.Owner is { IsGeneric: true } owner)
            {
                // T19, T33: a copy of it would stand in each instance of the class, whose body the checker reads once
                var does = f.TypeParameters.Any(p => p.Constant is not null) ? "takes a constant among its type arguments (section 4, T19, T35)" : "reads a type parameter of its own (section 4, T19, T33)";
                NotSupported(f.Line, $"a method of the generic {(owner.IsActor ? "actor" : "class")} `{owner.Name}` that {does}");
            }

            if (f.DataOwner?.TextMethod is { } text && ReferenceEquals(text.Real, f))
            {
                NotSupported(f.Line, "a `Text()` of a generic data type that reads its type, whose copy no call of the program names (A5, D16, T33)");
            }
        }
    }

    /// <summary>The call's record where it calls a function that reads its type, a method of a generic data type among them (D16).</summary>
    private CallInfo? CalledReader(CallExpression c) =>
        model.TryCallOf(c) is { } info && GenericCallee(info) is { } f && readers.Contains(f) ? info : null;

    /// <summary>
    /// T33, T34: the generic function a call runs, a message of an actor among them (section 4), of a method of a generic data type the
    /// function it is emitted as (D16); null for any other call.
    /// </summary>
    private static FunctionSymbol? GenericCallee(CallInfo info) =>
        info.Kind switch
        {
            CallKind.Function or CallKind.Method or CallKind.ActorCall or CallKind.ActorSend => info.Function,
            CallKind.DataMethod => info.Function!.Real,
            _ => null,
        } is { IsGeneric: true } callee ? callee : null;

    /// <summary> T34: a call in a generic function's body that gives a type parameter of the callee a type holding one of the caller's
    /// inside a form of a type makes a copy for a larger type; where the type parameters lead from the callee's back to the caller's along
    /// the calls of the generic bodies, each copy makes a larger one without end, and the call is <c>growing-type-argument</c> (section 4).
    /// The walk reads the generic functions checked on their text, called or not: of a function that reads its type (T33), the calls in its
    /// loops over <c>T.Fields</c> alone, a type argument that is the field's type taking no part, since the text does not give that type,
    /// and a call in an arm of a <c>match</c> on <c>T.Kind</c> inside such a loop none (there). The chain of copies stops at a call it
    /// refuses, so that its error is the one error of the cycle, and the copies before that call report what else their
    /// bodies hold.
    /// </summary>
    private void FindGrowingCycles()
    {
        var edges = new List<GrowthEdge>();
        foreach (var (caller, c, _) in genericCalls)
        {
            if (caller is not { IsGeneric: true } || (readers.Contains(caller) && !fieldsLoopCalls.Contains(c))
                || model.TryCallOf(c) is not { } info || GenericCallee(info) is not { } callee)
            {
                continue; // a function that calls a reader with its own type parameter is a reader (T33), whose calls outside such a loop are not read
            }

            foreach (var to in callee.TypeParameters)
            {
                if (!info.Map.TryGetValue(to, out var argument))
                {
                    continue;
                }

                foreach (var from in caller.TypeParameters.Where(p => Types.Mentions(argument, p)))
                {
                    edges.Add(new GrowthEdge(from, to, Grows(argument, from), caller, callee, c, argument));
                }
            }
        }

        var reported = new HashSet<Expression>(ReferenceEqualityComparer.Instance); // by the text's call: one after `?.` is read as a copy too (N5)
        foreach (var edge in edges.Where(e => e.Grows))
        {
            if (PathBack(edges, edge.To, edge.From) is { } path && reported.Add(edge.Call.Origin))
            {
                Report(ErrorIds.GrowingTypeArgument, edge.Call.Line, GrowthText(edge, path));
                refusedCalls.Add(edge.Call.Origin);
            }
        }
    }

    /// <summary>A type parameter of a caller that a call's type argument for one of the callee's holds, and whether it holds it inside a form of a type.</summary>
    private sealed record GrowthEdge(
        TypeParameterSymbol From, TypeParameterSymbol To, bool Grows, FunctionSymbol Caller, FunctionSymbol Callee, CallExpression Call, KurzType Argument);

    /// <summary>
    /// Whether a type holds the type parameter inside a form of a type, a list, a map, a data type and a function type among them, so that a copy made for it is
    /// larger than the copy it stands in; a union holds each case once, so a case that is the type parameter itself makes no larger copy.
    /// </summary>
    private static bool Grows(KurzType type, TypeParameterSymbol parameter) => type switch
    {
        TypeParameterType => false,
        UnionType u => u.Cases.Any(c => Grows(c, parameter)),
        _ => Types.Mentions(type, parameter),
    };

    /// <summary>The calls that lead from one type parameter to another, the fewest first; an empty list where they are one; null where none does.</summary>
    private static List<GrowthEdge>? PathBack(List<GrowthEdge> edges, TypeParameterSymbol start, TypeParameterSymbol goal)
    {
        var came = new Dictionary<TypeParameterSymbol, GrowthEdge?>(ReferenceEqualityComparer.Instance) { [start] = null };
        var queue = new Queue<TypeParameterSymbol>([start]);
        while (queue.Count > 0)
        {
            var at = queue.Dequeue();
            if (ReferenceEquals(at, goal))
            {
                var path = new List<GrowthEdge>();
                for (var e = came[at]; e is not null; e = came[e.From])
                {
                    path.Insert(0, e);
                }

                return path;
            }

            foreach (var e in edges.Where(e => ReferenceEquals(e.From, at) && !came.ContainsKey(e.To)))
            {
                came[e.To] = e;
                queue.Enqueue(e.To);
            }
        }

        return null;
    }

    /// <summary>The text of <c>growing-type-argument</c>: the call, the type argument and the type parameter it grows from, and the cycle of functions that gives it back.</summary>
    private static string GrowthText(GrowthEdge edge, List<GrowthEdge> path)
    {
        var names = new List<string> { edge.Caller.FullName };
        foreach (var name in path.Select(e => e.Callee.FullName).Prepend(edge.Callee.FullName))
        {
            if (names[^1] != name)
            {
                names.Add(name); // a call of a function to itself on the way is no step of the cycle's text
            }
        }

        var grows = $"with `{edge.Argument.Text}` for `{edge.To.Name}`, a type larger than its `{edge.From.Name}`";
        return names.All(n => n == edge.Caller.FullName)
            ? $"`{edge.Caller.FullName}` calls itself {grows}, so each copy makes a larger one without end (T34)"
            : $"`{edge.Caller.FullName}` calls `{edge.Callee.FullName}` {grows}, and the cycle {string.Join(" to ", names.Select(n => $"`{n}`"))} gives it back to `{edge.From.Name}`, so each copy makes a larger one without end (T34)";
    }

    /// <summary> Every call of a function that reads its type from code that is checked, the top-level code, a function that reads none and a copy,
    /// calls a copy for its type arguments: made at the first such call and checked once, the calls of a copy's body before the calls that follow
    /// the call that made the copy, so that the first call that needs a copy in the order the checker reads the file makes it: the bodies of its
    /// functions, in the order of their declarations, the overloads of one name at the first of them, then the methods of its classes, class by
    /// class and method by method in the order of their declarations, the overloads of one name at the first of them, then the top-level code,
    /// which is not always the first call in the text (section 4, as built).
    /// </summary>
    private void MakeCopies() => MakeCopies(0, genericCalls.Count);

    private void MakeCopies(int from, int to)
    {
        for (var i = from; i < to; i++)
        {
            var (caller, c, pass) = genericCalls[i];
            if ((caller is not null && readers.Contains(caller)) || CalledReader(c) is not { } info)
            {
                continue;
            }

            if (refusedCalls.Contains(c.Origin))
            {
                continue; // T34 refused the call: the chain stops at it, where its copies would reach the bound of T33 for the same cycle
            }

            if (genericClassCalls.TryGetValue(c, out var owner) && info.Map.Values.Any(t => owner.TypeParameters.Any(p => Types.Mentions(t, p))))
            {
                // T19, T33: the body of a generic class is checked once, on its text, whose copies the emitter makes, so that no copy of the function is checked for them
                NotSupported(c.Line, $"a call in the generic {(owner.IsActor ? "actor" : "class")} `{owner.Name}` that gives its type parameter to `{GenericCallee(info)!.FullName}`, which reads its type (T19, T33)");
                continue;
            }

            var outer = caller is null ? null : copies.GetValueOrDefault(caller);
            if (info.Map.Values.Any(t => Types.IsError(t) || t is TypeParameterType))
            {
                continue; // a type argument that was reported, or a caller that is no copy of a reader and so reads no type parameter here
            }

            var copy = CopyOf(GenericCallee(info)!, info.Map, c, outer, pass);
            if (copy is not null)
            {
                model.RecordCall(c, info with { Function = copy.Method ?? copy.Symbol, Map = NoMap });
            }
        }
    }

    /// <summary>
    /// The copy of a function for a list of type arguments, made and checked at its first call; null where the chain is too deep to read,
    /// or where a chain of the same outermost copy was: a copy that makes two larger ones would otherwise make about 2^64 of them.
    /// A type argument that is the field's type of the pass the call stands in has the path to that field, and one its caller bound has the caller's path.
    /// </summary>
    private Copy? CopyOf(FunctionSymbol original, IReadOnlyDictionary<TypeParameterSymbol, KurzType> map, CallExpression origin, Copy? outer, FieldPass? pass)
    {
        var arguments = string.Join(", ", original.TypeParameters.Select(p => map[p].Linked)); // W1: a type of the program and one of `std/` with its name are two
        if (copiesByArguments.TryGetValue((original, arguments), out var made))
        {
            return made;
        }

        if (outer is not null && boundReached.Contains(outer.Outermost))
        {
            return null; // T33: a chain of the same outer call reached the bound, and its other chains make no copy after it
        }

        if ((outer?.Depth ?? 0) >= CopyDepth)
        {
            var first = outer!.Outermost;
            boundReached.Add(first);
            ReportOnce(Diagnostic.NotSupported(first.Origin.Line, $"a chain of more than {CopyDepth} copies of generic functions that read their type, from `{first.Symbol.FullName}` (T33)"));
            return null;
        }

        var declaration = WithoutConditions(SyntaxCopy.Copy(original.Declaration!));
        var name = original.WithArguments(p => map[p].Text); // `Pair<int, string>.Left`, as the type is named
        var symbol = new FunctionSymbol(name, declaration) { ReturnType = Types.Substitute(original.ReturnType, map), DataOwner = original.DataOwner, Owner = original.Owner, AroundData = original.AroundData, AroundUnion = original.AroundUnion, Copied = true, Linked = original.WithArguments(p => map[p].Linked) };
        symbol.Parameters.AddRange(original.Parameters.Select(p => p with { Type = Types.Substitute(p.Type, map) }));
        var copy = new Copy(symbol, original, map, origin, outer);
        foreach (var (parameter, type) in map)
        {
            if (pass is { Walked: { } walked } && type.Text == pass.Type.Text)
            {
                copy.Paths[parameter] = $"{outer?.PathOf(walked) ?? walked.Text}.{pass.Field.Name}";
            }
            else if (outer?.PathOf(type) is { } path)
            {
                copy.Paths[parameter] = path;
            }
        }

        copiesByArguments[(original, arguments)] = copy;
        copies[symbol] = copy;
        model.RecordFunction(declaration, symbol);
        model.RecordCopy(original, symbol);
        if (!LacksForm(copy))
        {
            CheckCopy(copy);
        }

        return copy;
    }

    /// <summary>The body of a copy, what it reports kept where the same fault of the function's text was not reported by another copy.</summary>
    private void CheckCopy(Copy copy)
    {
        var (savedFrame, savedChecking) = (frame, checking);
        checking = copy.Symbol;
        bodies[copy.Symbol] = BodyState.Reading;
        var start = genericCalls.Count;
        CheckDefaultsOf(copy);
        Push();
        if (JudgeSignature(copy)) // T33, D25: the types its call gave the types of its parameters and its result; the body reads what a fault there leaves open (E1)
        {
            CheckBodyOf(copy.Symbol);
        }

        var found = Pop(commit: false);
        bodies[copy.Symbol] = found.Any(d => d.IsError || d.IsNotSupported) ? BodyState.Faulty : BodyState.Read;
        foreach (var d in found)
        {
            ReportOnce(OfLibraryPart(d.Line) ? d with { Line = copy.Outermost.Origin.Line, Message = $"`{copy.Outermost.Symbol.FullName}`: {d.Message}" } : d); // H15: no line of the program has it
        }

        (frame, checking) = (savedFrame, savedChecking);
        MakeCopies(start, genericCalls.Count); // the copies its body calls
    }

    /// <summary>
    /// F12, T33: the default values in the copy's own declaration, which a call that leaves an argument out evaluates (issue K1156). What
    /// they report stands at the function's declaration already (<see cref="CheckDefaults"/>): a default is a constant expression, so none
    /// depends on the type that a copy binds, and <c>T.Kind</c>, <c>T.Fields</c> and a call of a generic function are refused there.
    /// </summary>
    private void CheckDefaultsOf(Copy copy)
    {
        var d = copy.Symbol.Declaration!;
        frame = new Frame { IsTopLevel = true, ReturnType = Types.Void, Line = d.Line, Copy = copy };
        Push();
        foreach (var (p, symbol) in d.Parameters.Zip(copy.Symbol.Parameters))
        {
            if (p.Default is not null)
            {
                CheckDefault(p.Default, symbol.Type, p.Line);
            }
        }

        Pop(commit: false);
    }

    private void ReportOnce(Diagnostic d)
    {
        if (copyReported.Add((d.Id, d.Line, d.Message)))
        {
            Add(d);
        }
    }

    /// <summary>
    /// F-R7: a <c>match</c> on <c>T.Kind</c> in a copy with no arm for the kind of the type the copy binds: the build stops at the call
    /// that made the outermost copy, with an error that names that copy, the type, its kind, the type parameter and the function.
    /// </summary>
    private void ReportKindNotRead(Copy copy, string parameter, KurzType type)
    {
        var outermost = copy.Outermost;
        Report( // into the copy's own list, which CheckCopy reports once
            ErrorIds.KindNotRead,
            outermost.Origin.Line,
            $"`{outermost.Symbol.FullName}`: {Named(copy, type)} is of the kind `TypeKind.{KindOf(type)}`, which no arm of the `match` on `{parameter}.Kind` in `{copy.Original.FullName}` takes (T33)");
    }

    /// <summary>A type a copy binds, named by the path of fields that led to it where one did: <c>`Order.Source` of the type `Source`</c>.</summary>
    private static string Named(Copy copy, KurzType type) =>
        copy.PathOf(type) is { } path ? $"`{path}` of the type `{type.Text}`" : $"`{type.Text}`";

    /// <summary>
    /// T33: <c>for f in T.Fields</c> in a copy, unrolled: its body is checked once for each field of the primary constructor of the
    /// <c>data</c> type the copy binds to <c>T</c> (D14), then for each <c>pub</c> field of its body (D16), in the order of their
    /// declaration, each pass a copy of the body's syntax in which
    /// <c>f.Get(value)</c> reads <c>(value).Field</c> (section 4, assumed); <c>f.Name</c> is a constant
    /// <c>string</c> there, <c>f.Type</c> the field's type, <c>f.HasDefault</c> and <c>f.InConstructor</c> constants that exclude code
    /// (<see cref="Decided"/>) and <c>f.Default</c> the field's default value. Where the copy binds a type of another kind, the loop is
    /// <c>kind-not-read</c> (section 4, assumed). A <c>break</c> and a <c>continue</c> of the loop are
    /// <c>not supported</c>. <c>for c in T.Cases</c> is unrolled so for each case of a union (<see cref="CasesOf"/>), and <c>for v in T.Values</c> for each
    /// value of an <c>enum</c> and each name of a flags type (<see cref="ValuesOf"/>). False where the loop walks none of these of a copy.
    /// </summary>
    private bool CheckFieldsLoop(ForInStatement f)
    {
        if (Unwrap(f.Collection) is not MemberAccess { Target: NameExpression n, Member: var member, Conditional: false } || !IsWalked(member)
            || Lookup(n.Name).Variable is not null || BoundType(n.Name) is not { } bound || CurrentCopy() is not { } copy)
        {
            return false;
        }

        if (f.Second is not null)
        {
            Report(ErrorIds.TypeMismatch, f.Collection.Line, $"two names walk the entries of a map, not the {member.ToLowerInvariant()} of `{n.Name}` (C6, T33)");
            CountNamesRead(f.Body);
            return true;
        }

        if (PassesOver(f.Variable, n.Name, member, bound, copy, f.Collection.Line) is not { } walked)
        {
            CountNamesRead(f.Body);
            return true;
        }

        if (member == "Fields" && OfLibraryPart(f.Line) && bound is DataType { Symbol: var above }
            && dataTypes.Values.Where(x => x.Base == above).MinBy(x => x.Declaration.Line) is { } heir)
        {
            // H15, D6: the numbered form writes the fields of a type and not which type a value has
            Report(
                ErrorIds.ConstAssertFailed,
                copy.Outermost.Origin.Line,
                $"`{copy.Outermost.Symbol.FullName}`: `{heir.Name}` derives from `{above.Name}`, and the bytes would hold the fields of `{above.Name}` alone: a union of the types says which one a value is (H15)");
            CountNamesRead(f.Body);
            return true;
        }

        var passes = new List<Block>();
        var redeclared = Redeclares(f.Variable, f.VariableLine); // V9: the loop's name, once, whatever the count of fields
        foreach (var pass in walked)
        {
            var body = (Block)InPass(f.Body, pass);
            passes.Add(body);
            PushScope();
            if (redeclared)
            {
                DeclareUnreadable(f.Variable, VariableKind.Loop, f.VariableLine, f);
            }
            else
            {
                Declare(f.Variable, Types.Error, false, VariableKind.Loop, f.VariableLine, f);
            }

            passVariables[frame.Scope.Variables[f.Variable]] = pass;
            activePasses.Add(pass);
            frame.Loops.Add(new LoopExits { Unrolled = true, Label = f.Label }); // C12: its label, which a jump in its body names
            frame.LoopDepth++;
            CheckBlock(body);
            frame.LoopDepth--;
            frame.Loops.RemoveAt(frame.Loops.Count - 1);
            activePasses.RemoveAt(activePasses.Count - 1);
            PopScope();
        }

        if (passes.Count == 0)
        {
            CountNamesRead(f.Body); // a type with no fields: the body runs in no pass, and what it names counts as read
        }

        if (f.Arms is not null)
        {
            // S16: the fields fail with no case, as a list's items, so the `else` after the loop is read as after a list's
            CheckElseArms(f.Arms, Types.Void, [], f.Line, f.ElseLine, $"a loop over `{n.Name}.{member}`, whose collection fails with no case (S16, C4)", $"a loop over `{n.Name}.{member}` fails with (S16, T1)");
        }

        model.RecordPasses(f, passes);
        return true;
    }

    /// <summary>
    /// T33: <c>T.Make(f => ...)</c> in a copy that binds <c>T</c> to a <c>data</c> type, unrolled into one call of the type's primary
    /// constructor with an argument for each field in order, each a copy of the lambda's body in a pass that declares <c>f</c> for its
    /// field, as a loop over <c>T.Fields</c> is (section 4), and checked as that construction is; a type with no
    /// fields gives its value. A type of another kind is <c>kind-not-read</c>, as for <c>T.Fields</c>, and a call with anything but one
    /// lambda of one parameter with no type is <c>syntax</c>. Null where the call is no <c>T.Make</c> of a copy.
    /// </summary>
    private Typed? CheckMake(CallExpression c)
    {
        if (c.Callee is not MemberAccess { Target: NameExpression n, Member: "Make", Conditional: false }
            || Lookup(n.Name).Variable is not null || BoundType(n.Name) is not { } bound || CurrentCopy() is not { } copy)
        {
            return null;
        }

        if (c.TypeArguments.Count != 0
            || c.Arguments is not [{ Name: null, Mut: false, Value: LambdaExpression { Parameters: [{ Mut: false, Type: null } parameter] } lambda }])
        {
            Report(ErrorIds.Syntax, c.Line, $"`{n.Name}.Make` takes one lambda of one parameter with no type, `{n.Name}.Make(f => ...)` (T33)");
            return Typed.Error;
        }

        if (lambda.ExpressionBody is not { } body)
        {
            NotSupported(lambda.Line, $"a block as the body of the lambda `{n.Name}.Make` takes (T33)"); // no rule makes a block an argument
            return Typed.Error;
        }

        if (HasNoKind(n.Name, "Make", bound, c.Line))
        {
            return Typed.Error;
        }

        if (SecretInCopy(copy, bound, n.Name, "Make"))
        {
            return Typed.Error;
        }

        if (bound is not DataType made)
        {
            var outermost = copy.Outermost;
            Report( // into the copy's own list, as for a `match` on `T.Kind`
                ErrorIds.KindNotRead,
                outermost.Origin.Line,
                $"`{outermost.Symbol.FullName}`: {Named(copy, bound)} is of the kind `TypeKind.{KindOf(bound)}`, and `{n.Name}.Make` in `{copy.Original.FullName}` makes a value of a `data` type alone (T33)");
            return Typed.Error;
        }

        if (made.Symbol.IsClosed)
        {
            ClosedMade(made.Symbol.Name, true, null, c.Line); // K21: a copy for a `closed` type makes a value of it no more than its name does
            CountNamesRead(new ExpressionStatement(body.Line, body));
            return Typed.Error;
        }

        if (!made.Symbol.HasFields)
        {
            CountNamesRead(new ExpressionStatement(body.Line, body)); // the body is made for no field, and what it names counts as read
            model.RecordMade(c, null);
            var unit = new Typed(made, new UnitConstant()); // D8: its value is the bare name, and no argument is made
            RecordOwn(c, n.Name, unit);
            return unit;
        }

        var arguments = new List<Argument>();
        foreach (var field in made.Symbol.ConstructorFields) // the primary constructor's alone: the body computes its own (section 4)
        {
            var pass = new FieldPass(parameter.Name, n.Name, made, field, SubstituteData(made, field.Type));
            var argument = SyntaxCopy.Copy(body, (e, copyOf) => InPass(e, copyOf, pass), (s, copyOf) => InPass(s, copyOf, pass));
            model.RecordMadeArgument(argument);
            madeArguments[argument] = (pass, parameter);
            arguments.Add(new Argument(argument.Line, null, ArgumentWord.None, argument));
        }

        var construction = new CallExpression(c.Line, new NameExpression(n.Line, made.Symbol.Name), [], arguments);
        var typed = CheckConstruction(made.Symbol, construction, made, made.TypeArguments);
        model.RecordType(construction, typed);
        model.RecordMade(c, construction);
        RecordOwn(c, n.Name, typed);
        return typed;
    }

    /// <summary> T33 with D18 and D19: <c>T.From(n)</c> in a copy that binds <c>T</c> to an <c>enum</c> or a <c>flags</c> type, the call
    /// that the type has by its own name (section 4). Null for every other call: one in a copy for another type is refused as a member of
    /// the type parameter (<see cref="NumberOfCopy"/>).
    /// </summary>
    private Typed? CheckFromNumber(CallExpression c)
    {
        if (c.Callee is not MemberAccess { Target: NameExpression n, Member: "From", Conditional: false } || Lookup(n.Name).Variable is not null)
        {
            return null;
        }

        Typed? typed = BoundType(n.Name) switch
        {
            EnumType bound => CheckEnumFrom(bound.Symbol, c),
            FlagsType bound => CheckFlagsFrom(bound.Symbol, c),
            _ => null,
        };
        if (typed is { } value)
        {
            RecordOwn(c, n.Name, value);
        }

        return typed;
    }

    /// <summary>
    /// T33: <c>T.From</c> in a copy where no <c>static</c> member of a limit has the name and <see cref="CheckFromNumber"/> read no call:
    /// <c>syntax</c> with no call where the type has the function (D18, F11), and in a copy for a type of another kind
    /// <c>kind-not-read</c>, as for <c>T.Make</c>. False outside such a copy and for another member.
    /// </summary>
    private bool NumberOfCopy(string name, string member, int line)
    {
        if (member != "From" || BoundType(name) is not { } bound || CurrentCopy() is not { } copy)
        {
            return false;
        }

        if (HasNoKind(name, member, bound, line))
        {
            return true;
        }

        if (bound is EnumType or FlagsType)
        {
            Report(ErrorIds.Syntax, line, $"`{name}.From` is a function, and no value stands here: it is called, `{name}.From(n)` (T33, D18, F11)");
            return true;
        }

        var outermost = copy.Outermost;
        Report( // into the copy's own list, as for a `match` on `T.Kind`
            ErrorIds.KindNotRead,
            outermost.Origin.Line,
            $"`{outermost.Symbol.FullName}`: {Named(copy, bound)} is of the kind `TypeKind.{KindOf(bound)}`, and `{name}.From` in `{copy.Original.FullName}` gives a value of an `enum` or a `flags` type alone (T33, D18)");
        return true;
    }

    /// <summary>T33: checks an argument of the call <c>T.Make</c> became in the pass of its field, which declares the lambda's parameter.</summary>
    private Typed CheckMadeArgument(Expression argument, (FieldPass Pass, Parameter Parameter) made, Func<Typed> check)
    {
        PushScope();
        DeclareChecked(made.Parameter.Name, Types.Error, false, VariableKind.Parameter, made.Parameter.Line, made.Parameter);
        passVariables[frame.Scope.Variables[made.Parameter.Name]] = made.Pass;
        activePasses.Add(made.Pass);
        var typed = check();
        activePasses.RemoveAt(activePasses.Count - 1);
        PopScope();
        return typed;
    }

    /// <summary>A pass's copy of a statement of the body, a block or a branch among them.</summary>
    private Statement InPass(Statement body, FieldPass pass) =>
        SyntaxCopy.Copy(new Block(body.Line, [body], body.Line), (e, copyOf) => InPass(e, copyOf, pass), (s, copyOf) => InPass(s, copyOf, pass)).Statements[0];

    /// <summary>
    /// A pass's copy of an expression that reads the pass's field: <c>f.Default</c> of a field with a default, <c>f.Get(value)</c>, a
    /// conditional whose condition the field decides, with the one side it takes, and an <c>&amp;&amp;</c> or a <c>||</c> whose left side
    /// decides it, that side alone; null for any other expression.
    /// </summary>
    private Expression? InPass(Expression e, Func<Expression, Expression> copyOf, FieldPass pass)
    {
        switch (e)
        {
            case MemberAccess { Target: NameExpression n, Member: "Default", Conditional: false } m when n.Name == pass.Variable && pass is { HasDefault: true, Walked: { } walked }:
                return new DefaultRead(m.Line, walked, walked.Symbol.ConstructorFields.FindIndex(f => ReferenceEquals(f, pass.Field)), pass.Type);
            case ConditionalExpression c when Decided(c.Condition, pass) is { } holds:
                Exclude(holds ? c.Else : c.Then, pass);
                return c with
                {
                    Condition = copyOf(c.Condition),
                    Then = holds ? copyOf(c.Then) : new ExcludedSide(c.Then.Line),
                    Else = holds ? new ExcludedSide(c.Else.Line) : copyOf(c.Else),
                };
            case BinaryExpression { Operator: TokenKind.AmpersandAmpersand or TokenKind.BarBar } b when Decided(b.Left, pass) is { } left && left == (b.Operator == TokenKind.BarBar):
                Exclude(b.Right, pass);
                return copyOf(b.Left);
            default:
                return AttributeAsked(e, pass) ?? (Expression?)FieldGet(e, copyOf, pass);
        }
    }

    /// <summary>A pass's copy of an <c>if</c> whose condition the pass's field decides, the block it never takes empty or gone; null for any other statement.</summary>
    private IfStatement? InPass(Statement s, Func<Expression, Expression> copyOf, FieldPass pass)
    {
        if (s is not IfStatement i || Decided(i.Condition, pass) is not { } holds)
        {
            return null;
        }

        if (!holds)
        {
            Exclude(i.Then, pass);
        }
        else if (i.Else is not null)
        {
            Exclude(i.Else, pass);
        }

        return i with
        {
            Condition = copyOf(i.Condition),
            Then = holds ? (Block)InPass(i.Then, pass) : i.Then with { Statements = [] },
            Else = holds || i.Else is null ? null : InPass(i.Else, pass),
        };
    }

    /// <summary> T33: whether a condition holds in a pass, where what tells of a field decides it: <c>f.HasDefault</c> and
    /// <c>f.InConstructor</c> of this pass or of one around it, <c>!</c> of a decided condition, and <c>&amp;&amp;</c> and <c>||</c>, whose
    /// left side decides them or leaves them to their right side; null for any other condition. What a decided condition excludes, a branch
    /// of an <c>if</c>, a side of <c>c ? a : b</c> or the right side of <c>&amp;&amp;</c> or <c>||</c>, is not checked in the pass, as an
    /// arm of a <c>match</c> on <c>T.Kind</c> that a copy does not take is not (section 4, assumed).
    /// </summary>
    private bool? Decided(Expression condition, FieldPass pass)
    {
        switch (Unwrap(condition))
        {
            case MemberAccess { Target: NameExpression n, Member: "HasDefault" or "InConstructor", Conditional: false } m:
                return (n.Name == pass.Variable ? pass : PassOf(n.Name)) is not { Walked: not null } read ? null : m.Member == "HasDefault" ? read.HasDefault : read.InConstructor;
            case UnaryExpression { Operator: TokenKind.Bang } u:
                return !Decided(u.Operand, pass);
            case BinaryExpression { Operator: TokenKind.AmpersandAmpersand or TokenKind.BarBar } b:
                return Decided(b.Left, pass) is not { } left ? null : left == (b.Operator == TokenKind.BarBar) ? left : Decided(b.Right, pass);
            default:
                return null;
        }
    }

    /// <summary>What the code a pass excludes names counts as read, as what an arm of a <c>match</c> on <c>T.Kind</c> names does that a copy does not take: a variable around the pass, and one the pass declares before that code (<see cref="Declare"/>).</summary>
    private void Exclude(Expression e, FieldPass pass) => Exclude(new ExpressionStatement(e.Line, e), pass);

    private void Exclude(Statement s, FieldPass pass)
    {
        CountNamesRead(s);
        SyntaxCopy.Walk(s, e =>
        {
            if (e is NameExpression n)
            {
                pass.Excluded.Add(n.Name);
            }
        });
    }

    /// <summary>A pass's copy of <c>f.Get(value)</c>, with one value and no name, as <c>(value).Field</c>; null for any other expression.</summary>
    private MemberAccess? FieldGet(Expression e, Func<Expression, Expression> copyOf, FieldPass pass)
    {
        if (e is MemberAccess earlier && fieldGets.TryGetValue(earlier, out var outer))
        {
            var again = earlier with { Target = copyOf(earlier.Target) }; // a pass of a loop inside a pass: the outer read keeps its pass
            fieldGets[again] = outer;
            return again;
        }

        if (e is not CallExpression { Callee: MemberAccess { Target: NameExpression target, Member: "Get", Conditional: false }, TypeArguments.Count: 0, Arguments: [{ Name: null, Mut: false } argument] } call
            || target.Name != pass.Variable || pass.Walked is null)
        {
            return null;
        }

        var read = new MemberAccess(call.Line, new ParenthesizedExpression(argument.Value.Line, copyOf(argument.Value)), pass.Field.Name, false);
        fieldGets[read] = pass;
        return read;
    }

    /// <summary>The variable's pass where it is the variable of a loop over <c>T.Fields</c>: <c>f.Name</c> and <c>f.Type</c> in a lambda capture no <c>f</c>, which holds no value.</summary>
    private FieldPass? PassOf(string name) => Lookup(name, capture: false).Variable is { } v && passVariables.TryGetValue(v, out var pass) ? pass : null;

    /// <summary><c>f</c> of a loop over <c>T.Fields</c>, <c>T.Cases</c> or <c>T.Values</c> where it stands as a value, or with a member or a call it does not have: <c>syntax</c> (section 4, assumed).</summary>
    private Typed FieldVariableAsValue(FieldPass pass, int line)
    {
        var f = pass.Variable;
        if (pass.At >= 0)
        {
            Report(ErrorIds.Syntax, line, $"`{f}` walks the values of `{pass.TypeName}`, and stands only in `{f}.Name`, `{f}.Value`, `{f}.Number`, `{f}.Has<A>()` and `{f}.Attribute<A>()` (T33)");
            return Typed.Error;
        }

        if (pass.Walked is null)
        {
            Report(ErrorIds.Syntax, line, $"`{f}` walks the cases of `{pass.TypeName}`, and stands only in `{f}.Name`, `{f}.Type` as a type, `{f}.Has<A>()`, `{f}.Attribute<A>()` and `{f}.Is<V>()` (T33)");
            return Typed.Error;
        }
        Report(ErrorIds.Syntax, line, $"`{f}` walks the fields of `{pass.TypeName}`, and stands only in `{f}.Name`, `{f}.Type` as a type, `{f}.Get(value)`, `{f}.HasDefault`, `{f}.Default`, `{f}.InConstructor`, `{f}.Has<A>()`, `{f}.Attribute<A>()` and `{f}.Is<A>()` (T33, D25)");
        return Typed.Error;
    }

    /// <summary>
    /// <c>f.Name</c>, a constant <c>string</c>, <c>f.HasDefault</c> and <c>f.InConstructor</c>, constants of the type <c>bool</c>, and
    /// <c>f.Default</c> of a field without a default value, <c>unknown-name</c>: that field has no such member (section 4, assumed; one
    /// with a default is a <see cref="DefaultRead"/>); null for any other member, whose <c>f</c> the check of a name finds no value
    /// (<see cref="FieldVariableAsValue"/>).
    /// </summary>
    private Typed? PassMember(MemberAccess m)
    {
        if (m is not { Target: NameExpression n, Member: "Name" or "HasDefault" or "InConstructor" or "Default" or "Value" or "Number", Conditional: false } || PassOf(n.Name) is not { } pass
            || (m.Member != "Name" && (m.Member is "Value" or "Number" ? pass.At < 0 : pass.Walked is null)))
        {
            return null;
        }

        if (m.Member is "Value" or "Number")
        {
            return ValueMember(pass, m);
        }
        if (m.Member == "Default")
        {
            var f = pass.Variable;
            Report(ErrorIds.UnknownName, m.Line, $"the field `{pass.Field.Name}` of `{pass.Walked!.Text}` has no default value for `{f}.Default` to read: write `{f}.HasDefault ? {f}.Default : ...`, or read it in an `if {f}.HasDefault` (T33, D11)");
            return Typed.Error;
        }

        return m.Member == "Name" ? new Typed(Types.String, new StringConstant(Folders.Bare(pass.Field.Name))) : new Typed(Types.Bool, new BoolConstant(m.Member == "HasDefault" ? pass.HasDefault : pass.InConstructor));
    }

    /// <summary>
    /// D25, T33: the two questions to a pass's field, each a constant <c>bool</c>: <c>f.Has&lt;KeyAttribute&gt;()</c>, whether an attribute before it
    /// is of the type named or of one derived from it, as C#'s <c>IsDefined</c> reads it, and <c>f.Is&lt;K&gt;()</c>, whether its type is the one
    /// named. Null for every other call.
    /// </summary>
    private Typed? CheckFieldQuestion(CallExpression c)
    {
        if (c.Callee is not MemberAccess { Target: NameExpression n, Member: "Has" or "Is" or "Attribute", Conditional: false } asked || PassOf(n.Name) is not { } pass)
        {
            return null;
        }

        if (asked.Member == "Is" && pass.At >= 0)
        {
            return FieldVariableAsValue(pass, c.Line); // a value has no type of its own to ask for
        }
        if (c.TypeArguments.Count != 1 || c.Arguments.Count > 0)
        {
            Report(ErrorIds.Syntax, c.Line, asked.Member == "Is"
                ? $"`{n.Name}.Is` takes one type and no value, `{n.Name}.Is<int>()` (T33)"
                : $"`{n.Name}.{asked.Member}` takes the type of one attribute and no value, `{n.Name}.{asked.Member}<KeyAttribute>()` (T33, D25)");
            return Typed.Error;
        }

        var type = Resolve(c.TypeArguments[0]);
        if (Types.IsError(type))
        {
            return Typed.Error;
        }

        if (asked.Member == "Is")
        {
            return new Typed(Types.Bool, new BoolConstant(Types.Same(pass.Type, type)));
        }

        return AttributeOf(type, c.Line) is { } wanted ? new Typed(Types.Bool, new BoolConstant(pass.Field.Attributes.Any(a => a.Type.Chain.Contains(wanted)))) : Typed.Error;
    }

    /// <summary>
    /// D25, T33: <c>T.Fields.Count(f => ...)</c> in a copy, a constant <c>int</c>: how many of the fields a loop over <c>T.Fields</c> walks the
    /// condition holds for, which each field's pass knows while the program compiles; the same of <c>T.Cases</c> and <c>T.Values</c>. Null where the call is none of these.
    /// </summary>
    private Typed? CheckFieldsCount(CallExpression c) => WhileCompiling(() => CountFields(c));

    private Typed? CountFields(CallExpression c)
    {
        if (c.Callee is not MemberAccess { Target: MemberAccess { Target: NameExpression n, Member: var member, Conditional: false }, Member: "Count", Conditional: false } || !IsWalked(member)
            || Lookup(n.Name, capture: false).Variable is not null || BoundType(n.Name) is not { } bound || CurrentCopy() is not { } copy)
        {
            return null;
        }

        if (c.TypeArguments.Count != 0
            || c.Arguments is not [{ Name: null, Mut: false, Value: LambdaExpression { Parameters: [{ Mut: false, Type: null } parameter], ExpressionBody: { } body } }])
        {
            Report(ErrorIds.Syntax, c.Line, $"`{n.Name}.{member}.Count` takes one lambda of one parameter with no type, whose body is a condition, `{n.Name}.{member}.Count({member switch { "Fields" => "f", "Cases" => "c", _ => "v" }} => ...)` (T33)");
            return Typed.Error;
        }

        if (PassesOver(parameter.Name, n.Name, member, bound, copy, c.Line) is not { } walked)
        {
            CountNamesRead(new ExpressionStatement(body.Line, body));
            return Typed.Error;
        }

        model.RecordAnswered(body.Span);
        var count = 0;
        foreach (var pass in walked)
        {
            var condition = SyntaxCopy.Copy(body, (e, copyOf) => AttributeAsked(e, pass) ?? (Expression?)FieldGet(e, copyOf, pass));
            var holds = CheckMadeArgument(condition, (pass, parameter), () =>
            {
                CheckCondition(condition);
                return model.TypeOf(condition);
            });
            if (holds.IsError || !Types.Same(holds.Type, Types.Bool))
            {
                return Typed.Error; // said at the first field, and the same for the next
            }

            var whole = $"the condition of `{n.Name}.{member}.Count`";
            if ((holds.Constant ?? Evaluated(condition, whole, body.Line, () =>
                NotSupported(body.Line, $"a condition of `{n.Name}.{member}.Count` that the build does not know while the program compiles (T33)"))?.Constant) is not BoolConstant known)
            {
                return Typed.Error;
            }

            count += known.Value ? 1 : 0;
        }

        return new Typed(Types.Int, new IntegerConstant(count));
    }

    /// <summary>
    /// T33: the <c>data</c> type whose fields <c>T.Fields</c> names in a copy; null, and reported, where the copy binds an interface, a secret or a
    /// type of another kind, which is <c>kind-not-read</c> (section 4, assumed).
    /// </summary>
    private DataType? WalkedBy(string name, KurzType bound, Copy copy, int line)
    {
        if (HasNoKind(name, "Fields", bound, line) || SecretInCopy(copy, bound, name, "Fields"))
        {
            return null;
        }

        if (bound is DataType walked)
        {
            return walked;
        }

        ReportOtherKind(copy, bound, $"`{name}.Fields` in `{copy.Original.FullName}` walks the fields of a `data` type");
        return null;
    }

    /// <summary><c>(value).Field</c>, what <c>f.Get(value)</c> became: its value is of the type the loop walks, or one derived from it.</summary>
    private Typed CheckFieldGet(MemberAccess m, FieldPass pass)
    {
        var walked = pass.Walked!; // a pass over the cases of a union makes none (FieldGet)
        var target = CheckExpression(m.Target, walked);
        if (target.IsError)
        {
            return Typed.Error;
        }

        if (!Types.Assignable(target.Type, walked))
        {
            ReportMismatch(target.Type, walked, m.Line, $"`{pass.Variable}.Get` reads a field of {Types.A(walked)}, not of {Types.A(target.Type)}", "T33");
            return Typed.Error;
        }

        return Narrowed(m, MemberOf(target.Type, m.Member, m.Line));
    }

    /// <summary>
    /// <c>f.Type</c> as a type in a pass, the field's type; a value of an enum where a type stands, <c>Say&lt;Mode.Loud&gt;</c> of a
    /// <c>Say&lt;T&gt;</c>, is <c>type-mismatch</c> (T35, T1); any other dotted name as a type is <c>not supported</c>.
    /// </summary>
    private KurzType ResolveDotted(NamedType n)
    {
        var dot = n.Name.IndexOf('.');
        if (n.Name[(dot + 1)..] == "Type" && n.TypeArguments.Count == 0 && PassOf(n.Name[..dot]) is { } pass)
        {
            return pass.At < 0 ? pass.Type : FieldVariableAsValue(pass, n.Line).Type; // a value's type is the copy's, `T`
        }

        if (n.Name[(dot + 1)..] == "Type" && n.TypeArguments.Count == 0 && Lookup(n.Name[..dot], capture: false).Variable is { } v
            && textFieldTypes.TryGetValue(v, out var onText))
        {
            return onText; // T34: the field's type on the function's text, which the walk reads (KeepFieldTypeOfText)
        }

        if (n.TypeArguments.Count == 0 && usesBound.TryGetValue(n.Name, out var used))
        {
            return used; // T33: `t.V` in a condition of `Table.Uses.Count`
        }

        if (FieldTypeWritten(n) is { } ofField)
        {
            return ofField; // T33, D25: `V.FieldType<KeyAttribute>`
        }

        if (PartWritten(n) is { } part)
        {
            return part; // T33: `T.Item`
        }

        var last = n.Name.LastIndexOf('.');
        if (n.TypeArguments.Count == 0 && enums.TryGetValue(n.Name[..last], out var named) && named.Values.Contains(n.Name[(last + 1)..]))
        {
            Report(ErrorIds.TypeMismatch, n.Line, $"`{n.Name}` is a value of `{named.Name}`, where a type stands (T35, T1)");
            return Types.Error;
        }

        NotSupported(n.Line, $"a dotted name as a type, `{n.Name}`, but `f.Type` of a loop over `T.Fields` or `T.Cases`, and `T.Item`, `T.Key`, `T.Value`, `T.Inner` and `T.FieldType<A>` of a type parameter (T33)");
        return Types.Error;
    }

    /// <summary>The variables a body that a copy does not read names, which count as read there, as a use in a branch that never runs counts.</summary>
    private void CountNamesRead(Statement body)
    {
        SyntaxCopy.Walk(body, e =>
        {
            if (e is NameExpression n && frame.Scope is { } scope)
            {
                for (var s = scope; s is not null; s = s.Parent)
                {
                    if (s.Variables.TryGetValue(n.Name, out var v))
                    {
                        v.Read = true;
                        break;
                    }
                }
            }
        });
    }
}
