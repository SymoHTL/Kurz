using System.Text.RegularExpressions;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;

namespace Kurz.Compiler.Semantics;

/// <summary>
/// H15, W1: the part of <c>std/</c> that reads the types of a program, <c>Binary</c> with its errors and its functions, from the declaration of
/// <c>Binary</c> to the heading after it. It is generic code over <c>T.Kind</c>, <c>T.Fields</c> and <c>T.Cases</c>, which a checker reads in its
/// copies alone (T33), each for a type of the program: so the program's checker reads it, as the last part of the program's text, whose lines are
/// those of <c>std/</c>, and only where the program names one of the three types. Every other name of it is one of a folder of its own
/// (<see cref="Folders"/>), so that a program can take it too.
/// </summary>
internal static partial class NumberedForm
{
    /// <summary>The folder of its names, which no folder of a project is, whose path starts with its name, and no name a keyword's template has (<see cref="Parser.StdName"/>).</summary>
    private const string Home = "/std";

    /// <summary>The types of it that every file sees.</summary>
    public static IReadOnlyList<string> Names { get; } = [Owner, "BinaryError", Kind];

    /// <summary>The class of the two functions, and the <c>enum</c> of the error's kinds: what a file's own declaration of the name is told it is (V9).</summary>
    internal const string Owner = "Binary", Kind = "BinaryKind";

    [GeneratedRegex(@"^pub class Binary \{$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex Begins();

    [GeneratedRegex(@"^// ---- ", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex Heading();

    // a name behind one `.` is a member's, and one behind the `..` of a range is the class
    [GeneratedRegex(@"(?<!\w)(?<!(?<!\.)\.)Binary(?:Error|Kind)?\b", RegexOptions.CultureInvariant)]
    private static partial Regex Named();

    /// <summary>The program of <c>std/</c> without the part, which no checker reads there.</summary>
    public static ProgramSyntax Without(ProgramSyntax std)
    {
        var (first, last) = std.Source is { } text ? Lines(text) : (0, 0);
        return first == 0 ? std : std with { Statements = [.. std.Statements.Where(s => s.Line < first || s.Line > last)] };
    }

    /// <summary>The program with the part after it, where its text names one of its types; itself otherwise.</summary>
    /// <param name="program">A program whose folders are resolved.</param>
    /// <param name="std">The text of <c>std/</c>.</param>
    /// <param name="library">As in <see cref="Folders.Resolve"/>.</param>
    /// <param name="diagnostics">The errors of the program, whose texts read the part's names back.</param>
    public static ProgramSyntax Join(ProgramSyntax program, SourceText? std, Func<string, TypeDeclaration?> library, DiagnosticBag diagnostics)
    {
        if (program.Source is not { } source || std is null || source.Files.Any(f => f.Library) || !Named().IsMatch(source.Text) || Lines(std) is not (> 0 and var first, var last))
        {
            return program;
        }

        // the part on the lines it has after the program's, and its offsets with them
        var written = std.Text[std.Start(first)..(std.Start(last + 1) - 1)];
        var joined = source.With(new SourcePart(std.Name, 0, 0, 0) { FileLine = first, Folder = Home, Library = true }, written);
        var bag = new DiagnosticBag();
        var read = Parser.Parse(SourceText.FromString(std.Name, Blank(source.Text) + "\n" + written), bag, std: true);
        var part = Folders.Resolve(read, joined, bag, library);
        if (bag.HasErrors || bag.HasNotSupported)
        {
            throw new InvalidOperationException($"the part of `std/` a program is read with: {bag.Sorted[0].Message}");
        }

        var whole = program with { Statements = [.. program.Statements, .. part.Statements], Source = joined };
        var (before, folders) = (diagnostics.Shown, Folders.ShownBy(whole, joined));
        diagnostics.Shown = text => before?.Invoke(folders(text)) ?? folders(text);
        return whole;
    }

    /// <summary>The first line of the part and its last, which stands before the heading after it; zeros where the text has none, as a test's does.</summary>
    private static (int First, int Last) Lines(SourceText std)
    {
        if (Begins().Match(std.Text) is not { Success: true } begins)
        {
            return (0, 0);
        }

        var ends = Heading().Match(std.Text, begins.Index);
        return (std.LineOf(begins.Index), ends.Success ? std.LineOf(ends.Index) - 1 : std.LineCount - 1);
    }

    private static string Blank(string text) => string.Create(text.Length, text, (blank, from) =>
    {
        for (var i = 0; i < blank.Length; i++)
        {
            blank[i] = from[i] == '\n' ? '\n' : ' ';
        }
    });
}
