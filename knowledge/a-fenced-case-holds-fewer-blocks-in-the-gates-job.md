---
name: a-fenced-case-holds-fewer-blocks-in-the-gates-job
description: The fenced twin of `memory/closure-chain-freed.kz` freed 300000 lambdas under the fence in a local run and printed nothing under the fence in the gates job, at 300000 and again at 150000 lambdas (pull request K846, runs 49669757698 and 49683450007, 2026-12-16); at 100000 lambdas, one block each and two mappings each under the fence, it passed there (run 49694556362). A fenced case passed in the gates job with 100000 live blocks and printed nothing with 150000: keep one at 100000 at most, while a local run holds far more
metadata:
  type: feedback
---

## What happened

Pull request K846 added `memory/closure-chain-short-freed.kz`, the twin of `memory/closure-chain-freed.kz` that `RunTests` runs
under the fenced allocator as well as plain (`ListTests.Fenced`): a chain of closures, each link the environment of one lambda,
one block, which the fence gives pages of its own with an inaccessible page after them, two mappings. The twin holds the work
list's release under the fence, and the million links of `memory/closure-chain-freed.kz`, run plain alone, hold a release that
does not nest: on 3eb2688, before the change, a release that calls itself for each link ended 150000 lambdas with
`stack-overflow` and freed 100000.

| lambdas | fenced local run | fenced run in the `gates` job |
|---|---|---|
| 300000 | passed | printed nothing (run 49669757698, head 57e4d39) |
| 150000 | not run there | printed nothing, the test's time 2 s (run 49683450007, head 216c08f) |
| 100000 | passed | passed (run 49694556362, head a0ff7be) |

Each red run failed on that one case of 12169, and its plain run passed. The twin of 100000 links through a field,
`memory/closure-field-chain-short-freed.kz`, one environment a link as well (its `data` type is no block,
[a-plain-data-type-is-no-block.md](a-plain-data-type-is-no-block.md)), passed fenced in all three runs.

What ended the program there was not read: `RunTests.RunCase` compares the printed lines first (`Expected: ["built",
"freed"]`, `Actual: []`), so the log holds neither the exit code nor the error stream. Inferred: a limit of the job's runner that
a local run does not have, which a count of live blocks reaches, such as the count of mappings a process may hold
(`vm.max_map_count`), which is 1048576 where the million-link cases were seen ending with `allocation-failed` under the fence
(their reasons in `RunTests.NotFenced`). Not counted: the blocks of the chains through lists and maps that run fenced there,
`memory/data-chain-map-freed.kz` with 100000 links among them, so whether the bound is one of blocks alone is not known.

The job runs in its own image on the forge's runner ([the-gates-job-runs-in-its-image.md](the-gates-job-runs-in-its-image.md));
a green local run, in a local build of that image too, shows nothing of the runner's limits.

## What to do

- A fenced case passed there with 100000 live blocks and printed nothing with 150000: keep a case that runs under the fence at
  100000 live blocks at once at most, and count each
  environment of a closure, each block of a list or a map, each instance and each data type laid out as a block in a link.
- A chain that must be longer to show its point runs plain alone, in `RunTests.NotFenced` with its reason, beside a fenced twin
  of at most that many blocks, as `memory/closure-chain-freed.kz` and `memory/closure-chain-short-freed.kz` are.
- A fenced run that passes locally and prints nothing in the job `suite (fenced)` alone (the job `gates` ran the suite before issue K1182): count its live blocks before reading it as a
  defect of the change, and read the run's exit code and error stream where the job can show them.

Gate: `compiler-tests` in the job `suite (fenced)`, red there for a fenced case past that job's limit; that a new fenced case holds at
most the 100000 live blocks seen to pass there before it is pushed is a `judgment step`.
