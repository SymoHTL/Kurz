---
name: the-rows-of-a-theory-are-made-before-the-first-test-runs
description: xunit makes the rows of every `[MemberData]` theory while it discovers the tests, so a corpus case whose check overflowed the stack there ended the test host before any test ran, with no summary and no name (2026-12-15, issue K832); rows are made from the cases' headers alone, and the tests note the case each thread reads, since `dotnet test --blame` named another one
metadata:
  type: feedback
---

## What happened

On 2026-12-15 each mutation that brought the overflow of issue K823 back, a walk of the checker with no end on a named union that holds
itself through a list, ended the suite at "Discovering": no test had run, the run had no summary, and nothing named the case. The mutation
runs held only with the case moved out of the tree.

The rows of the theory in `SemanticModelTests` were the cases the checker reads without a diagnostic, so the discovery of the tests checked
every case of the corpus. .NET ends the process on a stack overflow, and no handler of a test or of the runner catches it. The same overflow
while a test runs ends the process too: the runner then prints the frames of the overflow, and still names no case, since it prints a
theory's method without its arguments.

`dotnet test --blame` is no answer. For such a run it writes the tests that had begun and not ended, with their arguments, but that list
is behind the tests: with a case `strings/zz-overflow-probe.kz` whose check overflows, it named `queries/lines.kz` as the one test that ran
(2026-12-31). And a run that dies while its tests run prints a summary line that says `Passed!` and no failure: only its exit code and the
line `The active test run was aborted` tell it from a run that passed.

## How to apply

- The rows of a theory over the corpus are made from the paths and the headers of the cases (`CorpusTests.HeaderOf`), and what a case's
  program decides is decided in its row. Gate: `CorpusTests.The_rows_of_every_theory_are_made_without_reading_a_program`, which makes the
  rows of every theory and fails where one of them reads a case's program.
- A run whose test host ended before its tests did is read by the line of `tools/compiler_gate.py` that names the case each thread of the
  host read last, with the test that read it, the last one first: the test among the frames of the overflow is the one that ended it. Each
  thread writes that line into a file of its own before it reads a case (`CaseNotes`), in the folder that the setting `KURZ_CASES_READ`
  names, by hand too. Gate: `self-tests`, the cases of `tools/compiler_gate.py` on such a run, and
  `CorpusTests.The_case_a_thread_read_last_stands_where_the_gate_looks`.
- The case is then checked alone, by the compiler and not by the suite: `kurz build` of it prints the same frames. `judgment step`
