---
name: a-budget-measured-alone-shrinks-in-the-gates-job
description: The compare of the stages in `SelfHostTests` got 75 s on Linux, about four times the 18.5 s it took in a run of `SelfHostTests` alone in the image the `gates` job runs in. On 2026-12-17 the `gates` job ran it in 80.8 s on a head where it took 35.8 s alone (run 49999328679), about 2.3 times as long, since the job then ran it beside the suite's other tests, and on 2026-12-24 in 77.8 s where it took 14.4 s alone on another machine. Since issue K933 (2026-12-24) the compare runs beside no other test, in the collection `alone`, where another test with a budget of time belongs
metadata:
  type: feedback
---

## What happened

The compare of stage 2 with stage 1 (then `SelfHostTests.Stage_2_writes_the_ir_stage_1_writes_for_its_own_source_and_every_case_stage_1_reads`)
holds its time to a budget per system, `CompareBudget`. Linux's 75 s was set at about four times the
18.5 s the compare took, over 322 corpus cases, in a run of the three tests of `SelfHostTests` alone in the
image the `gates` job runs in, as the comment of `CompareBudget` gives it; no run of the job that passed printed the test's time then, so the job's own time was
never read; a run of a part shows it since issue K1232.

On 2026-12-17 the head 9d1b78c of pull request K869, on which stage 1 reads 420 corpus cases in place of
323, failed the `gates` job on that budget alone: "the compare took 80.8 s, past its budget of 75 s" (run
49999328679), while `compiler-windows`, whose budget is 360 s, and `compiler-arm`, which runs a few classes
of the suite, passed. The same compare took 35.8 s alone in the image with the suite's lock held, and
21.5 s with a stage 1 that reads 326 cases. In the job the test ran about 2.3 times as long as alone, so
the budget's four times was about 1.76 times there, and the growth of the compare from the budget's own
18.5 s to 35.8 s, about 1.9 times, crossed it.

On 2026-12-24 the budget failed the same way again, on pull request K932: 77.8 s in run 51571971310, while run
51571971000 on the same commit passed, and 14.4 s alone in the image on a local machine, as `main` took 14.6 s
there. The factor was 5.4, not 2.3, and it holds two things that were not measured apart: the hosted runner is another
machine than the local one, and it ran the suite's other tests beside the compare. No budget sized by one such factor
holds. Since issue K933 (2026-12-24) the compare runs while no other test does, which takes the second away and not the first.

On 2026-12-26 it failed on growth alone: 82.8 s on `main` with 1729 cases (run 51931050424), 88.5 and 90.0 s on pull request K976 with
1825 (runs 51937142549 and 51937062304). More processors would not have helped. Three parts ran one after another and took 33 s of the
47.4 s the compare needed on four processors of a local machine: stage 1 wrote the IR of its own source (11 s), clang built stage 2 of it
(11 s), and stage 2 wrote that IR once more (11 s), while stage 1's second writing of it stood beside stage 2's. Stage 1 writes the IRs it
is compared by while it builds stage 2 since, and the compare took 38.3 s there. A profile of stage 1 on its own source (valgrind's
callgrind, in a container of its own) then named what no reading had: 54% of the instructions answered one question, whether a value of
a type needs a word to cross into an actor (U12), asked 94425 times by a walk of the whole type. It is asked in a program that names
`move`, and two variables of the source have that name. The answer is kept for each type since: stage 1 writes the IR of its source, the
same bytes, in 5.9 s in place of 11.5, and the compare takes 26.1 s there.

On 2026-12-27 it failed on growth once more, 75.5 s on `main` with 2048 cases (run 52069562531) and 77.5 s on pull request K1005 with 2061
(run 52069798527), and passed on that same head in run 52069636922. This time the longest part was the many short ones: on one processor
of a local machine the IRs of all cases took 86 s and the three long parts 24 s. A profile of one small case named the cause, since what
every case pays stands out there: 93% of its instructions read the runtime's text, and four fifths of that text were line tables which
stage 1 takes nothing from. Without them the IRs of the cases by stage 1 took 29.5 s in place of 43.1 s (issue K1008).

On 2026-12-28 it failed on growth again, 78.8 s on pull request K1055 with 2144 cases (run 52203393129), and passed on that same head in run
52203422896. One part waited for no reason: stage 2 wrote its runtime before it wrote the IRs of the cases, and writes it beside them
since. The profile of one small case named the same cause as the day before, in what was left of the text: 87% of its 51 million
instructions read the runtime's 287 KB. A test build of stage 1 is not optimised, so a search for each line's end by a checked index
cost some 70 instructions a byte, and each of 1268 functions was looked up by every start of its name that ends in a dot. One walk over
the bytes for all ends of lines, and a lookup by the name and its start up to the last dot, make it 38 million.

On 2026-12-29 it failed on growth again, 77.2 s on pull request K1175 with 2315 cases (run 52494862087), and passed on that same head in
run 52494303559. The profiles, of one small case and of one with a long text, named three costs that every run paid. The runtime's text
still held 146 KB of functions and globals that are internal to its module, which no program can call. Each of its functions was read
whole, its declaration written, where a small program calls fewer than twenty of them, and the library's own types came out of a text parsed anew
in every run; the text is read by the keys of the names since, and a declaration is written where a call asks for it. And a field of a
`data` value was read by a load of the whole value, every reference in it counted, in the compiler's own functions too: it is read in its
place since. The small case takes 12.5 million instructions in place of 34.9 million, and the IRs of 2355 cases by stage 1
take 28.7 s in place of 36.4 on one processor of a local machine.

On 2026-12-30 it failed in four runs on three heads of two pull requests, 76.3, 75.2, 77.0 and 75.0 s with up to 2299 cases (issue K1232).
Pull request K1195, whose runs are the first two, had made no compiler slower: stage 1 of `main` and of its branch wrote the IR of its own
source in 5.3 s, the same bytes, and that of every tenth case in 2.4 to 2.5 s, by hand on one core, and the runners took 1.2 times as long for
the classes that hold no part of the compare. Pull request K1188, whose runs are the last two, had put real work on the clock: with it stage 1
writes the runtime in 9.4 s in place of 3 s. What was left to take in both was work in the wrong place. Before the clock one thread checked the cases for 14 to 18 s while the other processors stood idle, and on the
clock stage 1 wrote an IR of each case beside the build of stage 2, the one part everything waits for. Stage 1's IRs and its runtime stand
beside the check since, and the build has the machine to itself: 27.8, 28.3 and 30.4 s on four processors of a loaded machine, where the compare
took 36.4 and 39.9 s. The whole test takes 51 to 59 s as before.

## Why

The `gates` job ran the whole suite then (its parts run in jobs of their own since issue K1182), and until issue K933 the compare shared the machine with the suite's other tests,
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
  31.6 s alone (pull request K869).
- Where such a test still grows past its budget, the parts that wait for one another are measured first: a part that needs nothing from
  the one before it runs beside it, the longest is profiled, and the budget stays. Where many short runs are
  the longest part, one small run is profiled: what every run reads first is its largest cost and no part of what it is run for.
- The whole test is read before the part under the budget: work that needs nothing from that part goes beside a step in front of it that
  leaves processors idle, and the description says what left the clock and by how much.
- A budget of seconds holds the runner too. Since 2027-01-01 this one is a multiple of the time another part of the same run took (`CompareBudget`), as
  knowledge/a-suite-grows-into-its-timeout.md tells.
- A budget that fails in one job is read against the test's time alone before and after the change, so
  that a growth of the work is told from a slower machine.

Gate: `compiler-tests` holds the compare's time to its budget in every job that runs it
(`SelfHostTestsAlone.Stage_2_writes_the_ir_stage_1_writes_for_its_own_source_and_every_case_stage_1_reads`) and that
test to a collection that runs alone (`SelfHostTestsAlone.The_compare_of_the_stages_runs_beside_no_other_test`); that
another test with a budget of time stands in that collection is a `judgment step`.
