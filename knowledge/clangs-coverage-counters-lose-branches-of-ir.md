---
name: clangs-coverage-counters-lose-branches-of-ir
description: clang's SanitizerCoverage works on a module of LLVM IR, and four things take its counters or its comparisons away or slow the search without a word - LLVM folds two conditions into one before the pass, `trace-cmp` misses comparisons in a build without optimisation too, a counted function inlined into a `nosanitize_coverage` one loses its counters, and a file written for each input through the pool of blocking calls costs five sixths of the search; seen on 2026-12-29 with clang 23.1.8 on Linux x86-64.
metadata:
  type: reference
---

Seen on 2026-12-29, while building `kurz test --fuzz` (Y26, issue K833), whose compiler hands clang a module of LLVM IR
with `-fsanitize-coverage=inline-8bit-counters`. Unlike `-fcoverage-mapping`
([llvms-coverage-of-ir-is-written-by-the-compiler.md](llvms-coverage-of-ir-is-written-by-the-compiler.md)) it is a pass
over the IR, so it reaches such a module. The flag belongs to the compile alone: at the link it pulls in the runtime of
UBSan, and `-fno-sanitize-link-runtime` keeps that out.

- **An optimised build folds conditions before the pass counts them.** `p.X > 5000 && p.X < 5010` becomes one subtraction and
  one comparison with 8 under `-O2`, so no counter tells an input that passes the first condition from one that passes none, and
  clang's calls at comparisons (`trace-cmp`) see the 8 and not the two numbers of the source. A function with the attribute
  `optforfuzzing`, which clang itself gives under `-fsanitize=fuzzer`, keeps each condition a branch
  (`IrFunction.Counts`), and the numbers come from a table the compiler writes from the source.
- **`trace-cmp` misses comparisons at `-O0` too.** A literal widened by an instruction, `zext i8 75 to i32`, is no constant
  for it, since nothing folds it there, and the comparison that closes a loop gets no call: `while i < n` tells the search
  nothing of `n`. That is the second reason for the table.
- **Inlining moves code out of the count.** The runtime's functions and the entry that calls the test carry
  `nosanitize_coverage`, and clang inlined the test's body into the entry with `--release`, where no edge of it counted: the search
  ran on and found nothing. The entry calls the test with `noinline` in such a build.
- **What the search writes for each input is on its hot path.** The record of the input under way went through the pool of
  threads for blocking calls, a hop to another thread and back, which took most of the time of a search. The write stays on the
  search's own thread (`choiceWritten` in `runtime/common/runtime.kz`).

Gate: `compiler-tests` (`FuzzTests`: the values only a constant leads to, in the test build and with `--release`, and the
functions of the IR that count); the speed is held by no test: `judgment step`.
