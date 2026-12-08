# 23. Contracts

A contract is a claim the developer writes, `requires`, a condition on a function's arguments, and
`ensures`, a condition on its result, as Dafny and Verus write them and as C#'s Code Contracts write
`Contract.Requires` and `Contract.Ensures` (§13, "What the build proves"; issue 662, the owner,
2026-11-26, comment 7192845349, Q2 b, and 2026-11-27, comment 7215318034, Q1, Q2 and Q6 with Q4). A
contract the solver does not prove is checked each time it is reached when the program runs, and the
toolchain has no solver, so this build checks every one. This chapter holds the forms (I1), the check
(I2), what a condition may call (I3) and where a contract may stand (I4); `invariant`, `law`, `proved`
and the parameters of a test stay outside this reference (chapter 0).

### I1 (decided, §13) `requires` and `ensures`

After a function's parameters, on the line where they end, and before its body, any number of clauses
`requires condition` and `ensures condition` stand, in any order, as issue 662's sample writes them (§13,
the owner, 2026-11-27, comment 7215318034, Q2, "The issue's forms (Recommended)"). The body opens on
that line, as C1 asks of every function's body; a `=>` after a condition opens an expression body, so a
lambda in a condition stands inside parentheses, a call's among them *(assumed, §13: a reading of the forms)*. A
condition is the longest expression its tokens make: a word `requires` or `ensures` after it opens another
clause, and one where an operand stands is a name, so that a `requires` whose condition is a parameter
named `ensures` alone, followed by the word `ensures` and a condition, is two clauses, the second an
`ensures` *(assumed, §13: a reading of the build)*. Each condition is read as the condition of `check` is
(Y6): a `bool`, a value of another type `type-mismatch` at its line, a nullable one
`nullable-unchecked`. A `requires` reads the parameters; an `ensures` reads them and `result`, the
function's result, which is no result in a `requires`. `result` is no result in an
`ensures` of a function that gives nothing either (§13, the owner, 2026-12-03, issue
662, comment 7372016197, Q5, "Success only"); in both it is a name as any other, a parameter so named
among them, and `unknown-name` (V10) where nothing takes it *(assumed, §13: a reading of the build)*. An
`ensures` that names `result` where it is the result, and where a parameter or a declaration of the file
takes that name too, is `redeclared` at the clause's line, and reads the result all the same (the same
comment, Q4, "Compile error"); in a method a member of its type or of a base takes it too, a field, a
method or a property, a private one of a base among them, and a `static` field of its own type, and neither a variable of the
top-level code, which a function does not see (S13), nor one of the body, which the clause does not see,
takes it *(assumed, §13: a reading of the build)*. An `ensures` reads a parameter written `mut`, as a method's
reads a field (I4), as it stands at the return *(assumed, §13: a reading of the build, an `ensures`
checked after the value returned)*. *(assumed, §13: the words `requires` and `ensures` names everywhere
else, as `test` and `check` are, and `result` a name outside an `ensures`)*

Case: [contracts/max.kz](../corpus/contracts/max.kz)
```kurz
int Max(List<int> xs) requires xs.Count > 0 ensures result >= xs[0] {
    mut best = xs[0]
    for x in xs {
        if x > best {
            best = x
        }
    }

    return best
}

print(Max([3]))
print(Max([1, 5, 2]))
```

Case: [contracts/words-are-names.kz](../corpus/contracts/words-are-names.kz)
```kurz
requires = 1
ensures = 2
result = 4
print(requires + ensures + result)
```

Case: [contracts/not-bool.kz](../corpus/contracts/not-bool.kz)
```kurz
int Half(int n) requires n => n / 2

print(Half(4))
```

Case: [contracts/result-in-requires.kz](../corpus/contracts/result-in-requires.kz)
```kurz
int Half(int n) requires result >= 0 => n / 2

print(Half(4))
```

Case: [contracts/result-of-void.kz](../corpus/contracts/result-of-void.kz)
```kurz
void Show(int n) ensures result > 0 {
    print(n)
}

Show(1)
```

Case: [contracts/result-parameter.kz](../corpus/contracts/result-parameter.kz)
```kurz
int Twice(
    int result
) ensures result > 0 => result * 2

print(Twice(2))
```

### I2 (decided, §13) A contract checked when the program runs

A `requires` is checked at each call, and an `ensures` at each return, a `return` and the end of a body
that gives nothing among them, in every build, the release build among them (§13, the owner,
2026-11-26, comment 7192845349, Q2 b, "always holds", and 2026-11-27, comment 7215318034, Q6 with Q4,
"Fixed bounds, checked always (Recommended)"). A condition with effects, a call that sends a message or
passes a `mut` argument among them (I3), is checked so in every build, and a solver proves only the
conditions with none, so that no effect of a condition is dropped unseen (§13, the owner, 2026-12-03,
issue 39, comment 7378527619, "Effects always run"), a condition it proves checked no more when the
program runs, at no cost there (§13, the owner, 2026-11-26, comment 7192845349, Q2 b); this build has no
solver, and checks every condition. *(assumed, §13: a call whose target the walk that marks the functions
with effects cannot name while the program compiles, a call of a lambda value among them, counted as a
call with effects)*
A clause whose condition is false raises the run-time
error `contract-failed` at the clause's line, its words naming the kind, the function and the clause
(§13, the same comment, Q1, "One contract-failed (Recommended)"). The error travels as section 5's other
run-time errors do, the crash of the actor that runs the check, `ContractFailed` the kind of `RuntimeError`
that a block of `on crash` reads (§13, the owner, 2026-12-03, issue 662, comment 7372016197, Q1, "A
crash"); its error line ends with a colon, and the line after it holds the clause's kind and its function
before its condition, `requires of First: xs.Count > 0`, with the two sides of a comparison after it as
`check` shows them, `(0 > 0)` (the same comment, Q2, "As check-failed"). *(assumed, §13: a `requires`
checked after the arguments and before the body, an `ensures` after the returned value and before the
function lets go of its variables, `result` holding the value; the clauses checked in the order written,
the first that fails raising; each side of a comparison read once, its value the one the error shows, as
Y6 reads a `check`'s; the line the error names that of the clause's word; the trace after the
condition, which names the call; and a throw out of the function, or a crash in it, checking no
`ensures`)*

Case: [contracts/max.kz](../corpus/contracts/max.kz)

Case: [contracts/requires-fails.kz](../corpus/contracts/requires-fails.kz)
```kurz
int First(List<int> xs) requires xs.Count > 0 => xs[0]

print(First([3]))
mut none = List<int>()
print(First(none))
print("after")
```

Case: [contracts/crash-kind.kz](../corpus/contracts/crash-kind.kz)
```kurz
// the failed `requires` crashes the actor that runs the message (I2), and its supervisor's block reads `ContractFailed` (U30),
// the crash rule that leaves the crash's log line out of what the case writes (E3); the restart, which keeps the inbox, and the
// call of `Done` only wait for that crash
actor Halver {
    pub void Half(int n) requires n % 2 == 0 {
        print(n / 2)
    }

    pub string Done() => "done"
}

h = spawn Halver() on crash (c) {
    match c.Reason {
        RuntimeError e => print(e.Kind)
    }

    restart
}

send h.Half(4)
send h.Half(3)
print(h.Done())
```

Case: [contracts/ensures-fails.kz](../corpus/contracts/ensures-fails.kz)
```kurz
int Half(int n) ensures result * 2 == n => n / 2

print(Half(4))
print(Half(3))
print("after")
```

Case: [contracts/ensures-each-return.kz](../corpus/contracts/ensures-each-return.kz)
```kurz
void Reset(mut int n, bool all) ensures n == 0 {
    if !all {
        return
    }

    n = 0
}

mut x = 5
Reset(mut x, true)
print(x)
x = 3
Reset(mut x, false)
print("after")
```

Case: [contracts/release.kz](../corpus/contracts/release.kz)
```kurz
int Half(int n) requires n % 2 == 0 => n / 2

print(Half(4))
print(Half(3))
```

Case: [contracts/generic.kz](../corpus/contracts/generic.kz)
```kurz
T First<T>(List<T> xs) requires xs.Count > 0 => xs[0]

print(First(["a"]))
mut none = List<int>()
print(First(none))
```

### I3 (decided, §13) What a condition may call

A condition may call anything, evaluated each time its clause is reached, as Rust's `assert!` is, effects
and waits included: a message to an actor, of its own or through a function of the file, a `mut`
argument and a call of a lambda value (§13, the owner, 2026-12-03, issue 662, comment 7372016197, Q6,
"Anything"). A condition that sends a message waits as any call that sends one does, and another message
gets in while it waits (§6). A run-time error a condition raises, an index out of range among them, is that
error, and no `contract-failed`, at the clause's line where the condition's own code raises it, and at the
line that raises it in a function the condition calls, as the error of any call stands, and a case a call in a condition gives leaves the
function as a case a call of its body gives (O3), `unlisted-case` where the function's result lists none
*(assumed, §13: a reading of the build)*. This build says `not supported` to a `move` argument in a
condition, which hands over a value the function's caller or body still holds.

Case: [contracts/condition-calls.kz](../corpus/contracts/condition-calls.kz)
```kurz
actor Counter {
    mut int seen = 0

    pub int Next() {
        seen = seen + 1
        return seen
    }
}

bool Bump(mut int n) {
    n = n + 1
    return true
}

int Twice(int n, Counter counter, mut int count) requires counter.Next() > 0 requires Bump(mut count) => n * 2

c = spawn Counter()
mut calls = 0
print(Twice(1, c, mut calls))
print(calls)
print(Twice(2, c, mut calls))
print(calls)
print(c.Next() - 1)
```

### I4 (decided, §13) Where a contract may stand

A contract stands on a function, on a method of a class and of an actor, on a
constructor and on a method of an interface, and not on a lambda, which has no place for one (§13, the
owner, 2026-12-03, issue 662, comment 7372016197, Q7, "Plus interfaces"). An actor's contract is checked
when the actor runs the message, so that a failure crashes the actor, and a caller that waits for the reply
gets `callee-crashed` (§6), where a `send` gets nothing *(assumed, §13: the place of the check that the
text of Q7's option names, kept assumed by the owner, 2026-12-04, issue 39, comment 7406616704, Q21 of
comment 7396567255, "Keep it assumed")*. In a method a condition reads the fields of the instance by their names, as the
method's body does (K7). An `ensures` of a function with outcomes (§5) reads in `result` the success
value, and is checked at a return of it alone, as Code Contracts' `Ensures` holds on a normal exit; one of
a function whose success is `void` has no `result` (§13, the owner, 2026-12-03, issue 662, comment 7372016197, Q5, "Success only"), which is a name
as any other there, as I1 reads it in a function that gives nothing *(assumed, §13: a reading of the
build)*.

A method that implements a method of an interface, or overrides a method of a base, takes the
`requires` of that method and writes none of its own, `added-requires` at its first where it does; it
may add an `ensures`, checked with those it takes, so that it never asks more of its caller nor gives
less than the method it stands for, as .NET's Code Contracts library holds it (§13, the owner, 2026-12-03, issue
662, comment 7372252223, "C#: no requires on impl"). *(assumed, §13: the clauses it takes read its
arguments by their places, whatever their names, and are checked where it runs, a call of it by its own
type among them, a reading of the build)* A method stands for at most one method that writes a
`requires`, and where it stands for one, it stands for none that takes no `requires`: one that stands for
more than one, of two interfaces or of an interface and a base, at any depth, and one that stands at first
hand for a method that takes a `requires` and for one that takes none, are `several-requires` at the line
of the method that joins them, and not again at an override that joins no other, since a caller that
reaches it through one of them would have to meet a `requires` the method it called does not write (§13,
the owner, 2026-12-04, issue 39, comment 7406616704, Q2 of the product pass of comment 7394845821, "Refuse
any difference", against `several-requires` only where two write one, the one with none taking the
`requires`, and against Eiffel's `require else`, the `requires` of any one of them). The `requires` it takes
is checked at the call, before its body, as I2 checks one; at a return its own `ensures` are checked first,
in the order written, then those it takes, method by method, each once: the methods of the interfaces it
implements, in the order its type names them, then the method it overrides, then the methods those stand
for *(assumed, §13: a reading of the build)*.
A constructor's `requires` is checked before what the constructor runs, the defaults of its class's fields,
its `: this(...)` and its base's construction among them, so that it reads no field: a field of the
instance it reads, one with a default, one of the primary constructor and one of a base among them, is `field-unassigned`
at the read, as a field read before the constructor assigns it is (K14) (§13, the owner, 2026-12-04,
issue 39, comment 7406616704, Q20 of comment 7396567255, "`field-unassigned`, as built", against a check
after the fields' defaults and `this(...)` or `base(...)`). *(assumed, §13: a constructor's `ensures`
checked after its body, reading the fields, with no `result`, which is a name as any other there, as I1
reads it in a function that gives nothing; a method of a `data` type among the methods, a reading of Q7;
and the error naming the type or the interface of the method that writes the clause, `ensures of
Shape.Sides`)* A constructor's clauses stand after its parameters, and after its `: this(...)` or
`: base(...)` where it writes one, before its body; one written before the `:` stands where the body's
`{` should, `braces-required` at the constructor's first line (C1) *(assumed, §13: a reading of the
build)*. This build says `not supported` to a
contract on a `naked` function, whose body is its every instruction (R12), to an `ensures` that reads a
parameter written `move`, which the body may have moved, to a contract on a method of an interface
that a class implements by a method it inherits that takes no clause of that method, whose code does not
check it, where a base's method that implements the interface takes them, and, in a constructor's
`requires`, to `this`, to a method of the instance and to a lambda that reads a field, which would reach
the instance before any field holds its value. These four and I3's `move`
argument are limits of this build, no errors of the language: `not supported` is no id, and they stand
in their rules and not in the table of errors (chapter 12), as L1 keeps `invalid-source` out of it.

Case: [contracts/method.kz](../corpus/contracts/method.kz)
```kurz
class Account {
    mut int balance

    pub Account(int start) requires start >= 0 {
        balance = start
    }

    pub int Take(int amount) requires amount <= balance ensures balance >= 0 ensures result == amount {
        balance = balance - amount
        return amount
    }
}

a = Account(5)
print(a.Take(3))
print(a.Take(3))
```

Case: [contracts/constructor.kz](../corpus/contracts/constructor.kz)
```kurz
class Account {
    pub mut int balance

    pub Account(int start) requires start >= 0 ensures balance == start {
        balance = start
    }
}

a = Account(5)
print(a.balance)
b = Account(-1)
print(b.balance)
```

Case: [contracts/constructor-this.kz](../corpus/contracts/constructor-this.kz)
```kurz
class Range(int Low, int High) {
    pub Range(int width) : this(0, width) requires width >= 0 ensures High == width {
    }
}

print(Range(3).High)
print(Range(-1).High)
```

Case: [contracts/constructor-reads-field.kz](../corpus/contracts/constructor-reads-field.kz)
```kurz
// the `requires` is checked before the default of `balance` runs, so that the field holds no value there (I4; Q20 of comment 7396567255)
class Account {
    pub mut int balance = 0

    pub Account(int start) requires balance == 0 {
        balance = start
    }
}

print(Account(5).balance)
```

Case: [contracts/data-method.kz](../corpus/contracts/data-method.kz)
```kurz
data Range(int Low, int High) {
    pub int Width() ensures result >= 0 => High - Low
}

print(Range(1, 4).Width())
print(Range(4, 1).Width())
```

Case: [contracts/actor-method.kz](../corpus/contracts/actor-method.kz)
```kurz
actor Halver {
    pub int Half(int n) requires n % 2 == 0 => n / 2
}

h = spawn Halver()
print(h.Half(4))
x = 3
print(h.Half(x))
```

Case: [contracts/interface.kz](../corpus/contracts/interface.kz)
```kurz
interface Halves {
    int Half(int n) requires n % 2 == 0 ensures result * 2 == n
}

class Exact : Halves {
    pub int Half(int m) ensures result >= 0 => m / 2
}

Halves h = Exact()
print(h.Half(4))
print(h.Half(3))
```

Case: [contracts/override.kz](../corpus/contracts/override.kz)
```kurz
class Shape {
    pub virtual int Sides(int n) requires n > 0 ensures result > 0 => n
}

class Odd : Shape {
    pub override int Sides(int n) => n - 4
}

Shape s = Odd()
print(Shape().Sides(4))
print(s.Sides(4))
```

Case: [contracts/added-requires.kz](../corpus/contracts/added-requires.kz)
```kurz
interface Halves {
    int Half(int n)
}

class Exact : Halves {
    pub int Half(int n) requires n % 2 == 0 => n / 2
}

Halves h = Exact()
print(h.Half(4))
```

Case: [contracts/several-requires.kz](../corpus/contracts/several-requires.kz)
```kurz
interface Positive {
    int Scale(int n) requires n > 0
}

interface Small {
    int Scale(int n) requires n < 10
}

class Doubler : Positive, Small {
    pub int Scale(int n) => n * 2
}

Positive p = Doubler()
print(p.Scale(5))
```

Case: [contracts/requires-and-none.kz](../corpus/contracts/requires-and-none.kz)
```kurz
interface Positive {
    int Scale(int n) requires n > 0
}

interface Plain {
    int Scale(int n)
}

class Doubler : Positive, Plain {
    pub int Scale(int n) => n * 2
}

Plain p = Doubler()
print(p.Scale(-1))
```

Case: [contracts/ensures-outcomes.kz](../corpus/contracts/ensures-outcomes.kz)
```kurz
data NotFound

int | NotFound Find(int id) ensures result > 0 {
    if id == 1 {
        return 10
    }

    return NotFound
}

int | NotFound Twice(int id) ensures result % 2 == 0 => Find(id) * 2

match Find(1) {
    int n => print(n)
    NotFound => print("none")
}

match Find(2) {
    int n => print(n)
    NotFound => print("none")
}

match Twice(1) {
    int n => print(n)
    NotFound => print("none")
}
```

Case: [contracts/ensures-outcomes-fails.kz](../corpus/contracts/ensures-outcomes-fails.kz)
```kurz
data NotFound

int | NotFound Find(int id) ensures result > 0 {
    if id == 1 {
        return 3
    }

    if id == 2 {
        return NotFound
    }

    return 0
}

match Find(1) {
    int n => print(n)
    NotFound => print("none")
}

match Find(2) {
    int n => print(n)
    NotFound => print("none")
}

match Find(3) {
    int n => print(n)
    NotFound => print("none")
}
```

Case: [contracts/ensures-void-success.kz](../corpus/contracts/ensures-void-success.kz)
```kurz
data Refused

void | Refused Reset(mut int n, bool all) ensures n == 0 {
    if n < 0 {
        return Refused
    }

    if !all {
        return
    }

    n = 0
}

mut x = 5
match Reset(mut x, true) {
    Refused => print("refused")
    else => print("done")
}

x = -1
match Reset(mut x, true) {
    Refused => print("refused")
    else => print("done")
}

x = 3
match Reset(mut x, false) {
    Refused => print("refused")
    else => print("done")
}
```
