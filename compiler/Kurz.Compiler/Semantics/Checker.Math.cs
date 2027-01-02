using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary>The functions on a number type, <c>int.Max(a, b)</c> and <c>double.Sqrt(x)</c> (T43 to T45; section 4).</summary>
public sealed partial class Checker
{
    /// <summary>
    /// A call of a function on a number type: one candidate for each form of it (<see cref="MathFunction.All"/>), whose parameters are of the
    /// type itself but for a count and a rounding, so that an argument widens and narrows as at every parameter (T23, T7) and a secret is
    /// <c>type-mismatch</c> (H8).
    /// </summary>
    private Typed CheckMath(CallExpression c, PrimitiveType number, IReadOnlyList<MathFunction> forms)
    {
        if (RefusesTypeArguments(c, $"`{number}.{forms[0].Name}`"))
        {
            return Typed.Error;
        }

        KurzType Of(string parameter) => parameter switch
        {
            "digits" or "n" or "bits" => Types.Int,
            "mode" => new EnumType(enums["MidpointRounding"]),
            _ => number,
        };
        KurzType result = forms[0].Result switch
        {
            MathResult.Count => Types.Int,
            MathResult.Bool => Types.Bool,
            _ => number,
        };
        var candidates = forms.Select(f => new Candidate
        {
            Form = $"{result} {f.Name}({string.Join(", ", f.Parameters.Split(' ').Select(p => $"{Of(p)} {p}"))})",
            Slots = [.. f.Parameters.Split(' ').Select(p => new Slot(p, Of(p), false, false, false))],
            Result = result,
        }).ToList();
        var typed = Call(candidates, c, null, out var picked);
        if (picked is not null && !typed.IsError)
        {
            var form = forms[candidates.IndexOf(picked)];
            model.RecordCall(c, new CallInfo(CallKind.Math, null, null, number, NoMap, picked.Binding, picked.Slots.Count, result) { Math = form });
        }

        return typed;
    }
}
