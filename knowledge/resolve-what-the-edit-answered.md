---
name: resolve-what-the-edit-answered
description: After a fix push before the round (to the threads of the first run of a head that ended on budget; none follows the round), py -3 tools/pr_gates.py resolve --pr N --head <pushed commit> prints which unresolved reviewer threads the head's edits answer (every file of the finding changed since the finding's commit, the findings gate's reading of an edit) and which stay open and why; --go resolves the former, one write a second. Two pull requests had this as a hand-written script (21 and 22, 2026-10-07) before the third need made it the tool
metadata:
  type: reference
---

At the cap of one review round (the owner, 2026-10-22) no fix push follows the round: its open
threads move to the collection ticket ([[the-walk-at-the-cap-is-a-command]]). This walk is for the
threads posted before the round, by the first run of a head that ended on `budget`, which is no
round (the owner, 2026-12-15): a fix push before the run after it makes that run review every file
the push changed again. A second run of that head that ends on `budget` is the round (the owner,
2026-12-16), and its threads move to the collection ticket.

A review run can end with threads to resolve. The rule (CLAUDE.md, "Git, pull requests &
merging") says a thread above low is answered by an edit of its file, and on tool, workflow or
hook code also by a written reply; the gate `pr-findings` reads exactly that, after the fact.
Resolving by hand in the browser is one click per thread and no check; the GraphQL mutation by
hand was a script per pull request, twice, before the third-time rule made it the tool.

## How to apply

1. Mark the pull request Draft if it is Ready, so that the push starts no review, and push the
   fix commit.
2. `py -3 tools/pr_gates.py resolve --pr <N> --head <the pushed commit>`: the plan. While the
   pull request shows another head the tool refuses and says so, since the forge names the old
   head for a moment after a push ([[the-pull-request-shows-the-old-head-after-a-push]]); run it
   again. Each line is
   `would resolve <files> (<thread id>)` or `left open: <files> (<thread id>): <why>`, where why
   is "no finding of the reviewer" (a person's thread), "the reviewer's post names no file", "its
   commit is gone" (the finding's commit is not on the forge), "the file did not change" (of a
   finding of several files, "none of its files changed" or "not every file changed: <files> did
   not"), "a person wrote in it" (a
   question or a reply after the reviewer's post, whoever wrote it), "the finding sits on the
   pushed head" (with `--head`: nothing was pushed since it, and its edit answers it, or on tool,
   workflow or hook code also a reply)
   or "the head is still the finding's commit" (without `--head`: the same, or the pull request
   still naming the old head right after the push,
   [[the-pull-request-shows-the-old-head-after-a-push]]).
3. What is left open: a person's thread is theirs to resolve; a reviewer post that names no file
   is read, and what it asks is answered as the thread rule says for the file the thread sits on
   (an edit, or on tool, workflow or hook code also a reply), and
   the thread is resolved by hand, since the gate has no file to check; a thread on tool, workflow or hook
   code (`tools/`, `.github/`, `.githooks/`) with "the file did not change", "none of its files
   changed" or "not every file changed" gets its reply and is
   resolved by hand, since the tool resolves edits only; a thread elsewhere with any of those three
   reasons means the push missed a fix, which needs a push of its own before the run; of several files
   the ones that did not change each follow that rule, a reply for tool, workflow or hook code
   and an edit elsewhere; a thread in which a person wrote is read and answered, and then
   follows the rule of the others, an edit of its file or a reply on tool, workflow or hook code,
   before it is resolved by hand; "its commit is gone"
   cannot be proven answered by an edit: on tool, workflow or hook code a reply answers it,
   elsewhere it holds the merge until the owner decides.
4. `py -3 tools/pr_gates.py resolve --pr <N> --head <the pushed commit> --go` resolves the plan, a second between writes,
   and prints each thread once the forge said it is resolved. A failure of any kind stops the run
   (exit 1): what was printed stays resolved, the thread of the failed write may or may not be,
   and the plan run shows what is left.
5. Mark the pull request Ready: the review and a gates run start on the head, and this gates run
   reads the threads resolved; the gates run of the push may have read them open, since it reads
   them when it reaches `pr-findings`, before or after `--go` (the gates workflow runs at a push,
   at Ready and at an edit of the description). The merge tool takes the newest
   gates run of the head, and reads the threads again itself; an edit of the description after
   the review is text the review never read (HAZARD #13), so it is no way to run the gates again.

Gate: `self-tests` (thirty-four cases: the plan's sixteen, the write's sixteen and two on the parsing
of `--head`, among them the pacing,
the order of write and print, and what a failure of any kind, an interrupt too, says; each named by a mutation in
`tools/red_proofs.json`). Which threads need a reply, and resolving a person's thread, are a
`judgment step`.
