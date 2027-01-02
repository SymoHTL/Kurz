---
name: pull-request-target-is-blocked-by-default
description: Since GitHub's workflow execution protections (generally available 2026-09-17) a public repository without an Actions event policy gets a default rule that blocks pull_request_target; since 2026-10-03 this repository's policy allows pull_request_target and workflow_dispatch for the review workflow (a restrict_action_events rule, both events, since the list is closed; a policy with no rules has no visible effect); a Ready pull request with no review run is still checked for this first, ten minutes after the Ready, a margin over the lags seen on 2026-12-04 (about five, six and six and a half minutes; nothing measures the forge's lag), with the Actions list read for a review run of the head again right before a dispatch, and the review is dispatched on the default branch when the event did not fire
metadata:
  type: reference
---

The review workflow starts on `pull_request_target`, because for that event GitHub takes the
workflow file from the default branch and gives the run secrets and a token that may write
([[the-review-runs-the-default-branch]]). The event itself protects nothing more than that: a
workflow that checks out or runs the pull request's head runs that code with those secrets.
Here the safety comes from the workflow never doing so, which `ci-config` pins (the one checkout
names the default branch). GitHub treats the event as unsafe by default.

What GitHub says (changelog "Workflow execution protections in GitHub Actions generally
available", 2026-09-17, and the docs page "Securely using pull_request_target", both read
2026-10-02):

- A public repository that has no applicable Actions event policy gets a default rule that
  blocks workflows triggered by `pull_request_target`. Private and internal repositories do not.
- The default rule runs in evaluate mode first: runs continue, and "Policy insights" (in the
  repository settings, under the Actions policies) shows which runs it would have blocked.
- On 2026-11-02 it is enforced "for affected repositories that were using the default
  `pull_request_target` policy before general availability". Neither page says what holds for a
  repository created after general availability; this one was created on 2026-10-01. So for this
  repository it is not known whether the rule blocks already or only evaluates.
- To keep the event, an Actions event policy has to allow it explicitly. A policy can be scoped
  to one workflow file.

What was observed here on 2026-10-02: `gh api repos/OWNER/REPO/actions/policies` answers
`{"total_count":0,"policies":[]}`. The default rule is not listed as a policy, so this endpoint
does not show whether it is in evaluate mode or enforced. No `pull_request_target` run had been
attempted by that day, because the default branch has no review workflow before the first merge.

**How to apply:**

- A Ready pull request whose `review` status stays pending is checked for this first: look for
  a `review` run of that head in the Actions list. How a blocked event shows there is not
  verified: neither page says it, and none was seen here by 2026-10-02. The working assumption
  is that no run appears at all, while a job skipped by its `if:` (a Draft, a pull request from
  outside) still shows a run ([[a-skipped-job-reports-success]]).
- A Ready's run can appear minutes after the Ready. On 2026-12-04 pull request K728 was marked
  Ready at 00:45:50 UTC (the `ready_for_review` event of its timeline), and the forge created the
  `review` run of that event, 47239136025, at 00:51:55, with `gates`, `compiler-windows` and
  `compiler-arm` on the same head at 00:51:54, six minutes after it. The run is the Ready's:
  `review.yml` lists `types: [opened, synchronize, reopened, ready_for_review]` for
  `pull_request_target`, every run of that half hour stands on the head `628ba84f`, whose commit
  of 00:40:01 is the last the timeline holds, and the run of `review` before it, 47238387353 at
  00:45:00, ended with its job skipped: the pull request, opened on 2026-12-03, had no Ready before
  00:45:50 and no move back to Draft. A run's record names `pull_request_target` and not the event's
  type, and of the types `review.yml` lists the push of 00:40:01, `synchronize`, is the one the
  timeline leaves for that run, by elimination, so it came about five minutes after the push, on a
  Draft, whose job the workflow's `if:` skips. A set of `gates`, `compiler-windows` and `compiler-arm` with
  no `review` came at 00:51:37. The description's edits list one at 00:45:09, and of the types
  `gates.yml` lists, `[opened, synchronize, reopened, ready_for_review, edited]`, `edited` is the
  one left for that set, by elimination, so the edit's set came six and a half minutes after the
  edit ([[an-edit-runs-the-checks-again]]). The same day pull request K730's Ready at 02:54:45 had
  its `review` run, 47255208106, at 02:54:48 (all read 2026-12-04 with `gh api` on the timeline,
  on `actions/runs`, on the runs' jobs, and with GraphQL on the description's
  `userContentEdits`). The lags seen that day are about five minutes (the push's `review` run), six
  (the Ready's) and six and a half (the edit's set), and none on 730's Ready; nothing measures the
  forge's lag beyond them. So a Ready with no `review` run is read as no run only ten minutes after
  the Ready, a margin over the largest lag seen and no bound the forge states, and the Actions list is
  read for a `review` run of the head again right before a dispatch: a dispatch before the late run
  appears starts a second review, and a run that started is a bill
  ([[a-cancel-does-not-beat-the-runner]]).
- The default rule names `pull_request_target` only. By that wording a `workflow_dispatch` run
  is not blocked: `gh workflow run review.yml -f pr=N` reviews one head on demand. Not tried
  here by 2026-10-02.
- A dispatch runs the workflow file and the tools of the ref it is started on, and `gh workflow
  run` takes the default branch only when `--ref` is left out. Start it on the default branch.
  The job's `if` refuses a dispatch on any other ref, and `ci-config` pins that expression; but
  the copy of the workflow on another branch can drop the `if`, and a dispatch on that branch
  runs the copy with this repository's token. That is HAZARD #11.
- The lasting fix is a setting of the repository, in place since 2026-10-03: a repository Actions policy
  with `enforcement: active`, scoped by `conditions.workflow_path.include` to
  `.github/workflows/review.yml`, holding one rule of type `restrict_action_events` whose
  `parameters.allowed_events` lists `pull_request_target` and `workflow_dispatch`. Both events,
  because the rule is a closed list: a list that names only `pull_request_target` blocks the
  on-demand review, and one that names only `workflow_dispatch` blocks the event the policy was
  made for. A policy with an empty `rules` array has no visible effect: on 2026-10-03 the empty
  policy was in place when a pull request was marked Ready, and the `pull_request_target` run
  started as before, so it neither blocked the event nor, as far as can be seen, lifted the
  default; only a `restrict_action_events` rule that lists an event allows it. The policy is read
  with `GET /repos/{owner}/{repo}/actions/policies/{id}` and replaced whole with `PUT` on the
  same path (`name` and `enforcement` are required). Nothing asserts the policy (HAZARD #10).
- Read again on 2026-10-09 through `GET /repos/{owner}/{repo}/actions/policies/{id}`: the policy is
  active (its `enforcement` field; created on 2026-10-03), and its one `restrict_action_events` rule
  allows `pull_request_target` and `workflow_dispatch` for `.github/workflows/review.yml`. The row
  of `guides/quality-bar.md` on the pipeline's permission cites this reading.
- Do not switch the review to `pull_request` to get around the block. That event runs the
  workflow file of the pull request itself, so a pull request could rewrite its own review.
