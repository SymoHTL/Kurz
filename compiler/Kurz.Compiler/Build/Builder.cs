using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;

namespace Kurz.Compiler.Build;

/// <summary>What the compiler made of a program: its IR and the libraries it links when it accepted it, else the diagnostics that refused it.</summary>
public sealed record Compilation(DiagnosticBag Diagnostics, EmittedProgram? Program)
{
    /// <summary>Whether the program was accepted: the front end and the checker found no error, and nothing in it is <c>not supported</c>.</summary>
    public bool Accepted => Program is not null;

    /// <summary>Y4: the build of <c>kurz test</c> of a program the checker accepted with no test, which gets no IR and no diagnostic.</summary>
    public bool NoTest { get; init; }

    /// <summary>F5, F10: the build of a folder the checker accepted, none of whose files has top-level code, where a program would start: no IR and no diagnostic.</summary>
    public bool NoStart { get; init; }

    /// <summary>J16, K3: the lines of <c>kurz build --report</c> of a program the compiler accepted, one for each cache it declares (<see cref="Builder.CacheReport"/>).</summary>
    public IReadOnlyList<string> Report { get; init; } = [];
}

/// <summary>
/// A build of one program, from its source to an executable: the parser, the checker and the emitter in turn, the runtime of the
/// target emitted into the same module, then the pinned clang on the IR, which links the program with the C library as the platform
/// links it (design record, section 2). The target is the machine that builds (section 2).
/// </summary>
public static partial class Builder
{
    /// <summary>
    /// The target of the machine that builds, or null on a system the runtime has no directory for, and on a machine that is not
    /// 64-bit: the emitter lays a pointer out in 8 bytes, and the runtime declares C's <c>size_t</c> as a <c>long</c>.
    /// </summary>
    public static Target? HostTarget => TargetFor(RuntimeInformation.OSArchitecture, OperatingSystem.IsWindows(), OperatingSystem.IsLinux());

    /// <summary>The baseline CPU of the machine that builds, which a build that names no CPU is for (section 2): x86-64's, or 64-bit Arm's.</summary>
    public static Cpu HostCpu => RuntimeInformation.OSArchitecture == Architecture.Arm64 ? Cpu.ArmBaseline : Cpu.Baseline;

    /// <summary>
    /// The architecture of the machine that builds, whose directory of the runtime a build reads into <c>sys</c> (section 2):
    /// 64-bit Arm on such a machine, x86-64 on every other, as <see cref="HostCpu"/> reads it.
    /// </summary>
    public static Arch HostArch => RuntimeInformation.OSArchitecture == Architecture.Arm64 ? Arch.Arm64 : Arch.X64;

    /// <summary>The target of a machine of this architecture and system, as <see cref="HostTarget"/> reads it.</summary>
    internal static Target? TargetFor(Architecture architecture, bool windows, bool linux) =>
        architecture is not (Architecture.X64 or Architecture.Arm64) ? null
        : windows ? Target.Windows
        : linux ? Target.Linux
        : null;

    /// <summary>
    /// The runtime checked for <paramref name="target"/>. A runtime the checker refuses is a defect of the compiler, which the suite's
    /// check of every target holds, so it is thrown and not reported against the program.
    /// </summary>
    public static CheckedRuntime CheckRuntime(Target target) => CheckRuntime(target, HostArch);

    /// <summary>The runtime checked for <paramref name="target"/> on <paramref name="arch"/>, as above.</summary>
    public static CheckedRuntime CheckRuntime(Target target, Arch arch)
    {
        var errors = new List<string>();
        var runtime = Runtime.Check(target, arch, errors);
        return errors.Count == 0
            ? runtime
            : throw new InvalidOperationException($"the runtime for {Runtime.Directory(target)}/{Runtime.ArchDirectory(arch)} does not check:\n{string.Join('\n', errors)}");
    }

    /// <summary>
    /// Reads, checks and emits the program, with the grants of <paramref name="grants"/> (R7, R16) and the runtime given, and with the
    /// line tables in a release build where <paramref name="lines"/> asks for them (<c>--lines</c>), for the CPU <paramref name="cpu"/>
    /// gives once the checker accepted the program, the machine's baseline where it is null (section 2). A program the front end or the
    /// checker refuses, and one that uses what the checker or the emitter does not read, gets no IR, and the diagnostics say why; where
    /// <paramref name="cpu"/> gives null, it wrote why itself, and the program gets no IR either. Where <paramref name="tests"/> holds, the
    /// build is <c>kurz test</c>'s, which runs the program's tests in place of its top-level code (Y2), and a program with no test gets no
    /// IR (<see cref="Compilation.NoTest"/>; Y4). The draws of that build and the order of its actors follow from <paramref name="seed"/>,
    /// but for an <paramref name="ordered"/> build, the corpus runner's of a case marked <c>// threads: 1</c>, whose ready actors run first
    /// in, first out (Y11, chapter 0); in every other build <paramref name="seed"/> and <paramref name="ordered"/> change nothing.
    /// Where <paramref name="fineTimers"/> holds (<c>kurz build --fine-timers</c>), a program built for Windows asks the system for the
    /// finest period of its timer at its start, and a build for another target is the build without it (section 6). Where
    /// <paramref name="libraryCalls"/> holds, the module also holds <see cref="Emitter.LibraryCalls"/> (<c>kurz runtime-ir</c>). The checker reads
    /// what <paramref name="change"/> gives for the program, where it is given (Y21). Where <paramref name="coverage"/> holds, the program counts
    /// what of it runs, and where <paramref name="fuzz"/> holds it is built for <c>--fuzz</c> (Y26).
    /// </summary>
    public static Compilation Compile(SourceText source, IReadOnlyCollection<string> grants, CheckedRuntime runtime, bool testBuild, bool lines = false, Func<Cpu?>? cpu = null, bool tests = false, ulong seed = 0, bool ordered = false, bool fineTimers = false, bool libraryCalls = false, Func<ProgramSyntax, ProgramSyntax>? change = null, bool coverage = false, bool fuzz = false)
    {
        ArgumentNullException.ThrowIfNull(source);
        var diagnostics = new DiagnosticBag();
        var tree = Parser.Parse(source, diagnostics);
        if (diagnostics.HasErrors)
        {
            return new Compilation(diagnostics, null);
        }

        tree = change?.Invoke(tree) ?? tree;
        if (source.Sample is { } sample)
        {
            tree = DocSamples.AsTest(tree, sample, source.Files[^1].FirstLine, diagnostics); // Y19: the sample is the program's one test
            if (diagnostics.HasErrors)
            {
                return new Compilation(diagnostics, null);
            }
        }

        var resolved = Folders.Resolve(tree, source, diagnostics, runtime.StdChecker.DeclarationOf); // F10: the names of the project's folders
        if (!ReferenceEquals(resolved, tree) && (diagnostics.HasErrors || diagnostics.HasNotSupported)) // without folders the checker has its say beside what the parser does not read
        {
            return new Compilation(diagnostics, null);
        }

        tree = resolved;
        var checker = Checker.Check(tree, diagnostics, grants, runtime.StdChecker, release: !testBuild); // W1: the file sees the types of std/ the prelude names
        foreach (var block in runtime.Elsewhere ? tree.Statements.OfType<ExternBlock>() : [])
        {
            diagnostics.NotSupported(block.Line, "a block of C functions in a program for another machine, since nothing on this one says whether its libraries have them (R16)");
        }
        if (diagnostics.HasErrors || diagnostics.HasNotSupported)
        {
            return new Compilation(diagnostics, null);
        }

        if (tests && checker.Model.Tests.Count == 0)
        {
            return new Compilation(diagnostics, null) { NoTest = true };
        }

        if (!tests && source.Folder && !tree.Statements.Any(Checker.IsTopLevelCode))
        {
            return new Compilation(diagnostics, null) { NoStart = true };
        }

        if ((cpu ?? (() => HostCpu))() is not { } named)
        {
            return new Compilation(diagnostics, null);
        }

        var snapshots = tests ? Snapshots.Of(checker.Model, source) : null;
        var counted = coverage ? Coverage.Of(tree, source, checker.Model.Answered) : null;
        var program = Emitted(checker.Read, checker);
        if (tests && program is not null && checker.Swaps.Count > 0)
        {
            var swaps = checker.Swaps.Select(s => s.Tests.All(t => t.Skip is not null) ? null : Emitted(s.Tree, s.Checker)).ToList();
            program = diagnostics.HasErrors || diagnostics.HasNotSupported ? null : program with
            {
                Tests = [.. program.Tests.Select(t => t with { Program = SetOf(checker.Model.Tests[int.Parse(t.Index.Split('.')[0], CultureInfo.InvariantCulture)]) })],
                Swaps = swaps,
            };
        }

        if (runtime.Elsewhere && program is not null)
        {
            var link = CrossLink.Of(runtime, program.Ir);
            program = program with { Ir = program.Ir + link.Start, CrossLink = link };
        }

        return new Compilation(diagnostics, program) { Report = CacheReport(checker.Model, source) };

        EmittedProgram? Emitted(ProgramSyntax read, Checker by) =>
            Emitter.Emit(read, by, runtime, source.Name, testBuild, diagnostics, lines, named, tests, seed, ordered, fineTimers, libraryCalls, snapshots, counted?.Again(), fuzz);

        // Y9: the number of the program that runs the test, 0 for the one with the real types
        int SetOf(TestDeclaration test) => checker.Swaps.Index().FirstOrDefault(s => s.Item.Tests.Contains(test), (Index: -1, Item: null!)).Index + 1;
    }

    /// <summary>
    /// Y9: the executable of a program of <c>kurz test</c>: <paramref name="executable"/> for the one with the real types, 0, and for the one
    /// of a set of <c>mock</c>s the file beside it with its number, <c>program-mock1</c> beside <c>program</c>.
    /// </summary>
    internal static string ExecutableOf(string executable, int program) => program == 0 ? executable
        : Path.Combine(Path.GetDirectoryName(executable) ?? string.Empty, string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileNameWithoutExtension(executable)}-mock{program}{Path.GetExtension(executable)}"));

    /// <summary> J16: a line for each cache the program declares, in the order of the file, with the types of its keys and its values, its
    /// bound and that a hit copies the value, <c>cache users (line 3): key int, value User, bound 5000 entries; a hit copies the value</c>,
    /// and <c>bound computed at start</c> for a bound the program's start computes (record section 9; assumed: the line's form).
    /// </summary>
    internal static IReadOnlyList<string> CacheReport(SemanticModel model, SourceText source) => model.Caches.Select(c => string.Create(CultureInfo.InvariantCulture,
        $"cache {c.Name} ({source.Lined(c.Line)}): key {c.Key}, value {c.Value}, {(c.Declaration.Max is not { } max ? $"bound {Checker.DefaultCacheBound} entries"
            : Checker.ConstantCacheBound(model, max) ? $"bound {((IntegerConstant)model.TypeOf(max).Constant!).Value} entries"
            : "bound computed at start")}; a hit copies the value")).ToList();

    /// <summary> Hands the IR to clang on its standard input, so that it reaches no file: a run of the compiler's tests builds over a thousand
    /// programs, and their IR was 88% of the bytes their directories kept. Clang builds the executable at <paramref name="outputPath"/>, and a
    /// build whose <c>asm</c> clang refuses writes what it assembles into the working directory. Where clang refuses inline assembly, its text
    /// names no line of the program, not even the <c>!srcloc</c> Rust's compiler puts on the call (clang 23 on IR), so the program's
    /// <c>asm</c>s are assembled together without the rest of the program, beside a label for each symbol its IR defines (<see
    /// cref="Definitions"/>), in the order LLVM meets them, the order of the code its code generator writes, in one file as across files: in a
    /// test build as the compiler writes them (<see cref="EmittedProgram.Asms"/>), in a release build an <c>asm</c> statement's copy once for
    /// each call the code generator holds once it placed the blocks, in its order, read by the mark on each call, the build's mechanism, which
    /// R11 marks assumed (<see cref="Held"/>); each with those before it that clang took, and each one whose addition clang refuses is the
    /// compile error <c>asm-refused</c> at its line, a line named once for each message clang refuses its copies with, the first it gives for
    /// a copy without the place in the template it names, as Rust's compiler reports identical diagnostics once (R11, assumed there), an <see
    /// cref="AsmRefusedException"/> that names them in that order (R11, R12, for the error at the line of the <c>asm</c>, for the order, for
    /// the line named in a release build, the one LLVM refuses): one clang refuses alone, a <c>naked</c> function's whose label is a symbol of
    /// the program among them, of two <c>naked</c> functions that define one label the second LLVM meets, whose label clang refuses beside the
    /// first's, where Rust's compiler, which gives a naked function's assembly no <c>!srcloc</c>, names neither, and in a release build a copy
    /// after the first of a call the optimiser or the code generator copied whose text defines again a symbol that a copy clang took defines
    /// and that the assembler takes one definition of, a label or a symbol of <c>.equiv</c>, and not one that defines it by <c>.set</c> or
    /// <c>=</c> or as a local label, which the assembler takes again. Where none is refused so, the failure stays clang's. Where <paramref
    /// name="split"/> holds, the build of <c>kurz build --timings</c>, clang is called twice, and each call is timed in its row (<see
    /// cref="Timings"/>): the IR, on its standard input, to an object in the working directory, which goes with that directory, then the link;
    /// without it, clang is called once (section 2). A program that is compiled in parts (<see cref="IrParts"/>) has a call for each part and
    /// one that links, with the flag and without it.
    /// </summary>
    public static void Build(EmittedProgram program, Clang clang, string workingDirectory, string outputPath, bool split = false)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(clang);
        Build(program, clang, workingDirectory, outputPath, 1, null, split);
    }

    /// <summary> As above, and Y9: builds the program of each set of <c>mock</c>s that a test <paramref name="picks"/> picks runs in, every test
    /// where it is null, beside the first (<see cref="ExecutableOf"/>), the first in <paramref name="workingDirectory"/> and each other one in a
    /// directory beside its executable, named after it with <c>.build</c> at its end. A test build of a program larger than <paramref name="part"/>
    /// is compiled in parts, a call of clang for each, and linked by one more (<see cref="IrParts"/>; section 2). At most <paramref name="jobs"/>
    /// clangs run at one moment, whatever they compile. No command names <paramref name="part"/>: the suite gives a smaller one, so that a small
    /// program is built in parts too.
    /// </summary>
    internal static void Build(EmittedProgram program, Clang clang, string workingDirectory, string outputPath, int jobs, Func<TestEntry, bool>? picks, bool split = false, int part = IrParts.Size)
    {
        var sets = program.Swaps.Index().Where(s => s.Item is not null && program.Tests.Any(t => t.Program == s.Index + 1 && t.Skip is null && (picks?.Invoke(t) ?? true)));
        List<(EmittedProgram Program, string Directory, string Path)> builds = [(program, workingDirectory, outputPath)];
        builds.AddRange(sets.Select(s => (s.Item!, ExecutableOf(outputPath, s.Index + 1) + ".build", ExecutableOf(outputPath, s.Index + 1))));
        var compiled = new List<Action>();
        var linked = new List<Action>();
        foreach (var (made, directory, path) in builds)
        {
            IReadOnlyList<Func<string>> parts;
            using (Timings.In(Phase.Emit))
            {
                parts = InParts(made) ? IrParts.Of(made.Ir, part) : [];
            }

            if (parts.Count < 2)
            {
                compiled.Add(() => BuildOne(made, clang, directory, path, split));
                continue;
            }

            Directory.CreateDirectory(directory);
            var objects = parts.Select((_, i) => Path.Combine(directory, string.Create(CultureInfo.InvariantCulture, $"program{i}{(OperatingSystem.IsWindows() ? ".obj" : ".o")}"))).ToList();
            compiled.AddRange(parts.Select((text, i) => (Action)(() => clang.Compile(text(), objects[i], made.Release, made.Lines, made.CpuFlag, counts: made.Counts))));
            linked.Add(() => clang.Link(objects, path, made.Libraries, made.Lines, made.Counts));
        }

        if (linked.Count == 0 && compiled is [var only])
        {
            only(); // on this thread, whose build `--timings` times
            return;
        }

        using (Timings.In(Phase.Compile))
        {
            All(compiled, jobs);
        }

        using (Timings.In(Phase.Link))
        {
            All(linked, jobs);
        }
    }

    /// <summary> Whether a program can be compiled in parts: a test build, since a release build hands LLVM the whole program to optimise at once,
    /// and one that holds no <c>asm</c> of its own, whose labels and names reach across one module, so that parts would build a program that one
    /// module refuses (section 2). A program for another machine is one module too, since the text that links it is the assembler's (<see
    /// cref="CrossLink"/>).
    /// </summary>
    private static bool InParts(EmittedProgram program) => !program.Release && program.Asms.Count == 0 && program.CrossLink is null;

    /// <summary>Runs the calls, at most <paramref name="jobs"/> at a time, and none more once one failed; the failure of the first in order that did.</summary>
    private static void All(List<Action> calls, int jobs)
    {
        var failed = false;
        var ends = TestRunner.Dispatch(calls.Count, jobs, i =>
        {
            try
            {
                if (!Volatile.Read(ref failed))
                {
                    calls[i]();
                }

                return new CallEnd(null);
            }
            catch (Exception e) when (e is ToolchainException or AsmRefusedException)
            {
                Volatile.Write(ref failed, true);
                return new CallEnd(ExceptionDispatchInfo.Capture(e));
            }
        }, (_, _) => { });
        ends.FirstOrDefault(e => e.Failure is not null)?.Failure!.Throw();
    }

    private sealed record CallEnd(ExceptionDispatchInfo? Failure);

    private static void BuildOne(EmittedProgram program, Clang clang, string workingDirectory, string outputPath, bool split)
    {
        Directory.CreateDirectory(workingDirectory);
        clang = program.CrossLink?.Toward(clang, Path.Combine(workingDirectory, "names-")) ?? clang;
        try
        {
            if (split)
            {
                var objectPath = Path.Combine(workingDirectory, OperatingSystem.IsWindows() ? "program.obj" : "program.o");
                using (Timings.In(Phase.Compile))
                {
                    clang.Compile(program.Ir, objectPath, program.Release, program.Lines, program.CpuFlag, counts: program.Counts);
                }

                using (Timings.In(Phase.Link))
                {
                    clang.Link([objectPath], outputPath, program.Libraries, program.Lines, program.Counts);
                }
            }
            else
            {
                clang.Build(program.Ir, outputPath, program.Libraries, program.Release, program.Lines, program.CpuFlag, program.Counts);
            }
        }
        catch (ToolchainException e) when (program.Asms.Count > 0 && (e.Message.Contains(InlineAsm, StringComparison.Ordinal) || e.Message.Contains(InlineAsmFailed, StringComparison.Ordinal)))
        {
            var asms = program.Release ? Held(program, clang, workingDirectory) : program.Asms;
            if (asms is null)
            {
                throw;
            }

            var defined = Definitions(program.Ir);
            var taken = new List<AsmAlone>();
            var refused = new List<Diagnostic>();
            foreach (var (asm, i) in asms.Select((asm, i) => (asm, i))) // in the order LLVM meets them (EmittedProgram.Asms, Held)
            {
                var path = Path.Combine(workingDirectory, $"asm{i.ToString(CultureInfo.InvariantCulture)}.ll");
                File.WriteAllText(path, Together(defined, [.. taken, asm]));
                if (clang.Assemble(path, Path.ChangeExtension(path, ".o"), program.CpuFlag) is { } refusal && refusal.Contains(InlineAsm, StringComparison.Ordinal))
                {
                    var said = AssemblerError().Match(refusal) is { Success: true } m ? m.Groups[1].Value : "the instruction is not one it reads";
                    refused.Add(Diagnostic.Error(ErrorIds.AsmRefused, asm.Line, $"the assembler refuses an instruction of the `asm`: {said} ({asm.Rule})"));
                }
                else
                {
                    taken.Add(asm);
                }
            }

            if (refused.Count == 0)
            {
                throw;
            }

            throw new AsmRefusedException([.. refused.DistinctBy(d => (d.Line, d.Message))]); // an `asm` of a function emitted or copied twice, once for each message (E1)
        }
    }

    /// <summary> R11 (for the line named, the one LLVM refuses; the reading by the mark the build's mechanism, which R11 marks assumed): the
    /// copies a release build assembles, whose optimiser drops a call of no effect whose value nothing reads and copies a call where it
    /// inlines a function into two callers, and whose code generator copies a call where it duplicates the block that holds it into the blocks
    /// before it: the <c>naked</c> functions' module-level assembly, which neither changes, then a copy for each call of an <c>asm</c>
    /// statement the code generator holds once it placed the blocks (<see cref="Clang.Generate"/>), in the order it holds them, the order LLVM
    /// meets them, each the <see cref="AsmAlone"/> of the line the call's mark names, the <c>!srcloc</c> the emitter puts on it, which every
    /// copy LLVM makes keeps, whose template the call has, since two <c>asm</c>s can stand at one line; the machine IR keeps no constraint
    /// string, only a flag word for each operand, so of two at one line with one template, which name one line, the build takes the first, by
    /// choice. A call without a mark is the runtime's. Null where clang does not write the code.
    /// </summary>
    private static List<AsmAlone>? Held(EmittedProgram program, Clang clang, string workingDirectory)
    {
        var path = Path.Combine(workingDirectory, GeneratedFile);
        if (clang.Generate(program.Ir, path, program.CpuFlag) is not null)
        {
            return null;
        }

        var code = File.ReadAllText(path);
        var lines = Mark().Matches(code).ToDictionary(m => m.Groups[1].Value, m => int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), StringComparer.Ordinal);
        var statements = program.Asms.Where(a => a.Rule == "R11").ToList();
        return
        [
            .. program.Asms.Where(a => a.Rule != "R11"),
            .. MarkedCopy().Matches(code)
                .Select(m => (Template: m.Groups[1].Value.StartsWith('"') ? m.Groups[1].Value : $"\"{m.Groups[1].Value}\"", Mark: m.Groups[2].Value))
                .Select(c => lines.TryGetValue(c.Mark, out var line)
                    ? statements.FirstOrDefault(a => a.Line == line && a.Ir.Contains($"{c.Template}, \"", StringComparison.Ordinal))
                    : null)
                .OfType<AsmAlone>(),
        ];
    }

    /// <summary>The name of the code generator's machine IR in a build's working directory (<see cref="Held"/>).</summary>
    private const string GeneratedFile = "generated.mir";

    /// <summary>
    /// R11, R12: one module of IR that holds the <c>asm</c>s given after the labels of <paramref name="defined"/>, the symbols the
    /// program's IR defines, each symbol their <c>sym</c>s name declared once: a <c>naked</c> function's module-level assembly, and the
    /// calls of the <c>asm</c> statements, in the order given, in the function <see cref="Main"/>, in place of its label, so that the copies
    /// define no symbol the program does not, and none twice.
    /// </summary>
    private static string Together(IReadOnlyList<(string Name, string Label)> defined, IReadOnlyList<AsmAlone> asms)
    {
        var statements = asms.Where(a => a.Rule == "R11").ToList();
        return string.Concat(asms.SelectMany(a => a.Declarations).Distinct(StringComparer.Ordinal).Select(d => d + "\n"))
            + string.Concat(defined.Where(d => statements.Count == 0 || d.Name != Main).Select(d => d.Label))
            + string.Concat(asms.Where(a => a.Rule != "R11").Select(a => a.Ir))
            + (statements.Count == 0 ? "" : $"define void @{Main}() {{\n{string.Concat(statements.Select(a => a.Ir))}  ret void\n}}\n");
    }

    /// <summary>R11: the function the C library's start calls, which every program's IR defines and no <c>sym</c> names.</summary>
    private const string Main = "main";

    /// <summary>
    /// R12: each symbol the program's IR defines, a function or a global, with module-level assembly that defines a label for it under the
    /// name LLVM gives it in the assembly, a private one's after <c>.L</c> on ELF and on COFF, so that a <c>naked</c> function's label that
    /// is one of them is refused in that function's text. LLVM writes a <c>naked</c> function's module-level assembly before the program's own
    /// definitions and refuses such a label where it writes the definition, with no line of the template (clang 23); a <c>naked</c>
    /// function's own symbol, which the IR declares, is none of them, nor is a C function the program declares (R16), a <c>declare</c>
    /// line, nor a global the IR declares, <c>external</c> or <c>extern_weak</c>, beside each of which clang takes the label (clang 23).
    /// </summary>
    private static List<(string Name, string Label)> Definitions(string ir) =>
    [
        .. DefinedSymbol().Matches(ir)
            .Select(m => (Name: (m.Groups[2].Success ? m.Groups[2] : m.Groups[3]).Value.Trim('"'), Words: (m.Groups[1].Success ? m.Groups[1] : m.Groups[4]).Value))
            .Where(s => !s.Name.StartsWith("llvm.", StringComparison.Ordinal) && !s.Words.Split(' ').Any(w => w is "external" or "extern_weak"))
            .Select(s => (s.Name, "module asm " + IrModule.Quote("\"" + (s.Words.Split(' ').Contains("private") ? ".L" : "") + s.Name + "\":") + "\n")),
    ];

    /// <summary>The file clang names an error of inline assembly in, LLVM's buffer of the <c>asm</c>'s text.</summary>
    private const string InlineAsm = "<inline asm>";

    /// <summary>
    /// The line clang ends a refusal of inline assembly with, which a label of a <c>naked</c> function that is a symbol the program
    /// defines draws with no <see cref="InlineAsm"/> line (clang 23).
    /// </summary>
    private const string InlineAsmFailed = "cannot compile inline asm";

    /// <summary>A definition of the program's IR: a function's words before its name and its name, or a global's name and the words after <c>=</c>, which set a declaration apart (<see cref="Definitions"/>).</summary>
    [GeneratedRegex("""^(?:define ([^@\r\n]*)@("[^"\r\n]*"|[-a-zA-Z$._0-9]+)|@("[^"\r\n]*"|[-a-zA-Z$._0-9]+) = ([a-z_ ]*))""", RegexOptions.Multiline)]
    private static partial Regex DefinedSymbol();

    [GeneratedRegex(@"<inline asm>:\d+:\d+: error: ([^\r\n]*)")]
    private static partial Regex AssemblerError();

    /// <summary>A node of the module the machine IR holds that is a call's mark (<see cref="Held"/>): its number and the line it holds.</summary>
    [GeneratedRegex(@"^ *!(\d+) = !\{i64 (\d+)\}\r?$", RegexOptions.Multiline)]
    private static partial Regex Mark();

    /// <summary>
    /// A call of inline assembly in the machine IR with a mark: its template, quoted as the IR quotes it or bare where it is a name LLVM
    /// writes without quotes, <c>&amp;nop</c>, and the number of its mark, the one metadata operand of the call.
    /// </summary>
    [GeneratedRegex("""^ *INLINEASM &("[^"\r\n]*"|[-a-zA-Z0-9._]+), [^\r\n]*?, !(\d+)\b""", RegexOptions.Multiline)]
    private static partial Regex MarkedCopy();

    /// <summary>The name of the executable a build of this source writes beside it: the source's name without its extension, <c>program</c> where nothing is left of it (<c>.kz</c>), with <c>.exe</c> on Windows.</summary>
    public static string ExecutableBeside(string sourcePath) => ExecutableBeside(sourcePath, OperatingSystem.IsWindows());

    /// <summary>As above, for a program for Windows where <paramref name="windows"/> holds.</summary>
    internal static string ExecutableBeside(string sourcePath, bool windows)
    {
        var name = Path.GetFileNameWithoutExtension(sourcePath);
        var stem = Path.Combine(Path.GetDirectoryName(sourcePath) ?? string.Empty, name.Length == 0 ? "program" : name);
        return windows ? stem + ".exe" : stem;
    }
}

/// <summary>R11, R12: the <c>asm</c>s of a program the assembler refuses, each the compile error <c>asm-refused</c> at its line, in the order LLVM meets them (<see cref="Builder.Build"/>).</summary>
public sealed class AsmRefusedException(IReadOnlyList<Diagnostic> refused) : Exception(string.Join("\n", refused))
{
    public IReadOnlyList<Diagnostic> Refused { get; } = refused;
}
