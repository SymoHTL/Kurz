using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// Where the suite's builds keep their files: a program's IR goes to clang on its standard input and reaches no file
/// (<see cref="Builder.Build"/>), and a program's directory goes when the test that built it ends
/// (<see cref="ProgramsEndWithTheirTestAttribute"/>), so that a run of the suite keeps the programs of the tests that run at one moment;
/// a toolchain builds into a place of its own (<see cref="Place"/>), in a directory of the account's own, which a signal that ends the
/// run removes once the builds under way ended, and a new toolchain removes the place of a run killed outright.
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
    public void A_program_s_directory_goes_where_its_file_is_held_for_a_moment()
    {
        // Windows refuses to remove a file that is held open, as it can hold the file of a program that has just ended; Linux removes it
        var directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"kurz-held-{Guid.NewGuid():N}")).FullName;
        using var held = new FileStream(Path.Combine(directory, "program"), FileMode.Create, FileAccess.Write, FileShare.None);
        // on a thread of its own: `Remove` tries for a second, and a timer's call can wait longer than that for a thread of the pool, which other tests hold
        var removing = new Thread(() => Toolchain.Remove([directory]));
        removing.Start();
        Thread.Sleep(200);
        held.Dispose();
        removing.Join();
        Assert.False(Directory.Exists(directory));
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

    [Fact]
    public void A_signal_waits_for_a_build_under_way_so_that_no_build_makes_the_removed_place_again()
    {
        // a signal that comes after a build found the run not stopped: its removal of the place waits for the build to end, and then
        // takes the build's directory too, where a removal at once would leave the build to make the place again, with no lock file
        var program = Program("print(3)\n");
        string made;
        using (var started = new Toolchain())
        {
            made = started.Directory;
            var stop = new Thread(started.Stop); // the handler runs on a thread of its own, as .NET runs a signal's
            started.Building = () =>
            {
                stop.Start();
                Assert.False(stop.Join(TimeSpan.FromSeconds(1)), "the signal's removal did not wait for the build under way");
            };
            started.Build(program, "under-way");
            Assert.True(stop.Join(TimeSpan.FromMinutes(1)));
            Assert.False(Directory.Exists(made), "a build made the place again after the signal's removal");
            Assert.Throws<InvalidOperationException>(() => started.Build(program, "after-the-signal"));
        }

        Assert.False(Directory.Exists(made));
    }

    [Fact]
    public void The_directory_of_the_places_is_the_account_s_own()
    {
        if (!OperatingSystem.IsLinux())
        {
            return; // the temp path of Windows is the account's own
        }

        // the number of the account in the name, and a directory of its own that other accounts cannot enter
        var places = Toolchain.Places;
        Assert.Matches("^kurz-tests-[0-9]+$", Path.GetFileName(places));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(places));
        const int Directory = 0x4000;
        Assert.Null(Toolchain.PlacesRefusal(places, 1000, Directory | 0x1C0, 1000));
        Assert.Contains("belongs to the account 0 and not to this one, 1000", Toolchain.PlacesRefusal(places, 0, Directory | 0x1C0, 1000));
        Assert.Contains("is no directory", Toolchain.PlacesRefusal(places, 1000, 0xA000 | 0x1FF, 1000)); // a link
        Assert.Contains("(mode 755)", Toolchain.PlacesRefusal(places, 1000, Directory | 0x1ED, 1000));
        Assert.Contains("(mode 701)", Toolchain.PlacesRefusal(places, 1000, Directory | 0x1C1, 1000));
    }
}
