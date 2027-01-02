using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary>
/// Chapter 23, contracts (record section 13, what the build proves): <c>requires</c> and <c>ensures</c> after the parameters of a
/// function, a method, a constructor or a method of an interface, each a condition read as the condition of <c>check</c> is (Y6), and
/// checked when the program runs, since no solver proves one in this build.
/// </summary>
public sealed partial class Checker
{
    /// <summary>
    /// I4: the value an <c>ensures</c> reads in <c>result</c>, which a return of it alone checks: the success of a function with
    /// outcomes, a union written as its result, whose first case is success (O1), and the whole result of any other function, a <c>T?</c>
    /// among them, which is no outcome list (N8).
    /// </summary>
    internal static KurzType Ensured(KurzType result) => Outcomes(result)?.Cases[0] ?? result;

    /// <summary>I4 with O1 and N8: the result of a function with outcomes, a union written as its result that is no <c>T?</c>; null for any other.</summary>
    internal static UnionType? Outcomes(KurzType result) => result is UnionType { Named: null } u && Types.NonNull(u) is null ? u : null; // D23: a named union is one value

    /// <summary>I1 to I4: the clauses of a function of the file or of a method, once its parameters are declared, <c>this</c> among them.</summary>
    private void CheckContracts(FunctionSymbol f, FunctionDeclaration d) => CheckClauses(d.Name, d.Contracts, f.ReturnType, f.Parameters);

    /// <summary> I1, I2, I4: the clauses, once the parameters are declared. A <c>requires</c> sees the parameters, and an <c>ensures</c>
    /// sees them and <c>result</c>, the value <see cref="Ensured"/> names, in a scope of its own; where that value is <c>void</c>, of a
    /// function that gives nothing or whose success is <c>void</c>, and of a constructor, <c>result</c> is no name, <c>unknown-name</c>
    /// there. Where an <c>ensures</c> names <c>result</c> and a parameter or a declaration of the file has the name, it is
    /// <c>redeclared</c> at the clause's line, and the clause reads the result all the same (I1). A condition may call anything, a
    /// message to an actor and a <c>mut</c> argument among them (I3), but for a <c>move</c> argument, which hands
    /// over a value the function's caller or body still holds, and an <c>ensures</c> that names a parameter written <c>move</c>, which
    /// the body may have moved: this build says <c>not supported</c> to both.
    /// </summary>
    private void CheckClauses(string function, IEnumerable<ContractClause>? clauses, KurzType returnType, IReadOnlyList<ParameterSymbol> parameters)
    {
        if (clauses is null)
        {
            return;
        }

        var ensured = Ensured(returnType);
        var moved = parameters.Where(p => p.Move).Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        VariableSymbol? result = null;
        foreach (var clause in clauses)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            SyntaxCopy.Walk(clause.Check, e =>
            {
                if (e is NameExpression n)
                {
                    names.Add(n.Name);
                }
            });
            PushScope();
            if (clause.Ensures && !Types.IsVoid(ensured))
            {
                if (names.Contains("result") && (parameters.Any(p => p.Name == "result") || MetByDeclaration("result") is not null || IsDeclaredName("result")))
                {
                    Report(ErrorIds.Redeclared, clause.Line, $"`result` names the result of `{function}` in its `ensures` (I1), and is visible already (V9)");
                }

                result ??= new VariableSymbol("result", ensured, false, VariableKind.Parameter, clause.Line) { Read = true };
                frame.Scope.Variables[result.Name] = result; // the clause reads the result all the same, so that the error is its one (E1)
                model.RecordDeclaration(clause, result);
            }

            CheckAssertion(clause.Check);
            PopScope();
            if (clause.Ensures && names.FirstOrDefault(moved.Contains) is { } name)
            {
                NotSupported(clause.Line, $"an `ensures` that reads `{name}`, a parameter written `move`, which the body may have moved (I2)");
            }

            SyntaxCopy.Walk(clause.Check, e =>
            {
                if (e is CallExpression c && c.Arguments.FirstOrDefault(a => a.Word is ArgumentWord.Move) is { } argument)
                {
                    NotSupported(argument.Line, "a `move` argument in a contract, which hands over a value the function's caller or body still holds (I3)");
                }
            });
        }
    }

    /// <summary> I4: a method that implements a method of an interface, or overrides a method of a base, takes the <c>requires</c> of the
    /// method it implements or overrides and writes none of its own, <c>added-requires</c> at its first, as C#'s Code Contracts refuse
    /// one; it may write an <c>ensures</c>, checked with those it takes. Reported once per method.
    /// </summary>
    private void RefuseAddedRequires(FunctionDeclaration d, string what)
    {
        if (d.Contracts?.FirstOrDefault(c => !c.Ensures) is { } clause && addedRequires.Add(d))
        {
            Report(ErrorIds.AddedRequires, clause.Line, $"`{d.Name}` {what}, whose `requires` it takes, and writes a `requires` of its own: a method that implements or overrides another writes none, and may add an `ensures` (I4)");
        }
    }

    // I4: the methods RefuseAddedRequires reported, each once
    private readonly HashSet<FunctionDeclaration> addedRequires = new(ReferenceEqualityComparer.Instance);

    // I4: each method of an interface that a class implements by a method it inherits, with that method
    private readonly List<(ClassSymbol Symbol, InterfaceSymbol Face, FunctionSymbol Method, FunctionSymbol Inherited)> inheritedImplementations = [];

    /// <summary> I4, once every method of every class has the methods it implements and overrides. A contract on a method of an interface
    /// that a class implements by a method it inherits is <c>not supported</c> where that method takes no clause of the interface's
    /// method, at any depth, since its code does not check them; a method a base declares for the same interface takes them, and checks
    /// them where it runs. A <c>requires</c> of the inherited method is <c>not supported</c> too where the interface's method has no
    /// clause, since a caller through the interface would have to meet a <c>requires</c> it does not see. And a method that stands for
    /// more than one method that writes a <c>requires</c>, of two interfaces or of an interface and a base, would ask a caller who
    /// reaches it through one of them to meet the <c>requires</c> of the others: it is <c>several-requires</c> at its line, at the method
    /// where they meet, one none of whose methods at first hand takes them all; so is one that stands at first hand for a method that
    /// takes a <c>requires</c> and for one that takes none, whose caller would meet a <c>requires</c> the method it called does not write
    /// (against Eiffel's <c>require else</c>).
    /// </summary>
    private void CheckTakenContracts()
    {
        foreach (var (symbol, face, method, inherited) in inheritedImplementations)
        {
            if (Taken(inherited).Contains(method))
            {
                continue;
            }

            if (method.Declaration?.Contracts is [var clause, ..])
            {
                NotSupported(clause.Line, $"a contract on a method of `{face.Name}` that `{symbol.Name}` implements by a method it inherits, whose code does not check it (I4)");
            }
            else if (Requiring(inherited) is [var hidden, ..])
            {
                NotSupported(hidden.Declaration!.Contracts!.First(c => !c.Ensures).Line, $"a `requires` of `{(hidden.Owner?.Name ?? hidden.Interface?.Name)}.{hidden.Name}` in a method `{symbol.Name}` inherits, which implements the method of `{face.Name}`, and that one writes none (I4)");
            }
        }

        foreach (var symbol in classDeclared)
        {
            foreach (var method in symbol.Methods.Values.SelectMany(list => list).Where(m => !m.IsStatic && !m.IsProperty))
            {
                var sources = TakesFrom(method).ToList();
                var requiring = sources.SelectMany(Requiring).Distinct<FunctionSymbol>(ReferenceEqualityComparer.Instance).ToList();
                if (requiring.Count > 1 && !sources.Any(s => Requiring(s).Count == requiring.Count))
                {
                    var named = string.Join(" and ", requiring.Select(g => $"`{(g.Owner?.Name ?? g.Interface?.Name)}.{g.Name}`"));
                    Report(ErrorIds.SeveralRequires, method.Line, $"`{method.Name}` of `{symbol.Name}` stands for {named}, each with a `requires`, which a caller that reaches it through one of them would have to meet all of: a method stands for at most one method with a `requires` (I4)");
                }
                else if (requiring.Count > 0 && sources.FirstOrDefault(s => Requiring(s).Count == 0) is { } plain)
                {
                    var named = string.Join(" and ", requiring.Select(g => $"`{(g.Owner?.Name ?? g.Interface?.Name)}.{g.Name}`"));
                    Report(ErrorIds.SeveralRequires, method.Line, $"`{method.Name}` of `{symbol.Name}` stands for {named}, with a `requires`, and for `{(plain.Owner?.Name ?? plain.Interface?.Name)}.{plain.Name}`, with none, whose caller would have to meet a `requires` it does not see: a method that stands for a method with a `requires` stands for none without one (I4)");
                }
            }
        }
    }

    /// <summary>I4: the methods whose clauses a method takes at first hand, those of the interfaces it implements and the one it overrides.</summary>
    private IEnumerable<FunctionSymbol> TakesFrom(FunctionSymbol f) => f.Overridden is { } overridden ? [.. model.InheritsOf(f), overridden] : model.InheritsOf(f);

    /// <summary>I4: a method and the methods whose clauses it takes, at any depth, each once.</summary>
    private HashSet<FunctionSymbol> Taken(FunctionSymbol f)
    {
        var seen = new HashSet<FunctionSymbol>(ReferenceEqualityComparer.Instance);
        var pending = new Queue<FunctionSymbol>([f]);
        while (pending.TryDequeue(out var g))
        {
            if (seen.Add(g))
            {
                foreach (var source in TakesFrom(g))
                {
                    pending.Enqueue(source);
                }
            }
        }

        return seen;
    }

    /// <summary>I4: of a method and the methods whose clauses it takes, those that write a <c>requires</c> of their own.</summary>
    private List<FunctionSymbol> Requiring(FunctionSymbol f) => [.. Taken(f).Where(g => g.Declaration?.Contracts?.Any(c => !c.Ensures) == true)];

    /// <summary>
    /// I4: the clauses of each method of each interface of the file, read in a frame of the method's parameters alone, where an
    /// interface has no field and no instance, against its result; the method of a class or an actor that implements it checks them
    /// where it runs (<see cref="SemanticModel.RecordInherits"/>).
    /// </summary>
    private void CheckInterfaceContracts()
    {
        foreach (var face in interfaceDeclared)
        {
            foreach (var m in face.Methods.Where(m => m.Declaration?.Contracts is not null))
            {
                var d = m.Declaration!;
                frame = new Frame { ReturnType = m.ReturnType, Line = d.Line, Reserved = ReservedAt(d.Line) };
                foreach (var (p, node) in m.Parameters.Zip(d.Parameters))
                {
                    DeclareParameter(p.Name, p.Type, p.Mut, p.Line, node, p.Move);
                }

                CheckClauses($"{face.Name}.{d.Name}", d.Contracts, m.ReturnType, m.Parameters);
            }
        }
    }
}
