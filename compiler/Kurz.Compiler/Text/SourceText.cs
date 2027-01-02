using System.Globalization;
using System.Text;
using Kurz.Compiler.Build;

namespace Kurz.Compiler.Text;

/// <summary>One file of a <see cref="SourceText"/>: its name as a diagnostic shows it, its text's start and end there, and the line of the text its first line is.</summary>
public sealed record SourcePart(string Name, int Start, int End, int FirstLine)
{
    /// <summary>The line of the file that the part's first line is: 1, but for a sample of documentation, which stands inside its file (Y19).</summary>
    public int FileLine { get; init; } = 1;

    /// <summary>The path the file was read from, null for a text that was read from none.</summary>
    public string? Path { get; init; }

    /// <summary>F10: the folder of the project that holds the file, by its path from the folder of <c>project.kz</c>, <c>a/util</c>; empty for that folder itself and for a single file.</summary>
    public string Folder { get; init; } = string.Empty;

    /// <summary>H15, W1: whether the part is none of the program's: the lines of <c>std/</c> that read its types, which it is compiled with.</summary>
    public bool Library { get; init; }
}

/// <summary>
/// One source file as the compiler reads it (L1): UTF-8, a byte-order mark at the start skipped, and
/// the two-byte line break of Windows editors read as one line break, in a `"""` block too (the
/// design record, section 8, the paragraph on source files). A file
/// that is not valid UTF-8 is the one compile error <c>invalid-source</c>, at the line of the first
/// bad byte, and the text is not read further.
/// </summary>
public sealed class SourceText
{
    internal static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly int[] lineStarts;
    private Embeds? embeds;

    private SourceText(string name, string text, IReadOnlyList<SourcePart>? files = null)
    {
        Name = name;
        Text = text;
        Files = files ?? [new SourcePart(name, 0, text.Length, 1)];
        var starts = new List<int> { 0 };
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n')
            {
                starts.Add(i + 1);
            }
        }

        lineStarts = starts.ToArray();
    }

    /// <summary>The name shown in front of a diagnostic: the file's name as given, never resolved to another path.</summary>
    public string Name { get; }

    /// <summary>The text, with each <c>\r\n</c> pair read as <c>\n</c>; a <c>\r</c> before such a pair stays, as any lone <c>\r</c> does.</summary>
    public string Text { get; }

    /// <summary>S43: the files the program takes in, read once for this text.</summary>
    internal Embeds Embeds => embeds ??= new Embeds(this);

    public int LineCount => lineStarts.Length;

    /// <summary>The source as a program text that was never a file: the tests build theirs this way. The one place the two-byte line break is read as one (L1); <see cref="FromBytes"/> comes through it.</summary>
    public static SourceText FromString(string name, string text) => new(name, text.Replace("\r\n", "\n", StringComparison.Ordinal));

    /// <summary>
    /// Decodes a file's bytes. Returns the text, or null with <paramref name="invalidSource"/> set to
    /// the <c>invalid-source</c> error at the line of the first byte that is not UTF-8.
    /// </summary>
    public static SourceText? FromBytes(string name, ReadOnlySpan<byte> bytes, out Diagnostic? invalidSource)
    {
        using var timed = Timings.In(Phase.Read); // `kurz build --timings` (section 2): the runtime's files and `std/` in the rows of the program
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            bytes = bytes[3..];
        }

        try
        {
            invalidSource = null;
            return FromString(name, Strict.GetString(bytes));
        }
        catch (DecoderFallbackException)
        {
            invalidSource = Diagnostic.Error(ErrorIds.InvalidSource, LineOfFirstBadByte(bytes), "the file is not valid UTF-8");
            return null;
        }
    }

    /// <summary>This text of one file with the path the file was read from (<see cref="SourcePart.Path"/>).</summary>
    public SourceText From(string path) => new(Name, Text, [Files[0] with { Path = path }]);

    /// <summary>F10: this text of one file as one of the folder <paramref name="folder"/> of a project (<see cref="SourcePart.Folder"/>).</summary>
    public SourceText In(string folder) => new(Name, Text, [Files[0] with { Folder = folder }]);

    /// <summary>F10: the folder of the project that holds the file of a line of the text (<see cref="SourcePart.Folder"/>).</summary>
    public string FolderOf(int line) => PartOf(line).Folder;

    /// <summary>The file that a 1-based line stands in.</summary>
    public SourcePart PartOf(int line) => Files.Count == 1 ? Files[0] : Files.LastOrDefault(f => f.FirstLine <= line) ?? Files[0];

    /// <summary>The file whose <c>use</c> lines a part of the text sees beside its own (F10): the file that a sample of documentation stands in (Y19), and a file itself.</summary>
    internal SourcePart HomeOf(SourcePart part) => Files.First(f => f.Name == part.Name);

    /// <summary>The files of the text in their order, one but for the text of a folder (<see cref="FromFiles"/>).</summary>
    public IReadOnlyList<SourcePart> Files { get; }

    /// <summary>
    /// F10: the files of one folder as one text, named <paramref name="name"/>, whose offsets and lines run on from file to file, so that a
    /// line of it names one line of one file (<see cref="Place"/>) and what reads the program orders its lines as the files stand. A line
    /// break stands after each file, so that the end of a file is on a line of its own file. The folder's <c>project.kz</c> gives it
    /// <paramref name="grants"/> and the names of the folders <paramref name="outside"/> of it, and the text of that file,
    /// <paramref name="project"/>, stands beside the text (<see cref="Project"/>).
    /// </summary>
    public static SourceText FromFiles(string name, IReadOnlyList<SourceText> files, IReadOnlyList<string>? grants = null, string? project = null, IReadOnlyList<OutsideFolder>? outside = null)
    {
        ArgumentNullException.ThrowIfNull(files);
        var text = new StringBuilder();
        var parts = new List<SourcePart>();
        var line = 1;
        foreach (var file in files)
        {
            parts.Add(new SourcePart(file.Name, text.Length, text.Length + file.Text.Length, line) { Path = file.Files[0].Path, Folder = file.Files[0].Folder });
            text.Append(file.Text).Append('\n');
            line += file.LineCount;
        }

        return new SourceText(name, text.ToString(), parts) { Folder = true, Grants = grants ?? [], Project = project, Outside = outside ?? [] };
    }

    /// <summary>The grants the text's project file gives its code (R7), none for a single file.</summary>
    public IReadOnlyList<string> Grants { get; private init; } = [];

    /// <summary>The folders outside of the program's own that its <c>project.kz</c> gives a name (S43), none for a single file.</summary>
    public IReadOnlyList<OutsideFolder> Outside { get; private init; } = [];

    /// <summary>The text of the folder's <c>project.kz</c>, which a test can read as a file (Y23); null where the text is no folder's.</summary>
    public string? Project { get; private init; }

    /// <summary>Whether the text is a folder's (<see cref="FromFiles"/>), which one file can make too, and no single file's.</summary>
    public bool Folder { get; private init; }

    /// <summary>A line as the text of a message or a report names it: <c>line 3</c>, and with its file, <c>line 3 of shop/users.kz</c>, where the text has several.</summary>
    public string Lined(int line)
    {
        var (file, at) = Place(line);
        return string.Create(CultureInfo.InvariantCulture, $"line {at}{(Files.Count(f => !f.Library) > 1 ? $" of {file}" : string.Empty)}");
    }

    /// <summary>The file that holds a line of the text, by its name, and the line in that file; line 0, which no text has, stays 0 in the first file.</summary>
    public (string File, int Line) Place(int line)
    {
        var part = PartOf(line);
        return (part.Name, line - part.FirstLine + part.FileLine);
    }

    /// <summary>
    /// Y19: this text with a sample of its documentation after it, as one more part whose lines are named by the lines of the file they stand
    /// in, which the build of the sample reads as its program (<see cref="Sample"/>).
    /// </summary>
    public SourceText With(DocSample sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        return With(new SourcePart(sample.File, 0, 0, 0) { FileLine = sample.Line + 1, Folder = Files.FirstOrDefault(f => f.Name == sample.File)?.Folder ?? string.Empty }, sample.Text, sample);
    }

    /// <summary>
    /// This text with one more part after it, <paramref name="as"/>, which is given its place here: a sample of documentation (Y19) or lines
    /// of <c>std/</c> (H15, W1). It is the one place that adds to a text, and the longer text keeps all that the program's project gives it.
    /// </summary>
    internal SourceText With(SourcePart @as, string text, DocSample? sample = null)
    {
        var start = Text.Length + 1;
        return new SourceText(Name, Text + "\n" + text, [.. Files, @as with { Start = start, End = start + text.Length, FirstLine = LineCount + 1 }])
        {
            Folder = Folder,
            Grants = Grants,
            Project = Project,
            Outside = Outside,
            Sample = sample ?? Sample,
        };
    }

    /// <summary>Y19: the sample of documentation that the text holds, its last part but for one of the library's behind it, null where the text is a program's alone.</summary>
    public DocSample? Sample { get; private init; }

    /// <summary>The offset at which a 1-based line starts.</summary>
    public int Start(int line) => lineStarts[line - 1];

    /// <summary>The text of a 1-based line, without its line break.</summary>
    public string Line(int line) => Text[lineStarts[line - 1]..(line < lineStarts.Length ? lineStarts[line] - 1 : Text.Length)];

    /// <summary>The 1-based line that holds the character at <paramref name="offset"/>.</summary>
    public int LineOf(int offset)
    {
        var index = Array.BinarySearch(lineStarts, offset);
        return (index >= 0 ? index : ~index - 1) + 1;
    }

    /// <summary>The 1-based column of the character at <paramref name="offset"/>, counted in UTF-16 units.</summary>
    public int ColumnOf(int offset) => offset - lineStarts[LineOf(offset) - 1] + 1;

    internal static int LineOfFirstBadByte(ReadOnlySpan<byte> bytes)
    {
        var line = 1;
        var i = 0;
        while (i < bytes.Length)
        {
            var status = Rune.DecodeFromUtf8(bytes[i..], out var rune, out var consumed);
            if (status != System.Buffers.OperationStatus.Done)
            {
                return line;
            }

            if (rune.Value == '\n')
            {
                line++;
            }

            i += consumed;
        }

        return line;
    }
}
