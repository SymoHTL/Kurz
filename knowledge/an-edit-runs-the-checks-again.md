---
name: an-edit-runs-the-checks-again
description: Trap of 2026-12-02 - an edit of a pull request's title or description starts gates, compiler-windows and compiler-arm again on the same head, since the pull_request types of each hold edited; a cancel of that second set, with no Ready event after it, left cancelled runs of gates and compiler-windows on a head whose first runs of both had passed, and the merge read them red. With no Ready event after an edit, do not cancel the set it starts
metadata:
  type: feedback
---

On 2026-12-02 pull request 711 took `main` as `6e265a7e`, and the push started `gates`,
`compiler-windows` and `compiler-arm` on that head at 21:42:30 UTC, the zone of every time of this
entry (runs 46977228078, 46977228111 and 46977228282, each a success). The description then gained
the rows of the take, and that edit started the three workflows again on the same head at 21:43:11
(runs 46977352638, 46977352747 and 46977352583), since the `pull_request` trigger of each lists
`edited`, which the forge's page "Webhook events and payloads" gives for the event `pull_request`
as "The title or body of a pull request was edited, or the base branch of a pull request was
changed." (read 2026-12-02), so that an edit of the title starts them as this edit of the
description did; the `review` workflow's `pull_request_target` trigger does not. The second set was
cancelled to spare the runners, as it read the same head as the first. The dry run of the merge
then read the head's checks red, naming the cancelled runs of `gates` and `compiler-windows` beside
the runs of the first set that had passed. The two runs of the checks the ruleset requires, `gates`
46977352638 and `compiler-windows` 46977352747, were started again with `gh run rerun <id>`, one
call each, as a second attempt of each at 22:18:27 and 22:18:28; both ended cancelled at 22:39:24
and 22:39:29, after pull request 712 merged at 22:38:45, and 711 took `main` again as `6d4b8876`,
whose runs started at 22:40:16, and merged at 23:18:30 at that head. `compiler-arm` 46977352583
stayed cancelled at its first attempt, since the ruleset does not require it and the merge tool did
not read it.

A Ready event after the edit starts a set of its own, the last on the head: on pull request 712,
whose edits' sets, started at 21:41:59 and 22:12:00, were cancelled while it was a Draft, the Ready
event at 22:12:30 started `gates`, `compiler-windows` and `compiler-arm` at 22:12:32, after every
cancelled set.

**How to apply:**

- An edit of the title or the description starts the checks again on the head. With no Ready
  event to follow, let the set it starts run: a cancel of it costs one more run of each check the
  ruleset requires that the cancel ended, `gates` and `compiler-windows`, started again by hand; a
  check the ruleset does not require, `compiler-arm`, needs none.
- A cancelled run of `gates` or `compiler-windows` on a head whose earlier run of the same name
  passed is this trap where an edit started its set, the event `pull_request` with the action
  `edited`; a Ready, a reopen or a label event starts such a set too, and is not this trap.
  `gh run rerun <id>`, one call for each cancelled run, started the two runs of 711 again.
