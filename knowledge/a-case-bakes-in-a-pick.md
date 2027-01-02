---
name: a-case-bakes-in-a-pick
description: Writing the first conformance cases (2026-10-02) needed rules the design record did not state then and met forks it did not decide; a runnable case fixes a spelling and a meaning, so the reference marks such rules proposed or open and the lint refuses a case on an open rule
metadata:
  type: feedback
---

The design record was written as decisions with illustrative samples. When the sequential core
was written down rule by rule on 2026-10-02, with one small program per rule, the cases needed
more than the record held. 33 of the first 121 rules were things the record did not state then: that
`print` exists, that a block body ends with `return`, where a variable is visible, what "used"
means for the unused-variable error, that `match` has to list every case. 24 more were forks the
record left open or contradicted itself on: two samples used `;` although section 8 says there
are no semicolons, one sample wrote a `weak` type with `?` and without, a range was written
`0..150` and nothing said whether the end is included.

Each batch of decisions met new forks once its cases were written: seven at first (how a set of flags is
written, which overload a call picks, how a class with a primary constructor inherits), then nine, then four,
then none, until a review found fifteen more. It repeats with every batch of cases until the forks run out, and
each fork is narrower than the decision it came from: once a class names the fields that count, the fork is how
it names them.

**Why:** a case is concrete. `for x in xs { }` in a file that "must print 4 and 5" decides the
spelling of the loop, the scope of `x` and the order of iteration, whether anybody chose them or
not. Once sixty cases use it, it is the language. The v0 compiler failed the same way
([[design-before-build]]): picks made by writing code instead of by asking.

**How to apply:**

- A rule the record does not carry is never `decided` in the reference. It is `proposed` when
  cases need it to stand on, and it says so in its text; it is `open` when it is a real fork,
  with its options and a lean.
- No case on an open rule. `tools/lint_reference.py` (gate `reference`) refuses one, and refuses
  a case that names an open rule in its header.
- Where a case would need an open rule, write the case around it and say so in the rule. While L4 (statements
  over several lines) and the spelling of `weak` were open forks, the corpus put one statement per line and wrote
  `weak T?` for that reason; once L4 was decided it took continuation lines and `"""` blocks.
- A design round asks about `proposed` and `open` rules by id. What a decision does not name stays *(assumed)*: of a
  batch, only the rules that were named are decided.
- A decision holds what it states and nothing next to it. One that gives the language `"""` blocks does not say
  whether `{` interpolates inside. The rule becomes `decided` for the part that is stated, its case is written
  around the rest, and the rest is a new `open` rule.
- A decision by reference to another language holds for what carries over. Where that language leans on something
  this one does not have, the part becomes an `open` rule with its options. C# keeps a null check on `user.Email`
  valid across a call that can assign the field: built with the .NET SDK 10.0.204 on 2026-10-08, a use of the field
  after a call that sets it to null got no warning, and an unchecked use got CS8602. Its analysis can afford that
  because it only warns; here an unchecked use is an error, so that part became a rule of its own, N9. Such a path stays
  narrowed only up to the next call and the next assignment, and an assignment of a value whose type has no
  `null` narrows it again, for a path with no `weak` reference in it (the record, section 4; the reference's N9; the `weak` exception).
- The cases for a decision are written around the forks they meet, as the first ones were. A new fork is a
  question for the next round, not a pick to fold into this one.
- When writing a sample for the record, expect the same thing: a sample decides more than the
  sentence next to it ([[samples-obey-the-rules-beside-them]]).
