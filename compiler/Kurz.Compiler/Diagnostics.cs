using System.Text.RegularExpressions;
using Kurz.Compiler.Text;

namespace Kurz.Compiler;

/// <summary>
/// What the compiler says about a program. An <see cref="DiagnosticKind.Error"/> is a compile error
/// with an id of the reference's table (chapter 12) or L1's <c>invalid-source</c>, which the rule
/// names and the table keeps out: the id and the line are what a corpus case pins (E1, E2), and the
/// message is free. <see cref="DiagnosticKind.NotSupported"/> names a construct the reference
/// states and this compiler does not implement: it carries no id, so it can never pass for an error
/// a case expects. The checker gives it to a construct it does not read, and the emitter to one it does not lay out, a build for
/// Windows to the calls on sockets among them (S11); a
/// corpus case that gets one fails its theory unless the theory names the case or its rules lie outside the checker. A <see cref="DiagnosticKind.Warning"/>
/// is a lint with its id, <c>md5-insecure</c> (H5), <c>vouch-unneeded</c> (U59), <c>move-copies</c> (U47, J14), <c>cache-copies</c> (J16), <c>unused-value</c> (E9), <c>unused-index</c> (Q16), <c>unused-variable</c> (V5) or <c>allow-unneeded</c> (E6), which builds the program (design record, section 12).
/// </summary>
public enum DiagnosticKind
{
    Error,
    NotSupported,
    Warning,
}

public sealed record Diagnostic(DiagnosticKind Kind, string Id, int Line, string Message)
{
    public static Diagnostic Error(string id, int line, string message)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        return new Diagnostic(DiagnosticKind.Error, id, line, message);
    }

    public static Diagnostic NotSupported(int line, string construct) =>
        new(DiagnosticKind.NotSupported, "", line, construct);

    public static Diagnostic Warning(string id, int line, string message)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        return new Diagnostic(DiagnosticKind.Warning, id, line, message);
    }

    public bool IsError => Kind == DiagnosticKind.Error;

    public bool IsNotSupported => Kind == DiagnosticKind.NotSupported;

    /// <summary> The help line the place of an error gives it, or null: N9's, of a <c>nullable-unchecked</c> whose check a call in its
    /// line ended, in place of the one that says how to check (section 4), and T39's, of a duration divided by a duration or converted
    /// to a number (section 4).
    /// </summary>
    public string? OwnHelp { get; init; }

    /// <summary> What to do about the error, the line below it, or null: <see cref="OwnHelp"/>, or for <c>nullable-unchecked</c>
    /// how to check (section 4), indented by two spaces as the command's own failures indent their <c>help:</c> (section 2, an
    /// assumption in section 4).
    /// </summary>
    public string? Help => !IsError ? null : OwnHelp ?? (Id == ErrorIds.NullableUnchecked ? "check it with `!= null`, or give a value for null with `??`" : null);

    /// <summary>
    /// The diagnostic as the command writes it, the file's name and the line in front: <c>hello.kz:3: &lt;id&gt;: &lt;text&gt;</c> (design
    /// record, section 2), <c>hello.kz:3: warning: &lt;id&gt;: &lt;text&gt;</c> (H5), or <c>hello.kz:3: not supported: &lt;text&gt;</c>; an
    /// error that has a <see cref="Help"/>, N2's <c>nullable-unchecked</c> and T39's <c>type-mismatch</c> among them, gets it on the line below.
    /// </summary>
    public string At(string file) => Kind switch
    {
        DiagnosticKind.Error => $"{file}:{Line}: {Id}: {Message}",
        DiagnosticKind.Warning => $"{file}:{Line}: warning: {Id}: {Message}",
        _ => $"{file}:{Line}: not supported: {Message}",
    } + (Help is { } help ? $"\n  help: {help}" : string.Empty);

    /// <summary>The diagnostic as the command writes it, <see cref="At(string)"/>, named by the file of <paramref name="source"/> that holds its line, and by the line there.</summary>
    public string At(SourceText source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var (file, line) = source.Place(Line);
        return (this with { Line = line }).At(file);
    }

    /// <summary>The diagnostic as one line: <c>4: error syntax: ...</c>, <c>4: warning md5-insecure: ...</c>, or <c>4: not supported: ...</c>.</summary>
    public override string ToString() => Kind switch
    {
        DiagnosticKind.Error => $"{Line}: error {Id}: {Message}",
        DiagnosticKind.Warning => $"{Line}: warning {Id}: {Message}",
        _ => $"{Line}: not supported: {Message}",
    };
}

/// <summary>The diagnostics of one compilation, in the order they were found; <see cref="Sorted"/> orders them by line.</summary>
public sealed partial class DiagnosticBag
{
    private readonly List<Diagnostic> items = [];

    /// <summary>The names an expansion took in the place of names its template wrote (J7), each to the name as written.</summary>
    private readonly Dictionary<string, string> taken = new(StringComparer.Ordinal);

    /// <summary>
    /// Each diagnostic as it was added, but that a name an expansion took reads as its template wrote it, so that an error points at what
    /// the developer wrote and not at the expansion (record section 9, rule 4): <c>`n` was declared without `mut`</c>, not <c>`n_1`</c>.
    /// The bag keeps the diagnostics as they were added: where a message or a help names a taken name, this list gives a copy, so that
    /// <see cref="Remove"/> and <see cref="Holds"/> take the diagnostic <see cref="Add"/> got, and never one read back from here.
    /// </summary>
    public IReadOnlyList<Diagnostic> Items => taken.Count == 0 && Shown is null ? items : items.Select(Written).ToList();

    /// <summary>F10: how a text names what a folder of the project declares, null for a program without one (<c>Folders</c>).</summary>
    internal Func<string, string>? Shown { get; set; }

    /// <summary>J7: a name that an expansion took for <paramref name="written"/>, a name that no identifier of the file holds; <paramref name="leftOut"/>
    /// where it stands for a name slot that a use leaves out.</summary>
    internal void Took(string fresh, string written, bool leftOut = false)
    {
        taken[fresh] = written;
        if (leftOut)
        {
            LeftOut.Add(fresh);
        }
    }

    /// <summary>J7: of <see cref="Taken"/>, the names that stand for a name slot a use leaves out.</summary>
    internal HashSet<string> LeftOut { get; } = new(StringComparer.Ordinal);

    /// <summary>J7: the names the expansions took, each in the place of a name its template wrote.</summary>
    internal IReadOnlyCollection<string> Taken => taken.Keys;

    [GeneratedRegex(@"[\p{L}_][\p{L}\p{N}_]*")]
    private static partial Regex Name();

    private Diagnostic Written(Diagnostic diagnostic)
    {
        string Named(string text)
        {
            var written = Name().Replace(text, m => taken.GetValueOrDefault(m.Value, m.Value));
            return Shown?.Invoke(written) ?? written;
        }

        var message = Named(diagnostic.Message);
        var help = diagnostic.OwnHelp is { } own ? Named(own) : null;
        return message == diagnostic.Message && help == diagnostic.OwnHelp ? diagnostic : diagnostic with { Message = message, OwnHelp = help };
    }

    public bool HasErrors => items.Any(d => d.IsError);

    public bool HasNotSupported => items.Any(d => d.IsNotSupported);

    public void Add(Diagnostic diagnostic) => items.Add(diagnostic);

    /// <summary>Takes back a diagnostic added before, by its reference: T33's generic check of a function that turned out to read its type in its copies alone.</summary>
    internal void Remove(Diagnostic diagnostic) => items.RemoveAll(d => ReferenceEquals(d, diagnostic));

    /// <summary>Whether the bag holds a diagnostic added before, by its reference, as <see cref="Remove"/> takes it back.</summary>
    internal bool Holds(Diagnostic diagnostic) => items.Any(d => ReferenceEquals(d, diagnostic));

    /// <summary>The number of diagnostics added so far, from which <see cref="OnceFrom"/> starts.</summary>
    internal int Count => items.Count;

    /// <summary>Whether one added from <paramref name="start"/> on keeps the code it names from running: an error, or a form the build does not read.</summary>
    internal bool FaultSince(int start) => items.Skip(start).Any(d => d.IsError || d.IsNotSupported);

    /// <summary>Takes back each diagnostic from <paramref name="start"/> on that says what one before it from there on says.</summary>
    internal void OnceFrom(int start)
    {
        var once = items.Skip(start).Distinct().ToList();
        items.RemoveRange(start, items.Count - start);
        items.AddRange(once);
    }

    public void Error(string id, int line, string message) => items.Add(Diagnostic.Error(id, line, message));

    public void NotSupported(int line, string construct) => items.Add(Diagnostic.NotSupported(line, construct));

    public IReadOnlyList<Diagnostic> Sorted => Items.OrderBy(d => d.Line).ThenBy(d => d.Kind).ToList();
}

/// <summary>
/// The ids of the error table in reference/12-errors.md, spelled as the table spells them, and the two
/// ids a rule names and keeps out of the table, L1's <c>invalid-source</c> and F5's <c>second-top-level</c>: of the compile errors the
/// table lists the ids a corpus case can expect, and no case can be a file that is not UTF-8 or a program of two files. A compile error the compiler
/// reports carries one of these, and a run-time error of a produced program one of the run-time ids.
/// </summary>
public static class ErrorIds
{
    // compile errors
    public const string UnusedVariable = "unused-variable";
    public const string AssignImmutable = "assign-immutable";
    public const string Redeclared = "redeclared";
    public const string ArgumentMismatch = "argument-mismatch";
    public const string EnumNumber = "enum-number";
    public const string FlagsNumber = "flags-number";
    public const string UnknownName = "unknown-name";
    public const string TypeMismatch = "type-mismatch";
    public const string MissingReturn = "missing-return";
    public const string NotVisible = "not-visible";
    public const string DuplicateFunction = "duplicate-function";
    public const string ConstantOverflow = "constant-overflow";
    public const string ConstantDivideByZero = "constant-divide-by-zero";
    public const string NarrowingConversion = "narrowing-conversion";
    public const string SignMix = "sign-mix";
    public const string StringIndex = "string-index";
    public const string NullableUnchecked = "nullable-unchecked";
    public const string MutRequired = "mut-required";
    public const string MutAtCall = "mut-at-call";
    public const string ChangedWhileHeld = "changed-while-held";
    public const string UnlistedCase = "unlisted-case";
    public const string MatchNotExhaustive = "match-not-exhaustive";
    public const string BracesRequired = "braces-required";
    public const string ReferenceCycle = "reference-cycle";
    public const string WeakNotNullable = "weak-not-nullable";
    public const string WeakValue = "weak-value";
    public const string WeakKey = "weak-key"; // R3, J16: a key type that is or reaches a `weak` reference through what `==` compares
    public const string RawNotAllowed = "raw-not-allowed";
    public const string RawRequired = "raw-required";
    public const string CountedPointee = "counted-pointee";
    public const string NakedNotAllowed = "naked-not-allowed";
    public const string NakedBody = "naked-body";
    public const string IntrinsicUnguarded = "intrinsic-unguarded";
    public const string LaneOutOfRange = "lane-out-of-range";
    public const string InvalidOrdering = "invalid-ordering";
    public const string NativeNotAllowed = "native-not-allowed";
    public const string NativeType = "native-type";
    public const string AsmOperand = "asm-operand";
    public const string AsmRefused = "asm-refused"; // the build's, once clang refuses the program: an `asm` whose text the assembler refuses, alone or beside the copies taken before it (R11, R12)
    public const string NamedAsmLabel = "named-asm-label";
    public const string BinaryAsmLabel = "binary-asm-label";
    public const string Semicolon = "semicolon";
    public const string ReservedWord = "reserved-word";
    public const string CaptureAssign = "capture-assign";
    public const string CaptureNeedsWord = "capture-needs-word";
    public const string SiblingRead = "sibling-read"; // Z3: a statement of a `parallel` block reads a variable another statement of it declares
    public const string ReversedRange = "reversed-range";
    public const string AmbiguousCall = "ambiguous-call";
    public const string LimitNotInterface = "limit-not-interface";
    public const string CannotInfer = "cannot-infer";
    public const string EqualByUnknown = "equal-by-unknown";
    public const string EqualByWeak = "equal-by-weak";
    public const string EqualsMethod = "equals-method";
    public const string MutableKey = "mutable-key";
    public const string BaseFieldClash = "base-field-clash";
    public const string NoText = "no-text";
    public const string SecretTiming = "secret-timing"; // H8: a secret where the time a program takes would follow it
    public const string SecretLogged = "secret-logged"; // H8: a secret itself where a text is asked
    public const string BlockIndentation = "block-indentation";
    public const string ThrowNeedsValue = "throw-needs-value";
    public const string BreakOutsideLoop = "break-outside-loop";
    public const string BreakValue = "break-value";
    public const string UnknownLabel = "unknown-label";
    public const string LabelNotLoop = "label-not-loop";
    public const string DuplicateLabel = "duplicate-label";
    public const string LabelSharesName = "label-shares-name";
    public const string UnknownEscape = "unknown-escape";
    public const string StaticState = "static-state";
    public const string StaticMismatch = "static-mismatch";
    public const string StaticCycle = "static-cycle";
    public const string StaticWait = "static-wait";
    public const string OverrideWithoutVirtual = "override-without-virtual";
    public const string AddedRequires = "added-requires";
    public const string SeveralRequires = "several-requires"; // I4: a method that stands for more than one method with a `requires`, or for one with and one without
    public const string HidesMember = "hides-member";
    public const string NoPrimaryConstructor = "no-primary-constructor";
    public const string ConstructorMustChain = "constructor-must-chain";
    public const string FieldUnassigned = "field-unassigned";
    public const string SecondTopLevel = "second-top-level"; // F5: a second file of a folder with top-level code
    public const string AmbiguousName = "ambiguous-name"; // F10: a bare type of two folders that a file uses
    public const string Syntax = "syntax";
    public const string InexactLiteral = "inexact-literal";
    public const string MissingMember = "missing-member";
    public const string InterfaceMethodPrivate = "interface-method-private";
    public const string UnreachableArm = "unreachable-arm";
    public const string ClosedMade = "closed-made";
    public const string OverrideReturnType = "override-return-type";
    public const string OverrideMut = "override-mut";
    public const string DefaultNotConstant = "default-not-constant";
    public const string BaseCycle = "base-cycle";
    public const string UnionCaseTwice = "union-case-twice"; // D22
    public const string UnionOneCase = "union-one-case"; // D22
    public const string NullableCase = "nullable-case"; // D9
    public const string UnionCycle = "union-cycle"; // D22
    public const string KindNotRead = "kind-not-read";
    public const string NoBytes = "no-bytes"; // H14
    public const string DataId = "data-id"; // D26
    public const string ConstAssertFailed = "const-assert-failed";
    public const string CaseCondition = "case-condition";
    public const string VoidTypeArgument = "void-type-argument";
    public const string GrowingTypeArgument = "growing-type-argument";
    public const string LogTemplate = "log-template";
    public const string RegexInvalid = "regex-invalid";
    public const string SpawnRequired = "spawn-required";
    public const string SendResult = "send-result";
    public const string ActorFieldPublic = "actor-field-public";
    public const string MutInMessage = "mut-in-message";
    public const string SendNeedsWord = "send-needs-word";
    public const string RestartNeedsCopy = "restart-needs-copy";
    public const string ParamNotCrossing = "param-not-crossing";
    public const string UsedAfterMove = "used-after-move";
    public const string MoveReachable = "move-reachable";
    public const string MoveAtCall = "move-at-call";
    public const string BoundNotPositive = "bound-not-positive";
    public const string PointerCrosses = "pointer-crosses";
    public const string CallLoop = "call-loop";
    public const string WhenEffect = "when-effect";
    public const string WhenDirectCall = "when-direct-call";
    public const string LendTarget = "lend-target";
    public const string LentRead = "lent-read";
    public const string FailTarget = "fail-target";
    public const string NotPure = "not-pure";
    public const string NoIndex = "no-index"; // Q13
    public const string TwoStores = "two-stores"; // Q10
    public const string UpdateKey = "update-key"; // Q15
    public const string AdvanceOutside = "advance-outside";
    public const string SnapshotOutside = "snapshot-outside";
    public const string SnapshotLiteral = "snapshot-literal";
    public const string NoGenerator = "no-generator"; // Y17: a parameter of a test of a type no input is made of
    public const string MockMismatch = "mock-mismatch"; // Y9: a `mock X with Y` whose Y has not what the test's code uses of X
    public const string MockUnreached = "mock-unreached"; // Y9: a `mock` of a type the test's code does not reach
    public const string PerRunMutable = "per-run-mutable";
    public const string PerRunIdentity = "per-run-identity";
    public const string KeywordRedefined = "keyword-redefined";
    public const string KeywordNoMatch = "keyword-no-match";
    public const string KeywordDepth = "keyword-depth";
    public const string KeywordJump = "keyword-jump";
    public const string KeywordGrant = "keyword-grant";
    public const string KeywordPlace = "keyword-place";
    public const string KeywordEntry = "keyword-entry";
    public const string KeywordEntryValue = "keyword-entry-value";
    public const string NotEmbedded = "not-embedded"; // S43: a file or a folder the program was to take in
    public const string UnknownFormat = "unknown-format";
    public const string FormatMismatch = "format-mismatch";
    public const string UnknownLint = "unknown-lint"; // E7: an id after `allow` that names no lint of LintIds
    public const string CacheBound = "cache-bound"; // J16: a constant bound of a cache of zero or less
    public const string CacheDuration = "cache-duration"; // J16: a constant time to live or idle time of a cache of zero or less
    public const string CacheValueType = "cache-value-type"; // J16: a value type that no copy takes between heaps
    public const string CachedNotACache = "cached-not-a-cache"; // J16: `cached` before a name that names no cache
    public const string CachedJump = "cached-jump"; // J16: a `return`, `break` or `continue` that leaves the body of `cached`

    /// <summary>L1 names this id in its rule and keeps it out of the table, which lists the ids cases expect: no corpus file can be a file that is not UTF-8.</summary>
    public const string InvalidSource = "invalid-source";

    // run-time errors
    public const string Thrown = "thrown";
    public const string Overflow = "overflow";
    public const string DivideByZero = "divide-by-zero";
    public const string IndexOutOfRange = "index-out-of-range";
    public const string NotCharBoundary = "not-char-boundary";
    public const string ReversedRangeAtRunTime = "reversed-range-at-run-time";
    public const string InvalidOrderingAtRunTime = "invalid-ordering-at-run-time";
    public const string StackOverflow = "stack-overflow";
    public const string CheckFailed = "check-failed";
    public const string InvalidInput = "invalid-input";
    public const string AdvanceNegative = "advance-negative";
    public const string RetryCount = "retry-count";
    public const string EveryInterval = "every-interval";
    public const string ContractFailed = "contract-failed";
}

/// <summary>The ids of the lints, which warn and build the program (H5): no case expects one, and the error table keeps them out.</summary>
public static class LintIds
{
    public const string Md5Insecure = "md5-insecure";

    /// <summary>U59: a <c>vouch</c> that covers no loop of calls that wait (U56), read with every <c>vouch</c> left out.</summary>
    public const string VouchUnneeded = "vouch-unneeded";

    /// <summary> U47, J14: a <c>move</c> in the body of a <c>retry</c> of a variable from outside it, which the body reads as <c>copy</c> for each run, a body inside a
    /// block that took the variable and a block inside the body among it.
    /// </summary>
    public const string MoveCopies = "move-copies";

    /// <summary> J16: a <c>cached</c> use whose value type is or holds a list or a map, which each hit copies out of the table into
    /// the reader's heap.
    /// </summary>
    public const string CacheCopies = "cache-copies";

    /// <summary> E9: a call alone on a line that gives a value nobody takes and reaches nothing outside of it.
    /// </summary>
    public const string UnusedValue = "unused-value";

    /// <summary> Q16: a field with <c>[Index]</c> of a row of a table by whose index no query of the program goes (the compiler says which
    /// mark no question uses; assumed: the id).
    /// </summary>
    public const string UnusedIndex = "unused-index";

    /// <summary> V5: a variable that nothing reads, in the default build, where a build with <c>--release</c> has the error of the same id
    /// (assumed: one id).
    /// </summary>
    public const string UnusedVariable = ErrorIds.UnusedVariable;

    /// <summary>E6: an id of an <c>allow</c> mark (E5) that silences no lint at its statement or its block.</summary>
    public const string AllowUnneeded = "allow-unneeded";

    /// <summary>E5, E7: every lint, the ids an <c>allow</c> mark takes and the text of <c>unknown-lint</c> names, in this order.</summary>
    public static IReadOnlyList<string> All { get; } = [Md5Insecure, VouchUnneeded, MoveCopies, CacheCopies, UnusedValue, UnusedIndex, UnusedVariable, AllowUnneeded];
}
