# The Kurz reference

[kurz-design.md](../kurz-design.md) records what was decided and why. This reference says the
same thing rule by rule, precisely enough to write a compiler and its tests against it. It adds
nothing to the design: where the record is silent, a rule here is marked `proposed` or `open`,
and it stays that way until it is decided.

It covers the sequential core, what a program without actors needs, the actors of one machine
(chapter 19), a program's tests (chapter 20), the keywords a file declares, used where a statement
stands, and the caches, `cache` and `cached`, two forms of the language that are no keywords (chapter 21, J16), the `parallel` block and the parallel view (chapter 22), queries (chapter 24), and a function's contracts,
`requires` and `ensures`: chapter 23 holds their forms, where they stand, the compile errors they raise and their check
when the program runs, and not their proof. The rest of actors, distribution, keywords, jobs
and the cluster test, of which chapter 20 holds only the rule that reads
its form, answer `not supported` and state what the record decides of them (Y8), the testing framework of §13, of which chapter 20 states what the
record holds and says at each rule whether it has a case (Y12 to Y27), packages, clients
and what the build proves, the proof of `requires` and `ensures` among it and the build report's lines on what was not proved, the mark
`proved`, invariants and laws
(sections 6, 7 and 9 to 13 of the record), are outside it. No rule of this reference reads a form of
what the build proves beyond `requires` and `ensures`: the build reads `invariant` and `law` as text no rule gives
a meaning. It refuses `invariant` at the first token it cannot read there: `invariant` in a class's body reads as the
type of a field and is `syntax` at its line, where the field's `=` stands (E4), the parser's error, which
ends the build before any name is read, so that the word raises no `unknown-name`. `law` stands apart: in an
interface it reads as a method with a body, whose `syntax` at its line is the checker's (K7), which reads
the word as a type too, with `unknown-name` (V10) at the same line, two errors that no case holds, since a
case expects one (E1).

## The status of a rule

Every rule has an id and a status, and cites the sections of the record it comes from.

- `decided`: the record decides it.
- `assumed`: the record marks it *(assumed)*: a default or a reading, which nothing decides yet.
- `proposed`: the record does not say it. It is here because the cases need something to stand
  on, and it is what C# does or the smallest thing that works. Nobody has confirmed it. A case
  may rely on it and falls with it.
- `open`: a fork nobody has chosen. The rule states the options. No case may rely on it.

The status is about the meaning. Spellings mostly come from the record's samples, which the
record calls illustrative unless its section 8 lists them. A spelling can change without the rule
changing.

An open rule is answered in a design round, by its id. The answer goes into the record first,
then the rule changes its status here.

## Cases

Every sample in this reference is a file of the conformance corpus, under `corpus/`. A file
starts with a header and an empty line; the rest is the program. A chapter shows a file's sample once,
under the first `Case:` line that names it; a later rule of the same chapter that the case names
carries the `Case:` line alone.

```text
// expect: output                     the program compiles, runs and prints exactly these lines
// | 9
// rules: V1                          the rules this case shows

// expect: error assign-immutable at 6    it does not compile: this error, reported on this line of the file
// rules: V7

// expect: throws overflow at 7       it compiles, prints these lines, then this exception ends it on this line
// | before
// build: test                        optional: the case holds for this kind of build only (test or release)
// rules: T5

// expect: output
// | test "adds" ... ok
// | 1 test: 1 passed, 0 failed, 0 not run
// command: test                      optional: the case runs its program's tests, as `kurz test` does (Y2)
// rules: Y2

// expect: output
// | 1
// allow: raw                         optional: the grants of a `project.kz` the file takes: raw, native or raw native
// rules: R7

// expect: throws stack-overflow at 6
// system: linux                      optional: the one system the case runs on, linux or windows
// rules: O11

// expect: output
// | 1
// threads: 1                         optional: the output follows one thread's order (U35)
// rules: U34, U35
```

A case is a single file with no `project.kz`, run with no argument and with nothing on its standard input; its `// allow:` line gives it the grants a `project.kz` would give its package (R7; §3). The
line takes `raw`, `native` or `raw native`, in that order, and each compiler's runner of the corpus reads it; a program outside the corpus takes no grant from it *(assumed: as §3 marks it)*. Its `//
system:` line, after its `// allow:` line where it has one and before its `// rules:` line, names the one system it runs on, `linux` or `windows`: on every system but the one it names, the runner builds
it and does not run it *(assumed, §3: the fix of T10)*. A case that runs its program's tests under `kurz test` in place of the program carries the line `// command: test`, after its `// build:` line
where it has one and before its `// allow:` line, and takes no other command (Y2; §2, assumed there: the corpus line); the runner runs it with the seed 0, so that its lines are the same on every run, and
builds it, where it is marked `// threads: 1`, with its ready actors first in, first out under that seed, on Linux and on Windows alike (Y11; §2, assumed there). `kurz test` takes a folder of case files
with this header (Y13; §13), the header a contract of the toolchain, and reads the header of a single file that has one (Y13; §13, assumed there); under the command the `// rules:` line may be left out
(Y13; §13, assumed there). A case whose output follows one thread's order of its ready actors, first in, first out, carries the line `// threads: 1`, with which the runner runs it on one thread, while a
case of `kurz test` without the line shows the order its seed 0 draws (Y11) (U35; §6), and `compiler/README.md` says whether a runner reads it. The line stands after its `// system:` line where it has
one and before its `// rules:` line, and takes no other count *(assumed: the line, in the place of the other optional lines)*. A header out of the
shape this chapter gives, a `// threads:` line of another count among it, is refused by the gate `reference`. A case that expects `deadlock` and whose `// rules:` line names U63 or U64 writes each
chain's ID as `<chain>`, after ` in chain `, and a branch behind it as `<branch>`, after ` branch `, since a thread draws both at random (U17), and the runner reads every ID and every branch it prints
there as those words: a case under `kurz test` in its output lines, and a `throws deadlock` case outside it in the text of its loop that the corpus runner holds beside the case, since the loop's lines
stand under the error line, which no line of a header holds *(assumed: the form the runner gives the IDs of the loop below such a case's error line)*.

The ids of both kinds are listed in chapter 12. The compiler's test suite parses each file and checks the errors of its front end, `syntax`, `semicolon`, `reserved-word`, `braces-required`, `unknown-escape` and `block-indentation`, or the absence of any diagnostic, against the header, except for `data/flags-match.kz`, whose `syntax` depends on the type of the matched value (D13), whose front end the suite checks for no diagnostic, and which the checker holds to that `syntax` at the line of the `match`; it runs every case its front end reads clean through the checker, which must report exactly the errors the header expects, except that it reports no error for a case that expects `asm-refused`, which the build raises, or, for a case whose construct it does not read, `not supported` and no error, as `compiler/README.md` says; and it builds every case that expects a run and that the compiler emits, runs it, and compares what it prints, its exit code and its error line with the header; a case that expects output must end with 0, but a case under `// command: test` whose `// |` lines hold a skipped test's line, `test "name" ... skipped (<reason>)`, ends with 1, its header's form unchanged (Y3; §2, assumed there: a default, pull request K859), and a case that expects output or an exception writes nothing on standard error but the error line and the trace an exception case expects and, in a case whose `rules:` line names a rule of a crash, one of U19
to U34, the log line of an actor's crash (E3) *(assumed: as E3 marks it)*. A case that expects an error the build raises once clang refuses the program, `asm-refused` (R11, R12), must get no error from the checker, and the suite builds it and holds the build to that error alone, at the header's line. What the other cases print, and any other error that a part the checker does not read raises, are checked only by reading and by the review. `tools/lint_reference.py` keeps the reference and the corpus consistent with each other; whether an expectation is right is decided by reading it against the rules, and by the review.

## What every case relies on

### A1 (assumed, §6, §8) `print`

`print(value)` writes the text of the value and a line break to standard output; the line break is one line feed on every
platform (against the platform's own line ending, under which the output of a program differs by the machine that runs it;
the cost is that a tool on Windows that expects the two-byte line break in a program's output reads bare line feeds). The
corpus needs one way to show a result, and the record's samples use this word. The naming of the standard library is open
(record, section 14), so the word can change. A `print` whose write fails raises the run-time error `print-failed` (§6),
at the file and the line of the `print`, which the `print` passes, in every build (§6). On Linux a descriptor 1 that the
program's caller closed is `/dev/null` from the start, into which a `print` writes and succeeds, and a write the system
fails with error 9, a descriptor 1 open for reading alone, counts as written whole, as Rust's `Stdout` reads it, and where
`/dev/null` can be neither opened nor taken again by `dup` the process ends by `abort`, with no report, as Rust's
*(decided, §12: assumed there: Linux alone, and the end by `abort`)*. In a build for Windows no standard handle is opened
again: a file the program opens takes a handle of its own, never a standard handle the caller gave open; a standard handle
value the caller gave that is not open in the process can be the one a file opened afterwards takes, and a `print` then
writes into that file, as in a Rust program; a write the system refuses with `ERROR_INVALID_HANDLE` (6), to a standard
handle the caller did not give or to one it gave that is not open, counts as written whole, as Rust's `Stdout` reads that
code, and any other write the system refuses raises `print-failed` *(assumed, §12: a
reading, with which every part builds for Windows)*.

A `print` whose output takes nothing, a full pipe, a socket or a terminal that nobody reads, waits until it does. It holds no thread while
it waits: the other actors and the blocks of `on crash` run meanwhile, on one worker thread too, and a deadline ends the wait with
`call-timeout` at the line of the `print` (U37, U38), with nothing of the line written on Linux. A line of which the output took a part is
written to its end, also where its code ended meanwhile, so that no line stands cut in the output; on Windows so is a line of which it took
nothing, once a thread of the pool for blocking calls has it. The lines of one actor come in their order; between actors no order is
promised. An output that the program's caller set to not block is waited for as any other. Top-level code that has nothing else to run holds
its thread while it waits. So does a `print` on Linux to a pipe of a kernel before 6.4 or to a terminal that cannot be opened once more,
where the output has room for a part of the line, and on Windows one to a pipe that another process fills between the question for room and
the write *(assumed, §6: issue K1240)*.

A console of Windows shows each character of the text whatever its code page: the text goes there as UTF-16, as Rust writes to a console
(`library/std/src/sys/stdio/windows.rs`, read at the tag 1.90.0), and as the bytes it is where the code page is that of UTF-8, or where the
system gives no memory for the units of UTF-16. A file and a pipe get the bytes. Bytes that are no UTF-8, which only `raw` code can put into a
text, show as the sign U+FFFD on a console, one sign for a character that breaks off, where Rust's write fails. `eprint` (A17), the lines of
`Log` and a crash's lines go the same way *(assumed, §12: issue K1378, the defaults)*.

No case: every case that expects output shows what a pipe gets; no case has a console, which `TerminalTests` has, and none can make a write of standard output
fail, which `print-failed` needs, or leave its output unread.

### A17 (decided, §12) `eprint`

`eprint(value)` writes the text of the value and a line break to standard error, as `print` writes them to
standard output, with `print`'s rules (A1): the one line feed, and the run-time error `print-failed` where
its write fails (§12). A file's own declaration of `eprint`, a function, a variable or a parameter at any
level, is `redeclared` (V9), as of `Environment` (S14). Where a failed `eprint` raises `print-failed`, the
report of that error, whose write fails too, is dropped, and the program ends with the code of an error
that ends it. *(assumed, §12: the file's own `eprint`, and the report dropped)* On Linux a closed
descriptor 2 is `/dev/null` from the start, and a write the system fails with error 9 counts as written, as
for `print` (A1) *(decided, §12: assumed there: Linux alone, and a closed descriptor 2 losing the runtime's
own report, as Rust loses its panic message)*.

No case for what it writes: the lines of a case's header are what the program writes to standard
output, and a case that expects output writes nothing to standard error but, in a case whose `rules:`
line names a rule of a crash, one of U19 to U34, the log line of an actor's crash (E3) *(assumed: as E3 marks it)*.

Case: [values/eprint-redeclared.kz](../corpus/values/eprint-redeclared.kz)
```kurz
void eprint(string text) {
    print(text)
}

print(1)
```

### A2 (assumed, §8) The text of a value

The text of an integer is its decimal digits, with a leading `-` when negative. The text of a
string is the string. The text of a `bool` is `true` or `false`. The same text is used inside an
interpolated string (L6).

No case: every case that expects output shows it.

### A3 (decided, §8) The text of a `data` value

The text of a `data` value is derived from its type, in the manner of C# records: the name of the
type, then ` { `, then its fields in the order of their declaration, each as `Name = text` and
with `, ` between them, then ` }`. The text of a field is the text of its value. A `data` value
without fields (D8) has no braces: it shows its name alone, as A4 says. A `data` type that declares
its text with `Text()` has that text instead (A5).

Case: [data/print.kz](../corpus/data/print.kz)
```kurz
data User(int Id, string Name)

u = User(1, "Ann")
print(u)
print("got {u}")
```

A case with fields of other types, a negative number, another `data` value, a value of an enum, a
`bool` and a string, shows the text of each field as the text of its value (A2, A4).

Case: [data/print-fields.kz](../corpus/data/print-fields.kz)
```kurz
enum Level { Low = 1, High = 5 }
data Point(int X, long Y)
data Line(Point From, Point To, Level Kind, bool Shown, string Name)

print(Point(-1, 2))
print(Line(Point(0, 0), Point(3, -4), Level.Low, true, "edge"))
print(Level.Low)
```

A value of a generic `data` type (T19) shows the name its declaration gives, without the type
arguments: `Pair<int, string>(1, "one")` shows `Pair { First = 1, Second = one }`, as a C# record
does (§8).

Case: [data/print-generic.kz](../corpus/data/print-generic.kz)
```kurz
data Pair<A, B>(A First, B Second)

print(Pair<int, string>(1, "one"))
```

A field of a union shows the text of its case's value inside the braces (A4).

Case: [data/print-union-field.kz](../corpus/data/print-union-field.kz)
```kurz
data Box(int | string V)

print(Box(5))
print(Box("five"))
```

The case below prints a value whose field holds an instance whose `Text()` throws (A5, D6, O7).

Case: [outcomes/throw-in-text-of-instantiation.kz](../corpus/outcomes/throw-in-text-of-instantiation.kz)
```kurz
data Plain(int N)

data Sub<U>(U X) : Plain

data TextFailed

class Loud(int N) {
    pub string Text() {
        throw TextFailed
    }
}

void Show(Plain p) {
    print(p)
}

print("before")
Show(Sub<Loud>(1, Loud(2)))
print("after")
```

A `data` value that holds values of its own type, through a list or through a named union (D22), shows each of them inside
its braces as its own text, at every depth (A4).

Case: [data/equality-recursive.kz](../corpus/data/equality-recursive.kz)
```kurz
data Tree(int Value, List<Tree> Kids)

a = Tree(1, [Tree(2, List<Tree>()), Tree(3, [Tree(4, List<Tree>())])])
b = Tree(1, [Tree(2, List<Tree>()), Tree(3, [Tree(4, List<Tree>())])])
print(a == b)
print(a == Tree(1, [Tree(2, List<Tree>())]))
print(a)
```

Case: [data/nested-twice.kz](../corpus/data/nested-twice.kz)
```kurz
// each type holds the one before it in two ways, so 65536 ways lead from `L16` to `L0`: a program of such types builds at once
data L0(int N)
data L1(List<L0> A, List<L0> B)
data L2(List<L1> A, List<L1> B)
data L3(List<L2> A, List<L2> B)
data L4(List<L3> A, List<L3> B)
data L5(List<L4> A, List<L4> B)
data L6(List<L5> A, List<L5> B)
data L7(List<L6> A, List<L6> B)
data L8(List<L7> A, List<L7> B)
data L9(List<L8> A, List<L8> B)
data L10(List<L9> A, List<L9> B)
data L11(List<L10> A, List<L10> B)
data L12(List<L11> A, List<L11> B)
data L13(List<L12> A, List<L12> B)
data L14(List<L13> A, List<L13> B)
data L15(List<L14> A, List<L14> B)
data L16(List<L15> A, List<L15> B)

L16 Made() => L16([L15([L14([], [])], [])], [])

a = Made()
print(a)
print(a == Made())
print(a == L16([], a.A))
mut seen = Map<L16, int>()
seen[a] = 7
print(seen[Made()] ?? 0)
```

Case: [data/named-union-through-field-text.kz](../corpus/data/named-union-through-field-text.kz)
```kurz
// a value of a named union in a field is written as the `data` value of the case it holds, a field of a case in its own text
data Leaf(int Value)
data Node(Tree Left, Tree Right)

union Tree(Leaf, Node)

t = Node(Leaf(1), Node(Leaf(2), Leaf(3)))
print(t)
```

### A4 (decided, §8) The text of the other values

The other values have a text that is derived from their type, as a `data` value has (A3). A list shows its items between `[` and `]`,
each as its own text and with `, ` between them; a list without items shows `[]`. An `enum` value shows its name without the name of its
type, and a value that no case names, the zero of an enum that numbers no case 0, shows its number, as C#'s `((Mode)0).ToString()` gives
"0" (§4); no program of this build reads such a value, since a name read before the code that gives it its value, which would hold it,
ends the code that reads it with `unknown-name` (J17) (§9). A `data`
value without fields (D8) shows the name of its type. Null shows `null`. A `double` shows the shortest digits that read back as the same
number: `0.5`, and `0.30000000000000004` for `0.1 + 0.2`.

A class instance is the exception. It has a text only when its class declares one (A5). Printing
an instance of a class that declares none, or putting one into an interpolated string (L6), is
the compile error `no-text`. A throw is the one place where such an instance has a text, its
class's name on the error line of `thrown` (O7; §5). An instance can reach itself through a
`weak` reference, so a derived text would need a rule for where to stop. The case shows one line
for each sentence of the first paragraph: a list, an `enum` value, a `data` value without
fields, null and two `double`s; the texts of A3 and of the class cases have cases of their own.

Case: [values/text.kz](../corpus/values/text.kz)
```kurz
data Empty
enum Plan { Free, Pro }

string? Email(int id) {
    if id == 1 {
        return "a@example.com"
    }
    return null
}

mut xs = List<int>()
xs.Add(1)
xs.Add(2)
xs.Add(3)
print(xs)
print(Plan.Pro)
print(Empty)
print(Email(2))
print(0.5)
print(0.1 + 0.2)
```

Case: [values/enum-text.kz](../corpus/values/enum-text.kz)
```kurz
enum Plan { Free = 1, Pro = 2 }
data Box(Plan P)

mut xs = List<Plan>()
xs.Add(Plan.Free)
xs.Add(Plan.Pro)
p = Plan.Free
print(p)
print(xs)
print(Box(Plan.Pro))
print("plan {xs[1]}")
Plan | Invalid none = Plan.From(9)
print(none)
```

Case: [classes/print-without-text.kz](../corpus/classes/print-without-text.kz)
```kurz
class Counter(mut int Count)

c = Counter(0)
print(c)
```

Case: [outcomes/throw-instance-without-text.kz](../corpus/outcomes/throw-instance-without-text.kz)
```kurz
data Missing

class Note(string Body, List<int> Marks)

int | Note | Missing Find(int id) {
    if id == 1 {
        return Note("note {id}", [id, id])
    }

    if id == 2 {
        return Missing
    }

    return id
}

int Rethrown(int id) {
    v = Find(id) else {
        Note n => {
            print("seen {n.Body}")
            throw n
        }
        Missing => 0
    }

    return v
}

print(Rethrown(3))
print(Rethrown(2))
print(Rethrown(1))
```

A value of a union (D9) shows the text of the value of its case: an `int | string` that holds 5
shows `5`, and a `data` value with a field of that union `Box { V = 5 }`, as a C# record shows a
field of type `object` (§8). A union with a case that has no text has none itself (A7).

Case: [data/print-union.kz](../corpus/data/print-union.kz)
```kurz
int | string v = 5
int | string w = "five"
print(v)
print(w)
```

Case: [data/print-union-field.kz](../corpus/data/print-union-field.kz)

Case: [data/print-fields.kz](../corpus/data/print-fields.kz)

Case: [data/equality-recursive.kz](../corpus/data/equality-recursive.kz)

Case: [data/named-union-through-field-text.kz](../corpus/data/named-union-through-field-text.kz)

Case: [actors/interface-text-crash.kz](../corpus/actors/interface-text-crash.kz)
```kurz
// the text of a value calls the `Text()` of an actor behind an interface: its crash is one of the statement that waits, the second
// `print`, neither of the first `print` of such a value nor of the line in `Note` that called through the interface before it
interface Shown {
    string Text()
}

actor Clock(mut int Left) : Shown {
    pub string Text() {
        Left = Left - 1
        return "clock {10 / Left}"
    }
}

actor Calm : Shown {
    pub string Text() => "calm"
}

class Note(Shown Held) {
    pub string Text() => "note of {Held}"
}

data Pair(Note First, Shown Second)

data Board(Pair Held, int Size)

clock = spawn Clock(2) on crash stop
calm = spawn Calm()
board = Board(Pair(Note(calm), clock), 1)
print(board)

print("between")

print(board)
```

### A5 (decided, §8) How a class declares its text

A class declares its text with a method named `Text` that takes no parameters and returns a `string`, as
`ToString()` does in C#: `pub string Text() => "counter {Count}"`. `print` and an interpolated string (L6)
use its result as the text of the instance. A `data` type declares its text the same way, in its body (D16),
and has it instead of A3's (§8). The record holds, as *(assumed)*, how the compiler keeps that cheap: it
changes how the text is built and not what it is, so no case shows it. A `Text()` of the base class counts,
one without `pub` does not (A9); an interface or a type parameter has a text through an interface that
declares it (A10).

Case: [classes/text.kz](../corpus/classes/text.kz)
```kurz
class Counter(mut int Count) {
    pub string Text() => "counter {Count}"
}

c = Counter(3)
print(c)
print("got {c}")
```

Case: [data/text-with-parameters.kz](../corpus/data/text-with-parameters.kz)
```kurz
data Price(int Cents) {
    pub string Text(string unit) => "{Cents} {unit}"
}

class Shop {
    pub string Text<T>(T item) => "shop and a value"

    pub string Text() => "shop"
}

p = Price(5)
print(p)
print(p.Text("euro"))
print([p])
print(Shop())
print(Shop().Text(3))
```

Case: [data/text-declared.kz](../corpus/data/text-declared.kz)
```kurz
data User(int Id, string Name) {
    pub string Text() => "{Name} ({Id})"
}

u = User(1, "Ann")
print(u)
print("got {u}")
```

The case below prints a list whose items' `Text()` changes the field the list was read from: the text is that of the list as it
stood when it was read (A4, M3).

Case: [classes/text-changes-source.kz](../corpus/classes/text-changes-source.kz)
```kurz
// the text of a list is written from the list as it stood when the print read it, whatever a `Text()` it runs does to the variable
class Bin(mut string Label, mut List<Tag> Kept) {
    pub void Empty() {
        Label = "emptied"
        Kept = []
    }

    pub void Show() {
        print("{Label} {Kept} {Label}")
        print(Kept.Count)
    }
}

class Tag(string Name, weak Bin? In) {
    pub string Text() {
        mut held = In
        if held != null {
            held.Empty()
        }

        return "<{Name}>"
    }
}

mut bin = Bin("full", [])
bin.Kept = [Tag("a", bin), Tag("b", bin)]
bin.Show()
```

The case below prints a value that holds an instance of a class whose declared `Text()` throws (A3, D6, O7).

Case: [outcomes/throw-in-text-of-instantiation.kz](../corpus/outcomes/throw-in-text-of-instantiation.kz)

### A9 (decided, §8) An inherited or a private `Text()`

`Text()` is inherited, and the class of the instance picks it when the program runs, as `ToString()` is in C#: `print(admin)` has a text when only the base `User` declares
`Text()`, and a `User` variable that holds an `Admin` shows the text of `Admin` where `Admin` overrides it (K7). A `Text()` without `pub` is the compile error `not-visible`
wherever its text is used through `print` or an interpolation from outside the class; inside the class `Text()` itself can be called, as any private member can, and whether a
`print` or an interpolation there is such a use is A15, with a status of its own. `string.Join` over items whose text is such a `Text()`, of a class or a `data` type, is the
same error at its call, inside the type too (X6) (§12). The text is inherited, against counting only a `pub Text()` the class itself declares, which
would have made every class of a hierarchy repeat the method; the cost is that whether a class has a text depends on its base, and that a base-typed value may print more than
its static type says.

Case: [classes/text-inherited.kz](../corpus/classes/text-inherited.kz)
```kurz
class User(string Name) {
    pub virtual string Text() => "user {Name}"
}

class Admin(int Level) : User {
    pub override string Text() => "admin {Name} {Level}"
}

class Guest(int Number) : User

User u = Admin("Bea", 1)
print(User("Ann"))
print(Admin("Ann", 3))
print(Guest("Cid", 7))
print(u)
```

Case: [classes/text-private.kz](../corpus/classes/text-private.kz)
```kurz
class Counter(int Count) {
    string Text() => "counter {Count}"
}

print(Counter(1))
```

### A10 (decided, §8) Printing through an interface or a type parameter

`print(x)` with a value whose static type is an interface (K6) compiles when the interface declares `string Text()`, and is `no-text` otherwise; with a type parameter
(T19) it compiles when the parameter is limited to an interface that declares it, and is `no-text` otherwise, whatever the call passes. A throw is the one place where
a value of an interface that declares no `Text()` has a text, that of a thrown class instance: what the `Text()` of the instance's own class gives, found when the
program runs, else that class's name (O7; §5). A type meets such a limit when it has a text: every value with a derived text (A3, A4, A8, A11 to A14), a class that
declares or inherits a `pub Text()` (A5, A9), and a value whose interface or type parameter has a text by the sentence before, without naming the interface (against
an interface a class has to name). The match holds only for an interface whose only member is `string Text()`, the one a standard library would declare; an interface
that declares more is met by naming it, because a type that has a text does not have its other members. *(assumed: the reference's
reading)* The rule stands against a check for each instantiation of a generic function, which would have reported an
error at a call site for a line inside another function; the cost is that a generic function that prints its argument needs the limit, and that the standard library
would declare one interface for it. Through such a limit a call of its method, `item.Text()`, gives in each copy the text of the type the copy binds, and a value of
the type parameter where the interface is required is `not supported`, since a type without the interface meets it (T19, §4).

Case: [classes/text-through-interface.kz](../corpus/classes/text-through-interface.kz)
```kurz
interface Shape {
    string Text()
}

class Dot : Shape {
    pub string Text() => "dot"
}

void Show(Shape s) {
    print(s)
}

Show(Dot())
```

Case: [classes/text-through-type-parameter.kz](../corpus/classes/text-through-type-parameter.kz)
```kurz
void Show<T>(T item) {
    print(item)
}

Show(1)
```

Case: [classes/text-through-limit.kz](../corpus/classes/text-through-limit.kz)
```kurz
interface Texty {
    string Text()
}

void Show<T: Texty>(T item) {
    print(item)
}

Show(1)
```

Case: [classes/text-through-limit-parts.kz](../corpus/classes/text-through-limit-parts.kz)
```kurz
// a list, a map, a nullable value and a `data` value meet a limit whose one method is `string Text()` where each part of them has a text
interface Texty {
    string Text()
}

class K(int n) {
    pub string Text() => "K{n}"
}

data Node(int N, Node? Next)

data Slot(K Held)

string Show<T: Texty>(T item) => "[{item.Text()}]"

string Of<T: Texty>(T? item) => item == null ? "[none]" : Show(item)

print(Show([K(1), K(2)]))
mut m = Map<string, K>()
m["a"] = K(3)
print(Show(m))
K? none = null
print(Of(none))
K? four = K(4)
print(Of(four))
print(Show<K?>(four))
print(Show<K?>(none))
print(Show(Node(1, Node(2, null))))
print(Show(Slot(K(5))))
```

Case: [classes/text-through-limit-union.kz](../corpus/classes/text-through-limit-union.kz)
```kurz
interface Texty {
    string Text()
}

void Show<T: Texty>(T item) {
    print(item)
}

void Use(int | string u) {
    Show(u)
}

Use("hi")
```

Case: [classes/text-limit-in-signature.kz](../corpus/classes/text-limit-in-signature.kz)
```kurz
interface Texty {
    string Text()
}

data Box<T: Texty>(T Value)

// a type argument meets the limit by its text alone where a signature writes the type, as where a construction does
Box<int> Made(int n) => Box(n)

string Shown(Box<Dot> box) => box.Value.Text()

int Size(List<Box<int>> boxes) => boxes.Count

int Take(int n, (Box<int>) => int run) => run(Box(n))

print(Made(3).Value)
print(Shown(Box(Dot("red"))))
print(Size([Box(1), Box(2)]))
print(Take(4, box => box.Value + 5))

class Dot(string color) {
    pub string Text() => "{color} dot"
}
```

Case: [classes/text-limit-in-field.kz](../corpus/classes/text-limit-in-field.kz)
```kurz
// a type argument meets the limit by its text alone where a field, a parameter of a class and a method of an interface write the
// type, before the declarations of the limit and of the type or after them
data Line(Box<int> Of, Cell<Dot> To)

class Row(Box<int> first) {
    Box<int> last = Box(5)

    pub int First() => first.Value
    pub int Last() => last.Value
}

interface Maker {
    Box<int> Make()
}

class Sevens : Maker {
    pub Box<int> Make() => Box(7)
}

interface Texty {
    string Text()
}

data Box<T: Texty>(T Value)
class Cell<T: Texty>(T Item)
data Dot(int X)

print(Line(Box(1), Cell(Dot(4))).Of.Value)
row = Row(Box(2))
print(row.First())
print(row.Last())
Maker maker = Sevens()
print(maker.Make().Value)
```

Case: [classes/text-limit-unmet-in-field.kz](../corpus/classes/text-limit-unmet-in-field.kz)
```kurz
interface Texty {
    string Text()
}

data Box<T: Texty>(T Value)

// an instance of a class has the text its class declares and no other, so `Node` does not meet the limit
data Line(Box<Node> Of)

class Node(int Id)

print(1)
```

Case: [classes/text-call-through-limit.kz](../corpus/classes/text-call-through-limit.kz)
```kurz
interface Texty {
    string Text()
}

class Tag {
    pub string Text() => "tag"
}

data Point(int X, int Y)

string Show<T: Texty>(T item) => item.Text()

print(Show(1))
print(Show("ok"))
print(Show(Point(1, 2)))
print(Show(Tag()))
n = 4
s = "n={n}"
print(Show(s))
print(s)
```

### A6 (decided, §8) The text of a map

A map shows its entries between `[` and `]`, each as `key: value` and with `, ` between them, in
the manner of a list: `[Ann: 31, Bea: 28]`. The record marks as *(assumed)* that a map without
entries shows `[]`. In which order the entries show is M10; the case holds one entry.

Case: [values/text-map.kz](../corpus/values/text-map.kz)
```kurz
mut ages = Map<string, int>()
ages["Ann"] = 31
print(ages)
```

Case: [values/map-key-kept.kz](../corpus/values/map-key-kept.kz)
```kurz
// 0.0 and -0.0 are one key (M9): the write under 0.0 finds the entry of -0.0, takes the new value and
// keeps the entry's own key
double z = 0.0
mut names = Map<double, string>()
names[-z] = "minus zero"
names[z] = "zero"
print(names.Count)
print(names)
```

### A7 (decided, §8) A value that holds an instance without a text

A3 and A4 make the text of a `data` value and of a list out of the texts of what they hold, and gives
an instance of a class a text only when its class declares one (A5). A list whose items are instances
of a class that declares none has no text either, and neither has a `data` value with such a field:
printing one, or putting it into an interpolated string (L6), is the compile error `no-text`, as for
the instance itself. The type of what is held is known where it is printed. A throw is the one place
where such a value has a text: a thrown `data` value or list that holds such an instance has the text
A3 and A4 derive from what it holds, the instance's part of it being its class's name (O7; §5), or
what the `Text()` of the instance's own class gives where that class's chain declares one, as for a
thrown instance (O7; §5).

Case: [classes/print-list-without-text.kz](../corpus/classes/print-list-without-text.kz)
```kurz
class Counter(mut int Count)

mut xs = List<Counter>()
xs.Add(Counter(1))
print(xs)
```

Case: [classes/print-base-without-text.kz](../corpus/classes/print-base-without-text.kz)
```kurz
// a `Shape` can be a `Dot`, whose `Counter` has no text
class Counter(mut int Count)
data Shape(string Name)
data Dot(Counter Item) : Shape

s = Shape("a")
print(s)
```

Case: [data/inherit-generic-no-text.kz](../corpus/data/inherit-generic-no-text.kz)
```kurz
data Plain(int N)

data Sub<U>(U X) : Plain

class Plug(int Pins)

void Show(Plain p) {
    print(p) // the value can be a `Sub<Plug>`, which the program makes and which has no text
}

Show(Plain(1))
Show(Sub<Plug>(1, Plug(3)))
```

Case: [classes/print-data-without-text.kz](../corpus/classes/print-data-without-text.kz)
```kurz
class Counter(mut int Count)
data Box(Counter Item)

b = Box(Counter(1))
print(b)
```

A value of a union (D9) with a case that has no text, an instance of such a class or the success
without a value (O10), has no text either: printing one, or putting it into an interpolated string,
is `no-text` (§8).

Case: [classes/print-union-without-text.kz](../corpus/classes/print-union-without-text.kz)
```kurz
class Counter(mut int Count)

int | Counter v = Counter(1)
print(v)
```

Case: [outcomes/print-void-union.kz](../corpus/outcomes/print-void-union.kz)
```kurz
data NotFound

void Show(void | NotFound v) {
    print(v)
}

Show(NotFound)
```

A map writes the text of each key beside its value's (A6), so a map whose keys have none is `no-text` too.

Case: [classes/print-map-key-without-text.kz](../corpus/classes/print-map-key-without-text.kz)
```kurz
// a map writes the text of each key, and an instance of a class that declares none has none as a key either
class Counter(int Count)

mut m = Map<Counter, int>()
c = Counter(1)
m[c] = 2
print(m)
```

`string.Join` writes the text of each item of its list, so a list whose items have none is `no-text`
there as well, as X6 says with its case.

### A8 (assumed, §8) The text of the remaining values

A `float` shows what a `double` shows (A4), in the sense of A11. A `decimal` shows the digits it holds, `1.50m` as `1.50`, with a `-`
before a zero whose sign is set, `-(0.0m)` as `-0.0`, as a `double` shows `-0` (as rust_decimal shows such a zero, against no sign, as
C# shows none; the cost is that an amount can show as `-0.00`; which zeros have a sign is T30). A `char` shows its character. A
duration shows its value split into units, `1h 30min`, as A12 says. A timestamp shows its instant in UTC, as A16 says. A set of flags
(D13) shows its names with ` | ` between them, in the order of A13. A `double` without a fraction, one that needs an exponent and one
that is no number show what C# prints for them: `1`, `1E+21`, `NaN`; which C# that is, and what the other special values show, is A14.

Case: [values/text-more.kz](../corpus/values/text-more.kz)
```kurz
flags Access { Read, Write, Run }

print(1.0)
print(0.5f)
print(1.50m)
print(90min)
print(Access.Read | Access.Write)
for c in "ab".Chars {
    print(c)
}
```

Case: [values/text-decimal.kz](../corpus/values/text-decimal.kz)
```kurz
decimal Negate(decimal a) => -a

print(1.50m)
print(Negate(0.0m))
print(Negate(Negate(0.0m)))
```

### A11 (assumed, §8) The text of a `float`

A `float` shows the shortest digits that read back as the same `float`, not the digits of the
`double` it would widen to: `0.1f` shows `0.1`, as C# prints it, and not `0.10000000149011612`. This
is a reading, assumed and not decided.
A `float` takes the exponent form from `1E+09` up, as .NET Core 3.0 and
later print a `float`: `123456790f` shows `123456790` and `1e9f` shows `1E+09` (against the bounds
of a `double`, under which `1e9f` shows `1000000000`); below `1E-04` it takes it as a `double` does
(A14).

Case: [values/text-float.kz](../corpus/values/text-float.kz)
```kurz
print(0.1f)
print(2.5f)
print(123456790f)
print(1e9f)
```

### A12 (assumed, §8) The text of a duration

A duration shows its value split into units from `days` down, those of L14 and the two below a millisecond named below, each unit at most
once and a unit whose count is zero left out: `90min` shows `1h 30min`, `3600s` shows `1h`, and the remainder below a second shows its
milliseconds, `1500ms` as `1s 500ms`. Zero shows `0ms`. A remainder below a millisecond shows its microseconds and nanoseconds the same way,
`1s 250us` and `1us 500ns`, when no formatting is chosen (against rounding or cutting to milliseconds); a formatting that can be chosen is a
question the record lists (section 14); `us` and `ns` are units of a literal as well (L14). A negative duration shows `-` before the whole:
`-1h 30min`. The case of A8 shows the split for `90min`. A size is an integer (L14) and shows its digits, `1.5kb` as `1536`, which the case
of L14 shown below prints as well. This is a reading, assumed and not decided, and so
is that it is the remainder below a second that shows in milliseconds.
*(assumed: that sentence)*

Case: [values/text-duration-sub-millisecond.kz](../corpus/values/text-duration-sub-millisecond.kz)
```kurz
print(1.00025s)
print(0.0000015s)
// with no formatting chosen, the remainder below a millisecond shows in microseconds and nanoseconds (A12)
```

Case: [source/unit-literal-fraction.kz](../corpus/source/unit-literal-fraction.kz)
```kurz
print(1.5s)
print(0.5h)
print(1.5kb)
```

Case: [source/unit-literal-micro.kz](../corpus/source/unit-literal-micro.kz)
```kurz
print(250us)
print(1500ns)
print(0.5us)
print(1us)
```

Case: [values/text-duration.kz](../corpus/values/text-duration.kz)
```kurz
print(1500ms)
print(0ms)
print(-90min)
print(3600s)
```

Case: [values/text-longduration.kz](../corpus/values/text-longduration.kz)
```kurz
longduration Plus(longduration a, longduration b) => a + b

print(200000days)
print(Plus(200000days, 1ns))
print(-200000days)
```

### A16 (decided, §8) The text of a timestamp

A `timestamp` and a `longtimestamp` show their instant in UTC as RFC 3339 writes it,
`2026-10-28T09:30:00Z`: the fraction of a second in groups of three digits, as many groups as hold it
and none for a whole second, `09:30:01.500Z`, `09:30:01.000250Z`, `09:30:00.000000001Z`, and a year
outside 0000 to 9999, which only a `longtimestamp` reaches, with its sign and at least four digits,
`+10000-01-01T00:00:00Z`, `-0001-12-31T23:59:59Z`, as Rust's `chrono` writes them, the expanded years
of ISO 8601, which RFC 3339 does not have (§8, against leaving the text open, nine digits always and
the count of nanoseconds since 1970, then against the fewest digits and against six digits of a year
as JavaScript writes them). The instant counts from 1970-01-01 (T24) *(assumed: the calendar, the
Gregorian one before its introduction as well, with no leap second and a year 0 before the year 1, as
chrono and Unix time count)*. A timestamp is made of a number by
`timestamp.FromUnixSeconds` and `timestamp.FromUnixMilliseconds` (T38), or by a read through a
pointer (R10, R14), which the cases below take.

Case: [values/text-timestamp.kz](../corpus/values/text-timestamp.kz)
```kurz
void Show(long nanoseconds) {
    long bits = nanoseconds
    raw {
        print(*Ptr<timestamp>(&bits))
    }
}

Show(0)
Show(1793179800000000000)
Show(1793179801500000000)
Show(1793179801000250000)
Show(-1)
```

Case: [values/text-longtimestamp.kz](../corpus/values/text-longtimestamp.kz)
```kurz
void Show(long nanoseconds) {
    long bits = nanoseconds
    raw {
        longtimestamp epoch = *Ptr<timestamp>(&bits)
        print(epoch + 2932897days)
        print(epoch - 719528days)
        print(epoch - 719528days - 1s)
    }
}

Show(0)
```

### A13 (assumed, §8) The text of a set of flags

The names show in the order of their declaration, whatever the order in which the set was combined,
and the empty set (D17) shows `None`: `Access.Write | Access.Read` shows `Read |
Write`. This is a reading, assumed and not decided.

Case: [values/text-flags.kz](../corpus/values/text-flags.kz)
```kurz
flags Access { Read, Write, Run }

print(Access.Write | Access.Read)
print(Access.None)
```

### A14 (assumed, §8) Which C# a `double` prints like

"What C# prints" is what .NET Core 3.0 and later print with the invariant culture, which is the
shortest digits that read back as the same number (A4) where .NET's text reads back (below), with
`.` as the separator: an exponent form
for a nonzero magnitude of `1E+17` or more or below `1E-04`, so that `1E+16` shows `10000000000000000`,
`1E-05` is the first power of ten below that bound it shows and `0.0001` the last without it, `0` for
zero, `-0` for a negative zero, `Infinity` and `-Infinity` for the infinities, and `NaN`. Older .NET
and other cultures print some of these differently (`0` for a negative zero, a `∞` sign, a `,`,
`1E+15` for `1e15`), and none of that is meant. This is a reading, assumed
and not decided, but for the bound `1E+17` (below);
so is that the exponent form
starts below `1E-04`, at `1E-05` for the powers of ten.
*(assumed: that sentence)* The bound `1E+17` is decided,
the one .NET has: .NET 10 writes `1e15` as `1000000000000000`, as
the source of .NET Core 3.0 has it, where the exponent form starts when the part before the point
would take more places than 17 and than the count of the digits; against keeping `1E+15`, the bound
of .NET Framework's shorter format, which this rule named before. Where .NET writes a text that does
not read back as the value, as .NET 10 writes the power of two `2.9802322387695312E-08` as
`2.980232238769531E-08`, the text is the shortest digits that do, as A4 says, the nearest to the
value among them, as Ryu takes them. *(assumed: A4's digits over such a text of .NET's, which .NET
promises to read back, and the nearest among them)* Of two such texts equally near the
value, the text is the one whose last digit is even, as Ryu and Rust's `ryu` crate take it: 2^-25,
`2.98023223876953125E-08`, shows `2.9802322387695312E-08` and not `2.9802322387695313E-08`.
*(assumed: the tie)*

Case: [values/text-double-special.kz](../corpus/values/text-double-special.kz)
```kurz
double z = 0.0
print(1e16)
print(1e17)
print(0.0001)
print(0.00001)
print(-0.0)
print(1.0 / z)
```

### A15 (decided, §8) A private `Text()` used by `print` or an interpolation inside its class

`print` of an instance inside the class, and an interpolation of one there (L6), reach `Text()` the
way a use from outside does, through the text of the value and not as a call of the member, so a
`Text()` without `pub` is `not-visible` there too (A9 for the use from outside). A9 covers the
inheritance and the `pub`, not the place of the use;
this rule stands against one under which a private `Text()` has two
meanings. The cases: one for `print` and one for an interpolation.

Case: [classes/text-private-inside.kz](../corpus/classes/text-private-inside.kz)
```kurz
class Counter(int Count) {
    string Text() => "counter {Count}"

    pub void Show() {
        print(Counter(2))
    }
}

Counter(1).Show()
```

Case: [classes/text-private-inside-interpolation.kz](../corpus/classes/text-private-inside-interpolation.kz)
```kurz
class Counter(int Count) {
    string Text() => "counter {Count}"

    pub void Show() {
        print("{Counter(2)}")
    }
}

Counter(1).Show()
```
