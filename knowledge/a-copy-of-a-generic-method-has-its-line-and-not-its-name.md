---
name: a-copy-of-a-generic-method-has-its-line-and-not-its-name
description: in the compiler written in Kurz the copy of a method with type parameters of its own is called `Inner.Given<int>` and stands in no list of the methods by name, so a pass that finds the method of a function by its name finds none for the copy; a `fail` in such a method gave its caller the zero of the result in the place of the crash (2026-12-31); compare the line, which the copies share
metadata:
  type: reference
---

`Fails` in `compiler/kz/lends.kz` answers whether a method of an actor can end its call with `fail`, and the
code of the call asks for the crash only where it says yes. It looked for the method whose name and line are
those of the function at hand. The code of a method with type parameters of its own is written once for each
set of types, as a function of its own, and that function's name holds the types: `Inner.Given<int>`, where
the method is `Inner.Given`. So the answer was no, and a caller whose call had failed went on with a zero. No
case of the corpus had a `fail` in such a method; the tests of `kurzdb`, built and run by this compiler, did.

What a pass keeps for a method is found for its copies by the line, within the actor or the class that the
method belongs to, or is handed on where the copy is made. A name alone is right only for a function that has
no copies.

Gate: `compiler-tests` (`SelfHostTests`, which builds and runs `corpus/actors/fail-generic.kz` by the compiler
written in Kurz) for `fail`. For another pass there is none: a `judgment step`.
