---
name: a-helper-of-several-callers-stays-a-call
description: LLVM takes a bonus of 15000 off the cost of the sole call of a function of local linkage, against the threshold of 225 it takes at -O2, the level of `kurz build --release`, so such a function goes into its one caller at nearly any size, and a helper that holds that call grows past the threshold and stays a call at each of its several callers; a cheap case at its top saves no call, and is tested at the call site instead (measured 2026-11-01, clang 23.1.4)
metadata:
  type: reference
---

## What happened

A change of `UnicodeCase` (X3) gave the final sigma a helper of its own, `CaseOf`, which three walks
call: the one that looks for the first code point that changes, the one that writes, and
`CaseWalk`. `CaseOf` held the one call of `CaseMapped`, which tested the ASCII letters first and
went on to two binary searches. In one run, a release build of a program that lowers a text of
ASCII alone, 1.3 million bytes 50 times, took 115 ms with the change and 136 ms with the compiler
before it, the best of five each in the dev image, whose `kurz --version --verbose` names clang
23.1.4 at `/usr/bin/clang-23`.

`nm` of the executable listed `std.CaseOf` as a function of its own and no `CaseMapped`, whose one
caller is `CaseOf`, so its body was in `CaseOf`; `objdump -d` counted three calls of `CaseOf`. Every
code point, ASCII too, was a call with its two out-parameters in memory. LLVM's inliner takes
`LastCallToStaticBonus` off the cost of a call where `isSoleCallToLocalFunction` holds, a callee of
local linkage with one live use (`llvm/lib/Analysis/InlineCost.cpp`), 15000 by default
(`getInliningLastCallToStaticBonus` in `llvm/include/llvm/Analysis/TargetTransformInfoImpl.h`),
against the `inline-threshold` of 225 that LLVM takes at `-O2` (`getInlineParamsFromOptLevel`), the
level `kurz build --release` passes to clang (`Clang.cs`); all three read on LLVM's main branch on
2026-11-01. The emitter writes every function `internal` (`Emitter.cs`). `CaseOf`, with three callers and no bonus, stayed
over the threshold.

## What to do

- A cheap case is tested at the call site, before the call. The walks test `c < 128` and take
  `CaseAscii`, and `c < 256` and take `CaseLatin`, each small enough to be inlined at every caller,
  and call `CaseOf` only above Latin-1, as Rust's `conversions::to_lower` and `to_upper` map Latin-1
  without their table (`library/core/src/unicode/unicode_data.rs` on Rust's master branch, read
  2026-11-01, and again on 2026-11-02 for the comment of `CaseMapped`). With both tests at the call site, as the change was merged, the program took 75 ms
  against 126 ms before the change in the run of pull request K149's description (2026-11-01, whose
  gates ran on its head 8b39cf8; the best of five at a load average of about 4.5 on 6 CPUs).
- A function of two callers stays a call as well, so a parameter that each caller passes as a
  constant is a value inside it. `UnicodeCase` is called by `ToLower` with `upper` false and by
  `ToUpper` with it true: in a program that calls both, `nm` listed `std.UnicodeCase` and the walks
  tested `upper` at every byte, and the lowering of a Cyrillic text took 122 ms, against 95 ms once
  the walks read the direction from values set before them, the first letter it changes and the
  code point of the final sigma (issue 21, item 6, 2026-11-01). Measure such a function in a program
  that calls it from every caller, not in one that calls it once.
- A function that `double.Parse` and `float.Parse` both call stays a call in a program that reads both
  types, and the parameter that tells the types apart is a value in it: in such a program `Nearest`,
  `Lemire` and `ScanFloating` stayed calls, `Lemire` set its seven numbers of the type from `single` at
  each call, so that its shifts and masks took values where a copy for one type has them written in,
  `Nearest` passed `single` on to `Lemire` and `Slow`, and `ScanFloating` gave its seven results through
  memory, and the `float` row of 17 digits of the bench of issue 21 took 83.44 ms against Rust's 58.63. With the
  float's own `NearestFloat`, `LemireFloat` and `ScanFloatingFloat`, as Rust's generic
  `dec2flt::<f32>` is a copy of its own, it took 70.43 ms, and a program that reads one type alone took
  what it took before (issue K694, whose result was given at 23:05:28 UTC on 2026-12-02,
  so that the bench ran on that day or before it; the best of nine at a load average of 4 to 20 on 20 CPUs,
  clang 23.1.6). A copy of a function's text is held to the first by a test
  (`ParseTests.The_scan_of_a_float_is_the_scan_of_a_double_under_its_own_name`).
- A short path that its callers are to hold needs a long path that stays a call. `Copy` of `std/` takes up
  to 16 bytes with a few words and gives more to `CopyLong` (issue K1343). LLVM put `CopyLong` into `Copy`, its
  one caller, so that `Copy` was too big for its own callers and a copy of three bytes was a call as well: joining
  20,000 texts of 3 to 10 letters took 4.83 ns a text, against 2.40 with `CopyLong` marked `noinline`
  (`Emitter.OutOfLine`, and `Inlinings` in `compiler/kz/runtime-text.kz`). The other way out, a long path made
  small enough to go into every caller too, was the slower one: splitting such a text took 9.96 ns a piece against
  9.57 and trimming one 10.93 against 10.13 (the least of eight runs in turn, one thread, 2026-12-31). The test is
  `ListTests.A_copy_of_up_to_16_bytes_stands_in_its_callers_and_one_of_more_is_a_call`, which reads the optimised IR.
- A value read before a loop is not always faster inside it: the loop that changes 16 bytes of ASCII
  at a time stayed one vector of 16 bytes with `CaseAscii(b, upper)` and became 16 bytes one at a
  time with a bound read before the loop, 5.7 against 25.7 ms on a text of ASCII alone. Count the
  vector instructions of the function in `objdump -d` (`grep -c xmm`) before and after.
- What stayed a call, in an executable of `kurz build --release`: `nm <executable> | grep <name>`
  lists a function the optimiser kept, and
  `objdump -d --no-show-raw-insn <executable> | grep -c "call.*<name>"` counts its calls. A function
  inlined at every caller has no symbol.
