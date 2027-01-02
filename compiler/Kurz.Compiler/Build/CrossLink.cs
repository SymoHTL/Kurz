using System.Text;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Build;

/// <summary> A machine a program is built for, a system on an architecture, one of the four the runtime has a directory for (design record,
/// section 2), named as those directories are, <c>windows-x86-64</c>.
/// </summary>
public readonly record struct Machine(Target Target, Arch Arch)
{
    /// <summary>Every machine the runtime has a directory for, in the order of the runtime's own lists.</summary>
    public static IReadOnlyList<Machine> All { get; } = [.. Enum.GetValues<Target>().SelectMany(t => Enum.GetValues<Arch>().Select(a => new Machine(t, a)))];

    /// <summary>The machine's name, the value of <c>--target</c>.</summary>
    public string Name => $"{Runtime.Directory(Target)}-{Runtime.ArchDirectory(Arch)}";

    /// <summary>The machine as clang's <c>--target</c> names it.</summary>
    public string Triple => (Arch == Arch.Arm64 ? "aarch64" : "x86_64") + (Target == Target.Windows ? "-pc-windows-msvc" : "-unknown-linux-gnu");

    /// <summary>The baseline CPU of the machine, which a build that names no CPU is for (section 2).</summary>
    public Cpu Baseline => Arch == Arch.Arm64 ? Cpu.ArmBaseline : Cpu.Baseline;

    /// <summary>The machine of this name, null where there is none.</summary>
    public static Machine? Named(string name) => All.Where(m => m.Name == name).Select(m => (Machine?)m).FirstOrDefault();
}

/// <summary>A library of the other machine, which a build knows by its names alone: the file the program asks for where it runs, and the functions it may take from it.</summary>
public sealed record NamesLibrary(string File, IReadOnlyList<string> Names);

/// <summary> What a build for another machine, <c>kurz build --target</c>, links beside the program, with nothing but clang and the
/// <c>lld</c> of its release on the machine that builds (design record, section 2; the forms below assumed there, from the trial). The
/// functions of C the runtime calls stand in the blocks its files declare them in (R16), with the library each block names, so that no
/// library and no header of the other machine is read.
/// <list type="bullet">
/// <item>For Windows the program's own IR holds the start, a function that calls <c>main</c> and ends the process with what it returns, the
/// directory of the thread storage, and the table of the functions the program takes from the system's libraries, in the sections
/// <c>.idata$2</c> to <c>.idata$7</c> that a linker joins, with one jump for each function. What LLVM itself calls comes from
/// <c>ntdll.dll</c>, and what it calls for an operation of a <c>double</c> or a <c>float</c> from <c>ucrtbase.dll</c>, both part of every Windows since 10.</item>
/// <item>For Linux the program's IR holds the start, which calls the C library's <c>__libc_start_main</c>, and the build makes a shared
/// library for each one the program needs, that holds the names alone (<see cref="Toward"/>): the program is linked against it and finds
/// the real one where it runs.</item>
/// </list>
/// </summary>
public sealed record CrossLink(Machine Machine, string Start, IReadOnlyList<NamesLibrary> Libraries)
{
    /// <summary>The function the system enters a program for Windows at, which the linker is told.</summary>
    internal const string WindowsEntry = "kz.start";

    private static readonly Machine LinuxX64 = new(Target.Linux, Arch.X64);

    // what LLVM calls for what an IR holds, whatever the program calls: copies of memory, and the length of a text of C where a loop counts
    // one; on Windows the probe of a large frame too
    internal static readonly string[] Memory = ["memcmp", "memcpy", "memmove", "memset", "strlen", "wcslen"];

    /// <summary>The operations of the IR for which LLVM calls a function of C's mathematics on a CPU without an instruction for it, each with that function.</summary>
    internal static readonly (string Operation, string Name)[] Mathematics =
    [
        (" frem double ", "fmod"), (" frem float ", "fmodf"), ("@llvm.fma.f64(", "fma"), ("@llvm.fma.f32(", "fmaf"), ("@llvm.rint.f64(", "rint"), ("@llvm.rint.f32(", "rintf"),
        ("@llvm.trunc.f64(", "trunc"), ("@llvm.trunc.f32(", "truncf"), ("@llvm.floor.f64(", "floor"), ("@llvm.floor.f32(", "floorf"), ("@llvm.ceil.f64(", "ceil"), ("@llvm.ceil.f32(", "ceilf"),
    ];

    /// <summary> Whether a build on <paramref name="from"/> for <paramref name="to"/> is one the suite links, and so one the command
    /// offers.
    /// </summary>
    public static bool Offered(Machine from, Machine to) => from == LinuxX64 && Linked(to);

    /// <summary>Whether the start of a program for the machine is written here.</summary>
    internal static bool Linked(Machine machine) => machine.Name is "windows-x86-64" or "linux-arm64";

    // the functions of the system that the start check of a CPU calls (R18), which no use of the runtime's own declares
    private static readonly string[] CheckOnWindows = ["GetEnvironmentVariableA", "GetStdHandle", "WriteFile"];
    private static readonly string[] CheckOnLinux = ["_exit", "getenv", "write"];

    /// <summary>
    /// What the program of the IR <paramref name="ir"/>, built with <paramref name="runtime"/>, links on the runtime's machine; where
    /// <paramref name="any"/> holds, the IR is the runtime's own (<c>kurz runtime-ir</c>), and what a program of another module can call
    /// stands there too.
    /// </summary>
    internal static CrossLink Of(CheckedRuntime runtime, string ir, bool any = false)
    {
        var machine = new Machine(runtime.Target, runtime.Arch);
        if (!Linked(machine))
        {
            throw new InvalidOperationException($"no start of a program for {machine.Name}");
        }

        var declared = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var block in new[] { runtime.Sys, runtime.ArchTree, runtime.Common, runtime.Std }.SelectMany(t => t.Statements).OfType<ExternBlock>())
        {
            foreach (var f in block.Functions)
            {
                declared[f.Name] = block.Library;
            }
        }

        var names = Declared(ir);
        names.UnionWith(!any ? [] : runtime.Target == Target.Windows ? CheckOnWindows : CheckOnLinux);
        var mathematics = Mathematics.Where(m => any || ir.Contains(m.Operation, StringComparison.Ordinal)).Select(m => m.Name).ToList();
        if (runtime.Target == Target.Windows)
        {
            var taken = names.Append("ExitProcess").Select(n => (File: WindowsFile(declared.GetValueOrDefault(n) ?? "kernel32"), Name: n)) // the emitter's own calls, which no block declares, are of kernel32
                .Concat(Memory.Append("__chkstk").Select(n => (File: "ntdll.dll", Name: n)))
                .Concat(mathematics.Select(n => (File: "ucrtbase.dll", Name: n)));
            var libraries = Grouped(taken);
            return new CrossLink(machine, WindowsStart(libraries), libraries);
        }

        var forks = names.Remove("pthread_atfork"); // no function of the shared C library: its static part has it, which the start below holds
        var needed = names.Select(n => (File: LinuxFile(declared.GetValueOrDefault(n)), Name: n))
            .Concat(Memory.Append("bcmp").Append("__libc_start_main").Concat(forks ? ["__register_atfork"] : Array.Empty<string>()).Select(n => (File: LinuxFile(null), Name: n)))
            .Concat(mathematics.Select(n => (File: "libm.so.6", Name: n)));
        return new CrossLink(machine, LinuxStart(forks), Grouped(needed));
    }

    /// <summary>
    /// Gives clang as the build calls it for the other machine, for Linux with a file of names in its link for each of
    /// <see cref="Libraries"/>, made here and named after <paramref name="prefix"/>.
    /// </summary>
    internal Clang Toward(Clang clang, string prefix)
    {
        var aimed = clang.Toward(Machine, []);
        var files = new List<string>();
        foreach (var library in Machine.Target == Target.Linux ? Libraries : [])
        {
            var file = FileOfNames(library, prefix);
            aimed.NamesOnly(string.Concat(library.Names.Select(n => $"define void @{n}() {{ ret void }}\n")), library.File, file);
            files.Add(file);
        }

        return clang.Toward(Machine, files);
    }

    /// <summary>Takes away the files of names that <see cref="Toward"/> made after <paramref name="prefix"/>, where the command that made them fails.</summary>
    internal void Remove(string prefix)
    {
        foreach (var library in Machine.Target == Target.Linux ? Libraries : [])
        {
            File.Delete(FileOfNames(library, prefix));
        }
    }

    private static string FileOfNames(NamesLibrary library, string prefix) =>
        prefix + library.File[..(library.File.IndexOf(".so", StringComparison.Ordinal) + 3)];

    private static string WindowsFile(string library) => library == "synchronization" ? "api-ms-win-core-synch-l1-2-0.dll" : library + ".dll"; // the one import library whose name is not its file's

    private static string LinuxFile(string? library) => library switch
    {
        null => "libc.so.6",
        "gcc_s" => "libgcc_s.so.1",
        _ => throw new InvalidOperationException($"the file of the library `{library}` on Linux is not known"),
    };

    private static List<NamesLibrary> Grouped(IEnumerable<(string File, string Name)> taken) =>
        [.. taken.Distinct().GroupBy(t => t.File, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new NamesLibrary(g.Key, [.. g.Select(t => t.Name).Order(StringComparer.Ordinal)]))];

    /// <summary>
    /// The functions of C the IR declares, each once: its lines <c>declare</c>, but for LLVM's own and for a <c>naked</c> function's, which
    /// the module's assembly defines (R12).
    /// </summary>
    private static HashSet<string> Declared(string ir)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in ir.AsSpan().EnumerateLines())
        {
            if (line.StartsWith("declare ", StringComparison.Ordinal) && !line.StartsWith("declare dso_local ", StringComparison.Ordinal))
            {
                var name = line[(line.IndexOf('@') + 1)..];
                name = name[..name.IndexOf('(')];
                if (!name.StartsWith("llvm.", StringComparison.Ordinal))
                {
                    names.Add(name.ToString());
                }
            }
        }

        return names;
    }

    // the start calls what stands between the sections `.CRT$XCA` and `.CRT$XCZ` before `main`, as C's start does: the constructors of a module, the
    // question of the program's CPU (R18) that the compiler written in Kurz writes among them. It reads the addresses of the two from a variable, since LLVM knows each as one word
    // and could take it that no address past the first one's word is read
    private static string WindowsStart(List<NamesLibrary> libraries)
    {
        var text = new StringBuilder();
        text.Append("""
            @_tls_start = global i64 0, section ".tls"
            @_tls_end = global i64 0, section ".tls$ZZZ"
            @_tls_index = global i32 0
            @_tls_used = constant { ptr, ptr, ptr, ptr, i32, i32 } { ptr @_tls_start, ptr @_tls_end, ptr @_tls_index, ptr null, i32 0, i32 0 }, section ".rdata$T"
            @_fltused = global i32 39029
            @kz.first = constant ptr null, section ".CRT$XCA"
            @kz.last = constant ptr null, section ".CRT$XCZ"
            @kz.before = global { ptr, ptr } { ptr @kz.first, ptr @kz.last }
            define void @kz.start() uwtable {
              %first = load volatile ptr, ptr @kz.before
              %place = getelementptr { ptr, ptr }, ptr @kz.before, i64 0, i32 1
              %last = load volatile ptr, ptr %place
              br label %each
            each:
              %at = phi ptr [ %first, %0 ], [ %after, %done ]
              %all = icmp eq ptr %at, %last
              br i1 %all, label %run, label %one
            one:
              %function = load ptr, ptr %at
              %none = icmp eq ptr %function, null
              br i1 %none, label %done, label %call
            call:
              call void %function()
              br label %done
            done:
              %after = getelementptr i8, ptr %at, i64 8
              br label %each
            run:
              %code = call i32 @main(i32 0, ptr null)
              call void @ExitProcess(i32 %code)
              unreachable
            }

            """.ReplaceLineEndings("\n"));
        foreach (var (library, i) in libraries.Select((l, i) => (l, i)))
        {
            // the library's entry in the directory, then the names it asks for, the table the system writes the addresses into, its texts and the
            // jumps, in the sections of an import library: lld ends with the system's signal where it writes a PDB and `.idata$7` holds nothing
            var tag = $".Lkz.import{Number(i)}";
            Lines(text, ".section .idata$2,\"dr\"", $".rva {tag}.names", ".long 0, 0", $".rva {tag}.file", $".rva {tag}.table", ".section .idata$4,\"dr\"", $"{tag}.names:");
            Lines(text, [.. library.Names.SelectMany(n => new[] { $".rva .Lkz.name.{n}", ".long 0" }), ".quad 0", ".section .idata$5,\"dr\"", $"{tag}.table:"]);
            Lines(text, [.. library.Names.SelectMany(n => new[] { $"__imp_{n}:", $".rva .Lkz.name.{n}", ".long 0" }), ".quad 0", ".section .idata$6,\"dr\""]);
            Lines(text, [.. library.Names.SelectMany(n => new[] { ".p2align 1", $".Lkz.name.{n}:", ".short 0", $".asciz \"{n}\"" }), ".section .idata$7,\"dr\"", $"{tag}.file:", $".asciz \"{library.File}\"", ".text"]);
            Lines(text, [.. library.Names.SelectMany(n => new[] { $".globl {n}", $"{n}:", $"jmpq *__imp_{n}(%rip)" })]);
        }

        Lines(text, ".section .idata$3,\"dr\"", ".long 0, 0, 0, 0, 0"); // the entry that ends the directory
        return text.ToString();
    }

    private static string LinuxStart(bool forks)
    {
        // main, the count of the arguments and their place, no functions before and after main, the end the loader gives, the stack's end
        var text = new StringBuilder();
        Lines(text, ".text", ".globl _start", ".type _start, %function", "_start:", "mov x29, #0", "mov x30, #0", "mov x5, x0", "ldr x1, [sp]", "add x2, sp, #8", "mov x6, sp",
            "adrp x0, main", "add x0, x0, :lo12:main", "mov x3, #0", "mov x4, #0", "bl __libc_start_main", "brk #0");
        if (forks)
        {
            Lines(text, ".globl pthread_atfork", ".type pthread_atfork, %function", "pthread_atfork:", "adrp x3, __dso_handle", "add x3, x3, :lo12:__dso_handle", "b __register_atfork",
                ".data", ".globl __dso_handle", ".hidden __dso_handle", ".balign 8", "__dso_handle:", ".xword 0", ".text");
        }

        return text.ToString();
    }

    private static void Lines(StringBuilder text, params string[] lines)
    {
        foreach (var line in lines)
        {
            text.Append("module asm ").Append(IrModule.Quote(line)).Append('\n');
        }
    }

    private static string Number(int n) => n.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
