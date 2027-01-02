---
name: a-mark-between-two-names-can-stand-in-a-text-of-the-program
description: The pass that makes one name of a folder's path and a name it declares (F10) joined them by `::` at first, which no name of a program holds, and took the front off again in every text for a person; a message quotes what the program says too, so the string `"a::b"` came out as `b`, and so did the name of a `test` block, which is the name of a function in the module; what joins two names inside the compiler is a character that no text of a program can hold where it is read back, and a test puts the old mark into a string, a test's name and a contract's text (2026-12-30, issue 47)
metadata:
  type: feedback
---

A folder inside a project is a namespace (F10). `Folders` (`compiler/Kurz.Compiler/Semantics/Folders.cs`) makes its names apart before the checker reads the
program: `Trim` of the folder `a/util` becomes one name with the path in front, and each text for a person, an error, the line of a crash, what `print` writes of
a value and a trace, has the front taken off again. An error alone writes the folder where the project declares a type's name twice, `text.Word`.

The first form joined the two by `::`, since no name of a program holds a colon. That was the wrong question. The texts that lose the front hold more than names: a
message quotes the program's own strings, `no text of a user, "a::b"`, the condition of a contract stands in its error as it was written, and the name of a `test` block,
which is any string, is the name of its function in the module. Each came out cut, `b` for `a::b`, and no test noticed, since none had the two colons in a text.

The character is U+0001 since 2026-12-30. The parser refuses it in a source outside of a string, and a string that needs it says `\u0001`, whose text the messages quote as it was written.
One message holds the value of a text and not its source, the error of a `const assert`: `const assert(1 == 2, "x\u00011_b end")` lost the `x` and the character in one compiler and the character
and `1_` in the other, found on 2026-12-31 in the round of pull request K1274. Both write the character there as a source does, `\u0001` (`Folders.Quoted`, and `QuotedMark` in `compiler/kz/inner-folders.kz`).
In a symbol of the module, where an escape has a meaning of its own, the folder stands between two `u+0001`, as a quote stands there as `u+0022`, and `Shown` in
`runtime/linux/linux.kz` drops both with what is between them. The compiler written in Kurz joins a folder's number and the name behind the same character (`FolderWord` in
`compiler/kz/inner-folders.kz`) and leaves a U+0001 without a number and `_` behind it as it is, since the text of a program can hold one there.

The other way round, a text that keeps the front: the compiler written in Kurz wrote `requires of 1_Long` for a function of the first folder, and `1_Counter` for an actor in a log entry, since
the one place that takes the front off was not on the way of those two, and each of its tests had asked an error of the compiler or a value.

What to look for: a mark that is taken out of a text again. Ask which texts reach that place, not which names do, and put the mark itself into each kind of them in a test.

`FolderTests.What_a_running_program_says_of_a_name_has_no_folder_and_a_text_with_two_colons_stays_whole` holds the strings,
`FolderTests.The_text_of_a_const_assert_keeps_the_character_that_joins_a_folder_and_a_name` that error,
`FolderTests.A_folder_sees_its_own_names_and_none_of_the_program_that_uses_it` a contract and what a crash says, and
`FolderTests.The_tests_the_samples_and_the_mocks_of_a_folder_inside_the_project_run` the name of a test; `compiler/kz/tests-inner-folders.kz` holds the words of the compiler written in Kurz.
