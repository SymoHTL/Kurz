---
name: an-error-line-on-standard-error-is-no-atomic-write
description: The runtime wrote the error line of an exception and each frame of its trace in pieces, one write call for each of `error: `, the id, ` at `, the file, `:`, each digit and the line's end, so that another thread's line, an actor's crash line written whole, landed inside one (issue K765, 2026-12-11, 3 of 200 runs of `corpus/actors/sleep-within.kz` on worker threads). Since pull request K1124 (2026-12-27) each is built first and written in one call, in 512 bytes of the stack and in a page of the trace's reader; a text too long to stand beside its error line is a call of its own, so a check of standard error still finds a crash line wherever it starts. A pipe joins write calls and hides the defect: a test reads them apart through a socket of packets
metadata:
  type: feedback
---

A line that takes more than one write call is a line another thread can split. The runtime's crash path (`Raise`,
`Throw` and `Ends` in `runtime/common/runtime.kz`, the trace in `runtime/linux/linux.kz`) wrote its error line in one
call for each of its parts, and one for each digit of the line's number, with no lock of standard error, where `print`
and `eprint` hold the lock of their stream for a line (`StreamLock`). A line another thread writes whole, the log line
of an actor's crash (U24), landed between two parts:

```
error: call-timeout at sw.kz:2026-12-11T18:51:09.457Z Error Napper{chain=0fa96b703b468243c52b329addd93e02}: Kurz.Actor: Napper#1 crashed: call-timeout at sw.kz:8
15
  at main in sw.kz:15
```

That was `corpus/actors/sleep-within.kz` (issue K765): the callee's sleep is cut at the deadline of its chain, which is
the deadline of the top-level code's call, so the callee's crash and the caller's `call-timeout` come at one moment. In
200 runs on worker threads, 3 wrote the crash line inside the error line.

A lock is no way out of it: a fault or a refused allocation inside the write takes the same path again and would wait
for the lock its own thread holds. The line is built first, with no allocation, and handed over in one call: the error
line with its text in 512 bytes of the stack that raised (`ErrorLine`), as Rust's panic hook builds its message
(`library/std/src/panicking.rs` of the Rust repository, read on 2026-12-27), and a frame in a page of the trace's
reader, which it maps from the system (`TraceBytes`).

## What a check of standard error does

- It finds a crash line wherever it starts, not only at the start of a line. An error line and its text share 504 of the
  512 bytes, whose other 8 hold their count. Where the two do not fit, the error line goes out in a call of its own
  and the text in another, which takes the line feed along for a text of up to 503 bytes; a longer text leaves the
  line feed to a third call. Another thread's line can stand between any two of those calls. The corpus runner's
  `CrashLine` (`compiler/Kurz.Compiler/Build/CaseRunner.cs`) has no anchor, and E3 says so (`reference/12-errors.md`).
- A frame of the trace is written in parts where the system refuses the reader's pages, whose every frame is
  `<unknown>` then.
- A test of the write calls gives the program a Unix socket of packets (`SOCK_SEQPACKET`) as its standard error, which
  keeps one call's bytes from the next one's. A pipe or a file joins them, so a comparison of the text passes with one
  call and with twenty.

Gate: `compiler-tests` (`TraceTests.An_error_line_with_its_text_and_each_frame_of_the_trace_are_one_write_call_each`) on
Linux for the error line, a text on both sides of the room's size and the frames of a raise and of a stack overflow;
another line the runtime writes on standard error: review rule "compiler".
