---
name: a-suite-grows-into-its-timeout
description: The compiler gate gave restore, build and tests 900 seconds, and the jobs that run it 25 minutes each; on 2026-11-17 the Windows job's run met the 900 twice with no test named, green when run again, and the gates job took 23 min 44 s of its 25. A timeout bounds a hang; the suite grows into it.
metadata:
  type: reference
---

## What happened

`tools/compiler_gate.py` ends `dotnet test` after `TIMEOUT` seconds, for restore, build and tests
together, and reports `dotnet test: no answer within N s` with no test named. It held 900, and each
of the three jobs that run the gate held 25 minutes.

- The Windows job `compiler-windows` ran its step in 8 to 15 minutes in the night of 2026-11-16
  to 17, on the heads of pull requests K556 to K562. Two runs met the gate's limit: 43985873704 (pull
  request 561's head `70d53e1f`, which had passed in run 43983648390) and 43999911148 (pull request
  K562's head `7b9ad8be`). Both were green when the failed job was run again, the first with its step
  at 864 s.
- The `gates` job, the required check, took 14 to 17 minutes on the same heads, but 23 min 44 s in
  run 43999911205: 641 s in the replay of the red proofs, 743 s in the compiler gate, the rest in the
  container and the other gates. The table of the gates is the last thing `tools/gates.py` prints, so
  a job stopped at its own limit ends before it.

The limit was raised to 1200 seconds and the jobs' limits around it, and the suite grew into that
too:

- On 2026-11-24 the Windows job's step took 729 to 1178 s on the heads of pull requests K615, K623 and
  631 and on `main`: 729 s and 1178 s on the same head `732957f9` (runs 45473652225 and 45473510913),
  1055 s on `main` at `bdbaa03a` (run 45469331519). Three runs met the 1200 with no test named, on
  the heads `be86c412` (run 45465952795, whose head passed in run 45465716598) and `2f6c1413` (runs
  45471979520 and 45472163974). The same head's step differs by 449 s between two runs, so a step
  near the limit on one runner is past it on a slower one.
- The limit went to 1800 seconds, and the jobs' limits to 40 minutes for `compiler-windows` and
  `compiler-arm` and 50 for `gates`, so that the budget with each job's share still ends before its
  job's limit.
- On 2026-12-02 the Windows job's runs of the gate that passed took 1073 to 1916 s on the heads of
  pull requests K705, K710, K711 and K712 and on `main`: 1073 s on pull request K710's head `6217079f`
  (run 46969116174, its "Build and test the compiler" from 20:59:17 to 21:17:10 UTC), 1416 s on the head `fd7306ca` (run 46961874081),
  1566 s on `main` at `e0a1eb3` (run 46956035481), and 1916 s on pull request K712's head `51b2c0ef`
  (run 46976241813), which had the budget of 2700. Two runs met the 1800 with no test named, on the
  heads `0adad2c2` (run 46937105718) and `fd7306ca` (run 46966783186, the head that passed in 1416 s
  in run 46961874081). The `gates` job took up to 38 minutes of its 50 (run 46953607720).
- The limit went to 2700 seconds, and the jobs' limits to 50 minutes for `compiler-windows` and
  `compiler-arm` and 65 for `gates`, so that the budget with each job's share again ends before its
  job's limit.
- On 2026-12-12 the gate's part of the Windows job took 1495 to 1918 s in runs that passed, on the
  heads of pull requests K777, K776 and 779: 1495 s on 777 (run 48987726799), 1639 s on 776 (run
  48981435686) and 1918 s on 779 (run 48983192994), against the budget of 2700; a run of 777 that
  failed took 2263 s (run 48974506816). Each of those changes builds more of the language for Windows
  and runs tests there that were refused before (issue K775), and they stack on one another in `main`,
  so their sum nears the budget.
- The limit went to 3600 seconds, and the jobs' limits to 65 minutes for `compiler-windows` and
  `compiler-arm` and 80 for `gates` (3600 + 120 + 120 = 3840 s of 3900, and 3600 + 120 + 900 = 4620 s
  of 4800). The gate has one budget, `TIMEOUT`, for every job that runs it, and the self-test case of
  the budget holds it within each job's limit, so a rise for the Windows job takes the limits of the
  other two with it. The cost: a run that hangs in the required `gates` job ends at 80 minutes in
  place of 65, and one in `compiler-arm` at 65 in place of 50.
- On 2026-12-25 the gate's part of the Windows job took 2173 to 3395 s in runs that passed, against the
  budget of 3600: 2173 s on `main` at `92aef957` (run 51704510639), 3193 s on `main` at `51b1c7c5` (run
  51712494328), 2857 and 3289 s on the same head `b9fedd0f` (runs 51719831314 and 51719885269), and
  3395 s on the head `135c42c3` (run 51704649041). The `gates` job spent about 1000 s outside the
  compiler gate, 958 s of them in the replay of the red proofs (run 51719885127), more than the 900 of
  its share in `JOBS`.
- The limit went to 4500 seconds, the share of the `gates` job to 1200, and the jobs' limits to 80
  minutes for `compiler-windows` and `compiler-arm` and 100 for `gates` (4500 + 120 + 120 = 4740 s of
  4800, and 4500 + 120 + 1200 = 5820 s of 6000). The cost: a run that hangs ends at 100 minutes in
  `gates` in place of 80, and at 80 in the other two in place of 65.

- On 2026-12-29 the gate's part of the Windows job met the 4500 twice with no test named, on the heads `78b53497` (run
  52512856930) and `06214495` (run 52512850272), the second a head that had passed in 4189 s (run 52498758398). The image's own
  pull request, whose tree holds no test of its own, took 42 and 71 minutes for the job on one head (`995c38e0`). The job
  `gates` took 53 minutes on `e3835e4a` (run 52512978522), 12 of them in the replay of the red proofs and 41 in the suite, one after the other.
- The number was not raised that time (issue K1182). The suite runs in parts, each on a runner of its own, beside one another and beside the replay of the
  red proofs; `PARTS` of `tools/compiler_gate.py` names them, for Linux and Windows alike, and a part has the budget
  `PART_TIMEOUT`. The suite's time is that of its longest part, and the job `gates` with the other gates runs after the parts.
- The first run in parts (2026-12-29, head `bd01e796`, runs 52529645075 on Linux and 52529645104 on Windows) showed what the whole run had hidden. The gate names the longest classes of a part, and
  `SemanticModelTests`, whose rows check one parsed case of the corpus each, took 1718 s on Linux, more than the two parts beside it, and its part on Windows met
  2700 s. Each of its 1344 rows read the whole corpus to find its own case, so its time grew with the square of the corpus: a second for a
  row. Each row reads its own case alone since then.
- On 2026-12-30 the part `rest` met its 2700 s on Windows with no test named, on the head `8bfceb1e` (run 52789259110). The same part took
  2004 s on `main` at `733b3309` (run 52789057407), where `RunTests` alone took 1184 s, `InputsTests` 378 and `CoverageTests` 320, beside 1272 s
  of the part `stages`. The two smaller classes stand in `stages` since then, and the budget is as it was.
- Another head of that day, `d83d6e15`, took 2302 s for `rest` on Linux (run 52808844100) and 2206 s on Windows (run 52808844113), with the two classes gone from it: its time is not that
  of `RunTests`, 1273 s there on Linux, but that of all its classes on the runner's processors, while `stages` took 883 s and `fenced` 1048 s. So nine classes more left it, of 150 to 370 s each:
  seven stand in `stages` and two in `fenced`. A class that waits for its programs and a class that computes count alike in the sum the gate prints, so what a move gives is read from the runs after it.
- Those runs show no gain: the longest part of a run took 1509 to 2127 s with the nine classes moved, where it had taken 1297 to 1815 s. The 2127 s are those of `stages` on
  Windows, whose class `SelfHostTests` alone took 1404 of them (run 52838241219). The tests of a class run one after another, and xunit starts the classes in an order it draws anew for each run:
  that class began after 2703 of 3467 tests in one run of the image on 2026-12-30 and after 1208 of 3216 in another of that day, and a class that long which starts late puts its whole time on top of the
  others'. Since pull request K1306 `LongestFirst` of the suite starts the longest classes of each part first, and eleven tests of `SelfHostTests`, 266 of its 806 s in a run of the image of that day, stand in
  `SelfHostTestsBeside`, a class with a build of the compiler written in Kurz of its own, so that two processors share them.
- On 2026-12-31 `rest` came to 2319 s of its 2700 on Windows, on the head `a8332bdf` (run 53000495282). `RunTests`, one class that ran each built case one after another, took 2212 of
  them, and between 94 and 96 % of that part in all eight Windows runs of that day that were read, whose parts took 1314 to 2319 s, so that the part ended when that class did, whatever else it held.
  Every second case runs in `RunTestsBeside` since then. The same day `stages` took 2070 s on Linux (run 53000495225), where `SelfHostTests` and `SelfHostTestsBeside` took 1600 s
  each: the second stands in a part more, `beside`, with half of the classes that stood next to them.

The limit of one command inside a test is grown into the same way. On 2026-12-25 the Windows job ended
`SelfHostTests.Stage_1_s_own_tests_pass_under_kurz_test` with "gave no answer within" its 2 minutes (run
51806346536): it runs `kurz test` on the compiler written in Kurz, which builds that compiler and starts a
process for each of its test blocks, 429 at that head. It has a limit of its own, 10 minutes, since then. The
cost: a run of `kurz test` that hangs there ends at 10 minutes in place of 2.

A bound inside the compiler is grown into as well. On 2026-12-30 the Linux part `rest` ended `PackageTests.The_tests_of_a_package_pass` with "clang-23 gave no answer
within 120 s and was ended" (run 52800094030), on a package whose tests had passed two hours before: its 266 tests are one program of 28 MiB of IR. `Clang.cs` had held two
minutes for every call, so a program of that size could be refused on any slow machine, in a build of anybody. The bound follows the size of the IR since then
(`Clang.LimitFor`; gate `ClangTests.Every_call_of_the_clang_of_a_build_is_bound_by_its_ir`), and the package's test has a limit above it.

A budget that holds a speed is grown into by the code it measures. On 2026-12-31 the compare of the stages (`SelfHostTests.CompareBudget`) took 78.9 s of its 75 on
the Arm runner (run 52966161373), and 68.1 s on Linux on `main` at `a2114cd1` (run 52964704810), where it had taken 28.3 s at `3e1ddae8` that morning (run
52867892024). The line it prints holds the time stage 1 takes to write its runtime too, 15.0 and 15.1 s in those two, so the runners were alike and the code was not; in
other runs of that day it was between 13.6 and 26.0 s, which is the runner. A profile of stage 1 on its own source named two causes, neither of them a larger source: a search that a
variable named `pure` turned on for the whole program, 26 % of the samples, and a write of a value that stood there already into a map which a saved state held too, so
that each write copied the notes of the whole program. That compare is the one test that failed by them, and it names neither.

A number of seconds holds the runner as much as the code. On 2027-01-01 the same commit took 79.6 and 83.1 s in two runs and 66.7 s in a third, and the compare of a compiler that read a program more than once took 92.5 s on a runner that
wrote the runtime in 17.6 s. Against that time a right compiler and that one stand apart whatever the runner: 2.6 to 3.0 times in nine runs and 5.3 on x86-64 Linux, 3.8 to 4.6 and 7.8 on Windows, and 9.9 with the mistake on Arm. So the
budget is a multiple of a part of the same run since then, four times on x86-64 Linux and six on Windows and on Arm, and no slow runner fails it alone (gate
`SelfHostTestsAlone.The_budget_of_the_compare_follows_the_machine_and_finds_a_slower_compiler`). What it does not find is a compiler that gets slower in everything, which writes the runtime slower too: the gate `compiler-speed` holds that
one, by `main`'s compiler beside the change's (issue K1427).

Each change that adds tests moves every job that runs the gate closer to its limit, and each that
adds red proofs moves the job `self-tests`, the one that replays them; so the failure comes back more
often, on heads that have nothing to do with it, and on a slow runner first.

The limit is there to end a hang, not to measure speed. Its size has to leave room above the slowest
run seen, and the gate's own limit has to end before the limit of the job around it, or the job is
stopped before the gate reports its own limit.

## What to do

- Before a class gets another part or the budget gets larger: read why the class is long. A theory with a row for each case of the corpus whose
  row walks all cases takes the square of the corpus, and no part and no number holds that for long. A row reads its own case. `judgment step`
- A compare of the stages near its budget: divide the time to the build of stage 2 by the time of stage 1's runtime in the same line, on this head and on earlier heads of
  `main`. Where that share rose, profile stage 1 on its own source before the budget is touched. `judgment step`
- A run that ends with "no answer within N s" and names no test: compare the step's time with the
  limit on earlier heads before reading it as a hang of the change. A failure at the limit after steps
  near it on earlier heads is the suite's time. A failure after steps far below it is read as a hang,
  which can come and go and pass when run again, as a child that holds its program's output does
  ([an-orphan-holds-the-output-of-its-program.md](an-orphan-holds-the-output-of-its-program.md)).
- The first fix is the parts: a run of a part prints the part's time and its longest classes, so a part that nears its budget
  gives one of them to another part, by its name in `PARTS`, or the suite gets a part more, which the matrix of both workflows
  then names too (gate `ci-config`). No test is lost by either: the part without names takes what no other part names. Where the
  longest class takes nearly the whole time of its part, neither helps: that class is split in two, as `RunTests` is.
- The second is the budget, raised with room above the slowest run seen: the gate's `PART_TIMEOUT`, or `TIMEOUT` for the
  Arm job and a whole run by hand, and the
  `timeout-minutes` of a job that would cut the gate off. The self-test case "the budget of the tests
  and of the version, with what a job spends outside the gate, ends before the limit of every job
  that runs it" holds a job's budget and its share in `JOBS`, with `VERSION_TIMEOUT`, within that job's
  `timeout-minutes`, for the jobs `windows`, `compiler-arm` and `suite`; a workflow that is gone or has no such job, and a job that
  names no limit or more than one, count as a limit of 0, so the case is red.
- A share in `JOBS` is a measured time with room, not a bound anything enforces. When a job's run nears its limit, measure the
  steps again and raise the share and the limit in a change of their own, with the runs named; the replay of the
  red proofs, which grows with the ledger, has a job and a limit of its own that no case holds. The forge stamps every
  line of a job's log with its time, so the line `tools/gates.py` prints before each gate gives that
  gate's start: `2026-11-17T02:12:40.6252889Z === gate: tools/compiler_gate.py` in run 43999911205.

Gate: `self-tests`: the case above, with its four red proofs in `tools/red_proofs.json` (`TIMEOUT`
raised past a job's limit, the share of `suite` raised past its job's limit, a workflow name with no
file, a limit pattern that matches nothing), the cases of the reader of a job's one limit, and the cases of
the parts: each test in exactly one, a class nobody listed in the part without names, a floor for each. That a share still covers what its job spends
outside the gate is a `judgment step`: the shares are read by hand from the logs, and nothing
measures them again.
