---
name: a-poll-that-says-room-says-nothing-about-a-line
description: The call `poll` answers `POLLOUT` for a terminal with room for one byte, so a blocking write of a line after it still holds the thread; the first way of `print` for a full output (issue K1240) asked a terminal so, and an unread terminal stopped the program. A write that never waits is one on a description with `O_NONBLOCK`, or `pwritev2` with `RWF_NOWAIT` where the file takes that flag.
metadata:
  type: feedback
---

`print` shall hold no thread where its output takes nothing (A1). The first form asked `poll` for
`POLLOUT` and wrote the line where the answer was yes. That holds for a pipe and a line of at most
4096 bytes, since a pipe says yes where a page is free. A terminal says yes where one byte is free,
and the blocking write of the line then waits for the rest: a program whose terminal nobody read ran
neither its other actors nor its blocks of `on crash`, on one worker thread (seen on Linux 6.8 on
2026-12-30, with a pseudo-terminal whose master read nothing for a second). A terminal stopped by
Ctrl-S had looked right before, since `poll` says no there.

What each output takes, on Linux 6.8:

| output | a write that never waits |
|---|---|
| pipe, from Linux 6.4 | `pwritev2` with `RWF_NOWAIT`; `EOPNOTSUPP` before |
| socket | the same |
| terminal | `EOPNOTSUPP` for the flag; a second description of it with `O_NONBLOCK` |
| file on ext4, tmpfs | `EOPNOTSUPP`; not asked, the write waits for no other process |

`O_NONBLOCK` belongs to the open description, which the shell and every other process on the terminal
share, so it is set on no descriptor the program was given. The second description comes from
`/proc/self/fd/1` (`TerminalOwn`), never for the master's side of a terminal, whose path opens another
terminal, and `fstat` at each line tells whether `fd` still names that terminal, which a `dup2` of C code changes.

A pipe could be opened once more too, and is not: a second description of its writing end keeps the
pipe open, so that a reader waits for an end that does not come where C code closed descriptor 1.

On Windows an inherited pipe has no write that never waits. `NtQueryInformationFile` gives the bytes it
takes at once, `WriteQuotaAvailable`, which a read that waits at the other end lowers by its own size, so
that an empty pipe can say 0. A parent that reads its child's output has such a read at nearly every
line. The first form took the 0 for a full pipe and called the mistake harmless, since the line went to
the pool for nothing and never waited on its thread. It was not: a line in the pool is a wait, so that a
deadline that had passed cut it, another actor ran between two lines of one message, and `kurz test`
found runs that did not repeat, 44 tests in the first run of the suite on Windows (2026-12-31). The
bytes the process itself wrote since the pipe was last empty tell the two apart (`PipeOwn`): a pipe that
lacks more than those is empty, and its reader waits. The bytes of a second process that writes into the same
pipe look like such a reader, so that the line can wait on its thread there. And a question can wait itself:
the system answers none on a pipe while a write on the same open pipe waits, and with `2>&1` both outputs of
the process are that one pipe, so that a `print` beside an `eprint` that nobody read held its thread in the
question (read in the code in the round of pull request K1465, on 2027-01-02; Wine, which answers at once, does
not show it). Whether both are one is asked before the first write (`Ways`), and no question is asked beside
a write that can wait (`PipeHeld`). A console says nothing at all, so each of its lines
goes to the pool, and one that a passed deadline cut is looked at until 10 ms after its start (issue K1246).
From the deadline on it was, first: a line that had waited for 300 ms ended in that time once its reader
came, and the cut call wrote on after the line of the caller that its deadline had let go.

The rule: where a call hands work over because it could wait, the case that it would not have waited is
a wrong result, not a slow one, and gets a test on the system whose number says too little.
Gate: `compiler-tests` (`StdoutTests.A_print_after_the_deadline_of_its_code_is_written_where_its_output_is_read`,
`StdoutTests.An_unread_terminal_holds_only_the_print_that_waits_for_it`,
`StdoutTests.An_unread_output_holds_only_the_print_that_waits_for_it`,
`StdoutTests.A_print_goes_where_C_code_moved_its_descriptor`,
`StdoutTests.A_line_beside_one_that_nobody_reads_holds_no_thread_where_both_outputs_are_one_pipe`,
`EmitterTests.A_build_for_windows_gives_a_line_of_print_that_its_stream_may_not_take_at_once_to_the_pool`).
