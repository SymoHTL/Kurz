---
name: a-local-that-keeps-a-fields-string-makes-each-append-to-the-field-copy-it
description: An append grows a string in place only where its variable holds the block alone (X16), so a local that keeps the block a field holds, across code that appends to the field, makes each of those appends copy the whole text; stage 1's loop over the tests kept the module's text so, and each test's `Close` copied it, 118 to 143 copies of 10 to 12 MB in a check of its own source (issue 866, 2026-12-17)
metadata:
  type: reference
---

## What happened

Stage 1 builds its IR text by appends in place (X16): a field of `Emit` that holds a text gives its block to a local, holds
the empty string while the local grows, and takes the text back (`Line`, `Global` and `Close` in `compiler/kz/compiler.kz`).
`Generated` emits each test block as a function and drops its text from the module, since a build emits no test (Y7): its
loop kept the module's text in a local, `code = e.Code`, emitted the test and put the text back, `e.Code = code`. While the
loop's local held the block, `e.Code` held it too, so `Close`, which takes `e.Code` into a local of its own and appends the
test's function, found a second holder of the block and made a block of its own for the whole text, once for every test.

A check of stage 1's own source made 118 to 143 such copies of 10 to 12 MB. Past about 11.18 MB, a third of the 32 MiB the
allocator keeps for each thread, a copy finds no kept block that holds it, takes fresh memory from the system and faults on
its whole length, so the time jumped with the size of the module's text and not with any count of names or functions: the
check took 599 ms for the source of stage 1's time types and 342 ms for `main`'s, and 281 ms and 228 ms with the loop's local
holding the block alone (issue 866, comment 7795101850); the IR was the same byte for byte. A program of a data type whose
name is 8001 letters, 2500 assignments of its value, whose IR names the type twice each, and 3000 test blocks makes a module
of 40 MB: stage 1's check of it took 43.1 s with the copies and 188 ms without them, and its test block in `kurz test` 37.1 s
and 183 to 200 ms (2026-12-17).

## What to do

- A local that keeps a field's string while other code appends to that field gives the field the empty string at once,
  `code = e.Code` and then `e.Code = ""`, as `Close` does; where the field must keep its text for the code that runs, each
  append to it is a copy of the whole text.
- A time that jumps with the size of a text, and not with a count of names, is read as a copy of that text first: a copy
  past the size whose blocks the allocator keeps faults on each page it writes.

Gate: `compiler-tests` (`SelfHostTests.Stage_1_s_own_tests_pass_under_kurz_test`, stage 1's test block of 3000 test blocks
after a module of 40 MB, checked within 5 s) for the loop over the tests; another local that keeps a field's string across
an append to the field: `judgment step`, since no review rule names that shape.
