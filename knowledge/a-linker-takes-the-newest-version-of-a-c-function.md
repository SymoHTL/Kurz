---
name: a-linker-takes-the-newest-version-of-a-c-function
description: glibc keeps several versions of one function, and a linker binds a name to the newest one the machine that builds has, so a program built on glibc 2.38 or after it with one `%` of two doubles asked for `fmod@GLIBC_2.38` and did not start on an older system; a `.symver` line in the module names the first version, and it does no harm in an object without the call.
metadata:
  type: feedback
---

Found on 2027-01-01 (issue K1458) in the compiler written in Kurz itself, whose folding of `%` was the one thing in it that asked for a glibc after
2.34.

1. **The version comes from the machine that builds, not from the program.** `libm.so.6` of glibc 2.38 and 2.39 holds `fmod` and `fmodf` twice,
   in the first version of the architecture (`GLIBC_2.2.5` on x86-64, `GLIBC_2.17` on 64-bit Arm), whose wrapper holds the error handling of SVID
   (`math/w_fmod_compat.c` of 2.39), and in `GLIBC_2.38`. A link takes the default one, the newest. The loader of an older system then ends the program before its first
   instruction, with `version GLIBC_2.38 not found`. No test on the machine that built it can see that: the program runs there.
2. **The IR names no such function**, since LLVM makes the call of `frem` itself, so no declaration can carry a version. What can is a line of
   the assembler, `module asm ".symver fmod, fmod@GLIBC_2.2.5"`: every reference to the name in that object takes the version. It was tried with clang 23.1.8 and the
   linker of binutils at `-O0` and at `-O2`. On a system with glibc 2.34 a program built so printed its remainder, and the same one without the line ended with the
   loader's words.
3. **An object that holds the line and not the call gains no undefined name by it**, so a module in parts can hold the line in each (`IrParts`, `ir-parts.kz`),
   and has to: the parts are objects of their own, and one without the line binds the newest version again.
4. **A link against names without versions has no place for the line.** A build for another machine (`kurz build --target`) links so, and its program takes at
   its start what the system has as the default.

What a program asks for is read from its file: `objdump -T PROGRAM` names the version beside each function. The other functions of C that the runtime declares, and that LLVM
calls by itself, ask for 2.34 at most on glibc 2.39, `pthread_create` and `__libc_start_main` among them. `CrossBuildTests.OldestC` holds that number, and two tests read it in
programs: one that names every function of C the runtime declares, and one with remainders.
