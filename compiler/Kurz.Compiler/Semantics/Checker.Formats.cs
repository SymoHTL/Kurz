namespace Kurz.Compiler.Semantics;

public sealed partial class Checker
{
    // ---- the format of a hole (chapter 15) -----------------------------------------------------------

    /// <summary>
    /// X13: the format after a hole's `:`, one of C#'s standard numeric formats, a letter of D, E, F, G, N, P and X in either case with a
    /// precision of 0 to 99 after it or none, read by the build (issue 626, Q4, Q-G and Q-E/I, and Q4-B, "0 to 99"); D and X take an
    /// integer, the others every number type (Q-M); a nullable number takes the format of its number, and writes <c>null</c> where it is
    /// null (Q4-D, "null, else the format").
    /// </summary>
    private void CheckFormat(string format, KurzType type, int line)
    {
        if (!IsFormat(format))
        {
            Report(ErrorIds.UnknownFormat, line, $"`{format}` is no format of a number: a format is one of the letters D, E, F, G, N, P and X, with a precision of 0 to 99 after it or none (X13)");
            return;
        }

        var number = Types.NonNull(type) is { } inner && Types.IsNumber(inner) ? inner : type;
        if (!Types.IsNumber(number))
        {
            Report(ErrorIds.FormatMismatch, line, $"a format takes a number, and {Types.A(type)} is none: the hole without its format writes its text (X13)");
            return;
        }

        if (char.ToUpperInvariant(format[0]) is 'D' or 'X' && !Types.IsInteger(number))
        {
            Report(ErrorIds.FormatMismatch, line, $"`{format[0]}` takes an integer, and {Types.A(type)} is none: `F` or `G` writes it (X13)");
        }
    }

    /// <summary>X13: whether the text is a format, a letter of the seven in either case and at most two digits after it.</summary>
    internal static bool IsFormat(string format) =>
        format.Length is >= 1 and <= 3 && "DdEeFfGgNnPpXx".Contains(format[0]) && format.Skip(1).All(char.IsAsciiDigit);
}
