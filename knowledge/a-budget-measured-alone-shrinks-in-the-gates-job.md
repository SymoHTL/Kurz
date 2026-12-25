---
name: a-budget-measured-alone-shrinks-in-the-gates-job
description: The compare of the stages in `SelfHostTests` got 75 s on Linux, about four times the 18.5 s it took in a run of `SelfHostTests` alone in the image the `gates` job runs in. On 2026-12-17 the `gates` job ran it in 80.8 s on a head where it took 35.8 s alone (run 49999328679), about 2.3 times as long, since the job then ran it beside the suite's other tests, and on 2026-12-24 in 77.8 s where it took 14.4 s alone on another machine. Since issue 933 (2026-12-24) the compare runs beside no other test, in the collection `alone`, where another test with a budget of time belongs
metadata:
  type: feedback
---

## What happened

The compare of stage 2 with stage 1 (then `SelfHostTests.Stage_2_writes_the_ir_stage_1_writes_for_its_own_source_and_every_case_stage_1_reads`)
holds its time to a budget per system, `CompareBudget`. Linux's 75 s was set at about four times the
18.5 s the compare took, over 322 corpus cases, in a run of the three tests of `SelfHostTests` alone in the
image the `gates` job runs in, as the comment of `CompareBudget` gives it; no run of the job that passes prints the test's time, so the job's own time was
never read.

On 2026-12-17 the head 9d1b78c of pull request 869, on which stage 1 reads 420 corpus cases in place of
323, failed the `gates` job on that budget alone: "the compare took 80.8 s, past its budget of 75 s" (run
49999328679), while `compiler-windows`, whose budget is 360 s, and `compiler-arm`, which runs a few classes
of the suite, passed. The same compare took 35.8 s alone in the image with the suite's lock held, and
21.5 s with a stage 1 that reads 326 cases. In the job the test ran about 2.3 times as long as alone, so
the budget's four times was about 1.76 times there, and the growth of the compare from the budget's own
18.5 s to 35.8 s, about 1.9 times, crossed it.

On 2026-12-24 the budget failed the same way again, on pull request 932: 77.8 s in run 51571971310, while run
51571971000 on the same commit passed, and 14.4 s alone in the image on a local machine, as `main` took 14.6 s
there. The factor was 5.4, not 2.3, and it holds two things that were not measured apart: the hosted runner is another
machine than the local one, and it ran the suite's other tests beside the compare. No budget sized by one such factor
holds. Since issue 933 (2026-12-24) the compare runs while no other test does, which takes the second away and not the first.

## Why

The `gates` job runs the whole suite, and until issue 933 the compare shared the machine with the suite's other tests,
which xunit ran beside it, since the suite sets no limit of its own on that but the collection `alone` (no
`CollectionBehavior` and no runner file under `compiler/`): the lock file pins xunit 2.9.3, whose documentation ("Running
Tests in Parallel", read on 2026-12-17) gives v2 a test collection per test class, runs the collections
in parallel by default and caps the threads at the number of the machine's CPU threads. That a test
that starts many short programs one after another, as the compare did, waits for the machine at each
start is a reading of that default, not measured. A run of one test alone, the way a budget is measured
here, has the machine to itself.

## What to do

- Run a test that holds a budget of time in the collection `alone` (`RunsAlone`), which xunit runs beside no
  other, so that its time is the one a run of the test alone on that machine measures; the budget keeps a margin for
  the hosted runner, which is not the machine it was measured on.
- A test that starts many independent programs runs them on as many threads as the machine has
  processors, as Rust's compiletest hands its tests to libtest; the compare took 8.3 s so in place of
  31.6 s alone (pull request 869).
- A budget that fails in one job is read against the test's time alone before and after the change, so
  that a growth of the work is told from a slower machine.

Gate: `compiler-tests` holds the compare's time to its budget in every job that runs it
(`SelfHostTestsAlone.Stage_2_writes_the_ir_stage_1_writes_for_its_own_source_and_every_case_stage_1_reads`) and that
test to a collection that runs alone (`SelfHostTestsAlone.The_compare_of_the_stages_runs_beside_no_other_test`); that
another test with a budget of time stands in that collection is a `judgment step`.
