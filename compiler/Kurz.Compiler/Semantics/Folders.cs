using System.Globalization;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;

namespace Kurz.Compiler.Semantics;

/// <summary>
/// F10: the folders of a project as namespaces (record section 8, issue 47). A name that a folder inside the project declares at the top of
/// a file becomes one name of the whole program here, <c>a/util::Trim</c>, and so does each name of the program that means it: in the files
/// of the folder the bare name, <c>Trim</c>, and in a file that says <c>use a/util</c> the qualified one, <c>util.Trim</c>, and for a type the
/// bare one too. What the checker and the emitter read is then one program whose names are apart, as if it stood in one folder, and a text
/// for a person reads a name back (<see cref="Shown"/>, <see cref="Bare"/>). A name of the project's own folder stays as it is.
///
/// The pass knows no scope of a variable, and needs none: no variable, parameter or loop takes the name of a function or a type (V9), so a
/// name that the folder declares means that declaration wherever it stands, but in a type with a member of that name, which hides it (K7).
/// Where a variable takes such a name, both the variable and its uses get the declaration's, and the checker says <c>redeclared</c> to it.
/// </summary>
internal sealed class Folders
{
    /// <summary>
    /// What stands between a folder's path and a name it declares, written <c>::</c> in the comments: a character that no name and no text of a program
    /// holds, since a message can quote what a program says, <c>"a::b"</c> among it, and the name of a <c>test</c> block is one of a function too.
    /// </summary>
    public const string Mark = "\u0001";

    private const string AttributeEnd = "Attribute";

    internal static readonly HashSet<string> EveryFile = new(Checker.NamesEveryFileSees, StringComparer.Ordinal);

    private readonly SourceText source;
    private readonly DiagnosticBag diagnostics;
    private readonly Func<string, TypeDeclaration?> library;
    private readonly Dictionary<string, Dictionary<string, Top>> tops = new(StringComparer.Ordinal);
    private readonly Dictionary<SourcePart, Dictionary<string, UseStatement>> usesOf = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<TypeDeclaration, HashSet<string>> members = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<TypeDeclaration> written = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<(string Id, int Line, string Message)> reported = [];
    private HashSet<string> ofC = []; // the names that the program's blocks of C functions declare, one for the whole package each (R16)

    // the file whose text is being read: its folder, and the folder behind each name of its `use` lines
    private string folder = string.Empty;
    private Dictionary<string, UseStatement> uses = new(StringComparer.Ordinal);

    // the declaration being read: the names of the members of its type, which hide a name of the folder there (K7), its type parameters, and
    // every name that it binds itself, which means the variable and no name of another folder
    private HashSet<string> hiding = [];
    private HashSet<string> typeParameters = [];
    private bool ofTemplate; // whether the name being read is one that a template wrote, whose errors stand where the keyword is declared (E1)
    private readonly HashSet<string> variables = new(StringComparer.Ordinal);
    private readonly HashSet<string> topVariables = new(StringComparer.Ordinal);

    private Folders(SourceText source, DiagnosticBag diagnostics, Func<string, TypeDeclaration?> library)
    {
        this.source = source;
        this.diagnostics = diagnostics;
        this.library = library;
    }

    private enum TopKind
    {
        Function,
        Type,
        State,
        Cache,
        RunValue,
    }

    /// <summary>What a folder declares under one name; <paramref name="Pub"/> where a declaration of it is, a function's overload among several.</summary>
    private sealed record Top(TopKind Kind, bool Pub, int Line, TypeDeclaration? Type);

    /// <summary>The program with each name of an inner folder's as one of the whole program; itself where a project has no inner folder and no <c>use</c> line.</summary>
    /// <param name="program">What the parser read.</param>
    /// <param name="source">Its text, which names the folder of each line.</param>
    /// <param name="diagnostics">Where the errors of F9 and F10 go: a program that has one is read no further.</param>
    /// <param name="library">The declaration of a type of <c>std/</c> that every file sees, by its name, whose members a type that derives from it has.</param>
    public static ProgramSyntax Resolve(ProgramSyntax program, SourceText source, DiagnosticBag diagnostics, Func<string, TypeDeclaration?> library)
    {
        if (source.Files.All(f => f.Folder.Length == 0) && !program.Statements.Any(s => s is UseStatement))
        {
            return program;
        }

        var inner = diagnostics.Shown; // F20: what names a function declared inside a block
        diagnostics.Shown = text => ShownBy(program, source)(inner?.Invoke(text) ?? text);
        return new Folders(source, diagnostics, library).Read(program);
    }

    /// <summary>What a text of the compiler shows of the names of <paramref name="program"/> (<see cref="Shown"/>).</summary>
    internal static Func<string, string> ShownBy(ProgramSyntax program, SourceText source) => text => Shown(text, program, source);

    /// <summary>The folder a name of the whole program was declared in, empty for the project's own folder.</summary>
    public static string Of(string name)
    {
        var mark = name.IndexOf(Mark, StringComparison.Ordinal);
        return mark < 0 ? string.Empty : name[..mark];
    }

    /// <summary>
    /// A text as a running program shows it: each name without its folder, <c>Word</c> for <c>a/util::Word</c>, and a function declared inside a
    /// block with the function around it, <c>F.G</c> (F20).
    /// </summary>
    public static string Bare(string text) => InnerFunctions.Traced(Rewritten(text, (_, name) => name));

    /// <summary>
    /// A text whose value a message quotes, where <see cref="Mark"/> would read as a folder's and <see cref="InnerFunctions.Mark"/> as the name of a function
    /// declared inside a block: each stands there as a source writes it, <c>\u0001</c> and <c>\u0003</c>.
    /// </summary>
    public static string Quoted(string text) => text.Replace(Mark, "\\u0001", StringComparison.Ordinal).Replace(InnerFunctions.Mark.ToString(), "\\u0003", StringComparison.Ordinal);

    /// <summary>A name as a symbol of the module has it, the folder between two of the texts that <c>Shown</c> in <c>runtime/linux</c> drops with what stands between them.</summary>
    public static string InSymbol(string text) => InnerFunctions.InSymbol(Rewritten(text, (folder, name) => $"u+0001{folder}u+0001{name}"));

    /// <summary>
    /// A text of the compiler: a name without its folder, and with the folder's last name before it, <c>util.Word</c>, where the project declares
    /// the name a second time, in another folder or in its own; the folder's whole path, <c>a/util.Word</c>, where the last names are the same.
    /// </summary>
    private static string Shown(string text, ProgramSyntax program, SourceText source) => Rewritten(text, (folder, name) =>
    {
        var homes = program.Statements.SelectMany(s => Names(s).Where(n => n.Name == name)).Select(n => source.FolderOf(n.Line)).Distinct().ToList();
        var home = homes.Find(h => Key(h) == folder) ?? folder;
        return homes.Count < 2 ? name : $"{(homes.Count(h => Last(h) == Last(home)) > 1 ? home : Last(home))}.{name}";
    });

    private static string Rewritten(string text, Func<string, string, string> write)
    {
        for (var mark = text.IndexOf(Mark, StringComparison.Ordinal); mark >= 0; mark = text.IndexOf(Mark, mark, StringComparison.Ordinal))
        {
            var start = mark;
            while (start > 0 && (IsNamePart(text[start - 1]) || text[start - 1] == '/'))
            {
                start--;
            }

            var end = mark + Mark.Length;
            while (end < text.Length && IsNamePart(text[end]))
            {
                end++;
            }

            var written = write(text[start..mark], text[(mark + Mark.Length)..end]);
            text = text[..start] + written + text[end..];
            mark = start + written.Length;
        }

        return text;
    }

    /// <summary>A function <c>Value</c> with no body whose result is the type that the checker writes so, a type of a folder among its names, which no program can write.</summary>
    public static FunctionDeclaration Function(string type)
    {
        var word = "Folder";
        while (type.Contains(word, StringComparison.Ordinal))
        {
            word += "Of"; // a name that the text does not hold
        }

        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        var written = Rewritten(type, (folder, name) =>
        {
            var stands = string.Create(CultureInfo.InvariantCulture, $"{word}{names.Count}");
            names.Add(stands, folder + Mark + name);
            return stands;
        });
        var read = (FunctionDeclaration)Parser.Parse(SourceText.FromString("value", $"{written} Value() {{\n}}\n"), new DiagnosticBag()).Statements[0];
        return names.Count == 0 ? read : (FunctionDeclaration)SyntaxCopy.CopyWhole(read, (_, _) => null, Back, (name, _) => name);

        TypeSyntax? Back(TypeSyntax t) => t is NamedType n && names.TryGetValue(n.Name, out var name) ? SyntaxCopy.CopyType(n with { Name = name }, (_, _) => null, Back) : null;
    }

    private static bool IsNamePart(char c) => char.IsLetterOrDigit(c) || c == '_';

    private static string Last(string path) => path[(path.LastIndexOf('/') + 1)..];

    private static string Qualified(string folder, string name) => folder.Length == 0 ? name : Key(folder) + Mark + name;

    /// <summary>A folder's path as it stands before <see cref="Mark"/>: one with a character that no name has, <c>my-notes</c>, which no <c>use</c> can write, has its number there.</summary>
    public static string Key(string path) => string.Concat(path.Select(c => IsNamePart(c) || c == '/' ? c.ToString() : string.Create(CultureInfo.InvariantCulture, $"_x{(int)c:X}_")));

    /// <summary>The names a statement at the top of a file declares for the files of its folder.</summary>
    private static IEnumerable<(string Name, int Line, Top Top)> Names(Statement s)
    {
        switch (s)
        {
            case FunctionDeclaration { Inner: null } f:
                yield return (f.Name, f.Line, new Top(TopKind.Function, f.Modifiers.HasFlag(Modifiers.Pub), f.Line, null));
                break;
            case TypeDeclaration { Kind: not TypeDeclarationKind.ImplBlock } t:
                yield return (t.Name, t.Line, new Top(TopKind.Type, t.Modifiers.HasFlag(Modifiers.Pub), t.Line, t));
                break;
            case VariableDeclaration v when Checker.IsState(v):
                yield return (v.Name, v.Line, new Top(TopKind.State, true, v.Line, null)); // its whole project reaches it, inside `raw` (R13)
                break;
            case CacheDeclaration c:
                yield return (c.Name, c.Line, new Top(TopKind.Cache, false, c.Line, null));
                break;
            case RunValueDeclaration r:
                yield return (r.Declaration.Name, r.Line, new Top(TopKind.RunValue, false, r.Line, null));
                break;
            default:
                break;
        }
    }

    private ProgramSyntax Read(ProgramSyntax program)
    {
        foreach (var path in source.Files.Select(f => f.Folder).Prepend(string.Empty)) // the project's own folder too, which can hold `project.kz` alone
        {
            tops.TryAdd(path, new Dictionary<string, Top>(StringComparer.Ordinal));
        }

        ofC = program.Statements.OfType<ExternBlock>().SelectMany(e => e.Functions).Select(f => f.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var (name, line, top) in program.Statements.SelectMany(Names))
        {
            if (DataType.NamesRow(name))
            {
                continue; // Q7, issue K1413: the type of a query's rows is declared once for the whole program, whose file selects its fields first, and is no folder's
            }

            var own = tops[source.FolderOf(line)];
            if (own.TryGetValue(name, out var earlier))
            {
                own[name] = earlier with { Pub = earlier.Pub || top.Pub }; // an overload, or a second declaration, which is the checker's to refuse
            }
            else if (!EveryFile.Contains(name)) // the name stays as it is, and the checker says of it what it says in the project's own folder (V9, W1)
            {
                own.Add(name, top);
            }
        }

        written.UnionWith(program.Statements.OfType<TypeDeclaration>());
        foreach (var keyword in program.Keywords.Where(k => source.FolderOf(k.Line).Length > 0))
        {
            NotSupported(keyword.Line, $"the keyword `{keyword.Word}` in a folder inside the project (F10, J1)");
        }

        var byFile = program.Statements.ToLookup(s => source.PartOf(s.Line));
        foreach (var file in source.Files)
        {
            usesOf[file] = Uses(file, byFile[file].OfType<UseStatement>()); // of every file first, since the base of a type's base can stand in another one
        }

        foreach (var file in source.Files.Where(f => f.Folder.Length == 0))
        {
            Collect(byFile[file]);
        }

        var statements = new List<Statement>();
        foreach (var file in source.Files)
        {
            (folder, uses) = (file.Folder, usesOf[file]);
            var starts = false;
            foreach (var s in byFile[file].Where(s => s is not UseStatement))
            {
                if (folder.Length > 0 && Checker.IsTopLevelCode(s))
                {
                    if (starts)
                    {
                        continue; // F5: once for a file, at its first statement
                    }

                    starts = true;
                    Report(ErrorIds.SecondTopLevel, s.Line, $"the program starts in the project's own folder, and `{folder}` is one inside it: move this statement there, or into a function (F5, F10)");
                    continue;
                }

                statements.Add(folder.Length == 0 && uses.Count == 0 && program.Keywords.Count == 0 ? s : Whole(s));
            }
        }

        return program with { Statements = statements, Keywords = [.. program.Keywords.Select(Template)] };
    }

    /// <summary>F10, J2: a keyword whose template, checked where it is declared, names what its file sees of the folders it uses.</summary>
    private KeywordDeclaration Template(KeywordDeclaration keyword)
    {
        (folder, uses) = (source.FolderOf(keyword.Line), usesOf[source.PartOf(keyword.Line)]);
        return keyword with { Template = (Block)Declaration(keyword.Template, [], []) };
    }

    /// <summary>
    /// J7, F10: what a name reads that the template of a keyword of another file wrote (<see cref="Parser.SeenFrom"/>): what it is in the
    /// keyword's file, whatever the names around the use are.
    /// </summary>
    private T Seen<T>(string name, Func<string, T> read)
    {
        var at = name.IndexOf(Parser.SeenFrom, StringComparison.Ordinal);
        if (at < 0)
        {
            return read(name);
        }

        var end = at + 1;
        while (end < name.Length && char.IsAsciiDigit(name[end]))
        {
            end++;
        }

        var line = int.Parse(name.AsSpan(at + 1, end - at - 1), CultureInfo.InvariantCulture);
        var around = (folder, uses, hiding, typeParameters);
        (folder, uses, hiding, typeParameters) = (source.FolderOf(line), usesOf[source.PartOf(line)], [], []);
        ofTemplate = true;
        var found = read(name[..at] + name[end..]);
        (folder, uses, hiding, typeParameters) = around;
        ofTemplate = false;
        return found;
    }

    /// <summary>The variables of the outermost level of the top-level code, which every statement after them reads by their names (V10).</summary>
    private void Collect(IEnumerable<Statement> code)
    {
        foreach (var s in code)
        {
            switch (s)
            {
                case VariableDeclaration v when Checker.IsTopLevelCode(v):
                    topVariables.Add(v.Name);
                    break;
                case AssignOrDeclare a:
                    topVariables.Add(a.Name);
                    break;
                case RunValueDeclaration r:
                    topVariables.Add(r.Declaration.Name);
                    break;
                case Block { Parallel: true } p:
                    Collect(p.Statements);
                    break;
                default:
                    break;
            }
        }
    }

    /// <summary>F10: the folder behind each name that the <c>use</c> lines of a file bring in; for a sample of documentation those of its file too (Y19), before which its own go.</summary>
    private Dictionary<string, UseStatement> Uses(SourcePart file, IEnumerable<UseStatement> lines)
    {
        var read = new Dictionary<string, UseStatement>(StringComparer.Ordinal);
        foreach (var use in lines)
        {
            if (!tops.ContainsKey(use.Target))
            {
                Report(ErrorIds.UnknownName, use.Line, source.Folder
                    ? $"the project has no folder `{use.Target}` with a file of its own: a `use` names one by its path from the folder of `project.kz` (F10, V10)"
                    : $"a file built alone has no folder `{use.Target}`: a folder that holds `project.kz` is a program with folders inside it (F10, V10)");
            }
            else if (read.TryGetValue(use.Qualifier, out var earlier))
            {
                Report(ErrorIds.Redeclared, use.Line, $"`{use.Qualifier}` is `{earlier.Target}` already, by the `use` at {source.Lined(earlier.Line)}: write `use {use.Target} as ...` (F10, V9)");
            }
            else if (tops[file.Folder].TryGetValue(use.Qualifier, out var top))
            {
                Report(ErrorIds.Redeclared, use.Line, $"`{use.Qualifier}` is {A(top.Kind)} at {source.Lined(top.Line)} already: write `use {use.Target} as ...` (F10, V9)");
            }
            else if (EveryFile.Contains(use.Qualifier))
            {
                Report(ErrorIds.Redeclared, use.Line, $"`{use.Qualifier}` is a name that every file sees: write `use {use.Target} as ...` (F10, V9)");
            }
            else
            {
                read.Add(use.Qualifier, use);
            }
        }

        if (source.HomeOf(file) is var home && !ReferenceEquals(home, file))
        {
            foreach (var (qualifier, use) in usesOf[home])
            {
                read.TryAdd(qualifier, use);
            }
        }

        return read;
    }

    private static string A(TopKind kind) => kind switch
    {
        TopKind.Function => "a function",
        TopKind.Type => "a type",
        TopKind.State => "a state outside of a function",
        TopKind.Cache => "a cache",
        _ => "a value for the run",
    };

    // ---- a declaration, and the names in it ---------------------------------------------------------

    private Statement Whole(Statement s)
    {
        switch (s)
        {
            case FunctionDeclaration { Inner: { } place } f:
                var made = (FunctionDeclaration)Declaration(f, place.Type is { } of && tops[folder].GetValueOrDefault(of)?.Type is { } around ? MembersOf(around) : [], f.TypeParameters);
                return made with { Inner = place with { Name = Bound(place.Name, f.Line), Type = place.Type is null ? null : Declared(place.Type), Impl = place.Impl is null ? null : Declared(place.Impl) } };
            case FunctionDeclaration f:
                return (Declaration(f, [], f.TypeParameters) as FunctionDeclaration)! with { Name = Declared(f.Name) };
            case TypeDeclaration t:
                var inside = t.Kind == TypeDeclarationKind.ImplBlock ? new HashSet<string>([.. MembersOf(t), .. MembersOf(t.Target)]) : MembersOf(t);
                var own = (TypeDeclaration)Declaration(t, inside, t.TypeParameters) with { Name = Declared(t.Name) };
                return own with
                {
                    PrimaryConstructor = own.PrimaryConstructor?.Select(p => p with { Attributes = [.. p.Attributes.Select(Attribute)] }).ToList(),
                    CaseAttributes = own.CaseAttributes?.Select(all => all.Select(Attribute).ToList()).ToList(),
                    Values = own.Values.Select(v => v with { Attributes = [.. v.Attributes.Select(Attribute)] }).ToList(),
                    Members = t.Members?.Select(m => Member(m, t, inside)).ToList(),
                };
            default:
                return Declaration(s, [], []);
        }
    }

    private Statement Member(Statement m, TypeDeclaration t, HashSet<string> inside) => m switch
    {
        FunctionDeclaration f => Declaration(f, inside, [.. t.TypeParameters, .. f.TypeParameters]),
        ConstructorDeclaration c => (ConstructorDeclaration)Declaration(c, inside, t.TypeParameters) with { Name = c.Name == t.Name ? Declared(c.Name) : c.Name },
        _ => Declaration(m, inside, t.TypeParameters),
    };

    /// <summary>Reads a declaration under <paramref name="parameters"/>, inside a type with the members <paramref name="inside"/>.</summary>
    private Statement Declaration(Statement s, HashSet<string> inside, IReadOnlyList<TypeParameter> parameters)
    {
        (hiding, typeParameters) = (inside, parameters.Select(p => p.Name).ToHashSet(StringComparer.Ordinal));
        variables.Clear();
        if (Checker.IsTopLevelCode(s))
        {
            variables.UnionWith(topVariables);
        }

        SyntaxCopy.CopyWhole(s, (_, _) => null, _ => null, (name, _) =>
        {
            variables.Add(name);
            return name;
        });
        return SyntaxCopy.CopyWhole(s, Value, Type, Bound);
    }

    /// <summary>A name that the folder declares at the top, as the whole program has it.</summary>
    private string Declared(string name) => tops[folder].ContainsKey(name) ? Qualified(folder, name) : name;

    /// <summary>The names of a type's members, and those of its bases that it sees (K7, F9).</summary>
    private HashSet<string> MembersOf(TypeDeclaration t)
    {
        if (members.TryGetValue(t, out var known))
        {
            return known;
        }

        members[t] = known = NamesIn(t, _ => true).ToHashSet(StringComparer.Ordinal);
        Inherit(t, source.FolderOf(t.Line), known, new HashSet<TypeDeclaration>(ReferenceEqualityComparer.Instance) { t });
        return known;
    }

    /// <summary>
    /// The names that the bases of <paramref name="t"/> give a type of the folder <paramref name="home"/>, each base's by its own place, however far up it stands:
    /// all of a base of that folder, one without <c>pub</c> among them, which the checker finds in the class as in a program of one file and says
    /// <c>not-visible</c> to, and of another folder's what it shows there, <c>pub</c> or <c>prot</c> (F9). A name with an overload that is shown is one.
    /// </summary>
    private void Inherit(TypeDeclaration t, string home, HashSet<string> known, HashSet<TypeDeclaration> met)
    {
        foreach (var n in t.Bases.Select(b => b.Type).OfType<NamedType>())
        {
            if ((IsOwn(t) ? DeclarationOf(n.Name, n.Line) : library(n.Name)) is { } of && met.Add(of)) // met: a base that names the type itself (`base-cycle`)
            {
                var whole = of.Kind == TypeDeclarationKind.Interface || (IsOwn(of) && source.FolderOf(of.Line) == home);
                known.UnionWith(NamesIn(of, whole ? _ => true : m => (m & (Modifiers.Pub | Modifiers.Prot)) != 0));
                Inherit(of, home, known, met);
            }
        }
    }

    /// <summary>Whether a declaration is one of the program's, and none of <c>std/</c>, whose lines are no lines of the program.</summary>
    private bool IsOwn(TypeDeclaration t) => written.Contains(t);

    /// <summary>The names of the members that a type's own declaration has, of those with modifiers that <paramref name="seen"/> takes; a field between the parentheses is every one's (D14).</summary>
    private static IEnumerable<string> NamesIn(TypeDeclaration t, Func<Modifiers, bool> seen) => [
        .. t.PrimaryConstructor?.Select(p => p.Name) ?? [],
        .. (t.Members ?? []).OfType<FunctionDeclaration>().Where(f => seen(f.Modifiers)).Select(f => f.Name),
        .. (t.Members ?? []).OfType<FieldDeclaration>().Where(d => seen(d.Modifiers)).Select(d => d.Name)];

    private HashSet<string> MembersOf(TypeSyntax? type) => type is NamedType n && DeclarationOf(n.Name, n.Line) is { } t ? MembersOf(t) : [];

    /// <summary>The declaration behind the name of a base, as the file of <paramref name="line"/> has it; null where it names none, which is reported where the base is read.</summary>
    private TypeDeclaration? DeclarationOf(string name, int line)
    {
        var (home, there) = (source.FolderOf(line), usesOf[source.PartOf(line)]);
        var dot = name.IndexOf('.', StringComparison.Ordinal);
        if (dot > 0)
        {
            return there.TryGetValue(name[..dot], out var use) ? tops[use.Target].GetValueOrDefault(name[(dot + 1)..])?.Type : null;
        }

        return tops[home].TryGetValue(name, out var own) ? own.Type
            : EveryFile.Contains(name) ? library(name)
            : there.Values.Select(u => tops[u.Target].GetValueOrDefault(name)).FirstOrDefault(t => t is { Kind: TopKind.Type, Pub: true })?.Type;
    }

    /// <summary>A name that a variable, a parameter or a type parameter takes, or that the use of a cache writes.</summary>
    private string Bound(string name, int line)
    {
        if (hiding.Contains(name))
        {
            return name; // a field that the parentheses after a type's name declare, or a variable the checker refuses (V9)
        }

        if (tops[folder].ContainsKey(name))
        {
            return Qualified(folder, name);
        }

        if (uses.TryGetValue(name, out var use))
        {
            Report(ErrorIds.Redeclared, line, $"`{name}` is the folder `{use.Target}`, which the file uses: give one of the two another name (F10, V9)");
        }
        else if (uses.Values.FirstOrDefault(u => tops[u.Target].TryGetValue(name, out var t) && t is { Kind: TopKind.Type, Pub: true }) is { } used)
        {
            Report(ErrorIds.Redeclared, line, $"`{name}` is a type of the folder `{used.Target}`, which the file uses: give the variable another name (F10, V9)");
        }
        else if (!EveryFile.Contains(name) && OfProject(name) is { } top)
        {
            NotSupported(line, $"a variable of the folder `{folder}` with the name of {A(top.Kind)} of the project's own folder, `{name}` (F10)");
        }

        return name;
    }

    private Expression? Value(Expression e, Func<Expression, Expression> copy)
    {
        switch (e)
        {
            case NameExpression n when !hiding.Contains(n.Name):
                return Same(n, Seen(n.Name, name => Named(name, n.Line, type: false)));
            case NameExpression n when Hidden(n.Name) is { } type:
                return Same(n, n.Name) with { AsType = type }; // K7: a member has the name, and what it hides counts where the member's type is that type
            case MemberAccess { Target: NameExpression q, Conditional: false } m
                when Seen(q.Name, name => IsFolder(name, type: false) ? Reached(uses[name], m.Member, m.Line, type: false) : null) is { } reached:
                return Same(e, reached);
            default:
                return null;
        }
    }

    /// <summary>The type that a member of the type around the place hides by its name, where the whole program calls that type by another name than the file does.</summary>
    private string? Hidden(string name) =>
        tops[folder].TryGetValue(name, out var own) ? own.Kind == TopKind.Type && folder.Length > 0 ? Qualified(folder, name) : null
            : !EveryFile.Contains(name) && uses.Values.Where(u => tops[u.Target].TryGetValue(name, out var t) && t is { Kind: TopKind.Type, Pub: true }).DistinctBy(u => u.Target).ToList() is [var one] ? Qualified(one.Target, name) : null;

    private static NameExpression Same(Expression e, string name)
    {
        var copy = new NameExpression(e.Line, name) { At = e.At };
        copy.ComesFrom(e);
        return copy;
    }

    /// <summary>Whether a name before a <c>.</c> is one of the file's <c>use</c> lines: in a value a member of the type goes first (K7), and where a type stands no member has a say.</summary>
    private bool IsFolder(string name, bool type) => uses.ContainsKey(name) && (type || !hiding.Contains(name)) && !typeParameters.Contains(name);

    private TypeSyntax? Type(TypeSyntax t) => t is NamedType n ? SyntaxCopy.CopyType(n with { Name = Seen(n.Name, name => TypeName(name, n.Line)) }, Value, Type) : null;

    /// <summary>The name of a type, with a folder before it, <c>util.User</c>, or an enum's value behind it, <c>Mode.Loud</c>, or both.</summary>
    private string TypeName(string name, int line)
    {
        var dot = name.IndexOf('.', StringComparison.Ordinal);
        if (dot < 0)
        {
            return Named(name, line, type: true);
        }

        var (head, rest) = (name[..dot], name[(dot + 1)..]);
        if (!IsFolder(head, type: true))
        {
            return $"{Named(head, line, type: true)}.{rest}";
        }

        dot = rest.IndexOf('.', StringComparison.Ordinal);
        return Reached(uses[head], dot < 0 ? rest : rest[..dot], line, type: true) + (dot < 0 ? string.Empty : rest[dot..]);
    }

    /// <summary>D25: an attribute, which the type <c>KeyAttribute</c> declares and <c>[Key]</c> names.</summary>
    private AttributeSyntax Attribute(AttributeSyntax a)
    {
        var name = TypeName(a.Name + AttributeEnd, a.Line);
        return a with { Name = name[..^AttributeEnd.Length] };
    }

    /// <summary>A bare name as the whole program has it: the folder's own, one that every file sees, or a type of a folder that the file uses.</summary>
    private string Named(string name, int line, bool type)
    {
        if (tops[folder].ContainsKey(name))
        {
            return Qualified(folder, name);
        }

        if (EveryFile.Contains(name) || (type ? typeParameters : variables).Contains(name))
        {
            return name;
        }

        var there = uses.Values.Where(u => tops[u.Target].TryGetValue(name, out var t) && t.Kind == TopKind.Type).ToList();
        var seen = there.Where(u => tops[u.Target][name].Pub).DistinctBy(u => u.Target).ToList();
        if (seen.Count == 1)
        {
            return Qualified(seen[0].Target, name);
        }

        if (seen.Count > 1)
        {
            Report(ErrorIds.AmbiguousName, line, $"`{name}` is a type of {string.Join(" and of ", seen.Select(u => $"`{u.Target}`"))}: write {string.Join(" or ", seen.Select(u => $"`{u.Qualifier}.{name}`"))} (F10)");
        }
        else if (there.Count > 0)
        {
            Hidden(name, there[0].Target, line);
        }
        else if (OfProject(name) is { } top)
        {
            Report(ErrorIds.UnknownName, line, $"`{name}` is {A(top.Kind)} of the project's own folder, which has no name that `{folder}` could use: what both need goes into a folder (F10, V10)");
        }
        else if (!type && uses.Values.Where(u => tops[u.Target].TryGetValue(name, out var t) && t.Pub).DistinctBy(u => u.Target).ToList() is { Count: > 0 } behind)
        {
            Report(ErrorIds.UnknownName, line, $"`{name}` is {string.Join(" and ", behind.Select(u => $"{A(tops[u.Target][name].Kind)} of the folder `{u.Target}`"))}: write {string.Join(" or ", behind.Select(u => $"`{u.Qualifier}.{name}`"))} (F10, V10)");
        }

        return name;
    }

    /// <summary>
    /// What the project's own folder declares under a name that a file of another folder writes; null for the name of a C function too, which is
    /// <c>redeclared</c> where the checker takes the names of the blocks in, whether or not it is called (R16).
    /// </summary>
    private Top? OfProject(string name) => folder.Length > 0 && !ofC.Contains(name) ? tops[string.Empty].GetValueOrDefault(name) : null;

    /// <summary>What a file reaches through a folder's name, <c>util.Trim</c>.</summary>
    private string Reached(UseStatement use, string name, int line, bool type)
    {
        if (!tops[use.Target].TryGetValue(name, out var top) || (type && top.Kind != TopKind.Type))
        {
            Report(ErrorIds.UnknownName, line, $"the folder `{use.Target}` has no {(type ? "type" : "declaration")} `{name}` (F10, V10)");
            return name;
        }

        if (!top.Pub)
        {
            Hidden(name, use.Target, line);
        }

        return Qualified(use.Target, name);
    }

    private void Hidden(string name, string of, int line) =>
        Report(ErrorIds.NotVisible, line, $"`{name}` is for the files of the folder `{of}` alone: write `pub` before it, or do without it (F9, F10)");

    private void Report(string id, int line, string message)
    {
        if (!ofTemplate && reported.Add((id, line, message)))
        {
            diagnostics.Error(id, line, message);
        }
    }

    private void NotSupported(int line, string construct)
    {
        if (!ofTemplate && reported.Add((string.Empty, line, construct)))
        {
            diagnostics.Add(Diagnostic.NotSupported(line, construct));
        }
    }
}
