# 20. Tests

A program's tests are `test` blocks at the top level of its files, which `kurz test file.kz` runs, each in an actor of its own, and `check`, a statement that stands in any code (§2, §11, each rule marked as it stands), `mock`, which puts one type in the place of another in what a test runs (Y9), and `advance`, which moves
the runtime's clock in a test (Y10). The cluster test of §13 is read and answered `not supported` (Y8). The testing framework (§13, issue K833), a process for each test, case files, checked allocators, a value for the run, a test's bound of time, rows, filters, tags and skips, samples of
documentation, snapshots, mutants, swept seeds and walked interleavings, and runs of the tests a change reaches, stands in Y12 to Y27 as the record holds it; of it this build runs each test and each row of a test with parameters in a process of its own (Y12) and the inputs it generates for such a test in one (Y17), each
within its bound of time (Y16), reads case files (Y13), builds with the checked allocators (Y14), computes the values for the run (Y15), picks the tests a filter and tags name, skips a test that writes `skip` and writes the events of `--format json` (Y18), reads a test's tags, its skip and its bound in any order after its
name (Y27), builds and runs the samples of documentation (Y19), holds values to snapshots and stores them (Y20), changes the program in one place at a time and names each change that no test catches (Y21), runs a test under many seeds and in the orders of its actors (Y22), runs the tests a change reaches, once or at each
save (Y23), shows the log line of a crash a test expects only where the test fails (Y25), reports what the tests ran of the program and searches the inputs of a test with parameters for a time (Y26), and runs the lambda of a benchmark once, which `Bench.Run` times in an ordinary program (Y28).

### Y1 (decided, §11, §13) `test "name" { ... }`, and its words

A test is a block `test "name" { ... }` at the top level of a file: the word `test`, a string literal of one line, plain or raw (L20),
with at least one character, its name, and a block that opens on the line of the name, as an `if`'s does (C1). The name is printed as
written, so that it fits its result line (Y3); the empty name, `""` or `r""`, and a `"""` block (L13), raw or not, are `syntax` at the
line of the `test` (E4) (§11, in the place of the build's reading, every literal with no hole a name). A hole in the
name is `syntax` at its line (E4) *(assumed: a reading of the build)*. A `test` block inside a declaration or a
block, a function's, a lambda's, an `if`'s, a class's or another test's, is `syntax` at the line of its `test` (E4), and the parser reads
the block and goes on with what follows it; a second test of one name in a program is `syntax` at the line of the second, its text naming
the line of the first *(assumed)*. The names are compared by their value, so that `"A"` and `"\u0041"` are one name
(§11). A test's own bound of time stands between its name and its block, `test "x" within 10min { ... }` (Y16; §13). This
build reads it there, `within` and a number literal, in any order with the test's tags and its skip (Y27), as `ParserTests` holds, and
ends the test's process at that bound (Y16). A test's tags and its skip stand there too (Y27), and a test with parameters takes its rows
after its parameters (Y17).

`test`, `check`, `mock` and `advance` are words only where their form stands (L18): `test` at the start of
a statement before a string literal, or before `cluster` and a token that can start an expression and is no
`[`; `check` and `advance` at the start of a statement before a token that can start an expression and is
no `[`, so that `check(x)` and `advance(d)` are those statements, as `const assert(` is the statement of
T37; and `mock` at the start of a statement where a type, `with` and a type follow it. Before `=`, `.` and
`[`, and everywhere else, each is a name, and a variable named so keeps its meaning there. A call of a
variable named `check` or `advance` at the start of a statement is the statement, as every other `const
assert(` at the start of a statement is (T37): a function value so named is not called there, and a
declaration of a variable whose type is so named, `check x = 1`, is a `check` of `x` with `= 1` after it,
`syntax` at its line (E4) *(assumed: a reading of the build,
for `advance(d)` and for the declaration)*. That `check(x)` at the start of a statement is the statement,
so that a program that calls a function value named `check` there reads as a `check`, is F9 said it back
(§11: that reading stands).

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

`kurz test file.kz`, and `kurz test shop` for a folder that holds `project.kz` (F10), runs every `test` block of the program that file starts, of its files and never of `std/`'s, one
at a time, in the order of the blocks in each file, and runs no top-level code of the program *(assumed)*. The files, which D1 names and does not order, run in
§4's order of a program's files, their paths relative to the program's root compared code point by code point (§2). It takes `--release`, `--lines` and `--cpu <name>`
before the file, as `kurz run` takes them (§2, a reading of the build), `--seed <N>` there too (Y11), the options that pick the tests and the form
of the output there too, `--filter <part>`, `--only <tag>`, `--exclude <tag>`, `--allow-skips` and `--format text|json` (Y18), and no argument after the file: `--` or another argument
there is an error of its usage, since a test reads no `args` (Y5) *(assumed: a reading of the
build)*. A case of the corpus that runs its program's tests carries the header line `// command: test` (chapter
0) *(assumed: a reading of the build)*. Each test runs in a process of its own, at most N at a
time (§13, the testing framework; Y12). The tests start in the order of the blocks
in each file, N at a time, and their lines stand in that order, one order
(Y12, Y3) (§13, assumed there: the order of the starts). Of the top-level code only
that of a value marked for the run runs, once, before the first test (Y15).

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

`kurz test` writes a line for each test on standard output, in the order of the
file (Y2): `test "name" ... ok`, or `test "name" ... FAILED (seed <N>)`, the seed of the run
(Y11; the parentheses assumed in §2), with the words that failed it indented under it, the words of the
log line of the crash that failed it (U24), after its `crashed: `, or those of Y5's `deadlock`, which is
no crash; then a summary, `<n> tests: <p> passed, <f> failed`, each count written, a zero among them, and
`test` in place of `tests` where the program has one, `1 test: 1 passed, 0 failed` (§2)
*(assumed: a reading of the build)*:

```text
test "rename fails for unknown user" ... ok
test "survives 60 days" ... FAILED (seed 1234)
    check-failed "names.Count == 2 (3 == 2)" at users.kz:12
2 tests: 1 passed, 1 failed, 0 not run
```

A test's standard output and standard error are captured and written under its result line,
the lines of the results standing in the order of the file (Y2), and an error
that ends a test's process fails that test alone (§13, Y12). The captured lines stand after the words of a failed test, the lines
of its standard output first and those of its standard error after them, each indented by four spaces as the words are, an empty line left empty, as cargo-nextest indents a test's captured output by four spaces (§13,
assumed there: the order and the indent, the reading of the build). A run that leaves tests out, by a filter, a tag or a `skip`, counts them as not run in its summary, `3 tests: 1 passed, 0 failed, 2 not run` (Y18;
§13). The summary is not `<n> tests: <p> passed, <f> failed`: it writes that count where it is 0 too, `<n> tests: <p> passed, <f> failed, <s> not run` (Y18; §13, assumed
there). The command exits with 0 where every test it ran passed and neither a `skip`, a filter nor a tag failed the run, and with 1 where one failed, where a `skip` stands without
`--allow-skips`, where the filter or the tags leave every test out, or where a tag of `--only` or `--exclude` is one no test of the file carries (Y18), and with 1 too where the run ends before any test, at a value for
the run that fails (Y15) or at a value of an option outside its digits (Y12) (§13, assumed there), the code of a refused program (§2). A skipped
test's line is `test "name" ... skipped (<reason>)`, in its place in the order of the file, with nothing under it, a test left out writes no line, and a skipped test fails the run as a failed one does, with the exit
code 1, unless `--allow-skips` is given (Y18; §13, assumed there); under `--allow-skips` a run whose every picked test was skipped exits with 0 *(assumed: the default of pull
request 859)*.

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

`kurz test` on a program with no `test` block and no sample of documentation (Y19) writes `error: no test in users.kz` on standard error, and
after it, on standard error too, a `help:` line that names the form, ``help: write a test as `test "name" { ... }` at the top level of the
file``, indented by two spaces (§2, a reading of the build), and exits with 1, so that a run that checked
nothing does not look like a pass (§2).

No case: the refusal of a program with no test is the command's own, with no id (E2), which a case cannot
expect; `CommandTests` holds its line, its `help:` line and its exit code.

### Y5 (decided, §11, §13) A test runs in an actor of its own

Each test runs in an actor of its own, a child of the runner. The test fails where that actor crashes, by a `throw`, a failed `check` (Y6), `overflow` in a test build (T5), an overflow of the test's own stack, the crash of its actor on Linux (U19), or a deadline, or where the runner's wait for it meets `deadlock` (U18), which then names the test's line, `deadlock at users.kz:4`, since a parked wait keeps no place of its own;
the run goes on with the test after it (§11) *(assumed: a reading of the build, for the line `deadlock` names)*. A test's code runs as its actor's, its calls of one chain (U17), and the runner's wait meets `deadlock` where the test's actor waits on a message only it can run. *(assumed: a reading of U17 and U18)* A block of its child's policy is none of them,
since layer 3 raises a loop that such a block closes (U61). Layer 3 raises first where it sees the loop (U61, U62): at a crash of the test's child that closes a loop through the test's call, that call raises `deadlock` at its line, and the test fails with that crash of its actor, its words the crash's, as `tests/test-deadlock.kz` shows (§6). The runner is the root actor, which runs the tests in place of
the program's statements, and each test's actor is its child with the policy `stop` (U25), so that a crash of the test's actor fails that test and nothing restarts (§11). Issue K833 narrows that (§13, Y12; §11, assumed there): the runner of this rule, whose child a test's actor is and whose wait meets `deadlock`, is the root actor of a test's process, which runs the one test,
or the one row, its `KURZ_TEST` names; the command `kurz test` starts those processes and ends one at its bound, the runner of Y12 to Y23 being that command. The program run without `KURZ_TEST` runs every test in one process, under one root actor (Y12; §13, assumed there: the reading of the build). A `deadlock` that a call an actor's start keeps out closes (U22) names that call's line in place of the test's, the line the
top-level code's error names for that loop (U18) (§11), in any file, the test's or a file the test's file `use`s or the standard library (§11, the file 1); where more than one call is kept out, the words name every one, the first place in source order as `deadlock at <file>:<n>` and each further place on a line `kept out at <file>:<n>` under it, as the top-level code's error does (U22) (§11, several 2, the form 1), in the
order, with the counts and with the cap of U22, each line indented by four spaces as every word under a `FAILED` line (Y3) (§11, the order 1, the same place 1, the cap 1, the indent 1). Where no call that an actor's start keeps out closes the loop and one walk from the test's call runs into a loop that layer 3 does not see (U64), the words are the test's line and, under it, the loop's waits, each with its chain's ID, in the
form the top-level code's error writes them below its error line (U63), the test's line ending with no colon, as it ends where no loop stands under it, each line indented by four spaces as the calls kept out are (§11) *(assumed: the indent of the calls kept out, for these lines)*; `tests/test-deadlock.kz` showed it for a loop that a crash closes, which layer 3 raises at the test's
call (U61; §6), and no case is known of a loop that this walk meets. An error that ends the process wherever it happens (U19), `allocation-failed` among them, and on Windows an overflow of an actor's stack, at which the build ends the process as the system ends it (U19), ends the run inside a test too: its error line stands on standard error, and neither that test's line, nor the tests after it, nor the counts are
written, and the exit code is 1 (§11, a reading of the build). Issue K833 (§13, Y12) replaces that: such an end fails that test alone, with the run's seed, and the tests after it run (Y12). The crash of a test's own actor writes no line on standard error, its words standing under the test's `FAILED` line (Y3),
and the crash of an actor the test spawned keeps its line (U24), which stands under the test's result line with the rest of what its process wrote on standard error (Y3). At a test's end every actor it made is dropped at once, parked ones too, as U13 drops what is queued at a program's end; the numbers of actors (U2) go on counting, each test's own actor taking one as a spawned actor does, so that the actors of a test are
numbered after those of the tests before it, so that where each of two tests spawns one child, the first test's child is `#2` and the second's `#4`, and a socket or a file its actors hold stays open *(assumed: a reading of the build)*. Issue K833 (§13, Y12) replaces that: what a test's actors hold closes with its process; the count across tests stood on one process for
the tests of a file, and a test's process numbers its actors afresh, since each has its own runtime (§13, assumed there), so that where each of two tests spawns one child, each child is `#2`. No log line names a test's own actor, since its crash writes none, and the line of its wait in a loop under a `FAILED` line names it by the name `test` that it has in the log line of a
crash, `test#1` in `tests/test-deadlock.kz` *(assumed: a reading of the build)*. A test has no bound of time: a test that waits on a wait the runtime does not own, a call on a file, whose wait runs on the pool of threads for blocking calls, or a `raw` call of a C function that blocks (§11), holds the run *(assumed)*. Issue K833 (§13, Y16) replaces that:
a test runs within 60 s of real time or the bound it writes, and the runner ends its process at that bound.

A test is checked as a function of its file with no parameter and a `void` result is: its body reads no
variable of the top-level code, `unknown-name` at the read, and a declaration in the test of a name the
top-level code declares is `redeclared` (F16), and no `args` (S13), and a failure case that can leave it
is `unlisted-case` (O3) *(assumed: a reading of the build)*.
Issue K833 narrows that (§13, Y15): a test reads a value
marked for the run.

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
// chain's ID, written `<chain>`, and the branch that the `send` began, `<branch>`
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
lambda and a test, in every build *(assumed: a reading of the build)*, `check(x)`
among its forms (Y1). Its condition is a `bool`, read as a condition is (C3): a value of another type is
`type-mismatch` at its line, a nullable one `nullable-unchecked` (N2), and a call with a `void` success
`syntax` (O10). A `check` narrows nothing: after `check x != null` the variable `x` is still nullable in
the statements after it, `nullable-unchecked` at a use that needs its value (N2), as Rust's `assert!`
leaves an `Option` an `Option` (§11).

A false condition crashes the actor that runs it with the run-time error `check-failed`, at the file and the
line of the `check`. Its text is the condition as the source writes it, in the template of a keyword as the
template does (J4), each run of spaces, line breaks and comments between two of its tokens one space, and for
one of the six comparisons, `==`, `!=`, `<`, `<=`, `>` and `>=`, alone or in parentheses, whose two sides
show their values as a hole of an interpolation shows them (L6), each side's value after it in parentheses,
`names.Count == 2 (3 == 2)`, each side evaluated once; a side of a type whose text no `print` shows, a
`Text()` without `pub` (A9), a raw pointer or a vector among them, leaves the condition its text alone (§11,
which stands) *(assumed: a reading of the build)*.
At the top level, where the crash ends the process (U19), its error line ends with a colon and the text
starts on the line after it, before the trace, as a thrown value's text does (O6). Under `kurz test` the
words of such a crash that the test's own actor takes, by a `check` of its own code or of a child that
escalates into it (U25), stand under its test's `FAILED` line (Y3), and a `check` that crashes another actor
writes its log line (U24).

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

Case: [tests/check-in-keyword.kz](../corpus/tests/check-in-keyword.kz)
```kurz
// the text of a failed `check` in a template is the template's: each slot under its own name, a number and a string as they are written
keyword same <int n> {
    check n == 0x2 + 1_000
}

keyword tagged <int n> called <string tag> {
    check "{n}-{tag}"   ==   "3-\tb" && // two lines
        '\t' == '-'
}

keyword grown <name count> by <int n> {
    check count + n == 0b111
}

keyword twice <int n> {
    small n * 2
}

keyword small <int n> {
    check n < 0x10
}

test "a number" {
    same 3
}

test "over lines" {
    tagged 3 called "a"
}

test "a name" {
    total = 2
    grown total by 3
}

test "inside another" {
    twice 9
}
```

Case: [tests/test-inputs-smallest.kz](../corpus/tests/test-inputs-smallest.kz)
```kurz
// the first input that fails is made smaller, a list by its items and a number towards 0, and stands in the lines of its test as a row to
// add to the source; the seed of a case is 0, so that it draws the same inputs in every run
List<int> Reversed(List<int> xs) {
    mut ys = List<int>()
    mut i = xs.Count - 1
    while i > 0 {
        ys.Add(xs[i])
        i = i - 1
    }

    return ys
}

test "reverse" (List<int> xs) {
    check Reversed(xs).Count == xs.Count
}

test "ages" (Map<string, sbyte> ages, double limit) {
    check ages.Count == 0 || limit < 1.5
}

test "small" (int n) rows (1) {
    print("n is {n}")
    check n < 1000
}
```

### Y7 (decided, §11) `build`, `run` and `exec` check every test

Every command checks every `test "name"` block (Y1), the swaps it writes (Y9) among it and the cluster test of Y8 apart, so that an error in
one refuses `kurz build`, `kurz run` and `kurz exec` of its program as an error elsewhere does, and none of them runs a test (§11).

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
`per cluster` is, since it needs the directory and the network of §7 *(assumed)*.

No case: the build answers `not supported` to the form, and a case stands on what a build does.

### Y9 (decided, §11) `mock X with Y`

`mock X with Y` accepts a `Y` that has each member of `X` that the code the test reaches calls, with the same types, checked at each
such call in the build of that test's swaps: a member `Y` lacks or types otherwise is the compile error `mock-mismatch` at the `mock`
line, naming the call, and a `mock` whose `X` nothing the test runs reaches is `mock-unreached` (§11). `mock` takes a
class or an actor type, a `per node` one among them, as `X` and as `Y`, and a function takes no swap (§11, assumed there).
What the record leaves open stands here *(assumed)*, but for how it is built and the `mock` of a test that writes `skip`, which are decided (§11).

**Where it stands** *(assumed, §11)*. `mock X with Y` stands before every other statement of a `test` block, a test with rows (Y17)
among them, once for each `X`. In another place, a function, a nested block, a lambda, a keyword's body and a sample of documentation
(Y19) among them, it is `syntax`, and so are a second `mock` of one `X`, a `mock A with B` beside a `mock B with C`, and `mock X with X`. A
class stands in for a class and an actor for an actor, else `type-mismatch`, since a call of an actor waits. An `X` of `std/`,
one with a base class and one a class derives from are `not supported`, and a generic class is named with its type
arguments, `mock Box<int> with IntBox`, which swaps that instance alone: its name without them is `cannot-infer`. Generic code to which the caller
gives those arguments, `Box<T>` in its copy for an `int` (T33), has the swap too; the compiler written in C# says `not supported` to a test that
reaches such code. So do both to one that reaches a declaration with a type parameter of the name of `Y` or of a type among its type
arguments, which hides it (V10).

**What is swapped** *(assumed, §11)*. In all the code the test runs, `X` is `Y`, in a type as in a construction, a `spawn` and a use of a
`static` member, and as a type argument, `Box<X>`, but inside the declarations of `X` and of `Y`, where `X` stays `X`, so that a fake can hold the real one. The other tests of the
program, and the program under `build`, `run` and `exec`, have the real types.

**What the test reaches** *(assumed, §11)*. A `mock` is reached by a construction, a `spawn` or a use of a member of `X` in code the test can
call, whether or not a run gets there: in a function, in a method of every type an interface stands for, in a lambda where it is made, in the methods the
test's messages name, in what a `spawn` runs and in the use that makes a name the test reads (J17). The name of `X` in a type alone, and a
use of `X` in `Y`, reach nothing. Code the test does not reach refuses no swap.

**The same types** *(assumed, §11)*. The parameters, with their `mut` and `move`, and the result are the same, each `X` in them read as its
`Y`; the member is `static` where `X`'s is, and seen where `X`'s is seen; and `Y` fails with the cases of `X`'s member, or with fewer
of them. Each member that differs is one `mock-mismatch`, which names the first use of it. Whatever else the swap breaks in code the test
reaches, a construction with other arguments or an interface `X` implements and `Y` does not, is `mock-mismatch` too, with the place and the
error it has there. A `mock` in a test that writes `skip` is held to the same (§11).

```text
mock-mismatch: `Morning` declares `pub string Hour()`, and `clock.Hour()` at mock-mismatch.kz:15 calls `pub int Hour()` (Y9)
mock-mismatch: with `Morning` for `Clock`, mock-mismatch-interface.kz:25 does not build: type-mismatch: a `Morning` where a `Timed` is required (T1) (Y9)
mock-unreached: nothing that the test "prices" runs reaches `Clock`, so that this `mock` swaps nothing (Y9)
```

**How it is built** (§11). `kurz test` builds one program for the tests with no `mock` and one more for each distinct set of swaps that a test
the run picks writes, which the tests with that set share, at most `--jobs` of them at a time; each test keeps its place in the run, its seed (Y11) and its
snapshots (Y20), and every option of the command holds for it. The values for the run (Y15) are computed once, with the real types.
Under `--mutate` a test that swaps `X` runs none of the code of `X` but what `Y` uses, so that it catches no change there (Y21), and `--changed` runs it for a change
of `X` as for one of `Y` (Y23).

Case: [tests/mock-swaps-a-class.kz](../corpus/tests/mock-swaps-a-class.kz)
```kurz
// a test swaps a class or an actor in all the code it reaches, a function that makes one, a field that holds one and the code of an
// actor among them; the other tests of the program run the real type, no interface stands between the two, and nobody asks the one that
// stands in for `Zone`, which no code a test reaches reads
class Clock() {
    pub int Hour() => 23

    pub string Zone() => "utc"
}

string Shown() => Clock().Zone()

class Morning() {
    pub int Hour() => 8
}

class Later() {
    Clock real = Clock()

    pub int Hour() => (real.Hour() + 2) % 24
}

actor Mailer {
    pub string Send(string to) => "sent to {to}"
}

actor Outbox {
    pub string Send(string to) => "kept for {to}"
}

actor Shop(Clock clock) {
    Mailer mailer = spawn Mailer()

    pub string Order(string who) => clock.Hour() < 20 ? mailer.Send(who) : "closed"
}

string Order(string who) {
    shop = spawn Shop(Clock())
    return shop.Order(who)
}

test "the real clock" {
    check Order("ann") == "closed"
}

test "a fake clock" {
    mock Clock with Morning
    check Order("ann") == "sent to ann"
}

test "a fake that wraps the real one" {
    mock Clock with Later
    check Order("ann") == "sent to ann"
}

test "two types" {
    mock Clock with Morning
    mock Mailer with Outbox
    check Order("ann") == "kept for ann"
}
```

Case: [tests/mock-in-keyword.kz](../corpus/tests/mock-in-keyword.kz)
```kurz
// the code a use of a keyword fills is code of the test, and so is the use that makes a name the test reads
class Clock() {
    pub int Hour() => 23
}

class Morning() {
    pub int Hour() => 8
}

keyword hour <name out> {
    out = Clock().Hour()
}

keyword doubled <int n> {
    n * Clock().Hour()
}

hour started

test "the real clock" {
    check started == 23
    check (doubled 2) == 46
}

test "a fake clock" {
    mock Clock with Morning
    check started == 8
    check (doubled 2) == 16
}
```

Case: [tests/mock-mismatch.kz](../corpus/tests/mock-mismatch.kz)
```kurz
// the type that stands in has each member the test's code uses, with the same types
class Clock() {
    pub int Hour() => 23
}

class Morning() {
    pub string Hour() => "8"
}

bool Open() {
    clock = Clock()
    hour = clock.Hour()
    return hour < 20
}

test "open in the morning" {
    mock Clock with Morning
    check Open()
}
```

Case: [tests/mock-mismatch-interface.kz](../corpus/tests/mock-mismatch-interface.kz)
```kurz
// the test's code hands the clock on as a `Timed`, which the type that stands in does not implement
interface Timed {
    int Hour()
}

class Clock() : Timed {
    pub int Hour() => 23
}

class Morning() {
    pub int Hour() => 8
}

bool Open(Timed clock) => clock.Hour() < 20

test "open late" {
    check !Open(Clock())
}

test "open in the morning" {
    mock Clock with Morning
    check Open(Clock())
}
```

Case: [tests/mock-unreached.kz](../corpus/tests/mock-unreached.kz)
```kurz
// a swap of a type the test's code does not use would change nothing, so the test would hold less than its reader believes
class Clock() {
    pub int Hour() => 23
}

class Morning() {
    pub int Hour() => 8
}

int Price(int count) => count * 5

bool Open() => Clock().Hour() < 20

print(Open())

test "prices" {
    mock Clock with Morning
    check Price(2) == 10
}
```

Case: [tests/mock-after-a-statement.kz](../corpus/tests/mock-after-a-statement.kz)
```kurz
// a `mock` stands before the other statements of its test, whose first lines would run with the real type
class Clock() {
    pub int Hour() => 23
}

class Morning() {
    pub int Hour() => 8
}

test "open in the morning" {
    clock = Clock()
    mock Clock with Morning
    check clock.Hour() < 20
}
```

Case: [tests/mock-class-with-actor.kz](../corpus/tests/mock-class-with-actor.kz)
```kurz
// a call of an actor waits where one of a class does not, so an actor stands in for an actor alone
class Clock() {
    pub int Hour() => 23
}

actor Morning {
    pub int Hour() => 8
}

test "open in the morning" {
    mock Clock with Morning
    check Clock().Hour() < 20
}
```

### Y10 (decided, §11) `advance d`

`advance d` stands among a `test` block's own statements alone, the compile error `advance-outside`
elsewhere, and a negative duration crashes the test at the statement with the run-time error
`advance-negative` (§11). A test's own statements are its body and the blocks nested in it, a
block of `within` among them, and not a lambda, a block of `on crash` or the block of an `attempt` inside
it (§11, assumed there). `advance` takes a duration, which the build checks as any expression is, and as
the bound of `within` is (U40), a value of another type than `duration` `type-mismatch` at its line (§11:
the readings of stand), wherever the statement stands, so that an `advance` outside a test's own statements
whose duration is no `duration` gets both errors at its line (E1; §11, assumed there).

In every build `kurz test` makes, `--release` among them, `instant.Now`, `timestamp.Now`, the time of a
log line and every deadline the runtime owns, but for the wait of a child process, which waits in the
kernel, read the runtime's clock: the system's, which keeps running, and an offset, which each `advance`
adds to and which is 0 at each test's start; `build`, `run` and `exec` read the system's clock directly
(§11, assumed there). The timers and the pauses the moved clock passed fire at the scheduler's turn
after the `advance`, in the order of their deadlines, and the test's actor waits at the statement for
that turn, so that the actors they woke run before it goes on, each to the wait that parks it again, and
timers of one deadline fire in the order they were set; an `advance` that would move the wall clock or
the monotonic clock past the greatest `long` less a year of 365 days, 31536000000000000 nanoseconds,
landing on that point allowed, is `overflow` at the statement, the offset left as it was and nothing
parked, while a negative `advance` is `advance-negative` on its own, so that no lower end is kept (§11,
assumed there). `advance` builds where the clock's reads are built, on Linux and on Windows, as
`instant.Now` does (§11, assumed there; §12).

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
// in milliseconds (Y10, S10, S9); a read that blocked in the kernel would wait the hour out. No call of the test gets in while the
// client waits (U17): the client tells `Sign`, which runs once the read waits, since a test's actors run on one thread, and the
// `advance` comes after the read's bound stands among the timers
actor Sign {
    mut bool reading = false

    pub void Set() {
        reading = true
    }

    pub bool Reading() => reading
}

actor Client(Sign S) {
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

        send S.Set()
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
            sign = spawn Sign()
            c = spawn Client(sign)
            send c.Run(listener.Port)
            match listener.Accept() {
                TcpStream server => {
                    while !sign.Reading() {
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
// `WSAETIMEDOUT`, 10060, which the runtime of Windows gives (section 12, at its default), at the scheduler's turn after it, in
// milliseconds (Y10, S10, S9); a read that blocked in the kernel would wait the hour out. No call of the test gets in while the client
// waits (U17): the client tells `Sign`, which runs once the read waits, since a test's actors run on one thread, and the `advance`
// comes after the read's bound stands among the timers. The value is printed before its check, so that a run where the check fails
// shows it whole
actor Sign {
    mut bool reading = false

    pub void Set() {
        reading = true
    }

    pub bool Reading() => reading
}

actor Client(Sign S) {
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

        send S.Set()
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
            sign = spawn Sign()
            c = spawn Client(sign)
            send c.Run(listener.Port)
            match listener.Accept() {
                TcpStream server => {
                    while !sign.Reading() {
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
(U17) are drawn from a generator the seed starts, as are the bytes of `SecureRandom` (H11; §12, assumed
there), and the actors ready at a turn of the one thread that runs a test's actors (U35) run in an order
that a second generator the seed starts draws, so that a run that failed replays its draws and its order
from its seed (§2, b); the variation of a restart's pause (U23) is drawn from the first generator too
(§2, assumed there). A run where no seed is given takes a new one, 8 bytes of the system's randomness,
which the command draws before the build with .NET's generator of random bytes, and never ends the built
program with `random-failed` (§2, assumed there); a refusal of that generator ends the command with
`error: seed (the system gave no random number)` on standard error and the exit code 1, as the command's
other ends have their line (§2), and the line of each failed test names it after `FAILED`, in
parentheses, so that `kurz test --seed 1234 users.kz` runs with it (§2; the parentheses assumed
there):

```text
test "adds" ... ok
test "counts" ... FAILED (seed 1234)
    check-failed "names.Count == 2 (3 == 2)" at users.kz:7
2 tests: 1 passed, 1 failed, 0 not run
```

The seed is written in decimal digits alone, from 0 to 18446744073709551615, the greatest `ulong`; any other value, an empty one or a greater one among
them, ends the command with `error: seed (<the value>)` on standard error and the exit code 1, and a run whose tests all passed names no seed (§2), a value
with leading zeros naming its number, `007` the seed 7 (§2, assumed there). `--seed` stands before the file, once, as the other options do (Y2), and the
word after it is its value, whatever it is, so that `kurz test --seed --release a.kz` ends with `error: seed (--release)` and `kurz test --seed a.kz` with
`error: seed (a.kz)`; a value it refuses ends the command before its build, and so before the start of the built program that reads `KURZ_THREADS` (U35);
and a second `--seed`, a `--seed` that is the last word of the command line, and an option after the file are errors of its usage, as a `--seed` given to
`kurz run`, `kurz build` or `kurz exec`, which take none, is an error of theirs (§2, assumed there); the command reads its words from left to right and ends
at the first that breaks a rule, with that rule's error, so that `kurz test --seed x a.kz --release` ends with `error: seed (x)` and `kurz test --seed 1
--seed x a.kz` with the usage (§2, assumed there). The draws and the order come from two generators apart, so that a draw a test adds moves no order (§2).
Each test's process (Y12) starts both from the run's seed and the test's name, so that `kurz test --seed S --filter name` replays one test alone (§13,
assumed there): a test's seed is the run's seed made exclusive-or with the 64-bit FNV-1a hash of the UTF-8 bytes
of the test's name, its value (Y1), so that a test draws the same under a seed whatever tests stand beside it and a failed test's line names the run's seed,
as proptest starts a test's generator from the 64 bits of one seed, which takes in no name (§13, assumed there); a program run with no
test named (Y12) starts them once from the run's seed. Both are xoshiro256++, started by SplitMix64 from the seed, the draws by its first four words and the
order by the four after them; the actors ready at a turn are those queued when the scheduler takes the first of them, the actors they wake queued behind
them, and each take is one of those left, at the index the word drawn for it gives, read as unsigned, modulo their count, counted from 0 at the head of the
queue, those left keeping their order in the queue, a word drawn at every take, the last one of a turn among them, and a turn ending before the test's actor
that an `advance` parked where an actor stands before it, so that the actors the moved clock woke run before the test goes on (Y10) (§2, assumed there). A
build of `kurz test` asks the system for no randomness, so that it never ends with `random-failed` (M9), and its keys and chain IDs follow from the seed its
failed lines show (§2, assumed there). A seed replays the draws and the order alone, on the build that printed it, with no promise across versions of the
compiler (§2): a test that reads the system's clock without `advance`, or waits on a file, a socket or a child process, can run otherwise under the same
seed (§2, assumed there). A run names its seed on the line of a failed test alone, so that a run that an error ends before such a line, the checker's
refusal or an error outside every test among them, names none (§2, which is the cost), but for a value for the run that fails,
whose `note:` and `help:` lines name it (Y15; §13, assumed there), and for a run of `--mutate`, whose counts name it whatever its tests gave, since another
seed can catch another mutant (§13, assumed there: Y21). A case marked `// threads: 1` runs its ready actors first in, first out under any seed (U35; §2):
the mark is the corpus runner's, as `// expect:` is, and the compiler reads no `// threads: 1`, so the runner builds such a case with that order, on Linux
and on Windows alike, and the same file run with `kurz test` by hand takes the order its seed draws (chapter 0; §2). A build for Linux or for Windows whose
count of threads is 1, `KURZ_THREADS` set to 1 or, where it is not set, a process that may use one core (U35), on Windows one whose affinity holds one
processor or whose job's CPU limit rounds up to one core (§6), takes its ready actors first in, first out under any seed too (§2; for Windows, §2 and §6),
so that on either system a seed replays the order of a run only with a count of 1, or of more, as it was in the run that printed the seed, a seed printed on
one core replaying only on one core (U35). A case of the corpus that runs its tests runs with the seed 0 (chapter 0; §2, assumed there).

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

`kurz test` starts the built program once for each test without parameters that runs, once for each row of a test with parameters that runs and once for its generated inputs where it has
them, with one start more where an input failed before the bound of the test, which runs that one alone (Y17; §13, for the one process of the inputs; the start more, assumed), and never for
a skipped test or one that `--filter`, `--only` or `--exclude` leaves out (Y18; §13, assumed there: Y18's reading, a test that is not run starts no process), at most N at a time, `--jobs N`,
N by default the number of logical CPUs the system reports, as cargo-nextest's `test-threads` and `go test -p` default to it (§13), which bounds the calls of clang that build the run's
programs too (§2), each test's standard output and standard error captured and written under its result line, on standard output, its standard output first and its standard error after it
(Y3), the lines in the order of the file (Y2); a crash that ends a test's process, a stack overflow among them, fails that test alone, with the run's seed (Y11), and what the test's actors
held closes with its process; each process runs a test's actors on one thread (U35), so that a seed still replays the order of a failed test (§13). A test's process numbers its actors
afresh, since each process has its own runtime, and starts its generators from the run's seed and the test's name, as Y11 states (Y11; §13, assumed there).
The words under the result line of a test whose process the system ended with no error line of its own, by a signal or a status, are those of `callee-crashed` with the process's
exit code, as the paragraph of the variable `KURZ_TEST` states (§13, assumed there: the reading of the build of pull request K845). The values of `--jobs N`, of `--seeds N` and `--explore N`
(Y22) and of `--limit <bytes>` (Y14) are written in decimal digits alone, as `--seed`'s is (Y11), `--jobs` and `--seeds` from 1 and `--explore` from 0 to the greatest `int`, and `--limit`
from 1 to the greatest `ulong`; any other value ends the command before its build with `error: jobs (<the value>)`, `error: seeds (<the value>)`, `error: explore (<the value>)` or `error:
limit (<the value>)` on standard error and the exit code 1, and a `--limit` with no `--allocator counted` is an error of the command's usage (§13, assumed there: the shape Y11 gives
`--seed`, §2). `--explore` can stand without a value, and a word after it that is not digits alone is none of its values (Y22), so that `error: explore (<the value>)` names a number past the
greatest `int`.

The runner names the test a process runs by the variable `KURZ_TEST` of its environment, the index of the test's block among the blocks of tests of the file, in their order, where Rust's libtest and
cargo-nextest name a test by its name on the command line, so that a test's process reads no argument, as a test reads no `args` (Y5; §13, assumed there: the variable, the reading of the build). The
value that names a test has two forms, both in decimal digits, leading zeros taken: the test's index alone, from 0 to one less than the count of those blocks, and, for the process of a row of a test
with rows (Y17), the test's index, a full stop and the row's index, `3.2`, so that a row added moves no other test's index (§13); the row's index runs from 0 to one less than the count of the test's
rows, as the test's index counts, or to that count itself where the test has generated inputs, whose process has it, and any other value, an empty one among them, and the test's index alone for a
test with parameters, ends the process before any test with `error: test-variable (<the value>)` on standard error and the exit code 1 (§13), a value that is no UTF-8 with `error: test-variable (not
unicode)` (§13, assumed there: the reading of the build). The value `values` beside the variable `KURZ_VALUES` names no test but the start that computes the values for the run *(assumed, §13: Y15)*.
The process of the generated inputs of a test has the index after its rows', `3.2` for a test with two rows and `3.0` for one with none, as if they were one row more; a test whose rows run alone
(Y17) has none, so that `3.2` is an error there *(assumed, §13: Y17)*. The program run without the variable runs every test in one process, one after another, a skipped one among them, since the
runner alone reads a skip and starts no process for it (Y18), numbering its actors on across the tests, and, where the tests ran to their end, writes the counts, with no count of tests not run,
unlike Y3's summary, an error that ends the process ending the run with no counts (§13, assumed there: the run without the variable, the reading of the build). `--jobs` stands before the file, once,
a second one being an error of the command's usage, as Y11 makes a second `--seed`, and its value is the word after it, a whole number from 1 to 2147483647 in decimal digits alone; any other value
ends the command before its build with `error: jobs (<the value>)` on standard error and the exit code 1, as Y11 reads `--seed` (§13, assumed there: the reading of the build). The result line of a
test's process is the last of its output, wherever that line starts, after output with no line feed at its end among it: an `ok` line at the end, or a `FAILED` line followed by its words alone, each
indented by four spaces, so that what the test wrote in the shape of a result line before it stays the test's own output (§13, assumed there: the reading of the build). The runner takes a pass from
an `ok` line and the exit code 0, and a failure from a `FAILED` line and the exit code 1; any other pair, an `ok` line and then another code among them, and a process that ends with no line of its
result, at an error that ends the process (U19), `allocation-failed` among them, or at a stack overflow on Windows, fails with `callee-crashed` at the line of its `test`, the runner's call of the
test having found its process ended, and the words `the test's process ended with exit code <code>`, `callee-crashed "the test's process ended with exit code 1" at users.kz:5`, what the process wrote
standing under them (Y3); the code is written in signed decimal as .NET reports it, on Linux 128 and the signal's number where a signal ended the process, on Windows an NTSTATUS, a stack overflow's
among them, as a negative number, and -1 where the process did not start, which no system reported (§13, assumed there: the error and its words, the reading of the build).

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

Case: [tests/static-first-read-in-each-test.kz](../corpus/tests/static-first-read-in-each-test.kz)
```kurz
// each test runs in a process of its own, so that a field is computed anew in each test that reads it, and never in one that does not
int Announced(int n) {
    print("computing {n}")
    return n
}

class T {
    pub static int A = Announced(1)
    pub static List<int> B = [A, A + 1]
    pub static int Never = Announced(9)
}

actor Reader {
    mut int seen = 0

    pub void Take() {
        seen = seen + T.B.Count + T.A
    }

    pub int Seen() => seen
}

test "the first test computes the field" {
    check T.A == 1
    check T.B == [1, 2]
}

test "the next test computes it anew" {
    check T.B[1] == 2
}

test "two actors read it in every order" {
    a = spawn Reader()
    b = spawn Reader()
    send a.Take()
    send b.Take()
    check a.Seen() == 3
    check b.Seen() == 3
}
```

No case: of a row's `KURZ_TEST`, since a case's header names no variable of its process's environment (chapter 0);
`TestRunnerTests` holds the values that name a row and those that end the process.

### Y13 (decided, §13) Case files under `kurz test`

`kurz test` also takes a folder of `.kz` case files whose header is the one chapter 0 gives the corpus, so that the cases of
this corpus and a user's cases of an exact output or of a compile error have one grammar and one runner, as Rust's ui tests and
trybuild do (§13). `kurz test FILE` reads the case header of a file that has one, and runs the `test` blocks of a file that has
none (§13, assumed there). A case whose header carries `// command: test` runs its
program's `test` blocks as Y2 and Y3 say of a file with no header, and the lines that run writes are the output its header
holds (chapter 0; §13, assumed there: chapter 0's meaning of that line under the command that reads it). What the paragraphs
that follow say is assumed (§13), but for `--jobs`, which is decided.

A folder that holds no `project.kz` is read as case files: each `.kz` file in it and in the folders inside it, to any depth,
no name that starts with a dot and no folder a link names among them. A file whose first line starts with `// expect:` is a
case, and a header out of its shape fails it; `// expects:`, and any other word that is `expect` with small letters after it, counts as that
first line too, and so fails the file, and a line with another word before its colon starts no header. The `test` blocks of a file with no
header run in the command's directory, one after the other, each named after its file, `test math.kz: "adds" ... ok`, which is
what `--filter` and an event read, without the quotes; a file with no header, no `test` block and no sample of documentation (Y19) fails whatever the options pick, and a folder inside it that holds `project.kz` is one program, whose tests run (F10). A
folder with no case, and a run whose options and system leave none to run, end with the exit code 1 and an error, `error: no case in the folder` for the one and `error: no case of cases runs here`, with the
name of the folder, for the other *(assumed, §13)*.

A case is named by its path from the folder, with `/` on every system, and the cases stand in the order of the code points of
those paths. Its result line is that of a test, with no seed, since a case with a header runs with the seed 0 (chapter 0), and
the words of its failure stand under it: the first line of output that differs, the exit code where it is another than the header asks for, and what stands on standard error where
the header asks for nothing there or for another error;
what a passed case wrote is not shown. A case whose `// build:` line names the other kind of build is counted as not run, with
the reason on its line and no event under `--format json`, and so is a case for another system once it is built: a build that
fails there fails the case, and a case that expects a compile error is read by its build alone, on every system:

```text
test "math/adds.kz" ... ok
test "math/product.kz" ... FAILED
    output line 2: expected "9", got "8"
test "system/fork.kz" ... not run (system: linux)
3 tests: 1 passed, 1 failed, 1 not run
```

`--filter` picks a case by a part of its path (Y18). A case with a header carries no tag, so that `--only` leaves every one out and `--exclude` none, and it keeps the seed 0 whatever `--seed`
says. `--jobs` bounds the builds and the runs together (§13), and every other option of the command holds for each build. A case has the time a test has with no `within`, 60 s (Y16), an empty
standard input and a directory of its own. The `// rules:` line may be left out, since a user's case shows no rule of this reference, and the gate `reference` still asks for it in the corpus. A
place in the header's lines names the file by the end of its path that the header writes, so that the folder the command names does not change what a case of the corpus gives. An `// allow:` line
grants nothing under the command (R7), and a case that carries one and fails says so. A `throws` case is held to the first line of its error, and to neither the text nor the trace under that line
*(assumed, §13)*.

No case: a case is a single file (chapter 0), and a folder of case files is several.

### Y14 (decided, §13) `--allocator fenced` and `--allocator counted`

Every command that builds takes `--allocator fenced` or `--allocator counted`, a variant of the runtime that the toolchain ships, as rustc's `-Zsanitizer=address` picks AddressSanitizer: a fenced build puts each block on pages of
its own that end at an inaccessible page and makes a freed block inaccessible, so that a read past a block or of a freed block ends the process with the system's signal, and a counted build gives a test the bytes allocated and not
freed, and a limit at which an allocation ends the process with `allocation-failed` (O11), under `kurz test` the test's process, which fails that test alone, with the run's seed, the error's line standing under its result line as
the test's captured standard error (Y12, Y5) (§13). That decided read narrows to what the fence sees: a block the allocator of section 3 gives on its own, outside a heap, takes pages of its own, and a block of an actor's or a
message's heap stands in that heap's pages; a fenced block of its own ends where its size rounded up to 16 bytes ends, so that its address stays a multiple of 16, and the pages of a freed one are never used again, their memory given
back to the system and their addresses left inaccessible, as the fence of the compiler's suite in C# does; so a read past a block's size within that rounding, a read before a block's start on its first page, a read past or before a
live block of a heap within that heap's pages, and a read of a freed block in a heap's page, which the allocator's pool keeps mapped, are not seen, and the cost is a page and an inaccessible page for each block, two mappings while
it lives, which bound the live blocks of a fenced test by the system's count of mappings, past which an allocation ends with `allocation-failed` (O11), and the addresses of every block kept to the process's end (§13, assumed there:
the placement and the reuse, and the narrowing). A counted build takes its limit as `--limit <bytes>` (the value: Y12) beside `--allocator
counted`, and a test reads the bytes still held with a function of `std/` (§13, assumed there). It is `Allocator.Held()`, a `long`, which counts the sizes the program asked its allocator for
and has not given back, over every actor's heap and the runtime's own blocks, a heap freed whole giving back all it holds, as Rust's `dhat` counts its live blocks, the system's pages, the memory the runtime takes from the system
with no allocator, the stacks and the allocator's own words not counted; a build keeps one count for all its threads (§13), and in a build that is not counted the call ends the program with the exit code 1 and an error that names
the option, `error: thrown at app.kz:3` with the text `Allocator.Held() reads the count of a build with --allocator counted, and this build has none`, as `dhat` panics where no profiler runs, since two reads of 0 would compare equal
*(assumed, §13: the name, what counts as held and the end)*. A request that reaches the limit exactly is given, one past it is refused, a block that grows is held to the limit by its growth alone, on every
system, as `dhat` counts a `realloc`, a counted build with no `--limit` has no limit, and another word after `--allocator` ends the command before its build with `error: allocator (<the word>)` on standard error and the exit code 1,
as Y12 has it of `--limit` *(assumed, §13)*. `kurz runtime-ir`, which builds no program, takes neither option *(assumed, §13: the reading of which commands build)*.

No case: a case's header names no option of its command (chapter 0).

### Y15 (decided, §13) A value for the run

A value at the top level of a file that is marked for the run, `per run Config config = Load()` (Y27), is computed once, before the first test, and every
test reads it, where Y5 has a test read no other variable of the top-level code; its type is an immutable `data` type, so that tests share a value and never
a state, as xUnit's class fixtures and ExUnit's `setup_all` share one (§13). The runner's process computes it and hands it to each test's process (Y12) as
bytes, in a layout the build defines, each test reading its own copy, as nextest's setup scripts hand their output to every test's process, and a type that
holds something with an identity, an actor or an open file, which cannot cross, is refused at compile time (§13). A value for the run of a `data` type that
is not immutable is the compile error `per-run-mutable` (§13, assumed there). One of a type that is immutable but
holds an identity is `per-run-identity` (§13, assumed there). A value for the run of a type that is no `data` type, `int` and `string` among them, is
refused at compile time, `type-mismatch` (§13, assumed there), and a type that is both no `data` type and not immutable, a class among them, gets that
refusal alone, `per-run-mutable` being the error of a `data` type that is not immutable (§13, assumed there: a default, and
for a type that is both, a reading). The
runner computes the values in a start of the built program of its own, before the first test's, which runs the code of every value for the run, writes their
bytes and runs no test, as nextest runs its setup scripts, commands of their own, before the tests ("Nextest supports running setup scripts before tests are
run", its documentation); the cost is one more start of the program for each run (§13).
That start is a process of the runner, which computes the values and hands their bytes to `kurz test`, which hands them to each test's
process (§13, assumed there: how that process is made). Where the code of a value for the run ends by a crash or an error, no
test runs: the run writes that error's line on standard error and ends with the exit code 1, as nextest ends the whole run when a setup script exits with a
code other than 0; the values of a program's files are computed in the order of its files (Y2) and, in a file, in the order of their declarations, each
reading those before it (§13, assumed there: a default); a value that reads one
declared after it, in its file or in a file after its own, gets `unknown-name` (§13, assumed there).

The words `per run` and the start of the declaration stand on one line, each word being a name elsewhere. The declaration writes its type or
leaves it out, as a variable's does; one with `mut` or with no value, any other statement after `per run`, and a value for the run inside a
declaration or a block are `syntax` at the line of its `per`. The tests of every file of the program read it, in their bodies and in the values of
their rows (Y17), and so does a value declared after it; the program's top-level code, a function and a value declared before it, in its file or a
file before its own, get `unknown-name`, as a value that reads an ordinary variable of the top-level code does. A failure case that a value's
expression does not handle is `unlisted-case`, as in top-level code (O9), and an arm that ends in `throw` is a value that fails. A second value of
one name in the program, in one file or in two, is `redeclared`, as a variable's is (V9), an assignment to it in a test `assign-immutable` (V8), a
declaration of its name in a test or a function `redeclared`, and a value that no test and no value after it reads `unused-variable` (V5). A type
that is no `data` type, `Config?`, a list and a union among them, is `type-mismatch`; a `data` type is not immutable where a value of it reaches
an instance of a class with a `mut` field, through a list, a map, a union's case, a derived type or a class's field; and one that is immutable and
holds an actor's reference, an open file, an instance of another class, a function value, an interface's value or a raw pointer is
`per-run-identity`. Every command checks a value for the run, and `kurz test` alone computes it, where a test it picks runs. All of the values
together have 60 s, as a test has (Y16), and start from the run's seed (Y11). What that start prints goes to standard error, both streams, so that
standard output holds the results alone. The bytes stand in a file of the run's own build directory that the account alone reads, which the
variable `KURZ_VALUES` of a test's process names and which goes with the run; the start has that variable too, with `KURZ_TEST=values`, which
without it, or in a program with no value for the run, is refused as any other value (Y12). A process whose file is missing or cut short ends with
`error: test-values (<the system's number>)` or `error: test-values (cut short)`, one whose `KURZ_VALUES` is no UTF-8 with `error: values-variable
(not unicode)`, each with the exit code 1, and a program started with no `KURZ_VALUES` computes the values itself, before its first test. A value
that fails writes the lines of its error as `kurz run` writes them, a start that ends with no error of its own `callee-crashed "the process of the
values for the run ended with exit code 3"`, and one past its time `call-timeout "timed out after 1min"`, each of the two at the line of the value
that was running; then the lines ``  note: the value for the run `config` failed, so no test ran (seed 7)`` and ``  help: `kurz test --seed 7
app.kz` computes it with the same seed``, which repeats the options of the build too, `--release`, `--cpu`, `--allocator` and `--limit`, since a
failure can need them, and on standard output the counts with every test not run, or the `summary` event with the result `failed` (Y18). A start
that cannot write its file ends with `error: test-values (<the system's number>)`, and since no value failed, its `note:` line names the directory
of the file in place of a value, and no seed. In a folder of case files (Y13) each program computes its own values, and one that fails fails its
file, whose tests do not run, and no other file: the block of the file, on standard output, holds the lines of the failure, whose note says `so no
test of the file ran`, with what the start printed before them, as a failed test's block holds its output, and the counts have the file as one
failed and each of its tests as not run. A case marked `// command: test` whose values fail shows those lines in its block too, and what the start
of one whose values are computed printed is written nowhere, since no line of a header names it *(assumed, §13)*.

Case: [tests/run-value.kz](../corpus/tests/run-value.kz)
```kurz
// one start of the program computes the values before the first test, a value reads those declared before it, and each test reads a copy of its own
data Config(string Host, List<int> Ports)

Config Load(int first) {
    mut ports = List<int>()
    for i in 0..<2 {
        ports.Add(first + i)
    }

    return Config("host-{first}", ports)
}

per run Config config = Load(7010)
per run next = Config("next to {config.Host}", [config.Ports[1] + 1])

test "the port" {
    check next == Config("next to host-7010", [7012])
}

test "a copy" {
    mut ports = config.Ports
    ports.Add(1)
    check ports.Count == 3 && config.Ports.Count == 2
}
```

Case: [tests/run-value-in-function.kz](../corpus/tests/run-value-in-function.kz)
```kurz
// a function that a program calls outside a test has no value for the run, so it takes the value as an argument
data Config(int Port)

int Port() => config.Port

per run Config config = Config(80)

test "reads" {
    check Port() == config.Port
}
```

Case: [tests/run-value-mutable.kz](../corpus/tests/run-value-mutable.kz)
```kurz
// the list holds instances that a test could change, and tests share a value for the run and never a state
class Counter() {
    pub mut int Seen = 0
}

data Counters(List<Counter> All)

per run Counters counters = Counters([Counter()])

test "reads" {
    check counters.All.Count == 1
}
```

Case: [tests/run-value-identity.kz](../corpus/tests/run-value-identity.kz)
```kurz
// the function is immutable, and no bytes carry it to a test's process
data Rule(string Name, (int) => bool Holds)

per run Rule rule = Rule("port", (int n) => n > 0 && n < 65536)

test "reads" {
    check rule.Holds(80)
}
```

### Y16 (decided, §13) A test's bound of time

A test runs within 60 s of real time, and one past it fails with the run's seed (Y11) and the words `timed out after 1min`; a test sets a bound of its own, of real
time too, in the form of `within` (U40), which an `advance` (Y10) does not pass, since the runner that ends the process at it reads no clock of the test's runtime
(§13, assumed there: a test's own bound read in the place of its default of real time), `test "x" within 10min { ... }`, before or after its tags and its skip, in any
order (Y27); at the bound the runner ends the test's process (Y12), so that a wait the runtime does not own, a call on a file or a `raw` call of a C function that
blocks, is cut too (§13). A test past its bound fails with `call-timeout`, the error a call past the deadline of a `within` block raises (U38), at the line of its
`test` (§13, assumed there). The words under the result
line of a test past its bound (Y3) are that error's log line, `call-timeout "timed out after 1min" at users.kz:5`, as a crash's words stand there, the bound written
as a program writes a duration (A12), so that `within 120s` gives `timed out after 2min` (§13, assumed there: one line that holds the error's id and those words,
and the form of the bound, the reading of the build). A test's own bound is read from the build, which `kurz test` reads before it starts the test's process
(Y12), as a number literal alone, as the paragraph of the bound a test writes states (§13, assumed there: a default, a constant
as T25 reads one, narrowed to the literal alone the build reads). A seed replays the order of a test's actors and its draws and not
the time of the system, so that a test past its bound of real time can pass when its seed runs it again, and a test near its bound can pass or fail with the load
the other processes of `--jobs` put on the system: a cost of a bound of real time (§13, assumed there: that bound read with the processes and the seeds).

The bound a test writes is a number literal of a duration, its sign included, as a declaration's clause takes its bound (U41), so
that the runner reads it from the build: another expression there is `syntax` alone, with no error of its type, a `duration?`
variable's `nullable-unchecked` among them, a number of another type `type-mismatch`, and a duration of 0 ns or less
`bound-not-positive`, each at the line of the bound (§13, assumed there: a literal alone, the reading of the build). At the bound
the runner ends the test's process with every process it started, on Linux its process group and on Windows its job object, ended
whole, as cargo-nextest ends a test's, so that a process whose parent ended before the bound is ended too where the group or the job
holds it, which a process outside them by their two limits is not, and what the process wrote before its end stands under the test's
result line (Y3), except where a process outside the job holds the output on Windows, where that output is lost, as the two limits
state (§13, assumed there: the reading of the build, and the mechanism). The group and the job have two limits:
a process that left the group, by `setsid` or `setpgid` on Linux, and one the program started before the program joined its job on
Windows, are not reached at the bound and outlive the test as orphans, but on Linux one that holds the test's output, which the
runner finds among the holders of the output's pipes and ends; the cost of a group or a job that a process can be outside of is that
such a process outlives the test, and that on Windows one that holds the test's output holds the runner's read of it to the bound,
the output lost: where the test's process ended within its bound, the test fails with `callee-crashed` at its line, its words naming
the exit code -1, with no line of its output under it but the runner's line that names the program, says that it ended and that an
orphan holds its output, and that no process that holds it was found, since the runner looks for such a process on Linux alone, and
where it did not end within its bound, the test fails as a test past its bound does (Y16) (§13, assumed there: the reading of the
build, read from its code and not run on Windows).

Case: [tests/test-bound-without-deadline.kz](../corpus/tests/test-bound-without-deadline.kz)
```kurz
// a block `without deadline` lifts the limit of a caller and of a `within`, and not a test's own: the runner ends the test's process
test "waits" within 1s {
    without deadline {
        Environment.Sleep(1min)
    }
}

test "adds" {
    check 1 + 1 == 2
}
```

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

### Y17 (decided, §13) Rows and generated inputs of a test with parameters

A test with parameters takes rows written by hand after its parameters, `test "adds" (int a, int b) rows (1, 2),
(0, 0) { ... }`, each row a result line of its own, run before the generated inputs, and a generated input that
fails is printed as a row to paste into the source (§13). A row's result line is the test's name and the row's
values, `test "adds" (1, 2) ... ok`, and `rows` is a word only where its form stands (Y27; §13, assumed
there), and right after `tags`, where it ends the list as the other words of a
test do (Y27; §13), and after a comma, where it ends the list too, the comma left with no name after it, `syntax`
(Y27; §13, assumed there). Each row counts as a test in the summary (Y3) and runs in a
process of its own (Y12) within the test's bound (Y16), each row with the whole bound, and the generated inputs
run after the rows as one test more, so that a row that ends its process fails that row alone and leaves the rows
after it checked, at the cost of a start of the program for each row (§13,
as xUnit's rows and rstest's cases are tests of their own, the cost against
a `for` over rows).

The parameters stand right after the test's name, in parentheses, as a function's do (F1), and `rows` with its rows among the
other words after them, in any order, once (Y27). A line may end after the comma between two rows, and the block opens on the
line where the last row or word ends (C1) *(assumed, §13: the order and the lines)*.

A row is the arguments of the test, checked as a call's are: a value is any expression, as in rstest's `#[case]`, a call of a
function of the file and a list among them, where xUnit's `[InlineData]` takes constants alone; it may be named, `(b: 2, a: 1)`, a
parameter with a default may be left out (D11), a wrong count is `argument-mismatch` and a wrong type `type-mismatch`, each at the
line where its row starts or its value stands. A value reads no variable of the top-level code, as the test's body reads none
(F16), and a failure case it can give is handled in the row (O3). It is evaluated in the row's process, so that a crash in one
fails that row alone. A parameter is not `mut` and not `move`, `syntax` at its line, since a row gives a value and no variable
*(assumed, §13)*.

The result line shows the row as the source writes it, on one line, as the text of a failed `check` is (F10), and a line break
inside a `"""` block as `\n`; two equal rows both run. A row has the bound, the tags, the skip and the seed (Y11) of its test,
and its words name the test's line where they name no other. A skipped test with rows writes the line of a skipped test for each
row, `test "adds" (1, 2) ... skipped (<reason>)`. `--filter` reads the test's name alone (Y18), so that it picks a test with every
row, and the `name` of a row's event is the name, a space and the row, `adds (1, 2)` *(assumed, §13)*.

`rows` in a test without parameters is `syntax` at its line, and so is `rows`, or a comma after a row, with no row after it, at
the line of that word or comma; empty parentheses after the name are a test without parameters *(assumed, §13: the lines, and the
empty parentheses)*.

A test with parameters runs on inputs that `kurz test` makes, after its rows where it has `rows` and on these inputs alone where it has none, many
per run, and a failure is made smaller and printed with its seed (§13, as FsCheck and proptest run them; nothing prints
`proved`, since no build tries to prove a test). These two tests, `adds` of `tests/test-inputs.kz` and `reverse` of
`tests/test-inputs-smallest.kz` (the cases below) in one file, with an error in `Reversed`,

```text
List<int> Reversed(List<int> xs) {
    mut ys = List<int>()
    mut i = xs.Count - 1
    while i > 0 {
        ys.Add(xs[i])
        i = i - 1
    }

    return ys
}

test "adds" (int a, int b) rows (1, 2) {
    check a +% b == b +% a
}

test "reverse" (List<int> xs) {
    check Reversed(xs).Count == xs.Count
}
```

write under `kurz test --seed 1234 users.kz`

```text
test "adds" (1, 2) ... ok
test "adds" ... ok (100 inputs)
test "reverse" ... FAILED (seed 1234)
    check-failed "Reversed(xs).Count == xs.Count (0 == 1)" at users.kz:17
    input: ([0]), the smallest found, at input 2 of 100
    help: add `rows ([0])` to the test
    help: `kurz test --seed 1234 --filter "reverse" users.kz` repeats this run
3 tests: 2 passed, 1 failed, 0 not run
```

The count of the inputs, the one process and the one bound they share with the search for a smaller one, and what `--explore` and `--mutate` do
with them are decided (§13). What else this paragraph and the ones to the end of the rule's text say of generated inputs is *(assumed)* (§13,
assumed there), and what the record does not hold is marked as the reading of the build. A run takes 100 inputs of each such
test, and `--inputs N` another count, from 1 to 1000000000 in decimal digits; any other value ends the command before the build with `error:
inputs (<the value>)` and the exit code 1 *(assumed: the reading of the build, for the greatest)*. The inputs of a test are one test of the
summary, whose result line has the test's name and the count, and they run where a row failed too. The first input that fails ends them. The seed
gives every input (Y11), from the test's own start and by a generator apart from those of the run, so that an input moves no draw of the program
*(assumed: the reading of the build, for that generator)*.

**The types.** A number of any type, `bool`, `char`, `string`, `duration` and an enum have a generator, and so have a list, a map, a nullable type, a union and a `data` type of types that
have one. In a test without rows a parameter of any other type, a class, an actor, an interface and a function type among them, is `no-generator` at the line of the test in every command,
one error for each such parameter, which names the type and the one inside it that has none and says to give the test rows or to make the value in the test. A `closed` type is one too, a
type that holds another of its own in every value, and an enum with no case *(assumed: the reading of the build, for these three)*; `flags`, a point in time and a `longduration` have no
generator (§13), and a `Secret` has none *(assumed: the reading of the build)*. A parameter of a `data` type that others derive from gets values of that type alone *(assumed: the reading
of the build)*.

**Rows alone.** A test whose rows give every value runs them where the type of a parameter has no generator, and its result says that no inputs were generated (§13):
it compiles in every command, and a line stands in place of the one of its inputs, which names the type of the first such parameter, or the one inside it that has
none:

```text
test "total" (Cart(2), 3) ... ok
test "total" (Cart(0), 0) ... ok
test "total" ... no inputs (`Cart` has no generator)
3 tests: 2 passed, 0 failed, 1 not run
```

No process starts for that line. It counts as one test not run and leaves the exit code as it is, with `--allow-skips` and without. Its event
under `--format json` has the result `skipped`, `ms` 0, the words after the `...` as its `output`, and `inputs` 0, which the event of a test that
writes `skip` does not have. `--filter`, the tags, `--changed` and `--watch` pick it with the rows of its test, and a watch takes it as settled once its line stands; under
`--seeds` and `--explore` it stands once and names no count; `--schedule` leaves it out, as it does every test's inputs; `--mutate` holds a mutant to the
rows; a folder of case files names its file (Y13); a test that writes `skip` has the line of its skip there; and a program run by hand runs the
rows and writes nothing of inputs *(assumed: the reading of the build, for the words of the line, the count and this paragraph)*.

**The inputs.** The first input holds the simplest value of every type, 0, `false`, `'a'`, `""`, `[]`, `null`, the first value of an enum and the simplest case of a union: `null` where it has that, or else its first case that can hold no value of the union, or else, where each can, the
first of those that take the fewest values of `data` types one inside another, so that the simplest value of `union Expr(Add, Num)` is a `Num`; and the ones after it the edges of the types: 1, -1, the smallest and the largest number, and for a `float` and a `double` the infinities, the
smallest above 0, the negative zero and the value that is no number. The rest is drawn, small values more often than large ones. An input is made by at most 4096 draws, one or a few for each number and each character and one for each choice, of a case or of one item more; past them,
and inside more than six values of types that hold themselves, one inside another, every value is the simplest, so that each input ends; behind the edges a list, a map and a string go on with one item more seven times in eight, in an early input as in a late one (§13), and once in two
inside a value of a type that holds itself *(assumed: the reading of the build)*. The inputs of a test run in one process, each in an actor of its own, which starts with the draws, the clock and the caches as the first had them; what the program holds outside its actors, a `static` or
a file, stays for the inputs after. Under `kurz test` an input whose values crash while they are made, as those of a `data` type that refuses them in a contract, is no input, and another is drawn, while in a program run by hand that crash fails the test. Once ten times the count asked
crashed so, no more are drawn, and a test that ran on some passes with their number, fewer than were asked, `ok (7 inputs)`; one that ran on none fails with `no input was made for the test: each of 1000 crashed while its values were made, the last with` and the words of that crash
(§13; the words, the reading of the build, *(assumed)*). A test leaves out an input that it is not for with an `if` in its block.

**The smallest.** At most 1000 smaller inputs run, and one counts where it fails with the same error at the same place: a number goes
towards 0, a list, a map and a string lose items, an enum goes to its first value and a union to its simplest case. A `float` and a `double` go
through the whole numbers first, so that `2.0` is smaller than `1.5`, and a character, one in a string among them, goes towards `a`: the small
letters, then the capitals, the digits, the signs and the controls of ASCII, then every other *(assumed: the reading of the build)*. The test's bound of time (Y16) holds the inputs and
these together, and where it ends the search for a smaller one, the smallest found stands. An input that ended the process, one that met
the bound and one that was a `deadlock` are shown as they were drawn, without the words `the smallest found`. The input that failed then runs
alone in a process of its own, with a bound of its own, and what this run wrote stands in the block, while what the other inputs wrote is left
out; where it passes alone, a `note:` in place of the row says that something outside the input decided it, such as a `static` or a file that an
input before it left, or the time. An input that met the bound does not run again, which could take the bound once more, and nothing that it or
another input wrote stands in its block. Where the process ended or met the bound while the values of an input were being made, the block has no
row and no `help:` line and says `the values of input 5 of 100 were being made`, and where the process ended, what it wrote on standard error, the words of its end among
them *(assumed: the reading
of the build, for the process of the shown run, the input past the bound and the values being made)*.

**The row.** The `help:` line gives the input as `rows (...)` for a test without rows, and else as one row more, in source that compiles: a value has the conversion its parameter
needs, `sbyte(-128)`, and a `decimal` its suffix, `1.5m`; an infinity is `1.0 / 0.0` and the value that is no number `0.0 / 0.0`, which have no name; and a map with entries, and a
list whose literal could be another case of its union, is a function that is called where it stands, on lines of its own (§13; the conversion, the suffix and the list, the reading
of the build, *(assumed)*), as in the lines of the test `ages` of `tests/test-inputs-smallest.kz`:

```text
    input: ((() => { mut v1 = Map<string, sbyte>() v1[""] = 0 return v1 })(), 2.0), the smallest found, at input 5 of 100
    help: add `rows ((() => {
    mut v1 = Map<string, sbyte>()
    v1[""] = 0
    return v1
    })(), 2.0)` to the test
```

**Beside the other options.** `--seeds N` gives each seed inputs of its own, `ok (3 seeds of 100 inputs)` (§13), and `--explore` runs the inputs once, in the plain order, and a `note:` says so (Y22); `--schedule`
picks a test's rows and never its inputs *(assumed: the reading of the build)*; `--mutate` runs the inputs and makes none smaller (Y21). `check snapshot(value)` in a test with parameters is `snapshot-outside` (Y20).
Under `--format json` the event of a test's inputs ends with two fields more, `inputs`, their count or the number of the one that failed, and `input`, that one as a row, which the event leaves out where none failed
and where the values of one were being made *(assumed: the reading of the build)*. The runner says what the process does in the variable `KURZ_INPUTS`, with the path of a file for what it finds, and a process that
cannot read it ends with `error: inputs-variable (<the value>)`, one that cannot write the file with `error: test-inputs (<the system's number>)`, both with the exit code 1; a program run without it, by hand, runs
the inputs of a test one after the other in the test's actor, up to the first that fails, and makes none smaller *(assumed: the reading of the build, for the variable, the errors and the run by hand)*.

`InputsTests` holds the inputs, `ParserTests`, `CheckerTests`, `TestRunnerTests` and `CaseRunnerTests` hold the rows, and `SelfHostTests` holds what the
compiler written in Kurz does with both to what this compiler does.

Case: [tests/test-inputs.kz](../corpus/tests/test-inputs.kz)
```kurz
// a test with parameters runs on 100 inputs after its rows, each in an actor of its own; what the inputs print is left out, and an input
// whose values crash while they are made, here an odd number, is none
enum Color { Red, Green }

data Point(int X, long Y)

data Tree(int Value, List<Tree> Kids)

data Even(int N) {
    pub int Half = Halved(N)
}

int Halved(int n) {
    check n % 2 == 0
    return n / 2
}

test "adds" (int a, int b) rows (1, 2) {
    check a +% b == b +% a
}

test "every type" (sbyte a, byte b, short c, ushort d, uint e, ulong f, float g, decimal h, bool i, char j, duration k, Color l,
    Map<string, double> m, Point? n, List<Tree> o, int | string p) {
    print("{a} {b} {c} {d} {e} {f} {g} {h} {i} {j} {k} {l} {m} {n} {o} {p}")
}

test "an even number" (Even even) {
    check even.Half +% even.Half == even.N
}
```

Case: [tests/test-inputs-smallest.kz](../corpus/tests/test-inputs-smallest.kz)

Case: [tests/test-rows-alone.kz](../corpus/tests/test-rows-alone.kz)
```kurz
// rows that give every value run where no input is made for a class; the line after them says so, counts as one test not run and leaves
// the exit code at 0
class Cart(int items) {
    pub int Items() => items
}

test "total" (Cart cart, int most) rows (Cart(2), 3), (Cart(0), 0) {
    check cart.Items() <= most
}
```

Case: [tests/test-rows-no-parameters.kz](../corpus/tests/test-rows-no-parameters.kz)
```kurz
// a row gives each parameter a value, and empty parentheses list none
test "the clock runs" () rows (), () {
    check 1 + 1 == 2
}
```

Case: [tests/test-no-generator.kz](../corpus/tests/test-no-generator.kz)
```kurz
// no input is made for a class, which only its constructor can make, nor for a type that holds one
class Cart(int items) {
    pub int Items() => items
}

test "a cart holds its items" (List<Cart> carts) {
    check carts.Count >= 0
}
```

### Y18 (decided, §13) `--filter`, `--format json`, tags and `skip`

`kurz test --filter rename users.kz` runs the tests whose names hold the part `rename`, and its summary counts the tests it left out as not run, `3 tests: 1 passed, 0 failed, 2 not run`
(Y3), a filter that matches no test ending the command as a program with no test ends it (Y4); `--format json` writes one object for each test and one for the summary, in a schema whose
fields this rule states; a test carries tags, which `--only` and `--exclude` pick; and a form `skip "reason"` counts a test as not run and fails the run where `--allow-skips` is not
given, as ExUnit's tags and xUnit's `Skip` do (§13, against the filter and the format alone); the result line of a test a `skip` holds stands in Y3. Tags and a
skip are words after the test's name and before its block, in any order (Y27), `test "x" tags slow, net skip "why" within 10min { ... }` (Y27; §13). A filter that picks no test fails the
run so, as nextest's `--no-tests=fail` does, a summary writes its count of tests not run where it is 0 too (Y3), and `--format json` writes each object on a line of its own, an event,
with the fields `type`, `name`, `result`, `ms`, `seed` and `output`, as `go test -json` streams its events (§13, assumed there). An event's
`type` is `test` for each test that ran or was skipped, in the order of the file, and `summary` for the one event after them, and its `result` is `passed`, `failed` or `skipped`; a
skipped test's `output` is its reason and its `ms` 0, and a test left out writes no event (§13); the event of a test that runs its rows alone is in Y17. Under `--mutate` an event of the
type `mutant` stands for each mutant in place of the tests' events, with results of its own (§13, assumed there: Y21). `--format json`
writes an object for each test that ran or was skipped and none for a test left out, and a filter that matches no test ends the command with Y4's
exit code and the line of its own that this rule gives, not with Y4's words *(assumed)*.

The filter is a part of the value of a test's name (Y1), compared character by character in its case, and of the name alone; `--only` and `--exclude` may each be given more than
once, each the union of its tags; and a test runs where it carries a tag of `--only`, where that option is given, and none of `--exclude`, and its name holds the filter
*(assumed)*. A run whose filter or tags leave every test out, or that names a tag no test of the file carries, ends once the source is
compiled, whose table of tests it reads, and before clang builds anything, with one line on standard error and the exit code 1, `error: no test matches the filter (<part>)`,
`error: no test matches the tags (--only <tag> --exclude <tag>)`, each tag right after its own option, an option given twice written twice, `(--only fast --only net)`, the tags
of `--only` first, each in the order given, and no word for an option not given, `error: no test matches the tags (--exclude nosuch)`, or `error: no test matches the filter
(<part>) and the tags (...)` where both are given, and a file with no test keeps Y4's words *(assumed, a tag nobody wrote among them, of `--only` or of `--exclude`; the words of the tags and of both, the reading of the build)*.
The line names every tag given, those that pick a test too, where one of them is a
tag no test carries, and the filter where both are given, though it picks a test: `--only fast --exclude nosuch` writes `error: no test matches the tags (--only fast --exclude
nosuch)` where a test carries `fast`, and `--filter adds --exclude nosuch` writes `error: no test matches the filter (adds) and the tags (--exclude nosuch)` where a test's name
holds `adds` *(assumed: the reading of the build)*. A skipped test does not run, and its line and the exit code stand in Y3 *(assumed: issue
K833)*. Of the events, the summary's `name` is the file as the command line gave it, its `ms` the milliseconds of the
run of the tests, from the moment the runner starts its clock, once clang built the program and before it starts any test's process, to after the last test's line is written,
cut to a whole number as a test's is, its `seed` the run's seed, its `result` `passed` where the exit code is 0, else `failed`, and its `output` the summary line without its
line feed; a test's `name` is the value of its name, a row's with a space and the row after it (Y17, assumed there), its `seed` the run's seed, and the `output` of a test that
ran, passed or failed, the words and the lines its text form writes under its line, unindented, each ended by a line feed; a test's `ms` is the milliseconds from the start of
its process to its end, cut to a whole number; bytes of a test's output that are no UTF-8 are read as U+FFFD, as Rust's `from_utf8_lossy` reads them; and a string writes `"` as
`\"`, `\` as `\\`, U+0008 as `\b`, U+0009 as `\t`, U+000A as `\n`, U+000C as `\f` and U+000D as `\r`, every other control character, U+0000 to U+001F and U+007F to U+009F, as
`\u` and four upper-case hexadecimal digits, and every other character as it is, U+2028 and a character past the first plane among them *(assumed: the reading
of the build, pull request
K859)*. `seed` is a string of its decimal digits, `"seed":"14451782620453091832"`, since RFC 8259 (section 6) names integers
beyond 2^53 as not interoperable, JavaScript's `JSON.parse` rounds such a seed, and a seed is given back to `--seed` *(assumed: the default of pull request K859, in its
description, for RFC 8259 section 6)*. `--format text` is the form without the option, and another value ends the command before its build with `error: format (<the value>)` on
standard error and the exit code 1, as Y11 reads `--seed`; every option stands before the file, and `--filter` or `--format` given twice, `--allow-skips` given twice, or an
option with no value, writes the usage on standard error and exits with 1 (§13, assumed there: the refusal of a format's value and of an option with no value; the usage of an option given twice, the reading of the build).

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

A comment of documentation, `///`, holds fenced code blocks that `kurz test` builds and runs, each block a test whose `check`s hold, and a block marked `error <id>` must not compile, its build
failing with the compile error of that id, so that a block that builds fails it, as rustdoc and ExUnit's doctests run their samples and rustdoc's `compile_fail,E0308` names its code (§13). A fenced
block with no mark of a language, or marked `kurz`, is built and run, and one marked with another language is neither, as rustdoc builds a block with no language and leaves one marked `text` (§13,
assumed there: rustdoc's documentation tests), but a block whose first word is a misspelt `kurz` fails the run, which names its line and the word to write (§13): `kurz` in another case of its
letters, `kz` in any case, and one letter wrong, changed, missing, added, or two neighbours swapped (§13, assumed there: which spellings); `error <id>`, alone or after `kurz`, is a mark of the
block's outcome and no language, and such a block is built, as rustdoc reads `compile_fail` beside `rust` (§13, assumed there); the name of a
block's result line, what a block sees of the file it documents, and what else the paragraphs that follow say are assumed (§13).

A comment of documentation is the lines that follow one another whose first text is `///`; `////` starts an ordinary comment, and a `///`
after code on its line, or inside a string, holds no block. Its text is what follows the `///`, one space dropped, and its blocks are fenced
as in CommonMark, a line of three or more backticks or tildes up to a line of at least as many of the same, at any indentation, so that a block
inside an item of a list is one; a fence behind the `>` of a quote is none. A block that no line of its comment closes fails, where CommonMark
ends it with the comment: a line without `///` inside a block cuts it in two, and its checks after that line would not run. The
words of a fence's mark stand apart by spaces, tabs or commas, and a mark whose first word is `kurz` or `error` and that is not `kurz`, `error <id>` or
`kurz error <id>` fails its block *(assumed, §13)*.

A block is a test named after the function, the type or the member whose declaration follows its comment, and the line of its opening fence,
`"line 7"` alone where no declaration follows. In a program of several files, where a test's name stands alone, and in a folder of case files,
as before a test's there (Y13), its file stands before the name. The blocks come after the tests, in the order of the files and their lines, and count as tests, so that a
file with a block and no `test` is no program with no test (Y4):

```text
test "adds" ... ok
test "Add (line 3)" ... ok
test "Point.Sum (line 22)" ... FAILED (seed 5)
    check-failed "Point(1, 2).Sum() == 4 (3 == 4)" at math.kz:23
3 tests: 2 passed, 1 failed, 0 not run
```

Each block is built as a program of its own, the declarations of the program and those of the block, whose other statements are the body
of its one test. It sees what a test of its file sees but a value for the run (Y15), which is `unknown-name` there, and the program's
`test` blocks are not in it; a `test` or a `per run` in a block is `syntax`. A block whose build fails is a failed test, with
the errors under its line at the lines of its file, and the other tests run. A block marked `error <id>` passes where its build gives an error
and each one has that id, and is not run. `--filter` reads the name (Y18), a block has no tag, the bound of a test that writes none (Y16) and the seed
its name gives (Y11), `--jobs` bounds the builds and the runs together (Y12), the milliseconds of its event count its build and its run, every option of a build holds for the build of each block, and
`--warnings-as-errors` fails a block for a lint on its own lines, which no line names without that option. A file with a case header is held to its header, and its blocks are not
run (Y13). No other command reads a block *(assumed, §13)*.

No case: a case with a header runs no block; `DocSampleTests` holds the paragraphs.

### Y20 (decided, §13) `check snapshot(value)` and `--accept`

`check snapshot(value)` holds a value's text to a copy a reviewer accepted: a small value's text stands in the test's source and a large
one's in a `.snap` file beside it, and `kurz test --accept` writes the new text after its diff, as Rust's insta keeps both and C#'s Verify
keeps files (§13). `check snapshot(...)` stands where `advance` does (Y10), among a `test` block's own statements, and elsewhere, in a
sample of documentation (Y19), in a test with parameters (Y17), whose rows and inputs would share one stored text, and in a keyword's body
among them, it is the compile error `snapshot-outside`; a second argument that is no string literal, or one with a hole, is
`snapshot-literal`, since no command could write it anew *(assumed, §13: where the form stands and both ids)*. A snapshot holds the value's
text as `print` writes it (A4); a text with a line feed is a large one and goes to `snapshots/<file>.<test>.snap`, in a folder `snapshots`
beside the test's source, and a text with none is a small one, whatever its length, and stands inline as a second argument that `--accept`
writes, `check snapshot(value, "text")`, as insta's inline snapshots do, and `snapshot` is a word only where its form stands (Y27; §13,
assumed there). A `check snapshot` with no stored text fails, and `kurz test --accept` stores
its text (§13, assumed there: as insta's first run of an assertion fails). `check snapshot(...)` with one argument or two is the form where
the call is the whole operand of `check`, whatever a file declares, and a function named `snapshot` is a call everywhere else (§13, assumed
there: a default).

The build puts the stored texts into the test program, and a check compares with the text there (§13). A difference
crashes the test as a failed `check` does (Y6), with the words `snapshot(total): the text differs`, or
`snapshot(total): no stored text`. A carriage return before a line feed is read as none on both sides, since version
control may turn line ends, and a `.snap` file is the text and one line feed. Under the result line stand the stored
and the new text as string literals, or for a text with a line feed its file and the lines that differ, `-` before a
stored one and `+` before a new one, with three lines around each change, and the command that stores the new text
*(assumed, §13, but for what stands there as decided)*:

```text
test "adds" ... FAILED (seed 1234)
    check-failed "snapshot(total): the text differs" at users.kz:12
    stored: "41"
    new:    "42"
    help: `kurz test --seed 1234 --accept users.kz` stores the new text
```

A character a terminal does not show, a tab and every space but U+0020 among them, or that turns the direction of the
text, is shown as its escape (L16) and a backslash as two, and spaces at a line's end as `·` *(assumed, §13)*. The command
holds the options `--release`, `--cpu`, `--allocator` and `--limit` of the run, and quotes a path that a shell would cut
*(assumed, §13)*.

Under `--accept` a snapshot that differs passes, its texts shown under `snapshot accepted at users.kz:12`, and after
the last test of the run, of a folder after its last file, the run writes the new texts, says how many on standard
error, `2 snapshots written (seed 1234)`, and ends with 0 where nothing failed. No text of a test that fails is
stored, and a check that a loop reaches with two texts fails its test. A text whose size changed takes the other
place, and the old one goes, the second argument or the file, which a `note:` line says. A source or a stored text
that changed while the tests ran is neither written over nor removed, and a file whose text no run showed, since it
is no UTF-8 or no check read it, is not written over. Each text that is not stored is an `error:` line of its own, and
the exit code is 1. `--accept` where the environment holds a `CI` that is not empty ends
the command before its build with `error: accept (CI is set)`, and a case file with a header (Y13) is compared and
not written to *(assumed, §13, every sentence of this paragraph)*.

The file of a snapshot is named by its test's file and its test, `snapshots/users.adds.snap`, each character of the two
but a letter or a digit of any script, a space, `-` and `_` written as `%XX` of its UTF-8 bytes, and from the second snapshot of a
test on by its place among them too, `snapshots/users.adds.2.snap`. Where two tests of a file have names that differ
in the case of letters alone, the second file is not written. A `.snap` file named after a file of the program that no
check reads is named on standard error, `note: no check reads snapshots/users.old.snap`, but for a case file with a
header, and stays *(assumed, §13, every
sentence of this paragraph)*.

Which character a terminal does not show, which is a letter or a digit, and whether two names differ in the case of letters alone, the version
of Unicode that X3 pins says, on every machine: `U+A7CE`, a letter since Unicode 17, stands as it is in the text and in the name of the file. Two
names differ in the case of letters alone where each character of one is that of the other or has the same full upper case, as `ᾀ` and `ᾈ` have, and
`ﬅ` and `ﬆ` *(assumed, §13)*.

A process that cannot write its texts to the file the runner made ends with `error: test-snapshots (<the system's number>)`
and the exit code 1, as one of the values for the run does (Y15) *(assumed, §13)*.

A case's header names no option of its command (chapter 0), so the cases hold where the form stands and its second argument, and
`SnapshotTests` holds the rest.

Case: [tests/snapshot-outside.kz](../corpus/tests/snapshot-outside.kz)
```kurz
// a function stores no text, since each of its calls would share the one place beside its value
void Holds(int total) {
    check snapshot(total)
}

test "holds" {
    Holds(42)
}
```

Case: [tests/snapshot-literal.kz](../corpus/tests/snapshot-literal.kz)
```kurz
// the stored text is what a run wrote, so a text the program computes is none
test "adds" {
    total = 42
    check snapshot(total, "{total}")
}
```

### Y21 (decided, §13) `--mutate`

`kurz test --mutate` changes the checked tree, an operator, a condition, a constant or a statement taken out, runs the tests of each mutant
in processes of their own and lists every mutant that no test caught, with its file and line, as cargo-mutants, Stryker.NET and PIT do (§13);
that the types of the compiler keep a mutant buildable is narrowed to what holds: every mutant the checker takes is built and
run, and the rest are refused (§13). `--mutate` ends with 0 where every mutant is caught and with 1 where one survives, each named, as every
other failure of `kurz test` ends (Y3; §13, assumed there). The engine checks the tree of each
mutant before it builds it and builds none the checker refuses, a statement taken out that declares or assigns what a line after it reads, or
a constant changed where a `requires` or a constant expression reads it, among them, so that every mutant that runs builds; a refused one
counts as neither caught nor surviving, as cargo-mutants holds a mutation that "doesn't compile" "inconclusive about test coverage", and the
cost is a check of each mutant (§13, assumed there: the mechanism); a run with a
refused mutant and no surviving one ends with 0, the refused ones listed, as cargo-mutants' unviable mutants do not fail its run (§13,
assumed there), where at least one mutant ran: one whose every mutant was refused
ends with 1 (§13, assumed there, which narrows that reading). A mutant whose test ends past its bound (Y16) or by a crash that ends its
process (Y12) is caught, as that test fails, and as Stryker counts a timeout among the mutants it detects; a mutant that no test catches has
run every test of the program it is built into that the options pick, as cargo-mutants runs the tests of the package it mutates (§13, assumed
there).

The tests run with no change first, in a copy of the folder, and a run of them that would end with 1 ends the command
with what failed under one of three lines: `error: a test fails with no change made, so no mutant ran`, `error: a value for the
run fails with no change made, so no mutant ran` (Y15), or `error: a picked test is skipped, so no mutant ran`, whose `help:`
names `--allow-skips` (Y3). The command writes a line for each mutant, in the order of the source, and the counts after them, here
for a function that counts to its argument and one test of it *(assumed, §13, every sentence of this paragraph and the lines of the sample)*:

```text
6 mutants; the tests took 27 ms with no change
mutant users.kz:2:13 survived: `0` changed to `1`
    mut n = 0
    no test failed
mutant users.kz:3:13 caught by test "counts": `<` changed to `<=`
mutant users.kz:3:13 caught by test "counts": `<` changed to `>=`
mutant users.kz:4:9 caught by the bound of time of test "counts": `n = n + 1` taken out
mutant users.kz:4:15 caught by test "counts": `+` changed to `-`
mutant users.kz:4:17 caught by the bound of time of test "counts": `1` changed to `0`
help: `kurz test --mutate --seed 5 users.kz` repeats this run
6 mutants: 5 caught (2 by the bound of time), 1 survived, 0 refused, 0 failed to run, 0 not run (seed 5)
```

Each job of `--jobs` runs its mutants in a copy of the folder the command runs in, so that a relative path of the program that stays in the
folder reaches a copy and the files of the folder stay as they are; a path from the root still reaches the real file (§13), and so may a
relative path that climbs out of the folder with `..`, a child process, and whatever the program reaches over the network. A test of a mutant
may take five times what it took with no change, at least 20 s, and never more than its own bound (Y16).
The first test that fails ends the run of its mutant, and the mutant's line names that test. `--jobs` counts the
builds and the tests of the mutants together.

The changes are these, one to a mutant (§13; the form of each assumed there):

| Written | Changed to |
|---|---|
| `+` `-`, `+%` `-%` | the other of the two |
| `*` | `/` |
| `/` `%` | `*` |
| `<` `<=` `>` `>=` | the one that differs where the two sides are equal, and the opposite, a mutant each |
| `==` `!=` | the other, which is the opposite too |
| `&&` `\|\|` | the other |
| `!` or `-` before a value | taken out |
| the condition of `if`, `while` or `?` | its opposite, where no change inside it gives that |
| `true` `false` | the other |
| a number | `0`, and `0` to `1` |
| a string | `""`, and `""` to `"mutant"` |
| a call, a `send`, an assignment or another expression that is a statement | taken out |

A compound assignment (M12) is taken out as an assignment is, with the calls of its value and
of its target's indexes, and changes as its operator does: `+=` becomes `-=` *(assumed, §13)*.

What stands in this paragraph and the ones to the end of the rule's text is assumed (§13, assumed there). The program's
own code is changed, and no test, sample of documentation, top-level code or code of `std/`. A sample (Y19) runs against a
mutant that every `test` block let pass, and where the checker refuses the sample alone with the change made, no check of it ran,
so that a mutant no other test catches is counted as refused; one marked `error <id>` catches a mutant that gives it another
verdict. A value for the run (Y15) that fails, and a snapshot that differs (Y20), catch a
mutant. No limit is set on a mutant's memory. A mutant whose program could not be built or started is counted as `failed
to run`, never as caught, and the run ends with 1. A run that checked nothing ends with 1: nothing to change, every
picked test skipped, or every mutant refused. `--filter`, `--only` and `--exclude` pick the tests as they do without
`--mutate`, and where a mutant survived, a `note:` counts the tests that did not run, the line of inputs that are not made (Y17) not among them, since it catches
nothing; one seed holds for the whole run, which the counts name, and a lint of a mutant is not written. Under `--format json` each mutant is an event of the type `mutant` with the
fields of a test's (Y18): its `name` is its place and its change, ``users.kz:3:13: `<` changed to `<=` ``, its `result` is `caught`,
`survived`, `refused`, `failed to run` or `not run`, and its `output` its lines; the summary's `output` is the line of the counts.
`--accept` beside `--mutate` ends the command with `error: accept (not with
--mutate)`, and case files (Y13) with `error: --mutate takes a program, not case files`.

A copy leaves out `.git`, the folder or the file that stands for one in a worktree, a folder that a file `CACHEDIR.TAG` with its standard first line marks as a cache,
and the folder `kurz` keeps its own runs in. A link that leads into the folder is a link in the copy to the same place of the copy, one written from the root too; one that leads out
of it is left out, and a `note:` names it, since a write through it would reach the real file. A pipe or a socket is an
empty file there. Before each mutant the job's copy is put back to the folder as the run found it. One copy more than
the jobs is kept, each made before the first test, and where one cannot be made, for want of space among other causes, the command
ends with 1, `error: the folder cannot be copied for --mutate`, the system's words, and what helps; one that cannot be put back
before a mutant is that mutant's `failed to run`. An interrupt from the first copy on ends the run, prints the counts of what
ended, the rest as `not run`, removes the copies and ends with 128 and the signal's number; a test it ended catches nothing.

No case: a case's header names no option of its command (chapter 0). `MutantTests` holds the changes, and
`MutationTests` the run and the copies.

### Y22 (decided, §13) `--seeds N`, `--explore` and `--schedule`

`kurz test --seeds N` (the value: Y12) runs a test under N seeds and prints a failing one, which `--seed` replays (Y11), and
`--explore` walks the interleavings of a test's actors systematically within a bound, as Coyote does for C# and loom for Rust (§13).
`--explore` walks every interleaving with at most 2 preemptions, `--explore N` with at most N, as CHESS's iterative context bounding
and loom's preemption bound do, and prints a failing interleaving as a schedule text that `--schedule <text>` replays; the ready
actors stay first in, first out under any seed where the count of threads is 1 (Y11), `--explore` changing that order in its own
runs alone, and `--seeds N` changing the seed of both generators of Y11, and so the draws and, where the count of threads is more
than 1, the order of the ready actors (§13, for the bound and its replay; §2, for the order of a count of 1; Y11 for the seeds).
The word after `--explore` is its value only where it is decimal digits, so that `--explore users.kz` walks with at most 2
preemptions (§13, assumed there). An order can differ from the plain one
wherever more than one actor stands ready, at no cost, and at a `send` or a `spawn`, where another ready actor can go before the
sender, a preemption; each order runs in a process of its own (§13).

What this paragraph and the ones to the end of the rule's text say of `--seeds N` is *(proposed)* (§13, proposed there), and what the record does not hold is marked as the reading of the
build. Under `kurz test` a test's actors run on one thread (Y12), and a seed draws the order of the ready ones there too, unless the count of threads asked for is 1 (Y11), so a sweep changes
the draws and that order. The N seeds are the run's, the one of `--seed` or a new one, and those after it by one, past the greatest `ulong` from 0 on *(proposed: the reading of the build, for
that end)*, so that `--seed 7 --seeds 100` is the same sweep on every run. Every picked test runs under them, each row of a test, its generated inputs and each sample of documentation alone
(Y17, Y19), one that draws nothing among them, since a clock or a file can differ between two runs; a skipped test does not run, nor does a sample whose build is its verdict, and their lines
name no seeds. A test ends at its first failing seed, the lowest one whatever `--jobs` is, and the other tests go on. `--jobs` counts the processes of all, the runs of one test among them, and
each run has the test's whole bound of time (Y16).

The summary counts tests, and the line of a test names its seeds, here from the seed 2, with a test of the order of three
actors that the seed 3 is the first to fail:

```text
test "always" ... ok (100 seeds)
test "a before b" ... FAILED (seed 3)
    check-failed "journal.All() != \"cba\" (cba != cba)" at users.kz:32
    help: `kurz test --seed 3 --filter "a before b" users.kz` repeats this run
2 tests: 1 passed, 1 failed, 0 not run
```

What a passed test printed is that of its first seed, and of a failed one that of the seed its line names. The command of the
`help:` line gives the options of the build again; a name with a character that a shell reads between quotes is not put into
it, and the options that picked the tests stand there in its place *(proposed: the reading of the build, for such a name)*. Under `--format json` a test's event ends with one field
more, `runs`, the count of the seeds up to the one that decided it, its `seed` is that seed, and its `ms` the sum of its runs
(Y18). On a terminal a line on standard error names, every ten seconds, the test under way and how many of its seeds ended
*(proposed: the reading of the build, for the time and what the line names)*.

The program is built once. The runner gives each process the seed in the variable `KURZ_SEED` of its environment, as it names the
test in `KURZ_TEST` (Y12), and sets it in a run without `--seeds` too, so that no value of the caller's environment reaches a
test. The values for the run (Y15) are computed once for each seed, so that `--seed` repeats a failing run with the values it
had; where one fails under a seed after the first, each test that comes to that seed fails there, and names the value *(proposed:
the reading of the build, for the variable, its name and the values of each seed)*.

A sweep holds the program as it is and stores nothing: beside `--mutate` it ends the command with `error: seeds (not with
--mutate)`, beside `--accept` with `error: accept (not with --seeds)`, and case files (Y13) with `error: --seeds takes a
program, not case files`, each before the build and with the exit code 1. An interrupt ends the processes, and the counts have
the tests that ended, the rest as not run; the exit code is 128 and the signal's number (Y21).

What these last paragraphs say of `--explore` and `--schedule` is *(proposed)* as that of `--seeds` is (§13, proposed there), and what
the record does not hold is marked as the reading of the build. The plain run takes the ready actors first in, first out, and each
sender goes on. A walk starts with it and runs each order within the bound once, those with fewer preemptions first, so that the first
that fails has the fewest; a test ends there, and what the walk finds does not hang on `--jobs`. No order is left out for doing what
another did, and the bound holds the preemptions alone, so that a walk grows with the orders of the actors that stand ready together too,
`n!` of them for `n` actors that send nothing. A call that waits is no preemption, since its caller waits anyway.

An actor that a message wakes is among the ready ones from the first choice after it on, which under a seed waits for the turn
after (Y11). The test's own actor, ready again after an `advance`, is one of them once it stands first in the queue and no
sender that stood before it has made way in the middle of its message: the actors that stood ready before it, those
the moved clock woke among them, each run to a wait or to the end of a message before the test goes on, as Y10 has them. An actor
that one of those woke stands behind the test's own, and can go before those of them that have not run yet, as well as before the test
and after it. A sender that made way stands as
one that runs: no message starts in its actor, one of its own chain among them (U17), before the sender goes on and waits or ends. A crash that
escalates to it (U25) ends it where it stands. *(proposed: the reading of the build, for what this paragraph says.)*

A run writes each choice as it makes it, so that a run that crashed or met its bound has an order too. The summary counts tests,
and a failure names its order as a text for `--schedule`:

```text
test "overtaken" ... FAILED (seed 7)
    check-failed "journal.All() == \"sender echo \" (echo sender  == sender echo )" at arrived.kz:34
    help: `kurz test --seed 7 --schedule 14979093-2.1 arrived.kz` repeats this run
test "all arrive" ... ok (288 schedules)
2 tests: 1 passed, 1 failed, 0 not run
```

The text is eight hexadecimal digits that stand for the test's name, the high 32 bits of the hash of Y11 over the name and, for a row of
its own (Y17), a space and the row as written; and after them, for each choice that is not the plain run's, a `-`, its number in the run
from 1 on, a `.` and what it took, 0 being the first in or the sender. The digits alone are the plain run. `--schedule` runs that test
alone; rows of one test that are written alike have one text, and all of them run. The draws follow the seed, so the command names both.
Where the program has no such order, since a change
took a choice away, the test fails with `this program does not have the order of --schedule: it names choice 9, and this run made 4`, or, for
one it has with fewer actors, `at choice 4 it takes 3, and this run had 0 to 1` after the colon; where no picked test has the name, the command ends with `error:
schedule (<the text>)`, and so it does before the build for a text of another form. `--schedule` holds the text to the count of the
actors at each choice it names and to nothing else, so that a changed program can run it with other actors there.

`--max-schedules N` is the most orders of a test a walk runs, 10000 without it, and a walk that meets it with orders left fails
its test with `exploration cut after 10000 schedules, none of them failed`, so that a cut walk never looks like a whole one; no order
failed, so its lines and its event name none. A value that is no count from 1 to the greatest `int` ends the command before the
build with `error: max-schedules (<the value>)`. A
test fails too where the same choices leave other actors ready, since a clock, a file or a socket decides what its actors do and
a walk of it says nothing: `the test does not repeat`. The walk knows the actors by how many stood ready and by their numbers in the order of
their spawns *(proposed: the reading of the build)*, and since no text repeats such a run, its lines and its event name none. Y16's bound of time holds each run, and `--jobs` counts the processes of
all. Under `--format json` a test's event ends with `runs`, the count of its orders, and that of a test with a failed order with `schedule`, that text.

An interrupt ends the processes of a walk, and the counts have the tests whose walk ended, the rest as not run; the exit code is 128 and the
signal's number, as of a sweep. On a terminal a line on standard error names, every ten seconds, the test under way and how many
of its orders ended *(proposed: the reading of the build, for the time and what the line names)*. Under `--explore` and
`--schedule` a snapshot that differs (Y20) gets no command that stores its text, in the plain order too, since `--accept` runs the
order its seed draws, which can give another text, and a line says so and names the run that compares that one *(assumed: the reading
of the build)*.

`--explore`, `--schedule` and `--seeds` go with none of one another nor with `--mutate`, `--accept` with neither `--explore` nor
`--schedule`, and `--max-schedules` with `--explore` alone; each pair ends the command with one text before the build, whatever the
order of the two: `error: explore (not with --schedule)`, `error: explore (not with --seeds)`, `error: schedule (not with --seeds)`,
`error: explore (not with --mutate)`, `error: schedule (not with --mutate)`, `error: seeds (not with --mutate)`, `error: accept (not with --explore)`, `error: accept (not
with --schedule)` and `error: max-schedules (only with --explore)`; and so do case files (Y13), as under `--seeds`. A skipped test and a sample whose build is its verdict name no count. The runner gives the order in the
variable `KURZ_SCHEDULE` of the process and the file for its choices in `KURZ_CHOICES`, and neither where no order is asked; a
process that cannot read the one ends with `error: schedule-variable (<the value>)`, and one that cannot write the other with
`error: test-choices (<the system's number>)`, both with the exit code 1 *(proposed: the reading of the build, for the variables and
the errors)*.

No case: a case's header names no option of its command (chapter 0). `SeedSweepTests` holds the sweep, `OrderWalkTests` the walk
and `ExplorationTests` the orders of a built program.

### Y23 (decided, §13) `--watch` and `--changed`

`kurz test --watch` runs again, at each save, the tests whose code reaches a changed function, from the
compiler's graph of calls, and `--changed` does the same once against version control, as Jest's `--onlyChanged`
and `dotnet watch test` do (§13). `--changed` reads Git: the files that differ from `HEAD` in the working tree,
untracked ones among them (§13, assumed there).

What a test reaches is held by declaration, each without its comments and its lines, types, constants and values for the
run among them (§13), and a call through a function value, an interface or an override and a message reach every function
that could be meant, so that no test a change reaches is left out, at the cost of some that it does not (§13).

The build finds what a test reaches by names and not in a graph of calls, which needs no checked program and leaves out no test that the graph of calls holds (§13). What the rest of
this rule's text says is *(proposed)* (§13, proposed there). A test reaches each function, type and keyword of the program whose name stands in its code, a string's holes among it,
whatever that name means there, and what those reach in turn. The name of an interface or a base reaches every type that names it as its own. A value comes from code that names its
type or its function, so a call through it is reached with that code. Every test reaches the values for the run, the caches, the lists that keywords fill, the uses that declare a
name, and state outside a function; none reaches the program's top-level code (Y2). `std/` is a part of the compiler, and its text is no change. From that follows:

- A comment, a space at the end of a line and a moved line run no test, but for those named below and one that can take a crash as a value, with
  `attempt` or `on crash`, since a crash names its line (U46).
- A test that can read the program's own files runs at any change of them, a comment among it: one that reaches the name `File`,
  `Directory` or `Command`, whatever path it takes, or a string with `.kz` in it, and `project.kz` (F10) is one of those files.
- A test that was added, was given another name or moved to another file runs.
- A sample of documentation (Y19) runs by its text and what it names, and one that expects an error at any change.
- Another file of the program's folder that differs runs every test, since a test can read it. None of these does: a file that Git
  ignores, one with a name that starts with a dot or ends with `~`, and what `kurz build` makes there. A file outside the program's
  folder is not looked at, so a test that reads one does not run when it changes.

`kurz test --changed` compares the program with the one at `HEAD`, that commit alone. It runs every test, with a `note:` that says why, where
another file of the folder differs, `HEAD` holds no commit or no such program, or the program there does not compile. A test left
out counts as not run. Where no test is left the command ends with 1:

```text
error: no test reaches a change since HEAD
  help: a checkout with nothing changed since its last commit has none; `kurz test` runs every test
```

Where tests reach a change and the filters leave out each of them, the line is `error: no picked test reaches a change since HEAD`, and a
`note:` counts them. Without a repository it ends with `error: changed (no Git repository)`, without a `git` in `PATH` with `error: changed (git was
not found)`, and where Git fails with `error: changed (git failed)` and Git's own words, each with the exit code 1. The filters and the
monitor that the repository's settings name are switched off, so that a repository starts no program of its own there. A file of the program that
Git was told not to compare (`git update-index --assume-unchanged`) is read all the same, and another such file counts as one that
differs, with nothing compared, which the `note:` says.

`kurz test --watch` runs every test first, then waits. It watches the program's folder and those in it, waits for 100 ms without a change, and
compares contents, so that a save of the same text is none. At a save it runs the tests that reach another text than the one
they passed with, and those that did not pass, again at each save while they fail. Where there is none it writes `no test
reaches this change: 0 of 8 run`. A program that does not compile has its errors written, and the watch goes on. A save of the
program while the tests run ends them, with the processes they started, and starts again, so a test that writes another text into a
`.kz` file of its own program at each run starts the watch again without end. Another file that is written while they
run can be a test's own: it starts no run, and a `note:` names it. A file of the folder that takes the output of the watch itself, `> log.txt`,
changes after each run, so the watch runs again without end; a name that Git ignores or that starts with a dot does not. One seed holds for the whole watch (Y11).

On a terminal each run clears it and ends with a line that waits for a key:

```text
watching users.kz: 1 failing; Enter runs all, q ends
```

`q` ends the watch with 0 where the program of the last save compiled, every picked test passed at its last run and none is skipped, or `--allow-skips` is
given, else with 1. An interrupt ends it with 128 and the signal's number. Under `--format json` each run writes its events and one `summary` (Y18). Where
the system cannot watch the folder, before the first run or while the watch waits, the command ends with `error: watch (the folder cannot be watched)`, the
system's words and the exit code 1. A folder that is deleted ends the watch so too, whether or not another one is made at its path, with `not found: ` and
the folder as the command line names it for the words, `.` for the one the command stands in *(assumed: §13)*. So does one that gets another name or is
moved into another folder, but one the command stands in, which is watched on *(assumed: §13)*.

`--watch` is refused beside `--changed`, `--mutate` and `--accept` and where `CI` is set, `error: watch (not with --changed)` and
`error: watch (CI is set)` among the lines, and `--changed` beside `--mutate`, `error: changed (not with --mutate)`. Both refuse case
files (Y13), `error: --watch takes a program, not case files`. Each of these ends the command before the build with the exit code 1.

No case: a case's header names no option of its command (chapter 0). `ReachTests` holds what a test reaches, `ChangedRunTests`
and `WatchTests` the two options.

### Y24 (decided, §13) How a test of the compiler reaches it

A test of the compiler calls it as a library to read and check a text, and as a process of its own to build and
run a program, as Rust keeps its unit tests inside the crate and its ui tests behind the binary, so that a check
of a case starts no process and a program that ends its process ends only its own (§13).

No case: the rule says how a test of the compiler reaches it, which no program's output shows.

### Y25 (assumed, §6, §13) A crash a test expects

A test holds code to a crash it expects with `attempt` and a match on `Crashed` (U46), `check` on its `Reason` and its `Place`, and
no form of its own, and under `kurz test` a crash that an `attempt` holds in a test's process writes no log line (U50) where the
test passes, an `attempt` of the test's block, of a function it calls or of an actor it spawns, an inner one among them, since that
process runs the one test (Y12) (§13, assumed there; assumed: the scope, which the default does not
name). A `KURZ_LOG` that names `Kurz.Actor` (P4) is no exception, while a crash that no `attempt` holds keeps its line (U24); the
arm can print the `Reason` and the `Place`, and `kurz run` of the program writes the line (assumed).

A test that fails shows the lines of the crashes its `attempt`s held, which stay in memory up to the verdict, as Rust's libtest shows a panic only on failure (§13). They stand after what else the test wrote on standard error, in the order of the crashes, each with the
time of its crash, where the filter leaves the category on (P4) (assumed: the reading of the build). The last of them are kept, in 64 KiB of memory, and a line before them counts the others, `note: 12 crashes that an attempt held are left out` (§13): once the memory is
full the first half of the lines goes, so that some 260 to 520 short ones stay, and one line that can take more than 32 KiB is left out and counted (assumed: the reading of the build). A test that ends its process with `Environment.Exit` (S23), and one whose process an
error of the runtime ends, `allocation-failed` (O11) among them, shows them too; one that the runner ends at its bound (Y16), and one that a signal, or a stack overflow on Windows, ends, shows none. Of the generated inputs of a test (Y17), the one that failed shows its
own (assumed: the readings of the build, issue K833).

A try of `retry` (J14) is such an `attempt`, the last one too, and so is one whose arm throws again: the crash it held shows where the test
fails, and the crash of that throw is reported as any other. A statement of a `parallel` block
in the block of an `attempt` and an actor there whose crash passes up to it (U25) count as held. The process that computes the
values for the run (Y15), an ordinary program that a test starts, a case file that runs a program (Y13) and a program of tests
started with no `KURZ_TEST` (Y12) keep the line (assumed).

No case: a case's header holds no log line (chapter 0), so that a case would show nothing of one that is missing.

### Y26 (decided, §13) Coverage, fuzzing and benchmarks

`kurz test --coverage` reports, after the counts of the tests, which lines and which functions of the program they ran
(§13). Of the program

```text
data User(string Name, int Age) {
    pub bool Adult() => Age >= 18
}

int Fee(User user, int days) {
    if days > 30 {
        print("a long stay")
        return days * 2
    }

    share = 90 / days
    return user.Adult() ? share : 0
}

// no test calls it
int Refund(int fee) {
    return fee / 2
}

test "a short stay" {
    check Fee(User("Ada", 36), 9) == 10
}

test "no day at all" {
    check Fee(User("Bob", 9), 0) == 0
}
```

`kurz test --coverage --seed 1234 users.kz` writes

```text
test "a short stay" ... ok
test "no day at all" ... FAILED (seed 1234)
    divide-by-zero at users.kz:11
2 tests: 1 passed, 1 failed, 0 not run

coverage     lines       functions
users.kz     6/12  50%   2/3
  not run: 7-9, 16-18; never called: `Refund` (line 16)
total        6/12  50%   2/3
```

- A line counts where code stands on it, and it ran where some code of it ran; a blank line and one with a comment alone count
  nowhere, and a line with nothing but the brace that closes a block counts as the block does (assumed: as LLVM reads its regions). A
  percentage is rounded down, so that 100% says that nothing was missed. There are no branches in the report (§13).
- Each function of the source is one, a method among them: a generic one ran where one use of it did, a lambda adds its lines and no function, the condition of a `T.Fields.Count(f => ...)` or a `Table.Uses.Count(t => ...)` (T33), which the build answers, counts as the code around it, a use of a
  keyword (chapter 9) counts at the lines of its template, a function of the keyword's name, and what the compiler makes of a `data` declaration by itself adds nothing. The top-level code is the function `main`, of which a build of the tests runs a use that makes names (J17) alone. The code of every
  file of the program counts, of one that holds tests too, and no `test` block, no code of `std/` and no body of a `naked` function (R12) does (assumed there).
- The counts of a test that crashes, that ends its process or that its bound ends (Y16) are kept, as those of one that passes. Rows and
  generated inputs (Y17), the programs of a `mock` (Y9) and the process of the values for the run (Y15) add up to one count for each line;
  a sample of documentation (Y19) adds nothing (assumed there). With `--release` too each count is exact at every
  moment, so that a loop that its test's bound ended shows as run (§13).
- `--lcov <file>` writes the report in the form of lcov, for an editor or a coverage service, and `--html <folder>` as pages for a browser,
  each where tests fail too; without them the command leaves no file. Under `--format json` (Y18) each file is an event of the type `coverage`
  before the summary's, `{"type":"coverage","name":"users.kz","lines":{"count":12,"covered":6},"functions":{"count":3,"covered":2},"notRun":[[7,9],[16,18]],"neverCalled":[{"name":"Refund","line":16}]}`,
  and one named `total` follows them, without the last two (assumed there).
- What the report says changes no exit code. The code is 1 where the counts of a test are missing, `error: coverage (no counts from the test
  "a short stay")`, where a file cannot be written, and where a tool of LLVM fails or writes an error; each names a way out in a `help:` line.
- The command needs `llvm-profdata`, `llvm-cov` and the profile runtime of clang, all of the major release of the compiler's clang,
  beside that clang or on the path. What is missing or of another major release is named before the build, all of it together, `error:
  coverage (llvm-cov was not found)`, with the packages to install (assumed there).
- `--coverage` stands with none of `--mutate` (Y21), `--seeds`, `--explore` and `--schedule` (Y22), `--watch` and `--changed` (Y23),
  `error: coverage (not with --mutate)`, nor with `--fuzz`, `error: fuzz (not with --coverage)`, with no folder of case files (Y13), and with no program whose code is its tests alone, `error: coverage
  (nothing to count in users.kz)` (assumed: the readings of the build).

`kurz test --fuzz <duration>` gives each picked test with parameters (Y17) that time in place of a count of inputs, and searches it for an input
that fails: a loop of Kurz's own, fed by the counters clang puts into the program, which keeps nothing between two runs, since a failure is a
row in the source (§13). Of the program

```text
// the text between two quotes, or the text as it is
string Unquoted(string text) {
    if text.StartsWith("'") && text.EndsWith("'") {
        return text.Substring(1, text.Bytes.Count - 2)
    }

    return text
}

test "unquoted" (string text) {
    check Unquoted("'{text}'") == text
    check Unquoted(text).Bytes.Count <= text.Bytes.Count
}
```

whose 100 inputs of a plain run pass, `kurz test --fuzz 1min --seed 1234 quotes.kz` writes

```text
test "unquoted" ... FAILED (seed 1234)
    index-out-of-range at quotes.kz:4
    input: ("'"), the smallest found, at input 205
    help: add `rows ("'")` to the test
    help: `kurz test --fuzz 1min --seed 1234 --filter "unquoted" quotes.kz` searches again with this seed
1 test: 0 passed, 1 failed, 0 not run
```

What follows on it is assumed there (§13), and the reading of the build where the record does not hold it.

- The first inputs are those of any run, the edges of each type; an input after them changes the draws of one that reached new code, and one in eight is drawn at random. New code is a branch no input
  before took, or took so often: once, twice, three times, 4 to 7, 8 to 15, 16 to 31, 32 to 127, and 128 or more. The code of the program and of `std/` counts, the runtime's does not; in the compiler
  written in Kurz the program's own code alone counts (§13). An input also takes a number, a character or a text that stands in the source of the program or of `std/` as a literal or a constant, in that
  compiler as a literal of the program's own files, at least three times of four one of the program's, so that the search meets `x == 1000003` and `s == "first"`, which the changes alone practically never
  do; a value the program computes before it compares with it is none of them *(the reading of the build)*. At most 1024 inputs stay as a source of others, and all of it goes with the process.
- A test that found nothing passes with `ok (1203345 inputs, 17 reached new code)`; under `--format json` its event has the count of the inputs in
  `inputs`, as Y17 says, and not the second one. On a terminal a line on standard error says now and then how many inputs ran.
- The first input that fails ends the search, is made smaller and shown as Y17 says, with no count after `at input 205`, the number of this run on Linux x86-64. The same seed finds
  the same input after as many where the program does the same each time. An input whose values crash while they are made is no input, and
  a test that ran on none in its time fails with `no input was made for the test`.
- The test's bound of time (Y16) holds each input in place of the whole search, which the command looks at four times a second, so that an
  input that hangs is named, `call-timeout "timed out after 1min"`, while the search has hours left; and the search for a smaller one ends where no
  smaller one came for as long as the bound. What the inputs print is not shown, and the one that failed runs
  once more, alone, for its lines, as Y17 says.
- The rows of a test run before, each as in a plain run. A test with no parameters and a sample of documentation (Y19) count as not run, and so does a
  test whose type has no generator, after its rows. A run whose filter and tags pick no test with inputs ends with `error: no test
  to fuzz` and the exit code 1.
- The duration is written as in a program (A12), `30s` or `"1min 30s"`, of a millisecond at least and 115 days at most; any other word ends the command before the build with
  `error: fuzz (5)` and the exit code 1.
- `--fuzz` stands with none of `--inputs`, `--mutate`, `--seeds`, `--explore`, `--schedule`, `--coverage`, `--watch`, `--changed` and `--accept`,
  `error: fuzz (not with --inputs)`, and with no folder of case files (Y13). The build is the test build, and the release build with
  `--release`. A program in which no counter arrives ends with `error: fuzz (no counters in the program)` and a `help:` line that names `--inputs`, not with a search that is blind.

Benchmarks are a library, `Bench.Run` (Y28).

No case: a case's header names no report of coverage and no option of the command (chapter 0). `CoverageTests` and `FuzzTests` of the
compiler's suite run the two programs shown here and hold what the command writes to them.

### Y27 (decided, §13) The words after a test's name, and `per run`

A test's tags, its skip and its own bound of time are words after its name and before its block, `test "x" tags slow, net skip "why" within 10min { ... }` (Y16, Y18), and a value for the run is marked
by the words `per run` before its declaration, `per run Config config = Load()` (Y15), as `within` is a word (U40); `tags`, `skip`, `per` and `run` are words only where those forms stand, as C#'s `var`
and `nameof` are, so that a variable may be named `tags` (§13, against C#'s attributes and ExUnit's marks before the test), and so are `rows` (Y17) and `snapshot` (Y20) (§13, assumed
there), and `rows` is one right after `tags` too, where it ends the list (§13), and after a comma (§13, assumed there). The words after a test's name stand
in any order, each at most once (§13); the parameters stand right after the name and `rows` among the words (Y17; §13, assumed there). The tags are words with a comma between each two, the list ending
at the first word that follows a tag with no comma, so that `skip`, `within` or `rows` after a tag's name with no comma between ends the list (§13, assumed there). A word of a test,
`within`, `skip`, `tags` or `rows`, right after `tags` ends the list, a word of a test being read as its word wherever the words after a test's name stand, as C# reads a reserved keyword, `class` among
them, as its word, so that right after `tags` it starts its own form and names no tag: `tags skip` alone is `tags` with no name, `syntax`, and, with the end after a tag's name, `tags slow skip "why"`
is the tag `slow` and a skip (§13); after a comma a word of a test is no tag's name either, so that the comma has no name after it, `syntax` (§13, assumed there: a word of a test
read as its word wherever those words stand). Whether a reserved word of the language other than a word of a test may be a tag at all, after `tags` or after a comma, stands open, with the options a tag
whatever word it is, `syntax` at the line of the `test`, or the end of the list (§14): the assumed clause on the tags gives the shape of the list, words and commas, and leaves that question to its
answer. A declaration of `tags`, `skip`, `within`, `rows`, `snapshot`, `per` or `run` in scope does not take the word back from its form, where C# lets one take `var` and `nameof` back for code written
before them (§13, assumed there: a default). After `tags` come the names of the test's tags, separated by commas, and a word
of a test after its last name starts its own form; after `skip` comes its reason, a string literal of one line, plain or raw, with no hole and at least one character, as a test's name is (Y1); a word
given twice, `tags` with no name, a tag named twice in one list and `skip` with no reason are `syntax` at the line of the `test` (E4) *(assumed: the
forms of the reason's literal, a hole, a `"""` block and an empty literal being no reason, the default of pull request K859)*. A word that is no word of a test, after the
name or after one of those words and what it takes, stands where the block's `{` opens, `braces-required` at the line of the `test` (C1, proposed: a reading of the build; the line, §11, assumed there).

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

Case: [tests/run-value.kz](../corpus/tests/run-value.kz)

### Y28 (decided, §13) `Bench.Run`, the time of a run

`Bench.Run(name, () => ...)` in an ordinary program runs its lambda many times and prints a line on standard output, the time of a run and
its spread (§13), a library as criterion, BenchmarkDotNet and Benchee are. It stands on `Hint.BlackBox` (F18) and the monotonic clock
(S25), nothing is saved, and `Bench` is a name every file sees (W1) *(assumed, §13)*.

```text
$ kurz run --release bench.kz
fib 1                       3.85 ns  +-    0.03 ns   (100 samples, 1283095500 runs)
fib 20                     43.57 us  +-    0.19 us   (100 samples, 112600 runs)
fib 42                      1.55 s   +-    0.26 s    (10 samples, 10 runs)
```

- The lambda runs for at least 3 seconds before anything is counted, twice as often each time, which says how long one run takes. Then 100
  samples of as many runs as fill about 5 seconds are timed, criterion's numbers, and fewer samples, at least 10, where a run is too long
  for that, where criterion keeps its 100 and warns (§13). A call takes 8 to 11 seconds so, and more where a run takes more than half a
  second; it has no bound of time, and no line of it stands while it runs *(assumed, §13)*.
- The time is the median of the samples and the number after `+-` their median absolute deviation, so that one sample the machine disturbed
  moves neither, and no sample is dropped (§13). The deviation is multiplied by 1.4826, which makes it the standard deviation where the
  samples are spread normally, as criterion prints its own *(assumed, §13)*. The unit, `ns`, `us`, `ms` or `s`, is the one that fits the
  median, and `runs` counts the runs that were timed.
- A value the lambda gives goes through `Hint.BlackBox`, so that the optimiser keeps the work that makes it; a lambda that gives none is
  taken too, and one that can fail handles its failure, as each lambda with no written type does (O3, F7) *(assumed, §13)*.
  All that stands in the lambda is timed. An input the optimiser knows goes through `Hint.BlackBox` in the lambda, or the work is
  done once, before the loop.
- Where the time of a run cannot be told from that of an empty loop, the line stands, and a `note:` on standard error names the benchmark and
  says so (§13). That is a median under 5 ns for which `median <= 1.5 * empty + spread + emptySpread` holds, where `empty` and `emptySpread` are
  the median and the spread of a loop over a lambda that does nothing, which is timed only then, and a spread is the number after `+-`, which has
  the factor 1.4826 in it already *(assumed, §13)*.
- A program built without `--release` prints its lines, and once on standard error `note: built without --release, so the times are not those
  of a release build` (§13).
- Under `kurz test` the lambda runs once, nothing is timed and no line is printed; a `note:` on standard error says so once for a process
  *(assumed, §13)*.
- Outside `kurz test` a build with `--allocator fenced` or `--allocator counted` (Y14) ends at the call, whose message names the allocator, since
  it would time that allocator (§13).
- The call gives nothing back, and the line is text for people: its bytes may change *(assumed, §13)*.

Case: [tests/bench-once.kz](../corpus/tests/bench-once.kz)
```kurz
// under `kurz test` the lambda of a benchmark runs once, nothing is timed, and the line of a time is not printed
actor Counter {
    mut int runs = 0

    pub void Add() {
        runs = runs + 1
    }

    pub int Runs() => runs
}

test "a benchmark" {
    c = spawn Counter()
    Bench.Run("a value", () => {
        c.Add()
        return 1
    })
    Bench.Run("no value", () => {
        c.Add()
    })
    check c.Runs() == 2
}
```

Case: [tests/bench-redeclared.kz](../corpus/tests/bench-redeclared.kz)
```kurz
// `Bench` is a name every file sees
class Bench {
    pub static int Runs() => 1
}

print(1)
```

Case: [tests/bench-failure.kz](../corpus/tests/bench-failure.kz)
```kurz
// the lambda of a benchmark that can fail handles its failure, as each lambda with no written type does
data Odd(int Value)

int | Odd Half(int n) => n % 2 == 0 ? n / 2 : Odd(n)

Bench.Run("handled", () => Half(4) else {
    Odd o => o.Value
})

Bench.Run("not handled", () => Half(3))
```

No case: of the line of a time, whose numbers no header can name, of the notes on a build without `--release` and on a loop that does
nothing, and of a build with a checked allocator, for which a header names no option (chapter 0).
