using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary>
/// The tests of a program (record, section 11; chapter 20 of the reference): <c>test "name" { ... }</c> at the top level of a file, each
/// checked as a function of its own (Y1, Y5); <c>check condition</c> in any code (Y6); <c>advance d</c> among a test's own statements (Y10);
/// <c>mock X with Y</c> before them (Y9), whose swap <see cref="Mocks"/> checks; and the form the checker says <c>not supported</c> to, the
/// cluster test of section 13 (Y8). Every command checks every test, so that an error in one refuses a build (Y7).
/// </summary>
public sealed partial class Checker
{
    private readonly List<(TestDeclaration Test, FunctionSymbol Symbol)> tests = [];

    /// <summary>Y17: the function of each row of the file's tests (<see cref="DeclareRow"/>).</summary>
    private readonly List<FunctionSymbol> rowsOfTests = [];

    /// <summary>
    /// Y1, Y5: a test is a function of the file with a <c>void</c> result and no parameter but those of Y17, which no call can name, so that its body reads
    /// no variable of the top-level code (F16) and no <c>args</c> (S13), and a failure case that can leave it is <c>unlisted-case</c> (O3).
    /// A second test of one name is <c>syntax</c> at its line, its text naming the line of the first (E4). The cluster test is no function
    /// (Y8).
    /// </summary>
    private void DeclareTest(TestDeclaration t)
    {
        if (t.Cluster)
        {
            return;
        }

        if (tests.FirstOrDefault(x => x.Test.Name == t.Name).Test is { } first)
        {
            Report(ErrorIds.Syntax, t.Line, $"a second test named {t.Written}, whose first stands at {Lined(first.Line)}: a test's name is its own (Y1)");
        }

        var name = $"test {t.Written}";
        if (t.Parameters is { } parameters)
        {
            while (functions.ContainsKey(name))
            {
                name += " "; // a second test of one name, whose error is reported, is no overload of the first
            }

            var tested = new FunctionDeclaration(t.Line, Modifiers.None, new Syntax.VoidType(t.Line), name, [], parameters, null, t.Body);
            DeclareFunction(tested);
            var own = model.FunctionOf(tested);
            tests.Add((t, own));
            model.RecordTest(t, own, (t.Rows ?? []).Select(row => DeclareRow(name, row)).ToList());
            return;
        }

        var declaration = new FunctionDeclaration(t.Line, Modifiers.None, new Syntax.VoidType(t.Line), name, [], [], null, t.Body);
        var symbol = new FunctionSymbol(declaration.Name, declaration) { ReturnType = Types.Void };
        tests.Add((t, symbol));
        model.RecordTest(t, symbol, []);
    }

    /// <summary>
    /// Y17: a row of the test whose function is named <paramref name="test"/>: a function of the file with no parameter and a <c>void</c>
    /// result, whose body is the call of the test's function with the row's values, so that a row is checked as a call's arguments are (F12),
    /// each error at its line, and its values read no variable of the top-level code (F16), as the test's body reads none.
    /// </summary>
    private FunctionSymbol DeclareRow(string test, TestRow row)
    {
        var call = new CallExpression(row.Line, new NameExpression(row.Line, test), [], row.Arguments);
        var body = new Block(row.Line, [new ExpressionStatement(row.Line, call)], row.Line);
        var declaration = new FunctionDeclaration(row.Line, Modifiers.None, new Syntax.VoidType(row.Line), $"{test} {row.Written}", [], [], null, body);
        var symbol = new FunctionSymbol(declaration.Name, declaration) { ReturnType = Types.Void };
        rowsOfTests.Add(symbol);
        return symbol;
    }

    /// <summary>
    /// Y5, Y7: the body of every test, as a function's body is checked, whatever command the build is for, and the call each row is (Y17); the
    /// body of a test with parameters is checked among the functions of the file. Y17: a parameter of a type with a part no input is made of
    /// is <c>no-generator</c> at the line of a test without rows (<see cref="InputTypes"/>); one with rows runs them alone.
    /// </summary>
    private void CheckTestBodies()
    {
        foreach (var symbol in tests.Where(t => t.Test.Parameters is null).Select(t => t.Symbol).Concat(rowsOfTests))
        {
            CheckBody(symbol);
        }

        foreach (var (test, symbol) in tests.Where(t => t.Test.Rows is null))
        {
            foreach (var parameter in symbol.Parameters)
            {
                if (InputTypes.Refused(parameter.Type) is { } refused)
                {
                    var inside = Types.Same(refused, parameter.Type) ? string.Empty : $", inside `{parameter.Type.Text}`,";
                    var why = refused switch
                    {
                        DataType { Symbol.IsClosed: true } => "is `closed`, so that the types derived from it alone make one",
                        DataType d when Types.SecretOf(d) is null => "holds another of its own type in every value, so that none ends",
                        UnionType => "has no value that ends, since each of its cases holds another of these types",
                        EnumType => "has no value",
                        _ => "is none of the numbers, `bool`, `char`, `string`, `duration`, enums, lists, maps, unions and `data` types of these",
                    };
                    Report(ErrorIds.NoGenerator, test.Line, $"no input is made for the parameter `{parameter.Name}` of the test: `{refused.Text}`{inside} {why}; give the test `rows`, or take the parameter out and make the value in the test (Y17)");
                }
            }
        }
    }

    /// <summary>
    /// Y1, Y8: a test at the top level is no code of the top-level code; the cluster test of section 13 is <c>not supported</c>. Y16: a test's
    /// own bound, a number literal the parser read, is a <c>duration</c> as the bound of <c>within</c> is (U40), another type
    /// <c>type-mismatch</c> at its line, and one of 0 ns or less <c>bound-not-positive</c> there, as the declaration's clause of U41 is, so
    /// that the runner reads a bound of more than 0 ns from the build (assumed: the reading of the build).
    /// </summary>
    private void CheckTestDeclaration(TestDeclaration t)
    {
        if (t.Cluster)
        {
            NotSupported(t.Line, "`test cluster N seed S { ... }`, the cluster test of section 13 (Y8)");
        }

        if (t.Bound is { } bound)
        {
            CheckBound(bound, "the bound of a test", "Y16");
            Positive(bound, "the bound of a test", "Y16, U40");
        }
    }

    /// <summary>
    /// Y6: the condition of <c>check</c> is a <c>bool</c>, read as a condition is (C3): a value of another type is <c>type-mismatch</c> at its
    /// line, a nullable one <c>nullable-unchecked</c> and a call with a <c>void</c> success <c>syntax</c> (O10). The model keeps its text and,
    /// for one of the six comparisons, alone or in parentheses, whose two sides each show their value (<see cref="Shows"/>), each side's
    /// type, whose values its failure shows (F10).
    /// </summary>
    private void CheckAssertion(AssertionStatement a)
    {
        CheckCondition(a.Condition);
        var shown = Unwrap(a.Condition) is BinaryExpression
        {
            Operator: TokenKind.EqualEqual or TokenKind.NotEqual or TokenKind.Less or TokenKind.LessEqual or TokenKind.Greater or TokenKind.GreaterEqual,
        } comparison
            && model.HasType(comparison.Left) && model.HasType(comparison.Right)
            && Shows(model.TypeOf(comparison.Left).Type) && Shows(model.TypeOf(comparison.Right).Type)
            ? comparison
            : null;
        model.RecordAssertion(a, new Assertion(a.Text, shown, shown is null ? null : model.TypeOf(shown.Left).Type, shown is null ? null : model.TypeOf(shown.Right).Type));
    }

    /// <summary>
    /// Y20: <c>check snapshot(value)</c> and <c>check snapshot(value, "text")</c>. The value has the text <c>print</c> writes of it (A4), else
    /// it gets the error <c>print</c> gives it, at the line of the <c>check</c>. The form stands where <c>advance</c> does, among the statements of a test (Y10), and in no
    /// test with parameters, whose rows and inputs would share one place of the source (Y17), no sample of documentation (Y19) and no body of a keyword, elsewhere <c>snapshot-outside</c>; a second argument that is no
    /// string literal without a hole is <c>snapshot-literal</c>, since the text of any other could follow the value, and no command could
    /// write it anew (proposed: both ids and where the form stands).
    /// </summary>
    private void CheckSnapshot(SnapshotStatement s)
    {
        var t = CheckExpression(s.Value, null);
        if (Types.IsVoid(t.Type))
        {
            Report(ErrorIds.Syntax, s.Line, "a call with a `void` success used as a value (O10)");
        }
        else if (!t.IsError && HoldsVector(t.Type))
        {
            NotSupported(s.Line, VectorText);
        }
        else if (!t.IsError && !HasText(t.Type))
        {
            Report(ErrorIds.NoText, s.Line, $"{Types.A(t.Type)} has no text for a snapshot{WithoutText(t.Type)} (Y20, A4, A7, A10)");
        }
        else if (!PrivateText(t.Type, s.Line) && HoldsRaw(t.Type, []))
        {
            NotSupported(s.Line, "the text of a raw pointer or of a C function value, which no rule gives (A4, R10, R17)");
        }

        if (s.Stored is not (null or StringLiteral { IsPlain: true }))
        {
            CheckExpression(s.Stored, null); // the variables it reads are read (E1)
            Report(ErrorIds.SnapshotLiteral, s.Stored.Line, "the stored text of a snapshot is a string literal with no hole, which `kurz test --accept` writes (Y20)");
        }

        var test = frame.IsLambda || checking is null ? null : tests.FirstOrDefault(x => ReferenceEquals(x.Symbol, checking)).Test;
        if (test is null)
        {
            Report(ErrorIds.SnapshotOutside, s.Line, "`check snapshot(...)` stands among a `test` block's own statements alone (Y20)");
        }
        else if (source?.Sample is not null)
        {
            Report(ErrorIds.SnapshotOutside, s.Line, "`check snapshot(...)` stands in a `test` block, and in no sample of documentation (Y20, Y19)");
        }
        else if (s.Line < test.Body.Line || s.Line > test.Body.EndLine)
        {
            Report(ErrorIds.SnapshotOutside, s.Line, "`check snapshot(...)` stands in a `test` block itself, and in no keyword's body, which every use of it would share (Y20)");
        }
        else if (test.Parameters is not null)
        {
            Report(ErrorIds.SnapshotOutside, s.Line, "`check snapshot(...)` stands in no test with parameters: its rows and inputs would share one stored text; write a test without parameters for the value (Y20, Y17)");
        }
        else
        {
            model.RecordSnapshot(test, s);
        }
    }

    /// <summary>
    /// Y6 with F10: whether a side of a comparison shows its value in the failure's text, as a hole of an interpolation shows it (L6): a value
    /// with a text (A2 to A15), which a vector has not (R18), that holds no raw pointer and no C function value, whose texts no rule gives,
    /// and reaches no <c>Text()</c> without <c>pub</c>, which no <c>print</c> reaches (A9, A15). A side that does not shows nothing, and its
    /// condition its text alone.
    /// </summary>
    private bool Shows(KurzType type) => HasText(type) && !HoldsRaw(type, []) && PrivateTextClass(type, []) is null;

    /// <summary>Y9: the <c>mock</c>s the checker accepted, in the order it read them.</summary>
    private readonly List<Mock> mocks = [];

    /// <summary>Y9: the program with each distinct set of the swaps its tests write, which <c>kurz test</c> builds beside it; empty for a program with no <c>mock</c> and for one with an error.</summary>
    public IReadOnlyList<SwappedProgram> Swaps { get; private set; } = [];

    /// <summary> Y9: <c>mock X with Y</c>, where it stands and what its two types are; the uses of <c>X</c> and the members of <c>Y</c>
    /// are held to each other once the whole program is read (<see cref="Mocks"/>). It stands before every other statement of a test's own
    /// block, once for each <c>X</c> and with no <c>Y</c> that another one swaps, else <c>syntax</c>; it takes a class for a class and an
    /// actor for an actor, else <c>type-mismatch</c>; an <c>X</c> of <c>std/</c>, one with a base class and one that a class derives from
    /// are <c>not supported</c> (assumed: pass).
    /// </summary>
    private void CheckMock(MockStatement m)
    {
        var (of, with) = (Resolve(m.Target), Resolve(m.Replacement));
        var test = frame.IsLambda || checking is null ? null : tests.FirstOrDefault(x => ReferenceEquals(x.Symbol, checking)).Test;
        if (test is null || !test.Body.Statements.TakeWhile(s => s is MockStatement).Contains(m, ReferenceEqualityComparer.Instance))
        {
            Report(ErrorIds.Syntax, m.Line, "`mock X with Y` stands in a `test` block alone, before its other statements: move this line there (Y9)");
            return;
        }

        if (source?.Sample is not null)
        {
            Report(ErrorIds.Syntax, m.Line, "`mock X with Y` stands in a `test` block, and in no sample of documentation (Y9, Y19)");
            return;
        }

        if (Types.IsError(of) || Types.IsError(with))
        {
            return;
        }

        if ((of, with) is not ((ClassType, ClassType) or (ActorType, ActorType)))
        {
            Report(ErrorIds.TypeMismatch, m.Line, $"`mock` takes a class for a class and an actor for an actor, and `{of.Text}` is {KindOf(of)} and `{with.Text}` {KindOf(with)} (Y9)");
            return;
        }

        var (x, y) = (SymbolOf(of), SymbolOf(with));
        if (ReferenceEquals(x, y))
        {
            Report(ErrorIds.Syntax, m.Line, $"`mock {of.Text} with {with.Text}` swaps `{of.Text}` with itself (Y9)");
        }
        else if (mocks.Find(o => ReferenceEquals(o.Test, test) && ReferenceEquals(o.Of, x)) is { } twice)
        {
            Report(ErrorIds.Syntax, m.Line, $"a second `mock` of `{of.Text}` in one test, whose first stands at {Lined(twice.Statement.Line)}: one type stands in for it (Y9)");
        }
        else if (mocks.Find(o => ReferenceEquals(o.Test, test) && (ReferenceEquals(o.With, x) || ReferenceEquals(o.Of, y))) is { } chain)
        {
            Report(ErrorIds.Syntax, m.Line, ReferenceEquals(chain.With, x)
                ? $"`{of.Text}`, which this `mock` swaps, stands in for a type by the `mock` at {Lined(chain.Statement.Line)}: name the last type in both (Y9)"
                : $"`{with.Text}`, which stands in for a type here, is swapped by the `mock` at {Lined(chain.Statement.Line)}: name the last type in both (Y9)");
        }
        else if (std?.model.Classes.Contains(x.Declared) == true)
        {
            NotSupported(m.Line, $"a `mock` of `{of.Text}`, a type of `std/` (Y9)");
        }
        else if (x.Base is not null || x.Declared.Derived)
        {
            NotSupported(m.Line, $"a `mock` of `{of.Text}`, {(x.Base is null ? "which a class derives from" : "a class with a base class")} (Y9)");
        }
        else
        {
            mocks.Add(new Mock(test, m, x, y));
        }

        static ClassSymbol SymbolOf(KurzType type) => type is ActorType a ? a.Symbol : ((ClassType)type).Symbol;
        static string KindOf(KurzType type) => type switch
        {
            ClassType => "a class",
            ActorType => "an actor",
            InterfaceType => "an interface",
            _ => "neither",
        };
    }

    /// <summary> Y10: <c>advance d</c> stands among a test's own statements alone, in its body and the blocks nested in it, and not in a
    /// lambda, a block of <c>on crash</c> or the block of an <c>attempt</c> inside it, each read in a frame of its own (F11 of for the
    /// lambda and the block of <c>on crash</c>, item 2 of for the block of an <c>attempt</c>): elsewhere it is <c>advance-outside</c> at its
    /// line. Its duration is checked as any expression is, and as the bound of <c>within</c> is (U40): a value of another type than
    /// <c>duration</c> is <c>type-mismatch</c> at its line, a nullable one <c>nullable-unchecked</c>, a call with a <c>void</c> success
    /// <c>syntax</c> (O10).
    /// </summary>
    private void CheckAdvance(AdvanceStatement a)
    {
        CheckBound(a.Duration, "the duration of `advance`", "Y10");
        if (frame.IsLambda || checking is null || !tests.Any(t => ReferenceEquals(t.Symbol, checking)))
        {
            Report(ErrorIds.AdvanceOutside, a.Line, "`advance` stands among a `test` block's own statements alone (Y10)");
        }
    }
}
