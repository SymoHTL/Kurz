---
name: a-run-of-the-suite-keeps-only-what-its-tests-run
description: Postmortem of 2026-12-04 - a run of the compiler's tests built every program into a directory of its own beside its IR text, `program.ll`, and kept every directory to the end of its class's fixture, 3.7 GB in 1725 directories in a full run, 88% of it IR, all of it written to the disk of the temp path on every run; a build hands its IR to clang on its standard input, and a program's directory goes when its test ends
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
held 3.7 GB in 1725 such directories at a sample taken nine and a half minutes into it, 88% of it IR
text, and 4671 MB in 2161 directories at the peak of the run measured under "Measured", and a run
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

- Each `Toolchain` builds into a place of its own under `kurz-tests` in the temp path (`Place`, the
  places of `kurz run`), holds the place's lock while it lives and removes the place at its end.
  `SIGTERM`, `SIGINT` and `SIGQUIT` remove it too, once the builds under way ended, and the handler
  leaves the signal as it is, so that .NET goes on to end the process; a build after such a signal is
  refused. A run killed outright leaves its places with free locks, with the programs of the tests
  that ran at that moment in them and the IR texts that `EmitterTests`, `ListTests` and `ThreadsTests`
  write there themselves, and a new `Toolchain` removes every such place when it starts. On Linux the
  directory is `kurz-tests-` with the number of the account, which a toolchain makes readable by the
  account alone and refuses where another account owns it or a link stands in its name (since
  2026-12-11).
- `Place` removes a place on Linux on x86-64 and 64-bit Arm, the Linux hosts the compiler builds for, by the bytes of each name, walking by descriptors since
  2026-12-11, on Arm with the flags read from the kernel's headers, which the job `compiler-arm` runs at each fixture's end and no
  test there holds, and takes the lock file only
  once it read the place and found nothing else in it. A test of the calls on processes gives a
  link a name that is no UTF-8, which .NET's own removal cannot take
  ([dotnet-cannot-remove-a-name-that-is-not-utf-8.md](dotnet-cannot-remove-a-name-that-is-not-utf-8.md)):
  with .NET's removal the place of such a class stayed after an interrupt, and no start removed it.

## Stopped runs

Runs of 2026-12-08, each the whole suite with a temp path of its own under `timeout -s <signal> 90`,
which ends it 90 seconds after its start. The names under `kurz-tests` were listed 75 seconds after
the start and again 10 seconds after the run's end:

| stopped by | places at 75 seconds | left after the run |
|---|---|---|
| `SIGQUIT` | 5 | nothing |
| `SIGTERM` | 3 | nothing |
| `SIGINT` | 5 | nothing |
| `SIGKILL` | not listed | 4 places with their programs |

A run of `ToolchainTests` with the temp path of the killed run, not stopped, then left nothing there.
The `SIGKILL` row and that run of `ToolchainTests` were made on d75f14a, the three other rows on
9b6019f; the two commits differ in the read of a place that cannot be opened and in texts.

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
  file it writes beside it goes into the build's directory. A build kept across tests is made outside
  a test, in a fixture's constructor, since xunit makes an instance of a test class for
  each test and so runs a class's constructor before each: one a test makes, the first build of a cache that
  the first test to ask for it makes among them, goes when that test ends. A file a test writes into
  `Toolchain.Directory` itself stays to its class's end, as the IR texts do that `EmitterTests`,
  `ListTests` and `ThreadsTests` write for their own reads.
- A tool that hands a large text to another program hands it on a pipe where the program reads one
  (`-` for clang, with `-x` naming the language), not through a file.
- Where the suite runs often, its temp path is best a file system in memory: a full run held 20 MB at
  its peak.

The gate is `compiler-tests`: `ToolchainTests` holds a build's directory free of IR and a program's
directory gone at its test's end, a left place removed by a new toolchain and a living one kept, the
directory of the places the account's own, and a removal that waits for a build under way, and
`PlaceTests` holds the removal of a name that is no UTF-8 and of a directory swapped for a link
meanwhile. No test sends a signal to a run: the table under "Stopped runs", of runs at d75f14a and 9b6019f, before the
handler waited for builds under way and before the place took the account's number, shows how the signals end a
run, and the wait for a build under way is held by `ToolchainTests` calling `Stop`.
