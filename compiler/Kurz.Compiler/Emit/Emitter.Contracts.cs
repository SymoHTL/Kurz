using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Emit;

public sealed partial class Emitter
{
    // ---- contracts (chapter 23) --------------------------------------------------------------------

    // I2: the `ensures` of each function being emitted, by its function, with its name and the slot of `result` where a clause reads it
    private readonly Dictionary<IrFunction, (string Function, List<ContractClause> Clauses, string? Result)> ensuring = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// I2: a function's contracts, once its parameters are in their slots: every <c>requires</c>, in the order written, and the
    /// <c>ensures</c> kept for each return (<see cref="Ensure"/>), with a slot for <c>result</c> where a clause reads it.
    /// </summary>
    private void EmitContracts(FunctionDeclaration d)
    {
        if (d.Contracts is not { } clauses)
        {
            return;
        }

        var ensures = clauses.Where(c => c.Ensures).ToList();
        if (ensures.Count > 0)
        {
            string? result = null;
            if (ensures.FirstOrDefault(Model.Declares) is { } reads)
            {
                result = fn.Alloca(Ir(returnType), "result");
                slots[Model.DeclarationOf(reads)] = result;
            }

            ensuring[fn] = (d.Name, ensures, result);
        }

        foreach (var clause in clauses.Where(c => !c.Ensures))
        {
            EmitContract(clause, d.Name);
        }
    }

    /// <summary>I2: at a return of the function being emitted, its value, of the IR type of its result, null for none: every <c>ensures</c>, in the order written, <c>result</c> holding the value.</summary>
    private void Ensure(string? value)
    {
        if (!ensuring.TryGetValue(fn, out var e))
        {
            return; // a function with no `ensures`, a lambda and the function a guarded block is compiled into, whose caller returns
        }

        if (e.Result is { } slot && value is not null)
        {
            fn.Emit($"store {Ir(returnType)} {value}, ptr {slot}");
        }

        foreach (var clause in e.Clauses)
        {
            EmitContract(clause, e.Function);
        }
    }

    /// <summary>
    /// I2: one clause, at its line as a statement stands at its own: its condition, checked as the condition of <c>check</c> is (Y6), and
    /// where it is false the runtime's <c>ContractFailed</c>, the run-time error <c>contract-failed</c> at the clause's line, whose words
    /// name the clause's kind and function before its text, <c>requires of Max: xs.Count > 0 (0 > 0)</c> (I2; assumed: Q2 (a) of the
    /// product pass, comment 7365843709).
    /// </summary>
    private void EmitContract(ContractClause clause, string function)
    {
        var f = fn;
        var around = f.Location;
        var outer = origin;
        if (!unit.Runtime)
        {
            origin = clause.Line;
        }

        At(clause.Line);
        try
        {
            InRegion(() => EmitAssertion(clause.Check, "ContractFailed", $"{clause.Word} of {function}: "));
        }
        catch (NotSupportedException e)
        {
            throw Unsupported(clause.Line, e.Message);
        }
        finally
        {
            f.Location = around;
            origin = outer;
        }
    }
}
