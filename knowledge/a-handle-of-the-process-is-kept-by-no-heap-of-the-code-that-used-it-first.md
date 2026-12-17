---
name: a-handle-of-the-process-is-kept-by-no-heap-of-the-code-that-used-it-first
description: What a handle of the process keeps, a buffer of standard input or the descriptor of a call that no `File` holds, was made in, or missing from the list of, the heap of the code that used it first, so a fall of that code freed it or left it open; pull request 860 met three such sites on 2026-12-16 (issues 771 and 808, and a socket of `TcpStream.Connect` that waits), each of which a run with no crash passes. What lives as long as the process is made in a heap of its own, and what a call opens while it waits stands on the list of handles of the heap of the code that makes the call
metadata:
  type: feedback
---

A handle of the process outlives any code that uses it: `Stdin` serves the whole process (S22), and the descriptor
of a `File.ReadAll`, a `File.WriteAll` or a `TcpStream.Connect` belongs to the call, not to a `File` of the code
that made it. A fall frees the heaps of the code that fell and closes the handles they list (issue 799, "List per
heap"), so where such a handle's memory or descriptor stood in, or was missing from, the heap of the code that used
it first, the fall left the handle wrong for the rest of the process. Pull request 860 met three sites on 2026-12-16,
each named in its description:

- Issue 771: the buffer of `Stdin`'s reader was made at its first fill with `Allocate`, in the heap of the code
  that filled it. Where that fill ran inside an `attempt` whose code crashed, the heap went with the crash and the
  reader kept the freed buffer: issue 771's program, `abcdefghij` on standard input, read `after 2 26` and `then 5
  -12-1`, bytes another allocation wrote, where `after 2 cd` and `then 5 efghi` are right. The buffers are made
  under the reader's lock in a heap of the reader's own, kept for the process (`StdinAllocate` in
  `runtime/common/runtime.kz`), as Rust's `stdin()` keeps its `BufReader` in a `static` of the process, `INSTANCE`, a
  `OnceLock<Mutex<BufReader<StdinRaw>>>` made at its first call (`library/std/src/io/stdio.rs` of the Rust repository,
  read on 2026-12-17).
- Issue 808: `File.ReadAll` and `File.WriteAll` opened a descriptor that no `File` holds and closed it when the
  call returned. Where the actor that made the call fell while the call waited on the pool of blocking calls, the
  code after the wait never ran and the descriptor stayed open: `system/read-all-crash.kz` and
  `system/write-all-crash.kz` end with one descriptor more without the fix. The call puts a block of a handle's size
  on the list of handles of the heap of the calling code for the length of the call, which a fall closes at the end
  of the read or the write the pool still makes.
- The socket that `TcpStream.Connect` and `ConnectWithin` open while the connection waits in the poller, found by
  the walk of the same shape: `system/connect-crash.kz` ends with one descriptor more without the fix. The emitter
  lists a block that the runtime's `Attempt` writes each socket into.

The walk of that pull request found two more sites of the shape, issues 856 (the list `getaddrinfo` gave, kept in a
local across the wait of a connect by host name) and 857 (the lock of `Stdin`'s reader, held across a fill's wait
and given back by no fall, and the bytes of the fallen fill).

**Why:** a run with no crash passes every one of these sites, since the code that used the handle first lives to
the handle's last use; only a fall at the wait shows it, and a freed buffer shows only where another allocation
writes over it.

**How to apply:** where a handle of the process, or a call that waits, makes memory or opens a descriptor, name the
heap that keeps it: a heap of its own for what serves the process, the list of handles of the heap of the calling
code for what a call opens across a wait. A test of such a site crashes the code during the wait and counts what is
left, the descriptors of the process or the bytes a read after the crash gives, under the fenced allocator where it
is memory.

Gate: `compiler-tests` (`StdinTests.The_buffer_of_stdin_first_made_in_code_that_crashed_outlives_the_crash`,
`StdinTests.The_bytes_a_ReadAll_kept_in_code_that_crashed_outlive_the_crash`, and `RunTests` for
`system/read-all-crash.kz`, `system/write-all-crash.kz` and `system/connect-crash.kz`, which no Windows run counts,
issue 858) for those sites; another handle: review rule "compiler".
