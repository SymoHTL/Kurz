---
name: a-file-call-inside-the-scheduler-runs-the-scheduler
description: A call on a file made by the runtime while the scheduler takes an actor, or inside a message between two of its steps, is handed to the pool of threads for blocking calls (`Handing`, `BlockingOffloads`), and its wait runs the scheduler or parks the actor; on 2026-12-28 the write of each choice of `kurz test --explore` made a choice of its own without end, and inside a message it changed the order it wrote down
metadata:
  type: feedback
---

`sys.WriteFile`, `sys.OpenFile` and the other calls on a file ask `BlockingOffloads` whether an actor could
run while they wait. Where one could, the call goes to the pool of threads for blocking calls and its code
waits (`BlockingWaited`): with no message running, in the loop of the top-level code, which takes actors;
inside a message by parking the activation. Code of a program wants that. Code of the runtime that stands
inside the scheduler does not.

`kurz test --explore` (Y22) writes each choice of its run to a file as the scheduler makes it (`Chosen`). Its
first build, on 2026-12-28, called `sys.WriteFile` there and failed in two ways:

- the write in a take of the run queue (`DrawnTake`) waited in the top-level code's loop, which took an actor,
  which wrote a choice: the process ended with `stack-overflow` after some 5 seconds, at another line of the
  runtime in each program, since the frame that no longer fits is any of the loop's;
- the write in a message parked the sender, so that the run had another order than the one it wrote, and a
  walk over a test with two senders ended after 4 orders, none of which showed the defect the test holds.

The second is the worse one, since nothing failed. What showed it was a probe whose every check fails, so that
each run prints what its order gave.

`BlockingOffloads` answers 0 while a choice is written (`choiceWritten`), on Linux and on Windows, so that the
write is made on the thread that chose. Gate: `compiler-tests` (`ExplorationTests`; the program of its test of
a sender inside a message, run by hand, ended with the overflow before the change). Another call on a file inside the scheduler:
review rule "compiler".
