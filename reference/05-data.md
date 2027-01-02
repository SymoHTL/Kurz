# 5. Data and unions

### D1 (decided, §4, §8) `data`

`data Name(Type Field, ...)` declares a record that is a value (M1): it changes only through a
`mut` variable that holds it (D4, M4). The list in brackets is its primary constructor and its
fields. A field is read with a dot.

Case: [data/declare.kz](../corpus/data/declare.kz)
```kurz
data User(int Id, string Name)

u = User(1, "Ann")
print(u.Id)
print(u.Name)
```

### D2 (assumed, §4) Making a value

A value is made by the type's name followed by the arguments, in order or by name and with
defaults (D11); a type without fields is its bare name (D8). There is no `new`; every sample in
the record is written this way.

Case: [data/declare.kz](../corpus/data/declare.kz)

### D3 (decided, §4) Equal by content

Two values of a `data` type are equal when their fields are equal. The fields compare as the fields of a C# record do: `Point(nan, 0.0) == Point(nan, 0.0)` is `true`, every
`data` value equals itself, and a key of a `Map` is found again, while `==` on a `double` field alone says `false` for NaN, as in C# (against the field's `==`, under which
such a value is unequal to itself and cannot be found in a map). Each field compares by the equality Kurz gives its type, a class field by K4 or K5, and NaN equal to NaN is
the one thing taken from C#'s `Equals`, which holds for a `double` or `float` among the named fields of K5 as well;
a class declares no method named `Equals` or `GetHashCode`, which is K5's `equals-method` (§4), and whether a `data` type may declare
a method named `Equals` or `GetHashCode` stands open (§14). A field of a union (D9) compares equal when the two values hold the same case and the two values of that case
are equal, as Rust's derived `PartialEq` compares a field of an enum (§4). The two values of that case compare as a field of the case's type does, so a `double` or `float`
case that holds NaN equals itself, as a C# record calls `Equals` on a field of type `object` (§4); there Kurz departs from Rust's `PartialEq`, which compares the two values
with their `==`, under which NaN is unequal to itself (§4). `==` takes two values of one union type outside a field as well, the same first case and the same set of the
others (D9, O1) *(assumed, §4: `!=` as the negation of `==` here, in the refusal below too)*, alone, as a list's items, in a list a field holds and as a map's keys, and
compares the case and then the value as a field of a union compares, a `double` or `float` case by IEEE's `==` where the union stands alone or in a list that stands alone,
and as C#'s `Equals` in a key, a union that is a key itself among them (M9) (§4) *(assumed, §4: a union key's case read as a key)*. Where
they stand alone *(assumed, §4: alone, and not as a list's items or a map's keys)*, `==` takes two unions of different cases too, whose first
cases are the same and one of which holds every case of the other, in either order, as the one that holds every case, as C# compares an `int` with a `long` after it widens
the `int`, and a pair whose first cases differ, `int | string` beside `string | int | bool`, is `type-mismatch` (§4) *(assumed, §4: a case that goes to the other's case by
widening into it or deriving from it, as a union goes where another is required (D9), read as that case before the first cases and the cases each holds are compared, so
that `int | string` beside `long | string` compares as `long | string`, and `int | string` beside `string | long | bool`, whose first cases differ so read, is
`type-mismatch`)*. A union with no `null` case beside a value of one of its cases takes no `==` and no `!=`, on either side: `type-mismatch`, as Rust refuses an enum beside
the payload of one of its variants, `Ok(5) == 5` on a `Result<i32, String>` (§4); a side whose type is nullable is lifted first (N10), so `(int | string)? a == 1` is
`type-mismatch`, the union the lift leaves standing beside a value of one of its cases, while `int? b == 5`, the shape of Rust's `Some(5) == 5`, which Rust refuses,
compares as C# lifts it, Kurz following C# there and not Rust. A field that is a list compares by its items (M9), and its `double` or `float` items, and the values of its
`double?` or `float?` items, at any depth, compare as C#'s `Equals` compares them, NaN equal to NaN and 0.0 equal to -0.0, `null` equal to `null`, so that such a value
equals itself, where `==` on two lists outside a `data` value compares those items by IEEE's `==` (M9) (§4). `==` on a `data` value that holds a map, a function value, a
file or a socket, in a field or at any depth below one, through a field's fields, a list's items, a union's cases and the fields of a type derived from it, is
`type-mismatch` at the `==` (§4).

Case: [classes/equal-by-nan.kz](../corpus/classes/equal-by-nan.kz)
```kurz
class Point(double X, double Y, mut int Hits) equal by X, Y

double z = 0.0
nan = z / z
print(Point(nan, 0.0, 0) == Point(nan, 0.0, 1))
```
Case: [data/equality.kz](../corpus/data/equality.kz)
```kurz
data Point(int X, int Y)

print(Point(1, 2) == Point(1, 2))
print(Point(1, 2) == Point(2, 1))
print(Point(1, 2) == Point(1, 3))
```

Case: [data/equality-nan.kz](../corpus/data/equality-nan.kz)
```kurz
data Point(double X, double Y)

double z = 0.0
nan = z / z
print(Point(nan, 0.0) == Point(nan, 0.0))
```

Case: [data/equality-union-nan.kz](../corpus/data/equality-union-nan.kz)
```kurz
data Box(double | string V)

double z = 0.0
nan = z / z
print(Box(nan) == Box(nan))
print(Box(nan) == Box("NaN"))
```

Case: [data/equality-holds-map.kz](../corpus/data/equality-holds-map.kz)
```kurz
data Box(Map<string, int> Counts)

b = Box(Map<string, int>())
print(b == b)
```

Case: [data/equality-holds-file.kz](../corpus/data/equality-holds-file.kz)
```kurz
data Journal(File Out)

void Same(Journal a, Journal b) {
    print(a == b)
}

print(1)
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

Case: [data/equality-union-field.kz](../corpus/data/equality-union-field.kz)
```kurz
data Box(int | string V)

print(Box(1) == Box(1))
print(Box(1) == Box(2))
print(Box(1) == Box("1"))
```

Case: [data/union-equality.kz](../corpus/data/union-equality.kz)
```kurz
// `==` on two values of a union compares their case, then the value of that case (D3)
int | string a = 1
int | string b = "1"
int | string c = 1
print(a == b)
print(a == c)
print(a != b)
```

Case: [data/union-nan.kz](../corpus/data/union-nan.kz)
```kurz
// a `double` case of a union that stands alone compares by IEEE's `==`, NaN unequal to itself (D3)
double z = 0.0
int | double n = z / z
print(n == n)
```

Case: [data/union-equality-case-value.kz](../corpus/data/union-equality-case-value.kz)
```kurz
// a union beside a value of one of its cases takes no `==`, as Rust refuses `Ok(5) == 5` on a
// `Result<i32, String>` (D3)
int | string a = 1
print(a == 1)
```

Case: [data/union-equality-named-beside-unnamed.kz](../corpus/data/union-equality-named-beside-unnamed.kz)
```kurz
// D3's widening of `==` takes two unions written with `|` alone: a named union beside a union that holds it is two
// types, as a value of a named union is no value of another union written with its cases (D23)
data Cat(string Name)
data Dog(int Age)
union Pet(Cat, Dog)
Pet p = Dog(3)
string | Pet q = Dog(3)
print(p == q)
```

Case: [data/union-equality-widening.kz](../corpus/data/union-equality-widening.kz)
```kurz
// `==` and `!=` take two unions whose first cases are the same and one of which holds every case of
// the other, in either order, as C# compares an `int` with a `long` after it widens the `int` (D3)
int | string a = 1
int | string | bool b = 1
int | string | bool c = "1"
print(a == b)
print(c == a)
print(a != b)
print(c != a)

// the case and then the value: the same case with another value, and the same case after the first
int | string | bool d = 2
int | string e = "x"
int | string | bool f = "x"
print(a == d)
print(e == f)
print(f != e)
```

Case: [data/union-equality-first-case-differs.kz](../corpus/data/union-equality-first-case-differs.kz)
```kurz
// two unions whose first cases differ, `int` and `string`, take no `==`, though one holds every
// case of the other (D3)
int | string a = 1
string | int | bool b = 1
print(a == b)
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

Case: [data/entry-equality.kz](../corpus/data/entry-equality.kz)
```kurz
// two entries compare by their fields, as every `data` value does (D3)
print(Entry("Ann", 32) == Entry("Ann", 32))
print(Entry("Ann", 31) == Entry("Ann", 32))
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

Case: [data/equality-nested-generic.kz](../corpus/data/equality-nested-generic.kz)
```kurz
data Wrap<T>(T Value)

a = Wrap<Wrap<Map<int, int>>>(Wrap<Map<int, int>>(Map<int, int>()))
print(a == a)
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

Case: [data/equality-recursive.kz](../corpus/data/equality-recursive.kz)
```kurz
data Tree(int Value, List<Tree> Kids)

a = Tree(1, [Tree(2, List<Tree>()), Tree(3, [Tree(4, List<Tree>())])])
b = Tree(1, [Tree(2, List<Tree>()), Tree(3, [Tree(4, List<Tree>())])])
print(a == b)
print(a == Tree(1, [Tree(2, List<Tree>())]))
print(a)
```

Case: [data/nested-twice.kz](../corpus/data/nested-twice.kz)
```kurz
// each type holds the one before it in two ways, so 65536 ways lead from `L16` to `L0`: a program of such types builds at once
data L0(int N)
data L1(List<L0> A, List<L0> B)
data L2(List<L1> A, List<L1> B)
data L3(List<L2> A, List<L2> B)
data L4(List<L3> A, List<L3> B)
data L5(List<L4> A, List<L4> B)
data L6(List<L5> A, List<L5> B)
data L7(List<L6> A, List<L6> B)
data L8(List<L7> A, List<L7> B)
data L9(List<L8> A, List<L8> B)
data L10(List<L9> A, List<L9> B)
data L11(List<L10> A, List<L10> B)
data L12(List<L11> A, List<L11> B)
data L13(List<L12> A, List<L12> B)
data L14(List<L13> A, List<L13> B)
data L15(List<L14> A, List<L14> B)
data L16(List<L15> A, List<L15> B)

L16 Made() => L16([L15([L14([], [])], [])], [])

a = Made()
print(a)
print(a == Made())
print(a == L16([], a.A))
mut seen = Map<L16, int>()
seen[a] = 7
print(seen[Made()] ?? 0)
```

A `data` value that holds values of its own type through a named union (D22) is equal to another by the content of every
value it holds, at every depth, as through a list.

Case: [data/named-union-through-field-equality.kz](../corpus/data/named-union-through-field-equality.kz)
```kurz
// two values whose fields hold a named union are equal where each field holds the same case with the same content: another value in
// a case, and another case in a field, are no match
data Leaf(int Value)
data Node(Tree Left, Tree Right)

union Tree(Leaf, Node)

t = Node(Leaf(1), Node(Leaf(2), Leaf(3)))
print(t == Node(Leaf(1), Node(Leaf(2), Leaf(3))))
print(t == Node(Leaf(1), Node(Leaf(2), Leaf(4))))
print(t == Node(Leaf(1), Leaf(5)))
```

### D4 (decided, §4) Immutable

A field of a `data` value that is held in an immutable variable cannot be assigned: the compile
error `assign-immutable`. Through a `mut` variable it can (M4). The variable decides, not the
field: the two cases make the same assignment, and only the variable differs.

Case: [values/path-past-item-not-mut.kz](../corpus/values/path-past-item-not-mut.kz)
```kurz
data Point(int X, int Y)

ps = [Point(1, 2)]
ps[0].X = 7
print(ps)
```

Case: [data/immutable.kz](../corpus/data/immutable.kz)
```kurz
data Point(int X, int Y)

p = Point(1, 2)    // the variable decides: through `mut p` the same line compiles (field-through-mut.kz)
p.X = 3
print(p.X)
```

Case: [data/field-through-mut.kz](../corpus/data/field-through-mut.kz)
```kurz
data Point(int X, int Y)

mut p = Point(1, 2)
p.X = 3
print(p.X)
```

### D5 (decided, §4, §5) `with`

`value with { Field = expression }` is a copy of the value with that field replaced. The original
is unchanged.

Case: [data/with.kz](../corpus/data/with.kz)
```kurz
data User(int Id, string Name)

a = User(1, "Ann")
b = a with { Name = "Bea" }
print(a.Name)
print(b.Name)
print(b.Id)
```

Case: [outcomes/keep-with-field.kz](../corpus/outcomes/keep-with-field.kz)
```kurz
data TooLong

data Page(int Number, string | TooLong Title)

string | TooLong Cut(string text) => text.Bytes.Count > 5 ? TooLong : text

void Show(Page page) {
    match page.Title {
        string s => print(s)
        TooLong => print("too long")
    }
}

first = Page(1, "whole")

// a field after `with` keeps the cases, as an assignment to that field does
Show(first with { Title = Cut("longer") })
Show(first with { Title = first.Number == 1 ? Cut("cut") : "none" })
Show(first with {
    Title = match first.Number {
        1 => Cut("longer")
        else => "none"
    }
})
```

Case: [data/entry-with.kz](../corpus/data/entry-with.kz)
```kurz
// `with` copies an `Entry` as it copies every `data` value, and the value it copied from keeps its fields (D5)
a = Entry("Ann", 31)
b = a with { Value = 32 }
print(b.Value)
print(a.Value)
```

Case: [data/with-twice.kz](../corpus/data/with-twice.kz)
```kurz
data P(int X)

p = P(1) with { X = 1, X = 2 }
print(p)
```

Case: [data/with-over-lines.kz](../corpus/data/with-over-lines.kz)
```kurz
data P(int X, int Y)
data Q(List<() => int> Steps)

p = P(1, 2) with {
    X = 1
        + 2,
    Y =
        5
}
print(p)
q = Q([]) with {
    Steps = [
        (() => 4),
        () => {
            a = 2
            return a + 3
        },
    ]
}
print(q.Steps[1]())
```

### D6 (decided, §4) A `data` type may inherit from another

A value of the derived type can be used wherever the base type is required. An arm of a `data` type
covers the cases of a union whose types derive from it (C4; §5), and one that no case derives from
is `type-mismatch`, as an arm of a type the value cannot have is (C4; §5).

Case: [control/match-unreachable-arm.kz](../corpus/control/match-unreachable-arm.kz)
```kurz
data User(string Name)
data Admin(int Level) : User
data NotFound

void Show(User | NotFound u) {
    match u {
        User x => print("user {x.Name}")
        Admin a => print("admin {a.Level}")
        NotFound => print("none")
    }
}

Show(Admin("Ann", 2))
```

Case: [control/match-derived-arm.kz](../corpus/control/match-derived-arm.kz)
```kurz
data User(string Name)
data Admin(int Level) : User
data NotFound

void Show(User | NotFound u) {
    match u {
        Admin a => print("admin {a.Level}")
        User x => print("user {x.Name}")
        NotFound => print("none")
    }
}

Show(Admin("Ann", 2))
Show(User("Bea"))
Show(NotFound)
```

Case: [data/inherit.kz](../corpus/data/inherit.kz)
```kurz
data User(int Id, string Name)
data Admin(int Level) : User

string NameOf(User u) => u.Name

a = Admin(1, "Ann", 3)
print(a.Id)
print(a.Name)
print(a.Level)
print(NameOf(a))
```

A `data` type that is its own base, directly or through others, is the compile error `base-cycle`,
reported at the base that closes the cycle, for the condition C# reports as CS0146, a circular base
type dependency. It was chosen against `type-mismatch` (T1); the cost is one more id. Only the
condition is C#'s: C# reports CS0146 at the name of every type on the cycle (checked 2026-10-21 with
the .NET SDK 10.0.402: two classes that name each other as their base gave two CS0146, three classes
on a cycle three, a class that names itself one, and a class that only derives from a cycle none).
To find that base the files of a program are read in the order of their paths, and the base that
closes a cycle is the base of the declaration that completes it in that reading. It was chosen
against `base-cycle` at every base on the cycle, under which no order is needed and a cycle through
three types is three errors; the cost is that renaming a file can move the error to another line.
The path of a file is the one relative to the program's root directory, with `/` as the separator,
and two paths are compared code point by code point, case kept, so that the order is the same on
every platform. It was chosen against the order in which the files are given to the compiler, as a
C# project lists them; the cost is that the order of the files is a rule of the language, and that
renaming a file can move the error, as above. Each file is read from its top; a type that names
itself as its base is a cycle of one; a cycle is one error, and a type that only derives from a
cycle gets none *(assumed: decided are the base that closes the cycle and the order of the
files, and not in which order a file is read, whether a type that names itself as its base
is a cycle of one, whether a cycle is one error, or what a type that only derives from a cycle
gets)*.

Case: [data/inherit-cycle.kz](../corpus/data/inherit-cycle.kz)
```kurz
data Node(int Value) : Node

print(1)
```

Case: [data/inherit-cycle-of-three.kz](../corpus/data/inherit-cycle-of-three.kz)
```kurz
data Admin(int Level) : User
data User(int Id) : Person
data Person(string Name) : Admin

print(1)
```

A type that only derives from a cycle, `Leaf` below, gets no error of its own, by the reading above.

Case: [data/inherit-from-a-cycle.kz](../corpus/data/inherit-from-a-cycle.kz)
```kurz
data Node(int Value) : Node
data Leaf(int Size) : Node

print(1)
```

Case: [control/match-data-arm-no-derived.kz](../corpus/control/match-data-arm-no-derived.kz)
```kurz
data Beast(string Name)
data Stray(string Name)
data Gone

string Say(Stray | Gone v) => match v {
    Beast b => b.Name
    else => "gone"
}

print(Say(Gone))
```

Case: [data/body-inherit-http-error-with.kz](../corpus/data/body-inherit-http-error-with.kz)
```kurz
data Coded(int Code) : HttpError

HttpError e = Coded(HttpKind.Status, "teapot", 418)
c = e with { Detail = "gone" }
print(c.Detail)
match c {
    Coded k => print(k.Code)
    HttpError => print("no code")
}
```

A type with type parameters derives from one without as any other does, `data Sub<U>(U X) : Plain` (T19), and each list
of type arguments gives a derived type of its own. An arm `Sub<int> s` takes a `Sub<int>` alone, a `Sub<int>` never equals
a `Sub<string>` (D15), and a `match` over a `closed` base (K21) with such a derived type needs `else` (`match-not-exhaustive`), since no arms name
every instance. What a value of the base needs of its derived types, it needs of each instance the program builds, as O7
says which those are: its text (A7, `no-text`), its `==` (D3, `type-mismatch`) and that it crosses (U12, the error of the part that does not), each at the line that asks, which
names the instance. A map whose key is the base (M9) asks the declaration alone: a field whose type names a type
parameter needs the limit `Key` there, else `type-mismatch`, whatever instances the program builds *(assumed, §4: D6, D15 and T19 read for such
a type, issue 31)*.

The cases below make values of such a type, print them through a parameter of type `Plain` (A3, A5, O7), take them as keys, throw them
and send them.

Case: [data/inherit-generic-in-an-uncalled-function.kz](../corpus/data/inherit-generic-in-an-uncalled-function.kz)
```kurz
data Plain(int N)

data Sub<U>(U X) : Plain

void Show(Plain p) {
    print(p)
}

// nothing calls it, and it alone names this `Sub`
void Unreached() {
    Show(Sub<int>(1, 2))
}

Show(Plain(3))
```

Case: [data/inherit-generic.kz](../corpus/data/inherit-generic.kz)
```kurz
data Plain(int N)

data Sub<U>(U X) : Plain

string Which(Plain p) => match p {
    Sub<int> s => "int {s.X}"
    Sub<string> s => "string of {s.X.Bytes.Count + 1}"
    else => "plain {p.N}"
}

a = Sub<int>(1, 2)
b = Sub<string>(1, "2")
print("{a.N} {a.X} {a == Sub<int>(1, 2)}")
print(a)
List<Plain> all = [a, b, Plain(1)]
print(all)
for p in all {
    print(Which(p))
}

print("{all[0] == all[0]} {all[0] == all[1]} {all[1] == all[2]}") // the fields and their texts are alike, the types are not
moved = a with { N = 9 }
print("{moved.N} {moved.X}")
```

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

Case: [data/inherit-generic-no-text.kz](../corpus/data/inherit-generic-no-text.kz)
```kurz
data Plain(int N)

data Sub<U>(U X) : Plain

class Plug(int Pins)

void Show(Plain p) {
    print(p) // the value can be a `Sub<Plug>`, which the program makes and which has no text
}

Show(Plain(1))
Show(Sub<Plug>(1, Plug(3)))
```

Case: [outcomes/generic-derived-reason.kz](../corpus/outcomes/generic-derived-reason.kz)
```kurz
data Failed(int Line)

data Because<T>(T What) : Failed

int Read(int n) {
    if n == 1 {
        throw Because<string>(1, "bad")
    }

    if n == 2 {
        throw Because<int>(2, 404)
    }

    return n
}

for n in 1..3 {
    r = attempt { "{Read(n)}" } else {
        Crashed c => match c.Reason {
            Because<string> b => "{b.What} {b.Line}"
            Because<int> b => "code {b.What}"
            else => "another"
        }
    }
    print(r)
}
```

Case: [actors/generic-derived-message.kz](../corpus/actors/generic-derived-message.kz)
```kurz
data Paper(int Id)

data Order<T>(T What) : Paper

actor Desk {
    mut List<Paper> kept = []

    pub int Take(Paper p) {
        print(p)
        kept.Add(p)
        return kept.Count
    }
}

desk = spawn Desk()
desk.Take(Order<string>(1, "tea"))
desk.Take(Order<List<int>>(2, [1, 2]))
print(desk.Take(Paper(3)))
```

Case: [outcomes/throw-in-text-of-instantiation.kz](../corpus/outcomes/throw-in-text-of-instantiation.kz)
```kurz
data Plain(int N)

data Sub<U>(U X) : Plain

data TextFailed

class Loud(int N) {
    pub string Text() {
        throw TextFailed
    }
}

void Show(Plain p) {
    print(p)
}

print("before")
Show(Sub<Loud>(1, Loud(2)))
print("after")
```

### D7 (decided, §4) How `data` inheritance is written

`data Admin(int Level) : User` declares a `data` type that inherits from `User`. Its constructor
takes the fields of the base first, then its own. A field of the base with a default keeps its
place, so a call that leaves it out names the arguments after it (D11), as K16 says of the same
form for a class.

Case: [data/inherit.kz](../corpus/data/inherit.kz)

Case: [data/inherit-generic.kz](../corpus/data/inherit-generic.kz)

Case: [data/inherit-generic-redeclared.kz](../corpus/data/inherit-generic-redeclared.kz)
```kurz
data Plain(int N)

data Sub<U>(U N) : Plain // the base's `N` is a field of `Sub` already

print(Plain(1).N)
```

### D8 (assumed, §4, §5) A `data` type without fields

`data Name` declares a type with exactly one value, written as the bare name. The record's
outcome samples use such types as cases (`NotFound`). The bare name is no `mut` variable, so a `mut` method called on it
is `mut-required` (M5).

Case: [data/no-fields-mut-method.kz](../corpus/data/no-fields-mut-method.kz)
```kurz
data Door {
    pub mut int Two() => 2
}

// the type's name is its one value, which no `mut` variable holds
print(Door.Two())
```

Case: [data/no-fields.kz](../corpus/data/no-fields.kz)
```kurz
data Empty

e = Empty
print(e == Empty)
```

Case: [data/no-fields-generic.kz](../corpus/data/no-fields-generic.kz)
```kurz
// a generic type without fields is named with its type arguments where a type stands, with a body or a base too
data Base
data Empty<T>
data Counted<T> : Base
data Named<T> {
    pub string Name() => "named"
}

string Of(Empty<int>? e, Named<string>? n) => e == null && n == null ? "nothing" : "something"

int Kind(Base b) => match b {
    Counted<int> => 1
    else => 2
}

print(Of(null, null))
List<Empty<int>?> none = [null]
print("empty {none.Count}")
print(Kind(Base))
```

Case: [data/no-fields-body.kz](../corpus/data/no-fields-body.kz)
```kurz
// a type without fields may have a body, and its value is the bare name there too
data Unit {
    pub static int One() => 1

    pub int Two() => One() + 1

    pub string Name() => "unit"
}

closed data Shape
data Dot : Shape {
    pub int Size() => 2
}
data Round(int Radius) : Shape

int SizeOfAll(List<Shape> shapes) {
    mut sum = 0
    for s in shapes {
        sum = sum + (match s {
            Dot d => d.Size()
            Round r => r.Radius
        })
    }

    return sum
}

print("{Unit.Two()} {Unit.Name()}")
u = Unit
print("{u.Two() + Unit.One()} {u}")
print(SizeOfAll([Dot, Round(3)]))
```

### D21 (decided, §4) A derived `data` type without fields of its own

`data Dot : Shape` writes no fields of its own and has the fields of its base (D7): its constructor takes them in their
order, and a value of it is made as a value of any type with fields (D2). Its bare name is its one value (D8) only where no
base above it has a field either; where one has, the bare name stands for no value (D2). The cost is that this reading
depends on every base above the type: where `Tag` of `data Mark : Tag`, which has no field, takes one, each bare `Mark`
becomes `syntax` (D2) and each `Mark(...)` takes that field, in any file, with no edit to `Mark`. What softens it is that
each use of `Mark` whose reading changes is a compile error at its line: its one use was the bare name, since `Mark()` of a
type without fields is `syntax` (D8), and the bare name becomes `syntax` (D2). A derived type that writes fields of its own
meets the same when its base takes a field, wherever an argument of its call no longer fits, since the fields of the base
come first in its constructor (D7): such a call lacks an argument for a field without a default, `argument-mismatch` (D11),
or else passes one of a type the field it moved to does not take, `type-mismatch` (T1). The cost that stays is the silent
case, a positional argument that moves into the base's new field before a default, in a call of any type derived from it,
`Mark(...)` among them where `Tag` already has a field: where the moved arguments fit and a default fills the last field,
the call compiles with another reading. With `data Admin(int Level = 1) : User`, `Admin(5)` gives `Level` 5, and once
`User` takes a first field `int Id` it gives `Id` 5 and `Level` 1.

Case: [data/inherit-no-own-fields.kz](../corpus/data/inherit-no-own-fields.kz)
```kurz
data Shape(int A, int B)
data Dot : Shape
data Spot : Dot
data Tag
data Mark : Tag

int Sum(Shape s) => s.A + s.B

d = Dot(1, 2)
print(d.A)
print(d)
print(Sum(d))
print(Spot(4, 5))
m = Mark
print(m == Mark)
```

Case: [data/inherit-no-own-fields-bare.kz](../corpus/data/inherit-no-own-fields-bare.kz)
```kurz
data Shape(int A, int B)
data Dot : Shape

print(Dot)
```

### D9 (decided, §4, §5) Unions

`A | B` is a type. Its values are the values of `A` and the values of `B`. A value of a case
type is a value of the union without a word. To use it as one of its cases, `match` it (C4). The first
case alone can be a nullable type, which stays one case, whole: `User? | IoError` (N1). A `User`, a `null` and
a `User?` are its first case there, and so is a `User` before a case it would go to by deriving from it
*(assumed, §4: the last, D9's exact case read with N1)*.

Case: [data/union.kz](../corpus/data/union.kz)
```kurz
data Circle(int Radius)
data Square(int Side)

void Describe(Circle | Square shape) {
    match shape {
        Circle c => print("circle {c.Radius}")
        Square s => print("square {s.Side}")
    }
}

Describe(Circle(2))
Describe(Square(3))
```

Case: [null/nullable-success.kz](../corpus/null/nullable-success.kz)
```kurz
// the success of `User? | Fault` is a `User?` whole, so its `null` is no outcome beside `Fault` and stays in the function that calls (O2)
data User(string Name)
data Admin : User
data Fault(string Why)

User? | Fault Find(int id) {
    if id == 1 {
        return User("Ada")
    }
    if id == 2 {
        return null
    }
    return Fault("disk")
}

// a value is the case of its own type, one the success holds too, before a case it derives from (D9)
Admin? | User Owner() => Admin("Ada")

string | Fault Greeting(int id) {
    user = Find(id)
    return "hello {user?.Name ?? "guest"}"
}

for id in 1..3 {
    match Find(id) {
        User u => print(u.Name)
        null => print("nobody")
        Fault f => print(f.Why)
    }
}
for id in 1..3 {
    match Find(id) {
        User? u => print(u?.Name ?? "none")
        Fault f => print("failed: {f.Why}")
    }
}
for id in 1..3 {
    match Greeting(id) {
        string s => print(s)
        Fault f => print("failed: {f.Why}")
    }
}
match Owner() {
    Admin a => print("admin {a.Name}")
    null => print("nobody")
    User u => print("user {u.Name}")
}
```

Case: [null/nullable-case-after-first.kz](../corpus/null/nullable-case-after-first.kz)
```kurz
// the first case of a union, its success, is the one that can be nullable: `User? | Fault`, or `(User | Fault)?` for a `null` beside both
data User(string Name)
data Fault(string Why)

User | Fault? Find(int id) => User("Ada")

print(Find(1))
```

A value of a union stands where another union is required when its first case goes to the first case of that
union and each of its other cases to a case of it after the first, each by being that type, by widening into it
(T8) or by deriving from it (D6), and the first case `User` to the first case `User?`, as N1 says of a `User |
IoError` where a `User? | IoError` is required *(assumed, §4: N1's reading, issue 35)*, since the first case is
the success case (O1): an `A | B` stands where `A | B | C` is required, and where `B | A` is required it is the
compile error `type-mismatch` (T1), as in Rust `Result<A, B>` and `Result<B, A>` are two types with no conversion
between them. It was chosen against accepting it wherever the other union lists all of its cases, in whatever
order; the cost is that swapping the order takes a `match`. So `long | NotFound r = Find(1)` compiles where
`Find` returns an `int | NotFound`, while a `User | Admin` where `User | NotFound` is required is
`type-mismatch`, since its `Admin` would become a success (O1). It was chosen against the first case being the
same type while the other cases may widen, as Rust's `Result<i32, E>` is no `Result<i64, E>`, under which `long |
NotFound r = Find(1)` is refused while `long r = Find(1)` compiles, and against exact types everywhere, with no
widening or derivation between unions; the cost is that a conversion between unions checks each case. A case
after the first that would go to two of the cases after the first is `type-mismatch` too, as a value that would
go to two cases is *(assumed: decided are a value and a propagated case, and not a case of a union)*. A case
after the first that is one of the cases after the first goes there all the same, and no other fit by widening or
derivation is looked for, so an `int | short` stands where `int | short | long` is required. It was chosen as for
a value (T8), against two fits being `type-mismatch` even beside an exact case, under which such a union needs a
`match`; the cost is that adding a case to a union can change without a word which case an existing union's case
goes to, as the `short` of an `int | short` goes to `long` where `int | long` is required and to `short` where
`int | long | short` is, while under the alternative that addition is a compile error.

A value that is no case goes to a case as T8 says, and one that would go to two cases by deriving
from them, an `Admin` where `User | Person` is required with `Admin : User : Person`, is
`type-mismatch`, as one that would widen into two is (T8); a variable of the case's type picks the
case, as `User u = admin` makes the `Admin` a `User` (D6), where a conversion picks it for a number
(T8) and a `match` on the call for a propagated case (O3) *(assumed: the variable; decided are a conversion
and a `match`, and a `data` value has no conversion to its base)*. It was chosen against
the nearest case, the most derived base or the narrowest type, as C#'s better-conversion rule picks
it, under which derivation and propagation would answer differently from widening; the cost is that
such code needs that conversion, variable or `match`. A value that is one of the cases is that case,
a `data` value among them, and no other fit by derivation is looked for: a `User` where `User |
Person` is required, with `User : Person`, is a `User`. It was chosen against two fits being
`type-mismatch` even beside an exact case, under which that `User` is `type-mismatch` too; C#'s
better-conversion rule prefers the identity conversion, and Rust has only the exact fit; the cost is
that adding a case to a union can change without a word which case an existing value goes to, as a
`User` goes to `Person` where `int | Person` is required and to `User` where `int | Person | User`
is, while under the alternative that addition is a compile error.
A number literal where a union is required takes the union's one
number case, and has its own type where the union has two or more, and a duration literal takes the
union's one time case, as T8 and L17 say.

Case: [data/union-more-cases.kz](../corpus/data/union-more-cases.kz)
```kurz
data A(int X)
data B(int Y)
data C(int Z)

A | B x = B(2)
A | B | C y = x
match y {
    A a => print("a {a.X}")
    B b => print("b {b.Y}")
    C c => print("c {c.Z}")
}
```

Case: [data/union-order.kz](../corpus/data/union-order.kz)
```kurz
data A(int X)
data B(int Y)

A | B x = B(2)
B | A y = x
match y {
    B b => print("b {b.Y}")
    A a => print("a {a.X}")
}
```

Case: [types/widening-into-union.kz](../corpus/types/widening-into-union.kz)
```kurz
byte b = 1
int | string v = b
match v {
    int i => print(i)
    string s => print(s)
}
```

Case: [types/widening-into-two-cases.kz](../corpus/types/widening-into-two-cases.kz)
```kurz
byte b = 1
short | int v = b
match v {
    short s => print("short {s}")
    int i => print("int {i}")
}
```

Case: [types/conversion-picks-the-case.kz](../corpus/types/conversion-picks-the-case.kz)
```kurz
byte b = 1
short | int w = short(b)
match w {
    short x => print("short {x}")
    int y => print("int {y}")
}
```

Case: [data/union-case-widens.kz](../corpus/data/union-case-widens.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

long | NotFound r = Find(1)
match r {
    long n => print(n)
    NotFound => print("none")
}
```

Case: [data/union-case-derives.kz](../corpus/data/union-case-derives.kz)
```kurz
data User(string Name)
data Admin(int Level) : User
data NotFound

Admin | NotFound a = Admin("a", 2)
User | NotFound u = a
match u {
    User x => print("user {x.Name}")
    NotFound => print("none")
}
```

Case: [data/union-case-after-the-first.kz](../corpus/data/union-case-after-the-first.kz)
```kurz
data User(string Name)
data Admin(int Level) : User
data NotFound

// the Admin is the case Admin, and no other fit is looked for (D9)
User | Admin a = Admin("a", 1)
User | NotFound u = a
match u {
    User x => print(x.Name)
    NotFound => print("none")
}
```

Case: [data/union-case-is-its-case.kz](../corpus/data/union-case-is-its-case.kz)
```kurz
short s = 1
byte | short x = s
int | short | long y = x
match y {
    int i => print("int {i}")
    short n => print("short {n}")
    long l => print("long {l}")
}
```

Case: [data/derives-from-two-cases.kz](../corpus/data/derives-from-two-cases.kz)
```kurz
data Person(string Name)
data User(int Id) : Person
data Admin(int Level) : User

User | Person v = Admin("a", 1, 2)
match v {
    User u => print(u.Id)
    Person p => print(p.Name)
}
```

Case: [data/value-is-its-case.kz](../corpus/data/value-is-its-case.kz)
```kurz
data Person(string Name)
data User(int Id) : Person

User | Person v = User("a", 1)
match v {
    User u => print("user {u.Id}")
    Person p => print(p.Name)
}
```

Case: [types/literal-into-two-cases.kz](../corpus/types/literal-into-two-cases.kz)
```kurz
long | double x = 5
match x {
    long n => print("long {n}")
    double d => print("double {d}")
}
```

Case: [types/literal-one-number-case.kz](../corpus/types/literal-one-number-case.kz)
```kurz
byte | string x = 5
match x {
    byte n => print("byte {n}")
    string s => print(s)
}
```

Case: [types/literal-two-number-cases.kz](../corpus/types/literal-two-number-cases.kz)
```kurz
byte | short x = 5
match x {
    byte b => print("byte {b}")
    short s => print("short {s}")
}
```

Case: [types/literal-widens-into-one-case.kz](../corpus/types/literal-widens-into-one-case.kz)
```kurz
short | long x = 5
match x {
    short s => print("short {s}")
    long n => print("long {n}")
}
```

Case: [types/literal-one-time-case.kz](../corpus/types/literal-one-time-case.kz)
```kurz
int | duration d = 106752days
match d {
    int n => print("int {n}")
    duration t => print("duration {t}")
}
```

Two unions with the same first case and the same other cases are one type, whatever the order of the cases after
the first, so `List<A | B | C>` and `List<A | C | B>` are one type. It was chosen against two types, the order
being part of the type as a generic type is invariant in C#, under which a list of one cannot be passed where the
other is required; the cost is that the compiler orders the cases after the first itself, by the numbers of their
tags (below), and that a reader sees one type written two ways. A case's tag is the number its type has in the
program, one number for each type of the program, so that the order the compiler gives the cases after the first is
that of those numbers, and a case that goes to its own type in another union keeps its tag (§5); the cost is that
the numbers may differ between two builds of a program. How the compiler gives out the numbers is its own, and no
form of the language outside `raw` shows them, while code that reads a tag through a pointer, the runtime's among
it, reads the numbers of its own build; the numbers are given out when the whole program is compiled, as every
program is (§2); a tag is as wide as the largest number among its union's cases needs, a byte while a program has
at most 256 types, so that a union may take a wider tag than a count of its own cases would need; a case that
widens or derives into another case takes that case's number, with its value converted *(assumed: as §5 marks
them)*.

Case: [data/union-order-after-the-first.kz](../corpus/data/union-order-after-the-first.kz)
```kurz
data A(int X)
data B(int Y)
data C(int Z)

void Count(List<A | B | C> xs) {
    print(xs.Count)
}

mut items = List<A | C | B>()
items.Add(B(1))
items.Add(C(2))
Count(items)
```

Case: [actors/interface-nullable-union.kz](../corpus/actors/interface-nullable-union.kz)
```kurz
// a reference stands for the interface that is a case of a named union, and goes where that union is nullable too: into a variable, a field and a result
interface Shown {
    string Text()
}

actor Counter(int Count) : Shown {
    pub string Text() => "count {Count}"
}

union Item(Shown, int)

data Row(Item? First, Item? Second)

Item? Pick(Counter counter) => counter

string Said(Item? item) {
    if item == null {
        return "none"
    }
    return "{item}"
}

two = spawn Counter(2)
Item? held = two
print(Said(held))
row = Row(null, two)
print(Said(row.First))
print(Said(row.Second))
print(Said(Pick(spawn Counter(3))))
```

Case: [functions/overload-generic-union.kz](../corpus/functions/overload-generic-union.kz)
```kurz
// two generic functions of one name whose parameters hold the type parameter in unions written differently are two functions, and a call takes the one
// its argument fits
string Of<T>(T? x) => x == null ? "none" : "some"
string Of<T>(T | string x) => "text"

string Beside<T>(T | int x) => "a number beside it"
string Beside<T>(T | string x) => "a text beside it"

int? Kept(int n) => n > 0 ? n : null

print(Of<int>(Kept(0)))
print(Of<int>(Kept(3)))
print(Of<int>("a"))
print(Beside<bool>(3))
print(Beside<bool>("a"))
```

### D22 (decided, §4) Named unions

`union Pet(Cat, Dog, Bird)` declares a named union: one type by its name, whose value is a value of one of the types it lists, its cases, and
whose body, after its cases or none, holds methods (D24), as C# 15's union declaration is a type by its name that holds methods. It is one type
by its name (issue K720), against an alias for the same type, `type Pet = Cat | Dog | Bird`, and against no
change. The value is held in place with its tag, as a union written with `|` holds it (D9), where C# 15's declaration holds it as one `object?`
and boxes a case of a value type, as issue K720 reads C# 15's specification *(assumed, §4: the reading in issue K720)*.
The cases are types declared elsewhere, which the union lists by their names, and none is declared inside it (§4, against cases
declared inline too, as Rust's enum variants). A case is a type of one of these kinds: a built-in type other than `void`, a list, a map, a
function type, a class, an interface, an `enum`, a `flags` type, a `data` type with its type arguments or another named union; `void`, a
nullable type, a `weak` type and a union written with `|` are no case, and the build answers `not supported` at such a case. A case may have
attributes before it (D25). A named union may be `pub`, as a `data` type may (F9), `union` being a word after that `pub` too, and a type listed
beside a named union that holds it, `union B(A, Cat)` with `union A(Cat, Dog)`, is listed once, since `A` is one case (§4,
against each under Open, at a cost: a `data` type that holds such a value as the case). A named union with type
parameters, `union Option<T>(None, Some<T>)`, follows the rules of type parameters (T17) *(assumed, §4: the reading in issue K720)*.
`union` is a word only at the start of the declaration, before its name, and a name everywhere else (L18), and a line whose parentheses after
the name hold nothing, `union Pet()`, or a list whose first item is a parameter, declares a function whose type is named `union` and no named
union (§4, against a refusal before `(`, at the cost of a rule, an id and a program that names a type `union` broken; the cost is a reader who
may take such a line for a union of no cases). A case that names no type is `unknown-name` (V10) at the case. A union lists two or more types,
each once: a case listed again is the compile error `union-case-twice` at each listing after its first, and a union of one case is
`union-one-case` at its declaration, since that case stands for itself. A union that lists itself as a case, directly or through other named
unions, is `union-cycle` at the declaration of the one of them read last, where the files of the program are read in the order `base-cycle`
states (D6), each from its top, as a value of it would hold itself in place, one error for the cycle; a union off the cycle that lists one on it
gets no error of its own, but `union-one-case` where that union is its one case; a union whose cases name one type twice and nothing else,
`union Pet(Cat, Cat)`, gets `union-case-twice` alone; and a union of one case that lists itself, `union Pet(Pet)`, gets both `union-one-case`
and `union-cycle` (§4, against one error per declaration, at the cost of a change of the checker and of a person who fixes one listing at a
time; the cost is a probe and a test for each). A union reached again through a field of a `data` type is no such cycle *(assumed, §4)*,
nor is one reached again through the items of a list, `union Json(int, string, List<Json>)`, as a list holds its items in a
block and not in place, as Rust's `enum Json { Int(i64), Str(String), List(Vec<Json>) }` holds its `Vec` *(assumed, §4: D22's reason, a list
holds its items in a block, not in place)*, nor is one reached again through the values of a map, `union Json(int, string,
Map<string, Json>)`, as a map holds its entries in a block, as Rust's `HashMap` holds its values *(assumed, §4: a default)*,
nor is one reached again through the keys of a map, `union K(int, Map<K, int>)`, for the same reason
*(assumed, §4: the build's reading)*, and at `union Pet(Pet)` `union-one-case` comes before
`union-cycle` *(assumed, §4: the build's order)*.

Case: [data/named-union.kz](../corpus/data/named-union.kz)
```kurz
data Cat(string Name)
data Dog(string Name)
data Bird(string Song)

union Pet(Cat, Dog, Bird)

string Describe(Pet pet) => match pet {
    Cat c => "cat {c.Name}"
    Dog d => "dog {d.Name}"
    Bird b => "bird {b.Song}"
}

print(Describe(Cat("Tom")))
print(Describe(Dog("Rex")))
print(Describe(Bird("tweet")))
```

Case: [data/named-union-secret.kz](../corpus/data/named-union-secret.kz)
```kurz
data Named(string Name)

union Key(int, Secret<int>, List<Secret<byte>>, Named)

string Shown(Key key) {
    match key {
        int n => return "plain {n}"
        Secret<int> s => return "secret {s.Declassify()}"
        List<Secret<byte>> all => return "{all.Count} bytes"
        Named named => return named.Name
    }
}

print(Shown(1))
print(Shown(Secret(2)))
print(Shown([Secret(byte(3)), Secret(byte(4))]))
print(Shown(Named("a name")))
```

Case: [data/named-union-unknown-case.kz](../corpus/data/named-union-unknown-case.kz)
```kurz
data Cat(string Name)
data Dog(string Name)

union Pet(Cat, Dog, Dgo)
```

Case: [data/named-union-case-twice.kz](../corpus/data/named-union-case-twice.kz)
```kurz
data Cat(string Name)
data Dog(string Name)

union Pet(
    Cat,
    Dog,
    Cat
)
```

Case: [data/named-union-one-case.kz](../corpus/data/named-union-one-case.kz)
```kurz
data Cat(string Name)

union Pet(Cat)
```

Case: [data/named-union-cycle.kz](../corpus/data/named-union-cycle.kz)
```kurz
data Cat(string Name)

union Pet(Cat, Herd)
union Herd(Pet, Cat)
```

Case: [data/named-union-through-field.kz](../corpus/data/named-union-through-field.kz)
```kurz
data Leaf(int Value)
data Node(Tree Left, Tree Right)

union Tree(Leaf, Node)

int Sum(Tree tree) => match tree {
    Leaf l => l.Value
    Node n => Sum(n.Left) + Sum(n.Right)
}

t = Node(Leaf(1), Node(Leaf(2), Leaf(3)))
print(Sum(t))
```

Case: [data/named-union-through-field-text.kz](../corpus/data/named-union-through-field-text.kz)
```kurz
// a value of a named union in a field is written as the `data` value of the case it holds, a field of a case in its own text
data Leaf(int Value)
data Node(Tree Left, Tree Right)

union Tree(Leaf, Node)

t = Node(Leaf(1), Node(Leaf(2), Leaf(3)))
print(t)
```

Case: [data/named-union-through-field-equality.kz](../corpus/data/named-union-through-field-equality.kz)

Case: [data/named-union-through-a-list.kz](../corpus/data/named-union-through-a-list.kz)
```kurz
union Json(int, string, List<Json>)

int Ints(Json value) => match value {
    int => 1
    string => 0
    List<Json> items => from item in items sum Ints(item)
}

Json j = [1, "a", [2]]
print(j)
print(Ints(j))
```

Case: [data/named-union-through-a-map.kz](../corpus/data/named-union-through-a-map.kz)
```kurz
union Json(int, string, Map<string, Json>)

Json j = 1
print(j)
```

Case: [data/union-case-in-parentheses.kz](../corpus/data/union-case-in-parentheses.kz)
```kurz
// a case of a union stands in parentheses, and so does the type before a `?`
union Part((string), (List<int>))

string Text(Part p) => match p {
    string s => s
    List<int> n => "{n.Count}"
}

print(Text("a"))
print(Text([1, 2, 3]))

(int)? Found(bool any) => any ? 4 : null

none = Found(false)
print(none == null ? "none" : "some")
some = Found(true)
print(some ?? 0)
```

### D23 (decided, §4, §5) A named union is one type

A named union is a type of its own, by its name. A value of one of its cases goes into it without a word wherever the union is required, as a value
goes into a union written with `|` (D9), and so does a case that a call passes on (O2) into a union that lists the named union, a `NotFound` into
`User | StoreError`, the `StoreError` of every example of this rule being `union StoreError(NotFound, Rejected, DbError)` with `union DbError(Timeout,
Lost)`, as Rust's `?` puts an error into an error enum through `From` (§5, against two forms, the name as an alias spread in a signature
beside the nominal type). A value of a case goes into a union that lists the named union too, `return Rejected("negative")` into `User | StoreError`,
and so does a case of a union, an `int | NotFound` where an `int | StoreError` is required, each through every named union down to its case, a
`Timeout` into `int | StoreError`; that fit ranks with widening and derivation (D9): a case the union lists itself takes the value first, as `Cat` goes
to the `Cat` of `union B(A, Cat)`, and else a place through a named union counts as one beside a case the value widens into or derives from, so that a
value that two places would take, a `Cat` where `int | A | B` is required and `A` and `B` both list `Cat`, and a `short`, which widens into an `int`,
where `string | int | Small` is required and `union Small(short, X)` lists it, is `type-mismatch`, a case a call passes on so being `unlisted-case`
(O3) (§4, §5, against the refusal D23's words read). The union itself goes only where
it is required or into a union that lists it as a case: a `Cat | Dog | Bird` where a `Pet` is required, a `Pet` where a `Cat | Dog | Bird` or a `Cat`
is required, and one named union where another of the same cases is required are `type-mismatch` (T1). So it is (issue K720) in C# 15 and Rust
too, against case by case, by D9's rules. A call whose result is a named union gives it whole, one value as a
`data` value is, and never a list of outcomes whose first case is the success (O1): the outcomes beside it are written with `|`, `Pet | NotFound` (§4,
against a list of outcomes). A variable whose written type lists a named union, and names no case of the call beyond its success, keeps of a call's
cases only those it names, the types written in its type and not the cases of a named union written there (O4): `User | StoreError v = Find(1)`, where
`Find` gives `User | NotFound`, keeps the `User` and passes the `NotFound` on to the caller, and a variable that keeps it names it, `User | NotFound v
= Find(1)` (§4, against keeping it inside `StoreError`). A value is no call's case and goes in, `User | StoreError v = NotFound`, and a written type
that names a case of the call beyond its success keeps every case of the call, a case it lists only inside a named union going into that union: `User |
NotFound | StoreError v = F()`, where `F` gives `User | NotFound | Rejected`, keeps the `Rejected` inside `StoreError`, and where `F` also gives a case
the type neither names nor holds inside a named union, a `Busy`, the declaration is `type-mismatch`, as O4 says of a written type that lists only some
of a call's cases (§4, §5, against `Rejected` passed on). To use it as one of its cases, `match`
it (C4), and the `match` lists every case (O8). Over a union that lists a named union, the named union is one case: its arm names it and a `match` on
the arm's value reaches its cases, `StoreError e => match e { ... }`, and an arm of one of its cases there is `type-mismatch` (§4, against arms that
look through it). `==` between two values of one named union compares as between two values of a union (D3), the case and then the value of the case,
and between a named union and a value of one of its cases is `type-mismatch`, as for a union written with `|`; the text of its value is the text of its
case (A4); a union that lists a named union keeps it as one case; and `Pet?` and `List<Pet>` are as of any type (N1, T17) *(assumed, §4)*.

Case: [data/named-union-case-goes-in.kz](../corpus/data/named-union-case-goes-in.kz)
```kurz
data Cat(string Name)
data Dog(string Name)

union Pet(Cat, Dog)

Pet Adopt(bool quiet) {
    if quiet {
        return Cat("Tom")
    }

    return Dog("Rex")
}

Pet first = Cat("Kit")
List<Pet> pets = [first, Adopt(true), Adopt(false), Dog("Max")]
for pet in pets {
    match pet {
        Cat c => print("cat {c.Name}")
        Dog d => print("dog {d.Name}")
    }
}
```

Case: [data/named-union-passed-on.kz](../corpus/data/named-union-passed-on.kz)
```kurz
data User(string Name)
data NotFound
data Rejected(string Why)

union StoreError(NotFound, Rejected)

User | NotFound Find(int key) {
    if key == 1 {
        return User("ann")
    }

    return NotFound
}

// the `NotFound` that `Find` gives is passed on into `StoreError` without a word (D23)
User | StoreError Get(int key) {
    if key < 0 {
        return Rejected("negative")
    }

    user = Find(key)
    return user
}

for id in [1, 2, -1] {
    match Get(id) {
        User u => print(u.Name)
        StoreError e => match e {
            NotFound => print("not found")
            Rejected r => print("rejected: {r.Why}")
        }
    }
}
```

Case: [data/named-union-kept-by-name.kz](../corpus/data/named-union-kept-by-name.kz)
```kurz
data User(string Name)
data NotFound
data Rejected(string Why)

union StoreError(NotFound, Rejected)

User | NotFound Find(int key) {
    if key == 1 {
        return User("ann")
    }

    return NotFound
}

// `v` names `User` of `Find`'s cases, so a `NotFound` goes on to the caller of `Load` (D23, O4)
User | StoreError Load(int key) {
    User | StoreError v = Find(key)
    print("kept {key}")
    return v
}

for id in [1, 2] {
    match Load(id) {
        User u => print(u.Name)
        StoreError e => match e {
            NotFound => print("passed on")
            Rejected r => print(r.Why)
        }
    }
}
```

Case: [data/named-union-equal.kz](../corpus/data/named-union-equal.kz)
```kurz
data Cat(string Name)
data Dog(string Name)

union Pet(Cat, Dog)

Pet a = Cat("Tom")
Pet b = Cat("Tom")
Pet c = Dog("Tom")
print(a == b)
print(a == c)
```

Case: [data/named-union-text.kz](../corpus/data/named-union-text.kz)
```kurz
data Cat(string Name)
data Dog(string Name)

union Pet(Cat, Dog)

Pet a = Cat("Tom")
Pet c = Dog("Tom")
print(a)
print("held: {c}")
```

Case: [data/named-union-nominal.kz](../corpus/data/named-union-nominal.kz)
```kurz
data Cat(string Name)
data Dog(string Name)

union Pet(Cat, Dog)

Cat | Dog loose = Cat("Tom")
Pet pet = loose
print(pet)
```

Case: [data/named-union-arm-of-a-case.kz](../corpus/data/named-union-arm-of-a-case.kz)
```kurz
data Cat(string Name)
data Dog(string Name)
data NotFound

union Pet(Cat, Dog)

Pet | NotFound Find(bool found) {
    if found {
        return Cat("Tom")
    }

    return NotFound
}

match Find(true) {
    Dog d => print(d.Name)
    Pet p => print(p)
    NotFound => print("none")
}
```

Case: [data/named-union-equal-case.kz](../corpus/data/named-union-equal-case.kz)
```kurz
data Cat(string Name)
data Dog(string Name)

union Pet(Cat, Dog)

Pet pet = Cat("Tom")
print(pet == Cat("Tom"))
```

### D24 (decided, §4) The methods of a named union

The body of a named union holds methods, `pub` or seen inside the union alone as any member is (F9),
and a method reaches the case of the union's value by a `match` on `this`, which lists every case
(O8); inside the body a method calls another by its name alone, as in a class body (K7). A member that
every case has is no member of the union: `pet.Name`, where each case has a `Name`, is a compile error
(§4, as Rust's `match self` and C# 15's `switch` over the union's value, against a member common to
every case called on the union itself), `type-mismatch`, and every member the body does not declare is
that one error at its line, read or called, one that only some cases have, `pet.Age` where `Dog` has
an `Age`, and one that no case has among them (§4, against each under
Open). A named union has no field, so a field in its body is the compile
error `syntax` *(assumed, §4: no field, as the body of a C# 15 union has no instance field, and the
id, as for text no rule gives a meaning (E4))*. Its methods read `this` and
never change it: `this` before `=` in a method is a core word used as a name, `reserved-word` (L18);
and the body holds methods alone, with `pub` or no word, so that a constructor, a property, a method
marked `static`, `mut` or another word but `pub`, a method with type parameters of its own and a
method named `Text`, `Equals` or `GetHashCode`, beside the text and the `==` of its case (D23), are no
member of it, and the build answers `not supported` at such a member (§4, against each under Open,
at a cost: a free function or a `data` type for what such a member does).

Case: [data/named-union-method.kz](../corpus/data/named-union-method.kz)
```kurz
data Cat(string Name)
data Dog(string Name, int Age)

union Pet(Cat, Dog) {
    pub string Describe() => match this {
        Cat c => "cat {c.Name}"
        Dog d => "dog {d.Name} of {d.Age}"
    }

    pub string Twice() => "{Describe()} and {this.Describe()}"
}

Pet dog = Dog("Rex", 3)
Pet cat = Cat("Tom")
print(dog.Describe())
print(cat.Twice())
```

Case: [data/named-union-common-member.kz](../corpus/data/named-union-common-member.kz)
```kurz
data Cat(string Name)
data Dog(string Name)

union Pet(Cat, Dog)

Pet pet = Cat("Tom")
print(pet.Name)
```

Case: [data/named-union-member-of-some.kz](../corpus/data/named-union-member-of-some.kz)
```kurz
data Cat(string Name)
data Dog(string Name, int Age)

union Pet(Cat, Dog)

Pet pet = Dog("Rex", 3)
print(pet.Age)
```

Case: [data/named-union-assign-this.kz](../corpus/data/named-union-assign-this.kz)
```kurz
data Cat(string Name)
data Dog(string Name)

union Pet(Cat, Dog) {
    pub void Reset() {
        this = Cat("Tom")
    }
}

Pet pet = Dog("Rex")
pet.Reset()
print(pet)
```

Case: [data/named-union-private-method.kz](../corpus/data/named-union-private-method.kz)
```kurz
data Cat(string Name)
data Dog(string Name)

union Pet(Cat, Dog) {
    string OwnName() => match this {
        Cat c => c.Name
        Dog d => d.Name
    }
}

Pet pet = Cat("Tom")
print(pet.OwnName())
```

Case: [data/named-union-field.kz](../corpus/data/named-union-field.kz)
```kurz
data Cat(string Name)
data Dog(string Name)

union Pet(Cat, Dog) {
    int Legs = 4
}
```

Case: [data/named-union-match-this-not-exhaustive.kz](../corpus/data/named-union-match-this-not-exhaustive.kz)
```kurz
data Cat(string Name)
data Dog(string Name)

union Pet(Cat, Dog) {
    pub string Describe() => match this {
        Cat c => "cat {c.Name}"
    }
}
```

### D10 (assumed, §4) Small values are plain values

A small `data` value is compiled as a plain value without a reference count, automatically.
There is no `struct` keyword.

No case: it changes speed and layout, not what a program prints.

### D11 (decided, §8) Default values and arguments by name

A field or a parameter can have a default value, written after its name: `int Count = 1`. An
argument can be passed by name: `Item(ProductId: 7)`. Both work as in C# before version 7.2:
arguments without a name fill the parameters in order, arguments by name follow them in any
order, a named argument never stands before an unnamed one, and a parameter that has a default
can be left out. *(the version is a proposed reading: C# 7.2 also lets a named argument in its own
position precede unnamed ones)* A name that matches no parameter, a parameter that gets two
arguments, and a parameter without a default that gets none are the compile error
`argument-mismatch` *(proposed)*. A parameter of a lambda takes no default value, which is `syntax`, as in that
version of C# *(a proposed reading: C# 12 lets one stand there)*.

Case: [functions/named-argument-order.kz](../corpus/functions/named-argument-order.kz)
```kurz
int Show(string s, int v) {
    print(s)
    return v
}

int Add(int a, int b) => a + b

print(Add(b: Show("b", 2), a: Show("a", 1)))
```

Case: [functions/named-library-arguments.kz](../corpus/functions/named-library-arguments.kz)
```kurz
// the members of a list, a map, a string and a builder take their arguments by the names of their parameters, in any order
mut xs = [1, 2, 3]
xs.Insert(index: 0, item: 9)
xs.Insert(item: 8, index: 1)
print(xs)
print(xs.IndexOf(item: 8) ?? -1)
xs.RemoveAt(index: 0)
print(xs)
xs.SortBy(keySelector: x => -x)
print(xs)
mut m = Map<string, int>()
m["a"] = 1
print(m.ContainsKey(key: "a"))
s = "a-b-c"
print(s.Substring(length: 2, startIndex: 1))
print(s.Replace(oldValue: "-", newValue: "+"))
print(s.Replace(newChar: '+', oldChar: '-'))
print(string.Join(values: [1, 2], separator: ","))
mut b = TextBuilder()
b.Append(value: 1)
b.Append(repeatCount: 3, value: 'x')
print(b.ToString())
```

Case: [functions/named-library-argument-twice.kz](../corpus/functions/named-library-argument-twice.kz)
```kurz
mut b = TextBuilder()
// `1` fills `value` already
b.Append(1, value: 2)
```

Case: [functions/named-library-argument-missing.kz](../corpus/functions/named-library-argument-missing.kz)
```kurz
mut xs = [1, 2]
// nothing fills `item`
xs.Insert(index: 0)
```

Case: [data/default-and-named.kz](../corpus/data/default-and-named.kz)
```kurz
data Item(int ProductId, int Count = 1)

a = Item(7)
b = Item(Count: 5, ProductId: 7)
print(a.Count)
print(b.Count)
print(b.ProductId)
```

Case: [functions/default-value.kz](../corpus/functions/default-value.kz)
```kurz
void Greet(string name, string word = "hello") {
    print("{word} {name}")
}

Greet("Ann")
Greet("Ann", "bye")
Greet("Ann", word: "bye")
```

Case: [types/type-fields-default.kz](../corpus/types/type-fields-default.kz)
```kurz
data Room(int Floor) {
    pub string Name = Named(Floor)
}

data User(string Id, string Role = "guest", Room Office = Room(2))
data Point(int X, int Y)

string Named(int floor) {
    print("named")
    return "floor {floor}"
}

// A pass checks the block that `f.HasDefault` takes and not the other, and each read of `f.Default` makes the value anew, as a
// call that leaves the argument out does
void Describe<T>() {
    for f in T.Fields {
        if f.HasDefault {
            print("{f.Name} = {f.Default}")
        } else {
            print("{f.Name} is required")
        }
    }
}

int Defaults<T>() {
    mut count = 0
    for f in T.Fields {
        count = count + (f.HasDefault ? 1 : 0)
    }
    return count
}

Describe<User>()
print(User("a1"))
print(Defaults<Point>() == 0 ? "none has a default" : "some have")
```

Case: [functions/lambda-default.kz](../corpus/functions/lambda-default.kz)
```kurz
int Twice(int n = 1) => n * 2

print(Twice())
twice = (int n = 1) => n * 2
print(twice(3))
```

Case: [data/argument-twice.kz](../corpus/data/argument-twice.kz)
```kurz
data Item(int ProductId, int Count = 1)

print(Item(7, ProductId: 8).Count)
```

Case: [classes/method-default-override-missing.kz](../corpus/classes/method-default-override-missing.kz)
```kurz
class A {
    pub virtual int F(int x = 1) => x
}

class B : A {
    pub override int F(int x) => x * 10
}

A a = B()
print(a.F())
print(B().F())
```

Case: [memory/raw-named-arguments.kz](../corpus/memory/raw-named-arguments.kz)
```kurz
// the functions of raw memory and of the atomic types take an argument by the name of its parameter, as any function does
mut long n = 2
raw {
    c = AtomicLong.FromPtr(ptr: &n)
    print("{c.Load(order: MemoryOrder.Acquire)} {n + 3}")
    c.Store(5, order: MemoryOrder.Release)
    Fence(order: MemoryOrder.SeqCst)
    c.FetchAdd(6, order: MemoryOrder.Relaxed)
    print(c.Load(MemoryOrder.Relaxed))
    was = c.CompareExchange(11, 7, success: MemoryOrder.AcqRel, failure: MemoryOrder.Acquire) else {
        NotExchanged<long> other => other.Value
    }
    print("{was} to {c.Load(MemoryOrder.Relaxed)}")
    p = List<int>.Allocate(n: 2)
    *p = 1
    *(p + 1) = 2
    xs = List<int>.FromRaw(p: p, n: 2)
    print(xs.Count)
    print("{xs[0]} {xs[1]}")
}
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

Case: [data/with-twice.kz](../corpus/data/with-twice.kz)

### D12 (decided, §4) `enum`

`enum Plan { Free, Pro }` declares a type with a fixed set of named values, written `Plan.Free`. It
is the short form of a union of cases without fields (D8, D9): a `match` on it has to cover every
value (O8), and two values are equal when they are the same value. A value is not an integer. It has
a number only where the declaration writes one; how that is written and read is D18. An arm names a
value as an expression names it, `Plan.Free =>`, and an arm of the type, `Plan p =>`, takes every
value. A `match` on a union that holds an enum lists the enum's values beside the union's other
cases: `Plan.Free`, `Plan.Pro` and `Invalid` are the arms of a `match` on `Plan | Invalid`, and the
union's case `Plan` is covered when every value has its arm (§4). An arm of a value that an earlier
arm names, or that follows the arm of its type, and an arm of the type after arms that name every
value, are `unreachable-arm` (C4), and so is `else` after arms that cover every case of the subject,
an enum's values counting for the enum (C9). A `match` on an enum without values covers it with no
arm, and an arm of its type or `else` there is `unreachable-arm` *(assumed: as §4 marks it)*.

Case: [types/names-small-letter.kz](../corpus/types/names-small-letter.kz)
```kurz
// a type parameter, an enum and a flags type may start with a small letter, and the name of a type's parameter is free behind the type
item Same<item>(item x) => x

item Last<item>(List<item> xs) {
    mut item last = xs[0]
    for x in xs {
        last = x
    }

    return last
}

data holder<value>(value Held) {
    pub value Get() => Held
}

enum side { Left, Right }

flags rights { Read, Write }

int Of(side s) => match s {
    side.Left => 3
    side.Right => 4
}

rights all = rights.Read | rights.Write
value = holder(all.Has(rights.Write) ? 7 : 0)
print(Same(2))
print(Last([1, 3, 5]))
print(Of(side.Left))
print(value.Get())
```

Case: [data/enum.kz](../corpus/data/enum.kz)
```kurz
enum Plan { Free, Pro }

void Show(Plan p) {
    match p {
        Plan.Free => print("free")
        Plan.Pro => print("pro")
    }
}

Show(Plan.Free)
Show(Plan.Pro)
print(Plan.Free == Plan.Pro)
```

Case: [data/enum-match-not-exhaustive.kz](../corpus/data/enum-match-not-exhaustive.kz)
```kurz
enum Plan { Free, Pro }

void Show(Plan p) {
    match p {
        Plan.Free => print("free")
    }
}

Show(Plan.Pro)
```

Case: [data/enum-arm-after-every-value.kz](../corpus/data/enum-arm-after-every-value.kz)
```kurz
enum Plan { Free, Pro }

void Show(Plan p) {
    match p {
        Plan.Free => print("free")
        Plan.Pro => print("pro")
        Plan other => print(other)
    }
}

Show(Plan.Pro)
```

Case: [data/enum-empty-arm.kz](../corpus/data/enum-empty-arm.kz)
```kurz
enum Never {}

void Show(Never n) {
    match n {
        Never x => print(x)
    }
}

print("declared")
```

Case: [data/enum-empty-else.kz](../corpus/data/enum-empty-else.kz)
```kurz
enum Never {}

void Show(Never n) {
    match n {
        else => print(1)
    }
}

print("declared")
```

Case: [data/enum-empty.kz](../corpus/data/enum-empty.kz)
```kurz
enum Never {}

void Show(Never n) {
    match n {
    }
}

print("declared")
```

Case: [data/enum-union-arms.kz](../corpus/data/enum-union-arms.kz)
```kurz
enum Plan { Free = 1, Pro = 2 }

void Show(int n) {
    match Plan.From(n) {
        Plan.Free => print("free")
        Plan.Pro => print("pro")
        Invalid => print("invalid")
    }
}

Show(2)
Show(7)
Show(1)
```

### D13 (decided, §4) Flags

`flags Access { Read, Write, Run }` declares a type whose values are sets of the listed names. It
gives what `[Flags]` and `HasFlag` give in C#. Each name is one bit, and the compiler numbers the
bits in order unless the declaration writes the number (D19). A name alone, `Access.Read`, is the
set that holds that name. `set.Has(Access.Read)` is `true` when the set holds the name. A set is not
one case, so a `match` cannot list it case by case. Such a `match` is the compile error `syntax`
(E4), the one id for text no rule gives a meaning; a parser cannot tell it from a `match` on an
enum, so the check is the type checker's (against an id of its own, `match-on-flags`, the rejected
option). The error is at the line of the `match`, as the case expects, the line E4 gives every error
only the type checker can see. How
sets are combined is D17; the case tests a set of one name. Two sets of one `flags` type are equal
under `==` when they hold the same names, which is the same number (D19), and `!=` when they do not;
a set is the key of a map, hashed by its number, and a field that holds a set counts in the `==` of
a `data` value (D3). Sets have no order: `<`, `<=`, `>` and `>=` on two sets are `type-mismatch`
(T18), and so is a sort by a set (X8) (§4). `==` and `!=` on sets of two `flags` types, or on a set
and a value of another type, are `type-mismatch` (T18) as well (§4). A nullable form of the set's
type and `null` are no other type there: `==` and `!=` with them are lifted as with every nullable
value (N10), so that `s == null` and `s == Access.Read` compile for an `Access? s` (§4). In a
generic function's copy for a set, `<` on two values of its type parameter is this `type-mismatch`
too, as T33 says of the arm `TypeKind.Enum`, the kind of a `flags` type.

Case: [data/flags.kz](../corpus/data/flags.kz)
```kurz
flags Access { Read, Write, Run }

p = Access.Read
print(p.Has(Access.Read))
print(p.Has(Access.Write))
```

Case: [data/flags-match.kz](../corpus/data/flags-match.kz)
```kurz
flags Access { Read, Write, Run }

p = Access.Read
match p {
    Access.Read => print("read")
    else => print("other")
}
```

Case: [data/flags-equal.kz](../corpus/data/flags-equal.kz)
```kurz
flags Access { Read, Write, Run }

a = Access.Read | Access.Write
b = Access.Write | Access.Read
print(a == b)
print(a != b)
print(a == Access.Read)
mut names = Map<Access, string>()
names[a] = "read and write"
print(names[b] ?? "none")
print(names[Access.Run] ?? "none")
```

Case: [data/flags-order.kz](../corpus/data/flags-order.kz)
```kurz
flags Access { Read, Write, Run }

print(Access.Read < Access.Write)
```

Case: [data/flags-equal-two-types.kz](../corpus/data/flags-equal-two-types.kz)
```kurz
flags Access { Read, Write }
flags Mode { Fast, Slow }

print(Access.Read == Mode.Fast)
```

### D25 (assumed, §4) Attributes before a field, a case and a value

A field of a `data` type's primary constructor carries attributes in the form of C#'s, `data User([Key] int Id, string Name)`. Any package declares one, and generic code reads it while the program compiles,
with nothing left of it when the program runs (§4). *(assumed, §4: what C# does, read for the form.)* An
attribute is a `data` type that derives from `Attribute`, `data KeyAttribute : Attribute`, and the name in the brackets is the type's without the `Attribute` at its end, so that `[Key]` leaves the name `Key` to
the limit (T19). A field carries several as `[Key, Shown]` or as `[Key] [Shown]`, and a derived type's field from the base carries those that the base writes (D7). Generic code asks a field for one with
`f.Has<KeyAttribute>()` (T33). A name that no attribute has is `unknown-name` at its line (V10), `[KeyAttribute]` with the end written out, which C# reads too, and a type `Key` without that end among them, so
that an attribute is written in one way; a type of that name that does not derive from `Attribute` is `type-mismatch`, and the same attribute twice before one field is `redeclared`. An attribute whose type has
fields holds values, as C#'s does: `[Column("id", Width: 10)]` is the construction `ColumnAttribute("id", Width: 10)`, its arguments by their places and by name, a field left out taking its default (D11), and
generic code reads the value with `f.Attribute<ColumnAttribute>()` (T33) (§4). *(assumed, §4, with the build: each value is a constant, as that of a default is, else `default-not-constant` at the attribute's
line (F12); `[Column]` is the construction without an argument, and a wrong one has the error of a construction, at the attribute's line: `argument-mismatch` for a field without a default that gets no value, a
value too many, a name that no field has and two values for one field (D11), and `type-mismatch` for a value of another type (T1); the value of an attribute whose type has no fields is its bare name, so that
`[Key()]` is `syntax` (D8).)* A case of a named union (D22) carries attributes too, before the case in the union's declaration, `union Payment([DataId(Number: 1)] Card, Cash)` (§4), and generic code reads them
in a loop over `T.Cases` (T33); the same attribute twice before one case is `redeclared`, as before one field *(assumed, §4, with the build)*. A value of an `enum` carries attributes too, before the value in
its declaration, `enum State { Open, [DataId(Name: "in_progress")] InProgress }` (§4), and generic code reads them in a loop over `T.Values` (T33); so does a name of a flags type (D13), and the same attribute
twice before one of either is `redeclared` *(assumed, §4, with the build)*. `Attribute` is a name every file sees (W1). What else carries an attribute is open (§14), and one before anything else is `syntax`.

Case: [data/attribute-value.kz](../corpus/data/attribute-value.kz)
```kurz
data NoteAttribute(string Text) : Attribute

enum State {
    Open,
    [DataId(Name: "in_progress")] InProgress,
    [Note("for good")] Closed,
}

void Show<T>() {
    for v in T.Values {
        text = v.Attribute<DataIdAttribute>()?.Name ?? (v.Has<NoteAttribute>() ? "{v.Name}, {v.Attribute<NoteAttribute>()?.Text ?? ""}" : "stays")
        print("{v.Name}: {text}")
    }
}

Show<State>()
```

Case: [data/attribute-value-twice.kz](../corpus/data/attribute-value-twice.kz)
```kurz
data NoteAttribute(string Text) : Attribute

enum State {
    Open,
    [Note("for good")]
    [Note("for a day")] Closed
}

print(State.Open)
```

Case: [data/attribute.kz](../corpus/data/attribute.kz)
```kurz
data KeyAttribute : Attribute

data User([Key] int Id, string Name)
data Book(string Title, [Key] string Isbn)
data Note(string Text)

string KeyOf<T>(T row) {
    for f in T.Fields {
        if f.Has<KeyAttribute>() {
            return "{f.Name} = {f.Get(row)}"
        }
    }

    return "no key"
}

print(KeyOf(User(7, "Ann")))
print(KeyOf(Book("Kurz", "978")))
print(KeyOf(Note("milk")))
```

Case: [data/attribute-derived.kz](../corpus/data/attribute-derived.kz)
```kurz
data IndexAttribute : Attribute
data KeyAttribute : IndexAttribute
data ShownAttribute : Attribute

data User(
    [Key] [Shown] int Id,
    [Index, Shown] string Email,
    [Shown]
    string Name)
data Admin(int Level) : User

void Show<T>() {
    for f in T.Fields {
        print("{f.Name}: {f.Has<IndexAttribute>()} {f.Has<KeyAttribute>()}")
    }
}

Show<User>()
Show<Admin>()
```

Case: [types/type-cases.kz](../corpus/types/type-cases.kz)
```kurz
data NoteAttribute(string Text) : Attribute

data Card(string Number)
data Cash(int Amount)
union Payment([Note("by card")] Card, [Note("in notes and coins")] Cash, string)

void Describe<T>() {
    const assert(T.Cases.Count(c => c.Has<NoteAttribute>()) > 0, "no case of {T} has a note")
    for c in T.Cases {
        print("{c.Name}: {c.Attribute<NoteAttribute>()?.Text ?? "no note"}")
    }
}

string Held<T>(T value) {
    for c in T.Cases {
        match value {
            c.Type held => return "{c.Name}: {held}"
            else => {}
        }
    }
    return "none"
}

string Names<T>() {
    mut names = List<string>()
    for c in T.Cases {
        names.Add(c.Name)
    }
    return string.Join(", ", names)
}

Describe<Payment>()
print(Held<Payment>(Cash(3)))
// the order after the first is no part of the type, so they come by their names
print(Names<string | int | bool>())
```

Case: [data/attribute-unknown.kz](../corpus/data/attribute-unknown.kz)
```kurz
data KeyAttribute : Attribute

data User([Kye] int Id, string Name)

print(User(1, "Ann").Id)
```

Case: [data/attribute-twice.kz](../corpus/data/attribute-twice.kz)
```kurz
data KeyAttribute : Attribute

data User([Key, Key] int Id, string Name)

print(User(1, "Ann").Id)
```

Case: [data/attribute-no-attribute.kz](../corpus/data/attribute-no-attribute.kz)
```kurz
data KeyAttribute

data User([Key] int Id, string Name)

print(User(1, "Ann").Id)
```

Case: [data/attribute-values.kz](../corpus/data/attribute-values.kz)
```kurz
enum Weight { Plain, Bold }

data ColumnAttribute(string Name, int Width = 80) : Attribute
data StyleAttribute(Weight As = Weight.Plain) : Attribute

data User([Column("id", Width: 10)] int Id, [Column("name")] [Style(Weight.Bold)] string Name, [Style] int Age)

void Show<T>() {
    for f in T.Fields {
        text = match f.Attribute<ColumnAttribute>() {
            null => "no column"
            ColumnAttribute c => "{c.Name}, {c.Width} wide"
        }
        bold = (f.Attribute<StyleAttribute>()?.As ?? Weight.Plain) == Weight.Bold
        print("{f.Name}: {text}{(bold ? ", Bold" : "")}")
    }
}

void Count<T>() {
    // what an attribute holds is known while the program compiles, so that a count and a `const assert` read it
    const assert(T.Fields.Count(f => f.Attribute<ColumnAttribute>()?.Name == null) < 2, "{T} has two fields without a column")
    wide = T.Fields.Count(f => (f.Attribute<ColumnAttribute>()?.Width ?? 0) > 20)
    print("{wide} of {T.Fields.Count(f => f.Attribute<ColumnAttribute>() != null)} columns are wide")
}

Show<User>()
Count<User>()
```

Case: [data/attribute-values-derived.kz](../corpus/data/attribute-values-derived.kz)
```kurz
data StoredAttribute(string As) : Attribute
data CountedAttribute(long From = 1) : StoredAttribute

data User([Counted("id")] int Id, [Stored("name")] string Name, int Age)

void Show<T>() {
    for f in T.Fields {
        stored = f.Attribute<StoredAttribute>() // a `[Counted]` is a `StoredAttribute` too
        place = stored == null ? "stored under no name" : "stored in {stored.As}"
        counted = f.Attribute<CountedAttribute>()
        print(counted == null ? "{f.Name} is {place}" : "{f.Name} is {place}, from {counted.From} on")
    }
}

Show<User>()
```

Case: [data/attribute-values-missing.kz](../corpus/data/attribute-values-missing.kz)
```kurz
data ColumnAttribute(string Name, int Width = 80) : Attribute

// `Name` has no default value, so the brackets give it one
data User([Column] int Id)

print(User(1).Id)
```

Case: [data/attribute-values-not-constant.kz](../corpus/data/attribute-values-not-constant.kz)
```kurz
data ColumnAttribute(string Name) : Attribute

string Named() {
    return "id"
}

// the build keeps what an attribute holds, and a call runs in the program
data User([Column(Named())] int Id)

print(User(1).Id)
```

Case: [data/attribute-values-two.kz](../corpus/data/attribute-values-two.kz)
```kurz
data IndexAttribute : Attribute
data KeyAttribute : IndexAttribute
data OtherAttribute : IndexAttribute

data User([Key] [Other] int Id)

// both attributes of `Id` are an `IndexAttribute`, and the read gives one
void Show<T>() {
    for f in T.Fields {
        print(f.Attribute<IndexAttribute>() == null)
    }
}

Show<User>()
```

Case: [data/attribute-values-bare.kz](../corpus/data/attribute-values-bare.kz)
```kurz
data KeyAttribute : Attribute

// `KeyAttribute` has no fields, so its value is the bare name
data User([Key()] int Id)

print(User(1).Id)
```

### D26 (decided, §4) The name and the number of a field in other data

`DataId` of the standard library says what a field is called where a value leaves the program: its name is the field's key in a text format, as JSON, and its number the field's id in a numbered one, as the one of `Binary` (H15) and Protocol
Buffers, where C# has `[JsonPropertyName]`, `[DataMember]` and `[Column]` for the two (§4). A field gives the one that its formats read, or both: `[DataId("email")]`, `[DataId(Number: 3)]`, `[DataId("email", 3)]` (§4). Two fields of
one type with one name or one number are a compile error. A case of a named union has its number so too, in the union's declaration, `union
Payment([DataId(Number: 1)] Card, [DataId(Number: 2)] Invoice)`. *(assumed, §4, with the build: a case takes a name too, as a field does; the error is `data-id`, at the second of the two fields, and the fields that a
type has from its base count (D7), so that an error between the two types stands at the derived one, and two cases of one union with one name or one number are the same error, at the second; a `DataId` with neither a name nor a number is
`data-id` too, and so is a number that is not from 1 to 536870911, the range of Protocol Buffers' field numbers, whose own 19000 to 19999 are numbers here as any other; only names written in a `DataId` are compared, so that
`[DataId("Name")] int Id` beside a field `string Name` without one is no error, and the empty text is a name as any other; `DataId` is declared as any attribute is, `data DataIdAttribute(string? Name = null, int? Number = null) : Attribute`
(D25), a name every file sees (W1), and a type that derives from it is held to the same.)* A value of an `enum` has a name so as well, `[DataId(Name: "in_progress")] InProgress`, for a format that writes a value as text (§4). *(assumed, §4,
with the build: two values of one `enum`, or two names of one flags type, with one name or one number are `data-id` at the second, as two fields are; the number of a value stands in its own declaration, `InProgress = 3` (D18), and one that
a `DataId` gives is refused by `Binary` (H15).)*

Case: [data/data-id.kz](../corpus/data/data-id.kz)
```kurz
data Person([DataId(Number: 1)] int Id, [DataId("e-mail", 2)] string Email)
data Admin([DataId(Number: 3)] string Name, [DataId("level")] int Level, string Note) : Person

string Say(int? number, string? name) {
    if number == null {
        return name ?? "none"
    }

    return name == null ? "{number}" : "{number}, {name}"
}

void Show<T>() {
    for f in T.Fields {
        id = f.Attribute<DataIdAttribute>()
        print("{f.Name}: {Say(id?.Number, id?.Name)}")
    }
}

Show<Admin>()
```

Case: [data/data-id-number.kz](../corpus/data/data-id-number.kz)
```kurz
data Person([DataId(Number: 1)] int Id)
// the base's `Id` has the number 1 in each value of `Admin`
data Admin([DataId("name", 1)] string Name) : Person

print(Admin(1, "Ann").Name)
```

Case: [data/data-id-union.kz](../corpus/data/data-id-union.kz)
```kurz
data Card(string Number)
data Cash(int Amount)

union Payment([DataId(Number: 1)] Card, [DataId(Number: 1)] Cash)

Payment paid = Cash(3)
print(paid)
```
Case: [data/data-id-name.kz](../corpus/data/data-id-name.kz)
```kurz
data User(
    [DataId("id")] int Id,
    [DataId("id", 2)] string Name)

print(User(1, "Ann").Name)
```

Case: [data/data-id-empty.kz](../corpus/data/data-id-empty.kz)
```kurz
data User([DataId] int Id)

print(User(1).Id)
```

Case: [data/data-id-range.kz](../corpus/data/data-id-range.kz)
```kurz
// the numbers of fields start at 1
data User([DataId(Number: 0)] int Id)

print(User(1).Id)
```

Case: [data/data-id-value-twice.kz](../corpus/data/data-id-value-twice.kz)
```kurz
enum State {
    Open,
    [DataId("in_progress")] InProgress,
    Closed,
    [DataId("in_progress")] Waiting
}

print(State.Open)
```

### D14 (decided, §8) The fields of a primary constructor can be read from outside

A field that is declared in a primary constructor can be read wherever its type is visible, as
the positional members of a C# record can. It is the exception to F9, which makes a member
private to its type unless it says `pub`: without it every such field would carry `pub`. Whether
it can be assigned from outside its type is not a question of privacy but of M4, D4 and K2, which
hold from inside and from outside alike: a `mut` field of a class instance through every
reference, a field of a `data` value through a `mut` variable, and nothing else. The case under
N9 that assigns `a.Email = null` from a top-level function relies on this. *(proposed reading)*

Case: [data/declare.kz](../corpus/data/declare.kz)

### D15 (assumed, §4) Never equal across types

A value of a derived `data` type never equals a value of its base type, whatever their fields
hold. Two values of the derived type are equal when all their fields are, those of the base
included (D3).

Case: [data/inherit-equality.kz](../corpus/data/inherit-equality.kz)
```kurz
data User(int Id, string Name)
data Admin(int Level) : User

bool Same(User a, User b) => a == b

print(Same(Admin(1, "Ann", 3), Admin(1, "Ann", 3)))
print(Same(Admin(1, "Ann", 3), User(1, "Ann")))
```

Case: [data/body-inherit-http-error-equal.kz](../corpus/data/body-inherit-http-error-equal.kz)
```kurz
data Coded(int Code) : HttpError

HttpError e = Coded(HttpKind.Status, "teapot", 418)
print(e == HttpError(HttpKind.Status, "teapot"))
```

Case: [data/inherit-generic.kz](../corpus/data/inherit-generic.kz)

### D16 (assumed, §4) The body of a `data` type

A `data` type takes its methods between braces after its constructor, in the form of a class body (K7), but for a property, which §14 leaves open. A `data` type that derives from another, or that another derives from, takes `virtual` and `override` in its body as a class does (K7) (§4); an `override` is `mut` exactly when the method it overrides is, else `override-mut` (§4); a type derived from one with a body holds each type's fields of the primary constructor and of the body together, the base's first, in `==`, the hash and the text (H2); a `with` on a value of a base that holds a value of a derived type gives a value of the derived type, every field of its body computed again (H3), and of the body of every type of its chain, in the order of a construction, the derived type's first, the result's static type the receiver's *(assumed, §4: that order and that type)* *(assumed, §4: the rest as a class's: an override takes `pub` as written; a method of a derived type with the name and the parameter types of a base's `pub` method and no `override` is `hides-member`, an `override` of a method neither `virtual` nor `override` `override-without-virtual`, as is an `override` in a type without a base from which another derives, which overrides nothing, and one with another return type `override-return-type`; a field of a derived type's body named like a field of a base, a private one among them, or a `pub` method of a base's body, a method of it named like a field of a base that it sees, one of a primary constructor or a `pub` one of a body, and a field of its primary constructor named like a field of a base's body, a private one among them, or a `pub` method of a base's body, are `redeclared` (V9), a clash of two fields since the text of a value writes every field of its chain by its name, a private one among them (B6), so that the fields of a chain take one name each, and a clash of a field and a method, that clash assumed in its own right and not read from a class's rules (§14 leaves open whether a member of a derived class named like a member of its base is `redeclared` or hides it where K7 does not settle it: K7 refuses a property named like a field of a base, reads a method named like a method of a base's body by the rules of an override and hides by nothing a method of a base the class cannot see), since a value of the derived type holds every field of its chain, as a class holds its base's fields, so that a field of a base that the derived type sees is a member the derived type's value holds, which takes a name in the chain, and a field and a method of one type clash as within a single body (B10), while a private method of a base's body is no member that the derived type holds, and a private field of a base's body is no name for a method of the derived type (§4); and a method of it named like a method of a base's body is read by the rules of an override, `hides-member` and its kin (K7); the initializers of a derived type's body run before its base's, in a class's order, so that an initializer of a derived type reads the fields of every primary constructor, which the construction gives first, and the fields of its own body above it, and a field of a base's body is no name there (V10); a private member of a base's body is visible to the base alone (F9), and a member of a derived type's body, and a field of its primary constructor, may take the name of a private method of a base's body, which it does not see, assumed in its own right, since §14 leaves open whether a member of a derived class named like a member of its base is `redeclared`, K7 holding only that a method of a base the class cannot see is hidden by nothing; and the text of a value is that of the type it holds when the program runs, its own `Text()` or the nearest one a base's body declares, else A3's; the cost is a branch on the number of the type a value holds at each call of a `virtual` method that a type derived from the receiver's overrides, and at each `==`, each hash, each `with` and each text of a value of a type another derives from, and that a private field added to a base's body, or renamed there, which the base alone sees (F9), can break a type derived from it in another package that declares a field of that name, which `kurz release` does not count as breaking, since it compares the `pub` surface with the last release and a private field is no part of it (an assumed reading of §13), so that a release it passes as not breaking can stop such a type from compiling)*; a method of a derived type's body may take the name of a private field of a base's body, which only the base sees (F9), as C# lets a method of a derived class take the name of a base's private field with no warning, while a field of the derived type's body or of its primary constructor named so stays `redeclared` (§4, against the clash, `redeclared`, at the cost that a private field added to a base's body, or renamed there, can break a type derived from it in another package that declares a method of that name, which `kurz release` does not count as breaking; the cost is a method that takes a name a field of the body cannot) *(assumed, §4: that inside the base's body the name reads the base's field, and that a call of the name on a value of the derived type outside that body calls the method)*; a field declared in the body is a field as one of the primary constructor is, in `==`, the hash and the
text (§4), and in `with` what B4 make it, computed again and never named; and a `static` method of the body is read as one of a class body is (K7, K18, K19) (§4): `Money.Of(3)` calls it by the type's name and `Of(3)` inside the type, and it takes no value, so that a field, a method of a value or `this` in it, a method of a value named through the type and a `static` method named through a value are `static-mismatch` (K19), `mut` on it is `syntax`, since it has no value to change (M5), and one named `Text` gives the type no text (A5) *(assumed, §4: K7 read for a `data` type)*. A `data` type that derives from none and from which none derives takes `virtual` and `override` as a class without a base and from which none derives does: a `virtual` method there is a method of the type that nothing overrides, and an `override` there overrides nothing, `override-without-virtual` (K7) *(assumed, §4: the rules of a class read for a type outside any relation of inheritance)*. A field of the body is written `Type Name = value`, `pub` before it where code outside the type reads it (F9) and `mut` where it is assigned, and has an initializer: one without `=` is `field-unassigned` (§4). The initializer reads the fields of the primary constructor and those of the body above it (B2), and runs once, when the value is made, by a construction or `T.Make` (B3); a field below it, a method of a value of the type and `this` are `unknown-name` there, as in the default of a class's field (K7) *(assumed, §4)*. `with` computes the fields of the body again from the copy's fields (B4), and a `with` that names one is `assign-immutable` (§4). The text of one type writes them after the fields of its primary constructor, in the order of their declaration (B5) *(assumed, §4: within one type, a reading of B5 beside H2)*, one without `pub` among them (B6), which code outside the type reads nowhere else: a read of it there is `not-visible` (F9), and an assignment of it there is `not-visible` too, with `mut` or without; where it has no `mut`, this is the error and not `assign-immutable`, since its access is read before the assignment, as C# reports a private field's access before its `readonly` *(assumed, §4: the assignment and that order)*. The text of a derived type writes each type's fields together, the base's first (H2). A field of the body without `mut` is given by its initializer alone, so an assignment of it, or of a field of the value it holds, inside its type, or outside it where it is `pub`, is `assign-immutable`, in a `mut` method too; a `mut` method called on it, or on a path of fields through it, and a `mut` argument that names either are `mut-required`, and a write of an item of the list or of an entry of the map it holds and an output of an `asm` into it (R11) are `assign-immutable` *(assumed, §4)*; one with `mut` is assigned by a `mut` method (B7), and through a `mut` variable as D4 lets a field of the primary constructor be, inside its type, or outside it where it is `pub` too *(assumed, §4)*. A field of the body that holds an instance of a class takes what a field of the primary constructor may (B9), and one named like a field above it, a method or a parameter is `redeclared` (V9) (B10). A method without `mut` changes nothing of the value it was called on: an assignment of a field in it, or of a field on a path of fields from it, is `assign-immutable`, and a call of a `mut` method on its value or on such a path, a call of a `mut` method of its type by its name alone and a field passed as `mut` are `mut-required`. A `mut` method is called on a `mut` variable, on a path of `data` fields from one and on a `mut` field of an instance (M5), and on an item of a list, `xs[0].Increment()`, which changes the item in the list (M9; §4); on a value of a map it is `nullable-unchecked`, since `m[key]` is a `V?` (N2), and `m[key]?.Increment()` changes the entry *(assumed, §4)*. Its value is what its call takes as `mut` (M7), so a read of that value that the call's arguments still hold is `changed-while-held`, but for one of a field of an instance (M7). Its call takes its receiver, the place of its value, before its arguments (F12), but for a place on a path of fields from a variable or from `this`, on a path through an item of a list, in a value a field of an instance holds, and an item's or an entry's after `?.` (N5), which is found once they ran, a block on the way that another value holds copied then, so that a copy an argument's call stored stays as it was (M3, M4), but in the instance that stood on the way before them, so that an argument that replaces the instance leaves the call its place in the old one, an argument that takes the variable, the list or the map such a place after `?.` is read from as `mut` being `changed-while-held` for every type of value (M7), and an argument that reads an item, an entry, the list or the map beside a method on an item or an entry, `units[0]?.Hit(units[1])`, keeping what it read, whether or not it is the item the method changes, where the whole list or map costs a copy of its block (M3) *(assumed, §4)*, and a `mut` method on a `mut` field of an instance writes into the place its call took: where an argument replaces the instance that held the field, into that field of the old instance, and where an argument assigns the field itself, into the new value, as C# writes through `ref this` (§4). The cost is a write into an instance the path no longer
holds, which a later read through the path does not see, with no error. A member of the library that changes a list, a map, a `TextBuilder` or a hasher in such a field is a `mut` method too, so that `one.Ns.Add(Reset(mut one))` writes into the list of the instance its call took, and an assignment, `one.Ns[0] = Reset(mut one)`, finds its place after its value (M4) *(assumed, §4: that those rules hold of these members, whose call counts the instance only where an argument, or an index on the way, runs code that can give that place another one)*. *(assumed, §4: that the call holds a count of the instance whose field it took, from before its arguments to the end of the statement, so that an argument that replaces the instance does not free the place the call writes into, at the cost of a count taken and given back for each such call; that it holds so too the block, the list or the map in which the place on a path, of an item or of an entry stands, and each one that such a one stands in, where a field of an instance or a `mut` parameter names the value, so that a method whose own body has that value replaced, or changes the length of the list or the map (M3), goes on in the one its call took, at that cost and at the cost of what it writes from then on, lost with no error; that a `mut` method whose own body assigns the field its call took reads and writes after that the new value, as an argument that assigns the field does, while what it wrote before that goes with the value the assignment replaced, at the cost of those writes, lost with no error; and that an argument that reaches the receiver's place through an instance of a class, `b` in `b.D.Reset(b)`, holds that instance and not the value of its field, so that it is no read `changed-while-held` names, at the cost of a method that reads its argument's field and sees it change while it writes through its receiver, but for a copy that it keeps, which holds the value it was made from (M3), the aliasing that error refuses where a read holds the value itself)* A `mut` method on a value that may be `null`, `w.One?.Gone(w)` (N5), goes on in the value it was called on where code it runs sets that place to `null`, and what it writes after that is lost, with no error (§4). The cost: such a call writes its place down in a block it allocates and frees, and an assignment to a place of such a type asks the heap's list of those blocks, which holds its open files and sockets too: one test where the list is empty, and else a read of each. *(assumed, §4: that the method goes on in the new value where the place is given one during the call, after a `null` too, what it wrote in between lost; that a value around the place given another one whose place is `null` is such an assignment; and that a program in which no such call can meet such an assignment pays none of it)* A method takes no name of a field of its type, and inside a method a parameter or a variable takes no name of a member of its type (`redeclared`, V9), and a `Text()` without `pub` gives no text to `print`, an interpolation or `string.Join` (X6), inside its type too (`not-visible`, A9) *(assumed, §4: those readings)*.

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

Case: [values/mut-method-past-instance-replaced.kz](../corpus/values/mut-method-past-instance-replaced.kz)
```kurz
// the value of a `mut` method stands past a field of an instance, in a `data` value or in an item of a list there: an argument that gives the
// variable or the item another instance leaves the call its place in the old one, as it does for a method on the instance's own field
data P(List<int> Ns) {
    pub mut void Up(int n) {
        Ns.Add(n)
    }
}

data Pair(P Left, int N)

class Cell {
    pub mut Pair D = Pair(P([1]), 2)
    pub mut List<P> Ps = [P([1])]
}

int Reset(mut Cell c) {
    c = Cell()
    return 5
}

int ResetAll(mut List<Cell> cells) {
    cells = [Cell()]
    return 5
}

mut one = Cell()
mut old = one
one.D.Left.Up(Reset(mut one))
print("{old.D.Left.Ns} {one.D.Left.Ns}")

old = one
one.Ps[0].Up(Reset(mut one))
print("{old.Ps[0].Ns} {one.Ps[0].Ns}")

mut all = [Cell()]
old = all[0]
all[0].D.Left.Up(ResetAll(mut all))
print("{old.D.Left.Ns} {all[0].D.Left.Ns}")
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

Case: [data/mut-method-argument-keeps.kz](../corpus/data/mut-method-argument-keeps.kz)
```kurz
// what an argument's call stores of the value stays as it was, though the method changes a field in a block the two shared: on a path
// from a variable, on one from `this`, on one through a value that may be `null`, and a list at the end of a path
data Inner(int N) {
    pub mut void Bump(int k) {
        N = N + k
    }
}

data Outer(Inner In, List<int> Items, Outer? Tail) {
    pub mut void Run(Holder h) {
        In.Bump(Stored(h))
    }

    int Stored(Holder h) {
        h.Saved = this
        return 5
    }
}

class Holder(mut Outer Saved)

int Keep(Holder h, Outer o) {
    h.Saved = o
    return 5
}

box = Holder(Outer(Inner(100), [1], null))
mut x = Outer(Inner(1), [1], Outer(Inner(2), [2], null))
x.In.Bump(Keep(box, x))
print("{x.In.N} {box.Saved.In.N}")
x.Run(box)
print("{x.In.N} {box.Saved.In.N}")
x.Tail?.In.Bump(Keep(box, x))
print("{x.Tail?.In.N} {box.Saved.Tail?.In.N}")
x.Items.Add(Keep(box, x))
print("{x.Items} {box.Saved.Items}")
```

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

Case: [data/body-fields.kz](../corpus/data/body-fields.kz)
```kurz
data Order(int Price, int Count) {
    pub int Total = Price * Count
    string Note = "{Total} in all"
}

o = Order(3, 2)
print(o)
print(o.Total)
p = o with { Price = 5 }
print(p)
print(o == Order(3, 2))
print(o == p)
```

Case: [data/body-field-mut.kz](../corpus/data/body-field-mut.kz)
```kurz
data Counter(int Start) {
    pub mut int Count = Start

    pub mut void Increment() {
        Count = Count + 1
    }
}

mut c = Counter(5)
c.Increment()
c.Increment()
print(c)
print(c with { Start = 1 })
```

Case: [data/body-field-with.kz](../corpus/data/body-field-with.kz)
```kurz
data Order(int Price, int Count) {
    pub int Total = Price * Count
}

o = Order(3, 2)
p = o with { Total = 5 }
print(p)
```

Case: [data/body-field-unassigned.kz](../corpus/data/body-field-unassigned.kz)
```kurz
data Order(int Price, int Count) {
    pub int Total
}

print(Order(3, 2))
```

Case: [data/body-field-not-mut.kz](../corpus/data/body-field-not-mut.kz)
```kurz
data Counter(int Start) {
    pub int Count = Start

    pub mut void Increment() {
        Count = Count + 1
    }
}

mut c = Counter(5)
c.Increment()
print(c)
```

Case: [data/body-field-mut-method.kz](../corpus/data/body-field-mut-method.kz)
```kurz
data Counter(int N) {
    pub mut void Add() {
        N = N + 1
    }
}

data Pair(int K) {
    pub Counter First = Counter(K)

    pub mut void Both() {
        First.Add()
    }
}

mut p = Pair(1)
p.Both()
print(p)
```

Case: [data/method-changes-list.kz](../corpus/data/method-changes-list.kz)
```kurz
data Shelf(List<string> Titles, Map<string, int> Loans) {
    pub mut void Take(string title) {
        Titles.Add(title)
        this.Loans[title] = Titles.Count
    }

    pub mut void Tidy() {
        Titles.RemoveAt(0)
        Titles.Insert(1, "Persuasion")
        Titles[1] = "Middlemarch"
        Loans.Remove("Persuasion")
    }
}

mut shelf = Shelf(["Dune"], Map<string, int>())
before = shelf
shelf.Take("Emma")
shelf.Tidy()
print(shelf)
print(before)
print(shelf.Titles.Count)
```

Case: [data/method-changes-path.kz](../corpus/data/method-changes-path.kz)
```kurz
data Lines(List<string> Items)

void Raise(mut int total, int price) {
    total = total + price
}

void Put(mut List<string> to, string item) {
    to.Add(item)
}

data Order(Lines Lines, int Total) {
    pub mut void Buy(string item, int price) {
        Lines.Items.Add(item)
        Raise(mut Total, price)
    }

    pub mut void Pass(string item, int price) {
        Put(mut Lines.Items, item)
        Raise(mut this.Total, price)
    }
}

mut order = Order(Lines(["tea"]), 0)
before = order
order.Buy("milk", 2)
order.Pass("sugar", 4)
print(order)
print(before)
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

Case: [types/generic-type-table-in-place.kz](../corpus/types/generic-type-table-in-place.kz)
```kurz
data Table<K, T>((K) => string Text, Map<string, int> At, List<T> Rows) {
    pub mut void Put(K key, T row) {
        text = Text(key)
        at = At[text]
        if at == null {
            At[text] = Rows.Count
            Rows.Add(row)
            return
        }

        Rows[at] = row
    }

    pub T? Get(K key) {
        at = At[Text(key)]
        return at == null ? null : Rows[at]
    }

    pub mut void DropFirst() {
        Rows.RemoveAt(0)
    }

    pub int Count() => Rows.Count
}

data User(string Name, int Age)
data Shop(Table<int, User> Users)

mut shop = Shop(Table<int, User>(k => "n{k}", Map<string, int>(), List<User>()))
shop.Users.Put(7, User("Ann", 40))
shop.Users.Put(8, User("Bob", 30))
before = shop
shop.Users.Put(7, User("Ann", 41))
print(shop.Users.Get(7))
print(before.Users.Get(7))
print(shop.Users.Count())
print(shop.Users.Get(9) == null)
shop.Users.DropFirst()
print(shop.Users.Rows)
```

Case: [data/body-field-private.kz](../corpus/data/body-field-private.kz)
```kurz
data Order(int Price, int Count) {
    int Total = Price * Count
}

o = Order(3, 2)
print(o.Total)
```

Case: [data/body-field-private-assigned.kz](../corpus/data/body-field-private-assigned.kz)
```kurz
data Order(int Price, int Count) {
    mut int Total = Price * Count
}

mut o = Order(3, 2)
o.Total = 1
```

Case: [data/body-field-private-immutable-assigned.kz](../corpus/data/body-field-private-immutable-assigned.kz)
```kurz
data Order(int Price, int Count) {
    int Total = Price * Count
}

mut o = Order(3, 2)
o.Total = 1
```

Case: [data/body-field-later.kz](../corpus/data/body-field-later.kz)
```kurz
data Order(int Price, int Count) {
    pub int Total = Price * Count + Fee
    pub int Fee = 1
}

print(Order(3, 2))
```

Case: [types/type-fields-body.kz](../corpus/types/type-fields-body.kz)
```kurz
data Order(int Price, int Count) {
    pub int Total = Price * Count
    string Note = "{Total} in all"
}

void ShowFields<T>(T value) {
    for f in T.Fields {
        print("{f.Name} = {f.Get(value)}")
    }
}

T Remake<T>(T value) => T.Make(f => f.Get(value))

ShowFields(Order(3, 2))
print(Remake(Order(5, 2)))
```

Case: [types/type-fields-in-constructor.kz](../corpus/types/type-fields-in-constructor.kz)
```kurz
data Rect(int Width, int Height) {
    pub int Area = Width * Height
}

data Base(string Id, string Mail = "none")
data Derived(int N = 3) : Base

// The constructor takes `Width` and `Height`, and the body computes `Area`, which has an initializer and no default value
string Names<T>(bool all) {
    mut names = List<string>()
    for f in T.Fields {
        if f.InConstructor || all {
            names.Add(f.Name)
        }
    }
    return string.Join(", ", names)
}

// The constructor of `Derived` takes the fields it inherits, with their defaults
void Defaults<T>() {
    for f in T.Fields {
        if f.InConstructor && f.HasDefault {
            print("{f.Name} = {f.Default}")
        }
    }
}

print("insert {Names<Rect>(false)}")
print("show {Names<Rect>(true)}")
Defaults<Rect>()
Defaults<Derived>()
```

Case: [data/text-with-parameters.kz](../corpus/data/text-with-parameters.kz)
```kurz
data Price(int Cents) {
    pub string Text(string unit) => "{Cents} {unit}"
}

class Shop {
    pub string Text<T>(T item) => "shop and a value"

    pub string Text() => "shop"
}

p = Price(5)
print(p)
print(p.Text("euro"))
print([p])
print(Shop())
print(Shop().Text(3))
```

Case: [data/text-declared.kz](../corpus/data/text-declared.kz)
```kurz
data User(int Id, string Name) {
    pub string Text() => "{Name} ({Id})"
}

u = User(1, "Ann")
print(u)
print("got {u}")
```

Case: [values/mut-method-place.kz](../corpus/values/mut-method-place.kz)
```kurz
data D(int N, string S) {
    pub mut void Add(int k) {
        N = N + k
        S = "{S}+"
    }
}

class Inner(mut D V)
class H(mut Inner In)

int Replace(H h) {
    h.In = Inner(D(5, "new{2}"))
    return 1
}

top = H(Inner(D(1, "old{1}")))
old = top.In
top.In.V.Add(Replace(top))
print(top.In.V.N)
print(top.In.V.S)
print(old.V.N)
print(old.V.S)
```

Case: [values/mut-method-field-assigned.kz](../corpus/values/mut-method-field-assigned.kz)
```kurz
data D(int N, string S) {
    pub mut void Add(int k) {
        N = N + k
        S = "{S}+"
    }
}

class Inner(mut D V)

int SetV(Inner i) {
    i.V = D(7, "set{1}")
    return 1
}

box = Inner(D(1, "old{1}"))
box.V.Add(SetV(box))
print(box.V.N)
print(box.V.S)
```

Case: [data/body-inherit.kz](../corpus/data/body-inherit.kz)
```kurz
data Shape(int W, int H) {
    pub int Area = W * H

    pub virtual string Kind() => "shape"

    pub string Size() => "{W} by {H}"
}

data Box(int D) : Shape {
    pub int Volume = W * H * D

    pub override string Kind() => "box"
}

string Describe(Shape s) => "{s.Kind()} {s.Area}"

b = Box(2, 3, 4)
print(b)
print(b.Area)
print(b.Volume)
print(Describe(b))
print(Describe(Shape(1, 5)))
Shape wide = b
t = wide with { W = 5 }
print(t)
print(t == Box(5, 3, 4))
print(Box(6, 3, 1).Size())
```

Case: [data/body-inherit-order.kz](../corpus/data/body-inherit-order.kz)
```kurz
int Note(string s, int v) {
    print("{s} {v}")
    return v
}

data A(int X) {
    pub int P = Note("base", X)
}

data B(int Y) : A {
    pub int Q = Note("own", Y)
}

print(B(1, 2))
```

Case: [data/body-inherit-mut.kz](../corpus/data/body-inherit-mut.kz)
```kurz
data Counter(int N) {
    pub virtual mut void Bump() {
        N = N + 1
    }

    pub int Doubled() => N * 2
}

data Twice(int K) : Counter {
    pub override mut void Bump() {
        N = N + 2
    }
}

mut Counter c = Twice(1, 7)
c.Bump()
print(c)
print(c.Doubled())
mut d = Counter(0)
d.Bump()
print(d)
print(Twice(5, 1).Doubled())
```

Case: [data/body-override-mut.kz](../corpus/data/body-override-mut.kz)
```kurz
data Counter(int N) {
    pub virtual mut void Bump() {
        N = N + 1
    }
}

data Fixed(int K) : Counter {
    pub override void Bump() {
        print(K)
    }
}

print(Fixed(1, 2))
```

Case: [values/mut-method-body-assigned.kz](../corpus/values/mut-method-body-assigned.kz)
```kurz
data D(int N, string S) {
    pub mut void Reset(Inner b) {
        keep = S
        N = N + 100
        b.V = D(5, "r1")
        N = N + 1
        S = "{S}+{keep}"
    }
}

class Inner(mut D V)

box = Inner(D(1, "x"))
box.V.Reset(box)
print(box.V.N)
print(box.V.S)
```

Case: [data/body-inherit-defaults.kz](../corpus/data/body-inherit-defaults.kz)
```kurz
data A(int X = 3) {
    pub int P = X + 100
}

data B(int Y = 7) : A {
    pub int Q = Y * 2
}

print(B())
print(B(1))
print(B(1, 2))
print(B(Y: 5))
```

Case: [data/body-override-nothing.kz](../corpus/data/body-override-nothing.kz)
```kurz
data Shape(int W) {
    pub override string Kind() => "shape"
}

data Box(int D) : Shape

print(Box(1, 2).Kind())
```

Case: [data/body-inherit-private-name.kz](../corpus/data/body-inherit-private-name.kz)
```kurz
data A(int X) {
    int Own() => X + 10

    pub int Shown() => Own()
}

data B(int Y) : A {
    pub int Own = Y

    pub int Twice() => Own * 2
}

data C(int Z) : A {
    pub int Own() => Z * 100
}

b = B(1, 2)
print(b)
print(b.Own)
print(b.Twice())
print(b.Shown())
c = C(1, 3)
print(c.Own())
print(c.Shown())
A held = c
print(held.Shown())
```

Case: [data/body-virtual-alone.kz](../corpus/data/body-virtual-alone.kz)
```kurz
data A(int X) {
    pub virtual int Get() => X + 1

    pub int Twice() => Get() * 2
}

a = A(3)
print(a.Get())
print(a.Twice())
```

Case: [data/body-inherit-http-error-equal.kz](../corpus/data/body-inherit-http-error-equal.kz)

Case: [data/body-inherit-http-error-with.kz](../corpus/data/body-inherit-http-error-with.kz)

Case: [data/body-inherit-private-field-method.kz](../corpus/data/body-inherit-private-field-method.kz)
```kurz
data A(int X) {
    int Hidden = X + 1

    pub int Shown() => Hidden
}

data B(int Y) : A {
    pub int Hidden() => Y

    pub int Twice() => Hidden() * 2
}

b = B(1, 5)
print(b)
print(b.Hidden())
print(b.Shown())
print(b.Twice())
```

Case: [data/body-inherit-private-field-field.kz](../corpus/data/body-inherit-private-field-field.kz)
```kurz
data A(int X) {
    int Hidden = X + 1
}

data B(int Y) : A {
    pub int Hidden = Y
}

print(B(1, 2))
```

Case: [data/body-inherit-private-method-method.kz](../corpus/data/body-inherit-private-method-method.kz)
```kurz
data A(int X) {
    int Hidden() => X + 1

    pub int Shown() => Hidden()
}

data B(int Y) : A {
    pub int Hidden() => Y
}

b = B(1, 5)
print(b.Hidden())
print(b.Shown())
```

Case: [http/http-error-derived.kz](../corpus/http/http-error-derived.kz)
```kurz
data Coded(int Code) : HttpError {
    pub override string Text() => "{Code} {Detail}"
}

data Plain(int Code) : HttpError

data Tagged(string Tag) : Coded

HttpError e = Coded(HttpKind.Status, "teapot", 418)
print(e)
print(e.Text())
print(e.Detail)
print(Plain(HttpKind.Protocol, "short", 1))
HttpError t = Tagged(HttpKind.Status, "clash", 409, "twice")
print(t)
print(t.Text())
```

Case: [data/static-method.kz](../corpus/data/static-method.kz)
```kurz
data Money(int Cents) {
    pub int Fee = Rate(2)

    static int Rate(int units) => units * 100

    pub static Money Of(int units) => Money(Rate(units))

    pub static Money | Invalid Parse(string text) {
        cents = int.Parse(text) else {
            ParseError => return Invalid
        }

        return Money(cents)
    }

    pub int With(int units) => Cents + Fee + Rate(units)
}

print(Money.Of(3).Cents)
print(Money(50).With(3))
print(Money.Parse("25") else { Invalid => Money(0) })
match Money.Parse("much") {
    Money m => print(m)
    Invalid => print("no amount")
}
```

Case: [data/static-method-generic.kz](../corpus/data/static-method-generic.kz)
```kurz
data KeyAttribute : Attribute

data User([Key] int Id, string Name)
data Town([Key] string Name)

data Ref<V>(V.FieldType<KeyAttribute> Key) {
    pub static Ref<V> To(V row) {
        for f in V.Fields {
            match f.Has<KeyAttribute>() {
                true => return Ref<V>(f.Get(row))
                false => { }
            }
        }

        throw "a row without a key"
    }

    pub static Ref<V> To(V.FieldType<KeyAttribute> id) => Ref<V>(id)
}

ann = Ref.To(User(7, "Ann"))
print(ann.Key)
print(Ref.To<Town>("Graz").Key)
print(ann == Ref.To<User>(7))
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

Case: [data/static-method-generic-given.kz](../corpus/data/static-method-generic-given.kz)
```kurz
data KeyAttribute : Attribute

data User([Key] int Id, string Name)

data Ref<V>(V.FieldType<KeyAttribute> Key) {
    pub static Ref<V> To(V.FieldType<KeyAttribute> id) => Ref<V>(id)
}

// the key of a `User` is an `int`
print(Ref.To<User>("7").Key)
```

Case: [data/static-method-text.kz](../corpus/data/static-method-text.kz)
```kurz
data Money(int Cents) {
    // a `static` method named `Text` gives the type no text, since it takes no value
    pub static string Text() => "euros"
}

print(Money(5))
print(Money.Text())
```

Case: [data/static-method-field.kz](../corpus/data/static-method-field.kz)
```kurz
data Money(int Cents) {
    // a `static` method runs on no value, so there is no `Cents` in it
    pub static Money Of(int units) => Money(units * 100)
    pub static int Units() => Cents / 100
}

print(Money.Units())
```

Case: [data/static-method-on-value.kz](../corpus/data/static-method-on-value.kz)
```kurz
data Money(int Cents) {
    pub static Money Of(int units) => Money(units * 100)
}

print(Money(5).Of(3))
```

Case: [data/static-method-value-method.kz](../corpus/data/static-method-value-method.kz)
```kurz
data Money(int Cents) {
    pub int Units() => Cents / 100
}

print(Money.Units())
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

Case: [data/no-fields-body.kz](../corpus/data/no-fields-body.kz)

Case: [data/method-named-as-the-library.kz](../corpus/data/method-named-as-the-library.kz)
```kurz
// a method of a `data` type may have the name of a type or a function that every file sees: in the type the name alone is the method, and
// after the value's `.` it is as well
data Row(int N) {
    pub int IoKind() => N * 2
    pub int Invalid(int more) => IoKind() + more + N * 2
    pub int ParseKind() => 1
}

r = Row(2)
print(r.IoKind())
print(r.Invalid(4))
print(r.ParseKind())
```

Case: [data/method-named-bytes.kz](../corpus/data/method-named-bytes.kz)
```kurz
data Row(int N) {
    pub int Bytes() => N
    pub string Text() => "{Bytes()}"
}

data Wide(int N) {
    pub int Bytes(int more = 0) => N + more
    pub string Text() => "{Bytes()} {Bytes(3)} {Bytes(more: 4)}"
}

print(Row(2).Text())
print(Wide(2).Text())
```

### D17 (decided, §4) How sets of flags are combined

Sets of flags (D13) are combined with the bit operators, as in C# (T22). `a | b` holds the names
of both sets, `a & b` the names they share, and `a ^ b` the names that exactly one of them
holds. `set & ~Access.Write` takes a name out. Every `flags` type has the name `None` for the
set that holds nothing. `set.Has(other)` is `true` when the set holds every name of `other`, as
`HasFlag` is in C#. The record marks as *(assumed)* what `~set` is on its own: the names of the
type that the set does not hold. The case uses `~` only under `&`, where that reading and the
bits of C# give the same set.

Case: [data/flags-combine.kz](../corpus/data/flags-combine.kz)
```kurz
flags Access { Read, Write, Run }

p = Access.Read | Access.Write
print(p.Has(Access.Read))
print(p.Has(Access.Run))
print(p.Has(Access.Read | Access.Write))
print(p.Has(Access.Read | Access.Run))
q = p & ~Access.Write
print(q.Has(Access.Write))
print(q.Has(Access.Read))
print(Access.None.Has(Access.Read))
r = p ^ Access.Read
print(r.Has(Access.Write))
print(r.Has(Access.Read))
```

Case: [memory/static-mut-flags.kz](../corpus/memory/static-mut-flags.kz)
```kurz
flags Access { R = 4, W = 8 }

static mut Access one = Access.W
static mut Access joined = Access.R | Access.W
static mut Access rest = ~Access.R & ~Access.W

raw {
    print(one)
    print(joined)
    print(rest)
    one = one | Access.R
    print(one)
}
```

### D18 (decided, §4) The number of an `enum` value

A declaration writes the number of a value after `=`: `enum Plan { Free = 1, Pro = 2 }`. The two
directions are members of the type. `Plan.Pro.Number` is the number of a value, an `int`, and
`Plan.From(2)` is the value of a number, which it takes as an `int`, since a number is an `int` (D20). Its
result is `Plan | Invalid`: a number that no value has is an outcome (O1), not an exception. `Plan(2)`,
the form §4 sets aside, is `syntax` *(assumed: as §4 marks it)*. `Plan.From` read as a value, `f =
Plan.From`, is `syntax`, as every function of a type read so is, a name that cannot stand as a value (F11)
(§6). `Invalid` is a `data` type without fields that every file sees, declared before the file's own
types, so that a file's own `data Invalid` is `redeclared` (V9); an arm names it as it names any case type
(C4) (§4). Two values of an enum compare with `<`, `<=`, `>` and `>=` by their numbers, as C# compares
them: with `Free = 2` and `Pro = 1`, `Plan.Free > Plan.Pro` is `true` (§4). A value of an enum is a
constant, which a default can be (F12) *(assumed: as §4 marks it)*. What a declaration that breaks the
shape gets, and an order of values without numbers, is D20. Generic code makes a value from its number by
the type parameter, `T.From(n)` (T33).

Case: [data/enum-number.kz](../corpus/data/enum-number.kz)
```kurz
enum Plan { Free = 1, Pro = 2 }

print(Plan.Pro.Number)
match Plan.From(1) {
    Plan p => print(p == Plan.Free)
    Invalid => print("invalid")
}
match Plan.From(7) {
    Plan p => print(p == Plan.Free)
    Invalid => print("invalid")
}
```

Case: [data/enum-call.kz](../corpus/data/enum-call.kz)
```kurz
enum Plan { Free = 1, Pro = 2 }

print(Plan(2))
```

Case: [data/invalid-redeclared.kz](../corpus/data/invalid-redeclared.kz)
```kurz
data Invalid

print(Invalid)
```

Case: [data/enum-order-negative.kz](../corpus/data/enum-order-negative.kz)
```kurz
enum Level { High = 1, Low = -1 }

print(Level.Low < Level.High)
print(Level.High < Level.Low)
```

Case: [data/enum-order.kz](../corpus/data/enum-order.kz)
```kurz
enum Plan { Free = 2, Pro = 1 }

bool Below(Plan a, Plan b) {
    return a < b
}

print(Plan.Free > Plan.Pro)
print(Below(Plan.Free, Plan.Pro))
print(Below(Plan.Pro, Plan.Free))
```

### D27 (decided, §4) A type that stands for its one field

`[DataValue]` before the one field of a `data` type says that data which leaves the program has the value of that field alone where a value of the type
stands: `data UserId([DataValue] long Value)` is written as its `long` by `Binary` (H15) and by the package `json`, and not as a value with a field in it, as
Rust's serde writes a type with `#[serde(transparent)]` (§4). So a field that held a `long` may get a type of its own, and both releases read each other's
bytes. A type with another field beside that one is an error at the call, `const-assert-failed` (T37). *(assumed, §4, with the build: a
field that may be `null` is that error too, since its `null` and that of a `UserId?` would be the same bytes; a `DataId` (D26) before the same field is not
read; `DataValue` is declared as any attribute is, `data DataValueAttribute : Attribute` (D25), a name every file sees (W1).)*

Case: [hashing/binary-stands-for.kz](../corpus/hashing/binary-stands-for.kz)
```kurz
// one release stored the numbers and the texts themselves, and the next one gives each a type of its own
data OldOrder([DataId(Number: 1)] long Id, [DataId(Number: 2)] List<string> Tags, [DataId(Number: 3)] long? Next)

data OrderId([DataValue] long Value)

data Tag([DataValue] string Text)

data Order([DataId(Number: 1)] OrderId Id, [DataId(Number: 2)] List<Tag> Tags, [DataId(Number: 3)] OrderId? Next)

data Small([DataValue] int Value)

data SmallOrder([DataId(Number: 1)] Small Id)

data Root([DataValue] List<Root> Under)

string Shown<T>(Bytes bytes) => match Binary.Read<T>(bytes) {
    BinaryError e => e.Text()
    Invalid => "invalid"
    T read => "{read}"
}

old = Binary.Write(OldOrder(7, ["new", "paid"], null))
print("{old.Count} bytes, the same as before: {Binary.Write(Order(OrderId(7), [Tag("new"), Tag("paid")], null)) == old}")
print(Shown<Order>(old))
print(Shown<OldOrder>(Binary.Write(Order(OrderId(7), [Tag("new"), Tag("paid")], OrderId(8)))))
mut counts = Map<long, int>()
counts[7] = 2
print(Shown<Map<OrderId, int>>(Binary.Write(counts)))
print(Shown<SmallOrder>(old))
print(Shown<Root>(Binary.Write(Root([Root([])]))))
```

Case: [hashing/binary-stands-for-two.kz](../corpus/hashing/binary-stands-for-two.kz)
```kurz
data User([DataValue, DataId(Number: 1)] long Id, [DataId(Number: 2)] string Name)

// a type stands for its one field, and `User` has two
print(Binary.Write(User(7, "Ann")))
```

Case: [hashing/binary-stands-for-null.kz](../corpus/hashing/binary-stands-for-null.kz)
```kurz
data Note([DataValue, DataId(Number: 1)] string? Text)

data Order([DataId(Number: 1)] Note? Note)

print(Binary.Write(Order(Note(null)))) // an order without a note would be the same bytes
```

### D20 (decided, §4) Numbers that do not fit the shape of D18

A declaration that writes the same number for two values, one that writes a number for some values and not for all, and a
use of `.Number` or `From` on an `enum` whose declaration writes no number are the compile error `enum-number`. The
alternative, C#'s, lets two values share a number and makes them equal, which gives `From` a value nobody can predict;
the error keeps D12's "a value has a number only where one is written" simple. As Rust reads a declaration, a value's
name written twice is `redeclared`; a number is a constant expression, a negative one and one folded from literals (T18)
among them; and an enum without values is a type. A number's type is `int`, where Rust's is `isize` (§4), so that one
past the range of an `int` is `constant-overflow`, a literal without a suffix, which takes the type `int` there (L10),
and a folded one (T6) alike. A value may be named `Number` or `From`, the names of D18's two members, as Rust compiles a
value of either name, and the place of the name tells which is meant: `Plan.From(2)`, a call, is D18's conversion and
`Plan.From` the value, while `p.Number` on a value is its number and `Plan.Number` on the type the value (§4). A
comparison with `<`, `<=`, `>` or `>=` of values of an enum whose declaration writes no number is `enum-number`, and so
is a number that is not a constant expression, while a constant of another type gets the error a value of that type gets
where an `int` is required (T1): `type-mismatch` for `1.5` or `"two"`, `narrowing-conversion` for `5L` and `sign-mix` for
`2u` *(assumed: as §4 marks them)*. The text of a number that is not a constant says so, then the rule: "the number of
`Pro` is no constant: a name's number is a constant expression of type `int`, a literal or literals that T6 folds (D20)"
(§4).

Case: [data/enum-number-twice.kz](../corpus/data/enum-number-twice.kz)
```kurz
enum Plan { Free = 1, Pro = 1 }

print(Plan.Pro.Number)
```

Case: [data/enum-number-some.kz](../corpus/data/enum-number-some.kz)
```kurz
enum Plan { Free = 1, Pro }

print(Plan.Free.Number)
```

Case: [data/enum-number-none.kz](../corpus/data/enum-number-none.kz)
```kurz
enum Plan { Free, Pro }

print(Plan.Pro.Number)
```

Case: [data/enum-order-no-number.kz](../corpus/data/enum-order-no-number.kz)
```kurz
enum Plan { Free, Pro }

print(Plan.Free < Plan.Pro)
```

Case: [data/enum-value-twice.kz](../corpus/data/enum-value-twice.kz)
```kurz
enum Plan { Free, Pro, Free }

print(Plan.Pro)
```

Case: [data/enum-value-member-name.kz](../corpus/data/enum-value-member-name.kz)
```kurz
enum Plan { Free = 1, From = 2, Number = 3 }

void Show(int n) {
    match Plan.From(n) {
        Plan.From => print("from")
        Plan p => print(p)
        Invalid => print("invalid")
    }
}

print(Plan.From)
print(Plan.Number.Number)
Show(2)
Show(7)
```

Case: [data/enum-number-negative.kz](../corpus/data/enum-number-negative.kz)
```kurz
enum Level { High = 1, Low = -1 }

print(Level.Low.Number)
```

Case: [data/enum-number-folded.kz](../corpus/data/enum-number-folded.kz)
```kurz
enum Level { Low = 1, High = 2 + 3 }

print(Level.High.Number)
```

Case: [data/enum-empty.kz](../corpus/data/enum-empty.kz)

Case: [data/enum-from-no-number.kz](../corpus/data/enum-from-no-number.kz)
```kurz
enum Plan { Free, Pro }

print(Plan.From(1))
```

Case: [data/enum-number-not-constant.kz](../corpus/data/enum-number-not-constant.kz)
```kurz
int Two() => 2
enum Plan { Free = 1, Pro = Two() }

print(Plan.Pro)
```

Case: [data/enum-number-type.kz](../corpus/data/enum-number-type.kz)
```kurz
enum Plan { Free = 1, Pro = "two" }

print(Plan.Pro)
```

Case: [data/enum-number-real.kz](../corpus/data/enum-number-real.kz)
```kurz
enum Plan { Free = 1, Pro = 1.5 }

print(Plan.Free)
```

Case: [data/enum-number-long.kz](../corpus/data/enum-number-long.kz)
```kurz
enum Plan { Free = 1, Pro = 5L }

print(Plan.Pro)
```

Case: [data/enum-number-unsigned.kz](../corpus/data/enum-number-unsigned.kz)
```kurz
enum Plan { Free = 1, Pro = 2u }

print(Plan.Pro)
```

Case: [data/enum-number-past-int.kz](../corpus/data/enum-number-past-int.kz)
```kurz
enum Plan { Free = 1, Pro = 2147483648 }

print(Plan.Pro.Number)
```

### D19 (assumed, §4) The number of a set of flags

The number of a set of flags is written and read as the number of an `enum` value is (D18). A
declaration can write the number of each name, which is the value of its bit, as in C#:
`flags Access { Read = 1, Write = 2, Run = 4 }`. Without written numbers the names get 1, 2, 4
and so on, in their order. `set.Number` is the sum of the numbers the set holds.
`Access.From(5)` is the set with that number, and `Invalid` when the number has a bit that no
name has. A number written for a name that is not one bit (`0`, `3`), a bit written for two
names and a name `None`, which D17 gives every flags type, are the compile error `flags-number`.
*(proposed)*

A declaration that writes a number for some names and not for all, and a number that is not a
constant expression, are `flags-number` too, as D20 says of an `enum`; so is a declaration of more
than 31 names, one for each bit of an `int` below its sign, whose names are counted before their
numbers are read, so that it is one `flags-number`, at its 32nd name, whether it writes numbers or
not, however many names follow (§4). `From` and `Has` take arguments named `number` and `flag` (D11).
A flags type without names is a type, whose one set is `None` (§4). A declaration of 32 names that
also writes a wrong number gets that one `flags-number` alone, at its 32nd name (§4), a number of
another type or outside the range of an `int` among the wrong numbers, with no `type-mismatch`,
`narrowing-conversion`, `sign-mix` or `constant-overflow` (§4).
A negative number is `flags-number`, `-4` and `-2147483648` among them, the
minus before a literal being part of the literal (L17) (§4).

The rest of a declaration is read as D20 reads an `enum`'s. In a declaration of at most 31 names, a number
that is no constant is `flags-number` before its type is read, `Write = Two()` with `long Two()` among them,
as D20 reads an `enum`'s (§4), and its text says so, then the rule: "the number of `Write` is no constant: a
name's number is a constant expression of type `int`, a literal or literals that T6 folds (D19)" (§4). In a
declaration of at most 31 names, a constant's type and range are read before its bit: a constant of another
type gets the error a value of that type gets where an `int` is required (T1), whether or not its value is
one bit, `type-mismatch` for `1.5` or `"two"`, `narrowing-conversion` for `5L` and `3L` and `sign-mix` for
`2u` and `3u`, and a number outside the range of an `int` is `constant-overflow` (L10, T6), `2147483648`, the
bit of the sign, among them, while a negative number inside it is `flags-number`. A call on the type by any
name other than `From`, `Access.Has(x)` and `Access.Number(...)` among them, is `unknown-name` (V10) whatever
names the type declares, since a flags type's one function is `From` (§4).

A name may be `From`, `Number` or `Has`, and the place of the name tells which is meant:
`Access.From(5)`, a call, is the conversion and `Access.From` the set, `s.Has(x)` the test and
`Access.Has` the set, `s.Number` on a set its number and `Access.Number` on the type the set.
*(proposed)*

Case: [data/flags-number-type.kz](../corpus/data/flags-number-type.kz)
```kurz
flags Access { Read = 1, Write = "two" }

print(Access.Write)
```

Case: [data/flags-number-long.kz](../corpus/data/flags-number-long.kz)
```kurz
flags Access { Read = 1, Write = 2L }

print(Access.Write)
```

Case: [data/flags-number-unsigned.kz](../corpus/data/flags-number-unsigned.kz)
```kurz
flags Access { Read = 1, Write = 2u }

print(Access.Write)
```

Case: [data/flags-number-past-int.kz](../corpus/data/flags-number-past-int.kz)
```kurz
flags Access { Read = 1, Write = 2147483648 }

print(Access.Write.Number)
```

Case: [data/flags-number-negative.kz](../corpus/data/flags-number-negative.kz)
```kurz
flags Sign { Low = 1, High = -2147483648 }

print(Sign.Low)
```

Case: [data/flags-number-order.kz](../corpus/data/flags-number-order.kz)
```kurz
flags Access { Read = 1, Write = 3L }

print(Access.Write)
```

Case: [data/flags-number-minus.kz](../corpus/data/flags-number-minus.kz)
```kurz
flags Sign { Low = 1, High = -4 }

print(Sign.Low)
```

Case: [data/flags-number-not-constant.kz](../corpus/data/flags-number-not-constant.kz)
```kurz
long Two() => 2L

flags Access { Read = 1, Write = Two() }

print(Access.Read)
```

Case: [data/flags-type-call.kz](../corpus/data/flags-type-call.kz)
```kurz
flags Access { Read, Write }

print(Access.Has(Access.Read))
```

Case: [data/flags-type-call-declared.kz](../corpus/data/flags-type-call-declared.kz)
```kurz
flags Access { Read, Has }

print(Access.Has(Access.Read))
```

Case: [data/flags-number-count-first.kz](../corpus/data/flags-number-count-first.kz)
```kurz
flags Many {
    F1 = 3, // not one bit, a number error the count comes before
    F2 = 2,
    F3 = 4,
    F4 = 8,
    F5 = 16,
    F6 = 32,
    F7 = 64,
    F8 = 128,
    F9 = 256,
    F10 = 512,
    F11 = 1024,
    F12 = 2048,
    F13 = 4096,
    F14 = 8192,
    F15 = 16384,
    F16 = 32768,
    F17 = 65536,
    F18 = 131072,
    F19 = 262144,
    F20 = 524288,
    F21 = 1048576,
    F22 = 2097152,
    F23 = 4194304,
    F24 = 8388608,
    F25 = 16777216,
    F26 = 33554432,
    F27 = 67108864,
    F28 = 134217728,
    F29 = 268435456,
    F30 = 536870912,
    F31 = 1073741824,
    F32 = 1 // the bit 1, held by no name of one bit: F1's 3 is not one bit
}

print(Many.F2)
```

Case: [data/flags-number-count-type.kz](../corpus/data/flags-number-count-type.kz)
```kurz
flags Many {
    F1 = 3L,
    F2 = 2,
    F3 = 4,
    F4 = 8,
    F5 = 16,
    F6 = 32,
    F7 = 64,
    F8 = 128,
    F9 = 256,
    F10 = 512,
    F11 = 1024,
    F12 = 2048,
    F13 = 4096,
    F14 = 8192,
    F15 = 16384,
    F16 = 32768,
    F17 = 65536,
    F18 = 131072,
    F19 = 262144,
    F20 = 524288,
    F21 = 1048576,
    F22 = 2097152,
    F23 = 4194304,
    F24 = 8388608,
    F25 = 16777216,
    F26 = 33554432,
    F27 = 67108864,
    F28 = 134217728,
    F29 = 268435456,
    F30 = 536870912,
    F31 = 1073741824,
    F32 = 1
}

print(Many.F2)
```

Case: [data/flags-number-count-unsigned.kz](../corpus/data/flags-number-count-unsigned.kz)
```kurz
flags Many {
    F1 = 3u, // sign-mix in a declaration of at most 31 names, its type read before its bit
    F2 = 2,
    F3 = 4,
    F4 = 8,
    F5 = 16,
    F6 = 32,
    F7 = 64,
    F8 = 128,
    F9 = 256,
    F10 = 512,
    F11 = 1024,
    F12 = 2048,
    F13 = 4096,
    F14 = 8192,
    F15 = 16384,
    F16 = 32768,
    F17 = 65536,
    F18 = 131072,
    F19 = 262144,
    F20 = 524288,
    F21 = 1048576,
    F22 = 2097152,
    F23 = 4194304,
    F24 = 8388608,
    F25 = 16777216,
    F26 = 33554432,
    F27 = 67108864,
    F28 = 134217728,
    F29 = 268435456,
    F30 = 536870912,
    F31 = 1073741824,
    F32 = 1
}

print(Many.F2)
```

Case: [data/flags-number-count-real.kz](../corpus/data/flags-number-count-real.kz)
```kurz
flags Many {
    F1 = 1.5, // type-mismatch in a declaration of at most 31 names, its type read before its bit
    F2 = 2,
    F3 = 4,
    F4 = 8,
    F5 = 16,
    F6 = 32,
    F7 = 64,
    F8 = 128,
    F9 = 256,
    F10 = 512,
    F11 = 1024,
    F12 = 2048,
    F13 = 4096,
    F14 = 8192,
    F15 = 16384,
    F16 = 32768,
    F17 = 65536,
    F18 = 131072,
    F19 = 262144,
    F20 = 524288,
    F21 = 1048576,
    F22 = 2097152,
    F23 = 4194304,
    F24 = 8388608,
    F25 = 16777216,
    F26 = 33554432,
    F27 = 67108864,
    F28 = 134217728,
    F29 = 268435456,
    F30 = 536870912,
    F31 = 1073741824,
    F32 = 1
}

print(Many.F2)
```

Case: [data/flags-number-count-many.kz](../corpus/data/flags-number-count-many.kz)
```kurz
flags Many {
    F1,
    F2,
    F3,
    F4,
    F5,
    F6,
    F7,
    F8,
    F9,
    F10,
    F11,
    F12,
    F13,
    F14,
    F15,
    F16,
    F17,
    F18,
    F19,
    F20,
    F21,
    F22,
    F23,
    F24,
    F25,
    F26,
    F27,
    F28,
    F29,
    F30,
    F31,
    F32,
    F33
}

print(Many.F2)
```

Case: [data/flags-not-one-bit.kz](../corpus/data/flags-not-one-bit.kz)
```kurz
flags Access { Read = 1, Write = 3 }

print(Access.Write.Number)
```

Case: [data/flags-number.kz](../corpus/data/flags-number.kz)
```kurz
flags Access { Read, Write, Run }

p = Access.Read | Access.Run
print(p.Number)
match Access.From(3) {
    Access a => print(a.Has(Access.Write))
    Invalid => print("invalid")
}
match Access.From(8) {
    Access a => print(a.Has(Access.Write))
    Invalid => print("invalid")
}
```

Case: [data/flags-number-own-name.kz](../corpus/data/flags-number-own-name.kz)
```kurz
// a name's number is an `int` of one bit, and no set of the type's own names
flags Access { Read = 1, Write = 2, Both = Access.Read | Access.Write }

print(Access.Read)
```

Case: [memory/static-mut-flags.kz](../corpus/memory/static-mut-flags.kz)
