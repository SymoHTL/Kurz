using Kurz.Compiler.Build;
using Kurz.Compiler.Semantics;
using TestDeclaration = Kurz.Compiler.Syntax.TestDeclaration;

namespace Kurz.Compiler.Emit;

public sealed partial class Emitter
{
    // ---- the generated inputs of a test with parameters (chapter 20, Y17) ----------------------------

    /// <summary>The state of the inputs, the block whose words <c>runtime.kz</c> names, in a program with such a test alone.</summary>
    private const string InputState = "@kz.inputs";

    /// <summary>How the text of a value names its type (<see cref="Drawn"/>).</summary>
    private enum Written
    {
        /// <summary>The place the value stands in has its type, a parameter, a field, an item: the literal alone.</summary>
        Plain,

        /// <summary>
        /// The value stands in a union, where a literal is an <c>int</c> or a <c>double</c>: a number of another type in its conversion, <c>byte(5)</c>,
        /// and a <c>decimal</c> as its own literal, <c>1.5m</c>, since a conversion takes the digits of a <c>double</c>.
        /// </summary>
        Case,
    }

    /// <summary>
    /// Y17: the function of the entry of a test's generated inputs, which the runtime runs as any test's: for each input it has to run
    /// (<c>InputNext</c>), the value of each parameter drawn, and the test's function <paramref name="f"/> called with them. The values are the
    /// function's own, which it lends the test as any call lends its arguments, and lets go of after it.
    /// </summary>
    private string Inputs(TestDeclaration t, FunctionSymbol f, string key, long own) => Helper(key, "void", [], () =>
    {
        fn.Counts = fuzz ? false : null; // Y26: an optimised build has the search's own loops in here
        fn.Emit($"call void {RuntimeFunction("InputsBegin")}(ptr {InputState}, i64 {Number(own)})");
        var next = fn.Label("input.next");
        var draw = fn.Label("input.draw");
        var done = fn.Label("input.done");
        fn.Branch(next);
        fn.Block(next);
        fn.CondBranch(fn.Value($"call i1 {RuntimeFunction("InputNext")}(ptr {InputState})"), draw, done);
        fn.Block(draw);
        var values = new List<(string Value, KurzType Type)>();
        foreach (var p in f.Parameters)
        {
            if (values.Count > 0)
            {
                Say(", ");
            }

            values.Add((Drawn(p.Type, Written.Plain), p.Type));
        }

        fn.Emit($"call void {RuntimeFunction("InputDrawn")}(ptr {InputState})");
        fn.Emit($"call void {Instance(f, NoMap)}({string.Join(", ", values.Select(v => $"{Ir(v.Type)} {v.Value}"))}){(fuzz ? " noinline" : string.Empty)}");
        foreach (var (value, type) in values.Where(v => Counted(v.Type)))
        {
            Release(value, type);
        }

        fn.Branch(next);
        fn.Block(done);
        fn.Return(null);
    });

    /// <summary>
    /// Y17: before the tests run, what <c>KURZ_INPUTS</c> asks of the inputs (the runtime's <c>InputsStart</c>): a search, whose file is opened for what
    /// it tells the runner and which ends the process, or the one input whose draws the file holds; with the variable not set, a program run by
    /// hand, nothing more.
    /// </summary>
    private void EmitInputs(int entries, string found, string named)
    {
        const string File = "@kz.inputs.file";
        module.Global($"{InputState} = internal global [304 x i8] zeroinitializer, align 8");
        module.Global($"{File} = internal global i32 -1");
        if (fuzz)
        {
            EmitFuzz();
        }

        var keep = Helper("inputs.keep", "void", ["ptr", "i64"], () =>
        {
            var file = fn.Value($"load i32, ptr {File}");
            ValuesFailBelow(SysCall("Seek", $"i32 {file}, i64 0"), "0", "InputsFailed"); // over the record before it
            ValuesFailBelow(SysCall("WriteFile", $"i32 {file}, ptr %a0, i64 %a1"), "%a1", "InputsFailed");
            fn.Return(null);
        });
        var (asked, value) = EmitVariable(TestRunner.InputsVariable, "inputs");
        var seed = RunSeed();
        var mode = fn.Value($"call i32 {RuntimeFunction("InputsStart")}(ptr {InputState}, i32 {asked}, %kz.str {value}, i64 {seed}, ptr {keep})");
        var searches = fn.Label("inputs.search");
        var reads = fn.Label("inputs.read");
        var done = fn.Label("inputs.done");
        fn.Terminate($"switch i32 {mode}, label %{done} [ i32 1, label %{searches} i32 2, label %{searches} i32 4, label %{searches} i32 3, label %{reads} ]");

        fn.Block(searches);
        var opened = AtPath(path => SysCall("OpenFile", $"ptr {path}, i1 true"));
        fn.Emit($"store i32 {fn.Value($"trunc i64 {opened} to i32")}, ptr {File}");
        if (fuzz)
        {
            SayCounters();
        }

        fn.Emit($"call void {RuntimeFunction("InputsRun")}(ptr {InputState}, ptr @kz.tests, i64 {Number(entries)}, i64 {seed}, i1 {(ordered ? "true" : "false")}, i32 {found}, %kz.str {named})");
        fn.Unreachable();

        fn.Block(reads);
        var bytes = fn.Alloca("ptr", "bytes");
        fn.Emit($"store ptr null, ptr {bytes}");
        AtPath(path => fn.Value($"call i64 {ReadAll()}(ptr {path}, ptr {bytes})"));
        var list = fn.Value($"load ptr, ptr {bytes}");
        var (items, count) = BytesOf(list);
        fn.Emit($"call void {RuntimeFunction("InputsGiven")}(ptr {InputState}, ptr {items}, i64 {count})");
        Release(list, new ListType(Types.Byte));
        fn.Branch(done);
        fn.Block(done);

        string AtPath(Func<string, string> call)
        {
            var copy = fn.Value($"call ptr {RuntimeFunction("CPath")}(%kz.str {value})");
            var result = call(fn.Value($"getelementptr i8, ptr {copy}, i64 {fn.Value($"call i64 {RuntimeFunction("InputsPath")}(ptr {InputState})")}"));
            FreePath(copy, value);
            ValuesFailBelow(result, "0", "InputsFailed");
            return result;
        }
    }

    /// <summary>The text of the input goes on with <paramref name="text"/>.</summary>
    private void Say(string text) => SayValue(StringValue(text));

    private void SayValue(string text) => fn.Emit($"call void {RuntimeFunction("InputText")}(ptr {InputState}, %kz.str {text})");

    /// <summary>
    /// A value of the type drawn, whose text goes to the input's as <paramref name="written"/> says: a number, a <c>char</c>, a <c>string</c> and a
    /// <c>duration</c> by the runtime's function of each, a <c>bool</c> by a draw in place, and every other type by a helper of its own, which a type that
    /// holds itself calls again.
    /// </summary>
    private string Drawn(KurzType type, Written written)
    {
        if (type is not PrimitiveType { Kind: var kind })
        {
            written = type is ListType ? written : Written.Plain; // the text of a list's items alone hangs on where the value stands
            var name = Helper($"input.{(written == Written.Case ? "case." : string.Empty)}{Lower.Mangle(type)}", Ir(type), [], () => fn.Return($"{Ir(type)} {DrawnParts(type, written)}"));
            return fn.Value($"call {Ir(type)} {name}()");
        }

        var converts = written == Written.Case && Types.IsNumber(type) && kind is not (Primitive.Int or Primitive.Double);
        if (converts && kind != Primitive.Decimal)
        {
            Say(Folders.Bare(type.Text) + "(");
        }

        var value = kind switch
        {
            Primitive.Bool => DrawnBool(),
            Primitive.Char => Runtime("i32", "InputChar"),
            Primitive.String => Runtime("%kz.str", "InputString"),
            Primitive.Duration => Runtime("i64", "InputDuration"),
            Primitive.Double => fn.Value($"bitcast i64 {Runtime("i64", "InputReal", ", i1 false")} to double"),
            Primitive.Float => fn.Value($"bitcast i32 {fn.Value($"trunc i64 {Runtime("i64", "InputReal", ", i1 true")} to i32")} to float"),
            Primitive.Decimal => DrawnDecimal(),
            _ => DrawnWhole(),
        };
        if (converts)
        {
            Say(kind == Primitive.Decimal ? "m" : ")");
        }

        return value;

        string Runtime(string result, string function, string arguments = "") => fn.Value($"call {result} {RuntimeFunction(function)}(ptr {InputState}{arguments})");

        string DrawnWhole()
        {
            var bits = Types.Width(type);
            var whole = Runtime("i64", "InputWhole", $", i32 {Number(bits)}, i1 {(Types.IsSigned(type) ? "true" : "false")}");
            return bits == 64 ? whole : fn.Value($"trunc i64 {whole} to i{Number(bits)}");
        }

        string DrawnBool()
        {
            var holds = fn.Value($"icmp ne i64 {Pick(2)}, 0");
            SayValue(fn.Value($"select i1 {holds}, %kz.str {StringValue("true")}, %kz.str {StringValue("false")}"));
            return holds;
        }

        string DrawnDecimal()
        {
            var low = fn.Alloca("i64", "low");
            var high = fn.Alloca("i64", "high");
            fn.Emit($"call void {RuntimeFunction("InputDecimal")}(ptr {InputState}, ptr {low}, ptr {high})");
            var part = fn.Value($"insertvalue %kz.dec undef, i64 {fn.Value($"load i64, ptr {low}")}, 0");
            return fn.Value($"insertvalue %kz.dec {part}, i64 {fn.Value($"load i64, ptr {high}")}, 1");
        }
    }

    /// <summary>One of <paramref name="count"/> answers, 0 the simplest.</summary>
    private string Pick(int count) => fn.Value($"call i64 {RuntimeFunction("InputPick")}(ptr {InputState}, i64 {Number(count)})");

    /// <summary>The body of the helper that draws a value of a type made of others, or of an enum (<see cref="Drawn"/>).</summary>
    private string DrawnParts(KurzType type, Written written)
    {
        var deeper = type is DataType or UnionType { Named: not null } && InputTypes.HoldsItself(type);
        if (deeper)
        {
            fn.Emit($"call void {RuntimeFunction("InputEnter")}(ptr {InputState})");
        }

        var value = type switch
        {
            EnumType e => OneOf(e, e.Symbol.Values, name =>
            {
                Say($"{Folders.Bare(e.Text)}.{name}");
                return IntegerText(Lower.EnumStored(e.Symbol, e.Symbol.IndexOf(name)), e);
            }),
            UnionType u => DrawnCase(u),
            ListType list => DrawnList(list, written),
            MapType map => DrawnMap(map),
            DataType data => DrawnData(data),
            _ => throw new InvalidOperationException($"{Types.A(type)} in a generated input, which the checker refuses (Y17)"),
        };
        if (deeper)
        {
            fn.Emit($"call void {RuntimeFunction("InputLeave")}(ptr {InputState})");
        }

        return value;
    }

    /// <summary>One of the answers drawn, the first the simplest, each made by <paramref name="make"/> on a path of its own.</summary>
    private string OneOf<T>(KurzType type, IReadOnlyList<T> answers, Func<T, string> make)
    {
        var slot = fn.Alloca(Ir(type), "answer");
        var labels = answers.Select(_ => fn.Label("answer")).ToList();
        var done = fn.Label("answered");
        fn.Terminate($"switch i64 {Pick(answers.Count)}, label %{labels[0]} [ {string.Join(" ", labels.Index().Skip(1).Select(l => $"i64 {Number(l.Index)}, label %{l.Item}"))} ]");
        foreach (var (label, answer) in labels.Zip(answers))
        {
            fn.Block(label);
            fn.Emit($"store {Ir(type)} {make(answer)}, ptr {slot}");
            fn.Branch(done);
        }

        fn.Block(done);
        return fn.Value($"load {Ir(type)}, ptr {slot}");
    }

    /// <summary>
    /// A union: one of its cases (<see cref="InputTypes.Cases"/>). Where the text of a case could stand for another
    /// (<see cref="InputTypes.IsAmbiguous"/>), the row names its type, by a call of a function that declares it.
    /// </summary>
    private string DrawnCase(UnionType union) => OneOf(union, InputTypes.Cases(union), c =>
    {
        if (c is NullType)
        {
            Say("null");
            return MakeUnion(union, c, "zeroinitializer");
        }

        var named = InputTypes.IsAmbiguous(union, c);
        if (named)
        {
            fn.Emit($"call void {RuntimeFunction("InputTyped")}(ptr {InputState}, %kz.str {NameValue(c.Text)})");
        }

        var value = Drawn(c, named ? Written.Plain : Written.Case);
        if (named)
        {
            fn.Emit($"call void {RuntimeFunction("InputTypedEnd")}(ptr {InputState})");
        }

        return MakeUnion(union, c, value);
    });

    /// <summary>A list, its items added one by one while a draw says so (<c>InputMore</c>), so that fewer draws are fewer items.</summary>
    private string DrawnList(ListType list, Written written)
    {
        Say("[");
        var made = Repeated(list, (slot, had) =>
        {
            SayValue(fn.Value($"select i1 {fn.Value($"icmp eq i64 {had}, 0")}, %kz.str {StringValue(string.Empty)}, %kz.str {StringValue(", ")}"));
            var item = Drawn(list.Element, written);
            var add = Helper($"add.{Lower.Mangle(list)}", "void", ["ptr", Ir(list.Element)], () => AddBody(list));
            fn.Emit($"call void {add}(ptr {slot}, {Ir(list.Element)} {item})");
        }).Value;
        Say("]");
        return made;
    }

    /// <summary>A map, its entries set one by one, as a list's items are added; its text is a call of a function that makes it, since no literal is a map's.</summary>
    private string DrawnMap(MapType map)
    {
        var text = NameValue(map.Text);
        var (made, count) = Repeated(map, (slot, had) =>
        {
            fn.Emit($"call void {RuntimeFunction("InputEntry")}(ptr {InputState}, %kz.str {text}, i64 {had})");
            var key = Drawn(map.Key, Written.Plain);
            Say("] = ");
            var value = Drawn(map.Value, Written.Plain);
            fn.Emit($"call void {SetEntry(map)}(ptr {slot}, {Ir(map.Key)} {key}, {Ir(map.Value)} {value})");
        });
        fn.Emit($"call void {RuntimeFunction("InputEntries")}(ptr {InputState}, %kz.str {text}, i64 {count})");
        return made;
    }

    /// <summary>A collection that starts with nothing in its slot, given <paramref name="each"/> with the count it holds while a draw says one more; the collection and its count.</summary>
    private (string Value, string Count) Repeated(KurzType type, Action<string, string> each)
    {
        var slot = fn.Alloca("ptr", "made");
        var counted = fn.Alloca("i64", "had");
        fn.Emit($"store ptr null, ptr {slot}");
        fn.Emit($"store i64 0, ptr {counted}");
        var next = fn.Label("next");
        var more = fn.Label("more");
        var done = fn.Label("done");
        fn.Branch(next);
        fn.Block(next);
        var had = fn.Value($"load i64, ptr {counted}");
        fn.CondBranch(fn.Value($"call i1 {RuntimeFunction("InputMore")}(ptr {InputState}, i64 {had})"), more, done);
        fn.Block(more);
        each(slot, had);
        fn.Emit($"store i64 {fn.Value($"add i64 {had}, 1")}, ptr {counted}");
        fn.Branch(next);
        fn.Block(done);
        return (fn.Value($"load {Ir(type)}, ptr {slot}"), had);
    }

    /// <summary>A value of a <c>data</c> type, made as its construction makes it (<see cref="EmitConstruction"/>), the fields of its body by their initializers (D16).</summary>
    private string DrawnData(DataType data)
    {
        Say(Folders.Bare(data.Text) + (data.Symbol.HasFields ? "(" : string.Empty));
        var values = Layout.Fields(data).Select(Zero).ToList();
        foreach (var (at, (slot, type)) in InputTypes.Given(data).Index())
        {
            if (at > 0)
            {
                Say(", ");
            }

            values[slot] = Drawn(type, Written.Plain);
        }

        if (data.Symbol.HasFields)
        {
            Say(")");
        }

        return BodyFields(data, Make(data, values), release: false);
    }
}
