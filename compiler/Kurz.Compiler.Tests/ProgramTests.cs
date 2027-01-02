using System.Text;
using Kurz.Compiler.Build;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// Issue 31: the programs of <c>compiler/programs/</c>, which the tests of this suite give to the compiler as strings, each with the errors this
/// compiler finds on the line before it: <c>//// ok</c>, or <c>//// LINE ID, LINE ID</c>, and behind <c> | kz: </c> what the compiler written in
/// Kurz says where that is something else. The tests here hold the first part, the <c>test</c> blocks of <c>compiler/kz/tests-programs.kz</c> the
/// second. With <c>KURZ_PROGRAMS=write</c> in the environment each writes its part anew where it differs, and is red all the same, so that no run
/// that wrote is taken for one that held the lines. The lines behind <c>//// head</c> are no program: they stand before each one behind them, up to
/// the next <c>//// head</c>, and its errors count their lines too.
/// </summary>
public sealed class ProgramTests
{
    private const string Mark = "//// ";
    private const string OwnMark = " | kz: ";
    private const string Variable = "KURZ_PROGRAMS";

    /// <summary>The fewest programs the files hold together: a file that lost its programs is no clean run.</summary>
    private const int Floor = 12661;

    private static readonly string Folder = Path.Combine(CorpusTests.Root, "compiler", "programs");

    /// <summary>The library as x86-64 Linux has it, whatever machine runs the suite, so that a program's lines say the same on each.</summary>
    private static readonly Lazy<Checker> StdChecker = new(() => Builder.CheckRuntime(Target.Linux, Arch.X64).StdChecker);

    private sealed record Program(int Line, string Errors, string Own, string Text, string Head = "")
    {
        public bool IsHead => Errors == "head";
    }

    public static TheoryData<string> Files()
    {
        var data = new TheoryData<string>();
        foreach (var file in Directory.GetFiles(Folder).Order(StringComparer.Ordinal))
        {
            data.Add(Path.GetFileName(file));
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void Each_program_has_the_errors_its_line_names(string file)
    {
        var path = Path.Combine(Folder, file);
        var programs = Read(File.ReadAllText(path));
        var found = programs.AsParallel().AsOrdered().WithDegreeOfParallelism(Math.Min(4, Environment.ProcessorCount)).Select(p => p.IsHead ? p.Errors : Errors(p.Head + p.Text)).ToList();
        var parted = programs.Zip(found).Where(p => p.First.Errors != p.Second)
            .Select(p => $"compiler/programs/{file}:{p.First.Line}: its line says `{p.First.Errors}`, the compiler `{p.Second}`").ToList();
        if (parted.Count == 0)
        {
            return;
        }

        var told = $"{string.Join("\n", parted.Take(10))}\n{parted.Count} of {programs.Count(p => !p.IsHead)}";
        if (Environment.GetEnvironmentVariable(Variable) != "write")
        {
            Assert.Fail($"{told}; {Variable}=write in the environment writes the lines anew (compiler/README.md)");
        }

        File.WriteAllText(path, Written(programs.Zip(found, (p, now) => p with { Errors = now, Own = p.Own == p.Errors ? now : p.Own })));
        Assert.Fail($"{told}; the file is written anew: run again without {Variable}");
    }

    [Fact]
    public void The_files_hold_their_programs_and_each_has_its_test_in_the_compiler_written_in_kurz()
    {
        var files = Directory.GetFiles(Folder).Order(StringComparer.Ordinal).ToList();
        var texts = files.Select(File.ReadAllText).ToList();
        Assert.All(texts, t => Assert.Equal(t, Written(Read(t))));
        var count = texts.Sum(t => Read(t).Count(p => !p.IsHead));
        Assert.True(count >= Floor, $"{count} programs, under the floor of {Floor}");
        var tests = File.ReadAllText(Path.Combine(CorpusTests.Root, "compiler", "kz", "tests-programs.kz"));
        Assert.All(files, f => Assert.Contains($"check(Parted(\"{Path.GetFileNameWithoutExtension(f)}\") == \"\")", tests, StringComparison.Ordinal));
    }

    [Fact]
    public void A_file_is_read_as_its_programs_and_an_error_counts_once_for_a_line()
    {
        const string Held = "//// ok\nprint(1)\n//// 1 type-mismatch\nint n = \"a\"\n\nprint(n)\n//// 2 syntax | kz: 2 not supported\n\nx\n";
        var programs = Read(Held);
        Assert.Equal([new(2, "ok", "ok", "print(1)\n"), new(4, "1 type-mismatch", "1 type-mismatch", "int n = \"a\"\n\nprint(n)\n"), new(8, "2 syntax", "2 not supported", "\nx\n")], programs);
        Assert.Equal(Held, Written(programs));
        const string Headed = "//// head\nx = 1\n//// ok\nprint(x)\n//// 2 unknown-name\nprint(y)\n//// head\n//// ok\nprint(2)\n";
        Assert.Equal(new(6, "2 unknown-name", "2 unknown-name", "print(y)\n", "x = 1\n"), Read(Headed)[2]);
        Assert.Equal("", Read(Headed)[4].Head);
        Assert.Equal(Headed, Written(Read(Headed)));
        Assert.Equal("ok", Errors("print(1)\n"));
        Assert.Equal("1 unknown-name, 2 type-mismatch", Errors("print(a + b)\nint n = \"a\"\nprint(n)\n"));
        Assert.Equal("1 not supported", Errors("closed data Box<T>(T Value)\nprint(1)\n"));
        Assert.Equal("1 unknown-name", Errors("use sys\n\nprint(sys.Read())\n")); // F10: as the command, which checks nothing after it
    }

    /// <summary>The errors of a program with every grant, and the variables that nothing reads, of which the default build warns (V5), each line and id once and those of one line by their ids;
    /// <c>ok</c> without one.</summary>
    private static string Errors(string text)
    {
        var source = SourceText.FromBytes("a.kz", Encoding.UTF8.GetBytes(text), out var invalid);
        if (source is null)
        {
            return $"{invalid!.Line} {invalid.Id}";
        }

        var said = new DiagnosticBag();
        var tree = Parser.Parse(source, said);
        var named = said.HasErrors ? tree : Folders.Resolve(tree, source, said, StdChecker.Value.DeclarationOf); // F10: a file alone has no folder for a `use`
        if (!said.HasErrors)
        {
            Checker.Check(named, said, ["raw", "native", "keywords"], StdChecker.Value);
        }

        var diagnostics = said.Sorted;
        var errors = diagnostics.Where(d => d.IsError || d.Id == LintIds.UnusedVariable).Select(d => (d.Line, Id: d.Id!)).Distinct()
            .OrderBy(e => e.Line).ThenBy(e => e.Id, StringComparer.Ordinal).Select(e => $"{e.Line} {e.Id}").ToList();
        return errors.Count > 0 ? string.Join(", ", errors)
            : diagnostics.FirstOrDefault(d => d.IsNotSupported) is { } lacking ? $"{lacking.Line} not supported"
            : "ok";
    }

    private static List<Program> Read(string file)
    {
        var programs = new List<Program>();
        var lines = file.Split('\n');
        var head = "";
        for (var i = 0; i < lines.Length - 1;)
        {
            Assert.StartsWith(Mark, lines[i], StringComparison.Ordinal);
            var end = i + 1;
            while (end < lines.Length - 1 && !lines[end].StartsWith(Mark, StringComparison.Ordinal))
            {
                end++;
            }

            var said = lines[i][Mark.Length..].Split(OwnMark);
            var text = string.Concat(lines[(i + 1)..end].Select(l => l + "\n"));
            var isHead = said[0] == "head";
            programs.Add(new(i + 2, said[0], said[^1], text, isHead ? "" : head));
            head = isHead ? text : head;
            i = end;
        }

        return programs;
    }

    private static string Written(IEnumerable<Program> programs) =>
        string.Concat(programs.Select(p => $"{Mark}{p.Errors}{(p.Own == p.Errors ? "" : OwnMark + p.Own)}\n{p.Text}"));
}
