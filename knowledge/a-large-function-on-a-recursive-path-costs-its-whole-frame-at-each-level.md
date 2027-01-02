---
name: a-large-function-on-a-recursive-path-costs-its-whole-frame-at-each-level
description: The compiler written in Kurz read 64 keywords inside one another with 4240 KiB of stack, most of it the frames of functions whose other branches needed it, and overflowed the 1 MiB main stack of Windows while every Linux run passed on 8 MiB (run 51746056765, pull request K957); the functions on the path were split from the branches off it, and the Linux suite checked the corpus under a limit of 832 KiB, since the same code takes more on Windows: under a limit of 1 MiB a build that needed 1004 KiB passed on Linux and overflowed there (run 51923468076, pull request K974); since 2026-12-31 the compiler works on a stack of 64 MiB of its own, in an actor with the clause `stack`, as `rustc` does on a thread it sizes itself, and the suite has it check 500 of a construct inside one another under a main stack of 832 KiB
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
corpus and no other. It was too wide: with pull request K974 the case needed 1004 KiB, passed on Linux and
overflowed on Windows (run 51923468076, 2026-12-26), where the same code takes more. A build that needed
836 KiB on Linux, `main` at 29a9496af, had passed there that day (run 51918011643). How much Windows takes
was not measured.

`ParseStatement` was still the largest frame on the path, 4888 bytes: it held the token it looked at and a
result for each of its four returns. With the two tests in functions of their own and one call that fills
a use it took 2328, and the case needed 764 KiB, measured on 2026-12-26 with pull request K976.

On 2026-12-28 the compiler that stage 1 built from its own source overflowed on Windows while it wrote the runtime's text (run
52271211928): that took 1250 KiB on Linux, and 900 KiB with stage 1, since stage 1 gives a function a larger frame than the C#
compiler gives it. Two paths held it: seventeen bit operations inside one another in the hash functions, 40 KB a level through
`Evaluate`, `EmitBinary` and `EmitBits`, and nine blocks inside one another, 80 KB a level, 67 KB of them the frame of the function that
read every statement but a use of a keyword. The operands are now read by functions that do no work of the operator, and a statement that
holds a block is read by `NestedStatement`, off the function with the large frame, `PlainStatement`. The writing of the runtime runs under
`ulimit -s 832` too.

A frame of more than some pages is taken in a loop, `mov %rsp,%r11`, `sub $0x10000,%r11` and a page at a time up to it, and the last piece
by a `sub` of the stack pointer. Who adds up the subtractions from the stack pointer alone reads 6120 bytes for such a frame of 67560, and
looks for the rest of the stack in the wrong place: a sum of the frames far under the need that `ulimit -s` shows says that a frame was
misread.

A test block has less stack than the program it tests: it runs in an actor, so on 2 MiB, whatever `ulimit -s` says, and in a build
without optimisation. On 2026-12-30 the test of 40 calls inside one another (issue K1159) overflowed there: the parser took 44 KiB for a
level of `W(W(...))`, 17 of them `ParseAtom`, and 73 for a level of `(a.Maybe(...) ?? 1)`, which goes through the whole chain twice. The
test's programs now stand in an actor with `stack 16mb`. `clang -fstack-usage` on the module's IR gives each function's frame, with
nothing to read out of a disassembly.

On 2026-12-31 stage 1 overflowed on Windows while it read its own source (run 52864344012, pull request K1307, two tests). The depth was in
the source it read: a chain of `else if` is one `if` in the `else` of the one before it, so that each arm of the chain is a level, seven
functions of stage 1 deep (`Scoped`, `EmitBlock`, `Statements`, `StatementsFrom`, `EmitStatement`, `StatementAlone` and `EmitIf`).
`ParseProgram` in `compiler/kz/parser.kz` had such a chain of 25 `else if`, one more than before that change, and the next longest in the
sources has 13. The read took 950 KiB on Linux with 24 of them, `main` at 3e1ddae88, and passed on Windows, and with 25 and somewhat
larger frames it overflowed there. The arms for the types, and those for functions and statements, now stand in functions of their own,
`ParseTyped` and `ParseCode`, and the read takes 664 KiB; both numbers are of a compiler that stage 1 built from its own source. The test
`Stage_1_reads_its_own_source_whole` and the compare of the stages run under `ulimit -s 832` too: they had run on 8 MiB, where no Linux
run could show it.

On 2026-12-31 the same was done for `if`. 64 of them inside one another needed 1841 KiB, 64 in each other's `else` the same and a chain of 64
`else if` 1835, since the emitter alone kept 27 KB a level. Three moves took them to 812, 812 and 793 KiB: a function
on the path hands each statement that holds none to one of its own (`LeafStatement`); what an `if` needs again behind its blocks stands in an
instance on the heap, one word of the frame for all of it (`IfWays`); and the parser reads a chain in a loop and an `if` straight from the
block it stands in, off the functions that tell the statements apart (`ParseIf`, `ParseBlockBody`). A test held the three under
`ulimit -s 832` until the compiler's work left that stack.

What was open then (issue K958), in KiB for 64 inside one another: `raw` 1198, `while` 1497, `for` 2368, `match` 2669, sums in parentheses 3210
and calls 3552. A program that nests one of them as deep overflows 1 MiB.

The same day the compiler's work left the main stack. Its source could hold actors by then, so the command runs in one with `stack 64mb`
(`CompilerRun` in `compiler/kz/main.kz`), as `rustc` runs its work on a thread whose stack it sizes itself, and the two actors that read a case
file and a sample of documentation have the clause too: with their 2 MiB they overflowed on 256 calls inside one another. Each construct of the list
checks 1000 levels deep under `ulimit -s 832`. A system gives such a stack its pages as they are touched, so that the time and the memory for the
compiler's own source stayed as they were. Two things to know of the way: a call to an actor ends after 5 seconds where nothing gives it another bound
(U36), so that the first build ended a check of six seconds with `call-timeout`, and the message carries `within 87600h`; and what was done to the
frames before keeps its worth in a test block, which runs on 2 MiB.

An error that a function hands on costs the whole result of the function in its frame, once for each call that can fail (issue K1439). The
reader of the numbered form (H15) makes a `data` value from one call for each field, and with `T | BinaryError | Invalid` as the result of
each function its frame for a type of 14 fields was 35 kB, built by the C# compiler without `--release`. An actor's 2 MiB held 88 levels of
the form on 2027-01-01, where it allows 128 and counts a list as a level too, so that not each of them is such a frame. Since pull request K1478 the functions inside
hand on a kind and a place, `BinaryStop`, and the error of the public call is made once at the outside: 10 kB, and a release build read the same
value in 0.86 µs in place of 0.97, on the same day and the same x86-64 server.
