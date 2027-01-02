---
name: dotnet-cannot-remove-a-name-that-is-not-utf-8
description: on Linux .NET reads a file name that is not UTF-8 with U+FFFD in place of each bad byte, so File.Delete of the name it read returns and removes nothing and Directory.Delete with recursive throws IOException "Directory not empty", for a root user as well; a removal that must not fail by permissions can still fail so (probed 2026-10-29, .NET SDK 10.0.402); the permissions of a folder on Linux, for every user but root, and the read-only attribute on Windows stop a removal too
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

- Code that removes a tree it did not write itself, such as a place a program wrote into, removes it by the bytes of each name: `Place.Remove` reads a
  directory with `readdir` and removes with `unlink` and `rmdir` on Linux on x86-64 and 64-bit Arm, the Linux hosts the compiler builds for (since
  2026-12-08), by descriptors since 2026-12-11, each directory opened in its parent's with `O_NOFOLLOW` and each name removed with `unlinkat`, so that a
  directory a program swaps for a link meanwhile is not followed, on x86-64 and on 64-bit Arm, whose flags it holds, read for Arm from the kernel's headers,
  which the job `compiler-arm` runs at the end of each fixture of its tests, whose `Toolchain` removes its place through `Place.Remove`, and which no test
  there holds, since `PlaceTests` is not among its tests and a removal that fails ends with no word. Before that it passed over the failure silently, and
  the place stayed for good, since no start could remove the name either.
- A removal that still fails is passed over silently as before. A test on Linux that needs one to
  fail, for a root user too, makes a path longer than the 4096 bytes the system takes in one call,
  which the walk by descriptors leaves as a walk by whole paths does, as
  `PlaceTests.A_removal_that_fails_is_passed_over_and_the_next_start_removes_the_place` does, and
  removes it again with `rm` from a shell, which walks the tree.
- `File.Delete` returning is no proof that the file is gone; read the directory again where that
  matters.
- Permissions stop a removal too, for every user but root: the system removes nothing in a directory its owner may not write. `kurz test --mutate`
  left its copies of a folder with such a directory, and where a test made one, each change that came to the same copy after it did not run (issue K1365, found on 2026-12-31 by a comparison
  with the compiler written in Kurz, on a machine whose user is not root). `Place.Remove` gives each directory it enters to its owner alone first. A test that
  asks whether the directory is gone passes without that where the tests run as root, so
  `PlaceTests.On_linux_a_directory_whose_permissions_let_nobody_remove_what_is_in_it_goes_with_its_place` reads the permissions while the walk is in the directory.
- On Windows the read-only attribute of a file, a folder or a link stops its removal, of .NET ("The directory contains a read-only file", an `IOException` of
  `Directory.Delete`) and of the system's own `DeleteFileW`, and a copy that `FileInfo.CopyTo` makes takes the attribute over (issue K1371, found on 2026-12-31). `Place.Remove` takes it off what the
  system refused, and no link is entered, since `File.SetAttributes` of a link is the link's own. The compiler written in Kurz, whose `File.Delete` removes such a file (S7) and whose library has no call for the attribute of a folder or of a link to one, runs the
  system's `attrib` for that one path (`Deleted` in `compiler/kz/cases-run.kz`), with `/l` for a link, and `-r` last, since the `attrib` of Wine 9.0 takes the last switch alone. No test on Linux can fail for it:
  `PlaceTests.On_windows_what_is_read_only_goes_with_its_place_and_what_a_link_leads_to_stays_so` runs in the job `compiler-windows`.

The gate is `compiler-tests`:
`PlaceTests.On_linux_a_name_that_is_no_utf_8_goes_with_its_place_and_a_link_is_not_followed` is red
where a place with such a name stays.
