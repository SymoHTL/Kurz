---
name: a-variable-without-an-alignment-takes-llvms-default
description: A union whose case held a vector of 128 bits lived in an alloca of `[1 x i128]`, which LLVM's reader aligned to 8 bytes, so that a test build faulted on `movaps`; the reader fills in an alignment no line writes from a default layout, before clang gives the module the target's.
metadata:
  type: feedback
---

**Trap (2026-12-31, issue K1326):** the room of a union's cases is an array of the widest integer its largest case needs, `[n x i128]` for one
of 16 bytes or more. With a vector as a case, `Vector256<int>?`, the program was right in a release build and ended with a fault in a test build: the
variable stood at a multiple of 8, and the read of the vector was a `movaps`, which takes a multiple of 16 alone.

An `alloca`, a `load` and a `store` that write no `align` get one while the text of the module is read. The modules hold no `target datalayout`, so that
LLVM's reader takes its default there, in which an `i128` has 8 bytes and a vector its size, and clang gives the module the layout of the target after that,
in which an `i128` has 16. The offsets of fields are computed by the second one. Two parts of one program therefore stand on two layouts, and a
release build hides it where LLVM keeps the variable in a register.

What was done: the room of a union with a case that holds a vector of 128 bits is `[n x <2 x i64>]`, whose alignment is 16 in both layouts
(`Layout.HoldsVector`, `HoldsLanes` in `compiler/kz/types.kz`). A line `target datalayout` was not taken, since its text has to equal that of the installed clang.

Gate: `IntrinsicTests.On_an_arm_as_on_x86_64_a_vector_stands_in_every_place_a_value_does`, in a test build, a fenced one and a release build, and
`IntrinsicTests.A_vector_takes_its_bytes_and_the_room_of_a_union_that_holds_one_is_of_vectors`, which reads the `alloca`.

**How to apply:** a type the emitter starts to keep in memory is read in a test build, where each variable is an `alloca`, and an `alloca` of a type whose
alignment the two layouts give differently (`i128`, and an array or a struct of them) writes its `align` or holds a vector instead.
