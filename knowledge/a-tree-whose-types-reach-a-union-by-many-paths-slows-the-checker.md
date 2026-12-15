---
name: a-tree-whose-types-reach-a-union-by-many-paths-slows-the-checker
description: The C# checker's walk of the types that can hold a function reads a data type once for every simple path into a union (issue 821), so that a tree of stage 1 whose cases reach `Expr` by more fields, a list of expressions in a member's call and parts that hold an expression in a string, made the C# compiler's check of `compiler/kz/compiler.kz` many times slower; a change that adds to stage 1's tree a field that reaches `Expr` gives the line `check` of `kurz build --timings` before and after it
metadata:
  type: feedback
---

## What happened

The C# checker asks of every type whether it can hold a function (`HoldsFunction` and `DataHoldsFunction`,
`compiler/Kurz.Compiler/Semantics/Checker.Reads.cs`). Its walk marks a data type as seen on the path it walks and not across
paths, so that it reads a data type once for every simple path from the type it starts at into a union (issue 821). A tree of
types whose cases reach one union by many fields multiplies the paths: issue 821's table, of trees of 7 to 12 types, runs from
0.53 s to 53.20 s of the check (53.20 s logged as `check 53195.1 ms`).

Stage 1's own tree, `compiler/kz/compiler.kz`, is such a tree: its expressions are a union, `Expr`, whose cases hold `Expr` in
their fields. A member's call that held a list of expressions and a string whose parts held an expression each added paths into
`Expr`, and the C# compiler's check of `compiler.kz` grew many times slower with them (issue 821). The build of pull request 831
keeps a hole of a string as its source text and a member's call as a call of `.`, which add no path.

## What to do

- A change that adds to stage 1's tree a field that reaches `Expr` gives in its description the line `check` of
  `kurz build --timings compiler/kz/compiler.kz` before and after it.
- While issue 821 is open, it keeps the shape that adds no path: a hole kept as its source, a member's call as a call of `.`.
- Gate: HAZARD (issue 821; no test holds the time of the check).
