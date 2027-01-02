using System.Text;

namespace Kurz.Compiler.Text;

/// <summary>S43: a folder outside of a program's own that a line of its <c>project.kz</c> names, <c>embed "../../std" as "std"</c>: the name, and the full path of the folder.</summary>
public sealed record OutsideFolder(string Name, string Path);

/// <summary> S43: the files a program takes into its executable, <c>File.Embed</c>, <c>File.EmbedText</c> and <c>Directory.Embed</c>, read once for
/// the program's text, however often a call names them and however often the checker reads the program. A path is a literal of names with <c>/</c>
/// between them, from the folder of the file that writes the call, or from the current folder for a program that is no file's, as <c>kurz exec</c> has
/// it; it leads nowhere but into that folder and the ones inside it: <c>..</c>, a path from the root and a link on the way are refused, so that no
/// code of a package takes a file of the person who builds into a program that is given out (section 12). The one way out is a folder that a line of
/// <c>project.kz</c> gives a name (<see cref="Outside"/>). It is the one place that decides that.
/// </summary>
internal sealed class Embeds(SourceText source)
{
    /// <summary>What a path is refused for, the end of the message of <c>not-embedded</c>.</summary>
    internal sealed class RefusedException(string why) : Exception(why);

    private readonly Dictionary<(string From, string Path), string> found = [];
    private readonly Dictionary<string, byte[]> files = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<(string Path, byte[] Bytes)>> folders = new(StringComparer.Ordinal);

    /// <summary>The bytes of the file at <paramref name="path"/>, which a call on <paramref name="line"/> names.</summary>
    /// <exception cref="RefusedException">Where no file inside the folder stands there.</exception>
    public byte[] File(int line, string path)
    {
        var full = Reached(line, path);
        if (Directory.Exists(full))
        {
            throw new RefusedException("it is a folder, which `Directory.Embed` takes");
        }

        return Bytes(full, null);
    }

    /// <summary>The bytes of the file at <paramref name="path"/> as a text (<see cref="File"/>), every byte as it is, a byte-order mark and a line break of two bytes too.</summary>
    /// <exception cref="RefusedException">Where no file inside the folder stands there, or one that is no UTF-8.</exception>
    public string Text(int line, string path)
    {
        var bytes = File(line, path);
        try
        {
            return SourceText.Strict.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            throw new RefusedException($"line {SourceText.LineOfFirstBadByte(bytes)} of it holds a byte that is no UTF-8, and `File.Embed` takes any bytes");
        }
    }

    /// <summary>
    /// The files in the folder at <paramref name="path"/> and in the folders inside it, each by its path in there, in the order of those
    /// paths' bytes. A name that begins with a dot is left out, a folder of such a name with all it holds, as Go leaves it out: <c>.env</c> and
    /// <c>.git</c> stand there unseen (assumed).
    /// </summary>
    /// <exception cref="RefusedException">Where no folder inside the folder stands there, or one that holds a link.</exception>
    public IReadOnlyList<(string Path, byte[] Bytes)> Folder(int line, string path)
    {
        var full = Reached(line, path);
        if (!Directory.Exists(full))
        {
            throw new RefusedException("it is a file, which `File.Embed` takes");
        }

        if (!folders.TryGetValue(full, out var held))
        {
            var found = new List<(string Path, byte[] Bytes)>();
            Gather(full, string.Empty, found);
            found.Sort((a, b) => Encoding.UTF8.GetBytes(a.Path).AsSpan().SequenceCompareTo(Encoding.UTF8.GetBytes(b.Path)));
            folders.Add(full, held = found);
        }

        return held;
    }

    private void Gather(string folder, string inside, List<(string Path, byte[] Bytes)> found)
    {
        foreach (var entry in Entries(folder, inside.Length == 0 ? null : inside))
        {
            var path = inside + entry.Name;
            if (entry.Name.StartsWith('.'))
            {
                continue;
            }

            if (entry.LinkTarget is not null)
            {
                throw new RefusedException($"`{path}` in it is a link, and only a file or a folder itself is taken in");
            }

            if (entry is DirectoryInfo)
            {
                Gather(entry.FullName, path + "/", found);
            }
            else
            {
                found.Add((path, Bytes(entry.FullName, path)));
            }
        }
    }

    /// <summary>
    /// The full path that <paramref name="path"/> names, whose every name stands in its folder as it is written, a letter's case too, so that
    /// a program that builds on Windows builds on Linux (assumed), and is no link.
    /// </summary>
    private string Reached(int line, string path)
    {
        var from = source.HomeOf(source.PartOf(line)).Path is { } file ? Path.GetDirectoryName(Path.GetFullPath(file))! : Directory.GetCurrentDirectory();
        var asked = (from, path);
        if (found.TryGetValue(asked, out var known))
        {
            return known;
        }

        var names = path.Split('/');
        if (names.Any(n => n is "" or "." or "..") || path.AsSpan().IndexOfAny('\\', ':', '\0') >= 0)
        {
            throw new RefusedException("a path stays in the folder of this file, written as names with `/` between them, without `.`, `..`, `\\`, `:` or a `/` in front");
        }

        var named = source.Outside.FirstOrDefault(o => o.Name == names[0]);
        if (named is not null && Entries(from, null).Any(e => string.Equals(e.Name, named.Name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new RefusedException($"`{named.Name}` stands in the folder of this file, and a line of `project.kz` gives a folder outside that name");
        }

        from = named?.Path ?? from;
        for (var i = named is null ? 0 : 1; i < names.Length; i++)
        {
            var before = string.Join('/', names.Take(i));
            var entries = Entries(from, i == 0 ? null : before);
            var entry = entries.FirstOrDefault(e => e.Name == names[i]);
            if (entry is null)
            {
                var other = entries.FirstOrDefault(e => string.Equals(e.Name, names[i], StringComparison.OrdinalIgnoreCase));
                throw new RefusedException($"{(i == 0 ? "the folder of this file" : $"`{before}`")} holds no `{names[i]}`{(other is null ? string.Empty : $", but `{other.Name}`")}");
            }

            if (entry.LinkTarget is not null)
            {
                throw new RefusedException($"`{string.Join('/', names.Take(i + 1))}` is a link, and only a file or a folder itself is taken in");
            }

            if (i + 1 < names.Length && entry is not DirectoryInfo)
            {
                throw new RefusedException($"`{string.Join('/', names.Take(i + 1))}` is no folder");
            }

            from = entry.FullName;
        }

        found.Add(asked, from);
        return from;
    }

    /// <summary>
    /// S43: the full path of the folder that the line <c>embed "<paramref name="path"/>" as "<paramref name="name"/>"</c> of the
    /// <c>project.kz</c> in <paramref name="home"/> names: names with <c>/</c> between them from there, <c>..</c> at the front
    /// alone (assumed), each as it stands in its folder and no link. The name is one a path begins with and no entry of the program's folder has.
    /// </summary>
    /// <exception cref="RefusedException">Where no such folder stands there, or the name is none.</exception>
    internal static string Outside(string home, string path, string name)
    {
        if (name.Length == 0 || name[0] == '.' || name.AsSpan().IndexOfAny("/\\:\0") >= 0)
        {
            throw new RefusedException("the name behind `as` is one name that a path begins with, without `/`, `\\`, `:` or a `.` in front");
        }

        var names = path.Split('/');
        var up = names.TakeWhile(n => n == "..").Count();
        if (names.Skip(up).Any(n => n is "" or "." or "..") || path.AsSpan().IndexOfAny('\\', ':', '\0') >= 0)
        {
            throw new RefusedException("the path of a folder is written as names with `/` between them, `..` at its front alone, without `.`, `\\`, `:` or a `/` in front");
        }

        if (Entries(home, null).Any(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new RefusedException($"`{name}` stands in the folder of the program, and the line gives the name to a folder outside");
        }

        var from = new DirectoryInfo(home).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? home;
        for (var i = 0; i < names.Length; i++)
        {
            var shown = string.Join('/', names.Take(i + 1));
            if (i < up)
            {
                from = Path.GetDirectoryName(from) ?? from; // the folder around the root is the root
                continue;
            }

            var entries = Entries(from, i == 0 ? null : string.Join('/', names.Take(i)));
            var entry = entries.FirstOrDefault(e => e.Name == names[i]);
            if (entry is null)
            {
                var other = entries.FirstOrDefault(e => string.Equals(e.Name, names[i], StringComparison.OrdinalIgnoreCase));
                throw new RefusedException($"{(i == 0 ? "the folder of the program" : $"`{string.Join('/', names.Take(i))}`")} holds no `{names[i]}`{(other is null ? string.Empty : $", but `{other.Name}`")}");
            }

            if (entry.LinkTarget is not null)
            {
                throw new RefusedException($"`{shown}` is a link, and only a folder itself is taken in");
            }

            from = entry is DirectoryInfo ? entry.FullName : throw new RefusedException($"`{shown}` is no folder");
        }

        return from;
    }

    private static FileSystemInfo[] Entries(string folder, string? named)
    {
        try
        {
            return new DirectoryInfo(folder).GetFileSystemInfos();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new RefusedException($"{(named is null ? "the folder" : $"`{named.TrimEnd('/')}`")} cannot be read");
        }
    }

    /// <summary>The bytes of a file, whose path inside an embedded folder is <paramref name="inside"/>, null for one a call names itself.</summary>
    private byte[] Bytes(string full, string? inside)
    {
        if (files.TryGetValue(full, out var held))
        {
            return held;
        }

        var it = inside is null ? "it" : $"`{inside}` in it";
        try
        {
            var length = new FileInfo(full).Length;
            if (length > Array.MaxLength)
            {
                throw new RefusedException($"{it} is of more bytes than a list holds");
            }

            // a pipe and a device show as a file of no bytes, and a read of them waits
            held = length == 0 ? [] : System.IO.File.ReadAllBytes(full);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new RefusedException($"{it} cannot be read");
        }

        files.Add(full, held);
        return held;
    }
}
