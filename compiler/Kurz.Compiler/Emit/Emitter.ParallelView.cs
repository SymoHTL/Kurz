using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using FunctionType = Kurz.Compiler.Semantics.FunctionType;
using UnionType = Kurz.Compiler.Semantics.UnionType;

namespace Kurz.Compiler.Emit;

/// <summary>
/// Chapter 22: the parallel view <c>xs.Parallel()</c> (Z9). A view stands only before one of its members and as a loop's collection
/// (Z10), so it is emitted where it is read: the read runs each member's bodies over the items, one member after another, each over
/// the list the member before it gave, on the caller's thread and in the order of the items, one of the orders a run at once can give
/// (Z10, Z11; issue 525, comment 7250308116, Q15 (a), which the owner chose in comment 7253279135). <c>Select</c> gives a new list of the
/// results its body made, <c>Where</c> the list <c>Where</c> of a list gives (M9), <c>OrderBy</c> the list sorted as <c>SortBy</c>
/// sorts one, stably (X8, Z11). A body is a lambda, called as a function value is (F11), which borrows its item; a crash in it is the
/// caller's own (Z14).
/// </summary>
public sealed partial class Emitter
{
    /// <summary>Z9: the view a member of a parallel view is called on.</summary>
    private static Expression ViewReceiver(CallExpression c) => ((MemberAccess)Unwrap(c.Callee)).Target;

    /// <summary>Z9: the items of the view, a list this code holds once more: the list of <c>ToList()</c> and of a loop over the view.</summary>
    private string ViewList(Expression view)
    {
        var (list, owned) = ViewItems(view);
        if (!owned)
        {
            Retain(list, new ListType(((ParallelViewType)TypeOf(view)).Element));
        }

        return list;
    }

    /// <summary>
    /// Z9: the items of the view as a list, and whether this code holds it: the list a view is made of is read as any expression
    /// is, borrowed, and each member's list is made here, held by this code alone.
    /// </summary>
    private (string List, bool Owned) ViewItems(Expression view)
    {
        var (source, stages) = ViewParts(view);
        return RunView(source, stages);
    }

    /// <summary>A member of a view's chain that gives a view: its call, the type of the items it reads and the function value its argument made.</summary>
    private sealed record ViewStage(CallExpression Call, CallInfo Info, KurzType Element, string Function);

    /// <summary>
    /// D11, Z10: what a view's chain gives before the read runs, in the order written: the list the view is made of, read as any
    /// expression is, borrowed, and the function value of each <c>Select</c>, <c>Where</c> and <c>OrderBy</c>, whose bodies run only
    /// where the view is read (<see cref="RunView"/>), after the read's own arguments. The borrowed list takes no count: the checker
    /// refuses a read's argument that changes it, and one that changes a list a body captures, as <c>changed-while-held</c> (M7, Z9,
    /// Z10; <c>Checker.HeldBy</c>), so nothing changes it while it is borrowed.
    /// </summary>
    private (string Source, List<ViewStage> Stages) ViewParts(Expression view)
    {
        var c = (CallExpression)Unwrap(view);
        var info = Model.CallOf(c);
        var receiver = ViewReceiver(c);
        if (info.Kind == CallKind.ViewOpen)
        {
            return (EmitExpression(receiver), []);
        }

        var (source, stages) = ViewParts(receiver);
        var element = ((ParallelViewType)TypeOf(receiver)).Element;
        KurzType result = info.Kind switch
        {
            CallKind.ViewWhere => Types.Bool,
            CallKind.ViewSelect => ((ParallelViewType)TypeOf(c)).Element,
            CallKind.ViewOrderBy => ((FunctionType)TypeOf(c.Arguments[0].Value)).Result,
            _ => throw new InvalidOperationException($"{info.Kind} gives no parallel view at line {c.Line}"),
        };
        var function = Arguments(c, info, _ => new FunctionType([element], result), _ => false, _ => null, cConvention: false, owned: false).Single();
        stages.Add(new ViewStage(c, info, element, function));
        return (source, stages);
    }

    /// <summary>Z10: the bodies of a view's chain over its items, one member's after another, each over the list the member before it gave.</summary>
    private (string List, bool Owned) RunView(string source, List<ViewStage> stages)
    {
        var owned = false;
        foreach (var stage in stages)
        {
            var input = new ListType(stage.Element);
            if (stage.Info.Kind == CallKind.ViewOrderBy)
            {
                // X8, Z11: the sort's own list, a block it copies where another value holds it (M3)
                var key = ((FunctionType)TypeOf(stage.Call.Arguments[0].Value)).Result;
                if (!owned)
                {
                    Retain(source, input);
                }

                var place = fn.Alloca("ptr", "ordered");
                fn.Emit($"store ptr {source}, ptr {place}");
                fn.Emit($"call void {SortByHelper(input, key, stage.Call.Line)}(ptr {place}, {stage.Function})");
                source = fn.Value($"load ptr, ptr {place}");
                owned = true;
                continue;
            }

            var made = stage.Info.Kind == CallKind.ViewWhere
                ? fn.Value($"call ptr {WhereHelper(input)}(ptr {source}, {stage.Function})")
                : Selected(source, stage.Element, ((ParallelViewType)TypeOf(stage.Call)).Element, stage.Function);
            if (owned)
            {
                Release(source, input);
            }

            source = made;
            owned = true;
        }

        return (source, owned);
    }

    /// <summary>Z9: <c>Select</c>, a new list of the result the body makes for each item, in the items' order, each held by the list as the body gave it.</summary>
    private string Selected(string source, KurzType element, KurzType result, string selector)
    {
        var output = new ListType(result);
        var made = fn.Alloca("ptr", "selected");
        fn.Emit($"store ptr null, ptr {made}");
        var (code, environment) = Parts(selector);
        var add = Helper($"add.{Lower.Mangle(output)}", "void", ["ptr", Ir(result)], () => AddBody(output));
        EachItem(source, element, item =>
        {
            var value = fn.Value($"call {Ir(result)} {code}(ptr {environment}, {Ir(element)} {item})");
            fn.Emit($"call void {add}(ptr {made}, {Ir(result)} {value})");
        });
        return fn.Value($"load ptr, ptr {made}");
    }

    /// <summary>F11: the code and the environment of a function value, given as an argument with its type.</summary>
    private (string Code, string Environment) Parts(string function) =>
        (fn.Value($"extractvalue {function}, 0"), fn.Value($"extractvalue {function}, 1"));

    /// <summary>Z9: <c>ForEach</c>, <c>Sum</c>, <c>Min</c>, <c>Max</c>, <c>Any</c>, <c>All</c> and <c>Aggregate</c>, each over the items of the view, after which the list this code made is let go of.</summary>
    private string? EmitViewRead(CallExpression c, CallInfo info)
    {
        var receiver = ViewReceiver(c);
        var (source, stages) = ViewParts(receiver);
        var element = ((ParallelViewType)TypeOf(receiver)).Element;
        if (info.Kind == CallKind.ViewAggregate)
        {
            // D11, Z10: the read's own arguments run before it, so the seed runs before any body of the view, which runs where the read
            // does; C#'s two forms, folded in the items' order through the list's own fold (X12), from the seed or from the first item
            var read = (List: "", Owned: false);
            var folded = EmitAggregate(c, info, new ListType(element), () => (read = RunView(source, stages)).List);
            if (read.Owned)
            {
                Release(read.List, new ListType(element));
            }

            return folded;
        }

        // D11, Z10: the read's own argument, the function of `ForEach`, `Any` and `All` or the selector of `Sum`, `Min` and `Max`, is made
        // before any body of the view runs, as `Aggregate`'s seed is
        KurzType? gives = info.Kind switch
        {
            CallKind.ViewForEach => Types.Void,
            CallKind.ViewSum => Sub(info.Result),
            CallKind.ViewAny or CallKind.ViewAll => Types.Bool,
            CallKind.ViewMin or CallKind.ViewMax => Types.NonNull((UnionType)Sub(info.Result)),
            _ => null,
        };
        (string Code, string Environment)? argument = gives is { } g && c.Arguments.Count == 1
            ? Parts(Arguments(c, info, _ => new FunctionType([element], g), _ => false, _ => null, cConvention: false, owned: false).Single())
            : null;
        var (list, owned) = RunView(source, stages);
        var item = Ir(element);
        string? value = null;
        switch (info.Kind)
        {
            case CallKind.ViewForEach:
                {
                    var (code, environment) = argument!.Value;
                    EachItem(list, element, x => fn.Emit($"call void {code}(ptr {environment}, {item} {x})"));
                    break;
                }

            case CallKind.ViewSum:
                {
                    // T4, T5: each item, or what the selector gives for it, added as `+` adds it
                    var type = Sub(info.Result);
                    var ir = Ir(type);
                    var selector = argument;
                    var sum = fn.Alloca(ir, "sum");
                    fn.Emit($"store {ir} {(Types.IsFloating(type) ? "0.0" : "0")}, ptr {sum}");
                    EachItem(list, element, x =>
                    {
                        var added = selector is { } s ? fn.Value($"call {ir} {s.Code}(ptr {s.Environment}, {item} {x})") : x;
                        var before = fn.Value($"load {ir}, ptr {sum}");
                        var after = Types.IsFloating(type) ? fn.Value($"fadd {ir} {before}, {added}") : Arithmetic("add", before, added, type, c.Line, checkedBuild: test);
                        fn.Emit($"store {ir} {after}, ptr {sum}");
                    });
                    value = fn.Value($"load {ir}, ptr {sum}");
                    break;
                }

            case CallKind.ViewAny or CallKind.ViewAll:
                {
                    // the first item that decides the answer ends the read: one the test passes for `Any`, one it fails for `All`
                    var any = info.Kind == CallKind.ViewAny;
                    var (code, environment) = argument!.Value;
                    var answer = fn.Alloca("i1", any ? "any" : "all");
                    fn.Emit($"store i1 {(any ? "false" : "true")}, ptr {answer}");
                    EachItemUntil(list, element, (x, done) =>
                    {
                        var passed = fn.Value($"call i1 {code}(ptr {environment}, {item} {x})");
                        var decided = fn.Label("decided");
                        var on = fn.Label("on");
                        fn.CondBranch(any ? passed : fn.Value($"xor i1 {passed}, true"), decided, on);
                        fn.Block(decided);
                        fn.Emit($"store i1 {(any ? "true" : "false")}, ptr {answer}");
                        fn.Branch(done);
                        fn.Block(on);
                    });
                    value = fn.Value($"load i1, ptr {answer}");
                    break;
                }

            case CallKind.ViewMin or CallKind.ViewMax:
                {
                    // Q16: the least or the greatest item, or what the selector gives for it, ordered as a sort orders it (X8), the first of
                    // equal ones in the items' order, and null for a view with no items
                    var result = (UnionType)Sub(info.Result);
                    var type = Types.NonNull(result)!;
                    var ir = Ir(type);
                    var selector = argument;
                    var less = SortLess(type, c.Line);
                    var min = info.Kind == CallKind.ViewMin;
                    var best = fn.Alloca(ir, min ? "min" : "max");
                    var found = fn.Alloca("i1", "found");
                    fn.Emit($"store i1 false, ptr {found}");
                    EachItem(list, element, x =>
                    {
                        // a selector's result is this code's own; an item is the list's, held once more where it is kept
                        var candidate = selector is { } s ? fn.Value($"call {ir} {s.Code}(ptr {s.Environment}, {item} {x})") : x;
                        var compare = fn.Label("compare");
                        var take = fn.Label("take");
                        var pass = fn.Label("pass");
                        var next = fn.Label("next");
                        fn.CondBranch(fn.Value($"load i1, ptr {found}"), compare, take);
                        fn.Block(compare);
                        var held = fn.Value($"load {ir}, ptr {best}");
                        var better = min ? fn.Value($"call i1 {less}({ir} {candidate}, {ir} {held})") : fn.Value($"call i1 {less}({ir} {held}, {ir} {candidate})");
                        var replace = fn.Label("replace");
                        fn.CondBranch(better, replace, pass);
                        fn.Block(replace);
                        if (Counted(type))
                        {
                            Release(held, type);
                        }

                        fn.Branch(take);
                        fn.Block(take);
                        if (Counted(type) && selector is null)
                        {
                            Retain(candidate, type);
                        }

                        fn.Emit($"store {ir} {candidate}, ptr {best}");
                        fn.Emit($"store i1 true, ptr {found}");
                        fn.Branch(next);
                        fn.Block(pass);
                        if (Counted(type) && selector is not null)
                        {
                            Release(candidate, type);
                        }

                        fn.Branch(next);
                        fn.Block(next);
                    });
                    var answer = fn.Alloca(Ir(result), "least");
                    var some = fn.Label("some");
                    var none = fn.Label("none");
                    var given = fn.Label("given");
                    fn.CondBranch(fn.Value($"load i1, ptr {found}"), some, none);
                    fn.Block(some);
                    fn.Emit($"store {Ir(result)} {WithNull(result, type, fn.Value($"load {ir}, ptr {best}"), c.Line)}, ptr {answer}");
                    fn.Branch(given);
                    fn.Block(none);
                    fn.Emit($"store {Ir(result)} {MakeUnion(result, Types.Null, "zeroinitializer")}, ptr {answer}");
                    fn.Branch(given);
                    fn.Block(given);
                    value = fn.Value($"load {Ir(result)}, ptr {answer}");
                    break;
                }

            default:
                throw new InvalidOperationException($"{info.Kind} reads no parallel view at line {c.Line}");
        }

        if (owned)
        {
            Release(list, new ListType(element));
        }

        return value;
    }
}
