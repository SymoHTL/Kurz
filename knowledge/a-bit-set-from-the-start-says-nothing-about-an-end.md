---
name: a-bit-set-from-the-start-says-nothing-about-an-end
description: The bit of an actor that is to end after its message is set from the start for the child that runs the block of an `attempt` or a statement of a `parallel` block, so that "was this actor's end asked for" is a question for the actor around the block; and what a running message has to see is written before the wait for that message, since a message whose reads never wait does not end before it sees the bit; and a walk over actors that are not the caller's own children takes a free hold or leaves a mark, and never waits, since the thread that walks may have such a hold itself.
metadata:
  type: feedback
---

## What happened

Issue K1177 let the end of an actor cut its own wait for a connection (U13). The state word of an actor holds the bit
`ENDING`, which the end of its supervisor sets and which the scheduler reads after each message. A wait for a socket that
asked that bit alone would stop every read in an `attempt` at once: the child that runs the block has the bit
from its start, since it ends after its one message (`AttemptNew`, `ParallelNew`), and nobody has asked for its end.

## What holds now

`EndAsked` in `runtime/common/runtime.kz` goes from such a child to the actor around it, up to one that is neither, and
reads the bit there; the policy word of the child, which names its own state, tells the two apart. `EndTold` wakes the
children of an actor whose end was asked for, since the wait stands in the child and the bit in the actor around it.
`actors/end-cuts-wait.kz` holds an actor's own wait, and
`ThreadsTests.The_end_of_an_actor_cuts_a_wait_for_a_connection_in_its_blocks_too_and_no_sleep` the waits in a block and in a statement.

The bit also came too late on several threads. The end of a supervisor took the hold of each child first and set the bit
under it, and a message whose reads never wait, since its peer never stops sending, gives its hold back only at its end: in 5
of 12 runs of 2026-12-29 on four threads it read on until the peer's own time limit. The end sets a second bit, `ASKED`, before it waits
for the hold, and the message counts it while its actor has a supervisor (`Asked`), since the constructor of a `per node`
actor gives its actor to the root under that same hold (`PerBuilt`).
`ThreadsTests.The_end_of_an_actor_stops_a_message_whose_reads_never_wait_on_another_thread` holds it.

The walk that wakes those children (`BlocksTold`) waited for the hold of each, as the end of a supervisor waits for the hold of its
own. A child of a block is no child of the actor that ends, and the walk runs in the turn of any thread, among them the turn of such a
child whose block's function returned: it waited for the hold it had itself. `actors/end-block-with-child.kz` did not end on one thread,
and on four neither, found on 2026-12-31 in the reading of the round of pull request K1169. The walk takes a hold that is free and marks a
child whose hold is not, which the holder reads as it lets go (`HeldOrTold`, `LetGo`), so that no thread waits.

## The rule to take from it

Before a new reader takes a bit as the answer to its question, look at every place that sets it: a bit that means "end
after this message" is also right for an actor that never lives longer. Ask the one whose end the question is about. And
what a running message has to see is written before the wait for that message, not after it. A walk over actors that are not the
caller's own children waits for no hold: it takes a free one or leaves a mark for the holder.
