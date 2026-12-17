# 13. Files, sockets and the process

### S1 (decided, §12) A failed call returns `IoError`

A call on a file or a socket returns a failure of the system, or of the path or the address it was
given, as the case `IoError` of its result, and raises no exception for it, while what raises anywhere
raises in it too (S3, S6): `File.Open(path)` is a `File | IoError`. Every file sees `data IoError(IoKind Kind, int
Code, string Path)`, as it sees `Invalid` (D18): `Kind` is the kind of the failure, `Code` the
system's number for it, and `Path` the path or the address the call was about. The text of an
`IoError` (A3) is the words of its kind, its name's words in lower case, a colon and its path,
`not found: data/x.bin`, and the words alone where the path is empty; the kind `Other` adds the
system's number after its words, `other (os error 24): probe.txt`. `IoKind` is an `enum` (D12)
whose values are the kinds Rust 1.82's `ErrorKind` gives the error numbers of Linux, with each
abbreviation written out: `NotFound`, `PermissionDenied`, `AlreadyExists`, `NotADirectory`,
`IsADirectory`, `DirectoryNotEmpty`, `ReadOnlyFilesystem`, `FilesystemLoop`,
`StaleNetworkFileHandle`, `InvalidInput`, `InvalidFilename`, `ArgumentListTooLong`, `StorageFull`,
`FilesystemQuotaExceeded`, `FileTooLarge`, `NotSeekable`, `TooManyLinks`, `CrossesDevices`,
`ResourceBusy`, `ExecutableFileBusy`, `Deadlock`, `Interrupted`, `WouldBlock`, `OutOfMemory`,
`Unsupported`, `TimedOut`, `BrokenPipe`, `AddressInUse`, `AddressNotAvailable`, `NetworkDown`,
`NetworkUnreachable`, `HostUnreachable`, `ConnectionRefused`, `ConnectionReset`,
`ConnectionAborted` and `NotConnected`; beside them `WriteZero` and `InvalidData`, which no number gives,
and `Other` for a number none of them has, which Rust gives `Uncategorized`. In a build for Windows a
failure's kind is the one Rust 1.82's `ErrorKind` gives the error code of Windows, `Other` for a code to
which it gives `Uncategorized`, and `Other` with the number 0 where the system names no code, `Code` is
that code, and the text is the same, `other (os error 6): probe.txt` (§12, the owner, 2026-12-12, issue 775, comment
7649853468, Q5, "Same kinds, Windows code", against the numbers of Linux on Windows). A path that holds a NUL byte is `InvalidInput` and a write
of which the system takes no byte `WriteZero`, each with the number 0, which every error that is not the system's has, but for a socket's own read, write
or `Accept` whose bound (S9) the poller's timer ends, which gives 11 outside the HTTP client's call (§12, the owner, 2026-11-13, #519, comment 6851105334, "Keep 11
(Recommended)", and comment 6855469829, "11, as a read (Recommended)"), and for the seek of a stream in a build for Windows, which gives `ERROR_SEEK_ON_DEVICE`, 132, with no call of the system, as the system of Linux gives `ESPIPE` there (S27; assumed there), while the end of the HTTP client's call time gives 0, and a
read, a write or a connect inside the call gives that 0 whichever bound ends it,
its own (S9) or the call's, as the client maps a socket's run-out to the end of its call time (W16; §12, the
owner, 2026-11-05, #110, comment 6657251329, T2, "always 0", "a socket's run-out is mapped to it"). A call that
names two paths names the first in its error. *(assumed, §12: what raises in a call on a file or a socket, the
list, the words, the number 0 of an error that is not the system's, a NUL in a path and `WriteZero`, the text
without a path and the first path)*

Case: [system/open-missing.kz](../corpus/system/open-missing.kz)
```kurz
match File.Open("no-such-file.txt") {
    File => print("opened")
    IoError e => {
        print(e)
        print(e.Kind)
        print(e.Code)
    }
}
```

Case: [system/path-with-nul.kz](../corpus/system/path-with-nul.kz)
```kurz
match File.Create("a\0b") {
    File => print("created")
    IoError e => {
        print(e.Kind)
        print(e.Code)
    }
}
```

Case: [system/park-file-missing.kz](../corpus/system/park-file-missing.kz)
```kurz
// an opening inside a message runs on the pool of threads for blocking calls (S10), and one that fails gives the error a call
// on the thread that runs every actor gives (S1): its kind, its number and the path it was given, as `open-missing.kz` holds
// for the top-level code
actor Opener {
    pub string Open() {
        return match File.Open("park-file-missing.txt") {
            File => "opened"
            IoError e => "{e}\n{e.Kind}\n{e.Code}"
        }
    }
}

o = spawn Opener()
print(o.Open())
```

### S2 (decided, §12) Opening and creating a file

`File.Open(path)` opens the file at `path` to read it, and `File.Create(path)` creates a file at
`path` to write it, or empties the one there; each returns `File | IoError`. A path is a `string`,
relative to the working directory of the process where it does not start with `/`. A file that
`File.Create` makes takes the permissions 0666 less the process's `umask`. A descriptor is opened
close-on-exec. A read of a file opened by `File.Create`, or a write of one opened by `File.Open`, is
the error the system gives, `Other` with the number 9. *(assumed, §12: the path a `string`, the
working directory, close-on-exec and the error of the wrong direction)* In a build for Windows a path
takes `/` and `\` alike as a separator and reaches the system as Rust 1.82's `maybe_verbatim` gives
it: as it is where it is a drive alone, here any unit that is not a separator and a colon, as
`maybe_verbatim` matches it, starts with such a drive and a separator or with two separators,
and is shorter than 248 units with its NUL, or is empty or starts with `\\?\` or `\??\`; else made absolute by
`GetFullPathNameW`, against the current directory of its drive where it starts with such a drive and no
separator and against the root of the current directory's drive where it starts with one separator,
and given the prefix of a verbatim path as Rust 1.82's `get_long_path` gives it, `\\?\` before a drive, `\\?\` in
place of the `\\.\` of a device and `\\?\UNC\` in place of the two separators of a share, so that a path past the 260
units of `MAX_PATH` is taken whole; a file takes the security its directory gives it, a handle is
one no child takes, each file is opened so that a read, a write and a delete beside it are let
through, as Rust opens it, and the error of the wrong direction is the one Windows gives. *(assumed,
§12: the form of a path on Windows, its prefix, the sharing, the security of a file, the handle no
child takes and the error of the wrong direction, as Rust 1.82)*

Case: [system/write-read.kz](../corpus/system/write-read.kz)
```kurz
int | IoError Roundtrip() {
    file = File.Create("roundtrip.txt")
    file.Write("hello".Bytes)
    file.Close()
    f = File.Open("roundtrip.txt")
    mut buffer = Bytes()
    print(f.Read(mut buffer, 100))
    print(string.FromUtf8(buffer) else {
        InvalidUtf8 => "not UTF-8"
    })
    end = f.Read(mut buffer, 100)
    File.Delete("roundtrip.txt")
    return end
}

match Roundtrip() {
    int end => print(end)
    IoError e => print(e)
}
```

Case: [system/open-missing.kz](../corpus/system/open-missing.kz)

### S3 (decided, §12) Reading appends to a list

`f.Read(mut into, max)` reads up to `max` bytes, an `int`, appends them at the end of `into`, a
`Bytes`, and returns their count, `int | IoError`. A read at the end of a file, or of a connection its
peer closed, reads no bytes and returns 0. `into` grows as `Add` grows a list (M9): the room for
`max` more bytes is made before the read, so that a count and a `max` past the largest `int` raise
`allocation-failed` before any byte is read, and a block another value shares is copied first (M3).
A `max` below 0 raises `index-out-of-range`. `into.Clear()` empties a list and keeps its room (M9).
*(assumed, §12: the room before the read and a `max` below 0)*

A read goes through a buffer of 8 KiB that the handle keeps, a `File`'s and a `TcpStream`'s alike
(§12, the owner, 2026-11-02, "the stream keeps a read buffer", 8 KiB "as Rust's `BufReader`", and a
`File` too, against the stream alone). It reads as Rust's `BufReader::read` reads: the bytes the
buffer holds go first, at most `max` of them, with no system call; where it holds none, a `max` of
8 KiB or more is read straight into `into`, past the buffer, and a smaller one fills the buffer with
one read of the system and takes at most `max` of what that read gave (§12, the owner, 2026-11-03,
issue 39, comment 6605104107). A `max` of 0 takes none of the bytes the buffer holds and keeps them;
where the buffer holds none, a `max` of 0 goes straight, so that it reads nothing and waits for no
byte of the system, as it did before the buffer. A `max` of 0 enters the call as every `Read` does,
so that through a holder of a closed handle it gets S5's error, and otherwise takes the handle's lock
to look at the buffer, as every `Read` does (below). `Read`, a `File`'s `Lines()` (S16), and `Fill` and
`Consume` (S24) are the ways to the buffered bytes. The buffer is
made at the handle's first read that fills it, in the heap that holds the handle, so that it lives as
long as the handle, `Stdin`'s in a heap of its reader's own, as long as the process (S22), and every
holder shares it (S5), under the handle's lock: a fill holds the lock while its read waits, so that a read or a pull through another holder
waits behind it, and a read that goes straight lets it go before it waits. A read that fails, or
whose time runs out (S9), stores nothing in the buffer. A `Write` after buffered reads of one handle
would land where the program's reads ended, the position moved back over the bytes read ahead, as
C#'s `FileStream` moves it, which no handle reaches, since `File.Open` opens a file to read and
`File.Create` to write (S2) and a stream has no position; a second `File.Open` of a file has its own
descriptor, position and buffer. *(assumed, §12: the `max` of 0, the buffer made at the first fill,
the heap it is made in, every holder sharing it under the lock, the read that fails storing nothing, the write after
buffered reads and the second handle)*

Case: [system/read-appends.kz](../corpus/system/read-appends.kz)
```kurz
void | IoError Chunks() {
    File.WriteAll("chunks.txt", "abcdef".Bytes)
    f = File.Open("chunks.txt")
    mut buffer = Bytes()
    f.Read(mut buffer, 3)
    print(buffer.Count)
    f.Read(mut buffer, 3)
    print(buffer.Count)
    buffer.Clear()
    print(buffer.Count)
    f.Close()
    File.Delete("chunks.txt")
}

Chunks() else {
    IoError e => print(e)
}
```

Case: [system/write-read.kz](../corpus/system/write-read.kz)

Case: [system/read-negative-max.kz](../corpus/system/read-negative-max.kz)
```kurz
void | IoError Negative() {
    File.WriteAll("negative.txt", "abc".Bytes)
    f = File.Open("negative.txt")
    File.Delete("negative.txt")
    mut buffer = Bytes()
    int max = -1
    f.Read(mut buffer, max)
}

Negative() else {
    IoError e => print(e)
}
```

Case: [system/read-buffer-fill.kz](../corpus/system/read-buffer-fill.kz)
```kurz
void | IoError Show() {
    mut small = Bytes()
    for i in 0..<3000 {
        small.Add(byte(i % 251))
    }

    // 3000 bytes read one at a time from a stream: a read of the system fills the buffer of 8 KiB with what the stream holds, and the
    // reads after it take their byte from the buffer, in order
    listener = TcpListener.Bind("127.0.0.1:0")
    client = TcpStream.Connect("127.0.0.1:{listener.Port}")
    server = listener.Accept()
    client.Write(small)
    mut got = Bytes()
    for i in 0..<3000 {
        server.Read(mut got, 1)
    }

    print("{got.Count} {got == small}")

    // the same from a file
    mut sent = Bytes()
    for i in 0..<20000 {
        sent.Add(byte(i % 251))
    }

    File.WriteAll("read-buffer-fill.txt", sent)
    f = File.Open("read-buffer-fill.txt")
    File.Delete("read-buffer-fill.txt")
    mut read = Bytes()
    for i in 0..<3000 {
        f.Read(mut read, 1)
    }

    print("{read.Count} {read == small}")
}

Show() else {
    IoError e => print(e)
}
```

Case: [system/read-buffer-second.kz](../corpus/system/read-buffer-second.kz)
```kurz
string Text(Bytes bytes) {
    text = string.FromUtf8(bytes) else {
        InvalidUtf8 => "?"
    }

    return text
}

// a second `File.Open` of a file has its own descriptor, position and buffer: the first handle's read of one byte fills its buffer
// with the file's 6 bytes, and the second handle's first read still starts at the file's first byte; each handle's next read takes
// the byte after its own
void | IoError Show() {
    File.WriteAll("read-buffer-second.txt", "abcdef".Bytes)
    f = File.Open("read-buffer-second.txt")
    mut one = Bytes()
    f.Read(mut one, 1)
    h = File.Open("read-buffer-second.txt")
    File.Delete("read-buffer-second.txt")
    mut two = Bytes()
    h.Read(mut two, 1)
    print("{Text(one)} {Text(two)}")
    f.Read(mut one, 1)
    h.Read(mut two, 1)
    print("{Text(one)} {Text(two)}")
    f.Close()
    h.Close()
}

Show() else {
    IoError e => print(e)
}
```

Case: [system/read-buffer-straight.kz](../corpus/system/read-buffer-straight.kz)
```kurz
void | IoError Show() {
    mut sent = Bytes()
    for i in 0..<20000 {
        sent.Add(byte(i % 251))
    }

    File.WriteAll("read-buffer-straight.txt", sent)
    g = File.Open("read-buffer-straight.txt")
    File.Delete("read-buffer-straight.txt")

    // a read of 8 KiB or more into an empty buffer goes straight to the list
    mut large = Bytes()
    print(g.Read(mut large, 10000))

    // a smaller one fills the buffer with 8192 bytes and takes one; a read of 8 KiB or more then takes the 8191 the buffer holds and
    // no more, with no system call, and the next one, with the buffer empty, goes straight to the list again
    one = g.Read(mut large, 1)
    rest = g.Read(mut large, 10000)
    print("{one} {rest}")
    print(g.Read(mut large, 10000))
}

Show() else {
    IoError e => print(e)
}
```

Case: [system/read-buffer-limit.kz](../corpus/system/read-buffer-limit.kz)
```kurz
// a read of `first` bytes into the empty buffer of a file of 20000 bytes, then a read of 8 KiB or more: the counts and whether the
// bytes read are the file's first ones in order
void | IoError Reads(int first) {
    mut sent = Bytes()
    for i in 0..<20000 {
        sent.Add(byte(i % 251))
    }

    File.WriteAll("read-buffer-limit.txt", sent)
    f = File.Open("read-buffer-limit.txt")
    File.Delete("read-buffer-limit.txt")
    mut read = Bytes()
    a = f.Read(mut read, first)
    b = f.Read(mut read, 10000)
    mut same = true
    for i in 0..<read.Count {
        if read[i] != sent[i] {
            same = false
        }
    }

    print("{a} {b} {same}")
    f.Close()
}

// 8191, one byte short of the buffer, fills it with 8192 bytes and takes 8191, so that the next read takes the one byte the buffer
// holds and no more; 8192 goes straight to the list and leaves the buffer empty, so that the next read goes straight too, where a fill
// of 8192 would give the same bytes and leave the buffer as empty
Reads(8191) else {
    IoError e => print(e)
}

Reads(8192) else {
    IoError e => print(e)
}
```

Case: [system/read-buffer-zero.kz](../corpus/system/read-buffer-zero.kz)
```kurz
void | IoError Show() {
    listener = TcpListener.Bind("127.0.0.1:0")
    client = TcpStream.Connect("127.0.0.1:{listener.Port}")
    server = listener.Accept()
    server.SetReadTimeout(50ms)
    mut got = Bytes()

    // a `max` of 0 reads nothing and waits for no byte, where a read that waited would run out of time
    print(server.Read(mut got, 0))

    // and it reads nothing where the stream holds bytes, which the next read takes
    client.Write("ab".Bytes)
    print(server.Read(mut got, 0))
    print(server.Read(mut got, 2))
}

Show() else {
    IoError e => print(e)
}
```

Case: [system/read-buffer-zero-held.kz](../corpus/system/read-buffer-zero-held.kz)
```kurz
void | IoError Show() {
    mut sent = Bytes()
    for i in 0..<20000 {
        sent.Add(byte(i % 251))
    }

    File.WriteAll("read-buffer-zero-held.txt", sent)
    f = File.Open("read-buffer-zero-held.txt")
    File.Delete("read-buffer-zero-held.txt")

    // a read of one byte fills the buffer with 8192 bytes and takes one; a `max` of 0 then takes none of the 8191 the buffer holds and
    // keeps them, so that the next read of 8 KiB or more takes all of them, the file's first 8192 bytes in order
    mut read = Bytes()
    one = f.Read(mut read, 1)
    zero = f.Read(mut read, 0)
    rest = f.Read(mut read, 10000)
    mut same = read.Count == 8192
    for i in 0..<read.Count {
        if read[i] != sent[i] {
            same = false
        }
    }

    print("{one} {zero} {rest} {same}")
    f.Close()
}

Show() else {
    IoError e => print(e)
}
```

Case: [system/read-buffer-zero-closed.kz](../corpus/system/read-buffer-zero-closed.kz)
```kurz
// a `Close` through one holder after a read of one byte filled the buffer with the file's 3 bytes: through the other holder, a `max`
// of 0 enters the call as every `Read` does, and gets the closed handle's error, not the 0 of a read that looks at no buffer; the list
// keeps the one byte read before
void | IoError Show() {
    File.WriteAll("read-buffer-zero-closed.txt", "abc".Bytes)
    f = File.Open("read-buffer-zero-closed.txt")
    File.Delete("read-buffer-zero-closed.txt")
    g = f
    mut read = Bytes()
    print(f.Read(mut read, 1))
    f.Close()
    match g.Read(mut read, 0) {
        int n => print(n)
        IoError e => print(e)
    }

    print(read.Count)
}

Show() else {
    IoError e => print(e)
}
```

Case: [system/read-buffer-failed-windows.kz](../corpus/system/read-buffer-failed-windows.kz)
```kurz
// `read-buffer-failed.kz` on Windows: each read whose time runs out is `TimedOut` with `WSAETIMEDOUT`, 10060 (section 12, issue 775, comment 7659105967, Q2 at its default)
void | IoError Show() {
    listener = TcpListener.Bind("127.0.0.1:0")
    client = TcpStream.Connect("127.0.0.1:{listener.Port}")
    server = listener.Accept()
    server.SetReadTimeout(50ms)
    mut got = Bytes()

    // a read that would fill the buffer, and one that goes straight to the list, each run out of time with nothing sent: each stores
    // nothing and lets the read after it in
    match server.Read(mut got, 1) {
        int n => print(n)
        IoError e => print("{e.Kind} {e.Code}")
    }

    match server.Read(mut got, 10000) {
        int n => print(n)
        IoError e => print("{e.Kind} {e.Code}")
    }

    client.Write("x".Bytes)
    n = server.Read(mut got, 1)
    print("{n} {got[0]}")
}

Show() else {
    IoError e => print(e)
}
```

Case: [system/read-buffer-failed.kz](../corpus/system/read-buffer-failed.kz)
```kurz
void | IoError Show() {
    listener = TcpListener.Bind("127.0.0.1:0")
    client = TcpStream.Connect("127.0.0.1:{listener.Port}")
    server = listener.Accept()
    server.SetReadTimeout(50ms)
    mut got = Bytes()

    // a read that would fill the buffer, and one that goes straight to the list, each run out of time with nothing sent: each stores
    // nothing and lets the next read in
    match server.Read(mut got, 1) {
        int n => print(n)
        IoError e => print("{e.Kind} {e.Code}")
    }

    match server.Read(mut got, 10000) {
        int n => print(n)
        IoError e => print("{e.Kind} {e.Code}")
    }

    client.Write("x".Bytes)
    n = server.Read(mut got, 1)
    print("{n} {got[0]}")
}

Show() else {
    IoError e => print(e)
}
```

Case: [system/read-buffer-close.kz](../corpus/system/read-buffer-close.kz)
```kurz
void | IoError Show() {
    // a read of one byte fills the file's buffer with the 20 bytes the file holds; its close drops the 19 no read took, and a read
    // after it is S5's error and takes none of them
    File.WriteAll("read-buffer-close.txt", "abcdefghijklmnopqrst".Bytes)
    f = File.Open("read-buffer-close.txt")
    File.Delete("read-buffer-close.txt")
    mut read = Bytes()
    print(f.Read(mut read, 1))
    f.Close()
    match f.Read(mut read, 1) {
        int n => print(n)
        IoError e => print("{e.Kind} {e.Code}")
    }
}

Show() else {
    IoError e => print(e)
}
```

### S24 (decided, §12) Looking into the read buffer

`s.Fill(mut into)` appends to `into`, a `Bytes`, what the read buffer of a `File` or a `TcpStream`
holds (S3), all of it, and consumes none of it, as Rust's `BufRead::fill_buf` gives the buffer: where
the buffer holds bytes it makes no system call, and where it holds none it first fills it with one
read of the system, as a `Read` below 8 KiB fills it. `s.Consume(n)` drops the first `n` of the bytes
the buffer holds, as `BufRead::consume` does, so that the next `Read` or `Fill` starts after them. A
reader so looks at a message's head without taking what follows it: it fills,
finds the head's end in the bytes it was given, and consumes that far (§12, the owner, 2026-11-03,
issue 110, comment 6615078257, against the same two members visible to `std/` alone and against a
`Read` of one byte at a time; the cost is two public members, and a program can misuse `Consume`).
Each `Fill` appends a copy of what the buffer holds, up to 8 KiB, to `into`, where Rust's `fill_buf`
lends a slice of the buffer, so that a `Fill` of a buffer that still holds bytes copies them again
and `into` grows with each call.

`Consume` returns `void | IoError` and is a call in flight, as every call on a handle is (S5), so that
through a holder of a closed handle it gets the closed handle's error; an `n` past the bytes the
buffer holds, or below 0, raises `index-out-of-range`, as an index past a list's end does, the bound
Rust's documentation of `consume` states, enforced as C#'s `PipeReader.AdvanceTo` enforces it (§12,
the owner, 2026-11-03, issue 110, comment 6615355264, against such an `n` clamped, as Rust's
`BufReader` clamps it, and against a plain `void` that does nothing on a closed handle). An `n` below
0 raises before the call enters the handle, as a `Read`'s `max` below 0 does, so that it raises
through a holder of a closed handle too, and an `n` past the bytes held is found under the handle's
lock, after the call entered, so that through a holder of a closed handle it gets the closed handle's
error, as C#'s `FileStream.Read` checks its arguments before it finds the stream closed (§12, the
owner, 2026-11-04, issue 39, comment 6643376941, Q2 of issue 156, comment 6621376360, against the
closed handle first and against the order left unwritten).

`Fill` returns the count it appended, `int | IoError`, 0 at the end of a file or of a connection its
peer closed, as a `Read` does, and `into` grows as `Add` grows a list (M9). A pull of a line (S16)
starts after the bytes a `Consume` dropped, as the next `Read` does. A `Fill` is a call in
flight too, and one that fills is a read as a `Read`'s fill is: it holds the handle's lock while its
read waits, its time runs out as a read's does (S9), a read that fails stores nothing, and one that
finds the handle marked by a `Close` when its read returns gives `into` all it read and keeps none of
it, having no `max`, where a `Read`'s fill gives at most `max` of it; a stream's `Fill` whose read
returned with no byte after the mark gets the closed handle's error, as a stream's `Read` does (S5).
*(assumed, §12: `Fill`'s count and its 0 at the end, `into` growing as `Add` grows a list, a pull
of a line starting after the bytes consumed, `Fill` as a call in flight whose fill
holds the lock, runs out of time, fails and finds the mark as a `Read`'s fill does, giving all it read
where a `Read`'s fill gives at most `max`)*

Case: [system/fill-consume.kz](../corpus/system/fill-consume.kz)
```kurz
string Text(Bytes bytes) {
    text = string.FromUtf8(bytes) else {
        InvalidUtf8 => "?"
    }

    return text
}

// a file's bytes looked at and consumed: a `Fill` appends what the buffer holds and consumes none of it, so that a second gives the same
// bytes again; a `Consume` drops bytes from the front, and the `Read` and the `Fill` after it start past them; at the end of the file a
// `Fill` appends nothing and gives 0
void | IoError Look() {
    File.WriteAll("fill-consume.txt", "abcdef".Bytes)
    f = File.Open("fill-consume.txt")
    File.Delete("fill-consume.txt")
    mut seen = Bytes()
    first = f.Fill(mut seen)
    second = f.Fill(mut seen)
    print("{first} {second} {seen.Count}")
    print(Text(seen))
    f.Consume(2)
    mut rest = Bytes()
    read = f.Read(mut rest, 2)
    print("{read} {Text(rest)}")
    rest.Clear()
    filled = f.Fill(mut rest)
    print("{filled} {Text(rest)}")
    f.Consume(filled)
    print(f.Fill(mut rest))
    f.Close()
}

Look() else {
    IoError e => print(e)
}
```

Case: [system/fill-head.kz](../corpus/system/fill-head.kz)
```kurz
string Text(Bytes bytes) {
    text = string.FromUtf8(bytes) else {
        InvalidUtf8 => "?"
    }

    return text
}

// the index after the first blank line, "\r\n\r\n", in `bytes`, or -1 where it has none
int HeadEnd(Bytes bytes) {
    for i in 3..<bytes.Count {
        if bytes[i - 3] == byte(13) && bytes[i - 2] == byte(10) && bytes[i - 1] == byte(13) && bytes[i] == byte(10) {
            return i + 1
        }
    }

    return -1
}

// a request's head read from a stream without taking what follows it: each fill appends what the buffer holds, the bytes before the
// blank line are consumed, and the body after it is left to the reads that follow
void | IoError Serve() {
    listener = TcpListener.Bind("127.0.0.1:0")
    client = TcpStream.Connect("127.0.0.1:{listener.Port}")
    server = listener.Accept()
    client.Write("GET / HTTP/1.1\r\nHost: a\r\n\r\nhello".Bytes)
    client.ShutdownWrite()
    mut head = Bytes()
    mut end = -1
    while end < 0 {
        before = head.Count
        got = server.Fill(mut head)
        if got == 0 {
            print("no head")
            return
        }

        end = HeadEnd(head)
        if end < 0 {
            server.Consume(got)
        } else {
            server.Consume(end - before)
        }
    }

    print("head {end}")
    mut body = Bytes()
    mut more = 1
    while more > 0 {
        more = server.Read(mut body, 100)
    }

    print(Text(body))
    print(server.Fill(mut body))
    server.Close()
    client.Close()
}

Serve() else {
    IoError e => print(e)
}
```

Case: [system/fill-held.kz](../corpus/system/fill-held.kz)
```kurz
// the read system calls of the process so far, the line `syscr` of the system's `/proc/self/io`, and -1 where it has none
long | IoError Reads() {
    bytes = File.ReadAll("/proc/self/io")
    text = string.FromUtf8(bytes) else {
        InvalidUtf8 => ""
    }

    for line in text.Split('\n') {
        if line.StartsWith("syscr:") {
            return long.Parse(line.Replace("syscr:", "")) else {
                ParseError => -1
            }
        }
    }

    return -1
}

// 1000 fills of a buffer that holds a file's 6 bytes make no read of the system, fewer than 100 reads between the counts, which read
// `/proc/self/io` themselves; once they are consumed, each of 1000 fills at the end of the file reads, 1000 reads or more
void | IoError Show() {
    File.WriteAll("fill-held.txt", "abcdef".Bytes)
    f = File.Open("fill-held.txt")
    File.Delete("fill-held.txt")
    mut seen = Bytes()
    f.Fill(mut seen)
    before = Reads()
    for i in 0..<1000 {
        seen.Clear()
        f.Fill(mut seen)
    }

    after = Reads()
    print("{seen.Count} {before > 0 && after - before < 100}")
    f.Consume(6)
    start = Reads()
    mut given = 0
    for i in 0..<1000 {
        given = given + f.Fill(mut seen)
    }

    end = Reads()
    print("{given} {start > 0 && end - start >= 1000}")
    f.Close()
}

Show() else {
    IoError e => print(e)
}
```

Case: [system/fill-timeout-windows.kz](../corpus/system/fill-timeout-windows.kz)
```kurz
// `fill-timeout.kz` on Windows: the fill whose time runs out is `TimedOut` with `WSAETIMEDOUT`, 10060 (section 12, issue 775, comment 7659105967, Q2 at its default)
// a fill that waits on a stream with nothing sent runs out of time as a read does, stores nothing, and lets the fill after it in
void | IoError Show() {
    listener = TcpListener.Bind("127.0.0.1:0")
    client = TcpStream.Connect("127.0.0.1:{listener.Port}")
    server = listener.Accept()
    server.SetReadTimeout(50ms)
    mut got = Bytes()
    match server.Fill(mut got) {
        int n => print(n)
        IoError e => print("{e.Kind} {e.Code}")
    }

    client.Write("x".Bytes)
    n = server.Fill(mut got)
    print("{n} {got[0]}")
}

Show() else {
    IoError e => print(e)
}
```

Case: [system/fill-timeout.kz](../corpus/system/fill-timeout.kz)
```kurz
// a fill that waits on a stream with nothing sent runs out of time as a read does, stores nothing, and lets the next fill in
void | IoError Show() {
    listener = TcpListener.Bind("127.0.0.1:0")
    client = TcpStream.Connect("127.0.0.1:{listener.Port}")
    server = listener.Accept()
    server.SetReadTimeout(50ms)
    mut got = Bytes()
    match server.Fill(mut got) {
        int n => print(n)
        IoError e => print("{e.Kind} {e.Code}")
    }

    client.Write("x".Bytes)
    n = server.Fill(mut got)
    print("{n} {got[0]}")
}

Show() else {
    IoError e => print(e)
}
```

Case: [system/consume-past.kz](../corpus/system/consume-past.kz)
```kurz
// the buffer holds the file's 3 bytes: consuming all of them passes, and one more is past what it holds
void | IoError Past() {
    File.WriteAll("consume-past.txt", "abc".Bytes)
    f = File.Open("consume-past.txt")
    File.Delete("consume-past.txt")
    mut seen = Bytes()
    f.Fill(mut seen)
    f.Consume(3)
    f.Consume(1)
}

Past() else {
    IoError e => print(e)
}
```

Case: [system/consume-negative.kz](../corpus/system/consume-negative.kz)
```kurz
void | IoError Negative() {
    File.WriteAll("consume-negative.txt", "abc".Bytes)
    f = File.Open("consume-negative.txt")
    File.Delete("consume-negative.txt")
    int n = -1
    f.Consume(n)
}

Negative() else {
    IoError e => print(e)
}
```

Case: [system/consume-closed.kz](../corpus/system/consume-closed.kz)
```kurz
// a `Close` through one holder while the buffer holds the file's 3 bytes: through the other holder, a `Consume` of 5, past the bytes
// held, gets the closed handle's error, which the call finds as it enters, before it reads what the buffer holds
void | IoError Closed() {
    File.WriteAll("consume-closed.txt", "abc".Bytes)
    f = File.Open("consume-closed.txt")
    File.Delete("consume-closed.txt")
    g = f
    mut seen = Bytes()
    f.Fill(mut seen)
    f.Close()
    g.Consume(5) else {
        IoError e => print(e)
    }

    print(seen.Count)
}

Closed() else {
    IoError e => print(e)
}
```

Case: [system/consume-closed-negative.kz](../corpus/system/consume-closed-negative.kz)
```kurz
// a `Close` through one holder while the buffer holds the file's 3 bytes: through the other holder, a `Consume` of 0 gets the closed
// handle's error, as it enters the call, and a `Consume` of -1 raises `index-out-of-range` before the call enters, closed handle or not
void | IoError Closed() {
    File.WriteAll("consume-closed-negative.txt", "abc".Bytes)
    f = File.Open("consume-closed-negative.txt")
    File.Delete("consume-closed-negative.txt")
    g = f
    mut seen = Bytes()
    f.Fill(mut seen)
    f.Close()
    g.Consume(0) else {
        IoError e => print(e)
    }

    g.Consume(-1) else {
        IoError e => print(e)
    }
}

Closed() else {
    IoError e => print(e)
}
```

Case: [system/read-buffer-close-stream.kz](../corpus/system/read-buffer-close-stream.kz)
```kurz
// a stream's close drops the bytes its buffer holds, and the peer reads the end of the stream, where bytes left in the system's queue
// would have reset it: the server reads one byte, then fills and consumes until all 10 of the client's bytes were read from the system,
// whatever each read of the system gave, so that the queue is empty and the buffer holds the last of them when the server closes
void | IoError Show() {
    listener = TcpListener.Bind("127.0.0.1:0")
    client = TcpStream.Connect("127.0.0.1:{listener.Port}")
    server = listener.Accept()
    client.Write("abcdefghij".Bytes)
    mut got = Bytes()
    mut taken = server.Read(mut got, 1)
    mut look = Bytes()
    mut held = server.Fill(mut look)
    while taken + held < 10 {
        server.Consume(held)
        taken = taken + held
        look.Clear()
        held = server.Fill(mut look)
    }

    print(taken + held)
    server.Close()
    mut last = Bytes()
    print(client.Read(mut last, 16))
}

Show() else {
    IoError e => print(e)
}
```

Case: [system/fill-closed.kz](../corpus/system/fill-closed.kz)
```kurz
// a `Close` through one holder while the buffer holds the file's bytes: a `Fill` and a `Consume` through the other holder find the mark
// before they reach the buffer, and get the closed handle's error
void | IoError Closed() {
    File.WriteAll("fill-closed.txt", "abc".Bytes)
    f = File.Open("fill-closed.txt")
    File.Delete("fill-closed.txt")
    g = f
    mut seen = Bytes()
    f.Fill(mut seen)
    f.Close()
    match g.Fill(mut seen) {
        int n => print(n)
        IoError e => print(e)
    }

    g.Consume(0) else {
        IoError e => print(e)
    }
}

Closed() else {
    IoError e => print(e)
}
```

### S27 (decided, §12) Moving the position

`f.Seek(offset)` moves the position of a `File` or a `TcpStream` to `offset` bytes from the start of
the file and gives `void | IoError`, as Rust's `Seek::seek(SeekFrom::Start(n))` through a
`BufReader` and C#'s `FileStream.Position = n`. The bytes the read buffer holds (S3, S24) are
dropped, as `BufReader::seek` discards its buffer, so that the next `Read`, `Fill` or pull of a line
reads at the new position. A handle the system cannot seek, a socket or a pipe, gives the `IoError`
of the kind `NotSeekable` (S1) (§12, the owner, 2026-11-08, #110, comment 6721051459, G5 (a) of
comment 6717319917, against a part of a file as a response and against a read at an offset that
moves no position; the cost is the system call and this rule, and a position every holder of the
handle shares, as it shares the buffer, S5). Any other failure of the system's seek, `EINVAL` past
the file system's largest offset among them, gives its `IoError` by S1, which decides it for every call on a file or a socket. *(assumed, §12, the defaults of the product pass of G5
(#110, comment 6728933408): `offset` a `long`, as `File.Size` gives one (S7) and C#'s `Position` is
one; an offset past the
end allowed, a read there giving no bytes and a write there extending the file with bytes of 0 before
it, as C# and Rust allow it; a file `File.Create` made seeking too, since a write goes to the system
with no buffer of its own (S4); the seek a call in flight on the handle (S5) that takes the buffer's
lock, so that a fill through another holder puts no bytes of the old position after it; a failed
seek keeping the buffer, as `BufReader::seek` keeps it where the inner seek fails; and in a build for
Windows on a stream `ERROR_SEEK_ON_DEVICE`, 132, of the kind `NotSeekable`, with no call of the system, as
Linux's `ESPIPE` is, S11)* An `offset` below 0 stops the program with
`index-out-of-range` before the call enters the handle, as a `Read`'s `max` below 0 does (§12, the
owner, 2026-11-09, #110, comment 6735258248, G5 Q3, "index-out-of-range", against the system's
`EINVAL` as an `IoError` of the kind `InvalidInput`).

No case: the largest offset the system seeks to depends on the file system a case runs on.

Case: [system/seek-read.kz](../corpus/system/seek-read.kz)
```kurz
string Text(Bytes bytes) {
    text = string.FromUtf8(bytes) else {
        InvalidUtf8 => "?"
    }

    return text
}

// a read of three bytes leaves the rest of the file in the handle's buffer: a seek drops it, so that the read after it starts at the
// offset, before those bytes or past them, and a read past the end of the file gives no bytes
void | IoError Run() {
    File.WriteAll("seek-read.txt", "0123456789".Bytes)
    f = File.Open("seek-read.txt")
    File.Delete("seek-read.txt")
    mut first = Bytes()
    f.Read(mut first, 3)
    print(Text(first))
    f.Seek(1)
    mut back = Bytes()
    f.Read(mut back, 3)
    print(Text(back))
    long tail = 10 - 3
    f.Seek(tail)
    mut ahead = Bytes()
    f.Read(mut ahead, 3)
    print(Text(ahead))
    f.Seek(100)
    mut past = Bytes()
    n = f.Read(mut past, 3)
    print(n)
    f.Seek(0)
    mut whole = Bytes()
    f.Read(mut whole, 100)
    print(Text(whole))
}

Run() else {
    IoError e => print(e)
}
```

Case: [system/seek-fill.kz](../corpus/system/seek-fill.kz)
```kurz
string Text(Bytes bytes) {
    text = string.FromUtf8(bytes) else {
        InvalidUtf8 => "?"
    }

    return text
}

// a fill after a seek holds the bytes at the offset, not the ones the buffer held, and a seek after a consume starts at its offset,
// not where the consume left the buffer
void | IoError Run() {
    File.WriteAll("seek-fill.txt", "abcdef".Bytes)
    f = File.Open("seek-fill.txt")
    File.Delete("seek-fill.txt")
    mut all = Bytes()
    f.Fill(mut all)
    print(Text(all))
    f.Seek(3)
    mut rest = Bytes()
    f.Fill(mut rest)
    print(Text(rest))
    f.Consume(1)
    f.Seek(5)
    mut last = Bytes()
    f.Fill(mut last)
    print(Text(last))
}

Run() else {
    IoError e => print(e)
}
```

Case: [system/seek-write.kz](../corpus/system/seek-write.kz)
```kurz
string Text(Bytes bytes) {
    text = string.FromUtf8(bytes) else {
        InvalidUtf8 => "?"
    }

    return text
}

// a file the program creates seeks too: a write after a seek lands at the offset, one past the end extends the file with bytes of 0
// before it
void | IoError Run() {
    f = File.Create("seek-write.txt")
    f.Write("abcdef".Bytes)
    f.Seek(2)
    f.Write("XY".Bytes)
    f.Seek(8)
    f.Write("Z".Bytes)
    f.Close()

    bytes = File.ReadAll("seek-write.txt")
    File.Delete("seek-write.txt")
    mut head = Bytes()
    for i in 0..<6 {
        head.Add(bytes[i])
    }

    print(Text(head))
    print(bytes.Count)
    print(bytes[6])
    print(bytes[8])
}

Run() else {
    IoError e => print(e)
}
```

Case: [system/seek-stream-windows.kz](../corpus/system/seek-stream-windows.kz)
```kurz
// `seek-stream.kz` on Windows: the seek of a stream is `NotSeekable` with `ERROR_SEEK_ON_DEVICE`, 132, which the runtime of Windows gives (`Seek`)
string Text(Bytes bytes) {
    text = string.FromUtf8(bytes) else {
        InvalidUtf8 => "?"
    }

    return text
}

// a stream cannot seek: Windows's `ERROR_SEEK_ON_DEVICE`, which the runtime gives with no call of the system, is `NotSeekable`, and
// the failed seek keeps the bytes the buffer holds for the read after it
void | IoError Run() {
    listener = TcpListener.Bind("127.0.0.1:0")
    client = TcpStream.Connect("127.0.0.1:{listener.Port}")
    server = listener.Accept()
    client.Write("hello".Bytes)
    client.ShutdownWrite()
    mut seen = Bytes()
    server.Fill(mut seen)
    server.Seek(0) else {
        IoError e => {
            print(e.Kind)
            print(e.Code)
        }
    }

    mut read = Bytes()
    server.Read(mut read, 100)
    print(Text(read))
}

Run() else {
    IoError e => print(e)
}
```

Case: [system/seek-stream.kz](../corpus/system/seek-stream.kz)
```kurz
string Text(Bytes bytes) {
    text = string.FromUtf8(bytes) else {
        InvalidUtf8 => "?"
    }

    return text
}

// a stream cannot seek: the system's `ESPIPE` is `NotSeekable`, and the failed seek keeps the bytes the buffer holds for the read
// after it
void | IoError Run() {
    listener = TcpListener.Bind("127.0.0.1:0")
    client = TcpStream.Connect("127.0.0.1:{listener.Port}")
    server = listener.Accept()
    client.Write("hello".Bytes)
    client.ShutdownWrite()
    mut seen = Bytes()
    server.Fill(mut seen)
    server.Seek(0) else {
        IoError e => {
            print(e.Kind)
            print(e.Code)
        }
    }

    mut read = Bytes()
    server.Read(mut read, 100)
    print(Text(read))
}

Run() else {
    IoError e => print(e)
}
```

Case: [system/seek-negative.kz](../corpus/system/seek-negative.kz)
```kurz
void | IoError Negative() {
    File.WriteAll("seek-negative.txt", "abc".Bytes)
    f = File.Open("seek-negative.txt")
    File.Delete("seek-negative.txt")
    long offset = -1
    f.Seek(offset)
}

Negative() else {
    IoError e => print(e)
}
```

### S4 (assumed, §12) Writing writes every byte

`f.Write(bytes)` writes every byte of `bytes`, a `Bytes`, and returns `void | IoError`: where the
system takes a part, or a signal interrupts the call (`EINTR`), it is called again with the rest, as
`print` writes (record, section 6). A write of which the system takes no byte is `WriteZero` (S1).

Case: [system/write-read.kz](../corpus/system/write-read.kz)

### S5 (decided, §12) A file closes at its last count

A `File` is a handle: a copy is a second holder of the one file, as a list's copy holds its block
(section 3 of the record), and the file closes when the last value that holds it lets go of it,
ignoring an error of that close. A file, or a listener or a stream (S9), that no value lets go of, held
by the code a crash ends or in a field of an actor that crashes or ends, closes so where the heap that
holds it is freed or emptied, before the crash or the end reaches the code that waits on it (§12, the
owner, 2026-12-13, issue 39, comment 7678817479, "Close first, as Rust"), each heap holding the list
of its handles, the descriptor a `File.ReadAll` or a `File.WriteAll` opened among them for the length
of its call (S6), and leaving as it is a handle whose descriptor a `Close` with no call in flight
released, and a read or a write that the pool of threads for blocking calls still makes on it when its
actor falls holds that close to the end of the call, in a build for Linux and in one for Windows, as a
`Close` waits for a cut call (S10) *(assumed, §12: that the fall puts such a call among the cut
calls)* (§12, the owner, 2026-12-13, issue 39, comment 7675992810, "Close waits, as Rust", and issue
799, comment 7671177412, "List per heap"; the cost is two links in each handle, 80 bytes where it was
64, a block of the allocator's class of 128 bytes, 64 bytes more for each handle, which the owner
kept, issue 799, comment 7675244745, "Keep 80 → 128 class (Recommended)", and a table of 128 bytes in
a heap that holds a handle and had none). `f.Close()` closes it before that and returns `void | IoError`; a
`Close` through one holder ends the handle for every holder at once: it marks the handle closed, its
mark, so that every later call through any holder, `Close` among them, returns the error the system
gives a descriptor that is not open, `Other` with the number 9, in a build for Windows the code of a handle
that is not open, `ERROR_INVALID_HANDLE`, 6 (§12, the owner, 2026-12-12, issue 775, comment
7649853468, Q5, "Same kinds, Windows code"), with the path the file was opened
with (§12, the owner, 2026-11-02, issue 110, comment 6573974441, and the error the answer of comment
6574625739 names, "the one error every call on a closed handle gets"), and the descriptor itself is
released only when the last call in flight on the handle returns, as Rust's `Arc<File>` closes the
file with its last clone, so that no call reaches a number the system has given another file since: a
call already in flight when the `Close` runs keeps the descriptor and completes, and the `Close`
succeeds at once, an error of the close the last call makes dropped, as the close at the last count
drops it (§12, the owner, 2026-11-02, against a lock around each call, against keeping the hazard and
against a new error for a deferred close; the cost is a count kept around each call on a handle, two
atomic operations, and a `Close` that shuts a socket down holds a count of its own across the
shutdown, so that the release comes after it (S9; the owner, 2026-11-02, on a review's finding)). A
call in flight is a `Read`, a `Write`, a stream's `ShutdownWrite`, a listener's `Accept`, a setter of
a bound (S9), a `Fill` or a `Consume` (S24) or a pull of a loop over the lines (S16), each from after
its arguments have run to its return (§12, the owner, 2026-11-02, issue 110, comment 6588037045;
`ShutdownWrite`'s, issue 39, comment 6583351876; `Consume`'s, issue 110, comment 6615355264; `Fill`'s
assumed, S24); a loop over the lines is in flight while it pulls a line, and not while its block runs,
so that a `Close` in its block ends the handle and the next pull gets the error above, as a borrow
of `&mut self` in Rust lasts one call, `read_line`'s, while Rust's loop over `lines()` holds its
reader for the whole loop and refuses a close in its block when it compiles (the same comment,
against a count held for the loop's whole
block, at the cost of a `Close` in that block whose release would wait for its own loop). The bytes
the file's buffer holds that no read took (S3) are dropped at the close, as dropping Rust's
`BufReader` gives them up (§12, the owner, 2026-11-02): a read that fills the buffer is a call in
flight, and one that finds the mark when its read returns gives what it took, at most `max` of what
that read gave, as S3's fill takes it, and keeps none of the rest in the buffer, a stream's fill whose
read returned with no byte after the mark getting the closed handle's error, as every read the
`Close`'s shutdown wakes gets it (S9), while every later call through any holder finds the mark before
it reaches the buffer (§12, the owner, 2026-11-03). A `File` has no text: `print(f)` is `no-text`. *(assumed, §12: the close at the
last count that ignores its error, no text, and the bound between the two halves of the answer of
2026-11-03: a stream's fill whose read returned with no byte after the mark gets the closed handle's
error, not a 0, and one whose read gave bytes gives what it took)*

No case: a case runs one thread, and a call in flight beside a `Close` needs two.

Case: [system/read-buffer-close.kz](../corpus/system/read-buffer-close.kz)

Case: [system/close-twice.kz](../corpus/system/close-twice.kz)
```kurz
void | IoError Twice() {
    f = File.Create("twice.txt")
    File.Delete("twice.txt")
    f.Close()
    f.Close() else {
        IoError e => {
            print(e)
            print(e.Code)
        }
    }
}

Twice() else {
    IoError e => print(e)
}
```

Case: [system/close-twice-windows.kz](../corpus/system/close-twice-windows.kz)
```kurz
void | IoError Twice() {
    f = File.Create("twice-windows.txt")
    File.Delete("twice-windows.txt")
    f.Close()
    f.Close() else {
        IoError e => {
            print(e)
            print(e.Code)
        }
    }
}

Twice() else {
    IoError e => print(e)
}
```

Case: [system/crash-closes-file.kz](../corpus/system/crash-closes-file.kz)
```kurz
// Issue 799's program: a `File` that the code of an `attempt` holds when it crashes, which no value lets go of, closes where the
// heap of that code is freed, as a file whose last value lets go of it closes, so that the count of the descriptors of the process
// in `/proc/self/fd` right after each run is the count before it. The first two measured runs are the controls, a file whose
// code ends with no crash and a crash with no file, and the warm-up runs each shape once first, so that what the runtime opens at
// its first use stands on both sides of each count. An `attempt` alone starts no worker thread (U35), so no poller comes between
// the counts, which count every descriptor.
void Fail(bool fail) {
    xs = List<int>()
    if fail {
        print(xs[1])
    }
}

void | IoError Hold(bool open, bool fail) {
    if open {
        f = File.Create("held.txt")
        f.Write(Bytes())
        Fail(fail)
    } else {
        Fail(fail)
    }
}

int Run(bool open, bool fail) {
    v = attempt {
        Hold(open, fail) else {
            IoError e => print(e)
        }

        return 0
    } else {
        Crashed c => -1
    }

    return v
}

void | IoError Measure(bool open, bool fail) {
    before = Directory.List("/proc/self/fd").Count
    v = Run(open, fail)
    after = Directory.List("/proc/self/fd").Count
    print("file {open}, crash {fail}: {v}, {after - before} descriptor more")
}

void | IoError Main() {
    warm = Run(true, false) + Run(false, true) + Run(true, true)
    print("warm-up {warm}")
    Measure(true, false)
    Measure(false, true)
    Measure(true, true)
    File.Delete("held.txt")
}

Main() else {
    IoError e => print(e)
}
```

Case: [system/crash-closes-socket.kz](../corpus/system/crash-closes-socket.kz)
```kurz
// The shape of `system/crash-closes-file.kz` with a listener and the two streams of one connection, three handles of one heap: the
// crash of the code of an `attempt` that holds them closes each where the heap of that code is freed, as their last values close
// them, so that the count of the descriptors of the process in `/proc/self/fd` right after each run is the count before it. An
// `attempt` alone starts no worker thread (U35), so no poller comes between the counts, which count every descriptor.
void Fail(bool fail) {
    xs = List<int>()
    if fail {
        print(xs[1])
    }
}

void | IoError Hold(bool open, bool fail) {
    if open {
        listener = TcpListener.Bind("127.0.0.1:0")
        client = TcpStream.Connect("127.0.0.1:{listener.Port}")
        server = listener.Accept()
        client.Write("a".Bytes)
        mut buffer = Bytes()
        server.Read(mut buffer, 1)
        Fail(fail)
    } else {
        Fail(fail)
    }
}

int Run(bool open, bool fail) {
    v = attempt {
        Hold(open, fail) else {
            IoError e => print(e)
        }

        return 0
    } else {
        Crashed c => -1
    }

    return v
}

void | IoError Measure(bool open, bool fail) {
    before = Directory.List("/proc/self/fd").Count
    v = Run(open, fail)
    after = Directory.List("/proc/self/fd").Count
    print("sockets {open}, crash {fail}: {v}, {after - before} descriptors more")
}

void | IoError Main() {
    warm = Run(true, false) + Run(false, true) + Run(true, true)
    print("warm-up {warm}")
    Measure(true, false)
    Measure(false, true)
    Measure(true, true)
}

Main() else {
    IoError e => print(e)
}
```

Case: [system/field-file-crash-end.kz](../corpus/system/field-file-crash-end.kz)
```kurz
// A `File` in a field of an actor closes where the actor's heap goes, which no value lets go of: at a crash of `Keeper`, whose
// heap the restart empties (U21), the first in the heap the actor was made in and the second in the heap its restart made, and at
// the end of the `Keeper` that `Parent` spawned, which the crash of `Parent` ends with its other children (U13), so that the count
// of the descriptors of the process in `/proc/self/fd` after each is the count before it, taken right after the call the restart
// answers, which on one thread comes after the heap is emptied and the idle child ended (U21, U13). A file a `Close` closed stays closed at
// the crash: the descriptor the top-level code opens after that `Close`, which takes its number, still writes. A first round opens
// what the runtime opens at its first use.
actor Keeper {
    mut File? held = null

    pub int Open(string path) {
        f = File.Create(path) else {
            IoError e => return -1
        }

        held = f
        return 1
    }

    pub int Shut(string path) {
        f = File.Create(path) else {
            IoError e => return -1
        }

        held = f
        f.Close() else {
            IoError e => return -2
        }

        return 1
    }

    pub int Ping() => 2

    pub void Boom() {
        throw "boom"
    }
}

actor Parent {
    mut Keeper? kid = null

    pub int Make(string path) {
        k = spawn Keeper()
        kid = k
        return k.Open(path)
    }

    pub int Ping() => 3

    pub void Boom() {
        throw "parent"
    }
}

int Count() {
    names = Directory.List("/proc/self/fd") else {
        IoError e => return -1
    }

    return names.Count
}

void Crash(Keeper k) {
    send k.Boom()
    print(k.Ping())
}

void | IoError Main() {
    warm = spawn Keeper()
    print(warm.Open("field-warm.txt"))
    Crash(warm)
    k = spawn Keeper()
    before = Count()
    print(k.Open("field-crash.txt"))
    Crash(k)
    print("crash {Count() - before} descriptor more")
    again = Count()
    print(k.Open("field-crash.txt"))
    Crash(k)
    print("crash again {Count() - again} descriptor more")
    print(k.Shut("field-shut.txt"))
    other = File.Create("field-other.txt")
    Crash(k)
    other.Write("o".Bytes)
    other.Close()
    written = File.ReadAll("field-other.txt")
    print("other {written.Count}")
    middle = Count()
    p = spawn Parent()
    print(p.Make("field-end.txt"))
    send p.Boom()
    print(p.Ping())
    print("end {Count() - middle} descriptor more")
    for name in ["warm", "crash", "shut", "other", "end"] {
        File.Delete("field-{name}.txt")
    }
}

Main() else {
    IoError e => print(e)
}
```

Case: [system/parallel-file-crash.kz](../corpus/system/parallel-file-crash.kz)
```kurz
// Two files, each opened by a statement of a `parallel` block, whose heap the heap of the code around the block takes over at
// the block's end with the files it holds (Z2), close where the crash of that code, the code of an `attempt`, frees its heap, as
// their last values close them, so that the count of the descriptors of the process in `/proc/self/fd` right after the run
// is the count before it; a first run with no crash and one with a crash open what the runtime opens at its first use. Each
// worker thread opens its poller, an `epoll`, at its own start, which can come after any count (issue 813): each count leaves
// out every descriptor whose fdinfo gives the flags `02000002`, read and write and close-on-exec with no `O_NONBLOCK`, as
// `epoll_create1` with `EPOLL_CLOEXEC` makes every poller of the runtime from its creation, and as no other descriptor of the
// runtime or of this case is made, the runtime's `eventfd`s being non-blocking (`02004002`); the files of a run, `02100001` on
// x86-64 and `02400001` on AArch64, are counted. A count before the run under the three standard streams, which an fdinfo that
// cannot be read gives, prints a line before the case's own line.
void Fail(bool fail) {
    xs = List<int>()
    if fail {
        print(xs[1])
    }
}

void | IoError Inner(bool fail) {
    parallel {
        f = File.Create("parallel-file-crash-a.txt")
        g = File.Create("parallel-file-crash-b.txt")
    }

    f.Write(Bytes())
    g.Write(Bytes())
    Fail(fail)
}

int Run(bool fail) {
    v = attempt {
        Inner(fail) else {
            IoError e => print(e)
        }

        return 0
    } else {
        Crashed c => -1
    }

    return v
}

// whether the descriptor `name` counts: an fdinfo that can be read and gives no flags `02000002`; the listing's own number, closed by
// then, is the lowest free one, which the read of its fdinfo takes while the system looks its path up, so that the read finds no
// such file and the number is left out of every count alike
bool Counted(string name) {
    info = File.ReadAll("/proc/self/fdinfo/{name}") else {
        IoError => return false
    }

    text = string.FromUtf8(info) else {
        InvalidUtf8 => ""
    }

    return !text.Contains("flags:\t02000002\n")
}

// the descriptors of the process but each one whose fdinfo gives the flags `02000002`
int | IoError Count() {
    mut count = 0
    for name in Directory.List("/proc/self/fd") {
        if Counted(name) {
            count = count + 1
        }
    }

    return count
}

void | IoError Main() {
    warm = Run(false) + Run(true)
    before = Count()
    if before < 3 {
        print("counted {before} descriptors, fewer than the standard streams")
    }

    v = Run(true)
    after = Count()
    print("{warm} {v}, {after - before} descriptor more")
    File.Delete("parallel-file-crash-a.txt")
    File.Delete("parallel-file-crash-b.txt")
}

Main() else {
    IoError e => print(e)
}
```

Case: [system/park-file-fell.kz](../corpus/system/park-file-fell.kz)
```kurz
// `Napper` crashes while its read of a FIFO runs on the pool of threads for blocking calls (S10), as in
// `system/park-file-crash.kz`: the free of its heap closes the file its frame held (S5), and the close waits for the end of the
// read, which the fall puts among the cut calls, so that the descriptor stays open, beside the top-level code's end of the FIFO,
// while the read runs, and is closed once the top-level code's write ends it. `Reader`'s read first makes the pool, whose
// descriptor stands on both sides of each count. The count after the read's end is taken again every 10 milliseconds, for at
// most 5 seconds, while it differs from the count before, since the pool's thread closes the descriptor at the read's end.
string Text(Bytes bytes) {
    text = string.FromUtf8(bytes) else {
        InvalidUtf8 => "?"
    }

    return text
}

actor Helper {
    pub void Poke(Napper n) {
        print(n.Boom())
    }
}

actor Napper {
    pub int Outer(Helper helper) {
        f = File.Open("park-file-fell") else {
            IoError e => return -1
        }

        send helper.Poke(this)
        mut buffer = Bytes()
        n = f.Read(mut buffer, 1) else {
            IoError e => return -2
        }

        return n
    }

    pub int Boom() {
        throw "boom"
    }
}

actor Caller(Napper N, Helper H) {
    pub void Go() {
        print(N.Outer(H))
    }

    pub string Done() => "done"
}

actor Reader {
    pub string Read() {
        f = File.Open("park-file-fell.txt") else {
            IoError e => return "open {e.Kind}"
        }

        mut buffer = Bytes()
        n = f.Read(mut buffer, 1) else {
            IoError e => return "read {e.Kind}"
        }

        return "read {n} {Text(buffer)}"
    }
}

int Count() {
    names = Directory.List("/proc/self/fd") else {
        IoError e => return -1
    }

    return names.Count
}

int Settled(int before) {
    mut more = Count() - before
    mut tries = 0
    while more != 0 && tries < 500 {
        Environment.Sleep(10ms)
        more = Count() - before
        tries = tries + 1
    }

    return more
}

void | IoError | ExitError Main() {
    k = File.Create("park-file-fell.txt")
    k.Write("k".Bytes)
    k.Close()
    Command.New("mkfifo").Arg("park-file-fell").Status()
    reader = spawn Reader()
    print(reader.Read())
    poker = spawn Helper() on crash stop
    napper = spawn Napper()
    c = spawn Caller(napper, poker) on crash (e) {
        match e.Reason {
            RuntimeError r => print(r.Kind)
        }

        restart
    }

    before = Count()
    send c.Go()
    w = File.Create("park-file-fell")
    print(c.Done())
    print("read running: {Count() - before} descriptors more")
    w.Write("x".Bytes)
    w.Close()
    print("read ended: {Settled(before)} descriptors more")
    File.Delete("park-file-fell")
    File.Delete("park-file-fell.txt")
}

Main() else {
    IoError e => print(e)
    ExitError e => print(e)
}
```

Case: [system/print-file.kz](../corpus/system/print-file.kz)
```kurz
void | IoError Show() {
    f = File.Create("shown.txt")
    File.Delete("shown.txt")
    print(f)
}

Show() else {
    IoError e => print(e)
}
```

Case: [system/setter-after-close-windows.kz](../corpus/system/setter-after-close-windows.kz)
```kurz
// `setter-after-close.kz` on Windows: the error of a handle that is not open is `Other` with `ERROR_INVALID_HANDLE`, 6 (S5; section 12, issue 775, comment 7649853468, Q5)
// a stream's setter and a listener's on a handle closed before get the system's error of a descriptor that is not open, as every
// call after `Close` does
void | IoError Closed() {
    listener = TcpListener.Bind("127.0.0.1:0")
    client = TcpStream.Connect("127.0.0.1:{listener.Port}")
    client.Close()
    client.SetReadTimeout(1s) else {
        IoError e => print("{e.Kind} {e.Code}")
    }

    listener.Close()
    listener.SetAcceptTimeout(1s) else {
        IoError e => print("{e.Kind} {e.Code}")
    }
}

Closed() else {
    IoError e => print(e)
}
```

Case: [system/setter-after-close.kz](../corpus/system/setter-after-close.kz)
```kurz
// a stream's setter and a listener's on a handle closed before get the system's error of a descriptor that is not open, as every
// call after `Close` does
void | IoError Closed() {
    listener = TcpListener.Bind("127.0.0.1:0")
    client = TcpStream.Connect("127.0.0.1:{listener.Port}")
    client.Close()
    client.SetReadTimeout(1s) else {
        IoError e => print("{e.Kind} {e.Code}")
    }

    listener.Close()
    listener.SetAcceptTimeout(1s) else {
        IoError e => print("{e.Kind} {e.Code}")
    }
}

Closed() else {
    IoError e => print(e)
}
```

Case: [system/fill-closed.kz](../corpus/system/fill-closed.kz)

Case: [system/consume-closed.kz](../corpus/system/consume-closed.kz)

Case: [system/consume-closed-negative.kz](../corpus/system/consume-closed-negative.kz)

Case: [system/read-buffer-zero-closed.kz](../corpus/system/read-buffer-zero-closed.kz)

Case: [system/seek-closed.kz](../corpus/system/seek-closed.kz)
```kurz
// a seek after a `Close` gives the closed handle's error
void | IoError Closed() {
    f = File.Create("seek-closed.txt")
    File.Delete("seek-closed.txt")
    f.Close()
    f.Seek(0) else {
        IoError e => print(e)
    }
}

Closed() else {
    IoError e => print(e)
}
```

Case: [system/park-file-close.kz](../corpus/system/park-file-close.kz)
```kurz
// `Shut`, a call of the chain, is let in while `Run`'s read of a FIFO runs on the pool of threads for blocking calls (S10), and its
// `Close` through the copy `held` ends the handle at once while the read in flight keeps the descriptor (S5): that read gets the
// byte the top-level code writes once `Shut` returned, and the next read through `f` gets the error of a closed handle, `Other`
// with the number 9. The top-level code calls `Result` until `Poke` ran, so that it writes the byte after the `Close`. S5 alone is
// the subject, the descriptor a call in flight keeps past a `Close`; S10 and U17 it passes through
string Text(Bytes bytes) {
    text = string.FromUtf8(bytes) else {
        InvalidUtf8 => "?"
    }

    return text
}

actor Helper {
    mut string result = "none"

    pub void Poke(Holder h) {
        result = "shut {h.Shut()}"
    }

    pub string Result() => result
}

actor Holder {
    mut File? held = null
    mut string first = ""
    mut string second = ""

    pub void Run(Helper helper) {
        f = File.Open("park-file-close") else {
            IoError e => {
                first = "open {e.Kind}"
                return
            }
        }

        held = f
        send helper.Poke(this)
        mut buffer = Bytes()
        match f.Read(mut buffer, 1) {
            int n => first = "read {Text(buffer)}"
            IoError e => first = "{e.Kind} {e.Code}"
        }

        match f.Read(mut buffer, 1) {
            int n => second = "read {n}"
            IoError e => second = "{e.Kind} {e.Code}"
        }
    }

    pub int Shut() {
        s = held
        if s == null {
            return 0
        }

        s.Close() else {
            IoError e => return -e.Code
        }

        return 1
    }

    pub string First() => first

    pub string Second() => second
}

void | IoError | ExitError Main() {
    if File.Exists("park-file-close") {
        File.Delete("park-file-close")
    }

    Command.New("mkfifo").Arg("park-file-close").Status()
    helper = spawn Helper()
    h = spawn Holder()
    send h.Run(helper)
    w = File.Create("park-file-close")
    mut result = helper.Result()
    while result == "none" {
        result = helper.Result()
    }

    print(result)
    w.Write("x".Bytes)
    w.Close()
    print(h.First())
    print(h.Second())
    print("done")
    File.Delete("park-file-close")
}

Main() else {
    IoError e => print(e)
    ExitError e => print(e)
}
```

### S6 (decided, §12) A whole file

`File.ReadAll(path)` reads the whole file at `path` into a `Bytes`, `Bytes | IoError`, and
`File.WriteAll(path, bytes)` creates or empties the file at `path` and writes `bytes` into it,
`void | IoError`. A file of more bytes than a list holds raises `allocation-failed` (M9). Each closes
the file it opened before it returns, the error of that close ignored, so that a `File.WriteAll` whose
close alone fails gives `void`, as Rust's `fs::read` and `fs::write` drop their `File` *(assumed, §12:
the reading of "as Rust's `fs::read` and `fs::write`", the owner, 2026-10-29, "Rust's types, Kurz
casing", a default of the reading of the round of pull request 860, issue 39, comment 7783930482)*.
The cost: on a file system that reports a write's error at its close alone, a network file system or a full disk quota
among them, a `File.WriteAll` gives `void` while its bytes did not reach the file; a caller that needs the result of
the close opens the file, writes it and closes it itself, with `Close()`, which gives `void | IoError` (S5).
The descriptor of either call stands on the list of the handles of the heap of the
code that makes the call while the call runs, so that where that code falls while its read or its write
waits on the pool of threads for blocking calls, the fall closes it as it closes a `File` of that heap,
at the end of the read or the write the pool still makes (S5, S10) *(assumed, §12: issue 808, the close
of a call that fell, as Rust's unwinding drops the `File` of `fs::read`)*.

Case: [system/whole-file.kz](../corpus/system/whole-file.kz)
```kurz
void | IoError Whole() {
    File.WriteAll("whole.txt", "abc".Bytes)
    bytes = File.ReadAll("whole.txt")
    print(bytes.Count)
    print(string.FromUtf8(bytes) else {
        InvalidUtf8 => "not UTF-8"
    })
    File.Delete("whole.txt")
}

Whole() else {
    IoError e => print(e)
}
```

### S29 (decided, §12) The lines of a whole file

`File.ReadAllLines(path)` reads the whole file at `path`, as `File.ReadAll` reads it (S6), and gives its
lines, each a string of its own, as .NET's `File.ReadAllLines` gives them, `List<string> | IoError |
InvalidUtf8` (§12, the owner, 2026-12-02, issue 695, comment 7338241614, "Both, as in C#"). `\r\n`, `\n`
and a lone `\r` end a line and are not part of it, as .NET's rule has it, where a loop over a file's
lines keeps a lone `\r` in its line (S16); the bytes after the last line break are the last line, so
that a final line break gives no empty line after it (the same answer, whose option named the three
line breaks and no last empty item). Bytes that are not UTF-8 are the case `InvalidUtf8`, with the
count of the bytes in front of the first such sequence (T15), as a loop over a file's lines gives it,
where .NET reads them as U+FFFD (§12, the owner, 2026-12-02, comment 7339062104, Q2, "InvalidUtf8"); a
byte order mark of UTF-8 at the start of the file is dropped, as .NET drops it, where `string.FromUtf8`
and a loop over a file's lines keep it (the same comment, Q3, "Drop it, as C#"). A file of more bytes
than a list holds raises `allocation-failed` (M9), as `File.ReadAll` does, and the list it gives stands in the
build report as an allocation, not as a copy (§3), as a list X12's members make does *(assumed, §12: the
defaults of the product pass, issue 695, comment 7338480829: the `List<string>` for .NET's `string[]`,
Q1; an empty file gives no line, Q8; S16 as it stands, Q9; and the allocation line, Q10)*. The whole
file is checked as UTF-8 before its mark is dropped, so that the count of `InvalidUtf8` is over the
file's bytes, the mark's 3 among them, and a file that starts with the mark of UTF-16 or of UTF-32,
which .NET reads in that encoding, is read as UTF-8 too, `InvalidUtf8` at the first byte of the mark
that is not UTF-8, 0 for UTF-16's *(assumed, §12: the readings of the build, which the answers did not
name)*.

Case: [system/read-all-lines.kz](../corpus/system/read-all-lines.kz)
```kurz
// each line between angle brackets, so that an empty one shows
void | IoError | InvalidUtf8 Show(string text) {
    File.WriteAll("read-all-lines.txt", text.Bytes)
    lines = File.ReadAllLines("read-all-lines.txt")
    File.Delete("read-all-lines.txt")
    mut shown = "{lines.Count}:"
    for line in lines {
        shown = "{shown} <{line}>"
    }

    print(shown)
}

void Lines(string text) {
    Show(text) else {
        IoError e => print(e)
        InvalidUtf8 u => print(u)
    }
}

// `\n`, `\r\n` and a lone `\r` end a line, and the last line needs no line break
Lines("a\nb\r\n\r\nc")
Lines("x\ry\n")
// an empty file has no line, one line break alone one empty line, and a final line break no empty line after it
Lines("")
Lines("\n")
Lines("a\n\n")
// `\r\r\n` is a lone `\r` and a `\r\n`
Lines("\r\r\n")
```

Case: [system/read-all-lines-bom.kz](../corpus/system/read-all-lines-bom.kz)
```kurz
// the count of the lines, then the bytes of each
List<string> | IoError | InvalidUtf8 Read(List<byte> bytes) {
    File.WriteAll("read-all-lines-bom.txt", bytes)
    return File.ReadAllLines("read-all-lines-bom.txt")
}

void Show(List<byte> bytes) {
    match Read(bytes) {
        List<string> lines => {
            print(lines.Count)
            for line in lines {
                print(line.Bytes.Count)
            }
        }
        IoError e => print(e)
        InvalidUtf8 u => print(u)
    }

    File.Delete("read-all-lines-bom.txt") else {
        IoError e => print(e)
    }
}

// a byte order mark of UTF-8 at the start is dropped, a file of the mark alone has no line, and one after the start stays
Show([239, 187, 191, 97, 10, 98])
Show([239, 187, 191])
Show([97, 10, 239, 187, 191, 98])
// bytes that are not UTF-8: the count of the bytes in front of the first such sequence (T15)
Show([97, 10, 255, 10])
// the whole file is checked before its mark is dropped, so that the count holds the mark's 3 bytes
Show([239, 187, 191, 255])
// UTF-8 alone is read: a file that starts with the mark of UTF-16, which .NET reads in that encoding, is not UTF-8 at its first byte
Show([255, 254, 97, 0])

void | IoError | InvalidUtf8 Missing() {
    print(File.ReadAllLines("read-all-lines-missing.txt"))
}

Missing() else {
    IoError e => print(e)
    InvalidUtf8 u => print(u)
}
```

### S7 (decided, §12) Deleting, renaming and asking about a file

`File.Delete(path)` deletes the file at `path`, `void | IoError`; `File.Rename(from, to)` moves the
file at `from` to `to`, over a file that `to` names, in one system call within one file system,
`void | IoError`; `File.Size(path)` is its size in bytes, `long | IoError`; and `File.Exists(path)` is
whether anything has the path, `bool | IoError`, `false` where nothing has it and an `IoError` where
the system cannot tell. *(assumed, §12: the types of `Size` and `Exists`)*

Case: [system/delete-rename-size.kz](../corpus/system/delete-rename-size.kz)
```kurz
void | IoError Move() {
    File.WriteAll("first.txt", "four".Bytes)
    File.Rename("first.txt", "second.txt")
    print(File.Size("second.txt"))
    print(File.Exists("first.txt"))
    print(File.Exists("second.txt"))
    File.Delete("second.txt")
    File.Delete("gone.txt") else {
        IoError e => print(e)
    }
}

Move() else {
    IoError e => print(e)
}
```

### S8 (decided, §12) Directories

`Directory.Create(path)` creates the directory at `path` and every directory above it that is
missing, with the permissions 0777 less the `umask`, on Windows the security the directory above gives
it *(assumed, §12: the security of a directory on Windows, as Rust 1.82's `DirBuilder::mkdir` gives
it)*, `void | IoError`, and succeeds where the
directory exists, creating none past the root of the path, its prefix (a drive's, a share's
`\\server\share`, a verbatim `\\?\` or a device's `\\.\`) and the separator after it, or either alone,
which Rust 1.82's `Path::parent` gives no parent, `Other` with the number 0 where that root is not
there *(assumed, §12, issue 825: as Rust's `create_dir_all` gives `Uncategorized`)*;
`Directory.List(path)` is the names of the directory's entries, without `.` and
`..`, in the order the system gives them, or an `IoError`: each name that is UTF-8 as a string, and
each that is not as a case that carries its bytes, so that one such name hides no other entry (§12,
the owner, 2026-10-30), the name and the form of that case standing open (§14), and a path, a `string`, naming no such entry to
open, rename or delete it *(assumed, §12)*, while whether the file functions take a path given as bytes for such
an entry, as Rust's `Path` holds an `OsStr`, or such an entry stays one a program lists and cannot open, rename or
delete, stands open (§14); and `Directory.Delete(path)`
deletes an empty directory, `void | IoError`. *(assumed, §12: the permissions, the order and the
entries left out)*

Case: [system/directories.kz](../corpus/system/directories.kz)
```kurz
void | IoError Tree() {
    Directory.Create("tree/inner")
    File.WriteAll("tree/inner/one.txt", "1".Bytes)
    print(Directory.List("tree/inner"))
    Directory.Delete("tree/inner") else {
        IoError e => print(e.Kind)
    }
    File.Delete("tree/inner/one.txt")
    Directory.Delete("tree/inner")
    Directory.Delete("tree")
    print(File.Exists("tree"))
}

Tree() else {
    IoError e => print(e)
}
```

### S9 (decided, §12) Listening and connecting

`TcpListener.Bind(address)` listens on an address; `l.Port` is the port it bound, an `int`, which the
system picks for the port 0; `l.Accept()` returns a connection that waits as a `TcpStream`; and
`TcpStream.Connect(address)` connects to a listener. `Bind`, `Accept` and `Connect` each return their
value or an `IoError`, and `l.Port` is read once, at the bind. An address is a host and a port after
its last `:`: a host that is a literal of IPv4, `"127.0.0.1:8080"`, or of IPv6, `"[::1]:8080"`, is read
with no lookup, and any other, `"localhost:8080"`, is looked up through `getaddrinfo`, whose addresses
are tried in its order until one binds or connects, the error being the last one's. The port is read
as Rust reads a `u16`, a `+` and zeros in front taken. A literal is what `inet_pton` reads, of IPv6
inside `[` and `]` with a scope id after a `%` of digits from 0 to 4294967295, zeros in front taken,
and a port of digits alone, as Rust's parse of a socket address reads one, and any other host,
`[::1]` before the port `+0`, an empty scope id and one past 4294967295 among them, is looked up as
it is written. An address that holds a NUL byte is `InvalidInput`, as a path is (S1). A listener
takes every interface where its address is a wildcard, `0.0.0.0`, `[::]`, which takes IPv4 too on
Linux's dual stack, on by default, since the runtime sets no `IPV6_V6ONLY`, as Rust sets none, or a
name that resolves to either. A `TcpListener` and a `TcpStream` are handles as a `File` is (S5); a stream reads, writes
and closes as a file does (S3, S4, S5), and a listener accepts and closes. The bytes a stream's
buffer holds that no read took are dropped at its close, and only the bytes still in the system's
queue make the close send the peer a reset (§12, the owner, 2026-11-02). A `Close` of a stream
or a listener also shuts the socket down, `shutdown(2)`, so that a call that blocks on it in another
thread returns at once, as Go's close wakes it, a blocked `Accept` or `Read` with the error of a closed
handle, S5's, and a listener's port is free right away (§12, the owner, 2026-11-02, against a call that
waits for its bound). The shutdown runs only while calls are in flight, a `Close` with none releasing
the descriptor at once as before (against a shutdown at every `Close`); a blocked `Write` that the
shutdown wakes gets that error too, as Go's close gives a blocked write `net.ErrClosed` (against the
system's broken pipe or reset); a `Read` in flight that the shutdown meets with bytes the socket holds
takes them, and the next call gets that error (against failing the call and dropping the bytes); and a
stream's `Read` or `Write` or a listener's `Accept` that fails, or reads no byte, after the mark (S5)
gives that error, a real timeout or reset that races the `Close` among them (against the system's
answer, which would depend on the race) (§12, the owner, 2026-11-02). An `Accept` in flight whose
system call succeeds after the mark returns the stream it got, as a `Read` keeps the bytes it took,
and the next `Accept` gets that error, so that the connection it got is not thrown away, as Go's
`Accept` returns a connection whose system call finished before the close (§12, the owner,
2026-11-02, issue 39, comment 6578783655, against that error with the connection closed, at the cost
of a connection the system accepted and its client sees closed; the cost is a stream that reaches
the program after the listener's `Close`, which the program closes, or lets go of, as any other; the costs,
issue 110, comment 6588037045); a connection still waiting in the listener's queue is reset at the
listener's `Close`, by the release where no call is in flight and by the shutdown where one is, as
Linux resets the queue of a listener that stops listening: the system's behaviour, not a choice of
§12, which names it as a cost of a listener's `Close`; and a `Write` that the shutdown
ends after part of its bytes went out gives that error, the part sent not reported, as Rust's
`write_all` and C#'s `Stream.Write` report none (§12, the owner, 2026-11-02, the same comment, against
the count sent with the error left to the next call, at the cost of a `Write` that returns a count,
where a `Write` writes every byte and returns none (S4); the cost is that the program cannot tell
how many of its bytes went out before the shutdown; the costs, issue 110, comment 6588037045). An actor waiting in the poller on a
socket that another holder closes is woken at the close with that error, as Go's `net.Conn.Close`
wakes the reads and writes that wait (§12, the owner, 2026-11-02, against leaving it waiting until its
bound and against a kind of its own, as Go's `net.ErrClosed`; the cost is one wake-up for each caller
that waits); the poller is the one under `epoll` that §12 decides for an actor's socket, every
program's socket among them (S10).
A listener's socket reuses
its address and passes `listen` a backlog of 128. The line between the errors of a name is drawn by
what `getaddrinfo` returns, asked for stream sockets of any family, as Rust's `LookupHost` asks: an
address without a `:`, a port that is not a number from 0 to 65535 and a name whose lookup succeeds
with no address are `InvalidInput`, as Rust gives them; a lookup that `getaddrinfo` fails with
`EAI_AGAIN`, a failure the resolver calls temporary, or `EAI_FAIL`, a failure of the name server, is
`Other`, and one that it fails with `EAI_NONAME`, `EAI_NODATA` or any other of its errors but
`EAI_SYSTEM` is `NotFound`, each with the number 0, so that the text of such an `Other` reads
`other (os error 0): db.local:5432` (S1); a lookup that fails with `EAI_SYSTEM` is the
error of the system's number in `errno`, its kind and its number those of that error. The error of a connection that `Accept` gave names the string its listener's `Bind`
was given, `127.0.0.1:0` where the system picked the port, and one that `Connect` made the string it
was given. The kind of a lookup that `getaddrinfo` fails is decided (§12, the owner, 2026-10-30,
"NotFound, as C#", and "Split NotFound / Other", which gives `EAI_AGAIN` and `EAI_FAIL` the kind
`Other`, as Rust gives every failed lookup one kind, where .NET reads them as `TryAgain` and
`NoRecovery`). *(assumed, §12: the reuse of the address, the 128, the type of `Port`, the
grammar of the port and of a literal, the NUL byte, the errors of an address, `InvalidInput` for a
lookup that succeeds with no address, the error of the system `EAI_SYSTEM` passes on, the error of
the last address tried, and the string a connection's error names)*

On Windows a listener's socket sets no `SO_REUSEADDR`, as Rust's `TcpListener::bind` sets none there,
where it lets another socket take a port in use; a listener on `[::]` takes IPv6 alone, Windows's own
default of `IPV6_V6ONLY`, which the runtime leaves as Rust leaves it (§12, the owner, 2026-12-13,
issue 39, comment 7674428053, "IPv6 only, as Rust (Recommended)", against `IPV6_V6ONLY` set to 0 there
and against the option set to 1 on Linux); and a socket's errors carry the
code of Winsock, of the kind Rust 1.82 gives it (S1; §12, the owner, 2026-12-12, issue 775, comment
7649853468, Q5, "Same kinds, Windows code"). A lookup that `getaddrinfo` fails there is the code that
`WSAGetLastError` reads after the call, as Rust 1.82's `cvt_gai` reads it on Windows, `WSAHOST_NOT_FOUND`
(11001) and its kin, each of the kind `Other`, which Rust's table gives them (§12, the owner,
2026-12-13, issue 775, comment 7671177079, S1 of comment 7662273836, "Winsock's code"); a write
after `ShutdownWrite` is `WSAESHUTDOWN` (10058), of the kind `Other`, where Linux gives `BrokenPipe`
with 32 (§12, the owner, 2026-12-13, issue 775, comment 7671177079, S2 of comment 7662273836, "Other
10058"); and a write on a socket hands `WSASend` at most 64 KiB in one call, so that the bound of a
write holds as on Linux, where Winsock copies a whole send into its buffers while the socket is within
its `SO_SNDBUF` quota, and past it where one send is buffered, as Microsoft's note on sends over TCP
with Winsock (KB 214397) says, a send of 32 MiB taken whole in run 49053299994 of `compiler-windows`
(inferred from the case's 8 seconds and its missing `TimedOut`, not seen) (§12, the owner,
2026-12-13, pull request 800, comment 7671177250, W1, "64 KiB pieces"; the cost is a call of the
system for each 64 KiB).

A read, a write and the connect of `TcpStream.Connect` on a socket wait at most 5 seconds by default,
as long as a call of an actor waits (§6), the bound of a read and a write holding for each call of the
system and that of `Connect` starting after the lookup of a name (below), and the time of a read and a write can be set for each socket, as
Rust's `set_read_timeout` and `set_write_timeout` set a time for each socket (§12, the
owner, 2026-10-30, against a timeout as an argument with no default and against a default in the
HTTP server alone). `Connect` creates the socket such a setter would set, and another time reaches it
through a second form that takes the time, `TcpStream.Connect(address, timeout)`, as Rust's
`TcpStream::connect_timeout` takes it (§12, the owner, 2026-10-30, "Second form, as Rust", against a
setting `Connect` reads before it creates the socket and against the 5 seconds alone), where Rust's
takes one address and looks nothing up, and this form is read as taking the name the first form takes,
looking it up and trying its addresses in turn, as the first form's `address` reads above (§12, the
owner, 2026-10-29, "Names too, as Rust", an answer on the first form), a reading under the marker on
the one bound of `TcpStream.Connect` below. A call whose time runs out
gives an `IoError` of the kind `TimedOut`, and `s.SetReadTimeout(d)` and `s.SetWriteTimeout(d)` set
the time of a stream's reads and of its writes, taking a `duration?`, `null` for no bound, as Rust's
`set_read_timeout(Option<Duration>)`, with a time of zero and a negative time refused as
`InvalidInput`, as Rust refuses a zero `Duration` (§12, the owner, 2026-11-01, Q8 (a), against
`WouldBlock`, which Rust gives on Linux for the same timeout, and against properties, as C#'s
`Socket.ReceiveTimeout`). A time of zero or below in the second form of `Connect` is `InvalidInput`
too, as Rust's `connect_timeout` refuses a zero `Duration` (§12, the owner, 2026-11-01, "Same:
InvalidInput", against the 5 seconds of the first form and against no bound). A time is cut down to
whole microseconds, and a positive time that would come to zero is raised to 1 microsecond, as Rust's
setters cut and raise it, and a time whose seconds would pass the largest `time_t`, which Rust bounds
by `time_t::MAX` seconds, cannot be written (checked 2026-11-01: `set_timeout` in
`library/std/src/sys/net/connection/socket/unix.rs` of Rust's master branch; §12, the owner,
2026-11-02, the socket pass's Q7 and Q8 at their defaults). *(assumed, §12: the parameter a
`duration?`; the time of the second form of `Connect` a `duration`; a setter giving
`void | IoError`; and every `EAGAIN` other than the one Q8 (a) names keeping `WouldBlock`, that one
being the only exception to the kinds of Rust's mapping, told by what the runtime sees: socket(7)
says that `SO_RCVTIMEO` and `SO_SNDTIMEO` make a call on a blocking socket fail with `EAGAIN` when
their time runs out, or with `EINPROGRESS` for `connect`, so that every `EAGAIN` of a read, a write
or an `Accept` on a blocking socket whose time is set is that case (checked 2026-11-01: socket(7) of
the Linux man-pages))* A read or a write whose time runs out gives `TimedOut` with the number of
`EAGAIN`, 11, and a `Connect` whose bound runs out `TimedOut` with the number 0, as an error that is
not the system's, while a connect the kernel times out keeps `ETIMEDOUT`, 110 (§12, the owner,
2026-11-02, "11 (EAGAIN) for a read or a write, 0 for Connect's own bound", against 110 for both and
against 0 for a read and a write too). Where the poller's timer ends a read or a write, the system gives no
number and the runtime gives that 11 itself (§12, the owner, 2026-11-13, #519, comment 6851105334,
"Keep 11 (Recommended)", against 0, the number of an error that is not the system's), and the telling
of that case by `EAGAIN` describes the language as it stood without actors *(assumed, §12: that
reading)*. The bound of a read and a write holds for each call of the
system, so that a `Write` of many bytes to a peer that takes them slowly can take longer than the
bound in all, as Rust's `write_all` does, and a peer that stops reading gives `TimedOut` after the
bound (§12, the owner, 2026-11-02, "per system call", against one deadline for the whole `Write`, as
Go's `SetWriteDeadline`). The bound of a read holds for the read of the system alone: a call that
waits for the handle's lock behind another holder's fill (S3, S24) waits with no bound, as Rust's
`Mutex::lock` waits while `set_read_timeout` bounds the `recv` (§12, the owner, 2026-11-04, issue 39,
comment 6643376941, Q1 of issue 156, comment 6621376360, against a bound counted from the call's
start with the wait included, and against a second call in flight refused; the cost is that a holder
whose fill waits with no bound keeps every other holder waiting as long). The socket options `SO_RCVTIMEO` and
`SO_SNDTIMEO`, which Rust's setters set, bound no call on a socket under `epoll`, as every program's
socket is (S10): a call on it is bounded by a timer in the poller's wait that wakes the actor at the
bound, as Tokio's `timeout` wraps a read (§12, the owner, 2026-11-13, #519, comment 6847932993, "Poller
timer (Recommended)"), and every bound of this rule keeps its value and its meaning, the poller's timer
measuring it in place of the options (§12, the owner, 2026-11-13, #519, comment 6848732694, "Same bounds, poller timer (Recommended)"). The bound of
`TcpStream.Connect` starts once the lookup of the name has given its addresses, the lookup waiting
without a bound of its own, as Rust's `connect` leaves `getaddrinfo`, and is one bound shared by its
attempts to connect to the addresses it tries in turn, not given to each (§12, the owner, 2026-11-02,
"one bound of 5 s after the lookup, shared by the addresses tried in turn", against a bound that
covers the lookup too, as Go's `DialTimeout`, against the bound spread over the addresses, as Go
spreads it, and against a bound for each address), at the cost of a call that waits past its time on
a slow name server, and of a first address that never answers, which spends the whole bound while
the later addresses are not tried. *(assumed, §12: the second form's lookup and its trial of the
addresses, a reading of the answer's `Connect(address, timeout)`, which names the first form's
parameter)*
`l.Accept()` waits without a bound by default, as Rust's `TcpListener::accept` waits, and a bound
can be set on a listener (§12, the owner, 2026-10-30, "Accept waits, as Rust", whose option read "No
default bound on Accept. Read, write and Connect keep 5 s, and a bound can still be set on a
listener", against the default of 5 seconds on `Accept` too). A listener's bound is set by
`l.SetAcceptTimeout(d)`, taking a `duration?` as the stream's setters do, and giving `void | IoError`,
refusing a time of zero or below as `InvalidInput` and cutting a time down to whole microseconds as
they do *(assumed, §12: following
from Q8 (a), which set a property, as C#'s `Socket.ReceiveTimeout`, aside for a socket)*, and the
poller's timer measures that bound (§12, the owner, 2026-11-13, #519, comment 6848732694, "Same bounds, poller timer (Recommended)"),
as it measures every bound of this rule, in whole milliseconds, the end of a bound rounded up to a whole
one, each timer an entry put into the process's one timer wheel and taken out, with no call of the system of
its own *(assumed, §12: the timer's resolution, as Tokio's timer keeps it, and its cost)*. An `Accept` whose
bound the poller's timer ends gives `TimedOut` with 11, which the runtime gives as it gives a read's, as
Linux's `accept` under `SO_RCVTIMEO` gives `EAGAIN`, which Rust's standard library passes on (§12, the owner,
2026-11-13, #519, comment 6855469829, "11, as a read (Recommended)", against 0, as `Connect`'s own bound gives).
The poller's wait of a read, a write, an `Accept` and a `Connect` under a `within` block or a message's
chain deadline (U37, U38) ends at that deadline where it comes before the socket's bound, a socket with
no bound among them: the call raises `call-timeout` at its line and gives no `IoError`, a `Connect` tries
no address after it, and a read makes no call of the system after the wait, so that it stores nothing in
the buffer and its bytes stay in the socket for a read after it (§6, §12, the owner, 2026-12-11, issue 750,
comment 7615190478, "Ends at deadline (Recommended)", and comment 7624109333, Q1, "call-timeout, stopped",
Q2, "Every within", and Q4, "Stay in the socket", as a `CancellationToken` ends a pending
`Socket.ReceiveAsync` in C# on .NET 5 and since, and Rust's cancel-safe read leaves the bytes) *(assumed in
§6: a descriptor ready when the deadline passes is the call's, as at the socket's own bound)*. A write the
deadline cuts gives no count, the bytes it wrote before its wait sent, and a `Connect` the deadline cuts
closes its socket *(assumed in §12: as built, taken at its lean by the instruction of comment 7543506745
through the reading of issue 39, comment 7635109698, 16)*. The lookup of a name that a `Connect` or a
`Bind` makes runs on the pool of threads for blocking calls (S10), so that the deadline ends its wait too,
the lookup running on (§6, §12, Q2 and Q3 of comment 7624109333).

`s.ShutdownWrite()` ends a stream's writes and keeps its reads, as Rust's
`TcpStream::shutdown(Shutdown::Write)` ends them: the peer's read then gives 0, the end of its stream
(S3), and the stream still reads what the peer sends until it closes. It gives `void | IoError`, S5's
error on a closed stream, and what the system answers as it is: a second call passes, and a call on a
stream whose peer reset the connection is `NotConnected` with the number 107 on Linux, and on Windows
the code Winsock gives, of the kind Rust 1.82's table gives it (§12, Q5 of comment 7649853468). A call
through one holder ends the writes of every holder, so that a later write through any holder is
`BrokenPipe` with the number 32 on Linux, and `Other` with `WSAESHUTDOWN`, 10058, on Windows (§12: S2
of comment 7662273836), and the reads go on. A listener has no such member, and there is no `ShutdownRead` and
no `Shutdown(how)` (§12, the owner, 2026-11-02, a half-close on `TcpStream` for the staged close of
the HTTP server, and the answers to the product pass of the call).

No case: a case runs one thread, and a call in flight beside a `Close` needs two; the runtime of
Linux, as built, has no poller; and whether a `Close` with no call in flight shuts the socket down no
program can see, since the runtime shares no descriptor across processes.

Case: [system/tcp-echo.kz](../corpus/system/tcp-echo.kz)
```kurz
void | IoError Echo() {
    listener = TcpListener.Bind("127.0.0.1:0")
    client = TcpStream.Connect("127.0.0.1:{listener.Port}")
    server = listener.Accept()
    client.Write("hello".Bytes)
    mut buffer = Bytes()
    mut read = 1
    while buffer.Count < 5 && read > 0 {
        read = server.Read(mut buffer, 5 - buffer.Count)
    }

    print(string.FromUtf8(buffer) else {
        InvalidUtf8 => "not UTF-8"
    })
}

Echo() else {
    IoError e => print(e)
}
```

Case: [system/bind-name.kz](../corpus/system/bind-name.kz)
```kurz
void | IoError Named() {
    listener = TcpListener.Bind("localhost:0")
    print(listener.Port > 0)
    client = TcpStream.Connect("localhost:{listener.Port}")
    server = listener.Accept()
    client.Close()
    server.Close()
    print("connected")
}

Named() else {
    IoError e => print(e)
}
```

Case: [system/connect-refused-windows.kz](../corpus/system/connect-refused-windows.kz)
```kurz
// `connect-refused.kz` on Windows: the refused connect is `ConnectionRefused` with `WSAECONNREFUSED`, 10061, the kind Rust 1.82's table gives it (section 12, issue 775, comment 7649853468, Q5)
void | IoError Refused() {
    listener = TcpListener.Bind("127.0.0.1:0")
    port = listener.Port
    listener.Close()
    match TcpStream.Connect("127.0.0.1:{port}") {
        TcpStream => print("connected")
        IoError e => {
            print(e.Kind)
            print(e.Code)
        }
    }
}

Refused() else {
    IoError e => print(e)
}
```

Case: [system/connect-refused.kz](../corpus/system/connect-refused.kz)
```kurz
void | IoError Refused() {
    listener = TcpListener.Bind("127.0.0.1:0")
    port = listener.Port
    listener.Close()
    match TcpStream.Connect("127.0.0.1:{port}") {
        TcpStream => print("connected")
        IoError e => {
            print(e.Kind)
            print(e.Code)
        }
    }
}

Refused() else {
    IoError e => print(e)
}
```

Case: [system/bad-address.kz](../corpus/system/bad-address.kz)
```kurz
match TcpListener.Bind("127.0.0.1") {
    TcpListener => print("bound")
    IoError e => print(e)
}

match TcpStream.Connect("127.0.0.1:65536") {
    TcpStream => print("connected")
    IoError e => {
        print(e)
        print(e.Code)
    }
}
```

Case: [system/read-timeout.kz](../corpus/system/read-timeout.kz)
```kurz
// a read whose time runs out is `TimedOut`, with the number of `EAGAIN`, 11, which the runtime gives, after its time, which the
// poller's timer counts in whole milliseconds; the stream stays open, and the next read takes what the peer wrote. The time it took lies between the
// poller's timer's floor, the 50 ms it was given, which it waits at least, and 4 s, a margin no rule fixes, set below the 5 s of the default, so that a setter that set
// nothing, whose read would run out at the default with the same `TimedOut 11`, prints `false`
void | IoError Wait() {
    listener = TcpListener.Bind("127.0.0.1:0")
    client = TcpStream.Connect("127.0.0.1:{listener.Port}")
    server = listener.Accept()
    client.SetReadTimeout(50ms)
    mut buffer = Bytes()
    start = timestamp.Now
    match client.Read(mut buffer, 1) {
        int n => print(n)
        IoError e => print("{e.Kind} {e.Code}")
    }

    elapsed = timestamp.Now - start
    print(elapsed >= 40ms && elapsed < 4s)
    server.Write("x".Bytes)
    print(client.Read(mut buffer, 1))
}

Wait() else {
    IoError e => print(e)
}
```

Case: [system/read-timeout-windows.kz](../corpus/system/read-timeout-windows.kz)
```kurz
// `read-timeout.kz` on Windows: a read whose time runs out is `TimedOut`, with the number of `WSAETIMEDOUT`, 10060, which the runtime
// of Windows gives (section 12, issue 775, comment 7659105967, Q2 at its default), after its time, which the poller's timer
// counts in whole milliseconds; the stream stays open, and the next read takes what the peer wrote. The time it took lies between the
// poller's timer's floor, the 50 ms it was given, which it waits at least, and 4 s, a margin no rule fixes, set below the 5 s of the
// default, so that a setter that set nothing, whose read would run out at the default with the same `TimedOut 10060`, prints `false`
void | IoError Wait() {
    listener = TcpListener.Bind("127.0.0.1:0")
    client = TcpStream.Connect("127.0.0.1:{listener.Port}")
    server = listener.Accept()
    client.SetReadTimeout(50ms)
    mut buffer = Bytes()
    start = timestamp.Now
    match client.Read(mut buffer, 1) {
        int n => print(n)
        IoError e => print("{e.Kind} {e.Code}")
    }

    elapsed = timestamp.Now - start
    print(elapsed >= 40ms && elapsed < 4s)
    server.Write("x".Bytes)
    print(client.Read(mut buffer, 1))
}

Wait() else {
    IoError e => print(e)
}
```

Case: [system/write-timeout-windows.kz](../corpus/system/write-timeout-windows.kz)
```kurz
// `write-timeout.kz` on Windows: the write whose time runs out is `TimedOut` with `WSAETIMEDOUT`, 10060 (section 12, issue 775, comment 7659105967, Q2 at its default)
// a peer that never reads: the writes fill what the system holds for it, and the one that waits longer than its time is `TimedOut`.
// All of it takes less than 4 s, a margin no rule fixes, for the buffers the kernel sizes and the one wait of 50 ms, set under the 5 s
// of S9's default, so that a setter that set nothing, whose last write would wait the default, prints `false`
void | IoError Stall() {
    listener = TcpListener.Bind("127.0.0.1:0")
    client = TcpStream.Connect("127.0.0.1:{listener.Port}")
    server = listener.Accept()
    client.SetWriteTimeout(50ms)
    piece = "0123456789abcdef".Bytes
    mut chunk = Bytes()
    while chunk.Count < 65536 {
        chunk.AddRange(piece)
    }

    start = instant.Now
    mut writing = true
    while writing {
        client.Write(chunk) else {
            IoError e => {
                print("{e.Kind} {e.Code}")
                writing = false
            }
        }
    }

    print(instant.Now - start < 4s)
    server.Close()
}

Stall() else {
    IoError e => print(e)
}
```

Case: [system/write-timeout.kz](../corpus/system/write-timeout.kz)
```kurz
// a peer that never reads: the writes fill what the system holds for it, and the one that waits longer than its time is `TimedOut`.
// All of it takes less than 4 s, a margin no rule fixes, for the buffers the kernel sizes and the one wait of 50 ms, set below the 5 s
// of the default, so that a setter that set nothing, whose last write would wait the default, prints `false`
void | IoError Stall() {
    listener = TcpListener.Bind("127.0.0.1:0")
    client = TcpStream.Connect("127.0.0.1:{listener.Port}")
    server = listener.Accept()
    client.SetWriteTimeout(50ms)
    piece = "0123456789abcdef".Bytes
    mut chunk = Bytes()
    while chunk.Count < 65536 {
        chunk.AddRange(piece)
    }

    start = instant.Now
    mut writing = true
    while writing {
        client.Write(chunk) else {
            IoError e => {
                print("{e.Kind} {e.Code}")
                writing = false
            }
        }
    }

    print(instant.Now - start < 4s)
    server.Close()
}

Stall() else {
    IoError e => print(e)
}
```

Case: [system/connect-timeout.kz](../corpus/system/connect-timeout.kz)
```kurz
// a listener that accepts nothing: once its queue of connections that wait is full, a connection waits, and the second form of
// `Connect` gives `TimedOut` after its time, with the number 0, since no error of the system came with it. The queue fills on
// Linux's defaults: the 128 a listener asks for, within `somaxconn`, and `tcp_abort_on_overflow` at 0, which drops a connection
// that finds the queue full where 1 would refuse it; a kernel that took every connection ends the loop at 1000 with no `TimedOut`
// line. All of it takes less than 4 s, a margin no rule fixes, set below the 5 s of the default, so that a bound that was not
// passed on prints `false`
void | IoError Full() {
    listener = TcpListener.Bind("127.0.0.1:0")
    mut held = List<TcpStream>()

    // the longest time a `duration` holds, about 292 years, is a bound too, which the queue's room meets at once
    held.Add(TcpStream.Connect("127.0.0.1:{listener.Port}", 9223372036854775807ns))
    mut timedOut = false
    start = timestamp.Now
    while !timedOut && held.Count < 1000 {
        match TcpStream.Connect("127.0.0.1:{listener.Port}", 100ms) {
            TcpStream s => held.Add(s)
            IoError e => {
                print("{e.Kind} {e.Code}")
                timedOut = true
            }
        }
    }

    print(held.Count > 1)
    print(timestamp.Now - start < 4s)
}

Full() else {
    IoError e => print(e)
}
```

Case: [system/accept-timeout-windows.kz](../corpus/system/accept-timeout-windows.kz)
```kurz
// `accept-timeout.kz` on Windows: the `Accept` whose time runs out is `TimedOut` with `WSAETIMEDOUT`, 10060 (section 12, issue 775, comment 7659105967, Q2 at its default)
// an `Accept` whose time runs out is `TimedOut`, with the number of `WSAETIMEDOUT`, 10060, which the runtime of Windows gives as it gives a read's (S9),
// after its time, which the poller's timer counts in whole milliseconds; the listener stays open, and the `Accept` after it takes the
// connection that came. The time it took lies between the poller's timer's floor, the 50 ms it was given, which it waits at least,
// and 4 s, a margin no rule fixes, set under the 5 s a stream's call waits by default, so that a setter that gave the listener that
// default in place of its time prints `false`; that `Accept` waits without a bound by default, and that the stream it gives gets the
// default, `FileTests` reads back by `getsockopt`
void | IoError Wait() {
    listener = TcpListener.Bind("127.0.0.1:0")
    listener.SetAcceptTimeout(50ms)
    start = timestamp.Now
    match listener.Accept() {
        TcpStream => print("accepted")
        IoError e => print("{e.Kind} {e.Code}")
    }

    elapsed = timestamp.Now - start
    print(elapsed >= 40ms && elapsed < 4s)
    client = TcpStream.Connect("127.0.0.1:{listener.Port}")
    server = listener.Accept()
    client.Write("x".Bytes)
    mut buffer = Bytes()
    print(server.Read(mut buffer, 1))
}

Wait() else {
    IoError e => print(e)
}
```

Case: [system/accept-timeout.kz](../corpus/system/accept-timeout.kz)
```kurz
// an `Accept` whose time runs out is `TimedOut`, with the number of `EAGAIN`, 11, which the runtime gives as it gives a read's (S9),
// after its time, which the poller's timer counts in whole milliseconds; the listener stays open, and the next `Accept` takes the
// connection that came. The time it took lies between the poller's timer's floor, the 50 ms it was given, which it waits at least,
// and 4 s, a margin no rule fixes, set below the 5 s a stream's call waits by default, so that a setter that gave the listener that
// default in place of its time prints `false`; that `Accept` waits without a bound by default, and that the stream it gives gets the
// default, `FileTests` reads back by `getsockopt`
void | IoError Wait() {
    listener = TcpListener.Bind("127.0.0.1:0")
    listener.SetAcceptTimeout(50ms)
    start = timestamp.Now
    match listener.Accept() {
        TcpStream => print("accepted")
        IoError e => print("{e.Kind} {e.Code}")
    }

    elapsed = timestamp.Now - start
    print(elapsed >= 40ms && elapsed < 4s)
    client = TcpStream.Connect("127.0.0.1:{listener.Port}")
    server = listener.Accept()
    client.Write("x".Bytes)
    mut buffer = Bytes()
    print(server.Read(mut buffer, 1))
}

Wait() else {
    IoError e => print(e)
}
```

Case: [system/timeout-refused.kz](../corpus/system/timeout-refused.kz)
```kurz
// a time of zero or below is refused, in a stream's setter, in a listener's and in the second form of `Connect`; and `null` is taken,
// which `FileTests` reads back as no bound by `getsockopt`
void | IoError Refused() {
    listener = TcpListener.Bind("127.0.0.1:0")
    client = TcpStream.Connect("127.0.0.1:{listener.Port}")
    server = listener.Accept()
    client.SetReadTimeout(0s) else {
        IoError e => print("{e.Kind} {e.Code}")
    }

    client.SetWriteTimeout(-1ms) else {
        IoError e => print("{e.Kind} {e.Code}")
    }

    listener.SetAcceptTimeout(0s) else {
        IoError e => print("{e.Kind} {e.Code}")
    }

    match TcpStream.Connect("127.0.0.1:{listener.Port}", 0s) {
        TcpStream => print("connected")
        IoError e => print("{e.Kind} {e.Code}")
    }

    client.SetReadTimeout(null)
    server.Close()
}

Refused() else {
    IoError e => print(e)
}
```

Case: [system/setter-after-close-windows.kz](../corpus/system/setter-after-close-windows.kz)

Case: [system/setter-after-close.kz](../corpus/system/setter-after-close.kz)

Case: [system/shutdown-write.kz](../corpus/system/shutdown-write.kz)
```kurz
// the writes of one end ended through one holder: its peer reads the end of the stream, a second call passes, and the other
// holder still reads and has its write refused; a stream whose peer reset it, and a closed one, get the system's answer
void | IoError Half() {
    listener = TcpListener.Bind("127.0.0.1:0")
    client = TcpStream.Connect("127.0.0.1:{listener.Port}")
    server = listener.Accept()
    held = server
    server.ShutdownWrite()
    mut end = Bytes()
    print(client.Read(mut end, 16))
    server.ShutdownWrite()
    print("again")
    client.Write("hi".Bytes)
    mut buffer = Bytes()
    mut read = 1
    while buffer.Count < 2 && read > 0 {
        read = held.Read(mut buffer, 2 - buffer.Count)
    }

    print(string.FromUtf8(buffer) else {
        InvalidUtf8 => "not UTF-8"
    })
    held.Write("late".Bytes) else {
        IoError e => print("{e.Kind} {e.Code}")
    }

    // a peer that closes with a byte it never read, still in the system's queue, resets the connection
    reset = TcpStream.Connect("127.0.0.1:{listener.Port}")
    accepted = listener.Accept()
    accepted.Write("x".Bytes)
    reset.Close()
    accepted.ShutdownWrite() else {
        IoError e => print("{e.Kind} {e.Code}")
    }

    server.Close()
    server.ShutdownWrite() else {
        IoError e => print("{e.Kind} {e.Code}")
    }
}

Half() else {
    IoError e => print(e)
}
```

Case: [system/read-buffer-zero.kz](../corpus/system/read-buffer-zero.kz)

Case: [system/read-buffer-failed-windows.kz](../corpus/system/read-buffer-failed-windows.kz)

Case: [system/read-buffer-failed.kz](../corpus/system/read-buffer-failed.kz)

Case: [system/read-buffer-close-stream.kz](../corpus/system/read-buffer-close-stream.kz)

Case: [system/fill-timeout-windows.kz](../corpus/system/fill-timeout-windows.kz)

Case: [system/fill-timeout.kz](../corpus/system/fill-timeout.kz)

Case: [system/read-within.kz](../corpus/system/read-within.kz)
```kurz
// a read of a socket with no bound of its own, in sequential code under a `within` block, ends at the block's deadline with
// `call-timeout` at its line, which ends the process, where it would wait without end, since no byte comes
void | IoError Main() {
    listener = TcpListener.Bind("127.0.0.1:0")
    client = TcpStream.Connect("127.0.0.1:{listener.Port}")
    server = listener.Accept()
    server.SetReadTimeout(null)
    print("waiting")
    within 20ms {
        mut buffer = Bytes()
        n = server.Read(mut buffer, 1)
        print(n)
    }

    client.Close()
}

Main() else {
    IoError e => print(e)
}
```

### S10 (assumed, §6, §12) A call parks its actor

A call on a file or a socket parks the actor that makes it, the root actor in a program that
declares none, a socket waiting under `epoll` and a call on a file on a pool of threads for blocking
calls (§12, the owner, 2026-10-30, "Readiness I/O, as Tokio"), since every program runs its
top-level code as the root actor under the scheduler from its first line (§6, the owner,
2026-11-13, #519, comment 6847932993, Q7, "both not") *(assumed, §6, §12: the reading of that answer
said back on 2026-11-13, under which §12's "Block the thread" of 2026-10-29 describes the language as it stood
without actors)*. In a build for Windows a call on a file and the lookup of a name go to the pool of
threads for blocking calls as in a build for Linux, so that a deadline cuts their wait there too (§12, the
owner, 2026-12-12, issue 775, comment 7649781445, and Q6b of comment 7649853468). A program without actors serves one connection at a time (§12, the owner,
2026-10-30, "One at a time"). A wait for a child, `Command`'s run to its end (S18) and a spawned
child's wait (S19), parks the actor in the same way, the child's pipes and the descriptor of its
process waiting under `epoll`, with a bound (S20) or without one, with no thread of the pool for each
child (§12, the owner, 2026-11-26, issue 661, comment 7189038013, Q14 (a)), so that a child with no
pipe, or one whose pipes ended, parks its actor to its end. Where the system refuses the descriptor of a
process to a wait with no bound with `ENOSYS`, as a kernel before Linux 5.3 does, the wait looks at the
child as S19 says and waits for it after its pipes in `waitpid`, in a job on the pool of threads for
blocking calls, so that the thread that runs its actor stays free, at the cost of a thread of the pool
for each such child, on such a system alone; any other failure of the descriptor, `EMFILE` and `ENOMEM`
among them, ends the wait with the system's error, as it ends a wait with a bound (S20) (§12, the owner,
2026-11-28, issue 39, comment 7240793758, "Job on the pool (Recommended)"), and the child of `Output()`
or `Status()` is then killed and waited for, as at a bound that passed *(assumed in §12)*. The cases of
this rule's wait with no bound, `park-command-status` and `park-spawn-wait`, print as they say on such a
system too. Retired by the answer of 2026-11-28: the wait in `waitpid` on the thread that runs its actor
where the system refuses the descriptor to a wait with no bound, a reading of the build. Retired by Q14 (a), for a
wait with no bound: "and the descriptor of its process too where a bound is set (S20), which the wait
opens for that bound alone", the build's reading, under which a child with no pipe held the thread that
runs its actor to its end. A crash of the actor over such a wait closes what the call holds: for S18 its pipes to the
child, the input's among them, and for S18 and S19 the descriptor of the child's process where the
wait opened one, S19's pipes staying the `ChildProcess` value's; it leaves the child to run, not
waited for, as Rust's `Child` that is dropped leaves it, a child that ends after the crash staying in
the system's table of processes to the end of the program (§12, assumed there). In the child of a
`fork`, which a program makes in `raw` (R7) and which has no thread of the pool, the calls that wait
on the pool end at the child's first look at the poller or at its first call handed to the pool,
whichever comes first, each with its job's result where a thread of the parent's pool ended the call
before the `fork`, its result stored, and otherwise, a job still running or not taken by a thread among them, with `Other` and the number 125, `ECANCELED`, and the child's first
call handed after them makes a pool of its own (§12, assumed there). A wait on the pool of threads under a `within`
block or a message's chain deadline (U37, U38) ends at that deadline where the call has not ended, a call with no bound of
its own among them, a name's lookup (S9) too: the code returns, raising `call-timeout` at the call's line, while the
pool's thread runs the call on and its result is dropped (§6, the owner,
2026-12-11, issue 750, comment 7624109333, Q1, "call-timeout, stopped", Q2, "Every within", and Q3, "Return; kill the
child", as Rust's `spawn_blocking` runs on), the descriptor an opening gave closed, as a crash of the actor drops it
*(assumed in §12: the rule issue 661 took for a job whose actor fell, comment 7182792402, Q3, kept as built, comment
7189038013)*. A cut call holds its thread of the pool to the call's end, the pool starting a thread while fewer than 512 run
and queueing a job past them, and a cut wait for a child costs a kill and a reap (§6). A call on a descriptor the pool
serves, made while a call on the same descriptor that a deadline cut runs on in the pool, waits for that call's end: a read
gets the bytes the cut read took, and a write lands after the cut write, so that the result dropped is the cut call's alone
(§6, the owner, 2026-12-12, issue 39, comment 7638651835, "Wait for the cut call (Recommended)", against "Keep as built,
document it", as Tokio's `File` keeps its operation in flight, not checked at source), the wait behind a cut call being a
wait the deadline of the code that waits cuts (U38); the cost is a word for each cut call, a check at each call on the pool,
and a cut read with no writer holding the call after it, to that call's own deadline or, for a call under none, with no end
while no writer comes, while a cut open holds its thread of
the pool *(assumed in §6: the cut calls in one list of the pool, a call the scheduler makes on its own thread handed to the
pool where a cut call on its descriptor stands, a read taking as many of the cut read's bytes as it asks for, the bytes a
cut read took and no read after it took serving the reads after it in turn, before any byte of the descriptor, a read
that took a part of them standing before that cut read where its own wait is cut, before it took them or after, and going at a close of the descriptor or at a write on it, which takes that read out of the list with them,
a write no program reaches)*, and a close of the descriptor returns at once and its number is closed when its last cut
call ends, as Tokio's `File` closes its file when the operation in flight ends, so that no cut call reaches a descriptor
that took the number (§6, the owner, 2026-12-13, issue 39, comment 7671176767, Q3 of the reading of pull request 792's round, "Close returns"; the cost is a mark on each cut call that has not ended at the close, one the pool has not started among them, and a walk of the
descriptor's cut calls at each such call's end, and a number held open past the close, with no end behind a cut read with no writer);
such a close returns with no failure, a failure of the number's close at the end of its last cut call dropped, as Rust's
`OwnedFd` drops a failure of its close (§6, the owner, 2026-12-13, issue 39, comment 7674428053, Q1 of the reading of pull
request 798's round, "Dropped, as Rust (Recommended)", against a log line at `Warning` and against an `IoError` of a kind of
its own with the number held; the cost is a failure of that close that no program sees), and a build for Windows closes such
a handle so too, at the end of the last cut call on it, since Windows gives a closed handle's value to another (§6, §12, the
owner, 2026-12-13, issue 39, comment 7675992810, Q1 of the reading of pull request 802's round, "Close waits, as Rust
(Recommended)", against a mark under which a job that has not made its call makes none, a duplicate of the descriptor for
each job, and the gap kept as a limit of the build; the cost is a descriptor that a cut call with no end keeps open to the
program's end, and a pipe whose other end sees the close at the end of the cut call); the top-level code under such a block hands its calls to the pool, as an actor
does, so that its wait can end at the deadline (§6, the owner, 2026-12-11, issue 762, comment 7628822743, "Hop under within").
A crash of the actor over a `File.ReadAll` or a `File.WriteAll` whose read or write waits on the pool closes the descriptor
the call opened, which no `File` holds, as it closes a `File` of the heap it frees, at the end of that read or write, as a
close waits for a cut call (S6, S5), and a crash over a `TcpStream.Connect` whose connection waits in the poller closes the
socket the call opened, which no `TcpStream` holds, at once (S9) *(assumed, §12: issue 808 and its like, the close of a
call that fell, as Rust's unwinding drops the `File` of `fs::read` and the socket of `TcpStream::connect`)*. The cases of
these closes count the descriptors of a Linux process; no case counts the handles of a Windows process, where the same
closes are read in the build alone (issue 858).

Case: [system/park-accept-first.kz](../corpus/system/park-accept-first.kz)
```kurz
// the top-level code's `Accept` waits for a connection that only an actor makes: it parks the root actor under `epoll`, so that
// the actor's `Run` runs, connects and parks on its own read, and the byte the top-level code writes after the `Accept` reaches
// that read (S10); a thread that blocked in the `Accept` would run no actor and wait without end, since `Accept` has no bound.
// The top-level code's `send` and its call of `Got` each start a chain of their own (U17), so that `Got` is not let in over the
// parked read: it waits in `Client`'s inbox behind `Run` and reads what the read took
string Text(Bytes bytes) {
    text = string.FromUtf8(bytes) else {
        InvalidUtf8 => "?"
    }

    return text
}

actor Client {
    mut string got = ""

    pub void Run(int port) {
        stream = TcpStream.Connect("127.0.0.1:{port}") else {
            IoError e => {
                got = "connect {e.Kind}"
                return
            }
        }

        mut buffer = Bytes()
        match stream.Read(mut buffer, 1) {
            int n => got = "read {n} {Text(buffer)}"
            IoError e => got = "read {e.Kind}"
        }
    }

    pub string Got() => got
}

void | IoError Main() {
    listener = TcpListener.Bind("127.0.0.1:0")
    c = spawn Client()
    send c.Run(listener.Port)
    server = listener.Accept()
    server.Write("x".Bytes)
    print(c.Got())
}

Main() else {
    IoError e => print(e)
}
```

Case: [system/park-write.kz](../corpus/system/park-write.kz)
```kurz
// a writer connects, and then writes 32 MiB to a connection that nobody reads while it writes, more than a local connection's
// buffers hold, so that a write would block: it parks its actor under `epoll` (S10), the top-level code's call of the ticker runs
// while it waits, and the reads of the top-level code then take every byte, each of which lets the write go on; a thread that blocked
// in the write would hold the ticker and the reads to the write's bound, 5 seconds by default (S9), and the write would end `TimedOut`
actor Ticker {
    pub string Tick() => "ticked"
}

actor Writer {
    mut TcpStream? held = null
    mut string result = "none"

    pub string Connect(int port) {
        stream = TcpStream.Connect("127.0.0.1:{port}") else {
            IoError e => return "connect {e.Kind}"
        }

        held = stream
        return "connected"
    }

    pub void Run(int total) {
        stream = held
        if stream == null {
            return
        }

        piece = "0123456789abcdef".Bytes
        mut chunk = Bytes()
        while chunk.Count < 65536 {
            chunk.AddRange(piece)
        }

        mut written = 0
        while written < total {
            stream.Write(chunk) else {
                IoError e => {
                    result = "{e.Kind} {e.Code}"
                    return
                }
            }

            written = written + chunk.Count
        }

        result = "wrote {written}"
    }

    pub string Result() => result
}

void | IoError Main() {
    total = 33554432
    listener = TcpListener.Bind("127.0.0.1:0")
    w = spawn Writer()
    t = spawn Ticker()
    connected = w.Connect(listener.Port)
    if connected != "connected" {
        print(connected)
        return
    }

    server = listener.Accept()
    send w.Run(total)
    print(t.Tick())
    mut got = 0
    while got < total {
        mut buffer = Bytes()
        got = got + server.Read(mut buffer, 65536)
    }

    print("read {got}")
    print(w.Result())
}

Main() else {
    IoError e => print(e)
}
```

Case: [system/park-two-readers.kz](../corpus/system/park-two-readers.kz)
```kurz
// two actors read a byte each from a connection of their own, and the byte of `b`'s comes first: `b` reads it while `a` still
// waits, since each read that would block parks its actor under `epoll` (S10), and `a` reads its byte once it comes. The top-level
// code writes `a`'s byte once `b`'s line stands and prints once both stand, each wait bounded by the 2 seconds the last line holds
// the run to, so that it prints `true` where each read ended at its byte, and not at its bound of 5 seconds (S9). A thread that
// blocked in a call on a socket would run no actor at the first `Accept` and wait there without end, since `Accept` has no
// bound, as `park-accept-first.kz` says
string Text(Bytes bytes) {
    text = string.FromUtf8(bytes) else {
        InvalidUtf8 => "?"
    }

    return text
}

actor Journal {
    mut string lines = ""
    mut int count = 0

    pub void Add(string line) {
        lines = "{lines}{line};"
        count = count + 1
    }

    pub string Lines() => lines

    pub int Count() => count
}

// waits until the journal holds `count` lines, or until 2 seconds passed since `start`
void WaitFor(Journal journal, int count, instant start) {
    while journal.Count() < count && instant.Now - start < 2s {
        Environment.Sleep(1ms)
    }
}

actor Client(Journal Lines, string Name) {
    pub void Run(int port) {
        stream = TcpStream.Connect("127.0.0.1:{port}") else {
            IoError e => {
                Lines.Add("{Name} connect {e.Kind}")
                return
            }
        }

        mut buffer = Bytes()
        match stream.Read(mut buffer, 1) {
            int n => Lines.Add("{Name} read {Text(buffer)}")
            IoError e => Lines.Add("{Name} {e.Kind}")
        }
    }
}

void | IoError Main() {
    listener = TcpListener.Bind("127.0.0.1:0")
    journal = spawn Journal()
    a = spawn Client(journal, "a")
    b = spawn Client(journal, "b")
    send a.Run(listener.Port)
    first = listener.Accept()
    send b.Run(listener.Port)
    second = listener.Accept()
    start = instant.Now
    second.Write("2".Bytes)
    WaitFor(journal, 1, start)
    first.Write("1".Bytes)
    WaitFor(journal, 2, start)
    print(journal.Lines())
    print(instant.Now - start < 2s)
}

Main() else {
    IoError e => print(e)
}
```

Case: [system/park-read-crash.kz](../corpus/system/park-read-crash.kz)
```kurz
// `Boom`, a call `Helper` makes in the chain of `Outer`'s message (U17), is let in while `Outer` waits in the poller on its read,
// and its crash takes the read's wait out of the poller and off the timers and gives both its callers `callee-crashed` (U20):
// `Caller`, whose policy prints it, and `Helper`, whose policy stops it (U25). The byte written to the connection after it
// reaches no wait whose block the crash freed, and the scheduler, which has nothing to run during the top-level code's sleep,
// finds nothing registered with the poller
actor Helper {
    pub void Poke(Napper n) {
        print(n.Boom())
    }
}

actor Napper {
    pub int Outer(Helper helper, int port) {
        stream = TcpStream.Connect("127.0.0.1:{port}") else {
            IoError e => return -1
        }

        send helper.Poke(this)
        mut buffer = Bytes()
        n = stream.Read(mut buffer, 1) else {
            IoError e => return -2
        }

        return n
    }

    pub int Boom() {
        throw "boom"
    }
}

actor Caller(Napper N, Helper H) {
    pub void Go(int port) {
        print(N.Outer(H, port))
    }

    pub string Done() => "done"
}

void | IoError Main() {
    listener = TcpListener.Bind("127.0.0.1:0")
    poker = spawn Helper() on crash stop
    napper = spawn Napper()
    c = spawn Caller(napper, poker) on crash (e) {
        match e.Reason {
            RuntimeError r => print(r.Kind)
        }

        restart
    }

    send c.Go(listener.Port)
    server = listener.Accept()
    print(c.Done())
    server.Write("x".Bytes)
    Environment.Sleep(20ms)
    print("slept")
}

Main() else {
    IoError e => print(e)
}
```

Case: [system/park-crash-deadlock.kz](../corpus/system/park-crash-deadlock.kz)
```kurz
// `Boom`'s crash takes `Outer`'s wait on its read out of the poller, which `park-read-crash.kz` holds (S10, U20). Then the restart
// of `Holder` runs its constructor, whose call of `Ask` waits on `Taker`, whose call of `Peek` waits in `Holder`'s inbox for that
// constructor, a loop that layer 3 does not see, a call the start keeps out closing it (U22, U64), its calls' bounds standing (U42):
// the top-level code's wait on `Get` finds no actor left to run, no timer pending and nothing registered with the poller, so that it
// is `deadlock`, at the line of the call kept out (U18, U22), and not a wait in the poller without end.
// U64's branch of a call kept out alone is the subject; S10, U18 (the top-level code's wait, ended at that call), U20, U22 and U42 it passes through
actor Helper {
    pub void Poke(Napper n) {
        print(n.Boom())
    }
}

actor Napper {
    pub int Outer(Helper helper, int port) {
        stream = TcpStream.Connect("127.0.0.1:{port}") else {
            IoError e => return -1
        }

        send helper.Poke(this)
        mut buffer = Bytes()
        n = stream.Read(mut buffer, 1) else {
            IoError e => return -2
        }

        return n
    }

    pub int Boom() {
        throw "boom"
    }
}

actor Caller(Napper N, Helper H) {
    pub void Go(int port) {
        print(N.Outer(H, port))
    }

    pub string Done() => "done"
}

actor Taker {
    mut Holder? h = null

    pub void Set(Holder x) {
        h = x
    }

    pub int Ask() {
        x = h
        if x != null {
            return vouch x.Peek()
        }

        return 0
    }
}

actor Holder(Taker Other) {
    int first = Other.Ask()

    pub int Peek() => first

    pub void Fail() {
        throw "holder fails"
    }

    pub int Get() => first
}

void | IoError Main() {
    listener = TcpListener.Bind("127.0.0.1:0")
    poker = spawn Helper() on crash stop
    napper = spawn Napper()
    c = spawn Caller(napper, poker) on crash (e) {
        match e.Reason {
            RuntimeError r => print(r.Kind)
        }

        restart
    }

    send c.Go(listener.Port)
    server = listener.Accept()
    print(c.Done())
    server.Write("x".Bytes)
    t = spawn Taker()
    h = spawn Holder(t)
    t.Set(h)
    send h.Fail()
    print(h.Get())
}

Main() else {
    IoError e => print(e)
}
```

Case: [system/park-read-close-windows.kz](../corpus/system/park-read-close-windows.kz)
```kurz
// `park-read-close.kz` on Windows: the read in flight ends with the closed handle's error, `ERROR_INVALID_HANDLE`, 6 (S5; section 12, issue 775, comment 7649853468, Q5)
// `Shut`, a call of the chain, is let in while `Run` waits in the poller on its read, and its `Close` shuts the socket down, whose
// event wakes the read: the read in flight ends with the closed handle's error, `ERROR_INVALID_HANDLE`, 6 (S5), at once and not at its bound of
// 5 seconds (S9), since the shutdown reaches the poller as any event does (S10). The top-level code prints both lines: its call of
// `Result`, of a chain of its own, waits in `Helper`'s inbox behind `Poke` (U17), so that the order of the lines rests on no
// order of the scheduler
actor Helper {
    mut string result = "none"

    pub void Poke(Holder h) {
        result = "shut {h.Shut()}"
    }

    pub string Result() => result
}

actor Holder {
    mut TcpStream? held = null

    pub string Run(Helper helper, int port) {
        stream = TcpStream.Connect("127.0.0.1:{port}") else {
            IoError e => return "connect {e.Kind}"
        }

        held = stream
        send helper.Poke(this)
        start = instant.Now
        mut buffer = Bytes()
        got = match stream.Read(mut buffer, 1) {
            int n => "read {n}"
            IoError e => "{e.Kind} {e.Code}"
        }

        return "{got} {instant.Now - start < 2s}"
    }

    pub int Shut() {
        s = held
        if s == null {
            return 0
        }

        s.Close() else {
            IoError e => return -e.Code
        }

        return 1
    }
}

void | IoError Main() {
    listener = TcpListener.Bind("127.0.0.1:0")
    helper = spawn Helper()
    h = spawn Holder()
    print(h.Run(helper, listener.Port))
    print(helper.Result())
}

Main() else {
    IoError e => print(e)
}
```

Case: [system/park-read-close.kz](../corpus/system/park-read-close.kz)
```kurz
// `Shut`, a call of the chain, is let in while `Run` waits in the poller on its read, and its `Close` shuts the socket down, whose
// event wakes the read: the read in flight ends with the closed handle's error, `EBADF`, 9 (S5), at once and not at its bound of
// 5 seconds (S9), since the shutdown reaches the poller as any event does (S10). The top-level code prints both lines: its call of
// `Result`, of a chain of its own, waits in `Helper`'s inbox behind `Poke` (U17), so that the order of the lines rests on no
// order of the scheduler
actor Helper {
    mut string result = "none"

    pub void Poke(Holder h) {
        result = "shut {h.Shut()}"
    }

    pub string Result() => result
}

actor Holder {
    mut TcpStream? held = null

    pub string Run(Helper helper, int port) {
        stream = TcpStream.Connect("127.0.0.1:{port}") else {
            IoError e => return "connect {e.Kind}"
        }

        held = stream
        send helper.Poke(this)
        start = instant.Now
        mut buffer = Bytes()
        got = match stream.Read(mut buffer, 1) {
            int n => "read {n}"
            IoError e => "{e.Kind} {e.Code}"
        }

        return "{got} {instant.Now - start < 2s}"
    }

    pub int Shut() {
        s = held
        if s == null {
            return 0
        }

        s.Close() else {
            IoError e => return -e.Code
        }

        return 1
    }
}

void | IoError Main() {
    listener = TcpListener.Bind("127.0.0.1:0")
    helper = spawn Helper()
    h = spawn Holder()
    print(h.Run(helper, listener.Port))
    print(helper.Result())
}

Main() else {
    IoError e => print(e)
}
```

Case: [tests/advance-read-bound.kz](../corpus/tests/advance-read-bound.kz)
```kurz
// the client's read of a connection that sends nothing waits in the poller with its bound of an hour among the runtime's timers,
// so that the `advance` of an hour passes it and the read ends with `TimedOut` and the number 11 at the scheduler's turn after it,
// in milliseconds (Y10, S10, S9); a read that blocked in the kernel would wait the hour out. The test's calls are of its chain,
// which the client's waiting activation lets in (U17), so that the loop reads "reading" once the read waits, and the `advance`
// comes after the read's bound stands among the timers
actor Client {
    mut string got = "none"

    pub void Run(int port) {
        stream = TcpStream.Connect("127.0.0.1:{port}") else {
            IoError e => {
                got = "connect {e.Kind}"
                return
            }
        }

        stream.SetReadTimeout(1h) else {
            IoError e => {
                got = "bound {e.Kind}"
                return
            }
        }

        got = "reading"
        mut buffer = Bytes()
        match stream.Read(mut buffer, 1) {
            int n => got = "read {n}"
            IoError e => got = "{e.Kind} {e.Code}"
        }
    }

    pub string Got() => got
}

test "a read's bound of an hour passes at the advance" {
    match TcpListener.Bind("127.0.0.1:0") {
        TcpListener listener => {
            c = spawn Client()
            send c.Run(listener.Port)
            match listener.Accept() {
                TcpStream server => {
                    while c.Got() != "reading" {
                        Environment.Sleep(1ms)
                    }

                    advance 1h
                    check c.Got() == "TimedOut 11"
                    server.Close() else {
                        IoError e => print(e)
                    }
                }
                IoError e => print(e)
            }
        }
        IoError e => print(e)
    }
}
```

Case: [tests/advance-read-bound-windows.kz](../corpus/tests/advance-read-bound-windows.kz)
```kurz
// `advance-read-bound.kz` on Windows: the client's read of a connection that sends nothing waits in the poller with its bound of an
// hour among the runtime's timers, so that the `advance` of an hour passes it and the read ends with `TimedOut` and the number of
// `WSAETIMEDOUT`, 10060, which the runtime of Windows gives (section 12, issue 775, comment 7659105967, Q2 at its default), at the
// scheduler's turn after it, in milliseconds (Y10, S10, S9); a read that blocked in the kernel would wait the hour out. The test's calls
// are of its chain, which the client's waiting activation lets in (U17), so that the loop reads "reading" once the read waits, and the
// `advance` comes after the read's bound stands among the timers. The value is printed before its check, so that a run where the check
// fails shows it whole
actor Client {
    mut string got = "none"

    pub void Run(int port) {
        stream = TcpStream.Connect("127.0.0.1:{port}") else {
            IoError e => {
                got = "connect {e.Kind}"
                return
            }
        }

        stream.SetReadTimeout(1h) else {
            IoError e => {
                got = "bound {e.Kind}"
                return
            }
        }

        got = "reading"
        mut buffer = Bytes()
        match stream.Read(mut buffer, 1) {
            int n => got = "read {n}"
            IoError e => got = "{e.Kind} {e.Code}"
        }
    }

    pub string Got() => got
}

test "a read's bound of an hour passes at the advance" {
    match TcpListener.Bind("127.0.0.1:0") {
        TcpListener listener => {
            c = spawn Client()
            send c.Run(listener.Port)
            match listener.Accept() {
                TcpStream server => {
                    while c.Got() != "reading" {
                        Environment.Sleep(1ms)
                    }

                    advance 1h
                    print(c.Got())
                    check c.Got() == "TimedOut 10060"
                    server.Close() else {
                        IoError e => print(e)
                    }
                }
                IoError e => print(e)
            }
        }
        IoError e => print(e)
    }
}
```

Case: [system/park-read-write.kz](../corpus/system/park-read-write.kz)
```kurz
// a read waits in the poller on a connection that sends nothing, and a write of the same connection, made by a call of the read's
// chain that the parked read lets in (U17), waits there too, for room in buffers nobody reads: each wait keeps its own direction's
// interest in the descriptor's one registration (S10), so that the write goes on as the top-level code reads and the read takes the
// byte the top-level code writes after it, at once and not at its bound of 5 seconds (S9); a registration that took the write's
// interest in place of the read's would leave the read to end `TimedOut` at that bound
actor Helper {
    pub void Poke(Duplex d, int total) {
        d.Write(total)
    }
}

actor Duplex {
    mut TcpStream? held = null
    mut string wrote = "none"
    mut string read = "none"

    pub string Connect(int port) {
        stream = TcpStream.Connect("127.0.0.1:{port}") else {
            IoError e => return "connect {e.Kind}"
        }

        held = stream
        return "connected"
    }

    pub void Read(Helper helper, int total) {
        stream = held
        if stream == null {
            return
        }

        send helper.Poke(this, total)
        mut buffer = Bytes()
        read = match stream.Read(mut buffer, 1) {
            int n => "read {n}"
            IoError e => "{e.Kind} {e.Code}"
        }
    }

    pub void Write(int total) {
        stream = held
        if stream == null {
            return
        }

        piece = "0123456789abcdef".Bytes
        mut chunk = Bytes()
        while chunk.Count < 65536 {
            chunk.AddRange(piece)
        }

        mut written = 0
        while written < total {
            stream.Write(chunk) else {
                IoError e => {
                    wrote = "{e.Kind} {e.Code}"
                    return
                }
            }

            written = written + chunk.Count
        }

        wrote = "wrote {written}"
    }

    pub string Result() => "{wrote}, {read}"
}

void | IoError Main() {
    total = 33554432
    listener = TcpListener.Bind("127.0.0.1:0")
    d = spawn Duplex()
    h = spawn Helper()
    connected = d.Connect(listener.Port)
    if connected != "connected" {
        print(connected)
        return
    }

    server = listener.Accept()
    send d.Read(h, total)
    mut got = 0
    while got < total {
        mut buffer = Bytes()
        got = got + server.Read(mut buffer, 65536)
    }

    server.Write("x".Bytes)
    print(d.Result())
}

Main() else {
    IoError e => print(e)
}
```

Case: [system/park-two-accepts.kz](../corpus/system/park-two-accepts.kz)
```kurz
// two `Accept`s of one listener wait in the poller at once, the second made by a call of the first's chain that the first lets in
// (U17), and an actor connects twice once both wait: each wait keeps its place among the descriptor's waits (S10), so that the
// connections' event wakes both and each takes a connection; a registration that took the second wait in place of the first
// would leave the first waiting without end, since `Accept` has no bound
actor Connector {
    mut TcpStream? first = null
    mut TcpStream? second = null

    pub void Go(int port) {
        a = TcpStream.Connect("127.0.0.1:{port}") else {
            IoError e => return
        }

        first = a
        b = TcpStream.Connect("127.0.0.1:{port}") else {
            IoError e => return
        }

        second = b
    }
}

actor Helper {
    pub void Poke(Gate g) {
        g.Second()
    }
}

actor Gate {
    mut TcpListener? held = null
    mut Connector? connector = null
    mut int accepted = 0

    pub int Open(Connector c) {
        listener = TcpListener.Bind("127.0.0.1:0") else {
            IoError e => return -1
        }

        held = listener
        connector = c
        return listener.Port
    }

    pub void First(Helper helper) {
        listener = held
        if listener == null {
            return
        }

        send helper.Poke(this)
        stream = listener.Accept() else {
            IoError e => return
        }

        accepted = accepted + 1
        stream.Close() else {
            IoError e => return
        }
    }

    pub void Second() {
        listener = held
        if listener == null {
            return
        }

        connecting = connector
        if connecting == null {
            return
        }

        send connecting.Go(listener.Port)
        stream = listener.Accept() else {
            IoError e => return
        }

        accepted = accepted + 1
        stream.Close() else {
            IoError e => return
        }
    }

    pub string Count() => "accepted {accepted}"
}

dialer = spawn Connector()
poker = spawn Helper()
gate = spawn Gate()
if gate.Open(dialer) < 0 {
    print("no listener")
} else {
    send gate.First(poker)
    print(gate.Count())
}
```

Case: [system/park-busy-scheduler.kz](../corpus/system/park-busy-scheduler.kz)
```kurz
// a read that waits in the poller beside an actor that never runs out of work: at each of its turns `Spinner` sends itself the
// next, so that the one thread's scheduler always has an actor to run and never waits in the poller, and it reads the poller with
// no wait every so many turns (S10), so that the connect, the `Accept` and the byte the top-level code writes each reach their
// wait; a scheduler that read the poller only once it had nothing to run would run `Spinner` without end. The end of the read
// stops `Spinner`, and the top-level code's call of `Got` waits in `Client`'s inbox behind `Run` (U17)
string Text(Bytes bytes) {
    text = string.FromUtf8(bytes) else {
        InvalidUtf8 => "?"
    }

    return text
}

actor Spinner {
    mut bool stopped = false

    pub void Spin() {
        if !stopped {
            send this.Spin()
        }
    }

    pub void Stop() {
        stopped = true
    }
}

actor Client {
    mut string got = ""

    pub void Run(int port, Spinner s) {
        stream = TcpStream.Connect("127.0.0.1:{port}") else {
            IoError e => {
                got = "connect {e.Kind}"
                send s.Stop()
                return
            }
        }

        mut buffer = Bytes()
        match stream.Read(mut buffer, 1) {
            int n => got = "read {n} {Text(buffer)}"
            IoError e => got = "read {e.Kind}"
        }

        send s.Stop()
    }

    pub string Got() => got
}

void | IoError Main() {
    listener = TcpListener.Bind("127.0.0.1:0")
    s = spawn Spinner()
    send s.Spin()
    c = spawn Client()
    send c.Run(listener.Port, s)
    server = listener.Accept()
    server.Write("x".Bytes)
    print(c.Got())
}

Main() else {
    IoError e => print(e)
}
```

Case: [system/park-file-fifo.kz](../corpus/system/park-file-fifo.kz)
```kurz
// `Reader`'s opening of a FIFO blocks until a writer opens it, and the call runs on the pool of threads for blocking calls while
// `Reader` parks (S10), so that the one thread runs `Ticker` meanwhile and the top-level code goes on to open the FIFO to write,
// which lets the opening to read end; the read of the byte parks the same way. A runtime that made the call on the thread that
// runs every actor would wait in it without end, since no writer could open the FIFO
string Text(Bytes bytes) {
    text = string.FromUtf8(bytes) else {
        InvalidUtf8 => "?"
    }

    return text
}

actor Ticker {
    pub string Tick() => "tick"
}

actor Reader {
    mut string got = ""

    pub void Read() {
        f = File.Open("park-file-fifo") else {
            IoError e => {
                got = "open {e.Kind}"
                return
            }
        }

        mut buffer = Bytes()
        match f.Read(mut buffer, 1) {
            int n => got = "read {Text(buffer)}"
            IoError e => got = "read {e.Kind}"
        }

        f.Close() else {
            IoError e => got = "close {e.Kind}"
        }
    }

    pub string Got() => got
}

void | IoError | ExitError Main() {
    if File.Exists("park-file-fifo") {
        File.Delete("park-file-fifo")
    }

    Command.New("mkfifo").Arg("park-file-fifo").Status()
    r = spawn Reader()
    t = spawn Ticker()
    send r.Read()
    print(t.Tick())
    w = File.Create("park-file-fifo")
    w.Write("x".Bytes)
    w.Close()
    print(r.Got())
    print("done")
    File.Delete("park-file-fifo")
}

Main() else {
    IoError e => print(e)
    ExitError e => print(e)
}
```

Case: [system/park-file-crash.kz](../corpus/system/park-file-crash.kz)
```kurz
// `Boom`, a call `Helper` makes in the chain of `Outer`'s message (U17), is let in while `Outer` waits on the pool of threads for
// blocking calls for its opening of a FIFO, and its crash drops the job and gives both its callers `callee-crashed` (U20): `Caller`,
// whose policy prints it, and `Helper`, whose policy stops it (U25). The opening ends once the top-level code opens the FIFO to
// write, on a thread of the pool, with no wait left to wake, and `Reader`'s read of a file on the pool after it reads its byte.
// S10 alone is the subject, the job of a call whose actor fell dropped; U17, U20 and U25 it passes through
string Text(Bytes bytes) {
    text = string.FromUtf8(bytes) else {
        InvalidUtf8 => "?"
    }

    return text
}

actor Helper {
    pub void Poke(Napper n) {
        print(n.Boom())
    }
}

actor Napper {
    pub int Outer(Helper helper) {
        send helper.Poke(this)
        f = File.Open("park-file-crash") else {
            IoError e => return -1
        }

        f.Close() else {
            IoError e => return -2
        }

        return 1
    }

    pub int Boom() {
        throw "boom"
    }
}

actor Caller(Napper N, Helper H) {
    pub void Go() {
        print(N.Outer(H))
    }

    pub string Done() => "done"
}

actor Reader {
    pub string Read() {
        f = File.Open("park-file-crash.txt") else {
            IoError e => return "open {e.Kind}"
        }

        mut buffer = Bytes()
        n = f.Read(mut buffer, 1) else {
            IoError e => return "read {e.Kind}"
        }

        return "read {n} {Text(buffer)}"
    }
}

void | IoError | ExitError Main() {
    k = File.Create("park-file-crash.txt")
    k.Write("k".Bytes)
    k.Close()
    Command.New("mkfifo").Arg("park-file-crash").Status()
    poker = spawn Helper() on crash stop
    napper = spawn Napper()
    c = spawn Caller(napper, poker) on crash (e) {
        match e.Reason {
            RuntimeError r => print(r.Kind)
        }

        restart
    }

    send c.Go()
    print(c.Done())
    w = File.Create("park-file-crash")
    w.Close()
    r = spawn Reader()
    print(r.Read())
    File.Delete("park-file-crash")
    File.Delete("park-file-crash.txt")
}

Main() else {
    IoError e => print(e)
    ExitError e => print(e)
}
```

Case: [system/read-all-crash.kz](../corpus/system/read-all-crash.kz)
```kurz
// `Boom`, a call `Helper` makes in the chain of `Outer`'s message (U17), is let in while `Outer`'s `File.ReadAll` waits on the pool
// of threads for blocking calls for its read of a FIFO, and its crash closes the descriptor that call opened, which no `File`
// holds, as it closes a handle of its heap: at the end of the read the pool still makes, once the top-level code wrote a byte to
// the FIFO and closed it (issue 808). The count of the descriptors of the process in `/proc/self/fd` while the read runs holds
// that descriptor and the FIFO's writer, and after it is read again while there are more than before the crash, 100 ms apart, at
// most 100 times, since no event of the program follows the end of a read whose caller fell. `Reader`'s whole read of a file
// before the count makes the pool's threads. Each count leaves out every descriptor whose fdinfo gives the flags `02000002`, a
// poller's (`parallel-file-crash`). S10 alone is the subject, the descriptor of a call whose actor fell closed; S6, U17, U20 and
// U25 it passes through
actor Helper {
    pub void Poke(Napper n) {
        Environment.Sleep(500ms)
        print(n.Boom())
    }
}

actor Napper {
    pub int Outer(Helper helper) {
        send helper.Poke(this)
        bytes = File.ReadAll("read-all-crash") else {
            IoError e => return -1
        }

        return bytes.Count
    }

    pub int Boom() {
        throw "boom"
    }
}

actor Caller(Napper N, Helper H) {
    pub void Go() {
        print(N.Outer(H))
    }

    pub string Done() => "done"
}

actor Reader {
    pub int Size() {
        bytes = File.ReadAll("read-all-crash.txt") else {
            IoError e => return -1
        }

        return bytes.Count
    }
}

// whether the descriptor `name` counts: an fdinfo that can be read and gives no flags `02000002`, an `epoll`'s
bool Counted(string name) {
    info = File.ReadAll("/proc/self/fdinfo/{name}") else {
        IoError => return false
    }

    text = string.FromUtf8(info) else {
        InvalidUtf8 => ""
    }

    return !text.Contains("flags:\t02000002\n")
}

// the descriptors of the process but each `epoll`
int | IoError Count() {
    mut count = 0
    for name in Directory.List("/proc/self/fd") {
        if Counted(name) {
            count = count + 1
        }
    }

    return count
}

// the descriptors more than `before`, read again 100 ms apart while there are more, at most 100 times
int | IoError Settled(int before) {
    mut more = Count() - before
    mut tries = 0
    while more > 0 && tries < 100 {
        Environment.Sleep(100ms)
        more = Count() - before
        tries = tries + 1
    }

    return more
}

void | IoError | ExitError Main() {
    File.WriteAll("read-all-crash.txt", "k".Bytes)
    Command.New("mkfifo").Arg("read-all-crash").Status()
    reader = spawn Reader()
    print(reader.Size())
    poker = spawn Helper() on crash stop
    napper = spawn Napper()
    c = spawn Caller(napper, poker) on crash (e) {
        match e.Reason {
            RuntimeError r => print(r.Kind)
        }

        restart
    }

    before = Count()
    send c.Go()
    w = File.Create("read-all-crash")
    print(c.Done())
    print("read running: {Count() - before} descriptors more")
    w.Write("x".Bytes)
    w.Close()
    print("read ended: {Settled(before)} descriptors more")
    File.Delete("read-all-crash")
    File.Delete("read-all-crash.txt")
}

Main() else {
    IoError e => print(e)
    ExitError e => print(e)
}
```

Case: [system/write-all-crash.kz](../corpus/system/write-all-crash.kz)
```kurz
// `Boom`, a call `Helper` makes in the chain of `Outer`'s message (U17), is let in while `Outer`'s `File.WriteAll` of 1 MiB waits
// on the pool of threads for blocking calls for its write to a FIFO, and its crash closes the descriptor that call opened, which
// no `File` holds, as it closes a handle of its heap: at the end of the write the pool still makes, once the top-level code read
// the whole MiB from the FIFO, and no further, since the reader's end of the input comes only with that close (issue 808). The
// count of the descriptors of the process in `/proc/self/fd` while the write runs holds that descriptor and the FIFO's reader,
// and after it is read again while there are more than before the crash, 100 ms apart, at most 100 times, since no event of the
// program follows the end of a write whose caller fell. `Reader`'s whole read of a file before the count makes the pool's threads.
// Each count leaves out every descriptor whose fdinfo gives the flags `02000002`, a poller's (`parallel-file-crash`). S10 alone
// is the subject, the descriptor of a call whose actor fell closed; S6, U17, U20 and U25 it passes through
actor Helper {
    pub void Poke(Napper n) {
        Environment.Sleep(500ms)
        print(n.Boom())
    }
}

actor Napper {
    pub int Outer(Helper helper) {
        mut big = Bytes()
        while big.Count < 1048576 {
            big.Add(byte(120))
        }

        send helper.Poke(this)
        File.WriteAll("write-all-crash", big) else {
            IoError e => return -1
        }

        return big.Count
    }

    pub int Boom() {
        throw "boom"
    }
}

actor Caller(Napper N, Helper H) {
    pub void Go() {
        print(N.Outer(H))
    }

    pub string Done() => "done"
}

actor Reader {
    pub int Size() {
        bytes = File.ReadAll("write-all-crash.txt") else {
            IoError e => return -1
        }

        return bytes.Count
    }
}

// whether the descriptor `name` counts: an fdinfo that can be read and gives no flags `02000002`, an `epoll`'s
bool Counted(string name) {
    info = File.ReadAll("/proc/self/fdinfo/{name}") else {
        IoError => return false
    }

    text = string.FromUtf8(info) else {
        InvalidUtf8 => ""
    }

    return !text.Contains("flags:\t02000002\n")
}

// the descriptors of the process but each `epoll`
int | IoError Count() {
    mut count = 0
    for name in Directory.List("/proc/self/fd") {
        if Counted(name) {
            count = count + 1
        }
    }

    return count
}

// the descriptors more than `before`, read again 100 ms apart while there are more, at most 100 times
int | IoError Settled(int before) {
    mut more = Count() - before
    mut tries = 0
    while more > 0 && tries < 100 {
        Environment.Sleep(100ms)
        more = Count() - before
        tries = tries + 1
    }

    return more
}

void | IoError | ExitError Main() {
    File.WriteAll("write-all-crash.txt", "k".Bytes)
    Command.New("mkfifo").Arg("write-all-crash").Status()
    reader = spawn Reader()
    print(reader.Size())
    poker = spawn Helper() on crash stop
    napper = spawn Napper()
    c = spawn Caller(napper, poker) on crash (e) {
        match e.Reason {
            RuntimeError r => print(r.Kind)
        }

        restart
    }

    before = Count()
    send c.Go()
    r = File.Open("write-all-crash")
    print(c.Done())
    print("write running: {Count() - before} descriptors more")
    mut drained = 0
    mut bytes = Bytes()
    mut n = 1
    while drained < 1048576 && n > 0 {
        bytes.Clear()
        n = r.Read(mut bytes, 65536)
        drained = drained + n
    }

    r.Close()
    print("drained {drained}, write ended: {Settled(before)} descriptors more")
    File.Delete("write-all-crash")
    File.Delete("write-all-crash.txt")
}

Main() else {
    IoError e => print(e)
    ExitError e => print(e)
}
```

Case: [system/connect-crash.kz](../corpus/system/connect-crash.kz)
```kurz
// `Boom`, a call `Helper` makes in the chain of `Outer`'s message (U17), is let in while `Outer`'s `TcpStream.Connect` waits in
// the poller for its connection, and its crash closes the socket that call opened, which no `TcpStream` holds, as it closes
// a handle of its heap. The connection waits since the listener accepts nothing and its queue of connections that wait is full,
// which the top-level code finds by connecting with the second form of `Connect` while none gives `TimedOut`, as
// `connect-timeout` fills it. The count of the descriptors of the process in `/proc/self/fd` while the connection waits holds
// its socket, and after the crash it is the count before. `Reader`'s whole read of a file before the count makes the pool's
// threads and the descriptor that wakes them. Each count leaves out every descriptor whose fdinfo gives the flags `02000002`, a
// poller's (`parallel-file-crash`). S10 alone is the subject, the socket of a call whose actor fell closed; S9,
// U17, U20 and U25 it passes through
actor Helper {
    pub void Poke(Napper n, int before) {
        Environment.Sleep(300ms)
        print("connect running: {More(before)} descriptors more")
        print(n.Boom())
    }
}

actor Napper {
    pub int Outer(Helper helper, int port, int before) {
        send helper.Poke(this, before)
        stream = TcpStream.Connect("127.0.0.1:{port}") else {
            IoError e => return -1
        }

        stream.Close() else {
            IoError e => return -2
        }

        return 1
    }

    pub int Boom() {
        throw "boom"
    }
}

actor Caller(Napper N, Helper H) {
    pub void Go(int port, int before) {
        print(N.Outer(H, port, before))
    }

    pub string Done() => "done"
}

actor Reader {
    pub int Size() {
        bytes = File.ReadAll("/proc/self/stat") else {
            IoError e => return -1
        }

        return bytes.Count
    }
}

// whether the descriptor `name` counts: an fdinfo that can be read and gives no flags `02000002`, an `epoll`'s
bool Counted(string name) {
    info = File.ReadAll("/proc/self/fdinfo/{name}") else {
        IoError => return false
    }

    text = string.FromUtf8(info) else {
        InvalidUtf8 => ""
    }

    return !text.Contains("flags:\t02000002\n")
}

// the descriptors of the process but each `epoll`
int | IoError Count() {
    mut count = 0
    for name in Directory.List("/proc/self/fd") {
        if Counted(name) {
            count = count + 1
        }
    }

    return count
}

// the descriptors more than `before`, -1 where the count fails
int More(int before) {
    count = Count() else {
        IoError => return -1
    }

    return count - before
}

void | IoError Main() {
    listener = TcpListener.Bind("127.0.0.1:0")
    mut held = List<TcpStream>()
    mut full = false
    while !full && held.Count < 1000 {
        match TcpStream.Connect("127.0.0.1:{listener.Port}", 100ms) {
            TcpStream s => held.Add(s)
            IoError e => {
                print(e.Kind)
                full = true
            }
        }
    }

    reader = spawn Reader()
    print(reader.Size() > 0)
    poker = spawn Helper() on crash stop
    napper = spawn Napper()
    c = spawn Caller(napper, poker) on crash (e) {
        match e.Reason {
            RuntimeError r => print(r.Kind)
        }

        restart
    }

    before = Count()
    send c.Go(listener.Port, before)
    print(c.Done())
    print("{Count() - before} descriptors more")
}

Main() else {
    IoError e => print(e)
}
```

Case: [system/park-command-fifo.kz](../corpus/system/park-command-fifo.kz)
```kurz
// `Runner` waits for a child, `cat` of a FIFO, which ends only once a writer opens the FIFO and closes it, and the wait for the
// child and its output parks `Runner` in the poller (S10), so that the one thread runs
// `Ticker` meanwhile and the top-level code goes on to write the FIFO. A runtime that waited for the child on the thread that runs
// every actor would wait without end, since nothing could open the FIFO to write
string Text(Bytes bytes) {
    text = string.FromUtf8(bytes) else {
        InvalidUtf8 => "?"
    }

    return text
}

actor Ticker {
    pub string Tick() => "tick"
}

actor Runner {
    mut string got = ""

    pub void Run() {
        match Command.New("cat").Arg("park-command-fifo").Output() {
            ProcessOutput o => got = "out {Text(o.Stdout)}"
            IoError e => got = "run {e.Kind}"
            ExitError e => got = "exit {e}"
        }
    }

    pub string Got() => got
}

void | IoError | ExitError Main() {
    Command.New("mkfifo").Arg("park-command-fifo").Status()
    r = spawn Runner()
    t = spawn Ticker()
    send r.Run()
    print(t.Tick())
    w = File.Create("park-command-fifo")
    w.Write("x".Bytes)
    w.Close()
    print(r.Got())
    File.Delete("park-command-fifo")
}

Main() else {
    IoError e => print(e)
    ExitError e => print(e)
}
```

Case: [system/park-command-status.kz](../corpus/system/park-command-status.kz)
```kurz
// `Runner` waits with no bound for a child that takes the program's three streams, so that no pipe of the child waits, `sh`
// reading a FIFO, which ends only once a writer opens the FIFO and closes it, and the wait parks `Runner` in the poller on the
// descriptor of the child's process (S10), so that the one thread runs `Ticker` meanwhile and the top-level code goes on to write
// the FIFO. A runtime that waited for such a child in `waitpid` on the thread that runs every actor would wait without end, since
// nothing could open the FIFO to write. The output holds where the system gives the descriptor of the child's process
// (`pidfd_open`, Linux 5.3 and on), and where it refuses it with `ENOSYS`, the wait then a job on the pool of threads for blocking
// calls, which leaves the one thread free (S10; the owner, 2026-11-28, issue 39, comment 7240793758); any other failure of the
// descriptor ends the wait with the system's error, where this output does not hold. S10 alone is the subject, the
// wait for a child with no pipe and no bound in the poller; S18 and U18 it passes through
void | IoError | ExitError Reads() {
    Command.New("sh").Arg("-c").Arg("cat park-command-status > /dev/null").Status()
}

actor Ticker {
    pub string Tick() => "tick"
}

actor Runner {
    mut string got = ""

    pub void Run() {
        got = "ended"
        Reads() else {
            IoError e => got = "run {e.Kind}"
            ExitError e => got = "exit {e}"
        }
    }

    pub string Got() => got
}

void | IoError | ExitError Main() {
    Command.New("mkfifo").Arg("park-command-status").Status()
    r = spawn Runner()
    t = spawn Ticker()
    send r.Run()
    print(t.Tick())
    w = File.Create("park-command-status")
    w.Write("x".Bytes)
    w.Close()
    print(r.Got())
    File.Delete("park-command-status")
}

Main() else {
    IoError e => print(e)
    ExitError e => print(e)
}
```

Case: [system/park-spawn-wait.kz](../corpus/system/park-spawn-wait.kz)
```kurz
// `Runner` spawns a child that takes the program's three streams, so that no pipe of the child waits, `sh` reading a FIFO, which
// ends only once a writer opens the FIFO and closes it, and its wait for the child with no bound parks `Runner` in the poller on
// the descriptor of the child's process (S10), so that the one thread runs `Ticker` meanwhile and the top-level code goes on to
// write the FIFO. A runtime that waited for such a child in `waitpid` on the thread that runs every actor would wait without end,
// since nothing could open the FIFO to write. The output holds where the system gives the descriptor of the child's process
// (`pidfd_open`, Linux 5.3 and on), and where it refuses it with `ENOSYS`, the wait then a job on the pool of threads for blocking
// calls, which leaves the one thread free (S10; the owner, 2026-11-28, issue 39, comment 7240793758); any other failure of the
// descriptor ends the wait with the system's error, where this output does not hold. S10 alone is the subject, the
// wait for a spawned child with no pipe and no bound in the poller; S19 and U18 it passes through
void | IoError | ExitError Reads() {
    child = Command.New("sh").Arg("-c").Arg("cat park-spawn-wait > /dev/null").Spawn()
    child.Wait()
}

actor Ticker {
    pub string Tick() => "tick"
}

actor Runner {
    mut string got = ""

    pub void Run() {
        got = "ended"
        Reads() else {
            IoError e => got = "run {e.Kind}"
            ExitError e => got = "exit {e}"
        }
    }

    pub string Got() => got
}

void | IoError | ExitError Main() {
    Command.New("mkfifo").Arg("park-spawn-wait").Status()
    r = spawn Runner()
    t = spawn Ticker()
    send r.Run()
    print(t.Tick())
    w = File.Create("park-spawn-wait")
    w.Write("x".Bytes)
    w.Close()
    print(r.Got())
    File.Delete("park-spawn-wait")
}

Main() else {
    IoError e => print(e)
    ExitError e => print(e)
}
```

Case: [system/park-command-crash.kz](../corpus/system/park-command-crash.kz)
```kurz
// `Boom`, a call `Helper` makes in the chain of `Outer`'s message (U17), is let in while `Outer` waits in the poller for a child,
// `cat` of a FIFO, and its output, and its crash takes those waits out of the poller and gives both its callers `callee-crashed`
// (U20): `Caller`, whose policy prints it, and `Helper`, whose policy stops it (U25). The child ends once the top-level code opens
// the FIFO to write, with no wait left to wake, and `Runner`'s wait for a child of its own after it gives that child's output.
// S10 alone is the subject, the waits for a child taken out of the poller at a fall; S18, U17, U20 and U25 it passes through
string Text(Bytes bytes) {
    text = string.FromUtf8(bytes) else {
        InvalidUtf8 => "?"
    }

    return text
}

actor Helper {
    pub void Poke(Napper n) {
        print(n.Boom())
    }
}

actor Napper {
    pub int Outer(Helper helper) {
        send helper.Poke(this)
        o = Command.New("cat").Arg("park-command-crash").Output() else {
            IoError e => return -1
            ExitError e => return -2
        }

        return o.Stdout.Count
    }

    pub int Boom() {
        throw "boom"
    }
}

actor Caller(Napper N, Helper H) {
    pub void Go() {
        print(N.Outer(H))
    }

    pub string Done() => "done"
}

actor Runner {
    pub string Run() {
        o = Command.New("printf").Arg("y").Output() else {
            IoError e => return "run {e.Kind}"
            ExitError e => return "exit {e}"
        }

        return "out {Text(o.Stdout)}"
    }
}

void | IoError | ExitError Main() {
    Command.New("mkfifo").Arg("park-command-crash").Status()
    poker = spawn Helper() on crash stop
    napper = spawn Napper()
    c = spawn Caller(napper, poker) on crash (e) {
        match e.Reason {
            RuntimeError r => print(r.Kind)
        }

        restart
    }

    send c.Go()
    print(c.Done())
    w = File.Create("park-command-crash")
    w.Close()
    r = spawn Runner()
    print(r.Run())
    File.Delete("park-command-crash")
}

Main() else {
    IoError e => print(e)
    ExitError e => print(e)
}
```

Case: [system/park-command-pipes.kz](../corpus/system/park-command-pipes.kz)
```kurz
// `Boom`, a call `Helper` makes in the chain of `Outer`'s message (U17), is let in while `Outer` waits in the poller for a child,
// `cat` of a FIFO, and its output, and its crash closes the two pipes the call holds to the child (S10): the count of the process's
// open descriptors, which the system lists in `/proc/self/fd`, is the same once the crash is over as before it. A crash that left the
// pipes open would leave two more. `Runner`'s wait for a child of its own and its read of a file make the poller and the pool of
// threads for blocking calls before the first count, so that neither is counted once only, and the top-level code opens the FIFO to
// write once the crash is over, so that the child ends. S10 alone is the subject, the fall of a wait for a child; S18, U17, U20 and
// U25 it passes through
string Text(Bytes bytes) {
    text = string.FromUtf8(bytes) else {
        InvalidUtf8 => "?"
    }

    return text
}

actor Helper {
    pub void Poke(Napper n) {
        print(n.Boom())
    }
}

actor Napper {
    pub int Outer(Helper helper) {
        send helper.Poke(this)
        o = Command.New("cat").Arg("park-command-pipes").Output() else {
            IoError e => return -1
            ExitError e => return -2
        }

        return o.Stdout.Count
    }

    pub int Boom() {
        throw "boom"
    }
}

actor Caller(Napper N, Helper H) {
    pub void Go() {
        print(N.Outer(H))
    }

    pub string Done() => "done"
}

actor Runner {
    pub string Run() {
        o = Command.New("printf").Arg("y").Output() else {
            IoError e => return "run {e.Kind}"
            ExitError e => return "exit {e}"
        }

        bytes = File.ReadAll("park-command-pipes.txt") else {
            IoError e => return "read {e.Kind}"
        }

        return "out {Text(o.Stdout)} {Text(bytes)}"
    }
}

void | IoError | ExitError Main() {
    k = File.Create("park-command-pipes.txt")
    k.Write("k".Bytes)
    k.Close()
    Command.New("mkfifo").Arg("park-command-pipes").Status()
    runner = spawn Runner()
    print(runner.Run())
    before = Directory.List("/proc/self/fd").Count
    poker = spawn Helper() on crash stop
    napper = spawn Napper()
    c = spawn Caller(napper, poker) on crash (e) {
        match e.Reason {
            RuntimeError r => print(r.Kind)
        }

        restart
    }

    send c.Go()
    print(c.Done())
    w = File.Create("park-command-pipes")
    w.Close()
    print(Directory.List("/proc/self/fd").Count - before)
    File.Delete("park-command-pipes")
    File.Delete("park-command-pipes.txt")
}

Main() else {
    IoError e => print(e)
    ExitError e => print(e)
}
```

No case: for a fall over a job whose end the scheduler took, which gives the job back and closes the
descriptor its opening gave (S10), since such a case rests on a margin of time that no rule fixes, the
job's end taken between a writer's opening of the file and the crash; the program stands in
`FileTests.A_fall_over_a_job_whose_end_the_scheduler_took_gives_the_job_back_at_the_fall`.

Case: [system/park-file-fork-wait.kz](../corpus/system/park-file-fork-wait.kz)
```kurz
// `Opener`'s opening of a FIFO runs on the pool of threads for blocking calls (S10) and waits for a writer, and the top-level code
// forks while it waits. The child of a `fork` drops the pool, whose threads it has none of, and the opening's wait in the child
// ends with `Other` and the number 125, `ECANCELED`, so that the child's call of `Got`, queued behind it, gets its answer; a child
// that kept the wait would wait without end, the wait counted among the registrations of the poller, which raises no `deadlock`
// (U18). The parent waits for the child, then opens the FIFO to write, so that its own opening ends. The top-level code forks once
// the opening has reached the pool, which it reads and does not wait for: it sleeps 1 ms at a time, each sleep a wait that runs
// `Opener` on the one thread the header's `// threads: 1` gives, until the process holds more descriptors past the three standard
// ones than before the `send`. The opening's hand adds the pool's `eventfd`, and the poller it is armed in where no earlier call
// made it, and queues the job before `Opener` parks, and only then does the top-level code run again; a `fork` before the hand would leave the child's
// opening waiting for a writer to the limit of the run. S10 alone is the subject, the waits on the pool in the child of a `fork`; R7
// and U18 it passes through
extern "C" {
    int fork()
    int waitpid(int pid, int* status, int options)
    int fcntl(int fd, int cmd, ...)
    void _exit(int code)
}

// The descriptors from 3 to 63 that `fcntl` finds open.
int Held() {
    mut int held = 0
    raw {
        mut int fd = 3
        while fd < 64 {
            if fcntl(fd, 1) >= 0 {
                held = held + 1
            }

            fd = fd + 1
        }
    }

    return held
}

actor Opener {
    mut string got = "none"

    pub void Open() {
        f = File.Open("park-file-fork-wait") else {
            IoError e => {
                got = "open {e.Kind} {e.Code}"
                return
            }
        }

        got = "open"
        f.Close() else {
            IoError e => got = "close {e.Kind}"
        }
    }

    pub string Got() => got
}

void | IoError | ExitError Main() {
    Command.New("mkfifo").Arg("park-file-fork-wait").Status()
    o = spawn Opener()
    before = Held()
    send o.Open()
    // to a bound of 10 seconds that no run meets
    mut int sleeps = 0
    while Held() == before && sleeps < 10000 {
        Environment.Sleep(1ms)
        sleeps = sleeps + 1
    }

    if Held() == before {
        print("no hand of the opening")
        return
    }

    mut int child = 0
    raw {
        child = fork()
    }

    // a fork that failed ends the case before the writer, so that no `waitpid` takes a pid below 0
    if child < 0 {
        print("fork failed")
        return
    }

    if child == 0 {
        print("child {o.Got()}")
        raw {
            _exit(0)
        }
    }

    raw {
        waitpid(child, null, 0)
    }

    w = File.Create("park-file-fork-wait")
    w.Close()
    print("parent {o.Got()}")
    File.Delete("park-file-fork-wait")
}

Main() else {
    IoError e => print(e)
    ExitError e => print(e)
}
```

Case: [system/park-file-fork.kz](../corpus/system/park-file-fork.kz)
```kurz
// `Filer`'s read of a file runs on the pool of threads for blocking calls (S10), so that the scheduler takes the events of the
// pool's `eventfd`. The child of a `fork` drops the pool and its `eventfd`, whose number its accepted connection then takes, and
// the child's read of that connection waits in the poller of its own: the event of the connection reaches the read, and not the
// pool the child does not have. The child writes `w` before its read, and the parent writes its byte 0.2 seconds after it reads
// `w`, so that the read waits for the byte. What this case's output holds is that the child's read gets its byte after the
// `fork`; a read whose event the pool's drain took would get it too, at its bound of 5 seconds, where the read looks at its
// descriptor once more, so that the read's end as its byte comes is a bound of time, which `FileTests` holds and this case does not
extern "C" {
    int fork()
    int waitpid(int pid, int* status, int options)
    int usleep(int microseconds)
    void _exit(int code)
}

string Text(Bytes bytes) {
    text = string.FromUtf8(bytes) else {
        InvalidUtf8 => "?"
    }

    return text
}

actor Filer {
    pub string Read() {
        f = File.Open("park-file-fork.txt") else {
            IoError e => return "open {e.Kind}"
        }

        mut buffer = Bytes()
        n = f.Read(mut buffer, 8) else {
            IoError e => return "read {e.Kind}"
        }

        f.Close() else {
            IoError e => return "close {e.Kind}"
        }

        return "file {n} {Text(buffer)}"
    }
}

void | IoError Main() {
    k = File.Create("park-file-fork.txt")
    k.Write("f".Bytes)
    k.Close()
    listener = TcpListener.Bind("127.0.0.1:0")
    port = listener.Port
    a = spawn Filer()
    print(a.Read())
    mut int child = 0
    raw {
        child = fork()
    }

    // a fork that failed ends the case before the client, so that no `waitpid` takes a pid below 0
    if child < 0 {
        print("fork failed")
        return
    }

    if child == 0 {
        conn = listener.Accept() else {
            IoError e => {
                print("child accept {e.Kind}")
                raw {
                    _exit(1)
                }

                return
            }
        }

        conn.Write("w".Bytes) else {
            IoError e => {
                print("child write {e.Kind}")
                raw {
                    _exit(1)
                }

                return
            }
        }

        mut buffer = Bytes()
        match conn.Read(mut buffer, 1) {
            int n => print("child read {Text(buffer)}")
            IoError e => print("child read {e.Kind}")
        }

        raw {
            _exit(0)
        }
    }

    stream = TcpStream.Connect("127.0.0.1:{port}")
    mut ready = Bytes()
    match stream.Read(mut ready, 1) {
        int n => print("parent got {Text(ready)}")
        IoError e => print("parent read {e.Kind}")
    }

    raw {
        usleep(200000)
    }

    stream.Write("r".Bytes)
    raw {
        waitpid(child, null, 0)
    }

    print("parent done")
    File.Delete("park-file-fork.txt")
}

Main() else {
    IoError e => print(e)
}
```

Case: [system/park-file-fork-done.kz](../corpus/system/park-file-fork-done.kz)
```kurz
// `Reader`'s opening of a FIFO runs on the pool of threads for blocking calls (S10) and waits for a writer, and `Forker`, whose
// message runs while that opening waits, holds the thread that runs every actor, which the header's `// threads: 1` makes one, from
// its start to its `fork`. The top-level code sends `Read` before it calls `Fork`, and one thread runs the ready actors first in,
// first out (U35), so that `Reader`'s message hands its opening to the pool before `Forker`'s message starts. `Forker` opens the
// FIFO to write with a call of the C library that does not block, which fails with `ENXIO` while no reader holds the FIFO open and
// is retried every 1 ms to a bound of 10 seconds that no run meets, so that it opens once the pool's thread has opened the FIFO to
// read; it writes two bytes into it and closes it, and reads the job's end with no wait of the scheduler, then forks. The opening's
// job cannot end before `Forker`'s message starts, since no other writer opens the FIFO, and no turn of the scheduler runs while
// `Forker` holds the thread, so that the job has ended and the scheduler has not taken its end at the `fork`, an order the FIFO's
// opening holds. It reads the end from the descriptors the process opened since the top-level code read the open ones before its
// `send`, so that no descriptor the process held at its start counts: in the build these are the pool's `eventfd` and the poller,
// which the hand of the job makes and arms, since the top-level code makes the FIFO with the C library's `mkfifo` and no call before
// that read makes either, and the FIFO's, which the opening makes, a detail of the build that no rule fixes. The pool's thread
// signals the `eventfd` once it has put the opening's result in the job and the job among the jobs done, so that the `eventfd` and
// the poller turn readable then and stay so while no turn of the scheduler reads them, and the FIFO holds the two bytes; every new
// descriptor readable is the job's end, read and not waited for. The child of a `fork` drops the pool and ends the waits on it, and
// the opening the parent's thread ended keeps its descriptor in the child, which then reads the FIFO through a pool of its own; a
// child that ended that wait with `Other` and the number 125, `ECANCELED`, as a job no thread of the pool ended before the `fork`,
// would print `child open Other 125`. The child's descriptor is the parent's, and the child's read of one byte fills the read buffer
// of its `File` with one read of the system, which takes the FIFO's two bytes (S3), so that it gives `f`, and the parent, which waits
// for the child, reads the end of the FIFO, which no writer holds open. S10 alone is the subject, the waits on the pool in the child
// of a `fork` whose jobs the parent's threads ended; R7, S3, U17 and U35 it passes through
extern "C" {
    int fork()
    int waitpid(int pid, int* status, int options)
    int fcntl(int fd, int cmd, ...)
    int poll(void* fds, ulong count, int timeout)
    int usleep(int microseconds)
    int open(byte* path, int mode, ...)
    long write(int fd, byte* bytes, long count)
    int close(int fd)
    int mkfifo(byte* path, int mode)
    int* __errno_location()
    void _exit(int code)
}

// The descriptors from 3 to 63 that `fcntl` finds open, one bit of the `ulong` each.
ulong Held() {
    mut ulong held = 0UL
    raw {
        mut int fd = 3
        while fd < 64 {
            if fcntl(fd, 1) >= 0 {
                held = held | 1UL << fd
            }

            fd = fd + 1
        }
    }

    return held
}

string Text(Bytes bytes) {
    text = string.FromUtf8(bytes) else {
        InvalidUtf8 => "?"
    }

    return text
}

actor Reader {
    mut string got = "none"

    pub void Read() {
        f = File.Open("park-file-fork-done") else {
            IoError e => {
                got = "open {e.Kind} {e.Code}"
                return
            }
        }

        mut buffer = Bytes()
        n = f.Read(mut buffer, 1) else {
            IoError e => {
                got = "read {e.Kind}"
                return
            }
        }

        got = "read {n}:{Text(buffer)}"
        f.Close() else {
            IoError e => got = "close {e.Kind}"
        }
    }

    pub string Got() => got
}

actor Forker {
    pub string Fork(Reader r, ulong before) {
        path = "park-file-fork-done\0"
        bytes = "fg"
        mut long written = 0
        mut int child = 0
        mut int ended = 0
        raw {
            // the FIFO opened to write and not to block (`O_WRONLY | O_NONBLOCK`, 2049), which fails with `ENXIO`, 6, while no
            // reader holds it open: retried every 1 ms, to the bound of 10 seconds of the loop on the descriptors, so that it opens
            // once the pool's thread has opened the FIFO to read; the two bytes written and the descriptor closed, so that the FIFO
            // holds them and no writer holds it open
            mut int w = open(path.Pointer, 2049)
            mut int waits = 0
            while w < 0 && *__errno_location() == 6 && waits < 10000 {
                usleep(1000)
                waits = waits + 1
                w = open(path.Pointer, 2049)
            }

            if w >= 0 {
                written = write(w, bytes.Pointer, 2)
                close(w)
            }
        }

        // an opening or a write that failed ends the case before the `fork`, an opening of `Reader`'s that still waits on the FIFO
        // dropped with the process at the end of the top-level code (U13)
        if written != 2 {
            return "no write to the FIFO"
        }

        raw {
            // each descriptor from 3 to 63 that `fcntl` finds open and `before` does not hold asked whether it is readable
            // (`POLLIN`, at once), every 1 ms, to a bound of 10 seconds that no run meets
            p = List<byte>.Allocate(8)
            mut int tries = 0
            while ended == 0 && tries < 10000 {
                mut int opened = 0
                mut int ready = 0
                mut int fd = 3
                while fd < 64 {
                    if ((before >> fd) & 1UL) == 0UL && fcntl(fd, 1) >= 0 {
                        opened = opened + 1
                        *Ptr<int>(p) = fd
                        *Ptr<int>(p + 4) = 1
                        ready = ready + poll(Ptr<void>(p), 1, 0)
                    }

                    fd = fd + 1
                }

                if opened > 0 && ready == opened {
                    ended = 1
                } else {
                    usleep(1000)
                    tries = tries + 1
                }
            }
        }

        // an opening whose job did not end within the bound ends the case before the `fork`
        if ended == 0 {
            return "no end of the opening"
        }

        raw {
            child = fork()
        }

        // a fork that failed ends the case before the wait, so that no `waitpid` takes a pid less than 0
        if child < 0 {
            return "fork failed"
        }

        if child == 0 {
            print("child {r.Got()}")
            raw {
                _exit(0)
            }
        }

        raw {
            waitpid(child, null, 0)
        }

        return "parent {r.Got()}"
    }
}

void | IoError Main() {
    name = "park-file-fork-done\0"
    mut int made = -1
    raw {
        // the FIFO made by the C library (`mkfifo`, the mode 0644, 420), a call that makes neither the pool nor the poller
        made = mkfifo(name.Pointer, 420)
    }

    // a FIFO the system did not make ends the case before the `send`, its line naming the setup that failed
    if made != 0 {
        print("no FIFO made")
        return
    }

    r = spawn Reader()
    f = spawn Forker()
    before = Held()
    send r.Read()
    print(f.Fork(r, before))
    File.Delete("park-file-fork-done")
}

Main() else {
    IoError e => print(e)
}
```

Case: [system/park-file-close.kz](../corpus/system/park-file-close.kz)

Case: [system/park-file-missing.kz](../corpus/system/park-file-missing.kz)

Case: [system/park-file-fifo-within.kz](../corpus/system/park-file-fifo-within.kz)
```kurz
// the opening of a FIFO that no writer opens waits on the pool of threads for blocking calls with no bound of its own; in sequential
// code under a `within` block it ends at the block's deadline with `call-timeout` at its line, which ends the process, the opening
// running on in the pool's thread with its result dropped, where the wait would last without end
void | IoError | ExitError Main() {
    if File.Exists("park-file-fifo-within") {
        File.Delete("park-file-fifo-within")
    }

    Command.New("mkfifo").Arg("park-file-fifo-within").Status()
    print("opening")
    within 20ms {
        f = File.Open("park-file-fifo-within")
        f.Close()
    }
}

Main() else {
    IoError e => print(e)
    ExitError e => print(e)
}
```

### S11 (decided, §12) The whole language on Windows

Windows gets the whole language: every feature that runs on Linux runs on Windows (§12, the owner,
2026-12-12, issue 775, comment 7649781445, "windows now gets the whole language, everything needs to
work on windows too", against the parts of §12 that a build for Windows refuses, the calls on files
and sockets of 2026-10-29, the monotonic clock of 2026-11-04, Q6 (a), and the log of 2026-11-05, L2).
This build of the runtime of Windows gives the calls on a file and a directory (§12, the owner, 2026-12-12, issue 775, comment
7649781445), `Environment.Exit` (S23; §12, the owner, 2026-11-11, "Build
it for Windows"), the command line, the environment and both clocks, `args`, `Environment.Args()`,
`Environment.Variable`, `timestamp.Now`, `instant.Now` and `t.Elapsed` (S13 to S15, S25; §12, the
owner, 2026-12-12, comment 7649781445), and `Environment.Sleep` (S28). A build for Windows writes a log call's line as a build
for Linux does (P6; §12, the owner, 2026-12-12, comment 7649781445). A build for any other target whose runtime lacks them says `not supported` at the
call, as the record says of a call of the program that reaches a function a target's runtime
lacks (§2, §12, the owner, 2026-10-30). The calls on a file and a directory, `File.Modified` and a loop over
a file's lines among them (S1 to S8, S15, S16, S24, S27, S29), build for Windows, and the runtime of Windows
gives them (§12, the owner, 2026-12-12, issue 775, comment 7649781445, "windows now gets the whole language,
everything needs to work on windows too"); so do the calls on a socket (S9, S10), which the runtime of Windows
makes through Winsock, a call that would block waiting for its socket in the poller of the thread that waits, by a
poll of the driver of Winsock (§6, §12, the owner, 2026-12-12, issue 775, comment 7659105967, "AFD polls, as
Tokio"), and whose bound that passed gives Windows's `WSAETIMEDOUT`, 10060, of the kind `TimedOut` (§12, the same
comment, Q2 at its default); there the lookup of a name goes to the pool of threads for blocking calls, as a call
on a file does, which a `within` and a deadline cut as on Linux (S10; §12, the owner, 2026-12-12, comment 7649781445). A case whose output names a number of Linux, the 9 of a closed handle
and of a read of a file opened to write, the 11 of a socket's bound and the numbers of a socket's errors, or that reads a file of Linux's own, `/proc/self/io`, runs on
Linux alone, its `// system:` line naming Linux (chapter 0), the bound's with a twin that runs on Windows alone with Windows's 10060; a case that calls a function of Linux's C
library through `extern "C"`, `fork` among them, is neither built nor run for Windows, whose link
refuses the name (R16); and a case of the closed handle runs on Windows alone with Windows's 6 (S5).
A `Command`'s calls build for Windows, and the runtime of Windows starts, waits for and kills a child as
Rust 1.82 does there, but where S21 sets it apart: the names of the variables compared with case (Q2), a
relative path with a separator found from `Dir` (§12, the owner, 2026-12-13, issue 775, comment
7671177079, C1, "From Dir on both"), and a NUL byte `InvalidInput` before the search *(assumed, §12,
as S21 marks it)* (S17 to S21; §12, the owner, 2026-12-12, issue 775, comment 7649853468, Q1, Q2, Q4
and Q5, for the rest); a case that starts a program of Linux, `sh`, `printf` or `mkfifo`, runs on Linux alone, its
`// system:` line naming Linux, and a case that starts a program of Windows, `cmd` or `ping`, runs on
Windows alone.
Standard input, `Stdin`, builds for Windows too, and the runtime of Windows reads it, its cases
running there as on Linux (S22; §12, the owner, 2026-12-12, issue 775, comment 7649781445).

No case: S11 states what the rules it names give a build for Windows, and their cases show it, each
run there unless its `// system:` line names Linux (chapter 0); a case names no target (record,
section 14).

### S12 (decided, §13) Grants

A package that calls the file functions of this chapter, `File` and `Directory`, needs `allow files`,
and one that calls its socket functions `allow network`. Every package on the path of calls from the
program's code to such a function needs the grant, so that no package borrows a grant through
another that has it (§13, the owner, 2026-10-30, "Every package on path"). A call without the grant
is the compile error `files-not-allowed` or `network-not-allowed` at the call. A package that reads a
variable of the environment needs `allow env` in the same way, and a read without it is `env-not-allowed`;
the command line and the clock need no grant (§13, the owner, 2026-10-30, "`allow env`, as Deno", the option that carried this sentence). A package that starts a program, by `Output()`, `Status()` or `Spawn()` of a `Command` (S17 to S19), needs `allow run` in the same way (§13, the owner, 2026-11-01, "allow run"), and a call without it is `run-not-allowed`, while `Command.New` and the members that set a command need none, since nothing runs before a call that starts; a read of standard input needs none (S22). *(assumed, §13: the id `run-not-allowed` and the members that set a command)* For a package on the
path that calls no such function itself, the error stands at its call that leads on toward the
function, a line of its own code, and names the path, as `Report -> Store.Save -> File.Write`, one
error for each such line (§13, the owner, 2026-10-30, "At its call, naming the path"). The program
itself needs neither. A call through an interface on the path counts as a call of every implementer of
`std/` and of the packages, and a call of a function value as a call of every such function whose value is
taken, while an implementer or a function of the program's own code is no path that needs the grant: a
path from a package's call ends there, and what that code calls is a path from the program's code, so
that `FileLog.Write -> Store.Save -> File.Write`, with `FileLog` the program's own logger, needs the
grant of `Store` and not of the package that called the logger, as the cost of the option set aside
reads it (§13, the owner, 2026-10-30, "Program's
own don't count"). Where several paths lead through one line, its one
error names the shortest, two of one length in the order of the source (§13, the owner, 2026-10-30, "The
shortest"). *(assumed, §13: `Directory` among the file functions; such a call counted where it never reaches
the function; of two paths of one length, the one that stands first where the two part, the call
written first in that function, or, at one call through an interface or a function value, the
implementer, or the function the function value holds, whose file comes first in the order of the file
paths (§4) and, in one file, whose line and then whose column come first)* A `send` to an actor puts the
sender's package on the path (§13, the owner, 2026-11-13, #519, comment 6847932993, Q23, "Yes
(Recommended)"): it counts as a call of the receiving actor's method on the sender's path, read when the
program is built, so that a refusal stays the compile error of its grant, `files-not-allowed`, `network-not-allowed`,
`env-not-allowed` or `run-not-allowed`, the last two by their grants (§13, the owner, 2026-10-30, "`allow env`, as
Deno", and 2026-11-01, "allow run"), and no message carries anything at run time (§13, the owner,
2026-11-13, #519, comment 6853074601, "Build time, as Rust (Recommended)").

No case: a case is a program and no package, and the program needs no grant.

### S13 (decided, §2, §12) The command line

Top-level code sees `args`, a `List<string>` of the program's arguments without its name, and
`Environment.Args()` is the list with the program's name first (§12, the owner, 2026-10-30, "Both"). Only
the top-level statements see `args`: in a function it is `unknown-name`, as a top-level variable is
(V10), and a function may name a parameter or a variable of its own `args`, while a top-level `args` of
the program's own, `List<string> args = ["a"]`, is `redeclared` (§12, the owner, 2026-10-30, "Top-level
code only"). `args = value` among the top-level statements assigns to the program's `args`, a variable
without `mut`, and is `assign-immutable`, as V8 reads `name = value` where the name is visible (§8) and
as an assignment of any parameter without `mut` is (§12, the owner, 2026-12-17, issue 39, comment
7798504137, Q1, "assign-immutable (V8)"). A lambda written among the top-level statements sees `args`, as it sees a top-level variable it
captures (V10), so that within the top-level code `args` is a visible name, and a lambda's parameter or a
block's variable named `args` there is `redeclared` (V9). `args` is declared without `mut`, so that
`args.Add("x")` is `mut-required` (M5), and each call of `Environment.Args()` makes a new list.
*(assumed, §12: the lambda, a lambda's parameter and a block's variable, `args` without `mut`, the new
list)*
An argument that is not UTF-8 ends the process with the run-time error `invalid-argument` (§12, the
owner, 2026-10-30, "Refused, as Rust"): `Environment.Args()` raises it at its call, with its place and
its trace, and `args`, made before the first statement of a top-level code that names it, with no place
and no trace, as `random-failed`; no `catch` takes the raise (O6). A top-level code names `args` where
any of its statements does, a lambda's body and a branch that never runs among them, so that a program whose only `args` stands
in a lambda never called, or in a branch never taken, ends on an argument that is not UTF-8 it never reads, where Rust's
`env::args()` panics only during the iteration over its items. `args` checks the words it holds and
not the program's name, which it does not hold, as C#'s `args`, while `Environment.Args()` checks the
name too. The program's name is the first argument as the process was started, under `kurz run` and
`kurz exec` the path of the executable in the command's place, as `cargo run` gives its program the
path in `target`. `kurz run app.kz -- a b` gives the program the words after the first `--`, a further
`--` among them, as `kurz exec "<program text>" -- a b` does, and a word after the file or the text
without `--` is a command line the command cannot read (§2, the owner, 2026-10-30, "After `--`, as
cargo"). *(assumed, §12: the id, the place of the refusal of `args` and of `Environment.Args()`, what names
`args`, the words `args` checks, the name, under `kurz run` and `kurz exec` too)*

On Windows the arguments are the words of the command line the system keeps, `GetCommandLineW` (§12,
the owner, 2026-12-12, issue 775), split by the runtime by the rules of Microsoft's C runtime, as Rust's
standard library and C#'s `Main` take them, each word's UTF-16 put in UTF-8: the first word, the
program's name, runs to a space or a tab outside quotes, a quote turning the quotes on or off and a
backslash standing for itself, so that a line that starts with a space or a tab gives an empty name; in
a word after it, a run of backslashes before a quote stands for half of them and, where they are odd,
for the quote too, a doubled quote inside quotes stands for one quote and the quotes stay on, so that
`"a""b c"` is one word, `a"b c`, a word whose quotes are open at the line's end runs to it and is kept,
empty or not, a quote that opens there among them, and spaces and tabs outside quotes part the words (§12, the
owner, 2026-12-12, pull request 776, comment 7651550433, Q1, "C runtime's rules", which turned down
the system's split, `CommandLineToArgvW`, which reads a doubled quote inside quotes and the first word
by other rules); an empty line gives the path of the program's file whole, as Rust's split gives it, where the C
runtime splits that path as a line *(assumed, §12)*. A word whose UTF-16 holds a surrogate that is not one of a pair is an argument that is
not UTF-8, as Rust refuses it (Q2 of that comment, "An error, as Rust", which turned down a lossy read
with U+FFFD), and an allocation of the split that the system refuses ends the process with
`allocation-failed` (O11; Q3 of that comment, "allocation-failed", which turned down no arguments).

No case expects `invalid-argument`: a case gives its program no argument; `ProcessTests` runs a built
program with an argument that is not UTF-8.

Case: [system/arguments.kz](../corpus/system/arguments.kz)
```kurz
print(args)
print(args.Count)
print(Environment.Args().Count)
```

Case: [system/args-parameter.kz](../corpus/system/args-parameter.kz)
```kurz
int Count(List<string> args) {
    return args.Count
}

int Local() {
    List<string> args = ["a", "b"]
    return args.Count
}

print(Count(args))
print(Local())
```

Case: [system/args-in-function.kz](../corpus/system/args-in-function.kz)
```kurz
int Count() {
    return args.Count
}

print(Count())
```

Case: [system/args-redeclared.kz](../corpus/system/args-redeclared.kz)
```kurz
List<string> args = ["a"]
print(args.Count)
```

Case: [system/args-lambda-parameter.kz](../corpus/system/args-lambda-parameter.kz)
```kurz
f = (int args) => args + 1
print(f(1))
```

Case: [system/args-block-variable.kz](../corpus/system/args-block-variable.kz)
```kurz
if true {
    List<string> args = ["a"]
    print(args.Count)
}
```

Case: [system/args-in-lambda.kz](../corpus/system/args-in-lambda.kz)
```kurz
(() => int) count = () => args.Count
print(count())
```

Case: [system/args-without-mut.kz](../corpus/system/args-without-mut.kz)
```kurz
args.Add("x")
print(args)
```

Case: [system/args-assigned.kz](../corpus/system/args-assigned.kz)
```kurz
args = ["a"]
print(args)
```

Case: [system/args-new-list.kz](../corpus/system/args-new-list.kz)
```kurz
mut all = Environment.Args()
all.Add("x")
print(all.Count)
print(Environment.Args().Count)
```

### S14 (decided, §12, §13) The environment

`Environment.Variable(name)` reads one variable of the process's environment, `string | EnvError`: a
variable that is not set is the kind `NotPresent`, and one whose value is not UTF-8 the kind
`NotUnicode` (§12, the owner, 2026-10-30, "An outcome, as Rust"). Every file sees `data EnvError(EnvKind
Kind, string Name)` and `enum EnvKind { NotPresent, NotUnicode }`, as it sees `IoError` (S1), and the
text of an `EnvError` (A3) is the words of its kind in lower case, a colon and the name,
`not present: HOME`; a name that is empty or holds `=` or a NUL byte is `NotPresent`. A file's own
declaration of `EnvError`, `EnvKind` or `Environment`, a type, a function, a variable or a parameter at
any level, is `redeclared` (V9), while a field takes the name, as H1 says of the names of hashing. A package that
reads a variable needs `allow env` (S12). *(assumed, §12: the name `Variable`, the type, its text and
the names that are `NotPresent`, a file's own `EnvError`, `EnvKind` and `Environment`)* On Windows a
variable is read from the block of the environment the system gives, `GetEnvironmentStringsW`, its
value's UTF-16 put in UTF-8, one that holds a surrogate that is not one of a pair `NotUnicode`, and
its name compares with case, as on Linux, so that a name Windows holds in another case, `Path` asked
for as `PATH`, is `NotPresent` there (§12, the owner, 2026-12-12, issue 775, comment 7649853468, Q2,
"With case, as Linux"; the surrogate: pull request 776, comment 7651550433, Q2, "An error, as Rust",
which turned down a lossy read with U+FFFD). The first entry of a name in the block is read, and an
entry whose name starts with `=`, as the system's `=C:` of a drive's directory, is named by none, since
a name that holds `=` is `NotPresent`. *(assumed, §12: the first entry of a name, and the entries whose
name starts with `=`)*

Case: [system/environment-missing.kz](../corpus/system/environment-missing.kz)
```kurz
string Read(string name) => Environment.Variable(name) else {
    EnvError e => "{e}"
}

match Environment.Variable("KURZ_CASE_NOT_SET") {
    string value => print(value)
    EnvError e => {
        print(e)
        print(e.Kind)
        print(e.Name)
    }
}
print(Read("A=B"))
```

Case: [system/environment-name-redeclared.kz](../corpus/system/environment-name-redeclared.kz)
```kurz
data EnvError(int Code)

print(1)
```

Case: [system/environment-field.kz](../corpus/system/environment-field.kz)
```kurz
// a field takes the name `EnvError`, `EnvKind` or `Environment`, a parameter of a primary constructor among them (S14)
data Failure(int EnvError, int EnvKind)
class Process(int Environment)

failure = Failure(1, 2)
print(failure.EnvError + failure.EnvKind)
print(Process(4).Environment)
```

### S15 (decided, §12) The clock and the time of a file

`timestamp.Now` is the time of the wall clock, a `timestamp` (T24), read from
`clock_gettime(CLOCK_REALTIME)` on Linux (§12, the owner, 2026-10-30, "`Timestamp.Now`, as C#") and from
`GetSystemTimePreciseAsFileTime` on Windows, whose 100 ns from 1601 become nanoseconds from 1970 *(assumed, §12: the
build's reading, as Rust's `SystemTime::now` reads it; the cost is that a program needs Windows 8 at least)*,
a build for Windows building it since the owner's answer of 2026-12-12 (§12, issue 775, comment
7649781445), and `File.Modified(path)` is the time the file at `path` was
last written, `timestamp | IoError` (§12, the owner, 2026-10-30, "`Timestamp.Now`, as C#" and
"`timestamp.Now`"). The clock goes back where the system's clock is set back; a directory gives its
time; and a time the 64 bits of a `timestamp` do not hold is an `IoError` of the kind `InvalidData`.
*(assumed, §12: the clock set back, the directory and the time out of range)* In a build for Windows
the system keeps the time of a file in units of 100 nanoseconds, its `FILETIME`, so that `File.Modified`
gives a multiple of 100 nanoseconds there, from 1677-09-21T00:12:43.145224200Z to
2262-04-11T23:47:16.854775800Z, the multiples the 64 bits hold, and `InvalidData` outside them (§12, the
owner, 2026-12-12, issue 775, comment 7649781445). A timestamp of a
program's own count is `timestamp.FromUnixSeconds(n)` or `timestamp.FromUnixMilliseconds(n)`, which
read no clock (T38).

Case: [system/clock.kz](../corpus/system/clock.kz)
```kurz
timestamp first = timestamp.Now
timestamp second = timestamp.Now
duration between = second - first
print(first + between == second)
print(first + between + 1ns == second)
```

Case: [system/file-modified.kz](../corpus/system/file-modified.kz)
```kurz
void | IoError Times() {
    File.WriteAll("stamped.txt", "x".Bytes)
    timestamp written = File.Modified("stamped.txt")
    timestamp again = File.Modified("stamped.txt")
    print(again == written)
    File.Delete("stamped.txt")
    match File.Modified("no-such-file.txt") {
        timestamp t => print(t)
        IoError e => print(e)
    }
}

Times() else {
    IoError e => print(e)
}
```

### S25 (decided, §12) The monotonic clock

`instant.Now` is a reading of the monotonic clock, an `instant` (T36), read outside a test from
`clock_gettime(CLOCK_MONOTONIC)` on Linux, which counts no time while the system is suspended, as
Rust's `Instant::now()` and .NET's `Stopwatch` read it there, and `start.Elapsed`, a `duration`,
measures the time since `start` (§12, the owner, 2026-11-04, issue 110, comment 6643368937, the
monotonic clock, Q1 (a) and Q5 (a)). In a test, `instant.Now` reads the runtime's clock, which
`advance` moves (§11, the same answer, Q7 (a)), and the real clock keeps running beneath it, so that
a reading in a test is the real one plus what `advance` added *(assumed, §11: the round's default,
not objected to)*; the reference has no rule for `advance` or for a test, so no case reads that
clock. A reading's text is its time since the clock's zero in the text of a duration (A12), and a
`data` value that holds one shows it so (§12, the same answer, Q4 (a)). On Windows `instant.Now` and
`t.Elapsed` read `QueryPerformanceCounter`, as Rust's `Instant::now()` and .NET's `Stopwatch` read it
there, which counts a time the machine was suspended, where Linux's clock counts none (§12, the owner,
2026-12-12, issue 775, comment 7649853468, Q3, "QPC, as Rust"), which reverses the answer of
2026-11-04, Q6 (a), by which both were `not supported` in a build for Windows, as `timestamp.Now` was
(§12, the same answer of 2026-11-04). Where the system of Windows refuses `QueryPerformanceCounter` or
`QueryPerformanceFrequency`, which Microsoft documents as never from Windows XP on, the process ends with
`error: allocation-failed (4096 bytes)`, the line a refused page of the clock gives on Linux *(assumed,
§12: the build's reading of Q3 of pull request 776, comment 7651550433, "allocation-failed
(Recommended)", which answers a split of the command line that fails; the size names the page of
Linux and no allocation on Windows)*. *(assumed, §12: the defaults of that round, not
objected to: `t.Elapsed` is `instant.Now - t`; two readings may be equal, since the clock need not
move between two reads; the zero is one the record does not name, on Linux the boot; and
`instant.Now` reads the runtime's one monotonic clock, which the bounds of `Connect` read too.)*
That default is the value of `t.Elapsed` and not the order of its reads: `t.Elapsed` reads its
target first and then the clock, the order C# gives a property, whose receiver is evaluated before
its getter runs, and the order of Rust's `t.elapsed()`, which evaluates `t` before it reads
`Instant::now()` *(assumed, §12: the order, which the round did not name)*.

Case: [system/monotonic-clock.kz](../corpus/system/monotonic-clock.kz)
```kurz
instant start = instant.Now
instant later = instant.Now
print(later >= start)
duration taken = start.Elapsed
print(taken >= later - start)
print(instant.Now - start >= taken)
```

Case: [system/elapsed-order.kz](../corpus/system/elapsed-order.kz)
```kurz
instant Moved() {
    instant first = instant.Now
    mut later = instant.Now
    while later == first {
        later = instant.Now
    }

    return later
}

print(Moved().Elapsed >= 0s)
```

Case: [values/text-instant.kz](../corpus/values/text-instant.kz)
```kurz
data Mark(instant At)

instant Reading(long nanoseconds) {
    long bits = nanoseconds
    raw {
        return *Ptr<instant>(&bits)
    }
}

print(Reading(0))
print(Reading(7505123456789))
print(Reading(-1))
print(Mark(Reading(1000000000)))
```

### S26 (decided, §12) A reading stays in its process

A reading in an actor's message or in a `durable` actor's state is the compile error
`instant-leaves-process`, since a reading means nothing in another process or after a restart, and a
deadline crosses as the `duration` left (§12, the owner, 2026-11-04, issue 110, comment 6643368937,
the monotonic clock, Q8 (a)) *(assumed, §12: the error's name, which the record does not give; a
reading at any depth of the message's or the state's type, and the error at the argument that
carries the message and at the declaration of the state)*.

No case: a case runs one actor and keeps no state past its run, and the compiler builds neither a
send to another actor nor a `durable` actor, so no case can hold the error, and its id stands in
this rule and not in [12-errors.md](12-errors.md), whose row comes with the case that expects it.

### S16 (decided, §12) The lines of a file

`for line in f.Lines() { }` runs its block once for each line of a file `File.Open` opened, pulling the
lines one at a time, as Rust's `BufRead::lines()` and C#'s `File.ReadLines` pull them; `line` is a
`string`. `\n` and `\r\n` end a line and are not part of it, as Rust's rule has it, where C# ends a
line at a lone `\r` too; the last line needs no line break, and a final `\n` gives no empty line after
it (§12, the owner, 2026-11-01, "Lazy, `for line in ...`",
"`f.Lines()` on an open File" and "As Rust"). A lone `\r` stays in its line, and an empty file gives no
line *(assumed, §12)*.

Case: [system/lines-read.kz](../corpus/system/lines-read.kz)
```kurz
void | IoError | InvalidUtf8 Show() {
    // `\n` and `\r\n` end a line, and the last line needs no line break
    File.WriteAll("lines-read.txt", "a\nb\r\n\r\nc".Bytes)
    f = File.Open("lines-read.txt")
    for line in f.Lines() {
        print(line)
    }

    // a lone `\r` stays in its line, and a final `\n` gives no empty line after it
    File.WriteAll("lines-read.txt", "x\ry\n".Bytes)
    g = File.Open("lines-read.txt")
    File.Delete("lines-read.txt")
    for line in g.Lines() {
        print(line.Bytes.Count)
        print(line.Contains('\r'))
    }
}

Show() else {
    IoError e => print(e)
    InvalidUtf8 u => print(u)
}
```

Case: [system/lines-empty.kz](../corpus/system/lines-empty.kz)
```kurz
int | IoError | InvalidUtf8 Count(string text) {
    File.WriteAll("lines-empty.txt", text.Bytes)
    f = File.Open("lines-empty.txt")
    File.Delete("lines-empty.txt")
    mut count = 0
    for line in f.Lines() {
        count = count + 1
    }

    return count
}

// an empty file has no line, one line break alone one empty line, and an empty line between two counts
print(Count("") else {
    IoError => -1
    InvalidUtf8 => -2
})
print(Count("\n") else {
    IoError => -1
    InvalidUtf8 => -2
})
print(Count("a\n\nb") else {
    IoError => -1
    InvalidUtf8 => -2
})
```

The `File` buffers its own reads and stays open after the loop, whether it ended, a `break` left it or
a failure ended it: the lines it did not pull stay in the `File`, so that a later `Lines()` or `Read`
goes on where the loop stopped, and a `Read` takes the buffered bytes first (§12, the owner, 2026-11-01,
"`f.Lines()` on an open File" and "Stays open, continues"). The buffer is the one every `Read` goes
through (S3), so that such a `Read` takes at most `max` of the buffered bytes first (§12, the owner,
2026-11-03, issue 39, comment 6605104107), and it holds 8 KiB, as Rust's `BufReader` (§12, the
owner, 2026-11-02).

Case: [system/lines-break-read.kz](../corpus/system/lines-break-read.kz)
```kurz
void | IoError | InvalidUtf8 Show() {
    File.WriteAll("lines-break.txt", "one\ntwo\nthree\nfour\n".Bytes)
    f = File.Open("lines-break.txt")
    File.Delete("lines-break.txt")
    for line in f.Lines() {
        print(line)
        break
    }

    // the file stays open, and a `Read` takes the bytes the loop left in its buffer first
    mut buffer = Bytes()
    print(f.Read(mut buffer, 4))
    print(string.FromUtf8(buffer).Trim())
    // a second loop goes on where the `Read` stopped
    for line in f.Lines() {
        print(line)
    }

    print(f.Read(mut buffer, 4))
}

Show() else {
    IoError e => print(e)
    InvalidUtf8 u => print(u)
}
```

`Close` gives up the bytes the buffer holds, so that a later `Lines()` or `Read` takes none of them
and gets the error of a closed file (S5; §12, the owner, 2026-11-02). A line longer than the buffer is read whole,
and one of more bytes than the largest `int` ends the process with `allocation-failed`, as a string
past it does *(assumed, §12)*. The loop keeps the `File` its collection gave when it started: an
assignment to the variable in the block changes the variable, not what the loop pulls *(proposed)*.

Case: [system/lines-keeps-its-file.kz](../corpus/system/lines-keeps-its-file.kz)
```kurz
void | IoError | InvalidUtf8 Show() {
    File.WriteAll("lines-keeps-a.txt", "a1\na2\n".Bytes)
    File.WriteAll("lines-keeps-b.txt", "b1\n".Bytes)
    mut f = File.Open("lines-keeps-a.txt")
    g = File.Open("lines-keeps-b.txt")
    File.Delete("lines-keeps-a.txt")
    File.Delete("lines-keeps-b.txt")
    // the loop keeps the `File` it started with: the assignment changes the variable, not what the loop pulls
    for line in f.Lines() {
        print(line)
        f = g
    }

    // after the loop the variable holds the other file
    for line in f.Lines() {
        print(line)
    }
}

Show() else {
    IoError e => print(e)
    InvalidUtf8 u => print(u)
}
```

A failure part-way through the read ends the loop and leaves the function through it, as a case of a
call does (O2, O3): a line that is not UTF-8 with the case `InvalidUtf8`, as `string.FromUtf8` gives it
(T15), and a failed read with an `IoError` (S1). A postfix `else` after the loop's block, on the line of
its closing brace, handles the cases it names, as after a call (O5), and the program goes on after the
loop; top-level code, which has no caller, writes it (O9) (§12, the owner, 2026-11-01, "As Rust" and
"Unwrap like a call"). The `At` of `InvalidUtf8` is the position in the line, and the line's bytes are
taken, so that a later loop goes on after them; an `IoError` in the middle of a line gives no part of it
*(assumed, §12)*, and the part read is taken as well *(proposed)*.

Case: [system/lines-invalid-utf8.kz](../corpus/system/lines-invalid-utf8.kz)
```kurz
void | IoError Show() {
    mut content = "first\nab".Bytes
    content.Add(byte(255))
    content.AddRange("\nthird\n".Bytes)
    File.WriteAll("lines-invalid.txt", content)
    f = File.Open("lines-invalid.txt")
    File.Delete("lines-invalid.txt")
    // a line that is not UTF-8 ends the loop with `InvalidUtf8`, whose `At` is the position in the line
    for line in f.Lines() {
        print(line)
    } else {
        InvalidUtf8 u => print("bad line at {u.At}")
    }

    // its bytes were taken, and the next loop goes on after them
    for line in f.Lines() {
        print(line)
    } else {
        InvalidUtf8 => print("bad line")
    }
}

Show() else {
    IoError e => print(e)
}
```

Case: [system/lines-propagate.kz](../corpus/system/lines-propagate.kz)
```kurz
// a failure of the read leaves the function through the loop, as a case of a call does
int | IoError | InvalidUtf8 Longest(File f) {
    mut longest = 0
    for line in f.Lines() {
        if line.Bytes.Count > longest {
            longest = line.Bytes.Count
        }
    }

    return longest
}

void Show(Bytes content) {
    File.WriteAll("lines-propagate.txt", content) else {
        IoError => return
    }

    f = File.Open("lines-propagate.txt") else {
        IoError => return
    }

    File.Delete("lines-propagate.txt") else {
        IoError => return
    }

    match Longest(f) {
        int n => print(n)
        IoError e => print(e)
        InvalidUtf8 u => print("not UTF-8 at {u.At}")
    }
}

Show("ab\nc\n".Bytes)
mut bad = "x\n".Bytes
bad.Add(byte(255))
Show(bad)
```

On a file `File.Create` opened, and on a closed file, the first pull gives the error the system gives a
descriptor that is not open to read, `Other` with the number 9 (S5) *(assumed, §12)*, and in a build for
Windows the error Windows gives (S2, S5).

Case: [system/lines-not-open-to-read.kz](../corpus/system/lines-not-open-to-read.kz)
```kurz
// a file created to write, and a closed one, give the system's error for a descriptor that is not open to read
void | IoError Pull(File f) {
    for line in f.Lines() {
        print(line)
    } else {
        InvalidUtf8 => print("not UTF-8")
    }
}

void | IoError Show() {
    created = File.Create("lines-created.txt")
    File.Delete("lines-created.txt")
    Pull(created) else {
        IoError e => print(e)
    }

    File.WriteAll("lines-closed.txt", "a\n".Bytes)
    closed = File.Open("lines-closed.txt")
    File.Delete("lines-closed.txt")
    closed.Close()
    Pull(closed) else {
        IoError e => print(e)
    }
}

Show() else {
    IoError e => print(e)
}
```

A case the loop can fail with that the function's return type does not list is `unlisted-case`, at the
loop's line, as for a call (O3, O9).

Case: [system/lines-unlisted.kz](../corpus/system/lines-unlisted.kz)
```kurz
// the read's `InvalidUtf8` can leave the function through the loop, and its return type does not list it
int | IoError Count(File f) {
    mut count = 0
    for line in f.Lines() {
        count = count + 1
    }

    return count
}

print(1)
```

Case: [system/lines-top-level.kz](../corpus/system/lines-top-level.kz)
```kurz
f = File.Open("lines-top-level.txt") else {
    IoError => throw
}
// top-level code has no caller: the loop's failures must be handled in an `else` after it, which this loop lacks
for line in f.Lines() {
    print(line)
}
```

`f.Lines()` stands as the collection of a `for` loop alone and has no type name: anywhere else it is
text no rule gives a meaning, `syntax` (E4) (§12, the owner, 2026-11-01, "Loop source only";
*(proposed: the id)*). An arm of the `else` that names a case the collection cannot give is
`type-mismatch` at the arm, as an arm of O5's that names no case of the call *(proposed)*, and after a
loop over a list, a range or a map, which fails with no case, every such arm is *(proposed)*. An `else` with no
arms there is `unreachable-arm` at the line of the `else`, as an `else` arm there is (§5, the owner,
2026-11-02). Two names, `for i, line in f.Lines()`, are `type-mismatch` at the loop's line, as over a
list (C6) *(proposed)*. An arm of the `else` stands after the loop: a `break` or `continue` in it
belongs to a loop around the loop, and with none it is `break-outside-loop` (C7) *(proposed)*.

Case: [system/lines-not-a-value.kz](../corpus/system/lines-not-a-value.kz)
```kurz
// `f.Lines()` stands as the collection of a `for` loop alone
void Show(File f) {
    print(f.Lines())
}

print(1)
```

Case: [system/lines-else-on-list.kz](../corpus/system/lines-else-on-list.kz)
```kurz
// an `else` after a loop takes the cases its collection can fail with: a list's has none
xs = [1, 2]
for x in xs {
    print(x)
} else {
    IoError e => print(e)
}
```

Case: [system/lines-else-empty-on-list.kz](../corpus/system/lines-else-empty-on-list.kz)
```kurz
// an `else` with no arms after a loop whose collection fails with no case: nothing can reach it
xs = [1, 2]
for x in xs {
    print(x)
} else {
}
```

Case: [system/lines-two-names.kz](../corpus/system/lines-two-names.kz)
```kurz
// two names walk the entries of a map, and a file's lines are no map
void Run(File f) {
    for i, line in f.Lines() {
        print(line)
    } else {
        IoError e => print(e)
        InvalidUtf8 u => print(u)
    }
}

print(1)
```

Case: [system/lines-break-in-arm.kz](../corpus/system/lines-break-in-arm.kz)
```kurz
// an arm of the `else` stands after the loop: its `break` belongs to a loop around the loop, and there is none
void | IoError Run(File f) {
    for line in f.Lines() {
        print(line)
    } else {
        InvalidUtf8 => break
    }
}

print(1)
```

A pull takes a lock in the `File`, so that two holders that pull lines at once each take whole lines
(§12, the owner, 2026-11-01, "Lock per pull"), and a `Read` takes it while it takes the buffered bytes
*(proposed)*.

No case: a case runs one actor, and two holders that pull at once need two.

### S17 (decided, §12) A command

`Command.New(program)` names a program to run, and the members of a `Command` set its arguments,
`Arg(x)` and `Args(list)`, its working directory, `Dir(path)`, its environment, `Env(name, value)`,
`EnvRemove(name)` and `EnvClear()`, its three streams, `Stdin(s)`, `Stdout(s)` and `Stderr(s)`, each a
value of `enum Stdio { Inherit, Piped, Null }`, its input, `Input(bytes)` or `Input(text)` (S19), and a bound on its time,
`Timeout(d)` (S20); `Output()` (S18), `Status()` (S18) and `Spawn()` (S19) run it (§12, the owner,
2026-11-01, "Chain, each step a new value"). Each member gives a new `Command` and leaves the one it was
called on as it was, so that a chain needs no `mut` and a loop writes `cmd = cmd.Arg(x)` on a `mut`
variable; where no other value holds the command a member is called on, the new command is that one
changed in place, as a write into a list's block that no other value holds (M3), so that a chain builds
into one block and a command is copied only where a program keeps it and calls a member on it again;
in `cmd = cmd.Arg(x)`, where no value but `cmd` holds the command, it changes in place, since the
assignment keeps no earlier command. The
names `Command`, `ChildProcess`, `ProcessOutput`, `ExitStatus` and `Stdio` are seen by every file, so
that a file's own declaration of one is `redeclared` (V9), as of `Environment` (S14) (§12, the owner,
2026-11-01, "Mixed: ChildProcess, ProcessOutput"), and so is `ExitError` (S18). A program that does not
start is an `IoError` (S1) whose path S21 gives. *(assumed, §12: the change in place and
its count, the answer given to a question on that answer, and `cmd = cmd.Arg(x)`; `ExitError` among the names; a command
without a text and without `==`)*

Case: [system/command-output.kz](../corpus/system/command-output.kz)
```kurz
void | IoError | ExitError | InvalidUtf8 Show() {
    out = Command.New("printf").Args(["%s-%s", "a"]).Arg("b").Output()
    print(string.FromUtf8(out.Stdout))
    print(out.Status.Code)
    print(out.Stderr.Count)
}

Show() else {
    IoError e => print(e)
    ExitError e => print(e)
    InvalidUtf8 e => print(e)
}
```

Case: [system/command-reuse.kz](../corpus/system/command-reuse.kz)
```kurz
void | IoError | ExitError | InvalidUtf8 Show() {
    base = Command.New("printf").Arg("[%s]")
    a = base.Arg("a")
    b = base.Arg("b")
    mut c = base
    c = c.Arg("x")
    print(string.FromUtf8(a.Output().Stdout))
    print(string.FromUtf8(b.Output().Stdout))
    print(string.FromUtf8(c.Output().Stdout))
    print(string.FromUtf8(base.Output().Stdout))
}

Show() else {
    IoError e => print(e)
    ExitError e => print(e)
    InvalidUtf8 e => print(e)
}
```

Case: [system/command-not-found.kz](../corpus/system/command-not-found.kz)
```kurz
match Command.New("kurz-case-no-such-program").Output() {
    ProcessOutput o => print(o.Status)
    IoError e => {
        print(e)
        print(e.Kind)
    }
    ExitError e => print(e)
}
```

Case: [system/command-redeclared.kz](../corpus/system/command-redeclared.kz)
```kurz
data Command(string Program)

print(1)
```

Case: [system/command-no-text.kz](../corpus/system/command-no-text.kz)
```kurz
base = Command.New("printf")
print(base)
```

### S18 (decided, §12) Output, status and a code other than 0

`Output()` runs the command to its end and gives `ProcessOutput | IoError | ExitError`, where `data
ProcessOutput(ExitStatus Status, Bytes Stdout, Bytes Stderr)` holds what the child wrote as bytes, which
`string.FromUtf8` (T15) turns into text (§12, the owner, 2026-11-01, "Bytes, as Rust"). A read of the child's
output that fails ends `Output()` with an `IoError` (S1) whose path is the program, once the call has closed
every pipe it holds to the child, the input's of `Input` (S19) among them, and waited for the child's end (§12, the owner, 2026-11-11, "The program" and "Close pipes,
wait"). The read's `IoError` is the call's error whatever status the child ends with, and where the command
has a bound the wait after it is held to the bound (S20) *(assumed, §12: the order of the errors and the bound
of the wait)*. A child that ends
with a code other than 0, or that a signal ends, is a case of the call, which the unwrap rule sends to
the caller unless an `else` takes it (O2, O5) (§12, the owner, 2026-11-01, "A case of the call"); that
case is `data ExitError(string Program, ProcessOutput Output)`. `ExitStatus` holds `Code`, an `int` that is 128 and
the signal's number where a signal ended the child, `Signal`, an `int?` that holds that number, and
`Success`, a `bool` (§12, the owner, 2026-11-01, "Code int + Signal int?"). `Status()` runs the command
with the program's three streams and gives `void | IoError | ExitError`; the `ExitError` of `Status()`
and of `Wait()` (S19) holds the status and two empty `Bytes`. `ExitStatus` is `data ExitStatus(int Code,
int? Signal, bool Success)`, whose text A4 gives. The text of an `ExitError` is
the words of what ended the child, a colon and the program: `exit status 3: sh`, `signal 15: sh`.
*(assumed, §12: `Status()`'s result, its streams and the output of its `ExitError` and of `Wait()`'s, `ExitStatus` as a
`data` type, the name
`ExitError`, its fields and its text, `ProcessOutput` keeping the status, `Success` where `Code` is 0 and
`Signal` is `null`)*

On Windows `Signal` is always `null`, and `Code` is the code the child's process gave, its 32 bits read
as an `int`: a child a kill ended reads `exit status 1: prog`, and one an exception ended the
exception's code, `exit status -1073741819: prog` (§12, the owner, 2026-12-12, issue 775, comment
7649853468, Q1, "Windows' own status", against Linux's code 137 and signal 9 for a kill).

Case: [system/command-output.kz](../corpus/system/command-output.kz)

Case: [system/command-output-windows.kz](../corpus/system/command-output-windows.kz)
```kurz
void | IoError | ExitError | InvalidUtf8 Show() {
    out = Command.New("cmd").Args(["/c", "echo", "a-b"]).Output()
    text = string.FromUtf8(out.Stdout)
    print(text.Trim())
    print(out.Status.Code)
    print(out.Stderr.Count)
}

Show() else {
    IoError e => print(e)
    ExitError e => print(e)
    InvalidUtf8 e => print(e)
}
```

Case: [system/command-exit-code-windows.kz](../corpus/system/command-exit-code-windows.kz)
```kurz
// the status of a child on Windows is the code its process gave, with no signal, which Windows has none of (section 12, the owner,
// 2026-12-12, issue 775, comment 7649853468, Q1, "Windows' own status")
void Show(ExitError e) {
    print(e)
    print(e.Output.Status.Code)
    print(e.Output.Status.Signal)
    print(e.Output.Status.Success)
    print("{e.Output.Stdout.Count} {e.Output.Stderr.Count}")
}

match Command.New("cmd").Args(["/c", "exit", "3"]).Output() {
    ProcessOutput o => print(o.Status)
    IoError e => print(e)
    ExitError e => Show(e)
}
```

Case: [system/command-exit-code.kz](../corpus/system/command-exit-code.kz)
```kurz
void | InvalidUtf8 Show(ExitError e) {
    print(e)
    print(e.Output.Status.Code)
    print(e.Output.Status.Signal)
    print(e.Output.Status.Success)
    print(string.FromUtf8(e.Output.Stdout))
    print(string.FromUtf8(e.Output.Stderr))
}

match Command.New("sh").Args(["-c", "printf out; printf err >&2; exit 3"]).Output() {
    ProcessOutput o => print(o.Status)
    IoError e => print(e)
    ExitError e => {
        Show(e) else {
            InvalidUtf8 u => print(u)
        }
    }
}
```

Case: [system/command-signal.kz](../corpus/system/command-signal.kz)
```kurz
match Command.New("sh").Args(["-c", "kill -TERM $$"]).Output() {
    ProcessOutput o => print(o.Status)
    IoError e => print(e)
    ExitError e => {
        print(e)
        print(e.Output.Status.Code)
        print(e.Output.Status.Signal)
        print(e.Output.Status.Success)
    }
}
```

Case: [system/command-status.kz](../corpus/system/command-status.kz)
```kurz
void | IoError | ExitError Run() {
    Command.New("true").Status()
    print("true ended")
    Command.New("false").Status()
    print("not reached")
}

Run() else {
    IoError e => print(e)
    ExitError e => {
        print(e)
        print(e.Output.Stdout.Count)
    }
}
```

Case: [system/park-command-fifo.kz](../corpus/system/park-command-fifo.kz)

Case: [system/park-command-crash.kz](../corpus/system/park-command-crash.kz)

Case: [system/park-command-pipes.kz](../corpus/system/park-command-pipes.kz)

### S19 (decided, §12) A child beside the program, and its input

`Spawn()` starts the command and gives `ChildProcess | IoError`. A `ChildProcess`'s `Stdin`, `Stdout`
and `Stderr` are each a `File?`, a stream where the command set it to `Stdio.Piped` and `null`
otherwise, which is read, written and closed as a `File` is (S3 to S5); `Wait()` waits for the child's
end and gives `void | IoError | ExitError`, `WaitWithOutput()` gives `ProcessOutput | IoError |
ExitError` as `Output()` does, `Kill()` sends it `SIGKILL` and gives `void | IoError`, and `Id` is its
process's number, an `int`. `Input(bytes)` gives the child an input that the call that waits writes
while it reads the output, so that neither side waits on a full pipe (§12, the owner, 2026-11-01, "Both
forms"). `Input` takes `Bytes` or a `string`, whose UTF-8 bytes are the input, so that a call that fits
neither is `argument-mismatch` (F13) (§12, the owner, 2026-11-11, "Bytes and string"). `Input` beside `Spawn()`, or beside a member `Stdin`, is `InvalidInput` (S1) at the call that
starts the child, so that a spawned child takes its input through `child.Stdin`, and `Status()` writes
the input and closes the child's input (§12, the owner, 2026-11-02, "`Input` beside `Spawn()` or beside
a `Stdin` member is `InvalidInput` at the start"). That `InvalidInput` has the program as its path, as a
start that fails has (S21), and the number 0, the number of an error that is not the system's (S1). An empty input is closed at once, a NUL byte in an
input is data, the bound of `Timeout(d)` holds the writing (S20), and a write of the input that fails, but for a child that
closed its input (`EPIPE`), is handled as a read that fails is (S18): every pipe the call holds to the child is closed, the child's end is waited for under the bound, and the write's `IoError`, named by the program, is the call's whatever status the child ends with, the first failure of a read or a write being the one that stays. A write that gets `EPIPE` gives no error: the
program's end of the input is closed and the rest of the input dropped, and the call reads the output and
waits as before. The command holds the input as a `string`, each byte of 128 or more as two bytes, so that
an input of N bytes takes up to 2N, the `string` form copying the text's bytes first, and the call that
writes decodes it, piece by piece, into a buffer of 64 KiB that it writes from. `Status()` with a `Stdout` set to `Stdio.Piped`
closes the program's end of that pipe at once, so that a child that writes there is ended by `SIGPIPE`
(S21) and the call gives an `ExitError` (§12, the owner, 2026-11-02, "`Status()` with a piped Stdout
closes the program's end of that pipe at once"). A second wait of either kind after a first that waited for
the child gives the status the first gave, and a wait after a `WaitWithOutput()` whose read failed waits
for the child; `WaitWithOutput()` reads each pipe from where the program stopped, a pipe read to its
end or closed giving empty `Bytes`; `Kill()` on a child that ended or was waited for gives `void` and
sends no signal; a child let go of without a `Wait()` is neither waited for nor killed, and a pipe's `File`
outlives it, a holder of its own (S5). `Id` stays the number after the wait; `Kill()`'s `IoError` has the
program as its path; a `ChildProcess` has no text and no `==`; and a later wait after a wait that gave
`TimedOut` gives `TimedOut` again (S20). A copy of a `ChildProcess` holds the one child; `Wait()` and `WaitWithOutput()`
close a piped `Stdin` before they wait; and a pipe's `File` has the program as its path (§12, the owner,
2026-11-11, "All three as built"). `WaitWithOutput()` whose read of a pipe fails gives that `IoError`, with
the program as its path, at once and waits for no child, so that a later `Wait()` or `Kill()` still reaches
it (§12, the owner, 2026-11-11, "Error, no wait"). A `WaitWithOutput()` that gives an `IoError`, the failed read's or
`TimedOut`, gives every byte it read of a pipe back to that pipe's `File`, before the rest of the pipe, so that a later read sees the
output whole (§12, the owner, 2026-11-12, issue 174, (a)), the bytes the `File` read ahead before those the call read, and a later `WaitWithOutput()` reads the pipe
whose read failed again, from where the program stopped, since the failed call left it open. A `WaitWithOutput()` never waits on the lock of a pipe's reader: it reads each pipe whose lock it took and tries the others again at each wake of its poll, so that `Timeout(d)` bounds the whole call and a pipe that another holder reads is read by that holder until it lets go (§12, the owner, 2026-11-12, issue 174, comment 6821985043, "Try the lock inside the poll"). Once the child ended and the pipes whose lock the call took are read to their ends, the call gives the child's status, with a bound and without one: a pipe whose lock another holder holds keeps its bytes for that holder, the call's result lacks them, and the call does not wait on that lock (§12, the owner, 2026-11-12, issue 174, comment 6825493833, "Child's end decides"). *(assumed, §12:
the results of `Wait()`, `WaitWithOutput()` and `Kill()`, the signal, the later waits, `Kill()` after the
end, the child let go of, `Id`'s type, a pipe's `File` after the child, `Id` after the wait, `Kill()`'s
error, no text and no `==`, the wait after a bound, `Status()` writing the input under `poll`, an empty input closed
at once, a NUL byte in an input, the bound over the writing, a write that fails, a write that gets `EPIPE`, the input held as a `string`
and its buffer, the order of the bytes a failed `WaitWithOutput()` gives back, the build's costs of the give-back, which a wait that succeeds pays too (every `File` handle 8 bytes wider, 64 bytes, for the room of its reader's buffer, and the whole output a failed call gathered, of any size, held in the `File`'s buffer until the program reads it, where the build before freed it), the build's readings of the answer of comment 6821985043 (the next wake within 4 ms while another holder holds a lock; each lock the call took held from its read of the bytes the `File` read ahead until they are taken or given back, so that a read through that `File` on another thread waits for the call, its thread held as behind a fill's lock (S16), the cost that stays; the bytes read ahead read once the lock is taken, before what the pipe still gives; the lock tried by a helper of the compiler's that the runtime calls as a C function (R17), the runtime's code reaching it through none of R19's types; and each wake trying the output's lock before the error's), the build's reading of item 6 of the round of pull request 509 (the call in flight on each pipe's `File` from before its poll until it let go of the lock, as a read is (S5), so that a `Close` through another holder meanwhile marks the `File` and leaves its descriptor open to the call), the build's readings of the answer "Child's end decides" of 2026-11-12, issue 174, comment 6825493833 (the child's end seen through the descriptor of its process the call opens with a bound or without one (S10, §12, issue 661, Q14 (a)), and, where the system refuses that descriptor to a call with no bound, by a look at the child at each wake while a lock is held elsewhere (`waitid`, which leaves the child to be waited for), so that such a call works where the system refuses one, as before that answer, Q14 (a) retiring "a call with no bound opens no descriptor"; a look a signal interrupts (`EINTR`) tried again at the next wake, as a look that finds the child running is, and a look the system refuses with any other error ending the call with the system's error at once, with the program as its path, the child left to a later `Wait()` or `Kill()` and the bytes read given back, as for a read that failed; and a lock still held elsewhere tried once more at the wake that follows the child's end, and then no more, while a call that a refused look ended tries no lock again, since it has ended), the later read of a pipe whose read failed, the path and
the number of the `InvalidInput` of an `Input` beside `Spawn()` or a `Stdin`, and a piped `Stderr` under `Status()` closed as a piped `Stdout` is)*

On Windows `Kill()` ends the child with `TerminateProcess` and the exit code 1, as Rust 1.82's `kill`
ends one there (§12, the owner, 2026-12-12, issue 775, comment 7649853468, Q1, "Windows' own status",
against `SIGKILL`'s code 137 and signal 9); the refusal the system gives a child that ended,
`ERROR_ACCESS_DENIED` where a look at the process does not fail, gives `void`, as Rust 1.82's `kill`
reads it, and `Id` is the number Windows gives the process, as Rust 1.82's `id` gives it *(assumed, §12:
`Kill()` after the end and `Id`, the readings section 12 holds for Linux, as Rust gives them on
Windows)*; and a call waits on the child's process and on reads of
its pipes that run beside it, inside a message on the pool of threads for blocking calls (S10), so that
a child holds a thread of the pool while an actor waits for it, and a child an actor that fell waited
for holds it to the child's end *(assumed, §12: the wait on the pool and the thread a fallen actor's
child holds)*.

Case: [system/spawn-kill-windows.kz](../corpus/system/spawn-kill-windows.kz)
```kurz
// a kill ends the child's process with the exit code 1, as Rust's `kill` ends one on Windows, and the wait after it reads that code
// with no signal (section 12, the owner, 2026-12-12, issue 775, comment 7649853468, Q1, "Windows' own status")
void | IoError | ExitError Run() {
    child = Command.New("ping").Args(["-n", "30", "127.0.0.1"]).Stdout(Stdio.Null).Spawn()
    child.Kill()
    child.Wait()
    print("not reached")
}

Run() else {
    IoError e => print(e)
    ExitError e => {
        print(e)
        print(e.Output.Status.Code)
        print(e.Output.Status.Signal)
    }
}
```

Case: [system/park-command-status-windows.kz](../corpus/system/park-command-status-windows.kz)
```kurz
// `Runner` waits for a child inside a message, a wait the runtime of Windows hands to the pool of threads for blocking calls as a job
// that waits on the child's process (S10); the output does not tell the hand-off from a wait on the one thread, and the case runs it
void | IoError | ExitError Runs() {
    Command.New("cmd").Args(["/c", "exit", "0"]).Status()
}

actor Ticker {
    pub string Tick() => "tick"
}

actor Runner {
    mut string got = ""

    pub void Run() {
        got = "ended"
        Runs() else {
            IoError e => got = "run {e.Kind}"
            ExitError e => got = "exit {e}"
        }
    }

    pub string Got() => got
}

r = spawn Runner()
t = spawn Ticker()
send r.Run()
print(t.Tick())
print(r.Got())
```

Case: [system/spawn-pipes.kz](../corpus/system/spawn-pipes.kz)
```kurz
void | IoError | ExitError | InvalidUtf8 Run() {
    child = Command.New("cat").Stdin(Stdio.Piped).Stdout(Stdio.Piped).Spawn()
    print(child.Id > 0)
    match child.Stdout {
        File => print("stdout piped")
        null => print("no stdout")
    }
    match child.Stderr {
        File => print("stderr piped")
        null => print("no stderr")
    }
    match child.Stdin {
        File input => {
            input.Write("piped".Bytes)
            input.Close()
        }
        null => print("no input")
    }
    out = child.WaitWithOutput()
    print(string.FromUtf8(out.Stdout))
}

Run() else {
    IoError e => print(e)
    ExitError e => print(e)
    InvalidUtf8 e => print(e)
}
```

Case: [system/spawn-kill.kz](../corpus/system/spawn-kill.kz)
```kurz
void | IoError | ExitError Run() {
    child = Command.New("sleep").Arg("10").Spawn()
    child.Kill()
    child.Wait()
    print("not reached")
}

Run() else {
    IoError e => print(e)
    ExitError e => {
        print(e)
        print(e.Output.Status.Code)
        print(e.Output.Status.Signal)
    }
}
```

Case: [system/command-input.kz](../corpus/system/command-input.kz)
```kurz
void | IoError | ExitError | InvalidUtf8 Run() {
    small = Command.New("cat").Input("hi").Output()
    print(string.FromUtf8(small.Stdout))
    accented = Command.New("cat").Input("é").Output()
    print(accented.Stdout.Count)
    mut big = Bytes()
    while big.Count < 1048576 {
        big.Add(120)
    }

    echoed = Command.New("cat").Input(big).Output()
    print(echoed.Stdout.Count)
}

Run() else {
    IoError e => print(e)
    ExitError e => print(e)
    InvalidUtf8 e => print(e)
}
```

Case: [system/command-input-stdin.kz](../corpus/system/command-input-stdin.kz)
```kurz
Command.New("cat").Input("x").Stdin(Stdio.Null).Status() else {
    IoError e => print(e)
    ExitError e => print(e)
}
```

Case: [system/command-input-mismatch.kz](../corpus/system/command-input-mismatch.kz)
```kurz
c = Command.New("cat").Input(1)
```

Case: [system/spawn-input.kz](../corpus/system/spawn-input.kz)
```kurz
match Command.New("cat").Input("hi".Bytes).Spawn() {
    ChildProcess c => print(c.Id > 0)
    IoError e => print(e)
}

match Command.New("cat").Stdin(Stdio.Piped).Input("hi".Bytes).Output() {
    ProcessOutput o => print(o.Status)
    IoError e => print(e)
    ExitError e => print(e)
}
```

Case: [system/status-piped.kz](../corpus/system/status-piped.kz)
```kurz
Command.New("yes").Stdout(Stdio.Piped).Status() else {
    IoError e => print(e)
    ExitError e => print(e)
}
```

Case: [system/status-input.kz](../corpus/system/status-input.kz)
```kurz
Command.New("cat").Input("hi\n".Bytes).Status() else {
    IoError e => print(e)
    ExitError e => print(e)
}
```

### S20 (decided, §12) A bound on a child's time

`Timeout(d)`, a `duration`, bounds the run from its start: when it has passed, the call that waits
kills the child, waits for its end and gives an `IoError` of the kind `TimedOut` (S1) whose path is the
program, `timed out: sleep`; without it a call waits without a bound (§12, the owner, 2026-11-01,
"Optional .Timeout(d)"). The kill is `SIGKILL` and reaches the child alone, so that a process the child
started lives on, and the call stops reading the pipes at the bound; a bound of 0 or below has passed at
the start, so that the child is killed at once and the call gives `TimedOut`; and a child that ended before
the bound gives its own status under `Output()` and `Status()` as under `Spawn()`, with what the call read,
where a process it left behind still holds a pipe (§12, the owner, 2026-11-11, "All four as built" and
"Child's end decides"). Under `Spawn()` the bound is
held by `Wait()` and `WaitWithOutput()`, so that a read of the child's pipe before them and a child let go
of are not bounded. Under `Output()` and `Status()`, after a read of the output or a write of the input that failed (S18,
S19), the wait is held to the bound, and when it passes the child is killed and that `IoError` stays the
call's error; a `WaitWithOutput()` whose read fails waits for no child (S19) and kills none at the bound, as
before it. Where the system refuses
`pidfd_open`, through which a call waits for the child's end, a call whose command has a bound fails: `Output()` and
`Status()` kill the child, wait for its end and give the system's error at once, with the program as its path (S1 gives its
kind and number). A wait on a spawned child under a bound kills no child: it gives that error at once and leaves the child to a later `Wait()` or `Kill()`, as a read that failed leaves it. *(assumed, §12: the bound under `Spawn()`, the bound after a failed
read or write, no kill at the bound after a `WaitWithOutput()` whose read failed, and a refused `pidfd_open`)* A wait for a
child under a `within` block or a message's chain deadline (U37, U38) ends at that deadline where it comes before the bound,
a run with no bound among them: under `Output()`, `Status()`, `Wait()` and `WaitWithOutput()` the child is killed and waited
for, as at the bound, and the call raises `call-timeout` at its line, never an `IoError` (§6, the owner, 2026-12-11, issue
750, comment 7624109333, Q1, "call-timeout, stopped", Q2, "Every within", and Q3, "Return; kill the child", as Go's
`exec.CommandContext` kills it). The kill reaches the child the cut wait was for alone, as built (§6, the owner,
2026-12-12, issue 39, comment 7649733269, Q1, "Waited child only (Recommended)", against the child's process group, at the
cost of a call at each spawn, and against every child the block started, at the cost of a list for each block): it needs
no call at a spawn, and its cost is that a child the block started and did not wait for, and the processes a killed child
started, outlive the block *(assumed in §6: the killed child's status kept for a
`Wait()` of a spawned child after the kill)*. Where the system refuses `pidfd_open` to a wait with no bound of its own, which
then waits on the pool of threads for blocking calls (S10), the deadline cuts that wait too, and the call and the pool's job
claim the child under the pool's mutex: where the call claims it first, the job makes no wait, and the call kills the child
and reaps it on its own thread; where the job marked its wait first, its `waitid` leaving the child unreaped, the call kills
the child under that mutex, the job reaps it under the same mutex, and the call waits for the job's end; and where the job
reaped a child that ended first, no kill is made. So no kill reaches a number a reap freed for another process, and no
wait of the pool reaches a child the call reaped; in each case the call raises `call-timeout` at its line, and the status
the reap gives, the killed child's or that of a child that ended first, is the child's for a `Wait()` after it, as where
`pidfd_open` serves *(assumed in §6: as built, taken at its lean by the instruction of comment 7543506745 through the
reading of issue 39, comment 7635109698, 22, 40, 41 and 43, and the reading of comment 7643843071, 30 and 106)*.
On Windows the kill at the bound and at a cut deadline is `TerminateProcess` with the exit code 1 (S19;
§12, the owner, 2026-12-12, issue 775, comment 7649853468, Q1), and it reaches the child alone too.

Case: [system/command-timeout-windows.kz](../corpus/system/command-timeout-windows.kz)
```kurz
void | IoError | ExitError Run() {
    Command.New("ping").Args(["-n", "30", "127.0.0.1"]).Stdout(Stdio.Null).Timeout(100ms).Status()
    print("not reached")
}

Run() else {
    IoError e => {
        print(e)
        print(e.Kind)
    }
    ExitError e => print(e)
}
```

Case: [system/command-timeout.kz](../corpus/system/command-timeout.kz)
```kurz
void | IoError | ExitError Run() {
    Command.New("sleep").Arg("10").Timeout(100ms).Status()
    print("not reached")
}

Run() else {
    IoError e => {
        print(e)
        print(e.Kind)
    }
    ExitError e => print(e)
}
```

Case: [system/command-within.kz](../corpus/system/command-within.kz)
```kurz
// a run of a child with no bound of its own, in sequential code under a `within` block, ends at the block's deadline: the child is
// killed, as at a bound of its own, and the call raises `call-timeout` at its line, which ends the process, and gives no `IoError`,
// where the run would last the child's 10 seconds
void | IoError | ExitError Main() {
    print("running")
    within 20ms {
        Command.New("sleep").Arg("10").Status()
        print("not reached")
    }
}

Main() else {
    IoError e => print(e)
    ExitError e => print(e)
}
```

### S21 (assumed, §12) How a child starts

There is no shell: each argument reaches the program as it is written, and a program that wants a shell
runs `sh -c`. A program named without a `/` is looked up in the `PATH` the child gets, and in the
system's default path where it gets none; an empty program is `NotFound` (S1) at the call that starts
it, with the empty path; a program named with a `/` but not from the root is found from the directory
`Dir` names. A child inherits the program's environment, which `Env`, `EnvRemove` and `EnvClear` change,
and runs in the program's working directory unless `Dir` names another; the members apply in the order
they were called, the later one winning, so that `EnvClear()` drops what an earlier `Env` set and a
second `Dir` replaces the first. It gets back the default action of `SIGPIPE`, which the
runtime sets to ignored at its start (§6), and no descriptor but its three streams. `Output()` pipes the
child's output and error and gives it an input at its end; `Status()` and `Spawn()` give it the
program's three streams; a member `Stdin`, `Stdout` or `Stderr` changes that, and `Input` gives the
child its input (S19); `Output()` gives empty `Bytes` for a stream set to `Stdio.Inherit` or `Stdio.Null`.
A call that waits for a child parks its actor, the root actor in a program that declares none (S10),
while the wait runs on the pool of threads for blocking calls, as a call on a file does (S10). A start that fails is an
`IoError` (S1) whose path is the program, or the directory where that is what does not exist, and never
an argument, the input or the output. A NUL byte in the program, an argument, any directory `Dir` was given,
one a later `Dir` replaced among them, or a name or a value of the environment the child gets is
`InvalidInput` with the number 0 at the call that starts the child, and a variable `EnvRemove` or `EnvClear`
took away is none the child gets (§12, the owner, 2026-11-11, "Rust's split").

On Windows the child starts through `CreateProcessW` as Rust 1.82 starts one there (§12, the owner,
2026-12-12, issue 775, comment 7649853468, Q4, "As Rust, hardened", against `CreateProcessW` given the
words as they are): the command line holds the program's name between quotes and each argument quoted
by the rules of Microsoft's C runtime, which a child that splits its line by those rules reads back as it
was given; a program named without a `/` or a `\` is looked for, `.exe` added where its name holds no
`.`, in the directories of the `PATH` the child gets where a member changed the environment, then in the
directory of the program's own file, the system's directory, the directory of Windows and the directories
of the program's `PATH`, and never in the working directory; a program named with a separator is that
path, found from the directory `Dir` names, as on Linux (§12, the owner, 2026-12-13,
issue 775, comment 7671177079, C1, "From Dir on both", against the program's working directory, where Rust 1.82
reads it), and given `.exe` where that file is there; a name that ends in a
separator is `InvalidInput` with the number 0, and so is a name that holds a drive, an ASCII letter and
its colon, and no separator, `C:x`, which Rust 1.82 looks for in the current directory of its drive, a
directory the search of a name never reaches *(decided, §12: the owner, 2026-12-15, issue 39, comment
7731846267, "Refuse it (Recommended)", at the cost that a program Rust starts is refused)*; and a script of `cmd`, a path that ends in `.bat` or
`.cmd`, runs through the system's `cmd.exe`, each argument quoted as Rust quotes one for `cmd`, an
argument that holds a carriage return or a line feed, which `cmd` would read as the line's end, being
`InvalidInput` with the number 0 before the start, once the program is looked up: a NUL byte and an
`Input` beside a `Stdin` or `Spawn()` are refused first, then an empty program is `InvalidInput` with the
number 0, as Rust 1.82's `resolve_exe` gives it, a name that ends in a separator or holds a drive and no separator `InvalidInput`, a name with no separator is looked for and `NotFound` where no file
is found, and then a script's arguments are read, so that the argument of a script named by a path is
refused whether its file is there or not *(assumed, §12: the order, Rust 1.82's `spawn` but for the NUL
byte)*. The names of the environment's variables compare with
case, as on Linux (Q2, "With case, as Linux", against Windows's own compare without case), so that
`EnvRemove("path")` takes away no `Path`; the block the child gets is sorted by name without case, as
Rust's is, a variable a member set coming before one of the program's whose name differs in case alone,
so that the child, which reads its variables without case, reads what the command set, and the `PATH`
of the search is read the same way *(assumed, §12: the order of two names that differ in case alone, the
`PATH` the search reads, the `.exe` a path with a separator is given where that file is there and the
`InvalidInput` of a name that ends in a separator and of an empty program, errors of the runtime with
the number 0 that no code of Windows gives, which Q5's map of the codes of Windows does not reach, where
a build for Linux gives `NotFound` as `execvp` does, each as Rust 1.82's `resolve_exe` does, and the path found
from `Dir` as Rust 1.82's `PathBuf::push` joins them: a path
with a prefix as Rust 1.82's `parse_prefix` reads it, a drive, an ASCII letter and its colon, `C:x\y`
among them, two separators and two names, neither empty, or `\\.\` or `\\?\` and the name after it,
empty or not (issue 820), as it stands, one from the root with no prefix, `\x` or `\\x`, on the prefix of
`Dir` as Rust 1.82's `parse_prefix` reads it, a letter and its colon, two separators and two names that
are not empty, `\\.\` and the name after it, `\\?\UNC\` and the two names after it, `\\?\`, a letter and
its colon, or `\\?\` and the name after it, or as it stands where `Dir` has none, and any other after `Dir`,
with a `\` between them where `Dir` ends in no separator and is no drive alone, a letter and its colon,
but under a `Dir` that starts with `\\?\`, where Windows reads each unit as it stands, a path with no
prefix as the branch of `PathBuf::push` for a verbatim prefix joins them, and so a directory of the search
that starts with `\\?\` (issue 815): the prefix of `Dir`, then its components, split at a `\` alone, its
`.` and `..` kept and an empty one dropped, then the path's, split at a `/` or a `\`, an empty one and a
`.` dropped, a root taking the join back to the prefix of `Dir` and a root after it, and a `..` taking
off the last component where that is a name, else dropped, a `\` written before each component, and
after the prefix where a root stands with no component after it, the path given `.exe` after its own
text before that join where it does not end in `.exe` and the file with it is there, as Rust 1.82's
`append_suffix` writes it on the program's path, so that a last `.` or `..` is read with it as the name
`..exe` or `...exe` (the reading of pull request 826's round, entry 92), and a path whose join, after the `.` and `..` it drops, passes the 32768 units the runtime
holds for it `NotFound`, as a candidate of the search that does not fit is not found, where Rust 1.82's
`PathBuf::push` has no bound)*. Each stream the
child gets is a pipe the program reads or writes, the
device `\\.\NUL` or the program's own stream, made inheritable for the start, which takes every
inheritable handle, under a lock of the process, so that two starts at one time hand each child its own
streams alone *(assumed, §12: the streams a child gets as Rust 1.82 gives them, a reading of Q4's "As
Rust")*. Every kind of these calls' failures is the kind of S1 for the code of Windows (Q5,
"Same kinds, Windows code").

Case: [system/command-not-found.kz](../corpus/system/command-not-found.kz)

Case: [system/command-empty-windows.kz](../corpus/system/command-empty-windows.kz)
```kurz
// an empty program on Windows: `InvalidInput` with the number 0 and the empty path, before any call of the system, as Rust 1.82's
// `resolve_exe` refuses one there, "program path has no file name", where a build for Linux gives `NotFound`
Command.New("").Status() else {
    IoError e => print("{e.Kind} {e.Code} [{e.Path}]")
    ExitError e => print(e)
}
```

Case: [system/command-env-windows.kz](../corpus/system/command-env-windows.kz)
```kurz
// a variable a member sets reaches the child, one a member takes away does not, and the names of the members compare with case, so
// that `EnvRemove("kurz_case_kept")` takes away no `KURZ_CASE_KEPT`, as on Linux (section 12, the owner, 2026-12-12, issue 775,
// comment 7649853468, Q2, "With case, as Linux"); `cmd` writes the name of a variable it does not find as it was given
string | IoError | ExitError | InvalidUtf8 Echo(Command c) {
    out = c.Output()
    text = string.FromUtf8(out.Stdout)
    return text.Trim()
}

void | IoError | ExitError | InvalidUtf8 Show() {
    print(Echo(Command.New("cmd").Args(["/c", "echo", "%KURZ_CASE%"]).Env("KURZ_CASE", "v")))
    print(Echo(Command.New("cmd").Args(["/c", "echo", "%KURZ_CASE_GONE%"]).Env("KURZ_CASE_GONE", "1").EnvRemove("KURZ_CASE_GONE")))
    print(Echo(Command.New("cmd").Args(["/c", "echo", "%KURZ_CASE_KEPT%"]).Env("KURZ_CASE_KEPT", "1").EnvRemove("kurz_case_kept")))
}

Show() else {
    IoError e => print(e)
    ExitError e => print(e)
    InvalidUtf8 e => print(e)
}
```

Case: [system/command-batch-windows.kz](../corpus/system/command-batch-windows.kz)
```kurz
// an argument of a script of `cmd` that holds a line feed, which would cut the line `cmd` reads, is refused before any start, as
// Rust's `make_bat_command_line` refuses it (section 12, the owner, 2026-12-12, issue 775, comment 7649853468, Q4, "As Rust,
// hardened"); the script's file need not be there
match Command.New(".\\kurz-case.bat").Arg("a\nb").Output() {
    ProcessOutput o => print(o.Status)
    IoError e => {
        print(e)
        print(e.Code)
    }
    ExitError e => print(e)
}
```

Case: [system/command-env-dir.kz](../corpus/system/command-env-dir.kz)
```kurz
void | IoError | ExitError | InvalidUtf8 Run() {
    Directory.Create("command-dir")
    script = "printf '%s|%s|%s' \"$KURZ_CASE_A\" \"$KURZ_CASE_B\" \"$(basename \"$(pwd -P)\")\""
    out = Command.New("sh").Args(["-c", script]).Env("KURZ_CASE_A", "1").Env("KURZ_CASE_B", "2").EnvRemove("KURZ_CASE_B").Dir("command-dir").Output()
    print(string.FromUtf8(out.Stdout))
    Directory.Delete("command-dir")
}

Run() else {
    IoError e => print(e)
    ExitError e => print(e)
    InvalidUtf8 e => print(e)
}
```

Case: [system/command-words.kz](../corpus/system/command-words.kz)
```kurz
void | IoError | ExitError | InvalidUtf8 Run() {
    words = Command.New("printf").Args(["%s", "$HOME *"]).Output()
    print(string.FromUtf8(words.Stdout))
}

Run() else {
    IoError e => print(e)
    ExitError e => print(e)
    InvalidUtf8 e => print(e)
}
```

Case: [system/command-nul.kz](../corpus/system/command-nul.kz)
```kurz
match Command.New("printf").Arg("a\0b").Output() {
    ProcessOutput o => print(o.Status)
    IoError e => {
        print(e)
        print(e.Code)
    }
    ExitError e => print(e)
}
```

Case: [system/command-nul-replaced.kz](../corpus/system/command-nul-replaced.kz)
```kurz
void | IoError | ExitError Replaced() {
    Command.New("true").Dir("kurz-case\0").Dir(".").Status()
    print("not reached")
}

void | IoError | ExitError Removed() {
    Command.New("true").Env("KURZ_CASE", "1\0").EnvRemove("KURZ_CASE").Status()
    print("started")
}

Replaced() else {
    IoError e => {
        print(e)
        print(e.Code)
    }
    ExitError e => print(e)
}

Removed() else {
    IoError e => print(e)
    ExitError e => print(e)
}
```

### S22 (decided, §12) Standard input

`Stdin` reads the program's standard input: `for line in Stdin.Lines() { }` takes its lines,
`Stdin.ReadAll()` reads what is left into a `Bytes`, `Bytes | IoError`, `Stdin.Read(mut into, max)`
appends up to `max` bytes as `f.Read` does (S3), and `Stdin.ReadLine()` gives one line, `string? |
IoError | InvalidUtf8`, `null` at the end; one buffer serves the whole process, behind a lock taken for
each pull (§12, the owner, 2026-11-01, "A type Stdin" and "Also Stdin.ReadLine()"). That buffer, and the
one a `ReadAll` whose read fails keeps its bytes in, is made under the lock in a heap of the reader's
own, which lives as long as the process, whichever code reads first, so that a crash of that code, an
`attempt`'s or an actor's, leaves the buffer and its bytes to the reads after it, as Rust's `stdin()`
keeps its `BufReader` in a `static` of the process, `INSTANCE`, a `OnceLock<Mutex<BufReader<StdinRaw>>>` made at
its first call (`library/std/src/io/stdio.rs` of the Rust repository, read on 2026-12-17) *(assumed, §12: issue 771, the reading of "one buffer
serves the whole process")*. The bytes a fill of the buffer takes while that code falls stay in the
buffer for the reads after the fall *(assumed, §12: the reading of "one buffer serves the whole
process", a default of the reading of the round of pull request 860, issue 39, comment 7783930482)*; this build departs from it, a
defect of this build (issue 857): it keeps the reader's lock, which a fill holds across its wait (S3) and no fall gives back, so that a
read after such a fall waits with no end and no read gets those bytes. The lines are read
as a file's are: `\n` and `\r\n` end a line and are taken off it, no empty line follows the last line
break, a line that is not UTF-8 ends the read with `InvalidUtf8` (T15), `Stdin.Lines()` stands as a
`for` loop's collection alone, a failure leaves the loop as a call's case leaves it, and the next read
goes on where the loop stopped. A read waits until the other end writes or closes, with no bound, and
runs as a call on a file does (S10). `Stdin` has no `Close`; its `IoError` names the path `<stdin>`; a read
needs no grant (S12); and a file's own declaration of `Stdin` is `redeclared` (V9). *(assumed, §12:
the reading of the lines as a file's, `ReadAll`'s result, the wait of a read, no `Close`, the path,
the grant and the name)* A read of
standard input that the system fails with its error 9 (`EBADF`), a descriptor 0 open for writing
alone among them, is the end of the input: `ReadLine` gives `null`, `ReadAll` an empty `Bytes`,
`Read` 0, and a loop runs no round, as Rust's `handle_ebadf` reads it *(decided, §12: the owner,
2026-11-11, "End of input" and "End of input, as Rust")*. A descriptor 0 that the program's caller
closed is `/dev/null` from the start on Linux, so that no file the program opens takes its number,
and a read of it is the end, as of an empty input *(decided, §12: the owner, 2026-11-11, "0, 1, 2 as
Rust"; assumed there: Linux alone, where for Windows the owner decided on 2026-12-12 that its runtime
opens no `NUL` for descriptor 0 (comment 7650080158, "Leave it missing") and no other target is named,
the check, and the end of the process where `/dev/null` cannot be
opened)*. A `ReadAll` whose read fails gives its `IoError` and consumes nothing: the bytes it took
are the next read's *(decided, §12: the owner, 2026-11-11, "Keep for next read")*.

A build for Windows reads standard input through the runtime of Windows, as it reads a file (S10,
S11; §12, the owner, 2026-12-12, issue 775, comment 7649781445). A pipe or a file is read as bytes
there, as on Linux, and a console by `ReadConsoleW`, its UTF-16 put in UTF-8, so that typed text
reaches `Stdin` as UTF-8 whatever the console's code page; a Ctrl-Z ends the input, as Rust reads a
console *(decided, §12: the owner, 2026-12-12, comment 7650080158, "UTF-8, as Rust", whose option says
"Ctrl-Z ends the input")*: a Ctrl-Z ends what a read gives where the console wakes its read at it, and
is dropped there, as Rust 1.82's `read_u16s` drops one that ends the units of a read, so that one typed
alone ends the input *(assumed, §12: Rust 1.82's read, checked at source)*. The console wakes
its read at a Ctrl-Z where command extensions are enabled, the standard output handle is a console
output handle and the input is Unicode, the conditions Microsoft's page of `ReadConsole` gives that
wake, and where they do not hold a read in the console's line mode returns at the line's end alone,
and a Ctrl-Z typed in that line stays in the text the read gives, as in Rust's read, so that the input
does not end, the option's "Ctrl-Z ends the input" being read by its "as Rust" as Rust's read, where
the console wakes at the Ctrl-Z, at the cost that a Ctrl-Z typed in line mode where the console does not
wake stays in the text and ends no input *(decided, §12: the owner, 2026-12-17, issue 39, comment 7798504137,
Q2, "As Rust (Recommended)"; Microsoft's page, not run)*. Typed text that holds a surrogate that is not one of a pair
is an `IoError` `InvalidData` with the number 0, a high surrogate that ends a read short of its bound,
before a Ctrl-Z, among them, where Rust keeps it for the read after it, and a read the console ends
at Ctrl-C with no text
is made again, as Rust's, and a read of a console whose `count` is 1 to 3 bytes, which no read of
`Stdin` asks of the runtime, is refused with `ERROR_INVALID_PARAMETER`, where Rust keeps the rest of
a code point for the read after it *(assumed, §12)*. The end of a pipe whose writer closed it,
`ERROR_BROKEN_PIPE` (109) and `ERROR_NO_DATA` (232), and a handle that is not open,
`ERROR_INVALID_HANDLE` (6), which Rust's `handle_ebadf` reads as the end there, are the end of the
input, as error 9 is on Linux, and a console's line mode is not specified beyond its wake at a Ctrl-Z
*(assumed, §12: the default
of Q6 of the product pass, comment 7649798124, DEFAULT-OK and not put to the owner, taken at its
default in comment 7649853468 under the owner's standing answer of the recommended option;
`ERROR_NO_DATA` beside it as the runtime of Windows reads the end of a pipe)*. A program started with
no standard input reads
its missing handle as the end, and the runtime of Windows opens no `NUL` in its place *(decided, §12:
the owner, 2026-12-12, comment 7650080158, "Leave it missing")*. A standard input open without read
access is an `IoError` `PermissionDenied` with Windows's 5, not the end *(decided, §12: the owner,
2026-12-12, comment 7650080158, "PermissionDenied, as Rust")*.

Both cases read the standard input a case is given, which holds nothing (chapter 0).

No case: of a console's Ctrl-Z on Windows, since the standard input a case is given holds nothing and is no console (chapter 0).

Case: [system/stdin-empty.kz](../corpus/system/stdin-empty.kz)
```kurz
match Stdin.ReadLine() {
    string line => print(line)
    null => print("end")
    IoError e => print(e)
    InvalidUtf8 e => print(e)
}

void | IoError Rest() {
    all = Stdin.ReadAll()
    print(all.Count)
    mut into = Bytes()
    print(Stdin.Read(mut into, 16))
}

Rest() else {
    IoError e => print(e)
}
```

Case: [system/stdin-lines.kz](../corpus/system/stdin-lines.kz)
```kurz
void | IoError | InvalidUtf8 Echo() {
    for line in Stdin.Lines() {
        print(line)
    }
    print("end")
}

Echo() else {
    IoError e => print(e)
    InvalidUtf8 e => print(e)
}
```

Case: [system/stdin-redeclared.kz](../corpus/system/stdin-redeclared.kz)
```kurz
data Stdin(int Descriptor)

print(1)
```

### S23 (decided, §12) The exit code

A program sets its exit code with `Environment.Exit(code)` and with a top-level `return n` (F17) (§12, the
owner, 2026-11-01, "Top-level return n + Exit"). `Environment.Exit(code)` ends the process at once with
`code`: the other actors end where they stand, no handle is closed at its last count but by the system,
and nothing a write that returned before the call wrote is lost, since `print` and `f.Write` keep no
buffer, while a write in progress in another actor can be cut short. No path
goes on after the call, so that no `return` follows it, as after a `throw`; Linux takes the low 8 bits
of the code, `Environment.Exit(256)` ending with 0; a call in any actor ends the process; and a build
for Windows takes the call, and Windows the code's 32 bits (§12, the owner, 2026-11-11, "Build it for
Windows"), a negative code as its bits, `-1` ending with 4294967295 (assumed, below). A `return` with an `int` among the top-level statements ends the program with that code, of
which Linux takes the low 8 bits too and Windows its 32 bits (F17). *(assumed, §12: the name, the end at
once and what it keeps and cuts, the path after the call, the low 8 bits, any actor and a negative
code's bits on Windows)*

No case for a code other than 0: a case that expects output ends with 0.

Case: [system/exit-in-function.kz](../corpus/system/exit-in-function.kz)
```kurz
int Stop() {
    print("stopping")
    Environment.Exit(0)
}

print("start")
code = Stop()
print(code)
```

### S28 (decided, §12) A wait for a time

`Environment.Sleep(d)` waits for the `duration` `d`, a statement that gives nothing, beside
`Environment.Exit` (S23) and `Environment.Variable` (S14). Inside an actor the call parks the actor for
the time and its thread runs other actors, as a call that waits parks it (U4), and a `duration` of zero
or less returns at once, as Go's `time.Sleep` does (§12, the owner, 2026-11-25, issue 627, comment
7158347789, Q1 "Environment.Sleep(d)", Q2 "Park, thread runs others" and Q3 "Return at once").
*(assumed, §12: the defaults of the product pass, issue 627, comment 7159631844: the wait lasts at least
`d`, the clock's resolution deciding the rest, with no order promised between waits that end at one
time; a parked actor takes no other message but the calls of its chain, which run above it as above an
activation that waits for a call (U17); a `within` bound and the wait of a reply count the time a callee
sleeps, so that `a.Nap(200ms) within 20ms` is `call-timeout` (U39); a call in a `test` block waits in
real time; a `longduration` is `narrowing-conversion` (T29) and a number `type-mismatch`; no call wakes
or cancels a sleep, and a crash of the actor ends its sleeping activation with the rest of its chain
(U20); outside a `within` block and a message's chain deadline the call never raises. And a reading of the build that nobody was asked: the top-level code's sleep runs the
messages its wait on a call runs, to the end of the time, since every actor runs on its thread (U35); a
top-level call that waits while an actor's activation sleeps is no `deadlock`, since that actor can still
set the reply once it wakes, as Go reports no deadlock while a goroutine sleeps on a timer, at the cost
that a reply nothing sets waits as long as an unrelated actor sleeps; and a `duration` whose end lies
past the clock's range sleeps without end, as Rust's `thread::sleep` sleeps in pieces whose sum is the
whole time.)* A sleep under a `within` block or a message's chain deadline ends at that deadline where it
comes first and raises `call-timeout` at its line, which stops a statement of a `parallel` block as Z15
says (§6, §12, the owner, 2026-12-11, issue 750, comment 7624109333, Q1, "call-timeout, stopped", and Q2,
"Every within"; U38), the one raise of the call. A build for Windows builds it, as it builds `instant.Now` (S11, S25; §12,
the owner, 2026-12-12, issue 775, comment 7649781445): its runtime sleeps by `SleepEx`, which takes whole milliseconds
*(assumed, §12: the time put in whole milliseconds rounded up, and a wait longer than 4294967294 milliseconds, the most one
call of `SleepEx` waits short of its value of no end, made of several calls; the build's reading)*.
On Windows the wait ends at the resolution of the system's timer, its default of about 15.6 ms, so that
it can end up to about 15 ms past `d`, and a program built with `kurz build --fine-timers` asks the
system for a period of 1 ms at its start (§6, the owner, 2026-12-12, issue 775, comment 7649853468, Q6a,
"System default (Recommended)", and its option of the finer resolution from the program's start)
*(assumed, §6: the form of the option, its spelling and its period)*.

Case: [system/sleep.kz](../corpus/system/sleep.kz)
```kurz
// the wait lasts at least its duration; one of zero or less returns at once and raises nothing
start = instant.Now
Environment.Sleep(20ms)
print(start.Elapsed >= 20ms)
Environment.Sleep(0ns)
Environment.Sleep(-5s)
print("done")
```

Case: [actors/sleep-parks.kz](../corpus/actors/sleep-parks.kz)
```kurz
// a sleep parks its actor and the thread runs the others: `Quick` answers while `Napper` sleeps, and a sleep in a function
// or a lambda its method calls parks it too; the wait lasts at least its duration. `7` prints before `napped` whatever the time:
// every actor and the top level run on one thread (U35), `Nap` parks before `Get` runs, and a timer that fires late wakes
// `Napper` behind `Quick`, whose reply ends the top level's wait first
void Rest(duration d) => Environment.Sleep(d)

actor Napper {
    pub void Nap() {
        Rest(50ms)
        print("napped")
    }

    pub int Ping() => 1

    pub int Twice() {
        f = (int x) => {
            Environment.Sleep(1ms)
            return x + 1
        }
        return f(1)
    }

    pub bool Measured() {
        start = instant.Now
        Environment.Sleep(20ms)
        return start.Elapsed >= 20ms
    }
}

actor Quick {
    pub int Get() => 7
}

a = spawn Napper()
q = spawn Quick()
send a.Nap()
print(q.Get())
print(a.Ping())
print(a.Twice())
print(a.Measured())
```

Case: [actors/sleep-top-level-runs.kz](../corpus/actors/sleep-top-level-runs.kz)
```kurz
// on one thread the top-level code's sleep runs the messages its wait on a call runs, since every actor runs on its thread (U35),
// the message sent before it first, before the time ends
actor Worker {
    pub void Work() {
        print("ran")
    }
}

w = spawn Worker()
send w.Work()
Environment.Sleep(10ms)
print("after")
```

Case: [actors/sleep-within.kz](../corpus/actors/sleep-within.kz)
```kurz
// a call's bound counts the time its callee sleeps: the second call raises `call-timeout` in the caller at the end of its 20 ms,
// long before the callee's 200 ms sleep; the deadline of the callee's chain ends that sleep and crashes the callee, whose crash
// line the runner leaves out (E3), so that this case does not show that end
actor Napper {
    pub int Nap(duration d) {
        Environment.Sleep(d)
        return 1
    }
}

a = spawn Napper()
print(a.Nap(5ms) within 1s)
print(a.Nap(200ms) within 20ms)
```

Case: [actors/sleep-chain-crash.kz](../corpus/actors/sleep-chain-crash.kz)
```kurz
// `Boom`, a call of the chain, is let in while `Outer` sleeps, and its crash takes the sleep off the timers and wakes the caller
actor Helper {
    pub void Poke(Napper n) {
        print(n.Boom())
    }
}

actor Napper {
    pub int Outer(Helper helper) {
        send helper.Poke(this)
        Environment.Sleep(50ms)
        return 1
    }

    pub int Boom() {
        throw "boom"
    }
}

poker = spawn Helper()
a = spawn Napper()
print(a.Outer(poker))
```

Case: [system/sleep-wide.kz](../corpus/system/sleep-wide.kz)
```kurz
// a `longduration` does not narrow to the `duration` the call takes without a word
longduration w = 1s
Environment.Sleep(w)
```

Case: [system/sleep-number.kz](../corpus/system/sleep-number.kz)
```kurz
// the call takes a `duration`, never a number of some unit
Environment.Sleep(5)
```
