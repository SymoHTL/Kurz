---
name: the-traps-the-parallel-block-met
description: Pull request K682, which built the `parallel` block, met three traps in its first runs, each fixed before its merge and named in its description alone; a set that keeps the checker from reporting a node twice held a jump from the first of the readings the checker makes of one function's body when a second reading came to it, a case that sleeps stood outside the corpus runner's list of the cases that read the clock and failed the Windows job, where a build said not supported to the sleep, a list gone since issue K775, the rule that stands being that a case that meets a refusal of the Windows build stands in the list of that refusal's words, and a case that calls a function of Linux's C library in `LinuxCCases`, and tests that read the runtime's text named the queueing of a message where it stood before the change moved it
metadata:
  type: feedback
---

Pull request K682 built the `parallel` block (chapter 22 of the reference). Three of the failures of
its first runs are traps of the build, not of the block, and each can meet any construct that does
what the block did.

**The checker reads some bodies more than once.** A set that keeps a node from being reported twice,
the block's `parallelReported` in `Checker.Parallel.cs`, so that a `parallel` block inside a statement
of another reports its jump once, still held the jump of the first reading of a function's body when
a second reading of that body came to it, and the first run of the checker's test of the jump failed
(the description of pull request K682). Since pull request K682 the set starts empty at each outermost block
(`CheckParallel`). A set that reports once is emptied where a reading of the body starts, never kept
across the readings of one body.

**A case that sleeps was a case that reads the clock.** A build for Windows said `not supported` to
`Environment.Sleep` (S11). The corpus runner left out of the Windows run the cases its list
`ProcessCases` named (`RunTests`), the reads of the command line, the environment and the clock, and
a case that slept and was not on that list was built there and refused. `compiler-windows` failed the
two runs of `parallel/fall-unhooks.kz` so on the head `991d48bc` (2026-11-29, run 46254515988), which then joined the list, and the
Windows floor counted nine new cases, not ten. Retired with issue K775, which builds the sleep and every
read of the command line, the environment and the clock for Windows and drops `ProcessCases`: "a new
case that sleeps joins `ProcessCases`" holds no more. What stands is its shape: a new case that meets a
refusal of the Windows build joins, in the same change, the list whose words that refusal gives
(none is left: `SocketCases`, `StdinCases` and `CommandCases` went when a call on a socket, standard input and a program run built for Windows, issue K775), and a case that names a function of Linux's C
library through `extern "C"`, which meets no refusal, since the build for Windows emits it and its link
refuses the name, joins `LinuxCCases`, which keeps it off the Windows run (`NotBuiltHere`), as one that
names a function of `kernel32` joins `WindowsCCases`, which keeps it off the others.

**A test that reads the runtime's text names where that text stands.** The block's queueing reads the
block's one clock, so the queueing of a message moved out of `Enqueue` into `Queued`, which `Enqueue`
calls, and four tests that read or edit the runtime's text, the moves of `ModelTests` and two edits of
`ActorTests`, named the text where it stood before and failed on the first whole run on threads.
Pull request K682 changed them to name `Queued`. `Queued` reads the clock after its entry into the scheduler where `Enqueue` calls
it, as `Enqueue` read it, so that a fault in that read still counts as one inside the scheduler. A
change that moves runtime text searches the tests for that text before its first run.
