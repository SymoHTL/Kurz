---
name: a-block-another-thread-frees-is-read-under-what-keeps-it
description: On the worker threads of section 6 (U35), a block that another thread can free, an ended actor's first page, a message's heap of its own, the block of a call's message, is read only under what keeps it, the thread's epoch stored with its fence, the lock of the process or the hold of its actor; the build of pull request K666 met, on 2026-11-27, three reads outside all three and one race in a worker's count of itself as parked, each of which one thread never shows, and the runner and the suite on one thread pass over every one of them; on one thread a turn of the scheduler that a wait lets in frees too: the top-level code's wait read the chain of a `parallel` statement's message whose child had ended during the wait on a statement before it (issue K734, 2026-12-04), and reads it only while the reply has no answer; the block of a wait, which none of the three keeps, is read between two readings of a count that its activation raises (issue K1257, 2026-12-30)
metadata:
  type: feedback
---

On one thread nothing frees a block while another part of the runtime reads it: the one thread runs the read
and the free in some order, and the order is the program's, but for a turn of the scheduler that a wait lets
in, which can end an actor and free its heap before a read the code makes after it (section "One thread",
issue K734). With worker threads (U35, section 6) a block can be freed by another thread between two reads of
one function: the first page of an ended actor, once every thread passed a turn (T16 2), a message's heap of
its own, which every message built on worker threads has (U35, assumed in section 6), freed when the message
ends, and the block of a call's message, which the callee's thread frees once it answered. A read of such a
block is safe only under one of three things that keep it:

- the thread's epoch, stored at the start of its turn and followed by a fence of sequential
  consistency, so that no read of the turn comes before the store a freeing thread reads
  (`WorkerTurn`, `Reclaimed`), or the main thread's pin around a `send` or a call of the top-level
  code (`Pinned`, `PinnedHeld`);
- the lock of the process, which waits for the turn of every other worker (`LoopHeld`, `WorldTaken`);
- the hold of the actor that owns the block, taken by the thread that runs its crash, its end or
  its restart (`HeldAlone`, `EndChildren`).

The build of pull request K666 met three reads outside all three and one race beside them, which is
no read of a freed block, each of which passes every run on one thread; its description gives the
runs of 2026-11-27, of builds with lines that print at a fault, beside a run
of the suite, with the fenced allocator:

- the wait's read of the chain of its call's message, a block the callee's worker had freed: a loop
  program on four worker threads faulted in 614 of 1000 runs, and `crash-restarts-fresh.kz` on six in
  23 of 3000, the first fault of each at that read; the main thread reads that block only under the
  lock of the process, where its wait found nothing left to run (`Answer`);
- the race: a worker that counted itself parked with nothing pending before its last look at its queues, so
  that the main thread raised `deadlock` while that worker went on with an actor: one false
  `deadlock` of the top-level code in 700 runs of the loop program's build without `--release`,
  which that count explains (read in the code, no probe shows the order); it counts itself only after
  that look (`WorkerPark`);
- the confirmation of a loop of layer 3 that read the reply of a wait whose callee had answered on
  another thread: it confirms under the lock of the process, and only while the wait's own reply
  has no answer (`Kept`, `Stuck`);
- the epoch stored with no fence after it, so that on a CPU that moves a load before a store a read
  of the turn came before the store the freeing thread read: the store is followed by a fence of
  sequential consistency, a reading of the code that no run shows.

With every fix, on 2026-11-27, the loop program on four worker threads ended with no fault and no `deadlock` of the
top-level code in 1000 runs, and `crash-restarts-fresh.kz` on six in 3000.

A fifth shape stood in the walk of layer 3, which reads the wait of another thread's activation with no
lock: the section "The block of a wait".

A read of a block another thread frees names, in its comment, which of the three keeps it, or, for the
block of a wait, the count that it reads before and after (the section "The block of a wait"). The
suite holds the shapes it can run: `ThreadsTests` on four worker threads, and `RunTests`' crash
cases on four threads (`CrashPathCases`); a race those runs do not meet is read in the code alone,
and no ThreadSanitizer job runs (section 6, assumed there).

## The block of a wait

None of the three keeps the block that an activation waits on. The reply of a call stands in the frame that
waits, and a sleep's block in the actor's heap: the activation goes on as soon as the wait ends, and writes
its next frames there, or frees it, while a walk with no lock on another thread reads it. The walk read each
word once and in an order that took a reply let go of for one that is set, which was no answer to a frame
that holds other words: it followed what stood at the place of the actor's record. Found on 2026-12-30
(issue K1257) while the wait on a cache's fill was given the same walk (issue K767). A test build of a program
with no edit of the runtime ended with the system's signal in 14 of 60 runs on two threads and in 6 of 40 on
eight, and its release build in none of 200. With two places of the walk widened by 20 microseconds, 53 of 60
runs of the release build on four threads ended so.

What answers it is no keeper but a count that the reader reads twice, as a sequence lock does: an activation
raises it as a wait begins and as it ends (`WaitBegun`, `WaitEnded`), and the walk trusts what it read only
where the count is odd and the same before and after (`WaitRead`). Two things have to hold beside it:

- The count is read a second time before the block's address is followed, not only at the end. A count
  read at the end tells that the words were wrong, and the read of a wrong address has ended the program
  by then.
- The memory stays mapped while the walk reads it. A block in a heap does not under the fenced allocator, so
  that a cache's waiter stands in a frame too (`CacheShared`), and the walk reads no block of a sleep. A frame does not either where
  it lies deeper than a trim of the stack keeps: the trim closes those pages. A first correction
  put every deep stack back only once every thread passed a turn, which would have kept a stack for each deep
  message while one actor computes. So a thread says in its record that it walks, and a deep stack
  waits only then (`WalkBegun`, `Walked`).

Each of the two checks was taken out alone, with the walk widened: 10 of 10 runs ended with the exit code 139
both times, and 10 of 10 were right with both in place. A first program for the second check passed 10 of 10 runs
without it, though its walks were widened too: its callers all called at the same moment, and hardly a wait ended while a walk read
it. With the calls spread over the time a message takes, every run fell. So a program that is to show such a race is run
first without the correction, and proves nothing before it falls there. `ThreadsTests` holds
it by a runtime edited so.

The second check stood only where a stack goes to the thread's pool. The main thread has none beside worker
threads, and it gives a stack back too: the one of an actor that the top-level code spawned and whose crash its
`on crash` block decides on. That stack went to the system at once, while a walk could read its header. The round
of pull request K1465 found it by reading. 400 runs of a program with 20,000 such crashes each ended right, on 2, 4,
8 and 16 threads (2027-01-02), and with the walk held for 600 ms before its first read each run of a small program
ended with the exit code 139. A stack waits for every thread's turn wherever it goes to the system (`Give`). With
the block's `restart` the run is right even so: the next stack is mapped at the same place and hides the read.
So a check that stands at one way out of a function is looked for at each other way out.

## One thread

One thread keeps no block across a wait either. On 2026-12-04 the job `compiler-windows`, which
ran every actor on the main thread then, ended a case of pull request K732 with the exit code 139 under the
fenced allocator: a `parallel` block in a statement beside another statement. The top-level code's
wait (`Answer`) read two words of the chain of a statement's message before it waited, on one thread
with no keeper, as if a message stood until its wait. It stands in the heap of the statement's child,
which ends after its one message and frees that heap (`ParallelNew`, `AttemptNew`). The first
statement's child waited on its own block, so the scheduler ran the second statement's child to its
end during the top-level code's wait on the first, and the wait on the second read a freed message.
With the plain allocator the program printed 3, the bytes of the freed block still in place. The smallest
program and its controls are on issue K734: a nested block whose outer block holds it alone, and one
level of `parallel`, end clean, since no statement's child ends before the code waits on it.

What keeps the message on one thread is a reply with no answer: a statement's child answers at its
end, so an unanswered reply names a message whose heap stands. `Answer` reads the chain only while
the reply has no answer, and its comment names that keeper. A read of a block that an actor's end
frees, made after a wait or a call that lets the scheduler run, names its keeper on one thread as on
worker threads. `RunTests` holds this read: it runs `parallel/nested-beside.kz` on one thread, its
header's `// threads: 1`, under the fenced allocator; on `main` before the change, at `b8a9ff9`, that program ended
with the exit code 139 there, and with the change it prints 3 under both allocators.

The allocator's list of the frees a heap defers is such a read too. On 2026-12-08 the job
`compiler-windows` ended a case of pull request K741 with the exit code 139, under both allocators: a
`retry` whose first run crashes, in a statement of a `parallel` block that takes an instance with
`move`. In the top-level code such a statement takes the instance with no copy, and its heap defers
every free of a block of another heap, each waiting on a list that the code around the block walks
once the statement ended (`std.HeapDefers`, `std.HeapDeferred`). On one thread `Fell` made the copy
of a crash that an `attempt` takes in the own heap of the actor that waits, for a statement the heap
of its child, while the statement's code runs in the statement's heap. The code's free of that copy
(`PendingLeft`) was a block of another heap and waited on the list; the child ended and freed its
heap; the code around the block walked the list through the freed block. On worker threads the wait
copies the crash into the heap its code runs in (`PendingAdopted`), so that the free defers nothing.
`Fell` makes the copy in the heap the reply holds, the one the code that waits runs in, as a result
crosses on one thread (`ResultHeap`), kept by the reply with no answer. `RunTests` holds it:
`actors/attempt-move-retry-in-statement.kz` runs on one thread under both allocators, and ended
with the exit code 139 under both before the change. The list takes a block of any heap but the
statement's: a block of a heap that ends before the code around the block walks the list is this
defect again.

## The second branch

`Answer` has two branches, one for the top-level code and one for the code of an actor. The change for
issue K734 gave the keeper, a reply with no answer, to the first. The second walks the wait line for a
`deadlock` before it waits, and its first hop reads the record of the actor the reply names: its life and
its top activation (`Looped`, `Reached`). Where an actor runs a `parallel` block whose second statement
ends while it waits on the first, that record stands in a page freed before the walk, on one thread at
the child's end and on worker threads once every thread passed a turn. The reply holds the answer then,
so that the walk had nothing to find.

It stood beside the corrected branch until 2026-12-30 (issue K1234), since nothing showed it. The page
keeps its bytes in the thread's pool, and an ended child's record reads as an actor that runs nothing,
which ends the line: the program printed the right value. The fenced allocator, which showed the read of
issue K734 at once, fences blocks, and an actor's record is no block but the head of its heap's first page.
A change of the size classes, which gave freed pages to other uses, turned it into a segmentation fault of
`parallel/deadline-longer-inside.kz` on four threads. How often depends on what else the machine does: one
program fell in 23 of 80 runs, and in 88 of 100 beside three others. So the build with the correction was
counted at the same time as the one without it, 0 of 100 against those 88: a count of each at another time
says nothing.

A fenced build overwrites the pages of a freed heap (`Freed` in `std/std.kz`), each word but the first two of a page, which the pools
read, one whose lower half is 0, the life of an actor that runs, and which is no address as a whole. A first try with a word
of other bytes read as an actor that ended, so that the walk stopped there and 84 of 100 runs passed: an
overwritten page shows a read only where its word leads the reader on. With the right word the smallest
program ended with the system's signal in 6 of 6 runs on `main` at `a28cc8545`. `RunTests` holds the read by
`parallel/ended-beside-in-actor.kz` on one thread, and `ThreadsTests` by a program of its own, whose first statement sleeps, on one thread and
on four, and by a runtime with the condition taken out, which has to fall. Where a function has a branch for the
top-level code and one for an actor's, a correction of the one is looked for in the other.
