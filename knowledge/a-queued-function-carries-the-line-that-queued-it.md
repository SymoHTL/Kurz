---
name: a-queued-function-carries-the-line-that-queued-it
description: The emitter emits a lambda, a class's defaults and a constructor from their queues after the function that made or first needed them, and they took the line of the function emitted before them; once pull request 579 queued functions of the runtime at line 0 after the program's last statement, a streamed response's lambda was emitted at line 0 and ten tests of the Windows job ended in the compiler's own error (run 44295220997); each now carries the statement it was queued at, and a test of a line puts its target on a line nothing else the program emits stands on, since the mutation that kept the line before the lambda passed twice on a line that happened to be the lambda's own
metadata:
  type: feedback
---

The emitter does not emit a lambda, the defaults of a class's body or a constructor where the
program makes or first needs them: it queues them and emits each after the function it was queued
in (`Emitter.cs`, `Emitter.Lambdas.cs`, `Emitter.Classes.cs`). The line the emitter stands on while it
emits a function is the line the code of `std/` that the function reaches carries: a side of a
conditional there that a test of a set guards is a function of its own, named and placed in the line
tables at that line (T40, R18), and the code a lambda's body reaches is emitted with the lambda. Up to
pull request 801 it was also what a refusal of the build named, while a build for Windows said `not
supported` at the statement whose code reached standard input or a program run (S11, W1).

Before pull request 579 a queued lambda, class's defaults and constructor took the line of the
function emitted before them. Pull request 579 added functions to the runtime that are queued at
line 0 after the program's last statement, so that on its first head a streamed response's lambda
was emitted at line 0, which no refusal can name: the build ended in the compiler's own error,
"std/std.kz:9069: the emitter does not lay out a call on a file or a socket", in ten tests of the
Windows job (run 44295220997, comment 6978086731). Since 579's head `3554b1a0` each carries the
program's statement it was queued at, as a queued function of the program does.

The trap in the test: the mutation that keeps the line before the lambda (`origin = lambda.Origin`
put back) passed twice in the theory's first row, the program of the Windows job's failure, since the
function emitted just before the lambda, an `std/` class's defaults emitted at their own line, stood
on the lambda's own line. The row `lambda` puts a lambda whose body alone reaches `std/` at a line no
other part of the program stands on, and only that row turned the mutation red. A test of the line a
construct is emitted at puts its target on a line that nothing else the program emits uses, so that
the line of a neighbour cannot pass for it.

`HttpResponseTests.A_guarded_side_in_the_write_a_lambda_reaches_carries_the_line_of_the_statement_that_made_the_lambda`
holds the five rows: `first`, `lambda`, `capture`, `default` and `constructor`. On the theory of the
refusal that pull request 801 took out, `lambda`, `capture`, `default` and `constructor` were each red
under the mutation of their own enqueue or emission (579's description, "Tests"); `first`, whose line the lambda's mutation passed, is red under the mutation that gives
a lambda that reads no variable the line 0 in its enqueue (`Origin = origin` to 0 in `Emitter.Lambdas.cs`), run
on 2026-11-18 on the tree of pull request 584's commit `dc1fe751`, whose `Emitter.Lambdas.cs` is that of
581's squash `3993b7ee`, which turned `first`, `lambda`, `default` and
`constructor` red, each of those runs on the test's earlier form, whose rows held the refusal of a call
on a socket. Since a call on a socket, a read of standard input and a program run build for
Windows (issue 775, pull requests 800 and 801), no refusal of that build is left to name the line, and the
theory reads it in the IR: the build is given Linux's library with the writes of a response starting
with a side of a conditional that a test of SSE4.1 guards (`HttpResponseTests.GuardedWriteLines`),
whose function's name and subprogram carry the line. On 2026-12-13, on that theory, the lambda's
mutation turned `lambda` red (line 0 for 2) and the mutation of the enqueue turned `first`, `lambda`,
`default` and `constructor` red, as on the refusal. On 2026-12-14, on the same theory, the mutation of
the enqueue of a lambda that reads a variable (`Origin = origin` to 0 in the second enqueue of
`Emitter.Lambdas.cs`) turned `capture` red alone (line 0 for 3).
