using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary> T19: the limits of type parameters, <c>T: Shape</c> and <c>T: Animal + Named</c>. A type argument, inferred or written,
/// meets an interface limit where it is a class that implements the interface, itself or through a base (K6), the interface itself, or
/// a type parameter whose own limits name it; it meets a class limit where it is the class or a class derived from it, or a type
/// parameter whose own class limit is one; every type that has a text meets an interface whose only member is <c>string Text()</c>
/// (A10). A value of a type parameter reaches the methods of its limits, in a function checked on its text and in a copy of one that
/// reads its type (T33) alike.
/// </summary>
public sealed partial class Checker
{
    /// <summary>
    /// T19: a limit that a type argument does not meet: the parameter, the name of the interface or the class, which of the two, and the
    /// argument; of <c>Crosses</c>, what the argument reaches that does not cross (<see cref="MeetsCrosses"/>), and the build's limit where
    /// it crosses only past one, which is <c>not supported</c> (<see cref="ReportUnmet"/>); of <c>Key</c>, why it is no key of a map, and
    /// why the build reads no key of it (<see cref="MeetsKey"/>).
    /// </summary>
    private readonly record struct UnmetLimit(TypeParameterSymbol Parameter, string Limit, bool Class, KurzType Argument, string? Why = null, string? Unread = null);

    /// <summary> T19, T33: in a copy of a function that reads its type, each parameter and local whose type in the function's text
    /// names a type parameter, with that type: through one whose type is a type parameter with limits the copy reaches the limits'
    /// members alone, and through each a call meets a limit by the type parameter's own limits.
    /// </summary>
    private readonly Dictionary<VariableSymbol, KurzType> views = new(ReferenceEqualityComparer.Instance);

    /// <summary>T19, T33: in a copy, each call whose result, as the function's text writes it, names one of the function's type parameters, with that type.</summary>
    private readonly Dictionary<CallExpression, KurzType> writtenResults = new(ReferenceEqualityComparer.Instance);

    /// <summary>T19, T33 (issue K1095): in a copy, each lambda whose type, as the function's text writes it, names one of the function's type parameters, with that type.</summary>
    private readonly Dictionary<LambdaExpression, FunctionType> writtenLambdas = new(ReferenceEqualityComparer.Instance);

    /// <summary>T19, T33 (issue K1095): in a copy, each <c>attempt</c> whose block gives a value whose type the function's text writes so, with the union of that type and the crash (U46).</summary>
    private readonly Dictionary<AttemptExpression, UnionType> writtenAttempts = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// T19, T33 (issue K1095): in a copy, the type each value about to be read stands for as the function's text writes it, of a lambda, whose
    /// check takes it for its parameters without a type, a list literal, for its items, and a <c>loop</c>, for its breaks (<see cref="GiveText"/>).
    /// </summary>
    private readonly Dictionary<Expression, KurzType> givenTexts = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// T19: whether a type argument meets an interface limit. A class meets it by naming the interface, itself or through a base (K6),
    /// and an interface meets its own; a type parameter meets it through its own limits alone, an interface among them or a
    /// class limit that names it; a union, a nullable type, a data type and a built-in type meet none, but an interface
    /// whose only member is <c>string Text()</c>, which every type that has a text meets (A10), but a secret, whose own text no program
    /// asks for (H8). The error type meets every limit, so that nothing more is reported (E1).
    /// </summary>
    private bool Meets(KurzType type, InterfaceSymbol face) => type switch
    {
        ErrorType => true,
        _ when face.TextOnly => HasText(type) && Types.SecretOf(Types.NonNull(type) ?? type) is null,
        ClassType c => c.Symbol.Implements(face),
        InterfaceType i => ReferenceEquals(i.Symbol, face),
        TypeParameterType p => p.Symbol.LimitUnread || p.Symbol.Limits.Contains(face) || (p.Symbol.ClassLimit?.Implements(face) ?? false),
        _ => false,
    };

    /// <summary>
    /// T19: whether a type argument meets a class limit: the class itself or a class derived from it (K6), and a type parameter
    /// whose own class limit is one; no other type, an interface type among them. The error type meets it (E1).
    /// </summary>
    private static bool Meets(KurzType type, ClassSymbol limit) => type switch
    {
        ErrorType => true,
        ClassType c => c.Symbol.HasBaseOrIs(limit),
        TypeParameterType p => p.Symbol.LimitUnread || (p.Symbol.ClassLimit?.HasBaseOrIs(limit) ?? false),
        _ => false,
    };

    /// <summary>
    /// T19: the first limit a type argument does not meet, in the order of the type parameters, the class limit before the interfaces and
    /// <c>Crosses</c> and <c>Key</c> after them; null where each meets all.
    /// </summary>
    private UnmetLimit? Unmet(IEnumerable<(TypeParameterSymbol Parameter, KurzType Argument)> pairs)
    {
        foreach (var (parameter, argument) in pairs)
        {
            if (parameter.ClassLimit is { } limit && !Meets(argument, limit))
            {
                return new UnmetLimit(parameter, limit.Name, true, argument);
            }

            foreach (var face in parameter.Limits)
            {
                if (!Meets(argument, face))
                {
                    return new UnmetLimit(parameter, face.Name, false, argument);
                }
            }

            if (parameter.Crosses && MeetsCrosses(argument) is var (meets, why, unread) && (!meets || unread is not null))
            {
                return new UnmetLimit(parameter, CrossesLimit, false, argument, why, unread);
            }

            if (parameter.Keys && MeetsKey(argument) is var (no, unbuilt) && (no is not null || unbuilt is not null))
            {
                return new UnmetLimit(parameter, KeyLimit, false, argument, no, unbuilt);
            }
        }

        return null;
    }

    /// <summary>
    /// T19: the type arguments of the types a declaration names while what their limits ask of them is not read, each with the line and the
    /// name of the type; null once every declaration is read (<see cref="JudgeLimits"/>).
    /// </summary>
    private List<(IReadOnlyList<(TypeParameterSymbol Parameter, KurzType Argument)> Pairs, int Line, string Of)>? unjudgedLimits = [];

    /// <summary>
    /// T19: whether the type arguments of the type <paramref name="of"/>, written at <paramref name="line"/>, meet the limits of its type
    /// parameters, with the error there where one does not. A limit that asks what no declaration gave the argument so far is judged once
    /// it did, so that the order of two declarations decides nothing (issue K1037), and the type stands in the meantime.
    /// </summary>
    private bool MeetsLimits(IReadOnlyList<TypeParameterSymbol> parameters, IReadOnlyList<KurzType> arguments, int line, string of)
    {
        var pairs = parameters.Zip(arguments).ToList();
        if (unjudgedLimits is not null && pairs.Any(AsksUnread))
        {
            if (!dropped.Contains(true))
            {
                unjudgedLimits.Add((pairs, line, of));
            }

            return true;
        }

        if (Unmet(pairs) is { } unmet)
        {
            ReportUnmet(unmet, line, of);
            return false;
        }

        return true;
    }

    /// <summary>
    /// T19: whether a limit asks of a type argument what the declarations read so far do not say: of a type that names one of the program's
    /// its fields, its base and its interfaces, which are read once <see cref="unresolvedKeys"/> is judged, and, where the limit is met by a
    /// text (A10), the <c>Text()</c> of one, whose types are resolved after them.
    /// </summary>
    private bool AsksUnread((TypeParameterSymbol Parameter, KurzType Argument) pair) =>
        (pair.Parameter.HasLimits || pair.Parameter.Crosses || pair.Parameter.Keys) && NamesDeclared(pair.Argument) && (unresolvedKeys is not null || pair.Parameter.Limits.Any(face => face.TextOnly));

    /// <summary>Whether a type is or holds one that a declaration gives its members, its base or its limits.</summary>
    private static bool NamesDeclared(KurzType type) => type switch
    {
        DataType or ClassType or ActorType or InterfaceType or WeakRefType or TypeParameterType or UnionType { Named: not null } => true,
        ListType l => NamesDeclared(l.Element),
        MapType m => NamesDeclared(m.Key) || NamesDeclared(m.Value),
        UnionType u => u.Cases.Any(NamesDeclared),
        _ => false,
    };

    /// <summary>
    /// T19: judges the noted type arguments of <see cref="MeetsLimits"/>: the ones whose limits ask nothing more once every class has its
    /// fields, its base and its interfaces, and, where <paramref name="last"/>, every other once each type has its methods; a type that the
    /// checker resolves twice, a field's of a <c>data</c> body, has one error (E1).
    /// </summary>
    private void JudgeLimits(bool last)
    {
        var noted = unjudgedLimits ?? [];
        unjudgedLimits = last ? null : [.. noted.Where(n => n.Pairs.Any(AsksUnread))];
        foreach (var (pairs, line, of) in noted.Where(n => last || !n.Pairs.Any(AsksUnread)).DistinctBy(n => (n.Line, n.Of, string.Join(", ", n.Pairs.Select(p => p.Argument.Text)))))
        {
            if (Unmet(pairs) is { } unmet)
            {
                ReportUnmet(unmet, line, of);
            }
        }
    }

    /// <summary> U1, T19: whether a type argument meets <c>Crosses</c>, by its structure, as Rust's <c>Send</c> is met: a type whose value
    /// crosses into an actor with no word (U12, <see cref="CrossingOf"/>), and a type parameter whose own limits name <c>Crosses</c>; else
    /// what it reaches that needs a word, that never crosses or that is a pointer or a view. A type that crosses only past a limit of the
    /// build, a handle of section 12 among them, gives that limit, which is <c>not supported</c> <i>(assumed: the build's reading)</i>. The
    /// error type meets it (E1).
    /// </summary>
    private (bool Meets, string? Why, string? Unread) MeetsCrosses(KurzType argument)
    {
        if (argument is ErrorType)
        {
            return (true, null, null);
        }

        if (argument is TypeParameterType p)
        {
            return (p.Symbol.LimitUnread || p.Symbol.Crosses, null, null);
        }

        var (kind, why, limit, raw) = CrossingOf(argument);
        return raw is not null ? (false, $"{raw}, which crosses into no actor (U12, R19, T19)", null)
            : kind == ActorCrossing.NeedsWord ? (false, $"{why}, and crosses into an actor only with `copy` or `move` (U12, T19)", null)
            : kind == ActorCrossing.MoveAlone ? (false, $"{why}, which crosses into an actor only with `move` (U12, T19)", null)
            : kind == ActorCrossing.Never ? (false, $"{why}, which no word makes cross into an actor (U12, T19)", null)
            : (true, null, limit);
    }

    /// <summary> M9, T19: why a type argument is no key of a map, and so does not meet <c>Key</c>, as <see cref="RefusesMapKey"/> judges the key of a map the program writes: a type
    /// <c>==</c> does not take, a class whose <c>equal by</c> names a <c>mut</c> field (K12), a <c>TextBuilder</c> (X15), a type that is or reaches a <c>weak</c> reference (R3), and a
    /// type parameter whose own limits do not name <c>Key</c>; or why the build reads no key of it, a <c>decimal</c>, which is <c>not supported</c>. Both null where it meets it, the
    /// error type among them (E1).
    /// </summary>
    private (string? No, string? Unbuilt) MeetsKey(KurzType argument) => argument switch
    {
        ClassType { Symbol: var tag } when tag.EqualBy.FirstOrDefault(f => f.Mut) is { } changing =>
            ($"its `equal by` names the `mut` field `{changing.Name}`, so its hash changes where the field is assigned (K12)", null),
        TextBuilderType => ("it is made to change in place, and a map holds its key by its hash (K12, X15)", null),
        _ => KeyOf(argument) switch
        {
            (KeyFault.Mismatch, var why) => ($"{why} (M9, T18)", null),
            (KeyFault.Weak, var why) => ($"{why} (M9, R3)", null),
            (KeyFault.Unbuilt, var why) => (null, why),
            _ => (null, null),
        },
    };

    /// <summary>
    /// T19: an unmet limit at <paramref name="line"/>, <c>type-mismatch</c> with <see cref="UnmetText"/>, or for an argument of
    /// <c>Crosses</c> that crosses only past a limit of the build, that limit, <c>not supported</c> (<see cref="MeetsCrosses"/>), as one of
    /// <c>Key</c> whose hash is not built (<see cref="MeetsKey"/>).
    /// </summary>
    private void ReportUnmet(UnmetLimit unmet, int line, string of)
    {
        if (unmet is { Unread: { } unbuilt, Limit: KeyLimit })
        {
            NotSupported(line, $"a key of type `{unmet.Argument}`, given to `{unmet.Parameter.Name}` of `{of}`, whose limit is `{KeyLimit}`: {unbuilt} (M9, T19)");
        }
        else if (unmet.Unread is { } unread)
        {
            NotSupported(line, $"{unread}, given to `{unmet.Parameter.Name}` of `{of}`, whose limit `{CrossesLimit}` the build does not meet with it (U12, T19)");
        }
        else
        {
            Report(ErrorIds.TypeMismatch, line, UnmetText(unmet, of));
        }
    }

    /// <summary>
    /// T19: the message of an unmet limit, naming the type, the limit, the parameter and the function or data type that declares it;
    /// for a type parameter of the caller, the limit it lacks; for a class limit, that the type does not derive from the class, a
    /// text of this change's wording; for <c>Crosses</c>, what the type reaches that does not cross (U1, this change's wording); for
    /// <c>Key</c>, why the type is no key (M9). The
    /// branch for an argument that crosses only past a limit of the build is reached from <c>WhyNot</c> in <c>Checker.Calls.cs</c> alone,
    /// as the reason a function does not fit a call (F13): <see cref="ReportUnmet"/> says <c>not supported</c> for such an argument.
    /// </summary>
    private static string UnmetText(UnmetLimit unmet, string of) =>
        unmet.Argument is TypeParameterType own
            ? $"`{own.Symbol.Name}` has no limit `{unmet.Limit}`, which `{unmet.Parameter.Name}` of `{of}` requires (T19)"
            : unmet.Class
                ? $"`{unmet.Argument.Text}` does not derive from `{unmet.Limit}`, the limit of `{unmet.Parameter.Name}` of `{of}` (T19)"
                : unmet is { Limit: KeyLimit, Why: { } no }
                    ? $"`{unmet.Argument.Text}` does not meet `{KeyLimit}`, the limit of `{unmet.Parameter.Name}` of `{of}`: {no}"
                : unmet is { Limit: KeyLimit, Unread: { } unbuilt }
                    ? $"`{unmet.Argument.Text}`, given to `{unmet.Parameter.Name}` of `{of}`, whose limit is `{KeyLimit}`, is no key the build reads: {unbuilt} (M9, T19)"
                : unmet.Limit == CrossesLimit && unmet.Unread is null
                    ? $"`{unmet.Argument.Text}` does not meet `{CrossesLimit}`, the limit of `{unmet.Parameter.Name}` of `{of}`: it reaches {unmet.Why}"
                    : unmet.Limit == CrossesLimit
                        ? $"`{unmet.Argument.Text}` crosses into an actor past a limit of the build, {unmet.Unread}, and `{CrossesLimit}` is the limit of `{unmet.Parameter.Name}` of `{of}` (U12, T19)"
                        : $"`{unmet.Argument.Text}` does not implement `{unmet.Limit}`, the limit of `{unmet.Parameter.Name}` of `{of}` (T19)";

    /// <summary>
    /// T19: a call of a method on a value of a type parameter: the methods of the name its limits declare, picked as a call of a name
    /// picks them (F13), so that one that two limits declare with the same parameters is <c>ambiguous-call</c>, with a text that names
    /// the method and both limits (a default of issue K605; the text is this change's wording); where a class limit alone declares the
    /// name, the call is read as a call on a value of the class (K7, F9); a name none of them declares, every name where it has none,
    /// is <c>unknown-name</c>. A field and a property of a class limit are <c>not supported</c> (<see cref="LimitField"/>). The
    /// method of a limit that a type meets by its text alone gives, in each copy, the text of the type the copy binds. A limit
    /// that is not read reports nothing more (E1).
    /// </summary>
    private Typed CallThroughLimits(TypeParameterSymbol parameter, MemberAccess m, CallExpression c)
    {
        if (parameter.LimitUnread || (parameter.ClassLimit is { } fielded && LimitField(parameter, fielded, m.Member, m.Line)))
        {
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        var methods = parameter.Limits.SelectMany(face => face.Methods.Where(f => f.Name == m.Member)).ToList();
        var own = parameter.ClassLimit is { } limit ? MethodsOf(limit, m.Member) : null;
        if (methods.Count == 0 && own is not null)
        {
            return CallMethod(new ClassType(parameter.ClassLimit!), m, c, null); // as a call on a value of the class, K7, F9
        }

        methods.InsertRange(0, own?.Where(f => !f.IsStatic && Visible(f)) ?? []);
        if (methods.Count == 0)
        {
            Report(ErrorIds.UnknownName, m.Line, $"{Types.A(new TypeParameterType(parameter))} has no member `{m.Member}` (V10)");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        // F13, F12: a method that two limits declare with the same parameters fits every call that fits either alike, so the pick reads
        // the first of them, and a call it picks is `ambiguous-call`
        var distinct = methods.Where((f, i) => !methods.Take(i).Any(g => SameParameters(f, g))).ToList();
        var typed = ResolveCall(distinct, c, null, out var picked, CallKind.Method);
        if (picked is not null && methods.FirstOrDefault(g => !ReferenceEquals(g, picked) && SameParameters(g, picked)) is { } twin)
        {
            Report(ErrorIds.AmbiguousCall, c.Line, $"`{m.Member}` is declared with the same parameters by the limits `{LimitOf(picked, parameter)}` and `{LimitOf(twin, parameter)}` of `{parameter.Name}`, so the call fits both (F13, T19)");
            return Typed.Error;
        }

        return typed;
    }

    /// <summary>T19: the name of the limit that gives a method: its interface, or the class limit for a method of the class's chain.</summary>
    private static string LimitOf(FunctionSymbol method, TypeParameterSymbol parameter) => method.Interface?.Name ?? parameter.ClassLimit!.Name;

    /// <summary> T19: a field or a property of a class limit read or called through a value of the type parameter, <c>item.Side</c>. A
    /// property is what issue K605 gives a body through its limit, which the build does not read; a field is no such member, refused
    /// as a reading of the build; both are <c>not supported</c>, with a text that names the member and the limit.
    /// </summary>
    private bool LimitField(TypeParameterSymbol parameter, ClassSymbol limit, string member, int line)
    {
        if (limit.Chain.Any(k => k.Field(member) is not null))
        {
            NotSupported(line, $"the field `{member}` of the limit `{limit.Name}` of `{parameter.Name}`, read through a value of it (T19)");
            return true;
        }

        if (Property(limit, member) is not null)
        {
            NotSupported(line, $"the property `{member}` of the limit `{limit.Name}` of `{parameter.Name}`, read through a value of it (T19)");
            return true;
        }

        return false;
    }

    /// <summary>
    /// T19: a member of a value of a type parameter read without a call: a field or a property of its class limit is <c>not
    /// supported</c> (<see cref="LimitField"/>), a method of a limit is a method named without a call, <c>not supported</c> as a class's is
    /// (K7, F11), and any other name is <c>unknown-name</c> (V10); a limit that is not read reports nothing more (E1).
    /// </summary>
    private Typed MemberOfParameter(TypeParameterSymbol parameter, string member, int line)
    {
        if (parameter.LimitUnread || (parameter.ClassLimit is { } limit && LimitField(parameter, limit, member, line)))
        {
            return Typed.Error;
        }

        if (parameter.Limits.Any(face => face.Methods.Any(f => f.Name == member)) || (parameter.ClassLimit is { } own && MethodsOf(own, member) is not null))
        {
            NotSupported(line, "a method as a value, named without a call (K7, F11)"); // a limit's method, as a class's
            return Typed.Error;
        }

        Report(ErrorIds.UnknownName, line, $"{Types.A(new TypeParameterType(parameter))} has no member `{member}` (V10)");
        return Typed.Error;
    }

    /// <summary>
    /// T19, V10: a member named through a type parameter itself, <c>T.Make()</c> or <c>T.Size</c>, where T33 reads none, on the
    /// function's text and in a copy alike, but for <c>T.From</c> in a copy (<see cref="NumberOfCopy"/>). A <c>static</c> member of its class limit is what issue K605 gives
    /// a body, which the build does not read: <c>not supported</c>, with a text that names it; any other name is
    /// <c>unknown-name</c>, with a text that names the parameter and the member (this change's wording). A parameter that holds a
    /// constant (T35) is no such name; a limit that is not read reports nothing more (E1).
    /// </summary>
    private bool TypeParameterMember(string name, string member, int line)
    {
        var parameter = TypeParameter(name) is { Constant: null } own ? own
            : BoundType(name) is not null ? CurrentCopy()?.Original.TypeParameters.FirstOrDefault(p => p.Name == name)
            : null;
        if (parameter is null && BoundType(name) is null)
        {
            return false;
        }

        if (parameter is { LimitUnread: true })
        {
            return true;
        }

        if (parameter?.ClassLimit is { } limit && (limit.Chain.Any(k => k.StaticField(member) is not null) || (MethodsOf(limit, member)?.Any(f => f.IsStatic) ?? false)))
        {
            NotSupported(line, $"the `static` member `{member}` of the limit `{limit.Name}`, reached through `{name}` (T19)");
            return true;
        }

        if (NumberOfCopy(name, member, line))
        {
            return true;
        }

        Report(
            ErrorIds.UnknownName,
            line,
            member == "From" && TypeParameter(name) is { Constant: null }
                ? $"`{name}.From` names no `static` member of a limit of `{name}`, and gives the value of an `enum` or a `flags` type by its number only in a function that reads its type, by `{name}.Kind`, or passes `{name}` to one that does (V10, T19, T33)"
                : $"`{name}.{member}` names no `static` member of a limit of `{name}` (V10, T19)");
        return true;
    }

    /// <summary> T19, T33: in a copy, the type in the function's text of a value whose type there names one of the function's type
    /// parameters: a parameter or a local, an item of a list or a map, a field of a <c>data</c> value, each also after <c>?.</c> or
    /// <c>?[</c>, the result of a call of a function or of such a value of a function type, a <c>with</c> on such a value, the value
    /// after <c>??</c>, a list of such items, a <c>match</c> and an <c>else</c>, and a keyword's use by its value (J11); a
    /// field and a property of an instance of a generic class, a part of a list and what a member of a list or a map gives (issue K1082);
    /// a lambda, by what its body gives, an <c>attempt</c>, by what its block gives, and a member of a parallel view (issue K1095); null
    /// for every other value, which is read on the type the copy binds.
    /// </summary>
    private KurzType? View(Expression target) => CurrentCopy() is null ? null : Unwrap(target) switch
    {
        NameExpression n when Lookup(n.Name, capture: false).Variable is { } variable && views.TryGetValue(variable, out var written) => written,
        ChainValue chain => View(chain.Of) is { } of ? Types.NonNull(of) ?? of : null, // N5: the value before a call after `?.`, where the chain did not stop
        IndexExpression x => Through(View(x.Target), x.Conditional || InChain(x.Target), target => target switch
        {
            ListType list => Unwrap(x.Index) is RangeExpression ? list : list.Element, // M9: a part is a list
            MapType map => map.Entry, // M9: an entry or `null`
            _ => null,
        }),
        MemberAccess m => Through(View(m.Target), m.Conditional || InChain(m.Target), target => target switch
        {
            DataType d when d.Symbol.Field(m.Member) is { } field => Types.Substitute(field.Type, d.Symbol.TypeParameters.Zip(d.TypeArguments).ToDictionary(p => p.First, p => p.Second)),
            ClassType { Symbol: var k } => k.Field(m.Member)?.Type ?? Property(k, m.Member)?.ReturnType, // an instance of a generic class holds its own types
            _ => null,
        }),
        ListLiteral { Items.Count: > 0 } l when Agreed(l.Items, null) is { } item => new ListType(item),
        CallExpression c when writtenResults.TryGetValue(c, out var result) =>
            Unwrap(c.Callee) is MemberAccess m && (m.Conditional || InChain(m.Target)) ? Types.Nullable(result) : result, // N5
        CallExpression { Callee: MemberAccess m } when Through(View(m.Target), m.Conditional || InChain(m.Target), target => (target, m.Member) switch
        {
            (ListType list, "Parallel") => new ParallelViewType(list.Element), // Z9
            (MapType map, "Remove") => map.Entry,
            _ => null,
        }) is { } given => given,
        CallExpression { Callee: var callee } when View(callee) is { } called && (Types.NonNull(called) ?? called) is FunctionType function => function.Result,
        WithExpression w => View(w.Target),
        BinaryExpression { Operator: TokenKind.QuestionQuestion } b when View(b.Left) is { } left => Types.NonNull(left),
        MatchExpression m => Agreed(ArmValues(m.Arms), null),
        ConditionalExpression c => Agreed(new[] { c.Then, c.Else }.Where(side => side is not ExcludedSide), null), // T40: the view of either side, as of a `match`'s arms, and of the one a pass reads (T33)
        LoopExpression l => Agreed(LoopValues(l), null), // C11: the values its breaks give, as a `match`'s arms
        ElseExpression { Call: CallExpression or AttemptExpression } x when View(x.Call) is { } whole => Agreed(ArmValues(x.Arms), SuccessOf(whole) ?? whole),
        KeywordExpression { Query: true } q => queryViews.GetValueOrDefault(q), // Q7: read where its rows' names stood
        KeywordExpression k => Agreed(ValueOf(k.Expansion), null), // J11: its value's
        LambdaExpression l => writtenLambdas.GetValueOrDefault(l),
        AttemptExpression a => writtenAttempts.GetValueOrDefault(a), // U46
        _ => null,
    };

    /// <summary>
    /// T19, T33: the view read through a value of the view <paramref name="target"/>, after <c>?.</c> or <c>?[</c> or in their chain
    /// through its case other than <c>null</c>, which makes the view nullable (N5); after a <c>.</c> or a <c>[</c> a nullable view is one a
    /// check narrowed (N2), read through that case too (issue K1095).
    /// </summary>
    private static KurzType? Through(KurzType? target, bool conditional, Func<KurzType, KurzType?> read) =>
        target is null ? null
        : !conditional ? read(Types.NonNull(target) ?? target)
        : Types.NonNull(target) is { } inner && read(inner) is { } result ? Types.Nullable(result) : null;

    /// <summary>O2: the success of a view that is a union of outcomes, <c>T</c> of <c>T | NotFound</c>; null for every other view, <c>T?</c> among them.</summary>
    private static KurzType? SuccessOf(KurzType view) => view is UnionType { Named: null } u && Types.NonNull(u) is null ? u.Cases[0] : null;

    /// <summary>
    /// T19, T33: the view of the items of a list (M9) and of the arms of a <c>match</c> or an <c>else</c> (C9, O5): the one that the
    /// values and the success of the call before an <c>else</c> give alike, nullable where one of them is or is <c>null</c> (N1); null where
    /// one of them has none or two differ.
    /// </summary>
    private KurzType? Agreed(IEnumerable<Expression> values, KurzType? success)
    {
        var nullable = success is not null && Types.NonNull(success) is not null;
        var seen = nullable ? Types.NonNull(success!) : success;
        foreach (var value in values)
        {
            if (Unwrap(value) is NullLiteral)
            {
                nullable = true;
                continue;
            }

            if (View(value) is not { } view)
            {
                return null;
            }

            var core = Types.NonNull(view);
            nullable |= core is not null;
            core ??= view;
            if (seen is not null && !Types.Same(seen, core))
            {
                return null;
            }

            seen = core;
        }

        return seen is not null && nullable ? Types.Nullable(seen) : seen;
    }

    /// <summary>
    /// T19, T33: the view of a value whose type the copy reads, held to that type: the view where the copy's binding makes it that type,
    /// the type it makes nullable where a check narrowed the value (N2), the success of a union of outcomes the value was taken out of (O2),
    /// and no view where none holds, so that a value is never read on a type of the function's text that is not its own.
    /// </summary>
    private KurzType? View(Expression target, KurzType actual)
    {
        if (View(target) is not { } written || CurrentCopy() is not { } copy || Types.IsError(actual))
        {
            return null;
        }

        if (Types.Same(Types.Substitute(written, copy.Map), actual))
        {
            return written;
        }

        return (Types.NonNull(written) ?? SuccessOf(written)) is { } narrowed && Types.Same(Types.Substitute(narrowed, copy.Map), actual) ? narrowed : null;
    }

    /// <summary>
    /// T19, T33 (issue K1095): in a copy, a value of <paramref name="actual"/> that the body of the lambda being read gives, for the lambda's
    /// type as the function's text writes it: the value's view, made the lambda's <paramref name="result"/>, which may hold it as its success,
    /// as a case or beside a <c>null</c> (F11); a <c>null</c> has no type of its own (N6).
    /// </summary>
    private void Gave(Expression value, KurzType actual, KurzType result)
    {
        if (!frame.IsLambda || CurrentCopy() is not { } copy || Unwrap(value) is NullLiteral)
        {
            return;
        }

        frame.Texts.Add(View(value, actual) is { } view ? As(view, Types.Substitute(view, copy.Map)) : null);

        KurzType? As(KurzType view, KurzType own) =>
            Types.Same(own, result) ? view
            : Types.NonNull(result) is { } inner ? (Types.Same(own, inner) ? Types.Nullable(view) : null)
            : result is UnionType { Named: null } u && u.Cases.Any(c => Types.Same(own, c)) ? new UnionType([.. u.Cases.Select(c => Types.Same(own, c) ? view : c)])
            : null;
    }

    /// <summary>T19, T33 (issue K1095): the one view of <paramref name="texts"/>, null where one value has none or two differ, as <see cref="Agreed"/> reads the arms of a <c>match</c>.</summary>
    private static KurzType? One(List<KurzType?> texts) =>
        texts is [{ } first, ..] && texts.All(t => t is not null && Types.Same(t, first)) ? first : null;

    /// <summary>
    /// T19, T33 (issue K1095): in a copy, a lambda's type as the function's text writes it: its parameters by their views and its result by
    /// what its body gives, <paramref name="texts"/>, so that what a call of the lambda gives meets a limit by those of the function's type
    /// parameters, whatever the copy binds.
    /// </summary>
    private void RecordWritten(LambdaExpression l, List<VariableSymbol> parameters, List<KurzType?> texts, FunctionType type)
    {
        if (CurrentCopy() is { } copy
            && new FunctionType([.. parameters.Zip(type.Parameters, (p, own) => views.GetValueOrDefault(p) ?? own)], One(texts) ?? type.Result, type.Moves) is var text
            && NamesParameter(copy, text))
        {
            writtenLambdas[l] = text;
        }
    }

    /// <summary>T19, T33 (issue K1095): in a copy, the union of an <c>attempt</c> (U46) whose block gives a value of a type that names a type parameter in the function's text.</summary>
    private void RecordWritten(AttemptExpression a, LambdaExpression block, KurzType crash)
    {
        writtenAttempts.Remove(a);
        if (CurrentCopy() is { } copy && writtenLambdas.TryGetValue(block, out var text) && NamesParameter(copy, text.Result))
        {
            writtenAttempts[a] = new UnionType([text.Result, crash]);
        }
    }

    /// <summary>
    /// T19, T33 (issue K1095): in a copy, an item of the list or the parallel view that a member is called on, as the function's text writes
    /// it; null where it names no type parameter of the function.
    /// </summary>
    private KurzType? ItemText(CallExpression c, KurzType element)
    {
        if (CurrentCopy() is not { } copy || Unwrap(c.Callee) is not MemberAccess m)
        {
            return null;
        }

        var item = (View(m.Target, new ListType(element)) ?? View(m.Target, new ParallelViewType(element))) switch
        {
            ListType list => list.Element,
            ParallelViewType view => view.Element,
            _ => null,
        };
        return item is not null && NamesParameter(copy, item) ? item : null;
    }

    /// <summary>T19, T33 (issue K1095): in a copy, the type of the function of an item that a member of a list or a parallel view takes, its item as <see cref="ItemText"/> reads it; null where that is null.</summary>
    private FunctionType? ItemFunctionText(CallExpression c, KurzType element, KurzType result) =>
        ItemText(c, element) is { } item ? new FunctionType([item], result) : null;

    /// <summary>
    /// X8: the one argument of a member of a list whose result the function's body gives, a lambda read with an item
    /// for a parameter it does not type (F11), and in a copy with the item as the function's text writes it (T19, T33, issue K1095).
    /// </summary>
    private Typed CheckItemFunction(CallExpression c, KurzType element)
    {
        var argument = c.Arguments[0].Value;
        GiveText(argument, ItemFunctionText(c, element, Types.Void)); // the result is the body's
        return CheckExpression(argument, null, given: [element]);
    }

    /// <summary>
    /// T19, T33: in a copy, the result of a call as the function's text writes it, where an argument read through a view gives a
    /// type argument of the callee, the type parameter the text writes, and the type the call binds for every other.
    /// </summary>
    private void RecordWritten(CallExpression c, Candidate picked, KurzType result, IReadOnlyDictionary<TypeParameterSymbol, KurzType> map)
    {
        if (WrittenReceiver(c, picked.Function) is { } receiver)
        {
            var own = Types.Substitute(Types.CasesOf(picked.Function!.Declared.ReturnType, map), receiver); // O12: the cases of this call
            if (NamesParameter(CurrentCopy()!, own))
            {
                writtenResults[c] = WrittenType(picked, own) ?? own;
                return;
            }
        }

        if (WrittenType(picked, Types.CasesOf(result, map)) is { } text)
        {
            writtenResults[c] = text;
        }
    }

    /// <summary>
    /// T19, T33 (issue K1082): in a copy, the type arguments of the value a method is called on, an instance of a generic class or a value of a
    /// generic <c>data</c> type, as the function's text writes them, by the type parameters of the method its type declares; null for
    /// every other call.
    /// </summary>
    private IReadOnlyDictionary<TypeParameterSymbol, KurzType>? WrittenReceiver(CallExpression c, FunctionSymbol? method)
    {
        if (CurrentCopy() is null || method is null || Unwrap(c.Callee) is not MemberAccess m || View(m.Target) is not { } view)
        {
            return null;
        }

        return (Types.NonNull(view) ?? view) switch
        {
            ClassType { Symbol: { Generic: not null } instance } when method.Owner is { Generic: not null } owner && ReferenceEquals(owner.Declared, instance.Declared) => instance.Map,
            DataType d when method is { Filled.Count: > 0, Real: { } real } && ReferenceEquals(method.DataOwner, d.Symbol) => real.MapOf(d),
            _ => null,
        };
    }

    /// <summary>T19, T33 (issue K1082): in a copy, what <c>List&lt;T&gt;()</c> and <c>Map&lt;K, T&gt;()</c> make, as the function's text writes it.</summary>
    private void RecordEmpty(CallExpression c, IReadOnlyList<KurzType> bound, Func<IReadOnlyList<KurzType>, KurzType> made)
    {
        if (CurrentCopy() is { } copy && made(AsWritten(c.TypeArguments, bound)) is var text && NamesParameter(copy, text))
        {
            writtenResults[c] = text;
        }
    }

    /// <summary>
    /// T19, T33: in a copy, <paramref name="type"/>, a type of the callee's text, with the type arguments the call writes or its
    /// arguments read through a view give as the function's text writes them and the ones the call binds, or has bound so far in
    /// <paramref name="bound"/>, for every other; null where none of them is written so or the type names no type parameter of the function.
    /// </summary>
    private KurzType? WrittenType(Candidate picked, KurzType type, Dictionary<TypeParameterSymbol, KurzType>? bound = null)
    {
        if (picked.Written is not { Count: > 0 } written || CurrentCopy() is not { } copy)
        {
            return null;
        }

        var merged = new Dictionary<TypeParameterSymbol, KurzType>(bound ?? picked.Map);
        foreach (var (parameter, argument) in written)
        {
            merged[parameter] = argument;
        }

        var text = Types.Substitute(type, merged);
        return copy.Original.TypeParameters.Any(t => t.Constant is null && Types.Mentions(text, t)) ? text : null;
    }

    /// <summary>
    /// T19, T33 (issue K1095): in a copy, before <paramref name="value"/> is read under a type that the function's text writes around it, or
    /// that a parameter of a call has there, <paramref name="text"/> is that type as the text writes it, null where it names no type parameter:
    /// each lambda that is the value takes it, one that is an item of a list literal (M11), a side of <c>c ? a : b</c> (T40), the value of an arm
    /// of a <c>match</c> (C9) or of a keyword's use (J11), or what a <c>loop</c> gives (C11) among them.
    /// </summary>
    private void GiveText(Expression value, KurzType? text)
    {
        if (CurrentCopy() is null)
        {
            return;
        }

        switch (Unwrap(value))
        {
            case var taker and (LambdaExpression or ListLiteral or LoopExpression):
                if (text is null)
                {
                    givenTexts.Remove(taker);
                }
                else
                {
                    givenTexts[taker] = Types.NonNull(text) ?? text; // N1: a nullable type gives a lambda and a list the type it makes nullable
                }

                break;
            case ConditionalExpression c:
                GiveText(c.Then, text);
                GiveText(c.Else, text);
                break;
            case MatchExpression m:
                GiveArms(m.Arms, text);
                break;
            case KeywordExpression k:
                GiveValue(k.Expansion, text);
                break;
        }
    }

    /// <summary>T19, T33 (issue K1095): <see cref="GiveText"/> for the value each arm gives, of a <c>match</c> (C9) or of an <c>else</c> (O5).</summary>
    private void GiveArms(IReadOnlyList<MatchArm> arms, KurzType? text)
    {
        foreach (var arm in arms)
        {
            GiveValue(arm.Body, text);
        }
    }

    /// <summary>T19, T33 (issue K1095): <see cref="GiveText"/> for the value of an arm or of a keyword's block, an expression or the last statement (O5, J11).</summary>
    private void GiveValue(Statement body, KurzType? text)
    {
        switch (body)
        {
            case ExpressionStatement es:
                GiveText(es.Expression, text);
                break;
            case Block { Statements: [.., var last] }:
                GiveValue(last, text);
                break;
        }
    }

    /// <summary>T19, T33 (issue K1095): the type <see cref="GiveText"/> gave a value that is read now; null for none.</summary>
    private KurzType? TakeText(Expression value) => givenTexts.Remove(value, out var text) ? text : null;

    /// <summary>
    /// T19, T33 (issue K1095): in a copy, the function type a lambda is passed for as the function's text writes it: the parameter's of a
    /// member that gives it one (<see cref="Slot.Text"/>), with the type arguments of the call in either.
    /// </summary>
    private KurzType? LambdaText(Candidate candidate, Slot slot, Dictionary<TypeParameterSymbol, KurzType>? bound = null) =>
        WrittenType(candidate, slot.Text ?? slot.Type, bound) ?? (slot.Text is { } own ? Types.Substitute(own, bound ?? candidate.Map) : null);

    /// <summary>
    /// T19, T33: in a copy, the parameters without a written type of a lambda that stands where <paramref name="text"/>, the function
    /// type that <see cref="GiveText"/> gave it, has parameters that name a type parameter of the function.
    /// </summary>
    private void ViewLambdaParameters(LambdaExpression l, FunctionType? text)
    {
        if (CurrentCopy() is not { } copy || text is null)
        {
            return;
        }

        foreach (var (p, type) in l.Parameters.Zip(text.Parameters))
        {
            if (p.Type is null && copy.Original.TypeParameters.Any(t => t.Constant is null && Types.Mentions(type, t)) && Lookup(p.Name, capture: false).Variable is { } variable)
            {
                views[variable] = type;
            }
        }
    }

    /// <summary>T19, T33: the type parameter with limits through whose parameter or local a copy reads a member; null for every other target.</summary>
    private TypeParameterSymbol? ViewedLimit(Expression target, KurzType actual) => View(target, actual) is TypeParameterType { Symbol.HasLimits: true } p ? p.Symbol : null;

    /// <summary> T19, T33 with issue K605: in a copy, the type arguments a call's arguments give its type parameters from the
    /// types the function's text writes for them, where an argument is read through a parameter or a local of the copy's type parameter, or
    /// is an item of one that holds a list, so that the call meets a limit by that type parameter's own limits, whatever the copy binds; the
    /// types a lambda among the arguments writes for its parameters and what its body gives count so too (issue K1095); null outside a copy
    /// and where no argument is read so.
    /// </summary>
    private Dictionary<TypeParameterSymbol, KurzType>? WrittenArguments(Candidate candidate, List<Pre> pres)
    {
        if (CurrentCopy() is null)
        {
            return null;
        }

        var written = candidate.WrittenTypeArguments is { } typeArguments ? new Dictionary<TypeParameterSymbol, KurzType>(typeArguments) : null;
        for (var i = 0; i < pres.Count; i++)
        {
            if (pres[i].Lambda is null && View(pres[i].Argument.Value, pres[i].Typed.Type) is { } type)
            {
                written ??= [];
                Unify(candidate.Slots[candidate.Binding[i]].Type, type, written);
            }
        }

        foreach (var (_, lambda, function) in Lambdas(candidate, pres))
        {
            foreach (var (p, slot) in lambda.Parameters.Zip(function.Parameters))
            {
                if (p.Type is not null && AsWritten([p.Type], [Types.Error]) is [var type] && !Types.IsError(type))
                {
                    written ??= [];
                    Unify(slot, type, written);
                }
            }
        }

        foreach (var (parameter, text) in candidate.GivenTexts)
        {
            (written ??= []).TryAdd(parameter, text);
        }

        return written;
    }

    /// <summary>
    /// T19, T33: in a copy, the type in the function's text of a type written <paramref name="syntax"/>, which the copy resolves to
    /// <paramref name="resolved"/>: the name of one of the function's type parameters is that parameter, and so is it in each part of the
    /// type; null for a type that names none of them.
    /// </summary>
    private KurzType? Written(TypeSyntax syntax, KurzType resolved) =>
        CurrentCopy() is { } copy && !Types.IsError(resolved) && AsWritten([syntax], [resolved]) is [var text] && NamesParameter(copy, text) ? text : null;

    /// <summary>T19, T33: in a copy, the names of a loop over a list, a parallel view or a map that has a view, with the view of an item or an entry (C6).</summary>
    private void ViewLoop(ForInStatement f)
    {
        switch (View(f.Collection))
        {
            case ListType list:
                See(f.Variable, list.Element);
                break;
            case ParallelViewType view: // Z10
                See(f.Variable, view.Element);
                break;
            case MapType map when f.Second is null:
                See(f.Variable, new DataType(dataTypes["Entry"], [map.Key, map.Value]));
                break;
            case MapType map:
                See(f.Variable, map.Key);
                See(f.Second.Name, map.Value);
                break;
        }

        void See(string name, KurzType type)
        {
            if (Lookup(name, capture: false).Variable is { } variable)
            {
                views[variable] = type;
            }
        }
    }

    /// <summary>T19, T33: in a copy, the type arguments a call writes that name the function's type parameters, as written; null for none.</summary>
    private Dictionary<TypeParameterSymbol, KurzType>? WrittenTypeArguments(CallExpression c, IReadOnlyList<TypeParameterSymbol> parameters, IReadOnlyList<KurzType> typeArguments)
    {
        Dictionary<TypeParameterSymbol, KurzType>? written = null;
        foreach (var (parameter, (syntax, type)) in parameters.Zip(c.TypeArguments.Zip(typeArguments)))
        {
            if (Written(syntax, type) is { } text)
            {
                (written ??= [])[parameter] = text;
            }
        }

        return written;
    }

    /// <summary> T19, T33 (issue K1082): in a copy, the type arguments of a generic type as the function's text writes them, where they name
    /// one of the function's type parameters, so that <c>Tag&lt;T&gt;</c> meets a limit of <c>Tag</c> by the limits of <c>T</c>, whatever
    /// the copy binds (assumed, as issue K605 has it for a call); the types <paramref name="bound"/> the copy
    /// gives them for every other, and all of them outside a copy.
    /// </summary>
    private IReadOnlyList<KurzType> AsWritten(IReadOnlyList<TypeSyntax> written, IReadOnlyList<KurzType> bound)
    {
        if (onText is not null || CurrentCopy() is not { } copy)
        {
            return bound;
        }

        Push();
        onText = copy;
        var texts = written.Select(Resolve).ToList();
        onText = null;
        Pop(commit: false);
        return [.. texts.Zip(bound, (text, type) => NamesParameter(copy, text) ? text : type)];
    }

    /// <summary>T19, T33: whether a type of a copy's text names one of the type parameters of the copy's function.</summary>
    private static bool NamesParameter(Copy copy, KurzType text) => copy.Original.TypeParameters.Any(t => t.Constant is null && Types.Mentions(text, t));

    /// <summary>
    /// T19, T33: in a copy, the written result of a call through the type parameter <paramref name="name"/> itself, <c>T.Make(...)</c> and
    /// <c>T.From(n)</c>: a value of <c>T</c>, beside the cases <paramref name="typed"/> has after it, which meets a limit by those of <c>T</c>.
    /// </summary>
    private void RecordOwn(CallExpression c, string name, Typed typed)
    {
        if (!typed.IsError && CurrentCopy()?.Original.TypeParameters.FirstOrDefault(p => p.Name == name) is { Constant: null } parameter)
        {
            var own = new TypeParameterType(parameter);
            writtenResults[c] = typed.Type is UnionType { Named: null } u ? new UnionType([own, .. u.Cases.Skip(1)]) : own;
        }
    }

    /// <summary>
    /// T19, T33: in a copy, the name of <c>else v</c>, whose cases are the ones of <paramref name="subject"/> that no arm took: each as the
    /// function's text writes it.
    /// </summary>
    private void ViewElseName(string name, Expression? subject)
    {
        if (subject is null || CurrentCopy() is not { } copy || View(subject) is not { } whole || Lookup(name, capture: false).Variable is not { } variable)
        {
            return;
        }

        IReadOnlyList<KurzType> cases = whole is UnionType { Named: null } u ? u.Cases : [whole];
        var text = variable.Type is UnionType { Named: null } left ? new UnionType([.. left.Cases.Select(Text)]) : Text(variable.Type);
        if (NamesParameter(copy, text))
        {
            views[variable] = text;
        }

        KurzType Text(KurzType type) => cases.FirstOrDefault(c => Types.Same(Types.Substitute(c, copy.Map), type)) ?? type;
    }

    /// <summary>T19, T33: in a copy, each parameter whose type in the function's text names one of the function's type parameters.</summary>
    private void ViewParameters(FunctionSymbol f)
    {
        if (frame.Copy is not { } copy)
        {
            return;
        }

        foreach (var (p, original) in f.Parameters.Zip(copy.Original.Parameters))
        {
            if (copy.Original.TypeParameters.Any(t => t.Constant is null && Types.Mentions(original.Type, t)) && Lookup(p.Name, capture: false).Variable is { } variable)
            {
                views[variable] = original.Type;
            }
        }
    }

    /// <summary>
    /// T19, T33: in a copy, a local or a parameter of a lambda whose written type names one of the function's type parameters, and a
    /// local without a written type whose value has a view.
    /// </summary>
    private void ViewLocal(string name, TypeSyntax? written, Expression? value)
    {
        if (CurrentCopy() is null || Lookup(name, capture: false).Variable is not { } variable)
        {
            return;
        }

        if (written is not null)
        {
            if (Written(written, variable.Type) is { } text)
            {
                views[variable] = text;
            }
        }
        else if (value is not null && View(value, variable.Type) is { } viewed)
        {
            views[variable] = viewed;
        }
    }
}
