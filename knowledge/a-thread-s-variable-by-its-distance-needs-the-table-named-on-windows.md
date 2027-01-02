---
name: a-thread-s-variable-by-its-distance-needs-the-table-named-on-windows
description: A variable written as `thread_local(localexec)` is reached by its distance from the thread's own storage; on Windows no code names `_tls_index` then, so the linker leaves the program's table of thread storage out and the program ends at its first read; and a program built in parts has to declare the variable with the same model in the others.
metadata:
  type: feedback
---

Since issue K1054 both compilers write a variable of a thread as `thread_local(localexec)`, one instruction from the thread's own storage
where LLVM otherwise writes the form of a shared library. Two things that held with the plain word did not hold with the model, and each was
found by a run of the whole suite in CI on 2026-12-30, after both compilers, the corpus and the verdicts were right on one Linux machine:

- **On Windows the table of the thread's storage left the program.** The system gives a thread its storage from the table the program's header
  names (`IMAGE_TLS_DIRECTORY`). Microsoft's C library holds the table in the object that defines `_tls_index`, and a linker takes an object of a
  library only where something names it. Code of the plain form reads `_tls_index`; code of the model reads the first entry of the
  thread's array and names nothing. So the header had no table, the array was null, and every program ended at its first read with the exit code
  -1073741819. A build for Windows links with `/include:_tls_used` (`Clang.ThreadTable`, `runtime-ir` of stage 1).
  A program linked with mingw-w64 does not show the fault: its start code `crt2.o` names `__dyn_tls_init_callback`, which stands in the
  object of `libmingw32.a` that defines `_tls_used` (read with `nm` on 2027-01-02 in version 11.0.1 of Ubuntu 24.04).
- **A program in parts declared the variable as another kind.** A part declares what it names of another part, and the declaration
  took over the word `thread_local ` where the definition had exactly that. With the model behind the word it wrote an ordinary global, and the
  linker refused the two: "TLS definition in program0.o section .tbss mismatches non-TLS reference in program1.o". The two changes met without a
  conflict of text. The declaration copies the word from the definition, with whatever model stands there (`IrParts.ThreadWord`, `ThreadWord` in
  `ir-parts.kz`).

What to do: a change to how a global is written is tried in a program built in parts (a run under the fenced allocator builds one) and in a
program for Windows linked with Microsoft's library, which only the job `compiler-windows` has.

`IrPartsTests` and `tests-ir-parts.kz` hold the declaration, `SelfHostTests` holds the option in stage 1's text of the runtime for Windows, and each
program that `compiler-windows` runs ends at its first read without it.
