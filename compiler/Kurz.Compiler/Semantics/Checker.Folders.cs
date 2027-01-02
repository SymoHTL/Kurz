using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary>
/// F9, F10: what the checker asks of a project's folders once <see cref="Folders"/> has given each name its folder: which folder a line stands
/// in, and what of another folder is visible there.
/// </summary>
public sealed partial class Checker
{
    private static readonly HashSet<string> NoNames = [];

    /// <summary>F9: the types of a project with folders that are for the files of their own folder alone; empty for any other program.</summary>
    private readonly HashSet<TypeDeclaration> hiddenTypes = new(ReferenceEqualityComparer.Instance);

    /// <summary>Y9: whether the program holds the types that a test puts for others, which the code that names the others then names in every folder.</summary>
    private bool swapped;

    private void HideTypes(ProgramSyntax program)
    {
        if (!swapped && source?.Files.Any(f => f.Folder.Length > 0) == true)
        {
            hiddenTypes.UnionWith(program.Statements.OfType<TypeDeclaration>()
                .Where(t => !t.Modifiers.HasFlag(Modifiers.Pub) && !DataType.NamesRow(t.Name))); // Q7, issue K1413: the rows of a query have a type without a name, in each folder
        }
    }

    /// <summary> F9: a value of a type without <c>pub</c> stands in no other folder, whatever gives it: a function or a field of a type that is <c>pub</c> may name such a type, and the error stands where another
    /// folder would get the value, as Rust has it since its RFC 2145. A copy of a generic function holds the types of its caller, which its own folder need not see (<see cref="Brought"/>).
    /// </summary>
    private Typed SeenHere(Expression e, Typed typed)
    {
        // J7: a template's own code sees what the keyword's file does, the project's own folder, and the values that the use gave it
        if (hiddenTypes.Count == 0 || typed.IsError || HiddenIn(typed.Type, FolderAt(e.Line), brought: null) is not { } hidden
            || (CurrentCopy() is { } copy && (hidden = HiddenIn(typed.Type, FolderAt(e.Line), Brought(copy))!) is null)
            || (IsOfQuery(e) && QueriedFolders.Contains(Folders.Of(hidden.Name))))
        {
            return typed;
        }

        var by = e switch
        {
            CallExpression { Callee: NameExpression n } => $"`{n.Name}`",
            CallExpression { Callee: MemberAccess m } => $"`{m.Member}`",
            MemberAccess m => $"`{m.Member}`",
            _ => "this",
        };
        var of = Folders.Of(hidden.Name);
        Add(Diagnostic.Error(ErrorIds.NotVisible, e.Line, $"a `{hidden.Name}` is for the files of {(of.Length == 0 ? "the project's own folder" : $"the folder `{of}`")} alone, and {by} gives one (F9, F10)"));
        return Typed.Error;
    }

    /// <summary>Q10: the folders that declare a table, whose cursors and state the statements of a query name, wherever the query stands.</summary>
    private HashSet<string> QueriedFolders => queriedFolders ??= [.. dataDeclared.Where(d => QueriedField(d) is not null).Select(d => Folders.Of(d.Name))];

    private HashSet<string>? queriedFolders;

    /// <summary>
    /// Q10: whether the checker wrote the expression for a query over a table: a read or a call that says so, what stands on a name of the writer's own,
    /// which no program can write, and what is made of one. What a program writes itself of such a type is refused where it gets the value.
    /// </summary>
    private static bool IsOfQuery(Expression e) => e switch
    {
        NameExpression n => n.Name.Contains('$'),
        MemberAccess m => m.OfQuery || IsOfQuery(m.Target),
        CallExpression c => c.OfQuery || IsOfQuery(c.Callee),
        ConditionalExpression c => IsOfQuery(c.Then) && IsOfQuery(c.Else),
        ElseExpression x => IsOfQuery(x.Call),
        LambdaExpression l => l.Parameters.Any(p => p.Name.Contains('$')),
        KeywordExpression k => k.Query, // its clauses are read inside it
        _ => false,
    };

    /// <summary>
    /// The type in <paramref name="type"/>, itself among what it is made of, that the files of <paramref name="folder"/> do not see; null where they
    /// see each, or where a copy has it from its caller (<paramref name="brought"/>).
    /// </summary>
    private TypeDeclaration? HiddenIn(KurzType type, string folder, HashSet<TypeDeclaration>? brought)
    {
        var (declaration, parts) = MadeOf(type);
        return declaration is not null && hiddenTypes.Contains(declaration) && Folders.Of(declaration.Name) != folder && brought?.Contains(declaration) != true
            && (slotsAroundUses.Count == 0 || Folders.Of(declaration.Name).Length > 0) ? declaration
            : parts.Select(t => HiddenIn(t, folder, brought)).FirstOrDefault(t => t is not null);
    }

    /// <summary>A type's declaration, null where it has none, and the types that its text holds.</summary>
    private static (TypeDeclaration? Declaration, IEnumerable<KurzType> Parts) MadeOf(KurzType type) => type switch
    {
        DataType d => (d.Symbol.Declaration, d.TypeArguments),
        ClassType c => (c.Symbol.Declaration, Types.ClassArguments(c.Symbol)),
        ActorType a => (a.Symbol.Declaration, Types.ClassArguments(a.Symbol)),
        WeakRefType w => (null, [w.Target]),
        InterfaceType i => (i.Symbol.Declaration, []),
        EnumType e => (e.Symbol.Declaration, []),
        FlagsType f => (f.Symbol.Declaration, []),
        UnionType { Named: { } named } => (named.Declaration, []),
        UnionType u => (null, Types.NonNull(u) is { } one ? [one] : []), // a value of several cases, what a crash holds among them (U46), is of no hidden type before a case is taken out of it
        ConditionalType c => (null, [c.Case]),
        ListType l => (null, [l.Element]),
        ParallelViewType v => (null, [v.Element]),
        MapType m => (null, [m.Key, m.Value]),
        FunctionType f => (null, f.Parameters.Append(f.Result)),
        PointerType p => (null, [p.Pointee]),
        _ => (null, []),
    };

    /// <summary>
    /// The types that a copy of a generic function holds for its caller: its type arguments, those of the copies around it, and what the fields of
    /// each are, which it reads one by one (T33). A type of another folder that none of them leads to, the copy has from a call of its own.
    /// </summary>
    private static HashSet<TypeDeclaration> Brought(Copy copy)
    {
        if (copy.Brought is { } known)
        {
            return known;
        }

        var found = new HashSet<TypeDeclaration>(ReferenceEqualityComparer.Instance);
        for (var c = copy; c is not null; c = c.Outer)
        {
            foreach (var type in c.Map.Values)
            {
                Walk(type);
            }
        }

        return copy.Brought = found;

        void Walk(KurzType type)
        {
            var (declaration, parts) = MadeOf(type);
            foreach (var part in parts)
            {
                Walk(part);
            }

            if (declaration is null || !found.Add(declaration))
            {
                return;
            }

            foreach (var field in type switch { DataType d => d.Symbol.Fields, ClassType c => c.Symbol.Fields, _ => [] })
            {
                Walk(field.Type);
            }

            foreach (var part in type is UnionType { Named: not null } u ? u.Cases : [])
            {
                Walk(part);
            }
        }
    }

    /// <summary>The declaration of a type this checker read, by its name, null where it read none so named.</summary>
    internal TypeDeclaration? DeclarationOf(string name) =>
        dataTypes.GetValueOrDefault(name)?.Declaration ?? classes.GetValueOrDefault(name)?.Declaration ?? interfaces.GetValueOrDefault(name)?.Declaration;

    /// <summary>The folder of the project that holds a line, empty for the project's own and in a program of one file.</summary>
    private string FolderAt(int line) => Folders.Key(source?.FolderOf(line) ?? string.Empty);

    /// <summary>The folder of the code being checked; the top-level code stands in the project's own.</summary>
    private string FolderHere => frame.IsTopLevel ? string.Empty : FolderAt(frame.Line);

    /// <summary>F16: the names that the variables of the top-level code take from a function at <paramref name="line"/>: from none in a folder inside the project, which does not see that code (F10).</summary>
    private HashSet<string> ReservedAt(int line) => FolderAt(line).Length == 0 ? reservedTopLevel : NoNames;

    /// <summary>F9: the functions of one name that a call at <paramref name="line"/> can mean: another folder's with <c>pub</c> alone, beside which it may declare one without.</summary>
    private List<FunctionSymbol> VisibleAt(List<FunctionSymbol> candidates, string name, int line) =>
        Folders.Of(name) is { Length: > 0 } of && of != FolderAt(line) ? candidates.Where(f => f.Declaration?.Modifiers.HasFlag(Modifiers.Pub) != false).ToList() : candidates;
}
