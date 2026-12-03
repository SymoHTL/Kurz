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
lambda in a condition stands inside parentheses, a call's among them. Each condition is read as the condition of `check` is
(Y6): a `bool`, a value of another type `type-mismatch` at its line, a nullable one
`nullable-unchecked`. A `requires` reads the parameters; an `ensures` reads them and `result`, the
function's result, which is no name in a `requires`, `unknown-name` there (V10). *(assumed, §13: the
words `requires` and `ensures` names everywhere else, as `test` and `check` are; `result` no name in an
`ensures` of a function that gives nothing, `unknown-name` there; and an `ensures` that names `result`
where a parameter or a declaration of the file takes that name `redeclared` at the clause's line, which
reads the result all the same)*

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
print(requires + ensures)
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
int Twice(int result) ensures result > 0 => result * 2

print(Twice(2))
```

### I2 (decided, §13) A contract checked when the program runs

A `requires` is checked at each call, and an `ensures` at each return, a `return` and the end of a body
that gives nothing among them, in every build, the release build among them (§13, the owner,
2026-11-26, comment 7192845349, Q2 b, "always holds", and 2026-11-27, comment 7215318034, Q6 with Q4,
"Fixed bounds, checked always (Recommended)"). A clause whose condition is false raises the run-time
error `contract-failed` at the clause's line, its words naming the kind, the function and the clause
(§13, the same comment, Q1, "One contract-failed (Recommended)"). *(assumed, §13: a `requires` checked
after the arguments and before the body, an `ensures` after the returned value and before the function
lets go of its variables, `result` holding the value; the clauses checked in the order written, the
first that fails raising; the line the error names that of the clause's word; the error travelling as
section 5's other run-time errors do, the crash of the actor that runs the check, `ContractFailed` the
kind of `RuntimeError` that a block of `on crash` reads; the error line ending with a colon, the clause
on the line after it, its kind and its function before its condition, `requires of First: xs.Count > 0`,
the two sides of a comparison after it as `check` shows them, `(0 > 0)`, then the trace, which names the
call; and a throw out of the function, or a crash in it, checking no `ensures`)*

Case: [contracts/max.kz](../corpus/contracts/max.kz)

Case: [contracts/requires-fails.kz](../corpus/contracts/requires-fails.kz)
```kurz
int First(List<int> xs) requires xs.Count > 0 => xs[0]

print(First([3]))
mut none = List<int>()
print(First(none))
print("after")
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

### I3 (assumed, §13) What a condition may call

A condition may call any function, evaluated each time its clause is reached, as Rust's `assert!` is,
but for a call that waits on an actor, since another message gets in while it waits (§6), and a `mut`
argument, which changes what the function's caller or body reads. This build says `not supported` to
those two: to a message to an actor that a condition sends, of its own or through a function or a method
of the file it calls, at any depth, and, since that walk reads no body of a lambda value, to a call of a
lambda value there and to a lambda value passed to a call of `std/` or of the build, as J14 refuses each
in the block of `retry`, while a lambda literal passed to such a call is read where it stands; and to a
`mut` or a `move` argument in a condition. *(assumed, §13: Q6 (c) of the product pass of issue 662,
comment 7365843709, and the build's readings of J14's walk)*

No case: a condition that calls a function takes no form beyond I1's, and what the rule refuses this
build says `not supported` to, which no case expects.

### I4 (assumed, §13) Where a contract may stand

A contract stands on a function, on a method of a class or of an actor and on a constructor, and not on
a lambda, which has no place for one, nor on a method of an interface, whether a contract is part of a
function's type standing open (§14). An `ensures` of a function with outcomes (§5) reads in `result`
the success value, and is checked at a return of it alone, as Code Contracts' `Ensures` holds on a
normal exit. This build reads a contract on a function of the file alone and says `not supported` to
one on a method of a class, of an actor, of a `data` type or of an interface, on a constructor and on a
`naked` function, whose body is its every instruction (R12), to an `ensures` of a function with
outcomes, and to an `ensures` that reads a parameter written `move`, which the body may have moved.
*(assumed, §13: Q5 (a) with (d) and Q7 (a) of the product pass of issue 662, comment 7365843709)*

No case: every form the rule names beyond I1's is one this build says `not supported` to.
