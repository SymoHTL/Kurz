using System.Globalization;
using System.Text;
using Kurz.Compiler.Build;

namespace Kurz.Compiler.Text;

/// <summary>One file of a <see cref="SourceText"/>: its name as a diagnostic shows it, its text's start and end there, and the line of the text its first line is.</summary>
public sealed record SourcePart(string Name, int Start, int End, int FirstLine);

/// <summary>
/// One source file as the compiler reads it (L1): UTF-8, a byte-order mark at the start skipped, and
/// the two-byte line break of Windows editors read as one line break, in a `"""` block too (the
/// design record, section 8, the paragraph on source files). A file
/// that is not valid UTF-8 is the one compile error <c>invalid-source</c>, at the line of the first
/// bad byte, and the text is not read further.
/// </summary>
public sealed class SourceText
{
    private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly int[] lineStarts;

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

    /// <summary>The files of the text in their order, one but for the text of a folder (<see cref="FromFiles"/>).</summary>
    public IReadOnlyList<SourcePart> Files { get; }

    /// <summary>
    /// F10: the files of one folder as one text, named <paramref name="name"/>, whose offsets and lines run on from file to file, so that a
    /// line of it names one line of one file (<see cref="Place"/>) and what reads the program orders its lines as the files stand. A line
    /// break stands after each file, so that the end of a file is on a line of its own file.
    /// </summary>
    public static SourceText FromFiles(string name, IReadOnlyList<SourceText> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        var text = new StringBuilder();
        var parts = new List<SourcePart>();
        var line = 1;
        foreach (var file in files)
        {
            parts.Add(new SourcePart(file.Name, text.Length, text.Length + file.Text.Length, line));
            text.Append(file.Text).Append('\n');
            line += file.LineCount;
        }

        return new SourceText(name, text.ToString(), parts) { Folder = true };
    }

    /// <summary>Whether the text is a folder's (<see cref="FromFiles"/>), which one file can make too, and no single file's.</summary>
    public bool Folder { get; private init; }

    /// <summary>A line as the text of a message or a report names it: <c>line 3</c>, and with its file, <c>line 3 of shop/users.kz</c>, where the text has several.</summary>
    public string Lined(int line)
    {
        var (file, at) = Place(line);
        return string.Create(CultureInfo.InvariantCulture, $"line {at}{(Files.Count > 1 ? $" of {file}" : string.Empty)}");
    }

    /// <summary>The file that holds a line of the text, by its name, and the line in that file; line 0, which no text has, stays 0 in the first file.</summary>
    public (string File, int Line) Place(int line)
    {
        var part = Files.LastOrDefault(f => f.FirstLine <= line) ?? Files[0];
        return (part.Name, line - part.FirstLine + 1);
    }

    /// <summary>The 1-based line that holds the character at <paramref name="offset"/>.</summary>
    public int LineOf(int offset)
    {
        var index = Array.BinarySearch(lineStarts, offset);
        return (index >= 0 ? index : ~index - 1) + 1;
    }

    /// <summary>The 1-based column of the character at <paramref name="offset"/>, counted in UTF-16 units.</summary>
    public int ColumnOf(int offset) => offset - lineStarts[LineOf(offset) - 1] + 1;

    private static int LineOfFirstBadByte(ReadOnlySpan<byte> bytes)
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
