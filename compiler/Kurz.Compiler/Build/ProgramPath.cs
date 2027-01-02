using System.Text;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;

namespace Kurz.Compiler.Build;

/// <summary> The program a command line names (F10; design record, section 2): one file, or a folder that holds <c>project.kz</c>, whose
/// <c>.kz</c> files, those of the folders inside it among them, are one program. <paramref name="Path"/> is the path as it was typed, empty for
/// the current folder where the command line names none, and a file is named by it, a <c>/</c> and its path from the folder,
/// <c>shop/users.kz</c> and <c>shop/text/words.kz</c>, or by that path alone where it is empty.
/// </summary>
public sealed record ProgramPath(string Path, bool Folder)
{
    /// <summary>The file that makes a folder a program.</summary>
    public const string ProjectFile = "project.kz";

    private const string Extension = ".kz";

    /// <summary>The name the folder's files go by in place of its path, <c>shop</c> in a folder of case files for <c>cases/shop</c> (Y13); null where the path names them.</summary>
    public string? Shown { get; init; }

    /// <summary>
    /// What <paramref name="named"/> names: a folder; <c>project.kz</c>, which stands for its folder and is no program of its own; or a
    /// file. Where it is null, the current folder if it holds <c>project.kz</c>, as cargo and <c>dotnet</c> take it, and else null, with no
    /// search in the folders around it.
    /// </summary>
    public static ProgramPath? Of(string? named)
    {
        if (named is null)
        {
            return File.Exists(ProjectFile) ? new ProgramPath(string.Empty, true) : null;
        }

        return Directory.Exists(named) ? new ProgramPath(named, true)
            : IsProjectFile(System.IO.Path.GetFileName(named)) ? new ProgramPath(System.IO.Path.TrimEndingDirectorySeparator(named[..^ProjectFile.Length]), true) // as typed, where `GetDirectoryName` writes `/` as `\` on Windows
            : new ProgramPath(named, false);
    }

    /// <summary>The program's name in what the command writes about it as a whole: the path as typed, and <c>.</c> for the current folder.</summary>
    public string Name => Path.Length == 0 ? "." : Path;

    /// <summary>The executable a build makes where the command line names none: beside the file, or in the folder and named after it, without a <c>.kz</c> at its end, as a file's is.</summary>
    public string Executable => ExecutableFor(OperatingSystem.IsWindows());

    /// <summary><see cref="Executable"/> of a build for another machine, with <c>.exe</c> at its end where <paramref name="windows"/> holds.</summary>
    internal string ExecutableFor(bool windows)
    {
        if (!Folder)
        {
            return Builder.ExecutableBeside(Path, windows);
        }

        var name = System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(Name)));
        name = name.EndsWith(Extension, StringComparison.Ordinal) ? name[..^Extension.Length] : name; // `x.kz/x.kz` would be a file of the program at its next build
        return System.IO.Path.Combine(Path, (name.Length == 0 ? "program" : name) + (windows ? ".exe" : string.Empty));
    }

    /// <summary>The files the program is read from, <c>project.kz</c> first in a folder, then its <see cref="Sources()"/>.</summary>
    public IReadOnlyList<string> Files() => Folder ? [.. Sources().Prepend(ProjectFile).Select(In)] : [Path];

    /// <summary>
    /// The sources of a folder's program by their paths from it, <c>text/words.kz</c>, in the order of those paths by code point (section 4). A
    /// folder inside it that holds a <c>project.kz</c> is another project, with what is inside that one (F10), and a name that starts with a dot
    /// is an editor's copy or a tool's folder. A folder that is a link is not followed, since one can lead back to where it stands.
    /// </summary>
    private IReadOnlyList<string> Sources()
    {
        var found = new List<string>();
        var open = new Stack<string>([string.Empty]);
        while (open.TryPop(out var folder))
        {
            var names = new List<string>();
            foreach (var entry in new DirectoryInfo(folder.Length == 0 ? Name : In(folder)).EnumerateFileSystemInfos())
            {
                var name = folder.Length == 0 ? entry.Name : $"{folder}/{entry.Name}";
                if (entry is not DirectoryInfo)
                {
                    names.Add(name);
                }
                else if (!entry.Name.StartsWith('.') && entry.LinkTarget is null)
                {
                    open.Push(name);
                }
            }

            if (folder.Length > 0 && names.Exists(n => IsProjectFile(n[(folder.Length + 1)..])))
            {
                names.Clear();
                while (open.TryPeek(out var inside) && inside.StartsWith(folder + "/", StringComparison.Ordinal))
                {
                    open.Pop();
                }
            }

            found.AddRange(names);
        }

        return Sources(found);
    }

    /// <summary>The sources of a folder's program among <paramref name="files"/>, the paths of files from it, in their order: none of another project inside it, and not <see cref="ProjectFile"/>.</summary>
    internal static IReadOnlyList<string> Sources(IReadOnlyCollection<string> files)
    {
        var projects = files.Where(f => IsProjectFile(NameIn(f)) && FolderIn(f).Length > 0).Select(f => FolderIn(f) + "/").ToList();
        var names = files.Where(f => f.EndsWith(Extension, StringComparison.Ordinal) && !f.Split('/').Any(n => n.StartsWith('.'))
            && !IsProjectFile(NameIn(f)) && !projects.Exists(p => f.StartsWith(p, StringComparison.Ordinal))).ToList();
        names.Sort((a, b) => Encoding.UTF8.GetBytes(a).AsSpan().SequenceCompareTo(Encoding.UTF8.GetBytes(b))); // UTF-8 keeps the order of the code points
        return names;
    }

    private static string NameIn(string path) => path[(path.LastIndexOf('/') + 1)..];

    /// <summary>F10: the folder of a source by its path from the program's, <c>a/util</c> of <c>a/util/trim.kz</c>, empty for a file of that folder itself.</summary>
    internal static string FolderIn(string path) => path[..Math.Max(path.LastIndexOf('/'), 0)];

    /// <summary>Y23: the folder of the program, the one that holds the file where it is one.</summary>
    internal string Home => System.IO.Path.GetFullPath(Folder ? Name : System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path)) ?? Name);

    /// <summary>Whether the program is read from the file <paramref name="name"/> of its folder.</summary>
    internal bool Reads(string name)
    {
        if (!Folder)
        {
            return Same(name, System.IO.Path.GetFileName(Path));
        }

        for (var folder = FolderIn(name); folder.Length > 0; folder = FolderIn(folder))
        {
            if (File.Exists(In($"{folder}/{ProjectFile}")))
            {
                return false; // a file of another project
            }
        }

        return IsProjectFile(name) || Sources([name]).Count > 0;
    }

    /// <summary>
    /// Y23: whether <paramref name="path"/>, from the folder of the program with <c>/</c> between its names, is a file beside the program's own
    /// that a test can read: none of a name that starts with a dot, no copy an editor keeps, <c>users.kz~</c>, and not what <c>kurz build</c>
    /// makes there.
    /// </summary>
    internal bool HasBeside(string path)
    {
        var built = System.IO.Path.GetFileName(Executable);
        return !path.Split('/').Any(n => n.StartsWith('.')) && !path.EndsWith('~') && !Reads(path) && !Same(path, built) && !Same(path, System.IO.Path.ChangeExtension(built, ".pdb"));
    }

    /// <summary>S43, Y23: the folders outside that the <c>project.kz</c> names as it stands now, none where it cannot be read.</summary>
    internal IReadOnlyList<OutsideFolder> Outside()
    {
        try
        {
            return Folder && SourceText.FromBytes(ProjectFile, File.ReadAllBytes(In(ProjectFile)), out _) is { } project && LinesOf(project, Home, out _) is { } lines ? lines.Outside : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Y23: whether a run sees a change of the file at <paramref name="path"/> in a folder outside: none of a name that starts with a dot, and no copy an editor keeps.</summary>
    internal static bool SeenOutside(string path) => !path.Split('/').Any(n => n.StartsWith('.')) && !path.EndsWith('~');

    private static bool Same(string a, string b) => string.Equals(a, b, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    /// <summary>Whether <paramref name="output"/> is a file the program is read from, which no build writes over; a folder that cannot be listed is <see cref="Read"/>'s failure.</summary>
    public bool Holds(string output)
    {
        try
        {
            return Files().Any(f => Command.SamePath(f, output));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Whether a file so named is the one <see cref="ProjectFile"/> finds: without regard to case on Windows, as <see cref="Command.SamePath"/> compares.</summary>
    private static bool IsProjectFile(string name) => Same(name, ProjectFile);

    /// <summary>What the file <paramref name="name"/> of the folder is named by, and for a program of one file its path as typed.</summary>
    internal string In(string name) => !Folder ? Path : Path.Length == 0 ? name : Path.EndsWith('/') || (OperatingSystem.IsWindows() && Path.EndsWith('\\')) ? Path + name : $"{Path}/{name}";

    /// <summary>
    /// The program's text, or null with the failure written: every file that cannot be read or is no text named, a folder without
    /// <c>project.kz</c> or without a file beside it, and a line of <c>project.kz</c> that the build does not read, <c>not supported</c>,
    /// so that nothing written there is passed over in silence. The build reads the lines <c>allow raw</c>, <c>allow native</c> and
    /// <c>allow keywords</c>, the grants of the program's own files (R7, R16, J10), and <c>embed "../pages" as "pages"</c>, the name of a folder outside (S43).
    /// </summary>
    public SourceText? Read(TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(error);
        if (!Folder)
        {
            return ReadFile(Path, error);
        }

        IReadOnlyList<string> sources;
        try
        {
            if (!File.Exists(In(ProjectFile)))
            {
                error.Write($"error: no {ProjectFile} in the folder\n  note: {Name} holds no {ProjectFile}\n  help: name a .kz file, or put a {ProjectFile} in the folder, whose .kz files are then one program\n");
                return null;
            }

            sources = Sources();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            error.Write($"error: the folder cannot be read\n  note: {e.Message}\n  help: name a folder that can be read\n");
            return null;
        }

        var read = sources.Prepend(ProjectFile).Select(f => ReadFile(In(f), error, Shown is null ? null : $"{Shown}/{f}")?.In(FolderIn(f))).ToList();
        if (read.Contains(null))
        {
            return null;
        }

        if (LinesOf(read[0]!, Home, out var refused) is not { } lines)
        {
            error.Write(refused!.At(read[0]!) + "\n");
            return null;
        }

        if (read.Count == 1)
        {
            error.Write($"error: no source in the folder\n  note: {Name} holds no .kz file beside {ProjectFile}\n  help: put the program's files in the folder\n");
            return null;
        }

        return SourceText.FromFiles(Shown ?? Name, read.Skip(1).Select(f => f!).ToList(), lines.Grants, read[0]!.Text, lines.Outside);
    }

    /// <summary>What the lines of a folder's <c>project.kz</c> give its program: the grants (R7, R16, J10), one written twice being one, and the folders outside that have a name (S43).</summary>
    internal sealed record Lines(IReadOnlyList<string> Grants, IReadOnlyList<OutsideFolder> Outside);

    /// <summary>
    /// F10: the lines of the <c>project.kz</c> of the folder <paramref name="home"/>, each a grant or the name of a folder outside, null where it has one that
    /// the build does not read or that names no such folder, the first of which <paramref name="refused"/> tells.
    /// </summary>
    internal static Lines? LinesOf(SourceText project, string home, out Diagnostic? refused)
    {
        refused = null;
        var written = new DiagnosticBag(); // what is no token is as unread as what is one
        var grants = new List<string>();
        var outside = new List<OutsideFolder>();
        foreach (var line in new Lexer(project, written).Lex().Where(t => t.Kind is not (TokenKind.Newline or TokenKind.EndOfFile)).GroupBy(t => t.Line).Select(l => l.ToList()))
        {
            if (line is [{ Kind: TokenKind.Name, Text: "allow" }, { Kind: TokenKind.Name or TokenKind.Keyword, Text: "raw" or "native" or "keywords" } grant])
            {
                if (!grants.Contains(grant.Text))
                {
                    grants.Add(grant.Text);
                }
            }
            else if (line is [{ Kind: TokenKind.Name, Text: "embed" }, { } path, { Text: "as" }, { } name] && Literal(path) is { } at && Literal(name) is { } called)
            {
                try
                {
                    if (outside.Exists(o => o.Name == called))
                    {
                        throw new Embeds.RefusedException($"a line above it gives the name `{Folders.Quoted(called)}`");
                    }

                    outside.Add(new OutsideFolder(called, Embeds.Outside(home, at, called)));
                }
                catch (Embeds.RefusedException e)
                {
                    refused = Diagnostic.Error(ErrorIds.NotEmbedded, line[0].Line, $"`{Folders.Quoted(at)}` is not taken in: {e.Message} (S43)");
                    return null;
                }
            }
            else
            {
                refused = Diagnostic.NotSupported(line[0].Line, $"a line of `{ProjectFile}`: the build reads `allow raw`, `allow native`, `allow keywords` and `embed \"folder\" as \"name\"` alone (F10)");
                return null;
            }
        }

        return new Lines(grants, outside);

        static string? Literal(Token t) => t is { Kind: TokenKind.StringLiteral, Value: StringLiteralValue { Parts: var parts } } && parts.All(p => p is TextPart)
            ? string.Concat(parts.OfType<TextPart>().Select(p => p.Text))
            : null;
    }

    /// <summary>The source at the path, named <paramref name="shown"/> or by the path, or null where it cannot be read or is no text, with the failure written.</summary>
    private static SourceText? ReadFile(string path, TextWriter error, string? shown = null)
    {
        using var timed = Timings.In(Phase.Read);
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            error.Write($"error: the source cannot be read\n  note: {e.Message}\n  help: name a Kurz source file that can be read\n");
            return null;
        }

        var source = SourceText.FromBytes(shown ?? path, bytes, out var invalid);
        if (source is null)
        {
            error.Write(invalid!.At(shown ?? path) + "\n");
        }

        return source?.From(path);
    }
}
