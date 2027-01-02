using System.Globalization;
using Kurz.Compiler.Semantics;

namespace Kurz.Compiler.Syntax;

/// <summary> F20: a function declared inside a block (record section 8) reads no variable of the code around it, so that it is a function
/// of the file whose name one block alone sees. This pass takes each out of its block and puts it beside the declaration around it under a
/// name that no source holds, <c>owner::name::number</c> with <see cref="Mark"/> for each <c>::</c>, one before it and one behind it,
/// which every use of the name in the block has too. The rest of the compiler reads it as any function of the file; what the checker asks
/// of the place it stood at is its <see cref="InnerPlace"/>.
/// <para>
/// No name hides another (V9), so that a name in a block that declares a function of it means that function wherever it stands. A variable
/// that takes the name gets the function's too, and the checker says <c>redeclared</c> to it.
/// </para>
/// </summary>
internal sealed class InnerFunctions : SyntaxCopy.IScopes
{
    /// <summary>What stands around the parts of such a name: a character that no name and no text of a program holds.</summary>
    public const char Mark = '\u0003';

    private readonly IReadOnlyDictionary<string, string> taken;
    private readonly List<Scope> scopes = [];
    private readonly List<TypeParameter> typeParameters = [];
    private readonly List<TypeParameter> typeSlots = []; // J5: those of the uses around the code, by the names that stand there
    private readonly List<Statement> lifted = [];
    private readonly HashSet<string> read = new(StringComparer.Ordinal);

    private string owner = string.Empty; // the function around the code being read, as a trace names it
    private string? type; // the type whose member the code stands in
    private string? impl; // the interface of the `impl` block it stands in
    private bool template;
    private bool inTest;
    private bool inTopLevel;
    private IReadOnlySet<string>? around; // of the function declared inside a block that is being read; null outside one
    private int count;

    private InnerFunctions(IReadOnlyDictionary<string, string> taken) => this.taken = taken;

    /// <summary>What a block, a loop, an arm or a lambda binds, and the functions a block declares, each with its name in the tree.</summary>
    private sealed record Scope(IReadOnlySet<string> Names, IReadOnlyDictionary<string, string> Functions);

    /// <summary>The program with each function declared inside a block beside the declaration that holds the block.</summary>
    /// <param name="program">What the parser read.</param>
    /// <param name="taken">J7: the name that a template wrote, by the one an expansion took for it.</param>
    /// <param name="diagnostics">What names such a function as its block writes it.</param>
    public static ProgramSyntax Lift(ProgramSyntax program, IReadOnlyDictionary<string, string> taken, DiagnosticBag diagnostics)
    {
        var pass = new InnerFunctions(taken);
        var statements = pass.All(program.Statements);
        var keywords = program.Keywords.Select(k => pass.Template(k)).ToList();
        if (pass.count == 0)
        {
            return program;
        }

        diagnostics.Shown = Shown;
        // `Tops` keeps the statements as the file has them, of which `Reach` reads what each declares, its blocks' functions in it
        return program with { Statements = [.. statements, .. pass.lifted], Keywords = keywords, ReadInside = pass.read };
    }

    /// <summary>A text of the compiler: each such name as its block writes it.</summary>
    public static string Shown(string text) => Rewritten(text, (_, name, _) => name);

    /// <summary>A text as a running program shows it: each such name with the function around it, <c>F.G</c>.</summary>
    public static string Traced(string text) => Rewritten(text, (owner, name, _) => $"{owner}.{name}");

    /// <summary>A name as a symbol of the module has it, its number between two of the texts that <c>Shown</c> in <c>runtime/linux</c> drops with what stands between them.</summary>
    public static string InSymbol(string text) => Rewritten(text, (owner, name, number) => $"{owner}.{name}u+0001{number}u+0001");

    private static string Rewritten(string text, Func<string, string, string, string> write)
    {
        for (var start = text.IndexOf(Mark, StringComparison.Ordinal); start >= 0; start = text.IndexOf(Mark, start))
        {
            var name = text.IndexOf(Mark, start + 1);
            var number = name < 0 ? -1 : text.IndexOf(Mark, name + 1);
            var end = number < 0 ? -1 : text.IndexOf(Mark, number + 1);
            if (end < 0)
            {
                break;
            }

            var written = write(text[(start + 1)..name], text[(name + 1)..number], text[(number + 1)..end]);
            text = text[..start] + written + text[(end + 1)..];
            start += written.Length;
        }

        return text;
    }

    // ---- the declarations of a file ------------------------------------------------------------------

    private List<Statement> All(IReadOnlyList<Statement> program)
    {
        var top = new Scope(Bindings(program.Where(Checker.IsTopLevelCode)).ToHashSet(StringComparer.Ordinal), new Dictionary<string, string>());
        var statements = new List<Statement>();
        foreach (var s in program)
        {
            statements.Add(Declaration(s, top));
            statements.AddRange(lifted);
            lifted.Clear();
        }

        return statements;
    }

    private Statement Declaration(Statement s, Scope top)
    {
        switch (s)
        {
            case FunctionDeclaration f:
                return Inside(f.Name, null, f.TypeParameters, Names(f.Parameters), f);
            case TestDeclaration t:
                inTest = true;
                var test = Inside($"test {t.Written}", null, [], Names(t.Parameters ?? []), t);
                inTest = false;
                return test;
            case TypeDeclaration t:
                var before = count;
                var name = t.Kind == TypeDeclarationKind.ImplBlock ? (t.Target as NamedType)?.Name ?? t.Name : t.Name;
                impl = t.Kind == TypeDeclarationKind.ImplBlock ? (t.Bases[0].Type as NamedType)?.Name : null;
                var made = (TypeDeclaration)Inside(name, name, t.TypeParameters, [], t);
                var members = t.Members?.Select(m => m switch
                {
                    FunctionDeclaration f => Inside($"{name}.{f.Name}", name, [.. t.TypeParameters, .. f.TypeParameters], Names(f.Parameters), f),
                    ConstructorDeclaration c => Inside(name, name, t.TypeParameters, Names(c.Parameters), c),
                    _ => Inside(name, name, t.TypeParameters, [], m),
                }).ToList();
                impl = null;
                return count == before ? t : made with { Members = members };
            case RunValueDeclaration r:
                return Inside(r.Declaration.Name, null, [], [], r);
            case CacheDeclaration c:
                return Inside(c.Name, null, [], [], c);
            case UseStatement or ExternBlock:
                return s;
            case VariableDeclaration v when !Checker.IsTopLevelCode(v):
                return Inside(v.Name, null, [], [], v);
            default:
                scopes.Add(top);
                inTopLevel = true;
                var code = Inside("main", null, [], [], s);
                inTopLevel = false;
                scopes.RemoveAt(scopes.Count - 1);
                return code;
        }
    }

    /// <summary>J7: a keyword whose template declares a function, which the checker reads where the template is declared, as it reads the template.</summary>
    private KeywordDeclaration Template(KeywordDeclaration keyword)
    {
        template = true;
        var before = count;
        var slots = Parser.Slots(keyword.Pattern).ToLookup(s => s.Kind == KeywordSlotKind.Type, s => s.Name);
        var types = slots[true].Select(name => new TypeParameter(keyword.Line, name, [])).ToList(); // J5: a type slot, which a use fills
        var made = keyword with
        {
            Template = (Block)Inside(keyword.Word, null, types, slots[false], keyword.Template),
            Omissions = [.. keyword.Omissions.Select(o => o with { Template = (Block)Inside(keyword.Word, null, types, slots[false], o.Template) })],
        };
        template = false;
        return count == before ? keyword : made;
    }

    /// <summary>A declaration or a statement of the file without the functions its blocks declare; the node itself where they declare none.</summary>
    private Statement Inside(string name, string? of, IEnumerable<TypeParameter> parameters, IEnumerable<string> bound, Statement s)
    {
        (owner, type) = (name, of);
        typeParameters.AddRange(parameters);
        var before = count;
        var made = Under(bound, () => SyntaxCopy.CopyWhole(s, this));
        typeParameters.Clear();
        return count == before ? s : made;
    }

    // ---- the scopes of its code ----------------------------------------------------------------------

    public Block Block(Block b, Func<Statement, Statement> copy)
    {
        var functions = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var f in b.Statements.OfType<FunctionDeclaration>())
        {
            if (!functions.ContainsKey(f.Name)) // F12: the overloads of one name share the name in the tree
            {
                functions.Add(f.Name, string.Create(CultureInfo.InvariantCulture, $"{Mark}{owner}{Mark}{Written(f.Name)}{Mark}{++count}{Mark}"));
            }
        }

        scopes.Add(new Scope(Bindings(b.Statements).ToHashSet(StringComparer.Ordinal), functions));
        typeSlots.AddRange(b.TypeSlots.Select(name => new TypeParameter(b.Line, name, [])));
        var statements = new List<Statement>();
        foreach (var s in b.Statements)
        {
            if (s is FunctionDeclaration f)
            {
                Lift(f, functions[f.Name]);
            }
            else
            {
                statements.Add(copy(s));
            }
        }

        scopes.RemoveAt(scopes.Count - 1);
        typeSlots.RemoveRange(typeSlots.Count - b.TypeSlots.Count, b.TypeSlots.Count);
        return b with { Statements = statements };
    }

    private void Lift(FunctionDeclaration f, string name)
    {
        var place = new InnerPlace(
            f.Name,
            type,
            scopes.SelectMany(s => s.Names).ToHashSet(StringComparer.Ordinal),
            Met(f.Name),
            Names(typeParameters).ToHashSet(StringComparer.Ordinal),
            f.TypeParameters.Count,
            template) { Impl = impl, InTest = inTest, InTopLevel = inTopLevel, OfUse = !template && Written(f.Name) != f.Name, Number = ++count };
        var outside = (owner, around, typeParameters.Count);
        owner = $"{owner}.{Written(f.Name)}";
        around = place.Around;
        typeParameters.AddRange(f.TypeParameters);
        var made = (FunctionDeclaration)Under(Names(f.Parameters), () => SyntaxCopy.CopyWhole(f, this));
        typeParameters.RemoveRange(outside.Count, typeParameters.Count - outside.Count);
        (owner, around) = (outside.owner, outside.around);

        // T19: the type parameters around it stand after its own, and a call of it gives them those of the code that calls it; J5: so do the type
        // slots of the use whose template declares it
        var given = typeParameters.Concat(taken.ContainsKey(f.Name) ? typeSlots : []).Where(p => f.TypeParameters.All(own => own.Name != p.Name)).Select(p => p with { Default = null });
        lifted.Add(made with { Name = name, TypeParameters = [.. made.TypeParameters, .. given], Inner = place });
    }

    /// <summary>V9: what the code around the innermost block has under <paramref name="name"/>; a variable of that block takes the function's name in the tree, and is the error itself.</summary>
    private string? Met(string name) =>
        scopes.SkipLast(1).Any(s => s.Functions.ContainsKey(name)) ? "a function"
        : scopes.SkipLast(1).Any(s => s.Names.Contains(name)) ? "a variable"
        : typeParameters.Any(p => p.Name == name) ? "a type parameter"
        : null;

    public T Under<T>(IEnumerable<string?> names, Func<T> copy)
    {
        scopes.Add(new Scope(names.OfType<string>().ToHashSet(StringComparer.Ordinal), new Dictionary<string, string>()));
        var made = copy();
        scopes.RemoveAt(scopes.Count - 1);
        return made;
    }

    public string Bound(string name) => Function(name) ?? name;

    public Expression? Read(NameExpression n)
    {
        if (around?.Contains(n.Name) ?? false)
        {
            read.Add(n.Name);
        }

        return Function(n.Name) is { } function ? n with { Name = function } : null;
    }

    /// <summary>The name in the tree of the function that <paramref name="name"/> means here, null where no block around the code declares one.</summary>
    private string? Function(string name)
    {
        for (var i = scopes.Count - 1; i >= 0; i--)
        {
            if (scopes[i].Functions.TryGetValue(name, out var function))
            {
                return function;
            }
        }

        return null;
    }

    private static IEnumerable<string> Names(IReadOnlyList<Parameter> parameters) => parameters.Select(p => p.Name);

    private static IEnumerable<string> Names(IEnumerable<TypeParameter> parameters) => parameters.Select(p => p.Name);

    private string Written(string name) => taken.GetValueOrDefault(name, name);

    /// <summary>The names that statements beside one another bind for the block they stand in, those of a <c>parallel</c> block among them (Z2).</summary>
    private static IEnumerable<string> Bindings(IEnumerable<Statement> statements) => statements.SelectMany(s => s switch
    {
        VariableDeclaration v => [v.Name],
        AssignOrDeclare { Value: not BinaryExpression { Compound: true } } a => [a.Name], // M12: a `+=` declares nothing
        Block { Parallel: true } p => Bindings(p.Statements),
        _ => Enumerable.Empty<string>(),
    });
}
