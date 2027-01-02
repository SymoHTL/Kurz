---
name: a-hidden-declaration-reaches-the-object-unread
description: LLVM writes a declaration marked `hidden` into the object as an undefined symbol even where the only code that names it is dropped as unreachable, and for a global with `thread_local` that symbol has no type, so that GNU ld refuses the link with "TLS definition ... mismatches non-TLS reference"; a declaration marked `dso_local` alone is left out and gives the same code; seen on 2026-12-30 with clang 23.1.8 at `-O0` and GNU ld 2.42 on Linux x86-64.
metadata:
  type: reference
---

Seen on 2026-12-30, while a test build's module was split into parts (issue K1233, `IrParts` in
`compiler/Kurz.Compiler/Build/IrParts.cs`). A global that one part holds and another names was written `hidden` in both.
The runtime has functions with blocks that no path reaches, and the link of a program of eight parts ended with

    ld: s.rt.common.pooled: TLS definition in program0.o section .tbss mismatches non-TLS reference in program5.o

A module of six lines shows it. `kept` is `hidden thread_local global i64 7` in one object, and in the other
`external hidden thread_local global i64`, read in a block that nothing jumps to:

    define i64 @other() {
      ret i64 0
    unread:
      %t0 = load i64, ptr @"kept"
      ret i64 %t0
    }

clang drops the block, and `readelf -s` on the object still lists `kept`: `NOTYPE GLOBAL HIDDEN UND`. Its type,
`TLS`, comes from the relocation of a read, and no read is left. With `external dso_local thread_local global i64` in place
of `external hidden ...` the object does not name `kept`, and the program links. A declaration needs no `hidden` of its own: the
linker takes the strictest visibility any object gives a symbol, so the one at the definition keeps the name out of the
executable's dynamic symbols, and `dso_local` alone has clang write the same direct access.

A function declared `hidden` in a part that no longer calls it is written so too; its symbol has no type that a linker compares,
and it was not seen to fail.
