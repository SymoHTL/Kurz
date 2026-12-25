---
name: a-large-function-on-a-recursive-path-costs-its-whole-frame-at-each-level
description: The compiler written in Kurz read 64 keywords inside one another with 28 KB of stack a level, most of it the frames of functions whose other branches needed it, and overflowed the 1 MiB main stack of Windows while every Linux run passed on 8 MiB (run 51746056765, pull request 957); the functions on the path were split from the branches off it, and the Linux suite checks the corpus under a limit of 1 MiB
metadata:
  type: feedback
---

A test build gives a function one frame that holds every local of every branch, so a function that reads
twenty kinds of statement takes the room of all twenty at each level of a recursion that goes through one
of them. In the compiler written in Kurz a use of a keyword nests through nine functions, and
`ParseStatement`, `FillKeyword` and `TemplateStatement` alone took 19 KB of the 28 KB of a level. J8 lets
64 uses stand inside one another, so `corpus/keywords/depth-chain.kz` needed 4240 KiB of stack.

Linux gives the main thread 8 MiB where `ulimit -s` has its usual value, and Windows 1 MiB, the linker's
default reserve. The `gates` job and every local run passed, and the job `compiler-windows` of pull
request 957 ended the check with the exit code -1073741571, Windows' stack overflow (run 51746056765).

What answered it: the function on the path keeps the test that picks the branch and the call that
recurses, and what the other branches need moves into functions of their own, `OtherStatement`,
`LastStatement`, `MatchUse`, `UseTokens`, `KeepSet` and `EmptySlots`. The case then needs 791 KiB. The frames were read
from `objdump -d`, a function's pushes and what it takes off the stack pointer, and the need by halving
`ulimit -s`.

What finds it on Linux: `SelfHostTests` runs the check of the corpus under `ulimit -s 1024` on x86-64.
Before the split that limit failed this one case of the corpus and no other.

What stays open: a program that nests deeper than the corpus does, 64 `if` statements among them, still
overflows 1 MiB (issue 958).
