using Kurz.Compiler.Build;
using Kurz.Compiler.Semantics;
using UnionType = Kurz.Compiler.Semantics.UnionType;
using VoidType = Kurz.Compiler.Semantics.VoidType;

namespace Kurz.Compiler.Emit;

/// <summary> Y15: the values for the run of the build of <c>kurz test</c>, each a global of the module that every test reads. One start of the
/// program computes them, writes each as bytes into a file and runs no test; the process of a test reads them from that file, its own copy of
/// each (record section 13). The layout is the build's own: both sides are one program, so a value that holds no block stands as its bytes in
/// memory, a string, a list and a map as their count and what they hold, a block of a <c>data</c> value as the number of its type and its
/// fields, and a union as its tag and its case. The insides of a list, of a map and of a block wait on a work list, taken last first by the
/// writer and by the reader alike, so that a chain of any length takes no stack deeper than the nesting of the types in it (section 3), but
/// for one through the keys of maps, each read whole for its hash.
/// </summary>
public sealed partial class Emitter
{
    private readonly List<RunValueEntry> runValueEntries = []; // Y15: the values the runner names in the words of a failure

    /// <summary>Y15: the global of each value for the run, which <see cref="Place"/> gives a test's read of it, declared before any code.</summary>
    private void DeclareRunValues()
    {
        if (!runsTests)
        {
            return;
        }

        foreach (var (d, read) in Model.RunValues)
        {
            RequireSupported(read.Type, d.Line);
            var name = $"@\"v.{unit.Prefix}.{read.Name}\"";
            module.Global($"{name} = internal global {Ir(read.Type)} {Zero(read.Type)}");
            statics[read] = name;
            var (file, line) = Placed(d.Line);
            runValueEntries.Add(new RunValueEntry(Folders.Bare(read.Name), line) { File = file == unit.File ? null : file });
        }
    }

    /// <summary>
    /// Y15: before the first test, the values for the run. A process with <c>KURZ_VALUES</c>, the path of the run's file, and
    /// <c>KURZ_TEST=values</c> computes them, in the order of the files and of their declarations, writes each to the file when it is
    /// made and ends with 0; one with that path and a test's index reads them from the file; and one without the path computes them for
    /// itself, so that a test's process started by hand needs no file (proposed). A value whose code fails ends the process as a
    /// failure of the top-level code does, with its error on standard error and the exit code 1.
    /// </summary>
    private void EmitRunValues()
    {
        if (Model.RunValues.Count == 0)
        {
            return;
        }

        var (testFound, test) = EmitVariable(TestRunner.Variable, "test");
        var (found, path) = EmitVariable(TestRunner.ValuesVariable, "values");
        var mode = fn.Value($"call i32 {RuntimeFunction("ValuesMode")}(i32 {testFound}, %kz.str {test}, i32 {found}, i64 {RunSeed()}, i1 {(ordered ? "true" : "false")})"); // 0 computed here, 1 written too, 2 read
        var file = fn.Alloca("i32", "file");
        fn.Emit($"store i32 -1, ptr {file}");
        var opens = fn.Label("values.open");
        var takes = fn.Label("values.read");
        var makes = fn.Label("values.make");
        var done = fn.Label("values.done");
        fn.Terminate($"switch i32 {mode}, label %{makes} [ i32 1, label %{opens} i32 2, label %{takes} ]");

        fn.Block(opens);
        var target = fn.Value($"call ptr {RuntimeFunction("CPath")}(%kz.str {path})");
        var opened = SysCall("OpenFile", $"ptr {target}, i1 true");
        FreePath(target, path);
        ValuesFailBelow(opened, "0");
        fn.Emit($"store i32 {fn.Value($"trunc i64 {opened} to i32")}, ptr {file}");
        fn.Branch(makes);

        fn.Block(takes);
        var bytes = fn.Alloca("ptr", "bytes");
        fn.Emit($"store ptr null, ptr {bytes}");
        var source = fn.Value($"call ptr {RuntimeFunction("CPath")}(%kz.str {path})");
        var read = fn.Value($"call i64 {ReadAll()}(ptr {source}, ptr {bytes})");
        FreePath(source, path);
        ValuesFailBelow(read, "0");
        var list = fn.Value($"load ptr, ptr {bytes}");
        var (items, count) = BytesOf(list);
        fn.Emit($"call void {RuntimeFunction("ValuesFrom")}(ptr {items}, i64 {count})");
        foreach (var (_, value) in Model.RunValues)
        {
            fn.Emit($"call void {RuntimeFunction("ValueNext")}()"); // past the count of the value's bytes, which the runner reads
            fn.Emit($"call void {TakeInto(value.Type)}(ptr {statics[value]})");
            fn.Emit($"call void {RuntimeFunction("ValueDrain")}(i64 0)");
        }

        Release(list, new ListType(Types.Byte));
        fn.Branch(done);

        fn.Block(makes);
        foreach (var (d, value) in Model.RunValues)
        {
            InScope(() =>
            {
                EmitStatement(d.Declaration);
                if (fn.Terminated)
                {
                    return;
                }

                var ir = Ir(value.Type);
                var made = fn.Value($"load {ir}, ptr {Place(Model.DeclarationOf(d.Declaration), d.Line)}");
                if (Counted(value.Type))
                {
                    Retain(made, value.Type);
                }

                fn.Emit($"store {ir} {made}, ptr {statics[value]}");
            });
            if (fn.Terminated)
            {
                break; // a value that always fails ends the process, and nothing after it is reached
            }

            var writes = fn.Label("value.write");
            var kept = fn.Label("value.kept");
            fn.CondBranch(fn.Value($"icmp eq i32 {mode}, 1"), writes, kept);
            fn.Block(writes);
            fn.Emit($"call void {RuntimeFunction("ValueStart")}()");
            fn.Emit($"call void {PutFrom(value.Type)}(ptr {statics[value]})");
            fn.Emit($"call void {RuntimeFunction("ValueDrain")}(i64 0)");
            var size = fn.Value($"call i64 {RuntimeFunction("ValueEnd")}()");
            ValuesFailBelow(SysCall("WriteFile", $"i32 {fn.Value($"load i32, ptr {file}")}, ptr {fn.Value($"call ptr {RuntimeFunction("ValueBytes")}()")}, i64 {size}"), size);
            fn.Branch(kept);
            fn.Block(kept);
        }

        if (!fn.Terminated)
        {
            var ends = fn.Label("values.end");
            fn.CondBranch(fn.Value($"icmp eq i32 {mode}, 1"), ends, done);
            fn.Block(ends);
            ValuesFailBelow(SysCall("CloseFile", $"i32 {fn.Value($"load i32, ptr {file}")}"), "0");
            fn.Emit($"call void {RuntimeFunction("Finish")}()");
            fn.Unreachable();
        }

        fn.Block(done);
    }

    /// <summary>Y15: a call on the run's file that gave less than <paramref name="least"/>, a failure or a write cut short, ends the process with <c>error: test-values (&lt;the system's number&gt;)</c>, or by the runtime's function <paramref name="ends"/> names.</summary>
    private void ValuesFailBelow(string result, string least, string ends = "ValuesFailed")
    {
        var failed = fn.Label("values.failed");
        var ok = fn.Label("values.ok");
        fn.CondBranch(fn.Value($"icmp slt i64 {result}, {least}"), failed, ok);
        fn.Block(failed);
        fn.Emit($"call void {RuntimeFunction(ends)}(i64 {result})");
        fn.Unreachable();
        fn.Block(ok);
    }

    /// <summary>The bytes a value of the IR type takes in a slot, an array's item among them.</summary>
    private string SizeOf(string ir) => fn.Value($"ptrtoint ptr {fn.Value($"getelementptr {ir}, ptr null, i32 1")} to i64");

    private void PutBytes(string from, string count) => fn.Emit($"call void {RuntimeFunction("ValuePut")}(ptr {from}, i64 {count})");

    private void TakeBytes(string into, string count) => fn.Emit($"call void {RuntimeFunction("ValueTake")}(ptr {into}, i64 {count})");

    /// <summary>An integer of <paramref name="bits"/> bits written.</summary>
    private void PutNumber(string value, int bits)
    {
        var slot = fn.Alloca($"i{Number(bits)}", "number");
        fn.Emit($"store i{Number(bits)} {value}, ptr {slot}");
        PutBytes(slot, Number(bits / 8));
    }

    /// <summary>An integer of <paramref name="bits"/> bits read.</summary>
    private string TakeNumber(int bits)
    {
        var slot = fn.Alloca($"i{Number(bits)}", "number");
        TakeBytes(slot, Number(bits / 8));
        return fn.Value($"load i{Number(bits)}, ptr {slot}");
    }

    private void Later(string block, string fill) => fn.Emit($"call void {RuntimeFunction("ValueLater")}(ptr {block}, ptr {fill})");

    /// <summary>The helper that writes the value of the type in the slot <c>%a0</c>, the insides of its lists and blocks left on the work list.</summary>
    private string PutFrom(KurzType type) => Helper($"value.put.{Lower.Mangle(type)}", "void", ["ptr"], () =>
    {
        PutAt("%a0", type);
        fn.Return(null);
    });

    /// <summary>The helper that reads what <see cref="PutFrom"/> wrote of a value of the type into the slot <c>%a0</c>, which holds nothing before.</summary>
    private string TakeInto(KurzType type) => Helper($"value.take.{Lower.Mangle(type)}", "void", ["ptr"], () =>
    {
        TakeAt("%a0", type);
        fn.Return(null);
    });

    private void PutAt(string slot, KurzType type)
    {
        if (!Counted(type))
        {
            PutBytes(slot, SizeOf(Ir(type)));
            return;
        }

        switch (type)
        {
            case PrimitiveType { Kind: Primitive.String }:
                {
                    var text = fn.Value($"load %kz.str, ptr {slot}");
                    var count = fn.Value($"and i64 {fn.Value($"extractvalue %kz.str {text}, 1")}, 9223372036854775807"); // without the mark of a block
                    PutNumber(count, 64);
                    PutBytes(fn.Value($"extractvalue %kz.str {text}, 0"), count);
                    return;
                }

            case ListType list:
                Held(slot, block =>
                {
                    var count = fn.Value($"zext i32 {fn.Value($"load i32, ptr {fn.Value($"getelementptr i8, ptr {block}, i64 8")}")} to i64");
                    PutNumber(count, 64);
                    if (Counted(list.Element))
                    {
                        Later(block, PutItems(list));
                    }
                    else
                    {
                        PutBytes(fn.Value($"getelementptr i8, ptr {block}, i64 16"), fn.Value($"mul i64 {count}, {SizeOf(Ir(list.Element))}"));
                    }
                });
                return;
            case MapType map:
                Held(slot, block =>
                {
                    PutNumber(fn.Value($"zext i32 {fn.Value($"call i32 {StdFunction("MapCount")}(ptr {block})")} to i64"), 64);
                    fn.Emit($"call void {PutEntries(map)}(ptr {block})");
                });
                return;
            case DataType d when layout.IsBlock(d):
                {
                    var block = fn.Value($"load ptr, ptr {slot}");
                    fn.Emit($"call void {PutBlock(Family(d))}(ptr {block})");
                    return;
                }

            case DataType d:
                {
                    var fields = Layout.Fields(d);
                    for (var i = 0; i < fields.Count; i++)
                    {
                        fn.Emit($"call void {PutFrom(fields[i])}(ptr {PartAt(d, slot, i)})");
                    }

                    return;
                }

            case UnionType u:
                {
                    var tag = Tag(fn.Value($"load {Ir(u)}, ptr {slot}"), u);
                    PutNumber(tag, layout.TagBits(u));
                    var niche = layout.Niche(u) is not null;
                    var done = fn.Label("case.done");
                    ByCase(tag, u, u.Cases, c =>
                    {
                        if (c is not (VoidType or NullType))
                        {
                            fn.Emit($"call void {PutFrom(c)}(ptr {(niche ? slot : PartAt(u, slot, 1))})"); // a union with a niche is laid out as its one case that holds a value
                        }

                        fn.Branch(done);
                    });
                    fn.Block(done);
                    return;
                }

            default:
                throw new InvalidOperationException($"{Types.A(type)} in a value for the run, which the checker refuses (Y15)");
        }

        void Held(string place, Action<string> held)
        {
            var block = fn.Value($"load ptr, ptr {place}");
            var none = fn.Label("none");
            var some = fn.Label("some");
            var done = fn.Label("put");
            fn.CondBranch(fn.Value($"icmp eq ptr {block}, null"), none, some);
            fn.Block(none);
            PutNumber("0", 64);
            fn.Branch(done);
            fn.Block(some);
            held(block);
            fn.Branch(done);
            fn.Block(done);
        }
    }

    private void TakeAt(string slot, KurzType type)
    {
        if (!Counted(type))
        {
            TakeBytes(slot, SizeOf(Ir(type)));
            return;
        }

        switch (type)
        {
            case PrimitiveType { Kind: Primitive.String }:
                Counting(slot, $"%kz.str {StringValue(string.Empty)}", count =>
                {
                    var bytes = fn.Value($"call ptr {RuntimeFunction("CopyBytes")}(ptr {fn.Value($"call ptr {RuntimeFunction("ValuePart")}(i64 {count})")}, i64 {count})");
                    var text = fn.Value($"insertvalue %kz.str undef, ptr {bytes}, 0");
                    fn.Emit($"store %kz.str {fn.Value($"insertvalue %kz.str {text}, i64 {fn.Value($"or i64 {count}, -9223372036854775808")}, 1")}, ptr {slot}"); // the mark: a block
                });
                return;
            case ListType list:
                Counting(slot, "ptr null", count =>
                {
                    var size = fn.Value($"mul i64 {count}, {SizeOf(Ir(list.Element))}");
                    var block = fn.Value($"call ptr {RuntimeFunction("Allocate")}(i64 {fn.Value($"add i64 16, {size}")})");
                    var items = fn.Value($"trunc i64 {count} to i32");
                    fn.Emit($"store i64 1, ptr {block}");
                    fn.Emit($"store i32 {items}, ptr {fn.Value($"getelementptr i8, ptr {block}, i64 8")}");
                    fn.Emit($"store i32 {items}, ptr {fn.Value($"getelementptr i8, ptr {block}, i64 12")}");
                    fn.Emit($"store ptr {block}, ptr {slot}");
                    if (Counted(list.Element))
                    {
                        Later(block, TakeItems(list));
                    }
                    else
                    {
                        TakeBytes(fn.Value($"getelementptr i8, ptr {block}, i64 16"), size);
                    }
                });
                return;
            case MapType map:
                Counting(slot, "ptr null", count =>
                {
                    fn.Emit($"store ptr null, ptr {slot}");
                    var taken = Allocate(Taken(map));
                    fn.Emit($"store ptr {slot}, ptr {taken}");
                    fn.Emit($"store i64 {count}, ptr {fn.Value($"getelementptr {Taken(map)}, ptr {taken}, i32 0, i32 1")}");
                    Later(taken, TakeEntry(map));
                });
                return;
            case DataType d when layout.IsBlock(d):
                fn.Emit($"store ptr {fn.Value($"call ptr {TakeBlock(Family(d))}()")}, ptr {slot}");
                return;
            case DataType d:
                {
                    var fields = Layout.Fields(d);
                    for (var i = 0; i < fields.Count; i++)
                    {
                        fn.Emit($"call void {TakeInto(fields[i])}(ptr {PartAt(d, slot, i)})");
                    }

                    return;
                }

            case UnionType u:
                {
                    var tag = TakeNumber(layout.TagBits(u));
                    var niche = layout.Niche(u) is not null;
                    var done = fn.Label("case.done");
                    ByCase(tag, u, u.Cases, c =>
                    {
                        if (niche && c is NullType)
                        {
                            fn.Emit($"store {Ir(u)} {MakeUnion(u, c, null)}, ptr {slot}");
                        }
                        else if (!niche)
                        {
                            fn.Emit($"store i{Number(layout.TagBits(u))} {tag}, ptr {slot}");
                        }

                        if (c is not (VoidType or NullType))
                        {
                            fn.Emit($"call void {TakeInto(c)}(ptr {(niche ? slot : PartAt(u, slot, 1))})");
                        }

                        fn.Branch(done);
                    });
                    fn.Block(done);
                    return;
                }

            default:
                throw new InvalidOperationException($"{Types.A(type)} in a value for the run, which the checker refuses (Y15)");
        }

        void Counting(string place, string empty, Action<string> some)
        {
            var count = TakeNumber(64);
            var none = fn.Label("none");
            var holds = fn.Label("some");
            var done = fn.Label("taken");
            fn.CondBranch(fn.Value($"icmp eq i64 {count}, 0"), none, holds);
            fn.Block(none);
            fn.Emit($"store {empty}, ptr {place}");
            fn.Branch(done);
            fn.Block(holds);
            some(count);
            fn.Branch(done);
            fn.Block(done);
        }
    }

    /// <summary>The loop over the items of the list's block <c>%a0</c>, <paramref name="each"/> given the address of one.</summary>
    private void EachItemOf(ListType type, Action<string> each)
    {
        var count = fn.Value($"zext i32 {fn.Value($"load i32, ptr {fn.Value("getelementptr i8, ptr %a0, i64 8")}")} to i64");
        var items = fn.Value("getelementptr i8, ptr %a0, i64 16");
        Times(count, i => each(fn.Value($"getelementptr {Ir(type.Element)}, ptr {items}, i64 {i}")));
        fn.Return(null);
    }

    private void Times(string count, Action<string> each)
    {
        var index = fn.Alloca("i64", "index");
        fn.Emit($"store i64 0, ptr {index}");
        var check = fn.Label("each.check");
        var body = fn.Label("each");
        var done = fn.Label("each.done");
        fn.Branch(check);
        fn.Block(check);
        var i = fn.Value($"load i64, ptr {index}");
        fn.CondBranch(fn.Value($"icmp slt i64 {i}, {count}"), body, done);
        fn.Block(body);
        each(i);
        fn.Emit($"store i64 {fn.Value($"add i64 {i}, 1")}, ptr {index}");
        fn.Branch(check);
        fn.Block(done);
    }

    private string PutItems(ListType type) => Helper($"value.put.items.{Lower.Mangle(type)}", "void", ["ptr"], () =>
        EachItemOf(type, item => fn.Emit($"call void {PutFrom(type.Element)}(ptr {item})")));

    private string TakeItems(ListType type) => Helper($"value.take.items.{Lower.Mangle(type)}", "void", ["ptr"], () =>
        EachItemOf(type, item => fn.Emit($"call void {TakeInto(type.Element)}(ptr {item})")));

    /// <summary>
    /// The entries of the map's block <c>%a0</c> left on the work list, each written by <see cref="PutEntry"/>. The last put on goes first,
    /// and the reader takes the entries in the order written.
    /// </summary>
    private string PutEntries(MapType type) => Helper($"value.put.entries.{Lower.Mangle(type)}", "void", ["ptr"], () =>
    {
        var next = fn.Label("slot.next");
        var done = fn.Label("slots.done");
        EachSlot("%a0", EntryType(type), next, done, slot => Later(slot, PutEntry(type)));
        fn.Block(done);
        fn.Return(null);
    });

    /// <summary>
    /// The entry in the map's slot <c>%a0</c> written: its key whole, with what it left on the work list, since the reader hashes the key
    /// before it takes the value, and its value, what that holds left on the list, so that a chain through the values of maps takes no
    /// stack at each of its maps.
    /// </summary>
    private string PutEntry(MapType type) => Helper($"value.put.entry.{Lower.Mangle(type)}", "void", ["ptr"], () =>
    {
        Whole(() => fn.Emit($"call void {PutFrom(type.Key)}(ptr {KeyAt(type, "%a0")})"));
        fn.Emit($"call void {PutFrom(type.Value)}(ptr {ValueAt(type, "%a0")})");
        fn.Return(null);
    });

    /// <summary>What <paramref name="walk"/> writes or reads, with what it left on the work list, a stack deeper for a chain through the keys of maps alone.</summary>
    private void Whole(Action walk)
    {
        var mark = fn.Value($"call i64 {RuntimeFunction("ValueMark")}()");
        walk();
        fn.Emit($"call void {RuntimeFunction("ValueDrain")}(i64 {mark})");
    }

    /// <summary>
    /// The block a map is read by while its entries come: the place of the map, the count of the entries that are left, and a key and a value.
    /// It is on the heap, since what the value holds is read from the work list after the call that reads the value ended.
    /// </summary>
    private string Taken(MapType type) => $"{{ ptr, i64, {Ir(type.Key)}, {Ir(type.Value)} }}";

    private string TakenAt(MapType type, int part) => fn.Value($"getelementptr {Taken(type)}, ptr %a0, i32 0, i32 {Number(part)}");

    /// <summary>The key and the value of the map's next entry read into the block <c>%a0</c> (<see cref="Taken"/>), the key whole; <see cref="SetTaken"/> waits under what the value left on the work list.</summary>
    private string TakeEntry(MapType type) => Helper($"value.take.entry.{Lower.Mangle(type)}", "void", ["ptr"], () =>
    {
        Whole(() => fn.Emit($"call void {TakeInto(type.Key)}(ptr {TakenAt(type, 2)})"));
        Later("%a0", SetTaken(type));
        fn.Emit($"call void {TakeInto(type.Value)}(ptr {TakenAt(type, 3)})");
        fn.Return(null);
    });

    /// <summary>The entry in the block <c>%a0</c>, whole now, set in its map as <c>map[key] = value</c> sets it, under the hash of this process, and the entry after it left on the work list, or the block freed.</summary>
    private string SetTaken(MapType type) => Helper($"value.set.entry.{Lower.Mangle(type)}", "void", ["ptr"], () =>
    {
        var map = fn.Value($"load ptr, ptr {TakenAt(type, 0)}");
        fn.Emit($"call void {SetEntry(type)}(ptr {map}, {Ir(type.Key)} {fn.Value($"load {Ir(type.Key)}, ptr {TakenAt(type, 2)}")}, {Ir(type.Value)} {fn.Value($"load {Ir(type.Value)}, ptr {TakenAt(type, 3)}")})");
        var left = fn.Value($"sub i64 {fn.Value($"load i64, ptr {TakenAt(type, 1)}")}, 1");
        var more = fn.Label("more");
        var all = fn.Label("all");
        fn.CondBranch(fn.Value($"icmp eq i64 {left}, 0"), all, more);
        fn.Block(more);
        fn.Emit($"store i64 {left}, ptr {TakenAt(type, 1)}");
        Later("%a0", TakeEntry(type));
        fn.Return(null);
        fn.Block(all);
        fn.Emit($"call void {StdFunction("Free")}(ptr %a0, i64 {IrSize(Taken(type))})");
        fn.Return(null);
    });

    /// <summary>D7: a block of the family <c>%a0</c> written as the number of the type it holds, its fields left on the work list.</summary>
    private string PutBlock(DataType family) => Helper($"value.put.block.{Lower.Mangle(family)}", "void", ["ptr"], () =>
    {
        PutNumber(BlockNumber("%a0", family), 32);
        ByNumber("%a0", family, held =>
        {
            if (Layout.Fields(held).Count > 0)
            {
                Later("%a0", Fields(held, "put", PutFrom));
            }

            fn.Return(null);
        });
    });

    /// <summary>D7, D8: a block of the family made for the type whose number was written, its fields read from the work list; of a type without fields, its one value.</summary>
    private string TakeBlock(DataType family) => Helper($"value.take.block.{Lower.Mangle(family)}", "ptr", [], () =>
    {
        var number = TakeNumber(32);
        var kinds = layout.Derived(family);
        var labels = kinds.Select(_ => fn.Label("kind")).ToList();
        var other = fn.Label("other");
        fn.Terminate($"switch i32 {number}, label %{other} [ {string.Join(" ", kinds.Select((k, i) => $"i32 {Number(layout.Number(k))}, label %{labels[i]}"))} ]");
        foreach (var (held, label) in kinds.Zip(labels))
        {
            fn.Block(label);
            if (Layout.Fields(held).Count == 0)
            {
                fn.Return($"ptr {Constant(new UnitConstant(), held, held.Symbol.Line)}");
                continue;
            }

            var ir = layout.Block(held);
            var block = Allocate(ir);
            fn.Emit($"store i64 1, ptr {block}");
            fn.Emit($"store i32 {number}, ptr {fn.Value($"getelementptr {ir}, ptr {block}, i32 0, i32 1")}");
            Later(block, Fields(held, "take", TakeInto));
            fn.Return($"ptr {block}");
        }

        fn.Block(other);
        fn.Unreachable();
    });

    /// <summary>The helper that writes or reads the fields of the block <c>%a0</c> that holds the type, in their order.</summary>
    private string Fields(DataType held, string what, Func<KurzType, string> each) => Helper($"value.{what}.fields.{Lower.Mangle(held)}", "void", ["ptr"], () =>
    {
        var types = Layout.Fields(held);
        for (var i = 0; i < types.Count; i++)
        {
            fn.Emit($"call void {each(types[i])}(ptr {FieldPointer(layout.Block(held), "%a0", i)})");
        }

        fn.Return(null);
    });
}
