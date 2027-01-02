---
name: a-package-tested-in-the-programs-folder-shows-all-of-itself
description: a test that puts the files of a package beside the program sees its names without `pub`, and the compiler finds them under their bare names; so no such test shows what a program in another folder cannot do (`kurzdb`, 2026-12-31)
metadata:
  type: reference
---

Every test of the queries over a table had the files of `kurzdb`, or the stand-in for it, in the folder of the
program. All of them passed, and no program that had the package as a folder of its own, `use kurzdb`, could ask a
table at all. There were three reasons, and the first hid the others:

- the attribute of `[Index]` had no `pub`;
- the compiler looked for the types `Waits`, `StoreFailed`, `Unsure` and `Ref` by their names, and the name of a
  type of a folder has the folder in it (F10);
- the statements that the compiler writes for a query name cursors and actors that the package keeps to its folder,
  and F9 refused them as if the program had written them.

What the compiler does by the name of a type compares the name without its folder (`Folders.Bare`), and what it
writes itself says so to the check of F9. A test of such a thing has the package in a folder of its own.

Gate: `compiler-tests`, by `QueryTableTests`, which runs each form of a query with the package beside the program and
in another folder and wants the same of both, and by `PackageTests`, which builds one program that has `kurzdb` in a
folder of its own and asks its tables in some of those forms. For another library that the compiler knows by name
there is none: a `judgment step`.
