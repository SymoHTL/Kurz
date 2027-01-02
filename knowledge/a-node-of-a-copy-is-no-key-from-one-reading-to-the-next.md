---
name: a-node-of-a-copy-is-no-key-from-one-reading-to-the-next
description: The checker reads a program with an `attempt` or a block of `on crash` more than once, and each reading makes its own copies of a function that reads its type, of a method of a `data` type, of a pass of a loop over `T.Fields` and of a keyword's template. What one reading finds for a node of a copy is found by no reading after it. Issues K1102 and K1229 were that one defect, met in the template first and fixed for the template alone.
metadata:
  type: feedback
---

`Checker.Check` reads a program again with what the reading before found, the `Reason` of each
`attempt` (U46), and stops where a reading reads what it finds. The `Reason`s were kept by the node of
the `attempt`. The copies of a program's code (`SyntaxCopy`) are made by the reading, so the node of an
`attempt` in one is new each time: no find was ever read, the first guess stood, the two never agreed,
and the program was `not supported` for a `Reason` that grows, where none did.

Issue K1102 found it in the check of a keyword's template, and pull request K1120 kept the copies of the
templates from one reading to the next. Issue K1229 found the same message on 2026-12-30 for a
method of a `data` type and for a generic function that reads its type.

**Why:** a reference to a node is a key as long as the tree lives. It looks right in every test whose
`attempt` stands in the program's own text, since that tree is the parser's and is the same for each
reading.

**How to apply:**

- What has to be found again by another reading is kept by `Expression.Origin`, the node of the text a
  copy comes from, with what tells the copies of it apart: the name of the function it is read in and
  the count of those met there before (`AttemptPlaces`, `PlaceOf`).
- A set of nodes that one checker hands to another, as the `attempt`s whose arms are left out of the
  sets, goes through the same key (`AtPlacesOf`).
- A test of something that is kept between readings has a program for each kind of copy.
  Gate: `CheckerTests.An_attempt_in_a_copy_the_checker_makes_reads_the_reason_the_reading_before_found`.
