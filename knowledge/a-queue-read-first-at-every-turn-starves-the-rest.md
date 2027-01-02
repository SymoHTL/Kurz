---
name: a-queue-read-first-at-every-turn-starves-the-rest
description: A scheduler that reads one of its queues first at every turn runs nothing else while that queue is never empty; two actors that send to each other, or a few whose short sleeps are always over, are enough
metadata:
  type: feedback
---

A worker thread (U35) takes an actor from several queues in an order: those that go on after a wait on it, the slot of the
actor woken last, its ring, the queue of all threads. That order is for speed. Where the first of them can be filled again at
every turn, it decides who runs at all. Two programs of a few lines did it (issue K1176, found on 2026-12-29 while a test of
issue K1114 stood still for five seconds):

- two actors that send to each other: each turn wakes the other into the slot, so that an actor in the ring behind it had no
  turn in three seconds, on two threads and on four;
- twelve actors that compute for a moment and sleep a tenth of a millisecond: one of them is always due, so that a call of the
  top-level code to a new actor ended with `call-timeout`. The look at the shared queue at every 61st turn did not help, since
  it stood behind the read of those that go on.

On one thread both were right, since the actors run there first in, first out, and no case of the corpus runs an actor that is
always ready beside one that waits.

The rule: every queue that is read before another has a bound on its turns in a row, and what a turn reads only now and then is
read before all of them at that turn. Three turns, for the slot and those that go on together (`TurnsAhead`), as Tokio's
`MAX_LIFO_POLLS_PER_TICK` for its slot; the actor of the slot goes to the end of the ring then, or it is starved in its place.
Measure the rows of messages and calls beside it: no row was slower beyond the noise.

Gate: `ThreadsTests.An_actor_with_a_message_gets_its_turn_beside_actors_that_are_always_ready`, on two threads and on four,
both programs red (`call-timeout`) on the scheduler of before.
