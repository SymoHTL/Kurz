using System.Collections.Immutable;
using System.Numerics;
using Kurz.Compiler.Build;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;

namespace Kurz.Compiler.Semantics;

/// <summary>
/// The checker: names, scopes and types of a program the parser read without an error, against the
/// rules of chapters 1 to 3, 5 to 10 of the reference, the raw forms of chapter 11 and its cycle rule
/// judged by types, with the grants a program is given (R7). It reports the compile errors of
/// the error table those chapters name, each at the line E1 gives it, and <c>not supported</c>
/// for a construct it does not read, at the construct's line and nothing else: the parts of a class
/// <see cref="UnreadClassPart"/> names and the other types of chapter 7, chapter 4's <c>null</c>, chapter 11's <c>weak</c>, and
/// the rest of the list in the section "What the checker does not read" of <c>compiler/README.md</c>,
/// which is the one complete list. A value of a construct it does not read has the error type, about
/// which nothing is reported, so that the one line of the construct carries the one diagnostic
/// (E1); what stands inside such a construct is still read, with its diagnostics dropped, so that
/// the variables it uses count as used. <c>compiler/README.md</c> lists the readings the checker
/// takes where the reference leaves a choice.
/// </summary>
public sealed partial class Checker
{
    private readonly DiagnosticBag diagnostics;
    private readonly Stack<List<Diagnostic>> sinks = new();

    // H5, J16: the lint of each call and each use of a cache, by the expression of the text it comes from (`Expression.Origin`), added once
    // after the whole file was read, since a call can be read more than once (F13, M11) and in more than one copy (J4, T33); U47, J14: so too
    // the lint of a `move` in the body of a `retry`, by the variable's name after it
    private readonly Dictionary<Expression, Diagnostic> lints = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, List<FunctionSymbol>> functions = new(StringComparer.Ordinal);
    private readonly List<FunctionSymbol> duplicates = [];
    private readonly List<FunctionSymbol> refused = [];
    private readonly Dictionary<string, DataSymbol> dataTypes = new(StringComparer.Ordinal);
    private readonly List<DataSymbol> dataDeclared = [];
    private readonly Dictionary<DataSymbol, List<DataSymbol>> derivedData = []; // D6: the data types of the file that name each one as their base (ClassSymbol.DerivedData)
    private readonly List<DataSymbol> refusedTypes = [];
    private readonly Dictionary<string, EnumSymbol> enums = new(StringComparer.Ordinal); // D12: the enums of the file, by name
    private readonly Dictionary<string, FlagsSymbol> flagsTypes = new(StringComparer.Ordinal); // D13: the flags types of the file, by name
    private readonly HashSet<string> unsupportedTypes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> unsupportedBases = new(StringComparer.Ordinal);
    private readonly HashSet<string> unreadData = new(StringComparer.Ordinal);
    private readonly HashSet<string> unreadFunctions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FunctionSymbol> cFunctions = new(StringComparer.Ordinal); // R16: the C declarations a call can pick, by their one name
    private readonly List<FunctionSymbol> cDeclared = []; // R16: every C declaration in source order, a redeclared one among them
    private readonly HashSet<FunctionSymbol> modifiedFunctions = [];
    private readonly List<FunctionSymbol> unreadOverloads = [];
    private readonly HashSet<string> reservedTopLevel = new(StringComparer.Ordinal);
    private readonly HashSet<string> stateNames = new(StringComparer.Ordinal); // R13: the names of the state outside a function, declared with the functions and types
    private readonly List<(VariableDeclaration Declaration, bool Named)> stateDeclarations = [];
    private readonly Dictionary<string, VariableSymbol> statics = new(StringComparer.Ordinal); // R13: that state, which every function reaches, at the error type while its declaration is not checked
    private readonly Dictionary<string, KeywordDeclaration> keywordsByWord = new(StringComparer.Ordinal); // J7: each keyword the file declares, by its word
    private readonly HashSet<string> keywordsRefused = new(StringComparer.Ordinal); // J7: the keywords whose template names a variable of the file; J2: or whose check at the declaration found an error
    private readonly HashSet<KeywordDeclaration> stdKeywords = new(ReferenceEqualityComparer.Instance); // J14: the keywords `std/` declares, which every file reaches
    private bool readsStd; // J14: the check of `std/` itself, the one file that declares a keyword of the words of `std/`'s keywords, whose `attempt`s read the `Crashed` it declares (StdType)
    private readonly Dictionary<Block, (AttemptExpression First, AttemptExpression Second)> retryUses = new(ReferenceEqualityComparer.Instance); // J14: each use of `retry`, by the block it fills, with the two `attempt`s of its template's `loop`, which RefuseRetryMessages reads where a read of the use is kept (retryReads)
    private readonly Dictionary<Block, List<List<Diagnostic>[]>> retryReads = new(ReferenceEqualityComparer.Instance); // E1, J14: for each use of `retry`, the lists of diagnostics open around each read of it; a read is dropped where one of its lists is (droppedLists)
    private readonly HashSet<List<Diagnostic>> droppedLists = new(ReferenceEqualityComparer.Instance); // E1: each list of diagnostics its caller dropped whole (Pop, Dropped)
    private readonly Dictionary<Block, KeywordDeclaration> retryDeclared = new(ReferenceEqualityComparer.Instance); // J14: each use of `retry` in a template of the file read at its declaration (StandIn), by the block it fills, with that keyword
    private KeywordDeclaration? standingIn; // J2: the keyword whose template StandIn reads, null elsewhere
    private Dictionary<string, string>? leftOutSlots; // J2, J5: in StandIn's check of a set of parts left out, each expression slot of a part the set leaves out, to the first word of its part; null elsewhere
    private readonly List<Dictionary<string, string>?> slotsAroundUses = []; // J7: for each use being read, innermost last, the leftOutSlots around it, which the values and the blocks it gives read (AroundUse)
    private readonly Dictionary<string, KurzType> typeSlots = new(StringComparer.Ordinal); // J5: the type each type slot of a use took, by the fresh name it takes in the block the use fills (Block.TypeSlots)
    private readonly Dictionary<AttemptExpression, AttemptExpression> retryFirsts = new(ReferenceEqualityComparer.Instance); // J4, J14: each `attempt` of the `loop` of a use of `retry`, to the first of the two, whose block the second copies
    private readonly Dictionary<AttemptExpression, List<Diagnostic>> retryFound = new(ReferenceEqualityComparer.Instance); // J4, J14: what the first `attempt` of a use of `retry` reported, which the second reports again
    private readonly HashSet<Diagnostic> retryBody = new(ReferenceEqualityComparer.Instance); // J4, J14: what the body of a use of `retry` reported, which Once keeps as it stands
    private readonly HashSet<NameExpression> retryMoves = new(ReferenceEqualityComparer.Instance); // U47, J14: each name after `move` in the body of a use of `retry` that the body takes, a copy for each run, in both `attempt`s of the template
    private readonly Stack<bool> dropped = new(); // E1: for each list of diagnostics Push opened, whether its caller drops the list whole
    private HashSet<string>? readByUse; // J2: the name slots of the template a stand-in check reads, whose variables V5 leaves to the block of a use (assumed: the build's reading)
    private readonly HashSet<KeywordExpression> usesThatEnd = new(ReferenceEqualityComparer.Instance); // J11, F3: the uses as an expression whose statements end before the value
    private readonly HashSet<KeywordExpression> entries = new(ReferenceEqualityComparer.Instance); // J12: the uses' values that fill a list a keyword names
    private readonly HashSet<string> entriesWithoutValue = new(StringComparer.Ordinal); // J12: the keywords whose `keyword-place` for a value-less entry was reported
    private readonly Dictionary<DataSymbol, List<DataSymbol>> baseCycles = [];
    private readonly Dictionary<string, KurzType> topLevel = new(StringComparer.Ordinal);
    private readonly List<VariableSymbol> declared = [];
    private Frame frame = null!;
    private List<TypeParameterSymbol>? typeContext;
    private bool inElseArm;
    private VariableSymbol? elseArmName; // O7, U12: the name the arm of `else` being checked binds, which its bare `throw` reads
    private bool elseArmVoid; // O7: the arm of `else` being checked takes a `void` case, which its bare `throw` cannot throw (issue K641)
    private bool elseArmTakesVoid; // O7: the arm being checked is `else`, and it takes a `void` case no arm before it handled (issue K650)
    private (List<KurzType> Reaching, List<KurzType> Thrown) elseArmCases = ([], []); // O7: the cases that reach an arm without a name, and those of the value the emitter throws there
    private CallExpression? loopSource; // S16: the collection of the `for` loop being checked, the one place `f.Lines()` stands
    private bool realKeepsOwnType;
    private int rawDepth; // R7, R12: the `raw` blocks and `naked` bodies around the code being checked
    private bool readingConstant; // F12, R13: a default value or the initial value of state is being read, in which a read of state or of raw memory is no constant
    private bool stateRead; // R13: the value being read as a constant reads state
    private StaticFieldSymbol? initializing; // K18, K20: the `static` field whose initial value is being read
    private readonly List<StaticFieldSymbol> readingStatics = []; // K20: the `static` fields whose initial values are being read, each reading the next
    private readonly List<Diagnostic> staticErrors = []; // K20: what the initial values read since the last field of the file's order found
    private List<(PointerType Pointer, int Line, string What)>? pendingPointees; // R10: the pointers the fields of data types name, judged after every field is resolved
    private readonly bool allowRaw;
    private readonly bool allowNative;
    private readonly bool allowKeywords; // J10
    private readonly SemanticModel model = new();
    private SourceText? source; // F10: the text the program was parsed from, which names the file and the line of each line
    private readonly IReadOnlyDictionary<string, Checker> folders; // F10: the folders a `use` of their name can bring in, the runtime's `sys` alone
    private readonly Dictionary<string, Checker> used = new(StringComparer.Ordinal); // F10: the folders the file's `use` lines brought in
    private readonly HashSet<UseStatement> uses = new(ReferenceEqualityComparer.Instance); // F10: those `use` lines
    private readonly List<FunctionSymbol> folderCalls = []; // design record, section 2: the functions of another folder the file's qualified calls picked
    private readonly Checker? std; // W1: the standard library's checker, whose types of the prelude every file sees
    private readonly IReadOnlyDictionary<object, IReadOnlyList<KurzType>>? reasons; // U30, U46: the `Reason` of each block's child and of each `attempt`'s `Crashed`, by what stands for it (PlaceOf), the reading before found, null at the first reading
    private readonly AttemptPlaces places; // U46: the `attempt`s the readings of the program met
    private readonly IReadOnlyList<DataType> found; // D6, section 5: the instances of generic `data` types with a base that the program builds, as the readings before found them (Built)
    private readonly bool quietBlocks; // U30: a reading that drops what the blocks of `on crash` report, read for the sets of one whose errors stand in blocks alone
    private readonly HashSet<string> preludeSeen = new(StringComparer.Ordinal); // W1: the names of those types this file sees
    private readonly bool library; // the file is one of std/ or of the runtime (Linked)
    private bool release; // V5: the build is one with `--release`, which a variable that nothing reads stops
    private IReadOnlyCollection<string> taken = []; // J7: the names the expansions took, each in the place of a name its template wrote
    private HashSet<string> leftOut = []; // J7: of them, the names of the name slots that uses leave out

    /// <summary>
    /// The checker of a second file of the folder this checker's file stands in, whose functions a call qualified by the folder's name
    /// picks among beside this one's: the file of the build's architecture, which the folder <c>sys</c> reads beside the target's own
    /// (design record, section 2); null for every other folder.
    /// </summary>
    internal Checker? Beside { get; set; }

    private Checker(DiagnosticBag diagnostics, IReadOnlyCollection<string> grants, IReadOnlyDictionary<string, Checker> folders, Checker? std, IReadOnlyDictionary<object, IReadOnlyList<KurzType>>? reasons, AttemptPlaces places, IReadOnlyList<DataType> found, bool quietBlocks = false, bool library = false)
    {
        this.diagnostics = diagnostics;
        this.library = library;
        allowRaw = grants.Contains("raw");
        allowNative = grants.Contains("native");
        allowKeywords = grants.Contains("keywords");
        this.folders = folders;
        this.std = std;
        this.reasons = reasons;
        this.places = places;
        this.found = found;
        this.quietBlocks = quietBlocks;
    }

    /// <summary>
    /// U46, T33, D16, J2: the <c>attempt</c>s that the readings of a program met, by the one of the text each comes from
    /// (<see cref="Expression.Origin"/>) and the name of the function it is read in, in the order a reading meets them. A reading makes its
    /// own copies of a function that reads its type, of a method of a <c>data</c> type and of a template, so that the <c>Reason</c> the
    /// reading before found is kept by the node that stands for an <c>attempt</c> at every reading (<see cref="PlaceOf"/>; issues K1102, K1229).
    /// </summary>
    private sealed class AttemptPlaces
    {
        private readonly Dictionary<AttemptExpression, Dictionary<string, List<AttemptExpression>>> met = new(ReferenceEqualityComparer.Instance);

        /// <summary>U30, T19: the instances of generic actors whose crashes a block decides, each the one of the first reading that met it.</summary>
        public List<ClassSymbol> Instances { get; } = [];
        /// <summary>The node that stands for <paramref name="a"/>, the one after <paramref name="before"/> others of its text that a reading met in <paramref name="function"/>.</summary>
        public AttemptExpression At(AttemptExpression a, string function, int before)
        {
            var source = (AttemptExpression)a.Origin;
            if (!met.TryGetValue(source, out var functions))
            {
                met.Add(source, functions = new Dictionary<string, List<AttemptExpression>>(StringComparer.Ordinal));
            }

            if (!functions.TryGetValue(function, out var nodes))
            {
                functions.Add(function, nodes = []);
            }

            if (nodes.Count == before)
            {
                nodes.Add(a);
            }

            return nodes[before];
        }
    }

    /// <summary> W1: the names of the types of <c>std/</c> every file sees, each a <c>pub</c> type there, a list held in the compiler where Rust
    /// writes its list in <c>std</c>, as the module <c>std::prelude::rust_2021</c> (design record, section 12: the list held in the compiler,
    /// that every file sees them; the names on the list are assumed there, but <c>Url</c>, <c>HttpDate</c> and <c>HttpQuery</c>),
    /// and the names of regular expressions, <c>Regex</c>, <c>Match</c>, <c>RegexError</c> and <c>RegexKind</c> (G1; section 12), and
    /// the runtime's error type and its kinds, <c>RuntimeError</c> and <c>RuntimeKind</c>, which the block of <c>on crash</c> names in an arm over
    /// the child's <c>Reason</c> (U30; assumed, as the record makes the type a member of every <c>Reason</c> and names no place for it), and
    /// <c>Crashed</c>, the case of an <c>attempt</c>, which a signature names where the case propagates (U46; assumed, a reading of the build, as
    /// the record names no place for it), and <c>Allocator</c>, whose <c>Held</c> reads the bytes a counted build holds (Y14; proposed, as the
    /// record leaves the function's name open), and <c>TcpHalves</c>, what a stream's <c>Split()</c> gives (S9; assumed: the name), and
    /// <c>Bench</c>, whose <c>Run</c> times a lambda (Y28), and <c>DirectoryWatcher</c>, what <c>Directory.Watch</c> gives, and
    /// <c>DirectoryChange</c>, what its wait gives (S40; section 12).
    /// </summary>
    public static IReadOnlyList<string> Prelude { get; } = ["HttpKind", "HttpError", "HttpHeaders", "HttpRate", "HttpLimits", "HttpRequest", "HttpBody", "HttpResponse", "HttpWriter", "HttpServer", "Uri", "UriError", "UriKind", "Url", "HttpDate", "HttpQuery", "HttpClientOptions", "HttpResponseMessage", "HttpClient", "Regex", "Match", "RegexError", "RegexKind", "RuntimeError", "RuntimeKind", "Crashed", "AesGcm", "XAesGcm", "Tampered", "Allocator", "Uuid", "TcpHalves", "Bench", "Attribute", "QueriedAttribute", "DataIdAttribute", "DataValueAttribute", "DirectoryWatcher", "DirectoryChange"];

    /// <summary>The types of the variables the top level declares, by name, for a test to read.</summary>
    public IReadOnlyDictionary<string, KurzType> TopLevelVariables => topLevel;

    /// <summary>Every variable the program declares, in the order the checker met them: parameters, locals, loop variables and match bindings.</summary>
    public IReadOnlyList<VariableSymbol> Variables => declared;

    /// <summary>What the checker found out, by node, for a code generator (<see cref="SemanticModel"/>).</summary>
    public SemanticModel Model => model;

    /// <summary>Checks a program the parser read without an error, in a package granted nothing (R7), and adds what it finds to <paramref name="diagnostics"/>.</summary>
    public static Checker Check(ProgramSyntax program, DiagnosticBag diagnostics) => Check(program, diagnostics, []);

    /// <summary>
    /// Checks a program the parser read without an error, in a package granted <paramref name="grants"/>, <c>raw</c> and <c>native</c> as a
    /// project file or a case's header line gives them (R7, R16), and adds what it finds to <paramref name="diagnostics"/>.
    /// </summary>
    public static Checker Check(ProgramSyntax program, DiagnosticBag diagnostics, IReadOnlyCollection<string> grants, bool release = false) =>
        Check(program, diagnostics, grants, new Dictionary<string, Checker>(), null, release: release);

    /// <summary> As above, where a `use` at the top of the file brings in a folder <paramref name="folders"/> names, by the name it has
    /// there, and the file calls the folder's `pub` functions qualified by that name, `sys.Write(...)`: the `use` is F10's and the `pub`
    /// F9's, while the qualified call is stated by the design record's section 2 alone, where the runtime's `runtime/common/` reaches the
    /// directory of the build's target so, as the folder `sys`; a `use` of any other name is <c>not supported</c>. A file so checked is one
    /// of <c>std/</c> or of the runtime, whose types a program's stand beside in one module (<see cref="Linked"/>).
    /// </summary>
    public static Checker Check(ProgramSyntax program, DiagnosticBag diagnostics, IReadOnlyCollection<string> grants, IReadOnlyDictionary<string, Checker> folders) =>
        Check(program, diagnostics, grants, folders, null, library: true);

    /// <summary>
    /// As above, in a package granted <paramref name="grants"/>, where the file sees the types of <paramref name="std"/>, the checker of
    /// <c>std/</c>, that <see cref="Prelude"/> names, as <c>std/</c> declares them: a value of one is of the same type in the file and in
    /// <c>std/</c> (W1).
    /// </summary>
    public static Checker Check(ProgramSyntax program, DiagnosticBag diagnostics, IReadOnlyCollection<string> grants, Checker std, bool release = false)
    {
        ArgumentNullException.ThrowIfNull(std);
        return Check(NumberedForm.Join(program, std.source, std.DeclarationOf, diagnostics), diagnostics, grants, new Dictionary<string, Checker>(), std, release: release);
    }

    /// <summary>The program as it was read: with the part of <c>std/</c> after it that reads its types, where it names one of that part's (H15).</summary>
    internal ProgramSyntax Read { get; private set; } = new([]);

    /// <summary>H15, W1: whether a line is one of that part, whose code <c>std/</c> answers for and whose errors stand at the call in the program.</summary>
    internal bool OfLibraryPart(int line) => source?.PartOf(line).Library == true;

    /// <summary>H15, V9: whether a declaration of the program takes the name of a type of the numbered form, which stands after the program's own text.</summary>
    private bool OfNumberedForm(string name, int line) => !library && NumberedForm.Names.Contains(name) && !OfLibraryPart(line);

    private static Checker Check(ProgramSyntax program, DiagnosticBag diagnostics, IReadOnlyCollection<string> grants, IReadOnlyDictionary<string, Checker> folders, Checker? std, bool library = false, bool swapped = false, bool release = false)
    {
        using var timed = Timings.In(Phase.Check); // `kurz build --timings` (section 2)
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(grants);
        ArgumentNullException.ThrowIfNull(folders);
        if (grants.FirstOrDefault(g => g is not ("raw" or "native" or "keywords")) is { } unknown)
        {
            throw new ArgumentException($"`{unknown}` is no grant: R7 and R16 name `raw` and `native`, and J10 `keywords`", nameof(grants));
        }

        // U30: a program with a block of `on crash` is read again with the `Reason` of each block's child that the reading before found,
        // until the `Reason`s found are the ones the reading read (CheckCrashBlock); a reading whose errors stand in blocks alone is read so
        // too, since a block's error can come from a `Reason` that has not settled: its sets are those of a reading that drops what the
        // blocks report, without the bodies of the blocks that reported errors, and what is reported is the reading's where they settle.
        // U46: so is a program with an `attempt`, for the `Reason` of its `Crashed`, the arms of its `else` read as a block's body is.
        // Section 5, D6: and so is one with a generic `data` type that has a base, for the instances of it that the program builds, any of
        // which a value of the base can be
        IReadOnlyDictionary<object, IReadOnlyList<KurzType>>? reasons = null;
        IReadOnlyList<DataType> built = [];
        var places = new AttemptPlaces();
        for (var reading = 0; ; reading++)
        {
            var bag = new DiagnosticBag();
            var checker = new Checker(bag, grants, folders, std, reasons, places, built, library: library) { swapped = swapped, release = release, taken = diagnostics.Taken, leftOut = diagnostics.LeftOut };
            checker.Run(program);
            var blocks = checker.crashBlocks.Count + checker.attemptReads.Count > 0;
            var derives = checker.dataTypes.Values.FirstOrDefault(d => d.IsGeneric && d.Base is not null);
            if ((blocks || derives is not null) && std is not null && !bag.HasNotSupported && bag.Items.All(d => !d.IsError || checker.blockErrors.Contains(d)))
            {
                var read = checker; // the reading whose symbols the sets and the Reasons it read are of
                if (bag.HasErrors)
                {
                    read = new Checker(new DiagnosticBag(), grants, folders, std, reasons, places, built, quietBlocks: true, library: library) { swapped = swapped, release = release, taken = diagnostics.Taken, leftOut = diagnostics.LeftOut };
                    read.Run(program);
                }

                var sets = new ThrowSets(read, std, blocks: reading > 0, skipped: checker.erringBlocks, skippedArms: read.AtPlacesOf(checker));
                var found = new Dictionary<object, IReadOnlyList<KurzType>>(ReferenceEqualityComparer.Instance);
                foreach (var (_, child, _) in read.crashBlocks)
                {
                    found[read.PlaceOf(child)] = sets.ReasonOf(child);
                }

                var attempts = read.AttemptsRun();
                foreach (var (attempt, _) in attempts)
                {
                    found[read.PlaceOf(attempt)] = sets.ReasonOf(attempt);
                }

                // the names tell the types of two readings apart, whose symbols are not the same
                var more = derives is null ? [] : sets.Derived().Where(d => built.All(b => b.Linked != d.Linked)).ToList();
                built = [.. built, .. more];
                var changed = read.crashBlocks.FirstOrDefault(b => !SameTypes(b.Read, found[read.PlaceOf(b.Child)]));
                var grown = attempts.FirstOrDefault(b => !SameTypes(b.Read, found[read.PlaceOf(b.Attempt)]));
                if ((reading == 0 && blocks) || more.Count > 0 || changed.Policy is not null || grown.Attempt is not null)
                {
                    if (reading < CrashReadings)
                    {
                        reasons = blocks ? found : null;
                        continue;
                    }

                    if (changed.Policy is not null)
                    {
                        bag.NotSupported(changed.Policy.Line, $"a block of `on crash` whose child's `Reason` grows by what the blocks of the program read, read {CrashReadings + 1} times (U30)");
                    }
                    else if (grown.Attempt is null)
                    {
                        bag.NotSupported(derives!.Line, $"a generic data type with a base whose instances grow by what the blocks of the program read, read {CrashReadings + 1} times (D6, U30)");
                    }
                    else
                    {
                        bag.NotSupported(grown.Attempt.Line, $"an `attempt` whose `Reason` grows by what the blocks and the `attempt`s of the program read, read {CrashReadings + 1} times (U46)");
                    }
                }
                else if (sets.TooDeep is { } deep)
                {
                    bag.NotSupported(deep, $"a thrown value whose type has a type argument nested more than {ClassSymbol.MaxDepth} types deep (T19, T34)");
                }
            }

            checker.KeepOneUseAfterMove();

            // U56 to U59: the loops of calls that wait, read on the reading that is reported, after every body and beside its errors, on every
            // program with an actor
            var loops = checker.model.Classes.Any(c => c.IsActor) ? new CallLoops(checker, std) : null;
            foreach (var error in loops is null ? [] : loops.Conditions().Concat(loops.Errors())) // U69: a condition of `when` that does more than read
            {
                bag.Add(error);
            }

            // K20: what the initial values reach that a first read computes, read the same way on every program that has one
            if (checker.model.Classes.Any(c => c.StaticFields.Any(f => f.First is not null)))
            {
                foreach (var error in new ThrowSets(checker, std, reach: true).Statics())
                {
                    bag.Add(error);
                }
            }

            // F19: what code that has to be pure reaches, read the same way on every program that asks for it
            if (checker.model.AsksForPure)
            {
                foreach (var error in new ThrowSets(checker, std, reach: true, pure: true).NotPure())
                {
                    bag.Add(error);
                }
            }

            foreach (var d in bag.Items.Where(Fails))
            {
                diagnostics.Add(d);
            }

            // E5, E6: the lints of the program, H5's, V5's, U59's, E9's and Q16's, less those a mark at their site silences, then the marks that silenced nothing
            var lints = checker.lints.Values.Concat(bag.Items.Where(d => !Fails(d)).DistinctBy(d => checker.unread.GetValueOrDefault(d, d), ReferenceEqualityComparer.Instance))
                .Concat(bag.HasNotSupported ? [] : loops?.Warnings() ?? [])
                .Concat(std is null || bag.HasErrors || bag.HasNotSupported ? [] : new ThrowSets(checker, std, reach: true, pure: true).Unused(checker.LoneCalls()))
                .Concat(bag.HasErrors || bag.HasNotSupported ? [] : checker.UnusedIndexes());
            foreach (var lint in Silenced(program.Allows, lints, judged: !bag.HasErrors && !bag.HasNotSupported))
            {
                diagnostics.Add(lint);
            }

            if (checker.mocks.Count > 0 && !bag.HasErrors && !bag.HasNotSupported)
            {
                // Y9: the swaps of the tests, on a program that builds with its real types; the trees they are read in hold no `mock`
                checker.Swaps = Mocks.Check(program, checker.model, checker.mocks, new ThrowSets(checker, std, reach: true), (tree, found) => Check(tree, found, grants, folders, std, swapped: true, release: release), diagnostics);
            }

            return checker;
        }
    }

    /// <summary>
    /// U30: the readings after the first of a program with a block of <c>on crash</c>, after which a <c>Reason</c> that still grows counts as
    /// not found: the program is read at most this count and one more times, the first among them, besides a reading made only for its
    /// sets at each such reading whose errors stand in blocks alone (<see cref="Check(ProgramSyntax, DiagnosticBag)"/>).
    /// </summary>
    private const int CrashReadings = 4;

    /// <summary>Whether the two lists hold the same types, in any order.</summary>
    private static bool SameTypes(IReadOnlyList<KurzType> a, IReadOnlyList<KurzType> b) =>
        a.Count == b.Count && a.All(t => b.Any(u => Types.Same(t, u)));

    /// <summary>The functions of other folders that the file's qualified calls picked (design record, section 2), each once.</summary>
    public IReadOnlyList<FunctionSymbol> FolderCalls => folderCalls.Distinct().ToList();

    private enum Flow
    {
        /// <summary>The statement can end and the next one run.</summary>
        Completes,

        /// <summary>The end of the statement cannot be reached: <c>return</c>, <c>throw</c>, <c>break</c>, <c>continue</c>, branches that all leave, the branch a constant condition takes where it leaves, or a <c>while</c> whose condition is the constant <c>true</c> with no <c>break</c> of its own that can be reached.</summary>
        Ends,
    }

    /// <summary>A function, a lambda or the top-level code while its body is checked.</summary>
    private sealed class Frame
    {
        public Frame? Outer { get; init; }

        public Scope? CapturedScope { get; init; }

        public bool IsLambda { get; init; }

        public bool IsTopLevel { get; init; }

        /// <summary>K7: the class whose method this frame checks, with its instance as <c>this</c>; a lambda inside the method finds it through <see cref="Outer"/>.</summary>
        public ClassSymbol? Class { get; init; }

        /// <summary>U72, U47: the method of <see cref="Class"/> whose body this frame checks, null for a lambda's body and outside a method.</summary>
        public FunctionDeclaration? Method { get; init; }

        /// <summary>Section 4 with K21: the class and the interface of the <c>impl</c> block whose method this frame checks, which reads no instance in the build; a lambda inside the method finds it through <see cref="Outer"/>.</summary>
        public (ClassSymbol Class, InterfaceSymbol Face)? Impl { get; init; }

        /// <summary>K7: the field of <see cref="Class"/>'s body whose default this frame checks, which reads the fields above it alone.</summary>
        public FieldSymbol? Initializing { get; init; }

        /// <summary>K7: set where <see cref="Class"/>'s member being checked is <c>static</c>, a method or a field's initial value, which has no instance.</summary>
        public bool Static { get; init; }

        /// <summary>F20: the place of the function declared inside a block whose body this frame checks; a lambda inside it finds it through <see cref="Outer"/>, null in any other code.</summary>
        public InnerPlace? Inside { get; init; }

        /// <summary>
        /// K14: <c>: this(...)</c> or <c>: base(...)</c> where this frame checks a constructor's arguments to it, which read the constructor's
        /// parameters while no instance exists yet; set with <see cref="Static"/>, since they are a place of <c>static-mismatch</c> (§4).
        /// </summary>
        public string? Chain { get; init; }

        /// <summary>K14: the constructor of <see cref="Class"/>'s body this frame checks, with the marks of the fields it assigns; a lambda inside it finds it through <see cref="Outer"/>.</summary>
        public Building? Building { get; init; }

        /// <summary>F15 with K14: in a constructor's body and in a field's default, the variable the lambdas there take each field's value through (<see cref="HeldField"/>).</summary>
        public Dictionary<FieldSymbol, VariableSymbol> HeldFields { get; } = new(ReferenceEqualityComparer.Instance);

        /// <summary>The result the body has to produce; null while a lambda's is still to be inferred from its first <c>return</c>.</summary>
        public KurzType? ReturnType { get; set; }

        /// <summary>E1: set for a lambda where a type stands that was reported or is not read, so that a <c>null</c> its body gives has no error of its own (N6).</summary>
        public bool AtUnreadType { get; init; }

        /// <summary>T19, T33 (issue K1095): in a copy, <see cref="ReturnType"/> as the function's text writes it, of a lambda by the function type it stands for (<see cref="GiveText"/>); null where nothing there writes one.</summary>
        public KurzType? ResultText { get; init; }

        /// <summary>T27: set for the body of a lambda that a call reads for what it gives, before the lambda has a type (<see cref="InferResults"/>).</summary>
        public BodyResults? Results { get; init; }

        /// <summary>F13: takes the types of the values the body of a lambda gives while an overload is picked by it (<see cref="ReadUnder"/>).</summary>
        public BodyResults? Gave { get; init; }

        /// <summary>T19, T33 (issue K1095): in a copy, of a lambda, the type of each value its body gives as the function's text writes it, null for one it writes none of (<see cref="Gave"/>).</summary>
        public List<KurzType?> Texts { get; } = [];

        /// <summary>T27: what the bodies of the lambdas in this function gave the calls around them, kept in the frame of the function around every lambda (<see cref="LambdaGives"/>).</summary>
        public Dictionary<LambdaExpression, List<LambdaResult>> LambdaResults { get; } = new(ReferenceEqualityComparer.Instance);

        public int LoopDepth { get; set; }

        /// <summary>O2, E9: how many calls of the body so far can pass a case on out of it.</summary>
        public int Passed { get; set; }

        /// <summary>
        /// O5 with C7: the <see cref="LoopDepth"/> at which the condition of a <c>while</c> this frame checks stands, -1 where it checks
        /// none; a <c>break</c> or a <c>continue</c> with no label at that depth, outside every loop inside the condition, which each
        /// round reads, is <c>break-outside-loop</c>, as Rust refuses one (E0590) (§5, assumed).
        /// </summary>
        public int ConditionLoops { get; set; } = -1;

        public int Line { get; init; }

        public List<TypeParameterSymbol> TypeParameters { get; init; } = [];

        /// <summary>T33: the copy whose body this is, which binds the names of its function's type parameters to its type arguments.</summary>
        public Copy? Copy { get; init; }

        /// <summary>J12, D16: the constants of the fields a body field's initializer reads by name, where the checker folds it for an entry (<see cref="FoldBody"/>).</summary>
        public IReadOnlyDictionary<string, ConstantArgument>? Folding { get; init; }

        /// <summary>F16: the names of the top-level variables, which a top-level function neither reads nor declares.</summary>
        public HashSet<string>? Reserved { get; init; }

        public Scope Scope { get; set; } = new();

        /// <summary>The variables of the functions around this lambda that its body reads (F11, F15).</summary>
        public HashSet<VariableSymbol> Captures { get; } = [];

        /// <summary>N3, N7: the variables and paths of fields that the flow of the code shows are not null where the checker reads; a lambda starts with what held where it was made (F15).</summary>
        public ImmutableHashSet<NullPath> Known { get; set; } = [];

        /// <summary>U12, section 6: the regions of the variables and the moves that may have ended them, joined where <see cref="Known"/> is; a lambda starts with what its code saw moved (F15).</summary>
        public MoveState Moves { get; set; } = MoveState.Empty;

        /// <summary>N3: the loops around the code being read, innermost last, with what held at each <c>break</c> and <c>continue</c> of theirs that can be reached.</summary>
        public List<LoopExits> Loops { get; } = [];

        /// <summary>U29: set for the body of the block of <c>on crash</c>, whose decisions end its paths; a lambda inside it decides nothing.</summary>
        public bool Deciding { get; init; }

        /// <summary>F3, N3: set while the statement being read follows, in a block around it, a statement whose end cannot be reached, or stands in a branch that a constant condition never takes, so that a <c>break</c> or a <c>continue</c> there is never reached and counts for no loop, as C# reads reachability.</summary>
        public bool Unreached { get; set; }

        /// <summary>U46, J15: the <c>attempt</c> whose block this lambda is, which a use of <c>every</c> in it reads (<see cref="StartsJobs"/>).</summary>
        public AttemptExpression? Attempt { get; init; }

        /// <summary>U47 with Z5: the variables from around the block of <see cref="Attempt"/> that the block takes with <c>move</c>, each a region of the block's own (<see cref="TakenAtBlock"/>).</summary>
        public HashSet<VariableSymbol>? Takes { get; init; }

        /// <summary>J2, J15: set for the template of a keyword read where it is declared (<see cref="StandIn"/>), whose use of <c>every</c> each use of the keyword decides (<see cref="StartsJobs"/>).</summary>
        public bool Template { get; init; }
    }

    private sealed class Scope
    {
        public Scope? Parent { get; init; }

        public Dictionary<string, VariableSymbol> Variables { get; } = new(StringComparer.Ordinal);
    }

    // ---- diagnostics ------------------------------------------------------------------------------

    private void Add(Diagnostic diagnostic)
    {
        diagnostic = WithoutQueryNames(diagnostic);
        if (sinks.Count > 0)
        {
            sinks.Peek().Add(diagnostic);
        }
        else
        {
            diagnostics.Add(diagnostic);
        }
    }

    private void Report(string id, int line, string message) => Add(Diagnostic.Error(id, line, message));

    /// <summary>T40, C9, C11: reports values that have no one type where no type stands around them, which the type of a parameter answers (<see cref="UnderSides"/>).</summary>
    private void ReportApart(object form, int line, string message)
    {
        var error = Diagnostic.Error(ErrorIds.TypeMismatch, line, message);
        apart[error] = form;
        Add(error);
    }

    /// <summary>The errors <see cref="ReportApart"/> reported, each with the form whose values it is about, as <see cref="FormOf"/> names it.</summary>
    private readonly Dictionary<Diagnostic, object> apart = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// A value of <paramref name="from"/> where <paramref name="to"/> is required: the id <see cref="Types.MismatchId"/> gives, and
    /// <paramref name="text"/> with the rules it cites, <paramref name="rule"/> where the place has one, then the rule of that id
    /// (<see cref="Types.MismatchRule"/>).
    /// </summary>
    private void ReportMismatch(KurzType from, KurzType to, int line, string text, string? rule = null)
    {
        if (from is TypeParameterType limited && to is InterfaceType face && limited.Symbol.Limits.Contains(face.Symbol))
        {
            // T19 with A10: a limit that a type meets by its text alone holds values of types without the interface (Types.Assignable)
            NotSupported(line, $"a value of `{limited.Symbol.Name}` where its limit `{face.Symbol.Name}` is required, which a type meets by its text alone (A10, T19)");
            return;
        }

        if (from is InterfaceType extending && to is InterfaceType extended && ReferenceEquals(extending.Symbol.Base, extended.Symbol))
        {
            // K21: the build reads no value of an interface as the `closed` interface it extends (names none)
            NotSupported(line, $"a value of `{extending.Symbol.Name}` where `{extended.Symbol.Name}`, the `closed` interface it extends, is required (K21)");
            return;
        }

        var way = Types.SecretOf(from) is { } held && Types.Assignable(held, to) ? ": `Declassify()` gives the plain value"
            : Types.SecretOf(Types.NonNull(to) ?? to) is { } wanted && Types.Assignable(from, wanted) ? ": `Secret(...)` makes a secret of it"
            : ""; // H8: the one way out, or the one way in
        Report(Types.MismatchId(from, to), line, $"{text}{way} ({(rule is null ? "" : rule + ", ")}{Types.MismatchRule(from, to)}{(way.Length > 0 ? ", H8" : "")})");
    }

    private void NotSupported(int line, string construct) => Add(Diagnostic.NotSupported(line, construct));

    /// <summary>
    /// Diagnostics of what follows go into a list of their own, which <see cref="Pop"/> closes; <paramref name="drops"/> where the caller drops the
    /// list whole (E1), or reads it as the check of a template at its declaration, a copy no program runs (<see cref="StandIn"/>, J2), so that a
    /// use of <c>retry</c> read there is no use whose block the walk for messages reads (J14).
    /// </summary>
    private void Push(bool drops = false)
    {
        sinks.Push([]);
        dropped.Push(drops);
    }

    /// <summary>Whether a diagnostic of a captured list fails what was read, which a variable nobody read does not in the default build (V5).</summary>
    private static bool Fails(Diagnostic diagnostic) => diagnostic.Kind != DiagnosticKind.Warning;

    /// <summary>Ends the capture; the diagnostics are kept when <paramref name="commit"/>, dropped otherwise.</summary>
    private List<Diagnostic> Pop(bool commit)
    {
        var list = sinks.Pop();
        if (dropped.Pop())
        {
            droppedLists.Add(list);
        }

        if (commit)
        {
            foreach (var d in list)
            {
                Add(d);
            }
        }

        return list;
    }

    /// <summary>
    /// E1: <paramref name="list"/>, which <see cref="Pop"/> gave back, dropped whole by a caller that decides it after the read, as the
    /// <c>drops</c> of <see cref="Push"/> marks a list its caller drops whatever the read finds, so that a use of <c>retry</c> read into it
    /// is no use whose block the walk for messages reads (J14).
    /// </summary>
    private void Dropped(List<Diagnostic> list) => droppedLists.Add(list);

    // ---- the passes ------------------------------------------------------------------------------

    /// <summary>A line as a message's text names it, with its file in a program of several (F10, <see cref="SourceText.Lined"/>).</summary>
    internal string Lined(int line) => source?.Lined(line) ?? $"line {line}";

    /// <summary>The line of a declaration as a message's text names it: of the program's, <see cref="Lined"/>, and of one <c>std/</c> declares, whose lines are no lines of the program, with its own file.</summary>
    private string DeclaredAt(int line, bool ofStd) => ofStd && std?.source is { } theirs ? $"line {line} of {theirs.Name}" : Lined(line);

    /// <summary> F5, F10: the top-level code of a program stands in one file, where it starts, as C#'s top-level statements do (CS8802);
    /// the first statement of each further file that holds some is <c>second-top-level</c> (section 8).
    /// </summary>
    private void RefuseSecondTopLevel(IReadOnlyList<Statement> statements)
    {
        if (source is not { Files.Count: > 1 } files)
        {
            return;
        }

        var starts = statements.Where(IsTopLevelCode).GroupBy(s => files.Place(s.Line).File).Select(g => g.First()).ToList();
        foreach (var s in starts.Skip(1))
        {
            Report(ErrorIds.SecondTopLevel, s.Line, $"the program starts at {Lined(starts[0].Line)}, and its top-level code stands in that one file: move this statement there, or into a function (F5, F10)");
        }
    }

    /// <summary>
    /// F5: whether a statement at the top level of a file is code that runs there and no declaration: no state outside a function (R13), no
    /// list that the uses of a keyword fill (J12), no use that declares names (J17) and none that only adds an entry to such a list.
    /// </summary>
    internal static bool IsTopLevelCode(Statement s) => s switch
    {
        FunctionDeclaration or TypeDeclaration or ExternBlock or UseStatement or TestDeclaration or RunValueDeclaration or ConstAssertStatement or CacheDeclaration or KeywordDeclaration => false,
        VariableDeclaration v => !IsState(v) && !v.Filled,
        Block { Entry: true } => false,
        Block { Expands: not null } use => use.Declares is null && use.Statements.Count > 0,
        _ => true,
    };

    /// <summary>R7, R16, J10: the text of an error that a grant ends, which names the line that gives it, whatever form the program has.</summary>
    private static string NeedsGrant(string what, string grant, string rules) =>
        $"{what} needs the grant `allow {grant}`, a line of `project.kz` in a folder built as one program ({rules})";

    private void Run(ProgramSyntax program)
    {
        (source, Read) = (program.Source, program);
        readInside = program.ReadInside;
        HideTypes(program); // F9
        RefuseSecondTopLevel(program.Statements);
        foreach (var keyword in program.Keywords.Where(_ => !allowKeywords))
        {
            // J10: a package that defines keywords needs `allow keywords` (record section 9)
            Report(ErrorIds.KeywordGrant, keyword.Line, NeedsGrant("a `keyword`", "keywords", "J10"));
        }

        stdKeywords.UnionWith(program.StdKeywords);
        readsStd = program.Std;
        DeclareKeywords(program.StdKeywords.Concat(program.Keywords)); // J11: before every expression, a use as an expression among them; J14: `std/`'s first

        // T15, D18, S1, C6, X7, H7: the data types of the case `string.FromUtf8` returns besides its string, of the case an enum's `From`
        // returns besides its value, of the case a call on a file returns where it failed, of the entry of a loop over a map and of the cases
        // a number type's `Parse` and `Hex.Decode` return where they read nothing, declared before the file's own types, so that a
        // declaration of their names is `redeclared` (V9; section 4; section 12; for `Entry` an assumption of section 4, C6, and for the four
        // names of X7 and H7 an assumption of section 12)
        foreach (var s in BuiltInTypes.Statements)
        {
            DeclareType((TypeDeclaration)s);
        }

        // W1: the types of `std/` the prelude names, as `std/` declares them, so that a value of one is of the same type in the file and in
        // `std/`, declared before the file's own types, so that a declaration of their names is `redeclared` (V9)
        DeclarePrelude();

        // U1: an actor reads an interface after its name that the file declares after it (`NamesReadInterface`)
        fileInterfaces.UnionWith(program.Statements.OfType<TypeDeclaration>().Where(t => t.Kind == TypeDeclarationKind.Interface).Select(t => t.Name));

        // F6: the functions and data types of the file are visible in the whole file, so their names are declared before
        // anything is checked, in source order, so that a name declared twice is `redeclared` at the later declaration (V9)
        foreach (var s in program.Statements)
        {
            switch (s)
            {
                case TypeDeclaration t:
                    DeclareType(t);
                    break;
                case FunctionDeclaration f when !IsInnerOfValue(f):
                    DeclareFunction(f);
                    break;
                case ExternBlock e:
                    DeclareCFunctions(e);
                    break;
                case VariableDeclaration v when IsState(v):
                    DeclareState(v);
                    break;
                case UseStatement u when folders.TryGetValue(u.Target, out var folder):
                    used[u.Target] = folder; // F10: before the bodies are checked, which call the folder's functions
                    uses.Add(u);
                    break;
                case TestDeclaration t:
                    DeclareTest(t); // Y1: a second test of one name is the second one's error
                    break;
                default:
                    break;
            }
        }

        RefuseUnreadBases();
        FindBaseCycles();
        pendingPointees = [];
        foreach (var symbol in dataDeclared.Concat(refusedTypes))
        {
            // T19: every data type's limits before any type is resolved, since a use of a generic data type checks its arguments
            typeContext = symbol.TypeParameters;
            foreach (var (p, parameter) in symbol.Declaration.TypeParameters.Zip(symbol.TypeParameters))
            {
                ResolveLimits(p, parameter);
            }

            typeContext = null;
        }

        foreach (var symbol in classDeclared.Where(c => c.IsGeneric))
        {
            // T19: a generic class's limits with a data type's, since a use of it checks its arguments
            typeContext = symbol.TypeParameters;
            foreach (var (p, parameter) in symbol.Declaration.TypeParameters.Zip(symbol.TypeParameters))
            {
                ResolveLimits(p, parameter);
            }

            typeContext = null;
        }

        ResolveUnions(); // D22: once every type is declared and before any type a union stands in is resolved

        foreach (var symbol in dataDeclared.Concat(refusedTypes))
        {
            ResolveData(symbol);
        }

        DeclareDataBodies(); // D16: before the signatures, which its methods' functions join
        ResolveCaseAttributes(); // D25: once every attribute's base is known
        JudgeFieldTypes(); // T33, D25: once the attributes of every field are known
        DeclareUnionBodies(); // D24: as a data type's
        DeclareInnerOfValues(program.Statements); // F20: the functions the blocks of those methods declare

        ResolveInterfaceBases(); // K21: before the classes, which name the interfaces

        foreach (var symbol in classDeclared)
        {
            ResolveClass(symbol); // K1
        }

        DeclareImpls(); // section 4 with K21: once every class has its base, its fields and the interfaces it names
        foreach (var symbol in classDeclared.Where(c => c.IsGeneric))
        {
            symbol.Refill(); // T19: an instance named before the class's fields and interfaces were resolved takes them now, for the keys and the limits judged here
        }

        JudgeUnresolvedKeys(); // K12, M9: the keys of the maps in the fields read before
        JudgeLimits(last: false); // T19: the type arguments in the declarations read before
        RefuseUnnamedBases(); // K21: once every class has the interfaces of its `impl` blocks
        RefuseUnreadActors(); // U1: once every type is resolved
        foreach (var symbol in classDeclared.Where(c => c.IsActor))
        {
            ReadLends(symbol); // U71: once the types of the fields are known, which say which of them are lent, and before every body
        }
        RefuseChainMembers(); // K6, K7, K18: once every base is known

        JudgePendingPointees();
        ResolveCFunctions();
        foreach (var f in functions.Values.SelectMany(list => list).Concat(refused))
        {
            ResolveSignature(f);
        }

        ResolveMethods(); // K7
        RefuseModifiedFunctions();
        CheckDuplicateFunctions();
        MakeDataMethodViews(); // D16: of the methods no duplicate took out (F12)
        MakeUnionMethodViews(); // D24: as a data type's
        JudgeLimits(last: true); // T19, A10: once every type has its `Text()`
        RegisterDeclaredNames(program.Statements); // J17: before any value is read, which may name one
        RegisterCaches(program.Statements); // J16: after the names of J17, which a cache's name may meet (C10)
        ResolveCaches(); // J16: before any value and any template, which may read a cache
        RegisterRunValues(program.Statements); // Y15: after the caches, whose names they may meet
        DeclareStates();
        CheckEnumNumbers(); // before every value, which may be one of these: a `static mut` too holds a set by its bits
        CheckFlagsNumbers();
        CheckStates();
        CheckDefaults();
        CheckClassDefaults();
        CheckMethodDefaults(); // F12, K7
        CheckDeclarationClauses(program.Statements); // U39
        CheckStaticFields(); // K18: before every body, which reads their types
        CollectReserved(program.Statements);
        RefuseReservedTypeParameters(); // F16
        CheckInnerNames(program.Statements); // F20, V9: once every name of the file is known
        CheckTemplatesOnce(); // J7, J2: here, or before a declared name a default reads is made
        MakeDeclaredNames(); // J17: before every body and the top-level code, which read the names
        CheckCaches(); // J16: after the names of J17, which its values may read, and before every body, which reads the caches
        CheckRunValues(program.Statements); // Y15: before the tests' bodies and rows, which read them
        RefuseEntriesWithoutValue(); // J12
        CheckFieldDefaults(); // K7

        CheckCaseConditions(); // O12: before every body, whose calls read them
        FindReaders();
        bodiesReadable = true;
        foreach (var f in functions.Values.SelectMany(list => list).Concat(duplicates).Concat(refused).Concat(unreadOverloads))
        {
            CheckGeneric(f);
        }

        CheckTestBodies(); // Y5, Y7
        CheckMethodBodies(); // K7
        JudgePassedOn(); // U47: once every `attempt` of an actor's method is read
        CheckInterfaceContracts(); // I4
        CheckConstructorBodies(); // K14
        CheckTypeBlocks(); // U27, U28: the block of a policy after an actor's name
        JoinPassingReaders();
        FindGrowingCycles(); // T34: after the readers are known, of which it reads the calls in a loop over `T.Fields` alone

        frame = new Frame { IsTopLevel = true, ReturnType = Types.Void, Line = 1 };
        // S13: `args`, the program's arguments without its name, which the top-level statements alone see, as a parameter of the top-level
        // code, never `unused-variable` (V13) and no name a function cannot declare
        var arguments = new VariableSymbol("args", new ListType(Types.String), false, VariableKind.Parameter, 0);
        frame.Scope.Variables[arguments.Name] = arguments;
        model.RecordArguments(arguments);
        model.RecordTopLevel(program.Statements);
        foreach (var s in program.Statements)
        {
            CheckStatement(s);
        }

        foreach (var v in frame.Scope.Variables.Values.Where(v => !ReferenceEquals(v, arguments)))
        {
            topLevel[v.Name] = v.Type;
        }

        ReportUnused(frame.Scope);
        ReportUnusedRunValues();
        MakeCopies();
        ReportConditions(); // O12: after every call, the copies' among them
        MakeInstancesOfGenericCode(); // R2, T19: after every call, which gives its callee's type parameters their types
        RefuseRunawayClasses(); // T19: after every body, which can name an instance
        CheckReferenceCycles(); // R2, R4, R9: after every body, the copies' among them, when the lambdas of the file are known
        RefuseRetryMessages(); // J14: after every body, whose calls it reads
        RefuseCallsThatReadUnmade(); // J17: after every body, whose calls and reads it follows
        OncePerTemplate(); // J7: after every use, whose reports it reads
    }

    /// <summary>A type's name the checker does not read: a type of chapter 7, a flags type or a data type it does not read.</summary>
    private bool IsUnreadType(string name) => unsupportedTypes.Contains(name);

    /// <summary>T33: a member of a type parameter, or of the name a copy binds, that reads its type and that the checker does not read as a value:
    /// <c>T.Item</c> and the other parts that are types are <c>syntax</c> there (<see cref="PartWritten"/>), <c>T.Fields</c>, <c>T.Cases</c>,
    /// <c>T.Values</c> and <c>T.Make</c> <c>not supported</c>. <c>T.Kind</c> of a copy is read (<see cref="KindOfCopy"/>).</summary>
    private bool UnreadTypeMember(string name, string member, int line)
    {
        if ((TypeParameter(name) is null && BoundType(name) is null) || !IsTypeMember(member))
        {
            return false;
        }

        if (IsTypePart(member))
        {
            Report(ErrorIds.Syntax, line, $"`{name}.{member}` is a type, and no value stands here: it stands where a type does, `Read<{name}.{member}>(text)` (T33)");
            return true;
        }

        NotSupported(line, IsWalked(member) ? $"`{name}.{member}` anywhere but after `in` in a `for` loop (T33)" : $"reading a type in generic code, `{name}.{member}` (T33)");
        return true;
    }

    /// <summary>S17 to S21: the names of processes, which every file sees (section 12), so that a file's own declaration of one is
    /// <c>redeclared</c> (V9); <c>ProcessOutput</c>, <c>ExitStatus</c>, <c>ExitError</c> and <c>Stdio</c> are types of <see
    /// cref="BuiltInTypes"/>.</summary>
    private static bool IsProcessName(string name) => ProcessNames.Contains(name);

    private static readonly string[] ProcessNames = ["Command", "ChildProcess"];

    /// <summary>S19: <c>ChildProcess</c> where a value stands, a type with no functions and no value, whose child a command's <c>Spawn()</c> starts.</summary>
    private bool ProcessNameAsValue(string name, int line)
    {
        if (name != "ChildProcess")
        {
            return false;
        }

        Report(ErrorIds.UnknownName, line, "`ChildProcess` is a type with no functions: a command's `Spawn()` starts a child (S19, V10)");
        return true;
    }

    /// <summary>S23: a call of <c>Environment.Exit</c>, after which no path goes on (section 12).</summary>
    private bool IsExit(Expression e) =>
        e is CallExpression { Callee: MemberAccess { Target: NameExpression { Name: "Environment" }, Member: "Exit" } } && Lookup("Environment").Variable is null;

    /// <summary>A name the checker does not read where a value or a call stands: an unread type's or a function's with a modifier of a method.</summary>
    private bool IsUnreadName(string name) => IsUnreadType(name) || unreadFunctions.Contains(name);

    /// <summary>Runs <paramref name="check"/>, with its diagnostics dropped where <paramref name="f"/> is a function the checker does not read (K7, M6).</summary>
    private void Unread(FunctionSymbol f, Action check)
    {
        var unread = modifiedFunctions.Contains(f);
        if (unread)
        {
            Push(drops: true);
        }

        check();
        if (unread)
        {
            Pop(commit: false);
        }
    }

    /// <summary> J7: a template reads the functions and the types of the file, and a variable of the file that it names, one at the
    /// outermost level of the top-level code or state outside a function (R13), is an error at its declaration, at the line where the
    /// template writes it, as a top-level function reads no top-level variable (F16; record section 9; assumed: the id `unknown-name`, as
    /// F16's, and the line of the name in the template). Each use of such a keyword reports nothing more (E1, <see
    /// cref="CheckExpansion"/>).
    /// </summary>
    private void RefuseTemplatesThatNameVariables()
    {
        foreach (var keyword in keywordsByWord.Values)
        {
            foreach (var (name, line) in keyword.Free.Where(f => reservedTopLevel.Contains(f.Key) || statics.ContainsKey(f.Key)))
            {
                Report(ErrorIds.UnknownName, line, $"`{name}` is a variable of the file, which the template of `{keyword.Word}` does not read: a template reads the functions and the types of the file, and takes a value as a slot (J7)");
                keywordsRefused.Add(keyword.Word);
            }
        }
    }

    /// <summary> J12: a template with <c>into</c> that ends in a call with no value is <c>keyword-place</c> at the keyword's declaration, with J11's
    /// text (record section 9), once for each keyword, whether or not the file
    /// uses the keyword, as J8 reads a template where it is declared, and a use of it as
    /// an expression reports its own <c>keyword-entry</c> beside it. The template's value is read there once, on a copy of the template, its
    /// expression slots variables of their types, as a function's parameters are, in a capture of its own whose diagnostics are dropped, since the
    /// check at the declaration reports them (<see cref="StandIn"/>, J2); a keyword whose template names a variable of the file reports nothing more
    /// (J7).
    /// </summary>
    private void RefuseEntriesWithoutValue()
    {
        foreach (var keyword in keywordsByWord.Values.Where(k => k.Fills && !keywordsRefused.Contains(k.Word)))
        {
            if (TemplateValue(keyword) is { IsError: false } value && Types.IsVoid(value.Type) && entriesWithoutValue.Add(keyword.Word))
            {
                Report(ErrorIds.KeywordPlace, keyword.Line, $"`{keyword.Word}` cannot stand as an expression: its template ends in no expression (J11)");
            }
        }
    }

    /// <summary>
    /// J12: the type of a template's value, its last expression, read on a copy of the template, as <see cref="StandIn"/> reads one, with
    /// its expression slots as variables of their types; null where it ends in none.
    /// </summary>
    private Typed? TemplateValue(KeywordDeclaration keyword)
    {
        var template = SyntaxCopy.Copy(Parser.EndingInValue(keyword.Template), (_, _) => null, (_, _) => null);
        if (template.Statements is not [.., ExpressionStatement last])
        {
            return null; // the parser reported it (J12)
        }

        IEnumerable<KeywordSlot> Slots(IEnumerable<KeywordElement> pattern) => pattern.SelectMany(e => e switch
        {
            KeywordSlot { Kind: KeywordSlotKind.Expression } slot => [slot],
            KeywordOptional optional => Slots(optional.Elements),
            _ => Enumerable.Empty<KeywordSlot>(),
        });

        var around = frame;
        frame = new Frame { ReturnType = Types.Void, Line = keyword.Line, Reserved = ReservedAt(keyword.Line), TypeParameters = TypeSlotParameters(keyword) };
        Push(drops: true);
        try
        {
            PushScope();
            foreach (var slot in Slots(keyword.Pattern))
            {
                Declare(slot.Name, Resolve(slot.Type!), false, VariableKind.Parameter, slot.Line, slot);
            }

            foreach (var s in template.Statements.SkipLast(1))
            {
                CheckStatement(s);
            }

            var value = CheckExpression(last.Expression, null);
            PopScope();
            return value;
        }
        finally
        {
            Pop(commit: false);
            frame = around;
        }
    }

    /// <summary> J2: a template checked where the keyword is declared with every set of its groups, 2^n sets for n parts that groups name,
    /// the set with every group among them and a template with no group its one set: an error such a check finds is the declaration's, at
    /// its line in the template, once, and each use of the keyword reports nothing more (E1), whether a file uses it or not (record section
    /// 9; assumed: a template with no group, the build's reading of 2^n with n = 0). An error of a set with
    /// groups left out that the set with every group does not have names the parts of the first set that found it. A declaration whose error
    /// the parser reported is read no further (E1). A lint counts as an error does there: a call of the template is the lint once for its
    /// declaration, in however many sets it stands, since each set is a parse of its own (H5).
    /// </summary>
    private void CheckTemplates()
    {
        // J14: a template of `std/` is checked once, at its declaration in the check of `std/`, which reads the `Crashed` that `std/` declares
        // (StdType), and not again in each file that reaches it
        foreach (var keyword in keywordsByWord.Values.Where(k => !k.Broken && !stdKeywords.Contains(k) && !keywordsRefused.Contains(k.Word)))
        {
            var reported = new HashSet<Diagnostic>();
            var earlier = keyword.Omissions.Count > 0 ? new HashSet<Expression>(lints.Keys, ReferenceEqualityComparer.Instance) : null;
            var linted = new HashSet<Diagnostic>();
            foreach (var d in StandIn(keyword, keyword.Template).Where(reported.Add))
            {
                Add(d);
                if (Fails(d))
                {
                    keywordsRefused.Add(keyword.Word);
                }
            }

            foreach (var (leftOut, unbound, template) in keyword.Omissions)
            {
                linted.UnionWith(KeepLints(earlier!, linted));
                foreach (var d in StandIn(keyword, template, unbound).Where(reported.Add))
                {
                    Add(d with { Message = $"{d.Message}, where a use leaves out {leftOut} (J2)" });
                    if (Fails(d))
                    {
                        keywordsRefused.Add(keyword.Word);
                    }
                }
            }

            if (earlier is not null)
            {
                KeepLints(earlier, linted);
            }
        }
    }

    /// <summary>
    /// H5 with J2: takes the lints that the last reading of a template gave, those of no expression of <paramref name="earlier"/>, which takes
    /// them up, and drops each that a reading before it gave, one of <paramref name="linted"/>; returns the others, two calls on one line of
    /// that reading among them, each a lint of its own.
    /// </summary>
    private List<Diagnostic> KeepLints(HashSet<Expression> earlier, HashSet<Diagnostic> linted)
    {
        var kept = new List<Diagnostic>();
        foreach (var (at, lint) in lints.Where(l => earlier.Add(l.Key)).ToList())
        {
            if (linted.Contains(lint))
            {
                lints.Remove(at);
            }
            else
            {
                kept.Add(lint);
            }
        }

        return kept;
    }

    /// <summary> J2: the errors and the forms not supported of a template read where its keyword is declared, in a capture of its own: its
    /// expression slots variables of their types, as a function's parameters are (<see cref="TemplateValue"/>), its type slots type
    /// parameters with no limit (<see cref="TypeSlotParameters"/>), each block slot an empty block, the block of a use that writes nothing,
    /// and a name slot's variable never <c>unused-variable</c>, since the block of a use may read it (assumed:
    /// the build's readings of each slot). A template that ends in an expression ends in its value (J11), read as <see cref="TemplateValue"/>
    /// reads it, and a statement that is a call, an <c>else</c>, an <c>attempt</c>, a <c>match</c> or a <c>loop</c> as a statement, a
    /// <c>loop</c> since its breaks' values can be the values of the blocks a use writes, as <c>retry</c>'s are, and a use of another keyword
    /// whose template ends in one of them as that use as a statement (assumed: the build's readings of the template's end, J2 and record
    /// section 9, beside C11's <c>loop</c> used as a statement). The names the template declares are its own, fresh at each use (J7), so that
    /// no name of the top-level code is reserved in it (F16): a variable of the file that it names was refused before this check.
    /// An expression slot of a part the set leaves out, <paramref name="unbound"/>, is no variable, as a use that leaves the part out binds
    /// none, so that the template's read of it outside a group of its part is <c>unknown-name</c> here (<see cref="LeftOutSlot"/>), whatever
    /// the file declares of its name, and so is a name slot of such a part that the template reads.
    /// </summary>
    private List<Diagnostic> StandIn(KeywordDeclaration keyword, Block template, IReadOnlySet<string>? unbound = null)
    {
        var slots = Parser.Slots(keyword.Pattern).ToList();
        var blocks = slots.Where(s => s.Kind is KeywordSlotKind.Block or KeywordSlotKind.DetachedBlock).Select(s => s.Name).ToHashSet(StringComparer.Ordinal);
        static bool AsStatement(Block b) => b.Statements is [.., ExpressionStatement { Expression: var last }] && Unwrap(last) switch
        {
            CallExpression or ElseExpression or AttemptExpression or MatchExpression or LoopExpression => true,
            KeywordExpression { Query: true } q => q.Changes is not null, // Q1, Q9: a query is a value, and one that changes rows a statement too
            KeywordExpression k => AsStatement(k.Expansion), // a use of another keyword that ends in one, read as its use as a statement is
            _ => false,
        };

        var ending = Parser.EndingInValue(template);
        var read = SyntaxCopy.Copy(AsStatement(ending) ? template : ending, (_, _) => null, (s, _) => s is ExpressionStatement { Expression: NameExpression n } && blocks.Contains(n.Name) ? new Block(s.Line, [], s.Line) : null);
        var value = read.Statements is [.., ExpressionStatement { Expression: var last }] && !AsStatement(read) ? last : null;
        SyntaxCopy.Walk(
            read,
            e =>
            {
                if (e is CallExpression call)
                {
                    model.RecordStandIn(call); // the copy no program runs: its calls set no flag of what the program reads at its start
                }
                else if (e is AttemptExpression attempt)
                {
                    model.RecordStandIn(attempt);
                }
            },
            s =>
            {
                if (s is Block { Parallel: true } block)
                {
                    model.RecordStandIn(block); // nor do its `parallel` blocks
                }
            });
        var around = (frame, readByUse, standingIn, leftOutSlots);
        frame = new Frame { ReturnType = Types.Void, Line = keyword.Line, Template = true, TypeParameters = TypeSlotParameters(keyword) };
        readByUse = slots.Where(s => s.Kind == KeywordSlotKind.Name).Select(s => s.Name).ToHashSet(StringComparer.Ordinal);
        standingIn = keyword;
        leftOutSlots = unbound is null ? null : keyword.Pattern.OfType<KeywordOptional>()
            .SelectMany(p => Parser.Slots(p.Elements).Where(s => unbound.Contains(s.Name)).Select(s => (s.Name, Part: ((KeywordWord)p.Elements[0]).Word)))
            .ToDictionary(e => e.Name, e => e.Part, StringComparer.Ordinal);
        Push(drops: true);
        try
        {
            PushScope();
            foreach (var slot in slots.Where(s => s.Kind == KeywordSlotKind.Expression && !(unbound?.Contains(s.Name) ?? false)))
            {
                Declare(slot.Name, Resolve(slot.Type!), false, VariableKind.Parameter, slot.Line, slot);
            }

            foreach (var slot in slots.Where(s => keyword.Reads.Contains(s.Name) && !(unbound?.Contains(s.Name) ?? false)))
            {
                // J7: a name slot the template reads names what the use's name names, which no declaration knows, so that what the template
                // does with it is checked at each use (J4; record section 9); one of a part the set leaves out names nothing, as an
                // expression slot's does
                DeclareUnreadable(slot.Name, VariableKind.Parameter, slot.Line, slot);
            }

            foreach (var s in value is null ? read.Statements : read.Statements.SkipLast(1))
            {
                CheckStatement(s);
            }

            if (value is not null)
            {
                CheckExpression(value, null);
            }

            PopScope();
        }
        finally
        {
            (frame, readByUse, standingIn, leftOutSlots) = around;
        }

        return Pop(commit: false);
    }

    /// <summary> J2, J5: in the check of a set of parts left out (<see cref="StandIn"/>), a name that is an expression slot of a part the
    /// set leaves out and that no variable of the template's own takes, so that its read, as a value, before a member, before a call of a
    /// member or called itself, is <c>unknown-name</c> at its line in the template, as a use that leaves the part out binds no variable for
    /// it (record section 9), whatever the file declares of that name, a function, a variable of the top-level code or state, a type or
    /// nothing; <paramref name="part"/> is the first word of its part. False elsewhere.
    /// </summary>
    private bool LeftOutSlot(string name, out string part)
    {
        part = leftOutSlots is not null && leftOutSlots.TryGetValue(name, out var word) && Lookup(name, capture: false).Variable is null or { Kind: VariableKind.Static } ? word : string.Empty;
        return part.Length > 0;
    }

    /// <summary> J2, J8: the type slots of a keyword, <c>&lt;type K&gt;</c>, read where the template is read at its declaration as type
    /// parameters with no limit, as T19 reads a generic function's body once on its text, so that the template reaches no member of <c>K</c>
    /// (record section 9, issue K713; assumed).
    /// </summary>
    private static List<TypeParameterSymbol> TypeSlotParameters(KeywordDeclaration keyword) =>
        [.. Parser.Slots(keyword.Pattern).Where(s => s.Kind == KeywordSlotKind.Type).Select(s => new TypeParameterSymbol(s.Name, s.Line) { Slot = true })];

    /// <summary> J5: the types the type slots of a use take in the block it fills (<see cref="Block.TypeSlots"/>), inferred from the expression slots whose types name them as T27 infers a call's
    /// type arguments from its arguments: the values are read again, on copies whose diagnostics are dropped, as the arguments of a call whose type parameters are the type slots and whose
    /// parameters are those expression slots, so that a literal takes the type the other values fix, and each value is then read once more by its slot's variable, whose type is the one inferred
    /// (record section 9, with the default that a use writes no type). Two types for one type slot are <c>type-mismatch</c> at the use, and a type slot no value gives a
    /// type, <c>[]</c>, <c>null</c> and a lambda whose slot has no function type among them, <c>cannot-infer</c> there; the type slot then takes the error type, as one whose value has an error
    /// of its own does, so that the use reports nothing more (E1). A type slot that the type which came out holds no type for, from values that give none, a <c>[]</c> or a <c>null</c> inside a
    /// list among them (<see cref="GivesNoType"/>), gets the refusal of a bare <c>[]</c> or <c>null</c>.
    /// </summary>
    private void BindTypeSlots(Block b)
    {
        if (b.TypeSlots.Count == 0)
        {
            return;
        }

        var parameters = b.TypeSlots.Select(name => new TypeParameterSymbol(name, b.Line)).ToList();
        foreach (var p in parameters)
        {
            typeSlots[p.Name] = new TypeParameterType(p);
        }

        var given = b.Statements.TakeWhile(s => s is VariableDeclaration { Slot: true }).Cast<VariableDeclaration>().ToList();
        Push(drops: true);
        var slots = given.Select(v => new Slot(v.Name, Resolve(v.Type!), false, false, true)).ToList();
        var positions = Enumerable.Range(0, given.Count).Where(i => parameters.Any(p => Types.Mentions(slots[i].Type, p))).ToList();
        var candidate = new Candidate { Slots = [.. positions.Select(i => slots[i])], TypeParameters = parameters, Use = true, Result = Types.Void };
        var call = new CallExpression(b.Line, new NameExpression(b.Line, b.Expands!), [], [.. positions.Select(i => new Argument(b.Line, null, ArgumentWord.None, SyntaxCopy.Copy(given[i].Value!, (_, _) => null)))]);
        Call([candidate], call, null, out var picked);
        (string Id, string Text)? error = null;
        if (picked is null && candidate.CannotInfer && candidate.Uninferred is { } open)
        {
            // the types the values give the type slot each on its own: two of them are two types for one slot, and so is one value
            // that gives it two in its own slot's type, `Two<int, string>` in `Two<K, K>`, which the text names whole
            var own = new List<KurzType>();
            (string Name, KurzType Written, KurzType Value)? clash = null;
            var giving = positions.Where(i => Types.Mentions(slots[i].Type, open)).ToList();
            foreach (var i in giving.Where(i => !IsLambdaWithoutFunction(given[i].Value!, slots[i].Type)))
            {
                var map = new Dictionary<TypeParameterSymbol, KurzType>();
                var value = CheckExpression(SyntaxCopy.Copy(given[i].Value!, (_, _) => null), null).Type;
                if (!Unify(slots[i].Type, value, map))
                {
                    clash ??= (given[i].Name, slots[i].Type, value);
                }

                if (map.TryGetValue(open, out var type) && !Types.IsError(type) && !own.Any(t => Types.Same(t, type)))
                {
                    own.Add(type);
                }
            }

            // each text says what the use can do: a use writes no type, so its values are what give the type slot one
            error = own.Count > 1
                ? (ErrorIds.TypeMismatch, $"the expression slots of this use of `{b.Expands}` give its type slot `{open.Name}` two types, `{own[0].Text}` and `{own[1].Text}`, where it takes one: give them values of one type (J5)")
                : clash is { } c
                ? (ErrorIds.TypeMismatch, $"the value of the expression slot `{c.Name}` of this use of `{b.Expands}` is {Types.A(c.Value)}, which gives its type slot `{open.Name}` two types in `{c.Written.Text}`, where it takes one: give the slot a value whose parts that `{open.Name}` types are of one type (J5)")
                : giving.Any(i => IsLambdaWithoutFunction(given[i].Value!, slots[i].Type))
                ? (ErrorIds.CannotInfer, LambdaGivesNone(b, open))
                : giving.Count > 0
                ? (ErrorIds.CannotInfer, $"no expression slot of this use of `{b.Expands}` gives its type slot `{open.Name}` a type, and a use writes none: give a slot whose type names `{open.Name}` a value whose type fits that slot's, not `[]` or `null` (J5, T27)")
                : (ErrorIds.CannotInfer, $"no expression slot of this use of `{b.Expands}` gives its type slot `{open.Name}` a type, and a use writes none: write the optional part whose expression slot names `{open.Name}` in its type, with a value of a type, not `[]` or `null` (J5, T27)");
        }
        else if (picked is not null && parameters.FirstOrDefault(p => HoldsError(picked.Map.GetValueOrDefault(p) ?? Types.Error)
            && positions.Where(i => Types.Mentions(slots[i].Type, p)).All(i => GivesNoType(given[i].Value!) || IsLambdaWithoutFunction(given[i].Value!, slots[i].Type))) is { } untyped)
        {
            // the type that came out holds no type for the slot, from `null`, `[]`, `[null]`, `[[]]` or a list of lambdas, and not from a value
            // whose error is its own (E1)
            error = (ErrorIds.CannotInfer, positions.Any(i => Types.Mentions(slots[i].Type, untyped) && IsLambdaWithoutFunction(given[i].Value!, slots[i].Type)) ? LambdaGivesNone(b, untyped) : $"no expression slot of this use of `{b.Expands}` gives its type slot `{untyped.Name}` a type, since `[]` and `null` give none, alone or in a list, and a use writes none: give a slot whose type names `{untyped.Name}` a value of a type, a list with an item of a type or a value that is not `null` (J5, T27, M11)");
        }

        // a list with `null` beside a value, `[null, 1]`, where the type that came out holds no type for the slot: the list's item type is
        // read first, the type of the items that are no `null` made nullable, `List<int?>`, so that `K` is `int?` for `List<K>` and `int`
        // for `List<K?>` (as C# infers `int?` for `new[] { null, (int?)1 }`)
        var ownTypes = new Dictionary<TypeParameterSymbol, KurzType>();
        if (picked is not null && error is null)
        {
            foreach (var p in parameters.Where(p => HoldsError(picked.Map.GetValueOrDefault(p) ?? Types.Error)))
            {
                foreach (var i in positions.Where(i => Types.Mentions(slots[i].Type, p)))
                {
                    if (Unwrap(given[i].Value!) is not ListLiteral { Items: var items } list || !items.Any(e => Unwrap(e) is NullLiteral) || items.All(e => Unwrap(e) is NullLiteral))
                    {
                        continue;
                    }

                    var values = new ListLiteral(list.Line, [.. items.Where(e => Unwrap(e) is not NullLiteral).Select(e => SyntaxCopy.Copy(e, (_, _) => null))]);
                    var map = new Dictionary<TypeParameterSymbol, KurzType>();
                    if (CheckExpression(values, null).Type is ListType { Element: var element } && !HoldsError(element)
                        && Unify(slots[i].Type, new ListType(element is UnionType u && u.Cases.Any(c => c is NullType) ? element : Types.Nullable(element)), map)
                        && map.TryGetValue(p, out var type) && !HoldsError(type))
                    {
                        ownTypes[p] = type;
                        break;
                    }
                }
            }
        }

        Pop(commit: false);
        if (error is { } e)
        {
            Report(e.Id, b.Line, e.Text);
        }

        foreach (var p in parameters)
        {
            typeSlots[p.Name] = error is null ? ownTypes.GetValueOrDefault(p) ?? (picked ?? candidate).Map.GetValueOrDefault(p) ?? Types.Error : Types.Error;
        }
    }

    /// <summary> J5: whether a value gives a type slot no type of its own: <c>null</c>, <c>[]</c>, and a list whose items all
    /// give none, <c>[null]</c> and <c>[[]]</c> among them.
    /// </summary>
    private static bool GivesNoType(Expression value) => Unwrap(value) switch
    {
        NullLiteral => true,
        ListLiteral l => l.Items.All(GivesNoType),
        _ => false,
    };

    /// <summary> J5 with T27: whether a value is a lambda whose slot has no function type, <c>(int x) => 1</c> for <c>&lt;K a&gt;</c>, or a list that holds one at an item
    /// of no function type and no item that gives a type. It gives the type slot nothing, as such an argument gives a type parameter of a call nothing.
    /// </summary>
    private static bool IsLambdaWithoutFunction(Expression value, KurzType slot)
    {
        var type = Types.NonNull(slot) ?? slot;
        bool Item(Expression item) => IsLambdaWithoutFunction(item, type is ListType list ? list.Element : type);
        return Unwrap(value) switch
        {
            LambdaExpression => type is not FunctionType,
            ListLiteral l => l.Items.Any(Item) && l.Items.All(item => Item(item) || GivesNoType(item)),
            _ => false,
        };
    }

    /// <summary>The text of <c>cannot-infer</c> for a type slot that a lambda alone could give its type.</summary>
    private static string LambdaGivesNone(Block use, TypeParameterSymbol slot) =>
        $"no expression slot of this use of `{use.Expands}` gives its type slot `{slot.Name}` a type, since a lambda gives none where the slot has no function type, and a use writes none: give a slot whose type names `{slot.Name}` a value of a type, a variable that holds the function among them (J5, T27)";

    /// <summary>J5: whether <paramref name="type"/> is the error type or holds it, as a type slot that <c>[[]]</c> gives <c>List&lt;K&gt;</c> may.</summary>
    private static bool HoldsError(KurzType type) => HoldsError(type, []);

    /// <summary>The walk of <see cref="HoldsError(KurzType)"/>: a named union entered already adds nothing, so one that holds itself through a list or a map ends (D22).</summary>
    private static bool HoldsError(KurzType type, HashSet<UnionSymbol> entered) => type switch
    {
        ErrorType => true,
        ListType l => HoldsError(l.Element, entered),
        MapType m => HoldsError(m.Key, entered) || HoldsError(m.Value, entered),
        DataType d => d.TypeArguments.Any(t => HoldsError(t, entered)),
        UnionType { Named: { } n } when !entered.Add(n) => false,
        UnionType u => u.Cases.Any(c => HoldsError(c, entered)),
        _ => false,
    };

    /// <summary> J5, J7: the type slots of a use leave <see cref="typeSlots"/> when the check of the block it fills ends, so that their
    /// fresh names name no type outside that block, the template's own names hiding nothing (record section 9).
    /// </summary>
    private void UnbindTypeSlots(Block b)
    {
        foreach (var name in b.TypeSlots)
        {
            typeSlots.Remove(name);
        }
    }

    /// <summary>
    /// J7, J11: each keyword the file declares, by its word, the first where a word is declared again (<c>keyword-redefined</c>), whose
    /// declaration the uses fill; read before every expression, a default's among them, where a use as an expression can stand, and so
    /// before the refusal of a template that names a variable of the file (<see cref="RefuseTemplatesThatNameVariables"/>), which waits for
    /// the variables of the top-level code.
    /// </summary>
    private void DeclareKeywords(IEnumerable<KeywordDeclaration> keywords)
    {
        foreach (var keyword in keywords)
        {
            keywordsByWord.TryAdd(keyword.Word, keyword);
        }
    }

    /// <summary>
    /// J7: the block a use of a keyword fills, whose template's free names resolve among the functions and the types of the file alone,
    /// so that a variable or a member around the use that one of them names is no capture but <c>unknown-name</c> at the use (rule 6;
    /// record section 9): a function's or a type's name is never a variable's (V9), so only a variable or a member can take one.
    /// The block of a keyword refused at its declaration, and of a keyword of <c>std/</c> in a file read without <c>std/</c>, is read with
    /// what it reports dropped (E1).
    /// </summary>
    private Flow CheckExpansion(Block b, KeywordDeclaration keyword)
    {
        var around = leftOutSlots;
        leftOutSlots = SlotsAround(keyword);
        slotsAroundUses.Add(around);
        try
        {
            return CheckExpansionOf(b, keyword);
        }
        finally
        {
            leftOutSlots = around;
            slotsAroundUses.RemoveAt(slotsAroundUses.Count - 1);
        }
    }

    /// <summary> J7: <paramref name="check"/> read as the code around the use being read, a value the use gives an expression slot or
    /// a block it gives a block slot (<see cref="Block.Given"/>), with the slots of parts left out that the template around the use leaves
    /// out, which <see cref="SlotsAround"/> narrows for the template's own code alone, so that the read of such a slot there is
    /// <c>unknown-name</c> whatever the used template's free names are (record section 9).
    /// </summary>
    private T AroundUse<T>(Func<T> check)
    {
        if (slotsAroundUses.Count == 0)
        {
            return check();
        }

        var level = slotsAroundUses[^1];
        slotsAroundUses.RemoveAt(slotsAroundUses.Count - 1);
        var inner = leftOutSlots;
        leftOutSlots = level;
        try
        {
            return check();
        }
        finally
        {
            leftOutSlots = inner;
            slotsAroundUses.Add(level);
        }
    }

    /// <summary>
    /// J7: the expression slots of parts left out (<see cref="leftOutSlots"/>) that the own code of the template of a use of
    /// <paramref name="keyword"/> in a template read at its declaration sees: those that no free name of its own template takes. That
    /// template reads no variable around its use, and its free names read the functions and the types of the file, so that a function of
    /// the file it calls, named like a slot of a part the set leaves out, stays that function in this set as in every other; in the set that
    /// writes the part, the slot is a variable around the use, the use's <c>unknown-name</c> (<see cref="ReadsNoVariable"/>) (J7, rule 6;
    /// record section 9). The values and the blocks the use gives are the code of the template around the use, which reads the
    /// slots of that template's parts left out as it does anywhere (<see cref="AroundUse"/>).
    /// </summary>
    private Dictionary<string, string>? SlotsAround(KeywordDeclaration keyword) =>
        leftOutSlots is null || !keyword.Free.Keys.Any(leftOutSlots.ContainsKey) ? leftOutSlots
            : leftOutSlots.Where(e => !keyword.Free.ContainsKey(e.Key)).ToDictionary(e => e.Key, e => e.Value, StringComparer.Ordinal);

    private Flow CheckExpansionOf(Block b, KeywordDeclaration keyword)
    {
        if (keywordsRefused.Contains(keyword.Word) || WithoutStd(b.Line, keyword))
        {
            Push(drops: true);
            var refused = CheckBlock(b);
            Pop(commit: false);
            return refused;
        }

        ReadsNoVariable(b, keyword);
        BindTypeSlots(b);
        var restore = ReadSlots(b, keyword, slotsAroundUses.Count);
        try
        {
            if (!RetryUse(b, keyword))
            {
                return CheckBlock(b);
            }

            var flow = CheckBlock(b);
            Once();
            return flow;
        }
        finally
        {
            restore();
            UnbindTypeSlots(b);
        }
    }

    /// <summary>
    /// J7: a name a use gives a name slot that its template reads, while the use's block is read, with the slot, the keyword's word and the use's line,
    /// and how many uses are open around the template's own code of that block (<see cref="slotsAroundUses"/>), which the code around the use, a value
    /// or a block the use gives, is not read at (<see cref="AroundUse"/>).
    /// </summary>
    private sealed record SlotRead(string Slot, string Word, int Line, int Depth)
    {
        public bool Reported { get; set; }
    }

    /// <summary>J7: each report of <see cref="ChangedThroughSlot"/> with its keyword's word, of which <see cref="OncePerTemplate"/> keeps one for a template.</summary>
    private readonly List<(string Word, Diagnostic Report)> slotChanges = [];

    /// <summary> J7: whether <paramref name="root"/>, the name the path to the receiver of <paramref name="call"/> starts at, a call of a method
    /// that changes the value it is called on (M5), is the name a use gives a name slot that its template reads, written by the template's own code:
    /// the use's expansion shows that the template changes the use's variable through the slot, `syntax` at the line where the template writes the
    /// call, the first call of that method through the slot that a walk of the template finds, and at the line of the declaration where it finds
    /// none (record section 9; assumed: the line). The code around the use, a value or a block the use gives, is the
    /// use's own and changes its variable as any code does. Where <paramref name="ofThis"/> is true the path starts at <c>this</c> and <paramref
    /// name="root"/> is its first field, which the template may have written itself, as <c>this.Items</c>, so that only a call the walk finds is one
    /// through the slot.
    /// </summary>
    private bool ChangedThroughSlot(NameExpression root, CallExpression call, string what, bool ofThis)
    {
        if (!slotReads.TryGetValue(root.Name, out var read) || read.Line != root.Line || read.Depth != slotsAroundUses.Count)
        {
            return false;
        }

        static string? Root(Expression path) => path switch
        {
            NameExpression n => n.Name,
            MemberAccess m => Root(m.Target),
            IndexExpression i => Root(i.Target), // M9: a value in an item of what the name stands for
            _ => null,
        };

        var keyword = keywordsByWord[read.Word];
        var member = (call.Callee as MemberAccess)?.Member;
        int? written = null;
        new KeywordWalk((_, _, _) => { }, e =>
        {
            if (written is null && e is CallExpression { Callee: MemberAccess m } c && m.Member == member && Root(m.Target) == read.Slot)
            {
                written = c.Line;
            }
        }).Statements(keyword.Template.Statements);
        if (ofThis && written is null)
        {
            return false;
        }

        var report = Diagnostic.Error(ErrorIds.Syntax, written ?? keyword.Line, $"the template of `{read.Word}` changes `{read.Slot}`, a name slot it reads and does not declare, which stands for the name a use gives and is no variable of the template: {what}, as the use of `{read.Word}` at {Lined(read.Line)} shows (J7, M5)");
        slotChanges.Add((read.Word, report));
        Add(report);
        if (Lookup(root.Name, capture: false).Variable is { } variable)
        {
            variable.Changed = true; // E1: no warning of a `mut` that nothing changes follows the refusal
        }

        return true;
    }

    /// <summary>J7: of the reports of <see cref="ChangedThroughSlot"/> that the reading kept, the first of each template stays and the others go: one report for a template, not one for each use (E1).</summary>
    private void OncePerTemplate()
    {
        var reported = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (word, report) in slotChanges)
        {
            if (diagnostics.Holds(report) && !reported.Add(word))
            {
                diagnostics.Remove(report);
            }
        }
    }

    /// <summary>J7: the names the uses whose blocks are being read give the name slots their templates read, by the use's name.</summary>
    private readonly Dictionary<string, SlotRead> slotReads = new(StringComparer.Ordinal);

    /// <summary> J7: takes the names that the use <paramref name="b"/> gives the name slots its template reads into <see cref="slotReads"/>, so that
    /// a name of them that names nothing where the use stands is named with its slot (<see cref="NothingVisible"/>), and the names it gives the name
    /// slots its template declares into <see cref="slotGives"/>, with what each names where the use stands (<see cref="RedeclaredByUse"/>); the
    /// action puts back what stood there before (record section 9).
    /// </summary>
    private Action ReadSlots(Block b, KeywordDeclaration keyword, int depth)
    {
        var before = new List<(string Name, SlotRead? Read)>();
        foreach (var (name, slot) in b.Reads ?? new Dictionary<string, string>())
        {
            before.Add((name, slotReads.GetValueOrDefault(name)));
            slotReads[name] = new SlotRead(slot, keyword.Word, b.Line, depth);
        }

        var given = new List<(string Name, SlotGiven? Given)>();
        foreach (var (name, slot) in b.Gives ?? new Dictionary<string, string>())
        {
            // J7: what the use's name names where the use stands, before the template declares it
            var met = Lookup(name, capture: false).Variable;
            var names = met is not null || ImplicitField(name) is not null || ImplicitPropertyOf(name) is { Owner: not null } || ImplicitStaticField(name) is not null;
            given.Add((name, slotGives.GetValueOrDefault(name)));
            slotGives[name] = new SlotGiven(slot, keyword.Word, b.Depth, names ? met : null) { Names = names };
        }

        return () =>
        {
            foreach (var (name, read) in before)
            {
                if (read is null)
                {
                    slotReads.Remove(name);
                }
                else
                {
                    slotReads[name] = read;
                }
            }

            foreach (var (name, was) in given)
            {
                if (was is null)
                {
                    slotGives.Remove(name);
                }
                else
                {
                    slotGives[name] = was;
                }
            }
        };
    }

    /// <summary> J7: a name a use gives a name slot that its template declares, while the use's block is read: the slot, the keyword's word, how many templates deep the template's statements stand, by which its declaration is told from an
    /// assignment in a block the use gives, whether the name names something where the use stands and the variable it names there, and whether the template's declaration of it was met (record section 9).
    /// </summary>
    private sealed record SlotGiven(string Slot, string Word, int Depth, VariableSymbol? Before)
    {
        public bool Names { get; init; }

        public bool Met { get; set; }
    }

    /// <summary>J7: the names the uses whose blocks are being read give the name slots their templates declare, by the use's name.</summary>
    private readonly Dictionary<string, SlotGiven> slotGives = new(StringComparer.Ordinal);

    /// <summary> J7, V9: a template's <c>c = ...</c> that declares its name slot <c>c</c>, where the name the use gives it names something
    /// where the use stands: <c>redeclared</c> at the use, as C#'s <c>out var x</c> is CS0128 where <c>x</c> is declared, and the name is
    /// declared for the rest of the use with no value to read, so that nothing more is reported (E1); false for any other assignment
    /// (record section 9).
    /// </summary>
    private bool RedeclaredByUse(AssignOrDeclare a, VariableSymbol? variable)
    {
        if (!slotGives.TryGetValue(a.Name, out var given) || given.Met || !given.Names || given.Depth != a.Depth || !ReferenceEquals(variable, given.Before))
        {
            return false;
        }

        given.Met = true;
        Report(ErrorIds.Redeclared, a.Line, $"`{a.Name}` is visible already where this use of `{given.Word}` stands, and its template declares the slot `{given.Slot}`, which takes that name: give a name that is not visible there (J7, V9)");
        DeclareUnreadable(a.Name, VariableKind.Local, a.Line, a);
        CheckExpression(a.Value, null);
        return true;
    }

    /// <summary> J14, J15: a use of a keyword of <c>std/</c> in a file read without <c>std/</c>, which declares the function its template
    /// calls and <c>Crashed</c>, is <c>not supported</c> at the use, as <c>attempt { ... }</c> is there (U46; assumed),
    /// its text naming the rule of its keyword. False for a file read with <c>std/</c> and for a keyword of the file.
    /// </summary>
    private bool WithoutStd(int line, KeywordDeclaration keyword)
    {
        if (std is not null || !stdKeywords.Contains(keyword))
        {
            return false;
        }

        NotSupported(line, $"`{keyword.Word}`, a keyword of `std/`, in a file read without `std/`, which declares what its template calls ({(keyword.Word == "every" ? "J15" : "J14")})");
        return true;
    }

    /// <summary>
    /// J4, J14: a use of <c>retry</c>, whose template's <c>loop</c>, the last statement of the block the use fills, holds two <c>attempt</c>s:
    /// the first runs the body and the second a copy of it (J4), so that what the second reports again of the body is dropped
    /// (<see cref="AttemptResult"/>), and the first is the one <see cref="RefuseRetryMessages"/> reads, where the use's check is kept. The two
    /// are found by their place in the <c>loop</c>, the value of the <c>break</c> that the <c>if</c> of the last run holds and of the
    /// <c>break</c> after it, each an <c>else</c> after an <c>attempt</c>, so that an <c>attempt</c> of the count, bound before the template's
    /// code (J5), of the body or of the fallback, a use of <c>retry</c> there among them, is neither. A use of a keyword of the file, or of
    /// another keyword of <c>std/</c>, is no such use: false. True for a use of <c>retry</c>, whose diagnostics go into a list of their own,
    /// which <see cref="Once"/> closes.
    /// </summary>
    private bool RetryUse(Block b, KeywordDeclaration keyword)
    {
        if (!stdKeywords.Contains(keyword) || keyword.Word != "retry" || b.Statements is not [.., ExpressionStatement { Expression: LoopExpression loop }])
        {
            return false; // a use whose error the parser reported fills no `loop` (E1)
        }

        static AttemptExpression? Broken(Statement s) => s is BreakStatement { Value: ElseExpression { Call: AttemptExpression a } } ? a : null;
        if (loop.Body.Statements is not [IfStatement { Then.Statements: [var last] }, var other] || Broken(last) is not { } first || Broken(other) is not { } second)
        {
            throw new InvalidOperationException($"the `loop` of the template of `retry` at {Lined(b.Line)} is no `if` whose `break` holds an `attempt` and a `break` of an `attempt` after it, where the checker reads two");
        }

        retryFirsts[first] = first;
        retryFirsts[second] = first;
        retryUses[b] = (first, second);
        if (standingIn is { } template)
        {
            retryDeclared[b] = template; // the template's own code, whose messages are the declaration's
        }

        if (!retryReads.TryGetValue(b, out var reads))
        {
            retryReads[b] = reads = [];
        }

        reads.Add([.. sinks]);
        Push();
        return true;
    }

    /// <summary>
    /// J4, J14: the diagnostics of a use of <c>retry</c>: what its template reports of itself, at the use's line (E1), each once, since the
    /// two <c>break</c>s of its <c>loop</c> report alike; what the body reports stands as <see cref="AttemptResult"/> left it, two errors of
    /// the body that are alike among them.
    /// </summary>
    private void Once()
    {
        var seen = new HashSet<Diagnostic>();
        foreach (var d in Pop(commit: false))
        {
            if (retryBody.Contains(d) || seen.Add(d))
            {
                Add(d);
            }
        }
    }

    /// <summary> J14: a message to an actor that the body of a use of <c>retry</c> sends, a call that waits or a <c>send</c>, of its own or of a function or a method of the file
    /// that it calls, at any depth, is <c>not supported</c> at the line of the body's call, since how the calls of its attempts are told apart is open (record section 9; section
    /// 14); so is a call of a lambda value in the body, whose body the walk does not read, and in a function or a method of the file that the body calls, at any depth (assumed: the
    /// build's reading, parked). The walk reads the first <c>attempt</c> of the use's <c>loop</c> (<see cref="RetryUse"/>), which runs the body; the second runs a copy of it, and a
    /// use inside that copy is the copy of a use inside the body, each of whose calls the walk of that use reads once. A lambda literal that is only defined is not read: a call of
    /// its value runs it, and the walk refuses that call; a literal passed to a call that no function of the file answers, a call of <c>std/</c> or of the build, which runs it
    /// there, is read, and a lambda value that is no literal, passed to such a call, is refused as a call of it; and a function of <c>std/</c> is not read (assumed: the build's
    /// readings). A use of <c>retry</c> in a template of the file is read where the template is declared (J2): a message the template's own code sends is <c>not supported</c>
    /// there, at its line in the template, once, whether or not a use stands, and at no use, while one that a block a use writes sends (<see cref="Block.Written"/>) is the use's,
    /// at its line, and one that the template of another keyword of the file sends, where this template uses that keyword, is that keyword's declaration's alone (record section 9).
    /// </summary>
    private void RefuseRetryMessages()
    {
        var copies = new HashSet<Block>(ReferenceEqualityComparer.Instance);
        foreach (var (_, second) in retryUses.Values)
        {
            SyntaxCopy.Copy(
                second.Body,
                (e, _) =>
                {
                    if (e is KeywordExpression k && retryUses.ContainsKey(k.Expansion))
                    {
                        copies.Add(k.Expansion);
                    }

                    return null;
                },
                (s, _) =>
                {
                    if (s is Block b && retryUses.ContainsKey(b))
                    {
                        copies.Add(b);
                    }

                    return null;
                });
        }

        var declared = new HashSet<(int Line, string Text)>();
        foreach (var (use, (first, _)) in retryUses)
        {
            var template = retryDeclared.GetValueOrDefault(use);
            if (copies.Contains(use) || (template is null && retryReads[use].All(lists => lists.Any(droppedLists.Contains))))
            {
                continue; // E1: a use whose every read was dropped reports nothing, but for the one a template's declaration reads
            }

            var written = Written(first.Body);
            foreach (var call in Runs(first.Body))
            {
                if (!written.Contains(call))
                {
                    continue; // the code of a template of the file that wrote this use, whose message that template's declaration reports
                }

                if (Refused(call, new HashSet<FunctionSymbol>(ReferenceEqualityComparer.Instance)) is not { } found)
                {
                    continue;
                }

                var through = found.Through.Length == 0 ? string.Empty : $" through `{found.Through}`,";
                var text = $"{found.What} in the block of `retry`{(template is null ? string.Empty : $" in the template of `{template.Word}`")},{through} {found.Why}";
                if (template is null || declared.Add((call.Line, text)))
                {
                    NotSupported(call.Line, text); // a template's, once, whatever sets of its groups its declaration reads (J2)
                }
            }
        }

        // the calls inside the blocks that code read from its own text writes, the file's or a template's where it is declared, at any
        // depth: the use's own, of a use of `retry` there or of a keyword of the file whose template holds one, and those of the expansions
        // inside them, whose templates hold no use around them; the code outside them is a template's that wrote the use of `retry`, which
        // that template's declaration reads once, a template of `std/` holding no use of `retry`
        static HashSet<CallExpression> Written(Block body)
        {
            var calls = new HashSet<CallExpression>(ReferenceEqualityComparer.Instance);
            SyntaxCopy.Walk(body, _ => { }, s =>
            {
                if (s is Block { Written: true } block)
                {
                    SyntaxCopy.Walk(block, e =>
                    {
                        if (e is CallExpression call)
                        {
                            calls.Add(call);
                        }
                    }, _ => { });
                }
            });
            return calls;
        }

        // the function of the file a call runs, whose calls the walk reads; null for a call of `std/` or of the build, and for no function
        FunctionSymbol? Answered(CallExpression call) =>
            model.HasCall(call) && model.CallOf(call) is { Kind: CallKind.Function or CallKind.Method or CallKind.DataMethod, Function: { Declaration: { } d } f } && model.HasFunction(d)
                ? f : null;

        // the calls a block runs where it stands: of a lambda literal, only one passed to a call that no function of the file answers, which
        // runs it there; of a use of `retry` inside it, none, since the walk of that use reads them
        List<CallExpression> Runs(Block block)
        {
            var calls = new List<CallExpression>();
            Read(block);
            return calls;

            void Read(Block b) => SyntaxCopy.Copy(b, Visit, (s, _) => s is Block use && retryUses.ContainsKey(use) ? s : null);

            Expression? Visit(Expression e, Func<Expression, Expression> inner)
            {
                if (e is LambdaExpression || (e is KeywordExpression k && retryUses.ContainsKey(k.Expansion)))
                {
                    return e;
                }

                if (e is not CallExpression call)
                {
                    return null;
                }

                calls.Add(call);
                if (Answered(call) is not null)
                {
                    return null; // its lambda literals are only defined: the function's own calls of them are calls of lambda values
                }

                inner(call.Callee);
                foreach (var argument in call.Arguments)
                {
                    if (Unwrap(argument.Value) is not LambdaExpression l)
                    {
                        inner(argument.Value);
                    }
                    else if (l.ExpressionBody is { } value)
                    {
                        inner(value);
                    }
                    else if (l.BlockBody is { } body)
                    {
                        Read(body);
                    }
                }

                if (call.Within is { } within)
                {
                    inner(within);
                }

                return call;
            }
        }

        // what the call runs that the walk refuses, and the function of the file it calls that runs it, empty for the call itself; null for none
        (string What, string Why, string Through)? Refused(CallExpression call, HashSet<FunctionSymbol> seen)
        {
            const string apart = "whose attempts' calls no rule tells apart (J14, section 14)";
            const string unread = "whose body the walk for messages to actors does not read (J14)";
            if (!model.HasCall(call))
            {
                return null;
            }

            var info = model.CallOf(call);
            if (info.Kind is CallKind.ActorCall or CallKind.ActorSend)
            {
                return ("a message to an actor", apart, string.Empty);
            }

            if (info.Kind == CallKind.Value)
            {
                return ("a call of a lambda value", unread, string.Empty);
            }

            if (Answered(call) is { Declaration: { } d } f)
            {
                if (!seen.Add(f))
                {
                    return null; // a call of itself, at any depth, is walked once
                }

                var body = d.BlockBody ?? new Block(d.Line, d.ExpressionBody is { } e ? [new ExpressionStatement(d.Line, e)] : [], d.Line);
                return Runs(body).Select(c => Refused(c, seen)).FirstOrDefault(r => r is not null) is { } found ? (found.What, found.Why, f.Name) : null;
            }

            return call.Arguments.Any(a => Unwrap(a.Value) is not LambdaExpression && model.HasType(a.Value) && model.TypeOf(a.Value).Type is FunctionType)
                ? ("a lambda value passed to a call of `std/` or of the build, which calls it", unread, string.Empty) : null;
        }
    }

    /// <summary>J7: a free name of the template that a variable or a member around the use takes is <c>unknown-name</c> at the use (rule 6).</summary>
    private void ReadsNoVariable(Block b, KeywordDeclaration keyword)
    {
        foreach (var name in keyword.Free.Keys.Where(name => Lookup(name, capture: false).Variable is not null || IsMemberName(name)))
        {
            Report(ErrorIds.UnknownName, b.Line, $"the template of `{keyword.Word}` reads `{name}`, the name of a variable or a member around this use too: a template reads the functions and the types of the file alone, so rename one of the two, or take the value as a slot (J7)");
        }
    }

    /// <summary> J11: a use of a keyword as an expression, its block read as <see cref="CheckExpansion"/> reads a use's, in a scope of its
    /// own: the statements before the last as statements, and the last, the expression, against what the place around the use expects, its
    /// type the use's (record section 9) and no constant, since the statements before it run where the use is evaluated (record
    /// section 9). A use whose statements end, a <c>return</c> among them, ends the statement that holds it where that statement runs it on
    /// every path, in the forms <see cref="Runs"/> and <see cref="EndsAlways"/> read (<see cref="CheckStatement"/>), as a block statement
    /// that ends does (F3). An empty block, a use whose error the parser reported, is the error and reports nothing more (E1). A use of a
    /// keyword with <c>into</c>, whose template ends in an expression, is <c>keyword-entry</c> at the use, as it adds to a list and has no
    /// value (record section 9), beside the declaration's <c>keyword-place</c> where that expression is a call with no
    /// value (<see cref="RefuseEntriesWithoutValue"/>), and beside <c>keyword-entry-value</c> where that expression is a <c>loop</c> whose
    /// breaks give values, an entry that needs code at run time at each use, the use's two mistakes, each at its line reports both,
    /// and beside <c>syntax</c> where none of that loop's breaks gives a value, the text a use as a statement gets, since the
    /// use uses the entry, the loop's value.
    /// </summary>
    private Typed CheckKeywordExpression(KeywordExpression k, KurzType? expected, bool keepCases, IReadOnlyList<KurzType>? given)
    {
        if (k.Query)
        {
            return CheckQuery(k, expected, keepCases, given); // Q1
        }

        if (k.Entry is { } entry)
        {
            Report(ErrorIds.KeywordEntry, k.Line, Parser.EntryAsExpression(entry));
            if (keywordsByWord.TryGetValue(entry, out var fills) && !keywordsRefused.Contains(entry)
                && fills.Template.Statements is [.., ExpressionStatement { Expression: LoopExpression loop }])
            {
                if (BreaksGiveValues(loop))
                {
                    Report(ErrorIds.KeywordEntryValue, k.Line, EntryNeedsCode(entry));
                }
                else
                {
                    Report(ErrorIds.Syntax, k.Line, "a `loop` none of whose breaks gives a value, used as a value (C11, O10)");
                }
            }

            return Typed.Error;
        }

        var b = k.Expansion;
        if (b.Statements is not [.., ExpressionStatement last])
        {
            return Typed.Error; // the parser reported the use's error (E1)
        }

        var keyword = b.Expands is { } word && keywordsByWord.TryGetValue(word, out var declared) ? declared
            : throw new InvalidOperationException($"the use as an expression at {Lined(k.Line)} fills no keyword the checker read");

        var refused = keywordsRefused.Contains(keyword.Word) || WithoutStd(k.Line, keyword);
        var retry = false;
        Action? restore = null;
        if (refused)
        {
            Push(drops: true);
        }
        else
        {
            ReadsNoVariable(b, keyword);
            BindTypeSlots(b);
            restore = ReadSlots(b, keyword, slotsAroundUses.Count + 1); // the use is opened after this read (slotsAroundUses.Add)
            retry = RetryUse(b, keyword);
        }

        var aroundSlots = leftOutSlots;
        leftOutSlots = SlotsAround(keyword); // J7: as a use as a statement reads them (CheckExpansion)
        slotsAroundUses.Add(aroundSlots);
        PushScope();
        var unreached = frame.Unreached;
        var ends = false;
        foreach (var s in b.Statements.SkipLast(1))
        {
            if ((s is VariableDeclaration { Slot: true } ? AroundUse(() => CheckStatement(s)) : CheckStatement(s)) == Flow.Ends)
            {
                ends = true;
                frame.Unreached = true; // F3, N3: what follows it is never reached
            }
        }

        var typed = CheckExpression(last.Expression, expected, keepCases, given);
        leftOutSlots = aroundSlots;
        slotsAroundUses.RemoveAt(slotsAroundUses.Count - 1);
        UnbindTypeSlots(b);
        frame.Unreached = unreached;
        if (ends || EndsAlways(last.Expression))
        {
            usesThatEnd.Add(k);
        }

        PopScope();
        restore?.Invoke();
        if (retry)
        {
            Once();
        }

        if (refused)
        {
            Pop(commit: false);
            return Typed.Error;
        }

        if (!typed.IsError && Types.IsVoid(typed.Type) && entries.Contains(k))
        {
            // J12: an entry is the template's value, so a template that ends in a call with no value is `keyword-place` at the declaration,
            // once, with J11's text, as one that ends in a declaration or a loop is (record section 9), which the read of the
            // template at its declaration reported where it read the call's type (RefuseEntriesWithoutValue); the entry reports nothing more (E1)
            if (entriesWithoutValue.Add(keyword.Word))
            {
                Report(ErrorIds.KeywordPlace, keyword.Line, $"`{keyword.Word}` cannot stand as an expression: its template ends in no expression (J11)");
            }

            return Typed.Error;
        }

        return typed.IsError ? Typed.Error : new Typed(typed.Type);
    }

    /// <summary>
    /// J11, F3: the expressions a statement runs on every path, before what it does itself, of the statements this reads alone: an
    /// expression statement's expression, a declaration's value, an assignment's target and value, and the condition of an <c>if</c> and of
    /// a <c>while</c>. A <c>match</c>'s subject and a <c>for</c> loop's collection are not read (assumed: the build's reading, J11), so a use that ends
    /// there leaves its statement completing.
    /// </summary>
    private static IEnumerable<Expression> Runs(Statement statement) => statement switch
    {
        ExpressionStatement e => [e.Expression],
        VariableDeclaration { Value: { } value } => [value],
        AssignOrDeclare a => [a.Value],
        Assignment a => [a.Target, a.Value],
        IfStatement i => [i.Condition],
        WhileStatement w => [w.Condition],
        _ => [],
    };

    /// <summary>
    /// J11, F3: whether the expression runs, on every path through it, a use as an expression whose statements end, through these forms
    /// alone: a parenthesis, the operand of a unary operator, both operands of a binary one, a conditional's condition, a call's callee
    /// and arguments, a member's target and an index; never through what runs on some paths alone, the right side of <c>&amp;&amp;</c>,
    /// <c>||</c> and <c>??</c>, the sides of a conditional, what a chain of <c>?.</c> or <c>?[</c> skips and a lambda's body. Any other form,
    /// a list's items and a string's holes among them, is not read (assumed: the build's reading, J11), so a use that ends there leaves
    /// it completing.
    /// </summary>
    private bool EndsAlways(Expression e) => e switch
    {
        KeywordExpression k => usesThatEnd.Contains(k),
        ParenthesizedExpression p => EndsAlways(p.Inner),
        UnaryExpression u => EndsAlways(u.Operand),
        BinaryExpression { Operator: TokenKind.AmpersandAmpersand or TokenKind.BarBar or TokenKind.QuestionQuestion } b => EndsAlways(b.Left),
        BinaryExpression b => EndsAlways(b.Left) || EndsAlways(b.Right),
        ConditionalExpression c => EndsAlways(c.Condition),
        CallExpression c => EndsAlways(c.Callee) || (!InChain(c) && c.Arguments.Any(a => EndsAlways(a.Value))),
        MemberAccess m => EndsAlways(m.Target),
        IndexExpression i => EndsAlways(i.Target) || (!i.Conditional && !InChain(i.Target) && EndsAlways(i.Index)),
        _ => false,
    };

    /// <summary> J12: each entry of a list keywords fill is a value the build computes (record section 9): what a parameter's
    /// default holds, a literal, literals that T6 folds and a <c>data</c> value of such values (F12), and a lambda that captures
    /// nothing; a use's expansion may name such a value first, as a slot's binding does (J5; assumed: the
    /// build's reading). A <c>data</c> value whose type has fields of its body (D16) is such a value where each initializer folds to a
    /// constant (<see cref="FoldBody"/>). Any other entry is <c>keyword-entry-value</c> at its use.
    /// </summary>
    private void CheckEntries(ListLiteral list)
    {
        foreach (var entry in list.Items.OfType<KeywordExpression>())
        {
            if (model.TryTypeOf(entry) is not { IsError: false } || BuildKnown(entry, new Dictionary<string, Constant?>(StringComparer.Ordinal)))
            {
                continue;
            }

            Report(ErrorIds.KeywordEntryValue, entry.Line, EntryNeedsCode(entry.Expansion.Expands!));
        }
    }

    /// <summary>J12: the text of <c>keyword-entry-value</c> for a use of the keyword <paramref name="word"/>.</summary>
    private static string EntryNeedsCode(string word) =>
        $"the entry this use of `{word}` adds needs code at run time: an entry is a value the build computes, a literal, a `data` value of such values or a lambda that captures nothing (J12)";

    /// <summary>
    /// C11, C12: whether a <c>break</c> that leaves <paramref name="loop"/> gives a value, read from its text: one in its body outside every
    /// loop and lambda inside it, or one that names its label.
    /// </summary>
    private static bool BreaksGiveValues(LoopExpression loop)
    {
        var inner = new HashSet<BreakStatement>(ReferenceEqualityComparer.Instance); // the breaks of a loop or a lambda inside it
        var given = new List<BreakStatement>();
        void Inside(Statement body) => SyntaxCopy.Walk(body, _ => { }, t =>
        {
            if (t is BreakStatement b)
            {
                inner.Add(b);
            }
        });
        SyntaxCopy.Walk(
            loop.Body,
            e =>
            {
                switch (e)
                {
                    case LoopExpression l:
                        Inside(l.Body);
                        break;
                    case LambdaExpression { BlockBody: { } body }:
                        Inside(body);
                        break;
                }
            },
            t =>
            {
                switch (t)
                {
                    case WhileStatement w:
                        Inside(w.Body);
                        break;
                    case ForInStatement f:
                        Inside(f.Body);
                        break;
                    case BreakStatement { Value: not null } b:
                        given.Add(b);
                        break;
                }
            });
        return given.Any(b => b.Label is null ? !inner.Contains(b) : b.Label == loop.Label);
    }

    /// <summary>
    /// J12: whether the build computes the value, with <paramref name="known"/> the names an expansion bound to such values before it, each
    /// with its constant, or null for a value that is no constant of T6, a <c>data</c> value or a lambda.
    /// </summary>
    private bool BuildKnown(Expression value, Dictionary<string, Constant?> known)
    {
        if (model.TryTypeOf(value) is { Constant: not null })
        {
            return true;
        }

        switch (value)
        {
            case KeywordExpression { Expansion.Statements: [.., ExpressionStatement last] } k:
                foreach (var s in k.Expansion.Statements.SkipLast(1))
                {
                    var (name, bound) = s switch
                    {
                        VariableDeclaration { Value: { } v } d => (d.Name, v),
                        AssignOrDeclare a => (a.Name, a.Value),
                        _ => (null, null),
                    };
                    if (name is null || !BuildKnown(bound!, known))
                    {
                        return false;
                    }

                    known[name] = ConstantOf(bound!, known);
                }

                return BuildKnown(last.Expression, known);
            case NameExpression n:
                return known.ContainsKey(n.Name);
            case LambdaExpression l:
                return model.LambdaOf(l).Captures.Count == 0;
            case CallExpression c:
                return model.TryCallOf(c) is { Kind: CallKind.DataNew } info && c.Arguments.All(a => BuildKnown(a.Value, known)) && FoldBody(c, info, known);
            default:
                return false;
        }
    }

    /// <summary>J12: the constant of T6 a value the build computes holds, through a name an expansion bound to one, or null.</summary>
    private Constant? ConstantOf(Expression value, IReadOnlyDictionary<string, Constant?> known) =>
        model.TryTypeOf(value)?.Constant ?? (value is NameExpression n ? known.GetValueOrDefault(n.Name) : null);

    /// <summary> J12, D16: whether the build computes the fields of the body of the <c>data</c> value <paramref name="c"/> makes, each initializer read again
    /// with the constant of each field before it bound to the field's name, as a copy binds a constant parameter's name (T35), so that T6 folds it as it
    /// folds literals, in the order the value computes them (§4, H4), and the constants recorded for the emitter; a default its arguments leave to a slot is
    /// read as an argument is (D11). An initializer that reads a field which holds no such constant, or that folds to none, needs code at run time *(assumed:
    /// the build's readings, as a call's value is read)*. A field in the body of a generic <c>data</c> type is <c>not supported</c> at its line (D16,
    /// T19, a limit of this build, <see cref="DeclareDataField"/>), before an entry reaches this fold, and its test of <c>IsGeneric</c> is a guard alone.
    /// </summary>
    private bool FoldBody(CallExpression c, CallInfo info, IReadOnlyDictionary<string, Constant?> known)
    {
        if (model.HasFoldedBody(c) || info.Result is not DataType type)
        {
            return true;
        }

        var symbol = type.Symbol;
        var given = symbol.ConstructorFields;
        var bound = new Dictionary<string, ConstantArgument>(StringComparer.Ordinal);
        for (var slot = 0; slot < given.Count; slot++)
        {
            var argument = info.Binding.Select((s, i) => (s, i)).Where(p => p.s == slot).Select(p => c.Arguments[p.i].Value).FirstOrDefault();
            var value = argument ?? symbol.DefaultOf(slot).Value;
            if (argument is null && value is CallExpression made && model.TryCallOf(made) is not null && !BuildKnown(made, new Dictionary<string, Constant?>(StringComparer.Ordinal)))
            {
                return false; // D11: a default of the file that makes a `data` value whose body the build does not compute
            }

            if (value is not null && (argument is null ? model.TryTypeOf(value)?.Constant : ConstantOf(value, known)) is { } constant)
            {
                bound[given[slot].Name] = new ConstantArgument(given[slot].Type, AsField(constant, given[slot].Type));
            }
        }

        var folded = new Dictionary<string, (Constant Value, KurzType Type)>(StringComparer.Ordinal);
        foreach (var field in symbol.Chain.SelectMany(owner => symbol.Fields.Where(f => f.Body is not null && ReferenceEquals(symbol.Declaring(f), owner))))
        {
            if (symbol.IsGeneric || field.Body!.Value is not { } initializer || Folded(initializer, field.Type, bound, c.Line) is not { } constant)
            {
                return false;
            }

            folded[field.Name] = (constant.Value, constant.Of);
            bound[field.Name] = new ConstantArgument(field.Type, AsField(constant.Value, field.Type));
        }

        model.RecordFoldedBody(c, folded);
        return true;
    }

    /// <summary>
    /// J12, K18: a constant given to a field, written again as a floating-point number or a <c>decimal</c> where the field holds one, as an
    /// integer constant converts (T6), rounded once (T23).
    /// </summary>
    private static Constant AsField(Constant constant, KurzType field) => constant switch
    {
        IntegerConstant i when field is PrimitiveType { Kind: Primitive.Float } => new RealConstant(FloatOf(i.Value)),
        IntegerConstant i when field is PrimitiveType { Kind: Primitive.Double } => new RealConstant(DoubleOf(i.Value)),
        IntegerConstant i when Types.IsDecimal(field) => new DecimalConstant((decimal)i.Value),
        _ => constant,
    };

    /// <summary>
    /// J12, D16: the constant of T6 a copy of the initializer folds to, read in a frame of its own whose names are the constants of
    /// <paramref name="bound"/> alone, with what that reading reports dropped; null where it reports an error or folds to no constant.
    /// </summary>
    private ConstantArgument? Folded(Expression initializer, KurzType type, IReadOnlyDictionary<string, ConstantArgument> bound, int line)
    {
        var around = frame;
        frame = new Frame { ReturnType = Types.Void, Line = line, Reserved = ReservedAt(line), Folding = bound };
        Push(drops: true);
        Typed typed;
        try
        {
            PushScope();
            typed = CheckExpression(SyntaxCopy.Copy(initializer, (_, _) => null), type);
            PopScope();
        }
        finally
        {
            frame = around;
        }

        var clean = !Pop(commit: false).Any(d => d.IsError || d.IsNotSupported);
        return clean && typed.Constant is { } constant ? new ConstantArgument(typed.IsError ? type : typed.Type, constant) : null;
    }

    /// <summary> F16: the names of the variables at the outermost level of the top-level code, which live for the whole
    /// program; a loop variable, a variable inside a block of the top-level code and a parameter of a lambda there reserve no
    /// name, since no function can mean them. That the name an arm binds reserves none either, and that the lambda is one of
    /// the top-level code, so that a lambda's parameter inside a top-level function stays a declaration there, is the record's
    /// reading.
    /// </summary>
    private void CollectReserved(IEnumerable<Statement> statements)
    {
        foreach (var s in statements)
        {
            switch (s)
            {
                case VariableDeclaration v when IsState(v):
                    break; // R13: state that every function reaches, so it reserves no name and is no variable of the top-level code
                case VariableDeclaration v:
                    reservedTopLevel.Add(v.Name);
                    break;
                case RunValueDeclaration r:
                    if (runNames.TryGetValue(r.Declaration.Name, out var taken) && ReferenceEquals(taken, r)) // one whose name was taken declares nothing (V9)
                    {
                        reservedTopLevel.Add(r.Declaration.Name); // Y15: no function reads it and none declares its name, as a top-level variable's
                    }

                    break;
                case AssignOrDeclare a:
                    reservedTopLevel.Add(a.Name);
                    break;
                case Block { Parallel: true } p:
                    CollectReserved(p.Statements); // Z2: the names its statements declare stand at the outermost level
                    break;
                default:
                    break;
            }
        }
    }

    /// <summary> V9, T33: a parameter of a function that reads its type, named like one of its type parameters, is refused from the
    /// text, whether or not a call makes a copy, as a function's parameters are part of its signature (section 4); a copy that declares
    /// it again reports nothing more, the refusal being kept among the faults of the text.
    /// </summary>
    private void RefuseParametersNamedLikeTypeParameters(FunctionSymbol f)
    {
        foreach (var p in f.Declaration?.Parameters.Where(p => f.TypeParameters.Any(t => t.Name == p.Name)) ?? [])
        {
            var d = Diagnostic.Error(ErrorIds.Redeclared, p.Line, TypeParameterClash(p.Name));
            copyReported.Add((d.Id, d.Line, d.Message));
            Add(d);
        }
    }

    /// <summary> F16 with S13: a type parameter of a function, one that holds a constant among them (T35), takes no name a variable
    /// at the outermost level of the top-level code reserves, as a variable of the function takes none (section 4), so that a body
    /// never chooses which of the two it reads. The refusal is of the declaration, whether or not a call makes a copy (T33), and the
    /// parameter stands for the rest of the function, so that its uses report nothing more (E1).
    /// </summary>
    private void RefuseReservedTypeParameters()
    {
        foreach (var f in functions.Values.SelectMany(list => list).Concat(duplicates).Concat(refused).Concat(unreadOverloads).Concat(GenericMethods()))
        {
            foreach (var p in f.Own.Where(p => !p.Redeclared && ReservedAt(p.Line).Contains(p.Name))) // a data type's, which a method of it names, are no function's (D16)
            {
                Report(ErrorIds.Redeclared, p.Line, $"`{p.Name}` is {ReservedKind(p.Name)}, whose name a type or constant parameter of a function cannot take (S13, F16)");
            }
        }
    }

    // ---- types and data --------------------------------------------------------------------------

    private void DeclareType(TypeDeclaration d)
    {
        static string SilentWords(TypeDeclarationKind kind, Modifiers set)
        {
            var words = Enum.GetValues<Modifiers>().Where(m => m != Modifiers.None && (set & m) == m).Select(m => m == Modifiers.Extern ? "`extern \"C\"`" : $"`{m.ToString().ToLowerInvariant()}`").ToList();
            var (type, rule) = kind switch
            {
                TypeDeclarationKind.Data => ("a `data` type", "D1"),
                TypeDeclarationKind.Class => ("a class", "K1"),
                TypeDeclarationKind.Interface => ("an interface", "K6"),
                TypeDeclarationKind.Enum => ("an `enum`", "D12"),
                TypeDeclarationKind.Flags => ("a `flags` type", "D13"),
                TypeDeclarationKind.Actor => ("an actor", "U1"),
                _ => ("a `union`", "D22"),
            };
            var member = (set & Modifiers.Static) != 0 && kind is TypeDeclarationKind.Data or TypeDeclarationKind.Class
                ? ": `static` stands before a member of the type's body, one that belongs to no instance (K7)"
                : "";
            return $"{string.Join(" and ", words)} before {type} {(words.Count == 1 ? "is" : "are")} text no rule gives a meaning ({rule}, E4){member}";
        }
        if (d.Kind == TypeDeclarationKind.ImplBlock)
        {
            impls.Add(d); // section 4: an `impl` block declares no name, and is read once every class is resolved (DeclareImpls)
            return;
        }

        var clash = IsDeclaredName(d.Name) || OfNumberedForm(d.Name, d.Line);
        if (clash)
        {
            Report(ErrorIds.Redeclared, d.Line, Redeclared(d.Name)); // a built-in name among them: `data List` could never be named (M9, T17)
        }

        // `pub` and `internal` (F9) and `closed` (K21) alone say something of a type, and `extern "C"` of a data type (R17); the type is
        // declared all the same, so that its uses give no error of their own (E1)
        var silent = d.Modifiers & ~(Modifiers.Pub | Modifiers.Internal | Modifiers.Closed | (d.Kind == TypeDeclarationKind.Data ? Modifiers.Extern : Modifiers.None));
        if (silent != Modifiers.None)
        {
            Report(ErrorIds.Syntax, d.Line, SilentWords(d.Kind, silent));
        }

        if (d.Kind == TypeDeclarationKind.Enum)
        {
            if (!clash)
            {
                DeclareEnum(d);
            }

            return;
        }

        if (d.Kind == TypeDeclarationKind.Flags)
        {
            if (!clash)
            {
                DeclareFlags(d);
            }

            return;
        }

        if (d.Kind == TypeDeclarationKind.Class && !clash)
        {
            DeclareClass(d); // K1: chapter 7
            return;
        }

        if (d.Kind == TypeDeclarationKind.Actor && !clash)
        {
            DeclareActor(d); // U1: chapter 19
            return;
        }

        if (d.Kind == TypeDeclarationKind.Interface && !clash)
        {
            DeclareInterface(d); // K6, K7
            return;
        }

        if (d.Kind == TypeDeclarationKind.Union)
        {
            DeclareUnion(d, clash); // D22
            return;
        }

        if (d.Kind != TypeDeclarationKind.Data)
        {
            return; // a class, an actor or an interface whose name was reported as `redeclared` above
        }

        if ((d.Modifiers & Modifiers.Extern) != 0)
        {
            if (!clash)
            {
                // §2, R17: a data type in C's layout, `extern "C" data Point(int X, int Y)`, which chapter 11 names and the checker
                // does not read; a use of it carries no error of its own (E1)
                NotSupported(d.Line, "a data type in C's layout, `extern \"C\" data` (R17)");
                unsupportedTypes.Add(d.Name);
                unsupportedBases[d.Name] = "a data type in C's layout that a data type names (R17)";
            }

            return;
        }

        if (d.TypeParameters.FirstOrDefault(p => p.Constant is not null) is { } holding)
        {
            if (!clash)
            {
                // T35: a `data` type's copies are no part of the build, so the type is not read, and a use of it carries no error of its
                // own (E1)
                NotSupported(holding.Line, "a type parameter that holds a constant, of a `data` type (T35)");
                unsupportedTypes.Add(d.Name);
                unsupportedBases[d.Name] = "a data type with a type parameter that holds a constant, which a data type names (T35)";
            }

            return;
        }

        if ((d.Modifiers & Modifiers.Closed) != 0 && d.TypeParameters.Count > 0)
        {
            if (!clash)
            {
                // K21: no type derives from a generic `data` type (T19), so a `closed` one would have no value; the type is not read (E1)
                NotSupported(d.Line, "`closed` on a `data` type with type parameters, from which no type derives (K21, T19)");
                unsupportedTypes.Add(d.Name);
                unsupportedBases[d.Name] = "a `closed` data type with type parameters, which a data type names (K21, T19)";
            }

            return;
        }

        var symbol = new DataSymbol(d.Name, d) { Linked = Linked(d.Name) };
        model.RecordDataType(d, symbol);
        foreach (var p in d.TypeParameters)
        {
            symbol.TypeParameters.Add(DeclareTypeParameter(p, symbol.TypeParameters));
        }

        if (clash)
        {
            refusedTypes.Add(symbol); // its fields are checked all the same; no type names it
            return;
        }

        dataTypes[d.Name] = symbol;
        dataDeclared.Add(symbol);
    }

    /// <summary>
    /// W1: each type of <see cref="Prelude"/> that <c>std/</c> declares <c>pub</c>, a <c>data</c> type, an enum or a class, by the symbol
    /// <c>std/</c>'s checker made of it, which this file reads as its own and does not resolve again, so that a class's methods are the
    /// ones <c>std/</c> checked and a member without <c>pub</c> stays private to it (F9); a name <c>std/</c> does not declare so stays
    /// unknown.
    /// </summary>
    private void DeclarePrelude()
    {
        if (std is null)
        {
            return;
        }

        // W1, S1: the types every file sees without a declaration are one set of symbols across std/ and the file, so that the
        // `IoError` a function of std/ gives, `HttpRequest.Read`'s among them, is the file's `IoError`
        foreach (var t in BuiltInTypes.Statements.OfType<TypeDeclaration>())
        {
            if (std.dataTypes.TryGetValue(t.Name, out var builtIn))
            {
                dataTypes[t.Name] = builtIn;
            }
            else if (std.enums.TryGetValue(t.Name, out var builtInEnum))
            {
                enums[t.Name] = builtInEnum;
            }
            else if (std.flagsTypes.TryGetValue(t.Name, out var builtInFlags))
            {
                flagsTypes[t.Name] = builtInFlags;
            }
        }

        foreach (var name in Prelude)
        {
            if (std.dataTypes.TryGetValue(name, out var data) && (data.Declaration.Modifiers & Modifiers.Pub) != 0)
            {
                dataTypes[name] = data;
                preludeSeen.Add(name);
            }
            else if (std.enums.TryGetValue(name, out var e) && (e.Declaration.Modifiers & Modifiers.Pub) != 0)
            {
                enums[name] = e;
                preludeSeen.Add(name);
            }
            else if (std.classes.TryGetValue(name, out var c) && (c.Declaration.Modifiers & Modifiers.Pub) != 0)
            {
                classes[name] = c;
                unsupportedBases[name] = "a class a data type names (chapter 7)"; // D6, as DeclareClass says of the file's own class
                preludeSeen.Add(name);
            }
        }
    }

    /// <summary>
    /// The name the module gives a type this file declares (<see cref="DataSymbol.Linked"/>): its own, but for a type of <c>std/</c> or of
    /// the runtime that is neither on the list of W1 nor built in, whose name a program can take. The space keeps it out of every
    /// program's names.
    /// </summary>
    private string Linked(string name) =>
        !library || Prelude.Contains(name) || BuiltInTypes.Statements.OfType<TypeDeclaration>().Any(t => t.Name == name) ? name : name + " of the library";

    /// <summary>W1, V9: what <c>redeclared</c> says to a file's own declaration of a type of the prelude this file sees.</summary>
    private string PreludeClash(string name) =>
        $"`{name}` is {(enums.ContainsKey(name) || name == NumberedForm.Kind ? "an enum" : classes.ContainsKey(name) || name == NumberedForm.Owner ? "a class" : "a data type")} of `std/` every file sees, declared before the file's own types (W1, V9)";

    /// <summary> W1, V9: a type parameter named like a type of the prelude this file sees binds the name in a scope, so it is
    /// <c>redeclared</c> at the parameter, as the file's own type so named is, and the parameter stands for the rest of the
    /// declaration, so that its uses report nothing more (E1).
    /// </summary>
    private void RefusePreludeTypeParameter(TypeParameter p)
    {
        if (preludeSeen.Contains(p.Name))
        {
            Report(ErrorIds.Redeclared, p.Line, PreludeClash(p.Name));
        }
    }

    /// <summary>
    /// V9, T19, T35: the symbol of a type parameter of a list, one that holds a constant among them. A name an earlier one of
    /// <paramref name="declared"/> has is <c>redeclared</c> at the later one, as Rust (E0403) and C# (CS0692) refuse it; the name is the
    /// first one's in the whole declaration, so that no argument gives the later one a type, and a call reports nothing more (E1).
    /// </summary>
    private TypeParameterSymbol DeclareTypeParameter(TypeParameter p, List<TypeParameterSymbol> declared)
    {
        var twice = declared.Any(t => t.Name == p.Name);
        if (twice)
        {
            Report(ErrorIds.Redeclared, p.Line, $"the type parameter `{p.Name}` is declared already (V9, T19)");
        }
        else
        {
            RefusePreludeTypeParameter(p);
        }

        return new TypeParameterSymbol(p.Name, p.Line) { HasDefault = p.Default is not null, Redeclared = twice };
    }

    /// <summary> D12, D20: an enum and its values, each name once: a name an earlier value has is <c>redeclared</c>, as Rust refuses a
    /// name given twice (E0428). A value may take the name of a member D18 gives every enum, <c>Number</c> or <c>From</c>, as Rust
    /// compiles a value of either name, and the place of the name tells them apart (section 4): <c>Plan.From(n)</c> is the conversion
    /// (<see cref="CheckEnumFrom"/>), <c>Plan.From</c> and <c>Plan.Number</c> are values (<see cref="EnumValue"/>) and <c>p.Number</c>
    /// is the member. The numbers are read once every function is declared (<see cref="CheckEnumNumbers"/>).
    /// </summary>
    private void DeclareEnum(TypeDeclaration d)
    {
        var symbol = new EnumSymbol(d.Name, d) { Linked = Linked(d.Name) };
        foreach (var value in d.Values)
        {
            if (symbol.Values.Contains(value.Name))
            {
                Report(ErrorIds.Redeclared, value.Line, $"`{d.Name}` has a value `{value.Name}` already (D20, V9)");
                symbol.Refused = true;
            }
            else
            {
                symbol.Values.Add(value.Name);
            }
        }

        enums[d.Name] = symbol;
        enumsDeclared.Add(symbol);
    }

    /// <summary>
    /// D13, D19: a <c>flags</c> type and its names in the order written; a name written twice is <c>redeclared</c>, as an enum's value is
    /// (D20, V9), and one named <c>None</c>, which D17 gives every flags type, is <c>flags-number</c>. Their bits are read once every
    /// function is declared (<see cref="CheckFlagsNumbers"/>).
    /// </summary>
    private void DeclareFlags(TypeDeclaration d)
    {
        var symbol = new FlagsSymbol(d.Name, d) { Linked = Linked(d.Name) };
        foreach (var flag in d.Values)
        {
            if (symbol.Names.Contains(flag.Name))
            {
                Report(ErrorIds.Redeclared, flag.Line, $"`{d.Name}` has a name `{flag.Name}` already (D13, V9)");
                symbol.Refused = true;
            }
            else if (flag.Name == "None")
            {
                Report(ErrorIds.FlagsNumber, flag.Line, $"`None` is the set that holds nothing, which every flags type has, so no name of `{d.Name}` is `None` (D17, D19)");
                symbol.Refused = true;
            }
            else
            {
                symbol.Names.Add(flag.Name);
            }
        }

        flagsTypes[d.Name] = symbol;
        flagsDeclared.Add(symbol);
    }

    /// <summary> D19: the bit of each name of a flags type, 1, 2, 4 and so on in their order, or the number its declaration writes, a
    /// constant expression of type <c>int</c> read as an enum's is (D18), written for every name or for none, as D20 says of an enum. A
    /// number that is not one bit (0, 3, a negative one), a bit that two names write, a name without a number beside one with a number, a
    /// number that is no constant, and more names than the 31 bits of an <c>int</c> below its sign, are <c>flags-number</c>; one past the
    /// range of an <c>int</c> is <c>constant-overflow</c>, which its folding reports (T6, L10). The names are counted before their numbers
    /// are read, so that a declaration of 32 names that numbers them all is <c>flags-number</c> at its 32nd name, as one that numbers none
    /// is, and not <c>constant-overflow</c> at the number of that name (D19). A number that is no constant is <c>flags-number</c> before
    /// its type is read, and a constant's type and range are read before its bit (D19).
    /// </summary>
    private void CheckFlagsNumbers()
    {
        // as `CheckEnumNumbers` leaves the numbers the checker of `std/` read
        foreach (var symbol in flagsTypes.Values.Where(f => f.Bits.Count == 0))
        {
            var flags = symbol.Declaration.Values.Where(v => symbol.Names.Contains(v.Name)).DistinctBy(v => v.Name).ToList();
            if (flags.Count > 31)
            {
                Report(ErrorIds.FlagsNumber, flags[31].Line, $"`{symbol.Name}` has more than 31 names, and an `int` has 31 bits below its sign, one for each name (D19)");
                symbol.Refused = true;
                continue;
            }

            var numbered = flags.Where(v => v.Number is not null).ToList();
            if (numbered.Count == 0)
            {
                if (!symbol.Refused)
                {
                    symbol.Bits.AddRange(flags.Select((_, i) => 1 << i));
                }

                continue;
            }

            frame = new Frame { IsTopLevel = true, ReturnType = Types.Void, Line = symbol.Line };
            var bits = new List<(string Name, int Bit)>();
            foreach (var flag in flags)
            {
                if (flag.Number is null)
                {
                    Report(ErrorIds.FlagsNumber, flag.Line, $"`{flag.Name}` has no number, and `{numbered[0].Name}` has one: number every name or none (D19, as D20 says of an enum)");
                    symbol.Refused = true;
                    continue;
                }

                var reading = readingConstant;
                readingConstant = true;
                stateRead = false;
                Push();
                var typed = CheckExpression(flag.Number, Types.Int);
                var told = Pop(commit: true).Exists(Fails); // what is wrong in the number beside the state it reads is its one error (E1)
                readingConstant = reading;
                if (typed.IsError && (!stateRead || told))
                {
                    symbol.Refused = true;
                    continue;
                }

                if (stateRead || typed.Constant is null) // R13: state, which has no type here
                {
                    // the constant before the type, as D20 reads an enum's (D19); the text says what is wrong, then the rule
                    Report(ErrorIds.FlagsNumber, flag.Number.Line, $"the number of `{flag.Name}` is no constant: a name's number is a constant expression of type `int`, a literal or literals that T6 folds (D19)");
                    symbol.Refused = true;
                    continue;
                }

                if (!Types.Assignable(typed.Type, Types.Int))
                {
                    ReportMismatch(typed.Type, Types.Int, flag.Number.Line, $"the number of `{flag.Name}` is {Types.A(typed.Type)} where an `int` is required", "D19");
                    symbol.Refused = true;
                    continue;
                }

                if (typed.Constant is not IntegerConstant number)
                {
                    // a constant of a type an `int` holds is an integer wherever T6 folds it: no program reaches this
                    Report(ErrorIds.FlagsNumber, flag.Number.Line, $"the number of `{flag.Name}` is a constant expression of type `int`: a literal, or literals that T6 folds (D19)");
                    symbol.Refused = true;
                    continue;
                }

                if (number.Value <= 0 || !number.Value.IsPowerOfTwo)
                {
                    Report(ErrorIds.FlagsNumber, flag.Number.Line, $"the number of `{flag.Name}` is {number.Value}, which is not one bit: a name's number is 1, 2, 4 and so on (D19)");
                    symbol.Refused = true;
                    continue;
                }

                var first = bits.FindIndex(b => b.Bit == (int)number.Value);
                if (first >= 0)
                {
                    Report(ErrorIds.FlagsNumber, flag.Number.Line, $"`{flag.Name}` has the bit {number.Value} that `{bits[first].Name}` has: each name has a bit of its own (D19)");
                    symbol.Refused = true;
                    continue;
                }

                bits.Add((flag.Name, (int)number.Value));
            }

            if (!symbol.Refused)
            {
                symbol.Bits.AddRange(bits.Select(b => b.Bit));
            }
        }
    }

    /// <summary>
    /// D18, D20: the numbers of the enums, each a constant expression of type <c>int</c>, written for every value or for none, no two
    /// alike, as Rust refuses a number given twice (E0081); a number that is not a constant is <c>enum-number</c> (section 4, an
    /// assumption there), and one past the range of an <c>int</c> <c>constant-overflow</c>, which its folding reports (T6, L10).
    /// </summary>
    private void CheckEnumNumbers()
    {
        // the checker of `std/` read those of a type every file sees, whose symbol all programs checked with it share (`DeclarePrelude`)
        foreach (var symbol in enums.Values.Where(e => e.Numbers.Count == 0))
        {
            var values = symbol.Declaration.Values.Where(v => symbol.Values.Contains(v.Name)).DistinctBy(v => v.Name).ToList();
            var numbered = values.Where(v => v.Number is not null).ToList();
            if (numbered.Count == 0)
            {
                continue;
            }

            frame = new Frame { IsTopLevel = true, ReturnType = Types.Void, Line = symbol.Line };
            var numbers = new List<(string Name, BigInteger Number)>();
            foreach (var value in values)
            {
                if (value.Number is null)
                {
                    var other = numbered[0].Name;
                    Report(ErrorIds.EnumNumber, value.Line, $"`{value.Name}` has no number, and `{other}` has one: number every value or none (D20)");
                    symbol.Refused = true;
                    continue;
                }

                var reading = readingConstant;
                readingConstant = true;
                stateRead = false;
                Push();
                var typed = CheckExpression(value.Number, Types.Int);
                var told = Pop(commit: true).Exists(Fails); // what is wrong in the number beside the state it reads is its one error (E1)
                readingConstant = reading;
                if (typed.IsError && (!stateRead || told))
                {
                    symbol.Refused = true;
                    continue;
                }

                if (stateRead || typed.Constant is null) // R13: state, which has no type here
                {
                    // the text says what is wrong, then the rule, as a flags name's does
                    Report(ErrorIds.EnumNumber, value.Number.Line, $"the number of `{value.Name}` is no constant: a name's number is a constant expression of type `int`, a literal or literals that T6 folds (D20)");
                    symbol.Refused = true;
                    continue;
                }

                if (!Types.Assignable(typed.Type, Types.Int))
                {
                    ReportMismatch(typed.Type, Types.Int, value.Number.Line, $"the number of `{value.Name}` is {Types.A(typed.Type)} where an `int` is required", "D20");
                    symbol.Refused = true;
                    continue;
                }

                if (typed.Constant is not IntegerConstant number)
                {
                    // a constant of a type an `int` holds is an integer wherever T6 folds it: no program reaches this
                    Report(ErrorIds.EnumNumber, value.Number.Line, $"the number of `{value.Name}` is a constant expression of type `int`: a literal, or literals that T6 folds (D20)");
                    symbol.Refused = true;
                    continue;
                }

                var first = numbers.FindIndex(n => n.Number == number.Value);
                if (first >= 0)
                {
                    Report(ErrorIds.EnumNumber, value.Number.Line, $"`{value.Name}` has the number {number.Value} that `{numbers[first].Name}` has (D20)");
                    symbol.Refused = true;
                }

                numbers.Add((value.Name, number.Value));
            }

            if (!symbol.Refused)
            {
                symbol.Numbers.AddRange(numbers.Select(n => n.Number));
            }
        }
    }

    /// <summary>
    /// Chapter 7, K10, K17, T19: a data type whose bases hold the explicit form of inheritance, a generic data type, or a class,
    /// an interface or a flags type is not read: that base is <c>not supported</c> at its line, and the type,
    /// with every data type whose base it is, joins the types the checker does not read, so that a use of any of them
    /// has the error type and carries nothing more (E1); the type's own fields would lack the base's (D7).
    /// </summary>
    private void RefuseUnreadBases()
    {
        bool changed;
        do
        {
            changed = false;
            foreach (var symbol in dataDeclared.ToList())
            {
                foreach (var b in symbol.Declaration.Bases)
                {
                    var construct = UnreadBase(b);
                    if (construct is null)
                    {
                        continue;
                    }

                    if (construct.Length > 0)
                    {
                        NotSupported(b.Line, construct);
                    }

                    dataTypes.Remove(symbol.Name);
                    dataDeclared.Remove(symbol);
                    unsupportedTypes.Add(symbol.Name);
                    unreadData.Add(symbol.Name);
                    changed = true;
                    break;
                }
            }
        }
        while (changed);
    }

    /// <summary>The construct a base names that the checker does not read; an empty text for a data type it does not read, whose own base carried the diagnostic; null for a base it reads.</summary>
    private string? UnreadBase(BaseSpecifier b) => b switch
    {
        { Arguments: not null } => "the explicit form of inheritance (K17)",
        { Type: NamedType n } when dataTypes.TryGetValue(n.Name, out var data) && data.IsGeneric => "a generic data type as a base (T19)",
        { Type: NamedType n } when unreadData.Contains(n.Name) => "",
        { Type: NamedType n } when unsupportedBases.TryGetValue(n.Name, out var construct) => construct,
        _ => null,
    };

    /// <summary>The base D6 gives a data type of the file: the first data type among its bases that the checker reads, as <see cref="ResolveData"/> takes it.</summary>
    private DataSymbol? BaseOf(DataSymbol symbol) => symbol.Declaration.Bases
        .Select(b => b.Type is NamedType n && UnreadBase(b) is null && dataTypes.TryGetValue(n.Name, out var data) ? data : null)
        .FirstOrDefault(data => data is not null);

    /// <summary> D6: a data type that is its own base, directly or through others, is <c>base-cycle</c> at the base that closes the
    /// cycle. That base is the base of the declaration that completes the cycle where the files of a program are read in the order of
    /// their paths: in the one file the checker reads, the member declared last. Each file is read from its top, a type that names
    /// itself as its base is a cycle of one, a cycle is one error, and a type that only derives from a cycle gets none (the record's
    /// reading). Each closing member is kept with its cycle, from itself round to itself.
    /// </summary>
    private void FindBaseCycles()
    {
        var order = dataDeclared.Select((symbol, index) => (symbol, index)).ToDictionary(p => p.symbol, p => p.index);
        var walked = new HashSet<DataSymbol>();
        foreach (var start in dataDeclared)
        {
            var path = new List<DataSymbol>();
            for (var d = start; d is not null && !walked.Contains(d); d = BaseOf(d))
            {
                var at = path.IndexOf(d);
                if (at >= 0)
                {
                    var members = path.Skip(at).ToList();
                    var closing = members.MaxBy(m => order[m])!;
                    var round = members.Skip(members.IndexOf(closing)).Concat(members.Take(members.IndexOf(closing))).Append(closing).ToList();
                    baseCycles[closing] = round;
                    break;
                }

                path.Add(d);
            }

            walked.UnionWith(path);
        }
    }

    /// <summary>Resolves the base (D6), then the fields, the base's first (D7); refuses what a <c>data</c> type does not have. Each type once, whatever the outcome.</summary>
    private void ResolveData(DataSymbol symbol)
    {
        if (symbol.Resolved)
        {
            return; // resolved already, as the base of another, or being resolved, as a base of itself
        }

        symbol.Resolved = true;
        var d = symbol.Declaration;
        typeContext = symbol.TypeParameters;
        // D6 gives a data type one base, the data type among the bases wherever it stands; a second one is text no rule gives a
        // meaning (E4); what the checker does not read among them left the type unread before (RefuseUnreadBases), unless the
        // type is a redeclared one, whose bases report it here
        DataSymbol? taken = null;
        foreach (var b in d.Bases)
        {
            if (UnreadBase(b) is { } construct)
            {
                if (construct.Length > 0)
                {
                    NotSupported(b.Line, construct);
                }

                continue;
            }

            if (b.Type is not NamedType named || !dataTypes.TryGetValue(named.Name, out var baseSymbol))
            {
                var baseType = Resolve(b.Type); // a name that is no type is `unknown-name` there (V10)
                if (!Types.IsError(baseType))
                {
                    Report(ErrorIds.TypeMismatch, b.Line, $"the base of a data type is a data type (D6), not `{baseType}`");
                }

                continue;
            }

            if (taken is not null)
            {
                Report(ErrorIds.Syntax, b.Line, $"a data type has one base, and `{named.Name}` is a second one (D6)");
                continue;
            }

            taken = baseSymbol;
            if (named.TypeArguments.Count > 0)
            {
                Report(ErrorIds.Syntax, b.Line, $"`{named.Name}` takes no type arguments (T19; E4 for another count)"); // the base is taken all the same, so that its fields carry no second error (E1)
            }

            if (baseCycles.TryGetValue(symbol, out var cycle))
            {
                Report(ErrorIds.BaseCycle, b.Line, $"the base `{named.Name}` closes a cycle of bases, {string.Join(" : ", cycle.Select(m => m.Name))}: a data type cannot be its own base (D6)"); // no base is set, so the walk up the bases ends
            }
            else
            {
                ResolveData(baseSymbol);
                typeContext = symbol.TypeParameters;
                symbol.Base = baseSymbol;
                if (!derivedData.TryGetValue(baseSymbol, out var below))
                {
                    derivedData.Add(baseSymbol, below = []);
                }

                below.Add(symbol);
                symbol.Fields.AddRange(baseSymbol.Fields);
            }
        }

        if (d.EqualBy.Count > 0)
        {
            NotSupported(d.Line, "equal by (K8)");
        }

        if (d.PrimaryConstructor is { Count: 0 })
        {
            Report(ErrorIds.Syntax, d.Line, $"a data type without fields is written as the bare name `data {d.Name}`, with no `()` (D8)");
        }

        foreach (var p in d.PrimaryConstructor ?? [])
        {
            if (p.Move)
            {
                NotSupported(p.Line, "`move` before a field of a primary constructor, which section 6 writes before a parameter (U12)");
            }

            if (p.Mut)
            {
                Report(ErrorIds.Syntax, p.Line, $"`mut` on the field `{p.Name}` of a data type has no meaning: the variable that holds the value decides (D4)");
            }

            var type = p.Type is null ? Types.Error : Resolve(p.Type);
            if (p.Type is null)
            {
                Report(ErrorIds.Syntax, p.Line, $"the field `{p.Name}` of a data type names its type (D1)");
            }
            else if (Types.IsVoid(type))
            {
                Report(ErrorIds.Syntax, p.Line, "`void` is no type of a field (F4)");
                type = Types.Error;
            }

            if (symbol.Field(p.Name) is not null)
            {
                Report(ErrorIds.Redeclared, p.Line, FieldTwice(p.Name, d.Name, symbol.Base?.Field(p.Name) is not null));
            }

            symbol.Fields.Add(new FieldSymbol(p.Name, type, p.Default is not null, p.Mut, p.Line)); // kept, so that the constructor's arity stays what is written
        }

        if (d.Members is { Count: > 0 } && !refusedTypes.Contains(symbol))
        {
            dataBodies.Add(symbol); // D16: declared once every base is known (DeclareDataBodies)
        }

        typeContext = null;
    }

    /// <summary> D9, N1: a nullable case after the first of a union as a type writes it, <c>User | IoError?</c>, is <c>nullable-case</c>:
    /// the first case, the success, is the one that can be nullable (section 4; assumed: the id and the text, which names the types that
    /// can be meant).
    /// </summary>
    private void ReportLateNullable(int line, List<KurzType> cases, KurzType late)
    {
        var plain = cases.SelectMany(c => c is UnionType { Named: null } u && Types.NonNull(u) is null ? u.Cases : [c]).Select(c => Types.NonNull(c) ?? c).ToList();
        var meant = !CanBeNullable(plain[0]) ? string.Empty
            : Types.Union(plain) is not UnionType { Named: null } one
            ? $": `{Types.Nullable(plain[0])}` alone holds both"
            : $": `{Types.Union([Types.Nullable(plain[0]), .. plain.Skip(1)])}` has a success that can be `null`, and `{Types.Nullable(one)}` a `null` beside its cases";
        Report(ErrorIds.NullableCase, line, $"`{late}` stands after the first case of a union, and the first case alone can be nullable{meant} (D9, N1)");
    }

    /// <summary>D9, N1: whether a type writes a nullable type as itself or as a case of it, <c>User?</c> or <c>(User? | Fault)</c>, and not a type parameter that stands for one.</summary>
    private static bool WritesNullable(TypeSyntax type) => type is NullableType || (type is Syntax.UnionType u && u.Cases.Any(WritesNullable));

    private KurzType Resolve(TypeSyntax type)
    {
        switch (type)
        {
            case Syntax.VoidType:
                return Types.Void;
            case NamedType n:
                return ResolveNamed(n);
            case ReadType r:
                return r.Type; // Q10
            case NullableType n:
                return ResolveNullable(n);
            case ConditionalCase c:
                return ResolveConditional(c); // O12
            case Syntax.UnionType u:
                {
                    var cases = u.Cases.Select(Resolve).ToList();
                    if (cases.OfType<WeakRefType>().FirstOrDefault() is { } weak)
                    {
                        NotSupported(u.Line, $"a nullable case of a union, `{weak}` (N1, D9)"); // the record says nothing of a weak reference as a case
                        return Types.Error;
                    }

                    if (cases.Any(Types.IsError))
                    {
                        return Types.Error;
                    }

                    // a case listed twice is one case (D9), so a nullable one the union opens with already is none after the first
                    var opens = Types.NullableIn(cases[0]);
                    var late = cases.Zip(u.Cases).Skip(1).Where(c => Types.NullableIn(c.First) is { } held && !(opens is not null && Types.Same(held, opens))).ToList();
                    if (late.Count > 0)
                    {
                        if (!late.Any(c => WritesNullable(c.Second)))
                        {
                            NotSupported(u.Line, Types.LateNullable(new UnionType(cases))!); // T33: `Fault | T` in a copy for an `int?`, where no text writes the `?`
                            return Types.Error;
                        }

                        ReportLateNullable(u.Line, cases, Types.NullableIn(late.First(c => WritesNullable(c.Second)).First)!);
                        return Types.Error;
                    }

                    return u.Cases[0] is NamedType ? Types.Result(cases[0], cases.Skip(1)) : Types.Union(cases); // O1, issue 76: a name is a union in a copy alone
                }

            case Syntax.FunctionType f:
                {
                    var parameters = f.Parameters.Select(Resolve).ToList();
                    var result = Resolve(f.Result);
                    result = f.Result is NamedType && result is UnionType { Named: null } ? Types.Result(result, []) : result; // O1, issue 76
                    if (parameters.Any(Types.IsVoid))
                    {
                        Report(ErrorIds.Syntax, f.Line, "`void` is no type of a parameter (F4)"); // no call could fill it (issue 45)
                        return Types.Error;
                    }

                    if (WeakUnread(f.Line, "a parameter or the result of a function type", [.. parameters, result]))
                    {
                        return Types.Error;
                    }

                    return parameters.Any(Types.IsError) || Types.IsError(result) ? Types.Error : new FunctionType(parameters, result, f.Moves, f.Pure);
                }

            case WeakType w:
                return ResolveWeak(w); // R3, R5
            case Syntax.PointerType p:
                return PointerTo(Resolve(p.Pointee), p.Line, "a pointer"); // R10, R14
            case ExternFunctionType f:
                return ResolveCFunctionType(f); // R17
            case ConstantTypeArgument c:
                // T35: a literal stands among a call's type arguments where the type parameter holds a constant, and is no type
                Report(ErrorIds.TypeMismatch, c.Line, "a literal stands where a type is required, among a call's type arguments (T35, T1)");
                return Types.Error;
            default:
                throw new InvalidOperationException(type.GetType().Name);
        }
    }

    private KurzType ResolveNamed(NamedType n)
    {
        if (n.Name.Contains('.'))
        {
            return ResolveDotted(n); // T33: `f.Type`
        }

        if (n.TypeArguments.Count == 0 && typeSlots.TryGetValue(n.Name, out var slotType))
        {
            return slotType; // J5: in the block a use fills, the type its type slot took (BindTypeSlots)
        }

        if (Types.ByName.TryGetValue(n.Name, out var primitive))
        {
            if (n.TypeArguments.Count > 0)
            {
                Report(ErrorIds.Syntax, n.Line, $"`{n.Name}` takes no type arguments (T17)");
                return Types.Error;
            }

            return primitive;
        }

        if (n.Name == "Bytes")
        {
            if (n.TypeArguments.Count > 0)
            {
                Report(ErrorIds.Syntax, n.Line, "`Bytes` takes no type arguments: it is `List<byte>` (M9, T17)");
                return Types.Error;
            }

            return new ListType(Types.Byte); // M9: the second name of a list of bytes (section 4)
        }

        if (n.Name == "TextBuilder")
        {
            if (n.TypeArguments.Count > 0)
            {
                Report(ErrorIds.Syntax, n.Line, "`TextBuilder` takes no type arguments (X15, T17)");
                return Types.Error;
            }

            return new TextBuilderType(); // X15: a name every file sees (W1)
        }

        if (n.Name == "List")
        {
            if (n.TypeArguments.Count != 1)
            {
                Report(n.TypeArguments.Count == 0 ? ErrorIds.CannotInfer : ErrorIds.Syntax, n.Line, "`List` takes one type argument (M9, T17)");
                return Types.Error;
            }

            var element = ResolveTypeArgument(n.TypeArguments[0], "`List`");
            return Types.IsError(element) ? Types.Error : new ListType(element);
        }

        if (n.Name == "Map")
        {
            if (n.TypeArguments.Count != 2)
            {
                Report(n.TypeArguments.Count == 0 ? ErrorIds.CannotInfer : ErrorIds.Syntax, n.Line, "`Map` takes two type arguments (M9, T17; E4 for another count)");
                return Types.Error;
            }

            var key = ResolveTypeArgument(n.TypeArguments[0], "`Map`");
            var value = ResolveTypeArgument(n.TypeArguments[1], "`Map`");
            return Types.IsError(key) || Types.IsError(value) || RefusesWrittenKey(n.TypeArguments[0], n.Line) ? Types.Error : MapOf(key, value, n.Line);
        }

        if (n.Name == "Command")
        {
            if (n.TypeArguments.Count > 0)
            {
                Report(ErrorIds.Syntax, n.Line, "`Command` takes no type arguments (S17, T17)");
                return Types.Error;
            }

            return Types.Command;
        }

        if (n.Name == "ChildProcess")
        {
            if (n.TypeArguments.Count > 0)
            {
                Report(ErrorIds.Syntax, n.Line, "`ChildProcess` takes no type arguments (S19, T17)");
                return Types.Error;
            }

            return Types.ChildProcess;
        }

        if (n.Name is "File" or "TcpListener" or "TcpStream" or "TcpReader" or "TcpWriter")
        {
            if (n.TypeArguments.Count > 0)
            {
                Report(ErrorIds.Syntax, n.Line, $"`{n.Name}` takes no type arguments (S5, S9, T17)");
                return Types.Error;
            }

            return n.Name switch
            {
                "File" => Types.File,
                "TcpListener" => Types.TcpListener,
                "TcpReader" => Types.TcpReader,
                "TcpWriter" => Types.TcpWriter,
                _ => Types.TcpStream,
            };
        }

        if (HasherOf(n.Name) is { } hasher)
        {
            if (n.TypeArguments.Count > 0)
            {
                Report(ErrorIds.Syntax, n.Line, $"`{n.Name}` takes no type arguments (H3, T17)");
                return Types.Error;
            }

            return new HasherType(hasher);
        }

        if (n.TypeArguments.Count == 0 && onText?.Original.TypeParameters.FirstOrDefault(p => p.Name == n.Name) is { Constant: null } own)
        {
            return new TypeParameterType(own); // T19, T33: as the text of the copy's function writes it
        }

        if (BoundType(n.Name) is { } bound && n.TypeArguments.Count == 0)
        {
            return bound; // T33: in a copy, the type argument its call gave
        }

        var parameter = TypeParameter(n.Name);
        if ((parameter?.Constant ?? BoundConstant(n.Name)?.Of) is { } constant)
        {
            if (Types.IsError(constant))
            {
                return Types.Error; // T35: its constant's type has its diagnostic already (E1)
            }

            // T35: it holds a value, and names no type, as a variable's name names none (V10); in a copy, the constant it is bound to
            Report(ErrorIds.UnknownName, n.Line, $"no type named `{n.Name}` is visible here: `{n.Name}` holds a constant of `{constant.Text}` (V10, T35)");
            return Types.Error;
        }

        if (parameter is not null)
        {
            return new TypeParameterType(parameter);
        }

        if (dataTypes.TryGetValue(n.Name, out var data))
        {
            if (n.TypeArguments.Count == 0 && data.IsGeneric)
            {
                Report(ErrorIds.CannotInfer, n.Line, $"`{n.Name}` takes {data.TypeParameters.Count} type arguments, and a type names them (T19, T27)");
                return Types.Error;
            }

            if (n.TypeArguments.Count != data.TypeParameters.Count)
            {
                Report(ErrorIds.Syntax, n.Line, $"`{n.Name}` takes {data.TypeParameters.Count} type arguments (T19)");
                return Types.Error;
            }

            var arguments = n.TypeArguments.Select(t => ResolveTypeArgument(t, $"`{n.Name}`")).ToList();
            if (WeakUnread(n.Line, "a type argument of a data type", [.. arguments]))
            {
                return Types.Error;
            }

            if (arguments.Any(Types.IsError))
            {
                return Types.Error;
            }

            // T19: the limits at every use that names the type with its arguments, never implied by a signature
            if (!MeetsLimits(data.TypeParameters, AsWritten(n.TypeArguments, arguments), n.Line, data.Name))
            {
                return Types.Error;
            }

            var type = new DataType(data, arguments);
            return HoldsFieldTypes(type, n.Line) ? type : Types.Error; // T33, D25: a field of the type `V.FieldType<A>`
        }

        if (classes.TryGetValue(n.Name, out var classSymbol))
        {
            if (classSymbol.IsGeneric)
            {
                return ResolveGenericClass(n, classSymbol);
            }

            if (n.TypeArguments.Count > 0)
            {
                Report(ErrorIds.Syntax, n.Line, $"`{n.Name}` takes no type arguments (K1, T19)");
                return Types.Error;
            }

            return classSymbol.IsActor ? new ActorType(classSymbol) : new ClassType(classSymbol); // U1, K1
        }

        if (interfaces.TryGetValue(n.Name, out var face))
        {
            if (n.TypeArguments.Count > 0)
            {
                Report(ErrorIds.Syntax, n.Line, $"`{n.Name}` takes no type arguments (K6, T19)");
                return Types.Error;
            }

            return new InterfaceType(face); // K6
        }

        if (enums.TryGetValue(n.Name, out var enumSymbol))
        {
            if (n.TypeArguments.Count > 0)
            {
                Report(ErrorIds.Syntax, n.Line, $"`{n.Name}` takes no type arguments (D12, T19)");
                return Types.Error;
            }

            return new EnumType(enumSymbol);
        }

        if (flagsTypes.TryGetValue(n.Name, out var flagsSymbol))
        {
            if (n.TypeArguments.Count > 0)
            {
                Report(ErrorIds.Syntax, n.Line, $"`{n.Name}` takes no type arguments (D13, T19)");
                return Types.Error;
            }

            return new FlagsType(flagsSymbol);
        }

        if (unions.TryGetValue(n.Name, out var union))
        {
            if (union.Refused)
            {
                return Types.Error; // D22: a union whose declaration was refused carries no error of its own, its type arguments none (E1)
            }

            if (n.TypeArguments.Count > 0)
            {
                Report(ErrorIds.Syntax, n.Line, $"`{n.Name}` takes no type arguments (D22, T19)");
                return Types.Error;
            }

            return union.Type; // D22
        }

        if (IsUnreadType(n.Name))
        {
            return Types.Error;
        }

        if (ResolveVector(n) is { } vector)
        {
            return vector; // R18, where no declaration gives the name
        }

        if (ResolveAtomic(n) is { } atomic)
        {
            return atomic; // R19, where no declaration gives the name
        }

        Report(ErrorIds.UnknownName, n.Line, $"no type named `{n.Name}` is visible here (V10)");
        return Types.Error;
    }

    /// <summary> T19, K1, U1: a generic class or actor named as a type, read as a generic data type is: with as many type arguments as it
    /// has type parameters, each meeting its limits at the use, else the error a data type's name gives; its type is that of its instance
    /// for those arguments (<see cref="ClassSymbol.Instance"/>).
    /// </summary>
    private KurzType ResolveGenericClass(NamedType n, ClassSymbol symbol)
    {
        if (n.TypeArguments.Count == 0)
        {
            Report(ErrorIds.CannotInfer, n.Line, $"`{n.Name}` takes {symbol.TypeParameters.Count} type arguments, and a type names them (T19, T27)");
            return Types.Error;
        }

        if (n.TypeArguments.Count != symbol.TypeParameters.Count)
        {
            Report(ErrorIds.Syntax, n.Line, $"`{n.Name}` takes {symbol.TypeParameters.Count} type arguments (T19)");
            return Types.Error;
        }

        var arguments = n.TypeArguments.Select(t => ResolveTypeArgument(t, $"`{n.Name}`")).ToList();
        if (WeakUnread(n.Line, $"a type argument of {(symbol.IsActor ? "an actor" : "a class")}", [.. arguments]) || arguments.Any(Types.IsError))
        {
            return Types.Error;
        }

        if (!MeetsLimits(symbol.TypeParameters, AsWritten(n.TypeArguments, arguments), n.Line, symbol.Name))
        {
            return Types.Error;
        }

        var instance = symbol.Instance(arguments);
        return symbol.IsActor ? new ActorType(instance) : new ClassType(instance);
    }

    /// <summary>
    /// T17: a type argument written in a type or a call, where `void` is <c>void-type-argument</c>, as C# refuses it (CS1547): no value
    /// has the type `void`, so it is refused here before the emitter writes a list or a copy of it.
    /// </summary>
    private KurzType ResolveTypeArgument(TypeSyntax argument, string of)
    {
        if (argument is NamedType { TypeArguments.Count: 0 } n && BoundType(n.Name) is null
            && (TypeParameter(n.Name)?.Constant ?? BoundConstant(n.Name)?.Of) is { } constant)
        {
            // T35: the name of a type parameter that holds a constant, among type arguments where a type stands, is a constant there, as
            // a literal and an enum's value are, and rustc refuses the three alike (E0747)
            Report(ErrorIds.TypeMismatch, n.Line, $"`{n.Name}` holds a value of `{constant.Text}`, where a type stands (T35, T1)");
            return Types.Error;
        }

        var type = Resolve(argument);
        if (Types.IsVoid(type))
        {
            Report(ErrorIds.VoidTypeArgument, argument.Line, $"`void` as a type argument of {of}, which no value has (T17)");
            return Types.Error;
        }

        return type;
    }

    private TypeParameterSymbol? TypeParameter(string name)
    {
        if (typeContext is not null)
        {
            return typeContext.FirstOrDefault(p => p.Name == name);
        }

        for (var f = frame; f is not null; f = f.Outer)
        {
            var found = f.TypeParameters.FirstOrDefault(p => p.Name == name);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    // ---- functions -------------------------------------------------------------------------------

    /// <summary>F6, V9: the name of a function, declared before any signature is resolved; a name a data type or a built-in has is <c>redeclared</c> and no call can pick the function.</summary>
    private void DeclareFunction(FunctionDeclaration d)
    {
        var symbol = new FunctionSymbol(d.Name, d);
        model.RecordFunction(d, symbol);
        foreach (var p in d.TypeParameters)
        {
            symbol.TypeParameters.Add(DeclareTypeParameter(p, symbol.TypeParameters));
        }

        if (OfNumberedForm(d.Name, d.Line) || dataTypes.ContainsKey(d.Name) || classes.ContainsKey(d.Name) || interfaces.ContainsKey(d.Name) || enums.ContainsKey(d.Name) || flagsTypes.ContainsKey(d.Name) || unions.ContainsKey(d.Name) || unsupportedTypes.Contains(d.Name) || IsBuiltInName(d.Name) || IsProcessName(d.Name) || cFunctions.ContainsKey(d.Name) || stateNames.Contains(d.Name))
        {
            Report(ErrorIds.Redeclared, d.Line, Redeclared(d.Name)); // a C declaration's among them, which has one name (R16)
            refused.Add(symbol); // its signature, defaults and body are checked all the same
            return;
        }

        if (!functions.TryGetValue(d.Name, out var list))
        {
            list = [];
            functions[d.Name] = list;
        }

        list.Add(symbol);
    }

    /// <summary>F1, F4, T19: the parameter and result types of a function, resolved once every data type of the file is declared.</summary>
    private void ResolveSignature(FunctionSymbol symbol)
    {
        var d = symbol.Declaration!;
        typeContext = symbol.TypeParameters;
        foreach (var (p, parameter) in d.TypeParameters.Zip(symbol.TypeParameters))
        {
            var around = d.Inner is not null && !symbol.Own.Contains(parameter); // F20: the declaration around the block reports what its limits say
            if (around)
            {
                Push(drops: true);
            }

            ResolveLimits(p, parameter);
            if (p.Constant is not null)
            {
                parameter.Constant = ResolveConstantParameter(symbol, p);
            }

            if (around)
            {
                Pop(commit: false);
            }
        }

        DefaultsStandLast(d);
        var unsupportedModifiers = d.Modifiers & ~(Modifiers.Pub | Modifiers.Internal | Modifiers.Naked | Modifiers.Extern | Modifiers.Promise);
        if (unsupportedModifiers != Modifiers.None)
        {
            if ((unsupportedModifiers & Modifiers.Thread) != 0)
            {
                NotSupported(d.Line, "`thread static` before a function, which R13 states before state alone (R13)");
            }
            else
            {
                var word = unsupportedModifiers.ToString().Split(',')[0].ToLowerInvariant();
                Report(ErrorIds.Syntax, d.Line, $"`{word}` has no meaning before a function of a file, which belongs to no type: leave it out (F9, K7)");
            }

            modifiedFunctions.Add(symbol); // not read: its signature, defaults and body are read with their diagnostics dropped (E1)
        }

        Unread(symbol, () => ResolveTypes(symbol, d));
        typeContext = null;
        if (symbol.TakesC && !modifiedFunctions.Contains(symbol))
        {
            CheckCSignature(symbol, d); // R12, R16
        }
    }

    /// <summary>T35: a type parameter with a default comes after every one without, as Rust orders them, so that a call leaves out the last.</summary>
    private void DefaultsStandLast(FunctionDeclaration d)
    {
        if (d.TypeParameters.SkipWhile(p => p.Default is null).FirstOrDefault(p => p.Default is null) is { } after)
        {
            Report(ErrorIds.Syntax, after.Line, $"the type parameter `{after.Name}` without a default follows one with a default (T35)");
        }
    }

    /// <summary> T19: the interfaces and the class the limits of a type parameter name, read with the type parameters of its declaration
    /// in scope. A limit names an interface or a class that can have derived classes, which every class but an actor can (K6, U1);
    /// any other type, a data type, an enum, a number type, a type parameter, a union and a function type among them, is
    /// <c>limit-not-interface</c>, the union and the function type that the parser reads there as a reading; a limit named
    /// twice in one list is <c>syntax</c>. A second class, and a class after an interface, are <c>not supported</c>, as a reading
    /// of the build, as a class's second base and its base after an interface are (K6, K7). A generic interface as a limit stands and is
    /// <c>not supported</c>. Each limit that is not read leaves the parameter with a limit unread, whose members and
    /// arguments report nothing more (E1).
    /// </summary>
    private void ResolveLimits(TypeParameter p, TypeParameterSymbol parameter)
    {
        if (!parameter.Redeclared && p.Constant is null && !preludeSeen.Contains(p.Name) && HasType(p.Name) && !BuiltInParameters.Contains(p))
        {
            // V9: it would hide the type in the declaration, as one of the prelude's (W1, RefusePreludeTypeParameter); one that holds a constant names no type (T35); issue 45
            Report(ErrorIds.Redeclared, p.Line, $"the type parameter `{p.Name}` has the name of a type of the program (V9, T19)");
        }

        foreach (var limit in p.Limits)
        {
            if (limit is NamedType { } n && genericInterfaces.Contains(n.Name))
            {
                NotSupported(limit.Line, "a generic interface as a limit (T19)");
                parameter.LimitUnread = true;
                continue;
            }

            if (limit is NamedType { Name: CrossesLimit, TypeArguments.Count: 0 })
            {
                CrossesAmongLimits(limit, p, parameter);
                continue;
            }

            if (limit is NamedType { Name: KeyLimit, TypeArguments.Count: 0 } && !DeclaresType(KeyLimit))
            {
                if (parameter.Keys)
                {
                    Report(ErrorIds.Syntax, limit.Line, $"`{KeyLimit}` is named twice among the limits of `{p.Name}` (T19)");
                }

                parameter.Keys = true;
                continue;
            }

            if (limit is NamedType { TypeArguments.Count: 0 } bare && classes.TryGetValue(bare.Name, out var unwritten) && unwritten.IsGeneric)
            {
                // T19: the generic class by its name alone, as with its type arguments written (assumed: the build's reading)
                NotSupported(limit.Line, $"the generic class `{unwritten.Name}` as a limit (T19)");
                parameter.LimitUnread = true;
                continue;
            }

            var type = Resolve(limit);
            if (Types.IsError(type))
            {
                parameter.LimitUnread = true; // its diagnostic is reported (E1)
            }
            else if (type is InterfaceType face)
            {
                if (parameter.Limits.Contains(face.Symbol))
                {
                    Report(ErrorIds.Syntax, limit.Line, $"`{face.Symbol.Name}` is named twice among the limits of `{p.Name}` (T19)");
                }
                else
                {
                    parameter.Limits.Add(face.Symbol);
                }
            }
            else if (type is ClassType { Symbol: var generic } && (generic.IsGeneric || generic.Generic is not null))
            {
                // T19: a generic class, of which no class derives (K6), as a limit, which no answer reaches (assumed: the build's
                // reading)
                NotSupported(limit.Line, $"the generic class `{generic.Declared.Name}` as a limit (T19)");
                parameter.LimitUnread = true;
            }
            else if (type is ClassType { Symbol: var named })
            {
                if (ReferenceEquals(parameter.ClassLimit, named))
                {
                    Report(ErrorIds.Syntax, limit.Line, $"`{named.Name}` is named twice among the limits of `{p.Name}` (T19)");
                }
                else if (parameter.ClassLimit is not null || parameter.Limits.Count > 0)
                {
                    NotSupported(limit.Line, parameter.ClassLimit is not null
                        ? $"a second class, `{named.Name}`, among the limits of `{p.Name}` (T19)"
                        : $"the class `{named.Name}` after an interface among the limits of `{p.Name}` (T19)");
                    parameter.LimitUnread = true;
                }
                else
                {
                    parameter.ClassLimit = named;
                }
            }
            else
            {
                Report(ErrorIds.LimitNotInterface, limit.Line, $"`{type.Text}` is neither an interface nor a class that can have derived classes, which a limit names (T19)");
                parameter.LimitUnread = true;
            }
        }
    }

    /// <summary>The name of the limit of the prelude that a type meets by crossing into an actor with no word (U1, T19).</summary>
    private const string CrossesLimit = "Crosses";

    /// <summary> M9, T19: the name of the limit of the prelude that every type meets which a map takes as its key (<see cref="MeetsKey"/>).
    /// A program's own type of that name is what the limit names there, so that a program with an <c>interface Key</c> keeps its meaning
    /// <i>(assumed)</i>.
    /// </summary>
    private const string KeyLimit = "Key";

    /// <summary>T19: whether the program declares a type of the name, or a type parameter in scope has it.</summary>
    private bool DeclaresType(string name) => HasType(name) || TypeParameter(name) is not null;

    private bool HasType(string name) =>
        dataTypes.ContainsKey(name) || classes.ContainsKey(name) || interfaces.ContainsKey(name) || enums.ContainsKey(name)
        || flagsTypes.ContainsKey(name) || unions.ContainsKey(name) || unsupportedTypes.Contains(name);

    /// <summary> U1, T19: <c>Crosses</c> among the limits of a type parameter, a limit of the prelude that is no interface, met by a type's
    /// structure (<see cref="MeetsCrosses"/>), which <c>limit-not-interface</c> lets pass and <c>+</c> joins to the others; named twice in
    /// one list it is <c>syntax</c>, as an interface is. Where the program declares a type of that name, or a type parameter in scope
    /// has it, the limit is <c>not supported</c> <i>(assumed: the build's reading)</i>.
    /// </summary>
    private void CrossesAmongLimits(TypeSyntax limit, TypeParameter p, TypeParameterSymbol parameter)
    {
        if (DeclaresType(CrossesLimit))
        {
            NotSupported(limit.Line, $"the limit `{CrossesLimit}` of `{p.Name}` beside a type of the program of that name (U1, T19)");
            parameter.LimitUnread = true;
        }
        else if (parameter.Crosses)
        {
            Report(ErrorIds.Syntax, limit.Line, $"`{CrossesLimit}` is named twice among the limits of `{p.Name}` (T19)");
        }
        else
        {
            parameter.Crosses = true;
        }
    }

    /// <summary> T35: the type of the constant a type parameter holds: an integer type, <c>bool</c> or <c>char</c>, whose value a call writes
    /// as a literal among its type arguments, or an <c>enum</c>, whose value it writes by name. Another type is <c>syntax</c>, where rustc
    /// gives an error of its own. A function whose constant has no type of the list, or a type that is no name it can read, is read, with the
    /// constant of no type, whose uses and the type argument a call gives it report nothing more, while its body's own errors, and a call's
    /// count of type arguments and its arguments, are reported (E1).
    /// </summary>
    private KurzType ResolveConstantParameter(FunctionSymbol symbol, TypeParameter p)
    {
        var type = Resolve(p.Constant!);
        if (Types.IsError(type) || HoldsConstant(type))
        {
            return type; // a type that was not read has its diagnostic, and the function is read, the uses of its constant reporting nothing more (E1)
        }

        Report(ErrorIds.Syntax, p.Line, $"`{type.Text}` is no type of a constant type parameter, whose type is an integer type, `bool`, `char` or an `enum` (T35)");
        return Types.Error; // the function is read, as for a type that was not read, the constant of no type (E1)
    }

    /// <summary>T35: the types a type parameter's constant can have, as the record lists them.</summary>
    private static bool HoldsConstant(KurzType type) => Types.IsInteger(type) || type is EnumType || type == Types.Bool || type == Types.Char;

    private void ResolveTypes(FunctionSymbol symbol, FunctionDeclaration d)
    {
        if ((d.Modifiers & Modifiers.Vouched) != 0 && !allowRaw)
        {
            Report(ErrorIds.RawNotAllowed, d.Line, NeedsGrant("`vouch pure`, a promise that nobody checks,", "raw", "F19, R7"));
        }

        resultOf = symbol; // O12: a condition behind a case reads this function's type parameters
        symbol.ReturnType = symbol.DataField?.Type ?? Resolve(d.ReturnType); // D16: a field of a data body has its type already, whose error is said there (E1)
        resultOf = null;
        foreach (var p in d.Parameters)
        {
            resultOf = p.Name == "this" ? null : symbol; // T33: a method of a `data` type is handed a value of it, whose type was judged where it was written
            var type = p.Type is null ? Types.Error : Resolve(p.Type);
            resultOf = null;
            if (p.Type is null)
            {
                Report(ErrorIds.Syntax, p.Line, $"the parameter `{p.Name}` of a function needs a type (F1)");
            }
            else if (Types.IsVoid(type))
            {
                Report(ErrorIds.Syntax, p.Line, "`void` is no type of a parameter (F4)");
                type = Types.Error;
            }

            if (symbol.Parameters.Any(q => q.Name == p.Name))
            {
                Report(ErrorIds.Redeclared, p.Line, $"the parameter `{p.Name}` is declared already (V9)");
            }

            if (p.Move && (d.Modifiers & Modifiers.Naked) != 0)
            {
                NotSupported(p.Line, "`move` before a parameter of a `naked` function (U12, R12)");
            }

            symbol.Parameters.Add(new ParameterSymbol(p.Name, type, p.Mut, p.Default is not null, p.Line, p.Move));
        }
    }

    /// <summary>
    /// K7, M6: a function of the file with a modifier of a method is not read, and neither is a call of its name, whichever
    /// function of the name the call would pick: the modifier's meaning is not applied, so the call could carry an error
    /// the program does not have (E1). The other functions of the name are checked all the same.
    /// </summary>
    private void RefuseModifiedFunctions()
    {
        foreach (var name in modifiedFunctions.Select(f => f.Name).Distinct(StringComparer.Ordinal).ToList())
        {
            if (functions.Remove(name, out var list))
            {
                unreadOverloads.AddRange(list);
                unreadFunctions.Add(name);
            }
        }
    }

    /// <summary>
    /// F12: two functions of one name whose parameters do not differ in number or in type at some
    /// place; names, defaults and <c>mut</c> make no difference. The later one is the error and is
    /// taken out of the overloads a call can pick, so that the call carries no second error (E1); its
    /// body is checked all the same.
    /// </summary>
    private void CheckDuplicateFunctions()
    {
        foreach (var list in functions.Values)
        {
            for (var i = 1; i < list.Count; i++)
            {
                for (var j = 0; j < i; j++)
                {
                    if (list[i].DataOwner is null ? SameParameters(list[j], list[i]) : SameWritten(list[j], list[i]))
                    {
                        Report(ErrorIds.DuplicateFunction, list[i].Line, $"`{list[i].Name}` is declared already with these parameter types (F12)");
                        duplicates.Add(list[i]);
                        list.RemoveAt(i);
                        i--;
                        break;
                    }
                }
            }
        }
    }

    /// <summary>
    /// F12, D16: whether two methods of a data type take the same parameters as written, without the value a method that is not
    /// <c>static</c> takes first, so that a <c>static</c> method and one of a value are two of one name as a class's are.
    /// </summary>
    private static bool SameWritten(FunctionSymbol a, FunctionSymbol b) =>
        SameTaken(a, a.Parameters.Skip(TakesThis(a) ? 1 : 0).ToList(), b, b.Parameters.Skip(TakesThis(b) ? 1 : 0).ToList());

    /// <summary>O10: a function whose success case is <c>void</c> needs no <c>return</c> with a value.</summary>
    private static bool SuccessIsVoid(KurzType type) => type is VoidType || type is UnionType { Cases: [VoidType, ..] };

    /// <summary>F3: a result a bare <c>return</c> gives, <c>void</c> or a union with a <c>void</c> case, the success or another (issue K641).</summary>
    private static bool HoldsVoid(KurzType type) => type is VoidType || (type is UnionType u && u.Cases.Any(c => c is VoidType));

    /// <summary>F12 names the parameters only: the type parameters are matched by their position, and their count makes no difference.</summary>
    private static bool SameParameters(FunctionSymbol a, FunctionSymbol b) => SameTaken(a, a.Parameters, b, b.Parameters);

    private static bool SameTaken(FunctionSymbol a, List<ParameterSymbol> taken, FunctionSymbol b, List<ParameterSymbol> other)
    {
        if (taken.Count != other.Count)
        {
            return false;
        }

        // D16, T19: a method of a generic `data` type has the type's type parameters after its own, whose count can be another at the other one
        var (ownA, ownB) = (a.Own.Count(), b.Own.Count());
        var own = Math.Max(ownA, ownB);
        var placeholders = Enumerable.Range(0, own + Math.Max(a.TypeParameters.Count - ownA, b.TypeParameters.Count - ownB))
            .Select(i => (KurzType)new TypeParameterType(new TypeParameterSymbol("#" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), 0)))
            .ToList();
        var (mapA, mapB) = (Placed(a, ownA), Placed(b, ownB));
        return taken.Zip(other).All(pair => Types.Same(Types.Substitute(pair.First.Type, mapA), Types.Substitute(pair.Second.Type, mapB)));

        Dictionary<TypeParameterSymbol, KurzType> Placed(FunctionSymbol f, int count) =>
            f.TypeParameters.Select((p, i) => (p, i)).ToDictionary(x => x.p, x => placeholders[x.i < count ? x.i : own + x.i - count]);
    }

    /// <summary>T35: the default of each type parameter that holds a constant, a value of the constant's type, a constant as F12 has a parameter's default.</summary>
    private void CheckTypeDefaults(FunctionSymbol f)
    {
        foreach (var (p, parameter) in f.Declaration!.TypeParameters.Zip(f.TypeParameters))
        {
            if (p.Default is not null && parameter.Constant is { } of && !Types.IsError(of))
            {
                Unread(f, () => parameter.Default = CheckDefault(p.Default, of, p.Line) is { } value ? new ConstantArgument(of, value) : null);
            }
        }
    }

    /// <summary>F12, D11: a default value is a constant expression that fits its parameter, checked with no variable in sight.</summary>
    private void CheckDefaults()
    {
        foreach (var f in functions.Values.SelectMany(list => list).Concat(duplicates).Concat(refused).Concat(unreadOverloads))
        {
            frame = new Frame { IsTopLevel = true, ReturnType = Types.Void, Line = f.Line, TypeParameters = f.TypeParameters };
            foreach (var (p, symbol) in f.Declaration!.Parameters.Zip(f.Parameters))
            {
                if (p.Default is not null)
                {
                    Unread(f, () => CheckDefault(p.Default, symbol.Type, p.Line));
                }
            }

            CheckTypeDefaults(f);
        }

        foreach (var f in GenericMethods())
        {
            frame = new Frame { IsTopLevel = true, ReturnType = Types.Void, Line = f.Line, TypeParameters = f.TypeParameters };
            CheckTypeDefaults(f); // those of its parameters are checked with its class
        }

        foreach (var d in dataDeclared.Concat(refusedTypes))
        {
            frame = new Frame { IsTopLevel = true, ReturnType = Types.Void, Line = d.Line, TypeParameters = d.TypeParameters };
            var written = d.Declaration.PrimaryConstructor ?? [];
            var given = d.ConstructorFields;
            var own = given.Skip(given.Count - written.Count); // the type's own fields follow the base's, one per written parameter (D7), and those of its body follow them (D16)
            foreach (var (p, field) in written.Zip(own))
            {
                if (p.Default is not null)
                {
                    CheckDefault(p.Default, field.Type, p.Line);
                }

                foreach (var a in field.Attributes)
                {
                    CheckAttributeValue(a); // D25
                }
            }
        }

        foreach (var u in unionDeclared)
        {
            frame = new Frame { IsTopLevel = true, ReturnType = Types.Void, Line = u.Line };
            foreach (var a in u.CaseAttributes.SelectMany(marks => marks))
            {
                CheckAttributeValue(a); // D25
            }

            CheckDataIds(u.Name, "case", u.Declaration, u.Refused ? [] : u.Cases.Zip(u.CaseAttributes, (c, marks) => (c.Text, marks)));
        }

        foreach (var (names, marks, declaration) in Enumerations())
        {
            frame = new Frame { IsTopLevel = true, ReturnType = Types.Void, Line = declaration.Line };
            foreach (var a in marks.SelectMany(of => of))
            {
                CheckAttributeValue(a); // D25
            }

            CheckDataIds(declaration.Name, "value", declaration, names.Zip(marks));
        }

        foreach (var d in dataDeclared.Concat(refusedTypes))
        {
            CheckDataIds(d.Name, "field", d.Declaration, d.Fields.Select(f => (f.Name, f.Attributes))); // D26: once the values of a base's attributes are checked too
        }

        foreach (var f in cDeclared)
        {
            frame = new Frame { IsTopLevel = true, ReturnType = Types.Void, Line = f.Line };
            foreach (var (p, symbol) in f.CDeclaration!.Parameters.Zip(f.Parameters))
            {
                if (p.Default is not null)
                {
                    Unread(f, () => CheckDefault(p.Default, symbol.Type, p.Line)); // R16 with F12, D11
                }
            }
        }
    }

    /// <summary>F12, D11: a default, which is a constant of the parameter's type; its value where it is one, null where it was reported or is a <c>data</c> value of constants, which no type parameter holds (T35).</summary>
    private Constant? CheckDefault(Expression value, KurzType type, int parameterLine)
    {
        var reading = readingConstant;
        readingConstant = true; // a read of state or of raw memory is no constant, and `default-not-constant` is its one error (R13, E1)
        var t = CheckExpression(value, type);
        readingConstant = reading;
        if (t.IsError || Types.IsError(type))
        {
            return null;
        }

        if (t.Constant is null && !IsConstantData(value))
        {
            Report(ErrorIds.DefaultNotConstant, parameterLine, "a default value is a constant expression: a literal, a data value without fields or of constant arguments, or literals that T6 folds (F12)");
            return null;
        }

        if (!Types.Assignable(t.Type, type))
        {
            ReportMismatch(t.Type, type, value.Line, $"the default is {Types.A(t.Type)} where {Types.A(type)} is required");
            return null;
        }

        return t.Constant;
    }

    /// <summary> F12: a <c>data</c> value made by its name whose every argument is a constant expression, a literal or a <c>data</c>
    /// value of constants among them, <c>HttpRate(240, 5s)</c>; a field it leaves out takes its own default (D11), which
    /// <c>CheckDefaults</c> holds to a constant where the field is declared, so that this walk reads no field's default: <c>data
    /// H(List&lt;int&gt; Xs = [1])</c> is <c>default-not-constant</c> at the field, and <c>H()</c> is a constant. The emitter makes it
    /// as it makes any construction, from those constants, at each call that leaves the argument out.
    /// </summary>
    private bool IsConstantData(Expression value) => IsConstantData(value, model);

    private static bool IsConstantData(Expression value, SemanticModel read) =>
        value is CallExpression c
        && read.TryCallOf(c) is { Kind: CallKind.DataNew }
        && c.Arguments.All(a => read.TypeOf(a.Value).Constant is not null || IsConstantData(a.Value, read));

    private void CheckFunctionBody(FunctionSymbol f)
    {
        var d = f.Declaration!;
        if ((d.Modifiers & Modifiers.Naked) != 0)
        {
            if (d.Contracts is [var first, ..])
            {
                NotSupported(first.Line, "a contract on a `naked` function, whose body is the function's every instruction (I4, R12)");
            }

            CheckNakedBody(f); // R12
            return;
        }

        var copy = copies.GetValueOrDefault(f);
        frame = new Frame { ReturnType = f.ReturnType, ResultText = copy?.Original.ReturnType, Line = d.Line, TypeParameters = f.TypeParameters, Reserved = ReservedIn(d), Copy = copy, Inside = d.Inner, Class = ClassAround(d.Inner), Impl = ImplAround(d.Inner), Static = d.Inner is not null };
        if (ReadsRunValues(f))
        {
            SeeRunValues(); // Y15
        }

        foreach (var (p, node) in f.Parameters.Zip(d.Parameters))
        {
            DeclareParameter(p.Name, p.Type, p.Mut, p.Line, node, p.Move);
        }

        ViewParameters(f);
        CheckContracts(f, d); // I1 to I3
        var returnType = f.ReturnType;
        if (d.ExpressionBody is not null)
        {
            CheckExpressionBody(d.ExpressionBody, returnType, d.Line);
        }
        else if (d.BlockBody is not null)
        {
            var flow = CheckBlock(d.BlockBody);
            if (flow == Flow.Completes && !SuccessIsVoid(returnType) && !Types.IsError(returnType))
            {
                Report(ErrorIds.MissingReturn, d.Line, $"the end of `{d.Name}` can be reached without a `return` (F3)");
            }
        }
        else
        {
            Report(ErrorIds.Syntax, d.Line, "a function outside a type body has a body (F2, F3)");
        }

        ReportUnused(frame.Scope);
    }

    /// <summary>The <c>=> expression</c> of a function or a lambda against its result type.</summary>
    private void CheckExpressionBody(Expression body, KurzType returnType, int line)
    {
        if (SuccessIsVoid(returnType))
        {
            // F2 writes the body as `=> expression` and F4 gives a `void` function no value: a value standing there is text no rule
            // gives a meaning, E4's `syntax` (the reading in compiler/README.md); a call or a postfix `else` is what such a body is
            var t = CheckExpression(body, returnType is UnionType ? returnType : null, keepCases: Types.KeepsCases(returnType), asBody: true);
            if (!Types.IsVoid(t.Type) && !t.IsError && !Types.Assignable(t.Type, returnType))
            {
                if (Unwrap(body) is not CallExpression and not ElseExpression)
                {
                    Report(ErrorIds.Syntax, line, "the expression body is a call or a call with `else` where the result is `void` or has `void` as its first case (E4, F2, F4)");
                }
                else if (returnType is UnionType)
                {
                    // F2: under a result whose first case is `void` the body gives the value of its call, as a lambda's does (F11), and a `void`
                    // function alone drops it (F5)
                    ReportMismatch(t.Type, returnType, body.Line, $"the body is {Types.A(t.Type)} where the result is {Types.A(returnType)}", "F2");
                }
            }

            return;
        }

        GiveText(body, frame.ResultText); // T19, T33 (issue K1095)
        var typed = CheckExpression(body, returnType, keepCases: Types.KeepsCases(returnType));
        if (typed.IsError || Types.IsError(returnType))
        {
            return;
        }

        if (Types.IsVoid(typed.Type))
        {
            Report(ErrorIds.Syntax, line, "a call with a `void` success used as a value (O10)");
        }
        else if (!Types.Assignable(typed.Type, returnType))
        {
            // E1: at the value's line, as for every value that does not fit
            if (CurrentClass() is { } of && of.StaticFields.Any(f => f.First is { } first && ReferenceEquals(first.Declaration?.ExpressionBody, body)))
            {
                ReportMismatch(typed.Type, returnType, body.Line, $"{Types.A(typed.Type)} where {Types.A(returnType)} is required"); // K18: the initial value of a `static` field
            }
            else
            {
                ReportMismatch(typed.Type, returnType, body.Line, $"the body is {Types.A(typed.Type)} where the result is {Types.A(returnType)}", "F2");
            }
        }
    }

    /// <summary>Records the type of an expression the checker read without <see cref="CheckExpression"/>, and of each expression inside the parentheses around it.</summary>
    private void RecordThrough(Expression e, Typed typed)
    {
        model.RecordType(e, typed);
        while (e is ParenthesizedExpression p)
        {
            e = p.Inner;
            model.RecordType(e, typed);
        }
    }

    /// <summary>The expression inside every pair of parentheses around it.</summary>
    private static Expression Unwrap(Expression e)
    {
        while (e is ParenthesizedExpression p)
        {
            e = p.Inner;
        }

        return e;
    }

    /// <summary>F16: what only a parameter may do inside a top-level function, in the error of any other declaration.</summary>
    private const string NotDeclaredHere = "inside a top-level function only a parameter may take its name";

    /// <summary>F16, Y15: the same behind what the name is; no parameter takes the name of a value for the run, which a function reads.</summary>
    private string NotDeclared(string name) => runNames.ContainsKey(name) ? ", whose name a top-level function cannot declare" : $": {NotDeclaredHere}";

    /// <summary>M12: whether the value is that of <c>target += right</c>.</summary>
    private static bool IsCompound(Expression value) => value is BinaryExpression { Compound: true };

    private VariableSymbol DeclareParameter(string name, KurzType type, bool mut, int line, Parameter node, bool move = false)
    {
        if (frame.Reserved is not null && frame.Reserved.Contains(name) && (node.Type is null || frame.IsLambda || runNames.ContainsKey(name) || IsAround(name)))
        {
            // F16: a parameter with a written type may have the name, since the function reads no top-level variable (issue K1400); a lambda's may not
            Report(ErrorIds.Redeclared, line, ReservedName(name));
        }
        else if (declaredNames.TryGetValue(name, out var declaredName) && !IsMemberName(name) && !Making(name))
        {
            Report(ErrorIds.Redeclared, line, DeclaredNameTaken(declaredName)); // J17, F16
        }
        else if (caches.TryGetValue(name, out var cache) && !IsMemberName(name))
        {
            Report(ErrorIds.Redeclared, line, CacheTaken(cache)); // J16, F16
        }
        else if (IsTypeParameterName(name))
        {
            Report(ErrorIds.Redeclared, line, TypeParameterClash(name));
            type = Types.Error; // T33, E1: the refused parameter stands with no type, and its name reads it in a copy, so that `T.Make`, `T.Fields` and `T.Kind` report nothing more
        }
        else if (MetByDeclaration(name) is not null || IsDeclaredName(name))
        {
            Report(ErrorIds.Redeclared, line, VisibleAlready(name)); // a function's, a type's or `print`'s name, as for a local
        }

        var symbol = new VariableSymbol(name, type, mut, VariableKind.Parameter, line) { Move = move };
        frame.Scope.Variables[name] = symbol;
        model.RecordDeclaration(node, symbol);
        if (move)
        {
            BindRegion(symbol, null, node); // section 6: a parameter written `move` starts a region of its own, the function's to send
        }

        return symbol;
    }

    // ---- scopes ----------------------------------------------------------------------------------

    /// <summary>The variable a name means here, and whether it belongs to a function around the lambda being checked (F11, F15), which the lambdas between capture unless <paramref name="capture"/> is false.</summary>
    private (VariableSymbol? Variable, bool Captured) Lookup(string name, bool capture = true)
    {
        var f = frame;
        var scope = f.Scope;
        var captured = false;
        while (true)
        {
            for (var s = scope; s is not null; s = s.Parent)
            {
                if (s.Variables.TryGetValue(name, out var v))
                {
                    for (var g = frame; capture && captured && g != f; g = g.Outer!)
                    {
                        g.Captures.Add(v); // every lambda between the use and the function that declares the variable captures it
                    }

                    return (v, captured);
                }
            }

            if (!f.IsLambda || f.Outer is null)
            {
                // R13: state outside a function, which every function reaches; inside its class a member of the name hides it (K7, K18),
                // as a method hides a top-level function of its name there (section 4)
                return !IsMemberName(name) && statics.TryGetValue(name, out var state) ? (state, false) : (null, false);
            }

            captured = true;
            scope = f.CapturedScope;
            f = f.Outer;
        }
    }

    /// <summary> V9 with T19: a type parameter of the function around the code, in its body and in a copy of it, one that holds a
    /// constant among them (T35), whose name no variable, parameter, loop's variable, binding of a <c>match</c> arm or lambda's
    /// parameter takes, as C# refuses a method's parameter, local and <c>foreach</c> variable so named (CS0412), and a lambda's
    /// parameter as C# did up to its language version 7.3 (section 4, for a constant).
    /// </summary>
    private bool IsTypeParameterName(string name) => TypeParameter(name) is not null || Binding(name) is not null;

    private static string TypeParameterClash(string name) => $"`{name}` is a type parameter of the function around it (V9)";

    /// <summary>V9's reading: a function's and a type's name is visible in the whole file (F6), and so are the built-in names.</summary>
    private bool IsDeclaredName(string name) =>
        functions.ContainsKey(name) || dataTypes.ContainsKey(name) || classes.ContainsKey(name) || interfaces.ContainsKey(name) || enums.ContainsKey(name) || flagsTypes.ContainsKey(name) || unions.ContainsKey(name) || cFunctions.ContainsKey(name) || stateNames.Contains(name) || IsUnreadName(name) || IsBuiltInName(name) || IsProcessName(name)
        || (declaredNames.ContainsKey(name) && !Making(name)) // J17: a name a use at the top level declares, which every function reads, but in the code that makes it
        || IsMemberName(name); // K7: inside a method, its class's fields and methods are visible, and no declaration hides them (V9)

    /// <summary> The names the reference gives: <c>print</c> (A1) and <c>eprint</c> (A17), the built-in types (T2, L19), <c>List</c>, <c>Map</c> and <c>Bytes</c> (M9), <c>TextBuilder</c> (X15), the types of files and sockets and their
    /// functions (S2, S8, S9), <c>Path</c> (S35), <c>Environment</c> (S13, S14), <c>Stdin</c> (S22), <c>Stdout</c> and <c>Stderr</c> (S42), the hashes' (H1 to H4), <c>X86</c>, <c>Arm</c>, <c>Vector64</c>, <c>Vector128</c> and
    /// <c>Vector256</c>, which a file's own declaration cannot take, as it cannot take <c>Environment</c> (R18), <c>Hint</c> (F18), <c>SameBuild</c> (H13), <c>Log</c> (P1), and the atomic types and <c>Fence</c> (R19).
    /// </summary>
    private static bool IsBuiltInName(string name) =>
        BuiltInNames.Contains(name) || Types.ByName.ContainsKey(name) || IsHashName(name) || IsAtomicBuiltIn(name);

    private static readonly string[] BuiltInNames = ["print", "eprint", "List", "Map", "Bytes", "TextBuilder", "File", "Directory", "Path", "TcpListener", "TcpStream", "TcpReader", "TcpWriter", "Environment", "Stdin", "Stdout", "Stderr", "Log", "X86", "Arm", "Vector64", "Vector128", "Vector256", "Hint", "SameBuild"];

    /// <summary>
    /// V9, W1: the names every file sees before it declares anything, which a file's own function or type cannot take: the built-in names
    /// (<see cref="IsBuiltInName"/>), the processes' (<see cref="IsProcessName"/>), the types of <see cref="BuiltInTypes"/> and the types of
    /// the prelude; <c>kurz runtime-ir</c> writes them for the compiler written in Kurz, which reads no checker of its own for them.
    /// </summary>
    public static IEnumerable<string> NamesEveryFileSees =>
        [.. BuiltInNames, .. Types.ByName.Keys, .. HashNames, .. AtomicBuiltIns, .. ProcessNames, .. BuiltInTypeRules.Keys, .. Prelude, .. NumberedForm.Names];

    /// <summary>
    /// V9: the text of a type's or a function's declaration whose name is declared already; where a type every file sees has the name,
    /// a type of the prelude among them (W1), it names that type and the rule that declares it, since no line of the file does.
    /// </summary>
    private string Redeclared(string name) => preludeSeen.Contains(name) || NumberedForm.Names.Contains(name)
        ? PreludeClash(name)
        : BuiltInTypeRules.TryGetValue(name, out var rule)
        ? $"`{name}` is {(enums.ContainsKey(name) ? "an enum" : flagsTypes.ContainsKey(name) ? "a flags type" : "a data type")} every file sees, declared before the file's own types ({rule}, V9)"
        : NamesEveryFileSees.Contains(name) ? EveryFileSees(name) : $"the name `{name}` is declared already (V9)";

    /// <summary>V9: the text of a name in a scope that names something there already, a name every file sees said to be one, as <see cref="Redeclared"/> does.</summary>
    private static string VisibleAlready(string name) => NamesEveryFileSees.Contains(name) ? EveryFileSees(name) : $"`{name}` is visible already (V9)";

    /// <summary>V9, W1: what no line of the file declares, so that a person who looks for the declaration finds none.</summary>
    private static string EveryFileSees(string name) => $"`{name}` is a name every file sees (V9, W1)";

    /// <summary>V9, D7: the text of a field declared again, of one that a base of the type declares too, whose declaration stands in another type.</summary>
    private static string FieldTwice(string name, string type, bool inherited) =>
        $"the field `{name}` is declared already{(inherited ? $", in a base of `{type}` (V9, D7)" : " (V9)")}";

    /// <summary>The rule that declares each type of <see cref="BuiltInTypes"/>, which a file's own declaration of its name cites.</summary>
    private static readonly Dictionary<string, string> BuiltInTypeRules = new() { ["MidpointRounding"] = "T44", ["KeyKind"] = "S41", ["KeyPress"] = "S41", ["InvalidUtf8"] = "T15", ["Invalid"] = "D18", ["OtherBuild"] = "H13", ["IoKind"] = "S1", ["IoError"] = "S1", ["EnvKind"] = "S14", ["EnvError"] = "S14", ["Entry"] = "C6", ["Secret"] = "H8", ["ParseKind"] = "X7", ["ParseError"] = "X7", ["HexKind"] = "H7", ["HexError"] = "H7", ["TypeKind"] = "T33", ["Stdio"] = "S17", ["ExitStatus"] = "S18", ["ProcessOutput"] = "S18", ["ExitError"] = "S18", ["MemoryOrder"] = "R19", ["NotExchanged"] = "R19", ["DecimalBits"] = "T41", ["Signal"] = "S37", ["FileKind"] = "S38", ["UnixFileMode"] = "S39" };

    /// <summary> The types every file sees without declaring them: <c>InvalidUtf8</c>, the case of <c>string.FromUtf8</c> that is not a string (T15), <c>Invalid</c>, the case of
    /// an enum's <c>From</c> that is no value of it (D18), and <c>IoError</c> with its <c>IoKind</c>, the case of a call on a file or a socket that failed, whose kinds are Rust's
    /// for the error numbers of Linux, beside them <c>WriteZero</c> and <c>InvalidData</c>, which no number gives, and <c>Other</c> for a number none of them has, the number 0
    /// where the error is not the system's (S1; section 12), <c>EnvError</c> with its <c>EnvKind</c>, the case of a read of a variable of the environment that gave no string, in
    /// the form of <c>IoError</c> (S14; section 12), and <c>Entry</c>, the entry of a loop over a map, a value as C#'s <c>KeyValuePair</c> is one (C6; section 4), which a program
    /// makes by its name and copies by <c>with</c> as every data type (section 4), and <c>ParseError</c> with its <c>ParseKind</c>, the case of a number type's <c>Parse</c> that
    /// is no number (X7), and <c>HexError</c> with its <c>HexKind</c>, the case of <c>Hex.Decode</c> that gives no bytes (H7; section 12), and <c>TypeKind</c>, the kind of a type
    /// that generic code reads (T33; section 4, assumed), a value for each built-in type named as the type and one for each other kind, and <c>MemoryOrder</c>, Rust's five orders
    /// of an atomic operation, named as C++'s <c>std::memory_order</c>, with <c>NotExchanged</c>, the case of a compare-exchange that stored nothing, which carries the value the
    /// word held (R19; section 6, the case and its name assumed there; the order's name), <c>DecimalBits</c>, the bits of a <c>decimal</c>, four <c>uint</c> in the order of C#'s
    /// <c>decimal.GetBits</c> (T41; section 4, the type's name and its parts' names assumed), <c>OtherBuild</c>, the case of a read of bytes another build of the program wrote
    /// (H13; section 12, assumed), <c>Signal</c>, what <c>Environment.NextSignal</c> gives, with Linux's numbers (S37; section 12), <c>FileKind</c>, what <c>File.Kind</c> says a
    /// path names (S38), and <c>UnixFileMode</c>, the permissions of a file with the twelve names and numbers of C#'s type of that name (S39; section 12), <c>KeyPress</c> with
    /// its <c>KeyKind</c>, the key that <c>Stdin.ReadKey</c> gives, whose character stands beside the first kind alone, the kinds in the order of the runtime's numbers (S41;
    /// section 12), <c>MidpointRounding</c>, how <c>double.Round</c> and its siblings round, with C#'s names and numbers (T44; section 4, issue K1399), and <c>Secret</c>, whose
    /// one field no program names (H8; <see cref="SecretField"/>).
    /// </summary>
    private static readonly ProgramSyntax BuiltInTypes = BuiltIn(
        SourceText.FromString(
            "<built-in>",
            """
            data InvalidUtf8(int At)
            data Invalid
            data OtherBuild
            enum IoKind {
                NotFound, PermissionDenied, AlreadyExists, NotADirectory, IsADirectory, DirectoryNotEmpty, ReadOnlyFilesystem,
                FilesystemLoop, StaleNetworkFileHandle, InvalidInput, InvalidFilename, ArgumentListTooLong, StorageFull, FilesystemQuotaExceeded,
                FileTooLarge, NotSeekable, TooManyLinks, CrossesDevices, ResourceBusy, ExecutableFileBusy, Deadlock, Interrupted, WouldBlock,
                OutOfMemory, Unsupported, TimedOut, BrokenPipe, AddressInUse, AddressNotAvailable, NetworkDown, NetworkUnreachable,
                HostUnreachable, ConnectionRefused, ConnectionReset, ConnectionAborted, NotConnected, WriteZero, InvalidData, TooManyWatches, Other
            }
            data IoError(IoKind Kind, int Code, string Path)
            enum EnvKind { NotPresent, NotUnicode }
            data EnvError(EnvKind Kind, string Name)
            data Entry<K, V>(K Key, V Value)
            enum ParseKind { Empty, InvalidDigit, TooLarge, TooSmall }
            data ParseError(ParseKind Kind)
            enum HexKind { OddLength, InvalidDigit }
            data HexError(HexKind Kind, int At)
            enum Stdio { Inherit, Piped, Null }
            data ExitStatus(int Code, int? Signal, bool Success)
            data ProcessOutput(ExitStatus Status, Bytes Stdout, Bytes Stderr)
            data ExitError(string Program, ProcessOutput Output)
            enum TypeKind {
                SByte, Byte, Short, UShort, Int, UInt, Long, ULong, Float, Double, Decimal, Bool, String, Char, Duration, Timestamp,
                LongDuration, LongTimestamp, Instant, List, Map, Nullable, Data, Enum, Union, Class, Interface, Function, Pointer
            }
            enum MemoryOrder { Relaxed, Release, Acquire, AcqRel, SeqCst }
            data NotExchanged<T>(T Value)
            data DecimalBits(uint Low, uint Middle, uint High, uint Flags)
            enum Signal { HangUp = 1, Interrupt = 2, Quit = 3, Terminate = 15 }
            enum FileKind { File, Directory, Link, Other }
            flags UnixFileMode {
                OtherExecute = 1, OtherWrite = 2, OtherRead = 4, GroupExecute = 8, GroupWrite = 16, GroupRead = 32,
                UserExecute = 64, UserWrite = 128, UserRead = 256, StickyBit = 512, SetGroup = 1024, SetUser = 2048
            }
            enum KeyKind {
                Character, Enter, Escape, Tab, Backspace, Delete, Insert, Home, End, PageUp, PageDown, Up, Down, Left, Right,
                F1, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12, Other
            }
            data KeyPress(KeyKind Kind, char? Char)
            enum MidpointRounding { ToEven, AwayFromZero, ToZero, ToNegativeInfinity, ToPositiveInfinity }
            data Secret<T>(T Value)
            """));

    /// <summary>V9: the type parameters of <see cref="BuiltInTypes"/>, whose names a type of the program takes as it takes those of <c>std/</c>.</summary>
    private static readonly HashSet<TypeParameter> BuiltInParameters =
        new(BuiltInTypes.Statements.OfType<TypeDeclaration>().SelectMany(t => t.TypeParameters), ReferenceEqualityComparer.Instance);

    /// <summary>The tree of the built-in types, which reads clean and holds type declarations alone, or the compiler's defect.</summary>
    private static ProgramSyntax BuiltIn(SourceText text)
    {
        var diagnostics = new DiagnosticBag();
        var tree = Parser.Parse(text, diagnostics);
        return diagnostics.Items.Count == 0 && tree.Statements.All(s => s is TypeDeclaration)
            ? tree with { Statements = [.. tree.Statements.Select(s => s is TypeDeclaration { Name: "Secret", PrimaryConstructor: [var held] } t ? t with { PrimaryConstructor = [held with { Name = SecretField }] } : s)] } // H8
            : throw new InvalidOperationException("the text of the built-in types does not read as type declarations");
    }

    private void PushScope() => frame.Scope = new Scope { Parent = frame.Scope };

    private void PopScope()
    {
        ReportUnused(frame.Scope);
        if (frame.Scope.Variables.Count > 0)
        {
            frame.Known = Unweak(frame.Known); // N9: the end of a block that declares a variable lets go of counts, which can free a `weak` target
            EndRegions(frame.Scope);
        }

        frame.Scope = frame.Scope.Parent!;
    }

    /// <summary> V5: a variable never read, at its declaration; a parameter, a loop variable and a binding are exempt (V13), and so is the
    /// variable an expression slot of a keyword's use is bound to (J5), whatever groups the use leaves out (record section 9).
    /// </summary>
    private void ReportUnused(Scope scope)
    {
        foreach (var v in scope.Variables.Values.Where(v => v.Kind == VariableKind.Local && !v.Read && !v.Slot && !Types.IsError(v.Type) && !(readByUse?.Contains(v.Name) ?? false) && !Making(v.Name)).OrderBy(v => v.Line))
        {
            if (release || library || !taken.Contains(v.Name) || leftOut.Contains(v.Name))
            {
                // J7: a variable of a template has its one warning at the declaration of the keyword, and the one of a name slot, which a use may read, at each use that leaves it out
                ReportUnread(v.Line, $"`{v.Name}` is never read (V5)", leftOut.Contains(v.Name) ? v.Name : v.Declared!);
            }
        }
    }

    /// <summary>V5: the error of a release build, and of code of <c>std/</c> and the runtime in every build, where the default build warns with the same id and text.</summary>
    private void ReportUnread(int line, string message, object declared)
    {
        if (release || library)
        {
            Report(ErrorIds.UnusedVariable, line, message);
            return;
        }

        var lint = Diagnostic.Warning(LintIds.UnusedVariable, line, message);
        unread[lint] = declared;
        Add(lint);
    }

    /// <summary>The warnings <see cref="ReportUnread"/> gave, each with what declares its variable: of a text the checker reads more than once, a block
    /// that a template holds twice among it (J4), one warning stands.</summary>
    private readonly Dictionary<Diagnostic, object> unread = new(ReferenceEqualityComparer.Instance);

    private void Declare(string name, KurzType type, bool mut, VariableKind kind, int line, object node)
    {
        var symbol = new VariableSymbol(name, type, mut, kind, line)
        {
            Slot = node is VariableDeclaration { Slot: true },
            Declared = node switch { VariableDeclaration { Value: { } value } => value.Origin, AssignOrDeclare a => a.Value.Origin, _ => node },
        };
        frame.Scope.Variables[name] = symbol;
        declared.Add(symbol);
        model.RecordDeclaration(node, symbol);
        symbol.Read = activePasses.Exists(p => p.Excluded.Contains(name)) // T33: read in code its pass excludes
            || readInside.Contains(name); // F16: a function declared inside a block that reads it has the one error
    }

    /// <summary>Declares the variable, or, where the name is <c>redeclared</c>, binds it in this scope to the error type, so that its uses carry no further error and change no variable outside (E1).</summary>
    private void DeclareChecked(string name, KurzType type, bool mut, VariableKind kind, int line, object node)
    {
        if (!Redeclares(name, line))
        {
            Declare(name, type, mut, kind, line, node);
        }
        else
        {
            DeclareUnreadable(name, kind, line, node);
        }
    }

    private void DeclareUnreadable(string name, VariableKind kind, int line, object node)
    {
        Declare(name, Types.Error, true, kind, line, node);
        frame.Scope.Variables[name].Read = true;
    }

    /// <summary>V9, F16: whether declaring <paramref name="name"/> here is <c>redeclared</c>, reported at <paramref name="line"/>.</summary>
    private bool Redeclares(string name, int line)
    {
        if (frame.Reserved is not null && frame.Reserved.Contains(name))
        {
            Report(ErrorIds.Redeclared, line, ReservedName(name));
            return true;
        }

        if (declaredNames.TryGetValue(name, out var declaredName) && !IsMemberName(name) && !Making(name))
        {
            Report(ErrorIds.Redeclared, line, DeclaredNameTaken(declaredName)); // J17, F16
            return true;
        }

        if (caches.TryGetValue(name, out var cache) && !IsMemberName(name))
        {
            Report(ErrorIds.Redeclared, line, CacheTaken(cache)); // J16, F16
            return true;
        }

        if (IsTypeParameterName(name))
        {
            Report(ErrorIds.Redeclared, line, TypeParameterClash(name));
            return true;
        }

        if (MetByDeclaration(name) is not null || IsDeclaredName(name))
        {
            Report(ErrorIds.Redeclared, line, VisibleAlready(name));
            return true;
        }

        if (frame.Loops.Any(l => l.Label == name))
        {
            // C12: a variable declared in a loop whose label has its name shares that name too (assumed: the build's reading,
            // for a variable declared after the label)
            Report(ErrorIds.LabelSharesName, line, LabelOfLoopAround(name));
            return true;
        }

        return false;
    }

    private static string LabelOfLoopAround(string name) =>
        $"`{name}` is the label of a loop around this declaration, so that `break {name} - 1` would read two ways: give the variable a name of its own (C12)";

    // ---- statements ------------------------------------------------------------------------------

    private Flow CheckBlock(Block block) => block.WayOf is { } loop ? CheckWay(block, loop)
        : block.Given ? AroundUse(() => CheckStatements(block)) : CheckStatements(block); // J7

    private Flow CheckStatements(Block block)
    {
        if (block.Loop is { } loop && QueriesTables)
        {
            WriteLoopOverTable(block, loop); // Q10
        }

        PushScope();
        var flow = Flow.Completes;
        var unreached = frame.Unreached;
        var refused = false;
        foreach (var s in block.Statements)
        {
            if (refused)
            {
                CountNamesRead(s);
                continue;
            }

            var before = refusals;
            if ((s is VariableDeclaration { Slot: true } ? AroundUse(() => CheckStatement(s)) : CheckStatement(s)) == Flow.Ends)
            {
                flow = Flow.Ends;
                frame.Unreached = true; // F3, N3: the statements after it are never reached
                refused = refusals > before; // T37: nor checked in a copy, where a `const assert` ends the path
            }
        }

        frame.Unreached = unreached;
        PopScope();
        return flow;
    }

    private Flow CheckStatement(Statement statement)
    {
        RecordGuards(statement); // R18: what the emitter compiles a guarded block for
        var depth = expressionDepth;
        expressionDepth = 0; // a statement in a lambda's block or in an arm has expressions of its own (M7)
        var flow = CheckStatementCore(statement);
        expressionDepth = depth;

        // J11, F3: a statement that runs a use as an expression whose statements end, on every path through it, ends there too, as a
        // block statement that ends does, so that what follows it is never reached
        return flow == Flow.Completes && usesThatEnd.Count > 0 && Runs(statement).Any(EndsAlways) ? Flow.Ends : flow;
    }

    private Flow CheckStatementCore(Statement statement)
    {
        switch (statement)
        {
            case Block { Declares: not null }:
                return Flow.Completes; // J17: read before every body (DeclareNames), and no code of the top level
            case Block { Expands: { } word } b when keywordsByWord.TryGetValue(word, out var keyword):
                return CheckExpansion(b, keyword);
            case Block { Parallel: true } p:
                return CheckParallel(p); // Z1
            case Block { Hides: { } hidden } b:
                return CheckRowsBody(b, hidden); // Q1
            case Block b:
                return CheckBlock(b);
            case VariableDeclaration v:
                CheckVariableDeclaration(v);
                return Flow.Completes;
            case AssignOrDeclare a:
                CheckAssignOrDeclare(a);
                return Flow.Completes;
            case Assignment a:
                var met = diagnostics.Count;
                CheckAssignment(a);
                TypeParentheses(a.Target);
                if (IsCompound(a.Value))
                {
                    diagnostics.OnceFrom(met); // M12: the line names its target once, which was read and written
                }
                return Flow.Completes;
            case ExpressionStatement { Expression: LoopExpression l } e:
                {
                    // C11: a `loop` as a statement drops its value, as a `match` as a statement drops its arms'; it ends only through a
                    // `break` of its own that can be reached, as a `while true` does
                    var (typed, ends) = CheckLoopExpression(l, null, statement: true);
                    RecordThrough(e.Expression, typed);
                    return ends ? Flow.Completes : Flow.Ends;
                }

            case ExpressionStatement { Expression: MatchExpression m } e:
                {
                    // issue K709: a `match` that opens an arm of a postfix `else` and gives the arm no value, its success `void` or no arm of it
                    // giving one (MatchExpression.GivesValue), is a `match` used as a statement, as a build of `main` read it (the parser,
                    // ParseValuedArmBody), and ends where a `match` statement does
                    var result = CheckMatch(m.Subject, m.Arms, isExpression: false, expected: null, m.Line);
                    RecordThrough(e.Expression, new Typed(result.Type));
                    return result.Exhaustive && result.AllArmsEnd ? Flow.Ends : Flow.Completes;
                }

            case ExpressionStatement { Expression: KeywordExpression { Query: true } query } e:
                CheckQueryStatement(e, query);
                return Flow.Completes;
            case ExpressionStatement { Expression: KeywordExpression { Entry: null } k }:
                return CheckStatement(k.Expansion); // J11: a use in an arm of such a `match`, read as the use as a statement is, whose value nothing takes
            case ExpressionStatement e:
                CheckExpressionStatement(e);
                return IsExit(e.Expression) ? Flow.Ends : Flow.Completes; // S23: no path goes on after `Environment.Exit`, as after a `throw`
            case SendStatement s:
                CheckSend(s); // U6
                return Flow.Completes;
            case WithinStatement w:
                if (w.Bound is not null)
                {
                    CheckWithin(w.Bound); // U38, U40
                }
                return CheckBlock(w.Body);
            case FailStatement f:
                CheckFail(f); // U72: it ends the call, as a `throw` ends the actor
                return Flow.Ends;
            case DecisionStatement d:
                // U29: a decision of the block ends its path, as `return` ends a function's; the parser makes one in the block alone
                return frame.Deciding ? Flow.Ends : throw new InvalidOperationException($"the decision `{d.Word}` at {Lined(d.Line)} outside the block of `on crash`: the parser reads it there alone");
            case IfStatement i:
                {
                    // N3: each branch with what the condition shows there; after the `if`, what every branch that completes keeps
                    // F3, N3: a condition whose value is a constant takes one branch alone, as C# reads it; the other is never reached
                    var calls = callsRun;
                    if (i.Query is null)
                    {
                        CheckCondition(i.Condition);
                    }
                    else
                    {
                        CheckQueryCondition(i);
                    }

                    var constant = ConstantCondition(i.Condition);
                    var start = frame.Known;
                    var startMoves = frame.Moves; // U12: each branch with what was moved before it; after the `if`, what any branch that completes moved
                    var unreached = frame.Unreached;
                    var (whenTrue, whenFalse) = ConditionTests(i.Condition, calls);
                    frame.Known = start.Union(whenTrue);
                    frame.Unreached = unreached || constant == false;
                    var then = CheckBlock(i.Then);
                    var afterThen = frame.Known;
                    var movesThen = frame.Moves;
                    frame.Known = start.Union(whenFalse);
                    frame.Moves = startMoves;
                    frame.Unreached = unreached || constant == true;
                    var other = i.Else is null ? Flow.Completes : CheckStatement(i.Else);
                    frame.Unreached = unreached;
                    var reaching = new List<ImmutableHashSet<NullPath>>();
                    var movesReaching = new List<MoveState>();
                    if (then == Flow.Completes && constant != false)
                    {
                        reaching.Add(afterThen);
                        movesReaching.Add(movesThen);
                    }

                    if (other == Flow.Completes && constant != true)
                    {
                        reaching.Add(frame.Known);
                        movesReaching.Add(frame.Moves);
                    }

                    frame.Known = Join(reaching, start);
                    frame.Moves = MoveState.Join(movesReaching, startMoves);
                    return constant switch
                    {
                        true => then,
                        false => other,
                        null => then == Flow.Ends && i.Else is not null && other == Flow.Ends ? Flow.Ends : Flow.Completes,
                    };
                }

            case WhileStatement w:
                CheckLabel(w.Label, w.Line); // C12
                return CheckLoop(w.Condition, w.Body, label: w.Label) ? Flow.Completes : Flow.Ends;
            case ForInStatement f:
                CheckForIn(f);
                return Flow.Completes;
            case MatchStatement m:
                {
                    var result = CheckMatch(m.Subject, m.Arms, isExpression: false, expected: null, m.Line);
                    return result.Exhaustive && result.AllArmsEnd ? Flow.Ends : Flow.Completes;
                }

            case BreakStatement b:
                if (frame.LoopDepth == 0)
                {
                    Report(ErrorIds.BreakOutsideLoop, b.Line, "`break` with no loop around it (C7)");
                }
                else if (b.Label is null && frame.LoopDepth == frame.ConditionLoops)
                {
                    Report(ErrorIds.BreakOutsideLoop, b.Line, "`break` with no label in a `while`'s condition, which each round reads: a label names the loop it leaves (C7, C12, O5)");
                }
                else if (Jumped(b, b.Label, "break") is { } left)
                {
                    CheckBreakValue(b, left); // C11
                    if (!frame.Unreached)
                    {
                        left.Breaks.Add(frame.Known); // N3: what holds after the loop; F3: a `break` that is reached lets the loop end
                        left.BreakMoves.Add(frame.Moves);
                    }
                }

                return Flow.Ends;
            case ContinueStatement c:
                if (frame.LoopDepth == 0)
                {
                    Report(ErrorIds.BreakOutsideLoop, c.Line, "`continue` with no loop around it (C7)");
                }
                else if (c.Label is null && frame.LoopDepth == frame.ConditionLoops)
                {
                    Report(ErrorIds.BreakOutsideLoop, c.Line, "`continue` with no label in a `while`'s condition, which each round reads: a label names the loop it leaves (C7, C12, O5)");
                }
                else if (Jumped(c, c.Label, "continue") is { } next && !frame.Unreached)
                {
                    next.Continues.Add(frame.Known); // N3: what holds at the loop's head, from a `continue` that is reached
                    next.ContinueMoves.Add(frame.Moves);
                }

                return Flow.Ends;
            case ReturnStatement r:
                CheckReturn(r);
                return Flow.Ends;
            case ThrowStatement t:
                // O6, O7: a throw is an exception, which ends the actor and is no case of the function's result, so nothing is
                // listed for it (O3 lists the cases a call returns) and the top level may throw (O9 is about cases)
                if (t.Value is not null)
                {
                    var thrown = CheckExpression(t.Value, null);
                    if (Types.IsVoid(thrown.Type))
                    {
                        Report(ErrorIds.Syntax, t.Line, "a call with a `void` success used as a value (O10)");
                    }
                    else
                    {
                        CheckThrownText(thrown.Type, t.Line);
                    }
                }
                else if (!inElseArm)
                {
                    Report(ErrorIds.ThrowNeedsValue, t.Line, "a bare `throw` stands only in the last statement of an arm of `else`, or inside it (O7)");
                }
                else if (elseArmVoid)
                {
                    // O7: a bare `throw` throws the case its arm took, and a `void` case holds no value (issue K641,
                    // assumed)
                    Report(ErrorIds.ThrowNeedsValue, t.Line, "a bare `throw` throws the case its arm took, and a `void` case holds none (O7)");
                }
                else if (elseArmTakesVoid)
                {
                    // O7: the arm `else` takes the `void` case no arm before it handled, as the arm of a `void` case does, and a bare `throw`
                    // there has no value either (issue K650, assumed)
                    Report(ErrorIds.ThrowNeedsValue, t.Line, "a bare `throw` throws the case its arm took, and `else` here takes the `void` case, which holds none (O7)");
                }
                else if (elseArmName is { } name)
                {
                    // O7, U12: a bare `throw` throws the case its arm took, which is a use of the arm's name, so that one a `move` may have
                    // ended is `used-after-move` at the `throw`, as rustc refuses a use after a move (E0382); it reads no expression, so
                    // that no `move` is its own
                    UseOfMoved(null, name, t.Line);
                    CheckThrownText(name.Type, t.Line);
                }
                else
                {
                    CheckBareThrow(t.Line);
                }

                return Flow.Ends;
            case RawBlock r:
                return CheckRawBlock(r);

            case UseStatement u:
                if (!uses.Contains(u))
                {
                    NotSupported(u.Line, "use (F10)");
                }

                return Flow.Completes;
            case ExternBlock e:
                // R16: a block stands at the top level of a file alone, as the parser holds it; its declarations were declared and resolved in the first passes
                if (!allowNative)
                {
                    Report(ErrorIds.NativeNotAllowed, e.Line, NeedsGrant("a block of C functions", "native", "R16"));
                }

                return Flow.Completes;
            case AsmStatement a:
                CheckAsm(a, naked: false);
                return Flow.Completes;
            case ConstAssertStatement c:
                return CheckConstAssert(c) ? Flow.Ends : Flow.Completes; // T37: checked while the program compiles
            case TestDeclaration t:
                CheckTestDeclaration(t); // Y1: declared in the first passes and its body checked with the functions'; the parser holds it to the top level
                return Flow.Completes;
            case RunValueDeclaration:
                return Flow.Completes; // Y15: read before the tests (CheckRunValues); the parser holds it to the top level
            case CacheDeclaration:
                return Flow.Completes; // J16: read in the first passes (CheckCaches); the parser holds it to the top level
            case AssertionStatement a:
                CheckAssertion(a); // Y6
                return Flow.Completes;
            case SnapshotStatement s:
                CheckSnapshot(s); // Y20
                return Flow.Completes;
            case MockStatement m:
                CheckMock(m); // Y9
                return Flow.Completes;
            case AdvanceStatement a:
                CheckAdvance(a); // Y10
                return Flow.Completes;
            case FunctionDeclaration:
                return Flow.Completes; // declared in the first passes, one that stood inside a block among them (F20, InnerFunctions)
            case TypeDeclaration:
                return Flow.Completes; // declared in the first passes; the parser holds it to the top level (F20)
            case FieldDeclaration f:
                // the parser reads a field and a constructor in a type body only (K7, K14), whose members the checker does not read (D16, chapter 7)
                NotSupported(f.Line, "a field of a type body (K7)");
                return Flow.Completes;
            case ConstructorDeclaration c:
                NotSupported(c.Line, "a constructor of a type body (K14)");
                return Flow.Completes;
            default:
                throw new InvalidOperationException(statement.GetType().Name);
        }
    }

    /// <summary>R11: the values, places and blocks of an <c>asm</c>'s operands, read with their diagnostics dropped, so that the variables they use count as used (E1).</summary>
    private void ReadAsmLoosely(AsmStatement a)
    {
        Push(drops: true);
        foreach (var operand in a.Operands)
        {
            foreach (var e in new[] { operand.Value, operand.Output })
            {
                if (e is not null)
                {
                    CheckExpression(e, null);
                }
            }

            if (operand.Body is not null)
            {
                CheckBlock(operand.Body);
            }
        }

        Pop(commit: false);
    }

    private void CheckWithin(Expression bound)
    {
        CheckBound(bound);
        Positive(bound, "the bound of `within`", "U40");
    }

    /// <summary>
    /// U40: the bound of <c>within</c>, a block's or a clause's (U39), is a <c>duration</c>, read as a condition is (C3): a value of another
    /// type there is <c>type-mismatch</c> at its line, a <c>longduration</c> among them, a <c>duration?</c> is <c>nullable-unchecked</c>, and
    /// a call with a <c>void</c> success is <c>syntax</c> (O10) (section 6, assumed: the forms of that section write a duration and name no
    /// other type). Y10: the duration of <c>advance</c> is read so too, <paramref name="of"/> and <paramref name="rule"/> naming it.
    /// </summary>
    private void CheckBound(Expression bound, string of = "the bound of `within`", string rule = "U40")
    {
        var t = CheckExpression(bound, Types.Duration);
        if (Types.IsVoid(t.Type))
        {
            Report(ErrorIds.Syntax, bound.Line, "a call with a `void` success used as a value (O10)");
        }
        else if (!t.IsError && t.Type is not PrimitiveType { Kind: Primitive.Duration } && !Unchecked(t, bound.Line, $"as {of}"))
        {
            Report(ErrorIds.TypeMismatch, bound.Line, $"{of} is a `duration`, not {Types.A(t.Type)} ({rule})");
        }
    }

    /// <summary> U40, U41: a constant bound of <c>within</c> (<see cref="ConstantBound"/>) of 0 ns or less, a block's, a call's clause's or a declaration's, is
    /// <c>bound-not-positive</c> at the line where it starts (<see cref="BoundLine"/>), its text naming the form, <paramref name="of"/>, and the bound as written (section 6;
    /// assumed); a bound that is no <c>duration</c>, or a constant with an error of its own, <c>constant-overflow</c> among them,
    /// has that one error (E1; assumed: a reading of the build). Every other bound is read at run time, and the emitter refuses one of zero or less there
    /// (<c>Emitter.Positive</c>).
    /// </summary>
    private void Positive(Expression bound, string of, string rules)
    {
        if (ConstantBound(model, bound) && ((IntegerConstant)model.TypeOf(bound).Constant!).Value <= 0)
        {
            Report(ErrorIds.BoundNotPositive, BoundLine(bound), $"{of} is {DefaultText(bound)}; a bound is positive ({rules})");
        }
    }

    /// <summary> U40, U41: the line a bound of <c>within</c> of zero or less reports, <c>bound-not-positive</c> here and
    /// <c>invalid-input</c> at run time (<c>Emitter.Positive</c>), for every form of the bound: the line where the bound starts, the
    /// line of its first token, as an error of the whole is read (E1), and not the line of its node, which for a sum continued after an
    /// operator at a line's end (L4) is its last operator's (section 6). The first token of a binary operator, a conditional, a range, a
    /// member, an index, a call, an <c>else</c> and a <c>with</c> is that of the part on its left; every other node starts on its own
    /// line.
    /// </summary>
    internal static int BoundLine(Expression bound) => bound switch
    {
        BinaryExpression b => BoundLine(b.Left),
        ConditionalExpression c => BoundLine(c.Condition), // T40
        RangeExpression { Start: { } start } => BoundLine(start),
        MemberAccess m => BoundLine(m.Target),
        IndexExpression i => BoundLine(i.Target),
        CallExpression c => BoundLine(c.Callee),
        ElseExpression e => BoundLine(e.Call),
        WithExpression w => BoundLine(w.Target),
        _ => bound.Line,
    };

    /// <summary> U40, U41: whether a bound of <c>within</c> is a constant as T25 reads one, a <c>duration</c> the checker knows while it
    /// compiles, a literal or one folded from literals (T6), <c>0s</c>, <c>-1s</c>, <c>(0s)</c> and <c>1s - 1s</c> among them, and no
    /// variable's name, whatever it was given; the checker refuses one of 0 ns or less (<see cref="Positive"/>) and the emitter reads one
    /// with no check (assumed).
    /// </summary>
    internal static bool ConstantBound(SemanticModel model, Expression bound) =>
        model.HasType(bound) && model.TypeOf(bound) is { Type: PrimitiveType { Kind: Primitive.Duration }, Constant: IntegerConstant };

    /// <summary>C3: a condition is a <c>bool</c>.</summary>
    private void CheckCondition(Expression condition)
    {
        var t = CheckExpression(condition, Types.Bool);
        if (Types.IsVoid(t.Type))
        {
            Report(ErrorIds.Syntax, condition.Line, "a call with a `void` success used as a value (O10)");
        }
        else if (!t.IsError && t.Type is not PrimitiveType { Kind: Primitive.Bool } && !Unchecked(t, condition.Line, "as a condition"))
        {
            Report(ErrorIds.TypeMismatch, condition.Line, $"a condition is a `bool`, not {Types.A(t.Type)} (C3)");
        }
    }

    /// <summary> F3, N3: the value of a condition that is a constant, as a default's constant folds (literals under the operators of T18,
    /// T22 and T12), which decides the branch of an <c>if</c> that is reached and whether the body and the end of a <c>while</c> are, as C#
    /// reads a constant condition (section 4); null for any other condition.
    /// </summary>
    private bool? ConstantCondition(Expression condition) =>
        model.HasType(condition) && model.TypeOf(condition).Constant is BoolConstant b ? b.Value : null;

    private void CheckVariableDeclaration(VariableDeclaration v)
    {
        if (IsState(v) && frame.IsTopLevel && frame.Scope.Parent is null)
        {
            return; // R13: state outside a function, declared and checked before any function's body (CheckStates); a `static` without `mut` has no meaning there, as on any variable (below)
        }

        var other = v.Modifiers & ~Modifiers.Mut;
        if (other != Modifiers.None)
        {
            Report(ErrorIds.Syntax, v.Line, $"`{other.ToString().ToLowerInvariant()}` has no meaning on a variable (V2, V4)");
        }

        if (v.Value is null)
        {
            DeclareUnreadable(v.Name, VariableKind.Local, v.Line, v); // a `static mut` without a value, which has no meaning here: its uses carry nothing more (E1)
            return;
        }

        KurzType? declared = null;
        if (v.Type is not null)
        {
            declared = Resolve(v.Type);
            if (Types.IsVoid(declared))
            {
                Report(ErrorIds.Syntax, v.Line, "`void` is no type of a variable (F4)");
                declared = Types.Error;
            }
        }

        if (Redeclares(v.Name, v.Line))
        {
            DeclareUnreadable(v.Name, VariableKind.Local, v.Line, v); // bound before the value is read: the uses of a redeclared name, in the value too, carry no further error (E1)
            CheckExpression(v.Value, declared, keepCases: Types.KeepsCases(declared));
            return;
        }

        if (v is { Filled: true, Value: ListLiteral filled })
        {
            entries.UnionWith(filled.Items.OfType<KeywordExpression>()); // J12: the uses' values, read as the list's items
        }

        GiveText(v.Value, v.Type is not null && declared is not null ? Written(v.Type, declared) : null); // T19, T33 (issue K1095)
        var t = CheckExpression(v.Value, declared, keepCases: Types.KeepsCases(declared));
        if (v is { Filled: true, Value: ListLiteral list })
        {
            CheckEntries(list); // an entry whose own reading has its error reports nothing more (E1)
        }

        var type = declared ?? t.Type;
        if (Types.IsVoid(t.Type))
        {
            Report(ErrorIds.Syntax, v.Line, "a call with a `void` success used as a value (O10)");
            type = Types.Error;
        }
        else if (declared is not null && !Types.Assignable(t.Type, declared))
        {
            ReportMismatch(t.Type, declared, v.Value.Line, $"{Types.A(t.Type)} where {Types.A(declared)} is required");
        }

        Declare(v.Name, type, v.Mut, VariableKind.Local, v.Line, v);
        ViewLocal(v.Name, v.Type, v.Value);
        Assigned(new NullPath(model.DeclarationOf(v), string.Empty), type, t); // N7: a value that is not null, as C# reads a declaration
        BindRegion(model.DeclarationOf(v), v.Value, v); // U12
        PutInto(model.DeclarationOf(v), v.Value, v.Line);
    }

    /// <summary>V8: an assignment where the name is visible, a declaration where it is not; F16 inside a top-level function.</summary>
    private void CheckAssignOrDeclare(AssignOrDeclare a)
    {
        if (a.Query is { } query && CheckQueryLet(a, query))
        {
            return; // Q1: a variable of a query's row
        }
        // Z2: a stand-in of a `parallel` block, of a name a statement written after this one declares, gives way, and the name declares a
        // variable of this scope, the statement's own (assumed, section 6: the build's reading, which Z2 states)
        var (variable, captured) = Lookup(a.Name, capture: false).Variable is { } met && StandsIn(met) ? ((VariableSymbol?)null, false) : Lookup(a.Name);
        if (RedeclaredByUse(a, variable))
        {
            return; // J7, V9: a template's declaration of a name slot whose name names something where the use stands
        }

        if (variable is not null && ReferenceEquals(variable, model.Arguments))
        {
            // S13: an assignment of the program's `args`, a variable without `mut`, is `assign-immutable`, as an assignment of any parameter
            // without `mut` is under V8 (section 12); the reads after it read the program's arguments (E1)
            Report(ErrorIds.AssignImmutable, a.Line, "`args` is the program's arguments, which the top-level code sees, declared without `mut` (S13, V8)");
            CheckExpression(a.Value, null);
            return;
        }

        if (variable is null && ImplicitField(a.Name) is { } implicitField)
        {
            AssignImplicitField(a, implicitField); // K7: the field of `this`
            return;
        }

        if (variable is null && ImplicitPropertyOf(a.Name) is { Owner: { } owner })
        {
            AssignProperty(owner, a.Name, a.Line); // K7: the property of `this`, which has no setter
            CheckExpression(a.Value, Untyped(a.Value));
            return;
        }

        if (variable is null && ImplicitStaticField(a.Name) is { } staticField)
        {
            AssignStaticField(staticField, a.Line); // K18
            CheckExpression(a.Value, null);
            return;
        }

        if (variable is null && InstanceFieldInStatic(a.Name, a.Line))
        {
            CheckExpression(a.Value, null); // K19: no variable is declared
            return;
        }

        if (variable is not null)
        {
            RequireRawForState(variable, a.Line);
            if (Taken(variable, captured, a.Name, "assign @") is { } taken)
            {
                Report(ErrorIds.CaptureAssign, a.Line, taken);
            }
            else if (!variable.Mut)
            {
                Report(ErrorIds.AssignImmutable, a.Line, $"`{a.Name}` was declared without `mut` (V7)");
            }
            else
            {
                changes[a] = new Change(variable, a.Name, a.Line, $"an assignment changes `{a.Name}`"); // M7, in an arm inside an expression
            }

            GiveText(a.Value, views.GetValueOrDefault(variable)); // T19, T33 (issue K1095)
            var value = CheckExpression(a.Value, variable.Type, keepCases: Types.KeepsCases(variable.Type));
            if (AssignsOwn(variable))
            {
                EndWeakNarrowing(); // N9: the assignment assigns no field and lets go of the value before it, whose count can be a `weak` target's last
            }
            else
            {
                EndChangeableNarrowing(); // N9: the assignment, which runs after its value, ends what was known of a path through a `mut` field
            }

            if (Types.IsVoid(value.Type))
            {
                Report(ErrorIds.Syntax, a.Line, "a call with a `void` success used as a value (O10)");
            }
            else if (!Types.Assignable(value.Type, variable.Type))
            {
                ReportMismatch(value.Type, variable.Type, a.Value.Line, $"{Types.A(value.Type)} where {Types.A(variable.Type)} is required");
            }

            variable.Changed = true;
            model.RecordAssignment(a, variable);
            Assigned(new NullPath(variable, string.Empty), variable.Type, value); // N7
            BindRegion(variable, a.Value, a); // U12: the variable holds a value of its own again, which no move ended
            PutInto(variable, a.Value, a.Line);
            return;
        }

        if (declaredNames.TryGetValue(a.Name, out var declaredName) && !IsMemberName(a.Name) && !Making(a.Name))
        {
            // J17, V8: the name is visible, so this is an assignment, and nothing assigns it
            if (!declaredName.Refused)
            {
                Report(ErrorIds.AssignImmutable, a.Line, DeclaredNameAssigned(declaredName));
            }

            CheckExpression(a.Value, null);
            return;
        }

        if (frame.Reserved is not null && frame.Reserved.Contains(a.Name))
        {
            if (IsCompound(a.Value))
            {
                CheckExpression(a.Value, null); // M12: `count += 1` declares nothing, so the read of the name is the error
                return;
            }

            // F16: the declaration on the left is the one error; the read on the right reports nothing more
            Report(ErrorIds.Redeclared, a.Line, ReservedName(a.Name));
            DeclareUnreadable(a.Name, VariableKind.Local, a.Line, a);
            CheckExpression(a.Value, null);
            return;
        }

        if (caches.TryGetValue(a.Name, out var cache) && !IsMemberName(a.Name))
        {
            // J16, F16: a variable named as a cache, as a declaration with its type is (Redeclares)
            Report(ErrorIds.Redeclared, a.Line, CacheTaken(cache));
            DeclareUnreadable(a.Name, VariableKind.Local, a.Line, a);
            CheckExpression(a.Value, null);
            return;
        }

        if (IsTypeParameterName(a.Name) || IsDeclaredName(a.Name))
        {
            // E1: the declaration is the one error, and a read of the name after it reports nothing more, as F16's branch above
            Report(ErrorIds.Redeclared, a.Line, IsTypeParameterName(a.Name) ? TypeParameterClash(a.Name) : VisibleAlready(a.Name));
            DeclareUnreadable(a.Name, VariableKind.Local, a.Line, a);
            CheckExpression(a.Value, null);
            return;
        }

        if (frame.Loops.Any(l => l.Label == a.Name))
        {
            Report(ErrorIds.LabelSharesName, a.Line, LabelOfLoopAround(a.Name)); // C12: as a declaration with its type (Redeclares)
            DeclareUnreadable(a.Name, VariableKind.Local, a.Line, a);
            CheckExpression(a.Value, null);
            return;
        }

        var t = CheckExpression(a.Value, null);
        var type = t.Type;
        if (Types.IsVoid(type))
        {
            Report(ErrorIds.Syntax, a.Line, "a call with a `void` success used as a value (O10)");
            type = Types.Error;
        }

        Declare(a.Name, type, false, VariableKind.Local, a.Line, a);
        ViewLocal(a.Name, null, a.Value);
        BindRegion(model.DeclarationOf(a), a.Value, a); // U12
        PutInto(model.DeclarationOf(a), a.Value, a.Line);
    }

    /// <summary>
    /// M4, D16, F9: whether an assignment may change <paramref name="field"/>, which its path names at <paramref name="m"/>, with the error
    /// where it may not: a field out of sight, and, where the path <paramref name="changes"/> what it starts at, a field of the body without
    /// <c>mut</c>.
    /// </summary>
    private bool AssignsField(DataType type, FieldSymbol field, MemberAccess m, bool changes)
    {
        if (!DataFieldVisible(field, type.Symbol, m.Line))
        {
            return false;
        }

        if (field is not { Body: not null, Mut: false } || !changes)
        {
            return true;
        }

        // D16: a field of the body without `mut` is given by its initializer alone (§4), so neither it nor a field of the value
        // it holds is assigned; a path from a variable without `mut` is refused at its root alone
        Report(ErrorIds.AssignImmutable, m.Line, $"`{m.Member}` is a field of the body without `mut`, which its initializer alone gives (D16)");
        return false;
    }

    /// <summary>M4: the parentheses on the path of an assignment have the type of what stands in them, which the check of the path gave it.</summary>
    private void TypeParentheses(Expression target)
    {
        var at = target;
        while (at is ParenthesizedExpression or MemberAccess)
        {
            if (at is ParenthesizedExpression p)
            {
                var inner = Unwrap(p);
                if (model.HasType(inner))
                {
                    model.RecordType(p, model.TypeOf(inner));
                }

                at = inner;
            }
            else
            {
                at = ((MemberAccess)at).Target;
            }
        }
    }

    /// <summary>M4, D4: an assignment into a path of fields from a variable; one through an item, or into a value an instance holds, is <see cref="AssignsIntoValue"/>'s.</summary>
    private void CheckAssignment(Assignment a)
    {
        var members = new List<MemberAccess>();
        var root = Unwrap(a.Target);
        while (root is MemberAccess m)
        {
            if (m.Conditional)
            {
                NotSupported(m.Line, "an assignment through `?.` (N5)");
                CheckLoosely(a.Target, a.Value);
                return;
            }

            members.Insert(0, m);
            root = Unwrap(m.Target);
        }

        if (root is IndexExpression { Conditional: true })
        {
            NotSupported(root.Line, "an assignment through `?[` (N5)");
            CheckLoosely(a.Target, a.Value);
            return;
        }

        if (root is IndexExpression && StaticStart(root) is { } item)
        {
            if (!CheckExpression(a.Target, null).IsError)
            {
                AssignStaticField(item, a.Line); // K18, M9: an item or an entry of what a `static` field holds
            }

            CheckExpression(a.Value, null);
            return;
        }

        if (AssignsIntoValue(a))
        {
            return; // M4, M9: into an item of a list, or into a value a field of an instance holds
        }

        if (root is UnaryExpression { Operator: TokenKind.Star } or IndexExpression)
        {
            CheckWriteThrough(a, root, members); // R10, or an index into a list (M9)
            return;
        }

        if (root is DefaultRead or AttributeRead || (root is NameExpression walked && PassOf(walked.Name) is not null))
        {
            Report(ErrorIds.AssignImmutable, a.Line, "what a loop over the fields of a type or `T.Make` reads of a field is no place, and nothing assigns it (T33, M4)");
            CheckExpression(a.Value, null);
            return;
        }

        if (members.Count == 0 && root is CallExpression { Read: true })
        {
            if (MemberBeforeName("Environment"))
            {
                NotSupported(a.Line, "a member `CurrentDirectory` of a field named `Environment`"); // K7: as a read of it (CheckCallRead)
                CheckLoosely(a.Value);
                return;
            }

            Report(ErrorIds.Syntax, a.Line, "`Environment.CurrentDirectory` is read alone: every thread and actor of the process shares it, and a child process gets a directory of its own by `Dir` of its `Command` (S36)");
            CheckExpression(a.Value, null);
            return;
        }

        if (members.Count == 0)
        {
            Report(ErrorIds.Syntax, a.Line, "the left side of an assignment is a name or a path (V8, M4)");
            CheckExpression(a.Value, null);
            return;
        }

        if (AssignsThroughActor(a, members))
        {
            return; // U8
        }

        var its = AsItsType(root, members[0].Member); // K7: `Mode.Last = v`, a `static` field of the type of a field `Mode`
        if (its is null && (RunsThroughInstance(members) || root is ThisExpression || (root is NameExpression implicitRoot && Lookup(implicitRoot.Name).Variable is null && ImplicitField(implicitRoot.Name) is not null)))
        {
            AssignThroughInstance(a, members); // K1, K2: a field of an instance
            return;
        }

        KurzType current;
        VariableSymbol? changed = null;
        if ((its ?? root) is NameExpression name)
        {
            var (variable, captured) = its is null ? Lookup(name.Name) : (null, false);
            if (variable is null)
            {
                if (classes.TryGetValue(name.Name, out var owner) && (its is not null || ImplicitField(name.Name) is null))
                {
                    var member = ClassStaticMember(owner, members[0]); // K7, K19: `T.F`, a member of the class
                    if (!member.IsError && owner.StaticField(members[0].Member) is { } staticField)
                    {
                        AssignStaticField(staticField, a.Line); // K18
                    }
                }
                else if (InStaticData() && dataTypes.TryGetValue(name.Name, out var type) && ReferenceEquals(CurrentData(), type))
                {
                    StaticDataMember(type, members[0]); // D16, K19: a field assigned by its name alone in a `static` method
                }
                else if (declaredNames.TryGetValue(name.Name, out var declaredName) && !IsMemberName(name.Name))
                {
                    if (!declaredName.Refused)
                    {
                        Report(ErrorIds.AssignImmutable, a.Line, DeclaredNameAssigned(declaredName)); // J17: a path from it is no place either
                    }
                }
                else if (ImplicitProperty(name.Name))
                {
                    NotSupported(a.Line, ThroughProperty); // K7: a property named alone, which CheckName reads without an error
                    CheckLoosely(a.Target);
                }
                else if (!CheckName(name).IsError && ImplicitStaticField(name.Name) is { } implicitStatic) // CheckName reports what the name is
                {
                    AssignStaticField(implicitStatic, a.Line); // K18: a path that starts at a `static` field
                }

                CheckExpression(a.Value, null);
                return;
            }

            variable.Read = true; // V6: an assignment into a path reads the variable
            model.RecordName(name, variable);
            model.RecordType(name, new Typed(variable.Type));
            UseOfMoved(name, variable, a.Line); // U12: an assignment into a path is a use of the variable
            RequireRawForState(variable, a.Line);
            if (Types.IsError(variable.Type))
            {
                // a value the checker does not read, a class instance among them: whether the path changes is its chapter's question (K1, K2)
            }
            else if (Taken(variable, captured, name.Name, "change @") is { } taken)
            {
                Report(ErrorIds.CaptureAssign, a.Line, taken);
            }
            else if (!variable.Mut)
            {
                Report(ErrorIds.AssignImmutable, a.Line, NothingChanges(variable));
            }
            else
            {
                changed = variable;
            }

            variable.Changed = true;
            current = variable.Type;
        }
        else
        {
            var t = CheckExpression(root, null);
            if (!t.IsError)
            {
                Report(ErrorIds.AssignImmutable, a.Line, "a path that is assigned starts at a `mut` variable (M4)");
            }

            current = Types.Error;
        }

        FieldSymbol? last = null;
        var setter = false;
        var through = changed is null ? (NullPath?)null : new NullPath(changed, string.Empty);
        foreach (var m in members)
        {
            if (Types.IsError(current))
            {
                break;
            }

            if (Behind(current) is { } held)
            {
                // N2, N3: a path of fields through a nullable value is AssignsIntoValue's, and this one ends at a member that is no field
                if (through is not { } known || !frame.Known.Contains(known))
                {
                    WrittenUnchecked(current, m, m.Line);
                    current = Types.Error;
                    last = null;
                    break;
                }

                current = held;
            }

            through = through is { } p ? p with { Fields = p.Fields.Length == 0 ? m.Member : p.Fields + "." + m.Member } : null;
            if (current is DataType d && d.Symbol.Field(m.Member) is { } field)
            {
                if (!AssignsField(d, field, m, changed is not null))
                {
                    current = Types.Error;
                    last = null;
                    break;
                }
                last = field;
                current = SubstituteData(d, field.Type);
                model.RecordType(m, new Typed(current));
                continue;
            }

            if (current is TextBuilderType && m.Member == "Capacity" && ReferenceEquals(m, members[^1]))
            {
                // X15: C#'s setter of `Capacity`, which gives the builder's block room for that many bytes, an `int`; the builder
                // changes, as a `mut` member changes it, through a path from a `mut` variable (M4, M5)
                setter = true;
                current = Types.Int;
                model.RecordType(m, new Typed(current));
                continue;
            }

            // a member that is no field of a data value, of a data value or of any other: MemberOf reports a member the type does not have,
            // and one it has, a list's `Count` (M9), is assigned nowhere (M4)
            var member = MemberOf(current, m.Member, m.Line);
            if (!member.IsError)
            {
                Report(ErrorIds.AssignImmutable, m.Line, $"`{m.Member}` is no field of a data value and cannot be assigned (M4)");
            }

            current = Types.Error;
            last = null;
        }

        if (changed is not null && (last is not null || setter) && !Types.IsError(current))
        {
            var path = string.Join(".", members.Select(m => m.Member).Prepend(changed.Name));
            changes[a] = new Change(changed, path, a.Line, $"an assignment changes `{path}`"); // M7, in an arm inside an expression
        }

        GiveText(a.Value, View(a.Target, current)); // T19, T33 (issue K1095)
        var value = CheckExpression(a.Value, Types.IsError(current) ? Untyped(a.Value) : current, keepCases: Types.KeepsCases(current));
        EndChangeableNarrowing(); // N9: the assignment, which runs after its value, ends what was known of a path through a `mut` field
        if ((last is null && !setter) || Types.IsError(current) || value.IsError)
        {
            return;
        }

        if (Types.IsVoid(value.Type))
        {
            Report(ErrorIds.Syntax, a.Line, "a call with a `void` success used as a value (O10)");
        }
        else if (!Types.Assignable(value.Type, current))
        {
            ReportMismatch(value.Type, current, a.Value.Line, $"{Types.A(value.Type)} where {Types.A(current)} is required");
        }

        if (setter)
        {
            return; // X15: no path is narrowed, and an `int` joins no region
        }

        Assigned(through, current, value); // N7, N9: a path of `data` fields is narrowed by its assignment as a variable is
        if (changed is not null)
        {
            Merge([TagsOf(changed), RegionOf(a.Value)]); // U12 (assumed): the value joins the region of the variable it is stored in
            PutAt(members[^1].Target, a.Value, a.Line);
        }
    }

    /// <summary>Reads the parts of a statement the checker does not read, with their diagnostics dropped, so that the variables they use count as used (E1).</summary>
    private void CheckLoosely(params Expression[] expressions)
    {
        Push(drops: true);
        foreach (var e in expressions)
        {
            CheckExpression(e, null);
        }

        Pop(commit: false);
    }

    // E9: each call alone on a line, with whether a case leaves the code there and the function whose code it stands in, which the lint of a
    // value that nobody takes reads at the end (`ThrowSets.Unused`)
    private readonly Dictionary<ExpressionStatement, (bool PassesOn, FunctionSymbol? Function)> lone = new(ReferenceEqualityComparer.Instance);

    // T33: the text of a function that reads its type gives nothing a type in full, so that its copies alone are read
    private List<(ExpressionStatement Statement, bool PassesOn)> LoneCalls() =>
        lone.Where(p => p.Value.Function is null || !readers.Contains(p.Value.Function)).Select(p => (p.Key, p.Value.PassesOn)).ToList();

    private void Alone(ExpressionStatement e, Func<Typed> check)
    {
        var passed = frame.Passed;
        RecordThrough(e.Expression, CheckWhole(e.Expression, check));
        if (standingIn is null)
        {
            lone[e] = (frame.Passed > passed, checking);
        }
    }

    private void CheckExpressionStatement(ExpressionStatement e)
    {
        switch (Unwrap(e.Expression))
        {
            case CallExpression { Read: false } c:
                Alone(e, () => ViewStands(c, CheckCall(c, null, keepCases: false))); // Z10
                break;
            case ElseExpression { Call: not CallExpression { Read: true } } el:
                Alone(e, () => CheckElse(el, isStatement: true, expected: null));
                break;
            case AttemptExpression a:
                RecordThrough(e.Expression, CheckWhole(e.Expression, () => CheckAttempt(a, null, keepCases: false))); // U46, as a call
                break;
            case CachedExpression cached:
                RecordThrough(e.Expression, CheckWhole(e.Expression, () => CheckCached(cached, null))); // J16: a use run for its fill, as a call
                break;
            case MatchExpression m:
                RecordThrough(e.Expression, new Typed(CheckMatch(m.Subject, m.Arms, isExpression: false, expected: null, m.Line).Type));
                break;
            default:
                // F5 lists what a statement is, and a value on its own is none: text no rule gives a meaning, E4's `syntax` (the reading in compiler/README.md)
                if (!CheckExpression(e.Expression, null).IsError)
                {
                    Report(ErrorIds.Syntax, e.Line, "a statement is a declaration, an assignment, a call or a statement form; a value on its own is none (F5, E4)");
                }

                break;
        }
    }

    /// <summary> C6, C8: <c>for name in collection</c> over a list, a range or a map, whose one name is an entry with <c>Key</c> and <c>Value</c>, and <c>for key, value in map</c>, which names the two under any two
    /// names (section 4); two names over an instance of a class that <see cref="WalkedByIndex"/> holds are <c>not supported</c>, the walk of a class that section 12 decides and section 4 reads as an index loop, which
    /// the build does not make (C6), and two names over anything else but a map are <c>type-mismatch</c>, as the loop over a value it does not walk is (C6, proposed: section 4 gives the form over a map, section 12 over
    /// such a class). S16: <c>for line in f.Lines()</c> over the lines of a file, each a <c>string</c>, whose failures the arms of an <c>else</c> after the block handle as a call's (O5) and every other one leaves the
    /// function at the loop's line.
    /// </summary>
    private void CheckForIn(ForInStatement f)
    {
        CheckLabel(f.Label, f.Line); // C12
        if (CheckFieldsLoop(f))
        {
            return; // T33: a loop over `T.Fields` in a copy, unrolled
        }

        KurzType element;
        KurzType? value = null;
        UnionType? failures = null;
        string? failing = null; // S16: the words the loop's texts name a collection that fails with, set beside its failures
        if (Unwrap(f.Collection) is RangeExpression range)
        {
            element = CheckRange(range);
            RecordThrough(f.Collection, new Typed(element)); // a range has the type of its numbers (C8)
        }
        else
        {
            var outer = loopSource;
            loopSource = Unwrap(f.Collection) as CallExpression;
            ViewPlace(f.Collection, may: true); // Z10: a parallel view stands as a loop's collection
            var t = CheckExpression(f.Collection, null);
            ViewPlace(f.Collection, may: false);
            loopSource = outer;
            if (Unwrap(f.Collection) is CallExpression lines && model.HasCall(lines) && model.CallOf(lines).Kind is CallKind.FileLines or CallKind.StdinLines && t.Type is UnionType pulls)
            {
                failures = pulls; // S16, S22: a line is a `string`, and a pull's cases go to the loop's `else`, or leave the function through it
                failing = model.CallOf(lines).Kind == CallKind.StdinLines ? "the lines of standard input" : "a file's lines";
                element = Types.String;
            }
            else
            {
                if (Types.IsVoid(t.Type))
                {
                    this.Report(ErrorIds.Syntax, f.Collection.Line, "a call with a `void` success used as a value (O10)");
                }

                element = t.Type switch
                {
                    ListType l => Types.Read(l.Element), // R3
                    ParallelViewType v => Types.Read((f.Query ? ReadsAtOnce(v) : v).Element), // Z9, R3: a loop reads the view as a list's loop reads its list
                    ErrorType or VoidType => Types.Error,
                    MapType m when f.Second is null => new DataType(dataTypes["Entry"], [m.Key, m.Value]), // C6: a value of `Entry<K, V>`
                    MapType m => m.Key,
                    ClassType c when f.Second is not null && WalkedByIndex(c.Symbol) => WalkOfClass(f.Collection.Line, t.Type),
                    _ when SecretLoop(t, f.Collection.Line) || Unchecked(t, f.Collection.Line, "walked") => Types.Error,
                    _ => Report(f.Collection.Line, t.Type),
                };
                value = t.Type is MapType map ? Types.Read(map.Value) : null; // R3
            }
        }

        var untyped = Types.IsError(element); // the collection did not type, or is no collection a loop walks: its error is reported
        if (f.Second is not null && value is null && !Types.IsError(element))
        {
            this.Report(ErrorIds.TypeMismatch, f.Collection.Line, $"two names walk the entries of a map, not {Types.A(model.TypeOf(f.Collection).Type)} (C6)");
            element = Types.Error;
        }

        PushScope();
        DeclareChecked(f.Variable, element, false, VariableKind.Loop, f.VariableLine, f);
        if (f.Second is not null)
        {
            DeclareChecked(f.Second.Name, value ?? Types.Error, false, VariableKind.Loop, f.Second.Line, f.Second);
            model.RecordSecondName(f); // U12: a `move` of either name reads the loop (SemanticModel.LoopOf)
        }

        ViewLoop(f); // T19, T33

        var fields = WalksFieldsOfTypeParameter(f); // T34: a loop over `T.Fields` read on a function's text, outside a copy
        if (fields)
        {
            KeepFieldTypeOfText(f);
        }

        fieldsLoopDepth += fields ? 1 : 0;
        if (f.Dropped is { } dropped)
        {
            droppedNames.Add(dropped);
        }

        CheckLoop(null, f.Body, () =>
        {
            BindRegion(model.DeclarationOf(f), f.Collection, f); // U12: each round's item, which joins the region of its collection (section 6: a list reaches each value it holds)
            if (f.Second is not null)
            {
                BindRegion(model.DeclarationOf(f.Second), f.Collection, f.Second);
            }
        }, f.Label);
        if (f.Dropped is not null)
        {
            droppedNames.RemoveAt(droppedNames.Count - 1);
        }

        fieldsLoopDepth -= fields ? 1 : 0;
        PopScope();
        if (f.Fills is { } filled)
        {
            model.RecordFilled(f, [.. filled.Select(name => Cell(name).Variables[name])]); // whose types the body gave
        }

        if (untyped && f.Arms is not null)
        {
            CheckArmsLoosely(f.Arms); // E1: the collection's own error is the one error, and its arms are read as after a call that did not type
        }
        else if (failures is not null || f.Arms is not null)
        {
            // S16: the cases a pull fails with are handled by the arms of the `else` after the block, as a call's (O5), and every other
            // one leaves the function at the loop's line (O2, O3, O9); a collection that fails with none gives its arms no case
            var over = Unwrap(f.Collection) is RangeExpression ? "a range" : failing ?? Types.A(model.TypeOf(f.Collection).Type);
            CheckElseArms(f.Arms ?? [], Types.Void, failures?.Cases.Skip(1).ToList() ?? [], f.Line, f.ElseLine, $"a loop over {over}, whose collection fails with no case (S16, C4)", $"a loop over {over} fails with (S16, T1)", f.Collection);
        }

        KurzType Report(int line, KurzType type)
        {
            if (f.Query && type is DataType or ClassType)
            {
                Add(Diagnostic.Error(ErrorIds.TypeMismatch, line, $"`from` cannot read {Types.A(type)}: it reads a list, a range, a map, a parallel view or a table of a store (Q2, Q10)")
                    with { OwnHelp = "read a list that a method of it gives" });
                return Types.Error;
            }

            this.Report(ErrorIds.TypeMismatch, line, f.Query ? $"`from` cannot read {Types.A(type)}: it reads a list, a range, a map or a parallel view (Q2)" : $"a `for` loop walks a list, a range or a map, not {Types.A(type)} (C6, C8)");
            return Types.Error;
        }

        KurzType WalkOfClass(int line, KurzType type)
        {
            NotSupported(line, $"two names over {Types.A(type)}, the walk of a class by its `Count`, `NameAt` and `ValueAt` (C6)");
            return Types.Error; // the two names take the error type, so that the body reports nothing more of them (E1)
        }
    }

    /// <summary> C6: a class that two names walk as the index loop <c>for i in 0..&lt;h.Count { name = h.NameAt(i); value =
    /// h.ValueAt(i) }</c> (section 4; section 12), each member found and visible at the loop's place as a member access there finds
    /// it (K6, K7, F9): <c>h.Count</c>, read with no call, a field or a property of the instance, and <c>h.NameAt(i)</c> and
    /// <c>h.ValueAt(i)</c>, called on the instance, methods of the instance that the call with one <c>int</c> fits, weighed as a call
    /// is, so that a default for a second parameter, a widening of the <c>int</c> and one overload among others count (section 4),
    /// each with a result (proposed, C6: a <c>Count</c> of an <c>int</c> and a result of each method, which the two names take); a
    /// class of <c>std/</c> is read through its symbol, as one of the file.
    /// </summary>
    private bool WalkedByIndex(ClassSymbol c)
    {
        var counted = c.Field("Count") is { } field
            ? Visible(field, c) && field.Type is PrimitiveType { Kind: Primitive.Int }
            : Property(c, "Count") is { IsStatic: false } count && Visible(count) && count.ReturnType is PrimitiveType { Kind: Primitive.Int };
        return counted && TakesAnIndex("NameAt") && TakesAnIndex("ValueAt");

        bool TakesAnIndex(string name) =>
            MethodsOf(c, name) is { } methods
            && methods.Any(m => !m.IsStatic && !m.IsProperty && !Types.IsVoid(m.ReturnType) && Visible(m) && FitsAnIndex(m));
    }

    private void CheckReturn(ReturnStatement r)
    {
        frame.Building?.Returns.Add(frame.Known); // K14: a path that leaves a constructor here assigns its fields first
        if (frame.IsTopLevel && r.Value is not null)
        {
            CheckExitCode(r);
            return;
        }

        if (frame.Results is { } results)
        {
            if (r.Value is not null)
            {
                Gives(r.Value, results);
            }

            return;
        }

        var expected = frame.ReturnType;
        if (expected is null)
        {
            // a lambda whose result is inferred from its first return (F7); O4 keeps a call's cases only as the subject of a match and in a
            // written union type, so a call returned here unwraps (O2), and the result inferred from its value lists no case (O3): the reading
            // in compiler/README.md
            if (r.Value is null)
            {
                frame.ReturnType = Types.Void;
                return;
            }

            if (frame.AtUnreadType && Unwrap(r.Value) is NullLiteral)
            {
                frame.ReturnType = Types.Error; // the type it stands for was the error, which was reported (E1)
                return;
            }

            var t = CheckExpression(r.Value, null);
            if (Types.IsVoid(t.Type))
            {
                Report(ErrorIds.Syntax, r.Line, "a call with a `void` success used as a value (O10)");
                frame.ReturnType = Types.Error;
                return;
            }

            frame.ReturnType = t.Type;
            Gave(r.Value, t.Type, t.Type);
            return;
        }

        if (Types.IsVoid(expected))
        {
            if (r.Value is not null && !CheckExpression(r.Value, null).IsError)
            {
                Report(ErrorIds.TypeMismatch, r.Line, "a `void` function returns no value (F3, F4)");
            }

            return;
        }

        if (r.Value is null)
        {
            // F3: a bare `return` gives the result's `void` case, the success or another, as Rust's `return;` gives `()`; a result with
            // none is `missing-return` (issue K641, assumed)
            if (!Types.IsError(expected) && !HoldsVoid(expected))
            {
                Report(ErrorIds.MissingReturn, r.Line, "a bare `return` in a function whose result holds no `void` case (F3)");
            }

            return;
        }

        GiveText(r.Value, frame.ResultText ?? One(frame.Texts)); // T19, T33 (issue K1095): a lambda's result by its first `return` where nothing around it writes one (F7)
        var value = CheckExpression(r.Value, expected, keepCases: Types.KeepsCases(expected));
        if (value.IsError || Types.IsError(expected))
        {
            return;
        }

        Collect(r.Value);

        if (Types.IsVoid(value.Type))
        {
            Report(ErrorIds.Syntax, r.Line, "a call with a `void` success used as a value (O10)");
        }
        else if (!Types.Assignable(value.Type, expected))
        {
            var absent = WhyAbsentHere(value.Type); // O12: a case that the result of this copy leaves out
            ReportMismatch(value.Type, expected, r.Value.Line, $"{Types.A(value.Type)} is returned where the result is {Types.A(expected)}{absent}", absent is null ? "F3" : "F3, O12"); // E1: at the value's line, as for every value that does not fit
        }
        else
        {
            Gave(r.Value, value.Type, expected);
        }
    }

    /// <summary> F17: a <c>return</c> with a value among the top-level statements ends the program with that value as its exit code, an
    /// <c>int</c> (section 12), held to it as anywhere an <c>int</c> is required: a narrower integer widens (T23), a wider one is
    /// <c>narrowing-conversion</c> (T7), a <c>uint</c> <c>sign-mix</c> (T23) and any other type <c>type-mismatch</c> (T1) (section 12). Both
    /// refusals stand at the value's line, the smallest part that is wrong (E1).
    /// </summary>
    private void CheckExitCode(ReturnStatement r)
    {
        var value = CheckExpression(r.Value!, Types.Int);
        if (value.IsError)
        {
            return;
        }

        if (Types.IsVoid(value.Type))
        {
            Report(ErrorIds.Syntax, r.Value!.Line, "a call with a `void` success used as a value (O10)");
        }
        else if (!Types.Assignable(value.Type, Types.Int))
        {
            ReportMismatch(value.Type, Types.Int, r.Value!.Line, $"{Types.A(value.Type)} is returned among the top-level statements, where the exit code is an `int`", "F17");
        }
    }

    /// <summary> O2, O3, O9: the cases a call can leave the calling function with have to be listed in its return type; the top level has none. A
    /// case is listed as a case after the first one, the success (O3 with O1), so a return type that is no union lists none; a case after the first
    /// lists a case that is its type, one that widens into it and one that derives from it (the record's reading); a case that is one of the cases
    /// after the first goes there, and no other fit is looked for, and a case that would otherwise go to two cases after the first is listed by none,
    /// as a value that would go to two cases stands nowhere (O3 with T8 and D6; <see cref="Types.CasesFor"/>).
    /// </summary>
    private void Propagate(IEnumerable<KurzType> cases, int line)
    {
        var list = cases.ToList();
        if (list.Count == 0)
        {
            return;
        }

        frame.Passed++;
        if (frame.IsTopLevel)
        {
            // U46: an `attempt` gives `Crashed` of what its block throws, which this reading may not know yet, so the text names the arm that takes it whatever that is
            var first = list[0] is DataType { Symbol: { } symbol } && ReferenceEquals(symbol, StdType("Crashed")) ? "Crashed" : $"{list[0]}";
            Report(ErrorIds.UnlistedCase, line, $"top-level code has no caller to pass `{first}` to: handle every case at the call (O9)");
            return;
        }

        var returnType = frame.ReturnType ?? frame.Results?.Slot;
        IReadOnlyList<KurzType> listed = returnType is UnionType { Named: null } u ? u.Others : []; // D23: a named union is one value and lists no case
        var unlisted = list.Select(c => (Case: c, Goes: Types.CasesFor(c, listed))).Where(c => c.Goes.Count != 1).ToList();
        if (unlisted.Count > 0 && !(returnType is not null && Types.IsError(returnType)))
        {
            var (first, goes) = unlisted[0];
            if (frame.Template && standingIn is { } keyword)
            {
                // J2: a template read at its declaration, the code that makes a declared name among them (J17), which no function holds
                Report(ErrorIds.UnlistedCase, line, $"the case `{first}` can leave the code of the template of `{keyword.Word}`, which J2 reads at its declaration as code that passes no case on: handle every case at the call (O3, J2)");
                return;
            }

            if (goes.Count > 1)
            {
                Report(ErrorIds.UnlistedCase, line, $"the case `{first}` can leave this function and would go to {goes.Count} cases of its return type after the success, {string.Join(" and ", goes.Select(g => $"`{g}`"))}: a `match` on the call picks one (O3, T8, D6)");
                return;
            }

            if (returnType is null)
            {
                Report(ErrorIds.UnlistedCase, line, $"the case `{first}` can leave this lambda, whose result is inferred from its value and lists no case (O3, F7)");
                return;
            }

            var where = returnType is UnionType { Named: { } named }
                ? $"is the named union `{named.Name}`, one value that lists no case beside it (O3, O1, D23)"
                : returnType is UnionType ? "does not list it after its first case, the success (O3, O1)" : "is no union and lists no case beside its success (O3, O1)";
            Report(ErrorIds.UnlistedCase, line, $"the case `{first}` can leave this function, whose return type {where}");
        }
    }
}
