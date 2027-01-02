---
name: a-program-without-a-c-runtime-still-calls-one
description: LLVM calls functions of C that no IR declares, memcpy, strlen, fmod and __chkstk among them, so a program linked with no C runtime of its machine names them itself; its own start runs the constructors of a module; and lld ends with the system's signal where it writes a PDB and the section `.idata$7` of a table of imports written by hand is empty.
metadata:
  type: feedback
---

Met on 2026-12-30 with clang 23.1.8 and its `lld`, while `kurz build --target` was built (issue K1256), which links a program for Windows on Linux
with `-nostdlib`, its own start and a table of imports written as assembly. Six things to know:

1. **LLVM calls C by itself.** A copy of a large value is `memcpy`, `memmove` or `memset`, a chain of compares `memcmp` (on Linux `bcmp`), a loop that counts the bytes of a text
   to its zero is `strlen`, and one that counts words of 16 bits is `wcslen`. The two last came only in a release build, where the loop pass runs: the test build linked, the release build
   ended in `undefined symbol: strlen`. `frem` is `fmod` or `fmodf`; `llvm.fma`, `llvm.rint` and `llvm.trunc` are `fma`, `rint` and `trunc` on a CPU of the baseline of x86-64, which has no instruction for
   them. A function on Windows with a frame larger than a page calls `__chkstk`. On Windows `ntdll.dll` has the copies, the counts and `__chkstk`, and `ucrtbase.dll` the mathematics.
2. **The start of C runs the constructors of a module** (`@llvm.global_ctors`), on Windows the functions between the sections `.CRT$XCA` and `.CRT$XCZ`. A start of one's own that calls
   `main` alone leaves them out with no error: the compiler written in Kurz asks for the sets of a CPU in one, and the question would never be put. On Linux `__libc_start_main` runs them.
3. **A table of imports needs all of an import library's sections.** With the name of the library in `.idata$6` and nothing in `.idata$7`, a link without a PDB was right and one with
   a PDB ended `lld-link` with a segmentation fault in `createPDB`. The name in `.idata$7`, where an import library has it, is right in both.
4. **A shared library that holds names alone is enough to link against on Linux**, `clang -shared -nostdlib -Wl,-soname,libc.so.6` over empty functions, but the program needs one for each file it takes a
   function from: `lld` writes a `NEEDED` line for a library it links and no other.

5. **What clang calls depends on the machine that builds.** For 64-bit Arm, clang turns each atomic into a call of a helper of `libgcc.a` (`__aarch64_swp4_acq`) where it finds a GCC for that machine of 9.3.1
   or newer, and leaves it an instruction where it finds none. The link passed on x86-64 Linux, and on an Arm machine it ended in `undefined symbol: __aarch64_ldclr4_acq_rel` (job `compiler-arm`,
   2026-12-30). `-mno-outline-atomics` gives the instructions on both. On x86-64 Linux the package `libgcc-13-dev-arm64-cross` shows the same failure.
6. **The linker clang names can be another release's.** `clang -print-prog-name=ld.lld` looks beside clang and then on the path, so a clang 23 without its own `lld` answers with the
   distribution's `/usr/bin/ld.lld` of an older one, a whole path that is there. The first form of the check asked no more than that. The linker is asked for its `--version`, `LLD 23.1.8`, which a distribution writes its name in
   front of (`CrossBuildTests.A_linker_of_another_release_is_refused_as_a_missing_one`, and `Stage_1_runtime_ir_refuses_a_command_line_and_sources_it_cannot_take` for the compiler written in Kurz).

What it means for a change: a link for another machine is tried in a release build, and with line tables, not in a test build alone; and an operation an emitter gains is asked for the function LLVM makes of
it on the baseline CPU.
