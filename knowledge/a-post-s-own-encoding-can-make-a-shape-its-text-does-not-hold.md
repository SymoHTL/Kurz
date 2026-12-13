---
name: a-post-s-own-encoding-can-make-a-shape-its-text-does-not-hold
description: Postmortem of 2026-12-12 - review run 49030419155 of pull request 777 paid 29 passes (9.25 USD), posted its threads and its first part of lows, and ended failed when its own guard refused the note of the second part, because json.dumps had written the quote after a drive's name in a title with a backslash before it, a drive's separator to held(), inside the marker, while public() had passed the title; a post's text is made public whole before any cut of it and again after its joins and cuts, and the marker's JSON writes a colon before an escape and an "@" after one as escapes of their own (issue 797)
metadata:
  type: feedback
---

## What happened

On 2026-12-12 the review run 49030419155 of pull request 777 read 10 batches in 29 passes for 9.25
USD and found 58 findings, 24 of them low. It posted every thread and the first part of the lows,
20 findings, as a note on the pull request and a comment on issue 19, and then ended
`REVIEW DID NOT COMPLETE (failed): a text this script was about to post holds drive-path: it was not
posted`. The run had put on its round's label, so the pull request was at its cap with a round that
did not complete, whose merge needs the owner's approval for the head (`CLAUDE.md`, the rule on a
merge over red), and the four lows of the second part reached no issue.

`post()` refuses a text in which `held()` finds a shape that `public()` withholds: a text the
reviewer made is not to hold one. The run's log prints every finding in full before the first post
([[a-paid-result-is-printed-before-it-is-posted]]), so the four texts of the two parts could be
built again from it with the reviewer as it was, and `held()` run on each. Only the note of the
second part held a shape, and only in its marker. The finding at `runtime/windows/windows.kz` line
1952 had a title that named a drive in double quotes. `public()` read the title alone, as a pass's
answer is parsed, and left the drive's name, which carries no separator. `listed()` put the title
into the marker through `json.dumps`, which writes a quote inside a string with a backslash before
it, so the drive's colon stood before a backslash: the separator of a drive's path to `held()`. No
text a reader sees held a shape; the issue's first reading, a drive's name joined to a separator of
another piece, was not what happened.

## The shape

The guard reads the bytes that are sent, and the text was made public piece by piece, before the
pieces were joined, cut and encoded. Each of those can make a shape that no piece held:

- an encoding: `json.dumps` writes a quote, a control character or a character outside ASCII as an
  escape. The escape's backslash after a drive's colon is a drive's separator, and the letters and
  digits of an escape right before an `@` and a domain are the name of an address (found with a
  probe on the same day).
- a cut: a body cut at its 2,000 characters, a title at its 200 and a failure's detail at 500 can
  end inside an address of a documentation domain, `.com` cut to `.co`, a domain the shape no longer
  lets pass.

## What the reviewer does (issue 797)

- `marker()` writes each colon right before an escape `json.dumps` wrote, and an `@` right after
  one, as escapes of their own, which read back the same. A colon before an escaped backslash and an
  `@` after one stay, so a text that does hold a drive's path or an address still meets the guard.
- `render()` makes the joined text of a thread, a plain note and a comment of lows public as one
  text, and puts the marker's line after it: `public()` withholds a match with the rest of its line,
  which would take the marker's `-->` with it.
- The note of a run that did not complete is made public once it is joined, and a title is made
  public whole, cut, and made public again: a cut of the title as written could end inside a
  credential and post its first part, which no pattern matches (the round of pull request 804).
- The guard in `post()` is unchanged.

## How to apply

- A tool that guards what it publishes cleans the text it checks whole before any cut of it and
  again after every join and cut, and writes an encoding so that it holds no shape its payload
  does not, as the point on an encoding says. Pieces cleaned one by one and a whole checked at the end let the guard refuse a result
  that was paid for; a payload that does hold a shape is still refused, as it should be.
- An encoding that is part of the posted text, JSON in a marker among them, is text to the guard:
  write it so that it holds no shape its payload does not, and keep a control in which a payload that
  does hold one still meets the guard.
- To find which text of a failed post held the shape, build the run's texts again from its log with
  the reviewer as it was, and run `held()` on each: the refused payload itself is never printed.

Gate: `self-tests` (the reviewer's cases of issue 797: a run with the title and the body of the
finding of run 49030419155, which completes; the marker's titles with a drive's name and with an
address, each with its control; the cut body, the cut title and the failure note; each with its red
proof).
