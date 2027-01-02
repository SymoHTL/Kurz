using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary>What a call is, as the checker read it.</summary>
public enum CallKind
{
    /// <summary>J16: a cache's <c>Remove(key)</c>, which gives whether it dropped an entry that held a value (<see cref="SemanticModel.CacheOf(CallExpression)"/>).</summary>
    CacheRemove,

    /// <summary>J16: a cache's <c>Clear()</c>, which drops every entry and every fill that runs.</summary>
    CacheClear,

    /// <summary>A call of a function of the file by name (F1), one of the C calling convention among them (R16); <see cref="CallInfo.Function"/> is the one picked (F13).</summary>
    Function,

    /// <summary>A call of a declaration of a block of C functions by name (R16); <see cref="CallInfo.Function"/> is the declaration.</summary>
    CFunction,

    /// <summary>A call of a value of function type (F11) or of a C function type (R17): a variable, a parameter, a field or another value.</summary>
    Value,

    /// <summary><c>print(value)</c> (A1).</summary>
    Print,

    /// <summary><c>eprint(value)</c>, which writes to standard error (A17).</summary>
    ErrorPrint,

    /// <summary>A conversion written as a call of a number or time type (T10); <see cref="CallInfo.Target"/> is that type.</summary>
    Conversion,

    /// <summary><c>List&lt;T&gt;()</c> (M9).</summary>
    ListNew,

    /// <summary><c>Map&lt;K, V&gt;()</c> (M9).</summary>
    MapNew,

    /// <summary>A data value made by the type's name (D2); <see cref="CallInfo.Data"/> is the type.</summary>
    DataNew,

    /// <summary>An instance of a class made by the class's name, its primary constructor or the empty one (K1, K14); <see cref="CallInfo.Target"/> is the class type.</summary>
    ClassNew,

    /// <summary>A method of a class (K7), on the value before the dot, or on <c>this</c> where the call names the method alone; <see cref="CallInfo.Function"/> is the method picked (F13).</summary>
    Method,

    /// <summary>
    /// A method of a <c>data</c> type (D16) on the value before the dot; <see cref="CallInfo.Function"/> is the method picked (F13), whose
    /// <see cref="FunctionSymbol.Real"/> takes that value first: its place where the method is <c>mut</c> (M5), else the value.
    /// </summary>
    DataMethod,

    /// <summary>A list's <c>Add</c> (M9).</summary>
    ListAdd,

    /// <summary>A query's <c>order by</c> (Q4): the positions of the rows in the order of the lists of their keys.</summary>
    QueryOrder,

    /// <summary>Whether a value of a query sorts before another (Q8).</summary>
    QueryBefore,

    /// <summary>A query's sum as the type of its result (Q8).</summary>
    QuerySum,

    /// <summary>A group's average, its sum divided by its count (Q6).</summary>
    QueryMean,

    /// <summary>A query's average, null where it read no row (Q8).</summary>
    QueryAverage,

    /// <summary>The row of a query's <c>join</c> at a position, or null for -1 (Q3).</summary>
    QueryAt,

    /// <summary><c>Ptr&lt;T&gt;(x)</c> (R14); <see cref="CallInfo.Target"/> is the pointer type.</summary>
    PointerConversion,

    /// <summary><c>SizeOf&lt;T&gt;()</c> (R14); <see cref="CallInfo.Target"/> is the type whose size it is.</summary>
    SizeOf,

    /// <summary><c>AtomicLong.FromPtr(p)</c> (R19), the view of the word at <c>p</c>; <see cref="CallInfo.Target"/> is the atomic type.</summary>
    AtomicFromPtr,

    /// <summary>A member of a view (R19), named by the call's member; <see cref="CallInfo.Target"/> is the atomic type.</summary>
    Atomic,

    /// <summary><c>Fence(order)</c> (R19), Rust's <c>fence</c>.</summary>
    Fence,

    /// <summary><c>string.FromRaw(p, n)</c> or <c>List&lt;T&gt;.FromRaw(p, n)</c> (R15); <see cref="CallInfo.Target"/> is the string or list type it makes.</summary>
    FromRaw,

    /// <summary><c>string.Allocate(n)</c> (R15), the address of room for the bytes of a string that <c>string.FromRaw</c> takes over.</summary>
    StringAllocate,

    /// <summary><c>List&lt;T&gt;.Allocate(n)</c> (R15), the address of room for the items of a list that <c>List&lt;T&gt;.FromRaw</c> takes over; <see cref="CallInfo.Target"/> is the list type.</summary>
    ListAllocate,

    /// <summary><c>string.FromUtf8(b)</c> (T15), a string of the bytes or the case <c>InvalidUtf8</c>.</summary>
    FromUtf8,

    /// <summary><c>string.FromUtf8Lossy(b)</c> (T15), a string of the bytes with U+FFFD for each maximal part of a sequence that is not UTF-8, as Rust counts them.</summary>
    FromUtf8Lossy,

    /// <summary><c>Plan.From(n)</c> (D18), the value of the <c>enum</c> whose number is <c>n</c> or the case <c>Invalid</c>; <see cref="CallInfo.Target"/> is the enum.</summary>
    EnumFrom,

    /// <summary><c>Access.From(n)</c> (D19), the set of the <c>flags</c> type whose number is <c>n</c> or the case <c>Invalid</c>; <see cref="CallInfo.Target"/> is the flags type.</summary>
    FlagsFrom,

    /// <summary>A set's <c>Has(flag)</c> (D13, D17): whether it holds every name of <c>flag</c>.</summary>
    FlagsHas,

    /// <summary>A list's <c>Clear</c> (M9).</summary>
    ListClear,

    /// <summary>A list's <c>IndexOf(item)</c> (X9).</summary>
    ListIndexOf,

    /// <summary>A list's <c>IndexOf(value)</c> of a run of items, a list of its own type (X9).</summary>
    ListIndexOfRun,

    /// <summary>A list's <c>Contains(item)</c> (X14).</summary>
    ListContains,

    /// <summary>A list's <c>AddRange(collection)</c> (X9).</summary>
    ListAddRange,

    /// <summary>A list's <c>Reverse()</c> (X9).</summary>
    ListReverse,

    /// <summary>A list's <c>Insert(index, item)</c> (X11).</summary>
    ListInsert,

    /// <summary>A list's <c>RemoveAt(index)</c>, which gives the item it takes out (X11).</summary>
    ListRemoveAt,

    /// <summary>A list's <c>Sort()</c>, in place and stable (X8).</summary>
    ListSort,

    /// <summary>A list's <c>SortUnstable()</c> (X8).</summary>
    ListSortUnstable,

    /// <summary>A list's <c>SortBy(keySelector)</c>, by a key made once for each item (X8).</summary>
    ListSortBy,

    /// <summary>A list's <c>Parallel()</c>, its parallel view (Z9).</summary>
    ViewOpen,

    /// <summary>A parallel view's <c>ForEach(action)</c>, which runs the action for each item (Z9).</summary>
    ViewForEach,

    /// <summary>A string's <c>Contains</c>, <c>StartsWith</c>, <c>EndsWith</c> or <c>IndexOf</c>, of a <c>string</c> or of a <c>char</c>, which the argument's type names (X1).</summary>
    StringSearch,

    /// <summary>A string's <c>Trim</c>, <c>TrimStart</c>, <c>TrimEnd</c>, <c>TrimAscii</c>, <c>TrimStartAscii</c> or <c>TrimEndAscii</c>, or <c>Trim(c)</c>, <c>TrimStart(c)</c> or <c>TrimEnd(c)</c> of a <c>char</c> (X4).</summary>
    StringTrim,

    /// <summary>A string's <c>Split(separator)</c>, of a <c>string</c> or of a <c>char</c>, which the argument's type names (X5).</summary>
    StringSplit,

    /// <summary>A string's <c>Replace</c> of a <c>string</c> by a <c>string</c>, of a <c>char</c> by a <c>string</c> or of a <c>char</c> by a <c>char</c>, which the arguments' types name (X5).</summary>
    StringReplace,

    /// <summary>A string's <c>ToLower</c>, <c>ToUpper</c>, <c>ToLowerAscii</c> or <c>ToUpperAscii</c> (X3).</summary>
    StringCase,

    /// <summary>A string's <c>Substring(startIndex, length)</c> (X2).</summary>
    StringSubstring,

    /// <summary><c>long.Parse(s)</c>, or the same call on another number type, the number or the case <c>ParseError</c> (X7).</summary>
    Parse,

    /// <summary><c>duration.FromSeconds(n)</c> and its siblings, and <c>timestamp.FromUnixSeconds(n)</c> and <c>timestamp.FromUnixMilliseconds(n)</c>: the time of a count of <see cref="CallInfo.TimeScale"/> nanoseconds each, of a <c>long</c> or a <c>double</c>, which <see cref="CallInfo.Target"/> names (T38).</summary>
    TimeFrom,

    /// <summary><c>double.FromBits(n)</c>, <c>float.FromBits(n)</c> and <c>decimal.FromBits(bits)</c>, the number of these bits, a <c>decimal</c> or the case <c>Invalid</c>; <see cref="CallInfo.Target"/> is the number's type (T41).</summary>
    FromBits,

    /// <summary><c>ulong.MultiplyHigh(a, b)</c> and <c>long.MultiplyHigh(a, b)</c>, the upper 64 bits of the product, a secret where an argument is one; <see cref="CallInfo.Target"/> is the numbers' type (T42).</summary>
    MultiplyHigh,

    /// <summary><c>int.Max(a, b)</c>, <c>double.Sqrt(x)</c> and every other function on a number type, which <see cref="CallInfo.Math"/> names; <see cref="CallInfo.Target"/> is the type it stands on (T43 to T45).</summary>
    Math,
    /// <summary><c>long.FromLittleEndian(bytes, at)</c> and <c>long.FromBigEndian(bytes, at)</c>, or the same calls on another whole number wider than a byte, the number whose bytes stand in the list from <c>at</c> on; <see cref="CallInfo.Target"/> is its type, and the member's name the order (X17).</summary>
    FromEndian,

    /// <summary>A list of bytes' <c>AddLittleEndian(value)</c> and <c>AddBigEndian(value)</c>, the bytes of a whole number after its items; <see cref="CallInfo.Target"/> is the number's type, and the member's name the order (X17).</summary>
    ListAddEndian,

    /// <summary><c>string.Join(separator, values)</c> of a list of any item type that has a text, with a <c>string</c> or a <c>char</c> separator, which the argument's type names (X6).</summary>
    StringJoin,

    /// <summary><c>Hint.BlackBox(value)</c>, the value itself, which the optimiser cannot see through, as Rust's <c>std::hint::black_box</c> (F18).</summary>
    BlackBox,

    /// <summary><c>SameBuild.Write(value)</c>, the bytes of the value for the same build of the program (H13).</summary>
    LayoutWrite,

    /// <summary><c>SameBuild.Read&lt;T&gt;(bytes)</c>, the value of such bytes, <c>OtherBuild</c> or <c>Invalid</c> (H13).</summary>
    LayoutRead,

    /// <summary><c>s.Declassify()</c>, the plain value of a <c>Secret&lt;T&gt;</c> (H8), read as <see cref="SemanticModel.SecretReadOf"/> says.</summary>
    SecretDeclassify,

    /// <summary><c>Secret.Select(condition, a, b)</c>, one of two secrets with no branch (H8).</summary>
    SecretSelect,

    /// <summary>A map's <c>ContainsKey(key)</c> (M9).</summary>
    MapContainsKey,

    /// <summary>A map's <c>Remove(key)</c> (M9), the value of the key's entry, moved out, or <c>null</c>.</summary>
    MapRemove,

    /// <summary>A map's <c>Clear</c> (M9).</summary>
    MapClear,

    /// <summary><c>File.Open(path)</c> (S2), a file opened to read or the case <c>IoError</c> (S1).</summary>
    FileOpen,

    /// <summary><c>File.Create(path)</c> (S2), a file created or emptied to write or the case <c>IoError</c>.</summary>
    FileCreate,

    /// <summary><c>File.ReadAll(path)</c> (S6).</summary>
    FileReadAll,

    /// <summary><c>File.ReadAllLines(path)</c> (S29), the standard library's <c>FileReadAllLines</c>.</summary>
    FileReadAllLines,

    /// <summary><c>File.WriteAll(path, bytes)</c> (S6).</summary>
    FileWriteAll,

    /// <summary><c>File.Embed(path)</c> (S43), the bytes of a file of the build (<see cref="SemanticModel.EmbeddedFile"/>).</summary>
    FileEmbed,

    /// <summary><c>File.EmbedText(path)</c> (S43), a constant.</summary>
    FileEmbedText,

    /// <summary><c>Directory.Embed(path)</c> (S43), the files of a folder of the build (<see cref="SemanticModel.EmbeddedFolder"/>).</summary>
    DirectoryEmbed,

    /// <summary><c>File.Delete(path)</c> (S7).</summary>
    FileDelete,

    /// <summary><c>File.Rename(from, to)</c> (S7).</summary>
    FileRename,

    /// <summary><c>File.Size(path)</c> (S7).</summary>
    FileSize,

    /// <summary><c>File.Exists(path)</c> (S7).</summary>
    FileExists,

    /// <summary><c>File.Modified(path)</c> (S15).</summary>
    FileModified,

    /// <summary><c>File.Kind(path)</c> (S38).</summary>
    FileKindOf,

    /// <summary><c>File.LinkTarget(path)</c> (S38).</summary>
    FileLinkTarget,

    /// <summary><c>File.CreateSymbolicLink(path, target)</c> (S38).</summary>
    FileCreateLink,

    /// <summary><c>File.GetUnixFileMode(path)</c> (S39).</summary>
    FileGetMode,

    /// <summary><c>File.SetUnixFileMode(path, mode)</c> (S39).</summary>
    FileSetMode,

    /// <summary><c>Directory.Create(path)</c> (S8).</summary>
    DirectoryCreate,

    /// <summary><c>Directory.CreateNew(path)</c> (S8).</summary>
    DirectoryCreateOne,
    /// <summary><c>File.Watch(path, inside)</c>, which only <c>std/</c> calls: the watch of a folder that <c>DirectoryWatcher</c> holds, as a file (S40).</summary>
    DirectoryWatchNew,

    /// <summary>Such a watch's <c>WatchAdded(folder, list, mut names)</c>, which only <c>std/</c> calls (S40).</summary>
    DirectoryWatchAdded,

    /// <summary>Such a watch's <c>WatchTaken(mut marks, mut names, nanoseconds)</c>, which only <c>std/</c> calls (S40).</summary>
    DirectoryWatchTaken,

    /// <summary>Such a watch's <c>WatchEnded(watch)</c>, which only <c>std/</c> calls (S40).</summary>
    DirectoryWatchEnded,

    /// <summary><c>Directory.List(path)</c> (S8).</summary>
    DirectoryList,

    /// <summary><c>Directory.Delete(path)</c> (S8).</summary>
    DirectoryDelete,

    /// <summary><c>Directory.CreateSymbolicLink(path, target)</c> (S38).</summary>
    DirectoryCreateLink,
    /// <summary>A file's or a stream's <c>Read(mut into, max)</c> (S3, S9).</summary>
    FileRead,

    /// <summary>A file's or a stream's <c>Fill(mut into)</c> (S24).</summary>
    FileFill,

    /// <summary>A file's or a stream's <c>Consume(n)</c> (S24).</summary>
    FileConsume,

    /// <summary>A file's or a stream's <c>Seek(offset)</c> (S27).</summary>
    FileSeek,

    /// <summary>The function <c>File.OpenOrCreate(path)</c> (S30).</summary>
    FileOpenOrCreate,

    /// <summary>The function <c>File.CreateNew(path)</c> (S30).</summary>
    FileCreateOne,

    /// <summary>A file's <c>FlushToDisk()</c> (S31).</summary>
    FileFlush,

    /// <summary>The function <c>Directory.FlushToDisk(path)</c> (S31).</summary>
    DirectoryFlush,

    /// <summary>A file's <c>Lock()</c> (S32).</summary>
    FileLock,

    /// <summary>A file's <c>TryLock()</c> (S32).</summary>
    FileTryLock,

    /// <summary>A file's <c>SetLength(length)</c> (S33).</summary>
    FileSetLength,

    /// <summary>A file's or a stream's <c>Write(bytes)</c> (S4, S9).</summary>
    FileWrite,

    /// <summary>A file's, a listener's or a stream's <c>Close()</c> (S5, S9).</summary>
    FileClose,

    /// <summary>A file's <c>Lines()</c>, the collection of a <c>for</c> loop (S16).</summary>
    FileLines,

    /// <summary><c>Stdin.Lines()</c>, the collection of a <c>for</c> loop (S22).</summary>
    StdinLines,

    /// <summary><c>Stdin.Read(mut into, max)</c> (S22).</summary>
    StdinRead,

    /// <summary><c>Stdin.ReadLine()</c> (S22).</summary>
    StdinReadLine,

    /// <summary><c>Stdin.ReadAll()</c> (S22).</summary>
    StdinReadAll,

    /// <summary><c>Stdin.ReadKey()</c> (S41).</summary>
    StdinReadKey,

    /// <summary><c>Stdout.ClearScreen()</c> (S42).</summary>
    StdoutClearScreen,

    /// <summary><c>Command.New(program)</c> (S17).</summary>
    CommandNew,

    /// <summary><c>c.Arg(x)</c>, <c>c.Dir(path)</c>, <c>c.Env(name, value)</c>, <c>c.EnvRemove(name)</c> and <c>c.EnvClear()</c>, each a member of strings (S17).</summary>
    CommandAdd,

    /// <summary><c>c.Args(list)</c> (S17).</summary>
    CommandArgs,

    /// <summary><c>c.Stdin(s)</c>, <c>c.Stdout(s)</c> and <c>c.Stderr(s)</c> (S17).</summary>
    CommandStream,

    /// <summary><c>c.Input(bytes)</c> (S19).</summary>
    CommandInput,

    /// <summary><c>c.Timeout(d)</c> (S20).</summary>
    CommandTimeout,

    /// <summary><c>c.Output()</c> (S18).</summary>
    CommandOutput,

    /// <summary><c>c.Status()</c> (S18).</summary>
    CommandStatus,

    /// <summary><c>c.Spawn()</c> (S19).</summary>
    CommandSpawn,

    /// <summary><c>child.Wait()</c> (S19).</summary>
    ChildWait,

    /// <summary><c>child.WaitWithOutput()</c> (S19).</summary>
    ChildWaitWithOutput,

    /// <summary><c>child.Kill()</c> (S19).</summary>
    ChildKill,

    /// <summary><c>TcpListener.Bind(address)</c> (S9).</summary>
    TcpBind,

    /// <summary><c>TcpStream.Connect(address)</c>, or its second form <c>TcpStream.Connect(address, timeout)</c>, of two slots (S9).</summary>
    TcpConnect,

    /// <summary>A listener's <c>Accept()</c> (S9).</summary>
    TcpAccept,

    /// <summary>A stream's <c>SetReadTimeout(timeout)</c> (S9).</summary>
    TcpSetReadTimeout,

    /// <summary>A stream's <c>SetWriteTimeout(timeout)</c> (S9).</summary>
    TcpSetWriteTimeout,

    /// <summary>A listener's <c>SetAcceptTimeout(timeout)</c> (S9).</summary>
    TcpSetAcceptTimeout,

    /// <summary>A stream's <c>ShutdownWrite()</c> (S9).</summary>
    TcpShutdownWrite,
    TcpSplit,

    /// <summary>A stream's <c>SetNoDelay(on)</c>, which only <c>std/</c> reaches (W11, assumed).</summary>
    TcpSetNoDelay,

    /// <summary>A stream's <c>WriteWithin(bytes, bound)</c>, which only <c>std/</c> calls: the write bound of W10.</summary>
    TcpWriteWithin,

    /// <summary><c>Path.GetDirectoryName(path)</c> (S35).</summary>
    PathDirectoryName,

    /// <summary><c>Path.GetFileName(path)</c> (S35).</summary>
    PathFileName,

    /// <summary><c>Path.GetExtension(path)</c> (S35).</summary>
    PathExtension,

    /// <summary><c>Path.Combine(path1, path2)</c> (S35).</summary>
    PathCombine,

    /// <summary><c>Environment.CurrentDirectory</c> (S36), the one kind of call that is written without <c>()</c> (<see cref="Syntax.CallExpression.Read"/>).</summary>
    EnvironmentCurrentDirectory,

    /// <summary><c>Environment.ProcessPath()</c> (S44).</summary>
    EnvironmentProcessPath,

    /// <summary><c>Environment.Args()</c> (S13).</summary>
    EnvironmentArgs,

    /// <summary><c>Environment.Variable(name)</c> (S14).</summary>
    EnvironmentVariable,

    /// <summary><c>Environment.Exit(code)</c> (S23).</summary>
    EnvironmentExit,

    /// <summary><c>Environment.Sleep(time)</c> (S28).</summary>
    EnvironmentSleep,

    /// <summary><c>Environment.NextSignal()</c> (S37).</summary>
    EnvironmentNextSignal,

    /// <summary><c>Sha256.Hash(bytes)</c>, <c>Md5.Hash(bytes)</c> or <c>Crc32.Hash(bytes)</c> (H1); <see cref="CallInfo.Target"/> is the hasher's type.</summary>
    Hash,

    /// <summary><c>Hmac.Sha256(key, message)</c> (H1).</summary>
    HmacHash,

    /// <summary><c>Hex.Encode(bytes)</c> (H2).</summary>
    HexEncode,

    /// <summary><c>SecureRandom.Key(count)</c> and <c>SecureRandom.Bytes(count)</c> (H11), bytes that nobody can guess, a secret and plain.</summary>
    SecureRandom,

    /// <summary><c>Hex.Decode(s)</c> (H7), the bytes of the digits or the case <c>HexError</c>.</summary>
    HexDecode,

    /// <summary><c>Regex.New(pattern)</c> (G3): a <c>Regex</c> where the pattern is a literal the checker read, else <c>Regex | RegexError</c>.</summary>
    RegexNew,

    /// <summary><c>Sha256.New()</c>, <c>Md5.New()</c> or <c>Crc32.New()</c> (H3); <see cref="CallInfo.Target"/> is the hasher's type.</summary>
    HasherNew,

    /// <summary><c>Hmac.NewSha256(key)</c> (H3).</summary>
    HmacNew,

    /// <summary>A hasher's <c>Update(bytes)</c> (H3); <see cref="CallInfo.Target"/> is the hasher's type.</summary>
    HasherUpdate,

    /// <summary>A hasher's <c>Finish()</c> (H3); <see cref="CallInfo.Target"/> is the hasher's type.</summary>
    HasherFinish,

    /// <summary><c>Hmac.VerifySha256(key, message, tag)</c> (H4).</summary>
    HmacVerify,

    /// <summary><c>FixedTime.Equal(a, b)</c> (H4).</summary>
    FixedTimeEqual,

    /// <summary><c>TextBuilder()</c>, <c>TextBuilder(capacity)</c> and <c>TextBuilder(value)</c> (X15).</summary>
    TextBuilderNew,

    /// <summary>A builder's <c>Append(value)</c> and <c>Append(value, repeatCount)</c> (X15).</summary>
    TextBuilderAppend,

    /// <summary>A builder's <c>AppendLine()</c> and <c>AppendLine(value)</c> (X15).</summary>
    TextBuilderAppendLine,

    /// <summary>A builder's <c>AppendJoin(separator, values)</c> in the two forms of <c>string.Join</c> (X15, X6).</summary>
    TextBuilderAppendJoin,

    /// <summary>A builder's <c>Insert(index, value)</c> and <c>Insert(index, value, count)</c> (X15).</summary>
    TextBuilderInsert,

    /// <summary>A builder's <c>Remove(startIndex, length)</c> (X15).</summary>
    TextBuilderRemove,

    /// <summary>A builder's <c>Replace</c> in X5's three forms and in C#'s two with a start and a count (X15).</summary>
    TextBuilderReplace,

    /// <summary>A builder's <c>Clear()</c> (X15).</summary>
    TextBuilderClear,

    /// <summary>A builder's <c>ToString()</c> and <c>ToString(startIndex, length)</c> (X15).</summary>
    TextBuilderToString,

    /// <summary>A builder's <c>EnsureCapacity(capacity)</c> (X15).</summary>
    TextBuilderEnsureCapacity,

    /// <summary>A log call, <c>Log.Information("Paid {order.Id}")</c> (P1); <see cref="SemanticModel.LogSiteOf"/> is its record.</summary>
    Log,

    /// <summary>An intrinsic of a class under <c>X86</c> or <c>Arm</c>, or a lane operation of a vector (R18); <see cref="CallInfo.Intrinsic"/> is the one picked, and <see cref="CallInfo.Target"/> the vector a lane operation is called on.</summary>
    Intrinsic,

    /// <summary>
    /// U4: a call of an actor's <c>pub</c> method through its reference, <c>c.Get()</c>, a message whose caller waits for its result;
    /// <see cref="CallInfo.Function"/> is the method picked (F13), and <see cref="CallInfo.Target"/> the <see cref="ActorType"/> the
    /// value before the dot has.
    /// </summary>
    ActorCall,

    /// <summary>
    /// U6, U11: the call after <c>send</c>, a message no one waits for: <c>send c.Add(1)</c> through a reference, or
    /// <c>send Add(1)</c> and <c>send this.Add(1)</c> of the actor's own method inside it; <see cref="CallInfo.Function"/> is the method
    /// picked, and <see cref="CallInfo.Target"/> the <see cref="ActorType"/> of the actor that receives it.
    /// </summary>
    ActorSend,

    /// <summary>
    /// J14: the call the template of <c>retry</c> makes of <c>RetryCount</c>, a function of <c>std/</c> with no <c>pub</c>, lowered where it
    /// stands: a count under 1 is <c>retry-count</c> at the use's line; <see cref="CallInfo.Function"/> is that function.
    /// </summary>
    RetryCount,

    /// <summary>
    /// J15: the call the template of <c>every</c> makes of <c>EveryInterval</c>, a function of <c>std/</c> with no <c>pub</c> (J14), lowered where
    /// it stands: an interval of zero or less is <c>every-interval</c> at the use's line; <see cref="CallInfo.Function"/> is that function.
    /// </summary>
    EveryInterval,
}

/// <summary>
/// A call as the checker read it: what is called, the type arguments it settled on (T19, T27), which
/// parameter slot each argument as written fills (D11; a slot no argument fills takes its default; -1
/// for an argument in the place of a C declaration's <c>...</c>, R16), and the whole result type,
/// every case included, where <see cref="SemanticModel.TypeOf"/> gives the call's success alone when
/// the call stands as a value (O2).
/// </summary>
public sealed record CallInfo(
    CallKind Kind,
    FunctionSymbol? Function,
    DataSymbol? Data,
    KurzType? Target,
    IReadOnlyDictionary<TypeParameterSymbol, KurzType> Map,
    IReadOnlyList<int> Binding,
    int SlotCount,
    KurzType Result)
{
    /// <summary>The intrinsic or lane operation a call of <see cref="CallKind.Intrinsic"/> calls (R18).</summary>
    public Intrinsic? Intrinsic { get; init; }

    /// <summary>K14: the constructor of a class's body a construction calls; null for the primary constructor and for the empty one of a class without one.</summary>
    public ConstructorSymbol? Constructor { get; init; }

    /// <summary>The function a call of <see cref="CallKind.Math"/> calls, in the form its arguments picked (T43 to T45).</summary>
    public MathFunction? Math { get; init; }

    /// <summary>The nanoseconds of one unit of the count a call of <see cref="CallKind.TimeFrom"/> takes (T38).</summary>
    public long TimeScale { get; init; }

    /// <summary>
    /// U51: a message of <see cref="CallKind.ActorCall"/> or <see cref="CallKind.ActorSend"/> addressed by the name of a <c>per node</c>
    /// actor, <c>Cache.Get(1)</c>, whose one actor the call finds, or starts (U52), before its arguments run (U51).
    /// </summary>
    public bool ByName { get; init; }
}

/// <summary>
/// The static record of a log call (P1, P2): its level, from 0 for <c>Trace</c> to 5 for <c>Critical</c>, its category, the name of the
/// class whose method holds it, or null outside a class, where the category is the file's, and the name of the field of each hole of its
/// template, in their order, as Rust's <c>tracing</c> gives each of its macros a static <c>Callsite</c>.
/// </summary>
public sealed record LogSite(int Level, string? Category, IReadOnlyList<string> Fields);

/// <summary>
/// Y6: a <c>check</c> as the checker read it: the condition's text as the parser kept it (F10), and where the condition, its parentheses
/// passed over, is one of the six comparisons whose two sides show their values as <c>Checker.Shows</c> reads them, each a value with a
/// text (A2 to A15) that holds no raw pointer and no C function value and reaches no <c>Text()</c> without <c>pub</c> (A9, A15), that
/// comparison with the type of each side, the values its failure shows; null for any other condition, whose failure shows its text alone.
/// </summary>
public sealed record Assertion(string Text, BinaryExpression? Comparison, KurzType? Left, KurzType? Right);

/// <summary>
/// A lambda as the checker read it: its parameters, the variables of the functions around it that it reads (F11, F15), and its type.
/// Whether one of those variables can hold a function value, which makes the emitter let go of the closure's environment from a work
/// list, is read for each instantiation from its own types (R1; section 3, "A long chain"; issue K829; <c>Checker.CapturesFunction</c>).
/// <paramref name="Built"/> is the class of the instance it takes where it was made while that instance was built, so that a field given
/// its value after the lambda can hold it with no assignment of a <c>mut</c> field (R9; issue K1085), else null.
/// </summary>
public sealed record LambdaInfo(IReadOnlyList<VariableSymbol> Parameters, IReadOnlyList<VariableSymbol> Captures, FunctionType Type, ClassSymbol? Built = null);

/// <summary> U46, U47: an <c>attempt</c> as the checker read it: the lambda of no parameter its block is read as, the union of its value,
/// the block's value then <c>Crashed</c> of its <c>Reason</c>, each field of the class whose code runs it that the block names, with the
/// variable the block reads it through, which the field's value is taken into at the block's start, and <c>this</c> of that code, which
/// they are read from, null where the block names no field, and the variables around it that the block takes with <c>move</c>, each of
/// which ends where it starts (U47 with Z5), none in the body of a <c>retry</c>, which takes a copy for each run.
/// </summary>
/// <param name="Lent">U71: the field that <c>attempt lend</c> lends to the block, null for an <c>attempt</c> that lends none.</param>
public sealed record AttemptInfo(LambdaExpression Lambda, UnionType Type, IReadOnlyList<(VariableSymbol Variable, FieldSymbol Field)> Fields, VariableSymbol? This, IReadOnlyList<VariableSymbol> Taken, FieldSymbol? Lent = null);

/// <summary> Z1, Z5: a statement of a <c>parallel</c> block as the checker read it, which runs as the block of an <c>attempt</c> runs:
/// the variables from before the block it reads, in the order of their first read, which it takes as copies (section
/// 6), the variables it declares at its own level, which stand after the block (Z2), and those of its captures it takes with
/// <c>move</c>, whose instance the language hands it with no copy (Z5; section 6, "Reads and memory"), which the build copies where an
/// actor runs the code around the block, in the code of an actor and in the code of a statement, a block nested in a statement and a
/// function a statement calls among it, a limit of this build (Z5).
/// </summary>
public sealed record ParallelStatement(IReadOnlyList<VariableSymbol> Captures, IReadOnlyList<VariableSymbol> Declares, IReadOnlySet<VariableSymbol> Moves);

/// <summary>
/// N5: the value a call after <c>?.</c> or <c>?[</c> is called on, the value of <paramref name="Of"/>'s case other than <c>null</c>,
/// which the chain reads only where it did not stop: no text writes it, and only the call a chain's call is read as names it.
/// </summary>
internal sealed record ChainValue(int Line, Expression Of) : Expression(Line);

/// <summary>
/// T33: what <c>f.Default</c> of a field with a default value became in a pass over the fields of <paramref name="Walked"/>: the default of
/// the constructor's field in <paramref name="Slot"/> (<see cref="DataSymbol.DefaultOf"/>), evaluated where it is read as a call that
/// leaves the argument out evaluates it (D11), a value of the field's type there, <paramref name="Type"/>.
/// </summary>
internal sealed record DefaultRead(int Line, DataType Walked, int Slot, KurzType Type) : PassExpression(Line);

/// <summary>
/// T33, D25: what <c>f.Attribute&lt;A&gt;()</c> became in a pass over the fields of a type or the cases of a union: the attribute before
/// <paramref name="Field"/>, which <paramref name="Of"/> names, that is of the
/// type <paramref name="Asked"/> names, a value of the type <c>A?</c> made where it is read, or <c>null</c> (<see cref="SemanticModel.AttributeOf"/>).
/// </summary>
internal sealed record AttributeRead(int Line, string Variable, FieldSymbol Field, string Of, TypeSyntax Asked) : PassExpression(Line);

/// <summary>T33: the side of a conditional that <c>f.HasDefault</c> or <c>f.InConstructor</c> excludes in a pass, which nothing reads there.</summary>
internal sealed record ExcludedSide(int Line) : PassExpression(Line);

/// <summary>
/// N5: a call after <c>?.</c> or <c>?[</c>, read as <paramref name="Call"/>, the same call on <paramref name="Receiver"/>, which runs
/// only where the chain did not stop; <paramref name="Result"/> is that call's own type, which the chain makes nullable, and
/// <paramref name="Place"/> whether the call changes the value it is called on, in the place the chain names (M5).
/// </summary>
internal sealed record ChainCall(CallExpression Call, ChainValue Receiver, KurzType Result, bool Place);

/// <summary>
/// What the checker found out about a program, by node, for a code generator: the type and constant
/// of every expression, the variable or function every name means, the variable every declaration
/// makes, what every call calls, what every lambda captures, the type every arm pattern names, and
/// the symbol of every function, C declaration and data type of the file. A program the checker
/// read without an error and without <c>not supported</c> has an entry for every node it typed; a
/// node it did not type has none, and the readers that take a node throw for it, so that a code
/// generator never works from a guess. Where the checker reads a node twice or more, a call's
/// literal argument against each function of the name and then against the one picked, the last
/// reading stands.
/// </summary>
public sealed class SemanticModel
{
    private readonly Dictionary<Expression, Typed> types = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<NameExpression, VariableSymbol> names = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<NameExpression, FunctionSymbol> functionNames = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<object, VariableSymbol> declarations = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<VariableSymbol, object> declaringNodes = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<CallExpression, CallInfo> calls = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<CallExpression, IReadOnlyDictionary<string, (Constant Value, KurzType Type)>> foldedBodies = new(ReferenceEqualityComparer.Instance);
    private readonly List<FunctionSymbol> copies = [];
    private readonly Dictionary<FunctionSymbol, List<FunctionSymbol>> copiesOf = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<FunctionSymbol> readers = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Expression, MatchArm> kindArms = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<ForInStatement, IReadOnlyList<Block>> passes = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<CallExpression, CallExpression?> made = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<Expression> madeArguments = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<AttributeRead, AttributeMark?> attributeReads = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<AssignOrDeclare, VariableSymbol> assignments = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<LambdaExpression, LambdaInfo> lambdas = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<AttemptExpression, AttemptInfo> attempts = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<LambdaExpression> attemptLambdas = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<LambdaExpression, FunctionSymbol> genericLambdas = new(ReferenceEqualityComparer.Instance); // the generic function on whose text the lambda stands
    private readonly Dictionary<Block, IReadOnlyList<ParallelStatement>> parallels = new(ReferenceEqualityComparer.Instance);
    private readonly List<KurzType> crashReasons = [];
    private readonly HashSet<Expression> heldCopies = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<Expression> copied = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<Expression> waitingArguments = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Expression, LambdaExpression> crossingLambdas = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<Expression> moves = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<VariableSymbol> movedVariables = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<ForInStatement> takingLoops = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<ForInStatement> valueLoops = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<LoopName, ForInStatement> secondNames = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<ForInStatement, IReadOnlyList<VariableSymbol>> filled = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Statement, int> jumpDepths = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<TypePattern, KurzType> patterns = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<FunctionDeclaration, FunctionSymbol> functions = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<ExternFunction, FunctionSymbol> cFunctions = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<TypeDeclaration, DataSymbol> dataTypes = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<TypeDeclaration, UnionSymbol> unions = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<TypeDeclaration> enumerations = new(ReferenceEqualityComparer.Instance); // each `enum` and each flags type
    private readonly Dictionary<MemberAccess, KurzType> chainMembers = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<CallExpression, ChainCall> chainCalls = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<TestDeclaration, FunctionSymbol> tests = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<TestDeclaration, IReadOnlyList<FunctionSymbol>> testRows = new(ReferenceEqualityComparer.Instance);
    private readonly List<TestDeclaration> testOrder = [];
    private readonly Dictionary<AssertionStatement, Assertion> assertions = new(ReferenceEqualityComparer.Instance);

    // K7: a read of a property, `h.Count` or `Count` inside its class, by the call of its method that the read is
    private readonly Dictionary<Expression, CallExpression> propertyReads = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<MemberAccess> clockReads = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<CallExpression> changing = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<(int Start, int End)> answered = [];
    private readonly Dictionary<CallExpression, byte[]> embeddedFiles = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<CallExpression, IReadOnlyList<(string Path, byte[] Bytes)>> embeddedFolders = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Expression, Expression> secretReads = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<MemberAccess> monotonicReads = new(ReferenceEqualityComparer.Instance);

    private readonly HashSet<MemberAccess> processorReads = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<MemberAccess, int> terminalReads = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<CallExpression, LogSite> logSites = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Expression, StaticFieldSymbol> staticFields = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<NameExpression, DeclaredNameSymbol> declaredNames = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<MemberAccess, IntrinsicClass> supportTests = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Node, IReadOnlyList<IntrinsicClass>> guards = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<TypeDeclaration, ClassSymbol> classes = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<FunctionSymbol, VariableSymbol> receivers = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<ClassSymbol, VariableSymbol> buildReceivers = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<ConstructorSymbol, VariableSymbol> constructorReceivers = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<AssignOrDeclare> fieldInitializations = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<object, (VariableSymbol This, FieldSymbol Field)> implicitFields = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<VariableSymbol, (VariableSymbol This, FieldSymbol Field)> heldFields = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// <c>args</c>, the program's arguments without its name, which the top-level code sees (S13); null in a file that is no program's
    /// top-level code.
    /// </summary>
    public VariableSymbol? Arguments { get; private set; }

    /// <summary>The type of an expression, and its value where it is a constant; for a call that stands as a value, its success (O2).</summary>
    public Typed TypeOf(Expression expression) => types.TryGetValue(expression, out var t) ? t : throw Missing("expression", expression.Line);

    /// <summary>The type of an expression the checker read, null for one it did not reach.</summary>
    internal Typed? TryTypeOf(Expression expression) => types.GetValueOrDefault(expression);

    /// <summary>Whether the checker typed the expression.</summary>
    public bool HasType(Expression expression) => types.ContainsKey(expression);

    /// <summary>The variable a name reads or writes: a local, a parameter, a loop variable, a binding or state outside a function (R13).</summary>
    public VariableSymbol VariableOf(NameExpression name) => names.TryGetValue(name, out var v) ? v : throw Missing($"name `{name.Name}`", name.Line);

    /// <summary>Whether the name means a variable.</summary>
    public bool IsVariable(NameExpression name) => names.ContainsKey(name);

    /// <summary>The function a name means where it stands for no variable: a function of the C calling convention as a value of its C function type (R17), or the function a <c>sym</c> operand names (R11).</summary>
    public FunctionSymbol FunctionNameOf(NameExpression name) => functionNames.TryGetValue(name, out var f) ? f : throw Missing($"function name `{name.Name}`", name.Line);

    /// <summary>Whether the name means a function where it stands for no variable.</summary>
    public bool IsFunctionName(NameExpression name) => functionNames.ContainsKey(name);

    /// <summary>Every name the checker read in the file as a function where it stands for no variable, with that function, in no order (R11, R17).</summary>
    internal IEnumerable<(NameExpression Name, FunctionSymbol Function)> FunctionNames => functionNames.Select(p => (p.Key, p.Value));

    /// <summary>
    /// The variable a declaration makes: a <see cref="VariableDeclaration"/> (a local, or state outside a function, R13), an
    /// <see cref="AssignOrDeclare"/> that declares, a <see cref="ForInStatement"/>, a <see cref="Parameter"/> of a function or a
    /// lambda, or a <see cref="TypePattern"/> with a binding.
    /// </summary>
    public VariableSymbol DeclarationOf(object node) => declarations.TryGetValue(node, out var v) ? v : throw Missing("declaration", (node as Node)?.Line ?? (node as Parameter)?.Line ?? 0);

    /// <summary>The declaration that made the variable, <see cref="DeclarationOf"/> read the other way, or null for one no declaration made.</summary>
    public object? DeclaringNode(VariableSymbol variable) => declaringNodes.TryGetValue(variable, out var node) ? node : null;

    /// <summary>Whether the node declares a variable: an <see cref="AssignOrDeclare"/> that assigns does not.</summary>
    public bool Declares(object node) => declarations.ContainsKey(node);

    /// <summary>The variable an <see cref="AssignOrDeclare"/> that assigns writes (V8).</summary>
    public VariableSymbol AssignedVariableOf(AssignOrDeclare assignment) => assignments.TryGetValue(assignment, out var v) ? v : throw Missing($"assignment to `{assignment.Name}`", assignment.Line);

    /// <summary>Whether the assignment changes a variable that is declared elsewhere, which <see cref="AssignedVariableOf"/> gives.</summary>
    public bool Assigns(AssignOrDeclare assignment) => assignments.ContainsKey(assignment);

    /// <summary>F19: whether the file has code that has to be pure, a lambda where a <c>pure</c> function is wanted or a function that says it.</summary>
    public bool AsksForPure => lambdas.Values.Any(l => l.Type.Pure) || functions.Keys.Any(d => (d.Modifiers & Modifiers.Pure) != 0);

    public CallInfo CallOf(CallExpression call) => calls.TryGetValue(call, out var c) ? c : throw Missing("call", call.Line);

    /// <summary>The call's record, null where the checker kept none.</summary>
    internal CallInfo? TryCallOf(CallExpression call) => calls.GetValueOrDefault(call);

    /// <summary>
    /// J12, D16: the constant each field of the body of the <c>data</c> value the call makes folds to, by the field's name, with the type
    /// its initializer reads it in, for a value a list keywords fill lays out as data; empty for a call the checker folded no body of.
    /// </summary>
    public IReadOnlyDictionary<string, (Constant Value, KurzType Type)> FoldedBodyOf(CallExpression call) => foldedBodies.GetValueOrDefault(call) ?? new Dictionary<string, (Constant, KurzType)>();

    internal bool HasFoldedBody(CallExpression call) => foldedBodies.ContainsKey(call);

    internal void RecordFoldedBody(CallExpression call, IReadOnlyDictionary<string, (Constant Value, KurzType Type)> fields) => foldedBodies[call] = fields;

    /// <summary>Every call the checker read in the file, with its record, in no order: R9 reads a type parameter a lambda captures through their type arguments, and reports a ring at the call that gives one.</summary>
    internal IEnumerable<(CallExpression Call, CallInfo Info)> Calls => calls.Select(p => (p.Key, p.Value));

    /// <summary>T33: the copies of the generic functions of the file that read their type, each a function of its own, in the order they were made.</summary>
    public IReadOnlyList<FunctionSymbol> Copies => copies;

    /// <summary>T33: whether a function is checked in its copies alone, since it reads its type or passes its type parameter to a function that does: a code generator reads its copies and never its own body.</summary>
    public bool ReadsItsType(FunctionSymbol function) => readers.Contains(function);

    /// <summary>T33: the copies made of a function that reads its type, in the order they were made; none where no call made one.</summary>
    public IReadOnlyList<FunctionSymbol> CopiesOf(FunctionSymbol original) => copiesOf.TryGetValue(original, out var made) ? made : [];

    /// <summary>T33: the one arm a <c>match</c> on <c>T.Kind</c> in a copy reads, by the match's subject; null for any other <c>match</c>.</summary>
    public MatchArm? KindArmOf(Expression subject) => kindArms.GetValueOrDefault(subject);

    /// <summary>T33: the passes of a loop over <c>T.Fields</c> in a copy, a copy of its body for each field in order, which a code generator reads in place of the loop; null for any other loop.</summary>
    public IReadOnlyList<Block>? PassesOf(ForInStatement loop) => passes.GetValueOrDefault(loop);

    /// <summary>Q3: the variables of the lists and the map that hold the rows of a <c>join</c>'s second source (<see cref="ForInStatement.Fills"/>); null for any other loop.</summary>
    public IReadOnlyList<VariableSymbol>? FilledBy(ForInStatement loop) => filled.GetValueOrDefault(loop);

    /// <summary>
    /// T33: whether the call is a <c>T.Make(f => ...)</c> in a copy, and the call of the type's primary constructor it became, with one
    /// argument for each field in order, which a code generator reads in place of it; null as that call where the type has no fields,
    /// whose value is the constant the call's type holds.
    /// </summary>
    public bool IsMade(CallExpression call, out CallExpression? construction) => made.TryGetValue(call, out construction);

    /// <summary>Y26: whether the expression is a copy of the body of such a <c>f => ...</c> for one field, whose text <c>kurz test --coverage</c> counts.</summary>
    internal bool IsMadeArgument(Expression argument) => madeArguments.Contains(argument);

    /// <summary>Whether the checker read the call.</summary>
    public bool HasCall(CallExpression call) => calls.ContainsKey(call);

    public LambdaInfo LambdaOf(LambdaExpression lambda) => lambdas.TryGetValue(lambda, out var l) ? l : throw Missing("lambda", lambda.Line);

    /// <summary>
    /// Every lambda the checker read in the file, with what it captures (F15), in no order: R9 judges a field of a function type by them.
    /// The block of an <c>attempt</c>, read as a lambda, is none of them: no value of the program holds it, and no call of a function value
    /// runs it (U46). Neither is a lambda on the text of a function that reads its type, which runs in its copies alone, each with lambdas of
    /// its own (T33).
    /// </summary>
    internal IEnumerable<(LambdaExpression Lambda, LambdaInfo Info)> Lambdas =>
        lambdas.Where(p => !attemptLambdas.Contains(p.Key) && !(genericLambdas.TryGetValue(p.Key, out var f) && ReadsItsType(f))).Select(p => (p.Key, p.Value));

    /// <summary>Whether the checker read the lambda.</summary>
    public bool HasLambda(LambdaExpression lambda) => lambdas.ContainsKey(lambda);

    /// <summary>U46, U47: whether the lambda is the block of an <c>attempt</c>, which holds what it captures in its environment alone.</summary>
    public bool IsAttemptLambda(LambdaExpression lambda) => attemptLambdas.Contains(lambda);

    private readonly Dictionary<LambdaExpression, VariableSymbol> lents = new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<TypeDeclaration, IReadOnlyDictionary<string, int>> lentFields = new(ReferenceEqualityComparer.Instance);

    /// <summary>U71: the variable through which the block <paramref name="block"/> of an <c>attempt lend</c> reads and writes the lent field, null for any other lambda.</summary>
    public VariableSymbol? LentOf(LambdaExpression block) => lents.GetValueOrDefault(block);

    /// <summary>U71: whether an <c>attempt lend</c> lends the field <paramref name="field"/> of <paramref name="actor"/>, whose value then stands in a heap of its own.</summary>
    public bool IsLent(ClassSymbol actor, string field) => LentAt(actor, field) > 0;

    /// <summary>U71: the line of the first <c>attempt lend</c> of <paramref name="field"/> in the code of <paramref name="actor"/>, 0 with none.</summary>
    internal int LentAt(ClassSymbol actor, string field) => lentFields.TryGetValue(actor.Declared.Declaration, out var lines) ? lines.GetValueOrDefault(field) : 0;

    /// <summary>U46: the <c>attempt</c> as the checker read it.</summary>
    public AttemptInfo AttemptOf(AttemptExpression attempt) => attempts.TryGetValue(attempt, out var a) ? a : throw Missing("attempt", attempt.Line);

    /// <summary>Whether the checker read the <c>attempt</c>.</summary>
    public bool HasAttempt(AttemptExpression attempt) => attempts.ContainsKey(attempt);

    /// <summary>Z1: the statements of the <c>parallel</c> block as the checker read them, in the order they are written.</summary>
    public IReadOnlyList<ParallelStatement> ParallelOf(Block block) => parallels.TryGetValue(block, out var p) ? p : throw Missing("parallel block", block.Line);

    /// <summary>
    /// U30: the <c>Reason</c> of each block of <c>on crash</c> the checker read, in the order it read them, whose cases a <c>throw</c> names
    /// to the runtime for the copy into the supervisor's heap; none where the file holds no such block.
    /// </summary>
    public IReadOnlyList<KurzType> CrashReasons => crashReasons;

    /// <summary> Whether the expression is a read of a copied type that its expression still holds when something changes the place
    /// it was read from (M7): a read the code generator copies, so that a function value in it keeps what it holds (at a count and
    /// a release per such read).
    /// </summary>
    public bool IsHeldCopy(Expression expression) => heldCopies.Contains(expression);

    /// <summary>U12: whether the expression is an argument of a call that is no message, written after <c>copy</c>, whose value is a deep copy.</summary>
    public bool IsCopied(Expression expression) => copied.Contains(expression);

    /// <summary>
    /// U4, U17: whether the expression is an argument of a message or of a <c>spawn</c> that runs a call as it is evaluated, a call that can
    /// wait and so let other messages run, a crash of the message's callee among them, as the checker reads every call (<c>Checker.Calls</c>,
    /// the reading behind M7's count of a read of a <c>mut</c> parameter); the emitter builds a message in a heap of its own where any
    /// argument is such (<c>Emitter.EmitMessage</c>), and lists the heap of a <c>spawn</c> with its builder where such an argument is
    /// evaluated after that heap is made (<c>Emitter.EmitActorSpawn</c>).
    /// </summary>
    public bool CanWait(Expression argument) => waitingArguments.Contains(argument);

    /// <summary> U12: the lambda the checker saw for a function value that crosses into an actor as the argument <paramref
    /// name="expression"/>, whose environment the crossing copies with what it captures; null for any other expression.
    /// </summary>
    public LambdaExpression? CrossingLambda(Expression expression) => crossingLambdas.GetValueOrDefault(expression);

    private readonly HashSet<LambdaExpression> crossers = new(ReferenceEqualityComparer.Instance);

    /// <summary>U12: whether a value of the lambda crosses into an actor, from where the block of an <c>attempt</c> can take it on (U47).</summary>
    public bool Crosses(LambdaExpression lambda) => crossers.Contains(lambda);

    /// <summary>U12: whether the expression is an argument written after <c>move</c> that the check of what it ends passed (section 6), which the code generator passes copying nothing.</summary>
    public bool IsMove(Expression expression) => moves.Contains(expression);

    /// <summary>U12: whether a <c>move</c> names the variable, whose place the code generator empties at the move and lets go of through a test for the empty value, as rustc keeps a drop flag.</summary>
    public bool IsMoved(VariableSymbol variable) => movedVariables.Contains(variable);

    /// <summary>U12: whether the loop's body moves its variable, so that the loop takes its list.</summary>
    public bool TakesItsList(ForInStatement loop) => takingLoops.Contains(loop);

    /// <summary>U12, M3: whether the loop takes a list of items that cross with no word, whose block another value may hold that no <c>move</c> ends (issue K999).</summary>
    public bool TakesValues(ForInStatement loop) => valueLoops.Contains(loop);

    /// <summary>The loop that declares the variable, by its first name or by its second (C6), or null for a variable no loop declares.</summary>
    public ForInStatement? LoopOf(VariableSymbol variable) => variable.Kind != VariableKind.Loop ? null : DeclaringNode(variable) switch
    {
        ForInStatement f => f,
        LoopName second => secondNames.GetValueOrDefault(second),
        _ => null,
    };

    /// <summary>
    /// C12: how many loops a <c>break</c> or a <c>continue</c> crosses before the loop it leaves or goes on with, which its label names:
    /// 0 for the loop around it, which a jump without a label takes. A jump with a label that the checker did not count throws, as any
    /// node it did not read does, so that a path it missed fails where it is read and is not lowered as a jump to the loop around it.
    /// </summary>
    public int JumpDepth(Statement jump) => jumpDepths.TryGetValue(jump, out var depth) ? depth
        : jump is BreakStatement { Label: not null } or ContinueStatement { Label: not null } ? throw Missing("jump with a label", jump.Line)
        : 0;

    /// <summary>The arguments written after <c>move</c> that the check passed, for a reader of the model.</summary>
    public IReadOnlyCollection<Expression> Moves => moves;

    /// <summary>The loops that take their lists (<see cref="TakesItsList"/>).</summary>
    public IReadOnlyCollection<ForInStatement> TakingLoops => takingLoops;

    /// <summary>The variables a <c>move</c> names, for a reader of the model.</summary>
    public IReadOnlyCollection<VariableSymbol> MovedVariables => movedVariables;

    /// <summary>The type an arm's pattern names (C4, O5).</summary>
    public KurzType PatternTypeOf(TypePattern pattern) => patterns.TryGetValue(pattern, out var t) ? t : throw Missing("pattern", pattern.Line);

    public FunctionSymbol FunctionOf(FunctionDeclaration declaration) => functions.TryGetValue(declaration, out var f) ? f : throw Missing($"function `{declaration.Name}`", declaration.Line);

    /// <summary>Whether the checker read the function's declaration in this file, and made its symbol.</summary>
    internal bool HasFunction(FunctionDeclaration declaration) => functions.ContainsKey(declaration);

    /// <summary>The symbol of every function the checker read in this file, the methods of its classes and the copies of T33 among them.</summary>
    internal IEnumerable<FunctionSymbol> Functions => functions.Values;

    /// <summary>The symbol of a declaration of a block of C functions (R16).</summary>
    public FunctionSymbol CFunctionOf(ExternFunction declaration) => cFunctions.TryGetValue(declaration, out var f) ? f : throw Missing($"C function `{declaration.Name}`", declaration.Line);

    public DataSymbol DataTypeOf(TypeDeclaration declaration) => dataTypes.TryGetValue(declaration, out var d) ? d : throw Missing($"type `{declaration.Name}`", declaration.Line);

    /// <summary>The symbol of every data type the file declares.</summary>
    internal IEnumerable<DataSymbol> DataTypes => dataTypes.Values;

    /// <summary>The symbol of a declaration of a named union (D22).</summary>
    public UnionSymbol UnionOf(TypeDeclaration declaration) => unions.TryGetValue(declaration, out var u) ? u : throw Missing($"union `{declaration.Name}`", declaration.Line);

    /// <summary>The symbol of every named union the file declares (D22).</summary>
    internal IEnumerable<UnionSymbol> Unions => unions.Values;

    /// <summary>Whether the file of the model declares the <c>data</c> type, the named union, the <c>enum</c> or the flags type.</summary>
    internal bool Declares(TypeDeclaration declaration) => dataTypes.ContainsKey(declaration) || unions.ContainsKey(declaration) || enumerations.Contains(declaration);

    /// <summary>The statements of the file's top level, in their order: the code of the root actor (O6), declarations among them.</summary>
    internal IReadOnlyList<Statement> TopLevel { get; private set; } = [];

    internal void RecordTopLevel(IReadOnlyList<Statement> statements) => TopLevel = statements;

    /// <summary>
    /// Whether the member is read in a chain of <c>?.</c> (N5): it is read only where the chain did not stop, from the value of the type
    /// the type of its target makes nullable, and <paramref name="member"/> is its own type, which <see cref="TypeOf"/> gives nullable.
    /// </summary>
    public bool IsChainMember(MemberAccess access, out KurzType member) => chainMembers.TryGetValue(access, out member!);

    /// <summary>Whether the call stands after <c>?.</c> or <c>?[</c> (N5), and the call it is read as.</summary>
    internal bool IsChainCall(CallExpression call, out ChainCall chain) => chainCalls.TryGetValue(call, out chain!);

    /// <summary>
    /// K7: the call a read of a property is, <c>h.Count</c> or <c>Count</c> inside its class, whose callee is the read itself and which
    /// takes no arguments; null for any other expression.
    /// </summary>
    public CallExpression? PropertyCallOf(Expression read) => propertyReads.TryGetValue(read, out var call) ? call : null;

    /// <summary>S43: the bytes a <c>File.Embed</c> gives.</summary>
    internal byte[] EmbeddedFile(CallExpression call) => embeddedFiles[call];

    /// <summary>S43: the files a <c>Directory.Embed</c> gives, each by its path in the folder.</summary>
    internal IReadOnlyList<(string Path, byte[] Bytes)> EmbeddedFolder(CallExpression call) => embeddedFolders[call];

    internal void RecordEmbedded(CallExpression call, byte[] bytes) => embeddedFiles[call] = bytes;

    internal void RecordEmbedded(CallExpression call, IReadOnlyList<(string Path, byte[] Bytes)> files) => embeddedFolders[call] = files;

    /// <summary>T33: the text of each condition of a <c>T.Fields.Count(f => ...)</c> or a <c>Table.Uses.Count(t => ...)</c>, which the build answers in every copy, so that nothing of it runs.</summary>
    internal IReadOnlySet<(int Start, int End)> Answered => answered;

    internal void RecordAnswered(SourceSpan condition) => answered.Add((condition.Start, condition.End));

    /// <summary>Whether the member is <c>timestamp.Now</c>, the read of the wall clock (S15).</summary>
    public bool IsClockRead(MemberAccess access) => clockReads.Contains(access);

    internal void RecordClockRead(MemberAccess access) => clockReads.Add(access);

    /// <summary>Whether the call changes the value it is made on, a <c>mut</c> method or a member as <c>Add</c> is (M5), which a condition of <c>when</c> may do to a value of its own alone (U69).</summary>
    public bool ChangesReceiver(CallExpression call) => changing.Contains(call);

    internal void RecordChange(CallExpression call) => changing.Add(call);
    /// <summary>
    /// H8: what a read of a secret reads of the plain value, <c>key.Count</c>, <c>key[0]</c>, <c>key[0..&lt;16]</c> and <c>key.Declassify()</c>: the
    /// same expression on the secret's one field, which no program can name; null for any other expression.
    /// </summary>
    public Expression? SecretReadOf(Expression read) => secretReads.TryGetValue(read, out var plain) ? plain : null;

    internal void RecordSecretRead(Expression read, Expression plain) => secretReads[read] = plain;

    /// <summary>Whether the member is <c>instant.Now</c>, the read of the monotonic clock (S25).</summary>
    public bool IsMonotonicRead(MemberAccess access) => monotonicReads.Contains(access);

    internal void RecordMonotonicRead(MemberAccess access) => monotonicReads.Add(access);

    /// <summary>S34: whether the member access is <c>Environment.ProcessorCount</c>, the processors the process may use, counted at each read.</summary>
    public bool IsProcessorRead(MemberAccess access) => processorReads.Contains(access);

    internal void RecordProcessorRead(MemberAccess access) => processorReads.Add(access);

    /// <summary>
    /// S42: the number of the stream, 0 to 2, whose <c>IsTerminal</c> the member access is, <c>Stdin.IsTerminal</c>, <c>Stdout.IsTerminal</c> or
    /// <c>Stderr.IsTerminal</c>, asked of the system at each read; null for any other access.
    /// </summary>
    public int? TerminalReadOf(MemberAccess access) => terminalReads.TryGetValue(access, out var stream) ? stream : null;

    internal void RecordTerminalRead(MemberAccess access, int stream) => terminalReads[access] = stream;

    /// <summary>The record of a log call (P1).</summary>
    public LogSite LogSiteOf(CallExpression call) => logSites.TryGetValue(call, out var site) ? site : throw Missing("log call", call.Line);

    /// <summary>Whether the file holds a log call the checker read, so that the program reads <c>KURZ_LOG</c> at its start (P4).</summary>
    public bool HasLogSites => logSites.Keys.Any(c => !standIns.Contains(c));

    /// <summary>
    /// Whether the file holds a <c>spawn</c> the checker read, or a message to the name of a <c>per node</c> actor, which starts it (U52), whose
    /// actor's crash writes a log line, so that the program reads <c>KURZ_LOG</c> at its start (P4, U24), and <c>KURZ_THREADS</c> too (U35).
    /// </summary>
    public bool Spawns => calls.Any(p => !standIns.Contains(p.Key) && (p.Value.ByName || (p.Value.Kind == CallKind.ClassNew && p.Value.Target is ClassType { Symbol.IsActor: true })));

    /// <summary>
    /// Whether the file holds an <c>attempt</c> the checker read, whose block's crash writes the log line of an actor's (U46, U24), so that the
    /// program reads <c>KURZ_LOG</c> at its start (P5); it reads no <c>KURZ_THREADS</c> for it, since the code around the block waits for it (U35).
    /// </summary>
    public bool Attempts => attempts.Keys.Any(a => !standInAttempts.Contains(a));

    /// <summary>Whether the file holds a <c>parallel</c> block of two or more statements, a form that splits its work, whose statements run on the worker threads, so that the program reads <c>KURZ_THREADS</c> at its start (Z1, U35).</summary>
    public bool Splits => parallels.Any(p => !standInBlocks.Contains(p.Key) && p.Value.Count > 1);

    /// <summary>Whether the file holds a call on <c>Stdin</c> the checker read, so that the program declares the handle of its standard input (S22).</summary>
    public bool ReadsStdin => calls.Any(p => !standIns.Contains(p.Key) && p.Value.Kind is CallKind.StdinLines or CallKind.StdinRead or CallKind.StdinReadLine or CallKind.StdinReadAll or CallKind.StdinReadKey);

    internal void RecordLogSite(CallExpression call, LogSite site) => logSites[call] = site;

    private readonly HashSet<CallExpression> standIns = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// J2: a call of the copy of a template that the checker reads where its keyword is declared, code no program runs, so that it sets
    /// none of <see cref="HasLogSites"/>, <see cref="Spawns"/> and <see cref="ReadsStdin"/>, while a use of the keyword, which runs its
    /// expansion, sets them: the check of <c>std/</c> reads <c>every</c>'s template, whose job is an actor, and a program that uses no
    /// <c>every</c> reads no <c>KURZ_THREADS</c> and no <c>KURZ_LOG</c> for it.
    /// </summary>
    internal void RecordStandIn(CallExpression call) => standIns.Add(call);

    private readonly HashSet<Block> standInBlocks = new(ReferenceEqualityComparer.Instance);

    /// <summary>J2: a <c>parallel</c> block of such a copy, which sets no <see cref="Splits"/>, while one of a use's expansion sets it.</summary>
    internal void RecordStandIn(Block block) => standInBlocks.Add(block);

    private readonly HashSet<AttemptExpression> standInAttempts = new(ReferenceEqualityComparer.Instance);

    /// <summary>J2: an <c>attempt</c> of such a copy, which sets no <see cref="Attempts"/>, while one of a use's expansion sets it.</summary>
    internal void RecordStandIn(AttemptExpression attempt) => standInAttempts.Add(attempt);

    private readonly HashSet<CallExpression> rootJobs = new(ReferenceEqualityComparer.Instance);

    /// <summary> J15: the construction of the job of a use of <c>every</c>, which its template spawns, the root its supervisor wherever
    /// the code that spawns it runs, the child of an <c>attempt</c> among it, so that the job outlives that child (record section 10;
    /// <c>Emitter.EmitActorSpawn</c>), and the child of a statement of a <c>parallel</c> block too (assumed: the build's reading, which
    /// B1's question, on the block of an <c>attempt</c> and a keyword's template, did not name).
    /// </summary>
    internal void RecordRootJob(CallExpression construction) => rootJobs.Add(construction);

    /// <summary>J15: whether <paramref name="construction"/> builds such a job (<see cref="RecordRootJob"/>).</summary>
    public bool IsRootJob(CallExpression construction) => rootJobs.Contains(construction);

    /// <summary>K18: whether the expression, a name inside the class or <c>T.F</c>, reads a <c>static</c> field, whose constant a read gives.</summary>
    public bool IsStaticField(Expression read, out StaticFieldSymbol field) => staticFields.TryGetValue(read, out field!);

    internal void RecordStaticField(Expression read, StaticFieldSymbol field) => staticFields[read] = field;

    /// <summary>J17: whether the name reads a name a use at the top level of a file declares, whose constant a read gives.</summary>
    public bool IsDeclaredName(Expression read, out DeclaredNameSymbol name)
    {
        name = null!;
        return read is NameExpression n && declaredNames.TryGetValue(n, out name!);
    }

    internal void RecordDeclaredName(NameExpression read, DeclaredNameSymbol name) => declaredNames[read] = name;

    private readonly List<(Block Use, IReadOnlyList<(DeclaredNameSymbol Name, VariableSymbol Variable)> Names)> makings = [];
    private readonly List<CacheSymbol> caches = [];
    private readonly Dictionary<CachedExpression, CacheSymbol> cachedUses = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<CallExpression, CacheSymbol> cacheCalls = new(ReferenceEqualityComparer.Instance);

    /// <summary>J16: every cache the file declares and the checker took, in the order of the file, which the program's start opens.</summary>
    public IReadOnlyList<CacheSymbol> Caches => caches;

    /// <summary>J16: the cache a <c>cached</c> use reads.</summary>
    public CacheSymbol CacheOf(CachedExpression use) => cachedUses.TryGetValue(use, out var cache) ? cache : throw Missing("cached", use.Line);

    /// <summary>J16: the cache whose <c>Remove</c> or <c>Clear</c> the call is (<see cref="CallKind.CacheRemove"/>, <see cref="CallKind.CacheClear"/>).</summary>
    public CacheSymbol CacheOf(CallExpression call) => cacheCalls.TryGetValue(call, out var cache) ? cache : throw Missing("cache call", call.Line);

    internal void RecordCache(CacheSymbol cache) => caches.Add(cache);

    internal void RecordCached(CachedExpression use, CacheSymbol cache) => cachedUses[use] = cache;

    internal void RecordCacheCall(CallExpression call, CacheSymbol cache) => cacheCalls[call] = cache;

    /// <summary>
    /// J17: each use at the top level whose code makes its names, in the order of the uses, with each name and the variable its code
    /// declares, which the emitter runs once before the top-level code.
    /// </summary>
    public IReadOnlyList<(Block Use, IReadOnlyList<(DeclaredNameSymbol Name, VariableSymbol Variable)> Names)> Makings => makings;

    internal void RecordMaking(Block use, IReadOnlyList<(DeclaredNameSymbol Name, VariableSymbol Variable)> names) => makings.Add((use, names));

    /// <summary>R18: the class whose <c>IsSupported</c> the member reads, <c>X86.Sse41.IsSupported</c>, or null for any other member.</summary>
    public IntrinsicClass? SupportTestOf(MemberAccess access) => supportTests.TryGetValue(access, out var c) ? c : null;

    /// <summary>
    /// R18: the classes whose tests the flow of the code knows true where the statement, or the right side of <c>&amp;&amp;</c> or
    /// <c>||</c>, starts, as N3's flow knows a variable not null there; none where nothing is known or the node is no such place.
    /// </summary>
    public IReadOnlyList<IntrinsicClass> GuardsAt(Node node) => guards.TryGetValue(node, out var g) ? g : [];

    internal void RecordSupportTest(MemberAccess access, IntrinsicClass c) => supportTests[access] = c;

    internal void RecordGuards(Node node, IReadOnlyList<IntrinsicClass> classes)
    {
        if (classes.Count == 0)
        {
            guards.Remove(node);
        }
        else
        {
            guards[node] = classes;
        }
    }

    internal void RecordArguments(VariableSymbol arguments) => Arguments = arguments;

    internal void RecordType(Expression expression, Typed typed) => types[expression] = typed;

    internal void RecordName(NameExpression name, VariableSymbol variable) => names[name] = variable;

    internal void RecordFunctionName(NameExpression name, FunctionSymbol function) => functionNames[name] = function;

    internal void RecordDeclaration(object node, VariableSymbol variable)
    {
        declarations[node] = variable;
        declaringNodes[variable] = node;
    }

    internal void RecordCall(CallExpression call, CallInfo info) => calls[call] = info;

    internal void RecordCopy(FunctionSymbol original, FunctionSymbol copy)
    {
        copies.Add(copy);
        if (!copiesOf.TryGetValue(original, out var made))
        {
            copiesOf[original] = made = [];
        }

        made.Add(copy);
    }

    internal void RecordReader(FunctionSymbol function) => readers.Add(function);

    internal void RecordKindArm(Expression subject, MatchArm arm) => kindArms[subject] = arm;

    internal void RecordPasses(ForInStatement loop, IReadOnlyList<Block> blocks) => passes[loop] = blocks;

    internal void RecordMade(CallExpression call, CallExpression? construction) => made[call] = construction;

    internal void RecordMadeArgument(Expression argument) => madeArguments.Add(argument);

    /// <summary>T33, D25: the attribute a read of a pass found before its field, null where the field has none of that type.</summary>
    internal AttributeMark? AttributeOf(AttributeRead read) => attributeReads[read];

    internal void RecordAttribute(AttributeRead read, AttributeMark? found) => attributeReads[read] = found;

    internal void RecordAssignment(AssignOrDeclare assignment, VariableSymbol variable) => assignments[assignment] = variable;

    internal void RecordLambda(LambdaExpression lambda, LambdaInfo info, FunctionSymbol? function)
    {
        lambdas[lambda] = info;
        if (function is { IsGeneric: true })
        {
            genericLambdas[lambda] = function;
        }
    }

    internal void RecordAttempt(AttemptExpression attempt, AttemptInfo info) => attempts[attempt] = info;

    internal void RecordAttemptLambda(LambdaExpression lambda) => attemptLambdas.Add(lambda);

    internal void RecordLent(LambdaExpression block, VariableSymbol variable) => lents[block] = variable;

    internal void RecordLentFields(TypeDeclaration actor, IReadOnlyDictionary<string, int> lines) => lentFields[actor] = lines;

    internal void RecordParallel(Block block, IReadOnlyList<ParallelStatement> statements) => parallels[block] = statements;

    internal void RecordCrashReason(KurzType reason) => crashReasons.Add(reason);

    internal void RecordHeldCopy(Expression expression) => heldCopies.Add(expression);

    internal void RecordCopied(Expression expression) => copied.Add(expression);

    internal void RecordWaitingArgument(Expression argument) => waitingArguments.Add(argument);

    internal void RecordCrossingLambda(Expression expression, LambdaExpression lambda)
    {
        crossingLambdas[expression] = lambda;
        crossers.Add(lambda);
    }

    /// <summary>A <c>move</c> of <paramref name="value"/>; the loop of a variable it names takes its list, but where the block of an <c>attempt</c> that took a copy of the variable moves that <paramref name="copy"/> (J14, U47); <paramref name="joins"/> says whether the value joins a region (<see cref="TakesValues"/>).</summary>
    internal void RecordMove(Expression value, VariableSymbol? variable, bool copy, bool joins)
    {
        moves.Add(value);
        if (variable is not null)
        {
            movedVariables.Add(variable);
            if (!copy && LoopOf(variable) is { } loop)
            {
                takingLoops.Add(loop);
                if (!joins)
                {
                    valueLoops.Add(loop);
                }
            }
        }
    }

    /// <summary>Z5, U47: a variable a statement of a <c>parallel</c> block or the block of an <c>attempt</c> takes with <c>move</c>, whose place the block empties (<see cref="IsMoved"/>).</summary>
    internal void RecordTaken(VariableSymbol variable) => movedVariables.Add(variable);

    internal void RecordSecondName(ForInStatement loop) => secondNames[loop.Second!] = loop;

    internal void RecordFilled(ForInStatement loop, IReadOnlyList<VariableSymbol> cells) => filled[loop] = cells;

    internal void RecordJumpDepth(Statement jump, int depth) => jumpDepths[jump] = depth;

    internal void RecordPattern(TypePattern pattern, KurzType type) => patterns[pattern] = type;

    internal void RecordFunction(FunctionDeclaration declaration, FunctionSymbol symbol) => functions[declaration] = symbol;

    /// <summary>
    /// Y1, Y5: the function a test's body is checked as, with the test's parameters (Y17) and a <c>void</c> result, its declaration the test's line, a name
    /// <c>test "name"</c> and the test's block as its body, which no call can name; <see cref="FunctionOf"/> gives it too, by that declaration.
    /// </summary>
    public FunctionSymbol TestOf(TestDeclaration test) => tests.TryGetValue(test, out var f) ? f : throw Missing("test", test.Line);

    /// <summary>Y2: the tests of the file the checker read, in the order of the file, the cluster test's (Y8) not among them.</summary>
    public IReadOnlyList<TestDeclaration> Tests => testOrder;

    /// <summary>Y17: the function of each row of a test, in their order, which calls the test's (<see cref="TestOf"/>) with the row's values; none for a test without rows.</summary>
    public IReadOnlyList<FunctionSymbol> RowsOf(TestDeclaration test) => testRows.TryGetValue(test, out var rows) ? rows : throw Missing("test", test.Line);

    /// <summary>
    /// Y5, Y17: the functions <c>kurz test</c> runs for a test: its own for a test without parameters; for one with them its rows', then its own,
    /// which its generated inputs call (<see cref="HasInputs"/>).
    /// </summary>
    public IReadOnlyList<FunctionSymbol> RunsOf(TestDeclaration test) => HasInputs(test) || RowsOf(test).Count == 0 ? [.. RowsOf(test), TestOf(test)] : RowsOf(test);

    /// <summary>Y17: whether the test runs on generated inputs: it has a parameter, and the type of each has a generator (<see cref="Ungenerated"/>).</summary>
    public bool HasInputs(TestDeclaration test) => test is { Parameters.Count: > 0 } && Ungenerated(test) is null;

    /// <summary>
    /// Y17: the type for which no input is made, the one of the test's first parameter that has none or one inside it (<see cref="InputTypes.Refused(KurzType)"/>),
    /// null where there is none; a test with rows runs them alone, and one without is <c>no-generator</c>.
    /// </summary>
    public KurzType? Ungenerated(TestDeclaration test) => TestOf(test).Parameters.Select(p => InputTypes.Refused(p.Type)).FirstOrDefault(t => t is not null);

    private readonly List<(RunValueDeclaration Declaration, VariableSymbol Read)> runValues = [];

    /// <summary>Y15: the values for the run, in the order the run computes them, each with the variable the tests read it by.</summary>
    public IReadOnlyList<(RunValueDeclaration Declaration, VariableSymbol Read)> RunValues => runValues;

    internal void RecordRunValue(RunValueDeclaration declaration, VariableSymbol read) => runValues.Add((declaration, read));

    internal void RecordTest(TestDeclaration test, FunctionSymbol symbol, IReadOnlyList<FunctionSymbol> rows)
    {
        tests[test] = symbol;
        testRows[test] = rows;
        testOrder.Add(test);
        foreach (var f in rows.Prepend(symbol))
        {
            functions[f.Declaration!] = f;
        }
    }

    /// <summary>Y6: a <c>check</c> the checker read, with its text and the comparison whose two sides its failure shows.</summary>
    public Assertion AssertionOf(AssertionStatement check) => assertions.TryGetValue(check, out var a) ? a : throw Missing("check", check.Line);

    /// <summary>Y20: the snapshots of the program, each with the test it stands in, in the order of the source; one that stands in a block a keyword's body writes twice stands once.</summary>
    public IReadOnlyList<(TestDeclaration Test, SnapshotStatement Check)> Snapshots => [.. snapshots.Values];

    private readonly SortedDictionary<int, (TestDeclaration, SnapshotStatement)> snapshots = [];

    internal void RecordSnapshot(TestDeclaration test, SnapshotStatement check) => snapshots[check.Start] = (test, check);

    internal void RecordAssertion(AssertionStatement check, Assertion assertion) => assertions[check] = assertion;

    internal void RecordCFunction(ExternFunction declaration, FunctionSymbol symbol) => cFunctions[declaration] = symbol;

    internal void RecordDataType(TypeDeclaration declaration, DataSymbol symbol) => dataTypes[declaration] = symbol;

    internal void RecordUnion(TypeDeclaration declaration, UnionSymbol symbol) => unions[declaration] = symbol;

    internal void RecordEnumeration(TypeDeclaration declaration) => enumerations.Add(declaration);

    internal void RecordChainMember(MemberAccess access, KurzType member) => chainMembers[access] = member;

    internal void RecordChainCall(CallExpression call, ChainCall chain) => chainCalls[call] = chain;

    internal void RecordPropertyRead(Expression read, CallExpression call) => propertyReads[read] = call;

    /// <summary>The symbol of a class of the file (K1).</summary>
    public ClassSymbol ClassOf(TypeDeclaration declaration) => classes.TryGetValue(declaration, out var c) ? c : throw Missing($"class `{declaration.Name}`", declaration.Line);

    /// <summary>The classes of the file, in the order they are declared.</summary>
    public IEnumerable<ClassSymbol> Classes => classes.Values;

    /// <summary>
    /// K21: the direct descendants of a <c>closed</c> type, whose arms cover it (O8): of a class, the classes of the file that name it as
    /// their base; of a <c>data</c> type, the <c>data</c> types that do; of an interface, the classes and actors that name it among their
    /// interfaces, the classes an <c>impl</c> block of it is for, and the interfaces that extend it; null for a type that is not
    /// <c>closed</c>. A generic <c>data</c> type stands with its own type parameters, which no arm of an instance covers. A type derived from a direct descendant is that descendant's to cover, as C# 15 reads <c>closed</c>, which does not
    /// pass on to a derived type.
    /// </summary>
    public IReadOnlyList<KurzType>? DirectDescendants(KurzType type) => type switch
    {
        ClassType { Symbol.IsClosed: true } k => [.. Classes.Where(c => ReferenceEquals(c.Base, k.Symbol)).Select(c => (KurzType)new ClassType(c))],
        DataType { Symbol.IsClosed: true } d => [.. DataTypes.Where(x => ReferenceEquals(x.Base, d.Symbol)).Select(x => (KurzType)new DataType(x, x.TypeParameters.Select(t => (KurzType)new TypeParameterType(t)).ToList()))],
        InterfaceType { Symbol.IsClosed: true } i => [
            .. Classes.Where(c => c.Interfaces.Contains(i.Symbol)).Select(c => (Type: c.IsActor ? new ActorType(c) : (KurzType)new ClassType(c), c.Declaration.Line))
                .Concat(i.Symbol.ExtendedBy.Select(e => (Type: (KurzType)new InterfaceType(e), e.Declaration.Line))).OrderBy(d => d.Line).Select(d => d.Type),
        ],
        _ => null,
    };

    /// <summary>The variable that holds a method's instance, <c>this</c> (K7); of a method of an instance of a generic class, its class's method's (T19).</summary>
    public VariableSymbol ThisOf(FunctionSymbol method) => receivers.TryGetValue(method.Declared, out var v) ? v : throw Missing($"`this` of `{method.Name}`", method.Line);

    /// <summary>K14: the variable that holds the instance a constructor of a class's body builds, <c>this</c>.</summary>
    public VariableSymbol ThisOf(ConstructorSymbol constructor) => constructorReceivers.TryGetValue(constructor, out var v) ? v : throw Missing($"`this` of the constructor of `{constructor.Owner.Name}`", constructor.Line);

    /// <summary>K14: whether an assignment of a field in a constructor is its first, on every path, so that the field holds no value it lets go of.</summary>
    public bool IsFieldInitialization(AssignOrDeclare assignment) => fieldInitializations.Contains(assignment);

    /// <summary>K7: the instance being built, through which the defaults of a class's body fields read the fields above them; of an instance of a generic class, its class's (T19).</summary>
    public VariableSymbol FieldsThisOf(ClassSymbol symbol) => buildReceivers.TryGetValue(symbol.Declared, out var v) ? v : throw Missing($"the instance the defaults of `{symbol.Name}` read", symbol.Line);

    /// <summary>
    /// Inside a method, a name that means a field of its instance (K7): a read, a <see cref="NameExpression"/>, or an assignment, an
    /// <see cref="AssignOrDeclare"/>, with the variable <c>this</c> it goes through; a <see cref="ThisExpression"/> is <c>this</c> itself.
    /// </summary>
    public bool IsImplicitField(object node, out VariableSymbol thisVariable, out FieldSymbol? field)
    {
        var found = implicitFields.TryGetValue(node, out var entry);
        thisVariable = entry.This;
        field = entry.Field;
        return found;
    }

    /// <summary>
    /// F15 with K14: whether <paramref name="variable"/> stands for a field in the lambdas made while its instance is built, which take the
    /// field's value and not the instance (issue K1085); the value is read through <paramref name="thisVariable"/> where such a lambda is made.
    /// </summary>
    public bool IsHeldField(VariableSymbol variable, out VariableSymbol thisVariable, out FieldSymbol field)
    {
        var found = heldFields.TryGetValue(variable, out var entry);
        thisVariable = entry.This;
        field = entry.Field;
        return found;
    }

    internal void RecordHeldField(VariableSymbol variable, VariableSymbol thisVariable, FieldSymbol field) => heldFields[variable] = (thisVariable, field);

    internal void RecordClass(TypeDeclaration declaration, ClassSymbol symbol) => classes[declaration] = symbol;

    private readonly HashSet<ClassSymbol> weakTargets = new(ReferenceEqualityComparer.Instance);

    /// <summary>R3, R5: the classes the file writes <c>weak</c> before, <c>weak T?</c>, a class of <c>std/</c> and an instance of a generic class among them.</summary>
    public IReadOnlyCollection<ClassSymbol> WeakTargets => weakTargets;

    internal void RecordWeakTarget(ClassSymbol target) => weakTargets.Add(target);

    internal void RecordThis(FunctionSymbol method, VariableSymbol thisVariable) => receivers[method] = thisVariable;

    internal void RecordFieldsThis(ClassSymbol symbol, VariableSymbol thisVariable) => buildReceivers[symbol] = thisVariable;

    internal void RecordThis(ConstructorSymbol constructor, VariableSymbol thisVariable) => constructorReceivers[constructor] = thisVariable;

    /// <summary>
    /// I4: the methods of interfaces a method of a class or of an actor implements, whose clauses it checks where it runs; of a method of an
    /// instance of a generic class, those of the method of the class as declared (T19, issue K1316).
    /// </summary>
    public IReadOnlyList<FunctionSymbol> InheritsOf(FunctionSymbol method) => inherits.TryGetValue(method.Declared, out var list) ? list : [];

    internal void RecordInherits(FunctionSymbol method, FunctionSymbol source)
    {
        if (!inherits.TryGetValue(method, out var list))
        {
            list = [];
            inherits[method] = list;
        }

        list.Add(source);
    }

    private readonly Dictionary<FunctionSymbol, List<FunctionSymbol>> inherits = new(ReferenceEqualityComparer.Instance);

    /// <summary>K14: the last reading of a loop's body stands, so a reading that finds the assignment no first one takes the mark back.</summary>
    internal void RecordFieldInitialization(AssignOrDeclare assignment, bool first)
    {
        if (first)
        {
            fieldInitializations.Add(assignment);
        }
        else
        {
            fieldInitializations.Remove(assignment);
        }
    }

    internal void RecordImplicitField(object node, VariableSymbol thisVariable, FieldSymbol? field) => implicitFields[node] = (thisVariable, field!);

    private static InvalidOperationException Missing(string what, int line) =>
        new($"the checker did not read the {what} at line {line}: the model is read for a program the checker read without an error and without `not supported`");
}
