---
name: design-round
description: >-
  Run a round of Kurz design questions with the owner and record the decisions: numbered questions
  with options, costs and a lean; what counts as decided, assumed or open; how the record reaches
  main. Use whenever a design choice comes up, when a round is answered, or when the
  reference uncovers a blank.
---

# A design round

Where a step names the review rule "design record", that is a section of
`.review/review-rules.yaml`: the reviewer reads the diff and the description, not the
conversation. What was asked and answered in chat can only be a judgment step, and it stays there:
no file, commit message, description, issue or comment repeats an answer, its date or its wording
(the rule "Who decided, when and in which words stands nowhere" of `CLAUDE.md`).

## 1. Ask

1. Read the sections of `kurz-design.md` that the topic touches, section "Open", and the rules of
   `reference/` on the topic that are marked `open` or `proposed`. A question about one of them
   names its id, so that an answer can be "C8 c". `judgment step`
2. Write numbered questions. Each one has: the question in one line; two to four options; what
   each option costs (at run time, in the compiler, for the developer); a stated lean with its
   reason. An answer is a number, or the rule id when the question names one. `judgment step`
3. Kurz is designed in the spirit of C#: explain a new concept through its C# equivalent.
   `judgment step`
4. A wish that cannot hold - a cost assumed away, a guarantee no system can give - is contradicted
   in the reply. It is not recorded as decided.
   Gate: review rule "design record" for a wish that reached the record; the reply itself is a
   `judgment step`.
5. Small defaults that follow from "in the spirit of C#" are not questions. State them as
   assumptions in one line and move on; a real fork is a question. `judgment step`

## 2. Record

1. What was decided goes into `kurz-design.md` as a plain rule with its reason, its cost and what it
   stands against, in the section it belongs to, with no word of the answer and no date. That it was
   decided: `judgment step`.
2. What was proposed and nobody decided is marked *(assumed)*, with a few words on why it is
   only assumed. Gate: review rule "design record".
3. What nobody answered goes under "Open" in the same change, not only into chat. An answered
   question leaves "Open" in the same change. Gate: review rule "design record", for what the
   diff shows; reading the untouched part of "Open" is a `judgment step`.
4. What an ambiguous answer leaves open is recorded as *(assumed)*, with the reading that was taken,
   and the reading is asked about by its rule's id in the next round. `judgment step`
5. Before writing, walk `knowledge/diagram-design-change-playbook.md`: status of every statement,
   guarantees with mechanism and cost, samples read against the rules beside them, numbers from
   their source. Each of its nodes names its own gate.
6. Future plans are not design. What gets built when stays out of the record, the pull request,
   the branch name and the commit message. HAZARD (#2).
7. Then the reference, in the same pull request: each rule the round answered gets its new status
   and the section it cites; a rule that became `decided` gets its cases (a `.kz` file under
   `corpus/`, a `Case:` line under the rule, then `py -3 tools/lint_reference.py --sync`), and a
   new compile error gets its row in `reference/12-errors.md`. A `proposed` rule that the
   round did not decide stays `proposed` until the record says it, as *(assumed)* or decided.
   Gate: `reference` for the shape; that a rule says no more than its section is review rule
   "reference".

## 3. Land

1. The record takes the walk in the skill `change-walk`: branch, gates, Draft, review, merge with
   the tool. One round is one pull request. Gate: the ruleset for the pull request; one round per
   pull request is a `judgment step`; a merge by the button instead of the tool: HAZARD (#14).
2. The description names every item recorded as decided, each with its reason, and every item marked
   *(assumed)*, and says of none who decided it or when. Gate: review rule "design record" for an
   item the description does not name; `pr-title` for the shapes that tell of an answer.
3. The next round's questions can be asked while that pull request is in review.
   `judgment step`
