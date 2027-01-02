using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary> O12: a case of a function's result that stands only for some types, <c>void | Taken when (V.Fields.Count(f =>
/// f.Has&lt;UniqueAttribute&gt;()) > 0) | StoreFailed Put(V row)</c> (section 5). The condition reads the type arguments of a call while the program
/// compiles, as a <c>const assert</c> does (T37): where it is false, the call has no such case. A function with such a case is checked in its copies,
/// as one that reads its type is (T33).
/// </summary>
public sealed partial class Checker
{
    /// <summary>The function whose result's type is resolved, whose cases can have conditions.</summary>
    private FunctionSymbol? resultOf;

    /// <summary>The conditions of the file, in the order their functions are resolved.</summary>
    private readonly List<(CaseCondition Condition, KurzType Case)> caseConditions = [];

    /// <summary>The conditions whose own text was reported, so that no call reads them (E1).</summary>
    private readonly HashSet<CaseCondition> faultyConditions = [];

    /// <summary>What each condition gives for a list of type arguments, read once.</summary>
    private readonly Dictionary<(CaseCondition Condition, string Arguments), CaseStands> readConditions = [];

    /// <summary>
    /// What the reading of the conditions reported. It leaves the checker at its end: a condition is read once for its type arguments, also
    /// where the reading of its call is made again and what it reported the first time is dropped.
    /// </summary>
    private readonly List<Diagnostic> conditionReports = [];

    /// <summary>The call the checker reads, whose line a condition's report of its type arguments names.</summary>
    private CallExpression? reading;

    /// <summary>The cases a call does not have, since their conditions do not hold for its type arguments, with the function and the condition's text.</summary>
    private readonly Dictionary<CallExpression, List<(KurzType Case, string Function, string Condition)>> absentCases = new(ReferenceEqualityComparer.Instance);

    /// <summary>O12: a case with a condition, of the function whose result is resolved.</summary>
    private KurzType ResolveConditional(ConditionalCase c)
    {
        var held = Resolve(c.Case);
        var function = resultOf ?? throw new InvalidOperationException("the parser reads the condition of a case in the result of a function alone");
        if (Types.IsError(held))
        {
            return held;
        }

        var names = new List<NameExpression>();
        var inner = new HashSet<NameExpression>(ReferenceEqualityComparer.Instance); // where a lambda of the condition reads its own parameters, `f` in `f => f.Has<A>()`
        var types = new HashSet<string>(StringComparer.Ordinal);
        SyntaxCopy.Walk(new ExpressionStatement(c.Condition.Line, c.Condition), e =>
        {
            switch (e)
            {
                case NameExpression n:
                    names.Add(n);
                    break;
                case LambdaExpression l:
                    SyntaxCopy.Walk(new ExpressionStatement(l.Line, l), x =>
                    {
                        if (x is NameExpression own && l.Parameters.Any(p => p.Name == own.Name))
                        {
                            inner.Add(own);
                        }
                    });
                    break;
                case CallExpression x:
                    foreach (var argument in x.TypeArguments)
                    {
                        NamedIn(argument, types);
                    }

                    break;
            }
        });
        names.RemoveAll(inner.Contains);
        var condition = new CaseCondition(function, c, names, types, ReadCondition);
        caseConditions.Add((condition, held));
        return new ConditionalType(held, condition);
    }

    /// <summary>The names of the types a written type names, <c>K</c> of <c>f.Is&lt;List&lt;K&gt;&gt;()</c>.</summary>
    private static void NamedIn(TypeSyntax type, HashSet<string> names)
    {
        switch (type)
        {
            case NamedType n:
                names.Add(n.Name);
                foreach (var argument in n.TypeArguments)
                {
                    NamedIn(argument, names);
                }

                break;
            case NullableType n:
                NamedIn(n.Inner, names);
                break;
            case Syntax.UnionType u:
                foreach (var one in u.Cases)
                {
                    NamedIn(one, names);
                }

                break;
        }
    }

    /// <summary>
    /// What the text of a condition shows before any call: the methods whose cases have none in the build, a condition that reads no type
    /// parameter, and one that reads a parameter.
    /// </summary>
    private void CheckCaseConditions()
    {
        foreach (var (condition, held) in caseConditions)
        {
            Push();
            Unread(condition.Function, () => CheckCaseCondition(condition, held)); // a function that is not read reports nothing more (E1)
            if (Pop(commit: true).Exists(Fails))
            {
                faultyConditions.Add(condition);
            }
        }
    }

    private void CheckCaseCondition(CaseCondition condition, KurzType held)
    {
        var f = condition.Function;
        if (WithoutConditions(f) is { } where)
        {
            NotSupported(condition.Written.Line, $"a condition on a case of {where} (O12)");
        }
        else if (condition.Names.FirstOrDefault(n => f.Parameters.Any(p => p.Name == n.Name)) is { } parameter)
        {
            Report(ErrorIds.CaseCondition, parameter.Line, $"the value of the parameter `{parameter.Name}` is not known while the program compiles, in the condition of the case `{held}` (O12)");
        }
        else if (!condition.Parameters.Any())
        {
            Report(ErrorIds.CaseCondition, condition.Written.Line, f.IsGeneric
                ? $"the condition of the case `{held}` reads no type parameter of `{f.FullName}`, so the case stands for every call or for none (O12)"
                : $"`{f.FullName}` has no type parameter that the condition of the case `{held}` can read, so the case stands for every call or for none (O12)");
        }
    }

    /// <summary>The kind of method whose cases have no conditions in the build, null for every other function.</summary>
    private string? WithoutConditions(FunctionSymbol f)
    {
        var written = dataMethods.FirstOrDefault(m => ReferenceEquals(m.Real, f)).Written ?? f.Declaration!;
        return f.Interface is not null || f.ImplFace is not null ? "a method of an interface, which every type that implements it gives the same cases"
            : (written.Modifiers & (Modifiers.Virtual | Modifiers.Override)) != 0 ? "a `virtual` or an `override` method, which stands for others with the same cases"
            : f.Owner is { IsActor: true } && (written.Modifiers & Modifiers.Pub) != 0 ? "a message of an actor"
            : f.Owner is { IsGeneric: true } ? "a method of a generic class, whose body is checked once for all its types (T19)"
            : null;
    }

    /// <summary>O12: whether the case stands for the type arguments, as <see cref="Types.Substitute"/> asks where it puts them into the result.</summary>
    private CaseStands ReadCondition(CaseCondition condition, IReadOnlyDictionary<TypeParameterSymbol, KurzType> given)
    {
        if (faultyConditions.Contains(condition) || given.Values.Any(Types.IsError))
        {
            return CaseStands.Fault;
        }

        if (given.Values.Any(NamesTypeParameter))
        {
            return CaseStands.Open; // generic code, whose copies ask again with their types
        }

        var key = (condition, string.Join(", ", condition.Parameters.Select(p => given[p].Text)));
        if (!readConditions.TryGetValue(key, out var stands))
        {
            readConditions[key] = stands = Evaluate(condition, given);
        }

        return stands;
    }

    private CaseStands Evaluate(CaseCondition condition, IReadOnlyDictionary<TypeParameterSymbol, KurzType> given) => WhileCompiling(() => Decide(condition, given));

    private CaseStands Decide(CaseCondition condition, IReadOnlyDictionary<TypeParameterSymbol, KurzType> given)
    {
        var f = condition.Function;
        var symbol = new FunctionSymbol(f.WithArguments(p => given.GetValueOrDefault(p)?.Text ?? p.Name), f.Declaration) { DataOwner = f.DataOwner, Owner = f.Owner, AroundData = f.AroundData, AroundUnion = f.AroundUnion, Copied = true };
        var copy = new Copy(symbol, f, given, reading ?? new CallExpression(f.Line, new NameExpression(f.Line, f.Name), [], []), CurrentCopy());
        var (savedFrame, savedChecking) = (frame, checking);
        frame = new Frame { IsTopLevel = true, ReturnType = Types.Void, Line = condition.Written.Line, Copy = copy };
        checking = symbol;
        Push();
        var written = SyntaxCopy.Copy(condition.Written.Condition, (_, _) => null);
        CheckCondition(written);
        var typed = model.TypeOf(written);
        if (!sinks.Peek().Exists(Fails) && !typed.IsError && typed.Constant is not BoolConstant)
        {
            var held = caseConditions.First(c => ReferenceEquals(c.Condition, condition)).Case;
            typed = Evaluated(written, $"the condition of the case `{held}`", condition.Written.Line, () =>
                NotSupported(condition.Written.Line, $"a condition of the case `{held}` beyond what the build evaluates while the program compiles: whole numbers, texts and values of `bool` that are written out or constant type arguments, operators on them, calls of functions, and the kind, the fields and the marks of a type (O12, T37)")) ?? Typed.Error;
        }

        var reported = Pop(commit: false);
        (frame, checking) = (savedFrame, savedChecking);
        conditionReports.AddRange(reported);
        return reported.Exists(Fails) || typed.IsError ? CaseStands.Fault : ((BoolConstant)typed.Constant!).Value ? CaseStands.Yes : CaseStands.No;
    }

    /// <summary>The declaration of a copy, whose result's type is settled: its text names no condition, which no reader of the tree types.</summary>
    private static FunctionDeclaration WithoutConditions(FunctionDeclaration d) =>
        d.ReturnType is Syntax.UnionType u && u.Cases.Any(c => c is ConditionalCase) ? d with { ReturnType = u with { Cases = u.Cases.Select(c => c is ConditionalCase x ? x.Case : c).ToList() } } : d;

    /// <summary>What the conditions reported, each once, at the end of the check.</summary>
    private void ReportConditions()
    {
        foreach (var d in conditionReports)
        {
            ReportOnce(d);
        }
    }

    /// <summary>The cases the call does not have, kept for the text of an arm that names one.</summary>
    private void KeepAbsent(CallExpression c, FunctionSymbol? function, IReadOnlyDictionary<TypeParameterSymbol, KurzType> map)
    {
        if (function?.ReturnType is UnionType { Named: null } u && u.Cases.OfType<ConditionalType>().Where(x => x.Condition.Reads(x.Condition, x.With(map)) == CaseStands.No).ToList() is { Count: > 0 } absent)
        {
            var named = function.Real ?? function; // D16: a method of a `data` type has its type and that type's arguments in the name of the function it is
            absentCases[c] = absent.Select(x => (Types.Substitute(x.Case, map), named.WithArguments(p => map.GetValueOrDefault(p)?.Text ?? p.Name), x.Condition.Written.Text)).ToList();
        }
    }

    /// <summary>What the error of a returned value adds where the function has its type as a case for other types than those of this copy.</summary>
    private string? WhyAbsentHere(KurzType type) =>
        CurrentCopy() is { Original.ReturnType: UnionType { Named: null } u } copy && u.Cases.OfType<ConditionalType>().FirstOrDefault(x => x.Condition.Reads(x.Condition, x.With(copy.Map)) == CaseStands.No && Types.Same(Types.Substitute(x.Case, copy.Map), type)) is { } absent
            ? $", and `{copy.Symbol.FullName}` has `{type}` only where `{absent.Condition.Written.Text}`"
            : null;

    /// <summary>What the error of an arm adds where the call would have the case for other types, empty for every other arm.</summary>
    private string WhyAbsent(Expression? subject, KurzType type) =>
        subject is not null && Unwrap(subject) is CallExpression c && absentCases.TryGetValue(c, out var absent) && absent.FirstOrDefault(a => Types.Same(a.Case, type)) is { Case: not null } found
            ? $": `{found.Function}` has it only where `{found.Condition}` (O12)"
            : string.Empty;
}
