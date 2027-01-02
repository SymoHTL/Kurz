# 6. Values and change

### M1 (decided, §4) What a value is

`data` values, collections, strings and numbers are values. A class instance is a reference with
identity (chapter 7).

Case: [values/copy-on-assign.kz](../corpus/values/copy-on-assign.kz)
```kurz
mut a = List<int>()
a.Add(1)
b = a
a.Add(2)
print(a.Count)
print(b.Count)
```

### M2 (decided, §4) Without `mut`, nothing changes

Without `mut`, nothing reachable through a variable changes. With `mut`, it changes in place.
This is about values. It does not bind a class instance that is reached through the variable
(K2).

Case: [values/mut-method-on-immutable.kz](../corpus/values/mut-method-on-immutable.kz)
```kurz
xs = List<int>()
xs.Add(1)
print(xs.Count)
```

### M3 (decided, §4) Assigning copies, in meaning

Assigning a value or passing it gives the other side its own value: a later change on one side
is not seen on the other. How much is really copied is the compiler's business; storage is shared
until one side writes.

A copy of a value that is made while a `mut` method (M5) or a function with a `mut` parameter (M7) works on a place
inside that value keeps the value it was made from, as a copy of a struct in C# does: what the call writes after that
reaches its place and not the copy (§4). The copy holds what the call had written before it. A read makes such a copy
where it keeps the value: in an assignment, as an argument, as a result, as an item, an entry or a field of another
value, as a part of a list, and as the list or the map a loop runs over; a read on the way to a part of the value,
`k.Items[0]?.N`, keeps nothing and sees what the call wrote (D16). The cost: such a call marks each list, map and value
on the way to its place when it starts, and takes the marks off at the end of its statement; a read that keeps a value
looks for the mark, three machine instructions; and a copy made before that end copies what is marked, a list with all
its items, where any other copy shares it. A program in which no such call can meet such a read pays none of it
*(assumed, §4: that the copy holds what was written before it, which reads keep, and that a program with no such meeting
pays nothing)*.

A change that code such a call runs makes in the same list, map or value, and that keeps its length, is made in that block itself where no other value holds it, so that the change and what
the call writes both stand, as in an array of structs in C# (§4): the write of an item, of an entry that is there already or of a part of the value, and a `mut` method on one. One that
sets the place the call works in to `null` leaves the call the value it had (D16). A change of the length, `Add`, `RemoveAt` or a new entry among them, gives the variable a list or a map
of its own, and the call goes on in the one it took (D16), its writes after that lost with no error. The cost: one more test before the copy of a block that more than one holds. *(assumed,
§4: that `Sort` and `Reverse` give the variable a list of its own too; and that a method whose own item is replaced goes on in the new value)*

A read of a part of what a field of an instance, a `mut` parameter or `this` of a `mut` method holds, a field, an item, an entry or a count, lets
go of the list, the map, the builder or the value as soon as it has the part (§4). So a loop up to `store.Items.Count` and an arm of a `match` on
`store.Items[0]` write into the list and copy nothing, and neither does a write after a call that read the list, `store.Items.Contains(3)`, gave
its result. The cost: a part with a count of its own, a string or a list in the list, takes that count. Where no code of the program runs in the
expression around the read, nothing on the way is counted but the value of an entry that has a count of its own, as a borrow counts nothing in
Rust, so that `store.Items[i] + store.Items.Count` only reads. A loop over the list itself, `for x in store.Items`, holds the
list to its end, so that the first write in it copies the list, and the loop runs over the items the list had. *(assumed, §4: that a call, a
property and an interpolation let go of what they read once they gave their value, before the arms of an `else` after the call too, that a list
whose `Pointer` was read is held to the end of its statement (R15), that no code runs in an expression of names, fields, items, entries whose key
is a number, a text or a name of an enum, counts, a text's bytes, the operators of numbers, texts and flags, and tests for `null`, and that the
look-up of an entry whose value is a list, a text or another counted value gives it with a count, which goes with the read)*

Case: [values/copy-on-assign.kz](../corpus/values/copy-on-assign.kz)

Case: [values/write-under-read.kz](../corpus/values/write-under-read.kz)
```kurz
class Store(mut List<int> Items)

store = Store([1, 2, 3])
for i in 0..<store.Items.Count {
    store.Items[i] = store.Items[i] + 1
}
print(store.Items)

match store.Items[0] {
    2 => store.Items[0] = 20
    else => print("not reached")
}
print(store.Items)

match store.Items.Contains(3) {
    true => store.Items[1] = 30
    false => print("not reached")
}
print(store.Items)
```

Case: [values/copy-while-changed.kz](../corpus/values/copy-while-changed.kz)
```kurz
// Each method keeps a copy of the list, the map or the value that its own item stands in, and changes the item after that; `Longer` makes the
// list longer in place of it.
data Leaf(int N) {
    pub mut void Add(Keep k) {
        k.Old = k.Items
        N = N + 5
    }

    pub mut void Grow(Woods w) {
        w.Old = w.Tree
        w.Inner = w.Tree?.In
        N = N + 5
    }

    pub mut void Count(Named m) {
        m.Old = m.Items
        N = N + 5
    }

    pub mut void Fill(Table t) {
        t.Old = t.Rows
        N = N + 5
    }

    pub mut void Longer(Table t) {
        t.Rows.Add(null)
        N = N + 5
        t.Last = N
    }
}

class Keep(mut List<Leaf?> Items, mut List<Leaf?> Old)

keep = Keep([Leaf(1)], [])
keep.Items[0]?.Add(keep)
print("{keep.Items[0]?.N} {keep.Old[0]?.N}")

// a path of fields, in a type of which a value holds another
data Tree(Leaf In, Tree? Rest) {
    pub mut void Go(Woods w) {
        In.Grow(w)
    }

    pub mut void Give(Woods w) {
        Set(mut In.N, w)
    }
}

class Woods(mut Tree? Tree, mut Tree? Old = null, mut Leaf? Inner = null)

woods = Woods(Tree(Leaf(1), null))
woods.Tree?.Go(woods)
print("{woods.Tree?.In.N} {woods.Old?.In.N} {woods.Inner?.N}")

// a `mut` parameter
void Set(mut int n, Woods w) {
    w.Old = w.Tree
    n = 6
}

given = Woods(Tree(Leaf(1), null))
given.Tree?.Give(given)
print("{given.Tree?.In.N} {given.Old?.In.N}")

// an entry of a map
class Named(mut Map<string, Leaf> Items, mut Map<string, Leaf> Old)

mut entries = Map<string, Leaf>()
entries["a"] = Leaf(1)
named = Named(entries, Map<string, Leaf>())
named.Items["a"]?.Count(named)
print("{named.Items["a"]?.N} {named.Old["a"]?.N}")

// a list inside an item of a list: both are copied
data Row(List<Leaf?> Cells) {
    pub mut void Go(Table t) {
        Cells[0]?.Fill(t)
        Cells.Add(null)
    }

    pub mut void Longer(Table t) {
        Cells[0]?.Longer(t)
    }

    pub int First() => Cells[0]?.N ?? -1
}

class Table(mut List<Row?> Rows, mut List<Row?> Old, mut int Last = 0)

table = Table([Row([Leaf(1)])], [])
table.Rows[0]?.Go(table)
print("{table.Rows[0]?.First()} {table.Old[0]?.First()} {(table.Old[0]?.Cells.Count ?? 9) - 1}")

// a list that grows meanwhile is a new one with its own items, and the method goes on in the one it was called on
longer = Table([Row([Leaf(1)])], [])
longer.Rows[0]?.Longer(longer)
print("{longer.Rows[0]?.First()} {longer.Rows.Count} {longer.Last}")

// a copy read through a place that `mut` passed keeps its value too: a `mut` parameter, a field of a `data` value by its name, and by `this`
data Mark(int N) {
    pub mut void Go(Shelf s, int way) {
        s.Keep(way)
        N = N + 5
    }
}

data Box(List<Mark?> Marks) {
    pub mut void Go(Shelf s, int way) {
        Marks[0]?.Go(s, way)
    }

    pub mut void Passed(Shelf s) {
        Held(mut Marks, s)
    }

    pub mut void ByName(Shelf s) {
        s.Old = Marks
    }

    pub mut void ByThis(Shelf s) {
        s.Old = this.Marks
    }

    pub int First() => Marks[0]?.N ?? -1
}

class Shelf(mut List<Box?> Boxes, mut List<Mark?> Old) {
    pub void Keep(int way) {
        if way == 0 {
            Boxes[0]?.Passed(this)
        } else if way == 1 {
            Boxes[0]?.ByName(this)
        } else {
            Boxes[0]?.ByThis(this)
        }
    }
}

void Held(mut List<Mark?> marks, Shelf s) {
    s.Old = marks
}

for way in 0..2 {
    shelf = Shelf([Box([Mark(1)])], [])
    shelf.Boxes[0]?.Go(shelf, way)
    print("{shelf.Boxes[0]?.First()} {shelf.Old[0]?.N}")
}
```

Case: [values/copy-while-changed-ways.kz](../corpus/values/copy-while-changed-ways.kz)
```kurz
// A read that keeps the list takes a copy with the numbers as they are then; one on the way to a number sees every change.
data Failed(int At)

data Leaf(int N) {
    pub mut void Assigned(Keep k) {
        k.Old = k.Items
        N = N + 1
        print("assigned {First(k.Old)}, now {k.Items[0]?.N}")
    }

    pub mut void Given(Keep k) {
        k.Put(k.Items)
        N = N + 1
        print("given {First(k.Old)}, now {k.Items[0]?.N}")
    }

    pub mut void Returned(Keep k) {
        held = k.All()
        N = N + 1
        print("returned {First(held)}, now {k.Items[0]?.N}")
    }

    pub mut void Captured(Keep k) {
        items = k.Items
        () => int read = () => First(items)
        N = N + 1
        print("captured {read()}, now {k.Items[0]?.N}")
    }

    pub mut void Listed(Keep k) {
        all = [k.Items]
        N = N + 1
        print("in a list {First(all[0])}, now {k.Items[0]?.N}")
    }

    pub mut void Looped(Keep k) {
        for item in k.Items {
            N = N + 1
            print("in a loop {item?.N}, now {k.Items[0]?.N}")
        }
    }

    pub mut void Parted(Keep k) {
        part = k.Items[0..<1]
        N = N + 1
        print("a part {First(part)}, now {k.Items[0]?.N}")
    }

    pub mut void Based(Reader r, Keep k) {
        held = r.All()
        N = N + 1
        print("through a base {First(held)}, now {k.Items[0]?.N}")
    }

    pub mut void Passed(Keep k) {
        N = N + 1
        print("read on the way {k.Items[0]?.N}")
    }

    pub mut void Held(Keep k) {
        shelf = Shelf(k.Items, "first")
        other = Shelf([], "other") with { Items = k.Items }
        mut entries = Map<string, List<Leaf?>>()
        entries["a"] = k.Items
        N = N + 1
        print("in a field {First(shelf.Items)}, in another {First(other.Items)}, in an entry {First(entries["a"] ?? [])}, now {k.Items[0]?.N}")
    }

    pub mut void Walked(Index index) {
        for _, leaf in index.Items {
            N = N + 1
            print("in a loop over a map {leaf.N}, now {index.Items["a"]?.N}")
        }
    }

    pub mut int More(Keep k) {
        k.Old = k.Items
        N = N + 1
        return N
    }
}

data Shelf(List<Leaf?> Items, string Name)

class Index(mut Map<string, Leaf> Items)

int First(List<Leaf?> items) => items[0]?.N ?? -1

interface Reader {
    List<Leaf?> All()
}

class Keep(mut List<Leaf?> Items, mut List<Leaf?> Old) : Reader {
    pub void Put(List<Leaf?> items) {
        Old = items
    }

    pub List<Leaf?> All() => Items
}

keep = Keep([Leaf(1)], [])
keep.Items[0]?.Assigned(keep)
keep.Items[0]?.Given(keep)
keep.Items[0]?.Returned(keep)
keep.Items[0]?.Captured(keep)
keep.Items[0]?.Listed(keep)
keep.Items[0]?.Looped(keep)
keep.Items[0]?.Parted(keep)
keep.Items[0]?.Based(keep, keep)
keep.Items[0]?.Passed(keep)
keep.Items[0]?.Held(keep)

mut leaves = Map<string, Leaf>()
leaves["a"] = Leaf(1)
names = Index(leaves)
names.Items["a"]?.Walked(names)

// the call ended: a copy shares the block, and a change after it copies it
copy = keep.Items
before = First(copy)
more = keep.Items[0]?.More(keep)
print("after the call {First(copy)} {First(keep.Old)}, then {before} {more}")

// a jump out of the statement of the call ends the change too
data Tree(Leaf In, Tree? Rest) {
    pub mut int Try(Woods w) {
        n = Raise(mut In.N, w) else {
            Failed f => return f.At
        }
        return n
    }
}

class Woods(mut Tree? Tree, mut Tree? Old = null)

int | Failed Raise(mut int n, Woods w) {
    w.Old = w.Tree
    n = n + 1
    return Failed(n)
}

woods = Woods(Tree(Leaf(1), null))
once = woods.Tree?.Try(woods) ?? 0
first = woods.Old?.In.N ?? 0
twice = woods.Tree?.Try(woods) ?? 0
print("left by a return {first}, now {once}, then {woods.Old?.In.N} {twice}")
```

Case: [values/copy-on-assign-recursive.kz](../corpus/values/copy-on-assign-recursive.kz)
```kurz
data End
data Node(int Value, Node | End Rest)

mut xs = [Node(1, End), Node(2, End)]
ys = xs
xs[0] = Node(9, xs[1])
print(xs)
print(ys)
print(xs == ys)
```

Case: [strings/sort-by-item-widths.kz](../corpus/strings/sort-by-item-widths.kz)
```kurz
data Pair(int A, int B)

data Named(string Name, long At)

data Wide(long A, long B, long C, string Name)

// the items in the order of their keys from 0 to 6, those of one key in the order they stood in
List<T> Ordered<T>(List<T> xs, (T) => int key) {
    mut out = List<T>()
    for k in 0..6 {
        for x in xs {
            if key(x) == k {
                out.Add(x)
            }
        }
    }

    return out
}

string Said<T>(List<T> xs, (T) => string text) {
    mut parts = List<string>()
    for x in xs {
        parts.Add(text(x))
    }

    return string.Join(" ", parts)
}

// lists of 0 to 90 items sorted by an `int`, whose pair with a position takes 8 bytes, by a `byte`, 8 as well, by a `long`, 16, and by a
// `string`, 24, beside the order written out
void Sorted<T>(string name, (int) => T make, (T) => int key, (T) => string text) {
    mut wrong = 0
    for n in 0..90 {
        mut xs = List<T>()
        for i in 0..<n {
            xs.Add(make((i * 37 + n * 11) % 101))
        }

        right = Said(Ordered(xs, key), text)
        mut a = xs
        a.SortBy(key)
        mut b = xs
        b.SortBy(x => byte(key(x)))
        mut c = xs
        c.SortBy(x => long(key(x)))
        mut d = xs
        d.SortBy(x => "key {key(x)}")
        for sorted in [a, b, c, d] {
            if Said(sorted, text) != right {
                wrong = wrong + 1
            }
        }
    }

    print("{name}: {wrong} wrong")
}

Sorted("byte", i => byte(i), x => int(x) % 7, x => "{x}")
Sorted("bool", i => i % 3 == 0, x => x ? 4 : 2, x => "{x}")
Sorted("int", i => i, x => x % 7, x => "{x}")
Sorted("int?", i => i % 5 == 0 ? null : i, x => x == null ? 3 : x % 7, x => "{x}")
Sorted("long", i => long(i) * 10000000000L, x => int(x / 10000000000L) % 7, x => "{x}")
Sorted("string", i => "text {i}", x => x.Bytes.Count % 7, x => x)
Sorted("Pair", i => Pair(i, i + 1), x => x.B % 7, x => "{x}")
Sorted("Named", i => Named("n{i}", long(i)), x => int(x.At) % 7, x => "{x}")
Sorted("Wide", i => Wide(long(i), 1L, 2L, "w{i}"), x => int(x.A) % 7, x => "{x}")
Sorted("List<int>", i => [i, i], x => x[0] % 7, x => "{x}")

// a list another value holds is copied before its items move (M3)
kept = [30, 10, 20]
mut moved = kept
moved.SortBy(x => x)
print("{kept} {moved}")
```

Case: [values/writes-while-changed.kz](../corpus/values/writes-while-changed.kz)
```kurz
// A write that keeps the length is made in the list the method works in, so that it stands beside what the method writes.
data Unit(int Left, int Hits) {
    pub mut void Fire(World w) {
        w.Units[1] = Unit(9, 0)
        w.Units[0]?.Refill(9)
        Hits = Hits + 1
    }

    pub mut void Trade(World w) {
        w.Named["b"] = Unit(7, 0)
        w.Named["a"]?.Refill(5)
        Hits = Hits + 2
    }

    // a new entry is no such write: the map gets a block of its own for it, in which the entry holds what the method had written
    pub mut void Found(World w) {
        Hits = Hits + 1
        w.Named["c"] = Unit(1, 0)
        Left = 0
    }

    pub mut void Refill(int left) {
        Left = left
    }

    pub mut void Replaced(World w) {
        w.Units[0] = Unit(1, 0)
        Hits = Hits + 1
    }

    // the bound is a number that was read, and holds no list
    pub mut void Fill(World w) {
        for i in 1..<w.Units.Count {
            w.Units[i] = Unit(i, 0)
        }
        Hits = Hits + 1
    }

    // a list with an item less is a list of its own too
    pub mut void Alone(World w) {
        w.Units.RemoveAt(1)
        Hits = Hits + 1
    }
}

// a value that holds one of its own type stands in a block
data Node(int N, Node? Next) {
    pub mut void Grow(World w) {
        Next?.Add(w)
        N = N + 1
    }

    pub mut void Add(World w) {
        w.Raise()
        N = N + 100
    }

    pub mut void Raise() {
        N = N + 10
        Next = Node(2, null)
    }
}

class World(mut List<Unit?> Units, mut Map<string, Unit> Named, mut Node Root) {
    pub void Raise() {
        Root.Raise()
    }

    pub void Grow() {
        Root.Grow(this)
    }
}

world = World([Unit(1, 0), Unit(2, 0)], Map<string, Unit>(), Node(0, Node(1, null)))
world.Units[0]?.Fire(world)
print("first: {world.Units[0]?.Hits} hit, {world.Units[0]?.Left} left; the other: {world.Units[1]?.Left} left")

world.Named["a"] = Unit(1, 0)
world.Named["b"] = Unit(2, 0)
world.Named["a"]?.Trade(world)
print("in a map: {world.Named["a"]?.Hits} hits, {world.Named["a"]?.Left} left; the other: {world.Named["b"]?.Left} left, {world.Named.Count} in all")
world.Named["a"]?.Found(world)
print("a new one: {world.Named["a"]?.Hits} hits, {world.Named["a"]?.Left} left; the other: {world.Named["b"]?.Left} left, {world.Named.Count} in all")

world.Grow()
print("a part: root {world.Root.N}, next {world.Root.Next?.N}")

world.Units[0]?.Replaced(world)
print("in place of it: new {world.Units[0]?.Hits}")
world.Units[0]?.Fill(world)
print("in a loop up to the count: {world.Units[0]?.Hits} hits; the other: {world.Units[1]?.Left} left")
world.Units[0]?.Alone(world)
print("one less: {world.Units[0]?.Hits} hits as before, {world.Units.Count} left in the list")
```

### M4 (decided, §4) Assigning into a path

Assigning to a field at the end of a path that starts at a `mut` variable changes that variable's value. It stores what nested `with` (D5) over the variable
stores, with the variable read after the value: the value is evaluated first, then the path, in the variable as the value left it: a `mut` argument in the
value that changes the variable keeps its change (§4). A `mut` method takes its receiver as `mut` (M5), and M7 holds the receiver while the method's arguments
run, so a call of one on the variable whose argument changes the variable, `xs.Add(F(mut xs))`, is M7's `changed-while-held`. An assignment into a path of an
immutable variable is the compile error `assign-immutable` (D4). A class instance on the path starts the path anew: from a `mut` field of the instance on, the
rest of the path is as if it started at a `mut` variable, whatever holds the instance (K2), and a field of the instance that is not `mut` ends the path as an
immutable variable would (K1). *(proposed reading of K2 for paths)* A step that is known not to be `null`, `if o.I != null { o.I.X = 2 }`, is assigned through
in the value without its `null`, where it stands, and a `weak` reference known so in the instance it names (N3) *(assumed, §4: issues K639 and K1311)*. A path
goes on past an item of a list too: `ps[0].X = 7` changes the item in the list, as `ps[0] = ps[0] with { X = 7 }` does, so that `ps` is `mut` (§4), while an
item that is an instance starts the path anew and changes for every reference to it, `ps` with `mut` or without. *(assumed, §4: a list or a map that is an
item, or that stands in a field of one, `rows[0][1] = 9`, as a `data` value; each position on the path from the left after the value and before the path is
walked, which holds each to the count its list has then, T14; and a path that goes on after a value of a map, `m["a"].X = 7`, is `nullable-unchecked`, since
`m["a"]` is a `V?`, N2)*

Case: [values/change-instance-replaced.kz](../corpus/values/change-instance-replaced.kz)
```kurz
// a member that changes a list, a map, a builder or a hasher in a field of an instance takes its instance before its arguments, as a `mut`
// method does, and an argument that gives the variable another instance leaves the change in the old one; an assignment takes its place after its value
data Row(List<int> Ns)

class Cell {
    pub mut List<int> Ns = [1, 2]
    pub mut List<List<int>> Rows = [[1], [2]]
    pub mut Row At = Row([1])
    pub mut Map<string, int> M = Map<string, int>()
    pub mut TextBuilder B = TextBuilder()
    pub mut Sha256 H = Sha256.New()
}

class Box {
    pub mut Cell C = Cell()
}

int Reset(mut Cell c) {
    c = Cell()
    return 0
}

string Named(mut Cell c) {
    c = Cell()
    c.M["a"] = 1
    return "a"
}

(int) => int Falling(mut Cell c) {
    c = Cell()
    return n => 0 - n
}

int Emptied(Box x) {
    x.C = Cell()
    return 0
}

int Given(Cell c) {
    c.Ns = [7]
    return 0
}

mut one = Cell()
mut old = one
one.Ns.Add(Reset(mut one))
print("add {old.Ns} {one.Ns}")
old = one
one.Rows[0].Add(Reset(mut one))
print("item {old.Rows} {one.Rows}")
old = one
one.Rows[Reset(mut one)].Add(9)
print("index {old.Rows} {one.Rows}")
old = one
one.At.Ns.Add(Reset(mut one))
print("data {old.At.Ns} {one.At.Ns}")
old = one
one.Ns.Insert(Reset(mut one), 9)
print("insert {old.Ns} {one.Ns}")
old = one
gone = one.Ns.RemoveAt(Reset(mut one))
print("removed {gone} {old.Ns} {one.Ns}")
old = one
one.Ns.SortBy(Falling(mut one))
print("sorted {old.Ns} {one.Ns}")
one.M["a"] = 1
old = one
one.M.Remove(Named(mut one))
print("entry {old.M} {one.M}")
old = one
one.B.Append(Named(mut one))
print("text [{old.B.ToString()}] [{one.B.ToString()}]")
old = one
one.H.Update(Named(mut one).Bytes)
print("hash {old.H.Finish() == Sha256.Hash("a".Bytes)}")

// the instance is read from a field of another one, which any code can assign
box = Box()
was = box.C
box.C.Ns.Add(Emptied(box))
print("field {was.Ns} {box.C.Ns}")

// the field itself is given another list, and the change is one of that list
one.Ns.Add(Given(one))
print("list given {one.Ns}")

old = one
one.Ns[0] = Reset(mut one) + 5
print("assigned {old.Ns} {one.Ns}")
```

Case: [values/path-past-item.kz](../corpus/values/path-past-item.kz)
```kurz
data Point(int X, int Y)
data Shelf(List<string> Titles, Map<string, int> Prices)

int Said(string what, int value, mut List<string> into) {
    into.Add(what)
    return value
}

// the item in the list changes, and a copy of the list made before keeps its own
mut ps = [Point(1, 2), Point(3, 4)]
before = ps
mut said = List<string>()
ps[Said("index", 1, mut said)].X = Said("value", 7, mut said)
print(string.Join(", ", said))
print(ps)
print(before)

// a list in a list, and what a field of an item holds
mut rows = [[1, 2], [3]]
old = rows
rows[0][1] = 9
rows[1].Add(4)
print("{rows} {old}")
mut shelves = [Shelf(["Dune"], Map<string, int>())]
shelves[0].Titles[0] = "Emma"
shelves[0].Titles.Add("Ulysses")
shelves[0].Prices["Emma"] = 12
print(shelves[0])
mut texts = [TextBuilder("a")]
first = texts
texts[0].Append("b")
print("{texts[0].ToString()} {first[0].ToString()}")
```

Case: [values/path-past-item-not-mut.kz](../corpus/values/path-past-item-not-mut.kz)
```kurz
data Point(int X, int Y)

ps = [Point(1, 2)]
ps[0].X = 7
print(ps)
```

Case: [values/path-past-item-out-of-range.kz](../corpus/values/path-past-item-out-of-range.kz)
```kurz
data Point(int X, int Y)

mut ps = [Point(1, 2)]
ps[1].X = Made()
print(ps)

int Made() {
    print("made")
    return 7
}
```

Case: [values/path-past-entry.kz](../corpus/values/path-past-entry.kz)
```kurz
data Point(int X, int Y)

mut named = Map<string, Point>()
named["a"] = Point(1, 2)
named["a"].X = 7
print(named)
```

Case: [classes/path-past-item.kz](../corpus/classes/path-past-item.kz)
```kurz
data Point(int X, int Y)

class Item(mut int Count) {
    pub mut List<int> Numbers = [1, 2]
    pub mut Point At = Point(1, 2)
    pub mut List<Point> Way = [Point(3, 4)]
}

// the instance changes for every reference to it, and the list that holds one need not be `mut`
items = [Item(1), Item(2)]
first = items[0]
items[0].Count = 5
print("{items[0].Count} {first.Count}")
items[0].Numbers[1] = 9
items[0].Numbers.Add(4)
print(first.Numbers)

// a `data` value in a `mut` field of the instance changes in that field
at = first.At
items[0].At.X = 7
first.Way[0].X = 8
print("{first.At} {at}")
print(first.Way)
```

Case: [classes/assign-path-order.kz](../corpus/classes/assign-path-order.kz)
```kurz
class Tool(mut int Uses)

class Cart(mut Tool Kit)

int Swapped(Cart into) {
    into.Kit = Tool(50)
    return 3
}

// the value is read before the path, so that it is stored in the instance `Swapped` put there
cart = Cart(Tool(1))
old = cart.Kit
cart.Kit.Uses = Swapped(cart)
print("{old.Uses} {cart.Kit.Uses}")
```

Case: [values/path-assign-order.kz](../corpus/values/path-assign-order.kz)
```kurz
data Address(string City)
data Customer(string Name, Address Home)

string Move(mut Customer moved) {
    moved = Customer("Bea", Address("Linz"))
    return "Wien"
}

mut c = Customer("Ann", Address("Graz"))
c.Home.City = Move(mut c)
print(c.Name)
print(c.Home.City)
```

Case: [values/path-assign.kz](../corpus/values/path-assign.kz)
```kurz
data Address(string City)
data Customer(string Name, Address Home)

mut c = Customer("Ann", Address("Graz"))
before = c
c.Home.City = "Wien"
print(c.Home.City)
print(before.Home.City)
```

Case: [data/method-writes-item-not-mut.kz](../corpus/data/method-writes-item-not-mut.kz)
```kurz
data Shelf(List<string> Titles) {
    pub void Swap(string title) {
        Titles[0] = title
    }
}

mut shelf = Shelf(["Dune"])
shelf.Swap("Emma")
print(shelf)
```

Case: [null/assign-through-nullable-narrowed.kz](../corpus/null/assign-through-nullable-narrowed.kz)
```kurz
// a field assigned, an item written and a path passed as `mut` through a nullable variable, a nullable field and a nullable `mut`
// parameter that a test knows not null reach the field's place in the value without its `null`, where it stands; a value another
// variable held before keeps what it held, and a `null` value stays `null`; a test of a `mut` parameter shows it for one write (N9)
data Config(List<int> Items)
data Box(Config? Cfg)

void Grow(mut List<int> xs) {
    xs.Add(4)
}

void Fill(mut Config? held) {
    if held != null {
        held.Items = [7]
    }

    if held != null {
        held.Items[0] = 8
    }
}

cfg = Config([1])
mut Config? c = cfg
if c != null {
    c.Items = [2]
    c.Items[0] = 3
}
print("{c?.Items ?? []} {cfg.Items}")

mut b = Box(Config([1]))
if b.Cfg != null {
    b.Cfg.Items = [4, 6]
    b.Cfg.Items[0] = 5
    Grow(mut b.Cfg.Items)
}
print(b.Cfg?.Items ?? [])

mut Config? d = Config([1])
mut Config? e = null
Fill(mut d)
Fill(mut e)
print("{d?.Items ?? []} {e?.Items ?? []}")
```

Case: [null/assign-through-nullable-instance-narrowed.kz](../corpus/null/assign-through-nullable-instance-narrowed.kz)
```kurz
// a `mut` field of a class instance held by a nullable variable or field that a test knows not null is assigned, an item written
// into its list, and a field in a value it holds assigned, in the instance every reference reaches; the variable need not be
// `mut`, as for an instance that is not nullable
data Point(int X)

class Holder {
    pub mut List<int> Items = [1]
    pub mut Point At = Point(0)
}

class Room {
    pub mut Holder? In = null

    pub void Move(int x) {
        if In != null {
            In.At.X = x
        }
    }
}

h = Holder()
Holder? k = h
if k != null {
    k.Items = [2]
    k.Items[0] = 3
    k.At.X = 6
}
print("{h.Items} {h.At.X}")
print("{k.Items} {k.At.X}")

room = Room()
room.Move(5)
room.In = h
room.Move(7)
print(h.At.X)
```

Case: [null/assign-through-nullable-after-call.kz](../corpus/null/assign-through-nullable-after-call.kz)
```kurz
// an assignment through a nullable field that a test knows not null runs its value first: a `mut` argument in the value that can
// set the field to `null` is the field's read with that call on the line before it, where a call that reaches it by no way is none
data Config(List<int> Items)
data Box(Config? Cfg)

List<int> Drop(mut Box x) {
    x = Box(null)
    return [9]
}

mut b = Box(Config([1]))
mut other = Box(null)
if b.Cfg != null {
    b.Cfg.Items = Drop(mut other)
    b.Cfg.Items = Drop(mut b)
}
print("{b} {other}")
```

### M5 (decided, §4) Methods that change their own value

A method that changes the value it is called on carries a `mut` marker (M6). Calling it on a value that is not reachable through a `mut` variable
is the compile error `mut-required`. A value held in a `mut` field of a class instance is reachable through that field from every reference to
the instance (K2, M4), so `node.Children.Add(x)` compiles for an immutable `node` whose class declares `mut List<Node> Children`. *(proposed
reading of K2 for paths)* A `mut` method on an item of a list, `ps[0].Move()`, changes the item in the list, as an assignment past the item does
(M4), so that the list is reached as the value of any `mut` method is (§4). *(assumed, §4: each position on the way is made and held to the count
before the arguments, and the place is found once they ran, the position held to the count again, in the instance that stood on the way before
them (D16), while a position on the way to that instance is held to its count once, before the arguments; an argument after `mut` that names the
list, `ps[0].Move(mut ps)`, is `changed-while-held` (M7), also where the item's type is copied, while one that reads an item or the whole list
keeps what it read, `ps[0].Take(ps[1], ps)`)* A member of the library that changes a list, a map, a `TextBuilder` or a hasher in a field of an
instance, `one.Ns.Add(Reset(mut one))` among them, writes into the instance that stood there before its arguments, as a `mut` method does (D16)
*(assumed, §4)*.

Case: [values/change-instance-replaced.kz](../corpus/values/change-instance-replaced.kz)

Case: [classes/path-past-item.kz](../corpus/classes/path-past-item.kz)

Case: [values/mut-method-item-own-list.kz](../corpus/values/mut-method-item-own-list.kz)
```kurz
// a `mut` method of a `data` type calls a `mut` method on an item of a list of its own, which it names alone: the item stands in the value the
// method was called on, and a copy of that value stays as it was
data Unit(string Name, int N) {
    pub mut void Hit(string word) {
        Name = "{Name}{word}"
        N = N + 1
    }

    pub mut int Add(int n) {
        N = N + n
        return N
    }
}

data Lot(Unit One, List<Unit> Units)

data Yard(List<Unit> Units, Lot Of) {
    pub mut void Go() {
        Units[0].Hit("w")
        Units[1].Hit("v")
        n = Units[0].Add(4)
        print("{n} {Units}")
        Of.One.Hit("x")
        Of.Units[0].Add(8)
        print(Of)
    }
}

mut yard = Yard([Unit("a", 1), Unit("b", 2)], Lot(Unit("c", 1), [Unit("d", 1)]))
old = yard
yard.Go()
print(yard)
print(old)
```

Case: [data/no-fields-mut-method.kz](../corpus/data/no-fields-mut-method.kz)
```kurz
data Door {
    pub mut int Two() => 2
}

// the type's name is its one value, which no `mut` variable holds
print(Door.Two())
```

Case: [values/mut-method-on-item.kz](../corpus/values/mut-method-on-item.kz)
```kurz
data Point(int X, int Y) {
    pub mut int Move(int dx) {
        X = X + dx
        return X
    }
}

mut ps = [Point(1, 2), Point(3, 4)]
before = ps
ps[0].Move(5)
print(ps)
print(before)

// the argument reads the item as the call finds it
moved = ps[0].Move(ps[0].X + 1)
print("{moved} {ps[0].X}")
```

Case: [values/mut-method-on-item-not-mut.kz](../corpus/values/mut-method-on-item-not-mut.kz)
```kurz
data Point(int X, int Y) {
    pub mut void Move() {
        X = X + 1
    }
}

ps = [Point(1, 2)]
ps[0].Move()
print(ps)
```

Case: [values/mut-method-on-item-list-replaced.kz](../corpus/values/mut-method-on-item-list-replaced.kz)
```kurz
data Point(int X, int Y) {
    pub mut void Move(mut List<Point> way) {
        way = []
        X = X + 1
    }
}

// the argument can replace the list that the method's own item stands in
mut ps = [Point(1, 2)]
ps[0].Move(mut ps)
print(ps)
```

Case: [values/mut-method-on-immutable.kz](../corpus/values/mut-method-on-immutable.kz)

Case: [values/mut-method-through-field.kz](../corpus/values/mut-method-through-field.kz)
```kurz
class Node(string Name, mut List<string> Children)

node = Node("root", List<string>())
node.Children.Add("leaf")
print(node.Children.Count)
```

Case: [functions/capture-calls-field-method.kz](../corpus/functions/capture-calls-field-method.kz)
```kurz
class Box(mut List<int> Items)

b = Box([1, 0])
more = () => b.Items.Add(3)
more()
print(b.Items)
```

Case: [null/conditional-call-no-place.kz](../corpus/null/conditional-call-no-place.kz)
```kurz
// a `mut` call after `?.` on a value that is no place is the error the same call gets without `?.`
List<int>? Make() {
    return [1]
}

Make()?.Add(2)
```

Case: [values/writes-while-changed.kz](../corpus/values/writes-while-changed.kz)

Case: [values/null-while-changed.kz](../corpus/values/null-while-changed.kz)
```kurz
// A `mut` method keeps the value it was called on where code it calls sets the place to `null`: what it writes from then on is lost, until the
// place is given a new value.
data Unit(string Name, List<int> Marks) {
    pub mut void Gone(World w, string what) {
        w.Clear()
        Name = "{Name}!"
        Marks.Add(2)
        print("{what}: {Name} {Marks.Count} marks, its place: {w.Shown()}")
    }

    // D16: a value that is set there meanwhile is what the method writes in, as in a place that never held a `null`
    pub mut void Changed(World w) {
        w.One = null
        Name = "lost"
        w.One = Unit("new", [])
        Name = "{Name}!"
    }

    pub mut void Twice(World w) {
        w.One?.Marked(w)
        Name = "{Name}#"
        print("in the caller too: {Name} {Marks.Count} marks, its place: {w.Shown()}")
    }

    pub mut void Marked(World w) {
        w.One = null
        Name = "{Name}!"
        Marks.Add(2)
    }

    pub mut int Left(World w) {
        w.One = null
        Name = "{Name}!"
        return Marks.Count + 6
    }
}

// a value that holds one of its own type stands in a block
data Node(string Name, Node? Next) {
    pub mut void Cut(World w) {
        w.Root = null
        Name = "{Name}!"
        print("a value in a block: {Name}, its place: {w.Root?.Name ?? "none"}")
    }
}

data Pair(Unit? Left, int N) {
    pub mut void Go(World w) {
        Left?.Gone(w, "in a value that goes")
    }
}

class World(mut Unit? One) {
    pub mut Node? Root = null
    pub mut Pair Both = Pair(null, 0)
    pub mut List<Unit?> Units = []
    pub mut Map<string, Unit?> Named = Map<string, Unit?>()
    pub mut int Way = 0

    pub void Clear() {
        if Way == 0 {
            One = null
        } else if Way == 1 {
            Both = Pair(null, 1)
        } else if Way == 2 {
            Units[0] = null
        } else {
            Named["a"] = null
        }
    }

    pub void PassOn() {
        Pass(mut One, this)
    }

    pub string Shown() => (Way == 0 ? One : Way == 1 ? Both.Left : Way == 2 ? Units[0] : Named["a"])?.Name ?? "none"
}

void Pass(mut Unit? unit, World w) {
    unit?.Marked(w)
}

world = World(Unit("a", [1]))
world.One?.Gone(world, "the call goes on")
world.One = Unit("b", [1])
world.One?.Changed(world)
print("a new value there: the method writes in it: {world.Shown()}")
world.One = Unit("c", [1])
world.One?.Twice(world)

world.Root = Node("d", null)
world.Root?.Cut(world)

world.Way = 1
world.Both = Pair(Unit("e", [1]), 0)
world.Both.Go(world)

world.Way = 2
world.Units = [Unit("f", [1])]
world.Units[0]?.Gone(world, "an item")

world.Way = 3
world.Named["a"] = Unit("g", [1])
world.Named["a"]?.Gone(world, "an entry")

world.Way = 0
world.One = Unit("h", [1])
world.PassOn()
print("passed on as `mut`: its place: {world.Shown()}")

world.One = Unit("i", [1])
print("left by a return: {world.One?.Left(world)}, its place: {world.Shown()}")
```

Case: [data/method-changes-list-not-mut.kz](../corpus/data/method-changes-list-not-mut.kz)
```kurz
data Shelf(List<string> Titles) {
    pub void Take(string title) {
        Titles.Add(title)
    }
}

mut shelf = Shelf(["Dune"])
shelf.Take("Emma")
print(shelf)
```

Case: [data/mut-this.kz](../corpus/data/mut-this.kz)
```kurz
// a `mut` method of a `data` type hands its own value on with `mut this`, and a field of it with `mut this.N`
data Cell(int N) {
    void Turn(mut Cell other) {
        other = Cell(4)
    }

    void Fill(mut int other) {
        other = 9
    }

    pub mut void Renew() {
        Turn(mut this)
    }

    pub mut void Write() {
        Fill(mut this.N)
    }
}

mut cell = Cell(1)
cell.Renew()
print(cell.N)
cell.Write()
print(cell.N)
```

### M6 (decided, §4) Where the `mut` marker of a method is written

In front of the return type: `mut void Add(T item)`. `mut` stands in front everywhere else as
well: of a variable, a field and a parameter.

Case: [values/mut-method.kz](../corpus/values/mut-method.kz)
```kurz
data Counter(int Count) {
    pub mut void Increment() {
        Count = Count + 1
    }
}

mut c = Counter(0)
before = c
c.Increment()
c.Increment()
print(c.Count)
print(before.Count)
```

### M7 (decided, §4) `mut` parameters

A function changes a value of its caller through a parameter marked `mut`, and the caller writes `mut` in front of the argument as well; the other way is a `mut`
method (M5), whose receiver is the value it changes. Calling a `mut` method (M5) on a parameter that is not `mut`, or passing an immutable variable as `mut`, is the
compile error `mut-required`; assigning to such a parameter is F8's `assign-immutable`, as assigning to any immutable variable is. Leaving `mut` out at the call is the
compile error `mut-at-call`. What may stand after `mut` at a call is a `mut` variable or a path from one, through fields of `data` values, to the value that is passed
(`Fill(mut c.Items)`), or a `mut` field of the instance named alone in its method (M4, K7); a call result or a literal cannot stand there, and `mut` in front of an
argument whose parameter is not `mut` is `mut-at-call` as well. *(proposed: a constant of a type, `int.MaxValue`, and a value of an `enum` are values and no place,
`mut-at-call` as a literal is; a `static` field, whose value no code changes (K18), and the constant a type parameter holds (T35) are `mut-required`, as an immutable
variable is)* Passing one variable, one path or one `mut` field of the instance named alone in its method twice as `mut` (`Swap(mut a, mut a)`, `Two(mut Items, mut
Items)`), or a variable or a path beside a longer path into it (`Pair(mut p.In, mut p.In.A)`), is `mut-at-call` too: each `mut` parameter is the only way its value
changes while the function runs (M3). A field of the instance named alone meets no longer path into it at a call: such a path runs through the class instance, which
stays `not supported` as a field of a class instance on a path does, so that `Pair(mut In, mut In.A)` in a method of a class with a `mut` field `In` is `not supported`
at its second argument. The path of `data` fields after `mut` is decided (§4) *(proposed: a `mut` field of the instance named alone in its method after `mut`, and the
uses of `mut-at-call` for `mut` in front of an argument whose parameter is not `mut` and for one variable, path or field named alone passed twice, or a variable or
path beside a longer path into it, a field named alone meeting none)*.

A path of `data` fields passed as `mut`, `Grow(mut b.Items)`, gives the callee the place at the end of the path, as C#'s `ref b.Items` and Rust's `&mut
b.items` do: a block on the path that another value holds is copied first, as an assignment into the path copies it (M4), so that a variable that held it
keeps its value, and one the variable holds alone is written where it stands (§4). A value on the path that is known not to be `null` is passed on in the
same way, `if b.Cfg != null { Grow(mut b.Cfg.Items) }` (N3) *(assumed, §4: issue K639)*. An item of a list, an entry of a map, a field of a class instance
and a `weak` reference on the path stay `not supported` (§4). *(assumed, §4: the place is taken after the other arguments ran, as a variable's is; a path
that ends at a `weak` field given to a strong `mut T?` parameter is `not supported`, and one given to a `mut weak T?` parameter keeps the `type-mismatch`
the build gives it, since a read of the field is the strong `T?` (R3).)* *(proposed, as the field named alone after `mut` that it rests on is: a `weak`
field named alone in its method, which is no path, is `not supported` given to a strong `mut T?` parameter and `type-mismatch` given to a `mut weak T?` one,
as a path to one is.)*

Within one expression, a read of what a call takes as `mut`, of a value that holds it or of one it holds (the variable itself, a path of fields, an item of a list),
is the compile error `changed-while-held` where the expression still holds the read's value when the call runs (§4). A call takes as `mut` what stands after `mut`
among its arguments, and a `mut` method its receiver (M5). `Add` changes its receiver after its argument ran and counts the item it stores before the list grows, so
a read of the receiver in its argument holds nothing while `Add` changes it: `rows.Add(rows[0])` for a list of lists `rows` passes, and `xs.Add(F(mut xs))` is the
error (§4). A lambda that reads the receiver and is that argument's value, bare, in brackets or as the value of an arm, holds it while `Add` changes it, so
`fs.Add(() => fs.Count)` for a list of function values is the error, and so is a lambda given to a call or a `with` there that the argument's value can keep, a
value of a type that can hold a function value: `fs.Add(Wrap(() => fs.Count))` is the error (§4). A value inside the argument of a type that can hold none ends what
it keeps, so `xs.Add(Count(() => xs.Count))` and `xs.Add(Count(Wrap(() => xs.Count)))`, whose `Count` gives an `int`, pass (§4). `Add` lets go of a lambda's
environment before the list grows, so that no count the environment holds makes `Add` copy the items (§4), and of everything else its argument made besides its item
*(assumed)*. A type that can hold a function value is a function type, a type parameter, a list or a union that holds one, and a `data` type when
one of its type arguments holds one, whether a field stores it or not, or when a field of it or of a type derived from it holds one (§4): `Q<() => int>` holds one
for any `data Q<T>`, so `qs.Add(Keep(() => qs.Count))`, with a `Keep` that gives a list of them, is the error. A field's type is read with the type's arguments in
place of its parameters, so a field of type `T` holds what the argument for `T` holds, and a map holds one where its key or its value type can, a nullable type
where the type it makes nullable can, a class where one of its type arguments or a field of it or of a class derived from it can, and an interface where a class
that implements it can, while an actor's reference holds none *(assumed)*. Every `mut` method that stores what its argument gave, counted, before
it changes its receiver takes `Add`'s exception, with the conditions above, so that `xs.AddRange(xs)` appends a copy of the list (X9) (§4). The expression holds the
value of a read made as any other argument of that call without `mut` in front of it, before or after the argument after `mut` (a second argument after `mut` that
reaches the same value is `mut-at-call`, above); as an argument of a call around it given before the argument the call stands in; as the receiver of a method or the
target of `with` or of an index around the call; as an operand of an operator around it written before the operand the call stands in; and in a lambda made before
the call that reads the variable, which holds the variables it reads from the moment it is made (F11, F15), whatever its body makes of them, so `() =>
numbers.Count` holds `numbers` and the reads in its body are not reads after the call (§4). An assignment of the variable or of a path into it, and a `mut` method
called on either, in a statement of an `else` arm's block inside the expression, nested statements among them, change it as such a call does while the expression
holds the read's value (§4). That block is the one an arm has inside an expression: an arm of a `match` used as a value is its value (§5, C9). *(proposed: a block
as such an arm is `syntax`, E4, which §5 does not name)* Three reads hold no such value. A read that makes a new value first: the result of an operator other than
`??`, whose value is one of its sides, and of a call or a method (`numbers.Count`, `numbers[0] + 1`, `Same(numbers)` for a function that returns its list), where an
index is no such operator and its item is held (above) *(proposed: the result of a call is a value of its own, M3; the value of `??` is one of its sides and the
item of an index is held, which §4 does not name)*. A read that runs after the call has ended. A read of a copied type, which the expression holds as a copy: a
number, a `bool`, a `char`, a pointer, a time, the type of a C function, and a `data` value or a union made only of such types that holds no value of its own type,
so that a lambda that reads an `int` holds the value from before the call (§4). *(proposed: `null` holds nothing, so an `int?` is copied as an `int` is, and a
`string?` is not, as Rust's `Option<i32>` is `Copy` and its `Option<String>` is not)* The value a `mut` method after `?.` is called on is held whatever its type,
since the method works in it where it stands and in no copy: `one?.Up(Cleared(mut one))` is the error for a `data` type of numbers alone too, and `one?.All(one)`
for one that is not copied, as `one.All(one)` is, where the method is called on a variable or on a path of `data` fields from one. On a field of an instance,
`c.A.All(c.A)`, with `?.` or without, and on an item or an entry after `?.`, an argument that reads the field, an item, an entry, the list or the map keeps what it
read, as D16 says of an item *(assumed, §4)*. A list, a `string`, a type parameter and a `data` type that holds a value of its own type are not copied; a function
value is, and so is a `data` value or a union made only of function values and copied types (§4). The item a `mut` method is called on, `ps[0].Move(mut ps)`, is no
copy: it is the place the method changes (M5), so an argument after `mut` that names its list is the error where the item's type is copied too *(assumed, §4)*. Two
fields of one variable stay two values. The error stands at the line of what changes the value, an argument after `mut`, the call of a `mut` method or an
assignment, once for each of them however many reads it meets. *(assumed, as §4 marks it: one error per change, E1; a `data` type is copied where every type derived
from it is; a hole of a type other than `string` is made text where it stands, a new value)* A hole of a `string` holds the string it read until the interpolation
is made, so a hole after it that changes what it read is the error, as Rust's `format!` borrows its arguments; an interpolation is a new value, one of a single hole
of a `string` among them, as Rust's `format!` makes a new `String`, so a call around it holds nothing of what the hole read (§4). The reads of an expression run
left to right as written: a call's receiver before its arguments, an operand before the one after it, and the target of `with` or of an index before what follows
it, as F12 has a call's arguments and as Rust evaluates operands, so a copied read before a `mut` call holds the value from before the call. The subject of a
`match` and the call of an `else` hold nothing for the arms but the names the arms bind, which are variables of their own (M3), so an arm may pass the subject's
variable as `mut`. *(proposed: a call's receiver before its arguments, an operand before the one after it and the target of `with` and of an index before what
follows it, where F12 names arguments alone; the arms, which §4 does not name)*

Case: [values/copy-while-changed.kz](../corpus/values/copy-while-changed.kz)

Case: [values/copy-while-changed-ways.kz](../corpus/values/copy-while-changed-ways.kz)

Case: [values/mut-method-item-given.kz](../corpus/values/mut-method-item-given.kz)
```kurz
// a `mut` method on an item or an entry whose arguments read an item, the same one among them, or the whole list: each argument keeps what
// it read, whatever the method writes
data Unit(string Name, List<string> Tags) {
    pub mut void Hit(Unit? other, List<Unit?> all) {
        Name = "{Name}+"
        Tags.Add("hit {Tags.Count}")
        print("{Name} {Tags.Count} | {Of(other)} | {Of(all[0])}")
    }

    pub mut void Take(List<Unit> all) {
        Tags = all[1].Tags
        Name = "{Name}{all[0].Name}{all[1].Name}"
    }
}

string Of(Unit? unit) => "{unit?.Name ?? "none"} {unit?.Tags.Count ?? 0}"

Unit? Made(int n) => n > 0 ? Unit("u{n}", ["made {n}"]) : null

mut units = [Made(1), Made(2)]
mut named = Map<string, Unit?>()
named["a"] = Made(3)
named["b"] = Made(4)
units[0]?.Hit(units[0], units)
units[0]?.Hit(units[1], units)
named["a"]?.Hit(named["a"], units)
named["a"]?.Hit(named["b"], units)
before = units
units[0]?.Hit(units[0], units)
print("{Of(before[0])}, {Of(units[0])}")

// an item that is never `null`, without `?.`
mut plain = [Unit("u5", ["made 5"]), Unit("u6", ["made 6"])]
plain[0].Hit(plain[0], units)
plain[0].Hit(plain[1], units)
plain[0].Take(plain)
print("{Of(plain[0])}")
```

Case: [values/mut-method-on-this-in-expression.kz](../corpus/values/mut-method-on-this-in-expression.kz)
```kurz
// a `mut` method of a `data` type calls others on `this`, on a field of its own and on an item of a list of its own inside an expression, where the
// expression holds nothing that the call changes: a text made before it, a number read before it, and a field read after it
data Unit(string Name, int N) {
    pub mut int Add(int n) {
        N = N + n
        return N
    }
}

data NotFound

int | NotFound Find(int k) => k == 1 ? k : NotFound

data Yard(string S, int N, Unit Main, List<Unit> Units, List<int> Xs) {
    pub mut string Put(string s) {
        S = s
        return S
    }

    pub mut int Up(int n) {
        N = N + n
        return N
    }

    pub mut void Go() {
        print("{Put("{S}b")} {Put("b!")} {S}")
        print("{Up(1) + Up(2)} {N}")
        print("{Main.Add(2)} {Main} {Units[0].Add(Main.N)} {Units}")
        x = 1 + (Find(2) else {
            NotFound => {
                Up(1)
                Xs.Add(Main.Add(1))
                Units[1].Add(Xs.Count)
                N = N * 2
                7
            }
        })
        print("{x} {N} {Xs} {Units[1].N}")
    }
}

mut yard = Yard("a", 1, Unit("u", 1), [Unit("v", 5), Unit("w", 2)], [4])
before = yard
yard.Go()
print(yard)
print(before)
```

Case: [values/mut-method-on-this-held.kz](../corpus/values/mut-method-on-this-held.kz)
```kurz
data Yard(string S, int N) {
    pub mut string Put(string s) {
        S = s
        return S
    }

    pub mut void Go() {
        // a text with `S` in it is made before the call that takes it, and what stands behind a call is read after it
        print("{Put("{S}b")}{S}")
        print("{Put("b")}{Put("c")}")
        print("{S}{Put("d")}") // `S` is read before the call, and still in use while it runs
    }
}

mut yard = Yard("a", 1)
yard.Go()
```

Case: [values/mut-method-item-changed.kz](../corpus/values/mut-method-item-changed.kz)
```kurz
// the `mut` method after `?.` works in the item where it stands, so a copied type, `P?`, is no copy there: the list is taken as `mut` by the same
// call, which would leave the method an item of a list that is gone
data P(int X) {
    pub mut int Up(mut List<P?> items) {
        items = []
        X = 9
        return X
    }
}
mut List<P?> all = [P(1)]
got = all[0]?.Up(mut all)
print(got ?? 0)
```

Case: [values/mut-method-instance-replaced.kz](../corpus/values/mut-method-instance-replaced.kz)
```kurz
// a `mut` method writes into the instance its call took its place in, to its end: an argument gives the variable `one` another instance, and
// the method itself gives the place that the `mut` parameter `c` names another one; and an argument that reads the instance's field, as the
// last call's does, keeps what it read while the method changes the field
data P(List<int> Ns) {
    pub mut int Up(int n) {
        Ns.Add(n)
        return Ns.Count
    }

    pub mut int UpIn(mut Cell c) {
        c = Cell()
        Ns.Add(7)
        return Ns.Count
    }

    pub mut int Gone(Keeper k) {
        k.C = Cell()
        Ns.Add(7)
        return Ns.Count
    }

    pub mut void All(P other) {
        for n in other.Ns {
            Ns.Add(n)
        }
    }
}

class Cell {
    pub mut P A = P([1])
}

class Keeper {
    pub mut Cell C = Cell()

    pub int Go() => Run(mut C, this)

    pub int Drop() => RunArgument(mut C, this)
}

data Pair(Cell Left, int N)

int Reset(mut Cell c) {
    c = Cell()
    return 5
}

int ResetPair(mut Pair p) {
    p = Pair(Cell(), 1)
    return 5
}

int Dropped(Keeper k) {
    k.C = Cell()
    return 5
}

int Run(mut Cell c, Keeper k) => c.A.Gone(k)

int RunArgument(mut Cell c, Keeper k) => c.A.Up(Dropped(k))

mut one = Cell()
kept = one
print(one.A.Up(Reset(mut one)))
print(kept.A.Ns)
print(one.A.Ns)
print(one.A.UpIn(mut one))
print(Keeper().Go())
print(Keeper().Drop())
mut pair = Pair(Cell(), 1)
print(pair.Left.A.Up(ResetPair(mut pair)))
kept.A = P([1])
kept.A.All(kept.A)
print(kept.A.Ns)
```

Case: [values/mut-parameter-place-replaced.kz](../corpus/values/mut-parameter-place-replaced.kz)
```kurz
// a value read by the name of a `mut` parameter stays what it was where code of the same expression gives the place it names, a field of an
// instance, another value
data T(List<int> Ns) {
    pub int Gone(Keeper k) {
        k.D = T([3])
        return Ns.Count + Ns[0]
    }
}

class Cell {
    pub mut List<int> Ns = [1, 2]

    pub int Gone(Keeper k) {
        k.C = Cell()
        return Ns.Count + Ns[0]
    }
}

class Keeper {
    pub mut List<int> Ns = [1, 2]
    pub mut string S = "a list of {1 + 1}"
    pub mut T D = T([1, 2])
    pub mut Cell C = Cell()

    pub int Item() => ItemOf(mut Ns, this)

    pub int Passed() => PassedTo(mut Ns, this)

    pub bool Has() => HasOne(mut Ns, this)

    pub int Called() => Calling(mut Ns, this)

    pub int Field() => FieldOf(mut D, this)

    pub int Data() => OfData(mut D, this)

    pub int Class() => OfClass(mut C, this)

    pub string Text() => TextOf(mut S, this)
}

int Dropped(Keeper k) {
    k.Ns = [5, 6]
    k.S = "another text of {2 + 2}"
    k.D = T([4])
    return 1
}

int Sum(List<int> xs, int n) => xs.Count + xs[0] + n

int Late(List<int> xs, Keeper k) {
    n = Dropped(k)
    return xs.Count + xs[0] + n
}

int ItemOf(mut List<int> xs, Keeper k) => xs[Dropped(k)]

int PassedTo(mut List<int> xs, Keeper k) => Sum(xs, Dropped(k))

bool HasOne(mut List<int> xs, Keeper k) => xs.Contains(Dropped(k))

int Calling(mut List<int> xs, Keeper k) => Late(xs, k)

int FieldOf(mut T d, Keeper k) => Sum(d.Ns, Dropped(k))

int OfData(mut T d, Keeper k) => d.Gone(k)

int OfClass(mut Cell c, Keeper k) => c.Gone(k)

string TextOf(mut string s, Keeper k) => "{s} {Dropped(k)}"

print(Keeper().Item())
print(Keeper().Passed())
print(Keeper().Has())
print(Keeper().Called())
print(Keeper().Field())
print(Keeper().Data())
print(Keeper().Class())
print(Keeper().Text())
```

Case: [values/mut-parameter.kz](../corpus/values/mut-parameter.kz)
```kurz
void Fill(mut List<int> xs) {
    xs.Add(1)
}

mut numbers = List<int>()
Fill(mut numbers)
print(numbers.Count)
```

Case: [values/mut-constant-of-a-type.kz](../corpus/values/mut-constant-of-a-type.kz)
```kurz
void Raise(mut int n) {
    n = n + 1
}

Raise(mut int.MaxValue)
```

Case: [values/mut-read-nullable.kz](../corpus/values/mut-read-nullable.kz)
```kurz
// an `int?` is a copied type, so the expression holds the value from before the call, alone and in a `data` value
data Line(int? Width)

int Widened(mut int? value) {
    value = 5
    return 5
}

bool IsWide(Line one, int value) => one.Width == value

mut int? width = null
print(width == Widened(mut width))
print(width ?? 0)

mut line = Line(3)
print(IsWide(line, Widened(mut line.Width)))
print(line.Width ?? 0)
```

Case: [values/mut-read-nullable-string.kz](../corpus/values/mut-read-nullable-string.kz)
```kurz
// a `string?` is no copied type, as a `string` is none
string Renamed(mut string? value) {
    value = "b"
    return "c"
}

bool IsNamed(string? one, string other) => one == other

mut string? name = null
print(IsNamed(name, Renamed(mut name)))
```

Case: [values/parameter-not-mut.kz](../corpus/values/parameter-not-mut.kz)
```kurz
void Fill(List<int> xs) {
    xs.Add(1)
}

numbers = List<int>()
Fill(numbers)
print(numbers.Count)
```

Case: [values/call-without-mut.kz](../corpus/values/call-without-mut.kz)
```kurz
void Fill(mut List<int> xs) {
    xs.Add(1)
}

mut numbers = List<int>()
Fill(numbers)
print(numbers.Count)
```

Case: [values/mut-argument-immutable.kz](../corpus/values/mut-argument-immutable.kz)
```kurz
void Fill(mut List<int> xs) {
    xs.Add(1)
}

numbers = List<int>()
Fill(mut numbers)
print(numbers.Count)
```

Case: [values/mut-read-argument.kz](../corpus/values/mut-read-argument.kz)
```kurz
int Grow(mut List<int> xs) {
    xs.Add(5)
    return xs.Count
}

int Sum(List<int> xs, int n) => xs.Count + n

mut numbers = List<int>()
print(Sum(numbers, Grow(mut numbers)))
```

Case: [values/mut-read-same-call.kz](../corpus/values/mut-read-same-call.kz)
```kurz
void Fill(mut List<int> xs, List<int> seen) {
    xs.Add(seen.Count)
}

mut numbers = List<int>()
Fill(mut numbers, numbers)
print(numbers.Count)
```

Case: [values/mut-read-receiver.kz](../corpus/values/mut-read-receiver.kz)
```kurz
int Grow(mut List<int> xs) {
    xs.Add(5)
    return xs.Count
}

mut numbers = List<int>()
numbers.Add(Grow(mut numbers))
print(numbers.Count)
```

Case: [values/mut-read-with.kz](../corpus/values/mut-read-with.kz)
```kurz
data Cart(List<int> Items, int Total)

int Clear(mut Cart c) {
    c = Cart(List<int>(), 0)
    return 1
}

mut cart = Cart(List<int>(), 0)
next = cart with { Total = Clear(mut cart) }
print(next.Total)
```

Case: [values/mut-read-index.kz](../corpus/values/mut-read-index.kz)
```kurz
int Last(mut List<int> xs) {
    xs.Add(5)
    return xs.Count - 1
}

mut numbers = List<int>()
numbers.Add(4)
print(numbers[Last(mut numbers)])
```

Case: [values/mut-read-operand.kz](../corpus/values/mut-read-operand.kz)
```kurz
data Cart(List<int> Items)

Cart Cleared(mut Cart c) {
    c = Cart(List<int>())
    return c
}

mut cart = Cart(List<int>())
print(cart == Cleared(mut cart))
```

Case: [values/mut-read-item.kz](../corpus/values/mut-read-item.kz)
```kurz
int Clear(mut List<List<int>> all) {
    all = List<List<int>>()
    return 0
}

int Sum(List<int> row, int n) => row.Count + n

mut rows = List<List<int>>()
rows.Add(List<int>())
print(Sum(rows[0], Clear(mut rows)))
```

Case: [values/mut-method-on-item-list-replaced.kz](../corpus/values/mut-method-on-item-list-replaced.kz)

Case: [values/mut-read-lambda.kz](../corpus/values/mut-read-lambda.kz)
```kurz
int Grow(mut List<int> xs) {
    xs.Add(5)
    return xs.Count
}

int Apply(() => int f, int n) => f() + n

mut numbers = List<int>()
print(Apply(() => numbers.Count, Grow(mut numbers)))
```

Case: [values/mut-read-add-item.kz](../corpus/values/mut-read-add-item.kz)
```kurz
mut rows = List<List<int>>()
mut row = List<int>()
row.Add(3)
rows.Add(row)
row = List<int>()
rows.Add(rows[0])
print(rows[1])
print(rows.Count)
```

Case: [data/method-changes-map-held.kz](../corpus/data/method-changes-map-held.kz)
```kurz
int Left(Map<string, int> loans, int? taken) => loans.Count + (taken ?? 0)

data Shelf(Map<string, int> Loans) {
    pub mut int Back(string title) => Left(Loans, Loans.Remove(title))
}

mut shelf = Shelf(Map<string, int>())
left = shelf.Back("Emma")
print(left)
```

Case: [values/mut-read-lambda-add.kz](../corpus/values/mut-read-lambda-add.kz)
```kurz
mut counts = List<() => int>()
counts.Add(() => counts.Count)
print(counts.Count)
```

Case: [values/mut-read-lambda-kept.kz](../corpus/values/mut-read-lambda-kept.kz)
```kurz
() => int Wrap(() => int f) => f

mut counts = List<() => int>()
counts.Add(Wrap(() => counts.Count))
print(counts.Count)
```

Case: [values/mut-read-lambda-ends.kz](../corpus/values/mut-read-lambda-ends.kz)
```kurz
int Count(() => int f) => f()

mut xs = List<int>()
xs.Add(Count(() => xs.Count))
xs.Add(Count(() => xs.Count))
print(xs)
```

Case: [values/mut-read-lambda-nested.kz](../corpus/values/mut-read-lambda-nested.kz)
```kurz
() => int Wrap(() => int f) => f

int Count(() => int f) => f()

mut xs = List<int>()
xs.Add(Count(Wrap(() => xs.Count)))
xs.Add(Count(Wrap(() => xs.Count)))
print(xs)
```

Case: [values/mut-read-lambda-generic-depth.kz](../corpus/values/mut-read-lambda-generic-depth.kz)
```kurz
data Box<T>(T V)

mut bs = List<Box<Box<() => int>>>()
bs.Add(Box<Box<() => int>>(Box<() => int>(() => bs.Count)))
print(bs.Count)
```

Case: [values/mut-read-lambda-unused-argument.kz](../corpus/values/mut-read-lambda-unused-argument.kz)
```kurz
data Tag<T>(int Id)

Tag<() => int> Mark(() => int f) => Tag<() => int>(f())

mut ts = List<Tag<() => int>>()
ts.Add(Mark(() => ts.Count))
print(ts.Count)
```

Case: [values/mut-read-arm-change.kz](../corpus/values/mut-read-arm-change.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

int Sum(List<int> xs, int n) => xs.Count + n

mut numbers = List<int>()
print(Sum(numbers, Find(2) else {
    NotFound => {
        numbers = List<int>()
        5
    }
}))
```

Case: [values/mut-read-copied.kz](../corpus/values/mut-read-copied.kz)
```kurz
data Point(int X, int Y)

int Bump(mut int count) {
    count = count + 10
    return count
}

int Shift(mut Point point) {
    point = Point(7, 8)
    return 5
}

int Pair(int a, int b) => a * 100 + b

mut n = 1
print(Pair(n, Bump(mut n)))
print(n + Bump(mut n))
mut p = Point(1, 2)
q = p with { X = Shift(mut p) }
print(q.Y)
print(p.Y)
mut xs = List<int>()
xs.Add(3)
xs.Add(4)
xs.Add(xs[0])
print(xs)
```

Case: [values/mut-read-new-value.kz](../corpus/values/mut-read-new-value.kz)
```kurz
int Grow(mut List<int> xs) {
    xs.Add(5)
    return xs.Count
}

int Pair(int a, int b) => a * 10 + b

List<int> Same(List<int> all) => all

int Total(List<int> all, int n) => all.Count * 10 + n

mut numbers = List<int>()
numbers.Add(4)
print(Pair(numbers.Count, Grow(mut numbers)))
print(Pair(numbers[0] + 1, Grow(mut numbers)))
numbers.Add(numbers.Count)
print(numbers)
print(Total(Same(numbers), Grow(mut numbers)))
```

Case: [values/mut-read-after.kz](../corpus/values/mut-read-after.kz)
```kurz
int Grow(mut List<int> xs) {
    xs.Add(5)
    return xs.Count
}

int Sum(int n, List<int> xs) => n * 10 + xs.Count

mut numbers = List<int>()
numbers.Add(4)
print(Sum(Grow(mut numbers), numbers))
print(Grow(mut numbers) + numbers.Count)
```

Case: [values/mut-read-arms.kz](../corpus/values/mut-read-arms.kz)
```kurz
data Empty
data NotFound

int Swap(mut List<int> | Empty v) {
    v = Empty
    return 1
}

List<int> | Empty Make() {
    mut xs = List<int>()
    xs.Add(1)
    xs.Add(2)
    xs.Add(3)
    return xs
}

int | NotFound Look(List<int> all) {
    if all.Count > 3 {
        return all.Count
    }
    return NotFound
}

int Grow(mut List<int> all) {
    all.Add(5)
    return all.Count
}

mut List<int> | Empty u = Make()
print(match u {
    List<int> l => Swap(mut u) * 10 + l.Count
    Empty => 0
})
mut numbers = List<int>()
numbers.Add(1)
print(Look(numbers) else {
    NotFound => Grow(mut numbers) + 4
})
```

Case: [values/mut-read-hole.kz](../corpus/values/mut-read-hole.kz)
```kurz
string Rename(mut string t) {
    t = "{t}!"
    return "b"
}

mut name = "a{1}"
print("{name}{Rename(mut name)}")
```

Case: [values/mut-read-hole-new-value.kz](../corpus/values/mut-read-hole-new-value.kz)
```kurz
string Rename(mut string t) {
    t = "{t}!"
    return "b"
}

string First(string a, string b) => a

mut name = "a{1}"
print(First("{name}", Rename(mut name)))
print(name)
print("{Rename(mut name)}{name}")
```

Case: [values/list-literal-held.kz](../corpus/values/list-literal-held.kz)
```kurz
List<int> Grow(mut List<int> list) {
    list.Add(2)
    return list
}

mut xs = [1]
print([xs, Grow(mut xs)])
```

Case: [functions/capture-passes-field-mut.kz](../corpus/functions/capture-passes-field-mut.kz)
```kurz
void Fill(mut List<int> xs) {
    xs.Add(xs.Count)
}

class Box(mut List<int> Items) {
    pub () => void Filler() => () => Fill(mut Items)
}

b = Box([1, 0])
fill = b.Filler()
fill()
print(b.Items.Count)
```

Case: [values/mut-path-argument.kz](../corpus/values/mut-path-argument.kz)
```kurz
// a path of `data` fields passed as `mut` gives the callee the place at the end of the path: a block that another variable holds is
// copied first, so that variable keeps its value, two paths of one variable are two places, and the path may run through a `mut`
// parameter and through a field of a field; `Pair` is a block, since a type derives from it, and `Config` stands in the variable's
// own place
data Config(List<int> Items)
data Pair(List<int> A, List<int> B)
data Tagged(int Tag) : Pair
data Inner(List<int> Items, int N)
data Outer(Inner In, string Tag)

void Grow(mut List<int> xs) {
    xs.Add(4)
}

void Two(mut List<int> xs, mut List<int> ys) {
    xs.Add(5)
    ys.Add(6)
}

void Bump(mut int n) {
    n = n + 1
}

void Through(mut Config cfg) {
    Grow(mut cfg.Items)
}

mut b = Config([1])
Grow(mut b.Items)
print(b.Items)
mut c = Config([1])
Through(mut c)
print(c.Items)
mut p = Pair([2], [3])
held = p
Two(mut p.A, mut p.B)
print(held.A)
print(p.A)
print(p.B)
print(held.B)
mut o = Outer(Inner([1], 0), "t")
kept = o
Grow(mut o.In.Items)
Bump(mut o.In.N)
print(o.In.Items)
print(o.In.N)
print(kept.In.Items)
```

A path beside a longer path into it, passed as `mut` to one call, is `mut-at-call`:

Case: [values/mut-path-overlap.kz](../corpus/values/mut-path-overlap.kz)
```kurz
// a path and a longer path that it is a prefix of, both passed as `mut` to one call, would give the callee two ways to change one value
data Inner(List<int> A)
data Outer(Inner In)

void Pair(mut Inner i, mut List<int> a) {
    a.Add(i.A.Count)
}

mut p = Outer(Inner([1]))
Pair(mut p.In, mut p.In.A)
print(p.In.A)
```

A path that ends at a `weak` field, given to a `mut weak T?` parameter, is `type-mismatch` *(assumed, §4)*:

Case: [values/mut-path-weak-field.kz](../corpus/values/mut-path-weak-field.kz)
```kurz
// a read of a `weak` field is the strong `T?` (R3), so a path that ends at one is no place a `mut weak T?` parameter takes
class Box(List<int> Items)
data Link(weak Box? To)

void Drop(mut weak Box? x) {
    x = null
}

b = Box([1])
mut l = Link(b)
Drop(mut l.To)
print(b.Items)
```

Case: [values/mut-method-on-item-in-expression.kz](../corpus/values/mut-method-on-item-in-expression.kz)
```kurz
data P(int X) {
    pub mut int Up(int n) {
        X = X + n
        return X
    }

    pub mut int Asked((() => int) ask, int n) {
        X = X + n
        return X * ask()
    }
}

int Count(mut int k) {
    k = k + 1
    return k
}

class Shelf(mut List<P?> Items) {
    // a lambda of a method holds the instance, and not the list that the call changes
    pub int Go() => Items[0]?.Asked(() => Items.Count, 13) ?? 0

    pub int First => Items[0]?.X ?? 0
}

mut List<P?> held = [P(1)]
print("{held[0]?.Up(3) ?? 0} and {held[0]?.Up(5) ?? 0} {held}")

// what the string read before the call stays as it was
print("{held} {held[0]?.Up(1) ?? 0} {held}")

// the key is read before the argument changes the variable it came from
mut i = 1
mut named = Map<int, P>()
named[1] = P(5)
got = named[i]?.Up(Count(mut i))
print("{got} {i} {named}")

shelf = Shelf([P(1)])
print("{shelf.Go()} {shelf.First}")
```

Case: [values/item-changed-while-lambda-holds.kz](../corpus/values/item-changed-while-lambda-holds.kz)
```kurz
data P(int X) {
    pub mut int Asked((() => int) ask, int n) {
        X = X + n
        return X * ask()
    }
}

mut List<P?> held = [P(1)]
held[0]?.Asked(() => held.Count, 3)
```

Case: [null/assign-through-nullable-narrowed.kz](../corpus/null/assign-through-nullable-narrowed.kz)

Case: [data/mut-this.kz](../corpus/data/mut-this.kz)

### M8 (decided, §4) One family of collections

There is one family of collections, and every value can cross between actors.

No case: actors are outside this reference; that collections are values is shown under M3.

### M9 (decided, §4, §5, §12) The collections the corpus uses

`List<T>()` makes an empty list, and `List<T>(capacity)` one with room for `capacity` items, an `int`, as C#'s, which holds none and grows past its room as any list does (§4); `Add(item)` appends and is a `mut` method *(assumed, §4: `List<T>()`, `Add`, `Count` and an index counted from 0, the members the record's samples use)*; `Clear()` empties a list and keeps its room, a `mut` method too, and a list that shares its block with another value lets go of it (M3; §12); `Count` is the number of items, an `int`, and a list holds at most as many items as the largest `int`, an `Add` that would make it longer raising `allocation-failed` with the bytes of its items, a 64-bit number: the count after the `Add` times the item's size in its layout, padding included, the size of a pointer for a type laid out as a block, 8 bytes on a 64-bit target (§4); a growth the system refuses raises it with the bytes the allocator was asked for, the whole request with the list's own counts, before the allocator rounds it up (§4); `list[i]` is the item at position `i`, counted from 0, and an `i` below 0 or at `Count` or beyond raises `index-out-of-range` (T14). What chooses among the items, or makes others of them, is a query (Q1), which took the place of `Where(test)` (§12). `Bytes` is a second name of `List<byte>`, and a message names that type `Bytes`; a `TextBuilder` is a value of its own beside them, laid out as a `Bytes` that holds UTF-8 alone, with the members X15 gives (§12) *(assumed, §4: its place among the collections)*; `xs[a..<b]` and `xs[a..b]` are a new list of the items from position `a` to `b`, the second with `b` included, their items copied (M3); a start below 0 or an end past the count raises `index-out-of-range`, and a range whose end lies below its start is `reversed-range` or `reversed-range-at-run-time`, as C8 says of a range (§4). `Map<K, V>()` makes an empty map, and `Map<K,
V>(capacity)` one that takes `capacity` entries before it grows, as C#'s `Dictionary` (§4). For both a capacity of 0 takes no block, a negative one raises `index-out-of-range` at the line of the call, with `capacity -1 is negative` under the error line, as `TextBuilder(capacity)` does (X15), and a room the system refuses raises `allocation-failed` with its bytes, as does one for more than 939,524,096 entries of a map, whose 1,073,741,824 slots are the most it has *(assumed: that count)*; `Bytes()` takes no argument *(assumed, §4: since C#'s `new byte[n]` gives `n` zeros, a reader would look for these)*. `map[key] = value` sets an entry, as an assignment into a path (M4); `map[key]` is the value or `null` *(assumed, §4: the three the samples use)*. A type parameter is a key where its limits name `Key` (T19). A map's key is a value of any type `==` compares, a list by its items and a `data` value by its fields, hashed over the same items and fields; a map as a key is `type-mismatch`, since `==` takes no map, and so is a `data` value that holds a map, a function value, a file or a socket (D3), and a `double` or a `float` key, alone, as a field of a `data` key or as an item of a list in a key, at any depth, compares as C#'s `double.Equals` in a `Dictionary`: NaN finds NaN, and 0.0 and -0.0 are one key, hashed alike, as .NET 10's `double.GetHashCode` hashes them (§4). A union is a key by its case and its value (D3; §4), its `double` or `float` case compared as a `double` key is, as C#'s `Equals` (§4). A class instance is a key as K12 says: `mutable-key` where its `equal by` names a `mut` field (§4). A write under a key equal to an entry's key that prints otherwise, 0.0 where the entry's key is -0.0, takes the new value and keeps the entry's own key, as C#'s `Dictionary` and Rust's `HashMap::insert` keep it *(assumed, §4)*. Every `V` has its nullable form, a union's and a function type's among
them (N1), so `map[key]` and `Remove(key)` give `V?` for every `V` (§4), a `V` that is nullable already giving that type, in which a missing entry and an entry that holds `null` read alike and `ContainsKey` alone tells them apart, called before a `Remove(key)`, whose result does not (N11; §4). A key of a nullable type, with `null` among its keys, compares as `==` compares two nullable values (N10), `null` equal to `null` alone and two values as their type compares as a key *(assumed, §4: for the nullable types beside `double?` and `float?`)*, and a `double?` or a `float?` key compares its value as a `double` key does. `xs == ys` on two lists of one type is `true` where their counts are equal and their items are equal in order, each pair by `==`, so that NaN is unequal to NaN there, also in the lists among the items, and `!=` is its negation; lists of items `==` does not take are `type-mismatch`. Items of a nullable type compare as `==` compares two nullable values (N10) *(assumed, §4: for the nullable types beside `double?` and `float?`)*, and the values of `double?` and `float?` items by IEEE's `==`, as Rust's `Vec<Option<f64>>` compares. A list held in a `data` value under `==` compares its `double` and `float` items, and the values of its `double?` and `float?` items, as C#'s `Equals` does (D3), and so does a list in a key. A key's hash is a fast hash without keys until one insert's probe passes the bound, or a lookup's where the sentences after this one say, and from then on SipHash-1-3 under keys drawn from the system's randomness, the map moving its entries under that hash one time, as .NET's `Dictionary<string, ...>` switches to a randomized hash (M10; §4, in the place of SipHash with random keys) *(assumed, §4: the fast hash, foldhash 0.2.0's `fast::FixedState`; the bound, more than 512 slots of the groups one insert's lookup of its key passes; a switch per map; every
type of key)*. A map of more than 1024 slots that is more than half full takes the double room before it is full where an insert passes more than 256 slots, so that it is filled in the order of another map's walk as fast as in any other *(assumed, §4: issue 82)*. A read's lookup of a key, `map[key]`'s and `ContainsKey(key)`'s, that passes the bound in a map on the fast hash rehashes the map's entries under SipHash-1-3 within its own block, as hashbrown's `rehash_in_place` does, so that every value that holds the block finds them (§4) *(assumed, §4: the bound of a lookup, more than 512 slots of groups with no empty slot; the lookups of `m[k] = v` and `Remove` counted)*. A lookup past the bound in a map on SipHash-1-3 goes on with its probe without a rehash (§4). One inside a loop that holds the block, a loop over the map or over any value that shares its block, goes on with its probe too, the block left on the fast hash (§4), and so does one that a class's `Text()` makes inside the text of a map that walks the block *(assumed, §4: the text of a map beside the loop)*, and one that a `mut` method on the value of an entry makes, or code it calls, while it works in that entry *(assumed, §4: the call beside the loop)*. The keys are taken when a thread's first map takes its first block, at that map's first write, though a map hashes with them only after a switch *(assumed, §4: the moment)*, from the sources Rust's standard library takes them from: on Linux from `getrandom` with `GRND_INSECURE`, or `GRND_NONBLOCK` where the kernel refuses that flag, and from `/dev/urandom` where the system refuses `getrandom` or its pool is not ready, and on Windows from `ProcessPrng`, as Rust 1.82 takes them there, which does not fail (§4; `random-failed` where its library or the call is missing, on a system older than Windows 8 or Windows Server 2008 R2, the floor Microsoft's page of the call names, assumed there); on Linux, where none of them gives the bytes, where Rust panics, the program ends there with `random-failed` (§4), whose line is `error: random-failed`, with the exit code 1 and no place and no trace, as the line of `allocation-failed` (O11)
*(assumed, §4: the id and the shape of its line)*. A build of `kurz test` takes the keys from the draws of its seed in place of the system's randomness, and so never ends with `random-failed` there (Y11; §2, assumed there). `Count` is the number of a map's entries, an `int`; `ContainsKey(key)` is a `bool`; `Remove(key)`, a `mut` method, takes the key's entry out of the map and gives its value, or `null` where there is none, of the type `map[key]` has, and copies a map another value holds first (M3); `Clear()`, a `mut` method, removes every entry, and a map that shares its block with another value lets go of it (M3). A map's value may be of a nullable type: `map[key]` and `Remove(key)` on a `Map<K, V?>` are a `V?`, a missing entry and an entry that holds `null` alike. `list[i] = value` writes the item at position `i` of a list reached through a `mut` variable or a `mut` parameter, as an assignment into a path (M4): the value first, then the position; an `i` below 0 or at `Count` or beyond raises `index-out-of-range` (T14), and a list that shares its block with another value is copied first (M3), and a path goes on past an item (M4) and a `mut` method changes one in its place (M5; §4). (§4: the keys, the hash, the members, the nullable value, the write of an item, `==` on two lists and the keys and items of `double?` and `float?`.) The names are the ones the record's samples use, `Clear` is the one section 12 gives, and a map's members are the ones section 4 gives. The naming of the standard library is open beyond the calls on files and sockets and a map's members (record, sections 12 and 14).

Case: [memory/tree-generic-value.kz](../corpus/memory/tree-generic-value.kz)
```kurz
// each instance of the type is a tree of its own
data Tree<T>(T Key, Tree<T>? Left, Tree<T>? Right) {
    pub int Size() => 1 + (Left?.Size() ?? 0) + (Right?.Size() ?? 0)
}

void Keys<T>(Tree<T>? t, mut List<T> into) {
    if t == null {
        return
    }

    Keys(t.Left, mut into)
    into.Add(t.Key)
    Keys(t.Right, mut into)
}

mut root = Tree<string>("m", null, null)
before = root
root.Left = Tree<string>("c", null, null)
print(root)
print("{root.Size()} {before.Size()} {root == before}")
root.Left = null
print(root == before)

mut keys = List<int>()
numbers = Tree<int>(3, Tree<int>(1, null, null), Tree<int>(8, null, null))
Keys(numbers, mut keys)
print(keys)

// one that holds itself is a key by its fields, as any `data` value
mut seen = Map<Tree<int>, bool>()
seen[Tree<int>(3, Tree<int>(1, null, null), Tree<int>(8, null, null))] = true
print("{seen[numbers] ?? false} {seen[Tree<int>(3, null, null)] ?? false}")
```

Case: [values/list.kz](../corpus/values/list.kz)
```kurz
mut xs = List<int>()
xs.Add(4)
xs.Add(5)
print(xs.Count)
print(xs[1])
```

Case: [values/map.kz](../corpus/values/map.kz)
```kurz
mut ages = Map<string, int>()
ages["Ann"] = 31
print(ages["Ann"] ?? 0)
print(ages["Bea"] ?? 0)
```

Case: [types/generic-limit-key.kz](../corpus/types/generic-limit-key.kz)
```kurz
// `K: Key` lets a map take a `K` as its key, alone or inside another type, and every type that can be a key meets it with nothing written
data Point(int X, int Y)

int Distinct<K: Key>(List<K> items) {
    mut seen = Map<K, bool>()
    for item in items {
        seen[item] = true
    }
    return seen.Count
}

data Table<K: Key, T>(Map<K, T> Rows) {
    pub T? Find(K key) => Rows[key]
}

class Paths<K: Key>(mut Map<List<K>, int> Seen) {
    pub int Count(List<K> path) {
        Seen[path] = (Seen[path] ?? 0) + 1
        return Seen[path] ?? 0
    }
}

print(Distinct(["a", "b", "a"]))
print(Distinct([1.5, 2.5, 1.5]))

mut names = Map<Point, string>()
names[Point(1, 2)] = "Ann"
table = Table(names)
print(table.Find(Point(1, 2)) ?? "none")
print(table.Find(Point(2, 1)) ?? "none")

paths = Paths(Map<List<int>, int>())
print(paths.Count([1, 2]))
print(paths.Count([1, 2]))
```

Case: [types/generic-limit-key-missing.kz](../corpus/types/generic-limit-key-missing.kz)
```kurz
// nothing in the signature says that a `K` can be a key of a map: `Distinct<K: Key>` does
int Distinct<K>(List<K> items) {
    mut seen = Map<K, bool>()
    for item in items {
        seen[item] = true
    }
    return seen.Count
}

print(Distinct(["a", "b", "a"]))
```

Case: [types/generic-limit-key-unmet.kz](../corpus/types/generic-limit-key-unmet.kz)
```kurz
// a map takes no `==`, so it can be no key, and the call says so
int Distinct<K: Key>(List<K> items) {
    mut seen = Map<K, bool>()
    for item in items {
        seen[item] = true
    }
    return seen.Count
}

ages = Map<string, int>()
print(Distinct([ages]))
```

Case: [types/generic-limit-key-reader.kz](../corpus/types/generic-limit-key-reader.kz)
```kurz
// a function that reads its type is checked in its copies, and its map needs the limit all the same
int Distinct<K>(List<K> items) {
    print(K.Kind == TypeKind.String)
    mut seen = Map<K, bool>()
    for item in items {
        seen[item] = true
    }
    return seen.Count
}

print(Distinct(["a", "b", "a"]))
```

Case: [values/list-index-out-of-range.kz](../corpus/values/list-index-out-of-range.kz)
```kurz
mut xs = List<int>()
xs.Add(1)
print(xs[1])
```

Case: [types/bytes-name.kz](../corpus/types/bytes-name.kz)
```kurz
Bytes b = "hi".Bytes
print(b)
List<byte> same = b
print(same[1])
mut c = Bytes()
c.Add(7)
c.Add(8)
print(c.Count)
```

Case: [values/list-part.kz](../corpus/values/list-part.kz)
```kurz
mut xs = List<int>()
for i in 1..5 {
    xs.Add(i)
}
print(xs[1..<3])
print(xs[1..3])
print(xs[2..<2])
print(xs)
```

Case: [values/list-part-out-of-range.kz](../corpus/values/list-part-out-of-range.kz)
```kurz
mut xs = List<int>()
xs.Add(1)
xs.Add(2)
xs.Add(3)
n = 3
print(xs[1..n])
```

Case: [values/list-part-reversed.kz](../corpus/values/list-part-reversed.kz)
```kurz
mut xs = List<int>()
xs.Add(1)
xs.Add(2)
print(xs[2..<1])
```

Case: [values/list-part-reversed-at-run-time.kz](../corpus/values/list-part-reversed-at-run-time.kz)
```kurz
mut xs = List<int>()
xs.Add(1)
xs.Add(2)
n = 0
print(xs[1..<n])
```

An end of a part that is not written is the list's own: `xs[a..]` is the items from position `a` on, `xs[..<b]` those in front of position `b`,
and `xs[..b]` those to position `b`, the item there among them, as `a..b` holds it (C8; §4). **C#'s and Rust's `..b` leave that item out**:
`xs[..2]` of a C# program is `xs[..<2]` here, and copied as it is it gives one item more, with no error. The list is read one time, then the end
that is written, then the count *(assumed, §4)*. An end less than 0 or past the count raises `index-out-of-range`, as `xs[..b]` does where no item
stands at `b`, and such a part is never reversed; `xs[xs.Count..]` is empty. `xs[..]` is `syntax`, since `ys = xs` gives a list of its own already
(M3), and so are a range with an open end outside an index, that of a `for` among them (C8), and C#'s `xs[^1]`, which `xs[xs.Count - 1]` reads
(§4). `xs[a..<]` and `xs[..<]` are `syntax` too: `..<` leaves out the end that is written, and none is *(assumed, §4)*.

Case: [values/list-part-open-end.kz](../corpus/values/list-part-open-end.kz)
```kurz
xs = [3, 1, 2]
print(xs[1..])
print(xs[3..])
print(xs[0..])
print(xs[..<2])
print(xs[..<0])

List<int> Rows() {
    print("rows")
    return [4, 5, 6]
}

// the list is read one time
print(Rows()[1..])
print("abc".Bytes[1..])
```

Case: [values/list-part-open-out-of-range.kz](../corpus/values/list-part-open-out-of-range.kz)
```kurz
xs = [3, 1, 2]
n = -1
print(xs[xs.Count..])
print(xs[n..])
```

Case: [values/list-part-open-start-past-count.kz](../corpus/values/list-part-open-start-past-count.kz)
```kurz
xs = [3, 1, 2]
print(xs[..<4])
```

Case: [values/list-part-open-start-inclusive.kz](../corpus/values/list-part-open-start-inclusive.kz)
```kurz
xs = [3, 1, 2]
// the item at 2 is in the part, as in `0..2`; C#'s and Rust's `..2` leave it out
print(xs[..2])
print(xs[..<2])
print(xs[..0])
print("abc".Bytes[..1])
```

Case: [values/list-part-open-start-inclusive-past.kz](../corpus/values/list-part-open-start-inclusive-past.kz)
```kurz
xs = [3, 1, 2]
print(xs[..<xs.Count])
print(xs[..xs.Count])
```

Case: [values/list-part-open-both.kz](../corpus/values/list-part-open-both.kz)
```kurz
xs = [3, 1, 2]
print(xs[..])
```

Case: [values/list-index-from-end.kz](../corpus/values/list-index-from-end.kz)
```kurz
xs = [3, 1, 2]
print(xs[^1])
```

Case: [values/list-clear.kz](../corpus/values/list-clear.kz)
```kurz
mut xs = List<int>()
xs.Add(1)
xs.Add(2)
xs.Add(3)
ys = xs
xs.Clear()
print(xs.Count)
print(ys.Count)
```

Case: [values/map-removed-and-added-again.kz](../corpus/values/map-removed-and-added-again.kz)
```kurz
ulong Drawn(mut ulong state) {
    state = state *% 6364136223846793005UL +% 1442695040888963407UL
    return state >> 33
}

// `steps` entries set or removed, `sets` of 10 of them set, each compared with a list that holds the value of each key, -1 for none
bool Alike(int keys, int steps, int sets) {
    mut state = 3UL
    mut map = Map<int, int>()
    mut held = List<int>()
    for k in 0..<keys {
        held.Add(-1)
    }

    mut count = 0
    for i in 0..<steps {
        key = int(Drawn(mut state) % ulong(keys))
        if int(Drawn(mut state) % 10UL) < sets {
            count = held[key] < 0 ? count + 1 : count
            map[key * 7919] = i
            held[key] = i
        } else {
            count = held[key] < 0 ? count : count - 1
            if (map.Remove(key * 7919) ?? -1) != held[key] {
                return false
            }

            held[key] = -1
        }

        other = int(Drawn(mut state) % ulong(keys))
        if (map[other * 7919] ?? -1) != held[other] || map.Count != count {
            return false
        }
    }

    mut walked = 0
    for key, value in map {
        if held[key / 7919] != value {
            return false
        }

        walked = walked + 1
    }

    return walked == count
}

bool TextsAlike() {
    mut state = 5UL
    mut map = Map<string, string>()
    mut held = List<string>()
    for k in 0..<100 {
        held.Add("")
    }

    for i in 0..<20000 {
        key = int(Drawn(mut state) % 100UL)
        if Drawn(mut state) % 2UL == 0UL {
            map["key {key}"] = "value {i}"
            held[key] = "value {i}"
        } else {
            if (map.Remove("key {key}") ?? "") != held[key] {
                return false
            }

            held[key] = ""
        }
    }

    for k in 0..<100 {
        if (map["key {k}"] ?? "") != held[k] {
            return false
        }
    }

    return true
}

print("few keys, a map that is never empty for long: {Alike(9, 30000, 5)}")
print("as many keys as fill a block: {Alike(112, 60000, 9)}")
print("keys that come and go in a map that grows: {Alike(3000, 60000, 6)}")
print("strings: {TextsAlike()}")
```

Case: [values/list-with-room.kz](../corpus/values/list-with-room.kz)
```kurz
// room for three items, and no item
mut names = List<string>(3)
print("{names.Count} {names}")

// the room is where a list starts, and it grows past it
names.Add("a")
names.Add("b")
names.Add("c")
names.Add("d")
print("{names.Count} {names}")

// a list with room is a value as any other
kept = names
names[0] = "z"
print("{kept} {names}")

// the argument has C#'s name, and an integer that fits an `int` is one
short many = 1000
mut squares = List<long>(capacity: many)
for i in 0..<1000 {
    squares.Add(i)
}
print("{squares.Count} {squares[999]}")

// no room is what `List<T>()` has
mut none = List<int>(0)
before = none
none.Add(7)
print("{before.Count} {none}")

mut rows = List<List<int>>(2)
rows.Add([1, 2])
rows.Add([3])
print(rows)
```

Case: [values/list-room-negative.kz](../corpus/values/list-room-negative.kz)
```kurz
n = 0
xs = List<int>(n)
print(xs.Count)
// the line under the error line names the capacity: `capacity -1 is negative`
less = List<int>(n - 1)
print(less.Count)
```

Case: [values/map-with-room.kz](../corpus/values/map-with-room.kz)
```kurz
// room for a hundred entries, and no entry
mut ages = Map<string, int>(100)
print("{ages.Count} {ages["k7"]}")
for i in 0..<100 {
    ages["k{i}"] = i
}
print("{ages.Count} {ages["k77"]} {ages["k100"]}")

// the room is where a map starts, and it grows past it
mut squares = Map<int, long>(capacity: 10)
for i in 0..<1000 {
    squares[i] = i
}
print("{squares.Count} {squares[999]}")

// a map with room is a value as any other
mut first = Map<int, int>(8)
first[1] = 1
kept = first
first[1] = 2
print("{kept[1]} {first[1]} {kept[2]}")

// no room is what `Map<K, V>()` has
mut none = Map<string, int>(0)
none["x"] = 1
print(none)
```

Case: [values/map-room-negative.kz](../corpus/values/map-room-negative.kz)
```kurz
n = 0
ages = Map<string, int>(n)
print(ages.Count)
// the line under the error line names the capacity: `capacity -1 is negative`
less = Map<string, int>(n - 1)
print(less.Count)
```

Case: [values/map-room-type.kz](../corpus/values/map-room-type.kz)
```kurz
// the room of a map is a count of entries, an `int`
ages = Map<string, int>("a")
print(ages)
```

Case: [values/map-members.kz](../corpus/values/map-members.kz)
```kurz
mut ages = Map<string, int>()
ages["Ann"] = 31
ages["Bea"] = 27
print(ages.Count)
print(ages.ContainsKey("Ann"))
print(ages.Remove("Ann") ?? 0)
print(ages.Remove("Ann") ?? 0)
print(ages.Count)
print(ages.ContainsKey("Ann"))
copy = ages
ages.Clear()
print(ages.Count)
print(copy.Count + 1)
```

Case: [values/map-keys.kz](../corpus/values/map-keys.kz)
```kurz
data Point(int X, int Y)

mut names = Map<Point, string>()
names[Point(1, 0)] = "east"
print(names[Point(1, 0)] ?? "none")
mut sums = Map<List<int>, int>()
mut key = List<int>()
key.Add(1)
key.Add(2)
sums[key] = 3
mut same = List<int>()
same.Add(1)
same.Add(2)
print(sums[same] ?? 0)
print(names[Point(0, 1)] ?? "none")
```

Case: [values/map-key-map.kz](../corpus/values/map-key-map.kz)
```kurz
seen = Map<Map<string, int>, bool>()
print(seen.Count)
```

Case: [values/map-nullable-value.kz](../corpus/values/map-nullable-value.kz)
```kurz
mut scores = Map<string, int?>()
scores["Ann"] = null
scores["Bea"] = 2
print(scores["Ann"] ?? -1)
print(scores["Cid"] ?? -1)
print(scores.ContainsKey("Ann"))
print(scores.Remove("Bea") ?? 0)
```

Case: [values/map-key-double.kz](../corpus/values/map-key-double.kz)
```kurz
double z = 0.0
nan = z / z
mut names = Map<double, string>()
names[nan] = "nan"
names[z] = "zero"
names[-z] = "minus zero"
print(names.Count)
print(names[nan] ?? "none")
print(names[z] ?? "none")
```

Case: [values/map-key-list-double.kz](../corpus/values/map-key-list-double.kz)
```kurz
double z = 0.0
nan = z / z
mut xs = List<double>()
xs.Add(nan)
xs.Add(z)
mut ys = List<double>()
ys.Add(nan)
ys.Add(-z)
mut seen = Map<List<double>, string>()
seen[xs] = "found"
print(seen[ys] ?? "none")
seen[ys] = "again"
print(seen.Count)
```

Case: [values/map-key-nullable-double.kz](../corpus/values/map-key-nullable-double.kz)
```kurz
double z = 0.0
nan = z / z
mut counts = Map<double?, int>()
counts[nan] = 1
counts[null] = 2
counts[-z] = 3
print(counts[nan] ?? 0)
print(counts[null] ?? 0)
print(counts[z] ?? 0)
print(counts.Count)
```

Case: [values/list-equality.kz](../corpus/values/list-equality.kz)
```kurz
mut xs = List<int>()
xs.Add(1)
mut ys = List<int>()
ys.Add(1)
print(xs == ys)
ys.Add(2)
print(xs == ys)
double z = 0.0
mut ds = List<double>()
ds.Add(z / z)
print(ds == ds)
```

Case: [values/list-equality-nullable-double.kz](../corpus/values/list-equality-nullable-double.kz)
```kurz
data Samples(List<double?> Xs)

double z = 0.0
mut xs = List<double?>()
xs.Add(z / z)
xs.Add(null)
print(xs == xs)
print(Samples(xs) == Samples(xs))
mut ys = List<double?>()
ys.Add(null)
ys.Add(-z)
mut zs = List<double?>()
zs.Add(null)
zs.Add(z)
print(ys == zs)
```

Case: [values/path-past-item.kz](../corpus/values/path-past-item.kz)

Case: [values/list-write.kz](../corpus/values/list-write.kz)
```kurz
mut xs = List<int>()
xs.Add(4)
xs.Add(5)
ys = xs
xs[1] = 9
print(xs)
print(ys)
```

Case: [values/path-past-item-out-of-range.kz](../corpus/values/path-past-item-out-of-range.kz)

Case: [values/list-write-out-of-range.kz](../corpus/values/list-write-out-of-range.kz)
```kurz
mut xs = List<int>()
xs.Add(1)
xs[1] = 2
print(xs)
```

Case: [values/list-union-equality.kz](../corpus/values/list-union-equality.kz)
```kurz
// two lists of union items compare by their counts and their items, each pair by its case, then its value (M9, D3)
mut xs = List<int | string>()
xs.Add(1)
xs.Add("a")
mut ys = List<int | string>()
ys.Add(1)
ys.Add("a")
mut zs = List<int | string>()
zs.Add(1)
zs.Add(1)
print(xs == ys)
print(xs == zs)
```

Case: [values/map-union-key-nan.kz](../corpus/values/map-union-key-nan.kz)
```kurz
// a `double` case of a union that is a map's key compares as a `double` key does, as C#'s `Equals`: NaN finds its entry, and 0.0
// and -0.0 are one key (M9)
double z = 0.0
mut m = Map<int | double, int>()
int | double k = z / z
m[k] = 1
print(m[k] ?? 0)
int | double p = 0.0
int | double q = -0.0
m[p] = 2
print(m[q] ?? 0)
print(m.Count)
```

Case: [values/map-union-value.kz](../corpus/values/map-union-value.kz)
```kurz
// a map's value of a union is read as the union's nullable form (M9, N1): the value where the key has an entry, `null` where it has none
mut m = Map<string, int | string>()
m["a"] = 1
match m["a"] {
    null => print("none")
    int n => print(n)
    string s => print(s)
}
match m["b"] {
    null => print("none")
    int n => print(n)
    string s => print(s)
}
```

Case: [values/map-function-value.kz](../corpus/values/map-function-value.kz)
```kurz
// a map's value of a function type is read as that type's nullable form (M9, N1): the function where the key has an entry, `null`
// where it has none, and the call after the test reads `f` as the function (N3)
mut ops = Map<string, (int) => int>()
ops["double"] = x => x * 2
f = ops["double"]
if f != null {
    print(f(5))
}
print(ops["none"] == null)
```

Case: [values/map-union-key.kz](../corpus/values/map-union-key.kz)
```kurz
// a union is a key, which compares by its case, then its value (D3): `1` and `"1"` are two keys
mut m = Map<int | string, string>()
m[1] = "one"
m["1"] = "text"
print(m[1] ?? "none")
print(m["1"] ?? "none")
print(m.Count)
```

Case: [values/map-key-kept.kz](../corpus/values/map-key-kept.kz)
```kurz
// 0.0 and -0.0 are one key (M9): the write under 0.0 finds the entry of -0.0, takes the new value and
// keeps the entry's own key
double z = 0.0
mut names = Map<double, string>()
names[-z] = "minus zero"
names[z] = "zero"
print(names.Count)
print(names)
```

Case: [memory/c-function-type-map-value.kz](../corpus/memory/c-function-type-map-value.kz)
```kurz
// a map's value of a C function type is read as that type's nullable form (M9): the function where the key has an entry, `null`
// where it has none
extern "C" long Twice(long x) {
    return x * 2
}

mut table = Map<string, extern "C" (long) => long>()
table["twice"] = Twice
print(table["twice"] == null)
print(table["thrice"] == null)
```

Case: [data/equality-list-nan.kz](../corpus/data/equality-list-nan.kz)
```kurz
data Samples(List<double> Xs)

double z = 0.0
nan = z / z
mut xs = List<double>()
xs.Add(nan)
mut ys = List<double>()
ys.Add(nan)
print(Samples(xs) == Samples(ys))
print(xs == ys)
```

Case: [values/map-key-nested-generic.kz](../corpus/values/map-key-nested-generic.kz)
```kurz
data Wrap<T>(T Value)

mut m = Map<Wrap<Wrap<Map<int, int>>>, int>()
print(m.Count)
```

Case: [data/nested-generic-equal.kz](../corpus/data/nested-generic-equal.kz)
```kurz
data Wrap<T>(T Value)

mut m = Map<Wrap<Wrap<int>>, int>()
k = Wrap<Wrap<int>>(Wrap<int>(4))
m[k] = 1
print(m[k] ?? 0)
print(k == Wrap<Wrap<int>>(Wrap<int>(4)))
print(k == Wrap<Wrap<int>>(Wrap<int>(5)))
```

Case: [values/writes-while-changed.kz](../corpus/values/writes-while-changed.kz)

Case: [data/inherit-generic-key.kz](../corpus/data/inherit-generic-key.kz)
```kurz
data Plain(int N)

data Sub<U: Key>(U X) : Plain

mut m = Map<Plain, int>()
m[Sub<string>(1, "a")] = 1
m[Sub<int>(1, 4)] = 4
m[Plain(1)] = 3
print(m.Count)
missing = m[Sub<int>(1, 5)]
print("{m[Sub<string>(1, "a")] ?? 0} {m[Sub<int>(1, 4)] ?? 0} {(missing == null ? "none" : "some")}")
```

Case: [data/inherit-generic-key-limit.kz](../corpus/data/inherit-generic-key-limit.kz)
```kurz
data Plain(int N)

data Sub<U>(U X) : Plain // `U: Key` is what a key of the base asks for, whatever values the program makes

mut m = Map<Plain, int>()
m[Plain(1)] = 1
print(m.Count)
```

### M10 (decided, §4) The order of a map's entries

A map has no order a program may rely on. A `for` loop over it (C6) and its text (A6) yield the
entries in the order of the map's storage, which can differ between runs and versions, as the
documentation of C#'s `Dictionary` leaves its order undefined. A map gives its entries in the same
order in every run of one build until it switches to SipHash-1-3 under keys drawn from the system's
randomness, where an insert's probe passed the bound (M9), and a switched map's order can differ
between runs; a program still may rely on no order of a map (§4).

No case: no order can be expected, so a case can show a map of one entry only, which the case of
A6 does.

### M11 (decided, §4, §8) A list written by its items

`[1, 2, 3]` is a list of the items between the brackets, and `[]` a list without items, as C# 12's collection expression writes one
(§4). The literal takes the list type where one stands, a written type, `List<int> xs = [1, 2, 3]`, or a parameter's, `Sum([1, 2])`
with `int Sum(List<int> numbers)`, and each item is read under its item type as an argument is under its parameter's: a literal takes
it (L17), so `Bytes b = [1, 300]` is `constant-overflow`, a lambda takes its parameters from it (F11), and an item of another type is
`type-mismatch` (T1). The list type stands wherever a type is expected, as L17 reads it for a number literal, but for the other
operand of `==` (below): among them the result of a `return` in a function that returns a list, an assignment to a variable of a list
type, the right side of `??`, an arm of a `match` and the result of a lambda whose type is given *(assumed, §4: the places of L17's
expected type)*; whether the other operand of `==` gives the literal its type, as it gives one to a number literal (L17), stands open
(§14). Where a union stands whose cases hold one list type, a nullable list among them, the literal takes that one *(assumed, §4: as
a number literal takes the one number case of a union, L17)*. Where no list type stands, the items give it, as T27 infers a type
parameter from a call's arguments (§4): `x = [1, 2]` is a `List<int>` and `[1, 2L]` a `List<long>`, while `x = []` and `[1, "a"]` are
`cannot-infer`, and `[1, null]` is the `type-mismatch` of a `null` that no nullable type takes (N6) *(assumed, §4: as T27 and N6 read
`Pick(1, null)`)*. A literal of one or more literal items given to a parameter `List<T>` of a generic call gives its items to the
literal arguments of `T` (T27), so that with `Pair<T>(T a, List<T> b)` the call `Pair(1L, [1])` makes `T` a `long`, and with
`Both<T>(List<T> a, List<T> b)` the call `Both([1], [2L])` does, as `Pick(1, 2L)` does and as C# 12 infers for a collection
expression and Rust for `vec![1]`; a literal with an item that is not a literal, `[x]`, gives `T` the type of that item, as any other
argument does, and `[]` gives it nothing and takes the list type the other arguments give, `Pair(1L, [])` a `List<long>`, so that
where no other argument gives `T`, `Take([])` with `Take<T>(List<T> xs)` and `Both([], [])` are `cannot-infer`, as `x = []` is
*(assumed, §4: the items read as arguments of the parameter, of which `[]` has none; one `cannot-infer` at each
empty literal, so two on the line of `Both([], [])`, each literal a defect of its own under E1)*.

A comma after the last item is accepted, `[1, 2,]` (§4); a line break inside the brackets continues the
statement (L4), and where no `(` or `[` is open a line that starts with `[` continues none, so `[`
after an expression on its line is that expression's index (M9) and `[` where an expression starts is a
list. Inside an open `(` or `[` a line break ends nothing (L4), so a `[` at the start of a line there
indexes the expression before it, and `[`, `a`, `[0]` and `]` on four lines are `[a[0]]`, while a block
between braces there holds statements of its own (L4). `..` before an item, C# 12's spread, `[..xs,
3]`, is `syntax` (E4); whether a list takes the items of another so stands open (§14).

The items run from left to right, each counted as it is made, and the list takes the room for all of
them in one block after the last, as Rust's `vec![1, 2, 3]` makes one `Vec`; a block the system refuses
raises `allocation-failed` with the bytes asked for (M9), and an item that leaves the function, a
case of its call's result (O3), leaves no list behind *(assumed, §4: the order of a call's
arguments, and the one block for all items)*. An item read from a variable
that an item after it changes keeps the value it was read with, as `Add` counts its item before the list
grows (M7), so `[xs, Grow(mut xs)]` holds `xs` as it was *(assumed, §4: the reading of M7's count
for an item the list counts as it is made)*.

Case: [values/list-literal.kz](../corpus/values/list-literal.kz)
```kurz
int Sum(List<int> numbers) {
    mut total = 0
    for x in numbers {
        total = total + x
    }

    return total
}

List<int> xs = [1, 2, 3]
print(xs)
ys = [4, 5]
print(ys.Count)
print(Sum([1, 2]))
nested = [[1], [2, 3]]
print(nested)
List<string> none = []
print(none.Count)
lines = [
    1,
    2,
]
print(lines)
List<int | string> mixed = [1, "a"]
print(mixed.Count)
```
Case: [values/list-literal-cannot-infer.kz](../corpus/values/list-literal-cannot-infer.kz)
```kurz
x = []
print(x.Count)
```
Case: [values/list-literal-mixed-items.kz](../corpus/values/list-literal-mixed-items.kz)
```kurz
x = [1, "a"]
print(x.Count)
```
Case: [types/conditional-item.kz](../corpus/types/conditional-item.kz)
```kurz
interface Node {
    int Kind()
}

class Name(int N) : Node {
    pub int Kind() => N
}

class Truth(bool B) : Node {
    pub int Kind() => 0
}

named = 1 + 1 == 2

// each side fits the item type of the list that stands there
Bytes some = [named ? 4 : 5, 7]
print(some)

// without a list type the other items give the item type
Node node = Truth(true)
nodes = [named ? Name(9) : Truth(false), node]
print("{nodes[0].Kind()} {nodes[1].Kind()}")
```

Case: [values/list-literal-null-item.kz](../corpus/values/list-literal-null-item.kz)
```kurz
x = [1, null]
print(x.Count)
```
Case: [values/list-literal-byte-overflow.kz](../corpus/values/list-literal-byte-overflow.kz)
```kurz
Bytes b = [1, 300]
print(b.Count)
```
Case: [values/list-literal-item-mismatch.kz](../corpus/values/list-literal-item-mismatch.kz)
```kurz
List<int> xs = [
    1, "a",
]
print(xs.Count)
```
Case: [values/list-literal-spread.kz](../corpus/values/list-literal-spread.kz)
```kurz
xs = [1, 2]
ys = [..xs, 3]
print(ys.Count)
```
Case: [values/list-literal-held.kz](../corpus/values/list-literal-held.kz)

Case: [values/list-literal-inference.kz](../corpus/values/list-literal-inference.kz)
```kurz
List<T> Pair<T>(T a, List<T> b) => b
List<T> Both<T>(List<T> a, List<T> b) => b

r1 = Pair(1L, [1])
List<long> y1 = r1
print(y1)
r2 = Pair(1, [2L])
List<long> y2 = r2
print(y2)
r3 = Both([1], [2L])
List<long> y3 = r3
print(y3)
r4 = Pair(1, [2, 3])
List<int> y4 = r4
print(y4)
List<long> xs = [1]
r5 = Both(xs, [7])
List<long> y5 = r5
print(y5)
byte small = 1
r6 = Pair(small, [2])
List<byte> y6 = r6
print(y6)
r7 = Pair(1L, [])
List<long> y7 = r7
print(y7)
```

Case: [values/list-literal-empty-argument.kz](../corpus/values/list-literal-empty-argument.kz)
```kurz
int Take<T>(List<T> xs) => xs.Count
print(Take([]))
```

Case: [types/lambda-gives-nothing-beside.kz](../corpus/types/lambda-gives-nothing-beside.kz)
```kurz
// a `[]` and a `null` in a body give no type, and take the one that another lambda of the call gives, whichever stands first
int Grown<T>(() => List<T> start, () => T item) {
    mut items = start()
    items.Add(item())
    items.Add(item())
    return items.Count
}

int Filled<T>(() => T item, () => List<T> start) {
    mut items = start()
    items.Add(item())
    return items.Count
}

string Shown<T>(() => T? first, () => T other) => first() == null ? "none" : "some"

print(Grown(() => [], () => 5))
print(Filled(() => "a", () => []))
print(Shown(() => null, () => 5))
print(Grown(() => [1, 2], () => 3))
```

Case: [values/list-literal-item-fixes.kz](../corpus/values/list-literal-item-fixes.kz)
```kurz
List<T> Pair<T>(T a, List<T> b) => b

x = 5
r = Pair(1L, [x])
print(r)
```

Case: [values/list-literal-expected.kz](../corpus/values/list-literal-expected.kz)
```kurz
List<long> Made() {
    return [1, 2]
}

List<long>? Missing(bool b) => null

List<long> Branch(int x) {
    return match x {
        1 => [8]
        else => [5, 6]
    }
}

print(Made())
mut List<long> xs = [0]
xs = [2, 3]
print(xs)
ys = Missing(true) ?? [4]
List<long> zs = ys
print(zs)
print(Branch(2))
(int) => List<long> f = n => [7]
print(f(1))
```

Case: [values/list-literal-lines.kz](../corpus/values/list-literal-lines.kz)
```kurz
int Count(int x) {
    return x
}

a = [5, 6]
xs = [
    a
    [0]
]
print(xs)
print(Count(a
[1]))
```

Case: [values/list-literal-bytes.kz](../corpus/values/list-literal-bytes.kz)
```kurz
Bytes b = [104, 105]
print(string.FromUtf8Lossy(b))
List<long> big = [2147483647 + 1]
print(big)
```

Case: [values/list-literal-nullable-items.kz](../corpus/values/list-literal-nullable-items.kz)
```kurz
List<int?> maybe = [1, null]
print(maybe.Count)
print(maybe)
```

Case: [outcomes/keep-items-of-an-argument.kz](../corpus/outcomes/keep-items-of-an-argument.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

void Report(List<int | NotFound> items) {
    for f in items {
        match f {
            int n => print(n)
            NotFound => print("none")
        }
    }
}

// the literal takes the parameter's item type, a union, which each item holds
Report([Find(1), Find(2)])
```

### M12 (decided, §4) `+=` and its kin

`target += value` assigns to the target what `+` gives of the target and the value: `n += 1` is `n = n + 1` with the target written once (§4).
The operators that take the `=` behind them are `+ - * / %` (T18), `& | ^ << >>` (T22) and the wrapping `+% -% *%` (T12), each for the types
it takes alone, with what it raises: `overflow` (T5) and `divide-by-zero` (T14) *(assumed, §4: the thirteen forms; `??=` is none)*. The target
is whatever `=` assigns: a `mut` variable, a path (M4), an item of a list (M9) and what a pointer points to (R10) *(assumed, §4)*. It has to
be there: a name that none declares is `unknown-name` (V10), where `=` would declare it (V8), and a value read from a map, `counts["a"] += 1`,
is `nullable-unchecked`, since the entry may be missing (N2): `counts["a"] = (counts["a"] ?? 0) + 1` says what a missing one counts as
*(assumed, §4)*. A target that `=` refuses raises the error it raises there: a variable without `mut` is `assign-immutable` (V7), and a call,
`Count() += 1`, is `syntax`.

A target of a type narrower than `int` keeps its type: `b += 10` on a `byte` computes in `byte`, where `b + 10` is an `int` (T28), and
overflows as T5 says, `overflow` in a test build and the wrap of T4 in a release build (§4, as in Rust, against
`narrowing-conversion`, under which the form is of no use on such a type, and against C#'s cut without a word; the cost is that `b +=
10` and `b = b + 10` differ there). The value is held to the target's type as in an assignment: a literal takes it (L17), so `b +=
300` is `constant-overflow`, and an `int` is `narrowing-conversion` (T7) *(assumed, §4)*. The count of a shift may be of any integer
type (T22), and a shift on such a target is one of the promoted value (T28), whose bits past the type are dropped *(assumed, §4)*.

The line is a statement and has no value, as `=` has none. The value runs first, then the indexes of the target or the operand of its
pointer (R10), each of them once, as in an assignment (M4), then the target is read, the operator runs and the target is written:
`xs[Pick()] += Value()` calls `Value`, then `Pick`, and reads and writes one item, and where `Bump` changes `N`, `box.N += box.Bump()`
adds to what `Bump` left in it, while `box.N = box.N + box.Bump()` adds to what `N` held before *(assumed, §4: Rust's order for its primitive types; C# reads the target
first)*. A read of the target in it counts as a read (V6) *(assumed, §4)*. Text takes no `+` (T18), so
`s += "x"` is `type-mismatch`, and `s = "{s}x"` joins the two (L6).

There is no `++` and no `--`: `n++` and `++n` are `syntax` (E4), whose text names `n += 1`, and so are `n--` with no value behind it on its
line and `--n`, whose text names `n -= 1` (§4, as in Rust, against a statement `n++`, a second spelling of `+= 1`, and against C#'s form
with a value, whose order in a larger expression is a trap; the cost is that a habit of C# meets an error). Two signs with a value behind
them, `a--b`, stay a subtraction of a negated value, while `--n` where a value starts is the error, and `-(-n)` negates twice *(assumed,
§4)*.

Case: [values/compound-assignment.kz](../corpus/values/compound-assignment.kz)
```kurz
data Point(int X, int Y)

class Box(mut int N) {
    pub mut Point At = Point(1, 2)
}

mut n = 4
n += 5
n -= 1
n *= 6
n /= 5
n %= 100
n -= 2
mut d = 1.5
d += 1
mut t = 1min
t += 30s
print("{n} {d} {t.TotalSeconds}s")

// a target is whatever `=` writes: a field, an item, a field of an instance
box = Box(4)
box.N += 5
mut xs = [1, 2]
xs[0] += 5
box.At.Y += box.N
print("{box.N} {xs} {box.At.Y}")

mut bits = 15
bits |= 240
mut one = bits
one &= 24
one ^= 8
mut wrapped = 2147483647
wrapped +%= 1
wrapped >>= 29
wrapped <<= 1
print("{bits} {one} {wrapped + 12}")
```

Case: [values/compound-assignment-once.kz](../corpus/values/compound-assignment-once.kz)
```kurz
int Pick() {
    print("pick")
    return 1
}

int Value() {
    print("value")
    return 5
}

// each runs once, the value first, as in `xs[Pick()] = Value()`
mut xs = [1, 2]
xs[Pick()] += Value()
print(xs)
```

Case: [values/compound-assignment-narrow.kz](../corpus/values/compound-assignment-narrow.kz)
```kurz
mut byte b = 200
b += 10

mut byte wrapped = 250
wrapped +%= 10

mut byte shifted = 201
shifted <<= 1
shifted >>= 4

print("{b} {wrapped} {shifted}")
```

Case: [values/compound-assignment-overflow.kz](../corpus/values/compound-assignment-overflow.kz)
```kurz
mut byte b = 250
b += 10
print(b)
```

Case: [values/compound-assignment-overflow-release.kz](../corpus/values/compound-assignment-overflow-release.kz)
```kurz
mut byte b = 250
b += 10
print(b)
```

Case: [values/compound-assignment-narrowing.kz](../corpus/values/compound-assignment-narrowing.kz)
```kurz
mut byte b = 250
i = 5
b += i
print(b)
```

Case: [values/compound-assignment-text.kz](../corpus/values/compound-assignment-text.kz)
```kurz
mut s = "a"
s += "b"
print(s)
```

Case: [values/compound-assignment-map-value.kz](../corpus/values/compound-assignment-map-value.kz)
```kurz
mut counts = Map<string, int>()
counts["a"] += 1
print(counts)
```

Case: [values/compound-assignment-immutable.kz](../corpus/values/compound-assignment-immutable.kz)
```kurz
n = 1
n += 1
print(n)
```

Case: [values/compound-assignment-undeclared.kz](../corpus/values/compound-assignment-undeclared.kz)
```kurz
total += 1
print("done")
```

Case: [values/compound-assignment-call.kz](../corpus/values/compound-assignment-call.kz)
```kurz
int Count() => 1

Count() += 1
```

Case: [values/increment.kz](../corpus/values/increment.kz)
```kurz
mut n = 1
n++
print(n)
```

Case: [values/decrement-in-front.kz](../corpus/values/decrement-in-front.kz)
```kurz
mut n = 1
print(--n)
```
