---
name: a-tree-whose-types-reach-a-union-by-many-paths-slows-the-checker
description: A walk over types that marks a type as seen only on the path it walks reads that type once for every path into a union, exponential in a tree of types; the C# checker's walk of the types that can hold a function did so before pull request K826 (issue K821), stage 1's `Measure` did so before it kept each size for the build (issue K838), and the C# emitter's `Measure` and eight more walks of the C# compiler did so before each read a type once (issue K928), as did stage 1's of what a type holds (issue K1122), and code written for a type inside each type that holds it grows alike (issue K1123), and a question about an expression that asks twice for the type of a part doubles with each level of the parts (issue K1159); a change that adds to stage 1's tree a field that reaches `Expr` gives the line `check` of `kurz build --timings` before and after it
metadata:
  type: feedback
---

## What happened

The C# checker asks of every type whether it can hold a function (`HoldsFunction` and `DataHoldsFunction`,
`compiler/Kurz.Compiler/Semantics/Checker.Reads.cs`). Its walk marked a data type as seen on the path it walked and not across
paths, so that it read a data type once for every simple path from the type it starts at into a union (issue K821). A tree of
types whose cases reach one union by many fields multiplies the paths: issue K821's table, of trees of 7 to 12 types, runs from
0.53 s to 53.20 s of the check (53.20 s logged as `check 53195.1 ms`).

Stage 1's own tree, `compiler/kz/syntax.kz`, is such a tree: its expressions are a union, `Expr`, whose cases hold `Expr` in
their fields. A member's call that held a list of expressions and a string whose parts held an expression each added paths into
`Expr`, and the C# compiler's check of stage 1 grew slower with them, from 7.1 s to 86.2 s (issue K821). The build of pull request K831
keeps a hole of a string as its source text and a member's call as a call of `.`, which add no path.

Pull request K826 fixed the C# checker's walk: it keeps every data type and class it met for the whole question, as rustc answers
`needs_drop` once per type through its query cache, and issue K821 is closed. Stage 1's `Measure`, which sizes a data type by
its fields for the room of a union, had the same shape (issue K838): a tree of 27 data types that each hold two of the one after
it took 13.7 s of stage 1's check, and each type more doubled it, where the C# compiler's check of it ends in about a second. The
fix of issue K838 keeps the size of each `data` type and union for the build, as rustc's `layout_of` answers each type once
through its query cache, and stage 1's check of 24 to 40 such types took 22 to 27 ms with it (2026-12-17).

The C# emitter's `Measure` (`compiler/Kurz.Compiler/Emit/Layout.cs`) had it too, and asked at every value of a union: 16 named
unions that each hold the one before them in two of their cases took 3 s to emit, and 20 had no end within 40 s (issue K928). It keeps
the size of each `data` type and union for the module. With the sizes kept, 20 such unions still took up to 5.6 s and 40 had no end
within 100 s: the emitter's questions whether a type holds a counted value, a part of a release's walk or a counted block walked every
path too, and so did five of the C# checker's: whether a value is copied, has a text, holds a raw pointer and holds a counted reference,
and how deep a type argument nests.
A walk that takes a type off its path on the way back is the sign: `RemoveAt`, or `Remove`, after the fields were read. The path alone
is right where a type met again means that a value holds one of its own type; a second set beside it holds the types read.

Stage 1 asked the same questions with no set at all (issue K1122): a program that holds a value of a union of 17 such types took it 3.0 s, and
one that passes the value beside itself 5.8 s. It keeps each answer for the build, by the type's name, once every type has its fields.

What is written for a type inside each type that holds it doubles in the same way, in memory as well as in time. Stage 1 wrote the text of a
value and its `==` where they were used, those of the fields inside those of the value (issue K1123): `print` of a union of 14 such types was
a module of 180 MB, and 17 did not fit 1 GB. A type that holds a named union, or a `data` type with fields that is no counted block, has a
function of the module for each since, as every type has in the C# emitter; those of a block were functions before. A function that serves
every statement knows the line of none: a call in it whose place shows in an error takes that place from the statement (issue K1137, a crash of
an actor whose `Text()` such a function calls).

A question about an expression has the same shape with no type in it. Stage 1 finds the type of an argument of a generic function before it reads
the argument, and asked twice where the argument is a call, once through a function whose answer it dropped (issue K1159). Each call inside
another did the same, so `W(W(W(1)))` of a generic `data W<T>(T V)` took twice the time with each level: in issue K1159's runs of 2026-12-29 14 levels
0.36 s, 18 levels 6.6 s, and 27 had no end within 120 s. The operand of a `-` was asked for up to four times, that of a `*`, the left side of `??` and
the receiver of a method that a hasher's or a `TextBuilder`'s shares its name with (`a.Finish()`) twice. With each part asked once, a check of 24
levels took 8 ms and one of a single level 3 ms, the start of the command in both (runs of 2026-12-31).

## What to do

- A walk over types answers each type once for the whole question, with a set or a map kept for it, not only on the way.
- A function that recurses over an expression keeps the answer for a part in a variable, and asks again for none.
- Code written for a type calls a function for each type it holds, one function for each type in the module.
- A change that adds to stage 1's tree a field that reaches `Expr` gives in its description the line `check` of
  `kurz build --timings compiler/kz` before and after it.
- Gate: `compiler-tests`
  (`CheckerTests.What_an_argument_keeps_is_read_with_each_data_type_and_class_once_so_a_union_of_twenty_that_hold_lists_of_it_is_checked_at_once`)
  for the C# checker's walk of what can hold a function; `compiler-tests`
  (`CheckerTests.A_question_about_a_type_that_holds_each_type_in_it_twice_reads_each_of_them_once`) for the five of issue K928;
  `compiler-tests` (`EmitterTests.The_size_of_a_union_that_holds_another_in_two_cases_is_read_once`) for the C#
  emitter's; `compiler-tests` (`SelfHostTests.Stage_1_s_own_tests_pass_under_kurz_test`, stage 1's test blocks of
  a union of 40 data types that each hold two of the one after it, of 20 types that each hold the one before twice, and of the module of 14
  such types, and of calls, of `-`, of `??` and of chains of calls in 40 levels) for stage 1's `Measure`, its other walks, the functions of its texts and equalities, and the type of an
  argument; `compiler-tests` (`RunTests` for
  `actors/interface-text-crash.kz`) for the place of a call in a text.
