---
name: a-call-made-in-rounds-says-where-it-begins
description: an actor that keeps where a call in rounds goes on from cannot tell the first round of another call from the one after an error or after a caller that went away; `Compact` of `kurzdb` went on with an old call, moved nothing and said that the file was made shorter (2026-12-29); the caller says that it begins, or each round finds its place by itself
metadata:
  type: reference
---

The call that makes the file of a store shorter comes to the store's keeper in rounds, so that others are
served between two of them. The keeper kept how long the file was, the place where it could end and the
key to go on from, and took a call as begun where the length was noted. It noted the length first and then
forced the disk. Where the disk refused that force, the caller heard the error, and the call it made after
that was taken for a round of the first one: there was no key to go on from, so it moved no page, noted the
same length twice and gave that as its result. A caller whose time was over between two rounds left the
same state for whoever came after it.

A method that is called again and again for one piece of work is told which of its calls is the first, or
each round finds its place by itself, as a round of a log's cut in `kurzdb` does, which begins at the first
entry that is there. What an actor notes for the calls to come is noted once nothing before it can fail.

Gate: `compiler-tests` (`PackageTests`, which runs the tests "a call begins anew after one that the disk
refused, and after one that was left in the middle" and "a call that makes a file shorter does not go on
with one that its caller left" of `kurzdb`) for the store. For another actor there is none: a `judgment
step`.
