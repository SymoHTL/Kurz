# 10. Control flow

### C1 (decided, §8) `if`

`if condition { }`. The condition needs no parentheses, and `if (x > 5) {` compiles all the same, since an expression in parentheses is an expression like any other (against an id of its own for the parentheses, which would put a special case into the parser for one
spelling). The braces are always required, and the block opens on the line of the condition: a statement in place of the block, and a `{` on the next line, which L2 ends the statement before and L4 does not continue it to, are the compile error `braces-required`
(against continuing the statement onto the `{`, a fourth exception to L2). Both are reported where the block should have opened, the line where the condition ends: a block that is missing or opens on the next line is an error of the whole `if`, which E1 reports on the
line of the condition, and the case with the `{` on its own line expects that line; for a condition over several lines that is its last line, where the two readings, the construct's first
line and the line where its header ends, part. The same error is raised wherever a block that a construct takes opens on the next line or is replaced by a statement, at the line where the block should
have opened: the last line of the header of a `while` or a `for`, the line of the `match` or of the call an `else` follows, the line of the word `else` or `raw`, the line of the name or the word for the body of a `class`, `data`, `interface`, `enum` or `flags` or the
braces of `with`, the first line of the signature for the body of a function outside a type body or of a constructor, and the line of its name for the block of a test *(assumed in §11: a reading of the build)*. The list names the constructs this reference has cases or
rules for; the rule holds for every other block of the record, an `attempt` or `retry` block, an actor body and the block of `every ... run` among them, at the line where the words before the block end. It is raised too wherever other text stands where a block's `{`
opens, at the line where the block should have opened, in the place of `syntax` *(proposed: a reading of the build)*, and a test's parameters in parentheses after its name among it, at the line of its name, as for its block *(assumed in §11: a reading of the build)*.
The clauses `requires` and `ensures` of a function, a method or a constructor are its contracts (I1, I4): they stand on the line where its parameters end, a constructor's after its `: this(...)` or `: base(...)`, a condition running on past a line that ends in an
operator (L4), and the body opens on the line where the last condition ends. A clause on a line of its own, a constructor's clause before its `:`, and a `{` on the line after the clauses are `braces-required` at the first line of the signature for a function outside a
type body and at the constructor's first line for a constructor, the lines this rule's list gives their bodies, where the clauses end the signature on a later line too, and such a clause on a line of its own gets a second error, since no clause stands there for the
reader of that line: it is read on its own, `syntax` at its line *(assumed in §13: a reading of the build)*. A method's signature that ends its line is the bodiless form of an interface member (K7), so that a clause on the next line and a `{` on the line after its
clauses are `syntax` at their lines *(assumed in §13: a reading of the build)*. A method signature inside a type body that ends its line is the bodiless form of an interface member (K7), so its `{` on the next line is `syntax` (E4).

Case: [control/brace-next-line-if-multiline.kz](../corpus/control/brace-next-line-if-multiline.kz)
```kurz
x = 7
if x > 5 &&
    x < 10
{
    print(x)
}
// the condition runs over two lines, so the missing block is reported at its last line (C1)
```
Case: [control/brace-next-line-while.kz](../corpus/control/brace-next-line-while.kz)
```kurz
mut i = 0
while i < 3
{
    i = i + 1
}
print(i)
// the block of a `while` opens on the next line: the error stands at the line where the header ends (C1)
```
Case: [control/brace-next-line-function.kz](../corpus/control/brace-next-line-function.kz)
```kurz
int Add(int a,
    int b)
{
    return a + b
}
print(Add(1, 2))
// the parameters run over two lines and the body opens on the line after them: the error stands at the first line of the signature (C1)
```

Case: [control/brace-next-line-method.kz](../corpus/control/brace-next-line-method.kz)
```kurz
data Total(int Sum) {
    pub int Plus(int n)
    {
        return Sum + n
    }
}

print(Total(1).Plus(2))
// a method's signature that ends its line is the form of an interface's member, so the `{` on the next line starts no member (C1)
```

Case: [control/if.kz](../corpus/control/if.kz)
```kurz
x = 7
if x > 5 {
    print("big")
}
```

Case: [control/braces-required.kz](../corpus/control/braces-required.kz)
```kurz
x = 7
if x > 5 print(x)
```

Case: [control/if-parenthesized.kz](../corpus/control/if-parenthesized.kz)
```kurz
x = 7
if (x > 5) {
    print("big")
}
```

Case: [control/brace-next-line.kz](../corpus/control/brace-next-line.kz)
```kurz
x = 7
if x > 5
{
    print("big")
}
```

### C2 (assumed, §8) `else`

`else` and `else if` follow the closing brace on the same line, with the meaning they have in C#.

Case: [control/else.kz](../corpus/control/else.kz)
```kurz
int Sign(int n) {
    if n > 0 {
        return 1
    } else if n < 0 {
        return -1
    } else {
        return 0
    }
}

print(Sign(5))
print(Sign(-5))
print(Sign(0))
```

Case: [control/else-if-long.kz](../corpus/control/else-if-long.kz)
```kurz
// a chain of 64 `else if`, each `if` alone in the `else` of the one before it, so that a compiler that reads the chain by recursion goes a
// level deeper for each
n = 65
if n == 0 {
    print("0")
} else if n == 1 {
} else if n == 2 {
} else if n == 3 {
} else if n == 4 {
} else if n == 5 {
} else if n == 6 {
} else if n == 7 {
} else if n == 8 {
} else if n == 9 {
} else if n == 10 {
} else if n == 11 {
} else if n == 12 {
} else if n == 13 {
} else if n == 14 {
} else if n == 15 {
} else if n == 16 {
} else if n == 17 {
} else if n == 18 {
} else if n == 19 {
} else if n == 20 {
} else if n == 21 {
} else if n == 22 {
} else if n == 23 {
} else if n == 24 {
} else if n == 25 {
} else if n == 26 {
} else if n == 27 {
} else if n == 28 {
} else if n == 29 {
} else if n == 30 {
} else if n == 31 {
} else if n == 32 {
} else if n == 33 {
} else if n == 34 {
} else if n == 35 {
} else if n == 36 {
} else if n == 37 {
} else if n == 38 {
} else if n == 39 {
} else if n == 40 {
} else if n == 41 {
} else if n == 42 {
} else if n == 43 {
} else if n == 44 {
} else if n == 45 {
} else if n == 46 {
} else if n == 47 {
} else if n == 48 {
} else if n == 49 {
} else if n == 50 {
} else if n == 51 {
} else if n == 52 {
} else if n == 53 {
} else if n == 54 {
} else if n == 55 {
} else if n == 56 {
} else if n == 57 {
} else if n == 58 {
} else if n == 59 {
} else if n == 60 {
} else if n == 61 {
} else if n == 62 {
} else if n == 63 {
} else if n == 64 {
} else {
    print("none of 0 to 64")
}
```

### C3 (assumed, §8) A condition is a `bool`

A condition has the type `bool`. Any other type is the compile error `type-mismatch`, as in C#:
a number or a nullable value is not a condition.

Case: [control/condition-must-be-bool.kz](../corpus/control/condition-must-be-bool.kz)
```kurz
x = 1
if x {
    print("yes")
}
```

### C4 (decided, §5) `match`

`match value { Case name => ... }` runs the arm whose case the value is. An arm names a case type, optionally followed by a name for the value as that type; an arm of a `void` case names none (F4). O8 says
which arms have to be there, and C9 what else an arm can test. When a value fits several arms, the first arm in source order whose type the value is runs, as C#'s `switch` does; an arm may name a class or a
`data` type derived from a case (D6, K6), `Admin` where the case is `User`; and an arm that can never run, because an earlier arm's type subsumes its type (its type is that type, or derives from it or
implements it), is the compile error `unreachable-arm` (against arms that name cases only, under which a `match` cannot tell an `Admin` from a `User`; the cost is a row in the table and a subtype check per
arm). An arm may name a class that implements an interface that is a case as well, which tests the class of the instance at run time, as C#'s `is` does; such an arm covers no case (O8), and the `match` has
`else` or the case's own arm after it (§5, against a compile error). It covers no case where the arms take every class of the program that implements the interface or derives from the class, too, as arms of
those classes never complete a C# `switch` over the interface or the class (§5), but where the class or the interface is `closed`, whose direct descendants the arms cover it with (K21; §4). An arm may also
name an interface that cases of the union implement, or a class that cases derive from, directly or through a class between: it covers exactly those cases, which each case's class decides while the program
compiles, takes them by the case the value holds, with no test of the instance's class at run time, and counts for O8 (§5, against the refusal as built). What such an arm does over a case whose type an
`impl` block declares to implement the interface stands open (§14). Such an arm is `unreachable-arm` only when every case it covers is taken by the arms above it, as C# reads a pattern that earlier ones
subsume, and an arm of such a case after it is `unreachable-arm` too (§5, against any overlap being an error). An `else` arm after arms that cover every case, and a literal arm (C9) after the arm of its
type, are `unreachable-arm` too. A literal arm after an arm with the same literal is `unreachable-arm` as well, as C# reports a pattern an earlier one handles; an arm that names a type that is no case of the
union, derived from none and implementing none, that no case derives from or implements, and that tests no case at run time, `string s` in a `match` over `Yes | No`, is `type-mismatch` (T1) at the arm, as C#
refuses a pattern of a type the value cannot have, and so is an arm of an interface that no case implements, or of a class that no case derives
from, where it tests no case at run time (§5). An arm of a `data` type covers the cases whose `data` types derive from it (D6), as an arm of a base class does (§5, against `type-mismatch` as built). An arm
of an interface over a case that is another interface tests at run time whether the class of the instance implements the arm's interface too, as C#'s `is` does, and covers no case (O8), so the `match` has
`else` or the case's own arm after it (§5, against `type-mismatch` as built; the cost is a search of the class's interface table per such arm), the search being one comparison of the instance's table for
each class of the program that implements both *(assumed, §5: the build's search)*; where no class of the program implements both, it is `type-mismatch` *(assumed, §5: the
reading over the program compiled whole)* where it covers no case either, while `Shape s` over `Dot | Named`, whose class `Dot` implements `Shape`, covers `Dot` and is no error (§5); how a
package built without the program that uses it reads such an arm stands open (§14). Such an arm is `unreachable-arm` where the arms above take every case it tests, as an arm whose type an earlier arm's type
subsumes is (§5). Either condition refuses an arm: the arms above take every case it covers or tests, or an earlier arm's type subsumes its type (§5). Which classes derive from a class and which implement an
interface is read over the program compiled whole (§2) for two judgments of the checker: the cases an arm of an interface, of a base class or of a base `data` type covers, which count for O8 and for
`unreachable-arm` by the cases the arms above take, and whether a class of the program implements both interfaces of an arm over a case that is another interface; the emitter reads them in the same way for
the search of such an arm at run time. Whether an arm that tests the class of the instance at run time can ever run is no such judgment: such an arm takes no case, so it makes no later arm `unreachable-arm`
by the classes the program has, and a later arm that those classes leave nothing to take compiles and never runs. `Dot d` then `Shape s` over `Named | int`, where `Dot` is the only class that implements
both, compiles, and its `Shape s` arm never runs (§5). A later arm whose own type an earlier arm's type subsumes stays `unreachable-arm` (§5): `Shape s` then `Dot d` over `Named | int`, where `Dot` declares
`Shape`, refuses the `Dot` arm. A value whose type is a type parameter is C10's.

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

Case: [control/match-unreachable-literal.kz](../corpus/control/match-unreachable-literal.kz)
```kurz
data NotFound(int Id)

void Show(int | NotFound v) {
    match v {
        int x => print(x)
        0 => print("zero")
        NotFound n => print(n.Id)
    }
}

int value = 0
Show(value)
// the arm `0 =>` can never run, because the arm `int x` above it takes every int (C4, C9)
```

Case: [control/match-unreachable-else.kz](../corpus/control/match-unreachable-else.kz)
```kurz
data Yes(int Count)
data No(string Why)

void Show(Yes | No v) {
    match v {
        Yes y => print(y.Count)
        No n => print(n.Why)
        else => print("other")
    }
}

Show(Yes(1))
```

Case: [control/match-else-binds-none.kz](../corpus/control/match-else-binds-none.kz)
```kurz
// arms that take every case leave none for `else v`, as they leave none for a bare `else`
data Yes(int Count)
data No(string Why)

void Show(Yes | No r) {
    match r {
        Yes y => print(y.Count)
        No n => print(n.Why)
        else v => print("other")
    }
}

Show(Yes(1))
```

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

Case: [control/match-derived-class-arm.kz](../corpus/control/match-derived-class-arm.kz)
```kurz
class User(string Name)

class Admin(int Level) : User

class Root(bool Top) : Admin

void Show(User u) {
    match u {
        Admin a => print("admin {a.Level} {a.Name}")
        User x => print("user {x.Name}")
    }
}

Show(Root("Ann", 3, true))
Show(Admin("Bea", 2))
Show(User("Cy"))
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

Case: [control/match-implementing-arm.kz](../corpus/control/match-implementing-arm.kz)
```kurz
interface Shape {
    int Area()
}

class Dot : Shape {
    pub int Area() => 1
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

void Show(Shape s) {
    match s {
        Square q => print("square {q.Side}")
        else => print("area {s.Area()}")
    }
}

Show(Square(3))
Show(Dot())
```

Case: [control/match-base-class-arm.kz](../corpus/control/match-base-class-arm.kz)
```kurz
class Animal(string Name)

class Dog(int Legs) : Animal

class Cat(int Lives) : Animal

data Gone

void Show(Dog | Cat | Gone v) {
    match v {
        Dog d => print("dog {d.Name} {d.Legs}")
        Animal a => print("animal {a.Name}")
        Gone => print("gone")
    }
}

Show(Dog("rex", 4))
Show(Cat("tom", 9))
Show(Gone)
```

Case: [control/match-interface-arm.kz](../corpus/control/match-interface-arm.kz)
```kurz
interface Shape {
    int Area()
}

class Dot : Shape {
    pub int Area() => 1
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

data Empty

void Show(Dot | Square | Empty v) {
    match v {
        Square q => print("square {q.Side}")
        Shape s => print("area {s.Area()}")
        Empty => print("empty")
    }
}

Show(Square(3))
Show(Dot())
Show(Empty)
```

Case: [control/match-data-base-arm.kz](../corpus/control/match-data-base-arm.kz)
```kurz
data Beast(string Name)
data Hound(int Legs) : Beast
data Lynx(int Lives) : Beast
data Gone

string Say(Hound | Lynx | Gone v) => match v {
    Hound h => "hound {h.Name} {h.Legs}"
    Beast b => "beast {b.Name}"
    Gone => "gone"
}

print(Say(Hound("rex", 4)))
print(Say(Lynx("tom", 9)))
print(Say(Gone))
```

Case: [control/match-interface-test.kz](../corpus/control/match-interface-test.kz)
```kurz
interface Shape {
    int Area()
}

interface Named {
    string Name()
}

class Dot : Shape, Named {
    pub int Area() => 1
    pub string Name() => "dot"
}

class Round(int R) : Shape, Named {
    pub virtual int Area() => R
    pub string Name() => "round"
}

class Ring(int Hole) : Round {
    pub override int Area() => R - Hole
}

class Tag(string Text) : Named {
    pub string Name() => Text
}

string Show(Named | int v) => match v {
    Shape s => "shape {s.Area()}"
    Named n => "named {n.Name()}"
    int i => "int {i}"
}

int Area(Named n) => match n {
    Shape s => s.Area()
    else => 0
}

print(Show(Dot()))
print(Show(Ring(5, 1)))
print(Show(Tag("t")))
print(Show(5))
print(Area(Dot()))
print(Area(Tag("u")))
```

Case: [control/match-interface-test-before-class.kz](../corpus/control/match-interface-test-before-class.kz)
```kurz
interface Shape {
    int Area()
}

interface Named {
    string Name()
}

class Dot : Shape, Named {
    pub int Area() => 1
    pub string Name() => "dot"
}

class Tag : Named {
    pub string Name() => "tag"
}

string Show(Named | int v) => match v {
    Shape s => "shape {s.Area()}"
    Dot d => "dot"
    Named n => "named {n.Name()}"
    int i => "int {i}"
}

print(Show(Dot()))
```

Case: [control/match-interface-test-after-class.kz](../corpus/control/match-interface-test-after-class.kz)
```kurz
interface Shape {
    int Area()
}

interface Named {
    string Name()
}

class Dot : Shape, Named {
    pub int Area() => 1
    pub string Name() => "dot"
}

string Show(Named | int v) => match v {
    Dot d => "dot"
    Shape s => "shape {s.Area()}"
    Named n => "named {n.Name()}"
    int i => "int {i}"
}

print(Show(Dot()))
print(Show(5))
```

Case: [control/match-interface-arm-covers-a-class.kz](../corpus/control/match-interface-arm-covers-a-class.kz)
```kurz
interface Shape {
    int Area()
}

interface Named {
    string Name()
}

class Dot : Shape {
    pub int Area() => 1
}

class Tag(string Text) : Named {
    pub string Name() => Text
}

// no class implements both `Shape` and `Named`: the arm of `Shape` covers the case `Dot`, and so is no `type-mismatch`
string Show(Dot | Named v) => match v {
    Shape s => "shape {s.Area()}"
    Named n => "named {n.Name()}"
}

print(Show(Dot()))
print(Show(Tag("t")))
```

Case: [control/match-arm-no-case.kz](../corpus/control/match-arm-no-case.kz)
```kurz
data Yes
data No

string Say(Yes | No v) => match v {
    string s => s
    else => "no"
}

print(Say(Yes))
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

A `match` on a named union (D22) runs the arm of the case its value is, where a case holds the union through a field too.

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

### C5 (assumed, §8) `while`

`while condition { }` repeats its block as long as the condition holds, as in C# without the
parentheses.

Case: [control/while.kz](../corpus/control/while.kz)
```kurz
mut i = 1
mut sum = 0
while i <= 3 {
    sum = sum + i
    i = i + 1
}
print(sum)
```

### C6 (decided, §4, §8, §12, §13) `for ... in`

`for name in collection { }` runs its block once for each item: in order for a list and a range (C8) *(assumed, §8: the loop
means what it means in C#)*, and in the order of the map's storage for a map (M10), where an item is an entry, a value of the
built-in `data` type `Entry<K, V>`, whose fields `Key` and `Value` are the entry's key and value: it has a `data` value's text
(A3), it is passed, kept and read in a lambda, and a program writes its type, `Entry<string, int>` (§4, with
the name `Entry<K, V>`). The type is built in (§4), so a file's own declaration of the
name `Entry` is `redeclared` (V9) *(assumed: as §4 marks it)*. A program makes an entry by `Entry(key, value)` and copies one
by `with` (D5), as every `data` type (§4) *(proposed: that `Entry(key, value)` infers `K` and `V` from its arguments as the
construction of any generic `data` type does (T27), and that `Entry<string, long>("Ann", 31)` takes the types it names; §4
names the form alone)*. Over a map, `for key, value in map { }` names the key and the value together, under any two names (§4).
Over an instance of a class with `Count`, `NameAt(i)` and `ValueAt(i)`, `HttpHeaders` among them (W1, W4), `for name, value in
h { }` names each name and value in their order, as C#'s `foreach` takes any type with `GetEnumerator()` (§12, against the
compiler knowing `HttpHeaders` by name and against an iteration interface). It is the index loop `for i in 0..<h.Count { name =
h.NameAt(i); value = h.ValueAt(i) }`: `Count` is read once, before the first step, since a range is a value, and each step
reads `NameAt(i)` and `ValueAt(i)` as they are then, so that a removal inside the block gives `NameAt`'s own error once an
index is out of range and an item added inside it is not walked (§4) *(proposed: that `Count` is an `int` member, the two names
taking the types of the results of `NameAt` and `ValueAt`)*. `NameAt(i)` and `ValueAt(i)` are called as any call with one `int`
argument is, by overload resolution, so that a method with a default for a second parameter, or one overload among others,
fits, and a class whose `NameAt` or `ValueAt` has no overload that such a call fits is `type-mismatch`, as C#'s `foreach` finds
`GetEnumerator` (§4). A removal at or before the index shifts the items after it back by as many places as it removed items
there, so that as many items after the current one are not walked, with no error, `HttpHeaders`'s `Remove` taking out every
value of a name; an insertion there shifts them forward, so that as many items at the end are not walked, with no error
*(assumed, §4: a reading: the error stands at the end alone, as C#'s `for (int i = 0, n = list.Count; i <
n; i++)` walks a list)*. The error at the end is the class's own `NameAt`'s *(proposed, for a class other than `HttpHeaders`:
the error, which §12 does not name for it)*: for `HttpHeaders` it is `index-out-of-range`, for an index below 0
or at `Count` or beyond, as for an index outside a list (§12). Two names over any other type, a list, a range and a class that
lacks one of the three members, or whose `Count` is not an `int`, among them, and one name over any class, are `type-mismatch`
*(proposed: the error; §4 gives the form over a map and §12 over such a class, and over nothing else)*. Over a list, a range
and a map the loop runs over the state the collection had at its start: the collection is a value (M1), and a change to
the variable inside the block is a change to the variable, not to what the loop walks. For a map §4 states
it, with the entry's `Key` and `Value`;
for a list and a range §4 states nothing, and it is *(proposed: a reading of M3)*. The record's stream
sample uses this form. The lines of a file are walked by `for line in f.Lines() { }`, which pulls them one at a time, with an
`else` after the block for the cases a pull fails with: S16 states it. They are the exception to a loop over the state that the
collection had at its start: the loop pulls each line when it needs it, so that a `Read` or a second `Lines()` on the same `File` in the
block takes what the loop would have pulled next (S16) *(assumed, §12)*.

Case: [control/for-in.kz](../corpus/control/for-in.kz)
```kurz
mut xs = List<int>()
xs.Add(4)
xs.Add(5)
for x in xs {
    print(x)
}
```

Case: [control/for-in-chosen.kz](../corpus/control/for-in-chosen.kz)
```kurz
void Numbers(bool first, List<int> xs, List<int> ys) {
    for x in first ? xs : ys {
        print(x)
    }
}

void Names(List<string>? names) {
    for name in names ?? ["none"] {
        print(name)
    }
}

Numbers(true, [1, 2], [3])
Numbers(false, [1, 2], [3])
Names(null)
Names(["Ann"])
```

Case: [control/for-in-map.kz](../corpus/control/for-in-map.kz)
```kurz
mut ages = Map<string, int>()
ages["Ann"] = 31
for e in ages {
    print("{e.Key} {e.Value}")
}
for name, age in ages {
    print("{name} is {age}")
}
```

Case: [control/for-in-map-entry.kz](../corpus/control/for-in-map-entry.kz)
```kurz
string Name(Entry<string, int> entry) => entry.Key

mut ages = Map<string, int>()
ages["Ann"] = 31
for e in ages {
    print(e)
    print(Name(e))
}
```

Case: [control/entry-make.kz](../corpus/control/entry-make.kz)
```kurz
// `Entry(key, value)` makes an `Entry<K, V>`, its type read from the two values (C6)
a = Entry("Ann", 31)
print(a.Key)
print(a.Value)
```

Case: [control/entry-of-type-parameters.kz](../corpus/control/entry-of-type-parameters.kz)
```kurz
// the entry of a loop over a map of type parameters is one of the types the call gives them, and so is one the code makes
V Last<V>(Map<string, V> given, V none) {
    mut last = none
    for e in given {
        last = e.Value
    }

    return last
}

Entry<K, V> Paired<K, V>(K key, V value) => Entry(key, value)

mut ages = Map<string, int>()
ages["a"] = 4
print(Last(ages, 0))
mut lists = Map<string, List<int>>()
lists["a"] = [4, 5]
print(Last(lists, [0]))
print(Paired("a", 2))
```

Case: [control/entry-redeclared.kz](../corpus/control/entry-redeclared.kz)
```kurz
data Entry(string Name)

print(1)
```

Case: [control/for-two-names-list.kz](../corpus/control/for-two-names-list.kz)
```kurz
mut xs = List<int>()
xs.Add(4)
for i, x in xs {
    print(x)
}
```

### C7 (assumed, §8) `break` and `continue`

Inside a loop, `break` leaves the loop and `continue` goes on with the next round. Inside a
`match` arm (C4) they still mean the loop around the `match`, unlike C#, where `break` leaves a
`switch`: an arm ends where its statement ends and needs no `break`. Inside a lambda (F7) there is
no loop around them: `break` or `continue` there, or outside every loop, is the compile error
`break-outside-loop`. *(proposed)* A `break` with a value is C11's, and a `break` or a `continue` with a label C12's.

Case: [control/break-in-match.kz](../corpus/control/break-in-match.kz)
```kurz
for i in 1..5 {
    match i {
        3 => break
        else => print(i)
    }
}
```

Case: [control/break-outside-loop.kz](../corpus/control/break-outside-loop.kz)
```kurz
print(1)
break
```

Case: [outcomes/else-arm-break-outside-loop.kz](../corpus/outcomes/else-arm-break-outside-loop.kz)
```kurz
data Bad(int N)

int | Bad F(int i) {
    return Bad(i)
}

// with no loop around the call, a `break` in an arm of a postfix `else` is `break-outside-loop` (O5, C7)
n = F(1) else {
    Bad => break
}

print(n)
```

Case: [control/break-continue.kz](../corpus/control/break-continue.kz)
```kurz
mut xs = List<int>()
xs.Add(1)
xs.Add(2)
xs.Add(3)
xs.Add(4)
for x in xs {
    if x == 2 {
        continue
    }
    if x == 4 {
        break
    }
    print(x)
}
```

### C8 (decided, §8) Ranges and counting loops

`a..b` is the range of the integers from `a` to `b` with both ends included. `a..<b` leaves `b`
out. `for i in a..<b { }` runs its block once for each number of the range, in order. `a..<a`
holds no number and runs the block zero times. The C form with three parts,
`for (i = 0; i < n; i++)`, does not exist.

A range never counts down, and a range whose end lies below its start is an error, not an empty range.
That holds for both forms: `3..2` and `3..<2` are errors, `3..<3` is not. It is the compile error
`reversed-range` when both ends are expressions made only of literals, and an exception
`reversed-range-at-run-time` where the range is evaluated otherwise, before the first round of a loop
over it (E3). `for i in 1..n` therefore throws when `n` is 0; a loop that may run zero times is written
with `..<`. The C form with three parts is the compile error `syntax`, as is every other text no rule
gives a meaning (E4). The range and its loop variable have the common type of the two ends, found as `+`
finds it (T8, T9, T28): `0..<n` with a `long` `n` is a range of `long`, and integer ends for which `+`
is `sign-mix` (T9) are `sign-mix` too (against a range that is always `int`, under which a loop over a
`long` range is written by hand; the cost is that the loop variable's type follows the end, which a
reader finds at the declaration of `n`). An end whose type is no integer type, `0..<1.5` or `0..2.0`
whatever its value, is `type-mismatch` (T1).

Case: [source/continuation-range.kz](../corpus/source/continuation-range.kz)
```kurz
for i in 1..
    3 {
    print(i)
}
for j in 1..<
    3 {
    print(j)
}
```

Case: [control/range-empty.kz](../corpus/control/range-empty.kz)
```kurz
for i in 3..<3 {
    print(i)
}
print("done")
```

Case: [control/range-reversed.kz](../corpus/control/range-reversed.kz)
```kurz
for i in 3..2 {
    print(i)
}
```

Case: [control/range-reversed-at-run-time.kz](../corpus/control/range-reversed-at-run-time.kz)
```kurz
void Count(int n) {
    for i in 1..n {
        print(i)
    }
}

Count(2)
Count(0)
```

Case: [control/range-inclusive.kz](../corpus/control/range-inclusive.kz)
```kurz
for i in 1..3 {
    print(i)
}
```

Case: [control/range-exclusive.kz](../corpus/control/range-exclusive.kz)
```kurz
mut xs = List<int>()
xs.Add(4)
xs.Add(5)
for i in 0..<xs.Count {
    print(xs[i])
}
```

Case: [control/range-long.kz](../corpus/control/range-long.kz)
```kurz
long n = 3
for i in 0..<n {
    print(i)
}
```

Case: [control/range-long-narrows.kz](../corpus/control/range-long-narrows.kz)
```kurz
long n = 3
for i in 0..<n {
    int x = i
    print(x)
}
```

Case: [control/range-end-not-integer.kz](../corpus/control/range-end-not-integer.kz)
```kurz
for i in 0..<1.5 {
    print(i)
}
```

Case: [control/range-sign-mix.kz](../corpus/control/range-sign-mix.kz)
```kurz
int a = 0
uint n = 3
for i in a..<n {
    print(i)
}
```

Case: [control/for-range-open-end.kz](../corpus/control/for-range-open-end.kz)
```kurz
for i in 0.. {
    print(i)
}
```

### C9 (decided, §5) What else an arm can test, and `match` as an expression

An arm can name a literal, which matches a value equal to it, `null` among them (N1), and the
last arm can be `else`, which matches whatever no arm before it matched. A `match` over literals that does not list
every value of its type needs the `else` arm (O8). `match` can be used as an expression: its
value is the value of the arm that ran, and its type is the type the arms share; where a type is
written or expected, each arm's value has to fit it (T1), and where none is, the arms have to
have one type, or the `match` is the compile error `type-mismatch`, as a C# switch expression
without a natural type is. *(proposed: against a union of the arms' types, which no other
expression forms on its own)* An arm has no patterns over fields and no conditions.

Case: [control/match-unreachable-literal.kz](../corpus/control/match-unreachable-literal.kz)

Case: [control/match-unreachable-else.kz](../corpus/control/match-unreachable-else.kz)

The last arm can also bind what no arm before it matched, `else v`, written as Rust's `v =>` is, whose
name has the subject's whole type: `v` here has the cases no arm before it took, one case being that
case, as an arm's `int i` has its case (§5), and in a postfix `else` the cases no arm before it handled
(O5). A case stays among the cases left unless the arms before `else v` cover it
whole, read together as C4 reads the arms of a `match` that covers every case, so that `true =>` beside
`false =>` leaves no `bool` to `v`, and arms of every value of an `enum` leave none of it *(assumed, §5:
the build's reading, with C4)*. An arm of a class derived from a case (`Admin a`
over a case `User`), an arm of a class over a case that is an interface and a literal arm (`0 =>` over
`int`) take a case in part and leave it to `v` *(assumed, §5: the build's reading, since a case the arms
take in part still has values the name holds)*. Where the cases it takes hold `void` (O10), which no name
holds, the arm is `syntax`, and a bare `else` takes them (§5). An `else v` where no
case is left is `unreachable-arm` (C4), after the arm of `null` the name is known not null (N3), and the
name is read as an arm's name `int i` is, by every rule of a name *(assumed, §5)*.

Case: [null/coalesce-match.kz](../corpus/null/coalesce-match.kz)
```kurz
// A `match` on the right of `??` is of the left side's type without `null` where the value of each arm fits that.
string? Missing(bool there) => there ? "there" : null

void Shown(int n, bool there) {
    string text = Missing(there) ?? match n {
        1 => "one"
        else => "many"
    }
    long? count = there ? 7L : null
    long wide = count ?? match n {
        1 => n
        else => 9
    }
    // a conditional and a `match` as arms, and a `match` as a side
    string deep = Missing(there) ?? match n {
        1 => n > 3 ? "a" : "b"
        else => match n > 5 {
            true => "z"
            false => "w"
        }
    }
    // an arm that may be `null` keeps the nullable type
    string? open = Missing(there) ?? (n > 1 ? deep : match n {
        1 => null
        else => "c"
    })
    print("{text} {wide} {deep} {open ?? "null"}")
}

Shown(1, true)
Shown(1, false)
Shown(2, false)

// an arm that throws gives no value, so the others decide
data Unknown(int N)

int Picked(int? given, int n) {
    int got = given ?? match n {
        0 => 10
        1 => throw Unknown(n)
        else => 30
    }
    return got
}

print("{Picked(null, 0)} {Picked(null, 2)} {Picked(4, 1)}")

// a class and a list, whose `null` takes no room of its own
class Named(string Text) {
}

Named? Find() => null
List<int>? Counted() => null

for first in [true, false] {
    Named made = Find() ?? match first {
        true => Named("first")
        false => Named("next")
    }
    List<int> items = Counted() ?? match first {
        true => [1, 2, 3]
        false => [4]
    }
    print("{made.Text} {items.Count}")
}
```

Case: [null/coalesce-match-null.kz](../corpus/null/coalesce-match-null.kz)
```kurz
// One arm gives `null`, so the value of the `??` may be `null` too.
string? Missing() => null

string name = Missing() ?? match Missing() == null {
    true => null
    false => "b"
}
print(name)
```

Case: [keywords/expression-arm.kz](../corpus/keywords/expression-arm.kz)
```kurz
// a use is the value of an arm of a `match` used as a value, and what follows its block goes on from its value
keyword twice <int n> {
    n * 2
}

keyword timed <block body> {
    body
    1
}

int Of(int k) => match k {
    1 => twice 3
    2 => timed {
        print("in")
    } + 2
    else => 0
}

print(Of(1))
print(Of(2))
print(Of(3))
```

Case: [control/match-else-binds.kz](../corpus/control/match-else-binds.kz)
```kurz
// `else v` binds what no arm before it matched, the case left, an `int`, which `v + 1` reads
int | string Pick(int n) {
    if n > 0 {
        return n
    }

    return "none"
}

int Plus(int n) => match Pick(n) {
    string => 0
    else v => v + 1
}

print(Plus(1))
print(Plus(0))
```

Case: [control/match-else-binds-cases.kz](../corpus/control/match-else-binds-cases.kz)
```kurz
// the cases no arm before `else v` took are a union of their own, which a `match` lists case by case without `else`
int | string | bool Pick(int n) {
    if n > 0 {
        return n
    }

    if n < 0 {
        return true
    }

    return "none"
}

void Show(int n) {
    match Pick(n) {
        bool => print("flag")
        else v => {
            match v {
                int i => print(i)
                string s => print(s)
            }
        }
    }
}

Show(3)
Show(0)
Show(-1)
```

Case: [control/match-else-binds-null.kz](../corpus/control/match-else-binds-null.kz)
```kurz
// after the arm of `null`, the name of `else v` is not null, as every arm after it knows
void Say(string t) {
    print(t)
}

void Show(string? s) {
    match s {
        null => print("none")
        else v => Say(v)
    }
}

Show(null)
Show("hello")
```

Case: [control/match-else-binds-void.kz](../corpus/control/match-else-binds-void.kz)
```kurz
// the case `else v` takes is `void`, which holds no value for a name: a bare `else` takes it
data NotFound

void | NotFound Remove(int id) {
    if id == 1 {
        return
    }

    return NotFound
}

match Remove(1) {
    NotFound => print("not found")
    else v => print("removed")
}
```

Case: [control/match-else-binds-derived.kz](../corpus/control/match-else-binds-derived.kz)
```kurz
// an arm of a class derived from a case takes the case in part, so `else v` still holds the case whole
class User(string Name)

class Admin(int Level) : User

int | User Pick(int n) {
    if n == 1 {
        return 1
    }

    if n == 2 {
        return User("Cy")
    }

    return Admin("Al", 4)
}

void Show(int n) {
    match Pick(n) {
        Admin a => print("admin {a.Level}")
        else v => {
            match v {
                int i => print(i)
                User u => print("user {u.Name}")
            }
        }
    }
}

Show(1)
Show(2)
Show(3)
```

Case: [control/match-else-binds-literal.kz](../corpus/control/match-else-binds-literal.kz)
```kurz
// a literal arm takes one value of its case, so `else v` still holds the case whole
int | string Pick(int n) {
    if n == 9 {
        return "five"
    }

    return n
}

void Show(int n) {
    match Pick(n) {
        0 => print("zero")
        else v => {
            match v {
                int i => print(i)
                string s => print(s)
            }
        }
    }
}

Show(0)
Show(5)
Show(9)
```

Case: [control/match-else-binds-none.kz](../corpus/control/match-else-binds-none.kz)

Case: [control/match-literal.kz](../corpus/control/match-literal.kz)
```kurz
string Name(int n) => match n {
    0 => "zero"
    1 => "one"
    else => "many"
}

print(Name(0))
print(Name(1))
print(Name(7))
```

An arm of a `match` used as a value, or of a postfix `else` (O5), that opens with `match` has that
`match` as its value, a `match` used as a value whose arms are values in turn (§5). Where the call's
success of a postfix `else` is `void` (O10), or where no arm of that `match` is an expression, each arm
a statement, a block or such a `match` in turn, the `match` is a `match` used as a statement, and O5
says what each of its arms gives where the success is `void` and where it is another type *(assumed,
§5: the build's reading)*. An arm counts as an expression by its syntax, whatever its type, a call with
a `void` success among them, so that where the success of the call the postfix `else` reads is another
type, such a `match` whose arms are all such calls is a `match` used as a value, each of its arms
`syntax` at its line (O10), and one beside an arm that gives a value is `syntax` at its line too; a
`match` that opens no arm of a `match` used as a value or of a postfix `else`, one written as a
statement of its own among them, is no such `match` and is read as C9 says *(assumed, §5: the build's
reading)*.

Case: [control/match-arm-match.kz](../corpus/control/match-arm-match.kz)
```kurz
int | string Pick(int n) {
    if n == 2 {
        return "two"
    }

    return n
}

int Size(int | string p) => match p {
    int i => match i {
        1 => 1
        else => 0
    }
    string => 2
}

print(Size(Pick(1)))
print(Size(Pick(0)))
print(Size(Pick(2)))
```

Case: [control/match-arm-match-nested.kz](../corpus/control/match-arm-match-nested.kz)
```kurz
// a `match` that opens an arm of a `match` that opens an arm is a `match` used as a value in turn
int | string Pick(int n) {
    if n == 2 {
        return "two"
    }

    return n
}

int Size(int | string p, int k) => match p {
    int i => match i {
        1 => match k {
            1 => 1
            else => 3
        }
        else => 0
    }
    string => 2
}

print(Size(Pick(1), 1))
print(Size(Pick(1), 2))
print(Size(Pick(0), 1))
print(Size(Pick(2), 1))
```

Case: [control/match-arm-match-mismatch.kz](../corpus/control/match-arm-match-mismatch.kz)
```kurz
// the arms of a `match` that opens an arm share one type, as the arms of every `match` used as a value do
int | string Pick(int n) {
    if n == 2 {
        return "two"
    }

    return n
}

x = match Pick(1) {
    int i => match i {
        1 => 1
        else => "zero"
    }
    string => 2
}
print(x)
```

Case: [control/match-arm-match-no-value.kz](../corpus/control/match-arm-match-no-value.kz)
```kurz
// an arm of a `match` that opens an arm of a `match` used as a value is a value, which a call with a `void` success is not
int | string Pick(int n) {
    if n == 2 {
        return "two"
    }

    return n
}

x = match Pick(1) {
    int i => match i {
        1 => print(1)
        else => 0
    }
    string => 2
}
print(x)
```

Case: [control/match-literal-no-else.kz](../corpus/control/match-literal-no-else.kz)
```kurz
n = 3
match n {
    0 => print("zero")
}
```

A `match` on a named union is a value as a function's body, each arm's value of the type the function returns.

Case: [data/named-union-through-field.kz](../corpus/data/named-union-through-field.kz)

### C10 (decided, §4) `match` on a value of a type parameter

Inside a generic function (T19), a `match` on a value whose type is a type parameter has arms that name types, `int i`, as C#'s `x is int i` tests such a value: each
copy of the function, one for each list of type arguments, resolves the arms for its type argument, and nothing is paid at run time where every value of the type
argument is of that one type, as an `int`, a `string` or a `data` type that has no derived type (D6), while an arm tests the value at run time where the argument is a
class, an interface, a `data` type that has derived types or a union, `T?` among them (§4, against the refusal, as Rust has no specialization and Go no type switch on
a type parameter, at the cost of an interface method for a fast path; the cost is behaviour for each type that the signature does not show). Such an arm is no
`type-mismatch` (C4). *(assumed, §4: that in a copy whose type argument an arm does not name, the arm is no error and does not run)* Whether such a `match` has to end
in `else` (O8) is open (record, section 14).

No case: the compiler reports such an arm as `type-mismatch` under C4, and a case of the corpus
holds the compiler to its header.

### C11 (decided, §8) `loop` and `break` with a value

`loop { }` runs its block again from its end and from a `continue`, and it ends through a `break`, a `return`, a `throw` or an error case that a call in it passes on (O2),
as Rust's `loop` ends through `break`, `return` and `?`. It is the one loop whose `break` takes a value: `break v` leaves it with `v`, which is the loop's value, so that a
`loop` stands where a value does. Its type is the one type of its breaks' values, as the arms of a `match` used as a value have one (C9): where a type is written or
expected, each value has to fit it (T1), and where none is, the values have one type, or the `loop` is the compile error `type-mismatch`. A `break v` in a `while` or a
`for` (C5, C6) is the compile error `break-value`, as Rust's E0571 is (§8, through the session's question form at about 15:30Z). The breaks' types join as the arms of a
`match` do (C9): where no type is written or expected, no widening and no `null` joins them, so that `break 1` beside `break 2.5` is `type-mismatch`, while `double x = loop
{ ... }` takes both and `string? s = loop { ... }` takes `break null` beside `break "one"`. *(assumed, §8: the build's lines: a `break null` where no type is written or
expected is N6's `type-mismatch` at that `break`, one error for each such `break`, and the loop then reports no join of its breaks' types, so that `break 1`, `break 2.5`
and `break null` give one error, N6's at the `break null`, whichever `break` comes first; with no such `break`, `type-mismatch` stands at the first `break` whose type is
not the type of the first `break`, and at no `break` after it)* *(assumed, §8: that `loop` is a word only where a `{` follows it and a statement or an expression stands, a
`{` on the line after it following it only inside brackets, where the line break ends no statement (§8), and a name elsewhere and in the condition, the collection or the
subject before the block of an `if`, a `while`, a `for` or a `match`, as `attempt` is (U28); that a `break v` without a label (C12) leaves the innermost loop and is
`break-outside-loop` in a lambda (C7); that a `break` with no value in a `loop` whose other breaks give values is `break-value` too; that a `loop` used as a statement drops
its value; and that a `loop` with no `break`, `return` or `throw` and no error case that a call in it passes on ends only where the code that runs it ends, through a crash
in its block or from outside it, as when its process is stopped)* A `loop` none of whose breaks gives a value, where a value stands, is text no rule gives a meaning,
`syntax` (E4), as a call with a `void` success is there *(proposed)*, and so is one at the end of a keyword's template where a use's value is used, at the line where the
use starts (J11, J12) (§9, against `keyword-place` at the declaration). A `break` of a `loop` used as a statement whose value is a call, an `attempt` or an `else` after
one, with a `void` success, runs it as a statement and gives the loop no value, as an arm of `else` with a `void` success is a statement (O10), so that `retry`'s template
takes a body with no value (J14), and such a `break` stands beside breaks that give values, while a `break` with no value beside them stays `break-value`; a `Crashed` that
such a `break` of an `attempt` leaves, with no `else` that takes it, stays a case no arm lists, `unlisted-case` at the `break`, wherever the code around the `loop` does not
pass it on: at the top level (O9) and in a `void` function (O3, O1) (§9), and in a function of any other success type whose return type does not list it (O3, O1) *(assumed,
§9: the build's reading beyond the top level and the `void` function with no case)*. That `void` function
is read as one whose return type lists no case or other cases and not that `Crashed` among them: a function whose return type lists that `Crashed` passes it on (O2),
a `void | Crashed<...>` one among them (§9, against `unlisted-case` there), and a `Crashed` listed with other type arguments, narrower or wider, is no case that is its
type, widens into it or derives from it (O3), so that a `void | Crashed<Bad>` function around an `attempt` that leaves `Crashed<Bad | RuntimeError>` is `unlisted-case` at
the `break` *(assumed, §9: the build's reading of a `void` function, and the type arguments)*.

Case: [keywords/expression-loop-in-header.kz](../corpus/keywords/expression-loop-in-header.kz)
```kurz
// the block of a use in an `if`'s condition is a block of its own, in which a `loop` stands as a value
keyword orZero <block body> {
    body
    0
}

mut left = 0
if orZero {
    left = loop {
        break 4
    }
} == 0 {
    print(left)
}
```

Case: [control/loop-value.kz](../corpus/control/loop-value.kz)
```kurz
mut n = 1
square = loop {
    if n * n > 20 {
        break n * n
    }
    n = n + 1
}
print(square)

mut i = 0
third = loop {
    i = i + 1
    if i < 3 {
        continue
    }
    match i {
        3 => break "third"
        else => print(i)
    }
}
print(third)

print(loop {
    break 4
})

mut k = 0
loop {
    k = k + 1
    while true {
        break
    }
    if k == 7 {
        break
    }
}
print(k)

loop = 2
print(loop)
```

Case: [null/coalesce-loop.kz](../corpus/null/coalesce-loop.kz)
```kurz
// A `loop` and a keyword's use on the right of `??` are of the left side's type without `null` where each value they give fits that.
keyword twice <int n> {
    doubled = n * 2
    doubled
}

keyword size <bool large> {
    asked = large
    asked ? 1 : 2
}

int? Missing() => null

mut at = 0
int found = Missing() ?? loop {
    at = at + 1
    if at > 4 {
        break at
    }
}
print(found)

int made = Missing() ?? twice 4
int sized = Missing() ?? size false
print("{made} {sized}")

string? NoName() => null

// a `break` that gives `null` keeps the nullable type
string? name = NoName() ?? loop {
    at = at + 1
    if at > 7 {
        break null
    }
}
print(name ?? "none")
```

Case: [control/break-value-in-while.kz](../corpus/control/break-value-in-while.kz)
```kurz
mut i = 0
while i < 3 {
    i = i + 1
    break i
}
```

Case: [control/loop-break-types.kz](../corpus/control/loop-break-types.kz)
```kurz
mut n = 0
x = loop {
    n = n + 1
    if n == 2 {
        break "two"
    }
    break n
}
print(x)
```

Case: [control/loop-break-widening.kz](../corpus/control/loop-break-widening.kz)
```kurz
mut n = 0
x = loop {
    n = n + 1
    if n == 2 {
        break 2.5
    }
    break 1
}
print(x)
```

Case: [control/loop-break-null.kz](../corpus/control/loop-break-null.kz)
```kurz
mut n = 0
x = loop {
    n = n + 1
    if n == 2 {
        break null
    }
    break n
}
print(x)
```

Case: [control/loop-break-written.kz](../corpus/control/loop-break-written.kz)
```kurz
mut n = 0
double x = loop {
    n = n + 1
    if n == 2 {
        break 2.5
    }
    if n == 5 {
        break 1
    }
}
print(x)

string? s = loop {
    if n > 1 {
        break null
    }
    break "one"
}
print(s ?? "none")
```

Case: [control/loop-break-attempt.kz](../corpus/control/loop-break-attempt.kz)
```kurz
// a `loop` used as a statement drops its value, so that a `break` of an `attempt` with a `void` success, and of the `else` after it,
// runs them as a statement
void Boom() {
    throw "boom"
}

mut i = 0
loop {
    i = i + 1
    if i == 2 {
        break attempt { Boom() } else {
            Crashed => print("crashed")
        }
    }
}
print("after {i}")
```

Case: [control/loop-break-attempt-crash.kz](../corpus/control/loop-break-attempt-crash.kz)
```kurz
// the `Crashed` of an `attempt` that a `break` of a `loop` used as a statement runs, with no `else` to take it, is a case that the
// top-level code does not list
void Boom() {
    throw "boom"
}

mut i = 0
loop {
    i = i + 1
    if i == 2 {
        break attempt { Boom() }
    }
}
print("after {i}")
```

Case: [keywords/expression-loop-no-value.kz](../corpus/keywords/expression-loop-no-value.kz)
```kurz
// a use as an expression whose template ends in a `loop` none of whose breaks gives a value is a `loop` with no value used as a
// value, `syntax` at the line where the use starts, and the template's declaration reports nothing (J11, C11)
keyword spin <block body> {
    loop {
        body
        break
    }
}

x = spin {
    print(2)
}
print(x)
```

Case: [control/label-bare-break.kz](../corpus/control/label-bare-break.kz)
```kurz
mut n = 0
total = outer: loop {
    for i in 1..5 {
        n = n + i
        if n > 5 {
            break outer n
        }
        if n == 3 {
            break outer
        }
    }
}
print(total)
```

Case: [control/loop-gives-cases.kz](../corpus/control/loop-gives-cases.kz)
```kurz
closed data Node
data Name(int At) : Node
data Truth(bool Value) : Node

string Told(Node node, long n) => match node {
    Name x => "node for name {x.At}"
    Truth t => "node for {t.Value}"
}

string Told(string s, int n) => s

// the breaks of a `loop` give a `Name` or a `Truth`, and the place that takes the value says that both are a `Node`: the parameter of one of two
// functions, and the type of the items beside it
string First(List<int> xs, int over) {
    mut at = 0
    return Told(loop {
        if at == xs.Count {
            break Truth(false)
        }

        if xs[at] > over {
            break Name(xs[at])
        }

        at = at + 1
    }, 1L)
}

print(First([1], 0))

Node last = Truth(true)
nodes = [loop {
    if First([], 0) == "" {
        break Name(1)
    }

    break Truth(false)
}, last]
print("{nodes.Count} nodes")
```

### C12 (decided, §8) Labels on loops

A `for`, a `while` or a `loop` (C5, C6, C11) may carry a label, a name and a `:` before it on its line, `outer: for
row in rows { ... }`, and a `break` or a `continue` that names it leaves that loop or goes on with it, `break outer`,
`continue outer`, through the loops inside it, the label spelled as in C# 15, while a jump without a label takes the
innermost loop (C7). A `loop` that carries a label takes the value of `break outer v` as of `break v` (C11), and
`break outer v` to a `while` or a `for` is `break-value` (§8). The jump lets go of what the loops it leaves hold, as a
`return` lets go of what it leaves, and is one branch, as a jump without a label is. *(assumed, §8: that a label on
anything but a `for`, a `while` or a `loop` is the compile error `label-not-loop`, and a `break` or a `continue` whose
label no loop around it carries is `unknown-label`; that a label a loop around it carries already, in the function or
the lambda it stands in, is `duplicate-label`, as C#'s CS0158 refuses a label that shadows one (assumed);
that a label stands on the line of its loop; that a jump with a label crosses nothing a
jump without one cannot, so that no loop around a lambda is one a jump in the lambda names, and a jump with a label
that leaves a statement of a `parallel` block is `not supported` (Z1); that a label reaches no further than the
function, the method, the constructor, the property, the lambda or the `on crash` block its loop stands in, so that in
such code written inside the loop its name is no label, starts the value after `break` and may be the name of a
variable or a parameter of that code; and that after `break` a name that a loop around it carries is the label and any
other name starts the value, while after `continue` a name is a label)* A jump with no loop around it in its function
or its lambda is `break-outside-loop`, with a label or without, and `unknown-label` is a jump inside such a loop whose
label none of them carries (§8).

A label stands before a `loop` used as a value only as the whole value after `name =`. Elsewhere a value stands, `return
outer: loop { ... }` and `x = 1 + outer: loop { ... }`, the `:` is `syntax`, as it is after `name =` before what is no `loop`
and its `{` on the label's line, `n = outer: if ...`; inside a call's parentheses `outer:` names an argument (F12); and a
label before a `loop` that starts a longer expression, at the start of a statement or as the value after `name =`, `outer:
loop { ... } + 1`, is `label-not-loop` (§8, against a label read wherever a `loop` can start a value). A label that
shares its name with a variable or a parameter in scope or a function of the file is `label-shares-name` at the label, so that
`break n - 1` reads one way (§8, against the label winning, as the build read it before, where `break n - 1` gave -1,
and the variable winning). *(assumed, §8: the build's reading, that a variable declared inside a loop whose label has
its name is `label-shares-name` at the declaration, and that a field of the instance (K7) and a method of the class are no
such name, the label then read first after `break`)* A `break outer` with no value counts among the breaks of the loop it
names, once, `break-value` where the others give values (C11); a label alone on its line is `label-not-loop`; after the label
of a `break` the rest of the statement is its value, read as an expression, `break outer(3)` giving 3 and `break outer -1`
giving -1, while what follows the label and starts no value, `break outer + 1` and `break outer.x`, is `syntax`, as is
anything after the label of a `continue`, `continue outer 5`; and the labels of a keyword's template are its loops' as
written, so that a loop of the use's block that carries one, and the template's loop at a use inside a loop that carries its
label, are `duplicate-label` (§8, against leaving them open). The build says `not supported` to a jump with a label out
of a guarded block (R18) to a loop around the loop the block stands in, and, as to a jump without one, to a jump in the block
of a keyword's use that leaves it from inside a loop of its template (J6).

Case: [queries/jump-in-text.kz](../corpus/queries/jump-in-text.kz)
```kurz
texts = ["1", "x", "3"]

// a jump in a `{...}` of a string names the loop over a query as it names one over a list
outer: for t in from t in texts where t != "" {
    for i in 1..2 {
        print("{i}: {int.Parse(t) else { ParseError => continue outer }}")
    }
}
```

Case: [control/label-continue.kz](../corpus/control/label-continue.kz)
```kurz
rows = [[1, 2, 3], [4, 5, 6], [7, 8, 9]]
outer: for row in rows {
    for x in row {
        if x > row[0] {
            continue outer
        }
        print(x)
    }
    print(0)
}
```

Case: [control/label-continue-declares.kz](../corpus/control/label-continue-declares.kz)
```kurz
outer: for i in 1..3 {
    for k in 1..3 {
        text = "{i}{k}"
        if k == i {
            continue outer
        }
        print(text)
    }
}
```

Case: [control/label-break.kz](../corpus/control/label-break.kz)
```kurz
mut found = 0
outer: for i in 1..4 {
    mut j = 1
    while j <= 4 {
        if i * j == 6 {
            found = i * 10 + j
            break outer
        }
        j = j + 1
    }
}
print(found)
```

Case: [control/label-nested.kz](../corpus/control/label-nested.kz)
```kurz
mut n = 0
a: while n < 20 {
    n = n + 1
    b: while n < 20 {
        n = n + 1
        c: while n < 20 {
            n = n + 1
            d: while n < 20 {
                n = n + 1
                e: while n < 20 {
                    n = n + 1
                    f: while n < 20 {
                        n = n + 1
                        g: while n < 20 {
                            n = n + 1
                            h: while n < 20 {
                                n = n + 1
                                i: while n < 20 {
                                    n = n + 1
                                    j: while n < 20 {
                                        n = n + 1
                                        k: while n < 20 {
                                            n = n + 1
                                            l: while n < 20 {
                                                n = n + 1
                                                if n > 14 {
                                                    break a
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
    }
}
print(n)
```

Case: [control/label-break-value.kz](../corpus/control/label-break-value.kz)
```kurz
mut n = 0
total = outer: loop {
    for i in 1..5 {
        n = n + i
        if n > 5 {
            break outer n * 10
        }
    }
}
print(total)
```

Case: [control/label-break-value-in-for.kz](../corpus/control/label-break-value-in-for.kz)
```kurz
outer: for i in 1..3 {
    loop {
        break outer i
    }
}
```

Case: [control/label-unknown.kz](../corpus/control/label-unknown.kz)
```kurz
rows: for i in 1..3 {
    if i == 2 {
        continue cols
    }
    print(i)
}
```

Case: [control/label-not-loop.kz](../corpus/control/label-not-loop.kz)
```kurz
outer: if true {
    print(1)
}
```

Case: [control/label-duplicate.kz](../corpus/control/label-duplicate.kz)
```kurz
outer: for i in 1..2 {
    outer: for j in 1..2 {
        print(i + j)
    }
}
```

Case: [control/label-lambda.kz](../corpus/control/label-lambda.kz)
```kurz
outer: for i in 1..3 {
    f = () => { continue outer }
    f()
}
```

Case: [control/label-named-argument.kz](../corpus/control/label-named-argument.kz)
```kurz
// `outer:` in a call's parentheses names an argument, not a label (C12), and `Twice` has no parameter `outer` (F12)
int Twice(int n) => n * 2

print(Twice(outer: loop {
    break 3
}))
```

Case: [control/label-shared-name.kz](../corpus/control/label-shared-name.kz)
```kurz
// a label that shares its name with a variable in scope is refused at the label (C12): were it allowed,
// `break n - 1` could give the loop `n` the value -1 or give it the variable's value less one
n = 4
x = n: loop {
    break n - 1
}
print(x)
print(n)
```

Case: [control/label-bare-break.kz](../corpus/control/label-bare-break.kz)

Case: [control/label-own-line.kz](../corpus/control/label-own-line.kz)
```kurz
outer:
for i in 1..3 {
    print(i)
}
```

Case: [control/label-template.kz](../corpus/control/label-template.kz)
```kurz
keyword twice <block body> {
    outer: for i in [1, 2] {
        body
    }
}

twice {
    outer: for j in [1] {
        print(j)
    }
}
```

Case: [control/label-break-call.kz](../corpus/control/label-break-call.kz)
```kurz
// after the label of a `break` the rest of the statement is its value, so that `break outer(3)` gives the loop `outer` 3 (C12)
x = outer: loop {
    loop {
        break outer(3)
    }
}
print(x)
```

Case: [control/label-break-operator.kz](../corpus/control/label-break-operator.kz)
```kurz
// after the label of a `break` the rest of the statement is its value, and `+ 1` starts none (C12)
x = outer: loop {
    loop {
        break outer + 1
    }
}
print(x)
```

Case: [control/label-break-member.kz](../corpus/control/label-break-member.kz)
```kurz
// after the label of a `break` the rest of the statement is its value, and `.x` starts none (C12)
x = outer: loop {
    loop {
        break outer.x
    }
}
print(x)
```

Case: [control/label-continue-value.kz](../corpus/control/label-continue-value.kz)
```kurz
// a `continue` gives no value, so anything after its label is `syntax` (C12)
outer: for i in 1..3 {
    for j in 1..3 {
        continue outer 5
    }
}
```

### C13 (decided, §8) A block of its own

A `{` where a statement starts opens a block of its own, as in C# and Rust: its statements run where
it stands, and it is a scope as the block of an `if` is. A name declared in it ends with it (V10), a
variable around it is assigned in it (V8), and its end lets go of what its names hold, so that a file
can close before the function ends. A `break`, a `continue` and a `return` in it leave it as they
leave the block of an `if` (C7, F3). (§8, against no such statement, whose reader writes `if true {
... }` or a function.)

The block gives no value, as in C#: `x = { ... }` is `syntax`, where Rust's block gives that of its
last expression.

*(assumed, §8: the defaults of the pass: a `{` on the line behind a call of a type
opens a block and is no initializer of C#'s; `loop` or `parallel` alone on its line before a line
that starts with `{` is `braces-required` (C1), as an `if` is; a label before a block is
`label-not-loop` (C12), where Rust's `break` can leave a block that has one; `{ print(1) }` on one
line is a block; and a block that declares nothing gets no warning.)*

Case: [control/block.kz](../corpus/control/block.kz)
```kurz
int Of(int n) {
    mut total = 0
    {
        more = n + 1
        total = n + more // the block assigns a name around it, and `more` ends with the block
    }
    {
        more = total
        print(more)
    }
    { print("one line") }
    for i in 1..3 {
        {
            if i == 2 {
                print("done {i}")
                break
            }
        }
        print("row {i}")
    }
    {
        {
            return total
        }
    }
}

print(Of(3))
```

Case: [control/block-lets-go.kz](../corpus/control/block-lets-go.kz)
```kurz
class Box(int N)

mut weak Box? seen = null
{
    b = Box(4)
    seen = b
    print(seen?.N ?? 0)
}
// the end of the block let go of `b`, the one reference that kept the box
print(seen == null ? "gone" : "still there")
```

Case: [control/block-scope.kz](../corpus/control/block-scope.kz)
```kurz
n = 2
{
    more = n + 1
    print(more)
}
print(more)
```

Case: [control/block-no-value.kz](../corpus/control/block-no-value.kz)
```kurz
n = {
    3
}
print(n)
```

Case: [control/loop-brace-below.kz](../corpus/control/loop-brace-below.kz)
```kurz
mut n = 0
loop
{
    n = n + 1
    if n > 3 {
        break
    }
}
print(n)
```
