# CLAUDE.md — Kurz

Kurz is a programming language. This repository is **public**. It holds the design record, the
language reference with its conformance corpus, a knowledge store, the quality tools that gate
them, and `compiler/`, the one directory the tree gate admits for the compiler's files.
The quality tools compile nothing; `compiler/` is where a compiler of Kurz is admitted, and its suite
builds and runs every corpus case the compiler emits, while the expectation of every other case is
read against its rules (HAZARD #1).

Load [INDEX.md](INDEX.md) first and open an entry when its hook matches the task. Long procedures
are skills in `.claude/skills/`: `change-walk` (branch, gates, pull request, review, merge) and
`design-round` (a round of design questions and its record). `judgment step`

## Build & Test

The commands are written for Windows; elsewhere `py -3` is `python3`, as in CI.

- `py -3 tools/gates.py` runs every gate; `--pr N` adds the pull-request gates. CI runs the same
  file with `python3`. A gate ends as PASS, PARTLY, FAIL, BROKEN, NOT RUN or N/A; the docstring of
  `tools/gates.py` is the one definition of what each verdict does to the run. FAIL and BROKEN
  (the gate could not start) are red everywhere. NOT RUN (a pull-request gate without its pull
  request) is red in CI. PARTLY (the gate named something it could not read) is red, unless the
  gate is listed in `tools/gates.py` with the issue that records the unread part. The one listed
  gate is `merge-checks` (#7): it ends PARTLY on every CI run and `gates` stays green. A green
  `gates` therefore says "nothing wrong in what could be read"; the table at the end of the log
  says which gate read only a part. Gate: the `gates` job.
- `py -3 tools/<tool>.py --self-test` runs one tool's cases. A changed decision needs a case, and
  the case needs an entry in `tools/red_proofs.json` naming the mutation that turns it red.
  Gate: `self-tests` replays every recorded mutation and fails when one no longer turns its named
  case red. A decision that has no case is invisible to it: review rule "tools". The ledger is
  written one entry per line, two spaces in, text as it is, as `py -3 tools/red_proof.py --format`
  writes it: a ledger written back another way differs on every line, and the review reads and
  bills the whole file as a change ([knowledge/a-re-serialized-ledger-is-a-whole-file-diff.md](knowledge/a-re-serialized-ledger-is-a-whole-file-diff.md)).
  Gate: `self-tests`.
- A self-test never starts the replay. A self-test that reaches `red_proof.replay()` starts the whole
  replay again inside itself, without end: on 2026-11-02 a mutation of the evidence tool's
  `--self-test` dispatch made its self-test fall through to the recompute that `--print` runs, which
  replays the ledger ([knowledge/a-replay-inside-a-replay-has-no-end.md](knowledge/a-replay-inside-a-replay-has-no-end.md)).
  `tools/red_proof.py` marks every self-test it starts with `KURZ_RED_PROOF_REPLAY`, and a replay
  that finds the mark refuses before it copies anything. The case of `tools/red_proof.py` that calls
  `replay()` with the mark cleared runs it only while its stand-ins for the copy and the check are
  both in place. Gate: `self-tests` (the cases of the refusal, of the mark and of the stand-ins, and
  their red proofs). A mutation proved by hand, outside the ledger, runs with the mark set, in a
  process group of its own, under a timeout that ends the group; no self-test calls `check()`, which
  runs the self-tests in the tree it is given and has no such guard, on the real tree; and another
  case whose mutation would reach `replay()` reaches a stand-in or the mark's refusal, as the evidence
  tool's stand-in for `red_proof.replay` does: `judgment step`.
- `cd compiler && dotnet test Kurz.sln -c Release -p:RestoreLockedMode=true --disable-build-servers`
  builds the compiler and runs its unit tests, with the SDK that `compiler/global.json` pins (the
  dotnet host reads it from the working directory, so the command runs inside `compiler/`) and the
  packages the lock files pin; `compiler/README.md` says what the suites cover.
  `py -3 tools/compiler_gate.py` is that run as the gate reads it: red when `compiler/NuGet.config`
  is missing, is not well-formed XML, does not open its package sources with `<clear />` or maps no
  package to a source; on a failed test, a skipped test, fewer passed tests than its floor, no
  summary line at all, a non-zero exit with no failed test, a restore outside the lock files, a
  missing `dotnet` or a run out of time; then it runs `kurz --version`, prints what the command
  wrote, the compiler's version, the major release of LLVM the compiler pins and the clang it found
  with that clang's release, and is red where the command refused that clang or found none, as
  section 2 of the design record requires of it. The suites need the clang of that release, so on
  a machine without it the gate is red: run the gates in the image the `gates` job runs in
  ([knowledge/the-gates-job-runs-in-its-image.md](knowledge/the-gates-job-runs-in-its-image.md)).
  The same gate runs on Windows in the workflow `compiler-windows`, which installs the pinned
  release on every run and which the ruleset does not require: a red Windows run holds no merge
  (HAZARD #30). The workflow `compiler-arm` runs the gate's tests of the actors' stacks, of `naked` and of the
  compiler written in Kurz (`SelfHostTests`) on the forge's hosted Arm runner, `py -3 tools/compiler_gate.py --arm`, installing the pinned release
  as the Windows job does, and is not required either (HAZARD #30). Gate: `compiler-tests`, in every
  gates run.
- A run of the suite keeps on the disk only the programs of the tests that run at one moment. A build hands its
  IR to clang on its standard input and writes no `.ll` file (`Builder.Build`); a program's directory goes when the
  test that built it ends (`ProgramsEndWithTheirTestAttribute`), so a build kept across tests is made outside a test,
  in a fixture's constructor, since xunit runs a class's constructor for each test; each class's `Toolchain` builds into a place of its own under `kurz-tests`
  in the temp path, on Linux `kurz-tests-` with the account's number and refused where another account owns it
  (`Place`), which `SIGTERM`, `SIGINT` and `SIGQUIT` remove, once the builds under way ended, before they end the
  run, and a new `Toolchain` removes the place a run killed outright left. On 2026-12-04 a full run kept every program to its
  end, 3.7 GB in 1725 directories at one sample of it and 4671 MB in 2161 at the peak of the measured run, 88% of the
  sample IR text, and wrote it to the disk of the temp path on every run
  ([knowledge/a-run-of-the-suite-keeps-only-what-its-tests-run.md](knowledge/a-run-of-the-suite-keeps-only-what-its-tests-run.md)).
  Gate: `compiler-tests` (`ToolchainTests` for a build's directory, a test's end, a left place, the account's own
  directory and a removal that waits for a build under way, `PlaceTests` for a name that is no UTF-8, which a test's
  program leaves in its place and .NET's own removal cannot take, and for a directory swapped for a link while its
  place is removed); a build kept across tests that a test makes, which goes at that test's end, a file a
  test writes itself, outside `Toolchain.Build`, which stays to its class's end, the IR texts that `EmitterTests`,
  `ListTests` and `ThreadsTests` write for their own reads among them, and the handler of the signals, which no test
  sends and three runs of 2026-12-08 showed, one stopped by each signal: `judgment step`.
- `py -3 tools/lint_reference.py --sync` rewrites every sample in `reference/` from its corpus
  file. Change the `.kz` file, then sync: a sample edited by hand is red until it is overwritten.
  Gate: `reference`.
- Once per clone: `git config core.hooksPath .githooks`. Without it a push skips the tree gate.
  Gate: `push-hook`, in local runs only, where it is red until that line was run; HAZARD (#4) on
  a clone where nobody runs the gates.
- What the CI jobs depend on: PyYAML, pinned with the hash of one wheel in
  `tools/review/requirements.txt` (the CPython 3.12 x86_64 wheel the images have: another Python
  fails the install, loudly), and in the review job the Claude CLI, pinned to an exact version in
  `.github/workflows/review.yml`. The `gates` job runs in the image `ci/Dockerfile` defines, named
  in `gates.yml` by its digest: a base named by its digest, clang of the LLVM major the compiler
  pins (`Clang.PinnedMajor` in `compiler/Kurz.Compiler/Build/Clang.cs`, the one definition of that
  major, to which `ci-config` holds the image's `LLVM_MAJOR` and the Windows job's release), from the
  packages LLVM publishes, the SDK `compiler/global.json` pins and gh, each download
  checked by its hash or its key, as section 2 of the design record says (the owner, 2026-10-22,
  "Public GHCR image"). `.github/workflows/image.yml` builds it and publishes it to the GitHub
  container registry on a push that changes it; the walk of a change to it, and the local run of
  the gates in the same image, are in
  [knowledge/the-gates-job-runs-in-its-image.md](knowledge/the-gates-job-runs-in-its-image.md).
  The other jobs run on hosted runners named by their versioned labels: the forge offers no
  digest for a hosted image. Of those images the tools use python3, node (for the CLI), gh (every
  forge call) and git, of the Windows image zstd and tar, which unpack LLVM's archive there, of the Arm
  image curl, zstd, tar and sudo, which fetch it and unpack it into `/usr/local` there, and of
  the gates image python3, git and the point release of the pinned LLVM major, which the
  distribution's and LLVM's packages give on the day the image is built, and the .NET runtime that
  `actions/setup-dotnet` installs in the Windows and Arm jobs beside the SDK `compiler/global.json` pins,
  10.0.15 on 2026-11-10, the day that patch was released
  ([knowledge/a-test-of-dotnets-own-text-breaks-on-a-runtime-patch.md](knowledge/a-test-of-dotnets-own-text-breaks-on-a-runtime-patch.md)):
  none of them pinned to a version, HAZARD (#15). The runtime stays open because `kurz` is a .NET 10
  command that does not carry its runtime: .NET runs it on the newest patch a machine has, and the
  job installs the newest patch too. The Windows job installs the release `LLVM_VERSION` names, of the major the
  compiler pins, from a cache of LLVM's archive for Windows, which it checks by the SHA-256 in
  `LLVM_SHA256` before it unpacks it.
  Gate: `ci-config` (pip with `--require-hashes`, the CLI's exact version, the runner labels, the
  gates image by its digest and the facts of its Dockerfile, the LLVM major of the image and of the
  Windows job against the compiler's).

### Before debugging the diff: stale output and phantom results

Each line names a trap; its evidence is in the entry it links.

- Green here, red in CI: a local run reads the working tree, CI reads commits
  ([knowledge/local-run-reads-the-working-tree.md](knowledge/local-run-reads-the-working-tree.md)).
  `judgment step`
- A mutation that still passes, in CI only or locally only: stale bytecode
  ([knowledge/stale-bytecode-hides-a-mutation.md](knowledge/stale-bytecode-hides-a-mutation.md)).
  Gate: `self-tests` (the replay writes no bytecode).
- A change to `tools/review/` or `.review/` reviews nothing until it is merged: the review in CI
  runs the default branch's workflow, reviewer and rules
  ([knowledge/the-review-runs-the-default-branch.md](knowledge/the-review-runs-the-default-branch.md)).
  Gate: `ci-config` (the checkout is pinned to the default branch).
- Numbers in `guides/quality-bar-evidence.md` are generated. Run `py -3 tools/quality_evidence.py`;
  a number typed by hand does not pass. Gate: `knowledge` (the digest of the blocks, and the TTL).
- Files under `tools/**/fixtures/` are payloads the platform really sent. Capture a new one;
  do not write one. Gate: review rule "tools".
- A head with no `gates` run at all, its required check pending: a merge conflict, or a
  workflow-skip literal in the head commit
  ([knowledge/a-skipped-job-reports-success.md](knowledge/a-skipped-job-reports-success.md)).
  Gate: the pre-push hook refuses a skip literal in a commit message; HAZARD (#4) where it is off.
- A pushed commit with no run at all, while the pull request shows the head before it with that
  head's checks, green or not: a push the pull request did not take up. The sign, a minute or more
  after the push, is the branch on the forge (`git ls-remote`) naming a commit the pull request's
  `headRefOid` does not. An empty
  commit on the pushed one, pushed as any push, woke the pull request once (2026-11-09, pull
  request 426; [knowledge/the-pull-request-shows-the-old-head-after-a-push.md](knowledge/the-pull-request-shows-the-old-head-after-a-push.md)).
  HAZARD (#432): the merge tool refuses the old head only when it is given the pushed commit, or
  when that head is behind `main`.
- A compiler gate that ends with "no answer within N s" and names no test: read the step's time on
  earlier heads first. After steps near the limit, the suite grew into the gate's budget; after steps
  far below it, the run is read as a hang, which can come and go and pass when run again, as an
  orphan child does ([knowledge/an-orphan-holds-the-output-of-its-program.md](knowledge/an-orphan-holds-the-output-of-its-program.md)).
  On 2026-11-17 two Windows runs met the 900 s the gate had, after steps of up to 887 s on earlier
  heads (run 43929000363), and the `gates` job took 23 min 44 s of its 25
  ([knowledge/a-suite-grows-into-its-timeout.md](knowledge/a-suite-grows-into-its-timeout.md)).
  The budget, with what each job that runs the gate spends outside it, ends before that job's
  `timeout-minutes`. A test whose program `gave no answer within 30 s`, the limit of a program's run,
  is the same at that limit: the fenced program of `RegexTests`' backtracking engine, 818441 blocks in
  one run, met it three times in the `gates` job (runs 43260266243, 43624514303 and 43634665720), and
  its work is split into programs of at most 1500 rows since 2026-11-19
  ([knowledge/a-fenced-program-grows-into-the-limit-of-its-run.md](knowledge/a-fenced-program-grows-into-the-limit-of-its-run.md)).
  Gate: `self-tests` (the compiler gate's case of the budget and its red proofs), and `compiler-tests`
  for the split's rows (the two tests through `RegexTests.HoldToNet`); that a job's share still covers
  what it spends outside the gate, and that a program a test runs stays well within its limit, are a
  `judgment step`.
- A run of a program that comes back at its limit with "an orphan holds its output": a child the
  program left running held its streams after the program ended, a forked server whose `kill` an
  error skipped among them. A run of the suite waited on such a child for 80 minutes on 2026-11-05
  ([knowledge/an-orphan-holds-the-output-of-its-program.md](knowledge/an-orphan-holds-the-output-of-its-program.md)).
  Gate: `compiler-tests`
  (`CaptureTests.A_child_that_holds_the_output_after_its_program_ended_ends_the_run_at_its_limit`, and
  for the holders it ends, the other tests of `CaptureTests`).

## Tests: every decision is proven

1. **A case must be able to fail.** A negative case carries a positive control; an `all()` over a
   collection that can be empty checks that it is not; a captured payload that holds none of the
   thing under test (the status fixture captured on 2026-10-01, before the first status, which
   the first status exposed on 2026-10-07) is captured again once the platform has sent one, and
   the case over it has a floor. Gate: review rule "tools" for the floor; the re-capture is a
   `judgment step`.
2. **Every recorded case was seen red.** The mutation is recorded and replayed on every run, so a
   gate that went soft turns the build red. Gate: `self-tests`.
3. **Unchecked never looks clean.** A scan that is satisfied by finding nothing has a floor; a
   failed command is a refusal; a gate that could not start is BROKEN; a pull-request gate without
   its pull request prints NOT RUN; a gate that could read only part says which part and ends
   PARTLY, never PASS. Gate: `self-tests` (each tool has its floor and refusal cases).
4. **No retry of a failure.** A red gate is fixed, not re-run; a retry is for infrastructure,
   after you know why it failed. One case is no retry: a review that stopped on `budget` is
   continued by running it again, because what converged is replayed and the first run of a head
   that stopped so took its round's label off again; a second run of that head that stops on
   `budget` is the round (the rule "A pull request gets at most one review round").
   `judgment step`
5. **A paid result is in the log before it is posted.** A tool whose result cost money or time
   prints it in full, in an encoding that cannot fail on a character, before the first write that
   can be refused; it paces its posts to the forge and waits on a rate-limit refusal
   ([knowledge/a-paid-result-is-printed-before-it-is-posted.md](knowledge/a-paid-result-is-printed-before-it-is-posted.md),
   [knowledge/a-windows-log-takes-the-ansi-code-page.md](knowledge/a-windows-log-takes-the-ansi-code-page.md)).
   A text the reviewer posts is made public whole before any cut of it and again after its joins
   and cuts, and its encoding, the marker, is written so that it holds no shape its payload does
   not, so that its own guard refuses no paid result whose payload holds none (issue 797,
   [knowledge/a-post-s-own-encoding-can-make-a-shape-its-text-does-not-hold.md](knowledge/a-post-s-own-encoding-can-make-a-shape-its-text-does-not-hold.md)).
   Gate: `self-tests` (the reviewer's cases for the order, the encoding, the pace and the wait, and
   of issue 797 for a post made public after its joins and cuts, and of the round of pull request
   804 for a title made public whole before its cut, and the compiler gate's cases for the
   encoding, one of them through `main`).
6. **A paid run starts on a bill that was counted, not remembered.** Every review run a session
   starts spends the owner's seat: a run off the pipeline, a dispatch
   (`gh workflow run review.yml`), and the run the forge starts by itself when a session marks a
   pull request Ready or pushes to a Ready one; the Ready run alone is skipped when the head
   carries the label `reviewed-<its sha>`, which a completed off-pipeline review of that head adds.
   A run whose every file replays from the cache makes no pass and spends nothing (the rule "A pull
   request gets at most one review round").
   A run in CI starts without a question to the owner: the question before every run, set on
   2026-10-02, was retired by the owner on 2026-10-07 after it had stalled every round; the bill
   is counted before the run and named in the report after it. A run off the pipeline spends the
   seat at local prices and starts only after the owner said go to a bill that was named. The
   bill is batches times passes times the price of a pass where it runs (in CI 0.19 to 0.52 USD,
   the mean of a pass in the dearest run seen, 0.5119 on 2026-10-10, rounded up,
   off the pipeline about 1.3 to 1.8 USD, measured in
   [knowledge/what-a-review-pass-costs.md](knowledge/what-a-review-pass-costs.md)), with the batches from
   `py -3 tools/review/review.py --pr N --plan` on the head that will be reviewed; a run in CI
   takes every pass up to the cap, so its bill is the plan's upper bound. On 2026-10-02 a bill was
   named from the 20 batches of an earlier run; the head had grown to 30, and the run was stopped
   at its first line ([knowledge/what-a-review-pass-costs.md](knowledge/what-a-review-pass-costs.md)).
   A run that started is a bill, cancelled or not: on 2026-10-07 a run cancelled while the forge
   still listed it as queued was already on a runner, and two of its batches finished a pass
   before the signal reached it ([knowledge/a-cancel-does-not-beat-the-runner.md](knowledge/a-cancel-does-not-beat-the-runner.md)).
   Gate: `self-tests` for the plan (it calls no model and posts nothing) and for the label a
   completed off-pipeline review adds, `ci-config` for the clause of the workflow that skips the
   Ready event of a labelled head; counting and naming the bill, and the go-ahead for a run off the
   pipeline, are a `judgment step`.
7. **An expectation nobody runs is not a proof.** The compiler's corpus runner (`RunTests` in
   `compiler/Kurz.Compiler.Tests/`) builds every case that expects a run and that the compiler
   emits, runs it, and holds what it prints, its exit code and its error line to the header; it
   lists each case it does not run with the construct or the reason, refuses a stale entry and
   has a floor. The lint checks the shape of every case; the expectation of a case the runner does
   not run is decided by reading it against the rules it names
   ([knowledge/samples-obey-the-rules-beside-them.md](knowledge/samples-obey-the-rules-beside-them.md)).
   Gate: `compiler-tests` for the cases the runner runs; HAZARD (#1) for the rest; review rule
   "corpus" carries the defect shapes.

## CI

- Two required checks on a pull request into `main`: the job `gates`, and the commit status
  `review`, both `success` on a head that is up to date with `main`. A merge into `main` therefore
  puts every other open pull request behind: its branch takes `main`, the new head gets a new
  `gates` run and needs a new `review` status, which only another review run posts.
  Gate: the ruleset, asserted by `merge-checks`.
- The `gates` job runs the pull request's own copy of the gates: a change that weakens a gate is
  judged by the weakened gate. HAZARD (#16); the reviewer, which runs the default branch's rules,
  flags a weakened gate without its reason.
- The status `review` is posted by a review run: `success` when a review completed, `error` when
  the run ended as `REVIEW DID NOT COMPLETE`. Without a run the check stays pending. A review that
  stopped at the pass cap with defects above low still open completed, and posts `success` with
  "NOT converged" in its description: HAZARD (#17). Nothing proves that a status of this name came
  from a completed review: every workflow run of the repository, and everyone who may write
  statuses, can post it. HAZARD (#11). The pinned check accepts this status: seen once, on
  2026-10-07, when pull request 22 was mergeable on it alone and merged with no waiver through the
  fixed copy of the merge tool on the branch that carried the fix (#5, closed); nothing re-checks
  the platform on that, HAZARD (#24), and it fails closed: a status the ruleset stopped accepting leaves the
  merge pending, never open. The tool reads the status from the list of statuses, an endpoint that names
  the creator, which the combined status does not ([knowledge/the-combined-status-drops-the-creator.md](knowledge/the-combined-status-drops-the-creator.md)).
  Gate: `self-tests` for the tool's read of the captured status; the platform's acceptance is a
  fact seen, not a gate.
- `gates` red: read the `=== gates` table at the end of the log and fix the first row that turned
  the run red: FAIL, BROKEN or NOT RUN, or PARTLY on a gate that is not listed (the docstring of
  `tools/gates.py` is the one definition). A red `pr-title` or `pr-breadth` is fixed by editing
  the title or the description, which runs the job again; the others by a push. `judgment step`
- `review` pending: no review of this head posted a status. Look for a running `review` run in the
  Actions list before a dispatch: a new run cancels it, and both are billed. A Draft and a pull
  request from outside are reviewed on demand: `gh workflow run review.yml -f pr=N`.
  `judgment step`
- `review` pending on a Ready pull request, and no `review` run in the Actions list at all:
  [knowledge/pull-request-target-is-blocked-by-default.md](knowledge/pull-request-target-is-blocked-by-default.md).
  Dispatch the review as above. The policy that allows the event is the owner's setting:
  HAZARD (#10).
- `review` pending on a Ready pull request whose head carries the label `reviewed-<that head's
  sha>`: the job skips the Ready event of such a head by design, because its review ran off the
  pipeline, which posts no status; the merge needs the owner's approval for that head
  (`--over-red`). An unlabelled head current at Ready is reviewed by the Ready's run, a head pushed
  after Ready by its push's run; a head whose run did not start gets a dispatch. Gate: `ci-config`
  pins the clause; asking the approval is a `judgment step`.
- A review run that failed (the status says `error`): read the run's last line,
  `REVIEW DID NOT COMPLETE (kind)`. `usage-limit`: wait for the reset, do not run it again now.
  `credential`: the owner fixes the secret. `budget`: run it again on the same head; what the run found is posted,
  what converged is replayed, and the first such run of a head took its round's label off again, so the next run continues;
  the second run of that head that ends on `budget` keeps its label and is the round, a round at the cap that did not
  complete, whose merge needs the owner's approval for that head (the over-red rule). `base`: the pull request does not
  target `main`, so a status on its head would vouch for a diff nobody reviewed; retarget it, or
  review it off the pipeline. `cap`: the pull request had its one review round, and this head has a
  file the cache does not answer; no run follows, and the rule "A pull request gets at most one
  review round" says what does. `rules`,
  `oversized`, `empty`, `bad-diff`: the line says what to do. A run that labelled the pull
  request is a round whatever kind it ends with (that rule), so running it again after any of
  them, `usage-limit`, `head-moved` and the reviewer's own defects among them, takes the
  one round, and after it no run follows; but a run that `usage-limit` ended before any paid pass,
  and the first run of a head that ended on `budget`, took its label off again, says so in its note and its status,
  and is no round, so the run after it is the round, after the reset for the limit.
  `judgment step`
- A branch behind `main` fails what `main` already fixed: update the branch before debugging. At
  the review cap the update is a new head outside the first case of the over-red rule: it merges
  green where the cache answers it whole (the rule "A pull request gets at most one review round"
  says when), over red with no question where the second case of the over-red rule holds, and
  otherwise with the owner's approval for that head. The dry run of the merge tool at the head the round reviewed says, in its refusal of
  the branch behind `main`, whether the round converged on every file (that rule). Gate:
  `self-tests` for what the refusal says (`merge_pr.taking_main`); the rest is a `judgment step`.

## Architecture

`kurz-design.md` records what the owner decided. `reference/` states the same design rule by
rule, each rule with an id and a status, and `corpus/` holds its cases: one small program per
file, with what it prints or the error it raises. `knowledge/` and `guides/` hold what a later
session must know; `INDEX.md` is their index. `tools/` holds the gates (one runner, `gates.py`),
the reviewer and the merge tool; `.review/` holds what the reviewer enforces;
`.github/workflows/` runs both, the compiler's Windows and Arm jobs and the build of the image `ci/Dockerfile`
defines, which the `gates` job runs in. `compiler/` is the compiler's
directory, the one directory the tree gate's allowlist was widened by for it: there it admits
`.cs`, `.csproj`, `.sln`, `.props`, `.targets`, `.json`, `.md` and `.editorconfig` files outside
`bin/`, `obj/` and dot-directories, plus `compiler/NuGet.config` by name and the `.kz` files of the
compiler written in Kurz under `compiler/` (the owner, 2026-12-03, issue 763, "Under compiler/"), in
`compiler/kz/` *(assumed: the directory)*, and C# sources and
project files nowhere else. It holds the
library `Kurz.Compiler` (`Text/` reads a source file, `Syntax/` lexes and parses it, `Semantics/`
checks the tree against the rules of chapters 1 to 3, 5, 6, 8 to 10, 11's raw forms and 13's calls on files that
`compiler/README.md` lists, and says `not supported` to the rest, `Emit/` turns a program the checker read
in full, the runtime of its target and the standard library into LLVM's IR, `Corpus/` reads a case header,
`Build/` finds the clang of the pinned LLVM major, carries and checks the runtime and the standard library,
builds a program into an executable, and is the
command `kurz`, whose program is `Kurz/`), the xunit suite `Kurz.Compiler.Tests`, which runs every corpus case
through the front end and every case it reads clean through the checker, builds and runs every case that
expects a run and that the compiler emits, and checks the runtime and the standard library for every target, and
`compiler/README.md`. `runtime/` holds the runtime a built program links, written in Kurz (design record,
section 2): `common/` and a directory per target, where the tree gate admits `.kz` files at any depth and the
compiler refuses or says `not supported` to a place it does not read, and which the
build of the compiler embeds. `std/` holds the standard library's Kurz code, the allocator of section 3
(design record, section 2: the owner, 2026-10-24), where the tree gate admits `.kz` files at any depth and the
compiler refuses or says `not supported` to a place it does not read, and which the build of the compiler embeds too and
a build compiles with every program, as it compiles the runtime. The map of every gate is
[knowledge/diagram-gate-map.md](knowledge/diagram-gate-map.md).

## Critical Rules

### A rule ships with its gate (hard rule)

A rule lands together with the test, lint or job that goes red when someone breaks it, named at
the end of the rule. If no gate can be built it is a HAZARD, labelled with the number of its
issue. Human judgment is labelled `judgment step`. Never an ungated rule. A rule whose gate is a
review rule is held only for a breach the reviewer rates above low: a low finding opens no
thread and holds no merge (below), so such a gate is a `judgment step` for the lows.
Gate: review rule "rules for sessions".

### The design record

- **`kurz-design.md` is the one record of the design.** A statement in it is decided, or marked
  *(assumed)* because it was proposed and not objected to, or listed under "Open"; a decision is
  traced to the owner's choice in the pull request's description. Gate: review rule "design
  record". That the owner did choose it, and that a question from the conversation reached "Open"
  in the turn it came up: `judgment step`.
- **A code sample in the record obeys every rule beside it.** Nothing runs a sample; each one is
  read against the rules of its section before it goes in
  ([knowledge/samples-obey-the-rules-beside-them.md](knowledge/samples-obey-the-rules-beside-them.md)).
  HAZARD (#1); the review rule "design record" flags the shapes it can see in one batch.
- **Compiler code is admitted under `compiler/` alone.** The tree gate admits C# sources and
  project files only under `compiler/`, with `.json`, `.md` and
  `.editorconfig` files there, outside `bin/`, `obj/` and dot-directories; compiler code written as an allowed file elsewhere, a `.py` under `tools/`, is left to the
  review rule "tools"; and a pick the record does not
  hold is a question for a design round before it is a line of code (the next rule). Gate: `tree`
  (CI), the pre-push hook and the write-time hook for the paths; a pick made in code is review
  rule "compiler". A write through a shell command, and a hook cut off at its timeout, pass the
  write-time hook: HAZARD (#4).
- **The big design choices are asked before anything is derived from them**: a v0 compiler built
  before they were asked made every pick in it void
  ([knowledge/design-before-build.md](knowledge/design-before-build.md)); the procedure is the
  skill `design-round`. `judgment step`
- **A change to the record names the research finding it meets, or says it meets none.** The research
  entries (`knowledge/what-developers-dislike-in-*.md`, `knowledge/what-goose-does-for-speed.md`) hold
  what developers dislike in C#, Rust, Go and Elixir, and the mechanisms of Goose's speed, each
  finding with its verdict for Kurz and the section of the record that answers it; node B4 of
  [knowledge/diagram-design-change-playbook.md](knowledge/diagram-design-change-playbook.md) reads a
  change against them, so that the record does not take up a mistake those languages made (the owner,
  2026-10-30, "Lint + coverage"). Gate: review rule "design record" for the name in the description;
  `knowledge` for each verdict's citations, a section the record has, and at least one for a finding
  that Kurz repeats or leaves open, or that an answer settled; what the cited section says on the
  finding, and whether a change that says it meets none does meet one, are a `judgment step`.
- **A design round is numbered questions**, each with its options, what every option costs and a
  stated lean; the owner answers by number. A wish that cannot hold is contradicted in the reply,
  not recorded as decided. `judgment step`

### The reference and the corpus

- **The reference adds nothing to the design.** A rule is `decided` or `assumed` only with the
  section of `kurz-design.md` it comes from. What the record does not say is `proposed` when a
  case has to stand on it, and `open` when it is a fork. Neither is a decision; a design round
  asks about them by id. Gate: `reference` for the cited section; that a rule says no more than
  its section is review rule "reference".
- **An answer reaches the record first.** A rule becomes `decided` in the pull request that
  writes the owner's choice into `kurz-design.md`, never before. Gate: `reference` (a decided
  rule cites a section that exists); the order is a `judgment step`.
- **Every Kurz sample in the reference is a corpus case**, shown under a `Case:` line that links
  its file. Gate: `reference`.
- **A clause names another clause by its date and comment, its section or its rule, never by its
  place.** On 2026-11-08 a take of `main` that kept every word of both sides left pull request
  387's "(the assumed clause before this one)", in the record and in T33, naming the clause pull
  request 378 had put between it and the clause it meant
  ([knowledge/a-pointer-by-position-breaks-on-a-merge-that-keeps-every-word.md](knowledge/a-pointer-by-position-breaks-on-a-merge-that-keeps-every-word.md)).
  Gate: `reference` for "the", "a" or "an", then at most "assumed" or "decided", then "clause",
  "reading", "sentence" or "statement", then "before this one" or "after this one", in the record
  and the reference. A pointer by place in other words is a `judgment step`: other words before
  the noun ("the proposed clause", "the owner's sentence"), a plural, and the wider words of place,
  "above" and "below".
- **No case stands on an open rule**: it would bake in a pick nobody made. A rule that can have
  no case says why in a `No case:` line. Gate: `reference`.
- **An error a case expects has an id in the error table** (`reference/12-errors.md`), and the
  table names the rules that raise it. Gate: `reference`.

### The compiler

- **A value the emitter borrows names what keeps its source unchanged while it is used.** A list
  or a string read from a variable, a field or an item takes no count of its own (`compiler/README.md`), so a
  construct that keeps what it read past a call or a statement either takes a count or rests on a
  refusal of the checker; two that did neither reached `main` with pull request 63, a refusal
  whose walk missed an assignment in an arm reached it with pull request 64, and two in an
  interpolation, a string's hole and one hole that was the string itself, with pull request 78, and a
  key of `SortBy` that changed the list it sorted through an instance, which the methods of pull
  request 181 made possible (the line `sortby-change-fenced` holds it), and the place of an `asm`
  output into a path of fields of a block, found where its operand stood and held across the place of
  another output and across a later operand whose call gave the variable another block, with pull
  request 520 (the line `asm-places-fenced` holds it), and a field passed to a `mut` parameter and read
  before a call that assigns it through the instance, a direct call or a call of the chain that a call
  that waits lets in, found on 2026-11-15 (the line `actor-waits-fenced` holds it), and a message whose
  arguments were written into its callee's heap taken before an argument that waits, while the callee
  crashed or ended and its heap was freed or emptied, found on 2026-11-16 in pull request 554 (the lines
  `actor-crash-wait-fenced` and `actor-crash-wait-first-fenced` hold it, and `actor-end-wait-fenced` an end
  that frees the first page too), and a hole whose text a class's `Text()` makes, which assigned the field
  that a `mut` parameter read before it names, in an append in place and in an interpolation that is no
  append, found on 2026-12-13 in the reading of the round of pull request 806 (issue 811; the lines
  `text-hole-append-fenced`, `text-hole-fenced` and `text-hole-kinds-fenced` hold it), and the same hole
  through the second use of a data type with other type arguments and through a weak reference, which
  issue 811's walk did not read, found on 2026-12-14 in the reading of the round of pull request 812 (the
  line `text-hole-kinds-fenced` holds them), and, in the compiler written in Kurz, a string borrowed as a
  member's target, a call's argument or an operand across an assignment in an arm of a postfix `else`
  inside the expression, which the C# checker refuses (M7) and stage 1 built, found on 2026-12-15 in the
  reading of the round of pull request 831 (stage 1's test block of its refusal, `ArmAssigns`, holds it),
  and a list a variable holds, read as an item, a part, `Contains` or a call's argument across a change
  of it by `Add`, `AddRange`, `Insert`, `RemoveAt`, `Clear` or a write of an item in such an arm, found on
  2026-12-15 in the readings of the rounds of pull requests 836 and 839 (the same test block holds it)
  ([knowledge/a-borrow-outlives-its-source.md](knowledge/a-borrow-outlives-its-source.md)). Each
  such construct of the C# compiler has a line in a fenced program of `ListTests`, each of stage 1 that
  takes a count a line in its fenced programs of strings and of lists that `SelfHostTests` runs, and
  each of stage 1 that rests on its refusal a check in its test blocks of the refusal (`ArmAssigns`, `HeldChange`), and
  a refusal counts every form that changes a place. A change of the list or the map outside such an arm stands open
  (issue 844), but for an argument of a member's call that changes the list or the map whose variable
  the call's target names, `xs.Contains(xs.RemoveAt(0))`, found in the reading of the round of pull
  request 861, which stage 1 says `not supported` to (`HeldChange`, whose test block holds it); in
  another position, `Two(xs, xs.RemoveAt(0))` among them, stage 1 builds it. Gate: `compiler-tests`
  (`ListTests.No_block_is_read_or_written_after_it_is_freed`, and `CheckerTests` for the changes
  the walk counts, `SelfHostTests.Stage_1_s_own_tests_pass_under_kurz_test` for stage 1's refusal and
  its fenced programs) for the shapes those tests hold; a borrowing construct no program reaches, and a
  change the walk does not count: review rule "compiler"; the open shape of issue 844: HAZARD (#844).

- **A module global the emitter declares is declared where its existence is decided once.** A
  helper builds the helpers it calls inside its own body (`Helper` in `Emit/Emitter.Data.cs`), so a
  global declared at its first use, on a test of state its builder changes only after that body,
  is declared again by a builder nested in it, and clang refuses the module. The flag of a release
  under way reached `main` so with pull request 181: declared with the first class release while
  the list of released classes was still empty, it was declared twice for every program whose
  first released class held a field of another class
  ([knowledge/a-global-declared-on-first-use-is-declared-twice.md](knowledge/a-global-declared-on-first-use-is-declared-twice.md)).
  Gate: `compiler-tests`
  (`ListTests.The_first_class_a_program_releases_may_hold_a_field_of_another_class`) for that flag;
  another global declared at its first use: review rule "compiler".

- **The case tables are generated, never edited.** `compiler/Kurz.Compiler/Emit/CaseTables.cs` is what
  `tools/unicode_tables.py` writes from the Unicode Character Database of the version Rust's stable
  release pins, each of its fourteen files fetched and checked by its SHA-256 (section 12 of the design
  record: the owner, 2026-10-31, "Rust's pin" and "Generated, as Rust"); a newer version comes in by a
  pull request that runs the tool and lists the mappings it prints, with no question to the owner
  ([knowledge/a-new-unicode-version-is-one-generator-run.md](knowledge/a-new-unicode-version-is-one-generator-run.md)).
  Gate: `unicode-tables`, which ends PARTLY, and so red, where a file cannot be fetched; that the tool's
  version is still the one Rust's stable release pins is read by nobody but a reader: HAZARD (#143).

- **A check that lets a name without a variable pass reads what else the name can be.** Inside a
  method a field of the instance stands by its name alone (K7), and no variable carries it, so a
  check that returns on a name the lookup of variables does not find, because the name's own
  reading reports one that is nothing, lets the field through unchecked; the emitter then finds no
  variable for it. The `mut` argument reached `main` so with pull request 181: a field passed as
  `mut` in its method was neither refused without `mut` nor given the field's place, and the build
  ended in the compiler's own error, "the checker did not read the name"
  ([knowledge/a-name-without-a-variable-may-be-a-field.md](knowledge/a-name-without-a-variable-may-be-a-field.md)).
  Gate: `compiler-tests` (`CheckerTests.A_mut_parameter_takes_a_mut_variable_marked_mut_at_the_call`
  for the refusals, `ListTests.A_mut_field_of_the_instance_passed_as_mut_is_written_in_its_place`
  for the field's place) for the `mut` argument; another check that lets such a name pass: review
  rule "compiler".

- **A walk over the classes of a file reads a class of `std/` that is not in its tables.** A class
  of `std/` that the prelude names (W1) reaches a file as the symbol `std/`'s checker made, so a
  table that holds the file's own classes, filled from `classDeclared`, has no entry for it. The
  cycle rule's walk reached `main` so with pull request 276. It looked up every class a field
  reached, and a class of the program with a field of `HttpHeaders` stopped the checker with
  `KeyNotFoundException`
  ([knowledge/a-class-of-std-is-no-class-of-the-file.md](knowledge/a-class-of-std-is-no-class-of-the-file.md)).
  Gate: `compiler-tests` (`CheckerTests.A_class_of_the_file_may_hold_a_class_of_std_in_its_fields`)
  for the cycle rule; another walk keyed by the file's classes: review rule "compiler".

- **A system call's number and a layout of the kernel's structs stand in each architecture's file.**
  `runtime/linux/linux.kz` is the runtime of every Linux architecture, and the numbers of the system calls
  and the structs the kernel fills differ between them: `futex` is 202 on x86-64 and 98 on AArch64, where
  202 is `accept`, and `st_mode` stands at byte 24 of x86-64's `struct stat` and at byte 16 of AArch64's,
  where 24 is `st_uid`. The lock's wait and wake reached `main` with x86-64's number in that file, which pull
  request 579 moved into each architecture's file, and the read of `st_mode` at x86-64's byte reached it too,
  found on 2026-11-18
  ([knowledge/a-system-calls-number-is-the-architectures.md](knowledge/a-system-calls-number-is-the-architectures.md)).
  Gate: `compiler-tests`
  (`EmitterTests.The_lock_word_s_wait_and_wake_call_futex_by_its_number_on_each_architecture_and_windows_waits_on_the_address`
  for `futex`, its operations and its value,
  `EmitterTests.A_directory_s_creation_reads_st_mode_at_the_byte_of_its_architecture_s_struct_stat` for
  `st_mode`), each reading the IR emitted for each Linux target; another number or layout written in
  `linux.kz`: review rule "compiler".

- **A function the emitter queues carries the line of the statement that queued it.** A lambda, the
  defaults of a class's body and a constructor are emitted after the function that made or first needed
  them, and the code of `std/` they reach carries the line the emitter stands on, which a side of a
  conditional there that a test of a set guards takes as the name and the line of its function in the
  line tables (T40, R18). They took the line of the function
  emitted before them, and on the first head of pull request 579, which queued functions of the runtime at
  line 0, a streamed response's lambda was emitted at line 0 and ten tests of the Windows job ended in the
  compiler's own error (run 44295220997), where a refusal of a build for Windows named that line. A test of a line puts its target on a line nothing else the program emits stands
  on: the mutation that kept the line before the lambda passed twice where that line was the lambda's own
  ([knowledge/a-queued-function-carries-the-line-that-queued-it.md](knowledge/a-queued-function-carries-the-line-that-queued-it.md)).
  Gate: `compiler-tests`
  (`HttpResponseTests.A_guarded_side_in_the_write_a_lambda_reaches_carries_the_line_of_the_statement_that_made_the_lambda`)
  for the three queues; another queue: review rule "compiler"; the line a test's target stands on alone: `judgment step`.
  Gated anew on 2026-12-13 by pull request 801, which builds a program run for Windows and so leaves no
  refusal of a build for Windows: the gate was the refusal of a program run in a write of `std/` at the
  program's line, `HttpResponseTests.A_build_for_windows_says_not_supported_at_the_statement_that_made_a_lambda_whose_write_runs_a_program`.

- **A read of a block an actor's end frees names what keeps it, on one thread too.** The runtime frees the
  heap of an actor that ends, the child of a statement of a `parallel` block after its one message among them,
  at the turn of the scheduler that ends it, and a wait or a call lets such turns run. The top-level code's
  wait (`Answer` in `runtime/common/runtime.kz`) read two words of a statement's message before it waited,
  with nothing that kept the message on one thread: where the first statement's child waited on its own
  `parallel` block, the second statement's child had ended during the wait on the first, and the job
  `compiler-windows`, which ran every actor on the main thread then, ended the case with the exit code 139 under
  the fenced allocator, found on 2026-12-04 (issue 734). On worker threads the thread's epoch, the lock of
  the process or the hold of the actor keeps such a block; on one thread a reply with no answer keeps its
  message, and `Answer` reads the chain only then
  ([knowledge/a-block-another-thread-frees-is-read-under-what-keeps-it.md](knowledge/a-block-another-thread-frees-is-read-under-what-keeps-it.md)).
  The list of the frees a statement's heap defers is such a read: the copy of a crash that an `attempt` in
  the statement takes stood in the heap of the statement's child, its free waited on that list, and the code
  around the block walked the list after the child's end, found on 2026-12-08 (pull request 741); `Fell`
  makes that copy in the heap the code that waits runs in, which the reply with no answer keeps.
  Gate: `compiler-tests` (`RunTests`, which runs `parallel/nested-beside.kz` on one thread under the fenced
  allocator, and `actors/attempt-move-retry-in-statement.kz` on one thread under both) for those reads;
  another read of such a block: review rule "compiler".

- **What a handle of the process keeps stands in a heap that outlives the code that used it first.** A fall frees
  the heaps of the code that fell and closes the handles they list (issue 799), while `Stdin`'s reader serves the
  whole process and a call's descriptor that no `File` holds belongs to the call. `Stdin`'s buffer was made in the
  heap of the code that filled it first, and a crash of that code left the reader a freed buffer (issue 771); the
  descriptor of a `File.ReadAll` or a `File.WriteAll`, and the socket of a `TcpStream.Connect` that waits, stood on
  no list, and an actor that fell while the call waited left it open (issue 808), found on 2026-12-16 in pull request
  860 ([knowledge/a-handle-of-the-process-is-kept-by-no-heap-of-the-code-that-used-it-first.md](knowledge/a-handle-of-the-process-is-kept-by-no-heap-of-the-code-that-used-it-first.md)).
  What serves the process is made in a heap of its own, and what a call opens across a wait stands on the list of
  handles of the calling code's heap for the length of the call. Gate: `compiler-tests`
  (`StdinTests.The_buffer_of_stdin_first_made_in_code_that_crashed_outlives_the_crash` and
  `StdinTests.The_bytes_a_ReadAll_kept_in_code_that_crashed_outlive_the_crash`, and `RunTests` for
  `system/read-all-crash.kz`, `system/write-all-crash.kz` and `system/connect-crash.kz`, on Linux, since no case
  counts the handles of a Windows process, issue 858) for those sites; another handle: review rule "compiler".

- **A function that the compiler written in Kurz recurses through keeps only what every level needs.** A test build's
  frame holds the locals of every branch, so a large function on a recursive path takes all of them at each level. The
  64 uses of keywords that J8 lets stand inside one another took 28 KB a level, and `corpus/keywords/depth-chain.kz`
  overflowed the 1 MiB main stack of Windows with pull request 957, while Linux, with 8 MiB, passed (run 51746056765,
  2026-12-25;
  [knowledge/a-large-function-on-a-recursive-path-costs-its-whole-frame-at-each-level.md](knowledge/a-large-function-on-a-recursive-path-costs-its-whole-frame-at-each-level.md)).
  Gate: `compiler-tests` (`SelfHostTests.Every_case_stage_1_reads_gets_the_verdict_of_this_compiler_and_of_its_header`,
  whose check runs under a stack limit of 1 MiB on x86-64 Linux) for the nesting the corpus holds; deeper nesting:
  HAZARD (#958).

### A public repository

- **Future plans stay out**: what gets built when, steps, milestones, schedules, the order in
  which parts are built, when a part is replaced. Not in a file, a commit message, a branch name, a
  pull request, an issue. That the design holds a thing is not a plan; when it gets built is. The
  plan is kept outside this repository (2026-10-01). HAZARD (#2): no gate before the push; the
  reviewer flags a plan in the files, the title and the description afterwards, and reads no
  commit message and no branch name.
- **Nothing bound to a machine, a person or another workspace**: no absolute path, drive letter,
  profile directory, private address, e-mail address, a person's name where the role would do, or
  another project's internal name. Gate: `tree` and the pre-push hook for the shapes in files and
  commit messages; `pr-title` for the title, the description and the commit messages of the
  branch; review rule "every pull request" for names. The author and committer address of a
  commit is read by no gate: HAZARD (#12).
- **A push cannot be taken back.** A history rewrite leaves the old commits reachable on GitHub
  ([knowledge/a-force-push-does-not-unpublish.md](knowledge/a-force-push-does-not-unpublish.md)).
  Run the gates before the push, not after. Gate: the pre-push hook; HAZARD (#4) where it is off.
- **A false positive of the pre-push hook is fixed in the tree gate's patterns** (`tools/kit.py`,
  `tools/tree_gate.py`) with a case and its red proof, never by `git push --no-verify`.
  HAZARD (#4): nothing stops the flag.

### Git, pull requests & merging

- **Nothing reaches `main` except through a pull request** that is green on its head, reviewed,
  and has every thread resolved. Gate: the ruleset (`tools/ruleset.json`), asserted by
  `merge-checks`. It does not hold while a merge over red has the ruleset switched off: see below.
- **Merge with `py -3 tools/merge_pr.py <pr> <full head sha>`**, never with a button or
  `gh pr merge`. Gate: the ruleset holds every merge to the required checks and the resolved
  threads. What only the tool adds (the exact head, the last scan of the title and the
  description, the read-back of the settings) is not held against a merge by the button:
  HAZARD (#14).
- **A merged branch is deleted with `py -3 tools/merge_pr.py --delete-branch <pr>`**, never with
  `git push origin --delete` or a button. The forge closes every open pull request whose base is a
  branch deleted that way: on 2026-11-01 the deletion of the branch of pull request 188 closed pull
  request 192, which was reopened by hand
  ([knowledge/a-deleted-branch-closes-the-pull-requests-on-it.md](knowledge/a-deleted-branch-closes-the-pull-requests-on-it.md)).
  The command gives every open pull request on the branch the merged pull request's base, reads the
  list again and deletes the branch only when none is left on it. Gate: `self-tests` (the merge
  tool's cases "delete:"); a deletion by hand or by a button skips the command, as a merge by the
  button skips the merge tool: HAZARD (#14).
- **Merging over a red or missing check needs the owner's approval for that one pull request and
  head**, passed as `--over-red`. An approval is never standing, but for two cases. The first: a pull request
  at the review cap (the rule "A pull request gets at most one review round" below) carries the
  owner's approval of 2026-10-21, which holds for the cap of one since 2026-10-22, to merge over red
  at the head its round at the cap reviewed, when that round completed, for the check `review` and for `gates` when its table shows `pr-findings` as its
  one FAIL; a round at the cap that did not complete, any other red check or gate, and a head that took
  `main` after that round need the owner's approval for that head as for any other, but for the second
  case. The second: a head that took `main` after the round at the cap carries the owner's approval of
  2026-11-02 (issue 39, comments 6577407245 and 6577439799), widened on 2026-11-06 (comment
  6680237539, for the floor comment 6680659012, and for an append at one end comment 6694541027) and on
  2026-11-07 (for lines, comment 6710283110, and for the floor's bound comment 6711916489) and on
  2026-11-09 (for the numbers the evidence guide's tool generates, pull request 385, comment
  6735260898) and on 2026-11-11 (for the end mark of a chain, comment 6792362885) and on 2026-12-17
  (for the floor of the cases stage 1 reads, pull request 869, comment 7802936977), to merge over red
  for the check `review` at that head, when all of these hold:
  - its round at the cap completed, as in the first case;
  - the merge of `main` was made with rerere off (comment 6680237539), since a conflict that rerere
    resolves is still a conflict
    ([knowledge/rerere-replays-a-resolution-in-every-worktree.md](knowledge/rerere-replays-a-resolution-in-every-worktree.md)),
    and it had no conflict, or its only conflicts are of these kinds:
    - text in which the two sides changed different words, and the merge keeps every word of both;
    - text in which both sides only appended, at the same end of an id list or of a table row, and
      the merge keeps every word of both; two appends of prose at the end of a line that is neither
      an id list nor a table row are no such append (comments 6694541027 and 6710283110);
    - a block whose sides have different line counts, read line by line (comment 6710283110), in
      which the two sides changed different lines, one side's whole lines standing between lines the
      other side changed, or only added items or table rows, both at the end of one list, in either
      order, and the merge keeps every line of both;
    - a chain of calls or a list whose two sides added or removed different whole lines at its
      end alone, the line that was last or lines next to it, and none elsewhere, and changed no other
      line but by its end mark
      (a closing call such as `.ToDictionary(...)`, or a `;`), taken off the line that was last or put
      on the line that became last, and the merge keeps every line either side added, drops every line
      either side removed, and puts the end mark on the line that ends up last and on no other (comment
      6792362885);
    - the floor of `RunTests` (`RunFloor`), held on each system to a bound: `main`'s floor plus the
      pull request's own change to it, its floor less the merge base's, so that a merge that lost the
      cases either side added is caught. On Linux the floor is the count of cases measured on the
      merged tree in the image the `gates` job runs in (the floor set to 9999 for that one run only,
      so that the test fails and names the count), and a Linux count below its bound needs the
      owner. On Windows, where nothing here measures a count, the floor is its bound, which the
      `compiler-windows` run holds. The bound is this rule's reading of the owner's approval of the
      floor (comment 6680659012), not the owner's own words, and the owner chose it on 2026-11-07
      (comment 6711916489): for a pull request that removes run cases, it lies below `main`'s floor;
    - the floor of the cases stage 1 reads (`SelfHostTests.Floor`), one number for every system, 64-bit Arm's floor three less, counted
      on the merged tree as `RunFloor` is on Linux, in the image the `gates` job runs in with the floor
      set to 9999 for that one run only, and held to the same bound, `main`'s floor plus the pull
      request's own change to it, a count short of it needing the owner (pull request 869, comment
      7802936977; the bound this rule's reading alone, which the owner has not chosen, unlike `RunFloor`'s);
    - the numbers `tools/quality_evidence.py` generates in `guides/quality-bar-evidence.md`, and
      nothing else of that file, resolved by running that tool on the merged tree, with the gate
      `knowledge` green there (pull request 385, comment 6735260898);
  - the pull request's own diff is the one its round read, line for line, but for `main`'s words in
    the lines a conflict block joined, for the end mark the merge of such a chain moved (comment
    6792362885), for the two floors and for the numbers that tool generates (this rule's reading of
    comment 6735260898, which approved a take with the evidence guide generated again, not the
    owner's own words);
  - after a conflict, `tools/gates.py` passed on the merge commit in the image the `gates` job runs in,
    before its push: every word kept does not keep every test
    ([knowledge/a-merge-of-main-with-every-word-kept-can-fail-a-test.md](knowledge/a-merge-of-main-with-every-word-kept-can-fail-a-test.md));
  - `gates` and `compiler-windows` are green on that head, read after the walk at the cap (the rule
    "A pull request gets at most one review round" below), which resolves every thread of the round;
  - every defect its round found is named on issue 39, a high finding that holds among them, whose
    fix goes into the batch of that issue (the owner, 2026-12-11, issue 39, comment 7623366899: "dont
    ask if you should merge then  fix smth, it is the default to keep CI at low cost").

  The round need not have converged (the owner, 2026-11-06, issue 39, comment 6680905808): for a
  round that did not, this case is the owner's choice that the refusal of a branch behind `main` at
  the cap (the rule below) asks for. Any other conflict, any
  other change to its own diff, a round at the cap that did not complete and a red gate need the
  owner's approval for that head; a high finding that holds needs none, and its fix goes into the
  batch of issue 39 (comment 7623366899). Retired on 2026-12-11 by that comment: "a high finding that
  holds" among what needs the owner's approval for that head. Whether the conditions of either case hold
  is read by the caller, a `judgment step`: the merge tool takes `--over-red` as the caller's
  statement (HAZARD #3). Retired on 2026-10-21 by the cap of the first case: "An approval is never
  standing" with no case. Narrowed on 2026-11-06 by pull request 358, which wrote down the owner's
  approval of 2026-11-02 (issue 39, comments 6577407245 and 6577439799) and its widening of
  2026-11-06 to text in which the two sides changed different words (comment 6680237539): "a head
  that took `main` after that round" needs the owner's approval as any other, but for the second
  case. The conflicts the second case names were widened since, each by the owner's answer: on
  2026-11-06 to the floor of `RunTests` (comment 6680659012), by pull request 359, whose measured
  count pull request 362 bounded; and on 2026-11-07 by pull request 377, to the same-end append
  (comment 6694541027, of 2026-11-06) and the line verdicts (comment 6710283110), with the floor's
  bound that the owner chose that day (comment 6711916489); and on 2026-11-09 to the numbers the
  evidence guide's tool generates (pull request 385, comment 6735260898); and on 2026-11-11 to the
  end mark of a chain (issue 39, comment 6792362885, on the take of pull request 460); and on 2026-12-17
  to the floor of the cases stage 1 reads (pull request 869, comment 7802936977, on its take of `main`
  at dbe52bf). The tool switches the whole ruleset off for the one merge and restores it; while it is off
  nothing on the server holds any pull request or any push to `main`, so the tool reads the checks and the threads again once it
  is off and merges nothing when they changed (exit 1, the ruleset restored; the approval is
  given again for the new state, or not at all). What changes between that reading and the
  moment the tool restores the ruleset is caught by nobody, and nothing stops another merge or
  push in that window: HAZARD (#27). Exit 3 means it was not read back as active, so it may still
  be off: say so at once, read it back and restore it as the skill `change-walk` says; `merge-checks` is red on every run until it is back.
  HAZARD (#3): the session holds the owner's token, so the permission classifier and this rule
  are the only guards on the approval.
- **Never push to cancel a running review**: a push to a Ready pull request does cancel it, and a
  run that started is a bill. The first run of a head that ended on `budget` is continued on the same head (the cap
  below): a push before the run after it makes that run review every file the push changed again.
  No fix push follows the round at the cap, the second run of a head that ended on `budget` among
  such rounds: the cap below. `judgment step`
- **A pull request gets at most one review round** (the owner, 2026-10-22;
  [knowledge/rounds-do-not-converge.md](knowledge/rounds-do-not-converge.md)). A round is a
  review run that labelled the pull request: a run with files to review, in CI or off the
  pipeline, puts the label `review-round-<n>` on before its first pass, and it is a round whatever
  follows (a pass, a failure, a limit after a paid pass), but for a run that the usage limit ends
  before any paid pass, no pass done and no call billed (the owner, 2026-11-02, issue 156), and the
  first run of a head on each account that ends on `budget`, out of time, paid passes or not (the owner, 2026-12-15: "a
  run that used up the budget doesnt count"), since the run after it replays what converged and
  continues: such a run takes its own label off again and is no round, and a refused removal ends it
  as `failed`; the second run of that head on the same account that ends on `budget` keeps its label and is the round (the
  owner, 2026-12-16, issue 39, comment 7768164197), since a batch that cannot converge in the job's time
  would otherwise end every run on `budget`, each paid and none a round: the state the reviewer stores
  names the head a run of it ran out of time on, and every run of that head on the same account carries it on, since
  each account reads the state it stored, so that a run off the pipeline and a run in CI do not see each other's mark, the
  account in these clauses being what the reviewer does (HAZARD #41) and not the owner's words, which name none
  ([knowledge/a-limit-before-any-paid-pass-is-no-round.md](knowledge/a-limit-before-any-paid-pass-is-no-round.md));
  a dry run, `--plan` and a run that ends before
  the label (closed, the secret missing, nothing to review, the cap) put none on. The count is the
  highest `n`, the rounds before the cap count, and the rounds a pull request had before the labels
  are counted by one label put on by hand. At one every further run with a file to review ends before its first pass
  as `REVIEW DID NOT COMPLETE (cap)`, in CI with the status `review` at `error`, naming the cap; on
  the head the round at the cap reviewed that error takes the place of the round's status, so at the
  cap no run is started (no Draft and Ready, no dispatch, no push), but for a head the cache answers
  whole (below). What the round at the cap left open
  goes on the collection ticket, the open issue labelled `review-leftovers`: one section per pull
  request, with the head the findings were made on, the links of its threads and the link of its
  lows on the `review-lows` issue; every open thread gets a reply that links the ticket and is
  resolved, and the pull request merges as it is, on the approval the cap gives (above). What the
  ticket collects is fixed together, in one pull request that takes every section posted since the
  last such pull request, and never in a pull request of its own per round; that pull request's own
  round puts its leftovers on the ticket as any other does (the owner, 2026-11-26, "Put a round's
  leftovers on #39 and fix them in one batch, instead of a follow-up PR per round": `judgment step`). The skill
  `change-walk` has the walk (section 3, item 8), and `py -3 tools/pr_gates.py cap --pr N --analysis <file>`
  takes it: the section as a comment on the ticket, the replies and the resolutions
  ([knowledge/the-walk-at-the-cap-is-a-command.md](knowledge/the-walk-at-the-cap-is-a-command.md)).
  One head is no round (the owner, 2026-11-01, "Free replay isn't a round"): a run whose every file
  replays from the cache, each diff block byte-identical to one a converged review stored under the
  same reviewer, rules, title and description, makes no pass, puts no label on and completes, in CI
  with `review` at `success`, so its head merges on its own green checks with no approval over red.
  A push of a merge of `main` at the cap is such a head when the merge changes no file of the pull
  request's diff and none of `tools/review/review.py`, `tools/kit.py` and `.review/review-rules.yaml`,
  the round converged on every file, and the title and the description are as the round read them
  (an edit of either turns the replay off); the walk at the cap is taken first, at the head the
  round reviewed. A run with one file the cache does not answer still ends as `cap` before any pass,
  and its head merges over red where the second case of the over-red rule holds, and otherwise with
  the owner's approval for that head
  ([knowledge/a-review-the-cache-answers-is-no-round.md](knowledge/a-review-the-cache-answers-is-no-round.md)).
  A pull request at its cap whose round did not converge on a file cannot take `main` for free:
  taking `main` moves it outside the cap's approval, since the cache stores no file of a batch that
  did not converge (pull request 181,
  [knowledge/a-round-that-did-not-converge-makes-main-a-round.md](knowledge/a-round-that-did-not-converge-makes-main-a-round.md)).
  The merge tool's refusal of a branch behind `main` at the cap says whether the round converged on
  every file of the head, from the head's `review` status. Where it did not, or where the status does
  not show it, the refusal says that taking `main` makes the review of the new head end as `cap`
  before any pass and that the merge needs the owner's choice. Gate: `self-tests` (the count, the label before
  the first pass, the label taken off again at a limit before any paid pass and at the first run out of time of a head, and kept at the second run out of time of that head, after a paid pass before a limit, after another failure
  and on a cancel, a refused removal, the end at the cap and its status, the run at the cap that only replays; the move to the collection ticket in
  `pr-findings`, in the resolve command, in the cap command and in the merge tool, whose wiring of it is
  `merge_pr.held_by`; a section posted with no reading, which the cap command refuses; the merge tool's refusal of a
  branch behind `main` at the cap, `merge_pr.taking_main`); what the reading says,
  starting no run at the cap and the rest of the check that a head replays (what `main` changed, and whether the title and the description are as the round read them) are a `judgment step`; a
  label taken off or put on by hand, the reviewer's state comment edited or deleted by hand, which
  holds the head a run ran out of time on, the mark of a run out of time that one account stored and a run
  of the other account does not see, a second open issue that carries the label, two runs of one
  pull request that start at the same moment, and a dry run, which puts on no label: HAZARD (#41).
  The gates job lists the ticket with `issues: read`, which `ci-config` pins.
- **A finding above low is a thread, and a thread is answered by an edit.** On the design
  record, the reference, the corpus, the knowledge store and rule files the file must change
  before the thread is resolved; on tool, workflow and hook code a written reply also counts; at
  the review cap (the rule above) a thread on any file is also answered by its move to the
  collection ticket, a reply from someone who may write here that links the open issue labelled
  `review-leftovers`, as `#N` or by its address; below the cap such a reply is a written reply like
  any other, which answers a finding on tool, workflow and hook code and nothing on the other files.
  After a fix push before the round (to the threads of the first run of a head that ended on `budget`),
  `py -3 tools/pr_gates.py resolve --pr N --head <sha> --go`, with the pushed commit,
  resolves the reviewer's threads whose files all changed since the finding's commit and leaves
  the rest open with the reason (a thread in which a person wrote among them); right after the
  push the forge still names the old head for a moment, and the tool refuses until it shows the
  pushed one (run it again,
  [knowledge/the-pull-request-shows-the-old-head-after-a-push.md](knowledge/the-pull-request-shows-the-old-head-after-a-push.md));
  a thread answered by a reply is resolved by hand
  ([knowledge/resolve-what-the-edit-answered.md](knowledge/resolve-what-the-edit-answered.md)),
  and at the cap the same command, with the head the round at the cap reviewed, resolves a thread whose
  replies all move it to the collection ticket. Gate: `pr-findings`.
- **The acceptance judge's table is a comment on the pull request, and the description names no
  verdict.** The review reads a verdict in the description as a claim of approval: on 2026-10-10 one
  head drew eight high findings for its "overall: pass" (the owner's choice of 2026-10-11, against
  changing the review rule). The judge reads the tree that becomes the head, nothing is committed
  after its last reading, and the acceptance text names that commit
  ([knowledge/the-judged-tree-is-the-committed-tree.md](knowledge/the-judged-tree-is-the-committed-tree.md)).
  Gate: review rule "every pull request" for the verdict; the order of judging and committing is a
  `judgment step`.
- **Low findings open no thread and hold no merge** (the owner's decision, 2026-10-02). The
  reviewer collects them on the open issue labelled `review-lows`, where they are fixed together.
  A push that is needed anyway fixes the lows of its pull request too. A round that reports
  nothing above low is the one round all the same: a head that then takes `main` is a new head
  without a `review` status, which merges as the rule "A pull request gets at most one review
  round" says of a head that took `main` at the cap. Gate: `self-tests` for where the reviewer posts them; that they get fixed is a
  `judgment step`.
- **No workflow-skip literal** in a title, a description or a commit message. Gate: `pr-title`,
  and the pre-push hook for commit messages. `pr-title` cannot report a literal in the head
  commit of a pull request: that head gets no `gates` run at all.
- **A change to the quality tools, or one over 15 files, says what it can break** in a "Blast
  radius" section. Gate: `pr-breadth`; the reviewer audits the section against the list of
  changed files.
- **A change to a gate, tool, hook, workflow or review rule updates
  `knowledge/diagram-gate-map.md` or `guides/quality-bar.md`** in the same pull request,
  whichever describes what changed, or says in the description why neither applies.
  Gate: review rule "every pull request".
- **A title or description edited after the review is text the review never read.** Dispatch the
  review again before the merge. HAZARD (#13).

### Knowledge

- **Facts are routed by kind.** A rule with its gate: this file. A durable lesson, trap or short
  recipe: one file in `knowledge/` plus its `INDEX.md` line, in the same pull request; a procedure
  longer than about fifteen lines: a skill in `.claude/skills/`. In-flight state:
  issues. A fact bound to one machine or one person: private agent memory, never here.
  Gate: `knowledge` for the store's shape; routing itself is a `judgment step`.
- **A postmortem lands as a rule here with its gate, a knowledge entry and its `INDEX.md` line**,
  in one pull request, never as a private note. Gate: review rule "every pull request" for a
  lesson the description names and no changed file can record; that the rule, the entry and the
  index line all three landed is a `judgment step`.
- **Wrap-up:** before a task's final message, promote every lesson that lives only in private
  memory into `knowledge/` and delete the private copy; a fact bound to one machine or one person
  is not a lesson and stays private, as the routing above says. HAZARD (#6).
- **The third time you hand-write the same check, it becomes a tool** with a self-test and a
  knowledge entry, in the same session. `judgment step`

## Retired rules

None of these holds; the rule that replaced each stands above. They are kept here so that a
retired rule says that it is retired and why (review rule "rules for sessions"); none is in
force, so none names a gate.

- "Design phase means brainstorming, not building", held from 2026-10-01, when a v0 compiler was
  built after asking only for a name and a toolchain and every pick in it was void: retired by pull
  request 29, after the owner said build on 2026-10-09, after design round 13. Its gate stays, with
  the allowlist widened by `compiler/` (the rule "Compiler code is admitted under `compiler/` alone").
- "After every design round, commit the record and push it to `main`": retired on 2026-10-01, since
  nothing is pushed to `main` any more; a round's record takes the walk of every change.
- The cap of three review rounds the owner set on 2026-10-21, after pull request 33 took thirteen
  rounds without converging: retired by the cap of one (the owner, 2026-10-22).
- "A limit" among what keeps a review run a round, for a limit before any paid pass: retired by the
  owner on 2026-11-02 (issue 156), after five runs stopped at their first call with no pass paid and
  each took its pull request's one round unreviewed.
- "The file must change", with no case, on the design record, the reference, the corpus, the
  knowledge store and rule files: retired on 2026-10-21 by the review cap, at which a move to the
  collection ticket answers a thread too.
- "One push per review round": read every thread, fix everything, mark the pull request Draft, push
  once, resolve, mark it Ready. Retired on 2026-12-15 by the owner's answer to an audit of these
  rules: at the cap of one no round follows a round, so the walk had no round to push for.
- `budget` and "a cut-off" among the ends after which a review run is a round: retired by the owner
  on 2026-12-15 ("a run that used up the budget doesnt count"), and narrowed on 2026-12-16 to the
  first run of a head that ends on `budget` (issue 39, comment 7768164197): the second is the round.

## Reference Docs

- [guides/quality-bar.md](guides/quality-bar.md): how each part of the quality bar is implemented
  here, and what is not. [guides/quality-bar-evidence.md](guides/quality-bar-evidence.md): its numbers.
- Never in repository markdown: task lists, handoff notes, backlogs, status, plans.
  Gate: review rule "rules for sessions" for operational state; plans: HAZARD (#2).

## What is enforced here

| Enforced by a mechanism | Only by instruction (HAZARD) |
|---|---|
| what may exist in the tree, and no credential or machine-bound string in files and commit messages (`tree`, the pre-push hook) | future plans stay out (#2) |
| merge checks on `main` (ruleset; `merge-checks` asserts it on every run and is red while it is off) | per-item approval for a merge over red (#3), and the window in which the ruleset is off (#27) |
| every recorded tool decision still turns red (`self-tests`) | the local hooks being switched on, a write through a shell command, a hook cut off at its timeout, a push with `--no-verify` (#4) |
| workflow facts, the image the `gates` job runs in, named by its digest, with the facts of its Dockerfile, and the LLVM major of that image and of the Windows job's install, held to the compiler's (`ci-config`) | wrap-up (#6) |
| store shape, expiring numbers, generated numbers that match their digest, and the sections of the design record the research findings cite (`knowledge`) | the bypass list and the auto-merge switch, in CI (#7) |
| the compiler builds and its unit tests pass, with the SDK `compiler/global.json` pins and a restore inside the lock files, every corpus case the compiler emits builds and runs as its header says, and `kurz --version` names the clang of the pinned LLVM major it found, printed by the gate (`compiler-tests`, in `gates`; on Windows in `compiler-windows`) | the Windows and Arm jobs are not required checks (#30) |
| the case tables of X3 are what the pinned version of the Unicode Character Database gives (`unicode-tables`) | that the pinned version is still the one Rust's stable release pins (#143) |
| the reference and the corpus agree in shape, and no clause of the record or the reference names another as "the clause before this one" or "the reading after this one" does, with at most "assumed" or "decided" before the noun (`reference`) | a reference rule saying no more than the record section it cites (review rule "reference": `judgment step`); a pointer by place in other words, "above" and "below" among them (`judgment step`) |
| title, description and commit messages of a pull request; breadth; answered findings (`pr-*`) | record samples, and the expectations of the corpus cases the compiler does not emit, being right: nothing runs them (#1) |
| the reviewer's pinned model, the environment of its call, what a failed run keeps, and the merge tool's read of a status from the endpoint that names its creator (`self-tests`) | that the `review` status came from a completed review (#11), and that the ruleset still accepts the status: seen once on 2026-10-07, re-checked by nothing, failing closed (#24) |
| low findings collected on one issue instead of threads (`self-tests`) | that GitHub starts the review workflow: the event policy for `pull_request_target` (#10) |
| at most one review round per pull request, and at the cap a finding moved to the collection ticket (`self-tests`) | the round labels, which anyone who may triage can change, the reviewer's state comment, which holds the head a run ran out of time on, the mark of a run out of time one account stored, which a run of the other account does not see, a second issue with the collection label, two runs that start at the same moment, and a dry run, which no label counts (#41) |
| | the author and committer address a push publishes (#12) |
| | a title or description edited after the review (#13) |
| | a merge by the button, which skips what only the merge tool does (#14) |
| | the hosted images' python3, node, gh and git, the Windows image's zstd and tar, the Arm image's curl, zstd, tar and sudo, the Windows and Arm jobs' .NET runtime, and the gates image's python3, git and LLVM point release, pinned to no version (#15) |
| | the gates job judging a pull request with the pull request's own gates (#16) |
| | a review that stopped at the pass cap posting `success` (#17) |
| | the evidence digest, which a recomputed hash passes (#18) |
| | GitHub push protection staying on (#25) |
| | a push the pull request did not take up, whose pull request shows the old head's checks (#432) |
