---
name: an-error-line-on-standard-error-is-no-atomic-write
description: The runtime writes the error line of an exception in pieces, one write for each of `error: `, the id, ` at `, the file, `:`, the number and the line's end, and the frames of its trace in pieces too, with no lock of standard error, so that another thread's line, an actor's crash line written whole, can land inside the error line or a frame (issue 765, 2026-12-11, 3 of 200 runs of `corpus/actors/sleep-within.kz` on worker threads); a check of standard error finds such a line wherever it starts, never at a line's start alone
metadata:
  type: feedback
---

The error line of an exception (`Raise`, `Throw` and `Ends` in `runtime/common/runtime.kz`) is
written in pieces: one write for `error: `, one for the id, one for ` at `, one for the file, one
for `:`, one for the line's number and one for the line's end. The frames of the trace are written
in pieces too. Standard error has no lock for them, where `print` and `eprint` hold the lock of their
stream for a line (`StreamLock`). A line another thread writes whole, the log line of an actor's
crash (U24), can then land between two pieces:

```
error: call-timeout at sw.kz:2026-12-11T18:51:09.457Z Error Napper{chain=0fa96b703b468243c52b329addd93e02}: Kurz.Actor: Napper#1 crashed: call-timeout at sw.kz:8
15
  at main in sw.kz:15
```

That is `corpus/actors/sleep-within.kz` (issue 765): the callee's sleep is cut at the deadline of
its chain, which is the deadline of the top-level code's call, so the callee's crash and the
caller's `call-timeout` come at one moment. In 200 runs on worker threads, 3 wrote the crash line
inside the error line, 175 after it, 7 before it, and 15 wrote none.

## What a check of standard error does

- It finds a crash line wherever it starts, not only at the start of a line. The corpus runner's
  `CrashLine` (`compiler/Kurz.Compiler.Tests/RunTests.cs`) has no anchor, and E3 says so
  (`reference/12-errors.md`).
- It does not split standard error on line ends and then read each line as one write. A line can
  hold another thread's text, and a piece of it can end up on the line after it.
- A test that holds the error line to an exact text, on a program where another thread can crash
  at the same moment, removes that thread's line first. Otherwise it fails in a few runs in a
  hundred.

How the error line and the frames come to be written whole, built first or under a lock that
stays clear of a crash inside the write, is issue 765's question.
