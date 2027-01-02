---
name: a-handle-of-the-process-is-kept-by-no-heap-of-the-code-that-used-it-first
description: What a handle of the process keeps, a buffer of standard input or the descriptor of a call that no `File` holds, was made in, or missing from the list of, the heap of the code that used it first, so a fall of that code freed it or left it open; pull request K860 met three such sites on 2026-12-16 (issues K771 and K808, and a socket of `TcpStream.Connect` that waits), and two more were a lock and a list of the C library (issues K857 and K856), each of which a run with no crash passes. What lives as long as the process is made in a heap of its own, what a call opens while it waits stands on the list of handles of the heap of the code that makes the call, what a foreign library allocated is copied and given back before the wait, and a lock held across a wait has its holder written down where the holder's fall finds it
metadata:
  type: feedback
---

A handle of the process outlives any code that uses it: `Stdin` serves the whole process (S22), and the descriptor
of a `File.ReadAll`, a `File.WriteAll` or a `TcpStream.Connect` belongs to the call, not to a `File` of the code
that made it. A fall frees the heaps of the code that fell and closes the handles they list (issue K799),
so where such a handle's memory or descriptor stood in, or was missing from, the heap of the code that used
it first, the fall left the handle wrong for the rest of the process. Pull request K860 met three sites on 2026-12-16,
each named in its description:

- Issue K771: the buffer of `Stdin`'s reader was made at its first fill with `Allocate`, in the heap of the code
  that filled it. Where that fill ran inside an `attempt` whose code crashed, the heap went with the crash and the
  reader kept the freed buffer: issue K771's program, `abcdefghij` on standard input, read `after 2 26` and `then 5
  -12-1`, bytes another allocation wrote, where `after 2 cd` and `then 5 efghi` are right. The buffers are made
  under the reader's lock in a heap of the reader's own, kept for the process (`StdinAllocate` in
  `runtime/common/runtime.kz`), as Rust's `stdin()` keeps its `BufReader` in a `static` of the process, `INSTANCE`, a
  `OnceLock<Mutex<BufReader<StdinRaw>>>` made at its first call (`library/std/src/io/stdio.rs` of the Rust repository,
  read on 2026-12-17).
- Issue K808: `File.ReadAll` and `File.WriteAll` opened a descriptor that no `File` holds and closed it when the
  call returned. Where the actor that made the call fell while the call waited on the pool of blocking calls, the
  code after the wait never ran and the descriptor stayed open: `system/read-all-crash.kz` and
  `system/write-all-crash.kz` end with one descriptor more without the fix. The call puts a block of a handle's size
  on the list of handles of the heap of the calling code for the length of the call, which a fall closes at the end
  of the read or the write the pool still makes.
- The socket that `TcpStream.Connect` and `ConnectWithin` open while the connection waits in the poller, found by
  the walk of the same shape: `system/connect-crash.kz` ends with one descriptor more without the fix. The emitter
  lists a block that the runtime's `Attempt` writes each socket into.

The walk of that pull request found two more sites of the shape:

- Issue K857: the lock of `Stdin`'s reader, which a read holds across its wait on the pool of blocking calls, was given
  back by the code after the wait alone. An actor that fell while its `ReadLine` waited left the lock taken, and the
  next read of standard input waited for it with no end; the bytes the fallen read took were lost too. The runtime
  writes the waiting activation down beside the lock (`StdinWaits`), and that activation's fall puts the bytes back and
  gives the lock back (`StdinFell`), as a guard's `Drop` does in Rust, which Kurz's fall has no unwinding to run. The
  child of a `fork` has none of the threads that end such a read, so its fall leaves the read out of the list that the
  reads after it wait on: the first build of the fix put it there, and the child ended by the signal 11 (seen on 2026-12-27
  while pull request K1124 was built; the test of a `fork` in `StdinTests` holds it).
- Issue K856: the list `getaddrinfo` gave stood in a local across the wait of a connection by host name, and no fall
  freed it. The addresses are copied into the heap of the code that connects, and the list is given back before the
  first wait (`AddressesCopied`).

The lock of issue K857 had a defect on its other side, found on 2026-12-27 (issue K1017) and fixed on 2026-12-29, which no fall is part
of: a read that found the lock held slept in the system on its word (`LockWait`). The holder's code was parked and needed that very
thread to go on, so that two actors that read standard input at once on one thread never ended. The wait for the lock parks as the wait
it is held across does (`ReaderAwaited`), and the one read whose turn cannot come, that of a block of `on crash` that the top-level
code's own read runs, is `deadlock`.

**Why:** a run with no crash passes every one of these sites, since the code that used the handle first lives to
the handle's last use; only a fall at the wait shows it, and a freed buffer shows only where another allocation
writes over it.

**How to apply:** where a handle of the process, or a call that waits, makes memory or opens a descriptor, name the
heap that keeps it: a heap of its own for what serves the process, the list of handles of the heap of the calling
code for what a call opens across a wait. What a foreign library allocated is copied and given back before the wait,
since no heap lists it; and a lock held across a wait has its holder written down where the holder's fall finds it, and is
waited for by code that parks, never by a thread that sleeps. A test of such a site crashes the code during the wait and counts what is
left, the descriptors of the process or the bytes a read after the crash gives, under the fenced allocator where it
is memory.

Gate: `compiler-tests` (`StdinTests.The_buffer_of_stdin_first_made_in_code_that_crashed_outlives_the_crash`,
`StdinTests.The_bytes_a_ReadAll_kept_in_code_that_crashed_outlive_the_crash`, and `RunTests` for
`system/read-all-crash.kz`, `system/write-all-crash.kz` and `system/connect-crash.kz` on Linux, and for
`system/read-all-crash-windows.kz` and `system/connect-crash-windows.kz` on Windows, with
`FileTests.The_file_of_a_WriteAll_whose_code_crashed_is_closed_at_the_end_of_its_write_in_a_build_for_windows`
(issue K858), and `StdinTests.A_fall_during_a_read_of_stdin_gives_the_lock_back_and_leaves_the_bytes_to_the_reads_after_it`,
its cases of a deadline, of a call let in above the read and of a `fork`,
`StdinTests.Two_actors_read_lines_of_stdin_at_once_on_any_number_of_threads` on one thread for issue K1017, and
`FileTests.The_list_of_a_lookup_is_given_back_before_a_connection_to_its_addresses_waits` for issues K857 and K856)
for those sites; another handle: review rule "compiler".
