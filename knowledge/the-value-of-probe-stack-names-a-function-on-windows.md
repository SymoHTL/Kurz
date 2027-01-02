---
name: the-value-of-probe-stack-names-a-function-on-windows
description: On Linux the function attribute `"probe-stack"="inline-asm"` asks LLVM for the inline probe of each page of a frame larger than a page, and on Windows LLVM reads its value as the name of the function that probes such a frame. Stage 1 of the compiler written in Kurz gave every function it wrote that attribute on every system, and in run 49868413453 of `compiler-windows` (pull request K855, 2026-12-16) lld-link found no symbol `inline-asm`. The same change met a second shape of the runtime of Windows, a type's name with `=>` in the line `; types:`
metadata:
  type: reference
---

## What happened

Stage 1 of the compiler written in Kurz (`compiler/kz/`) wrote every function it defines with
`uwtable "probe-stack"="inline-asm"`, the attributes the C# emitter gives a function on Linux, where the second asks LLVM for the
inline probe of each page of a frame larger than a page (`IrModule.InlineProbe` in `compiler/Kurz.Compiler/Emit/Ir.cs`). On
Windows the C# emitter gives a function `uwtable` alone: there the backend calls `__chkstk` for such a frame, and the attribute
would name the function it calls (`compiler/README.md`).

On 2026-12-16 run 49868413453 of `compiler-windows`, on 521f231 of pull request K855, failed
`Stage_2_writes_the_ir_stage_1_writes_for_its_own_source_and_every_case_stage_1_reads` (then in `SelfHostTests`, in
`SelfHostTestsAlone` since issue K933, 2026-12-24) where stage 1 builds its
own source into stage 2: clang's link said `lld-link: error: undefined symbol: inline-asm`, referenced by `f.Main.18` and 51 more
references of stage 2's functions. LLVM read the value `inline-asm` as the name of a probe function, which no object defines. The
runs of `gates` and `compiler-arm` on the same head passed (runs 49868412982 and 49868413160): a build for Linux reads the value as
the inline probe. The change had stage 1 take the attribute from the runtime's own `define` of `rt.common.Print.` (`ReadRuntime`,
its `Probe`), so that its functions carry what the runtime's carry on each system.

## The second shape of the same change

The runtime of Windows numbers function types, whose names the IR writes with `=>`, as `Ptr<extern"C"()=>int>`. Stage 1 read the
line `; types:` of `kurz runtime-ir`'s text by splitting a word at its first `=`, and refused the runtime's IR in the tests of
`compiler-windows` that run stage 1, with ``note: its line `; types:` names a type without its number, as `Name=Number` `` (run 49849236299, on a2157fb of pull
request 855, 2026-12-16), where the Linux runtime numbers no function type. Stage 1 and `CommandTests` read the number after the
last `=` of a word, as `compiler/README.md` says of that line.

## What to do

- An attribute whose value LLVM reads by target is written as the C# emitter writes it for each target, or read from the
  runtime's IR of the build, as stage 1 reads it; never one text for every system.
- A text of the IR or of the runtime that a reader splits at a character is read against the names of each target's runtime,
  and its test holds the Windows runtime's names on every system, as `CommandTests` builds the harness for `Target.Windows` on
  Linux.
- A link for Windows runs only in `compiler-windows`, which holds no merge (HAZARD #30): a change to what stage 1 writes reads
  that job's run before it merges.

Gate: `compiler-tests`. For the probe, stage 1's test block "stage 1's functions carry the probe of the stack the runtime's
functions carry, inline on Linux and none on Windows", which `SelfHostTests.Stage_1_s_own_tests_pass_under_kurz_test` runs, with a
runtime of each form on every system;
`CommandTests.Runtime_ir_writes_the_module_of_the_runtime_without_kz_main_after_the_lines_of_its_build_its_clang_its_options_and_the_names_every_file_sees`
for the runtime's `main`; and
`EmitterTests.Every_function_carries_its_unwind_tables_and_on_linux_the_inline_probe_of_a_frame_larger_than_a_page` for the C#
emitter's functions on both targets. For `=>`, stage 1's block of the line `; types:`, which reads a name that holds `=>`, and the
same test of `CommandTests`, which reads the Windows runtime's numbered types. That a change reads the Windows job's run before
it merges is held by nothing, as that job holds no merge (HAZARD #30).
