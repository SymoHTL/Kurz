---
name: a-fresh-program-has-no-blocks-of-an-earlier-part
description: a row that measures the allocator at the start of a program measures an empty store of freed blocks; the thread kept the large blocks freed first and gave back the newest, so a program whose first part had let go of 55 MB of lists paid 162 µs in place of 22 for each large list after it, and no row of the benches of issue 21 showed it (issue K1347)
metadata:
  type: reference
---

## What happened

A thread keeps the blocks of more than 262144 bytes it freed, up to 33554432 bytes together (record, section 2), as glibc does.
Up to issue K1347 `Kept` of `std/std.kz` gave a block back to the system where it did not fit beside the ones kept already. A
program that holds 110 lists of 500,000 bytes and lets go of them fills the store with those sizes. No request of 1,100,000 bytes
can use one, and the block of each such list went back to the system at its `Free`: for each of them the system mapped the block,
gave its 269 pages at their first touch, zeroed, and unmapped it. The mean of 300 parts of a list copied and dropped was 162.2 µs after that first
part and 22.0 µs before it; Rust's `to_vec` over glibc's `malloc` took 23.2 and 18.4 (one core, release builds, 2026-12-31).

No bench of the allocator had a first part that held blocks of other sizes: its loops find an empty store at the start, and one of
the sizes they ask for from the second round on.

## What to do

- Measure what asks for memory twice in one program: at its start, and after a part that held and let go of more large blocks of
  another size than the store holds.
- A store with a bound gives up what came first, not what comes last: the sizes a program asks for now are the ones it asks for again.
  `ListTests.A_thread_keeps_the_blocks_of_more_than_262144_bytes_freed_last_that_fit_within_33554432_bytes` holds that for this one.
