---
name: a-maps-walk-is-the-worst-order-to-fill-another-map
description: Every map of a program places a key at the same bits of one hash, so the walk of a large map gives the keys by their places in a smaller one; a map filled in that order took 38 ns an entry against 17 at 105,000 entries (issue 82), until an insert that passes more than 256 slots grew the map first.
metadata:
  type: reference
---

## What happened

`for k, v in all { kept[k] = v }` took twice as long an entry as the same entries put in by count, where `kept` grew to a few ten thousand
entries or more. Nothing was quadratic, and the bound of 512 slots at which a map moves onto SipHash was not met, so no test and no counter
showed it. It was found on 2027-01-01 by asking why a document of 100,000 keys took four times as long to read as the map alone took
to fill: the document had been written by the walk of a map.

The fast hash has no key of its own for each map (section 4 of the design record), and a block's slot is the low bits of the hash. The walk of a block
of 131072 slots so gives the keys sorted by their low 17 bits, which is the order of their places in a block of 65536 slots, and then the
same again. The smaller map fills from front to back without a gap, and the second half of the walk has to pass the full front. Rust met it in 2016
(its issue 36481) and has given each map a seed of its own since. Its map of 1.35 also grew early where a probe was long and the map half full
(`src/libstd/collections/hash/map.rs`, "Adaptive early resizing"), against keys made to collide.

## What to do

- A seed for each map breaks M10, by which a map gives its entries in the same order in every run of one build. `MapEmpty` in
  `std/std.kz` grows early instead: an insert that passes more than 256 slots of a map of more than 1024 slots that is more than half full.
  Gate: `compiler-tests` (`ListTests.A_map_filled_in_the_order_another_map_walks_grows_before_its_inserts_pass_long_runs_of_full_slots`).
- A measurement of a map fills it in three orders: by count, shuffled, and by the walk of another map. The first two show nothing of this.
  `judgment step`
- A program of `std/` or of a package that copies or filters a large map names the room, `Map<K, V>(count)`, where it knows the count: a block with
  the room of the walked one has each key at its own place. `judgment step`
