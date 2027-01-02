---
name: a-warning-decides-nothing-in-the-checker
description: When the unread variable became a warning of the default build (V5, issue K1425, 2027-01-01), the change of its kind, where the checker reports it (`ReportUnread`), was one line, and about twenty places of both compilers still decided by it. The checker reads code apart (an overload with a lambda, a copy of generic code, the cases of a condition) and asks whether that reading reported anything, which a warning answers with yes; the compiler written in Kurz asks whether its list of errors grew and returns at the first one. An error that becomes a warning is taken out of each such question, and each reading that is thrown away is asked whether its warnings go with it.
metadata:
  type: feedback
---

## What happened

Both compilers refused an unread variable in every build, where the record has a warning in the default one. With the
kind of the diagnostic changed alone, these read a program wrong:

- `Pop(...).Count > 0` in `Semantics/Checker.*.cs`, in 18 places: a reading that reported anything was a failed one, so that a
  lambda with an unread variable fitted no overload and a generic function's copy with one was no copy. They ask
  for an error now (`Exists(Fails)`).
- The lints stood in the output as often as the text was read: a block that a template places twice had its
  warning twice. As an error it had it twice too, and nobody had looked.
- The name of a template's variable is made new at each use (J7). The error at the declaration stopped the reading, so that no use
  was read with it; the warning stops nothing, and each use said it again.
- In `compiler/kz` a lint beside an error was dropped with the state that the error took back (`Rewound`), and the lints of a generic
  function's text were handed on by the way without an error alone.

## What to do

- Before a diagnostic changes its kind, list what asks whether anything was reported: in C#, `.Count > 0` and `HasErrors` on a popped list or a bag; in
  Kurz, `e.Wrongs.Count == met`, a `Fail` returned, and each place that keeps or restores `e.Lints`.
- Try the program in a lambda of an overloaded call, in generic code, in a template with two uses and none, in a block that a template
  places twice, beside an error, and under `test`.

## What catches it

`UnreadVariableTests` holds the C# compiler to a list of such programs (`compiler.yml`, `suite (rest)`), and the test of the lints in `SelfHostTests` holds the compiler written in Kurz to the same list (`suite (stages)`). That a new question on a popped
list asks for errors alone: nothing, a `judgment step`.
