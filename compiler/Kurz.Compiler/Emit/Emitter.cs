using System.Globalization;
using Kurz.Compiler.Build;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using PointerType = Kurz.Compiler.Semantics.PointerType;
using UnionType = Kurz.Compiler.Semantics.UnionType;
using VoidType = Kurz.Compiler.Semantics.VoidType;

namespace Kurz.Compiler.Emit;

/// <summary>
/// The IR of a program with its runtime, the libraries its C functions come from (R16), which the link names, whether it is a release
/// build, which the backend optimises, whether it carries line tables, as a test build and a release build with <c>--lines</c> do, and
/// clang's option for the CPU the build names, null for the target's baseline (section 2).
/// </summary>
public sealed record EmittedProgram(string Ir, IReadOnlyList<string> Libraries, bool Release, bool Lines, string? CpuFlag = null)
{
    /// <summary> R11, R12: each <c>asm</c> of the program's file the module holds, as IR without the rest of the program, which a build
    /// assembles where clang refuses inline assembly, in the order LLVM meets them in a test build: the <c>naked</c> functions' module-level
    /// assembly, which LLVM writes before every function, in the order the compiler writes the functions, the top-level code's function
    /// first, then every other in the order its first use is reached, those the top-level code reaches before those their own text reaches,
    /// then the <c>asm</c> statements, in the order of the functions that hold them in the module and of the statements in each. A release
    /// build assembles a statement's copy once for each call its code generator holds once it placed the blocks, in that order, the order
    /// LLVM meets them there (<see cref="Builder.Build"/>).
    /// </summary>
    public IReadOnlyList<AsmAlone> Asms { get; init; } = [];

    /// <summary>
    /// Y12, Y16: the tests of the build of <c>kurz test</c>, in the order of the file, each with its name as written, its line and its
    /// bound of time, which the runner starts a process for (<see cref="TestRunner"/>); none in any other build.
    /// </summary>
    public IReadOnlyList<TestEntry> Tests { get; init; } = [];

    /// <summary>
    /// Y9: the program of each distinct set of <c>mock</c>s, which <see cref="TestEntry.Program"/> counts from 1 on and which is built beside
    /// this one; null for a set whose every test writes a <c>skip</c>, and none in a build other than <c>kurz test</c>'s.
    /// </summary>
    public IReadOnlyList<EmittedProgram?> Swaps { get; init; } = [];

    /// <summary>Y15: the values for the run of the build of <c>kurz test</c>, in the order one start of the program computes them (<see cref="ValuesStart"/>); none in any other build.</summary>
    public IReadOnlyList<RunValueEntry> RunValues { get; init; } = [];

    /// <summary>Y20: the snapshots of the tests of the build of <c>kurz test</c>, in the order of the source, each with the text stored for it; none in any other build.</summary>
    public IReadOnlyList<SnapshotEntry> Snapshots { get; init; } = [];

    /// <summary>Section 3: the sites of <c>kurz build --report copies</c>, in the order of the source.</summary>
    public IReadOnlyList<CopySite> Sites { get; init; } = [];

    /// <summary>Y26: what the build of <c>kurz test --coverage</c> counts; null in any other build.</summary>
    public Coverage? Coverage { get; init; }

    /// <summary>Y26: whether this is the build of <c>kurz test --fuzz</c>, which clang gives its counters.</summary>
    public bool Fuzz { get; init; }

    /// <summary>What a program for another machine links beside itself, its start at the end of <see cref="Ir"/> (<c>--target</c>); null in a build for the machine that builds.</summary>
    public CrossLink? CrossLink { get; init; }

    /// <summary>Which counters clang puts into the program.</summary>
    public Counts Counts => Coverage is not null ? Counts.Coverage : Fuzz ? Counts.Fuzz : Counts.None;

    /// <summary>
    /// Each type the module numbered, the runtime's among them, as <c>Name=Number</c>: its name as the IR names it
    /// (<see cref="Lower.Mangle"/>) without its spaces, and the number a union's tag holds for it (section 5),
    /// in the order of the numbers. <c>kurz runtime-ir</c> writes them in its line <c>; types:</c>, by which the compiler written
    /// in Kurz gives a type the runtime's number, so that a union the runtime gives holds the tags it reads.
    /// </summary>
    public IReadOnlyList<string> Types { get; init; } = [];
}

/// <summary>
/// R11, R12: an <c>asm</c> of the program, at its line, with the rule that states it, R11 for an <c>asm</c> statement and R12 for a
/// <c>naked</c> function's, as IR without the rest of the program: the declarations of the symbols its <c>sym</c>s name, and its call,
/// which a build writes in the function <c>main</c> of the copies (<see cref="Builder.Build"/>), or the function's module-level assembly.
/// </summary>
public sealed record AsmAlone(int Line, string Rule, IReadOnlyList<string> Declarations, string Ir);

/// <summary> The code generator: LLVM IR, as text, for a program the checker read without an error and without <c>not supported</c>, from
/// the syntax tree and the checker's <see cref="SemanticModel"/>, together with the runtime of the target it is built for and the standard
/// library, which are Kurz too and are emitted into the same module from their own trees and models (design record, section 2): the
/// program's top-level code is the function <c>kz.main</c>, and the module's <c>main</c>, which the C library's start calls, calls the
/// runtime's <c>Start</c>, then <c>kz.main</c>, then the runtime's <c>Finish</c>, the runtime's one exit. It emits the integers,
/// <c>bool</c>, <c>char</c> and <c>string</c>, functions and their generic instances, the statements of chapter 10, <c>throw</c>, and the
/// raw forms of chapter 11 the runtime is written in (<see cref="Lower.Supported"/>); a program that uses another type, or a construct the
/// emitter does not lay out, gets one <c>not supported</c> diagnostic and no IR. In a test build the arithmetic of T4 raises
/// <c>overflow</c> (T5) and the backend does not optimise, as Rust's dev profile, so that every call is a frame; in a release build it
/// wraps and the optimiser runs. A test build, and a release build with <c>--lines</c>, carry line tables (<see cref="DebugInfo"/>). A
/// raise by code passes its file and its line to the runtime as constants (design record, section 6), and so does a <c>print</c>, for
/// <c>print-failed</c>.
/// </summary>
public sealed partial class Emitter
{
    private static readonly IReadOnlyDictionary<TypeParameterSymbol, KurzType> NoMap = new Dictionary<TypeParameterSymbol, KurzType>();

    private readonly bool test;
    private readonly bool runsTests;
    private bool library; // the module of `kurz runtime-ir`, whose object is optimised in a test build too (issue K1162)

    /// <summary>The seed of the build of <c>kurz test</c>, which its runner starts its generators with (Y11).</summary>
    private readonly ulong seed;

    /// <summary>Whether the ready actors of the build of <c>kurz test</c> run first in, first out under its seed, as the corpus runner builds a case marked <c>// threads: 1</c> (Y11, chapter 0).</summary>
    private readonly bool ordered;

    /// <summary>Whether a program built for Windows asks the system for the finest period of its timer at its start, <c>kurz build --fine-timers</c> (section 6).</summary>
    private readonly bool fineTimers;

    /// <summary>The allocator of the build and the limit of a counted one (Y14), which <see cref="BuildAnswer"/> gives.</summary>
    private readonly Allocator allocator;
    private readonly ulong limit;
    private readonly bool lines;
    private readonly IrModule module;
    private readonly Unit program;
    private readonly Unit common;
    private readonly Unit sys;
    private readonly Unit arch;
    private readonly Unit std;
    private readonly Target target;

    /// <summary>Whether the program is linked for another machine than the one that builds it (<see cref="CheckedRuntime.Elsewhere"/>).</summary>
    private bool Elsewhere { get; init; }

    private readonly IReadOnlyList<Unit> units;
    private readonly Dictionary<FunctionSymbol, Unit> owners = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<FunctionSymbol, string?> cLibraries = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<VariableSymbol, string> statics = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, string> instances = new(StringComparer.Ordinal);
    private readonly Queue<(FunctionSymbol Function, IReadOnlyDictionary<TypeParameterSymbol, KurzType> Map, string Name, System.Collections.Immutable.ImmutableSortedSet<string> Features, int Origin)> pending = new();
    private readonly List<IrFunction> emitted = [];
    private readonly List<TestEntry> testEntries = []; // Y12: the tests of the build of `kurz test`, which EmittedProgram.Tests gives
    private readonly IReadOnlyDictionary<int, SnapshotEntry> snapshots; // Y20: by the offset of the form's stored text (SnapshotStatement.Start)
    private readonly bool fuzz; // Y26: the build of `kurz test --fuzz`, whose runtime functions clang gives no counters
    private readonly Coverage? coverage; // Y26: the counters of the build of `kurz test --coverage`, none in any other build
    private readonly SortedSet<string> libraries = new(StringComparer.Ordinal);
    private readonly Dictionary<DataSymbol, Unit> dataOwners = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<TypeDeclaration, Unit> typeOwners = new(ReferenceEqualityComparer.Instance); // D25: the file of each `data` type, each named union, each `enum` and each flags type, whose attributes it writes
    private readonly List<(Unit Unit, VariableDeclaration Declaration)> state = [];
    private readonly HashSet<string> helpers = new(StringComparer.Ordinal);
    private readonly Layout layout;
    private readonly IReadOnlyList<DataType> built; // section 5: the instances of generic data types with a base that the program builds (Checker.Built)
    // the function being emitted, and the file it is in
    private Unit unit;

    // the line of the program's statement whose call led to the function being emitted, 0 where none did, which a guarded side in
    // its code carries (T40, R18)
    private int origin;
    private IrFunction fn = null!;

    // F17: the function of the top-level statements, in which a `return` with a value ends the program with it as its exit code
    private IrFunction? topLevel;
    private string display = "main"; // the function being emitted as a trace names it, which names a lambda in it
    private string? guardedDisplay; // the guarded block being emitted as a trace names it, which names a guarded block in it
    private Dictionary<VariableSymbol, string> slots = new(ReferenceEqualityComparer.Instance);
    private IReadOnlyDictionary<TypeParameterSymbol, KurzType> map = NoMap;
    private KurzType returnType = Types.Void;
    private readonly Stack<(string Break, string Continue, int Regions, int Scopes)> loops = new();

    // C11: the slot and the type of the value of each `loop` being emitted whose breaks give one, by its function and the label its breaks jump to
    private readonly Dictionary<(IrFunction Fn, string Break), (string Slot, KurzType Type)> loopValues = [];

    /// <summary>
    /// A file the module holds code of: the program, a folder of the runtime or the standard library, with the prefix of its functions' IR
    /// names; <c>Runtime</c> marks the compiler's own code, the runtime's and the standard library's.
    /// </summary>
    private sealed record Unit(string Prefix, string File, ProgramSyntax Tree, SemanticModel Model, bool Runtime);

    private Emitter(Unit program, Unit common, Unit sys, Unit arch, Unit std, bool test, bool lines, Target target, Cpu cpu, bool runsTests, ulong seed, bool ordered, bool fineTimers, Allocator allocator, ulong limit, IReadOnlyList<SnapshotEntry> snapshots, Coverage? coverage, bool fuzz, IReadOnlySet<string> marked, IReadOnlySet<string> stepped, IReadOnlyList<DataType> derived, IReadOnlyList<DataType> built)
    {
        this.built = built;
        this.fuzz = fuzz;
        this.marked = marked;
        this.stepped = stepped;
        this.snapshots = snapshots.ToDictionary(s => s.Start);
        this.coverage = coverage;
        this.allocator = allocator;
        this.limit = limit;
        this.runsTests = runsTests;
        this.seed = seed;
        this.ordered = ordered;
        this.fineTimers = fineTimers;
        this.cpu = cpu;
        this.program = program;
        this.common = common;
        this.sys = sys;
        this.arch = arch;
        this.std = std;
        this.target = target;
        units = [program, common, sys, arch, std];
        unit = program;
        this.test = test;
        this.lines = test || lines;
        module = new IrModule
        {
            Debug = this.lines ? new DebugInfo(System.Environment.CurrentDirectory, program.Tree.Source?.Files[0].Name ?? program.File, $"kurz {Command.CompilerVersion}", !test, target == Target.Windows) : null,
            InlineProbe = target != Target.Windows,
        };
        layout = new Layout(module, stepped, derived);
    }

    private SemanticModel Model => unit.Model;

    /// <summary>
    /// The IR of the program and of the runtime checked for its target, or null with one <c>not supported</c> diagnostic added
    /// when the program uses what the emitter does not lay out. <paramref name="checker"/> is the checker that read the program,
    /// with no error and no <c>not supported</c> among its diagnostics; <paramref name="file"/> is the name of the program's
    /// file as a compile error names it (design record, section 2), which the error line of an exception names (section 6);
    /// <paramref name="lines"/> keeps the line tables in a release build (<c>--lines</c>), which a test build carries in any case;
    /// <paramref name="cpu"/> is the CPU the build names (section 2), the target's baseline where it names none; <paramref name="tests"/>
    /// builds the program's tests in place of its top-level code, the build of <c>kurz test</c> (Y2), under the seed <paramref name="seed"/>,
    /// its ready actors first in, first out where <paramref name="ordered"/> holds (Y11); <paramref name="fineTimers"/> makes a program built
    /// for Windows ask the system for the finest period of its timer at its start, and changes nothing for another target (section 6);
    /// <paramref name="libraryCalls"/> keeps the functions of <see cref="LibraryCalls"/> in the module, which no program calls itself; <paramref name="snapshots"/>
    /// are the snapshots of its tests with their stored texts (Y20); <paramref name="coverage"/> puts the counters of Y26 into the functions it lists, and <paramref name="fuzz"/> makes the build of <c>--fuzz</c>.
    /// </summary>
    public static EmittedProgram? Emit(ProgramSyntax tree, Checker checker, CheckedRuntime runtime, string file, bool testBuild, DiagnosticBag diagnostics, bool lines = false, Cpu? cpu = null, bool tests = false, ulong seed = 0, bool ordered = false, bool fineTimers = false, bool libraryCalls = false, IReadOnlyList<SnapshotEntry>? snapshots = null, Coverage? coverage = null, bool fuzz = false)
    {
        using var timed = Timings.In(Phase.Emit); // `kurz build --timings` (section 2)
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(checker);
        ArgumentNullException.ThrowIfNull(runtime);
        ArgumentNullException.ThrowIfNull(diagnostics);
        if (diagnostics.HasErrors || diagnostics.HasNotSupported)
        {
            throw new InvalidOperationException("the emitter takes a program the checker read without an error and without `not supported`");
        }

        if ((cpu ?? Cpu.Baseline).X86 != (runtime.Arch == Arch.X64))
        {
            throw new InvalidOperationException($"the runtime checked for {Runtime.ArchDirectory(runtime.Arch)} with a CPU of the other architecture: the build reads the directory of its own (section 2, round 20)");
        }

        var derived = checker.Built; // D6, T19: the instances whose blocks the helpers over a base's blocks know
        Emitter With(IReadOnlySet<string> marked, IReadOnlySet<string> stepped) => new(
            new Unit("f", file, tree, checker.Model, false),
            new Unit("rt.common", runtime.CommonPath, runtime.Common, runtime.CommonChecker.Model, true),
            new Unit("rt.sys", runtime.SysPath, runtime.Sys, runtime.SysChecker.Model, true),
            new Unit("rt.sys", runtime.ArchPath, runtime.ArchTree, runtime.ArchChecker.Model, true), // the architecture's file, read into `sys` beside the target's (section 2)
            new Unit("std", runtime.StdPath, runtime.Std, runtime.StdChecker.Model, true),
            testBuild,
            lines,
            runtime.Target,
            cpu ?? Cpu.Baseline,
            tests,
            seed,
            ordered,
            fineTimers,
            runtime.Allocator,
            runtime.Limit,
            snapshots ?? [],
            coverage,
            fuzz,
            marked,
            stepped,
            derived,
            checker.Built)
        {
            Elsewhere = runtime.Elsewhere,
        };
        (Emitter Emitter, EmittedProgram Emitted) Run(IReadOnlySet<string> marked, IReadOnlySet<string> stepped)
        {
            while (true)
            {
                var emitter = With(marked, stepped);
                var emitted = emitter.Run(libraryCalls);
                var more = emitter.layout.Instances.Where(d => !derived.Any(k => Types.Same(k, d))).ToList();
                if (more.Count == 0)
                {
                    return (emitter, emitted);
                }

                derived = [.. derived, .. more]; // once more with those that code the checker's walk does not reach makes, a function that nothing calls
            }
        }

        try
        {
            var none = new HashSet<string>();
            var (emitter, emitted) = Run(none, none);
            var marks = emitter.Meets() ? emitter.marks : none;
            var steps = emitter.Stepped();
            return marks.Count + steps.Count > 0 ? Run(marks, steps).Emitted : emitted; // issues K891, K1202 and 1203: once more, with the marks and the records of its calls and the code that asks them
        }
        catch (UnsupportedException e)
        {
            diagnostics.NotSupported(e.Line, e.Construct);
            return null;
        }
    }

    /// <summary>A construct the emitter does not lay out, at its line; the one diagnostic of the run.</summary>
    private sealed class UnsupportedException(int line, string construct) : Exception(construct)
    {
        public int Line { get; } = line;

        public string Construct { get; } = construct;
    }

    private static UnsupportedException Unsupported(int line, string construct) => new(line, construct);

    /// <summary>
    /// The functions of the runtime's <c>sys</c> that a stream's <c>SetNoDelay</c> and <c>WriteWithin</c> call, which <c>std/</c> alone names
    /// (W11, W10), and those that <c>DirectoryWatcher</c> calls on its watch (S40): the module of <c>kurz runtime-ir</c> holds them for a compiler
    /// that joins the types of <c>std/</c> a program uses to its own IR.
    /// And <c>std/</c>'s <c>UnicodeCase</c> (X3), which a call of <c>ToLower</c> would bring with a table of its direction: the program
    /// that calls it holds the table. And the four that read the characters of a text (T16, X15), which its program does not call. And what the
    /// benchmarks of <c>std/</c> ask (Y28), <c>FirstNote</c> and <c>UnderTest</c>. And the
    /// runtime's <c>CopyAfter</c>, which a copy of a map whose keys reach an instance calls (U12, M9), as its program copies none, and its
    /// <c>RunTests</c>, <c>HeldShown</c>, <c>Advance</c> and <c>Ahead</c>, and its functions of the generated inputs, of the snapshots and of the values for the run, whose
    /// names start with <c>Input</c>, <c>Snapshot</c> and <c>Value</c>, and the <c>Finish</c> that a run of those values alone ends with, which the
    /// build of <c>test</c> alone calls (Y5, Y10, Y15, Y17, Y20, Y22, Y25, Y26), and <c>OwnGroup</c>, which that build of the compiler written in Kurz
    /// calls (Y16) and this one's not, whose runner makes the group and the job itself (<c>Processes</c>). And the <c>FineTimers</c> of
    /// Windows, which only a build of <c>--fine-timers</c> calls (section 6), in the module for Windows alone. And what the functions on a number
    /// type call (T43 to T45), <c>DecimalRound</c>, <c>ClampRefused</c> and <c>MathRefused</c>, and the functions of <c>std/</c> whose names start with <c>Math</c>.
    /// </summary>
    internal static IReadOnlyList<string> LibraryCalls { get; } = ["rt.common.Advance", "rt.common.Ahead", "rt.common.ChoicesFailed", "rt.common.ClampRefused", "rt.common.CopyAfter", "rt.common.DecimalRound", "rt.common.Explored", "rt.common.Finish", "rt.common.FuzzCounted", "rt.common.HeldShown", "rt.common.InputChar", "rt.common.InputDecimal", "rt.common.InputDrawn", "rt.common.InputDuration", "rt.common.InputEnter", "rt.common.InputEntries", "rt.common.InputEntry", "rt.common.InputLeave", "rt.common.InputMore", "rt.common.InputNext", "rt.common.InputPick", "rt.common.InputReal", "rt.common.InputsBegin", "rt.common.InputsFailed", "rt.common.InputsGiven", "rt.common.InputsPath", "rt.common.InputsRun", "rt.common.InputsStart", "rt.common.InputString", "rt.common.InputText", "rt.common.InputTyped", "rt.common.InputTypedEnd", "rt.common.InputWhole", "rt.common.MathRefused", "rt.common.Preempted", "rt.common.RunTests", "rt.common.SeedRead", "rt.common.Snapshot", "rt.common.SnapshotCount", "rt.common.SnapshotsFailed", "rt.common.SnapshotsStart", "rt.common.ValueBytes", "rt.common.ValueDrain", "rt.common.ValueEnd", "rt.common.ValueLater", "rt.common.ValueMark", "rt.common.ValueNext", "rt.common.ValuePart", "rt.common.ValuePut", "rt.common.ValuesFailed", "rt.common.ValuesFrom", "rt.common.ValuesMode", "rt.common.ValueStart", "rt.common.ValueTake", "rt.sys.FineTimers", "rt.sys.FirstNote", "rt.sys.OpenOwnFile", "rt.sys.OwnGroup", "rt.sys.SetNoDelay", "rt.sys.WatchAdded", "rt.sys.WatchEnded", "rt.sys.WatchErrorKind", "rt.sys.WatchNew", "rt.sys.WatchTaken", "rt.sys.WriteWithin", "std.CodePointAt", "std.CodePointList", "std.CodePoints", "std.CodePointStart", "std.UnderTest", "std.HeldBytes", "std.MathAcos", "std.MathAcosh", "std.MathAsin", "std.MathAsinh", "std.MathAtan", "std.MathAtan2", "std.MathAtanh", "std.MathCbrt", "std.MathCos", "std.MathCosh", "std.MathDivisor", "std.MathExp", "std.MathExp10", "std.MathExp2", "std.MathExpM1", "std.MathHypot", "std.MathLog", "std.MathLog10", "std.MathLog2", "std.MathLogP1", "std.MathPow", "std.MathPower", "std.MathPowerFits", "std.MathRoot", "std.MathRounded", "std.MathRoundedAt", "std.MathRoundedSingle", "std.MathSin", "std.MathSinh", "std.MathTan", "std.MathTanh", "std.UnicodeCase"];

    private EmittedProgram Run(bool libraryCalls)
    {
        library = libraryCalls;
        foreach (var u in units)
        {
            Register(u);
        }

        layout.Register(dataOwners.Keys);
        layout.RegisterWeak(units.SelectMany(u => u.Model.WeakTargets));
        foreach (var (u, v) in state)
        {
            unit = u;
            DefineStatic(v); // after the layout knows which data types are blocks
        }

        DeclareStdin(); // S22: the handle of standard input, of a program that reads it, before any code that reads it
        unit = program;
        foreach (var (symbol, _) in Model.Makings.SelectMany(m => m.Names).Where(n => n.Name.Value is null))
        {
            // J17: a name the code of its use makes, a global that code writes once before the top-level code and every reader reads
            var global = $"@\"d.{unit.Prefix}.{symbol.Name}\"";
            module.Global($"{global} = internal global {Ir(symbol.Type)} {Zero(symbol.Type)}");
            declaredGlobals[symbol] = global;
            var mark = $"@\"d.{unit.Prefix}.{symbol.Name}.made\"";
            module.Global($"{mark} = internal global i8 0");
            declaredMarks[symbol] = mark;
        }

        DeclareCaches(); // J16: the global of each cache's number, before any code that reads it
        DeclareRunValues(); // Y15
        Begin(new IrFunction("internal void @kz.main()"), NoMap, Types.Void);
        topLevel = fn;
        Trace("main", "kz.main", 1);
        InScope(() =>
        {
            if (runsTests)
            {
                if (coverage is not null)
                {
                    fn.Emit(Coverage.Start);
                }

                EmitLogStart();
                EmitThreadsStart();
                // J17: the names a use makes by code, before the caches' openings, whose values may read them, and the first test (assumed)
                EmitMakings();
                EmitCacheOpenings(); // J16: before the first test (assumed)
                EmitRunValues(); // Y15: before the first test, after the names and the caches its values may read
                EmitTestRun();
                return;
            }

            if (Model.Arguments is { Read: true } arguments)
            {
                // S13: `args`, made before the first statement, its refusal with no place
                var slot = fn.Alloca("ptr", "args");
                fn.Emit($"store ptr {EmitArguments(1, 0)}, ptr {slot}");
                slots[arguments] = slot;
                Declare(slot, arguments.Type);
            }

            EmitLogStart(); // P4: `KURZ_LOG`, read before the first statement of a program that logs
            EmitThreadsStart(); // U35: `KURZ_THREADS`, read before the first statement of a program that spawns
            EmitMakings();
            EmitCacheOpenings(); // J16: after the names of J17, which its values may read, and before the first statement (K1)
            EmitStatements(program.Tree.Statements);
        });

        if (!fn.Terminated)
        {
            fn.Return(null);
        }

        End();
        var start = RuntimeFunction("Start");
        var finish = RuntimeFunction("Finish");
        // section 6: the finer period of the timer, asked by a build for Windows alone, so that a build for another target is the
        // build without the flag
        var fine = fineTimers && target == Target.Windows ? SysFunction("FineTimers") : null;
        foreach (var name in libraryCalls ? LibraryCalls.Where(n => n != "rt.sys.FineTimers" || target == Target.Windows) : [])
        {
            // queued as a call of it queues it
            _ = name.StartsWith("std.", StringComparison.Ordinal) ? StdFunction(name["std.".Length..])
                : name.StartsWith("rt.common.", StringComparison.Ordinal) ? RuntimeFunction(name["rt.common.".Length..])
                : SysFunction(name["rt.sys.".Length..]);
        }

        var prepared = 0;
        var preparedFaces = 0;
        var facets = new HashSet<string>(StringComparer.Ordinal);
        while (true)
        {
            if (pending.Count > 0)
            {
                var (function, instanceMap, name, compiled, from) = pending.Dequeue();
                features = compiled;
                origin = from;
                EmitFunction(function, instanceMap, name);
            }
            else if (defaultsPending.Count > 0)
            {
                // T40, R18, W1: each queued function is emitted with the program's statement that first needed it, which a guarded side of
                // what it reaches in the standard library carries, never with the statement of the function emitted before it
                var (symbol, name, from) = defaultsPending.Dequeue();
                origin = from;
                EmitClassDefaults(symbol, name);
            }
            else if (constructorsPending.Count > 0)
            {
                var (made, name, from) = constructorsPending.Dequeue();
                origin = from;
                EmitConstructor(made, name);
            }
            else if (lambdas.Count > 0)
            {
                var lambda = lambdas.Dequeue();
                origin = lambda.Origin;
                EmitLambdaFunction(lambda);
            }
            else if (parallelStatements.Count > 0)
            {
                var statement = parallelStatements.Dequeue();
                origin = statement.Origin;
                EmitParallelStatement(statement); // Z1: a statement of a `parallel` block, after the function it stands in
            }
            else if (prepared < tabled.Count)
            {
                PrepareTable(tabled[prepared++]); // K6: what a table holds, which can name more functions
            }
            else if (preparedFaces < interfaceTabled.Count)
            {
                var (symbol, face) = interfaceTabled[preparedFaces++];
                PrepareInterfaceTable(symbol, face); // K6: what a class's table for an interface holds
            }
            else if (!TableFacets(facets))
            {
                break;
            }
        }

        if (released.Count > 0 || holds)
        {
            EmitDrain(); // K2 with section 3: the work lists of the instances and the blocks released
        }

        EmitTables(); // K6

        var main = new IrFunction("i32 @main(i32 %argc, ptr %argv)", StartAttributes); // nothing compiled for the build's CPU runs before its check
        if (CpuRead() is { } read)
        {
            main.Emit($"call void {read}()"); // R18: the CPU's word and the start check, read once before the runtime starts
        }

        main.Emit($"call void {start}(i32 %argc, ptr %argv)");
        if (fine is not null)
        {
            main.Emit($"call void {fine}()"); // before the program's first statement
        }

        main.Emit("call void @kz.main()");
        main.Emit($"call void {finish}()");
        main.Unreachable();
        main.Counts = fuzz ? false : null;
        module.Add(main);
        foreach (var f in emitted)
        {
            f.Counts ??= main.Counts; // Y26: what the emitter writes of its own, a list's growth or a count given back, is no code of the source
            module.Add(f);
        }

        EmitRegexTable(); // G4: the one global of the tables, once every pattern is emitted
        EmitAsmUsed(); // R12: once every `naked` body is emitted
        if (fuzz)
        {
            EmitFuzzConstants(); // Y26: once every constant is emitted
        }

        foreach (var global in coverage?.Globals(target == Target.Windows) ?? [])
        {
            module.Global(global); // Y26: once it is known which functions the code reached
        }

        return new EmittedProgram(module.Render(), libraries.ToList(), !test, lines, cpu.Name is null ? null : Clang.CpuFlag(cpu.Name, cpu.X86)) { Coverage = coverage, Fuzz = fuzz, Sites = SitesInOrder(), Asms = AsmsInLlvmOrder(), Tests = testEntries, RunValues = runValueEntries, Snapshots = runsTests ? [.. snapshots.Values.OrderBy(s => s.Number)] : [], Types = layout.Numbered.Select(n => $"{Lower.Mangle(n.Type).Replace(" ", "", StringComparison.Ordinal)}={n.Number.ToString(CultureInfo.InvariantCulture)}").ToList() };
    }

    /// <summary>The functions, the C declarations, the data types and the state outside a function of a file (R13, R16), each by its symbol.</summary>
    private void Register(Unit u)
    {
        unit = u;
        foreach (var statement in u.Tree.Statements)
        {
            switch (statement)
            {
                case FunctionDeclaration d:
                    owners[u.Model.FunctionOf(d)] = u;
                    break;
                case ExternBlock b:
                    foreach (var f in b.Functions)
                    {
                        var symbol = u.Model.CFunctionOf(f);
                        owners[symbol] = u;
                        cLibraries[symbol] = b.Library;
                    }

                    break;
                case VariableDeclaration v when (v.Modifiers & Modifiers.Static) != 0:
                    state.Add((u, v));
                    break;
                case TypeDeclaration { Kind: TypeDeclarationKind.Data } t:
                    {
                        var symbol = u.Model.DataTypeOf(t);
                        dataOwners[symbol] = u; // the checker reads a data type and an enum, whose values are constants, and says `not supported` to the others
                        typeOwners[t] = u;
                        foreach (var method in symbol.Methods.Values.SelectMany(m => m))
                        {
                            owners[method.Real!] = u; // D16: emitted when called, as a function is
                        }

                        foreach (var initializer in symbol.Initializers.Values)
                        {
                            owners[initializer] = u; // D16: a field of the body, computed by a construction and a `with`
                        }

                        break;
                    }
                case TypeDeclaration { Kind: TypeDeclarationKind.Class or TypeDeclarationKind.Actor } t:
                    {
                        var symbol = u.Model.ClassOf(t); // U1: an actor's state is an instance of its body, read as a class's
                        classOwners[symbol] = u;
                        foreach (var s in symbol.StaticFields.Where(s => s.First is not null))
                        {
                            owners[s.First!] = u; // K20: emitted where a read of the field is
                        }
                        foreach (var method in symbol.Methods.Values.SelectMany(m => m))
                        {
                            owners[method] = u; // K7: emitted when called, as a function is
                        }

                        break;
                    }

                case TypeDeclaration { Kind: TypeDeclarationKind.Enum or TypeDeclarationKind.Flags } t:
                    typeOwners[t] = u;
                    break;
                case TypeDeclaration { Kind: TypeDeclarationKind.Union } t:
                    typeOwners[t] = u;
                    foreach (var method in u.Model.UnionOf(t).Methods.Values.SelectMany(m => m))
                    {
                        owners[method.Real!] = u; // D24: emitted when called, as a data type's method is
                    }

                    break;
            }
        }

        foreach (var copy in u.Model.Copies)
        {
            owners[copy] = u; // T33: a copy of a generic function that reads its type belongs to the function's file
        }

        foreach (var t in u.Model.Tests)
        {
            foreach (var f in u.Model.RowsOf(t).Prepend(u.Model.TestOf(t)))
            {
                owners[f] = u; // Y5, Y17: a test and each row is a function of its file, which the build of `kurz test` emits
            }
        }
    }

    /// <summary>J17: the global of each name a use's code makes, which that code writes once before the top-level code.</summary>
    private readonly Dictionary<DeclaredNameSymbol, string> declaredGlobals = new(ReferenceEqualityComparer.Instance);

    /// <summary> J17: the mark of each name a use's code makes, 0 before that code stores the name's value and 1 after it, which a read
    /// of the name in a function or an actor tests (<see cref="MadeOrRaise"/>).
    /// </summary>
    private readonly Dictionary<DeclaredNameSymbol, string> declaredMarks = new(ReferenceEqualityComparer.Instance);

    /// <summary>J17: the code of each use that makes its names, in the order of the uses (<see cref="EmitMaking"/>).</summary>
    private void EmitMakings()
    {
        foreach (var (use, names) in Model.Makings)
        {
            EmitMaking(use, names);
        }
    }

    /// <summary> J17: the code of a use at the top level that makes its names, run once before the top-level code, in the order of the
    /// uses, a block slot's statements and the statements beside the declaration among it, each name with no constant written to its
    /// global at the end of that code; a failure there stops the program as a failure of the top-level code does, at the use's line, which
    /// every token of the expansion takes.
    /// </summary>
    private void EmitMaking(Block use, IReadOnlyList<(DeclaredNameSymbol Name, VariableSymbol Variable)> names) => InScope(() =>
    {
        Count(use.Span); // Y26
        Count(use.Declared);
        EmitStatements(use.Statements);
        foreach (var (symbol, variable) in names.Where(n => n.Name.Value is null && !fn.Terminated))
        {
            var ir = Ir(symbol.Type);
            fn.Emit($"store {ir} {fn.Value($"load {ir}, ptr {Place(variable, use.Line)}")}, ptr {declaredGlobals[symbol]}");
            fn.Emit($"store atomic i8 1, ptr {declaredMarks[symbol]} release, align 1");
        }
    });

    /// <summary> J17: a read of a name a use's code makes, in a function or an actor, ends the code that reads it with
    /// <c>unknown-name</c> at the read's line where the use's code has not stored the name's value so far, a read in a function that a
    /// call the build does not follow reaches, through a lambda's value or an interface's method, among
    /// them. The mark is loaded with acquire after its store with release
    /// (<see cref="EmitMaking"/>), so that a read that finds it set reads the value on any thread; the top-level code reads none, since
    /// it runs after every use's code.
    /// </summary>
    private void MadeOrRaise(DeclaredNameSymbol name, int line)
    {
        var made = fn.Value($"load atomic i8, ptr {declaredMarks[name]} acquire, align 1");
        var unmade = fn.Value($"icmp eq i8 {made}, 0");
        var fail = fn.Label("unmade");
        var go = fn.Label("made");
        fn.CondBranch(unmade, fail, go);
        fn.Block(fail);
        Raise(ErrorIds.UnknownName, line);
        fn.Block(go);
    }

    /// <summary>R13: state outside a function is a global of the module, its constant initial value its initializer; <c>thread static</c> is the target's thread-local storage.</summary>
    private void DefineStatic(VariableDeclaration v)
    {
        var variable = Model.DeclarationOf(v);
        var type = variable.Type;
        RequireSupported(type, v.Line);
        var name = $"@\"s.{unit.Prefix}.{v.Name}\"";
        var initial = v.Value is null ? Zero(type) : StaticConstant(Model.TypeOf(v.Value), type, v.Line);
        var thread = (v.Modifiers & Modifiers.Thread) != 0 ? "thread_local(localexec) " : string.Empty;
        module.Global($"{name} = internal {thread}global {Ir(type)} {initial}");
        statics[variable] = name;
    }

    /// <summary>
    /// The constant a static starts at, as its type holds it: a data value without fields as the block of its own type, which a block of
    /// its base holds (D6, D8). A data value made of constants, which F12 counts as a constant too, and a value of a union are not laid out.
    /// </summary>
    private string StaticConstant(Typed value, KurzType type, int line)
    {
        if (type is UnionType)
        {
            throw Unsupported(line, "state of a union (R13, D3)");
        }

        var constant = value.Constant ?? throw Unsupported(line, "state that starts at a data value with fields (R13, F12)");
        return Constant(constant, value.Type is DataType && type is DataType ? Sub(value.Type) : type, line);
    }

    private string Zero(KurzType type) => type is UnionType u && layout.Niche(u) is { } niche ? niche : Ir(type) switch
    {
        "ptr" => "null",
        "i1" => "false",
        var ir when ir.StartsWith('i') => "0",
        _ => "zeroinitializer",
    };

    private void Begin(IrFunction function, IReadOnlyDictionary<TypeParameterSymbol, KurzType> instanceMap, KurzType result)
    {
        fn = function;
        fn.Counts = fuzz ? !unit.Prefix.StartsWith("rt.", StringComparison.Ordinal) : null; // Y26: the scheduler and the search would count as new code
        slots = new Dictionary<VariableSymbol, string>(ReferenceEqualityComparer.Instance);
        heldCaptures = new HashSet<VariableSymbol>(ReferenceEqualityComparer.Instance);
        map = instanceMap;
        returnType = result;
        loops.Clear();
        regions = [];
        scopes = [];
        outline = null; // a guarded block's function says what it stands in after it began (R18)
    }

    private void End() => emitted.Add(fn);

    /// <summary> Gives the function being emitted its subprogram in the line tables, under the name a trace shows (design record,
    /// section 6: <c>main</c> for the top-level code, for the rest), at its line.
    /// </summary>
    private void Trace(string name, string symbol, int line)
    {
        name = Folders.Bare(name);
        display = name;
        if (module.Debug is { } debug)
        {
            var place = Placed(line);
            fn.Subprogram = debug.Subprogram(name, symbol, place.File, place.Line);
            At(line);
        }
    }

    /// <summary>The line of the instructions emitted from here on, in a function with a subprogram.</summary>
    private void At(int line)
    {
        if (fn.Subprogram is { } scope)
        {
            var place = Placed(line);
            fn.Location = module.Debug!.Location(place.Line, scope, place.File);
        }
    }

    /// <summary>
    /// The file that holds a line of the unit being emitted, as a compile error names it, and the line there: the lines of a folder's files
    /// run on from file to file in the tree (F10, <see cref="Text.SourceText.FromFiles"/>), and every line a program shows goes through here.
    /// </summary>
    private (string File, int Line) Placed(int line) => unit.Tree.Source?.Place(line) ?? (unit.File, line);

    /// <summary>The place of a line as the runtime's functions take it, the file's name and the line there: two arguments.</summary>
    private string Site(int line)
    {
        var place = Placed(line);
        return $"%kz.str {StringValue(place.File)}, i32 {Number(place.Line)}";
    }

    /// <summary>The name a trace shows for a function with these type arguments: <c>Max&lt;int&gt;</c>.</summary>
    private static string TraceName(FunctionSymbol f, IReadOnlyDictionary<TypeParameterSymbol, KurzType> instanceMap) => WithArguments(f, p => instanceMap[p].Text);

    /// <summary>
    /// A function's name with its type arguments, <c>Max&lt;int&gt;</c>, and that of a method of a generic <c>data</c> type, whose type has
    /// them, <c>Pair&lt;int, string&gt;.Left</c>, as a generic class's method has it (D16, T19).
    /// </summary>
    private static string WithArguments(FunctionSymbol f, Func<TypeParameterSymbol, string> argument) =>
        (f.Owner is { } c ? c.Name + "." : string.Empty) + f.WithArguments(argument);

    /// <summary>The name the module gives a function with these type arguments, each named as the module names it (W1), a copy's among them (T33).</summary>
    private static string ModuleName(FunctionSymbol f, IReadOnlyDictionary<TypeParameterSymbol, KurzType> instanceMap) =>
        f.Copied ? (f.Owner is { } c ? c.Name + "." : string.Empty) + f.Linked : WithArguments(f, p => instanceMap[p].Linked);

    /// <summary>The symbol of an IR name, without its <c>@</c> and its quotes.</summary>
    private static string Symbol(string name) => name.TrimStart('@').Trim('"');

    // ---- types -----------------------------------------------------------------------------------

    /// <summary>The type with the type arguments of the function being emitted put in.</summary>
    private KurzType Sub(KurzType type)
    {
        var made = map.Count == 0 ? type : Types.Substitute(type, map);
        if (ClassSymbol.RunawayIn(made) is { } runaway)
        {
            // T19, T34: a body whose copy for one instance asks for a larger one without end, which the checker reads once, on its text
            throw new NotSupportedException($"the generic class `{runaway.Name}`, whose members name it with ever larger type arguments (T19, T34)");
        }

        return made;
    }

    private KurzType TypeOf(Expression e) => Sub(Model.TypeOf(e).Type);

    private string Ir(KurzType type) => layout.Ir(type);

    private void RequireSupported(KurzType type, int line)
    {
        if (layout.Refusal(type) is { } refusal)
        {
            throw Unsupported(line, refusal);
        }
    }

    // ---- functions -------------------------------------------------------------------------------

    /// <summary>
    /// The IR name of a function for these type arguments, queued for emission on first use: compiled for the sets of the function
    /// being emitted, a copy where it has sets beyond the CPU's (R18), or for <paramref name="compiled"/>, none for a function value.
    /// </summary>
    private string Instance(FunctionSymbol f, IReadOnlyDictionary<TypeParameterSymbol, KurzType> instanceMap, System.Collections.Immutable.ImmutableSortedSet<string>? compiled = null)
    {
        var owner = owners.TryGetValue(f.Declared, out var u) ? u : throw new InvalidOperationException($"`{f.Name}` belongs to no file of the module"); // T19: a method of an instance, its class's file
        var sets = compiled ?? features;
        var place = f.Declaration?.Inner?.Number ?? f.Line; // F12: of one name, a number for each function that a block declares, a line for each other
        var key = $"{owner.Prefix}.{Lower.InName(ModuleName(f, instanceMap))}.{place.ToString(CultureInfo.InvariantCulture)}{FeatureSuffix(sets)}";
        if (!instances.TryGetValue(key, out var name))
        {
            if (f.DataOwner is { } type && instanceMap.Values.Any(ClassSymbol.NestsTooDeep))
            {
                // T19, T34: a `Text()` that makes the text of an ever larger value of its type, which no call of the program writes
                throw new NotSupportedException($"the generic data type `{type.Name}`, whose methods name it with ever larger type arguments (D16, T19, T34)");
            }

            name = $"@\"{key}\"";
            instances[key] = name;
            pending.Enqueue((f, instanceMap, name, sets, origin));
        }

        return name;
    }

    /// <summary>The IR name of a <c>pub</c> function of the runtime's <c>common/</c>, which the emitted code calls by its name.</summary>
    private string RuntimeFunction(string name) => Instance(RuntimeSymbol(name), NoMap);

    private FunctionSymbol RuntimeSymbol(string name) =>
        common.Tree.Statements.OfType<FunctionDeclaration>()
            .Where(d => d.Name == name && (d.Modifiers & Modifiers.Pub) != 0)
            .Select(d => common.Model.FunctionOf(d))
            .SingleOrDefault() ?? throw new InvalidOperationException($"{common.File} has no `pub` function `{name}`, which the emitted code calls");

    private void EmitFunction(FunctionSymbol f, IReadOnlyDictionary<TypeParameterSymbol, KurzType> instanceMap, string name)
    {
        var caller = unit;
        unit = owners[f.Declared];
        var d = f.Declaration!;
        try
        {
            EmitFunctionCore(f, d, instanceMap, name);
        }
        catch (UnsupportedException e) when (unit.Runtime)
        {
            // the runtime and the standard library are the compiler's own code: a construct of them the emitter does not lay out is a defect of the compiler
            throw new InvalidOperationException($"{unit.File}:{e.Line}: the emitter does not lay out {e.Construct}", e);
        }
        finally
        {
            unit = caller;
        }
    }

    /// <summary>
    /// The functions of the runtime and the standard library that the emitter marks <c>noinline</c>, by their unit and their name.
    /// <c>rt.common.SameBytes</c> compares the bytes of two strings of more than 16 bytes for the runtime's <c>Same</c> (T18), whose
    /// one caller is <c>Same</c>: LLVM inlines a function into its one caller, and <c>Same</c> with it grew too big to be inlined, a
    /// call at every <c>==</c> of strings. Rust's <c>==</c> of <c>str</c> has the shape this keeps, the test in every caller and a
    /// call for the bytes, because that call is <c>bcmp</c>, in the C library, which LLVM cannot inline; the runtime of Kurz is
    /// written in Kurz (design record, section 2), so the emitter keeps the call. <c>std.Allocate</c>, the allocation entry, stays a
    /// call at every caller, as Rust's <c>__rust_alloc</c> is a call into the global allocator: once its fast path read the heap that
    /// serves by one load, it was small enough that LLVM put it into callers that ask for a constant size, the loops of issue 21's
    /// programs among them, which moved rows that allocate nothing in their loop. <c>rt.common.EndsEscalated</c> reads a variable of the
    /// thread's own storage behind a switch that another thread went on from: LLVM takes the address of that storage as one value for a
    /// function, so that inlined there it read the storage of the thread that ran the function before the switch (issue K1160), and
    /// <c>rt.common.StaticWaits</c>, <c>rt.common.StaticFell</c> and <c>rt.common.StaticOverflowed</c> read the thread's
    /// <c>staticThread</c> in code that may wait before them (issue K1299).
    /// <c>rt.common.CacheShared</c>, the wait of a <c>cached</c> use for the fill of other code, holds its waiter in its frame, and its one
    /// caller, <c>CacheJoined</c>, gives a value that stands with no wait: with the wait in it such a read took 2 percent longer
    /// (issue K767).
    /// <c>std.CopyLong</c> copies the more than 16 bytes of <c>std.Copy</c>, its one caller: inlined there, it made <c>Copy</c> too big
    /// for its own callers, so that a copy of three bytes was a call as well (issue K1343). No program sees the mark: it names no
    /// function of a program.
    /// </summary>
    private static readonly HashSet<string> OutOfLine = new(StringComparer.Ordinal) { "rt.common.SameBytes", "rt.common.EndsEscalated", "rt.common.CacheShared", "rt.common.StaticWaits", "rt.common.StaticFell", "rt.common.StaticOverflowed", "std.Allocate", "std.AllocateSlow", "std.Free", "std.FreeSlow", "std.CopyLong" };

    /// <summary> The functions of the runtime that only the worker threads reach (U35) and that a function on the path of a message
    /// on one thread calls after a test of the worker threads, which the emitter marks <c>noinline</c> and <c>cold</c>: LLVM then
    /// keeps each a call, lays the call out past the path of one thread and lets that path fall through the test, as C's
    /// <c>__builtin_expect</c> and Rust's <c>#[cold]</c> mark a path that is not taken, so that a build of one thread pays, at each
    /// such call on its path, the test of the worker threads, a load and a branch, and no call; without the mark each message on one
    /// thread was 1 to 2 ns dearer. No program sees the mark: it names no function of a program.
    /// </summary>
    private static readonly HashSet<string> WorkerForms = new(StringComparer.Ordinal)
    {
        "rt.common.RootSlept", "rt.common.QueueLocal", "rt.common.QueueHeld", "rt.common.Answered", "rt.common.Deferred", "rt.common.PinnedHeld",
        "rt.common.LeftToHolder",
    };

    /// <summary> The functions of the runtime on the path of a message on one thread that the emitter marks <c>alwaysinline</c>, which
    /// LLVM put into their callers on that path while the build had no worker threads (U35): <c>rt.common.Fire</c> and
    /// <c>rt.common.RootTaken</c>, called at every turn of the top-level code's wait, whose one caller that wait was, LLVM inlining a
    /// function into its one caller, and which the worker threads call too (<c>WorkerTurn</c>, <c>RootSlept</c>); <c>rt.common.Give</c>
    /// at the end of each activation and <c>rt.common.Replied</c> at each answer, which the forms of the worker threads in them, and a
    /// call more of <c>Give</c> (<c>Signaled</c>), made too big to be inlined. Kept calls, they made each message on one thread 2 to 3
    /// ns dearer. No program sees the mark: it names no function of a program.
    /// </summary>
    private static readonly HashSet<string> InLine = new(StringComparer.Ordinal) { "rt.common.Fire", "rt.common.RootTaken", "rt.common.Give", "rt.common.Replied" };

    private void EmitFunctionCore(FunctionSymbol f, FunctionDeclaration d, IReadOnlyDictionary<TypeParameterSymbol, KurzType> instanceMap, string name)
    {
        if ((d.Modifiers & Modifiers.Naked) != 0)
        {
            EmitNaked(f, d, name);
            return;
        }

        if (f.Owner is { Generic: not null } instance)
        {
            // T19: a method of an instance of a generic class, its body read with the instance's type arguments
            instanceMap = instance.Map.Concat(instanceMap).ToDictionary(p => p.Key, p => p.Value);
        }

        var result = Types.Substitute(f.ReturnType, instanceMap);
        RequireSupported(result, d.Line);
        var parameters = new List<string>();
        if (f.Owner is { } owner && !f.IsStatic)
        {
            parameters.Add(Related(owner) ? $"{layout.Pair()} %this" : "ptr %this"); // K7: the instance, borrowed from the caller, with its table where its class has a base or derived classes (K6); a `static` method has none
        }

        for (var i = 0; i < f.Parameters.Count; i++)
        {
            var p = f.Parameters[i];
            var type = Types.Substitute(p.Type, instanceMap);
            RequireSupported(type, p.Line);
            parameters.Add(p.Mut ? $"ptr %p{i}" : $"{Ir(type)} %p{i}");
        }

        var qualified = $"{unit.Prefix}.{f.Name}";
        string[] attributes = !unit.Runtime ? FeatureAttributes(features)
            : WorkerForms.Contains(qualified) ? [.. FeatureAttributes(features), "noinline", "cold"]
            : OutOfLine.Contains(qualified) ? [.. FeatureAttributes(features), "noinline"]
            : InLine.Contains(qualified) ? [.. FeatureAttributes(features), "alwaysinline"]
            : FeatureAttributes(features);
        Begin(new IrFunction($"internal {ResultType(f, result)} {name}({string.Join(", ", parameters)})", attributes), instanceMap, result);
        Trace(unit.Prefix.StartsWith("rt.", StringComparison.Ordinal) ? Symbol(name) : TraceName(f, instanceMap), Symbol(name), d.Line);
        if (f.Owner is { } of && !f.IsStatic)
        {
            var type = Ir(new ClassType(of));
            var self = fn.Alloca(type, "this");
            fn.Emit($"store {type} {(Related(of) && !Layout.Fat(of) ? fn.Value("extractvalue %kz.obj %this, 0") : "%this")}, ptr {self}");
            slots[Model.ThisOf(f)] = self;
        }

        for (var i = 0; i < f.Parameters.Count; i++)
        {
            var p = f.Parameters[i];
            var variable = Model.DeclarationOf(d.Parameters[i]);
            if (p.Mut)
            {
                slots[variable] = $"%p{i}"; // the caller's storage: what the function writes, the caller sees (M7)
            }
            else
            {
                var type = Sub(p.Type);
                var slot = fn.Alloca(Ir(type), p.Name);
                fn.Emit($"store {Ir(type)} %p{i}, ptr {slot}");
                slots[variable] = slot;
            }
        }

        if (d.When is { } when)
        {
            EmitWhen(when); // U67
        }

        Count(d.Span); // Y26
        EmitContracts(f, d); // I2, I4: every `requires` on entry, the `ensures` at each return

        // U12: a parameter written `move` is the function's, which lets go of it where it leaves (section 6)
        OwningMoved(f.Parameters.Select((p, i) => (p, i)).Where(x => x.p.Move).Select(x => (Model.DeclarationOf(d.Parameters[x.i]), Sub(x.p.Type))), () => EmitBody(d.ExpressionBody, d.BlockBody, d.Line));
        ensuring.Remove(fn);
        End();
    }

    /// <summary>The body of a function or a lambda, which returns from the function being emitted.</summary>
    private void EmitBody(Expression? expressionBody, Block? blockBody, int line)
    {
        if (expressionBody is not null)
        {
            Count(expressionBody.Span); // Y26: a lambda's, since a function counts itself
            try
            {
                EmitExpressionBody(expressionBody, line);
            }
            catch (NotSupportedException e)
            {
                throw Unsupported(expressionBody.Line, e.Message); // at the body's line, as a statement's (EmitStatement): T19's copy of a larger instance among them
            }
        }
        else
        {
            EmitBlock(blockBody!);
            if (!fn.Terminated)
            {
                if (Types.IsVoid(returnType) || returnType is UnionType { Cases: [VoidType, ..] })
                {
                    EmitReturn(null, Types.Void, line); // the end of the body returns the success of a function without a value (F4, O10)
                }
                else
                {
                    fn.Unreachable(); // the checker reported missing-return for every other result (F3)
                }
            }
        }
    }

    private void EmitExpressionBody(Expression expressionBody, int line)
    {
        if (Types.IsVoid(TypeOf(expressionBody)))
        {
            InRegion(() => EmitEffect(expressionBody, expressionBody.Line)); // a call with a `void` success, as a `void` lambda's body is (F11)
            if (!fn.Terminated)
            {
                EmitReturn(null, Types.Void, line);
            }
        }
        else
        {
            // the value of a `void` function's body is no result: it stays a temporary, which the return lets go of (F4)
            InRegion(() => EmitReturn(Types.IsVoid(returnType) ? EmitExpression(expressionBody) : Owned(expressionBody), TypeOf(expressionBody), expressionBody.Line));
        }
    }

    /// <summary>A parameter's type in the declaration of a <c>naked</c> function: of the C calling convention for one written <c>extern "C"</c> (R16).</summary>
    private string ParameterType(FunctionSymbol f, KurzType type) => f.TakesC ? Lower.CType(type) : Ir(type);

    /// <summary>A result's type in a function's definition: of the C calling convention for a function written <c>extern "C"</c> (R16).</summary>
    private string ResultType(FunctionSymbol f, KurzType type) => f.TakesC ? Lower.CResult(type) : Ir(type);

    /// <summary>
    /// Returns a value of <paramref name="type"/>, which the result holds, from the function being emitted, converted to its result
    /// type (T1); without a value, the success of a function whose success is <c>void</c> (O10). The function lets go of its
    /// temporaries and its variables first.
    /// </summary>
    private void EmitReturn(string? value, KurzType type, int line)
    {
        if (Types.IsVoid(returnType))
        {
            Ensure(null); // I2
            Leaving(0, 0);
            ReturnRaw(null);
            return;
        }

        if (value is null && returnType is UnionType union && union.Cases.Any(c => c is VoidType))
        {
            // F3: a bare `return` gives the result's `void` case, the success or another (issue K641)
            var made = MakeUnion(union, Types.Void, null);
            Ensure(made); // I4: where `void` is the success
            Leaving(0, 0);
            ReturnRaw(made);
            return;
        }

        var converted = Convert(value ?? throw new InvalidOperationException($"a return without a value at line {line}"), type, returnType, line);
        Ensure(converted); // I2: before the function lets go of what the clauses read
        Leaving(0, 0);
        ReturnRaw(converted);
    }

    // ---- statements ------------------------------------------------------------------------------

    private void EmitBlock(Block block)
    {
        Count(block.Span);
        Count(block.Declared);
        InScope(() => EmitStatements(block.Statements));
    }

    /// <summary>
    /// Y26: counts a run of the code whose text this is, in a build of <c>kurz test --coverage</c>, where it is about to run. A text the
    /// report does not count, a test's and the code of <c>std/</c> among them, emits nothing.
    /// </summary>
    private void Count(SourceSpan span)
    {
        if (!unit.Runtime && !fn.Terminated && coverage?.Reached(span) is var (function, counter))
        {
            var f = coverage.Functions[function];
            fn.Emit($"call void @llvm.instrprof.increment(ptr @__profn_{Number(function)}, i64 {f.Hash.ToString(CultureInfo.InvariantCulture)}, i32 {Number(f.Counters)}, i32 {Number(counter)})");
        }
    }

    /// <summary>
    /// A type the emitter does not lay out, met anywhere inside the statement, is the one diagnostic, at the statement's line. Its
    /// instructions carry its line in the line tables, and what the statement around it emits after it carries that one's again, as
    /// <see cref="EmitExpression"/> does.
    /// </summary>
    private void EmitStatement(Statement statement)
    {
        if (Model.GuardsAt(statement).Any(c => Known(c) == false))
        {
            fn.Unreachable(); // R18: a test showed a set the target cannot have, so the statement never runs
            return;
        }

        var f = fn;
        var around = f.Location;
        var outer = origin;
        if (!unit.Runtime)
        {
            origin = statement.Line;
        }

        At(statement.Line);
        if (statement is not (Block { Parallel: false } or FunctionDeclaration))
        {
            Count(statement.Span); // Y26: a block counts itself where its statements are emitted, and a function where it starts
        }

        try
        {
            InRegion(() => EmitStatementCore(statement));
        }
        catch (NotSupportedException e)
        {
            throw Unsupported(statement.Line, e.Message);
        }
        finally
        {
            f.Location = around;
            origin = outer;
        }
    }

    private void EmitStatementCore(Statement statement)
    {
        switch (statement)
        {
            case Block { Parallel: true } p:
                EmitParallel(p); // Z1, Z2: each statement on the scheduler's threads, its values in the scope around the block
                break;
            case Block { Declares: not null }:
                break; // J17: a use that declares names at the top level, whose constants each read gives
            case Block b:
                EmitBlock(b);
                break;
            case RawBlock r:
                EmitBlock(r.Body); // R7: a `raw` block lifts the checker's rule and adds no code of its own
                break;
            case VariableDeclaration v when (v.Modifiers & Modifiers.Static) != 0:
                break; // R13: a global of the module, defined by Register
            case VariableDeclaration { Cell: true } cell:
                EmitCell(cell); // Q1
                break;
            case VariableDeclaration v:
                {
                    var variable = Model.DeclarationOf(v);
                    var type = Sub(variable.Type);
                    var value = v is { Filled: true, Value: ListLiteral entries }
                        ? EntryList(entries, (ListType)type) // J12: constant data, which no count changes
                        : Owned(v.Value ?? throw new InvalidOperationException($"a variable without a value at line {v.Line}"));
                    RequireSupported(type, v.Line); // the value, `1` for a union, can be of a case alone
                    var slot = fn.Alloca(Ir(type), Folders.Bare(v.Name)); // Y15, F10: a value for the run has the folder that declares it in its name
                    fn.Emit($"store {Ir(type)} {Convert(value, TypeOf(v.Value), type, v.Value.Line)}, ptr {slot}");
                    slots[variable] = slot;
                    Declare(slot, type);
                    if (v.Slot)
                    {
                        // J5, R15 (issue K1287): what an address the slot takes leads into is held as an argument's is, to the end of the use's
                        // statement, or of the statement around a use that is an expression
                        Outlive(type, regions.Count - 2);
                    }

                    break;
                }

            case AssignOrDeclare a when Model.IsImplicitField(a, out _, out var field):
                EmitFieldAssignment(a.Value, Sub(field!.Type), () => (This(a, a.Line), ClassOfThis(a, a.Line).Symbol), field.Name, Model.IsFieldInitialization(a)); // K7, K14
                break;
            case AssignOrDeclare a when Model.Declares(a):
                {
                    var variable = Model.DeclarationOf(a);
                    var type = Sub(variable.Type);
                    var value = Owned(a.Value);
                    var slot = fn.Alloca(Ir(type), a.Name);
                    fn.Emit($"store {Ir(type)} {Convert(value, TypeOf(a.Value), type, a.Value.Line)}, ptr {slot}");
                    slots[variable] = slot;
                    Declare(slot, type);
                    break;
                }

            case AssignOrDeclare a:
                {
                    var variable = Model.AssignedVariableOf(a);
                    var type = Sub(variable.Type);
                    if (type is CommandType && EmitCommandInPlace(a.Value, variable, Place(variable, a.Line)))
                    {
                        break; // S17: `cmd = cmd.Arg(x)` appends to the variable itself
                    }

                    if (EmitAppendInPlace(a.Value, variable, type, Place(variable, a.Line)))
                    {
                        break; // section 12: `s = "{s}{piece}"` appends to the variable's block where it alone holds it
                    }

                    var value = Owned(a.Value);
                    var converted = Convert(value, TypeOf(a.Value), type, a.Value.Line);
                    if (variable is { Kind: VariableKind.Parameter, Mut: true })
                    {
                        Store(converted, type, Place(variable, a.Line), TypeOf(a.Value));
                    }
                    else
                    {
                        StorePlain(converted, type, Place(variable, a.Line)); // no other code reaches a variable of the function
                    }

                    break;
                }

            case Assignment a:
                EmitAssignment(a);
                break;
            case ExpressionStatement e:
                EmitEffect(e.Expression, e.Line);
                break;
            case SendStatement s:
                EmitCall(s.Call); // U6: a message nobody waits for, which gives nothing
                break;
            case WithinStatement w:
                EmitWithin(w);
                break;
            case IfStatement i:
                EmitIf(i);
                break;
            case WhileStatement w:
                {
                    var check = fn.Label("while");
                    var body = fn.Label("do");
                    var exit = fn.Label("done");
                    fn.Block(check);
                    string condition = null!;
                    InRegion(() => condition = EmitExpression(w.Condition)); // each round lets go of what its test made
                    fn.CondBranch(condition, body, exit);
                    fn.Block(body);
                    var turn = TurnLabel(check); // Z15
                    loops.Push((exit, turn, regions.Count, scopes.Count));
                    EmitBlock(w.Body);
                    loops.Pop();
                    Turned(turn, check, w.Line);
                    if (!fn.Terminated)
                    {
                        fn.Branch(check);
                    }

                    fn.Block(exit);
                    break;
                }

            case ForInStatement f:
                EmitForIn(f);
                break;
            case BreakStatement b:
            {
                var left = Jumped(b);
                if (b.Value is { } dropped && Types.IsVoid(TypeOf(dropped)))
                {
                    EmitEffect(dropped, b.Line); // C11: a call with a `void` success in a `loop` used as a statement, which gives it no value (J14)
                }
                else if (b.Value is { } given)
                {
                    // C11: the value goes into the slot of the `loop` before the jump lets go of the temporaries and the variables of its
                    // body, which the value may have been read from; a guarded block's function holds no slot of its caller's
                    if (!loopValues.TryGetValue((fn, left.Break), out var target))
                    {
                        throw Unsupported(b.Line, "a `break` with a value out of a guarded block (C11)");
                    }

                    InRegion(() =>
                    {
                        fn.Emit($"store {Ir(target.Type)} {Convert(Owned(given), TypeOf(given), target.Type, b.Line)}, ptr {target.Slot}");
                        Outlive(target.Type, left.Regions - 1); // R15: to the statement around the `loop`
                    });
                }

                Leaving(left.Regions, left.Scopes);
                fn.Branch(left.Break);
                break;
            }

            case ContinueStatement c:
            {
                var next = Jumped(c);
                Leaving(next.Regions, next.Scopes);
                fn.Branch(next.Continue);
                break;
            }
            case ReturnStatement r:
                if (r.Value is null)
                {
                    EmitReturn(null, Types.Void, r.Line);
                }
                else if (fn == topLevel)
                {
                    EmitExitCode(r.Value);
                }
                else
                {
                    var value = Owned(r.Value);
                    EmitReturn(value, TypeOf(r.Value), r.Value.Line);
                }

                break;
            case ThrowStatement t:
                EmitThrow(t);
                break;
            case FailStatement:
                // U72: the method lets go of its variables, then says that its call failed, which the message's function reads just after it
                // returned (`MessageRun`), or a call inside the actor (`EmitMethodCall`); the value it returns is read by neither
                Leaving(0, 0);
                fn.Emit($"call void {RuntimeFunction("CallFails")}()");
                ReturnRaw(Types.IsVoid(returnType) ? null : "zeroinitializer");
                break;
            case DecisionStatement d:
                // U29: the decision of the block of `on crash`, which the runtime acts on once the block's function returns
                fn.Emit($"call void {RuntimeFunction("Decide")}(i64 {(d.Word switch { "restart" => 1, "stop" => 2, _ => 3 })})");
                EmitReturn(null, Types.Void, d.Line);
                break;
            case MatchStatement m:
                EmitMatch(m.Subject, m.Arms, null);
                break;
            case FunctionDeclaration or ExternBlock or UseStatement or TypeDeclaration:
                break; // declared at the top level and emitted when called, a data type laid out where a value of it is made; a `use` brings in a folder for the checker alone
            case ConstAssertStatement:
                break; // T37: checked while the program compiles, and nothing of it runs
            case TestDeclaration:
                break; // Y2, Y7: a test is no code of the top-level code, and only the build of `kurz test` emits it (`EmitTestRun`)
            case RunValueDeclaration:
                break; // Y15: computed by the build of `kurz test` alone (`EmitRunValues`)
            case CacheDeclaration:
                break; // J16: opened at the program's start (`EmitCacheOpenings`)
            case AssertionStatement a:
                EmitAssertion(a);
                break;
            case SnapshotStatement s:
                EmitSnapshot(s);
                break;
            case MockStatement:
                break; // Y9: the program with the swap is one of its own, whose tree holds no `mock`; this one keeps the real types
            case AdvanceStatement a:
                EmitAdvance(a);
                break;
            case AsmStatement asm:
                EmitAsm(asm);
                break;
            default:
                throw Unsupported(statement.Line, StatementName(statement));
        }
    }

    private static string StatementName(Statement statement) => $"the statement `{statement.GetType().Name}`";

    /// <summary>An expression that stands as a statement: a call, an <c>else</c> or a <c>match</c>, run for what it does.</summary>
    private void EmitEffect(Expression expression, int line)
    {
        switch (Unwrap(expression))
        {
            case CallExpression c:
                if (EmitCall(c) is { } value)
                {
                    Temp(value, TypeOf(c)); // a result nothing holds: the statement's end lets go of it
                }

                break;
            case ElseExpression el:
                EmitElse(el, asValue: false);
                break;
            case AttemptExpression a:
                if (EmitAttempt(a) is { } held)
                {
                    Temp(held, TypeOf(a)); // U46: a value nothing holds, as a call's
                }

                break;
            case MatchExpression m:
                EmitMatch(m.Subject, m.Arms, null);
                break;
            case LoopExpression l:
                if (EmitLoop(l) is { } given)
                {
                    Temp(given, TypeOf(l)); // C11: the value of its breaks, which nothing holds
                }

                break;
            case KeywordExpression { Query: true } query:
                Temp(EmitKeywordValue(query, TypeOf(query)), TypeOf(query)); // Q9: the number of rows changed, which nothing takes
                break;
            case KeywordExpression k:
                EmitStatement(k.Expansion); // J11: the block the use fills, its last statement a call run for what it does
                break;
            case CachedExpression cached:
                Temp(EmitCached(cached), TypeOf(cached)); // J16: a use run for its fill, whose value nothing holds
                break;
            default:
                throw Unsupported(line, ExpressionName(expression));
        }
    }

    private static Expression Unwrap(Expression e) => e is ParenthesizedExpression p ? Unwrap(p.Inner) : e;

    /// <summary>
    /// C11: <c>loop { ... }</c>, which runs its body again from its end and from a <c>continue</c> and leaves only through a <c>break</c>,
    /// as Rust's <c>loop</c> does; the value of a <c>break v</c> goes into a slot of the loop's type, whose value the loop gives where it
    /// leaves, owned, as an arm of a <c>match</c> gives its (C9). Null for a <c>loop</c> whose breaks give no value.
    /// </summary>
    private string? EmitLoop(LoopExpression l)
    {
        var type = TypeOf(l);
        var start = fn.Label("loop");
        var exit = fn.Label("loop.done");
        var slot = Types.IsVoid(type) ? null : fn.Alloca(Ir(type), "loop");
        if (slot is not null)
        {
            loopValues[(fn, exit)] = (slot, type);
        }

        fn.Block(start);
        var turn = TurnLabel(start); // Z15
        loops.Push((exit, turn, regions.Count, scopes.Count));
        EmitBlock(l.Body);
        loops.Pop();
        loopValues.Remove((fn, exit));
        Turned(turn, start, l.Line);
        if (!fn.Terminated)
        {
            fn.Branch(start);
        }

        fn.Block(exit);
        return slot is null ? null : fn.Value($"load {Ir(type)}, ptr {slot}");
    }

    private void EmitIf(IfStatement i)
    {
        if (ConstantTest(i.Condition) is bool known)
        {
            // R18: a test the CPU or the function's sets answer; the branch it skips is not compiled
            if (known)
            {
                EmitBlock(i.Then);
            }
            else if (i.Else is not null)
            {
                EmitStatements([i.Else]);
            }

            return;
        }

        var then = fn.Label("then");
        var otherwise = fn.Label("else");
        var exit = fn.Label("endif");
        string condition = null!;
        InRegion(() => condition = EmitExpression(i.Condition));
        fn.CondBranch(condition, then, i.Else is null ? exit : otherwise);
        fn.Block(then);
        EmitBlock(i.Then);
        if (!fn.Terminated)
        {
            fn.Branch(exit);
        }

        if (i.Else is not null)
        {
            fn.Block(otherwise);
            EmitStatements([i.Else]); // R18: an `else if` that a test guards runs as a guarded block
            if (!fn.Terminated)
            {
                fn.Branch(exit);
            }
        }

        fn.Block(exit);
    }

    /// <summary>
    /// A <c>throw</c> (O6): the text of the value, in which an instance held as a class with no <c>Text()</c> has the text of its own class,
    /// or its class's name where that class has none (O7), and the
    /// place of the throw to the runtime's <c>Throw</c>, which ends the process; a bare
    /// <c>throw</c> in an arm of <c>else</c> throws the case value that reached the arm (O7). Where a block of <c>on crash</c> of the program
    /// reads a <c>Reason</c> with the value's type, or with the type of its case, the value, its type's number and its copy go to the
    /// runtime first (the runtime's <c>Thrown</c>; U30).
    /// </summary>
    private void EmitThrow(ThrowStatement t)
    {
        var (value, type) = t.Value is null
            ? elseCase ?? throw new InvalidOperationException($"a bare `throw` outside an arm of `else` at line {t.Line}: the checker reports it")
            : (EmitExpression(t.Value), TypeOf(t.Value));
        namesClasses = true; // O7: an instance held as a class with no `Text()` has its own class's text, or its class's name, here
        string text;
        try
        {
            text = TextOf(value, type, t.Line);
        }
        finally
        {
            namesClasses = false;
        }

        if (program.Model.CrashReasons.Count > 0)
        {
            EmitThrown(value, type);
        }

        fn.Emit($"call void {RuntimeFunction("Throw")}(%kz.str {text}, {Site(t.Line)})");
        fn.Unreachable();
    }

    /// <summary>
    /// U30: the thrown value <paramref name="value"/> named to the runtime, where a block's <c>Reason</c> has its type: its type's number,
    /// a slot that holds it and the function that copies it (<see cref="ThrownCopy"/>); a union's value by the case its tag names.
    /// </summary>
    private void EmitThrown(string value, KurzType type)
    {
        var read = program.Model.CrashReasons.SelectMany(r => r is UnionType u ? u.Cases : new[] { r }).Select(layout.Number).ToHashSet();
        void Name(string? one, KurzType c)
        {
            if (!read.Contains(layout.Number(c)))
            {
                return;
            }

            var slot = "null";
            var copy = "null";
            if (one is not null)
            {
                slot = fn.Alloca(Ir(c), "thrown");
                fn.Emit($"store {Ir(c)} {one}, ptr {slot}");
                copy = ThrownCopy(c);
            }

            fn.Emit($"call void {RuntimeFunction("Thrown")}(i64 {Number(layout.Number(c))}, ptr {slot}, ptr {copy})");
        }

        if (type is not UnionType union)
        {
            Name(value, type);
            return;
        }

        var done = fn.Label("thrown");
        ByCase(Tag(value, union), union, union.Cases, c =>
        {
            Name(c is VoidType or NullType ? null : Payload(value, union, c), c);
            fn.Branch(done);
        });
        fn.Block(done);
    }

    /// <summary>
    /// An exception of the run-time table (chapter 12) at its line of the file being emitted: the runtime's <c>Raise</c>, which ends the
    /// process; a check of the runtime's own code, its files and not the standard library's Kurz code above them (O11), which a test
    /// build keeps, the runtime's <c>RaiseOwn</c>, which ends the process wherever it fires (chapter 12, U19).
    /// </summary>
    private void Raise(string id, int line)
    {
        var own = unit.Runtime && unit.Prefix.StartsWith("rt.", StringComparison.Ordinal);
        fn.Emit($"call void {RuntimeFunction(own ? "RaiseOwn" : "Raise")}(%kz.str {StringValue(id)}, {Site(line)})");
        fn.Unreachable();
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// C7, C12: the loop a <c>break</c> or a <c>continue</c> leaves or goes on with, the one its label names among the loops around it, which
    /// the checker counted. A guarded block's function holds the loop around its call as one entry and none further out, so a jump to a loop
    /// further out is <c>not supported</c>.
    /// </summary>
    private (string Break, string Continue, int Regions, int Scopes) Jumped(Statement jump)
    {
        var depth = Model.JumpDepth(jump);
        if (depth >= loops.Count)
        {
            throw Unsupported(jump.Line, "a `break` or a `continue` with a label out of a guarded block to a loop around the loop the block stands in (C12)");
        }

        return loops.ElementAt(depth);
    }

    /// <summary>The count of the numbers of a range that is not reversed, as an <c>i64</c>, which is not above 0 for more of them than it holds.</summary>
    private string RowsOf(string ir, string start, string end, bool inclusive)
    {
        var apart = fn.Value($"sub {ir} {end}, {start}");
        var wide = ir == "i64" ? apart : fn.Value($"zext {ir} {apart} to i64");
        return inclusive ? fn.Value($"add i64 {wide}, 1") : wide;
    }

    /// <summary>C8, C6: a range runs its numbers in order, both ends read once, an end below the start the exception before the first round; a list its items (<see cref="EmitForInList"/>); T16: `s.Chars` its characters (<see cref="EmitForInCharacters"/>); S16: a file its lines (<see cref="EmitForInLines"/>); a loop over `T.Fields` its passes (T33); a `for` over anything else is not emitted.</summary>
    private void EmitForIn(ForInStatement f)
    {
        if (Model.PassesOf(f) is { } passes)
        {
            foreach (var pass in passes)
            {
                EmitBlock(pass); // T33: a loop over `T.Fields`, unrolled: each pass in order, with no loop around them
            }

            return;
        }

        if (Unwrap(f.Collection) is CallExpression call && Model.CallOf(call).Kind == CallKind.FileLines)
        {
            EmitForInLines(f, call);
            return;
        }

        if (Unwrap(f.Collection) is CallExpression stdin && Model.CallOf(stdin).Kind == CallKind.StdinLines)
        {
            EmitForInStdinLines(f, stdin);
            return;
        }

        if (f.Arms is not null)
        {
            throw new InvalidOperationException($"an `else` after a loop over {Types.A(TypeOf(f.Collection))} at line {f.Line}: the checker reports it (S16)");
        }

        if (Characters(f.Collection) is { } text)
        {
            EmitForInCharacters(f, text);
            return;
        }

        if (TypeOf(f.Collection) is ListType list)
        {
            EmitForInList(f, list);
            return;
        }

        if (TypeOf(f.Collection) is ParallelViewType view)
        {
            EmitForInList(f, new ListType(view.Element), ViewList(f.Collection)); // Z9: the loop reads the view
            return;
        }

        if (TypeOf(f.Collection) is MapType map)
        {
            EmitForInMap(f, map);
            return;
        }

        if (Unwrap(f.Collection) is not RangeExpression { Start: { } from, End: { } to } range)
        {
            throw Unsupported(f.Collection.Line, $"a `for` over {Types.A(TypeOf(f.Collection))} (C6)");
        }

        var variable = Model.DeclarationOf(f);
        var elementType = Sub(variable.Type);
        var slot = fn.Alloca(Ir(elementType), f.Variable);
        slots[variable] = slot;
        var body = fn.Label("for");
        var next = fn.Label("next");
        var exit = fn.Label("endfor");
        var start = Convert(EmitExpression(from), TypeOf(from), elementType, from.Line);
        var end = Convert(EmitExpression(to), TypeOf(to), elementType, to.Line);
        var ir = Ir(elementType);
        var signed = Types.IsSigned(elementType);
        var reversed = fn.Value($"icmp {(signed ? "slt" : "ult")} {ir} {end}, {start}");
        var fail = fn.Label("reversed");
        var go = fn.Label("range");
        fn.CondBranch(reversed, fail, go);
        fn.Block(fail);
        Raise(ErrorIds.ReversedRangeAtRunTime, range.Line);
        fn.Block(go);
        TakeRoom(f, () => RowsOf(ir, start, end, range.Inclusive));
        var counter = fn.Alloca(ir, "i");
        fn.Emit($"store {ir} {start}, ptr {counter}");
        if (range.Inclusive)
        {
            fn.Block(body);
            var i = fn.Value($"load {ir}, ptr {counter}");
            fn.Emit($"store {ir} {i}, ptr {slot}");
            loops.Push((exit, next, regions.Count, scopes.Count));
            EmitBlock(f.Body);
            loops.Pop();
            fn.Block(next);
            var last = fn.Value($"load {ir}, ptr {counter}");
            var done = fn.Value($"icmp eq {ir} {last}, {end}");
            var step = fn.Label("step");
            fn.CondBranch(done, exit, step);
            fn.Block(step);
            Turn(f.Line); // Z15
            var plus = fn.Value($"add {ir} {last}, 1");
            fn.Emit($"store {ir} {plus}, ptr {counter}");
            fn.Branch(body);
        }
        else
        {
            var check = fn.Label("check");
            fn.Block(check);
            var i = fn.Value($"load {ir}, ptr {counter}");
            var more = fn.Value($"icmp {(signed ? "slt" : "ult")} {ir} {i}, {end}");
            fn.CondBranch(more, body, exit);
            fn.Block(body);
            fn.Emit($"store {ir} {i}, ptr {slot}");
            loops.Push((exit, next, regions.Count, scopes.Count));
            EmitBlock(f.Body);
            loops.Pop();
            fn.Block(next);
            Turn(f.Line); // Z15
            var again = fn.Value($"load {ir}, ptr {counter}");
            var plus = fn.Value($"add {ir} {again}, 1");
            fn.Emit($"store {ir} {plus}, ptr {counter}");
            fn.Branch(check);
        }

        fn.Block(exit);
    }

    /// <summary>`x = v`, `*p = v` and `p[i] = v` (R10), and an assignment into a path of a `mut` variable (M4).</summary>
    private void EmitAssignment(Assignment a)
    {
        EmitAssigned(a);
        IndexesDone(a.Target);
    }

    private void EmitAssigned(Assignment a)
    {
        var targetType = TypeOf(a.Target);
        string place;
        switch (Unwrap(a.Target))
        {
            case MemberAccess m when TypeOf(Unwrap(m.Target)) is ClassType c:
                EmitFieldAssignment(a.Value, targetType, () => // K2, K9
                {
                    IndexesFirst(m.Target);
                    return (EmitExpression(Unwrap(m.Target)), c.Symbol);
                }, m.Member);
                return;
            case MemberAccess m when TypeOf(Unwrap(m.Target)) is TextBuilderType:
                EmitBuilderCapacity(a, m); // X15: `tb.Capacity = n`, the one member of a builder assigned
                return;
            case MemberAccess:
                EmitPathAssignment(a);
                return;
            case NameExpression n:
                place = Place(Model.VariableOf(n), n.Line);
                break;
            case UnaryExpression { Operator: TokenKind.Star } u:
                place = EmitExpression(u.Operand);
                break;
            case IndexExpression i when TypeOf(i.Target) is PointerType p:
                place = ElementPointer(EmitExpression(i.Target), p.Pointee, i.Index);
                break;
            case IndexExpression i when TypeOf(i.Target) is MapType map:
                EmitMapWrite(a, i, map);
                return;
            case IndexExpression i when TypeOf(i.Target) is ListType list:
                EmitListWrite(a, i, list);
                return;
            default:
                throw Unsupported(a.Line, $"an assignment to {ExpressionName(a.Target)}");
        }

        var value = SecretCopied(a) ?? Convert(Owned(a.Value), TypeOf(a.Value), targetType, a.Value.Line);
        Store(value, targetType, place, TypeOf(a.Value));
    }

    /// <summary>
    /// A value of an expression of the type <paramref name="given"/> stored into a place that held one of <paramref name="type"/> and that other code
    /// can reach (<see cref="StorePlain"/>), a call that works in it among it (D16, <see cref="StoreStepped"/>).
    /// </summary>
    private void Store(string value, KurzType type, string place, KurzType given)
    {
        CanSetNull(type, given);
        StoreReached(value, type, place);
    }

    private void StoreReached(string value, KurzType type, string place)
    {
        if (HoldsStep(type) && !MovedSlot(place))
        {
            StoreStepped(value, type, place);
        }
        else
        {
            StorePlain(value, type, place);
        }
    }

    /// <summary>A value stored into a place that held one of the type: the place lets go of the old value after it holds the new one.</summary>
    private void StorePlain(string value, KurzType type, string place)
    {
        var old = Counted(type) ? fn.Value($"load {Ir(type)}, ptr {place}") : null;
        fn.Emit($"store {Ir(type)} {value}, ptr {place}");
        if (old is not null && MovedSlot(place))
        {
            ReleaseHeld(old, type); // U12: a `move` may have emptied the place, and the assignment makes the variable live again
        }
        else if (old is not null)
        {
            Release(old, type);
        }
    }

    /// <summary>Where a variable lives: its slot in the function, the address a guarded block's function takes of it (R18), or the global of state outside a function (R13).</summary>
    private string Place(VariableSymbol variable, int line) =>
        slots.TryGetValue(variable, out var slot) ? slot
        : outline is not null && Captured(outline, slots, variable) is { } captured ? captured // R18: a variable of the function a guarded block stands in
        : statics.TryGetValue(variable, out var global) ? global
        : throw new InvalidOperationException($"`{variable.Name}` has no storage at {unit.File}:{line}");
}
