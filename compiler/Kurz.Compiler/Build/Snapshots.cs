using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;

namespace Kurz.Compiler.Build;

/// <summary>
/// Y20: a <c>check snapshot(value)</c> of the build of <c>kurz test</c>: its number among the program's, in the order of the source, the
/// offsets of its <see cref="SnapshotStatement"/>, whether its stored text is the literal beside the value, the stored text, null where none
/// is, its line and file as a compile error names them, the value as written, and the file of a text with a line feed, null where the test
/// was read from no file.
/// </summary>
public sealed record SnapshotEntry(int Number, int After, int Start, int End, bool Literal, string? Stored, string File, int Line, string Value, string? Path)
{
    /// <summary>What keeps the stored text's file from being read, in the words of the check's failure, null where nothing does.</summary>
    public string? Problem { get; init; }

    /// <summary>The file of the text as the words of a run name it, beside the test's file as they name that.</summary>
    public string Shown => $"{Snapshots.FolderOf(File)}/{System.IO.Path.GetFileName(Path)}";
}

/// <summary>
/// The snapshots of a run of <c>kurz test</c> (chapter 20, Y20): the stored texts the build puts into the program (<see cref="Of"/>), the
/// words under a test whose text differs (<see cref="Around"/>), and under <c>--accept</c> the new texts, written after the last test
/// (<see cref="Store"/>). A test's process writes the texts to a file of the run's own directory, and this class alone writes a source or a
/// <c>.snap</c> file. <paramref name="named"/> is what the command line named, after the options of its build, which the help line of a failure repeats, null for a case
/// file with a header, which <c>--accept</c> does not write to.
/// </summary>
public sealed class Snapshots(SourceText source, IReadOnlyList<SnapshotEntry> entries, bool accept, string? named, string place)
{
    /// <summary>The folder beside a test's file that holds its texts with a line feed.</summary>
    internal const string Folder = "snapshots";

    private const string Extension = ".snap";

    /// <summary>The folder of the texts of a file, as the words of a run name it by the name of the file.</summary>
    internal static string FolderOf(string file) => file[..(file.LastIndexOfAny(['/', '\\']) + 1)] + Folder;

    private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly Dictionary<int, string> accepted = [];

    /// <summary>The snapshots of the program, each with its stored text: the literal beside the value, else what its file holds.</summary>
    public static IReadOnlyList<SnapshotEntry> Of(SemanticModel model, SourceText source)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(source);
        var entries = new List<SnapshotEntry>();
        var places = new Dictionary<TestDeclaration, int>(ReferenceEqualityComparer.Instance);
        foreach (var (test, check) in model.Snapshots)
        {
            var place = places[test] = places.GetValueOrDefault(test) + 1;
            var part = source.Files.Last(f => f.Start <= check.Start);
            var path = part.Path is { } file ? Path.Combine(Path.GetDirectoryName(file) ?? string.Empty, Folder, FileName(file, test.Name ?? string.Empty, place)) : null;
            var (stored, problem) = check.Stored is StringLiteral literal ? (Normal(Plain(literal)), null) : path is null ? (null, null) : Read(path);
            problem = problem is null ? null : $"{FolderOf(part.Name)}/{Path.GetFileName(path)} {problem}";
            var (name, line) = source.Place(check.Line);
            entries.Add(new SnapshotEntry(entries.Count, check.After, check.Start, check.End, check.Stored is not null, stored, name, line, check.Text, path) { Problem = problem });
        }

        return entries;
    }

    /// <summary>
    /// The name of the file of a test's snapshot (proposed, Y20): the test's file without <c>.kz</c>, a dot and the test's name, each
    /// character but a letter, a digit, a space, <c>-</c> and <c>_</c> as <c>%XX</c> of its UTF-8 bytes, so that no name leaves the folder
    /// and no two are one, and from the test's second snapshot on a dot and its place in the test.
    /// </summary>
    internal static string FileName(string file, string test, int place) =>
        string.Create(CultureInfo.InvariantCulture, $"{Escaped(Path.GetFileNameWithoutExtension(file))}.{Escaped(test)}{(place > 1 ? $".{place}" : string.Empty)}{Extension}");

    private static string Escaped(string name) => string.Concat(name.EnumerateRunes().Select(r =>
        PinnedUnicode.IsLetterOrDigit(r.Value) || r.Value is ' ' or '-' or '_' ? r.ToString() : string.Concat(Encoding.UTF8.GetBytes(r.ToString()).Select(b => $"%{b:X2}"))));

    /// <summary>A text as the comparison reads it: a carriage return before a line feed is none, on both sides, since version control may turn line ends (proposed, Y20).</summary>
    private static string Normal(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string Plain(StringLiteral literal) => string.Concat(literal.Segments.OfType<TextSegment>().Select(s => s.Text));

    /// <summary>The text a file holds, without the one line feed after it; null where the file is not there, and with what is wrong where it cannot be read.</summary>
    private static (string? Text, string? Problem) Read(string path)
    {
        try
        {
            return (FromBytes(File.ReadAllBytes(path)), null);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return (null, null);
        }
        catch (DecoderFallbackException)
        {
            return (null, "is not valid UTF-8");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return (null, $"cannot be read: {e.Message}");
        }
    }

    private static string FromBytes(byte[] bytes)
    {
        var text = Normal(Strict.GetString(bytes));
        return text.EndsWith('\n') ? text[..^1] : text;
    }

    /// <summary>
    /// Runs the process of one test by <paramref name="run"/>, which takes what <see cref="TestRunner.SnapshotsVariable"/> holds, null for a
    /// program with no snapshot, and adds to its result the stored and the new text of a snapshot that differs. Under <c>--accept</c> the
    /// texts of a test that passed are kept for <see cref="Store"/>; a check in a loop that gave two texts fails its test,
    /// and a test that failed keeps none (proposed, Y20). No two tests give a text for one check: the checker refuses the form in a test with
    /// rows, <c>snapshot-outside</c>. Where <paramref name="ordered"/> is set, the run has an order of <c>--explore</c> or
    /// <c>--schedule</c> (Y22), which a run of <c>--accept</c>, whose order the seed draws, need not take, so that the help line names no
    /// command that stores the text (assumed: the reading of the build, and the words). Called on several threads.
    /// </summary>
    internal TestResult Around(ulong seed, Func<string?, TestResult> run, bool ordered = false)
    {
        if (entries.Count == 0)
        {
            return run(null);
        }

        var path = RunFile.Make(place, "snapshots");
        try
        {
            var result = run((accept ? "accept::" : "compare:") + path);
            var texts = Texts(File.ReadAllBytes(path));
            var changed = texts.Distinct().Where(t => entries[t.Number].Stored != t.Text).ToList();
            if (!accept || !result.Passed)
            {
                return result with
                {
                    Words = accept && changed.Count > 0
                        ? [.. result.Words, "no snapshot of a test that fails is stored"]
                        : [.. result.Words, .. changed.SelectMany(t => Differs(entries[t.Number], t.Text)), .. changed.Any(t => entries[t.Number].Problem is not null)
                            ? ["help: take that file away or mend it, since `--accept` writes over no text it did not show"]
                            : changed.Count > 0 && named is not null && ordered
                            ? [string.Create(CultureInfo.InvariantCulture, $"help: the text came in an order of `--explore` or `--schedule`, and `--accept` stores that of a run without them; `kurz test --seed {seed} {named}` compares that one")]
                            : changed.Count > 0 && named is not null
                            ? [string.Create(CultureInfo.InvariantCulture, $"help: `kurz test --seed {seed} --accept {named}` stores the new text")]
                            : Array.Empty<string>()],
                };
            }

            if (texts.Distinct().GroupBy(t => t.Number).FirstOrDefault(g => g.Count() > 1)?.Take(2).ToList() is [var one, var two])
            {
                var entry = entries[one.Number];
                return result with
                {
                    Passed = false,
                    Words = [string.Create(CultureInfo.InvariantCulture, $"snapshot({entry.Value}) at {entry.File}:{entry.Line} gave two texts, and a check stores one:"), $"one: {SnapshotText.Literal(one.Text)}", $"two: {SnapshotText.Literal(two.Text)}"],
                };
            }

            lock (accepted)
            {
                foreach (var (number, text) in texts)
                {
                    accepted[number] = text;
                }
            }

            return result with
            {
                Words = [.. result.Words, .. changed.SelectMany(t => new[] { string.Create(CultureInfo.InvariantCulture, $"snapshot accepted at {entries[t.Number].File}:{entries[t.Number].Line}") }.Concat(Differs(entries[t.Number], t.Text)))],
            };
        }
        finally
        {
            RunFile.Remove(path);
        }
    }

    /// <summary>The texts a test's process wrote, each its check's number and the count of its bytes, eight bytes each, the lowest first, and its bytes.</summary>
    private List<(int Number, string Text)> Texts(ReadOnlySpan<byte> bytes)
    {
        var texts = new List<(int, string)>();
        while (bytes.Length >= 16)
        {
            var number = BinaryPrimitives.ReadInt64LittleEndian(bytes);
            var count = BinaryPrimitives.ReadInt64LittleEndian(bytes[8..]);
            if (number < 0 || number >= entries.Count || count < 0 || count > bytes.Length - 16)
            {
                break; // cut short: the process ended while it wrote, which its result says
            }

            texts.Add(((int)number, Normal(Encoding.UTF8.GetString(bytes.Slice(16, (int)count)))));
            bytes = bytes[(16 + (int)count)..];
        }

        return texts;
    }

    /// <summary>The stored and the new text of a snapshot, each as a literal where neither has a line feed, else the lines that differ (proposed: the words, Y20).</summary>
    private static IEnumerable<string> Differs(SnapshotEntry entry, string text)
    {
        if (entry.Problem is { } problem)
        {
            yield return problem;
        }

        if (!text.Contains('\n', StringComparison.Ordinal) && entry.Stored?.Contains('\n', StringComparison.Ordinal) != true)
        {
            if (entry.Stored is { } stored)
            {
                yield return $"stored: {SnapshotText.Literal(stored)}";
            }

            yield return $"new:    {SnapshotText.Literal(text)}";
            yield break;
        }

        if (entry is { Stored: not null, Literal: false })
        {
            yield return $"stored in {entry.Shown}";
        }

        foreach (var line in SnapshotText.Diff(entry.Stored, text))
        {
            yield return line;
        }
    }

    /// <summary>
    /// After the last test: writes the texts <c>--accept</c> kept, one with no line feed as the literal beside its value and one with a line
    /// feed as its file, and takes the other form away; then names each file of <see cref="Folder"/> beside the program's files that no check
    /// reads. A source or a stored text that is no longer what the build read is neither written over nor removed, nor is a file whose text no
    /// failure showed (proposed, Y20).
    /// </summary>
    /// <returns>What to write on standard error, the count of the texts stored, and whether one could not be, which fails the run.</returns>
    internal (string Said, int Written, bool Failed) Store()
    {
        var said = new StringBuilder();
        var failed = false;
        var written = 0;
        // the files that hold a text: one a check has but did not find holds none
        var files = entries.Where(e => !e.Literal && e.Path is not null && (e.Stored ?? e.Problem) is not null).ToDictionary(e => e.Number, e => e.Path!);
        var edits = new List<(SnapshotEntry Entry, int Start, string Text)>();
        foreach (var (number, text) in accepted.OrderBy(a => a.Key).Where(a => entries[a.Key].Stored != a.Value))
        {
            var entry = entries[number];
            if (entry.Path is null)
            {
                Refuse(entry, "the test was read from no file");
            }
            else if (!text.Contains('\n', StringComparison.Ordinal))
            {
                var literal = SnapshotText.Literal(text);
                if (entry is { Literal: false, Problem: null } && !Try(entry, () => Unchanged(entry)))
                {
                    continue;
                }

                if (SnapshotText.Of(literal) == text)
                {
                    edits.Add((entry, entry.Start, entry.Literal ? literal : ", " + literal));
                }
                else
                {
                    Refuse(entry, "a string literal does not give the text back");
                }
            }
            else if (files.Any(f => f.Key != number && PinnedUnicode.SameButCase(f.Value, entry.Path)))
            {
                Refuse(entry, $"{entry.Shown} is the file of another test, whose name differs in the case of its letters at most: give one of the two another name");
            }
            else if (Try(entry, () => WriteText(entry, text)))
            {
                files[number] = entry.Path;
                if (entry.Literal)
                {
                    edits.Add((entry, entry.After, string.Empty));
                }
                else
                {
                    written++;
                }
            }
        }

        foreach (var part in edits.GroupBy(e => source.Files.Last(f => f.Start <= e.Entry.Start)))
        {
            var done = part.ToList();
            if (Failure(() => Edit(part.Key, done)) is { } why)
            {
                foreach (var (entry, _, text) in done)
                {
                    Refuse(entry, why);
                    if (text.Length == 0)
                    {
                        files.Remove(entry.Number);
                        RunFile.Remove(entry.Path!); // the text moves whole or not at all
                    }
                }

                continue;
            }

            written += part.Count();
            foreach (var (entry, _, text) in done)
            {
                if (text.Length == 0)
                {
                    said.Append(CultureInfo.InvariantCulture, $"note: the text at {entry.File}:{entry.Line} is taken out of the source: the new one has a line feed and stands in {entry.Shown}\n");
                }
                else if (entry is { Literal: false, Stored: not null })
                {
                    if (Failure(() =>
                    {
                        Unchanged(entry);
                        File.Delete(entry.Path!);
                    }) is { } kept)
                    {
                        failed = true;
                        said.Append(CultureInfo.InvariantCulture, $"error: {entry.Shown} is not removed, and its new text stands at {entry.File}:{entry.Line}\n  note: {kept}\n");
                    }
                    else
                    {
                        said.Append(CultureInfo.InvariantCulture, $"note: {entry.Shown} is removed: the new text has no line feed and stands at {entry.File}:{entry.Line}\n");
                    }
                }

                if (text.Length > 0)
                {
                    files.Remove(entry.Number);
                }
            }
        }

        foreach (var unread in named is null ? [] : Unread([.. files.Values]))
        {
            said.Append(CultureInfo.InvariantCulture, $"note: no check reads {unread}\n");
        }

        return (said.ToString(), written, failed);

        void Refuse(SnapshotEntry entry, string why)
        {
            failed = true;
            said.Append(CultureInfo.InvariantCulture, $"error: the snapshot at {entry.File}:{entry.Line} is not stored\n  note: {why}\n");
        }

        bool Try(SnapshotEntry entry, Action write)
        {
            if (Failure(write) is { } why)
            {
                Refuse(entry, why);
                return false;
            }

            return true;
        }

        static string? Failure(Action write)
        {
            try
            {
                write();
                return null;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or DecoderFallbackException)
            {
                return e.Message;
            }
        }
    }

    /// <summary>The line of the texts a run of <c>--accept</c> stored.</summary>
    internal static string Counted(int written, ulong seed) => string.Create(CultureInfo.InvariantCulture, $"{written} {(written == 1 ? "snapshot" : "snapshots")} written (seed {seed})\n");

    /// <summary>Throws where the file of a stored text is no longer what the build read.</summary>
    private static void Unchanged(SnapshotEntry entry)
    {
        if (Read(entry.Path!) != (entry.Stored, null))
        {
            throw new IOException($"{entry.Shown} changed while the tests ran");
        }
    }

    private static void WriteText(SnapshotEntry entry, string text)
    {
        if (entry.Problem is { } problem)
        {
            throw new IOException(problem);
        }

        if (!entry.Literal)
        {
            Unchanged(entry);
        }
        else if (File.Exists(entry.Path))
        {
            throw new IOException($"{entry.Shown} is there and no check read it: take it away, or take the text beside the value out");
        }

        var bytes = Encoding.UTF8.GetBytes(text + "\n");
        if (FromBytes(bytes) != text)
        {
            throw new IOException("the text has a carriage return at its end or before a line break, which its file does not keep");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(entry.Path)!);
        Put(entry.Path!, bytes);
    }

    /// <summary>
    /// Writes the edits of one source: each at its offset in the text the build read, whose line breaks are one character where the file's
    /// may be two (L1), with every other byte of the file as it is.
    /// </summary>
    private void Edit(SourcePart part, List<(SnapshotEntry Entry, int Start, string Text)> edits)
    {
        var bytes = File.ReadAllBytes(part.Path!);
        var mark = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
        var text = Strict.GetString(bytes, mark, bytes.Length - mark);
        if (Normal(text) != source.Text[part.Start..part.End])
        {
            throw new IOException($"{part.Name} changed while the tests ran");
        }

        var edited = new StringBuilder();
        var (at, offset) = (0, part.Start); // the same place in the file's text and in the build's
        foreach (var (entry, start, put) in edits.OrderBy(e => e.Start))
        {
            Copy(start, edited);
            edited.Append(put);
            Copy(entry.End, null);
        }

        edited.Append(text, at, text.Length - at);
        var problems = new DiagnosticBag();
        var files = source.Files.Select(f => SourceText.FromString(f.Name, f == part ? edited.ToString() : source.Text[f.Start..f.End])).ToList();
        _ = Parser.Parse(source.Folder ? SourceText.FromFiles(source.Name, files) : files[0], problems); // with the other files, whose keywords this one may use
        if (problems.HasErrors)
        {
            throw new IOException($"{part.Name} with the new text would not parse");
        }

        Put(part.Path!, [.. bytes.AsSpan(0, mark), .. Encoding.UTF8.GetBytes(edited.ToString())]);

        void Copy(int to, StringBuilder? into)
        {
            var from = at;
            for (; offset < to; offset++, at++)
            {
                at += text[at] == '\r' && at + 1 < text.Length && text[at + 1] == '\n' ? 1 : 0;
            }

            into?.Append(text, from, at - from);
        }
    }

    /// <summary>Writes a file through a new one beside it and a rename, so that a write cut short leaves the old one; a link's target, and with its mode.</summary>
    private static void Put(string path, byte[] bytes)
    {
        var target = (File.Exists(path) ? File.ResolveLinkTarget(path, returnFinalTarget: true)?.FullName : null) ?? path;
        var made = Path.Combine(Path.GetDirectoryName(target) ?? string.Empty, $".{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllBytes(made, bytes);
            if (!OperatingSystem.IsWindows() && File.Exists(target))
            {
                File.SetUnixFileMode(made, File.GetUnixFileMode(target));
            }

            File.Move(made, target, overwrite: true);
        }
        catch
        {
            RunFile.Remove(made);
            throw;
        }
    }

    /// <summary>The <c>.snap</c> files named after the program's files that are none of <paramref name="read"/>, as the words of a run name them.</summary>
    private IEnumerable<string> Unread(HashSet<string> read)
    {
        var compared = new HashSet<string>(read, OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (var part in source.Files.Where(f => f.Path is not null))
        {
            var file = part.Path!;
            var folder = Path.Combine(Path.GetDirectoryName(file) ?? string.Empty, Folder);
            var start = Escaped(Path.GetFileNameWithoutExtension(file)) + ".";
            List<string> found;
            try
            {
                found = Directory.Exists(folder) ? Directory.EnumerateFiles(folder).Select(f => Path.GetFileName(f)).Where(f => f.StartsWith(start, StringComparison.Ordinal) && f.EndsWith(Extension, StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToList() : [];
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                found = []; // a check that reads a file there said so
            }

            foreach (var name in found.Where(f => !compared.Contains(Path.Combine(folder, f))))
            {
                yield return $"{FolderOf(part.Name)}/{name}";
            }
        }
    }
}

/// <summary>A file of a run's own that a process of the built program writes for the runner: made empty, for this account alone, since a value can hold a secret.</summary>
internal static class RunFile
{
    public static string Make(string directory, string name)
    {
        var path = Path.Combine(directory, $"{name}-{Guid.NewGuid():N}");
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        new FileStream(path, options).Dispose();
        return path;
    }

    public static void Remove(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // a file the system still holds goes with the directory it stands in
        }
    }
}
