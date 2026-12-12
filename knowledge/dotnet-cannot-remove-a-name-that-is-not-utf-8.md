---
name: dotnet-cannot-remove-a-name-that-is-not-utf-8
description: on Linux .NET reads a file name that is not UTF-8 with U+FFFD in place of each bad byte, so File.Delete of the name it read returns and removes nothing and Directory.Delete with recursive throws IOException "Directory not empty", for a root user as well; a removal that must not fail by permissions can still fail so (probed 2026-10-29, .NET SDK 10.0.402)
metadata:
  type: reference
---

## What happened

The removal of a place of `run` and `exec` (`compiler/Kurz.Compiler/Build/Place.cs`, its
`Remove`) had to be shown failing on Linux, where the tests run as root and no mode stops a
removal. A file whose name holds a byte that is not UTF-8 did it.

A probe of 2026-10-29 in the image of the `gates` job (.NET SDK 10.0.402, root) made a directory
holding a file named by the one byte `0xFF` (`touch "$dir/$(printf '\377')"`; `ls -b` shows
`\377`) and found:

- `Directory.EnumerateFileSystemEntries` names it `U+FFFD`, the replacement character, which
  encodes as three other bytes;
- `File.Delete` of that name returns without an error and removes nothing, since no file has the
  name it was given;
- `Directory.Delete(dir, recursive: true)` throws `IOException: Directory not empty`, and the
  directory stays.

## What to do

- Code that removes a tree it did not write itself, such as a place a program wrote into, removes it
  by the bytes of each name: `Place.Remove` reads a directory with `readdir` and removes with `unlink`
  and `rmdir` on Linux on x86-64 and 64-bit Arm, the Linux hosts the compiler builds for (since 2026-12-08), by descriptors since 2026-12-11, each directory
  opened in its parent's with `O_NOFOLLOW` and each name removed with `unlinkat`, so that a directory a
  program swaps for a link meanwhile is not followed, on x86-64 and on 64-bit Arm, whose flags it
  holds, read for Arm from the kernel's headers, which the job `compiler-arm` runs at the end of each fixture of its tests, whose
  `Toolchain` removes its place through `Place.Remove`, and which no test there holds, since `PlaceTests` is not among its tests
  and a removal that fails ends with no word. Before that it passed over the failure silently (the
  owner, 2026-10-29, "Silent"), and the place stayed for good, since no start could remove the name
  either.
- A removal that still fails is passed over silently as before. A test on Linux that needs one to
  fail, for a root user too, makes a path longer than the 4096 bytes the system takes in one call,
  which the walk by descriptors leaves as a walk by whole paths does, as
  `PlaceTests.A_removal_that_fails_is_passed_over_and_the_next_start_removes_the_place` does, and
  removes it again with `rm` from a shell, which walks the tree.
- `File.Delete` returning is no proof that the file is gone; read the directory again where that
  matters.

The gate is `compiler-tests`:
`PlaceTests.On_linux_a_name_that_is_no_utf_8_goes_with_its_place_and_a_link_is_not_followed` is red
where a place with such a name stays.
