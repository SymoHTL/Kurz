using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Emit;

public sealed partial class Emitter
{
    // ---- contracts (chapter 23) --------------------------------------------------------------------

    // I2: the `ensures` of each function being emitted, by its function, each with the name of the function that writes it, and the slot of
    // `result` where a clause reads it
    private readonly Dictionary<IrFunction, (List<(ContractClause Clause, string Function)> Clauses, string? Result)> ensuring = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// I2, I4: the contracts of a function or a method, once its parameters and its <c>this</c> are in their slots: its own, and those of
    /// the methods it implements or overrides (<see cref="Taken"/>), which it checks where it runs.
    /// </summary>
    private void EmitContracts(FunctionSymbol f, FunctionDeclaration d) =>
        EmitClauses([.. (d.Contracts ?? []).Select(c => (c, Named(f))), .. Taken(f, d)]);

    /// <summary>
    /// I2: every <c>requires</c>, in the order given, and the <c>ensures</c> kept for each return (<see cref="Ensure"/>), with a slot for
    /// <c>result</c> where a clause reads it, of the type <see cref="Checker.Ensured"/> names.
    /// </summary>
    private void EmitClauses(List<(ContractClause Clause, string Function)> clauses)
    {
        var ensures = clauses.Where(c => c.Clause.Ensures).ToList();
        if (ensures.Count > 0)
        {
            string? result = null;
            foreach (var (clause, _) in ensures.Where(c => Model.Declares(c.Clause)))
            {
                result ??= fn.Alloca(Ir(Checker.Ensured(returnType)), "result");
                slots[Model.DeclarationOf(clause)] = result; // a clause a method takes reads the same value in its own variable
            }

            ensuring[fn] = (ensures, result);
        }

        foreach (var (clause, function) in clauses.Where(c => !c.Clause.Ensures))
        {
            EmitContract(clause, function);
        }
    }

    /// <summary>
    /// The name a contract's error gives the function that writes the clause: a method's with its type's. A method of a <c>data</c> type
    /// is a function of the file whose name holds its type's already, <c>Range.Width</c> (D16), so that its own name is the one given.
    /// </summary>
    private static string Named(FunctionSymbol f) => f.Owner?.Name is { } owner ? $"{owner}.{f.Name}" : f.Interface?.Name is { } face ? $"{face}.{f.Name}" : f.Name;

    /// <summary>
    /// I4: the clauses a method takes from the methods it implements or overrides, at any depth, each method once: an interface's, which
    /// writes no <c>this</c>, and a base's, whose <c>this</c> is the instance as its type; their parameters, <c>this</c> among them, read
    /// this function's (the owner, 2026-12-03, issue 662, comment 7372252223, "C#: no requires on impl").
    /// </summary>
    private List<(ContractClause Clause, string Function)> Taken(FunctionSymbol f, FunctionDeclaration d)
    {
        var taken = new List<(ContractClause, string)>();
        var seen = new HashSet<FunctionSymbol>(ReferenceEqualityComparer.Instance) { f };
        var pending = new Queue<FunctionSymbol>(Sources(f));
        while (pending.TryDequeue(out var g))
        {
            if (!seen.Add(g) || g.Declaration is not { } gd)
            {
                continue;
            }

            foreach (var source in Sources(g))
            {
                pending.Enqueue(source);
            }

            if (gd.Contracts is not { Count: > 0 })
            {
                continue; // a method without clauses binds nothing: the checker declares an interface method's parameters for its clauses alone
            }

            for (var i = 0; i < gd.Parameters.Count && i < d.Parameters.Count; i++)
            {
                slots[Model.DeclarationOf(gd.Parameters[i])] = slots[Model.DeclarationOf(d.Parameters[i])]; // the same types (K7, D16)
            }

            if (g.Owner is { } of && !g.IsStatic && f.Owner is { } mine && !ReferenceEquals(of, mine))
            {
                var self = fn.Alloca(Ir(new ClassType(of)), "this");
                var instance = fn.Value($"load {Ir(new ClassType(mine))}, ptr {slots[Model.ThisOf(f)]}");
                fn.Emit($"store {Ir(new ClassType(of))} {Convert(instance, new ClassType(mine), new ClassType(of), d.Line)}, ptr {self}");
                slots[Model.ThisOf(g)] = self; // K6: the instance as its base
            }

            taken.AddRange(gd.Contracts.Select(c => (c, Named(g))));
        }

        return taken;
    }

    /// <summary>
    /// I4: the methods whose clauses a method takes at first hand: the methods of interfaces it implements and the method it overrides;
    /// of a method of a data type, the function of the method its view overrides (D16).
    /// </summary>
    private IEnumerable<FunctionSymbol> Sources(FunctionSymbol f)
    {
        var overridden = f.DataOwner is { } owner
            ? owner.Methods.Values.SelectMany(list => list).FirstOrDefault(view => ReferenceEquals(view.Real, f))?.Overridden?.Real
            : f.Overridden;
        return overridden is null ? Model.InheritsOf(f) : [.. Model.InheritsOf(f), overridden];
    }

    /// <summary>
    /// I2, I4: at a return of the function being emitted, its value, of the IR type of its result, null for none: every <c>ensures</c>, in
    /// the order given, <c>result</c> holding the value; of a function with outcomes (<see cref="Checker.Outcomes"/>), at a return of its
    /// success alone, <c>result</c> holding the success's value, as Code Contracts' <c>Ensures</c> holds on a normal exit (the owner,
    /// 2026-12-03, issue 662, comment 7372016197, Q5, "Success only").
    /// </summary>
    private void Ensure(string? value)
    {
        if (!ensuring.TryGetValue(fn, out var e))
        {
            return; // a function with no `ensures`, a lambda and the function a guarded block is compiled into, whose caller returns
        }

        if (Checker.Outcomes(returnType) is { } union && value is not null)
        {
            var check = fn.Label("ensure");
            var done = fn.Label("ensured");
            fn.CondBranch(IsCase(Tag(value, union), union, union.Cases[0]), check, done);
            fn.Block(check);
            if (e.Result is { } success && !Types.IsVoid(union.Cases[0]))
            {
                fn.Emit($"store {Ir(union.Cases[0])} {Payload(value, union, union.Cases[0])}, ptr {success}");
            }

            foreach (var (clause, function) in e.Clauses)
            {
                EmitContract(clause, function);
            }

            fn.Branch(done);
            fn.Block(done);
            return;
        }

        if (e.Result is { } slot && value is not null)
        {
            fn.Emit($"store {Ir(returnType)} {value}, ptr {slot}");
        }

        foreach (var (clause, function) in e.Clauses)
        {
            EmitContract(clause, function);
        }
    }

    /// <summary>
    /// I2: one clause, at its line as a statement stands at its own: its condition, checked as the condition of <c>check</c> is (Y6), and
    /// where it is false the runtime's <c>ContractFailed</c>, the run-time error <c>contract-failed</c> at the clause's line, whose words
    /// name the clause's kind and function before its text, <c>requires of Max: xs.Count > 0 (0 > 0)</c> (I2; the owner, 2026-12-03,
    /// issue 662, comment 7372016197, Q2).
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
