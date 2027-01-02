using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using FunctionType = Kurz.Compiler.Semantics.FunctionType;

namespace Kurz.Compiler.Emit;

/// <summary> Chapter 22: the parallel view <c>xs.Parallel()</c> (Z9). A view stands only before its <c>ForEach</c>, as the source of a
/// query and as a loop's collection (Z10), so it is emitted where it is read, over the items of its list on the caller's thread and in
/// their order, one of the orders a run at once can give (Z10, Z11). A body is a lambda, called as a
/// function value is (F11), which borrows its item; a crash in it is the caller's own (Z14).
/// </summary>
public sealed partial class Emitter
{
    /// <summary>
    /// Z9: the list a view is made of, read as any expression is, borrowed. It takes no count: the checker refuses an argument of the read
    /// that changes it, and one that changes a list a body captures, as <c>changed-while-held</c> (M7, Z9, Z10; <c>Checker.HeldBy</c>).
    /// </summary>
    private string ViewSource(Expression view)
    {
        EmitStaticWaits(view.Line); // K20
        return EmitExpression(((MemberAccess)Unwrap(((CallExpression)Unwrap(view)).Callee)).Target);
    }

    /// <summary>Z9: the items of the view, a list this code holds once more: the list a loop over the view walks.</summary>
    private string ViewList(Expression view)
    {
        var list = ViewSource(view);
        Retain(list, new ListType(((ParallelViewType)TypeOf(view)).Element));
        return list;
    }

    /// <summary>Z9: <c>ForEach</c> of a view, its action called once for each item; the action is made before any body runs (D11, Z10).</summary>
    private string? EmitViewForEach(CallExpression c, CallInfo info)
    {
        var view = ((MemberAccess)Unwrap(c.Callee)).Target;
        var element = ((ParallelViewType)TypeOf(view)).Element;
        var list = ViewSource(view);
        var action = Arguments(c, info, _ => new FunctionType([element], Types.Void), _ => false, _ => null, cConvention: false, owned: false).Single();
        var (code, environment) = (fn.Value($"extractvalue {action}, 0"), fn.Value($"extractvalue {action}, 1"));
        EachItem(list, element, item => fn.Emit($"call void {code}(ptr {environment}, {Ir(element)} {item})"));
        return null;
    }
}
