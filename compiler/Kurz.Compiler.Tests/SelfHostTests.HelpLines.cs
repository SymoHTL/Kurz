using Kurz.Compiler.Build;
using Xunit;

namespace Kurz.Compiler.Tests;

public sealed partial class SelfHostTests
{
    /// <summary>
    /// N2, N9, T39 (issue K1305): stage 1 writes the help lines of each row of <see cref="HelpLineTests"/> under the errors of its program, on the lines this
    /// compiler finds them at, and no line where the row has none; and a command that builds writes them as <c>check</c> does.
    /// </summary>
    [Fact]
    public void Stage_1_writes_the_help_line_of_this_compiler_under_an_error()
    {
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-help");
        try
        {
            Directory.CreateDirectory(directory);
            var rows = HelpLineTests.All.Select((r, i) => (File: $"{i:00}.kz", r.What, r.Program, r.Help)).ToList();
            rows.ForEach(r => File.WriteAllText(Path.Combine(directory, r.File), r.Program));

            var (code, written, error) = Processes.Capture(stage1.Executable, ["check", .. Std, "--allow", "keywords", "--runtime", stage1.TestIr, .. rows.Select(r => r.File)], directory, CheckLimit);
            Assert.Equal((1, ""), (code, written));

            var said = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            var file = "";
            foreach (var line in Toolchain.Lines(error))
            {
                var helps = line.StartsWith(HelpForm, StringComparison.Ordinal);
                file = helps ? file : line.Split(':')[0];
                said.TryAdd(file, []);
                said[file].Add(helps ? line : string.Join(':', line.Split(": ")[..2]));
            }

            foreach (var (name, what, program, help) in rows)
            {
                var expected = HelpLineTests.Errors(program).Zip(help).SelectMany(e =>
                    (IEnumerable<string>)[$"{name}:{e.First.Line}:{e.First.Id}", .. e.Second is null ? (string[])[] : [HelpForm + e.Second]]).ToList();
                Assert.True(said.TryGetValue(name, out var lines) && expected.SequenceEqual(lines), $"{what}: {string.Join(" / ", expected)}, and stage 1 says {string.Join(" / ", lines ?? [])}");
            }

            var some = rows.Single(r => r.What == "three errors, the last without a help line").File;
            var (built, _, errors) = Processes.Capture(stage1.Executable, ["ir", .. Std, "--runtime", stage1.TestIr, some, "-o", "some.ll"], directory, CheckLimit);
            Assert.Equal(1, built);
            Assert.Equal(Toolchain.Lines(error).SkipWhile(l => !l.StartsWith(some, StringComparison.Ordinal)).TakeWhile(l => l.StartsWith(some, StringComparison.Ordinal) || l.StartsWith(HelpForm, StringComparison.Ordinal)), Toolchain.Lines(errors));
        }
        finally
        {
            Toolchain.Remove([directory]);
        }
    }
}
