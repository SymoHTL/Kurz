using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Semantics;
using Xunit;
using Arm = System.Runtime.Intrinsics.Arm;

namespace Kurz.Compiler.Tests;

/// <summary>
/// R18 on 64-bit Arm (section 13): the CPU's word, which the system tells, by <c>getauxval</c> on Linux and by <c>IsProcessorFeaturePresent</c>
/// on Windows; the setting that turns a set off; and every function of the classes under <c>Arm</c>, held to its instruction in the IR on each
/// machine and to what .NET's gives where the tests run on a 64-bit Arm CPU, as the job <c>compiler-arm</c> does: on another machine their
/// programs are compiled and not run.
/// </summary>
public sealed partial class IntrinsicTests
{
    private static bool OnArm => RuntimeInformation.ProcessArchitecture == Architecture.Arm64;

    private static EmittedProgram ForArm(string text, Target target, params string[] grants)
    {
        var compilation = Compile(text, Builder.CheckRuntime(target, Arch.Arm64), Cpu.ArmBaseline, grants);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        return compilation.Program;
    }

    private static Target Here => OperatingSystem.IsWindows() ? Target.Windows : Target.Linux;

    [Fact]
    public void On_an_arm_machine_the_system_tells_the_cpus_word_and_a_test_reads_the_bits_of_its_class()
    {
        const string text = "if Arm.Aes.IsSupported {\n    print(1)\n}\n\nprint(Arm.Sha256.IsSupported)\nprint(Arm.Sve2.IsSupported)\n";
        var linux = Functions(ForArm(text, Target.Linux).Ir)["kz.cpu.read"].Body;
        Assert.Matches(@"(?s)@getauxval\(i64 16\).* 4294967295\b.*@getauxval\(i64 26\).*, 32\b.*store i64 %[\w.]+, ptr @kz\.cpu\b", linux); // AT_HWCAP below AT_HWCAP2
        var windows = Functions(ForArm(text, Target.Windows).Ir)["kz.cpu.read"].Body;

        // winnt.h's features with the bits of Linux's words they stand for: AES, the polynomial product, SHA-1 and SHA-256; CRC-32; the dot product and
        // the rounding products; SVE; SVE2
        foreach (var (feature, bits) in new[] { (30, 0x78L), (31, 0x80L), (43, 0x10_1000L), (46, 0x40_0000L), (47, 0x2_0000_0000L) })
        {
            Assert.Matches($@"(?s)@IsProcessorFeaturePresent\(i32 {feature}\)[^@]*, i64 {bits}, i64 0\b", windows);
        }

        foreach (var (read, other) in new[] { (linux, "IsProcessorFeaturePresent"), (windows, "getauxval") })
        {
            Assert.DoesNotContain("cpuid", read, StringComparison.Ordinal);
            Assert.DoesNotContain(other, read, StringComparison.Ordinal);
        }

        // each class by its own bits and those of the classes it derives from: SVE2's test asks for SVE too
        foreach (var (name, bits) in new[] { ("Aes", 24L), ("Crc32", 128), ("Dp", 1048576), ("Rdm", 4096), ("Sha1", 32), ("Sha256", 64), ("Sve", 4194304), ("Sve2", 8594128896) })
        {
            Assert.Matches($@"and i64 %[\w.]+, {bits}\b", Functions(ForArm($"print(Arm.{name}.IsSupported)\n", Target.Linux).Ir)["kz.main"].Body);
        }

        foreach (var target in new[] { Target.Linux, Target.Windows })
        {
            var ir = ForArm(text, target).Ir;
            var main = Functions(ir)["kz.main"].Body;
            Assert.Equal(3, Regex.Count(main, "load i64, ptr @kz.cpu"));
            foreach (var bits in new[] { 24L, 64, 8594128896 })
            {
                Assert.Matches($@"and i64 %[\w.]+, {bits}\b", main);
            }

            var settings = Regex.Matches(ir, @"c""KURZ_INTRINSICS(\w*)\\00""").Select(m => m.Groups[1].Value).Distinct().Order(StringComparer.Ordinal);
            Assert.Equal(" _AES _CRC32 _DP _RDM _SHA1 _SHA256 _SVE _SVE2", string.Join(' ', settings));
        }
    }

    [Fact]
    public void On_an_arm_machine_a_test_answers_as_dotnets_does_and_the_setting_turns_its_set_off()
    {
        string[] classes = ["ArmBase", "AdvSimd", "Aes", "Crc32", "Dp", "Rdm", "Sha1", "Sha256"];
        var program = ForArm(string.Concat(classes.Select(c => $"print(\"{c} {{Arm.{c}.IsSupported}}\")\n")), Here);
        if (!OnArm)
        {
            return; // the program is one for an Arm machine
        }

        bool[] has = [true, true, Arm.Aes.IsSupported, Arm.Crc32.IsSupported, Arm.Dp.IsSupported, Arm.Rdm.IsSupported, Arm.Sha1.IsSupported, Arm.Sha256.IsSupported];
        Assert.True(has.All(h => h), "this machine lacks a set, so that a test that is `false` by mistake is not seen");
        string[] Answers(params string[] off) => [.. classes.Select(c => $"{c} {(off.Contains(c) ? "false" : "true")}")];
        var executable = toolchain.Build(program, "arm-tests");
        Ran(RunWith(executable), 0, Answers(), "");
        foreach (var name in classes[2..])
        {
            Ran(RunWith(executable, ($"KURZ_INTRINSICS_{name.ToUpperInvariant()}", "0")), 0, Answers(name), "");
        }

        Ran(RunWith(executable, ("KURZ_INTRINSICS_SHA256", "0"), ("KURZ_INTRINSICS_CRC32", "0")), 0, Answers("Sha256", "Crc32"), "");
        Ran(RunWith(executable, ("KURZ_INTRINSICS_ADVSIMD", "0")), 0, Answers(), ""); // the baseline is not turned off, nor what derives from it
        Ran(RunWith(executable, ("KURZ_INTRINSICS", "0")), 0, Answers(classes[2..]), "");
    }

    [Fact]
    public void On_an_arm_machine_every_intrinsic_is_its_instruction_and_gives_what_dotnets_gives_on_the_same_lanes()
    {
        var a = Vector128.Create(Enumerable.Range(0, 16).Select(i => (byte)((i * 37 + 11) % 256)).ToArray());
        var b = Vector128.Create(Enumerable.Range(0, 16).Select(i => (byte)((i * 53 + 200) % 256)).ToArray());
        static string Bytes(Vector128<byte> v) => string.Concat(Enumerable.Range(0, 16).Select(i => " " + v.GetElement(i).ToString(CultureInfo.InvariantCulture)));
        static string Create(Vector128<byte> v) => "Vector128.Create(" + string.Join(", ", Enumerable.Range(0, 16).Select(i => $"byte({v.GetElement(i).ToString(CultureInfo.InvariantCulture)})")) + ")";
        var text = $$"""
            string Lanes(Vector128<byte> v) {
                mut s = ""
                for i in 0..<16 {
                    s = "{s} {v.GetElement(i)}"
                }

                return s
            }

            string Half(Vector64<byte> v) => Lanes(v.ToVector128())

            a = {{Create(a)}}
            b = {{Create(b)}}
            low = a.GetLower()
            high = b.GetUpper()
            if Arm.AdvSimd.IsSupported {
                print(Lanes(Arm.AdvSimd.Add(a, b)))
                print(Lanes(Arm.AdvSimd.Add(a.AsInt64(), b.AsInt64()).AsByte()))
                print(Lanes(Arm.AdvSimd.Add(Vector128.Create(float(1.5)), Vector128.Create(float(0.25))).AsByte()))
                print(Lanes(Arm.AdvSimd.And(a, b)))
                print(Lanes(Arm.AdvSimd.And(a.AsUInt64(), b.AsUInt64()).AsByte()))
                print(Lanes(Arm.AdvSimd.Xor(a, b)))
                print(Lanes(Arm.AdvSimd.Xor(a.AsInt32(), b.AsInt32()).AsByte()))
                print(Lanes(Arm.AdvSimd.Or(a, b)))
                print(Lanes(Arm.AdvSimd.CompareEqual(a, Vector128.Create(byte(85)))))
                print(Lanes(Arm.AdvSimd.CompareEqual(Vector128.Create(5L, 6L), Vector128.Create(5L, 7L)).AsByte()))
                print(Lanes(Arm.AdvSimd.AddPairwise(a, b)))
                print(Lanes(Arm.AdvSimd.AddPairwise(a.AsInt64(), b.AsInt64()).AsByte()))
                print(Lanes(Arm.AdvSimd.MaxPairwise(a, b)))
                print(Lanes(Arm.AdvSimd.MaxPairwise(a.AsInt16(), b.AsInt16()).AsByte()))
                print(Lanes(Arm.AdvSimd.ExtractVector128(a, b, 0)))
                print(Lanes(Arm.AdvSimd.ExtractVector128(a, b, 5)))
                print(Lanes(Arm.AdvSimd.ExtractVector128(a.AsUInt32(), b.AsUInt32(), 3).AsByte()))
                print(Lanes(Arm.AdvSimd.ExtractVector128(a.AsDouble(), b.AsDouble(), 1).AsByte()))
                print(Lanes(Arm.AdvSimd.ReverseElement8(a.AsInt16()).AsByte()))
                print(Lanes(Arm.AdvSimd.ReverseElement8(a.AsUInt32()).AsByte()))
                print(Lanes(Arm.AdvSimd.ReverseElement8(a.AsUInt64()).AsByte()))
                print(Half(Arm.AdvSimd.Add(low, high)))
                print(Half(Arm.AdvSimd.Add(Vector64.Create(float(1.5)), Vector64.Create(float(0.25))).AsByte()))
                print(Half(Arm.AdvSimd.And(low, high)))
                print(Half(Arm.AdvSimd.Or(low.AsUInt64(), high.AsUInt64()).AsByte()))
                print(Half(Arm.AdvSimd.Xor(low.AsInt32(), high.AsInt32()).AsByte()))
                print(Half(Arm.AdvSimd.CompareEqual(low, Vector64.Create(byte(85)))))
                print(Half(Arm.AdvSimd.AddPairwise(low, high)))
                print(Half(Arm.AdvSimd.AddPairwise(low.AsUInt32(), high.AsUInt32()).AsByte()))
                print(Half(Arm.AdvSimd.MaxPairwise(low, high)))
                print(Half(Arm.AdvSimd.MaxPairwise(low.AsInt16(), high.AsInt16()).AsByte()))
                print(Half(Arm.AdvSimd.ExtractVector64(low, high, 7)))
                print(Half(Arm.AdvSimd.ExtractVector64(low.AsUInt32(), high.AsUInt32(), 1).AsByte()))
                print(Half(Arm.AdvSimd.ReverseElement8(low.AsUInt16()).AsByte()))
                print(Half(Arm.AdvSimd.ReverseElement8(low.AsInt64()).AsByte()))
                print(Lanes(Arm.AdvSimd.MultiplyWideningLower(low, high).AsByte()))
                print(Lanes(Arm.AdvSimd.MultiplyWideningLower(low.AsSByte(), high.AsSByte()).AsByte()))
                print(Lanes(Arm.AdvSimd.MultiplyWideningLower(low.AsUInt32(), high.AsUInt32()).AsByte()))
                print(Lanes(Arm.AdvSimd.MultiplyWideningUpper(a, b).AsByte()))
                print(Lanes(Arm.AdvSimd.MultiplyWideningUpper(a.AsInt16(), b.AsInt16()).AsByte()))
                print(Lanes(Arm.AdvSimd.ZeroExtendWideningLower(low).AsByte()))
                print(Lanes(Arm.AdvSimd.ZeroExtendWideningLower(low.AsSByte()).AsByte()))
                print(Lanes(Arm.AdvSimd.ZeroExtendWideningUpper(b.AsUInt16()).AsByte()))
                print(Half(Arm.AdvSimd.ExtractNarrowingLower(a.AsUInt16())))
                print(Half(Arm.AdvSimd.ExtractNarrowingLower(a.AsInt64()).AsByte()))
                print(Lanes(Arm.AdvSimd.ExtractNarrowingUpper(low, b.AsUInt16())))
                print(Lanes(Arm.AdvSimd.ExtractNarrowingUpper(low.AsInt16(), b.AsInt32()).AsByte()))
            }

            mut Vector64<short> four = Vector64.Create(short(1), short(2), short(3), short(4))
            raw {
                short* p = Ptr<short>(&four)
                Arm.AdvSimd.Store(p, Arm.AdvSimd.Add(Arm.AdvSimd.LoadVector64(p), Arm.AdvSimd.LoadVector64(p)))
            }

            print(four.GetElement(3))
            mut Vector128<uint> words = Vector128.Create(uint(1), uint(2), uint(3), uint(4))
            raw {
                uint* p = Ptr<uint>(&words)
                Arm.AdvSimd.Store(p, Arm.AdvSimd.Add(Arm.AdvSimd.LoadVector128(p), Arm.AdvSimd.LoadVector128(p)))
            }

            print(words.GetElement(3))
            if Arm.Aes.IsSupported {
                print(Lanes(Arm.Aes.Encrypt(a, b)))
                print(Lanes(Arm.Aes.Decrypt(a, b)))
                print(Lanes(Arm.Aes.MixColumns(a)))
                print(Lanes(Arm.Aes.InverseMixColumns(a)))
                print(Lanes(Arm.Aes.PolynomialMultiplyWideningUpper(a.AsUInt64(), b.AsUInt64()).AsByte()))
                print(Lanes(Arm.Aes.PolynomialMultiplyWideningUpper(b.AsInt64(), b.AsInt64()).AsByte()))
                print(Lanes(Arm.Aes.PolynomialMultiplyWideningLower(low.AsUInt64(), high.AsUInt64()).AsByte()))
                print(Lanes(Arm.Aes.PolynomialMultiplyWideningLower(high.AsInt64(), high.AsInt64()).AsByte()))
            }

            if Arm.Sha1.IsSupported {
                w = a.AsUInt32()
                x = b.AsUInt32()
                print(Half(Arm.Sha1.FixedRotate(low.AsUInt32()).AsByte()))
                print(Lanes(Arm.Sha1.HashUpdateChoose(w, high.AsUInt32(), x).AsByte()))
                print(Lanes(Arm.Sha1.HashUpdateMajority(w, high.AsUInt32(), x).AsByte()))
                print(Lanes(Arm.Sha1.HashUpdateParity(w, high.AsUInt32(), x).AsByte()))
                print(Lanes(Arm.Sha1.ScheduleUpdate0(w, x, w).AsByte()))
                print(Lanes(Arm.Sha1.ScheduleUpdate1(w, x).AsByte()))
            }

            if Arm.Crc32.IsSupported {
                r = uint(4000000000)
                print(Arm.Crc32.ComputeCrc32(r, byte(200)))
                print(Arm.Crc32.ComputeCrc32(r, ushort(50000)))
                print(Arm.Crc32.ComputeCrc32(r, uint(3000000000)))
                print(Arm.Crc32.ComputeCrc32(r, 12345678901234567890UL))
                print(Arm.Crc32.ComputeCrc32C(r, byte(200)))
                print(Arm.Crc32.ComputeCrc32C(r, ushort(50000)))
                print(Arm.Crc32.ComputeCrc32C(r, uint(3000000000)))
                print(Arm.Crc32.ComputeCrc32C(r, 12345678901234567890UL))
            }

            if Arm.Sha256.IsSupported {
                c = Vector128.Create(uint(7), uint(1), uint(4000000000), uint(9))
                print(Lanes(Arm.Sha256.HashUpdate1(a.AsUInt32(), b.AsUInt32(), c).AsByte()))
                print(Lanes(Arm.Sha256.HashUpdate2(a.AsUInt32(), b.AsUInt32(), c).AsByte()))
                print(Lanes(Arm.Sha256.ScheduleUpdate0(a.AsUInt32(), b.AsUInt32()).AsByte()))
                print(Lanes(Arm.Sha256.ScheduleUpdate1(a.AsUInt32(), b.AsUInt32(), c).AsByte()))
            }

            """;
        Assert.All(Intrinsics.Functions.Keys.Where(k => k.Owner.StartsWith("Arm.", StringComparison.Ordinal)), k => Assert.Contains($"{k.Owner}.{k.Name}(", text, StringComparison.Ordinal));
        var program = ForArm(text, Here, "raw");
        foreach (var (set, names) in new[]
        {
            ("+aes", new[] { "crypto.aese(<16 x i8>", "crypto.aesd(<16 x i8>", "crypto.aesmc(<16 x i8>", "crypto.aesimc(<16 x i8>", "neon.pmull64(i64" }),
            ("+crc", new[] { "crc32b(i32", "crc32h(i32", "crc32w(i32", "crc32x(i32", "crc32cb(i32", "crc32ch(i32", "crc32cw(i32", "crc32cx(i32" }),
            ("+sha2", new[] { "crypto.sha1h(i32", "crypto.sha1c(<4 x i32>", "crypto.sha1m(<4 x i32>", "crypto.sha1p(<4 x i32>", "crypto.sha1su0(<4 x i32>", "crypto.sha1su1(<4 x i32>" }),
            ("+sha2", new[] { "crypto.sha256h(<4 x i32>", "crypto.sha256h2(<4 x i32>", "crypto.sha256su0(<4 x i32>", "crypto.sha256su1(<4 x i32>" }),
        })
        {
            // `Arm.Sha1` and `Arm.Sha256` stand on one feature of LLVM's: each has a block of its own, which its first function tells
            var block = Assert.Single(Functions(program.Ir), f => f.Key.StartsWith("f.main.guarded.", StringComparison.Ordinal) && f.Value.Header.Contains($"\"target-features\"=\"{set}\"", StringComparison.Ordinal)
                && f.Value.Body.Contains($"@llvm.aarch64.{names[0]}", StringComparison.Ordinal)).Value.Body;
            Assert.All(names, n => Assert.Contains($"@llvm.aarch64.{n}", block, StringComparison.Ordinal));
        }

        // the baseline's are plain instructions of LLVM's, or its own of Arm, in the program's own code
        var main = Functions(program.Ir)["kz.main"].Body;
        foreach (var instruction in new[]
        {
            "add <16 x i8> %", "add <2 x i64> %", "fadd <4 x float> %", "and <16 x i8> %", "and <2 x i64> %", "xor <16 x i8> %", "xor <4 x i32> %",
            "or <16 x i8> %", "icmp eq <16 x i8> %", "icmp eq <2 x i64> %", "@llvm.aarch64.neon.addp.v16i8(<16 x i8> %", "@llvm.aarch64.neon.addp.v2i64(<2 x i64> %",
            "@llvm.aarch64.neon.umaxp.v16i8(<16 x i8> %", "@llvm.aarch64.neon.smaxp.v8i16(<8 x i16> %",
            "<16 x i32> <i32 5, i32 6, i32 7,", "<4 x i32> <i32 3, i32 4, i32 5, i32 6>", "<2 x i32> <i32 1, i32 2>", // the lanes of `ExtractVector128`
            "<16 x i32> <i32 1, i32 0, i32 3, i32 2,", "<16 x i32> <i32 3, i32 2, i32 1, i32 0, i32 7,", "<16 x i32> <i32 7, i32 6, i32 5, i32 4,", // of `ReverseElement8`
            "add <8 x i8> %", "fadd <2 x float> %", "and <8 x i8> %", "or <1 x i64> %", "xor <2 x i32> %", "icmp eq <8 x i8> %", "@llvm.aarch64.neon.addp.v8i8(<8 x i8> %", "@llvm.aarch64.neon.umaxp.v8i8(<8 x i8> %",
            "<8 x i32> <i32 7, i32 8, i32 9,", "<8 x i32> <i32 7, i32 6, i32 5, i32 4, i32 3, i32 2, i32 1, i32 0>", // of `ExtractVector64` and of `ReverseElement8` of 64 bits
            "mul <8 x i16> %", "sext <8 x i8> %", "zext <8 x i8> %", "mul <2 x i64> %", "trunc <8 x i16> %", "trunc <2 x i64> %",
        })
        {
            Assert.Contains(instruction, main, StringComparison.Ordinal);
        }

        Assert.Matches(@"load <4 x i32>, ptr %[\w.]+, align 1\b", main);
        Assert.Matches(@"store <4 x i32> %[\w.]+, ptr %[\w.]+, align 1\b", main);
        if (!OnArm)
        {
            return; // the program is one for an Arm machine
        }

        Assert.True(Arm.Aes.IsSupported && Arm.Crc32.IsSupported && Arm.Sha1.IsSupported && Arm.Sha256.IsSupported, "this machine lacks AES, CRC-32, SHA-1 or SHA-256, so its functions are not run");
        static string Half(Vector64<byte> v) => Bytes(v.ToVector128());
        var (low, high) = (a.GetLower(), b.GetUpper());
        var (w, x, e) = (a.AsUInt32(), b.AsUInt32(), b.GetUpper().AsUInt32());
        var c = Vector128.Create(7u, 1u, 4000000000u, 9u);
        const uint R = 4000000000;
        uint[] sums =
        [
            Arm.Crc32.ComputeCrc32(R, (byte)200), Arm.Crc32.ComputeCrc32(R, (ushort)50000), Arm.Crc32.ComputeCrc32(R, 3000000000u), Arm.Crc32.Arm64.ComputeCrc32(R, 12345678901234567890ul),
            Arm.Crc32.ComputeCrc32C(R, (byte)200), Arm.Crc32.ComputeCrc32C(R, (ushort)50000), Arm.Crc32.ComputeCrc32C(R, 3000000000u), Arm.Crc32.Arm64.ComputeCrc32C(R, 12345678901234567890ul),
        ];
        string[] expected =
        [
            Bytes(Arm.AdvSimd.Add(a, b)),
            Bytes(Arm.AdvSimd.Add(a.AsInt64(), b.AsInt64()).AsByte()),
            Bytes(Arm.AdvSimd.Add(Vector128.Create(1.5f), Vector128.Create(0.25f)).AsByte()),
            Bytes(Arm.AdvSimd.And(a, b)),
            Bytes(Arm.AdvSimd.And(a.AsUInt64(), b.AsUInt64()).AsByte()),
            Bytes(Arm.AdvSimd.Xor(a, b)),
            Bytes(Arm.AdvSimd.Xor(a.AsInt32(), b.AsInt32()).AsByte()),
            Bytes(Arm.AdvSimd.Or(a, b)),
            Bytes(Arm.AdvSimd.CompareEqual(a, Vector128.Create((byte)85))),
            Bytes(Arm.AdvSimd.Arm64.CompareEqual(Vector128.Create(5L, 6L), Vector128.Create(5L, 7L)).AsByte()),
            Bytes(Arm.AdvSimd.Arm64.AddPairwise(a, b)),
            Bytes(Arm.AdvSimd.Arm64.AddPairwise(a.AsInt64(), b.AsInt64()).AsByte()),
            Bytes(Arm.AdvSimd.Arm64.MaxPairwise(a, b)),
            Bytes(Arm.AdvSimd.Arm64.MaxPairwise(a.AsInt16(), b.AsInt16()).AsByte()),
            Bytes(Arm.AdvSimd.ExtractVector128(a, b, 0)),
            Bytes(Arm.AdvSimd.ExtractVector128(a, b, 5)),
            Bytes(Arm.AdvSimd.ExtractVector128(a.AsUInt32(), b.AsUInt32(), 3).AsByte()),
            Bytes(Arm.AdvSimd.ExtractVector128(a.AsDouble(), b.AsDouble(), 1).AsByte()),
            Bytes(Arm.AdvSimd.ReverseElement8(a.AsInt16()).AsByte()),
            Bytes(Arm.AdvSimd.ReverseElement8(a.AsUInt32()).AsByte()),
            Bytes(Arm.AdvSimd.ReverseElement8(a.AsUInt64()).AsByte()),
            Half(Arm.AdvSimd.Add(low, high)),
            Half(Arm.AdvSimd.Add(Vector64.Create(1.5f), Vector64.Create(0.25f)).AsByte()),
            Half(Arm.AdvSimd.And(low, high)),
            Half(Arm.AdvSimd.Or(low.AsUInt64(), high.AsUInt64()).AsByte()),
            Half(Arm.AdvSimd.Xor(low.AsInt32(), high.AsInt32()).AsByte()),
            Half(Arm.AdvSimd.CompareEqual(low, Vector64.Create((byte)85))),
            Half(Arm.AdvSimd.AddPairwise(low, high)),
            Half(Arm.AdvSimd.AddPairwise(low.AsUInt32(), high.AsUInt32()).AsByte()),
            Half(Arm.AdvSimd.MaxPairwise(low, high)),
            Half(Arm.AdvSimd.MaxPairwise(low.AsInt16(), high.AsInt16()).AsByte()),
            Half(Arm.AdvSimd.ExtractVector64(low, high, 7)),
            Half(Arm.AdvSimd.ExtractVector64(low.AsUInt32(), high.AsUInt32(), 1).AsByte()),
            Half(Arm.AdvSimd.ReverseElement8(low.AsUInt16()).AsByte()),
            Half(Arm.AdvSimd.ReverseElement8(low.AsInt64()).AsByte()),
            Bytes(Arm.AdvSimd.MultiplyWideningLower(low, high).AsByte()),
            Bytes(Arm.AdvSimd.MultiplyWideningLower(low.AsSByte(), high.AsSByte()).AsByte()),
            Bytes(Arm.AdvSimd.MultiplyWideningLower(low.AsUInt32(), high.AsUInt32()).AsByte()),
            Bytes(Arm.AdvSimd.MultiplyWideningUpper(a, b).AsByte()),
            Bytes(Arm.AdvSimd.MultiplyWideningUpper(a.AsInt16(), b.AsInt16()).AsByte()),
            Bytes(Arm.AdvSimd.ZeroExtendWideningLower(low).AsByte()),
            Bytes(Arm.AdvSimd.ZeroExtendWideningLower(low.AsSByte()).AsByte()),
            Bytes(Arm.AdvSimd.ZeroExtendWideningUpper(b.AsUInt16()).AsByte()),
            Half(Arm.AdvSimd.ExtractNarrowingLower(a.AsUInt16())),
            Half(Arm.AdvSimd.ExtractNarrowingLower(a.AsInt64()).AsByte()),
            Bytes(Arm.AdvSimd.ExtractNarrowingUpper(low, b.AsUInt16())),
            Bytes(Arm.AdvSimd.ExtractNarrowingUpper(low.AsInt16(), b.AsInt32()).AsByte()),
            "8",
            "8",
            Bytes(Arm.Aes.Encrypt(a, b)),
            Bytes(Arm.Aes.Decrypt(a, b)),
            Bytes(Arm.Aes.MixColumns(a)),
            Bytes(Arm.Aes.InverseMixColumns(a)),
            Bytes(Arm.Aes.PolynomialMultiplyWideningUpper(a.AsUInt64(), b.AsUInt64()).AsByte()),
            Bytes(Arm.Aes.PolynomialMultiplyWideningUpper(b.AsInt64(), b.AsInt64()).AsByte()),
            Bytes(Arm.Aes.PolynomialMultiplyWideningLower(low.AsUInt64(), high.AsUInt64()).AsByte()),
            Bytes(Arm.Aes.PolynomialMultiplyWideningLower(high.AsInt64(), high.AsInt64()).AsByte()),
            Half(Arm.Sha1.FixedRotate(low.AsUInt32()).AsByte()),
            Bytes(Arm.Sha1.HashUpdateChoose(w, e, x).AsByte()),
            Bytes(Arm.Sha1.HashUpdateMajority(w, e, x).AsByte()),
            Bytes(Arm.Sha1.HashUpdateParity(w, e, x).AsByte()),
            Bytes(Arm.Sha1.ScheduleUpdate0(w, x, w).AsByte()),
            Bytes(Arm.Sha1.ScheduleUpdate1(w, x).AsByte()),
            .. sums.Select(s => s.ToString(CultureInfo.InvariantCulture)),
            Bytes(Arm.Sha256.HashUpdate1(a.AsUInt32(), b.AsUInt32(), c).AsByte()),
            Bytes(Arm.Sha256.HashUpdate2(a.AsUInt32(), b.AsUInt32(), c).AsByte()),
            Bytes(Arm.Sha256.ScheduleUpdate0(a.AsUInt32(), b.AsUInt32()).AsByte()),
            Bytes(Arm.Sha256.ScheduleUpdate1(a.AsUInt32(), b.AsUInt32(), c).AsByte()),
        ];
        Ran(Toolchain.Run(toolchain.Build(program, "arm-ops")), 0, expected, "");
    }

    [Fact]
    public void On_an_arm_machine_an_intrinsic_in_raw_without_a_test_is_a_call_of_a_function_of_its_set_and_one_that_is_not_built_is_named()
    {
        const string text = "b = Vector128.Create(byte(1))\nraw {\n    print(Arm.Aes.Encrypt(b, b).GetElement(0))\n    print(Arm.AdvSimd.Xor(b, b).GetElement(0))\n}\n";
        var functions = Functions(ForArm(text, Here, "raw").Ir);
        var wrapper = Assert.Single(functions, f => f.Key.StartsWith("intrinsic.", StringComparison.Ordinal));
        Assert.StartsWith("intrinsic.Arm.Aes.Encrypt(", wrapper.Key, StringComparison.Ordinal);
        Assert.Contains("\"target-features\"=\"+aes\"", wrapper.Value.Header, StringComparison.Ordinal);
        Assert.Contains("xor <16 x i8>", functions["kz.main"].Body, StringComparison.Ordinal);

        // the class is built and this function of it is not
        var other = Compile("l = Vector64.Create(1)\nif Arm.AdvSimd.IsSupported {\n    print(Arm.AdvSimd.Abs(l).GetElement(0))\n}\n", toolchain.Runtime);
        Assert.Null(other.Program);
        var d = Assert.Single(other.Diagnostics.Items);
        Assert.Equal((DiagnosticKind.NotSupported, 3), (d.Kind, d.Line));
        Assert.Contains("Arm.AdvSimd.Abs", d.Message, StringComparison.Ordinal);
    }
}
