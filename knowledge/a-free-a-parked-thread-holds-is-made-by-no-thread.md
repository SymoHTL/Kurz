---
name: a-free-a-parked-thread-holds-is-made-by-no-thread
description: On the worker threads of section 6 (U35), a free deferred to the list of the thread that let go of the block is made at that thread's turns alone, and a parked thread runs none; the free of an ended actor's first page answers `gone` a call pushed after the end's drain, so a free a parked worker held left that call with no answer, and the top-level code raised `deadlock` at it in 7 of 2000 runs of `actors/crash-stop.kz` on four worker threads (issue K678, 2026-11-28); a free that something waits on is made by any thread once its thread parks
metadata:
  type: feedback
---

On worker threads a block that another thread may still read is freed once every thread passed a turn
since (T16 2): the thread that let go of it stamps it with the epoch of the frees and keeps it on a list
of its own (`Deferred`), and makes it at the start of a turn where every thread's epoch passed the stamp
(`Reclaimed`). Before issue K678 a thread that parked ran no turn, and its epoch counted as passed, so a
free it held as it parked waited for a wake of that thread, which might not come.

The free of an ended actor's first page does more than give memory back: it drains the queues of the
record, so that a call a sender pushed after the end's drain, having looked the actor up before the end,
is answered `gone` (`Unreached`; U20). On 2026-11-28 the forge's Arm job met the shape in `RunTests`'
crash cases on four threads, and a probe found it on x86-64 in 7 of 2000 runs of `actors/crash-stop.kz`
with `KURZ_THREADS=4`, built from `main` at `362a1b7`: the worker ended `Flaky` while the main thread
held its epoch around the call at line 23, its last turns could not make the free, it parked, and the
main thread's wait found every worker parked with nothing pending and raised `deadlock` while the
message stood in the queue of a record no thread freed. Every run on one thread passes it, since one
thread frees at once.

Since issue K678 a worker that parks puts its list on one list of the scheduler (`Flushed`), which any thread that
makes frees takes (`Reclaimed`), the main thread among them before it raises `deadlock` (`RootReclaimed`), as
crossbeam-epoch pushes a thread's bag of garbage to its global queue. The order is made in every run by
`ThreadsTests.A_call_pushed_to_an_actor_after_its_crash_s_stop_drained_it_raises_actor_gone_on_worker_threads`,
whose edit of the runtime holds the end back while the call has not looked the actor up and holds the call's epoch
around its push: without the end's wait the look-up came after the end in 20 of 30 runs, which raise `actor-gone`
whatever the free does, and a first form of the test that held the epoch before the push alone stayed green with
no free by the main thread, a woken worker making it.

The main thread met the same shape with memory alone (issue K1164, 2026-12-29). A block `on crash` of the top-level code runs in it and
gives back the stack its child raised on; past the 64 of the pool the free is deferred, and the main thread handed its list over only
where nothing was left to run. Each such crash on two threads or more kept two mappings: 36 before, 10059 after 5000. A first form of
the fix handed the list over at each turn of its wait (`RootSlept`) and left the frees to a worker's next turn, which no worker
takes while all are parked: 1000 crashes whose blocks ran then left 1008 stacks, and the program that counted them had called an
actor after its crashes, which woke a worker and hid it. The wait makes the frees itself since, held by
`ThreadsTests.The_stacks_of_the_crashes_a_block_of_the_top_level_code_handled_go_back_to_the_system_on_worker_threads`.
It does so only after one of its blocks left a free: a form that made the workers' frees at every turn put them into the time of
each call that carries a string.

Issue K1023 was the same defect, seen two days before from an `attempt` of the top-level code: its child ends in the main thread, whose
list kept the child's first page, 768 bytes a crash. A look at whether it still stood said no at first, since the
program of the issue, whose only actor is the child of its `attempt`, reads no `KURZ_THREADS` and ran on one thread. A
measurement of what several threads do prints the threads it has (`Threads:` of `/proc/self/status`), and one that finds nothing is
held against a build that shows the defect.

**How to apply:** for each thread that defers a free, name the place where it hands its list over as it
waits, and who makes the free where every other thread is parked; and before a deferred free carries a duty beyond memory (an answer, a wake, a count
another thread reads), read who makes it where its thread parks or ends, and hold the order with a test
whose edit of the runtime makes it in every run; count a forced order's runs that reach it, since a
window that the program's own order closes first passes in the runs that miss it.
