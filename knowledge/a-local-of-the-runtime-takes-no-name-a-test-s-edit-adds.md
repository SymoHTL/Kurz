---
name: a-local-of-the-runtime-takes-no-name-a-test-s-edit-adds
description: A test of ListTests edits the runtime of its machine's target and adds a module global of its own, `thread static mut long taken`, in front of the target's `Memory`; pull request K826 named a local of `PollTaken` in the runtime of Windows `taken`, which the edit then redeclared, and the job `compiler-windows` was red on its head 19b21e6 where every Linux run was green (2026-12-14), since on Linux the edit lands in `linux.kz`; a local of a runtime takes no name a test's edit adds, and `ListTests` checks three such edits, `BudgetIn`, `CountingIn` and `TakingIn`, against the runtime of Windows on every system
metadata:
  type: feedback
---

## What happened

`ListTests` holds the allocator to what the system gives through edits of the runtime of the machine's target: `Budget`,
`Counting` and `Taking` put a `thread static mut long` count, `pieces`, `live` or `taken`, in front of the target's `Memory`,
and read it in `Memory`, `Release` and `Resize`. The edit lands in `runtime/linux/linux.kz` on Linux and in
`runtime/windows/windows.kz` on Windows, since the file is the target's (`TargetFile`).

Pull request K826 added `PollTaken` to the runtime of Windows, with a local `mut bool taken`. On Windows the edit of `Taking`
made `taken` a module global too, the checker refused the runtime with `redeclared`, and
`ListTests.A_block_of_more_than_262144_bytes_that_outgrows_its_room_takes_a_kept_block_before_the_targets_Resize` was red in
`compiler-windows` on the head 19b21e6 (2026-12-14), where every run on Linux, the `gates` job's among them, was green: no run on
Linux reads the runtime of Windows with the edit. The local was named `mayPoll` in 2dad76a.

## What to do

- A local or a parameter of a runtime takes no name that a test's edit of that runtime adds: `pieces`, `live` and `taken` in
  front of `Memory` (`ListTests.BudgetIn`, `CountingIn` and `TakingIn`).
- A test that edits the runtime of its machine's target with a name of its own gives its edit a form that takes the file, and
  `ListTests.A_test_s_edit_of_the_runtime_builds_against_the_runtime_of_windows_on_every_system` checks that form against the
  runtime of Windows, so that the clash is red on Linux too. Seen red on 2026-12-15 with the local of `PollTaken` named `taken`
  again.
- The edits of the runtime that other test classes make with names of their own are not in that test: a clash of one of them
  is first red in `compiler-windows`.
