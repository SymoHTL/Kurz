---
name: a-limit-before-any-paid-pass-is-no-round
description: Postmortem - a usage limit was reached while eleven review runs were in flight or queued, and five of them stopped at their first call with no pass paid, yet each put review-round-1 on before its first pass and so took its pull request's one round. A run that the usage limit ends before any paid pass, no pass done and no call billed, takes its own label off again and is no round (issue K156), while a run that paid a pass, a cancel and any other failure stay rounds; a run that ends on budget, out of time, does the same, paid passes or not, but only the first such run of a head, since the second run of that head that ends on budget is the round (issue 39)
metadata:
  type: feedback
---

## What happened

A usage limit was reached while eleven review runs were in flight or queued. Each run puts its round's
label, `review-round-<n>`, on before its first pass ([[rounds-do-not-converge]]), so each of them took its pull
request's one round. The rows are the runs' own reports:

| Pull request | Passes before the limit | Bill | Findings posted | Label |
|---|---|---|---|---|
| #K207 | 0, 3 of 3 batches failed | 0.00 USD | 0 | `review-round-1` |
| #K209 | 0, 4 of 4 batches failed | 0.00 USD | 0 | `review-round-1` |
| #K221 | 0, 6 of 6 batches failed | 0.00 USD | 0 | `review-round-1` |
| #K226 | 0, 2 of 2 batches failed | 0.00 USD | 0 | `review-round-1` |
| #K229 | 0, 2 of 2 batches failed | 0.00 USD | 0 | `review-round-1` |
| #K204 | 12, 2 of 4 batches failed | 3.38 USD | 33 | `review-round-1` |
| #K224 | 9, 3 of 3 batches failed | 2.49 USD | 31 | `review-round-1` |

With the cap at one round, every one of them was at the cap: a run after the reset would have
ended as `cap` before any pass, and the five in the first rows were never reviewed. Nothing had
been paid for them, and nothing had been read. The rule then said that a labelled run is a round
"whatever follows (a pass, a limit, a cut-off, a failure)"; the label before the first pass was
there so that a run cancelled or failed after a paid pass is counted
([[a-cancel-does-not-beat-the-runner]]), and a limit at the first call was counted with it.

## The rule

A run that the usage limit stops before any paid pass is no review round. The label still goes
on before the first pass; where a run ends with `usage-limit` and no pass was paid, it takes its
own label off again. Against a one-off removal of the labels with the rule
unchanged, against keeping the rule, and against also taking the label off runs that paid passes
before the limit. A run that paid passes and then hit the limit stays a round: #K204 and #K224 are
at the cap with what they posted. The five pull requests with no pass paid get their label taken
off by hand and are reviewed after the reset; the change to the reviewer touches none of them.
## What the reviewer does

- "No pass paid" is read on the whole run: no batch finished a pass, and no failed call was
  billed (a retried answer that could not be read is billed, and its cost travels with the
  error). A file replayed from the cache is no pass, so a run whose other files all hit the limit
  at their first call is no round.
- Such a run takes off the label it put on, `review-round-<rounds + 1>`, and no other, before it
  posts its note and its status. The note says that no pass was paid, that the run is no round,
  that the label was taken off, and to run it again after the reset; the status reads "review did
  not complete: usage-limit, before any paid pass: no round counted". The exit code stays 3.
- A removal the forge refuses ends the run as `failed`, in the words of a refused add (whether the
  write landed is not known, so the run may count as a round or as none: read the labels),
  followed by the limit's own line, which names the reset.
- Unchanged: a run that paid a pass before the limit, a run that another failure ends (`api`, a
  crash), and a cancel, which ends the process where it is, keep their label and are rounds.

## A run out of time

A run that ends on `budget`, out of the time its job
has, takes its own label off again and is no round, whether it paid passes or not. What it found is
posted, and what converged is stored, so the run after it, on the same head, replays that and
reviews the rest. Its note says that what it posted stands, that it ran out of time, that it is no
round and that the label was taken off, and to run it again now; its status reads "review did not
complete: budget: no round counted". A refused removal ends it as `failed`, as above, with the words
"the run ran out of time". The rules had said "`budget`: run it again" in three places beside the
cap of one, at which the run again had ended as `cap` before any pass.

## The second run of a head out of time

That rule alone leaves a hole: a batch that cannot converge within the job's time ends every run on `budget`,
and each such run is paid and no round, with nothing to bound them. So the second run of the same head out of
time is the round, against a run out of time that converged no new batch being the round, and against no bound with a hazard. The
first run of a head that ends on `budget` takes its label off as above, and its note adds that a second run of this head that runs out of time is
the review round. The state the reviewer stores names the head a run of it ran out of time on, and every run of that head on the same account
carries it on, one that ends another way between the two too, so the second such run keeps its label: its log says it kept the label, its note,
where one is posted (the note of a failure is posted once per head), says it is the round, and its status reads "review did not complete: budget,
the second run of this head out of time: the round". Their "this head" is read on the
account that ran them, as the state they come from is. That round did not complete, so its merge needs the owner's approval for that head. A push
makes a new head, whose first run out of time is no round again.

## How to apply

- After a usage limit, read the labels before the next run: `gh pr view <N> --json labels`. A run
  that paid nothing left no label; one that paid a pass left its round.
- Two runs of one pull request that start at the same moment label the same round, and one of them
  can take off the label the other counts on: HAZARD #41, as are labels changed by hand and the
  reviewer's state comment edited or deleted by hand, which holds the head a run ran out of time on.
  Each account reads its own state, so a run off the pipeline does not see the head a run in CI ran
  out of time on, nor the other way round.

Gate: `self-tests` (the label taken off at a limit before any paid pass, the note and the status
that say so, the label kept after a paid pass, after a billed call, after another failure and on a
cancel, a refused removal ending as `failed`, and a replayed file being no pass; and the label taken
off at a run out of time after a paid pass, its note, after a post too, its status and its refused
removal; and the label kept at the second run out of time of one head, its status, the head named
in the state, carried on by a run between that ended another way, and the first run's note that
warns of it; each with its red proof).
