---
name: a-count-of-every-mapping-counts-the-allocators-too
description: The test of the actor pool held the lines of /proc/self/maps gained after a chain of 200 calls to 128 to 140, 64 stacks of two mappings each and room for the allocator's own, and the gates job read 144, 142 and 141 on heads that did not reach it (2026-11-27, 2026-12-02, 2026-12-04), each green on another run. The total counts every mapping of the process, the allocator's and each thread's among them, whose number changes with the layout; the test counts the stacks by their guard pages since, less one for each thread the process gained, and holds them to 64 exactly
metadata:
  type: feedback
---

## What happened

`ActorTests.A_chain_of_calls_past_the_pool_takes_a_stack_for_each_and_the_pool_keeps_64_of_them` holds section 6's "Bound pool +
trim deep" (Q12 of comment 6880404917): 200 calls of one chain hold 200 stacks at once, and once the chain ended the thread's pool
keeps 64 of them and gives the rest back to the system. Its program counted the lines of `/proc/self/maps` before the chain and
after it, and the test held the difference to 128 to 140: 64 stacks of two mappings each, and 12 of room for the allocator's own.
The `gates` job read more on three heads that did not reach the test, each green on another run of the same head:

| run | pull request | date | mappings gained after the chain |
|---|---|---|---|
| 46058573703 | 674 | 2026-11-27 | 144 |
| 46964146948 | 710 | 2026-12-02 | 142 |
| 47238387228 | 728 | 2026-12-04 | 141 |

Measured on 2026-12-03 and 2026-12-04 on Linux x86-64 with pages of 4 KiB, with probes of the test's program built by the compiler
of `main` and run with `KURZ_THREADS` set to 1, as the test runs it:

- The total gained after the chain was 131 to 134, in 200 runs one at a time and in four runs of 150 at once; the counts of the `gates`
  job were not reproduced.
- The mappings with no access (` ---p `): 1 before the chain; 203 while it was deep, 201 stacks (one for each call, from 200 to 0)
  and the guard page of the thread that the pool of threads for blocking calls started for the read of the deepest call; 66 after
  it, or 67 where that pool had started a second thread for a second read; less the threads the process gained, 64 in every run,
  on the host and in the image the `gates` job runs in.
- What the process gained after the chain, by size: 64 mappings with no access of 2 MiB less 64 KiB plus a page, and 64 of 64 KiB
  for reading and writing, the 64 stacks; one of a page with no access and one of 2 MiB for reading and writing, the pool thread's
  stack and its guard page, which the C library maps; one of 20 KiB for reading and writing, the allocator's. So in 19 of 20 runs;
  the 20th gained, in place of the one of 20 KiB, one of 16 KiB and one of 2 MiB and a page. A mapping of the allocator or of a thread joins
  a neighbour whose access matches, so their count depends on where the system places them.
- A probe whose ten actors each kept a list of 100000 numbers between the reads gained 149 to 153 mappings, out of the old range,
  in 100 of 100 runs; its guard pages less its threads gained were 64 in each.
- A probe that read the counts in a message whose stack stays held, one stack more than the pool keeps, read 65 in 100 of 100 runs.

## What to do

- A test of a count holds the thing it claims, not a total the process shares with the allocator and its threads. A stack is
  counted by its guard page, one mapping with no access to which an actor's stack joins its closed pages, and a thread of the C
  library has one at the foot of its own stack, so the guard pages less the threads the process gained are the stacks, which the
  test holds to 64 exactly.
- Read the counts where no thread starts between them: the top-level code with no actor left to run reads a file in place, while
  a message hands its read to the pool of threads for blocking calls, which starts a thread where none is idle.
- A total held to a range with room for what else the process maps goes red where the room is too small for another machine's
  layout, and a wider room hides a stack the pool does not give back.

Gate: `compiler-tests` (the test, which a copy whose program read the counts in a message whose stack stays held turned red with
65 on 2026-12-04); another test of a count is read by its review alone.
