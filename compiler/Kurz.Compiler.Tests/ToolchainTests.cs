using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// Where the suite's builds keep their files: a program's IR goes to clang on its standard input and reaches no file
/// (<see cref="Builder.Build"/>), and a program's directory goes when the test that built it ends
/// (<see cref="ProgramsEndWithTheirTestAttribute"/>), so that a run of the suite keeps the programs of the tests that run at one moment;
/// a toolchain builds into a place of its own (<see cref="Place"/>), which a signal that ends the run removes, and a new toolchain
/// removes the place of a run killed outright.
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

    [Fact]
    public void A_new_toolchain_removes_the_place_a_killed_run_left_and_keeps_the_place_of_a_toolchain_that_lives()
    {
        // what a run killed outright leaves: its place, the lock file with its mark, whose lock went with the process, and a program
        // (the mark last: a toolchain another class starts meanwhile removes the place only once it is whole)
        var left = Path.Combine(Toolchain.Places, Place.Prefix + "left-by-a-killed-run");
        Directory.CreateDirectory(Path.Combine(left, "a-program"));
        File.WriteAllBytes(Path.Combine(left, "a-program", "program"), [1, 2, 3]);
        File.WriteAllText(Path.Combine(left, Place.LockName), Place.Mark);

        string made;
        using (var started = new Toolchain())
        {
            made = started.Directory;
            Assert.False(Directory.Exists(left), "a new toolchain left the place of a killed run");
            Assert.True(Directory.Exists(toolchain.Directory), "a new toolchain removed the place of a toolchain that lives"); // its lock is held
            Assert.True(Directory.Exists(made));
        }

        Assert.False(Directory.Exists(made), "a toolchain's place outlived its end");
    }
}
