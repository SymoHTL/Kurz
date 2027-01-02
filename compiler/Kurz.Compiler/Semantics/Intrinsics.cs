namespace Kurz.Compiler.Semantics;

/// <summary> A class of intrinsics (R18): an instruction set under <c>X86</c> or <c>Arm</c>, with C#'s name, <c>X86.Sse41</c>, the
/// class C# derives it from, whose intrinsics a test of it guards too (section 13), the LLVM feature that a function compiled for it
/// carries, the macro clang defines for a CPU that has it, and its bits in the CPU's word (<see cref="Intrinsics.CpuWord"/>). A class
/// that is not <paramref name="Built"/> is one of C#'s whose name the compiler knows and whose intrinsics it does not build.
/// </summary>
public sealed record IntrinsicClass(string Name, string? Base, string? Feature, string? Macro, ulong Bit, bool Built)
{
    /// <summary>Whether the class stands under <c>X86</c>.</summary>
    public bool IsX86 => Name.StartsWith("X86.", StringComparison.Ordinal);
}

/// <summary>
/// A parameter of an intrinsic, with C#'s name; an <paramref name="Immediate"/> is a constant the instruction holds, C#'s
/// <c>[ConstantExpected]</c>, and a <paramref name="Lane"/> is one that names a lane of the intrinsic's first vector, which a constant
/// past its lanes cannot name (R18).
/// </summary>
public sealed record IntrinsicParameter(string Name, KurzType Type, bool Immediate = false, bool Lane = false);

/// <summary> An intrinsic, or a lane operation of a vector (R18): the class or the vector type it is a member of, C#'s name and
/// signature, what the emitter turns it into (<paramref name="Op"/>), and the vendor's intrinsic it is, which its documentation names
/// (section 13): Intel's <c>_mm_extract_epi32</c> for <c>X86.Sse41.Extract</c>. A lane operation has no class, and needs no test
/// (R18).
/// </summary>
public sealed record Intrinsic(string Owner, string Name, IReadOnlyList<IntrinsicParameter> Parameters, KurzType Result, string Op, string Vendor)
{
    /// <summary>The class of an intrinsic, null for a lane operation.</summary>
    public IntrinsicClass? Class => Intrinsics.ClassOf(Owner);

    /// <summary>The form an error names: <c>X86.Sse41.Extract(Vector128&lt;int&gt; value, byte index)</c>.</summary>
    public string Form => $"{Owner}.{Name}({string.Join(", ", Parameters.Select(p => $"{p.Type} {p.Name}"))})";
}

/// <summary>
/// The intrinsics the compiler builds (R18), the one table the checker types them by and the emitter emits them from: the lane
/// operations of <c>Vector64&lt;T&gt;</c>, <c>Vector128&lt;T&gt;</c> and <c>Vector256&lt;T&gt;</c>, and the classes under <c>X86</c> and <c>Arm</c>, each function
/// with C#'s name and signature where C# has the class, and <c>X86.Sha</c> in C#'s pattern, as the closed .NET proposal of the class
/// wrote it (dotnet/runtime pull request 62999), on the lanes of Intel's <c>epu32</c>.
/// </summary>
public static class Intrinsics
{
    /// <summary>The ten lane types of C#, T2's numbers but <c>decimal</c>.</summary>
    public static readonly IReadOnlyList<PrimitiveType> Lanes =
        [Types.Byte, Types.SByte, Types.Short, Types.UShort, Types.Int, Types.UInt, Types.Long, Types.ULong, Types.Float, Types.Double];

    private static readonly PrimitiveType[] Integers = [Types.Byte, Types.SByte, Types.Short, Types.UShort, Types.Int, Types.UInt, Types.Long, Types.ULong];

    // The CPU's word: ECX of cpuid's leaf 1 in its low 32 bits, EBX of leaf 7, subleaf 0, in its high 32, as std_detect reads them
    private const ulong Sse3Bit = 1UL << 0;
    private const ulong Ssse3Bit = 1UL << 9;
    private const ulong Sse41Bit = 1UL << 19;
    private const ulong Sse42Bit = 1UL << 20;
    private const ulong AesBit = 1UL << 25;
    private const ulong PclmulBit = 1UL << 1;
    private const ulong ShaBit = 1UL << (32 + 29);

    // The same on 64-bit Arm: the word AT_HWCAP of Linux's auxiliary vector in the low 32 bits, AT_HWCAP2 in the high 32, as std_detect reads
    // them; on Windows the module sets the same bits from the features the system names. The set `aes` of LLVM is the four instructions of AES
    // and the polynomial product of two words, and a function of `Arm.Aes` is one of either, so its test asks for both
    private const ulong ArmAesBits = (1UL << 3) | (1UL << 4);
    private const ulong ArmSha1Bit = 1UL << 5;
    private const ulong ArmSha256Bit = 1UL << 6;
    private const ulong ArmCrc32Bit = 1UL << 7;
    private const ulong ArmRdmBit = 1UL << 12;
    private const ulong ArmDpBit = 1UL << 20;
    private const ulong ArmSveBit = 1UL << 22;
    private const ulong ArmSve2Bit = 1UL << (32 + 1);

    /// <summary>
    /// The features <c>IsProcessorFeaturePresent</c> tests on a 64-bit Arm Windows, each with the bits of the CPU's word it stands for:
    /// the crypto extension, the CRC-32 instructions, the dot product, SVE and SVE2 (30, 31, 43, 46 and 47 of <c>winnt.h</c>). Windows
    /// names no feature for the rounding products of <c>Arm.Rdm</c>, which every CPU with the dot product has, as .NET takes it too.
    /// </summary>
    public static readonly IReadOnlyList<(int Feature, ulong Bits)> WindowsArmFeatures =
    [
        (30, ArmAesBits | ArmSha1Bit | ArmSha256Bit), (31, ArmCrc32Bit), (43, ArmDpBit | ArmRdmBit), (46, ArmSveBit), (47, ArmSve2Bit),
    ];

    /// <summary>
    /// C#'s classes of <c>System.Runtime.Intrinsics.X86</c> and <c>.Arm</c> by their names under <c>X86</c> and <c>Arm</c>, and
    /// <c>X86.Sha</c>: those built, and those whose name the compiler knows and says <c>not supported</c> to. <c>X86.Sse2</c> is in
    /// every x86-64 CPU, the target's baseline, and has no bit, as <c>Arm.ArmBase</c> and <c>Arm.AdvSimd</c> are in every 64-bit Arm CPU; a
    /// test of a class of the other architecture is <c>false</c> (R18). Each class under <c>Arm</c> can be tested, and a function of one that is
    /// not in <see cref="Functions"/> is <c>not supported</c> by its own name.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, IntrinsicClass> Classes = new IntrinsicClass[]
    {
        new("X86.X86Base", null, null, null, 0, false),
        new("X86.Sse", "X86.X86Base", "sse", "__SSE__", 0, false),
        new("X86.Sse2", "X86.Sse", "sse2", "__SSE2__", 0, true),
        new("X86.Sse3", "X86.Sse2", "sse3", "__SSE3__", Sse3Bit, false),
        new("X86.Ssse3", "X86.Sse3", "ssse3", "__SSSE3__", Ssse3Bit, true),
        new("X86.Sse41", "X86.Ssse3", "sse4.1", "__SSE4_1__", Sse41Bit, true),
        new("X86.Sse42", "X86.Sse41", "sse4.2", "__SSE4_2__", Sse42Bit, false),
        new("X86.Avx", "X86.Sse42", "avx", "__AVX__", 0, false),
        new("X86.Avx2", "X86.Avx", "avx2", "__AVX2__", 0, false),
        new("X86.Avx512F", "X86.Avx2", "avx512f", "__AVX512F__", 0, false),
        new("X86.Avx512BW", "X86.Avx512F", "avx512bw", "__AVX512BW__", 0, false),
        new("X86.Avx512CD", "X86.Avx512F", "avx512cd", "__AVX512CD__", 0, false),
        new("X86.Avx512DQ", "X86.Avx512F", "avx512dq", "__AVX512DQ__", 0, false),
        new("X86.Avx512Vbmi", "X86.Avx512BW", "avx512vbmi", "__AVX512VBMI__", 0, false),
        new("X86.AvxVnni", "X86.Avx2", "avxvnni", "__AVXVNNI__", 0, false),
        new("X86.Fma", "X86.Avx", "fma", "__FMA__", 0, false),
        new("X86.Aes", "X86.Sse2", "aes", "__AES__", AesBit, true),
        new("X86.Pclmulqdq", "X86.Sse2", "pclmul", "__PCLMUL__", PclmulBit, true),
        new("X86.Sha", "X86.Sse2", "sha", "__SHA__", ShaBit, true),
        new("X86.Gfni", "X86.Sse41", "gfni", "__GFNI__", 0, false),
        new("X86.Popcnt", "X86.Sse42", "popcnt", "__POPCNT__", 0, false),
        new("X86.Lzcnt", "X86.X86Base", "lzcnt", "__LZCNT__", 0, false),
        new("X86.Bmi1", "X86.X86Base", "bmi", "__BMI__", 0, false),
        new("X86.Bmi2", "X86.X86Base", "bmi2", "__BMI2__", 0, false),
        new("X86.X86Serialize", "X86.X86Base", "serialize", "__SERIALIZE__", 0, false),
        new("Arm.ArmBase", null, null, null, 0, true),
        new("Arm.AdvSimd", "Arm.ArmBase", "neon", "__ARM_NEON", 0, true),
        new("Arm.Aes", "Arm.ArmBase", "aes", "__ARM_FEATURE_AES", ArmAesBits, true),
        new("Arm.Crc32", "Arm.ArmBase", "crc", "__ARM_FEATURE_CRC32", ArmCrc32Bit, true),
        new("Arm.Dp", "Arm.AdvSimd", "dotprod", "__ARM_FEATURE_DOTPROD", ArmDpBit, true),
        new("Arm.Rdm", "Arm.AdvSimd", "rdm", "__ARM_FEATURE_QRDMX", ArmRdmBit, true),
        new("Arm.Sha1", "Arm.ArmBase", "sha2", "__ARM_FEATURE_SHA2", ArmSha1Bit, true),
        new("Arm.Sha256", "Arm.ArmBase", "sha2", "__ARM_FEATURE_SHA2", ArmSha256Bit, true),
        new("Arm.Sve", "Arm.AdvSimd", "sve", "__ARM_FEATURE_SVE", ArmSveBit, true),
        new("Arm.Sve2", "Arm.Sve", "sve2", "__ARM_FEATURE_SVE2", ArmSve2Bit, true),
    }.ToDictionary(c => c.Name, StringComparer.Ordinal);

    /// <summary>The class of the name, null for a name that is none.</summary>
    public static IntrinsicClass? ClassOf(string name) => Classes.TryGetValue(name, out var c) ? c : null;

    /// <summary>The class and every class it derives from, as C# derives them: what a test of it guards (R18).</summary>
    public static IEnumerable<IntrinsicClass> Included(IntrinsicClass c)
    {
        for (IntrinsicClass? x = c; x is not null; x = x.Base is null ? null : Classes[x.Base])
        {
            yield return x;
        }
    }

    /// <summary>Whether a test of <paramref name="tested"/> guards an intrinsic of <paramref name="needed"/>: it is that class or derives from it.</summary>
    public static bool Guards(IntrinsicClass tested, IntrinsicClass needed) => Included(tested).Any(c => c.Name == needed.Name);

    /// <summary>The bits of the CPU's word a test of the class reads: its own and those of every class it derives from.</summary>
    public static ulong CpuWord(IntrinsicClass c) => Included(c).Aggregate(0UL, (word, x) => word | x.Bit);

    /// <summary>The LLVM features of a function compiled for the classes: each class's own, which implies those it derives from.</summary>
    public static IEnumerable<string> Features(IEnumerable<IntrinsicClass> classes) =>
        classes.SelectMany(Included).Select(c => c.Feature).OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);

    private static VectorType V64(KurzType lane) => new(lane, 64);

    private static VectorType V128(KurzType lane) => new(lane, 128);

    /// <summary>The integer lanes of up to four bytes, each with the one of twice its width, as C#'s widening and narrowing functions pair them.</summary>
    private static readonly (PrimitiveType Narrow, PrimitiveType Wide)[] Widened =
        [(Types.Byte, Types.UShort), (Types.SByte, Types.Short), (Types.Short, Types.Int), (Types.UShort, Types.UInt), (Types.Int, Types.Long), (Types.UInt, Types.ULong)];

    private static IntrinsicParameter P(string name, KurzType type, bool immediate = false, bool lane = false) => new(name, type, immediate, lane);

    private static string Suffix(KurzType lane) => lane switch
    {
        PrimitiveType { Kind: Primitive.Byte or Primitive.SByte } => "epi8",
        PrimitiveType { Kind: Primitive.Short or Primitive.UShort } => "epi16",
        PrimitiveType { Kind: Primitive.Int or Primitive.UInt } => "epi32",
        PrimitiveType { Kind: Primitive.Long or Primitive.ULong } => "epi64",
        PrimitiveType { Kind: Primitive.Float } => "ps",
        _ => "pd",
    };

    /// <summary>The functions of a class or a vector type, by its name and the function's; overloads, as C# has them, in one list.</summary>
    public static readonly IReadOnlyDictionary<(string Owner, string Name), IReadOnlyList<Intrinsic>> Functions = Build();

    /// <summary>The lane operations of a vector of this type that its value is called on: <c>v.GetElement(2)</c>, <c>v.AsByte()</c>.</summary>
    public static IReadOnlyList<Intrinsic> Methods(VectorType vector, string name)
    {
        var owner = $"Vector{vector.Bits}<{vector.Lane}>";
        return Functions.TryGetValue((owner, name), out var list) ? list : [];
    }

    /// <summary>
    /// H8: the operations that take a secret, those whose time follows no value they are given: each stands for one instruction of the CPU's, or
    /// for moves between registers, that Intel, or Arm for its own, lists among the instructions with a time that is independent of their data ("Data
    /// Operand Independent Timing Instructions", and the instructions of <c>PSTATE.DIT</c>). An operation that is not named here refuses a secret, so
    /// one that is added says which it is.
    /// </summary>
    private static readonly HashSet<string> SameTime =
    [
        "create", "broadcast", "get", "as", "join", "lower", "upper", "widen",
        "load", "store", "add", "cmpeq", "and", "or", "xor", "movemask", "pshufd", "pshufb", "palignr", "pslldq", "psrldq", "extract", "pblendw",
        "sha256rnds2", "sha256msg1", "sha256msg2", "sha1rnds4", "sha1nexte", "sha1msg1", "sha1msg2",
        "aesenc", "aesenclast", "aesdec", "aesdeclast", "aesimc", "aeskeygenassist", "pclmulqdq",
        "ext", "rev", "umaxp", "smaxp", "addp", "mull", "mull2", "xtl", "xtl2", "xtn", "xtn2",
        "crypto.aese", "crypto.aesd", "crypto.aesmc", "crypto.aesimc", "pmull", "pmull2",
        "crypto.sha1c", "crypto.sha1h", "crypto.sha1m", "crypto.sha1p", "crypto.sha1su0", "crypto.sha1su1",
        "crypto.sha256h", "crypto.sha256h2", "crypto.sha256su0", "crypto.sha256su1",
        "crc32b", "crc32h", "crc32w", "crc32x", "crc32cb", "crc32ch", "crc32cw", "crc32cx",
    ];

    /// <summary>H8: whether the operation takes a secret; a sum of two <c>float</c>s or <c>double</c>s follows its values on some processors.</summary>
    public static bool TakesSecrets(Intrinsic i) => SameTime.Contains(i.Op) && !(i.Op == "add" && i.Result is VectorType { Lane: var lane } && Types.IsFloating(lane));

    private static Dictionary<(string Owner, string Name), IReadOnlyList<Intrinsic>> Build()
    {
        var all = new List<Intrinsic>();
        foreach (var bits in (int[])[64, 128, 256])
        {
            var owner = $"Vector{bits}";
            foreach (var lane in Lanes)
            {
                var vector = new VectorType(lane, bits);
                var count = vector.Count;
                if (count > 1)
                {
                    all.Add(new(owner, "Create", [.. Enumerable.Range(0, count).Select(i => P($"e{i}", lane))], vector, "create", $"_mm{(bits == 256 ? "256" : "")}_setr_{Suffix(lane)}"));
                }

                all.Add(new(owner, "Create", [P("value", lane)], vector, "broadcast", $"_mm{(bits == 256 ? "256" : "")}_set1_{Suffix(lane)}"));
                var self = vector.Text;
                if (bits == 128)
                {
                    all.Add(new(owner, "Create", [P("lower", V64(lane)), P("upper", V64(lane))], vector, "join", "(two vectors of 64 bits as one)"));
                    all.Add(new(self, "GetLower", [], V64(lane), "lower", "(the lower half of the vector)"));
                    all.Add(new(self, "GetUpper", [], V64(lane), "upper", "(the upper half of the vector)"));
                }
                else if (bits == 64)
                {
                    all.Add(new(self, "ToVector128", [], V128(lane), "widen", "(the vector as the lower half of one of 128 bits, whose upper half is 0)"));
                }
                all.Add(new(self, "GetElement", [P("index", Types.Int)], lane, "get", "(an element of the vector)"));
                foreach (var (name, to) in new (string, KurzType)[]
                {
                    ("AsByte", Types.Byte), ("AsSByte", Types.SByte), ("AsInt16", Types.Short), ("AsUInt16", Types.UShort), ("AsInt32", Types.Int),
                    ("AsUInt32", Types.UInt), ("AsInt64", Types.Long), ("AsUInt64", Types.ULong), ("AsSingle", Types.Float), ("AsDouble", Types.Double),
                })
                {
                    all.Add(new(self, name, [], new VectorType(to, bits), "as", "(the same bits, other lanes)"));
                }
            }
        }

        foreach (var lane in Lanes.Where(l => l is not PrimitiveType { Kind: Primitive.Float }))
        {
            all.Add(new("X86.Sse2", "Add", [P("left", V128(lane)), P("right", V128(lane))], V128(lane), "add", $"_mm_add_{Suffix(lane)}"));
        }

        foreach (var lane in Lanes.Where(l => l is not PrimitiveType { Kind: Primitive.Float }))
        {
            var vendor = lane is PrimitiveType { Kind: Primitive.Double } ? "_mm_loadu_pd" : "_mm_loadu_si128";
            all.Add(new("X86.Sse2", "LoadVector128", [P("address", new PointerType(lane))], V128(lane), "load", vendor));
            all.Add(new("X86.Sse2", "Store", [P("address", new PointerType(lane)), P("source", V128(lane))], Types.Void, "store", vendor.Replace("load", "store", StringComparison.Ordinal)));
        }

        foreach (var lane in new[] { Types.Int, Types.UInt })
        {
            all.Add(new("X86.Sse2", "Shuffle", [P("value", V128(lane)), P("control", Types.Byte, immediate: true)], V128(lane), "pshufd", "_mm_shuffle_epi32"));
        }

        foreach (var lane in Integers.Where(l => Types.LaneBits(l) <= 32))
        {
            all.Add(new("X86.Sse2", "CompareEqual", [P("left", V128(lane)), P("right", V128(lane))], V128(lane), "cmpeq", $"_mm_cmpeq_{Suffix(lane)}"));
        }

        foreach (var lane in Integers)
        {
            all.Add(new("X86.Sse2", "And", [P("left", V128(lane)), P("right", V128(lane))], V128(lane), "and", "_mm_and_si128"));
            all.Add(new("X86.Sse2", "Xor", [P("left", V128(lane)), P("right", V128(lane))], V128(lane), "xor", "_mm_xor_si128"));
        }

        foreach (var lane in Integers)
        {
            all.Add(new("X86.Sse2", "ShiftLeftLogical128BitLane", [P("value", V128(lane)), P("numBytes", Types.Byte, immediate: true)], V128(lane), "pslldq", "_mm_bslli_si128"));
            all.Add(new("X86.Sse2", "ShiftRightLogical128BitLane", [P("value", V128(lane)), P("numBytes", Types.Byte, immediate: true)], V128(lane), "psrldq", "_mm_bsrli_si128"));
        }

        foreach (var lane in new[] { Types.Byte, Types.SByte })
        {
            all.Add(new("X86.Sse2", "MoveMask", [P("value", V128(lane))], Types.Int, "movemask", "_mm_movemask_epi8"));
        }

        foreach (var lane in new[] { Types.Byte, Types.SByte })
        {
            all.Add(new("X86.Ssse3", "Shuffle", [P("value", V128(lane)), P("mask", V128(lane))], V128(lane), "pshufb", "_mm_shuffle_epi8"));
        }

        foreach (var lane in Integers)
        {
            all.Add(new("X86.Ssse3", "AlignRight", [P("left", V128(lane)), P("right", V128(lane)), P("mask", Types.Byte, immediate: true)], V128(lane), "palignr", "_mm_alignr_epi8"));
        }

        foreach (var lane in new[] { Types.Byte, Types.Int, Types.UInt, Types.Float })
        {
            var vendor = lane is PrimitiveType { Kind: Primitive.Float } ? "_mm_extract_ps" : lane is PrimitiveType { Kind: Primitive.Byte } ? "_mm_extract_epi8" : "_mm_extract_epi32";
            all.Add(new("X86.Sse41", "Extract", [P("value", V128(lane)), P("index", Types.Byte, immediate: true, lane: true)], lane, "extract", vendor));
        }

        foreach (var lane in new[] { Types.Short, Types.UShort })
        {
            all.Add(new("X86.Sse41", "Blend", [P("left", V128(lane)), P("right", V128(lane)), P("control", Types.Byte, immediate: true)], V128(lane), "pblendw", "_mm_blend_epi16"));
        }

        var words = V128(Types.UInt);
        all.Add(new("X86.Sha", "Sha256TwoRounds", [P("state1", words), P("state2", words), P("message", words)], words, "sha256rnds2", "_mm_sha256rnds2_epu32"));
        all.Add(new("X86.Sha", "Sha256MessageSchedule1", [P("a", words), P("b", words)], words, "sha256msg1", "_mm_sha256msg1_epu32"));
        all.Add(new("X86.Sha", "Sha256MessageSchedule2", [P("a", words), P("b", words)], words, "sha256msg2", "_mm_sha256msg2_epu32"));
        all.Add(new("X86.Sha", "Sha1FourRounds", [P("state1", words), P("state2", words), P("func", Types.Byte, immediate: true)], words, "sha1rnds4", "_mm_sha1rnds4_epu32"));
        all.Add(new("X86.Sha", "Sha1NextE", [P("a", words), P("b", words)], words, "sha1nexte", "_mm_sha1nexte_epu32"));
        all.Add(new("X86.Sha", "Sha1MessageSchedule1", [P("a", words), P("b", words)], words, "sha1msg1", "_mm_sha1msg1_epu32"));
        all.Add(new("X86.Sha", "Sha1MessageSchedule2", [P("a", words), P("b", words)], words, "sha1msg2", "_mm_sha1msg2_epu32"));

        var bytes = V128(Types.Byte);
        all.Add(new("X86.Aes", "Encrypt", [P("value", bytes), P("roundKey", bytes)], bytes, "aesenc", "_mm_aesenc_si128"));
        all.Add(new("X86.Aes", "EncryptLast", [P("value", bytes), P("roundKey", bytes)], bytes, "aesenclast", "_mm_aesenclast_si128"));
        all.Add(new("X86.Aes", "Decrypt", [P("value", bytes), P("roundKey", bytes)], bytes, "aesdec", "_mm_aesdec_si128"));
        all.Add(new("X86.Aes", "DecryptLast", [P("value", bytes), P("roundKey", bytes)], bytes, "aesdeclast", "_mm_aesdeclast_si128"));
        all.Add(new("X86.Aes", "InverseMixColumns", [P("value", bytes)], bytes, "aesimc", "_mm_aesimc_si128"));
        all.Add(new("X86.Aes", "KeygenAssist", [P("value", bytes), P("control", Types.Byte, immediate: true)], bytes, "aeskeygenassist", "_mm_aeskeygenassist_si128"));

        foreach (var lane in new[] { Types.Long, Types.ULong })
        {
            all.Add(new("X86.Pclmulqdq", "CarrylessMultiply", [P("left", V128(lane)), P("right", V128(lane)), P("control", Types.Byte, immediate: true)], V128(lane), "pclmulqdq", "_mm_clmulepi64_si128"));
        }

        foreach (var lane in Lanes)
        {
            var kind = lane is PrimitiveType { Kind: Primitive.Float or Primitive.Double } ? "f" : Types.IsSigned(lane) ? "s" : "u";
            var suffix = $"{kind}{Types.LaneBits(lane)}";
            var (vector, pointer) = (V128(lane), new PointerType(lane));
            all.Add(new("Arm.AdvSimd", "Add", [P("left", vector), P("right", vector)], vector, "add", $"vaddq_{suffix}"));
            all.Add(new("Arm.AdvSimd", "LoadVector128", [P("address", pointer)], vector, "load", $"vld1q_{suffix}"));
            all.Add(new("Arm.AdvSimd", "Store", [P("address", pointer), P("source", vector)], Types.Void, "store", $"vst1q_{suffix}"));
            // the lanes of the first operand from the one `index` names on, then the first ones of the second; C# names the two `upper` and `lower`
            all.Add(new("Arm.AdvSimd", "ExtractVector128", [P("upper", vector), P("lower", vector), P("index", Types.Byte, immediate: true, lane: true)], vector, "ext", $"vextq_{suffix}"));
        }

        // the same of vectors of 64 bits, but for those of a lane as wide as the vector, which C# has under other names or not at all
        foreach (var lane in Lanes)
        {
            var kind = lane is PrimitiveType { Kind: Primitive.Float or Primitive.Double } ? "f" : Types.IsSigned(lane) ? "s" : "u";
            var suffix = $"{kind}{Types.LaneBits(lane)}";
            var (vector, pointer) = (V64(lane), new PointerType(lane));
            all.Add(new("Arm.AdvSimd", "LoadVector64", [P("address", pointer)], vector, "load", $"vld1_{suffix}"));
            all.Add(new("Arm.AdvSimd", "Store", [P("address", pointer), P("source", vector)], Types.Void, "store", $"vst1_{suffix}"));
            if (vector.Count > 1)
            {
                all.Add(new("Arm.AdvSimd", "Add", [P("left", vector), P("right", vector)], vector, "add", $"vadd_{suffix}"));
                all.Add(new("Arm.AdvSimd", "ExtractVector64", [P("upper", vector), P("lower", vector), P("index", Types.Byte, immediate: true, lane: true)], vector, "ext", $"vext_{suffix}"));
            }
        }

        foreach (var lane in Integers)
        {
            var suffix = $"{(Types.IsSigned(lane) ? "s" : "u")}{Types.LaneBits(lane)}";
            var vector = V64(lane);
            all.Add(new("Arm.AdvSimd", "Or", [P("left", vector), P("right", vector)], vector, "or", $"vorr_{suffix}"));
            all.Add(new("Arm.AdvSimd", "And", [P("left", vector), P("right", vector)], vector, "and", $"vand_{suffix}"));
            all.Add(new("Arm.AdvSimd", "Xor", [P("left", vector), P("right", vector)], vector, "xor", $"veor_{suffix}"));
            if (vector.Count > 1)
            {
                all.Add(new("Arm.AdvSimd", "AddPairwise", [P("left", vector), P("right", vector)], vector, "addp", $"vpadd_{suffix}"));
                all.Add(new("Arm.AdvSimd", "MaxPairwise", [P("left", vector), P("right", vector)], vector, Types.IsSigned(lane) ? "smaxp" : "umaxp", $"vpmax_{suffix}"));
                all.Add(new("Arm.AdvSimd", "CompareEqual", [P("left", vector), P("right", vector)], vector, "cmpeq", $"vceq_{suffix}"));
            }

            if (Types.LaneBits(lane) > 8)
            {
                all.Add(new("Arm.AdvSimd", "ReverseElement8", [P("value", vector)], vector, "rev", $"vrev{Types.LaneBits(lane)}_{(Types.IsSigned(lane) ? "s" : "u")}8"));
            }
        }

        // between the two widths: the lower half of a vector is one of 64 bits, the upper half stays in the one of 128
        foreach (var (narrow, wide) in Widened)
        {
            var (from, to) = ($"{(Types.IsSigned(narrow) ? "s" : "u")}{Types.LaneBits(narrow)}", $"{(Types.IsSigned(wide) ? "s" : "u")}{Types.LaneBits(wide)}");
            all.Add(new("Arm.AdvSimd", "MultiplyWideningLower", [P("left", V64(narrow)), P("right", V64(narrow))], V128(wide), "mull", $"vmull_{from}"));
            all.Add(new("Arm.AdvSimd", "MultiplyWideningUpper", [P("left", V128(narrow)), P("right", V128(narrow))], V128(wide), "mull2", $"vmull_high_{from}"));
            all.Add(new("Arm.AdvSimd", "ZeroExtendWideningLower", [P("value", V64(narrow))], V128(wide), "xtl", $"vmovl_u{Types.LaneBits(narrow)}"));
            all.Add(new("Arm.AdvSimd", "ZeroExtendWideningUpper", [P("value", V128(narrow))], V128(wide), "xtl2", $"vmovl_high_u{Types.LaneBits(narrow)}"));
            all.Add(new("Arm.AdvSimd", "ExtractNarrowingLower", [P("value", V128(wide))], V64(narrow), "xtn", $"vmovn_{to}"));
            all.Add(new("Arm.AdvSimd", "ExtractNarrowingUpper", [P("lower", V64(narrow)), P("value", V128(wide))], V128(narrow), "xtn2", $"vmovn_high_{to}"));
        }

        // C# has `AddPairwise` and `MaxPairwise` of whole vectors, and `CompareEqual` of lanes of 8 bytes, in `AdvSimd.Arm64`, as `ComputeCrc32` of a
        // `ulong` further on (issue K1331)
        foreach (var lane in Integers)
        {
            var suffix = $"{(Types.IsSigned(lane) ? "s" : "u")}{Types.LaneBits(lane)}";
            all.Add(new("Arm.AdvSimd", "AddPairwise", [P("left", V128(lane)), P("right", V128(lane))], V128(lane), "addp", $"vpaddq_{suffix}"));
            all.Add(new("Arm.AdvSimd", "CompareEqual", [P("left", V128(lane)), P("right", V128(lane))], V128(lane), "cmpeq", $"vceqq_{suffix}"));
            if (Types.LaneBits(lane) < 64)
            {
                all.Add(new("Arm.AdvSimd", "MaxPairwise", [P("left", V128(lane)), P("right", V128(lane))], V128(lane), Types.IsSigned(lane) ? "smaxp" : "umaxp", $"vpmaxq_{suffix}"));
            }

            all.Add(new("Arm.AdvSimd", "Or", [P("left", V128(lane)), P("right", V128(lane))], V128(lane), "or", $"vorrq_{suffix}"));
            all.Add(new("Arm.AdvSimd", "And", [P("left", V128(lane)), P("right", V128(lane))], V128(lane), "and", $"vandq_{suffix}"));
            all.Add(new("Arm.AdvSimd", "Xor", [P("left", V128(lane)), P("right", V128(lane))], V128(lane), "xor", $"veorq_{suffix}"));
            if (Types.LaneBits(lane) > 8)
            {
                all.Add(new("Arm.AdvSimd", "ReverseElement8", [P("value", V128(lane))], V128(lane), "rev", $"vrev{Types.LaneBits(lane)}q_{(Types.IsSigned(lane) ? "s" : "u")}8"));
            }
        }

        all.Add(new("Arm.Aes", "Encrypt", [P("value", bytes), P("roundKey", bytes)], bytes, "crypto.aese", "vaeseq_u8"));
        all.Add(new("Arm.Aes", "Decrypt", [P("value", bytes), P("roundKey", bytes)], bytes, "crypto.aesd", "vaesdq_u8"));
        all.Add(new("Arm.Aes", "MixColumns", [P("value", bytes)], bytes, "crypto.aesmc", "vaesmcq_u8"));
        all.Add(new("Arm.Aes", "InverseMixColumns", [P("value", bytes)], bytes, "crypto.aesimc", "vaesimcq_u8"));
        foreach (var lane in new[] { Types.Long, Types.ULong })
        {
            all.Add(new("Arm.Aes", "PolynomialMultiplyWideningLower", [P("left", V64(lane)), P("right", V64(lane))], V128(lane), "pmull", "vmull_p64"));
            all.Add(new("Arm.Aes", "PolynomialMultiplyWideningUpper", [P("left", V128(lane)), P("right", V128(lane))], V128(lane), "pmull2", "vmull_high_p64"));
        }

        var state = V64(Types.UInt);
        all.Add(new("Arm.Sha1", "FixedRotate", [P("hash_e", state)], state, "crypto.sha1h", "vsha1h_u32"));
        all.Add(new("Arm.Sha1", "HashUpdateChoose", [P("hash_abcd", words), P("hash_e", state), P("wk", words)], words, "crypto.sha1c", "vsha1cq_u32"));
        all.Add(new("Arm.Sha1", "HashUpdateMajority", [P("hash_abcd", words), P("hash_e", state), P("wk", words)], words, "crypto.sha1m", "vsha1mq_u32"));
        all.Add(new("Arm.Sha1", "HashUpdateParity", [P("hash_abcd", words), P("hash_e", state), P("wk", words)], words, "crypto.sha1p", "vsha1pq_u32"));
        all.Add(new("Arm.Sha1", "ScheduleUpdate0", [P("w0_3", words), P("w4_7", words), P("w8_11", words)], words, "crypto.sha1su0", "vsha1su0q_u32"));
        all.Add(new("Arm.Sha1", "ScheduleUpdate1", [P("tw0_3", words), P("w12_15", words)], words, "crypto.sha1su1", "vsha1su1q_u32"));

        // C# has the ones of a `ulong` in a class of their own, `Crc32.Arm64`, since its `Crc32` serves 32-bit Arm too (R18; issue K1329)
        foreach (var (lane, letter, vendor) in new[] { (Types.Byte, "b", "b"), (Types.UShort, "h", "h"), (Types.UInt, "w", "w"), (Types.ULong, "x", "d") })
        {
            all.Add(new("Arm.Crc32", "ComputeCrc32", [P("crc", Types.UInt), P("data", lane)], Types.UInt, $"crc32{letter}", $"__crc32{vendor}"));
            all.Add(new("Arm.Crc32", "ComputeCrc32C", [P("crc", Types.UInt), P("data", lane)], Types.UInt, $"crc32c{letter}", $"__crc32c{vendor}"));
        }

        all.Add(new("Arm.Sha256", "HashUpdate1", [P("hash_abcd", words), P("hash_efgh", words), P("wk", words)], words, "crypto.sha256h", "vsha256hq_u32"));
        all.Add(new("Arm.Sha256", "HashUpdate2", [P("hash_efgh", words), P("hash_abcd", words), P("wk", words)], words, "crypto.sha256h2", "vsha256h2q_u32"));
        all.Add(new("Arm.Sha256", "ScheduleUpdate0", [P("w0_3", words), P("w4_7", words)], words, "crypto.sha256su0", "vsha256su0q_u32"));
        all.Add(new("Arm.Sha256", "ScheduleUpdate1", [P("w0_3", words), P("w8_11", words), P("w12_15", words)], words, "crypto.sha256su1", "vsha256su1q_u32"));
        return all.GroupBy(i => (i.Owner, i.Name)).ToDictionary(g => g.Key, g => (IReadOnlyList<Intrinsic>)g.ToList());
    }
}
