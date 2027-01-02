---
name: a-helper-of-the-library-is-written-for-every-processor
description: The compiler written in Kurz emits a statement under a test of an x86 class on 64-bit Arm as code that never runs, and with it every function it calls, where the C# emitter leaves both out; the ciphers of `std/std.kz`, the first helpers with instructions outside the runtime's object, were refused on Arm alone, seen on `compiler-arm` (pull request K1112, 2026-12-28); the runtime text of another processor shows it on the machine at hand
metadata:
  type: reference
---

## What happened

`GcmProduct` calls `GcmAddedInstructions`, which holds the instructions in a `raw` block, from a
statement under a test of `X86.Aes`, `X86.Pclmulqdq` and `X86.Ssse3`. On 64-bit Arm that test is
`false`. The C# emitter leaves the statement out (`EmitStatement` in `Emitter.cs`), so nothing asks
for the helper. The compiler written in Kurz writes the statement behind a branch that is never
taken, and then the helper, where it met an instruction outside every test and said
`std/std.kz:8039: not supported`.

The digests have such a helper too, `Sha256Instructions`, and never showed this: they stand in the
runtime's object, and the runtime's text is written with the library's own allowance. Every test on
x86-64 was green, and on `compiler-arm` two failed: the one that holds the cases to their verdicts,
and the one that compares the stages, by its floor.

## What to do

- In the library, an instruction of a class the target cannot have is a value that nobody reads
  (`Picked` in `compiler/kz/intrinsics.kz`), and in a program's file it is refused. The C# emitter
  still refuses a helper of the library that something else than a guarded statement reaches on
  Arm, so a missing test is found there.
- A change of `std/` or of `compiler/kz/` that has instructions is held to the other processor
  without one: `runtime-ir` of the compiler written in Kurz writes the runtime for the system that
  its clang names, so a script named `clang-23` that calls the clang with
  `--target=aarch64-unknown-linux-gnu`, first in `PATH`, gives the runtime for Arm. `check` and
  `ir` with that `--runtime` then say for the corpus what they say on Arm. Running the programs
  needs the machine.

The gate is `compiler-arm`, and on every system the compiler's own test "a class the target cannot
have, in a function of the library that only a guarded call reaches, is code that never runs", with
a class of `Arm`, which x86-64 cannot have.

## A helper that has the instructions of both

Since issues K1072 and K1322 the ciphers and SHA-256 are one text over small steps, each with the
instruction of 64-bit Arm and that of x86-64 (`WordsAdded`, `AesRound`), and since issues K1329 and
1331 so are the folding of CRC-32 and the searches (`LanesMask`, `AnyLane`). Three things hold for such a
step:

- A test of two sets joined by `||`, `X86.Aes.IsSupported || Arm.Aes.IsSupported`, guards neither,
  so a caller has one guarded statement for each processor.
- A test of the suite turns a guard of `std/` into `false` to run the way without the instructions.
  A call that this guard alone allowed is then `intrinsic-unguarded`, and the runtime does not
  build. So the instructions stand in `raw`, with the guard inside it, and a test edits the guards of
  the processor it runs on alone: with those of the other one gone, the emitter meets an
  instruction the target does not have. `GcmTests` and `HashTests` hold both, on each processor.
- The guard inside a step is `Arm.AdvSimd.IsSupported`, which holds on every 64-bit Arm machine and is
  a constant of the build, whatever set the step's instruction is of. Two steps of SHA-256 had
  `Arm.Sha256.IsSupported` there: once the callers' guards were `false`, nothing decided the step's, and
  the emitter met the instructions of x86-64 after it. `compiler-arm` was red by it on 2026-12-31 (run 52913074722), and no build on x86-64.
