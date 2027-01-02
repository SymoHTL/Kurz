---
name: a-look-ahead-over-tokens-knows-the-signs-it-lists
description: The compiler written in Kurz decides some things from the tokens before it parses them. When `+=` came, the parser read it everywhere, and three such places still listed the signs of before, so that right programs were `reserved-word` or `syntax`
metadata:
  type: feedback
---

The compiler written in Kurz asks a few questions of the tokens alone, before it parses: whether a keyword's word starts a use where a
value stands (`UseStarts`), whether the last line of a template is its value (`IsExpression`), whether a line assigns a name slot
(`AssignsAfter`), whether `m * F(1)` is the head of a function (`MultipliesCall`). Each holds a list of signs. Pull request K1419 added
`+=` and its kin (M12) to the lexer, the parser and the tests of each statement. The lists were not among what a statement's test
reaches: `x += limit`, with `limit` a keyword, was "`limit` cannot be a name", and a template that ends in `c.N += 2` was `syntax`.
`&`, `|`, `<<` and a comparison had been missing from the first list since it was written, and no test named them.

**Why:** a sign that a list lacks gives no crash and no wrong code. It gives an error on a right program, which reads as the
program's fault.

**How to apply:** a change that adds a sign or an operator asks each of these lists, `grep -n 'Has(\[' compiler/kz/*.kz` and
`grep -n '"=")' compiler/kz/*.kz`, and uses `IsWrite` where a `=` and a `+=` mean the same. Then it asks both compilers about a sheet of
every operator times every place a value may stand in, a keyword's use on each side among them. One such sheet of 50
programs gave 24 to which the two compilers said something different.

Gate: the test "a use stands as a value behind every operator, and behind `+=` and its kin" in `compiler/kz/tests-keywords.kz`, which
names each operator. HAZARD for a sign that is added (no gate: nothing compares the lists with the lexer's signs).
