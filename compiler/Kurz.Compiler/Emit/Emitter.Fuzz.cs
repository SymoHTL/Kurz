using System.Globalization;
using Kurz.Compiler.Build;
using Kurz.Compiler.Semantics;

namespace Kurz.Compiler.Emit;

public sealed partial class Emitter
{
    // ---- the build of `kurz test --fuzz` (chapter 20, Y26) -------------------------------------------

    /// <summary>The first and the end of the counters, which clang's start of the program gives <c>__sanitizer_cov_8bit_counters_init</c>, and the constants of the program.</summary>
    private const string FuzzCounters = "@kz.fuzz.counters", FuzzConstants = "@kz.fuzz.constants";

    private readonly SortedSet<long> fuzzNumbers = [], fuzzStdNumbers = [];
    private readonly SortedSet<string> fuzzTexts = new(StringComparer.Ordinal), fuzzStdTexts = new(StringComparer.Ordinal);

    /// <summary>
    /// Y26: what clang's <c>-fsanitize-coverage=inline-8bit-counters</c> leaves to the program (its documentation, "SanitizerCoverage"): the
    /// function the start gives the counters to. On Windows the two symbols around the counters stand in sections of the names before and after
    /// theirs, as compiler-rt's <c>sanitizer_coverage_win_sections.cpp</c> has them, the first eight bytes long; elsewhere the linker makes
    /// them. The linker is given no runtime of a sanitizer.
    /// </summary>
    private void EmitFuzz()
    {
        module.Global($"{FuzzCounters} = internal global [2 x ptr] zeroinitializer, align 8");
        if (target == Target.Windows)
        {
            foreach (var line in (string[])[@".section .SCOV$CA,\22dw\22", ".globl __start___sancov_cntrs", ".p2align 3", "__start___sancov_cntrs:", ".quad 0", @".section .SCOV$CZ,\22dw\22", ".globl __stop___sancov_cntrs", "__stop___sancov_cntrs:", ".byte 0", ".text"])
            {
                module.Global($"module asm \"{line}\"");
            }
        }

        var saved = fn;
        fn = new IrFunction("void @__sanitizer_cov_8bit_counters_init(ptr %a0, ptr %a1)");
        fn.Emit($"store ptr %a0, ptr {FuzzCounters}");
        fn.Emit($"store ptr %a1, ptr {fn.Value($"getelementptr i8, ptr {FuzzCounters}, i64 8")}");
        fn.Return(null);
        emitted.Add(fn);
        fn = saved;
    }

    /// <summary>
    /// Y26: a constant of the code of the program or of <c>std/</c> is one the search tries as a value of an input, as go-fuzz takes the literals of a program's source: a
    /// number, a character or a text a value is compared with is practically never drawn, and no count tells the search how near it is. It costs
    /// the program nothing, where a call at each comparison (clang's <c>trace-cmp</c>) does, and an optimised build, whose comparisons hold
    /// other numbers than the source, has the same ones. 0, 1 and the empty text, which the first inputs hold, are left out, and a number with a fraction.
    /// </summary>
    private void Searched(Constant constant)
    {
        if (!fuzz || unit.Prefix.StartsWith("rt.", StringComparison.Ordinal))
        {
            return;
        }

        var (numbers, texts) = unit.Prefix == "std" ? (fuzzStdNumbers, fuzzStdTexts) : (fuzzNumbers, fuzzTexts);
        switch (constant)
        {
            case IntegerConstant { Value: var number } when !number.IsZero && !number.IsOne:
                numbers.Add(unchecked((long)(ulong)(number & ulong.MaxValue)));
                break;
            case CharConstant { Value: var point } when point > 1:
                numbers.Add(point);
                break;
            case StringConstant { Value: { Length: > 0 } text }:
                texts.Add(text);
                break;
        }
    }


    /// <summary>
    /// Y26: the constants, once every function is emitted: of the numbers the count of those of the program's own code, that of all and where
    /// they stand, its own first and then those that <c>std/</c> alone has, and the same of the texts.
    /// </summary>
    private void EmitFuzzConstants()
    {
        fuzzStdNumbers.ExceptWith(fuzzNumbers);
        fuzzStdTexts.ExceptWith(fuzzTexts);
        var numbers = fuzzNumbers.Concat(fuzzStdNumbers).Select(n => $"i64 {n.ToString(CultureInfo.InvariantCulture)}").ToList();
        var texts = fuzzTexts.Concat(fuzzStdTexts).Select(t => $"%kz.str {StringValue(t)}").ToList();
        module.Global($"{FuzzConstants}.numbers = internal constant [{Number(numbers.Count)} x i64] [{string.Join(", ", numbers)}], align 8");
        module.Global($"{FuzzConstants}.texts = internal constant [{Number(texts.Count)} x %kz.str] [{string.Join(", ", texts)}], align 8");
        module.Global($"{FuzzConstants} = internal constant {{ i64, i64, ptr, i64, i64, ptr }} {{ i64 {Number(fuzzNumbers.Count)}, i64 {Number(numbers.Count)}, ptr {FuzzConstants}.numbers, "
            + $"i64 {Number(fuzzTexts.Count)}, i64 {Number(texts.Count)}, ptr {FuzzConstants}.texts }}, align 8");
    }

    /// <summary>Y26: the search is told where the counters and the constants stand, before it starts.</summary>
    private void SayCounters()
    {
        var first = fn.Value($"load ptr, ptr {FuzzCounters}");
        var end = fn.Value($"load ptr, ptr {fn.Value($"getelementptr i8, ptr {FuzzCounters}, i64 8")}");
        fn.Emit($"call void {RuntimeFunction("FuzzCounted")}(ptr {InputState}, ptr {first}, ptr {end}, ptr {FuzzConstants})");
    }
}
