---
name: a-reader-that-makes-blocks-names-only-whole-ones
description: A reader that makes a value of blocks out of bytes anybody could have changed notes each block where it stands so that a reference behind it can name it; noted before its fields are read, a block could name itself, which made a ring no count ever frees, and every other check passed (LayoutRead, issue 34, 2026-12-31)
metadata:
  type: feedback
---

## What happened

`SameBuild.Read` (H13) makes a value out of bytes in one pass: the blocks stand one behind the other, each behind every block it names,
and a reference is the place of its block. The first form of the runtime's `LayoutMade` wrote a block's address into the table of places
as soon as it had the block's memory, and read the fields after that. So a field of a block could name the block itself. Bytes damaged
in one word gave a `Chain` whose `Next` was the `Chain`: a value no program can write, of a type whose rule says that it has no rings,
kept for ever by its own count. The checks of the bounds, of the type at a place and of the count of the references all passed, since
the place was a block of the right type.

The read itself ends well, so nothing is seen where it happens. One place of a word makes the ring, so a byte changed at random seldom
does. What shows it is a test that sets each word of the bytes to the place of every block, one after the other.

## What to do

- A block can be named once every field of it is read, and not before: the reader keeps how far the whole blocks reach, and a reference
  to a place at or behind that is damaged. With the writer's order, the blocks a block names before it, this leaves no ring, with no walk of
  its own and no stack that grows with the value.
- That order says nothing of a whole block that no reference names, which would be kept for ever too. So the first reference to a block marks
  it, the blocks without a mark stand on a list, and bytes that leave one there at the end are damaged (`LayoutUnnamed`, which `LayoutRead`
  asks last).
- The test sets every word to every place that is a block's, under the fenced allocator, and writes what a read gave once more: a value
  that cannot be written, or whose bytes read and written again are others, is red. One bad byte for each kind of value stands beside it
  (`corpus/hashing/same-build-checked.kz`), each with a good byte in the same place, so that a check that is missing is seen.
- Gate: `SameBuildTests.A_block_that_names_itself_or_one_behind_it_or_that_nothing_names_is_damaged` and
  `SameBuildTests.Whatever_place_a_word_of_the_bytes_holds_a_read_gives_a_whole_value_or_says_that_they_are_damaged`.
