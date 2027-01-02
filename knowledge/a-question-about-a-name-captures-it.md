---
name: a-question-about-a-name-captures-it
description: "The checker's `Lookup(name)` puts the variable it finds into the captures of every lambda around the place, since a use of a name is what mostly calls it. A form that only asks what a name is, before it knows whether the expression is its own, passes `capture: false`; #1190's `Table.Uses.Count` did not, and a program that never wrote it was refused (found 2026-12-29)"
metadata:
  type: feedback
---

`Lookup` in `compiler/Kurz.Compiler/Semantics/Checker.cs` answers two questions with one call: which
variable a name means, and, inside a lambda, that the lambda captures it. A check that runs over every
call and looks for a shape of its own asks the first alone.

`CheckUsesCount` (#K1190) looks for `Table.Uses.Count(...)` and is asked of every call on a member of a
member of a name. Its first condition was that no variable has the name, and it asked with
`Lookup(n.Name)`. So `f.Name.ToLower()` in a lambda, with `f` the field of a loop over `T.Fields`, put `f`
into the lambda's captures. Such an `f` is no value: the checker writes the field's own values in its
place. The capture had no type, and the emitter refused the program with "a value of type `?`". Nothing
in the change's own cases had a lambda around such a name; `types/lambda-nest-types.kz`, which another
change brought to `main`, did, and it was red on the merge.

The shape to look for: `Lookup(` without `capture: false` in a condition that can still say "not mine".
Ask with `capture: false`, or put the condition behind the one that knows the form.

`types/lambda-nest-types.kz` is the case: it was red with the first form, on both systems.
