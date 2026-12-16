---
name: a-count-of-the-descriptors-holds-the-pollers-of-the-workers
description: The case system/parallel-file-crash.kz counted every entry of /proc/self/fd before and after a run whose crash closes two files, and the gates job read two fewer on pull requests 814, 819 and 816 and a local run of the gates one more (2026-12-14), none of which touches the runtime, and a load of four programs at once read from two fewer to five more in 31 of 50 rounds. Each worker thread of the scheduler opens its poller, an epoll, at its own start, which can come after any count, and on `main` of that day a crash answered the attempt before its heap's files closed; a count of a process's descriptors in a case leaves out each descriptor whose fdinfo gives the flags `02000002`, read and write and close-on-exec with no `O_NONBLOCK`, which each `epoll` of the runtime gives from its creation and no other descriptor of the runtime gives, its `eventfd`s being non-blocking (`02004002`), and which a blocking socket or `eventfd` made close-on-exec gives too, and is read where nothing it counts can still close
metadata:
  type: feedback
---

## What happened

`system/parallel-file-crash.kz` holds S5: two files of a `parallel` block's statements, whose heap the code of an `attempt` takes
over, close where the crash of that code frees its heap. Its program counted the entries of `/proc/self/fd` after a warm-up of a
run with no crash and one with a crash, and one second after a run with a crash, and printed the difference, held to 0.

It read another count on heads that touch no runtime (issue 813):

| run | pull request | date | the difference |
|---|---|---|---|
| local gates of a branch on `main` at 2b12d3f that changes only `compiler/kz/`, the harness of `kurz runtime-ir` and their tests (issue 813) | none | 2026-12-14 | 1 |
| 49200651128 | 814 | 2026-12-14 | -2 |
| 49220080843, twice | 819 | 2026-12-14 | -2 |
| 49225666141 | 816 | 2026-12-14 | -2 |
| 49225677064, twice | 816 | 2026-12-14 | -2 |

Traced on Linux x86-64 in the image the `gates` job runs in, with a probe of the case that read the fdinfo of every descriptor a
count gained or lost, 100 runs beside 24 busy loops, four programs at once (issue 813, pull request 822, 2026-12-14):

- Two fewer: the warm-up's two files, still open at the count before in at least 8 of 100 runs, where the count reached the
  one it was held to 1.2 to 65 ms on, and the measured run's files at the count after in at least 5, 4.4 to 6.3 ms on; in the
  other runs that waited, a poller held the count off it to the end of the wait, 10 s. On that day's
  `main` the crash of an attempt's code answered the attempt before its thread freed the heap that held the files
  (`FallAnswering`: the reply's signal, then `Emptied`). The owner chose the other order on 2026-12-13, "Close first, as Rust"
  (issue 39, comment 7678817479), under which the files close before the answer (`std.HandlesShut`).
- One to five more, for good: pollers, an `epoll` each (fdinfo flags `02000002`, `tfd:` lines), which every worker thread opens at
  its own start (`WorkerMain`, `Poller` in `runtime/linux/linux.kz`, U35); under load some threads started after the count before.

Under that load, on 2026-12-14, the case as it was failed 31 of 50 rounds, from two fewer to five more.

## What to do

- A count of a process's descriptors in a case leaves out the pollers of the worker threads: it leaves out each descriptor whose
  fdinfo gives the flags `02000002`, read and write and close-on-exec with no `O_NONBLOCK`, which each `epoll` of the runtime gives
  from its creation and no other descriptor of the runtime gives, its `eventfd`s being non-blocking (`02004002`), so that a poller
  counts in no count whenever its worker starts; a blocking socket or `eventfd` made close-on-exec gives those flags too and is left
  out with them; the files a case is about have `O_LARGEFILE` among their flags, `02100001` for a file made to write on Linux x86-64
  and `02400001` on AArch64, and are counted (a probe, 2026-12-15).
- The read of the fdinfo of the listing's own number, closed by then, fails with `NotFound` (a probe on Linux x86-64, 2026-12-14):
  the read takes that number, the lowest free one, for a descriptor of its own while the system looks its path up. So the listing's
  own entry counts in no count.
- A case whose count can read none, where `fdinfo` cannot be read, holds a floor: the three standard streams.
- Read each count where nothing it counts can still close: after an `attempt` whose crash closes its files before the answer, right
  after it; a wait for a count to settle hides the order it waits on.

The other counts of every entry of `/proc/self/fd` in the corpus and the tests, none seen red, are listed on issue 813 (comment
7693255167).

Gate: `compiler-tests` (`RunTests` runs `system/parallel-file-crash.kz` on Linux, plainly, under the fenced allocator and on four
worker threads); another count of descriptors in a case is read by its review alone.
