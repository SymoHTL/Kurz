---
name: a-tree-whose-types-reach-a-union-by-many-paths-slows-the-checker
description: A walk over types that marks a type as seen only on the path it walks reads that type once for every path into a union, exponential in a tree of types; the C# checker's walk of the types that can hold a function did so before pull request 826 (issue 821), and stage 1's `Measure` did so before it kept each size for the build (issue 838); a change that adds to stage 1's tree a field that reaches `Expr` gives the line `check` of `kurz build --timings` before and after it
metadata:
  type: feedback
---

## What happened

The C# checker asks of every type whether it can hold a function (`HoldsFunction` and `DataHoldsFunction`,
`compiler/Kurz.Compiler/Semantics/Checker.Reads.cs`). Its walk marked a data type as seen on the path it walked and not across
paths, so that it read a data type once for every simple path from the type it starts at into a union (issue 821). A tree of
types whose cases reach one union by many fields multiplies the paths: issue 821's table, of trees of 7 to 12 types, runs from
0.53 s to 53.20 s of the check (53.20 s logged as `check 53195.1 ms`).

Stage 1's own tree, `compiler/kz/compiler.kz`, is such a tree: its expressions are a union, `Expr`, whose cases hold `Expr` in
their fields. A member's call that held a list of expressions and a string whose parts held an expression each added paths into
`Expr`, and the C# compiler's check of `compiler.kz` grew slower with them, from 7.1 s to 86.2 s (issue 821). The build of pull request 831
keeps a hole of a string as its source text and a member's call as a call of `.`, which add no path.

Pull request 826 fixed the C# checker's walk: it keeps every data type and class it met for the whole question, as rustc answers
`needs_drop` once per type through its query cache, and issue 821 is closed. Stage 1's `Measure`, which sizes a data type by
its fields for the room of a union, had the same shape (issue 838): a tree of 27 data types that each hold two of the one after
it took 13.6 s of stage 1's check, and each type more doubled it, where the C# compiler's check of it ends in about a second. The
fix of issue 838 keeps the size of each `data` type and union for the build, as rustc's `layout_of` answers each type once
through its query cache, and stage 1's check of 24 to 40 such types took 22 to 27 ms with it (2026-12-17).

## What to do

- A walk over types answers each type once for the whole question, with a set or a map kept for it, not only on the way.
- A change that adds to stage 1's tree a field that reaches `Expr` gives in its description the line `check` of
  `kurz build --timings compiler/kz/compiler.kz` before and after it.
- Gate: `compiler-tests`
  (`CheckerTests.What_an_argument_keeps_is_read_with_each_data_type_and_class_once_so_a_union_of_twenty_that_hold_lists_of_it_is_checked_at_once`)
  for the C# checker's walk; `compiler-tests` (`SelfHostTests.Stage_1_s_own_tests_pass_under_kurz_test`, stage 1's test block of
  a union of 40 data types that each hold two of the one after it) for stage 1's `Measure`.
