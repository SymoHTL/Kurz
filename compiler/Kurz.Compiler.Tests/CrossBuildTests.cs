using System.Globalization;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Text;
using Xunit;
using Machine = Kurz.Compiler.Build.Machine;

namespace Kurz.Compiler.Tests;

/// <summary> <c>kurz build --target</c>, a build for another machine than the one that builds (design record, section 2): what it refuses and what
/// it says there; on x86-64 Linux, that each machine it builds for gets a program of its own format that asks for the libraries of that system
/// alone; and on each of those machines, that a program linked in that way runs there as any other does, and that the system's libraries hold
/// every function such a link takes. No machine of the suite both links for another and runs what it linked, so a program built on one and carried
/// to the other is held by the two halves together.
/// </summary>
public sealed partial class CrossBuildTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private static readonly Machine Here = new(Builder.HostTarget ?? throw new InvalidOperationException("the runtime has no directory for this system"), Builder.HostArch);

    /// <summary>
    /// A program that uses each part of a link by hand: the storage of threads and the waits of the scheduler, a socket, a file, the
    /// operations of a <c>double</c> and a <c>float</c> that LLVM calls the C library for, and an error that ends the program.
    /// </summary>
    internal const string Text = """
        actor Worker(int start) {
            mut int total = start

            pub int Add(int n) {
                total = total + n
                return total
            }

            pub int Read(List<int> xs, int i) => xs[i]
        }

        double Value(string s) => double.Parse(s) else { ParseError => 0.0 }

        void | IoError Echo() {
            listener = TcpListener.Bind("127.0.0.1:0")
            client = TcpStream.Connect("127.0.0.1:{listener.Port}")
            server = listener.Accept()
            client.Write("hello".Bytes)
            client.ShutdownWrite()
            mut got = Bytes()
            mut more = 1
            while more > 0 {
                more = server.Read(mut got, 100)
            }

            print(got.Count)
        }

        rest = Value("7.5") % Value("2.0")
        narrow = float(Value("7.5")) % float(Value("2.0"))
        print("{rest} {narrow} {Value("2.675"):F2}")
        w = spawn Worker(1)
        parallel {
            one = w.Add(3)
            two = w.Add(4)
        }
        print(w.Add(2))
        print(attempt { w.Read([1, 2], 5) } else { Crashed c => -1 })
        Environment.Sleep(5ms)
        Echo() else { IoError x => print("{x}") }
        print(File.Exists("no such file") else { IoError => true })
        print(one + two > 0)
        print(w.Read([1, 2], 5))
        """;

    internal static readonly string[] Printed = ["1.5 1.5 2.67", "10", "-1", "5", "false", "true"];

    private static (int Code, string Output, string Error) Run(Func<ClangSearch> find, params string[] arguments)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        return (Command.Run(arguments, output, error, find), output.ToString(), error.ToString());
    }

    private static ClangSearch Unasked() => throw new InvalidOperationException("the search for a clang ran");

    /// <summary>
    /// A name that is no machine's, and a machine this one builds no program for, are refused before a clang is looked for and before the source is
    /// read, which is not there; <c>runtime-ir</c> refuses them with the same words.
    /// </summary>
    [Fact]
    public void A_machine_the_command_does_not_build_for_is_refused_before_anything_is_read()
    {
        var unknown = "error: no target named `windows`\n  note: the targets are linux-x86-64, linux-arm64, windows-x86-64 and windows-arm64\n  help: name one of them, or leave --target out for this machine\n";
        Assert.Equal((1, "", unknown), Run(Unasked, "build", "--target", "windows", "missing.kz"));
        var directory = Directory.CreateTempSubdirectory("kurz-cross-").FullName;
        try
        {
            string[] runtime = ["runtime-ir", "-o", Path.Combine(directory, "rt.ll"), "--object", Path.Combine(directory, "rt.o"), "--target"];
            Assert.Equal((1, "", unknown), Run(Unasked, [.. runtime, "windows"]));
            foreach (var to in Machine.All.Where(m => m != Here && !CrossLink.Offered(Here, m)))
            {
                var refused = $"error: not supported: a build for {to.Name} on {Here.Name}\n  note: linux-x86-64 alone builds for another machine, for windows-x86-64 and for linux-arm64\n  help: build on a machine that is {to.Name}\n";
                Assert.Equal((1, "", refused), Run(Unasked, "build", "--target", to.Name, "missing.kz"));
                Assert.Equal((1, "", refused), Run(Unasked, [.. runtime, to.Name]));
            }

            Assert.Empty(Directory.GetFiles(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }

        var x64 = new Machine(Target.Linux, Arch.X64);
        Assert.Equal(["linux-arm64", "windows-x86-64"], Machine.All.Where(m => CrossLink.Offered(x64, m)).Select(m => m.Name)); // the pairs the note names, each linked below
        Assert.Empty(Machine.All.Where(m => m != x64).SelectMany(from => Machine.All.Where(to => CrossLink.Offered(from, to))));
    }

    /// <summary>
    /// On x86-64 Linux a clang that finds no linker for the other machine is refused, before the source is read, with the package that has it. The
    /// clang is the system's <c>echo</c>, which answers the question for a program's path with the words of the question.
    /// </summary>
    [Fact]
    public void A_clang_without_the_linker_of_its_release_is_refused_with_the_package_that_has_it()
    {
        if (Here.Name != "linux-x86-64")
        {
            return; // no other machine builds for another one
        }

        var directory = Directory.CreateTempSubdirectory("kurz-cross-").FullName;
        try
        {
            var clang = Path.Combine(directory, "clang-23");
            File.CreateSymbolicLink(clang, "/bin/echo");
            ClangSearch Find() => Clang.Find(directory, null, windows: false, _ => new Processes.BoundedRun(0, "clang version 23.1.4\n", string.Empty, true, string.Empty));
            foreach (var (name, linker) in new[] { ("windows-x86-64", "lld-link"), ("linux-arm64", "ld.lld") })
            {
                Assert.Equal(
                    (1, "", $"error: this machine cannot link for {name}\n  note: the clang found, {clang}, finds no {linker}, the linker of its release\n  help: install the linker of LLVM 23, the package lld-23 on Debian and Ubuntu\n"),
                    Run(Find, "build", "--target", name, "missing.kz"));
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// The linker that clang finds is asked for its release: one of another release, which the path holds where the pinned one is not installed, is
    /// refused as a missing one is, and one of the pinned release, whatever a distribution writes in front, is taken, so that the source is read next.
    /// </summary>
    [Theory]
    [InlineData("LLD 22.1.8 (compatible with GNU linkers)", "error: this machine cannot link for linux-arm64")]
    [InlineData("Ubuntu LLD 23.1.8 (compatible with GNU linkers)", "error: the source cannot be read")]
    public void A_linker_of_another_release_is_refused_as_a_missing_one(string release, string refusal)
    {
        if (OperatingSystem.IsWindows() || Here.Name != "linux-x86-64")
        {
            return; // no other machine builds for another one
        }

        var directory = Directory.CreateTempSubdirectory("kurz-cross-").FullName;
        try
        {
            var linker = Path.Combine(directory, "linker");
            foreach (var (name, line) in new[] { ("linker", release), ("clang-23", linker) })
            {
                var written = Path.Combine(directory, "script");
                File.WriteAllText(written, $"#!/bin/sh\necho '{line}'\n");
                File.SetUnixFileMode(written, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                Assert.Equal((0, "", ""), Processes.Capture("cp", [written, Path.Combine(directory, name)], null, TimeSpan.FromSeconds(30))); // a file this process wrote does not start beside a fork
            }

            ClangSearch Find() => Clang.Find(directory, null, windows: false, _ => new Processes.BoundedRun(0, "clang version 23.1.4\n", string.Empty, true, string.Empty));
            var (code, output, error) = Run(Find, "build", "--target", "linux-arm64", Path.Combine(directory, "missing.kz"));
            Assert.Equal((1, "", refusal), (code, output, error.Split('\n')[0]));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// A runtime for another machine whose text cannot be written, its name being longer than a file's can be, leaves neither the object nor the
    /// libraries of names beside it. The control: the same command with a shorter name leaves the text, the object and the three libraries.
    /// </summary>
    [Fact]
    public void A_runtime_for_another_machine_that_cannot_be_written_leaves_no_file()
    {
        if (Here.Name != "linux-x86-64")
        {
            return; // no other machine builds for another one
        }

        var directory = Directory.CreateTempSubdirectory("kurz-cross-").FullName;
        try
        {
            var made = Path.Combine(directory, "rt.o");
            string[] Words(string text) => ["runtime-ir", "-o", Path.Combine(directory, text), "--object", made, "--target", "linux-arm64"];
            var (code, output, error) = CommandTests.Kurz(Words(new string('n', 300)));
            Assert.Equal((1, "", "error: the IR cannot be written"), (code, output, error.Split('\n')[0].TrimEnd()));
            Assert.Empty(Directory.GetFiles(directory));
            Assert.Equal((0, "", ""), CommandTests.Kurz(Words("rt.ll")));
            Assert.Equal(["rt.ll", "rt.o", "rt.o.libc.so", "rt.o.libgcc_s.so", "rt.o.libm.so"], Directory.GetFiles(directory).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// <c>--cpu</c> names a CPU of the other machine there, and <c>native</c>, the CPU of the machine that builds, is refused for another architecture and
    /// taken for the same one.
    /// </summary>
    [Fact]
    public void The_CPU_of_a_build_for_another_machine_is_one_of_that_machine()
    {
        if (Here.Name != "linux-x86-64")
        {
            return; // no other machine builds for another one
        }

        var directory = Directory.CreateTempSubdirectory("kurz-cross-").FullName;
        try
        {
            var source = Path.Combine(directory, "one.kz");
            File.WriteAllText(source, "print(1)\n");
            Assert.Equal((1, "", "error: a build for linux-arm64 cannot be for the CPU `native`\n  note: it is the CPU of the machine that builds, an x86-64 one\n  help: name a CPU of linux-arm64, or leave --cpu out\n"),
                CommandTests.Kurz("build", "--target", "linux-arm64", "--cpu", "native", source));
            var (code, output, error) = CommandTests.Kurz("build", "--target", "linux-arm64", "--cpu", "haswell", source);
            Assert.Equal((1, ""), (code, output));
            Assert.Contains("knows no 64-bit Arm CPU named `haswell`\n  note: `clang --target=aarch64-unknown-linux-gnu --print-supported-cpus` lists the ones it knows\n  help: name one of those\n", error, StringComparison.Ordinal);
            Assert.Single(Directory.GetFiles(directory));
            Assert.Equal((0, "", ""), CommandTests.Kurz("build", "--target", "linux-arm64", "--cpu", "generic", source));
            Assert.Equal((0, "", ""), CommandTests.Kurz("build", "--target", "windows-x86-64", "--cpu", "native", source));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// The name of the machine that builds gives the build without the option: the same program, byte for byte, beside the source under its own name.
    /// </summary>
    [Fact]
    public void The_name_of_this_machine_gives_the_build_without_the_option()
    {
        var directory = Directory.CreateTempSubdirectory("kurz-cross-").FullName;
        try
        {
            var source = Path.Combine(directory, "own.kz");
            File.WriteAllText(source, "print(1)\n");
            var executable = Path.Combine(directory, OperatingSystem.IsWindows() ? "own.exe" : "own");
            Assert.Equal((0, "", ""), CommandTests.Kurz("build", "--release", source));
            var plain = Unstamped(executable);
            File.Delete(executable);
            Assert.Equal((0, "", ""), CommandTests.Kurz("build", "--release", "--target", Here.Name, source));
            Assert.True(plain.AsSpan().SequenceEqual(Unstamped(executable)), "the two programs differ");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// The bytes of the program at <paramref name="path"/>, on Windows without the time of its link, which the linker writes into the file's
    /// header, 8 bytes behind the sign the word at 60 leads to, and again where it writes a table of its own.
    /// </summary>
    private static byte[] Unstamped(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (OperatingSystem.IsWindows())
        {
            var stamp = bytes.AsSpan(BitConverter.ToInt32(bytes, 60) + 8, 4).ToArray();
            Assert.Contains(stamp, b => b != 0);
            for (var at = bytes.AsSpan().IndexOf(stamp); at >= 0; at = bytes.AsSpan().IndexOf(stamp))
            {
                bytes.AsSpan(at, 4).Clear();
            }
        }

        return bytes;
    }

    /// <summary>
    /// A block of C functions of the program's own is <c>not supported</c> for another machine, at its line, and built for this one (R16): nothing on
    /// this machine says which library of the other one holds them.
    /// </summary>
    [Fact]
    public void A_block_of_C_functions_is_not_supported_for_another_machine()
    {
        const string text = "x = 1\nextern \"C\" {\n    int abs(int n)\n}\n\nraw {\n    print(abs(x))\n}\n";
        var source = SourceText.FromString("program.kz", text);
        Assert.Empty(Builder.Compile(source, ["raw", "native"], toolchain.Runtime, testBuild: true).Diagnostics.Sorted);
        var to = Machine.Named("windows-x86-64") ?? throw new InvalidOperationException("no such machine");
        var compilation = Builder.Compile(source, ["raw", "native"], Builder.CheckRuntime(to.Target, to.Arch) with { Elsewhere = true }, testBuild: true, cpu: () => to.Baseline);
        Assert.Null(compilation.Program);
        Assert.Equal(["program.kz:2: not supported: a block of C functions in a program for another machine, since nothing on this one says whether its libraries have them (R16)"],
            compilation.Diagnostics.Sorted.Select(d => d.At(source)));
    }

    /// <summary>
    /// On x86-64 Linux the command links the program for each machine it offers, in a test build and in a release build, beside the source under
    /// the name that system gives a program: a file of that processor which asks for the libraries of that system and no other, on Windows
    /// with its line tables in a PDB beside it in a test build. The other options of <c>build</c> hold with it, and a folder's program stands in the folder
    /// under that system's name too. It needs <c>lld</c> of the pinned release beside clang, and is red without it.
    /// </summary>
    [Theory]
    [InlineData("windows-x86-64", false)]
    [InlineData("windows-x86-64", true)]
    [InlineData("linux-arm64", false)]
    [InlineData("linux-arm64", true)]
    public void A_program_is_linked_for_another_machine_with_clang_and_lld_alone(string target, bool release)
    {
        if (Here.Name != "linux-x86-64")
        {
            return; // no other machine builds for another one
        }

        var directory = Directory.CreateTempSubdirectory("kurz-cross-").FullName;
        try
        {
            var source = Path.Combine(directory, "program.kz");
            File.WriteAllText(source, Text);
            Assert.Equal((0, "", ""), CommandTests.Kurz(["build", .. release ? ["--release"] : Array.Empty<string>(), "--target", target, source]));
            var windows = target == "windows-x86-64";
            string[] made = windows ? release ? ["program.exe", "program.kz"] : ["program.exe", "program.kz", "program.pdb"] : ["program", "program.kz"];
            Assert.Equal(made, Directory.GetFiles(directory).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal));
            var program = Path.Combine(directory, made[0]);
            if (windows)
            {
                var (machine, imports) = Imports(program);
                Assert.Equal(System.Reflection.PortableExecutable.Machine.Amd64, machine);
                Assert.Equal(["api-ms-win-core-synch-l1-2-0.dll", "kernel32.dll", "ntdll.dll", "ucrtbase.dll", "ws2_32.dll"], imports.Select(i => i.File));
                Assert.Contains("ExitProcess", imports.Single(i => i.File == "kernel32.dll").Names);
                Assert.Contains("connect", imports.Single(i => i.File == "ws2_32.dll").Names);
                Assert.Equal(["fmod", "fmodf"], imports.Single(i => i.File == "ucrtbase.dll").Names);
            }
            else
            {
                Assert.Equal((183, "/lib/ld-linux-aarch64.so.1", "libc.so.6 libgcc_s.so.1 libm.so.6"), Needed(program)); // EM_AARCH64
            }

            var folder = Directory.CreateDirectory(Path.Combine(directory, "shop")).FullName;
            File.WriteAllText(Path.Combine(folder, "project.kz"), string.Empty);
            File.WriteAllText(Path.Combine(folder, "main.kz"), "print(1)\n");
            var (code, times, error) = CommandTests.Kurz(["build", .. release ? ["--release"] : Array.Empty<string>(), "--timings", "--allocator", "counted", "--fine-timers", "--target", target, folder]);
            Assert.Equal((0, ""), (code, error));
            Assert.NotEqual("", times);
            Assert.True(File.Exists(Path.Combine(folder, windows ? "shop.exe" : "shop")), "no program stands in the folder");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>The glibc 2.N a program built for Linux starts on, and on every one after it (design record, section 2, issue K1458).</summary>
    internal const int OldestC = 34;

    /// <summary>The newest glibc 2.N whose version the file of a program of Linux names beside one of the functions it asks for.</summary>
    internal static int NewestOfC(string program) =>
        GlibcVersion().Matches(Encoding.Latin1.GetString(File.ReadAllBytes(program))).Max(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));

    [GeneratedRegex(@"GLIBC_2\.([0-9]+)")]
    private static partial Regex GlibcVersion();

    /// <summary>The functions of glibc that a remainder calls, which have a second version since 2.38.</summary>
    private static readonly string[] Remainders = ["fmod", "fmodf"];

    /// <summary>
    /// T18, issue K1458: a program for the machine's own Linux names the first <c>fmod</c> and <c>fmodf</c> of glibc for its remainders, since a linker
    /// takes the second ones, of 2.38, where the machine has them; a program for Windows and one linked against names without versions
    /// do not. Built whole and in parts, whose every part that has a remainder calls one, the program asks for no glibc after
    /// <see cref="OldestC"/> and prints what it prints anywhere.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_program_with_remainders_starts_on_an_older_C_library(bool release)
    {
        foreach (var (target, arch, elsewhere, version) in new[]
        {
            (Target.Linux, Arch.X64, false, "2.2.5"),
            (Target.Linux, Arch.Arm64, false, "2.17"),
            (Target.Linux, Arch.Arm64, true, null),
            (Target.Windows, Arch.X64, false, null),
        })
        {
            var runtime = Builder.CheckRuntime(target, arch) with { Elsewhere = elsewhere };
            var ir = Builder.Compile(SourceText.FromString("program.kz", Text), [], runtime, !release, cpu: () => arch == Arch.X64 ? Cpu.Baseline : Cpu.ArmBaseline).Program!.Ir;
            string[] named = version is null ? [] : [.. Remainders.Select(n => $"module asm \".symver {n}, {n}@GLIBC_{version}\"")];
            Assert.Equal(named, Toolchain.Lines(ir.ReplaceLineEndings("\n")).Where(l => l.Contains(".symver", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
            Assert.Contains(" frem double ", ir, StringComparison.Ordinal);
        }

        if (!OperatingSystem.IsLinux())
        {
            return; // the versions are those of a program of Linux
        }

        var program = Builder.Compile(SourceText.FromString("program.kz", Text), [], toolchain.Runtime, testBuild: !release).Program!;
        foreach (var part in release ? new[] { IrParts.Size } : [IrParts.Size, program.Ir.Length / 3]) // a release build is one part whatever its size
        {
            var folder = Directory.CreateDirectory(Path.Combine(toolchain.Directory, $"older-{release}-{part}")).FullName;
            var executable = Path.Combine(folder, "program");
            Builder.Build(program, toolchain.Clang, folder, executable, 1, null, part: part);
            Assert.Equal(OldestC, NewestOfC(executable));
            var run = Toolchain.Run(executable, "0", "4");
            Assert.Equal(["exit 1", .. Printed], [$"exit {run.Code}", .. run.Output]);
        }
    }

    /// <summary>
    /// Section 2, issue K1458: no function of C that the runtime or `std/` declares, and none that LLVM calls by itself, has a version after
    /// <see cref="OldestC"/> in the glibc of this machine, but for the two whose first version the module names: a program that calls another one
    /// would start on no older system.
    /// </summary>
    [Fact]
    public void Every_C_function_of_the_runtime_is_one_of_the_oldest_C_library_a_program_starts_on()
    {
        if (!OperatingSystem.IsLinux())
        {
            return; // the versions are those of a program of Linux
        }

        var program = Command.Harness(toolchain.Runtime, testBuild: true).Program!;
        var declared = Toolchain.Lines(program.Ir).Where(l => l.StartsWith("declare ", StringComparison.Ordinal)).Select(l => l[(l.IndexOf('@', StringComparison.Ordinal) + 1)..l.IndexOf('(', StringComparison.Ordinal)])
            .Where(n => !n.StartsWith("llvm.", StringComparison.Ordinal)).ToList();
        Assert.InRange(declared.Count, 80, int.MaxValue);
        var called = CrossLink.Memory.Append("bcmp").Concat(CrossLink.Mathematics.Select(m => m.Name)).Except(declared).Except(["fmod", "fmodf"]).ToList();
        string Naming(IEnumerable<string> names, IEnumerable<string> undeclared) =>
            string.Concat(undeclared.Select(n => $"declare void @{n}()\n")) + $"@every = global [{names.Count()} x ptr] [{string.Join(", ", names.Select(n => $"ptr @{n}"))}]\n" + "@llvm.used = appending global [1 x ptr] [ptr @every], section \"llvm.metadata\"\n";
        var every = toolchain.Build(program with { Ir = program.Ir + "\n" + Naming([.. declared, .. called], called) }, "every");
        Assert.Equal(OldestC, NewestOfC(every));
    }

    /// <summary>
    /// On a machine another one builds for, the program linked as that one links it, with the start, the names and the options of a build for another
    /// machine, prints what the program of a build without the option prints, and ends with its error line and its code.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_program_linked_so_runs_on_its_machine_as_any_other(bool release)
    {
        var source = SourceText.FromString("program.kz", Text);
        List<string> Ran(CheckedRuntime runtime, string name)
        {
            var program = Builder.Compile(source, [], runtime, testBuild: !release).Program ?? throw new InvalidOperationException("the program is refused");
            var run = Toolchain.Run(toolchain.Build(program, $"{name}-{(release ? "release" : "test")}"), "0", "4");
            return [$"exit {run.Code}", .. run.Output, run.Error.TrimEnd().Split('\n')[^1].TrimEnd()];
        }

        string[] expected = ["exit 1", .. Printed, "error: callee-crashed at program.kz:43"];
        Assert.Equal(expected, Ran(toolchain.Runtime, "plain"));
        if (CrossLink.Linked(Here))
        {
            Assert.Equal(expected, Ran(toolchain.Runtime with { Elsewhere = true }, "aimed"));
        }
    }

    /// <summary>
    /// A program for another machine is one call of clang whatever its size, beside the calls that make the files of names its link takes on Linux:
    /// the text that names its libraries is the assembler's and stands in the module once, and the call that links names the machine. A program of
    /// this machine is compiled in parts at the same size, the control.
    /// </summary>
    [Fact]
    public void A_program_for_another_machine_is_compiled_in_one_part_whatever_its_size()
    {
        if (!CrossLink.Linked(Here))
        {
            return; // no machine builds a program for this one
        }

        List<string> Built(CheckedRuntime runtime, string name)
        {
            var program = Builder.Compile(SourceText.FromString("program.kz", Text), [], runtime, testBuild: true).Program!;
            var folder = Directory.CreateDirectory(Path.Combine(toolchain.Directory, name)).FullName;
            var executable = Path.Combine(folder, OperatingSystem.IsWindows() ? "program.exe" : "program");
            var calls = 0;
            Builder.Build(program, toolchain.Clang.Watched(a => Interlocked.Add(ref calls, a.Contains("-shared") ? 0 : 1)), folder, executable, 1, null, part: program.Ir.Length / 3); // a few parts: Windows starts no command of more than 32767 characters, and the link names each part's object
            var run = Toolchain.Run(executable, "0", "4");
            return [calls == 1 ? "one call" : "more calls", $"exit {run.Code}", .. run.Output];
        }

        Assert.Equal(["more calls", "exit 1", .. Printed], Built(toolchain.Runtime, "parts"));
        Assert.Equal(["one call", "exit 1", .. Printed], Built(toolchain.Runtime with { Elsewhere = true }, "whole"));
    }

    /// <summary>
    /// The start of a program linked as one from another machine is runs the constructors of its module before <c>main</c>, as C's own start does: the
    /// compiler written in Kurz asks the machine for the sets of a CPU (R18) in one. The constructor here ends the program before it prints.
    /// </summary>
    [Fact]
    public void The_start_of_a_program_linked_so_runs_what_its_module_asks_for_before_main()
    {
        if (!CrossLink.Linked(Here))
        {
            return; // no machine builds a program for this one
        }

        var program = Builder.Compile(SourceText.FromString("program.kz", "print(1)\n"), [], toolchain.Runtime with { Elsewhere = true }, testBuild: true).Program!;
        var first = Toolchain.Run(toolchain.Build(program, "constructed-not"));
        Assert.Equal((0, "1", ""), (first.Code, string.Join('\n', first.Output), first.Error)); // the control
        var ends = $"define void @ends() {{\n  call void @{(OperatingSystem.IsWindows() ? "ExitProcess" : "_exit")}(i32 7)\n  ret void\n}}\n" + $"@llvm.global_ctors = appending global [1 x {{ i32, ptr, ptr }}] [{{ i32, ptr, ptr }} {{ i32 65535, ptr @ends, ptr null }}]\n";
        var ended = Toolchain.Run(toolchain.Build(program with { Ir = program.Ir + "\n" + ends }, "constructed"));
        Assert.Equal((7, "", ""), (ended.Code, string.Join('\n', ended.Output), ended.Error));
    }

    /// <summary>
    /// Every function a link for another machine can take, the ones of the whole runtime, of a program's start and of LLVM, stands in the file the link
    /// names for it, asked on that machine itself: the program would not start without one of them.
    /// </summary>
    [Fact]
    public void The_libraries_of_a_machine_hold_every_function_a_link_for_it_takes()
    {
        foreach (var machine in Machine.All.Where(CrossLink.Linked))
        {
            var runtime = Builder.CheckRuntime(machine.Target, machine.Arch);
            var program = Builder.Compile(SourceText.FromString("runtime-ir", Command.RuntimeHarness), [], runtime, testBuild: false, cpu: () => machine.Baseline, libraryCalls: true).Program!;
            var libraries = CrossLink.Of(runtime, program.Ir, any: true).Libraries;
            Assert.InRange(libraries.Sum(l => l.Names.Count), 80, int.MaxValue);
            Assert.All(libraries, l => Assert.Equal(l.Names.Distinct(StringComparer.Ordinal), l.Names));
            if (machine != Here)
            {
                continue; // that machine's own run of this test asks its libraries
            }

            var missing = new List<string>();
            foreach (var library in libraries)
            {
                var handle = NativeLibrary.Load(library.File);
                missing.AddRange(library.Names.Where(n => !NativeLibrary.TryGetExport(handle, n, out _)).Select(n => $"{library.File} {n}"));
                NativeLibrary.Free(handle);
            }

            Assert.Empty(missing);
        }
    }

    /// <summary>
    /// Each operation of a <c>double</c> or a <c>float</c> that either compiler writes by its name, for which LLVM calls a function no IR declares, has that
    /// function in a link for another machine, by the two compilers' lists: one more in the emitters is red here, where a program with it would end in an
    /// undefined name of the linker.
    /// </summary>
    [Fact]
    public void Every_operation_LLVM_calls_a_function_for_has_that_function_in_a_link()
    {
        var emitters = Directory.GetFiles(Path.Combine(CorpusTests.Root, "compiler", "Kurz.Compiler", "Emit"), "*.cs");
        var own = Directory.GetFiles(Path.Combine(CorpusTests.Root, "compiler", "kz"), "*.kz").Where(f => !Path.GetFileName(f).StartsWith("tests", StringComparison.Ordinal)).ToList();
        Assert.True(emitters.Length > 20 && own.Count > 20, $"{emitters.Length} and {own.Count} files");
        foreach (var files in new IEnumerable<string>[] { emitters, own })
        {
            var written = files.SelectMany(f => Regex.Matches(File.ReadAllText(f), @"@llvm\.[a-z0-9.]+\.(?:f16|f32|f64)\(").Select(m => m.Value)).Distinct().Order(StringComparer.Ordinal);
            Assert.Equal(["@llvm.fma.f64(", "@llvm.rint.f64(", "@llvm.trunc.f64("], written);
        }

        // the functions on a `double` or a `float` that are one operation (T44), whose names the table of the compiler written in Kurz gives: each of the two
        // types is on the list but for those that LLVM writes as instructions on both processors
        var table = Regex.Match(File.ReadAllText(Path.Combine(CorpusTests.Root, "compiler", "kz", "math.kz")).ReplaceLineEndings("\n"), @"^string MathOperation\(string id, int count\) => match id \{\n(.+?)^\}", RegexOptions.Multiline | RegexOptions.Singleline);
        var operations = Regex.Matches(table.Groups[1].Value, "\"([a-z]+)\"").Select(m => m.Groups[1].Value).ToHashSet();
        string[] instructions = ["copysign", "fabs", "maximum", "minimum", "sqrt"];
        Assert.Subset(operations, instructions.ToHashSet());
        var called = operations.Except(instructions).SelectMany(o => new[] { $"@llvm.{o}.f64(", $"@llvm.{o}.f32(" });
        Assert.Equal(called.Concat([" frem double ", " frem float "]).Order(StringComparer.Ordinal), CrossLink.Mathematics.Select(m => m.Operation).Order(StringComparer.Ordinal));
        var names = string.Join(", ", CrossLink.Mathematics.Select(m => $"\"{m.Name}\"").Order(StringComparer.Ordinal));
        Assert.Contains($"for name in [{names}]", File.ReadAllText(Path.Combine(CorpusTests.Root, "compiler", "kz", "cross.kz")), StringComparison.Ordinal);
    }

    /// <summary>The processor of a program for Windows and the functions it asks for, by the library each entry of its directory of imports names, both in the order the file has them.</summary>
    internal static (System.Reflection.PortableExecutable.Machine Machine, List<NamesLibrary> Imports) Imports(string path)
    {
        using var reader = new PEReader(File.OpenRead(path));
        string Name(int address)
        {
            var data = reader.GetSectionData(address).GetReader();
            var length = data.IndexOf(0);
            return Encoding.ASCII.GetString(data.ReadBytes(length));
        }

        var found = new List<NamesLibrary>();
        var headers = reader.PEHeaders;
        var entries = reader.GetSectionData(headers.PEHeader!.ImportTableDirectory.RelativeVirtualAddress).GetReader();
        while (true)
        {
            // an entry: the table of the names, a time and a forwarder, the library's name and the table the system fills; one of zeros ends them
            var (names, _, _, file, _) = (entries.ReadInt32(), entries.ReadInt32(), entries.ReadInt32(), entries.ReadInt32(), entries.ReadInt32());
            if (file == 0)
            {
                return (headers.CoffHeader.Machine, found);
            }

            var table = reader.GetSectionData(names).GetReader();
            var functions = new List<string>();
            for (var at = table.ReadInt64(); at != 0; at = table.ReadInt64())
            {
                functions.Add(Name((int)at + 2)); // behind the hint
            }

            found.Add(new NamesLibrary(Name(file), functions));
        }
    }

    /// <summary>The processor of a program for Linux, the loader it names and the libraries it asks for, from the program headers of the ELF file.</summary>
    internal static (int Machine, string Loader, string Needed) Needed(string path)
    {
        var bytes = File.ReadAllBytes(path);
        long At(int offset) => BitConverter.ToInt64(bytes, offset);
        string Name(long offset) => Encoding.ASCII.GetString(bytes, (int)offset, Array.IndexOf(bytes, (byte)0, (int)offset) - (int)offset);
        var headers = Enumerable.Range(0, BitConverter.ToUInt16(bytes, 0x38)).Select(i => (int)At(0x20) + (i * BitConverter.ToUInt16(bytes, 0x36)))
            .Select(h => (Type: BitConverter.ToInt32(bytes, h), Offset: At(h + 8), Address: At(h + 16), Size: At(h + 32))).ToList();
        var (_, dynamic, _, size) = headers.Single(h => h.Type == 2);
        var entries = Enumerable.Range(0, (int)size / 16).Select(i => (Tag: At((int)dynamic + (i * 16)), Value: At((int)dynamic + (i * 16) + 8))).TakeWhile(e => e.Tag != 0).ToList();
        var strings = entries.Single(e => e.Tag == 5).Value;
        var held = headers.Single(h => h.Type == 1 && strings >= h.Address && strings < h.Address + h.Size); // the segment the names stand in
        return (BitConverter.ToUInt16(bytes, 18), Name(headers.Single(h => h.Type == 3).Offset),
            string.Join(' ', entries.Where(e => e.Tag == 1).Select(e => Name(strings - held.Address + held.Offset + e.Value)).Order(StringComparer.Ordinal)));
    }
}
