# 7. Classes

### K1 (decided, §4, §8) `class`

`class Name(Type Field, mut Type Field, ...)` declares a class with a primary constructor. A
field marked `mut` can be assigned; assigning any other field is the compile error
`assign-immutable`.

Case: [classes/mut-field.kz](../corpus/classes/mut-field.kz)
```kurz
class Counter(mut int Count)

c = Counter(0)
c.Count = c.Count + 1
print(c.Count)
```

Case: [classes/immutable-field.kz](../corpus/classes/immutable-field.kz)
```kurz
class User(string Name, mut int Age)

u = User("Ann", 31)
u.Age = 32
u.Name = "Bea"
print(u.Name)
```

A class takes type parameters after its name, `class Box<T>(T value)`, with their limits, as T19
gives them to a function and a `data` type, and its construction names its type arguments,
`Box<int>(5)`, or leaves them to be inferred from its arguments, `Box(5)` (§4).

Case: [classes/generic-class.kz](../corpus/classes/generic-class.kz)
```kurz
class Box<T>(T value) {
    pub T Get() => value
}

print(Box<int>(5).Get())
print(Box(5).Get())
print(Box("hi").Get())
b = Box(Box(7))
print(b.Get().Get())
```

Case: [classes/empty-parentheses.kz](../corpus/classes/empty-parentheses.kz)
```kurz
class Tally() {
    pub mut int Count = 1
}

print(Tally().Count)
```

Case: [classes/generic-class-nullable-field.kz](../corpus/classes/generic-class-nullable-field.kz)
```kurz
// a field written `T?` is read by its name as the type the instance gives it: `T?` as it stands, and `T` where a test showed it is not null
class Last<T>(T first) {
    mut T? held = null

    pub T? Get() => held

    pub void Set(T now) {
        held = now
    }

    pub bool Has() => held != null

    pub T Kept() {
        if held != null {
            return held
        }

        return first
    }
}

number = Last(3)
before = number.Get()
number.Set(5)
print("{before} {number.Get()} {number.Kept()}")
text = Last("a")
none = text.Get()
text.Set("b")
print("{none} {text.Get()} {text.Kept()}")
print("{text.Has()} {Last(1).Has()}")
```

### K2 (decided, §4) A `mut` field changes through any reference

A `mut` field of a class instance can be assigned through every reference to the instance,
whether the variable that holds the reference is `mut` or not. The variable holds a reference,
and the reference does not change. Requiring `mut` on the variable could not promise that the
instance stays the same either, because another reference to it can exist.

Case: [classes/mut-field.kz](../corpus/classes/mut-field.kz)

Case: [classes/assign-through-path.kz](../corpus/classes/assign-through-path.kz)
```kurz
class Tool(mut int Uses)

class Cart(mut Tool Kit) {
    pub void Use() {
        Kit.Uses = 4
    }
}

// the field of the instance the path reaches changes for every holder of it, and no variable on the way is `mut`
cart = Cart(Tool(1))
kit = cart.Kit
cart.Kit.Uses = 7
print("{kit.Uses} {cart.Kit.Uses}")

// a field named alone in a method starts a path too
cart.Use()
print(kit.Uses)
```

Case: [classes/field-place-after-value.kz](../corpus/classes/field-place-after-value.kz)
```kurz
// A write into a list or a map a field holds goes into the instance the field holds once the value and the position or the key are
// read, since a call among them can give the field another one.
class Holder(int N) {
    pub mut List<int> Items = [1, 2, 3]
    pub mut Map<string, int> Names = Map<string, int>()
}

class Box(mut Holder Held)

int Value(Box box, int n) {
    box.Held = Holder(n)
    return 7
}

int Position(Box box, int n) {
    box.Held = Holder(n)
    return 1
}

string Key(Box box, int n) {
    box.Held = Holder(n)
    return "key"
}

b = Box(Holder(1))
b.Held.Items[1] = Value(b, 2)
print("{b.Held.N} {b.Held.Items[1]}")
b.Held.Items[Position(b, 3)] = 7
print("{b.Held.N} {b.Held.Items[1]}")
b.Held.Names["key"] = Value(b, 4)
print("{b.Held.N} {b.Held.Names.Count}")
b.Held.Names[Key(b, 5)] = 7
print("{b.Held.N} {b.Held.Names.Count}")
```

Case: [functions/capture-changes-instance.kz](../corpus/functions/capture-changes-instance.kz)
```kurz
class Counter(mut int Count) {
    pub void Add(int n) {
        Count = Count + n
    }
}

c = Counter(0)
bump = () => c.Add(1)
bump()
bump()
print(c.Count)
reset = () => { c.Count = 5 }
reset()
print(c.Count)
```

Case: [functions/capture-writes-field.kz](../corpus/functions/capture-writes-field.kz)
```kurz
class Box(mut List<int> Items)

b = Box([1, 0])
first = () => { b.Items[0] = 2 }
first()
print(b.Items)
```

Case: [functions/capture-calls-field-method.kz](../corpus/functions/capture-calls-field-method.kz)
```kurz
class Box(mut List<int> Items)

b = Box([1, 0])
more = () => b.Items.Add(3)
more()
print(b.Items)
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

### K3 (decided, §4) References with identity

Assigning a class instance does not copy it. Both variables refer to the same instance.

Case: [classes/reference.kz](../corpus/classes/reference.kz)
```kurz
class Counter(mut int Count)

a = Counter(0)
b = a
a.Count = 5
print(b.Count)
```

### K4 (decided, §4) Equality

A class with `mut` fields compares by identity. A class with no `mut` field and no `weak` reference in its fields'
types compares by content, each field by the equality Kurz gives its type, a `double` or `float` with NaN equal to
NaN as under D3 and K5. Across inheritance (K6, K10) K13 holds. A class with a `weak` field compares by identity
too, as one with a `mut` field does: what the field holds turns `null` when its target is freed (§4, against
leaving the field out of the comparison and the hash, and against comparing its target's identity, under which
equality and the hash change when the target is freed). So does a class whose field's type reaches a `weak`
reference, an item of a list, a key or a value of a map, a nullable or a field of a `data` value, `class
Club(List<weak Owner?> Members)`; content comes through K5's clause with fields that hold no `weak` (§4). A class
in between compares as its own class does, so a `weak` behind it does not count *(assumed)*.

Case: [classes/equality-identity.kz](../corpus/classes/equality-identity.kz)
```kurz
class Counter(mut int Count)

a = Counter(1)
b = Counter(1)
print(a == b)
print(a == a)
```

Case: [classes/equality-content.kz](../corpus/classes/equality-content.kz)
```kurz
class Label(string Text)

print(Label("x") == Label("x"))
```

Case: [classes/equality-weak-field.kz](../corpus/classes/equality-weak-field.kz)
```kurz
class Owner(string Name)
class Pet(string Name, weak Owner? Keeper)

o = Owner("Ann")
a = Pet("Rex", o)
b = Pet("Rex", o)
print(a == b)
print(a == a)
```

Case: [classes/equality-content-map.kz](../corpus/classes/equality-content-map.kz)
```kurz
class Tally(string Name, Map<string, int> Counts)

t = Tally("a", Map<string, int>())
print(t == t)
```

Case: [classes/equality-weak-derived.kz](../corpus/classes/equality-weak-derived.kz)
```kurz
// a field of a base type can hold a value of a derived type, so a `weak` field of the derived type makes the class compare by
// identity, whichever value an instance holds
class Owner(string Name)
data Base(string Label)
data Held(weak Owner? Keeper) : Base
class Box(string Name, Base B)

o = Owner("Ann")
a = Box("x", Held("l", o))
b = Box("x", Held("l", o))
print(a == b)
print(a == a)
print(Box("x", Base("l")) == Box("x", Base("l")))
```

Case: [classes/equality-weak-in-list.kz](../corpus/classes/equality-weak-in-list.kz)
```kurz
class Owner(string Name)
class Club(List<weak Owner?> Members)

o = Owner("Ann")
a = Club([o])
print(a == Club([o]))
print(a == a)
```

Case: [classes/property-equality.kz](../corpus/classes/property-equality.kz)
```kurz
class Point(int X) {
    pub int Loud => Say()

    int Say() {
        print("read")
        return X
    }
}

// a property is no field: equality compares the fields alone (K4), and runs no property, which would print
print(Point(1) == Point(1))
print(Point(1) == Point(2))
print(Point(1).Loud)
```

Case: [actors/immutable-instance.kz](../corpus/actors/immutable-instance.kz)
```kurz
class Order(string Customer, int Items)

actor Shop {
    mut List<Order> orders = []

    pub void Place(Order o) {
        orders.Add(o)
    }

    pub Order First() => orders[0]
}

order = Order("Ann", 3)
s = spawn Shop()
s.Place(order)
f = s.First()
print("{f.Customer} {f.Items}")
// `Order` has no `mut` field and no `weak` one, so it compares by content (K4), and the copy of its copy equals it
print(f == order)
```

Case: [actors/copy-map-instance-keys.kz](../corpus/actors/copy-map-instance-keys.kz)
```kurz
class Box(mut int N)
class Tag(string Name, Box Owner)
data Shelf(Tag First, Map<Tag, int> Counts)

int Found(Map<Box, string> known) {
    mut found = 0
    for e in known {
        if (known[e.Key] ?? "") == e.Value {
            found = found + 1
        }
    }

    return found
}

string ByBox(Map<Box, string> known, Box a, Box b) => "{known[a] ?? "none"} {known[b] ?? "none"}, {Found(known)} found"

string ByTag(Shelf s) {
    mut found = 0
    for e in s.Counts {
        if (s.Counts[e.Key] ?? 0) == e.Value {
            found = found + 1
        }
    }

    bob = Tag("bob", s.First.Owner)
    return "{s.Counts[s.First] ?? 0} {s.Counts[bob] ?? 0}, {found} found"
}

actor Hub {
    pub string Names(Map<Box, string> known, Box a, Box b) => ByBox(known, a, b)

    pub string Tags(Shelf s) => ByTag(s)

    pub string Moved(Map<Box, string> known) => "{Found(known)} found"
}

one = Box(1)
two = Box(2)
mut names = Map<Box, string>()
names[one] = "a"
names[two] = "b"
box = Box(3)
ann = Tag("ann", box)
mut counts = Map<Tag, int>()
counts[ann] = 3
counts[Tag("bob", box)] = 4
h = spawn Hub()
print(h.Names(copy names, copy one, copy two))
print(h.Tags(copy Shelf(ann, counts)))
mut kept = Map<Box, string>()
kept[Box(5)] = "e"
kept[Box(6)] = "f"
print(h.Moved(move kept))
print(ByBox(copy names, copy one, copy two))
print(ByTag(copy Shelf(ann, counts)))
```

Case: [actors/copies-beside-a-call.kz](../corpus/actors/copies-beside-a-call.kz)
```kurz
// a message copies an argument before a call that stands after it, where both reach an instance that holds no `mut` field: two copies of it are equal
class Box(mut int N)

class Tag(string Name)

class Both(Box B, Tag T)

class Many(List<Tag> All)

int Up(int n) => n + 1

actor Shop(int start) {
    pub void Take(Both m, Tag t, int n) {
        print("{m.B.N} {t.Name} {n}")
    }

    pub int Put(Both m, int n, Many y) => m.B.N + n + y.All.Count + start
}

tag = Tag("t")
shop = spawn Shop(1)
shop.Take(copy Both(Box(1), tag), tag, Up(2))
print(tag.Name)
both = Both(Box(2), tag)
many = Many([tag, tag])
print(shop.Put(copy both, Up(1), many))
print(shop.Put(copy both, Up(2), copy many))
```

### K13 (decided, §4) Equality across inheritance

What D15 says for `data` holds for classes: instances of different classes are never equal, whatever
their fields hold. The fields of the base count as fields of the class for K4, so one `mut` field
anywhere in the chain means identity. The `equal by` clause (K8) of the base is inherited, and a
clause of the derived class adds its fields to the base's: `Root` below compares by `Id` and `Level`.
It was chosen against a derived clause that replaces the base's;
against C#'s record equality, which compares the run-time types and every field with a
replacing clause, and against equality by the fields of the static type, under which `a == b` and `b
== a` can differ; the cost is that a base-typed collection cannot find an instance by a base-typed
key. `==` on a class that another class derives from, and a key of it, read the fields that count of
each class derived from it too, since the value can be an instance of any of them, so that such a
field of a type `==` does not take makes `==` on the base `type-mismatch`, at the comparison, whatever
the folder of the derived class, as D3 reads the fields of a type derived from a `data` type
*(assumed, §4: the build's reading of the rule that `==` on a `data` value that holds a map or a
function value is a compile error; C# takes `==` on any class or record, a class's comparing
references; the cost is that a class derived from the base, in any file of the program, can make `==`
on the base `type-mismatch` where no line changed, and that the check reads every class of the
program)*.

`==` on two values of an interface, and a key of an interface's type, read the classes that implement it as the paragraph above
reads the classes derived from a class: false where the classes of the two instances differ, else the class's own `==`, and its own
hash for a key. So a field of a type `==` does not take, among the fields that count of a class that implements the interface, makes
`==` on two values of the interface `type-mismatch`, at the comparison, and the interface as a map's key type `type-mismatch`, at
the type that names it *(assumed, §4: the cost is that of K13's reading of the classes derived from a class, and a test of the two
instances' classes at run time for each `==`)*. This speaks of a value whose class implements the interface. One of an actor, which
may implement an interface (U1), its own `==` and hash being those of the actor it names (U2), or of a type an `impl` block declares
stands open (§14).

Case: [classes/equality-inherited.kz](../corpus/classes/equality-inherited.kz)
```kurz
class User(string Name)
class Admin(int Level) : User
class Box(mut int Count)
class Tagged(string Tag) : Box

bool Same(User a, User b) => a == b

print(Same(Admin("Ann", 1), User("Ann")))
print(Admin("Ann", 1) == Admin("Ann", 1))
print(Tagged(0, "a") == Tagged(0, "a"))
```

Case: [classes/equality-clause-inherited.kz](../corpus/classes/equality-clause-inherited.kz)
```kurz
class User(int Id, mut string Name) equal by Id
class Admin(int Level) : User
class Root(int Level) : User equal by Level

print(Admin(1, "Ann", 2) == Admin(1, "Bea", 3))
print(Root(1, "Ann", 2) == Root(1, "Ann", 3))
print(Root(1, "Ann", 2) == Root(2, "Bea", 2))
```

Case: [classes/equality-derived-map.kz](../corpus/classes/equality-derived-map.kz)
```kurz
class Shape(string Name)
class Tally(Map<string, int> Counts) : Shape

bool Same(Shape a, Shape b) => a == b

print(Same(Shape("a"), Shape("a")))
```

### K5 (decided, §4) Equality by named fields

A class can replace the equality of K4 by naming the fields that count. Two instances are then equal when those fields are equal, and the
hash is derived from the same fields, so the two cannot disagree. Nothing else overrides equality: a class brings no comparison code of its
own. There are no operator declarations: `+` on two instances is a method, `a.Add(b)`, and `operator` is no core word (L18), so a
declaration of one is `syntax` (E4) (against C#'s operator declarations with `==`, `!=` and the comparisons excluded; the cost is that a
vector type reads as `a.Add(b).Scale(2)`). A method named `Equals` or `GetHashCode` on a class is the compile error `equals-method`, whose
message points to the `equal by` clause (K8), and `==` stays K4's and this rule's (§4, against `==` only where content equality is declared
and identity in a form of its own, as Rust has them, and against such a method as an ordinary member that changes nothing about `==`; the
cost is two names no method of a class can take). The id and its line, the method's, are decided too (§4). `a +
b` on two instances is `type-mismatch` (T1), the error of an arithmetic operator on operands it has no meaning for.
A `double` or `float` among the named fields compares as a field of a `data` value does
(D3), NaN equal to NaN; under K4's content equality it compares the same way. A named field whose type `==` does not take, a map among
them, makes `==` on the instances and a key of the class `type-mismatch`, at that `==` and at the line that writes the key type, as such a
field does in a `data` value (D3, M9): no named field is skipped (§4).

Case: [classes/equal-by-nan.kz](../corpus/classes/equal-by-nan.kz)
```kurz
class Point(double X, double Y, mut int Hits) equal by X, Y

double z = 0.0
nan = z / z
print(Point(nan, 0.0, 0) == Point(nan, 0.0, 1))
```

Case: [classes/operator-on-instances.kz](../corpus/classes/operator-on-instances.kz)
```kurz
class Vec(int X)

print(Vec(1) + Vec(2))
```

Case: [classes/equality-named.kz](../corpus/classes/equality-named.kz)
```kurz
class User(int Id, mut string Name) equal by Id

a = User(1, "Ann")
b = User(1, "Bea")
c = User(2, "Ann")
print(a == b)
print(a == c)
b.Name = "Ann"
print(a == b)
```

Case: [classes/operator-declaration.kz](../corpus/classes/operator-declaration.kz)
```kurz
class Vec(int X) {
    pub Vec operator +(Vec a, Vec b) => Vec(a.X + b.X)
}

print(Vec(1).X)
```

Case: [classes/equals-method.kz](../corpus/classes/equals-method.kz)
```kurz
class User(int Id) {
    pub bool Equals(User other) => Id == other.Id
}

print(User(1) == User(1))
```

Case: [null/narrowed-field-after-clause-key.kz](../corpus/null/narrowed-field-after-clause-key.kz)
```kurz
class Node(int V)
class Holder(mut Node? Head)
class K(int Id) equal by Id

h = Holder(Node(1))
k = K(1)
mut seen = Map<K, int>()
if h.Head != null {
    seen[k] = 2
    print(h.Head.V)
}
```

### K6 (decided, §4) Single inheritance and interfaces

A class inherits from at most one class and implements any number of interfaces, as in C#. A method with type parameters of
its own (T19) does not implement an interface's method that declares none: a class with `pub T Area<T>(T x)` alone for the interface's `int Area(int x)`
gets `missing-member` *(assumed, §4: the build's reading)*.

Case: [classes/inherit.kz](../corpus/classes/inherit.kz)
```kurz
interface Named {
    string Name()
}

class Animal {
    pub string Sound() => "quiet"
}

class Dog : Animal, Named {
    pub string Name() => "Rex"
}

void Describe(Named n) {
    print(n.Name())
}

d = Dog()
Describe(d)
print(d.Sound())
```

### K21 (decided, §4) `closed`

`closed` before `class`, `data` or `interface` closes the set of the type's direct descendants, as C# 15's `closed` does: a `match` over a `closed` type with an arm for each of its direct descendants covers it with no `else` (O8), where the
arms of every class derived from a class that is not `closed`, or implementing an interface that is not, still need one (C4; §5) (§4); an `else` or an arm of the type after those arms is `unreachable-arm`, in a `match` and among the arms of
a postfix `else` (O5) *(assumed, §4: C9's and C4's reading of arms that cover every case)*. The direct descendants of a class are the classes that name it as their base (K6), of a `data` type the `data` types
that do (D6), and of an interface the classes and actors that name it among their interfaces (K6, U1); a type derived from a direct descendant is that descendant's to cover, a direct descendant that is not `closed` is open again, and one
that is `closed` is covered by the arms of its own direct descendants *(assumed, §4: issue K720's reading)*. An `impl` block of a `closed` interface and an interface that extends a `closed`
interface are each a direct descendant of it: the block makes its type an arm of the interface, and the extending interface is an arm whose implementers a `match` covers by that interface's arm (§4, against a refusal with an id of its own).
A class that names both interfaces, the `closed` one and the one that extends it, is covered by the extending interface's arm and needs no arm of its own *(assumed, §4: a reading)*. An extending interface that is not `closed`
is open again, so the arms of its implementers one by one do not cover it, and an arm of an implementer after its arm is `unreachable-arm` *(assumed, §4: issue K720's reading for a direct descendant that is not `closed`, and C9's and
C4's reading of arms that cover every case)*. The build reads the narrowest form of both and says `not supported` to the rest *(assumed, §4: the narrowest form of it; of the rest, a block in another file than its interface and a
block for a class with a base or a derived class, for an actor or for a type that is no class are covered by the reading of §4's clause on `impl` blocks and `not supported` in this build, a block of an interface that is not `closed` and an
interface that extends one that is not `closed` are `not supported` by the build's reading, as this rule says of them, and the other forms are open, §14, which lists them: a method of a block that reads its instance or is called on its
class; an interface that extends two `closed` ones, and a `closed` interface that extends another; a class that names an extending interface and implements the `closed` one through it alone, which this build refuses with one `not supported`
for each such class, at the line where the class's list of bases names the extending interface, its text citing K21; a value of an extending interface where the `closed` one is required, and a method of the `closed` one read through it; and
an arm of the interface over a case whose class implements it by a block)*: a block with no modifier, of a `closed` interface, for a class of the program that has no base, that no class derives
from, and that does not implement the interface already, by naming it or by another block, holding a method for each method of the interface and nothing else, each written `pub`, a method without it being `interface-method-private` and no
form of the rest, whose methods read no instance and are called through the interface alone; and one `closed` interface after the `:` of an interface that is not `closed`, whose classes implement the `closed` interface too, by naming it or
by a block, and whose values are read as its own, not as values of the `closed` one. A block of an interface that is not `closed`, and an interface that extends one that is not `closed`, are `not supported` too *(assumed, §4: the build's
reading)*. A method of a block without `pub` is `interface-method-private`, as a class's (K7; §4), and arguments after the interface an interface extends are `syntax`, as after an interface in a class's list *(assumed, §4: K10's reading)*.
`closed` stands on a `data` type as on a class *(assumed, §4)*. A `closed` class or `data` type is made by the types derived from it alone: a call of its name, its bare name (D8) and `T.Make` of it (T33) are `closed-made`, while a class
derived from it calls it as its base (K10) *(assumed, §4: the refusal, as C# 15 makes a closed class abstract, and the id)*. A type of another package that derives from a `closed` type, or whose `impl` block declares that it meets a `closed`
interface, is a compile error *(assumed, §4)*. `closed` is a word only right before `class`, `data` or `interface`, and a name everywhere else (L18).

Case: [classes/closed-match.kz](../corpus/classes/closed-match.kz)
```kurz
closed class Shape
class Circle(int R) : Shape()
class Square(int Side) : Shape()
class Ring(int Inner) : Circle

string Describe(Shape s) => match s {
    Circle c => "circle {c.R}"
    Square q => "square {q.Side}"
}

print(Describe(Circle(2)))
print(Describe(Square(3)))
print(Describe(Ring(5, 1)))
```

Case: [classes/closed-not-exhaustive.kz](../corpus/classes/closed-not-exhaustive.kz)
```kurz
closed class Shape
class Circle(int R) : Shape()
class Ring(int Inner) : Circle
class Square(int Side) : Shape()

string Describe(Shape s) => match s {
    Ring r => "ring {r.Inner}"
    Square q => "square {q.Side}"
}

print(Describe(Square(1)))
```

Case: [classes/closed-else-unreachable.kz](../corpus/classes/closed-else-unreachable.kz)
```kurz
closed class Shape
class Circle(int R) : Shape()
class Square(int Side) : Shape()

string Describe(Shape s) => match s {
    Circle c => "circle {c.R}"
    Square q => "square {q.Side}"
    else => "other"
}

print(Describe(Square(1)))
```

Case: [classes/closed-arm-unreachable.kz](../corpus/classes/closed-arm-unreachable.kz)
```kurz
interface Voice {
    int Loud()
}

closed class Shape : Voice {
    pub int Loud() => 1
}

class Circle : Shape
class Square : Shape

class Bell : Voice {
    pub int Loud() => 2
}

int Level(Shape | Bell v) => match v {
    Circle c => c.Loud()
    Square s => s.Loud()
    Bell b => b.Loud()
    Voice x => x.Loud()
}

print(Level(Bell()))
```

Case: [classes/closed-data.kz](../corpus/classes/closed-data.kz)
```kurz
closed data Mark(int From)
data Dot : Mark
data Line(int To) : Mark

string Describe(Mark m) => match m {
    Dot d => "dot at {d.From}"
    Line l => "line from {l.From} to {l.To}"
}

print(Describe(Dot(1)))
print(Describe(Line(2, 3)))
```

Case: [classes/closed-interface.kz](../corpus/classes/closed-interface.kz)
```kurz
closed interface Shape {
    int Area()
}

class Dot : Shape {
    pub int Area() => 1
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int | Shape Find(int id) {
    if id == 1 {
        return Dot()
    }
    return Square(2)
}

int Size(int id) {
    v = Find(id) else {
        Dot d => d.Area()
        Square q => q.Area()
    }
    return v
}

print(Size(1))
print(Size(2))
```

Case: [classes/generic-class-closed-interface.kz](../corpus/classes/generic-class-closed-interface.kz)
```kurz
closed interface Kept {
    int Size()
}

class Shelf<T>(T First, int Room) : Kept {
    pub int Size() => Room
}

class Empty : Kept {
    pub int Size() => 0
}

// an arm takes one instance of a generic class, so that the `match` needs an `else`
string Said(Kept kept) => match kept {
    Shelf<string> s => "shelf of {s.Room}"
    else => "{kept.Size()}"
}

print(Said(Shelf(1, 7)))
print(Said(Shelf("c", 2)))
print(Said(Empty()))
```

Case: [classes/closed-impl.kz](../corpus/classes/closed-impl.kz)
```kurz
closed interface Shape {
    int Area()
}

class Dot : Shape {
    pub int Area() => 1
}

class Disc(int R)

impl Shape for Disc {
    pub int Area() => 12
}

int Size(Shape s) => match s {
    Dot d => d.Area()
    Disc c => c.R
}

int Area(Shape s) => s.Area()

print(Size(Dot()))
print(Size(Disc(2)))
print(Area(Disc(2)))
```

Case: [classes/closed-impl-not-exhaustive.kz](../corpus/classes/closed-impl-not-exhaustive.kz)
```kurz
closed interface Shape {
    int Area()
}

class Dot : Shape {
    pub int Area() => 1
}

class Disc(int R)

impl Shape for Disc {
    pub int Area() => 12
}

int Size(Shape s) => match s {
    Dot d => d.Area()
}

print(Size(Dot()))
```

Case: [classes/closed-extends.kz](../corpus/classes/closed-extends.kz)
```kurz
closed interface Shape {
    int Area()
}

interface Round : Shape {
    int Radius()
}

class Dot : Shape {
    pub int Area() => 1
}

class Disc(int R) : Shape, Round {
    pub int Area() => 3 * R * R
    pub int Radius() => R
}

class Ring(int Outer) : Shape, Round {
    pub int Area() => 3 * Outer * Outer
    pub int Radius() => Outer
}

int Size(Shape s) => match s {
    Dot d => d.Area()
    Round r => r.Radius()
}

print(Size(Dot()))
print(Size(Disc(2)))
print(Size(Ring(5)))
```

Case: [classes/closed-extends-not-exhaustive.kz](../corpus/classes/closed-extends-not-exhaustive.kz)
```kurz
closed interface Shape {
    int Area()
}

interface Round : Shape {
    int Radius()
}

class Dot : Shape {
    pub int Area() => 1
}

class Disc(int R) : Shape, Round {
    pub int Area() => 3 * R * R
    pub int Radius() => R
}

int Size(Shape s) => match s {
    Dot d => d.Area()
    Disc c => c.Area()
}

print(Size(Disc(2)))
```

Case: [classes/closed-made.kz](../corpus/classes/closed-made.kz)
```kurz
closed class Shape
class Circle(int R) : Shape()

void Draw(Shape s) {
    print("drawn")
}

Draw(Shape())
```

Case: [classes/generic-class-closed.kz](../corpus/classes/generic-class-closed.kz)
```kurz
closed class Shelf<T>(T Kept) {
    pub T Take() => Kept
}

string Told(Shelf<int> s) => "{s.Take()}"

print(Told(Shelf(3)))
```

Case: [control/match-closed-generic-derived.kz](../corpus/control/match-closed-generic-derived.kz)
```kurz
closed data Shape(int Id)

data Dot(int X) : Shape
data Many<T>(T Of) : Shape

string Name(Shape s) => match s {
    Dot d => "dot {d.X}"
    Many<int> m => "many {m.Of}"
}

print(Name(Dot(1, 2)))
```

No case: a type of another package derived from a `closed` type, since `std/` is the one package built beside a program and
declares no `closed` type.

### K7 (decided, §4) The body of a class

Class bodies follow C#. A class names its base class and its interfaces after `:`, the base class first. An interface is declared with `interface` and lists the signatures of its methods alone: a body of one is `syntax`, at the method (§4, against a default body as Rust's trait methods and C# 8's default interface methods have) *(assumed, §4: the id, as for text no rule gives a meaning, E4)*. The methods are visible wherever the interface is, and a method that implements one is written `pub`, as C# demands `public` of an implicit implementation: a class that names an interface and lacks one of its methods is the compile error `missing-member`, at the class, with the message naming the method, and a method that is there without `pub` is `interface-method-private`, at the method (against `pub` implied by the interface, under which a method that looks private is public, and against one id for both mistakes). A method implements an interface method when its name,
its parameter types in their order and its return type are the interface's; a `pub` method inherited from the base class counts, as in C#. The parameters it marks `mut` are the interface's too: one whose `mut` parameters differ implements nothing, and the class is `missing-member` (§4, against `mut` ignored, under which a call through the interface passes a value where the method takes a place, M7), and so are those it marks `move` *(assumed, §4: a method that takes what the call only lends lets go of what its caller still holds, U12)*. One inherited without `pub` does not count, and the class is `missing-member`; it implements the interface with a `pub` method of its own, which hides nothing, since a base method the class cannot see is hidden by nothing (below). A property, the class's own or inherited, is no method and implements none, since a call of its name calls the value it gives (below),
and the class is `missing-member` *(assumed, §4: as C# refuses a property for a method of an interface, CS0535)*. Nor does a `static` method, which takes no instance: the class is `missing-member`, as C# refuses it (CS0736) (§4). Between the braces of a class, a field is written `Type name`, with `mut` in front when it can be assigned and its first value after `=`, which may be any expression (against a constant, which F12 keeps for a parameter's default): it may read the parameters its primary constructor lists, whose fields are set before the defaults of the body (§4; a parameter that the short form takes for the base is none of them, its field being the base's, K10, *(assumed, §4)*), the fields declared above it and functions outside the class, and is evaluated in declaration order before the body of a constructor runs, as C# evaluates an initializer, which refuses an instance member there; a field declared below it, a method of its instance or `this` is
`unknown-name` (V10), while a `static` method of the class is a name there, as C# refuses no `static` member in an initializer (§4); the cost is that such a default runs at every construction, which a constant one does not. A default that builds its own class at every construction it runs in, itself or through the default of a class it builds, runs again at each construction it makes, so that the run recurses until it ends in `stack-overflow` (O11), as C# recurses on an initializer that constructs its own class, while a guarded one, which builds it on some paths alone, runs the constructions it makes as written and ends where they end (§8, against a compile error with an id of its own for such a default, which would refuse a guarded one too); the error line names the frame in which the stack ran out, in the allocator of `std/` or in a default, as O11 reads it, so no case pins it. A method is
written as a function (chapter 8). Further constructors, `static` members and `override` are written as in C#. What a further constructor may do to a field without `mut` is K14; what a `static` field may hold is K18. A method that a derived class overrides is marked `virtual` in the base and `override` in the derived class, as in C#: `override` on a method that the nearest base class declaring it marks neither `virtual` nor `override` is the compile error `override-without-virtual`, as is an `override` that marks other parameters `mut` or `move` than the method it would override *(assumed, §4: as C# finds no method to override where `ref` differs, CS0115)*, and a method of a derived class with the name and the parameters of a base method, without `override`, is `hides-member`, where C# hides it with a warning and offers `new`, which has no counterpart here (against every method being overridable without a marker, which would differ from C# and make the
compiler prove where a call is not virtual). As in C#, an `override` can be overridden again further down, the whole chain of bases is searched for the method, the parameters are compared by type and order and not by name (D11), a base method the derived class cannot see (F9) is hidden by nothing, and a method of an interface the class implements (K6) is no base method and takes no `override`. *(assumed: the last three readings, and that `override` with no base method at all is `override-without-virtual` as well)* The cost of an error where C# warns: adding a method to a base class breaks every derived class, in every package, that already has a method of that name and those parameters. There is no `sealed`, so every override can be overridden again, and an override has the return type of the method it overrides, where C# 9 allows a more derived class type (the exact return
type, against the covariant return of C# 9): an override whose return type differs is the compile error `override-return-type`, at the method (against `type-mismatch` at the method's line, whose message would name no override). An override is as visible as it writes, whatever the method it overrides writes: one without `pub` is private to its class, so a call through the base reaches it while a call on the derived type outside the class is `not-visible`, and one with `prot` is `prot` (§4, against C#'s compile error CS0507 for an override that changes the visibility and against the override taking the base method's visibility; the cost is a method that a call through the base reaches and a call on the derived type is refused). A class derived from the one with such an override takes it as the method of that name, so a call of it on that class is `not-visible` too, inside that class as
outside it, since both are outside the class that wrote the override, and its own override is as visible as it writes, `pub` where it writes `pub` *(assumed: the nearest override stands for the method it overrides, as F13's candidates are read)*. That `override` finds the nearest method of its name and parameters that its class sees, so a private override between hides nothing, and the method it overrides is the base's `virtual` one *(assumed: a private method is private to its type, F9, so no class derived from it sees it to override or to hide)*. A read-only property is written as C#'s expression-bodied property, `pub int Count => names.Count`: a type, a name, `=>` and one expression. It is read as `h.Count`, as a list's `xs.Count` is (M9), without a call, and has no setter (§4, against a method `h.Count()`, which departs from `h.Count` and from `xs.Count`, and against a `pub mut int Count` field kept in step, which any program could write). *(assumed, §4: the
expression runs at every read, as C#'s does, so a read that looks like a field's runs code; an assignment of a property, through an instance or by its name inside its class, is `assign-immutable`; a call `h.Count()` calls the value the property gives, as a field's value is called (F11), which is `type-mismatch` on an `int`; another form, an accessor `{ get; }`, a setter or parameters, is `syntax` (E4); inside its class a method or another property reads it by its name alone, as a field, and a field's default does not, where it is `unknown-name` as a method of the instance is (V10); its body may change the instance, as a method's does (K9); a property without `pub` is private to its class, and one marked `internal` is visible to the files of its folder, as every member marked so is (F9); a property and a field, a method or a parameter of the primary constructor of one name are `redeclared` (V9); a property is no field, so it
stands in no list of the fields (T33), in no text `print` gives (A5) and in no equality (K4, K5), and one named `Text` gives an instance no text (A5); a read is a call, so a test of one read narrows no other and the read ends what a test showed of a path through a `mut` field (N9), and its value is no place that `mut` passes (M7), that a `mut` method changes (M5) or that `&` takes (R10); a read through the class's name, or by the property's name alone in a `static` member, is `static-mismatch`, as a method of the instance is (K19); a read after `?.` (N5), where the checker reads a field alone, and a property marked `extern`, as a method so marked (R16), are `not supported`; a read in a constructor written in the body is a call of a method of the instance there, before its fields are assigned as after, and the build says `not supported` to such a constructor (K14))* *(assumed, §4: marked assumed there: a property of a base class is read through an instance of a
derived class and by its name alone in the derived class's methods, as C# reads an inherited property (K6), the nearest class up the chain that declares a member of the name giving it; a property of a base with none of `pub`, `prot` and `internal`, or one marked `internal` read in a derived class outside the base's folder, is `not-visible` in the derived class, as such a method of it is (F9); and `virtual`, `override` and `prot` on a property are `not supported`, as §14 leaves them open)* A member of a derived class with the name of a property of a base, a property, a field or a method whatever its parameters, and a property with the name of a method of a base, are `hides-member`, since a property has no override and a method of a property's name is no overload of it (§4, against an overload of a base property by a method with parameters and against C#'s hiding, CS0108, which `new` silences and Kurz has not; the cost is that a derived class reuses no such name
while §14 leaves a `virtual` or `override` property open). A property or a method of a base that the class cannot see, one with none of `pub`, `prot` and `internal`, or one marked `internal` where the class stands outside the base's folder, is hidden by nothing, as a method the class cannot see is (F9) *(assumed, §4: a reading)*. A property with the name of a field of a base is `redeclared` (V9), since the base's fields are the class's *(assumed, §4: the id of that case)*. A `static`, `virtual`, `override` or `prot` property, one in an interface or in the body of a `data` type, and one of `void` or of a type that lists cases beside its success are open (§14): C# takes a `static`, `virtual`, `override` or `protected` property, one in an interface and one in a struct or a record, refuses one of `void` (CS0547) and has no type that lists cases; Kurz can take each form as C# does, or refuse it, as it refuses a setter. The
build says `not supported` to each. Inside a method, a property or the default of a field declared after it in its class, a field whose name is also a name every file sees (W1), `Log`, `Environment` or `X86` among them, is the field wherever its name stands alone, before a member as alone, so that `Log.Add(note)` adds to a field `Log`, as C#'s lookup of a simple name finds a member of the enclosing type before a type of a namespace, and `this.Log` names the field as C#'s `this.` does; a method of such a class reaches the name every file sees through no other name (§4, against the name every file sees where a member follows it and against such a field refused at its declaration; assumed, §4: the reading of C#'s `this`, `this.Log` the field; assumed, §4: a default, a property and a field's default read as a method is, as C#'s lookup of a simple name finds a member of the enclosing type in each). So
is a property of such a name before a member, except in a field's default; in the default of a field declared before a field of such a name, and in any field's default of a class with a property of such a name, the name before a member is `unknown-name`, as the name alone is there (assumed, §4: a default). That is the reading of a member of another type than the one that the name means outside the class, `List<string> Log`. Where the type of a field, a `static` field or a property is the type that the member's name means outside the class, `Price Price`, `Mode Mode` or `Sha256 Sha256`, both meanings are in reach inside a type with that member, a `data` type among them, as C# reads a name that is a member and the type of that member both (its specification, "Identical simple names and type names"): `Price(3)` makes a value of the type, and `Mode.Plain` is the type's member where no value of the type has
a member of that name; where one has, and wherever the name stands alone, it is the class's member, and in a field's default both meanings are in reach as in a method (§4, against the type wherever a call names one, as W1 had it, and against the field always, under which `Mode == Mode.Plain` cannot be written beside `Mode Mode`; the cost is a name that means two things in one method, which what stands behind it tells apart). Where the type has a `static` function and a value of it a method, both of the one name, the name before it is the class's member, where the field's value has such a member: beside `Price Price`, `Price.Plus(5)` is `argument-mismatch` where a value has `Plus()` and the type a `static` `Plus(int cents)`, where C# puts both into the choice of the overload; the cost is a function that only code outside the class reaches by that name. A member of another type, `int Price`,
stays the member in every shape (W1). A nullable member, `Mode? Mode`, counts as one of its type; before written type arguments and behind `spawn` (U2) the name is the type whatever field or property has it, `Box<int>(3)` beside a field `Box`, as C# finds no field for a name with type arguments (its specification, 12.8.4); and a method of the name stays the method, `Box<int>(3)` too beside a method `Box<T>` *(assumed, all three, §4)*. So does a member whose type is the generic type of its name with any type arguments: beside `Box<int> Box`, `Box("a")` makes a `Box<string>` and `Box.Of(4)` calls the type's function, each with type arguments of its own (T27) *(assumed, §4: decided is no generic type, and for C# the name alone is no generic type)*.

Case: [classes/field-named-as-its-type.kz](../corpus/classes/field-named-as-its-type.kz)
```kurz
// A field that has the name of its own type is the field where its name stands alone, and the type before a `(` and before a member that
// the type has and no value of it, in a field's default, in a method and in a `static` one.
data Price(int Cents) {
    pub static Price Zero() => Price(0)
}

class Order(int cents) {
    pub mut Price Price = Price(cents)

    pub void Raise() {
        Price = Price(Price.Cents + 2)
    }

    // an `attempt` and a lambda take the field's value with them, under its name
    pub int Tried() {
        n = attempt {
            Price(5).Cents + Price.Cents + Price.Zero().Cents
        } else {
            else => 0
        }
        f = (int k) => Price(k).Cents + Price.Cents + Price.Zero().Cents
        return n + f(4)
    }

    pub static Price Free() => Price.Zero()

    pub static Price Last() => Price(9)
}

o = Order(3)
print(o.Price.Cents)
o.Raise()
print(o.Price.Cents)
print("{Order(4).Price.Cents} {Order.Free().Cents} {Order.Last().Cents} {Order(4).Tried()}")
```

Case: [classes/field-named-as-its-class.kz](../corpus/classes/field-named-as-its-class.kz)
```kurz
// Beside a field `Shop Shop`, `Shop.Most` reads the `static` field of the class, `Shop.Made(...)` calls its `static` method, and `Shop.Size()` the
// method of the field's instance.
class Shop(int size) {
    pub static int Most = 9

    pub static Shop Made(int n) => Shop(n + 1)

    pub int Size() => size
}

class Town(Shop Shop) {
    pub string Told() => "{Shop.Most} {Shop.Size()}"

    pub int Next() => Shop.Made(Shop.Size() + 1).Size()
}

t = Town(Shop(4))
print(t.Told())
print(t.Next())
```

Case: [classes/property-named-as-its-type.kz](../corpus/classes/property-named-as-its-type.kz)
```kurz
// A property and a `static` field that have the name of their type are read as a field is: `Level` alone is the member's value, which a `match`
// takes too, and `Level.High` is a value of the enum.
enum Level { Low, High }

class Sensor(int n) {
    pub Level Level => n > 10 ? Level.High : Level.Low

    pub bool IsHigh() => Level == Level.High

    pub int Weight() => match Level {
        Level.Low => 1
        Level.High => 5
    }
}

class Alarm {
    pub static Level Level = Level.High

    pub static bool RingsFor(Sensor s) => s.Level == Level
}

print("{Sensor(3).Level} {Sensor(30).Level}")
print(Sensor(11).IsHigh())
print("{Sensor(3).Weight()} {Sensor(30).Weight()}")
print("{Alarm.Level} {Alarm.RingsFor(Sensor(3))} {Alarm.RingsFor(Sensor(30))}")
```

Case: [classes/type-argument-hides-no-type.kz](../corpus/classes/type-argument-hides-no-type.kz)
```kurz
// Before written type arguments a name is the type whatever field has it: `Box<int>(3)` beside a field `Box<int> Box`, `List<int>()` beside a field
// `int List`. Without them it is the type beside a field of it, whatever type arguments the field's has: `Box("a")`, `Box.Of(5)`.
data Box<T>(T Held) {
    pub static Box<T> Of(T held) => Box<T>(held)
}

class Store(Box<int> Box, int List) {
    pub string Told() => "{Box<int>(3).Held} {Box.Held}"

    pub string Given() => "{Box("a").Held} {Box.Of(5).Held} {Box.Held}"

    pub string Counted() {
        mut all = List<int>()
        all.Add(List)
        all.Add(5)
        return "{all.Count} {List}"
    }
}

s = Store(Box(4), 1)
print(s.Told())
print(s.Counted())
print(s.Given())
```

Case: [classes/method-named-as-a-type.kz](../corpus/classes/method-named-as-a-type.kz)
```kurz
// A method that has the name of a type stays the method inside its class, before written type arguments too.
data Price(int Cents)
data Box<T>(T Held)

class Order(int cents) {
    int Price(int n) => cents * n

    T Box<T>(T held) => held

    pub int Twice() => Price(2)

    pub int Three() => Box<int>(3)
}

print("{Order(4).Twice()} {Order(4).Three()}")
```

Case: [classes/field-named-as-its-type-value-member.kz](../corpus/classes/field-named-as-its-type-value-member.kz)
```kurz
// Where the type has a function and a value of it a method of the one name, the name before it is the field, `Price.Plus()`, and the type's
// own function is reached outside the class, where C# would let the arguments choose between the two.
data Price(int Cents) {
    pub int Plus() => Cents + 1

    pub static int Plus(int cents) => cents + 1
}

class Order(Price Price) {
    pub int Next() => Price.Plus()
}

print("{Order(Price(3)).Next()} {Price.Plus(5)}")
```

Case: [classes/field-named-as-another-type.kz](../corpus/classes/field-named-as-another-type.kz)
```kurz
// A field whose type is another one than its name's stays the field before a `(`: `Price` is an `int` here, which nothing calls.
data Price(int Cents)

class Order(int Price) {
    pub int Cents() => Price

    pub int Raised() => Price(3).Cents
}

print(Order(4).Cents())
```

Case: [data/field-named-as-its-enum.kz](../corpus/data/field-named-as-its-enum.kz)
```kurz
// In a method of a `data` type with a field `Status Status`, `Status.Open` is the value of the enum, since no value of it has a member
// `Open`, and `Status` alone is the field.
enum Status { Open, Closed }

data Order(Status Status) {
    pub bool IsOpen() => Status == Status.Open

    pub Order Close() => this with { Status = Status.Closed }

    pub int Place() => match Status {
        Status.Open => 1
        Status.Closed => 2
    }
}

o = Order(Status.Open)
print("{o.IsOpen()} {o.Close().IsOpen()}")
print(o.Close().Status)
print(o.Close().Place())
```

Case: [data/field-named-as-its-type-nullable.kz](../corpus/data/field-named-as-its-type-nullable.kz)
```kurz
// A nullable field `Price? Price` counts as one of its type: `Price(7)` makes a value, `Price.Zero()` calls the type's function, and behind a
// check `Price.Cents` reads the field's value.
data Price(int Cents) {
    pub static Price Zero() => Price(0)
}

data Order(Price? Price) {
    pub Price Paid() => Price != null ? Price : Price.Zero()

    pub Order Set() => Order(Price(7))

    pub int Cents() => Price != null ? Price.Cents : 0
}

print(Order(null).Paid().Cents)
print(Order(null).Set().Paid().Cents)
print("{Order(null).Cents()} {Order(Price(4)).Cents()}")
```

Case: [data/field-named-as-another-enum.kz](../corpus/data/field-named-as-another-enum.kz)
```kurz
// A field whose type is another one than its name's stays the field before a `.`: `Status` is an `int` here, which has no member `Open`.
enum Status { Open, Closed }

data Order(int Status) {
    pub bool IsOpen() => Status == 1

    pub Status Next() => Status.Open
}

print(Order(4).IsOpen())
```

Case: [data/static-method-generic-alone.kz](../corpus/data/static-method-generic-alone.kz)
```kurz
// in the type's own code a `static` method named alone has the type parameters that stand around the code
data Pair<A, B>(A One, B Two) {
    static A Kept(A x) => x
    static int Count() => 2
    static int Twice() => Count() + Count()
    static Pair<int, B> With(int x, B y) => Pair(x, y)

    pub A First() => Kept(One)
    pub int Size() => Twice()
    pub Pair<int, B> Seven() => With(7, Two)
}

pair = Pair(1, "a")
print(pair.First())
print(pair.Size())
print("{pair.Seven().One} {pair.Seven().Two}")
```

Case: [classes/property-named-as-a-prelude-name.kz](../corpus/classes/property-named-as-a-prelude-name.kz)
```kurz
// A property named as a name every file sees is the property before a member, in a method and in another property of the class, as a field of
// such a name is: `X86`, whose members are instructions, and `Path`, whose members are functions, among them.
class Sink {
    mut int Told = 0
    pub int Count => Told

    pub void Say(string text) {
        Told += 1
        print("told {text}")
    }
}

class Report(Sink Kept) {
    pub Sink Log => Kept
    pub Sink X86 => Kept
    pub Sink Path => Kept
    pub int Lines => X86.Count

    pub void Write() {
        Log.Say("a")
        X86.Say("b")
        Path.Say("c")
    }
}

report = Report(Sink())
report.Write()
print(report.Lines)
```

Case: [classes/field-named-as-a-prelude-name.kz](../corpus/classes/field-named-as-a-prelude-name.kz)
```kurz
// Inside its class's method a field named as a name every file sees, `Log`, is the field before a member as alone, as C#'s
// lookup of a simple name finds a member of the enclosing type first, and `this.Log` names it as C#'s `this.` does.
class Account(mut List<string> Log) {
    pub void Note(string note) {
        Log.Add(note)
    }

    pub int Count() => Log.Count

    pub int Named() => this.Log.Count
}

a = Account(List<string>())
a.Note("x")
print(a.Count())
print(a.Named())
print(a.Log.Count)
```

Case: [classes/override-private.kz](../corpus/classes/override-private.kz)
```kurz
class Animal {
    pub virtual string Sound() => "quiet"
}

class Dog : Animal {
    override string Sound() => "woof"
}

Animal a = Dog()
print(a.Sound())
```

Case: [classes/override-private-not-visible.kz](../corpus/classes/override-private-not-visible.kz)
```kurz
class Animal {
    pub virtual string Sound() => "quiet"
}

class Dog : Animal {
    override string Sound() => "woof"
}

print(Dog().Sound())
```

Case: [classes/field-default-expression.kz](../corpus/classes/field-default-expression.kz)
```kurz
int Three() => 3

class Box {
    int size = Three()

    pub int Size() => size
}

print(Box().Size())
```

Case: [classes/field-default-order.kz](../corpus/classes/field-default-order.kz)
```kurz
int Note(string s, int v) {
    print(s)
    return v
}

class Counter(int Start) {
    int next = Note("b", Start + 1)
    int last = Note("c", next + 1)

    pub int Last() => last
}

print(Counter(Note("a", 1)).Last())
```

Case: [classes/field-counted.kz](../corpus/classes/field-counted.kz)
```kurz
class Bag(string Name) {
    mut List<string> items = [Name]
    string title = "bag of {Name}"
    string first = Name

    pub void Add(string x) {
        items.Add(x)
    }

    pub string Text() => "{title}: {items.Count}, first {first}"
}

b = Bag("ann")
b.Add("pen")
print(b)
```

Case: [classes/field-default-below.kz](../corpus/classes/field-default-below.kz)
```kurz
class Box(int Side) {
    int area = Side * depth
    int depth = 2

    pub int Area() => area
}

print(Box(3).Area())
```

Case: [actors/constructor-this-refused.kz](../corpus/actors/constructor-this-refused.kz)
```kurz
actor B {
    pub int Ask(A x) => 0
}

actor A(B Other) {
    int first = Other.Ask(this)
    List<int> items = [1, 2, 3]

    pub int Peek() => items.Count
}

print(spawn A(spawn B()).Peek())
```

Case: [classes/interface-method-inherited-private.kz](../corpus/classes/interface-method-inherited-private.kz)
```kurz
interface Shape {
    int Area()
}

class Base {
    int Area() => 1
}

class Dot : Base, Shape {
    pub int Size() => 2
}

print(Dot().Size())
```

Case: [classes/field-default-static-method.kz](../corpus/classes/field-default-static-method.kz)
```kurz
class Grid(int Side) {
    int cells = Area(Side) + Border()

    pub static int Area(int side) => side * side
    static int Border() => 3

    pub int Cells() => cells
}

print(Grid(2).Cells())
print(Grid(3).Cells())
```

Case: [classes/field-default-method-hides-function.kz](../corpus/classes/field-default-method-hides-function.kz)
```kurz
int Get() => 9

class C(int V) {
    int a = Get()

    pub int Get() => V

    pub int A() => a
}

print(C(1).A())
```

Case: [classes/field-default-static-hides-function.kz](../corpus/classes/field-default-static-hides-function.kz)
```kurz
int Get() => 9

class C(int V) {
    int a = Get()

    static int Get() => 2

    pub int A() => a
}

print(C(1).A())
```

Case: [classes/method-default.kz](../corpus/classes/method-default.kz)
```kurz
data Rate(int PerSecond = 1)

class Meter(int Scale) {
    pub static int Unit(Rate r = Rate()) => r.PerSecond

    pub int Read(int n, Rate r = Rate(PerSecond: 2)) => Scale * n * r.PerSecond
}

print(Meter.Unit())
print(Meter.Unit(Rate(5)))
m = Meter(10)
print(m.Read(1))
print(m.Read(1, r: Rate(3)))
```

Case: [classes/method-default-not-constant.kz](../corpus/classes/method-default-not-constant.kz)
```kurz
string Pick() => "hi"

class Greeter {
    pub static void Greet(string name, string word = Pick()) {
        print("{word} {name}")
    }
}

Greeter.Greet("Ann")
```

Case: [classes/method-default-field.kz](../corpus/classes/method-default-field.kz)
```kurz
class Counter(int Start) {
    pub int Next(int from = Start) => from + 1
}

print(Counter(1).Next(2))
```

Case: [classes/field-weak.kz](../corpus/classes/field-weak.kz)
```kurz
class Owner(string Name)

class Pet {
    pub mut weak Owner? keeper = null

    pub string Who() => keeper?.Name ?? "none"
}

o = Owner("ann")
p = Pet()
print(p.Who())
p.keeper = o
print(p.Who())
```

Case: [classes/body.kz](../corpus/classes/body.kz)
```kurz
class Counter {
    mut int count = 0
    pub static int Step = 2

    pub void Add() {
        count = count + Step
    }

    pub int Value() => count
}

c = Counter()
c.Add()
c.Add()
print(c.Value())
print(Counter.Step)
```

Case: [classes/inherit.kz](../corpus/classes/inherit.kz)

Case: [classes/override-without-virtual.kz](../corpus/classes/override-without-virtual.kz)
```kurz
class Animal {
    pub string Sound() => "quiet"
}

class Dog : Animal {
    pub override string Sound() => "woof"
}

print(Dog().Sound())
```

Case: [classes/generic-class-override.kz](../corpus/classes/generic-class-override.kz)
```kurz
interface Named {
    string Name()
}

// the class names an interface alone, no base class, so there is nothing its method overrides
class Shelf<T>(T Kept) : Named {
    pub override string Name() => "shelf"
}

print(Shelf(3).Name())
```

Case: [classes/hides-member.kz](../corpus/classes/hides-member.kz)
```kurz
class Animal {
    pub virtual string Sound() => "quiet"
}

class Dog : Animal {
    pub string Sound() => "woof"
}

print(Dog().Sound())
```

Case: [classes/interface-missing-member.kz](../corpus/classes/interface-missing-member.kz)
```kurz
interface Shape {
    int Area()
}

class Dot : Shape {
    pub string Text() => "dot"
}

print(Dot().Text())
```

Case: [classes/interface-method-private.kz](../corpus/classes/interface-method-private.kz)
```kurz
interface Shape {
    int Area()
}

class Dot : Shape {
    int Area() => 1
}

print("dot")
```

Case: [classes/interface-method-move-differs.kz](../corpus/classes/interface-method-move-differs.kz)
```kurz
interface Counter {
    int Count(List<int> items)
}

class Taker : Counter {
    pub int Count(move List<int> items) => items.Count
}

print(1)
```

Case: [classes/override-move-differs.kz](../corpus/classes/override-move-differs.kz)
```kurz
class Counter {
    pub virtual int Count(List<int> items) => items.Count
}

class Taker : Counter {
    pub override int Count(move List<int> items) => items.Count
}

print(1)
```

Case: [classes/override-mut-differs.kz](../corpus/classes/override-mut-differs.kz)
```kurz
class Step {
    pub virtual int Go(int n) => n
}

class Jump : Step {
    pub override int Go(mut int n) {
        n = n + 1
        return n
    }
}

print(1)
```

Case: [classes/interface-method-mut-differs.kz](../corpus/classes/interface-method-mut-differs.kz)
```kurz
interface Bump {
    void Go(mut int n)
}

class Step : Bump {
    pub void Go(int n) {
        print(n)
    }
}

print(1)
```

Case: [classes/interface-method-body.kz](../corpus/classes/interface-method-body.kz)
```kurz
interface Shape {
    int Area()
    string Text() => "area {Area()}"
}

class Dot : Shape {
    pub int Area() => 1
    pub string Text() => "dot"
}

Shape s = Dot()
print(s.Area())
```

Case: [classes/override-return-type.kz](../corpus/classes/override-return-type.kz)
```kurz
class Animal {
    pub virtual string Sound() => "quiet"
}

class Dog : Animal {
    pub override int Sound() => 1
}

print(Dog().Sound())
```

Case: [classes/generic-class-virtual.kz](../corpus/classes/generic-class-virtual.kz)
```kurz
// a `virtual` method of a generic class, which nothing overrides, runs as any other
class Shelf<T>(T First, int Room) {
    pub virtual int Sum(int n) => n + Room
}

print("{Shelf("a", 4).Sum(3)} {Shelf(2.5, 5).Sum(3)}")
```

Case: [classes/static-members.kz](../corpus/classes/static-members.kz)
```kurz
class Money(int Cents) {
    pub static Money Of(int units) => Money(units * 100)

    pub int Units() => Cents / 100
}

print(Money.Of(3).Units())
```

Case: [classes/property.kz](../corpus/classes/property.kz)
```kurz
class Bag(string Name) {
    mut List<int> items = [1]

    pub int Count => items.Count
    pub string Label => "{Name}: {Count}"

    pub void Add(int x) {
        items.Add(x)
    }

    pub int Twice() => Count * 2
}

b = Bag("ann")
print(b.Count)
b.Add(5)
print(b.Count)
print(b.Twice())
print(b.Label)
```

Case: [classes/property-assign.kz](../corpus/classes/property-assign.kz)
```kurz
class Bag {
    mut List<int> items = []

    pub int Count => items.Count
}

b = Bag()
b.Count = 3
print(b.Count)
```

Case: [classes/property-call.kz](../corpus/classes/property-call.kz)
```kurz
class Bag {
    mut List<int> items = []

    pub int Count => items.Count
}

b = Bag()
print(b.Count())
```

Case: [classes/property-redeclared.kz](../corpus/classes/property-redeclared.kz)
```kurz
class Bag {
    mut List<int> items = []

    pub int Count => items.Count
    pub int Count(int x) => items.Count + x
}

print(Bag().Count)
```

Case: [classes/property-mut.kz](../corpus/classes/property-mut.kz)
```kurz
void Bump(mut int n) {
    n = n + 1
}

class Counter {
    mut int count = 0

    pub int Count => count

    pub void Run() {
        Bump(mut Count)
    }
}

Counter().Run()
```

Case: [classes/property-change.kz](../corpus/classes/property-change.kz)
```kurz
class Bag {
    mut List<int> items = []

    pub List<int> Items => items
}

b = Bag()
b.Items.Add(1)
print(b.Items.Count)
```

Case: [classes/property-nullable.kz](../corpus/classes/property-nullable.kz)
```kurz
class Page(string? Words) {
    pub string? Note => Words

    pub int Size() {
        return (Note ?? "").Bytes.Count
    }
}

print(Page(null).Note ?? "none")
note = Page("a").Note
if note != null {
    print(note.Bytes.Count)
}

if Page(null).Note == null {
    print("no note")
}

print(Page("notes").Size())
```

Case: [classes/property-union.kz](../corpus/classes/property-union.kz)
```kurz
data Dot(int X)
data Bar(int N)
union Shape(Dot, Bar)

class Board(int N) {
    pub Shape First => N > 0 ? Bar(N) : Dot(1)
    pub Shape? Last => N > 5 ? Bar(N) : null

    pub int Size() => match First {
        Dot d => d.X
        Bar b => b.N
    }
}

string Told(Shape s) => match s {
    Dot d => "a dot at {d.X}"
    Bar b => "a bar of {b.N}"
}

match Board(0).First {
    Dot d => print(d.X)
    Bar b => print(-b.N)
}
print(Board(4).Size())
if Board(4).Last == null {
    print("none")
}

last = Board(7).Last
if last != null {
    print(Told(last))
}
```

Case: [classes/property-weak.kz](../corpus/classes/property-weak.kz)
```kurz
class Folder(string Name)

class Page(weak Folder? In) {
    pub weak Folder? Up => In

    pub int Size() {
        up = Up
        if up != null {
            return up.Name.Bytes.Count
        }

        return 0
    }
}

Page Loose() => Page(Folder("lost"))

home = Folder("home")
page = Page(home)
print(page.Up != null)
print(page.Up?.Name ?? "gone")
print(page.Size())
print(Loose().Up?.Name ?? "gone")
```

Case: [classes/property-equality.kz](../corpus/classes/property-equality.kz)

Case: [classes/property-inherited.kz](../corpus/classes/property-inherited.kz)
```kurz
class Bag(List<int> Items) {
    pub int Count => Items.Count
}

class Named(string Name) : Bag {
    pub int Twice() => Count * 2
    pub string Label => "{Name} ({Count})"
}

n = Named([1, 2], "Ann")
print(n.Count)
Bag b = n
print(b.Count)
print(n.Twice())
print(n.Label)
```

Case: [classes/property-hides.kz](../corpus/classes/property-hides.kz)
```kurz
class Bag(List<int> Items) {
    pub int Count => Items.Count
}

class Big(int Size) : Bag {
    pub int Count(int x) => x
}

print(Big([1], 3).Count(2))
```

Case: [classes/property-static-mismatch.kz](../corpus/classes/property-static-mismatch.kz)
```kurz
class C {
    pub int Count => 1
}

print(C.Count)
```

Case: [functions/lambda-in-field-value.kz](../corpus/functions/lambda-in-field-value.kz)
```kurz
List<int> Passing(List<int> xs, (int) => bool test) => from x in xs where test(x)

// a lambda in the `=` of a field takes the value of each field it reads by its name that cannot change, and not the instance
// (issue K1085), so that the field that holds it closes no ring
class Named(string Name, int Side) {
    pub mut () => string Say = () => "one {Name}"
    pub () => int Twice = () => Side * 2
    pub List<int> Sides = Passing([1, 2, 3], n => n * 4 > Side)
}

named = Named("a", 4)
print(named.Say())
print(named.Twice())
named.Say = () => "two"
print(named.Say())
print(named.Sides)
```

### K18 (decided, §3, §4, §6) What a `static` field may hold

A `static` field exists once for the program, so it holds an immutable value only: `static mut`, and a static field whose type is or
holds a class, are the compile error `static-state`. A `mut` field would be state that every actor reaches, against the record's section
6; a class instance, mutable or not, lives in one actor's heap, which no other actor reaches into, and so does one inside a
`List<Button>`. It was chosen against one copy per actor. *(assumed: that the heap is the reason for an immutable class and for a value
that holds one, and that a static field of a generic class exists once per type argument, as in C#)* A static field whose type is or
holds an interface's type, a function type or a type parameter is `static-state` too, whatever the program puts there: the field is read
by its written type, and each of the three may hold a class instance, as rustc asks `Sync` of a `static`'s written type (§4).
The type it reads is always written, a field being written `Type name` (K7): a `static` field with no type is
`syntax`, and `static mut` with no type, the one field the front end reads without one, as a mutable variable is written (V2), is
`static-state` by its `mut` *(assumed: as §4 marks it)*. A name no declaration gives in a static field's written type is that name's
`unknown-name` (V10), the type read whole before it is judged, and an initial value not of that type gives way to `static-state`, the
value read after the type *(assumed: as §4 marks it)*. The case `static-field` shows a static field that is allowed. R13's state at the
top level of a file, in a package granted `allow raw`, is the one exception the record decides to the reason of this rule, a C library's
global variables standing open (§14) (§3), and a `static mut` field stays `static-state` there too *(assumed: as §3 marks it)*. An
assignment of a `static` field without `mut`, which holds one immutable value for the program, is the compile error `assign-immutable`,
as one of a field without `mut` is *(proposed: the error, which the record does not name)*; one of a `static mut` field adds nothing to
the field's `static-state` (E1). What the value holds is changed through the field no more than the field is: a method that changes the
value it is called on, `Add` of a list among them, and the field passed as `mut` are the compile error `mut-required`, as on a name
without `mut` (M5, M7), and an assignment of an item, an entry or a field of the value is `assign-immutable` *(proposed: the two errors,
which the record does not name)*; `mut own = Table.Words` gives a copy to change (M3). A `static` field without `=` is the compile error
`field-unassigned`, at the field: no constructor assigns a `static` field, and Kurz has no zero value it could hold (K14).

Case: [classes/body.kz](../corpus/classes/body.kz)
Case: [classes/generic-class-static.kz](../corpus/classes/generic-class-static.kz)
```kurz
// a `static` field whose type names no type parameter is one for every instance of the class, read by its name in a method
class Shelf<T>(T First) {
    pub static int Least = 3

    pub int Lowest() => Least
}

print("{Shelf(4).Lowest()} {Shelf("a").Lowest()} {Shelf.Least}")
```

Case: [classes/static-field.kz](../corpus/classes/static-field.kz)
```kurz
class Money(int Cents) {
    pub static int CentsPerUnit = 100
}

print(Money.CentsPerUnit)
```

Case: [classes/static-field-widened-constant.kz](../corpus/classes/static-field-widened-constant.kz)
```kurz
class Scale {
    pub static int Whole = 1
    pub static double Wide = Whole
    pub static float Half = 0.5
    pub static long Large = 9007199791611905
    pub static float Near = Large
    pub static decimal Money = Whole
}

print(Scale.Wide)
print(Scale.Half)
print(Scale.Near == 9007200328482816.0f)
print(Scale.Money)
```

Case: [classes/static-mut.kz](../corpus/classes/static-mut.kz)
```kurz
class Counter {
    pub static mut int Total = 0

    pub void Add() {
        Total = Total + 1
    }
}

Counter().Add()
print(Counter.Total)
```

Case: [classes/static-instance.kz](../corpus/classes/static-instance.kz)
```kurz
class Counter(int Count)

class Registry {
    pub static Counter Zero = Counter(0)
}

print(Registry.Zero.Count)
```

Case: [classes/static-assign.kz](../corpus/classes/static-assign.kz)
```kurz
class Limits(int Size) {
    pub static int Max = 10
}

Limits.Max = 20
print(Limits.Max)
```

Case: [classes/static-text-reads-unassigned.kz](../corpus/classes/static-text-reads-unassigned.kz)
```kurz
// a field whose text reads another one adds no error to that of the other's declaration, and hides none
class Sign {
    pub static string Text = "{Sign.Size}px"
    pub static int Size
}

print(Sign.Text)
```

Case: [classes/static-unassigned.kz](../corpus/classes/static-unassigned.kz)
```kurz
class Limits(int Size) {
    pub static int Max
}

print(Limits(1).Size)
```

Case: [classes/static-first-read-values.kz](../corpus/classes/static-first-read-values.kz)
```kurz
// a field computed at its first read holds a value that no actor owns, here a list, a map, a data value, a derived one, an enum's
// value, a text, a list of lists and an `int?`. What a program changes is its own copy, and the field stays as it was computed
enum Color { Red, Green }

data Point(int X, List<string> Names)

data Shape
data Round(string Name, double R) : Shape

Map<string, int> Build() {
    print("building")
    mut made = Map<string, int>()
    for i in 0..<20 {
        made["k{i}"] = i
    }

    return made
}

Color Pick(int n) => n == 1 ? Color.Green : Color.Red

int? Half(int n) => n % 2 == 0 ? n / 2 : null

class T {
    pub static List<string> Names = ["a{1}", "b{2}"]
    pub static Map<string, int> Ages = Build()
    pub static Point P = Point(4, Names)
    pub static Color C = Pick(1)
    pub static Shape S = Round("r{3}", 2.5)
    pub static string Text = "x{Names.Count}y"
    pub static List<List<string>> Deep = [Names, ["z{1}"], Names]
    pub static int? Six = Half(12)
}

print("{T.Ages.Count} {T.Ages["k7"] ?? 0}")
print(T.P)
print("{T.C} {T.S}")
print(T.Text)

mut names = T.Names
names.Add("c")
print("{names} {T.Names}")

mut ages = T.Ages
ages["k7"] = 70
print("{ages["k7"] ?? 0} {T.Ages["k7"] ?? 0}")
mut sum = 0
for name, age in T.Ages {
    sum = sum + age
}

print(sum)

mut deep = T.Deep
deep[1].Add("w{2}")
deep[0][0] = "changed"
print(deep)
print(T.Deep)

mut first = T.Deep[0]
first.Add("more")
print("{first} {T.Deep[0]}")

moved = T.P with { X = 5 }
print("{moved} {T.P.X}")
if T.Six != null {
    print(T.Six + 0)
}
```

Case: [actors/static-first-read-once.kz](../corpus/actors/static-first-read-once.kz)
```kurz
// many actors read a field at once, on several threads: one of them computes its value, and the others wait for it and share it
class Table {
    pub static List<string> Words = Made()

    static List<string> Made() {
        print("computing")
        mut n = 0
        for i in 0..<3000000 {
            n = n + i % 2
        }

        return ["words", "of the table", "{n}"]
    }
}

actor Reader {
    mut List<string> seen = []

    pub void Read() {
        seen = Table.Words
    }

    pub string Last() => seen[2]
}

mut readers = List<Reader>()
for i in 0..<8 {
    readers.Add(spawn Reader())
}

for r in readers {
    send r.Read()
}

mut last = List<string>()
for r in readers {
    last.Add(r.Last())
}

print(last)
mut words = Table.Words
words.RemoveAt(2)
print(words)
```

### K19 (decided, §4) A member on the other side of `static`

A member of an instance named where there is no instance, and a `static` member named through an instance, are the compile error
`static-mismatch`, its message saying on which side the member is: a field or a method of the instance, or `this`, in a `static`
method, in the initial value of a `static` field or in the arguments of a constructor's `: this(...)` or `: base(...)` (K14;
§4), and one named through its class, `Counter.Next()`, a method so named with its call or without it, `f = Counter.Next` and `f
= Next` in a `static` method; a `static` field or method named through an instance, `c.Of(3)`. C# refuses the same with CS0120,
CS0026 and CS0176; one id stands for all three, its text naming the side, against reusing `unknown-name` and against an
id for each of C#'s three.

Case: [classes/static-mismatch.kz](../corpus/classes/static-mismatch.kz)
```kurz
class Counter(int Count) {
    pub int Next() => Count + 1
}

print(Counter.Next())
```

### K20 (decided, §4) What the initial value of a `static` field reads

The initial value of a `static` field reads constants and the `static` field of any class, its own or another, in any order, by their names inside
the class or as `Units.Count`, as a `static` of Rust reads another, and the compiler computes the initial values that are constants; a member of
an instance is K19's. Initial values that read each other in a cycle, a field that reads itself among them (`Start = Start + 1`), are the compile
error `static-cycle`, at the field of the cycle that comes first in the file, with a message that names the fields of the cycle in order, as
Rust's E0391 names a cycle of statics. Any order is allowed, against a class declared above, against the class's own fields
alone and against a cycle decided at run time, as C#'s type initializers, which give default values in a cycle without
a word. *(assumed: the id, the message and the place, which the build
named; the message's list starting at the field the error stands at; in a cycle across the files of a program, the place at the field that comes
first where the files are read in the order of their paths, as for `base-cycle` (D6); every field of the cycle refused, so that a cycle through a
field one reported refused, and a field that reads one, add no error (E1))* Inside an initial value, a read of a `static` field
whose initial value is a constant is the constant the field holds, of the field's type, so a constant built from such reads is checked as any
constant: `1 / Zero` is `constant-divide-by-zero` (T25), a product past the field's type `constant-overflow` (T6), and an `int` field read into a
`byte` field `narrowing-conversion` (T7), as a typed `int` is *(assumed: as §4 marks it)*. An initial value that reads a field computed at its
first read (§4) is no constant either, and its own field is computed at its own first read, which computes the field it reads first where that one
is not computed yet: each field alone, and no initializer runs for the whole class, as one `LazyLock` of Rust reads another (§4, against the whole
class at its first touch, as C#'s type initializer, and against constants only, with such a read an error of its own id). Such a field meets an
exception in its initial value as one a function computes does (§4): the read raises it, and every read after it the same exception *(assumed: as
§4 marks it)*. Outside an initial value, a read of a `static` field is a value of its type and no constant, as C# reads a `static readonly` field:
an `int` field does not go into a `byte` as an integer literal would (T7) *(assumed: as §4 marks it)*. A cycle that runs through functions is one
too: where the calls the program writes lead from an initial value back to its own field, that is `static-cycle`, at the field of the cycle that
comes first in the file, with a message that names each call and each read of the way: `Bounds.Low` calls `Bounds.Under`, which reads
`Bounds.High`, which calls `Bounds.Over`, which reads `Bounds.Low` (§4). Every call the compiler can name counts, those the language makes without
a call written there among them: a constructor, a property, the `Text()` of a value in a hole (A5), a `requires` and an `ensures` *(assumed: as §4
marks it)*. Where the way goes through a function value or an interface, or through a `virtual` method *(assumed: the method)*,
the program meets the cycle as it runs: a read that enters an initial value still being computed is the run-time error `static-reentry` at that
read, and the line under its error line names the fields from there in the order they were read, `Bounds.Low` is read while its initial value is
computed: Bounds.Low, Bounds.High, Bounds.Low (§4). Two threads that each read the field the other computes are such a cycle, and
the read that comes last raises the error, as the wait that closes a loop of waits does (U60) *(assumed: as §4 marks it)*.

The code of an initial value only computes (§4). A wait in it is an error: for a time, a file or a directory, a socket, an end of input, another process or
another actor, for a key and for a signal *(assumed: these two, which came with S37 and S41)*, and a use of `attempt`, `parallel` or `cached` *(assumed: the
three uses)*. Where the calls the program writes lead to the wait, that is the compile error `static-wait` at the field, whose message names
the way and the line of the wait; where the way goes through a function value or an interface, or through a `virtual` method *(assumed: the method)*,
it is the run-time error `static-wait-at-run-time` where the wait would start. `print` is allowed (§4), and so are `send` and
`spawn`, which wait for nothing *(assumed: as §4 marks it)*; the construction of an actor, which a `spawn` starts, or the first message to a `per node` actor,
runs as the initial value's own code before the `spawn` or the `send` comes back, and the message's own method does not, so that a wait or a read in the
construction counts *(assumed: as §4 marks it)*. So the code goes on without a stop, and another thread that reads the field sleeps until its value stands, as
a thread sleeps on Rust's `LazyLock`; no `within` of a reader ends the code or that sleep *(assumed: as §4 marks it)*. In the child of a `fork` (R16) a field
that another thread was computing is computed anew at the child's first read, since that thread is not there *(assumed: as §4 marks it)*.

The exception of an initial value that failed is kept beside where its value would stand, in the
runtime's own memory, for the rest of the process, with a copy of the value a `throw` gave
*(assumed: as §4 marks it)*. Each read after it raises it with the read's own line, and a line under
its text names the field and the place where its initial value failed.

In a generic class, which has a field for each type argument (K18), a constant alone fills a
`static` field, and any other initial value is `not supported` *(assumed: as §4 marks it)*.

Case: [classes/static-initializer.kz](../corpus/classes/static-initializer.kz)
```kurz
class Money(int Cents) {
    pub static int Max = CentsPerUnit * Units.Count
    pub static int CentsPerUnit = 100
}

class Units {
    pub static int Count = 1000
}

print(Money.Max)
```

Case: [classes/static-cycle.kz](../corpus/classes/static-cycle.kz)
```kurz
class Low {
    pub static int Min = High.Max / 2
}

class High {
    pub static int Max = Low.Min * 2
}

print(Low.Min)
```

Case: [classes/static-reads-itself.kz](../corpus/classes/static-reads-itself.kz)
```kurz
class Counter {
    pub static int Start = Start + 1
}

print(Counter.Start)
```

Case: [classes/static-constant-limits.kz](../corpus/classes/static-constant-limits.kz)
```kurz
class Limits {
    pub static int Q = 10 / Two
    pub static int Two = 2
    pub static int Big = Half * 4
    pub static int Half = 536870911
    pub static long Wide = Small
    pub static int Small = 7
}

print(Limits.Q)
print(Limits.Big)
print(Limits.Wide)
```

Case: [classes/static-divide-by-zero.kz](../corpus/classes/static-divide-by-zero.kz)
```kurz
class Ratio {
    pub static int Q = 1 / Zero
    pub static int Zero = 0
}

print(Ratio.Q)
```

Case: [classes/static-overflow.kz](../corpus/classes/static-overflow.kz)
```kurz
class Size {
    pub static int Big = Half * 4
    pub static int Half = 1073741824
}

print(Size.Big)
```

Case: [classes/static-narrowing.kz](../corpus/classes/static-narrowing.kz)
```kurz
class Level {
    pub static byte Small = Wide
    pub static int Wide = 7
}

print(Level.Small)
```

Case: [classes/static-reads-first-read.kz](../corpus/classes/static-reads-first-read.kz)
```kurz
int Compute() {
    print("computing A")
    return 3
}

int Never() {
    print("computing C")
    return 0
}

class Table {
    pub static int A = Compute()
    pub static int B = A + 1
    pub static int C = Never()
}

print(Table.B)
print(Table.A)
```

Case: [classes/static-first-read-values.kz](../corpus/classes/static-first-read-values.kz)

Case: [classes/static-first-read-fails.kz](../corpus/classes/static-first-read-fails.kz)
```kurz
// a field's initial value that fails ends the program at the line that failed, as any other code does; a further read would name the field
class Rate {
    pub static int PerDay = Of(0)

    static int Of(int days) {
        print("computing")
        return Share(90, days)
    }

    static int Share(int all, int days) =>
        // the line of the division
        all / days
}

print("before")
print(Rate.PerDay)
```

Case: [classes/static-first-read-failure-kept.kz](../corpus/classes/static-first-read-failure-kept.kz)
```kurz
// the code of a field's initial value fails once: the failure is kept, and each read of the field raises it again at its own line, with
// the value that was thrown, so that the supervisor's block reads the same reason each time
data Lost(string Order, List<int> Parts)

class Store {
    pub static List<int> Items = Load(3)

    static List<int> Load(int n) {
        print("loading")
        if n > 2 {
            throw Lost("order {n}", [n, n + 1])
        }

        return [n]
    }
}

actor Reader on crash (c) {
    match c.Reason {
        Lost l => print("lost {l.Order} {l.Parts} at {c.Place.Line}")
        RuntimeError e => print("{e.Kind}")
    }
    restart
} {
    pub void Show(int i) => print(Store.Items[i])
    pub int Half(int n) => n / 2
}

r = spawn Reader()
send r.Show(0)
send r.Show(0)
send r.Show(0)
print(r.Half(4))
```

Case: [classes/static-cycle-through-calls.kz](../corpus/classes/static-cycle-through-calls.kz)
```kurz
// a cycle that runs through functions is a cycle all the same: `Low` calls `Under`, which reads `High`, which calls `Over`
class Bounds {
    pub static int Low = Under(2)
    pub static int High = Over(3)

    static int Under(int n) => High / n
    static int Over(int n) => Low * n
}

print(Bounds.Low)
```

Case: [classes/static-first-read-reentry.kz](../corpus/classes/static-first-read-reentry.kz)
```kurz
// the compiler does not see which class stands behind an interface, so this loop, `Low` by way of `High` back to `Low`, is met as the
// program runs: the read that closes it raises `static-reentry`, where it would wait for itself
interface Limit {
    int Value()
}

class FromLow : Limit {
    pub int Value() =>
        Bounds.Low + 1
}

int Of(Limit limit) => limit.Value()

class Bounds {
    pub static int Low = High / 2
    pub static int High = Of(FromLow())
}

print(Bounds.Low)
```

Case: [actors/static-first-read-after-a-wait.kz](../corpus/actors/static-first-read-after-a-wait.kz)
```kurz
// one actor computes `Pair.Outer`, whose value waits for `Pair.Inner`; the other computes `Pair.Inner` and reads `Pair.Outer` right after
// it, while the first one is still to wake: that is no loop, and the second one waits
class Pair {
    pub static int Inner = Halves(20000000)
    pub static int Outer = Pair.Inner + Halves(20000000)

    pub static int Halves(int rounds) {
        mut n = 0
        for i in 0..<rounds {
            n = n + i % 2
        }

        return n
    }
}

actor Reader {
    mut int last = 0

    pub void ReadInnerFirst() {
        inner = Pair.Inner
        last = Pair.Outer + inner - inner
    }

    pub void ReadOuter() {
        // the other actor has begun `Pair.Inner` by then
        n = Pair.Halves(2000000)
        last = Pair.Outer + n - n
    }

    pub int Last() => last
}

a = spawn Reader()
b = spawn Reader()
send a.ReadInnerFirst()
send b.ReadOuter()
print(a.Last())
print(b.Last())
```

Case: [actors/static-first-read-two-threads.kz](../corpus/actors/static-first-read-two-threads.kz)
```kurz
// two actors each read one of two fields whose values read each other behind an interface: where they run on two threads, each would wait
// for the other for ever, so the read that closes the loop raises `static-reentry`, and the other field fails with it
interface Side {
    int Value()
}

class OfLeft : Side {
    pub int Value() => Pair.Left
}

class OfRight : Side {
    pub int Value() => Pair.Right
}

int Through(Side side) {
    mut n = 0
    for i in 0..<2000000 {
        n = n + i % 2
    }

    return n + side.Value()
}

class Pair {
    pub static int Left = Through(OfRight())
    pub static int Right = Through(OfLeft())
}

actor Reader on crash (c) {
    match c.Reason {
        RuntimeError e => print(e.Kind)
    }
    restart
} {
    pub void ReadLeft() => print(Pair.Left)
    pub void ReadRight() => print(Pair.Right)
    pub int Half(int n) => n / 2
}

a = spawn Reader()
b = spawn Reader()
send a.ReadLeft()
send b.ReadRight()
print(a.Half(4) + b.Half(2))
```

Case: [actors/static-first-read-once.kz](../corpus/actors/static-first-read-once.kz)

Case: [actors/static-first-read-waits-in-a-construction.kz](../corpus/actors/static-first-read-waits-in-a-construction.kz)
```kurz
// a `spawn` waits for nothing, but the actor's construction runs before it comes back: a wait in there is one of the initial value
int Length(string path) {
    bytes = File.ReadAll(path) else {
        IoError => return 0
    }

    return bytes.Count
}

actor Notes {
    int size = Length("notes.txt")

    pub void Show() => print(size)
}

int Start() {
    notes = spawn Notes()
    send notes.Show()
    return 1
}

class Desk {
    pub static int Few = 3
    // its way leads through `Start` to the construction of `Notes`
    pub static int Begun = Start()
}

print(Desk.Begun)
```

Case: [classes/static-text-reads-unassigned.kz](../corpus/classes/static-text-reads-unassigned.kz)

Case: [classes/static-cycles-share-a-field.kz](../corpus/classes/static-cycles-share-a-field.kz)
```kurz
// two cycles that share a field are one error, at the field that comes first: `Left` and `Right` are read by `Width`, which both read
class Frame {
    pub static int Width = Both()
    pub static int Left = Side()
    pub static int Right = Side()

    static int Both() => Left + Right
    static int Side() => Width / 2
}

print(Frame.Width)
```

Case: [classes/static-first-read-waits.kz](../corpus/classes/static-first-read-waits.kz)
```kurz
// a wait that the calls of a field's initial value lead to is an error of the program
class Settings {
    pub static int Size = Length("settings.txt")

    static int Length(string path) {
        bytes = File.ReadAll(path) else {
            IoError => return 0
        }

        return bytes.Count
    }
}

print(Settings.Size)
```

Case: [classes/static-first-read-waits-at-run-time.kz](../corpus/classes/static-first-read-waits-at-run-time.kz)
```kurz
// the code of a field's initial value only computes: a wait that the compiler cannot see, behind an interface, is
// `static-wait-at-run-time` where it would start, since every other thread that reads the field sleeps until its value stands
interface Source {
    int Next()
}

class Slow : Source {
    pub int Next() {
        Environment.Sleep(1ms)
        return 1
    }
}

int Of(Source source) => source.Next()

class Start {
    pub static int At = Of(Slow())
}

print(Start.At)
```

Case: [classes/static-first-read-hidden-ways.kz](../corpus/classes/static-first-read-hidden-ways.kz)
```kurz
// a cycle and a wait behind a function value or a `virtual` method are no errors of the program's text: each is met as the program runs,
// where the read closes the cycle and where the wait would start
int Slow() {
    // the wait of both ways
    Environment.Sleep(1ms)
    return 1
}

class Way {
    pub virtual int Give() => Slow()
}
class Again : Way { pub override int Give() => Ways.CycleByMethod + 1 }

int Run(() => int way) => way()
int Of(Way way) => way.Give()

class Ways {
    pub static int CycleByMethod = Of(Again())
    pub static int WaitByMethod = Of(Way())
    pub static int WaitByValue = Run(() => Slow())
    pub static int CycleByValue = Run(() => CycleByValue + 1)

    pub static int Named(string name) => match name {
        "cycle by a value" => CycleByValue
        "cycle by a method" => CycleByMethod
        "wait by a value" => WaitByValue
        else => WaitByMethod
    }
}

for name in ["cycle by a value", "cycle by a method", "wait by a value", "wait by a method"] {
    attempt {
        print(Ways.Named(name))
    } else {
        Crashed c => match c.Reason {
            RuntimeError e => print("{name}: {e.Kind} at {c.Place.Line}")
        }
    }
}
```

Case: [actors/static-first-read-waits-behind-interface.kz](../corpus/actors/static-first-read-waits-behind-interface.kz)
```kurz
// an actor behind an interface answers by a message, for which the caller waits: where the code of a field's initial value makes the call,
// it is `static-wait-at-run-time`, where one that the compiler sees is `static-wait`
interface Source {
    int Next()
}

actor Counter : Source {
    pub int Next() => 7
}
int Of(Source source) => source.Next()

class Start {
    pub static int At = Of(spawn Counter())
}

print(Start.At)
```

Case: [tests/static-first-read-in-each-test.kz](../corpus/tests/static-first-read-in-each-test.kz)
```kurz
// each test runs in a process of its own, so that a field is computed anew in each test that reads it, and never in one that does not
int Announced(int n) {
    print("computing {n}")
    return n
}

class T {
    pub static int A = Announced(1)
    pub static List<int> B = [A, A + 1]
    pub static int Never = Announced(9)
}

actor Reader {
    mut int seen = 0

    pub void Take() {
        seen = seen + T.B.Count + T.A
    }

    pub int Seen() => seen
}

test "the first test computes the field" {
    check T.A == 1
    check T.B == [1, 2]
}

test "the next test computes it anew" {
    check T.B[1] == 2
}

test "two actors read it in every order" {
    a = spawn Reader()
    b = spawn Reader()
    send a.Take()
    send b.Take()
    check a.Seen() == 3
    check b.Seen() == 3
}
```

No case: the place of a cycle across the files of a program, since a case is one file; a field that
a `fork` left half computed, since its case would hang on when each of two threads runs.

Case: [classes/static-first-read-waits-for-a-key.kz](../corpus/classes/static-first-read-waits-for-a-key.kz)
```kurz
// a key that is typed is a wait, as the read of a file is
class Start {
    pub static string First = Typed()

    static string Typed() => match Stdin.ReadKey() {
        KeyPress key => "{key.Kind}"
        IoError e => "{e}"
    }
}

print(Start.First)
```

### K14 (decided, §4) Further constructors and fields without `mut`

A constructor, and only a constructor, may assign each field without `mut` once, before its body ends, as C# lets a constructor
set a `readonly` field; a second assignment there is `assign-immutable` like one anywhere else. A further constructor of a class
with a primary constructor calls the primary one first, with `: this(...)` as C# 12 requires, and a class without a primary
constructor has C#'s constructors. It was chosen against a class with a primary constructor having no further constructor, which
would have made a second way to build an instance a static method or a second class; the cost is the flow analysis that proves
"once, before the end". The rest stands against C#'s rules, under which a constructor assigns any
number of times and an unassigned field gets the type's zero value, `default(T)`, which Kurz has nowhere else: the once is per
instance. A field that the primary constructor or an `=` in the body (K7) sets is assigned by no constructor; a field without
`mut` and without `=` is assigned exactly once on every path of every constructor that does not chain, and a constructor that
leaves it unassigned on a path, or reads it first, is the compile error `field-unassigned`, as is such a field in a class with a
primary constructor, which a call of that constructor would leave unset. A `mut` field without `=` is assigned on every path of
such a constructor as well, any number of times, and left unassigned on a path it is `field-unassigned` too, because Kurz has no
zero value it could hold (what it rules out is a `mut` field that starts at a zero value as a
C# field does, which Kurz has not). In a class with a primary constructor, which assigns no such field, a `mut` field written
between the braces without `=` is `field-unassigned` as a field without `mut` is.
Reading such a field before its first assignment is that error too, as the read of a field without `mut` is.
In a class with no constructor at all, a field of the body without `=`, `mut` or not, is `field-unassigned` too, at the field's
line: the empty constructor of such a class assigns it no more than a primary constructor does (against `not supported`, and the
field's line against the class's). The call of the primary one is direct; a further constructor without it is
`constructor-must-chain`. A constructor written in the body is private without `pub`, as every member is (F9); the primary
constructor, and the empty constructor of a class without one, are visible wherever the class is.

A constructor of a class without a primary constructor passes the arguments of its base with `: base(...)`, as C# writes them:
`Dog(int legs) : base(legs)`. `base` is a word right after a constructor's `:` and a name everywhere else (L18), as `as` is a
word of a `use` line alone (F10) (against no `base`, under which a base whose constructor takes arguments needs a primary
constructor in each class derived from it, and against a core word, which no program could use as a name). `: base(...)` picks
among the constructors of the base as a construction does, and its arguments read the parameters and no instance, as those of
`: this(...)` do, since none exists yet, so that a member of the instance named there, a field, a method or `this`, is
`static-mismatch` (K19), with a text that says so, as C# names the member in CS0120 (§4); a `static` member of the class is
read in the arguments of `: this(...)` as a `static` method reads it *(assumed, §4: the reading of the places of
`static-mismatch`)*, and a `static` field of another class is read in either through its class's name *(assumed, §4: the
build's reading)*; a class with a base and its base take no `static` member yet (`not supported` at the member, K6, K7, K18),
so that the name of a `static` member of the base in `: base(...)`, `: base(Four)`, is then `unknown-name` (V10), the refused
member declaring no name. The base's constructor runs before the body, as C#'s does. A constructor that writes neither `:
this(...)` nor `: base(...)` runs the constructor of the base that a call with no arguments reaches, the defaults of its
parameters given, picked as `: base()` would pick it (F13), two that such a call reaches alike being `ambiguous-call`
*(assumed, §4: the build's reading)*, as C#'s implied `base()` does, and so does the
empty constructor of a class without one; where the base has no such constructor, that constructor is `argument-mismatch`, at
its line or at the class's, as C# reports CS7036 there (§4). In a class without a primary constructor and without a base
class, `: base(...)` is `syntax` (§4). In a further constructor of a class with a primary constructor and no base class it is
`constructor-must-chain`, since that constructor calls the primary one first (§4), and in one of a class with a primary
constructor and a base class too (§4). Such a constructor reports `constructor-must-chain` alone: the arguments of its `:
base(...)` are not read *(assumed, §4: the build's reading, which #441's walk names)*.

Case: [classes/base-arguments.kz](../corpus/classes/base-arguments.kz)
```kurz
class Animal(string Name) {
    pub Animal(int legs) : this("legs {legs}") {
        print("Animal {legs}")
    }
}

class Dog : Animal {
    pub Dog(int legs) : base(legs) {
        print("Dog {Name}")
    }

    pub Dog(string name) : base(name) { }
}

class Pet(string Name = "pet")

class Cat : Pet

base = Dog(4) // a name here: `base` is a word right after a constructor's `:` alone (L18)
print(base.Name)
print(Dog("rex").Name)
print(Cat().Name)
```

Case: [classes/base-constructor-takes-arguments.kz](../corpus/classes/base-constructor-takes-arguments.kz)
```kurz
class Animal(string Name)

class Dog : Animal {
    pub Dog(string name) : base(name) { }
    pub Dog() { }
}

print(Dog("rex").Name)
```

Case: [classes/base-without-base-class.kz](../corpus/classes/base-without-base-class.kz)
```kurz
class Animal {
    pub Animal() : base() { }
}

print(Animal() == Animal())
```

Case: [classes/base-arguments-field.kz](../corpus/classes/base-arguments-field.kz)
```kurz
class Animal(int Legs)

class Dog : Animal {
    pub Dog() : base(Legs) { }
}

print(Dog().Legs)
```

Case: [classes/base-in-further-constructor.kz](../corpus/classes/base-in-further-constructor.kz)
```kurz
class Animal(string Name) {
    pub Animal(int legs) : base(legs) {
        print(legs)
    }
}

print(Animal("rex").Name)
```

Case: [classes/constructor-arguments-static.kz](../corpus/classes/constructor-arguments-static.kz)
```kurz
class Box(int Size) {
    pub static int Four = 4

    pub static int Twice(int n) => n * 2

    pub Box() : this(Four) { }

    pub Box(string s) : this(Twice(3)) { }
}

print(Box().Size)
print(Box("six").Size)
```

Case: [classes/base-constructor-ambiguous.kz](../corpus/classes/base-constructor-ambiguous.kz)
```kurz
class P {
    pub P(int x = 1) { }
    pub P(string s = "") { }
}

class Q : P {
    pub Q() { }
}

print(Q() == Q())
```

Case: [classes/field-unassigned-none.kz](../corpus/classes/field-unassigned-none.kz)
```kurz
class Tally {
    mut int count

    pub int Count() => count
}

print(Tally().Count())
```

Case: [classes/field-read-before-assignment.kz](../corpus/classes/field-read-before-assignment.kz)
```kurz
class Counter {
    mut int hits

    pub Counter() {
        print(hits)
        hits = 0
    }

    pub int Hits() => hits
}

print(Counter().Hits())
```

Case: [classes/empty-parentheses-chained.kz](../corpus/classes/empty-parentheses-chained.kz)
```kurz
// empty parentheses are a primary constructor, so that a further one calls it first
class Tally() {
    pub mut int Count = 1

    pub Tally(int count) : this() {
        Count = count
    }
}

print("{Tally().Count} {Tally(5).Count}")
```

Case: [classes/further-constructor.kz](../corpus/classes/further-constructor.kz)
```kurz
class Counter(int Start) {
    pub Counter() : this(0) { }

    pub int Value() => Start
}

print(Counter().Value())
print(Counter(5).Value())
```

Case: [classes/constructor-assigns-twice.kz](../corpus/classes/constructor-assigns-twice.kz)
```kurz
class Point {
    int x

    pub Point(int value) {
        x = value
        x = value + 1
    }

    pub int X() => x
}

print(Point(1).X())
```

Case: [classes/constructor-must-chain.kz](../corpus/classes/constructor-must-chain.kz)
```kurz
class Counter(int Start) {
    pub Counter() { }

    pub int Value() => Start
}

print(Counter().Value())
```

Case: [classes/field-unassigned.kz](../corpus/classes/field-unassigned.kz)
```kurz
class Point {
    int x

    pub Point(bool set) {
        if set {
            x = 1
        }
    }

    pub int X() => x
}

print(Point(true).X())
```

Case: [classes/field-unassigned-primary.kz](../corpus/classes/field-unassigned-primary.kz)
```kurz
class Point(int X) {
    int y

    pub int Y() => y
}

print(Point(1).Y())
```

Case: [classes/constructor-lambda.kz](../corpus/classes/constructor-lambda.kz)
```kurz
int Passing(List<int> xs, (int) => bool test) => from x in xs where test(x) count

// a lambda in a constructor takes the value of a field without `mut` that every path to it assigned, and not the instance; one made
// after every field has its value takes the instance for a `mut` field, as in a method (issue K1085)
class Steps {
    pub int Start
    pub List<(int) => int> All
    pub mut int Seen

    pub Steps(int start) {
        Start = start
        All = [n => n + Start, n => n * Start]
        Seen = Passing([1, 20, 30], n => n > Start)
        up = () => {
            Seen = Seen + 5
        }
        print(All[0](1))
        print(All[1](3))
        print(Seen)
        up()
    }
}

print(Steps(10).Seen)
```

Case: [outcomes/attempt-in-a-field.kz](../corpus/outcomes/attempt-in-a-field.kz)
```kurz
// an `attempt` is the value of a field of a class and of an actor's state, and stands in a constructor's block, as in any other code
int Third(int n) => 3 / n

class Kept(int N) {
    pub int A = attempt { Third(1) } else { Crashed => 4 }
    pub int B = attempt { Third(0) } else { Crashed => 4 }
}

class Made {
    pub int A

    pub Made(int n) {
        x = attempt { Third(n) } else { Crashed => 4 }
        A = x
    }
}

actor Shop(int n) {
    mut int left = attempt { Third(n) } else { Crashed => 5 }

    pub int Take() {
        left = left + 1
        return left
    }
}

k = Kept(1)
print("{k.A} {k.B}")
print(Made(0).A)
print(spawn Shop(0).Take())
```

Case: [parallel/in-raw-and-in-a-constructor.kz](../corpus/parallel/in-raw-and-in-a-constructor.kz)
```kurz
// a `parallel` block stands in a `raw` block and in the block of a constructor as in any other code
int Plus(int n) => n + 1

class Both {
    pub int Sum

    pub Both(int n) {
        parallel {
            a = Plus(n)
            b = Plus(n + 1)
        }
        Sum = a + b
    }
}

raw {
    parallel {
        x = Plus(0)
        y = Plus(1)
    }
    print(x + y)
}
print(Both(1).Sum)
```

Case: [classes/base-arguments-by-name.kz](../corpus/classes/base-arguments-by-name.kz)
```kurz
// the arguments of a base class stand by name too, in any order, and a default fills what is left out
class Pair(int N, int K = 7)

class Turned(int M) : Pair(K: M, N: 1)

class Filled(int M) : Pair(N: M)

turned = Turned(5)
print("{turned.N} {turned.K}")
filled = Filled(5)
print("{filled.N} {filled.K}")
```

### K8 (decided, §4) How a class names the fields that count

The fields that count (K5) are named in a clause after the head of the class: `class User(int Id,
mut string Name) equal by Id`. `equal` and `by` are core words (L12). A class without the clause
compares as K4 says. Whether a `mut` field can be named is K12; the form of the clause with
several fields, and its errors, is K15. A clause that names a `weak` field is the compile error
`equal-by-weak`, at the clause, naming the field, since a freed target would change `==` (§4); a
field whose type reaches a `weak` reference as K4 reads it counts as one, and the id is the
record's proposal *(assumed)*.

Case: [classes/equality-named.kz](../corpus/classes/equality-named.kz)

Case: [classes/equal-by-weak.kz](../corpus/classes/equal-by-weak.kz)
```kurz
class Owner(string Name)
class Pet(string Name, weak Owner? Keeper) equal by Name, Keeper

print(Pet("Rex", null) == Pet("Rex", null))
```

### K12 (decided, §4) A `mut` field in the clause

A `mut` field can be named in the clause of K8. When such a field is assigned, the hash of the
instance changes, so an instance that is a key of a map at that moment would no longer be found
under it; such a class as the key type of a `Map` is the compile error `mutable-key`, and a program
keys such a map by a copy of the field (§4, against no `mut` field in the clause, against a check of
each key's hash in test builds, and against the clause as it stood, under which the entry is lost
with no report). The id and its line, the
one that writes the key type,
are decided too (§4). Where a
type parameter stands for the key type, such a class does not meet its limit `Key` (T19; §4),
`type-mismatch` at the use *(assumed, §4: the id and its place)*.
Whether the error reaches a key type that holds such a class stands open (§14).

Case: [classes/equality-named-mut.kz](../corpus/classes/equality-named-mut.kz)
```kurz
class Tag(mut string Name) equal by Name

x = Tag("a")
y = Tag("a")
print(x == y)
y.Name = "b"
print(x == y)
```

Case: [classes/mutable-key.kz](../corpus/classes/mutable-key.kz)
```kurz
class Tag(mut string Name) equal by Name

mut counts = Map<Tag, int>()
counts[Tag("a")] = 1
print(counts[Tag("a")] ?? 0)
```

### K15 (assumed, §4) The form of the `equal by` clause

The clause names one or more fields of the class, with `, ` between them: `equal by Id, Kind`. It
stands after the primary constructor and after the `: Base` part (K6, K10), before a body in braces.
It can name a field of the primary constructor, a field declared in the body and a field of the base
(K13 says what the base contributes). A name that is not a field of the class is the compile error
`equal-by-unknown`. This is a reading, assumed
and not decided.

Case: [classes/equality-two-fields.kz](../corpus/classes/equality-two-fields.kz)
```kurz
class Key(int Id, string Kind, mut int Hits) equal by Id, Kind

print(Key(1, "a", 0) == Key(1, "a", 5))
print(Key(1, "a", 0) == Key(1, "b", 0))
```

Case: [classes/equality-unknown-field.kz](../corpus/classes/equality-unknown-field.kz)
```kurz
class Key(int Id) equal by Code

print(Key(1) == Key(1))
```

### K9 (decided, §4) A method of a class needs no `mut` marker

A method of a class can assign the `mut` fields of its instance without a marker of its own, and
can be called through every reference (K2). The marker of M5 is for values, where a change has to
reach the variable that holds the value.

Case: [classes/body.kz](../corpus/classes/body.kz)

### K10 (decided, §4) A class with a primary constructor that inherits

There are two forms. The short one is the form of a `data` type (D7): `class Admin(int Level) : User`, whose
constructor takes what the constructor of the base takes, in the same order, and then the parameters the class lists.
The explicit one writes the arguments of the base after its name, so that they can be computed: `class Guest(int
Number) : User("guest {Number}")`. Its constructor takes only the parameters the class lists, and the arguments of the
base are expressions over them. An instance of the class is built in C#'s order: the fields of the parameters it lists,
then the defaults of its fields of the body, then the arguments of the base, then the base's part in the same order,
the fields of the parameters the base lists, the defaults of the base's fields of the body and the base's constructor,
then its own constructor (§4); the build says `not supported` to a field in the body of a class with a base or with
classes derived from it (K7). Whether a parameter can be passed on without becoming a field of the class is K11; the
case computes the argument from a field. What the short form follows when the base has further constructors or none,
and what a listed parameter with a base field's name is in that form, K16 says. Arguments after an interface in the `:`
list, `class B : Store(1)`, are `syntax`, since an interface has no constructor to take them, as in an actor's `:`
list, `actor A : Store(1)` (U1) (§4).

Case: [classes/inherit-constructor.kz](../corpus/classes/inherit-constructor.kz)
```kurz
class User(string Name)

class Admin(int Level) : User

class Guest(int Number) : User("guest {Number}")

a = Admin("Ann", 3)
print(a.Name)
print(a.Level)
g = Guest(7)
print(g.Name)
print(g.Number)
```

Case: [classes/interface-arguments.kz](../corpus/classes/interface-arguments.kz)
```kurz
interface Store {
    int Get()
}

// an interface has no constructor to take arguments, so arguments after it in the `:` list are `syntax` (K10)
class Box : Store(1) {
    pub int Get() => 1
}
```

### K16 (decided, §4) The short form against a base with other constructors

The short form of K10 follows the primary constructor of the base, and is the compile error `no-primary-constructor` when the base has none (K6's `Animal`), whatever further
constructors it has. A listed parameter with a base field's name and type is that field, as K11 says for the explicit form, and with another type it is K17's error.
Such a parameter stands where the base's constructor has it, among the base's fields in their order and before the class's
own parameters; one listed out of that order is `base-field-clash` (K17) too. The defaults of the base keep their
place, so the class's own parameters come after them, and a call that leaves one out names the rest (D11). It was chosen against taking the empty constructor when the base has no
primary one, which would have given one form two readings; the cost is that such a base forces the explicit form.

Case: [classes/inherit-short-field-clash.kz](../corpus/classes/inherit-short-field-clash.kz)
```kurz
class User(string Name)

class Admin(int Name) : User

print(Admin("Ann", 1).Name)
```
Case: [classes/inherit-no-primary-constructor.kz](../corpus/classes/inherit-no-primary-constructor.kz)
```kurz
class Animal {
    pub string Sound() => "quiet"
}

class Dog(string Name) : Animal

d = Dog("Rex")
print(d.Sound())
```

Case: [classes/inherit-default-keeps-place.kz](../corpus/classes/inherit-default-keeps-place.kz)
```kurz
class User(string Name = "guest")

class Admin(int Level) : User

a = Admin(Level: 3)
print(a.Name)
print(a.Level)
b = Admin("Bea", 2)
print(b.Name)
print(b.Level)
```

### K11 (decided, §4) A parameter that is passed on to the base

In the explicit form of K10, a parameter that has the name and the type of a field of the base
is that field and no new one, as in a C# record:
`class Admin(string Name, int Level) : User(Name)` holds `Name` once. Every other parameter is a
field of the class (K1). The cost: a name decides whether a parameter is a field. A parameter
with a base field's name and another type, and one with its name and type that the base does not
receive, are K17.

Case: [classes/inherit-pass-on.kz](../corpus/classes/inherit-pass-on.kz)
```kurz
class User(string Name)

class Admin(string Name, int Level) : User(Name)

a = Admin("Ann", 3)
print(a.Name)
print(a.Level)
```

### K17 (assumed, §4) A parameter that clashes with a field of the base

A parameter that has the name of a field of the base and another type (`class Admin(int Name) :
User("x")`) would give the class two fields of one name; a parameter that has the name and the type
of a base field but is not what the base receives (`class Admin(string Name, int Level) :
User("guest")`) would be a field the base sets to something else. Both are the compile error
`base-field-clash`; C# rejects the first, a positional parameter whose type differs from the inherited
member it names, and only warns about the second, so Kurz is stricter there. This is
a reading, assumed and not decided.
The second clash exists in the explicit form alone, where the base receives what the class passes; in
the short form (K16) a parameter with a base field's name and another type is the same error, for the
same two fields of one name.

Case: [classes/inherit-field-clash.kz](../corpus/classes/inherit-field-clash.kz)
```kurz
class User(string Name)

class Admin(int Name) : User("x")

print(Admin(1).Name)
```
