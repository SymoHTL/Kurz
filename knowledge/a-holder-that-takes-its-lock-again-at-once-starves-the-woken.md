---
name: a-holder-that-takes-its-lock-again-at-once-starves-the-woken
description: A thread that lets go of a lock in a loop, wakes the waiting thread and takes the lock again within a microsecond starves it, since the woken thread needs longer to run; found on 2026-12-30 while the writer of the log lines was built (issue K1247)
metadata:
  type: feedback
---

A thread that writes in a loop lets go of a lock, wakes the thread that waits for it, and takes the lock
again within the same microsecond. The woken thread needs some microseconds to run, finds the lock taken
and sleeps again. Each of these moves is right by itself, no test that waits for an answer fails, and the
wait has no bound but luck.

The writer of the log lines did so with standard error: beside three actors that logged without a pause, a
line of `eprint` took 1.3 ms in the middle and 22 ms at worst, where it had taken 3 µs. Two causes added up:

- The writer took the stream again before the woken thread ran. Since the correction of 2026-12-30 it sleeps between two writes while a
  thread is counted as waiting, for as long as that thread lacks the lock and for 100 µs at most
  (`LogsYield` in `runtime/common/runtime.kz`, the count at 524 of the writer's block).
- Each attempt of the `eprint` asked anew for every line that waited at that moment to be written first, so
  that its goal moved with the flood. Since the same correction it takes the goal once, at the call
  (`LogsRound`), and every attempt keeps it.

What to measure for a lock that one thread takes in a loop: the longest wait of a second thread beside it,
not the mean of the loop. The probe is an actor that takes the time of each `eprint` beside actors that log.
Both causes show only there: the loop itself got faster.

Before a change like this is called done, ask of each wait that is tried again: what does the second attempt
wait for that the first one did not?

Both are a `judgment step`: no test holds the longest wait of an `eprint` beside the writer, since a bound on a
time is red on a loaded machine without a defect.
