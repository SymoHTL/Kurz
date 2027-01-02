---
name: quality-bar
description: How the quality bar for agent-driven work is implemented in this repository - each law and each part of the method mapped to the file, job or setting that implements it on GitHub, what GitHub does differently from GitLab, and every part that is not implemented with the reason
metadata:
  type: reference
---

# The quality bar in this repository

This repository is written mostly by AI agent sessions. The quality bar is what keeps that safe:
rules that ship with their gates, a knowledge store, an automated reviewer that has to complete
before a merge, and server-side merge checks. The method comes from a tutorial on quality bars
for agent-driven development that is not published and not part of this repository (the copy
used was read on 2026-10-01, its version of 2026-10-07 on that day). It is written for GitLab; this guide states its laws and says how
each part looks here, on GitHub.

The numbers that show the bar working are in [quality-bar-evidence.md](quality-bar-evidence.md).

## The laws, and what implements each

| Law | Here |
|---|---|
| 1. A rule ships with its gate | Every rule in `CLAUDE.md` ends in `Gate:`, `HAZARD` with the number of its issue, or `judgment step`. The review rule "rules for sessions" flags one that does not. |
| 2. A postmortem ships as rule, gate and knowledge entry | `knowledge/design-before-build.md` is the pattern: the story is the entry; its gate, the tree gate's path allowlist, stays; the lesson is carried since by the rule "The big design choices are asked before anything is derived from them", a judgment step, with the review rule "compiler" for a pick made in code. |
| 3. Detection is built while building | Each decision tool carries its cases, and `self-tests` replays every recorded mutation; a case without one is not replayed. What that catches: a recorded case that no longer goes red, a tool without a self-test or without any recorded proof. A decision that was added with no case at all is invisible to it; the review rule "tools" names that shape, which holds a breach above low and makes a low breach a judgment step. |
| 4. One definition per concept | One gate runner (`tools/gates.py`) for CI and local runs; one tree gate for CI, the write-time hook and the pre-push hook; one ruleset file for the server setting, its assertion and the merge tool; one pattern list (`tools/kit.py`). |
| 5. Facts are routed by kind | The "Knowledge" rules in `CLAUDE.md`; `knowledge/diagram-knowledge-routing.md`. |
| 6. Unchecked must never look clean | Floors in every scan; `BROKEN` for a gate that could not start, `NOT RUN` for a pull-request gate without its pull request, `PARTLY` for a gate that could read only part of what it checks; a batch that failed or ran out of time is not reviewed; a failed command is a refusal (`kit.Refused`). |
| 7. Every decision tool proves itself | `tools/red_proof.py` runs every self-test and replays every recorded mutation from `tools/red_proofs.json` on each run. |

## Section by section

| Part of the method | Implemented here as |
|---|---|
| `CLAUDE.md`: rules with gates | [CLAUDE.md](../CLAUDE.md). |
| Knowledge store, index, lint with floor and self-test | `knowledge/`, `INDEX.md`, `tools/lint_knowledge.py` (gate `knowledge`). The same lint reads the findings of the research entries (`knowledge/what-developers-dislike-in-*.md` and `knowledge/what-goose-does-for-speed.md`) and fails on what the docstring of `tools/lint_knowledge.py` lists for them, among them a section of `kurz-design.md` that a verdict cites and the record does not have, and a finding that Kurz repeats or leaves open, or that an answer settled, which cites no section. It sees the citation, not what the section says; that a change to the record names the finding it meets is the review rule "design record" (node B4 of `knowledge/diagram-design-change-playbook.md`). |
| Routing and the memory audit | Rules in `CLAUDE.md`. No audit tool is part of this repository, and nothing here forces the wrap-up (HAZARD #6). |
| Zero findings on the store | Zero findings above low: `tools/pr_gates.py findings` (gate `pr-findings`) reads the review threads, and a thread on anything but tool, workflow and hook code is answered only by changing the file. A low finding opens no thread and holds no merge (below), so a low on a knowledge entry or a guide can reach `main` and is fixed later. After a fix push before the round (to the threads of the first run of a head that ended on `budget`; none follows the round), `tools/pr_gates.py resolve --head <the pushed commit>` lists the reviewer's threads whose files all changed since the finding's commit and the rest with the reason, and `--go` resolves the former (`knowledge/resolve-what-the-edit-answered.md`); `--head` refuses the run while the forge still shows the old head (`knowledge/the-pull-request-shows-the-old-head-after-a-push.md`). |
| Skills | `.claude/skills/change-walk` and `.claude/skills/design-round`. |
| Hooks for shapes that already cost | One: writing to a path the tree does not hold, set up after code was written in the design phase on 2026-10-01 (pull request K29 admitted `compiler/`; the hook still judges every path, under `compiler/` by the extension list and the `bin/`, `obj/` and dot-directory exclusion, and the shape that cost, a pick made in code before the design choice was asked, is held by the review rule "compiler" since that change). `.claude/settings.json` calls `tools/tree_gate.py --hook` for the Write and Edit tools of a session. It does not hold a write made through a shell command, or a hook the harness cut off at its timeout (HAZARD #4). The pre-push hook is the same gate before a push, in a clone that switched it on (HAZARD #4 where it is off). The CI gate `tree` runs on each `pull_request` type that `gates.yml` lists (opened, synchronize, reopened, ready_for_review, edited) and on every push to `main`, after the push has published; a branch without a pull request, a head commit with a skip literal, and a push the pull request did not take up (`knowledge/the-pull-request-shows-the-old-head-after-a-push.md`, HAZARD #9), get no run. |
| The tools law | `tools/red_proof.py` and `tools/red_proofs.json` (gate `self-tests`). |
| Pipeline jobs | Six workflows: `gates.yml` with the jobs `self-tests`, which replays the red proofs, `suite`, which runs the compiler's suite in parts beside one another, `speed`, which holds the compiler written in Kurz against `main`'s by the time each takes to check one source, and `gates`, the required check, which runs `tools/gates.py` once the three ended and reads their results, each in the image `ci/Dockerfile` defines; `review.yml` with the job `review-run`, which runs the reviewer; `compiler-windows.yml` with the job `windows`, which installs a release of the LLVM major the compiler pins and runs the gate `compiler-tests` on Windows in the same parts, and the job `compiler-windows`, which is their verdict and is not a required check (HAZARD #30); `compiler-arm.yml` with the job `compiler-arm`, which installs the same release on the hosted Arm runner and runs the compiler gate's Arm call there, the tests of the actors' stacks, the runtime's check for every target and architecture, the `naked` function and the switch of every pair, and the actors' corpus cases, held to their own floor, beside `SelfHostTests`, the gate of the compiler written in Kurz, with its one floor, on Arm less the three cases of intrinsics no compiler builds there, and is not a required check either (HAZARD #30); `image.yml` with the job `image`, which builds and publishes that image; and `release.yml`, started by hand on `main`, and by a pull request that changes the workflow, its tool, `compiler/kz/project.kz` or the licence, with the job `ready`, which refuses a release that may not go out, a job for each system, which builds `kurz`, tries it as a person unpacks it and packs it, and `publish`, which alone holds a token that writes and runs on a start by hand alone, all three through `tools/release.py`. See "Gates" below for which of the method's jobs exist. |
| CI configuration is code | `tools/lint_ci.py` (gate `ci-config`): each fact is broken in the real workflow file by its self-test. |
| Test-quality clauses | The "Tests" section of `CLAUDE.md`, cut down to what a tree of tools can break; see "Not implemented". |
| Automated reviewer | `tools/review/review.py`, `.review/review-rules.yaml`, `.github/workflows/review.yml`. |
| Server-side merge checks | A repository ruleset, defined in `tools/ruleset.json`, asserted on every gates run (gate `merge-checks`). A change to that file is red in `merge-checks` until it is applied to the live ruleset (`merge_pr.py --apply-settings`); from then on every other open pull request is red until it takes the change from `main`. |
| Reading the review before merging, threads, no push that cancels a running review | `tools/merge_pr.py` checks them at the moment of the merge; the round discipline is a rule in `CLAUDE.md`. The cap of one review round per pull request is the reviewer's: it labels each round before its first pass, takes the label off again where the usage limit ends a run before any paid pass and where the first run of a head ends on `budget`, out of time, paid passes or not, keeps it on the second such run of that head on the same account, which is the round, and ends a run at the cap that has a file to review before any pass, while a run there that the replay cache answers whole completes and is no round; at the cap `tools/merge_pr.py` and the gate `pr-findings` accept a finding moved to the collection ticket (the gates job reads the ticket with `issues: read`), and the labels a person can change, the reviewer's state comment edited or deleted by hand, the mark of a run out of time one account stored, which a run of the other account does not see, and a second issue with the collection label are HAZARD #41. |
| Gate-flip | `tools/merge_pr.py --over-red`. The owner's approval is per pull request and head, with two standing cases: at the review cap, for the head the round at the cap reviewed when that round completed, it covers `review`, and `gates` when `pr-findings` is its one FAIL; and for a head that took `main` after that round, under the conditions the second case names, it covers `review` (`CLAUDE.md`, the over-red rule). |
| CI triage | The "CI" section of `CLAUDE.md`. |
| Agent operations (isolation, notes file, owner queue, worktrees) | Outside this repository. Nothing here depends on it. |
| Living diagrams | Four entries tagged LIVING in `INDEX.md`; the lint requires each to have a diagram and its update triggers, and at least four of them to exist. |
| Living guides | This guide and the evidence guide. The tree gate keeps both portable. The evidence guide's numbers are generated, carry a digest that a hand edit breaks, and expire: when the TTL runs out, `knowledge` is red on every pull request and on `main`, whatever the change touches, until a pull request regenerates the page with `tools/quality_evidence.py`. That tool refuses while a self-test or the reference lint is red and needs a login that can read the forge; so once the TTL has run out, a red reference blocks the only way back to green until it is fixed. |
| Not in the method: the product is a language definition | `reference/` (rules with an id and a status), `corpus/` (one case per file) and `tools/lint_reference.py` (gate `reference`), which keeps the two consistent in shape and refuses a clause of the record or the reference that names another as "the clause before this one" or "the reading after this one" does, with at most "assumed" or "decided" before the noun; a pointer by place in other words is read by hand. Nothing runs a case (HAZARD #1); the compiler's test suite reads every case through its front end and checks the reported errors against the header, which proves the front end and the header's shape, not the expectation. |
| Product rules: the decisions a diff must respect (section 7.5 of the guide's 2026-10-07 version) | The design record `kurz-design.md` and `reference/`: one statement per decision, with its reason and the options it stands against, *(assumed)* and *(proposed)* for what is not decided, and `open` rules for the forks. The reviewer carries the rule "design record", which flags a decision without its reason and one the description does not name, as the guide's reviewer carries the product rules. The corpus holds the cases; the gate `reference` checks their shape and that every sample is a case, and nothing runs one (HAZARD #1): whether a rule gets a case, and whether its expectation is right, are judgment steps. The product pass and the knowledge-scout hook are not here, and the product acceptance is not a mechanism of this repository: the pull request's author runs the acceptance judge, an agent, before the pull request leaves Draft, and its table is a comment on the pull request (`CLAUDE.md`, "Git, pull requests & merging"); see "Not implemented". |

## Gates

The list of gates has one definition, `GATES` in `tools/gates.py`, and so have the verdicts: the
docstring of that file. The run is red when a gate ends FAIL (it found what it exists to find),
BROKEN (it could not start), NOT RUN in CI (a pull-request gate without its pull request), or
PARTLY (it named something it could not read) unless that gate is listed in `PARTLY_OK` with the
issue that records the unread part. One gate is listed: `merge-checks` ends PARTLY on every CI
run, because the job's token cannot read the bypass list and the auto-merge setting (HAZARD #7).
For that one gate the required check `gates` is green although a part was not read; the table at
the end of the log shows PARTLY, never PASS. A run in which no gate ran is red.

The gates, with what turns each one red, are printed in the evidence guide's generated block;
the picture is `knowledge/diagram-gate-map.md`. Of the jobs the method lists:

- **Exist here:** the knowledge lint, the secret scan (part of the tree gate), title hygiene, the breadth gate, the
  review, the reviewer's own unit suite (run with every other self-test), the compiler's build and
  unit suite (gate `compiler-tests`: in `gates` on Linux, in `compiler-windows` on Windows), and the
  verdict idea, which here is the runner itself.
- **Have nothing to check:** UI quality, migration drift, the secrets gate for deploy directories,
  the deploy lane: there is no user interface, no database and no deployment.
- **Not measured:** coverage, end-to-end and the complexity ratchet. The compiler is a library with
  a unit suite, and no coverage collector runs; the corpus's output cases are the end-to-end
  expectations of a compiler, and nothing runs a case (HAZARD #1); the compiler is code a
  complexity ratchet would measure, and no measure of it runs. No decision records any of the
  three, so each is the state of the tools and not a choice.

GitHub's own secret scanning and push protection are enabled for this repository
(`security_and_analysis` in the answer of `gh api repos/<owner>/<name>`, read 2026-10-02). They
are a setting of the forge, not a gate of this repository: nothing here asserts that they stay
on, and the tree gate does not rely on them.

## What is different on GitHub

| GitLab, in the method | GitHub, here |
|---|---|
| "All threads must be resolved" | Ruleset rule `pull_request` with `required_review_thread_resolution`. |
| "Pipelines must succeed" | Ruleset rule `required_status_checks`, each check pinned to the GitHub Actions app. The pin keeps out other apps and users. It does not tell one workflow run of this repository from another: a workflow that a branch adds can report a check or post a status of the same name (HAZARD #11). What stands against that is the review of every change to a workflow, and that only people who may write here can push a branch. |
| "Skipped pipelines count as successful: off" | No such switch. A job skipped by `if:` reports success, and a job is skipped too where one it needs ended red, so the `gates` job has the `if:` `always()` and reads what the jobs before it ended with, no other job of its workflow has one, and the review's required check is not a job but the commit status `review`, which the reviewer posts when a review completed (`knowledge/a-skipped-job-reports-success.md`). That status satisfied the pinned check on 2026-10-07: pull request K22 was mergeable on it alone and merged with no waiver through the fixed copy of the merge tool on the branch that carried the fix (issue #K5 closed); the acceptance was seen once, is re-checked by nothing (HAZARD #24) and fails closed, since a status the ruleset stopped accepting leaves the merge pending. The tool reads the status from the list of statuses, an endpoint that names the creator, which the combined status does not (`knowledge/the-combined-status-drops-the-creator.md`). |
| Draft lane as a blocking manual job | A Draft cannot be merged. Marking it Ready starts the review where the forge starts the workflow, which depends on the event policy two rows down, except the Ready event of a head labelled `reviewed-<its sha>`, which a completed off-pipeline review of that head adds (the job's `if`, pinned by `ci-config`; an unlabelled head current at Ready is reviewed by the Ready's run and a head pushed after Ready by its push's run, while an earlier Draft head had no run; the skipped job reports a check named `review-run`, never the required status `review`); a run that started is a bill, cancelled or not (`knowledge/a-cancel-does-not-beat-the-runner.md`). A Draft, and a pull request from outside, is reviewed on demand: `gh workflow run review.yml -f pr=N`, started on the default branch. |
| Rules fetched from the target branch | `pull_request_target`: workflow, reviewer and rules all come from the default branch (`knowledge/the-review-runs-the-default-branch.md`). A pull request into another branch is not reviewed in CI. |
| A merge-request pipeline needs no permission to start | GitHub's default policy blocks `pull_request_target` in a public repository unless an Actions event policy allows it. The policy here, read through the policies endpoint on 2026-10-09, is active (its `enforcement` field; created on 2026-10-03) and allows `pull_request_target` and `workflow_dispatch` for the review workflow (`knowledge/pull-request-target-is-blocked-by-default.md`). Nothing asserts the policy (HAZARD #10). Without it the review is dispatched by hand for each head. |
| Unanchored thread for the lows | Lows are not threads here. The reviewer posts them in parts: each part first as a note on the pull request that lists them, so that a later run does not report them again, then as a comment on the one open issue labelled `review-lows`; a comment that fails for any reason (refused, timed out, connection lost, unreadable answer) withdraws the note, so the part comes again, unless the issue, read back, shows that the comment landed. They hold no merge; they are fixed together, or with a push that is needed anyway. |
| The size of a thread | A thread carries at most twenty findings, each with its title cut at 200 and its text at 2,000 characters, and further findings go into further threads. The forge's limit for one comment is taken as 65,536 characters. Rendering widens a text (a marker opened in a body is escaped, a quote or a character outside ASCII in a title is escaped in the marker's JSON), so a thread, a comment on the lows issue and a note of lows are each measured as rendered, and split until every part fits; self-test cases render findings made of such characters and check every part. The number itself is not in the forge's REST reference (looked for on 2026-10-02) and was not provoked here. |
| No per-request override of the pipeline check | GitHub has one: an actor on a ruleset's bypass list, set to "For pull requests only", can merge a pull request over unmet rules while the ruleset stays on for everything else (GitHub docs, "Creating rulesets for a repository", read 2026-10-02). It is not used here. A bypass is a standing permission of a role, which every session holding the owner's token would have for every pull request; the forge records each bypass in the repository's rule insights (GitHub docs, "Managing rulesets for a repository", read 2026-10-03), but as an act of that role, tied to no approval of one pull request and head, which is the rule here. So the bypass list is kept empty. Only a local `merge-checks` run with the owner's login asserts that: the job token in CI cannot read the list, prints NOT CHECKED and ends PARTLY (HAZARD #7), so an actor added to the list turns no CI run red. The gate-flip instead switches the ruleset's enforcement off for one merge, restores it and reads it back. Its price: while it is off nothing on the server holds any pull request or a push to `main`. |
| Pipeline-control literals in the title | The workflow-skip literals. The merge tool writes the title and the description into the squash commit; a squash by the button takes the commit's title (one commit) or the pull request's (several) and the commit messages, which is what this repository's settings say (`squash_merge_commit_title` COMMIT_OR_PR_TITLE and `squash_merge_commit_message` COMMIT_MESSAGES, read 2026-10-09 with `gh api repos/OWNER/REPO`; the options are in the GitHub docs, "Configuring commit squashing for pull requests", read 2026-10-09), and whatever is typed into its dialog. `pr-title` refuses a literal in the title, the description and the commit messages. The forge lists 250 commits of a pull request at most, so the messages of a longer branch are read from the comparison of its base branch and its head (pull request K1141, K292 commits, seen 2026-12-29). The dialog's text is read by no gate (HAZARD #14). The author and the committer of each commit of the branch are read there too, and by the pre-push hook: another address than a no-reply one of GitHub's (`PUBLIC_ADDRESS` of `tools/kit.py`) is refused, and the error names the commit and the role, never the address. |
| Editing title or description starts no pipeline | The gates do run on `edited`. The jobs `compiler-windows` and `compiler-arm` do not: they read neither text, and `ci-config` holds them to the four other types (issue K787). The review does not either: the description is part of its cache key, and every edit would cost a full review. So after an edit the `review` status still stands, on text the review never read. Dispatching the review again after an edit that changes what the text says is an instruction, not a gate (HAZARD #13). |
| Trigger jobs must never be waived | There are none: `tools/lint_ci.py` refuses a job that calls another workflow. |
| Diff versions to tell whether a file changed since a finding | The blob id of the file at the finding's commit against the blob id at the head. |
| A merge only through the tool | The ruleset holds a merge by the button to the required checks and resolved threads. What only `tools/merge_pr.py` adds (the exact head, the last scan of title and description, the read-back of the settings) a button merge skips (HAZARD #14). |

## The reviewer

One job, one rules file, every pull request into the default branch, no path allowlist. It
follows the method's design: a read-only model call with no tools and an empty working
directory; the pull request as data in tags with a random suffix; batches of about thirty
thousand characters; each batch reviewed again until a pass adds nothing above low (at least two
passes, at most five); a time budget counted from the job's start; a replay cache of per-file
diff hashes whose key covers the script, the rules, the model, the title and the description;
notes that are never silent and never repeated.

What is specific to this repository:

- **The model is pinned by exact id** in `review.py`, and an answer from any other model is
  refused. **The effort is pinned next to it**: it is asked for through the call's environment,
  and the answer has no field that would confirm it (no field names the effort in the answers of
  CLI 2.1.356 captured on 2026-12-22, `tools/review/fixtures/cli-*.json`). The model call gets an environment built
  from an allow-list: what a process needs to start and to find its login, and nothing else. No
  forge token, no variable of a Claude session that happens to run the script
  (`knowledge/a-headless-call-inherits-its-session.md`).
- **A run that fails or runs out of time keeps what it has.** It prints every finding, posts
  what the finished passes found, stores the files whose batches converged and whose findings
  the forge took, and then ends red. The next run replays those files and reviews the rest. A
  batch that had not converged starts again at its first pass: what it found is posted, its
  passes are paid again. The first version here, until 2026-10-02, posted nothing unless every
  batch had run, and
  let a batch that ran out of time after one pass stand as reviewed.
- **A batch at the pass cap counts as reviewed, and the review says so.** After five passes that
  still found something above low, the review completes: the status reads "NOT converged on N
  files" and a note names them. Their files are not stored, so the next run reads them again.
- **A long line is sent in parts** (#K128). A line over `LONG_LINE` (4000) characters is sent as
  its first 500 characters and about 1500 on each side of each sentence in which it differs from
  its pair, the removed line of its run that shares the most text with it, sentence by sentence,
  and at least half of the shorter line; a context line as its first and its last 500. A run of
  at least 500 characters left out is a marker that names its length, and the prompt says what a
  marker is. Only text that is equal in a line and its pair is left out, so a pair that is wrong
  sends more and hides no change, and an added line with no pair is sent whole. The log line of a
  run and of `--plan`, the state comment and the audit note say how many characters of how many
  lines were left out, and they count for nothing where a diff is held to the limit of
  `MAX_DIFF_CHARS`. The cost: a finding that needs a far part of a long line
  is not made.
- **The programs both compilers are held to are named and not read** (issue 31). `compiler/programs/NN.txt`, as `compiler/runs/NN.txt` and `compiler/sessions/NN.txt` beside it, is left out whole, and holds programs of
  the C# tests with what each compiler says to them, megabytes of text of which the compiler's suites hold every line: `ProgramTests`
  what `kurz` says, the `test` blocks of `tests-programs.kz` what the compiler written in Kurz says. A block of
  the diff whose path, before the change and after it, is of that shape (`kit.DATA`, the shape the tree gate admits there) counts
  for no limit and stands in no batch; the log line of a run and of `--plan`, the state comment, the audit note and each prompt
  name the files. What the reviewer cannot say, then: that a changed line of one of them follows from the change of a compiler.
  `compiler/runs/NN.txt` is of that shape too: programs that the C# tests build and run, and in `06.txt` and `07.txt` those that only the
  compiler written in Kurz runs (issue K1448), each with what it prints, which the test
  `Stage_1_runs_the_programs_this_suite_runs` holds the compiler written in Kurz to. So is `compiler/sessions/NN.txt` (issue K1436): starts of
  the command `kurz` that the C# tests make, each with what it says and leaves, or where the two commands differ on purpose what the one
  written in Kurz does (`compiler/README.md` names these sessions), to which
  `The_command_written_in_Kurz_answers_the_sessions` holds the command written in Kurz.
- **Passes run in rounds.** Every batch is read once before any is read twice. The first version,
  until 2026-10-02, gave each batch all its passes in turn, which on a large diff spends the budget on the first
  batches and never reads the last ones (`knowledge/what-a-review-pass-costs.md`).
- **A finding is in the log before it is posted, and posts are paced.** Every finding is printed
  in full, with what the passes cost, before the first post; the log takes every character
  (UTF-8, whatever the console's code page), and what is printed is already the withheld text of
  the next bullet, so the public Actions log shows no more than a post would; posts go out a
  second apart and wait on the forge's rate-limit refusal, and once the waits are spent the
  posting stops (`knowledge/a-paid-result-is-printed-before-it-is-posted.md`).
- **The log is written line by line**, one line per pass with its duration. A pass takes minutes,
  and a log that fills only at the end hides a run that will not finish.
- **A pull request from outside is not reviewed automatically.** The repository is public and a
  review costs money, so the job runs for the owner, members and collaborators.
  For anyone else the workflow is dispatched by hand.
- **A run outside CI is an audit, not a pass.** `review.py --pr N --local` posts findings and an
  audit note with the git blob ids of the script and the rules, the model and whether it
  converged. It posts no `review` status, so a merge after it needs the owner's approval for
  that item. Such a run can be limited by its caller: `--passes N` gives a batch at most N
  passes, and with `--passes 1` every batch is read once. A batch whose last allowed pass still
  found something above low is at its cap: the note says "converged: no" and names the limit.
  A run that posts the status does not take the option, so no caller can make the required
  check cheaper than two passes.
- **The bill is counted before it is named.** `review.py --pr N --plan` prints the batches a run
  would read and the passes that is, calls no model and posts nothing. A run off the pipeline is
  held to that count, and its approval is for a bill named from it; a run in CI starts
  without a question, and the report names the run's own count and cost (`CLAUDE.md`, "Tests",
  rule 6).
- **Text is checked when it is read, before it is printed or posted.** A finding's title and
  body are withheld where they hold a credential shape, a machine-bound string or a text that tells who decided (`TOLD` of `tools/kit.py`) as the model's
  answer is parsed (`public` in `review.py`), a title after its cut, so the log and the posts show
  the same text; a failure message is withheld the same way; a post that still holds one is
  refused by the tool itself. A thread, a comment of lows and the note of a run that did not
  complete are made public once more as one text, after they are joined, with the marker's line
  left out; the marker's JSON writes a colon that stands before one of its escapes, and an `@`
  right after one, as escapes too. On 2026-12-12 a run's note of lows was refused after a paid
  round, since `json.dumps` put a backslash before the quote that followed a drive's name in a
  title, the separator of a drive's path to that check (issue K797,
  `knowledge/a-post-s-own-encoding-can-make-a-shape-its-text-does-not-hold.md`).

The credential is one repository secret, `CLAUDE_CODE_OAUTH_TOKEN`. Without it the job is red: a
review that cannot run must never look like a review that found nothing. A repository secret is
read through the `secrets` context by any workflow of this repository, a workflow that a branch
adds included, run on a push to that branch or on a `pull_request` from the same repository, so a
branch can read it (HAZARD #11); the docs withhold secrets from every run that a
fork triggered (`pull_request_target` excepted) and from Dependabot's runs ("Using secrets in GitHub Actions", read 2026-10-09). The
review's own `pull_request_target` run gets them too, and runs the default branch's workflow. An
environment's secret is available only to a job that uses the environment, and an environment can
be limited to selected branches ("Managing environments for deployment", read 2026-10-09): one
limited to the default branch would close that, and is not set up.

## Hazards

Each rule labelled HAZARD has an open issue with the label `hazard`, and the rule names its
number. A rule labelled `judgment step` has neither gate nor issue: it says that a person or a
session decides. The table at the end of `CLAUDE.md` says which practice is enforced by a
mechanism and which only by instruction. An issue closes when its gate exists, and the gate map
changes in the same pull request.

## Not implemented, and why

- **A vendored copy of the tutorial.** It belongs to its authors; this guide maps it instead.
- **The clauses about browser tests** (clicks that prove reachability, render-time assertions,
  option order, teardown filters, geometry probes) and the build-time confidentiality gates for
  telemetry. There is no user interface and no telemetry.
- **Ratchets over product code, and convention tests beyond one.** No ratchet runs. One
  convention test reads the compiler's sources,
  `CheckerTests.The_checker_and_the_emitter_read_a_null_arm_through_one_test` (gate
  `compiler-tests`), red where a line that tests a `null` arm against a subject's cases does not
  go through `Types.NullArmReachesNothing`. Beside it stands a convention over the tools, not over
  product code: every decision tool has a self-test and a recorded red proof.
- **A scheduled job that asserts the merge settings.** The assertion runs with every gates run
  instead. The bypass list and the auto-merge switch need a token the job does not have; the job
  prints NOT CHECKED for both and the gate ends PARTLY, as "Gates" above describes. A local run
  with the owner's login checks them (HAZARD #7).
- **A check that the `review` status came from a completed review.** Any workflow run of this
  repository can post it (HAZARD #11). Closing that needs an identity a pull request's own
  workflows cannot use.
- **The launcher, the per-window isolation, the worktree-removal script.** They belong to a
  machine that runs many sessions at once.
- **A token-usage block in the evidence.** Only a machine with the session logs could fill it.
- **Running the corpus.** Nothing in this repository executes Kurz. The reference lint checks the
  shape of a case and that the reference shows it unchanged; whether an expected output or error
  is right is decided by reading and by the review (HAZARD #1).
- **The product pass and the knowledge-scout hook** (section 7.5 of the guide's 2026-10-07
  version). They judge a change to a product's surfaces, for users who pay, see and change things.
  This repository has no product surface; its questions are design questions, asked
  by the skill `design-round` before anything is derived from them. The product acceptance of the
  same section is not a mechanism here either: the pull request's author runs the acceptance
  judge, an agent, before the pull request leaves Draft, and its table is a comment on the pull
  request (`CLAUDE.md`, "Git, pull requests & merging"); nothing in this repository runs it or
  holds a merge to it.
- **Agent-behaviour plugins.** The guide's 2026-10-07 version installs none; its section 13 says why
  the two it once used were removed. Nothing here depends on one. The one `ponytail:` comment in
  `tools/` names a shortcut's ceiling and its upgrade path.

## Changing the bar

A change to a gate, a tool, a hook, a workflow or a review rule carries, in the same pull
request: an update of `knowledge/diagram-gate-map.md` or of this guide, whichever describes what
changed, or a sentence in the description that says why neither applies; a "Blast radius"
section in the description; and, for a decision of a tool, a hook or a workflow, its case and its
red proof (a review rule has no self-test: the reviewer reads it as prose, so a changed rule is
judged by the review of the next pull request, not by a case). The gates for it are `self-tests` for the proofs,
`pr-breadth` for the section, and the review rule "every pull request", which flags a change whose
list of files holds neither the gate map nor this guide while the description gives no reason; a
review rule holds only above low, so for a low breach it is a `judgment step`.
