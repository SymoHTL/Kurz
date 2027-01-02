---
name: a-method-of-a-data-type-is-a-function-without-its-words
description: The body of a method of a `data` type or of a named union is checked and emitted as a function `Type.Method`, whose declaration the checker makes anew without the method's words, `pure` excepted (`Checker.DataBodies.cs`, `Checker.Unions.cs`), and what the method overrides stands on the method as it is written, so a check that asks the function for a modifier or for its `Overridden` finds nothing; `pub pure int Loud()` of a `data` type printed with no error so (2026-12-29).
metadata:
  type: reference
---

Seen on 2026-12-29, while `pure` was built (F19): `pub pure int Loud()` that prints was `not-pure` in a
class, and in a `data` type it built and ran. The walk asks each function of the checker's model
whether it says `pure`. A method of a class is such a function with its own declaration. A method
of a `data` type or of a named union has two symbols:

- **The method as it is written**, in the type's `Methods`: its `Declaration` has every word, and
  `Overridden` names what it overrides. Its `Real` is the second one.
- **The function that is checked and emitted**, in the model's `Functions`: its declaration is made
  from the method's (`f with { ... }`), with `this` as the first parameter, the type in the name and,
  up to that day, `Modifiers.None`. It has no `Overridden`, and `DataOwner` or `UnionOwner` names its
  type.

So a check over `Functions` that reads a modifier passes each such method, and it does so with no
sign of it. Since 2026-12-29 the declaration that is made keeps `pure`, and the walk goes from the
function to the written method for what it overrides (`Promises` in `ThrowSets.Pure.cs`).

A new word on a method, or a new check that reads one, has a test with a class, a `data` type, a
type derived from it, a named union and an actor. `PureTests.A_method_of_each_kind_of_type_can_say_it`
is one for `pure`.
