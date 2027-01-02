using System.Globalization;
using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary>Y9: a <c>mock X with Y</c> of a test the checker accepted: <paramref name="Of"/> is <c>X</c> and <paramref name="With"/> is <c>Y</c>, each a class or each an actor.</summary>
internal sealed record Mock(TestDeclaration Test, MockStatement Statement, ClassSymbol Of, ClassSymbol With)
{
    /// <summary>Whether code of the declaration of <paramref name="type"/> keeps <c>X</c>: that of <c>X</c>, and that of <c>Y</c>, which can wrap the real one (assumed: pass).</summary>
    public bool Keeps(ClassSymbol? type) => type is not null && (ReferenceEquals(type.Declared, Of.Declared) || ReferenceEquals(type.Declared, With.Declared));
}

/// <summary>
/// Y9: the program with one set of swaps made, which <c>kurz test</c> builds for the tests that write that set: its tree, in which every
/// other test is empty, so that each test keeps its place among the program's, the checker that read it, and its tests in the program's tree.
/// </summary>
public sealed record SwappedProgram(ProgramSyntax Tree, Checker Checker, IReadOnlySet<TestDeclaration> Tests);

/// <summary>
/// Y9: the check of the swaps of a program the checker accepted. For each distinct set of swaps it holds the members of <c>Y</c> to those
/// of <c>X</c> that the tests' code uses (<see cref="ThrowSets.ReachedBy"/>), then has the checker read a copy of the program in which
/// <c>X</c> is <c>Y</c>. Whatever that copy reports exists through the swap alone, and is <c>mock-mismatch</c> where the tests reach it; a
/// function they do not reach and that the swap breaks gets a body that no run enters, or none.
/// </summary>
internal sealed class Mocks
{
    private readonly ProgramSyntax program;
    private readonly SemanticModel model;
    private readonly Func<ProgramSyntax, DiagnosticBag, Checker> check;
    private readonly List<Of> tests;
    private readonly IReadOnlyList<Mock> swaps; // those of the first test, which are the others' too, but for their lines
    private readonly List<Part> parts = [];
    private readonly List<(FunctionDeclaration Of, FunctionDeclaration As)> narrower = []; // a method of `Y` that fails with fewer cases, with the method of `X`
    private readonly HashSet<Expression> kept = new(ReferenceEqualityComparer.Instance); // the names of `X` that name no type

    private sealed record Of(TestDeclaration Test, IReadOnlyList<Mock> Mocks, ReachedCode Code);

    /// <summary>A declaration whose code the copy can go without: the lines its code has, those of a template it uses (J4) among them, and the type that declares it, null at the top level.</summary>
    private sealed record Part(Statement Node, TypeDeclaration? Type, IReadOnlySet<int> Lines);

    private Mocks(ProgramSyntax program, SemanticModel model, Func<ProgramSyntax, DiagnosticBag, Checker> check, List<Of> tests)
    {
        this.program = program;
        this.model = model;
        this.check = check;
        this.tests = tests;
        swaps = tests[0].Mocks;
    }

    /// <summary>The program of each distinct set of swaps, in the order of the first test that writes it; every error goes to <paramref name="diagnostics"/>, and with one there is no program.</summary>
    public static IReadOnlyList<SwappedProgram> Check(ProgramSyntax program, SemanticModel model, IReadOnlyList<Mock> mocks, ThrowSets sets, Func<ProgramSyntax, DiagnosticBag, Checker> check, DiagnosticBag diagnostics)
    {
        var made = new List<SwappedProgram?>();
        foreach (var set in mocks.GroupBy(m => m.Test, ReferenceEqualityComparer.Instance as IEqualityComparer<TestDeclaration>)
            .GroupBy(t => string.Join(';', t.Select(m => $"{m.Of.Name}={m.With.Name}").Order(StringComparer.Ordinal)), StringComparer.Ordinal))
        {
            var tests = set.Select(t => new Of(t.Key, [.. t], sets.ReachedBy(model.RunsOf(t.Key), [.. t]))).ToList();
            made.Add(new Mocks(program, model, check, tests).Made(diagnostics));
        }

        return made.Contains(null) ? [] : made.OfType<SwappedProgram>().ToList();
    }

    private SwappedProgram? Made(DiagnosticBag diagnostics)
    {
        var errors = tests.SelectMany(t => t.Mocks.SelectMany(m => Compared(t, m))).ToList();
        if (errors.Count == 0)
        {
            FindParts();
            var own = tests.Select(t => t.Test).ToHashSet<TestDeclaration>(ReferenceEqualityComparer.Instance);
            foreach (var widened in narrower.Count > 0 ? new[] { false, true } : [false])
            {
                var (tree, checker, left) = Read(own, widened);
                if (left.Count == 0)
                {
                    return new SwappedProgram(tree, checker, own);
                }

                errors = errors.Count > 0 ? errors : Said(left);
            }
        }

        foreach (var error in errors)
        {
            diagnostics.Add(error);
        }

        return null;
    }

    // ---- the members -------------------------------------------------------------------------------------------------------

    private IEnumerable<Diagnostic> Compared(Of test, Mock mock)
    {
        var uses = test.Code.Uses.Where(u => ReferenceEquals(u.Mock, mock)).Select(u => u.Use).OrderBy(u => u.At.Line).ToList();
        if (uses.FirstOrDefault(u => u.Type.Generic is not null && !ReferenceEquals(u.Type, mock.Of)) is { } open)
        {
            yield return Diagnostic.NotSupported(mock.Statement.Line, $"a `mock` of `{mock.Of.Name}` where the test reaches {Placed(open.At)}, which uses `{open.Type.Name}` with a type its caller gives (Y9)");
        }
        else if (uses.Count == 0)
        {
            yield return Diagnostic.Error(ErrorIds.MockUnreached, mock.Statement.Line, $"nothing that the test {test.Test.Written} runs reaches `{mock.Of.Name}`, so that this `mock` swaps nothing (Y9)");
        }

        foreach (var use in uses.Where(u => u.Member is not null && (u.Type.Generic is null || ReferenceEquals(u.Type, mock.Of))).DistinctBy(u => u.Member, ReferenceEqualityComparer.Instance))
        {
            if (Differs(test.Mocks, mock, use) is { } words)
            {
                yield return Diagnostic.Error(ErrorIds.MockMismatch, mock.Statement.Line, words + " (Y9)");
            }
        }
    }

    /// <summary>What <c>Y</c> has in place of the member a use names, where it is not the same; null where it is. A construction is the second check's to judge.</summary>
    private string? Differs(IReadOnlyList<Mock> mocks, Mock mock, CodeUse use)
    {
        var (with, at) = (mock.With, Placed(use.At));
        IReadOnlyList<Mock> others = [.. mocks.Where(m => !m.Keeps(with))]; // the swaps the copy makes in the declaration of `Y` too
        if (use.Member is not FunctionSymbol called)
        {
            var (name, type, fixedOne) = use.Member is StaticFieldSymbol s ? (s.Name, s.Type, true) : (((FieldSymbol)use.Member!).Name, ((FieldSymbol)use.Member).Type, false);
            var wanted = Swapped(type, mocks);
            var has = fixedOne ? with.StaticField(name)?.Type : with.Field(name)?.Type ?? Methods(with, name).FirstOrDefault(m => m.IsProperty && !m.IsStatic)?.ReturnType;
            return has is null ? $"`{with.Name}` has no `{name}`, which {at} reads"
                : Types.Same(Swapped(has, others), wanted) ? null
                : $"`{with.Name}` declares `{has.Text} {name}`, and {at} reads `{wanted.Text} {name}`";
        }

        // T19: the method of an instance of a generic class, with its type arguments put in
        var f = Methods(mock.Of, called.Name).FirstOrDefault(m => ReferenceEquals(m.Original, called)) ?? called;
        var does = f.IsProperty ? "reads" : "calls";
        var those = Methods(with, f.Name).ToList();
        if (those.Count == 0)
        {
            if (f.IsProperty && with.Field(f.Name) is { } field)
            {
                var read = Swapped(f.ReturnType, mocks);
                return Types.Same(Swapped(field.Type, others), read) ? null : $"`{with.Name}` declares `{field.Type.Text} {f.Name}`, and {at} reads `{read.Text} {f.Name}`";
            }

            return $"`{with.Name}` has no `{f.Name}{(f.IsProperty ? "" : $"({string.Join(", ", f.Parameters.Select(p => Swapped(p.Type, mocks).Text))})")}`, which {at} {does}";
        }

        foreach (var g in those.Where(g => (g.IsStatic, g.IsProperty, g.TypeParameters.Count, g.Parameters.Count) == (f.IsStatic, f.IsProperty, f.TypeParameters.Count, f.Parameters.Count) && Seen(g) >= Seen(f)))
        {
            var map = g.TypeParameters.Zip(f.TypeParameters).ToDictionary(p => p.First, p => (KurzType)new TypeParameterType(p.Second));
            KurzType Own(KurzType type) => Swapped(map.Count == 0 ? type : Types.Substitute(type, map), others);
            if (!g.Parameters.Zip(f.Parameters).All(p => Types.Same(Own(p.First.Type), Swapped(p.Second.Type, mocks)) && (p.First.Mut, p.First.Move) == (p.Second.Mut, p.Second.Move)))
            {
                continue;
            }

            var wanted = Swapped(f.ReturnType, mocks);
            if (Types.Same(Own(g.ReturnType), wanted))
            {
                return null;
            }

            if (Fewer(Own(g.ReturnType), wanted))
            {
                if (g is { Declaration: { } own, Original: null, Owner: { } owner } && ReferenceEquals(owner, with) && f is { Declaration: { } real, Original: null, IsGeneric: false } && !narrower.Any(n => ReferenceEquals(n.Of, own)))
                {
                    narrower.Add((own, real));
                }

                return null;
            }
        }

        return $"`{with.Name}` declares `{Written(those[0], [])}`, and {at} {does} `{Written(f, mocks)}`";
    }

    private static IEnumerable<FunctionSymbol> Methods(ClassSymbol type, string name) => type.Chain.SelectMany(c => c.Methods.GetValueOrDefault(name) ?? []);

    /// <summary>How far a method is seen: with <c>pub</c> 2, with <c>internal</c> 1.</summary>
    private static int Seen(FunctionSymbol f) => f.Declaration is not { } d ? 0 : (d.Modifiers & Modifiers.Pub) != 0 ? 2 : (d.Modifiers & Modifiers.Internal) != 0 ? 1 : 0;

    /// <summary>Whether a result has the success of <paramref name="wanted"/> and some of its other cases, <c>null</c>, which is no failure (N1), in both or in neither (assumed).</summary>
    private static bool Fewer(KurzType result, KurzType wanted) =>
        wanted is UnionType { Named: null } u && (result is UnionType { Named: null } r ? r.Cases : [result]) is var cases
        && Types.Same(cases[0], u.Cases[0]) && cases.Skip(1).All(c => u.Cases.Skip(1).Any(x => Types.Same(x, c)))
        && cases.Any(c => c is NullType) == u.Cases.Any(c => c is NullType);

    private static string Written(FunctionSymbol f, IReadOnlyList<Mock> mocks) =>
        $"{Seen(f) switch { 2 => "pub ", 1 => "internal ", _ => "" }}{(f.IsStatic ? "static " : "")}{Swapped(f.ReturnType, mocks).Text} {f.Name}"
        + (f.IsProperty ? "" : $"({string.Join(", ", f.Parameters.Select(p => $"{(p.Mut ? "mut " : "")}{(p.Move ? "move " : "")}{Swapped(p.Type, mocks).Text}"))})");

    /// <summary>A type of the program's with each <c>X</c> in it as its <c>Y</c>.</summary>
    private static KurzType Swapped(KurzType type, IReadOnlyList<Mock> mocks)
    {
        return mocks.Count == 0 ? type : Of(type);

        // an instance of a generic class has the swap in its type arguments too: `Box<Clock>` is `Box<Morning>` (T19)
        ClassSymbol With(ClassSymbol c) => mocks.FirstOrDefault(m => ReferenceEquals(m.Of, c))?.With
            ?? (c.Generic is { } generic ? generic.Instance([.. c.TypeArguments.Select(Of)]) : c);
        KurzType Of(KurzType t) => t switch
        {
            ClassType c => new ClassType(With(c.Symbol)),
            ActorType a => new ActorType(With(a.Symbol)),
            WeakRefType w => new WeakRefType(new ClassType(With(w.Target.Symbol))),
            ListType l => new ListType(Of(l.Element)),
            MapType m => new MapType(Of(m.Key), Of(m.Value)),
            DataType d => new DataType(d.Symbol, [.. d.TypeArguments.Select(Of)]),
            UnionType { Named: null } u => new UnionType([.. u.Cases.Select(Of)]),
            FunctionType f => new FunctionType([.. f.Parameters.Select(Of)], Of(f.Result), f.Moves),
            _ => t,
        };
    }

    // ---- the places --------------------------------------------------------------------------------------------------------

    private string Placed(Expression e) => $"`{Shown(e is CallExpression c && model.TryCallOf(c)?.Function is { IsProperty: true } ? c.Callee : e)}` at {Place(e.Line)}";

    private string Place(int line) => program.Source is { } source && source.Place(line) is var (file, at)
        ? string.Create(CultureInfo.InvariantCulture, $"{file}:{at}")
        : string.Create(CultureInfo.InvariantCulture, $"line {line}");

    private static string Shown(Expression e) => e switch
    {
        NameExpression n => n.Name,
        ThisExpression => "this",
        ParenthesizedExpression p => Shown(p.Inner),
        MemberAccess m => $"{Shown(m.Target)}{(m.Conditional ? "?." : ".")}{m.Member}",
        TypeMemberAccess t => $"{Spelled(t.Type)}.{t.Member}",
        CallExpression c => $"{Shown(c.Callee)}({(c.Arguments.Count == 0 ? "" : "...")})",
        SpawnExpression s => $"spawn {Shown(s.Call)}",
        ChainValue v => Shown(v.Of),
        _ => "...",
    };

    /// <summary>A type as its source writes it, but for its spaces; a form that is no argument of a class's gets a text that no other type has.</summary>
    private static string Spelled(TypeSyntax type) => type switch
    {
        NamedType n => n.Name == "Bytes" ? "List<byte>" : n.TypeArguments.Count == 0 ? n.Name : $"{n.Name}<{string.Join(',', n.TypeArguments.Select(Spelled))}>",
        NullableType n => Spelled(n.Inner) + "?",
        Syntax.UnionType u => string.Join('|', u.Cases.Select(Spelled)),
        Syntax.FunctionType f => $"({string.Join(',', f.Parameters.Select(Spelled))})=>{Spelled(f.Result)}",
        _ => type.GetType().Name + type.GetHashCode().ToString(CultureInfo.InvariantCulture),
    };

    // ---- the copy ----------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The copy the checker reads without an error, or the errors left in it. A round takes the code of each part that no test reaches and
    /// that an error stands in, first a function's body, then the declaration, until no error stands in such a part, however many errors of
    /// the round stand in it. A line can hold two parts, and an error of the other one is there again in the round after.
    /// </summary>
    private (ProgramSyntax Tree, Checker Checker, List<Diagnostic> Left) Read(HashSet<TestDeclaration> own, bool widened)
    {
        var cut = new Dictionary<Statement, int>(ReferenceEqualityComparer.Instance);
        while (true)
        {
            var tree = Tree(own, widened, cut);
            var bag = new DiagnosticBag();
            var checker = check(tree, bag);
            var left = new List<Diagnostic>();
            var hit = new HashSet<Statement>(ReferenceEqualityComparer.Instance);
            foreach (var error in bag.Sorted.Where(d => d.Kind != DiagnosticKind.Warning && !Unread(d)))
            {
                var there = parts.Where(p => p.Lines.Contains(error.Line) && !tests.Any(t => Reaches(t, p)) && cut.GetValueOrDefault(p.Node) < Cuts(p.Node)).ToList();
                hit.UnionWith(there.Select(p => p.Node));
                if (there.Count == 0)
                {
                    left.Add(error);
                }
            }

            if (hit.Count == 0)
            {
                return (tree, checker, left);
            }

            foreach (var node in hit)
            {
                cut[node] = cut.GetValueOrDefault(node) + 1;
            }
        }
    }

    /// <summary>Whether the error is that of a value for the run (Y15) which only a test the copy empties reads.</summary>
    private bool Unread(Diagnostic error) => error.Id == ErrorIds.UnusedVariable && model.RunValues.Any(r => r.Declaration.Line == error.Line);

    /// <summary>In how many rounds the copy lets go of a part: a function's body and then the function, anything else at once.</summary>
    private static int Cuts(Statement node) => node is TestDeclaration ? 0 : node is FunctionDeclaration ? 2 : 1;

    private void FindParts()
    {
        foreach (var s in program.Statements)
        {
            if (s is TypeDeclaration t)
            {
                foreach (var m in (t.Members ?? []).Where(m => m is FunctionDeclaration { BlockBody: not null } or FunctionDeclaration { ExpressionBody: not null } or ConstructorDeclaration or FieldDeclaration { Value: not null }))
                {
                    Add(m, t);
                }
            }
            else if (s is FunctionDeclaration or RunValueDeclaration or TestDeclaration or Block { Declares: not null } || Checker.IsTopLevelCode(s))
            {
                Add(s, null);
            }
        }

        void Add(Statement node, TypeDeclaration? type)
        {
            var lines = new HashSet<int> { node.Line };
            _ = SyntaxCopy.CopyWhole(node, (e, _) =>
            {
                lines.Add(e.Line);
                return null;
            }, s =>
            {
                lines.Add(s.Line);
                if (s is Block b)
                {
                    lines.Add(b.EndLine);
                }

                return null;
            }, t =>
            {
                lines.Add(t.Line);
                return null;
            });
            _ = node switch
            {
                FunctionDeclaration { BlockBody: { } body } => lines.Add(body.EndLine),
                ConstructorDeclaration c => lines.Add(c.Body.EndLine),
                TestDeclaration t => lines.Add(t.Body.EndLine),
                Block b => lines.Add(b.EndLine),
                _ => false,
            };
            parts.Add(new Part(node, type, lines));
        }
    }

    /// <summary>Whether the test runs the part: a field's value with its type's construction, and a method of an <c>impl</c> block in any case, since no call names it.</summary>
    private static bool Reaches(Of test, Part part) => part.Node switch
    {
        TestDeclaration t => ReferenceEquals(t, test.Test),
        FieldDeclaration f => (f.Modifiers & Modifiers.Static) != 0 || test.Code.Declarations.Contains(part.Type!),
        _ => part.Type is { Kind: TypeDeclarationKind.ImplBlock } || test.Code.Declarations.Contains(part.Node),
    };

    private ProgramSyntax Tree(HashSet<TestDeclaration> own, bool widened, Dictionary<Statement, int> cut)
    {
        var added = new List<Statement>();
        var topLevel = !cut.Keys.Any(Checker.IsTopLevelCode); // a statement can read what one before it declares, so that all go with one
        var statements = program.Statements.Where(s => topLevel || !Checker.IsTopLevelCode(s)).Select(Top).OfType<Statement>().ToList();

        // J4: each use holds its template filled in, which is copied where it stands; the template of a declaration, which no run enters,
        // keeps the real types, since an error in it would be one no test reaches
        return program with { Statements = [.. statements, .. added] };

        Statement? Top(Statement s)
        {
            switch (s)
            {
                case TestDeclaration t when !own.Contains(t):
                    return t with { Body = new Block(t.Body.Line, [], t.Body.EndLine), Parameters = null, Rows = null };
                case TestDeclaration t:
                    return Copy(t with { Body = t.Body with { Statements = [.. t.Body.Statements.SkipWhile(m => m is MockStatement)] } }, null, []);
                case TypeDeclaration t:
                    var type = (TypeDeclaration)Copy(t, t, t.TypeParameters);
                    return t.Members is null ? type : type with { Members = [.. t.Members.Select(m => Declared(m, t)).OfType<Statement>()] };
                default:
                    return Declared(s, null);
            }
        }

        Statement? Declared(Statement s, TypeDeclaration? type)
        {
            var times = cut.GetValueOrDefault(s);
            var parameters = s is FunctionDeclaration { TypeParameters: var own } ? own : [];
            var copy = Copy(s, type, type is null ? parameters : [.. type.TypeParameters, .. parameters]);
            switch (copy)
            {
                case FunctionDeclaration or ConstructorDeclaration when times == Cuts(s):
                    return null;
                case FunctionDeclaration f when times == 1:
                    return f with { Modifiers = f.Modifiers & ~Modifiers.Naked, ExpressionBody = null, BlockBody = Unentered(f.Line), Contracts = null };
                case FunctionDeclaration f when widened && narrower.Find(n => ReferenceEquals(n.Of, s)).As is { } wider:
                    return f with { ReturnType = ((FunctionDeclaration)Copy(wider, null, [])).ReturnType };
                case RunValueDeclaration v when times == 1:
                    return v with { Declaration = v.Declaration with { Value = Given(model.RunValues.First(r => ReferenceEquals(r.Declaration, s)).Read.Type, s.Line, null) } };
                case Block { Declares: not null } when times == 1:
                    return s; // J17: the use that makes a declared name, which the tests do not read, makes it with the real type
                case FieldDeclaration f when times == 1 && FieldType(type!, f.Name) is { } held:
                    return f with { Value = Given(held, s.Line, type) };
                default:
                    return copy;
            }
        }

        // a value of the type, from a function that no run enters, which has the type parameters of the type whose field takes it and keeps what
        // that type keeps
        CallExpression Given(KurzType type, int line, TypeDeclaration? of)
        {
            var name = string.Create(CultureInfo.InvariantCulture, $"value unread {added.Count}"); // no name a program can write
            var read = Folders.Function(type.Text);
            var parameters = of?.TypeParameters ?? [];
            added.Add((FunctionDeclaration)Copy(read with { Line = line, Name = name, TypeParameters = parameters, BlockBody = Unentered(line) }, of, parameters));
            return new CallExpression(line, new NameExpression(line, name), [.. parameters.Select(p => new NamedType(line, p.Name, []))], []);
        }
    }

    private KurzType? FieldType(TypeDeclaration type, string name) => type.Kind switch
    {
        TypeDeclarationKind.Class or TypeDeclarationKind.Actor => model.ClassOf(type).Field(name)?.Type,
        TypeDeclarationKind.Data => model.DataTypeOf(type).Field(name)?.Type,
        _ => null,
    };

    /// <summary>A body for any result, of code that the tests do not reach: a run that entered it all the same would crash there.</summary>
    private static Block Unentered(int line) => new(line,
        [new AssertionStatement(line, new BoolLiteral(line, false), "false"), new ExpressionStatement(line, new LoopExpression(line, new Block(line, [], line)))], line);

    /// <summary>
    /// A copy of a statement or a declaration, a type's without its members, in which each <c>X</c> is its <c>Y</c>, but in the declarations of
    /// the two; a type parameter of the name hides the type (V10), and so does a field before a dot (K7), which has a type in the model as
    /// the name of a type has none.
    /// </summary>
    private Statement Copy(Statement s, TypeDeclaration? type, IReadOnlyList<TypeParameter> parameters)
    {
        var holder = type switch
        {
            { Kind: TypeDeclarationKind.Class or TypeDeclarationKind.Actor } => model.ClassOf(type),
            { Kind: TypeDeclarationKind.ImplBlock, Target: NamedType target } => model.Classes.FirstOrDefault(c => c.Name == target.Name),
            _ => null,
        };
        var those = swaps.Where(m => !m.Keeps(holder) && !parameters.Any(p => p.Name == m.Of.Declared.Name)).ToList();
        return SyntaxCopy.CopyWhole(s, Named, _ => null, Typed);

        TypeSyntax? Typed(TypeSyntax t) => t is NamedType n && those.Find(m => Names(m, n)) is { } mock ? With(mock, n.Line) : null;

        Expression? Named(Expression e, Func<Expression, Expression> copy)
        {
            switch (e)
            {
                case CallExpression { Callee: NameExpression n } c when those.Where(m => m.Of.Declared.Name == n.Name).ToList() is { Count: > 0 } calls:
                    var info = model.TryCallOf(c);
                    if (calls.Find(m => info is not null ? info.Kind == CallKind.ClassNew && ReferenceEquals((info.Target as ClassType)?.Symbol, m.Of) : Names(m, new NamedType(n.Line, n.Name, c.TypeArguments))) is { } mock)
                    {
                        var with = With(mock, n.Line);
                        return c with
                        {
                            Callee = n with { Name = with.Name },
                            TypeArguments = with.TypeArguments,
                            Arguments = [.. c.Arguments.Select(a => a with { Value = copy(a.Value) })],
                            Within = c.Within is null ? null : copy(c.Within),
                        };
                    }

                    kept.Add(n);
                    return null;
                // the name before a `static` member; an instance of a generic class as `Y` has none, nor a base class that has one (K6, K7, T19)
                case NameExpression n when !model.HasType(n) && !kept.Contains(n) && those.Find(m => m.Of.Generic is null && m.Of.Name == n.Name) is { With.Generic: null } named:
                    return n with { Name = named.With.Name };
                default:
                    return null;
            }
        }
    }

    private static bool Names(Mock mock, NamedType type) => mock.Of.Declared.Name == type.Name && Spelled(mock.Statement.Target) == Spelled(type);

    private static NamedType With(Mock mock, int line) => (NamedType)mock.Statement.Replacement with { Line = line };

    // ---- the errors --------------------------------------------------------------------------------------------------------

    /// <summary>
    /// What is left in the copy, for each test that reaches its place, at the line of the <c>mock</c> its text names, where it names none
    /// of the one whose type is made at that place, and else of the test's first; one of a text for each, at its first place.
    /// </summary>
    private List<Diagnostic> Said(List<Diagnostic> left)
    {
        var said = new List<Diagnostic>();
        var told = new HashSet<(Of Test, string? Id, string Text)>();
        foreach (var error in left)
        {
            var there = parts.Where(p => p.Lines.Contains(error.Line)).ToList();
            var reaching = tests.Where(t => there.Count == 0 || there.Any(p => Reaches(t, p))).DefaultIfEmpty(tests[0]);
            foreach (var test in reaching.Where(t => told.Add((t, error.Id, error.Message))))
            {
                var mock = test.Mocks.FirstOrDefault(m => Says(error.Message, m.With.Name))
                    ?? test.Code.Uses.FirstOrDefault(u => u.Use.Member is null && u.Use.At.Line == error.Line).Mock // a construction, whose error names no type
                    ?? test.Mocks[0];
                said.Add(Diagnostic.Error(ErrorIds.MockMismatch, mock.Statement.Line,
                    $"with `{mock.With.Name}` for `{mock.Of.Name}`, {Place(error.Line)} does not build: {(error.Kind == DiagnosticKind.NotSupported ? "not supported" : error.Id)}: {error.Message} (Y9)"));
            }
        }

        return said;
    }

    /// <summary>Whether the text holds the name of a type, and not as a part of another name.</summary>
    private static bool Says(string text, string name)
    {
        for (var at = text.IndexOf(name, StringComparison.Ordinal); at >= 0; at = text.IndexOf(name, at + 1, StringComparison.Ordinal))
        {
            if ((at == 0 || !Named(text[at - 1])) && (at + name.Length == text.Length || !Named(text[at + name.Length])))
            {
                return true;
            }
        }

        return false;

        static bool Named(char c) => c == '_' || char.IsLetterOrDigit(c);
    }
}
