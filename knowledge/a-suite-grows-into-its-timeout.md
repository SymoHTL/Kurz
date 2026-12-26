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
  to 17, on the heads of pull requests 556 to 562. Two runs met the gate's limit: 43985873704 (pull
  request 561's head `70d53e1f`, which had passed in run 43983648390) and 43999911148 (pull request
  562's head `7b9ad8be`). Both were green when the failed job was run again, the first with its step
  at 864 s.
- The `gates` job, the required check, took 14 to 17 minutes on the same heads, but 23 min 44 s in
  run 43999911205: 641 s in the replay of the red proofs, 743 s in the compiler gate, the rest in the
  container and the other gates. The table of the gates is the last thing `tools/gates.py` prints, so
  a job stopped at its own limit ends before it.

The limit was raised to 1200 seconds and the jobs' limits around it, and the suite grew into that
too:

- On 2026-11-24 the Windows job's step took 729 to 1178 s on the heads of pull requests 615, 623 and
  631 and on `main`: 729 s and 1178 s on the same head `732957f9` (runs 45473652225 and 45473510913),
  1055 s on `main` at `bdbaa03a` (run 45469331519). Three runs met the 1200 with no test named, on
  the heads `be86c412` (run 45465952795, whose head passed in run 45465716598) and `2f6c1413` (runs
  45471979520 and 45472163974). The same head's step differs by 449 s between two runs, so a step
  near the limit on one runner is past it on a slower one.
- The limit went to 1800 seconds, and the jobs' limits to 40 minutes for `compiler-windows` and
  `compiler-arm` and 50 for `gates`, so that the budget with each job's share still ends before its
  job's limit.
- On 2026-12-02 the Windows job's runs of the gate that passed took 1073 to 1916 s on the heads of
  pull requests 705, 710, 711 and 712 and on `main`: 1073 s on pull request 710's head `6217079f`
  (run 46969116174, its "Build and test the compiler" from 20:59:17 to 21:17:10 UTC), 1416 s on the head `fd7306ca` (run 46961874081),
  1566 s on `main` at `e0a1eb3` (run 46956035481), and 1916 s on pull request 712's head `51b2c0ef`
  (run 46976241813), which had the budget of 2700. Two runs met the 1800 with no test named, on the
  heads `0adad2c2` (run 46937105718) and `fd7306ca` (run 46966783186, the head that passed in 1416 s
  in run 46961874081). The `gates` job took up to 38 minutes of its 50 (run 46953607720).
- The limit went to 2700 seconds, and the jobs' limits to 50 minutes for `compiler-windows` and
  `compiler-arm` and 65 for `gates`, so that the budget with each job's share again ends before its
  job's limit.
- On 2026-12-12 the gate's part of the Windows job took 1495 to 1918 s in runs that passed, on the
  heads of pull requests 777, 776 and 779: 1495 s on 777 (run 48987726799), 1639 s on 776 (run
  48981435686) and 1918 s on 779 (run 48983192994), against the budget of 2700; a run of 777 that
  failed took 2263 s (run 48974506816). Each of those changes builds more of the language for Windows
  and runs tests there that were refused before (issue 775), and they stack on one another in `main`,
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

The limit of one command inside a test is grown into the same way. On 2026-12-25 the Windows job ended
`SelfHostTests.Stage_1_s_own_tests_pass_under_kurz_test` with "gave no answer within" its 2 minutes (run
51806346536): it runs `kurz test` on the compiler written in Kurz, which builds that compiler and starts a
process for each of its test blocks, 429 at that head. It has a limit of its own, 10 minutes, since then. The
cost: a run of `kurz test` that hangs there ends at 10 minutes in place of 2.

Each change that adds tests moves every job that runs the gate closer to its limit, and each that
adds red proofs moves the `gates` job, the one that replays them; so the failure comes back more
often, on heads that have nothing to do with it, and on a slow runner first.

The limit is there to end a hang, not to measure speed. Its size has to leave room above the slowest
run seen, and the gate's own limit has to end before the limit of the job around it, or the job is
stopped before the gate reports its own limit.

## What to do

- A run that ends with "no answer within N s" and names no test: compare the step's time with the
  limit on earlier heads before reading it as a hang of the change. A failure at the limit after steps
  near it on earlier heads is the suite's time. A failure after steps far below it is read as a hang,
  which can come and go and pass when run again, as a child that holds its program's output does
  ([an-orphan-holds-the-output-of-its-program.md](an-orphan-holds-the-output-of-its-program.md)).
- The fix is the budget, raised with room above the slowest run seen: the gate's `TIMEOUT`, and the
  `timeout-minutes` of a job that would cut the gate off. The self-test case "the budget of the tests
  and of the version, with what a job spends outside the gate, ends before the limit of every job
  that runs it" holds `TIMEOUT + VERSION_TIMEOUT` plus each job's share in `JOBS` within that job's
  `timeout-minutes`, for `compiler-windows.yml`, `compiler-arm.yml` and `gates.yml`; a workflow that
  is gone, names no limit or names more than one counts as a limit of 0, so the case is red.
- A share in `JOBS` is a measured time with room, not a bound anything enforces: the replay of the
  red proofs grows with the ledger. When a job's run nears its limit, measure the steps again and
  raise the share and the limit in a change of their own, with the runs named. The forge stamps every
  line of a job's log with its time, so the line `tools/gates.py` prints before each gate gives that
  gate's start: `2026-11-17T02:12:40.6252889Z === gate: tools/compiler_gate.py` in run 43999911205.

Gate: `self-tests`: the case above, with its four red proofs in `tools/red_proofs.json` (`TIMEOUT`
raised past a job's limit, the `gates` share raised past its job's limit, a workflow name with no
file, a limit pattern that matches nothing), and the cases of the reader of a workflow's one limit,
with the red proof that reads the first of two. That a share still covers what its job spends
outside the gate is a `judgment step`: the shares are read by hand from the logs, and nothing
measures them again.
