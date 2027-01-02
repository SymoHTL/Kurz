using System.Globalization;
using System.Reflection;
using System.Runtime.Intrinsics;
using Kurz.Compiler.Semantics;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// R18's vector types as values among others (issue K1326): the lanes of a <c>Vector64&lt;T&gt;</c> and its way to and from the halves of a
/// <c>Vector128&lt;T&gt;</c>; a vector of each width in every place a value stands in, at the alignment its block, its room and its variable
/// give it; the signature of each function in the table being .NET's.
/// </summary>
public sealed partial class IntrinsicTests
{
    [Fact]
    public void A_vector_of_64_bits_holds_the_lanes_dotnets_holds_and_is_a_half_of_one_of_128()
    {
        const string text = """
            string Lanes(Vector64<byte> v) {
                mut s = ""
                for i in 0..<8 {
                    s = "{s} {v.GetElement(i)}"
                }

                return s
            }

            print(Lanes(Vector64.Create(byte(1), byte(2), byte(3), byte(4), byte(5), byte(6), byte(7), byte(250))))
            print(Lanes(Vector64.Create(short(-2)).AsByte()))
            print(Lanes(Vector64.Create(1, -2).AsByte()))
            print(Lanes(Vector64.Create(0x0102030405060708L).AsByte()))
            print(Lanes(Vector64.Create(2.5).AsByte()))
            print(Vector64.Create(float(1.5), float(2.5)).GetElement(1))
            whole = Vector128.Create(Vector64.Create(1, 2), Vector64.Create(3, 4))
            print("{whole.GetElement(0)} {whole.GetElement(1)} {whole.GetElement(2)} {whole.GetElement(3)}")
            print("{whole.GetLower().GetElement(1)} {whole.GetUpper().GetElement(1)}")
            wide = Vector64.Create(-1L).ToVector128()
            print("{wide.GetElement(0)} {wide.GetElement(1)}")

            """;
        static string Bytes(Vector64<byte> v) => string.Concat(Enumerable.Range(0, 8).Select(i => " " + v.GetElement(i).ToString(CultureInfo.InvariantCulture)));
        string[] expected =
        [
            Bytes(Vector64.Create(1, 2, 3, 4, 5, 6, 7, 250)),
            Bytes(Vector64.Create((short)-2).AsByte()),
            Bytes(Vector64.Create(1, -2).AsByte()),
            Bytes(Vector64.Create(0x0102030405060708L).AsByte()),
            Bytes(Vector64.Create(2.5).AsByte()),
            "2.5",
            "1 2 3 4",
            "2 4",
            "-1 0", // the half above the vector's own is 0, as .NET's `ToVector128` gives it
        ];
        Ran(BuildAndRun(text, toolchain.Runtime, "vector-64"), 0, expected, "");
        Ran(BuildAndRun("v = Vector64.Create(1, 2)\nmut i = 1\nprint(v.GetElement(i))\ni = 2\nprint(v.GetElement(i))\n", toolchain.Runtime, "vector-64-lane"), 1, ["2"], "error: index-out-of-range at program.kz:5\n");
    }

    /// <summary>
    /// A program that puts a vector of <c>int</c> lanes, <paramref name="last"/> the place of its last one, into a list that grows, is shared and
    /// changed, a map, a field after a byte, a class, a union, a value that may be <c>null</c>, a copy of a generic function, a lambda, a statement
    /// of a <c>parallel</c> block, an <c>attempt</c>, and an actor's state, message and result.
    /// </summary>
    private static string Places(string vector, int last) => $$"""
        data Row(byte Id, {{vector}}<int> Lanes)

        class Holder(int id) {
            mut {{vector}}<int> lanes = {{vector}}.Create(id)

            pub void Set(int n) {
                lanes = {{vector}}.Create(n)
            }

            pub int Last() => lanes.GetElement({{last}})
        }

        actor Desk({{vector}}<int> first) {
            mut {{vector}}<int> kept = {{vector}}.Create(0)

            pub int Take({{vector}}<int> given, List<Row> more) {
                kept = given
                return first.GetElement({{last}}) + more[more.Count - 1].Lanes.GetElement({{last}})
            }

            pub {{vector}}<int> Kept() => kept
        }

        int | {{vector}}<int> Either(int n) => match n {
            0 => 1
            else => {{vector}}.Create(n)
        }

        {{vector}}<int>? Maybe(int n) => n > 0 ? {{vector}}.Create(n) : null

        T Same<T>(T x) => x

        mut xs = List<{{vector}}<int>>()
        for i in 0..<100 {
            xs.Add({{vector}}.Create(i))
        }

        mut int sum = 0
        for x in xs {
            sum = sum + x.GetElement(0) + x.GetElement({{last}})
        }

        ys = xs
        xs[7] = {{vector}}.Create(1000)
        xs.Insert(1, {{vector}}.Create(55))
        print("{sum} {ys[7].GetElement({{last}})} {xs[8].GetElement({{last}})} {xs[1].GetElement({{last}})} {xs[100].GetElement(0)}")

        mut m = Map<int, {{vector}}<int>>()
        for i in 0..<50 {
            m[i] = {{vector}}.Create(i * 3)
        }

        found = m[49]
        if found != null {
            print(found.GetElement({{last}}))
        }

        rows = [Row(byte(1), {{vector}}.Create(4)), Row(byte(2), {{vector}}.Create(5))]
        print("{rows[1].Id} {rows[1].Lanes.GetElement({{last}})} {rows[0].Lanes.GetElement({{last}})}")
        h = Holder(6)
        print(h.Last())
        h.Set(7)
        print(h.Last())
        for n in 0..<2 {
            match Either(n * 8) {
                int one => print("one {one}")
                {{vector}}<int> v => print("lanes {v.GetElement({{last}})}")
            }
        }

        maybe = Maybe(9)
        if maybe != null {
            print(maybe.GetElement({{last}}))
        }

        print(Maybe(0) == null)
        ten = {{vector}}.Create(10)
        print(Same(ten).GetElement({{last}}))
        held = {{vector}}.Create(11)
        () => int read = () => held.GetElement({{last}})
        print(read())
        parallel {
            left = held.GetElement({{last}})
            right = {{vector}}.Create(12)
        }

        print(left + right.GetElement({{last}}))
        tried = attempt {
            {{vector}}.Create(13)
        } else {
            Crashed c => {{vector}}.Create(0)
        }

        print(tried.GetElement({{last}}))
        desk = spawn Desk({{vector}}.Create(14))
        print(desk.Take(held, rows))
        print(desk.Kept().GetElement({{last}}))

        """;

    [Theory]
    [InlineData("Vector64", 1)]
    [InlineData("Vector128", 3)]
    [InlineData("Vector256", 7)]
    public void On_an_arm_as_on_x86_64_a_vector_stands_in_every_place_a_value_does(string vector, int last)
    {
        // each read and write of a vector of 128 bits is one of LLVM's at its size, which x86-64 faults on where the block, the room of the union or
        // the variable stands at another address
        var text = Places(vector, last);
        string[] expected = ["9900 7 1000 55 99", "147", "2 5 4", "6", "7", "one 1", "lanes 8", "9", "true", "10", "11", "23", "13", "19", "11"];
        Ran(BuildAndRun(text, toolchain.Runtime, $"vector-places-{last}"), 0, expected, "");
        Ran(BuildAndRun(text, ListTests.Fenced, $"vector-places-fenced-{last}"), 0, expected, "");
        var release = Kurz.Compiler.Build.Builder.Compile(Kurz.Compiler.Text.SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild: false);
        Assert.True(release.Program is not null, string.Join("; ", release.Diagnostics.Sorted));
        Ran(Toolchain.Run(toolchain.Build(release.Program, $"vector-places-release-{last}")), 0, expected, "");
    }

    [Fact]
    public void A_vector_takes_its_bytes_and_the_room_of_a_union_that_holds_one_is_of_vectors()
    {
        // a block is aligned to 16 bytes, so a vector of 256 bits is two halves of 128
        const string sizes = "raw {\n    print(\"{SizeOf<Vector64<byte>>()} {SizeOf<Vector128<byte>>()} {SizeOf<Vector256<byte>>()}\")\n}\n";
        Ran(BuildAndRun(sizes, toolchain.Runtime, "vector-sizes", "raw"), 0, ["8 16 32"], "");
        const string rows = """
            data Row(byte Id, Vector128<int> Lanes)

            data Wide(byte Id, Vector256<int> Lanes)

            data Narrow(byte Id, Vector64<int> Lanes)

            rows = [Row(byte(1), Vector128.Create(1))]
            wides = [Wide(byte(1), Vector256.Create(1))]
            narrows = [Narrow(byte(1), Vector64.Create(1))]
            print(rows[0].Lanes.GetElement(0) + wides[0].Lanes.GetElement(0) + narrows[0].Lanes.GetElement(0))

            """;
        var laid = Ir(rows);
        Assert.Contains("%\"d.Row\" = type { i8, <4 x i32> }", laid, StringComparison.Ordinal);
        Assert.Contains("%\"d.Wide\" = type { i8, [2 x <4 x i32>] }", laid, StringComparison.Ordinal);
        Assert.Contains("%\"d.Narrow\" = type { i8, <2 x i32> }", laid, StringComparison.Ordinal);

        // LLVM's reader gives an `alloca` of an `i128` alone 8 bytes of alignment, and one of a vector its size
        Assert.Contains("alloca { i8, [1 x <2 x i64>] }", Ir("Vector128<int>? v = Vector128.Create(1)\nprint(v == null)\n"), StringComparison.Ordinal);
        Assert.Contains("alloca { i8, [2 x <2 x i64>] }", Ir("Vector256<int>? v = Vector256.Create(1)\nprint(v == null)\n"), StringComparison.Ordinal);
        Assert.Contains("alloca { i8, [2 x <2 x i64>] }", Ir("data Row(byte Id, Vector128<int> Lanes)\n\nRow? v = Row(byte(1), Vector128.Create(1))\nprint(v == null)\n"), StringComparison.Ordinal);
        Assert.Contains("alloca { i8, [1 x i64] }", Ir("Vector64<int>? v = Vector64.Create(1)\nprint(v == null)\n"), StringComparison.Ordinal);
        Assert.Contains("alloca { i8, [1 x i128] }", Ir("longduration? v = longduration(1s)\nprint(v == null)\n"), StringComparison.Ordinal);
    }

    [Fact]
    public void Each_function_of_the_table_has_the_parameters_and_the_result_dotnets_has()
    {
        // `X86.Sha` alone is no class of .NET's; a few functions stand in .NET in a class inside the one the table names, `Arm64` or `X64`
        var assembly = typeof(Vector128).Assembly;
        Type Dotnet(KurzType type) => type switch
        {
            VectorType v => assembly.GetType($"System.Runtime.Intrinsics.Vector{v.Bits.ToString(CultureInfo.InvariantCulture)}`1")!.MakeGenericType(Dotnet(v.Lane)),
            PointerType p => Dotnet(p.Pointee).MakePointerType(),
            PrimitiveType { Kind: Primitive.Byte } => typeof(byte),
            PrimitiveType { Kind: Primitive.SByte } => typeof(sbyte),
            PrimitiveType { Kind: Primitive.Short } => typeof(short),
            PrimitiveType { Kind: Primitive.UShort } => typeof(ushort),
            PrimitiveType { Kind: Primitive.Int } => typeof(int),
            PrimitiveType { Kind: Primitive.UInt } => typeof(uint),
            PrimitiveType { Kind: Primitive.Long } => typeof(long),
            PrimitiveType { Kind: Primitive.ULong } => typeof(ulong),
            PrimitiveType { Kind: Primitive.Float } => typeof(float),
            PrimitiveType { Kind: Primitive.Double } => typeof(double),
            VoidType => typeof(void),
            _ => throw new InvalidOperationException($"{type} is no type of an intrinsic"),
        };

        var read = 0;
        foreach (var intrinsic in Intrinsics.Functions.Values.SelectMany(f => f).Where(f => f.Class is not null && f.Owner != "X86.Sha"))
        {
            var type = assembly.GetType($"System.Runtime.Intrinsics.{intrinsic.Owner}")!;
            var parameters = intrinsic.Parameters.Select(p => (Dotnet(p.Type), p.Name)).ToList();
            var methods = new[] { type, type.GetNestedType("Arm64"), type.GetNestedType("X64") }.Where(t => t is not null)
                .SelectMany(t => t!.GetMethods(BindingFlags.Public | BindingFlags.Static)).Where(m => m.Name == intrinsic.Name).ToList();
            Assert.True(methods.Any(m => m.ReturnType == Dotnet(intrinsic.Result) && m.GetParameters().Select(p => (p.ParameterType, p.Name!)).SequenceEqual(parameters)), $"{intrinsic.Form} is not .NET's");
            read++;
        }

        Assert.True(read > 200, $"{read} functions were compared");
    }
}
