# 22. Parallel work

A `parallel` block runs its statements at once, as rayon's `join` in Rust runs its two closures and
C#'s `Task.WhenAll` the tasks started together (§6, "Parallel work"; issue 525, the owner, 2026-11-13,
comment 6850177383, Q1, "View + parallel block (Recommended)", and the answers of comments 6850539472
and 6853074945, each rule marked as it stands). This chapter holds the block (Z1 to Z8, and Z15 for the
deadline of a `within` block around it) and section 6's other form, the parallel view `xs.Parallel()` (Z9 to Z14).

### Z1 (decided, §6) `parallel { ... }`

`parallel`, where a statement starts and before a block that opens on its line (C1), is a `parallel`
block, whose statements run at once (§6, "Forms", Q1). Anywhere else `parallel` is a name, as the words
of section 6 are (§6, 2026-11-13, issue 519, Q10); a keyword named `parallel` is `keyword-redefined`
(J9). Any statement may stand in the block, a loop, a block and a `parallel` block among them, and the
block stands wherever a statement does *(assumed: the record's "its statements", read in the product
pass of issue 525, comment 7249734733)*. Each statement of the block, the one statement of a block of
one among them, runs as the block of an `attempt` runs (U46), on the scheduler's threads, with a heap of its own into which what it takes
is deep-copied at its start, an instance it takes with `move` handed over as Z5 says, and the caller's heap takes over that heap at the block's end, so that
the values the statements declare stand after it with no copy (§6, "Reads and memory", the owner,
2026-11-29, issue 525, comment 7253577417, Q13 asked again, "Copy in, take over out (Recommended)");
the caller waits on the statements in the order they are written. A check in one statement says nothing
in another (N2), and what each shows holds after the block, which ends only where every statement ran to
its end (N3) *(assumed: N3 read with this rule, issue 962)*. An actor a statement spawns is the
statement's child and ends with it, in a block of one statement too, so that a call of it after the
block is `actor-gone` (§6, "Reads and memory", the owner, 2026-11-29, issue 525, comment
7254363008, "Ends with it (Recommended)"). This build says `not supported` to a `return`, `break` or
`continue` that would leave a statement, a jump inside a lambda or a loop of the statement staying that
lambda's or loop's (issue 525, comment 7253279135, Q14, "not supported (Recommended)").

Case: [parallel/two-statements.kz](../corpus/parallel/two-statements.kz)
```kurz
int Sum(int x, int y) {
    parallel {
        a = x * 2
        b = y + 1
    }
    return a + b
}

// the block is no scope: the names its statements declare stand after it
parallel {
    c = 2
    d = 3
}
print(c + d)
print(Sum(2, 2))
```

Case: [parallel/word-is-a-name.kz](../corpus/parallel/word-is-a-name.kz)
```kurz
// `parallel` is a word only before a block where a statement starts
parallel = 3
print(parallel)
```

Case: [parallel/values-cross.kz](../corpus/parallel/values-cross.kz)
```kurz
List<int> Doubled(List<int> items) {
    mut ys = List<int>()
    for x in items {
        ys.Add(x * 2)
    }

    return ys
}

// the lists the statements make stand after the block with no copy
xs = [1, 2, 3]
parallel {
    a = Doubled(xs)
    b = Doubled([7])
}

print(a.Count + b.Count)
print(a[2] + b[0])
print(xs.Count)
```

Case: [parallel/actor-before.kz](../corpus/parallel/actor-before.kz)
```kurz
actor Counter {
    mut int count = 0

    pub int Bump(int amount) {
        count = count + amount
        return count
    }
}

// an actor spawned before the block crosses into the statements by its reference, and keeps running after them
k = spawn Counter()
parallel {
    a = k.Bump(3)
    b = k.Bump(4)
}

if a > b {
    print(a)
} else {
    print(b)
}

print(k.Bump(9))
```

Case: [parallel/spawn-ends.kz](../corpus/parallel/spawn-ends.kz)
```kurz
actor Worker {
    pub int Get() => 7
}

// an actor a statement spawns is the statement's child and ends with it, as one the block of an `attempt` spawns
parallel {
    w = spawn Worker()
    b = 2
}
print(w.Get() + b)
```

Case: [parallel/spawn-ends-one.kz](../corpus/parallel/spawn-ends-one.kz)
```kurz
actor Worker {
    pub int Get() => 7
}

// the one statement of a block of one runs as a child too, and an actor it spawns ends with it
parallel {
    w = spawn Worker()
}
print(w.Get())
```

Case: [parallel/known-beside.kz](../corpus/parallel/known-beside.kz)
```kurz
class Name(string Text)

Name? Found(int n) {
    if n > 5 {
        return null
    }

    return Name("a")
}

// the statements run at once, so the check of the first one says nothing in the second
void Go(int n) {
    got = Found(n)
    parallel {
        if got == null {
            throw "none"
        }

        print(got.Text)
    }
}

Go(9)
```

Case: [parallel/fall-unhooks.kz](../corpus/parallel/fall-unhooks.kz)
```kurz
// the crash of a call of the chain, which runs on top of the code that waits on the block's first statement, takes the reply of
// the second statement off its message too: that statement ends after the code's stack went back to the system, the pool full
actor Sleeper {
    pub void Nap(int i) {
        if i >= 0 {
            Environment.Sleep(20ms)
        }
    }
}

actor Helper {
    pub int Ask(Napper napper) {
        Environment.Sleep(100ms)
        return napper.Boom()
    }
}

actor Napper {
    pub void Outer(Helper helper) {
        me = this
        parallel {
            a = helper.Ask(me)
            b = Late()
        }

        print(a + b)
    }

    pub int Boom() {
        xs = [1]
        return xs[5]
    }
}

int Late() {
    Environment.Sleep(200ms)
    return 1
}

for i in 0..<70 {
    s = spawn Sleeper()
    send s.Nap(i)
}

h = spawn Helper()
n = spawn Napper()
send n.Outer(h)
Environment.Sleep(400ms)
print("done")
```

### Z2 (assumed, §6) The block is no scope

The block is no scope, unlike every other block (§3, "Lifetimes"): the variables its statements
declare stand after it, to the end of the block around it (§6, "Forms", Q1). A statement declares, by
`name = value` (V8) or by a declaration (V1), the names no variable before the block holds, at its own
level, a `parallel` block at that level among it; a variable declared in a block inside the statement
is that block's alone *(assumed: what section 8's `name = expression` gives a statement of the block,
which no answer named, §6, "Forms")*. In the top-level code the names the block declares are
variables of its outermost level, which a top-level function does not declare (F16). Where two
statements declare one name at their own level, the first written declares it and the second's
`name = value` assigns the first's variable, which is `capture-assign` at the second (Z4), whether or
not the first is `mut`, and a second declaration with `mut` or a type, `mut a = 2` or `int a = 2`, is
`redeclared` at the second (V9), one error in each form *(assumed: the build's reading, which section
8's `name = expression`, Z4 and V9 give and a test of its checker holds)*; a name a statement declares
in a block or a lambda inside it is that statement's own, beside a statement written after it that
declares the same name at its own level, while in a block or a lambda of a statement written after one
that declares the name at its own level, `name = value` assigns that statement's variable,
`capture-assign` (Z4, F11), and a read of the name is `sibling-read` (Z3) *(assumed, §6: the build's
reading)*.

Case: [parallel/two-statements.kz](../corpus/parallel/two-statements.kz)

Case: [parallel/values-cross.kz](../corpus/parallel/values-cross.kz)

Case: [parallel/same-name.kz](../corpus/parallel/same-name.kz)
```kurz
// of two statements that declare one name, the first declares it and the second assigns the first's variable
parallel {
    mut a = 1
    a = 2
}
print(a)
```

### Z3 (decided, §6) `sibling-read`

A statement that reads a variable another statement of the same block assigns is the compile error
`sibling-read`, at the read, since the statements run at once (§6, the owner, 2026-11-13, issue 525,
comment 6850539472, "Compile error (Recommended)"; assumed: the name, which the question did not ask).
A read in a block, a lambda or a `parallel` block of the statement counts, and so does a read of a name
that a statement written after it declares. A statement that needs another's value stands after the
block.

Case: [parallel/sibling-read.kz](../corpus/parallel/sibling-read.kz)
```kurz
// the second statement reads `a`, which the first assigns, while both run at once
parallel {
    a = 2
    b = a + 1
}
print(b)
```

### Z4 (assumed, §6) A statement assigns no variable of another

A statement assigns no variable declared before the block or by another statement of it, as a lambda
assigns none around it (F11): an assignment of one, a change through a path from it and passing it as
`mut` are `capture-assign`, at the change *(assumed: what section 4's rule that a lambda cannot assign
the variables around it, 2026-10-02, gives a statement of the block, which no answer named, §6,
"Forms")*. A variable the statement declares is its own and changes as any variable does.

Case: [parallel/assigns-before.kz](../corpus/parallel/assigns-before.kz)
```kurz
// a statement runs beside the others and assigns no variable declared before the block
mut total = 0
parallel {
    a = 2
    total = 3
}
print(total + a)
```

Case: [parallel/same-name.kz](../corpus/parallel/same-name.kz)

### Z5 (decided, §6) What a statement takes

A statement takes values that reach no mutable class instance, immutable class instances and actors'
references freely, and a mutable class instance from before the block, or a value that reaches one,
only after `copy` at its use, the argument of a call, which makes a deep copy where the statement runs,
or, in one of the block's statements, after `move`; a read with neither word is `capture-needs-word`,
once for each variable, at its first such read, by section 6's rule of what crosses between actors (U12)
(§6, "What a body may change", the owner, 2026-11-13, issue 525, comment 6850177383, Q4, "Actor crossing
rule (Recommended)", and comment 6850539472, "At the use in the body (Recommended)"). Beside the deep
copy each statement takes at its start (Z1), `copy` copies the statement's copy again where it stands,
as before an argument of any call *(assumed, §6: the reading of Q4 beside Q13 asked again)*, and `move`
hands the one statement it stands in the instance the caller held, with no copy, and ends the variable at
the block: a read of it after the block is `used-after-move`, naming the line of the `move` (§6, "What a
body may change" and "Reads and memory", the owner, 2026-12-03, issue 717, comment 7372016977, "No copy,
as Rust"), and so is a read of it in another statement of the block, written before the moving one or
after it *(assumed, §6: Q2 of the product pass of issue 717, comment 7373993787)*, while in the moving
statement a read with neither word before its `move` is `capture-needs-word`, the word standing at each
use *(assumed, §6: item 6 of the product pass of issue 717, comment 7373993787, a reading of the build)*.
A read with neither word, of a variable whose value needs one, in a statement written before the moving
one is `capture-needs-word` and `used-after-move` at that read, in that order, and of two statements that write `move` of one variable the one written first takes it, each
other `move` being `used-after-move` at its line, naming the `move`s written before it (§6, the owner,
2026-12-04, issue 39, comment 7406616704, Q10 of the product pass of comment 7394845821, "The build's
order, stated", against another order; the question gave neither option a cost of its own). A read of a
variable whose value needs no word, or one in a statement written after the moving one, is
`used-after-move` alone *(assumed, §6: a reading of the build, which Q10 asked nothing of)*. A `move` in
a statement of a block nested in a statement, of a variable declared before the outer block, takes the
variable through the outer statement, which takes it with `move` from the code around the outer block,
so that the variable ends at the outer block *(assumed, §6: a reading of the build, which no answer
named)*. A `move` in a statement of a block inside a loop, of a variable declared before the loop, is
`used-after-move` at that `move`, at compile time, whatever the count of rounds, since a round after the
first reads the moved variable, as U12 reads a `move` in a loop's body that does not assign the variable
again, and what a body that assigns it again gives is U12's rule *(assumed, §6: the point of comment 6897444564 that the answers left
standing, as U12 marks it)*. A block the moved
instance shares with other code, its count above one, is deep-copied into the statement's heap at the
block's start, what the instance holds alone moving with no copy (§6, "Reads and memory", comment
7374631941, "Walk at start"). The moved instance's own block is such a block where a list, a field or a
`weak` reference holds it too, its strong count then more than one or its weak count more than the one
its strong counts hold together: the statement changes a copy, the other
holder keeps the instance as it was, and a holder the moved value's region reaches is ended with the
variable, so that a read of it after the block is `used-after-move` (U12) (§6, the owner, 2026-12-04,
issue 39, comment 7406616704, Q14 of the product pass of comment 7394845821, "Copied whole, as built",
against refused and kept in place). So of the holders of a block copied at the block's start, the
instance's own or one it shares, those the moved value's region reaches are ended, and those it does not
reach, values that cross with no word and so join no region (U12, §6, 2026-11-15, Q2), as a list of
numbers or a string does, keep the block as it was and stand after the block *(assumed, §6: what the
regions of U12 give the holders of a copied block, a reading of the build)*. In such a copy a `weak` reference of the moved instance points at the
copy of its target, and reads `null` in the statement where the moved instance does not hold its target,
while the target stays where it was (§6, the owner, 2026-12-04, issue 39, comment 7406616704, Q23 of comment 7396567255, "`null`, a rule of
Z5", against a walk of the weak references in place). A fall of the caller's actor while the statement runs waits for the statement's end (§6,
"Reads and memory", comment 7374069728, "Fall waits, as Rust"), at the cost of a restart delayed by the
rest of the statement's run, the actor running nothing meanwhile, and of `callee-crashed` for a call of
the crashed actor from the statement (comment 7374116490); a statement that does not end holds the fall
and the restart for as long as it runs, the rule naming no bound *(assumed: what "Fall waits" gives a
statement that does not end, which no answer named)*. Apart from the rule
stand the limits of this build: it says `not supported` to a statement that names `this`, a
field, a method or a property of the type around it, to a value that reaches a pointer or a view, and to
a value no word makes cross or that the build does not copy, as it does for the block of an `attempt`
(U47), and to `move` of the variable a `for` loop around the block declares; it hands the instance with no copy
in the top-level code alone, and in the code of an actor or of a statement of a `parallel` block, which
runs as an actor's child, a block nested in a statement and a function a statement calls among it, whose
fall's wait it does not build, it deep-copies what `move` takes into the statement's heap and lets go of
the caller's instance, the variable ended as the rule says; and it deep-copies an instance of a class
with derived classes, a map, a `data` value held in a block and a `weak` reference that the moved
instance reaches, as it copies a block another value holds, a `weak` reference copied as the rule
says (U12).

Case: [parallel/needs-copy.kz](../corpus/parallel/needs-copy.kz)
```kurz
class Cart(mut int Items)

int Count(Cart c) => c.Items

// a statement takes the mutable instance `cart` with `copy` before it, and bare it is the error
cart = Cart(2)
parallel {
    n = Count(copy cart)
    m = cart.Items
}
print(n + m)
```

Case: [parallel/copy-crosses.kz](../corpus/parallel/copy-crosses.kz)
```kurz
class Cart(mut int Items)

data Box(int Size)

int Grow(Cart c) {
    c.Items = c.Items + 1
    return c.Items
}

// a value crosses with no word, and `copy` gives a statement a deep copy of the instance
cart = Cart(2)
box = Box(5)
parallel {
    n = Grow(copy cart)
    m = box.Size
}
print(n + m)
print(cart.Items)
```

Case: [parallel/list-copied.kz](../corpus/parallel/list-copied.kz)
```kurz
class Cart(mut int Items)

int Grow(List<Cart> items) {
    c = items[0]
    c.Items = c.Items + 1
    return c.Items
}

// a list of mutable instances crosses into a statement only after `copy`, and the change the statement makes stays in its copy
carts = [Cart(1)]
parallel {
    n = Grow(copy carts)
    m = 0
}
print(n + m)
print(carts[0].Items)
```

Case: [parallel/move-gives-back.kz](../corpus/parallel/move-gives-back.kz)
```kurz
class Cart(mut int Items)

Cart Grow(move Cart c) {
    c.Items = c.Items + 1
    return c
}

// `move` hands the statement the instance `cart` held, which it changes and gives back as the value it declares
cart = Cart(2)
parallel {
    grown = Grow(move cart)
    m = 1
}
print(grown.Items + m)
```

Case: [parallel/move-used-after.kz](../corpus/parallel/move-used-after.kz)
```kurz
class Cart(mut int Items)

int Count(Cart c) => c.Items

// the statement took `cart` with `move`, so the variable ends at the block
cart = Cart(2)
parallel {
    n = Count(move cart)
    m = 1
}
print(n + m)
print(cart.Items)
```

Case: [parallel/move-sibling-read.kz](../corpus/parallel/move-sibling-read.kz)
```kurz
int Total(move List<int> items) => items.Count

// one statement takes `xs` with `move`, and another statement of the block reads it: a list of numbers reaches no mutable class instance, the value Z5 asks a word for, so the read's one error is `used-after-move`
xs = [1, 2, 3]
parallel {
    n = Total(move xs)
    m = xs.Count
}
print(n + m)
```

Case: [parallel/move-in-actor.kz](../corpus/parallel/move-in-actor.kz)
```kurz
class Cart(mut int Items)

Cart Grow(move Cart c) {
    c.Items = c.Items + 1
    return c
}

// a statement in the code of an actor takes the instance with `move` too, and gives it back changed
actor Worker {
    pub int Run() {
        cart = Cart(2)
        parallel {
            grown = Grow(move cart)
            m = 1
        }

        return grown.Items + m
    }
}

w = spawn Worker()
print(w.Run())
```

Case: [parallel/move-list-grows.kz](../corpus/parallel/move-list-grows.kz)
```kurz
class Cart(mut int Items)

class Bag(mut List<Cart> Items)

int Grow(Bag b) {
    b.Items.Add(Cart(5))
    b.Items.Add(Cart(6))
    b.Items.Add(Cart(7))
    first = b.Items[0]
    first.Items = first.Items + 1
    return b.Items.Count + first.Items
}

// the statement grows the list of the instance it took with `move`, past the room the list had, and changes its first item, through a parameter and a variable with no `mut`, as a `mut` field changes through every reference (K2)
bag = Bag([Cart(1)])
parallel {
    n = Grow(move bag)
    m = 0
}
print(n + m)
```

Case: [parallel/move-shared-block.kz](../corpus/parallel/move-shared-block.kz)
```kurz
class Owner(string Name)

class Tool(mut int Uses)

class Hammer(int Weight) : Tool

data Tree(int Key, Tree? Left)

class Bag(mut List<int> Numbers, mut Map<string, int> Counts, mut Tool Kit, Tree Shape, Owner Boss, mut weak Owner? Keeper)

List<int> Use(move Bag b) {
    b.Numbers.Add(9)
    b.Counts["a"] = (b.Counts["a"] ?? 0) + 5
    b.Kit.Uses = b.Kit.Uses + 1
    return [b.Numbers.Count, b.Counts["a"] ?? 0, b.Kit.Uses, b.Shape.Key, b.Keeper?.Name.Bytes.Count ?? 0]
}

// the statement changes its copy of the list `xs` holds too, which keeps its items, and a map, an instance of a class with derived classes, a tree and a `weak` reference move with the instance, each read into a place of its own of the list the statement gives
xs = [1, 2]
bag = Bag(xs, Map<string, int>(), Hammer(1, 4), Tree(7, null), Owner("ann"), null)
bag.Keeper = bag.Boss
parallel {
    terms = Use(move bag)
}
print(terms)
print(xs)
```

Case: [parallel/move-weak-outside.kz](../corpus/parallel/move-weak-outside.kz)
```kurz
class Owner(string Name)

class Bag(mut int N, mut weak Owner? Keeper)

int Use(move Bag b) => b.N + (b.Keeper?.Name.Bytes.Count ?? 0)

// a `weak` reference of the moved instance whose target the instance does not hold reads `null` in the statement, and the target stays where it is
boss = Owner("ann")
bag = Bag(1, null)
bag.Keeper = boss
parallel {
    n = Use(move bag)
    m = 0
}
print(n + m)
print(boss.Name)
```

Case: [parallel/move-in-statement.kz](../corpus/parallel/move-in-statement.kz)
```kurz
class Cart(mut int Items)

Cart Grow(move Cart c) {
    c.Items = c.Items + 1
    return c
}

// a block inside a statement takes the instance with `move` through the statement, which takes it with `move` from the code around the block, and gives it back changed, the copy this build takes in a statement, a limit of Z5 the output does not tell from the instance
cart = Cart(2)
parallel {
    parallel {
        grown = Grow(move cart)
        m = 1
    }
}
print(grown.Items + m)
```

Case: [parallel/actor-before.kz](../corpus/parallel/actor-before.kz)

### Z6 (decided, §6) A statement's error case

Section 5's unwrap rule holds at the block as at a call: where a statement's call gives a case of its
error side that the statement does not keep, the case leaves the function around the block (O1), the
statements before the failed one still run and one written after it that has not started stays
unstarted; where two statements fail, the case of the earliest leaves (§6, "A body's error case", the
owner, 2026-11-13, issue 525, comment 6850177383, Q6, "Unwrap, earliest item (Recommended)", and
comment 6850539472, "Keep both (Recommended)") *(assumed: that the earliest statement is the one
written first, a reading the record marks as not put to the owner)*. The block starts every statement
where it starts, so that none stays unstarted, and the values of the other statements are let go of
before the case leaves *(assumed: that statements which run at once (Z1) all start with the block, as
the tasks of `Task.WhenAll` are started together, a reading of the build not put to the owner)*. On a
target with one thread every statement runs too (Z8).

Case: [parallel/earliest-case.kz](../corpus/parallel/earliest-case.kz)
```kurz
data NotFound
data Denied

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

int | Denied Check(int id) {
    if id == 1 {
        return 1
    }
    return Denied
}

// the statement before the failed ones still runs, and of the two that fail the case of the one written first leaves
int | NotFound | Denied Both(int id) {
    parallel {
        print("runs")
        a = Check(id)
        b = Find(id)
    }
    return a + b
}

match Both(2) {
    int n => print(n)
    NotFound => print("not found")
    Denied => print("denied")
}
```

Case: [parallel/leave-lets-go.kz](../corpus/parallel/leave-lets-go.kz)
```kurz
data Denied(string Why)

List<int> | Denied Load(int n) {
    if n > 0 {
        return [n, n]
    }

    return Denied("no {n}")
}

// the statements that ran to their end let go of their lists, and of the two that fail the one written later lets go of its case
int | Denied Both() {
    parallel {
        xs = Load(2)
        ys = Load(0)
        zs = Load(3)
        ws = Load(-1)
    }

    return xs.Count + ys.Count + zs.Count + ws.Count
}

match Both() {
    int n => print(n)
    Denied d => print(d.Why)
}
```

### Z7 (decided, §6) A statement that crashes

A statement's exception is the caller's own, at the block, once the other statements stopped: the
caller's actor crashes with it, its supervisor handles it and the log line names the statement's
place, a second exception is dropped, and a crash leaves before another statement's error case (§6, "A
body that crashes", the owner, 2026-11-13, issue 525, comment 6850177383, Q7, "Caller's actor crashes
(Recommended)", and comment 6853074945, "The crash, as Rust (Recommended)"); where two statements crash,
the exception of the one written first is raised *(assumed: as `await Task.WhenAll` raises the first
task's, a reading of the build not put to the owner)*. In the top-level code the
program ends with the exception at the statement's line, as a crash of the top-level code does
*(assumed: the record's "as if the body's code were its own", read in the product pass of issue 525,
comment 7249734733)*. "Once the other statements stopped" is a wait, not a cancel: the block waits for
every other statement to end, as rayon's `join` waits for its other closure before it raises a panic
again, and each runs to its end, since every statement starts with the block (Z6) and section 6 runs a
started body to its end ("Stopping, and the deadline"), and on a target with one thread, where the
statements run one after another, since every statement runs there after one that crashes (Z8); what
they did stays done, a line they printed, a call they made and a `send` among it, and the values they
declared die with the caller's crash *(assumed: the build's reading, which waits on every statement in
the order they are written before it raises, takes over the heap of every statement that ran to its
end, whether it ended before the crash or after it, and frees the heap of each that did not)*. The one statement
that does not run to its end is a statement that the deadline of a `within` block around the block stops (Z15). A caller that has to
live writes the block inside `attempt` (U46).

Case: [parallel/crash.kz](../corpus/parallel/crash.kz)
```kurz
// a statement's exception is the caller's own, at the statement's line
mut xs = List<int>()
xs.Add(1)
parallel {
    a = 1
    b = xs[1]
}
print(a + b)
```

Case: [parallel/crash-in-attempt.kz](../corpus/parallel/crash-in-attempt.kz)
```kurz
xs = [1, 2]

// a statement's exception is the code's own, so `attempt` around the block holds it as `Crashed`
v = attempt {
    parallel {
        a = xs[0]
        b = xs[5]
    }

    return a + b
} else {
    Crashed c => -1
}
print(v)
```

Case: [parallel/crash-before-case.kz](../corpus/parallel/crash-before-case.kz)
```kurz
data Denied

int | Denied Check(int id) {
    if id > 5 {
        return id
    }

    return Denied
}

// a statement's crash leaves before another statement's error case, the case's statement written first
int | Denied Both(List<int> items) {
    parallel {
        a = Check(1)
        b = items[5]
    }

    return a + b
}

match Both([1]) {
    int n => print(n)
    Denied => print("denied")
}
```

Case: [parallel/deadline-two-statements.kz](../corpus/parallel/deadline-two-statements.kz)
```kurz
start = instant.Now
xs = [1]

// two statements that the deadline both stopped give one `call-timeout` at the block's line; of a statement the deadline stopped
// and one that crashed, the first in the written order is raised (Z7): the block's `call-timeout` where the stopped one is written
// first, the crash at its own line where the crashing one is. A loop that no deadline stopped would end by the clock after 3
// seconds, a bound of this case and not of the language, and the last line would read `false`
v = attempt {
    within 100ms {
        parallel {
            while start.Elapsed < 3s {
            }

            while start.Elapsed < 3s {
            }
        }
    }

    return "ran on"
} else {
    Crashed e => "{e.Reason.Kind} {e.Place.Line}"
}
print(v)
u = attempt {
    within 100ms {
        parallel {
            while start.Elapsed < 3s {
            }

            a = xs[5]
        }

        print(a)
    }

    return "ran on"
} else {
    Crashed e => "{e.Reason.Kind} {e.Place.Line}"
}
print(u)
t = attempt {
    within 100ms {
        parallel {
            b = xs[5]
            while start.Elapsed < 3s {
            }
        }

        print(b)
    }

    return "ran on"
} else {
    Crashed e => "{e.Reason.Kind} {e.Place.Line}"
}
print(t)
print(start.Elapsed < 2s)
```

### Z8 (decided, §6) A target with one thread

On a target with one thread, AVR, an ESP32 with one core and WebAssembly, the block runs its statements
one after another on the caller's thread, with no speed and no error (§6, "A target with one thread",
the owner, 2026-11-13, issue 525, comment 6850177383, Q10, "Run one by one (Recommended)"). There every
statement runs, one written after a statement whose error case leaves among them, and then the case of
the earliest leaves (Z6), as on many threads (§6, "A target with one thread", the owner, 2026-12-01,
issue 39, comment 7316469315, "All still run (Recommended)", against statements after a failed one
never starting, an option whose cost is a program that prints one thing on one thread and another on
many). So too every statement runs after one that crashes, and then the crash leaves (Z7), as on many
threads, where every statement has started, for the reason of the answer of 2026-12-01 on an error
case, a program that prints the same on one thread and many (§6, "A target with one thread", the owner,
2026-12-02, issue 39, comment 7348389166, "All still run (Recommended)", against the crash leaving at
once, the statements after it never starting; the cost is the work of the statements after a crash on
such a target, whose results nobody receives and whose effects stay, as the work of a running body after
a failure is). A run with `threads: 1` on a machine of many threads, as the runner runs a case marked
`// threads: 1` (chapter 0), counts as a target with one thread (§6, "A target with one thread", the
owner, 2026-12-04, issue 39, comment 7406616704, Q5 of the product pass of comment 7404855596, "It counts
as one", against a `No case:` line here with the case of such a run under Z1; the question gave neither
option a cost of its own), and there a statement that waits, on a `parallel` block of its own among it,
lets the statements after it run meanwhile, one at a time *(assumed, §6: a reading of the build, which no
answer named)*.

Case: [parallel/nested-beside.kz](../corpus/parallel/nested-beside.kz)
```kurz
// a `parallel` block in a statement beside another statement, on one thread: the second statement runs to its end while the code
// around the block waits on the first, whose statement waits on its own block, and the wait on the second finds it answered
parallel {
    parallel {
        a = 1
    }
    z = 2
}
print(a + z)
```

### Z9 (decided, §6) `xs.Parallel()` and its members

`xs.Parallel()`, on a list, is its parallel view: `Select`, `Where` and `OrderBy` give a view, and
`ToList()`, `ForEach`, `Sum`, `Min`, `Max`, `Any`, `All`, `Aggregate` and a `for` loop read it, as rayon's
`par_iter()` and PLINQ's `AsParallel()` read theirs (§6, "Forms" and "What a view gives", the owner,
2026-11-13, issue 525, comment 6850177383, Q1 and Q2, and comment 6850539472, "Keep both
(Recommended)"). A member keeps the meaning of section 4's member of its name, and where section 4
has none, LINQ's *(assumed: the readings of the product pass of issue 525, comment 7250308116)*:
`Select(selector)` gives each item's result, `Where(test)` the items the test passes, `ToList()` a
`List<T>`, `ForEach(action)` runs the action for each item, `Sum()` adds the items and
`Sum(selector)` each item's result, of a number type, as a list's `Sum` adds them (X12), 0 for a
view with no items and overflowing as `+` does (T4, T5), `Any(test)` is `false` and
`All(test)` `true` for a view with no items, and `Aggregate` takes the two of C#'s three forms that
have no result selector, as a list's does (X12): `Aggregate(func)` folds the items from the first, a `T?`, `null` for a view with no items,
and `Aggregate(seed, func)` folds them from the seed, whose type the result takes (§6, "Forms", the
owner, 2026-11-29, issue 626, comment 7258003647, Q-D, "C#'s two forms"). A call of the third form, a
seed, a function and a result selector, fits neither and is `argument-mismatch` at the line of the
call, as a call that fits none of a list's member's forms is (X12) *(assumed, §6: the build's
reading)*. This build adds the items
of `Sum` and folds those of `Aggregate` in the items' order on the caller's thread (Z10), so that a
floating-point sum, and a fold whose function is not associative, give what a list's give; in what
order a view on the scheduler's threads adds and folds them is open (§14), the fold's options a fold on
one thread or a function that joins the values of two splits *(assumed, §6: what Z10's order gives
`Sum` and `Aggregate`, not put to the owner)*. `Min()` and `Max()` give the least and the greatest item, and `Min(selector)`
and `Max(selector)` the least and the greatest of the items' results, of a type a sort orders and
ordered as a sort orders it (X8), as a `T?`, and with a selector as the nullable type of the
selector's result, `null` for a view with no items, as Rust's
`Iterator::min` gives an `Option<T>` (§6, "What a view gives", the owner, 2026-11-29, issue 525,
comment 7253279135, Q16) *(assumed: the two forms, as `Sum` has them and as LINQ's `Min` has them, the reading of the product pass of issue 525, comment 7250308116)*.
`Sum` of a type that is no number, and `Min` or `Max` of a type no sort orders, an `enum` that numbers
none aside, is `type-mismatch`, as a list's is (X12), and `Min` or `Max` of such an `enum`, items or
values of the selector, is `enum-number`, as a list's is (X12) *(assumed, §6: X12's reading for a
list, not put to the owner)*. `Min()`, `Max()` and `Aggregate(func)` of a nullable item type are
`type-mismatch` at the line of the call, as a list's are (X12) *(assumed, §6: X12's reading for a view,
from the reason of the owner's answer of issue 39, comment 7316469315, "Refuse, as Min/Max")*, while a
selector whose result is nullable stays Z13's `not supported`.
A member the view does not have is `unknown-name` (V10). A read holds the list the view was opened
on, through each `Select`, `Where` and `OrderBy` between, and each list a body of the view captures,
while its arguments run, as a call of a list's member holds the list (M7), so an argument that changes
one of those lists, a seed of `Aggregate` that passes it as `mut` among them, is `changed-while-held`
*(assumed, §6: M7's reading of a view's read, which no answer named)*. This build says `not supported`
to `Sum` of a type narrower than 32 bits or of `decimal` *(assumed: limits of this build, not put to
the owner)*.

Case: [parallel/view-sum.kz](../corpus/parallel/view-sum.kz)
```kurz
xs = [1, 2, 3, 4]

// a view's bodies run where it is read, at `Sum` here, and a sum is the same whatever order the bodies finish in
print(xs.Parallel().Where(x => x % 2 == 0).Select(x => x * 2).Sum())
print(xs.Parallel().Sum(x => x - 1))
```

Case: [parallel/view-any-all.kz](../corpus/parallel/view-any-all.kz)
```kurz
xs = [3, 5, 8]
none = List<int>()

// `Any` and `All` test the items, and `Aggregate` folds them from its seed or from the first item, as a list's does (X12), here a sum and a product, which no order of the items changes
print(xs.Parallel().Any(x => x > 7))
print(xs.Parallel().All(x => x > 3))
print(xs.Parallel().Aggregate(0, (a, b) => a + b))
print(xs.Parallel().Aggregate((a, b) => a * b) ?? -1)
print(none.Parallel().Aggregate((a, b) => a + b) ?? -1)
```

Case: [parallel/view-to-list.kz](../corpus/parallel/view-to-list.kz)
```kurz
xs = [1, 2, 3]

// `Select` gives each item's result and `ToList()` a `List<T>` of the results, whose count and sum no order changes
ys = xs.Parallel().Select(x => x * x).ToList()
print(ys.Count)
print(ys.Sum())
```

Case: [parallel/view-min-max.kz](../corpus/parallel/view-min-max.kz)
```kurz
xs = [4, 1, 7]
none = List<int>()
words = ["fig", "pear", "apple"]

// `Min` and `Max` give the least and the greatest value as a `T?`, and `null` for a view with no items
print(xs.Parallel().Min() ?? -1)
print(xs.Parallel().Max(x => x * 2) ?? -1)
print(none.Parallel().Min() ?? -1)
print(words.Parallel().Max() ?? "none")
```

Case: [parallel/view-min-nullable.kz](../corpus/parallel/view-min-nullable.kz)
```kurz
List<int?> ys = [null, 1]

// a view's `Min` of items that may be null is refused, as a list's is: its `null` would not tell a view with no items
print(ys.Parallel().Min() ?? -1)
```

Case: [parallel/view-min-enum.kz](../corpus/parallel/view-min-enum.kz)
```kurz
// a view's `Min` compares an enum's values by their numbers, as a list's does, and `Color` numbers none of its values
enum Color { Red, Green }

xs = [Color.Red, Color.Green]
m = xs.Parallel().Min()
print(m)
```

Case: [parallel/view-no-member.kz](../corpus/parallel/view-no-member.kz)
```kurz
xs = [1, 2]

// a parallel view has the members Z9 names, and `Count` is none of them
print(xs.Parallel().Count())
```

Case: [parallel/view-aggregate-forms.kz](../corpus/parallel/view-aggregate-forms.kz)
```kurz
xs = [1, 2]

// `Aggregate` takes `func`, or `seed` and then `func`, as a list's does, and an argument of another name fits no form
print(xs.Parallel().Aggregate(start: 0, func: (a, b) => a + b))
```

Case: [parallel/view-aggregate-type.kz](../corpus/parallel/view-aggregate-type.kz)
```kurz
xs = [1, 2]

// from a seed, the function takes the seed's type and an item and gives the seed's type, and this lambda takes two `int`s
print(xs.Parallel().Aggregate("", (int a, int b) => a + b))
```

Case: [parallel/view-seed-changes-list.kz](../corpus/parallel/view-seed-changes-list.kz)
```kurz
int Reset(mut List<int> ys) {
    ys = [100, 200]
    return 0
}

mut xs = [1, 2, 3]
// the read holds `xs` while its seed runs, as `xs.Aggregate` holds it, and the seed gives `xs` another list
print(xs.Parallel().Where(x => x > 1).Aggregate(Reset(mut xs), (a, b) => a + b))
```

Case: [parallel/view-seed-changes-capture.kz](../corpus/parallel/view-seed-changes-capture.kz)
```kurz
int Reset(mut List<int> ys) {
    ys = [100, 200]
    return 0
}

mut zs = [5]
// the read holds `zs`, which a body captures, while its seed runs, and the seed gives `zs` another list
print([1, 2, 3].Parallel().Where(x => x > zs.Count).Aggregate(Reset(mut zs), (a, b) => a + b))
```

Case: [parallel/view-sum-overflow.kz](../corpus/parallel/view-sum-overflow.kz)
```kurz
xs = [2147483647, 1]
// a view's sum keeps the item type and overflows as `+` does
print(xs.Parallel().Sum())
```

### Z10 (decided, §6) Where a view is read

A view's bodies run where it is read, as a PLINQ query runs where it is enumerated, and a second
read of one view is a compile error, section 12's check of single use (§6, "What a view gives", the
owner, 2026-11-13, issue 525, comment 6850177383, Q2, "Lazy, run at read"), whose id stays the
proposed `chain-read-twice` of the product pass of issue 525, comment 7250308116: no case raises it,
since this build reads no view twice. A read's own arguments,
the seed of `Aggregate` among them, run before it, as a call's arguments do (D11), and so before any
body of the view runs, while each body is made where it stands, in the order written *(assumed: what
"run at read" gives a read's arguments, which no answer named; §6)*. This build reads a view
in the expression that makes it, before one of its members or as the collection of a `for` loop, and
says `not supported` to a view that stands anywhere else, a variable's value, an argument or a result
among them, so that no view is read twice *(assumed: how this build reads the rule, as Z1 reads the
block's, not put to the owner, in the place of the compile error `chain-read-twice` at a second read
that the product pass of issue 525, comment 7250308116, proposed)*. It runs the bodies one after
another on the caller's thread, each member's over the items in their order, so that what a program
prints is one of the orders a run at once can give and the view gives no speed (issue 525, comment
7250308116, Q15 (a), which the owner chose in comment 7253279135, "Caller's thread, as Q13
(Recommended)"; section 6, "Threads"). `Any` and `All` end at the first item that decides, as a
list's do in X12's case `strings/list-query-calls.kz`, and run no body past it *(assumed: how this
build reads Q15 (a), not put to the owner)*.

Case: [parallel/view-run-order.kz](../corpus/parallel/view-run-order.kz)
```kurz
xs = [3, 5, 8]

// this build runs the bodies one after another on the caller's thread, in the items' order, so that a fold that joins strings gives them in that order, and `Any` ends at the first item its test passes
print(xs.Parallel().Aggregate("", (acc, x) => "{acc}{x}"))
xs.Parallel().ForEach(x => print(x))
print(xs.Parallel().Any(x => {
    print(x)
    return x > 4
}))
```

Case: [parallel/view-for-loop.kz](../corpus/parallel/view-for-loop.kz)
```kurz
xs = [1, 2]

// a `for` loop reads a view, and the bodies run where the loop reads it, here one after another in the items' order
for n in xs.Parallel().Select(x => x * 2) {
    print(n)
}
```

Case: [parallel/view-seed-first.kz](../corpus/parallel/view-seed-first.kz)
```kurz
int Seed() {
    print("seed")
    return 0
}

xs = [1, 2]

// the seed is an argument of the read, so it runs before the read, and the body of `Where` runs where the view is read
print(xs.Parallel().Where(x => {
    print("where {x}")
    return x > 0
}).Aggregate(Seed(), (a, b) => a + b))
```

### Z11 (decided, §6) The order of the results

A read gives each result as its body finishes, so that the order changes from run to run, as PLINQ
gives its results without `AsOrdered()` (§6, "What a view gives", the owner, 2026-11-13, issue 525,
comment 6850539472, "Finish order"). A program that needs an order sorts the results with
`OrderBy(keySelector)`, as LINQ's `OrderBy` sorts a PLINQ query's, by the key the function gives for
each item, stably, as `SortBy` sorts a list (X8) *(assumed: the reading of the owner's words "but it
supports .ORderBy or smth", §6, and its stable sort, a reading of the product pass of issue 525,
comment 7250308116)*, and a key of a type that has no order is `type-mismatch`, as `SortBy`'s is, and
a key of an `enum` that numbers none `enum-number`, as a list's `OrderBy` key is (X12), where its
nullable form, as every nullable key, is Z13's `not supported` *(assumed, §6: X12's reading for a view,
the build's)*. A member after `OrderBy` keeps its order: `Select` and `Where` give their results in it,
and `ToList` and a `for` loop read them in it, as a PLINQ query keeps the order of its `OrderBy` where
it is enumerated or made a list, and `ForEach` runs its action in it, where PLINQ's `ForAll` keeps no
order *(assumed, §6: not put to the owner, and for `ForEach` this build's own reading)*.

Case: [parallel/view-order.kz](../corpus/parallel/view-order.kz)
```kurz
xs = [3, 1, 2]

// a read gives the results in the order the bodies finish, and `OrderBy` sorts them by a key
for n in xs.Parallel().Select(x => x * x).OrderBy(y => y) {
    print(n)
}

ys = xs.Parallel().OrderBy(x => -x).ToList()
print(ys[0])

// `OrderBy` sorts stably: items of equal keys keep the order the sort before it gave them
zs = [41, 12, 31, 22].Parallel().OrderBy(x => x).OrderBy(x => x % 10).ToList()
print(zs[0])
print(zs[1])
print(zs[2])
print(zs[3])
```

Case: [parallel/view-order-key-enum.kz](../corpus/parallel/view-order-key-enum.kz)
```kurz
// a view's `OrderBy` orders by a key's numbers where the key is an enum, and `Color` numbers none of its values
enum Color { Red, Green }

xs = [1, 2]
ys = xs.Parallel().OrderBy(x => Color.Red).ToList()
print(ys.Count)
```

Case: [parallel/view-order-key-unordered.kz](../corpus/parallel/view-order-key-unordered.kz)
```kurz
// a view's `OrderBy` orders its keys by `<`, which does not order a class
class Box(int V)

xs = [1, 2]
ys = xs.Parallel().OrderBy(x => Box(x)).ToList()
print(ys.Count)
```

### Z12 (decided, §6) What a body takes

A body takes values that reach no mutable class instance, immutable class instances and actors'
references freely, and a mutable class instance, or a value that reaches one, captured or as its
item, only after `copy` at its use, which makes a deep copy each time
the body runs, so that no change a body makes to its copy reaches another item; a read with no word
is `capture-needs-word`, once for each variable, at its first such read, by section 6's rule of what crosses between actors
(U12), and an item is held to the rule too, since a list may hold one instance twice (§6, "What a
body may change", the owner, 2026-11-13, issue 525, comment 6850177383, Q4, "Actor crossing rule
(Recommended)", comment 6850539472, "At the use in the body (Recommended)", and comment 6850649852,
"Per item, always") *(assumed: that the word for an item stands at its use too, §6)*. A body is a
lambda, so that an assignment of a variable it captured is `capture-assign` (F11), and a `move` of its
item or of a variable it captured, which every item's body would take, is `move-reachable` (U12; §6,
"Ids"). This build says
`not supported` to a body that names `this`, a field, a method or a property of
the type around it, to a body that is no lambda written at the call, and to a value that reaches a
pointer or a view, that no word makes cross or that the build does not copy, as it does for a
statement of a `parallel` block (Z5) *(assumed: limits of this build, as Z5's, not put to the owner)*.

Case: [parallel/view-copy.kz](../corpus/parallel/view-copy.kz)
```kurz
class Cart(mut int Items)

// a parameter not marked `mut` keeps the `mut` fields of the class instance it holds assignable, as through every reference (section 4)
int Grow(Cart c) {
    c.Items = c.Items + 1
    return c.Items
}

carts = [Cart(0), Cart(1)]

// a body takes its item, a mutable instance, after `copy`, and the change it makes to its copy reaches no item of the list
print(carts.Parallel().Sum(c => Grow(copy c)))
print(carts[1].Items)
```

Case: [parallel/view-needs-copy.kz](../corpus/parallel/view-needs-copy.kz)
```kurz
class Cart(mut int Items)

carts = [Cart(1), Cart(2)]

// a body takes its item, a mutable instance, only with `copy` before it
print(carts.Parallel().Sum(c => c.Items))
```

Case: [parallel/view-capture-assign.kz](../corpus/parallel/view-capture-assign.kz)
```kurz
mut n = 0

// a body is a lambda, so that it assigns no variable it captured
print([1, 2].Parallel().Sum(x => {
    n = x
    return x
}))
print(n)
```

### Z13 (decided, §6) A body's error case

Section 5's unwrap rule holds at the read as at one call: where a body gives a case of its error side
that the read does not keep, the case of the earliest item in the input's order leaves the caller,
and the items after it that have not started stay unstarted (§6, "A body's error case", the owner,
2026-11-13, issue 525, comment 6850177383, Q6, "Unwrap, earliest item (Recommended)"). This build
says `not supported` to a body of `Select`, `OrderBy`, `Sum`, `Min` or `Max` whose result is a union, whose cases it
does not take out at the read *(assumed: a limit of this build, not put to the owner)*, at the
member, so that such a body raises no `unlisted-case` (O3) at the read, which takes no case out. The
other members take no such limit: `Where`, `Any` and `All` take a test that gives a `bool` and
`ForEach` an action that gives none, and the result of `Aggregate`, of its seed's type or of the
items', is the read's own, whose error cases leave as a call's do, so that top-level code that keeps
none of them is `unlisted-case` (O9) *(assumed, §6: this build's reading, not put to the owner)*.

No case: this build gives no body an error case to take out, and the O9 reading of the result of `Aggregate` is a call's `unlisted-case`, which O9's cases show.

### Z14 (decided, §6) A body that crashes

A body's exception is the caller's own, at the read, once the other bodies stopped: the caller's
actor crashes with it, its supervisor handles it, the log line names the body's place, and a second
exception is dropped (§6, "A body that crashes", the owner, 2026-11-13, issue 525, comment
6850177383, Q7, "Caller's actor crashes (Recommended)"). In the top-level code the program ends with
the exception at the body's line, as a crash of the top-level code does *(assumed: as Z7 reads the
record's "as if the body's code were its own" for the block)*. On the caller's thread (Z10) the
exception is that of the first crashing body the read runs, since the read ends at it and no body after
it runs: each member runs its body over every item before the member after it runs its own, a member
before an `OrderBy`, or with none, and the key selector of an `OrderBy` over the items in the input's
order, and a member after it over the items in Z11's order, so that the exception is that of the first
member whose body crashes, at its earliest crashing item in that member's order *(assumed, §6: the
build's reading, which a run of the build shows)*; which exception a view on the
scheduler's threads keeps is open (§14), the first in time or the earliest item's *(assumed, §6: what
Z10's order gives a crash, not put to the owner)*. A caller that has to live writes the
form and its read inside `attempt` (U46).

Case: [parallel/view-crash.kz](../corpus/parallel/view-crash.kz)
```kurz
xs = [0, 1]
ys = [10]

// a body's exception is the caller's own, at the line of the body's statement that crashes, which is not the line that reads the view
print(xs.Parallel().Sum(i => {
    return ys[i]
}))
```

### Z15 (decided, §6) A `within` block's deadline stops the statements

A `within` block (U38) bounds the statements of a `parallel` block inside it,
`within 2s { parallel { ... } }`, one form for one bound (§6, the `within` bullet, the owner,
2026-12-04, issue 39, comment 7406997097, Q22a, "The `within` block around it"). A statement that still runs at the deadline stops
at its first wait or turn of a loop after it, the deadline checked at each wait and at each turn of a
loop (Q22b, "At its first wait or turn of a loop after the
deadline"). A statement that is not stopped and ends past the deadline, as one whose loop stands in a
function it calls does, such a loop running to its end or to its first wait (§6, the owner, 2026-12-08, issue 39, comment
7519822150, "As built"), raises nothing: the block gives its statements' values, and `call-timeout` is
raised only where a statement was stopped or dropped (§6, the owner, 2026-12-08, issue 39, comment
7524666027, Q-a, "Nothing raised, as built", against `call-timeout` at the block's end), and where the deadline met a statement's
message at its queueing *(assumed in §6)*. The code that runs the block gets `call-timeout`, raised at the block's line, as a call past
a `within` deadline raises it, so that an `attempt` around it takes it; what the stopped statements
changed is dropped with them, an actor one spawned ends with it, and a message one sent stays sent
(Q22c, "`call-timeout`, as `within`"; §6, "Reads and memory"). A statement that waits when the deadline
passes stops there: each wait of the runtime takes the smaller of its own bound and the deadline, a
socket's in the poller, a sleep, one on the pool of threads for blocking calls, one for a child process,
which is killed, a call's and a `cached` read's, so that a read with no bound of its own ends at the
deadline too and a socket's own bound holds no block past it, and the cut wait stops the statement, the
block raising `call-timeout` at its line, never an `IoError` that an `else` in the statement takes (§6, the
owner, 2026-12-11, issue 750, comment 7615190478, "Ends at deadline (Recommended)", against the wait's own
bound ending it, and comment 7624109333, Q1, "call-timeout, stopped", Q2, "Every within", and Q3,
"Return; kill the child"; U38). A wait cut in the block of an `attempt` in a statement, or in a function that block calls,
raises `call-timeout` at the line of the call that waits, inside the called function too, to that `attempt` (U46, U49), which takes it as a crash, and the statement goes on *(assumed in §6: as built, taken at its lean by
the instruction of comment 7543506745 through the reading of issue 39, comment 7635109698, 34)*. A turn learns of the deadline by a flag
that a timer sets when the deadline passes, a load and a branch at the turn, so that a statement stops as
much after the deadline as the timer is late (§6, the owner, 2026-12-08, issue 39, comment 7519822150,
"Flag set by a timer", against a read of the clock at each turn and at every 1024th turn). The child of a
`fork` made through C (R16), which has none of its parent's threads, starts no thread for its deadlines: a
timer of the kernel sends a signal there whose handler sets the flag, and the parent keeps its thread (§6,
the owner, 2026-12-09, issue 749, comment 7545195842, "Mix: thread, kernel timer in a forked child"). Each statement
is emitted twice, with the test of the flag and without it, and the function of the statement's message
picks the copy by whether a deadline is set *(assumed: where the copy is picked is the build's reading,
which the answer does not name)*, so that a statement of a `parallel` block outside every `within` block pays nothing at a
turn ("Two copies, zero cost", against a compare and a branch at each turn everywhere and against a test
only where the block is written inside a `within` block of its own function). The turns that test the
flag are those of the loops written in the statement itself; a loop in a function it calls, in a lambda,
in the standard library or in the runtime runs to its end or to its first wait ("As built", against a
second copy of every function a statement reaches and against a test in every loop of every program).
A `within` block reaches a `parallel` block through an `attempt` and not through an actor: a `parallel` block in the block of
an `attempt` inside the `within` block takes on the deadline as one in a called function does, and the `parallel` blocks of a
called actor stay outside it, the `within` block bounding that call and its wait (U38) and none of the turns of those blocks'
loops (§6, the owner, 2026-12-08, issue 39, comment 7524666027, Q-b, "Through attempt, not actors"). On one
thread too no statement of such a block is dropped by the caller's deadline, and the caller gets `call-timeout` at its wait (U38;
§6, the owner, 2026-12-11, issue 39, comment 7618949822, "Fix: actor untouched (Recommended)"), where the reply has no answer
when the caller reads its deadline, a reply that has its answer then keeping it (U36) *(assumed in §6: the caller reads its
deadline at the turn of the scheduler that fires the timer of its reply, a turn firing its timers before it runs any message,
a result set after that firing, by a message of the same turn among them, raising `call-timeout` and one set before it
kept, the build's)*.
In the child of a `fork` the signal of the kernel's timer is 40, a real-time signal, a flag's block of 64
bytes is one layout in the parent and in the child, which keeps the child's timer with the flag, and the
timer runs by a clock that `advance` does not move (§6, the owner,
2026-12-11, issue 749, comment 7615190813, "One 64-byte layout (Recommended)" and "Both as built (Recommended)").
The cost of that signal: in such a child a program's own wait through C (R16) that the kernel does not start again
after a handler, `poll`, `select`, `clock_nanosleep`, `epoll_pwait` or a call on a socket with a timeout among them,
can end with `EINTR` while a statement of a `parallel` block under a `within` block runs, as under any handler of a
signal in C, and the runtime does not change for it (§6, the owner, 2026-12-11, issue 39, comment 7631804714, Q12 of
the product pass of comment 7631800525, "State the cost (Recommended)").
*(assumed in §6: the deadline is the
block's, the smaller of it and the time the running message's chain has left, read once where the
`parallel` block starts, and a `parallel` block in a statement takes on its statement's; the timer is a
thread of its own beside the threads that run actors, on one thread too, at most 1 ms late beside what
the system adds to a sleep, where the system refuses that thread each turn reads the clock; in the child
of a `fork` the kernel's timer runs by the system's monotonic clock, `CLOCK_MONOTONIC`, and its signal is taken at the
child's first flag, a handler the program
installed for it through C replaced there and one it installs after that replacing the runtime's, so that
the flags of that child are set by nothing and its statements stop at no turn of a loop, a timer the system
refuses makes each turn read the clock, and a wait of the runtime that the signal ends is made again; the block
of an `attempt` and a guarded block in a statement are not the statement itself, and their loops test no
flag; its waits are
its calls, its sleeps (S28), the queueing of a call or of a `parallel` block's statements and every
other wait of the runtime (U38); a `within` block in a
statement bounds that statement's calls and waits, and its loops' turns keep the deadline of the block
around it; a `parallel` block in a
called function takes on the deadline as
one written in the `within` block itself does, the wait of an `attempt` inside the `within` block keeping no deadline of its own (U49); a statement whose message the
deadline dropped, or met at its queueing, raises at the block's line too; and where two statements did
not end, the one written first is raised (Z7), whether the deadline stopped it or it crashed.)* A statement
that ends on the `call-timeout` of a `parallel` block inside it counts as stopped, and the block around it
raises `call-timeout` at its own line, not at the inner block's (§6, the owner, 2026-12-09, issue 39,
comment 7543506745, "lets do the recommended for all questions", which takes question 25 (a) of comment
7529862319, as built), but for an inner block under a `within` of its own whose own bound passed before the deadline
around it, whose `call-timeout` stands at the inner block's line, the outer block's line standing where the deadline
around it passed first, equal bounds among them, as built *(assumed in §6: the sentence narrowed to the build,
Q13 of the product pass of issue 39, comment 7631800525, and which deadline passed first the build's reading)*. In the top-level code the block's `call-timeout` ends the process,
an instance a statement took with `move` with it; in the code of an actor, where this build copies such
an instance into the statement's heap, the copy goes with that heap *(assumed in §6)*.

Case: [parallel/deadline-loop.kz](../corpus/parallel/deadline-loop.kz)
```kurz
bool Spinning() => true

// a statement whose loop never waits stops at a turn of its loop once the deadline of the `within` block around its block passed, and
// the code that runs the block raises `call-timeout` at the block's line, which an `attempt` around it takes
v = attempt {
    within 100ms {
        parallel {
            while Spinning() {
            }

            b = 2
        }

        print(b)
    }

    return 0
} else {
    Crashed c => {
        print(c.Reason.Kind)
        print(c.Place.Line)
        1
    }
}

print(v)
print("after")
```

Case: [parallel/deadline-one-thread.kz](../corpus/parallel/deadline-one-thread.kz)
```kurz
// on one thread, which the statement's loop holds, the timer's own thread sets the statement's flag, and a turn of the loop stops there
n = 3
print(n)
within 100ms {
    parallel {
        for i in 0..<9223372036854775807 {
        }

        b = n
    }

    print(b)
}
```

Case: [parallel/deadline-wait.kz](../corpus/parallel/deadline-wait.kz)
```kurz
actor Napper {
    pub int Nap(duration d) {
        Environment.Sleep(d)
        return 1
    }
}

// a statement that waits on a call and one that sleeps stop where they wait once the deadline of the `within` block around their block
// passed, and the block raises `call-timeout` at its line, long before either wait would end
a = spawn Napper()
start = instant.Now
v = attempt {
    within 100ms {
        parallel {
            n = a.Nap(2s)
            Environment.Sleep(2s)
        }

        print(n)
    }

    return 0
} else {
    Crashed c => {
        print(c.Reason.Kind)
        print(c.Place.Line)
        1
    }
}

print(v)
print(start.Elapsed < 1s)
```

Case: [parallel/deadline-nested.kz](../corpus/parallel/deadline-nested.kz)
```kurz
bool Spinning() => true

// a `parallel` block in a statement takes on the deadline of the statement's block: its statement stops, the statement it stands in
// stops with it, and the block around raises `call-timeout` at its line
within 100ms {
    m = 1
    parallel {
        parallel {
            while Spinning() {
            }

            c = 1
        }

        b = 2
    }

    print(b + c + m)
}
```

Case: [parallel/deadline-fork.kz](../corpus/parallel/deadline-fork.kz)
```kurz
// The timer that sets the flag of a statement a deadline bounds is a thread of the process, and the child of a `fork` made through C
// has none of its parent's threads: it starts none, and a timer of the kernel sets its flags by a signal (Z15). The parent's first
// block starts the timer's thread, and once the deadline stopped its statement that thread sleeps with no flag left. The first child
// makes the flag of its statement after the `fork`, and arms a timer of the kernel for it. The statement of the last block calls
// `fork` itself, so that its flag stands at the `fork`, where the child arms a timer for what is left to the deadline. In
// each child the loop stops at a turn once the deadline passed, and the last block's statement in the parent, where no loop runs,
// ends. A loop that no deadline stopped would end by the clock after 3 seconds, a bound of this case and not of the language, and
// its line would read `ran on`
extern "C" {
    int fork()
    int getpid()
    int waitpid(int pid, int* status, int options)
    void _exit(int code)
}

int Fork() {
    mut int child = 0
    raw {
        child = fork()
    }

    return child
}

int Self() {
    raw {
        return getpid()
    }
}

void Leave() {
    raw {
        _exit(0)
    }
}

void Wait(int child) {
    raw {
        waitpid(child, null, 0)
    }
}

string Bounded() {
    start = instant.Now
    v = attempt {
        within 100ms {
            parallel {
                while start.Elapsed < 3s {
                }
            }
        }

        return "ran on"
    } else {
        Crashed c => "{c.Reason.Kind}"
    }

    return v
}

print("parent {Bounded()}")
first = Fork()
if first == 0 {
    print("child {Bounded()}")
    Leave()
}

Wait(first)
print("parent done")
parent = Self()
since = instant.Now
w = attempt {
    within 100ms {
        parallel {
            if Fork() == 0 {
                while since.Elapsed < 3s {
                }
            }
        }
    }

    return "ran on"
} else {
    Crashed c => "{c.Reason.Kind}"
}

if Self() != parent {
    print("child at the fork {w}")
    Leave()
}

Wait(-1)
print("parent at the fork {w}")
```

Case: [parallel/deadline-fork-no-thread.kz](../corpus/parallel/deadline-fork-no-thread.kz)
```kurz
// The child of a `fork` made through C starts no thread for its deadlines: the flag of a statement a deadline bounds is set there by
// the handler of the signal of a timer of the kernel, and the parent keeps the thread of its timer (Z15). After a block that its
// deadline stopped, each process prints what it holds: whether it has a thread beside its first, read from the count the system
// gives in `/proc/self/status`; whether a handler stands for the signal 40, which the build takes for those timers, read by
// `sigaction`; and whether the process has a timer of the kernel that sends that signal, read from the timers the kernel lists for
// the process in `/proc/self/timers`. The parent, which never arms such a timer, has the thread, no handler and no
// timer, after its block and at its end; the child has no thread, the handler and the timer, and its loop stopped at a turn, where
// a loop whose flag nothing set would end by the clock after 3 seconds, a bound of this case and not of the language, and its line
// would read `ran on`. The child's last block holds a statement that waits on a read of a socket no byte comes on, whose own bound is
// 300 ms (S9), under a deadline of 100 ms: the signal of the statement's timer comes while the thread waits in the poller, the
// runtime takes the interrupted wait as no event, and the wait ends at the deadline, which is the smaller of the two (U35), so that
// the block raises `call-timeout` no earlier than the deadline; a wait that the signal ended as a failure of the read would give the
// line another kind, and one that ran on to the read's bound would read `TimedOut`. The lines of the processes do not mix, since the
// parent waits for the child's end before its last line. Z15 alone is the subject; R16, S9 and U35 it passes through
extern "C" {
    int fork()
    int waitpid(int pid, int* status, int options)
    void _exit(int code)
    int open(byte* path, int mode, ...)
    long read(int fd, byte* bytes, long count)
    int close(int fd)
    int sigaction(int number, void* action, void* old)
}

// Whether the process has a thread beside its first: the count after `Threads:` in `/proc/self/status` is not 1. A file that
// cannot be read, or one with no such line, gives `false` for the parent, whose line then differs from the expected one.
bool Threaded() {
    path = "/proc/self/status\0"
    mut long count = 0
    raw {
        b = List<byte>.Allocate(8192)
        fd = open(path.Pointer, 0)
        if fd >= 0 {
            got = read(fd, b, 8192)
            close(fd)
            mut long i = 0
            while i + 9 < got {
                // `Threads:` and the tab after it
                if b[i] == 84 && b[i + 1] == 104 && b[i + 2] == 114 && b[i + 3] == 101 && b[i + 4] == 97 && b[i + 5] == 100 && b[i + 6] == 115 && b[i + 7] == 58 {
                    mut long j = i + 9
                    while j < got && b[j] >= 48 && b[j] <= 57 {
                        count = count * 10 + long(b[j]) - 48
                        j = j + 1
                    }
                }

                i = i + 1
            }
        }
    }

    return count > 1
}

// Whether a handler stands for the signal 40: the first word of the `struct sigaction` the system gives is not 0, the default.
bool Handled() {
    mut bool handled = false
    raw {
        old = List<byte>.Allocate(152)
        *Ptr<long>(old) = 0
        if sigaction(40, null, Ptr<void>(old)) == 0 {
            handled = *Ptr<long>(old) != 0
        }
    }

    return handled
}

// Whether the process has a timer of the kernel that sends the signal 40: a line `signal: 40/` among the lines the kernel writes for
// each timer of the process in `/proc/self/timers`. A kernel that writes no such file, one built without `CONFIG_CHECKPOINT_RESTORE`,
// gives `false` for the child, whose line then differs from the expected one.
bool Timed() {
    path = "/proc/self/timers\0"
    mut bool timed = false
    raw {
        b = List<byte>.Allocate(8192)
        fd = open(path.Pointer, 0)
        if fd >= 0 {
            got = read(fd, b, 8192)
            close(fd)
            mut long i = 0
            while i + 10 < got {
                // `signal: 40/`
                if b[i] == 115 && b[i + 1] == 105 && b[i + 2] == 103 && b[i + 3] == 110 && b[i + 4] == 97 && b[i + 5] == 108 && b[i + 6] == 58 && b[i + 7] == 32 && b[i + 8] == 52 && b[i + 9] == 48 && b[i + 10] == 47 {
                    timed = true
                }

                i = i + 1
            }
        }
    }

    return timed
}

string Held() => "handler {Handled()}, timer {Timed()}"

string Bounded() {
    start = instant.Now
    v = attempt {
        within 100ms {
            parallel {
                while start.Elapsed < 3s {
                }
            }
        }

        return "ran on"
    } else {
        Crashed c => "{c.Reason.Kind}"
    }

    return v
}

string | IoError Waited() {
    listener = TcpListener.Bind("127.0.0.1:0")
    client = TcpStream.Connect("127.0.0.1:{listener.Port}")
    server = listener.Accept()
    server.SetReadTimeout(300ms)
    start = instant.Now
    mut buffer = Bytes()
    got = match server.Read(mut buffer, 1) {
        int n => "{n}"
        IoError e => "{e.Kind}"
    }

    client.Close()
    return "{got}, past its bound {start.Elapsed >= 300ms}"
}

string Read() {
    within 100ms {
        parallel {
            line = Waited() else {
                IoError e => "failed {e.Kind}"
            }
        }

        return line
    }
}

string Cut() {
    start = instant.Now
    v = attempt {
        return Read()
    } else {
        Crashed c => "{c.Reason.Kind}, past the deadline {start.Elapsed >= 100ms}"
    }

    return v
}

print("parent {Bounded()}, thread {Threaded()}, {Held()}")
mut int child = 0
raw {
    child = fork()
}

if child == 0 {
    print("child {Bounded()}, thread {Threaded()}, {Held()}")
    print("child read {Cut()}")
    raw {
        _exit(0)
    }
}

raw {
    waitpid(child, null, 0)
}

print("parent ended, {Held()}")
```

Case: [parallel/deadline-through-attempt.kz](../corpus/parallel/deadline-through-attempt.kz)
```kurz
start = instant.Now

// a `within` block around an `attempt` bounds a `parallel` block in the block of that `attempt`, as it bounds one in a called
// function: the statement stops at a turn of its loop once the deadline passed, the block raises `call-timeout` at its line in the
// child of the `attempt`, whose `else` takes it, and the wait of the `attempt` itself, which has no deadline of its own, raises
// nothing in the code around it. A loop that no deadline stopped would end by the clock after 3 seconds, a bound of this case and
// not of the language, and the last line would read `false`
outer = attempt {
    within 100ms {
        v = attempt {
            parallel {
                while start.Elapsed < 3s {
                }

                b = 2
            }

            print("ran on")
            return b
        } else {
            Crashed e => {
                print(e.Reason.Kind)
                print(e.Place.Line)
                1
            }
        }

        print(v)
    }

    return 0
} else {
    Crashed e => {
        print(e.Reason.Kind)
        print(e.Place.Line)
        -1
    }
}
print(outer)
print(start.Elapsed < 2s)
```

Case: [parallel/deadline-called-function.kz](../corpus/parallel/deadline-called-function.kz)
```kurz
// a `within` block around a call of a function bounds a `parallel` block in that function: the statement stops at a turn of its
// loop once the deadline passed, and the function raises `call-timeout` at the block's line. A loop that no deadline stopped would
// end by the clock after 3 seconds, a bound of this case and not of the language, and the last line would read `false`
int Work() {
    start = instant.Now
    parallel {
        while start.Elapsed < 3s {
        }

        b = 2
    }

    print("ran on")
    return b
}

since = instant.Now
v = attempt {
    within 100ms {
        return Work()
    }
} else {
    Crashed c => {
        print(c.Reason.Kind)
        print(c.Place.Line)
        -1
    }
}
print(v)
print(since.Elapsed < 2s)
```

The case `parallel/deadline-called-actor-one-thread.kz` runs on one thread by the line `// threads: 1` of its header,
which a sample does not show.

Case: [parallel/deadline-called-actor-one-thread.kz](../corpus/parallel/deadline-called-actor-one-thread.kz)
```kurz
// on one thread a `within` block around a call on an actor bounds the call and no statement of the actor's `parallel` block: the
// loop holds the one thread past the deadline, the second statement runs after it as on worker threads, and the caller gets
// `call-timeout` at its wait, which the `attempt` takes
actor Worker {
    pub int Run() {
        start = instant.Now
        parallel {
            while start.Elapsed < 800ms {
            }

            b = 2
        }

        print("ran on")
        print(b)
        return b
    }
}

w = spawn Worker()
v = attempt {
    within 100ms {
        return w.Run()
    }
} else {
    Crashed c => -1
}
print(v)
```

Case: [parallel/deadline-called-actor.kz](../corpus/parallel/deadline-called-actor.kz)
```kurz
// a `within` block around a call on an actor bounds the call and no `parallel` block in the actor's method: the statement's loop,
// which ends by the clock after 800 ms, runs to its end in the actor, and the lines are the method's. What the caller gets is not
// this case's: `call-timeout` at the call, where another thread runs the actor and where one thread runs both (U38)
actor Worker {
    pub int Run() {
        start = instant.Now
        parallel {
            while start.Elapsed < 800ms {
            }

            b = 2
        }

        print("ran on")
        print(b)
        return b
    }
}

w = spawn Worker()
v = attempt {
    within 100ms {
        return w.Run()
    }
} else {
    Crashed c => -1
}
Environment.Sleep(2s)
if v > 2 {
    print(v)
}
```

Case: [parallel/deadline-longer-inside.kz](../corpus/parallel/deadline-longer-inside.kz)
```kurz
start = instant.Now

// a `within` block with a longer bound inside a statement does not put off the deadline of the statement's block: the `parallel`
// block inside it takes on the earlier deadline, its statement stops at a turn of its loop, the statement around it stops with
// it, and the outer block raises `call-timeout` at its line. A loop that no deadline stopped would end by the clock after 3
// seconds, a bound of this case and not of the language, and the last line would read `false`
v = attempt {
    within 200ms {
        parallel {
            within 5s {
                parallel {
                    while start.Elapsed < 3s {
                    }

                    c = 1
                }

                print(c)
            }

            b = 2
        }

        print(b)
    }

    return 0
} else {
    Crashed e => {
        print(e.Reason.Kind)
        print(e.Place.Line)
        1
    }
}
print(v)
print(start.Elapsed < 2s)
```

Case: [parallel/deadline-file-lines.kz](../corpus/parallel/deadline-file-lines.kz)
```kurz
void Spin(duration d) {
    since = instant.Now
    while since.Elapsed < d {
    }
}

// the loop over a file's lines written in a statement stops at a turn once the deadline of the `within` block around its block
// passed, as every loop written in a statement does: each of the 60 lines takes 50 ms in a function, whose own loop tests nothing,
// so that the loop would end after 3 seconds, a bound of this case and not of the language, and the last line would read `false`
int | IoError | InvalidUtf8 Read() {
    mut text = ""
    for i in 0..<60 {
        text = "{text}line {i}\n"
    }

    File.WriteAll("deadline-file-lines.txt", text.Bytes)
    within 100ms {
        parallel {
            for line in File.Open("deadline-file-lines.txt").Lines() {
                Spin(50ms)
            }

            b = 2
        }

        print("ran on")
        return b
    }
}

start = instant.Now
v = attempt {
    return Read() else {
        IoError => -1
        InvalidUtf8 => -2
    }
} else {
    Crashed c => {
        print(c.Reason.Kind)
        print(c.Place.Line)
        0
    }
}
print(v)
print(start.Elapsed < 2s)
File.Delete("deadline-file-lines.txt") else {
    IoError => throw
}
```

Case: [parallel/deadline-two-statements.kz](../corpus/parallel/deadline-two-statements.kz)

Case: [parallel/deadline-not-stopped.kz](../corpus/parallel/deadline-not-stopped.kz)
```kurz
// a statement the deadline does not stop raises nothing: the loop stands in a function the statement calls and tests no flag, so
// the statement ends past the deadline with its value, the block gives it, and the `attempt` around takes no `call-timeout`. The
// loop ends by the clock after 500 ms, a bound of this case and not of the language
int Slow() {
    start = instant.Now
    while start.Elapsed < 500ms {
    }

    return 2
}

since = instant.Now
v = attempt {
    within 100ms {
        parallel {
            a = Slow()
        }

        return a
    }
} else {
    Crashed c => {
        print(c.Reason.Kind)
        -1
    }
}
print(v)
print(since.Elapsed >= 400ms)
```

Case: [parallel/deadline-socket.kz](../corpus/parallel/deadline-socket.kz)
```kurz
bool Spinning() => true

// a read whose own bound would end it after 300 ms, which waits when the deadline of the `within` block around its block passes, ends
// at that deadline: its statement stops there, with no `IoError` that its `else` takes, so that no `read:` line is printed, and the code
// that runs the block raises `call-timeout` at the block's line, as it does for the statement whose loop never waits; the block ends
// near the 20 ms of the deadline and long before the read's own 300 ms, which the missing `read:` line holds, and its wall time is
// read here from below alone
void | IoError Waiting() {
    listener = TcpListener.Bind("127.0.0.1:0")
    client = TcpStream.Connect("127.0.0.1:{listener.Port}")
    server = listener.Accept()
    server.SetReadTimeout(300ms)
    mut buffer = Bytes()
    n = server.Read(mut buffer, 1)
    print("read {n}")
    client.Write("x".Bytes)
}

void Read() {
    Waiting() else {
        IoError e => print("read: {e.Kind} {e.Code}")
    }
}

start = instant.Now
v = attempt {
    within 20ms {
        parallel {
            while Spinning() {
            }

            Read()
        }
    }

    return 0
} else {
    Crashed c => {
        print(c.Reason.Kind)
        print(c.Place.Line)
        1
    }
}

print(v)
print(start.Elapsed >= 20ms)
```

Case: [parallel/deadline-socket-one-thread.kz](../corpus/parallel/deadline-socket-one-thread.kz)
```kurz
// on one thread: the read parks its statement, the other statement runs and ends, and the read, whose own bound would end it after
// 300 ms, ends at the deadline of the `within` block around its block, so that its statement stops there, with no `read:` line, and
// the code that runs the block raises `call-timeout` at the block's line; a read its own bound ended would print that line, and the
// block, with no statement stopped, would give its values and raise nothing
void | IoError Waiting() {
    listener = TcpListener.Bind("127.0.0.1:0")
    client = TcpStream.Connect("127.0.0.1:{listener.Port}")
    server = listener.Accept()
    server.SetReadTimeout(300ms)
    mut buffer = Bytes()
    n = server.Read(mut buffer, 1)
    print("read {n}")
    client.Write("x".Bytes)
}

void Read() {
    Waiting() else {
        IoError e => print("read: {e.Kind} {e.Code}")
    }
}

start = instant.Now
v = attempt {
    within 20ms {
        parallel {
            Read()
            b = 2
        }

        print(b)
    }

    return 0
} else {
    Crashed c => {
        print(c.Reason.Kind)
        print(c.Place.Line)
        1
    }
}

print(v)
print(start.Elapsed >= 20ms)
```

Case: [parallel/deadline-attempt-in-statement.kz](../corpus/parallel/deadline-attempt-in-statement.kz)
```kurz
// a read with no bound of its own, in the block of an `attempt` that is a statement of a `parallel` block under `within 50ms`,
// ends at the deadline: the cut raises `call-timeout` at the read's line to that `attempt`, which takes it as a crash, so that its
// `else` gives 1 and the statement goes on; the block gives its statements' values and raises nothing, and the code after the
// `within` block runs. A read the deadline did not cut would wait without end
void | IoError Waiting() {
    listener = TcpListener.Bind("127.0.0.1:0")
    client = TcpStream.Connect("127.0.0.1:{listener.Port}")
    server = listener.Accept()
    server.SetReadTimeout(null)
    mut buffer = Bytes()
    n = server.Read(mut buffer, 1)
    print("read {n}")
    client.Write("x".Bytes)
}

within 50ms {
    parallel {
        a = attempt {
            Waiting() else {
                IoError e => print("read: {e.Kind}")
            }

            return 0
        } else {
            Crashed c => {
                print("inner {c.Reason.Kind} {c.Place.Line}")
                1
            }
        }

        b = 2
    }

    print(a + b)
}

print("after")
```
