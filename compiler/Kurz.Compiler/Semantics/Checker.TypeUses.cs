using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary>
/// T33: <c>Table.Uses.Count(t => ...)</c> of a generic <c>data</c> type, how many of the types that the program writes with it a condition holds
/// for (section 4; issue K1190, assumed): each list of type arguments that a field of a <c>data</c> type of the program gives it, once, with
/// <c>t.V</c> as the type argument of its <c>V</c>. The fields of all types are known before a body is read, so no answer depends on another.
/// </summary>
public sealed partial class Checker
{
    /// <summary>The types <c>t.V</c> stands for while a condition of <see cref="CheckUsesCount"/> is read; a name with a dot, which no declaration has.</summary>
    private readonly Dictionary<string, KurzType> usesBound = new(StringComparer.Ordinal);

    /// <summary>The types that the fields of the program's <c>data</c> types write with a generic one, found at its first count.</summary>
    private readonly Dictionary<DataSymbol, List<DataType>> usesOf = new(ReferenceEqualityComparer.Instance);

    /// <summary><c>Table.Uses</c> of a generic <c>data</c> type, by its form.</summary>
    private DataSymbol? UsesNamed(Expression e) =>
        e is MemberAccess { Target: NameExpression n, Member: "Uses", Conditional: false } && dataTypes.GetValueOrDefault(n.Name) is { IsGeneric: true } symbol && !BodyDeclares(symbol, "Uses") ? symbol : null;

    /// <summary><c>Table.Uses.Count(t => ...)</c>, a constant <c>int</c>; null where the call is none of these.</summary>
    private Typed? CheckUsesCount(CallExpression c) => WhileCompiling(() => CountUses(c));

    private Typed? CountUses(CallExpression c)
    {
        if (c.Callee is not MemberAccess { Target: MemberAccess { Target: NameExpression n } uses, Member: var member, Conditional: false } || UsesNamed(uses) is not { } symbol
            || Lookup(n.Name, capture: false).Variable is not null) // asked of a call that may be none of these, `f.Name.ToLower()` in a lambda, which captures nothing by it
        {
            return null;
        }

        if (member != "Count" || c.TypeArguments.Count != 0 || c.Arguments is not [{ Name: null, Mut: false, Value: LambdaExpression { Parameters: [{ Mut: false, Type: null } parameter], ExpressionBody: { } body } }])
        {
            Report(ErrorIds.Syntax, c.Line, $"`{n.Name}.Uses` stands in `{n.Name}.Uses.Count(t => ...)` alone, with one lambda of one parameter with no type, whose body is a condition (T33)");
            return Typed.Error;
        }

        if (CurrentCopy() is null || !dataDeclared.Contains(symbol))
        {
            // a package sees what a program gave to its own types, and nothing else
            NotSupported(c.Line, CurrentCopy() is null ? $"`{n.Name}.Uses` outside of a function with type parameters (T33)" : $"the uses of `{n.Name}`, a type of another package (T33)");
            CountNamesRead(new ExpressionStatement(body.Line, body));
            return Typed.Error;
        }

        if (Lookup(parameter.Name, capture: false).Variable is not null || usesBound.Keys.Any(k => k.StartsWith($"{parameter.Name}.", StringComparison.Ordinal)))
        {
            Report(ErrorIds.Redeclared, body.Line, VisibleAlready(parameter.Name));
            return Typed.Error;
        }

        var parameters = symbol.TypeParameters.Select(p => p.Name).ToList();
        NameExpression? alone = null;
        var read = SyntaxCopy.Copy(body, (e, _) =>
        {
            alone ??= e is NameExpression own && own.Name == parameter.Name ? own : null;
            return e is MemberAccess { Target: NameExpression t, Conditional: false } m && t.Name == parameter.Name && parameters.Contains(m.Member) ? new NameExpression(t.Line, $"{t.Name}.{m.Member}") : null;
        });
        if (alone is not null)
        {
            Report(ErrorIds.Syntax, alone.Line, $"`{parameter.Name}` is a type written with `{n.Name}`, and stands only before the name of a type parameter of it, {string.Join(", ", parameters.Select(p => $"`{parameter.Name}.{p}`"))} (T33)");
            return Typed.Error;
        }

        model.RecordAnswered(body.Span);
        var count = 0;
        var written = UsesOf(symbol);
        // where no field has the type, the condition is read once with the error type for each type argument: a name that nothing has is an error there too, and what
        // hangs on a type argument is silent (E1)
        foreach (var use in written.Count > 0 ? written.Select(u => u.TypeArguments) : [parameters.Select(_ => Types.Error).ToList()])
        {
            foreach (var (name, type) in parameters.Zip(use))
            {
                usesBound[$"{parameter.Name}.{name}"] = type;
            }

            var condition = SyntaxCopy.Copy(read, (_, _) => null);
            Push();
            CheckCondition(condition);
            var reported = Pop(commit: true).Exists(Fails);
            var holds = model.TypeOf(condition);
            if (reported || holds.IsError || !Types.Same(holds.Type, Types.Bool) || written.Count == 0)
            {
                count = reported || written.Count > 0 ? -1 : 0; // said for the first of them, and the same for the next (E1)
                break;
            }

            if ((holds.Constant ?? Evaluated(condition, $"the condition of `{n.Name}.Uses.Count`", body.Line, () =>
                NotSupported(body.Line, $"a condition of `{n.Name}.Uses.Count` that the build does not know while the program compiles (T33)"))?.Constant) is not BoolConstant known)
            {
                count = -1;
                break;
            }

            count += known.Value ? 1 : 0;
        }

        foreach (var name in parameters)
        {
            usesBound.Remove($"{parameter.Name}.{name}");
        }

        return count < 0 ? Typed.Error : new Typed(Types.Int, new IntegerConstant(count));
    }

    /// <summary>
    /// The types that a field of a <c>data</c> type of the program writes with <paramref name="wanted"/>, each once, in the order of the declarations;
    /// one of a generic <c>data</c> type counts with the type arguments that another field gives that type.
    /// </summary>
    private List<DataType> UsesOf(DataSymbol wanted)
    {
        if (usesOf.TryGetValue(wanted, out var known))
        {
            return known;
        }

        var found = new List<DataType>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        void Walk(KurzType type)
        {
            foreach (var d in DataTypesIn(type).Where(d => d.Text.Length < LongestHeld && seen.Add(d.Text)))
            {
                if (ReferenceEquals(d.Symbol, wanted))
                {
                    found.Add(d);
                }

                foreach (var field in d.Symbol.Fields)
                {
                    Walk(SubstituteData(d, field.Type));
                }
            }
        }

        foreach (var symbol in dataDeclared.Where(s => !s.IsGeneric))
        {
            foreach (var field in symbol.Fields)
            {
                Walk(field.Type);
            }
        }

        usesOf[wanted] = found;
        return found;
    }
}
