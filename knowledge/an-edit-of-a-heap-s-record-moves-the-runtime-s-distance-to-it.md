---
name: an-edit-of-a-heap-s-record-moves-the-runtime-s-distance-to-it
description: The runtime finds an actor's heap 208 bytes before its state (`state - 208` in `runtime/common/runtime.kz`, among them `Emptied`, `FallAnswering` and `EndActor`), its state 160 bytes into the heap's first block, so an edit of `std/std.kz`, or a test's edit of the runtime's text, that grows a heap's record before its first block or an actor's words before its state moves that distance with it, in every form it is written in, as `ActorTests.HeapBlocksFor` edits " - 208" to " - 224"; on 2026-12-13, in pull request K810, the edit that added the count of blocks without it gave the free and the reset of an actor's heap a place 16 bytes into its record, and five tests of `ActorTests` ended with the signal 11
metadata:
  type: feedback
---

The runtime finds an actor's heap 208 bytes before its state: `state - 208` in
`runtime/common/runtime.kz`, among them `Emptied`, `FallAnswering` and `EndActor`. The state stands
160 bytes into the heap's first block, which follows the heap's record. An edit of `std/std.kz`, or a
test's edit of the runtime's text, that grows a heap's record before its first block moves that
distance with it, as `ActorTests.HeapBlocksFor` edits " - 208" to " - 224" beside the word it adds to
the record.

On 2026-12-13, in pull request K810, the edit of `HeapBlocks` that added the count of blocks to the
record without that move gave the free and the reset of an actor's heap a place 16 bytes into its
record. The walk of the handles, which reads the heap's table of size classes from the record, read
the count as that table, and five tests of `ActorTests` ended with the signal 11 (the exit code 139); they passed with
the walk switched off.

On 2026-12-29 the actor's words before its state grew by 16 bytes, for the calls that wait for a `when` (issue K1110), and the distance went from 192 to
208 in every place that wrote it so. `FreeMade`, which makes the free a worker thread deferred, wrote
it as `link - 136`, the distance less the 56 bytes between the state and its link, and kept the old
one: every such free read the record 16 bytes past its start. A plain and a fenced program printed
what they should; the run of `kurz build --allocator counted` on two threads ended with the signal
11. It is written `state - 208` there too now.

**Why:** the distance is a number written in the runtime's text, not a field the record's layout
gives, so nothing moves it with the record but the edit itself.

**How to apply:** a change or a test's edit that adds a word to a heap's record before its first
block, or to an actor's words before its state, edits every `state - 208` of the runtime in the same change, and
then looks for the places that write the distance from another word of the actor, as `link - 136` was, by the names of those
words; a test through such an edit that ends with the signal 11 reads the distance first.

Gate: `compiler-tests`, whose tests through such an edit end with the signal 11 where the distance
stays.
