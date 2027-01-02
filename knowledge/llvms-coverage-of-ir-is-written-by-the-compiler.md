---
name: llvms-coverage-of-ir-is-written-by-the-compiler
description: clang's `-fcoverage-mapping` adds nothing to a module of LLVM IR, so the compiler writes the mapping itself, and four things of it leave no count or a wrong one - a program that counts nothing has no word the continuous mode moves counters by, `LLVM Profile Error: Neither __llvm_profile_counter_bias nor __llvm_profile_bitmap_bias is defined`, and leaves an empty file, the plain mode leaves one for every program that ends by `_exit`, a skipped region that ends at column 1 of a line takes that line out of the report too, and a function no code reaches needs its real hash in its record and its name in `__llvm_coverage_names`; seen on 2026-12-29 with clang 23.1.8 on Linux x86-64.
metadata:
  type: reference
---

Seen on 2026-12-29, while building `kurz test --coverage` (Y26, issue K833), whose compiler hands clang a
module of LLVM IR. `-fprofile-instr-generate` lowers calls of `llvm.instrprof.increment` in such a module and
links the profile runtime of compiler-rt. `-fcoverage-mapping` is an option of clang's C front end and adds
nothing to it ([a-front-end-option-of-clang-does-not-reach-ir.md](a-front-end-option-of-clang-does-not-reach-ir.md)),
so `Coverage` in `compiler/Kurz.Compiler/Emit/Coverage.cs` writes the records LLVM's "Code Coverage Mapping
Format" describes.

- **The plain mode loses every count of a program that ends by `_exit`**, as each Kurz program does, and of one
  that a signal ends: the runtime writes its file from `atexit`, and the file stays empty. The continuous mode, `%c` in
  `LLVM_PROFILE_FILE` with `-mllvm -runtime-counter-relocation` where the IR is compiled, maps the
  file at the start, and the counts were in it after `_exit`, `SIGKILL` and a crash.
- **A program that counts nothing has no continuous mode.** LLVM defines the word the mode moves the counters
  by, `__llvm_profile_counter_bias`, in a module with a counter alone. A test that called no function of the
  program ended with `LLVM Profile Error: Neither __llvm_profile_counter_bias nor __llvm_profile_bitmap_bias is
  defined` on standard error and an empty file. The start of each test program has a counter of its
  own since, in no record and so in no report.
- **A skipped region covers whole lines only with the columns 0 and 0.** One that ran from column 1 of a blank
  line to column 1 of the line after it took that line, a `}`, out of the count too: `llvm-cov` counts a line that
  no region starts on by what covers its start. LLVM reads the columns 0 and 0 as the whole of the lines named.
- **A function that no code reaches** is in the report only with its record and with its name in
  `@__llvm_coverage_names`, since LLVM leaves the name of a function without a counter out of the program. `llvm-cov` takes
  the first record of a name, so the record holds the hash its counters have in another program of the same run.
- **The name a function counts under stands in every module that counts for it.** LLVM reads the text of
  `@__profn_<n>` where it lowers the count, and a module that declares the name, `external`, ended clang with a signal in
  the pass `instrprof`. The copies of a generic function count under one name, and in a build in parts (section 2 of the
  design record) they can stand in several. `kurz test --coverage kurzdb` ended so in five of its six parts, found on 2026-12-31
  (issue K1358).

Gate: `compiler-tests` (`CoverageTests`: a test that calls nothing, a test that its bound ends and one that
ends its process, the line after a blank one, the functions no test calls, a program in parts; `IrPartsTests` for the
name in each part).
