---
name: a-large-function-on-a-recursive-path-costs-its-whole-frame-at-each-level
description: The compiler written in Kurz read 64 keywords inside one another with 4240 KiB of stack, most of it the frames of functions whose other branches needed it, and overflowed the 1 MiB main stack of Windows while every Linux run passed on 8 MiB (run 51746056765, pull request 957); the functions on the path were split from the branches off it, and the Linux suite checks the corpus under a limit of 832 KiB, since the same code takes more on Windows: under a limit of 1 MiB a build that needed 1004 KiB passed on Linux and overflowed there (run 51923468076, pull request 974)
metadata:
  type: feedback
---

A test build gives a function one frame that holds every local of every branch, so a function that reads
twenty kinds of statement takes the room of all twenty at each level of a recursion that goes through one
of them. In the compiler written in Kurz a use of a keyword nests through nine functions, and
`ParseStatement`, `FillKeyword` and `TemplateStatement` alone took 19 KB of the 28 KB the nine take
together. A use passes through them more than once: J8 lets 64 uses stand inside one another, and
`corpus/keywords/depth-chain.kz`, which holds 64, needed 4240 KiB of stack, 66 KiB a use (2026-12-25, on
Linux x86-64, as every size here).

Linux gives the main thread 8 MiB where `ulimit -s` has its usual value, and Windows 1 MiB, the linker's
default reserve. The `gates` job and every local run passed, and the job `compiler-windows` of pull
request 957 ended the check with the exit code -1073741571, Windows' stack overflow (run 51746056765).

What answered it: the function on the path keeps the test that picks the branch and the call that
recurses, and what the other branches need moves into functions of their own, `OtherStatement`,
`LastStatement`, `MatchUse`, `UseTokens`, `KeepSet`, `EmptySlots` and `TemplateCursor`. The case then needs 791 KiB. The frames were read
from `objdump -d`, a function's pushes and what it takes off the stack pointer, and the need by halving
`ulimit -s`.

What finds it on Linux: `SelfHostTests` runs the check of the corpus under `ulimit -s 832` on x86-64. The
limit was 1024 at first, the size of Windows' stack, and before the split it failed this one case of the
corpus and no other. It was too wide: with pull request 974 the case needed 1004 KiB, passed on Linux and
overflowed on Windows (run 51923468076, 2026-12-26), where the same code takes more. A build that needed
836 KiB on Linux had passed there. How much Windows takes was not measured.

`ParseStatement` was still the largest frame on the path, 4888 bytes: it held the token it looked at and a
result for each of its four returns. With the two tests in functions of their own and one call that fills
a use it takes 2328, and the case needs 764 KiB.

What was open on 2026-12-25: a program that nests another construct as deep, 64 `if` statements or 64
pairs of parentheses, overflows 1 MiB (issue 958).
