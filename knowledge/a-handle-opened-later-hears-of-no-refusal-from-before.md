---
name: a-handle-opened-later-hears-of-no-refusal-from-before
description: Linux tells the refusal of a force to each handle that was open on the file, once, and a handle that is opened after somebody heard of it is told nothing; so a force whose caller was gone before its end has to be asked for again by a handle from before it, or its loss looks like a success (`kurzdb`, 2026-12-31)
metadata:
  type: reference
---

The actor of `kurzdb` that asks the disk opens a handle of its own on the file. Where the time of a caller was
over in the middle of a force, that actor crashed, started again and opened the file anew, and nobody had
said how the force ended. The disk may have refused it, and the system may have dropped the pages by then. On
Linux an error of the writing is kept with the file and told by the next `fsync` of each handle that was open
as it came up; a handle opened later begins behind it, once another one was told (`lib/errseq.c` of the kernel and
its text `Documentation/core-api/errseq.rst`; what Windows does was not looked at). So the first force by the
new handle returned a success for commits that the disk did not have.

Who starts a force that somebody else can leave notes that it began, and takes the note away only where its
end was heard. Where the note stands at the next force, that one is asked for by the handle of whoever wrote
the pages as well, which was open the whole time.

Gate: `compiler-tests` (`PackageTests`, which runs the test "after a force of which nobody said how it ended the
keeper hears by its own handle what the disk refused" of `kurzdb`) for the store. For another program there is
none: a `judgment step`.
