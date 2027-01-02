using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>T37 (issue 67): the functions stage 1 runs while it compiles, over the programs and the rows of <see cref="ConstCallTests"/>.</summary>
public sealed partial class SelfHostTests
{
    /// <summary>
    /// Each function gives while stage 1 compiles what it gives as the program runs: the program prints each value, and the same program with a
    /// <c>const assert</c> that holds each call to the line it printed builds and prints the same.
    /// </summary>
    [Fact]
    public void What_stage_1_runs_while_it_compiles_gives_what_the_program_gives()
    {
        var prints = string.Concat(ConstCallTests.Names.Select(n => $"print(\"{n} {{{n}()}}\")\n"));
        var printed = BuiltByStage1(ConstCallTests.Functions + prints, "const-calls", stage1.Toolchain.Runtime);
        Assert.Equal("exit 0", printed[0]);
        Assert.Equal(ConstCallTests.Names.Count, printed.Count - 1);
        var held = string.Concat(ConstCallTests.Names.Zip(printed.Skip(1)).Select(p => $"const assert(\"{{{p.First}()}}\" == \"{p.Second[$"out: {p.First} ".Length..]}\", \"{p.First} is {{{p.First}()}}\")\n"));
        Assert.Equal(printed, BuiltByStage1(ConstCallTests.Functions + held + prints, "const-calls-held", stage1.Toolchain.Runtime));
    }

    /// <summary>Stage 1 says of each row what this compiler says, in the same words. One call of <c>stage1 check</c> reads them all.</summary>
    [Fact]
    public void Stage_1_names_what_cannot_run_while_the_program_compiles_as_this_compiler_does()
    {
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-const-calls");
        try
        {
            Directory.CreateDirectory(directory);
            var files = ConstCallTests.Rows.Select((_, at) => $"{at:00}.kz").ToList();
            foreach (var (file, row) in files.Zip(ConstCallTests.Rows))
            {
                File.WriteAllText(Path.Combine(directory, file), ConstCallTests.Kept + row.Program);
            }

            var (code, written, error) = Processes.Capture(stage1.Executable, ["check", .. Std, "--runtime", stage1.TestIr, .. files], directory, CheckLimit);
            Assert.Equal((1, ""), (code, written));
            var lines = Toolchain.Lines(error).Where(l => !l.StartsWith(' ')).ToList();
            var found = files.Select(f => string.Join('|', lines.Where(l => l.StartsWith($"{f}:", StringComparison.Ordinal)).Select(Told)));
            Assert.Equal(ConstCallTests.Rows.Select(r => $"{r.Program}: {r.Expected}"), ConstCallTests.Rows.Zip(found).Select(p => $"{p.First.Program}: {p.Second}"));
        }
        finally
        {
            Toolchain.Remove([directory]);
        }

        // a row's form: the line, the id, none for what a compiler does not read, and the text
        static string Told(string line) =>
            Regex.Match(line, NotSupportedForm) is { Success: true } open ? $"{open.Groups["line"].Value} : {open.Groups["text"].Value}"
            : Regex.Match(line, ErrorForm) is { Success: true } match ? $"{match.Groups["line"].Value} {match.Groups["id"].Value}: {match.Groups["text"].Value}"
            : line;
    }
}
