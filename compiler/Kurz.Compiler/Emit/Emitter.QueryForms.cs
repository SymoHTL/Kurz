using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using UnionType = Kurz.Compiler.Semantics.UnionType;

namespace Kurz.Compiler.Emit;

/// <summary>
/// Q1 to Q9: what the loops of a query need beside the code of any loop: the variables in front of them, which start empty, a value that
/// goes on from the variable read for the last time, and the calls the parser wrote for <c>order by</c>, <c>sum</c> and the other words.
/// </summary>
public sealed partial class Emitter
{
    /// <summary>The variables emptied where they were read for the last time (<see cref="LastValue"/>), whose end tests for the empty value.</summary>
    private readonly HashSet<VariableSymbol> emptied = [];

    /// <summary>A variable in front of a query's loop: a list or a map without items, a sum of 0, or null.</summary>
    private void EmitCell(VariableDeclaration v)
    {
        var variable = Model.DeclarationOf(v);
        var type = Sub(variable.Type);
        RequireSupported(type, v.Line);
        var slot = fn.Alloca(Ir(type), v.Name);
        fn.Emit($"store {Ir(type)} {EmptyCell(type)}, ptr {slot}");
        slots[variable] = slot;
        Declare(slot, type);
    }

    private string EmptyCell(KurzType type) => type is UnionType union ? MakeUnion(union, Types.Null, "zeroinitializer") : "zeroinitializer";

    /// <summary>
    /// The value of a variable a query reads for the last time, with the count the variable held, so that a row goes into a list with no
    /// count of its own. In the block that declares the variable the block lets go of it no more; in a block inside it the variable is
    /// left empty. Null for a variable of a type that is not counted or has no empty value, which is read as any other.
    /// </summary>
    private string? LastValue(NameExpression n)
    {
        var variable = Model.VariableOf(n);
        var type = Sub(variable.Type);
        if (!Counted(type) || !Types.Same(TypeOf(n), type) || OwnSlot(n) is not { } slot)
        {
            return null;
        }

        var held = scopes[^1].FindIndex(v => v.Slot == slot);
        if (held >= 0)
        {
            scopes[^1].RemoveAt(held);
            return fn.Value($"load {Ir(type)}, ptr {slot}");
        }

        var empty = type is UnionType ? EmptyCell(type) : EmptyValue(type);
        if (empty is null)
        {
            return null;
        }

        var value = fn.Value($"load {Ir(type)}, ptr {slot}");
        fn.Emit($"store {Ir(type)} {empty}, ptr {slot}");
        emptied.Add(variable);
        return value;
    }

    /// <summary>Q4, Q8: whether the first value sorts before the second, as <c>Sort</c> orders them (X8).</summary>
    private string EmitQueryBefore(CallExpression c)
    {
        var type = TypeOf(c.Arguments[0].Value);
        var left = EmitExpression(c.Arguments[0].Value);
        var right = Convert(EmitExpression(c.Arguments[1].Value), TypeOf(c.Arguments[1].Value), type, c.Line, owned: false);
        return fn.Value($"call i1 {SortLess(type, c.Line)}({Ir(type)} {left}, {Ir(type)} {right})");
    }

    /// <summary>Q8: a sum as the type of its result: a <c>float</c>'s added in <c>double</c> and rounded once, any other as it was added.</summary>
    private string EmitQuerySum(CallExpression c)
    {
        var value = EmitExpression(c.Arguments[0].Value);
        return TypeOf(c) is PrimitiveType { Kind: Primitive.Float } ? fn.Value($"fptrunc double {value} to float") : value;
    }

    /// <summary>Q6, Q8: the sum divided by the count, which is above 0.</summary>
    private string EmitQueryMean(CallExpression c, KurzType result)
    {
        var sum = c.Arguments[0].Value;
        var added = TypeOf(sum);
        var value = EmitExpression(sum);
        var count = EmitExpression(c.Arguments[1].Value);
        if (Types.IsDecimal(added))
        {
            return DecimalArithmetic(TokenKind.Slash, value, DecimalFromInteger(count, Types.Int), c.Line);
        }

        // Q8: unsigned values add up in a `long` or a `double`, so that no unsigned sum comes here
        var total = Types.IsFloating(added) ? value : fn.Value($"sitofp {Ir(added)} {value} to double");
        var mean = fn.Value($"fdiv double {total}, {fn.Value($"sitofp i32 {count} to double")}");
        return result is PrimitiveType { Kind: Primitive.Float } ? fn.Value($"fptrunc double {mean} to float") : mean;
    }

    /// <summary>Q8: the sum divided by the count, or null for a count of 0.</summary>
    private string EmitQueryAverage(CallExpression c)
    {
        var type = (UnionType)TypeOf(c);
        var mean = Types.NonNull(type)!;
        var slot = fn.Alloca(Ir(type), "average");
        var some = fn.Label("some");
        var done = fn.Label("averaged");
        fn.Emit($"store {Ir(type)} {EmptyCell(type)}, ptr {slot}");
        fn.CondBranch(fn.Value($"icmp eq i32 {EmitExpression(c.Arguments[1].Value)}, 0"), done, some);
        fn.Block(some);
        fn.Emit($"store {Ir(type)} {MakeUnion(type, mean, EmitQueryMean(c, mean))}, ptr {slot}");
        fn.Branch(done);
        fn.Block(done);
        return fn.Value($"load {Ir(type)}, ptr {slot}");
    }

    /// <summary>Q3: the row of a <c>join</c>'s second source at the position, or null for a position of -1, a row of the first source that has none.</summary>
    private string EmitQueryAt(CallExpression c)
    {
        var list = (ListType)TypeOf(c.Arguments[0].Value);
        var type = (UnionType)TypeOf(c);
        var items = EmitExpression(c.Arguments[0].Value);
        var position = EmitExpression(c.Arguments[1].Value);
        var slot = fn.Alloca(Ir(type), "row");
        var some = fn.Label("some");
        var done = fn.Label("found");
        fn.Emit($"store {Ir(type)} {EmptyCell(type)}, ptr {slot}");
        fn.CondBranch(fn.Value($"icmp slt i32 {position}, 0"), done, some);
        fn.Block(some);
        var item = ListItem(items, fn.Value($"sext i32 {position} to i64"), list);
        if (Counted(list.Element))
        {
            Retain(item, list.Element);
        }

        fn.Emit($"store {Ir(type)} {Convert(item, list.Element, type, c.Line)}, ptr {slot}");
        fn.Branch(done);
        fn.Block(done);
        return fn.Value($"load {Ir(type)}, ptr {slot}");
    }

    /// <summary>
    /// Q4: the positions of the rows in the order of their keys, a list of <c>int</c>: the keys of each row beside its position, sorted
    /// without a buffer (<see cref="UnstableSort"/>) by the keys in turn and by the position where all are equal, so that rows of equal
    /// keys keep the order they came in. The keys stand in the lists the loop filled, which hold their counts. Where half of the rows or
    /// fewer are read, the first of them are kept as a heap whose greatest stands on top, which each row before it takes the place of,
    /// as Rust's <c>BinaryHeap</c> keeps the least of many and as C#'s <c>OrderBy</c> before <c>Take</c> sorts no more than it gives. The
    /// number read is above 0: the query's writer puts the ordered rows behind a test of the count of <c>take</c>.
    /// </summary>
    private string EmitQueryOrder(CallExpression c)
    {
        var name = ((NameExpression)c.Callee).Name;
        var descending = name[(name.IndexOf('$') + 1)..].Select(d => d == 'd').ToList();
        var keys = c.Arguments.Take(descending.Count).Select(a => a.Value).ToList();
        var types = keys.Select(k => ((ListType)TypeOf(k)).Element).ToList();
        var lists = keys.Select(k => $"ptr {EmitExpression(k)}").ToList();
        var few = c.Arguments.Count > keys.Count;
        if (few)
        {
            var most = fn.Value($"sext i32 {EmitExpression(c.Arguments[keys.Count].Value)} to i64");
            if (c.Arguments.Count > keys.Count + 1)
            {
                var skipped = EmitExpression(c.Arguments[^1].Value);
                var passed = fn.Value($"select i1 {fn.Value($"icmp sgt i32 {skipped}, 0")}, i32 {skipped}, i32 0");
                most = fn.Value($"add i64 {most}, {fn.Value($"zext i32 {passed} to i64")}");
            }

            lists.Add($"i64 {most}");
        }

        var key = $"{name[(name.IndexOf('$') + 1)..]}{string.Concat(types.Select(t => "." + Lower.Mangle(t)))}";
        var (size, align) = (0, 4);
        foreach (var t in types)
        {
            var (bytes, to) = layout.Measure(t);
            size = ((size + to - 1) / to * to) + bytes;
            align = Math.Max(align, to);
        }

        size = (((size + 3) / 4 * 4) + 4 + align - 1) / align * align;
        var row = $"{{ {string.Join(", ", types.Select(Ir))}, i32 }}";
        var sort = new SortOf($"query.{key}", row, RowLess(key, row, types, descending, c.Line), size, align);
        var helper = Helper($"query.order.{(few ? "few." : "")}{key}", "ptr", [.. types.Select(_ => "ptr"), .. few ? ["i64"] : Array.Empty<string>()], () =>
        {
            var count = ListCount("%a0");
            var some = fn.Label("some");
            var none = fn.Label("none");
            fn.CondBranch(fn.Value($"icmp sgt i32 {count}, 0"), some, none);
            fn.Block(none);
            fn.Return("ptr null");
            fn.Block(some);
            var all = fn.Value($"sext i32 {count} to i64");
            var most = $"%a{Number(types.Count)}";
            if (!few && types is [PrimitiveType { Kind: Primitive.String }])
            {
                OrderTexts(all, descending[0]);
                return;
            }

            var positions = !few && types is [var whole] && PackedKey(whole) is { } signed ? OrderCounted(all, whole, signed, descending[0]) : null;
            var fewer = few ? fn.Value($"icmp sle i64 {fn.Value($"shl i64 {most}, 1")}, {all}") : null;
            var n = few ? fn.Value($"select i1 {fewer}, i64 {most}, i64 {all}") : all;
            var bytes = fn.Value($"mul i64 {n}, {fn.Value($"ptrtoint ptr {fn.Value($"getelementptr {row}, ptr null, i32 1")} to i64")}");
            var rows = fn.Value($"call ptr {RuntimeFunction("Allocate")}(i64 {bytes})");
            var items = types.Select((_, i) => fn.Value($"call ptr {StdFunction("ListItems")}(ptr %a{Number(i)})")).ToList();
            string RowOf(string at)
            {
                var filled = "undef";
                for (var i = 0; i < types.Count; i++)
                {
                    var made = fn.Value($"load {Ir(types[i])}, ptr {fn.Value($"getelementptr {Ir(types[i])}, ptr {items[i]}, i64 {at}")}");
                    filled = fn.Value($"insertvalue {row} {filled}, {Ir(types[i])} {made}, {Number(i)}");
                }

                return fn.Value($"insertvalue {row} {filled}, i32 {fn.Value($"trunc i64 {at} to i32")}, {Number(types.Count)}");
            }

            EachPosition(n, "fill", at => fn.Emit($"store {row} {RowOf(at)}, ptr {SortAt(row, rows, at)}"));
            if (few)
            {
                var picked = fn.Label("picked");
                var sorted = fn.Label("sorted");
                fn.CondBranch(fewer!, picked, sorted);
                fn.Block(picked);
                var half = fn.Value($"lshr i64 {n}, 1");
                EachPosition(half, "heap", at => fn.Emit($"call void {Sift(sort)}(ptr {rows}, i64 {fn.Value($"sub i64 {fn.Value($"sub i64 {half}, 1")}, {at}")}, i64 {n})"));
                EachPosition(fn.Value($"sub i64 {all}, {n}"), "pick", at =>
                {
                    var made = RowOf(fn.Value($"add i64 {n}, {at}"));
                    var before = fn.Label("before");
                    var on = fn.Label("on");
                    fn.CondBranch(fn.Value($"call i1 {sort.Less}({row} {made}, {row} {fn.Value($"load {row}, ptr {rows}")})"), before, on);
                    fn.Block(before);
                    fn.Emit($"store {row} {made}, ptr {rows}");
                    fn.Emit($"call void {Sift(sort)}(ptr {rows}, i64 0, i64 {n})");
                    fn.Branch(on);
                    fn.Block(on);
                });
                fn.Branch(sorted);
                fn.Block(sorted);
            }

            fn.Emit($"call void {UnstableSort(sort)}(ptr {rows}, i64 {n})");
            var room = positions ?? Positions(n);
            EachPosition(n, "place", at =>
            {
                var place = fn.Value($"load i32, ptr {fn.Value($"getelementptr {row}, ptr {rows}, i64 {at}, i32 {Number(types.Count)}")}");
                fn.Emit($"store i32 {place}, ptr {fn.Value($"getelementptr i32, ptr {room}, i64 {at}")}");
            });
            fn.Emit($"call void {StdFunction("Free")}(ptr {rows}, i64 {bytes})");
            fn.Return($"ptr {fn.Value($"call ptr {StdFunction("ListTakeOver")}(ptr {room}, i64 {n})")}");
        });
        return fn.Value($"call ptr {helper}({string.Join(", ", lists)})");
    }

    /// <summary>The block of a list of <paramref name="n"/> positions, whose refusal raises <c>allocation-failed</c> (M9).</summary>
    private string Positions(string n)
    {
        var asked = fn.Alloca("i64", "asked");
        var room = fn.Value($"call ptr {StdFunction("ListAllocate")}(i64 {n}, i64 4, ptr {asked})");
        Refused(fn.Value($"icmp eq ptr {room}, null"), asked);
        return room;
    }

    /// <summary>
    /// Q4: the <paramref name="n"/> rows of one string key, the strings of the list <c>%a0</c>, in order (issue K1355): pairs of a key's first
    /// bytes and its position, sorted as <c>SortBy</c> sorts them (<see cref="KeyTextSort"/>), which leaves the positions of equal keys
    /// rising. Descending, the keys are first copied from the last to the first, so that the sorted positions read from their end name
    /// falling keys, and equal ones in the order they came in.
    /// </summary>
    private void OrderTexts(string n, bool descending)
    {
        var items = fn.Value($"call ptr {StdFunction("ListItems")}(ptr %a0)");
        var bytes = fn.Value($"mul i64 {n}, {(descending ? "32" : "16")}");
        var block = fn.Value($"call ptr {RuntimeFunction("Allocate")}(i64 {bytes})");
        var last = fn.Value($"sub i64 {n}, 1");
        var pairs = block;
        if (descending)
        {
            EachPosition(n, "turn", at =>
            {
                var key = fn.Value($"load %kz.str, ptr {SortAt("%kz.str", items, fn.Value($"sub i64 {last}, {at}"))}");
                fn.Emit($"store %kz.str {key}, ptr {SortAt("%kz.str", block, at)}");
            });
            (items, pairs) = (block, SortAt("%kz.str", block, n));
        }

        fn.Emit($"call void {KeyTextSort()}(ptr {pairs}, i64 {n}, ptr {items}, i64 0, i32 {Number(HeadsTaken)}, i64 {n})");
        var room = Positions(n);
        EachPosition(n, "place", at =>
        {
            var place = fn.Value($"load i64, ptr {fn.Value($"getelementptr {{ i64, i64 }}, ptr {pairs}, i64 {at}, i32 1")}");
            if (descending)
            {
                (place, at) = (fn.Value($"sub i64 {last}, {place}"), fn.Value($"sub i64 {last}, {at}"));
            }

            fn.Emit($"store i32 {fn.Value($"trunc i64 {place} to i32")}, ptr {SortAt("i32", room, at)}");
        });
        fn.Emit($"call void {StdFunction("Free")}(ptr {block}, i64 {bytes})");
        fn.Return($"ptr {fn.Value($"call ptr {StdFunction("ListTakeOver")}(ptr {room}, i64 {n})")}");
    }

    /// <summary>
    /// Q4: the <paramref name="n"/> rows of one key that is a whole number, the numbers of the list <c>%a0</c>, in order where the keys are
    /// counted and not compared, as <c>SortBy</c> counts them (<see cref="KeysCounted"/>, issue K1355); the code goes on where they are not,
    /// and the result is the block of positions it fills. Descending, the keys and the positions are read from the last to the first, and
    /// the sorted positions turned round.
    /// </summary>
    private string OrderCounted(string n, KurzType key, bool signed, bool descending)
    {
        var width = layout.Measure(key).Size;
        var room = Positions(n);
        var last = fn.Value($"sub i64 {n}, 1");
        string Turned(string at) => descending ? fn.Value($"sub i64 {last}, {at}") : at;
        EachPosition(n, "number", at => fn.Emit($"store i32 {fn.Value($"trunc i64 {Turned(at)} to i32")}, ptr {SortAt("i32", room, at)}"));
        var items = fn.Value($"call ptr {StdFunction("ListItems")}(ptr %a0)");
        var from = descending ? SortAt(Ir(key), items, last) : items;
        var counted = fn.Label("counted");
        var compared = fn.Label("compared");
        fn.CondBranch(fn.Value($"call i1 {KeysCounted(4, key, signed, descending ? -width : width)}(ptr {room}, i64 {n}, ptr {from})"), counted, compared);
        fn.Block(counted);
        if (descending)
        {
            EachPosition(fn.Value($"lshr i64 {n}, 1"), "swap", at =>
            {
                var (one, other) = (SortAt("i32", room, at), SortAt("i32", room, Turned(at)));
                var (x, y) = (fn.Value($"load i32, ptr {one}"), fn.Value($"load i32, ptr {other}"));
                fn.Emit($"store i32 {y}, ptr {one}");
                fn.Emit($"store i32 {x}, ptr {other}");
            });
        }

        fn.Return($"ptr {fn.Value($"call ptr {StdFunction("ListTakeOver")}(ptr {room}, i64 {n})")}");
        fn.Block(compared);
        return room;
    }

    /// <summary><paramref name="each"/> for every position from 0 to below <paramref name="count"/>, both an <c>i64</c>.</summary>
    private void EachPosition(string count, string what, Action<string> each)
    {
        var counter = fn.Alloca("i64", what);
        fn.Emit($"store i64 0, ptr {counter}");
        var check = fn.Label(what);
        var body = fn.Label($"{what}.each");
        var done = fn.Label($"{what}.done");
        fn.Block(check);
        var at = fn.Value($"load i64, ptr {counter}");
        fn.CondBranch(fn.Value($"icmp slt i64 {at}, {count}"), body, done);
        fn.Block(body);
        each(at);
        fn.Emit($"store i64 {fn.Value($"add i64 {at}, 1")}, ptr {counter}");
        fn.Branch(check);
        fn.Block(done);
    }

    /// <summary>
    /// Q4: the helper that gives whether the row in <c>%a0</c> sorts before the one in <c>%a1</c>: by the first key that tells them
    /// apart, turned where it is <c>descending</c>, and by their positions where none does. One key that <c>&lt;</c> orders as an integer of 64 bits or
    /// fewer stands above the position in one integer, compared once, as <see cref="PairLess"/> does for <c>SortBy</c>; a descending one with its bits turned.
    /// </summary>
    private string RowLess(string key, string row, List<KurzType> types, List<bool> descending, int line) => Helper($"query.less.{key}", "i1", [row, row], () =>
    {
        if (types.Count == 1 && PackedKey(types[0]) is { } signed)
        {
            var bits = $"i{Number((Lower.Size(types[0]) * 8) + 32)}";
            string Packed(string value)
            {
                var high = fn.Value($"{(signed ? "sext" : "zext")} {Ir(types[0])} {fn.Value($"extractvalue {row} {value}, 0")} to {bits}");
                var place = fn.Value($"zext i32 {fn.Value($"extractvalue {row} {value}, 1")} to {bits}");
                var above = fn.Value($"shl {bits} {(descending[0] ? fn.Value($"xor {bits} {high}, -1") : high)}, 32");
                return fn.Value($"or {bits} {above}, {place}");
            }

            fn.Return($"i1 {fn.Value($"icmp {(signed ? "slt" : "ult")} {bits} {Packed("%a0")}, {Packed("%a1")}")}");
            return;
        }

        for (var i = 0; i < types.Count; i++)
        {
            var type = Ir(types[i]);
            var (a, b) = descending[i] ? ("%a1", "%a0") : ("%a0", "%a1");
            var x = fn.Value($"extractvalue {row} {a}, {Number(i)}");
            var y = fn.Value($"extractvalue {row} {b}, {Number(i)}");
            var before = fn.Label("before");
            var other = fn.Label("other");
            var after = fn.Label("after");
            var equal = fn.Label("equal");
            string below;
            string above;
            if (types[i] is PrimitiveType { Kind: Primitive.String })
            {
                var order = fn.Value($"call i32 {RuntimeFunction("Order")}({type} {x}, {type} {y})"); // two strings are read once (issue K1355)
                (below, above) = (fn.Value($"icmp slt i32 {order}, 0"), $"icmp sgt i32 {order}, 0");
            }
            else
            {
                var less = SortLess(types[i], line);
                (below, above) = (fn.Value($"call i1 {less}({type} {x}, {type} {y})"), $"call i1 {less}({type} {y}, {type} {x})");
            }

            fn.CondBranch(below, before, other);
            fn.Block(before);
            fn.Return("i1 true");
            fn.Block(other);
            fn.CondBranch(fn.Value(above), after, equal);
            fn.Block(after);
            fn.Return("i1 false");
            fn.Block(equal);
        }

        fn.Return($"i1 {fn.Value($"icmp ult i32 {fn.Value($"extractvalue {row} %a0, {Number(types.Count)}")}, {fn.Value($"extractvalue {row} %a1, {Number(types.Count)}")}")}");
    });
}
