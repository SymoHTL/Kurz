using Kurz.Compiler.Build;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Emit;

/// <summary>
/// The functions on a number type (T43 to T45). One that LLVM has an exact operation for is that operation, which is a few instructions on 64-bit Arm and no call, one for a rounding, a root and a fused multiply-add;
/// on x86-64 a rounding and a fused multiply-add are one for a CPU with SSE4.1 and with FMA (R18), and a call of the C library's function of
/// that name for the baseline, exact in both (<see cref="Build.CrossLink.Mathematics"/>). What remains is Kurz code of <c>std/std.kz</c>, whose
/// functions have names that start with <c>Math</c>, and of the runtime for a <c>decimal</c>.
/// </summary>
public sealed partial class Emitter
{
    /// <summary>The numbers of <c>MidpointRounding</c>'s values, C#'s, as the library and the runtime take them.</summary>
    private const int ToEven = 0, ToZero = 2, ToNegativeInfinity = 3, ToPositiveInfinity = 4;

    /// <summary>A call of a function on a number type: its arguments, then what <see cref="MathFunction"/> names.</summary>
    private string EmitMath(CallExpression c, CallInfo info)
    {
        var form = info.Math!;
        var number = info.Target!;
        var names = form.Parameters.Split(' ');
        var mode = c.Arguments.Where((_, i) => names[info.Binding[i]] == "mode").Select(a => TypeOf(a.Value)).SingleOrDefault();
        KurzType Of(int slot) => names[slot] switch
        {
            "digits" or "n" or "bits" => Types.Int,
            "mode" => mode!,
            _ => number,
        };
        var given = Arguments(c, info, Of, _ => false, _ => null, cConvention: false, owned: false);
        var values = given.Select((a, j) => a[(Ir(Of(j)).Length + 1)..]).ToList();
        if (Types.IsDecimal(number))
        {
            return DecimalMath(form.Name, names, values, mode as EnumType, c.Line);
        }

        return Types.IsFloating(number)
            ? RealMath(form.Name, names, values, number, mode as EnumType, c.Line)
            : IntegerMath(form.Name, values, number, c.Line);
    }

    /// <summary>A call of the LLVM intrinsic <paramref name="name"/> on values of the type, which gives one of them, with <paramref name="last"/> after them.</summary>
    private string Operation(string name, KurzType type, IEnumerable<string> values, string last = "")
    {
        var ir = Ir(type);
        var full = $"@llvm.{name}.{(ir == "double" ? "f64" : ir == "float" ? "f32" : ir)}";
        var list = values.ToList();
        module.Declare($"declare {ir} {full}({string.Join(", ", list.Select(_ => ir))}{(last.Length == 0 ? "" : ", i1")})");
        return fn.Value($"call {ir} {full}({string.Join(", ", list.Select(v => $"{ir} {v}"))}{last})");
    }

    /// <summary>
    /// T18: LLVM calls the C library's <c>fmod</c> or <c>fmodf</c> for a <c>%</c> of two floating-point values. glibc has two of each since 2.38, and a linker
    /// takes the newest one of the system it runs on, so that the program would start on no older one (issue K1458). The module asks for the
    /// first of them, which every glibc of the architecture has and which gives the same remainder. A link for another machine is made against
    /// names without versions (<see cref="CrossLink"/>), where the line has no place.
    /// </summary>
    private void FirstRemainder(KurzType type)
    {
        if (target == Target.Linux && !Elsewhere)
        {
            var name = Ir(type) == "double" ? "fmod" : "fmodf";
            module.Declare($"module asm {IrModule.Quote($".symver {name}, {name}@GLIBC_{(cpu.X86 ? "2.2.5" : "2.17")}")}"); // once, as a declaration
        }
    }

    /// <summary>The actor ends with <c>invalid-input</c>, in every build, where the condition does not hold (T43, T44), by the runtime's <paramref name="refused"/>, which says what was wrong on the line under the error's.</summary>
    private void RefuseUnless(string condition, string refused, Func<string> arguments, int line)
    {
        var fail = fn.Label("refused");
        var ok = fn.Label("taken");
        fn.CondBranch(condition, ok, fail);
        fn.Block(fail);
        var given = arguments();
        fn.Emit($"call void {RuntimeFunction(refused)}({given}, {Site(line)})");
        fn.Unreachable();
        fn.Block(ok);
    }

    /// <summary>T43: the bounds of a <c>Clamp</c>, of which the low one is not above the high one.</summary>
    private void Bounded(string condition, string low, string high, KurzType type, int line) =>
        RefuseUnless(condition, "ClampRefused", () => $"%kz.str {TextOf(low, type, line)}, %kz.str {TextOf(high, type, line)}", line);

    /// <summary>T44: the digits a <c>Round</c> keeps, 0 to <paramref name="most"/>.</summary>
    private void Digits(string digits, int most, int line) =>
        RefuseUnless(fn.Value($"icmp ule i32 {digits}, {most}"), "MathRefused", () => $"i32 {most}, i64 {fn.Value($"sext i32 {digits} to i64")}", line);

    /// <summary>1, 0 or -1 as an <c>int</c>, of two answers: whether the number is above 0, and whether it is below.</summary>
    private string SignOf(string above, string below) => fn.Value($"sub i32 {fn.Value($"zext i1 {above} to i32")}, {fn.Value($"zext i1 {below} to i32")}");

    /// <summary>T43: a function of whole numbers. What leaves the type's range raises <c>overflow</c> in a test build and wraps in a release build (T4, T5).</summary>
    private string IntegerMath(string name, List<string> v, KurzType type, int line)
    {
        var ir = Ir(type);
        var width = Lower.Size(type) * 8;
        var signed = Types.IsSigned(type);
        var s = signed ? "s" : "u";
        string Magnitude(string x) => signed ? Operation("abs", type, [x], ", i1 false") : x; // of the smallest value its own bits, which read without a sign are its magnitude
        string Wide(string x) => width == 64 ? x : fn.Value($"zext {ir} {x} to i64");
        string Narrow(string x) => width == 64 ? x : fn.Value($"trunc i64 {x} to {ir}");
        string Count(string x) => width == 32 ? x : fn.Value($"{(width == 64 ? "trunc" : "zext")} {ir} {x} to i32");
        switch (name)
        {
            case "Min" or "Max":
                return Operation(s + (name == "Min" ? "min" : "max"), type, v);
            case "Clamp":
                Bounded(fn.Value($"icmp {s}le {ir} {v[1]}, {v[2]}"), v[1], v[2], type, line);
                return Operation(s + "min", type, [Operation(s + "max", type, [v[0], v[1]]), v[2]]);
            case "Abs":
                if (test)
                {
                    RaiseUnless(fn.Value($"icmp ne {ir} {v[0]}, {IntegerText(Types.Range(type).Min, type)}"), line);
                }

                return Magnitude(v[0]);
            case "Sign":
                return SignOf(fn.Value($"icmp sgt {ir} {v[0]}, 0"), fn.Value($"icmp slt {ir} {v[0]}, 0"));
            case "LeadingZeroCount" or "TrailingZeroCount":
                return Count(Operation(name == "LeadingZeroCount" ? "ctlz" : "cttz", type, v, ", i1 false")); // 0 has as many as the type has bits
            case "PopCount":
                return Count(Operation("ctpop", type, v));
            case "RotateLeft" or "RotateRight":
                var by = width == 32 ? v[1] : fn.Value($"{(width == 64 ? "sext" : "trunc")} i32 {v[1]} to {ir}"); // the count modulo the width, whose power of two every one of them divides
                return Operation(name == "RotateLeft" ? "fshl" : "fshr", type, [v[0], v[0], by]);
            case "GreatestCommonDivisor":
                {
                    var divisor = Narrow(fn.Value($"call i64 {StdFunction("MathDivisor")}(i64 {Wide(Magnitude(v[0]))}, i64 {Wide(Magnitude(v[1]))})"));
                    if (test && signed)
                    {
                        RaiseUnless(fn.Value($"icmp sge {ir} {divisor}, 0"), line); // of the smallest value and itself or 0 it is one above the largest
                    }

                    return divisor;
                }

            case "Sqrt":
                if (signed)
                {
                    RefuseUnless(fn.Value($"icmp sge {ir} {v[0]}, 0"), "MathRefused", () => $"i32 -2, i64 {(width == 64 ? v[0] : fn.Value($"sext {ir} {v[0]} to i64"))}", line);
                }

                if (width == 64)
                {
                    return fn.Value($"call i64 {StdFunction("MathRoot")}(i64 {v[0]})");
                }

                // the root of a number below 2 to the 53rd rounds to no whole number above it, so that its whole part is right
                return fn.Value($"fptoui double {Operation("sqrt", Types.Double, [fn.Value($"uitofp {ir} {v[0]} to double")])} to {ir}");
            case "Pow":
                RefuseUnless(fn.Value($"icmp sge i32 {v[1]}, 0"), "MathRefused", () => $"i32 -1, i64 {fn.Value($"sext i32 {v[1]} to i64")}", line);
                if (test)
                {
                    var most = IntegerText(Types.Range(type).Max, Types.ULong);
                    if (signed)
                    {
                        // a power below 0, of an odd exponent, reaches one further than one above
                        var negative = fn.Value($"icmp slt {ir} {v[0]}, 0");
                        var odd = fn.Value($"trunc i32 {v[1]} to i1");
                        most = fn.Value($"add i64 {most}, {fn.Value($"zext i1 {fn.Value($"and i1 {negative}, {odd}")} to i64")}");
                    }

                    RaiseUnless(fn.Value($"call i1 {StdFunction("MathPowerFits")}(i64 {Wide(Magnitude(v[0]))}, i32 {v[1]}, i64 {most})"), line);
                }

                return Narrow(fn.Value($"call i64 {StdFunction("MathPower")}(i64 {Wide(v[0])}, i32 {v[1]})")); // the low bits of a product are those of its sides' low bits
            default:
                throw new InvalidOperationException($"no function `{name}` of an integer type is emitted");
        }
    }

    /// <summary>T44, T45, and T43's functions of a <c>double</c> or a <c>float</c>. What the library calculates for a <c>float</c> it calculates as a <c>double</c>, whose rounding is the result.</summary>
    private string RealMath(string name, string[] names, List<string> v, KurzType type, EnumType? mode, int line)
    {
        var ir = Ir(type);
        var single = ir == "float";
        string Double(string x) => single ? fn.Value($"fpext float {x} to double") : x;
        string Own(string x) => single ? fn.Value($"fptrunc double {x} to float") : x;
        switch (name)
        {
            case "Min" or "Max":
                return Operation(name == "Min" ? "minimum" : "maximum", type, v); // IEEE 754's, which hands a NaN on and has -0 below 0
            case "Clamp":
                Bounded(fn.Value($"fcmp ule {ir} {v[1]}, {v[2]}"), v[1], v[2], type, line);
                var low = fn.Value($"select i1 {fn.Value($"fcmp olt {ir} {v[0]}, {v[1]}")}, {ir} {v[1]}, {ir} {v[0]}");
                return fn.Value($"select i1 {fn.Value($"fcmp ogt {ir} {low}, {v[2]}")}, {ir} {v[2]}, {ir} {low}");
            case "Sign":
                RefuseUnless(fn.Value($"fcmp ord {ir} {v[0]}, {v[0]}"), "MathRefused", () => "i32 -3, i64 0", line);
                return SignOf(fn.Value($"fcmp ogt {ir} {v[0]}, {RealText(0)}"), fn.Value($"fcmp olt {ir} {v[0]}, {RealText(0)}"));
            case "Abs":
                return Operation("fabs", type, v);
            case "CopySign":
                return Operation("copysign", type, v);
            case "Sqrt":
                return Operation("sqrt", type, v);
            case "FusedMultiplyAdd":
                return Operation("fma", type, v);
            case "Floor":
                return Operation("floor", type, v);
            case "Ceiling":
                return Operation("ceil", type, v);
            case "Truncate":
                return Operation("trunc", type, v);
            case "IsNaN":
                return fn.Value($"fcmp uno {ir} {v[0]}, {v[0]}");
            case "IsInfinity":
                return fn.Value($"fcmp oeq {ir} {Operation("fabs", type, v)}, {RealText(double.PositiveInfinity)}");
            case "IsFinite":
                return fn.Value($"fcmp olt {ir} {Operation("fabs", type, v)}, {RealText(double.PositiveInfinity)}");
            case "Round" when names.Length == 1:
                return Operation("rint", type, v); // to the nearest, half to even, the mode every program runs in
            case "Round" when names[1] == "mode":
                return Own(fn.Value($"call double {StdFunction("MathRounded")}(double {Double(v[0])}, i32 {EnumNumber(v[1], mode!)})"));
            case "Round":
                Digits(v[1], single ? 6 : 15, line);
                return fn.Value($"call {ir} {StdFunction(single ? "MathRoundedSingle" : "MathRoundedAt")}({ir} {v[0]}, i32 {v[1]}, i32 {(mode is null ? Number(ToEven) : EnumNumber(v[2], mode))})");
            default:
                return Own(fn.Value($"call double {StdFunction("Math" + name)}({string.Join(", ", v.Select(x => $"double {Double(x)}"))})"));
        }
    }

    /// <summary>T43, T44: a function of a <c>decimal</c>.</summary>
    private string DecimalMath(string name, string[] names, List<string> v, EnumType? mode, int line)
    {
        string Rounded(string digits, string how)
        {
            var (l, h) = DecimalWords(v[0]);
            var low = fn.Alloca("i64", "low");
            var high = fn.Alloca("i64", "high");
            fn.Emit($"call void {RuntimeFunction("DecimalRound")}(i64 {l}, i64 {h}, i32 {digits}, i32 {how}, ptr {low}, ptr {high})");
            return DecimalOf(fn.Value($"load i64, ptr {low}"), fn.Value($"load i64, ptr {high}"));
        }

        string Picked(string order, string one, string other) => fn.Value($"select i1 {order}, %kz.dec {one}, %kz.dec {other}");
        switch (name)
        {
            case "Min":
                return Picked(fn.Value($"icmp sle i32 {DecimalOrder(v[0], v[1])}, 0"), v[0], v[1]);
            case "Max":
                return Picked(fn.Value($"icmp sge i32 {DecimalOrder(v[0], v[1])}, 0"), v[0], v[1]);
            case "Clamp":
                Bounded(fn.Value($"icmp sle i32 {DecimalOrder(v[1], v[2])}, 0"), v[1], v[2], Types.Decimal, line);
                var least = Picked(fn.Value($"icmp slt i32 {DecimalOrder(v[0], v[1])}, 0"), v[1], v[0]);
                return Picked(fn.Value($"icmp sgt i32 {DecimalOrder(least, v[2])}, 0"), v[2], least);
            case "Abs":
                {
                    var (l, h) = DecimalWords(v[0]);
                    return DecimalOf(l, fn.Value($"and i64 {h}, {Number(long.MaxValue)}")); // the sign alone turned off, a zero's too
                }

            case "Sign":
                {
                    var (l, h) = DecimalWords(v[0]);
                    var digits = fn.Value($"or i64 {l}, {fn.Value($"and i64 {h}, 4294967295")}");
                    var some = fn.Value($"zext i1 {fn.Value($"icmp ne i64 {digits}, 0")} to i32");
                    return fn.Value($"select i1 {fn.Value($"icmp slt i64 {h}, 0")}, i32 {fn.Value($"sub i32 0, {some}")}, i32 {some}");
                }

            case "Floor":
                return Rounded("0", Number(ToNegativeInfinity));
            case "Ceiling":
                return Rounded("0", Number(ToPositiveInfinity));
            case "Truncate":
                return Rounded("0", Number(ToZero));
            case "Round" when names is [_, "mode"]:
                return Rounded("0", EnumNumber(v[1], mode!));
            case "Round" when names.Length > 1:
                Digits(v[1], 28, line);
                return Rounded(v[1], mode is null ? Number(ToEven) : EnumNumber(v[2], mode));
            case "Round":
                return Rounded("0", Number(ToEven));
            default:
                throw new InvalidOperationException($"no function `{name}` of a `decimal` is emitted");
        }
    }
}
