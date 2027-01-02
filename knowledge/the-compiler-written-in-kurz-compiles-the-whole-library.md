---
name: the-compiler-written-in-kurz-compiles-the-whole-library
description: The type `Uuid` of `std/std.kz` called `SecureRandom.Bytes`, which stage 1 answered with `not supported`. Every test of the type was green in the C# compiler, and stage 1 could write no runtime any more, since `stage1 runtime-ir` compiles all of `std/std.kz`, not the declarations a program names
metadata:
  type: feedback
---

A program that stage 1 builds takes from `std/std.kz` the declarations it names, and those they name. That reads as if a
declaration nobody names could hold anything. `stage1 runtime-ir` is the other reader: it compiles the file as a whole, and
the first construct it lacks ends it with `not supported` at that line of the library. No program can be built with a runtime
from it then.

**Why:** the first tests of a new library type run in the C# compiler alone, where nothing shows it.

**How to apply:** whoever adds a declaration to `std/std.kz` builds stage 1 and has it write a runtime before the change is
called tested. What it lacks is taught to it, as `SecureRandom.Bytes` was for issue K1033, or the declaration does without it.

It came back on 2026-12-29 in pull request K1195: `Bench.Run<T>` handed on a lambda that takes a variable, which stage 1 refused then in generic
code beside a generic class (R9). `BenchTests` and the corpus were green by hand, and the first run of the jobs was red on every system
in the same tests of `SelfHostTests`. The check costs seconds with any stage 1 built from a recent `compiler/kz`, since it reads `std/`
and `runtime/` of the folder it is started in: `stage1 runtime-ir -o rt.ll --object rt.o` at the root of the repository, and once more
with `--release`, each ends with the exit code 0.

A function of the library that stage 1 calls by its name (`Wanted` in `nulls.kz`) has to stand in both runtime texts. `kurz
runtime-ir` keeps what the program in `Build/Command.cs` calls, so that program gets a call of it, and `CommandTests` its name.
Without it stage 1 builds no program with the text of the compiler written in C#: `it defines no std.SecureBytes.`.

Gate: `SelfHostTests.Stage_1_writes_the_runtime_this_compiler_writes_and_the_programs_with_it_run_as_their_headers_say`.
