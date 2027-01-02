---
name: behind-a-switch-of-stacks-another-thread-can-run
description: The runtime ends a crash that a block escalates to the top-level code by switching the main thread onto the stack that raised, so that the function behind that switch goes on in another thread than it began in; LLVM takes the address of a thread's storage as one value for a function, so that a `thread static` read behind the switch was the first thread's, and every released program on two or more threads ended there with a segmentation fault and no error line, while each test build was right (issue K1160, 2026-12-29); and a function that raises by such a switch had nothing behind it, so that the stack went on into the code after it (issue K1161)
metadata:
  type: feedback
---

An activation goes on in the thread it started in (U35), so a function that waits reads its own thread's
storage before and after the wait. One switch breaks that. Where the block of the top-level code says
`escalate`, `Escalate` in `runtime/common/runtime.kz` switches the main thread onto the stack the child
raised on, which stands inside `CrashActor`, so that the trace is the child's (U29; section 6 of the design
record). `CrashActor` began in a worker thread and goes on in the main thread.

Behind its switch it calls `EndsEscalated`, which reads the `thread static` `escalated`. LLVM put that
function into `CrashActor` in a release build, asked for the address of the thread's storage once, before the
switch, and kept it in a register that the switch restores. The read gave the worker's `escalated`, null, and
the next one faulted: exit code 139 in every run of `actors/block-escalate-root.kz` built for release on two
threads or more. At `-O0` each read asks for the address anew, so no test build shows it, and on one thread
both threads are one.

Two more functions raise by the same switch. `ParallelCrashed`, for the crash of a statement of a `parallel`
block, had no line behind it: switched back to, it went on into the branch of the block's code that raises
`call-timeout`, in every build. `Escalate`, where a block hands a child's crash to its own supervisor, was
switched back to by a second block and went on into `Decided` with a freed message. Its stack is not the one that
raised, so nothing stands behind its switch: it hands the child's stack on, whose trace is the one the process
ends with, and a crash that kept no stack, an overflow or a `restart-limit`, passes on that it has none.

A stack that is handed on has one owner at a time (`carried`): the crash that takes it over, and the runtime
where none does. A block that takes a crash does not always take its stack: where the supervisor passed the limit
of its restarts, the block above it takes `restart-limit`, which has none, and the child's stack is given back.

The corpus had the case, and no test ran it for release against its header: `RunTests` builds a case for
tests, and `SelfHostTests` held the two compilers' released programs to each other, which ended alike. A run of
the corpus built for release, each case held to its header, found it on 2026-12-29: it and
`actors/crash-overflow-restarts.kz` ended otherwise, whose recursion a release build need not keep.

Gate: `RunTests.A_case_of_a_crash_built_for_release_runs_as_its_header_says_on_four_worker_threads` and, for every case of a
run in `corpus/actors/` and `corpus/parallel/` that asks for no test build,
`SelfHostTestsBeside.A_case_of_an_actor_stage_1_builds_for_release_runs_as_its_header_says_on_four_worker_threads` (issue K1167) for the
storage, `RunTests` for `parallel/crash-escalate-root.kz` for the code behind the switch and for
`actors/block-escalate-twice.kz` for the stack handed on, and `ActorTests` for the overflow through two blocks and
the stacks given back.

**How to apply:** a switch that another thread can go on from has one call behind it, of a function the
emitters mark `noinline` (`OutOfLine` in `Emitter.cs`, `Inlinings` in `compiler/kz/runtime-text.kz`), and every
read of a `thread static` stands inside that function. For a function that ends with a switch, name who can switch
back to its stack. A defect of a release build alone is looked for in what the
optimiser may take as fixed: the thread, the frame, an address.
