---
name: a-longer-limit-does-not-reach-the-calls-inside
description: a call's message carries the smaller of the call's own bound and the time its chain has left (U36, U44), so `within 60s` on a call shortens the calls inside it and lengthens none; an inner call that names no limit still ends after 5 s, and the actor that worked on it ends with it; the workers of `kurzdb` lost their keeper so to a disk that was slow for 5 s (2026-12-29)
metadata:
  type: reference
---

A caller gave a block of the store `within 60s`. The worker asked the keeper to commit it with a call
that named no limit, which has 5 s (U36). The disk was busy with the writes of other programs, the
write of the commit took longer than that, and the call's deadline had gone along to the keeper (U44):
its wait for the disk raised `call-timeout`, so the keeper crashed in the middle of the commit, the
worker with it, and everybody in that commit heard that nobody knows whether it went in. Two of nine
runs of a measuring program ended so, and the log named the keeper's line at the disk.

An actor that works for a caller through other actors, and may take as long as the caller allows,
names a limit at each of those calls that no caller reaches, an hour in `kurzdb`. The smaller one
holds, so the caller's limit is the one that ends it.

Gate: `compiler-tests` (`PackageTests`, which runs the tests "a commit takes as long as the disk needs,
where its caller gives it the time" and "who comes while the disk is slow waits as long as its own
limit" of `kurzdb`) for the store. For another actor that works for a caller there is none: a
`judgment step`.
