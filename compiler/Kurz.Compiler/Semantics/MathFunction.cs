namespace Kurz.Compiler.Semantics;

/// <summary>What a function on a number type gives (T43): a value of the type, an <c>int</c>, or a <c>bool</c>.</summary>
public enum MathResult
{
    /// <summary>A value of the type the function stands on.</summary>
    Own,

    /// <summary>A count or a sign, an <c>int</c> on every type.</summary>
    Count,

    /// <summary>The answer to a question.</summary>
    Bool,
}

/// <summary>The number types a function stands on (T43).</summary>
[Flags]
public enum MathTypes
{
    /// <summary>The integer types with a sign.</summary>
    WholeWithSign = 1,

    /// <summary>The integer types without one.</summary>
    WholeWithout = 2,

    /// <summary><c>float</c> and <c>double</c>.</summary>
    Real = 4,

    /// <summary><c>decimal</c>.</summary>
    Tenths = 8,

    /// <summary>Every integer type.</summary>
    Whole = WholeWithSign | WholeWithout,

    /// <summary>The types whose values have a sign.</summary>
    WithSign = WholeWithSign | Real | Tenths,

    /// <summary>Every number type.</summary>
    Every = Whole | Real | Tenths,
}

/// <summary>
/// A function on a number type, <c>int.Max(a, b)</c> or <c>double.Sqrt(x)</c> (T43 to T45): its name, the types it stands on, the names of
/// its parameters, of which <c>digits</c>, <c>n</c> and <c>bits</c> are an <c>int</c>, <c>mode</c> is a <c>MidpointRounding</c> and every other one is a
/// value of the type, and what it gives. The compiler written in Kurz holds the same rows (<c>MathForms</c> in <c>compiler/kz/math.kz</c>).
/// </summary>
public sealed record MathFunction(string Name, MathTypes On, string Parameters, MathResult Result = MathResult.Own)
{
    /// <summary>Every function, one of several forms with a row for each.</summary>
    public static IReadOnlyList<MathFunction> All { get; } =
    [
        // T43: of every number
        new("Min", MathTypes.Every, "a b"),
        new("Max", MathTypes.Every, "a b"),
        new("Clamp", MathTypes.Every, "x low high"),
        new("Abs", MathTypes.WithSign, "x"),
        new("Sign", MathTypes.WithSign, "x", MathResult.Count),

        // T43: of a whole number
        new("Pow", MathTypes.Whole, "x n"),
        new("Sqrt", MathTypes.Whole, "x"),
        new("GreatestCommonDivisor", MathTypes.Whole, "a b"),
        new("LeadingZeroCount", MathTypes.Whole, "x", MathResult.Count),
        new("TrailingZeroCount", MathTypes.Whole, "x", MathResult.Count),
        new("PopCount", MathTypes.Whole, "x", MathResult.Count),
        new("RotateLeft", MathTypes.Whole, "x bits"),
        new("RotateRight", MathTypes.Whole, "x bits"),

        // T44: rounding, and what IEEE 754 has an operation for
        new("Floor", MathTypes.Real | MathTypes.Tenths, "x"),
        new("Ceiling", MathTypes.Real | MathTypes.Tenths, "x"),
        new("Truncate", MathTypes.Real | MathTypes.Tenths, "x"),
        new("Round", MathTypes.Real | MathTypes.Tenths, "x"),
        new("Round", MathTypes.Real | MathTypes.Tenths, "x digits"),
        new("Round", MathTypes.Real | MathTypes.Tenths, "x mode"),
        new("Round", MathTypes.Real | MathTypes.Tenths, "x digits mode"),
        new("Sqrt", MathTypes.Real, "x"),
        new("FusedMultiplyAdd", MathTypes.Real, "a b c"),
        new("CopySign", MathTypes.Real, "x sign"),
        new("IsNaN", MathTypes.Real, "x", MathResult.Bool),
        new("IsInfinity", MathTypes.Real, "x", MathResult.Bool),
        new("IsFinite", MathTypes.Real, "x", MathResult.Bool),

        // T45: what the library calculates, each `Math` and the name in std/std.kz
        new("Cbrt", MathTypes.Real, "x"),
        new("Hypot", MathTypes.Real, "x y"),
        new("Pow", MathTypes.Real, "x y"),
        new("Exp", MathTypes.Real, "x"),
        new("Exp2", MathTypes.Real, "x"),
        new("Exp10", MathTypes.Real, "x"),
        new("ExpM1", MathTypes.Real, "x"),
        new("Log", MathTypes.Real, "x"),
        new("Log2", MathTypes.Real, "x"),
        new("Log10", MathTypes.Real, "x"),
        new("LogP1", MathTypes.Real, "x"),
        new("Sin", MathTypes.Real, "x"),
        new("Cos", MathTypes.Real, "x"),
        new("Tan", MathTypes.Real, "x"),
        new("Asin", MathTypes.Real, "x"),
        new("Acos", MathTypes.Real, "x"),
        new("Atan", MathTypes.Real, "x"),
        new("Atan2", MathTypes.Real, "y x"),
        new("Sinh", MathTypes.Real, "x"),
        new("Cosh", MathTypes.Real, "x"),
        new("Tanh", MathTypes.Real, "x"),
        new("Asinh", MathTypes.Real, "x"),
        new("Acosh", MathTypes.Real, "x"),
        new("Atanh", MathTypes.Real, "x"),
    ];

    /// <summary>The types of <see cref="MathTypes"/> the number type is among.</summary>
    public static MathTypes Of(PrimitiveType type) =>
        Types.IsDecimal(type) ? MathTypes.Tenths
        : Types.IsFloating(type) ? MathTypes.Real
        : Types.IsUnsigned(type) ? MathTypes.WholeWithout
        : MathTypes.WholeWithSign;

    /// <summary>
    /// V10, T43: what to write for a member read from <c>Math</c> or <c>MathF</c>, the classes of C#'s functions, which no program has here: the function or
    /// the constant of that name on the type it stands on, on two of them where it takes every number; null for a name no type has.
    /// </summary>
    public static string? Instead(string named, string member)
    {
        var single = named == "MathF";
        var name = member == "PI" ? "Pi" : member;
        var on = Checker.Constant(name) is not null ? MathTypes.Real : All.Where(f => f.Name == name).Aggregate(default(MathTypes), (types, f) => types | f.On);
        if (!(single || named == "Math") || (on & MathTypes.Real) == 0)
        {
            return null;
        }

        var real = single ? "float" : "double";
        var every = !single && All.Any(f => f.Name == name && f.On.HasFlag(MathTypes.WithSign));
        return $"write {(every ? $"`int.{name}` or " : string.Empty)}`{real}.{name}`: the functions C# has on `{named}` stand on the type of the number (T43)";
    }

    /// <summary>The forms of the function <paramref name="name"/> on the number type, none where it has no such function.</summary>
    public static IReadOnlyList<MathFunction> Forms(PrimitiveType type, string name) => [.. All.Where(f => f.Name == name && (f.On & Of(type)) != 0)];
}
