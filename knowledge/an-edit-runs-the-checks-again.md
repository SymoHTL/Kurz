---
name: an-edit-runs-the-checks-again
description: Trap of 2026-12-02 and 2026-12-03 - an edit of a pull request's title or description starts gates, compiler-windows and compiler-arm again on the same head, since the pull_request types of each hold edited (gates alone since issue K787 of 2026-12-12, which took edited off the two compiler jobs); a cancel of such a set, the latest on its head, left cancelled runs of gates and compiler-windows on a head whose first runs of both had passed, and the merge read them red, while for two sets that an edit and a Ready start in one second no record shows which the merge reads as the latest (on 716 their run numbers and their check runs' ids ordered them in opposite ways). Let the set an edit starts run where no later second's set follows it, and cancel none of two sets of one second
metadata:
  type: feedback
---

On 2026-12-02 pull request K711 took `main` as `6e265a7e`, and the push started `gates`,
`compiler-windows` and `compiler-arm` on that head at 21:42:30 UTC, the zone of every time of this
entry (runs 46977228078, 46977228111 and 46977228282, each a success). The description then gained
the rows of the take, and that edit started the three workflows again on the same head at 21:43:11
(runs 46977352638, 46977352747 and 46977352583), since the `pull_request` trigger of each lists
`edited`, which the forge's page "Webhook events and payloads" gives for the event `pull_request`
as "The title or body of a pull request was edited, or the base branch of a pull request was
changed." (read 2026-12-02), so that an edit of the title starts them as this edit of the
description did; the `review` workflow's `pull_request_target` trigger does not. The second set was
cancelled to spare the runners, as it read the same head as the first. It was the latest set on the
head, and the check of a name is its latest run (on 2026-12-03 the dry run of the merge of pull
request 719 read `gates` as failed on head `90df03c1`, whose check runs of `gates` were a success,
144024638200, a cancelled run, 144040637318, and a failure, 144040673767, the one created last when the dry run read them, before a fourth, 144108473564, a success started at 08:13; read
with `gh api repos/SymoHTL/Kurz/commits/90df03c1/check-runs?filter=all`), so the dry run of the
merge then read the head's
checks red, naming the cancelled runs of `gates` and `compiler-windows` beside the runs of the first
set that had passed. To repair it, `gates` 46977352638 and `compiler-windows` 46977352747 were
started again with `gh run rerun <id>`, one call each, as a second attempt of each at 22:18:27 and
22:18:28. Both attempts ended cancelled too, at 22:39:24 and 22:39:29, after pull request K712 merged
at 22:38:45, and what cancelled them is not recorded: none of the three workflows holds a
`concurrency` group, and the runs API names no one who cancelled a run (both read 2026-12-03). So the
repair did not clear the trap on 711: it took `main` again as `6d4b8876`, whose runs started at
22:40:16, and merged at 23:18:30 at that head. `compiler-arm` 46977352583 stayed cancelled at its
first attempt, and the dry run did not name it.

A Ready event in a later second than the edit starts a set of its own, the last on the head: on pull
request 712, whose edits' sets, started at 21:41:59 and 22:12:00, were cancelled while it was a Draft,
the Ready event at 22:12:30 started `gates`, `compiler-windows` and `compiler-arm` at 22:12:32, after
every cancelled set. On 2026-12-03 an edit of pull request K719's description started its set at
05:41:47 (`gates` run 47044451737, run number 3752) and its Ready six seconds later, at 05:41:53
(`gates` run 47044462621, run number 3753); the edit's set was cancelled, and the dry run of the
merge, read at 06:43, read `gates` from the Ready's run (`gates=failed`, its one FAIL `pr-findings`),
not from the cancel.

Two sets can start in one second, and then the forge's orders can disagree. On 2026-12-03 at 02:36:00 an
edit of pull request K716's description and its Ready, sent back to back, started `gates`,
`compiler-windows` and `compiler-arm` twice on head `182277d8`: `gates` runs 47021004314 and
47021004332 are both of the event `pull_request`, on the same head, with the same title, at
attempt 1, created in the same second, and the runs API names no action of the event, `edited` or
`ready_for_review`. Their run numbers, 3743 and 3744, and their run ids put 47021004332 last, while
the ids of their check runs put it first, 143962379970 against 143962380073, both started at
02:36:03 (read 2026-12-03 with `gh api repos/{owner}/{repo}/actions/runs/<id>` and `gh api
repos/{owner}/{repo}/commits/182277d8/check-runs?check_name=gates`). The one record of the order the
merge reads is 719's: its dry run read the `gates` check run created last, 144040673767 of the Ready's
run 47044462621, started at 05:41:55, five seconds after 144040637318 of the edit's run 47044451737,
and there the run numbers, the run ids and the ids of the check runs all put the Ready's run last
(read 2026-12-04 with `gh api repos/{owner}/{repo}/commits/90df03c1/check-runs?check_name=gates&filter=all`),
so that record does not show which of those orders the merge follows where they disagree. On 716
the ids of the check runs would make 47021004314 the latest and the run numbers 47021004332, so a
cancel of either risks the trap of 711. Neither was cancelled,
and both ran to their end, which cost runner time alone.

What starts a set (read 2026-12-03): the `pull_request` trigger of `gates.yml`, `compiler-windows.yml`
and `compiler-arm.yml` lists the types `opened`, `synchronize`, `reopened`, `ready_for_review` and
`edited`, so that a push, a Ready, a reopen and an edit each start one, and a label starts none.
The ruleset requires `gates` and `review` (`tools/ruleset.json`, and the live ruleset read through
the forge's API on 2026-12-03); `compiler-windows` is no required check, but a merge over red at the
review cap needs it green (`CLAUDE.md`, the rule on merging over red), and the dry run of 711 read it.

On 2026-12-12 the types of `compiler-windows.yml` and `compiler-arm.yml` lost `edited` (issue K787):
neither job reads the title or the description, and an edit of pull request K786's description that day
started a Windows run and an Arm run (48999668241 and 48999668344) on head 87873365b, which both jobs
had passed, the Windows job's build and tests in 1541 s. An edit starts `gates` alone since, which reads both texts (`pr-title`,
`pr-breadth`), and the bullets below hold for its run; `ci-config` holds the two compiler jobs to the four
other types. A change of the base, the same event, starts neither compiler job either: their runs of the
head stand, and a push, a Ready or a reopen starts new ones.

**How to apply:**

- After an edit of the title or the description that no later second's set follows, one that a
  Ready, a reopen, a push or another edit starts, let the set it starts run: it is the latest set on
  the head, and a cancel of it leaves cancelled runs where the merge reads the head's checks. Where
  such a set starts in a later second, as on 712 and 719, the edit's set may be cancelled: the merge
  reads the later set.
- Since 2026-12-29 (issue K1182) the check `gates` of a set begins once the set's jobs `self-tests` and `suite`, and since 2027-01-01 `speed` (issue K1427), ended, so for that
  time the head shows the `gates` of the set before. The merge tool reads a `gates` that began before one of those jobs
  ended as still running; the merge button reads it as it stands, HAZARD (#14). It holds the times, not the ids: `gh run rerun <id> --failed` of a set
  whose `gates` alone was red makes that check first and the copies of the jobs that had ended after it, and the tool, which read the ids, refused such
  a green head for good on 2026-12-31 (pull request K1360, issue K1366). Gate: `self-tests` (the merge tool's case "states: a gates that began
  before a job it reads ended is running").
- Two sets on one head in one second, an edit's and a Ready's: cancel neither, since for sets of one
  second no record shows which order the merge reads, the one record, 719's, being of sets whose
  orders agreed; on 716 (2026-12-03) the run numbers and the ids of the check runs ordered that one
  pair in opposite ways.
- A cancelled run of `gates` or `compiler-windows` on a head whose earlier run of the same name
  passed: run `gh run rerun <id>` once for each cancelled run, and read each run's end before the
  merge. On 711 both such runs ended cancelled again, for a cause no record names, and the pull
  request merged at a new head after it took `main` again: where a rerun ends cancelled, look for a
  newer head or a newer set on the same head first (`gh run list --commit <sha>`), and where there is
  neither, take `main` again, as 711 did, rather than a second rerun.
