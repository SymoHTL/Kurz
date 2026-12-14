---
name: an-edit-of-a-heap-s-record-moves-the-runtime-s-distance-to-it
description: The runtime finds an actor's heap 192 bytes before its state (`state - 192` in `runtime/common/runtime.kz`, among them `Emptied`, `FallAnswering` and `EndActor`), its state 144 bytes into the heap's first block, so an edit of `std/std.kz`, or a test's edit of the runtime's text, that grows a heap's record before its first block moves that distance with it, as `ActorTests.HeapBlocksFor` edits " - 192" to " - 208"; on 2026-12-13, in pull request 810, the edit that added the count of blocks without it gave the free and the reset of an actor's heap a place 16 bytes into its record, and five tests of `ActorTests` ended with the signal 139
metadata:
  type: feedback
---

The runtime finds an actor's heap 192 bytes before its state: `state - 192` in
`runtime/common/runtime.kz`, among them `Emptied`, `FallAnswering` and `EndActor`. The state stands
144 bytes into the heap's first block, which follows the heap's record. An edit of `std/std.kz`, or a
test's edit of the runtime's text, that grows a heap's record before its first block moves that
distance with it, as `ActorTests.HeapBlocksFor` edits " - 192" to " - 208" beside the word it adds to
the record.

On 2026-12-13, in pull request 810, the edit of `HeapBlocks` that added the count of blocks to the
record without that move gave the free and the reset of an actor's heap a place 16 bytes into its
record. The walk of the handles, which reads the heap's table of size classes from the record, read
the count as that table, and five tests of `ActorTests` ended with the signal 139; they passed with
the walk switched off.

**Why:** the distance is a number written in the runtime's text, not a field the record's layout
gives, so nothing moves it with the record but the edit itself.

**How to apply:** a change or a test's edit that adds a word to a heap's record before its first
block edits every `state - 192` of the runtime in the same change; a test through such an edit that
ends with the signal 139 reads the distance first.

Gate: `compiler-tests`, whose tests through such an edit end with the signal 139 where the distance
stays.
