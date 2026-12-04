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

    /// <summary>
    /// I1, I2, I4: the clauses, once the parameters are declared. A <c>requires</c> sees the parameters, and an <c>ensures</c> sees them
    /// and <c>result</c>, the value <see cref="Ensured"/> names, in a scope of its own; where that value is <c>void</c>, of a function
    /// that gives nothing or whose success is <c>void</c>, and of a constructor, <c>result</c> is no name, <c>unknown-name</c> there.
    /// Where an <c>ensures</c> names <c>result</c> and a parameter or a declaration of the file has the name, it is <c>redeclared</c> at
    /// the clause's line, and the clause reads the result all the same (I1; the owner, 2026-12-03, issue 662, comment 7372016197, Q4).
    /// A condition may call anything, a message to an actor and a <c>mut</c> argument among them (I3; the same comment, Q6), but for a
    /// <c>move</c> argument, which hands over a value the function's caller or body still holds, and an <c>ensures</c> that names a
    /// parameter written <c>move</c>, which the body may have moved: this build says <c>not supported</c> to both.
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

    /// <summary>
    /// I4: a method that implements a method of an interface, or overrides a method of a base, takes the <c>requires</c> of the method it
    /// implements or overrides and writes none of its own, <c>added-requires</c> at its first, as C#'s Code Contracts refuse one; it may
    /// write an <c>ensures</c>, checked with those it takes (the owner, 2026-12-03, issue 662, comment 7372252223, "C#: no requires on
    /// impl"). Reported once per method.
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
                frame = new Frame { ReturnType = m.ReturnType, Line = d.Line, Reserved = reservedTopLevel };
                foreach (var (p, node) in m.Parameters.Zip(d.Parameters))
                {
                    DeclareParameter(p.Name, p.Type, p.Mut, p.Line, node, p.Move);
                }

                CheckClauses($"{face.Name}.{d.Name}", d.Contracts, m.ReturnType, m.Parameters);
            }
        }
    }
}
