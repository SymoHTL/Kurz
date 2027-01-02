---
name: a-wait-stands-before-the-code-it-waits-for-can-run
description: An actor hands the block of its `attempt` to a child and stored that it waits for that child only after the child had its message; on worker threads the child's call could follow the wait line before that wait stood, or beside the actor's own walk, so that the actor closed the loop and crashed outside its `attempt`: 85 of 2000 runs on twelve threads ended with `callee-crashed` where the arm takes a `deadlock`.
metadata:
  type: feedback
---

## What happened

The block of an `attempt` runs as a child of the actor (U46). The actor queues the child's one message (`Queued`) and
waits for its reply (`Answer`), and every wait follows the wait line from its call to find a loop (U60, U61). `Answer`
stored the wait, so that it stood only after the child was awake. On one thread the child runs when the actor parks, and
its own call is the last wait of a loop through both, so that `deadlock` is raised in the block and an arm of the
`attempt` takes it. On worker threads the child could run at once: its walk found an actor that waits for nothing, and
the actor's walk, made after it, closed the loop in the code around the `attempt`, which no arm covers. Where both
walked at the same moment, either raised.

The job `compiler-windows` of pull request K1192 met it on 2026-12-29 in `actors/when-wait-line.kz` (run 52581641911),
which printed nothing there. On twelve threads on Linux the smallest program of issue K1214 ended so in 85 of 2000 runs.

## What holds now

`Queued` stores the wait for the child of an `attempt` in the header of the activation before it pushes the message, and
`Answer` follows no line from it: every other wait of a loop through it comes after it, so the walk of one of those finds
the loop. `ThreadsTests.A_loop_that_a_call_in_an_attempt_closes_raises_in_the_block_whichever_of_the_block_and_its_actor_waits_first`
puts a pause before the actor's wait, and in a second runtime one between the child's wait and its walk, so that each of
the two orders comes in every run.

## The rule to take from it

A word that says "I wait for you" is written before the message that lets you run, wherever the other side reads the
word. And a case that fails in one run of many on a loaded machine is run some thousand times on many threads here first:
`print` of nothing with exit code 1 was no fault of the memory, though the fenced run reported it.
