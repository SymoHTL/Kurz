---
name: a-call-the-emitter-makes-by-name-is-no-call-of-the-tree
description: The emitter calls a function of std/ by its name for a built-in call of the program, and the walk of the throw sets reads the program's tree, so a throw of that function is in no set until the walk has an edge for the call; `SecureRandom.Key(-1)` under `attempt` ended the whole program so
metadata:
  type: feedback
---

A built-in call has a kind of its own in the checker (`CallKind`), and the emitter turns it into a call of a
`pub` function of `std/` that it finds by name (`StdFunction`). `ThrowSets`, which gives a crash's `Reason` its
type, walks the program's tree and `std/`'s: it follows a call of a function or a method, and for a built-in call
it knows only the functions the program hands it. What the function behind the call throws is in no set.

`SecureRandom.Key` and `SecureRandom.Bytes` (H11) came to the branch of pull request K1112 so: `SecureBytes` throws a
text for a count below 0, the `Reason` of a block with such a call held the runtime's type alone, and the program
that caught the crash with `attempt` ended in the library's own error, "the runtime raised `thrown`, which no row of
the run-time table names". The corpus case of a negative count found it. `AesGcm.Encrypt`, a class of `std/` whose
methods the walk follows, never had the defect.

A function of `std/` that throws and that the emitted code calls by its name takes an edge in the walk, as
`CallKind.SecureRandom` has.

Found on 2026-12-28 on the branch of pull request K1112; what the gate leaves out was found by the round of pull
request 1117, 2026-12-29.

**Gate:** `compiler-tests`
(`ThrowSetTests.The_functions_of_std_that_the_emitted_code_calls_by_name_and_that_throw_are_the_ones_named_here`, which
lists each `pub` function of `std/` that throws and stands outside a type, so that a new one fails until somebody
decided on its edge, and `ThrowSetTests.A_call_for_random_bytes_throws_what_the_function_of_std_behind_it_does`). It
leaves out the functions of a type, `Uuid.New` among them, since the program's own tree calls those and the walk
has the edge from there. One that the emitter alone calls would pass it unseen: `judgment step`.
