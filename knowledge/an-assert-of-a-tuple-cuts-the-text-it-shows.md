---
name: an-assert-of-a-tuple-cuts-the-text-it-shows
description: xunit's message for a failed `Assert.Equal` of two tuples shows each string member cut after 50 characters, at `···`, so a test that compares a program's exit code, output and error as one tuple loses, when it goes red, the error text that says why; in a red run of a server test in CI, the program's error text, which said why the program ran to its limit of 60 seconds, was cut in this way (2026-11-06); a test that compares what a program gave asserts with a message that carries each text whole, as `CaptureTests` (pull request K356) and `HttpServerTests` (pull request K365) do
metadata:
  type: reference
---

## What happened

`HttpServerTests.A_chunked_file_ends_its_body_in_the_write_of_its_last_piece` compared what its program gave as one tuple,
`Assert.Equal((0, "", "served\n", 100, ""), (code, error, output, whole, failed))`. It went red once in CI, on pull request K322
(run 42202379628 of `gates`, 2026-11-06), and the log held:

```
Expected: Tuple (0, "", "served\n", 100, "")
Actual:   Tuple (-1, "\n`<the build directory>/http-server-coded-file/p"···, "", 0, "after 0 responses: Unable to read data from the tr"···)
```

(The build directory's path is left out here; the log held it.)

The program's error text, which says why the run ended at its limit, and the client's error were both cut at `···`. xunit's
display of a value cuts a string to its first 50 characters. The later runs of `gates` on that pull request passed the test (42214208831 and 42215581934), so its cause stayed undiagnosed. A test
of the same file lost the program's output another way: the client's `IOException` ended it before it read the program's result
(run 42202044451, attempt 1, on pull request K317).

A collection is cut too: a red run of `client-pool`, with a hand mutation, showed the items before the difference as `···`:

```
Expected: List<string> [···, "2 /b", "2 /b", "2 /b", "1 /a", "1 /c"]
Actual:   string[]     [···, "2 /b", "2 /b", "2 /b", "1 /a", "2 /c"]
```

## What to do

- A test that compares a program's exit code, output or error asserts with `Assert.True(condition, message)`, and the message
  carries each of them whole, with the time since the run started: `output [...] error [...] after ...`. The condition is the
  same comparison as before, the tuple compared with `==`, so the test holds the same values.
- A client's `IOException` in such a test is caught and kept with the time it came, so that the test still awaits the program and
  reaches that assert.
- `CaptureTests.A_child_that_holds_the_output_after_its_program_ended_ends_the_run_at_its_limit` (pull request K356) and the two
  tests of `HttpServerTests` that pull request K365 changed have this shape. Many tests of `compiler/` still compare a program's
  output in a tuple. Such a tuple loses nothing while its test passes, and a change to that test for another reason is the place
  to give it the message.

That a new test asserts so is a `judgment step` for its author: no gate can tell which strings a test compares can grow long.
The review of pull request K365 found the lesson.
