using System.Text.RegularExpressions;

namespace Kurz.Compiler.Corpus;

public enum Expectation
{
    /// <summary>The program compiles, runs and prints exactly the output lines.</summary>
    Output,

    /// <summary>The program does not compile: this error, reported on this line of the file.</summary>
    Error,

    /// <summary>The program compiles, prints the output lines, then this exception ends it on this line.</summary>
    Throws,
}

public enum BuildKind
{
    Test,
    Release,
}

/// <summary>
/// The header of a corpus case, in the shape reference/00-about.md states: the first line
/// <c>// expect: output</c>, <c>// expect: error &lt;id&gt; at &lt;line&gt;</c> or
/// <c>// expect: throws &lt;id&gt; at &lt;line&gt;</c>; then <c>// | </c> lines with what the program
/// prints (not for an error); then an optional <c>// build: test</c> or <c>// build: release</c>;
/// then an optional <c>// command: test</c>, a case that runs its program's tests under <c>kurz test</c> (Y2) in place of the program;
/// then an optional <c>// allow: raw</c>, <c>// allow: native</c> or <c>// allow: raw native</c>, with <c>keywords</c> after them or alone (J10), the
/// grants of a <c>project.kz</c> that the case's file takes; then an optional <c>// system: linux</c> or
/// <c>// system: windows</c>, the one system the case runs on; then an optional <c>// threads: 1</c>, a case whose output follows one
/// thread's order (U35), which the build gives every program, since it runs every actor on its one thread (compiler/README.md); then
/// exactly one <c>// rules: A1, B2</c> line; then an empty line; then the program. A line of a diagnostic counts from the first line of
/// the file, the header included.
/// </summary>
public sealed partial record CaseHeader(
    Expectation Expectation,
    string? ErrorId,
    int ErrorLine,
    IReadOnlyList<string> OutputLines,
    BuildKind? Build,
    IReadOnlyList<string> Grants,
    string? RunsOn,
    IReadOnlyList<string> Rules,
    string Body,
    int BodyLine)
{
    /// <summary> Y2: the case runs its program's tests, as <c>kurz test</c> does, in place of the program, by the header line <c>//
    /// command: test</c> (assumed: a reading of the build).
    /// </summary>
    public bool Tests { get; init; }

    /// <summary> Whether the header holds the line <c>// threads: 1</c>: a case whose output follows one thread's order, which the
    /// runner runs on one thread, first in, first out (U35; section 6).
    /// </summary>
    public bool OneThread { get; init; }

    [GeneratedRegex(@"^// expect: (?:(output)|(throws) ([a-z][a-z-]*) at ([0-9]{1,9})|error ([a-z][a-z-]*) at ([0-9]{1,9}))$")]
    private static partial Regex ExpectLine();

    [GeneratedRegex(@"^// build: (test|release)$")]
    private static partial Regex BuildLine();

    [GeneratedRegex(@"^// allow: (raw(?: native)?(?: keywords)?|native(?: keywords)?|keywords)$")]
    private static partial Regex AllowLine();

    [GeneratedRegex(@"^// system: (linux|windows)$")]
    private static partial Regex SystemLine();

    [GeneratedRegex(@"^// rules: [A-Z][0-9]+(?:, [A-Z][0-9]+)*$")]
    private static partial Regex RulesLine();

    /// <summary> Reads a case file's text. Null, with <paramref name="problem"/> set, when the header is not in its shape. Outside the
    /// corpus (<paramref name="corpus"/> false, a case of <c>kurz test</c>) the <c>// rules:</c> line may be left out, since a user's case
    /// shows no rule of the reference (Y13, proposed).
    /// </summary>
    public static CaseHeader? Parse(string text, out string? problem, bool corpus = true)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var expect = ExpectLine().Match(lines[0]);
        if (!expect.Success)
        {
            problem = "the first line is not `// expect: output`, `// expect: throws <id> at <line>` or `// expect: error <id> at <line>`";
            return null;
        }

        Expectation expectation;
        string? id = null;
        var errorLine = 0;
        if (expect.Groups[1].Success)
        {
            expectation = Expectation.Output;
        }
        else if (expect.Groups[2].Success)
        {
            expectation = Expectation.Throws;
            id = expect.Groups[3].Value;
            errorLine = int.Parse(expect.Groups[4].Value, System.Globalization.CultureInfo.InvariantCulture);
        }
        else
        {
            expectation = Expectation.Error;
            id = expect.Groups[5].Value;
            errorLine = int.Parse(expect.Groups[6].Value, System.Globalization.CultureInfo.InvariantCulture);
        }

        var i = 1;
        var output = new List<string>();
        while (expectation != Expectation.Error && i < lines.Length && lines[i].StartsWith("// | ", StringComparison.Ordinal))
        {
            output.Add(lines[i]["// | ".Length..]);
            i++;
        }

        BuildKind? build = null;
        if (i < lines.Length && BuildLine().Match(lines[i]) is { Success: true } buildMatch)
        {
            build = buildMatch.Groups[1].Value == "test" ? BuildKind.Test : BuildKind.Release;
            i++;
        }

        var tests = false;
        if (i < lines.Length && lines[i].StartsWith("// command:", StringComparison.Ordinal))
        {
            if (lines[i] != "// command: test")
            {
                problem = "the `// command:` line is not `// command: test`";
                return null;
            }

            tests = true;
            i++;
        }

        IReadOnlyList<string> grants = [];
        if (i < lines.Length && lines[i].StartsWith("// allow:", StringComparison.Ordinal))
        {
            var allowMatch = AllowLine().Match(lines[i]);
            if (!allowMatch.Success)
            {
                problem = "the `// allow:` line is not `// allow:` and one or more of `raw`, `native` and `keywords`, in that order";
                return null;
            }

            grants = allowMatch.Groups[1].Value.Split(' ');
            i++;
        }

        string? system = null;
        if (i < lines.Length && lines[i].StartsWith("// system:", StringComparison.Ordinal))
        {
            var systemMatch = SystemLine().Match(lines[i]);
            if (!systemMatch.Success)
            {
                problem = "the `// system:` line is not `// system: linux` or `// system: windows`";
                return null;
            }

            system = systemMatch.Groups[1].Value;
            i++;
        }

        var oneThread = false;
        if (i < lines.Length && lines[i].StartsWith("// threads:", StringComparison.Ordinal))
        {
            if (lines[i] != "// threads: 1")
            {
                problem = "the `// threads:` line is not `// threads: 1`";
                return null;
            }

            oneThread = true;
            i++;
        }

        string[] rules = [];
        if (i < lines.Length && RulesLine().IsMatch(lines[i]))
        {
            rules = lines[i]["// rules: ".Length..].Split(", ");
            i++;
        }
        else if (corpus || (i < lines.Length && lines[i].StartsWith("// rules:", StringComparison.Ordinal)))
        {
            problem = "the header does not end in one `// rules: A1, B2` line";
            return null;
        }

        if (i >= lines.Length || lines[i].Length != 0)
        {
            problem = "an empty line separates the header from the program";
            return null;
        }

        i++;
        var body = string.Join('\n', lines[i..]);
        if (body.Trim().Length == 0)
        {
            problem = "the case has no body";
            return null;
        }

        problem = null;
        return new CaseHeader(expectation, id, errorLine, output, build, grants, system, rules, body, i + 1) { Tests = tests, OneThread = oneThread };
    }
}
