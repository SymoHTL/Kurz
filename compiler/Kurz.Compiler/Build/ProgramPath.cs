using System.Text;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;

namespace Kurz.Compiler.Build;

/// <summary>
/// The program a command line names (F10; design record, section 2, the owner, 2026-12-23, issue 904, comment 7985405154, "Folder with
/// project.kz"): one file, or a folder that holds <c>project.kz</c>, whose own <c>.kz</c> files are one program. <paramref name="Path"/> is
/// the path as it was typed, empty for the current folder where the command line names none, and a file of the folder is named by it, a
/// <c>/</c> and its own name, <c>shop/users.kz</c>, or by its own name alone where the path is empty.
/// </summary>
public sealed record ProgramPath(string Path, bool Folder)
{
    /// <summary>The file that makes a folder a program.</summary>
    public const string ProjectFile = "project.kz";

    private const string Extension = ".kz";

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
    public string Executable
    {
        get
        {
            if (!Folder)
            {
                return Builder.ExecutableBeside(Path);
            }

            var name = System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(Name)));
            name = name.EndsWith(Extension, StringComparison.Ordinal) ? name[..^Extension.Length] : name; // `x.kz/x.kz` would be a file of the program at its next build
            return System.IO.Path.Combine(Path, (name.Length == 0 ? "program" : name) + (OperatingSystem.IsWindows() ? ".exe" : string.Empty));
        }
    }

    /// <summary>
    /// The files the program is read from, <c>project.kz</c> first in a folder, then its own <c>.kz</c> files in the order of their names by
    /// code point (section 4): none of a folder inside it, another namespace, and none whose name starts with a dot, an editor's copy.
    /// </summary>
    public IReadOnlyList<string> Files()
    {
        if (!Folder)
        {
            return [Path];
        }

        var names = Directory.EnumerateFiles(Name).Select(f => System.IO.Path.GetFileName(f)!)
            .Where(n => n.EndsWith(Extension, StringComparison.Ordinal) && !n.StartsWith('.') && !IsProjectFile(n)).ToList();
        names.Sort((a, b) => Encoding.UTF8.GetBytes(a).AsSpan().SequenceCompareTo(Encoding.UTF8.GetBytes(b))); // UTF-8 keeps the order of the code points
        return [.. names.Prepend(ProjectFile).Select(In)];
    }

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
    private static bool IsProjectFile(string name) => string.Equals(name, ProjectFile, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private string In(string name) => Path.Length == 0 ? name : Path.EndsWith('/') || (OperatingSystem.IsWindows() && Path.EndsWith('\\')) ? Path + name : $"{Path}/{name}";

    /// <summary>
    /// The program's text, or null with the failure written: every file that cannot be read or is no text named, a folder without
    /// <c>project.kz</c> or without a file beside it, and a line of <c>project.kz</c>, which the build does not read, <c>not supported</c>,
    /// so that nothing written there is passed over in silence.
    /// </summary>
    public SourceText? Read(TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(error);
        if (!Folder)
        {
            return ReadFile(Path, error);
        }

        IReadOnlyList<string> files;
        try
        {
            if (!File.Exists(In(ProjectFile)))
            {
                error.Write($"error: no {ProjectFile} in the folder\n  note: {Name} holds no {ProjectFile}\n  help: name a .kz file, or put a {ProjectFile} in the folder, whose .kz files are then one program\n");
                return null;
            }

            files = Files();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            error.Write($"error: the folder cannot be read\n  note: {e.Message}\n  help: name a folder that can be read\n");
            return null;
        }

        var read = files.Select(f => ReadFile(f, error)).ToList();
        if (read.Contains(null))
        {
            return null;
        }

        var written = new DiagnosticBag(); // what is no token is as unread as what is one
        if (new Lexer(read[0]!, written).Lex().FirstOrDefault(t => t.Kind is not (TokenKind.Newline or TokenKind.EndOfFile)) is { } first)
        {
            error.Write(Diagnostic.NotSupported(first.Line, $"a line of `{ProjectFile}`: the build reads nothing of the file but that the folder holds it (F10)").At(read[0]!) + "\n");
            return null;
        }

        if (read.Count == 1)
        {
            error.Write($"error: no source in the folder\n  note: {Name} holds no .kz file beside {ProjectFile}\n  help: put the program's files in the folder\n");
            return null;
        }

        return SourceText.FromFiles(Name, read.Skip(1).Select(f => f!).ToList());
    }

    /// <summary>The source at the path, or null where it cannot be read or is no text, with the failure written.</summary>
    private static SourceText? ReadFile(string path, TextWriter error)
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

        var source = SourceText.FromBytes(path, bytes, out var invalid);
        if (source is null)
        {
            error.Write(invalid!.At(path) + "\n");
        }

        return source;
    }
}
