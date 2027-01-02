using System.Globalization;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// Q10 to Q16 (issue K1276): the queries over a table of a store in stage 1, held to this compiler by the programs of <see cref="QueryTableTests"/>.
/// Those programs are written there alone, so that a row for one compiler is a row for both.
/// </summary>
public sealed partial class SelfHostTests
{
    /// <summary>Stage 1 reads a generic function in its copies (T33), so a program that asks for no copy of the table's `pure` ones gets one of each here.</summary>
    private const string EachOnce = """
        int Used() {
            of = Inside()
            ways = TableWays(1)
            texts = [of.Goes(1), of.Comes("t", ways, 1, 2)]
            return texts.Count + (of.RefOf<User>(1) == null ? 0 : 1)
        }
        print(Used() > 0)

        """;

    /// <summary>
    /// F9, F10 (issue K1276): the queries of the tables above in another folder than the package give what they give beside it, and what the package keeps to its
    /// folder is not visible to a program that names it.
    /// </summary>
    [Fact]
    public void Stage_1_asks_the_tables_of_a_package_from_another_folder() => InPlaceOfFolders("stage1-apart", "allow raw\n", ran =>
    {
        var beside = ran("run", [("main.kz", QueryTableTests.EveryQuery)]);
        Assert.Equal((0, ""), (beside.Code, beside.Error));
        Assert.Equal(beside, ran("run", QueryTableTests.ApartFiles(QueryTableTests.EveryQuery)));
        foreach (var (files, asked) in QueryTableTests.KeptToItsFolder(stage1.Toolchain.Runtime))
        {
            var (code, _, error) = ran("check", files);
            Assert.Equal((1, string.Join('\n', asked)), (code, string.Join('\n', Toolchain.Lines(error).Where(l => l.StartsWith("main.kz:", StringComparison.Ordinal)).Select(l => string.Join(": ", l.Split(": ").Take(2))).Distinct())));
        }
    });

    /// <summary>Section 13 (issue K1276): a program in another folder than <c>kurzdb</c>, as the package stands in this repository, prints what this compiler's build of it does.</summary>
    [Fact]
    public void Stage_1_builds_a_program_in_another_folder_than_kurzdb() => RunsBeside(PackageTests.WriteBesideKurzdb, PackageTests.BesideKurzdb.Prints);

    /// <summary>F10 (issue 22): the same of a program in another folder than <c>json</c>, whose <c>Reader</c> has members named as types of the package (K7).</summary>
    [Fact]
    public void Stage_1_builds_a_program_in_another_folder_than_json() => RunsBeside(PackageTests.WriteBesideJson, PackageTests.BesideJson.Prints);

    /// <summary>Issue 22: what no document holds, a secret among it, in the words of this compiler at the call. A pointer is <c>not supported</c> as a type argument.</summary>
    [Fact]
    public void Stage_1_says_of_each_type_without_a_form_in_json_what_this_compiler_says()
    {
        var folder = Directory.CreateTempSubdirectory("kurz-stage1-json-").FullName;
        try
        {
            PackageTests.CopyPackage("json", folder);
            var programs = PackageTests.RefusedBesideJson().Where(p => !p.Program.Contains("int*", StringComparison.Ordinal)).ToList();
            Assert.True(programs.Count(p => p.Program.Contains("Secret", StringComparison.Ordinal)) >= 3 && programs.Count >= 20, $"{programs.Count} programs");
            foreach (var (program, said) in programs)
            {
                File.WriteAllText(Path.Combine(folder, "start.kz"), program);
                var (code, _, error) = Processes.Capture(stage1.Executable, ["check", .. Std, "--runtime", stage1.TestIr, folder], folder, CheckLimit);
                Assert.True(code == 1 && error.Contains(said, StringComparison.Ordinal), $"{program}{error}");
            }
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private void RunsBeside(Action<string> write, string prints)
    {
        var folder = Directory.CreateTempSubdirectory("kurz-stage1-beside-").FullName;
        try
        {
            write(folder);
            var variables = new Dictionary<string, string?> { [OperatingSystem.IsWindows() ? "LOCALAPPDATA" : "XDG_CACHE_HOME"] = Path.Combine(folder, ".cache"), ["HOME"] = "" };
            var (code, written, error) = Processes.Capture(stage1.Executable, ["run", .. Std, "--runtime", stage1.TestIr, folder], folder, BuildLimit, variables);
            Assert.True(code == 0, written + error);
            Assert.Equal(prints, written.Replace("\r\n", "\n", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Every error and every lint of the queries over a table: the same ones at the same lines in the same words, each error with the same help line.</summary>
    [Fact]
    public void Stage_1_answers_a_query_over_a_table_as_this_compiler_does()
    {
        var programs = QueryTableTests.Answered().Select((p, i) => (File: $"query-{i}.kz", Text: p + EachOnce)).ToList();
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-queries");
        try
        {
            Directory.CreateDirectory(directory);
            programs.ForEach(p => File.WriteAllText(Path.Combine(directory, p.File), p.Text));
            var (_, written, error) = Processes.Capture(stage1.Executable, ["check", .. Std, "--allow", "raw", "--runtime", stage1.TestIr, .. programs.Select(p => p.File)], directory, CheckLimit);
            Assert.Equal("", written);
            var lines = Toolchain.Lines(error);
            var said = lines.Select((l, i) => (Said: SaidIn(l), Help: i + 1 < lines.Count && lines[i + 1].StartsWith(HelpForm, StringComparison.Ordinal) ? lines[i + 1][HelpForm.Length..] : null))
                .Where(s => s.Said is not null).ToLookup(s => s.Said!.Value.File, s => (s.Said!.Value.Line, s.Said.Value.Id, s.Said.Value.Text, s.Help));

            foreach (var (file, text) in programs)
            {
                var expected = QueryTableTests.Said(text).ConvertAll(d => (d.Line, Id: d.IsNotSupported ? "not supported" : d.IsError ? d.Id : $"warning {d.Id}", Text: d.Message, d.Help));
                var found = said[file].ToList();
                Assert.True(expected.Order().SequenceEqual(found.Order()),
                    $"{file}, {string.Join(" / ", expected)}, and stage 1 says {string.Join(" / ", found)}\n{text[^Math.Min(text.Length, EachOnce.Length + 600)..^EachOnce.Length]}");
            }

            output.WriteLine($"{programs.Count} programs, {programs.Sum(p => said[p.File].Count())} errors and lints");
        }
        finally
        {
            Toolchain.Remove([directory]);
        }
    }

    /// <summary>A line of stage 1 that says something of a file, and null for a line of help or of the program.</summary>
    private static (string File, int Line, string Id, string Text)? SaidIn(string line)
    {
        var open = Regex.Match(line, NotSupportedForm);
        var match = open.Success ? open : Regex.Match(line, ErrorForm);
        if (!match.Success)
        {
            return null;
        }

        var (id, text) = (open.Success ? "not supported" : match.Groups["id"].Value, match.Groups["text"].Value);
        var end = id == "warning" ? text.IndexOf(": ", StringComparison.Ordinal) : -1; // a lint has its id behind the word
        return (match.Groups["file"].Value, int.Parse(match.Groups["line"].Value, CultureInfo.InvariantCulture),
            end < 0 ? id : $"warning {text[..end]}", end < 0 ? text : text[(end + 2)..]);
    }
}
