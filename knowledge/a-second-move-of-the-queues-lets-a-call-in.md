---
name: a-second-move-of-the-queues-lets-a-call-in
description: On the worker threads of section 6 (U35), the take that goes on with an activation whose reply is set moves the actor's queues a second time, for a crash's signal, and that move can put a call of the waiting chain on the activation's side list, which nothing read any more; the activation ended, `Run` dropped the list with it, and the call stayed without an answer, 20 of 20 runs of the test's program on four threads (issue K1142, 2026-12-29); a take acts on all that its last move brought
metadata:
  type: feedback
---

A call of the chain that an actor waits in goes on the side list of the actor's top activation
(`Moved`; U17), and the take starts it above that activation before the activation goes on. `RunTake`
moves the queues, starts what stands on the side list, and reads the reply of the activation. Where it
is set, it moves the queues again, so that a signal pushed before the fall that set the reply is taken
first. Up to issue K1142 it read only the front of the inbox after that second move. A call that came
between the two moves stood on the side list by then, and the activation went on past it.

Where the activation waited again, or another one stood under it, the next look at the side list found
the call (`Ready`, `Run`). Where it was the actor's only one and ended, `Run` gave its stack back and the
list with it. Nobody held the message any more, so its caller waited up to its bound and crashed with
`call-timeout`, or the top-level code found nothing left to run and raised `deadlock`.

It takes a chain that runs in more than one place, which `send`s inside the chain make. Two calls of one
`parallel` block did not meet it in 1,000,000 rounds. The store of issue 35 met it with eight workers
in one chain, in one of 24 runs of 1600 blocks, and the crash named the caller's line, 5 seconds after
the call was lost. `RunOne`, the take on one thread, moves the queues once, so every run on one thread
passes.

Gate: `ThreadsTests.A_call_let_in_as_the_wait_of_its_chain_ends_is_answered_on_worker_threads`, whose
program failed in 20 of 20 runs on the runtime before the change.

**How to apply:** a function that moves the queues reads, after its last move, every list the move can
fill: the inbox's front for a signal, and the side list of the top activation. A new early return or a new
move in `RunTake` is read against both. A call that times out while its callee answers others is looked
for in the callee's lists first, not in its load.
