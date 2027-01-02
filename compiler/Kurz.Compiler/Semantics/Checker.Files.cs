using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

public sealed partial class Checker
{
    // ---- files (chapter 13) ------------------------------------------------------------------------

    /// <summary>The case every call on a file returns where it failed (S1).</summary>
    private DataType IoError => new(dataTypes["IoError"], []);

    private static Slot PathSlot(string name) => new(name, Types.String, false, false, false);

    /// <summary>A function of <c>File</c>, <c>Directory</c>, <c>TcpListener</c> or <c>TcpStream</c>: its kind, its parameters and its success; null for a name that is none.</summary>
    private (CallKind Kind, List<Slot> Slots, KurzType Success)? FileFunction(string type, string member) => (type, member) switch
    {
        ("File", "Open") => (CallKind.FileOpen, [PathSlot("path")], Types.File),
        ("File", "Create") => (CallKind.FileCreate, [PathSlot("path")], Types.File),
        ("File", "OpenOrCreate") => (CallKind.FileOpenOrCreate, [PathSlot("path")], Types.File),
        ("File", "CreateNew") => (CallKind.FileCreateOne, [PathSlot("path")], Types.File),
        ("File", "ReadAll") => (CallKind.FileReadAll, [PathSlot("path")], new ListType(Types.Byte)),
        ("File", "ReadAllLines") => (CallKind.FileReadAllLines, [PathSlot("path")], new ListType(Types.String)),
        ("File", "WriteAll") => (CallKind.FileWriteAll, [PathSlot("path"), new Slot("bytes", new ListType(Types.Byte), false, false, false)], Types.Void),
        ("File", "Delete") => (CallKind.FileDelete, [PathSlot("path")], Types.Void),
        ("File", "Rename") => (CallKind.FileRename, [PathSlot("from"), PathSlot("to")], Types.Void),
        ("File", "Size") => (CallKind.FileSize, [PathSlot("path")], Types.Long),
        ("File", "Exists") => (CallKind.FileExists, [PathSlot("path")], Types.Bool),
        ("File", "Modified") => (CallKind.FileModified, [PathSlot("path")], Types.Timestamp),
        // S38, S39: links and the permissions of a file (section 12)
        ("File", "Kind") => (CallKind.FileKindOf, [PathSlot("path")], new EnumType(enums["FileKind"])),
        ("File", "LinkTarget") => (CallKind.FileLinkTarget, [PathSlot("path")], Types.Nullable(Types.String)),
        ("File", "CreateSymbolicLink") => (CallKind.FileCreateLink, [PathSlot("path"), PathSlot("target")], Types.Void),
        ("File", "GetUnixFileMode") => (CallKind.FileGetMode, [PathSlot("path")], new FlagsType(flagsTypes["UnixFileMode"])),
        ("File", "SetUnixFileMode") => (CallKind.FileSetMode, [PathSlot("path"), new Slot("mode", new FlagsType(flagsTypes["UnixFileMode"]), false, false, false)], Types.Void),
        ("Directory", "Create") => (CallKind.DirectoryCreate, [PathSlot("path")], Types.Void),
        ("Directory", "CreateNew") => (CallKind.DirectoryCreateOne, [PathSlot("path")], Types.Void),
        ("Directory", "List") => (CallKind.DirectoryList, [PathSlot("path")], new ListType(Types.String)),
        ("Directory", "Delete") => (CallKind.DirectoryDelete, [PathSlot("path")], Types.Void),
        ("Directory", "CreateSymbolicLink") => (CallKind.DirectoryCreateLink, [PathSlot("path"), PathSlot("target")], Types.Void),
        ("Directory", "FlushToDisk") => (CallKind.DirectoryFlush, [PathSlot("path")], Types.Void),
        ("File", "Watch") when std is null => (CallKind.DirectoryWatchNew, [PathSlot("path"), new Slot("inside", Types.Bool, false, false, false)], Types.File),
        ("TcpListener", "Bind") => (CallKind.TcpBind, [PathSlot("address")], Types.TcpListener),
        ("TcpStream", "Connect") => (CallKind.TcpConnect, [PathSlot("address")], Types.TcpStream),
        _ => null,
    };

    /// <summary>S43: a function of the type's name that the build answers with the bytes, the text or the files that it reads.</summary>
    private static bool IsEmbed(string type, string member) => (type, member) is ("File", "Embed" or "EmbedText") or ("Directory", "Embed");

    /// <summary> S2, S6, S7, S8, S15: a function of <c>File</c> or <c>Directory</c> on a path, a <c>string</c>, and S9:
    /// <c>TcpListener.Bind</c> and <c>TcpStream.Connect</c> on an address, a <c>string</c>; each result is its success or the case
    /// <c>IoError</c> (S1; section 12).
    /// </summary>
    private Typed CheckFileFunction(string type, MemberAccess m, CallExpression c)
    {
        if (type == "Directory" && m.Member == "Watch")
        {
            return CheckWatch(m, c);
        }

        if (IsEmbed(type, m.Member))
        {
            return CheckEmbed(type, m, c);
        }

        if (FileFunction(type, m.Member) is not { } f)
        {
            Report(ErrorIds.UnknownName, m.Line, $"`{type}` has no function `{m.Member}` (S2, S6 to S9, S15, V10)");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        if (RefusesTypeArguments(c, $"`{type}.{m.Member}`"))
        {
            return Typed.Error;
        }

        // S29: the lines of a whole file are text, so bytes that are not UTF-8 are the case `InvalidUtf8`, as a loop over a file's lines
        // gives it (S16; section 12)
        var result = f.Kind == CallKind.FileReadAllLines
            ? Types.Union([f.Success, IoError, new DataType(dataTypes["InvalidUtf8"], [])])
            : Types.Union([f.Success, IoError]);
        List<Candidate> candidates = [new Candidate { Slots = f.Slots, Result = result }];
        if (f.Kind == CallKind.TcpConnect)
        {
            // S9: the second form, `TcpStream.Connect(address, timeout)`, as Rust's `TcpStream::connect_timeout` (section 12), its time
            // a `duration` (assumed); the emitter tells the forms apart by their slots
            candidates = [
                new Candidate { Slots = f.Slots, Result = result, Form = $"{result} Connect(string address)" },
                new Candidate { Slots = [.. f.Slots, new Slot("timeout", Types.Duration, false, false, false)], Result = result, Form = $"{result} Connect(string address, duration timeout)" },
            ];
        }

        return Record(c, f.Kind, Call(candidates, c, null, out var picked), picked);
    }

    /// <summary> S40: <c>Directory.Watch(path, quiet, inside)</c>, the function of <c>std/</c> that makes a <c>DirectoryWatcher</c>,
    /// whose class no program calls it on, since it is <c>internal</c> there (F9; section 12).
    /// </summary>
    private Typed CheckWatch(MemberAccess m, CallExpression c)
    {
        if (!preludeSeen.Contains("DirectoryWatcher"))
        {
            NotSupported(m.Line, "`Directory.Watch` in a file read without `std/`, which declares `DirectoryWatcher` (S40)");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        return RefusesTypeArguments(c, "`Directory.Watch`") ? Typed.Error : ResolveCall(classes["DirectoryWatcher"].Methods[m.Member], c, null, out _, CallKind.Method);
    }

    /// <summary> S43: <c>File.Embed(path)</c>, <c>File.EmbedText(path)</c> and <c>Directory.Embed(path)</c>, the bytes, the text and the
    /// files that the build reads (<see cref="Text.Embeds"/>), each its success alone, since a file that is not there stops the build
    /// (section 12). The text is a constant, as Rust's <c>include_str!</c> stands in a <c>const</c> (assumed).
    /// </summary>
    private Typed CheckEmbed(string type, MemberAccess m, CallExpression c)
    {
        var name = $"`{type}.{m.Member}`";
        if (RefusesTypeArguments(c, name))
        {
            return Typed.Error;
        }

        var bytes = new ListType(Types.Byte);
        var (kind, result) = (type, m.Member) switch
        {
            ("File", "Embed") => (CallKind.FileEmbed, (KurzType)bytes),
            ("File", _) => (CallKind.FileEmbedText, Types.String),
            _ => (CallKind.DirectoryEmbed, new MapType(Types.String, bytes)),
        };
        List<Candidate> candidates = [new Candidate { Slots = [new Slot("path", Types.String, false, false, false)], Result = result }];
        var typed = Record(c, kind, Call(candidates, c, null, out var picked), picked);
        if (typed.IsError)
        {
            return typed;
        }

        if (c.Arguments[0].Value is not StringLiteral { IsPlain: true } literal)
        {
            Report(ErrorIds.NotEmbedded, c.Line, $"{name} takes its path as a literal with no hole, since the build reads the file (S43)");
            return Typed.Error;
        }

        var path = string.Concat(literal.Segments.Cast<TextSegment>().Select(s => s.Text));
        var line = literal.Home > 0 ? literal.Home : c.Line; // the file that writes a template's path is the keyword's, wherever a use stands (J4)
        try
        {
            var embeds = (source ?? throw new InvalidOperationException("a program without its text")).Embeds;
            switch (kind)
            {
                case CallKind.FileEmbedText:
                    return new Typed(result, new StringConstant(embeds.Text(line, path)));
                case CallKind.FileEmbed:
                    model.RecordEmbedded(c, embeds.File(line, path));
                    break;
                default:
                    model.RecordEmbedded(c, embeds.Folder(line, path));
                    break;
            }

            return typed;
        }
        catch (Text.Embeds.RefusedException e)
        {
            Report(ErrorIds.NotEmbedded, c.Line, $"`{Folders.Quoted(path)}` is not taken in: {e.Message} (S43)");
            return Typed.Error;
        }
    }

    /// <summary> S3, S4, S5: a file's and a stream's <c>Read(mut into, max)</c>, <c>Write(bytes)</c> and <c>Close()</c>; S24: their <c>Fill(mut
    /// into)</c>, whose success is the count it appended, as a <c>Read</c>'s is (section 12, assumed), and <c>Consume(n)</c>, as Rust's
    /// <c>BufRead::fill_buf</c> and <c>BufRead::consume</c> (section 12); S27: their <c>Seek(offset)</c>, as Rust's
    /// <c>Seek::seek(SeekFrom::Start(n))</c> (section 12), its offset a <c>long</c> (section 12, assumed); S31 and S32: a file's
    /// <c>FlushToDisk()</c>, <c>Lock()</c> and <c>TryLock()</c>, each <c>void</c>, so that a lock another opening holds is a case the code
    /// cannot drop unread, where a <c>bool</c> could be (section 12, assumed); S33: a file's <c>SetLength(length)</c>, as C#'s
    /// <c>FileStream.SetLength</c> (section 12, assumed); S9: a listener's <c>Accept()</c> and <c>Close()</c>, a stream's
    /// <c>SetReadTimeout(timeout)</c> and <c>SetWriteTimeout(timeout)</c>, whose time is a <c>duration?</c> (section 12, assumed), <c>null</c>
    /// for no bound, as Rust's <c>set_read_timeout(Option&lt;Duration&gt;)</c>, and a listener's <c>SetAcceptTimeout(timeout)</c>, which takes
    /// its time as the stream's setters do (section 12, assumed), and a stream's <c>ShutdownWrite()</c>, as Rust's
    /// <c>shutdown(Shutdown::Write)</c> (section 12); and, in <c>std/</c> alone, whose checker reads no other library, a stream's
    /// <c>SetNoDelay(on)</c>, the system's <c>TCP_NODELAY</c>, which the writer of a streamed response sets, as Kestrel sets it on every
    /// connection, and which a program does not see (W11, assumed); each with the case <c>IoError</c>. In <c>std/</c> alone, where no checker of
    /// <c>std/</c> stands above this one, a stream's <c>WriteWithin(bytes, bound)</c>, a write held to <c>bound</c> across the calls of the
    /// system it makes, which the server's writes of a response take (section 12, assumed): a program
    /// sees no such member; nor the three of a watch of a folder, which is a file to them and to <c>DirectoryWatcher</c> alone (S40). S9: a
    /// stream's <c>Split()</c>, whose success is a <c>TcpHalves</c> of <c>std/</c> (assumed: the names), the half that reads, with <c>Read</c>,
    /// <c>Fill</c>, <c>Consume</c> and <c>SetReadTimeout</c>, and the half that writes, with <c>Write</c>, <c>SetWriteTimeout</c> and
    /// <c>ShutdownWrite</c>, each with <c>Close</c>, as the stream has them (assumed).
    /// </summary>
    private Typed CheckFileMethod(HandleType handle, MemberAccess m, CallExpression c)
    {
        if (m.Member == "Lines" && handle.Kind == Handle.File)
        {
            return CheckLines(c, CallKind.FileLines, "`f.Lines()`");
        }

        var bytes = new ListType(Types.Byte);
        var listener = handle.Kind == Handle.TcpListener;
        var stream = handle.Kind == Handle.TcpStream;
        var file = handle.Kind == Handle.File;
        var reads = file || stream || handle.Kind == Handle.TcpReader;
        var writes = file || stream || handle.Kind == Handle.TcpWriter;
        if (stream && m.Member == "Split" && StdType(HalvesName) is null)
        {
            NotSupported(m.Line, "`Split()` in a file read without `std/`, which declares `TcpHalves` (S9)");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        var timeout = new Slot("timeout", Types.Nullable(Types.Duration), false, false, false);
        (CallKind Kind, List<Slot> Slots, KurzType Success)? method = m.Member switch
        {
            "Read" when reads => (CallKind.FileRead, [new Slot("into", bytes, true, false, false), new Slot("max", Types.Int, false, false, false)], Types.Int),
            "Fill" when reads => (CallKind.FileFill, [new Slot("into", bytes, true, false, false)], Types.Int),
            "Consume" when reads => (CallKind.FileConsume, [new Slot("n", Types.Int, false, false, false)], Types.Void),
            "Seek" when file || stream => (CallKind.FileSeek, [new Slot("offset", Types.Long, false, false, false)], Types.Void),
            "Write" when writes => (CallKind.FileWrite, [new Slot("bytes", bytes, false, false, false)], Types.Void),
            "FlushToDisk" when file => (CallKind.FileFlush, [], Types.Void),
            "Lock" when file => (CallKind.FileLock, [], Types.Void),
            "TryLock" when file => (CallKind.FileTryLock, [], Types.Void),
            "SetLength" when file => (CallKind.FileSetLength, [new Slot("length", Types.Long, false, false, false)], Types.Void),
            "Accept" when listener => (CallKind.TcpAccept, [], Types.TcpStream),
            "Split" when stream => (CallKind.TcpSplit, [], new DataType(StdType(HalvesName)!, [])),
            "SetReadTimeout" when reads && !file => (CallKind.TcpSetReadTimeout, [timeout], Types.Void),
            "SetWriteTimeout" when writes && !file => (CallKind.TcpSetWriteTimeout, [timeout], Types.Void),
            "SetAcceptTimeout" when listener => (CallKind.TcpSetAcceptTimeout, [timeout], Types.Void),
            "ShutdownWrite" when writes && !file => (CallKind.TcpShutdownWrite, [], Types.Void),
            "SetNoDelay" when stream && std is null => (CallKind.TcpSetNoDelay, [new Slot("on", Types.Bool, false, false, false)], Types.Void),
            "WriteWithin" when stream && std is null => (CallKind.TcpWriteWithin, [new Slot("bytes", bytes, false, false, false), new Slot("bound", Types.Duration, false, false, false)], Types.Void),
            "WatchAdded" when file && std is null => (CallKind.DirectoryWatchAdded, [new Slot("folder", Types.String, false, false, false), new Slot("list", Types.Bool, false, false, false), new Slot("names", new ListType(Types.String), true, false, false)], Types.Long),
            "WatchTaken" when file && std is null => (CallKind.DirectoryWatchTaken, [new Slot("marks", new ListType(Types.Long), true, false, false), new Slot("names", new ListType(Types.String), true, false, false), new Slot("nanoseconds", Types.Long, false, false, false)], Types.Bool),
            "WatchEnded" when file && std is null => (CallKind.DirectoryWatchEnded, [new Slot("watch", Types.Long, false, false, false)], Types.Void),
            "Close" => (CallKind.FileClose, [], Types.Void),
            _ => null,
        };
        if (method is not { } f)
        {
            var other = (handle.Kind, m.Member) switch // S9: a member of the stream that its other half has
            {
                (Handle.TcpReader, "Write" or "SetWriteTimeout" or "ShutdownWrite") => ", which the half that writes has, the `TcpWriter` that `Split()` gave with it",
                (Handle.TcpWriter, "Read" or "Fill" or "Consume" or "SetReadTimeout") => ", which the half that reads has, the `TcpReader` that `Split()` gave with it",
                _ => "",
            };
            Report(ErrorIds.UnknownName, m.Line, $"{Types.A(handle)} has no member `{m.Member}`{other} (S3 to S5, S9, S24, S27, S31 to S33, V10)");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        if (RefusesTypeArguments(c, $"`{m.Member}`"))
        {
            return Typed.Error;
        }

        var candidate = new Candidate { Slots = f.Slots, Result = Types.Union([f.Success, IoError]) };
        return Record(c, f.Kind, Call([candidate], c, null, out var picked), picked);
    }

    /// <summary> S16: <c>f.Lines()</c>, which stands as the collection of a <c>for</c> loop alone (section 12): there its result is the
    /// loop's outcome, <c>void</c> with the cases a pull fails with, <c>IoError</c> and <c>InvalidUtf8</c>, which the loop takes whole
    /// (<see cref="CheckForIn"/>); anywhere else it is <c>syntax</c>, E4's id, which S16 proposes. S22: <c>Stdin.Lines()</c>, of <paramref
    /// name="kind"/> <see cref="CallKind.StdinLines"/>, the same (section 12, assumed).
    /// </summary>
    private Typed CheckLines(CallExpression c, CallKind kind, string call)
    {
        if (!ReferenceEquals(c, loopSource))
        {
            Report(ErrorIds.Syntax, c.Line, $"{call} stands as the collection of a `for` loop alone (S16{(kind == CallKind.StdinLines ? ", S22" : "")})");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        if (RefusesTypeArguments(c, "`Lines`"))
        {
            return Typed.Error;
        }

        var candidate = new Candidate { Slots = [], Result = Types.Union([Types.Void, IoError, new DataType(dataTypes["InvalidUtf8"], [])]) };
        return Record(c, kind, Call([candidate], c, null, out var picked), picked);
    }

    /// <summary>S22, S41: the five functions of <c>Stdin</c>, as the refusals of a name it does not have and of <c>Stdin</c> as a value list them.</summary>
    private const string StdinFunctions = "`Stdin.Lines()` as the collection of a `for` loop, `Stdin.ReadLine()`, `Stdin.Read(mut into, max)`, `Stdin.ReadAll()` and `Stdin.ReadKey()`";

    /// <summary> V10: the rules of the functions of a name every file sees (<see cref="IsBuiltInName"/>) that is called on and is no value, as the texts of an unknown function of the name cite
    /// them, for the text "is no value" of thirteen names (section 12), of <c>Path</c>, whose functions came after them, and of <c>SameBuild</c>; null for every other name. <c>Stdin</c> lists
    /// its functions (S22), the names of R18 have texts of their own (<c>IntrinsicNameAsValue</c>), and a type's or a function's name is <c>syntax</c> (E4, F11).
    /// </summary>
    private static string? FunctionsOnly(string name) => name switch
    {
        "File" or "Directory" or "TcpListener" or "TcpStream" or "TcpReader" or "TcpWriter" => "S2, S6 to S9, S15",
        "Path" => "S35",
        "Stdout" or "Stderr" => "S42",
        "Environment" => "S13, S14",
        "Log" => "P1",
        "Hint" => "F18",
        "SameBuild" => "H13",
        "Sha256" or "Md5" or "Crc32" or "Hmac" => "H1 to H4",
        "Hex" => "H2, H7",
        "FixedTime" => "H4",
        _ => null,
    };

    /// <summary> S22: the members of <c>Stdin</c>, Rust's <c>io::stdin()</c> in Kurz's casing (section 12): <c>Stdin.Lines()</c>, as a
    /// file's (<see cref="CheckLines"/>); <c>Stdin.ReadAll()</c>, what is left, a <c>Bytes | IoError</c>; <c>Stdin.Read(mut into, max)</c>,
    /// which appends as <c>f.Read</c> does (S3); and <c>Stdin.ReadLine()</c>, one line, a <c>string? | IoError | InvalidUtf8</c>,
    /// <c>null</c> at the end, which a call yields whole, its success being nullable (N8); S41: <c>Stdin.ReadKey()</c>, one key of the
    /// terminal, a <c>KeyPress | IoError</c> (section 12). <c>Stdin.IsTerminal</c> is a value (S42).
    /// </summary>
    private Typed CheckStdinFunction(MemberAccess m, CallExpression c)
    {
        if (m.Member == "Lines")
        {
            return CheckLines(c, CallKind.StdinLines, "`Stdin.Lines()`");
        }

        var bytes = new ListType(Types.Byte);
        (CallKind Kind, List<Slot> Slots, KurzType Result)? function = m.Member switch
        {
            "ReadAll" => (CallKind.StdinReadAll, [], Types.Union([bytes, IoError])),
            "Read" => (CallKind.StdinRead, [new Slot("into", bytes, true, false, false), new Slot("max", Types.Int, false, false, false)], Types.Union([Types.Int, IoError])),
            "ReadLine" => (CallKind.StdinReadLine, [], Types.Union([Types.Nullable(Types.String), IoError, new DataType(dataTypes["InvalidUtf8"], [])])),
            "ReadKey" => (CallKind.StdinReadKey, [], Types.Union([new DataType(dataTypes["KeyPress"], []), IoError])),
            _ => null,
        };
        if (function is not { } f)
        {
            Report(ErrorIds.UnknownName, m.Line, m.Member == "IsTerminal"
                ? ReadWithout("Stdin.IsTerminal")
                : $"`Stdin` has no function `{m.Member}`: its functions are {StdinFunctions} (S22, V10)");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        if (RefusesTypeArguments(c, $"`Stdin.{m.Member}`"))
        {
            return Typed.Error;
        }

        return Record(c, f.Kind, Call([new Candidate { Slots = f.Slots, Result = f.Result }], c, null, out var picked), picked);
    }

    // S42, V10: a call of a value that is read without `()`
    private static string ReadWithout(string value) => $"`{value}` is a value and is read without `()` (S42, V10)";

    /// <summary> S42: the one function of <c>Stdout</c>, <c>Stdout.ClearScreen()</c>, which clears the screen of the terminal and does nothing
    /// where the output is none, with no failure to handle; <c>Stderr</c> has none (section 12).
    /// </summary>
    private Typed CheckOutputFunction(string stream, MemberAccess m, CallExpression c)
    {
        if (stream != "Stdout" || m.Member != "ClearScreen")
        {
            Report(ErrorIds.UnknownName, m.Line, m.Member == "IsTerminal"
                ? ReadWithout($"{stream}.IsTerminal")
                : $"`{stream}` has no function `{m.Member}` (S42, V10)");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        if (RefusesTypeArguments(c, "`Stdout.ClearScreen`"))
        {
            return Typed.Error;
        }

        return Record(c, CallKind.StdoutClearScreen, Call([new Candidate { Slots = [], Result = Types.Void }], c, null, out var picked), picked);
    }

    // ---- the parts of a path (chapter 13) ----------------------------------------------------------------

    /// <summary> S35: the four functions of <c>Path</c>, under C#'s names, over a path that is a <c>string</c> as every call on a file
    /// takes it (section 12): <c>GetDirectoryName(path)</c>, <c>GetFileName(path)</c>, <c>GetExtension(path)</c> and <c>Combine(path1,
    /// path2)</c>, each a <c>string</c> and none with a failure.
    /// </summary>
    private Typed CheckPathFunction(MemberAccess m, CallExpression c)
    {
        Slot Text(string name) => new(name, Types.String, false, false, false);
        (CallKind Kind, List<Slot> Slots)? function = m.Member switch
        {
            "GetDirectoryName" => (CallKind.PathDirectoryName, [Text("path")]),
            "GetFileName" => (CallKind.PathFileName, [Text("path")]),
            "GetExtension" => (CallKind.PathExtension, [Text("path")]),
            "Combine" => (CallKind.PathCombine, [Text("path1"), Text("path2")]),
            _ => null,
        };
        if (function is not { } f)
        {
            Report(ErrorIds.UnknownName, m.Line, $"`Path` has no function `{m.Member}` (S35, V10)");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        if (RefusesTypeArguments(c, $"`Path.{m.Member}`"))
        {
            return Typed.Error;
        }

        return Record(c, f.Kind, Call([new Candidate { Slots = f.Slots, Result = Types.String }], c, null, out var picked), picked);
    }

    // ---- the command line and the environment (chapter 13) -----------------------------------------------

    /// <summary> S13: <c>Environment.Args()</c>, the program's arguments with its name first, as Rust's <c>std::env::args()</c> (section 12); S14:
    /// <c>Environment.Variable(name)</c>, a variable of the environment or the case <c>EnvError</c>, as Rust's <c>env::var</c> (section 12); S23:
    /// <c>Environment.Exit(code)</c>, the end of the process with an <c>int</c> code, as C#'s <c>Environment.Exit</c> and Rust's
    /// <c>std::process::exit</c> (section 12), after which no path goes on (<see cref="IsExit"/>); S28: <c>Environment.Sleep(time)</c>, a wait of a
    /// <c>duration</c>, as Rust's <c>std::thread::sleep</c> (section 12); S36: <c>Environment.CurrentDirectory</c>, which the parser reads as a call
    /// without <c>()</c>, the directory the process stands in or the case <c>IoError</c> (section 12); S37: <c>Environment.NextSignal()</c>, a wait for
    /// the next signal the program gets, a <c>Signal</c> (section 12); S44: <c>Environment.ProcessPath()</c>, the path of the program's own executable
    /// or the case <c>IoError</c>, as Rust's <c>current_exe</c> (section 12).
    /// </summary>
    private Typed CheckEnvironmentFunction(MemberAccess m, CallExpression c)
    {
        (CallKind Kind, List<Slot> Slots, KurzType Result)? function = m.Member switch
        {
            "Args" => (CallKind.EnvironmentArgs, [], new ListType(Types.String)),
            "Variable" => (CallKind.EnvironmentVariable, [new Slot("name", Types.String, false, false, false)], Types.Union([Types.String, new DataType(dataTypes["EnvError"], [])])),
            "Exit" => (CallKind.EnvironmentExit, [new Slot("code", Types.Int, false, false, false)], Types.Void),
            "Sleep" => (CallKind.EnvironmentSleep, [new Slot("time", Types.Duration, false, false, false)], Types.Void),
            "NextSignal" => (CallKind.EnvironmentNextSignal, [], new EnumType(enums["Signal"])),
            "CurrentDirectory" when c.Read => (CallKind.EnvironmentCurrentDirectory, [], Types.Union([Types.String, IoError])),
            "ProcessPath" => (CallKind.EnvironmentProcessPath, [], Types.Union([Types.String, IoError])),
            _ => null,
        };
        if (function is not { } f)
        {
            Report(ErrorIds.UnknownName, m.Line, m.Member is "ProcessorCount" or "CurrentDirectory"
                ? $"`Environment.{m.Member}` is a value and is read without `()` ({(m.Member == "ProcessorCount" ? "S34" : "S36")}, V10)"
                : $"`Environment` has no function `{m.Member}` (S13, S14, V10)");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        if (RefusesTypeArguments(c, $"`Environment.{m.Member}`"))
        {
            return Typed.Error;
        }

        var candidate = new Candidate { Slots = f.Slots, Result = f.Result };
        return Record(c, f.Kind, Call([candidate], c, null, out var picked), picked);
    }
}
