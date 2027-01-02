---
name: a-borrow-outlives-its-source
description: The counting of lists (pull request K63) read a list from a place without a count of its own and kept it while code that could change the place ran; three shapes reached main, one inside an expression (2026-10-24), which the checker refuses since (M7), the name an arm binds, which holds a count of its own since, and an assignment in an else arm's block inside an expression (2026-10-25), which the checker's walk of M7 missed and refuses since; the counting of strings (pull request K78) reached main with a string's hole the walk held nothing of, refused since, and an interpolation of one hole that was the string itself, a new value since; the key of a list's SortBy (2026-11-01) changed the list it sorted through an instance, past the promise of F11 that rested on a lambda changing nothing it captures, and the sort holds the list it read with a count of its own since; the lowering of inline assembly (pull request K520) found the place of an output into a path of fields of a block where its operand stood and held it across the place of another output and across a later operand whose call gave the variable another block (2026-11-13), and finds it after the call since; a field passed to a `mut` parameter and read before a call that assigns it through the instance, a call of the chain that a call that waits lets in or a direct call (2026-11-15), takes a count since, and so does one read before a hole whose text a `Text()` of the program makes, in an append in place and in an interpolation (2026-12-13, issue K811); the compiler written in Kurz borrowed a string across an assignment in an arm of a postfix `else` inside the expression (2026-12-15, pull request K831's round), and says `not supported` to such an assignment since, and a list across a change of it in such an arm by a member or a write of an item (2026-12-15, the rounds of pull requests K836 and K839), refused since too; a borrow names what keeps its source unchanged while it is used, and a walk that checks it names every statement that changes a place
metadata:
  type: feedback
---

The emitter of pull request K63 counts the holders of a list's block, and a value read from a
variable, a field or an item is borrowed: no count is raised for the read, since the place still
holds one (`compiler/README.md`, the counting paragraph). A borrow is sound only while nothing can
change the place it came from. Seven shapes in which something could reached `main`:

- **Inside one expression.** `G(xs, F(mut xs))`: `G`'s first argument is read as a borrowed
  pointer, then `F` runs and gives `xs` a new block, and `G` receives a freed one. The emitter held
  the borrowed arguments of a call with a `mut` slot of its own, which covered `Fill(mut a, a)` and
  missed the call around it, `with` and an index. The review of pull request K63 found them, and
  they went to issue 39 at the review cap. Such a read is a
  compile error since (record, section 4; reference M7), so the checker refuses the places M7 lists and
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
  of M7 (pull request K64) counted the `mut` arguments in an arm's statements as changes and not an
  assignment or a `mut` method, so `Sum` was given a block the assignment freed. Built on
  2026-10-25, the program ended with `error: index-out-of-range` at `Sum`'s read: the freed block
  had been given out again for the arm's list of one item. The review of pull request K64 found it,
  at the cap; it is a compile error since, `changed-while-held`, as
  Rust's E0506, and since pull request K65 the walk counts an assignment, a `mut` method and a `mut`
  argument in a statement of the arm's block, nested statements among them.
- **Inside an interpolation (two shapes).** Pull request K78 counted strings and freed them at zero, and a hole of a
  string was the string itself, read without a count: the walk of M7 gave an interpolation's holes
  nothing it held, on the reading that each hole is made text where it stands, which no type but a
  string breaks. `"{s}{F(mut s)}"`, with a string of 524288 bytes made while the program runs and an
  `F` that assigns its `mut` parameter, ended with the exit code 139 on `main` on 2026-10-29: the
  join read the block `F`'s assignment had given back to the system. `G("{s}", F(mut s))` did the
  same where `G` read the bytes, since an interpolation of one hole was the string itself. The review
  of pull request K78 found the first, at the cap; the second was found while the first was built.
  A hole of a string holds what it read until the interpolation is made,
  so the first is `changed-while-held`, as Rust's `format!` borrows its arguments,
  and an interpolation of one hole is a new value with a count of its own, as `format!` gives one.
- **Through a key of `SortBy`.** `SortBy` (X8) held the place of its list while its keys ran, on the
  promise of F11 that a lambda changes nothing it captures. Pull request K181 gave classes their
  methods, and a lambda may change what an instance
  it captured holds (#K110), so a key could assign the field that holds the list: `b.Items.SortBy(x =>
  b.Reset(x))`, where `Reset` assigns `Items = [0]`. On `main` on 2026-11-01 the program ended with
  the exit code 139 under the fenced allocator, and under the plain one it printed the items of the
  freed block. It was found while a thread of pull request K181's review was read. The list a sort
  reads takes a count of its own across the keys since, and a key's change stands (X8). The other
  `mut` members of a list, a map and a hasher make their arguments before they take the place (M4);
  `SortBy` is the one member that runs a program's code while it holds a place.
- **Through the place of an `asm` output.** Pull request K520 lowered inline assembly (R11) and found each output's place
  where its operand stood. A data type in a relation of inheritance, or a recursive one, is a block the variable points
  to, and the place of a path of its fields is found by copying the block, which lets go of the one the variable held; so
  two outputs into two fields of one such value, and an output into such a path beside a later operand whose call gave
  the variable another block, stored into freed memory. The review of pull request K520 found it (its high, on issue 39),
  and the fenced program `AsmPlaces` of `ListTests`, which holds both, ended with the system's signal on `main` before
  pull request K527. Since pull request K527 the place of a variable or of a path is found when the output is stored, after
  the call, and a variable a later operand's call changed is written as the call left it (R11); a place through a
  pointer, `*p` or `p[i]`, is still found where its operand stands, since no copy is made to find it.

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

One more was found on 2026-11-16, before it reached `main`, by a probe of pull request K554: **a message
half built in its callee's heap across an argument that waits.** A message was built in the heap its callee
allocated in at that moment, taken before the arguments ran, and each crossing argument was copied into it
as it was evaluated. In `b.Sum([10, 20, 30], s.Get())` the wait for `s.Get()` let `b` run a message that
crashed it, and the restart freed its later heaps and emptied its first, under the copy of the list. Under
the fenced allocator the run ended with the exit code 139; without it the program printed `7` where `67` is
right. The first fix built a heap of its own only where an argument after one that crosses can wait; the
review of the same pull request found the heap still taken before a wait in the first crossing argument or
in one before it, `b.Sum(s.Get(), [10, 20, 30])` to an actor that had crashed once, whose crash during the
wait emptied it under the message (exit code 139 under the fence). Since then, where any argument can wait
(`SemanticModel.CanWait`, read from the checker's `Calls`), the message is built in a heap of its own and
copied into the callee's heap when it is queued, as Erlang copies a message at its send; a crash of the
caller before the queueing frees that heap. The fenced programs `actor-crash-wait-fenced` and
`actor-crash-wait-first-fenced` of `ListTests` hold the crash, and `actor-end-wait-fenced` the end of the
callee, which frees its heap whole, its first page with it, since the table of slots and generations of
section 6 (2026-11-16): the copy then goes into the caller's heap, as the runtime's `ActorHeap` gives it
for a reference that finds no actor, and the queueing raises `actor-gone`.

One more was found on 2026-12-13, in the reading of the round of pull request K806: **a hole whose
text a `Text()` method of the program makes.** In the append in place `text = "{text}{d}"` of that
change, and in `t = "{text}{d}"`, which `main` had, the hole `{text}` read the bytes of a field
through a `mut` parameter, and the hole `{d}` ran `Doc.Text()`, which assigned that field, so the
block the first hole read lost its last holder before the append read its count or the interpolation
copied it: both runs ended with the exit code 139 under the fenced allocator (issue K811). `Calls`
counted the call `{d.Text()}`, which kept the same program clean, and not the method a hole runs to
make its text. Since then a hole whose value runs a `Text()` of the program as it is made text counts
as a call: an instance of a class, a value of a data type, an interface or a type parameter whose type
declares one, and a list, a map, a nullable or a `data` value whose text holds such a value
(`MadeByText` and `TextRuns` in `Semantics/Checker.Reads.cs`). The fenced programs
`text-hole-append-fenced`, `text-hole-fenced` and `text-hole-kinds-fenced` of `ListTests` hold them.
The reading of the round of pull request K812 (2026-12-14) found two shapes that walk missed: it marked
a data type read before it read the type arguments, so that `Box<Doc>` after `Box<int>` in one value
was never read, and it had no arm for a weak reference; each ended with the exit code 139 under the
fenced allocator. The type arguments are read at each use and the fields once for each data type
since, a weak reference is read as its target, and `text-hole-kinds-fenced` holds both.

One more was found on 2026-12-15, in the reading of the round of pull request K831: **the compiler
written in Kurz without the refusal of an assignment in an arm of a postfix `else`.** Stage 1 counts
its strings since pull request K831 and borrows a variable's and a field's string where it reads one: a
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

One more was found on 2026-12-15, in the readings of the rounds of pull requests K836 and 839: **a
change of a list in such an arm.** Stage 1 reads a list a variable holds with no count of its own where
the expression reads an item, a part, `Contains` or a call's argument, and `ArmAssigns` refused an
assignment there and no change of a list by `Add`, `AddRange`, `Insert`, `RemoveAt`, `Clear` or a
write of an item, which go through `ListPlace`: `Sum(xs, Find(2) else { NotFound => { xs.AddRange(more) ... } })`
gave `Sum` the block `AddRange` had freed as it grew the list, and an `Add` there did the same across
an item, a part and `Contains`; each ended with the exit code 139 under the fenced allocator, where the
C# compiler refuses it with `changed-while-held`. Since then `ListPlace` says `not supported` to a
change of a list a variable declared before such an arm holds, in that arm (`ArmAssigns`), which
checks of the same test block hold. Outside such an arm stage 1 went on building a change of the list the
expression read: `print(xs.Contains(xs.RemoveAt(0)))`, which the C# compiler refuses with
`changed-while-held`, printed `false` and `[2, 3]`, and with `ys = xs` before it `true`, `[2, 3]` and
`[1, 2, 3]`, one call with two answers by whether another value holds the list; no block is freed there,
since `RemoveAt` frees none. Pull request K868 (2026-12-17) refused the form the reading of the round of pull request
K861 named, an argument of a member's call whose target is the list, and left `Two(xs, xs.RemoveAt(0))`
and the other positions open (issue K844). Since 2026-12-25 stage 1 walks the statement's expression as
the C# checker does and finds `changed-while-held` for a `mut` argument and for a member that changes a
list or a map (`NothingHeld` in `compiler/kz/held.kz`), which its test block "a change of a value the
expression around it holds is changed-while-held (M7)" holds.

One more was found on 2026-12-29, beside issue K891: **a place, not a value, whose block nothing held.**
`held[0]?.Add(this)`, a `mut` method on an item of a list that a field holds, is given the item's address in
the list's block. The method's own body reached the field, `k.Drop()`, and gave it another list, which let go
of the block while the method still wrote into it; so did a list that grew, a map that grew or was replaced,
a path through a field that may be `null`, and `SortBy` on a list in the value a `mut` parameter names, whose
key replaced that value. Each ended with the exit code 139 under the fenced allocator in both compilers (issue
K1148), where the same place on a path from a `mut` parameter held its block since issue K888. Since then
the call holds the block, the list or the map its place stands in wherever a field of an instance or a `mut`
parameter names the value (`StandsIn` and `HoldBlocks` in `Emit/`, `IsReached` and `HoldAll` in
`compiler/kz/`), and takes the place once its arguments ran, so that a copy an argument's call stored keeps
its value. The test `The_place_a_mut_method_writes_into_outlives_the_value_it_stood_in` of `ListTests` holds the
shapes, and `SelfHostTests` the same program built by stage 1.

The count kept the block alive and said nothing to who read it: `k.Old = k.Items` in that method took one more
count of the block, and the method's next write reached the copy too. Since issue K891 the call sets a bit in the counts
of the blocks its place stands in, and a read that keeps the value copies a block with that bit (`Emitter.Marks.cs`,
`compiler/kz/kept.kz`). A place found once and written through afterwards is a borrow in both directions: what holds it
keeps the block alive and keeps it from being shared. `corpus/values/copy-while-changed.kz` and
`copy-while-changed-ways.kz` hold it.

Three more of the same call were found on 2026-12-29 by asking what else reaches the place while it runs (issues K1202, K1203 and K1208).
The value of a nullable field, `w.One?.Gone(w)`, has no block that the call could hold, so `w.One = null` in the
method let go of the string the method read after that, and the program ended with `allocation-failed` and the number the freed
memory held by chance: the call writes its place down, and the assignment leaves the value to it (`Emitter.Steps.cs`,
`compiler/kz/steps.kz`). A lookup the method made in its own map could move the entries under it: the call holds the entries where they are, as a
loop over the map does, and `A_read_inside_a_method_on_the_value_of_an_entry_rehashes_no_block_the_method_works_in` of `ListTests` holds that. And the count that kept a
list alive for the call made every write of another item in that time copy the list, so that the method wrote on into the old one:
a write tells the calls from the other holders by their mark. That was not enough while a read held the list too: a loop's bound
`w.Units.Count` and the subject of a `match` held it to the end of the loop and of the arms, and the first write inside copied it.
A count held longer than the read needs costs no crash but a copy, and here a lost write, so the read of a part lets go of the
way to it at once, in every program since issue K1211: `for i in 0..<store.Items.Count` copied a store's list at the first write
with no such call in sight, 16 MB for a list of 16 MB, and an argument `Two(store.Items.Count, store.Set(5))` did.
`corpus/values/writes-while-changed.kz` and `null-while-changed.kz` hold the writes and the `null`, and in `ListTests`
`A_change_made_while_a_method_works_beside_it_stands_and_a_null_there_leaves_the_method_its_value` each way a read can stand
around the write.

The next step of the same issue took the counts away where no code of the program runs between a read and its last use, as in
`store.Items[i] + store.Items.Count`. Such a borrow rests on a closed list of forms (`RunsNoCode` in `Emitter.Marks.cs`,
`PlainRead` in `compiler/kz/kept.kz`), so that a form nobody thought of keeps its count. The programs written for it, each
read once alone and once beside a call that replaces all the instance holds, found one that had never had a count (2026-12-29): the
C# compiler read the string of `Name.Bytes[f(s)]` before the index, and `f` gave the place another string, in a `mut` method
or by a `mut` argument (issue K1219). The checker took `Name.Bytes` for a list of its own, which holds nothing of `Name`, and
the emitter makes no such list where one byte is read. The string has a count there since, unless the index runs no code.
`A_read_gives_what_its_place_held_whether_or_not_code_runs_beside_it` of `ListTests` holds both.

The review of pull request K1217 found an address that outlived its list (2026-12-30). In `Use(Made(h.Buf.Pointer).Root.W, h)` the value `Made` gives
keeps the address, the read of a part of that value let go of its way as soon as it had the part, and the way held the list: `Use` gave `h.Buf`
another list and then read a freed block. Built by either compiler the program still printed its right numbers, since nothing had used the memory
again, and a build of the C# compiler with `--allocator fenced` showed the read by the signal it ended with. An address says nothing of the block it leads
into, so that what an expression which gives one read and made stays with the statement, however deep in a read it stands (`HoldForAddress` in
`Emitter.Marks.cs` and in `compiler/kz/kept.kz`). `PointerKept` of `ListTests` holds the forms, built by both compilers.

The statement was not the only end such a hold met (issue K1281, the same day). `Use(ready ? h.Buf.Pointer : other.Buf.Pointer, h)` let go of the list
where the side ended, before `Use` ran, since each branch lets go of what it read: a side, an arm of a `match` or of an `else`, the right side
of `??`, what stands behind `?.` and a `break`, in both compilers. What an address leads into goes from the branch to the statement
around it, in a place that says whether that way was taken (`Outlive`), and `PointerGiven` of `ListTests` holds each of them, with a call
that uses the freed memory again, since most of them printed the right byte while nothing did. A hold that ends with a scope is asked at
every scope a value can leave with what it leads into, not at the one where the first defect was found. The question found the third
such end at once (issue K1287): the variable that takes a keyword's expression slot is a statement the compiler writes, whose end let go of the
list before the template ran.

The same day showed that the receiver of a `mut` method is such a read (issue K1282). `one.A.Up(Reset(mut one))` wrote into the
instance `Reset` had freed, in both compilers. In the C# compiler `one?.Up(Cleared(mut one))` and `all[0]?.Up(mut all)` wrote into a value
that was no longer there; the one written in Kurz said `not supported` to both. The C# checker asked whether the type of the held value is copied, and took a copy for one that the method writes into: a copy keeps
a read right and a write wrong. The call holds the instance since, and the other two are `changed-while-held` for every type.
The first correction then refused every argument that read an item beside a `mut` method on another item, `units[0]?.Hit(units[1])`,
which had been built and was right for each list but one a variable holds. A test of an earlier piece named it: a refusal that stands for a
freed read is held against the programs that were right before it, and where the two values may differ, a count takes its place.
A list's own `Add` had the other place: `one.Ns.Add(Reset(mut one))` found its list after the argument and changed the new instance, right in
memory and beside a `mut` method of the program with the same body that changed the old one (issue K1304). An answer on the place of a method's
receiver is held against the library's members as well, and a correction that takes the instance earlier takes a count with it.
The compiler written in Kurz took no count of a value read by the name of a `mut` parameter while code that names the place through an
instance ran, `Sum(xs, Dropped(k))` where `xs` is the place of the field `k.Ns` (issue K1288): its refusal reads names, and the field has another name there.
Its first correction counted in every statement that runs code. Every result was right, and an append through a `mut`
parameter copied its text at each turn, 40000 of them in 8.7 ms for 0.2 ms, as the C# compiler had done since issue K811 where a hole of the
append runs a call: a count makes a block shared, so that a correction that adds one is measured on a loop that writes, too.

Pull request K1165 met one between the emitted code and the runtime (2026-12-29). The runtime copies the value a
child threw into a block of the supervisor's heap, which the message of the block `on crash` names. The emitted
function read the value into the block's `c`, freed that block of memory at once and let go of `c` at the end.
An `escalate` crashes the supervisor after that, and the runtime copied the value for that crash out of the
freed memory, through a string and a list that nothing held. Where two blocks in a row read their `Reason`,
the second read zeros or the program ended with the system's signal, in every build and on one thread too; a
second block that does not read it hid the defect, but for the fenced run of `actors/block-escalate-twice.kz`.
The emitted function asks the runtime what was decided (`Escalates`), and then frees the memory or leaves it in
place with the value held once more. The runs by hand before had missed it: their fence left out the first edit
of `ListTests.Fence`, so that freed blocks of up to 256 KiB stayed readable. A fence for a run by hand takes
every edit of that function.

**Why:** a borrow is a claim about every path from the read to the last use, and the claim was
checked only for the paths the author thought of. A program that frees nothing never shows the
defect; one whose freed blocks are given out again shows it as wrong output, not as a crash.

**How to apply:** every construct of the emitter that reads a place and keeps what it read past a call or a statement names what keeps the place unchanged: the checker's refusal within one expression (M7,
`Semantics/Checker.Reads.cs`), an interpolation's holes among them, and in the compiler written in Kurz its refusal of an assignment and of a change of a list in an arm of a postfix `else` inside an expression
(`ArmAssigns`), and its own walk of what an expression holds (`NothingHeld`), no state outside a function that holds a list or a string (R13), the count a loop holds of its collection (C6), the place of an `asm` output
into a variable or a path of fields found after the call, when the output is stored (R11), the count the name an arm binds holds, the count `Add` takes of its item before its list grows (`rows.Add(rows[0])`, which
is allowed), the count a lambda's environment takes of each value the lambda reads (F15), the count the read of a field of a class instance takes, held to the statement's end (`InstanceField` in
`Emit/Emitter.Classes.cs`), so that a call on a handle the field holds keeps that handle while its arguments give the field another (pull request K243), and the count the emitter takes of a read of a copied type that the
checker marks as met by a change, a function value beside `Swap(mut f)` (`SemanticModel.IsHeldCopy`), and the count `SortBy` takes of the list it read while its keys run, and the count a read of a `mut` parameter takes
where a call after it in the expression, a hole whose text a `Text()` method makes among them, can reach the field it names (`Calls` in `Semantics/Checker.Reads.cs`), and the heap of its own a message is built in where
any of its arguments can wait, which no crash or end of the callee frees, and the block of a thrown value, which the emitted code of a block `on crash` leaves to the runtime where the block escalates (`Escalates`). A
construct that has none takes a count of what it read. A promise of another rule that no code can reach the place, F11's for a lambda, is no such name: a later rule can open a way to it, as K2's methods did, so every
member that runs a program's code while it holds a place is listed (`SortBy`, X8). Each such construct of the C# compiler has a line in a fenced program of `ListTests` (an allocator that makes every freed block
inaccessible), where a read after the free ends the run with the system's signal; stage 1's fenced programs are those of strings and of lists that `SelfHostTests` runs under that allocator, for a construct of stage 1
that takes a count, the count an item's read takes (`ListItem`) among them, and the checks of its test block of the refusal (`ArmAssigns`) hold the refusal alone. A refusal of the checker names every form that changes a
place, a `mut` argument, a `mut` method on a variable or a path of fields, an assignment, in every place a statement can stand inside an expression, each with a refused case and an allowed one. Gate: `compiler-tests` for
the shapes those programs and the checker's tests hold; a new borrowing construct that no program reaches, and a change the walk does not count: review rule "compiler". Related: [[guarantee-needs-its-mechanism]].
