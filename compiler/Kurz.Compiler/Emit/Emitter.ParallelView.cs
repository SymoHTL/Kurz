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
        var c = (CallExpression)Unwrap(view);
        var info = Model.CallOf(c);
        var receiver = ViewReceiver(c);
        if (info.Kind == CallKind.ViewOpen)
        {
            return (EmitExpression(receiver), false);
        }

        var (source, owned) = ViewItems(receiver);
        var element = ((ParallelViewType)TypeOf(receiver)).Element;
        var input = new ListType(element);
        string made;
        switch (info.Kind)
        {
            case CallKind.ViewWhere:
                {
                    var test = Arguments(c, info, _ => new FunctionType([element], Types.Bool), _ => false, _ => null, cConvention: false, owned: false).Single();
                    made = fn.Value($"call ptr {WhereHelper(input)}(ptr {source}, {test})");
                    break;
                }

            case CallKind.ViewSelect:
                {
                    var result = ((ParallelViewType)TypeOf(c)).Element;
                    var selector = Arguments(c, info, _ => new FunctionType([element], result), _ => false, _ => null, cConvention: false, owned: false).Single();
                    made = Selected(source, element, result, selector);
                    break;
                }

            case CallKind.ViewOrderBy:
                {
                    // X8, Z11: the sort's own list, a block it copies where another value holds it (M3)
                    var key = ((FunctionType)TypeOf(c.Arguments[0].Value)).Result;
                    var keySelector = Arguments(c, info, _ => new FunctionType([element], key), _ => false, _ => null, cConvention: false, owned: false).Single();
                    if (!owned)
                    {
                        Retain(source, input);
                    }

                    var place = fn.Alloca("ptr", "ordered");
                    fn.Emit($"store ptr {source}, ptr {place}");
                    fn.Emit($"call void {SortByHelper(input, key, c.Line)}(ptr {place}, {keySelector})");
                    return (fn.Value($"load ptr, ptr {place}"), true);
                }

            default:
                throw new InvalidOperationException($"{info.Kind} gives no parallel view at line {c.Line}");
        }

        if (owned)
        {
            Release(source, input);
        }

        return (made, true);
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

    /// <summary>Z9: <c>ForEach</c>, <c>Sum</c>, <c>Any</c>, <c>All</c> and <c>Aggregate</c>, each over the items of the view, after which the list this code made is let go of.</summary>
    private string? EmitViewRead(CallExpression c, CallInfo info)
    {
        var receiver = ViewReceiver(c);
        var (list, owned) = ViewItems(receiver);
        var element = ((ParallelViewType)TypeOf(receiver)).Element;
        var item = Ir(element);
        string? value = null;
        switch (info.Kind)
        {
            case CallKind.ViewForEach:
                {
                    var (code, environment) = Parts(Arguments(c, info, _ => new FunctionType([element], Types.Void), _ => false, _ => null, cConvention: false, owned: false).Single());
                    EachItem(list, element, x => fn.Emit($"call void {code}(ptr {environment}, {item} {x})"));
                    break;
                }

            case CallKind.ViewSum:
                {
                    // T4, T5: each item, or what the selector gives for it, added as `+` adds it
                    var type = Sub(info.Result);
                    var ir = Ir(type);
                    (string Code, string Environment)? selector = c.Arguments.Count == 1
                        ? Parts(Arguments(c, info, _ => new FunctionType([element], type), _ => false, _ => null, cConvention: false, owned: false).Single())
                        : null;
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
                    var (code, environment) = Parts(Arguments(c, info, _ => new FunctionType([element], Types.Bool), _ => false, _ => null, cConvention: false, owned: false).Single());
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

            case CallKind.ViewAggregate:
                {
                    // rayon's `reduce`: the seed, joined with each item by the function, each result the next one's first value
                    var arguments = Arguments(c, info, j => j == 0 ? element : new FunctionType([element, element], element), _ => false, _ => null, cConvention: false, owned: false);
                    var (code, environment) = Parts(arguments[1]);
                    var held = fn.Alloca(item, "aggregate");
                    fn.Emit($"store {arguments[0]}, ptr {held}");
                    if (Counted(element))
                    {
                        Retain(fn.Value($"load {item}, ptr {held}"), element); // the seed, which the aggregate holds
                    }

                    EachItem(list, element, x =>
                    {
                        var before = fn.Value($"load {item}, ptr {held}");
                        var after = fn.Value($"call {item} {code}(ptr {environment}, {item} {before}, {item} {x})");
                        if (Counted(element))
                        {
                            Release(before, element);
                        }

                        fn.Emit($"store {item} {after}, ptr {held}");
                    });
                    value = fn.Value($"load {item}, ptr {held}");
                    break;
                }

            case CallKind.ViewMin or CallKind.ViewMax:
                {
                    // Q16: the least or the greatest item, or what the selector gives for it, ordered as a sort orders it (X8), the first of
                    // equal ones in the items' order, and null for a view with no items
                    var result = (UnionType)Sub(info.Result);
                    var type = Types.NonNull(result)!;
                    var ir = Ir(type);
                    (string Code, string Environment)? selector = c.Arguments.Count == 1
                        ? Parts(Arguments(c, info, _ => new FunctionType([element], type), _ => false, _ => null, cConvention: false, owned: false).Single())
                        : null;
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
