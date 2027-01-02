---
name: design-before-build
description: Postmortem of 2026-10-01 - a v0 compiler was written before the design held the choices it needed. What stays of it: a design choice the record does not hold is a question before it is a line of code. The tree gate's allowlist was widened (pull request K29) by compiler/, for the compiler's .cs, .csproj, .sln, .props, .targets, .json, .md and .editorconfig files outside bin/, obj/ and dot-directories, and nothing else; compiler code hidden under tools/ is left to the review
metadata:
  type: feedback
---

On 2026-10-01 a v0 compiler was written before the design held the choices it needed. Each pick it made on its own
was void, and the prototype was never committed (`kurz-design.md`, section "Prototype").

**Why:** a compiler fixes hundreds of decisions as a side effect of being written. Built before the design, it turns
guesses into the starting point that every later choice then has to argue against.

**How to apply:** until the design rounds were held the tree held the design
record, the reference, the corpus, the knowledge store, the quality tools and the repository's own
readme, licence, git, session and skill files, and nothing else; pull request K29 widened the allowlist by
`compiler/`, where it admits `.cs`, `.csproj`, `.sln`, `.props`, `.targets`, `.json`, `.md` and
`.editorconfig` files outside `bin/`, `obj/` and dot-directories, and nowhere else. The gate is
`tools/tree_gate.py`, and its allowlist is a rule about paths. It runs in three places, and only the first always holds:

- In CI (`tree`), on every push that starts the workflow. That is after the push has published.
  Three heads start no run at all: one whose head commit carries a workflow-skip literal, a
  pull request with a merge conflict ([a-skipped-job-reports-success](a-skipped-job-reports-success.md)),
  and a push the pull request did not take up
  ([the-pull-request-shows-the-old-head-after-a-push](the-pull-request-shows-the-old-head-after-a-push.md)).
  For the first two only the pending required check holds the merge. For the third the check
  shows the old head's result, and only the merge tool holds it, when it is given the pushed
  commit or the old head is behind `main`; otherwise nothing does (HAZARD #9). In all three the
  pushed paths and strings were read by nothing unless the pre-push hook was on.
- Before a push (`.githooks/pre-push`), in a clone that switched the hook on with
  `git config core.hooksPath .githooks`. Where it is off nothing runs: HAZARD #4.
- At write time (the hook in `.claude/settings.json`), for the Write and Edit tools of an agent
  session. A file written through a shell command, and a hook the harness cut off at its timeout,
  pass it: HAZARD #4.

A path rule cannot see what a file does. A tool under `tools/` that lexes, parses or generates Kurz
passes the tree gate; the review rule "tools" names that shape, and a reviewer is the only check.
What a compiler decides on its own is the same question in a new place: a pick
the record does not hold is a design question first, and the review rule "compiler" names a pick
made in code. Related: [[samples-obey-the-rules-beside-them]].