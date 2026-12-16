---
name: the-run-floor-is-measured-not-merged
description: RunFloor in RunTests.cs is the count of corpus cases built and run on each system, measured with no margin; when a branch and main both changed it, neither side's number is the merged tree's count (pull request 301's take of main, 2026-11-06: 486 on the branch, 461 on main, 495 merged), so the merged number is measured, by setting the system's floor to 9999, past any count, and reading the count from the message of At_least_the_floor_of_cases_are_built_and_run; Windows is measured only by the compiler-windows job, so until a run there measures it, the higher of the two sides' numbers stands where neither side took a case out of that run, since the merged tree runs the cases of both
metadata:
  type: reference
---

## The number

`RunFloor` in `compiler/Kurz.Compiler.Tests/RunTests.cs` holds one count per system: the corpus
cases built and run. Its comment says that each number is measured on its system with no margin,
so one case that stops being built turns the test red, and a change that adds a case raises the
number. `At_least_the_floor_of_cases_are_built_and_run` fails with
`only <N> cases are built and run, the floor is <floor>`.

## The conflict

A change that adds cases raises the floor, so two changes that each add cases conflict on its
line. Neither side's number is right for the merged tree, which runs the cases of both. In pull
request 301's take of `main` 0fe579a1 (2026-11-06), the sides read `401 : 486` and `408 : 461`
(Windows : Linux), and the merged tree runs 495 cases on Linux.

The two wrong merges fail differently:

- **A number too high** is red at once.
- **A number too low** is green. A case that stops being built then goes unseen while the count
  stays above the floor.

Two sides that raised the floor to the same number do not conflict at all: the merge, or the
rebase, takes the one change once. The rebase of pull request 439's branch onto `main` 5eb5bdc1
(2026-11-10) did so. Each side had added one case and raised `461 : 562` to `462 : 563`, and the
rebased tree read `462 : 563` where its cases needed `463 : 564`. The bound caught it, the floor of `main` plus the
branch's own change to it (`CLAUDE.md`, "Merging over a red or missing check"). So a take of `main`
reads the floor against that bound whether or not its line conflicted.

## How to apply

- **Linux.** Set the system's number to 9999, past any count, and run the one test in `compiler/`, in an image built
  from `ci/Dockerfile`:
  `dotnet test Kurz.Compiler.Tests/Kurz.Compiler.Tests.csproj -c Release -p:RestoreLockedMode=true --disable-build-servers --filter 'FullyQualifiedName~At_least_the_floor_of_cases_are_built_and_run'`.
  Read `<N>` from the failure and set it. An image built locally, as
  [the gates job runs in its image](the-gates-job-runs-in-its-image.md) builds one, holds the point
  release of LLVM of the day it was built, which is not always the one of the image the `gates` job
  pulls by its digest: a count made there is that image's, and a green `gates` run then shows only
  that the job's image counts at least the number. The count of the job's own image is one run of the
  job on a pushed head with the number at 9999. Say in the description where the number was counted;
  the comment above `RunFloor` says it of the Linux number (the reading of issue 39, comment
  6957856856, on pull request 565's 719, counted in such a local image). `judgment step`
- **Windows.** Only the `compiler-windows` job builds there. Until a run measures it, keep the
  higher of the two sides' numbers where neither side took a case out of the Windows run: the
  merged tree runs the cases of both, so its count is at least each. Pull request 301's take kept
  408. A pushed head with 9999 measures it (999, past the count of 2026-11-06, is less than the counts
  since, issue 841). On 2026-11-06 pull request 351 set 999 in 17bf6d96,
  whose Windows run printed `only 416 cases are built and run, the floor is 999`, and 416 in
  35646bde. `judgment step`
- Gate: `compiler-tests` turns red on a floor above the count, on Linux in `gates` and on Windows
  in `compiler-windows`. A floor below the count is read by nobody: `judgment step`.
