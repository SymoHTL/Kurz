---
name: a-reply-set-before-an-end-wakes-the-waiter-first
description: On the worker threads of section 6 (U35), the child of an `attempt` and the child of a statement of a `parallel` block set the reply of their one message before their end ended their children, and the code the reply woke called an actor the child spawned while that actor still ran; 2 of 3000 runs of `parallel/spawn-ends.kz` and 5 of 3000 runs of the same shape through `attempt` printed the actor's answer in place of `actor-gone` (issue K693, 2026-12-02); an end that the waiter's first act reads is made before the reply that wakes it
metadata:
  type: feedback
---

## What happened

The child of an `attempt` ends after its one message (`AttemptNew` sets its ENDING bit), and so does
the child of a statement of a `parallel` block, which `ParallelNew` builds with the same bit. Its end
ends its children (U13): `Run` reads the bit once the activation returned and calls `EndActor`, which
calls `EndChildren`. The message's function, emitted by `AttemptRun` and `ParallelRun`, sets the
reply (`Replied`) before it returns, and the reply wakes the code that waits. On one thread the woken
code runs only once the child's thread let go of the child, after its end. On worker threads it runs
at once on its own thread, and its call of an actor the child spawned can reach that actor before the
child's thread reaches `EndChildren`.

A run of the whole suite met it in `parallel/spawn-ends.kz` on 2026-12-01 (issue K693), and the
`gates` job of pull request K699 met it on 2026-12-02. A probe on four
worker threads, with 3000 runs of each program built from `main` at 52e0c864, gave `actor-gone` in all
but 2 runs of that case, and in all but 5 runs of
`w = attempt { spawn Worker() } else { Crashed c => spawn Worker() }` followed by `print(w.Get())`.
Each of the other runs ended with exit 0 and the actor's answer.

Since pull request K701 the message functions end the child's children before they take the reply off
the message (`ChildrenEnded`), and the child's end finds none left.
`ThreadsTests.An_actor_a_statement_of_a_parallel_block_spawns_has_ended_when_the_code_after_the_block_calls_it_on_worker_threads`
and `ThreadsTests.An_actor_the_block_of_an_attempt_spawns_has_ended_when_the_code_after_the_attempt_calls_it_on_worker_threads`
make the old order in every run: their edit of the runtime has the child's thread wait 50 ms between
the message and the end.

The crash path set its reply before the end of the children too, for the crash of any actor: `Fall`
answered the call each activation runs, `callee crashed`, in its loop over the activations, and ended
the children after that loop (issue K700). For the child of an `attempt`, a reference to an actor the
block spawned reaches the code that waits only through another actor: a probe whose block hands such an
actor to another actor and then throws, on four worker threads, ended with exit 0 in 2 of 3000 runs on
2026-12-02, built by a compiler whose runtime was `main`'s at 52e0c864. `Fall` ends the children
between two loops: the first does what each activation needs before that end, and the second answers
the calls. The swap of a reply goes with its answer: a child that waits on a call to the falling actor
and falls at the same moment waits in its own fall for the answer of a reply its callee swapped first,
while the end of the children waits for that child's hold.
`ThreadsTests.A_caller_a_crash_s_answer_wakes_on_worker_threads_finds_the_children_of_the_crashed_actor_ended`
makes the old order in every run: its edit of the runtime has the falling thread wait 50 ms after each
answer.

## How to apply

- Before a reply, a signal or a store wakes a waiter, read what the waiter's first act reads, and make
  each end, free or count it reads before the wake. An end that the thread of the replying actor, the
  child whose reply wakes the waiter, makes after the wake is a race on worker threads, however short
  the gap.
- Hold the order with a test whose edit of the runtime widens the gap in every run, as
  [a free a parked thread holds is made by no thread](a-free-a-parked-thread-holds-is-made-by-no-thread.md)
  does, and prove the test red by taking the fix out.

## What catches it

`compiler-tests`, the gate that the jobs `suite` run on Linux, through the three tests named in "What
happened", for the child of an `attempt` and of a statement, and for a crash. `ThreadsTests` runs no
program on Windows, where its `Ran` gives null (read on 2026-12-02), so `compiler-windows` runs none of
them, and `compiler-arm` runs none either: the filter of `tools/compiler_gate.py --arm` (`ARM_FILTER`)
names no test of `ThreadsTests`. Another reply set before an end that its waiter reads is a
`judgment step` of the review.
