---
name: a-borrow-outlives-its-source
description: The counting of lists (pull request 63) read a list from a place without a count of its own and kept it while code that could change the place ran; three shapes reached main, one inside an expression (2026-10-24), which the checker refuses since the owner's answers (M7), the name an arm binds, which holds a count of its own since, and an assignment in an else arm's block inside an expression (2026-10-25), which the checker's walk of M7 missed and refuses since; the counting of strings (pull request 78) reached main with a string's hole the walk held nothing of, refused since, and an interpolation of one hole that was the string itself, a new value since; the key of a list's SortBy (2026-11-01) changed the list it sorted through an instance, past the promise of F11 that rested on a lambda changing nothing it captures, and the sort holds the list it read with a count of its own since; the lowering of inline assembly (pull request 520) found the place of an output into a path of fields of a block where its operand stood and held it across the place of another output and across a later operand whose call gave the variable another block (2026-11-13), and finds it after the call since; a field passed to a `mut` parameter and read before a call that assigns it through the instance, a call of the chain that a call that waits lets in or a direct call (2026-11-15), takes a count since, and so does one read before a hole whose text a `Text()` of the program makes, in an append in place and in an interpolation (2026-12-13, issue 811); the compiler written in Kurz borrowed a string across an assignment in an arm of a postfix `else` inside the expression (2026-12-15, pull request 831's round), and says `not supported` to such an assignment since, and a list across a change of it in such an arm by a member or a write of an item (2026-12-15, the rounds of pull requests 836 and 839), refused since too; a borrow names what keeps its source unchanged while it is used, and a walk that checks it names every statement that changes a place
metadata:
  type: feedback
---

The emitter of pull request 63 counts the holders of a list's block, and a value read from a
variable, a field or an item is borrowed: no count is raised for the read, since the place still
holds one (`compiler/README.md`, the counting paragraph). A borrow is sound only while nothing can
change the place it came from. Seven shapes in which something could reached `main`:

- **Inside one expression.** `G(xs, F(mut xs))`: `G`'s first argument is read as a borrowed
  pointer, then `F` runs and gives `xs` a new block, and `G` receives a freed one. The emitter held
  the borrowed arguments of a call with a `mut` slot of its own, which covered `Fill(mut a, a)` and
  missed the call around it, `with` and an index. The review of pull request 63 found them, and
  they went to issue 39 at the review cap. The owner answered on 2026-10-24 that such a read is a
  compile error (record, section 4; reference M7), so the checker refuses the places M7 lists and
  the guard is gone; a shape its walk misses is caught only by a fenced program that holds it, or by
  the review (the third shape).
- **Across statements.** `match u { List<int> l => { u = Empty; ...; print(l) } }`: the name `l`
  was the payload of `u`'s list, borrowed, and the assignment freed it. Built on 2026-10-24 before
  the fix, the program printed `[7, 8]`, the items of a list made after the assignment in the freed
  block, instead of `[1, 2]`. It was found while the guard was being proved unreachable, not by a
  test: the fenced programs of `ListTests` held no arm that changes its subject.
- **Through an arm's statement.** `numbers` held `[1, 2]`, and
  `Sum(numbers, Find(2) else { NotFound => { numbers = List<int>(); numbers.Add(5); 5 } })` called
  a `Sum` that made a list of two items of its own and then read `xs[0] + xs[1]`: the checker's walk
  of M7 (pull request 64) counted the `mut` arguments in an arm's statements as changes and not an
  assignment or a `mut` method, so `Sum` was given a block the assignment freed. Built on
  2026-10-25, the program ended with `error: index-out-of-range` at `Sum`'s read: the freed block
  had been given out again for the arm's list of one item. The review of pull request 64 found it,
  at the cap; the owner answered on 2026-10-25 that it is a compile error, `changed-while-held`, as
  Rust's E0506, and since pull request 65 the walk counts an assignment, a `mut` method and a `mut`
  argument in a statement of the arm's block, nested statements among them.
- **Inside an interpolation (two shapes).** Pull request 78 counted strings and freed them at zero, and a hole of a
  string was the string itself, read without a count: the walk of M7 gave an interpolation's holes
  nothing it held, on the reading that each hole is made text where it stands, which no type but a
  string breaks. `"{s}{F(mut s)}"`, with a string of 524288 bytes made while the program runs and an
  `F` that assigns its `mut` parameter, ended with the exit code 139 on `main` on 2026-10-29: the
  join read the block `F`'s assignment had given back to the system. `G("{s}", F(mut s))` did the
  same where `G` read the bytes, since an interpolation of one hole was the string itself. The review
  of pull request 78 found the first, at the cap; the second was found while the first was built. The
  owner answered on 2026-10-29: a hole of a string holds what it read until the interpolation is made,
  so the first is `changed-while-held` ("Refuse, as Rust", as Rust's `format!` borrows its arguments),
  and an interpolation of one hole is a new value with a count of its own ("New value, as format!").
- **Through a key of `SortBy`.** `SortBy` (X8) held the place of its list while its keys ran, on
  the promise of F11 that a lambda changes nothing it captures. Pull request 181 gave classes their
  methods, and the owner's "Both allowed" (#110, 2026-11-01) lets a lambda change what an instance
  it captured holds, so a key could assign the field that holds the list:
  `b.Items.SortBy(x => b.Reset(x))`, where `Reset` assigns `Items = [0]`. On `main` on 2026-11-01
  the program ended with the exit code 139 under the fenced allocator, and under the plain one it
  printed the items of the freed block. It was found while a thread of pull request 181's review was
  read. The list a sort reads takes a count of its own across the keys since, and a key's change
  stands (X8; the owner, 2026-11-01, "Change stands, as C#"). The other `mut` members of a list, a
  map and a hasher make their arguments before they take the place (M4); `SortBy` is the one member
  that runs a program's code while it holds a place.
- **Through the place of an `asm` output.** Pull request 520 lowered inline assembly (R11) and found
  each output's place where its operand stood. A data type in a relation of inheritance, or a
  recursive one, is a block the variable points to, and the place of a path of its fields is found
  by copying the block, which lets go of the one the variable held; so two outputs into two fields of
  one such value, and an output into such a path beside a later operand whose call gave the variable
  another block, stored into freed memory. The review of pull request 520 found it (its high, on
  issue 39), and the fenced program `AsmPlaces` of `ListTests`, which holds both, ended with the
  system's signal on `main` before pull request 527. Since pull request 527 the place of a variable or of a path is found
  when the output is stored, after the call, and a variable a later operand's call changed is written
  as the call left it (R11; the owner, 2026-11-13, "Store after call, as Rust (Recommended)"); a place
  through a pointer, `*p` or `p[i]`, is still found where its operand stands, since no copy is made
  to find it.

One more was found on 2026-11-15, while calls that wait were made to stand anywhere: **through a
`mut` parameter that names a field.** A method of an actor that passes its field, `Waited(mut items)`,
gives the callee the field's place, and the callee's read of it, `Sum(xs, Check.Valid(this))`, was
borrowed while the call after it ran. A call that waits lets in the calls of its chain (U17), so
`Check.Valid` called back into the actor and assigned `items`, which freed the block `xs` read; a
direct call of a method that assigns the field, `Sum(xs, Clear())`, does the same with no other actor.
Both ended with the exit code 139 under the fenced allocator; the direct form reads the same path of
the checker on `main` (inferred, not run there). Since then a read of a `mut` parameter that a call
after it in the same expression could reach takes a count held to the statement's end (`Calls` in
`Semantics/Checker.Reads.cs`, which marks the read a held copy), and the fenced program
`actor-waits-fenced` of `ListTests` holds both forms, with a field passed before a call that waits, a
`for` over a field whose body waits and a key of `SortBy` that waits.

One more was found on 2026-11-16, before it reached `main`, by a probe of pull request 554: **a message
half built in its callee's heap across an argument that waits.** A message was built in the heap its
callee allocated in at that moment, taken before the arguments ran, and each crossing argument was copied
into it as it was evaluated. In `b.Sum([10, 20, 30], s.Get())` the wait for `s.Get()` let `b` run a
message that crashed it, and the restart freed its later heaps and emptied its first, under the copy of
the list. Under the fenced allocator the run ended with the exit code 139; without it the program printed
`7` where `67` is right. The first fix built a heap of its own only where an argument after one that
crosses can wait; the review of the same pull request found the heap still taken before a wait in the first
crossing argument or in one before it, `b.Sum(s.Get(), [10, 20, 30])` to an actor that had crashed once,
whose crash during the wait emptied it under the message (exit code 139 under the fence). Since then,
where any argument can wait
(`SemanticModel.CanWait`, read from the checker's `Calls`), the message is built in a heap of its own and
copied into the callee's heap when it is queued, as Erlang copies a message at its send; a crash of the
caller before the queueing frees that heap. The fenced programs `actor-crash-wait-fenced` and
`actor-crash-wait-first-fenced` of `ListTests` hold the crash, and `actor-end-wait-fenced` the end of the
callee, which frees its heap whole, its first page with it, since the table of slots and generations of
section 6 (2026-11-16, comment 6919351399): the copy then goes into the caller's heap, as the runtime's
`ActorHeap` gives it for a reference that finds no actor, and the queueing raises `actor-gone`.

One more was found on 2026-12-13, in the reading of the round of pull request 806: **a hole whose
text a `Text()` method of the program makes.** In the append in place `text = "{text}{d}"` of that
change, and in `t = "{text}{d}"`, which `main` had, the hole `{text}` read the bytes of a field
through a `mut` parameter, and the hole `{d}` ran `Doc.Text()`, which assigned that field, so the
block the first hole read lost its last holder before the append read its count or the interpolation
copied it: both runs ended with the exit code 139 under the fenced allocator (issue 811). `Calls`
counted the call `{d.Text()}`, which kept the same program clean, and not the method a hole runs to
make its text. Since then a hole whose value runs a `Text()` of the program as it is made text counts
as a call: an instance of a class, a value of a data type, an interface or a type parameter whose type
declares one, and a list, a map, a nullable or a `data` value whose text holds such a value
(`MadeByText` and `TextRuns` in `Semantics/Checker.Reads.cs`). The fenced programs
`text-hole-append-fenced`, `text-hole-fenced` and `text-hole-kinds-fenced` of `ListTests` hold them.
The reading of the round of pull request 812 (2026-12-14) found two shapes that walk missed: it marked
a data type read before it read the type arguments, so that `Box<Doc>` after `Box<int>` in one value
was never read, and it had no arm for a weak reference; each ended with the exit code 139 under the
fenced allocator. The type arguments are read at each use and the fields once for each data type
since, a weak reference is read as its target, and `text-hole-kinds-fenced` holds both.

One more was found on 2026-12-15, in the reading of the round of pull request 831: **the compiler
written in Kurz without the refusal of an assignment in an arm of a postfix `else`.** Stage 1 counts
its strings since pull request 831 and borrows a variable's and a field's string where it reads one: a
member's target, a call's argument, an operand of an order, a hole. It reads the block arms of a
postfix `else` inside an expression, where the C# checker refuses an assignment of a place the
expression around the call holds (M7, `changed-while-held`); stage 1 refused none, so
`s.Contains(Find(2) else { NotFound => { s = "{n}zz" ... } })` built, and the program gave the
member the block the assignment had let go of: wrong bytes under the plain allocator, the exit code
139 under the fenced one, as the same did through a field, a call's argument and `==`. Since then stage 1 says
`not supported` to an assignment of a variable or a path of fields of a counted type, declared
before the arm, in an arm of a postfix `else` inside an expression (`ArmAssigns` in
`compiler/kz/statements.kz`), a reading stricter than the C# checker's within such an arm, and limited
to arms of a postfix `else`, which its test block "an assignment of a counted place declared before
an arm of else inside an expression is not supported in that arm" holds.

One more was found on 2026-12-15, in the readings of the rounds of pull requests 836 and 839: **a
change of a list in such an arm.** Stage 1 reads a list a variable holds with no count of its own where
the expression reads an item, a part, `Contains` or a call's argument, and `ArmAssigns` refused an
assignment there and no change of a list by `Add`, `AddRange`, `Insert`, `RemoveAt`, `Clear` or a
write of an item, which go through `ListPlace`: `Sum(xs, Find(2) else { NotFound => { xs.AddRange(more) ... } })`
gave `Sum` the block `AddRange` had freed as it grew the list, and an `Add` there did the same across
an item, a part and `Contains`; each ended with the exit code 139 under the fenced allocator, where the
C# compiler refuses it with `changed-while-held`. Since then `ListPlace` says `not supported` to a
change of a list a variable declared before such an arm holds, in that arm (`ArmAssigns`), which
checks of the same test block hold. Outside such an arm stage 1 still builds a change of the list the
expression read: `print(xs.Contains(xs.RemoveAt(0)))`, which the C# compiler refuses with
`changed-while-held`, prints `false` and `[2, 3]`, and with `ys = xs` before it `true`, `[2, 3]` and
`[1, 2, 3]`, one call with two answers by whether another value holds the list; no block is freed there,
since `RemoveAt` frees none. That shape stands open (issue 844), but for the form the reading of the
round of pull request 861 named: an argument of a member's call that changes the list or the map whose
`mut` variable the call's target names, `xs.Contains(xs.RemoveAt(0))` and `xs.Add(xs.RemoveAt(0))`
among them, which stage 1 says `not supported` to at the call since pull request 868, 2026-12-17, from the round of
pull request 861 (`HeldChange`, whose test block
"an argument of a member's call that changes the list or the map its target's variable holds is not
supported at the call" holds it); `Two(xs, xs.RemoveAt(0))` and the other positions of issue 844 stay open.

**Why:** a borrow is a claim about every path from the read to the last use, and the claim was
checked only for the paths the author thought of. A program that frees nothing never shows the
defect; one whose freed blocks are given out again shows it as wrong output, not as a crash.

**How to apply:** every construct of the emitter that reads a place and keeps what it read past a
call or a statement names what keeps the place unchanged: the checker's refusal within one
expression (M7, `Semantics/Checker.Reads.cs`), an interpolation's holes among them, and in the compiler written in Kurz its
refusal of an assignment and of a change of a list in an arm of a postfix `else` inside an expression (`ArmAssigns`), and of a change, in an argument of a member's call, of the list or the map whose `mut` variable the call's target names (`HeldChange`), a change of the list elsewhere outside such an arm standing open (issue 844), no state outside a function that holds a
list or a string (R13),
the count a loop holds of its collection (C6), the place of an `asm` output into a variable or a
path of fields found after the call, when the output is stored (R11), the count the name an arm binds holds, the count
`Add` takes of its item before its list grows (`rows.Add(rows[0])`, which the owner allowed on
2026-10-25), the count a lambda's environment takes of each value the lambda reads (F15), the count
the read of a field of a class instance takes, held to the statement's end (`InstanceField` in
`Emit/Emitter.Classes.cs`), so that a call on a handle the field holds keeps that handle while its
arguments give the field another (pull request 243), and the
count the emitter takes of a read of a copied type that the checker marks as met by a change, a
function value beside `Swap(mut f)` (`SemanticModel.IsHeldCopy`, the owner's "Copied", 2026-10-25), and the count
`SortBy` takes of the list it read while its keys run, and the count a read of a `mut` parameter
takes where a call after it in the expression, a hole whose text a `Text()` method makes among them,
can reach the field it names (`Calls` in
`Semantics/Checker.Reads.cs`), and the heap of its own a message is built in where any of its arguments
can wait, which no crash or end of the callee frees. A construct
that has none takes a count of what it read. A promise of another rule that no code can reach the
place, F11's for a lambda, is no such name: a later rule can open a way to it, as K2's methods did,
so every member that runs a program's code while it holds a place is listed (`SortBy`, X8). Each such construct of the C# compiler has a line in a fenced program of `ListTests`
(an allocator that makes every freed block inaccessible), where a read after the free ends the run
with the system's signal; stage 1's fenced programs are those of strings and of lists that `SelfHostTests` runs under
that allocator, for a construct of stage 1 that takes a count, the count an item's read takes (`ListItem`) among them, and
the checks of its test block of the refusal (`ArmAssigns`) hold the refusal alone. A refusal of the checker names every form that changes a place, a `mut`
argument, a `mut` method on a variable or a path of fields, an assignment, in every place a statement can stand inside an expression,
each with a refused case and an allowed one. Gate: `compiler-tests` for the shapes those programs
and the checker's tests hold; a new borrowing construct that no program reaches, and a change the
walk does not count: review rule "compiler". Related:
[[guarantee-needs-its-mechanism]].
