using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using FunctionType = Kurz.Compiler.Semantics.FunctionType;
using UnionType = Kurz.Compiler.Semantics.UnionType;

namespace Kurz.Compiler.Emit;

/// <summary>
/// X12: the queries of a list beside its <c>Where</c> (M9), each giving a new list or a value at once (section 12, the owner, 2026-11-29,
/// issue 626, comment 7253279344, Q2), as Rust's iterator adapters give theirs at a <c>collect</c> or a fold. A function an argument gives
/// is called once for each item, in order, so that one that ends the program ends it at that item, as <c>Where</c>'s test is (M9). The
/// list is read with a count of its own while such a function runs, as <c>SortBy</c> reads it (X8): a lambda changes no variable it
/// captures (F11), but it can change the list through an instance whose field holds it (K2), and the change then copies the block (M3)
/// or replaces it while the walk goes on over this one, so that every call is made over the items of the list as it was read.
/// </summary>
public sealed partial class Emitter
{
    /// <summary>
    /// The list a query is called on, as the checker typed it, and its value, read before the arguments, as <c>Where</c> reads it, with no
    /// count of its own before the query's helper takes one. What keeps the list while the arguments run: the checker's refusal of an
    /// argument that changes a variable or a path of data fields the read holds, <c>changed-while-held</c> (M7); the count a read of a
    /// field of an instance holds to the statement's end (<see cref="InstanceField"/>); and the count a read of a <c>mut</c> parameter
    /// takes where an argument after it runs a call (<c>Calls</c> of the checker, <see cref="HeldCopy"/>). The checker's query cases and the
    /// line <c>query-change-fenced</c> of the fenced program hold them (knowledge/a-borrow-outlives-its-source.md).
    /// </summary>
    private (ListType List, string Value) QuerySource(CallExpression c)
    {
        var target = ((MemberAccess)Unwrap(c.Callee)).Target;
        return ((ListType)TypeOf(target), EmitExpression(target));
    }

    /// <summary>The one function value a query takes, of the given type, as <c>Where</c> takes its test, without its IR type.</summary>
    private string QueryFunction(CallExpression c, CallInfo info, FunctionType type) =>
        Arguments(c, info, _ => type, _ => false, _ => null, cConvention: false, owned: false).Single()["%kz.fn ".Length..];

    /// <summary>A call of the function value in <paramref name="value"/>, a <c>%kz.fn</c>, with the arguments given as typed IR values.</summary>
    private string? CallValue(string value, KurzType result, params string[] arguments)
    {
        var code = fn.Value($"extractvalue %kz.fn {value}, 0");
        var environment = fn.Value($"extractvalue %kz.fn {value}, 1");
        var call = $"call {(Types.IsVoid(result) ? "void" : Ir(result))} {code}(ptr {environment}{string.Concat(arguments.Select(a => ", " + a))})";
        if (Types.IsVoid(result))
        {
            fn.Emit(call);
            return null;
        }

        return fn.Value(call);
    }

    /// <summary>X12: <c>list.Select(selector)</c>, a new list of what the selector gives for each item, in their order, as C#'s <c>Select</c> and Rust's <c>map</c> and <c>collect</c>.</summary>
    private string EmitListSelect(CallExpression c, CallInfo info)
    {
        var (list, source) = QuerySource(c);
        var made = (ListType)Sub(info.Result);
        var selector = QueryFunction(c, info, new FunctionType([list.Element], made.Element));
        var name = Helper($"select.{Lower.Mangle(list)}.{Lower.Mangle(made.Element)}", "ptr", ["ptr", "%kz.fn"], () =>
        {
            var kept = fn.Alloca("ptr", "made");
            fn.Emit($"store ptr null, ptr {kept}");
            var add = Helper($"add.{Lower.Mangle(made)}", "void", ["ptr", Ir(made.Element)], () => AddBody(made));
            Retain("%a0", list);
            EachItem("%a0", list.Element, item =>
            {
                var value = CallValue("%a1", made.Element, $"{Ir(list.Element)} {item}")!; // the list takes the count the call gave it
                fn.Emit($"call void {add}(ptr {kept}, {Ir(made.Element)} {value})");
            });
            Release("%a0", list);
            fn.Return($"ptr {fn.Value($"load ptr, ptr {kept}")}");
        });
        return fn.Value($"call ptr {name}(ptr {source}, %kz.fn {selector})");
    }

    /// <summary>X12: <c>list.ForEach(action)</c>, the action called for each item, in order, as C#'s <c>List.ForEach</c> and Rust's <c>for_each</c>; it gives nothing.</summary>
    private string? EmitListForEach(CallExpression c, CallInfo info)
    {
        var (list, source) = QuerySource(c);
        var action = QueryFunction(c, info, new FunctionType([list.Element], Types.Void));
        var name = Helper($"foreach.{Lower.Mangle(list)}", "void", ["ptr", "%kz.fn"], () =>
        {
            Retain("%a0", list);
            EachItem("%a0", list.Element, item => CallValue("%a1", Types.Void, $"{Ir(list.Element)} {item}"));
            Release("%a0", list);
            fn.Return(null);
        });
        fn.Emit($"call void {name}(ptr {source}, %kz.fn {action})");
        return null;
    }

    /// <summary>
    /// X12: <c>list.Any()</c>, whether the list has an item, and <c>list.Any(test)</c> and <c>list.All(test)</c>, whether the test gives
    /// <c>true</c> for an item and for every item, the walk ending at the first item that decides, as C#'s and Rust's <c>any</c> and
    /// <c>all</c> end: an empty list has none, and all of its none pass.
    /// </summary>
    private string EmitListTest(CallExpression c, CallInfo info, bool all)
    {
        var (list, source) = QuerySource(c);
        if (c.Arguments.Count == 0)
        {
            return fn.Value($"icmp sgt i32 {ListCount(source)}, 0");
        }

        var test = QueryFunction(c, info, new FunctionType([list.Element], Types.Bool));
        var name = Helper($"{(all ? "all" : "any")}.{Lower.Mangle(list)}", "i1", ["ptr", "%kz.fn"], () =>
        {
            Retain("%a0", list);
            EachItem("%a0", list.Element, item =>
            {
                var passed = CallValue("%a1", Types.Bool, $"{Ir(list.Element)} {item}")!;
                var decided = fn.Label("decided");
                var next = fn.Label("next");
                fn.CondBranch(all ? fn.Value($"xor i1 {passed}, true") : passed, decided, next);
                fn.Block(decided);
                Release("%a0", list);
                fn.Return($"i1 {(all ? "false" : "true")}");
                fn.Block(next);
            });
            Release("%a0", list);
            fn.Return($"i1 {(all ? "true" : "false")}");
        });
        return fn.Value($"call i1 {name}(ptr {source}, %kz.fn {test})");
    }

    /// <summary>
    /// X12: <c>list.Sum()</c> and <c>list.Sum(selector)</c>, the items or what the selector gives for them added in order from 0 of their
    /// type, which the sum keeps, as C#'s <c>Sum</c> keeps it: an integer sum that leaves its type raises <c>overflow</c> in a test build
    /// and wraps in any other, as <c>+</c> does (T4, T5), a <c>decimal</c> one raises it in every build (T30), and a <c>float</c> list is
    /// added in a <c>double</c> and the sum made a <c>float</c>, as .NET's <c>Sum</c> of <c>float</c> values adds them. It is emitted in the
    /// function of the call, so that its <c>overflow</c> names the call's line.
    /// </summary>
    private string EmitListSum(CallExpression c, CallInfo info)
    {
        var (list, source) = QuerySource(c);
        var type = Sub(info.Result);
        var selector = c.Arguments.Count == 1 ? QueryFunction(c, info, new FunctionType([list.Element], type)) : null;
        var single = Types.Same(type, Types.Float);
        var adds = single ? Types.Double : type;
        var sum = fn.Alloca(Ir(adds), "sum");
        fn.Emit($"store {Ir(adds)} {(Types.IsDecimal(adds) ? "zeroinitializer" : Types.IsFloating(adds) ? "0.0" : "0")}, ptr {sum}");
        if (selector is not null)
        {
            Retain(source, list);
        }

        EachItem(source, list.Element, item =>
        {
            var value = selector is null ? item : CallValue(selector, type, $"{Ir(list.Element)} {item}")!;
            if (single)
            {
                value = fn.Value($"fpext float {value} to double");
            }

            var before = fn.Value($"load {Ir(adds)}, ptr {sum}");
            var after = Types.IsDecimal(adds) ? DecimalArithmetic(TokenKind.Plus, before, value, c.Line)
                : Types.IsFloating(adds) ? fn.Value($"fadd {Ir(adds)} {before}, {value}")
                : Arithmetic("add", before, value, adds, c.Line, checkedBuild: test);
            fn.Emit($"store {Ir(adds)} {after}, ptr {sum}");
        });
        if (selector is not null)
        {
            Release(source, list);
        }

        var total = fn.Value($"load {Ir(adds)}, ptr {sum}");
        return single ? fn.Value($"fptrunc double {total} to float") : total;
    }

    /// <summary>
    /// X12: <c>list.Min()</c> and <c>list.Max()</c>, the least and the greatest item, and with a selector the least and the greatest value
    /// it gives, ordered as <c>Sort</c> orders them (<see cref="SortLess"/>, X8), so that NaN is the least <c>double</c>, as C#'s
    /// <c>CompareTo</c> orders it; of equal ones the first, as C#'s <c>Min</c> and <c>Max</c> keep it. Null for an empty list (section 6, the
    /// owner, 2026-11-13, #525, Q16, "T?, null when empty").
    /// </summary>
    private string EmitListExtreme(CallExpression c, CallInfo info, bool greatest)
    {
        var (list, source) = QuerySource(c);
        var result = (UnionType)Sub(info.Result);
        var value = Types.NonNull(result)!;
        var selector = c.Arguments.Count == 1 ? QueryFunction(c, info, new FunctionType([list.Element], value)) : null;
        var keyed = selector is not null;
        var parameters = keyed ? new[] { "ptr", "%kz.fn" } : ["ptr"];
        var name = Helper($"{(greatest ? "max" : "min")}.{Lower.Mangle(list)}{(keyed ? "." + Lower.Mangle(value) : "")}", Ir(result), parameters, () =>
        {
            var best = fn.Alloca(Ir(value), "best");
            var found = fn.Alloca("i1", "found");
            fn.Emit($"store i1 false, ptr {found}");
            var less = SortLess(value, c.Line);
            var owned = keyed && Counted(value); // a value the selector gave holds a count of its own, which the walk lets go of where it is not kept
            if (keyed)
            {
                Retain("%a0", list);
            }

            EachItem("%a0", list.Element, item =>
            {
                var candidate = keyed ? CallValue("%a1", value, $"{Ir(list.Element)} {item}")! : item;
                var compare = fn.Label("compare");
                var replace = fn.Label("replace");
                var take = fn.Label("take");
                var skip = fn.Label("skip");
                var next = fn.Label("next");
                fn.CondBranch(fn.Value($"load i1, ptr {found}"), compare, take);
                fn.Block(compare);
                var current = fn.Value($"load {Ir(value)}, ptr {best}");
                var better = greatest
                    ? fn.Value($"call i1 {less}({Ir(value)} {current}, {Ir(value)} {candidate})")
                    : fn.Value($"call i1 {less}({Ir(value)} {candidate}, {Ir(value)} {current})");
                fn.CondBranch(better, replace, skip);
                fn.Block(replace);
                if (owned)
                {
                    Release(current, value);
                }

                fn.Branch(take);
                fn.Block(take);
                fn.Emit($"store {Ir(value)} {candidate}, ptr {best}");
                fn.Emit($"store i1 true, ptr {found}");
                fn.Branch(next);
                fn.Block(skip);
                if (owned)
                {
                    Release(candidate, value);
                }

                fn.Branch(next);
                fn.Block(next);
            });
            if (keyed)
            {
                Release("%a0", list);
            }

            var some = fn.Label("some");
            var none = fn.Label("none");
            fn.CondBranch(fn.Value($"load i1, ptr {found}"), some, none);
            fn.Block(some);
            var kept = fn.Value($"load {Ir(value)}, ptr {best}");
            if (!keyed && Counted(value))
            {
                Retain(kept, value); // the result holds the item it gives, which the list holds too
            }

            fn.Return($"{Ir(result)} {MakeUnion(result, value, kept)}");
            fn.Block(none);
            fn.Return($"{Ir(result)} {MakeUnion(result, Types.Null, "zeroinitializer")}");
        });
        return fn.Value($"call {Ir(result)} {name}(ptr {source}{(keyed ? $", %kz.fn {selector}" : "")})");
    }

    /// <summary>
    /// X12: C#'s two forms of <c>Aggregate</c> (section 12, the owner, 2026-11-29, issue 626, comment 7258003647, Q-D): from the seed, the
    /// function called with the value so far and each item, in order, and giving the value; and without one, from the first item, the
    /// calls over the others, null for an empty list and the item for a list of one, with no call. The value so far holds a count of its
    /// own, let go of once the call with it gave the value after it.
    /// </summary>
    private string EmitListAggregate(CallExpression c, CallInfo info)
    {
        var (list, source) = QuerySource(c);
        return EmitAggregate(c, info, list, () => source);
    }

    /// <summary>
    /// X12, Z9: the fold of <c>Aggregate</c> in either form over the items <paramref name="source"/> gives after the arguments ran, a
    /// list of type <paramref name="list"/>, a list's own, read before them as a receiver is (D11), or the one a parallel view's bodies
    /// make where the view is read, after them (Z10; Z9: the view's <c>Aggregate</c> takes a list's two forms).
    /// </summary>
    private string EmitAggregate(CallExpression c, CallInfo info, ListType list, Func<string> source)
    {
        if (c.Arguments.Count == 2)
        {
            var accumulator = Sub(info.Result);
            var step = new FunctionType([accumulator, list.Element], accumulator);
            var values = Arguments(c, info, i => i == 0 ? accumulator : step, _ => false, _ => null, cConvention: false, owned: false);
            var seeded = Helper($"aggregate.seed.{Lower.Mangle(list)}.{Lower.Mangle(accumulator)}", Ir(accumulator), ["ptr", Ir(accumulator), "%kz.fn"], () =>
            {
                var so = fn.Alloca(Ir(accumulator), "value");
                if (Counted(accumulator))
                {
                    Retain("%a1", accumulator); // the value so far holds the seed with a count of its own
                }

                fn.Emit($"store {Ir(accumulator)} %a1, ptr {so}");
                Retain("%a0", list);
                EachItem("%a0", list.Element, item =>
                {
                    var before = fn.Value($"load {Ir(accumulator)}, ptr {so}");
                    var after = CallValue("%a2", accumulator, $"{Ir(accumulator)} {before}", $"{Ir(list.Element)} {item}")!;
                    if (Counted(accumulator))
                    {
                        Release(before, accumulator);
                    }

                    fn.Emit($"store {Ir(accumulator)} {after}, ptr {so}");
                });
                Release("%a0", list);
                fn.Return($"{Ir(accumulator)} {fn.Value($"load {Ir(accumulator)}, ptr {so}")}");
            });
            var items = source();
            return fn.Value($"call {Ir(accumulator)} {seeded}(ptr {items}, {values[0]}, {values[1]})");
        }

        var result = (UnionType)Sub(info.Result);
        var element = list.Element;
        var func = QueryFunction(c, info, new FunctionType([element, element], element));
        var name = Helper($"aggregate.{Lower.Mangle(list)}", Ir(result), ["ptr", "%kz.fn"], () =>
        {
            var so = fn.Alloca(Ir(element), "value");
            var found = fn.Alloca("i1", "found");
            fn.Emit($"store i1 false, ptr {found}");
            Retain("%a0", list);
            EachItem("%a0", element, item =>
            {
                var first = fn.Label("first");
                var fold = fn.Label("fold");
                var next = fn.Label("next");
                fn.CondBranch(fn.Value($"load i1, ptr {found}"), fold, first);
                fn.Block(first);
                if (Counted(element))
                {
                    Retain(item, element); // the value so far holds the first item with a count of its own
                }

                fn.Emit($"store {Ir(element)} {item}, ptr {so}");
                fn.Emit($"store i1 true, ptr {found}");
                fn.Branch(next);
                fn.Block(fold);
                var before = fn.Value($"load {Ir(element)}, ptr {so}");
                var after = CallValue("%a1", element, $"{Ir(element)} {before}", $"{Ir(element)} {item}")!;
                if (Counted(element))
                {
                    Release(before, element);
                }

                fn.Emit($"store {Ir(element)} {after}, ptr {so}");
                fn.Branch(next);
                fn.Block(next);
            });
            Release("%a0", list);
            var some = fn.Label("some");
            var none = fn.Label("none");
            fn.CondBranch(fn.Value($"load i1, ptr {found}"), some, none);
            fn.Block(some);
            fn.Return($"{Ir(result)} {MakeUnion(result, element, fn.Value($"load {Ir(element)}, ptr {so}"))}");
            fn.Block(none);
            fn.Return($"{Ir(result)} {MakeUnion(result, Types.Null, "zeroinitializer")}");
        });
        var all = source();
        return fn.Value($"call {Ir(result)} {name}(ptr {all}, %kz.fn {func})");
    }

    /// <summary>
    /// X12: <c>list.OrderBy(keySelector)</c>, a new list of the items sorted by the key as <c>SortBy</c> sorts the list it is called on (X8:
    /// stable, the key made once for each item, in the order of the list), the list called on left as it was (Q-D3 of issue 626, comment
    /// 7256204901, at its default), as C#'s <c>OrderBy</c> leaves its source. The new list holds the block of the one called on, so that
    /// the sort copies it once where it moves items (M3), and a list of fewer than two items stays that block.
    /// </summary>
    private string EmitListOrderBy(CallExpression c, CallInfo info)
    {
        var (list, source) = QuerySource(c);
        var key = ((FunctionType)TypeOf(c.Arguments[0].Value)).Result;
        var keySelector = QueryFunction(c, info, new FunctionType([list.Element], key));
        var name = Helper($"orderby.{Lower.Mangle(list)}.{Lower.Mangle(key)}", "ptr", ["ptr", "%kz.fn"], () =>
        {
            var made = fn.Alloca("ptr", "made");
            Retain("%a0", list);
            fn.Emit($"store ptr %a0, ptr {made}");
            fn.Emit($"call void {SortByHelper(list, key, c.Line)}(ptr {made}, %kz.fn %a1)");
            fn.Return($"ptr {fn.Value($"load ptr, ptr {made}")}");
        });
        return fn.Value($"call ptr {name}(ptr {source}, %kz.fn {keySelector})");
    }
}
