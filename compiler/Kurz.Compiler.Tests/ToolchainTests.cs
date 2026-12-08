using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// Where the suite's builds keep their files: a program's IR goes to clang on its standard input and reaches no file
/// (<see cref="Builder.Build"/>), and a program's directory goes when the test that built it ends
/// (<see cref="ProgramsEndWithTheirTestAttribute"/>), so that a run of the suite keeps the programs of the tests that run at one moment.
/// </summary>
public sealed class ToolchainTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private EmittedProgram Program(string source)
    {
        var compilation = Builder.Compile(SourceText.FromString("program.kz", source), [], toolchain.Runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        return compilation.Program;
    }

    [Fact]
    public void A_build_writes_its_executable_and_no_ir_into_its_directory()
    {
        var executable = toolchain.Build(Program("print(1)\n"), "no-ir");
        var run = Toolchain.Run(executable);
        Assert.Equal((0, "1", ""), (run.Code, string.Join('\n', run.Output), run.Error));
        var files = Directory.GetFiles(Path.GetDirectoryName(executable)!).Select(f => Path.GetFileName(f)).ToList();
        Assert.Contains(Path.GetFileName(executable), files); // the listing is the build's
        Assert.DoesNotContain(files, f => f.EndsWith(".ll", StringComparison.Ordinal));
    }

    [Fact]
    public void A_program_s_directory_goes_when_the_test_that_built_it_ends()
    {
        // the assembly's attribute gave this test its list, and a build of the test goes on it
        var outer = Toolchain.Built.Value;
        Assert.NotNull(outer);
        var program = Program("print(2)\n");
        var own = Path.GetDirectoryName(toolchain.Build(program, "this-test"))!;
        Assert.Contains(own, outer);

        // a test's end, as the attribute runs it around a test: the program's directory is there before it, and goes with it
        var method = typeof(ToolchainTests).GetMethod(nameof(A_program_s_directory_goes_when_the_test_that_built_it_ends))!;
        var attribute = new ProgramsEndWithTheirTestAttribute();
        try
        {
            attribute.Before(method);
            var executable = toolchain.Build(program, "ends-with-its-test");
            Assert.Equal(0, Toolchain.Run(executable).Code);
            Assert.True(File.Exists(executable));
            attribute.After(method);
            Assert.False(Directory.Exists(Path.GetDirectoryName(executable)), "the directory of a program outlived the test that built it");
        }
        finally
        {
            Toolchain.Built.Value = outer;
        }
    }
}
