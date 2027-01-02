---
name: a-name-without-a-variable-may-be-a-field
description: The checker's reading of what stands after `mut` (M7) returned on a name the lookup of variables found nothing for, because the name's own reading reports a name that is nothing; since pull request K181 a field of the instance stands by its name alone inside a method (K7) and has no variable, so a field passed as `mut` in its method was neither refused without `mut` nor given the field's place, and the build ended in the compiler's own error (2026-11-02); a check that lets a name without a variable pass reads what else the name can be first
metadata:
  type: feedback
---

The checker reads what stands after `mut` in a call (M7) in `MutArgument`
(`compiler/Kurz.Compiler/Semantics/Checker.Calls.cs`). It looks up the name at the root of the
path among the variables in scope and, where it finds none, returns without a word, because the
name's own reading reports a name that is nothing.

Pull request K181 brought classes, and with them a second thing a name can be: inside a method, a
field of the instance named alone (K7), which no variable carries. The name's own reading finds the
field and reports nothing, so a field passed as `mut` went through unchecked. One without `mut` was
not refused (K1), and the emitter, which gives a `mut` argument the place of the variable the
checker recorded for the name, found none and stopped with its own error: "the checker did not read
the name `N` at line 7". `Bump(mut N)` in a method of `class C(int N)` ended so on `main`, and so did
the same call in `class C(mut int N)`, where M7 lets the call stand (2026-11-02). No case and no test
of the suite passed a field as `mut`.

Since the fix (pull request K213, 2026-11-02), `MutArgument` reads a name without a variable as a field
of the instance before it lets it pass: a field without `mut` is `mut-required`, the same field twice
is `mut-at-call`, and the emitter gives the call the field's own place. Inside a lambda the field is
passed as well, through the reference to the instance the lambda holds (F11 with K2); until that
answer it was `capture-assign`. The assignment (`CheckAssignOrDeclare`) and a `mut` method's receiver
read the field before the fix too, and refuse one without `mut`. The shape to look for is an early
return on a name the lookup of variables does not find, on the ground that another reading reports it:
that reading may find the name as something the return never checks.

The address `&count` of a field, named alone in a method of its class, had the shape on the emitter's side
(issue K1236, found on 2026-12-30): the checker read the name as the field and gave the pointer's type, and the
emitter took every name after `&` for a variable. The build ended in the same error of the compiler's own, "the
checker did not read the name `count` at line 5". A place that the emitter finds goes through `InstanceFieldPlace`
before a name is taken for a variable.

`CheckerTests.The_address_of_a_field_of_an_instance_and_of_state_is_taken_as_that_of_a_variable` holds what `&` takes
and refuses, and the case `memory/address-of-field.kz` what is read and written through the address.
`CheckerTests.A_mut_parameter_takes_a_mut_variable_marked_mut_at_the_call` holds the refusals and
a `mut` field passed clean.
`ListTests.A_mut_field_of_the_instance_passed_as_mut_is_written_in_its_place` builds and runs a
fenced program that passes an `int` field and a list field and prints what the callee wrote.
