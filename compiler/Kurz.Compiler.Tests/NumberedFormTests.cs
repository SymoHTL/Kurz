using Kurz.Compiler.Build;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// H15: <c>Binary.Write</c> and <c>Binary.Read</c>: that no bytes give a wrong value, a crash or a block that is not given back, which types have no
/// numbered form, and that the part of <c>std/</c> which reads a program's types takes none of its names. The bytes themselves are the corpus cases'.
/// </summary>
public sealed class NumberedFormTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    /// <summary>The errors of a program as <c>line id: text</c>, one below the other, empty for a clean one.</summary>
    private static string Said(string program)
    {
        var diagnostics = new DiagnosticBag();
        var tree = Parser.Parse(SourceText.FromString("test.kz", program), diagnostics);
        if (!diagnostics.HasErrors)
        {
            Checker.Check(tree, diagnostics, ["native"], CorpusTests.StdChecker.Value);
        }

        return string.Join('\n', diagnostics.Sorted.Select(d => $"{d.Line} {(d.IsError ? d.Id : string.Empty)}: {d.Message}"));
    }

    private (int Code, string Output, string Error) Run(string text, string name, CheckedRuntime runtime)
    {
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var (code, output, error) = Toolchain.Run(toolchain.Build(compilation.Program, name));
        return (code, string.Join('|', output), error);
    }

    /// <summary>
    /// Each byte of a value's bytes holds other values one after another, each of them goes, and the bytes end at each place. A read gives a value, which
    /// writes and reads again as itself, or says what is wrong at a place that the bytes have, and it does both, so that neither answer is the only one.
    /// Under the fenced allocator, where a byte read behind a block or after its end stops the program.
    /// </summary>
    [Fact]
    public void Whatever_bytes_stand_there_a_read_gives_a_whole_value_or_says_what_is_wrong_and_where()
    {
        const string Text = """
            enum Plan { Free = 1, Pro = 2 }
            flags Marks { New, Sold }
            data Card([DataId(Number: 1)] string Owner, [DataId(Number: 2)] char? Mark)
            data Invoice([DataId(Number: 1)] timestamp Due)
            union Payment([DataId(Number: 1)] Card, [DataId(Number: 2)] Invoice)
            data Line([DataId(Number: 1)] string Name, [DataId(Number: 2)] decimal Price = 1.5m, [DataId(Number: 20)] bool Taxed = true)
            data Order([DataId(Number: 1)] long Id, [DataId(Number: 2)] Plan Plan, [DataId(Number: 3)] List<Line> Lines, [DataId(Number: 4)] Payment? Paid, [DataId(Number: 5)] Marks Marks)
            data Tree([DataId(Number: 1)] string Name, [DataId(Number: 2)] List<Tree> Under, [DataId(Number: 3)] Map<string, int> Counts)
            data Runs([DataId(Number: 1)] Bytes Small, [DataId(Number: 2)] List<short> Short, [DataId(Number: 3)] List<ushort> UShort, [DataId(Number: 4)] List<int> Int, [DataId(Number: 5)] List<uint> UInt, [DataId(Number: 6)] List<long> Long, [DataId(Number: 7)] List<ulong> ULong, [DataId(Number: 8)] List<float> Float, [DataId(Number: 9)] List<double> Double, [DataId(Number: 10)] List<bool> Flags, [DataId(Number: 11)] List<char> Letters)

            data Id([DataValue] string Text)

            void Try<T>(string name, T value) {
                good = Binary.Write(value)
                mut values = 0
                mut alike = 0
                mut wrong = 0
                mut inside = 0
                mut tried = List<Bytes>()
                for at in 0..<good.Count {
                    for other in [0, 1, 2, 6, 7, 9, 127, 128, 255] {
                        mut changed = good
                        changed[at] = byte(other)
                        tried.Add(changed)
                    }

                    mut less = good
                    less.RemoveAt(at)
                    tried.Add(less)
                    mut more = good
                    more.Insert(at, 255)
                    tried.Add(more)
                    tried.Add(good[0..<at])
                }

                for bytes in tried {
                    match Binary.Read<T>(bytes) {
                        T read => {
                            values = values + 1
                            alike = alike + (Same<T>(Binary.Write(read)) ? 1 : 0)
                        }
                        BinaryError e => {
                            wrong = wrong + 1
                            inside = inside + (e.At >= 0 && e.At <= bytes.Count && e.Path.StartsWith("$") ? 1 : 0)
                        }
                        Invalid => wrong = wrong + 1
                    }
                }

                print("{name}: {values > 0} {values == alike} {wrong > 0} {wrong == inside} {Same<T>(good)}")
            }

            bool Same<T>(Bytes written) {
                match Binary.Read<T>(written) {
                    T read => return Binary.Write(read) == written
                    BinaryError => return false
                    Invalid => return false
                }
            }

            Payment card = Card("ann", 'é')
            Payment invoice = Invoice(timestamp.FromUnixSeconds(1))
            Try("order", Order(300, Plan.Pro, [Line("tea", 2.25m), Line("cup", 3m, false)], card, Marks.New | Marks.Sold))
            List<Order> orders = [Order(-1, Plan.Free, [], invoice, Marks.New), Order(7, Plan.Free, [Line("x")], null, Marks.Sold)]
            Try("orders", orders)
            mut counts = Map<string, int>()
            counts["a"] = 1
            leaf = Tree("leaf", [], counts)
            Try("tree", Tree("root", [leaf, Tree("twig", [leaf], Map<string, int>())], Map<string, int>()))
            mut named = Map<int, List<string?>>()
            named[5] = ["a", null]
            Try("map", named)
            mut small = Bytes()
            small.Add(7)
            runs = Runs(small, [short(-2), short(3)], [ushort(65535)], [-5, 6], [4000000000u], [-7L], [18446744073709551615UL, 1UL], [1.5f, -2f], [0.25, 1e300], [true, false], ['é', 'z'])
            Try("runs", runs)
            Try("ids", [Id("ann"), Id("bo")])
            match Binary.Read<Runs>(Binary.Write(runs)) {
                Runs read => print("{read == runs} {read.Int} {read.ULong} {read.Double} {read.Small.Count}")
                BinaryError e => print(e.Text())
                Invalid => print("invalid")
            }
            """;
        foreach (var (name, runtime) in new[] { ("plain", toolchain.Runtime), ("fenced", ListTests.Fenced) })
        {
            Assert.Equal((0, "order: true true true true true|orders: true true true true true|tree: true true true true true|map: true true true true true|runs: true true true true true|ids: true true true true true|true [-5, 6] [18446744073709551615, 1] [0.25, 1E+300] 1", ""), Run(Text, "numbered-form-" + name, runtime));
        }
    }

    /// <summary>A write of a value more than 128 levels deep raises <c>thrown</c>, before the depth of the program's stack ends it; 128 levels are the corpus case's.</summary>
    [Theory]
    [InlineData("List<Nested>", "inside.Add(nested)")]
    [InlineData("Map<int, Nested>", "inside[i] = nested")]
    public void A_write_of_a_value_more_than_128_levels_deep_is_thrown(string type, string put)
    {
        // a list, then 64 `data` values and 64 of the type inside one another, whose last is empty and the 129th level
        var text = $$"""
            data Nested([DataId(Number: 1)] {{type}} Inside)
            mut nested = Nested({{type}}())
            for i in 0..<63 {
                mut inside = {{type}}()
                {{put}}
                nested = Nested(inside)
            }
            print("made")
            print(Binary.Write([nested]).Count)
            """;
        var (code, output, error) = Run(text, "numbered-form-deep", toolchain.Runtime);
        Assert.Equal((1, "made"), (code, output));
        var lines = error.Split('\n');
        Assert.StartsWith("error: thrown at std/std.kz:", lines[0], StringComparison.Ordinal);
        Assert.Equal("Binary.Write takes values at most 128 levels inside one another", lines[1]);
    }

    /// <summary>A program that writes a <c>House</c> at line 5, after what line 1 declares of a <c>Door</c>.</summary>
    private static string House(string door, string type = "Door") => $"{door}\ndata House([DataId(Number: 1)] {type} Front)\nhouses = List<House>()\nif houses.Count > 0 {{\n    print(Binary.Write(houses[0]).Count)\n}}\n";

    [Theory]
    [InlineData("data Door([DataId(Number: 1)] int Width)", "Door", "")]
    [InlineData("data Door([DataId(Number: 1)] int Width, int Height)", "Door", "5 const-assert-failed: `Binary.Write<House>`: each field of `Door` needs a number that the bytes name it by, `[DataId(Number: 1)]` before it (H15)")]
    [InlineData("data Door([DataId(\"width\")] int Width)", "Door?", "5 const-assert-failed: `Binary.Write<House>`: each field of `Door` needs a number")]
    [InlineData("data Door([DataValue] int Width)", "Door", "")]
    [InlineData("data Door([DataValue] int Width, [DataId(Number: 1)] int Height)", "Door", "5 const-assert-failed: `Binary.Write<House>`: `Door` has another field beside the one with `[DataValue]`, and a type stands for its one field (D27)")]
    [InlineData("data Door([DataValue] int Width, [DataValue] int Height)", "Door", "5 const-assert-failed: `Binary.Write<House>`: `Door` has another field beside the one with `[DataValue]`")]
    [InlineData("data Door([DataValue] int? Width)", "List<Door>", "5 const-assert-failed: `Binary.Write<House>`: the field of `Door` with `[DataValue]` has the type `int?`, whose `null` would be no other than that of a `Door?`: write the field without the `?` (D27)")]
    [InlineData("union Door(int, string)", "Door", "5 const-assert-failed: `Binary.Write<House>`: each case of `Door` needs a number")]
    [InlineData("data Door", "int | string", "5 const-assert-failed: `Binary.Write<House>`: each case of `int | string` needs a number")]
    [InlineData("enum Door { Open, Shut }", "Door", "5 enum-number: `Binary.Write<House>`: `Door` numbers none of its values")]
    [InlineData("class Door(int Width)", "Door", "5 no-bytes: `Binary.Write<House>`: `House.Front` holds a `Door`, so that `House` has no numbered form (H15)")]
    [InlineData("class Door {\n    pub mut int Opened = 0\n}", "Door", "7 no-bytes: `Binary.Write<House>`: `House.Front` holds an instance of `Door`")]
    [InlineData("class Door(int Width)", "weak Door?", "5 no-bytes: `Binary.Write<House>`: `House.Front` holds ")]
    [InlineData("actor Door {\n    pub int Width() => 1\n}", "Door", "7 no-bytes: `Binary.Write<House>`: `House.Front` holds a `Door`, whose actor lives in this process")]
    [InlineData("interface Door {\n    int Width()\n}", "Door", "7 no-bytes: `Binary.Write<House>`: `House.Front` holds a value of the interface `Door`")]
    [InlineData("data Door", "() => int", "5 no-bytes: `Binary.Write<House>`: `House.Front` holds a function value, `() => int`, whose code lives in this process")]
    [InlineData("data Door", "byte*", "5 no-bytes: `Binary.Write<House>`: `House.Front` holds a `byte*`, whose memory is this process's")]
    [InlineData("data Door", "File", "5 no-bytes: `Binary.Write<House>`: `House.Front` holds a `File`, which the system gave this process")]
    [InlineData("data Door", "TextBuilder", "5 no-bytes: `Binary.Write<House>`: `House.Front` holds a `TextBuilder`")]
    [InlineData("data Door", "Vector128<int>", "5 no-bytes: `Binary.Write<House>`: `House.Front` holds a `Vector128<int>`")]
    [InlineData("data Door", "List<instant>", "5 no-bytes: `Binary.Write<House>`: `House.Front` holds an `instant`, which means nothing in another process")]
    [InlineData("data Door", "Secret<int>", "5 no-bytes: `Binary.Write<House>`: `House.Front` holds a `Secret<int>`, which the bytes would show")]
    [InlineData("data Door([DataId(Number: 1)] int Width) { int twice = 2 }", "Door", "5 no-bytes: `Binary.Write<House>`: `House.Front.twice` holds an `int` of the type's body, which a read could not give back (D16)")]
    [InlineData("data Door([DataId(Number: 1)] int Width) { pub int Twice = Width * 2 }", "List<Door>", "5 no-bytes: `Binary.Write<House>`: `House.Front.Twice` holds an `int` of the type's body")]
    [InlineData("data Door([DataId(Number: 1)] int Width)\ndata Gate : Door", "Door", "6 const-assert-failed: `Binary.Write<House>`: `Gate` derives from `Door`, and the bytes would hold the fields of `Door` alone")]
    [InlineData("data Door([DataId(Number: 1)] int Width)\ndata Gate<T>([DataId(Number: 2)] T Held) : Door", "List<Door>", "6 const-assert-failed: `Binary.Write<House>`: `Gate` derives from `Door`, and the bytes would hold the fields of `Door` alone")]
    public void A_type_without_a_numbered_form_is_said_at_the_call_once(string door, string type, string expected)
    {
        var said = Said(House(door, type));
        Assert.Equal(expected, said[..Math.Min(expected.Length, said.Length)]);
        Assert.Equal(expected.Length == 0, said.Length == 0);
        Assert.DoesNotContain('\n', said);
    }

    /// <summary>A read is refused as a write is, a value that is itself of such a type names no field, and a call in a generic function stands at the call of that one.</summary>
    [Theory]
    [InlineData("read = Binary.Read<List<instant>>(Bytes()) else { else => [] }\nprint(read.Count)", "1 no-bytes: `Binary.Read<List<instant>>`: a part of the value is an `instant`, which means nothing in another process, so that `List<instant>` has no numbered form (H15)")]
    [InlineData("print(Binary.Write(instant.Now).Count)", "1 no-bytes: `Binary.Write<instant>`: the value is an `instant`")]
    [InlineData("Bytes Saved<T>(T value) => Binary.Write(value)\nprint(Saved(1).Count)\nprint(Saved(instant.Now).Count)", "3 no-bytes: `Saved<instant>`: the value is an `instant`")]
    [InlineData("Bytes Saved<T>(T value) => Binary.Write(value)\nprint(Saved(1).Count)", "")]
    public void A_read_and_a_generic_function_are_told_as_a_write_is(string program, string expected)
    {
        var said = Said(program + "\n");
        Assert.Equal(expected, said[..Math.Min(expected.Length, said.Length)]);
        Assert.Equal(expected.Length == 0, said.Length == 0);
        Assert.DoesNotContain('\n', said);
    }

    /// <summary>W1, V9: the five types are names every file sees, and no other name of the part of <c>std/</c> is one.</summary>
    [Theory]
    [InlineData("data Binary(int X)\nprint(Binary(1))", "1 redeclared: `Binary` is a class of `std/` every file sees, declared before the file's own types (W1, V9)")]
    [InlineData("class BinaryKind\nprint(1)", "1 redeclared: `BinaryKind` is an enum of `std/` every file sees, declared before the file's own types (W1, V9)")]
    [InlineData("int BinaryError() => 1\nprint(BinaryError())", "1 redeclared: `BinaryError` is a data type of `std/` every file sees, declared before the file's own types (W1, V9)")]
    [InlineData("static mut int Binary = 1\nprint(1)", "1 redeclared")]
    [InlineData("extern \"C\" {\n    int BinaryKind(int n)\n}\nprint(1)", "2 redeclared")]
    [InlineData("Binary = 3\nprint(Binary)", "1 redeclared")]
    [InlineData("int Twice(int Binary) => 2 * Binary\nprint(Twice(1))", "1 redeclared")]
    [InlineData("data Held(int Binary)\nprint(Held(1).Binary)", "")]
    [InlineData("class BinaryReader(int At)\nenum Width { One }\nprint(\"{BinaryReader(1).At} {Width.One} {Binary.Write(1).Count}\")", "")]
    [InlineData("string PutValue<T>(T value) => \"own\"\nprint(\"{PutValue(1)} {Binary.Write(1).Count}\")", "")]
    [InlineData("print(PutValue(1))\nprint(Binary.Write(1).Count)", "1 unknown-name")]
    [InlineData("print(Binary.Word(1))", "1 unknown-name")]
    [InlineData("for i in 0..Binary.Write(1).Count {\n    print(i)\n}", "")]
    [InlineData("for i in 0..<Binary.Write(1).Count {\n    print(i)\n}", "")]
    [InlineData("print(\"abcdefgh\".Bytes[..Binary.Write(1).Count].Count)", "")]
    [InlineData("data Id([DataValue] string Text)\nprint(Id(\"a\").Text)", "")]
    [InlineData("data DataIdAttribute(int Number) : Attribute\nprint(1)", "1 redeclared")]
    [InlineData("data DataValueAttribute : Attribute\nprint(1)", "1 redeclared")]
    public void The_types_of_the_form_are_names_every_file_sees_and_the_others_are_none(string program, string expected)
    {
        var said = Said(program + "\n");
        Assert.Equal(expected, said[..Math.Min(expected.Length, said.Length)]);
        Assert.Equal(expected.Length == 0, said.Length == 0);
    }
}
