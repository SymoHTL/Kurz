---
name: an-edit-runs-the-checks-again
description: Trap of 2026-12-02 - an edit of a pull request's title or description starts gates, compiler-windows and compiler-arm again on the same head, since the pull_request types of each hold edited; the forge reads a check by the latest run of its name on the head, so a cancel of that second set, with no Ready event after it, leaves the head's checks cancelled though the push's runs passed. Let the latest set run, or cancel the earlier one
metadata:
  type: feedback
---

On 2026-12-02 pull request 711 took `main` as `6e265a7e`, and the push started `gates`,
`compiler-windows` and `compiler-arm` on that head (runs 46977228078, 46977228111 and
46977228282). The description then gained the rows of the take, and that edit started the three
workflows again on the same head (runs 46977352638, 46977352747 and 46977352583), since the
`pull_request` trigger of each lists `edited`. The second set was cancelled to spare the runners,
as it read the same head as the first. The first set passed, and the pull request's checks still
named the cancelled runs: the forge reads a check by the latest run of its name on the head, and
the latest of `gates` and of `compiler-windows` were the cancelled ones. Both were started again,
and the merge waited about 25 minutes more.

On a Draft the same cancel did no harm: marking it Ready starts a third set, which is then the
latest, so the cancelled set no longer counts.

**How to apply:**

- An edit of the title or the description starts the checks again on the head. With no Ready
  event to follow, let that set run, or cancel the earlier set, never the latest.
- A head whose checks show a cancelled run of `gates` or `compiler-windows` after a set of the same
  head that passed is this trap; `gh run rerun <id>` of each cancelled run is the repair.
- The ruleset holds the merge while the latest `gates` run is not green, so nothing merges past
  it: what the trap costs is the time of one more set.
