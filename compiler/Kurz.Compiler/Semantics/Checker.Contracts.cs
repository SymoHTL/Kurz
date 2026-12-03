using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary>
/// Chapter 23, contracts (record section 13, what the build proves): <c>requires</c> and <c>ensures</c> after a function's
/// parameters, each a condition read as the condition of <c>check</c> is (Y6), and checked when the program runs, since no solver
/// proves one in this build.
/// </summary>
public sealed partial class Checker
{
    /// <summary>I3: the clauses the checker read, whose calls <see cref="RefuseRetryMessages"/> reads once every body is read.</summary>
    private readonly HashSet<ContractClause> contracted = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// I1, I2: the clauses of a function of the file, once its parameters are declared. A <c>requires</c> sees the parameters, and an
    /// <c>ensures</c> sees them and <c>result</c>, the function's result, in a scope of its own; a function that gives nothing has no
    /// <c>result</c>, whose name there is <c>unknown-name</c>. Where an <c>ensures</c> names <c>result</c> and a parameter or a
    /// declaration of the file has the name, it is <c>redeclared</c> at the clause's line, and the clause reads the result all the
    /// same (I1; assumed: Q4 (b) of the product pass, comment 7365843709). This build says <c>not supported</c> to an
    /// <c>ensures</c> of a function with outcomes, which Q5 of that pass leaves to the owner, and to one that names a parameter
    /// written <c>move</c>, which the body may have moved (I4).
    /// </summary>
    private void CheckContracts(FunctionSymbol f, FunctionDeclaration d)
    {
        if (d.Contracts is not { } clauses)
        {
            return;
        }

        var outcomes = f.ReturnType is UnionType;
        var moved = f.Parameters.Where(p => p.Move).Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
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
            if (clause.Ensures && !Types.IsVoid(f.ReturnType))
            {
                if (names.Contains("result") && (f.Parameters.Any(p => p.Name == "result") || MetByDeclaration("result") is not null || IsDeclaredName("result")))
                {
                    Report(ErrorIds.Redeclared, clause.Line, $"`result` names the result of `{d.Name}` in its `ensures` (I1), and is visible already (V9)");
                }

                result ??= new VariableSymbol("result", f.ReturnType, false, VariableKind.Parameter, clause.Line) { Read = true };
                frame.Scope.Variables[result.Name] = result; // the clause reads the result all the same, so that the error is its one (E1)
                model.RecordDeclaration(clause, result);
            }

            CheckAssertion(clause.Check);
            PopScope();
            contracted.Add(clause);
            if (clause.Ensures && outcomes)
            {
                NotSupported(clause.Line, "an `ensures` of a function with outcomes, whose `result` and returns checked stand open (I2)");
            }
            else if (clause.Ensures && names.FirstOrDefault(moved.Contains) is { } name)
            {
                NotSupported(clause.Line, $"an `ensures` that reads `{name}`, a parameter written `move`, which the body may have moved (I2)");
            }

            SyntaxCopy.Walk(clause.Check, e =>
            {
                if (e is CallExpression c && c.Arguments.FirstOrDefault(a => a.Word is ArgumentWord.Mut or ArgumentWord.Move) is { } argument)
                {
                    NotSupported(argument.Line, $"a `{(argument.Mut ? "mut" : "move")}` argument in a contract, which changes what the function's caller or body reads (I3)");
                }
            });
        }
    }
}
