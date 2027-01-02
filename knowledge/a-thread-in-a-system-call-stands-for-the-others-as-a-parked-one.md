---
name: a-thread-in-a-system-call-stands-for-the-others-as-a-parked-one
description: A worker thread that waits in a system call with a message on it holds more than its own actor; five things of the scheduler wait for a thread's turn, and each needs an answer before a call may run on the thread itself
metadata:
  type: feedback
---

A wait that parks an actor ends the turn of its worker, and the scheduler counts on turns that end. Issue K1047 let a write
of a file run on the worker itself, and that a second thread takes over the ready actors was the smaller half. While a
thread sits in a system call, the others wait for it in five places:

- **the word of the world**: a walk of a `deadlock` waits for every thread that runs (`WorldGathered`), so for the disk;
- **the epoch**: no block that another thread ended is freed while a thread stands in an old one (`Reclaimed`), so memory
  grows for as long as the call lasts;
- **the frees the thread itself keeps**: only its own turns make them, so they go to the shared list before the call
  (`Flushed`);
- **its ring and its slot**: others can steal from both, but only one that looks. The last worker that looked can park a
  moment before an actor comes into the ring, and then nothing wakes one (`WritersHold`);
- **the count of the workers that look for work**: a worker that rests and still counts as one that looks holds back every
  wake (`Spun`, `WorkerPark`).

What parked on the thread cannot move (U35) and waits all the same.

The other half of the trap is the way back. The thread that watches marks the call as long while the call ends, so the
marks of a parked thread can land on one that runs its actor again, and a walk then reads records that change. The mark and
the end go through one lock, and the end sets the word and the epoch after it.

The rule: before a call may block a worker with a message on it, name for each of the five who does the thread's part
meanwhile, and explore the word they share with the way back in it.

Gate: `ModelTests.A_write_that_lasts_is_found_and_its_worker_goes_on_as_one_that_runs_in_every_interleaving`, with a break
for the sleep of the watching thread and one for the lock; and
`ThreadsTests.Other_actors_run_while_every_worker_thread_waits_in_the_write_of_a_file`, whose second runtime starts no thread
that stands in and is red. The frees and the count of those that look are read in the code: no run shows them.
