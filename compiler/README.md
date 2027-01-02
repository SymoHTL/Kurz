# The Kurz compiler

The compiler reads the language the reference under `reference/` states, rule by rule, and the
corpus under `corpus/` is what it is measured against. This directory holds a .NET solution:

- `Kurz.Compiler/`: the library. `Text/` reads a source file (L1: UTF-8, a byte-order mark
  skipped, the two-byte line break of Windows editors read as one, in a `"""` block too), `Syntax/`
  turns it into tokens and a syntax tree (the syntax of chapters 1 to 11: every declaration,
  statement and expression form the reference shows; and chapter 21's keywords, each use where a
  statement stands filled from its template, the section "What the parser fills of a keyword", chapter 22's `parallel` block and chapter 23's `requires` and `ensures`), `Semantics/` checks a tree the parser read
  without an error against the rules of chapters 1 to 3, 5, 6, 8 to 10, the raw forms of 11 and
  the calls on files of 13, the hashes and the random bytes of 14 and, of 21, the grant `keywords` and the names a template reads (J7, J10), and 22's `parallel` block and parallel view and 23's contracts (the section "What the checker reads" below) and says `not supported` to a construct of the
  other chapters, and keeps what it found out, node by node, for a code generator
  (`Semantics/SemanticModel.cs`: the type and constant of every expression, the variable or
  function every name means, the variable every declaration makes, the function every call picks
  with the parameter each argument fills, what every lambda captures), `Emit/` turns a program the
  checker read in full, with the runtime of its target, into LLVM's IR (the section "What the
  emitter emits" below), `Corpus/` reads the header of a corpus case in the shape `reference/00-about.md`
  states, its grant line among it (R7), and `Build/` finds the clang of the release of LLVM the
  compiler pins, carries and checks the runtime, builds a program from its source to an executable,
  makes the places `run` and `exec` build and run a program in, and is the command (the section
  "The command" below).
- `Kurz/`: the command `kurz`, one line over `Build/Command.cs`.
- `kz/`: the compiler written in Kurz, its stage 1 (the section "The compiler written in Kurz").
- `Kurz.Compiler.Tests/`: xunit tests. Every program the lexer, parser and checker tests read
  stands inline in the test, and the corpus suite reads the cases where they lie, under `corpus/`:
  the tree gate admits no `.kz` file under `compiler/` but the files of the compiler written in
  Kurz, in `compiler/kz/` alone. That suite runs every corpus case through
  the front end, and every case the front end reads clean through the checker, and checks that
  the errors each reports are exactly the ones the case's header expects of it, the checker taking
  the grants of the case's `// allow:` line as a project file would give them (R7); a case that
  uses a construct the checker does not read must get `not supported` and no error from it.
  A second suite walks the tree of every corpus case the checker reads without a diagnostic and
  checks that the checker's record of it holds an entry for every node a code generator reads,
  and takes, program by program, what each kind of entry holds.
  A third suite takes the clang search over a path and a Program Files directory it makes, with
  the answers to `--version` it gives, and over this machine's own environment; a fourth runs the
  command `kurz` as a process, and in the test's own process with a clang search it gives; a
  fifth checks the runtime under `runtime/` and the standard library under `std/` (the section "The
  runtime" below). A sixth builds
  every corpus case that expects a run with the pinned clang and runs it, and checks what it
  prints, its exit code and its error line against the case's header, then builds and runs it again
  under an allocator that makes every block it frees inaccessible, but for a case that allocator
  cannot hold, which it lists with why (`RunTests`); a seventh
  builds the programs that pin what no case can, a refused write and a refused allocation among
  them (`EmitterTests`), and an eighth those of data values and unions, with the width of a tag and
  the copy of a block before a write (`DataTests`); a ninth makes and removes the places of `run`
  and `exec` under a directory of its own (`PlaceTests`); a tenth runs the suites' probe, below, on
  programs it writes (`ProbeTests`); an eleventh holds the compiler written in Kurz to this one (`SelfHostTests`, the section
  "The compiler written in Kurz"); a twelfth runs the tests of the repository's packages, `kurzdb` and `json`, with
  `kurz test --release`, holds the count of each, builds a program for each kind of type that is no key, no row or no list of
  tables of `kurzdb` or that a document of `json` has no form for and expects its error, runs a program that uses either from a folder of
  its own, and runs the actors of `kurzdb` and a program's store on several threads (`PackageTests`);
  the compiler written in Kurz runs the same tests, held to the same counts (`SelfHostTestsBeside`).

## Building and testing

The SDK is pinned in `global.json`, every package in `Directory.Packages.props` at an exact
version in NuGet's bracket form, and `NuGet.config` names the one package source; a restore runs
in locked mode against the lock files beside each project, and audits no advisory feed
(`NuGetAudit` is off in `Directory.Build.props`: that data comes from the network, and no file
pins it).

    cd compiler && dotnet test Kurz.sln -c Release -p:RestoreLockedMode=true --disable-build-servers

From inside `compiler/`: the dotnet host reads `global.json` from the working directory and its
parents, not from the directory of the solution it is given, so the same command from the
repository root would run whatever SDK the machine has. `--disable-build-servers` leaves no
MSBuild node and no compiler server running after the command, so that the gate's timeout can end
the run.

The gate `compiler-tests` (`tools/compiler_gate.py`) reads `NuGet.config` as XML and refuses it
when it is missing, is not well-formed, does not open its package sources with `<clear />` or maps
no package pattern to a source; runs that command from inside `compiler/`; refuses a failed or a
skipped test, a run with fewer passed tests than its floor, no summary line, a non-zero exit with
no failed test, a missing `dotnet` and a run out of time; then runs `kurz --version`, the command
the test run built, prints what it wrote and refuses an exit code other than 0, which the command
gives where it refused the clang it found or found none, and a 0 with no line that names the clang's
release; and is part of every gates run.

The suites need the clang of the pinned release on the machine that runs them, as every build
does (design record, section 2): on a machine without it, the test of this machine's search, the
tests of the command's `--version` and `build` and every test that builds a program fail, the last
with the command's own lines, and the gate fails on `kurz --version`. The image the `gates` job runs in has it, and so does a local run of the gates in
that image (`knowledge/the-gates-job-runs-in-its-image.md`); the workflow `compiler-windows`
installs it on every run.

The test assembly is also a command, the suites' probe of a program in a file: after a test run,
from inside `compiler/`,

    dotnet Kurz.Compiler.Tests/bin/Release/net10.0/Kurz.Compiler.Tests.dll <file> [--fenced] [--grant <name>]...

builds the program with the runtime of this machine's target, or with `--fenced` under the
allocator that makes every block it frees inaccessible, ends every block at a page it makes inaccessible and holds `Free` to
the size its block was allocated with (`ListTests.Fenced`, the allocator of `--allocator fenced`), runs it as the suites run a
program, and prints what it wrote, what it wrote on its error stream and `exit <code>`; its own exit code is 0 where the
program ran, 1 where the program has errors, which it prints, and 2 for an argument it does not read or a file it does not find
(`knowledge/a-probe-under-the-fence-is-a-command.md`). The test host runs the suites through an
entry of its own, so the assembly's entry (`Probe.cs`) is the command's alone.

`programs/` holds the programs that the tests of the C# compiler give it as strings, one under the
other in twelve files, so that the compiler written in Kurz is held to the same ones (issue 31).
The line before each says what each compiler finds in it: `//// ok`, or `//// LINE ID, LINE ID`, an
error once for a line and those of one line by their ids, and behind ` | kz: ` what the compiler
written in Kurz says where that is something else, `LINE not supported` for a form it does not read.
`ProgramTests` holds the first part, the `test` blocks of `kz/tests-programs.kz` the second, both for
equality, so that a program the compiler written in Kurz learns to read turns its line red too. A
change that moves many lines writes them anew, from the root of the repository,

    KURZ_PROGRAMS=write kurz test --filter "issue 31" compiler/kz

for the second part, and the same variable before `dotnet test ... --filter ProgramTests` for the
first. A run that wrote is red, so that it is not taken for one that held the lines; the one after
it is green, and the pull request shows what moved. Left out of what the tests gave were the
programs `kurz` does not support itself, 561 when they were gathered, 76 of more than 5,000 bytes,
which tests generate to reach a limit, one that holds a carriage return, three with a line that
starts as such a line does, and nine that were empty or stood there twice.

`runs/` holds the programs that those tests build and run, 859 in seven files, each as a case file of
the corpus behind a line with the build it is run in: `//// plain`, `//// release`, `//// fenced` or
`//// counted`, the last two for the allocators that find a block read after it was freed and one
freed never. Its header says what it prints and how it ends, as `kurz` built it in its test, and
`Stage_1_runs_the_programs_this_suite_runs` runs all of them as the compiler written in Kurz builds
them. It only starts that compiler, which reads the files and runs their programs itself
(`kz/recorded.kz`, issue K1451), for which a folder is named that the programs are written into:

    stage1 runs --into FOLDER compiler/runs/*.txt

The 96 of `06.txt` and `07.txt` were written for that compiler, in tests of their own that built
each with `kurz` too and compared the two runs; they stand in no test any more (issue K1448), what they
print is what both compilers' programs printed, and the line in front of each says what it is there for
and the rules it holds. Most of them run under both allocators: a value let go of twice, or freed while
it is used, ends the one run, and one that is kept ends the other.
A red one is named `01-479.kz`: the program at line 479 of `runs/01.txt`. Left out are the
programs whose output another run or machine changes, by the order of a map, a time, an address or
the memory they take, and four with the path of a drive, which the tree gate takes for a machine's.
Those that hold on Linux alone are built and run there alone: they call C functions that Windows has
not, read what Linux alone has, print its number of an error, recurse as deep as its stacks reach, or
run out of stack, which on Windows ends the process without a line (design record, section 6). On 64-bit Arm those with an `asm` or an intrinsic are left
out, which were gathered on x86-64.

That compiler runs the corpus by itself too:

    stage1 corpus [--release] corpus

does what its `test` does with a folder of case files, but gives each case the grants of its own
`// allow:` line, which grants nothing to a case of a user (R7), and runs no case of the other system
whose C functions this one has not, nor on 64-bit Arm one with an `asm` or an intrinsic of x86-64 that is
`not supported` there. The cases marked `// build: release` run with `--release`.
`Stage_1_runs_a_folder_of_the_corpus_with_the_grants_its_headers_name` holds it on one folder.

`sessions/` holds the starts of the command that those tests make, 439 sessions in eight files (issue K1436). A session is a folder
with its files, the commands started in it one behind the other, and what each says, leaves and ends with, as `kurz` did it in
its test, or where the two commands differ on purpose as the one written in Kurz does it:

    //// Exec of a program that fails says so (CommandTests)
    $ kurz exec "throw \"no\""
    ! exec:1: no
    ? 1

The top of `kz/sessions.kz` names each mark. `The_command_written_in_Kurz_answers_the_sessions` replays all of them
with the command written in Kurz, on Linux, whose paths and errors of the system they hold, as the image of the gates
job gives them, which has `lld` and `llvm-profdata`, and with `CI` taken out of what a command gets, so that a line that
means it says `CI=true`. What another run or
machine changes, a time, a hash or a drawn seed, is a word in them, `<time>` and the like (`SteadyText`). Of the 845
starts that the tests made, 92 are left out, beside which a file stands that is no text or that their test takes
away between two of them, and so are nine sessions whose text another run changes or that hold the text of the
runtime: a drawn seed that decides the order of the tests, a count of tries within a time, a count of bytes, the
corpus itself and five of `kurz runtime-ir`. A change of what the command says writes them anew, FOLDER being a new one and
`COMMAND` the command that is right, here `kurz`:

    stage1 sessions --write --into FOLDER compiler/sessions/*.txt -- COMMAND

The sessions where the two differ on purpose keep their lines then: the eight that hold `not found: PATH`, for which `kurz`
passes on a sentence of .NET, the one of `--timings` with the phase `check and emit`, and the one of a C function called without the grant
`native`, which `kurz` follows with a second error on `raw`. No file is written that has a session whose command did not start.

## A release

The compiler written in Kurz is one file, `kurz`, which holds the sources of the library and of the runtime. A release of this repository
has it for x86-64 Linux, 64-bit Arm Linux and x86-64 Windows, each in an archive with the licence, beside `SHA256SUMS` (design record, section 2,
"Releases"; issue 70). On a machine:

1. Unpack the archive of its system and put `kurz` on the path.
2. Install clang of the LLVM major the compiler pins, which `kurz` calls for each build: the first on the path that bears the major in its name, `clang-23`, else the
   first `clang`, and on Windows the one that LLVM's installer puts under the program files after them.
3. `kurz --version` names the compiler and the clang it found, and `kurz run hello.kz` runs a program.

clang links with files of the system: the linker and the C library's files on Linux, glibc 2.34 or a newer one among them, and the C++ build tools
and the Windows SDK on Windows.

`.github/workflows/release.yml` builds and publishes one, through `tools/release.py`, whose docstring is the list of what a file passes before it goes
out; `knowledge/a-release-is-one-dispatch.md` is the walk. `kurz build --release compiler/kz` is the same build on a machine that has a `kurz`:
`compiler/kz/project.kz` names the folders the file takes in and the grants its source needs.

## The command

`kurz --version` writes one line on standard output, as `rustc -V` writes one: the compiler's
version, the major release of LLVM the compiler pins, and the clang it found with that clang's
release. It exits with 0. `kurz --version --verbose` writes the same on lines of their own, as
`rustc -vV` does (design record, section 2):

    kurz 0.1.0 (LLVM 23, clang 23.1.4 at /usr/bin/clang-23)

    kurz 0.1.0
    LLVM version: 23
    clang: /usr/bin/clang-23
    clang version: 23.1.4

The compiler accepts one major release of LLVM, `Clang.PinnedMajor` in `Build/Clang.cs`.
`tools/lint_ci.py` holds the CI image and the Windows job to it.

The search tries three places, in order (design record, section 2):

1. `clang-23` on the path;
2. `clang` on the path;
3. on Windows, `clang.exe` in `LLVM\bin` under the directory the `ProgramFiles` variable names,
   where the LLVM installer puts it.

The search resolves each name through the path's directories itself and runs the file by its full
path, so the places the operating system would search beside the path play no part. It asks the
file it found for `--version`.

The first place that holds such a file decides, and a refusal ends the search there (the
record's assumed reading). A file that gives no answer is refused with what stopped it: it did not start,
it ended with another exit code than 0, or it did not end within 30 s (issue K1048). Three answers are refused too:

- a clang of another major;
- Apple's clang, whose version is Apple's own and names no LLVM release;
- a file whose answer names no clang release.

A refusal, or a search that found nothing, does three things:

- it writes on standard output what the command knows before the clang: `kurz 0.1.0 (LLVM 23)`,
  or under `--verbose` the first two lines;
- it writes the failure on standard error, in the record's form of the command's own failures;
- it exits with 1.

The failures read:

    error: clang 20.1.2 is not LLVM 23
      note: found at /usr/local/bin/clang
      help: install LLVM 23, ahead of this clang on the path

    error: the clang found is Apple clang, whose version names no LLVM release
      note: found at /usr/bin/clang
      help: install LLVM 23, ahead of this clang on the path

    error: no clang found
      note: looked for clang-23 and clang on the path
      help: install LLVM 23

The one of a file that gave no answer names no other clang, since nothing is known of its release:

    error: the clang found gave no answer to `--version`
      note: found at /usr/local/bin/clang-23
      note: it ended with the exit code 127 and wrote:
        clang-23: error while loading shared libraries: libLLVM.so.23.1
      help: check that `/usr/local/bin/clang-23 --version` runs

On Windows the note of a search that found nothing also names the installer's directory. On the
Windows runner a child process read `ProgramFiles` as the system's folder whatever its parent set,
so a test cannot move that directory through a child's environment
([a Windows child gets its own Program Files](../knowledge/a-windows-child-gets-its-own-program-files.md)).

`--verbose` stands before or after `--version`, as rustc takes `-v` and `-V` in either order.

`kurz build [--release] [--lines] [--cpu name] [--allocator fenced|counted] [--limit bytes] [--warnings-as-errors] [--report] [--report copies] [--timings] [--fine-timers] [--target name] file.kz [-o output]` builds the program for the machine that
builds, or for the one `--target` names, the test build unless `--release` says otherwise, a release build with the line tables a test build has where `--lines` says so, into the executable beside the source, named after it, `hello.exe` on Windows,
or where `-o` says (design record, section 2). It writes over an executable that is there, writes nothing on standard output but under `--report`, whose lines, one for each `cache` declaration, it writes there after a build that succeeded (J16),
under `--report copies`, whose lines, one for each place that copies or allocates (E10), follow them, and under `--timings`, whose lines come last, and exits with 0. A program the compiler refuses gets its lines on standard error, one per
diagnostic in the order of their lines, but an `asm-refused` line in the order LLVM meets its `asm` (R11), and no executable, and the command exits with 1:

    hello.kz:2: assign-immutable: `x` was declared without `mut` (V7)
    hello.kz:3: unknown-name: no `y` is visible here (V10)

The file is named as the command line gave it. `build`, `run` and `test` also take a folder that holds `project.kz`, or that
file for its folder, or, with nothing named, the current folder where it holds one: the folder's own `.kz` files and those of the folders inside it are one program (F10), but for a folder with a `project.kz` of its own, one whose name starts with a dot and one that is a link,
and the executable is named after the folder, without a `.kz` at the end of its name, and written into it. `ProgramPath` (`Build/`) reads the files in the order of their
paths and `SourceText.FromFiles` joins them into one text whose lines run on, so that the checker, the emitter and every order by a line
read a program of several files as one of one file; `SourceText.Place` gives the file and the line in it of a line of that text, and
what the compiler writes with a line goes through it: a diagnostic, a line a message names, the place in an error line and a trace, a log
entry's category, a test's line and the line tables. The parser reads each file to its own end, so that no construct runs on into the
next file. `FolderTests` holds these on programs of several files, since a corpus case is one.

A folder inside the project is a namespace, and `Folders` (`Semantics/`), between the parser and the checker, gives each name that one declares at the top the
folder's path in front, with a character between them that no text of a program holds, and to each name of the program that means it, by the `use` lines of its file, the same. The
checker and the emitter so read one program whose names are apart; what the checker asks about folders beside that, whether a place sees a type or a
member without `pub`, stands in `Checker.Folders.cs`. A text for a person reads a name back (`Folders.Bare`, `Folders.Shown`), and so does the trace on Linux, which
has the folder in its symbols. A line of `project.kz` that names a package is `not supported`, and the build stops there, so that no `use` of one is read. `not supported` are a `keyword` in a
folder inside the project, and a variable there with a name that the project's own folder declares at the top.

The command grants a folder's
program `raw`, `native` and `keywords` where its `project.kz` holds the lines `allow raw` (R7), `allow native` (R16) and `allow keywords` (J10), one grant to a line and, beside `embed "../pages" as "pages"` (S43), the
lines it reads there, and a program of one file none: one that needs a grant it lacks is refused with the grant's error, which names the line. It refuses to
write over its source and over a directory, as rustc does, and those refusals, an output in a
directory that is not there, a source it cannot read, a machine it has no runtime for and a clang
that did not build the program are its own failures, in the record's form, each exiting with 1:

    error: the executable would be written over its source
      note: both are hello
      help: name another output with -o

    error: the output is a directory
      note: out is a directory
      help: name a file with -o

    error: the output's directory does not exist
      note: <the directory's full path> is not there
      help: name a file in a directory that exists with -o

    error: the source cannot be read
      note: <what the system said, the file's full path in it>
      help: name a Kurz source file that can be read

    error: no runtime for this system
      note: the runtime has a directory for 64-bit Linux and one for 64-bit Windows
      help: build on 64-bit Linux or Windows

    error: clang did not build the program
      note: /usr/bin/clang-23 exited with 1 and wrote:
        <what clang wrote>
      help: check that the clang found runs; the compiler accepted the program, so a clang that runs and fails on it is the compiler's defect

The search for clang runs after the program was accepted, and its failures are those above. The
build writes the IR into a directory of its own under the system's temporary directory, which it
removes after clang's run.

Without `--cpu` the build is for the baseline of the machine's architecture, on x86-64 the CPU every x86-64
machine is, with SSE and SSE2; `--cpu name` builds it for the CPU clang knows by that name, `native` the
machine's own (design record, section 2): clang gets `-march=name` on x86-64 and `-mcpu=name` on Arm, as rustc
passes `-C target-cpu` to LLVM, and a test of a class of intrinsics the CPU has is the constant `true` (R18,
below). Once the program was accepted the command asks the clang found about the CPU: the macros it defines
for it, `-E -dM` of an empty C file, name the classes it has (`__SSE4_1__` for `X86.Sse41`, `__SHA__` for
`X86.Sha`), and the features its driver passes for it, `-###`, are kept for the functions compiled for more
classes (below). For a CPU named by its name the driver passes none, the name carrying them to LLVM; for
`native` it passes the machine's. An executable built for a CPU with sets beyond the baseline checks them when
it starts, before the program's first statement (R18, below). The question's failures are the command's own,
the first with clang's release and the target it builds for, the second where clang
fails on the question otherwise:

    error: clang 23.1.4 knows no x86-64 CPU named `pentium9`
      note: `clang --target=x86_64-pc-linux-gnu --print-supported-cpus` lists the ones it knows
      help: name one of those, or native

    error: clang did not answer which CPU `native` is
      note: /usr/bin/clang-23 exited with 1 and wrote:
        <what clang wrote>
      help: check that the clang found runs

and two the start check adds (section 13, the words this directory's), for a set clang gives the
CPU that the start check's table does not read, which no CPU of clang 23 has, and for a CPU beyond
the baseline on a 64-bit Arm machine, where no check is built:

    error: clang 23.1.4 gives the x86-64 CPU `later` a set the start check cannot read, `__AVX512NEXT__`
      help: name a CPU without it, or none

    error: not supported: `neoverse-v2`, a 64-bit Arm CPU with sets beyond the baseline, which no start check reads (R18)
      help: build without --cpu

`kurz run [--release] [--lines] [--cpu name] [--allocator fenced|counted] [--limit bytes] [--warnings-as-errors] file.kz` builds the file as `build` does and runs it, and `kurz exec
[--release] [--lines] [--cpu name] [--allocator fenced|counted] [--limit bytes] [--warnings-as-errors] "program text"` builds its argument and runs it, the argument's lines named `exec` in
a refusal and in a failure the program reports (`exec:2: unknown-name: ...`, `error: overflow at exec:2`) (design record, section 2). Each builds into a place of its own, `place-` and 32
hexadecimal digits, under the directory `kurz` in the user's cache directory as Rust's `dirs` crate names it: on Linux the directory `XDG_CACHE_HOME` names where it is an absolute path,
else `.cache` under the home directory, which is `HOME` or the user database's entry, and on Windows the known folder LocalAppData, each taken as the system names it, whether or not it is
there, as `dirs` takes it. On Linux the directory `kurz` the command makes and every place are the user's alone, 0700. A place holds the lock file `lock`, which the command opens so that no
child inherits it, takes the lock of, `flock`'s on Linux and `LockFileEx`'s on Windows, waiting for it, and writes the mark `kurz place 1` into before anything else is written to the place;
the executable is `program`, `program.exe` on Windows, beside the build's other files. The program runs in the caller's directory with the words after the command's first `--` as its
arguments, each as it was given (S13), and with the command's standard input, output and error; while it runs, the command ignores Ctrl-C, and on Linux SIGQUIT, so that the program alone
ends by them. The command then removes the place, its other files first and the lock file last, and ends with the program's exit code, on Linux 128 and the signal's number where a signal
ended the program, 130 for Ctrl-C. At its start, before the build, it removes every place whose lock it can take and whose lock file holds the mark and nothing else, a place a run cut short
left, and leaves a place whose lock file is missing or holds anything else alone, and a link among the places, which it never follows. A removal that fails is passed over without a word. A
program refused, or a source not read, makes no place and ends the command with 1, as do the failures of `build` above that a run shares and these, the first on Linux
and the second on Windows:

    error: no directory for the command's places
      note: XDG_CACHE_HOME is not set to an absolute path, and no home directory is found in HOME or the user database
      help: set HOME, or XDG_CACHE_HOME to an absolute path

    error: no directory for the command's places
      note: Windows names no LocalAppData folder for this user
      help: run the command as a user with a profile

    error: the place for the run cannot be made
      note: <what the system said>
      help: check that <the directory of the places> can be written

    error: the built program cannot be started
      note: <what the system said>
      help: check that programs may run from <the directory of the places>

`CommandTests` and `PlaceTests` pin these. That the command outlives Ctrl-C and SIGQUIT, and that
no child inherits the lock file, they check on Linux alone, reading `/proc`: on Windows nothing
checks either.

`kurz test` of a folder without `project.kz`, or of a file whose first line starts with `// expect:`, reads case files (Y13):
`CaseRunner` in `Build/` lists them, builds each with `Builder` in a directory of its own in the command's place, runs it and
holds it to its header, at most `--jobs` built or run at once, and `TestRunner` writes the counts and the events. The verdict on
a run, `CaseRunner.Ended` and `CaseRunner.Tested`, is the one `RunTests` holds each corpus case to, beside what no header
writes: the traces, the text of a loop, the calls an actor's start keeps out, the lists of cases for one system's C library, and
the run under the fenced allocator. A `// allow:` line grants nothing there (R7), since a grant is one of a `project.kz`, so
a case of the corpus that needs a grant fails under the command; a program of several files in the folder has the grants of its own `project.kz`. `CaseRunnerTests` holds the folder's run, its text, its events,
its exit codes and each way a case fails.

`kurz test [--release] [--lines] [--cpu <name>] [--allocator fenced|counted] [--limit <bytes>] [--warnings-as-errors] [--seed <N>] [--seeds <N>] [--inputs <N>] [--fuzz <time>] [--explore [<N>]] [--max-schedules <N>] [--schedule <text>] [--jobs <N>] [--filter <part>] [--only <tag>]...
[--exclude <tag>]... [--allow-skips] [--accept] [--mutate] [--watch] [--changed] [--coverage [--lcov <file>] [--html <folder>]] [--format text|json] <file.kz>` of any other file builds the file's tests in
place of its top-level code, which does not run, once, in a place of its own, and starts the built program once for each test
the options pick that writes no `skip` (Y18),
at most `--jobs` at a time, by default the logical CPUs .NET reports (`Environment.ProcessorCount`), with no word for the program:
`--`, an argument and an option after the file are the usage's, since a test reads no `args` (Y2, F17, Y11, Y12). The runner,
`TestRunner` in `Build/`, names the test a process runs by `KURZ_TEST`, the test's index in the order of the file, with a row's index after it, `3.2` (Y17), and runs each
process through `Processes.Bounded`, with the command's environment, its directory and an empty standard input, held to the
test's bound of time, 60 s or the one it writes after `within`, at which the process ends with its whole tree
(`Process.Kill(true)`) and the test fails with `call-timeout "timed out after <bound>"` at its line (Y16). A process that wrote
its result line last and ended with 0 passed, one that wrote its `FAILED` line and its words and ended with 1 failed with those
words, and any other end, an error that ends the process among them, fails with `callee-crashed "the test's process ended with
exit code <code>"` at the test's line (Y12). For each test, in the order of the file whatever order the processes end in, it
writes `test "name" ... ok` or `test "name" ... FAILED (seed 1234)`, the seed of the run, then the words of a failed test, then
what its process wrote on standard output and then on standard error, each line indented by four spaces, on the command's
standard output as UTF-8 whatever the locale names, and on a console of Windows as UTF-16 by `WriteConsoleW`, whatever its code page (`Program.cs`), and then the counts,
`2 tests: 1 passed, 1 failed, 0 not run`, `1 test:` for one (Y3), and ends with 0 where every test passed and 1 where one failed.
The corpus runner runs a case of `// command: test` through the same runner, with the seed 0 and no option (`TestRunner.Write`). A program the checker accepts with no test and no sample of documentation gets
`error: no test in <file>` and a `help:` line naming the form, and the exit code 1 (Y4).
The fenced blocks of the `///` comments run after the tests (Y19): the lexer keeps those comments (`Lexer.Documentation`), and `DocSamples` in
`Build/` finds the blocks and names each as an entry of the run. The runner builds each picked one in its turn of `--jobs`, in a directory of
its own: `SourceText.With` puts the block after the text of the program as a part whose lines are named by those of its file, and
`DocSamples.AsTest` makes its statements the one test of that program and takes the tests and the values for the run out. So a run costs one
build more for each block, and a block marked `error <id>` calls no clang but for `asm-refused`. The text is read once more for its
comments where it holds `///`. `DocSampleTests` holds the names, the marks, the fences, what a block sees and the words of each failure; no test holds a block to its bound of time or to the seed.
Where the program has values for the run (Y15) and a test the options pick runs, `ValuesStart` in `Build/` starts the program once
before the first test, with `KURZ_TEST=values` and `KURZ_VALUES` naming a file it made beside the program for the account alone.
That process computes the values, writes each to the file as the count of its bytes, eight of them, and the bytes, and ends with 0;
each test's process gets `KURZ_VALUES` too and reads them. The runner reads the counts alone, so that a start that failed names the value that was running. `RunValueTests` holds the form, the
checks, the start, its failures and the bytes of every shape of value under each allocator.
`check snapshot(value)` (Y20) is a statement of its own (`SnapshotStatement`), which holds where its stored text stands in the source.
`Snapshots.Of` in `Build/` reads the stored texts, the literals and the `.snap` files, before the emitter, which puts them into the program
as constants, so a test's process opens no file to compare. The runner gives it `KURZ_SNAPSHOTS`, one of the words `compare:` and `accept::`
and the path of an empty file, and the process writes each text that differs, or under `accept::` each text, to it once its test ended:
the check's number and the count of the bytes, eight bytes each, and the bytes. `Snapshots.Around` makes the words under the test of them,
with `SnapshotText` for the literals and the lines that differ, and `Snapshots.Store` alone writes a source or a `.snap` file, after the
last test of the run, each through a new file and a rename, after it held the file to what the build read and parsed the edited source with
the other files of its program. `PinnedUnicode` says which character is a letter or a digit and which no terminal shows, from the tables of
`CaseTables` and not from .NET's, whose version is that of the machine's runtime. The process run by hand, without the
variable, fails with the words of its `check` alone. `SnapshotTests` holds the forms, the files, the words and what is not stored, and
`FolderTests` a source with a keyword of another file; no test holds a write that fails, a source that is a link, or that process run by hand.
`kurz test --seeds N` (Y22) builds the program once and starts it once for each test and seed: `SeedSweep` in `Build/` hands the
runs to the threads of `--jobs`, the seeds of one test beside one another, and gives the result of a test's lowest failing seed,
whatever order the processes end in. The table of a program's tests holds the hash of each test's name, and the runtime makes the
test's seed from it and the run's, which `SeedRead` takes from `KURZ_SEED`, the build's where the variable is not set; the runner
always sets it. `SweepValues` starts the program once more for each seed where it has values for the run (Y15), and a sample is
built once for its seeds (`DocSamples.Build`). `SeedSweepTests` holds it.

`kurz test --explore` (Y22) starts the program once for each order of a test's actors: `OrderWalk` in `Build/Exploration.cs` says
which order runs, from the choices the runs before it made, and `Exploration` runs them beside one another. The runtime takes the
order from `KURZ_SCHEDULE` (`Explored`) and writes each choice, how many stood ready and a hash of their numbers, to the file `KURZ_CHOICES` names (`Chosen`).
It chooses at each take off the run queue (`DrawnTake`) and after a `send` or a `spawn` (`Preempted`), a call the emitter makes in the
build of `kurz test` alone. `--schedule` runs one order. `OrderWalkTests` and `ExplorationTests` hold it.

`mock X with Y` (Y9) is made in the tree. The checker reads the program with its real types, then `Mocks` in `Semantics/` takes each distinct set of swaps: `ThrowSets.ReachedBy`, the walk
of the call graph the throw sets and the call loops read, says what the set's tests reach and which members of `X` they use, which are held to `Y`'s one by one, and a second checker reads
a copy of the tree in which `X` is `Y`. In that copy the tests outside the set are empty and keep their place, so that `KURZ_TEST` names a test by one index in every program. An error in
the copy is the swap's: in code no test of the set reaches, the copy is read again with that function's body one that is never entered, or without the function, and in any other place it
is `mock-mismatch`. The checker holds the copies (`Checker.Swaps`), `EmittedProgram.Swaps` their IR, and `Builder.Build` builds those a picked test runs in beside the program,
`program-mock1` beside `program`, where the runner finds them by the number in `TestEntry.Program`. A program with no `mock` is read, emitted and built once, as before. `MockTests` holds
it; no test holds a build of a swap that clang refuses. The compiler written in Kurz makes the swap in the words of the source. It reads the program with its real types, and the graph it
keeps for the loops of calls holds the uses of each `X` too, so that a walk from each test gives what the test reaches and the members to hold to `Y`. For each set of swaps it then parses
the files once more with `Y` for `X` in every word and in the code of every string's holes, but in the declarations of the two, behind a dot and in the `mock` itself. An error in a
declaration that no test of the set reaches lets that declaration go, and the program is read again; any other is `mock-mismatch`. The runner links the programs side by side, at most
`--jobs` at once. Its own tests of `mock` in `compiler/kz/tests-mocks.kz` and `SelfHostTests.Stage_1_swaps_the_types_of_a_mock_as_this_command_does` hold it. The compiler written in Kurz
computes the values for the run (Y15) in a start of the program too, and writes and reads their bytes in the C# emitter's layout, with functions of the module and the runtime's work list.
The start makes the file itself, by the runtime's `OpenOwnFile`, which on Linux gives the account alone the rights to a file it creates, 0600, and on Windows leaves it the rights of the
run's folder (a call of the runtime for the rights). The folder of the run goes at its end, and a run that a signal kills leaves it with the values in it, as it leaves the program. A
program with the swaps of a `mock` reads the values that the program with its real types computed. Its own tests of them in `compiler/kz/tests-run-values.kz` and
`SelfHostTests.Stage_1_computes_the_values_for_the_run_as_this_command_does` hold it.

`kurz test --changed` and `--watch` (Y23) ask `Reach` in `Build/` for one text for each test, a hash of every declaration the test
reaches, by the names its tokens hold; it alone decides that, and `ReachTests` holds the forms of code tried against it. `ChangedTests` and
`WatchedTests` (`Affected.cs`) run the tests whose text no test at `HEAD` has, or none that passed. `Git` asks Git, one process for
each question, with the repository's filters and its monitor switched off, a filter's setting and a submodule's folder whose name is no UTF-8 refused, since no
option and no path could name it, and builds the program at `HEAD` from its blobs, which the
command then checks as it checks the one in the folder. `Watch` holds the loop, the keys and the watcher, with one of the folder above, since .NET tells nothing of the end of the watched one on Linux, `Saves` says what a change of
the folder comes to, and `Processes.Halt` ends the programs under way. `ChangedRunTests` and `WatchTests` hold the
command, and `SelfHostTestsBeside`, whose scenes stand in `SelfHostTests`, a submodule and the variables of a hook of Git, through both compilers' commands; no test holds a folder that the system cannot
watch, or, on Windows, a key, an interrupt and a repository's filter.

`kurz test --coverage` (Y26) counts what the tests run. `Coverage` in `Emit/` reads from the parsed tree the functions of the program and the
texts that have a counter, each statement, block, arm, side of a conditional and lambda body by its place (`SourceSpan`, which the parser keeps on those
nodes), and writes LLVM's mapping of them, which is the same in the program of each `mock`; `Emitter.Count` writes the counter where it emits
such a text, so a construct whose code is emitted at a new place calls it. No count is worked out from others, as clang does it, since every call can
crash. clang links the profile runtime of compiler-rt, whose continuous mode maps the counts to a file at the start of the
program, since a program leaves by `_exit` and a crash or a bound ends it anywhere. `CoverageTools` in `Build/` finds LLVM's two tools and that runtime before the
build, and `CoverageRun` gives each process a file, as many files as tests run at one moment, joins them and makes the table and the events from
the lines `llvm-cov` exports in the form of lcov. Every process counts its own start, in no mapping (`Coverage.Start`), so that a file its process left as it was is
one whose counts are missing. `CoverageTests` holds the report, and `Every_text_of_a_function_that_a_build_emits_counts_its_runs` in it
the emitter, over every program of the corpus.

`kurz test --mutate` (Y21) reads its changes off the parsed tree: `Mutants.Of` in `Syntax/` lists them, each with its place in the
source, which the parser keeps on the nodes a change can meet (`SourcePlace`), and `Mutants.With` makes the tree with one of them,
which `Builder.Compile` hands to the checker in place of the parsed one. `MutationRun` in `Build/` runs the tests with no change, then the mutants on
the threads of `--jobs`, and `FolderCopy` makes the copies of the command's folder and puts one back before each mutant.
`Processes.Stops` holds an interrupt off the command until the run has said its counts. `MutantTests` holds the changes and
`MutationTests` the command, its files, the copies and an interrupt; no test holds a disk that is full.
The parser reads a test's words after its name in any order, each once, `tags` with its names, `skip` with its reason and
`within` with its bound, and the emitter's table of tests (`TestEntry`) carries the value of each test's name, its tags and its
skip; a word given twice, `tags` or a comma with no name after it, a word of a test there being no name, a tag named twice
and `skip` with no reason, a string literal of one line with no hole and at least one character, are `syntax` at the line of the
`test` (Y27). A test with parameters takes `rows` among those words, and each row is a test of the table, its function a call of the
test's with the row's values, its name the test's and the row as written, `"adds" (1, 2)`, so that the checker reads a row as a
call's arguments. The generated inputs of such a test are one entry more after its rows (`TestEntry.Inputs`, Y17): `InputTypes` says which
types have a generator, and where a parameter's type has none a test with rows runs them alone and its entry starts nothing
(`SemanticModel.Ungenerated`, `TestEntry.Ungenerated`), `Emitter.Inputs.cs` emits a function that draws the value of each parameter and calls the test's, and the runtime
holds the draws, runs each input in an actor of its own (`InputsRun`) and makes the one that fails smaller by its draws (`InputLessened`).
The state of all this is one block of the emitted module, which a program with no such test does not have. `GeneratedInputs` in `Build/`
starts the search, reads what it found from a file that `KURZ_INPUTS` names, one record that the process writes over the one before it, and starts the input that failed again, alone, for the lines of its
block. `InputsTests` holds the inputs, the smallest ones and the rows they are printed as; no test holds a file of the run that cannot be written.
Under `--fuzz <time>` (Y26) the same search runs for a time and keeps the inputs that reached new code (`FuzzRead`): the build has clang put a counter
at each edge (`Clang.Fuzzed`), `Emitter.Fuzz.cs` emits the function that clang's start gives them to, the table of the constants
of the source (`Searched`) and, on Windows, the bounds of the counters' section, every function of the runtime, the entry of the search and the helpers the emitter writes carry
`nosanitize_coverage`, and every other one `optforfuzzing`, so that a release build keeps each condition a branch of its own. `Processes.Bounded` holds the test's bound to each input, by the first word of that file, which it reads four times a second.
`FuzzTests` holds what the search finds in both builds, its time, the bound, the refusals and which functions of the IR count; no test holds the
speed of the search, its line on a terminal, the 1024 inputs it keeps at most, a smaller input that takes the place of its source, the 65536 characters of a stream the command keeps of a search, or the error of a program without counters.
`--filter <part>` picks the tests whose name's
value holds the part, in its case, `--only <tag>` those that carry one of its tags and `--exclude <tag>` those that carry none of
its tags, each of the two given as often as wanted, and the three join as an and (`TestOptions.Picks`); a run that picks no test,
or names a tag no test carries, gets `error: no test matches the filter (<part>)`, `error: no test matches the tags (--only a
--exclude b)` or both joined by `and`, and the exit code 1, before clang builds anything (`TestRunner.Unmatched`). A test left
out writes no line, a skipped one starts no process and writes `test "name" ... skipped (<reason>)` in its place, both count as
not run, and a skip ends the run with 1 unless `--allow-skips` is given (Y3, Y18). `--format json` writes, in place of the text,
one line of JSON for each test that ran or was skipped and one for the summary, `{"type":"test","name":"adds","result":"passed",
"ms":3,"seed":"7","output":"..."}`, the fields in that order, the seed a string of its decimal digits, which a number beyond 2^53
would not keep in JavaScript (RFC 8259, section 6), `result` `passed`, `failed` or `skipped`, a test's `output` the lines
its text form writes under its line, unindented, or its reason, and the summary's `name` the file as given, its `ms` the run's,
its `result` `passed` where the exit code is 0, else `failed`, and its `output` the summary line; `Utf8JsonWriter` writes the
object, and the strings are written by `TestRunner.Quoted`, which escapes `"`, `\` and the control characters alone, since the
writer's encoders escape U+2028 and every character outside the BMP too. `--format text` is the default, another value gets
`error: format (<value>)` and the exit code 1 before the build, and a second `--filter`, `--format` or `--allow-skips`, or an
option with no value, gets the usage (Y18). `CommandTests`, `TestRunnerTests` and `ParserTests` hold each of these.
The run takes the seed `--seed` gives, a `ulong` in digits alone, the word after the flag whatever it is,
or a new one that the command draws from the system's randomness with .NET's `RandomNumberGenerator`
before the build, and a failed test's line names it; a value that is no `ulong` gets `error: seed (<the
value>)` and the exit code 1, before the build, and a `--seed` that is the last word gets the usage (Y11).
A draw the generator refuses gets `error: seed (the system gave no random number)` and the exit code 1,
before the build (Y11). A count of threads of 1, `KURZ_THREADS` set to 1 or a process that may use one
core where it is not set, on Windows one whose affinity holds one processor or whose job's CPU limit rounds up
to one core (U35), runs the tests' ready actors first in, first out under any seed, on Linux and on
Windows alike (Y11, U35). `CommandTests` holds each of these, the one core through `taskset` on Linux and
through `start /affinity 1` on Windows, which the `compiler-windows` job runs; no test sets the CPU limit of a
job.

With `--warnings-as-errors`, which `build`, `run`, `exec` and `test` take once among their options, before the file or the text, and `build` and
`run` after the file too, a lint no mark silences fails the build as an error does: its line is written as an error's, `hello.kz:3: md5-insecure:
<text>`, no program is built, and the command exits with 1 (E8; design record, section 12). `CommandTests` holds it on each command.

With `--timings`, a build that succeeded writes on standard output, after the lines of both reports, the wall time of each of
its seven phases, a line each, then their total (design record, section 2: the flag and its seven phases);
`build` alone takes the flag, once, where it takes `--release`, and a line is a phase's word, its time in milliseconds with
one decimal and `ms`, the runtime and the standard library counting in the rows of the program *(assumed, as section 2 marks it)*:

    read 0.4 ms
    lex 3.1 ms
    parse 5.2 ms
    check 20.3 ms
    emit 15.0 ms
    compile 210.4 ms
    link 35.2 ms
    total 289.6 ms

The total is the sum of the rows as written. Under the flag clang is called twice, the IR to an object in the build's own
place, which goes with it, then the link; without it the build makes its one call. So a
timed build is slower than one without the flag, and the sum of its `compile` and `link` rows is not the time of that one
call. The test build of a large program (`IrParts`) makes the same calls with the flag and without it. A build that fails writes its error and no time, and a write of the times that fails is ignored *(assumed:
section 2)*. `CommandTests` holds each of these.

A test build of a program whose functions take more than 8 million characters of IR is compiled in parts, a call of clang for each and one more that links their objects, at most as many at one moment as the process may use processors, under `kurz test` at
most `--jobs` (design record, section 2). `IrParts` in `Build/` splits the finished text: each part holds a run of the functions in their order, a global stands in the first part that names it, what a part names of another is declared in it and hidden
where it stands, and a string's bytes, but for a line of more than 4,096 characters (`CopiedText`), the name a function counts under (Y26) and a function LLVM puts into each caller stand in each part that names them. `Builder.Build` makes the calls, those
of the programs of `mock`s among them. A program with an `asm` or a `naked` function, a program for another machine (`--target`, issue K1256) and a release build stay one module. `compile` of `--timings` is the wall time of all parts. `IrPartsTests` holds
what a part holds, `RunTests` builds each case once in one part and most of them once in two, all but those of an `asm` or a `naked` function, and `CoverageTests` holds the counts of a program in parts to those of one part.

Every write of the command on standard output goes through `Command.Write`, which reads the system's error 9, a closed
output, as bytes that count as written, as a program's `print` does. Where the output refuses the bytes otherwise, as a full
device does, the lines of `--report`, those of `--version` and the counts of `kurz test` end with the command's own error and
the exit code 1, the program a build made standing where it is, here that of `build --report`:
    error: standard output takes no bytes
      note: No space left on device
      help: check where standard output is sent; the program was built

The help of `kurz test` ends with `; the run of the tests had ended` and that of `--version` after `is sent`.
A block of a test that finds it so ends the run of the tests, whose error names it (`TestRunner.Write`), as the block of a
case of a folder does (`CaseRunner.Write`) and the line of a mutant under `--mutate` (`MutationRun.Write`), and a line that
standard error refuses is lost, the exit code standing *(assumed: section 2)*. `CommandTests`, `TestRunnerTests`,
`CaseRunnerTests` and `MutationTests` hold each.

With `--allocator fenced` or `--allocator counted`, `build`, `run`, `exec` and `test` build the program with a variant of the allocator of `std/std.kz` (Y14). Both variants are Kurz code of that
file and of the target's `Memory`, `Release` and `Resize`, behind `sys.FencedBuild()` and `sys.CountedBuild()`, which the emitter answers where they stand (`BuildAnswer`): the side of an `if`, an
`&&` or an `||` that the answer leaves out is not compiled, so that a build with neither option holds no code of the two. The suites use the same two (`ListTests.Fenced`, `ListTests.Bytes`). A
counted build counts the sizes asked for and not given back, as Rust's `dhat` counts, and not the system's pages; `--limit <bytes>` is the most it gives, and with no `--limit` there is none. On
worker threads the heap of an ended actor or of a message leaves the count when its thread frees it, which can be after the answer; `kurz test` runs a test on one thread (U35). `Allocator.Held()`
reads the count, and ends the program in a build that is not counted *(assumed: the name, what is counted and the end)*. Another word after
`--allocator` ends the command before its build with `error: allocator (<the word>)` *(assumed)*. `kurz runtime-ir` takes neither option, and the compiler written in Kurz has neither *(assumed)*.
Pinned by `CommandTests.Each_command_that_builds_takes_the_fenced_allocator`, `CommandTests.Each_command_that_builds_takes_the_counted_allocator_and_its_limit`,
`CommandTests.An_allocator_or_a_limit_a_build_does_not_have_ends_each_command_before_its_build` and `ListTests.Each_allocator_is_compiled_for_every_target_in_a_build_that_names_it_alone`.

`Bench.Run` (Y28) is Kurz code at the end of `std/std.kz`. It asks `sys.ReleaseBuild()`, which the emitter answers as it answers the two
of the allocator, whether to write the note on the build, `sys.FirstNote()`, a count of the process in the page of `sysWords`, whether the
note stands already, and the seed of the run (`seeded`) whether a test runs, which `UnderTest` of the library reads. The compiler written in
Kurz builds the same code: it reads the library from `Bench` on for a program that names it (`LibraryText`), answers the three questions of the
build in the module (`SystemAsked`), `ReleaseBuild()` in its `runtime-ir` too, with `--release` or without (`GuardsFolded`), and calls the
two others in the runtime's text, which keeps them for it (`Emitter.LibraryCalls`). The line of a time, its units and columns, the samples of a long
lambda, the notes and the refused allocators are pinned by `BenchTests`, whose edits make the 3 s and the 5 s short, and what stage 1 reads by
`tests-bench.kz`.

With `--fine-timers`, a build for Windows makes a program whose start asks the system for a period of its timer of 1 ms, by
`timeBeginPeriod` of `winmm`, after the runtime's start and before the first statement, so that its sleeps, its deadlines and
the waits of its threads end within about a millisecond of their time, where the system's default period of about 15.6 ms ends
them up to that much late; a build for another target is the build without the flag (design record, section 6). `build` alone
takes the flag, once, where it takes `--release`, and the period holds to the end of the process, a period the system refuses
leaving the default *(assumed: section 6)*. `EmitterTests` holds the call and its place, `CommandTests` the flag and the link
of `winmm`, which only a run on Windows shows.

`kurz build --target name` builds the program for another machine (design record, section 2), one of `linux-x86-64`, `linux-arm64`, `windows-x86-64` and `windows-arm64` (`Machine` in `Build/CrossLink.cs`), and
is offered from `linux-x86-64` for `windows-x86-64` and for `linux-arm64`, the pairs the suite links. It needs the `lld` of clang's release on the machine that builds, which it asks for its release, on Debian
and Ubuntu the package `lld-23`, and no file of the other machine: `CrossLink` adds the start of a program to its IR and hands clang `-fuse-ld=lld -nostdlib`.

- For Windows the start is `kz.start`, which calls the constructors of the module (`.CRT$XCA` to `.CRT$XCZ`), then `main`, and ends the process with `ExitProcess`; beside it stand
  the directory of the thread storage, `_tls_used`, and the table of imports as assembly, the sections `.idata$2` to `.idata$7` of an import library with one jump for each function. The functions are the ones the
  IR declares, each from the library its `extern` block names (R16), and those LLVM calls by itself, `memcpy`, `memmove`, `memset`, `memcmp`, `strlen`, `wcslen` and `__chkstk` from
  `ntdll.dll` and `fmod`, `fma`, `floor`, `ceil`, `rint` and `trunc`, each for a `double` and for a `float`, from `ucrtbase.dll`, the C runtime that Windows brings. The program links no import library, no start code and no static part of a C runtime, which one built on Windows links. A test build has its PDB beside it, as there.
- For Linux the start calls the C library's `__libc_start_main`, and the build makes a shared library for each one the program needs, `libc.so.6`, `libgcc_s.so.1` and
  `libm.so.6`, that holds the names of the functions alone; the program finds the real ones where it runs. It asks for the GNU C library of 2.34 or newer. For Arm clang gets
  `-mno-outline-atomics`: where it finds a GCC of that machine it calls helpers of `libgcc.a` for the atomics, which the link does not hold.

The options of `build` hold with it, `--cpu` for a CPU of the other machine, `native` where the architecture is the same, and `--fine-timers` by the target. The name of the machine that
builds gives the build without the option. The refusals, each before the program is read but the last two:

    error: no target named `windows`
      note: the targets are linux-x86-64, linux-arm64, windows-x86-64 and windows-arm64
      help: name one of them, or leave --target out for this machine

    error: not supported: a build for windows-arm64 on linux-x86-64
      note: linux-x86-64 alone builds for another machine, for windows-x86-64 and for linux-arm64
      help: build on a machine that is windows-arm64

    error: this machine cannot link for windows-x86-64
      note: the clang found, /usr/bin/clang-23, finds no lld-link, the linker of its release
      help: install the linker of LLVM 23, the package lld-23 on Debian and Ubuntu

    error: a build for linux-arm64 cannot be for the CPU `native`
      note: it is the CPU of the machine that builds, an x86-64 one
      help: name a CPU of linux-arm64, or leave --cpu out

where the refusal of a CPU that clang does not know ends with `help: name one of those`, without `native`; and

    program.kz:2: not supported: a block of C functions in a program for another machine, since nothing on this one says whether its libraries have them (R16)

`CrossBuildTests` holds each of them, links a program for both machines on x86-64 Linux and reads the processor and the libraries of the files made, and on x86-64 Windows and on
64-bit Arm Linux builds the program with the same start, names and options, runs it, and asks that system's libraries for every function a link can take. No run carries a program built on
one machine to the other. `run`, `exec` and `test` take no `--target`.

`kurz runtime-ir [--release] -o <file.ll>` writes to the file the IR of the runtime of the machine's target and of `std/` that a test build, or with `--release` a release build, emits, for the compiler written in Kurz (the section "The compiler written in Kurz"), which joins its own IR to it and hands the whole to clang (design record, section 2: the command's spelling is *(assumed)*). The text is the module the emitter writes for one program, `RuntimeHarness` in `Build/Command.cs`, which reaches every
function of the runtime a program of stage 1 calls, each called by `kz.main` itself or by a helper of the emitter's that `kz.main` reaches, the release of a list, its text and the room of an item added among them: `rt.common.Print.`, the print of a text that every print ends in, `rt.common.TextOfLong.`, the text of a number, `rt.common.Raise.`, the raise of an exception, `rt.common.Same.`, the comparison of two strings, and the four that write an interpolation's pieces in one block,
`rt.common.AllocateString.`, the room of a string, `rt.common.DigitCount.` and `rt.common.WriteDigits.`, the digits of a number counted and written, and `std.StringTakeOver.`, the block taken over as a string's; `retain.string` and `release.string`, the count of a string's block raised and lowered (R1); `rt.common.FormatHex.` and `rt.common.FormatLong.`, the text of an integer with its format (X13); `rt.common.Order.`, the order of two strings (T32); `std.Find.` and `std.BytesAt.`, a string's search (X1);
`std.SubstringCut.`, `rt.common.NotCharBoundary.` and `piece.string`, a part of a string checked, its refusal written and the part made (X2); `std.TrimStart.` and `std.TrimEnd.`, the ends of a trim (X4), and of a trim of a `char`, `std.RunStart.` and `std.RunEnd.`; the text of a `char` (A8), `rt.common.TextOfChar.`, and its bytes in UTF-8, `std.Utf8.`; a string's change of case in ASCII (X3), `std.AsciiCase.`, and the size of a file (S6), `rt.sys.FileSize.`; the block of a list (M9, M11), `std.ListAllocate.`,
`std.ListTakeOver.` and `std.ListOf.`, a block made, `std.ListCount.` and `std.ListItems.`, its count and its items read, `std.ListRetain.`, `std.ListRelease.` and `std.ListFree.`, its count raised and lowered and the block freed (R1), `std.ListShared.` and `std.ListCopy.`, a block other values hold copied before it changes (M3), `std.ListHasRoom.`, `std.ListGrow.`, `std.ListPush.`, `std.ListShorten.` and `std.ListClear.`, its items added, taken and cleared, and `rt.common.AllocationFailed.`, an allocation
refused; the text of a list (A4), `rt.common.Allocate.`, `rt.common.ListText.` and `std.Free.`; and the bytes of a string and the string of bytes (T15), `std.StringList.`, `std.ListString.`, `rt.common.Utf8Invalid.` and `rt.common.Utf8Lossy.`; and fifty-four that module calls nowhere (`Emitter.LibraryCalls`), thirty-four that the functions on a number type call (T43 to T45), `rt.common.DecimalRound.`, `rt.common.ClampRefused.`, `rt.common.MathRefused.` and thirty-one of `std/` whose names start with `Math`,
ten that lines of `std/` read through `--std` call, `rt.sys.SetNoDelay.`, `rt.sys.WriteWithin.`, the five of a watched folder (S40), `rt.sys.WatchNew.`, `rt.sys.WatchAdded.`, `rt.sys.WatchTaken.`, `rt.sys.WatchEnded.` and `rt.sys.WatchErrorKind.`, `rt.sys.FirstNote.`, `std.UnderTest.` and `std.HeldBytes.`, `std.UnicodeCase.`, a string's change of case by Unicode's mapping (X3), whose table the program holds, and the characters of a text (T16, X15), `std.CodePointAt.`, `std.CodePointList.`, `std.CodePoints.`
and `std.CodePointStart.`, and the placing again of a copied map whose keys reach an instance (U12), `rt.common.CopyAfter.`, and the runner of the tests, the move of their clock and what it moved by (Y5, Y10), `rt.common.RunTests.`, `rt.common.Advance.` and `rt.common.Ahead.`, and in the module for Windows alone the finest period of the system's timer (section 6), `rt.sys.FineTimers.`, whose library `winmm` the options there then name, as `CommandTests` holds them, without the definition of `kz.main`, the
function the module's `main` calls, which stage 1 writes. Its first four lines name the build, `; build: test` or `; build: release`, the path of the clang of the pinned major the command found, `; clang: <path>`, the options the command's own build gives that clang beside its input and its output, `; options: -O0 -g -lgcc_s -lm` for a test build on Linux, and the names every file sees, which a file's own function cannot take (V9, W1), `; names: Arm AtomicBool ...`, so that stage 1 builds with that clang and
those options and finds a function of one of those names `redeclared`. Its fifth line, `; types: ProcessOutput=0 IoError=1 ...`, names each type the module numbered, the cases of the union the runtime's `CommandOutput` gives among them, as `Name=Number`: its name as the IR names it without its spaces, and the number a union's tag holds for it after the last `=` of the word, since a function type's name holds `=>`, as the runtime of Windows numbers one, in the order of the numbers (design record, section 5),
so that stage 1 gives each of those types the number the runtime's unions hold (section 2, issue 31; the line, its place and its spelling *(assumed)*). Each function stage 1 writes carries the probe of the stack that the runtime's `define` of `rt.common.Print.` carries, `"probe-stack"="inline-asm"` on Linux and none on Windows, as the emitter gives every function of a module the same one: on Windows LLVM reads the attribute's value as the name of the function that probes
a frame larger than a page. The harness also runs a command, with every member of a `Command` that has a function of its own and with `Output()` and `Status()`, so that the module holds `rt.common.CommandNew.`, `rt.common.CommandAdd.`, `rt.common.CommandArgs.`, `rt.common.CommandInput.`, `rt.common.CommandInputText.`, `rt.common.CommandStream.`, `rt.common.CommandTimeout.`, `rt.sys.CommandOutput.` and `rt.sys.CommandStatus.`, and makes an actor, calls it, sends it a message and shows it (U2, U4, U6, U10), so
that it holds the runtime's functions of an actor, a message, a reply and a copy that crosses, whose module's `@kz.log.lowest` a program may store to (U24), and runs a block of `within` (U38, U40), so that it holds `rt.common.BlockEnter.`, `rt.common.BlockExit.` and `rt.common.InvalidBound.`, and spawns a command, kills the child and waits for it both ways (S19), so that it holds `rt.sys.CommandSpawn.`, `rt.sys.SpawnFailure.`, `rt.sys.ChildKill.`, `rt.sys.ChildWait.`, `rt.sys.ChildWaitWithOutput.`,
`try.reader` and `release.ChildProcess`, and writes a file, `File.WriteAll(s, b)`, so that it holds `rt.sys.OpenFile.`, `rt.sys.WriteFile.`, `rt.sys.WriteHandle.` on Windows, where kernel32's `WriteFile` takes that name (R16), and `rt.sys.CloseFile.`, and uses a file, a listener and a stream as values, so that it holds the functions of a handle's count, `retain.File` and `release.File`, of its calls in flight, `enter.handle`, `leave.handle`, `close.handle` and `woken.socket`, of its reader's lock,
`lock.reader` and `unlock.reader`, the calls of the system on it, `rt.sys.ReadFile.` among them, which is `rt.sys.ReadHandle.` on Windows, the list of the handles of a heap, `rt.common.HandleListed.` and `std.HandleUnlisted.` (S5, issue K799), and the move of a handle into an actor, the halves of a stream and the start of a read of it, `rt.common.HandleMoved.`, `rt.common.StreamSplit.` and `rt.common.InputStarts.` (U12, U13, S9, issue K1177), and reads that file's lines, standard input's and what is left of it,
so that it holds `lines.pull`, `stdin.pull` and `read.rest`, and `rt.common.StdinAllocate.` and `rt.common.StdinFree.`, the heap of standard input's buffer (S16, S22, issue K771), and `rt.common.StdinWaits.` and `rt.common.StdinWaited.`, between which a read of standard input waits (S22, issue K857), and reads a `long`, a `double` and a `float` from a string, so that it holds `std.ParseInteger.`, `parse.double` and `parse.float` (X7), and calls every function of `File` and `Directory` that takes paths alone, so
that it holds `rt.sys.DeleteFile.`, `rt.sys.RenameFile.`, `rt.sys.FileExists.`, `rt.sys.FileModified.`, `rt.sys.CreateDirectories.` with `rt.sys.StatModeAt.`, `rt.sys.CreateDirectory.`, `rt.sys.ListDirectory.`, `rt.sys.DeleteDirectory.`, `rt.sys.EntryKind.`, `rt.sys.LinkTarget.`, `rt.sys.CreateLink.`, `rt.sys.ModeOf.`, `rt.sys.SetMode.` and `std.FileReadAllLines.` (S7, S8, S15, S29, S38, S39), and opens a file to read and to write, forces a file and a directory to the disk and locks a file, so that it holds
`rt.sys.OpenOrCreateFile.`, `rt.sys.CreateNewFile.`, `rt.sys.FlushFile.`, `rt.sys.FlushDirectory.` and `rt.common.FileLocked.` (S30 to S32), and reads a variable of the environment, the hexadecimal digits of a string and of a secret one, sleeps and waits for a signal, so that it holds `rt.sys.Variable.`, `std.HexDecode.`, `std.HexDecodeHidden.`, `rt.common.Slept.` and `rt.common.SignalNext.` (S14, S28, S37, H7, H8), and waits for a key, asks whether the output is a terminal and clears the screen, so that it
holds `rt.common.KeyTaken.`, `rt.sys.IsTerminal.` and `rt.common.ScreenClear.` (S41, S42), and converts a `double` to a `decimal`, computes with it, compares it, shows it, converts it back and reads one from a string, so that it holds `rt.common.DecimalAdd.` and its siblings, `rt.common.TextOfDecimal.`, `rt.common.FormatDecimal.` and `std.ParseDecimal.` (T30, T26, A8, X13, X7), and hashes bytes with each hash and each hasher and compares them in fixed time, so that it holds `std.Md5Hash.`, `std.Crc32Hash.`,
`std.HmacSha256.`, `std.HasherOwned.`, `std.HmacNew.`, `std.FixedTimeEqual.` and their siblings (H1, H3, H4), and writes a line of a log call, so that it holds `rt.common.LogEnabled.`, `rt.common.LogQuoted.` and `rt.common.LogLine.` (P3, P7), and throws, `throw s`, so that it holds `rt.common.Throw.`, the end of a `throw` (O6). The runtime's functions keep their names, which carry the line of their declaration (`rt.common.Print.292`), and stage 1 reads them from the text. The command fails as `build` does
where it finds no clang of the pinned major and where the runtime has no directory for the machine, with `error: the output is a directory` where the output is a directory, and with `error: the IR cannot be written` where the file cannot be written; each failure exits with 1. `CommandTests` holds each of these.

`kurz runtime-ir [--release] -o <file.ll> --object <file.o>`, the second form, also compiles that runtime once into the object, `.obj` on Windows, with the clang a build of the command compiles its IR with and, in a release
build, its options, and in a test build at `-O2` with line tables, while the program's own module stays at `-O0`, as Rust's `dev` profile links an optimised `std` (`SelfHostTests` holds both levels), which stage 1 links its
own module to instead of joining its IR to the runtime's text for every program, in a test build and in a release build alike, as Rust links a `std` it compiled once in both profiles (design record, section 2: the spelling of
the flag and of the line that names the object, and no global made linkable but `@kz.cpu`, the word of the CPU's features (R18), which the test of an intrinsic's class in the other module loads *(assumed)*). Its text is the
module the object is compiled from, without the functions and globals that are `internal` or `private`, which no other module can name, of each function its first line alone, up to its `{`, and of the numbered nodes of
metadata those that `!llvm.dbg.cu` and `!llvm.module.flags` name, since stage 1 reads the text for every program and takes nothing from what the object keeps to itself, a body or a line table (issues K961, K1008 and 31): after
the four lines, a fifth, `; object:`, the SHA-256 of the object's bytes in 64 lowercase hexadecimal digits and the object's full path, which stage 1 compares with the object's bytes before each link, as rustc refuses a crate
another release of it built (E0514; the digest and its check *(assumed)*, issue 39); after
it the line `; types:`, as the first form writes it; each function the module's `kz.main` calls, the eight this section names among them, and each function that a helper of the emitter's, a function of none of the units a
build compiles (`f.`, `rt.` and `std.`), calls where `kz.main` reaches it through such helpers, defined without `internal` under its name, so that another module links to it; and `kz.main` declared where its definition stood,
which that other module defines. Every other function and global of the runtime keeps its linkage, so that a release build's optimiser inlines and drops them inside the object as it does in a build. Each function and each
constant of the object stands in a section of its own, as rustc writes them, and stage 1 has the linker leave out those that a program does not reach (`--gc-sections`, on Windows `/opt:ref`; issue K1051). An object for Windows
holds no time, where clang writes the second it ran in, so that the same sources give the same object, byte for byte, on both systems. The form without `--object` writes the text it wrote before, byte for byte, and a build
emits the IR it emitted, every function of the runtime `internal`. The second form refuses an object that is a directory, with `error: the output is a directory`, one that is the file of the text, with `error: the object would
be written over by the IR`, and one in a directory that is not there, with `error: the output's directory does not exist`, before it writes anything, and fails as `build` does where clang does not build the object; each
failure exits with 1, and `CommandTests` holds each of these, with the linkage of both forms and of a build's IR. With `--target name` beside `--object` the second form writes the runtime of another machine (section 2, issue
K1256), with the refusals of `kurz build --target`: its options start with clang's `--target=`, its object holds the start of a program and, for Windows, the table of every function a program can take, and for Linux the
libraries of names stand beside the object under its name, `runtime.o.libc.so`, `runtime.o.libgcc_s.so` and `runtime.o.libm.so`.

Any other command line gets the usage on standard error and the exit code 1:

    usage: kurz --version [--verbose]
           kurz build [--release] [--lines] [--cpu <name>] [--allocator fenced|counted] [--limit <bytes>] [--warnings-as-errors] [--report] [--report copies] [--timings] [--fine-timers] [--target <name>] [<file.kz or folder>] [-o <output>]
           kurz run [--release] [--lines] [--cpu <name>] [--allocator fenced|counted] [--limit <bytes>] [--warnings-as-errors] [<file.kz or folder>] [-- <argument>...]
           kurz exec [--release] [--lines] [--cpu <name>] [--allocator fenced|counted] [--limit <bytes>] [--warnings-as-errors] "<program text>" [-- <argument>...]
           kurz test [--release] [--lines] [--cpu <name>] [--allocator fenced|counted] [--limit <bytes>] [--warnings-as-errors] [--seed <N>] [--seeds <N>] [--inputs <N>] [--fuzz <time>] [--explore [<N>]] [--max-schedules <N>] [--schedule <text>] [--jobs <N>] [--filter <part>] [--only <tag>]... [--exclude <tag>]... [--allow-skips] [--accept] [--mutate] [--watch] [--changed] [--coverage [--lcov <file>] [--html <folder>]] [--format text|json] [<file.kz or folder>]
           kurz runtime-ir [--release] -o <file.ll> [--object <file.o> [--target <name>]]
           run and exec pass the words after -- to the program
           a folder that holds project.kz is one program of its .kz files, and the current folder is taken where none is named
           test reads any other folder as case files, and the header of a file that starts with // expect:

### Readings the record leaves open to the command

Each is a reading of this directory, not a decision. A test pins each one, and a design round can
ask about it.

- The compiler's version is the `Version` of `Directory.Build.props`, 0.1.0, with no commit
  appended. Pinned by the literal version in every expectation of `CommandTests`.
- A file that does not start, exits with a code other than 0 or gives no answer in 30 s names no
  release, and is refused as such. Pinned by
  `ClangTests.A_file_whose_answer_names_no_clang_release_is_refused`.
- A program that a run captures, clang, a built case or the command in the tests, has its streams
  waited for within what remains of the run's limit. On Linux each process that still holds the write
  end of one of them then, a child the program left running, is ended, alone, while its start is still
  the one it was found with, and the run answers -1 with each one's pid and whether it was ended. A
  process that holds only a read end is no holder. Pinned by
  `CaptureTests.A_child_that_holds_the_output_after_its_program_ended_ends_the_run_at_its_limit`,
  `CaptureTests.Only_a_process_that_holds_the_write_end_of_a_pipe_of_the_run_is_its_holder`,
  `CaptureTests.A_holder_whose_id_another_process_took_since_is_not_ended`,
  `CaptureTests.A_holder_is_ended_alone_and_not_the_processes_it_started` and
  `CaptureTests.The_error_names_each_holder_and_whether_it_was_ended`.
- `build` takes its options before or after the file, each once, `--cpu`, `--allocator` and `--limit` with the word after it as
  its value, a `--limit` beside `--allocator counted` alone, and nothing else; the words of its own failures are this directory's, in the record's
  form, but for those of the CPU's question, which the record gives. Pinned by `CommandTests`.
- `build` builds for a 64-bit machine alone: the emitter lays a pointer out in 8 bytes, and the
  runtime declares C's `size_t` as a `long`. Pinned by
  `CommandTests.The_target_is_a_64_bit_Linux_or_Windows_machine`.
- `run` takes `--release`, `--lines`, `--warnings-as-errors`, `--cpu`, `--allocator` and `--limit` with their words and the file before its first `--`, each
  once, in any order, and nothing else, `-o` among it; `exec` takes `--release`, `--lines`, `--warnings-as-errors`, `--cpu`,
  `--allocator` and `--limit` with their words before its text alone, each once, and one text before its first `--`, which may be empty; every word after that `--` is the
  program's, a further `--` among them: an empty
  text is an empty program and ends with 0. A missing file or text gets the usage. Pinned by
  `CommandTests`.
- The name of a place, of its lock file and of the executable, and the text of the mark, are this
  directory's. On Linux the lock file is opened through `open` with `O_CLOEXEC` and locked through
  `flock`, called directly: .NET's own open of a file takes a `flock` of its own that does not
  wait, under which the maker the record lets wait would fail
  ([a .NET open takes a lock that does not wait](../knowledge/a-dotnet-open-takes-a-lock-that-does-not-wait.md)).
  A removal on Linux, on x86-64 and 64-bit Arm, the Linux hosts the compiler builds for, walks the place by descriptors, `openat` with `O_NOFOLLOW`, `fdopendir` and
  `unlinkat`, so that a directory a program swaps for a link while the removal runs is not followed. It gives each directory it enters to its
  owner alone first (`chmod` of `/proc/self/fd`, on a descriptor made with `O_PATH`), since the system removes nothing in one its owner may not
  write, and a copy that `FolderCopy` cannot put back goes by the same walk (issue K1365). It leaves another user's directory, one nobody may open where `/proc` is missing,
  and a path of 4096 bytes or more, as a call on a whole path does. On Windows a removal takes the read-only attribute off a file, a folder or a
  link that the system refuses to remove for it, enters no link, and goes on past what another program holds (issue K1371).
  Pinned by `PlaceTests`.
- The classes of a CPU are those whose macro clang defines for it, under `X86` for an x86-64 CPU and under
  `Arm` for a 64-bit Arm one (R18). Its sets beyond the baseline
  are the macros of a set clang defines for it and not for `x86-64`, and on a 64-bit Arm machine the
  lines of its `__ARM_` macros that the baseline's lack. On a 64-bit Arm machine the failure names a
  `64-bit Arm` CPU, clang gets `-mcpu`, and its driver's refusal of a CPU it does not know in the run
  that shows its target is read as that failure. Pinned on x86-64 by
  `ClangTests.A_cpu_is_described_by_the_classes_whose_macros_clang_defines_for_it_and_the_features_its_driver_passes`,
  and for a 64-bit Arm target, through clang's `--target`, by
  `CommandTests.For_a_64_bit_arm_machine_a_cpu_clang_does_not_know_is_unknown_and_one_with_sets_beyond_the_baseline_is_not_supported`;
  no test runs on an Arm machine.
- The program runs in the caller's directory, and the command waits for it however long it runs.
  Pinned by `CommandTests.The_program_takes_the_commands_input_output_and_error_the_words_given_and_the_callers_directory`
  and, on Linux, by the endless program of
  `CommandTests.On_linux_an_interrupt_or_a_quit_ends_the_program_alone_and_the_command_ends_with_its_code`.
- The command reads its own command line and environment as .NET decodes them, so a word after `--`
  or a variable whose bytes are not UTF-8 reaches the program `run` and `exec` start with U+FFFD for
  each sequence that is not, where `cargo run` passes the bytes as they are; a program `build` made
  and started on its own gets them as they are, which `ProcessTests` holds (S13, S14). Held only by
  reading: .NET gives no way to pass bytes that are not a string.

## The compiler written in Kurz

`kz/` is stage 1 of the compiler written in Kurz, one program of the files of that folder (F10), which this compiler builds (design
record, section 2). `main.kz` holds the command, each other file one part of the compiler, `lexer.kz`, `parser.kz`, `types.kz` or
`lists.kz` among them, and the files whose names start with `tests` its own `test` blocks:

    kurz build compiler/kz -o stage1
    stage1 build hello.kz -o hello

The command runs in an actor of its own, `CompilerRun`, on a stack of 64 MiB (U1), as `rustc` does its work on a thread whose stack it sizes
itself: stage 1 reads, checks and writes code that nests by recursion, and the main thread's stack is 1 MiB on Windows (issue K958). The two actors that
read a case file and a sample of documentation for `test` have such a stack too. A test build checks 500 calls, blocks or list literals inside one another
there, and code that nests deep enough to fill it ends the command with `stack-overflow` on Linux and with the system's `0xC00000FD` on Windows. A crash
of stage 1 is handed on to the top-level code by `on crash escalate` (U25), so that it ends the command with its own line and the trace of the code that
crashed.

Stage 1 holds the sources of `std/` and `runtime/`, which two lines of `compiler/kz/project.kz` take in (S43), so that the one file it is builds a program. What a program links of them it compiles once for each build, allocator, limit and machine, at the
first command that asks for it, into a folder `library-` and 32 digits beside the places of `run`, and every command behind that one takes it from there (`compiler/kz/own-library.kz`) (as Go and Zig do, against a compiled one installed beside the compiler, as
Rust does, at the cost of some seconds at the first build of each kind; the folder's name and what removes one *(assumed)*). The digits stand for the compiler and the clang, each by its path, its size and its time, and for the words of the build: another
compiler or clang makes a folder of its own, and the folder that an older one at the same path made for the same build goes then. The folder takes its name once all of it is written, so that two commands that make the same one do no harm to each other, and
one without `runtime.ll`, which a cleaner of the cache can leave, is made anew. Where the size and the time of the compiler or of the clang cannot be read, no library is kept and the command ends with an error. Where the standard error is a terminal, a line
`note: compiling the library for a test build, once for this compiler` says what the first command waits for. `--std` and `--runtime` name other ones, as the tests of this repository do.

`stage1 runtime-ir -o runtime.ll --object runtime.o` writes the library that stage 1 holds into two files, as `kurz runtime-ir` does, which `--runtime` takes, without `--object` the whole
module into one, and with `--sources <folder>` the one of the
sources in that folder, which holds `runtime/` and `std/` *(assumed: the word, by which a change of the library is tried without another compiler)*. With `--allocator` and `--limit` (Y14) the runtime has that allocator, and the first line
names it behind the build, `; build: test fenced` or `; build: test counted 1000000`; a build with the same words takes that runtime,
and one with others is refused *(assumed: `kurz runtime-ir` takes neither word, since `kurz` compiles the runtime with each program)*.

Any other command line gets the usage of `kurz` on standard error, word for word, and the exit code 1. The words of the tests and builds of this repository stand
in no usage *(assumed)*:

    stage1 ir [the options of build] [--folder <name>=<file.kz>]... [<file.kz or folder>]... -o <file.ll>
    stage1 check [--library] [--folder <name>=<file.kz>]... [<file.kz or folder>]...
    stage1 runtime-ir [--allocator fenced|counted] [--limit <bytes>] [--sources <folder>]

and on each command that reads a program `[--allow <grant>]...` and `--std <std.kz> --runtime <runtime.ll>`, which name another library than the one the compiler holds. `--std` stands beside
`--runtime` alone, and `--target` without it. Several files of `build`, which needs `-o` then, and of `ir` are one program, and each file of `check` is one of its own.

A folder that holds `project.kz` is one program of its own `.kz` files and of those in the folders inside it, in the order of their paths, as `kurz build` reads one (F10): the folder,
that file or, in the folder, no name at all names it, a line `allow raw`, `allow native` or `allow keywords` of `project.kz` gives its files that grant beside those of `--allow` (R7, R16, J10), a line `embed "../pages" as "pages"` a folder outside a name (S43), and any other line there that holds more than a comment is `not supported`. `build` without `-o` writes the executable
beside the file, without what its name ends in (`program` for `.kz`), or into the folder, named after it. `run` builds the program into a folder of its own in the
cache folder `kurz run` uses, and `exec` the text of a program, and starts it in the directory of the
command, with its streams, every word after the first `--` and the exit code of the program (S13, S23). The folder is a place as `kurz run` makes one, `place-` and 32 digits, with the lock
file by which each of the two commands removes the places that a killed one of either left (`compiler/kz/run-places.kz`); it goes after the program's end. An interrupt and a quit from the terminal end the program and not the command, which ends with the program's code, as `kurz run` does;
the home directory is what `HOME` says, no user database being read where it is unset *(assumed: `kurz run` reads the database)*. `--version` writes what
`kurz --version` writes.

A folder inside the project is a namespace here as it is for `kurz build` (F9, F10). `compiler/kz/inner-folders.kz` reads the tokens of every file before the parser reads one: what the
folders declare at the top, the `use` lines, and then each name of a file, which becomes the word that stands for a declaration of a folder, the character U+0001, the folder's number and
`_` before the name, and no word of a source holds that character. The parser, the checks and the module read a program whose names are apart, a hole of a string is written anew with those words, and the
errors, the texts of a running program and its trace on Linux drop what stands before the name (`OutOfFolder`, `FolderInName`). Tokens know no scope of a member, so
`not supported` are, in a program with a folder inside it: a use, in such a folder, of a keyword whose template reads a declaration of the project's own folder that has no `pub` or uses another keyword, where the use names a variable of the template for its block (F9, J7); a name of a folder in the declaration of a type that has a member of that name, where a base has the member or the name stands before a `=>`, unless a type alone
can stand there (before the name of what is declared or written type arguments, as an argument of a type or of a function's type, behind `spawn` or the `:` of a heading): elsewhere the checks tell the two apart (`KeepMeant`, `TypeBeside`); and in a folder inside the project a `keyword`, and a variable with the name of a declaration of the project's own folder.
Which folder a file stands in and which types of the folders have no `pub` go with the program to the checks (`KeepHomes`), which refuse an `internal` member, and a value of such a type, to the code of another folder (F9)
and leave a function without `pub` out of its overloads there. The folders it passes over are those of `kurz build`, one that is a link among them.

A function declared inside a block is a function of the file here too (F20). `compiler/kz/inner-functions.kz` takes the tokens of each out of its block before the parser reads the file, ends of lines
in their place, gives every use of its name in the block a word that no source holds, and has the tokens parsed as a function of the file once the rest is read; a template's go the same way
at each use. A function carries where it stood, the names of the variables around it among it, and the checks ask that: `unknown-name` at a read of such a variable, `redeclared` at a
declaration of such a name, `static-mismatch` at a member of an instance (K19). A type parameter around it stands behind its own, and a call takes for it the one of its name in the code that calls (T19).

`test` builds the program's tests into a place of its own as `run` does, runs each in a process of its own, at most `--jobs` at once,
and writes what `kurz test` writes, the block of each test in the order of the program and the counts, or the events of
`--format json`, with the same picks, bounds, words and exit code (chapter 20). The files and the options stand in any order after the
word. What a test started ends at its bound (Y16): the program that a run of the tests builds calls the runtime's `OwnGroup` at its start, which puts it into a
process group of its own on Linux and into a job object of its own on Windows. The command ends the group at the bound (`GroupEnded` in `compiler/kz/test-runner.kz`),
and the system ends the job with the test's process, which alone holds it, whatever ends that process. The program makes the group and not the command, since no option of
`Command` asks for one (the record, section 12). A terminal sends its keys to the group of the command alone, so that a run on Linux takes the signals over, ends the
groups of its tests and then ends by the signal itself (`compiler/kz/interrupts.kz`). It differs from `kurz test` in two points: a process that left the group and holds a stream
of the test goes on, and the read of that stream ends after 200 ms with two log lines of `stage1`'s own actors, where `kurz test` looks for the holders of the stream and ends
them; and on Windows a test goes on to its own end where the command was ended from outside, since the command holds no job *(assumed: both)*. The texts of snapshots (Y20) differ in this too: the file a test's process leaves them in has the permissions the
system gives a new file, where `kurz test` makes it for the account alone; and the system's words in a `note:` are those of an `IoError`
*(assumed: both, since no call that makes a file takes its permissions, and .NET's words stand in no library)*.

`--seeds N` (Y22) runs each picked test under N seeds, the one of `--seed` or a new one and those after it, with the words, the events and the
refusals of `kurz test`: every process reads its seed from `KURZ_SEED`, which each run sets, the runs of one test stand among the `--jobs`, and
the lowest seed that fails decides, whatever order the runs end in. On a terminal a line every 10 s says how
many seeds of a test ended, as under `kurz test`. An interrupt ends it as it ends `kurz test`, and so it ends a run of
`--explore` and of `--mutate` (`compiler/kz/interrupts.kz`): the command takes the signals over with `Environment.NextSignal` (S37), ends the processes of its tests,
starts no other one, counts what ended before, removes what it made and ends with 128 and the number of the signal; a second one ends the command at once.

`--fuzz <time>` (Y26) gives each picked test with parameters that time in place of a count of inputs, with the search of the runtime, the words, the events and the
refusals of `kurz test` (`compiler/kz/fuzz.kz` writes the counters and the literals into the module, `compiler/kz/fuzz-run.kz` watches the process). **What counts as
new code is the program's own code alone**, and the search tries the numbers, characters and texts that the program's files write as literals: the runtime and `std/`
come from an object that was compiled once, without counters. `kurz test` counts the code of `std/` too, tries its literals and the constants a program computes, so
that the two find the same input for a seed only where neither matters, and a branch that stands in `std/` alone leads this search nowhere. A process past the bound of
its test is ended by its number, through `kill` or `taskkill`, since the actor that waits for a process is the one that can end it.

`--explore [<n>]`, `--max-schedules <n>` and `--schedule <text>` (Y22) walk the orders of each picked test that `kurz test` walks, with its words, its events and its refusals (`compiler/kz/explore.kz`: `OrderWalk` says which order runs,
and a build of the tests can let another actor go after a `send` and after a `spawn`), so that a text of `--schedule` that one command printed runs the same order under the other. The process writes its choices to a file of the run, which
goes with it, and which has the permissions of any file a program makes *(assumed)*, in the folder of the run, which its account alone opens. A line of the run says how many orders passed, and on a terminal a line every 10 s how many ran.

`--changed` (Y23) runs the tests that reach what differs from `HEAD`, with the questions to Git, the choice, the words and the exit code of `kurz test`
(`compiler/kz/reach.kz` gives each test one text of all the code it reaches, `compiler/kz/changed-run.kz` asks Git and chooses). The program at `HEAD` is read as
a build reads it, its lints and its errors said nowhere, and one that holds what this compiler does not support, a line of `project.kz` among it, does not
compile there, so that every test runs. The words of a Git that does not start are those of the library's `IoError` *(assumed)*.

`--watch` (Y23) runs the tests again at each save, with the choice of the tests, the files that count, the words, the refusals and the exit code of `kurz test --watch`
(`compiler/kz/watch.kz`). The system names each change of the folder and of those inside it (`Directory.Watch`), those a link names left out, so that a watch that waits asks for nothing; a file counts
by its contents, read once no change came for 100 ms, or after a second where they go on. `WatchBoard` is what the loop waits for: a change, a key, a signal and the end of a run, each told by an actor
of its own, and a change that is told while a run goes is one its tests can have made. Each run is a process of this command's own, which shares a folder under the command's cache with the watch while it goes: the text of
each test that passed is the name of a file there. A save ends that process with those it started, found by their parents in `/proc` on Linux and by `taskkill` on Windows, which ends
a program of the run before the run itself: a file in the folder tells the run first, so that it says nothing of a test that ended so. A signal that the watch takes over (`Environment.NextSignal`, S37) ends the run the same way, then the watch with 128 and
its number. The run stands in a session of its own where the system has `setsid`, so that the keys of a terminal that interrupt the watch reach the watch alone; on Linux a run whose watch
the system killed ends its tests, removes the folder and ends itself with every process of its session, so that a test it started meanwhile ends too, and on Windows, where no call of the library
ties a process to another, it goes on to its own end and the folder stays. The words of a folder that cannot be watched are those of
the library's `IoError` *(assumed)*, and a folder deleted while it is watched ends the watch with them, as it ends `kurz test --watch` (issue K1374).

`--mutate` (Y21) runs the picked tests with each change that `kurz test --mutate` makes, on the threads of `--jobs`, with its lines, its events, its counts, its refusals and its exit code. The nodes of this compiler's tree hold no column, so its
parser notes where each change stands while it reads a file (`compiler/kz/mutants.kz`), and a change is an edit of the file's text that keeps every line: the program with it is read, checked and built whole. `compiler/kz/mutants-run.kz` runs the
changes, each in an `attempt` of its lane, so that what one took goes with it, and `compiler/kz/folder-copy.kz` makes the copies of the command's folder and puts one back before each change. It differs from `kurz test` in this *(assumed)*: a changed
program that holds what this compiler does not support counts as `refused`, and so does a change that takes out the one place where the template of a keyword names a slot, which is `syntax` (J2) in the text that this compiler parses again and
nothing in the tree that `kurz test` changes; and a file of a copy has the time of the copy, where `kurz test` keeps the file's own, and on Windows no read-only attribute, which the copy of `kurz test` takes over: a test that writes such a file
fails there and passes here *(assumed)*. A folder that a test made read-only on Windows, and a link to one, goes by the system's `attrib`, run for that path alone once its removal was refused (`Deleted` in `compiler/kz/cases-run.kz`); a file goes by
`File.Delete` itself (S7).

`--coverage`, with `--lcov <file>` and `--html <folder>` (Y26), counts what the tests run, with the texts that count, the functions, the mappings, the table, the events and the refusals of `kurz test`, so that both
write the same report of one program. The nodes of this compiler's tree hold a line and no column, so its parser gives each text that counts a number, and the emitter writes that number where the text's code runs;
`compiler/kz/coverage.kz` makes the functions and their mappings once every file is read and writes the counters in the place of the numbers, and `compiler/kz/coverage-run.kz` finds LLVM's tools, gives each lane a
file for its counts and reads the report. No other build holds a number *(assumed)*. The runtime and `std/` come from an object without counters, as no code of theirs counts. The system's words in a `note:` are
those of an `IoError`.

`test` of a folder without `project.kz`, or of a file whose first line starts with `// expect:`, reads case files (Y13), in the order of their
paths and at most `--jobs` built or run at once, each held to its header as `kurz test` holds it, with that command's words, counts and events
(`compiler/kz/cases.kz` reads the header and holds a run to it, `compiler/kz/cases-run.kz` lists, builds and runs the files). Each of the lanes
builds its files in one actor of its own, so that a file whose build ends the actor fails alone. It differs from `kurz test` in this: `--allow`
grants what it names to every file, so that a case whose `// allow:` line names no more than that builds *(assumed)*. The lines under a case that does not compile are this compiler's own, whose words are not always
those of `kurz` where the id and the line are the same, a file that is no UTF-8 among them, which it names `not supported` as `check` does.
A run passes over a folder that a link names.

`test` runs the samples of documentation (Y19) after the tests of a program and of each case file without a header, with the names, the marks, the words, the picks and the
events of `kurz test` (`compiler/kz/doc-samples.kz`). A sample is built in the running compiler, by the lane that comes to it first and once whatever the options run it
for, as a program of its own: the files of the program with spaces for their `test` blocks and their values for the run, and behind them the sample as two files of the
same name, its declarations and `use` lines in one and its statements in the one test of the other, each line at the line it has in the file.
The lines under a sample that does not compile are this compiler's own, as those under a case are.

`build`, `run`, `exec` and `test` write the lints of a program without an error on standard error, those `kurz` writes, with its words, in its order
and as often as it does, one in the body of a `retry` twice (E5, E6), beside the errors of a program those of its unread variables alone (V5), where `kurz` writes each lint, and with `--warnings-as-errors`, once and where `kurz` takes it, write each as an error,
build nothing and exit with 1 (E8). `check` writes them and exits with 0, and `ir` writes none *(both assumed)*.

`--lines`, a word of `build`, `run`, `exec`, `test` before its file, and `ir`, once, gives a release build the line tables a test build has
without it, so that a trace names the lines `kurz` names. The runtime `--runtime` names keeps none of its own in a release build, whose
functions a trace leaves out. `build` alone takes `--report` and `--timings`, once each. `--report` writes a line for each `cache` declaration after a
build that succeeded, the line `kurz` writes (J16), and `--report copies`, once too, the lines `kurz` writes of the places that copy or allocate
(E10, `copy-report.kz`), which a build without it does not collect. `--timings` writes after them the times of the build, in the form `kurz` writes them, clang
called twice, or once for each part of a large program and once more (`ir-parts.kz`, which splits a module as `IrParts` does; `Executables` in `main.kz`
makes the calls of a build, a run and the programs of a test), and differs in its rows: `check and emit` stands where `kurz` has `check` and `emit`, since stage 1 checks a program while it
writes its IR *(assumed)*, and the lexing of a string's holes counts in the phase that reads them *(assumed)*. A write of the times that
fails leaves the exit code 0, as in `kurz`, and a line of the log beside it. `--fine-timers`, a word of `build` and of `ir` *(the second assumed)*, once, has a program
for Windows call the runtime's `FineTimers` before its first statement (section 6), and changes nothing of another.

`--cpu`, with its name after it, a word of `build`, `run`, `exec`, `test` before its file, and `ir`, once, builds the program for the CPU clang
knows by that name, `native` the machine's own (section 2, R18): a test of a class the CPU has is `true`, and where it has a set beyond the
baseline, the machine is asked for each before the program's first statement, with the line `error: cpu-lacks-set` and the exit code 1 where one
is missing or a variable `KURZ_INTRINSICS` turned it off. The question, the line and the refusals of a name are `kurz`'s, and an error of the
program comes before a refusal. Three things differ. The object of the runtime and the standard library beside `--runtime` is compiled for the baseline, and the
program's own functions alone, its copies of generic ones among them, for the CPU, as Rust links the `std` it ships; a runtime text that names no
object is compiled with them. The question stands in a constructor of the program's module, which runs before the runtime's `main`. And `ir`
takes the word *(each assumed)*.

`--allow`, once for each of `raw`, `native` and `keywords`, names a grant of the package the files stand in, which the caller reads,
since no source grants itself one (R7) *(assumed: the option and its spelling)*; the C# compiler takes the same grants from its own
caller.

`--folder`, once for each file, names a file of a folder the program uses (F10), `sys` and `std` for a file of `runtime/common/`: after a
line `use sys` a call `sys.Write(1, p, n)` is a call of the folder's `pub` function of that name, one without `pub` `not-visible` (F9) and
one it does not declare `unknown-name` (V10). The module declares the function by the name the C# compiler gives it, holds none of the
folder's bodies and checks none, so that `build` takes no `--folder`; the folder's types are its own, and a call of a function that names one, or another
type stage 1 does not read, is `not supported` *(assumed: the option, its spelling and those bounds)*.

`--library`, a word of `check` alone, says that the file is the standard library's own source (W1): the types it declares are the ones a program
sees with no declaration, so that it sees no other of their names, and a stream has the members `SetNoDelay` and `WriteWithin` there, and a
file those of a watched folder, `WatchAdded`, `WatchTaken` and `WatchEnded`, beside the function `File.Watch` (S40),
which a program has not (`unknown-name`). An intrinsic of a class the target cannot have is read there without a test around it in its own
function, which another function of the file may make, while a program with one is `not supported` (R18). Stage 1 reads `std/std.kz` whole so, its keywords `retry` and `every` (J14, J15) among its declarations, whose templates it reads with the first use of each in a program,
and `SelfHostTests` checks the file with the files of each system and processor as the folder `sys`, for 64-bit Arm with a runtime text whose assembler has no Intel syntax *(assumed: the option and its
spelling)*.

`--std`, a word of every command that reads a program, names the standard library's source, `std/std.kz`, whose types the prelude lists the program sees
with no declaration (W1): `HttpKind`, `HttpError`, `HttpHeaders`, `HttpRate`, `HttpLimits`, `HttpRequest`, `HttpBody`, `HttpResponse`,
`HttpWriter`, `HttpServer`, `HttpDate`, `HttpQuery`, `HttpClientOptions`, `HttpResponseMessage`, `HttpClient`, `Uri`, `UriError`, `UriKind`,
`Url`, `RuntimeError`, `RuntimeKind`, `Crashed`, `AesGcm`, `XAesGcm`, `Tampered`, `Uuid`, `Attribute`, `Regex`, `Match`, `RegexError` and `RegexKind`. Stage 1 reads of that file the declarations the program names, and those they name, and compiles them with the program, where the
C# compiler compiles them into the runtime's module; no other part of the file is checked or emitted. A member there without `pub`, or a method or a property
marked `internal`, is `not-visible` to the program (F9), and a type, a type parameter or a variable of the program with one of those names is
`redeclared` (V9). A frame of a trace names `std/std.kz` and its line, as in the C# compiler. A function of the library whose name the program holds too stands apart from it, and a trace shows both by that name. `not supported` are a word of the
program that is the name of a type of the library that a type it names reaches, of a function of the library that stage 1 calls by its name, `RegexNew`,
`RegexChecked` or `RuntimeErrorOf`, or of one that the library's code there names in a string's hole or in a type with a base; a function of the program
whose name a variable there has; a type of the library that reaches state of the library or calls a function of the system; a name after a `.` or a `?.` that is an `internal` field's there; an error the check finds on a line of the library; and,
without the option, each name of the list *(assumed: the option and its spelling, and that a caller names the file, as `--library` does)*.

The files `build` and `ir` are given are one program (F10), read in the order given, which the caller makes the order of their paths, the one `kurz build`
reads a folder's files in (F10), for both compilers to place an error in the same file, each to its own end: what one declares the
others see, an error, a raise and a frame of a trace name the file and its own line, and the first statement of a second file that
holds top-level code is `second-top-level` (F5), as is that of each file after it, beside every other error of the check; no error of the check stands beside a `syntax` error of a file, in both. `kurz build` takes one file or one folder;
several files on the command line are stage 1's own *(assumed: the files on the command line)*.

`ir`, a stable tool, takes the words of `build` and writes the IR of the module `build` makes of the files to the output, nothing joined or linked to it: where the runtime's IR names an object,
the module `build` hands clang; where it names none, the IR `build` joins to the runtime's text. Stage 1 builds its own source, whose check of a pattern names `Regex` and so takes `--std`, into
stage 2, which writes the same IR for a file as stage 1 does: `SelfHostTests` holds that in a test `SelfHostTestsAlone` runs while no other test does, byte for byte, with the exit codes and the
lines on standard error, for stage 1's source and every corpus case stage 1 reads, within four times the time in which stage 1 wrote the runtime in the same run, on x86-64 Linux, so that a slow
runner does not fail it and a slower compiler does, and within six times on Windows and on Arm (the same day) (section 2, issue 31; the command, its spelling and the compare *(assumed)*, and
the compare in `SelfHostTests`, in every run of the compiler's tests). It refuses a command line without the file, without `--runtime` or without `-o` with the usage, a runtime's IR that cannot
be read, that is not in the form `kurz runtime-ir` writes or is of the other build with the lines `error:`, `note:` and `help:` that `build` writes, an output that is one of the sources with
`error: the IR would be written over its source`, and an output that cannot be written with `error: the IR cannot be written`; each exits with 1. `SelfHostTests` holds the IR it writes and its
refusals.

`build` reads the files, checks them and writes their IR. Where the IR of `--runtime`, which `kurz runtime-ir` wrote for the same build,
`--release` for a release build, names an object in its `; object:` line, in a release build as in a test build, `build` writes a module of its
own, its functions, a declaration of each function of the runtime it calls, read from the line that defines that function in the IR, and the
definitions of the runtime's types those name, and hands that module, on its standard input, and the object to the clang that file's `; clang:`
line names, with the options of its `; options:` line, once the SHA-256 of the object's bytes is the one that line names *(assumed: the digest and
its check)*; where the IR names no object, `build` joins its IR to that IR and hands the whole to that clang so. Both are as `kurz build` hands its
IR to clang. It exits with 0 where it built the program; with 1 and one line on standard error, the first problem it met, where it refuses the
program; and with 1 and the lines `error:`, `note:` and `help:` where the source or the runtime's IR cannot be read, where that IR is not in the
form `kurz runtime-ir` writes or is of the other build, where the object it names cannot be read or holds other bytes than those whose SHA-256 it
names, `error: the runtime's object is not the one its IR names` with the note that names the object and the help `write the runtime's IR and its
object again with kurz runtime-ir --object`, where the output is one of the sources, where clang cannot be started and where clang refuses the
program, with clang's lines under `note:`. `check` reads each file as `build` does and builds nothing *(assumed: the command)*: it writes the line
of each file it stops at, and exits with 0 where it read every file clean, else 1.

`runtime-ir` writes the runtime of Linux or of Windows, on x86-64 or on 64-bit Arm, the one of the system its clang builds for *(assumed: clang's answer decides, and not the
machine)*, as the second form of `kurz runtime-ir` does: the object at
`--object` and the text at `-o` that `build`, `ir` and `check` take as `--runtime`, for a test build, or a release build with `--release` *(assumed: the
command, its spelling and that `--object` is required)*. It reads the sources by their place in the directory it runs in, `runtime/common/`, `runtime/linux/` or `runtime/windows/` with its
`x86-64/` or `arm64/`, and `std/std.kz`, where the C# compiler carries them, compiles them and its own helpers, the functions of no file that programs and the runtime call, IR written out in
`runtime-helpers.kz`, into one module, and leaves out the functions the module does not reach. The clang is `clang-23`, else `clang`, on the path, on Windows each with `.exe` and after them the
one LLVM's installer puts under `ProgramFiles`, and is refused where it is of another major release. The first lines of the text are those the C# compiler writes, the names every file sees and the numbers of the types of the
unions among them, so that one build of stage 1 takes both texts; the numbers of `parse.fives`, the powers of five a parse of a `double` reads (X7), it computes. It
names in its options the libraries of the C functions the module declares, in the order of their names, as the C# compiler does (R16). With `--target name`
it writes the runtime `kurz runtime-ir --target` writes (`cross.kz`; section 2, issue K1256), and `build` with either links a program for that machine: the paths of the command line stay this machine's, the
executable has the other's ending, `--cpu` is asked of clang for that machine, and a block of C functions of the program's own is `not supported`. Both ask the clang for the
other machine's `lld` first and end with the failure `kurz build --target` writes where it finds none; `runtime-ir` finds its clang before it refuses a pair of machines, where `kurz runtime-ir` refuses first.
What starts the program it builds, `run`, `exec` and `test`, takes no such runtime:

    error: the runtime's IR is for another machine
      note: it is for windows-x86-64, and `run` starts what it builds on this one
      help: write it with kurz runtime-ir, without --target

`runtime-ir` exits with 0 where it wrote both files; with 1 and the line of the error, the first problem it met, where a source has one; and with 1 and the lines
`error:`, `note:` and `help:` where the output is a directory, where the clang builds for another system, `error: no runtime for this system`, where no clang of that release is on
the path, where a source cannot be read or the sources lack a function that programs call, and where clang refuses the module. `SelfHostTests` holds the text's first lines and that
table to the C# compiler's in both builds, runs every twenty-fifth corpus case of a run with that runtime as its header says, runs the programs of the actors, of the digests and of
the children with it under the fenced and the counted allocator of `ListTests`, and holds the refusals. On Linux it writes the runtime of each of the
other three systems with a clang that names that system as its target, and holds the options, the libraries, the types' numbers and the functions of the system to
the C# compiler's module of it and the object to its processor. Stage 2 is linked to the runtime stage 1 wrote there and writes that runtime again,
text and object byte for byte, in the test of the stages (section 2, issue 31).

The line of a refusal is in the C# compiler's form: `file:line: id: message` for an error and `file:line: not supported: text`
for a construct stage 1 does not read, the ids and the lines the C# compiler's and the words of the messages stage 1's own, with
no `help:` line.

It reads the print of an `int`, a `long`, a `bool` and a `string`; declarations, inferred, typed and `mut`, and assignments; `+`, `-`, `*`, `/`, `%` and a unary `-` on `int` and `long`, whose overflow a test build raises as `overflow` at the operator's line and a release build wraps, and whose division by zero raises `divide-by-zero`, as the C# compiler emits them; `==`, `!=`, `<`, `<=`, `>`, `>=`, `&&`, `||` and `!`, `==` and `!=` on a `bool` and a `string` too; `if` and `else`, `while`, `break`, `continue` and `for` over a range, `a..b` or `a..<b`, whose end before its start raises `reversed-range-at-run-time`; functions of `void`, `int`, `long`, `bool` and `string`, with parameters of those types and a block or `=>`, and their calls; the literals of those types, a string's escapes, `\n`, `\t`, `\"`, `\\` and `\{` (L7), and `\'`, `\0`, `\a`, `\b`, `\f`, `\r`, `\v`, `\u`, `\U` and `\x` with their digits (L16), and comments. It reads `data` types written on one line, of fields of those types, of other `data` types and of enums, and a type without fields, whose one value is its bare name, with or without a body (D1, D2, D8, D16): their values, made by the type's name and an argument for each field, their fields, read with a dot (D14) and assigned through a `mut` variable that holds the value, through fields of fields too (D4), and `==` and `!=` on two values of one type, field by field (D3); and enums on one line or over several, with a comma after the last value or none (L4), their values numbered all or none by literals of an `int` (D12, D20), read as `Level.Low`, compared with `==` and `!=`, and, where numbered, ordered by their numbers, read as an `int` by `Number` and made of one by `Plan.From(n)`, the value or the case `Invalid`, `enum-number` where none is numbered and `unknown-name` for another function (D18, D20). It reads `flags` types, their names on one line or more, numbered all or none by literals of an `int`, the names' bits 1, 2, 4 and so on where none is numbered (D13, D19): a set is an `i32` of its names' bits, made by `|`, `&`, `^` and `~` on sets of one type, tested by `Has`, compared with `==` and `!=`, read as an `int` by `Number`, made of one by `From`, or `Invalid` for a bit no name has, empty as `None`, a key of a map, and printed as its names joined by ` | `, the empty set as `None` (D17, A13); `flags-number` for more than 31 names, at the 32nd, before any number, for a name without a number beside numbered ones, a number that is no constant, a call of a function of the file without parameters, or not one bit, a bit given twice and a name `None`, the error of a literal that no `int` takes, `type-mismatch` for an order of sets and for sets of two types, `syntax` for a `match` on a set and `unknown-name` for a call on the type by another name than `From` (D13, D19, V10). It reads `with` on a `data` value its variable holds in its own place (D10), each field named once, its value on the line of its name, the values read in the order written and given as their fields' types take them, the copy counting each counted field it keeps (D5); `type-mismatch` for a value of another type, `nullable-unchecked` for a nullable one, `unknown-name` for a field the type lacks and `syntax` for a comma after the last field (D5, N2, L4). It prints a `data` value as `Name { Field = text, ... }`, written in one block as the C# emitter writes it, and a value of an enum by its name (A3, A4), and in the text of a value that holds an instance of a class or a `data` value whose type declares `Text()` what that `Text()` gives, through a `weak` reference too (A5, A7, R3), a class without one being `no-text` and one without `pub` `not-visible` (A9); the text it makes of a number or of a `data` value to print it is a block of its own, counted (R1) and let go of once printed. It reads unions, written `A | B` and named, `union Pet(Cat, Dog)`, of those types and of other unions, a `void` case in a function's result and in the type of a parameter and of a variable (D9, D22, D23, O10): a value of a case where its union stands, `==` and `!=` on two values of one union (D3) and on two unions written with `|` whose first cases are the same and one of which holds every case of the other, in either order, a pair whose first cases differ being `type-mismatch` (D3; design record, section 4), a named union beside another union being `type-mismatch` (D3, D23), a case read as the other's case where it widens into it, `int | string` beside `long | string` compared as `long | string`, its first case read as `long` before the first cases are compared, as the C# checker reads it *(assumed: the record's reading of a case that widens, which the rule's words do not name)*, and the print of a union, the text of its case; `match` as a statement and as a value (C4, C9), over a union, an `int`, a `long`, a `bool`, a `string` and an enum, with arms of a type, with a name or none, of a literal, of an enum's value, `else` and `else` with a name, each arm a statement or a block, and an expression where the `match` gives a value, or a `throw` where another arm gives one (O6); and a call whose result lists cases beside its success, whose success, the whole type argument where the function writes a type parameter for it (O1), it takes where no type that holds those cases stands, and whose other cases leave the function where its result lists them (O1 to O3), or that a postfix `else` takes, after a call of a function, of a member or of a core type's function, `int.Parse(s)`, as a statement too, each arm a case's type, with a name or none, or `else`, with a name or none, recovering with a value of the success's type, which may stand alone as the last statement of its block and may be a call with an `else` of its own (O5), returning, or a `break` or a `continue` of the loop around the call, or, after a `void` success, a statement or a block after which the code goes on (O5, O10); an arm that opens with a `match` gives its value where an arm of that `match` gives one, and is a statement elsewhere (C9); a statement after one that ends, in such an arm and in the body of `cached`, is read as any other, and no path runs it (E4, N3). It reads `throw` (O6, O7): of a value of every type it reads (a call with a `void` success thrown is `syntax`, O10, and a value of a union with a `void` case, or one that holds such a union, `no-text`, A7), whose text, as `print` shows it, or for an instance of a class what its class's `string Text()` gives, with `pub` or not, and the name of its class where it has none, an instance that the thrown value holds among them, goes with its file and its line to the runtime's `Throw`, which ends the process, as the C# emitter's `EmitThrow` writes it where no block of `on crash` reads a `Reason`; and the bare `throw` of an arm of a postfix `else`, in its last statement and in the blocks inside that, which throws the case the arm took: the arm's type's; the cases left after an `else` with a name, and after an `else` where an arm before it took the `void` case beside a success that has a value; the cases beside a `void` success; or the call's union after any other `else`, as the C# emitter's `elseCase` gives it; outside every arm, in a statement before an arm's last and in an arm that took the `void` case it is `throw-needs-value`. A `throw` ends its block, its function and the way to it as a `return` does (F3, N3). The statements of a block after a `throw`, a `return`, a `break` or a `continue` are checked as code no path reaches and written where nothing runs them (F3, N3). Nothing runs after a `throw`, so it lets go of nothing and takes no count: what its text reads is kept to the end of the process by its variable, a loose value of its statement, the arm's name or the hold of the call's result. It reads a string over several lines, a `"""` block: each line of its text without the indentation of the closing line, `block-indentation` at a line that does not start with it, the text's holes and escapes those of a string on one line, a hole's errors at the hole's own line, and `syntax` for text beside the opening quotes, a closing `"""` after text on its line and a block never closed (L13, L15); and a raw literal, `r"..."`, `r#"..."#` with at most 255 `#` and `r"""`, its text as it is written (L20), in a hole of a string too, but for a block there. It reads interpolation (L6): a string's holes, of every type it reads, each written as `print` shows it (A2 to A4) and all of them in one block, as the C# emitter writes them, a `}` outside a hole a character of the text (L7), and a number's format after the first `:` outside the brackets of its hole, written by the runtime's `FormatHex` and `FormatLong` (X13); the members `Contains`, `StartsWith` and `EndsWith` of a string, given a string or a `char` (X1), `Substring`, given two `int`s, a `long` among them `narrowing-conversion` (T7), whose part past the string raises `index-out-of-range` and whose cut inside a code point `not-char-boundary` (X2, X10), and `Trim`, `TrimStart` and `TrimEnd`, without an argument or of a `char`, and `TrimAscii`, `TrimStartAscii` and `TrimEndAscii` (X4), and `ToLower` and `ToUpper`, with the table of the direction once in the module, and `ToLowerAscii` and `ToUpperAscii` (X3); and `<`, `<=`, `>` and `>=` on two strings, by their bytes (T32). It reads a `char`, an `i32` of its code point, and its literal, one code point or one escape between two `'`, in a hole of a string too (T21, L7, L16), where a literal of none, of several or with no `'` on its line is `syntax` and a wrong escape `unknown-escape`: compared with another `char`, by the code points, shown as its text, by the runtime's `TextOfChar` (A8), the item of a string's and a `TextBuilder`'s `Chars`, whose loop, count and item at a position read the text in place and which is a `List<char>` as any other value (T15, T16, X15; `compiler/kz/characters.kz`), an arm of a `match`, a default value, the value of a `static` field, an item sorted by and a map's key, its search in a string that of its bytes in UTF-8, by the standard library's `Utf8`; `type-mismatch` beside a number or a string and in a conversion to a number (T1, T10, T18). It reads the keywords a file declares, and in a program of several files those of every one of them (F10; `FindInFiles` in `compiler/kz/keywords.kz`) (chapter 21, `compiler/kz/keywords.kz`, `declared-names.kz`, `keyword-lists.kz`, `keyword-parts.kz`, `keyword-types.kz` and `keyword-values.kz`), found before anything is parsed, so that a use may stand before its declaration, and in a file before that of its declaration (J1): a pattern of fixed words, of quoted tokens, of expression slots, of name slots, of block slots, detached ones among them, and of optional parts, whose code stands in the groups of the template (J2), and a use as
a statement (J3), whose expression slots are variables in front of the template, in the pattern's order (J5), and which reads the template again on the use's line, the names it declares and its slots renamed to names no word of the file holds, those in the holes of its strings too (J7); a template is read once where it is declared too, as a function of its expression slots, so that its errors stand there without a use, and once more for every set of its optional parts a use can leave out, whose expression slots are then no names (J2). A name slot the template reads and does not declare stands for what the use's name names (J7), known at a use alone. A declaration no use of the program reads that way is read with such a slot as a name of no known type (`unread-slots.kz`): a value made of it has no type and no error, what holds none of it is held to every rule, and a comparison, a condition, a text with a hole and a call of a function of the program have the type they have whatever the name is; the errors around one in another form, an argument of a method or a `match` as a value among them, are told at a use. An error in such a use is `not supported` but for two: a name the use gives that names nothing is `unknown-name` at the use, and a call of a method that changes the value the use names, `c.Add(1)`, is `syntax` at the line of the template that writes it (M5). A template that assigns such a slot, `c = 1` after a read of `c`, `c[0] = 1` and `mut c` as an argument among them, is `syntax` at that line, and one that reads a slot before it declares it with a type or `mut` is `unknown-name` at the read. `this` in a template that reads a slot is `unknown-name` at its line, as in every other (J7, V10). A name slot the template declares at its own outermost level is a name that a use at the top level declares for the whole program (J17): a constant of the module where the build folds its value, which a default, a `static` field's value, state and a cache's time and bound read too, and else a value that the use's code makes once, before the first line of the top-level code, whose read in a function tests that it was made, `unknown-name` at run time where it was not. A read of a name not made there, by the use's code or by a function its calls reach, is `unknown-name` at the use. A `return` in a detached block, and a `break` or a `continue` that leaves it, is `keyword-jump` (J6). A use stands as an expression too (J11), at every place an expression has, `print(twice 3)`, `v = 1 + timed { ... }` and `if twice 3 > v` among them, but the place after a word of the pattern of another use, where it is `not supported`, as a use is whose value can hold a function; a change its statements make to a variable whose value the expression around it holds is `changed-while-held`, and `not supported` where this compiler does not know what is held, as in the block of an arm in generic code (M7): a block whose value is the expression its template ends in, read against the type that stands around the use, `keyword-place` where the template ends in none, and `syntax` where that is a call or a `loop` with no value, or where the use of a template that ends in a value other than a call or a `loop` stands as a statement. A type slot, `<type K>`, takes the type the values of a use's expression slots give it, as the type arguments of a call are inferred (J5, T27), two types `type-mismatch` and none `cannot-infer`; at the declaration it is a type parameter with no limit (J8, T19), whose name is the template's own (J7), `redeclared` where a variable of the template takes it, and `syntax` where the type of no expression slot names it (J2). A keyword whose pattern ends in `into` and a list's name adds an entry with each use (J12): the list is a variable of the top level declared with its type and no value, and holds the values the templates of the uses end in, in the file's order, constant data of the program that nothing frees and a change copies first; `keyword-entry` where the list is `mut`, of another type, has a value or is declared nowhere, or the use stands in a block or as a value, `keyword-entry-value` where the build computes no value of the entry, and `keyword-place` where the template ends in none. A slot the template names nowhere, two expression slots with nothing between, a group that names no one part or that no `]` closes and a declaration in a block are `syntax`, a use inside its own template `keyword-depth` (J8), a core word or a word declared twice `keyword-redefined` (J9), a use that does not match `keyword-no-match` (J3), a name of the template that a variable or a member around the use takes `unknown-name` there (J7), and a declaration without the grant `keywords` `keyword-grant` (J10). It reads lists (M9, M11): `List<T>` and `Bytes`, a `List<byte>`, of every type it reads, lists among them, made by `List<T>()`, `List<T>(capacity)` and `Bytes()` and by a literal `[a, b]`, which takes the list type that stands there or the one list type among the cases of a union there, and else the type of its items, which an item that is `[]` takes from the others, `[]` alone and items of no one type `cannot-infer` (T27), but items of more than one type that are all integers, a `byte` among them, or among which a union stands, which it says `not supported` to, a `..` before an item `syntax` and an item past a `byte` `constant-overflow`; a list's `Count`, its item `xs[i]` and its part `xs[a..<b]`, `xs[a..b]`, `xs[a..]`, `xs[..<b]` and `xs[..b]`, at positions of every integer type, whose position outside the items raises `index-out-of-range` and whose end before its start `reversed-range-at-run-time`, or `reversed-range` where both ends are literals (C8); `Add`, `AddRange`, `Insert`, `RemoveAt`, `Clear` and `Reverse`, of a list of bytes `AddLittleEndian` and `AddBigEndian`, which put a whole number wider than a byte into it (X17), and the write of an item, `xs[i] = v`, through a `mut` variable that holds the list, `mut-required` and `assign-immutable` through another variable or a parameter (M4, M5, M7); `Contains` (X9); `==` and `!=`, item by item; `for x in xs` (C6), over the list as it stands at the loop's start; and the print of a list, `[1, 2]` (A4). It reads the integer types `sbyte`, `byte`, `short`, `ushort`, `int`, `uint`, `long` and `ulong` (T2, T3): each widens into a wider type of its signedness and an unsigned one into a wider signed one, by its sign (T8, T23); two operands take their common type, an `int` for two narrower than an `int` (T28), `sign-mix` where neither widens into the other (T9); a value where a narrower type stands is `narrowing-conversion` (T7) and where one of the other signedness that it does not widen into stands `sign-mix`; an unsigned type adds, divides, orders and is printed without a sign, and `-` on a `uint` or a `ulong` is `not supported`, as the C# compiler says it; and `T.MaxValue` and `T.MinValue` are constants, which an operator and a conversion fold (T3, T6). It reads a string's `Bytes` and `string.FromUtf8Lossy` (T15); and the conversions to each integer type, `int(x)` among them (T10, T20), a constant folded in the target and `constant-overflow` where it does not fit, and a value the target does not hold `overflow` in a test build and wrapped in a release build, as an overflow is (T4, T5), tested as the C# emitter tests it. It reads `data` types that hold a value of their own type (D10, D22, R6), directly, through a union, through another `data` type of the file or through a list, and named unions that hold one only through a `data` type of the file: their values made, their fields read and assigned into through a `mut` variable, compared, printed and matched, and held by a variable, a parameter, a field, a case and a list's item, as the C# compiler reads them; a named union that lists itself, directly or through other named unions, is `union-cycle` at the union of the cycle read last, through the unions on its way, once for the cycle (D22). It reads the methods of a named union's body, `pub` or not, overloaded ones too, each a function of the module whose first parameter is the union's value, `this`, which a `match` reads, and a call of another by its name alone (D24, K7): a private one called outside the union is `not-visible`, a member the body does not declare, read or called, `type-mismatch`, also where every case has a member of its name, and a field in the body `syntax`. It reads classes (K1, K2, K7): `class Name(...)` with its fields in parentheses, `mut` before a field a program can assign, and a body of methods, `pub` before one called outside the class (F9); an instance, made by the class's name with an argument for each field, a reference to one block that every reference shares, so that a write of a `mut` field through any reference, a loop's variable over a list of instances among them, is seen through every other, a change of a list a `mut` field holds and a write of its item so too, by the field's name alone inside a method among them (M4, M5), and `assign-immutable` for a field without `mut` (K1), `mut-required` for a change of its list and a write of its item; a method's call, the instance first, as `this`, and a field and a method of the instance named alone inside a method (K7), `not-visible` for a method without `pub` called outside its class (F9); `==` and `!=` by identity for a class with a `mut` field and by the fields for one without (K4), and by the fields named after `equal by` for a class with that clause, a `mut` one among them, in the clause's order, each once, a map in a field that does not count holding back no comparison (K5, K8, M9), `equal-by-unknown` for a name that is no field (K8); a method named as a field `redeclared` (V9), and one named `Equals` or `GetHashCode` `equals-method` (K5); the print of an instance and a hole of one, its class's `pub string Text()`, `no-text` without one and `not-visible` for one without `pub` (A4, A9, A15), and a value of a type from which others derive those of the texts of each (A4, D16); and `reference-cycle` for a class that reaches itself through the types of its fields with a `mut` field on the way, at the first class of the cycle in the file (R2). It reads the fields of a class's body, `Type Name = value`, `pub` and `mut` before them or not, after the fields in parentheses or in a class with no parentheses, made by its name and `()` (K7, K14): each given by its value where an instance is made, in their order, a value reading by name the fields before it, itself, a field after it, a method of the class and `this` `unknown-name` (V10), a method of the class hiding a function of the file of its name there; `not-visible` for one without `pub` read, assigned, changed or called outside its class (F9), `field-unassigned` for one with no `=` where the class's body declares no
constructor (K14), `redeclared` for a second member of a name and for a variable, a parameter or a loop's variable named as a member of the type around it (V9), `static-mismatch` for a member named by its class (K19), and `type-mismatch` for a field that is called (F11); a class's properties, `Type Name => value`, each a method that every read calls, through an instance or by its name alone inside the class, so that no test of one read holds for another (K7, N9): `not-visible` for one without `pub` read outside its class (F9), `assign-immutable` for an assignment of one, `type-mismatch` for one that is called, `mut-required` for a change of the list or the map it gives, `mut-at-call` for one after `mut` (M5, M7), `static-mismatch` for one with no instance (K19), `redeclared` for a second member of its name (V9) and `syntax` for `mut` before it; the constructors of a class's body, each picked by its parameters beside the others and the primary one (F13), two of the same types `duplicate-function` at the second one's line (F12), one without `pub` `not-visible` outside its class (F9), each run after the values of the fields that have one, its block assigning every other field: `field-unassigned` at the constructor's line where a path leaves one, and at a read of one before every path to it assigned it, `assign-immutable` for a second assignment of one without `mut`, and `: this(...)`, which runs another constructor on the instance first, its arguments read with no instance, `static-mismatch` for a member of one, `constructor-must-chain` for a constructor beside a primary one that calls none (K14); a class's `static` fields, each the constant its value gives, of literals, operators, conversions of a number and other `static` fields, read before the code that reads it whatever their order, or, for any other value, of a list, a map, a `data` value or a number that a call gives, computed at its first read (K20, `statics.kz`): a function of the class that no name of a program calls holds the value, the module holds the field's place and its entry, and a read loads the entry's word and, where the value does not stand, calls the function `static.first` of the field, which computes it, copies it into a heap of its own with the count of a constant on each block and hands it to every thread; `static-cycle` for values that read each other in a ring, at the ring's first field in the file, through the calls they make too, `static-wait` for one whose calls lead to a wait, both with the way in their texts and found by a walk over the graph of the calls that the build keeps for its call loops, `assign-immutable` and `mut-required` for a write into what a field holds and a call that changes it (K18, K20, M5), and `static-state` for a `static mut` one and one that holds an instance (K18); its `static` methods, functions with no `this`; both read by the class's name, and by their names alone inside the class, `static-mismatch` through an instance and for a member of the instance in a `static` member (K7, K19); `this`, the instance or the value inside a method; a field in reach by its name alone and a class's method before a name every file sees, a type and a function of that name (W1, issue K827), but for the type of its name that a field, a `static` field or a property has, before a `(` and before a member that no value of it has (K7, issue K1289); and a list and a map a path of fields gives an instance of, changed through it. It reads a class that derives from another class of the file (K6): `class Id(...) : Base` with fields of its own after the base's, which its constructor takes first, and `: Base(...)` with the arguments of the base's constructor, read from the class's own parameters (K10, K11), its instances with the base's fields first; `virtual` and `override` before a method, a call of which runs the method of the class the instance was made of, and every other method, property and field of the base, by its name alone inside the class too (K7); an instance where one of a base stands, as an item, a field, a case, a nullable value and a result among them; a constructor of the body with `: base(...)`, and the base's constructor without arguments run first where none is written (K14); `==` of two instances held as their base, equal where one class made both and that class finds them equal (K13), with the base's `equal by` and the class's own after it (K15); and the text of the instance's own class (A9). Its errors are `hides-member`, `override-without-virtual`, `override-return-type`, `base-field-clash` (K11, K16, K17), `no-primary-constructor` (K16), `argument-mismatch` where the base has no constructor without arguments (K14), and for a private method or constructor of a base `not-visible` (F9). A member marked `internal` is seen in its folder, so everywhere in a program of one folder, by a derived class too, and `pub` beside it is `syntax`; it implements no method of an interface (`interface-method-private`, K7), and a `Text()` so marked is `not-visible` to `print` and to a hole (F9, A9). It reads an interface with the signatures of its methods (K7), a class that names one or more after `:`, after its base where it has one, each method of theirs its own or an inherited one, `pub` and of the same parameters, the words `mut` and `move` before them among them, and result; an instance where an interface of its class stands, a call through one, and `==` of two (K13); `closed` before a class, a `data` type or an interface, an interface that names one `closed` interface after `:`, with the classes that name both, and an `impl` block of a `closed` interface for a class with no base and no derived class, whose methods read no instance and are called through the interface (K21); and in a `match` and after a postfix `else` an arm of a class or an interface that is no case itself, which takes the instances that are of it, held as the arm's type (C4, O5), and one of a type above cases, which takes each of them. An arm is reached no more after one of its type or of a type above it, and arms of each type that names a `closed` one take all of that (O8). A thrown value whose type declares no `Text()` gives that of the class the instance was made of, or its name (O7). The errors are `interface-method-private` and `missing-member` (K7), `closed-made` (K21), and `syntax` for a body of a method in an interface and for arguments after one (K7, K10). It reads a `data` type that derives from another of the file (D6, D7, D21), its value where one of a base stands, `virtual` and `override` in its body (D16, K7), `==` by the type held (D15), `with`, which keeps that type (D5), arms of a type and of its base (C4), and a list literal of items of both, which has the base's type (M11, T27); its errors are `base-cycle`, `unknown-name`, `type-mismatch` and `redeclared` for the base and the fields, and those of a class's method with `override-mut` for one of its body. It reads a generic function (T19), whose body is checked once on its text, a value of a type parameter being one of a type nothing is known of, and which is a function of the module for each list of type arguments a call writes or its arguments give (T27): from those whose type is known, a value of a generic type, a list, a map and a nullable type among them, then from the list literals and the literals. It reads a generic `data` type with fields in parentheses, a type of its own for each list of type arguments, declared where the program names it first, whose text has the name its declaration gives (A3) and whose type arguments a call that makes a value takes from the fields, and the methods of its body (D16), each checked once on its text, called or not, and emitted for each list of type arguments of the values the program calls it on. A generic function or such a method that reads its type, or passes its type parameter to one that does, is checked in those copies alone (T33), the second where its text shows the type it gives: that of a name, a field, an item of a list, a list literal or the result of a call of generic code. A method of a class, an actor or a `data` type, of a generic one too, takes type parameters of its own (section 4, T19), which a call writes, `shop.Within<int>(...)`, or its arguments give: it is checked as a generic function is, stands in the module once for each list of type arguments, `Shop.Within<int>` or `Pair<int, string>.Fold<bool>`, and is found, inherited and `not-visible` as any method (K7, F9). It reads a generic class (K1) with fields in parentheses and fields, methods and properties in its body, a class of its own for each list of type arguments, whose methods are checked once on their text, called or not, and emitted for each instance the program names, and a generic actor (U1), whose `spawn` writes the type arguments or takes them from its arguments (U2); `param-not-crossing` is a message of it, or one of any actor with type parameters of its own, that carries a value of a type parameter whose limits do not name `Crosses`. Either implements the interfaces after its name (K6), each instance with a table of its own. The errors are `cannot-infer`, for a generic type written without its type arguments too, `syntax` for another count of them, `argument-mismatch`, and `growing-type-argument` (T34) at the call that passes a function its own type parameter inside another type. It reads the limits of a type parameter (T19), interfaces and a class before them, of a function, of a `data` type, of a class and of an actor, and `Crosses` among them (U1), which a type meets where every value of it crosses into an actor with no word (U12), and `Key` (M9), which a type meets that a map takes as its key, and a type parameter where its own limits name them: a value of the type parameter has the methods of its limits, and stands where a limit, or a type above it, is required, each copy calls the method of the type it is made for, and an interface whose one method is `string Text()` is met by every type that has a text (A10). The errors are `limit-not-interface`, `type-mismatch` for a type argument that does not meet a limit and for an operator on a value of a type parameter, `syntax` for a limit named twice, and `ambiguous-call` for a call of a method that two limits declare with the same parameters (F13). A function that reads its type (T33), or passes its type parameter to one that does, may have a limit and call a function that has one: its text is checked against the limits at the first copy for each kind of type argument, `type-mismatch` for a limit its own type parameter does not name and `unknown-name` for a member no limit declares. The errors a copy gives for its type, `kind-not-read`, `const-assert-failed` and `secret-logged` of a member of a secret, stand at the call that makes the outermost copy, the first one in
the order in which the C# checker reads the program. A program with such an error is read a second time, with each call that asks for a copy noted (`compiler/kz/copy-lines.kz`); one without is read once. It reads `f.HasDefault`, `f.Default` and `f.InConstructor` of a field in a loop over `T.Fields` (T33) and in the lambda of `T.Make`, the code that the first and the last exclude left out of the pass (`FieldDecides`), and `T.Make(f => ...)` (T33), the value of the `data` type a copy binds, whose lambda's body is read once for each field of the constructor, and `T.From(n)`, the value of the `enum` or the `flags` type it binds, or `Invalid`, as that type's own `From` gives it. It reads an attribute before a field of a `data` type (D25), whose type derives from `Attribute`, each once before a field, with its values, each a constant, and what each `DataId` of a type says (D26; `compiler/kz/attributes.kz`). `f.Attribute<A>()` is the construction that the brackets write, made at the read, or `null`, and what `== null`, `?.` and `??` give of it is folded (T33, `AttributePart`). `f.Has<A>()` and `f.Is<A>()` are constants of a field's pass, a `match` over one is read as the arm that holds, and `T.Fields.Count(f => ...)` is a constant of the copy (T33), in a `const assert` (T37), before an arm on `T.Kind` and in the condition of a case. `T.Item`, `T.Key`, `T.Value` and `T.Inner` are types in the body of a function (T33, `compiler/kz/type-parts.kz`), which is checked in its copies alone then, and `not supported` in a signature, in a field and in a generic class. A loop over `T.Cases` and `T.Cases.Count(c => ...)` read each case of a union as a pass over a field is read, its attributes, which stand before it in the declaration of a named union (D25), among them. A loop over `T.Values` and `T.Values.Count(v => ...)` read each value of an `enum` and each name of a flags type so, in the order of the declaration: `v.Name`, `v.Value` and `v.Number` are written as the constants they are in that pass. `T.IsFlags` is the constant `true` or `false` of its copy, and picks an arm as `T.Kind` does. `V.FieldType<A>`, the type of the one field of `V` with the attribute (T33, D25), stands in a signature, in a body and as a field of a generic `data` type (`compiler/kz/field-types.kz`): a type of its own until a type argument is put in for `V`, so that nothing is inferred from it, then that field's type; a type without one such field is `type-mismatch` or `kind-not-read` where the program writes the type or makes the copy, and a key that holds a reference to its own row `type-mismatch` at the key. A `static` method of a generic `data` type is called by the type's name, its type parameters given by the arguments or written, `Ref.To<User>(2)` (D16, T19). `Table.Uses.Count(t => ...)` is a constant of a copy too, over the types that the fields of the program's `data` types write with `Table` (`compiler/kz/type-uses.kz`), and a `match` over a condition with such a count, or with one of fields, reads its one arm. A case with a condition (O12, `compiler/kz/case-conditions.kz`) is one of the copies its condition holds for alone, so that a caller handles it where the copy has it and the body gives it there; the errors are `case-condition` for a condition that reads a parameter's value or no type parameter of its function, and those of the condition's own text. A call with cases keeps them as an arm of a `match` and as a side of a conditional wherever the call alone does, as a field after `with` too, and unwraps on the right side of `??` (O4). It reads the type of a function (F11), a lambda (F7), its body an expression or a block, its parameters typed by the type around it or written, its result the one that type gives or its body's first value, and a call of the function a variable holds. A lambda takes the variables of the code around it that it reads, by value, `this` among them (F15), and what was known not to be `null` there is known in it (N3). One made while an instance is built, in the value of a field or in a constructor, takes the value of each field it reads by its name that has no `mut`, is no `weak` reference and was assigned on every path, and not the instance. The errors are `capture-assign` for a change of a variable it takes, `changed-while-held` for a list or a map that `Add` or another member changes while an argument of the call can keep a lambda that reads it (M7), `cannot-infer`, `type-mismatch`, `missing-return`, `syntax` for a body without a call where the result is `void` and for the name of a function as a value, and `nullable-unchecked` for a call of a function that may be `null`. It reads the queries of chapter 24 (`compiler/kz/query-parser.kz`), with `syntax`, `type-mismatch`, `mutable-key`, `enum-number`, `redeclared`, `mut-required` and `overflow` of a sum at its line. A call of `Where`, `Select`, `OrderBy`, `ForEach`, `Sum`, `Min`, `Max`, `Any`, `All` or `Aggregate` on a list is `unknown-name`, as that of any name a list does not have (V10), without the query that the C# checker gives as its help. It reads the sorts of a list a `mut` variable or a `mut` field holds, `Sort`, `SortUnstable` and `SortBy` (X8), after `?.` too, with `mut-required`, `argument-mismatch`, `type-mismatch` for an item or a key `<` does not order, `enum-number` and `changed-while-held`. It reads the conditional `c ? a : b` (T40): each side on its branch, with what the condition shows there (N3), of the type written around it or of the one a side widens to, on the right of `??` of the left side's type without `null` where both sides fit that, as a `match` there is by the values of its arms, a `loop` by those of its breaks and a keyword's use by its template's (`AfterNull`), as an argument of its parameter's type and as an item of the list's, where a `match`, a `loop` and a keyword's use stand so too: beside others of the name, and where the call or the list infers the type, one whose sides have no type in common leaves both to the other arguments and items (`ApartType`), as one whose type fits none of the functions the arguments of other forms leave does (`LeftToOthers`), and one with a side whose type this compiler does not find before it reads it, or whose sides widen to one another as two classes do, is `not supported`, as a `loop` and a keyword's use are there, and as a list literal is that is an argument of a name with more than one function and holds such a conditional (`WeighList`), a side of literals or of `null` after the other side and in its type, and the call with cases as a side, which keeps its cases where the call alone would (O4), as one that is an arm of a `match` does; a conditional that is a statement and a `:` after a statement on its line are `syntax`. It reads a block of its own (C13, `ParseOwn`), and it reads the label of a loop and the `break` and the `continue` that name it (C12), also in an arm of a postfix `else`, with `duplicate-label`, `label-shares-name`, `label-not-loop` and `unknown-label`, and a `loop` whose breaks give a value (C11), as the whole value of an assignment of a variable, a declaration, a `print`, a `return` or a `break`, and as a statement, which drops it, with `break-value`, `type-mismatch` and the `syntax` of a `loop` none of whose breaks gives one. It reads the body of a `data` type (D16): its methods, `pub` or not, a `pub` one `virtual` too, which no type overrides here, so that `override` is `override-without-virtual` (K7), each a function of the module whose first parameter is the value, `this`, passed as its type holds it, a plain value or the address of its block, and borrowed for the call as an argument is, called on a value and by its name alone inside another method of the type, where a field named alone is the value's, `not-visible` for one without `pub` called outside its type (F9), `redeclared` for a method or a field of the body named as a field (V9); the print of a value and a hole of one, its type's `pub string Text()`, `not-visible` for one without `pub` (A4, A9); `field-unassigned` for a field of the body without `=`, and `assign-immutable` for a field assigned in a method without `mut` (M5, M6); and it says `not supported` to an argument of a method's call that changes the list or the map whose `mut` variable the value is read from, an item of it among them, which the C# compiler reads, as it copies the value, while stage 1 reads the item with no count of its own (M7). It reads the fields of the body with their values, `Type Name = value`, `pub` and `mut` before them or not (D16): they stand after the fields in parentheses in the value's text, its `==` and its hash, each made by its initializer, in their order, where a value is made and again where `with` copies one, an initializer reading by name the fields before it, itself, a field after it and a method of the type `unknown-name`; `assign-immutable` for one without `mut` assigned and for one named in a `with`, and `not-visible` for one without `pub` outside its type (F9). It reads the `mut` methods of the body (M5, M6, M7), whose `this` is the place of the value, as a `mut` parameter's is, found before the arguments are read, and which assign its fields by their names alone, change a list or a map a field holds and pass a field as `mut` in its place, by its name alone or through `this`: in any expression on a `mut` variable, on a path of fields from one and on an item or an entry, after `?.` too, where a value the method changes that the expression holds is `changed-while-held` as beside a `mut` argument, on a `mut` field of an instance of a class, and in another `mut` method of the type by the name alone and on a field named alone, with `changed-while-held` for a value read from `this` in the same way; `mut-required`, after the errors of the arguments, on a variable, a parameter, a field of an instance and a `this` without `mut` and on the value a call or a `with` gives, a statement that starts with such a value being `not supported`, and `not-visible` for one without `pub` outside its type. An instance's block holds the count of its holders, where a `weak` reference of the file can point at its class a count of those references, with one for all of its holders together, and its fields, as the C# emitter's does (issue K901; the names after each `weak` of the file, the holes of its strings among them, are read before the first block is laid out); its last holder lets go of it through its type's work list (R1), and the block is freed with the last of its `weak` references, or at once where it counts none. It reads `weak Name?` before a class (R3), the type of a variable, a parameter, a result, a field and a list's item: a value of the class stored there counts the block and holds no instance, and a read gives the instance with a count of its own, or `null` once its last holder let
go of it, the item a `for` walks among them; `weak-value` before another type and `weak-not-nullable` without the `?` (R5); a test of `null` shows such a path not null, which a call, a write of an item of a list or a map and the end of a block that declares a variable end, and nothing where its condition runs a call, as the C# checker reads it (N3, R4); a class that holds one in a field, directly, in a list, in a `data` value or in a map that holds one as its value, in a list or in a `data` value, compares by identity where it names no fields with `equal by` (K4); and `mut-required` for a call of a method that changes a list or a map through a variable that is `weak` (M5). It reads a `raw` block, `raw-not-allowed` where its caller names no grant `raw`, and in it, else `raw-required` (R7), what reads or writes raw memory: `*p` and `p[i]` with an `int` or a `long`, each read and written as the type `p` points to, `.Pointer` of a string and of a list, `string.Allocate` and `string.FromRaw`, and `List<T>.Allocate` and `List<T>.FromRaw`, whose block the string or the list takes over and lets go of once (R10, R15). It reads the types `T*`, for a pointee that holds no counted reference, else `counted-pointee`, and `void*`; `null` and the comparisons of pointers of one type; `p + n`, `p - n` and `q - p`, which count elements; `&x` on a variable, where it says `not supported` to every other place, among them a field of an instance and a `static mut`, which the C# compiler takes; `Ptr<T>(x)` of a pointer or an address, `long(p)`, and `SizeOf<T>()`, a constant (R10, R14). A pointer into a string or a list holds no count, as in the C# compiler: an append that moves the block leaves the pointer at the block the append let go of. A string that is appended to itself, `s = "{s}..."`, on a variable without a second holder grows in its block, through the standard library's `ListHasRoomFor` and `ListReserve`, and with one makes a block (X16). It reads `static mut` and `thread static mut` at the top level of a file (R13), a global of the module, one of each thread for the second, of a number, a `bool`, a time of 64 bits, a value of an enum, a raw pointer, a `data` type, a union of such and a nullable type of one, whose first value is a constant, that of a `data` type a call of it with constants (F12), read and written in a `raw` block alone, else `raw-required`; `static-state` for one without the grant `raw`, with `pub`, without a first value, whose value is no constant, or whose type holds a counted reference; and `redeclared` for a name the file declares twice (V9). It reads a block of C functions, `extern "C" {` and `extern "C" in "lib" {`, at the top level of a file, `syntax` elsewhere and `native-not-allowed` without the grant `native`, whose declarations may have default values and a `...` at their end, `native-type` for a `mut` parameter and for a type that does not cross to C (R16); the call of one in a `raw` block, with an argument by the name of its parameter, and with further ones in the place of the `...`, `native-type` for one C would widen and one that does not cross; a function of the file in the C calling convention, `extern "C" long F(long x)`, called without a `raw` block; and the type of a C function, `extern "C" (long) => long`, with its nullable form, whose values are the names of such functions and which is called in a `raw` block (R17). A name that C declares is the file's one name of it, `redeclared` at the second (V9). The libraries the blocks name are linked where a program calls or names a function of theirs. It reads the atomic types (R19): `AtomicBool`, `AtomicInt`, `AtomicLong` and `AtomicPtr<T>`, each a view `FromPtr` makes of a word, their members and `Fence` in a `raw` block alone, else `raw-required`, `NotExchanged<T>` of a word's type, and `MemoryOrder`, an order written at the call that Rust refuses there `invalid-ordering` and one read when the call runs chosen among the forms of the operation. It reads `asm` in a `raw` block (R11), its operands `in`, `out`, `lateout`, `inout` and `inlateout` of the classes `reg`, `reg_abcd`, `reg_byte` and `xmm_reg` or of a register by its name, `const`, `sym` of a function, a C function or state, `clobber_abi` and `options`, with `asm-operand`, `named-asm-label` and `binary-asm-label`, read for x86-64 on every machine, as the C# checker reads them; the errors of a `label` operand and of its block too, where one without an error is `not supported`; a build for 64-bit Arm says `not supported` to an `asm`, as the C# emitter does. It reads a `naked` function (R12), `naked-not-allowed` without the grant `raw`, `naked-body` where its body is no single `asm` of `sym` and `const` operands and `syntax` elsewhere than at the top level of a file, emitted whether the program calls it or not. It reads the vector types `Vector64<T>`, `Vector128<T>` and `Vector256<T>` of the ten number types wherever a number stands but in a `static` field, `Create` of one value, of one for each lane or, for `Vector128`, of two halves, `GetElement`, whose index past the lanes is `index-out-of-range`, `GetLower()`, `GetUpper()` and `ToVector128()`, and the members that read the same bits as other lanes, `AsByte()` and its siblings; the intrinsics of the classes of `X86` and `Arm` that the C# compiler has, `argument-mismatch`, `constant-overflow` and `lane-out-of-range` among their errors; and `IsSupported` of a class, whose test guards the intrinsics of that class and of those it derives from where the flow shows it true, as it shows a path not null, a call elsewhere than there and in a `raw` block `intrinsic-unguarded` (R18). A block a test guards is a function of the class's features, as the C# compiler writes it ("What the emitter emits"), which takes the address of each variable it reads and gives back how it ended, and an intrinsic in it is its instruction; so are the right side of `&&` and `||` and a side of `c ? a : b`. A function that such code calls by its name, a method and the `Text()` of a `data` value among them, is compiled once more for the code's sets, as is what the copy calls, and in it a test of those sets guards no function of its own. What serves every caller has no such copy: a constructor, a method behind an interface or a class's table, a function that is a value, and what this compiler writes itself, the text, the equality and the release of a type among it. Neither has a `naked` function, nor the functions of the runtime and the standard library, which stage 1 links as an object. A `break` or a `continue` with a label that leaves such code to a loop around the one it stands in is `not supported`, as in the C# compiler (C12). A lambda made in guarded code is a function of that code's features, named after the function the code stands in. Elsewhere, in a `raw` block, an intrinsic of a set past the baseline is a call of a function of that set's features that holds the one instruction. Guarded code that reads a value the code around it holds in no variable is `not supported`; no program of the tests reaches that refusal. It reads a line `use` as the C# compiler reads one that names a folder of names, `not supported`, and gives `syntax` to a path of another form and `reserved-word` to one with a core word (F10, L12). Where clang's assembler refuses an `asm`, stage 1 gives `asm-refused` at its line, in the order the C# compiler gives them (R11, R12, `asm-refused.kz`). As there, an `asm` that no code of the program reaches is none of the build, nor one in the branch of an `if` that a test of another processor's class guards (R18). A `naked` function's label `main:` is a label of its own in stage 1, whose runtime is an object, while the C# compiler refuses it. Stage 1 reads `args`, the program's arguments, a `List<string>` without `mut`, made before the first statement of a top-level code that names it, whose argument that is no UTF-8 ends the process with `invalid-argument` (S13); `eprint`, which writes to standard error, a name every file sees (A17); a top-level `return` with a value, held to `int`, which ends the program with that exit code at once (F17); and `test` blocks, each checked as a function whose code sees no top-level variable and no `args` (Y1, Y5) and emitted by the build of `stage1 test` alone (Y7), which runs them in place of the top-level code, a test with parameters on its `rows` and on the inputs it makes for them, where a type without a generator is `no-generator` for a test without rows and the line `no inputs (...)` for one with them (Y17), the words `within`, `tags` and `skip` after its name held to their forms and the bound to a `duration` of more than 0 ns (Y16, Y18, Y27), and `check` with a `bool` condition (Y6), which in code outside a test ends the program at a false one with the condition's text and, under one of the six comparisons, the values of both sides where both have a text, and `advance` with a `duration` (Y10), which moves the clock that the program's reads of it and the runtime's timers take in that build, and is `advance-outside` where it is none of a test's own statements, and `check snapshot(...)` (Y20) with its errors, its stored texts and `--accept` as the C# compiler has them, and `mock X with Y` (Y9) with its errors and a program for each set of swaps beside the one with the real types, and `per run` before a declaration at the top level, a value that one start of the program computes for every test (Y15), with its errors; and chapter 23's clauses `requires` and `ensures` on a function, on a method of a class, of an actor and of a `data` type, on a constructor and on a method of an interface, checked and run where the C# compiler runs them, a method's own before those it takes from the ones it implements or overrides (I1, I2, I4), with `added-requires`, `several-requires`, `redeclared`, `field-unassigned` and `unknown-name` for `result` as that checker gives them. It reads more than one method of a name in a class, a `data` type, an interface and an actor, all `static` or all of the instance and all or none of them `mut`, those of its bases and of the limits of a type parameter among them, of which a call picks one of those it sees as of functions of one name (F12, F13), and each of which a type overrides or implements by one with the same types of parameters (K6, K7). It reads a type parameter of a function that holds a constant of an integer type, a `bool`, a `char` or an enum, with its default, a call that gives it a literal, a value of the enum or a constant of its own copy, and the constant's value folded where an operator takes it, its default an expression in parentheses too (T35); and `const assert`, whose condition and text it knows from literals, enum values, the constants, `T.Kind`, `f.Name`, `f.HasDefault` and `f.InConstructor` of a copy, operators on them and a
run of the functions it calls, whose checked bodies `Checker.Evaluate.cs` interprets, as the condition of a case (O12) and of a `Count` over the parts of a type (T33) are known (T37). It reads `Map<K, V>` (M9) of keys of every type `==` takes: a number, a `bool`, a `char`, a `string`, a time, a value of an enum, a list, a union and a value that may be `null`, a `data` value, with the number of its type where another derives from it (D3, D15), and an instance, which the map finds by its address where its class compares by identity and else by its fields that count (K4, K5), one of an interface and of a class with derived ones by the class it was made of (K13); two `double` keys are one where C#'s `Equals` finds them equal, so NaN is found and `0.0` and `-0.0` are one key (section 4). It gives `type-mismatch` for a key that is or holds what `==` does not take (T18), `mutable-key` for a key that is itself a class whose `equal by` names a `mut` field, at the line that names the map's type (K12), and reads maps of values of every type it reads but a `weak` reference and an unnamed union with a `void` case: its construction, the read of a key, a value of the nullable type `V?`, its write through a `mut` variable and a `mut` field of an instance, `ContainsKey`, `Count`, `Remove`, which gives the entry's value or `null`, and `Clear`, a `for` of two names over it in the order of its entries (C6, M10) and its text, as a variable's value, a field of a `data` value and of a class, a parameter, a result and an item of a list; a nullable type `T?` of a type it reads, as the result of a function and of a map's read, and of a union in parentheses, `(int | string)?`, the union `int | string | null`, whose test of `null` leaves the union and which a call gives whole (N1, N8), as the C# compiler reads and lays it out, `null` where such a type stands (N6), `==` and `!=` with `null` and between nullable values, lifted (N3, N10), and `??` after a nullable value (N4); a loop of one name over a map, the name a value of `Entry<K, V>`, and `Entry(key, value)`, which makes one (C6); the arguments of the standard library's members, and of its functions on a type's name, `int.Parse(s: t)`, by the names of their parameters (D11); `?.` with a member and `?[` with an item of a list, `null` where the value before them is and the member or the item otherwise, the index run only there, and the members after them in the chain, each read from the link before it and `null` where that is, a value of its own that holds a count of its own, `type-mismatch` after a value whose type has no `null`, a member after them read from a nullable one `nullable-unchecked` unless the flow shows its path not null, and a test of the chain showing every path on its way not null (N5, N3), and a call of a member after `?.` and in such a chain, `a?.M(x)`, `null` where the value before it is, its arguments run only where that is not, the same call on the value's case otherwise, its result made nullable, a `void` one as a statement, a test of it showing nothing of its way, one that changes a list or a map changing it in the place the chain names, a variable, a path of fields, an item of a list or an entry of a map, which the chain's test holds no count of (N5, M3), `mut-required` for one of a call's value or through a variable without `mut` (M5), the call ending what was known of a path a call can change (N9), and a result of a union of outcomes that the subject of `match` keeps whole, `null` added among its cases (O4), and whose error cases the function passes on anywhere else (O1), a union's value after `?.` or `?[` taking `null` among its cases too (N8), as the C# compiler reads and emits them; what the flow shows of a variable of a nullable type and of a path of fields from one, a field named alone in a method among them, which it reads as its type without `null` where the flow shows it not null, as the C# checker's analysis reads it (N3, N7): a test of `null` and `==` beside a value whose type has no `null` on the way where they hold, `&&`, `||` and `!` of them, an assignment and a declaration of a value whose type has no `null`, which narrow, and another assignment of the path or of its root, which ends what was known, through the branches of an `if` and after it, a loop's head, which holds what every way into it keeps, and what its condition's end and its `break`s keep after it, and the arms of a `match` and of a postfix `else`, each from what held before them, whose ends a path reaches joined after them, an arm of a `match` that no `null` reaches, a type's, a literal's or an `else` after the arm of `null`, knowing the subject's path not null; a call, the text of an instance and of a `data` value whose type declares `Text()` among them, and an assignment after its value end what was known of a path through a `mut` field of an instance, as the C# checker's `CallRan` reads them (N9), but for a call that runs no code of the program and is given no instance, `print(1)` among them, and an assignment of a variable the function declares, which end it for a path through a `weak` reference alone (`QuietRan`, `EndWeak`); a comparison that reaches a class with an `equal by` and an access of a map keyed by one end it for every path through a `mut` field, as calls of code of the program, which the C# checker reads them as (K5); the arm of `null` in a `match`, which over a type that holds no `null` no value reaches, with no error, and a second one `unreachable-arm` (N1, O8); the text of a value that may be `null`, `null` where it is, in a hole with a format too (A4, X13); a string's `IndexOf` and a list's `IndexOf` of an item or of a run of items, an `int?` that is `null` where none is found, and `argument-mismatch` for an integer the items' type does not take (X1, X9, N1, F14); a nullable value under an operator, as a condition, an index, the target of a member, the collection of a `for` and where the type it makes nullable stands, which is `nullable-unchecked` at that line (N2); and a `mut` parameter of every type but a `weak` reference, passed by a `mut` variable or a path of fields of `data` values from one or from `this` of a `mut` method of a `data` type marked `mut`, `line = base + Step(mut at)` and `Two(mut p.In.A, mut p.In.B)`, in each expression of a statement it walks whole, where the change of a variable whose value the expression around it holds, by a `mut` argument or by a member that changes a list or a map, is `changed-while-held`, but for a value it copies, made anew or reads after the call (M7), or by a `mut` field named alone in a method, or a path of `data` fields from `this` or from such a field in a `mut` method of a `data` type (D16), whose place is passed, `mut-required` for one without `mut` and `mut-at-call` for one passed twice (M7, K1); a `static mut` variable after `mut` is `not supported`. The block that the place of a `mut` argument or of a `mut` method's value stands in is held to the end of the statement where the path starts at a `mut` parameter or at `this`, since the call can give that value another one through the instance that holds it. In that subset it finds `syntax`, `semicolon`, `braces-required`, `redeclared`, `unknown-name`, `assign-immutable`, `type-mismatch`, `break-outside-loop`, `enum-number`, `flags-number`, `argument-mismatch`, `constant-overflow`, `constant-divide-by-zero`, `narrowing-conversion`, `sign-mix`, `inexact-literal`, `reversed-range`, `unused-variable`, `missing-return`, `union-case-twice`, `union-one-case`, `unreachable-arm`, `match-not-exhaustive`, `unlisted-case`, `unknown-escape`, `unknown-format`, `format-mismatch`, `cannot-infer`, `mut-required`, `mut-at-call`, `nullable-unchecked`, `union-cycle`, `reference-cycle`, `no-text`, `not-visible`, `equals-method`, `ambiguous-call`, `duplicate-function`, `reserved-word`, `throw-needs-value`, `static-mismatch`, `static-state`, `static-cycle`, `constructor-must-chain`, `field-unassigned`, `equal-by-unknown`, `equal-by-weak`, `mutable-key`, `weak-key`, `weak-value`, `weak-not-nullable`, `raw-not-allowed`, `raw-required`, `counted-pointee`, `native-not-allowed`, `native-type` and `default-not-constant`, as the rules it reads raise them, among them `syntax` for a hole that holds no expression or more than one, or a bracket that closes none; `argument-mismatch` for a member given a count of arguments none of its forms takes, and for a search, a trim, a split and a change of case given an argument that none of their forms takes, and for `List<T>()`, `Map<K, V>()` and `Bytes()` given more than a capacity, and for a conversion given another count than one; `type-mismatch` for a `for` over a value that is no list, an index that is no integer, a list's member, `string.FromUtf8` and `string.FromUtf8Lossy` given a value of another type and a conversion of a value that is no number, and for a map's key that is a map, `==` and `!=` of values that hold a map, `null` where a type that holds no `null` stands and `??` after a value that is not nullable; `constant-overflow` for a literal beside an integer whose type it does not fit; `syntax` for an index or an end of a part that is missing, the count and the types of a member's arguments read before the `mut` of its variable, as the C# checker reads them; and `redeclared` for a function or a type named as a name every file sees, which the `; names:` line of the runtime's IR lists (V9, W1). It reads a number literal (L10, L11, L17) in decimal digits, or hexadecimal ones after `0x` and binary ones after `0b`, with `_` between digits and after the prefix and a leading zero, and the suffixes `U`, `L`, `UL` and `LU` in either case: a literal takes the integer type that reaches it, or with none, or with a suffix, the first type of its ladder that holds it, a `ulong` past a `long` among them, `constant-overflow` where it does not fit, as the C# checker's text says, an expression of literals folding in the type it takes, and a literal the C# lexer refuses is `syntax`. It reads the wrapping operators `+%`, `-%` and `*%`, which take the wider of two types of one signedness and check nothing in any build (T12), and `&`, `|`, `^`, `~`, `<<` and `>>` at the levels C# binds them, a shift taking its left operand's type and its count modulo that type's width (T22). It reads the floating-point types `double` and `float` (T2): a real literal, digits with a fraction, an exponent or the suffix `f` or `d`, a `.` before its first digit among them, the nearest value to its digits, rounded once, a tie to the even one, and `constant-overflow` past the range of its type (L11, T6); a literal takes the floating-point type that reaches it, an integer literal among them, else its own (L17); `MaxValue` and `MinValue`, constants, and another member `unknown-name` (V10); an integer widens into either and a `float` into a
`double`, as their nearest value (T23); `+`, `-`, `*`, `/`, `%` and the comparisons of a real and a number in their common type, IEEE 754's operations, which raise nothing (T18, T25); the conversions to and from them, the fraction dropped toward zero, a constant at the build and `constant-overflow` where it does not fit, a value at run time `overflow` in a test build and saturated in a release build, tested as the C# emitter tests it (T26); their print and their formats, by the runtime's functions of their bits, `D` and `X` `format-mismatch` (A8, A14, X13); and `==`, IEEE's at the top, in a list's items and in a union's case, and C#'s `Equals`, NaN equal to NaN, in a field of a `data` value (D3, M9). It reads `decimal` (T2, T30), the two words the C# emitter gives it: a literal with the suffix `m` and one without a suffix that a `decimal` reaches, its digits and its scale as written, an exponent moving its point (L11, L17), `MaxValue` and `MinValue`; an integer widens into it, and a `decimal` beside a floating-point value is `type-mismatch` (T23); `+`, `-`, `*`, `/` and `%` of two constants, computed at the build by the `decimal` of stage 1's own program, so that a constant has the digits and the scale the same operation gives when the program runs, and `constant-overflow` past the range (T6), and of other values by the runtime's functions, `overflow` and `divide-by-zero` in every build (T25); `==` and the order by its value (T18, D3); the conversions to and from it, of a floating-point constant the exact binary value rounded (T26); its text, its formats and `decimal.Parse` (A8, X13, X7); and `sum`, `min` and `max` of a query of it (Q8) and `Sort` of a list of it (X8). It reads the types `instant`, `duration` and `timestamp`, each the `i64` of its nanoseconds and a key of a map, `longtimestamp`, the `i128` of its nanoseconds, into which a `timestamp` widens and which a `timestamp` and a `longduration` give, and `longduration`, the `i128` of its nanoseconds, the type of a count with a unit past a `duration` and of a sum or a difference with one, into which a `duration` widens and whose conversion to a `duration` raises `overflow` where it does not fit, its `TotalSeconds` and its siblings rounded from its 128 bits and its text the runtime's `TextOfDuration` of its two words (T29), a count with a unit of time from `ns` to `days`, with a fraction that falls on a whole nanosecond, `inexact-literal` where it does not (L14), a count of `kb`, `mb` or `gb`, the integer literal of its bytes in units of 1024, with a fraction where it falls on a whole byte (L14), `instant.Now`, `t.Elapsed`, which raises `overflow` in every build, another member of either `unknown-name` (S25, T31, V10), `timestamp.Now`, the wall clock (S15), `+` and `-` of two durations, a duration, the difference of two instants or of two timestamps, a duration, and an instant and a duration, an instant, and a timestamp and a duration, a timestamp, and `-` on a duration, each raising `overflow` in every build where it leaves the range of 64 bits, two constant durations folded at the build, and `type-mismatch` for another operator or operand (T18, T31, T36), the comparison of two durations, of two instants or of two timestamps (T36), and the text of a duration and of an instant, its time since the clock's zero, by the runtime's `TextOfDuration`, and of a timestamp by its `TextOfTimestamp` (A12, A16, S25); `duration.FromSeconds(n)` and its siblings and `timestamp.FromUnixSeconds(n)` and `FromUnixMilliseconds(n)`, the count's own type picking the `long` form or the `double` form, whose nanoseconds are rounded once, ties to even, either raising `overflow` in every build where the time leaves 64 bits, `type-mismatch` for a count that is no number, `argument-mismatch` for none or more than one count (D11) and `constant-overflow` for a constant whose time does not fit, a `long` one scaled in integers of any size and a `ulong` one by the `double` it rounds to (T38); `timestamp.Parse(s)` and `longtimestamp.Parse(s)`, the 128 bits of the instant's nanoseconds by the library's `ParseTimestamp`, of which a `timestamp` holds the low half (T46); a duration's `TotalSeconds` and its siblings, a `double`, and a `duration`'s `WholeNanoseconds`, a `long` (T39), any other member of a duration or a timestamp and of the names `duration` and `timestamp` `unknown-name` (V10), and an assignment of a member of a time value `assign-immutable` (V10, M4); the bits of a `double`, a `float` and a `decimal`, `d.Bits`, and the number of its bits, `double.FromBits(n)`, those of a `decimal` in the four parts of `DecimalBits` (T41), the upper half of the product of two `ulong`s or two `long`s, `ulong.MultiplyHigh(a, b)`, a secret where one of them is one (T42), the functions of mathematics on a number type, each argument a value of that type, but a count of bits, a number of digits and a whole number's exponent, each an `int`, and a way of rounding, a secret among them `type-mismatch`, of `Round` the form that the arguments pick, and `double.Pi`, `double.E` and `double.Tau` (T43 to T45), and the whole number whose bytes stand in a list, `long.FromLittleEndian(row, at)` and `FromBigEndian`, on each integer type wider than a byte (X17); a conversion to a time type of a value of that type and between `duration` and `longduration`, any other value, a number among them, `type-mismatch` (T13, T29, T36); `reserved-word` for a core word where the name of a variable, a parameter, a field, a function, a C function, a type or a value of an enum stands (L12, L18), and where a value stands `syntax` for a word that starts a form or names a type, `reserved-word` for `retry` and `every` and `unknown-name` for any other, as after a `.` (V10); `unknown-name` for a name that names nothing, as a value, a call, with type arguments too, the start of an assigned path and a type, alone beside the variable that takes its value, which has no type then (V5), and for one whose functions are called on it, `Directory`, `Environment`, `Stdin`, `Log`, `Hint` and the hashers among them, there, and for `File`, `TcpListener` and `TcpStream` as a value and a call (V10), `syntax` for `List`, `Map`, `Bytes`, `Entry`, `print` and `eprint` as a value and `cannot-infer` for `List()` and `Map()` without type arguments (E4, F11, T17), while a word that means something in one form alone, `mock`, `within` and `union` among them, is a name everywhere else; the name of a variable that starts with a capital and that of a type but an enum that starts with a small letter (L9), `redeclared` for a variable named as a function, a type or a name every file sees and, at the outermost level, as a type parameter of a function (V9, A17, F16, S13); `syntax` for a file that ends inside parentheses, brackets or braces, a string that does not end on its line, a sign no rule gives a meaning, an operand that is missing, a declaration with its type and no value, a `=` after a statement on its line, a value on its own in an arm of `else` that gives none, a `spawn` with no call after it among them (F5, O5), an operator among the members of a class, a call that gives nothing where a value stands, with an `else` or without, the body after `=>` of a function or a lambda whose result is a value among them (O10), and an `attempt` whose block gives nothing there, at its `else` (U46) (L6, L13, E4); `type-mismatch` for a call that gives nothing as an operand, a converted value, an index, an end of a range, the key of `map[key]` and a field of `with` (T18, T10, M9, C8, D5), and for the value of a call as the body after `=>` that fits no case of a function's result whose first case is `void` (F2); a line that starts with `.` or `?.` as the end of the statement before it (L4); `type-mismatch` for two names in a loop over a list and for an order of two `bool`s (C6, T18); a condition of literals and the operators on them, integers, strings, characters, times, `true` and `false`, as the constant it folds to where the reach of an end depends on it (F3, T6); an enum's number written with integer literals and the operators that give an integer, `enum-number` for a call of a function of the file that takes no argument, has no overload and gives a value (D18, D20); `unknown-name` for a member that no number, `bool`, `char`, time, string, list or map, no value of an enum, of a type the file declares or of one of the library has, read or called, for one that starts with a small letter of a pointer or a function value, and for a function that `string`, a number's type, `bool`, `duration`, an enum, a `data` type or a class does not have (V10), and `type-mismatch` for a member of a union's value outside a `match` (D9); `argument-mismatch` for `print` and `eprint` with other than one argument (A1); and functions of one name told apart by their parameters, two of the same types `duplicate-function` at the second one's line, a call picking the one its arguments fit, each of its own type, the one alone or the one alone that fits exactly, `ambiguous-call` where more fit and `argument-mismatch` where none does, unless an argument has an error of its own, which it says alone (F12 to F14, E1). An argument that is a lambda fits a function of as many parameters under whose type its body builds, and what the body gives picks among those, a value before none (`compiler/kz/overload-lambdas.kz`); a call with cases beside its success is weighed whole by a parameter that keeps them and by its success by any other, the function that keeps them picked where both fit exactly (O4); and a list literal fits a list type that takes each of its items, and fits it exactly where the item type is the items' own (M11), an item call whose other cases can leave the code around it among them (O3, O9). A parameter of a function, of a method and of a constructor and a field of a primary constructor may have a default value, a literal, literals it folds, `null`, a value of an enum, a `data` value of such arguments or one without fields (F12), which a call that leaves the argument out reads anew, outside the class it stands in, after its arguments; an argument may name its parameter, the arguments then run in the order written; and a constructor whose every parameter has a default is the one without arguments (D11, K14). Its errors are `argument-mismatch`, before an argument's own, `default-not-constant` and the default's own (F12, T1). It reads `File.ReadAll(path)`, the file's bytes, `File.Size(path)`, their count as a `long`, and `File.WriteAll(path, bytes)`, `void`, with `WriteZero` and the number 0 where fewer bytes than the count were written (S4), or the case `IoError` of its kind, the system's number and the path, a path with a NUL byte `InvalidInput` with the number 0; `File.Delete`, `File.Rename`, `File.Exists` and `File.Modified`, `Directory.Create`,
`Directory.CreateNew`, `Directory.List` and `Directory.Delete`, by the runtime's functions (S7, S8, S15), `File.Kind`, `File.LinkTarget`, `CreateSymbolicLink` of `File` and of `Directory`, and `GetUnixFileMode` and `SetUnixFileMode` of `File`, so too, with the enum `FileKind` and the flags type `UnixFileMode` (S38, S39), `Directory.Watch`, by the function of that name of the library's class `DirectoryWatcher`, with `WaitForChange` and `Close` of a watcher and the `data` type `DirectoryChange` (S40), and `File.ReadAllLines`, by the standard library's, with the case `InvalidUtf8` beside `IoError` (S29); `File.Embed`, `File.EmbedText` and `Directory.Embed`, whose files `embeds.kz` reads where the parser meets the call, the text as the literal it stands for and the bytes as a block of the module (S43), `not-embedded` where a path leads to none in the file's folder or in one that `project.kz` names; any other name of `File` or `Directory` `unknown-name` (V10), a path that is a `string?` `nullable-unchecked` (N2), and one that is a call with no value or a value of another union `not supported`; and the text of an `IoError`, the words of its kind in lower case, a colon and its path, or the words alone where the path is empty, and `Other`'s with the system's number after them (S1, S6); a file and a socket as values, `File`, `TcpListener` and `TcpStream` (S2 to S5, S9, S24, S27): `File.Open`, `File.Create`, and `File.OpenOrCreate` and `File.CreateNew`, whose files read and write, so that a `Write` first moves the position back over what the file's buffer holds (S30), `FlushToDisk`, `Lock`, `TryLock` and `SetLength` of a `File` and `Directory.FlushToDisk` (S31 to S33), `TcpListener.Bind`, and `TcpStream.Connect` with and without its time; `Read`, `Fill`, `Consume`, `Seek`, `Write` and `Close` of a `File`, `Port`, `Accept`, `SetAcceptTimeout` and `Close` of a `TcpListener`, and `Read`, `Fill`, `Consume`, `Seek`, `Write`, `ShutdownWrite`, `SetReadTimeout`, `SetWriteTimeout`, `Split` and `Close` of a `TcpStream`, with those of the two halves that `Split` gives (S9), each but `Split` a call in flight that a `Close` waits for or wakes, by the functions of the runtime the C# emitter calls; a copy of one is the same open file, closed when the last goes, and one has no text (`no-text`) and no `==`, order or hash (`type-mismatch`); the lines of a file, `for line in f.Lines()`, with an `else` after the loop whose arms take the cases `IoError` and `InvalidUtf8` of a read that fails, or the function giving them (S16), and standard input, `Stdin.Lines()` in such a loop, `Stdin.ReadLine()`, `Stdin.Read(mut into, max)` and `Stdin.ReadAll()`, a descriptor that is not open being its end (S22), `Stdin.ReadKey()` with `KeyPress` and `KeyKind` (S41), `IsTerminal` of `Stdin`, `Stdout` and `Stderr`, read without `()`, and `Stdout.ClearScreen()` (S42); `Parse` of an integer type, `double` and `float`, the number the string holds or the case `ParseError`, whose text is the words of its kind (X7); `Environment.Args()`, a new list of the program's arguments with its name first, one that is not UTF-8 raising `invalid-argument` at the call (S13), `Environment.Variable(name)`, the value or the case `EnvError`, whose text is the words of its kind, a colon and the name (S14), `Environment.Exit(code)`, after which no path goes on (S23), `Environment.Sleep(time)` (S28), `Environment.NextSignal()` (S37), `Environment.ProcessPath()`, the path of the program's file or the case `IoError` (S44), `Environment.ProcessorCount`, read without `()` (S34), and `Environment.CurrentDirectory`, read so too, the path or the case `IoError` (S36), any other name of `Environment` `unknown-name` (V10); `Path.GetDirectoryName`, `Path.GetFileName`, `Path.GetExtension` and `Path.Combine`, each the path itself or a string of its own (S35), any other name of `Path` `unknown-name`; the functions of `Sha256`, `Md5`, `Crc32`, `Hmac`, `Hex` and `FixedTime` on bytes (H1, H2, H4), any other name of theirs `unknown-name`; a hasher of `Sha256`, `Md5`, `Crc32` or `Hmac`, a value a variable, a field, a parameter and an item hold, laid out as a `Bytes`, with `Update` and `Finish` through a `mut` place, which copy its block first where another value holds it, its text the name of its type and `==` `type-mismatch` (H3, H6, M3, M5); and `Hex.Decode` of a string, the bytes or the case `HexError`, whose text is the words of its kind and the position (H7); `Secret<T>`, `Secret(x)`, `Declassify()`, `Secret.Select`, the operators a secret takes, a list of secret items and the `Count` of a secret list, a secret vector in a variable, a parameter and a result, the instructions and lane operations that take one, a pointer to secrets, a conversion of a secret and the rotation of one, with `secret-timing`, `secret-logged` and `type-mismatch` for what H8 refuses, `SecureRandom.Key(count)` (H11), and a secret where a hash, `Hmac`, `FixedTime.Equal`, `Hex.Decode` or the key of `AesGcm` and `XAesGcm` takes one (H8 to H10); the order of two `Uuid` values, by an operator and by a sort, of their 16 bytes (H12); `SameBuild.Write(value)` and `SameBuild.Read<T>(bytes)` of the types H14 names, with `no-bytes` for those it refuses and `not supported` for those section 14 of the record leaves open, in generic code at the call that made the copy (H13, H14, `compiler/kz/layouts.kz`); `Binary.Write(value)` and `Binary.Read<T>(bytes)`, which are code of `std/` that reads its type, compiled with a program that names one of its three types and left out of the runtime (H15, `LibraryText` and `WithoutForm` in `compiler/kz/every.kz`); `Regex.New` of a pattern, with `backtracking` or without (G2), a `Regex` for a literal without a hole whose flag is absent or a literal too, which stage 1 checks by the library's own `Regex.New`, so that a pattern it refuses is `regex-invalid` with the words the `RegexError` prints, and else `Regex | RegexError` (G3), and what the library declares of `Regex`, `Match` and `RegexError` (G1, G4, G5), another function of `Regex` `unknown-name` (V10); the mark `allow` with the ids of lints before a statement of its line or before a block, whose statements run in a scope of their own, an id that names no lint `unknown-lint` (E5, E7), and an id that silences nothing `allow-unneeded` (E6); the lints `md5-insecure` (H5), `cache-copies` (J16), `move-copies` (J14, U47), `vouch-unneeded` (U59), `unused-index` (Q16), `unused-variable` (V5) and `unused-value` (E9), which stands at fewer calls than the C# compiler's: at none that changes an instance of its own making outside of its constructor, opens a file or runs a function value that no lambda is written for, and once for two calls of one name on one line, where a mark at a call it does not stand at is no `allow-unneeded`; `Hint.BlackBox(value)`, the value itself, its type the argument's own, `[]` and a lambda `cannot-infer` and `null` `type-mismatch`, written as the C# compiler writes it, any other name of `Hint` `unknown-name` (F18); a log call, `Log.Information("Paid {order.Id}")` and the other five levels' (P1 to P7): one argument, a string literal, `log-template` for another (P2), its holes read as a string's and run only where the call's site is on, which the runtime says once for each site (P3), the line's fields named after the holes (P2) and its category the type whose method holds the call, or the file (P6), another name of `Log` `unknown-name` (V10), where a field or a property named `Log` that the code reaches stands before it (K7); `string.FromUtf8`, the string or the case `InvalidUtf8` with the count of the bytes before the first sequence that is not UTF-8 (T15); `string.Join` of a string or a `char` and a list, the texts of its items joined (X6, A4); a `TextBuilder` (X15), made of nothing, of a text or of a capacity, a value a variable, a field, a parameter, an item, an entry and a case hold, laid out as a `Bytes`: `Append`, `AppendLine`, `AppendJoin`, `Insert`, `Remove`, `Replace`, `Clear` and `EnsureCapacity` through a `mut` place, `ToString`, whole or a part, `Bytes` and `Capacity`, read and assigned, its text where a value's text stands, and `==`; a member called on a call with a `void` success `unknown-name` (V10), and a write of an item into the `Bytes` of a string or of a builder `assign-immutable` and a change of them `mut-required` (M4, M5); and a string's `Split` of a string or a `char` and `Replace` of two strings, of a `char` and a string or of two `char`s (X5), each with `argument-mismatch` for another count of arguments, as the C# checker reads them; and a `Command`, `Command.New(program)`, a value a variable, a field, a parameter and an item hold (S17): its members `Arg`, `Args`, `Dir`, `Env`, `EnvRemove`, `EnvClear`, `Stdin`, `Stdout`, `Stderr`, `Input` of bytes or of a string and `Timeout`, each a command with one more part, appended to the block in place where no other value holds it, else to a copy (S19, S20, M3); `Output()` and `Status()`, the unions of the success, `IoError` and `ExitError` the runtime gives (S18, S21); the text of an `ExitError`; and `Spawn()`, a `ChildProcess` or the `IoError` of the start, a value its holders share, with its `Id`, its `Stdin`, `Stdout` and `Stderr`, each a `File` or `null`, and `Wait()`, `WaitWithOutput()` and `Kill()` (S19). A command has no text (`no-text`), takes no `==` and no `<` (`type-mismatch`), and an argument that changes the variable whose command the call holds is `changed-while-held` (M7); `InvalidUtf8`, `IoKind`, `IoError`, `ExitStatus`, `Stdio`, `ProcessOutput` and `ExitError` are declared as the C# checker declares the types every file sees, after the file's own. It reads an `actor` with its constructor's parameters, its fields and its `pub` and private methods (U1, U3, U8), `spawn` of one (U2), a call through a reference, which waits for its result (U4), `send` before one (U6, U14), each after `?.` and in a chain too (N5), and in the actor's own code `this`, its reference, a call of a method named alone or after `this.`, which runs in place, and `send` before either (U10, U11); a reference as a value of every place a value stands, with `==`, a hash and the text `Counter#1` (U2); the copies an argument, a result and a `spawn` make of what crosses between two actors (U9, U12), an instance of a class among them, with no word where no field it reaches is `mut` and with `copy` before the argument where one is, each instance copied once for all the arguments of a message and a `weak` reference pointed at the copy of its target, else at `null` (R3), and a function value among them, where the sending code shows its lambda, the argument itself or an immutable local variable declared with it, with a copy of what the lambda takes, and a file, a listener, a stream and each half of one, with `move` alone; `copy` before an
argument of a call that is no message, whose callee gets the copy (U12); `move` before an argument of a message, whose value is copied across and let go of on the sender's side, and of a call of a parameter written `move`, whose function lets go of it, with `move-at-call` where a parameter written `move` gets an argument with neither `move` nor `copy` before it, and where, in a call that is no message, `move` stands before the argument of another parameter, `move-reachable` where the function's caller, `this` or a `static` field holds the value, and `used-after-move` at a use of the variable it names, or of one whose region its value reaches, on any path after it, a bare `throw` of the name its arm took among them (U12, O7), where `move` of the variable of a loop takes the loop's list, whose other holders keep their items (M3), and a lambda joins the regions of what it takes; and the restart of an actor that crashed, from a copy of its first arguments (U22). It reads the policy of a crash after the arguments of a `spawn` and, as the type's default, after an actor's name (U27): `on crash` with `restart`, its pause after `after` and its limit `max N in T`, with `escalate` or with `stop` (U25, U26). It reads the block `on crash (c) { ... }` in either place, whose paths end with `restart`, `stop`, `escalate` or a `throw` (U28, U29, U32), at a `spawn` with the variables around it taken by value (U31): `c` is the `Crashed` of the standard library, its `Reason` the types that the child's code throws, what a child of its own passes on among them, and `RuntimeError` (U30), found as the C# checker finds it, by reading the program again until the `Reason`s of its blocks are the ones it was read with. It reads `attempt { ... }`, a value and a statement, whose code runs in a child of its own on the message that starts it (U46, U48): its value is the block's or the `Crashed` of its fall, which a postfix `else` takes or the function passes on, with a `Reason` found as that of a block of `on crash`; the block takes the variables and the actor's or the class's fields it names by value at its start, where assigning one is `capture-assign`, an instance with a `mut` field without `copy` or `move` `capture-needs-word` and a pointer `pointer-crosses` (U47); a variable it takes with `move`, which a block of an `attempt` inside it takes from it, ends where the block starts, so that a read of it in an arm or after the `attempt` is `used-after-move`, and that of a value the function's caller holds is `move-reachable` (U47); and the child takes the chain and the deadline of the code around it, whose fall while it waits drops it (U49, U50). It reads `retry`, the keyword of `std/`, as a statement and as a value, from the template that `std/std.kz` declares (J14): the names of the template are none of the program's, a count that is not positive is `retry-count` when the program runs, each run takes a copy of what the body writes `move` before, so that the variable stays (U47), and a use its pattern does not match, a jump out of a block and a body without a value get the errors of a file's own keyword and of `attempt`. It reads `every`, the other keyword of `std/`, as a statement of the top-level code, of a block there and of the block of an `attempt` there, with or without `per node`, from its template and with the actor `EveryJob` that the template spawns, both as `std/std.kz` declares them (J15): an interval of zero or less is `every-interval` at the use when the program runs, the job is the root's, so that it outlives the child of an `attempt` that started it, and what its block takes crosses as what a lambda takes does (U12), with `send-needs-word`, `pointer-crosses` and `capture-assign` at the use or in the block. It reads `parallel { ... }` in every body but a constructor and generic code (Z1 to Z8, Z15): each statement runs as the one message of a child, in a heap of its own that the code around the block takes over at the end, so that what the statements declare stands after the block (Z2); a value, an instance after `copy` and one after `move`, which is copied too and whose variable is empty after it, cross into that heap (Z5), an error case of the function around the block leaves it from the first statement that gave one (Z6), a crash is raised by the first that crashed (Z7), and the deadline of a `within` around the block stops a statement at a turn of its loops, the test of which stands in a second copy of the statement's code (Z15). A check of a value in one statement says nothing in another (N3, Z1). It reads the parallel view `xs.Parallel()` of a list before `ForEach`, its one member, as the source of a query and as the collection of a `for` loop (`compiler/kz/parallel-views.kz`), a call of another name on it `unknown-name` (Z9, V10): the list is read first, then the function `ForEach` takes, and then its body runs on each item in the list's order, on the caller's thread (Z10, Z11), and a body and a clause take a mutable instance, an item, a row or one from around them, only after `copy` (Z12). It reads the query with each of its clauses and ending words (Q1 to Q9): the parser reads the clauses (`compiler/kz/query-parser.kz`) and writes the loops a program could write by hand (`compiler/kz/query-writer.kz`), and the emitter gives a variable in front of the loops the type of the first value that feeds it and moves a row read for the last time (`compiler/kz/query-forms.kz`), except a row's name that nothing read before it is declared again (V5, V9), an `aggregate` whose function is read through `?.`, and over a parallel view a clause in generic code that takes a name (T33, Z12). It reads a query over tables of a store (Q10 to Q16) by the plan the C# compiler makes: the parser keeps its clauses beside the tree (`compiler/kz/query-tables.kz`), a first reading over every row gives its errors and the types of the values that its conditions compare, the plan picks the key or an index for each table from them (`compiler/kz/query-plan.kz`), and the clauses written over that plan (`compiler/kz/query-ways.kz`, `compiler/kz/renames.kz`) go through the writer of every other query, as a function that runs on the state of the block around the query or in an actor of the store. A query with `delete` or `update` gives the keys and the new rows there, which one call of the package changes together (Q15). A `for` loop over a query over a table is written twice, one for a block of the store and one over the list of rows that an actor gave, and says an error of its body once (`compiler/kz/query-loops.kz`); what no index answers is said with the condition as the program writes it (`compiler/kz/query-table-errors.kz`), and an index that no query goes by is the lint `unused-index`. It says `not supported` to what the C# compiler says it to in a query over a table, and besides to one whose value can hold a function. It reads the declaration of a `cache` and its uses by `cached`, `Remove` and `Clear` (J16, `compiler/kz/caches.kz`), whose entries stand in the runtime's table: each cache is opened at the program's start in the order of the file, a use gets a copy of the entry's value and runs its body where there is none, and a case the body passes on fails the fill; a check of a value in the body says nothing after the use, which may run no body (N3). It reads the clause `stack` after an actor's name, the size of its stack as a literal of bytes (U1, L14), and the clause `per node`, whose one actor in the process a message to the type's name finds, or starts before the message's arguments are read, on the stack of the code that sends it (U51, U52), with the policy after its name (U54): a parameter of its constructor and its name where a value stands are `syntax`, and `spawn` of it is `type-mismatch` (U51). It reads the interfaces an actor names after its name (U1, `compiler/kz/actor-interfaces.kz`): a reference stands where a value of one does, a call through it is a message that waits, with the bound the method declares, after `vouch` too, and an arm of the actor takes the reference out again (C4); another type after the name and arguments after an interface are `syntax`, a method whose parameters or result do not cross with no word but a parameter's `move` is `send-needs-word`, `pointer-crosses` or `mut-in-message` at the line that names the interface, `send` and `within` at such a call are `syntax`, a reference beside a value of the interface under `==` and one given to a type parameter with the interface as a limit are `type-mismatch`, and a call through an interface is a wait on every actor that names it (U56). It says `not supported` to an interface named twice, to a type of the library, a built-in or a generic one after an actor's name, to a union with an actor's reference among its cases, `A?` among them, where one with the interface stands, to a reference beside a value of the interface where no type stands, a side of `c ? a : b` without one among them, and to a thrown value of an interface that an actor names and that declares no `Text()`. It finds the loops of the calls that wait, through functions, lambdas, constructors, methods picked by a table and interfaces, and gives `call-loop` at the first call of one with the calls and their lines (U56), where a parameter or a field that holds a callback alone is none (U57), and reads `vouch` before a call that waits, which takes that call out of them (U58); the word is `syntax` before a call that is no message, after `send` and before a call through the name of a `per node` actor. It reads the deadlines of the calls that wait: the block `within d { ... }`, whose deadline every way out of it puts back (U38), the clause `within d` after a call through a reference, before a postfix `else` (U39, U41), and the clause of a `pub` method's declaration, a number literal, for the calls that have none (U39, U41); a bound is a positive `duration`, and one of zero or less is `bound-not-positive` where it is a constant and `invalid-input` when the program runs where it is computed (U40), and a trace names the line of the statement or the call the bound belongs to. `spawn-required`, `not-visible`, `actor-field-public`, `send-result`, `mut-in-message`, `send-needs-word`, `pointer-crosses`, `static-state` and the `syntax` of a form no rule gives a meaning stand where the C# checker gives them. A program with a `spawn` reads `KURZ_LOG` and `KURZ_THREADS` at its start (U24, U35), and one with a log call or an `attempt` and no `spawn` the first alone (P4, P5), which stage 1 tells from the words of its files; where a file declares a `per node` actor and none spawns, a function of the module written last reads them, since a message to the actor counts as a `spawn` (U52). It reads the line `; types:` of the runtime's IR wherever it stands and gives each type it names that
number as its tag, and every other type the first number from the count of those it numbered on that neither the line nor an earlier type holds; it refuses a text without that line, and one that names a type without its number, with a message that names the line. A call takes the function that a lambda, a call, an item, a field or a property gives, the value read before the arguments (F11, K7), and a generic function stands beside others of its name: one without type parameters that fits as well wins, and of generic ones the one the arguments, and the type arguments the call writes, fit best runs (F12, F13, T27). A change that an arm of a postfix `else` or the body of a `loop` makes inside an expression is read against what the expression holds there (M7, C11). A call in a loop over `T.Fields` that gives its function or its method, itself or through others, a type made of its own type parameter is `growing-type-argument` at its line, whether or not code calls the function (T34, `growing.kz`), and a member of a type parameter that no limit declares `unknown-name` (V10). An entry of a keyword's list holds the fields of a `data` type's body, each folded from the fields before it, and a constant in the room of a nullable type or of a union, and is a value of a derived or of a generic `data` type too (J12). `every` in a keyword's template starts its job where a use stands in the top-level code (J15), and a slot's block in it that is not `detached` is `keyword-jump` at the slot's line. A conversion of an operation on real constants is folded, each result of a `float` rounded to one (T23), and an `asm` writes an output into a field of a `data` value that a variable holds (R11). To every other construct and every other error, of an actor the clauses `yield`, `inbox` and `per` but one `per node` after it, `equal by` and a block of `on crash` after `per node`, a block whose child runs code that this compiler does not follow, a function that C calls, a method of a class with type parameters that no call makes an instance of, or a helper of the module for a type that only generic code names, such as the one that adds to a `List<T>`, where a helper of its word for a type of the program runs code of the program, each only where the program throws a type that the code it follows does not, or whose child throws one the crossing copy does not bring into the supervisor's heap (U30), one whose `Reason` is not settled after four readings, one whose end this compiler does not know to be reached or not (F3), errors in several blocks or in one and outside it, a count after `max` of another type than `int`, `vouch` before a call in a chain of `?.`, before one on a value whose type is not known before it is read, and at the start of a statement before a function's name with empty parentheses, a `match` as the value of an arm of a postfix `else`, `move` of the variable of a loop over anything but a list, the characters of a string among it, of a `weak` variable, of a variable the call takes after `mut` or whose field the statement assigns, of a value from an `attempt`, a keyword or a method of the class it stands in, or where a variable in sight holds such a value or was joined with one, where its type needs a word to cross, a parameter written `move` of a constructor, a message with a call or a read of a property after a `copy` where an argument without the word can reach an instance of a class with an identity (K4) that the copied one reaches too, whose copies share it, a second word `copy` before an instance in a use of a keyword, `copy` before an argument whose type this compiler does not read by its place, `copy` of a pointer or a view, of an instance of a class another derives from or of one of the standard library, of a map whose keys reach an instance, and of a value that holds a file, a socket, a command, or a value of an interface's or a function's type, a function value given to a message or a `spawn` that a lambda or a block takes from the code around it, a lambda there that takes the actor's own state or a value this compiler does not copy, and one in generic code that takes a variable with a type parameter in its type, a clause `within` after a call on a value whose type is not known before it is read, a type parameter, an `attempt` whose child throws a value with a type parameter in its type (U30, T19), or other types in another pass of a loop over the fields of a type (T33), one in code a test of a class of instructions guards, one whose block names `this`, a method or a property of a class or an actor around it, one that moves a field of the instance around it, the variable of a loop, a `weak` variable, state outside a function or a name that a use declares, takes a function value or a value that no copy crosses with, or gives a value of a union or a `Crashed` that the union of the `attempt` would list once, a `retry` whose body can reach a message to an actor or a call of a function value whose code this compiler does not find, itself or through what it calls, one in a hole of a string, or in a program compiled without the source of `std/`, one whose body moves a `weak` variable, state outside a function or a name that a use declares, one after a word other than `return`, the collection of a loop and the value of a `match` among them, a `parallel` block with an error in a statement whose text names what another statement declares or that stands on the line of such a name, one in code a test of a class of instructions guards or in the template of a keyword with a type slot, a statement of one that a `return`, `break` or `continue` leaves, that names `this` or a member of the class or the actor around it, state outside a function, a pointer or a view, or that moves the variable of a loop, a parallel view that stands before no call of a member and is neither the source of a query nor a loop's collection (Z10), a body of `ForEach` that is no lambda written at the call, one, or a clause of a query over a view, that names `this`, a member of the type around it or state outside a function, that reaches a pointer, a view or another value that a message does not copy, or that takes its item or a variable in generic code (Z12), a cache whose values are a union without a name or reach a value that the C# compiler's copy crosses with and this one's does not (J16), a `match`, a loop or a use of a keyword as the last statement of the body of `cached`, and a cache's name as a value in a file that this compiler finds no single error in, an `every` in a function, a method or a lambda, the body of a `retry` and of another `every` among them, one in a hole of a string or in a program compiled without the source of `std/`, one with `after`, `overlap`, `catchup` or `on` in its head, one in a program with a type of its own named `EveryJob`, and the word `every` as a name, a method or a property of one named without a call, a call of its `static` method through a reference, `send` before a call of a `static` method, a `data` type that names an actor after `:`, one of the values `copy` is not read for that crosses with no word, a base of a `data` type that is generic, a class or a type of the standard library, arguments after a base, an attribute before a field that has values or whose type has a field (D25), a `mock` of an instance of a generic class beside one of a type it names or of a type that stands in for both, one whose stand-in names the instance it stands in for, and one of a name that a member of the program has too (Y9), a field in the body of a `data` type without parentheses, and the text of a value whose type a type derives from that holds a file, a socket, a command, a child process or a value with a `Text()`, or declares a `Text()` without `pub` (D6, D16, A9), among them, a default value that this compiler folds to no constant and whose form does not say that it is none, one of a `mut` parameter, one that names a type in a folder a program uses, one on a field that the short form passes to the base (K16), arguments by name of a member of the standard library in another order than its parameters where one runs code or can fail and another does too or reads a variable the code can change, one named `oldValue`, `newValue`, `oldChar` or `newChar`, or one of a list's `IndexOf`, whose type is not known before it is read, of generics a union and an interface with type parameters, of a generic class or actor a base class and a type parameter after its name, an arm of an interface on a value of another where a generic class implements both, an instance of one that holds a function, first named after code that gives a lambda to a value of its interface, a constructor in its body, a `static` method, `override` before a property, a type parameter that holds a constant, one read as a type (T33), members that name it with ever larger type arguments (T34) and the clause `per node` of the actor, a type as the default of a type parameter, a type parameter that holds a constant and whose name starts with a small letter, and one of a `data` type (T35), a default of one that this compiler folds to no constant, a constant type argument that is a floating-point literal (T35), a constant type parameter before a `.`, a floating-point value in a `const assert` or in the condition of a case, a `decimal` or a time in a `const assert`, what T37 leaves out in a function that either one calls (`evaluate.kz`), a condition on a case of a method of an interface, of a `virtual` or an `override` one, of a generic class's and of a message of an actor (O12), a function named `assert`, or of a type named `const` (T37, L18), a generic type, `Crosses` beside a type of the file of that name, and a class after another limit as a limit (T19), a value of a type parameter where its limit is required and a type meets that limit by its text alone (A10), a call of `Text` on an actor's reference that is no parameter in a function whose type parameter stands for the actor (T19), a field or a property of a class limit, in generic code with a limit, or that calls code with one, a call in a loop over the fields of a type that more than one generic function of its name may take by the text, one of a name with more than one function that may hand its type parameter to a function that reads its type, `weak` before a type parameter, `f.Get(value)` before `??` or a postfix `else`, as a statement or of a value whose type is not found before it is read, an arm of a `match` on `T.Kind` that is no name after `TypeKind.`, an `else` there with a name or before another arm, one before another arm in a `match` on a question to a field, an arm there that is none of `true`, `false` and `else`, the count of an interface's fields and a count whose condition is not known while the program compiles (T33), a block as the body of the lambda
`T.Make` takes and `T.Make` where the copy binds an interface, a loop over `T.Fields` that a `break` or a `continue` names, one whose body may not reach its end or ends the function and shows or moves a variable around it, one over the fields of an interface, a type parameter alone in a hole, or with a member that no limit declares there (V10, T33), in a function that reads its type, or passes its type parameter to one that does, and has a limit or calls a function that has one, an error of its text that is neither an unmet limit nor a member no limit declares, and `T.Fields` and `T.Make` of the type parameter with the limit and `T.From` of one with a limit other than `Key` and `Crosses` (T19, T33), `null` for a slot of a type that another value of a keyword's use gives (J5), a type parameter that starts with a small letter or has the name of a type of the file, a generic function or `data` type in a folder a program uses, two calls in generic code on one line that look alike and pick two functions of a name, generic functions of one name that hold a type and a constant, or constants of two types, at one place, which the C# compiler does not read either (T35, F12), a generic type beside another declaration of its name, a list literal with an item, or another argument, whose type hangs on a call with cases that nothing handles and that has no error of its own, where a call takes a type argument from it, a generic `data` type with a field in its body, with a `Text()` that reads its type or may pass it to a function that does (T33), with a method whose signature it does not read for the type arguments of a value, one with a body and a base (D6, D16) and one as the base of another type (D6, T19), neither of which the C# compiler reads, one that holds itself with type arguments that grow (issue K1088), named or not, what an instance of one with a base, which no code makes that surely runs, brings to a value of the base (A7, D3), of a method with type parameters of its own one marked `virtual` or `override`, one of an interface, a type parameter that holds a constant, one of a generic class that reads its type, one named `Equals` or `GetHashCode` of a `data` type, which the C# compiler does not read either, a method that is `mut` beside one of its name that is not, and a call in generic code of a name whose methods differ in the types they take alone (section 4, T19, T33, F13), a `weak` reference, a raw pointer, an atomic and a vector as a type argument, `null`, or an operator on literals that are no numbers, as an argument a type argument is read from, of functions as values a `mut` parameter of a lambda (M7), a `move` parameter of a lambda that a member of the library calls (U12), a lambda in the value of a field of a `data` type that takes the value itself, one in a `raw` block, one whose result its body alone gives and is `null`, a change of a variable elsewhere in an expression with a lambda that reads it, one as an argument of a generic call that writes no type arguments, a lambda of generic code that takes variables in a program with a class whose field holds a function, and where a ring could close if each lambda took a value of every type of the program, where a generic class, a generic function that reads its type or a generic method no code calls holds such a lambda or can call the function of one, or where a generic function no code calls holds a type that only its copies settle or gives another a type that would close a ring through the lambda, or where another such lambda on its line has no type parameter where it has one, in its type or in a variable's (R9), a function type with a `void` parameter, and one with a union in it, or another type in parentheses, as a case of a named union, a call with another count of arguments than the function takes, a sort in place, `Sort`, `SortUnstable` or `SortBy`, of a list that a call gives or that stands in a chain (X8), a side of a conditional that has no type, a jump by a label and the value of a `break` out of code that a test of a class of instructions guards, a `loop` whose breaks stage 1 does not know to be reached, used as a value (F3), of a `data` type's body a property, a method named `Equals` or `GetHashCode`, a `mut` method named `Text`, a method as a value, a body after a type without parentheses, a call of a `mut` method on `this` inside a larger expression or as the value an assignment gives a variable, one on `this` with an argument of a counted type that names a field of it, one in generic code in an arm of a postfix `else` inside an expression on a variable declared before the arm, one on an item of a value that is no variable, no field and no call, and on an item behind `?[`, neither of which the C# compiler reads, one on the value a property gives, of a class with a base or with classes derived from it a `prot` field, property or constructor, a `prot` method called through a value that is neither of the calling class nor of one derived from it, which the C# compiler does not read either, a field in the body and a `static` member, a field named as a method of a base, a field of the base listed again with another `mut`, `this` and a method of the instance in a constructor of a class with derived classes, a call by its name alone of a private method of a base that is a function of the file too, and a thrown instance whose type or class in the program has a `Text` that is not `string Text()` or inherits a private one, of an interface a second base, a base that is not `closed`, one of a `closed` interface, a class or an actor that names an extending interface and not the `closed` one, a method of the `closed` interface called on a value of the extending one, such a value where the `closed` one is required, an `impl` block of an interface that is not `closed`, one for a type that is no class of the file without type parameters, for a class with a base or a derived class or for one that implements the interface already, a method of a block that the interface does not declare, that has a default, a modifier other than `pub` or type parameters or reads its instance or a member of its class, one called on its class or on a value of a type parameter, a block without a method of its interface, an arm of an interface over a case whose class implements it by a block (K21; of these forms of an `impl` block the C# compiler builds one, a call on a value of a type parameter, and says `not supported` to every other as this one does), a modifier, a member that is no method, a method named `Equals` or `GetHashCode`, a call of its name, a `weak` reference to one, an interface named twice after `:` and a base class after one, `closed` before a `data` type with type parameters, `equal by` on a `data` type and on a class whose base has fields and no clause (K13), a map's key that holds, and is not itself, a class whose `equal by` names a `mut` field, a raw pointer or a view of a word, `Contains` and `IndexOf` of a list whose items are `weak` references, `weak` before a union with a class among its cases and one as a case of a union, and a change of a list or a map on a path through a field that is `weak`, none of which the C# compiler reads either, a list literal with a `null` beside a `weak` variable, `[x, null]`, where no type of the list is written, which the C# compiler builds, of a class's body a property that is `static`, of `void`, of a type that lists cases or of a `weak` one, one read after `?.`, one named `Text` of a thrown instance and a write of an item into one named alone, a constructor's `mut` parameter, its `: this(...)` that comes back to it, its use of `this` or of a method of the instance before every field is assigned, its assignment of a `mut` field that one path reaches with the field assigned and another without, and a value of a field that reads one a constructor assigns, a `static` field of a generic class or an actor whose value is no constant (K18, T19, U1) and each one of a `data` type (D16), one of a type that is or holds a handle, a secret, a builder of texts, an actor's reference, a pointer, a vector or an atomic, one of a union with no name, a member of a name that is a `static` field's or a property's and a type's, a field with no written type or of `void`, a method of a `data` type named as a name every file sees (W1), an assignment past an item of a value that is no variable and no field, which the C# compiler does not read either, a contract on a `naked` function or on a method of an interface that a type implements by a method it inherits, a `requires` of an inherited method that implements an interface's method without a clause, `this` or a method of the instance in a constructor's `requires` or a lambda there that reads a field, an `ensures` that reads a parameter written `move` and a `move` argument in a clause, none of which the C# compiler reads either, a function of the file named `result` beside an `ensures` that reads the result, to which the C# compiler gives `redeclared`, an error that a copy of generic code has and its text has not, that of a `match` of `T | string` where `T` is `string?` among them, some of which the C# compiler builds (T19, T34), a value of a `data` type or a class over a function's type that generic code wrote with a type parameter as its success, where the same type with its cases written out stands, and such a type with a `V?` there that holds the case beside it, both of which the C# compiler builds (F11, O1), a member assigned of a value that is no `data` value, no instance, no list, map or string, no time and no value of an enum, which the C# compiler refuses with `unknown-name` or `assign-immutable` (V10, M4), a union with generic parameters, a union as the type of an arm, an arm over a value's fields, a valued `match` with two or more block arms, a conversion to a `char`, which the C# compiler does not read either, a hasher that crosses into an actor, which it does not read either, type arguments after a function of a hash, of `Regex` or of `Log`, an operator on two integer literals with suffixes where a `decimal` stands, a lambda beside items of another type where no list type stands, a `TextBuilder` as a case of a named union or inside a map's key, one changed as an item of a list, its `Capacity` assigned through an instance, an argument of a `TextBuilder`'s member that may be `null` where no form of the member takes it, a list's `IndexOf` of a list of another type than its own, and of a list literal with a list literal or `null` in it that fits as the item and as a run, `IndexOf` of a list of commands, a command as a case of a named union, a member that changes a list or a map in a field of an item or of an entry, a member that changes a list or a map after `?.` or in a chain on a path through a call's value, an argument of a call after `?.` or
in a chain that changes the map the chain starts at, where the call's target is a list a field of the entry holds, `m["a"]?.Items.Contains(m.Remove("a")?.Items.Count ?? 0)`, which the C# checker reads, while it refuses any other argument or index after `?[` that changes what the chain holds, as this compiler does, by `changed-while-held` (M7), `bs[0]?.Items.Contains(bs.RemoveAt(0)?.Items.Count ?? 0)` and `m["a"]?.Has(m.Remove("a")?.Items.Count ?? 0)`, `?[` on a map and an index or a part after `?.` or `?[`, `a?.Items[0]` and `xs?[0][1]`, the last in the C# compiler's words, which the C# compiler does not read either, what the flow shows where it rests on a condition of values of an enum, of a conversion, of a constant type parameter, of two members of one name that starts with a capital, `Color.Red == Color.Blue`, or of a member `Kind` of one, which the C# checker folds or may fold, or on a way whose end this compiler does not know to be reached, an error in a loop with something known before it that a reading with less known does not find, whose head the C# checker reads again from less, `null` where no type stands, but as the whole value of a variable, or where a type holds `null` in another form, a map of a key that is or holds a vector, a map's other members, an assignment into an instance that a field of an `Entry<K, V>` holds, a constructor or a member of a `data` type marked `internal`, which the C# compiler does not read either, a pointer to a union, to a value of an enum or to a `data` value that takes no byte, `&` before a field, an item or what a pointer points to, the text of a value that holds a pointer and `==`, `Contains` and `IndexOf` on one, a pointer as a map's value or a case of a named union, state outside a function of another type than a number, a `bool`, a time, an enum, a raw pointer and a `data` type or a union of such, the address of one and a variable named as one, a comparison of two C functions and the text of one, the value of a C function that takes `...`, a type and a field whose name starts with `_`, a view of a word as a map's value, the text of a vector and an operator on one, or on a value that holds one, an `asm` output into a field of an item or of a call's value, `sym` of a thread's own state or of a function with overloads, a `const` operand that names a member, a raw template, an escaped line break in one over several lines, `"""`, a time of a count that is an operation of real constants with one of integers alone, or of a `float` and a `double`, in it, a count with a fraction of a unit of time of more than 18 digits, a second method of one name in an `impl` block, one named `Text` and one beside another that is `mut` where it is not, an argument of a call of a name with more than one function whose type hangs on a call with cases that nothing handles, a path of fields as a `mut` argument that goes through an instance or a `weak` reference or that starts at `this` of a class, one from a field of a `data` value in its method in an arm of `else`, a `mut` argument in a statement whose expression it does not walk whole, one in the value of an arm of a postfix `else` inside an expression among them, a change of a variable whose value the expression around it holds as a copy that counts what it holds, a function's or, in generic code, any, which the C# compiler reads, or gives as the value of a block arm, of a `loop` or of a keyword's use, a `weak` reference as a `mut` argument or parameter, of a keyword a type slot with a limit, in an optional part or named with no capital, a type slot's name before `.` or `(` or in a hole of a string, a value whose type stage 1 does not find before it reads it in a slot whose type names a type slot, a repeated part, an optional part inside another, more than eight optional parts that change what the template reads, a quoted literal, `into` that ends no pattern or stands in one with a type slot or a name slot its template reads, an entry whose constant takes code to write, a string made of a slot's value, a list and a `? :` in a field of the body among them, of a `data` type with a base and fields in its body, or of a keyword with a type slot, a use as an expression in a hole of the text of a `const assert` or of a log's line, or after a word of the pattern of another use, with statements whose end before its value this compiler does not decide, with a value that can hold a function, a template that ends in an expression a use of another keyword starts, a use in a detached block of a keyword whose template writes a jump or uses another one, a jump in an arm or a lambda in one and a `break` or a `continue` there with a label or a value, a template that declares a name slot at its outermost level with `into`, beside a group or beside another one written `mut` or of an optional part, a name so declared (J17) of another type than a number, a `bool`, a `char`, a string, a time or an enum, or a string that needs code at run time, a default, a `static` field's value or state that reads one made by code, a use that declares one at the outermost level of a template, a use that declares one and whose code may end before it or whose template leaves free a name that a variable of the top-level code has, or that gives one a value the C# compiler folds and this one does not, an operator on two `bool`s, two strings or two `double`s among them, a template that assigns a name slot it does not declare through a pointer or in a hole of a string, or calls a member of it after an index, after `?.` or in a hole, one that reads such a slot and names `this` in a hole or assigns a field of `this`, a use whose template calls a member of what the slot names where its type is not found before the call, or changes through the slot a value that may be `null`, a label in one with the name of a variable it declares or of a slot that is no expression slot, a `break` or a `continue` that leaves a block the template runs in a loop, a keyword's word where neither a statement nor an expression starts, or after a `<` or a `>` where its pattern is empty or a `(` follows, a slot named `print` or with a word of a statement, one with a limit, a name a template leaves free that may be a variable or a member's, and a declaration without the grant beside another or beside an error, a use of the keyword `every` of `std/` but in the places this section names, a list's other members, a change of a list or a map that no variable holds and no path of fields of `data` values from a variable or from `this` of a `data` type's method ends at, one on a path through a field of an instance among them, one on a path from a `static mut` variable, a write of an item or an entry on a path through a value that may be `null`, which the C# compiler does not read either, a `match` on a list, the target of an index, an argument after `move` or of a generic function, and an operand beside a value of another type than a number, a `bool`, a `string`, a `char` and a `duration`, that is a call with no value, an `attempt` with none as an end of a range, a real constant it does not fold converted to a `decimal`, an enum's number past a `long`, a call of a name with more than one function whose argument is a call after `within`, `vouch` or a policy of a crash whose result has more than one outcome, or is a list literal with `null` among its items where a function with type parameters of its own has the name too, `>>=` and two `>` with a space between them, a type parameter named `Secret`, `Secret(&a)`, `Secret(x)` as a parameter's default value, `null` beside a secret, `Hex.Decode` of a `Secret<string>?` and an assignment to a member of a secret (H8), an enum whose name starts with a small letter and a type of such a name between `<` and `>` in the hole of a string, in the body of a named union a constructor, a property, a method marked `static` or `mut`, one with type parameters, one named `Text`, `Equals` or `GetHashCode`, which the C# compiler reads neither, one named as a name every file sees and a second one of a name that is `pub` where the first is not, and an assignment to a member of a union's value, a conversion of a union, a `"""` block in a hole or, in an `asm`, in a keyword's template, a hole of a block with a `{` in a literal of its own, `?` in a hole and a member's call on a type's name other than the calls this section names on a number type, an `enum`, a `flags` type, `duration`, `timestamp`, `string`, `File`, `Directory`, `Stdin`, `TcpListener`, `TcpStream`, `Environment`, `Hint`, `Log`, `Regex`, `Sha256`, `Md5`, `Crc32`, `Hmac`, `Hex`, `FixedTime`, `SecureRandom`, `Uuid` and `Command`, a `with` on its own as a statement and outside parentheses, the mark `allow` before a declaration but that of `unused-index` before a type (Q16), in a keyword's template or beside other code of its line, and one of `allow-unneeded` (E5, E6), an arm with a value's pattern in the `else` of a loop or a call that fails with no case (O5, C6), a `match` in an arm of `else` after a call with a `void` success whose every arm ends the program, one of them by `Environment.Exit`, the text of a value that holds one of a type parameter whose limit gives it a text, it says `not supported`, at the line where it stops, and no error id, which could be one the C# compiler does not give there; it says `not supported` to a condition of constants it does not fold, such as one of a conversion, on which the reach of a function's end depends.

It gives each error on a line of its own, in the order of the program's lines, as the C# compiler does (E1), and reads on past an error for the ones after
it. What a statement with an error would have done is left in doubt: a variable it names counts as read (V5), one it declares stands with its written type and is told where nothing reads it (V5), and
a statement that names a variable the error left without a type, or one whose value it left in doubt, is not judged, so that one mistake is one error. A call with a case that nothing lists (O9) stands for its success: the statement is read once more with it, so that
a variable it declares has its type, but not where the statement holds another one in a block. The blocks of an
`if`, a loop or a `match` whose header holds the error are not read. The statements in the block of a lambda, of an `attempt` or of `on crash` are read on past an error as those of a function are, and after a
first `return` that fails, which would have given the result (F7), no other is held to one; the arms of an expression and the block of a `loop` with a value are read to their first error. Each name in such a statement, or in one that is not judged, that nothing declares is
an error of its own all the same (V10, `untold.kz`): an expression is read alone in the state before the statement, and where that fails, so are the ones in it. So it
can give fewer errors than the C# compiler. It is meant to give none that is not the C# compiler's; where both refuse
a program, a few are known in which the id or the line differs: `Nope<List<int, int>>()` is `syntax` here, for the second type argument of `List`, and `unknown-name` there, for `Nope`. Each
mistake in the text of the program's own files is told (`text-errors.kz`): behind the first one the files are read once more, and a statement with a mistake is taken out of
the tokens, so that the declaration it stands in is read again without it. As in the C# compiler, nothing of the meaning is told beside a mistake of the text, and where the
reading is in doubt it tells fewer. An error that a check after the code finds stands alone. Behind one in a declaration the program is read again
with a stand-in for that declaration (`broken.kz`): of two declarations of one name the first stands, the code of the second function is read under a name of its own, and a
second type is left out with its methods, as the C# compiler leaves it; where the two are of different kinds, a function and a type or a field and a `static` one, no statement
that uses the name is judged, and neither is one that uses a `static` variable that may not stand (`static-state`), which is left out; a type that is not known, in a field, a `static` one, a parameter or a result, is an `int`, and no statement
that names the field, the parameter, the function or the type that holds it is judged. The errors of a union's cases, of a type parameter's limit, of a base,
of a constructor and of an unknown type in a method of a generic `data` type stand alone. So do the second method of a name where it has type parameters or is one of an interface or of a class with a `virtual` one; the second type of a name with a `static` field or an attribute (D25), or in a program
with an `impl` or a condition behind a case (O12); and the errors of a program with more than 24 such declarations, or with more than 200 functions that name one. Under an error stands
the help line the C# compiler writes there (`help-lines.kz`), but behind a statement with an error, where the calls after the error and those of a statement with a
block are not counted: how to check a value that may be `null` (N2), the call that ended such a check (N9), the members that give a
duration's count (T39), the query that does the work of a call such as `xs.Where(...)` (V10, `query-help.kz`), and the mark, the clause or the call that a query over a table lacks (Q10
to Q15, `query-table-errors.kz`). It names each part as the source writes it, or the template of a
keyword, which it reads from the tokens of the line, since the tree keeps no parentheses and no notation of a number. A program without an error is read once; one with an error is read again
from its start, each function with an error for all of its own (`recovery.kz`). A program with a generic `data` type that has a base (D6, T19)
is read again too, where a reading met an instance that it was not given: the text of the base, its `==`, what it holds and the arms over it ask
every instance the program makes, as they ask the types without type parameters (`KinMet`, `Generate`). It is read with the instances that code
makes which surely runs, those the C# compiler asks, and then with all. An error that an instance of the second kind alone brings, which the C# compiler does not give, is `not supported`.

What a function or a lambda that has to be `pure` reaches (F19) it finds once it has read the program whole, from notes that the reading of
each function leaves (`pure-notes.kz`): where a value comes from, what a call hands over, what is changed. `pure-calls.kz` says what a built-in
call and a function of the runtime reach, in the words of `ThrowSets.Pure.cs`, and `pure-flow.kz` reads the notes again until nothing grows, as
that pass does. A program that does not write `pure` leaves no notes. The error has the line and the words of the C# compiler's, one for a line of the
code, and stands where the program has no other. A call that no line of the table names, a new member of a built-in type among them, is
`not supported` where the answer hangs on it. Of a function with type parameters it reads each copy, whose types are known, where the C# compiler
reads the text once for whatever type they can be *(assumed: the copies, issue K1276)*. So it takes a program that the C# compiler refuses for a type
that no copy has: a call by a limit (T19) is one of the method that the copy's own type has, and not of each type of the program that meets the limit,
an actor or a class that prints; and a value of a type parameter is what the copy has, and no function that it could be. Each copy keeps the promise
there, and the copies are what runs. `pure` on such a function that no call makes a copy of is `not supported`. The condition of a message (U67) is
read as a part of it, and named so in the way.

An error of the C# compiler's parser stands with no error of its checker, which does not read a file that does not parse, so stage 1
gives it at the first token no form of the grammar goes on with: `syntax` where a declaration, a statement or an expression needs
another token, `semicolon` at a `;`, `braces-required` where a block, a body or the arms of a `match` do not open on the line of their
head, and `reserved-word` at a core word, or at the word of a keyword the file declares, where a name stands (L2, L5, L12, C1, C9, E4, F2,
J9). Of the checker's it gives `syntax` to a value alone on its line that is no call, to `static` or `pub` before a variable and to type
arguments after a type or a function that takes none (F5, V2, V4, T17, T19); `syntax` to a range that stands neither in a `for` nor in an
index (C8), to a member of a body without a name after its type or, where no `mut` stands before it, without a type (K1, K7, D16), and to a
second base of a `data` type (D6); `unknown-name` to a base and to a type with a small letter that nothing declares (V10); `type-mismatch`
to a base that is no `data` type (D6), to `==`, `!=`, `Contains` and `IndexOf` on values that hold a function or a C function (D3, M9, F11),
and to an argument of another type for a C function, `FromPtr` and `Has` (R16, R17, R19, D17); `static-state` to a `static` field of a generic
type that is `mut` or whose type names a type parameter, and to one that is or holds a function (K18, U1); `static-mismatch` to a default
value of a `static` method that names a member of an instance (F12, K19); `mut-at-call` to `mut` before the argument of a conversion, of
`print` and of a function value (M7); and to the arms after a call or a loop that fails with no case `type-mismatch` where the arm names a
type and `unreachable-arm` where it is `else` or there is none (O5, S16). It says `not supported` where the C# parser goes on and
stage 1 does not: at a `..` after a call that starts a statement, a call of a core type alone as a statement, `int(3)` and `List<int>()`, a modifier before a function of the file, a type
declared in the body of another, a clause of an actor it does not read, and after `extern "C"` what is no function.

Its programs run on the runtime the C# compiler emits. The functions of the runtime it calls it finds in that IR by the start of their names, `rt.common.Print.` and the like, whose end is the line of their declaration, and never writes them in; it declares the overflow intrinsics, `llvm.memcpy` and `llvm.memmove` it calls where the IR declares none, and every one it calls where it links the object. Of the monotonic clock it calls the system's `MonotonicNow`, and the runtime's `AllocationFailed` where the system refuses it (S25). Of a file read whole it calls the runtime's `CPath` and `FreePath`, the system's `ErrorKind` and `ErrorCode`, the runtime's `WaitCut` and `file.read.all`, the function the C# emitter writes for the read, which the runtime's IR holds, and of a file written whole the system's `OpenFile`, `WriteFile`, `WriteHandle` on Windows, and `CloseFile` (S1, S6); of a hash, a hasher, a join, a split and a replace the standard library's, `Sha256Hash`,
`HmacNew`, `HasherOwned`, `Md5Update`, `Crc32Finish`, `FixedTimeEqual`, `HexEncode`, `Join`, `Split` and `Replace` among them (H1 to H4, X5, X6), and the table of CRC-32 is a global of the module that calls it, written once (H1). Each log call has a global of its own, the byte that holds what the runtime said of its site (P3), and the line itself, its time and its quotes, is the runtime's (`LogLine`, `LogQuoted`; P7). The tables of the classes and the folding that `Regex.New` reads are one global of the module, which holds the classes of `\p` only where a literal names one or a pattern is no literal (G4); stage 1 has them in `compiler/kz/regex-tables.kz`, which `tools/unicode_tables.py` writes, as it writes the case tables of X3 in `compiler/kz/case-tables.kz`. Of a command it calls the runtime's `CommandNew`, `CommandAdd`, `CommandArgs`, `CommandInput`, `CommandInputText`, `CommandStream` and `CommandTimeout`, the system's `CommandOutput` and `CommandStatus`,
whose unions hold the tags the line `; types:` names, and the runtime's `WaitCut`; the kind of an `IoError` such a union holds, an `i8` where the C# emitter lays it out, it widens in place to its own `i32` (S17, S18). Of a child it calls the system's `CommandSpawn`, `SpawnFailure`, `ChildWait`, `ChildWaitWithOutput` and `ChildKill`, and `try.reader` and `release.ChildProcess`, the functions the C# emitter writes, and lays its block out as that emitter does (S19). Of an actor it calls the runtime's `ActorHeapNew`, `AllocateIn`, `ActorNew`, `Building` and `ActorBuilt` at a `spawn` and `Rebuilt` at a restart, `ActorHeap`, `Enqueue`, `ReplyWaiter`, `Wait` and `ReplyTaken` at a call and a `send`, `Replied`, `ResultHeap` and `ResultOwn` where a message gives its result, `BlockEnter` and `BlockExit` around a block of `within`, `BlockFree` and `BlockBound` around one `without deadline`, `LendNew`, `LendBack`, `LendKept` and `LendFreed` of a block that is lent a field,
`CallFails`, `FailTaken`, `FailRaised` and `CallFailed` of a call that ends with `fail`, `NotYet`, `SetAside` and `LookAgain` of a method with a `when`, and `InvalidBound` where a computed bound is zero or less, `ActorText`, the functions `CopyOpen` to `CopyPush` of a copy that crosses or that the word `copy` makes, with `CopyAbort`, which ends the session several copies of one call share on every way out, and `LogFilter` and `ThreadsRead` at the program's start, and the standard library's `HeapCurrent`, `HeapUse` and `HeapFree`; it writes a message, its table of four functions, with a fifth word for a method with a `when`, the bit of a method whose condition names no parameter (U68), its reply and the block of a restart as `Emitter.Actors.cs` lays them out, `stage1.message.` and `stage1.actor.restart.` with the names of the actor and the method. Of a map it calls the functions of the standard library the C# emitter calls, `MapNew`, `MapKeys`, `MapHash`,
`MapFastHash`, `MapRoom`, `MapControl`, `MapSlots`, `MapLongLookup`, `MapRehashMark`, `MapRehashPlace`, `MapEmpty`, `MapAdded`, `MapTripped`, `MapSwitched`, `MapGrow`, `MapGrown`, `MapCount`, `MapRetain`, `MapRelease`, `MapFree`, `MapShared`, `MapCopy`, `MapErase`, `MapClear` and `MapWalk`, of a key that is a `data` value, a list, a union or an instance that compares by its fields `HashStart`, `HashWord` and `HashEnd`, SipHash-1-3 over the hashes of its parts, in a function of the module, `stage1.hash.` with the name of the type (K5), the runtime's `RandomFailed` and `ListText`, and `llvm.cttz.i64`, and writes the functions the C# emitter writes for each type of map as functions of the module, `stage1.map.find.` and the like with the name of the type: the probe of a key by groups of eight slots, its far form past 65 groups, the rehash, the read, the write, the move onto SipHash-1-3, the growth of a block of keys that are no string, `Remove`, `ContainsKey`, `Clear`
and the text, as `Emitter.Maps.cs` writes them, so that both compilers give one layout and one order of the entries. A map is the address of its block, `null` for a map without one, and an entry the key's hash, the key and the value where the key is a string or an instance that compares by its fields, else the key and the value, as the C# emitter lays them out. Where it links the object, its module has a compile unit of its own and the flags of the runtime's module, which name the version and the form of the line tables, so that the line tables of both modules reach the program. Its own functions take the C# compiler's symbols, `f.`, the name and the line of the declaration, and a test build gives each instruction the line of its statement in the line tables, so that a stack overflow names the line the C# compiler's program names. A `data` type is a named structure of its fields' types, `%"stage1.d.Name"`, in its variable's own place, and a value of an enum the
`i32` of its number, or of its place among the values of an enum that numbers none. A union is a named structure, `%"stage1.u.int|string"`, of a tag of one byte, the number of its case's type, and room for its largest case in words of its cases' largest alignment, as the C# emitter lays out a union whose cases' numbers stay under 256 (`Layout.cs`), each `data` type and union sized once in a build and kept by its name, as rustc's `layout_of` answers each type once through its query cache (issue K838), and what a type holds, a counted block, a part that a release lets go of or a value no expression copies, asked once for each type and kept likewise (issue K1122); stage 1 numbers the types in the order it meets them *(assumed: the width of the tag, the name of the structure and the order of the numbers)*. A list is the address of its block, `null` for a list without items, as the C# emitter lays it out and the standard library's `ListCount` and the functions after it
read it: the count of its holders, the count of its items, the count it has room for and the items from its 16th byte. A `data` type that holds a value of its own type through its fields and the cases of the unions among them is a block with a count, as the C# emitter's `Layout` decides it (D10): its value is the address of its block, `%"stage1.d.Name"` a name of `ptr`, and the block, `%"stage1.b.Name"`, holds the count of its holders, the number of its type and its fields, made by the runtime's `Allocate` with one count, the maker's; stage 1 numbers those types first, as the C# emitter does. An instance of a generic `data` type is asked with its type arguments in its fields, and one that a body names first has its `ptr` line written there. A `data` type that derives from another, or from which one derives, is such a block whatever its fields hold (D6, D10), its base's fields first, and what differs by the type a block holds branches on that number: the end of the
block, its copy, its text, its `==`, the fields of its body computed again after `with`, an arm of a type that derives, and a call of a `virtual` method that a type under the receiver's overrides, which any other call names directly. The value of such a type without fields is a constant block, `@"stage1.unit.Name"`, whose count carries the highest bit and is changed by no holder (D8). One that holds itself through a list alone is a plain value, whose list holds its values in a block of its own, and so is a named union that holds itself through a list or a map, whose text is a function that calls itself for what the list or the map holds, as its `==` is where it holds no map, a value `==` does not take (D22, D3). The text and the `==` of a `data` type or a named union that holds, in a field, a case or a list, a named union or a `data` type with fields that is no such block, whose own are functions already, are functions of the module as well, as the C# emitter's are
for every type, so that each stands in the module once however many types hold it (A3, D3, issue K1123); those of any other type stand where they are used. In a copy of generic code, an arm of a `match` that the type arguments leave nothing, `string s` in a copy where the type parameter before it is a `string`, is not written (T34). A `T?` of a list, of such a block or of an instance of a class is the address alone, a name of `ptr` whose line stands before every structure, its `null` an address no value of `T` has, 1 for a list and 0 for the others, whose case it reads by a comparison with that address, as the C# emitter's `Layout.Niche` lays it out (N1, section 4). An instance of a class another class derives from is a pair, `%stage1.obj`, an array of the address of its block and of the table of the class it was made of, as Rust's `Rc<dyn Trait>` and the C# emitter's pair, and its `null` the pair of two zeros; one of a class none derives from stays the address
alone. The table, `@"stage1.table.Id"`, holds the function that ends an instance, the one that compares two, `null` where the class compares by identity, the one that hashes one as a map's key, `null` in a program with no such key, and the `virtual` methods, the base's first; it has not the six leading words of the C# emitter's *(assumed: the table's form, which no other module reads)*. The construction of a class with a base is a function of its own, `f.Id` with the line of the class, where the C# emitter writes it at each use, so that a crash inside an argument of the base names one place more, the class, under the same first line *(assumed)*. A method of a class with a base or with derived classes takes the pair as `this`. A value of an interface is the same pair with the table of its class for that interface, `@"stage1.face.Shape.Dot"`: the three functions the class's own table starts with and then the interface's methods in its order, the class's function
itself, which takes the address, or for a class with a base or with derived classes `stage1.via.Area.Dot`, which makes the pair of the address and the class's table and calls the method. A value that holds an actor's reference (U1) is the address of a block with a count and the reference, and the table of the actor, `@"stage1.face.Store.Cache"`: what ends the block, what compares and what hashes two by the actor's number, and `stage1.via.Get.Cache` for each method, which sends the message and waits, at the place that the call stored in a word of its thread right before it. The table of a class with a base or with derived classes holds, after its `virtual` methods, its table for each interface it names that its base does not implement, and an instance held as the class goes where the interface stands with the table read there. An arm that tests the class of an instance compares its table with that of each class of the program the arm takes, where the C# emitter
walks the tables of the bases *(assumed: a comparison for each such class, and no word more in a table)*. A copy of a generic function is named by its type arguments, `@"f.Turn<int, string>.2"`, and stands once in the module. A function as a value is the address of its code and that of a block, as the C# emitter's is: `null` for a lambda that takes nothing, else the count, the address of the function that ends the block, `@"stage1.env.1"`, and the values it takes. A lambda's code is `@"f.main.lambda.2.1"`, with the line it stands on and its number, and takes the block before its arguments. A block with a value that can hold a function ends on the runtime's work list of such blocks (issue K829). The function a field of a class or of a `data` value holds is read with a count of its own and called (F11), and the cycle rule is read a second time after the last body, a field that can hold a function reaching what the lambdas of its type take (R9). A lambda of generic
code is read there by its copies, whose types are the ones it takes, and its draft notes whether a type parameter stands in its type or in the type of a variable it takes, where it counts for every field or lets every lambda count. Copies do not show all that a lambda can take beside a generic class, beside a function that may read its type and beside a method of a generic type no code calls: such a lambda is `not supported` there where that code holds a lambda which takes a variable, any lambda in a function that may read its type, or may call a function whose lambda takes a value of a type parameter, and is judged as anywhere else beside other generic code. A query stands in the function around it, as the loops the parser wrote; the sort of its rows by the keys of `order by` is a function of the module for the kinds and the types of the keys, `@"stage1.query.order#d!int"`. A sort of a list is one too, `@"stage1.sorted.stable#int"`, over the functions of Rust's
driftsort and ipnsort and, for strings, of the sort by their heads (`TextsText`), which `sorts.kz` holds as texts of the IR written once for each type of an item, after the C# emitter's, with whose program's output theirs is compared, and whose texts `$I`, `$M`, `$A` and `$S` stand for the item's type, the type it is moved as, its alignment and its bytes. The value of a conditional and of a `loop` stands in a place of the function's frame that each side and each `break` writes, as the C# emitter's does. The equality of a `data` type, of a union and of a list, and the text of a `data` type that holds itself, through a list too, are functions of the module, `stage1.equal.` and `stage1.text.` with the name of the type, which call themselves for the values it holds, as the C# emitter's are. An `Add` to a list and the copy of a block other values hold before a change of it are functions too, `stage1.list.add.` and `stage1.list.own.`, one for each type of list, which
every use calls, and so are `AddRange`, `Insert`, `RemoveAt`, `Clear`, `Reverse` and the searches of `IndexOf` and `Contains`, which hand a list of 64 bytes or more of integers of 2, 4 or 8 bytes or of `char`s to the library's `FindShort`, `FindInt` and `FindLong`; a position is tested where the call stands. The copy itself and the growth of a full block stand out of line in `stage1.list.copy.` and `stage1.list.room.`.

Its programs count their strings, lists and maps as R1 decides and as the C# emitter emits them, so that both compilers give one program (design record, section 2): a string or a list an interpolation, a
literal, a member or a call makes holds a block with a count, which a variable, a field of a `data` value, a case of a union, an item of a list and a function's result take over, or count once more where
they take a value something else holds; each statement and each condition of an `if` and a `while` lets go of the values made in it that nothing took, the last made first, the end of a block, a `break`, a
`continue` and a `return` of those its variables hold, and an assignment of the value its place held, after it stores the new one. A parameter, a field read and a loop's variable borrow their value, as
nothing changes their place while it is in use: a function reaches no variable of the code that calls it (F16), a change of a variable by a `mut` argument or a member while the expression around it holds a
value borrowed from it is `changed-while-held` (M7, `NothingHeld`), a method changes the fields of its instance, whose read takes a count of its own, and no variable, a `mut` method of a `data` type changes
the place of its value, which the code it calls can reach through an instance that holds it, so that a counted value it reads from `this`, the whole value for a call of a method without `mut` among them,
and the block a path from `this` passes to a `mut` method take a count of their own, the first until the read or the call that needs it is through (`ReadsLetGo`, issue K1211) and none where no code of the
program runs in the expression around it (`CanBorrow`), the second to the end of the statement, and an arm of a postfix `else` inside an expression assigns no place of a counted type, and no field on a path
through a block, declared before the arm, and passes no such variable as `mut`, and changes no list or map a variable declared before it holds, by a method or a write of an item, each `changed-while-held`
where the expression around the arm holds what the arm changes (`ArmChange`), and else `not supported` (M7); an argument of a chain of `?.` or `?[`, an index after `?[` among them, that changes the list the
chain holds, `ls[0]?[ls.RemoveAt(1)?.Count ?? 0]`, is `changed-while-held`; the block a path after `mut` passes through is copied where another value holds it too (`stage1.own.`, issue K646), once every
argument ran; an item read takes a count of its own, but in such an expression; and a literal holds no block. The runtime's `retain.string` and `release.string` count a string's block, the standard
library's `ListRetain` and `ListRelease` a list's, and functions of the module, `stage1.retain.` and `stage1.release.` with the name of the type, the strings and lists a `data` value's fields, a union's
case and a list's items hold, field by field, by the case's tag and item by item, the last holder of a list's block freeing it by `ListFree`. A block's count is raised and lowered by `stage1.retain.` and
`stage1.release.` of its type; its last count puts it on its type's work list, `stage1.pending.` with the name of the type, a global of the thread's own, linked through that count, and, unless a release is
working the lists off already (`stage1.releasing`), `stage1.drain` works them off, round after round while a list holds a block, a list that holds one found by its bit in `stage1.waiting` with no read of
the others, in one word of bits for each 64 lists (issue K1090), each block's `stage1.drop.` letting go of the counted values of its fields that end at once in their order, then of those that put a block on
a list in the reverse order, and giving the block back to the standard library's `Free` with its size, as the C# emitter's `ReleaseBlock`, `DropBlock` and `EmitDrain` do (R1), so that a chain of any length
is freed with no deeper stack than the nesting of its types. A list or a map whose items, or the keys or the values of whose entries, hold a list or a map of its own type through plain values, unions, lists
and maps, one of a chain, `List<L>` of `data L(int V, List<L> Rest)` among them, goes on such a list too: its last holder puts its block on the work list of its type, whose `stage1.drop.` lets go of its
items, or its entries, in those two walks and frees it by `ListFree` or `MapFree`, as the C# emitter's `ReleaseChained` and `DropChained` do (issue K824). A plain value, a union and a list that hold a block,
or a list or a map of a chain, let go of their parts so too, with the lists held to their end, as the C# emitter's `Hold` holds them. A list or a map whose items can hold both a file or a socket and a value
that goes on a list, and a function value in every case, since its type does not say what it took, is a part of three walks there, `stage1.release.ends.`, `stage1.release.listed.` and `stage1.release.free.`
of its type: its last holder closes the handles it holds in the first, puts the rest on the lists back to front in the second and frees the block in the third, with the block's count as the mark between
them, so that a block two fields hold ends once, as the C# emitter's `SplitBody` does. An assignment into a path of fields copies each block on the path first, by `stage1.copy.` of its type, the counted
values of its fields counted once more for the copy, and the place lets go of the block it held (M3, M4, R6). A change of a list's block that other values hold copies it first, its items counted once more
for the copy (M3), and a `for` over a list holds its block while it walks it, so that a change of the list inside the loop copies it. A map's block is counted by `MapRetain` and `MapRelease`, its last
holder letting go of its entries' counted keys and values and freeing it by `MapFree`; a write, `Remove` and `Clear` of a block other values hold copy it first (`MapCopy`), its entries counted once more for
the copy, a write takes the key and the value over, and lets go of the value the entry held, and a `for` over a map holds its block while it walks it (`MapWalk`), so that a change of the map inside the loop
copies it, and lets go of it at the loop's end, a `break` and a `return` (M9, M10). `SelfHostTests` builds a program with stage 1 that makes strings and drops them in loops, assigns over them, holds them in
a field and in a case, returns them, binds them in an arm and leaves a loop that holds one by `break`, and one that makes lists and drops them, holds them in a field and in a case, copies them and changes
the copy by each change a list has, holds strings in them and walks one its loop changes, and one that makes a chain and drops it in a loop, holds a tree in a field and in a case, changes a copy through a
path of fields after the copy, holds blocks in a list and writes an item of a copy of it, holds itself through a list and through another type, and makes twelve chains of 100,000 links one after another
(one chain in its run under the fence, which reads the same frees in one), and one that makes instances of classes and changes them through a method, a function and a loop's variable over a list of them,
replaces the string and the instance of their `mut` fields, adds to the list of a `mut` field, compares them and prints them through their classes' `Text()`, and makes twelve chains of 100,000 instances one
after another (one chain in its run under the fence, as the links), and one that writes over a map's entry, copies maps and changes the copy by a write, `Remove`, `Clear` and a `mut` parameter, holds a map
in a field and in a list, returns one, clears one that holds lists, walks one and leaves the walk by `break` and `return`, and changes one inside its walk, and one whose `mut` methods of `data` types read a
field, a list, a value known not null, the whole value and the block a path passes while a call they make gives the value's place another value through the instance that holds it, and runs each under the
fenced allocator, which ends a run at a block read or freed after its free, and behind the count, for its rounds and for twice as many, after which it has to hold as many bytes, so that a block of 16 bytes
that each round keeps is seen (issue K1046).

A hole is kept as the source of its expression, which the parser reads once where it reads the literal, so that a hole that does
not parse is `syntax` before any check, as the C# parser finds it, and the emitter reads again where it makes the hole, and a call
of a member is the
call of `.` and the member's name with the value as its first argument, as Rust reads a method's call, so that the tree's types
reach `Expr` in no more ways than the constructs stage 1 read without them: the C# compiler's check of stage 1 grew with the ways its types reach `Expr`, from 7.1 to 86.2 seconds, as issue K821 gives them, for a list
of them in `Member` and parts that hold one in `Str`, before pull request K826 (issue K821,
`knowledge/a-tree-whose-types-reach-a-union-by-many-paths-slows-the-checker.md`).

It finds its variables and its functions through `Map` (M9), as Rust's compiler finds its names through hash maps (design record, section 2), and its types and the names every file
sees so too *(assumed: read for every table of names stage 1 keeps)*: one map of the variables in sight, each of which keeps the depth of its scope, whose end takes its
variables out of the map. Its IR text is strings grown in place (X16), as Rust's `String::push_str` grows its buffer: a measurement of one IR text found `Bytes`, `TextBuilder`
(X15) and such a string within 5% of each other, and where two are so the reading takes the string that grows in place *(assumed: the faster and the safer of
the two)*. A field of `Emit` that holds a text gives its block to a local while the local grows, and takes the text back, since a field's append makes a block of its own;
the loop over the tests so gives the module's text to a local while it emits each test, whose text leaves the module, so that the test's function is written into an empty text and
no test copies the module's (issue K866). `s.Bytes.Count` and `s.Bytes[i]` read the string's own count and its byte in place, and make no list of its bytes, as the C# compiler's
emitter reads them; a string that is no literal is counted once more where the index runs code.

`SelfHostTests`, in `compiler-tests`, builds stage 1 once, writes the runtime's IR of both builds and their objects once with `kurz runtime-ir --object`, which stage 1 links every case it builds to, runs stage 1's own `test` blocks under `kurz test`, runs every corpus case of `// command: test` by `stage1 test` as
its header says, holds that command to `kurz test` on two programs, and reads every other corpus case with stage 1's `check` and with this compiler's front end and checker. Where stage 1 reads a case, its verdict, an error's id, line and words or a program that builds, equals the C# compiler's, and its id and line
the header's: every case that expects an error so, but for the words of the cases that `SelfHostTests.OtherWords` names, each with the reason, which is red for a case whose words are the same, and then, in the order of their paths, as many cases of a run as `SelfHostTests.Budget`, 60 seconds *(assumed: the value)*,
lets stage 1 build and run on as many threads as the machine has processors, each in the build its header names, held to its header's output, exit code and error line with the trace of the calls off, to which `RunTests` holds the C# compiler's program in the same run, and in the other build, held to the C#
compiler's program of that build, built from the same file, their output, exit code and error line equal (both builds compared). The budget goes to the build each header names, for every case, and then to the other build, the first case of each built whatever the clock says, so that where it runs short a case
keeps the build its header names alone, the test build where its header names none *(assumed: the order, and so that the test build alone is asked for)*. A case that expects a `stack-overflow` keeps the build its header names alone, since a release build need not keep its recursion as calls
(`stack-overflow` in `reference/12-errors.md`) and both compilers' programs of it can run to the limit of a run *(assumed)*. A difference is red with the case, both verdicts, the first line that differs and how many lines each has. The count of the cases stage 1 reads has a floor per system that only rises,
Linux's measured in the image the `gates` job runs in, and 64-bit Arm's that count but for one case of an intrinsic of x86-64 that neither compiler builds there (R18), since stage 1's check of a case reads no other property of the machine *(assumed)*, which the job `compiler-arm` holds, running the gate among the
tests its filter names (`ARM_FILTER` in `tools/compiler_gate.py`). On Windows, whose runtime runs a program as Linux's does (S17 to S21), the gate holds stage 1 as on Linux, its floor Linux's count, which the job `compiler-windows` holds *(assumed: the floor on Windows, since stage 1's check of a case reads of
the machine its architecture alone, x86-64 in both jobs, and the corpus is checked out with LF line ends on every system)*. The constructs stage 1 does not read go to the test's log by name, each with the count of the cases that stop at it, and to no file; a machine without the clang of the pinned major fails
the gate with the C# compiler's lines; and a test holds that both compilers write a construct they do not read in one form. Another test builds every case of a run in `corpus/actors/` and `corpus/parallel/` for release with stage 1 and holds it to its header on four worker threads, or on the one the
header asks for, since a program of the C# compiler links the same runtime and shows the same defect of it (issue K1160); it leaves out a case of tests, whose program is their runner's, a case whose header asks for a test build, which shows a check a release build does not make, and a case of another system or of a C
library the machine does not have. The change that built stage 1 and this gate left the comparison of the stages open; the gate holds that comparison too, through `stage1 ir`. Another test writes `pure` before every function with a body of each case that
runs, but for a property and for a function with a word before it other than `pub`, `virtual` and `override`, and holds what stage 1 finds in it to what this compiler finds, by line, id and words; `ReadForAnyType` names the two cases that differ, `PureFloor` how many programs stage 1 has to follow, and one more test
holds what `pure-calls.kz` says of the runtime to the table of `ThrowSets.Pure.cs` (F19). A test of its own builds one program with stage 1 both ways, joined to the text of the first form and linked to the object of the second, and holds both to this compiler's program of it, the trace of its calls included, which on
Linux names the frames of the program's function and of `main`.

## The runtime

The runtime a built program links is written in Kurz, in `runtime/` at the top of the repository (design record, section 2): `runtime/common/` holds the code every target shares, and `runtime/linux/` and `runtime/windows/` the code of one target each. The standard library's Kurz code is in `std/`: the allocator of section 3 and the blocks of a list and of a string, and the hashes of chapter 14, SHA-256, MD5, CRC-32, HMAC-SHA256, the hexadecimal of bytes and the comparison in fixed time (record, section 12), and the ciphers `AesGcm` and `XAesGcm` with their case
`Tampered` (H9, H10), which make no call of the system and build for every target, and `Uuid` (H12), and `HttpError` with its `HttpKind` (W2), the class `HttpHeaders` (W4), and `HttpRequest` with its `HttpBody`, `HttpLimits` with its `HttpRate`, and the reader of a request from a `TcpStream` (W5 to W7), `HttpResponse`, the writer of a response to one (W8), with `HttpWriter`, the writer of a streamed body (W11), and `HttpServer`, the loop that serves a connection's requests with a handler (W9) and holds each to its bounds of time (W10), and `Uri` with its `UriError` and
`UriKind` (W12) and `HttpClient`, the client with its `HttpClientOptions` and its pool of connections, which gives an `HttpResponseMessage` and bounds each call by its time (W13 to W16), types every program sees (W1: the checker of a program is given `std/`'s checker and takes the symbols it made of each `pub` type that `Checker.Prelude` names, a `data` type, an enum or a class, whose members without `pub` stay private to it and whose members marked `internal` stay inside `std/`, another folder (F9), and whose methods belong to `std/`, emitted when called as a function
of `std/` is, and the built-in types every file sees, `IoError` among them, are the symbols `std/`'s checker made of them, so that the `IoError` a function of `std/` gives is the program's), at the top of the repository beside `runtime/` (an assumption of the record, section 2). The build of the compiler embeds every `.kz` file of both, by its path from the top of the repository (`Build/Runtime.cs`, `Runtime.Files`), and a build compiles `std/` with every program as it compiles the runtime. Code in `common/` reaches the functions of the target it is built for as the
folder `sys`: it writes `use sys` and calls `sys.Write(...)`, and `sys` is that target's directory with the directory of the build's architecture read into it, `runtime/linux/x86-64/` for a build for Linux on x86-64 (below). The checker reads `use sys` at the top of a file of `common/`, and a call qualified by `sys` picks among the folder's `pub` functions; a function of the folder that is not `pub` is `not-visible` there (F9), and a name the folder does not declare is `unknown-name` (V10). `std/` reaches the target's directory as `sys` in the same way, and `common/`
reaches `std/` as the folder `std`, `use std` and `std.Allocate(...)`.

`Runtime.CheckEveryTarget` checks the runtime for every target on each architecture, Linux and
Windows each on x86-64 and on 64-bit Arm, each folder granted `raw` and `native` (R7, R16): the
target's directory with its architecture's read into it, then `std/` with them as `sys`, then
`common/` with them as `sys` and `std/` as `std`. It is also red where a function `common/` or `std/`
calls has other parameters or another result in one pair's `sys` than in that of Linux on x86-64, the
line naming which of the two calls it; a function only its own directory calls can differ freely
(record, section 2). A line of `common/` or `std/` that the check for every pair reports
stands once, and one that the check for some pairs reports names them, a target by its name alone
where the check for each of its architectures reports it, `(in the check for windows)`, and else the
pair, `(in the check for windows/arm64)`. The compiler reads one file in each directory of the
runtime: `common/`, a target's, an architecture's inside a target's (`runtime/linux/x86-64/`,
`runtime/linux/arm64/`) and `std/`; a name the target's file and its
architecture's both declare is `redeclared` at the architecture's line. A second file of a directory,
which section 8 makes one folder, and a directory inside `std/` are `not supported`, and a directory
of a target or an architecture it does not know, a directory inside an architecture's or inside
`common/`, and a directory of no file are refused, each named by its path. The checks and the layout are pinned by `RuntimeTests`, which also
holds what the compiler carries to the files of the tree.

A build checks the runtime for its target and emits it into the program's module, its functions under IR names of their own; nothing of it is compiled apart
(record, section 2). The emitted `main` takes the count and the addresses of the process's arguments, as C's `main` does, and calls the runtime's
`Start` with them, then the program's top level, then `Finish`, which ends the process with the exit code 0 through the target's `Exit`, the runtime's one exit
(section 6). `Environment.Exit(code)` and a top-level `return` with a value call that `Exit` with their code instead, and no path goes on after the call (S23,
F17). `common/` gives what the emitted code calls: `Print`, the text of an integer, of a `char` and of a `float` and a `double` (below), the arithmetic, the
conversions and the text of a `decimal` (below), the text of a duration and of a timestamp (below), the joining and the comparison of two strings, the text of a
list from the texts of its items, `Raise` for an exception of the run-time table and `Throw`, `AllocateString`, the room of a new string in a block of `std/`
(R15, below), and `Allocate`, `AllocateOwn` and `AllocateIn`, which take their memory from the allocator's entry, `std/`'s `Allocate` (record, section 2), the
first in the heap the entry serves, the second in the thread's own heap and the third in the heap it is given, and end the process where the entry gives null, as
Rust's `GlobalAlloc::alloc` returns null and leaves the end of the process to a caller, which its documentation encourages to call `handle_alloc_error`. The
entry serves a heap (record, section 3): the one the runtime's `Run` sets before each switch to an actor's stack and puts back after it, the running actor's,
which a waiting call sets aside while it waits (`Wait`); the new actor's, while `spawn` runs its constructor and the defaults of its body; the heap of a copy's
session, from `CopyUse` to `CopyLeft`; else the thread's own, which holds what the top-level code allocates and what lives as long as the process ("The
runtime"). The thread holds the heap the entry serves and that heap's table of free blocks by size class in two words of its own, kept true wherever the heap
that serves or its table changes (`HeapUse`, `HeapCurrent`, `HeapNew`, `HeapReset`, `Heads`), as mimalloc's thread-local `_mi_heap_default` names the heap that
serves, so that the entry finds the free block of its class by one load of the thread, where it loaded the heap set to serve, then the thread's own, then that
heap's table, and `Free` takes that table for a block of the heap that serves; the entry stays a call at every caller (`Emitter.OutOfLine`), as Rust's
`__rust_alloc` is a call into the global allocator (against the allocator as it stood, an exception to the rule that no row gets slower beyond the noise: eight rows of that issue's
sweep ran slower by 0.6% to 5.7%, `hex-encode-16mib` and `equal` the most, and `hex-decode-64-digits` 9% to 14% faster and `substring` 6% to 7%; with the
alignment of loops, S2, `parse-decimal` 1.1% to 1.9% slower, the cost of the two together, read as their placement, S6, recorded in
`kurz-design.md` beside S2; pinned by `ListTests.The_heap_the_allocation_entry_serves_and_its_table_are_set_where_either_changes` and
`ListTests.The_allocation_entry_stays_a_call_where_its_size_is_a_constant`). A heap takes its memory in pages, its first page sized to what it holds first, from
256 bytes, each later page twice the size of the one before it, up to 65536 bytes, and larger, the smallest power of two that holds the block, only where one
block needs more (record, section 3); a page starts with 16 bytes, the page before it and its size, and the first page of a heap holds the heap's record, 48
bytes, and its first block behind them. The pages are carved from pieces of a mebibyte at an address that is a multiple of a mebibyte, the aligned mebibyte of a
mapping of 2 mebibytes that the thread takes from the system's `Memory`, as mimalloc aligns its segments, the build's own way to the aligned piece, of which the
record names no mapping (record, section 3); a piece starts with its table, a word for each 256 bytes of it, 32768 bytes in all, which names the heap whose page
holds those bytes, so that `Free` finds a block's heap by a mask, a shift and a load. The entry gives a block of one of 56 size classes, of the heap it serves:
the multiples of 16 up to 224 bytes, and from there four classes for each doubling, each 16 bytes over a round size, up to 262160 (`Class`, `ClassRoom`; record,
section 3, issue K1054). The 16 bytes are the counts in front of the items of a list and of the bytes of a string, so that 4096 bytes of items take a block of
4112, where the powers of two built first gave 8192. The heap's table names the free blocks of the first fourteen classes, and a second table (`LargeHeads`), 336
bytes carved where the first block of more than 224 bytes is freed, those of the others. The block is the one of its class the heap freed last, else one carved
from the heap's newest page, else from a new page. A free block of at most 224 bytes is given by `Allocate` itself and taken back by `Free` itself, with no call
and no frame; every other request goes on to `AllocateSlow` and `FreeSlow`, which the emitter keeps calls too (`Emitter.OutOfLine`), so that the short ways save
no register for them, and which raise the count per thread of section 6, as the short ways need not
(`ListTests.The_short_way_of_the_allocator_calls_nothing_and_takes_no_room_on_the_stack`). Against the powers of two, with released programs on one core of
x86-64: a list of 1024 `int` takes 4531 bytes of the resident memory where it took 8540, one of 64 takes 283 where it took 535; an instance made and one dropped
take 3.77 ns where they took 5.66, an `Add` to a list that grows to 10 items 2.07 where it took 2.84, and one to a list that grows to 1000 items 0.52 and 0.51
(2026-12-30, the least of nine turns). An allocation of more than 262144 bytes takes the smallest such block the thread keeps that holds it and takes no more
than twice its bytes, the headers counted, given out whole, as glibc's `malloc` takes the smallest free chunk that holds a large request, else memory of its own
from `Memory`, each with a header of 48 bytes in front that names the bytes the system gave it, its heap and its neighbours in its heap's list of such blocks
(record, section 2). It gives null where the system refuses. `std/`'s `Free` takes a block back with the size it was asked for, as Rust's `GlobalAlloc::dealloc`
takes the layout a block was allocated with, to the heap it came from, whichever heap the entry serves: a block of a size class to the front of its heap's free
blocks of its class, where a request of the class takes it first, and a larger one off its heap's list and to the front of the blocks the thread keeps where they
take no more than 32 mebibytes with it, else to the system through the target's `Release`. `HeapFree` frees a heap whole, as the end of its actor does (record,
section 3): its blocks of more than 262144 bytes join the blocks the thread keeps as `Free` gives them, and its pages go to the pools of the thread that carved
them, one for each size, from which a heap that needs a page of that size takes it first: a page of another thread's piece is held by the thread that frees it,
at most 31 of one owner, the 32nd pushed at once, and pushed with one exchange onto a list of the thread that carved it, which the word at byte 512 of its piece
names (`Freed`, `Given`, which a worker calls too when it parks and the main thread before it sleeps), and that thread takes the list into its pools where an
allocation finds its pool of a size empty (`Returned`; record, section 3, issue K673); the pieces a thread carved and the blocks it keeps stay its own.
`Reallocate` grows a block with its bytes in the heap it came from, as Rust's `GlobalAlloc::realloc`: one of more than 262144 bytes stays where it is where its
header names room enough, as a kept block given out whole can, else moves into the smallest kept block that holds the grown block and that the grown block takes
at least half of, its bytes copied and the old block freed (record, section 2), else grows through the target's `Resize`, which can grow it without a copy, else,
and where `Resize` gives null, into a new block with its bytes copied and the old one freed. A target's directory gives `Start`, `Write`, `Exit`, `Memory`,
`Release`, `Resize`, `Random`, `Unguessable` (H11, below), `Trace` and `Crashing`: on Linux over the C library, `Start` keeping the count and the addresses of
the arguments (S13), setting the signal of a closed pipe to ignored and installing the handler of a fault (below), `Write` calling again where a signal
interrupted it (section 6), `Release` calling `munmap`, `Resize` calling `mremap`, which moves the pages to other addresses where the ones after them are taken
and copies none, and `Random` calling `getrandom` with `GRND_INSECURE`, or with `GRND_NONBLOCK` where the kernel refuses that flag, again where a signal
interrupted it, reading `/dev/urandom` where the system refuses `getrandom` (`ENOSYS`, `EPERM`), from then on, or its pool is not ready (`EAGAIN`), and false
where Rust's standard library panics (below), on Windows over `kernel32`, `Start` setting the guarantee of the main thread's stack (below), `Release` calling
`VirtualFree` and `Resize` giving null, as a region `VirtualAlloc` reserved cannot grow, and `Random` calling `ProcessPrng` of `bcryptprimitives.dll`, and false
where the library or the call is missing (below). The Linux file is the code of 64-bit Linux, where C's `size_t` is 64 bits as `long` is.

A target's directory also gives `PageSize`, `StackNew`, `StackFree`, `StackGuard`, `StackTrim` and `StackFirst`, and an architecture's directory `Switch` and `Enter`: the stacks
of section 6, on which every message runs. `StackNew` maps a stack whole with a guard page under it and gives the address of its top, on Linux by an `mmap` of the size and a
page with no access, then an `mprotect` that opens its top 64 KiB, the depth of the trim, the pages past it staying closed with the guard page until a fault in them, which the
handler tells from one in the guard page by its address, opens them and marks the stack (section 6), and on Windows by a `VirtualAlloc` that reserves the size, then commits its
top page, and the page under it with `PAGE_GUARD`, through which the system grows the stack, as a fiber's layout has it, and writes into the stack's header the four words
of the thread environment block that the switch keeps with it, its base, its limit, the deallocation stack and no guaranteed bytes; `StackGuard` sets the bounds the handler of a
fault reads on Linux, the stack's guard page and its closed pages, before each switch to a stack and clears them after the switch back, as section 2 has it, and does nothing on
Windows, whose switch keeps the stack's limit; `StackTrim` gives back the memory of the pages past the depth when a stack goes back to the pool, on Linux where the handler
opened them, by a mapping with no access and `MAP_FIXED` over them, which gives their memory back as `madvise` with `MADV_DONTNEED` would and which the system joins to the guard
page, so that the stack is two mappings again (section 6, and the call), and on Windows where the stack's limit lies past the depth, by a `VirtualFree` that
decommits them from the base of the reservation, a `VirtualAlloc` that sets the page under the depth as the guard page again and the limit moved to the depth (section 6, the
guard page and the limit assumed there); `StackFree` gives a stack back, and `StackFirst` runs once on each stack, at that stack's first run (`ActorStart`), on Windows calling
`SetThreadStackGuarantee` for 0x5000 bytes, as `Start` does for the main thread's stack. A stack's header is its top 512 bytes: the save area of the switch, 320 bytes, in which
the switch leaves the word at 280 free for the message's branch of its chain, and which holds on Windows the four words at 288 to 312, then the actor whose message runs on it,
the message, a word that marks its first run, the message's chain ID, the reply it waits on, the activation below it on its actor, the first and the last message of its side
list, the next stack of its thread's pool, its size, and from 408 its target's words, on Linux the mark of its opened pages and the lowest address of its mapping; the thread's
own side is a save area in a thread-local static of `common/`. `Switch` is a `naked` function (R12) of each architecture's file that stores the registers its calling convention
keeps across a call and the stack pointer into the save area at its first argument, loads them from the one at its second and goes on where that side left off: on System V's
x86-64 rsp, rbx, rbp and r12 to r15; on Windows' x64 rsp, rbx, rbp, rdi, rsi, r12 to r15, xmm6 to xmm15 and the four words of the thread environment block, read through `gs`; on
AArch64 sp, x19 to x30, the address it resumes at and d8 to d15, and on Windows on Arm the four words through x18, at the offsets of x86-64's block. `Enter` sets a save area so
that the switch to it enters a function on a fresh stack with a return address of zero, where an unwinder's walk ends. `common/`'s `RunOne` takes the first actor of the run
queue and holds it by a compare-exchange of its state word that sets RUNNING (`Claimed`), or, where a thread holds it or its constructor runs, sets NOTIFIED and leaves it to its
holder, which queues it again as it lets go (`LetGo`), or to `ActorBuilt` at the constructor's end, and a restart holds it outside the queue by a compare-exchange from a word no
thread holds (`HeldAlone`), waiting while a take holds it: the first message of an idle actor's inbox starts on a stack of its thread's pool, the first call of the side list of
an actor that waits starts on another above the activation it waits in, and an activation whose reply is set goes on, each by a switch from the thread's side, where
`ActorStart`, a stack's entry, runs the message and switches back. A stack whose message ended goes back to the pool, trimmed, which keeps at most 64 for each thread and gives
the next one back to the system (section 6); the top-level code runs on the thread's own stack, the main thread's, as section 6 has it. On Linux a fault on a stack's guard page
is a `stack-overflow` as one on the main thread's is (below), and a stack the system refuses ends the process with `allocation-failed` and the size asked for. `common/`'s copy
of a crossing (U12) works in the session of a call, nine words in the caller's frame, the ninth the heap the copies go into, the receiver's, or none for a `copy` at a call that
crosses nothing, which copies every block on a path to a class instance and shares by its count only a block that reaches none (`CopyWhole`), since the copies one call makes
share one memo and a result has one of its own (section 6): the memo, open addressing on a block's address and never more than half full, which `CopyFind` reads and `CopyKeep`
fills with each block held more than once, or every block in a call of more than one copy, its copy and the function that lets go of the count the memo takes of the block; the
`weak` references of the copies, which `CopyWeak` keeps with a weak count of their target; and the copies left, which `CopyLeft` counts down, the last pointing each `weak`
reference at its target's copy, or at null, and letting go of the memo's counts. Each run of a copy names its session first (`CopyUse`), which has the allocation entry serve the
session's heap until the run's end (`CopyLeft`), since an argument whose call waits lets other sessions run between two copies of one call, and `CopyAbort` ends a session whose
call was left before its last copy. The work list, which `CopyPush` fills with a block, its copy and the function that fills the copy, and `CopyNext` empties, the last first, is
the thread's own, from the thread's own heap (`AllocateOwn`), as the memo and the room of the `weak` references are, grown by doubling and kept for the thread's next copy, since
a run runs no program code and leaves it empty; so is the list of the copies of maps whose keys reach a class instance, which `CopyAfter` fills with a copy and the function that
places its entries again, and `CopyAfterNext` empties once the work list is empty (section 6). `ActorTests` pins the stacks, the guard page, the overflow, the
refusal, the sizes, the pool, the trim and the registers a switch keeps, `RuntimeTests` the directories of the architectures, and
`EmitterTests.The_switch_of_every_target_and_architecture_is_assembled_by_clang_for_its_machine` that clang assembles each switch for its machine.

The Linux file also gives the calls on files and sockets of chapter 13 (section 12), which the emitted
code of a program and of `std/`'s reader of requests (W5) calls and nothing of `common/` does, so that the Windows file gives those
of files and directories alone and none of a socket (S11). Each takes
a path as the address of its bytes ended by a NUL byte, which `common/`'s `CPath` copies from a string,
null where the string holds a NUL, and `FreePath` gives back; each returns a number of 0 or more, or a
failure below 0, the system's error number negated, -4096 for the name of a directory's entry that
is not UTF-8, or -4097 and -4098 for an address (below). `ErrorKind` gives a failure's `IoKind`, the kind Rust 1.82's `decode_error_kind` gives the
number on Linux, `Other` where Rust's is `Uncategorized`, and `ErrorCode` its number, 0 for -4096 and
below (S1). `OpenFile` opens close-on-exec, a file it
creates with the permissions 0666 less the `umask` (S2); `OpenFile` and `ReadFile` call again where a
signal interrupted them; `WriteFile` calls `Write` again with the rest and returns the bytes written
before a call that took none (S4); `CloseFile` takes an interrupt for no failure; `FileSize` and
`FileExists` read `stat` into a page each thread maps at its first use, at the offsets of the
architecture's `struct stat`, which agree on `st_size` and `st_mtime`; `CreateDirectories` creates the
directories above that are missing, as Rust's `fs::create_dir_all` does, reading `st_mode` at the byte
the architecture's file gives, 24 on x86-64 and 16 on AArch64 (`StatModeAt`, whose result the emitted call of
`Directory.Create` passes to `CreateDirectories`, and those of `File.Kind` and `File.GetUnixFileMode` to `EntryKind`, which asks `lstat`, and to
`ModeOf`, which asks `stat` for the twelve bits below the kind (S38, S39)); `LinkTarget` reads a link's text by `readlink` into the thread's
page, one byte longer than the longest text, and gives 0 where `EINVAL` says that no link has the path; `DeleteDirectory` calls `unlink`
where `rmdir` gives `ENOTDIR` and `readlink` finds a link; the watch of a folder (S40) is a descriptor of `inotify` whose slot in the table of the
descriptors holds that of the folder, opened with `O_PATH`, and that number and 16, so that the close of the one closes the other: `WatchAdded` puts a watch on a folder by its path under
`/proc/self/fd`, which holds under any name the watched folder gets, and lists it after that, `WatchTaken` reads the changes or waits for them as a read of a
socket waits (S10), and asks `statx` for the count of the links to the folder, 0 once it is deleted, since `inotify` tells of no deletion of a folder that a
descriptor holds; and `ListDirectory` reads the names `readdir` gives at byte 19 of the GNU C
library's `struct dirent` (S8). `Listen` and `Connect` take an address as `CPath` copies it, read
its port after its last `:` and its host by `inet_pton` where it is a literal of IPv4, or of IPv6 inside
`[` and `]` with a scope id in digits after a `%` and a port without a `+`, as Rust's parse of a socket
address reads one, and else by `getaddrinfo` as it is written, and try each address until one binds or connects, as Rust's
`each_addr` does, a literal's address in a page each thread maps at its first use and a name's in a list of the calling code's heap, into
which `AddressesCopied` copies them and gives the C library's list back before the first is tried, so that a fall of that code
while a connection waits leaves nothing allocated (issue K856); they fail with -4097,
`InvalidInput`, for an address that is no host and port or a name that gives no address, and -4098,
`NotFound`, the kind the record gives it (section 12), for a lookup that fails with no
error of the system, where Rust gives `Uncategorized`, and -4099, `Other`, for one that fails with `EAI_AGAIN` or
`EAI_FAIL` (section 12). `Listen` sets `SO_REUSEADDR`, listens
with a backlog of 128 and reads the port by `getsockname`; `Connect` calls again where a signal interrupted
it and takes `EISCONN`; `Accept` calls `accept4` close-on-exec, again where a signal interrupted it; each
socket is opened close-on-exec (S9). A read, a write and `Connect` on a socket wait at most 5 seconds where
the program sets no other time, `DefaultBound` being the one definition of the 5 seconds (S9). `Connect`, and
`ConnectWithin`, its second form, connect as Rust's `connect_timeout` does: the socket opened with
`SOCK_NONBLOCK`, which it keeps (S10), and a connection in progress waited for in the poller (`WaitReady`, in the
item of a call on a socket that would block), until a deadline of the monotonic clock, after which the
call fails with -4100, `TimedOut` with the number 0, as Rust's gives no error of the system. The deadline is set
once the addresses are known, after the lookup of a name, which it does not bound, as Rust's `connect` leaves
`getaddrinfo`, while the deadline of a `within` block or of a chain ends the lookup's wait, the lookup made on the pool of
threads for blocking calls (`Lookup`, S10), and holds over every address tried, one bound over the addresses of a name, whose cost is that a
first address that never answers spends the whole bound, and the later addresses are not tried (section 12). A stream `Connect`
made and one `Accept` gave get `SO_RCVTIMEO` and `SO_SNDTIMEO` of 5 seconds, two calls of `setsockopt` for each
stream; a listener gets neither, so that `Accept` waits without a bound until `SetAcceptTimeout` sets its `SO_RCVTIMEO`,
and the stream it gives is set explicitly, since Linux copies a listener's options to the sockets it accepts. The options
bound no call on a socket that does not block (socket(7)): they hold the time, which each wait in the poller reads back by
`getsockopt` as its bound (`SocketBound`), no bound where they are zeros, rounded up to the tick of the kernel's `HZ`, in
which Linux keeps them. `SetTimeout` sets either option,
for a stream's two setters and a listener's alike, as Rust's `set_timeout` does: a time of zero or below is -4097, `InvalidInput`; a bound is the whole seconds and
the microseconds cut from the rest, a positive time that comes to no microsecond raised to 1, and no bound the
`timeval` of zeros. Rust also bounds the seconds by `time_t::MAX`, which is not written here: a `duration` of 64
bits in nanoseconds holds at most about 292 years, far below it. A stream's read and write and a listener's `Accept` take their kind
from `SocketErrorKind`, which gives `TimedOut` for `EAGAIN`, -11, which the wait in the poller gives where the bound
passed first, the number a blocking socket's call gives when its time runs out, 11; every other `EAGAIN` keeps
`WouldBlock`. The bound holds for each wait of a system call, as Rust's `SO_RCVTIMEO` and `SO_SNDTIMEO` do: a `Write` of many bytes waits at most the bound for
each piece the system takes, as Rust's `write_all` does, and can take longer in all. `ShutdownWrite` calls `shutdown` with
`SHUT_WR` (1) and keeps the descriptor, so that the stream still reads, and gives the system's answer as it is: a second
call passes, and one on a stream whose peer reset the connection fails with `ENOTCONN`, 107, `NotConnected`.
`SetNoDelay` sets `TCP_NODELAY` (1) at the level `IPPROTO_TCP` (6), the stream's member that only `std/`'s checker
resolves, for the writer of a streamed response (W11), as Kestrel sets it on every connection: a small write then goes
out at once, and not after the peer's acknowledgement of the one before.
`LockWait` puts the thread to sleep on a lock word of the runtime's while it holds
the value given, and `LockWake` wakes one thread that sleeps on it, each by the `futex` call through `syscall`
(S16): the wait by `FUTEX_WAIT_PRIVATE` (128), where Rust's `futex_wait` waits by
`FUTEX_WAIT_BITSET` with `FUTEX_PRIVATE_FLAG` and a bitset of every bit, and the wake by `FUTEX_WAKE_PRIVATE` (129),
as Rust's `futex_wake` does (Rust's operations as `library/std/src/sys/sync/futex/unix.rs` of Rust 1.100.0 gives them, read on
2026-11-19); each Linux architecture's file gives the two with the number of
`futex` there, 202 on x86-64, and 98 on AArch64, where 202 is `accept`, and the Windows runtime waits by
`WaitOnAddress` and wakes by `WakeByAddressSingle`, as Rust's futex does there. `LockWakeAll` wakes every thread that sleeps on a word,
those that wait while one looks for a `deadlock`: by the same call with the largest `int` for the count, and by `WakeByAddressAll` on
Windows, whose wake of one thread does not say whether it woke one (issue K1204). `std/` gives the room a read makes in a list of bytes before it,
`BytesReserve`, `BytesPiece`, `BytesEnd` and `BytesAdded`, and `ListClear` (S3, S6, M9), and the
block of a map, its growth and the hash of its keys (M9, below).

The Windows file gives the calls on files and directories over kernel32, an opening, a read and a write handed to the pool of threads for blocking calls as the Linux file hands them (`Handing`) and every other call made on the thread that calls it (S10, S11). It gives them by the same
names as the Linux file, but for the read and the write of a descriptor, which it gives as `ReadHandle` and `WriteHandle`, since it imports kernel32's `ReadFile` and `WriteFile` and no function of its own may take a name a C declaration of its package has (R16): the emitter's
`SysFunction` reaches them by Linux's names, `WindowsNames` the one map of the two. A descriptor is the low 32 bits of the file's `HANDLE`, read back sign-extended, and 0, 1 and 2 are standard input's, output's and error's (`HandleOf`, `GetStdHandle`). `Write`, which `print`, `eprint`,
the log and a crash's lines go through, gives a console units of UTF-16 by `WriteConsoleW` where its code page is not UTF-8 (`ConsoleWrite`; A1). A path goes to the system as Rust 1.82's `maybe_verbatim` gives it, the UTF-16 of its UTF-8, made absolute by `GetFullPathNameW` and given
the prefix `\\?\` unless it is a drive's or a share's and shorter than 248 units (`WidePath`). `OpenFile` opens as Rust's `File::open` and `File::create` do, sharing reads, writes and deletes and emptying a file that was there by `SetFileInformationByHandle`; `ReadHandle` gives 0 where
the writer of a pipe ended (`ERROR_BROKEN_PIPE`, `ERROR_NO_DATA`), as Rust's read of a handle does; `WriteHandle` writes the rest again; `FileSize`, `FileModified` and `CreateDirectories` read `GetFileInformationByHandle` of a handle opened with `FILE_FLAG_BACKUP_SEMANTICS`, the time
of the last write moved from 1601 to 1970; `FileExists` answers as Rust 1.82's `fs::exists` does, a locked file and a link the system cannot follow existing; `ListDirectory` reads `FindFirstFileW` and `FindNextFileW` and gives -4096 for a name whose UTF-16 is no UTF-8. `EntryKind`
opens the last name of a path itself, with `FILE_FLAG_OPEN_REPARSE_POINT` and no right to read it, and reads its attributes and its reparse tag, where `IO_REPARSE_TAG_SYMLINK` and `IO_REPARSE_TAG_MOUNT_POINT` alone are a link (S38); `LinkTarget` reads the buffer that
`FSCTL_GET_REPARSE_POINT` gives, the print name of a symbolic link and the substitute name of a junction without its `\??\`; `CreateLink` calls `CreateSymbolicLinkW` with `SYMBOLIC_LINK_FLAG_ALLOW_UNPRIVILEGED_CREATE`, and once more without that flag where a system that does not know
it answers `ERROR_INVALID_PARAMETER`; `DeleteFile` calls `RemoveDirectoryW` where the system refuses a link to a folder, and `DeleteDirectory` deletes one to a file as `DeleteFile` does; a file or a link to one that `DeleteFileW` refuses with `ERROR_ACCESS_DENIED` is opened itself and
deleted by `SetFileInformationByHandle` with POSIX semantics and the flag that ignores the read-only attribute, as Rust's `remove_file` does since 1.86 (`Unlinked`, S7); `ModeOf` and `SetMode` give -4106, `Unsupported` with the number 0 (S39). The watch of a folder (S40) is a handle of
it with one `ReadDirectoryChangesW` under way, for the folders inside too: its end comes on a thread of the system's pool (`BindIoCompletionCallback`, `OnWatch`), which posts to the port of the thread that waits, as the event of a thread is posted; the memory the system writes to
stands in a list that is never given back, since a read may end after the close of its handle, and a block whose read has ended serves the next watch. A failure is Windows's code negated (`GetLastError`), -4099 where it gives none, which `ErrorKind` reads by the table of Rust 1.82's
`decode_error_kind` for Windows and `ErrorCode` gives as it is (S1); a call on a handle a `Close` marked gives 6, `ERROR_INVALID_HANDLE` (S5). `ShutdownSocket` ends both directions of a socket, `shutdown` with `SD_BOTH`, ends its waits in the poller (`Hangup`) and gives 0.

The Linux file also gives the command line, the environment and the clocks (S13 to S15, S25), which the emitted code calls, and the Windows file
gives `Arguments`, `Variable`, `Now` and `MonotonicNow` through the calls of Windows, a build for Windows refusing `File.Modified` as a call on a
file (S11). `Arguments` adds the arguments `Start` kept, from the one at its first parameter on, to a list, each a string `FromUtf8` makes of its
bytes, and gives 0, or the number of the first that is not UTF-8; `Variable` reads `getenv` and gives 0 with the value, 1 for a name that is empty
or holds `=` and for a variable that is not set, as Rust's `var_os` gives none for them, and 2 for a value that is not UTF-8; `Now` reads
`clock_gettime` with `CLOCK_REALTIME` into the page `stat` fills, the nanoseconds from 1970-01-01, and gives false where the page cannot be mapped;
`MonotonicNow` reads `CLOCK_MONOTONIC` so (S25); and `FileModified` reads `st_mtim` at byte 88 of `struct stat`, -4096, `InvalidData`, for a time
the 64 bits of a `timestamp` do not hold (T24). `common/`'s `InvalidArgument` writes `error: invalid-argument` and ends the process with 1, with no
place, as `random-failed` ends it. The Windows file's `Arguments` splits the command line `GetCommandLineW` gives by the rules of Microsoft's C
runtime, as Rust's standard library splits it there, the first word by the rule of the program's name (section 12), an empty line giving the path
`GetModuleFileNameW` names *(assumed, section 12)*, each word's units in a list, whose growth the system refuses ends the process with
`allocation-failed` as every such growth does, and puts each word's UTF-16 in UTF-8 (`Added`, `Utf8`), giving the number of the first word
that holds a surrogate that is not one of a pair, as for a word that is not UTF-8; its `Variable` reads the block `GetEnvironmentStringsW`
gives, the name compared with case, as on Linux (section 12), and gives the first entry of that name, the entries that start with `=` named by no
name *(assumed, section 12)*; its `Now` reads `GetSystemTimePreciseAsFileTime`, and its `MonotonicNow` `QueryPerformanceCounter` over
`QueryPerformanceFrequency`, as Rust's `Instant` does there.

The text of a `float` and of a `double` is computed in `common/` from the value's bits, which the emitted code passes as a `uint` and a
`ulong`: the fewest digits that read back as the same value, of those the nearest, by Ryu's algorithm as Rust's `ryu` crate computes it
with its small table (each 128-bit power of five, and of its inverse, from one of thirteen rows and the power of five below 26 between,
with a correction of two bits per power, the inverse powers' a table of this runtime's own, since it multiplies the row's inverse power
itself where `ryu` multiplies it less one, and a `float` through the high 64 bits of the same powers), laid out as .NET Core 3.0 and later
write a `double` and a `float` with the invariant culture (A4, A11, A14): the exponent form from `1E+17` for a `double` and from `1E+09`
for a `float`, and below `1E-04`, with `E`, a sign and two digits or more. Where .NET 10 writes a text that does not read back as the
value, the text is A4's, the fewest digits that do: .NET 10.0.13 and 10.0.14 write such a text for 2^-25 and 2^-958, and 10.0.15 writes
A4's text for both. `FloatingTests` holds the text of 20000 values of a xorshift sequence, of the largest value with each exponent, the
smallest and the one after it, and of the powers of ten and their neighbours, of a `double` and of a `float`, to what .NET writes.

A `decimal` (T2, T30) is computed in `common/` from its two words, which the emitted code passes as
two `ulong`s: the low 64 bits of its 96-bit integer, then its high 32 bits with System.Decimal's
flags above them, the scale in bits 48 to 55 and the sign in bit 63, as System.Decimal holds them.
`DecimalAdd`, `DecimalMultiply` and `DecimalDivide` compute the exact result in up to 192 bits and
round it half to even at the largest scale up to 28 at which it fits 96 bits, as .NET's `DecCalc`
does, its choices of the scale of a product and of a quotient included, and report a result beyond
the range, which the emitted code raises as `overflow`; `DecimalRemainder` computes the exact
remainder, and none of them gives a zero it computes a sign. `DecimalCompare` compares the values,
`DecimalFromDouble` rounds a `double`'s exact binary value, `DecimalToDouble` divides as C# does,
`DecimalTruncate` drops the fraction for a conversion into an integer type, and `TextOfDecimal`
writes the digits with the point at the scale and a `-` before a value whose sign is set (A8).
`DecimalTests` holds the sum, the difference, the product, the quotient, the remainder, the
comparisons and the conversions into `double`, `float` and `long` of 10000 pairs of a xorshift
sequence and of the pairs of 34 values at the edges of the range to what System.Decimal computes, a
zero they compute without its sign, and the remainders it raises for to the exact ones; and 20000
`double`s and as many `float`s of a xorshift sequence converted into `decimal` to their exact
binary value rounded, which `BigInteger` computes.

A duration and a timestamp of either width (T13, T29) reach `common/` as the two words of their
128 bits, the low one first, a narrow one extended by its sign. `TextOfDuration` splits the
nanoseconds into the units of A12 and `TextOfTimestamp` writes the instant as A16 says, the date
by Howard Hinnant's `civil_from_days`, both dividing the 128 bits by numbers below 2^32 in 64-bit
words, so that no division of 128 bits needs a function of the C library. `TimeTests` holds the
text of 3000 durations of a xorshift sequence of 0 to 127 bits and of the edges of both widths to
the units read off with `BigInteger`, and that of 4000 timestamps and the edges of the calendar to
.NET's calendar moved by whole cycles of 400 years.

The error lines are the record's (section 6): `error: <id> at <file>:<n>` for an exception of the run-time table, the file named as the command line gave it, and `error: thrown at
<file>:<n>:` for a `throw`, with the thrown value's text on the line below it, the text of the instance's own class for an instance thrown as a class or an interface with no `Text()`,
or the name of the instance's own class where that class's chain declares none (O7). A `print` passes its file and its line to `Print`, which raises `print-failed` there where the
system refuses the write or a write takes no byte, as Rust's `write_all` fails on a write of zero bytes, in every build, but for error 9 on Linux: there a write the system fails with
error 9 counts as written instead (`WriteOut`), as Rust's `handle_ebadf` reads it for its `Stdout` and `Stderr` (Linux alone is assumed), and the runtime's `Start` first opens
`/dev/null` in the place of a descriptor 0, 1 or 2 the caller closed, as Rust's `sanitize_standard_fds` does: `Standard` finds it closed by `fcntl` with `F_GETFD` and takes `/dev/null`
by `open` or `dup`, and ends the process by `abort` where neither can be had (assumed, as Rust's). An `eprint` passes the same to `Print`, with standard error in place of standard
output; where its write failed, the report of the error goes to standard error too and is dropped where that write is refused or takes no byte, and the process ends with the code 1
(A17). An allocation the system refuses ends the process with `error: allocation-failed (<n> bytes)`, the size asked for, and no place, for a string's block the 16 bytes of its counts
among them (section 4, as for any allocation). A thread's first map on a system that gives no randomness for the keys of its hash ends the process with `error: random-failed` and no
place (M9). Each ends with the exit code 1. `EmitterTests` pins the first two, the first in a test and in a release build, the second with a runtime whose `Memory` refuses every
request, and `ListTests` the third, with a runtime whose `Random` reports a failure.

## What the emitter emits

The emitter (`Emit/`) takes a program the checker read without an error and without `not supported`, with the runtime checked for its target and the standard
library, and writes one LLVM module of the three, which the pinned clang compiles unoptimised, at `-O0`, in a test build, as Cargo's `dev` profile builds,
and at `-O2` in a release build (the object of `kurz runtime-ir` is optimised in both), every function of which it aligns at 64 bytes through LLVM's
`-align-all-functions=6`, where LLVM, and rustc with it, aligns one at 16 (pinned by
`ClangTests.A_release_build_aligns_every_function_at_64_bytes_and_a_test_build_leaves_llvms_alignment`), and the head of every loop at 64 bytes through
clang's `-falign-loops=64`, which reaches IR, where LLVM aligns one at 16 on x86-64 and leaves it unaligned on 64-bit Arm (against leaving the loops to LLVM,
an exception to the rule that no row gets slower beyond the noise, as the alignment of functions is: the Cyrillic rows of `ToLower` and `ToUpper` ran 16.1% faster, and 42 of the
102 rows of that issue's sweep slower beyond the band of two copies of a build, by up to 12.2%, in a larger binary; measured with the build of the option,
five rows slower beyond the noise of S3 in two runs and 10.3% to 13.6% more text in each program of that sweep; pinned by
`ClangTests.A_release_build_aligns_every_loop_at_64_bytes_and_a_test_build_leaves_llvms_alignment`), but for a build for Windows on 64-bit Arm, which leaves
the option out, since LLVM 23 ends there in an error of its own on a function with an aligned loop *(assumed: issue K1053)*, pinned by
`ClangTests.A_release_build_for_windows_on_arm_leaves_llvms_alignment_of_loops_whose_unwind_data_llvm_cannot_write`, and links with the C library as the
platform links it, on Linux its math library `libm` with it, as Rust's standard library links it through its `libc` crate (checked 2026-10-29: the `libc`
crate's `src/unix/mod.rs`, which links `m` beside `c` on Linux), whose `fmod` an unoptimised `%` of a `double` calls and `fmodf` that of a `float`, each in
the first version glibc has of it, so that the program starts on glibc 2.34 and every newer one whatever machine built it (issue K1458; but for a build for
another machine, which names no version, and for a program that declares a function of C itself, R16, which takes the newest version the linker finds), and
with the library a block of C functions names (R16), the Linux runtime's own block among them, which names `gcc_s` for the unwinder of the trace (below). It
emits:

- the integers, `float` and `double`, `bool`, `char` and `string`, and pointers to them, or to a `data` value that takes a byte or more and neither is nor holds a counted block,
  and C function types over them (T2, T21, T15, R10, R17); a string is the address of its bytes and their count, at most the largest `int` of them, a longer one, by a join, by
  `string.Allocate` or by `string.FromRaw`, ending the program with `allocation-failed` (T15), the count's highest bit marking a string that holds a block in front of its bytes,
  which a literal does not (below), and the empty string's bytes are a constant of none, never at the address 0 (R15); `s.Bytes` as a `Bytes`, which takes a count of the block of
  a string made while the program runs and copies the bytes of a literal, `s.Bytes[i]`, read from the string in place, and `string.FromUtf8(b)` and `string.FromUtf8Lossy(b)`,
  whose string takes a count of the block of the bytes where every sequence is UTF-8, which `string.FromUtf8` reads a sequence at a time, a letter with three bytes after it in
  place with no check of the end between its bytes, and a run of ASCII byte by byte, a run of more than 16 bytes as Rust 1.82's `run_utf8_validation` reads it, two words of 8
  bytes at a time from an address that is a multiple of 8, where `run_utf8_validation` whole, which checks each byte of a letter against the end and tries its words at every byte
  of ASCII at such an address, read text of short runs of ASCII between letters in 354 ms against the 280 ms of every sequence read through one check (measured for pull request
  K154; record, section 1), their case `InvalidUtf8` a data type every file sees, declared before the file's own, and the lossy text, where a sequence is not UTF-8, made by the
  runtime with one U+FFFD for each maximal part of one (T15; section 4); `s.Contains(x)`, `s.StartsWith(x)`, `s.EndsWith(x)` and `s.IndexOf(x)` of a `string` or of a `char`,
  which is searched for as its UTF-8 bytes, over the string's bytes, through the standard library's `Find`, for one byte its `FindByte`, which answers 8 to 64 bytes from one mask
  of vectors that overlap in the middle and more from 64 bytes at a time, as .NET's `IndexOf` and the crate `memchr` read them, and up to 7 bytes from one word with Rust's
  `contains_zero_byte` test, the place being the count of the mask's zeros (`TrailingZeros`); and Crochemore and Perrin's two-way search for more, as Rust's `str::find`, but for
  a needle of 2 to 32 bytes, which takes Rust's `simd_contains` with the vectors of SSE2 or of 64-bit Arm (R18), and its `BytesAt` for the start and the end (X1); `s.Trim()`,
  `s.TrimStart()`, `s.TrimEnd()`, their ASCII forms, `s.Trim(c)`, `s.TrimStart(c)` and `s.TrimEnd(c)`, which take Unicode's White_Space, ASCII's five whitespace characters or the
  `char`'s UTF-8 bytes from the ends, through the standard library's `TrimStart`, `TrimEnd`, `RunStart` and `RunEnd`, as Rust's `trim`, `trim_ascii` and `trim_matches` (X4);
  `s.Split(separator)`, a new list of the pieces, and `s.Replace(oldValue, newValue)`, a new string, of a `string` by a `string`, a `char` by a `string` or a `char` by a `char`,
  each of which counts what it makes before it asks for a block, as Rust's `split` and `replace` (X5), the pieces between bytes of one kind 16 bytes at a time (`CountByte`), a
  character of one byte by another through the standard library's `ReplaceByte`, which finds the first match and maps each byte from it, as Rust's `replace_ascii`, and a byte by
  none or by 2 to 8 bytes through its `ReplaceOne`, which counts the matches in the same way and copies each run between two of them where they stand 256 bytes or more apart on
  average, as Rust's `replace` copies each piece, and else writes 8 bytes at a time, a word that holds no match whole and each byte of one that does as the byte or the
  replacement, each of the two giving the string itself where it finds none; `string.Join(separator, values)` of a `string` or a `char`, which sums the sizes first, as Rust's
  `join`, over the strings of a list of strings in place and over the text of every other item (A4), made into a buffer it gives back after the join (X6); `s.Chars`, the code
  points of a string or of a `TextBuilder` (T15, T16, X15), which a loop reads one at a time from the text through the standard library's `CodePointAt`, over a text that a count
  holds while the loop runs, as Rust's `chars()`; whose count, `s.Chars.Count`, its `CodePoints` walks, as `chars().count()`, and whose item at a position, `s.Chars[i]`, its
  `CodePointStart` walks to, 32 bytes at a time while more than 32 characters are left to pass, as `chars().nth(i)`; none of the three makes a list, and `s.Chars` anywhere else
  is a new `List<char>` of four bytes for each code point, which its `CodePointList` fills; `s.ToLower()` and `s.ToUpper()`, which change each code point by Unicode's full
  mapping through the standard library's `UnicodeCase`, which copies the bytes before the first code point that changes into a block of the input's size, changes the run of ASCII
  after them 16 bytes at a time, as Rust's `convert_while_ascii`, and looks up and writes the code points after it one at a time, Latin-1 by Rust's rules without the table and a
  code point of two bytes on a path of its own, up to one whose mapping outgrows the block, from which it sizes the rest in a walk, grows the block once and writes the rest in a
  second walk, with the table of the direction the emitter writes into the program once, `case.lower` or `case.upper`, from `Emit/CaseTables.cs`, which `tools/unicode_tables.py`
  generates from the Unicode Character Database of the version Rust's stable pins and the gate `unicode-tables` holds to that database: the levels of the deltas, an index of one
  byte for each block of 32 code points of the first two planes and a delta of 16 bits for each code point of each distinct block, as .NET's `CharUnicodeInfo` holds its mappings,
  the mappings to two or three code points, found by a binary search, and for lowering the ranges of Cased and Case_Ignorable, which a capital sigma reads for Final_Sigma, with
  the results of Rust's `to_lowercase` and `to_uppercase` (X3); and `s.ToLowerAscii()` and `s.ToUpperAscii()`, which change the letters `A` to `Z` or `a` to `z` and no other
  byte, as Rust's `to_ascii_lowercase` (X3); `s.Substring(startIndex, length)`, whose cut the standard library's `SubstringCut` reads, `index-out-of-range` where it reaches
  outside the string, read first, and else `not-char-boundary` where its start or then its end falls on a byte of the form 10xxxxxx, the runtime's `NotCharBoundary` writing the
  position on the line below the error line, as Rust's `&s[a..b]` reads a cut (X2, X10); an integer type's `Parse(s)`, which the standard library's `ParseInteger` reads in C#'s
  Integer style, adding the first 19 digits with no check, which a `ulong` holds, as Rust's `from_str_radix` adds unchecked where the count of the digits proves that the type
  holds them, and holding the number to the type's range once after them, then checking each digit past them against the range before it adds it, as Rust checks its
  multiplication where the count does not prove it, and reading a byte the form does not take before the range, as C#'s `Parse` does, and whose case `ParseError` writes the words
  of its kind (X7); `double.Parse(s)` and `float.Parse(s)`, which the standard library's `ParseDouble` and `ParseFloat` read as Rust's `parse` reads an `f64` and an `f32`, the
  digits read 8 at a time, as Rust's `try_parse_digits` reads them, with .NET's `,` among those before the point, and past 19 significant digits, counted from the first digit
  that is not 0, the first 19 read again, as Rust's `parse_partial_number` reads them again, but 8 at a time where Rust reads one at a time, where fewer than 19 significant
  digits stand before the point only the fraction's digits that make up the 19, added to the sum the first read made of those before it, and where a `,` stands among 19 or more
  before the point one at a time, then Clinger's fast path, Eisel-Lemire's with the 128-bit powers of five the emitter computes as fast_float's table holds them and writes into
  the program once, `parse.fives`, and its count of leading zeros LLVM's `ctlz`, into which the emitter turns a call of std's `LeadingZeros` (issue K694; the compiler written in
  Kurz makes it the function's body), and the slow path over at most 768 digits in a buffer the emitter's helper `parse.double` or `parse.float` takes on the stack, the result
  the nearest value, ties to the even one, with .NET's forms but a NUL after the number, which is `invalid digit`, as Rust reads it (X7); `decimal.Parse(s)`, which `ParseDecimal`
  reads as .NET's `NumberToDecimal` reads the digits, rounding half to even at the cut with every digit after it counted and holding the range after the rounding (X7);
  `timestamp.Parse(s)` and `longtimestamp.Parse(s)`, which `ParseTimestamp` reads as Rust's `chrono` reads RFC 3339, and a year with its sign beside it, the day by Howard
  Hinnant's `days_from_civil` and the 128 bits of the nanoseconds by one product of 64 bits by 64 (T46), which `TimeTests` holds to .NET's calendar moved by whole cycles of 400
  years over the texts of 3000 instants, each written in several ways, and over a text with each of its bytes changed and left out; and `Hex.Decode(s)`, the bytes of a new list
  the standard library's `HexDecode` makes, or the case `HexError` at the length where it is odd, read first, or at the first byte that is no digit, as the `hex` crate's `decode`
  (H7), the digits read two at a time through a table of 256 bytes the emitter writes into the program once, `hex.digits`, as .NET's scalar `FromHexString` reads them. A piece of
  `Split`, a trimmed string and a cut of `Substring` is the string itself, held once more (M3), where it keeps every byte; the empty string where it keeps none; its bytes in
  place where the string is a literal, whose bytes are never freed; else a copy, the standard library's `StringOf`; and a `Replace` or a change of case that changes nothing gives
  the string itself, held once more; `CaseTests` holds `ToLower` and `ToUpper` of every code point of the first two planes, alone and in a text, to `CaseTables`, read without the
  standard library's lookup, the final sigma and the mappings to several code points to fixed lines, and lines around the walks' own paths to Rust's results under a standard
  library that ends the process where a string's count passes its room, each program a test build, which clang builds at `-O0`, so that a literal input runs the standard
  library's walk as any string's does; `PieceTests` holds the trims, `Split`, `Replace`, `string.Join` and the ASCII changes of case (X3 to X6) to what .NET's members of the same
  strings give where the rules read as they do, and to the rules written out where they do not: the ASCII trims, over the five whitespace characters of X4, the ASCII changes of
  case, over the letters `A` to `Z` and `a` to `z`, and an empty separator or pattern, which gives the string as it is (X5), and the replaces of a byte by 0, 2, 3, 4, 8 and 9
  bytes over strings whose matches stand next to each other and far apart, and over a text that is a block the allocator maps on its own, as each of its results is, under the
  allocator that ends the process at a byte read or written past such a block; and `ParseTests` each integer type's `Parse`, `Hex.Decode` and the cuts that stand to .NET's
  `Parse`, `Convert.FromHexString` and cut of the UTF-8 bytes, each over 2000 generated strings, the first 500 of them under the allocator that makes every freed block
  inaccessible as well, and the `Parse` of `double`, `float` and `decimal` to .NET's over generated forms, the words, texts of random values, exact halfway points between two
  neighbouring values with the numbers a digit beside them, strings of up to 800 digits and `decimal` strings past its precision and its range, the first 600 under that
  allocator;
- `enum` (D12, D18, D20): a value is its number, or its place among the values where the declaration
  writes none, in the smallest of `i8`, `i16` and `i32` that holds every one, signed where a number is
  negative, as Rust stores the value of an enum without fields (section 4, an assumption there); `==`
  and `!=` compare the values, `<`, `<=`, `>` and `>=` their numbers, `.Number` widens the value to
  an `int`, `Plan.From(n)` picks the value by a switch on the numbers or makes the case `Invalid`, a
  data type every file sees, and the text of a value is a literal of its name (A4); a value named
  `From` or `Number` is the value where no call follows `Plan.From` and where `Number` follows the
  type's name (D20);
- `flags` (D13, D17, D19): a set is an `i32` that holds the bits of its names, each name's bit 1, 2, 4 and so on in
  their order or the number its declaration writes, the 31 bits below the sign at most; a declaration's names are
  counted before their numbers are read, then whether a number is a constant, then a constant's type and range, then its
  bit, a negative number being no bit (D19); a name may be `From`, `Number` or `Has`, as an enum's value may be `From`
  or `Number` (D20, a proposed reading of D19), while a call on the type by any name other than `From`, `Access.Has(x)`
  and `Access.Number(...)` among them, is `unknown-name` whatever names it declares (D19); `|`, `&` and `^` are the bit
  operations, `~` flips the bits and keeps those of the type's names (D17, assumed there), `Has(flag)` tests that the
  set holds every bit of `flag`, `.Number` is the set itself, `Access.From(n)` is the set where `n` holds no bit that no
  name has, the sign's among them, so that `From(0)` is `Access.None`, and the case `Invalid` where it holds one; the
  text of a set is its names in the order of the declaration with ` | ` between them, written in one block as an
  interpolation writes its pieces, or `None` (A13); two sets of one type are equal when their bits are, one compare of
  the two `i32`s, a set is the key of a map, hashed by its bits widened to a word, and a field of a `data` value that
  `==` compares and a map hashes, and `<`, `<=`, `>` and `>=` on two sets, a sort by a set, and `==` and `!=` on sets of
  two types or on a set and another value are `type-mismatch` (D13); a `flags` type's kind for `T.Kind` is
  `TypeKind.Enum`, since C#'s `[Flags]` type is an enum (T33);
- variables, assignments, functions with their defaults and arguments by name (D11), `mut`
  parameters given a variable (M7), and a generic function once per list of type arguments it is
  called with (T19, T27); a call in a generic function's body whose type argument holds a type
  parameter of the function inside a form of a type other than a union, on a cycle of calls among
  generic functions that gives it back to that type parameter, is `growing-type-argument` at that
  call, read on the text of every generic function that reads no type and on the calls in a loop
  over `T.Fields` of one that does, called or not, and of no copy, but for a call in an arm of a
  `match` on `T.Kind` outside any loop over `T.Fields` opened inside the nearest such arm around it; the text of a function
  that reads its type is read a second time for those calls alone where it reads `T.Fields`, and the
  chain of copies stops at a call so refused, the copies before it reporting what else their bodies
  hold; on the text, `f.Type` of such a loop is a type of its own, no type parameter of the function,
  and `f.Get(value)` a value of that type, so that a type argument that holds it beside a type
  parameter of the function, written or inferred, grows by that parameter, `Map<f.Type, T>` and
  `Pair<f.Type, T>` for `T`, the second as `Pair(f.Get(x), x)` gives it, and one that holds it with none takes no part (T34);
- a generic function that reads its type with `T.Kind` and `T.Fields`, and one that passes its type parameter to
  such a function, as a copy for each list of type arguments a call gives it, checked and emitted as
  a function of its own, `ShowKind<int>`: the copy's body is a copy of the function's syntax in which
  every node is new (`Syntax/SyntaxCopy.cs`), so that the model holds each copy's types apart, with
  the type parameter's name bound to the type argument and `T.Kind` a constant of `TypeKind`; a
  `match` on it reads the one arm that takes the copy's kind, and the emitter emits that arm alone;
  a loop over `T.Fields` is unrolled in a copy into a pass for each field of the primary constructor
  of the `data` type it binds (D14), in order, each a copy of the loop's body in which
  `f.Get(value)` reads `(value).Field`, with `f.Name` a constant `string` and `f.Type` the field's
  type, as a type argument too, so that a copy made with it reads the field's type, `f.HasDefault` and
  `f.InConstructor` constants of the type `bool`, and `f.Default` a node of the pass (`DefaultRead`) that
  the emitter fills with the default the declaration writes, as it fills an argument a call leaves out
  (D11), or `unknown-name` for a field without one; a pass's copy holds no code that the two constants
  exclude, a block of an `if` gone from it, a side of a conditional an `ExcludedSide` and the right side of
  `&&` or `||` left out (`Decided`), and the emitter
  emits the passes in order with no loop; `kind-not-read` names the path of fields that led to its
  type, `Order.Source`, where a pass made the copy; `T.Make(f => ...)` in a copy that binds a
  `data` type becomes one call of its primary constructor, with an argument for each field in order,
  each a copy of the lambda's body read as a pass of such a loop reads its body, and checked and
  emitted as that call, a type with no fields giving its value; `f.Has<A>()` and `f.Is<A>()` are constants of the
  pass, a `match` on one of which is checked and emitted as one on `T.Kind`, by its one arm, and
  `T.Fields.Count(f => ...)` a constant of the copy, for which the condition is checked once for each field and not
  emitted, one that the build does not know then being `not supported`; an attribute's type is resolved once every `data` type of
  the program is (D25), and its value, the construction that `[DataId("email", 3)]` writes, is checked with the default values of the fields, as one of them, and
  then what each `DataId` of a type says (D26); `f.Attribute<A>()` becomes an `AttributeRead` in a pass, which the emitter makes from that construction or as
  `null`, and the checker keeps what it knows of it and of a `?.`, a `??` and a comparison with `null` on it (`Checker.Attributes.cs`); a variable, a parameter, a loop's
  variable, a binding of a `match` arm or a lambda's parameter named like a type parameter of the function around it, one that
  holds a constant among them (T35), is `redeclared` (V9), so that `T.Kind`, `T.Fields` and `T.Make` read the type a copy binds;
  no such function is checked where no call makes a copy, and a generic function that calls one for a
  type of its own is checked as any generic function (T33);
- `Binary.Write(value)` and `Binary.Read<T>(bytes)` (H15), which `std/` writes as such generic code: a program that names `Binary`, `BinaryError` or
  `BinaryKind` is checked and emitted with that part of `std/` after its own text, on the lines it has there, its other names those of a folder that
  no project has (`Semantics/NumberedForm.cs`), and `std/` itself is checked without it; an error in a copy of one of its functions stands at the
  call of the program that led to the copy; a type without a numbered form is found before that, by the walk of `SameBuild`'s types (H14, `LacksForm`), and the copy's code
  is not read then;
- a type parameter that holds a constant of an integer type, `bool`, `char` or an `enum`, `const int N` or `const Mode M`,
  with its default, `const Mode M = Mode.Plain`: a call writes the constant among its type arguments, a literal,
  `Buffer<64>()` and `Shift<-1>()`, or an `enum`'s value by name, `Say<Mode.Loud>`, or leaves out one with a default, and
  the function is read as one that reads its type, a copy for each list of type arguments and constants, `Say<Mode.Loud>`,
  in which the parameter's name is a constant of its type and a call passes it on by that name, to a parameter of its type
  or of an integer type it widens to (T35, T8);
- `const assert(condition, text)`, checked while the program compiles and emitting nothing: its condition and the holes of its
  text read literals, constants and the operators on them, `T.Kind`, `f.Name`, `f.HasDefault`, `f.InConstructor` and constant type arguments; a generic function that
  holds one is read as one that reads its type, and each copy checks it, a false one stopping the build at the call that made the
  outermost copy with the text, a hole naming a type parameter giving the name of the copy's type; outside a generic function it is
  checked once where it stands (T37);
- a case of a function's result with a condition, `void | Taken when (V.Fields.Count(f => f.Has<UniqueAttribute>()) > 0) Put<V>(V row)`:
  the condition is evaluated as that of a `const assert` is, once for each list of the type arguments it reads, where a call's result is
  made, which then has the case or does not; the function is read as one that reads its type, and in generic code, whose own type
  parameters decide the condition, the call has the case until the copies of that code are checked (O12);
- `V.FieldType<KeyAttribute>`, the type of the one field of `V` with the attribute, in a signature, in a body and as the type of a field,
  `data Ref<V>(V.FieldType<KeyAttribute> Key)`: a type parameter of its own until a type argument is put in for `V`, so that nothing is inferred
  through it; a type argument with no such field, with two or with one whose type needs itself is an error where the type is written or
  made, and a function that names such a type with its own type parameter is read as one that reads its type (T33); a `static` method of a
  generic `data` type, whose call finds the type's type arguments or names them, `Ref.To<User>(7)` (T19, D16); and
  `Table.Uses.Count(t => ...)`, a constant over the types that the fields of the file's `data` types write with the generic `data` type
  `Table`, each once (T33);
- the arithmetic and the comparisons of chapter 3, which in a test build raise `overflow` where a
  value leaves its type (T5) and `divide-by-zero` (T14, T25) and wrap in a release build (T4), the
  operators on bits and the shifts (T22, T28), and the conversions written as calls (T10, T20); on a
  `float` and a `double` IEEE 754's operations, as C# has them, by zero `/` giving an infinity or NaN
  and `%` NaN, NaN equal to nothing (T18, T25), an integer widened into them (T23), and a conversion
  into an integer type that drops the fraction and, where it loses the value, raises `overflow` in a
  test build and saturates in a release build, NaN to 0 (T26);
- `decimal` (T2) as two 64-bit words, the runtime's (above), 16 bytes: its literals as
  System.Decimal's bits, `+ - * / %` and the comparisons through the runtime, which raise
  `overflow` where a result leaves the range and `divide-by-zero` in every build (T30, T25), unary
  `-` turning the sign, a zero's too (T30), `==` by the value, also on a field (D3), an integer
  widened into it (T23), a conversion into an integer type as from a `double`, and the conversions
  between it and `float` and `double`, NaN, an infinity and a value beyond its range raising
  `overflow` in every build (T26);
- the time types (T13, T24, T29): a `duration` and a `timestamp` as the `i64` of their nanoseconds,
  a `longduration` and a `longtimestamp` as the `i128`, 16 bytes aligned to 16; their literals, `+`
  and `-` as the checker types them and the unary `-` of a duration, which raise `overflow` where a
  result leaves its type's range in every build (T31), the comparisons, `==` also on a field (D3), a
  narrow value widened beside or into the wide pair (T29), a conversion between the two widths, which
  raises `overflow` in every build where the value does not fit (T31), and their text (A12, A16);
- a time of a count (T38), `duration.FromSeconds(n)` and its siblings and `timestamp.FromUnixSeconds(n)`
  and `timestamp.FromUnixMilliseconds(n)`: a `long` count multiplied, a `double` one split at its point,
  its whole units multiplied and its fraction rounded to the nearest nanosecond, ties to even, with the
  error of the fraction's product (LLVM's `fma`) deciding a product rounded onto a half, but for a count
  of nanoseconds, which is rounded whole, since a tie of its fraction, split off, would go to the even
  fraction, 3.5 to 3, where ties to even give 4 (every other unit is an even count of nanoseconds, so
  its whole units keep the parity the fraction's rounding picked), each raising `overflow` in every
  build where the time leaves the range, NaN and an infinity among them;
- the count of a duration (T39): `d.TotalSeconds` and its siblings, one for each unit of `duration.FromX`,
  the nanoseconds converted to a `double` and divided by the unit's, and `d.WholeNanoseconds`, the `i64`
  itself; a `longduration`'s 128 bits are rounded to the nearest `double` of 64-bit conversions, the
  magnitude shifted until it fits 64 bits with bit 0 set where the shift dropped a bit that is not zero,
  so that no target needs the runtime library's `__floattidf`; `d / 1ms` and `long(d)` stay `type-mismatch`, with a help line
  that names the members (the diagnostic's own help line, which N9's call sets too);
- the bits of a number (T41): `d.Bits` and `double.FromBits(n)`, and a `float`'s, one `bitcast` each, and
  a `decimal`'s, its two words split into the four `uint` of `DecimalBits` and joined again, `Invalid`
  where the scale is over 28 or `Flags` has a bit that is neither the scale's nor the sign's;
- the upper half of a product (T42), `ulong.MultiplyHigh(a, b)` and `long.MultiplyHigh(a, b)`: the product of the two
  widened to an `i128`, moved down by 64 bits, which LLVM makes one multiplication of on x86-64 and on 64-bit Arm, with no
  call of its runtime library, and behind a barrier where a side is a secret;
- the functions of mathematics on a number type (T43 to T45), `int.Max(a, b)`, `double.Sqrt(x)`: one table names each with its
  types and its parameters (`MathFunction.All`, and `MathForms` in `math.kz`, which `MathTests` compares row by row). What LLVM
  has an operation for is that operation, `llvm.smax`, `llvm.ctpop`, `llvm.rint` or `llvm.maximum` among them, which is an
  instruction or, for a rounding and a fused multiply-add on x86-64's baseline, a call of the C library's exact function; the rest
  is code of `std/std.kz`, `MathSin` for `double.Sin`, and `DecimalRound` of the runtime. What raises, raises in the program at
  the line of the call: `overflow` of `Abs`, `Pow` and `GreatestCommonDivisor` in a test build, `invalid-input` in both, by the
  runtime's `ClampRefused` and `MathRefused`, which say what was wrong. A `float`
  goes through the function of a `double` and is rounded once. The library's functions stand in the runtime's text, and a program
  that calls none of them holds none;
- a whole number read from a list of bytes (X17), `long.FromLittleEndian(row, at)` and `FromBigEndian`:
  one test of the place against the list's count, `index-out-of-range` past it and below 0 in every
  build, and one load, whose bytes `llvm.bswap` turns round for the highest first;
- a reading of the monotonic clock, an `instant` (T36), as the `i64` of its nanoseconds: the difference
  of two readings a `duration`, a reading plus or less a narrow duration a reading, each raising
  `overflow` in every build where it leaves the range, the comparisons, a field, a map's key and its
  text, a duration's (S25);
- `if`, `while`, `for` over a range, which raises `reversed-range-at-run-time` (C8), `break`,
  `continue` and `return` (chapter 10), a block of its own (C13), `loop` and its `break v`, whose value goes into a slot of the
  loop's type before the jump lets go of the body's temporaries and variables, as an arm's value goes into a
  `match`'s, a `break v` out of a guarded block being `not supported` (C11), a `break` or a `continue` with a
  label, which leaves the loops inside the one it names as a `return` leaves them (C12), and `throw` of a value (O6);
- `data` types and their values, made with defaults and arguments by name (D1, D2, D8, D11), their fields (D14), `with` (D5), an assignment into a path, its value first (M4), each `mut` member of a list or a map at the end of one, `Add`, `Clear`, `Remove`, `list[i] =
  value` and `map[key] = value` (M5, M9), each of them, a `mut` method of a `data` type and an assignment past an item of a list, `ps[0].X = 7` and `rows[0][1] = 9`, whose positions run once from the left, of an assignment after its value and of a call before its
  arguments, and whose way is walked after both, of a call in the instance that stood on it before its arguments, a list and a block that another value holds copied first (section 4), a value of a derived type where its base is required (D6, D7), `==` field by field, a
  `float` or a `double` field as C#'s `Equals` compares it, NaN equal to NaN (D3), and never equal across types (D3, D15), and their text, a generic type's under the name its declaration gives (A3), or the `Text()` its body declares (A5); the methods of a body, each a
  function of the module whose first parameter is the value, the place of the variable or the path that holds it for a `mut` method, as Rust passes `&mut self`, and the value itself for another, borrowed as an argument is, as Rust's `&self` borrows it (D16, M5, M7): one
  read from an item of a list is kept by its list, so that a `mut` argument of the call that changes the list is `changed-while-held` (M7), and the place of a `mut` receiver inside an instance's block is kept by the read of that instance, whose count holds the block to
  the end of the statement (K2), so that a method that replaces the field holding the instance writes into a block still alive; what code reads through a `mut` parameter, `this` of a `mut` method among them, names a place of its caller's, which a call can replace through
  the instance that holds it, so a read of one given to a call that runs code of the program, to a property or to a hole a method makes text takes a count until the call or the hole gave its value, a string to the end of the statement, and so does the block of a value
  that holds itself in which the place of a `mut` receiver or a `mut` argument stands, taken once the call's arguments ran (M7, D16, issue K888); where the call's code can reach an instance, each block, list and map on the way to such a place is held so and marked by a bit
  of its count, which a read that keeps the value tests, so that a copy made while the call runs is one of its own (M3, issue K891): a program is emitted without marks and tests first, and once more with them where that emission found a type that a call would mark and a
  read keeps or a change that keeps the length writes. Such a change copies a block with more than one holder only where one beside its variable is no call, which the bits of the mark count (`HeldByOthers`; M3, issue K1202). In every program a read of a part through an
  instance, `w.Units.Count` or an item, lets go of the way to the part as soon as it holds the part (`EmitPart`, and `KeptRead` in `compiler/kz/kept.kz`), and an expression whose value holds nothing it read, a call, an interpolation and one of a type without a count, lets
  go of the lists, maps, builders and values it read of the fields of instances, of a `mut` parameter and of `this` of a `mut` method (`LetGoOfReads`, `ReadsLetGo`), since a list held to the end of a loop or a `match` is copied by the first write in it (M3, issue K1211);
  what an expression that gives an address read and made, a list whose `Pointer` was read among it, stays held to the end of the statement, where a part of a larger value that keeps the address is read too (`HoldForAddress` in both), and where a branch gives the address
  on to the statement around it: the branch leaves it in a place of the function that says whether it holds a value, which the statement's end empties, and a branch whose value can hold no address makes no such place (`Outlive` in both; R15, issue K1281). What an address
  that a use of a keyword gives an expression slot leads into goes so from the slot's variable to the statement of the use, or around it (J5, issue K1287). A call of a `mut` method on a field of an instance counts the instance where an argument gives its variable another
  one or where a `mut` parameter names it and code runs, and one that takes as `mut` the variable, the list or the map its receiver stands in after `?.` is `changed-while-held` for a copied type too, since no copy stands for a value the method writes into (`Held.Holder`
  and `Held.Place` in `Checker.Reads.cs`, `HolderKept` and `HeldRead.Place` in `compiler/kz/held.kz`; D16, M7, issue K1282). A member that changes a list, a map, a builder or a hasher in a field of an instance takes that instance before its arguments too, and counts it
  only where an argument, or an index on the way, runs code that can give its place another one, for a `mut` variable in the C# compiler any code that names it (`MayBeReplaced` in `Emitter.Places.cs`, `InstanceMoves` and `OwnerTaken` in `compiler/kz/places.kz`; D16, issue
  K1304). What an argument reads of the list or the map takes a count beside a `mut` method on an item or an entry, which may be the one it read, so that the C# compiler's call copies the block of a list or a map that an argument reads whole (M3), and stage 1 says `not
  supported` to such an argument. A value read by the name of a `mut` parameter, or by a path from one, takes a count where code of the program runs while the expression still uses it, and none elsewhere (`HeldCopy`, `RunsBeside` in `compiler/kz/held.kz`; issue K1288), and
  an append takes that count over, so that the text still grows in its block (`EmitAppendInPlace`, `AppendParts`). An expression in which no code of the program runs takes no count of what it reads on its way, since nothing gives such a place another value before the last
  of its reads, as nothing changes what Rust borrows (`Borrows` in `Emitter.Marks.cs`, `CanBorrow` in `compiler/kz/kept.kz`): a closed list of forms, names, fields, items, entries whose key is a number, a text or a name of an enum, counts, a text's bytes, the operators of
  numbers, texts and flags, and tests for `null`, whose value takes one count where it holds one. Where code of the program runs, a statement leaves an item to a list that stands in a variable of the function, since a change of that list beside it is `changed-while-held`
  (M7), and counts an item of any other list (`ItemStays` in `compiler/kz/kept.kz`; issue K1417). A call whose place lies in a `T?` of a `data` value with no block between the two writes that place down in the list its heap keeps of the open handles (`std.PlaceKept`,
  `Emitter.Steps.cs`, `compiler/kz/steps.kz`), and an assignment that can set such a place to `null` asks the list: where a call works in the place, the assignment writes the tag alone, and the last of the calls lets go of the value that stayed (D16, N5, issue K1203); the
  program is emitted with both only where the types of the two meet, and the `T?` of a type held by an address has a tag beside the address there. A new value as the receiver, a construction or the result of a call, is a temporary of its statement (K7); a `mut` method on
  a value of a map meets the map's nullable read first, which is `nullable-unchecked` (N2); the fields of a body, after the primary constructor's in the value, each computed by its initializer, a function of the module whose one parameter is the value being made,
  borrowed, whose fields above it are set, at each construction, `T.Make` among them, and again at each `with`, whose copy lets go of the values a block's slots of the body held (D16), one without `pub` read inside its type alone (F9), and one without `mut` assigned by
  nothing else, its value changed by no `mut` method, `mut` argument, write of an item or output of an `asm` either *(assumed)*; a body in a relation of inheritance (D16, section 4): the value of a derived type holds each type's fields of the primary constructor and of
  the body together, the base's first, and a construction computes the derived type's fields of the body first and each base's after, in a class's order; a `virtual` method called on a block of a type from which a type that overrides it derives is a helper that branches
  on the number of the type the block holds to the nearest override, as Rust matches an enum, and the block's text and a `with` on it branch the same way, the `with`'s copy keeping the type the block holds and computing that type's fields of the body again; a `virtual`
  method of a type that derives from none and from which none derives is called as any method of the type, which nothing overrides, and an `override` in any type without a base overrides nothing, `override-without-virtual`, as in a class without a base (D16, K7); a method
  of a generic `data` type is a function of the module for each list of type arguments of the values it is called on, `Pair<int, string>.Left`, as a generic function is, so that one no call reaches is checked and not emitted (D16, T19), and one with type parameters of its
  own a function for each list of those too, `Pair<int, string>.Fold<bool>` (section 4);
- classes (chapter 7): an instance is the address of its block, as Rust's `Rc<T>` is the address of its `RcBox` (section 3): the count of the references that hold it, where
  a `weak` reference can point at its class the count of the weak ones, one for all the strong ones together, then the fields in their order (K1), so that a program without
  `weak` pays for no weak count, the classes of one line of bases counting as one, and the instances of one generic class too *(assumed)*; construction with defaults and
  arguments by name, each count at one, the defaults of the class's body in one function of the module per class, which each construction calls with the instance and a trace
  names by the class, so that a default which builds its own class recurses when it runs and is built once (K7); a field read through an instance, and by its name inside a
  method, and an assignment into a `mut` field of an instance, its value first, then the instance, then the field, which lets go of its old value (K2, K9, M4); each `mut`
  member of a list, a map or a hasher held by a field of an instance, and an item or an entry written into one (M4, M5, M9); an assignment and a `mut` method on a path that
  goes on in a `data` value such a field holds, `b.P.X = 7`, or past an item that is an instance, `xs[0].A = 2`, the instance held to the end of a call whose code can take
  it out of its list (K2, M4, M5); a method, a function of the module whose first parameter is the instance, `this`, borrowed from the caller as a parameter is (K7), and one
  with type parameters of its own a function for each list of type arguments the program calls it with, `Box.Same<int>`, called directly and in no table (section 4, T19), a
  message of an actor among them, whose functions that run it, copy it and let go of it are made for each list too (U1, U4), and whose copies are read apart for `call-loop`
  where it reads its type (U56, T33); a read of a property, `b.Count` or `Count` inside its class, the call of its method, whose result is a temporary of its statement, as a
  call's is (K7); the text of an instance, which its `Text()` gives (A5), or at a `throw` where its class has none the text of the instance's own class, or its name where
  that class's chain declares none, both read off the table where a class derives from its type (O7); a class some class derives from (K6), whose reference is two words, the
  address of the instance's block and the table of the instance's class, as Rust lays out `Rc<dyn Trait>`, while the reference to a class nothing derives from, a derived one
  among them, stays the address alone, and no block holds a table; the table, one constant per class, holds the release of an instance, the release of its weak count, null
  where its block holds none, its `==` and its hash where it compares by content, the table of its base, null for a class with none, then its `virtual` methods, the base's
  first, each `override` in the slot of the method it overrides, and the address of its table for each interface it names that its base does not name (K7); a call of a
  `virtual` method through a reference that holds a table calls the slot of the instance's class, and every other call is direct; a method of a class with a base or a
  derived class takes `this` as that pair, and an instance given where its base is expected takes the table of its class; the construction of a derived class in both forms,
  the base's arguments computed from the parameters before a field is stored (K10, K11, K16, K17); a `T?` of a class, the address alone, its `null` the address 0, as Rust
  lays out `Option<Rc<T>>`, and of a class some class derives from the pair, its `null` the address 0 with no table, as Rust lays out `Option<Rc<dyn Trait>>` (N1); and a
  `weak T?`, the address alone too, and the two words of the pair where its class has derived classes, which holds the instance's weak count, as Rust's `Weak<T>` holds its
  `RcBox`, in a field, an item of a list, a variable, a parameter and a result, and whose read gives a `T?`: `null` once the strong count is 0, and else one more strong
  count, a temporary held to the end of its statement, or of its condition in an `if` or a `while`, as `Weak::upgrade` gives one (R3); `==` on two instances, by the fields
  an `equal by` names, in its order, where the class has the clause (K5, K8, K15), else by their addresses where a field is `mut` or its type reaches a `weak` reference
  (K4), and else field by field as a `data` value compares (K4, D3), in a function per class that gives true for one address before it reads a field; and through references
  that hold a table, false where the two tables differ, as D15 says of `data` values, and else that function of the instance's class, from its slot, as a map's key of such a
  type is hashed by its class's slot (K13); a value of an interface (K6), the pair of the address of the instance's block and its class's table for the interface, as Rust
  lays out `Rc<dyn Trait>`, its `null` the address 0 with no table (N1): that table, one constant per class and interface, holds the class's release, the release of its weak
  count, its `==` and its hash where `==` or a key reads them through the interface, the class's own table where the class has a base or a derived class, else null, then a
  slot for each method of the interface in its order, the class's method, or for a class with a base or a derived class a function that makes the pair `this` is from the
  address; an instance given where an interface is expected takes that table, a constant where its static type is a class nothing derives from, and else read from the table
  the reference holds, in the slot of the interface; a call through an interface calls its slot with the address, the text of such a value is its `Text()` through its slot
  (A10), or at a `throw` where the interface declares none the text of the instance's own class, or its name where that class's chain declares none, the class found by
  comparing the table with each implementing class's table for the interface (O7), and `==` and a key compare and hash it as through a reference that holds a table (K13); an
  arm of a class over a value of an interface or of a class some class derives from tests the class of the instance (C4, O5, K6): a comparison of the table for the interface
  with the arm's class's where that class has no base and no derived class, else of the table of the instance's class, read from the table for the interface, with the arm's
  class's where nothing derives from it, and else a walk from it through the tables of its bases, and the arm's name holds the address, or the pair where something derives
  from the arm's class; an arm of an interface or of a base class over a union some of whose cases implement it or derive from it takes those cases by the tag alone, with no
  test of the class, and its name holds the instance converted to the arm's type, as where the interface or the base is expected (C4), an arm of a base `data` type and an
  arm of a postfix `else` the same way; an arm of an interface over a case that is another interface compares the instance's table for that interface with the one of each
  class of the program that implements both, and its name holds the pair of the address and that class's table for the arm's interface (C4, O5); a `match` over a `closed`
  type whose arms take each of its direct descendants tests them as any arms of classes, of `data` types or of actors, and after the last arm nothing runs, since the checker
  refuses a value of the `closed` type itself, and an `else` after a call whose arms take a `closed` case so leaves the function with it no more (K21); the methods of an
  `impl` block of a `closed` interface fill its class's table for the interface as the class's own methods would, and an arm of an interface that extends a `closed` one
  tests the instance as an arm of an interface over another interface does (K21). The counting is below;
- actors (chapter 19), on the one thread the runtime runs, as tokio's `current_thread` runtime runs its tasks ("What the emitter does not emit" names what of section 6 this does not build): `spawn` constructs the state as
  an instance of the actor's body is constructed, its one count at one (K1, K7), in the first block of the actor's own heap, which the runtime's `ActorHeapNew` makes and `ActorNew` fills, the actor's record in the 160
  bytes in front of it, the build's own layout, which no rule of the record names, as a string's block stands in front of its bytes, a multiple of 16 so that the state keeps the alignment of the allocator's block, as
  Rust's `ArcInner` pads its counts to what it holds, a `Vector128` field's 16 among it: the queue of many senders its messages are put on and the queue its blocks are posted on, 24 bytes each, an intrusive queue of many
  producers and one consumer (not checked at source), which a sender appends to by one atomic swap of its end and a release store of the link and which the thread that holds the actor moves into the inbox and the side
  list of the activation that waits in the message's chain, the blocks to the front of the inbox, at its take, at `Ready`, at its crash's fall and at its end, and which a child's thread moves on its supervisor, with no
  hold of it, where the child's crash escalates through the supervisor (`Fall`) or ends it as the crash's taker (`EndActor`), as the list of what holds only while one thread runs every program names that move (U35; the
  runtime's `Pushed`, `Popped`, `Moved`; section 6), the name of its type and two words the emitted code holds (U2), whether it runs, waits for its restart or ended (U19, U22), an `int`, and beside it the actor's state
  word, an `int` reached only through `AtomicInt` (R19), whose bits say whether a thread holds the actor (RUNNING), whether an entry of it stands in the run queue (QUEUED), whether a take found it held and left the entry
  to its holder (NOTIFIED), whether its constructor runs (BUILDING) and whether it ends after its current message, which the end of its supervisor sets by one atomic `or` before it acts on the actor under its hold
  (ENDING; the runtime's `EndChildren`), as tokio's task state keeps RUNNING and NOTIFIED bits (not checked at source), the block of its restart, which its supervisor's heap holds, null where it does not restart (U22),
  its supervisor, null for the top-level code (U13), its heap, the index of its slot in the runtime's table of the process (below), the size of the stack its messages run on, 2 MiB or what its `stack` clause sets (U1),
  the actor's number, the first and the last message of its inbox, the actor after it in the run queue, and the activation at the top of its stacks, the one that runs or waits, none while it is idle and none while its
  constructor runs, which runs inside `spawn` and whose defaults read neither `this` nor its methods (K7), while the state word's BUILDING marks it, so that no message starts before its `spawn` returns, the block of a
  child's crash posted while the constructor waits among them (U17, U28), and the life of the record marks it, so that a crash passed up into an actor whose constructor runs at its `spawn` goes on to its spawner (U25,
  U3). The number counts the actors of every type from 1, in the order `ActorNew` makes them, by one relaxed atomic add (U2). The reference is two words, 16 bytes, the index of the actor's slot in the runtime's table of
  the process and the actor's number, which nothing counts (section 6; the two words assumed there): a slot holds the address of the state and the number, the end of an actor clears the number from its slot and frees its
  heap whole, its first page with it, the next `spawn` takes the slot freed last again, and a call or a `send` through a reference whose number its slot no longer holds finds no actor and raises `actor-gone` at its line
  (the runtime's `Lookup`, `ActorHeap` and `Enqueue`; U6, U20); the table's pages double from 64 slots and never move (assumed in section 6), their directory made once, by the first take of a slot under the table's lock,
  in the own heap of that take's thread, the main thread's while one thread runs every program (U35), and never moved, grown or freed while the process runs, so that a lookup with no lock finds it made, since an index it
  reads was given by a take after the directory was stored (inferred). The table is taken and freed under a lock of its own and looked up with none, by three loads with acquire, the number, the state and the number again,
  against the stores with release of `SlotTake` and `SlotFree` (section 6). The words the threads share are one block the runtime's `Start` makes, or the first `spawn` where the system refused it there (`Shared`): the
  locks of the streams of `print` and of the log, of the table of slots, of the queue of the pauses and of the blocks the top-level code's wait runs, each of Rust's futex shape (`library/std/src/sys/sync/mutex/futex.rs`,
  not checked at source: a compare-exchange from 0 to 1, a spin, a swap of 2 and a sleep on the word while it holds 2, a swap of 0 and a wake where it found 2), the count of the actors and the table of every block's
  message, made there once; the lock of a stream guards its state and the writes made at once, of a `print` and of a log line that no buffer holds; two words for each of the two streams say that a line of it is written in
  part (`LineRested`), which keeps every other line out while a thread of the pool or the writer of the log lines writes with the lock let go of, and that it gave no room in time (`LineOut`). Of the state the threads
  share, these are read to hold on any number of threads, a reading that no run on more than one thread checks (inferred): the lock word (`Lock`, `LockTried`, `LockSpun`, `Unlock`), whose model in `ModelTests` takes every
  interleaving of three threads on one lock; the lock of the table of slots and its lookup with none (`SlotTake`, `SlotFree`, `SlotsUsed`, `Lookup`), whose model takes every interleaving of a lookup of each of two actors
  while a third thread frees the first's slot and takes it for the second, but for the life of the table's directory and pages; and the futex's wait and wake (`sys.LockWait`, `sys.LockWake`), the wake as Rust's
  `futex_wake` and the wait by `FUTEX_WAIT_PRIVATE`, where Rust's waits by `FUTEX_WAIT_BITSET` (`library/std/src/sys/sync/futex/unix.rs` of Rust 1.100.0, read on 2026-11-19: on Linux `futex_wait` calls `futex` with
  `libc::FUTEX_WAIT_BITSET | libc::FUTEX_PRIVATE_FLAG` and `!0u32`, "A full bitmask, to make it behave like a regular FUTEX_WAIT", and `futex_wake` with `libc::FUTEX_WAKE | libc::FUTEX_PRIVATE_FLAG` and 1, which is
  `FUTEX_WAKE_PRIVATE`). The models' moves are sequentially consistent, so that no model checks the orders of the atomic operations: they are the ones the runtime's source writes, each of which `EmitterTests` holds to one
  instruction of the IR of that order (`An_atomic_member_with_its_order_written_is_one_llvm_instruction_of_that_order_aligned_to_its_word`). These hold only while one thread runs every program (U35), each a reading of the
  code that no run on more than one thread checks (inferred): the run queue, a plain `static mut` (`Queue`, `RunOne`); the life of the table's directory and pages, each made in the own heap of the thread whose take made
  it, the main thread's (`SlotTake`, `Lookup`); the life of an actor a sender reads by a plain load after its push (`Enqueue`, `Post`); the queues of a supervisor the thread does not hold, moved where a child's crash
  escalates through it or ends it (`Moved` in `Fall` and `EndActor`); the reads that find a supervisor's children with no hold, the ENDING bit set before the child's hold, and the siblings of a crashed child held in no
  one order (`EndChildren`); the gap between a restart's take off the queue of the pauses and its hold (`PauseEnded`, `Restart`); a block for the top-level code posted with no wake, which the main thread finds at its
  wait's following turn (`Post`); the make of the words the threads share by the first `spawn`, where the system refused them at the start, with no lock (`Shared`); the log line of a block's decision, which reads the
  child's record, the return of the stack it raised on and the free of the block's message, made before the child's hold (`Decided`); and the plain stores that clear the table's slots at the end of the process
  (`EndActors`). `==` of two references compares their numbers, a reference's hash as a map's key is its number's, `this` as a value inside an actor is the reference its record holds (U2, U10), and the runtime's
  `ActorText` makes the text of a reference from its number, the name of the actor's type, `#` and its number, `Counter#1`, all three as before the end of an actor that ended (U2; assumed in section 6). A `spawn` past the
  largest `long` ends the process with `allocation-failed`, naming the bytes of the actor's record and its state (U2; assumed in section 6). The constructor and the defaults of the body run inside `spawn`, so that what
  they print comes before what the spawner prints after it (U3). A call through a reference, a `send` and a `send` of the actor's own method (U11) make a message, one block of the receiver's heap, as actix packs a message
  and the sender of its reply into one envelope: the message after it in its list, the function that runs it, the reply, none after `send`, the chain ID, 16 bytes, its deadline, at byte 48 a word that holds the heap the
  message is built in and, while the message runs, the deadline of its `within` block, the message's branch of the chain, 8 bytes, and the arguments from byte 64 on, each with a count of its own; the runtime's `Enqueue`
  stamps the chain, a new one in the top-level code, drawn from the thread's generator, and the running message's inside a message (section 6). It stamps the branch too (`Branch`, U17): 0, the first of a chain, for a
  message of the top-level code, a restart and a block of `on crash`; the running activation's for a call; for a `send` inside a message a number below 0, drawn from the thread's generator, with no word that two threads
  share; and for a statement of a `parallel` block and the block of an `attempt` a number above 0 that names its child, whose record holds the branch around the block, so that `Under` walks from the branch of a statement
  in a statement outward, and finds that a child which ended lets nothing in. The fall of such a child closes its branch before it answers the code that waits (`FallAnswering`), so that no call its block left running gets
  into an actor which that code calls after. A call that waits goes to the end of the side list of the newest activation of the actor that waits in its branch or in one around its block (`Letting`), which takes it up once
  no activation runs above it, asked once more whether its branch is open (`StillIn`), and every other message goes to the end of the inbox, a `send` of the chain among them, and wakes the actor (`Wake`): one atomic `or`
  sets QUEUED in its state word, and where the mark was clear the actor goes to the end of the run queue, so that an inbox keeps the order its messages were sent in (U5, U15, U17). The function of a method's messages,
  made at its first use and named outside the program's functions, so that a trace leaves its frame out with the runtime's, calls the method on the state, lets go of the arguments, so that a crash in that release, an
  overflow of the actor's stack among it, finds the reply still on the message and is answered `callee crashed` (U20), takes the reply off the message by the runtime's `ReplyTaken`, one atomic swap that leaves null there,
  so that of it and the crash of the waiter's actor, which unhooks the reply by the same swap, exactly one owns the reply, as tokio's `oneshot` decides between its two ends by one word (not checked at source), and where
  it owns the reply moves the result beside it and calls the runtime's `Replied`, which reads the reply's waiter, then stores the reply's word with release, then wakes the actor where the activation that waits on it is
  its top, as tokio's `oneshot` stores its value and wakes its receiver, lets go of the method's own result once the reply is set, so that no code whose fault is the actor's crash stands between the swap and `Replied`,
  and frees the message. An argument of a message or of `spawn` crosses as the type of its parameter says, where it is evaluated, before a later argument's call that waits can change what it reads, and a result crosses
  before it moves beside the reply, while the method's count of it still holds it (U12): a value that holds a block is copied deep into the receiver's heap, the actor's or, for a result, the caller's, which the reply
  names, by its type's copy function, every block it reaches copied, a string's bytes among them, which no program tells from a block shared by its count (section 6), a function value with the values its lambda captures,
  and an instance of a derived class through the copy slot of its class's table, slot 5, so that an instance held as its base arrives as its own class; a block whose count says it is held more than once, or any block in a
  call of more than one copy, where a later argument may reach it by a path that holds no count of it, is looked up in the memo of the call's session, which the copies of all its arguments share and a result has of its
  own, so that two paths to one block, in one argument or in two, arrive as two paths to one copy, and once the call's last copy is made each `weak` reference in its copies points at the copy of its target where they
  hold that target, and is null otherwise, with its weak count taken there, so that the call reads each copy after its last, or makes it in the place its callee reads, a restart's kept arguments and a message a crash
  copies among them, and a `weak` reference an argument holds in its own bytes, a `weak T?` or a field of a plain `data` value, is pointed too. The session is zero from the function's start, begun at the call where it
  makes more than one copy, and ended by the region's end, or a jump out of it, where a case a later argument propagates left the call before its last copy (section 6). `copy` before an argument of any other call copies
  the same way, the copy a temporary the call reads and its statement lets go of. The copy walks a work list and never recurses ("The runtime"). `ActorTests` pins a chain of a million links copied, 10,000 references
  to one instance arriving as references to one copy, a weak parent link pointing at the copy, a `weak` reference an argument holds in its own bytes pointing at its copy at a restart and in a message a crash copies, and
  the allocations equal to the frees; the line `actor-crossing-fenced` of `ListTests` a field's list copied before a later argument's wait replaces it, the memo, the weak fix-up, a result copied from a field, and two
  arguments of one message that reach one instance arriving as one copy across a later argument's wait whose chain crosses a result; the cases `corpus/actors/copy-two-arguments.kz`, `copy-two-at-call.kz`,
  `copy-weak-across-arguments.kz`, `copy-weak-argument.kz` and `copy-weak-at-call.kz` the memo of a call, `copy-left-to-right.kz` the order, `copy-memo-keeps-block.kz` a block the memo holds living to the call's last copy
  and `copy-left-early.kz` a call left before it, whose copies the call had not read yet are let go of (`ActorTests`, by the count of blocks, and, issue K569, by the count and by the order of the frees for a construction,
  a plain call and a function value's call, and by the count alone for a parameter written `move`, whose slot takes its copy); and `corpus/actors/copy-derived.kz` an instance of a derived class held as its base. The copy
  of a map whose keys reach a class instance is the copy of its block's bytes, with its source's hash and keys, each key and each value copied in its slot, and then each entry placed again under its copied key's hash, by
  identity or by content as the key's class compares, by the helper a lookup past the bound rehashes with, once the run's work list is empty, since a key's hash reads the fields of the instances it reaches and a copy the
  memo gave can still wait there to be filled (`CopyAfter`; section 6); it compares no two keys, placing its entries again allocates nothing (`MapRehashMark`, `MapRehashPlace`), and it runs no program code, since a key's
  hash is the one the map's type takes, built from the fields its class compares. `corpus/actors/copy-map-instance-keys.kz` sends maps keyed by instances that compare by identity and by content, one of whose keys the memo
  gives before its fields are filled, and finds each copied key in the receiver's map, at a message, after `move` at a message, which copies the moved map into the receiver's heap by the same copy, and after `copy` at a
  plain call. A `move` before an argument of a call that crosses nothing copies nothing and, of a value whose place it empties, changes no count (U12): a variable's value leaves its place, which is stored null, or a
  string of no block, the count it held going to the parameter written `move` the argument fills, which its function owns and lets go of where it leaves, a lambda's too where the type of the function value called writes
  `move` there, whose call hands the argument over as a direct call does (issue K587); the item of a loop that takes its list leaves its place in the list the same way where the place has an empty value, an address or a
  string, an item of another type staying there, counted once more, and so does an item that crosses with no word where the count of its list says that another value than the loop and the variable it names holds the list,
  which is a value (M3, issue K999), and the release of a list of an item type such a loop takes, read from every unit's model before the first helper is built, tests each item for null, so that the list lets go of every
  item it still holds and of no moved one; a value of another type, inline, a fat class reference or a function value, is counted once more. A place a `move` names is let go of through a test for null, at its scope's end
  and where an assignment replaces it, as rustc keeps a drop flag, and a message's function lets go of no argument of a parameter written `move`, which the method owns. A `move` into a message or a `spawn` copies the
  value into the receiver's heap, in the call's session, as an argument with no word crosses, a function value with a copy of its lambda's environment, and lets go of the moved value, which frees it (section 6). A
  function value whose parameter is not written `move` where its type writes it, and a loop that takes a list of `weak` references, are the emitter's `not supported`. `ActorTests` pins a moved instance whose copy the
  receiver changes and keeps, a moved lambda whose environment the receiver's heap holds, a `move` into an actor that copies into its heap and frees the original where `copy` frees nothing, and the allocations equal to
  the frees on a branch, in a loop that takes its list, after a reassignment and through a parameter written `move`; the line `actor-move-fenced` of `ListTests` a branch, a loop that takes its list, a variable moved and
  assigned again in a loop, and a parameter written `move` left by a `return` or moved on; and the calls of a function value whose type writes `move` at a parameter, given a new value, a moved variable, a loop's item, an
  inline `data` value, a copy, the first of two copies and a lambda that moves its parameter on, and left by an argument after the `move`, `ActorTests` by the count of blocks and the line `value-move-fenced` of
  `ListTests` under the fence (issue K587). A call that waits (U4), wherever it stands, passes a reply in its own frame, the one-shot slot of section 6, an `int` word, the activation that waits on it and the result, whose
  waiter the runtime's `ReplyWaiter` stores before `Enqueue` queues the message, so that whoever answers finds it, and its file and line to the runtime's `Wait`, which loads the word with acquire: in the top-level code it
  runs the first actor of the run queue ("The runtime"), in a loop until the word is set, as tokio's `block_on` runs its queue until its future is ready, so that a call behind any count of messages takes the stack of one,
  and ends the process with `deadlock` at the call's line where the queue is empty, no restart's pause runs and the word is not set (U18, U42), or at the line of a call that an actor's start keeps out where one closes the
  loop, a place `Enqueue` stores in that call's reply (U22, U52), the first place's in source order where more than one closes it (`KeptSorted`), with a line `kept out at <file>:<n>` for each further place under the error
  line, a place with the count of its calls where more than one, at most 10 such lines and then `... and K more` (`KeptLines`, `DeadlockKept`), and with `call-timeout` there once its deadline passes (U36); inside a
  message it parks the activation, switching to the thread's side until the word is set or a timer of the thread, the timers kept in the order of their deadlines, wakes it at its deadline (U37, U38), on one thread the
  timer storing the clock of its turn in a call's reply with no answer, so that a result set after that turn is `call-timeout` at the wait (`Fire`; U36, U38), and the scheduler drops a message whose deadline passed before
  it starts it, its reply's word set to 4 (`ActorTests`). `ModelTests` explores every interleaving of two and three threads over a transcription of the state word's protocol and the reply's into C#, as loom explores a
  Rust test's (not checked at source), each move naming the runtime's function it transcribes, which a test holds to `runtime/common/runtime.kz`, and finds no lost wake, no two owners of a reply, no two threads holding
  one actor and no message while its constructor runs, and with the deadlines no lost wake of a drop or of a timer and no reply read or kept among the timers once its frame was gone, and each of these in a model broken
  so; `EmitterTests` holds the orders of the atomic operations in the IR, which one thread does not show;
- unions (D9), whose tag is the number of the case's type in the program, as wide as the largest
  number among the cases needs (section 5), a data type's number that of its name, as the IR names it, so
  that a built-in type the runtime's files see as one symbol and a program's as another, `IoError` or `ExitError`,
  has one number, and a union the runtime gives, as `CommandOutput` does (S18), holds the tags the program reads, their text, the text of the case's value
  (A4), `==` on a field of one, by the case and its value (D3), a call whose result is one, kept
  whole (O4) or used where its success is required, with its other cases passed on to the caller
  (O1, O2), a success case without a value (O10), `match` with arms of a type, of a value and
  `else` (C4, C9, O8), `else v` among them, whose name holds the cases no arm before it took, the payload of the one case left or a
  union of the cases left made by the tag, with a count of its own in a `match` and the count of the call's result in a postfix `else`
  (C9, O5; issue K706), postfix `else` after a call (O5) and after a loop over a file's lines (S16), and `throw` of a data value and the bare
  `throw` of an arm of `else`, which throws the case that reached it (O7);
- named unions (D22 to D24), laid out as the union of their cases is, a case's tag the number of its type, so that a
  value of a case goes in and a passed-on case goes into a named union that a union lists by the same conversion as into a
  union written with `|`, a named union being one case of a union that lists it, whose payload is the named union's value,
  and a `match` on its arm's value reaching its cases; its text and `==` those of its case (A4, D3); a method of its body a
  function whose first parameter is the union's value, `this`, called as a method of a `data` body is (D16); and a
  `T?` of one that union with `null` beside it, the named union one case there;
- nullable types (N1): `T?` is the union `T | null`, laid out as every union is, its `null` a case of no size, `{}` in the IR, whose value is `zeroinitializer` and
  whose text is `null` (A4), and a `T?` of a list or of a data type laid out as a block is the address alone, its `null` an address no value of `T` has, 1 for a
  list, whose value without items is the address 0, and 0 for a block (section 4), a `T?` of a function type the function value's pair, its `null` the pair whose
  code address is 0, as Rust lays out `Option<fn()>` (section 4, assumed: that address as the niche, as Rust's), and a `T?` of a union that union with `null` among
  its cases, each case's tag the number of its type, so that the two share their room where their tags have one width (section 4); a read of a variable or a field
  the checker found known not null is the value of the case `T`, and `&x` on such a variable, and a `mut` member of a list or a map on such a variable or on such a
  field at the end of a path, reach the place of that value in the variable's or the field's room, the place itself where the address is the value, and of a
  nullable union the union's own room where its tag and the nullable form's have one width; where they differ, such a place is `not supported`, since the room
  holds the nullable form's tag (N3, R10, M5); `x == null` and `x != null` compare the tag, or the address with the `null` of its type (N3); `==` with a nullable
  side is `false` for one `null` and `true` for two, `!=` the reverse, and both compare the values otherwise (N10); `a ?? b` runs `b` only where `a` is null, and a
  chain of `?.` and `?[` reads each member and item only where the value before it is not null, the index of `?[` among it, each a value of its own that takes a
  count of what it read, and of a `weak` item its read (N4, N5, R3); a call there runs with its arguments only where the value before it is not null, on that
  value's case, and one that changes its receiver tests the place the chain names, a variable, a path of fields, an item of a list or an entry of a map, without a
  count of its value, and changes it where it is, a block other values hold copied first, as `Add` copies it (N5, M3); a path of fields through the chain's value,
  `cfg?.Items.Add(1)`, is the field's place in the value without its `null`, and in a test's branch that knows the value not null the same call writes that place
  (N3, N5, M5); a `T?` of a type parameter that a nullable type fills is that type, as `Substitute` flattens a union (N11);
- lists (M9): `List<T>()`, `List<T>(capacity)`, whose block a helper that serves every type makes with that room, `Bytes()` and the type `Bytes`, the second name of `List<byte>`, which a
  message names so (section 4), `Add`, `Count`, `list[i]`, which raises `index-out-of-range` for an index below 0 or at `Count` or beyond (T14), `list[i] = value` on a `mut` variable or
  parameter or on a path of data fields from one, which runs the value, then the index, raises `index-out-of-range` there, copies a block another value holds first and lets go of the item it
  writes over (section 4), `==` and `!=` on two lists of one type, by their counts and their items in order, each pair by `==`, a `double` or a `float` item by IEEE's `==`, so that NaN is
  unequal to NaN there and in the lists among the items, as Rust's `Vec` compares (section 4), an item of a nullable type as `==` compares two nullable values, `null` equal to `null` alone
  (N10), a `double?` or a `float?` one's value by IEEE's `==` (section 4; for the other nullable types an assumption there), while a list in a `data` value that `==` compares or in a key
  compares such items and values as C#'s `Equals`, NaN equal to NaN (section 4), `list[a..<b]` and `list[a..b]`, a new list of a copy of those items, which raises `reversed-range-at-run-time`
  for ends in the wrong order and then `index-out-of-range` for a start below 0 or an end past the count (section 4), `list[a..]`, `list[..<b]` and `list[..b]`, whose open end is the count or
  0, a query over a list, whose `where` reads its condition once for each item, in order (section 4), and which gives a new list of the items it kept (Q2), `for` over a list, which goes over
  the list as it stands at the loop's start (C6), their text (A4), and lists of every type the emitter lays out, in variables, parameters, fields, unions and lists; an `Add` past the largest `int`
  of items ends the program with `allocation-failed` and the bytes of its items after the `Add` (M9); `Clear`, which lets go of the items and keeps the room, or of the block where another
  value holds it (M9, M3); `IndexOf(item)` and `IndexOf(value)` of a run, an `int?`, which compare items as `==` compares two items of a list, a list of one-byte items through the standard
  library's `Find`, as a string, a list of 64 bytes or more of an integer type of 2, 4 or 8 bytes or of `char`s through its `FindShort`, `FindInt` and `FindLong`, 16 bytes at a time with the
  vectors of SSE2 or of 64-bit Arm (R18), and a run of other items at each position in turn, as Rust's `windows`; `Contains(item)`, a `bool`, whether `IndexOf(item)`'s search finds a position
  (X14); `AddRange(collection)`, which reads its argument first and holds it with a count of its own while the list makes room for all of its items at once, as Rust's `extend_from_slice`, so
  that `xs.AddRange(xs)` appends in the block's room, or grows the block, where only the list and the argument hold it, as Rust's `extend_from_within`, else copies it, and appends the items
  as they were (section 12, assumed); `Reverse()`, which swaps the items in place and copies a block another value holds first (X9, M3); `Insert(index, item)` and `RemoveAt(index)` (X11),
  which read the index before the list is copied or grows and raise `index-out-of-range` outside it, `Insert` holding its item before the list moves, as `Add` does, and move the items after
  the index by a memmove, as Rust's `Vec::insert` and `Vec::remove`, `RemoveAt` giving the item it takes out and keeping the room; `AddLittleEndian(value)` and `AddBigEndian(value)` of a list
  of bytes (X17), which read the number first, make room for its bytes at once, as a `TextBuilder` does for a text's, copying a block another value holds first, and write them by one store;
  and `Sort()`, `SortUnstable()` and `SortBy(keySelector)` (X8), which copy such a block first too and move the items in place, ordered as `<` orders them, a `double` or a `float` as C#'s
  `CompareTo`, NaN first, and `null` first, each sort as Rust 1.82's: up to 20 items by insertion; `Sort` past them by driftsort, which keeps equal items in their order: runs found and
  reversed where they fall, merged in the order of powersort, and what lies between them sorted by a stable quicksort, or eagerly by the small sort up to 64 items, through a scratch of every
  item up to 8,000,000 bytes of them and of half the items past that, from 4096 bytes on the stack where it fits them, but for strings, of which more than 20 are sorted by pairs of a head and
  a position (issue K1348: the 7 bytes behind those all of them have alike and the count of the bytes left there, up to 8, as one number, made by `std.TextHeads`; the pairs sorted by ipnsort,
  the strings written over them in their order, and those of one head that go on behind it sorted again, up to 16 times, then by comparing them as `SortUnstable` does, with no second block);
  `SortUnstable` past them by ipnsort without a buffer: a list that is one run left or reversed, any other split by a branchless partition around a recursive pseudo-median, the items equal to
  a pivot split off, a heapsort past twice the base-2 logarithm of the count in splits, and up to 32 items a sorting network for items of up to 8 bytes or a merge of two sorted halves for
  wider ones; and `SortBy` the key of each item made once, in order, kept with the item's position in a pair, a position of 4 bytes where that makes the pair smaller, the pairs sorted by
  ipnsort and the items moved where they say, as Rust's `sort_by_cached_key` but for a narrow item, and but for more than 20 items of 4, 8 or 16 bytes whose keys are integers of up to 64
  bits, `char`s, enums or `duration`s and lie less far apart than the list has items, which are counted and not compared (issue K1349: `std.KeySpan` finds the lowest and the highest key, and
  whether the keys stand in order already; `std.PlacedByKey` puts each item where the count of the lower keys says, in a block behind the counts), and but for string keys, which stand in the
  front half of one block, 16 bytes each, with a pair of 16 for each behind them, the key's first bytes and its position, sorted as `Sort` sorts strings (issue K1352: `std.KeyHeads` makes the
  pairs, `std.HeadsTied` finds the runs of equal heads, `std.PlacesByBits` puts a long run of equal keys in the order of its positions, and `std.HeadsToTexts` makes a run ready for a sort by
  whole keys), the list held by a count of its own while the keys are made, so that a key which changes it through an instance whose field holds it leaves its change standing and the sort of
  the list it read is dropped (X8, section 12), as C#'s `List.Sort` does where a comparer assigns the field another list (.NET 10's `List<T>.Sort`, run 2026-11-03), every key made over the
  items of the list as it was read (X8, assumed), the field read after the keys and written with the sort the one of the instance read before them, which that read holds to the end of its
  statement, as C# evaluates a call's receiver once (X8, assumed), the list counted as changed where the field holds another one than it read, whatever items that one holds (X8, section 12),
  at one count for each call. Three forms are not Rust's and measured faster on the same results: an item of 8 or 16 bytes made of parts is moved as one integer, a pair whose key `<` orders
  as an integer of 64 bits or fewer is compared as one integer of the key above the position, and an item no wider than its pair, or its string key and its pair, is read where the pair names
  it and written into the pairs' own block, which is then copied over the list's, with no read that waits for the one before it as Rust's swaps do (issue K1344). A scratch or a block of pairs
  the system refuses ends the program with `allocation-failed` (M9); `SortTests` holds `Sort` and `SortUnstable` to .NET's `OrderBy` over 300 generated lists of each of five item types,
  `int`, `byte`, `double`, `string` and `int?`, the unstable sort of `double` items with `-0` read as `0`, and `SortBy` of the `int` lists by an `int`, a `string`, a `double`, a `ulong`, a
  `byte`, an enum and a `duration` key, the first 50 under the allocator that makes every freed block inaccessible as well; over 65 lists of `double` items of eight shapes, runs that rise and
  that fall among them, of up to 64,000 items and one of 1,100,000, and over lists of `decimal` items whose equal values print apart; and the quicksorts of both sorts to lists McIlroy's
  adversary built against their pivots, which reach the heapsort and the driftsort they fall back on;
- the queries of chapter 24 (`Emit/Emitter.QueryForms.cs`), as the loops the parser wrote, in the function
  they stand in: a row goes through every clause before the row after it is read, so that nothing is made
  on the way. `order by` and `group by` need every row first and keep the names that the clauses after
  them read in lists of their own, `order by` sorting the positions of the rows by their keys and, where
  a `take` alone bounds what is read, no more of them than that (one string key by its first bytes and one
  whole number by counting, as `SortBy` does, straight from the list of the keys, issue K1355); `join` reads its second source into a map
  in front of the loop, and `group by` and `distinct` tell rows apart by a map as well. The source is held
  with a count of its own while it is read, so that a change a clause makes to the list stands and the
  query reads the rows as they were (Q1), and a `for` over a query runs its body in the query's own loop, but
  for one over a parallel view, whose list is made first.
  A list or a string in front of the loop that is read for the last time goes on with the count it has;
- the builder of text (X15): a `TextBuilder` laid out as a `Bytes`, the address of a list's block of bytes,
  which holds UTF-8 alone, as Rust's `String` holds a `Vec<u8>`, so that its count, its copy in meaning (M3), its
  `mut` parameter, its field and its message are those of a `Bytes`; `TextBuilder()` takes no block, and
  `TextBuilder(capacity)` one with that room where it is more than 0, `TextBuilder(value)` the block of the text, as `s.Bytes`
  takes it (T15), and of a negative capacity or count the runtime's `NegativeCount` writes `index-out-of-range` with the
  parameter's name and the value on the line under its error line (X15); `Append(value, repeatCount)` and `Insert(index, value,
  count)` write the bytes of the character or the text that many times with the standard library's `CopyRepeated`, and
  `AppendJoin` the text the helper of `string.Join` makes first; `Capacity` is the room of the block, read by the standard
  library's `ListRoom` and set by its `BytesRoom`, a block with exactly that room and a copy of the bytes, after a room under
  the count is refused, and `EnsureCapacity` sets it so where the room is less; `Append`, `AppendLine` and `Insert` measure
  and write the value's text with the one measure and writer of an interpolation's block, an integer's digits
  written in the builder's bytes by the runtime's `WriteDigits` with no text made of them, and the bytes of a `char`
  copied from four bytes of the function's own room, where the standard library's `Utf8` put them, after a room the
  standard library's `ListHasRoomFor` finds in line or `ListReserve` makes out of line, a copy of a block other
  values hold or a block grown as a list's `AddRange` grows it; `Insert` and `Remove` move the bytes after their
  position with one `memmove`, after the cut is checked as `Substring`'s is (X2), and `Remove` of 0 bytes
  copies nothing; `Replace` the standard library's `Replace` of a string, and with a start and a count its
  `ReplaceWithin`, after the part is checked as `Substring`'s is, whose new block the builder takes;
  `Clear` a list's `Clear`; `ToString()` a string that takes a count of the builder's block, as
  `string.FromUtf8` takes one, with no check, and `ToString(startIndex, length)` that string's `Substring`; and
  `tb.Bytes` the builder's block as a `Bytes`, `tb.Chars` its characters, read as a string's are (T16), and a
  builder's kind for `T.Kind` `TypeKind.List`, the kind of its layout (T33);
- list literals (M11): `[1, 2, 3]` and `[]`, read as a call of one function `List<T> Of<T>(T a, T b, T c)`, so that the list
  type where one stands, a parameter's among them, reaches the items as a parameter's type reaches a call's literals and
  lambdas, and where none stands the items infer `T` as T27 infers it (section 4), the items of a literal of literals alone in
  a parameter `List<T>` of a generic call counting as literal arguments of `T`, so that `Pair(1L, [1])` with `Pair<T>(T a,
  List<T> b)` makes `T` a `long` as `Pick(1, 2L)` does (section 4, assumed), a comma after the last item accepted;
  the items run in order, each counted and a temporary of the region before the list holds it, and then one
  block takes all of them, as Rust's `vec!` makes one, a block the system refuses ending the program with `allocation-failed`
  (M9), and `[]` takes no block;
- maps (M9): `Map<K, V>()`, which takes no block, `Map<K, V>(capacity)`, whose block has the slots that many entries need with no growth, as the map and the
  two lists that keep the rows of a `join`'s second source have them for one entry of each row, the map in 1 MiB of entries at most (Q3), `map[key]`, a value
  of its own of the type `V?`, and of the type `V` where `V` is nullable (section 4), null for a missing key, `map[key] = value`, which runs the value before
  the key (M4) and over a key the map holds writes the value, letting go of the one before and of the key given, `Count`, `ContainsKey(key)`, `Remove(key)`,
  which takes the entry out, lets go of its key and gives its value, moved out of the block, and `Clear()`, which lets go of every entry and keeps the slots,
  or of the block where another value holds it (section 4), `for e in map` and `for key, value in map`, which hold the block the map had when the loop
  started and borrow each key and value from it, in the order of its slots (section 4), `e` a value of the built-in `data` type `Entry<K, V>` of the two,
  laid out as every `data` value of its fields is, borrowed as an item of a list is, with its text and its `==` (section 4), and made by `Entry(key, value)`
  and copied by `with` as every `data` value (section 4), their text, `[key: value, ...]` in the order of the map's slots and `[]` without entries (A6, M10),
  and maps of every key the checker takes and every value the emitter lays out, in variables, parameters, fields, unions, lists and maps. A map is the
  address of a block, null for a map that never took one (`Clear` and a `Remove` of the last entry leave an empty map that holds its block): the count of the
  values that hold it, 8 bytes, the count of its entries and the number of its slots, a power of two from 8, 4 bytes each, the two keys of its hash, 8 bytes
  each, and the number of slots a key can still take before the block grows, 4 bytes, the hash it takes, 4 bytes, 0 for the fast hash and 1 for SipHash-1-3,
  and whether an insert's probe passed the bound, 4 bytes, padded to 48 bytes, then a control byte for each slot, padded to a multiple of 16 bytes, then the
  slots, each the hash of its key, 8 bytes, the key and the value, laid out as a `data` value of the three, for a key of a kind whose hash can read more than
  one word (a string, a time of 128 bits, a `data` value, a list, a union, an instance that does not compare by identity: by its content, K4, or by the
  fields it names, K5, a value of an interface, K6, hashed as its instance's class hashes), as .NET's `Dictionary` keeps each entry's hash code, and the key
  and the value alone for a key of one word (an integer, a `bool`, a `char`, an enum's value, a time of 64 bits, a `double`, a `float`, an instance that
  compares by identity, hashed by its address), whose growth hashes every key again, as `hashbrown`'s buckets keep no hash; the emitter's `KeepsHash` is the
  one definition of the split (the bytes `allocation-failed` names follow the layout, whose speed goes before them; issue 21, item 14: without the hash a
  `Map<int, int>` of 1,000,000 entries took its `Remove`s in half the time, while maps keyed by a `data` value of two strings and by a list of 4 `int`s grew
  31% to 36% slower; a program sees the layout only in the bytes `allocation-failed` names for a map's block (M9), 192 for the first block of a `Map<long,
  long>` and 320 for that of a `Map<string, long>`). A key's hash is taken over its bytes, a string's UTF-8 bytes and any other key widened to 64 bits, a
  time's 16 bytes, a `double`'s 8 bytes and a `float`'s widened to a `double`, with every NaN as the one NaN of the bits `0x7FF8000000000000` and -0.0 as
  0.0, as .NET's `double.GetHashCode` folds them, since such a key compares as C#'s `double.Equals`, NaN equal to NaN and -0.0 to 0.0 (section 4); a key that
  is a list, a `data` value or a union, of every type the checker takes as a key (section 4), is hashed over 64-bit words, each item's own hash for a list, a
  union's tag and its case's hash, the `null` of a nullable key, a union of its type and `null`, by its tag alone, a `data` type laid out as a block its
  type's number and each field's hash, as Rust's derived `Hash` feeds each field to one hasher, and compared by `==` (D3), lists by their counts and items,
  their `double` and `float` items, and the values of their `double?` and `float?` items, as C#'s `Equals` compares them and hashed as a `double` key is
  (section 4). The hash is the fast hash, foldhash 0.2.0's `fast::FixedState` with its folded multiply from the two halves of the product of 128 bits
  (`FoldHash`, and `FoldWord` and `FoldEnd` for words, as `FoldHasher`'s `write`, `write_u64` and `finish`), until one insert's lookup of its key passes more
  than 512 slots of groups without a slot of 255 (`MapEmpty` counts them, past a removed entry's slot it takes up to the group that ends the lookup); the
  insert then moves every entry, one time, into a block of its slots under SipHash-1-3 with the block's keys, the hash Rust's `HashMap` takes by default
  (`MapSwitched` and the emitted `switch` helper, which hashes each key again and frees the old block), and the map stays on SipHash-1-3, as .NET's
  `Dictionary` switches to its randomized comparer one time (section 4). An insert whose slot is more than 256 slots along its probe grows a map of more than
  1024 slots that is more than half full, as Rust's map of 1.35 did past 128 slots, since the walk of another map gives the keys by their places in this one
  (issue 82). A lookup of a key, a read's, `ContainsKey`'s or a write's (`FindEntry`), that passes 65 groups without a slot of 255, more than 512 slots, in
  a block on the fast hash that no loop over a map and no text of a map holds (`MapWalk` counts those loops in the block's bytes 44 to 47, one more where a
  loop starts and one less where it ends, at its end, a `break`, a `return` or a case propagated out of its body, a call of a `mut` method with its place in
  an entry so to the end of its statement (issue K1208), and the text of a map so while it walks the block, since a class's `Text()` it calls can look a key
  up in a map that holds the block), marks the block as on SipHash-1-3 (`MapLongLookup`), moves the entries within the block as hashbrown's `rehash_in_place`
  moves them, each by its key's hash under the block's keys, which the emitted `rehash` helper takes from the key for each entry it places, as hashbrown
  calls its hasher for a slot, and writes into the entry where the map keeps the hash (`MapRehashMark`, `MapRehashPlace`, an entry whose bytes are no
  multiple of 8 changed byte by byte), then looks the key up again (section 4; the bound and the lookups of `m[k] = v` and `Remove` assumed there; the loop,
  and the text of a map assumed there). Past the bound the lookup hands its probe to a helper out of line (`far`, `noinline` and `cold`) with the block, the
  key and its hash alone, and gives what it gives: the test, the rehash and the second lookup, or, where the block does not rehash, the probe again from the
  hash's first group with no bound, which passes again the groups the lookup passed. The lookup so does not call itself, hands the call none of its loop's
  values and stays small enough for the optimiser to inline where it is called. An insert's own lookup so passes the bound before its search of a free slot
  can, which leaves the move into a new block to the search of a free slot in a block that grew, or in the copy of a block a loop over a map holds: the
  loop's own count of the block makes it shared, so that an insert inside the loop copies it first (M3) and moves the copy, which counts no loop (`MapCopy`),
  while the block the loop walks stays as it was. A key that is an instance is hashed by its address where `==` compares the addresses, and else, laid out as
  a `data` value is, by the hashes of the fields `==` compares (K4, K5, K12). The control bytes are those of Rust's `HashMap` (`hashbrown`'s SwissTable): 255
  for a slot that held no entry since the block was made or cleared, 128 for one whose entry was removed, else 7 bits of its entry's hash, bits 56 to 62; a
  lookup reads the control bytes of a group of 8 slots as one word and compares the key only where a byte matches, as `hashbrown`'s generic groups do, from
  the group the hash's low bits give, then each group one group further on than the stride before, and ends at a group with a slot of 255; a key added takes
  the first slot of 255 or 128 in its probe. `Remove` marks its slot 255 where the slot's group of 8 still holds a 255, which ends every probe that reaches
  the group, else 128, which a probe passes, as `hashbrown`'s `erase` does, and takes the slot at its offset in the copy, where the block was shared, since
  the copy holds the block's bytes (`MapCopy`); `Clear` marks every slot 255. The search of a slot for a key added and the test of a group for a slot of 255
  read a group's 8 control bytes as one word too. The walk of a loop, of a map's text and of a block that grows reads 64 slots at a time, those with an entry
  as the bits of one number, and takes the lowest first (`MapFull`), where `hashbrown`'s `RawIterRange` takes 16 with vectors and 8 without: groups that
  short end at another count of entries each, which the processor guesses wrong. A map grows to twice its slots where an entry would fill more than seven
  eighths of them, the slots marked 128 counted, `hashbrown`'s load factor, and is built again at its size, without those slots, where its entries fill at
  most half of them, as `hashbrown`'s `reserve_rehash` does; a write, a `Remove` and a `Clear` of a map another value holds copy the block first, or for
  `Clear` let go of it (M3), as a list's `Add` and `Clear` do. The keys of the hash come from the system's `Random` for each thread, at its first map, and
  each new map takes the first key plus one, as Rust's `RandomState` takes them, so that the order of a switched map's entries differs between runs, where a
  map on the fast hash gives one order in every run of one build (M10), and a block takes its keys with it; the Linux runtime's `Random` takes them as Rust's
  standard library takes the seed of a `HashMap` (`library/std/src/sys/pal/unix/rand.rs`, checked at the tag 1.82.0): `getrandom` with `GRND_INSECURE`,
  `GRND_NONBLOCK` where the kernel refuses that flag with `EINVAL`, for the rest of the thread, where Rust's holds for the rest of the process, the call made
  again for the bytes left and where `EINTR` interrupted it, and `/dev/urandom`, opened with `O_CLOEXEC` at its first read and kept open, where the system
  refuses `getrandom` with `ENOSYS` or `EPERM`, the thread keeping to the file from then on, or where the pool is not ready, `EAGAIN`; the two flags and the
  descriptor are `thread static mut`s where Rust keeps `AtomicBool`s and a `OnceLock`, each thread finding the kernel's answer and opening the file for
  itself, since an atomic view takes the address of its word (R19) and the runtime's code takes the address of no static (R10, R13) (assumed: each thread's
  own, as the `rand` crate's `ThreadRng` is one per thread, not checked at source). Where Rust panics, with any other error of `getrandom`, an open or a read
  of the file that fails or a file that ends first, `Random` gives false and the first write into the thread's first map ends the program with
  `random-failed` before it takes a block (M9). The Windows runtime's `Random` calls `ProcessPrng` of `bcryptprimitives.dll`, as Rust 1.82's
  `library/std/src/sys/pal/windows/rand.rs` does, a call Microsoft documents as always returning `TRUE` (M9); the library names no import library, so the
  runtime loads it by `LoadLibraryExA` from the system's directory alone (`LOAD_LIBRARY_SEARCH_SYSTEM32`, 2048) and finds the call by `GetProcAddress`, as
  Go's runtime loads it, and gives false, so `random-failed`, where either is missing, on a system older than Windows 8 or Windows Server 2008 R2, the floor
  Microsoft's page of the call names (section 4, an assumption there). The result of `GetProcAddress` is a nullable C function type, `(extern "C" (byte*,
  ulong) => int)?`, whose `null` is the address 0 (R17), called once a test knows it not null (N3). `ListTests` holds the end with the host's `Random` edited
  to give false, and on Linux the keys read from `/dev/urandom` where each `getrandom` is a system call the kernel refuses with `ENOSYS`, with a file that is
  not there as its control, which ends with `random-failed`. Held only by reading: `GRND_INSECURE` and the turn to `GRND_NONBLOCK`, `EPERM`, `EAGAIN`,
  `EINTR`, the descriptor kept open and read again, the other errors of `getrandom` and a read of the file that fails, which no test makes the system give,
  and on Windows a library or a call the runtime does not find. A block the system refuses ends the program with `allocation-failed` and the bytes the
  allocator was asked for, the block's counts and keys among them, as a list's growth does (M9);
- files and sockets (chapter 13), in a build for Linux: each call of `File`, `Directory`, `TcpListener`
  and `TcpStream`, the second form of `TcpStream.Connect`, each of a file's and a stream's `Read`, `Fill`, `Consume`, `Seek`, `Write` and `Close`, each of a
  stream's `SetReadTimeout` and `SetWriteTimeout` and of a listener's `SetAcceptTimeout`, whose `duration?` reaches the runtime as its nanoseconds and whether it is
  not `null`, each of a stream's `ShutdownWrite` and `SetNoDelay`, and each of a listener's
  `Accept` and `Close` calls the Linux runtime's function (above), and a result below 0 makes the
  case `IoError`, its kind and number from `ErrorKind` (`SocketErrorKind` for a stream's read and write and a listener's `Accept`) and `ErrorCode` and its path the call's first,
  whose text is the words of its kind and its path, the system's number after the words of `Other` (S1); a `File`, a `TcpListener` and a `TcpStream` are the address of a block of 80 bytes, the last 16 the two links of the list of the handles of its heap (`std.HandleListed`),
  the count of the values that hold it, the descriptor, a listener's port, which `l.Port` reads, the path or the address, which a stream from `Accept` takes from its listener (S9), and the buffer its reads and a file's lines are read through with the position and the count of its bytes and the word of its lock (S3, S16), and the word of the calls in
  flight on it, counted as a list's block is and closed at zero where no `Close` marked it, the error of that close ignored, the buffer
  freed with the block; each `Read`, `Fill`, `Consume`, `Seek`, `Write`, `ShutdownWrite`, setter, `Accept` and pull of a line is a call in flight, which a
  compare-and-swap adds 2 to the word for after the call's arguments and before it reads the descriptor and an atomic subtraction
  takes off at its end, and `Close` sets the word's mark, 1, by a compare-and-swap, so that every later call through any holder, a
  second `Close` among them, finds it and gets the system's error of a descriptor that is not open, 9, with no system call, and the
  descriptor is released by the `Close` where no call is in flight, the error of that close given, and else by the last call out,
  which ignores it, a socket's `Close` with calls in flight adding a count of its own with its mark, shutting the socket down by the
  runtime's `ShutdownSocket` and then giving that count back, so that the last call out releases the descriptor only after the
  shutdown, and a stream's read and write and a listener's `Accept` that end in a failure, or a read in no byte, on a marked handle
  give that error too (S5, S9); a handle that crosses into an actor, by `copy.File`, is a new block in the receiver's heap that takes the
  descriptor, the path and the bytes its buffer holds, on the list of that heap's handles, and the sender's block keeps the mark and no
  descriptor (`HandleMoved`; U12), so that no heap but one closes a descriptor; `s.Split()` makes two such blocks, the reader's with the stream's
  own descriptor and bytes, the writer's with a second descriptor, by `F_DUPFD_CLOEXEC` on Linux and `WSADuplicateSocketW` on Windows, and marks the stream
  (`StreamSplit`; S9), and the runtime's table of sockets says of each descriptor which half it is, so that the end of the writer's shuts the
  writes down; a wait of an actor whose end was asked for ends where it waits for a socket (`WaitEnds`, `MessageStops`; U13), and a stream's
  read and a listener's `Accept` ask that at their start (`InputStarts`), which on several threads finds the mark that the end sets before it
  waits for the actor (`Asked`);
  `Read` makes the room for `max` more bytes as an `Add` makes it, copying a block another value
  holds, before it reads (S3), and under the lock takes the bytes the buffer holds first, at most `max`, with no system call; where it
  holds none, a `max` of 8192 or more, and one of 0, lets the lock go and is read straight into the list, and a smaller one fills the
  buffer, made at the first such read, with one read of 8192 bytes, the lock held while it waits, and takes at most `max` of them, the
  buffer left as it was where the read failed; the whole read is a call in flight, the fill's read and the straight one each given the
  closed handle's error where a `Close` woke them on a socket, and a fill that finds the mark when its read returns keeps none of the
  rest in the buffer (S3, S5, S9); `Fill` takes, under the lock, every byte the buffer holds with no system call, its position
  left where it is, and where it holds none fills it as such a read does and takes all that read gave, the room in the list made for
  the bytes it appends, and a fill that finds the mark keeps none of them; `Consume` raises `index-out-of-range` for an `n` below 0
  before it enters and for one past the bytes the buffer holds under the lock, and else moves the position by `n` (S24);
  `Seek` raises `index-out-of-range` for an offset below 0 before it enters, and under the lock calls the runtime's `Seek`, the
  system's `lseek` from the start, whose failure leaves the buffer as it was and whose success sets its position and count to 0 (S27);
  the `Write` of a file `File.OpenOrCreate` or `File.CreateNew` opened, which the bit 2 of the word at the block's 12th byte says, first moves the position
  back over the bytes the buffer holds that no read took, under the lock, by the runtime's
  `SeekBack`, the system's `lseek` from where it stands, and empties the buffer, or keeps it where the system cannot seek, any other `Write` making no such
  call (S30); `File.OpenOrCreate` is the runtime's `OpenOrCreateFile` and `File.CreateNew` its `CreateNewFile`; `FlushToDisk` of a file its `FlushFile` and of a directory its
  `FlushDirectory` (S31); `SetLength` makes the same move back as such a `Write` and is the runtime's `SetFileLength`, both under one hold of
  the lock, which moves a position behind the new end to it (S33); and `Lock` and `TryLock` are `FileLocked` of `runtime/common/`, which keeps in the bit 1 of the word at the block's 12th byte, a listener's port in a
  listener, whether the handle has the lock, tries it by the target's `LockAttempt` and, for `Lock`, sleeps among the timers between two
  attempts (S32);
  `for line in f.Lines()` holds the file while it runs and pulls a line a round
  through a helper that takes the file's lock, a compare-and-swap from 0 to 1 and else Rust's futex wait, makes the buffer of 8192
  bytes at the first pull, reads it again where every byte of it was taken, looks for the next `\n` with `std/`'s `Find` and gathers
  the bytes up to it in a list of bytes, whose block the line's string takes over, without the `\n` and a `\r` in front of it; a line
  that is not UTF-8 by `Utf8Invalid` makes the case `InvalidUtf8`, a failed read the case `IoError`, which the arms of the loop's `else`
  take as a call's or which leave the function (S16); and `File.ReadAll` makes room for the size `fstat` names for the open
  file, no more than the largest `int` of items, as Rust's `fs::read` reserves it, then reads into the
  room the list has, else 8192 bytes more, no more than the largest `int` of items leaves, while a read
  gives bytes; a list full at that size, or that holds the largest `int` of items, reads one byte more,
  none being the end of the file, and one added after room for it, which past the limit raises
  `allocation-failed` (S6); `File.ReadAllLines` is `std/`'s `FileReadAllLines`, which reads the file with
  `File.ReadAll`, makes its bytes a string by `string.FromUtf8`, steps over a byte order mark at the start and
  cuts a new string for each line at `\r\n`, `\n` and a lone `\r` (S29), and the emitter calls it with the
  path, as it calls `RegexNew`; and `File.Embed` is the address of a list the module holds as constant data, one for each content
  the program takes in, whose count carries the mark of a list that keywords fill, `File.EmbedText` a string's constant, and
  `Directory.Embed` a map made at the call, each value such a list, whose files `Embeds` in `Text/` reads while the program
  is checked, for the checker and the emitter both (S43, `EmbedTests`). `FileTests` pins what no case can: 200 opens of a
  file, and the files and directories the calls on a path open for themselves, under a limit of 32
  descriptors, and the same files all held, which reach the limit; a close through a copy; a read,
  a pull, a write, an `Accept` and each setter that a close through another holder meets in flight, which the IR of the program
  built puts between the call's count and its system call where the program arms it, a socket's close among them, which shuts
  the socket down and releases a listener's descriptor once its `Accept` is out, as `F_GETFD` shows; a socket's close with a call in
  flight, into whose window before the shutdown the IR puts that call's end and a new socket that listens, which does not take the
  closed socket's number and still listens after the shutdown; a client waiting in a listener's queue, which
  reads a reset after the listener's close, with an `Accept` in flight and with none; a `ShutdownWrite` through a holder of a closed stream whose number a new stream took, which
  leaves that stream's writes alone; and a closed handle whose number the system gave another file; a read
  into a list another value holds; a count and a `max` past the largest `int`; a whole file of the
  largest `int` of bytes, lowered to 20 in the library's text, one byte more, five bytes more and a
  file the system names no size for; files of 1 to 1048579 bytes read without their list grown, under
  a library that ends the process where a read would grow one, and read whole where the size the
  system names is 3 bytes short, 3 bytes long or a failure; a file whose room a system that refuses
  more than 2 mebibytes, the mapping of a piece, refuses, one of more bytes than a list holds whose room it refuses, and one
  whose room it gives; the room of the list a whole read gives,
  under a library that ends the process where an `Add` would grow one; a read and a write in
  the wrong direction; the modes under two masks; the close-on-exec flag the system shows; a directory
  created again and one under a file; the text of an error without a path; a `\r\n` split by the end of the buffer's read, a line
  longer than two reads and a last `\r` with no `\n`; a pull and a read after a close; a close in the block of a loop over its lines, which releases the
  descriptor at once, as `F_GETFD` shows, and the pull after it, the system's error 9; an assignment to the file in the block of a
  loop over its lines; and, in a build for Windows, the calls of kernel32 that a call on a file and a directory reaches, the
  closed handle's 6, the close at the last count, the table of the codes of Windows, and the calls of Winsock and of its driver
  that a call on a socket reaches, and no call of Winsock in a program that makes no socket;
- standard input (S22), in a build for Linux and for Windows: `Stdin` is a handle of the layout above that the module holds, made with the program
  and never freed or closed, its descriptor 0, its path `<stdin>`, which its `IoError` names, and the one reader that every read of
  the process goes through: `Stdin.Read` reads as a file's `Read` does, `for line in Stdin.Lines()` pulls as a loop over a file's
  lines does, and `Stdin.ReadLine()` pulls one line through the same helper, `null` where none is left, so that each goes on where
  the one before it stopped; `Stdin.ReadAll()` takes, under the lock, the bytes the buffer holds and then reads the descriptor to
  its end, with room for 8192 more bytes made before each read; each is a call in flight. A read that gives the system's error 9,
  of a descriptor 0 open for writing alone, gives the end of the input (`EndAtClosedStdin`), as Rust's `handle_ebadf` does; a
  descriptor 0 the caller closed is `/dev/null` from the start (`Standard`), which reads as empty. Where the
  read of `ReadAll` fails otherwise, the bytes it took go back to the reader's buffer from its start (`KeepRest`), made again with
  room for them where it has less, and the handle keeps that room after a handle's fields, so that the next one frees it with its
  size. Every buffer of that reader, its first fill's, its first pull's and the one `KeepRest` makes, is made and freed under the
  reader's lock in a heap of its own, the runtime's `stdinHeap`, made at its first block (`StdinAllocate`, `StdinFree`), so that it
  lives as long as the process, whichever code reads first, and the crash of that code leaves it to the reads after it (issue K771).
  Each read of the descriptor that is made with the lock held stands between the runtime's `StdinWaits`, which writes down the
  activation that waits, the reader and the list of the bytes its code gathered, and `StdinWaited`: a fall of that activation
  (`FallAnswering`, `StdinFell`) puts its read among the cut calls, whose bytes the reads after the fall take first, puts the
  gathered bytes back in front of the buffer's (`StdinKept`) and gives the lock back, and `StdinWaited` puts them back where a
  deadline cut the read (issue K857). A read, a pull, a fill or a rewind of any handle that finds its reader's lock held (`lock.reader`)
  waits for it in the runtime (`ReaderAwaited`), since the holder may itself wait parked for bytes and need the thread that asks: a
  waiter shaped as a cache's stands in a list of the process, the code parks as one that waits on a call does, or, for the top-level
  code, runs what such a wait runs (`WaitParked`), and the code that gives the lock back where some code may wait wakes every waiter
  for it (`unlock.reader`, `ReaderWoken`), each of which asks again. A read in a block of the top-level code that runs in a read of
  that code with the lock held (`stdinRoot`) gives -4104 (`ReaderLooped`) and a wait its deadline ended -4103, which the emitted code
  raises as `deadlock` and as `call-timeout` (`WaitCut`), and a fall takes the waiter out of the list (`ReaderFell`; issue K1017).
  The module declares the handle where a file of the program calls a member of `Stdin`. In a build for Windows the read of
  descriptor 0 is the runtime's `ReadHandle`, on the handle `GetStdHandle` gives, which ends a pipe whose writer closed it with 0,
  and which reads a console, one `GetConsoleMode` reads a mode of, by `ConsoleRead`: `ReadConsoleW` woken at Ctrl-Z, a Ctrl-Z that
  ends the units dropped, a read Ctrl-C ended with no unit made again, and the units put in UTF-8 by `WideCharToMultiByte`, a
  surrogate that is not one of a pair `InvalidData`, as Rust's `Stdin` reads a console there; the end of the input there is
  Windows's 6, `ERROR_INVALID_HANDLE`, a missing standard input's among them (`EndAtClosedStdin`), and no `NUL` is opened in its
  place. `StdinTests` pins what no case can: lines given on standard input and read across a
  loop, `ReadLine`, `Read` and `ReadAll`; a line that is not UTF-8; a descriptor 0 open for writing alone, and a directory, whose read fails; a
  `ReadAll` whose stream is reset after a line and more, which `python3` puts on descriptor 0, the `python3` of the image the
  `gates` job runs in, which no file pins (HAZARD #15); a closed descriptor 0, 1 or 2, which a file the program opens does not
  take; a `print` and an `eprint` whose write fails with error 9; the build for Windows of each call, its end at 6 alone and its
  read of a console; and, run on Windows alone, the lines given as text, a missing standard input, a closed one and one without
  read access, which the program sets by kernel32's calls. The suite runs every program with an empty pipe
  whose writing end is closed as its standard input (`Processes.Capture`), as chapter 0 runs a case;
- running a program (S17 to S21), in a build for Linux and for Windows: a `Command` is the block of a list of strings, the program and then three strings for each member in the order of its calls, its tag
  and its two values, which `CommandAdd` of `runtime/common/` appends through a `mut` list. A member takes over the result of the member before it in a chain, which no other value holds, and changes it in
  place, and `cmd = cmd.Arg(x)` appends to the variable itself, its members' arguments read before the first append; a command another value holds is copied by the first `Add`, as a list a write finds
  shared is (M3), so that it stays as it was (section 12). The checker holds a borrowed argument unchanged across its own call alone (M7), so in `cmd = cmd.Arg(s).Arg(Take(mut s))` each argument of a
  member before the last is counted for the statement, since an argument of a later member can give its place another block (the line `command-chain-fenced` of `ListTests`); an argument that changes the
  variable itself, `cmd = cmd.Arg(Reset(mut cmd))`, is `changed-while-held`, since a `Command` is not copied (M7, a row of `CheckerTests`), so the command the members are appended to is the one read before
  the arguments. `Output()` and `Status()` call `CommandOutput` and `CommandStatus` of the Linux file, which apply the members in their order, the later one winning, refuse a NUL byte in the program, an
  argument, any directory `Dir` was given and the environment the child gets before any call of the system, lay out the arguments, the environment and the places the program is looked up in, from the
  `PATH` the child gets (S21), which comes from the environment the program started with, as the rest of the child's environment does, so that native code that changes the program's own environment changes
  neither, in one region mapped before the `fork`, so that the child allocates nothing, move a descriptor they open below 3, which the system gives where the program's own native code closed one of its
  streams (the start opens `/dev/null` in place of one closed before it), to 3 or above, and start the child with `fork` and `execve`: the child takes back the default action of `SIGPIPE` and of `SIGXFSZ`,
  takes its three streams with `dup2`, marks every other descriptor close-on-exec with `close_range`, or, where the system refuses that call, with `fcntl` on each descriptor up to the soft limit of open
  files, changes its directory with `chdir` and tries each place in turn as `execvp` does, a directory that refuses the program passed over, and writes a failure to the program through a pipe that its
  `execve` closes, as Rust's `Command` does. `Output()` reads standard output and standard error under `poll` as they fill, each to its end, as Rust's `output()` does, so that a process the child leaves
  behind holding a pipe holds the call too, up to the bound of `Timeout(d)`; a read that fails ends the call with an `IoError` named by the program, once both pipes are closed and the child waited for,
  under its bound where it has one, whatever status the child ends with (S18), where Rust's `output()` panics; a pipe the call does not read is closed at once (S19). `Input(bytes)` appends the tag `b` and
  the input as a string, `Input(text)` the text's UTF-8 bytes so (`CommandInputText`), each byte above 127 as the two bytes of its code point, as Latin-1 reads it, since a string holds UTF-8 alone (R15);
  with it standard input is a pipe whose end the program makes non-blocking and writes under the same `poll`, in pieces decoded into a second buffer, so that neither side waits on a full pipe, as Python's
  `communicate` writes it, and closes after the last byte; a child that ends before it read the whole input leaves the rest unwritten (`EPIPE`), and `Input` beside a member `Stdin` is `InvalidInput` before
  any call of the system (S19). `Timeout(d)` appends the tag `t` and its nanoseconds; with it the call takes its bound from the start the child's report says, held at the largest `long`, polls the child's
  end beside its pipes through a descriptor `pidfd_open` gives, killing the child and giving the system's error where the system refuses it, and where the bound passes, a bound of 0 or below at the first
  look, closes the pipes unread; a child still running is killed with `SIGKILL` and the call gives `TimedOut` with the program as its path, while a child that ended gives its own status, the child's end
  deciding (S20), a last `poll` at the bound looking for that end. `Output()` and `Status()` wait for the child on every path. `Spawn()` calls `CommandSpawn`, which starts the child as they do, the
  program's three streams its default, as Rust's `spawn()` gives them, keeps the program's end of each piped stream and gives back the child's number, those ends and the deadline of its bound; `Input`
  beside `Spawn()` is `InvalidInput` before any call of the system (S19). A `ChildProcess` is a counted block of 72 bytes, as a file's handle is: its count, the handle of each piped stream or null, each a
  `File` whose path is the program, the program, and the state `ChildWait`, `ChildWaitWithOutput` and `ChildKill` read and write, the child's number, whether it was waited for, at its end or at its bound,
  the deadline and the status `waitpid` gave. Its last holder lets go of the handles, each of which closes its pipe at its own last holder (S5), and neither waits for the child nor kills it (S19). `Wait()`
  and `WaitWithOutput()` close the program's end of a piped standard input first, as Rust's `wait` drops `stdin`, and wait under the bound through the same `poll` as `Output()` (`Drive` of the Linux file),
  the pipes read with no close at their ends, since the program's `File` holds them; `WaitWithOutput()` takes the bytes a `File` read ahead (S24) first, and a read that fails ends it at once with that
  `IoError`, under a bound as without one, the pipes left open and no child waited for or killed; a wait that gives an `IoError`, that read's or `TimedOut`, gives what it gathered of each pipe, the bytes
  its `File` read ahead first, back to that `File`'s buffer, which is made again with more room than its 8 KiB where they need it, so that a later read takes them before the rest of the pipe. The wait
  never waits on a reader's lock: at each wake of its poll `Drive` tries each lock it does not hold yet through the emitter's `try.reader`, which it gets as a C function (R17), the runtime's code reaching
  the lock through none of R19's types, and which reads the bytes ahead only once it took the lock; a pipe is polled from the wake that took its lock, the next wake comes within 4 ms while another holder
  holds one, and the emitter lets go of each lock the runtime took once the bytes are taken or given back, so that `Timeout(d)` bounds the whole call and a read through the `File` on another thread waits
  for the call only while the call holds its lock (S19). Once the child ended, a lock another holder holds is tried once more at the wake that follows and then no more, its pipe left to that holder, so
  that the call gives the child's status with a bound and without one; the child's end is polled through a descriptor of its process (`pidfd_open`) with a bound or without one, so that a child with no pipe
  parks its actor in the poller to its end (S10), and where the system refuses one to a wait with no bound with `ENOSYS` the wait looks at the child (`waitid`, which leaves it to be waited for) at each
  wake while a lock is held elsewhere and waits for it after its pipes in `waitpid`, in a job of the pool of threads for blocking calls (`ChildWaited`, the job's kind 4) made once the call gave its mapping
  back, so that the thread that runs its actor stays free, while any other failure of the descriptor ends the wait with it, `Output()`'s and `Status()`'s child killed and waited for as at a bound (§12),
  and a look the system refuses ends the wait with the system's error at once, the child left to a later `Wait()` or `Kill()` and the bytes read given back, as a read that failed ends it (S19). The call is
  in flight on each pipe's `File` (S5) from before the runtime's call until it let go of the lock, so that a `Close` through another holder meanwhile leaves the descriptor open to it. The wake within 4 ms,
  each lock held until the bytes are taken or given back, the bytes ahead read under the lock, the output's lock tried before the error's, the last try after the child's end, how that end is seen with a
  bound and without one, what a refused look gives, the call in flight on each `File` and the order of the bytes given back are among S19's assumed readings. A later wait after one that waited for the
  child gives the first one's status, or `TimedOut` again, and one after a `WaitWithOutput()` whose read failed waits for the child, which that call left to a later `Wait()` or `Kill()` (S19), and `Kill()`
  sends `SIGKILL` to a child not yet waited for alone, whose number the system cannot have given away. The result is a union the runtime makes, whose tags are the program's (D9, above); `ExitError`'s text
  is `ExitErrorText` of `runtime/common/`. `Command`, `Stdio`, `ExitStatus`, `ProcessOutput`, `ExitError` and `ChildProcess` are names every file sees, so that a file's own declaration of one is
  `redeclared` (V9). A build for Windows calls the same functions of the Windows file, which apply the members as Linux's do and start the child as Rust 1.82's `std::process` does there (S21): the command
  line quotes each word by the rules of Microsoft's C runtime (`CommandLine`), a script of `cmd` runs through the system's `cmd.exe` with Rust's line for it, an argument that holds a carriage return or a
  line feed refused (`BatchLine`), a program named without a separator is looked for in the child's `PATH` where a member changed the environment, the directory of the program's file, the system's
  directory, the directory of Windows and the program's `PATH`, never in the working directory (`Resolved`), the block of the environment is sorted by name without case through `CompareStringOrdinal` while
  its names compare with case (`EnvironmentBlock`), a piped stream is a named pipe whose program's end reads or writes overlapped, `Stdio.Null` the device `NUL` and an inherited stream a copy of the
  program's own handle, and `CreateProcessW` runs under a lock of the process, so that a start beside it hands its child none of these handles (`RunCommand`). A wait waits on the child's process and on an
  event of each read or write in flight through `WaitForMultipleObjects`, under the bound (`Drive`), inside a message as a job of the pool of threads for blocking calls of the kind 4 (`JobWaited`), which
  closes the copies of the handles it was given, or its drop where it never ran; the status is the code `GetExitCodeProcess` gives, its 32 bits read as an `int`, and no signal (`ExitOf`), and a kill at the
  bound, at a cut deadline or by `Kill()` is `TerminateProcess` with the code 1. A `ChildProcess` keeps the low 32 bits of its process's handle beside the number, which is all of a handle Windows gives,
  and its last holder closes that handle (`ChildClosed`). `ChildTests` pins what no case can: a chain and `cmd = cmd.Arg(x)` built with no copy, under a runtime whose copy of a list fails; both pipes
  filled past what a pipe holds; the environment a child gets; the places a program is looked up in; the path of a start that fails, and a second `Dir` that replaces the first; a NUL byte in each string
  the child gets and in a replaced directory, and none in a variable taken away; a read of the output that fails, under a runtime whose read fails, and the call's close of both pipes, and of the input's,
  and its wait for the child after it; a lookup where the program's native code cleared its environment; the descriptors a child gets, also under a runtime whose `close_range` the system does not have; its
  standard input where the program's native code closed its own; the streams of `Status()` and those `Output()` does not read; a bound that passes, of 0 and below among them, and one that passes after a
  read of the output failed, whose `IoError` stays the call's error, as where the child ends before it; a kill at the bound that reaches the child alone, a process it started living on; two bounds, the
  later holding; a bound where the system refuses `pidfd_open`; a child that ends before its bound, the largest bound among them, and one whose pipe a process it left behind holds past the bound; every
  byte of an input and its end, an input given as a string, the rest of an input a child did not read, an input that holds the call to its bound, and `Input` beside a `Stdin` member; a spawned child's
  status for every wait, its pipes read from where the program stopped, its piped input closed by the wait, a wait with output whose read fails, `Kill()` before and after the wait, its bound under the
  wait, a child let go of whose pipe the program still reads, a copy of a child and a command spawned again, and a write through a pipe whose child ended or that the program closed; for Windows, every call
  laid out through the calls of Windows, the kill's code, the handle a child's last holder closes, the command line, a script's line and the arguments it refuses, the block of the environment, the places a
  program is looked for and the status, through the functions of the Windows file run on Linux beside stand-ins of the calls of Windows they read; and a use of a command or a child outside its members and
  a declaration of one of its names;
- the parts of a path (S35): `PathFolder`, `PathName`, `PathExtension` and `PathCombined` of `std/` cut and join its
  bytes over what the runtime of the target reads of it, the root, the drive or the share before it, the
  separator and whether a `/` separates names, on Windows the reading that `Directory.Create` and the `Dir` of a
  command take too. `ProcessTests` runs them with the reading of Windows on every machine, against what Rust's
  `Path` gives;
- the command line, the environment, the current directory, the path of the program's file and the clocks (S13 to S15, S25, S34, S36, S44), in a build for Linux and for Windows: `args` is a
  slot of `kz.main`, the list `Arguments` fills from the second argument on before the first
  statement of a top-level code that names `args`, and `Environment.Args()` the list from the first
  on at its call; a number other than 0 calls `InvalidArgument` for `args` and raises
  `invalid-argument` at the call for `Environment.Args()`. `Environment.Variable` copies its name as
  `CPath` does, a name with a NUL byte giving `NotPresent` without a call, and makes the value or the
  `EnvError` of `Variable`'s answer, whose text is the words of its kind and its name (S14);
  each read of `Environment.ProcessorCount` calls `Cores`, the count the start of a program with
  actors takes for its worker threads (S34, U35); `Environment.CurrentDirectory` is, for the parser, a call with
  no arguments, so that its cases pass on, are matched and take an `else` as those of any call, and calls the
  runtime's `CurrentDirectory`, `getcwd` on Linux and `GetCurrentDirectoryW` on Windows (S36);
  `Environment.ProcessPath()` calls `ProcessPath` in the same way, `readlink` of `/proc/self/exe` on Linux, where a path
  that ends in ` (deleted)` and that no file has is `NotFound`, and `GetModuleFileNameW` on Windows (S44);
  `timestamp.Now` calls `Now` and ends the program with `allocation-failed` of the page's 4096 bytes
  where it gives false, and `instant.Now` calls `MonotonicNow` so, `t.Elapsed` reading it after `t` (S25); and `File.Modified` is a call on a file (above) whose value is the
  nanoseconds `FileModified` read. `ProcessTests` pins what no case can: the words a process was
  given and the program's name, an argument that is not UTF-8 read by either form and by neither,
  and named by `args` only in a lambda's body or a branch that never runs,
  a variable set, empty, not set, not UTF-8 and of a name that is empty or holds `=` or a NUL byte,
  the clock against the test's, the time of a file and of a directory at both edges of a
  `timestamp`, the Windows file's `Arguments` and `Variable` run here over data laid out in place of
  the system's, the calls of Windows a build for Windows emits, and the build of `File.Modified` for
  Windows;
- the exit code (S23, F17), in a build for Linux and for Windows: `Environment.Exit(code)` and a `return` with an `int` among
  the top-level statements call the target's `Exit` with the code, on Linux the C library's `_exit`, which runs none of its
  handlers, on Windows `ExitProcess`, which takes the code's 32 bits, read through a pointer so that no conversion checks a
  negative one, and the block ends there; the code is held to `int` as anywhere an `int` is required, a narrower integer widened (T23), a wider
  one `narrowing-conversion` (T7), a `uint` `sign-mix` (T23) and a value of any other type `type-mismatch` (T1), each
  refusal at the line of the value (E1). `ProcessTests` pins what no case can, since a case that expects output ends with 0: the code
  from the top level and from a function, the low 8 bits of 256, 257 and -1 and on Windows their 32 bits, a narrower integer
  widened, a bare `return`, the lines printed before the end and none after it, the refusals, and a build for Windows of either
  form, made on any machine;
- a wait for a time (S28), in a build for Linux and for Windows: `Environment.Sleep(d)` calls the runtime's `Slept` with the nanoseconds,
  which returns at once for zero or less; inside a message the activation parks on a block of its heap shaped as a reply
  that is never set, among the thread's timers, which its header names with no message, so that a fall takes it off the
  timers and waits for no answer, and no message runs above it; the top-level code runs the loop of its wait
  on a call to the deadline (`RootLoop`), which, with nothing left to run, sleeps to the first timer or the deadline, and
  so does that wait where an actor sleeps among the timers (`Sleeping`), where it raised `deadlock` before; under a `within`
  block or the deadline of a message's chain that comes first (`WaitDeadline`; U37, U38) the sleep parks to that deadline and
  raises `call-timeout` at its line (`TimedOut`);
- a wait for a signal (S37), in a build for Linux and for Windows: `Environment.NextSignal()` calls the runtime's `SignalNext`, whose `int` is
  the number of the value of `Signal`. The first call of the process hands the target the page of the signals' counts (`SignalWords`,
  `SignalsTake`): on Linux `sigaction` puts `OnSignal` before each of the four that the program was not started to ignore, with `SA_RESTART`,
  so that a call of the system goes on, and `SA_ONSTACK`, so that it runs on no actor's stack; on Windows `SetConsoleCtrlHandler` puts
  `OnConsole` before the system's handler, which waits without end behind the events after which the system ends the process. Both call
  `SignalCame`, which works by atomic operations alone: it counts the signal and wakes the event of each thread that waited for one
  (`sys.EventSignal`, as a thread of the scheduler is woken), or answers that the system's action is to end the process. The wait stands in the
  thread's poller beside those of its sockets, on a block that a fall and the end of a supervisor take out as they take out a socket's
  (`SystemWaitLeft`, `WaitEnds`), and reads for itself whether a count moved since it began (`SignalKept`, `SignalGiven`), so that every wait
  gets a signal and a wake for another one costs a look. A thread that gets no event looks each 10 ms. The child of a `fork` gets the
  system's action back in `Forked` (`SignalsLeft`), and around the `fork` of a child process the four are held back, so that one that
  comes before the child's program starts meets that action. `SignalTests` holds what no case can: the four numbers, the second signal
  that ends the program, a `HangUp` kept once, a signal ignored from the start, two actors that both get one signal on one thread and on
  four, the child process, the child of a `fork`, the wait without an event, and, run on Windows alone, Ctrl+C and Ctrl+Break in a console
  of the program's own;
- the links and the permissions (S38, S39), in a build for Linux and for Windows: the emitter copies each path for the call, as for
  `File.Delete`, and builds the results, the enum `FileKind`, the flags type `UnixFileMode`, `string | null | IoError` and the `IoError`. The two
  types are declared in the text of the built-in types beside `Signal`, and the bits of the flags are read once, by the checker of `std/`, as
  the numbers of `Signal` are. `LinkTests` holds what no case can: the calls each function makes, a text of 4,095 bytes and one of 4,096, a
  path with a separator at its end, and 400 rounds of every call in a limit of 1 MiB of counted memory. The cases of links in the corpus make
  links on Windows too, which takes Developer Mode or an administrator there;
- the watch of a folder (S40), in a build for Linux and for Windows: `Directory.Watch(path, quiet, inside)` is the `internal` function `Watch` of the class
  `DirectoryWatcher` of `std/`, whose text holds what a watch means: which folder has which watch, the names since the last answer, and the end of a
  burst. It reaches the system through a `File` that `File.Watch` makes and through three members of it, which the checker shows to `std/` alone, as
  `SetNoDelay` of a stream; the wait of `WatchTaken` parks an actor as a read of a socket does, and the end of a supervisor cuts it (U13). A
  watcher crosses into no actor, with `move` either, as no instance of a class of `std/` that holds a handle does (`not supported`). `DirectoryWatchTests` holds what no case can: a folder renamed while it is watched, a name that is no
  UTF-8, changes the system lost, a watch it refuses, a folder that changes without a pause, 300 watchers whose descriptors come back, and links;
- a key of the terminal (S41), in a build for Linux and for Windows: `Stdin.ReadKey()` is a call in flight on the handle of standard input that
  holds the lock of its reader over the wait, as `ReadAll` does, and calls the runtime's `KeyTaken`, whose `long` is the number of the value of
  `KeyKind` in its lowest 8 bits and the character above them. `KeyKind` and `KeyPress` stand in the text of the built-in types beside
  `Signal`. On Linux the runtime reads the bytes of the terminal one at a time into the reader's buffer, so that what was typed behind the key
  stays with the terminal, and takes them out once the key is whole (`KeyRead`), so that a wait that is cut loses none; a wait for a byte
  is one of the thread's poller, as for a socket. The mode of the terminal is changed by `tcsetattr` at the start of the wait and put back at its
  end (`KeysBegin`, `KeysEnd`), at a fall of the code that waits (`StdinFell`), in `Exit`, in the handler of a fault, before the `fork` of a
  child that takes the input, and in handlers of the four signals of S37 and of `SIGTSTP`, which the first such wait sets where the system's
  action stood, and which end or stop the process by that action; after `SIGCONT` and the end of a child it is changed again while a call
  still waits. A lock with those signals held back keeps the changes apart, and a process behind another on its terminal changes none. On
  Windows the console gives keys as events in any mode (`ReadConsoleInputW`), and the wait for one is a wait of the system's pool
  (`RegisterWaitForSingleObject`) that posts to the port of the thread that waits. `TerminalTests` holds what no case can, on a
  pseudo-terminal that a program of its own makes and types into: the mode before, in and behind the wait, the signals that end and
  stop the program, `Environment.Exit` in the wait, a child that takes the input, and the screen cleared;
- whether a stream is a terminal and the screen cleared (S42), in a build for Linux and for Windows: `IsTerminal` is a call of the system at
  each read, `isatty` and `GetConsoleMode`, and `Stdout.ClearScreen()` writes `ESC [ H ESC [ 2 J` under the lock of the output where it
  is a terminal. On Windows the start of the runtime switches on the reading of a terminal's codes for a console that the output or the error
  output goes to (`CodesRead`), and `Exit` puts the mode back (`CodesLeft`);
- `advance d` in a test (Y10), in a build for Linux and for Windows: the emitted code reads the duration, raises `advance-negative` at the
  statement for one of less than zero, and calls the runtime's `Advance`, which adds it to the clock's offset `ahead`,
  refuses a sum that would move the wall clock or the monotonic clock past the range of a `long`, which the emitted code
  raises as `overflow` at the statement, and parks the test's activation among the timers to the moved clock (`Park`, which
  `Slept` parks through too), after every timer whose deadline is not later, so that the timers and the restarts' pauses
  the moved clock passed fire at the turn of `RootLoop` after it, the timers in the order of their deadlines, and the
  actors they woke run before the test goes on. `PauseClock` and the time of a crash's log line add `ahead`; the program's
  `instant.Now` and `timestamp.Now`, and so the time of a log call, add it through the runtime's `Ahead` in a build of
  `kurz test` alone, `--release` among them, while every other build reads the system's clock directly and stores nothing
  to `ahead`, a global the optimiser folds to 0 there (`EmitterTests`); `TestEnded` sets it back to 0. A socket's bound is
  a deadline among the timers, as a sleep's is (`SocketWaited`, in the item of a call on a socket that would block), which
  `advance` passes; a child process's wait waits in the poller where the scheduler hands calls (`ManyWaited`), each turn
  of it under a deadline among the timers, which `advance` passes, and `Drive` reads the bound of the child's run (S20)
  from the system's monotonic clock after each turn, so that `advance` ends a turn of the wait and does not shorten that
  bound, and elsewhere in `poll`, whose timeout `advance` does not reach;
- a call on a socket that would block (S10), in a build for Linux: every socket is opened with `SOCK_NONBLOCK` and stays so, a read, a write, an `Accept` and a connect in progress
  are tried first, and one that fails with `EAGAIN` on a socket, which `getsockopt` tells from a file or a pipe that keeps its `EAGAIN` (`Ready`), waits through the waiter that
  `Start` puts into the page of the thread at 200 (`Waiter`), `SocketWaited`. Its block, shaped as a sleep's whose word the event sets, holds the descriptor plus one at 40, the next
  wait of the same descriptor at 48 and its events at 56: the waits of a descriptor stand in one list (`WaitsOf`), and its one registration in the process's one `epoll`, with
  `EPOLLONESHOT` (`PollAdd`, `EPOLL_CTL_MOD` first and `EPOLL_CTL_ADD` where it has none), carries the descriptor as its data and the events of every wait in the list (`Interest`),
  as Tokio's `ScheduledIo` keeps the readers and the writers of one registration apart. An event ends each wait whose events it gives, or every wait at `EPOLLERR` or `EPOLLHUP`, and
  the registration is armed again for the waits left, or taken out where none is (`Polled`, `Rearm`). Inside a message the activation parks on its wait among the timers, to the bound
  that `SocketBound` reads back from the socket's `SO_RCVTIMEO` or `SO_SNDTIMEO`, so that the thread runs other actors and a fall takes the wait out of its list (`Fall`, `Unwait`),
  and the top-level code runs `RootLoop` to the event or the bound. 1 makes the call again; a bound that passed first, where `poll` with no wait finds the descriptor not ready either
  (`ReadyNow`), as Tokio's `timeout` polls its future before its timer, gives -11, `TimedOut` with the number 11, the wait taken out of its list; and a connect in progress, whose
  bound is `ConnectWithin`'s deadline, turns it into -4100, `TimedOut` with the number 0 (`Connected`). The deadline of a `within` block or of the message's chain, where it comes
  before the bound or where there is none (`WaitDeadline`; U37, U38), takes the bound's place, and a wait it ends with the descriptor not ready gives -4103 (`DeadlineCut`), which
  ends the call with nothing read or written and which the emitted code raises as `call-timeout` at the call's line once the call let go of its handles and its locks (`WaitCut`). A
  failure of `epoll_wait` but `EINTR`, which is made again, ends every wait in the poller with it, as the call's `IoError` of the system's kind and number (`Fail`, S1). While a
  registration waits (`polled`), the scheduler that has nothing to run waits in `epoll_wait` to the first timer, in whole milliseconds rounded up (`IdleWait`, `Polled`), a scheduler
  that never runs out of work reads the poller with no wait at every 61st turn, as Tokio's `event_interval` (`RunTurn`), and `RootLoop` raises no `deadlock`. The poller is made
  before the first socket (`Poller`), so that it takes the same descriptor in every run, and a child of a `fork` drops it at the fork (`Forked`, by `pthread_atfork`), since one
  `epoll` that two processes wait on gives either one's event to the other; with no poller `PollWait` sleeps the time it was asked for and gives no event, so that a child's scheduler
  waits on its timers. The offset of the event's data is the architecture's (`EpollDataAt`): 4 in x86-64's packed `struct epoll_event`, 8 in AArch64's. A thread whose page holds no
  waiter waits in `poll` (`Blocked`); a build for Windows makes its calls on a socket through Winsock, which a call on a handle and `ReadyNow` reach through the function the
  runtime's first socket stores (`SocketCall`), so that a program that makes no socket links no `ws2_32` (S11), each socket non-blocking (`FIONBIO`), and one that gives
  `WSAEWOULDBLOCK` waits through `SocketWaited` as on Linux, its registration a one-shot `IOCTL_AFD_POLL` on the socket's base handle made through the thread's own handle of the
  driver of Winsock, bound to the thread's port (`AfdOf`, `PollSubmit`), cancelled and made again where a wait widens the events (`SocketPoll`, `Cancel`), its packet read as the
  socket's events in `epoll`'s bits and its state freed at the packet of a socket that closed (`Completed`), as `mio` 1.2.6 polls a socket (section 6); `select` with no wait answers
  `ReadyNow`, a bound that passed gives -10060, `WSAETIMEDOUT` (`WaitReady`), and the lookup of a name is a job on the pool of threads for blocking calls, as on Linux (`Lookup`,
  `Looked`; S9, S10, S11). Its runtime's poller is a completion port per thread (`Port`), which a thread waits on (`PollWait`) and another wakes by a packet (`EventSignal`), an event
  being an entry of a table of the process with the port that registered it and a count, so that a signal posts one packet where the count was 0 and an arming posts one where the
  count stands (`PollAdd`); `EmitterTests` holds its calls of the system;
- the pool of threads for blocking calls (S10; issue K661), in a build for Linux and one for Windows: an opening, a read and a write of a file or a pipe, a read of standard input among them, is handed to the pool
  as a job where the thread's page holds the waiter `Start` puts in at 208 (`BlockingWaiter`), the descriptor is no socket the runtime made (`Mark`, `Socketed`), and `BlockingOffloads` says so: always inside a
  message, and for the top-level code where something else is left to run (a queued actor, a timer, a wait in the poller or on the pool, a restart's pause or a child's block), since otherwise nothing could run
  while it waits, or where a `within` block stands, so that its deadline can end the wait, or where a cut call on the descriptor still runs (`CutBefore`). Two calls on a regular file, which `fstat` or
  `GetFileType` tells at the first call and the table of the descriptors keeps to the close (`Kind`, `Slot`), are not (section 12, issue K1047): on Linux a read asks first by `preadv2` with `RWF_NOWAIT` for the
  bytes in memory (`Asking`, `ReadNow`) and is handed over where the system has not all of them, or gives 0 before the position reached the file's size, as Linux 5.9 and 5.10 can (`EndsHere`, issue K1237), the
  position moved back over a part it gave; on Windows, where `File` opens with `FILE_FLAG_OVERLAPPED` (issue K1178), a worker thread begins the read itself into a job's bytes (`ReadAsked`), takes what the system
  had, and hands a read under way to the pool, whose thread waits for its end (`AskedEnded`), while the runtime keeps the position of each such file in a table (`PlaceAt`), and a read that took a millisecond
  sends the file's reads to the pool as a write does its writes; and a worker thread makes a write itself (`OwnBegan`, `Written`), but for one after a write that took a millisecond (`LongWrite`, the slot 3),
  which the pool makes up to the first quick one, and for those of a thread that stands in, which the pool makes too (`OwnWrites`). Either is handed over where the deadline of its code passed (`OutOfTime`). A
  write leaves its number in the worker's record (`WriteBegan`, `WriteEnded`), and a thread that the first such write starts (`MonitorMain`) looks at the records each millisecond, sleeps after a hundred looks
  that found none, and marks a write it sees twice (`WriteLong`): the worker then stands as a parked one for the world and the frees, and where no worker is free one that stands in is woken or started
  (`StandIn`, `SpareMain`), one that parked in an earlier write among them where the shared queue holds an actor, a worker like the others that takes only what is its own once no more writes last than others
  stand in (`Resting`). `ModelTests` explores the word of the write with the monitor's sleep, and `ThreadsTests` holds the two outcomes, each with its red twin. A file's flush is a write there with -1 for its
  count (`FlushFile`), and a directory's, its opening and its close among it, a job of its own (`FlushDirectory`, kind 6). The lookup of a name a `Connect` or a `Bind` makes is such a job too (`Lookup`, kind 5),
  whose list of addresses a dropped job gives back. The job (`Handing`) is mapped with the call's bytes or its path at 96, the bytes copied in before a write and out after a read, so that a crash of the actor
  frees nothing a thread of the pool writes. The scheduler's side (`BlockingWaited`) arms the pool's `eventfd` in the poller, queues the job (`Submit`) and parks as a socket's wait does, its block holding -1 at
  40 and the job at 48, counted in `polled`; a thread of the pool (`PoolThread`) makes the call with the code a thread with no waiter runs (`JobRun`), puts the job among the jobs done and adds 1 to the
  `eventfd`, whose event the scheduler takes (`Polled`, `PoolDrain`): each job's wait ends with 1, or the job is given back where its actor fell (`Fall`, `JobDropped`, which closes the descriptor an opening
  gave). The wait parks to the deadline of a `within` block or of the message's chain (`WaitDeadline`), and a wait that deadline ends unhooks the job from its block, so that the pool's call runs on and its end
  is dropped as a fall's is, and gives -4103 (`DeadlineCut`), which the emitted code raises as `call-timeout` (`WaitCut`). A cut read or write stands in the pool's list of cut calls (`CutListed`), and a call on
  its descriptor after it waits in its thread of the pool for its end (`Behind`, `JobEnded`), a read taking the bytes the cut read took, so that a write lands after the cut one (issue 39), the cut calls of one
  descriptor in the order in which they asked the system, by the number each takes right before its call, and a read that took bytes of a cut one by that read's number and the place of those bytes in it
  (`Numbered`; issue K1024); a close takes the descriptor's cut calls that ended out of the list and leaves the descriptor open to the end of the last of the others, which closes it, its failure dropped
  (`CutDropped`, `JobEnded`, `Closing`; issue 39), and a job leaves the list or the scheduler's drop, whichever comes second, gives it back (`Unlisted`, `JobDropped`). A wait for a child on the pool, where the
  system refuses `pidfd_open`, marks its wait under the pool's mutex before its `waitid` with `WNOWAIT` and reaps the child under that mutex (`ChildReaped`); a cut takes the claim under the mutex: where the wait
  is not marked, it kills the child and reaps it on the caller's thread, the job then waiting for nothing, and where it is, it kills the child under the mutex, where the job has not reaped it, and waits for the
  job's end (`ChildCut`), so that no kill reaches a number a reap freed and no `waitid` waits on a number the cut's reap freed, the race a claim read before the `waitid` left. A `Wait()` after a cut gets the
  status the reap gave, a wait no program of the suite reaches. The pool starts a thread where none is idle and fewer than 512 run, detached and with 2 MiB of stack, and ends one that waited 10 seconds idle,
  Tokio's defaults, under a mutex and a condition of the C library; where the system refuses a thread and no thread of the pool runs, the process ends with `error: thread-refused (1)`. A child of a `fork` drops
  the pool (`Forked`), and the scheduler takes the event of the pool's `eventfd` only while that descriptor is the pool's (`PoolHeld`), so that a descriptor of the child that took its number reaches its own
  waits. The wait for a child and its output (`Drive`, `ChildPolled`) waits in the poller instead, where the thread's page holds the waiter `Start` puts in at 224 (`ManyWaiter`) and `BlockingOffloads` says so,
  as Go's `os/exec` reads a child's pipes through its netpoller: each of the child's pipes and its descriptor (`pidfd_open`) registered with a block of its own, which `Ended` marks in the block that holds them
  (`ManyWaited`, -2 at 40, each wait -3), the actor parked until the first event or the bound, and the waits whose event did not come taken out again (`ManyUnwait`), at a fall too; the output is read on the
  actor's thread into its heap, and the last look of a bound is a `poll` of 0 milliseconds. The deadline of a `within` block or of the message's chain that comes first (`WaitDeadline`) ends the wait with -4103
  (`DeadlineCut`), where a look at each descriptor (`ReadyNow`) finds none ready, as a socket's wait looks: the child is killed and waited for, as at its bound, and the emitted code raises `call-timeout` at the
  call's line (`WaitCut`), the result of the run given to it through the call's last argument. A build for Windows hands an opening, a read and a write of a file and the lookup of a name as a build for Linux
  does (S10, S11), the job laid out as Linux's, the call made by the code a thread with no waiter runs (`JobMade`), the lookup's hints and list in a room at 96 of the job laid out as a thread's page, its name at
  2464, and at 2456 the function that makes its calls, which only a lookup stores, so that a program that looks up no name links no `ws2_32` (`LookupCall`); its runtime's pool takes Linux's shape, its threads
  started by `CreateThread` with 2 MiB of stack reserved, its queue, its list of cut calls and their waits under a slim reader/writer lock and condition variables of the system, a handle in place of a
  descriptor, and every other kind of job given -87, `ERROR_INVALID_PARAMETER` (`JobMade`, whose result `JobRun` puts at 16 of the job), and a close of a handle on which a cut call has not ended leaving it open
  to the end of the last such call, which closes it, as on Linux (`CutDropped`, `JobEnded`, `Closing`; issue K772; issue 39); `EmitterTests` and `FileTests` hold its calls of the system;
- logging (P1 to P7 and P9), in a build for Linux and one for Windows: a program with a log call in one of its files reads
  `KURZ_LOG` alone, since the compiler builds no settings type whose `Logging` part P4 has win, through
  `Variable` before its first statement, after `args`, and hands it to `LogFilter`,
  which keeps it, or ends the process with `error: log-filter (<entry>)`, and gives the lowest level
  a call site can be on at, which the global `@kz.log.lowest` holds. A call site has a global `i8` of its
  own, declared at its first emission and kept by its node, so that every copy of its function reads
  the one global: 0 before its first reading, 1 off and 2 on. A level below the lowest is a load and a
  branch; past it, a load of the site's global and a switch, and the first reading calls `LogEnabled`
  with the category and the level and stores what it said. A site that is on runs its holes in a region
  of its own, each once, and makes the message as an interpolation makes it (L6) and the fields,
  ` name=value` each, a `string` through `LogQuoted`, then reads `Now` and calls `LogLine`, which puts
  the line into the buffer of its thread for the writer (`LogKept`, P9), or, where the thread writes its lines itself (`LogHanded`),
  puts it together in a buffer and hands it to one write call on standard error, the
  line of the lines dropped before it in the same write; a refused write counts the line as dropped,
  and after a line the system took in part, the next write starts with a line feed. The count of the
  lines dropped and the flag of a line cut short are plain `static mut`s under the lock of standard error, which a program
  that never made an actor does not have: two threads that such a program starts through C (R16) that log at once race on
  them. The corpus's runner
  takes `KURZ_LOG` away from every case it runs. `LogTests` pins what no case can: the layout of a line
  and its time against the test's, a string's quotes and the escapes, the category of a method, of a
  function, of a lambda, of a field's default, of a property and of the top level, a method named
  `Log`, a field named `Log` that `Log.Information` calls in a method, in a property and in a field's default (issue K827), the levels and
  the default, a site that is off and one that is on, reached twice, a generic function emitted for two
  types, the entries of `KURZ_LOG`, its refusals and a program with no log call, which reads none, and
  the lines dropped while standard error refused its writes, a line it took in part, the crash line
  after a line, the build for Windows, and a case run with no `KURZ_LOG`, on Windows too, but for the lines dropped, which need a
  shell's limit of a file's size;
- the hashes (H1 to H6), in a build for every target: each is a call of a `pub` function of `std/`, which takes the
  blocks of the lists of bytes it is given and gives a new block, null where the system refused one, which ends the
  process with `allocation-failed` as a list's refused block does (M9). A hasher is the block of a list of bytes that
  holds its state, of a fixed count for each type (104 bytes for SHA-256, 88 for MD5, 1028 for CRC-32's register and
  the 1024 bytes after it that nothing reads, which keep the count the block had while it held the table *(assumed:
  the bytes `allocation-failed` names for these blocks (M9) stay as they were)*, 272 for HMAC's key and two states),
  counted and freed as a list is; `Crc32.Hash` keeps CRC-32's register in a local, as crc32fast's `hash` does, and asks
  for no block. CRC-32 takes 80 bytes or more through the CPU's product without carries where a test of
  `X86.Pclmulqdq` and `X86.Ssse3` finds it (R18), four runs of 16 bytes at a time folded into the four behind them, as
  crc32fast's `pclmulqdq` module folds them, and those into one and that into 32 bits: 4096 bytes take 97 ns, where the
  table takes 1035, and 1 MiB 24.5 µs against 268 (2026-12-29, x86-64, one thread of a shared machine).
  Elsewhere, and for the bytes behind the last 16, it reads a table of 16 rows of 256
  remainders, a constant of a program that hashes one, as crc32fast's `CRC32_TABLE`, and takes 64 bytes at a time as
  4 steps of 16, each byte by the row of its distance from the step's end, then the bytes after the last 64 one at a
  time, as crc32fast's `update_fast_16` and `update_slow` do: 16 MiB hashed 10 times took 25.08 ms so, against
  250.19 ms a byte at a time, which built the table in every call, and 24.58 ms in crc32fast's software path; 409,600
  `Crc32.Hash` of 64 bytes took 3.99 ms with the register in a local, against 4.98 ms with a block for it and 4.80 ms in
  crc32fast's software path.
  `HashTests` holds the table against the remainders a bit at a time, in a program that hashes one and in no other,
  the bytes `allocation-failed` names for the block of `Crc32.New()`, a `Crc32.Hash` that runs where the allocator
  refuses every block, and a CRC hasher copied
  between two `Update`s, each going on with its own bytes; `Update` and `Finish` take the block in
  the hasher's place, a `mut` variable or a path of fields from one (M5), copy it where another value holds it, as a
  list is copied before a write (M3), and store the block back. `Finish` gives a new block of the digest, or the
  CRC, and starts the state over. `Hex.Encode` gives a string that holds a block of `std/` (below), or the empty
  literal for no bytes; `FixedTime.Equal` reads every byte of two lists of one count and stops at no difference,
  which promises nothing of the code LLVM makes of it (H4). The text of a hasher is a literal of its type's name
  (H6). SHA-256 takes a block, and the run of whole blocks an `Update` holds, through the SHA instructions where a
  test of `X86.Sha` and `X86.Sse41`, or of `Arm.Sha256`, finds them, the state held in two vectors from block to block, in the form of
  the backends of RustCrypto's `sha2` crate, and through the plain rounds elsewhere (R18). One text of the rounds serves both
  processors: what differs stands in small steps, `WordsAdded`, `Sha256FourRounds`, `Sha256Schedule` and others of `std/std.kz`, each of which
  is a few instructions of either and is compiled into its caller, and the ciphers of H9 are written over such steps too. So is the
  folding of CRC-32, which takes 80 bytes and more by the product without carries where a test of `X86.Pclmulqdq` and `X86.Ssse3`, or of
  `Arm.Aes`, finds it; what it leaves, and a shorter text, goes through the instruction that 64-bit Arm has for this polynomial where a test
  of `Arm.Crc32` finds that, and else through the table. `HashTests` pins
  what no case can: every count of bytes from 0 to 130, whole and in two pieces cut at every
  place, with a copy of the hasher between the pieces, against .NET's SHA-256, MD5 and HMAC-SHA256 and a CRC-32
  computed a bit at a time, under the normal allocator and the fenced one; SHA-256's both paths, every count of
  bytes from 0 to 200 whole and in two pieces and FIPS 180-2's vectors, built as the standard library is, for
  `native`, whose test is a constant, but on 64-bit Arm, where no build names such a CPU, and with its tests turned `false`; CRC-32's paths so,
  every count of bytes
  from 0 to 300 whole and in two pieces cut at every place, 4096 and 5000, on 64-bit Arm with the folding, with the instruction alone and with the table; the lint at each call of a function of
  `Md5`; and a build for Windows;
- the ciphers of H9 and H10, classes of `std/` that the emitter knows nothing of (W1): the round keys and the powers of the
  hash's key stand in one block for the length of a call. Where a test of `X86.Aes`, `X86.Pclmulqdq` and `X86.Ssse3`, or of `Arm.Aes`, finds
  them, eight blocks at a time go through the instructions of AES, and their eight products into the hash are
  reduced once; elsewhere four blocks go through AES as sixty-four bytes turned on their side, whose S-box is a
  circuit and no table, and the hash through plain products of every fourth bit, as BearSSL's `aes_ct64` and
  `ghash_ctmul64` do. `Decrypt` makes the text in the pass that hashes, and drops it where the tag is another. `GcmTests`
  holds both paths, as `HashTests` holds SHA-256's, to .NET's AES-GCM and to the steps of C2SP's specification over it,
  for every count of bytes from 0 to 300 and five up to 5000, a changed byte at every place and every shorter count to
  `Tampered`, and the texts of a key and a nonce of another length;
- `Secret<T>` (H8), a data type of the compiler as `IoError` is, with one field no program can name, so that its copies, its
  release, its place in a message, a list and a `T?` are those of a data value; what a program does with one is a list in the
  checker (`Checker.Secrets.cs`), and every place that asks for a plain value refuses it. In the IR an integer and a `bool`
  that become a secret, an item of a secret list and each result of an operation on one pass an `asm` with no
  instruction, `asm "", "=r,0"`, of which LLVM knows nothing but the type, since it turns a mask of ones or zeros, and any number it
  knows to be 0 or 1, back into a choice, and a choice into a branch; `Secret.Select` keeps the bits of one side by such a mask. The
  barriers keep a loop over secrets from becoming one over vectors (section 12 of the record has the times). A secret vector passes none,
  its lane does where it leaves, and so does what is read through a pointer to secrets, but for an assignment that copies it; two shifts
  that make a rotation are one operation, `llvm.fshl`. Which intrinsics take a secret is a list in `Intrinsics.cs` (`TakesSecrets`), of the
  ones Intel and Arm publish as independent of their data. A secret vector stands wherever a plain one does.
  The ciphers, the keyed hash, `FixedTime.Equal` and `HexDecodeHidden`, the reader of a secret's digits, are written over `Secret<T>` in
  `std/`, so the checker reads them as it reads a program. The keyed hash has rounds of its own for that (`KeyedBlocks`), and shares the ones through the
  SHA instructions with `Sha256`, whose bytes are no secret. Stage 1 reads the same forms, makes the same
  refusals and emits the same barriers (`compiler/kz/secrets.kz`), and one more where an assignment copies a secret through two pointers. A loop over the items of
  a secret list, `?[` on one and an assignment to an item of one are `not supported`, and no field of the settings marked `secret` gives
  a secret, since the compiler builds no settings type.
  `SecretTests` holds each refusal, the operators, conversions, rotations and instructions beside the plain ones, the barriers in the IR, the
  decode beside the plain one, the list of the intrinsics, the places where `std/` lets go of a secret,
  and, by the t test of the dudect tool, that a comparison and a choice take the same time for bytes that are equal and bytes
  that differ at the first, and that `AesGcm` and `Hmac` do for two keys, with the CPU's instructions and without them, beside a loop that stops
  at the first difference, which the test tells apart; it runs where the suite runs
  whole, on x86-64, and not in the job of 64-bit Arm;
- `SecureRandom.Key(count)` and `SecureRandom.Bytes(count)` (H11): `SecureBytes` of `std/` makes the list and fills it by the
  target's `Unguessable`, `getrandom` with no flag in the Linux runtime, called again after a signal and for the bytes left, and
  where the system refuses it with `ENOSYS` or `EPERM` a `poll` of `/dev/random` with no bound and `/dev/urandom` after it, as the
  `getrandom` crate does; `ProcessPrng` in the Windows runtime; and in a build of `kurz test` by the draws of the seed (`Drawn`). The wait
  holds the thread, since it can come only in the first moments of a machine. `SecureRandomTests` holds the count, 400 calls
  that give no bytes twice, each value of a byte among 65,536, the draws of a seed, the text of a negative count, and, on Linux, the
  fallback with each of its two files missing as its control; the wait itself and a signal within it are held by none;
- `Uuid` (H12): a `data` type of `std/`, whose calls are Kurz there; the compiler knows it by its name for its order alone
  (`Types.IsUuid`), which `<` and the sorts read as one number of 128 bits, `High` above `Low`. A `data` type derived from it is
  `not supported`, as from every type whose body has `static` methods. `UuidTests` holds the time, the version and the variant of the ids
  made, their random bits, the draws of a seed, and texts and orders against those .NET gives; a clock before 1970 is held by none;
- lambdas (F7) and function values (F11): a function value is the address of its lambda's code and of its environment,
  which holds the values the lambda read when it was made (F15); a lambda that reads no variable has none and allocates
  nothing, and a call of a function value calls its code with its environment (section 4) and takes its arguments as a
  direct call takes them: an argument of a parameter its type writes `move` is handed over to the lambda, which lets go of
  it at its end, and every other is borrowed for the call (U12; issue K587);
- `print`, `eprint`, which writes the same line to standard error (A17), and the text of a value in
  a string's holes (A1, A2, A8, L6), `==` on strings by
  their bytes (T18), and `<`, `<=`, `>` and `>=` on strings by the first byte in which they differ,
  the shorter first where one starts the other, which in UTF-8 is the order of their code points (T32), the
  runtime's `Same` and `Order` comparing the first byte first, `Order` taking the difference of two that differ
  as the order, then words on the runtime's own path (Rust's `<` of `str` calls the C library's `memcmp`),
  reading no byte past the end of either string, 4 to 16 bytes as four words of 4 on one path; `Same` holds the
  counts, the first bytes and up to 16 bytes, which LLVM inlines into each caller, and calls `SameBytes` for more,
  which the emitter marks `noinline`, as Rust's `==` of `str` calls the C library's `bcmp`;
- the library's own copies, of a list that grows or gives a part of its items and of the bytes of a text: up to 16
  bytes as two words that overlap where the count is no power of two, which LLVM puts into each caller (`Copy`), and
  more by a call (`CopyLong`, which the emitter marks `noinline`), up to 64 as two halves of 16 or 32 bytes that
  overlap likewise, then 64 at a time with the last 32 read at the end (issue K1343);
- a piece of a text written into an interpolation's block or a builder's, by both emitters, and up to 2048 bytes of items the C#
  emitter's `AddRange` appends: up to 64 bytes by such halves, 1 to 3 one by one, and more by the C library's `memcpy`
  (issue K1345). The helper `piece.copy` holds them, a function of the program's own module marked `inlinehint`, so that LLVM puts it
  into each caller but a cold one, and a test build calls it; the copy of more than 16 bytes is a call of `piece.rest`, kept out of
  line, since 64 bytes in each caller made stage 1's code 16 percent larger;
- `SameBuild.Write(value)` and `SameBuild.Read<T>(bytes)` (H13, H14): the runtime holds one writer and one reader (`LayoutWritten` and
  `LayoutRead` in `runtime/common/runtime.kz`), and a compiler hands them the place of the value and a constant that describes its type
  (`Emitter.Layouts.cs`, `compiler/kz/layouts.kz`): the 32 bytes that name the build and the 16 that name the type and its layout, then the
  shape of the value and of each block it reaches, as the parts between which a reader tells right bytes from wrong ones, a run of bytes that
  may hold anything, bytes of 0 between two fields, a `bool`, a `char`, a number under a bound or of a set, `flags`, a `decimal`, a string, a
  list, a map, a `data` block and a union with a shape for each case. So a check of the bytes stands once for both compilers, and a type adds words and
  no code but the function that puts an entry into a map. The writer goes through the blocks with a list of its own, each behind those it names and a
  block held more than once written once; the reader makes one block after another, takes the names of those before it alone, and on a fault
  gives back each block it made. `SameBuildTests` holds each word of three values' bytes changed to each place in them, under the fenced
  allocator, a block that names itself, the blocks given back, a value 300,000 deep, which builds are the same and the refusals. An instance of a
  class that crosses with no word, a `weak` reference to one, a `TextBuilder`, a vector and a type parameter of a generic class are
  `not supported`;
- `Hint.BlackBox(value)` (F18), lowered as rustc lowers Rust's `black_box`: the value goes to a slot of
  its own, an empty `asm sideeffect` takes the slot's address with a memory clobber, and the value is
  read back, the call's value, which takes over the argument's count;
- `pure` (F19), a check with nothing in the program it builds: `Semantics/ThrowSets.Pure.cs` reads, over the walk of the throw
  sets, the code of each lambda whose type says `pure` and of each function that says it, in a file and in `std/`, and what each
  unit of that code does to what stands outside of it: a built-in call by its kind, which one of four sets of kinds names, a
  clock, an actor, raw code in a file, and a change of an instance from outside. Where a value comes from it reads without the
  order of the statements, by variable: from outside, from the instance a parameter holds, from what that instance reaches, or
  from a function value a parameter holds, and it reads the units again until nothing grows. So a variable that held an instance
  from outside once counts as holding it everywhere in its function, and what is written into a field of one instance counts for
  every instance that the function reads one from, both of which refuse too much and nothing too little. A function value whose type
  says `pure` keeps that mark where it is called through a type without the word, since a pure function can change what it is handed. The raw memory of
  `std/` is the library's own, and so are the fields in which a `Regex` keeps what it compiled; the functions of the runtime that
  `std/` calls stand in a table. Pinned by `PureTests`, which holds every kind of call to one of the sets and the table to the
  calls of `std/`, and by the cases `functions/pure*.kz`. A function that says `vouch pure` is not read for errors of its own, what it
  reaches outside by itself is dropped at its callers, and a method so marked counts as a change of what it is called on and of all that this reaches. The grant it asks
  for, `raw`, a program in a folder has by the line `allow raw` of its `project.kz` (`ProgramPath`), and a program
  of one file has none (R7). A method of an interface with either word is `not supported`;
- the raw forms the runtime is written in: `raw` blocks, pointers, their arithmetic, `*p`, `&x` and `p[i]` (R10), `Ptr<T>(x)`, `long(p)` and
  `SizeOf<T>()` (R14), `s.Pointer`, `s.Bytes.Count`, `string.Allocate(n)` and `string.FromRaw(p, n)`, `l.Pointer`, which for a list without a block is
  the alignment of its items as an address, not null, as Rust's `NonNull::dangling`, and `List<T>.Allocate(n)` and `List<T>.FromRaw(p, n)`, also
  through `Bytes` (R15; section 3), state outside a function, `thread static` among it, laid out after the layout knows the program's data types, a
  `data` value without fields as its initial value (R13), a variable of a thread, the compiler's own among them, as `thread_local(localexec)`, reached
  by its distance from the thread's own storage in one instruction, since `kurz` builds programs alone: with no model named, LLVM writes the form of a
  shared library, a call the linker rewrites, for which each function that reads one saves registers (issue K1054;
  `EmitterTests.A_variable_of_a_thread_is_reached_by_its_distance_from_the_thread_s_own_storage`); a link for Windows asks for the table of the
  thread's storage by its name, which such code does not name, `/include:_tls_used` (`Clang.ThreadTable`), calls of C functions with `...` (R16) and of
  a C function value (R17);
- inline assembly (R11), lowered as rustc lowers `asm!`: one LLVM `asm` call whose constraints are the outputs (`=&` for `out` and `inout`, `=` for `lateout` and `inlateout`), then the inputs, an `inout`'s tied to its output,
  then the clobbers: `~{dirflag},~{fpsr},~{flags}` unless `preserves_flags`, `~{memory}` unless `nomem`, and for `clobber_abi` every register the convention lets a callee change, as Rust 1.91 lists them: a late output where no
  output names it (System V: `rax`, `rcx`, `rdx`, `rsi`, `rdi`, `r8` to `r11`, `xmm0` to `xmm15`; Windows x64: `rax`, `rcx`, `rdx`, `r8` to `r11`, `xmm0` to `xmm15`, whose upper halves no callee keeps), and a clobber of each
  register no operand can name: `xmm16` to `xmm31` and `k0` to `k7` of AVX-512, the x87 and MMX registers and `tmm0` to `tmm7` of AMX; the call is `sideeffect` unless `pure`, `alignstack` unless `nostack`, Intel syntax unless
  `att_syntax`, `nounwind`, under `pure` `willreturn` and of `memory(none)` with `nomem` or `memory(read)` with `readonly`, of `memory(inaccessiblemem: readwrite)` under `nomem` alone, and `unreachable` follows it under
  `noreturn`; the call of an `asm` of the program carries its line as its mark, `!srcloc`, in a test build as in a release build, as rustc puts one on each call where the build uses no LTO, not even the thin-local LTO of its
  default optimised build of several codegen units, and needs no bitcode. The template takes LLVM's placeholders, a modifier as Rust's table maps it, `$` doubled, a `const` as its digits and a `sym` as its symbol. An operand's
  value is read, and the place an output writes through a pointer (`*p`, `p[i]`) found once, in the order the operands are written, but the input of an `inout` without `=>`, which is loaded just before the call; an output is
  stored into its place after the call, in the order the operands are written, the place of a variable or of a path of fields found as it is stored, so that no copy of a block a path goes through is held across another operand,
  and a variable a later operand's call changed is written as the call left it. The checker reads the template's operands and not its instructions, so an instruction the assembler refuses is refused when clang builds the
  program. Clang 23 given IR names no line of the program for it, not the `!srcloc` either, so where clang refuses inline assembly the build assembles the program's `asm`s together without the rest of the program, beside a label
  for each symbol the program's IR defines, `main` and the functions, globals and constants the compiler writes, and not a C function it declares (R16), beside whose declaration clang takes a label of its name, each as the
  emitter wrote it in IR of its own, an `asm` statement's a call with an effect whatever its options, since LLVM drops a call of no effect whose value nothing uses at `-O0` too, in the copies' `main`, which every program
  defines, in place of its label, so that the copies define no symbol the program does not, and a `naked` function's its module-level assembly, in the order LLVM meets them, the order of the code its code generator writes, in
  one file as across files: the `naked` functions' assembly first, in the order the compiler writes the functions, the top-level code's first and every other at its first use, those the top-level code reaches before those their
  own text reaches, then the calls of the `asm` statements, in a test build as the compiler writes them, in the order of the functions that hold them, a guarded block's before the function it stands in, and of the statements in
  each, in a release build a statement's copy once for each call the code generator holds once it placed the blocks, in its text of machine IR (`-S -mllvm -stop-after=block-placement` at the release build's options), found by
  its mark and in that order (R11, the reading by the mark assumed there as the build's mechanism), so that a call the optimiser dropped is named by none and every copy after the first of one the optimiser or the code generator
  copied is assembled, and refused where its text defines again a symbol that a copy clang took defines and that the assembler takes one definition of, a label or a symbol of `.equiv`, and not where it defines it by `.set` or
  `=` or as a local label, which the assembler takes again, and the line named is the one LLVM refuses (R11); each beside those before it that clang took, and each one whose addition clang refuses is the compile error
  `asm-refused` at the line of the `asm`, under R11, or R12 for a `naked` function's, a line named once for each message clang refuses its copies with, the first it gives for a copy without the place in the template it names
  (R11, assumed there as Rust's), in that order: one clang refuses alone, a `naked` function's whose label is a symbol the program defines among them, which LLVM refuses where it writes that symbol's definition, with no line of
  the template, and of two `naked` functions that define one label the one LLVM meets second, the earlier line's where the two are first used out of the order of their lines (R11, R12). Where none is refused so, the failure
  stays clang's. The command writes each as it writes a compile error. It grants a program no `raw` (R7), so no program it builds holds an `asm`, and a template it hands to clang is one of the runtime or of the standard library,
  whose refusal its failure `clang did not build the program` names as the compiler's defect;
- a `naked` function (R12), lowered as rustc lowers `#[naked]`: its one `asm` is module-level assembly
  under the function's symbol in `.text`, pushed and popped around it, typed a function on ELF and by its `.def` on COFF, aligned to
  16 bytes, beside a declaration of the symbol in the C types of its signature; a function or state a
  `sym` names there is kept by `llvm.compiler.used`.

A test build, unoptimised, keeps every call a call, so that a recursion runs as deep as the program wrote it (record, section 2), which
`EmitterTests.The_test_build_keeps_every_call_and_the_release_build_turns_a_tail_call_into_a_loop` pins. A test build, and a release
build built with `--lines`, carry the line tables, LLVM's debug information of the lines alone, as clang's `-gline-tables-only` writes
it: one compile unit, each file named as a compile error names it, in the directory the build ran in, the runtime's and the standard
library's by their path in the repository, `std/list.kz`, a subprogram per function of the program, the runtime and the standard
library define, under the name a trace shows (section 6): `main` for the top-level code, `Max<int>` for an instance, `Twice.lambda` for
a lambda, and the line of each statement and each expression on the instructions emitted for it. On Linux they are DWARF in the
executable, on Windows CodeView in the PDB the linker writes beside it, for which clang gets `-g`. On Linux LLVM writes the subprogram
of a line-only unit into DWARF only for a function that holds an inlined call and, as an abstract entry, for one that was inlined, and
an unoptimised build inlines nothing ([a line-only unit writes no subprogram on
Linux](../knowledge/a-line-only-unit-writes-no-subprogram-on-linux.md)), so there the executable's symbols name a function, each
carrying the name a trace shows between the prefix of its code and the numbers that keep it unique (`f.Down.1`, `f.Max<int>.8`,
`f.Twice.lambda.3.1`, `kz.main`; section 6, an assumption there); CodeView keeps the subprograms' names. A `char` in the name of a copy
stands as a literal of the source writes it, `Show<'\n'>` and `Show<'\0'>`, since a record of CodeView ends a name at a zero byte; in a
symbol a `"` and a `\` stand by their numbers, `f.Show<'u+005C0'>.1`, and the trace on Linux writes them as the characters they are.
`EmitterTests.A_test_build_and_a_release_build_with_lines_carry_line_tables_under_the_names_a_trace_shows_and_a_release_build_does_not`
and `CommandTests.Build_writes_the_line_tables_into_a_test_build_and_into_a_release_build_where_lines_says_so` pin them. A raise by
code passes its file and its line to the runtime as constants (section 6).

The layout of a data value and of a union is the compiler's own, which no form of the language
outside `raw` shows (section 5; D10).
A `data` type with neither a base nor a type derived from it, and that
holds no value of its own type through its fields, is a plain value of its fields whatever its
size, where D10 names small values. One with a base, a type derived from it or a value of its own
type in a field is a pointer to a block that holds the count of the values that hold it, 8 bytes,
the number of the value's own type, then its fields, the base's first, so that a block of a derived
type reads as one of its base (D6, D7); the count in front of the
number is section 3's. A generic type is asked by
instance: each instance of `data Node<T>(T Value, Node<T>? Rest)` is a block, and so is `Box<Tree>` of `data Box<T>(T Item)`
beside `union Tree(int, Box<Tree>)`, where `Box<int>` is a plain value. A block of a base holds any instance of a generic
type that derives from it, `Sub<int>` of `data Sub<U>(U X) : Plain`, each under a number of its own. The code that lets go of a block of
the base, copies it or asks for its text branches over those the module names (`Layout.Instances`), so the module
is emitted again where its code names one that it did not know. An instance that only code nothing calls makes was asked for no text and no `==`; the branch for it stops the program (`Unbuilt`), and no run reaches it.
`with` and an assignment into a path through such a value copy the block before the write, so that
no other variable sees it (D4, M4): the copy takes a count of each counted value in its fields, and
the place that held the block lets go of it. So does a `mut` member of a list or a map in a field of
such a value, whose write copies the list or the map while the block it was copied from holds it too,
which keeps it as it was (M3, M5, M9). Pinned by
`DataTests.A_copy_by_with_of_a_derived_value_through_its_base_keeps_its_type_and_leaves_the_original`,
`DataTests.An_assignment_into_a_path_through_a_block_copies_the_block_so_that_another_variable_keeps_its_value`,
`DataTests.A_data_type_that_holds_a_value_of_its_own_type_is_a_block_read_and_written_as_any_value`
and the program of lists and maps in fields of `ListTests`.

A list is the address of its block, null for a list without items, which takes no block, as Rust's `Vec::new` allocates nothing. The block holds the count of the list values that hold it, 8 bytes, the count of its items and the count it has room for, 4 bytes each, and from its 16th byte the items, each laid out as its type is (`std/std.kz`). A copy of a list copies the address and raises the count. An `Add` writes in place where one
value holds the block and it has room, grows the block where it has none, as Rust's `Vec` grows, to twice its room, at least 8 items of a byte, 4 of up to a kibibyte and 1 of more, by `Reallocate`, as Rust's `Vec` grows its buffer by `realloc`, and where other values hold the block it copies the items into a block of its own first (M3; section 3). The write in place is all the helper of an `Add` holds, which the optimiser inlines
where the `Add` stands; the growth and the copy are a helper of their own, which it never inlines, as Rust's `Vec::push` calls a grow it does not inline (`EmitterTests`). An argument that changes the list through a `mut` parameter is `changed-while-held` (M7), so the order in which an `Add` reads its argument and its list is not seen. What `Add`'s argument made besides its item, the environment of a lambda it gave to a call among
them, is let go of before the list is read, so that no count it held makes the list copy its items: the environment counts what its lambda read (F15), as M7 states for the environment (section 4) and assumes for the rest. The count is lowered where a holder ends: at the end of the block that declared a variable, and at a `return`, a `break` or a `continue` for the blocks it leaves; at an assignment over the value; at the end of its
statement for a value that a call, a `with`, a `match` or an `else` made and that nothing keeps; where a case an argument propagates, or another jump, leaves a construction or a call that is no message before its last argument, for each value a slot took from the arguments before it, a field of the construction or a parameter written `move`, each copy the call made before it, a call's one copy among the values its arguments made,
and the callee or the receiver the call made before its arguments, the last made first, so that the callee or the receiver goes last, each copy after the end of its call's memo, which a jump between a call's first copy and its last ends first, as R1 states (assumed: a reading of the build) and as Rust drops the operands of an expression that one of its operands leaves (the Rust Reference, "Destructors", read on 2026-11-18; issue
K569), the callee and the receiver being operands of the call as Rust's function operand and receiver are (`expr.call.intro` and `expr.method.intro`, read on 2026-11-19); and where a value that holds the list ends. At zero the lists the items hold are let go of in turn, and the block goes back to `Free`. A parameter not written `move` borrows its argument and changes no count: nothing changes the value it borrows while the call runs,
since the checker refuses a read of what a call takes as `mut` that the expression still holds when the call runs, or when an assignment or a `mut` method in an arm's statement inside the expression changes it (M7), and such a read of a type that is copied, a function value among them, is counted once more, as a value the expression made, and no state outside a function holds a list or a string, which R13 refuses, so a callee
reaches a list or a string its caller lent it through its parameters alone. The name an arm of a `match` binds holds a count of its value, as a variable does, so that the arm can change the subject's variable and the name keeps its value (M3). The case an arm of a postfix `else` takes, after a call or after a loop over a file's lines (O5, S16), holds the count the result gave it, which no place holds: the arm holds it as a variable
of its block, a name bound or not, and the arm of `else` the whole value, and lets go of it at the block's end and at a `return`, a `break` or a `continue` that leaves the block, unless a `move` of the name emptied its place, as Rust drops the variables a `match` arm binds when the arm ends and none a move left uninitialized (the Rust Reference, "Destructors", `destructors.scope.bindings.match-arm` and `destructors.intro`, and
"Match expressions", `expr.match.scrutinee-value`, read on 2026-11-19); a `return` of the name counts it once more for the caller. Pinned by `ListTests` under an allocator that counts the blocks and under the fenced one, the arm of a `match` the control, and by `FileTests` for the loop's arms. Counted are a list, a string, a function value, an instance of a class, a value of a block type, a plain `data` value that holds one of them
in a field and a union with a case that holds one; a plain `data` value lets go of each such field where it ends, a union field by the case it holds (`ListTests`, under an allocator that counts the blocks and under the fenced one: a plain data case, an instance and a list in a union field, at a variable's end, at its reassignment, in a list's item and in the copy a call makes, the same field of a class the control). A string made
while the program runs holds a block of `std/` in front of its bytes, laid out as the block of a list of bytes: the count of the values that hold it, 8 bytes, then the count of its bytes, which `string.FromRaw` writes, and the room `string.Allocate` gave, 4 bytes each, so that `s.Bytes` and a string of a list of bytes share the block, and a list that holds it copies it before it writes, as for any shared block (M3); the highest bit
of the string's count of bytes marks such a string, and a literal, which holds no block, is neither counted nor freed, a copy and the end of a holder testing that bit and touching no memory for a literal (section 4: a bit in the count is decided, the block and its room assumed). A string is counted where a list is, with no copy at a write, since a string never changes, and at zero its block goes back to `Free`
with the room it was given. The runtime makes every string it makes in such a block, through `string.Allocate` and `string.FromRaw`, which takes the block over (R15); the text the emitted code makes of a value, for a `print` or a hole of a string, is a temporary of its statement, an interpolation of one hole of a string takes a count of the string, a new value as Rust's `format!` makes one, an interpolation of more pieces, or of one
integer, writes them into one block of their bytes together, as Rust's `format!` writes into one `String`, an integer's digits in place, counted first, with no text of their own, and pieces of no bytes together are the empty string with no block; an assignment `s = "{s}{piece}"` to a variable of an interpolation whose first piece is a hole of that variable makes every piece first, and where the variable's block is the one that hole
read, no other value holds it and no piece after the first holds its bytes, writes the pieces after the first after its bytes, in its room or in the room the helper of a builder's write makes by doubling, the variable keeping its one count, and else joins the pieces into a block of their own, as any interpolation (section 12); a hole with a format (X13) is the string the runtime's `FormatLong`, `FormatULong`, `FormatHex`,
`FormatDouble`, `FormatFloat` or `FormatDecimal` makes from the value's exact digits, rounded at the cut as .NET rounds them, a temporary of its statement, after a test of null for a nullable number; the text of a `data` value, of a map's entry and of an `IoError`, an `EnvError` and a `HexError` is written into one block the same way, as Rust's `Debug` writes a value's parts into one `String`, and the helper that makes the text of a
list or of a `data` value lets go of each text it joined after its block is written. The runtime writes an integer's digits four and two at a time from a table of the pairs 00 to 99, as Rust's `Display` of an integer does, counts them as Rust's `ilog10` does, and the text of a negative integer is one block, its `-` and then its digits. The environment of a lambda that reads variables starts with the count of the function values that
hold it, 8 bytes, and the address of the function that lets go of it, then holds each value the lambda read, counted once more where its type is counted; it is counted as a list's block is, and at zero the values it holds are let go of and it goes back to `Free` (section 4). An instance of a class is counted as a list is, and a read of a list, a string, a map or an instance from a field of an instance takes a
count of its own, a temporary of the region, since a call can assign a `mut` field through another reference while the expression still uses what it read (K2, K9), which neither M7 nor a parameter's borrow sees; a read of an instance from a variable or a parameter is borrowed, as a list's is, which M7 holds for it, and so is `this`. The last count lets go of the fields in their order, as Rust drops them (section 3), a derived
class's base's fields first, as they come first in its `Fields` *(assumed, section 3)*, then of the weak count all the strong ones held, whose last gives the block back to `Free`, as Rust's `Rc` and `Weak` do; the block of a class no `weak` reference can point at holds no weak count and goes back to `Free` at once (issue K901). A `weak` reference takes a weak count where it is stored and lets go
of it where a strong one lets go of its count, so the block of an instance whose strong count ended stays while a `weak` reference to it is held, with the strong count at 0, which its read finds (R3). The last count of an instance that another release lets go of puts it on its class's work list, linked through its strong count, which is no count from there on, and the release that came first works the lists off before it returns, so
that a chain of any length is freed with no stack deeper than the nesting of the types in it and nothing allocated; the lists and the flag of a release under way are the thread's own, since an instance is reached from its actor's thread alone (section 3). So the fields of one instance are let go of in their order, and an instance one of them held last is freed after it, not in the middle of it. The fields that put a value on a work
list are let go of after the others and in the reverse order, a plain data value's parts split the same way, and a list's items, a map's entries and a closure's captures that do are walked back to front, so that the lists, last in first out, end the values of one type in the fields' order, depth-first (section 3); a release that may run outside one under way, of a list, a map, a closure or a plain value, holds the lists while it
walks and works them off after, so that its items end in that order too, not each one at its last count. A list or a map whose items may hold both a handle and a value that a work list ends, and every closure, is split across the walks (section 3): the first lowers its count and, at the last holder, closes its items' handles in order, leaving the count at 0; the second, back to front, puts what its items hold on the work lists where
the count is 0 and lowers the count below 0 each time it meets the block; and a third walk, in the fields' order, raises it again and frees the block when it is back at 0, after that walk of the items where they hold such containers themselves. One value may hold one block in two fields, so a walk that freed the block the first time it met it would read it again; the count below 0 counts those meetings, and no memory is taken. A
closure's environment takes the walk as an argument of the function that lets go of it, 0 for all three. A closure whose captures can hold a function value, directly or through a field of a data value, a case of a union, an item of a list or a key or a value of a map, which the checker reads for each instantiation of a lambda from the types its type arguments give (`Checker.CapturesFunction`), is the one kind of closure through
which a chain of closures forms outside instances, a chain through instances not nesting either, since an instance's release puts it on the thread's work list of its class, one list for each class, which a release under way adds to and the drain works off (`Enlist`, the flag `kz.releasing`, and a bit in `kz.waiting` for each list that holds a value, by which the drain finds the list with no read of the others, issue K1090), and its
environment is let go of from the work list of closures, one list for all of them, linked through its count (section 3): its function puts it on the list at 0 and at 3, where the third walk of a split release meets it the last time, does nothing at 1 and 2, and at 4, which the drain gives it, lets go of the captures in the three walks and frees it. So a chain of a million such closures is freed with no stack deeper than the nesting
of its types, and every other closure is let go of as before: a program with none builds to the same IR. A capture of a type parameter's type counts by the type each instantiation gives it, so that the closure of `Keep<int>`, which holds an int alone, takes no list and that of `Keep<() => int>` does (the reading), and an instance ends the search, since its release goes through the work list of its class; such a closure's captures
end when the drain reaches it, after the value that held it, and of several that one value holds, which the third walk puts on the list in their order, the last ends first (section 3); pinned by the cases `memory/closure-chain-freed.kz`, `memory/closure-field-chain-freed.kz`, `memory/closure-chain-short-freed.kz`, `memory/closure-field-chain-short-freed.kz` and the chains of R1 through a union, a list, a map, a type parameter and an
instance (`memory/closure-*-chain-*freed.kz`), by `EmitterTests`' test of the closures that take the list and by `FileTests`' order of such closures' handles. No count of an instance is elided. Pinned by `ListTests`: the classes' program under the allocator that makes every freed block inaccessible, twenty rounds of instances through every way out of a block there and 3000 within the sixteen pieces, the same instances all kept not,
the same for instances of derived classes held as their base, which the table of the instance's class lets go of, a chain of a million instances freed where a function that walks it by calling itself overflows the stack, and a program whose first released class holds a field of another class, built and run: the flag of a release under way is declared once, with the function that works the lists off, since the first class release
builds the releases of its fields' classes before its class is among the released. Pinned by `FileTests`: the order, with a runtime that writes the descriptor of each file it closes, of an instance's fields, a block's, a list's items in a field and in an argument, a closure's captures in a block, a map's entries in an instance, in the order a `for` over the map gives, two plain values' handles before the instances they hold, fields
`(a: A, h: File)`, whose `h` closes first, two lists, two maps and two closures in two fields whose items, or whose captures, each hold a handle and an instance, the first one's handles, then the second's, then the first one's instances, then the second's, a list of two closures that each capture a handle, an instance and a function value, whose handles close as the drain of the work list of closures reaches each closure, the last
first, and whose instances go on the thread's work list of the instances' class, which ends them after, and one list in two fields, ended once, each also under the allocator that makes every freed block inaccessible. A `throw`, which no `else` catches, since an `else` takes the cases a call returns (O5), and a raise end the process with their error line, and no count is lowered there. A value of a block type is counted as an
instance is, by the count in front of its type's number, as Rust's `Rc` holds its count in front of its value *(assumed, section 4: the counting of section 3 for immutable data, marks it)*. Its last count lets go of the counted values in its fields in their order, as Rust drops a value's fields (section 4: as an instance's), by the number of the type the block holds, so that a derived value lets go of its own fields too, after its
base's *(assumed, section 4)*, and gives the block back to `Free` with that type's size. A block whose last count another release lets go of waits on the work list of its family, the type at the top of its relation of inheritance, as an instance waits on its class's, and the same release works it off, so that a chain of any length is freed with no stack deeper than the nesting of the types in it (section
3). A list or a map of a chain, whose items hold a list or a map of its own type through plain data values, unions, lists and maps, as the items of `List<L>` do with `data L(int V, List<L> Rest)`, waits on the work list of its type at its last count in the same way, linked through its block's count, and the drain lets go of its items in the three walks and frees it, so that such a
chain is freed with no stack deeper than the nesting of its types and such a list or map is not split across the walks of the value that holds it *(assumed, section 3: the build's reading, issue K824)*; pinned by the cases `memory/data-chain-list-freed.kz`, `memory/data-chain-union-list-freed.kz` and `memory/data-chain-map-freed.kz`, and by `FileTests`' order of such a list's and such a map's handles. An instance
of a class a block holds is let go of with the block, and so is the weak count of a `weak` reference it holds (R3). The one value of a type without fields is a constant of the module, which nothing writes, whose count carries the highest bit, held for ever, as a literal's count of bytes carries its mark, and the change of a count in a family with such a type tests that bit first, which a family without one does not *(assumed: the
constant and its mark, an implementation choice, as records it)*. The cost is 8 bytes in each block and the change of the count at each copy and at each end of a holder, the user time the table shows, beside the system time that giving a program pages it never gave back took: measured on 2026-11-01 under Linux, the median of five runs of each program, before the change and after it, the programs of issue K180, which make and drop
1000 and 4000 trees of 2047 nodes, and binary-trees at depth 16:

| program | peak memory | wall | user | system |
|---|---|---|---|---|
| 1000 trees | 64.4 MiB, 12.5 MiB | 46 ms, 46 ms | 27 ms, 46 ms | 17 ms, 0 ms |
| 4000 trees | 251.7 MiB, 12.5 MiB | 149 ms, 140 ms | 94 ms, 139 ms | 54 ms, 0 ms |
| binary-trees, depth 16 | 459.1 MiB, 12.5 MiB | 271 ms, 240 ms | 188 ms, 238 ms | 87 ms, 2 ms |

Pinned by `ListTests`: rounds of values of block types through every way out of a block, 3000 within the sixteen pieces, and the same with a tree of 1023 nodes kept each
round not, and twenty under the allocator that makes every freed block inaccessible; rounds of instances of a class held by blocks, the same three ways, the instances kept
in a list beside the blocks the second, and the same rounds with a `weak` reference to each instance beside it, within the sixteen pieces and under that allocator; rounds
of copies of blocks that hold a list, a `with` of a block another variable holds, a `with` that replaces the list and a write into the list through a path, the same two
ways; a chain of a million values freed where a function that walks it by calling itself overflows the stack; and a block that lets go of another family's, the first
release a program builds, which declares no second flag of a release under way. By `DataTests`: the constant and its mark, and no test of the mark in a family without such
a type. Pinned by `ListTests`: the values the counting keeps apart, the name an arm binds among them, strings in every place the lists' programs hold a list, one made in a
`raw` block among them, a function value and a `data` value that holds one read beside a call that replaces them, the function value a call calls beside such a call, a
lambda's list that only its environment holds and the items a query keeps; a system that refuses every request for memory after sixteen, within which a program that makes
and drops lists through every way out of a block, the body of a `void` function and a lambda's environment among them, for 3000 rounds ends, and the same lists all kept do
not; an allocator that makes every freed block inaccessible, under which the values' programs and twenty rounds of the same program print the same lines, and so do the
strings' program and twenty rounds of strings through every way out of a block, and the maps' program and twenty rounds of maps, and the programs of a map's members, loops,
entries kept past a `Clear`, keys, `double` keys, nullable keys and nullable values and of writes into a list's items and `==` on two lists, each read beside the change it
can meet (section 4), and a program of lists and maps in fields written through paths by each `mut` member, beside copies, a block's among them, a query over 100000 items
in five rounds, and in a build for Linux a read and a write on the file a field of a class instance holds, whose argument gives the field another file, by the field's path
and by its name in a method, each through the file the field held when the call began, and which keeps no freed block of more than 262144 bytes, since a kept block stays
readable, so that a write into one freed under it ends the process, and in which every block ends at a page the system makes inaccessible, where its size rounded up to 16
ends, so that a write one byte past the end of a block of 16 bytes, of 300000 and of one `Reallocate` gave as a new block ends the process, and the last byte of each
written does not, and whose `Free` given 8 bytes more or less than its block was allocated with, or the size before `Reallocate` grew the block in place, or `Reallocate`
given another size than the block's, writes one line and ends the process the same way: a check that sees a size written by hand whose block is too small within that
rounding, as HMAC-SHA256's state made 1288 bytes where its code writes 1296, or 264 where the form of pull request K159 writes 272, which the page after the block does not
see; maps made and dropped through every way out of a block, removed, cleared, walked, kept as entries and written into a list's item, for 3000 rounds within the sixteen
pieces, and a map of 1000 entries kept each round not; SipHash-1-3 of three inputs against vectors from outside this repository; the fast hash of the bytes of 41 counts and
of 0 to 5 words against the values of foldhash 0.2.0's source, from a port to C that gives the crate's own values with the folded multiply of a target without a product of
128 bits; two runs of one program that print a map of 20 entries in one order; keys whose fast hash starts their probe at one group, of which the 520th stays on the fast
hash and the 521st moves its map onto SipHash-1-3, two runs then printing two orders with every entry, so too after 1000 keys more grow the switched map, those 1521 keys in
one order under a bound no probe passes, a map made before the switched one and one made after it in one order in two runs, and a copy of the switched map's block, which a
write to a map value that shares it makes, with every entry, 512 and 520 of them with one removed and the next added into its slot, whose lookup passes 64 groups and stays
and 65 and moves, and 600 keys of one group as strings under the allocator that makes every freed block inaccessible; the maps' programs with every map moved onto
SipHash-1-3 at its first insert, under that allocator too; the bytes of a map's first block the system refuses; `random-failed` at a map's first write where the target's
`Random` reports a failure, and a program without a map that runs there; on Linux a map whose keys come from `/dev/urandom` where the system refuses `getrandom` with
`ENOSYS`, and `random-failed` where that file is not there either; the target's own `Release`, after which a write into a freed block of 33554432 bytes, which its header of
16 bytes takes past the 33554432 a thread keeps, ends the process, and under which lists of 70000 items made and dropped for 200 rounds stay within 64 mebibytes of the
system's memory, and the same lists all kept do not, and so for strings of 524288 bytes; the same lists of 70000 items within the sixteen pieces, each round after the first
taking the block the thread kept, and the same lists all kept not; five freed blocks of 8388544 bytes, 8388592 with their headers, of which the thread keeps the four it
freed last, 33554368 bytes, within 33554432, a write into the second and the fifth after their `Free` ending nothing and one into the first ending the process, and a block
of 33554432 bytes freed after them, which goes back itself and sends none of them (issue K1347); a kept block of 33554384 bytes, 33554432 with its header, not given to a
request of less than half its bytes, whose `Free` keeps that request's block and gives the first back to the system, so that a write into the first ends the process, and
given to one of half, whose `Free` keeps it, so that the same write ends nothing; two lists of blocks of 16 and 32 mebibytes, the second grown from 16, within the same 64
on Linux, where it grows in place, and not on Windows, where its old and new block are held at once, and the first one item longer not on either; strings of 1024 bytes made
and dropped for 3000 rounds within the sixteen pieces, and five of them kept each round not; the count `string.Allocate` asks past its limit, lowered in the runtime's text,
and the bytes of a string's block the system refuses; the number of `allocation-failed` past the limit, with the limit lowered in the library's text, for items of 1, 8 and
16 bytes, a padded `data` value, a list and a value of a block type, and for a growth the system refuses, and for an environment; the order of the calls of a `where`'s
condition; the release of such an environment before the `Add` in the IR; `index-out-of-range` for an index below 0, at `Count` and beyond, read and written, the write's
value made before the index is read, and for a write into a list without items; a part of a list outside it or with its ends reversed, and parts at both ends with ends of
`uint` and of `long`; `string.FromUtf8` and `string.FromUtf8Lossy` over 23 sequences, which give what Rust 1.82's `str::from_utf8` and `String::from_utf8_lossy` gave for
them on 2026-10-29, under both allocators; a list that takes over the room `List<T>.Allocate` gave and grows from it, and the pointer of a list without a block; and the
bytes of `allocation-failed` for `List<T>.Allocate` past the limit and refused, for `List<T>.FromRaw` past the limit and for the bytes of a literal refused. The strings'
program and its rounds hold the bytes of a string, a string of bytes, a part of a list of strings and a list made in a `raw` block.

The intrinsics of R18, on x86-64 and on 64-bit Arm (section 13): `Vector64<T>` and `Vector128<T>` are LLVM's vectors of their lanes, `<4 x i32>` for `Vector128<int>`, of 8 and 16 bytes and aligned to them, and a `Vector256<T>` is its two halves of 128 bits, `[2 x <4 x i32>]`, aligned to 16 bytes as every block of memory is, so that one stands in a list, a field or a union without a place of its own. The room of a union with a case that holds a vector of 128 bits is
made of vectors, `[1 x <2 x i64>]`, since LLVM's reader gives a variable made of `i128` 8 bytes of alignment; `Vector128.Create` of one value, of every lane or of two halves, `GetElement`, whose index outside the lanes raises `index-out-of-range` where C# throws, and the `As` conversions, which keep the bits; and the functions of `X86.Sse2`, `X86.Ssse3`, `X86.Sse41`, `X86.Aes`, `X86.Pclmulqdq` and `X86.Sha` that R18's cases and the standard library call, each as LLVM's
instruction or intrinsic for C#'s (`Shuffle` of `X86.Sse2` a `shufflevector`, of `X86.Ssse3` `llvm.x86.ssse3.pshuf.b.128`, `Sha256TwoRounds` `llvm.x86.sha256rnds2`, `CarrylessMultiply` `llvm.x86.pclmulqdq`; `CompareEqual` of `X86.Sse2`, of lanes of 1, 2 and 4 bytes, an `icmp eq` whose lanes are widened to all ones, `And` an `and`, `Xor` an `xor`, and `MoveMask` of bytes the top bits of the lanes as an `i16`, which LLVM turns into `pmovmskb`, each held to .NET's result
by `IntrinsicTests`), an immediate as the instruction reads it (`AlignRight` zeros from 32 bytes on), while a lane of `Extract` past the lanes is `lane-out-of-range` at its line. `ShiftLeftLogical128BitLane` and `ShiftRightLogical128BitLane` of `X86.Sse2` are a `shufflevector` with zeros. On 64-bit Arm they are the functions of `Arm.AdvSimd`, `Arm.Aes`, `Arm.Crc32` and `Arm.Sha256` that the standard library calls, with `Arm.Aes`'s `Decrypt` and `InverseMixColumns`,
`Arm.Crc32`'s `ComputeCrc32C`, the functions of `Arm.Sha1` and those of 64 bits beside them: `Add`, `And`, `Xor`, `CompareEqual`, `LoadVector128` and `Store` are those of x86-64, `Or` an `or`, `AddPairwise` and `MaxPairwise` `llvm.aarch64.neon.addp` and `umaxp` or `smaxp`, `ExtractVector128` and `ReverseElement8` a `shufflevector`, `Arm.Aes.Encrypt` `llvm.aarch64.crypto.aese`, `Arm.Sha256.HashUpdate1` `llvm.aarch64.crypto.sha256h`, `Arm.Crc32.ComputeCrc32` of a `ulong`
`llvm.aarch64.crc32x`, and `PolynomialMultiplyWideningUpper` `llvm.aarch64.neon.pmull64` of the upper lanes, `PolynomialMultiplyWideningLower` of the lower ones, `MultiplyWideningLower` a `mul` of the lanes widened by `zext` or `sext`, `ZeroExtendWideningLower` a `zext`, `ExtractNarrowingLower` a `trunc`, and the functions of `Arm.Sha1` `llvm.aarch64.crypto.sha1c` and its siblings. A test of a class's `IsSupported` is a constant where the CPU of the build answers it:
`true` for a class the CPU has, `X86.Sse2` on every x86-64 CPU and more with `--cpu`, `Arm.AdvSimd` on every 64-bit Arm CPU, `false` for a class of the other architecture. Otherwise it reads the CPU's word, a global that the program's `main` fills once, before the runtime starts and only where a test reads it, on x86-64 from `cpuid`'s leaf 1 (ECX, the low 32 bits) and leaf 7 (EBX, the high 32), on Arm Linux from the kernel's `AT_HWCAP` and `AT_HWCAP2`, and on Arm
Windows with the same bits from the features the system names, as Rust's `std_detect` reads them; the test holds the bits of the class and of every class it derives from. The branch a constant test skips is not compiled, and code that a test of a class of the other architecture guards is never reached. The rest of a block from a statement that a test guards for classes the function being compiled lacks, and the right side of `&&` or `||` that such a test guards, are
compiled as a function of their own, `f.main.guarded.3.1` for line 3 of the top level (a side of a conditional that such a test guards too, at the line of its statement, and in the code of `std/` at the line of the program's statement whose call reached that code, which the queue of functions to emit carries with each function, T40), with LLVM's `target-features` of those classes and every class they derive from after the features clang's driver passes for the CPU,
since a function's features take the place of the driver's; it takes the variables of the function it stands in by their address, and returns how it left: fell through, returned with the value stored for the caller, broke or continued, which the caller then does. A function such a block calls is compiled again for the block's classes, `f.Inner.1.for.X86.Sse41`, and so is every function that copy calls, the runtime's and the standard library's among them, where the
tests the classes answer are constants; a lambda is compiled for the classes of the function it was made in and not again for a block that calls it through its value, and the helpers the emitter writes, `retain` and `release` among them, for the CPU alone. An intrinsic in `raw` that no test guards is a call of a function compiled for its class, `intrinsic.<the function>`, as a Rust intrinsic is a function with its target features, and runs the instruction whether the
CPU has it or not (section 13). The SHA instructions have no VEX form, and LLVM cleans the upper halves of the YMM registers before a call and a return alone, so on a CPU with AVX the first statement of a run that a test of `X86.Sha` guards is preceded by `vzeroupper`: a legacy instruction run while they are dirty pays a transition of the register state, and SHA-256 of 48 MiB built for `raptorlake`, whose hash stored its constants through YMM registers just before its
rounds, took 594 ms without it and 19 ms with it. Once a run, and not in a function the run calls: cleaned at the entry of every function that runs one, the rounds of SHA-256 written as small functions, which LLVM inlines into a loop, took 36 ms. A 256-bit instruction that LLVM writes inside such a run, before a SHA instruction, and one before a SHA instruction in `raw` that no test guards, is not cleaned after. `IntrinsicTests` pins the shapes, the copies, the CPU's
word, the ways out of a guarded block under the fenced allocator, every intrinsic against .NET's `System.Runtime.Intrinsics` on the same lanes, on 64-bit Arm where the job `compiler-arm` runs it, and the SHA-1 functions, which .NET does not have, by compressing a block of SHA-1. Those of its tests, of `HashTests` and of `GcmTests` that run an instruction fail, naming the set, on a machine without SSE4.1, AES, PCLMULQDQ or SHA, on 64-bit Arm without AES, CRC-32 or
SHA-256, the one built for `native` without AVX, the one built for `x86-64-v3` without one of its sets, and the start check's against the machine where fewer than 20 of its table's sets read as present or none reads as missing, since a path no test runs must not look clean; the CPU of the hosted runner the jobs run on is pinned by nothing: HAZARD (#8). A trace and the line tables name a guarded block's function `<function>.guarded`, `main.guarded` (section 13), the
trace from its symbol without the numbers and the line tables as the function's name; a guarded block made in the block adds its own mark, `main.guarded.guarded` (section 13); a lambda made in the block is named after the function the block stands in, `main.lambda`, as its symbol is (section 13, assumed). Both name a copy by its function, `Next` (section 13, assumed): the trace ends the name of the symbol `f.Next.1.for.X86.Sse41` before its `.for.`.

A build for a CPU with sets beyond the baseline checks them at its start (section 13): `main`, the read of the CPU and the read of the run setting are compiled for x86-64's
baseline (`"target-cpu"="x86-64"`), so that nothing compiled for the CPU runs before the check, and `main` calls the read before the runtime starts. The read takes each set
of `CpuSets.Table`, written from LLVM's `sys::getHostCPUFeatures` of the pinned release, as LLVM reads the machine for `native`: the bits of `cpuid`'s leaves, each register
taken as 0 where the CPU has no such leaf, the version of AVX10 from leaf 0x24, and for the sets of AVX, AVX-512, AMX and APX the state XCR0 says the system saves, read by
`xgetbv` only where the CPU says the system turned it on (OSXSAVE). Where a set is missing, or the run setting turned it off, it writes `error: cpu-lacks-set (<the CPU
option>: <the sets>)`, those the CPU lacks first, then a group for each variable that turned sets off, `avx2 turned off by KURZ_INTRINSICS_AVX2`, apart by `; `, on standard
error, through `write` and `_exit` on Linux and `WriteFile` and `ExitProcess` on Windows, and ends with 1. The same read takes the run setting, each variable once, through
`getenv` on Linux and `GetEnvironmentVariableA` on Windows: `KURZ_INTRINSICS=0` clears the bits of every class from the CPU's word, and `KURZ_INTRINSICS_<SET>=0` the class's,
which the test of every class derived from it holds too (the names, and that only `0` acts, are assumed in section 13 and R18). `IntrinsicTests` pins the check against LLVM's
own reading of the machine the suites run on, clang's `native`, for every row of the table at once, that every x86-64 CPU clang 23 knows has only sets the table reads, the
lines of the run setting, and the word it turns off. On a CPU of the test's own, whose `cpuid` and `xgetbv` are functions the test writes into the IR, it pins what that
machine cannot show: a leaf past the CPU's top and a subleaf past leaf 7's last read as 0, the state XCR0 says the system saves, `xgetbv` run only under OSXSAVE, an
alternative bit and AVX10's version. A row whose bits give LLVM's answer on that machine and not on another is held by its reading of LLVM alone.

The atomic types of R19 (section 6), on every target: a view is the pointer `FromPtr` was given, and
each member is one LLVM instruction on the word it points to, aligned to the word's size, as Rust's
`core::sync::atomic` lowers them: `Load` a `load atomic`, `Store` a `store atomic`, `Swap` an
`atomicrmw xchg`, `FetchAdd`, `FetchSub`, `FetchAnd`, `FetchOr` and `FetchXor` an `atomicrmw` of
`add`, `sub`, `and`, `or` and `xor`, an `AtomicPtr<T>`'s `FetchAnd`, `FetchOr` and `FetchXor` on the address as an `i64`,
`CompareExchange` and `CompareExchangeWeak` a `cmpxchg` and a `cmpxchg weak`, whose pair gives the
union's case, and `Fence` a `fence`; a `bool`'s word is a byte that holds 0 or 1, as Rust's
`AtomicBool` holds a `u8`. An order written at the call, or held by a copy of a function as its constant
(T35), is the instruction's own, `Relaxed` LLVM's `monotonic`, and a copy's constant that Rust refuses
raises `invalid-ordering-at-run-time` at the call's line with no `switch`; any other is read when the call runs, by a `switch` over the five values of `MemoryOrder`
to the instruction for each, as Rust's `match` on the order chooses among its intrinsics, and a
choice Rust refuses raises `invalid-ordering-at-run-time` at the call's line (`Emit/Emitter.Atomics.cs`;
`EmitterTests` pins the instructions and the choice). A view crossing into an actor, or out of one as
a waiting call's result, is the checker's `pointer-crosses`, as a pointer's crossing is (U12, R19).

A `parallel` block (Z1) is emitted as one child for each statement, made as an `attempt`'s child is (`ParallelNew`, U46), in
`Emit/Emitter.Parallel.cs`: each statement is a function of its own, `<function>.parallel.<line>.<n>(ptr %env, ptr %out)`, which
gives the result of the function around the block where that is a union, so that a case the statement does not keep leaves
through it, and else nothing, and which writes the values the statement declares into `%out`. Its message runs it on the child's
stack in a heap of its own (`ParallelHeapNew`), into which what the statement takes is copied at its start as a lambda's
environment crosses (`CopyEnvironmentInto`), but for a variable from before the block that the statement takes with `move` (Z5):
the variable is emptied in the code around the block, and where that code is the top-level code (`ParallelInPlace`) the statement
is handed the instance with no copy, a walk at its start (`AdoptInto`) leaving in place each block the instance holds alone and
copying into the statement's heap a block other code holds too, while a free the statement makes of a block of another heap is
put off (`HeapDefers`, `Deferred` in `std/`) to the block's end (`HeapDeferred`), before the code around the block takes over the
statement's heap; in an actor's code, whose fall during the block's wait this build does not make wait for the statement, and in
a statement's, which runs as an actor's child (a block nested in a statement and a function a statement calls among it), the
instance is copied as `copy` copies it and the caller's is let go of; and an instance of a class with derived classes, a map, a
`data` value held in a block and a `weak` reference that the moved instance reaches are copied whole, the copy of a `weak`
reference pointing at the copy of its target, null where the moved instance does not hold its target. It ends the child's
children before it sets the reply, as an `attempt`'s message does (`ChildrenEnded`). The code around the block queues every
statement with one clock (`ParallelNow`, `ParallelQueued`) and waits on each in the order they are written (`ParallelWaited`),
and then, where every statement ran to its end, takes over each statement's heap (`std.HeapTake`) and declares the values in the
scope around the block, so that they live to the end of that scope with no copy (Z2); where the earliest case a statement does
not keep leaves, the values of the other statements are let go of first (Z6); and where a statement crashed, ended or was dropped
at its deadline, it takes over the heaps of those that ran, frees the others and raises, at that statement's line, the crash of
the earliest such statement (`ParallelCrashed`), `actor-gone` or `call-timeout` (Z7). A fall of the code while it waits on a
statement, a crash of a call of its chain, takes the replies of the statements after it off their messages (`ParallelUnhooked`),
since their replies stand in the frame the fall gives back. The one statement of a block of one is emitted as a child too, so
that an actor it spawns ends with it (Z1), and such a block splits no work: alone, it makes a program read no `KURZ_THREADS`
(U35). What this build leaves: a statement's heap that the fall finds unstarted, or answered and not taken, is not freed; and the
trace of a statement's crash names the code's frames at the statement's line, not the statement's own (issue
K525).

The deadline of a `within` block around a `parallel` block stops its statements (Z15; issue 39). The code around the block reads that deadline once
(`ParallelDeadline`): the top-level code's block, or the running message's with its chain's, or, in a statement, the statement's own, 0 for none; each
statement's child holds it (`ParallelNew`), and a statement's message is dropped at its queueing or before its child takes it by that deadline alone
(`DropDeadline`), not by the chain's deadline the message keeps for the calls its code makes, so that a caller's deadline drops no statement of a called
actor's block, on one thread either (U38). What that costs is kept so. Each statement is emitted twice, two copies and no cost
at run time: its function, whose loops test nothing, and the copy `<function>.parallel.<line>.<n>.bounded(ptr %env, ptr %out, ptr %stop)`; the
function of the statement's message asks the runtime for the statement's flag (`StatementFlag`), null where no deadline bounds the statement, and calls
the copy with the flag or the function without one. In the copy, each loop written in the statement, a `while`, a `loop`, a range, a list's, a map's and a
file's lines, loads the flag at its turn, the block a `continue` reaches too, an atomic load, which stays at its turn where a plain one is moved out of a
loop that writes no memory, and only where the flag is set calls `ParallelTurn`, which raises `call-timeout`; no loop of another
function tests anything. The flag is the first word of a block of 64 bytes cut from pages that are never given back (`StopNew`), on a list
under one lock, given back at the child's end (`StopLeft` in `EndActor`). The timer is one thread of the process beside the scheduler's (`StopTimer`), as
Go's `sysmon` is a thread with no scheduler under it, since the thread that runs a statement's loop reaches no turn of the scheduler, on one thread too,
where a timer wheel that a parking worker turns, as Tokio's, would never fire; the first flag starts it (`sys.ThreadNew`: `pthread_create` on Linux,
`CreateThread` on Windows, with no system call by its number), so that a program with no such statement has no such thread. At each of its turns it reads
the clock once, sets each flag whose deadline passed and sleeps to the first deadline left, at most 1 ms (`StopTick`), so that a flag made during its
sleep is set at most that long after its deadline, beside what the system adds to a sleep; with no flag left it sleeps on its word (`sys.LockWait`) to the
first new flag. Where the system refuses the thread, each flag is made set and `ParallelTurn` reads the clock at each turn. The child of a `fork` has none
of its parent's threads, the timer's among them, so that the first flag of a process registers three functions for a `fork` (`sys.ForkWatch`:
`pthread_atfork` on Linux, nothing on Windows, which has no `fork`): before the `fork` the thread that forks takes the lock of the flags (`StopForking`),
so that no thread the child lacks holds it there, the parent lets it go (`StopForkLeft`), and the child lets it go too (`StopForked`). The child starts no
thread: a kernel timer sets each of its flags, and the parent keeps its thread. `StopForked` sets the timer's word to 4, and from there each flag of that
process arms a kernel timer for its deadline (`sys.StopArm` in `runtime/linux/linux.kz`): `timer_create` on the monotonic clock and `timer_settime`, each
made by its number, which each architecture's file gives and the common runtime hands on (`TimerMakeCall`, `TimerSetCall`: 222 and 223 on x86-64, 107 and
110 on AArch64), the timer's signal sent to the process with the flag's block as its value. The handler (`OnStop`, installed by `sigaction` at the first
such flag of the process, with `SA_SIGINFO`, `SA_ONSTACK` and `SA_RESTART`) sets the flag by one atomic store and calls nothing; a signal of that number
which no timer sent sets nothing. A flag that stands unset at the `fork` gets its timer in `StopForked`, for what is left to its deadline. A block keeps
its timer, its id and the process that made it in the block's fifth and sixth words: the flag's end disarms it (`StopLeft`, `sys.StopDisarm`) and the flag
made of the block after that arms it again, so that a flag costs a system call at its start and one at its end, and the child of a child makes its timers
again (`sys.StopChild`). A process that never is the child of a `fork` installs no handler and makes no kernel timer, and Windows, which has no `fork`,
has neither. The signal is 40, a real-time signal, the block of 64 bytes is one layout of a flag in the parent and in the child, and the kernel timer runs
by the system's clock, so that an `advance` of a test in such a child moves no timer that is armed. Assumed in section 6, as the build reads it: the
signal is taken at the child's first flag, so that a handler a program installs there for 40 through C replaces the runtime's and nothing sets that
child's flags; the system bounds the timers of a process (`RLIMIT_SIGPENDING`), which are as many as the most flags that stood at one moment, and a timer
it refuses makes the flag set from its start, each turn reading the clock; `epoll_wait` and `nanosleep`, which `SA_RESTART` does not start again, end with
`EINTR`, which `PollWait` answers with no event and `Sleep` with a sleep of what is left; a signal the timer sent before its disarm is handled before the
disarm returns in a process of one thread, as a child is at its start, and where the child started threads of its own, one handled on another thread can
set the flag made of the block after it early, each turn of that flag's loop then reading the clock and stopping at the flag's own deadline. The case
`parallel/deadline-fork.kz` holds a flag the child makes and a flag that stands at the `fork`, and `parallel/deadline-fork-no-thread.kz` reads in the
parent and in the child whether the process has a second thread, a handler for the signal and a kernel timer, and holds a wait in the poller that the
signal ends and the runtime makes again. Measured on Linux x86-64 in a release build, the least of 5 runs: outside any `within` block a sum over 1e9 turns
in a statement takes 0 ms, folded away as in a build with no deadline (217 ms with a compare and a branch at each turn in one copy), and an xor over 1e9
turns 46 ms (116 ms in a build with no deadline, 186 ms with the compare); under `within 100s`, 1e8 turns of either take 22 ms, about 0.2 ns a turn (1082
ms with a read of the clock at each turn, about 11 ns a turn). A call's wait, a call queued past its deadline, a sleep (`Slept`, which a statement's
deadline cuts short) and every other wait the deadline cuts (`WaitCut`: a socket's, one on the pool, a name's lookup among them, one for a child) raise
through `TimedOut`, which marks the statement's child stopped where the deadline that passed is the statement's own; the crash of that child carries the
mark into the reply beside the crash (`StopMarked`, in `Fell` and `FallAnswering`), and the code around the block, where the statement written first that
did not end has the mark, or was dropped or met at its queueing with a deadline set, frees the crash and raises `call-timeout` at the block's line through
`TimedOut` too, so that a block in a statement stops that statement. What this build leaves: a loop of a function a statement calls, of a lambda, of a
guarded block or of an `attempt` in it, of `std/` and of the runtime tests no deadline, so that a statement stuck there stops at its first wait or at the
turn of its own loop after it, if any; and the deadline of a `within` block around an `attempt` or a call reaches the code inside it as its chain's
deadline, which bounds its calls and waits and no turn of its loops.

A parallel view (Z9) is emitted where it is read (Z10), on the caller's thread: `ForEach` calls its body on
each item in the input's order (`Emit/Emitter.ParallelView.cs`), a `for` loop reads the view's list as a
list's loop does, and a query over a view is emitted as the query over its list is, but that a `for` over
it makes the query's list first and then walks that. No thread, split or heap is made for the view (issue
K525; the record's section 6, "Threads").

### A `static` field computed at its first read

A `static` field whose initial value is no constant (K20, `Emit/Emitter.Statics.cs`) is two globals: its value, and an entry of
64 bytes of the runtime's, whose first word says whether the value stands. A read loads that word with acquire and
compares it with 1; where it is another, it calls the field's own function, kept out of line and marked `cold`, with the file and
the line of the read. That function asks the runtime (`StaticEntered` in `runtime/common/runtime.kz`), which gives
the computation to one reader, lets every other thread sleep on the word, raises `static-reentry` where the
thread that computes the field is the reader's own or waits for it, and raises the kept failure of a field that
failed (`StaticFailed`). The reader that computes runs the initial value's code and copies what it gave into a heap
of its own that lives as long as the process (`StaticHeapNew`), each block with the count of a constant, -2^63, so
that a read takes no count and no thread writes one, and stores the value and then the word (`StaticLanded`).
A value with no block, a number among them, needs no heap and no copy.

Before each wait the emitted code calls `StaticWaits` where the program has such a field, a load and a branch,
which raises `static-wait-at-run-time` in the code of an initial value; a program with none holds neither the
calls nor the functions. A crash in that code keeps its id, its place, its text and a copy of the value a `throw`
gave (`StaticKept`), for each field the thread was computing. The entries of a `fork`'s child whose thread the child lacks are
taken as never begun (`StaticLost`, by a count of the forks in each entry).

### The tests and `check`

`check condition` (Y6) is emitted in every build: its condition, and where it is one of the six
comparisons whose sides show their values, each side once, compared as the comparison compares them; on
the path of its failure the runtime's `CheckFailed` gets the condition's text, the values after it in
parentheses, `names.Count == 2 (3 == 2)`, and the file and the line as constants, and crashes the actor
that runs it, at the top level the end of the process with `error: check-failed at <file>:<n>:` and the
text on the line after it. That path takes a count of each counted side before it makes the texts, since
the `Text()` of one side may assign the place the other was read through, a `mut` parameter's, whose read
takes no count, and lets go of them once the text is joined (`ListTests`, the line `check-operands-fenced`). A `test` block emits nothing in the build of
`kurz build`, `kurz run` and `kurz exec`. In the build of `kurz test` the top-level code is the
table of the tests, each test's function, its name as written, its line, the FNV-1a hash of its name, its index and its row's, an entry for each row of a test with rows (Y17), the reads of the
run's seed, with which the runtime makes that hash exclusive-or for the test's own (Y11), and of `KURZ_TEST`, and a call of the runtime's
`RunTests`, which runs the one test `KURZ_TEST` names, its generators started from its seed, and writes its line and its words
and no counts, or, where the variable is not set, every test under the run's seed with the counts (Y12); it runs each test in an actor of its own, a child of the top-level code with the policy
`stop`, by one message with no deadline (D6), and waits for it as the top-level code waits for a call
(`RootWait`, the loop `Wait` runs). The test passes where the actor answered, and fails where it crashed,
the words of its crash kept for the line under `FAILED` and no log line written for it (F1, F3), or where
the wait found nothing left to run, `deadlock at <file>:<the test's line>` (F5), or the place of the
call an actor's start keeps out where that call closes the loop, which `TestRan` looks for as `Wait`
does (`Kept`, U22, U52) and `RunTests` names (Y5), and where more than one closes it, the lines of
`KeptLines` as the top-level code's error writes them, each indented by four spaces. Then every actor the
test made ends at once, parked ones too (F6): the records of the run queue, each activation's stack back
in the pool with its open copy sessions ended, the stack a pending block keeps, every heap, the heaps of
messages, the timers, the pauses and the deadline of the top-level code's `within`, so that no timer and
no message heap names a heap freed; in a run of every test the numbers of actors go on counting (U2), and a test's own process
numbers them from 1 (Y12). A socket or a file a
test's actors hold at that end stays open, as nothing of an actor's end closes one (F22). A value for the run (Y15) is a global
of the module, which a test's read finds as it finds a `static`'s. Before `RunTests` the top-level code of that build computes the
values, computes and writes them, or reads them, as the runtime's `ValuesMode` says of the two variables
(`Emit/Emitter.RunValues.cs`). A value that holds no block is written as its bytes in memory; a string, a list and a map as
their count and what they hold; a block of a `data` value as the number of its type and its fields; a union as its tag and its
case. The insides of a list and of a block wait on the work list of the copies, taken last first by both sides, so that a chain
of any length takes no stack, and a map's entries are set again under the hash of the process that reads them. A block that two
paths reach is written once for each path, so that the copy a test reads shares less than the value did. The test's own
actor is named `test` (F2), a name no log line shows, since its crash writes none (F3). `ActorTests`
holds the end of a test's actors and the bound of a test's message, `TestRunnerTests` the runner's order, its count of
processes, its reading of a process, a test's seed and bound, and the run of the test `KURZ_TEST` names, `CommandTests` what the
command writes, and the corpus's `tests/` cases what a case of `kurz test` shows (E3).

### Contracts

A function's `requires` (I1, I2) is emitted after its parameters take their slots and before its body,
each clause in the order written, and its `ensures` at each return (`Emit/Emitter.Contracts.cs`): the
value of a `return`, of a `=>` body and of a `return` inside a block the emitter makes a function of its
own, which returns for the function around it, is stored in a slot that `result` names, and every
`ensures` is checked there before the function lets go of its variables, at the end of a body that gives
nothing too; of a function with outcomes, at a return whose case is the success alone, `result` holding
the success's value (I4). A method checks the clauses it takes from the methods it implements or
overrides beside its own, and a constructor its `requires` before what it runs and its `ensures` at its
end (I4). Each clause is emitted as `check` is, with the runtime's `ContractFailed` on the path of its
failure, its text the clause's kind and its function before its condition, `requires of First:
xs.Count > 0 (0 > 0)`, at the clause's line, in every build, the release build among them (I2). A throw
out of the function and a crash in it check no `ensures`. `ContractTests` holds the words, the order and
the returns, and the corpus's `contracts/` cases what a program prints.

### What the emitter does not emit

A program that uses one of these gets one `not supported` at the construct's line, in the checker's shape, and no executable: a generic `data` type whose fields name it with ever larger type arguments (T19, T34), an instance of one with a base whose type argument nests more than 24 types deep, one whose `Text()` makes a value of it with a larger type argument, or whose methods and a generic class's do so in turn, a cycle the checker's walk of the calls does not read (D16, T19, T34), an arm of an interface on a value of an interface, and the text of a thrown value of an interface, where a generic class implements the interface the value has, whose copies the emitter makes where it first needs them (C4, O7, T19), `SizeOf<T>()` of a `data` type or a union (R14), a pointer to a union that is no counted block or to a `data` value that takes no byte, where a pointer to a type that is or holds a counted block is `counted-pointee` in both (R10), a `mut` parameter
given anything but a variable, a path of `data` fields from one or a `mut` field named alone in its method, a `mut` parameter given a path of fields from a `mut` field named alone in its method, a `mut` parameter given a path of `data` fields that holds or ends at a `weak` field, a `mut` parameter given a `weak` field named alone in its method, which the checker types as the strong `T?` its read gives (R3), so that a callee of `mut T?` would write a strong reference into the field's weak place *(assumed, M7)*, each of these with a text that names its form, an item of a list and an entry of a map sharing one text that names both *(assumed, M7)*, and a `mut` parameter of a lambda (M7), a `label` operand of an `asm` and an `asm` output into an item of a list or a map (R11), and on a 64-bit Arm machine an `asm`, whose operands the checker reads for x86-64 alone (R11), where a `naked` function, whose operands are `sym` and `const` alone, builds (R12), a `break`
with a value out of a guarded block, whose function holds no slot of the `loop` its caller runs (C11), a `break` or a `continue` with a label out of a guarded block to a loop around the loop the block stands in, which its function does not hold (C12), and a construct of the other chapters the checker does not read. The line is the one where code first needs the construct or the type, in the words of the part the emitter does not lay out, so a declaration no code reaches builds. The reference counting of section 3 is emitted for lists, strings, maps, the environments of lambdas, instances of classes, values of block types and the values that hold them (above), and a plain value and a union take no count of their own. Retired with the counts of section 3: the rule under which the memory of a value of a block type was never given back. The `not supported` of an instance of a class such a
value holds gave that as its one reason, and it is lifted, since the end of a block lets go of every counted field it holds *(assumed: a decision of the compiler)*. The corpus runner lists every case the checker reads in full and the emitter does not emit, 3 of the 299 cases that expect a run, with the words the emitter says, and refuses a stale entry; the 37 the checker says `not supported` to are held by the checker's theory and not built. On Windows it neither builds nor runs the cases of `LinuxCCases`, which call a function of Linux's C library through `extern "C"`, whose name the link of a build for Windows refuses (R16), each a case that expects a run, declares such a function and is laid out for Windows, or the list refuses it as stale; on every other system it does the same with the cases of `WindowsCCases`, which call a function of `kernel32`. The handler of a stack overflow is built on Linux and
not on Windows, where a stack overflow ends the program as the system ends it and not with its error line (section 6), so there `outcomes/stack-overflow.kz` and `actors/crash-overflow-restarts.kz`, whose `system:` line names Linux, are built and not run (chapter 0). The cases of `RunTests.LinuxCCases` call a function of Linux's C library through `extern "C"` that no library of Windows holds, `parallel/deadline-fork.kz` `fork` and `waitpid`, `system/park-file-fork-done.kz` `mkfifo`, `fcntl`, `poll`, `usleep`, `__errno_location`, `fork` and `waitpid`: the runner builds and runs them on Linux alone. On Windows the runtime's `Start` sets the guarantee of the main thread's stack, the room the system keeps on it for the handling of its overflow, to 0x5000 bytes, 20 KiB of the 1 MiB the linker reserves for it, as Rust's standard library does at its start, and a program whose request the system refuses carries on with the system's own room, as Rust's released
library does (section 2); `TraceTests.A_program_on_Windows_starts_with_the_guarantee_of_its_main_threads_stack_set_to_0x5000_bytes` reads the guarantee in force on Windows and on Linux compiles the program alone.

The worker threads of section 6 (U35) run on Linux and on Windows, as many as `KURZ_THREADS` sets or, where it is not set, as the cores the process may use (section 6), where that count is more than 1. A
program that ran every actor on the main thread sees three things change, and `KURZ_THREADS=1` runs it so again: the actors that are ready no longer run first in, first out, a message still running on a
worker thread when the top-level code ends is cut (U13), and memory grows by each worker's record, poller and `eventfd` and by the heap of its own of each message (`MessageHeapNew`). A worker maps the page
its clock is read into at its start (`sys.StatusMapped`, in `WorkerMain`), and the system's refusal of it ends the start with `thread-refused` as a refused record does, while a page refused at the main
thread's first read of the clock ends the process with `allocation-failed (4096 bytes)` (`PauseClock`). The main thread runs the top-level code alone and sleeps in its poller while it waits (`RootSlept`).
Each worker takes an actor from the queue of its thread that nobody steals, which holds the actors whose activation parked on it, then from its slot of the actor woken last, from its ring of 256 slots, as
tokio's `queue::Local`, and from the shared queue, which it reads first at every 61st turn, and after three turns in a row from the first two (`TurnsAhead`) it takes one from the others before them, the
slot's actor put at the end of the ring (`Others`; issue K1176), and else steals half of another worker's ring, or its slot 3 µs after it saw an actor there, as Go's `runqgrab` waits before it takes the
`runnext` of a running P (`WorkerTurn`, `NextActor`, `StealInto`, `Stolen`, `SlotWait`). On worker threads a wake of an actor that a thread holds or whose constructor runs marks it NOTIFIED and puts no entry
in, as tokio's waker of a running task marks it notified (`Wake`, `LeftToHolder`). A worker with nothing to take spins for 20 µs before it parks, where fewer than half the workers look for work, marked as
one that looks, so that an actor put where any worker can take it wakes no parked worker meanwhile, each turn of the spin a turn of the worker with the hint of a spin to the core, as Go's runtime keeps
spinning threads and tokio a searching worker (for the bound, the half and a spinner that counts as one with work, 2026-11-27: `Spun`, `SpinBound`, `sys.SpinHint`). It then parks in a poller of its own, with
timers of its own, and another thread wakes it through its `eventfd`, as a restart's pause that ends first of all wakes one parked worker, whose park reads the time of the first pause again, since the
decision of a block that the top-level code runs makes its pause on the main thread (`Pause`, `NotifyOne`, `WorkerPark`); the last worker to park with nothing pending, no activation asleep, no registration
of its poller and no restart's pause, wakes the main thread, whose wait then raises `deadlock` (`WorkerPark`, `RootSlept`), a worker counting itself so only after its last look at its queues found nothing,
so that the main thread counts no worker that goes on with an actor. A message's arguments are copied into the receiver's heap at its turn, and a result, the value of an `attempt`'s block among them (issue
K684), into the waiter's heap as its wait returns (T17 1: `MessageQueued`, `Adopted`, `ResultHeap`, `ResultOwn`); an ended actor's first page is freed once every thread passed a turn since (T16 2), and a
message's heap of its own when the message ends, its memory taken back the same way, once every thread passed a turn since (`Deferred`, `Reclaimed`, `Reclaims`), a worker storing the epoch at its turn with a
fence of sequential consistency after it (`WorkerTurn`), as the main thread's pin does; a worker that parks puts its list of the frees on the scheduler's with one compare-exchange, its epoch the largest
count before it counts itself parked, and a thread that makes frees takes that list with one exchange, the main thread among them, its epoch stored anew as a send's pin stores it, after a block or an
`attempt` of the top-level code left a free (`RootSlept`; issues K1164 and K1023) and where its wait finds nothing left to run, before it raises `deadlock`, as crossbeam-epoch pushes a thread's bag of garbage
to its global queue (`Flushed`, `LeftFrees`, `FreeKept`, `RootReclaimed`; `ThreadsTests` holds the order of a call pushed after the end's drain, in which the free waited on a parked worker's list and the
wait raised `deadlock`); the main thread reading the block of its call's message after the push only under the lock of the process, where its wait found nothing left to run (`Answer`), and holding its epoch
around a `send` or a call of the top-level code (`Pinned`). A message on one thread pays, at each form on its path that only the worker threads go on in, the test of the worker threads, a load and a branch,
and no call: the main thread takes an actor with `RunOne`, which holds none of them, and a worker with `RunTake`; the emitter marks the forms that only the worker threads reach, which the path of one thread
calls after a test, `noinline` and `cold` (`Emitter.WorkerForms`), and the helpers of that path that the worker threads call too `alwaysinline` (`Emitter.InLine`), as LLVM put each into its callers while the
build had no worker threads, which `ThreadsTests` reads in the IR of one thread that clang optimises with `-O2`, as a release build optimises it. `ThreadsTests` runs these on four worker threads: calls and
sends that cross strings and lists between heaps, the order of one sender's messages, a sleep, a `deadlock` and a start whose `eventfd` the system refuses. A crash, its escalation and its restart, the end of
an actor and of its children and the decision of a block of `on crash` hold only the actors they touch (section 6): the thread that runs an actor's crash holds that actor, and the end of its children holds
each child before it ends it, a child that runs waiting for its holder to let go of it (`HeldAlone`, `EndChildren`); a fall ends the children before it answers the calls its activations run `callee crashed`,
so that a caller the answer wakes finds each child ended or ending (`Fall`, U13). A crash that passes up, an escalation or the `restart-limit` of a `max N in`, goes to the supervisor as a signal, a block in
a heap of its own pushed on the supervisor's queue of blocks before the fall of the actor that sends it, moved to the front of its inbox before its blocks and taken before its messages, as a BEAM process
handles its signals before its messages and Akka keeps its system messages ahead of the mailbox (`Forwarded`, `SignalPushed`, `Moved`, `Signaled`), and dropped with its log line in its sender's name where
the supervisor waits for its restart or for a block's decision (`SignalLeft`). The walk of a `deadlock` runs with no lock and confirms a loop it found under the lock of the process (`LoopHeld`) while
the wait's own reply has no answer, since an answer its callee gave on another thread before the lock ends the loop, which the wait of the top-level code that finds nothing left to run takes too (`Kept`,
`Stuck`), and nothing else takes (`WorldTaken`). A wait on the fill of a cache's entry that other code runs walks so too (`WaitParked`): the lock waits for the running turn of every other thread to end, and
a wait that took it for its first walk held up every actor meanwhile (issue K767). A wait can end while the walk reads it, and its block is then memory its actor uses for something else (issue K1257). So an
activation counts its waits, the count odd while one stands (`WaitBegun`, `WaitEnded`), and the walk reads it before and after the block (`WaitRead`); the block stands on the activation's own stack, a
cache's waiter too (`CacheShared`), and a stack whose pages past the depth of the trim would go is put back once every thread passed a turn where a walk is under way on some thread (`Walked`, `Give`), and at
once where none is. The end of the process that the top-level code takes from a worker's crash is made by the main thread, whose stack holds the calls the trace names (`EndHanded`, `RootEnded`), at its turn
in its wait, at its following read of a record or at its end. `RunTests` runs the cases of a crash, its log line, its escalation, its restart, the blocks of `on crash`, `attempt`, `per node` and the walk of
a `deadlock` on four worker threads, held to their headers, built for tests and built for release, where the trace alone is not held, and `ThreadsTests` the end of a crashed supervisor's children, a crash
whose restart a long message of another worker does not hold back, an escalation and a `restart-limit` that reach the supervisor as signals, a loop that two actors close at once, which raises one `deadlock`,
and a walk that meets an actor whose top activation ended after the line went on from it, which reads that activation once and tests it for null (`Along`), the header it names staying mapped under the
walking thread's epoch (`WorkerTurn`), a stack the pool takes back keeping its header mapped (`Give`) and one past the pool, or given by the main thread, which has none, freed once every thread passed a turn
(`Deferred`), a walk that meets waits that end while it reads them, two readers that close a loop of two caches at once, which raises one `deadlock`, and a reader that joins a fill and holds up no other
actor. What is not built on worker threads, each a reading of the code that no run checks (inferred): a timeout of a call while its callee copies the result leaks that result's heap; the reference that a
`per node` lookup of the top-level code gives is read after its pin (`PerFind`); the offset that a test's `advance` adds to the clock (`ahead`) is a plain word that `Advance` writes while another worker
reads it with no order; and a main thread whose code calls nothing of the runtime takes no end a worker handed it. The process ends with every actor's heap held, freeing none, and the end of the process
gives the memory back (section 6: `EndActors`). A build for Windows starts them as a build for Linux does, its `Cores` the processors of the process's affinity, capped by its job's CPU limit rounded up, as
.NET's `Environment.ProcessorCount` counts them (U35; section 6, against the processors `GetSystemInfo` counts), each worker waiting on its completion port (the poller of Windows) and its stack given the
guarantee of 0x5000 bytes at its start (`ThreadStart`), and `EmitterTests` holds those calls; the `compiler-windows` job runs the corpus there on the cores of its runner, and the cases of `CrashPathCases` on
four worker threads. The `compiler-arm` job runs the suites of the actors' stacks on AArch64, and none of its tests checks the orders of the atomic operations of the worker threads; no ThreadSanitizer job
checks them, and no run under a CPU quota of a control group or a CPU limit of a job, nor on a machine of more than one processor group, checks their count.

Of section 6 the emitter builds, in a program on one thread, the actors of that thread, each message run to its end or to a wait that parks it, and no case shows where a program it builds differs from the section: in a program on one thread every actor runs on the one thread the runtime runs, each message on a stack of its
own ("The runtime"), its state word, and the choice of the one owner of each reply of its calls by a swap, changed by atomic operations that hold on any number of threads ("What the emitter emits"), while the lifetimes of the message a crash's swap reads and of the record of the waiter's actor, which the owner of a reply reads after its store, hold where no
worker thread runs, in a program on one thread with no line `threads` (U35): the start of a program built for Linux or for Windows with a `spawn`, or a `parallel` block of two or more statements (Z1), reads `KURZ_THREADS` and ends with `threads-variable` where U35 refuses its value, `0` among them, and otherwise keeps the count it gives, or the cores the
process may use where it is not set, counted on Linux as Rust 1.82.0's `available_parallelism` counts them there, its affinity and the CPU quota of its control group, and on Windows as .NET's `Environment.ProcessorCount` counts them there, its affinity and the CPU limit of its job, where Rust counts the processors `GetSystemInfo` counts (`ThreadsRead`,
`Cores`), and starts that many worker threads at its first `spawn` or statement of such a block where that count is more than 1 (`workersAsked`, `WorkersStart`; the paragraph of the worker threads), a program run with `KURZ_THREADS` set to 1 or in a process that may use one core, and every test of `kurz test`, running every actor on the main thread, as a
case marked `// threads: 1` runs; `ActorTests`, whose programs hold the actors of that one thread, runs each with `KURZ_THREADS` set to 1, and so does the fenced program of `ListTests` whose expectation follows that thread's order; the compiler reads no line `threads = N` of `project.kz`, and in a program on one thread the top-level code's wait runs the
scheduler in place on the main thread's stack, as U35 has it for a count of 1, where U18 has the main thread sleep beside the worker threads, and messages run only while the top-level code waits for a call's result, one message of each actor in turn, so that a `send` made after the last call that waits does not run, and a message parked in a wait when the
top-level code ends does not go on (U13); of section 6's deadlocks the build makes layer 1 (U17) and the `deadlock` of a wait of the top-level code that nothing can end (U18), and the checker layer 2, the compile error `call-loop` on every program that declares an actor (U56 to U58), with the warning `vouch-unneeded` (U59), which the walk of the throw sets
(`ThrowSets.ActorsCode`) and `Semantics/CallLoops.cs` read, and the runtime layer 3 (U60 to U65): each wait of an actor follows the wait line from the callee its reply names (`Looped`) before it parks, the line ending at an actor whose top activation sleeps or waits in the poller, a wait that no line follows (`Onward`), and the waiter whose wait closes a
loop raises `deadlock` at its call with the loop's waits below its error line (`LoopText`, `Deadlocked`); a crash whose block waits behind its supervisor, an edge that no park walks, follows the line from the supervisor's waiting call and marks that wait where the line leads back, and the wait walks the line again as it goes on and raises so, on one thread
and on worker threads (`LoopClosed`, `Closed`); a loop that layer 3 does not see ends at U18 where the top-level code waits on it, a loop that a call an actor's start keeps out closes at the line of that call with no walk (`Kept`; U22, U64), and any other such loop, which no known case reaches, with its waits under the error line, which one walk from the
top-level code's call finds (`Stuck`; U64), and else stays to the bound of a call in it (U36) or the end of the program; a call of a message whose `when` does not hold (U67) goes from the method back to the runtime (`NotYet`), which keeps it in a ring of its own in the actor's record (`SetAside`) and puts that ring in front of the inbox, in its order, after
each message of the actor, each block that ran in it and each crash of it (`LookAgain`, `AskedAgain`; U68), so that the calls are asked again, but for those of a method whose condition names no parameter and was found not to hold since: of the first 32 such methods of a type, each has a bit in the call's table and in the record, and its other calls go back
unasked in one walk (`AsideAlike`); the calls whose deadline passed leave the ring where as many were added as it held at the last such sweep, 64 at least (`AsideSwept`); what a condition does beside reading (U69) the checker finds on the graph of the calls (`CallLoops.Conditions`), and the compiler written in Kurz from what the emission of each function
noted (`Does` and `WhenEffects` in `compiler/kz/when.kz`); a crash in a message is the crash of its actor (U19): the runtime stores it in the activation's header and switches to the scheduler's stack, frees the actor's heap whole but for its first block, the record and the state, copies the messages of its inbox into a new heap, ends the open copy sessions
of its activations, unhooks the reply each parked activation waits on by the swap of `ReplyTaken`, or, where the callee took it first, waits for its word, answers each waiting caller `callee-crashed` (U20), ends the actor's children after their current message (U13, U21), writes one log line (U24) and restarts the actor after a pause of 100 ms that doubles
up to 30 s, run by the top-level code's wait, which sleeps while only a pause is left (U22, U23); the emitted `spawn` keeps a copy of the constructor's arguments in the spawner's heap and makes the function that constructs the state again from them, and each call site of a message gets a table of the function that runs it and the one that copies it into a
new heap. Chapter 0's line `// threads: 1`, on a case whose output follows one thread's order, is read by `tools/lint_reference.py` and by the corpus runner's reading of a header (`CaseHeader`), each refusing another count, and the runner runs such a case with `KURZ_THREADS` set to 1, and builds one that runs its tests ordered (Y11), so that the build runs
every actor on its one thread, the ready actors first in, first out, the top-level code's wait running them, which is U35's order for such a case, under the seed 0 that the runner gives every case of `kurz test`, and on Windows too. A message any of whose arguments can wait, one that runs a call anywhere in it, is built in a heap of its own
(`MessageHeapNew`) and at its queueing copied by that copy into the heap its actor has then, its own heap freed, as Erlang builds a message in the sender's heap and copies it into the receiver's at its send: the wait lets the actor crash, which frees or empties the heap taken before it, that the arguments and the message would have gone into (U21), or end
(U13), and where it ended the copy goes into its caller's heap and its queueing raises `actor-gone` (`ActorHeap`; U6, U20); the crash of the actor whose code builds it frees that heap with its own. Where no argument can wait, the message is built in its actor's heap. A `spawn` makes the new actor's heap just before its first argument that crosses into it, or
after its last argument where none crosses, so that a raise before that point finds no heap (section 6); the heap is listed so with the actor whose code spawns where that first crossing argument, or one after it, can raise or wait (`SpawnHeapNew`), so that the crash of that actor at such a raise frees it with the copies made into it, and it leaves
that list once the last argument is evaluated, before `ActorNew` takes the actor's number and slot (section 6). The words of a policy after `spawn` and after a type's name, the type's default, which a `spawn`'s own wins over (U25 to U27), are built: the emitted `spawn` gives the runtime its policy in the block of its restart, which a `stop` leaves out
and whose function an `escalate` leaves null, and a block of the knobs in the supervisor's heap only where `after` or `max N in` is written, so that an actor that writes neither keeps one word for them; `stop` ends the actor after its log line as an end does, so that a call after the stop, and one queued in its inbox, raises `actor-gone`; `escalate` writes
no line and crashes the supervisor with the crash whole, ending its other children, and at the root ends the process with the child's error line and the trace of the child's stack, a crash passed into an actor whose constructor runs at its `spawn` going on to its spawner; `after` sets the first pause; and `max N in` keeps the times of the crashes in the
window in a ring in the supervisor's heap, which grows by doubling up to N, the crash that finds N there writing its line, ending the actor and crashing the supervisor with `restart-limit` at the line of the `spawn`, at the root the end of the process with the trace of the top-level code where it waits. The block `on crash (c) { ... }`, after `spawn` and
after a type's name, is built (U28 to U34): the emitted `spawn` gives the runtime the block's function, made after the `spawn`'s arguments ran, as the checker reads the block after them, and the values it took in the block of its restart, and keeps the copy of the arguments a restart constructs from; at the crash of an actor whose supervisor's policy is a
block, the runtime copies the crash's id and text and the thrown value into the supervisor's heap, the value by the crossing copy of its type (U12), a thrown `null` holding none, before the child's heap is freed, keeps the stack the child raised on but at a stack overflow, which the crash's activation marks, leaves the child in a state in which it takes no
message, and puts the block's message at the front of the supervisor's inbox, after the block messages already there, or, at the top level, on a list that the top-level code's wait runs before it goes on; the block's function makes the `Crashed` value from the copies, a run-time error's `RuntimeError` by `RuntimeErrorOf` of `std/` from its id and its detail,
and gives the runtime its decision (after which it frees the copy of the thrown value, but at an `escalate`, where the supervisor's own crash copies the value from there, `Escalates`), which it acts on as on the words of a policy, writing the log line at `restart` and at `stop` and, at an `escalate` to the top level, switching back to the kept stack for the
child's error line and its trace, which a function kept out of line writes (`EndsEscalated`), since the main thread goes on there in a function that began in another thread, and an `escalate` through a second block hands that stack on; a supervisor's crash or end, and the end of the top-level code, drop its pending blocks and end their children. On Linux the
`Crashed` value of a stack overflow holds an empty file and the line 0 in its `Place`, its place standing in its `Detail`, and an overflow escalated to the top level writes the trace of the top-level code where it waits, since the stack the child overflowed on, whose state the signal's stack held, is not kept. The block `attempt { ... }` is built (U46 to
U50): the checker reads its block as a lambda of no parameter, the fields of the actor whose method runs it that the block names taken through variables of their own, but the one it is lent (U71), and its `Reason` as a block's child's is read, again at each reading; the emitted code makes a child actor (the runtime's `AttemptNew`) with a heap of its own and
a pooled stack, whose policy word names its own state, puts one message in its heap that holds a copy of the block's function value, made as a message's argument crosses (U12), queues it with the chain's deadline and no bound of its own, and waits for its reply as a call waits (`Attempted`), with no deadline of its own; the message ends the child's children
before it sets the reply (`ChildrenEnded`, U13), so that the code the reply wakes finds an actor the block spawned ended on worker threads too; the reply holds the block's value, copied into the heap of the code that waits, on worker threads through a heap of its own that the code that waits copies it out of on its own thread, as a call's result
(`ResultHeap`, `ResultOwn`; issue K684), and the child's crash, taken in `Fell` as a block's is, on worker threads written into the reply only where the child's fall took it by its swap (`FallAnswering`; issue K685), puts the copy of the crash in that heap, writes the log line, or keeps it in the process of one test of `kurz test` for a verdict that the test
failed (Y25; `HeldLogged`, `HeldShown`), ends the child and wakes the waiter, whose code builds `Crashed` as a block's function does and frees the copy (`PendingLeft`); an arm of its `else` lets go of the case it takes. A block that is lent a field (U71) runs in the heap the field's value stands in, or in a new one (`LendNew`): the field holds the address of
that heap in the place of the value's, which stands 128 bytes into the heap, so that a test of `null` reads it as any other field; the heap stands among the handles of the actor's heap with the mark -1, by which the actor's end frees it and closes its files (`LentListed`). At the block's end the child leaves the heap (`LendBack`) and the actor's code takes
it back (`LendKept`), while a crash of the child frees it as it frees any child's heap; `reader = null` frees it at once (`LendFreed`). `fail c` (U72) sets a flag (`CallFails`) and returns; the message's function takes the flag (`FailTaken`) and answers the call with the word 5 (`CallFailed`), for which the call raises `callee-crashed` with its text, and a
call inside the actor raises it on return (`FailRaised`). A function value of a message that a method's `attempt` takes is copied by the function that lets go of it, which knows its variables (U47), and so is one that is a parameter of the actor and not `mut`, which its `spawn` brought (`BroughtBySpawn`), while any other field with a function in it, a `mut`
parameter or a field of the body, is `not supported` there; a call of such a method from inside its actor gives it a lambda that stands there or in a variable of the calling code, and one that captures values alone, and any other function value there is `not supported`. A pointer or a view of an atomic type that the block takes, or that its value reaches, is
`pointer-crosses`, as at a message (U47, U12). A variable the block takes with `move` ends where the block starts, as at a statement of a `parallel` block (Z5): the checker reads the block with the variable's region as the block's own (`TakenAtBlock`) and puts the `move` on every path into the instance after the `attempt` (`EndTaken`), and the emitter copies
the instance whole into the child's heap with the rest of the block's function value, then empties the caller's place and lets go of its instance (U47). An `attempt` or a statement of a `parallel` block inside the block, and the block of an `attempt` inside a statement, take the instance from the outer block at any depth, whose capture it is: the inner level
neither empties that place nor lets go of it (`heldCaptures`), the outer block's environment does (U47, Z5). In the body of `retry` a `move` of a variable from outside it reads as `copy`, from the code around the `retry` or from a block that took the variable, the checker ends nothing (`AttemptRead`) and warns `move-copies` once, at the template's first
`attempt`, and a block inside the body takes that run's copy, the variable of a loop among it (`RetryCopies`) (U47, J14). A `move` that crosses warns so too where another variable of the function is proven to hold the value (U47): the checker keeps, beside the regions, which statement put a value into which variable (`Checker.Holders.cs`,
`compiler/kz/holders.kz`), joins the paths by what they agree on, and forgets a holder at any read of it but the one an `Add` or an `Insert` of an item makes. What stays `not supported` of section 6's supervision: a message to an actor in the body of `retry`, the keyword of `std/` (section 9, J14), sent there or by a function or a method of the file that the
body calls; of `attempt { ... }`, a block that names `this`, a method or a property of the class whose method runs it, a `move` in the block of a field of the actor or the class whose code runs it, and of the variable of a `for` loop around it, but in the body of a `retry` and in a block inside it, a block whose value is a union, a nullable value among them,
or a value the crossing copy does not bring back, a block that takes a value no word makes cross or that the crossing copy does not copy, a block that can throw a type the crossing copy does not copy, one in a file read without `std/` and one whose `Reason` still grows at the fifth reading; a block of `on crash` whose child can throw a type the crossing copy
does not copy (U12), a block in a file read without `std/`, and a block whose child's `Reason` grows by what the blocks of the program read, read five times, the first and four more; in a program with such a block or an `attempt`, a thrown value whose type has a type argument nested more than 24 types deep (T19, T34); `per` with other words than `node`, `per
cluster` with a text of its own, since it needs the directory of section 7, and a policy after such a name with it (U1, U51); the block `on crash (c) { ... }` after the name of a `per` actor, `per node` among them (U27, U28); the crash paths of the ESP32 models, AVR and WebAssembly, for which the build has no target; and, on Windows, an actor's stack
overflow, which ends the process as the system ends it whatever the policy (U19); a crash at the root, the top-level code, still ends the process with its error line, its trace and the exit code 1. A call whose caller crashed runs to its end and its result goes nowhere, which on one thread no program reaches but through the crash path, a caller that waits
crashing only through a call of its own chain; the swap by which a crash unhooks a reply reads the message its activation waits on, which the callee frees once it answered, so that on threads of their own that message has to stay while either can reach it, as tokio's `oneshot` keeps its state in an `Arc` (not checked at source), which is not built, where on
the one thread the crash reads the reply's word first and no answer comes between; the owner of a reply reads the record of the waiter's actor after its release store, to wake that actor (`Replied`, `Unanswered`), so that on threads of their own that record has to stay by a count the owner takes before the store and drops after the wake, the record freed by
its last holder, which is not built either, where on the one thread nothing runs between the store and the wake; and the copies a crashed message made of the arguments of a call it had not sent yet, in the callee's heap where no argument could wait, stay in their heaps until those are freed. A message has 2 MiB of stack where its clause sets no other size,
where a message on Linux had the main thread's 8 MiB while messages ran on it, and a server whose actors hold many stacks at once, two mappings each, needs Linux's limit of mappings, `vm.max_map_count`, raised past its default of 65,530, as section 6 says; a recursion past a message's stack is its actor's crash on Linux, the log line naming `stack-overflow`
at its line, but inside the allocator or the scheduler it ends the process with its error line and the exit code 1 (O11), as a check of the runtime's own code does in a test build, there or outside them, its site raising the count below before it raises (`RaiseOwn`; chapter 12), where a check of the standard library's code outside them is its actor's crash
(section 6, assumed there): the allocator's entries that change a heap, the scheduler's that change its records, inboxes, run queue and replies, the list of the heaps of messages among them, and the copy of a crossing from `CopyUse` to `CopyLeft`, the emitted functions that fill its copies among it, raise the count per thread of section 6 and lower it at
their exit, and the scheduler and a parked activation save it around each switch and put it back, the scheduler clearing it on its way to an actor; the error line names the allocator's own line where the fault is in it, and the scheduler's own line, in the runtime's common file, where it is in the scheduler; while on Windows it ends the process as an
overflow of the main thread's stack does, with the system's `0xC00000FD` and no line of Kurz, the handler of section 2 for an actor's stack not being built there, and Windows gains a clock and a sleep for the pauses and the log line; on 64-bit Arm the switch, `naked` on Arm and the stacks build, and no run of this repository's gates runs them but the job
`compiler-arm`, which is not required and runs on Linux, as `compiler-windows` runs on x86-64, so that the switch of Windows on Arm is assembled (`EmitterTests.The_switch_of_every_target_and_architecture_is_assembled_by_clang_for_its_machine`) and runs nowhere; a call waits 5 seconds, or the time its chain has left where that ends first, where no `within`
block, clause on the call or clause on the method's declaration names another bound (U36 to U45), on the system's clock, with no virtual time of section 11; and an inbox grows with no bound, where section 13 spills it at 64 MB, until the allocator ends the process with `allocation-failed`. An actor's record and the place of its state live to the end of the
process, the state built again at each restart (U22), which is section 6's end of an actor in a program the build takes: an actor ends with its supervisor, the actor that spawned it, at the root the top-level code, which ends with the process, and no actor stops but a child of a supervisor that crashed, one whose policy stops it at its crash and one whose
crash passes its limit (U25, U26). Every actor's blocks come from its own heap (section 3, "The runtime"), and the end of the top-level code frees every actor's heap whole before the process exits, the table and the run queue walked (`EndActors`; U13, and the record's section 6, assumed: the end of the root actor read as the end of every actor it stops,
whose heap section 3 frees whole), as the end of an actor frees its heap whole at once, its first page and its slot with it, or, where it stands in the run queue, when the scheduler takes it off (`EndActor`, `RunOne`; U13; section 6, assumed there); the end ends the actor's children from the last slot of the table down, and a child that waits in its current
message keeps no word of the supervisor whose end freed it, its crash after the wait taken by its own end (`EndChildren`; section 6, assumed there); a crossing copies every counted block it reaches, so that no actor holds a count of a block of another's heap, a reference to an actor naming its slot and its number (U12). A heap holds the list of the handles
of files and sockets among its blocks, the first at the sixteenth word of its table of size classes, which no class takes, and two links in each handle (`std.HandleListed`), which the last count of a handle takes it off (`std.HandleUnlisted`); a block of a handle's size that holds only a descriptor and the word of the calls in flight stands on it for the
length of a call that opens a descriptor no handle holds and waits: `File.ReadAll`'s and `File.WriteAll`'s file, and the socket of a `TcpStream.Connect`, which the runtime's `Attempt` writes there once it opened it, the block holding the mark 1 while it holds no socket (issue K808). Its free and its reset walk that list before they free a block, closing each
handle still open by the target's `CloseFile` (`std.HandlesClosed`), so that a handle held by the code a crash ends, or in a field of an actor that crashes or ends, closes there; a heap that takes over another takes over its list (`std.HandlesTaken`), and a read or a write that the pool of threads for blocking calls still makes on such a handle when its
actor falls stands among the cut calls first, so that the close waits for the end of that call, as the target's `CloseFile` waits for a cut call on Linux and on Windows (`sys.JobFell`, `CutDropped`, `JobEnded`; section 12); the fall and the end of an actor close the handles of the heaps they free before their first answer (`std.HandlesShut`), an order no
test holds: the cases that count right after the run stay green with both calls of `HandlesShut` taken out. `RunTests` holds that the handles close, with `system/crash-closes-file.kz`, `system/crash-closes-socket.kz`, `system/field-file-crash-end.kz`, `system/parallel-file-crash.kz` and `system/park-file-fell.kz`, on Linux alone, since they count the
descriptors in `/proc/self/fd`, and the line `handle-walk-fenced` of `ListTests` the walk under the fenced allocator on every system, the count of the descriptors on Linux alone. Of the heaps two things are not built: the share of a big value by pointer outside every heap, which section 6 decides, every big value crossing as a copy, and the sweep of section
13, every block being freed at its last count. What lives as long as the process is made in the thread's own heap, outside every actor's (`AllocateOwn`): the buffers of `Print` and of the log, the list of chains that wait, the thread's side of the scheduler, and the memo, the work list and the room of the `weak` references of a copy; the filter of `KURZ_LOG`
is read before the first statement, in that heap, the keys of the hash of a map are two words of the thread, and a `static` value of the build holds no block (R13). `ActorTests` pins the crash, the turns, the end and the inbox's growth, each heap giving back every block of its crossings, results and moves, 1,000,000 idle actors within 512 bytes each and
within 5 ticks of 10 ms on the CPU over a second in which the top-level code sleeps, on Linux alone, which reads the resident memory and the time on the CPU, a buffer of the runtime made inside an actor outliving it, and a block of more than 262144 bytes of an actor joining the kept blocks at the end; the line `actor-heaps-fenced` of `ListTests` the heaps of
actors freed whole and every result of their messages read after it, from the caller's heap; and `ActorTests` the deadlines, the bound of every target, the timers kept in the order of their deadlines, the inbox's drop of a message past its deadline, a `within` put back at every way out of it, and a wait that its deadline ends while a restart's pause runs.

Of section 13 the build makes the actor declared `per node`, one in the process, addressed by its name (U51 to U55). The checker reads
`Cache.M(...)` and `send Cache.M(...)` as a call through a reference (U4, U6), inside the actor as outside it (U55), and marks the call
(`CallInfo.ByName`), so that the throws of the defaults of the actor's fields count among the call's (`ThrowSets`); `spawn` of it is
`type-mismatch`, a parameter of its constructor and its name as a value `syntax`, a field named through its name `not-visible` (U8), and a method
named through it with no call and its name called as a function, `Cache()`, `not supported`. The emitter gets the reference before the call's
arguments from a function made once for each such type, `actor.per.<n>`, with three globals of its own: its cell, whose three words are a lock
word, the slot and the number of its one actor; its block of a restart, with no argument kept, a null function for `escalate` and none for
`stop`; and its knobs where `after` or `max N in` is written, their last word 1 to mark a `per node` type's. The runtime's `PerFind` reads the
cell: where its number names an actor `Lookup` finds, it gives that actor with no lock taken; else it takes the cell's lock and reads again, and
where no actor stands there either it gives null with the lock held, and the function makes the actor's heap and record as a `spawn` does, its
supervisor the code that runs, and `PerStarted` sets the pause of the type's block and the count of its knobs' ring back to 0, stores the slot
and the number in the cell, the number with release, and lets go of the lock. The lock is held around the read, the making of the heap and the
record and that store alone, never around a constructor or a wait, which the one thread of the build never contends (U35): the making of the heap
and the record under it is a reading of the build beyond the default, which names the check and the publication alone. The
defaults then run on the caller's stack in the actor's heap, the actor BUILDING, so that a message that reaches it meanwhile waits in its inbox,
and named as the one built (`Building`), so that an actor they spawn is its child (U21), and at their end `PerBuilt` makes the root its
supervisor and ends its building as `ActorBuilt` does (U53). A throw in the defaults is the caller's crash, whose log line names the line of the
throw where T29's words name the call's (U52; assumed: T37), which ends its child, the actor half built, the calls queued in it raising
`actor-gone`, and the message after it finds no actor in the cell and starts a fresh one (U52). The crash of a `per node` actor whose knobs carry
the mark, past `max N in`, ends it with no `restart-limit` (`Fell`), and `on crash stop` ends it as at a `spawn`, the calls queued in it raising
`actor-gone` and the message after it starting a fresh one (U54). It ends with the process, freed by the end's walk over the table as every actor
is (U13). `ActorTests` pins the memory of each way a `per node` actor is freed, a restart in place, a stop, its limit and a start that throws,
flat over 10,000 rounds, the first pause and the window of a fresh start, its defaults' heap after a wait, its heap freed at the end, and, under
the fence with the heap word of a freed record written 16 before its free, that nothing reads an ended one.

On Linux an exception that ends the process writes the trace of the calls below its error line
(section 6), but `allocation-failed` and `random-failed`, which write no place and no trace (O11, M9): the runtime's `Trace` (`runtime/linux/linux.kz`) walks the stack it raised on with
`_Unwind_Backtrace` of `libgcc_s`, the shared library a program links for it, reads the executable's
own file, `/proc/self/exe`, through four pages it maps from the system, the fourth for the line of one frame, which goes out in
one write call (issue K765), and takes a frame's name from
`.symtab`, its line from `.debug_line` and, in a release build built with `--lines`, the calls
inlined at it from `.debug_info`; it writes the frames whose symbols start with `f.` or `std.`, and
`kz.main`, `main`, where it ends, and leaves out every other, the runtime's and the compiler's own
functions. A hundred frames are written, then `  ... N more frames`, `  ... 1 more frame` for one,
the frames past the hundredth only counted, with what the reads found for a return address kept in
the third page, in a table of 251 slots chosen by the address, and `KURZ_TRACE=0` switches it off. Windows writes no trace: the reader of the PDB through `dbghelp.dll` that section 6
gives is not built, its `Trace` writes nothing, and the error line stands alone. `TraceTests` pins the forms, the names, the cut, the variable, the release build with and
without `--lines` and an executable stripped of its symbols or of its line tables, on Linux; the
corpus runner holds the trace of every crash it runs to its error line's place and to `main`, or, where it
is cut, to a hundred frames above the cut line (E3), and every other test that compares a crash's standard
error sets `KURZ_TRACE=0` for the program it runs.

On Linux the runtime's `Start` installs the handler of a fault (section 6) for the process's first
thread, the one thread the runtime runs, as Rust's standard library installs its own: `Faults` maps a
stack of 64 KiB with a page below it that faults, takes the page below the lowest address
`pthread_getattr_np` gives for the thread's stack as its guard page, and installs `OnFault` for
`SIGSEGV` and `SIGBUS` on that stack with `SA_SIGINFO`, `SA_ONSTACK` and `SA_NODEFER`. A thread that
a library of C starts gets no stack for faults, and its overflow ends as the system ends it. Where the
stack's limit is `unlimited`, or the mapping next below the stack ends within the limit and 256 pages
more of the stack's top, the system stops the stack 256 pages above the end of that mapping, above the
guard page, and an overflow ends by
the system with nothing written, as in Rust (section 2). A fault outside the guard page sets the signal's
default back and returns, so that the system ends the process, the exit code 139 in a shell for
`SIGSEGV`; so does a fault in the page below the stack for faults, which is no guard page to `OnFault`:
the system delivers it at the top of that stack again, where `OnFault` runs a second time, over the
frames of the first, and sets the default back. A fault in the guard page while a crash path runs, which `Raise`, `Throw` and the end of a refused
allocation mark first through `Crashing`, ends the process with 1 and nothing more written; any other
writes `error: stack-overflow at <file>:<n>` with the line of the call that did not fit: the frame
the fault interrupted holds it where the instruction there is a call, and otherwise the frame below
it, at its return address less one; where that frame is the runtime's or the C library's, the
innermost frame outside them. The note of section 6 stands in place of the place where the line is
not known, then the trace follows from that frame, and the process ends with 1. The emitter gives
every function `uwtable`, so that the unwinder walks from a fault in a prologue, and on Linux
`"probe-stack"="inline-asm"`, so that a frame larger than a page probes each page; on Windows the
backend calls `__chkstk` for such a frame, and the attribute would name the function it calls. A
stack overflow while a thrown value's `Text()` runs comes before `Throw` marks the crash path and is
written as a stack overflow, where section 6 ends the process with the throw's error line alone: that
window is not built. `TraceTests` pins the error line and the cut trace in a test build and in a
release build with and without `--lines`, `KURZ_TRACE=0`, an overflow inside the runtime, and a fault
outside the guard page, where the overflow of a release build with `--lines` runs past the 30 seconds
of a test's run when every frame past the cut reads the file; `EmitterTests` pins the attributes of
every function for both targets.

### Readings the record leaves open to the emitter

Each is a reading of this directory, not a decision. A test pins each one, and a design round can
ask about it.

- A `print` or an `eprint` hands its line to one write call, called again for what a call did not
  take, through a
  buffer per thread that holds the line until that call returns. Pinned in the lines it gives, their
  text and their stream, and not in the count of write calls: for `print` by the corpus runner, and
  for `eprint`, whose writes no case holds (A17), by
  `EmitterTests.An_eprint_writes_its_line_to_standard_error_as_a_print_writes_to_standard_output`,
  which holds its lines on standard error and none of them on standard output.
- A1 with section 6 (issue K1240): on Linux the write call of a `print` that other code could run beside does not wait
  (`WriteSoon`): `pwritev2` with `RWF_NOWAIT` into a pipe or a socket, a write on a description of the process's own into a
  terminal (`TerminalOwn`), and `poll` before the write where neither is to be had. A line that finds its output full waits on its thread for up
  to 100 microseconds (`RoomSoon`), then in the poller (`SocketWaited`), every second time for a millisecond with no event; the rest of a line taken in part goes to one
  thread of the pool for blocking calls (`LineRest`). On Windows (issue K1246) a pipe is asked how many bytes it takes at once (`PipeTakes`), the count of the bytes written since
  it was last empty (`PipeOwn`) telling a reader that waits from a full pipe, and a line it has
  no room for, and every line to a console, goes to that thread whole (`LinesHanded`), a line behind it pausing for a millisecond at a time
  (`LinePaused`). What both streams are is asked once, before the first write to either (`Ways`), by `NtCompareObjects`, found by its name, whether they are one open pipe (`OneOutput`), as
  `2>&1` makes them: a line beside a write on it that can wait goes to the pool unasked, and its question and its write stand under one lock
  (`PipeHeld`). Pinned by `StdoutTests`, on one and on four worker threads, on Windows with a pipe alone, and by
  `EmitterTests.A_build_for_windows_gives_a_line_of_print_that_its_stream_may_not_take_at_once_to_the_pool`.
- P9 with section 12: the lines of a thread that runs actors wait in a buffer of 19 pieces of 64 KiB, mapped at its first line, from which
  the writer, a job of the pool (`LogsRun`), takes them by rounds: it reads how far each buffer is filled twice and writes every
  line of the first reading, with those of the second whose times come between, merged by time (`LogsSeen`, `LogsTaken`), so
  that no line overtakes one its actor logged before it in another thread. The state of the writer is one word that a logging
  thread reads after its line is shown and changes only where the writer sleeps or its buffer is half full (`LogsWoken`,
  `LogsAsleep`). While it writes, the stream counts as one with a line in part, with its lock let go of, and it lets a waiting line of `print` in
  before its next write (`LogsYield`). Before it sleeps it gives the memory of the pieces after the third back to the system (`LogsEmptied`). Measured on 2026-12-30 on fast cores, medians of five runs, for a line in an actor that logs without a pause: 388 ns with a
  write for each line and 105 with the writer into a pipe that is read, 576 and 139 into a file, 278 and 158 into `/dev/null`; four such
  actors on four threads 2705 and 90, 2332 and 68, 1799 and 106, with lines dropped by the writer's; and one line every 3 ms, whose code and data are
  cold, 3.9 µs and 3.2, 10.2 and 4.2, 2.5 and 4.0, the last slower since a wake costs more than a write to nothing. A line of `eprint` beside
  three such actors waits for the lines logged before it: into a pipe that is read, over five runs on a loaded machine, 11 to 81 µs in the mean and 6 to 16 ms at
  worst, against 1 to 6 µs and 0.4 to 3.5 ms. The end of the process writes what waits for 1.5 seconds at most (`LogsLast`). The handler of
  `SIGTERM`, `SIGINT` and `SIGHUP` (`OnSignal`, which the signals a program takes have too), installed with the writer's block, only notes the signal and arms a kernel timer of 1.5 seconds that sends
  it once more (`EndWaits`); the writer reads the note, writes the lines and ends the process by the signal (`LogsStopped`), and where it sleeps the handler
  does so at once. A console's event on Windows has a thread of its own, which writes the lines itself (`OnConsole`). On Windows a stack
  overflow and a fault end the process with the lines that wait lost. The child of a `fork` whose parent had the writer writes
  each of its lines itself (`LogsForked`), so that it starts no thread, which `parallel/deadline-fork-no-thread.kz` holds. Pinned by
  `LogWriterTests`, on one and on four worker
  threads, and by `LogTests`, whose refused writes are counted in the next line.
- P8 with section 12: the build has no actor with a key or a name and no program that names nodes, so
  the span of a line written while an actor's message runs is the actor's type and its chain alone,
  `Cache{chain=4bf92f35a1b2c3d4e5f60718293a4b5c}: `, its 32 digits lowercase *(assumed in §12)*, read from the activation the thread runs, the
  type's name from the actor's record and the chain from the activation's header; a line of the
  top-level code, which runs no activation, and a line of a test's own actor *(assumed in §12)* hold none, and so does
  the line of `Kurz.Log`. The line of a crash names the actor that crashed, with the chain of the
  message that crashed as the block of `on crash` reads it in `Crashed.Chain` (U30), and a crash
  that carries no chain, the `restart-limit` of a supervisor with no activation, writes the span as
  the type's name alone, `Sup: `, as Rust's `tracing_subscriber::fmt` writes a span with no field
  *(assumed in §12)*. Pinned by `LogTests`, whose lines are held whole, for a line of an actor's
  method, of a function its message calls, of the top-level code, of a test's own actor and of a
  crash, by `CheckerTests.A_log_call_inside_an_actor_is_checked_as_one_outside_it` for the call, and
  by `ActorTests`, `RunTests` and `ThreadsTests` for the crash lines they read.
- K2 with section 3: a read of a counted value from a field of an instance takes a count of its own,
  and the work lists of a release are linked through the strong count of the instances on them (above).
  Pinned by the classes' program of `ListTests`.
- K4 with K1: a class with no field compares every two of its instances equal, as a `data` type with no
  field does, since none of its fields is `mut` or `weak` *(assumed)*; and `==` and the hash of a chain of
  instances recurse, a call per link, so that a chain long enough ends the program with the stack's
  overflow, as Rust's derived `PartialEq` and `Hash` on an `Rc` chain do *(assumed)*. The equality
  program of `ListTests` pins the class with no field and a chain of two links; no test builds a chain
  long enough to end the program.
- K6 with section 1 and section 3: the reference to a class some class derives from is the pair of the
  address and the table, Rust's own form for `Rc<dyn Trait>`, and not the address alone with the table's
  address in the block, as C++ and C# place it, which measured slower in a C program of both forms over
  1,000,000 instances of three classes in a shuffled list, a call through each in 11.2 ms against 6.6 ms
  and a copy of each in 20.3 ms against 18.5 ms, the best of seven runs on one CPU at `-O2`, for about 5%
  less memory per instance (measured with clang 20 for the change that brought it, whose description has
  the rest); the reference to a class nothing derives from stays the address alone *(assumed)*. Pinned by
  `EmitterTests` for the layout and by the inheritance programs of `ListTests`.
- K6 and K7 with K13: a value of an interface is the pair of the address and the class's table for the
  interface, the layout of the reference to a class some class derives from (above), and a call through it
  is one indirect call through the table, as a `virtual` call is, where the class has no base and no
  derived class; for a class with either, the slot holds a function that makes the pair `this` is and
  calls the method directly, one call more, which nothing measured *(assumed)*; `==` on two values of an
  interface, and a map's key of an interface's type, read the classes that implement it as K13 reads a
  base's derived classes, false where the two classes differ (K13, *assumed*); a field of an interface's
  type reaches every class of the program that implements it, `mut` or not (R8, *assumed* for one without
  `mut`); and an arm of a class over a value of an interface or of a base class (C4) tests the class of
  the instance through the link each table holds, its base's in a class's table and the class's own in its
  table for an interface, as the CLR's method table holds its parent's and C#'s `is` walks them, and not
  through a list of the classes derived from the arm's, which a closed program would allow, since each
  table then holds one word more and no table the program would not name otherwise is laid out but a
  base's; the walk is a load and a comparison per base, which nothing measured *(assumed: the mechanism;
  the test itself is decided, #K110)*; an arm of an interface or of a base class over a union (C4)
  needs no such test for the cases that implement it or derive from it, since the checker decides which
  cases implement it or derive from it from the classes of the program, compiled whole, and the tag picks
  them, while an arm of an interface over a case that is another interface tests the class by a search,
  one comparison of the instance's table for that interface with the one of each class of the program that
  implements both *(assumed: the mechanism; the test itself is decided, #K408)*.
  Pinned by `CheckerTests`, by `EmitterTests` for the layout, by the interface and class-arm programs of
  `ListTests` and by the cases `control/match-interface-arm.kz`, `control/match-base-class-arm.kz`,
  `control/match-interface-test.kz`, `control/match-data-base-arm.kz` and
  `outcomes/else-interface-arm.kz`.
- U1 with K6: a value of an interface an actor names is the pair of a counted box, `{ strong, weak, reference }`, which holds the actor's reference, and the actor's table for
  the interface, as Rust's `Rc<dyn Trait>` pairs a counted block with a table of methods; each slot of that table loads the reference from the box and sends the method's
  message as a call through the reference does, its arguments written into the actor's heap and an argument of a parameter written `move` let go of once it crossed, and waits
  for the reply, and the call's file and line reach the slot through a thread's own word that the call through the interface stores before it, so that a crash, a deadline and
  the method's own bound stand at that call, and in a text a `print` or a hole makes at the statement that shows the value: it stores its place before it calls the function
  of a type's text, which reads the place at its start and stores it again before each call it makes (issue K1137); `==` and the hash compare and hash the two words of the
  reference, and an arm of the actor over such a value compares the table with the actor's and loads the reference once that comparison held *(assumed: the mechanism)*.
  The checker holds each method of such an interface to what crosses with no word but the `move` of a parameter written `move` at the line that names it,
  each parameter and each result that does not cross its own error there, and an arm of another interface the actor names, or of an interface over a case of the actor's type,
  reads the actor as C4 reads a class, and the walk of the throw sets gives a call through the interface a site that waits on each actor that implements it, a loop's text
  naming the interface's method beside the actor's (U56), `vouch` before such a call takes those sites out (U58), and `send` before such a call is `syntax` (U6); `send-needs-word` has a text of its own there. `print`
  of such a value calls the interface's `Text()` through the table, a
  message as any call through it is (A10). Pinned by `CheckerTests`, `CallLoopTests` and by the cases `actors/interface-call.kz`, `actors/interface-arm.kz`,
  `actors/interface-arm-face.kz`, `actors/interface-key.kz`, `actors/interface-arm-other.kz`, `actors/interface-move.kz`, `actors/interface-arm-covered.kz`,
  `actors/interface-pointer.kz`, `actors/interface-arguments.kz`, `actors/vouch-interface-this.kz`, `actors/interface-text.kz`, `actors/interface-method-private.kz`,
  `actors/interface-crash.kz`, `actors/interface-text-crash.kz`, `actors/interface-within.kz`, `actors/interface-crossing.kz`, `actors/interface-mut-parameter.kz`,
  `actors/interface-missing-method.kz`, `actors/interface-send.kz` and `actors/interface-call-loop.kz`.
- G2 to G4: a `Regex` is the standard library's: the pattern parsed into a tree, the automaton's size counted from the tree before anything is built (G2), then the automaton of Thompson's construction, which a Pike VM runs,
  as Rust's `PikeVM`, so that a search takes time in proportion to the automaton's states times one more than the positions a thread carries times the text's bytes (G2). Before the Pike VM a lazy DFA, as Rust's hybrid DFA,
  answers whether a match is left (`RegexDfa`): its states are sets of the automaton's states with what the character before is to the assertions, made on the first character of a class that needs them, over classes of code
  points where Rust's are of bytes, since the automaton reads code points, the code points that every operation and assertion read alike being one class, which `Regex.New` makes once (`RegexParser.Tests` and
  `RegexParser.Classes`), each set of ranges read once and the pieces a test takes moved out of their class, as a partition is refined; `IsMatch` takes its answer, and the other searches run the Pike VM only where it finds a
  match, from the last position before that match's end at which its state held no thread of an earlier start; its cache, made for each call and bounded at 2 MiB, is emptied when it fills, and after three emptyings that read
  fewer than 10 bytes a state, or where it cannot hold two states, the search goes to the Pike VM *(assumed, as the record and G2 keep them: the members a state keeps, the cache the searches of one call share, its 2 MiB and
  the checks at an emptying and of the capacity)*; the DFA runs before the Pike VM at every length of the text (which replaces a bound on that length). In front of both run the tries (issue K1357)
  *(assumed)*: `Regex.Begins` finds the next position at which a match can start, by the text every match starts with (`Find`), by one that stands inside every match (`RegexParser.Inner`) and the start from it back, by up to
  three first bytes and those of a second place at once (`FindEither`), or by a table of bytes; `Regex.Walk` takes the ways of the automaton from there, over the states as `RegexParser.Steps` writes them, eight numbers each,
  where a loop over one character or class is one state, which `Regex.Loop` runs through at once and `Regex.Left` leaves; the states several ways come to and the loops are noted with their position, a bit each in the one
  block a call holds, so that the time stays in proportion to the states times the bytes. What the tries leave, a way past the window or the block's room, or more than 64 starts that gave no match, the DFA and the Pike VM
  answer, and all of a pattern the tries do not take. `RegexTests` holds each of the ways a search can take to the Pike VM's matches. The parse is Rust's `ParserI`, one pass with stacks of the open groups, sequences,
  alternations and brackets, so that a pattern gives the error Rust's gives at the byte Rust's names, and the levels of Rust's `NestLimiter` are counted after it, a group, a sequence of two items or more, an alternation, a
  repetition, a bracketed class, a bracket inside one, a class's union of two items or more and its `&&`, `--` and `~~` each one level, 250 at most, and a pattern that nests deeper is `Syntax` at the start of the first
  construct that passes it. It reads as Rust's: the flag `U`, which swaps greedy and lazy; the word boundaries `\b{start}` and `\<`, `\b{end}` and `\>`, `\b{start-half}` and `\b{end-half}`; a count up to 4294967295, white
  space inside its braces, and a repetition of what matches no character taken at most once, as Rust's `Hir::repetition` takes it; a group's name, of `_` or an alphabetic character first, then also of `.`, `[`, `]` or a
  character of the categories Nd, Nl and No, as Rust's `is_capture_char`; and a class with its `-`s first and its `]` first as characters, each side of `&&`, `--` and `~~` folded under `(?i)` before the operation, a class of
  `[:name:]` folded before it is negated, and under `(?x)` the white space around a range's `-` passed over, as Rust's translator reads them. The flag `R`: under `(?m)` its `^` and `$` take `\r`, `\n` and `\r\n` as a line's
  end, never between `\r` and `\n`, and its `.` takes neither, as Rust's `StartCRLF`, `EndCRLF` and `AnyCharExceptCRLF`. The flag `u`, in force from the start: without it `\d`, `\w`, `\s`, the word boundaries and the folding
  of `(?i)` are ASCII's, a character above ASCII outside a class is matched as its UTF-8, and a construct that would match a byte of no character, `.`, `\D`, `\W`, `\S`, `\xNN` above 7F, a class that holds more than ASCII
  after its negation and a class's character above ASCII, is `Syntax` at its start once the parse and the levels found no error, the first in the order Rust's translator visits them, a class's items before the class. The
  classes of `\p` and `\P`, as Rust's `parse_unicode_class` reads a name and its `ClassQuery` resolves it: the name, `name=value`, `name:value` or `name!=value`, compared as `symbolic_name_normalize` gives it, looked up in a
  stream of keys and sets that `tools/unicode_tables.py` writes (`CaseTables.RegexProperties`), folded under `(?i)` before it is negated, and a name the stream does not hold, or any `\p` under `(?-u)`, `Syntax` at its `\`
  once the parse and the levels found no error. A `Match` copies its `Value` out of the text when it is made, so that a chain of `?.` reads it as a field (N5): a copy per match, read or not. The ranges of `\d`, `\w` and
  `\s`, the folding of `(?i)` and the characters of a group's name are one global of a program that makes a `Regex`, written once (`Emitter.Regex.cs`), which `Regex.New` reads; the stream of the classes of `\p` is in it
  where a pattern can need it, one made when the program runs or a literal that holds `\p` or `\P`, about 79 KB, and a program whose patterns are all literals without them carries a global whose count of it is 0. *(assumed)*
  Pinned by `RegexTests`, whose written patterns carry the reading of Rust's `regex-syntax` 0.8 of each, and the cases of `corpus/regex/`.
- G2's backtracking engine, `Regex.New(pattern, backtracking: true)`: the same parse, which under the flag takes the backreferences `\1` and `\k<name>`, the four lookarounds and the atomic
  group, and the same automaton, counted and bounded as the linear engine's, a backreference one state and a lookaround or an atomic group two beside its content; a backreference's group is
  found once the whole pattern is read, so that `\2(a)(b)` parses, and one to no group the parse read before it stopped at a construct it refuses is the error instead, at its `\`, so that `\9(`
  is `Syntax` at 0 and `(\9` at 1. A search tries the ways of the automaton one after another from each start, in the order of the Pike VM's priorities, so that a pattern both engines take gives
  the same match, and keeps its choices and the positions a way changed on a stack in memory, never on the process's stack, as .NET's interpreter keeps its own. A loop that comes back to a split
  at the position it last came to it at fails that way, as the Pike VM's thread that comes back to a state at the same position ends. A lookaround and an atomic group run their content as a
  search of its own; a lookbehind reads its content from its position back, from right to left, as .NET's `RegexOptions.RightToLeft` reads it: the parse builds that content with a sequence's
  items last first, states that read a character, a class or a backreference's text backward and a group's end set at its left, and a lookahead inside it forward again and an atomic group in the
  direction it stands in (`RegexParser.Emit`), so that `(?<=(a+))b` over `aaab` gives group 1 `aaa`, and the match follows that reading too, `(?<=(?>a+)a)b` matching `aaab`; a positive
  lookaround keeps its groups and nothing backtracks into an atomic group. A group's positions are set when it closes, so that a backreference inside its own group reads the group's last text,
  as .NET's does, and under `(?i)` a backreference compares by the simple case folding, the flag in force at the backreference deciding. (the constructs, counted and bounded as the linear
  engine's, a lookbehind of any length and the case folding of a backreference: and the lookbehind matched from right to left as .NET's) *(assumed: the stack in memory;
  the states each construct counts, the flag in force at the backreference, the loop's end, the errors and the digits of a backreference and when a group's positions are set, proposed
  with the record)* Pinned by `RegexTests`, which holds both engines to .NET's `Regex` over generated patterns, and the backtracking engine over patterns of its own constructs, groups inside a
  lookbehind among them, and `corpus/regex/backtracking.kz`.
- G5: `Replace` and `Split` walk the matches `Matches` walks, Rust's `find_iter` (one method, `Next`). `Replace` reads the
  replacement once into its pieces, counts the result's length and writes it into one string, as Rust's `replace_all` writes
  into one `String`; a text with no match is given back as it is. `Split` adds a match's groups in the order of their numbers,
  as Python's `re.split` does (the walk and the order). Pinned by `RegexTests` and `corpus/regex/replace.kz` and `split.kz`.
- U1 and section 6's stacks: a thread's pool is a list of the stacks given back, the last one first,
  in which a message takes the first of the size its actor asks for, and a size the pool does not
  hold maps a new stack; the bounds of a stack's guard page and of its closed pages, which the handler
  of a fault reads on Linux, are set in the thread's record before each switch to a stack and cleared
  after the switch back, as section 2 stores the stack's limit. A stack mapped on a thread whose
  handler of a fault the system refused is opened whole and never closed, since no handler would open
  it. The trim on Linux is one mapping with no access and `MAP_FIXED` over the pages past the depth,
  since, measured on Linux 6.8 on 2026-11-15, an `madvise` and an `mprotect` leave them an area of
  their own beside the guard page's, a third mapping for each stack trimmed once, where the mapping
  joins them to the guard page, and a stack is two mappings fresh, after the handler opened its pages
  and after each trim (section 6). The chain
  ID is drawn from a xoshiro256++ generator of the thread, the one `rand`'s `SmallRng` is on a 64-bit
  machine, seeded with 32 bytes of `Random`, the system's randomness that a map's keys take (M9), at
  the thread's first chain, so that a chain costs two steps of the generator and no call to the
  system *(assumed in section 6)*. The floor of a stack's size is 64 KiB on every target and architecture *(assumed in
  section 6)*, and a size past 2^62 bytes, which no system maps, is refused at once with
  `allocation-failed`, as a stack the system refuses is. The mapping on Linux takes neither
  `MAP_STACK` nor `MAP_NORESERVE`. The switch saves neither the control
  and status register of SSE nor x87's control word nor Arm's floating-point control register, and
  carries no unwind directives (section 2, both assumed there). Pinned by
  `ActorTests.A_message_takes_a_stack_of_the_size_its_actor_asks_for_from_the_pool`,
  `ActorTests.A_chain_of_calls_past_the_pool_takes_a_stack_for_each_and_the_pool_keeps_64_of_them`,
  `ActorTests.A_stack_a_message_took_past_the_depth_is_trimmed_in_the_pool_and_grows_again`,
  `ActorTests.A_message_runs_on_a_stack_of_2_mib_with_a_guard_page_and_the_top_level_code_on_the_threads_own`
  and `corpus/actors/stack-floor.kz`.
- U12 with section 6: a crossing copies by the type of the parameter the argument fills, the slot a
  message holds, so that `null` given to a `Box?` of a class with a `mut` field needs `copy` as a
  `Box` would; the copies one call makes share one memo and a result has one of its own, each
  argument copied where it is evaluated, left to right, a block the memo holds living until the
  call's last copy; a function value a crossing reaches is copied into the receiver's heap with its
  captures, as every counted block a crossing reaches is (decided there), and one a
  `copy` at a call that crosses nothing reaches is shared by its count, its captures with it, as the
  deep copy stops at one *(all assumed in section 6, "How a value crosses and what `copy`
  does")*; and an actor's reference as a key of a map hashes by the actor's number, which a crossing
  keeps, as section 6 has it ("An actor's reference compares by the actor it names"). Pinned by
  `ActorTests`, the cases `corpus/actors/copy-shared-graph.kz`, `corpus/actors/references-in-list.kz`,
  `corpus/actors/references-map-key.kz` (the hash a crossing keeps), `corpus/actors/send-lambda.kz`
  and the eight of the memo of a call, and the line `actor-crossing-fenced` of `ListTests`.
- U12 with section 6: on one thread a `move` into a parameter copies nothing and, of a value whose place it empties, changes no
  count, the moved place's count becoming the parameter's, a `move` into a message or a `spawn` copying the value into the
  receiver's heap and freeing the original, and a place a `move` names is let go of through a test for null, as rustc keeps a
  drop flag *(assumed in section 6, "What a `move` ends, and where it stands")*; a loop that takes its list empties the item's
  place in the list, one store per round, and of items that cross with no word reads the list's count
  before it, an item of a list that another value holds being counted once more *(assumed in section 6)*. Pinned by
  `ActorTests`, the cases `corpus/actors/move-mutable.kz`, `move-parameter.kz`, `move-in-loop-reassigned.kz`,
  `move-on-one-branch.kz`, `move-loop-takes-list.kz`, `move-loop-shared-list.kz` and `move-crossing-value.kz`, the line
  `actor-move-fenced` of `ListTests`, and, for a list with another holder, the programs "a loop that takes its list" of
  `compiler/runs/06.txt`.

## What the compiler says about a program

A diagnostic is one of three kinds. A compile error carries an id from the table of
`reference/12-errors.md`, or one of the two ids a rule names and keeps out of the table, L1's
`invalid-source` and F5's `second-top-level` (of the compile errors the table lists the ids a case can expect, and no case can be a file that is not
UTF-8 or a program of two files), and the line the reference's E1 names; a corpus case pins both and never the message,
which is free to improve. The front end raises ten ids of the table, `syntax`, `semicolon`,
`reserved-word`, `braces-required`, `unknown-escape`, `block-indentation`, and the keywords'
`keyword-redefined`, `keyword-no-match`, `keyword-depth` and `keyword-jump`, and `invalid-source`.
The checker raises the ids of the chapters it reads, listed in its section below, and `syntax` for
the shapes E4 leaves to it; a corpus case that expects an id of a chapter it does not read is
checked for parsing clean and for getting `not supported` from the checker, its expectation read
against the rules as `reference/00-about.md` says. The second kind, `not supported`, names a
construct the reference states and this directory does not read; it carries no id, so it can
never pass for an error a case expects. The front end produces it only for the keywords' forms that
the section "What the parser fills of a keyword" lists: it reads every form of chapters 1 to 11, the raw forms of chapter 11 among them, where `Ptr<T>(x)` and `SizeOf<T>()` parse
as calls and `p[i]` as an index; they stand in the cases of R7 and R10 to R17, which the checker
reads as the section below says. The checker produces it for the constructs its section lists, and
says nothing else about a program that uses one. Both sides raise `syntax`, so a case that expects it
is the front end's when the front end reports an error on it, and the checker's when the front end
reads it clean. One such case, `data/flags-match.kz`, expects a `syntax` that depends on the type
of the matched value (D13), which the front end cannot see; the corpus theories check that it parses
with no diagnostic and that the checker reports that `syntax` at the line of the `match`.

The third kind, a lint, is a warning with an id of its own, outside the table, and builds the program: the checker
raises `md5-insecure` at every call of a function of `Md5` (H5), once for each call in the source: each copy of an expression
names the one of the text it comes from (`Expression.Origin`, which `SyntaxCopy` sets), and the checker keeps a lint by that,
as `CallLoops` reads `vouch-unneeded`; a template with optional parts is parsed once for each set of them (J2), and `KeepLints`
keeps a lint of its text once for its declaration. The compiler written in Kurz, whose copies of a block are its tokens
read again, keeps no more lints of a line than the word that makes them stands on it in the source (`EachOnce` in
`compiler/kz/lints.kz`), and each lint whose word stands on another line, in the template that its line uses. The command
writes it as it writes an error, with `warning:` before the id, `app.kz:3: warning: md5-insecure: <text>`, in every
build. The record gives `project.kz` a line that silences the lint for its package and leaves the form of that line
open (section 14); the compiler reads no such line. A mark at the site silences a lint (E5): the parser keeps each
`allow` mark of the program's file with its ids and the lines from its word to the end of its statement or its block,
and the checker drops a lint whose id a mark names on one of its lines, `md5-insecure` and `vouch-unneeded` (U59)
alike, then gives the lint `allow-unneeded` (E6) at a mark for each id that silenced nothing, in a program with no error
and no `not supported`. An id that names no lint is the parser's `unknown-lint` (E7). A mark on a line that holds code
outside its statement or its block is `not supported`, so that the lines a mark covers are its statement's or its
block's alone, and so are a mark before a declaration, one in a keyword's template or in `std/`, and one that names
`allow-unneeded`. The check of a keyword's template at its declaration raises `md5-insecure` at the template's line,
beside the lint of each use at the use's line, and no mark reaches it. `AllowTests` holds each. No corpus case can expect a lint, for the reason
V12 gives of its warning:the corpus theory counts it beside the errors and `not supported`, and `HashTests` and `CommandTests` hold it.

`unused-value` (E9) reads each call of the program that stands as a statement by the pass of F19, as a unit of its own, for which every
variable that the statement does not declare stands outside (`Semantics/ThrowSets.Alone.cs`). What only asks something, `ThrowSets.Asking`,
reaches nothing for it. The checker notes at each such statement whether a case leaves the code there, and the pass whether the program's code
that it runs holds a `throw`, for the text of a call that can only fail; the statement is the lint once, and only where each reading of it, in
the copies of a function that reads its type and in a block a template holds twice, reaches nothing. The compiler written in Kurz has no such pass:
`compiler/kz/unused.kz` notes at the emission of each call what it runs, on the graph of U59, and counts every change of an instance outside
its constructor. A call that a template writes itself is the lint of each use, and the reading of the template at its declaration raises none.
`UnusedValueTests` holds both to the same programs.

`unused-variable` is the lint of a test build and the error of a release build (V5): `Checker.Check` and `Builder.Compile` are told which, and a file of
`std/` or of the runtime, whose variables no person sees a warning of, has the error in both. A reading the checker takes back for an error, such as the one of an overload
that a lambda does not fit, keeps its warnings out of that decision, so that the code around an unread variable is read on in the test build, which names
variables that the release build names only once the first ones are gone. A variable is known by the text that declares it (`VariableSymbol.Declared`), which gives a block placed twice one warning.
The compiler written in Kurz decides it by the words on the line, as for every lint (`LintWords`), and tells the warning of a template's own variable from the same
variable at a use by the reading it comes from (`LintsUnread` in `compiler/kz/lints.kz`). `UnreadVariableTests` holds the C# compiler to its programs and the test of the lints in `SelfHostTests` this one to the same, and
the programs of `compiler/programs` hold the warnings of both among the errors.

A declaration whose type is a user type is parsed speculatively, since its first token is a plain
name, and so is one whose type is a function type (F11), since it starts with `(` as an expression
does. Once its shape is clear (`Type name =`, `Type name(`, `Type name<`) the parse is committed:
an error after that is reported where it stands, and what was reported before it (a
`reserved-word` on the name) is kept. A speculation that turns out to be no declaration drops what
it reported and undoes the `>>` it may have split for a type-argument list, and the statement is
parsed again as an expression; so each error reaches the bag exactly once. A statement that starts
with a modifier, `void`, `weak` or a built-in type's name is tried as a declaration the same way
and otherwise read as an expression, so `int.Parse(s)` and `mut.Add(1)` are member accesses on
names (the reading on L12 below). Inside parentheses or brackets, where L4 passes a line break
over, arms or braces that open on the next line are `braces-required` all the same: C1 raises the
error wherever a block that a statement form, a type body, `with` or a function takes opens on the
next line, is missing or is replaced by a statement, and the rest of that line goes with the one
error; a lambda's block after a `=>` that ends its line is the reading on F7 below.

## What the parser fills of a keyword

The parser reads a file's keywords (chapter 21) before its statements: a first pass finds every `keyword` that starts a line at
the top level with a name or a core word after it on that line and reads its pattern, then reads each template as statements,
once, as a use one level deep, so that a use can stand before its declaration and inside another keyword's template (J1, J8). A
declaration stands in the tree's list of keywords (`ProgramSyntax.Keywords`) and in no list of statements: the checker reads
that list for the grant `keywords` (J10) and for the names each template reads and does not declare (`KeywordDeclaration.Free`),
of which one that is a variable of the file is `unknown-name` at the line of the template (J7), and the emitter meets no
declaration. A string of a pattern is a quoted token (J2, `Quoted`): the parser lexes its text, reads a name or a core word as
that fixed word (`KeywordWord`) and any other one token as a `KeywordToken`, which a use matches by its kind and text, so that a
use that writes it in quotes leaves the pattern there, `keyword-no-match` (J3); a string that holds no token or more than one, a
quoted token right after an expression slot that goes on from an expression, `"("`, `"."`, `"?."`, `"["`, `"?"` and each binary
operator of the parser's levels (`Adjacent`, `GoesOn`), and an optional part that starts with a quoted token (`PatternElements`)
are `syntax` at the line of the pattern.

A use where a statement stands is matched against its pattern and stands in the tree as a block, which
the checker and the emitter read as code written by hand (J3, J4):

- the template's tokens are parsed again at each use, every token on the use's line, so that an error
  inside the expansion names the use's line, and a name the expansion took (J7) as the template wrote it
  (`DiagnosticBag.Took`), `n` and not `n_1` (J4);
- each expression slot is a variable of the slot's type, declared at the start of the block in the
  pattern's order, so that it is evaluated once, and never `unused-variable`, whatever groups the use
  leaves out (J5, `VariableDeclaration.Slot`); an expression slot of an optional part is such a variable
  where the use writes the part, and where the use leaves the part out it is evaluated not at all and
  bound to no variable, its name taking a fresh name that no code declares, the template reading it only
  inside a group of its own part, which the check at the declaration holds (J2, J5);
- each type slot, `<type K>`, which the use writes nowhere, takes a fresh name in the template's tokens
  and in the types of the expression slots (`Block.TypeSlots`), which the checker binds at the use to the
  type it infers from the expression slots whose types name it, read again as the arguments of a call
  whose type parameters are the type slots, as T27 infers a call's (`BindTypeSlots`): two types for one
  slot are `type-mismatch` and none, `[]` or `null` alone, `cannot-infer` at the use, and the read at the
  declaration takes it as a type parameter with no limit (`TypeSlotParameters`, T19); a type slot that the
  type of no expression slot names, or that the template names nowhere, is `syntax` at the slot (J2, J5,
  J7; issue K713; assumed);
- the statement that names a block slot is the use's block, and a second statement that names it gets
  a copy; an optional part the use leaves out puts an empty block in the place of its block slot;
- a group of the template, a `[` whose first word is the first fixed word of an optional part of the pattern to the `]` that closes it, is that part's
  code: the template read at its declaration holds the code of every group, a use the code of the groups whose parts it wrote, without their brackets,
  and nothing of the others (`ReadGroups`, `Grouped`); a `[` whose first word is a core word that starts no expression and starts no optional part, a
  word that two parts start with, and a group that no `]` closes are `syntax` at the line of the `[` (J2); the checker checks the template at its
  declaration with every set of the parts its groups name or that hold an expression slot or a name slot the template reads, 2^n sets, the set with
  every group among them, binding no such slot of a part a set leaves out (`KeywordDeclaration.Omissions`, for the read name slot too), and
  a template with no such part, with its one set, a `loop` at its end, or a use of another keyword whose template ends in one, read as a statement
  (`StandIn`; for the `loop`; assumed for the use of another keyword: the build's reading, J2), and an error such a check finds is the declaration's,
  once, and no use reports more (`CheckTemplates`, J2), while the parser says `not supported` at the keyword's word where there are more than 8 such
  parts, at most 256 checks, a limit of this build (`Parser.OmittedPartsLimit`); a template of `std/` is checked so, once, in the check of `std/`,
  which reads the `Crashed` that `std/` declares (`StdType`, U46), and in no file that reaches it (J14);
- each name the template declares takes a fresh name, unique against every name of the file, but for
  a member after `.` or `?.`, a parameter's name before `:` in a call and a field's name in the braces
  of `with`; a name slot gives that variable the name the use writes, or a fresh one where the use
  writes none (J7);
- a name slot that the template reads and declares nowhere, a `c = ...` before every read of `c` being
  its declaration, is read (`KeywordDeclaration.Reads`, filled by `Learn`): the use's name stands in its
  place, the block of the use records which name stands for which slot (`Block.Reads`), the check at the
  declaration declares the slot as a name of no type (`StandIn`), and where the use's name names nothing
  the checker says so at the use, once, naming the slot, `unknown-name` (`NothingVisible`); a template
  that assigns such a slot after a read of it is `syntax` at that line in the template, a call of a
  method that changes the value it is called on through such a slot is `syntax` at its line in the
  template where a use's expansion shows it, one report for a template (`ChangedThroughSlot`,
  `OncePerTemplate`), and such a slot
  of an optional part reads the use's name where the use writes the part, the check at the declaration
  binding it in no set that leaves its part out (J7, J2);
- a name slot the template declares records the use's name (`Block.Gives`), and where that name names a
  variable visible at the use, a parameter among them, or a field the method reads by its name alone, the
  template's declaration of it is `redeclared` at the use, once, naming the keyword and the slot
  (`RedeclaredByUse`; the field the build's reading) (J7);
- the block of a use carries its keyword's word (`Block.Expands`), and the checker reads a name the
  template reads and does not declare, where a variable or a member around the use takes it, as
  `unknown-name` at the line of the template, which the check at the declaration finds (`CheckTemplates`,
  J2), and the block of a keyword whose template names a variable of the file with
  what it reports dropped (J7);
- a jump that would leave a detached block is `keyword-jump` at the jump, and a plain block slot that the
  template puts inside a lambda, a function or an `attempt` is `keyword-jump` at the slot's line in the
  pattern (J6);
- each template is read at its declaration as the first level, each use inside an expansion is one more
  level, and a use past 64 levels is `keyword-depth`; a keyword whose template reaches a use of itself is
  `keyword-depth` at that use (J8);
- a use of a keyword whose pattern was not read is passed over to the end of its statement, or, where an
  expression stands, to a `,` or a closing bracket of the expression around it, and stands as an empty
  block (E1).

A use where an expression stands (J11) is matched against its pattern to the pattern's end, with no end of
its line after it, and stands in the tree as a `KeywordExpression`, which holds the block it fills, made
as for a use where a statement stands. The block's last statement is the use's value where it is an expression, and the use is
`keyword-place` at its line where that statement is anything else, a declaration, a loop or the block of
a block slot; a last statement that is a use of another keyword, whose own block ends
in an expression, stands as that use as an expression (`EndingInValue`). A use starts where a `{`, or an expression on the word's line, follows
the word, and at the word alone where the pattern is empty; elsewhere the word stands as the name, which
is `reserved-word` (J9). The checker reads the block in a scope of its own, the statements before the
last as statements and the last against what the place around the use expects, its type the use's and
no constant, and the walk of `changed-while-held` counts the changes of every statement of the block, as
of an arm of `else` (M7); it reads the file's keywords before any expression, so that a use in a default
meets the default's own error. A use whose statements end, a `return` among them, ends the statement that
holds it where that statement runs it on every path, as a block statement that ends does (F3): through
operands, a call's arguments, a member's target and an index, and never through the right side of `&&`,
`||` and `??`, a conditional's sides, what a chain of `?.` or `?[` skips or a lambda's body. The emitter runs the statements where the use is evaluated, after the
operands on its left, holds the block's variables to its end and stores the value in a slot that the code
after the block reads, as an arm's value of a `match` is.

A keyword whose pattern ends in `into NAME` (J12) adds an entry to the list `NAME` at every use. The parser
takes the two words off the pattern, and a template that ends in no expression is `keyword-place` at the
keyword's declaration. A use of such a keyword stands only at the top level of a file, outside
every function, block and expansion; anywhere else, and as an expression, it is `keyword-entry` at the use.
At the top level it is made into a block as any use is, and its block's last statement is
the entry's value (`ParseEntry`, `EndingInValue`), while the use stands in the tree as an empty block. The
list is declared at the top level with its type and no value, `List<Route> routes`; at the end of the
file the parser gives that declaration a list literal of the entries, each a `KeywordExpression`, in the
order of the uses (`FillLists`), and reports `keyword-entry` at the declaration for one with `mut` or of a
type that is no `List` of one item type, and at the `into` for a list the file declares with a value or not
at all. The checker reads each entry as a use where an expression stands, against the list's item type, and
holds it to a value the build computes (`CheckEntries`, `BuildKnown`): a constant, a `data` value of such
values, a lambda that captures nothing, and a name the block binds to such a value before its last statement;
a call of a function, a lambda that captures a variable, an operator on a name, a string with a hole and a
member read are `keyword-entry-value` at the use. Before any entry, the checker reads the
value of each template with `into` once, its expression slots variables of their types, and one that ends in
a call with no value is `keyword-place` at the declaration, whether or not the file uses the keyword
(`RefuseEntriesWithoutValue`). A change of the list is `mut-required`, as of any variable declared without
`mut`. The emitter lays the list out as constant data (`EntryList`), after it holds the item type
and the type of each `data` value an entry makes to what it lays out (`RequireSupported`), so that one it
does not lay out is `not supported` at the use (T19, T34): one block of the module whose count is
`long.MinValue`, the mark of D8's constant, its items each entry's value as a constant, a `data` block an
entry holds a constant of its own with the same mark and a lambda's entry its code with no environment, so
that nothing runs at the program's start. The standard library's `ListRetain`, `ListRelease`, `ListCopy`,
`ListReserve` and `BytesReserve` change no marked count, `ListShared` reads a marked block as held by others,
so that a write copies it first, `CopyList` gives it to an actor's heap as it is, the retain and release of a
`data` family test the mark where a list keywords fill can hold one of its blocks (`HoldsConstants`), and a
loop that takes such a list empties the places of a copy of it (`Unmarked`). A value of a case of a union
that keeps its tag, `"a"` where a `string?` is required, is a structure of the union's size and alignment
with the case's number as its tag and the value at the room's offset (`Layout.Fill`), and a list or a block
that holds one is a structure of those types, of the same layout. A `data` value with fields in its body
holds the constant each initializer folds to, which the checker reads again with the fields before it bound
as constants (`Checker.FoldBody`); an initializer that folds to none makes the entry `keyword-entry-value`.
An entry that converts into the item type, or a field's, other than as a constant converts, a union into
another among them, is `not supported` at the entry.

A keyword whose template declares a name slot at its own outermost level (`LearnDeclared`, `Keyword.Declares`)
declares, at a use at the top level of a file, outside every function, block and expansion, the names that
use gives those slots at the top level (J17): the parser marks the use's block with them (`Block.Declares`),
and a use of it anywhere else is `keyword-place` at the use, in a template at the line the template writes
it, and `not supported` at a template's own outermost level (`DeclaresElsewhere`), but for a template with a
block slot, whose use elsewhere stays a block (`HasBlockSlot`). The parser says `syntax` at the declaration
to such a template with no block slot that declares its slot with `mut`, in an optional part or in a group,
keeps a template with a block slot that does so a block at every use, and says `not supported` at the
declaration to a template with `into` that declares one. The checker registers the names once the
functions, the types and the state outside a function are declared, a name taken already being `redeclared`
at the use (`RegisterDeclaredNames`), and makes them in the order of the uses once the templates are
checked, before any body and the top-level code, or at the first read in a parameter's default, a `static`
field's value or state, which it reads before them (`MakeDeclaredNames`, `MakeDeclaredNamesFirst`). Code of
the use that reads a variable of the top-level code, a name made after it or its own name before the statement
that declares it is `unknown-name` at the use (`ReadBeforeMade`), a name its code declares inside a statement, a
loop's or a lambda's among them, being its own; once every body is read, the checker follows the calls of each
use's making code, through the functions they reach and not through a lambda's value or an interface's method,
and a read there of a name made by code that is not made where the call runs is `unknown-name` at the use
(`RefuseCallsThatReadUnmade`). A declaring template reads its type slots, as every template does (`BindTypeSlots`),
and a list with `null` beside values gives a type slot its own type, the values' type made nullable. A block of declarations alone is read in a frame whose names are the constants bound
before it, as `FoldBody` reads a body, and a name whose value folds holds that constant; any other block,
one with another statement, a block slot's among them, or with a value that is no constant, is read as code
of the top level (`MakeByCode`), which `SemanticModel.Makings` records. A value of a type that is or holds a
class is `static-state`, one of a type this build does not hold `not supported`, and so is a `string` that
no constant gives. A read of a name is a value of its type and no constant, which
`SemanticModel.IsDeclaredName` records. The emitter gives a constant's at each read, as a `static` field's
(K18); for each other name it declares a module global, emits the code of each recorded use at the start of
`kz.main`, in the order of the uses, before the top-level code, stores the name into its global
(`EmitMaking`) and loads it at each read; the use's block emits nothing at its line. An assignment of the
name, a path from it or a `mut` argument of it, and a declaration of its name in the file, are refused at
their lines, and `move` of it is `move-reachable` with a text that names the use and its line.

The parser says `not supported` to a repeated part of a pattern, an optional part inside another, a group inside a group, a type slot inside an optional part and a limit on a type slot (J2), and to a
`break` or `continue` of a use's block that a loop of the template would take, at the jump (J6). The command has no `expand` (J13), `std/` declares no keyword with `into` and the build reads no package
(J14), so the entries of a list are the uses of the files of the one folder the build reads, in the order of their paths (J12). The line of the expansion that rule 4 of the record's
section 9 adds to an error is not written: an error inside an expansion names the use's line alone. `KeywordTests` holds each of these shapes in a program of its own, with a chain of 65 keywords and no
use, `keyword-depth` at the use in the first template, beside a chain of 64 whose use builds and prints. The words of the keywords of `std/`, `retry` and `every`, and the word of a keyword the file
declares, are `reserved-word` where a name is declared, before `=` and where an expression stands (J9), but for `retry`, `every` and a file's keyword where a use of it starts there, before a `{`
or an expression on the word's line, `while retry {` and `every(3)` among them, a use that lacks its parts being `keyword-no-match` (J3, J11, J14, J15). The parser reads the keywords `retry` and `every`
from `std/std.kz` once, with the grant `keywords` that `std/` has, and every other file's table holds them beside the file's own keywords, so that a use expands where a use of a file's keyword does, its
template read in the text of `std/`; a name its template reads and does not declare, the hidden function `RetryCount`, stands at the use as `std/RetryCount`, a name no file's token holds, which the
checker finds among the functions of `std/` with or without `pub` and the emitter lowers to the count check, `retry-count` at the use's line (J14), as `std/EveryInterval` is lowered to the interval check
of `every`, `every-interval` at the use's line, and `std/EveryJob`, the actor of `std/` that the template of `every` spawns with a lambda of the use's body, is constructed as an actor of the file is,
`not supported` outside the top-level code, in a function, a method, a lambda or a block the build runs as a function of its own, the body of another `every` or of `retry` and the block of an `attempt`
that stands in one of them among them, and built in a block of the top-level code, an `if`'s or a loop's (F1), in a statement of a `parallel` block there (assumed: the build's reading, which the question
of F1 did not name), in `retry`'s fallback, an arm of the `else` of the template's `attempt`, in the block of an `attempt` that stands where a use builds, and in a keyword's template, read where it is
declared, whose each use is read where it stands (B1; assumed: the build's readings of the fallback, of an `attempt` in such an `attempt`'s block and of a `parallel` block's job). The emitter makes its
job the root's wherever the code that spawns it runs (`SemanticModel.IsRootJob`): the block of its restart in the heap the runtime's `JobSideHeap` gives, a heap of its own where the child of an `attempt`
or of a statement of a `parallel` block spawns it, and the root its supervisor once its constructor ran (`PerBuilt`), so that the end of that child ends no job (J15). The parser says `not supported` to
`after done`, `overlap queue`, `catchup` and `on split run` on the line of the interval of `every` or of its `per node`, where its pattern's block stands (J15). The template of `retry` puts the body in
two `attempt`s, which the checker finds by their place in the template's `loop`, and it drops from what the second reports what the first reported, so that a diagnostic of the body stands as often as the
body has it, and what the template reports of itself, at the use's line, once. After every body is checked it walks the first `attempt` of each use whose check it kept, a use read only where its reader
dropped what the read reported, before the read or after it, being none (E1), through the functions and methods of the file the body calls, for a message to an actor and a call of a lambda value, each
`not supported` at the body's call, a use nested in the body or in the copy read once, a use in a keyword's template where the template is declared, a message of the template's own code there once and at
no use, one that a block a use writes sends at that use (`Block.Written`) (J14; a call of a lambda value in a function the body calls: assumed, the build's reading, parked); a lambda literal the body
defines and does not call is not read, one passed to a call of `std/` or of the build is read as the body is, and a lambda value passed to such a call is refused as a call of it is (assumed: the build's
readings). In a file checked without `std/`, a use of `retry` or of `every` is `not supported` at the use (J14, J15; assumed). A `break` of a `loop` used as a statement whose
value is a call, an `attempt` or an `else` after one, with a `void` success, is emitted as that statement before the jump (C11).

## Readings the reference leaves open to the front end

Each of these is the front end's reading, not a decision; a design round can ask about the ones
that sit under a rule by its id. Every one is pinned by a test.

- L12: which core words are `syntax` where an expression stands. The seventeen words that begin or
  continue a statement form (`if`, `else`, `while`, `for`, `in`, `break`, `continue`, `return`,
  `throw`, `data`, `class`, `interface`, `enum`, `flags`, `raw`, `use`, `with`) are `syntax` at their
  line there, as the record's `print(if)` is; every other core word (`equal`, `by`, the modifiers,
  `void`, `weak`, the type names) is read as a name there, and so is one at the start of a statement
  where no declaration follows it (`mut.Add(1)`, `int.Parse(s)`) and one before an argument that
  nothing follows (`f(mut)`), so `print(equal)` after `equal = 1` adds no error and the declaration
  carries the one error, as E1 asks; an untyped lambda parameter and the name of a named argument
  that are core words are `syntax`, as the record decides, whatever the word. By L12's letter the use
  would be an error too, and an undeclared `print(equal)` gets no error from the front end, which
  looks no name up. A core word after a dot is a member name, `x.match(1)` and `x.int` alike, with no
  error at the use: the same reading.
- L9: where a word ends. A letter outside ASCII makes the whole word one `syntax`, since L9 names the
  letters a name has; a symbol such as an emoji is text of its own, and the name after it is a name.
  L9 says which letters a name has and not what a word with another character is.
- L13: a closing line of four quotes closes the block at its three and opens a one-line literal
  that nothing closes, so it is `syntax` at that line, where the record speaks of four quotes at the
  end of a line only.
- E1: bad tokens with no readable token between them are one `syntax` on their line, so
  `c = 'ab' 'cd'` is one error and `c = 'ab' + 'cd'` two; E1 says one error for text no rule gives a
  meaning and does not say where one run ends.
- C8: where `..` and `..<` bind. The front end binds them below `+`, `-`, `<<` and `>>` and above
  the comparisons, so `1..n + 1` runs to `n + 1` and `a < 1..n` compares `a` with the range, and a
  range has two ends, but for a part of a list with one of them open (M9), and chains with nothing, so `1..2..3` is `syntax`; the compiler written in Kurz holds
  the ends of a list's part to it (`EndOfRange` in `parser.kz`), so that `xs[c ? 1 : 0..<2]` is `syntax` in both; C8 states the range and not
  its place among the operators, and C# binds its own `..` above `*`.
- F20: a function declared inside a block is lifted out of it after the parser read the file (`InnerFunctions` in `Syntax/InnerFunctions.cs`):
  it becomes a function of the file whose name no source can write, and every use of its name in the block names that one, so that the checker
  and the emitter read one kind of function. The errors, a trace and the names in the IR write the name of the source. The type parameters around
  it stand after its own in the tree, and a call takes for each of them the one of its name in the code that calls (`InnerCandidate`). In a method
  of an `impl` block it names no member of the class, as such a method names none (K21).
- F7 with L4 and C1: a lambda whose `=>` ends its line takes its block or its expression on the next
  line with no error. L4 continues a statement at a line that ends in `=>`, and C1 names no line for
  a lambda's block, where it names one for every statement form, type body, `with` and function.
- K7 with F9: an override is as visible as it writes, and a call picks the nearest override of a name
  (F13), so a class derived from one whose override has no `pub` takes that override as the method of
  the name, and a call of it on that class from outside is `not-visible` too, while a call through the
  base reaches it *(assumed)*.
- K7 with V2: `mut count = 0` in a type body is a field without a written type, with the modifiers
  written before it; K7 shows a field as `Type name`, V2 speaks of variables, and the record's
  actor bodies write `mut users = Map<int, User>()`.
- T17 with T19: how a call's type arguments are told from comparisons. The front end keeps the list when `(` follows the
  `>`, so `a < b, c > (d)` is the call `a<b, c>(d)` and `a < b, c > d` two comparisons, a type argument that is a dotted
  name included, `a < b.c, d > (e)` being the call `a<b.c, d>(e)` as in C#, and after a name when a member and its `(`
  follow, R15's `List<T>.FromRaw(p, n)` and `List<T>.Allocate(n)`, the forms the reference gives a generic name that is
  not called; C# also keeps the list before `)`, `]`, `,`, `?` and a few more, which the front end reads as comparisons:
  `a < b, c > .5` and `a < b, c > d, e` are comparisons, and `f(a < b, c >)` or `xs[a < b, c >]` is `syntax`, a
  comparison without its right operand. A literal among the type arguments, which T35 keeps where `(` follows the list,
  so that `f(a < 64, c > (d))` is the call `a<64, c>(d)`, ends the list before a member and its `(`: `List<64>.FromRaw(p,
  0)` is `syntax`. T17 says generic types are written as in C# and states no such rule.
- T17: `void` as a type argument written in a type or a call, of a generic function, a generic `data`
  type, `List` and `Map`, is `void-type-argument` where it is written, nested ones and one in a
  result's or a field's type included, where `List<void>.FromRaw(p, n)` and `List<void>.Allocate(n)`
  keep R14's `type-mismatch` and the result of a function type inside a type argument,
  `List<(int) => void>`, stands.
- R10 to R17: the raw forms, each edge with the rule it rests on.
  - `*` and `&` before a value are prefix operators that bind as `-` does, since R10 writes a pointer
    as C# writes it, so `*b.Next` reads through `b.Next`. A line that starts with `*` starts a
    statement (L4), and `*` or `&` starts the value after `match` and after the `mut` of an argument.
  - `&` takes a place as the front end reads one: a name, a path with no `?.`, an element or what a
    pointer points to, in parentheses or not. Anything else after it has no meaning in any rule,
    `syntax` (E4); which of these places R10's "a variable, a field or an element" admits is the
    checker's.
  - Every type the parser reads takes the suffix `*`, since R10 lets a pointer type stand anywhere a
    type stands, a type argument among them, where C# refuses one. Its trial parses take it too, so
    a statement `a * b = c` declares `b` a pointer to an `a`, as C# reads `a * b = c;`, while
    `x = a * b` stays a product, and so does `N * N` at a statement's start where `N` is a type parameter
    of the code around it that holds a constant (T35), which the parser knows by its name.
  - `int*?` is `syntax` (E4): a pointer type is no `T?` (R10), and the record turned `int*?` down as
    the nullable form (§3). `int?*` parses as a pointer to an `int?`, and whether that is a
    pointee is the checker's (R10).
  - `naked` and `extern "C"` stand among the other modifiers in any order, as C# orders modifiers
    (R12, R16). `thread` is one only right before `static` (L18, R13). `naked` before a method or
    before a function declared inside a block of code, and a block of C functions anywhere but at
    the top level of a file, are `syntax` (R12, R16), raised by the front end, which reads each
    all the same, so that the rest of the file is read.
  - `static mut` with a type and a name and no initial value parses as a declaration, which the
    checker judges (`static-state`, R13); a variable without one is `syntax` everywhere else.
  - `extern "C"` right before `(` starts the type of a C function, R17's form. So the result of a
    function of the C calling convention is never a type in parentheses alone: no type that crosses
    to C (§2, R16) is written in parentheses. `extern` with a string other than `"C"` has no meaning
    in any rule, `syntax` (E4).
  - A block of C functions holds a declaration with no body on each line (R16), with modifiers,
    types and defaults the checker judges. `...` stands last in such a declaration (R16) and nowhere
    else (E4). A variable there is `syntax` (E4): no rule gives it a meaning, since §14 holds open
    whether a block declares a C library's variables, and no case stands on it.
  - `asm` is a statement of its own (R11), and `syntax` where a value stands (E4). The string
    literals that open its arguments are its templates, which the lexer reads with no hole (R11,
    L6). Its operands parse in Rust's shape (R11): `name =`, a word, a list in parentheses, a value
    and `=> place`, or `label` with a block; `const` takes a value and `sym` a path, both read as a
    value with no list. A word or a
    register class that is not Rust's parses, and is the checker's (`asm-operand`, R11). Inside the
    value of an operand `=>` splits the operand and starts no lambda, while an argument of a call
    there takes one as any argument does.
- E4's general clause, applied to shapes no rule names: a modifier written twice (K7: class bodies
  follow C#, which refuses it), `pub` and `internal` before one declaration (F9: an assumption of
  the record, section 8, as C# refuses two access modifiers), a word before a type's declaration that says nothing of a type
  (`static`, `mut`, `virtual`, `override`, `prot` and `naked`, and `extern "C"` before any but a `data` type, R17), type parameters on an `enum` or `flags` type (D12 and D13 give them
  a name and a body), a second `?` on a type (N1 gives one), a second `weak` (R3 and R5 write one),
  a form feed or a vertical tab outside a literal (L13 names the carriage return alone), a `//`
  inside an interpolation (L3 runs a comment to the end of its line, which L6's hole does not reach)
  and a lone surrogate in the literal of a program text that was never a file (L1: no code point, and
  a file cannot hold one) are each `syntax`, as text no rule gives a meaning. Which id the doubled
  markers, the type parameters and the surrogate take is a question for a design round: an error of
  the type checker could be meant, and E4 names the parser's id for none of them, nor for the next
  one. A modifier other than `mut` before a variable's name (`pub x = 1`) is `syntax` the same
  way: V2 and V4 give a variable `mut` and nothing else, so the word begins no declaration and the
  statement ends at it; which id it takes is a question for the same design round.
- U1, U2, U6, U14: the words of actors. `actor` begins a declaration before a name, `spawn` an
  expression before a name and `send` a statement before what can begin an expression, and each is
  read as a name elsewhere, as L12's reading reads a core word, but `send` where an expression stands
  before what can begin one, which is `syntax` there, as a statement form's word is. After an
  actor's name and its primary constructor the parser keeps each clause's first word, `per`, `yield`,
  `inbox`, `stack` or `on crash`, with its line, passes over the words that follow it up to the body,
  but for `stack`'s literal, the words of a policy and the words after `per`, which it keeps (U51), and
  reads any other word there as `syntax`.
  The words of a policy after `on crash`, there and after the arguments of a `spawn`, which they end,
  are `restart`, `stop` or `escalate`, and after `restart` the knobs `after <duration>` and
  `max N in <duration>`, each once, in either order, each value a number literal with its sign where it
  has one; another word there, a knob after `stop` or `escalate` or written twice, `max N` without its
  `in`, a value that is no number literal, anything but the end of the expression after a policy at
  `spawn` and a second `on crash` after an actor's name are `syntax` (U25, U26, U27). An `on crash`
  block, `on crash (c) { ... }`, there and after the arguments of a `spawn`, is held as a lambda of its
  one parameter, a name with no type, its block opened on that line, in which `restart`, `stop` and
  `escalate` before anything but `=` are statements, and `return` is `syntax`, the words names in a
  lambda inside it; no name, a second one or a type in the parentheses, a block on a line of its own,
  a knob after `restart` and a word after a decision are `syntax` (U28, U29). `attempt` before a block
  is an expression of that block, which the checker reads, with a postfix `else` after it as after a
  call (U46), and a block of it that holds one block alone is read as that block (J14), while `retry` is
  a use of `std/`'s keyword (section 9, J14),
  but in the condition, the collection or the subject before the block of an `if`, a `while`, a `for`
  or a `match` `attempt` is a name, as a struct literal is no condition in Rust, while `retry` there
  starts a use too, `while retry {` a use that lacks its parts, `keyword-no-match` (J3, J14), and stays
  `reserved-word` where a name is declared (J9), and inside that header's parentheses,
  brackets, arms and blocks the expression again, as Rust reads a struct literal there (U28; assumed: section 6).
  The checker says
  `not supported` to the clauses but `stack` and a policy, and reads a policy's
  duration and count (U26, `type-mismatch`). `spawn` binds as C#'s `new`, so that `spawn Counter().Get()` calls `Get` on the new
  reference, a name after `spawn` without its `(` is `syntax`, and `send` before what the parser
  reads as no call is `syntax` (U14), and before a call of anything but an actor's method the
  checker's `syntax`. A `spawn` as a statement on its own is a value on its own, F5's `syntax`.
- U12 with L12: `copy` and `move` before an argument are its word where what follows can begin an
  expression, as `mut` is there, `copy(x)` among them, and the name where `[`, `-`, `*`, `&` or
  `with` follows, which go on from a name, or nothing that begins an expression does; the word is
  the argument's, beside `mut`, and the copy of a body that reads its type (T33) keeps it. Pinned by
  `ParserTests.Copy_and_move_before_an_argument_are_its_words_and_names_elsewhere` and
  `SemanticModelTests.The_copy_of_a_body_that_reads_its_type_keeps_the_word_before_an_argument`.
- Recovery (no rule id): after an error the parser skips the rest of the statement, which is the
  rest of its line once every parenthesis, bracket and brace the statement opened is closed again,
  those counted including one whose `)` or `]` the parser expected and did not find, where that closer
  stands after the error before the end of the block around the statement (issue K702), and a block the statement opened, with an `else` clause after it, so that the next statement
  parses on its own; a statement in place of a block (C1) is read as the block's one statement
  after the error; a line the lexer already flagged gets no second `syntax` from the parser,
  inside an interpolation too. After a stray `"""` in a block, or text beside an opening `"""`
  that no `"""` on the same line closes, the lexer passes over the rest of the block, up to the
  closing `"""`, so that the block's text is not read as code, and reads what follows the
  closing quotes on their line as code.

- Y1, Y6, Y9, Y10: where `test`, `check`, `mock` and `advance` are words, inside D2's letter. `test cluster`
  is the cluster test only where a token that can start an expression and is no `[` follows `cluster`, so
  that `test cluster = 1` declares a variable `cluster` of a type named `test`; `mock` is the statement only
  where a type, `with` and a type follow it, so that `mock x = 1` declares a variable `x` of a type named
  `mock`; `check` and `advance` are the statements before a token that can start an expression and is no
  `[`, with no look at what the name is, and fall back to no declaration, so that a call of a variable so
  named at the start of a statement is the statement, a function value named `check` is not called there,
  and `check x = 1`, a declaration of a variable of a type named `check`, is a `check` of `x` with `= 1`
  after it, `syntax` at its line; a `test` block in a class's body is the member parser's `syntax` at its
  line; a test's name is a string literal of one line with at least one character, so that the empty name,
  `""` or `r""`, and a `"""` block, raw or not, are `syntax` at the line of its `test`; and the
  text of a `check` is its tokens as the source writes them, a `>` of a `>>` that type arguments took apart
  among them, each run of spaces, line breaks and comments between two tokens one space. Pinned by
  `ParserTests`.

Six shapes still get two errors, or an uneven one, from the front end, each low: `if x print(1)
else print(2)` is `braces-required` twice on one line, because the postfix `else` binds to the call
and takes arms of its own; `if x` with its `{` on the next line, then `else if y` with its own, is
one `braces-required` per `if`, so a chain in the C# brace style is one error per link; the
interpolation scan inside a `"""` block counts braces only and does not pass over a string literal
nested in a hole, as the one-line scan does; `equal = 2` after `equal = 1` is `reserved-word` a
second time, because the parser cannot tell the assignment from the declaration (V8) and reports
the core word at every line that writes `name =`; a `"""` block that is never closed takes the rest
of the file with it, under its one `syntax`, and so does a block whose content line holds `"""`
after text, or whose opening line holds text or a fourth quote, when no line that starts with `"""`
follows; and a `class`, `data` or `interface` body whose `}` is missing reads the top-level
statements after it as members, one `syntax` per line of them before the `syntax` of the missing
brace. Each is pinned as it is, so that a fix shows.

## What the checker reads

The checker (`Semantics/`) takes a tree the parser read without an error and checks it against
chapters 1 (source), 2 (variables), 3 (types and operators; of T19 the type parameters, their
limits on a function, a `data` type, a class and an actor, `Crosses` and `Key` among them, and the type
arguments a use names or leaves to be inferred, without a generic data type as a base), 4 (null: N1 to N8, N10 and N11, and N9 for a path through a `mut` field of a
class instance or through a `weak` reference, with the two more ends of such a path and, for a path through
a `weak` reference, the end at a write into a list or a map that a variable holds), 5 (data types: D1 to D20, of D16 the methods of a body, each with a body as a method of a class has one, `syntax` without (K7, F2), its `Text()` and its fields, with their initializers, under inheritance too, `virtual` and `override` among its methods, and D22 to D24, a named union, its cases, its errors and the methods of its body), 6 (values: M1 to M7,
M9 for lists and maps, and M11), 7 (classes: K1 to K20, for a class with its primary constructor or none and the constructors of its body,
its base class in both forms, its interfaces, its fields, of the primary constructor and of its body with their defaults, its methods, its `static` fields and methods, `virtual`, `override` and `prot` among them, `this`, `==` and `equal by`,
and an interface with the signatures of its methods, a value of one and a call through it), 8 (functions, without F9 and F10 across the folders of a program: it reads the files of one folder, and the runtime's `use sys`, whose `pub` functions it checks), 9 (outcomes), 10 (control
flow), 11's raw forms (R7, R10 to R17, R19), `weak` (R3, R5), its cycle rule judged by the types of the fields (R2, R4, R8) and, for a field whose type can hold a function value, by the lambdas of the program (R9), a class of `std/` the prelude names (W1) being a step of a ring of the file only through such a field, since its other fields name no class of the file and `std/`'s checker judges its own, and intrinsics (R18: `Vector128<T>` and `Vector256<T>` with
the lane operations the emitter emits, `IsSupported` of every class of C#'s under `X86` and `Arm`, the
functions of the classes the emitter emits, `X86.Sha`'s named as section 13 has them (#39),
and the tests that guard an intrinsic, as N3 reads a test that narrows) and 13 (files, sockets and the process: S1 to S11, S13 to S22 and S25; S12's grants, `env`'s
among them, are a package's, and the checker reads a program), 14 (hashes, secrets, ciphers and random bytes: H1 to H11, the lint of H5 among them, but for a loop over a secret list, `?[` on one, an
assignment to an item of one and a settings field of H8), 15 (strings and lists: X1 to X11 and X13), 24 (queries: Q1 to Q9), 16 (HTTP: W1 for the
types of `std/` that the list `Checker.Prelude` names, `HttpKind`, `HttpError`, `HttpHeaders`, `HttpRate`, `HttpLimits`, `HttpRequest`,
`HttpBody`, `HttpResponse`, `HttpWriter`, `HttpServer`, `Uri`, `UriError`, `UriKind`, `Url`, `HttpDate`, `HttpQuery`, `HttpClientOptions`, `HttpResponseMessage` and `HttpClient`, which a program checked with `std/`'s checker, as every build checks it, sees as `std/` declares them, W2, the text of an
`HttpError` by the body `std/` declares, its `Text()` `virtual`, and a `data` type of the file derived from it, as from a `data` type of the file (D6, D16), whose text is the nearest `override` of `Text()` along the type and its chain of bases, its own among them, else `HttpError`'s, its `Detail`, W4, W5 to W7, the reader of a request and its body in `std/`, W8, the writer of a response in `std/`, W9, the server's loop in `std/`, W10, its bounds of time, W12, a `Uri`'s parse, W13 to W16, the client, its pool, its reader of a response, its redirects and the call's time, W17, the escapes `Url` reads and writes, W18, the dates `HttpDate` writes and reads, and W19, the parameters of a query `HttpQuery` holds; the other names of W1 are no types of `std/`, and a
file's own declaration of one is the file's own, where W1 makes it `redeclared`), 16 (regular expressions: G1, the names `Regex`, `Match`,
`RegexError` and `RegexKind` among those `Checker.Prelude` names, G2's linear engine, G3, whose check of a literal pattern is
`RegexPattern`, a copy of the standard library's parse and count that `RegexTests` holds to it, and a `data` type of the file derived from `RegexError`, as from a `data` type of the file (D6, D16), which prints `RegexError`'s text, G4 and G5), 17 (logging: P1 and P2, a call site's record
of P3 and its category of P6), 19 (actors of one machine: U1, U2, U4, U6 to U12, U14 and U16, the
others the run's, an actor's body read as a class's, its reference a type of its own, the calls
through it recorded as messages that wait or not, `CallKind.ActorCall` and `CallKind.ActorSend`, and
a `send` of its own method inside it recorded as `CallKind.ActorSend`, and of U12 what crosses, by
the type of the parameter, with `send-needs-word` at an argument and at a waiting call's result, and
`pointer-crosses` there where a value reaches a pointer or a view of an atomic type, with any word, a
function value by the lambda its function shows, and `copy` at any call recorded for the emitter,
`SemanticModel.IsCopied`, and `move` before an argument, before a parameter's type and in a function
type, a lambda's parameter whose type is not written taking it from the type the lambda is given for:
`Checker.Moves.cs` keeps the regions of each function beside what `Frame.Known` keeps, as Swift's
SE-0414 does, a tag for each place that makes a value, the tag 0 for the region outside the function,
a parameter not written `move`, `this` with its fields, a captured variable and a static, and the
links a call, an assignment to a field or an item, a `with`, a lambda's captures and a binding of
`match` or `else` make between them, joined where `Known` is joined, after an `if`, a `match`, an
`else`, `&&` and `||`, whose join keeps the moves of the right side, and a loop's rounds until both
stand still; a value that crosses with no word joins none. A
`move` ends the variable it names and every variable its region reaches, on the paths that reach a
later read, which is `used-after-move` at the read, naming each `move`'s line, a bare `throw` reading the name
of its arm of `else` (O7); a loop whose body
moves either of its variables takes its list, whatever its item, and one the build cannot take, over
a range, a map or a list of a type parameter's items, is `not supported`; a `move` of what the region outside reaches is `move-reachable`,
and a word that does not fit a plain call's parameter `move-at-call`, in U16's order; a block that
ends an arm of `match` or `else` gives the arm's value the region of its last expression, its own
variables' regions read as they stood at the block's end, as rustc reads a block's tail. The model
records each `move` argument, each variable a `move` names and each loop that takes its list for the
emitter, `SemanticModel.IsMove`, `IsMoved` and `TakesItsList`), and the rules of `print` and of a value's text that
these chapters reach: A1 to A9, A10 for a type parameter and an interface, A11 to A15, of a class's `Text()` the
one it declares itself. A program's
grants, `raw`, `native` or both (R7, R16), are given to it: the corpus theory gives a case those
of its `// allow:` line, and a program given none has none, as one without a project file; a
grant other than these two is none R7 and R16 name, and the checker refuses it as its caller's
error. A register class is read against x86-64's table with the features every x86-64 target
has, the target a case is read for where its header names none (R11). It declares every data type, function, block of C functions and state outside
a function of the top level first, in source order (each is visible in the whole file, F6, R13,
R16), resolves the fields and bases of the data types and then judges the pointees their fields
name, then the C declarations and the signatures, checks the state's initial values and the
defaults, then every function body, then the top level. Every expression gets a type, and an
expression made of literals and constants gets its value too, so that `byte c = 200 + 100` is
`constant-overflow` where T6 and L17 put it and `10 / 0` is `constant-divide-by-zero`; a number
type's `MaxValue` and `MinValue` are such constants, `int.MaxValue + 1` that error (T2). A call is
resolved as F12 to F14 and D11 say: named arguments are bound to parameters, type arguments are
inferred from the arguments (T27: no widening between them, and a literal takes what the other
arguments fix; that a data type and one derived from it meet at the base, in whatever order the
arguments stand, is the reading on T27 with D6 below), and the one candidate whose parameters fit
is taken; more than one is `ambiguous-call` (F13), and none is, for a name with more than one
function, `argument-mismatch` at the call, with a line of the message per function and why it does
not fit (F13), and for a name with one function the error of that function: `argument-mismatch`,
`cannot-infer`, E4's `syntax` for a count of type arguments it does not have (the reading on E4
below), or the id of the argument that does not fit, `narrowing-conversion` among them. A `match`
and a postfix `else`, after a call or after a loop over a file's lines, are checked for the cases they cover (C4, C9, O5, O8, S16), and a case the
calling function does not list after the first case of its return type propagates as
`unlisted-case` (O1 to O3, O9); a cycle of `data` bases is `base-cycle` (D6), the files of a
program read in the order of their paths. One defect, one diagnostic (E1): a value the checker could not type has
the error type, which fits anywhere and is reported nowhere again.

It raises these ids of the table: `type-mismatch`, `narrowing-conversion`, `sign-mix`,
`constant-overflow`, `constant-divide-by-zero`, `inexact-literal`, `redeclared`, `unknown-name`,
`unused-variable`, `assign-immutable`, `capture-assign`, `mut-required`, `mut-at-call`, `changed-while-held`,
`argument-mismatch`, `ambiguous-call`, `cannot-infer`, `duplicate-function`, `not-visible`, `reference-cycle`,
`default-not-constant`, `base-cycle`, `enum-number`, `missing-return`, `throw-needs-value`, `unlisted-case`,
`match-not-exhaustive`, `unreachable-arm`, `reversed-range`, `break-outside-loop`, `break-value`, `nullable-unchecked`,
`string-index`, `no-text`, `raw-not-allowed`, `raw-required`, `counted-pointee`, `asm-operand`, `named-asm-label`, `binary-asm-label`,
`naked-not-allowed`, `naked-body`, `static-state`, `static-mismatch`, `static-cycle`, `field-unassigned`, `native-not-allowed`, `native-type`, `intrinsic-unguarded`, `lane-out-of-range`,
`equal-by-unknown`, `equals-method`, `mutable-key`, `spawn-required`, `send-result`, `actor-field-public`,
`mut-in-message`, `send-needs-word`, `used-after-move`, `move-reachable`, `move-at-call`, `pointer-crosses`, and
`syntax` for the shapes E4 leaves to it (the readings below).

Over a program the checker read without a diagnostic and the model of `std/`, `Semantics/ThrowSets.cs` computes what code can throw (section 5 of the record): for each actor its `Reason`, every type its construction, its
constructors and its methods can throw, and for each `pub` function what a call of it can raise, each set ending with the runtime's error type, `RuntimeError` of `std/`. A unit of code is a function, a constructor, a
lambda or what a construction runs, and a fixed point over the units joins what each throws itself with the sets of the units it runs, through the type arguments of each call. A unit runs what its calls pick, every
override of a method and, through an interface, every implementer's; the constructors, the defaults and the base a construction runs; the fields of a `data` body that a construction or a `with` computes; the method a
property's read calls; every lambda whose type fits a call of a function value, and every function of the C calling convention that a name gives as a value of the C function type a call names (R17); a function value a
built-in call takes, which it calls, as `SortBy` calls its key (X8), but for `Add` and `Insert`, which keep it (M9, X11) and bring what the lambda builds and nothing it throws, so that a kind of built-in call no arm of
the walk names counts as calling it; the `Text()` that `print`, `eprint`, an interpolation's hole and `string.Join` call, through the fields, items and cases of the type, each instantiation of one generic type among
them, and of a generic `data` type derived from it through each instantiation of it that the program builds; the construction of an actor it spawns; and the code of an actor it spawns under `escalate` or a block, with
the block's body, which runs as a message of the actor whose code spawns (U32), a type's block among it. The instantiations are found as Rust's monomorphization finds its instances: the fixed point joins the generic
`data` types each unit constructs with those of the units it runs, through the same type arguments, and with those of the lambdas it makes, as Rust collects a closure's instance in the instance of the function that makes
it, and the program builds those that the sets of its roots, the top-level code and the `pub` functions, a generic one and each actor's `pub` methods among them, which alone take messages (U9), hold with every type
argument named, the text of each instantiation found read and the roots solved again until they grow no more. The instantiations of a generic `data` type with a base are also what a value of the base can be in every
other question, for its text, `==`, what crosses and what it holds: the checker reads the program again with those found, at most four times (`Checker.Built`). A map's key is the exception: the declaration of the type
answers for all of them, by the limit `Key` of its type parameters (M9, T19). A set holds every type a run can throw, but for two lists of `pub` functions, which can miss what a call raises (section 5): that of one that
reads its type and that no call copies, which names nothing its text throws, and a package's, which names nothing a caller's instantiation throws. A set can hold more: every override of the
method a call names and every implementer through an interface, every lambda and every function of the C calling convention whose type fits a call of a value, the text of every derived type without type parameters, built
or not, and, in the list of a `pub` function, what the children it spawns under `escalate` or a block can pass up (section 5); an instantiation the program does not build adds nothing. A call through an actor's reference
reaches nothing of the callee's code, the text of a thrown value adds nothing, a function that reads its type and that no call copies adds nothing (section 5), and a function of a folder of the runtime throws nothing.
`SecureRandom.Key` and `SecureRandom.Bytes`, whose emitted code calls `SecureBytes` of `std/` by its name, throw what that function does (H11). A bare `throw` throws the case its arm of `else` took, and one in a lambda
is the checker's `throw-needs-value`, in a lambda inside such an arm too (O7; section 5, assumed there), and so is one in an arm that takes a `void` case, the arm of that case or an arm `else` that takes it, which no arm
before it handled (O7; section 5, issues K641 and K650, assumed there). One in an arm `else` whose call has a case with an arm of its own that would show a `void` case is `not supported`, since the code throws the whole
union there (O7, issue K991). The checker reads the sets for the block of `on crash` alone (U30): it reads a program with a block again with the `Reason` of each block's child that the reading before found, the first
reading with the runtime's type alone and the sets without the blocks' bodies, the blocks' own diagnostics left out of it, until the `Reason`s found are the ones read, a reading whose errors stand in blocks alone read so
too, its sets those of a reading that drops what the blocks report, without the bodies of the blocks that reported errors, so that an error a `Reason` that had not settled gave stands only where the `Reason`s settle, and
says `not supported` to a block whose child's `Reason` still grows at the fifth reading, the first and four more, so that a block's own errors show once the rest of the program reads clean. `ThrowSetTests` holds one
thrown type for each of these forms over a fenced program, over programs of their own the text of each instantiation a program builds, one built only in the text of another or in an actor's `pub` method among them, two
instantiations of one type in one text, a call of a C function value, built-in calls that keep a lambda and the corpus case of a throw in the text of an instantiation, every kind of node of the tree to the table
`ThrowSets.Kinds`, the walk of every corpus case and of `std/`, a runtime that throws nothing, and a kind of `RuntimeKind` for each run-time row of the error table and one for `invalid-argument` and one for
`unknown-name`, the stop at run time of J17, after them.

The checker reads chapter 22's `parallel` block (`Semantics/Checker.Parallel.cs`): its statements in
the scope around it (Z2), a name a statement written after another declares standing, while that other
is read, for a variable of the error type that counts as a sibling's; `sibling-read` at a read of a
sibling's variable (Z3); `capture-assign` at a change of a variable from before the block or of a
sibling, in the places that give it for a lambda (Z4, F11); and what a statement takes from before the
block by U12's crossing, `capture-needs-word` at a mutable instance read with neither `copy` nor `move`, and
`used-after-move` at a read of a variable a statement took with `move`, after the block or in another of its
statements (Z5). It says
`not supported` to a `return`, `break` or `continue` that would leave a statement, to `move` of the
variable of a loop, to a statement that names `this` or a member of the type around it, and
to a value that reaches a pointer or a view, that no word makes cross or that the build does not copy.

It reads the parallel view `xs.Parallel()` of a list (`Semantics/Checker.ParallelView.cs`): its one member
`ForEach`, with `unknown-name` at another and the query in its place as the help, a query whose source it
is (Z9, Q2), and a `for` loop over it; and what the body of `ForEach` and each clause of the query take,
the row and what stands around them, by the block's crossing rule, `capture-needs-word` at a mutable
instance read without `copy` (Z12, U12). It says `not supported` to a view that stands anywhere else
(Z10), to a body that is no lambda written at the call, and to a clause that names a member of the type
around it (Z12).

It reads the queries of chapter 24: the parser writes a query as the loops a program could write by hand
(`Syntax/Parser.Queries.cs` for the clauses, `Syntax/QueryWriter.cs` for the loops), and the checker reads
those loops as any others and names the clause's word and rule in what it refuses
(`Semantics/Checker.QueryForms.cs`), with `syntax`, `type-mismatch`, `mutable-key`, `enum-number`,
`redeclared`, `mut-required` and `overflow` of a sum at its line. A call of `Where`, `Select`, `OrderBy`,
`ForEach`, `Sum`, `Min`, `Max`, `Any`, `All` or `Aggregate` on a list is `unknown-name`, with the query in
the program's own names as its help, in parentheses where the call is a part of a larger expression (Q1).

It reads a query over tables of a store (Q10 to Q16, `Semantics/Checker.QueryTables.cs`), of a type with `[Queried]` before
one field, `Place On` of `Table<K, V>` in the package `kurzdb`: the first reading takes the query over every row, for its
errors and its types, and the second writes it over the key or the index that Q11 picks for each table, as a function that
runs on the state of the block around it or in an actor of the store. A query with `delete` or `update` gives a list of the keys and
the new rows there, which one call of the package changes together. It says `not supported` to two names over a table,
to `delete` and `update` in a query inside a clause of one over a table, to one over a table whose rows are of a generic type, to a field behind a
`Ref` where the store has no table or two of such rows, and to a table whose type has not the calls that such a query
makes. A `for` loop over a query over a table is written twice, as the query's own loops with the body inside them for a block of the
store and as a loop over the list of the rows that an actor gave, and the run picks one by where the table stands; a loop inside
over the same store is written once in each.
The package may stand in a folder of its own (F10): its types are found by their names there, and those without `pub`, a cursor or the state of a block, are
visible to the statements that the checker writes and to nothing that the program writes itself, which is `not-visible` (F9).

The checker reads chapter 23's contracts on a function of the file, on a method of a class, of an actor and
of a `data` type, on a constructor and on a method of an interface (`Semantics/Checker.Contracts.cs`, I4):
each condition as a `check`'s (I1, Y6), `type-mismatch` at one that is no `bool` and
`nullable-unchecked` at a nullable one; `result` in an `ensures` of a function that gives a value, in a
scope of its own, the success value of a function with outcomes (I4), and `result` a name as any other in a
`requires` or in an `ensures` of a function whose result or success is `void` or of a constructor,
`unknown-name` where nothing takes it (V10); and `redeclared` at an `ensures` that names `result` where it
is the result and a parameter, a declaration of the file or, in a method, a member of its type or of a
base, a private one among them, or a `static` field of its own type has that name, the clause reading the
result all the same (I1). A condition may call anything (I3). A method
that implements a method of an interface or overrides one of a base and writes a `requires` is
`added-requires`, and one that stands for more than one method with a `requires`, or for one with a
`requires` and one with none, is `several-requires` at the method where they meet; the emitter checks the clauses it takes from those methods, at any depth, in it,
through its own parameters and its instance as the base's (I4). A field read in a constructor's `requires`,
which is checked before the constructor runs anything, the defaults of its class's fields among them, is
`field-unassigned`, and `this`, a method of the instance or a lambda that reads a field there
`not supported` (I4, K14). It says `not supported` to a contract on a `naked`
function, to an `ensures` that reads a parameter written `move`, to a contract on a method of an interface
that a class implements by a method it inherits that takes no clause of that interface's method, to a
`requires` of such a method where the interface's method has no clause (I4), and to
a `move` argument in a condition (I3).

### What the checker does not read

A program that uses one of these gets `not supported` at the construct's line and no error that comes from the construct (E1), but where the construct holds an error of its own, a grant's or `raw-required` (the reading on R7, R12 and R16 below), or the language's error of an actor's declaration, a type after its name that is no interface (U1), `equal by` or a constructor in its body (U2), a `pub` field's or property's `actor-field-public` (U8) or a `static` field's `static-state` (U1), the first in the order of its words (U16), or a message's `mut-in-message` (U9, U11) beside a parameter that crosses no actor in this build and reaches no mutable class instance, no function value and no interface's type, through a class's fields and a weak reference's target among them, an immutable class instance among them, which the language lets cross with no word (U12, U16), that error is then its one diagnostic. Beside a `mut` parameter, a parameter that reaches a mutable class instance, a function value or an interface's type keeps the build's `not supported`, since the language's one diagnostic there, the argument written with no word, is `send-needs-word`, which U16 reads before `mut-in-message`, for a mutable class instance and for an interface's type, read by its written type (U12), and for a
function value whose captures, which the build does not read, do not cross. What stands inside the construct is still read, with its diagnostics dropped, so that the variables it uses count as used, but for the operand of `*` and `&` and the body of a lambda where a type stands that the checker does not read: these are checked, and an error of their own, a name no declaration has among them, is reported beside the line. The list, which is the complete one: of an interface, type parameters (T19, K6), and of a method of one a modifier, type parameters of its own or a default of a parameter, and a member that is no method (K7, T19, F12), each of which leaves the interface and every value of it unread; `weak` before an interface (R3), and the name of an interface where a value, a member or a call stands (K6); of a class, a type parameter that holds a constant or has a default (T35, T19), of a generic class a constructor in its body (K14, T19), a `static` method (K7, T19), a call in its body that gives its type parameter to a function that reads its type (T19, T33), a method there that reads a type parameter of its own or takes a constant (section 4, T33, T35), a base and its use as a base or a limit (K6, T19), and members that name it with ever larger type arguments (T34, T19), a type declared in
its body (K7), a constructor there with a modifier other than `pub` or a `mut` parameter (K14, F9, M7), a field there without a written type or with a modifier other than `pub`, `internal` and `mut` (K7, F9), a `static` field with a modifier other than `pub`, `internal` and `mut` (K18, R13), a method or a property that is `extern`, of a method with type parameters of its own (section 4, T19) one marked `virtual` or `override` (K7), a message of an actor (U2) and a type parameter that holds a constant (T35), and a property that is `static`, `virtual`, `override` or `prot`, which section 14 leaves open (K7), each of which leaves the class, every class derived from it and every value of them unread, and of a class it reads, a field in its body or a `static` member where the class has a base or classes derived from it (K6, K7, K18), a type after `:` that is neither a class nor an interface, or a class of `std/` the prelude brings (W1), a second base class, a base class after an interface, an interface named twice, and a base that closes a cycle of bases (K6, K7, K10; arguments after an interface are the checker's `syntax`, K10), arguments after the name of the base of a class without a primary constructor, whose constructors pass them with `: base(...)` (K10, K14), in a constructor of the body a
use of the instance, `this`, a method of it or a lambda that reaches it, before every field is assigned, as Swift refuses it, `this` and a method of the instance in a constructor of a class with derived classes, where an override could read a field of the derived class while the constructor runs, `: this(...)` calls that come back to their constructor, which C# refuses (CS0768), an assignment of a `mut` field that one path reaches with the field assigned and another without (K14), and a default that reads a field a constructor's body assigns, where K7 runs every default before that body (K7, K14, against `field-unassigned` at the read), in the short form a parameter with the name of a base's field whose `mut` differs from the field's, or with a default, where the base's default is the field's (K11, K16), in the explicit form a parameter passed on as a base's field whose `mut` differs from the field's (K11, K17), an `equal by` on a class whose base has fields and no clause, where K13 does not say whether the base's fields count, `virtual` and `override` on one method, `virtual` on a private method, and either on a `static` method, which has no instance to dispatch on (K7, F9), a `prot` method called through a value of a class that is not the calling class or derived from it (F9), two names in a
`for` loop over an instance of a class whose `Count` is a field or a property of an `int` and whose `NameAt` and `ValueAt` are methods that the call with one `int` fits, weighed as a call is, with a result, each of the instance and visible at the loop (F9), the walk of a class that section 12 decides and section 4 reads as an index loop (C6), a `static` field of a generic class or an actor whose initial value is no constant (K18, T19, U1), and one of a type that is or holds a handle, a hasher, a builder of texts, a command, a child, an actor's reference, a secret, a pointer, a vector or an atomic, or of a union no declaration names, one that is or holds a class, an interface's type, a function type or a type parameter being `static-state` by its written type (K18), a method as a value, a property of `void` or of a type that lists cases beside its success, which section 14 leaves open (K7, O2, O10), a property read after `?.` (K7, N5), an assignment into a path that goes on after a property, whose value is a copy (K7, M4), and a key type that holds, at any depth, an instance of a class whose `equal by` names a `mut` field, a class derived from the key's class or implementing the key's interface among them, where whether `mutable-key` reaches it is open (K12, K13, section 14); of chapter 4, a
nullable `void`, which N1 does not name, and a nullable case of a union after its first that a type argument gives (N1, D9), `?.` or `?[` to a member or an item of a pointer, a C function type or `void`, and to a call's result of a pointer or a C function type, which section 4 does not say (N5), an index after `?.` or `?[`, which C# reads inside the chain and section 4 does not say, a part after `?[` on a nullable list and an assignment through `?[`, which section 4 does not name (N5), `?[` on a nullable map, whose entry the emitter does not read through a chain (N5, M9), an assignment after `?.`, `o?.X = 1` (N5), and a `mut` method on a path through a nullable entry or call's result, `groups[key]?.Items.Add(1)`, and on an item of a list behind `?[`, `xs?[0].Add(1)` (N5, M5); a `weak` reference as a type argument of a `data` type and as a parameter or the result of a function type, which the emitter does not lay out, `weak` before a type parameter or a union of classes, and a `weak T?` as a case of a union (R3, R5, T19, D9); a pointer to a type that holds a type parameter, which R10 judges by the type (T19), and the address of a thread's own state, `&` of a `thread static mut`, since the code that took it can go on in another thread, whose value stands elsewhere (R10, R13), of a `static`
field, a constant without a place (R10, K18), and of a field of a `data` value, `&p.X` (R10); the address of a place through a pointer, `&*p`, `&p[i]` and `&(*b).Next`, where R10 says `&x` needs no `raw` block and Rust takes such a place in `unsafe` code alone (R10); an operand of `asm` of a class Rust takes only as a clobber, `kreg0`, `x87_reg`, `mmx_reg` and `tmm_reg`, by the class or by one of its registers, which Rust takes with `out` and `_` alone, an operand of a class Rust gives a target with a feature beyond those every x86-64 target has, `ymm_reg`, `zmm_reg` and `kreg`, or in one of their registers, `xmm16` to `xmm31` among them, since no rule names the features of a build, a name on an operand in an explicit register, which Rust's Reference allows and Rust's compiler refuses, the template naming it nowhere, and `sym` of a function with more than one overload or with type parameters, a symbol being one function (R11, R12); `thread static` before a function (R13); a `decimal` in a C declaration or in the place of `...`, a number of Kurz that no rule says crosses to C, which leaves the declaration and its calls unread (R16), a function of the package's own in the C calling convention with type parameters, beside another function of its name, with a `mut` parameter or with a type that
cannot cross to C, for which no rule names an id, which leaves its body read with its diagnostics dropped and its calls unread (R12, R16; K7, M6), the value of a C function that takes `...`, which the type of a C function does not write, the type of a C function with a type that cannot cross to C, and a data type in C's layout (R16, R17); the text of a raw pointer, of a C function value and of a value that holds one, which no rule gives, where A4 gives every other value a text derived from its type (A4, R10, R17); of R18, a class of C#'s whose intrinsics the compiler does not build, `X86.Avx2` among them, a function of a built class and a lane operation it does not build, an immediate that is no constant, which C# compiles with a slower path, an operator on a vector, which C# has, the text of a vector and of a value that holds one, which C# writes as its lanes and no rule gives (A4), and a vector whose lanes are a type parameter (T19); a member of a type parameter that reads its type beyond `Kind`, `Fields` and `Make`, the parts beyond the fields, `T.Fields` anywhere but after `in` in a `for` loop and `T.Make` anywhere but in its call, in the copy that a call makes, a block as the body of the lambda `T.Make` takes, which no rule makes an argument, a `break` and a `continue` of a loop over
`T.Fields`, which is unrolled, `T.FieldType<A>` in a generic class or actor, `Table.Uses` outside of a function with type parameters and of a type of `std/`, a dotted name as a type but `f.Type` of such a loop, `T.FieldType<A>` of a type parameter and an `enum`'s value, which is `type-mismatch` there (T35), which a folder's or a package's name before a type's would be (F10), and a chain of more than 64 copies of generic functions that read their type, each made by a call in the copy before, which a function that calls itself for a larger type each time makes without end, by a call T34's walk does not read: outside a loop over `T.Fields`, in an arm of a `match` on `T.Kind`, or with a type argument that is the field's type or holds it with no type parameter of the function (T33, T34): when such a chain reaches the bound, its outer call makes no further copy, and the copies made before it stay and report their errors, while a copy of the same outer call that a chain asks for after the bound is not made, and its errors show only in a build where the chain is ended; another outer call still makes its copies, and each one whose chain reaches the bound reports its own `not supported` (T33, assumed); a call in a copy of generic code whose success, a type argument, holds a case that the function writes
beside it (O1, T19); a type parameter that holds a constant, of a `data` type, which leaves the type unread and a use of it with no error of its own, `closed` on a `data` type with type parameters, from which no type derives (T19), which leaves the type unread in the same way (K21), a type of another package that derives from a `closed` type, which no build meets while `std/` declares no `closed` type (K21; `CheckerTests.No_type_of_std_is_closed` fails once one does), an `impl` block and an interface that extends a `closed` one beyond the narrowest form K21 states, and an arm of an interface over a case whose class implements it by an `impl` block, which section 14 leaves open (K21, C4), and overloads that hold a type and a constant, or constants of two types, at the place of a type argument a call writes, which is read before the overload is picked (T35, F12); in the condition of a `const assert`, in a hole of its text and in the functions it runs, a value that is no whole number, `bool`, `char`, `string`, value of an `enum` or of a `flags` type, `null` or list of these, a `float`'s and a `decimal`'s text among them, a call with more than one case, a lambda, a pattern (chapter 16), a call of a method that is not `static`, and a format in a hole, which the build writes when the program runs
(T37, X13); a condition on a case of a method of an interface, of a `virtual` or an `override` one, of a generic class's and of a message of an actor (O12); and `use` (F10) of any folder but the runtime's `sys`; a second file of a program and what F9 makes visible across files, since the checker reads one file; a map's key of a `decimal` or a pointer, which `==` takes and the compiler does not hash, and of a type slot of a keyword, which takes no limit (J2), and a key that holds one of them as the value of its nullable type, as a list's item at any depth or in a field of a `data` key (M9); `==` on two lists, or on a `data` value, that hold a value of a type parameter or a pointer, at any depth (D3, M9); a map whose values are pointers or of `void`, which have no nullable type the checker reads (N1, R10); an assignment into a list or a map that a call, a property or a part gives, or into a path that goes on after an item of one, `Make()[0].X = 1` (M9, M4), a `mut` method on an item of a list that a property or a part gives, and an item of a list or an entry of a map, or a path through one, passed as `mut` (M7, M9), a path through a class instance or through a `weak` reference passed as `mut` (M7, R3); of the body of a `data` type (D16), a property, which section 14 leaves open, a field of a
type without a primary constructor, a `static` field, a field without a written type and one with a modifier but `pub` and `mut`, a constructor, and, as in a class (K7), a `static` method marked `virtual` or `override` and one of a type that derives from another or that another derives from, a method marked both `virtual` and `override`, or `virtual` without `pub` or before it, a method marked `prot`, `internal` or another modifier of a method but `pub` and `mut`, a method with type parameters of its own that is `virtual` or `override`, one named `Equals` or `GetHashCode`, which section 14 leaves open, a `mut` one named `Text`, of a generic `data` type a field in its body, a `static` method with type parameters of its own, its body where the type has a base, and a `Text()` that reads its type or passes its type parameter to a function that does (T19, T33), and a method named without a call, and `equal by` (K8); of a named union (D22, D24), type parameters, whose reading follows T17's, a case that is `void`, a nullable type, a `weak` type or a union written with `|`, which D22 makes no case, and of its body a constructor, a property, a method marked `mut`, `static` or another modifier but `pub`, a method with type parameters of its own and one named `Text`, `Equals` or `GetHashCode`, which D24
makes no member, and a method named without a call, as of a `data` body, and of `attempt { ... }` a block whose value is a named union, as one whose value is a union, and one that gives a `Crashed` of the crash's own `Reason`, which the union of the `attempt` would list once (U46); among the bases of a `data` type a class or an interface (chapter 7, K10), the explicit form of inheritance (K17) and a generic data type (T19), each of which leaves the data type, and every data type derived from it, unread; a generic interface as a limit, which issue K605 lets stand (T19); a property and a field of a class limit read through a value of a type parameter, and a `static` member of a class limit reached through the type parameter, where issue K605 lets a body reach a property and a `static` member (T19); a second class among the limits of a type parameter, and a class after an interface there (T19); with a limit that a type meets by its text alone, a value of the type parameter where it is required (T19, A10; issue K605); in a copy that binds an interface type to a type parameter, `T.Kind`, a loop over `T.Fields` and `T.Make`, since T33 names no kind of an interface type (T33, T19); `-` on a `uint` or a `ulong` value, which no rule gives a meaning (below); a conversion to `string`,
`bool` or `char`, none of which is a number type or a time type (T10, T29); of an actor, a clause after its name but `stack` and the words of a policy (U1, U27), the block of `on crash` after a `per` actor's name among them, a modifier but `pub`, the type parameters of a `per node` actor (U51, T19), a generic interface after its name (U1, T19), a `static` method and an immutable `static` field of a type that holds no class, or of a type not written (U1), and a modifier of a method but `pub`, which a method may take as a class's does (U1, U9), each of which leaves the actor and every use of its name unread, besides what a class's body does not read, as the checker's `syntax` for a base after an actor's name, arguments after an interface there (U1, K10), `equal by` and a constructor in its body (U1, U2), and its `static-state` for a `static mut` field and one whose type is or holds a class (U1), leave it too, while an actor after a class's `:` is `syntax` and the class is read without that base (U1); a message to an actor in the body of `retry`, `std/`'s keyword (section 9, J14), and of `attempt { ... }` what the build does not bring into its child or out of it, one in a file read without `std/` and one whose `Reason` still grows at the fifth reading (U46, U47); a block of `on crash` whose child
can throw a type the crossing copy does not copy, one in a file read without `std/` and one whose child's `Reason` still grows at the fifth reading (U30); `move` before a field of a primary constructor, a parameter of a constructor of K14, of a C function's declaration or of a `naked` function, a `move` of the variable of a loop over anything but a list, and a `move` of a value whose region the checker does not keep (U12); an argument or a result of a message or of an actor's constructor, and a value after `copy` at any call, that reaches a value of a type parameter, an instance of a class of `std/`, `HttpRequest` and `HttpHeaders` among them, or a handle of section 12, a value after `copy` at a call that is no message that reaches a pointer or a view of an atomic type, which crosses into no actor (`pointer-crosses`, U12), an argument written `move` only where it reaches a handle, a hasher, a command or a child process, whose copy would share the sender's block by its count, by any path the copy follows, a lambda's capture and a field of any class among them, or a value of a type parameter, since the copy of its function for a type argument that is one of them would share that block (U12); `copy` at a call that is no message before a value that reaches a function value or an interface's value,
which no word makes cross (U12); the cluster test of section 13, `test cluster N seed S { ... }`, whose words and block the parser passes over (Y8); and `mock X with Y` of an `X` of `std/`, one with a base class and one a class derives from, and of an instance of a generic class where the test reaches generic code that uses it with a type its caller gives (Y9). The refusal of the clauses and `on crash` is issue K519; and a field or a constructor among statements, which the parser reads in a type body only (K7, K14), so that only a tree built another way holds one. The corpus theory lists the rule ids whose cases the checker may say `not supported` to, and the cases by name that cite only rules it reads and still use such a construct, each with the construct; a case the checker reads in full is held to its header whatever it cites.

### Readings the reference leaves open to the checker

Each is the checker's reading, not a decision, pinned by a test in `CheckerTests.cs`; a design
round can ask about it by the rule's id.

- M9 with N1, M4 and A6: a map's key of a type `==` does not take, a map, a function, a handle or a value of `void` among them, is `type-mismatch`, and so is a list of one, a nullable
  type of one and a `data` type that holds one at any depth the walk reaches, through itself as its own type argument too, the inner `Wrap` of `Wrap<Wrap<Map<int, int>>>`, since
  section 4 takes any type `==` compares. The walk stops at a data type it has met, a generic one with the same type arguments, so that it reads the `Outer<Map<int, int>>?` that a
  field of `Outer<int>` holds, and that key is `type-mismatch`; a type that names itself with ever larger type arguments is followed to 24 types deep and is `not supported` where the
  build lays it out (T19, T34). `==` between two maps is `type-mismatch` (T18, D3). `==` on two lists takes two lists of one type, `List<int>` beside `List<long>` being
  `type-mismatch` as Rust's `Vec<i32>` beside `Vec<i64>` is, and items of a nullable type of a type `==` does not take, or of a union with a case `==` does not take, are
  `type-mismatch`; a union compares by its case, then that case's value, alone, as a list's item and as a key, as Rust's derived `PartialEq` compares an enum (section 4), and a union
  beside a value of one of its cases, on either side, is `type-mismatch`, as Rust refuses `Some(5) == 5` (section 4); a `data` value compares a list in a field by its items (D3).
  `map[key] = value` and `list[i] = value` are assignments into a path (M4) and stand on a `mut` variable or parameter or on a path of data fields and items of lists from one, with
  M4's order, the value before the indexes from the left; an index of a type other than an integer is `type-mismatch` (T2). Two names in a `for` loop over a list or a range are
  `type-mismatch` at the collection (C6, a proposal), and over an instance of a class of the shape the list of what the checker does not read names they are `not supported` (C6, that
  list), and over a class of another shape `type-mismatch` (C6, a proposal). A read of a map in the key of its own `Remove` is a value of its own and holds nothing of the map, so a
  map's methods need none of `Add`'s exception, which every `mut` method that stores what its argument gave before it changes its receiver takes, `AddRange` and `Insert` among them
  (M7). A map that holds a value without a text is `no-text` (A7), and so is a `string.Join` of a list whose items have none (X6, A7); a `string.Join` of an argument that is no list
  fits neither of its forms, a `string` or a `char` separator, since neither reads the item type from it (T27), and is `argument-mismatch` (F13), each form's line naming that
  argument.
- K4 with K5, K12 and N9: a class that compares by content and holds a field of a type `==` does not take, a map among
  them, makes `==` on its instances, and a key of it, `type-mismatch`, as a `data` value that holds one does (D3, M9),
  since K4 compares each field by the equality Kurz gives its type and that type has none; in a class that compares by
  identity or by its clause such a field is not compared, and is no error *(assumed)*. `==` on values that hold an
  instance of a class that names its fields, a list, a `data` value, a union or an instance compared by content, compares
  that instance by its clause too, and so ends a narrowing as N9's call, as `==` on the instance itself does (such an
  `==` is a call everywhere). A field named twice in one `equal by` is no error and counts once *(assumed)*.

- E4: the rule gives one id, `syntax`, to text no rule gives a meaning, and names shapes only the checker can tell among them (D13's `match` on flags,
  O10's call). The checker reads these shapes under it: a function's name where a value stands (`f = Double`), since F11 gives a function value through a
  lambda only, and a type's name there (`print(int)`), since T10 gives it a meaning as a conversion only, where a member after such a name
  (`int.Parse(s)`, `print.Count`) is a member the type or the function does not have, `unknown-name` (the reading on V10 below); a value on its own as a
  statement (`x + 1`), since F5 lists what a statement is and a value is none; a range outside `for`, since C8 shows it there only; a value as the
  expression body of a `void` function or a `void` lambda (F2, F4, F11), which no rule gives an id, where F3 makes `return` with a value in a `void`
  function's block `type-mismatch`; a call with a `void` success where a value stands (O10), an argument included at a parameter that does not keep the
  call's cases (O4), where one whose union names some of them and not all is `type-mismatch`, except as the body of a lambda under a function type whose
  result is not `void`, which F11 makes `type-mismatch` at the lambda where the result's first case is not `void`, and takes as the lambda's body where
  it is (O10), the `type-mismatch` naming O10, and a function value whose result is `void`, passed there by its name, gets T1's `type-mismatch` with the
  lambda that fits written at the call, `Run(() => say())`, its parameters named by the first of `x`, `y`, `z`, `x1`, ... that nothing in scope takes and
  the call's other arguments as F13's message writes a default (assumed); `Name()` on a data type without fields, its bases' fields included (D21), whose
  value D8 writes as the bare name; a second data type among the bases of a data type, which D6 gives one base; a count of type arguments the type or
  function does not have (T17, T19), in a type as in a call, one on a callee without type parameters included (`print<int>(1)`, a conversion, a function
  value, a list's `Add`), where a generic type written with none is `cannot-infer` (the reading on T27 with M9 and T19 below); a path as an arm that
  names no value of an enum (`p.X`, which the parser reads as a pattern for one, D12), where C9 has a literal; an enum's name where a value stands
  (`print(Plan)`), a call of it (`Plan(2)`, the C# form section 4 rejects for `Plan.From(2)`), `Plan.From` without its call, and `extern "C"` before an
  `enum`, which no rule gives a layout of C; a `match` used as a value whose every arm throws, or whose arm is a statement or a block, where C9 has an
  arm with a value, a `match` that opens such an arm being no statement but a `match` used as a value, its arms values in turn, and so in an arm of a
  postfix `else`, but where that arm's success is `void` or no arm of the `match` is an expression, each arm a statement, a block or a `match` that has
  none in turn, where it is a `match` used as a statement, of which no value is asked; an arm of a postfix `else` whose last statement neither recovers,
  returns nor throws, the three things O5 lets it do, or that names a literal where O5 has a case type; an `else` that follows no call, which the parser
  reports, since it reads the postfix `else` after a call only (O5); `data E()`, a declaration with an empty field list, which neither D1 nor D8 writes,
  D8 writing a type without fields as the bare name `data E`; `mut` on a field (D4); a function of the file without a body (F2, F3); `void` as the type
  of a variable, a parameter, a field or a name an arm binds (F4); a modifier on a variable (V2, V4); the left side of an assignment that is neither a
  name nor a path (V8, M4). An id of the type checker could be meant for any of them; a design round can ask by the rule.
- T9 with T23 and T28: `-` on a `uint` or a `ulong` value is `not supported`: T9 and T23 judge two
  operands, and whether `-` on one such value is an error or wraps no rule says. `-5U` and
  `uint u = -1` are no such value: a `-` written directly before a literal belongs to it (L17), so
  each is the literal -5 or -1, which fits no type the suffix or the declaration names,
  `constant-overflow` (T6). On a `byte` or a `ushort` the operand is promoted to `int` first, as
  T28 promotes a narrow operand under every operator, so `-b` on a `byte` is an `int` and no error.
- L17 with T28: an expression made of literals folds in the type its literals take, the type the
  context reaches them with, without T28's promotion, which is for the operands of a run-time
  operation; under `-` and `~` too, so `short s = -(5)` is a `short` as `short s = -5` is,
  `byte m = ~0x0F` is the `byte` 240 and `byte b = -(5)` is `constant-overflow`. A conversion is no
  literal, and neither is a named constant: `byte(200) + byte(100)` is the `int` 300 (T28).
- T22 with L17 and T28: a shift of two operands made of literals folds in the type they take, the
  count taken modulo 32 for a narrow type, which T28 promotes to `int` first, and modulo the width
  otherwise; the bits that leave the type are dropped, at every width, since T22 makes a shift no
  arithmetic in the sense of T4 to T6, so no folded shift is `constant-overflow`: `1 << 31` is the
  `int` -2147483648, `0x40000000 << 2` is 0, and `byte b = 1 << 9` is 0.
- V10 with D9: a member a type does not have (`s.Count` on a string, `xs.Size` on a list) is
  `unknown-name` at the dot: V10 gives that id to a name that is not visible at the place it
  stands, and a member no rule gives the type is such a name; so is a member after the name of a
  type or a function (`int.Parse(s)`, `print.Count`), which stands before a dot, where the parser
  reads a member access, and not where a value stands, and a member of a type parameter that none of
  its limits declares, since only a limit gives a type parameter members, and a name through a type
  parameter itself, `T.Create()`, that no limit declares as a `static` member (T19); a member of a union is
  `type-mismatch`, since a union is one of its cases only after a `match` (D9).
- V7 with C8 and M9: an assignment to a loop variable is `assign-immutable`, since C8 names it a
  variable and V7 makes a second assignment to a variable without `mut` that error; so is an
  assignment to a field through a value no `mut` variable reaches (`Point(1).X = 2`), and to
  `Count`, which M9 gives a list to read and no field to assign.
- T27 with D6 and K6: the arguments of a type parameter's positions are gathered first and then judged,
  so that their order makes no difference; where one argument's data type or class is the base of the
  others' the parameter takes the base, and two derived types whose common base no argument
  has are `cannot-infer`; a type a nested position fixes (`List<T>` of a `List<User>`) is the one
  the direct arguments meet, each of them that type or one derived from it. An interface beside a class
  that implements it is `cannot-infer`, since T27 names a base alone.
- T27 with T1: the text of a `cannot-infer` names the first argument whose type has no part where the
  type parameter that failed stands in its parameter, so that it gives that type parameter nothing
  (`Count(5)` for a `List<T>`: "argument 1 is an `int` where a `List<T>` is required, and gives `T`
  nothing"). With two type parameters, `G(5, 1, 6)` for `int G<T, U>(List<U> a, U d, List<T> c)` names
  argument 3 and `T`, not argument 1, which gives `U` nothing where `d` gives `U` its type; the type
  parameter that failed is the one at which the inference ended, in a nested position the one whose
  type an argument before bound and that position contradicts (assumed), and where none differs so,
  because the position contradicts itself or an earlier type at an occurrence after its first, the
  first in the order of declaration whose occurrences there fail with every other type parameter left
  open: `Q(Pair<int, string>(1, "s"), 5)` for `int Q<T>(Pair<T, T> a, List<T> c)` names argument 2 and
  `T`. Where every argument gives that type parameter a type and they
  differ, or no argument stands in a position, it names none. The id stays T27's: no argument stands
  in the type parameter's position. An argument with an error of its own gives its type parameters
  nothing and is no `cannot-infer`: its own error stands alone, in a nested position (`Count(nothing)`
  and `Count(null)` for a `List<T>`) as in a direct one (E1), unless another argument with no error of
  its own gives that type parameter nothing, or a lambda fits no function type its parameter could be
  (below). Its reason, that a call whose own argument does not fit reports that misfit alone, is a
  convention of the messages. The call's result is read as a direct
  position reads it: one that does not name the type parameter stays, so `Count(nothing)` is an `int`,
  and one that does reports nothing more (the pass's default was a result that is unknown, and this
  reading was taken since a direct position already gives it). A type parameter that an argument with
  no error of its own fails to give a type is still `cannot-infer`, and the text names that argument,
  also where an argument with an error of its own stands in another of its positions, nested, direct,
  a `[]` or a literal's own error (`Two(5, nothing)` for `int Two<T>(List<T> a, List<T> b)`: the
  `cannot-infer` naming argument 1, and the `unknown-name`). A lambda keeps the `cannot-infer` when it
  fits no function type its parameter could be, one where a `List<T>` is required or one with another
  count of parameters, and the text names no argument, since a lambda has no type of its own before
  the pick (F11): `Two(nothing, x => x)` is the `unknown-name` and that `cannot-infer`. A lambda that
  fits its parameter's function type is no such argument, so `Apply(nothing, x => print(x))` for `void
  Apply<T>(List<T> xs, (T) => void f)` reports the `unknown-name` alone, and nor is one where a bare
  `T` is required, since `T` can be a function type (assumed).
- C9 with O8: the arms `true` and `false` together cover a `bool`, bare or as a case of a union,
  so a `match` with both is exhaustive and an `else` after them is `unreachable-arm` (C4).
- C9 with O5 and O10: the name of `else v` has the cases that no arm before it covers whole, a case of which an arm of a class takes
  some instances staying, in a `match` and in a postfix `else`, and is declared as an error, with no second diagnostic, where those
  cases hold `void`, its `syntax` at the arm, where none is left, beside the arm's `unreachable-arm`, and where the call did not type
  (issue K706).
- E1 with D20: an enum whose declaration was reported, a name written twice or a
  number that breaks D20, gives `.Number`, `From` and an order of its values without a second
  error, and keeps every value but the one the defect named.
- M7 with D12: a value of an enum is copied, as a number is, being a number in memory (above), as
  Rust copies an enum without fields that derives `Copy`.
- R16 with D12: an enum cannot cross to C, `native-type`, since its layout is the compiler's
  (above) and no rule gives it C's, as Rust asks `#[repr(C)]` of an enum it passes to C.
- V9 with M9 and T17: a data type named as a built-in (`data List`, `data int`, `data print`) is
  `redeclared`, since no type could name it.
- V9 with A1 and F6: a variable named `print`, or named as a function or a type of the file, is
  `redeclared`, since a function's and a type's name is visible in the whole file and so is
  `print`.
- W1 with V9: a type of the program may have the name of a type of `std/` or of the runtime that is not on W1's list,
  `Place` or `HttpHead`. The two stand in one module, where the library's is named with a space in its name, `Place of the
  library`, which no program can write; an error and what a program prints keep the plain name (`DataSymbol.Linked`, issue
  K1040).
- E1 with V9: a function named as a built-in (`int File() => 1`) is `redeclared`, and a call of it
  reports nothing more, its arguments checked, as a read of a variable named so does; where a data
  type, an enum, a C declaration or a state of the file has the name, or `print`, `List`, `Map` or
  `Bytes` is it, the call keeps that one's reading and its errors, and so does the bare name: after
  `void IoError()`, `x = IoError` is the `syntax` of a type no value stands for (D2). Where a data type
  or an enum that a rule declares has the name (`IoError`, S1), or a type of the prelude (`HttpError`,
  W1), the text of the function's declaration names that type and the rule that declares it, as a
  type's declaration of the name does; the other built-in names, `File`, `List`, `Map` and `Bytes`
  among them, keep the plain text.
- E1 with O2 and O9: a call whose argument does not fit its parameter reports that misfit alone, and no
  case of its result is passed on beside it, at the top level or in a function. That holds for a list
  literal, a literal that its own type reads and the parameter's does not (`300` for a `byte`), a `null`
  and a function's name, which the parameter types (M11, L17, N6, F11), as it holds for a variable of
  another type. An argument with an error of its own fits every parameter (E1), so the call passes its
  cases on, an item of a list literal among them; so does a lambda whose parameter is written with
  another type than the one the call passes, which the lambda's own check reports (F11).
- T27 with M9 and T19: `List()` with no type argument and no argument to infer it from is
  `cannot-infer`, the id T27 gives a type argument nothing fixes, and so is a generic type written
  without its type arguments (`Pair p`): T19 lets a use name them or leave them to be inferred, and
  a written type has nothing to infer them from. A count that is neither none nor the type's is
  E4's `syntax` (above).
- T19 with T33: a copy of a function that reads its type reaches the limits' members alone through a
  value whose type the function's text writes as a type parameter with limits. That holds in its copies too (issue K605):
  where a call in a copy passes a value whose type the function's text writes with
  a type parameter, or writes the type parameter as a type argument, the call meets its limits by the
  type the function's text writes, so `int M<T>(T item)` that reads `T.Kind` and calls `AreaOf(item)` or
  `AreaOf(Id(item))` is `type-mismatch` at that call in every copy, with the text of a type parameter of
  the caller. The checker reads that type for a parameter; a local, written or taking such a value; a
  parameter of a lambda, written or given by the call it is passed to; the names of a loop over a list or
  a map; an item of a list or a map, a part of a list, an item of the list a query gives, and what
  `aggregate` after a query and `Remove` of a map give; a field of a `data` value, and a field and a
  property of an instance of a generic class; the result of a call of a function, of a method of such a
  value or instance, or of a value of a function type, each of these also after `?.` or `?[`; the result
  of `T.Make(...)`, of `T.From(n)`, of `List<T>()` and of `Map<K, T>()`; a `with`; the value after `??`;
  a conditional whose sides give one type; a list literal; a `match` and an `else` whose arms and success
  give one type; the name an arm binds, `T v` and `else v`; and a type argument written in the call or in
  a type, so that `List<Tag<T>>()` meets the limits of `Tag` by those of `T` (issue K1082), while
  `Tag<f.Type>` in a loop over `T.Fields` meets them by the field's type. It reads it through a lambda
  and a block too: for the parameter of a lambda given to a member of a list or of a parallel view, or to
  a method of such an instance or value, and of one without a type that stands where the text gives a
  function type, in a declaration, an assignment, a field, a result, an item of a list or a call of a
  function value, through a side of a conditional, an arm, a `??` and a `loop` too; for what a lambda
  gives, where the text writes one type for every value its body gives, and so for a type argument a call
  infers from a lambda (T27); for what `select` of a query gives; and for the value of an `attempt`, by
  what its block gives (issue K1095). A value of `T?` that a check narrowed (N2) is read as `T`, and a
  value whose type in the copy is not the one its type in the text becomes there is read on the type the
  copy binds.
- T19 with K6, K7 and A10: a class as a limit gives a value of the type parameter the class's
  visible methods, before the methods of its interfaces among the limits, and the class's text; the
  value converts to the class, to a base of it and to an interface the class implements, as C#
  converts a value of a type parameter to its class constraint; and a method that the class and an
  interface among the limits declare with the same parameters is `ambiguous-call`, as for two
  interfaces, where C# takes the class's member. These are the build's readings, which the record
  marks. A class of `std/` that the prelude brings, `HttpHeaders` (W1), stands as a limit as any
  class does, though one after `:` is `not supported` (K6, above): the record's reading
  under W1.
- F12: of two functions that do not differ in their parameters the second is `duplicate-function`,
  and it is left out of overload resolution, so a call of the name gets no second error (E1).
- O5: an arm of a postfix `else` that names a type the call cannot return beside its success, and
  an arm that recovers with a value of another type than the success, are `type-mismatch` at the
  arm; a case the arms leave out propagates as O2 says, or is `unlisted-case` where the calling
  function does not list it.
- T2 with T29 and L6: `decimal` beside a floating-point operand is `type-mismatch`, since neither
  widens into the other; a duration under `*`, `/` or `%` is `type-mismatch`, since T29 gives the
  time types `+`, `-` and the comparisons; `"a" + "b"` is `type-mismatch`, since L6 joins text by
  interpolation and T2 gives `+` to numbers.
- F20 with E1: a type, an `impl` block or a `use` inside a block is `syntax` at its line, said by the parser, which reads what stands in it
  all the same, so that the rest of the file is read.
- V13 with C4: the name an arm of a `match` binds is never `unused-variable`, as a loop variable
  is not (V13): the arm declares it, not the program's choice, and V13 names parameters and loop
  variables only.
- T27 with F7: a lambda argument is read after the other arguments, with the parameters' types they give, and what its body gives
  binds the type parameters of its result, in rounds where one lambda gives the parameter of another. The body is read once for that
  and once under the type it lands on, whose errors are the ones reported. A lambda with types of its own given to a parameter of a
  bare `T` gives it nothing: the call is `cannot-infer`. What the body gives is kept for a second question of the same lambda with the
  same types of its parameters and of the variables it sees, the same word `move` of its parameters, which the function type gives one
  that the lambda writes no type for (issue K1106), the same knowledge of the variables (N3) and the same moves (U12), since each of
  the two readings of a body reads the calls in it (`LambdaGives` in `Checker.LambdaResults.cs`, `BodyReading` in
  `kz/inferred-lambdas.kz`; issue K1086). `n` lambdas inside one another are so `n + n (n + 1) / 2` readings of a body, 324 for 24, and
  not `2 (2^n - 1)`; a test of each compiler holds the count. Lambdas that functions of one name ask for with other parameter types
  are read for each. The type of its own that a lambda with written types has beside a union (F13, D9) is kept in the same way.
- M11 with L17: a list literal given to a parameter is read for its own type and then under the parameter's, and the calls
  among its items at the first of the two alone (`UnderType` in `Checker.Calls.cs`; issue K1107), so `n` of them inside
  one another, each in a call, are `2 n` readings; a test holds the count.
- F14 with L17: for a function that is not overloaded the parameter's type reaches a literal
  argument (L17), so `H(1)` with one `H(byte b)` compiles; with a second `H` declared, F14 gives
  the literal its own type for the pick, and the same call fits no function.
- F13 with F14: a call that fits none of the functions of its name is `argument-mismatch` at the call
  where the name has more than one function in the pick; a name whose second function is
  `duplicate-function` has one there (the reading on F12 above), so its call keeps the error of its
  argument. A count of type arguments that no function of such a name has is that `argument-mismatch`
  too, where for a name with one function it is E4's `syntax` (the reading on E4 above): it follows
  from the letter of the rule, under which a call that fits none of the functions of its name is
  that error, whatever kept each function from fitting.
- E1 with F13: an argument with an error of its own, or a `void` call standing as one, fits every
  parameter and contradicts none, so a call of an overloaded name that it leaves without one pick
  reports nothing more: the argument may have been meant for any of the functions.
- M7 with M4: what stands after `mut` is a path of data fields from a `mut` variable; two fields of one variable
  are two values and may both be passed; the same path twice, or a path and one it is a prefix of, is
  `mut-at-call`. Inside a method, a field of the instance named alone (K7) stands there too, where it is `mut`:
  one without `mut` is `mut-required`, the same field twice is `mut-at-call`, and one inside a lambda is passed
  as well, through the reference to the instance the lambda holds (F11 with K2); the emitter gives the call the
  field's own place, so the callee's write is the field's. A path of data fields is given the place at its end: a
  block on the path with one count, which the variable holds alone, is written where it stands, and one another
  value holds is copied into the place that held it first, the place letting go of it (M4), so that `Two(mut p.A,
  mut p.B)` copies a shared block of `p` once and the place of `p.A` stays where `p.B`'s is taken. The place is
  taken after the other arguments ran, as a variable's is *(assumed, M7)*. The callee holds a pointer into the
  variable's block while it runs; nothing it reaches frees that block, since a call reaches a variable of its
  caller only through `mut`, and the variable or a path beside a path into it is `mut-at-call` (`Overlaps` in the
  checker; the line `mut-path-fenced` of `ListTests` holds it).
- M7's reads, a reading of this directory: the checker reads each expression of a statement whole, in the order it runs: a call's receiver or the value it calls, then its arguments as
  written (D11), an operator's left operand, an index's target and a `with`'s target before what follows them, and an interpolation's holes as written, a hole of a `string` holding what it read until the interpolation is made and a hole of
  another type made text where it stands; a hole closes on its line, so what changes a place inside one is a `mut` argument. Either side of `??` or of `c ? a : b` is its value (N4, T40). A statement inside an arm is read on its own, while what it
  changes, a `mut` argument, an assignment or a `mut` method, changes it within the expression around the arm; and one `changed-while-held` is reported for each change, at its line, however many reads it meets and statements it stands in (E1). A
  `mut` method of a `data` type (D16) changes its receiver while the call holds its arguments, as an argument after `mut` does, since M7 takes the receiver of every `mut` method as what its call takes as `mut`. `Add` changes its receiver after
  its argument ran, so a read of the receiver in its argument meets no change, while a call in its argument that changes the receiver is the error; the emitter's `Add` counts its item before the list grows. Having a `void` success (O10), it
  stands only as a statement, an arm's among them. A lambda in its argument that reads the receiver, as the argument's value or an arm's, holds the receiver while `Add` changes it, and so does one given to a call or a `with` there whose value is
  of a type that can hold a function value: the checker follows the value through every part whose type can hold one, so `fs.Add(Wrap(() => fs.Count))` is the error, and a value of a type that can hold none ends it, so `xs.Add(Count(() =>
  xs.Count))` and `xs.Add(Count(Wrap(() => xs.Count)))`, whose `Count` gives an `int`, are not. As M7 says, a type parameter can hold one, and so can a `data` type when one of its type arguments can, whether a field stores it or not (section 4),
  or when a field of it, its type read with the type's arguments in place of its parameters as section 4 assumes, or of a type derived from it can ("confirmed"), at any depth: a type met again on the way, `Q<() => int>` through the field `N` of a
  `data Q<T>(int X, List<Q<() => int>> N)` read at `Q<int>`, answers by its type arguments alone, since its fields were read at the first meeting, which ends the walk for a type that holds itself with other arguments, `P<List<T>>` in a `P<T>`. A
  map can when its value can, a class when a field of it can, as section 4 assumes, a field of a function type among them (R9), or a field of a class derived from it, of the file, of a folder it uses or of `std/`, which K6 lets stand where its
  base does, an interface when such a class that implements it can, an actor's reference holding none, and a nullable type is the union of N1. A function value is copied, and so is a `data` value or a union made of function values and copied
  types: the checker marks a read of one that a change meets while the expression holds it, and the emitter counts it once more for the expression (above), the cost the design record names.
- D9 with C4: a value of a union stands where a union is required only, since a union is one of its
  cases only after a `match`: a `byte | short` is no `int`, and a union of two data types derived
  from one base no value of the base; each is `type-mismatch`.
- O2 to O4 with F7: O4 keeps a call's cases only as the subject of a `match` and where a written union
  type stands for its value, a variable's, a result's, a parameter's, a field's or a list's item type,
  so a call that a lambda with an inferred result returns unwraps (O2), and the result F7
  infers from the value lists no case: a case the calling function does not list is
  `unlisted-case` (O3).
- O4 with F13 and T27: a call that stands as an argument is read whole, and each function of the name reads it by its own
  parameter: a parameter whose type is a union that names a case of the call beyond its success, with the type arguments the call
  writes or the receiver gives (`Add` on a `List<int | NotFound>` among them, and `T | NotFound`, whose `T` the success then
  fills), keeps the cases and fits the whole result; any other parameter takes the success, `int | string` for an `int | NotFound`
  call among them, and so does a type parameter the arguments infer, as the parameter is read before the inference. One test,
  `Types.KeepsCases`, decides it at a parameter and at every other place a call's cases can be kept: a variable, a result, a field,
  a list's items. A `T?` of one type is no union of cases there, nor in a variable or a result, so `int? x = Find(id)` unwraps, as
  O4's sentence on a type the success converts to says. Of a function whose parameter keeps the cases and one that takes the
  success, the one that keeps them is picked where it is the exact fit for the call's whole type; the exact fit is read first, so
  `Show(int)` wins over `Show(long | NotFound)`, which fits with a widening. Where no function fits, the call's error stands alone
  and no case of the argument is passed on beside it (E1). A type parameter in such a union takes from a call that keeps the cases
  its success alone, so that a case the union does not name is the call's `type-mismatch`, and from any other argument its own type
  less the cases the union names; a case of the argument whose shape a case that holds the type
  parameter has, a list, a map, a data type of the same name or a function of the same count of parameters, is read through that
  case first, so that `List<int>` gives `T` = `int` in `T | List<T>`, and a literal binds the type parameter
  to its own type where the union names no case of that type, `F(5)` in `T | string`: `Infer` and `Unify`
  in `Checker.Calls.cs`. A list literal keeps the cases at a parameter whose item type names a case of an item call beyond its
  success, and fits exactly by the whole result of each item call whose cases the item type keeps and by its own item type for
  every other item, so that of `Show(List<int>)` and `Show(List<int | NotFound>)` the call `Show([Find(1)])` runs the second (section
  5).
- N3 with N7: the flow is C#'s, as section 4 names it: a test narrows the branch it guards, `!`, `&&` and `||` as they come
  out, and an `if` whose block always leaves the code after it; where ways meet, at the end of an `if`, after the arms of a
  `match` or an `else` and at the head of a loop, a path is known not null where every way that reaches the point keeps it. A
  loop's condition and body are read again from what a round leaves, what the condition's own `mut` arguments end among it,
  their diagnostics dropped, until a reading keeps what it began with; after the loop holds what a false condition shows,
  joined with what holds at each `break`, a `for` leaves with what its head holds as well, since it can run no round, and
  `while true` leaves by its `break`s alone. A declaration of a value that is not null narrows its variable, as C# reads
  `string? s = "a"`. An assignment's narrowing lasts past the block that holds it where every way that reaches the join keeps
  it: `if f == null { f = "x" }` narrows `f` after the `if` (section 4). What the left side of `&&` or `||` shows holds past
  the right side only where the right side did not change it: `e != null && Cleared(mut e)` shows nothing of `e`, since the
  `mut` argument ends the narrowing as an assignment does (N7). An arm of a `match` that no `null` reaches, a type's, a
  literal's or an `else` after the `null` arm, knows the subject's variable or path of fields not null, as C# reads a pattern,
  so that after a `match` whose `null` arm leaves the variable is known not null.
- N3 with N7 and M7: a `mut` method the checker reads, `Add` and `Clear` of a list, ends no
  narrowing. Section 4's "a call of a `mut` method on a value that a narrowed path runs through" is
  read as a path through the value to a field of it, and a list has no field; the value itself has
  its type, not the nullable one, inside the method, which cannot make it null.
- N3: `== null`, `!= null`, a `match` with a `null` arm, `??`, `?.` and `?[` read a variable or a
  path of fields known not null as the nullable type it has, so that a second test, a `null` arm and
  `u?.Name` after `if u != null` read as C# reads them; any other operand of them keeps what it
  changed, so that `Take(mut x) ?? d` ends what was known of `x` (N7). An `==` beside a value reads
  the variable as N10 says.
- N2: an operand of any operator but `==` and `!=`, which N10 lifts, is `nullable-unchecked`, and
  the error's line below it says how to check (section 4); so are a condition, the list of a `for`, the list of an index or a part, an
  index of a list or of `?[`, a member read
  through the value, the value `with` copies, and a value where the type it makes nullable is
  required, which takes `nullable-unchecked` in place of `type-mismatch` there. A variable passed as
  `mut` is read as its own type (N7), so that a `string?` given to a `mut string` is `type-mismatch`
  with M7's text: no check makes it a variable of the parameter's type.
- N6 with N1: `null` where nothing gives it a nullable type or a pointer, in a variable declared
  without a type or as the argument of a type parameter, is `type-mismatch`, and so are `null`
  compared with a value that is never null, and `<`, `<=`, `>` and `>=` with `null`. A `null`
  argument of a call the checker does not read carries no error (E1).
- N4: `a ?? b` has the type `a` makes nullable where `b` fits it, and `a`'s nullable type where `b`
  fits that alone, as C# types it; after it holds what held before `b`, since `b` runs only where
  `a` is null.
- N5: a chain of `?.` and `?[` has the nullable type of the member or the item it ends with (of a `weak` item its read, R3), and
  that one's own type where it is nullable, never a `T??`; a member after them in the chain reads the member or the item before
  as its own type, so that a nullable one there is `nullable-unchecked`, unless a test showed that member's path not null (N3),
  as C#'s analysis narrows it: after `if u?.Email != null`, `u?.Email.Bytes` and `u.Email.Bytes` both read `Email` as a
  `string`, and after `if xs?[0] != null` `xs` is known not null, as C# reads `?[]`, while `Find(1)?.Email.Bytes`, whose path is
  no variable's, stays `nullable-unchecked`; a parenthesis ends the chain. A call in the chain, `a?.M(x)`, is read as the same
  call on the value's case, whose result the chain makes nullable, a `T?` as it is and a union with `null` among its cases, and
  a `void` one as it is, a statement, O10's `syntax` as a value; a `mut` one reads the place the chain names as M5 reads the
  receiver of the same call without `?.`, an item of a list and an entry of a map that place holds among it, and is
  `nullable-unchecked` on a path a call can change (N9) whose arguments run a call, the error it gets with that call on the line
  before it; after a member or an item of the chain, a `mut` call is what the same call in a test's branch is. After `?[` holds
  what held before its index, since the index runs only where the list is not null, and an index that changes the list is
  `changed-while-held` (M7), since the list is read before it.
- N10 with N3: a nullable side of `==`, on either side, beside a value whose type is not nullable, read as the checker
  typed it, so that a variable known not null counts as such a value, is known not null where the
  test holds; beside another nullable value it is not, as C#'s analysis reads both.
- N1 with C9 and O8: an arm may name `null` (section 4), which covers the case `null` (section 4,
  assumed: a reading of the rule, which names the arm itself). Over a subject whose type has no
  `null`, a `string` or a union without `null`, the arm builds with no diagnostic, covers nothing
  and is emitted as a branch past it (section 4), the checker and
  the emitter reading such an arm through one test, `Types.NullArmReachesNothing`; a second `null`
  arm is `unreachable-arm` (section 4, assumed);
  over a subject of a type parameter the arm is `type-mismatch`, as
  `null` where a `T` is required is (N6), which section 14 holds open.
- R7 with E1: every `raw` block in a package without the grant is `raw-not-allowed`, one inside
  another among them, since each is a block the grant would allow; its body is checked as one with
  the grant is, so a read through a pointer there raises nothing more.
- R7, R12 and R16 with E1: a `naked` function in a package without `allow raw`, and a function of
  the C calling convention in one without `allow native`, gets the grant's error alone, and an
  `asm` outside a `raw` block gets `raw-required` alone, where the list above names a part of them
  that the checker does not read: that part is read with its diagnostics dropped.
- R10 with E4 and T1: `&` before the name of a function, a C function or a type is `syntax`, since
  R10 gives `&` a variable, a field or an element; an offset that is no `int` or `long` and no
  integer that widens into one (T8, T23), a `ulong` among them, a pointer where a `long` or a
  pointer to another type stands, and `p - q` or a comparison of pointers to two types are
  `type-mismatch`, since R14's forms alone convert a pointer and R10 counts elements of one
  pointee. No type is expected of a literal offset, so it takes the one L10 gives it, a `long` for
  `p[3000000000]`. `n + p` is the offset `p + n`, as C# writes both.
- R10 with F11: a function value holds what it captures (F11), counted references among them, so
  a pointer to a type that holds one is `counted-pointee`.
- R10 with E1: a read and a write through a pointer outside a `raw` block are a `raw-required`
  each, so `*p = *q` is two, as Rust reports each operation that needs `unsafe`.
- R11: each breach of the template's rules is an `asm-operand` of its own, at the line of the
  template, of the operand or of the word the rule names, so a name the template uses that no
  operand has and an operand the template does not use are two; a template whose braces or
  placeholders cannot be read is one, and its operands then count as used (E1).
- R11: an operand in an explicit register is read against Rust's tables of x86-64's registers: a
  smaller view or an alias is the register itself (`eax`, `rax` and `al` are `ax`), and the type a
  value in it takes is that of the register's class, `reg`, `reg_byte` or `xmm_reg`; `sp`, `bp`,
  `bx` and `ip` and their views are `asm-operand`, as Rust takes none of them as an operand; a
  register that two inputs, or two outputs, name is `asm-operand` at the second, an `out`, an
  `inout` and an `inlateout` being an input and an output each, as Rust's compiler counts them,
  since an `out` may write its register before every input is read and a `lateout` is, in the
  Reference's words, "identical to `out` except that the register allocator can reuse a register
  allocated to an `in`", so an input and a `lateout` of one register are not; such an operand
  stands after the operands without a name, as Rust's rule says, and the template names it
  nowhere. `clobber_abi` takes outputs in explicit registers.
- R11: a pointer and a C function go into `xmm_reg` as into `reg`, since Rust's table counts a
  pointer and a function pointer as the 64-bit integer, which `xmm_reg` takes; `const` or `sym`
  with a block after the word, or with `=>`, is `asm-operand`.
- R12 with R11: the body of a `naked` function is `naked-body` at its first statement that is not
  its one `asm`, at the second `asm` where it holds two, and at the declaration where it holds
  none; an operand there other than `sym` and `const` is `naked-body`, `clobber_abi` and `options`
  among them, since R11 counts both among the words of the operands, and the template's rules are
  checked beside it, so that operand unused by the template is `asm-operand` too, while Rust's rules
  of the outputs and of `label` are not, every output and `label` there being `naked-body` already.
- R13 with F12 and V10: a declaration of state gets one `static-state`, judged in the order R13
  lists its causes: the grant, the type, the initial value, `pub`. The initial value is read where
  a function's default is, with the functions, types and state of the file visible, the state
  declared after it among them (F6), and no variable of the top-level code, so such a variable
  there is `unknown-name`. A `data` value made of constants is one, as F12 counts it for a default,
  and the C# compiler says `not supported` to state that starts at one with fields and to state of a
  union, which the compiler written in Kurz builds. A read of state in an initial value or a default is no constant, and
  that error is the value's one, with no `raw-required` beside it (E1). State whose name is
  `redeclared` is read with its diagnostics dropped, and its name then stands for state of the
  error type, where no other state has it (E1).
- R13 with K7 and K18: inside its class a field of the instance, a `static` field and a method of
  the class hide the state of their name, as a method of the class hides a top-level function of its
  name there (section 4), and as C# finds a member of the class before a name outside it. That holds in
  a method, inside `raw` and outside it, in a lambda inside a method, in the default of a field of the
  class body and in the initial value of a `static` field: the name reads and assigns the member, and
  in a `static` method a field of the instance is `static-mismatch` (K19). Outside the class, and in a
  class with no member of the name, the state is reached as R13 says, and a variable or a parameter
  named as it is still `redeclared` (V9), while `x = v` assigns it (V8).
- R14 with R15 and T1: `void` has no size, so `SizeOf<void>()`, `List<void>.FromRaw(p, n)` and
  `List<void>.Allocate(n)`, which count elements of that size, are `type-mismatch`, as R14 says of `p + n`, `p - n` and
  `p - q` of a `void*`. `Ptr<T>(x)` takes a pointer, a `long` or an integer that widens into one (T8, T23),
  as a `long` parameter takes it, and a `ulong` is `type-mismatch`.
- R16: each argument in the place of `...` that C would widen is a `native-type` of its own. A
  `mut` parameter is `native-type` at the declaration, and a call of the declaration is read with
  `mut` before that argument or without it (E1).
- R18 with N3: a test guards where N3 would narrow, and only there: the block of `if` and `while`, the
  right side of `&&`, `!` turning a test around, the `else` and the right side of `||` after a test
  turned around, and the rest of a block after a test turned around whose block always leaves; a `bool` stored from `IsSupported` guards nothing, and
  `IsSupported` is a `bool` wherever it stands. A test of a class guards the classes it derives from,
  as C#'s classes derive (`X86.Sse41` guards `X86.Ssse3` and `X86.Sse2`; `X86.Aes` and `X86.Sha` derive
  from `X86.Sse2`), and not those derived from it. A function an intrinsic stands in is not guarded by
  the test around its call. A lambda made in a guarded block is guarded inside it, as N3 keeps what
  was known where a lambda was made.
- R18 with F14 and L10: an immediate, a parameter C# types `byte` and takes as a constant, is an `int`
  in the pick of the overload, so that a literal's own type fits it, and then a constant that does not
  fit the parameter's type is `constant-overflow`, and one that fits and lies past the lanes of a
  parameter that names a lane, `Extract`'s `index`, is `lane-out-of-range`.
- R18 with T19: the lanes of a vector are C#'s ten number types, `decimal` not among them, and another
  type is `type-mismatch`, as an unmet limit is. A class under `Arm` is read as on any target: its
  test is a `bool`, its block is checked, and `intrinsic-unguarded` stands outside a test of it.
- K7 with V8 and V9: inside a method a field of its instance is a name, read and assigned as
  `Count = Count + 1`, as C# reads it, so a parameter or a variable of a method named as a field, and
  a method named as a field, are `redeclared`, as two fields of one name are; `this` outside a method
  is `unknown-name`, but in a `static` method and in the initial value of a `static` field, where it
  is `static-mismatch` (K19). A `static` field or method of the class is a name there too, and in a `static`
  method, and a method of the class, `static` or not, hides a top-level function of its name inside
  the class, as C# reads it.
  A field of the class body is a name in the default of a field below it, read
  through the instance being built, before the defaults of the fields after it run, as C# runs a
  field's initializer before the constructor's body. A `static` method of the class is a name in a
  default too, and a method of the instance is none, as C# refuses an instance member in an
  initializer and no `static` one. Both hold where a top-level function has the name, which a member
  of the class hides in a default as in a method: the `static` method is called, and a method of the
  instance, or a field below, is `unknown-name` with the reason (V10).
  A field of the body of the name of a field of
  the primary constructor is `redeclared`, as two fields of one name are, and a top-level variable
  is no name in a default, as it is none in a method (F16).
- K14 with C#'s constructors (section 4): a construction picks among the primary constructor and the
  constructors of the body as a call picks an overload (F13), and a class without a primary
  constructor that declares one has no empty one, as C# makes none. The arguments of `: this(...)`
  read the parameters and no instance, as C#'s initializer does: the checker reads them in a frame of
  the class marked as one without an instance, as a `static` method's, so that a member of the
  instance there is `static-mismatch` with a text that says no instance exists yet and a `static`
  member of the class is read (the `static` member assumed). Of a class with no primary constructor,
  no base and no derived classes, each field of the body without `=` is assigned on every path of each
  constructor that calls no other, read as C#'s definite assignment reads a `readonly` field and
  Rust's an immutable binding: the paths join where the paths of N3 join, a loop is read again until
  what it keeps holds, a `while true` leaves by its `break`s alone, and a `throw` leaves no path. The
  base's constructor runs before the body, as C#, Java and Swift run it: the one `: base(...)` picks,
  whose arguments read the parameters and no instance, else the one that a call with no arguments
  reaches, the defaults of its parameters given, as C#'s implied `base()` *(assumed: the build's
  reading of what a call with no arguments reaches, which the rule does not name)*, and where the base has none
  the constructor that implies it is `argument-mismatch`, as C#'s CS7036, and `: base(...)` in a class
  without a primary constructor and without a base class is `syntax`, where in a further constructor
  of a class with a primary constructor it is `constructor-must-chain` (for a class without a
  base class and for one with a base class). `base` is read as that word right after a
  constructor's `:` alone, as `as` in a `use` line, and is a name everywhere else (L18).
- K20 with T6, T7 and T25: the initial values of the `static` fields are checked class by class and
  field by field, in source order, and a read of a field whose value is not checked yet checks that
  field first, so that every read is the constant its field holds. A read of a field whose check is
  under way closes a cycle: one `static-cycle` at the field of the cycle that comes first in the
  file, its message naming the fields from there in the order they read each other, and every field
  of the cycle refused, so that a read of one adds nothing (E1); two cycles that share a field are
  one error, two that share none are two. An initial value that is no constant is computed at the
  field's first read, and the walk of the whole program's calls (`Semantics/ThrowSets.Statics.cs`)
  reads where it leads: back to its field by way of calls, one `static-cycle` for each such cycle at
  the field of it that comes first in the file, with the shortest way in its message, or to a wait,
  one `static-wait` at the field, for each field that is on no such cycle. A call that the value picks
  when it runs, of a function value, through an interface or of a `virtual` method, is on no way: the
  runtime meets what it leads to (`static-reentry`, `static-wait-at-run-time`). The program that a fork's
  child runs computes anew what a thread it lacks was computing, where issue K1299 had
  named an error there *(assumed)*: the child has no other way to a value, and the code computes nothing twice
  in one process.
- K9 with E4: `mut` before a method of a class is `syntax`, since K9 gives the marker to the methods
  of values (M5) and a method of a class changes its instance without it.
- M4 with K2: an assignment into a `mut` field of an instance reads its value first, then the
  instance, as an assignment into a path does, and Rust evaluates the right side of an assignment
  first; a lambda that captured the instance, or a `data` value that holds it, assigns the field
  and writes into what the field holds too, by the field's name inside a method as well, while an
  assignment of the captured variable itself, or into a `data` value's path, stays `capture-assign`
  (F11 with K2: through a `data` value, assumed; a write into what the field holds, `b.Xs[0] = 2`
  and `b.Xs.Add(2)`, as M5's proposed reading of K2 for paths takes it outside a lambda).
- N9: a path through a `mut` field of an instance, and one that starts at a `mut` parameter, `this` of a `mut` method of a `data` type among them (the parameter itself *(assumed)*), is narrowed up to the next call or assignment of any kind, a copy by `with` that computes a field of the body again
  (D16), `print` and an interpolation of an instance, of a `data` value whose type or one derived from it declares `Text()`, or of a type parameter whose limit does, among the calls (A5), so a lambda, which runs after them, knows nothing of such a path; but a call of a function or a member the
  compiler writes that runs no code of the program (`RunsCode`), `print(1)` and `xs.Add(1)` among them, with no function value, no instance, no value that holds one and none whose type is a type parameter or holds one *(assumed)* among its arguments (`AssignsNothing`), and an assignment of a variable
  the function declares (`AssignsOwn`), end it only for a path with a `weak` reference in it (the arguments, the `mut` parameter whose assignment ends it and the `weak` path *(assumed)*); a path through fields without `mut` that starts at no `mut` parameter keeps its narrowing, as N7 reads it. A read
  of a property is such a call, in a test of `null` too, and a path through a property is no path a test narrows (K7, issue K893). A comparison shows a path through a `mut` field, or one that starts at a `mut` parameter, only where no call and no assignment that ends the check of such a path
  (`AssignsNothing`, `AssignsOwn`), any one for a path with a `weak` reference, runs in it after its read of the path, in the other side or in the index of a `?[` (issue K897), and any path only where no `mut` argument and no assignment in an arm changes it there (N7), as in `a?.Email == Clear(mut a)`,
  whose chain M7 holds nothing of. A call of a `mut` method on a value, after `?.` too, ends what was known of the paths through that value and keeps what was known of the value itself, but where the value is a `mut` parameter and the call runs code of the program, which ends the check of the
  parameter too (N7, N9, issue K886). An assignment ends it after its value, and a write into a list or a map after its value and then its index or key, in the order they run (M4), so `Head = Head.Rest` reads a narrowed `Head`, while a call in the value ends it before the index; an assignment of a
  field that the checker refuses narrows nothing *(assumed)*, and the one a constructor makes to a field without `mut` (K14) narrows it as an assignment of a `mut` field does. A write into a list or a map that a variable holds, itself or through `data` fields, `xs[0] = 2`, keeps the narrowing of a
  path with no `weak` reference in it and ends it for one with a `weak` reference, while one into what a field of an instance holds, `h.Xs[0] = 2`, ends it. A read or a write of a map's entry whose key type compares by an `equal by` clause, `m[k]` and `m[k] = 2`, ends it as a call, since it runs that
  `==` and the key's hash. A `mut` method on such a path, and an item or an entry written into it, read where the path was narrowed and after a call in the arguments or the value ended that, is `nullable-unchecked`, the error it gets with that call on the line before it, where the build wrote into the
  `null` the call left. Its help line, and that of the same call after `?.`, says that the call can set the path to `null` and to run it into a variable first, ``help: `Drop(c)` can set `c.Items` to `null`: run it into a variable before this line``, the call as its source writes it, or "a call in this
  line" where the call is no call of a function or a method.
- R2 with R4: a ring of classes is reported once, at the line of its class declared first, with the
  path of fields that closes it; a field holds a class through a list, a map's key or value, a union's
  case and a `data` value's fields, at any depth, and a field of a class some class derives from holds
  each class derived from it, whose instance it can hold *(assumed)*.
- K13 with D3: `==` on a class some class derives from, and a key of it, read the fields that count of
  each class derived from it too, whose instance the value can be, so that such a field of a type `==`
  does not take makes `==` on the base `type-mismatch`, as D3 reads a `data` type's derived types
  *(assumed)*.
- R9 with R2: a field whose type can hold a function value, `mut` or not, reaches every class an instance of which a lambda of the program captures: the
  lambdas of the file, of `std/` and of the folders the file uses, each captured variable read through its type as a field is, and a type parameter
  through every type argument a call of the program gives it. A list, a map, a union, a nullable type and a `data` value that hold a function value
  count as a function type does *(assumed)*. Of those lambdas the field counts the ones whose type it can hold, `Types.Assignable` to one of the
  function types its type holds, and the ones a function value such a lambda captures can be, until none is added; a ring needs a `mut` field, or a
  lambda that takes the instance while it is built, in the value of a field or in a constructor before each field has its value, since such a lambda can
  stand in a field without `mut` (issue K1085, *(assumed)*: before each field has its value); a lambda made there takes the value of a field that cannot
  change and not the instance (F15, `Checker.HeldField`); a type on the way that names a type parameter counts every lambda, so that a lambda that
  captures an `HttpResponse`, whose streamed body is such a field, closes no ring unless it can be that body. The rule is judged after every body, when
  the lambdas are known, and the text of a ring through such a field names R9 beside R2 *(assumed)*. A class of `std/` with such a field is a step of
  the file's rings too; a ring of `std/`'s classes alone, which a lambda of the file closes, is reported at the line of the file's first lambda that
  captures a class of the ring *(assumed)*, or, where the field counts a lambda of `std/` or of a folder that captures a class of the ring only through
  a function value a lambda of the file captures, at the line of the file's first such lambda *(R9, assumed)*. A ring of classes of `std/` or of a
  folder alone, which a lambda of `std/` or of a folder closes through a type argument that only a call of the file gives, is reported at the file's
  first such call, since the checker of `std/` or of the folder does not see that call, a call counting only where it gives the argument to a lambda a
  field of the ring counts, a reading of that answer *(assumed)*. One that neither a lambda nor a call of the file closes is `std/`'s own, or the
  folder's. A stored lambda is counted as a function value is, a read of the field for a call takes a count of its own (K2), so a lambda that replaces
  the field it is called through runs on, and the instance's release lets go of the environment. Pinned by the function fields' programs of `ListTests`.
- R10 and R13 with K2: an instance is a counted reference, so a pointer to a class, or to a value that
  holds one, is `counted-pointee` and state outside a function of such a type `static-state`.
- A9 with A7 and A15: a `Text()` without `pub` makes `not-visible` every `print`, interpolation and
  `string.Join` (X6) of the instance, and of a list or a `data` value that holds one, inside the class and
  outside it.
- Y6: a `check` tells the checker nothing after it, so that after `check x != null` the variable `x`
  is still nullable (N2), as Rust's `assert!` narrows no type, where C#'s `Debug.Assert` tells its
  flow analysis the condition held. A comparison shows its sides' values where it stands alone or in
  parentheses and each side shows its value as a hole of an interpolation does; a test's name is its
  own by its value (Y1), so that `"A"` and `"\u0041"` are one name. Pinned by
  `CheckerTests`.
