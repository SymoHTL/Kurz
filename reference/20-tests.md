# 20. Tests

A program's tests are `test` blocks at the top level of its files, which `kurz test file.kz` runs, each in an
actor of its own, and `check`, a statement that stands in any code (§2, §11; issue 586,
comments 6992687784 and 6993110710, and the owner's answers of 2026-11-20, comment 7051499099, each rule
marked as it stands), and `advance`, which moves the runtime's clock in a test (Y10). The cluster test of
§13 and `mock` are read and answered `not supported` (Y8, Y9). The testing framework the owner chose on
2026-12-15 (§13, issue 833), a process for each test, case files, checked allocators, a value for the run, a test's
bound of time, rows, filters, tags and skips, samples of documentation, snapshots, mutants, swept seeds and walked
interleavings, and runs of the tests a change reaches, stands in Y12 to Y27 as the record holds it; of it this build
runs each test in a process of its own (Y12) within its bound of time (Y16), picks the tests a filter and tags name,
skips a test that writes `skip` and writes the events of `--format json` (Y18), and reads a test's tags, its skip
and its bound in any order after its name (Y27), with their cases, and the rest stands with no case, since this build
does none of it.

### Y1 (decided, §11, §13) `test "name" { ... }`, and its words

A test is a block `test "name" { ... }` at the top level of a file: the word `test`, a string literal of
one line, plain or raw (L20), with at least one character, its name, and a block that opens on the line of
the name, as an `if`'s does (C1). The name is printed as written, so that it fits its result line (Y3); the
empty name, `""` or `r""`, and a `"""` block (L13), raw or not, are `syntax` at the line of the `test` (E4)
(§11, the owner, 2026-11-20, issue 586, comment 7051499099, Q12 (a) of comment 6998786049, which replaces
the reading of the build said back there, every literal with no hole a name). A hole in the name is `syntax`
at its line (E4) *(assumed: F19 of issue 586, comment 6993110710, a reading of the build said back there)*.
A `test` block inside a declaration or a block, a function's, a lambda's, an `if`'s, a class's or another
test's, is `syntax` at the line of its `test` (E4), and the parser reads the block and goes on with what
follows it; a second test of one name in a program is `syntax` at the line of the second, its text naming
the line of the first *(assumed: D3 of issue 586, comment 6992687784, said back there)*. The names are
compared by their value, so that `"A"` and `"\u0041"` are one name (§11, the owner, 2026-11-20, issue
586, comment 7051499099, Q10 (a) of comment 6994632453 at its lean). A test's own bound of time stands between its name
and its block, `test "x" within 10min { ... }` (Y16; §13, the owner, 2026-12-15, issue 833, TF7 of comment 7735492945, "60 s default + own
bound"). This build reads it there, `within` and a number literal, in any order with the test's tags and its skip (Y27), as
`ParserTests` holds, and ends the test's process at that bound (Y16). A test's tags and
its skip stand there too (Y27), and a test with parameters takes its rows after its parameters (Y17).

`test`, `check`, `mock` and `advance` are words only where their form stands (L18): `test` at the start
of a statement before a string literal, or before `cluster` and a token that can start an expression and
is no `[`; `check` and `advance` at the start of a statement before a token that can start an expression
and is no `[`, so that `check(x)` and `advance(d)` are those statements, as `const assert(` is the
statement of T37; and `mock` at the start of a statement where a type, `with` and a type follow it.
Before `=`, `.` and `[`, and everywhere else, each is a name, and a variable named so keeps its meaning
there. A call of a variable named `check` or `advance` at the start of a statement is the statement, as
every other `const assert(` at the start of a statement is (T37): a function value so named is not called
there, and a declaration of a variable whose type is so named, `check x = 1`, is a `check` of `x` with
`= 1` after it, `syntax` at its line (E4) *(assumed: D2 of comment 6992687784, said back there, and F9 of
comment 6993110710, a reading of the build said back there, for `advance(d)` and for the declaration)*.
That `check(x)` at the start of a statement is the statement, so that a program that calls a function value
named `check` there reads as a `check`, is F9 as comment 6994632453 said it back (§11, the owner,
2026-11-20, issue 586, comment 7051499099: that reading stands).

Case: [tests/test-in-function.kz](../corpus/tests/test-in-function.kz)
```kurz
void Check() {
    test "inside a function" {
        print(1)
    }
}

Check()
```

Case: [tests/test-name-twice.kz](../corpus/tests/test-name-twice.kz)
```kurz
test "adds" {
    check 1 + 1 == 2
}

test "adds" {
    check 2 + 2 == 4
}
```

Case: [tests/test-name-empty.kz](../corpus/tests/test-name-empty.kz)
```kurz
// a test's name has at least one character, so that no result line reads `test "" ... ok`
test "" {
    check 1 + 1 == 2
}
```

Case: [tests/test-name-block.kz](../corpus/tests/test-name-block.kz)
```kurz
// a test's name is a string literal of one line, so that it fits its result line, and a `"""` block is none
test """
    adds
    """ {
    check 1 + 1 == 2
}
```

Case: [source/test-words-as-names.kz](../corpus/source/test-words-as-names.kz)
```kurz
test = 1
check = 2
mock = 3
advance = 4
print(test + check + mock + advance)
```

Case: [source/check-call-is-the-statement.kz](../corpus/source/check-call-is-the-statement.kz)
```kurz
// `check(x)` at the start of a statement is the statement, a `check` of `(x)`, so that the function value the variable
// `check` holds is not called there, and is called by another name
check = (bool b) => print("called {b}")
check(true)
f = check
f(false)
```

Case: [source/check-before-bracket-and-dot.kz](../corpus/source/check-before-bracket-and-dot.kz)
```kurz
// before `[` and `.` at the start of a statement the word `check` is a name, so that a variable named so keeps its meaning there
mut check = [1, 2, 3]
check[0] = 7
check.Add(4)
print(check[0])
print(check.Count)
```

Case: [source/test-and-mock-as-type-names.kz](../corpus/source/test-and-mock-as-type-names.kz)
```kurz
// `test` before `cluster` and `=`, and `mock` before a name and `=`, start declarations of variables whose types are named so
data test(int N)
data mock(int N)

test cluster = test(1)
mock x = mock(2)
print(cluster.N + x.N)
```

Case: [source/check-declaration-is-a-check.kz](../corpus/source/check-declaration-is-a-check.kz)
```kurz
// `check` before a name at the start of a statement is the statement, so that a declaration of a variable whose type is
// named `check` is a `check` of `x` with `= check(1)` after it
data check(int N)

check x = check(1)
print(x.N)
```

### Y2 (assumed, §2, §11, §13) `kurz test`, the tests it runs and their order

`kurz test file.kz` runs every `test` block of the program that file starts, of its files and never of
`std/`'s, one at a time, in the order of the blocks in each file, and runs no top-level code of the
program *(assumed: D1 of issue 586, comment 6992687784, said back there)*. The files, which D1 names and
does not order, run in §4's order of a program's files, their paths relative to the program's root
compared code point by code point (§2, the owner, 2026-11-20, issue 586, comment 7051499099, Q11 (a) of
comment 6998786049 at its lean), an order the build, which reads one file and follows none, does not
reach. It takes `--release`, `--lines` and `--cpu <name>` before the file, as `kurz run` takes them (§2,
the owner, 2026-11-20, comment 7051499099: reading m of comment 6998786049, a reading of the build said
back there, stands), `--seed <N>` there too (Y11), the options that pick the tests and the form of the output there too,
`--filter <part>`, `--only <tag>`, `--exclude <tag>`, `--allow-skips` and `--format text|json` (Y18), and no argument after the file: `--` or another argument there is an error of its
usage, since a test reads no `args` (Y5) *(assumed: F17 of comment 6993110710, a reading of the build said
back there)*. It has no filter by name, no parallel tests and no format of its output but text
*(assumed: D4 of comment 6992687784, said back there)*, and takes a seed (Y11). A case of the corpus that runs its program's tests
carries the header line `// command: test` (chapter 0) *(assumed: the corpus line of comment 6993110710, a
reading of the build said back there)*.
Retired on 2026-12-15 by the owner's answers of issue 833 (§13, the testing framework): "one at a time", by TF2
of comment 7735492945, "Process per test, parallel", under which each test runs in a process of its own, at most
N at a time (Y12); "in the order of the blocks in each file" is narrowed so that the tests start in that order,
N at a time, and their lines stand in that order, one order (Y12, Y3) (§13, assumed there: the order of the
starts, which TF2's answer does not give); and "no filter by name, no parallel tests and no format of its output but text", by that
answer and by TF9 of the same comment, "Also tags and skip" (Y18); and "runs no top-level code of the program"
is narrowed by TF6 of that comment, "Immutable per-run value": the code of a value marked for the run runs once,
before the first test (Y15).

Case: [tests/two-tests-in-order.kz](../corpus/tests/two-tests-in-order.kz)
```kurz
// the top-level code does not run under `kurz test`, and the tests run in the order of the file
print("top")

test "first" {
    print("in first")
}

print("between")

test "second" {
    print("in second")
}
```

### Y3 (decided, §2, §13) What `kurz test` writes, and its exit code

`kurz test` writes a line for each test on standard output, in the order the tests run, unless an error
ends the process (Y5): `test "name" ... ok`, or `test "name" ... FAILED (seed <N>)`, the seed of the run
(Y11; the parentheses assumed in §2), with the words that failed it
indented under it, the words of the log line of the crash that failed it (U24), after its `crashed: `, or
those of Y5's `deadlock`, which is no crash; then a summary, `<n> tests: <p> passed, <f> failed`, each
count written, a zero among them, and `test` in place of `tests` where the program has one,
`1 test: 1 passed, 0 failed` (§2, the owner, 2026-11-20, issue 586, comment 7051499099, Q3 of comment
6992687784 at its lean, and reading n of comment 6998786049, a reading of the build said back there,
which stands) *(assumed: F1 and F21 of comment 6993110710, readings of the build said back there)*:

```text
test "rename fails for unknown user" ... ok
test "survives 60 days" ... FAILED (seed 1234)
    check-failed "names.Count == 2 (3 == 2)" at users.kz:12
2 tests: 1 passed, 1 failed, 0 not run
```

A test's own `print` goes to standard output as it runs, so that its lines stand before the line of its
result *(assumed: D5 of comment 6992687784, said back there, and F4 of comment 6993110710, a reading of
the build said back there)*. Retired on 2026-12-15 by the owner's answer of issue 833, TF2 of comment 7735492945, "Process per test, parallel"
(§13, Y12), of "in the order the tests run", of "unless an error ends the process (Y5)" and of D5: a test's
standard output and standard error are captured and written under its result line, the lines standing in the
order of the file (Y2), and an error that ends a test's process fails that test alone. Those lines stand after the
words of a failed test, the lines of its standard output first and those of its standard error after them, each
indented by four spaces as the words are, an empty line left empty, as cargo-nextest indents a test's captured
output by four spaces (§13, assumed there: the order and the indent, the reading of the build). A run that leaves tests out, by a filter, a tag or a `skip`, counts them as not run in its
summary, `3 tests: 1 passed, 0 failed, 2 not run` (Y18; §13, the owner, 2026-12-15, issue 833, TF9 of comment 7735492945, "Also
tags and skip"). Narrowed on 2026-12-15, of the summary `<n> tests: <p> passed, <f> failed`: a summary writes that
count where it is 0 too, `<n> tests: <p> passed, <f> failed, <s> not run`
(Y18; §13, assumed there: a point of round 3 of issue 833, comment 7738928179, taken at its default). The command exits with 0 where every test it ran passed and neither a `skip`, a filter nor a tag failed the run, and
with 1 where one failed, where a `skip` stands without `--allow-skips`, where the filter or the tags leave every test
out, or where a tag of `--only` or `--exclude` is one no test of the file carries (Y18),
and with 1 too where the run ends before any test, at a value for the run that fails (Y15) or at a value of an
option outside its digits (Y12) (§13, assumed there: the reading of the round of pull request 848, issue 39),
the code of a refused program (§2, the owner, 2026-11-20, comment 7051499099, Q4 of comment 6992687784
at its lean). A skipped test's line is `test "name" ... skipped (<reason>)`, in its place in the order of the file,
with nothing under it, a test left out writes no line, and a skipped test fails the run as a failed one does, with
the exit code 1, unless `--allow-skips` is given (Y18; §13, assumed there: issue 833, comment 7772341891, which
lists the defaults of the product pass of comment 7772358161); under `--allow-skips` a run whose every picked test
was skipped exits with 0 *(assumed: the default of pull request 859, in its description)*.

Case: [tests/check-fails-in-test.kz](../corpus/tests/check-fails-in-test.kz)
```kurz
test "adds" {
    check 1 + 1 == 2
}

test "counts" {
    names = ["a", "b", "c"]
    check names.Count == 2
}
```

Case: [tests/one-test.kz](../corpus/tests/one-test.kz)
```kurz
test "adds" {
    check 1 + 1 == 2
}
```

Case: [tests/test-skip.kz](../corpus/tests/test-skip.kz)
```kurz
// a skipped test does not run, its line names its reason in the order of the file, and it counts as not run; the skip is the run's
// one failure, which fails it where `--allow-skips` is not given, which a case cannot give, since its header names no option of its
// command (chapter 0)
test "adds" {
    check 1 + 1 == 2
}

test "needs a server" skip "no server here" {
    n = 2
    check n == 3
}

test "counts" {
    names = ["a", "b", "c"]
    check names.Count == 3
}
```

### Y4 (decided, §2) A program with no test

`kurz test` on a program with no `test` block writes `error: no test in users.kz` on standard error, and
after it, on standard error too, a `help:` line that names the form, ``help: write a test as
`test "name" { ... }` at the top level of the file``, indented by two spaces (§2, the owner, 2026-11-20,
issue 586, comment 7051499099: reading k of comment 6997332522, a reading of the build said back there,
stands), and exits with 1, so that a run that checked nothing does not look like a pass (§2, the owner,
2026-11-20, comment 7051499099, Q6 of comment 6992687784 at its lean).

No case: the refusal of a program with no test is the command's own, with no id (E2), which a case cannot
expect; `CommandTests` holds its line, its `help:` line and its exit code.

### Y5 (decided, §11, §13) A test runs in an actor of its own

Each test runs in an actor of its own, a child of the runner. The test fails where that actor crashes, by
a `throw`, a failed `check` (Y6), `overflow` in a test build (T5), an overflow of the test's own stack,
the crash of its actor on Linux (U19), or a deadline, or where the runner's wait for it meets `deadlock`
(U18), which then names the test's line, `deadlock at users.kz:4`, since a parked wait keeps no place of
its own; the run goes on with the test after it (§11, the owner, 2026-11-20, issue 586, comment
7051499099, Q2 of comment 6992687784 at its lean) *(assumed: F5 of comment 6993110710, a reading of the
build said back there, for the line `deadlock` names)*. A test's code runs as its actor's, its calls of
one chain (U17), and the runner's wait meets `deadlock` where the test's actor waits on a message only it
can run. *(assumed: a reading of U17 and U18, proposed with the reading of comment 6998754650 and not put to the owner)* Retired
on 2026-11-28 by the owner's answer of issue 673, comment 7237520177, under which layer 3 raises a loop that a child's block
closes (U61), of that reading: "a block of its child's policy among them". Layer 3 raises first where it sees the loop (U61, U62): at a crash of the test's child that closes a loop through the test's call, that call raises `deadlock` at its line, and the test fails with that crash of its actor, its words the crash's, as `tests/test-deadlock.kz` shows (§6, the owner, 2026-11-28, issue 673, comment 7237520177). The runner is the
root actor, which runs the tests in place of the program's statements, and each test's actor is its child
with the policy `stop` (U25), so that a crash of the test's actor fails that test and nothing restarts
(§11, the owner, 2026-11-20, comment 7051499099, Q13 (a) of comment 6998786049 at its lean). Narrowed on 2026-12-15 by TF2 of
issue 833, comment 7735492945 (§13, Y12; §11, assumed there: TF2's answer read for this rule): the runner of this rule, whose
child a test's actor is and whose wait meets `deadlock`, is the root actor of a test's process, which runs the one test, or the
one row, its `KURZ_TEST` names; the command `kurz test` starts those processes and ends one at its bound, the runner of Y12 to Y23
being that command. The program run without `KURZ_TEST` runs every test in one process, under one root actor (Y12; §13, assumed
there: the reading of the build). A `deadlock` that a call an actor's start keeps out closes (U22) names that
call's line in place of the test's, the line the top-level code's error names for that loop (U18) (§11,
the owner, 2026-11-21, #599, comment 7063693195, Y5's line 1), in any file, the test's or a file the
test's file `use`s or the standard library (§11, the owner, 2026-11-21, #599, comment 7067131310, the
file 1); where more than one call is kept out, the words name every one, the first place in source
order as `deadlock at <file>:<n>` and each further place on a line `kept out at <file>:<n>` under it,
as the top-level code's error does (U22) (§11, the owner, 2026-11-21, #599, comment 7067131310,
several 2; comment 7067139953, the form 1), in the order, with the counts and with the cap of U22,
each line indented by four spaces as every word under a `FAILED` line (Y3) (§11, the owner,
2026-11-21, #599, comment 7067639209, the order 1, the same place 1, the cap 1, the indent 1). Where no
call that an actor's start keeps out closes the loop and one walk from the test's call runs into a loop
that layer 3 does not see (U64), the words are the test's line and, under it, the loop's waits, each with its
chain's ID, in the form the top-level code's error writes them below its error line (U63), the test's line ending with
no colon, as it ends where no loop stands under it, each line
indented by four spaces as the calls kept out are (§11, the owner,
2026-11-23, #622, comment 7095825069, 1, "Yes, list the waits") *(assumed: the indent of the calls kept
out, comment 7067639209, for these lines, which the answer did not name)*; `tests/test-deadlock.kz` showed it for a loop that
a crash closes, which layer 3 raises at the test's call since 2026-11-28 (U61; §6, issue 673, comment 7237520177), and no case
is known of a loop that this walk meets. An error that
ends the process wherever it happens (U19), `allocation-failed` among them, and on Windows an overflow of
an actor's stack, at which the build ends the process as the system ends it (U19), ends the run inside a
test too: its error line stands on standard error, and neither that test's line, nor the tests after it,
nor the counts are written, and the exit code is 1 (§11, the owner, 2026-11-20, comment 7051499099:
reading l of comment 6997332522, a reading of the build said back there, stands). Retired on 2026-12-15 by the owner's
answer of issue 833, TF2 of comment 7735492945, "Process per test, parallel" (§13, Y12), of reading l: such an end
fails that test alone, with the run's seed, and the tests after it run (Y12). The crash of a test's
own actor writes no line on standard error, its words standing under the test's `FAILED` line (Y3), and
the crash of an actor the test spawned keeps its line (U24), which stands under the test's result line with the rest
of what its process wrote on standard error (Y3). At a test's end every actor it made is
dropped at once, parked ones too, as U13 drops what is queued at a program's end; the numbers of actors
(U2) go on counting, each test's own actor taking one as a spawned actor does, so that the actors of a
test are numbered after those of the tests before it, so that where each of two tests spawns one child,
the first test's child is `#2` and the second's `#4`, and a socket or a file its actors hold stays open
*(assumed: F3, F6 and F22 of comment 6993110710, readings of the build said back there)*. Retired on 2026-12-15 by
TF2 (§13, Y12), of F22: what a test's actors hold closes with its process; F3's count across tests stood on one
process for the tests of a file, and a test's process numbers its actors afresh, since each has its own runtime
(§13, assumed there: a point of round 3 of issue 833, comment 7738928179, taken at its default), so that where each of two tests
spawns one child, each child is `#2`. No log line names a
test's own actor, since its crash writes none, and the line of its wait in a loop under a `FAILED` line
names it by the name `test` that F2 of comment 6993110710 gives it in the log line of a crash, `test#1` in
`tests/test-deadlock.kz` *(assumed: F2, a reading of the build said back there)*. A test has no bound of time: a test that waits on a
wait the runtime does not own, a call on a file, whose wait runs on the pool of threads for blocking
calls, or a `raw` call of a C function that blocks (§11), holds the run *(assumed: D6 of comment
6992687784, said back there)*. Retired on 2026-12-15 by the owner's answer of issue 833, TF7 of comment
7735492945, "60 s default + own bound" (§13, Y16): a test runs within 60 s of real time or the bound it writes, and
the runner ends its process at that bound.

A test is checked as a function of its file with no parameter and a `void` result is: its body reads no
variable of the top-level code, `unknown-name` at the read, and a declaration in the test of a name the
top-level code declares is `redeclared` (F16), and no `args` (S13), and a failure case that can leave it
is `unlisted-case` (O3) *(assumed: D1 of comment 6992687784, said back there, and F17 and F18 of comment
6993110710, readings of the build said back there)*. Narrowed on 2026-12-15 by TF6 of issue 833, comment
7735492945, "Immutable per-run value" (§13, Y15): a test reads a value marked for the run.

Case: [tests/test-reads-top-level.kz](../corpus/tests/test-reads-top-level.kz)
```kurz
total = 3

test "reads the total" {
    check total == 3
}

print(total)
```

Case: [tests/test-deadlock.kz](../corpus/tests/test-deadlock.kz)
```kurz
// the block of the child's policy runs in the test's actor once its message ends, and that message waits on the child: a loop
// that the crash closes, at which the runtime follows the line from the test's wait, so that the test's call raises `deadlock`
// at its line and the test fails with that crash of its actor, the loop's waits in the crash's quoted words, each with its
// chain's ID, written `<chain>`
actor Worker {
    pub void Fail() {
        throw "down"
    }

    pub int Get() => 1
}

test "waits on its own block" {
    w = spawn Worker() on crash (c) {
        restart
    }

    send w.Fail()
    print(w.Get())
}

test "after" {
    print("after")
}
```

Case: [tests/test-restart-reentrant.kz](../corpus/tests/test-restart-reentrant.kz)
```kurz
// at its restart `A`'s constructor waits on `B.Ask`, whose call of `Peek` waits in `A`'s inbox for that constructor, so that the
// runner's wait for the test finds nothing left to run, and the words under its `FAILED` line name that call of `Peek`, not the test

actor B {
    mut A? a = null

    pub void Set(A x) {
        a = x
    }

    pub int Ask() {
        x = a
        if x != null {
            return vouch x.Peek()
        }

        return 0
    }
}

actor A(B Other) {
    int first = Other.Ask()
    List<int> items = [1, 2, 3]

    pub int Peek() => items.Count

    pub void Fail() {
        throw "a fails"
    }

    pub int Get() => first
}

test "restarts into a call it keeps out" {
    b = spawn B()
    a = spawn A(b)
    print(a.Get())
    b.Set(a)
    send a.Fail()
    print(a.Get())
}
```

Case: [tests/test-restart-reentrant-two.kz](../corpus/tests/test-restart-reentrant-two.kz)
```kurz
// at their restarts `A`'s and `C`'s constructors each wait on a call whose call back waits in the inbox for that constructor, so
// that the runner's wait for the test finds nothing left to run, and the words under its `FAILED` line name both calls, `A`'s first

actor B {
    mut A? a = null

    pub void Set(A x) {
        a = x
    }

    pub int Ask() {
        x = a
        if x != null {
            return vouch x.Peek()
        }

        return 0
    }
}

actor D {
    mut C? c = null

    pub void Set(C x) {
        c = x
    }

    pub int Ask() {
        x = c
        if x != null {
            return vouch x.Peek()
        }

        return 0
    }
}

actor A(B Other) {
    int first = Other.Ask()

    pub int Peek() => first

    pub void Fail() {
        throw "a fails"
    }

    pub int Get() => first
}

actor C(D Other) {
    int first = Other.Ask()

    pub int Peek() => first

    pub void Fail() {
        throw "c fails"
    }

    pub int Get() => first
}

test "restarts two actors into calls they keep out" {
    b = spawn B()
    a = spawn A(b)
    d = spawn D()
    c = spawn C(d)
    print(a.Get())
    print(c.Get())
    b.Set(a)
    d.Set(c)
    send a.Fail()
    send c.Fail()
    print(a.Get())
}
```

Case: [tests/test-restart-reentrant-places.kz](../corpus/tests/test-restart-reentrant-places.kz)
```kurz
// each test restarts `A`s whose constructors wait on `B.Ask`, whose call back waits in the inbox for that constructor, from places
// of `Ask` in the order the list gives, so that the runner's wait for the test finds nothing left to run; the words under its
// `FAILED` line name the places in the file's order, each place that keeps out two calls with their count, at most ten lines
// `kept out at` and then one line for the places past those

actor B {
    mut A? a = null

    pub void Set(A x) {
        a = x
    }

    pub int Ask(int k) {
        x = a
        if x == null {
            return 0
        }

        return match k {
            0 => vouch x.Peek()
            1 => vouch x.Peek()
            2 => vouch x.Peek()
            3 => vouch x.Peek()
            4 => vouch x.Peek()
            5 => vouch x.Peek()
            6 => vouch x.Peek()
            7 => vouch x.Peek()
            8 => vouch x.Peek()
            9 => vouch x.Peek()
            10 => vouch x.Peek()
            11 => vouch x.Peek()
            else => vouch x.Peek()
        }
    }
}

actor A(B Other, int K) {
    int first = Other.Ask(K)

    pub int Peek() => first

    pub void Fail() {
        throw "a fails"
    }

    pub int Get() => first
}

int KeepOut(List<int> places) {
    mut sum = 0
    mut all = List<A>()
    for k in places {
        b = spawn B()
        a = spawn A(b, k)
        sum = sum + a.Get()
        b.Set(a)
        all.Add(a)
    }

    print(sum)
    for target in all {
        send target.Fail()
    }

    return all[0].Get()
}

test "keeps out calls of thirteen places" {
    print(KeepOut([12, 11, 10, 9, 8, 7, 6, 5, 4, 3, 2, 1, 0, 12]))
}

test "keeps out calls of three places, two of them twice" {
    print(KeepOut([12, 1, 0, 1, 0]))
}

test "keeps out two calls of one place" {
    print(KeepOut([0, 0]))
}
```

Case: [tests/test-child-escalates.kz](../corpus/tests/test-child-escalates.kz)
```kurz
actor Worker {
    pub void Fail() {
        throw "down"
    }

    pub int Get() => 1
}

test "child escalates" {
    w = spawn Worker() on crash escalate
    send w.Fail()
    print(w.Get())
}
```

Case: [tests/two-tests-fail.kz](../corpus/tests/two-tests-fail.kz)
```kurz
// both tests fail, the run going on after the first, and `throws` names the words under the first `FAILED` line (E3)
test "throws" {
    throw "down"
}

test "throws again" {
    print("ran")
    throw "again"
}
```

### Y6 (decided, §11) `check`

`check condition` is a statement that stands in any code, the top-level code, a function, a method, a
lambda and a test, in every build *(assumed: F8 of issue 586, comment 6993110710, a reading of the build
said back there)*, `check(x)` among its forms (Y1). Its condition is a `bool`, read as a condition is
(C3): a value of another type is `type-mismatch` at its line, a nullable one `nullable-unchecked` (N2),
and a call with a `void` success `syntax` (O10). A `check` narrows nothing: after `check x != null` the
variable `x` is still nullable in the statements after it, `nullable-unchecked` at a use that needs its
value (N2), as Rust's `assert!` leaves an `Option` an `Option` (§11, the owner, 2026-11-20, issue 586,
comment 7051499099, Q9 (a) of comment 6994632453 at its lean).

A false condition crashes the actor that runs it with the run-time error `check-failed`, at the file and
the line of the `check`. Its text is the condition as the source writes it, each run of spaces, line
breaks and comments between two of its tokens one space, and for one of the six comparisons, `==`, `!=`,
`<`, `<=`, `>` and `>=`, alone or in parentheses, whose two sides show their values as a hole of an
interpolation shows them (L6), each side's value after it in parentheses, `names.Count == 2 (3 == 2)`,
each side evaluated once; a side of a type whose text no `print` shows, a `Text()` without `pub` (A9), a
raw pointer or a vector among them, leaves the condition its text alone (§11, the owner, 2026-11-20,
issue 586, comment 7051499099, Q1 of comment 6992687784 at its lean, and F10 of comment 6993110710 as
comment 6994632453 said it back, which stands) *(assumed: F1 of comment 6993110710, a reading of the build
said back there)*. At the top level, where the crash ends the process
(U19), its error line ends with a colon and the text starts on the line after it, before the trace, as a
thrown value's text does (O6). Under `kurz test` the words of such a crash that the test's own actor
takes, by a `check` of its own code or of a child that escalates into it (U25), stand under its test's
`FAILED` line (Y3), and a `check` that crashes another actor writes its log line (U24).

Case: [tests/check-not-bool.kz](../corpus/tests/check-not-bool.kz)
```kurz
check 1
```

Case: [tests/check-top-level.kz](../corpus/tests/check-top-level.kz)
```kurz
names = ["a", "b", "c"]
print("before")
check names.Count == 2
print("after")
```

Case: [tests/check-in-function.kz](../corpus/tests/check-in-function.kz)
```kurz
void Positive(int n) {
    check n > 0
}

Positive(1)
print("ok")
Positive(-1)
```

Case: [tests/check-fails-in-test.kz](../corpus/tests/check-fails-in-test.kz)

### Y7 (decided, §11) `build`, `run` and `exec` check every test

Every command checks every `test "name"` block (Y1), the cluster test of Y8 apart, so that an error in
one refuses `kurz build`, `kurz run` and `kurz exec` of its program as an error elsewhere does, and none
of them runs a test (§11, the owner, 2026-11-20, issue 586, comment 7051499099, Q5 of comment 6992687784
at its lean).

Case: [tests/test-error-refuses-build.kz](../corpus/tests/test-error-refuses-build.kz)
```kurz
// a test is checked by every command, so that its error refuses the build of the program, which runs no test
test "counts" {
    n = 1
    n = 2
    print(n)
}

print(1)
```

### Y8 (assumed, §11, §13) The cluster test

`test cluster N seed S { ... }`, the cluster test of §13, with its `split`, `heal` and `check`, is `not
supported` at the line of its `test`, its words and its block read to the block's end and not checked, as
`per cluster` is, since it needs the directory and the network of §7 *(assumed: D7 of issue 586, comment
6992687784, said back there)*.

No case: the build answers `not supported` to the form, and a case stands on what a build does.

### Y9 (decided, §11) `mock X with Y`

`mock X with Y` accepts a `Y` that has each member of `X` that the code the test reaches calls, with the
same types, checked at each such call in the build of that test's swaps: a member `Y` lacks or types
otherwise is the compile error `mock-mismatch` at the `mock` line, naming the call, and a `mock` whose `X`
nothing the test runs reaches is `mock-unreached` (§11, the owner, 2026-11-20, issue 586, comment
7051499099, Q7 of comment 6992687784 at its lean). `mock` takes a class or an actor type, a `per node` one
among them, as `X` and as `Y`, and a function takes no swap (§11, assumed there: D9 of comment 6992687784,
said back there). The build reads `mock X with Y`, two types after `mock` and `with`, and answers it `not
supported` at its line, its types not resolved (§11, assumed there: F20 of issue 586, comment 6993110710).

No case: the build answers `not supported` to the form, and a case stands on what a build does.

### Y10 (decided, §11) `advance d`

`advance d` stands among a `test` block's own statements alone, the compile error `advance-outside`
elsewhere, and a negative duration crashes the test at the statement with the run-time error
`advance-negative` (§11, the owner, 2026-11-20, issue 586, comment 7051499099, Q8 of comment 6992687784 at
its lean). A test's own statements are its body and the blocks nested in it, a block of `within` among
them, and not a lambda, a block of `on crash` or the block of an `attempt` inside it (§11, assumed there).
`advance` takes a duration, which the build checks as any expression is, and as the bound of `within` is
(U40), a value of another type than `duration` `type-mismatch` at its line (§11, the owner, 2026-11-20,
comment 7051499099: the readings of comment 6994632453 stand), wherever the statement stands, so that an
`advance` outside a test's own statements whose duration is no `duration` gets both errors at its line (E1;
§11, assumed there).

In every build `kurz test` makes, `--release` among them, `instant.Now`, `timestamp.Now`, the time of a
log line and every deadline the runtime owns, but for the wait of a child process, which waits in the
kernel, read the runtime's clock: the system's, which keeps running,
and an offset, which each `advance` adds to and which is 0 at each test's start; `build`, `run` and
`exec` read the system's clock directly (§11, assumed there). The timers and the pauses the moved clock
passed fire at the scheduler's turn after the `advance`, in the order of their deadlines, and the test's
actor waits at the statement for that turn, so that the actors they woke run before it goes on, each to
the wait that parks it again, and timers of one deadline fire in the order they were set; an `advance`
that would move the wall clock or the monotonic clock past the greatest `long` less a year of 365 days,
31536000000000000 nanoseconds, landing on that point allowed, is `overflow` at the statement, the offset
left as it was and nothing parked, while a negative `advance` is `advance-negative` on its own, so that
no lower end is kept (§11, assumed there). `advance` builds where the clock's reads are built, on Linux
and on Windows, as `instant.Now` does (§11, assumed there; §12, the owner, 2026-12-12, issue 775).

Case: [tests/advance-sleep.kz](../corpus/tests/advance-sleep.kz)
```kurz
// the reminder's sleep of sixty days ends at the `advance` that passes its deadline, and the reminder runs before the test goes on;
// the first call waits behind the reminder's start, since one thread runs the actors that are ready first in, first out (U35), so
// that its sleep stands among the timers before the first `advance`
actor Counter {
    mut int count = 0

    pub void Add() {
        count = count + 1
    }

    pub int Count() => count
}

actor Reminder(Counter Target) {
    pub void Wait(duration d) {
        Environment.Sleep(d)
        send Target.Add()
    }
}

test "sixty days pass at once" {
    c = spawn Counter()
    r = spawn Reminder(c)
    send r.Wait(60days)
    check c.Count() == 0
    advance 59days
    check c.Count() == 0
    advance 24h
    check c.Count() == 1
}
```

Case: [tests/advance-call-timeout.kz](../corpus/tests/advance-call-timeout.kz)
```kurz
// the bound of the watcher's call passes at the `advance`, while its callee still sleeps, and the watcher's `call-timeout`
// escalates into the test; the call of `Nap(0s)` waits behind the watcher's start, since one thread runs the actors that are ready
// first in, first out (U35), so that the watcher's call stands among the timers before the `advance`
actor Napper {
    pub int Nap(duration d) {
        Environment.Sleep(d)
        return 1
    }
}

actor Watcher(Napper Target) {
    pub void Watch() {
        print(Target.Nap(2h) within 1h)
    }
}

test "a bound of an hour passes at once" {
    n = spawn Napper()
    w = spawn Watcher(n) on crash escalate
    send w.Watch()
    check n.Nap(0s) == 1
    advance 1h
    print("after")
}
```

Case: [tests/advance-clock.kz](../corpus/tests/advance-clock.kz)
```kurz
// `instant.Now` and `timestamp.Now` read the clock that `advance` moved, in a block nested in the test too, and the real clock keeps
// running beneath it
test "an hour passes on the clock" {
    instant start = instant.Now
    timestamp wall = timestamp.Now
    mut int i = 0
    while i < 3 {
        advance 20min
        i = i + 1
    }

    check start.Elapsed >= 1h
    check start.Elapsed < 2h
    check timestamp.Now - wall >= 1h
}
```

Case: [tests/advance-negative.kz](../corpus/tests/advance-negative.kz)
```kurz
// a negative duration crashes the test at the statement, and the clock does not move back
test "the clock goes back" {
    advance -1s
}
```

Case: [tests/advance-overflow.kz](../corpus/tests/advance-overflow.kz)
```kurz
// the clock's offset goes back to 0 for each test, so that the second test's `advance` fits as the first's did, while two in one
// test move the wall clock past the range of a `timestamp`, at the second
test "a long wait" {
    advance 50000days
}

test "a long wait again" {
    advance 50000days
}

test "two long waits" {
    advance 50000days
    advance 50000days
}
```

Case: [tests/advance-outside.kz](../corpus/tests/advance-outside.kz)
```kurz
// a helper moves no clock, since a program's own run never moves its clock: it returns, and its test advances
void Later() {
    advance 1h
}

test "waits an hour" {
    Later()
}
```

Case: [tests/advance-in-lambda.kz](../corpus/tests/advance-in-lambda.kz)
```kurz
// a lambda's body is no statement of its test's own, though the lambda stands inside the test
test "a lambda waits an hour" {
    later = () => {
        advance 1h
    }

    later()
}
```

Case: [tests/advance-within.kz](../corpus/tests/advance-within.kz)
```kurz
// a block of `within` is a block nested in the test, so that `advance` stands among the test's own statements there, and the clock
// an actor reads after it is an hour on; the block's bound of two hours is longer than the `advance`, which passes no deadline of it
actor Clock {
    pub instant Now() => instant.Now
}

test "an advance inside within" {
    c = spawn Clock()
    before = c.Now()
    within 2h {
        advance 1h
    }

    check c.Now() - before >= 1h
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

### Y11 (decided, §2, §13) The seed of a run

A run of `kurz test` takes a seed, a `ulong`: the keys a map's hash switches to (M9) and the chain IDs
(U17) are drawn from a generator the seed starts, and the actors ready at a turn of the one thread that
runs a test's actors (U35) run in an order that a second generator the seed starts draws, so that a run
that failed replays its draws and its order from its seed (§2, the owner, 2026-11-26, issue 657, comment
7189038775, Q1 b); the variation of a restart's pause (U23) is drawn from the first generator too (§2,
assumed there). A run where no seed is given takes a new one, 8 bytes of the system's randomness, which
the command draws before the build with .NET's generator of random bytes, and never ends the built
program with `random-failed` (§2, assumed there); a refusal of that generator ends the command with
`error: seed (the system gave no random number)` on standard error and the exit code 1, as the
command's other ends have their line (§2, the owner, 2026-11-28, issue 39, comment 7236862019, Q4 of
comment 7228411861), and the line of each failed test names it after `FAILED`, in parentheses, so that
`kurz test --seed 1234 users.kz` runs with it (§2, the owner, 2026-11-26, comment 7189038775, Q2 a and
Q3 a; the parentheses assumed there):

```text
test "adds" ... ok
test "counts" ... FAILED (seed 1234)
    check-failed "names.Count == 2 (3 == 2)" at users.kz:7
2 tests: 1 passed, 1 failed, 0 not run
```

The seed is written in decimal digits alone, from 0 to 18446744073709551615, the greatest `ulong`; any
other value, an empty one or a greater one among them, ends the command with `error: seed (<the
value>)` on standard error and the exit code 1, and a run whose tests all passed names no seed (§2, the
owner, 2026-11-27, issue 657, comment 7215317771, Q1, Q2 and Q3 of comment 7205593463), a value with
leading zeros naming its number, `007` the seed 7 (§2, assumed there). `--seed` stands before the file,
once, as the other options do (Y2), and the word after it is its value, whatever it is, so that `kurz
test --seed --release a.kz` ends with `error: seed (--release)` and `kurz test --seed a.kz` with `error:
seed (a.kz)`; a value it refuses ends the command before its build, and so before the start of the built
program that reads `KURZ_THREADS` (U35); and a second `--seed`, a `--seed` that is the last word of the
command line, and an option after the file are errors of its usage, as a `--seed` given to `kurz run`,
`kurz build` or `kurz exec`, which take none, is an error of theirs (§2, assumed there); the command reads its
words from left to right and ends at the first that breaks a rule, with that rule's error, so that `kurz test
--seed x a.kz --release` ends with `error: seed (x)` and `kurz test --seed 1 --seed x a.kz` with the usage
(§2, assumed there). The draws and the order come from two generators apart, so that a draw a test
adds moves no order (§2, the owner, 2026-11-27, comment 7215317771, Q8). Each test's process (Y12) starts
both from the run's seed and the test's name, so that `kurz test --seed S --filter name` replays one test alone
(§13, assumed there: a point of round 3 of issue 833, comment 7738928179, taken at its default): a test's seed is the
run's seed made exclusive-or with the 64-bit FNV-1a hash of the UTF-8 bytes of the test's name, its value (Y1), so
that a test draws the same under a seed whatever tests stand beside it and a failed test's line names the run's seed,
as proptest starts a test's generator from the 64 bits of one seed, which takes in no name (§13, assumed there: taken
at its default by the owner's instruction of issue 39, comment 7543506745); a program run with no test named (Y12) starts
them once from the run's seed. Both are xoshiro256++, started
by SplitMix64 from the seed, the draws by its first four words and the order by the four after them;
the actors ready at a turn are those queued when the scheduler takes
the first of them, the actors they wake queued behind them, and each take is one of those left, at the
index the word drawn for it gives, read as unsigned, modulo their count, counted from 0 at the head of
the queue, those left keeping their order in the queue, a word drawn
at every take, the last one of a turn among them, and a turn ending before the test's actor that an `advance`
parked where an actor stands before it, so that the actors the moved clock woke run before the test goes
on (Y10) (§2, assumed there). A build of `kurz test` asks the system for no
randomness, so that it never ends with `random-failed` (M9), and its keys and chain IDs follow from the
seed its failed lines show (§2, assumed there). A seed replays the draws and the order alone, on the
build that printed it, with no promise across versions of the compiler (§2, the owner, 2026-11-27,
comment 7215317771, Q8): a test that reads the system's clock without `advance`, or waits on a file, a
socket or a child process, can run otherwise under the same seed (§2, assumed there). A run names its
seed on the line of a failed test alone, so that a run that an error ends before such a line, the
checker's refusal or an error outside every test among them, names none (§2, the cost the same answer
names for Q1 to Q3). A case marked
`// threads: 1` runs its ready actors first in, first out under any seed (U35; §2, the owner,
2026-11-27, comment 7215317771, Q4): the mark is the corpus runner's, as `// expect:` is, and the
compiler reads no `// threads: 1`, so the runner builds such a case with that order, on Linux and on
Windows alike, and the same file run with `kurz test` by
hand takes the order its seed draws (chapter 0; §2, the owner, 2026-11-28, issue 39, comment
7236862019, Q1 of comment 7228411861). A build for Linux or for Windows whose count of threads is 1, `KURZ_THREADS`
set to 1 or, where it is not set, a process that may use one core (U35), on Windows one whose affinity
holds one processor or whose job's CPU limit rounds up to one core (§6, the owner, 2026-12-12, issue 39, comment 7657533495, "Allowed cores + CPU limit
(Recommended)"), takes its ready actors first
in, first out under any seed too (§2, the owner, 2026-11-28, issue 39, comment 7236862019, Q5 of
comment 7228411861; for Windows, §2 and §6, the owner, 2026-12-12, issue 775, comment 7649853468, Q6b), so
that on either system a seed replays the order of a run only with a count of 1, or of more, as it was in
the run that printed the seed, a seed printed on one core replaying only on one core (U35). A case of the corpus that runs its tests runs with the seed 0
(chapter 0; §2, assumed there).

Case: [tests/seed-orders-ready-actors.kz](../corpus/tests/seed-orders-ready-actors.kz)
```kurz
// the four speakers are ready at one turn, and run in the order that the test's seed draws for them by Y11's take, the seed 0, which the
// runner gives, made exclusive-or with the hash of the test's name (Y12), each take a word of the order modulo the count of those left,
// which keep their order in the queue, and not in the order of their sends, first in, first out; what they print stands under the
// test's line (Y3)
actor Speaker(string Name) {
    pub void Say() {
        print(Name)
    }

    pub int Said() => 1
}

test "speaks" {
    a = spawn Speaker("a")
    b = spawn Speaker("b")
    c = spawn Speaker("c")
    d = spawn Speaker("d")
    send a.Say()
    send b.Say()
    send c.Say()
    send d.Say()
    check a.Said() + b.Said() + c.Said() + d.Said() == 4
}
```

### Y12 (decided, §13) A process for each test

`kurz test` starts the built program once for each test without rows that runs, and once for each row and for
the generated inputs of a test with rows that runs (Y17; §13, assumed there for the inputs: Y17's reading, the
inputs run as one test more after the rows), and never for a skipped test or one that `--filter`, `--only` or
`--exclude` leaves out (Y18; §13, assumed there: Y18's reading, a test that is not run starts no process), at most N at a time, `--jobs N`, N by default the
number of logical CPUs the system reports, as cargo-nextest's `test-threads` and `go test -p` default to it
(§13, the owner, 2026-12-15, issue 833, TF18 of comment 7738928179, "Logical CPUs (Recommended)"), each test's
standard output and standard error captured and written under its result line, on standard output, its standard
output first and its standard error after it (Y3), the lines in the order of
the file (Y2); a crash that ends a test's process, a stack overflow among them, fails that test alone, with the run's
seed (Y11), and what the test's actors held closes with its process; each process runs a test's actors on one
thread (U35), so that a seed still replays the order of a failed test (§13, the owner, 2026-12-15, issue 833,
TF2 of comment 7735492945, "Process per test, parallel"). A test's process numbers its actors afresh, since each
process has its own runtime, and starts its generators from the run's seed and the test's name, as Y11 states
(Y11; §13, assumed there: points of round 3 of issue 833, comment 7738928179, taken at their
defaults). The words under the result line of a test whose process the system ended with no error line of its
own, by a signal or a status, are those of `callee-crashed` with the process's exit code, as the paragraph of the
variable `KURZ_TEST` states (§13, assumed there: the reading of the build of pull request 845). The values of `--jobs N`, of `--seeds N` and `--explore N` (Y22)
and of `--limit <bytes>` (Y14) are written in decimal digits alone, as `--seed`'s is (Y11), `--jobs` and
`--seeds` from 1 and `--explore` from 0 to the greatest `int`, and `--limit` from 1 to the greatest `ulong`; any
other value ends the command before its build with `error: jobs (<the value>)`, `error: seeds (<the value>)`,
`error: explore (<the value>)` or `error: limit (<the value>)` on standard error and the exit code 1, and a
`--limit` with no `--allocator counted` is an error of the command's usage (§13, assumed there: the shape Y11
gives `--seed`, §2, the owner, 2026-11-27, issue 657, comment 7215317771).

The runner names the test a process runs by the variable `KURZ_TEST` of its environment, the index of the test's
block among the blocks of tests of the file, in their order, where Rust's libtest and cargo-nextest name a test by its name on the command line, so that
a test's process reads no argument, as a test reads no `args` (Y5; §13, assumed there: the variable, the reading of
the build). The value has two forms, both in decimal digits, leading zeros taken: the test's index alone, from 0 to
one less than the count of those blocks, and, for the process of a row of a test with rows (Y17), the test's index, a
full stop and the row's index, `3.2`, so that a row added moves no other test's index (§13, the owner, 2026-12-17,
issue 39, comment 7798504137, Q4, "Test + row index, 3.2 (Recommended)"); the row's index runs from 0 to one less
than the count of the test's rows, as the test's index counts, and any other value, an empty one among them, and the
test's index alone for a test with rows, ends the process before any test with `error: test-variable (<the value>)`
on standard error and the exit code 1 (§13, the owner, 2026-12-17, issue 39, comment 7801707775, "From 0, else an
error (Recommended)"), a value that is no UTF-8 with `error: test-variable (not unicode)` (§13, assumed there: the
reading of the build). This build reads the first form alone and gives `test-variable` to the second, since it
refuses a test with parameters (Y17), a limit of this build. What names the process of the generated inputs of a
test with rows stands open (§14), with the options (a) an index after the test's rows, the inputs run as one row
more, and (b) a mark of their own after the test's index. The program run without the variable runs
every test in one process, one after another, a skipped one among them, since the runner alone reads a skip and
starts no process for it (Y18), numbering its actors on across the tests, and, where the tests ran to their end,
writes the counts, with no count of tests not run, unlike Y3's summary, an error that ends the process ending the run
with no counts (§13, assumed there: the run without the variable, the reading of the build). `--jobs` stands before the
file, once, a second one being an error of the command's usage, as Y11 makes a second `--seed`, and its value is
the word after it, a whole number from 1 to 2147483647 in decimal digits alone; any other value ends the command
before its build with `error: jobs (<the value>)` on standard error and the exit code 1, as Y11 reads `--seed`
(§13, assumed there: the reading of the build). The result line of a test's process is the last of its output,
wherever that line starts, after output with no line feed at its end among it: an `ok` line at the end, or a `FAILED` line followed by its words alone, each indented by
four spaces, so that what the test wrote in the shape of a result line before it stays the test's own output (§13,
assumed there: the reading of the build). The runner takes a pass from an `ok` line and the exit code 0, and a
failure from a `FAILED` line and the exit code 1; any other pair, an `ok` line and then another code among them,
and a process that ends with no line of its result, at an error that ends the process (U19), `allocation-failed`
among them, or at a stack overflow on Windows, fails with `callee-crashed` at the line of its `test`, the runner's
call of the test having found its process ended, and the words `the test's process ended with exit code <code>`,
`callee-crashed "the test's process ended with exit code 1" at users.kz:5`, what the process wrote standing under
them (Y3); the code is written in signed decimal as .NET reports it, on Linux 128 and the signal's number where a
signal ended the process, on Windows an NTSTATUS, a stack overflow's among them, as a negative number, and -1 where
the process did not start, which no system reported (§13, assumed there: the error and its words, the reading of
the build).

Case: [tests/test-process-ends.kz](../corpus/tests/test-process-ends.kz)
```kurz
// an error that ends the process wherever it is raised, `allocation-failed` (O11), ends the process of the test it is raised in, which
// fails that test alone with `callee-crashed` at its line, what the process wrote under it, and the test after it runs in a process of
// its own
test "grows past the limit" {
    mut s = "a"
    mut i = 0
    while i < 16 {
        s = "{s}{s}"
        i = i + 1
    }

    t = s.Replace("a", s)
    print(t.Bytes.Count)
}

test "after" {
    print("after")
}
```

No case: of a row's `KURZ_TEST`, since this build refuses a test with parameters with `braces-required` (Y17), so that
no run meets a row.

### Y13 (decided, §13) Case files under `kurz test`

`kurz test` also takes a folder of `.kz` case files whose header is the one chapter 0 gives the corpus, so that
the cases of this corpus and a user's cases of an exact output or of a compile error have one grammar and one
runner, as Rust's ui tests and trybuild do (§13, the owner, 2026-12-15, issue 833, TF3 of comment 7735492945,
"Case files run by kurz test"). `kurz test FILE` reads the case header of a file that has one, and runs the
`test` blocks of a file that has none (§13, assumed there: a point of round 3 of issue 833, comment 7738928179,
taken at its default). A case whose header carries `// command: test` runs its program's `test` blocks as Y2 and Y3 say of a
file with no header, and the lines that run writes are the output its header holds (chapter 0; §13, assumed there: chapter
0's meaning of that line under the command that reads it). What a folder does with a file that has no header and with a
folder inside it, the order of its cases, and the result line of a case and the words of its failure stand open (§14).

No case: a case is a single file (chapter 0), and this build reads the path it is given as a source file, so
that a folder ends the command with `error: the source cannot be read`.

### Y14 (decided, §13) `--allocator fenced` and `--allocator counted`

Every command that builds takes `--allocator fenced` or `--allocator counted`, a variant of the runtime that the
toolchain ships, as rustc's `-Zsanitizer=address` picks AddressSanitizer: a fenced build puts each block on
pages of its own that end at an inaccessible page and makes a freed block inaccessible, so that a read past a
block or of a freed block ends the process with the system's signal, and a counted build gives a test the bytes
allocated and not freed, and a limit at which an allocation ends the process with `allocation-failed` (O11),
under `kurz test` the test's process, which fails that test alone, with the run's seed, the error's line standing under
its result line as the test's captured standard error (Y12, Y5) (§13, the owner, 2026-12-15, issue 833, TF4 of
comment 7735492945, "Flag on every build"). That decided read narrows to what the fence sees: a block the
allocator of section 3 gives on its own, outside a heap, takes pages of its own, and a block of an actor's or a
message's heap stands in that heap's pages; a fenced block of its own ends where its size rounded up to 16 bytes
ends, so that its address stays a multiple of 16, and the pages of a freed one are never used again, their memory
given back to the system and their addresses left inaccessible, as the fence of the compiler's suite in C# does;
so a read past a block's size within that rounding, a read before a block's start on its first page, a read past
or before a live block of a heap within that heap's pages, and a read of a freed block in a heap's page, which the allocator's pool keeps mapped, are not seen, and the cost is a page
and an inaccessible page for each block, two mappings while it lives, which bound the live blocks of a fenced
test by the system's count of mappings, past which an allocation ends with `allocation-failed` (O11), and the
addresses of every block kept to the process's end (§13, assumed there: the placement and the reuse, which the
answer does not state, and the narrowing, the reading of the round of pull request 848, issue 39). A counted build takes its limit as
`--limit <bytes>` (the value: Y12) beside `--allocator counted`, and a test reads the bytes still held with a function of `std/`
(§13, assumed there: a point of round 3 of issue 833, comment 7738928179, taken at its default), whose name
stands open (§14).

No case: a case's header names no option of its command (chapter 0), and the usage of this build's commands
holds no `--allocator` and no `--limit`.

### Y15 (decided, §13) A value for the run

A value at the top level of a file that is marked for the run, `per run Config config = Load()` (Y27), is
computed once, before the first test, and every test reads it, where Y5 has a test read no other variable of the
top-level code; its type is an immutable `data` type, so that tests share a value and never a state, as xUnit's
class fixtures and ExUnit's `setup_all` share one (§13, the owner, 2026-12-15, issue 833, TF6 of comment
7735492945, "Immutable per-run value"). The runner's process computes it and hands it to each test's process
(Y12) as bytes, in a layout the build defines, each test reading its own copy, as nextest's setup scripts hand
their output to every test's process, and a type that holds something with an identity, an actor or an open
file, which cannot cross, is refused at compile time (§13, the owner, 2026-12-15, issue 833, TF17 of comment
7738928179, "Runner hands bytes (Recommended)"). A value for the run of a `data` type that is not immutable is the
compile error `per-run-mutable` (§13, assumed there: a point of round 3 of issue 833, comment 7738928179, taken
at its default). Whether a type that is immutable but holds an identity is `per-run-mutable` too, or an error of
its own, stands open (§14). A value for the run of a type that is no `data` type, `int` and `string` among them,
is refused at compile time, with an id that stands open (§14), and a type that is both no `data` type and not
immutable, a class among them, gets that refusal alone, `per-run-mutable` being the error of a `data` type that is
not immutable (§13, assumed there: TF6's "an immutable `data` type", the default of question B3 of the reading of
the round of pull request 837, issue 39, and for a type that is both, the reading of the round of pull request
848). The runner computes the values in a
start of the built program of its own, before the first test's, which runs the code of every value for the run,
writes their bytes and runs no test, as nextest runs its setup scripts, commands of their own, before the tests
("Nextest supports running setup scripts before tests are run", its documentation); the cost is one more start
of the program for each run (§13, the owner, 2026-12-16, issue 39, comment 7762454331, question B2 of the reading
of the round of pull request 837, "(a) Own start, once (Recommended)"). That start is the runner's process of
TF17's answer, which computes the values and hands their bytes to `kurz test`, which hands them to each test's
process (§13, assumed there: the process TF17's answer names and does not describe). Where the code of a value for
the run ends by a crash or an error, no test runs: the run writes that error's line on standard error and ends
with the exit code 1, as nextest ends the whole run when a setup script exits with a code other than 0; the
values of a program's files are computed in the order of its files (Y2) and, in a file, in the order of their
declarations, each reading those before it (§13, assumed there: the default of question B1 of the reading of the
round of pull request 837, issue 39); what a value that reads one declared after it, in its file or in a file
after its own, gets stands open (§14).

No case: this build ends the statement after `per`, `syntax` at its line (E4), and the error table has no row of
`per-run-mutable`, which a row would hold to a case that expects it.

### Y16 (decided, §13) A test's bound of time

A test runs within 60 s of real time, and one past it fails with the run's seed (Y11) and the words
`timed out after 1min`; a test sets a bound of its own, of real time too, in the form of `within` (U40), which
an `advance` (Y10) does not pass, since the runner that ends the process at it reads no clock of the test's
runtime (§13, assumed there: TF7's own bound read in the place of its default of real time),
`test "x" within 10min { ... }`, before or after its tags and its skip, in any order (Y27); at the bound the runner ends the test's
process (Y12), so that a wait the runtime does not own, a call on a file or a `raw` call of a C function that
blocks, is cut too (§13, the owner, 2026-12-15, issue 833, TF7 of comment 7735492945, "60 s default + own
bound"). A test past its bound fails with `call-timeout`, the error a call past the deadline of a `within` block
raises (U38), at the line of its `test` (§13, assumed there: a point of round 3 of issue 833, comment
7738928179, taken at its default, whose words, "the error of U40's bound", are read as that error). The words
under the result line of a test past its bound (Y3) are that error's log line,
`call-timeout "timed out after 1min" at users.kz:5`, as a crash's words stand there, the bound written as a
program writes a duration (A12), so that `within 120s` gives `timed out after 2min` (§13, assumed there: one line
that holds the error's id and the answer's words, and the form of the bound, the reading of the build). A test's own bound is read from the build, which `kurz test`
reads before it starts the test's process (Y12), as a number literal alone, as the paragraph of the bound a test
writes states (§13, assumed there: question 2 of the reading of the round of pull request 837, at its default, a
constant as T25 reads one, narrowed to the literal alone the build reads). A seed replays
the order of a test's actors and its draws and not the time of the system, so that a test past its bound of real
time can pass when its seed runs it again, and a test near its bound can pass or fail with the load the other
processes of `--jobs` put on the system: a cost of a bound of real time (§13, assumed there: TF7's answer read
with TF2's and TF18's, which none of them states).

The bound a test writes is a number literal of a duration, its sign included, as a declaration's clause takes its
bound (U41), so that the runner reads it from the build: another expression there is `syntax` alone, with no error of
its type, a `duration?` variable's `nullable-unchecked` among them, a number of another
type `type-mismatch`, and a duration of 0 ns or less `bound-not-positive`, each at the line of the bound
(§13, assumed there: a literal alone, the reading of the build). At the bound the runner ends the test's process with every
process it started, on Linux its process group and on Windows its job object, ended whole, as cargo-nextest ends a
test's, so that a process whose parent ended before the bound is ended too where the group or the job holds it, which a
process outside them by their two limits is not, and what the process wrote before its end stands under the test's result line (Y3),
except where a process outside the job holds the output on Windows, where that output is lost, as the two limits
state (§13,
assumed there: the reading of the build, and the mechanism, the standing answer of issue 39, comment 7543506745). The
group and the job have two limits: a process that left the group, by `setsid` or `setpgid` on Linux, and one the
program started before the program joined its job on Windows, are not reached at the bound and outlive the test as
orphans, but on Linux one that holds the test's output, which the runner finds among the holders of the output's
pipes and ends; the cost of a group or a job that a process can be outside of is that such a process outlives the
test, and that on Windows one that holds the test's output holds the runner's read of it to the bound, the output
lost: where the test's process ended within its bound, the test fails with `callee-crashed` at its line, its words
naming the exit code -1, with no line of its output under it but the runner's line that names the program, says
that it ended and that an orphan holds its output, and that no process that holds it was found, since the runner
looks for such a process on Linux alone, and where it did not end within its bound, the test fails as a test past
its bound does (Y16) (§13, assumed there: the reading of the build, read from its code and not run on Windows).

Case: [tests/test-past-bound.kz](../corpus/tests/test-past-bound.kz)
```kurz
// a test past its own bound, written after its name, fails with `call-timeout` at its line and the words of its bound, the runner
// having ended its process, and the test after it runs
test "spins" within 2s {
    mut n = 0
    while true {
        n = n % 7 + 1
    }
}

test "adds" {
    check 1 + 1 == 2
}
```

Case: [tests/test-bound-not-positive.kz](../corpus/tests/test-bound-not-positive.kz)
```kurz
// a test's own bound of time is a duration of more than 0 ns, as the bound of `within` is (U40)
test "never" within 0s {
    check true
}
```

### Y17 (decided, §13) Rows of a test with parameters

A test with parameters (chapter 0) takes rows written by hand after its parameters,
`test "adds" (int a, int b) rows (1, 2), (0, 0) { ... }`, each row a result line of its own, run before the
generated inputs, and a generated input that fails is printed as a row to paste into the source (§13, the owner,
2026-12-15, issue 833, TF8 of comment 7735492945, "Rows in the source"). A row's result line is the test's name
and the row's values, `test "adds" (1, 2) ... ok`, and `rows` is a word only where its form stands (Y27; §13,
assumed there: a point of round 3 of issue 833, comment 7738928179, taken at its default), and right after `tags`,
where it ends the list as the other words of a test do (Y27; §13, the owner, 2026-12-17, issue 833, comment
7798503359), and after a comma, where it ends the list too, the comma left with no name after it, `syntax` (Y27;
§13, assumed there: that answer's reason). Each row counts as a
test in the summary (Y3) and runs in a process of its own (Y12) within the test's bound (Y16), each row with the
whole bound, and the generated inputs run after the rows as one test more, so that a row that ends its process
fails that row alone and leaves the rows after it checked, at the cost of a start of the program for each row
(§13, the owner, 2026-12-16, issue 39, comment 7762454331, question 1 of the reading of the round of pull request
837, "(a) Each row own process (Recommended)", as xUnit's rows and rstest's cases are tests of their own, the cost
TF8's answer names against a `for` over rows). The result line of the generated inputs stands open (§14).

No case: the parameters of a test stand outside this reference (chapter 0), and this build refuses them with
`braces-required` at the line of the `test` (C1), so that no run meets a row or the `KURZ_TEST` of its process (Y12).

### Y18 (decided, §13) `--filter`, `--format json`, tags and `skip`

`kurz test --filter rename users.kz` runs the tests whose names hold the part `rename`, and its summary counts
the tests it left out as not run, `3 tests: 1 passed, 0 failed, 2 not run` (Y3), a filter that matches no test
ending the command as a program with no test ends it (Y4); `--format json`
writes one object for each test and one for the summary, in a schema whose fields this rule states; a test carries tags, which `--only` and `--exclude`
pick; and a form `skip "reason"` counts a test as not run and fails the run where `--allow-skips` is not given,
as ExUnit's tags and xUnit's `Skip` do (§13, the owner, 2026-12-15, issue 833, TF9 of comment 7735492945, "Also
tags and skip", against the lean of the question, the filter and the format alone); the result line of a test a
`skip` holds stands in Y3. Tags and a skip are words after the test's name and before its block, in any order
(Y27), `test "x" tags slow, net skip "why" within 10min { ... }`
(Y27; §13, the owner, 2026-12-15, issue 833, TF20 of comment 7738928179, "Words, as `within` (Recommended)"). A
filter that picks no test fails the run so, as nextest's `--no-tests=fail` does, a summary writes its count of
tests not run where it is 0 too (Y3), and `--format json` writes each object on a line of its own, an event,
with the fields `type`, `name`, `result`, `ms`, `seed` and `output`, as `go test -json` streams its events (§13,
assumed there: points of round 3 of issue 833, comment 7738928179, taken at their defaults). An event's `type` is
`test` for each test that ran or was skipped, in the order of the file, and `summary` for the one event after them,
and its `result` is `passed`, `failed` or `skipped`; a skipped test's `output` is its reason and its `ms` 0, and a
test left out writes no event (§13, the owner, 2026-12-16, issue 833, comment 7772341891, "passed/failed/skipped
(Recommended)"). Narrowed on 2026-12-16 by that comment, of TF9's sentence: `--format json` writes an object for each
test that ran or was skipped and none for a test left out, by the owner's answer, and a filter that matches no test
ends the command with Y4's exit code and the line of its own that this rule gives, not with Y4's words, by the
defaults the comment lists *(assumed)*.

The filter is a part of the value of a test's name (Y1), compared character by character in its case, and of the
name alone; `--only` and `--exclude` may each be given more than once, each the union of its tags; and a test runs
where it carries a tag of `--only`, where that option is given, and none of `--exclude`, and its name holds the
filter *(assumed: issue 833, comment 7772341891, which lists the defaults of the product pass of comment
7772358161)*. A run whose filter or tags leave
every test out, or that names a tag no test of the file carries, ends once the source is compiled, whose table of
tests it reads, and before clang builds anything, with one line on standard
error and the exit code 1, `error: no test matches the filter (<part>)`, `error: no test matches the tags (--only
<tag> --exclude <tag>)`, each tag right after its own option, an option given twice written twice, `(--only fast
--only net)`, the tags of `--only` first, each in the order given,
and no word for an option not given, `error: no test matches the tags (--exclude nosuch)`, or `error: no test matches
the filter (<part>) and the tags (...)` where both are given, and a file with no test keeps Y4's words *(assumed:
issue 833, comment 7772341891, which lists the defaults of the product pass of comment 7772358161, a tag nobody wrote
among them, of `--only` or of `--exclude`, and the words of the tags and of both, the reading of the build)*. The line
names every tag given, those that pick a test too, where one of them is a tag no test carries, and the filter where
both are given, though it picks a test: `--only fast --exclude nosuch` writes `error: no test matches the tags (--only
fast --exclude nosuch)` where a test carries `fast`, and `--filter adds --exclude nosuch` writes `error: no test
matches the filter (adds) and the tags (--exclude nosuch)` where a test's name holds `adds` *(assumed: the reading of
the build)*. A skipped test does not run,
and its line and the exit code stand in Y3 *(assumed: the defaults of the product pass of comment 7772358161,
which issue 833, comment 7772341891, lists)*. Of the events, the summary's
`name` is the file as the command line gave it, its `ms` the milliseconds of the run of the tests, from the moment
the runner starts its clock, once clang built the program and before it starts any test's process, to after the
last test's line is written, cut to a whole number as a test's is, its `seed`
the run's seed, its `result` `passed` where the exit code is 0, else `failed`, and its `output` the summary line
without its line feed; a test's `name` is the value of its name, its `seed` the run's seed, and the `output` of a
test that ran, passed or failed, the words and the lines its text form writes under its line, unindented, each ended
by a line feed; a test's `ms` is the milliseconds from the start of its process to its end, cut to a whole number;
bytes of a test's output that are no UTF-8 are read as U+FFFD, as Rust's `from_utf8_lossy` reads them; and a string
writes `"` as `\"`, `\` as `\\`, U+0008 as `\b`, U+0009 as `\t`, U+000A as `\n`, U+000C as `\f` and U+000D as `\r`,
every other control character, U+0000 to U+001F and U+007F to U+009F, as `\u` and four upper-case hexadecimal digits,
and every other character as it is, U+2028 and a character past the first plane among them *(assumed: the reading
of the build, which neither comment 7772341891 nor the product pass of comment 7772358161 holds, among the defaults of
the reading of the round of pull request 859, issue 39, comment 7782813364, but for the escapes, which the fix of that
reading's bullet on the escapes of Y18's events names)*. `seed` is a string of
its decimal digits, `"seed":"14451782620453091832"`, since RFC 8259 (section 6) names integers beyond 2^53 as not
interoperable, JavaScript's `JSON.parse` rounds such a seed, and a seed is given back to `--seed` *(assumed: the
default of pull request 859, in its description, for RFC 8259 section 6)*. `--format text` is the form
without the option, and another value ends the command before its build with `error: format (<the value>)` on
standard error and the exit code 1, as Y11 reads `--seed`; every option stands before the file, and `--filter` or
`--format` given twice, `--allow-skips` given twice, or an option with no value, writes the usage on standard error
and exits with 1 (§13, assumed there: item 5 of the product pass, comment 7772358161, for the refusal of a format's
value and for an option with no value, and the usage of an option given twice, the reading of the build).

The options have no case, since a case's header names no option of its command (chapter 0), and the compiler's tests
of the command and of its runner hold them; a case under `// command: test` shows a test's tags and its skip, which
fails the run.

Case: [tests/test-tags.kz](../corpus/tests/test-tags.kz)
```kurz
// a test's tags and its own bound of time stand after its name in any order, each once, and a run that picks no tag runs every test
test "adds" tags fast, unit {
    check 1 + 1 == 2
}

test "counts" within 10s tags slow {
    names = ["a", "b"]
    check names.Count == 2
}
```

Case: [tests/test-skip.kz](../corpus/tests/test-skip.kz)

### Y19 (decided, §13) Samples of documentation that run

A comment of documentation, `///`, holds fenced code blocks that `kurz test` builds and runs, each block a test
whose `check`s hold, and a block marked `error <id>` must not compile, its build failing with the compile error
of that id, so that a block that builds fails it, as rustdoc and ExUnit's doctests run their samples and
rustdoc's `compile_fail,E0308` names its code (§13, the owner, 2026-12-15, issue 833, TF12 of comment
7735492945, "Doc samples run", and TF20 of comment 7738928179, "Words, as `within` (Recommended)"). A fenced
block with no mark of a language, or marked `kurz`, is built and run, and one marked with another language is
neither, as rustdoc builds a block with no language and leaves one marked `text` (§13, assumed there: rustdoc's
documentation tests); `error <id>`, alone or after `kurz`, is a mark of the block's outcome and no language, and
such a block is built, as rustdoc reads `compile_fail` beside `rust` (§13, assumed there: the reading of the round
of pull request 848, issue 39); the name of a block's result line, and what a block sees of the file it documents, stand
open (§14).

No case: this build reads `///` as a comment of `//` (L3) and builds none of its blocks, so that a test passes
whose file holds a block that fails; a case of this rule would expect what no build does.

### Y20 (decided, §13) `check snapshot(value)` and `--accept`

`check snapshot(value)` holds a value's text to a copy a reviewer accepted: a small value's text stands in the
test's source and a large one's in a `.snap` file beside it, and `kurz test --accept` writes the new text after
its diff, as Rust's insta keeps both and C#'s Verify keeps files (§13, the owner, 2026-12-15, issue 833, TF13 of
comment 7735493454, "Inline + file snapshots"). A snapshot holds the value's text as `print` writes it (A4); a
text with a line feed is a large one and goes to `snapshots/<file>.<test>.snap`, in a folder `snapshots` beside
the test's source, and a text with none is a small one, whatever its length, and stands inline as a second
argument that `--accept` writes, `check snapshot(value, "text")`, as insta's inline snapshots do, and `snapshot`
is a word only where its form stands (Y27; §13, assumed there: points of round 3 of issue 833, comment
7738928179, taken at their defaults); how a test's name that a file's name cannot hold names its `.snap` file
stands open (§14), and so do the names of the files of more than one large snapshot of one test and of the rows
of a test, which share its name (§14). A `check snapshot` with no stored text fails, and `kurz test --accept` stores its text (§13,
assumed there: as insta's first run of an assertion fails); the words under the result line of a failed
snapshot check stand open (§14). `check snapshot(...)` with one argument or two is the form where the call is the
whole operand of `check`, whatever a file declares, and a function named `snapshot` is a call everywhere else
(§13, assumed there: the default of question B4 of the reading of the round of pull request 837, issue 39).

No case: this build reads `snapshot` as a name, `unknown-name` at its line (V10), with one argument or two, and
its usage holds no `--accept`.

### Y21 (decided, §13) `--mutate`

`kurz test --mutate` changes the checked tree, an operator, a condition, a constant or a statement taken out,
runs the tests of each mutant in processes of their own and lists every mutant that no test caught, with its
file and line, as cargo-mutants, Stryker.NET and PIT do (§13, the owner, 2026-12-15, issue 833, TF14 of comment
7735493454, "Built into kurz test"); the answer's "the compiler's types keeping every mutant buildable" is
narrowed to what holds: every mutant the checker takes is built and run, and the rest are refused (§13, the owner,
2026-12-17, issue 39, comment 7798504137, Q3, "Narrow it (Recommended)"). `--mutate` ends
with 0 where every mutant is caught and with 1 where one survives, each named, as every other failure of
`kurz test` ends (Y3; §13, assumed there: a point of round 3 of issue 833, comment 7738928179, taken at its
default). The engine checks the tree of each mutant before it builds it and builds none the checker refuses, a
statement taken out that declares or assigns what a line after it reads, or a constant changed where a
`requires` or a constant expression reads it, among them, so that every mutant that runs builds; a refused one
counts as neither caught nor surviving, as cargo-mutants holds a mutation that "doesn't compile" "inconclusive
about test coverage", and the cost is a check of each mutant (§13, assumed there: the mechanism of the answer's
words, which the answer does not name); a run with a refused mutant and no surviving one ends with 0, the refused
ones listed, as cargo-mutants' unviable mutants do not fail its run (§13, assumed there: the reading of the round
of pull request 848, issue 39). A mutant whose test ends past its bound (Y16) or by a crash that ends its
process (Y12) is caught, as that test fails, and as Stryker counts a timeout among the mutants it detects; each
mutant runs every test of the program it is built into, as cargo-mutants runs the tests of the package it mutates
(§13, assumed there).

No case: a case's header names no option of its command (chapter 0), and this build's usage holds no `--mutate`.

### Y22 (decided, §13) `--seeds N`, `--explore` and `--schedule`

`kurz test --seeds N` (the value: Y12) runs a test under N seeds and prints a failing one, which `--seed` replays (Y11), and
`--explore` walks the interleavings of a test's actors systematically within a bound, as Coyote does for C# and
loom for Rust (§13, the owner, 2026-12-15, issue 833, TF15 of comment 7735493454, "Seed sweep + exploration").
`--explore` walks every interleaving with at most 2 preemptions, `--explore N` with at most N, as CHESS's
iterative context bounding and loom's preemption bound do, and prints a failing interleaving as a schedule text
that `--schedule <text>` replays; the ready actors stay first in, first out under any seed where the count of
threads is 1 (Y11), `--explore` changing that order in its own runs alone, and `--seeds N` changing the seed of
both generators of Y11, and so the draws and, where the count of threads is more than 1, the order of the ready
actors (§13, the owner, 2026-12-15, issue 833, TF19 of comment 7738928179, "2 preemptions, exhaustive
(Recommended)", for the bound and its replay; §2, the owner, 2026-11-28, issue 39, comment 7236862019, for the
order of a count of 1; TF15 and Y11 for the seeds). Under `kurz test` a test's actors run on one thread (Y12),
so there the sweep of `--seeds N` changes the draws alone and `--explore` the order (§13, assumed there: the
reading of the round of pull request 848, issue 39). The word after `--explore` is its value only where it is
decimal digits, so that `--explore users.kz` walks with at most 2 preemptions (§13, assumed there: the reading
of the round of pull request 848, issue 39). The form of the schedule text stands open (§14); so do where
the N seeds of `--seeds N` come from, whether its sweep of a test ends at the first failing one, and what its
summary counts (§14).

No case: a case's header names no option of its command (chapter 0), and this build's usage holds none of
`--seeds`, `--explore` and `--schedule`.

### Y23 (decided, §13) `--watch` and `--changed`

`kurz test --watch` runs again, at each save, the tests whose code reaches a changed function, from the
compiler's graph of calls, and `--changed` does the same once against version control, as Jest's `--onlyChanged`
and `dotnet watch test` do (§13, the owner, 2026-12-15, issue 833, TF16 of comment 7735493454, "Watch + affected
tests"). `--changed` reads Git: the files that differ from `HEAD` in the working tree, untracked ones among them
(§13, assumed there: a point of round 3 of issue 833, comment 7738928179, taken at its default); how a change of
a declaration that is no function, and a call through a function value or a message, reach the tests it runs
stands open (§14).

No case: a case's header names no option of its command (chapter 0), and this build's usage holds neither
option.

### Y24 (decided, §13) How a test of the compiler reaches it

A test of the compiler calls it as a library to read and check a text, and as a process of its own to build and
run a program, as Rust keeps its unit tests inside the crate and its ui tests behind the binary, so that a check
of a case starts no process and a program that ends its process ends only its own (§13, the owner, 2026-12-15,
issue 833, TF1 of comment 7735492945, "Both", asked on its own in comment 7740291380).

No case: the rule says how a test of the compiler reaches it, which no program's output shows.

### Y25 (assumed, §6, §13) A crash a test expects

A test holds code to a crash it expects with `attempt` and a match on `Crashed` (U46), `check` on its `Reason`
and its `Place`, and no form of its own, and under `kurz test` a crash that an `attempt` holds in a test's
process writes no log line (U50), an `attempt` of the test's block, of a function it calls or of an actor it
spawns, an inner one among them, since that process runs the one test (Y12) (§13, assumed there: TF10 of issue
833, comment 7735492945, taken at its default; assumed: the scope, which the default does not name).

No case: this build writes that log line under `kurz test` too (U50), and a case stands on what a build does.

### Y26 (assumed, §13) Coverage, fuzzing and benchmarks

`kurz test --coverage` reports coverage from LLVM's source-based instrumentation, as rustc's
`-C instrument-coverage`; fuzzing runs the generated inputs of a test with parameters (chapter 0) for a bound of
time with LLVM's coverage feedback, as cargo-fuzz drives libFuzzer; and benchmarks are a library on
`Hint.BlackBox` (F18) and the monotonic clock (S25), as criterion, BenchmarkDotNet and Benchee are (§13, assumed
there: TF11 of issue 833, comment 7735492945, taken at its default).

No case: this build's usage holds no `--coverage`, the parameters of a test stand outside this reference
(chapter 0), and the library of benchmarks has no name.

### Y27 (decided, §13) The words after a test's name, and `per run`

A test's tags, its skip and its own bound of time are words after its name and before its block,
`test "x" tags slow, net skip "why" within 10min { ... }` (Y16, Y18), and a value for the run is marked by the
words `per run` before its declaration, `per run Config config = Load()` (Y15), as `within` is a word (U40);
`tags`, `skip`, `per` and `run` are words only where those forms stand, as C#'s `var` and `nameof` are, so that
a variable may be named `tags` (§13, the owner, 2026-12-15, issue 833, TF20 of comment 7738928179, "Words, as
`within` (Recommended)", against C#'s attributes and ExUnit's marks before the test), and so are `rows` (Y17)
and `snapshot` (Y20) (§13, assumed there: a point of round 3 of issue 833, comment 7738928179, taken at its
default), and `rows` is one right after `tags` too, where it ends the list (§13, the owner, 2026-12-17, issue 833,
comment 7798503359), and after a comma (§13, assumed there: that answer's reason). The words after a test's name stand in any order, each at most once (§13, the owner, 2026-12-16, issue
833, comment 7772341891, "Any order, once each"); where they stand against the test's parameters and its `rows`
(Y17) stands open (§14). A tag is a name, as a variable's is, and the tags are names with a comma between each
two, the list ending at the first word that follows a name with no comma, so that `skip`, `within` or `rows` after
a tag's name with no comma between ends the list (§13, assumed there: the sample of TF20 of comment 7738928179). A
word of a test, `within`, `skip`, `tags` or `rows`, right after `tags` ends the list, a word of a test being read as
its word wherever the words after a test's name stand, as C# reads a reserved keyword, `class` among them, as its
word, so that right after `tags` it starts its own form and names no tag: `tags skip` alone is `tags` with
no name, `syntax`, and, with the end after a tag's name, `tags slow skip "why"` is the tag `slow` and a skip (§13,
the owner, 2026-12-17, issue 833, comment 7798503359, "Ends the tag list"); after a comma a word of a test is no
tag's name either, so that the comma has no name after it, `syntax` (§13, assumed there: the answer's reason, a word
of a test read as its word wherever those words stand). Whether a reserved
word of the language other than a word of a test may be a tag at all, after `tags` or after a comma, stands open, with the options a tag whatever word it is,
`syntax` at the line of the `test`, or the end of the list (§14; issue 833, comment 7788039600): that a tag is a name, as a
variable's is, gives the shape of the list, names and commas, and leaves that question to its answer. A declaration of `tags`, `skip`, `within`, `rows`, `snapshot`, `per` or `run` in scope does not take the word back
from its form, where C# lets one take `var` and `nameof` back for code written before them (§13, assumed there:
the default of question B4 of the reading of the round of pull request 837, issue 39). After `tags` come the names of the test's tags, separated by
commas, and a word of a test after its last name starts its own form; after `skip` comes its reason, a string literal of one
line, plain or raw, with no hole and at least one character, as a test's name is (Y1); a word given twice, `tags`
with no name, a tag named twice in one list and `skip` with no reason are `syntax` at the line of the `test` (E4)
*(assumed: issue 833, comment 7772341891, which lists the defaults of the product pass of comment 7772358161, and the
forms of the reason's literal, a hole, a `"""` block and an empty literal being no reason, the default of pull
request 859, in its description)*. A word that is no word of a test, after the name or after one of those words and
what it takes, stands where the block's `{` opens, `braces-required` at the line of the `test` (C1, proposed: a
reading of the build; the line, §11, assumed there); and `rows`, a
word of a test (Y17), this build refuses there with the same error, as it refuses every test with parameters (Y17):
a limit of this build.

Case: [tests/test-tags.kz](../corpus/tests/test-tags.kz)

Case: [tests/test-skip.kz](../corpus/tests/test-skip.kz)

Case: [tests/test-word-twice.kz](../corpus/tests/test-word-twice.kz)
```kurz
// each word after a test's name stands once, in any order
test "adds" tags fast within 1s tags unit {
    check 1 + 1 == 2
}
```

Case: [tests/test-tags-empty.kz](../corpus/tests/test-tags-empty.kz)
```kurz
// `tags` takes the names of the test's tags, at least one
test "adds" tags {
    check 1 + 1 == 2
}
```

Case: [tests/test-tags-word.kz](../corpus/tests/test-tags-word.kz)
```kurz
// a word of a test right after `tags` ends the list, read as its word where a test's words stand, so `tags` has no name
test "adds" tags skip "why" {
    check 1 + 1 == 2
}
```

Case: [tests/test-tag-twice.kz](../corpus/tests/test-tag-twice.kz)
```kurz
// a tag stands once among a test's tags
test "adds" tags fast, unit, fast {
    check 1 + 1 == 2
}
```

Case: [tests/test-skip-no-reason.kz](../corpus/tests/test-skip-no-reason.kz)
```kurz
// `skip` takes its reason, a string literal of one line with no hole and at least one character, as a test's name is (Y1)
test "adds" skip {
    check 1 + 1 == 2
}
```

Case: [source/tags-and-skip-as-names.kz](../corpus/source/tags-and-skip-as-names.kz)
```kurz
// `tags` and `skip` are words only after a test's name, so that a variable may be named so
tags = 1
skip = 2
print(tags + skip)
```

Case: [tests/test-word-unknown.kz](../corpus/tests/test-word-unknown.kz)
```kurz
// a word after a tag's name with no comma ends the list, and a word that is no word of a test stands where the block's `{` opens
test "adds" tags fast slow {
    check 1 + 1 == 2
}
```

No case: of `per run`, which this build ends after `per`, `syntax` at its line (E4).
