---
name: two-actors-that-one-message-sent-to-share-a-chain
description: each `send` in a message starts a branch of the message's chain (U17, issue K1114), so the calls of two receivers of one message wait for each other in a third actor, where they ran mixed before; an actor that waits inside a change still meets a call that comes back in its own branch, and the chain's time limit goes along with every `send` (found 2026-12-28 in the actors of `kurzdb`)
metadata:
  type: reference
---

## What happened

The first tests of the store's actors (`kurzdb/actors.kz`) let eight callers write at the same
time, each started by a `send` of the test. The keeper, which owns the file, crashed on a contract
that no order of whole calls can break, runs of two callers met in one worker, and callers waited
for each other up to their time limit.

U17 let a call into an actor that waits where the call belonged to the same chain, so that
`A.Save`, which waits on `B.Check`, can be asked `A.Load` by it. A `send` carries the chain too.
So the receivers of two `send`s of one message worked at the same time in one chain, and a call of
one of them entered an actor that waited inside a call of the other, which is no callback at all.

A counter whose `Add` waits 1 ms between its read and its write, called 100 times by each of two
actors, counted 200 where the top-level code had sent to both, which makes two chains, and 110
where a message had. With `KURZ_THREADS=1` this program counted 200 both ways, so a run on one
thread did not rule the defect out. It could show it: the first tests of the store ran on one, and
each of the three above came up there, since their keeper waited for a disk that was an actor too.

The statements of a `parallel` block in a message lost updates the same way, though the record had
given each a branch since 2026-11-13, and so did a call that the block of an `attempt` left running
once its crash was caught.

## What holds it

What runs at the same time in one chain runs in branches of it, and an actor that waits lets in
the calls of the branch it waits in, and of the blocks this branch waits for, alone. The gate is
`compiler-tests` with `corpus/actors/send-branch.kz`, `corpus/parallel/statement-branch.kz` and
`corpus/actors/attempt-left-behind.kz`, whose counters lose an add without it on any number of
threads, since their callers come at set times. `PackageTests` runs `kurzdb` with
`KURZ_THREADS=4`, where eight callers write in chains of their own and then in one chain, and
holds the sum of the rows to the count of the blocks.

## What to do

- A call that comes back in the actor's own branch still gets in, as `A.Load` does. An actor that
  waits in the middle of a change and calls out to code that can call it back keeps a
  `mut bool busy`, sets it before the wait, and answers a call that finds it set with a case of
  its own (`Waits` in `kurzdb`). Every way out of the method sets it back, those of an error too.
- A ring of calls that goes through a `send` is a loop and no callback: the wait that closes it
  raises `deadlock`.
- The chain's deadline goes along: work that a called method lets begin by `send`s ends at the
  time limit of that call, 5 s where it names none, though the call itself was over at once. A
  `send` inside it is no way out. What may take longer has to stand in a chain that carries no
  limit (U45): one that a `send` of the top-level code begins, or the chain of an actor's restart.
- On the one thread of `kurz test` (Y12) a statement of a `parallel` runs until it waits, and those
  after it run then (Z8): statements whose calls wait give a test callers that overlap, each in a
  branch of its own, as in `parallel/statement-branch.kz`, and statements that wait for nothing run one
  after the other. It gets callers in chains of their own from actors that crash once and make their
  call as they start again (U22), as `tests-actors.kz` does.
