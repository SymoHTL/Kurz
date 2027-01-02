---
name: an-expression-asked-twice-for-its-type-doubles-with-each-level
description: a function that finds the type of an expression by asking for the types of its parts, and asks one part twice, doubles its time with each level of a nest; stage 1's `Bindings` asked a call argument of a generic call twice and `OwnOrApart` the operand of `-`, `*` and `~` two to four times, before issue K1159 was mended; a program with few levels does not show it
metadata:
  type: feedback
---

## What happened

Stage 1 finds the type of an argument before it reads the argument (`OwnOrApart`, `CallGives` and `Bindings`, `compiler/kz/calls.kz` and
`compiler/kz/generics.kz`), and each of them asks the same of the parts of the argument. `Bindings` asked an argument that is a call by both
of the first two, of which the second answer replaced the first, so that `Same(Same(n))` was read twice as often with each level: the check of 16
calls inside one another took 2251 ms, and 6 with one question each (2026-12-31, x86-64). An operator's arm wrote its question into each
condition that reads the answer, as `u.Op == "-" && (ArgumentType(e, u.Operand) == IntType() || ArgumentType(e, u.Operand) == LongType())`:
14 of `Same(~` around a `Secret<int>` had no end within 8 s, and took 9 ms with the answer in a variable.

`WayType` (`compiler/kz/places.kz`) asked for the way before an index twice, and `CallGives` the type of what is indexed once for the item of
a list and once for that of a secret one (`SecretGives`), so that `t.Kids[0].Kids[0].Up()` with 16 indexes took 5309 ms to check and 25 with 8
(2026-12-31, the round of pull request K1307); with the first mended alone it still doubled.

The programs of the suite did not show it: a nest in them has two or three levels, and the time is that of one more line.

## What to do

- A function that asks a question of the parts of an expression keeps each answer in a variable and asks once a part, on every way through it.
- An answer that a second question replaces is not asked for: the test of which question holds stands before both.
- A test of it is a nest whose doubled reading has no end within any window, 40 levels, and no smaller one with a bound of time. Twelve levels
  of `Same(` fit a main stack of 1 MiB, as Windows has it, and 16 do not (issue K958), so that the test asks for 4 there: a level of two of its
  rows, `Same(Box(` and `Same(Holder(`, holds two calls, and 4 levels are 8.
- Gate: `compiler-tests` (`SelfHostTests.Stage_1_asks_each_of_40_levels_of_an_expression_for_its_type_once`), on Linux, for a
  call in a generic call, for `-`, `~` and `*`, for the left side of `??`, and for the way before an index; that a new arm asks once is a `judgment step`.
