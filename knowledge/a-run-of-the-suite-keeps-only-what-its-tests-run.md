---
name: a-run-of-the-suite-keeps-only-what-its-tests-run
description: Postmortem of 2026-12-04 - a run of the compiler's tests built every program into a directory of its own beside its IR text, `program.ll`, and kept every directory to the end of its class's fixture, 3.7 GB in 1725 directories in a full run, 88% of it IR, all of it written to the disk of the temp path on every run; a build hands its IR to clang on its standard input, a program's directory goes when its test ends, and each toolchain builds into a place that a signal or a new toolchain's start removes
metadata:
  type: feedback
---

## What happened

A machine that ran the compiler's suite many times a day, from many worktrees, found on 2026-12-04
that those runs wrote a large share of what reached the disk their temp path stood on. Each
`Toolchain` (`compiler/Kurz.Compiler.Tests/RunTests.cs`), one per test class, made a directory
`kurz-tests-...` in the temp path and built every program into a directory of its own there: the
executable, about 0.33 MB, and beside it the IR text the build wrote for clang, `program.ll`, about
2.3 MB. The directory went with the class's fixture, at the end of the class's tests, so a full run
held 3.7 GB in 1725 such directories after nine and a half minutes, 88% of it IR text, and a run
killed by its `timeout` or an interrupt left its directories behind: 1243 of earlier runs, 0.8 GB.

Removing the files at the end of a run does not lower what reaches the disk: a file that lives
longer than the kernel's write-back delay is written by then. What helps is a file that is never
written, and a file removed before the kernel writes it out, which the process's
`cancelled_write_bytes` counts.

## What changed

- `Builder.Build` hands the IR to clang on its standard input (`-x ir -`), as text `Processes.Capture`
  writes while it reads the streams, so that it reaches no file; a release build whose `asm` clang
  refuses hands it to the code generator the same way.
- `Toolchain.Build` puts a program's directory on the list of the test that builds it, and the
  assembly's `ProgramsEndWithTheirTestAttribute`, an xunit `BeforeAfterTestAttribute`, removes the
  list's directories when the test ends, passed or failed. The list is an `AsyncLocal`, which the
  attribute's `Before` sets on the flow the test method then runs on.
- Each `Toolchain` builds into a place (`Place`, the places of `kurz run`) under `kurz-tests` in the
  temp path, holds its lock while it lives, and removes it at its end. `SIGTERM`, `SIGINT` and
  `SIGQUIT` remove it too, then end the process as they would have: `timeout` sends its signal to the
  run's whole process group, the test host among it. A run killed outright leaves its place with a
  free lock, and a new `Toolchain` removes it when it starts.

## Measured

One full run of the suite before the IR on standard input and the directory per test, and one after,
on the same commit otherwise, in the same container on 2026-12-04, each with a temp path of its own.
The size of the temp path was sampled every 5 seconds. The test host of `dotnet test` outlives the
process that starts it, so the starting shell's own counters (`/proc/<pid>/io`) miss its writes: both
runs were started by a subreaper, which reaps every process of the run and so counts each one.

| | before | after |
|---|---|---|
| peak size of the temp path | 4671 MB, 2161 directories | 20 MB, 72 directories |
| `write_bytes` | 9596567552 | 2590953472 |
| `cancelled_write_bytes` | 828514304 | 1059950592 |
| written less cancelled | 8768053248 | 1531002880 |
| wall time | 787 s | 788 s |
| tests | 11056 passed | 11058 passed, the two of the IR and of a test's directory among them |

How the 1.5 GB left after the change splits between the files a build writes and removes as it runs
(clang's temporary files, the executable, the compiler's directories of a build) and anything else was
not measured.

## What to do

- A test builds a program through `Toolchain.Build`, so that its directory goes with the test; a
  file it writes beside it goes into the build's directory. A file a test writes into
  `Toolchain.Directory` itself stays to its class's end.
- A tool that hands a large text to another program hands it on a pipe where the program reads one
  (`-` for clang, with `-x` naming the language), not through a file.
- Where the suite runs often, its temp path is best a file system in memory: a full run held 20 MB at
  its peak.

The gate is `compiler-tests`: `ToolchainTests` holds a build's directory free of IR, a program's
directory gone at its test's end, and a left place removed by a new `Toolchain`, while a living
one's place stays. The handler of the signals has no test: its proof by hand, a run stopped by each
signal, stands in the description of the pull request that brought this entry, a `judgment step`.
