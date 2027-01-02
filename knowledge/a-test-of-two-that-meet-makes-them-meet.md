---
name: a-test-of-two-that-meet-makes-them-meet
description: a test that starts callers beside one another and hopes that two of them meet in one commit is green where none meets, and one that repeats up to a meeting takes as long as the build and the machine like; hold both at a gate, let a third one's work begin, and leave to chance only which of the two asks first
metadata:
  type: reference
---

A test of `kurzdb` cut a caller whose commit was under way and read what the other callers heard, whose
runs were in the same commit. Nothing asked whether there was such a run, and in three of four runs
there was none (2026-12-29, pull request K1158, as the other numbers here): the test was green and showed
nothing. A second form repeated the cut up to a meeting,
with time limits chosen for the debug build. There it had one within four tries; in the release build
143 tries had none before the test's 60 seconds were over.

The third form makes the meeting. Two blocks begin and wait at a gate. A third commit begins, which
the test's disk counts, and that opens the gate, so that both runs are handed in while the disk is
busy, and go in together after it. Chance is left with one thing, which of the two callers asks
first, about one to one, and the test repeats a round up to 40 times for it, each with another
distance between the two.

So a test of callers that meet counts the meetings and asks for one, and does not wait for them: it
finds what has to be true for a meeting and holds each caller up to that point. Times alone do not
hold them, since a release build and a busy machine move each of them by another amount.

Gate: `compiler-tests` (`PackageTests`, which runs the test "whose run goes in with that of a caller
whose time is over hears that nobody can say whether it is in" of `kurzdb`) for this one. That another
test counts its meetings is a `judgment step`.
