using System.Text;
using Kurz.Compiler.Build;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using UnionType = Kurz.Compiler.Semantics.UnionType;

namespace Kurz.Compiler.Emit;

/// <summary> Files and sockets (chapter 13; design record, section 12). A file, a listener and a stream are the address of their handle's block: the count of the values that hold
/// it, 8 bytes, its descriptor, 4 bytes, a listener's port, 4 bytes, from its 16th byte the path or the address it was opened with, a string of which the block holds a count, from
/// its 32nd byte the address of the buffer a file's lines are read through, null until the first pull, the position of its first byte not taken yet and the count of the bytes read
/// into it, 4 bytes each, and the word of the lock a pull takes, 4 bytes (S16), and from its 52nd byte the word of the calls in flight on it and of the mark a <c>Close</c> leaves,
/// 4 bytes (S5, <see cref="InFlightAt"/>), from its 56th byte the room of its reader's buffer, 8 bytes (<see cref="ReaderRoom"/>), and from its 64th byte the handle after it and
/// the one before it in the list of the handles of its heap, 8 bytes each (<see cref="NewHandle"/>); 80 bytes, the size the runtime's <c>HandleListed</c> names, whose list the
/// standard library walks by the descriptor, the word of the calls in flight and the two links. A stream a listener's <c>Accept</c> gives holds the listener's address (S9). The
/// last value that lets go of it closes the descriptor no <c>Close</c> marked, ignoring an error of the close, as Rust's <c>Drop</c> of a <c>File</c> ignores it, lets go of the
/// path, frees the buffer and the block (S5), and the free of the heap that holds it closes it so where no value let go of it, at the crash of the code that held it or the end of
/// the actor whose fields held it (section 12: <c>std.HandlesClosed</c>). A call on a file calls the runtime of its target, whose result is a number of 0 or more or a failure
/// below 0, which the runtime's <c>ErrorKind</c> and <c>ErrorCode</c> read into an <c>IoError</c> with the path the call was about (S1); the runtime of Windows gives the same
/// functions for files, directories and sockets, its failure the code of Windows below 0 (for sockets).
/// </summary>
public sealed partial class Emitter
{
    /// <summary> S22: the handle of the program's standard input, a block of a handle's layout (<see cref="HandleSize"/>) that the module
    /// holds, but for the links of a heap's list, since no heap holds it: descriptor 0, the path <c>&lt;stdin&gt;</c> its <c>IoError</c>
    /// names, and the one reader's state (<see cref="ReaderAt"/>) that every read and pull of the process goes through, under the reader's
    /// lock, as Rust's <c>Stdin</c> holds one <c>BufReader</c> behind a <c>Mutex</c> (section 12). No value holds it and no <c>Close</c>
    /// marks it, so it lasts as long as the process, with the buffer of its reader (section 12, assumed: "`Stdin` having no `Close`"),
    /// which is made in the heap of that reader, outside the heap of the code that reads first (<see cref="BufferAllocate"/>; issue K771).
    /// It holds the room of its reader's buffer as every handle does (<see cref="ReaderRoom"/>).
    /// </summary>
    private const string StdinHandle = "@kz.stdin";

    /// <summary>
    /// S19, S22: where a handle holds the room of its reader's buffer, 8 bytes after the reader's state and the word of its calls in
    /// flight: 0 while the buffer is none or the <see cref="LineBuffer"/> bytes a fill makes, else the bytes of the buffer that
    /// <see cref="KeepRest"/> made for the bytes it kept, those of a <c>ReadAll</c> of standard input that failed part-way or of a
    /// <c>WaitWithOutput()</c> that gave an <c>IoError</c>, so that the next one, and the handle's last holder, free it with its size.
    /// </summary>
    private const int ReaderRoom = 56;

    /// <summary>S22: the path an <c>IoError</c> of standard input names (section 12, assumed).</summary>
    private const string StdinPath = "<stdin>";

    /// <summary>The bytes of a handle's block, the two links of its heap's list among them, which the runtime's <c>HandleListed</c> names too.</summary>
    private const string HandleSize = "80";

    /// <summary>The bytes of the buffer a file's lines are read through, as Rust's <c>BufReader</c> reads 8 KiB at a time (S16).</summary>
    private const string LineBuffer = "8192";

    /// <summary>
    /// S3, S16: where a handle's block holds the state of its reader, which its reads and a file's lines go through, 20 bytes: the address
    /// of the buffer, null until the first fill or pull, 8 bytes, then the position of the buffer's first byte not taken yet, the count of
    /// the bytes read into it and the word of the lock a read or a pull takes, 4 bytes each. The pull reads nothing else of the handle but
    /// its descriptor, so that whatever holds a descriptor can hold a reader's state.
    /// </summary>
    private const int ReaderAt = 32;

    // a file's state, where a listener has its port: 1 where the handle has the file's lock (S32, `FileLocked` of `runtime/common/`)
    // and 2 where `File.OpenOrCreate` or `File.CreateNew` opened it, to read and to write (S30)
    private const int StateAt = 12;
    private const int ReadsAndWrites = 2;

    /// <summary> S5: where a handle's block holds the word of its calls in flight, 4 bytes: 2 for each call on the handle that runs, between
    /// <see cref="EnterHandle"/> and <see cref="LeaveHandle"/>, and 1 once a <c>Close</c> through any holder marked the handle closed, so that
    /// the call that leaves the word at 1, the last call in flight out or a <c>Close</c> that finds none in flight, releases the descriptor, as
    /// Rust's <c>Arc&lt;File&gt;</c> closes the file with its last clone (against a lock around each call and against keeping the hazard of a
    /// call that reaches a number the system has given another file since).
    /// </summary>
    private const int InFlightAt = 52;

    /// <summary> S5: the result a call on a handle a <c>Close</c> marked gives, the system's error of a descriptor that is not open, Linux's
    /// <c>EBADF</c> (9), and on Windows the code of a handle that is not open, <c>ERROR_INVALID_HANDLE</c> (6).
    /// </summary>
    private string ClosedResult => target == Target.Windows ? "-6" : "-9";

    /// <summary>S9: the runtime's function of the kinds of a failure of a stream's read and write and of a listener's <c>Accept</c>, the calls on a socket that block.</summary>
    private const string SocketKinds = "SocketErrorKind";

    // the fields of a reader's state, from its start
    private const int ReaderBuffer = 0;
    private const int ReaderPosition = 8;
    private const int ReaderCount = 12;
    private const int ReaderLock = 16;

    /// <summary>The bytes a read of a whole file asks room for where its list has none left (S6).</summary>
    private const string ReadAllChunk = "8192";

    /// <summary>
    /// The result of a call on a file being emitted: its union, the case <c>IoError</c>, the slot that takes the value, the block after
    /// it, and the slot of the failure the system's call gave, 0 for none, which the end of the call reads (<see cref="CutAfter"/>).
    /// </summary>
    private sealed record FileOutcome(UnionType Union, DataType Error, string Slot, string Done, string Cut);

    /// <summary>The slot of a call's failure (<see cref="FileOutcome"/>), 0 at the call's start.</summary>
    private string CutSlot()
    {
        var cut = fn.Alloca("i64", "cut");
        fn.Emit($"store i64 0, ptr {cut}");
        return cut;
    }

    /// <summary> A call that waited ended, once it let go of what it held: where the deadline of the code that waits cut its wait, the
    /// failure <paramref name="failure"/> the runtime's mark of it, <c>call-timeout</c> raised at the call's line <paramref
    /// name="line"/> by the runtime's <c>WaitCut</c>, which stops a statement of a <c>parallel</c> block as Z15 says, never an
    /// <c>IoError</c> an <c>else</c> takes (issue K750; design record, section 6).
    /// </summary>
    private void CutAfter(string failure, int line) =>
        fn.Emit($"call void {RuntimeFunction("WaitCut")}(i64 {failure}, {Site(line)})");

    /// <summary>
    /// The IR name of a <c>pub</c> function of the runtime of the target, which a call into the runtime's <c>sys</c> needs: of the
    /// target's file or of the architecture's, which the folder <c>sys</c> reads beside it, as the lock word's
    /// wait and wake by the number of <c>futex</c> on Linux. Where neither file gives it, the error names both files; where more than one
    /// declaration does, which the runtime's check refuses as <c>redeclared</c> (V9), it names each with its file and line.
    /// </summary>
    private string SysFunction(string name)
    {
        // the runtime of Windows imports kernel32's `ReadFile` and `WriteFile`, whose names no function of its own can take (R16)
        name = target == Target.Windows && WindowsNames.TryGetValue(name, out var windows) ? windows : name;
        var found = new[] { sys, arch }.SelectMany(u => u.Tree.Statements.OfType<FunctionDeclaration>()
            .Where(d => d.Name == name && (d.Modifiers & Modifiers.Pub) != 0)
            .Select(d => (Unit: u, Declaration: d)))
            .ToList();
        return found switch
        {
            [var one] => Instance(one.Unit.Model.FunctionOf(one.Declaration), NoMap),
            [] => throw new InvalidOperationException($"neither {sys.File} nor {arch.File} has a `pub` function `{name}`, which a call into the runtime's `sys` needs"),
            _ => throw new InvalidOperationException($"`{name}`, which a call into the runtime's `sys` needs, is a `pub` function at {string.Join(" and at ", found.Select(f => $"{f.Unit.File}:{f.Declaration.Line}"))}, which the folder `sys` reads as one"),
        };
    }

    /// <summary>
    /// The name of the function of the runtime of Windows that a call into the runtime's <c>sys</c> by the name of Linux's reaches, where
    /// the two differ: the read and the write of a descriptor, whose names of Linux the runtime of Windows gives to kernel32's
    /// <c>ReadFile</c> and <c>WriteFile</c>, a C declaration of which no function of the runtime's own may share (R16).
    /// </summary>
    private static readonly Dictionary<string, string> WindowsNames = new(StringComparer.Ordinal) { ["ReadFile"] = "ReadHandle", ["WriteFile"] = "WriteHandle" };

    /// <summary>Whether the data type is <c>IoError</c>, which no file can declare beside the one every file sees (S1, V9).</summary>
    private static bool IsIoError(KurzType type) => type is DataType { Symbol.Name: "IoError" };

    /// <summary>S2 to S9: a call on a path, an address, a file or a socket, whose result is its success or the case <c>IoError</c>.</summary>
    private string EmitFileCall(CallExpression c, CallInfo info)
    {
        var union = (UnionType)Sub(info.Result);
        var outcome = new FileOutcome(union, (DataType)union.Cases.Single(IsIoError), fn.Alloca(Ir(union), "io"), fn.Label("io.done"), CutSlot());
        if (info.Kind is CallKind.FileRead or CallKind.FileFill or CallKind.FileConsume or CallKind.FileSeek or CallKind.FileWrite or CallKind.FileClose or CallKind.TcpAccept or CallKind.TcpSetReadTimeout or CallKind.TcpSetWriteTimeout or CallKind.TcpSetAcceptTimeout
            or CallKind.TcpShutdownWrite or CallKind.TcpSplit or CallKind.TcpSetNoDelay or CallKind.TcpWriteWithin or CallKind.FileFlush or CallKind.FileLock or CallKind.FileTryLock or CallKind.FileSetLength
            or CallKind.DirectoryWatchAdded or CallKind.DirectoryWatchTaken or CallKind.DirectoryWatchEnded)
        {
            var target = ((MemberAccess)Unwrap(c.Callee)).Target;
            var socket = TypeOf(target) is HandleType { Kind: not Handle.File };
            var kinds = socket ? SocketKinds : "ErrorKind";
            var handle = EmitExpression(target);
            if ((socket && info.Kind is CallKind.FileRead or CallKind.FileFill or CallKind.TcpAccept) || info.Kind == CallKind.DirectoryWatchTaken)
            {
                // section 6, issue K1177: the message of an actor whose end was asked for takes no more input
                fn.Emit($"call void {RuntimeFunction("InputStarts")}()");
            }

            switch (info.Kind)
            {
                case CallKind.FileRead:
                    EmitFileRead(c, info, outcome, handle, kinds);
                    break;
                case CallKind.FileFill:
                    EmitFileFill(c, info, outcome, handle, kinds);
                    break;
                case CallKind.FileConsume:
                    EmitFileConsume(c, info, outcome, handle, kinds);
                    break;
                case CallKind.FileSeek:
                    EmitFileSeek(c, info, outcome, handle, kinds);
                    break;
                case CallKind.FileWrite:
                    EmitFileWrite(c, info, outcome, handle, kinds);
                    break;
                case CallKind.FileFlush or CallKind.FileLock or CallKind.FileTryLock:
                    {
                        // S31: what was written to the file forced to the disk; S32: the lock of the file against every other opening of
                        // it, waited for or tried; each a call in flight on the handle (S5)
                        var o = Enter(outcome, handle, kinds);
                        var r = info.Kind == CallKind.FileFlush
                            ? SysCall("FlushFile", $"i32 {HandleDescriptor(handle)}")
                            : fn.Value($"call i64 {RuntimeFunction("FileLocked")}(ptr {handle}, i1 {(info.Kind == CallKind.FileLock ? "true" : "false")})");
                        FailBelowZero(o, r, HandlePath(handle), kinds: kinds);
                        Succeed(o, null);
                        Leave(o, outcome, handle);
                        break;
                    }
                case CallKind.FileSetLength:
                    EmitFileSetLength(c, info, outcome, handle, kinds);
                    break;
                case CallKind.TcpWriteWithin:
                    EmitWriteWithin(c, info, outcome, handle, kinds);
                    break;
                case CallKind.TcpAccept:
                    EmitAccept(outcome, handle, kinds);
                    break;
                case CallKind.DirectoryWatchAdded or CallKind.DirectoryWatchTaken or CallKind.DirectoryWatchEnded:
                    EmitWatchCall(c, info, outcome, handle);
                    break;
                case CallKind.TcpSetReadTimeout or CallKind.TcpSetWriteTimeout or CallKind.TcpSetAcceptTimeout:
                    EmitSetTimeout(c, info, outcome, handle);
                    break;
                case CallKind.TcpShutdownWrite:
                    {
                        // S9: the writes ended by the system's `shutdown`, the descriptor kept, so that the stream still reads; a call in
                        // flight on the handle (S5), so that through a holder of a closed stream it gets the closed handle's error
                        var o = Enter(outcome, handle, "ErrorKind");
                        FailBelowZero(o, SysCall("ShutdownWrite", $"i32 {HandleDescriptor(handle)}"), HandlePath(handle));
                        Succeed(o, null);
                        Leave(o, outcome, handle);
                        break;
                    }
                case CallKind.TcpSplit:
                    EmitSplit(outcome, handle, kinds);
                    break;
                case CallKind.TcpSetNoDelay:
                    {
                        // W11: the system's `TCP_NODELAY` on the stream, which std/'s writer of a streamed response sets, so that each
                        // chunk goes out at once; a call in flight on the handle (S5)
                        var on = Arguments(c, info, _ => Types.Bool, _ => false, _ => null, cConvention: false, owned: false).Single()[(Ir(Types.Bool).Length + 1)..];
                        var o = Enter(outcome, handle, "ErrorKind");
                        FailBelowZero(o, SysCall("SetNoDelay", $"i32 {HandleDescriptor(handle)}, i1 {on}"), HandlePath(handle));
                        Succeed(o, null);
                        Leave(o, outcome, handle);
                        break;
                    }
                default:
                    EmitFileClose(outcome, handle, socket);
                    break;
            }
        }
        else
        {
            var bytes = new ListType(Types.Byte);
            KurzType Parameter(int j) => (info.Kind, j) switch
            {
                (CallKind.FileWriteAll, 1) => bytes,
                (CallKind.TcpConnect, 1) => Types.Duration,
                (CallKind.DirectoryWatchNew, 1) => Types.Bool,
                (CallKind.FileSetMode, 1) => TypeOf(c.Arguments.Where((_, i) => info.Binding[i] == 1).Single().Value), // a `UnixFileMode`
                _ => Types.String,
            };
            var arguments = Arguments(c, info, Parameter, _ => false, _ => null, cConvention: false, owned: false)
                .Select(a => a[(a.IndexOf(' ', StringComparison.Ordinal) + 1)..])
                .ToList();
            EmitPathCall(info.Kind, outcome, arguments);
        }

        fn.Block(outcome.Done);
        CutAfter(fn.Value($"load i64, ptr {outcome.Cut}"), c.Line);
        return fn.Value($"load {Ir(union)}, ptr {outcome.Slot}");
    }

    /// <summary>S2, S6, S7, S8, S30, S31, S38, S39: a function of <c>File</c> or <c>Directory</c> on a path, the error naming the first path; S9: a listener or a stream on an address, the error naming it.</summary>
    private void EmitPathCall(CallKind kind, FileOutcome o, List<string> arguments)
    {
        var path = arguments[0];
        var c = CPath(o, path, path, null);
        switch (kind)
        {
            case CallKind.FileOpen or CallKind.FileCreate or CallKind.FileOpenOrCreate or CallKind.FileCreateOne:
                {
                    var both = kind is CallKind.FileOpenOrCreate or CallKind.FileCreateOne;
                    var r = both
                        ? SysCall(kind == CallKind.FileOpenOrCreate ? "OpenOrCreateFile" : "CreateNewFile", $"ptr {c}")
                        : SysCall("OpenFile", $"ptr {c}, i1 {(kind == CallKind.FileCreate ? "true" : "false")}");
                    FreePath(c, path);
                    FailBelowZero(o, r, path);
                    var opened = NewHandle(fn.Value($"trunc i64 {r} to i32"), path);
                    if (both)
                    {
                        fn.Emit($"store i32 {ReadsAndWrites}, ptr {HandleField(opened, StateAt)}");
                    }

                    Succeed(o, opened);
                    break;
                }

            case CallKind.TcpBind:
                {
                    var port = fn.Alloca("i32", "port");
                    var r = SysCall("Listen", $"ptr {c}, ptr {port}");
                    FreePath(c, path);
                    FailBelowZero(o, r, path);
                    var listener = NewHandle(fn.Value($"trunc i64 {r} to i32"), path);
                    fn.Emit($"store i32 {fn.Value($"load i32, ptr {port}")}, ptr {HandleField(listener, 12)}");
                    Succeed(o, listener);
                    break;
                }

            case CallKind.TcpConnect:
                {
                    // the second form takes its time (S9), the first the runtime's default bound; the socket of a connection in
                    // progress stands on the list of the handles of the code's heap while the connection waits, written there by the
                    // runtime (its `Attempt`) once it opens it, the block holding the mark 1 before, so that a fall closes it (issue K808's like)
                    var unheld = Listed("-1", shut: true);
                    var r = arguments.Count == 2 ? SysCall("ConnectWithin", $"ptr {c}, i64 {arguments[1]}, ptr {unheld}") : SysCall("Connect", $"ptr {c}, ptr {unheld}");
                    Unlisted(unheld);
                    FreePath(c, path);
                    FailBelowZero(o, r, path);
                    Succeed(o, NewHandle(fn.Value($"trunc i64 {r} to i32"), path));
                    break;
                }

            case CallKind.FileReadAll:
                {
                    var list = fn.Alloca("ptr", "bytes");
                    fn.Emit($"store ptr null, ptr {list}");
                    var r = fn.Value($"call i64 {ReadAll()}(ptr {c}, ptr {list})");
                    FreePath(c, path);
                    FailBelowZero(o, r, path, () => Release(fn.Value($"load ptr, ptr {list}"), new ListType(Types.Byte)));
                    Succeed(o, fn.Value($"load ptr, ptr {list}"));
                    break;
                }

            case CallKind.FileWriteAll:
                {
                    // as Rust's `fs::write`: the file created or emptied, every byte written, and the close's error ignored
                    var opened = SysCall("OpenFile", $"ptr {c}, i1 true");
                    FreePath(c, path);
                    FailBelowZero(o, opened, path);
                    var fd = fn.Value($"trunc i64 {opened} to i32");
                    var entry = Listed(fd); // listed while the write waits, so that a fall closes it (issue K808)
                    var (items, count) = BytesOf(arguments[1]);
                    var written = SysCall("WriteFile", $"i32 {fd}, ptr {items}, i64 {count}");
                    Unlisted(entry);
                    SysCall("CloseFile", $"i32 {fd}");
                    FailBelowZero(o, written, path);
                    WriteZeroBelow(o, written, count, path);
                    Succeed(o, null);
                    break;
                }

            case CallKind.FileRename:
                {
                    var to = arguments[1];
                    var c2 = CPath(o, to, path, () => FreePath(c, path));
                    var r = SysCall("RenameFile", $"ptr {c}, ptr {c2}");
                    FreePath(c, path);
                    FreePath(c2, to);
                    FailBelowZero(o, r, path);
                    Succeed(o, null);
                    break;
                }

            case CallKind.FileCreateLink or CallKind.DirectoryCreateLink:
                {
                    // the text of the link is what the system keeps of it, which it reads at no making (S38)
                    var target = arguments[1];
                    var text = CPath(o, target, path, () => FreePath(c, path));
                    var r = SysCall("CreateLink", $"ptr {c}, ptr {text}, i1 {(kind == CallKind.DirectoryCreateLink ? "true" : "false")}");
                    FreePath(c, path);
                    FreePath(text, target);
                    FailBelowZero(o, r, path);
                    Succeed(o, null);
                    break;
                }

            case CallKind.FileLinkTarget:
                {
                    var target = fn.Alloca("%kz.str", "target");
                    fn.Emit($"store %kz.str {StringValue(string.Empty)}, ptr {target}");
                    var r = SysCall("LinkTarget", $"ptr {c}, ptr {target}");
                    FreePath(c, path);
                    FailBelowZero(o, r, path);
                    var link = fn.Label("link");
                    var none = fn.Label("link.none");
                    fn.CondBranch(fn.Value($"icmp ne i64 {r}, 0"), link, none);
                    fn.Block(link);
                    var success = (UnionType)o.Union.Cases[0]; // the `string?` is the one success, the text of a link or no link
                    Succeed(o, MakeUnion(success, Types.String, fn.Value($"load %kz.str, ptr {target}")));
                    fn.Block(none);
                    Succeed(o, MakeUnion(success, Types.Null, "zeroinitializer"));
                    break;
                }

            case CallKind.FileKindOf or CallKind.FileGetMode:
                {
                    // the byte of `st_mode`, as the creation of a directory takes it
                    var modeAt = SysCall("StatModeAt", "");
                    var r = SysCall(kind == CallKind.FileKindOf ? "EntryKind" : "ModeOf", $"ptr {c}, i64 {modeAt}");
                    FreePath(c, path);
                    FailBelowZero(o, r, path);
                    Succeed(o, fn.Value($"trunc i64 {r} to {Ir(o.Union.Cases[0])}"));
                    break;
                }

            case CallKind.FileSetMode:
                {
                    var r = SysCall("SetMode", $"ptr {c}, i32 {arguments[1]}");
                    FreePath(c, path);
                    FailBelowZero(o, r, path);
                    Succeed(o, null);
                    break;
                }

            case CallKind.DirectoryWatchNew:
                {
                    var r = SysCall("WatchNew", $"ptr {c}, i1 {arguments[1]}");
                    FreePath(c, path);
                    FailBelowZero(o, r, path, kinds: "WatchErrorKind");
                    Succeed(o, NewHandle(fn.Value($"trunc i64 {r} to i32"), path));
                    break;
                }

            case CallKind.DirectoryCreate:
                {
                    var count = fn.Value($"and i64 {fn.Value($"extractvalue %kz.str {path}, 1")}, 9223372036854775807"); // without the mark of a block
                    // the byte of `st_mode` in the architecture's `struct stat`, which its file gives on Linux; the runtime of Windows
                    // gives 0, which its creation does not read
                    var modeAt = SysCall("StatModeAt", "");
                    var r = SysCall("CreateDirectories", $"ptr {c}, i64 {count}, i64 {modeAt}");
                    FreePath(c, path);
                    FailBelowZero(o, r, path);
                    Succeed(o, null);
                    break;
                }

            case CallKind.FileModified:
                {
                    var nanoseconds = fn.Alloca("i64", "modified");
                    var r = SysCall("FileModified", $"ptr {c}, ptr {nanoseconds}");
                    FreePath(c, path);
                    FailBelowZero(o, r, path);
                    Succeed(o, fn.Value($"load i64, ptr {nanoseconds}"));
                    break;
                }

            case CallKind.DirectoryList:
                {
                    var names = new ListType(Types.String);
                    var list = fn.Alloca("ptr", "names");
                    fn.Emit($"store ptr null, ptr {list}");
                    var r = SysCall("ListDirectory", $"ptr {c}, ptr {list}");
                    FreePath(c, path);
                    FailBelowZero(o, r, path, () => Release(fn.Value($"load ptr, ptr {list}"), names));
                    Succeed(o, fn.Value($"load ptr, ptr {list}"));
                    break;
                }

            default:
                {
                    var (function, success) = kind switch
                    {
                        CallKind.FileDelete => ("DeleteFile", (Func<string, string?>)(_ => null)),
                        CallKind.FileSize => ("FileSize", r => r),
                        CallKind.FileExists => ("FileExists", r => fn.Value($"icmp ne i64 {r}, 0")),
                        CallKind.DirectoryCreateOne => ("CreateDirectory", _ => null),
                        CallKind.DirectoryDelete => ("DeleteDirectory", _ => null),
                        CallKind.DirectoryFlush => ("FlushDirectory", _ => null),
                        _ => throw new InvalidOperationException(kind.ToString()),
                    };
                    var r = SysCall(function, $"ptr {c}");
                    FreePath(c, path);
                    FailBelowZero(o, r, path);
                    Succeed(o, success(r));
                    break;
                }
        }
    }

    /// <summary>
    /// S29: <c>File.ReadAllLines(path)</c>, the standard library's <c>FileReadAllLines</c>, given the path, borrowed for the call, whose
    /// result is the call's, <c>List&lt;string&gt; | IoError | InvalidUtf8</c>.
    /// </summary>
    private string EmitReadAllLines(CallExpression c, CallInfo info)
    {
        Site(c.Line, "allocation", $"{Types.A(new ListType(Types.String))}: the lines of a file");
        var path = Arguments(c, info, _ => Types.String, _ => false, _ => null, cConvention: false, owned: false).Single();
        var result = Sub(info.Result);
        return fn.Value($"call {Ir(result)} {StdFunction("FileReadAllLines")}({path})");
    }

    // S43: the name of the block of each distinct content the program takes in, by its hash
    private readonly Dictionary<string, string> embedded = new(StringComparer.Ordinal);

    /// <summary>
    /// S43: the list of a file's bytes as constant data of the module, a block that is never freed and whose count carries the mark, as a list
    /// that keywords fill has it (<see cref="EntryList"/>): a call gives it with no copy, and a write to it copies it first (M3). One content
    /// stands there once, however many calls and files give it (assumed). A list of no bytes takes no block.
    /// </summary>
    private string EmbeddedList(byte[] bytes)
    {
        if (bytes.Length == 0)
        {
            return "null";
        }

        var key = System.Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
        if (!embedded.TryGetValue(key, out var name))
        {
            embedded.Add(key, name = $"@embed.{Number(embedded.Count)}");
            var count = Number(bytes.Length);
            module.Global($"{name} = private unnamed_addr constant {{ i64, i32, i32, [{count} x i8] }} {{ i64 {Number(long.MinValue)}, i32 {count}, i32 {count}, [{count} x i8] c{IrModule.Quote(bytes)} }}");
        }

        return name;
    }

    /// <summary>
    /// S43: <c>Directory.Embed(path)</c>: a map made at the call, a key a literal and a value the list of a file's bytes, neither of which is
    /// copied. The keys of a map's hash are the process's own (M9), so that no map is data of the module.
    /// </summary>
    private string EmitDirectoryEmbed(CallExpression c, CallInfo info)
    {
        var map = (MapType)Sub(info.Result);
        var place = fn.Alloca("ptr", "embedded");
        fn.Emit($"store ptr null, ptr {place}");
        foreach (var (path, bytes) in Model.EmbeddedFolder(c))
        {
            fn.Emit($"call void {SetEntry(map)}(ptr {place}, {Ir(map.Key)} {StringValue(path)}, {Ir(map.Value)} {EmbeddedList(bytes)})");
        }

        return fn.Value($"load ptr, ptr {place}");
    }

    /// <summary> S3: <c>f.Read(mut into, max)</c>: a <c>max</c> below 0 raises <c>index-out-of-range</c>; then the room for <c>max</c> more
    /// bytes is made in <c>into</c>, as <c>Add</c> grows a list, before any byte is read, and the bytes read are added at its end; the kind
    /// of a failure is the one the runtime's function <paramref name="kinds"/> gives (<see cref="FailBelowZero"/>). The read goes through
    /// the handle's buffer of <see cref="LineBuffer"/> bytes (§12), which a loop over a file's lines fills too (S16), under the lock a pull
    /// takes, as Rust's <c>BufReader::read</c> reads (§12): the bytes the buffer holds go first, at most <c>max</c> of them, with no system
    /// call; where it holds none, a <c>max</c> of 8 KiB or more, and one of 0 (assumed), lets the lock go and is read straight into the
    /// list, and a smaller one fills the buffer with one read, the buffer made at the first fill, holding the lock while that read waits,
    /// and takes at most <c>max</c> of what it read. A failed read stores nothing. S5: the read is a call in flight on the handle (<see
    /// cref="Enter"/>), after the room is made, and a socket's read that a <c>Close</c> woke gets the closed handle's error (<see
    /// cref="Woken"/>), the fill's as the straight one's; a fill that finds the handle marked when its read returns keeps none of the rest
    /// in the buffer, so that a <c>Close</c> made while the read waited drops those bytes too.
    /// </summary>
    private void EmitFileRead(CallExpression c, CallInfo info, FileOutcome outer, string handle, string kinds)
    {
        var arguments = Arguments(c, info, j => j == 0 ? new ListType(Types.Byte) : Types.Int, j => j == 0, _ => null, cConvention: false, owned: false);
        var place = arguments[0]["ptr ".Length..];
        var max = arguments[1]["i32 ".Length..];
        var negative = fn.Label("negative");
        var counted = fn.Label("counted");
        fn.CondBranch(fn.Value($"icmp slt i32 {max}, 0"), negative, counted);
        fn.Block(negative);
        Raise(ErrorIds.IndexOutOfRange, c.Line);
        fn.Block(counted);
        var more = fn.Value($"sext i32 {max} to i64");
        var block = Reserve(place, more);
        var o = Enter(outer, handle, kinds);
        var reader = HandleField(handle, ReaderAt);
        var word = ReaderField(reader, ReaderLock);
        void Unlock() => fn.Emit($"call void {UnlockReader()}(ptr {word})");
        void Append(string from, string count) => AppendBytes(block, from, count);

        TakeReader(o, handle, word, kinds);
        var at = fn.Value($"load i32, ptr {ReaderField(reader, ReaderPosition)}");
        var held = fn.Value($"sub i32 {fn.Value($"load i32, ptr {ReaderField(reader, ReaderCount)}")}, {at}");
        var take = fn.Label("take");
        var empty = fn.Label("empty");
        fn.CondBranch(fn.Value($"icmp sgt i32 {held}, 0"), take, empty);

        // the bytes the buffer holds, at most `max` of them, with no system call
        fn.Block(take);
        var buffer = fn.Value($"load ptr, ptr {ReaderField(reader, ReaderBuffer)}");
        var taken = fn.Value($"select i1 {fn.Value($"icmp slt i32 {held}, {max}")}, i32 {held}, i32 {max}");
        Append(fn.Value($"getelementptr i8, ptr {buffer}, i64 {fn.Value($"sext i32 {at} to i64")}"), fn.Value($"sext i32 {taken} to i64"));
        fn.Emit($"store i32 {fn.Value($"add i32 {at}, {taken}")}, ptr {ReaderField(reader, ReaderPosition)}");
        Unlock();
        Succeed(o, taken);

        // none held: a `max` of 8 KiB or more, as Rust's `BufReader` passes such a read by, and one of 0, which waits for no byte, read
        // straight into the list with the lock let go
        fn.Block(empty);
        var straight = fn.Label("straight");
        var fill = fn.Label("fill");
        var large = fn.Value($"icmp sge i32 {max}, {LineBuffer}");
        fn.CondBranch(fn.Value($"or i1 {large}, {fn.Value($"icmp eq i32 {max}, 0")}"), straight, fill);
        fn.Block(straight);
        Unlock();
        var r = EndAtClosedStdin(handle, Woken(handle, SysCall("ReadFile", $"i32 {HandleDescriptor(handle)}, ptr {fn.Value($"call ptr {StdFunction("BytesEnd")}(ptr {block})")}, i64 {more}"), kinds, read: true));
        FailBelowZero(o, r, HandlePath(handle), kinds: kinds);
        fn.Emit($"call void {StdFunction("BytesAdded")}(ptr {block}, i64 {r})");
        Succeed(o, fn.Value($"trunc i64 {r} to i32"));

        // a smaller one: one read of up to 8 KiB into the buffer, made at the first, under the lock, and at most `max` of it taken; the
        // rest kept for the next read, unless a `Close` marked the handle while the read waited (S5)
        fn.Block(fill);
        var (filled, read) = FillBuffer(o, handle, reader, kinds, Unlock);
        var given = fn.Value($"select i1 {fn.Value($"icmp slt i64 {read}, {more}")}, i64 {read}, i64 {more}");
        Append(filled, given);
        var gave = fn.Value($"trunc i64 {given} to i32");
        KeepUnlessMarked(handle, reader, gave, fn.Value($"trunc i64 {read} to i32"));
        Unlock();
        Succeed(o, gave);
        Leave(o, outer, handle);
    }

    /// <summary> S24: <c>s.Fill(mut into)</c>, as Rust's <c>BufRead::fill_buf</c> (§12): the bytes the handle's buffer holds are appended
    /// to <c>into</c>, all of them, with no system call, and none is consumed; where it holds none, the buffer is filled first, as a
    /// <c>Read</c> below 8 KiB fills it (<see cref="FillBuffer"/>), and all that read gave is appended and kept from the buffer's start.
    /// The room in the list is made for the bytes appended, as <c>Add</c> grows a list. The count appended is the result, 0 at the end of
    /// the file or the stream (assumed, as a <c>Read</c>'s). A call in flight on the handle (S5), whose fill, where a <c>Close</c> marked
    /// the handle while its read waited, gives all it read and keeps none of it, having no <c>max</c>, where a <c>Read</c>'s fill gives at
    /// most <c>max</c> of it (assumed).
    /// </summary>
    private void EmitFileFill(CallExpression c, CallInfo info, FileOutcome outer, string handle, string kinds)
    {
        var arguments = Arguments(c, info, _ => new ListType(Types.Byte), _ => true, _ => null, cConvention: false, owned: false);
        var place = arguments[0]["ptr ".Length..];
        var o = Enter(outer, handle, kinds);
        var reader = HandleField(handle, ReaderAt);
        var word = ReaderField(reader, ReaderLock);
        void Unlock() => fn.Emit($"call void {UnlockReader()}(ptr {word})");
        TakeReader(o, handle, word, kinds);
        var at = fn.Value($"load i32, ptr {ReaderField(reader, ReaderPosition)}");
        var held = fn.Value($"sub i32 {fn.Value($"load i32, ptr {ReaderField(reader, ReaderCount)}")}, {at}");
        var take = fn.Label("fill.held");
        var empty = fn.Label("fill.empty");
        fn.CondBranch(fn.Value($"icmp sgt i32 {held}, 0"), take, empty);

        // the bytes the buffer holds, all of them, with no system call, its position left where it is
        fn.Block(take);
        var count = fn.Value($"sext i32 {held} to i64");
        var from = fn.Value($"getelementptr i8, ptr {fn.Value($"load ptr, ptr {ReaderField(reader, ReaderBuffer)}")}, i64 {fn.Value($"sext i32 {at} to i64")}");
        AppendBytes(Reserve(place, count), from, count);
        Unlock();
        Succeed(o, held);

        // none held: one read of up to 8 KiB into the buffer, all of it appended and kept from the buffer's start
        fn.Block(empty);
        var (filled, read) = FillBuffer(o, handle, reader, kinds, Unlock);
        AppendBytes(Reserve(place, read), filled, read);
        var gave = fn.Value($"trunc i64 {read} to i32");
        KeepUnlessMarked(handle, reader, "0", gave);
        Unlock();
        Succeed(o, gave);
        Leave(o, outer, handle);
    }

    /// <summary> S24: <c>s.Consume(n)</c>, as Rust's <c>BufRead::consume</c> (§12): the first <c>n</c> bytes the handle's buffer holds are
    /// dropped, under the lock, with no system call. An <c>n</c> below 0 raises <c>index-out-of-range</c>, as a <c>Read</c>'s <c>max</c>
    /// below 0 does, and so does one past the bytes the buffer holds, the bound Rust's <c>consume</c> states held as C#'s
    /// <c>PipeReader.AdvanceTo</c> holds it (§12, both bounds). A call in flight on the handle (S5), so that a closed handle gives its
    /// error.
    /// </summary>
    private void EmitFileConsume(CallExpression c, CallInfo info, FileOutcome outer, string handle, string kinds)
    {
        var arguments = Arguments(c, info, _ => Types.Int, _ => false, _ => null, cConvention: false, owned: false);
        var n = arguments[0]["i32 ".Length..];
        var negative = fn.Label("negative");
        var counted = fn.Label("counted");
        fn.CondBranch(fn.Value($"icmp slt i32 {n}, 0"), negative, counted);
        fn.Block(negative);
        Raise(ErrorIds.IndexOutOfRange, c.Line);
        fn.Block(counted);
        var o = Enter(outer, handle, kinds);
        var reader = HandleField(handle, ReaderAt);
        var word = ReaderField(reader, ReaderLock);
        TakeReader(o, handle, word, kinds);
        var position = ReaderField(reader, ReaderPosition);
        var at = fn.Value($"load i32, ptr {position}");
        var held = fn.Value($"sub i32 {fn.Value($"load i32, ptr {ReaderField(reader, ReaderCount)}")}, {at}");
        var past = fn.Label("consume.past");
        var within = fn.Label("consume.within");
        fn.CondBranch(fn.Value($"icmp sgt i32 {n}, {held}"), past, within);
        fn.Block(past);
        fn.Emit($"call void {UnlockReader()}(ptr {word})");
        Raise(ErrorIds.IndexOutOfRange, c.Line);
        fn.Block(within);
        fn.Emit($"store i32 {fn.Value($"add i32 {at}, {n}")}, ptr {position}");
        fn.Emit($"call void {UnlockReader()}(ptr {word})");
        Succeed(o, null);
        Leave(o, outer, handle);
    }

    /// <summary>The one argument of a call that names a place in a file, a <c>long</c>, below 0 <c>index-out-of-range</c> before the call enters the handle (S27, S33).</summary>
    private string EmitPlaceInFile(CallExpression c, CallInfo info)
    {
        var place = Arguments(c, info, _ => Types.Long, _ => false, _ => null, cConvention: false, owned: false)[0]["i64 ".Length..];
        var negative = fn.Label("negative");
        var counted = fn.Label("counted");
        fn.CondBranch(fn.Value($"icmp slt i64 {place}, 0"), negative, counted);
        fn.Block(negative);
        Raise(ErrorIds.IndexOutOfRange, c.Line);
        fn.Block(counted);
        return place;
    }

    /// <summary>
    /// S33: <c>f.SetLength(length)</c>: a <c>length</c> below 0 raises <c>index-out-of-range</c>, as an offset of a <c>Seek</c> does; then the
    /// position goes back over the bytes the buffer holds, as before a write (<see cref="RewindLocked"/>), and the runtime's
    /// <c>SetFileLength</c> sets the length and moves a position behind it to the end, both under one hold of the lock of the handle's buffer,
    /// so that a fill through another holder reads nothing between them that the call cuts, and no read after it gives such a byte (section
    /// 12, assumed); a call in flight on the handle (S5).
    /// </summary>
    private void EmitFileSetLength(CallExpression c, CallInfo info, FileOutcome outer, string handle, string kinds)
    {
        var length = EmitPlaceInFile(c, info);
        var o = Enter(outer, handle, kinds);
        var word = ReaderField(HandleField(handle, ReaderAt), ReaderLock);
        TakeReader(o, handle, word, kinds);
        fn.Emit($"call void {RewindLocked()}(ptr {handle})");
        var r = SysCall("SetFileLength", $"i32 {HandleDescriptor(handle)}, i64 {length}");
        fn.Emit($"call void {UnlockReader()}(ptr {word})");
        FailBelowZero(o, r, HandlePath(handle), kinds: kinds);
        Succeed(o, null);
        Leave(o, outer, handle);
    }

    /// <summary> S27: <c>f.Seek(offset)</c>: an <c>offset</c> below 0 raises <c>index-out-of-range</c> before the call enters the
    /// handle, as a <c>Read</c>'s <c>max</c> below 0 does (section 12); then the runtime's <c>Seek</c>, the system's <c>lseek</c> from
    /// the start, whose success drops the bytes the buffer holds, as <c>BufReader::seek</c> discards them (section 12), under the lock
    /// of the handle's buffer, so that a fill through another holder puts no bytes of the old position after it, and whose failure keeps
    /// the buffer, as Rust's <c>BufReader::seek</c> keeps it where the inner seek fails (section 12, assumed); a call in flight on the
    /// handle (S5).
    /// </summary>
    private void EmitFileSeek(CallExpression c, CallInfo info, FileOutcome outer, string handle, string kinds)
    {
        var offset = EmitPlaceInFile(c, info);
        var o = Enter(outer, handle, kinds);
        var reader = HandleField(handle, ReaderAt);
        var word = ReaderField(reader, ReaderLock);
        TakeReader(o, handle, word, kinds);
        var r = SysCall("Seek", $"i32 {HandleDescriptor(handle)}, i64 {offset}");
        FailBelowZero(o, r, HandlePath(handle), () => fn.Emit($"call void {UnlockReader()}(ptr {word})"), kinds);
        fn.Emit($"store i32 0, ptr {ReaderField(reader, ReaderPosition)}");
        fn.Emit($"store i32 0, ptr {ReaderField(reader, ReaderCount)}");
        fn.Emit($"call void {UnlockReader()}(ptr {word})");
        Succeed(o, null);
        Leave(o, outer, handle);
    }

    /// <summary>
    /// S3, S24: the fill of the handle's empty buffer that a <c>Read</c> below 8 KiB and a <c>Fill</c> make, under the lock the caller
    /// holds: the buffer made at the first fill, where the handle's buffers are made (<see cref="BufferAllocate"/>), then one read of up
    /// to <see cref="LineBuffer"/> bytes into it, a socket's woken by a
    /// <c>Close</c> (<see cref="Woken"/>), standard input's written down for a fall of its code (<see cref="StdinRead"/>), whose failure
    /// lets the lock go (<paramref name="unlock"/>) and stores nothing; the buffer and the count read, an <c>i64</c>.
    /// </summary>
    private (string Buffer, string Read) FillBuffer(FileOutcome o, string handle, string reader, string kinds, Action unlock)
    {
        var slot = ReaderField(reader, ReaderBuffer);
        var none = fn.Label("unbuffered");
        var made = fn.Label("buffered");
        fn.CondBranch(fn.Value($"icmp eq ptr {fn.Value($"load ptr, ptr {slot}")}, null"), none, made);
        fn.Block(none);
        fn.Emit($"store ptr {fn.Value($"call ptr {BufferAllocate(handle == StdinHandle)}(i64 {LineBuffer})")}, ptr {slot}");
        fn.Branch(made);
        fn.Block(made);
        var filled = fn.Value($"load ptr, ptr {slot}");
        var arguments = $"i32 {HandleDescriptor(handle)}, ptr {filled}, i64 {LineBuffer}";
        var given = handle == StdinHandle ? StdinRead(reader, "null", arguments) : SysCall("ReadFile", arguments);
        var read = EndAtClosedStdin(handle, Woken(handle, given, kinds, read: true));
        FailBelowZero(o, read, HandlePath(handle), unlock, kinds);
        return (filled, read);
    }

    /// <summary>
    /// S22, S3, S16: a read of standard input with the <paramref name="arguments"/> of the runtime's <c>ReadFile</c>, made with the lock
    /// of its <paramref name="reader"/> held, between the runtime's <c>StdinWaits</c> and <c>StdinWaited</c>, so that a fall of the code
    /// while the read waits on the pool of threads for blocking calls gives the lock back and keeps the bytes of the list at
    /// <paramref name="taken"/>, those the code took before it, <c>null</c> for none (issue K857), as Rust's <c>StdinLock</c> gives it back in
    /// its <c>Drop</c>; the read's result.
    /// </summary>
    private string StdinRead(string reader, string taken, string arguments)
    {
        fn.Emit($"call void {RuntimeFunction("StdinWaits")}(ptr {reader}, ptr {taken})");
        var read = SysCall("ReadFile", arguments);
        fn.Emit($"call void {RuntimeFunction("StdinWaited")}(i64 {read})");
        return read;
    }

    /// <summary>
    /// S5: the <paramref name="position"/> and the <paramref name="count"/>, <c>i32</c>s, that a fill leaves in the handle's buffer for
    /// the calls after it, unless a <c>Close</c> marked the handle while the fill's read waited, so that the bytes it read go with the
    /// close as the bytes the buffer held do.
    /// </summary>
    private void KeepUnlessMarked(string handle, string reader, string position, string count)
    {
        var kept = fn.Label("kept");
        var done = fn.Label("filled");
        var mark = fn.Value($"and i32 {fn.Value($"load atomic i32, ptr {HandleField(handle, InFlightAt)} monotonic, align 4")}, 1");
        fn.CondBranch(fn.Value($"icmp eq i32 {mark}, 0"), kept, done);
        fn.Block(kept);
        fn.Emit($"store i32 {position}, ptr {ReaderField(reader, ReaderPosition)}");
        fn.Emit($"store i32 {count}, ptr {ReaderField(reader, ReaderCount)}");
        fn.Branch(done);
        fn.Block(done);
    }

    /// <summary><paramref name="count"/> bytes, an <c>i64</c>, at <paramref name="from"/> added at the end of the list of bytes <paramref name="block"/>, for which <see cref="Reserve"/> made room.</summary>
    private void AppendBytes(string block, string from, string count)
    {
        module.Declare("declare void @llvm.memcpy.p0.p0.i64(ptr, ptr, i64, i1)");
        fn.Emit($"call void @llvm.memcpy.p0.p0.i64(ptr {fn.Value($"call ptr {StdFunction("BytesEnd")}(ptr {block})")}, ptr {from}, i64 {count}, i1 false)");
        fn.Emit($"call void {StdFunction("BytesAdded")}(ptr {block}, i64 {count})");
    }

    /// <summary>
    /// The write of the handle <paramref name="handle"/> about to be made (S30): its position moved back over the bytes read ahead (<see cref="RewindLocked"/>) under the lock of its buffer, which a handle that <c>File.OpenOrCreate</c>
    /// did not open does not take; a wait for that lock that ended without it ends the call (<see cref="TakeReader"/>).
    /// </summary>
    private void Rewind(FileOutcome o, string handle, string kinds)
    {
        var rewind = Helper("rewind.reader", "i64", ["ptr"], () =>
        {
            var word = ReaderField(HandleField("%a0", ReaderAt), ReaderLock);
            var both = fn.Label("reads.and.writes");
            var locked = fn.Label("rewind.locked");
            var end = fn.Label("rewind.end");
            var failed = fn.Label("rewind.failed");
            fn.CondBranch(fn.Value($"icmp ne i32 {fn.Value($"and i32 {fn.Value($"load i32, ptr {HandleField("%a0", StateAt)}")}, {ReadsAndWrites}")}, 0"), both, end);
            fn.Block(both);
            var taken = fn.Value($"call i64 {LockReader()}(ptr {word})");
            fn.CondBranch(fn.Value($"icmp slt i64 {taken}, 0"), failed, locked);
            fn.Block(failed);
            fn.Return($"i64 {taken}");
            fn.Block(locked);
            fn.Emit($"call void {RewindLocked()}(ptr %a0)");
            fn.Emit($"call void {UnlockReader()}(ptr {word})");
            fn.Branch(end);
            fn.Block(end);
            fn.Return("i64 0");
        });
        FailBelowZero(o, fn.Value($"call i64 {rewind}(ptr {handle})"), HandlePath(handle), kinds: kinds);
    }

    /// <summary>
    /// S30: the helper that moves the position of the file of the handle at <c>%a0</c> back to where the program's reading stands, before a
    /// write or a <c>SetLength</c> (S33): where the handle's buffer holds bytes no read took, the runtime's <c>SeekBack</c> by their count, and
    /// the buffer emptied, as C#'s <c>FileStream</c> moves it and Rust's <c>BufReader</c> leaves it to the program, under the buffer's lock,
    /// which the caller holds, as a <c>Seek</c>
    /// drops them (<see cref="EmitFileSeek"/>). A file that cannot seek, a FIFO, keeps them (section 12, assumed). A handle whose
    /// reads left nothing makes no call of the system, and one that neither <c>File.OpenOrCreate</c> nor <c>File.CreateNew</c> opened does nothing here: the system
    /// refuses the write of a file opened to read, whose buffer stays, and a file opened to write has none.
    /// </summary>
    private string RewindLocked() => Helper("rewind.locked.reader", "void", ["ptr"], () =>
    {
        var reader = HandleField("%a0", ReaderAt);
        var ahead = fn.Label("ahead");
        var moved = fn.Label("moved");
        var both = fn.Label("reads.and.writes");
        var end = fn.Label("rewind.end");
        fn.CondBranch(fn.Value($"icmp ne i32 {fn.Value($"and i32 {fn.Value($"load i32, ptr {HandleField("%a0", StateAt)}")}, {ReadsAndWrites}")}, 0"), both, end);
        fn.Block(both);
        var held = fn.Value($"sub i32 {fn.Value($"load i32, ptr {ReaderField(reader, ReaderCount)}")}, {fn.Value($"load i32, ptr {ReaderField(reader, ReaderPosition)}")}");
        fn.CondBranch(fn.Value($"icmp sgt i32 {held}, 0"), ahead, end);
        fn.Block(ahead);
        var r = SysCall("SeekBack", $"i32 {HandleDescriptor("%a0")}, i64 {fn.Value($"sext i32 {held} to i64")}");
        fn.CondBranch(fn.Value($"icmp slt i64 {r}, 0"), end, moved);
        fn.Block(moved);
        fn.Emit($"store i32 0, ptr {ReaderField(reader, ReaderPosition)}");
        fn.Emit($"store i32 0, ptr {ReaderField(reader, ReaderCount)}");
        fn.Branch(end);
        fn.Block(end);
        fn.Return(null);
    });

    /// <summary>S4: <c>f.Write(bytes)</c>, every byte, a write of which the system takes none <c>WriteZero</c>; a file's first moves the position back over the bytes read ahead (S30, <see cref="Rewind"/>), a stream having none; the kind of a failure as <see cref="EmitFileRead"/> gives it; a call in flight on the handle (S5).</summary>
    private void EmitFileWrite(CallExpression c, CallInfo info, FileOutcome outer, string handle, string kinds)
    {
        var list = Arguments(c, info, _ => new ListType(Types.Byte), _ => false, _ => null, cConvention: false, owned: false).Single()["ptr ".Length..];
        var (items, count) = BytesOf(list);
        var o = Enter(outer, handle, kinds);
        if (kinds != SocketKinds)
        {
            Rewind(o, handle, kinds);
        }

        var r = Woken(handle, SysCall("WriteFile", $"i32 {HandleDescriptor(handle)}, ptr {items}, i64 {count}"), kinds, read: false);
        var path = HandlePath(handle);
        FailBelowZero(o, r, path, kinds: kinds);
        WriteZeroBelow(o, r, count, path);
        Succeed(o, null);
        Leave(o, outer, handle);
    }

    /// <summary>
    /// <c>s.WriteWithin(bytes, bound)</c> of <c>std/</c>: every byte, as <see cref="EmitFileWrite"/> writes them, within <c>bound</c> for
    /// the whole write, the runtime's <c>WriteWithin</c> setting <c>SO_SNDTIMEO</c> to what remains of it before each call of the system,
    /// the server's write of a response held to its rate (section 12); a call in flight on the handle (S5).
    /// </summary>
    private void EmitWriteWithin(CallExpression c, CallInfo info, FileOutcome outer, string handle, string kinds)
    {
        var arguments = Arguments(c, info, j => j == 0 ? new ListType(Types.Byte) : Types.Duration, _ => false, _ => null, cConvention: false, owned: false);
        var (items, count) = BytesOf(arguments[0]["ptr ".Length..]);
        var bound = arguments[1]["i64 ".Length..];
        var o = Enter(outer, handle, kinds);
        var r = Woken(handle, SysCall("WriteWithin", $"i32 {HandleDescriptor(handle)}, ptr {items}, i64 {count}, i64 {bound}"), kinds, read: false);
        var path = HandlePath(handle);
        FailBelowZero(o, r, path, kinds: kinds);
        WriteZeroBelow(o, r, count, path);
        Succeed(o, null);
        Leave(o, outer, handle);
    }

    /// <summary>
    /// S9: a stream's <c>SetReadTimeout(timeout)</c> or <c>SetWriteTimeout(timeout)</c>, or a listener's <c>SetAcceptTimeout(timeout)</c>:
    /// the runtime's <c>SetTimeout</c> with <c>SO_RCVTIMEO</c> (20), which bounds a read and an <c>accept</c> (socket(7)), or
    /// <c>SO_SNDTIMEO</c> (21), the nanoseconds of the time, and whether there is one, <c>null</c> being no bound; a call in flight on the handle (S5).
    /// </summary>
    private void EmitSetTimeout(CallExpression c, CallInfo info, FileOutcome outer, string handle)
    {
        var nullable = Types.Nullable(Types.Duration);
        var time = Arguments(c, info, _ => nullable, _ => false, _ => null, cConvention: false, owned: false).Single()[(Ir(nullable).Length + 1)..];
        var bounded = fn.Value($"xor i1 {IsCase(Tag(time, nullable), nullable, Types.Null)}, true");
        var nanoseconds = fn.Value($"select i1 {bounded}, i64 {Payload(time, nullable, Types.Duration)}, i64 0");
        var option = info.Kind == CallKind.TcpSetWriteTimeout ? "21" : "20";
        var o = Enter(outer, handle, "ErrorKind");
        var r = SysCall("SetTimeout", $"i32 {HandleDescriptor(handle)}, i32 {option}, i64 {nanoseconds}, i1 {bounded}");
        FailBelowZero(o, r, HandlePath(handle));
        Succeed(o, null);
        Leave(o, outer, handle);
    }

    /// <summary>
    /// S5: <c>f.Close()</c>, the handle marked closed for every holder (<see cref="CloseHandle"/>), so that every later call, a second
    /// <c>Close</c> and a pull among them, gets the system's error of a descriptor that is not open; the descriptor released at once, the
    /// error of that close given, where no call is in flight on the handle, and else by the last call in flight out, a
    /// <paramref name="socket"/> shut down so that a call that blocks on it ends at once.
    /// </summary>
    private void EmitFileClose(FileOutcome o, string handle, bool socket)
    {
        var r = fn.Value($"call i64 {CloseHandle()}(ptr {handle}, i1 {(socket ? "true" : "false")})");
        FailBelowZero(o, r, HandlePath(handle));
        Succeed(o, null);
    }

    /// <summary>
    /// S40: a call of <c>std/</c>'s <c>DirectoryWatcher</c> on the watch it holds, by the runtime's function of the same name: a folder
    /// inside watched and its names listed, the changes taken or waited for, and a folder's watch ended; the kind of a failure is the one
    /// the runtime's <c>WatchErrorKind</c> gives, and the call is in flight on the handle (S5).
    /// </summary>
    private void EmitWatchCall(CallExpression c, CallInfo info, FileOutcome outer, string handle)
    {
        const string Kinds = "WatchErrorKind";
        var texts = new ListType(Types.String);
        KurzType Parameter(int j) => (info.Kind, j) switch
        {
            (CallKind.DirectoryWatchAdded, 0) => Types.String,
            (CallKind.DirectoryWatchAdded, 1) => Types.Bool,
            (CallKind.DirectoryWatchTaken, 0) => new ListType(Types.Long),
            (CallKind.DirectoryWatchAdded, 2) or (CallKind.DirectoryWatchTaken, 1) => texts,
            _ => Types.Long,
        };
        bool Changed(int j) => info.Kind switch
        {
            CallKind.DirectoryWatchAdded => j == 2,
            CallKind.DirectoryWatchTaken => j < 2,
            _ => false,
        };
        var arguments = Arguments(c, info, Parameter, Changed, _ => null, cConvention: false, owned: false);
        var o = Enter(outer, handle, Kinds);
        var descriptor = $"i32 {HandleDescriptor(handle)}";
        var address = HandlePath(handle);
        if (info.Kind == CallKind.DirectoryWatchAdded)
        {
            var folder = arguments[0][(Ir(Types.String).Length + 1)..];
            var path = CPath(o, folder, address, null);
            var r = SysCall("WatchAdded", $"{descriptor}, ptr {path}, {arguments[1]}, {arguments[2]}");
            FreePath(path, folder);
            FailBelowZero(o, r, address, kinds: Kinds);
            Succeed(o, r);
        }
        else
        {
            var taken = info.Kind == CallKind.DirectoryWatchTaken;
            var r = SysCall(taken ? "WatchTaken" : "WatchEnded", $"{descriptor}, {string.Join(", ", arguments)}");
            FailBelowZero(o, r, address, kinds: Kinds);
            Succeed(o, taken ? fn.Value($"icmp ne i64 {r}, 0") : null);
        }

        Leave(o, outer, handle);
    }

    /// <summary>
    /// S9: a listener's <c>Accept()</c>, a stream that holds the listener's address on a count of its own, which
    /// <see cref="NewHandle"/> takes, so that the address outlives the listener's block; the kind of a failure is the one the
    /// runtime's function <paramref name="kinds"/> gives (<see cref="FailBelowZero"/>); a call in flight on the listener (S5).
    /// </summary>
    private void EmitAccept(FileOutcome outer, string handle, string kinds)
    {
        var o = Enter(outer, handle, kinds);
        var r = Woken(handle, SysCall("Accept", $"i32 {HandleDescriptor(handle)}"), kinds, read: false);
        var address = HandlePath(handle);
        FailBelowZero(o, r, address, kinds: kinds);
        Succeed(o, NewHandle(fn.Value($"trunc i64 {r} to i32"), address));
        Leave(o, outer, handle);
    }

    /// <summary> S9: <c>stream.Split()</c>, by the runtime's <c>StreamSplit</c> for the stream at <paramref name="handle"/>: a
    /// <c>TcpHalves</c> of the two halves it made, the one that reads with the stream's descriptor and the bytes its buffer holds, the one
    /// that writes with a descriptor of its own of the same connection, and the stream closed as by <c>Close</c> for every value that holds
    /// it; 1 on a stream a <c>Close</c> marked, whose error is the closed handle's (S5).
    /// </summary>
    private void EmitSplit(FileOutcome o, string handle, string kinds)
    {
        var halves = fn.Alloca("[2 x ptr]", "halves");
        var made = fn.Value($"call i64 {RuntimeFunction("StreamSplit")}(ptr {handle}, ptr {halves})");
        var result = fn.Value($"select i1 {fn.Value($"icmp eq i64 {made}, 1")}, i64 {ClosedResult}, i64 {made}");
        FailBelowZero(o, result, HandlePath(handle), kinds: kinds);
        var type = Ir(o.Union.Cases[0]);
        var reads = fn.Value($"insertvalue {type} undef, ptr {fn.Value($"load ptr, ptr {halves}")}, 0");
        var writer = fn.Value($"load ptr, ptr {fn.Value($"getelementptr ptr, ptr {halves}, i64 1")}");
        Succeed(o, fn.Value($"insertvalue {type} {reads}, ptr {writer}, 1"));
    }

    /// <summary>M9, M5: <c>list.Clear()</c>, through the place of the list's variable or of the field a path from one ends at; a builder's, as its <c>Bytes</c>' (X15).</summary>
    private string? EmitListClear(CallExpression c)
    {
        var member = (MemberAccess)Unwrap(c.Callee);
        var list = TypeOf(member.Target) is TextBuilderType ? BuilderBytes : (ListType)TypeOf(member.Target);
        var clear = Helper($"clear.{Lower.Mangle(list)}", "void", ["ptr"], () =>
        {
            // a block other values hold is let go of, and the list holds none (M3); one it alone holds lets go of its items and keeps its room
            var block = fn.Value("load ptr, ptr %a0");
            var shared = fn.Label("shared");
            var own = fn.Label("own");
            fn.CondBranch(fn.Value($"call i1 {StdFunction("ListShared")}(ptr {block})"), shared, own);
            fn.Block(shared);
            Release(block, list);
            fn.Emit("store ptr null, ptr %a0");
            fn.Return(null);
            fn.Block(own);
            if (Counted(list.Element))
            {
                EachItem(block, list.Element, item => Release(item, list.Element));
            }

            fn.Emit($"call void {StdFunction("ListClear")}(ptr {block})");
            fn.Return(null);
        });
        fn.Emit($"call void {clear}(ptr {CollectionPlace(member.Target)})");
        return null;
    }

    // ---- the pieces of a call ------------------------------------------------------------------------

    /// <summary>A call of the runtime of the target that gives an <c>i64</c>.</summary>
    private string SysCall(string function, string arguments) => fn.Value($"call i64 {SysFunction(function)}({arguments})");

    /// <summary>
    /// The path as C reads it, which the caller gives back with <see cref="FreePath"/>; a path that holds a NUL byte ends the call with
    /// <c>InvalidInput</c> and the number 0 with <paramref name="named"/>, the call's first path, after <paramref name="before"/>.
    /// </summary>
    private string CPath(FileOutcome o, string path, string named, Action? before)
    {
        var copy = fn.Value($"call ptr {RuntimeFunction("CPath")}(%kz.str {path})");
        var nul = fn.Label("path.nul");
        var ok = fn.Label("path");
        fn.CondBranch(fn.Value($"icmp eq ptr {copy}, null"), nul, ok);
        fn.Block(nul);
        before?.Invoke();
        Fail(o, KindValue(o.Error, "InvalidInput"), "0", named);
        fn.Block(ok);
        return copy;
    }

    private void FreePath(string copy, string path) => fn.Emit($"call void {RuntimeFunction("FreePath")}(ptr {copy}, %kz.str {path})");

    /// <summary>
    /// A failure, a result below 0, ends the call with its <c>IoError</c> after <paramref name="before"/>, its kind the one the runtime's
    /// function <paramref name="kinds"/> gives, <c>ErrorKind</c>, or <c>SocketErrorKind</c> for a stream's read and write and a listener's <c>Accept</c> (S9); the code
    /// goes on with a result of 0 or more.
    /// </summary>
    private void FailBelowZero(FileOutcome o, string result, string path, Action? before = null, string kinds = "ErrorKind")
    {
        var failed = fn.Label("io.failed");
        var ok = fn.Label("io.ok");
        fn.CondBranch(fn.Value($"icmp slt i64 {result}, 0"), failed, ok);
        fn.Block(failed);
        fn.Emit($"store i64 {result}, ptr {o.Cut}");
        before?.Invoke();
        Fail(o, fn.Value($"call {Ir(Layout.Fields(o.Error)[0])} {SysFunction(kinds)}(i64 {result})"), fn.Value($"call i32 {SysFunction("ErrorCode")}(i64 {result})"), path);
        fn.Block(ok);
    }

    /// <summary>S4: fewer bytes written than <paramref name="count"/>, which a write that took none leaves, ends the call with <c>WriteZero</c> and the number 0.</summary>
    private void WriteZeroBelow(FileOutcome o, string written, string count, string path)
    {
        var failed = fn.Label("write.zero");
        var ok = fn.Label("written");
        fn.CondBranch(fn.Value($"icmp slt i64 {written}, {count}"), failed, ok);
        fn.Block(failed);
        Fail(o, KindValue(o.Error, "WriteZero"), "0", path);
        fn.Block(ok);
    }

    /// <summary>The success of the call, its value null for <c>void</c>.</summary>
    private void Succeed(FileOutcome o, string? value)
    {
        fn.Emit($"store {Ir(o.Union)} {MakeUnion(o.Union, o.Union.Cases[0], value)}, ptr {o.Slot}");
        fn.Branch(o.Done);
    }

    /// <summary>The case <c>IoError</c> of the kind, the number and the path, of which it holds a count (S1).</summary>
    private void Fail(FileOutcome o, string kind, string code, string path)
    {
        Retain(path, Types.String);
        var error = Ir(o.Error);
        var withKind = fn.Value($"insertvalue {error} undef, {Ir(Layout.Fields(o.Error)[0])} {kind}, 0");
        var withCode = fn.Value($"insertvalue {error} {withKind}, i32 {code}, 1");
        var value = fn.Value($"insertvalue {error} {withCode}, %kz.str {path}, 2");
        fn.Emit($"store {Ir(o.Union)} {MakeUnion(o.Union, o.Error, value)}, ptr {o.Slot}");
        fn.Branch(o.Done);
    }

    /// <summary>The stored value of the kind of that name, for an error that is not the system's (S1).</summary>
    private static string KindValue(DataType error, string name)
    {
        var kind = (EnumType)Layout.Fields(error)[0];
        return IntegerText(Lower.EnumStored(kind.Symbol, kind.Symbol.IndexOf(name)), kind);
    }

    /// <summary>The address of the first byte of a list of bytes and their count, an <c>i64</c>.</summary>
    private (string Items, string Count) BytesOf(string list) =>
        (fn.Value($"call ptr {StdFunction("ListItems")}(ptr {list})"), fn.Value($"zext i32 {ListCount(list)} to i64"));

    /// <summary>
    /// The room for <paramref name="more"/> bytes after the items of the list of bytes at <paramref name="place"/>, in a block no other
    /// value holds, stored back there: the block. A count past the largest <c>int</c> and a block the system refuses raise
    /// <c>allocation-failed</c>, as <c>Add</c> does (M9).
    /// </summary>
    private string Reserve(string place, string more)
    {
        var asked = fn.Alloca("i64", "asked");
        fn.Emit($"store i64 0, ptr {asked}");
        var block = fn.Value($"call ptr {StdFunction("BytesReserve")}(ptr {fn.Value($"load ptr, ptr {place}")}, i64 {more}, ptr {asked})");
        Refused(fn.Value($"icmp sgt i64 {fn.Value($"load i64, ptr {asked}")}, 0"), asked);
        fn.Emit($"store ptr {block}, ptr {place}");
        return block;
    }

    /// <summary>
    /// S6: the helper that reads the whole file at the C path in <c>%a0</c> into the list of bytes at <c>%a1</c>, as Rust's
    /// <c>fs::read</c> reads it: the room for the size the system names for the open file (<c>DescriptorSize</c>, <c>BytesHint</c>),
    /// made at once, as <c>fs::read</c> reserves the size the file's metadata gives, then the piece <c>BytesPiece</c> gives, read again
    /// while a read gives bytes, the descriptor on the list of the handles of the code's heap while it reads (<see cref="Listed"/>), the
    /// file closed after, its error ignored. A list full at that size, or at the largest <c>int</c> of
    /// items, reads one byte more, as Rust's <c>read_to_end</c> reads a probe where its <c>Vec</c> is full at the room it started with:
    /// none is the end of the file, and one is added after room for it is made, which grows the list past that size as
    /// <c>read_to_end</c> grows its <c>Vec</c> and, past the limit, raises <c>allocation-failed</c> as an <c>Add</c> past it does (M9).
    /// 0, or the failure of the open or of a read.
    /// </summary>
    private string ReadAll() => Helper("file.read.all", "i64", ["ptr", "ptr"], () =>
    {
        var opened = SysCall("OpenFile", "ptr %a0, i1 false");
        var failed = fn.Label("failed");
        var open = fn.Label("open");
        fn.CondBranch(fn.Value($"icmp slt i64 {opened}, 0"), failed, open);
        fn.Block(failed);
        fn.Return($"i64 {opened}");
        fn.Block(open);
        var fd = fn.Value($"trunc i64 {opened} to i32");
        var entry = Listed(fd); // listed while the reads wait, so that a fall closes it (issue K808)
        var result = fn.Alloca("i64", "result");
        var probe = fn.Alloca("i8", "probe");
        var hint = fn.Value($"call i64 {StdFunction("BytesHint")}(i64 {SysCall("DescriptorSize", $"i32 {fd}")})");
        var sized = fn.Label("sized");
        var loop = fn.Label("read");
        var end = fn.Label("end");
        fn.CondBranch(fn.Value($"icmp sgt i64 {hint}, 0"), sized, loop);
        fn.Block(sized);
        Reserve("%a1", hint);
        fn.Branch(loop);
        fn.Block(loop);
        var more = fn.Value($"call i64 {StdFunction("BytesPiece")}(ptr {fn.Value("load ptr, ptr %a1")}, i64 {ReadAllChunk}, i64 {hint})");
        var full = fn.Label("full");
        var room = fn.Label("room");
        fn.CondBranch(fn.Value($"icmp eq i64 {more}, 0"), full, room);
        fn.Block(full);
        var probed = SysCall("ReadFile", $"i32 {fd}, ptr {probe}, i64 1");
        fn.Emit($"store i64 {probed}, ptr {result}");
        var past = fn.Label("past");
        fn.CondBranch(fn.Value($"icmp sle i64 {probed}, 0"), end, past);
        fn.Block(past);
        fn.Emit($"call void {StdFunction("ListAppend")}(ptr {Reserve("%a1", "1")}, ptr {probe}, i64 1, i64 1)");
        fn.Branch(loop);
        fn.Block(room);
        var block = Reserve("%a1", more);
        var r = SysCall("ReadFile", $"i32 {fd}, ptr {fn.Value($"call ptr {StdFunction("BytesEnd")}(ptr {block})")}, i64 {more}");
        fn.Emit($"store i64 {r}, ptr {result}");
        var read = fn.Label("added");
        fn.CondBranch(fn.Value($"icmp sle i64 {r}, 0"), end, read);
        fn.Block(read);
        fn.Emit($"call void {StdFunction("BytesAdded")}(ptr {block}, i64 {r})");
        fn.Branch(loop);
        fn.Block(end);
        Unlisted(entry);
        SysCall("CloseFile", $"i32 {fd}");
        fn.Return($"i64 {fn.Value($"load i64, ptr {result}")}");
    });

    // ---- standard input --------------------------------------------------------------------------------

    /// <summary> S22: the handle of standard input (<see cref="StdinHandle"/>), declared once, at the start of a program, for Linux or
    /// for Windows (S11), in one of whose files the checker read a call on <c>Stdin</c>, its value made in the module, so that no code
    /// runs to make it.
    /// </summary>
    private void DeclareStdin()
    {
        if (!units.Any(u => u.Model.ReadsStdin))
        {
            return;
        }

        var (pointer, length) = module.String(StdinPath);
        module.Global($"{StdinHandle} = internal global {{ i64, i32, i32, %kz.str, ptr, i32, i32, i32, i32, i64 }} {{ i64 1, i32 0, i32 0, %kz.str {{ ptr {pointer}, i64 {Number(length)} }}, ptr null, i32 0, i32 0, i32 0, i32 0, i64 0 }}, align 8");
    }

    /// <summary>S22, S41: <c>Stdin.Read(mut into, max)</c>, <c>Stdin.ReadLine()</c>, <c>Stdin.ReadAll()</c> and <c>Stdin.ReadKey()</c>, each a call in flight on the handle of standard input (<see cref="StdinHandle"/>), as a call on a file's is (S5).</summary>
    private string EmitStdinCall(CallExpression c, CallInfo info)
    {
        var union = (UnionType)Sub(info.Result);
        var outcome = new FileOutcome(union, (DataType)union.Cases.Single(IsIoError), fn.Alloca(Ir(union), "stdin"), fn.Label("stdin.done"), CutSlot());
        switch (info.Kind)
        {
            case CallKind.StdinRead:
                EmitFileRead(c, info, outcome, StdinHandle, "ErrorKind"); // as `f.Read` does (S3)
                break;
            case CallKind.StdinReadLine:
                EmitReadLine(outcome);
                break;
            case CallKind.StdinReadKey:
                EmitReadKey(outcome);
                break;
            default:
                EmitReadRest(outcome);
                break;
        }

        fn.Block(outcome.Done);
        CutAfter(fn.Value($"load i64, ptr {outcome.Cut}"), c.Line);
        return fn.Value($"load {Ir(union)}, ptr {outcome.Slot}");
    }

    /// <summary>
    /// S41: <c>Stdin.ReadKey()</c>, the runtime's <c>KeyTaken</c> under the lock of the reader of standard input: the key's kind in the lowest
    /// 8 bits, which is the number of the value of <c>KeyKind</c>, and its character above them, which stands in the <c>KeyPress</c> beside the
    /// kind <c>Character</c>, 0, alone; or the <c>IoError</c> of a wait that failed, <c>Unsupported</c> where the input is no terminal.
    /// </summary>
    private void EmitReadKey(FileOutcome outer)
    {
        var o = Enter(outer, StdinHandle, "ErrorKind");
        var reader = HandleField(StdinHandle, ReaderAt);
        var word = ReaderField(reader, ReaderLock);
        TakeReader(o, StdinHandle, word, "ErrorKind");
        var key = fn.Value($"call i64 {RuntimeFunction("KeyTaken")}(ptr {reader})");
        fn.Emit($"call void {UnlockReader()}(ptr {word})");
        FailBelowZero(o, key, HandlePath(StdinHandle));
        var press = (DataType)o.Union.Cases[0];
        var fields = Layout.Fields(press);
        var character = (UnionType)fields[1];
        var kind = fn.Value($"trunc i64 {key} to i8");
        var letter = MakeUnion(character, Types.Char, fn.Value($"trunc i64 {fn.Value($"lshr i64 {key}, 8")} to i32"));
        var none = MakeUnion(character, Types.Null, "zeroinitializer");
        var given = fn.Value($"select i1 {fn.Value($"icmp eq i8 {kind}, 0")}, {Ir(character)} {letter}, {Ir(character)} {none}");
        var withKind = fn.Value($"insertvalue {Ir(press)} undef, {Ir(fields[0])} {kind}, 0");
        Succeed(o, fn.Value($"insertvalue {Ir(press)} {withKind}, {Ir(character)} {given}, 1"));
        Leave(o, outer, StdinHandle);
    }

    /// <summary>S42: <c>Stdout.ClearScreen()</c>, the runtime's <c>ScreenClear</c>, between the lines that other threads print.</summary>
    private string EmitClearScreen()
    {
        fn.Emit($"call void {RuntimeFunction("ScreenClear")}()");
        return string.Empty;
    }

    /// <summary>
    /// S22: <c>Stdin.ReadLine()</c>, one pull of a line through the reader of standard input (<see cref="PullLine"/>), as a round of
    /// <c>Stdin.Lines()</c> pulls it (section 12, assumed: "`ReadLine` reading a line as the loop does, from the same buffer"): the line;
    /// <c>null</c> at the end; <c>InvalidUtf8</c> for bytes that are not UTF-8, which are taken, so that the next read goes on after them;
    /// or the <c>IoError</c> of a failed read.
    /// </summary>
    private void EmitReadLine(FileOutcome outer)
    {
        var o = Enter(outer, StdinHandle, "ErrorKind");
        var line = fn.Alloca("%kz.str", "line");
        fn.Emit($"store %kz.str {StringValue(string.Empty)}, ptr {line}");
        var at = fn.Alloca("i32", "at");
        var r = EndAtClosedStdin(StdinHandle, fn.Value($"call i64 {PullLine(stdin: true)}(ptr {HandleField(StdinHandle, 8)}, ptr {HandleField(StdinHandle, ReaderAt)}, ptr {line}, ptr {at})"));
        FailBelowZero(o, r, HandlePath(StdinHandle));
        var given = fn.Label("line.given");
        var end = fn.Label("line.end");
        var invalid = fn.Label("line.invalid");
        fn.Terminate($"switch i64 {r}, label %{invalid} [ i64 1, label %{given} i64 0, label %{end} ]");
        fn.Block(given);
        var success = (UnionType)o.Union.Cases[0]; // D9: the `string?` is the one success, a line or the end
        Succeed(o, MakeUnion(success, Types.String, fn.Value($"load %kz.str, ptr {line}")));
        fn.Block(end);
        Succeed(o, MakeUnion(success, Types.Null, "zeroinitializer"));
        fn.Block(invalid);
        var data = o.Union.Cases.Single(c => c is DataType { Symbol.Name: "InvalidUtf8" });
        var position = fn.Value($"insertvalue {Ir(data)} undef, i32 {fn.Value($"load i32, ptr {at}")}, 0");
        fn.Emit($"store {Ir(o.Union)} {MakeUnion(o.Union, data, position)}, ptr {o.Slot}");
        fn.Branch(o.Done);
        Leave(o, outer, StdinHandle);
    }

    /// <summary> S22: <c>Stdin.ReadAll()</c>, what is left of standard input, as Rust's <c>read_to_end</c> on <c>Stdin</c> reads it under
    /// the lock (section 12, assumed: "`Stdin.ReadAll()` giving `Bytes | IoError`"): the bytes the reader's buffer holds first, all of them
    /// taken, then the descriptor read to its end (<see cref="ReadRest"/>), with the reader's lock held throughout, so that no pull takes a
    /// line from between them. A read that fails gives its <c>IoError</c>, and the bytes taken before it go back to the reader's buffer,
    /// which the next read takes first (<see cref="KeepRest"/>), as Rust's <c>read_to_end</c> leaves them in its caller's <c>Vec</c>
    /// (section 12).
    /// </summary>
    private void EmitReadRest(FileOutcome outer)
    {
        var o = Enter(outer, StdinHandle, "ErrorKind");
        var list = fn.Alloca("ptr", "bytes");
        fn.Emit($"store ptr null, ptr {list}");
        var reader = HandleField(StdinHandle, ReaderAt);
        var word = ReaderField(reader, ReaderLock);
        TakeReader(o, StdinHandle, word, "ErrorKind");
        var at = fn.Value($"load i32, ptr {ReaderField(reader, ReaderPosition)}");
        var count = fn.Value($"load i32, ptr {ReaderField(reader, ReaderCount)}");
        var held = fn.Value($"sub i32 {count}, {at}");
        var take = fn.Label("rest.held");
        var read = fn.Label("rest.read");
        fn.CondBranch(fn.Value($"icmp sgt i32 {held}, 0"), take, read);
        fn.Block(take);
        var bytes = fn.Value($"sext i32 {held} to i64");
        var block = Reserve(list, bytes);
        var buffer = fn.Value($"load ptr, ptr {ReaderField(reader, ReaderBuffer)}");
        AppendBytes(block, fn.Value($"getelementptr i8, ptr {buffer}, i64 {fn.Value($"sext i32 {at} to i64")}"), bytes);
        fn.Emit($"store i32 {count}, ptr {ReaderField(reader, ReaderPosition)}");
        fn.Branch(read);
        fn.Block(read);
        var r = EndAtClosedStdin(StdinHandle, fn.Value($"call i64 {ReadRest()}(ptr {StdinHandle}, ptr {list})"));
        var failed = fn.Label("rest.failed");
        var through = fn.Label("rest.through");
        fn.CondBranch(fn.Value($"icmp slt i64 {r}, 0"), failed, through);
        fn.Block(failed);
        KeepRest(StdinHandle, reader, fn.Value($"load ptr, ptr {list}"));
        fn.Branch(through);
        fn.Block(through);
        fn.Emit($"call void {UnlockReader()}(ptr {word})");
        FailBelowZero(o, r, HandlePath(StdinHandle), () => Release(fn.Value($"load ptr, ptr {list}"), new ListType(Types.Byte)));
        Succeed(o, fn.Value($"load ptr, ptr {list}"));
        Leave(o, outer, StdinHandle);
    }

    /// <summary> S22, S19: the bytes of the list <paramref name="block"/> put in the buffer of <paramref name="handle"/>'s reader from its
    /// start, under the lock the caller holds, so that the next read, pull or <c>ReadAll</c> takes them first: those a <c>ReadAll</c> of
    /// standard input took before its read failed (section 12), and those a <c>WaitWithOutput()</c> that gave an <c>IoError</c> gathered
    /// of a pipe. The bytes hold every byte the buffer held before the call, so none is left in it. A buffer with less room than the
    /// bytes, or none, is made again with the room of the larger of the bytes and <see cref="LineBuffer"/>, which a fill reads into, and
    /// its room kept in the handle (<see cref="ReaderRoom"/>), the old buffer freed with its own, each where the handle's buffers are made
    /// (<see cref="BufferAllocate"/>, <see cref="BufferFree"/>). No byte taken, nothing is put.
    /// </summary>
    private void KeepRest(string handle, string reader, string block)
    {
        var stdin = handle == StdinHandle;
        var count = fn.Value($"sext i32 {fn.Value($"call i32 {StdFunction("ListCount")}(ptr {block})")} to i64");
        var some = fn.Label("keep.some");
        var done = fn.Label("keep.done");
        fn.CondBranch(fn.Value($"icmp sgt i64 {count}, 0"), some, done);
        fn.Block(some);
        var slot = ReaderField(reader, ReaderBuffer);
        var roomField = HandleField(handle, ReaderRoom);
        var buffer = fn.Value($"load ptr, ptr {slot}");
        var kept = fn.Value($"load i64, ptr {roomField}");
        var room = fn.Value($"select i1 {fn.Value($"icmp eq i64 {kept}, 0")}, i64 {LineBuffer}, i64 {kept}");
        var small = fn.Label("keep.small");
        var fits = fn.Label("keep.fits");
        fn.CondBranch(fn.Value($"or i1 {fn.Value($"icmp eq ptr {buffer}, null")}, {fn.Value($"icmp slt i64 {room}, {count}")}"), small, fits);
        fn.Block(small);
        var grown = fn.Value($"select i1 {fn.Value($"icmp sgt i64 {count}, {LineBuffer}")}, i64 {count}, i64 {LineBuffer}");
        var made = fn.Value($"call ptr {BufferAllocate(stdin)}(i64 {grown})");
        var free = fn.Label("keep.free");
        var stored = fn.Label("keep.stored");
        fn.CondBranch(fn.Value($"icmp ne ptr {buffer}, null"), free, stored);
        fn.Block(free);
        fn.Emit($"call void {BufferFree(stdin)}(ptr {buffer}, i64 {room})");
        fn.Branch(stored);
        fn.Block(stored);
        fn.Emit($"store ptr {made}, ptr {slot}");
        fn.Emit($"store i64 {grown}, ptr {roomField}");
        fn.Branch(fits);
        fn.Block(fits);
        module.Declare("declare void @llvm.memcpy.p0.p0.i64(ptr, ptr, i64, i1)");
        fn.Emit($"call void @llvm.memcpy.p0.p0.i64(ptr {fn.Value($"load ptr, ptr {slot}")}, ptr {fn.Value($"call ptr {StdFunction("ListItems")}(ptr {block})")}, i64 {count}, i1 false)");
        fn.Emit($"store i32 0, ptr {ReaderField(reader, ReaderPosition)}");
        fn.Emit($"store i32 {fn.Value($"trunc i64 {count} to i32")}, ptr {ReaderField(reader, ReaderCount)}");
        fn.Branch(done);
        fn.Block(done);
    }

    /// <summary> S22: the result of a read of standard input, where the system's error of a descriptor that is not open, <c>EBADF</c>, is
    /// the end of the input, 0, as Rust's <c>handle_ebadf</c> reads a descriptor 0 the program's caller closed (section 12), and on
    /// Windows the code of a handle that is not open, <c>ERROR_INVALID_HANDLE</c> (6), a missing standard input's among them, as
    /// <c>handle_ebadf</c> reads that code there (at its default), while a standard input without read access, Windows's 5, stays an
    /// <c>IoError</c>; the result of a read of any other handle as it is. <c>Stdin</c> has no <c>Close</c>, so no mark of one gives
    /// standard input that error (S5).
    /// </summary>
    private string EndAtClosedStdin(string handle, string result) =>
        handle != StdinHandle ? result : fn.Value($"select i1 {fn.Value($"icmp eq i64 {result}, {ClosedResult}")}, i64 0, i64 {result}");

    /// <summary>
    /// S22: the helper that reads the descriptor of the handle of standard input at <c>%a0</c>, whose reader's lock the caller holds, to
    /// its end into the list of bytes at <c>%a1</c>, with room for
    /// <see cref="ReadAllChunk"/> bytes made before each read (<see cref="StdinRead"/>), as Rust's <c>read_to_end</c> reads a stream whose
    /// size it does not know: 0 at the end, where a read gives no byte, or the failed read's result, below 0.
    /// </summary>
    private string ReadRest() => Helper("read.rest", "i64", ["ptr", "ptr"], () =>
    {
        var loop = fn.Label("read");
        fn.Branch(loop);
        fn.Block(loop);
        var block = Reserve("%a1", ReadAllChunk);
        var r = StdinRead(HandleField("%a0", ReaderAt), "%a1", $"i32 {HandleDescriptor("%a0")}, ptr {fn.Value($"call ptr {StdFunction("BytesEnd")}(ptr {block})")}, i64 {ReadAllChunk}");
        var end = fn.Label("end");
        var added = fn.Label("added");
        fn.CondBranch(fn.Value($"icmp sle i64 {r}, 0"), end, added);
        fn.Block(added);
        fn.Emit($"call void {StdFunction("BytesAdded")}(ptr {block}, i64 {r})");
        fn.Branch(loop);
        fn.Block(end);
        fn.Return($"i64 {r}");
    });

    /// <summary>S22: <c>for line in Stdin.Lines() { } else { ... }</c>, the loop of a file's lines (<see cref="EmitLinesLoop"/>) over the handle of standard input (<see cref="StdinHandle"/>), whose reader the reads after the loop go on from.</summary>
    private void EmitForInStdinLines(ForInStatement f, CallExpression call)
    {
        EmitStaticWaits(call.Line); // K20
        EmitLinesLoop(f, (UnionType)Sub(Model.CallOf(call).Result), StdinHandle, HandleField(StdinHandle, 8), HandleField(StdinHandle, ReaderAt), HandlePath(StdinHandle));
    }

    // ---- the lines of a file -------------------------------------------------------------------------

    /// <summary>
    /// S16: <c>for line in f.Lines() { } else { ... }</c>: the loop over the reader the file's handle holds, which holds the file while it
    /// runs, so that it pulls from the file it started with whatever its block assigns; the case <c>IoError</c> names the file's path.
    /// The checker gives <c>Lines()</c> to a <c>File</c> alone (<c>CheckFileMethod</c>), so no socket reaches this loop and a build for
    /// Windows needs no refusal here.
    /// </summary>
    private void EmitForInLines(ForInStatement f, CallExpression call)
    {
        EmitStaticWaits(call.Line); // K20
        var source = ((MemberAccess)Unwrap(call.Callee)).Target;
        var handle = Owned(source);
        regions[^1].Add((handle, TypeOf(source))); // the statement's end, a `return` or a `break` lets go of it
        EmitLinesLoop(f, (UnionType)Sub(Model.CallOf(call).Result), handle, HandleField(handle, 8), HandleField(handle, ReaderAt), HandlePath(handle));
    }

    /// <summary>
    /// S16: a loop over the lines of the descriptor at <paramref name="descriptor"/> through the reader's state at <paramref name="reader"/>
    /// (<see cref="ReaderAt"/>), whose outcome is <paramref name="union"/>, <c>void</c> with the cases <c>IoError</c> and <c>InvalidUtf8</c>.
    /// Each round pulls a line (<see cref="PullLine"/>), which the block's end, a <c>break</c>, a <c>continue</c> and a <c>return</c> let go
    /// of. A pull that fails makes the case of the outcome, an <c>IoError</c> naming <paramref name="path"/>, which the arms of the loop's
    /// <c>else</c> take as a call's (O5), and a case no arm takes leaves the function at the loop's line (O2, O3); after an arm the code goes
    /// on after the loop. Each pull is a call in flight on <paramref name="handle"/> (S5), and one on a handle a <c>Close</c> marked fails as
    /// a read of a descriptor that is not open does.
    /// </summary>
    private void EmitLinesLoop(ForInStatement f, UnionType union, string handle, string descriptor, string reader, string path)
    {
        var outcome = new FileOutcome(union, (DataType)union.Cases.Single(IsIoError), fn.Alloca(Ir(union), "lines"), fn.Label("lines.failed"), CutSlot());
        var slot = fn.Alloca("%kz.str", f.Variable);
        slots[Model.DeclarationOf(f)] = slot;
        var at = fn.Alloca("i32", "at");
        var pulled = fn.Alloca("i64", "pulled");
        var pull = fn.Label("pull");
        var open = fn.Label("pull.open");
        var closed = fn.Label("pull.closed");
        var done = fn.Label("pulled");
        var body = fn.Label("for");
        var invalid = fn.Label("not.utf8");
        var exit = fn.Label("endfor");
        fn.Branch(pull);
        fn.Block(pull);
        fn.Emit($"store %kz.str {StringValue(string.Empty)}, ptr {slot}");
        fn.CondBranch(fn.Value($"call i1 {EnterHandle()}(ptr {handle})"), open, closed);
        fn.Block(open);
        fn.Emit($"store i64 {EndAtClosedStdin(handle, fn.Value($"call i64 {PullLine(handle == StdinHandle)}(ptr {descriptor}, ptr {reader}, ptr {slot}, ptr {at})"))}, ptr {pulled}");
        fn.Emit($"call void {LeaveHandle()}(ptr {handle})");
        fn.Branch(done);
        fn.Block(closed);
        fn.Emit($"store i64 {ClosedResult}, ptr {pulled}");
        fn.Branch(done);
        fn.Block(done);
        var r = fn.Value($"load i64, ptr {pulled}");
        FailBelowZero(outcome, r, path);
        fn.Terminate($"switch i64 {r}, label %{invalid} [ i64 1, label %{body} i64 0, label %{exit} ]");
        fn.Block(body);
        scopes.Add([(slot, Types.String)]); // the round's line, which a `break` and a `continue` let go of with the block's variables
        try
        {
            var turn = TurnLabel(pull); // Z15
            loops.Push((exit, turn, regions.Count, scopes.Count - 1));
            EmitBlock(f.Body);
            loops.Pop();
            if (!fn.Terminated)
            {
                LetGoOf(scopes[^1]);
            }

            Turned(turn, pull, f.Line);
            if (!fn.Terminated)
            {
                fn.Branch(pull);
            }
        }
        finally
        {
            scopes.RemoveAt(scopes.Count - 1);
        }

        fn.Block(invalid);
        var data = union.Cases.Single(c => c is DataType { Symbol.Name: "InvalidUtf8" });
        var position = fn.Value($"insertvalue {Ir(data)} undef, i32 {fn.Value($"load i32, ptr {at}")}, 0");
        fn.Emit($"store {Ir(union)} {MakeUnion(union, data, position)}, ptr {outcome.Slot}");
        fn.Branch(outcome.Done);
        fn.Block(outcome.Done);
        CutAfter(fn.Value($"load i64, ptr {outcome.Cut}"), f.Line);
        ElseArms(f.Arms ?? [], fn.Value($"load {Ir(union)}, ptr {outcome.Slot}"), union, null, exit, f.Line);
        fn.Block(exit);
    }

    /// <summary>
    /// S16: the helper that pulls the next line of the descriptor at <c>%a0</c>, through
    /// the reader's state at <c>%a1</c> (<see cref="ReaderAt"/>) into the string at <c>%a2</c>, under the reader's lock, as Rust's
    /// <c>BufRead::read_line</c> reads one through a <c>BufReader</c>, one helper for standard input's reader, where <paramref name="stdin"/>
    /// holds, and one for every other. The buffer, made at the first pull where the handle's buffers are made
    /// (<see cref="BufferAllocate"/>), is read again
    /// where every byte of it was taken, <see cref="LineBuffer"/> bytes at a time; the next <c>\n</c> is looked for with the standard
    /// library's <c>Find</c>, as Rust's <c>read_until</c> looks for it with <c>memchr</c>, and the bytes up to it are taken, gathered in a
    /// list of bytes, which a line that runs past the buffer grows as <c>read_until</c> grows its <c>Vec</c>. The <c>\n</c> and a
    /// <c>\r</c> in front of it are not part of the line, and the bytes after the last <c>\n</c> are the last line. The line's string
    /// takes over the list's block, as <c>string.FromUtf8</c> shares it (T15). 1 for a line; 2 for bytes that are not UTF-8, which are
    /// taken, with the position of their first sequence that is not put at <c>%a3</c>; 0 at the end of the file where no byte is left;
    /// the failure of a read, which gives up the bytes gathered, as Rust's <c>lines()</c> gives no part of such a line, but for those of
    /// standard input where the wait for a read ends in the fall of its code, which the reads after it get (<see cref="StdinRead"/>); or
    /// the failure of the wait for the reader's lock.
    /// </summary>
    private string PullLine(bool stdin) => Helper(stdin ? "stdin.pull" : "lines.pull", "i64", ["ptr", "ptr", "ptr", "ptr"], () =>
    {
        var bytes = new ListType(Types.Byte);
        var word = ReaderField("%a1", ReaderLock);
        var lockedAs = fn.Value($"call i64 {LockReader()}(ptr {word})");
        var refused = fn.Label("lock.failed");
        var holds = fn.Label("lock.held");
        fn.CondBranch(fn.Value($"icmp slt i64 {lockedAs}, 0"), refused, holds);
        fn.Block(refused);
        fn.Return($"i64 {lockedAs}");
        fn.Block(holds);
        var place = ReaderField("%a1", ReaderBuffer);
        var none = fn.Label("unbuffered");
        var made = fn.Label("buffered");
        fn.CondBranch(fn.Value($"icmp eq ptr {fn.Value($"load ptr, ptr {place}")}, null"), none, made);
        fn.Block(none);
        fn.Emit($"store ptr {fn.Value($"call ptr {BufferAllocate(stdin)}(i64 {LineBuffer})")}, ptr {place}");
        fn.Branch(made);
        fn.Block(made);
        var buffer = fn.Value($"load ptr, ptr {place}");
        var gathered = fn.Alloca("ptr", "gathered");
        fn.Emit($"store ptr null, ptr {gathered}");
        var result = fn.Alloca("i64", "result");
        var ended = fn.Alloca("i1", "ended"); // whether a `\n` ended the line, so that a `\r` in front of it is not part of it
        var positionField = ReaderField("%a1", ReaderPosition);
        var countField = ReaderField("%a1", ReaderCount);
        var look = fn.Label("look");
        var search = fn.Label("search");
        var refill = fn.Label("refill");
        var line = fn.Label("line");
        var unlock = fn.Label("unlock");
        fn.Branch(look);
        fn.Block(look);
        var position = fn.Value($"load i32, ptr {positionField}");
        var count = fn.Value($"load i32, ptr {countField}");
        fn.CondBranch(fn.Value($"icmp slt i32 {position}, {count}"), search, refill);

        // every byte of the buffer taken: it is read again
        fn.Block(refill);
        var arguments = $"i32 {fn.Value("load i32, ptr %a0")}, ptr {buffer}, i64 {LineBuffer}";
        var r = stdin ? StdinRead("%a1", gathered, arguments) : SysCall("ReadFile", arguments);
        var failed = fn.Label("read.failed");
        var read = fn.Label("read");
        fn.CondBranch(fn.Value($"icmp slt i64 {r}, 0"), failed, read);
        fn.Block(failed);
        Release(fn.Value($"load ptr, ptr {gathered}"), bytes);
        fn.Emit($"store i64 {r}, ptr {result}");
        fn.Branch(unlock);
        fn.Block(read);
        fn.Emit($"store i32 0, ptr {positionField}");
        fn.Emit($"store i32 {fn.Value($"trunc i64 {r} to i32")}, ptr {countField}");
        var end = fn.Label("end");
        fn.CondBranch(fn.Value($"icmp eq i64 {r}, 0"), end, look);

        // the end of the file: the bytes gathered are the last line, and where none were, no line is left
        fn.Block(end);
        var last = fn.Label("last");
        var nothing = fn.Label("nothing");
        fn.CondBranch(fn.Value($"icmp eq ptr {fn.Value($"load ptr, ptr {gathered}")}, null"), nothing, last);
        fn.Block(nothing);
        fn.Emit($"store i64 0, ptr {result}");
        fn.Branch(unlock);
        fn.Block(last);
        fn.Emit($"store i1 false, ptr {ended}");
        fn.Branch(line);

        // the bytes up to the next `\n`, or every byte of the buffer where it holds none
        fn.Block(search);
        var from = fn.Value($"getelementptr i8, ptr {buffer}, i64 {fn.Value($"sext i32 {position} to i64")}");
        var held = fn.Value($"sext i32 {fn.Value($"sub i32 {count}, {position}")} to i64");
        var (newline, _) = module.String("\n");
        var found = fn.Value($"call i64 {StdFunction("Find")}(ptr {from}, i64 {held}, ptr {newline}, i64 1)");
        var whole = fn.Label("whole");
        var part = fn.Label("part");
        fn.CondBranch(fn.Value($"icmp slt i64 {found}, 0"), part, whole);
        fn.Block(part);
        Gather(gathered, from, held);
        fn.Emit($"store i32 {count}, ptr {positionField}");
        fn.Branch(look);
        fn.Block(whole);
        Gather(gathered, from, found);
        fn.Emit($"store i32 {fn.Value($"add i32 {position}, {fn.Value($"add i32 {fn.Value($"trunc i64 {found} to i32")}, 1")}")}, ptr {positionField}");
        fn.Emit($"store i1 true, ptr {ended}");
        fn.Branch(line);

        // the line: its bytes without a `\r` in front of the `\n` that ended it, as a string, which an empty line needs no block for: a
        // gathered list is null until a piece adds a byte, since `BytesReserve` gives null for a list without a block and 0 more bytes
        fn.Block(line);
        var block = fn.Value($"load ptr, ptr {gathered}");
        var some = fn.Label("some");
        var empty = fn.Label("empty");
        fn.CondBranch(fn.Value($"icmp eq ptr {block}, null"), empty, some);
        fn.Block(empty);
        fn.Emit($"store i64 1, ptr {result}");
        fn.Branch(unlock);
        fn.Block(some);
        var items = fn.Value($"call ptr {StdFunction("ListItems")}(ptr {block})");
        var taken = fn.Value($"zext i32 {ListCount(block)} to i64");
        var lastByte = fn.Value($"load i8, ptr {fn.Value($"getelementptr i8, ptr {items}, i64 {fn.Value($"sub i64 {taken}, 1")}")}");
        var carriage = fn.Value($"and i1 {fn.Value($"load i1, ptr {ended}")}, {fn.Value($"icmp eq i8 {lastByte}, 13")}");
        var length = fn.Value($"select i1 {carriage}, i64 {fn.Value($"sub i64 {taken}, 1")}, i64 {taken}");
        fn.Emit($"call void {StdFunction("BytesAdded")}(ptr {block}, i64 {fn.Value($"sub i64 {length}, {taken}")})");
        var invalidAt = fn.Value($"call i64 {RuntimeFunction("Utf8Invalid")}(ptr {items}, i64 {length})");
        var valid = fn.Label("utf8");
        var bad = fn.Label("not.utf8");
        fn.CondBranch(fn.Value($"icmp slt i64 {invalidAt}, 0"), valid, bad);
        fn.Block(valid);
        var withPointer = fn.Value($"insertvalue %kz.str undef, ptr {items}, 0");
        fn.Emit($"store %kz.str {fn.Value($"insertvalue %kz.str {withPointer}, i64 {fn.Value($"or i64 {length}, -9223372036854775808")}, 1")}, ptr %a2");
        fn.Emit($"store i64 1, ptr {result}");
        fn.Branch(unlock);
        fn.Block(bad);
        fn.Emit($"store i32 {fn.Value($"trunc i64 {invalidAt} to i32")}, ptr %a3");
        Release(block, bytes);
        fn.Emit($"store i64 2, ptr {result}");
        fn.Branch(unlock);

        fn.Block(unlock);
        fn.Emit($"call void {UnlockReader()}(ptr {word})");
        fn.Return($"i64 {fn.Value($"load i64, ptr {result}")}");
    });

    /// <summary>The <paramref name="count"/> bytes at <paramref name="from"/> added to the list of bytes at <paramref name="gathered"/>, which has room made for them as <c>Add</c> makes it (M9).</summary>
    private void Gather(string gathered, string from, string count)
    {
        var block = Reserve(gathered, count);
        module.Declare("declare void @llvm.memcpy.p0.p0.i64(ptr, ptr, i64, i1)");
        fn.Emit($"call void @llvm.memcpy.p0.p0.i64(ptr {fn.Value($"call ptr {StdFunction("BytesEnd")}(ptr {block})")}, ptr {from}, i64 {count}, i1 false)");
        fn.Emit($"call void {StdFunction("BytesAdded")}(ptr {block}, i64 {count})");
    }

    /// <summary>
    /// S16: the lock of the reader of the handle <paramref name="handle"/>, whose word is at <paramref name="word"/>, taken; a wait for it that
    /// ended without it ends the call as a read cut by its deadline ends (<see cref="CutAfter"/>).
    /// </summary>
    private void TakeReader(FileOutcome o, string handle, string word, string kinds) =>
        FailBelowZero(o, fn.Value($"call i64 {LockReader()}(ptr {word})"), HandlePath(handle), kinds: kinds);

    /// <summary> S16: the helper that takes the lock whose word is at <c>%a0</c>, 0 to 1 where it is free, as Rust's futex mutex takes it, and
    /// where it is not, by the runtime's <c>ReaderAwaited</c>, which parks the code that asks as a wait on a call does, so that its thread
    /// runs the code that holds the lock meanwhile (issue K1017): 0 with the lock held, else the failure of the wait, with no lock, which <see
    /// cref="CutAfter"/> raises at the call's line.
    /// </summary>
    private string LockReader() => Helper("lock.reader", "i64", ["ptr"], () =>
    {
        var free = fn.Value("cmpxchg ptr %a0, i32 0, i32 1 acquire monotonic");
        var locked = fn.Label("locked");
        var contended = fn.Label("contended");
        fn.CondBranch(fn.Value($"extractvalue {{ i32, i1 }} {free}, 1"), locked, contended);
        fn.Block(contended);
        fn.Return($"i64 {fn.Value($"call i64 {RuntimeFunction("ReaderAwaited")}(ptr %a0)")}");
        fn.Block(locked);
        fn.Return("i64 0");
    });

    /// <summary>
    /// S16: the helper that lets go of the lock whose word is at <c>%a0</c>: the word set to 0, and where it was 2, that some code may wait,
    /// the code that waits woken by the runtime's <c>ReaderWoken</c>. The swap reads what a waiter wrote before it set the 2, its place in the
    /// list that function walks, so it takes as well as it lets go.
    /// </summary>
    private string UnlockReader() => Helper("unlock.reader", "void", ["ptr"], () =>
    {
        var before = fn.Value("atomicrmw xchg ptr %a0, i32 0 acq_rel");
        var wake = fn.Label("wake");
        var done = fn.Label("unlocked");
        fn.CondBranch(fn.Value($"icmp eq i32 {before}, 2"), wake, done);
        fn.Block(wake);
        fn.Emit($"call void {RuntimeFunction("ReaderWoken")}(ptr %a0)");
        fn.Branch(done);
        fn.Block(done);
        fn.Return(null);
    });

    // ---- the handle --------------------------------------------------------------------------------

    private string HandleField(string handle, int offset) => fn.Value($"getelementptr i8, ptr {handle}, i64 {Number(offset)}");

    /// <summary>S16: the address of a field of the reader's state at <paramref name="reader"/> (<see cref="ReaderAt"/>).</summary>
    private string ReaderField(string reader, int offset) => offset == 0 ? reader : fn.Value($"getelementptr i8, ptr {reader}, i64 {Number(offset)}");

    private string HandleDescriptor(string handle) => fn.Value($"load i32, ptr {HandleField(handle, 8)}");

    private string HandlePath(string handle) => fn.Value($"load %kz.str, ptr {HandleField(handle, 16)}");

    /// <summary>
    /// S3, S16, S22: the function that makes a buffer of a handle's reader, a fill's, a pull's and the one <see cref="KeepRest"/> makes:
    /// for standard input's reader, where <paramref name="stdin"/> holds, the runtime's <c>StdinAllocate</c>, in the heap of that reader,
    /// which lives as long as the process, as <c>Stdin</c> does, whichever code reads first (issue K771); for any other handle the
    /// allocation entry, in the heap the code allocates in, which holds the handle, since a handle that crosses into an <c>attempt</c>,
    /// a statement or an actor is a handle of its own in the heap of the code there (U12, <see cref="CopyHandle"/>).
    /// </summary>
    private string BufferAllocate(bool stdin) => RuntimeFunction(stdin ? "StdinAllocate" : "Allocate");

    /// <summary>The function that frees a buffer <see cref="BufferAllocate"/> made: the runtime's <c>StdinFree</c> for standard input's reader, the standard library's <c>Free</c> for any other.</summary>
    private string BufferFree(bool stdin) => stdin ? RuntimeFunction("StdinFree") : StdFunction("Free");

    /// <summary>A new handle's block, held by one value, for the descriptor and the path, of which it holds a count (S5).</summary>
    private string NewHandle(string fd, string path)
    {
        var handle = fn.Value($"call ptr {RuntimeFunction("Allocate")}(i64 {HandleSize})");
        fn.Emit($"store i64 1, ptr {handle}");
        fn.Emit($"store i32 {fd}, ptr {HandleField(handle, 8)}");
        fn.Emit($"store i32 0, ptr {HandleField(handle, StateAt)}"); // a file has no lock (S32); a listener's port takes the place (S9)
        Retain(path, Types.String);
        fn.Emit($"store %kz.str {path}, ptr {HandleField(handle, 16)}");
        var reader = HandleField(handle, ReaderAt);
        fn.Emit($"store ptr null, ptr {ReaderField(reader, ReaderBuffer)}");
        fn.Emit($"store i64 0, ptr {ReaderField(reader, ReaderPosition)}"); // the position and the count of the buffer's bytes
        fn.Emit($"store i32 0, ptr {ReaderField(reader, ReaderLock)}"); // the lock, free
        fn.Emit($"store i32 0, ptr {HandleField(handle, InFlightAt)}"); // no call in flight, and no mark
        fn.Emit($"store i64 0, ptr {HandleField(handle, ReaderRoom)}"); // the buffer, when made, of the room a fill makes
        // on the list of the handles of its heap, whose free closes it where no value let go of it (section 12, issue K799)
        fn.Emit($"call void {RuntimeFunction("HandleListed")}(ptr {handle})");
        return handle;
    }

    /// <summary> S6, S5: the descriptor <paramref name="fd"/> that a <c>ReadAll</c> or a <c>WriteAll</c> of <c>File</c> opened, which
    /// no <c>File</c> holds, put on the list of the handles of the heap the code allocates in for the length of the call, as <see
    /// cref="NewHandle"/> puts a handle there, so that where the code falls while the call waits on the pool of blocking calls, the
    /// fall closes it, at the end of the read or the write the pool still makes (issue K808; section 12), as Rust's <c>fs::read</c>
    /// and <c>fs::write</c> close theirs when the stack unwinds past their <c>File</c>. The list takes a block of a handle's size
    /// (<see cref="HandleSize"/>), whose links stand at its 64th and 72nd bytes, and reads of it the descriptor and the word of the
    /// calls in flight, 0 here, beside them (<c>std.HandlesShut</c>, <c>std.HandlesClosed</c>, <c>std.HandleHolds</c>), so that a
    /// block with those two words is listed as a handle is; the block, which <see cref="Unlisted"/> takes off the list and frees
    /// before the call closes the descriptor. With <paramref name="shut"/>, the word holds 1, the mark the walks leave, for a
    /// descriptor the runtime opens and writes into the block during the call, a connection's socket (S9, the runtime's
    /// <c>Attempt</c>).
    /// </summary>
    private string Listed(string fd, bool shut = false)
    {
        var entry = fn.Value($"call ptr {RuntimeFunction("Allocate")}(i64 {HandleSize})");
        fn.Emit($"store i32 {fd}, ptr {HandleField(entry, 8)}");
        fn.Emit($"store i32 {(shut ? 1 : 0)}, ptr {HandleField(entry, InFlightAt)}");
        fn.Emit($"call void {RuntimeFunction("HandleListed")}(ptr {entry})");
        return entry;
    }

    /// <summary>S6, S5, S9: the block <see cref="Listed"/> made taken off the list of its heap and freed, before the call closes its descriptor or a handle takes it, so that no free of the heap closes the descriptor again.</summary>
    private void Unlisted(string entry)
    {
        fn.Emit($"call void {StdFunction("HandleUnlisted")}(ptr {entry}, i64 {HandleSize})");
        fn.Emit($"call void {StdFunction("Free")}(ptr {entry}, i64 {HandleSize})");
    }

    /// <summary>
    /// S5: the call on <paramref name="handle"/> that follows taken as a call in flight (<see cref="EnterHandle"/>); on a handle a
    /// <c>Close</c> marked, the call ends with the error <see cref="ClosedResult"/> gives, its kind the one the runtime's function
    /// <paramref name="kinds"/> gives, as a failure of the system does (<see cref="FailBelowZero"/>). The outcome the call ends through,
    /// whose end <see cref="Leave"/> emits.
    /// </summary>
    private FileOutcome Enter(FileOutcome o, string handle, string kinds)
    {
        var open = fn.Label("handle.open");
        var closed = fn.Label("handle.closed");
        fn.CondBranch(fn.Value($"call i1 {EnterHandle()}(ptr {handle})"), open, closed);
        fn.Block(closed);
        Fail(o, fn.Value($"call {Ir(Layout.Fields(o.Error)[0])} {SysFunction(kinds)}(i64 {ClosedResult})"), fn.Value($"call i32 {SysFunction("ErrorCode")}(i64 {ClosedResult})"), HandlePath(handle));
        fn.Block(open);
        return o with { Done = fn.Label("handle.leave") };
    }

    /// <summary>S5: the end of a call <see cref="Enter"/> took, where every way out of <paramref name="inner"/> leaves the handle (<see cref="LeaveHandle"/>) before <paramref name="outer"/>'s end.</summary>
    private void Leave(FileOutcome inner, FileOutcome outer, string handle)
    {
        fn.Block(inner.Done);
        fn.Emit($"call void {LeaveHandle()}(ptr {handle})");
        fn.Branch(outer.Done);
    }

    /// <summary>
    /// S5: the helper that takes a call in flight on the handle at <c>%a0</c>, 2 added to its word (<see cref="InFlightAt"/>) by a
    /// compare-and-swap, which fails and is tried again where another call changed the word, as Rust's <c>Weak::upgrade</c> takes a count;
    /// false, and no count, where a <c>Close</c> marked it, so that the word, once marked, only falls, and reaches the mark alone once.
    /// </summary>
    private string EnterHandle() => Helper("enter.handle", "i1", ["ptr"], () =>
    {
        var word = HandleField("%a0", InFlightAt);
        var seen = fn.Alloca("i32", "seen");
        fn.Emit($"store i32 {fn.Value($"load atomic i32, ptr {word} monotonic, align 4")}, ptr {seen}");
        var look = fn.Label("look");
        var swap = fn.Label("swap");
        var marked = fn.Label("marked");
        var entered = fn.Label("entered");
        fn.Branch(look);
        fn.Block(look);
        var before = fn.Value($"load i32, ptr {seen}");
        fn.CondBranch(fn.Value($"icmp ne i32 {fn.Value($"and i32 {before}, 1")}, 0"), marked, swap);
        fn.Block(swap);
        var swapped = fn.Value($"cmpxchg ptr {word}, i32 {before}, i32 {fn.Value($"add i32 {before}, 2")} acquire monotonic");
        fn.Emit($"store i32 {fn.Value($"extractvalue {{ i32, i1 }} {swapped}, 0")}, ptr {seen}");
        fn.CondBranch(fn.Value($"extractvalue {{ i32, i1 }} {swapped}, 1"), entered, look);
        fn.Block(entered);
        fn.Return("i1 true");
        fn.Block(marked);
        fn.Return("i1 false");
    });

    /// <summary>
    /// S5: the helper that ends a call in flight on the handle at <c>%a0</c>, 2 taken from its word; the last call out of a handle a
    /// <c>Close</c> marked, which leaves the mark alone, releases the descriptor, ignoring an error of that close, as the last clone of
    /// Rust's <c>Arc&lt;File&gt;</c> drops the file and ignores it.
    /// </summary>
    private string LeaveHandle() => Helper("leave.handle", "void", ["ptr"], () =>
    {
        var before = fn.Value($"atomicrmw sub ptr {HandleField("%a0", InFlightAt)}, i32 2 acq_rel");
        var last = fn.Label("last");
        var done = fn.Label("left");
        fn.CondBranch(fn.Value($"icmp eq i32 {before}, 3"), last, done);
        fn.Block(last);
        SysCall("CloseFile", $"i32 {HandleDescriptor("%a0")}");
        fn.Branch(done);
        fn.Block(done);
        fn.Return(null);
    });

    /// <summary> S5: the helper of <c>Close</c> on the handle at <c>%a0</c>: the mark set in its word for every holder by a
    /// compare-and-swap, which is tried again where a call changed the word; <see cref="ClosedResult"/> where a <c>Close</c> marked it
    /// before, so that of two that race one wins; the close's result where no call is in flight, the descriptor released at once; and 0
    /// where calls are in flight, the last of which releases it (<see cref="LeaveHandle"/>), a socket, where <c>%a1</c> is true, shut down
    /// first, so that a call that blocks on it ends at once and gets the closed handle's error (<see cref="Woken"/>), as Go's close wakes
    /// the calls that wait (against a call that waits for its bound), while the <c>Close</c> holds a count of its own, taken with the mark
    /// and given back through <see cref="LeaveHandle"/> once the shutdown is made, so that no call out releases the descriptor, and the
    /// system gives its number to another file, before the shutdown reaches it (on the review's finding, #39); the error of the close the
    /// last call makes is dropped (as Rust's last <c>Arc&lt;File&gt;</c> drops it).
    /// </summary>
    private string CloseHandle() => Helper("close.handle", "i64", ["ptr", "i1"], () =>
    {
        var word = HandleField("%a0", InFlightAt);
        var seen = fn.Alloca("i32", "seen");
        fn.Emit($"store i32 {fn.Value($"load atomic i32, ptr {word} monotonic, align 4")}, ptr {seen}");
        var look = fn.Label("look");
        var marked = fn.Label("marked");
        var swap = fn.Label("swap");
        var swapped = fn.Label("swapped");
        var idle = fn.Label("idle");
        var busy = fn.Label("busy");
        fn.Branch(look);
        fn.Block(look);
        var before = fn.Value($"load i32, ptr {seen}");
        fn.CondBranch(fn.Value($"icmp ne i32 {fn.Value($"and i32 {before}, 1")}, 0"), marked, swap);
        fn.Block(swap);
        // the mark, and on a socket with calls in flight a count of the `Close`'s own, held across its shutdown
        var shuts = fn.Value($"and i1 %a1, {fn.Value($"icmp ne i32 {before}, 0")}");
        var own = fn.Value($"select i1 {shuts}, i32 3, i32 1");
        var result = fn.Value($"cmpxchg ptr {word}, i32 {before}, i32 {fn.Value($"add i32 {before}, {own}")} acq_rel monotonic");
        fn.Emit($"store i32 {fn.Value($"extractvalue {{ i32, i1 }} {result}, 0")}, ptr {seen}");
        fn.CondBranch(fn.Value($"extractvalue {{ i32, i1 }} {result}, 1"), swapped, look);
        fn.Block(swapped);
        fn.CondBranch(fn.Value($"icmp eq i32 {before}, 0"), idle, busy);
        fn.Block(idle);
        fn.Return($"i64 {SysCall("CloseFile", $"i32 {HandleDescriptor("%a0")}")}");
        fn.Block(busy);
        var shut = fn.Label("shut");
        var deferred = fn.Label("deferred");
        fn.CondBranch("%a1", shut, deferred);
        fn.Block(shut);
        SysCall("ShutdownSocket", $"i32 {HandleDescriptor("%a0")}");
        fn.Emit($"call void {LeaveHandle()}(ptr %a0)");
        fn.Branch(deferred);
        fn.Block(deferred);
        fn.Return("i64 0");
        fn.Block(marked);
        fn.Return($"i64 {ClosedResult}");
    });

    /// <summary> S5, S9: the result <paramref name="r"/> of a call on a socket that blocks, a read where <paramref name="read"/> holds, a
    /// write or an <c>Accept</c>, which the runtime's function <see cref="SocketKinds"/> reads; a failure, or a read of no byte, on a
    /// handle a <c>Close</c> marked while the call was in flight is the shutdown of that <c>Close</c>, and gives the closed handle's error,
    /// <see cref="ClosedResult"/>; a call on a file is given back as it is.
    /// </summary>
    private string Woken(string handle, string r, string kinds, bool read) =>
        kinds != SocketKinds ? r : fn.Value($"call i64 {WokenSocket()}(ptr {handle}, i64 {r}, i1 {(read ? "true" : "false")})");

    /// <summary>S5, S9: the helper of <see cref="Woken"/>: the result in <c>%a1</c> of a call on the socket at <c>%a0</c>, a read where <c>%a2</c> holds.</summary>
    private string WokenSocket() => Helper("woken.socket", "i64", ["ptr", "i64", "i1"], () =>
    {
        var none = fn.Value($"and i1 %a2, {fn.Value("icmp eq i64 %a1, 0")}");
        var ended = fn.Value($"or i1 {fn.Value("icmp slt i64 %a1, 0")}, {none}");
        var check = fn.Label("check");
        var kept = fn.Label("kept");
        fn.CondBranch(ended, check, kept);
        fn.Block(check);
        var word = fn.Value($"load atomic i32, ptr {HandleField("%a0", InFlightAt)} monotonic, align 4");
        var marked = fn.Value($"icmp ne i32 {fn.Value($"and i32 {word}, 1")}, 0");
        fn.Return($"i64 {fn.Value($"select i1 {marked}, i64 {ClosedResult}, i64 %a1")}");
        fn.Block(kept);
        fn.Return("i64 %a1");
    });

    /// <summary>One more value holds the handle.</summary>
    private string RetainHandle() => Helper("retain.File", "void", ["ptr"], () =>
    {
        fn.Emit($"store i64 {fn.Value($"add i64 {fn.Value("load i64, ptr %a0")}, 1")}, ptr %a0");
        fn.Return(null);
    });

    /// <summary>
    /// One value less holds the handle; the last closes a descriptor no <c>Close</c> marked, ignoring the close's error, lets go of the
    /// path and frees the block (S5). No call is in flight on the handle then: a call holds its handle through a value, and no handle
    /// reaches another thread, a pointer to it being <c>counted-pointee</c> (R10).
    /// </summary>
    private string ReleaseHandle() => Helper("release.File", "void", ["ptr"], () =>
    {
        var count = fn.Value($"sub i64 {fn.Value("load i64, ptr %a0")}, 1");
        fn.Emit($"store i64 {count}, ptr %a0");
        var last = fn.Label("last");
        var held = fn.Label("held");
        fn.CondBranch(fn.Value($"icmp eq i64 {count}, 0"), last, held);
        fn.Block(last);
        // off the list of its heap before the close, so that no free of the heap closes the descriptor again (section 12, issue K799)
        fn.Emit($"call void {StdFunction("HandleUnlisted")}(ptr %a0, i64 {HandleSize})");
        var word = fn.Value($"load i32, ptr {HandleField("%a0", InFlightAt)}");
        var open = fn.Label("open");
        var closed = fn.Label("closed");
        fn.CondBranch(fn.Value($"icmp eq i32 {fn.Value($"and i32 {word}, 1")}, 0"), open, closed);
        fn.Block(open);
        SysCall("CloseFile", $"i32 {HandleDescriptor("%a0")}");
        fn.Branch(closed);
        fn.Block(closed);
        Release(HandlePath("%a0"), Types.String);
        var buffer = fn.Value($"load ptr, ptr {ReaderField(HandleField("%a0", ReaderAt), ReaderBuffer)}");
        var buffered = fn.Label("buffered");
        var unbuffered = fn.Label("unbuffered");
        fn.CondBranch(fn.Value($"icmp ne ptr {buffer}, null"), buffered, unbuffered);
        fn.Block(buffered);
        var room = fn.Value($"load i64, ptr {HandleField("%a0", ReaderRoom)}");
        fn.Emit($"call void {StdFunction("Free")}(ptr {buffer}, i64 {fn.Value($"select i1 {fn.Value($"icmp eq i64 {room}, 0")}, i64 {LineBuffer}, i64 {room}")})");
        fn.Branch(unbuffered);
        fn.Block(unbuffered);
        fn.Emit($"call void {StdFunction("Free")}(ptr %a0, i64 {HandleSize})");
        fn.Return(null);
        fn.Block(held);
        fn.Return(null);
    });

    // ---- the text of an error ------------------------------------------------------------------------

    /// <summary>
    /// S1: in the helper of the text of an <c>IoError</c> in <c>%a0</c>: the words of its kind, its name's words in lower case, a colon and
    /// its path, <c>not found: data/x.bin</c>, or the words alone where the path is empty; the words of <c>Other</c> with the system's
    /// number after them, <c>other (os error 24)</c>.
    /// </summary>
    private void IoErrorText(DataType error)
    {
        var kind = (EnumType)Layout.Fields(error)[0];
        var value = fn.Value($"extractvalue {Ir(error)} %a0, 0");
        var path = fn.Value($"extractvalue {Ir(error)} %a0, 2");
        var empty = fn.Value($"icmp eq i64 {fn.Value($"and i64 {fn.Value($"extractvalue %kz.str {path}, 1")}, 9223372036854775807")}, 0");
        var values = kind.Symbol.Values;
        var labels = values.Select(_ => fn.Label("kind")).ToList();
        var other = fn.Label("other");
        fn.Terminate($"switch {Ir(kind)} {value}, label %{other} [ {string.Join(" ", values.Select((_, i) => $"{Ir(kind)} {IntegerText(Lower.EnumStored(kind.Symbol, i), kind)}, label %{labels[i]}"))} ]");
        for (var i = 0; i < values.Count; i++)
        {
            fn.Block(labels[i]);
            var alone = fn.Label("alone");
            var joined = fn.Label("joined");
            if (values[i] == "Other")
            {
                // the system's number after the words, as Rust's text writes it
                var code = NumberPiece(fn.Value($"sext i32 {fn.Value($"extractvalue {Ir(error)} %a0, 1")} to i64"), true);
                fn.CondBranch(empty, alone, joined);
                fn.Block(alone);
                var words = Joined([LiteralPiece("other (os error "), code, LiteralPiece(")")]);
                fn.Return($"%kz.str {words}");
                fn.Block(joined);
                var named = Joined([LiteralPiece("other (os error "), code, LiteralPiece("): "), TextPiece(path)]);
                fn.Return($"%kz.str {named}");
                continue;
            }

            fn.CondBranch(empty, alone, joined);
            fn.Block(alone);
            fn.Return($"%kz.str {StringValue(Words(values[i]))}");
            fn.Block(joined);
            var text = Joined([LiteralPiece(Words(values[i]) + ": "), TextPiece(path)]);
            fn.Return($"%kz.str {text}");
        }

        fn.Block(other);
        fn.Unreachable(); // a kind is one of its values (D18)
    }

    /// <summary>The words of a name in lower case, split before each capital letter: <c>NotADirectory</c> is <c>not a directory</c>.</summary>
    private static string Words(string name)
    {
        var words = new StringBuilder();
        foreach (var ch in name)
        {
            if (char.IsUpper(ch) && words.Length > 0)
            {
                words.Append(' ');
            }

            words.Append(char.ToLowerInvariant(ch));
        }

        return words.ToString();
    }

    // ---- the command line, the environment and the clock --------------------------------------------------

    /// <summary> S23: <c>Environment.Exit(code)</c> ends the process at once with <c>code</c>, through the runtime's one exit: on Linux
    /// <c>_exit</c>, which runs no handler of the C library, and Linux takes the low 8 bits of the code; on Windows <c>ExitProcess</c>,
    /// which takes the code's 32 bits (section 12). No path goes on after the call. In a build of the tests the log lines of the crashes
    /// that an <c>attempt</c> of the test held come before it, since such an end fails the test (Y25).
    /// </summary>
    private string? EmitExit(CallExpression c, CallInfo info)
    {
        var code = Arguments(c, info, _ => Types.Int, _ => false, _ => null, cConvention: false, owned: false).Single()[(Ir(Types.Int).Length + 1)..];
        if (runsTests)
        {
            fn.Emit($"call void {RuntimeFunction("HeldShown")}()");
        }

        EndWith(code);
        return null;
    }

    /// <summary>
    /// S28: <c>Environment.Sleep(time)</c>, the runtime's <c>Slept</c> with the duration's nanoseconds, which parks an actor's activation
    /// and runs the top-level code's queue to the deadline, and with the call's place, where a statement of a <c>parallel</c> block that
    /// a <c>within</c> block bounds raises <c>call-timeout</c> at its deadline (Z15), on every target.
    /// </summary>
    private string? EmitSleep(CallExpression c, CallInfo info)
    {
        var time = Arguments(c, info, _ => Types.Duration, _ => false, _ => null, cConvention: false, owned: false).Single()[(Ir(Types.Duration).Length + 1)..];
        fn.Emit($"call void {RuntimeFunction("Slept")}(i64 {time}, {Site(c.Line)})");
        return null;
    }

    /// <summary>
    /// S37: <c>Environment.NextSignal()</c>, the runtime's <c>SignalNext</c>, which waits as a sleep does and gives the signal's number, the
    /// number of the value of <c>Signal</c> (D18), with the call's place, where a deadline of the code that waits raises <c>call-timeout</c>.
    /// </summary>
    private string EmitNextSignal(CallExpression c, CallInfo info)
    {
        var number = fn.Value($"call i32 {RuntimeFunction("SignalNext")}({Site(c.Line)})");
        return fn.Value($"trunc i32 {number} to {Ir(info.Result)}");
    }

    /// <summary>F17: a <c>return</c> with a value among the top-level statements ends the program with that <c>int</c>, at once, as S23's call does.</summary>
    private void EmitExitCode(Expression value)
    {
        EndWith(Convert(EmitExpression(value), TypeOf(value), Types.Int, value.Line));
    }

    private void EndWith(string code)
    {
        fn.Emit($"call void {SysFunction("Exit")}({Ir(Types.Int)} {code})");
        fn.Unreachable();
    }

    /// <summary>Whether the data type is <c>EnvError</c>, which no file can declare beside the one every file sees (S14, V9).</summary>
    private static bool IsEnvError(KurzType type) => type is DataType { Symbol.Name: "EnvError" };

    /// <summary>
    /// S13: the program's arguments from the one at <paramref name="skip"/> on, a list the caller holds a count of. One that is not UTF-8,
    /// on Windows one whose UTF-16 holds a surrogate that is not one of a pair, raises <c>invalid-argument</c> at <paramref name="line"/>,
    /// or, where the line is 0, before the first statement, ends the process with no place.
    /// </summary>
    private string EmitArguments(int skip, int line)
    {
        var list = fn.Alloca("ptr", "args");
        fn.Emit($"store ptr null, ptr {list}");
        var refused = fn.Value($"call i32 {SysFunction("Arguments")}(i32 {Number(skip)}, ptr {list})");
        var bad = fn.Label("args.refused");
        var ok = fn.Label("args");
        fn.CondBranch(fn.Value($"icmp ne i32 {refused}, 0"), bad, ok);
        fn.Block(bad);
        if (line > 0)
        {
            Raise("invalid-argument", line);
        }
        else
        {
            fn.Emit($"call void {RuntimeFunction("InvalidArgument")}()");
            fn.Unreachable();
        }

        fn.Block(ok);
        return fn.Value($"load ptr, ptr {list}");
    }

    /// <summary> S14: <c>Environment.Variable(name)</c>, the value of the variable or the case <c>EnvError</c> with its kind and the
    /// name, of which it holds a count: <c>NotPresent</c> where the variable is not set or the name is empty or holds <c>=</c> or a NUL
    /// byte, as Rust's <c>var</c> reads them, and <c>NotUnicode</c> where its value is not UTF-8, on Windows where its UTF-16 holds a
    /// surrogate that is not one of a pair; the name compares with case on every target (section 12).
    /// </summary>
    private string EmitVariable(CallExpression c, CallInfo info)
    {
        var union = (UnionType)Sub(info.Result);
        var error = (DataType)union.Cases.Single(IsEnvError);
        var name = Arguments(c, info, _ => Types.String, _ => false, _ => null, cConvention: false, owned: false).Single()["%kz.str ".Length..];
        var slot = fn.Alloca(Ir(union), "env");
        var done = fn.Label("env.done");
        var copy = fn.Value($"call ptr {RuntimeFunction("CPath")}(%kz.str {name})");
        var nul = fn.Label("env.nul");
        var read = fn.Label("env.read");
        fn.CondBranch(fn.Value($"icmp eq ptr {copy}, null"), nul, read);
        fn.Block(nul);
        StoreEnvError(slot, union, error, "NotPresent", name, done);
        fn.Block(read);
        var value = fn.Alloca("%kz.str", "value");
        fn.Emit($"store %kz.str {StringValue(string.Empty)}, ptr {value}");
        var r = fn.Value($"call i32 {SysFunction("Variable")}(ptr {copy}, ptr {value})");
        FreePath(copy, name);
        var found = fn.Label("env.found");
        var missing = fn.Label("env.missing");
        var invalid = fn.Label("env.invalid");
        fn.Terminate($"switch i32 {r}, label %{invalid} [ i32 0, label %{found} i32 1, label %{missing} ]");
        fn.Block(found);
        fn.Emit($"store {Ir(union)} {MakeUnion(union, Types.String, fn.Value($"load %kz.str, ptr {value}"))}, ptr {slot}");
        fn.Branch(done);
        fn.Block(missing);
        StoreEnvError(slot, union, error, "NotPresent", name, done);
        fn.Block(invalid);
        StoreEnvError(slot, union, error, "NotUnicode", name, done);
        fn.Block(done);
        return fn.Value($"load {Ir(union)}, ptr {slot}");
    }

    /// <summary>The case <c>EnvError</c> of the kind and the name, of which it holds a count (S14).</summary>
    private void StoreEnvError(string slot, UnionType union, DataType error, string kind, string name, string done)
    {
        Retain(name, Types.String);
        var withKind = fn.Value($"insertvalue {Ir(error)} undef, {Ir(Layout.Fields(error)[0])} {KindValue(error, kind)}, 0");
        var value = fn.Value($"insertvalue {Ir(error)} {withKind}, %kz.str {name}, 1");
        fn.Emit($"store {Ir(union)} {MakeUnion(union, error, value)}, ptr {slot}");
        fn.Branch(done);
    }

    /// <summary>
    /// S36, S44: <c>Environment.CurrentDirectory</c>, the directory the process stands in, and <c>Environment.ProcessPath()</c>, the path of its
    /// executable, as the function <paramref name="asked"/> of the target's runtime reads it from the system, or the case <c>IoError</c>, which names no
    /// path, since there is none to name.
    /// </summary>
    private string EmitProcessText(CallInfo info, string asked)
    {
        var union = (UnionType)Sub(info.Result);
        var o = new FileOutcome(union, (DataType)union.Cases.Single(IsIoError), fn.Alloca(Ir(union), "io"), fn.Label("io.done"), CutSlot());
        var none = StringValue(string.Empty);
        var path = fn.Alloca("%kz.str", "path");
        fn.Emit($"store %kz.str {none}, ptr {path}");
        FailBelowZero(o, SysCall(asked, $"ptr {path}"), none);
        Succeed(o, fn.Value($"load %kz.str, ptr {path}"));
        fn.Block(o.Done);
        return fn.Value($"load {Ir(union)}, ptr {o.Slot}");
    }

    /// <summary>
    /// S15: <c>timestamp.Now</c>, the wall clock in nanoseconds from 1970-01-01; where the runtime of Linux cannot map the page the system
    /// writes the time into, the process ends as an allocation the system refused does, with the bytes of the page (O11), which the runtime
    /// of Windows, whose clock is read into no page, never gives; in the build of <c>kurz test</c> with the offset that <c>advance</c> added
    /// (<see cref="Ahead"/>; Y10).
    /// </summary>
    private string EmitNow()
    {
        var slot = fn.Alloca("i64", "now");
        var read = fn.Label("now");
        var refused = fn.Label("now.refused");
        fn.CondBranch(fn.Value($"call i1 {SysFunction("Now")}(ptr {slot})"), read, refused);
        fn.Block(refused);
        fn.Emit($"call void {RuntimeFunction("AllocationFailed")}(i64 4096)");
        fn.Unreachable();
        fn.Block(read);
        return Ahead(fn.Value($"load i64, ptr {slot}"));
    }

    /// <summary> S25: <c>instant.Now</c>, the monotonic clock in nanoseconds; where the runtime of Linux cannot map the page the system
    /// writes the time into, the process ends as an allocation the system refused does, with the bytes of the page (O11), as <see
    /// cref="EmitNow"/>, and where the system of Windows refuses <c>QueryPerformanceCounter</c>, which Microsoft documents as never from
    /// Windows XP on, it ends so too, its line naming the 4096 bytes of Linux's page, which Windows does not map (assumed: the build's
    /// reading of pull request K776, whose `allocation-failed` answers a split of the command line that fails); with the offset
    /// that <c>advance</c> added in the build of <c>kurz test</c> (<see cref="Ahead"/>; Y10).
    /// </summary>
    private string EmitMonotonicNow()
    {
        var slot = fn.Alloca("i64", "now");
        var read = fn.Label("now");
        var refused = fn.Label("now.refused");
        fn.CondBranch(fn.Value($"call i1 {SysFunction("MonotonicNow")}(ptr {slot})"), read, refused);
        fn.Block(refused);
        fn.Emit($"call void {RuntimeFunction("AllocationFailed")}(i64 4096)");
        fn.Unreachable();
        fn.Block(read);
        return Ahead(fn.Value($"load i64, ptr {slot}"));
    }

    /// <summary> Y10: a read of the clock, <paramref name="now"/>, with the offset of the runtime's clock that <c>advance</c> added, in
    /// the build of <c>kurz test</c> alone, every build of it, <c>--release</c> among them; every other build reads the system's clock
    /// directly (D8).
    /// </summary>
    private string Ahead(string now) =>
        runsTests ? fn.Value($"add i64 {now}, {fn.Value($"call i64 {RuntimeFunction("Ahead")}()")}") : now;

    /// <summary>S14: in the helper of the text of an <c>EnvError</c> in <c>%a0</c>: the words of its kind in lower case, a colon and the name, <c>not present: HOME</c>.</summary>
    private void EnvErrorText(DataType error)
    {
        var kind = (EnumType)Layout.Fields(error)[0];
        var value = fn.Value($"extractvalue {Ir(error)} %a0, 0");
        var name = fn.Value($"extractvalue {Ir(error)} %a0, 1");
        var values = kind.Symbol.Values;
        var labels = values.Select(_ => fn.Label("kind")).ToList();
        var other = fn.Label("other");
        fn.Terminate($"switch {Ir(kind)} {value}, label %{other} [ {string.Join(" ", values.Select((_, i) => $"{Ir(kind)} {IntegerText(Lower.EnumStored(kind.Symbol, i), kind)}, label %{labels[i]}"))} ]");
        for (var i = 0; i < values.Count; i++)
        {
            fn.Block(labels[i]);
            var text = Joined([LiteralPiece(Words(values[i]) + ": "), TextPiece(name)]);
            fn.Return($"%kz.str {text}");
        }

        fn.Block(other);
        fn.Unreachable(); // a kind is one of its values (D18)
    }
}
