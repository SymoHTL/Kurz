# 9. Outcomes and errors

Every function declares every outcome that can happen under normal use.

### O1 (decided, §5) The return type is a union, and its first case is success

A function that can end in more than one way returns a union. The first case is the success
case. A function returns a case by returning a value of it.

Case: [outcomes/unwrap.kz](../corpus/outcomes/unwrap.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

int | NotFound Twice(int id) {
    value = Find(id)
    return value * 2
}

match Twice(1) {
    int n => print(n)
    NotFound => print("none")
}
match Twice(2) {
    int n => print(n)
    NotFound => print("none")
}
```

The first case is the success case by its place, so no case becomes a success it was not: D9 says
when a union takes the value of another, and O3 where a case that leaves a function through a call
is listed; each says what it was chosen against and its cost.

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

Case: [outcomes/case-as-success.kz](../corpus/outcomes/case-as-success.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

NotFound Lost(int id) {
    value = Find(id)
    print(value)
    return NotFound
}

print(Lost(1))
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

Case: [outcomes/success-case-takes-no-part.kz](../corpus/outcomes/success-case-takes-no-part.kz)
```kurz
bool | short Check(int id) {
    if id == 1 {
        return true
    }
    return short(id)
}

// the short that leaves Check goes to Load's int case, which it widens into, and not to Load's success (O3)
short | int Load(int id) {
    ok = Check(id)
    print(ok)
    return int(0)
}

match Load(2) {
    short s => print("short {s}")
    int i => print("int {i}")
}
```

Where a function writes a type parameter as that first case, `V | Stop`, the success of a call is what
`V` stands for, whole: `V | Stop Got<V>(V value)` called with an `int | string` gives the `int | string`,
in generic code and outside of it, and `Stop` is the one case that leaves (§5). Where its cases are
written out, `int | string | Stop`, the first alone is the success, as anywhere. A type argument that
holds `Stop` itself, an `int | Stop` for that `V`, is an error at the call, since no value tells the two
apart (§5).

What follows is *(assumed, §5)*. The error is `type-mismatch`, and any case the function
writes beside its type parameter is such a `Stop`. A function that writes `V` alone gives the whole type
argument too, and so does a message, a method and a call of a function whose type is written so. The type
of the result is the one union of all its cases, which a message names, so that a variable of `int | string
| Stop` takes each of them and a `match` names each; the arms of a postfix `else` name the cases beside the
success (O5). A named union and a `T?` are one case as everywhere, and a `V` that is `Stop` itself is that
one case (T34). A `Stop?` holds `Stop`, and is the same error. Where only a copy of a generic function
shows that the type argument holds such a case, the build says `not supported` to the call in that copy.

Case: [outcomes/union-argument-whole.kz](../corpus/outcomes/union-argument-whole.kz)
```kurz
data Stop(int At)

// what `V` stands for is the success whole, and `Stop` the one case beside it
V | Stop Got<V>(V value, int n) {
    if n == 0 {
        return Stop(1)
    }

    return value
}

V | Stop Again<V>(V value, int n) {
    V got = Got(value, n) // a `Stop` leaves, and no case of `V` does
    return got
}

V Same<V>(V value) => value

int | string | Stop Written(int | string value) {
    return Got(value, 1)
}

void Show(int | string value) {
    match value {
        int n => print("number {n}")
        string s => print("text {s}")
    }
}

int | string name = "lamp"
int | string count = 7
Show(Again(name, 1) else { Stop => "none" })
Show(Again(count, 1) else { Stop => "none" })
Show(Again(name, 0) else { Stop => "none" })
Show(Same(name))
match Again(name, 1) {
    int n => print("number {n}")
    string s => print("text {s}")
    Stop => print("stop")
}
int | string | Stop whole = Again(name, 0)
match whole {
    int n => print("number {n}")
    string s => print("text {s}")
    Stop s => print("stop {s.At}")
}

// a result whose cases are written out has its first alone as the success (O1)
length = Written(name) else {
    string => 9
    Stop => 0
}
print(length)

// a named union is one value, so that a type it holds stands beside it as a case of its own
union Tree(int, string, List<Tree>)

T | string Named<T>(T value, int n) {
    if n == 0 {
        return "none"
    }

    return value
}

string Told<T>(T value, int n) {
    T | string held = Named(value, n)
    return match held {
        string s => "beside {s}"
        else => "whole"
    }
}

int | string Passed(Tree tree, int n) {
    Tree held = Named(tree, n) // the `string` beside it leaves
    return held == tree ? 1 : 0
}

Tree tree = ["leaf", 1]
print(Told(tree, 0))
print(Told(tree, 1))
print(Passed(tree, 0) else { string => 8 })
print(Passed(tree, 1) else { string => 8 })
```

Case: [outcomes/union-argument-of-a-member.kz](../corpus/outcomes/union-argument-of-a-member.kz)
```kurz
data Stop

class Box<V>(V held) {
    V Held = held

    pub V | Stop Take(int n) => n == 0 ? Stop : Held

    pub V | Stop Again(int n) {
        got = Take(n)
        print("again")
        return got
    }
}

data Pair<V>(V Left, V Right) {
    pub V | Stop At(int n) => match n {
        0 => Left
        1 => Right
        else => Stop
    }
}

// the function a value holds, whose type is written with `V`
V | Stop Run<V>(() => V | Stop f) {
    got = f()
    print("ran")
    return got
}

void Show(int | string value) {
    match value {
        int n => print("number {n}")
        string s => print("text {s}")
    }
}

int | string name = "lamp"
box = Box<int | string>(name)
Show(box.Again(1) else { Stop => 0 })
match box.Again(0) {
    int n => print("number {n}")
    string s => print("text {s}")
    Stop => print("stop")
}
pair = Pair<int | string>(name, 4)
Show(pair.At(0) else { Stop => 0 })
Show(pair.At(1) else { Stop => 0 })
Show(Run<int | string>(() => box.Take(1)) else { Stop => 0 })
```

Case: [actors/message-union-argument.kz](../corpus/actors/message-union-argument.kz)
```kurz
data Stop

actor Keeper<V: Crosses>(V held) {
    V Held = held

    pub V | Stop Take(int n) => n == 0 ? Stop : Held

    pub V Now() => Held
}

void Show(int | string value) {
    match value {
        int n => print("number {n}")
        string s => print("text {s}")
    }
}

int | string name = "lamp"
keeper = spawn Keeper<int | string>(name)
Show(keeper.Take(1) else { Stop => 0 })
Show(keeper.Take(0) else { Stop => 0 })
now = keeper.Now()
print(now == name ? "kept" : "lost")
```

Case: [outcomes/union-argument-held-twice.kz](../corpus/outcomes/union-argument-held-twice.kz)
```kurz
data Stop(int At)

V | Stop Got<V>(V value, int n) {
    if n == 0 {
        return Stop(1)
    }

    return value
}

int | Stop one = Stop(5)
kept = Got(3, 1) else { Stop => 0 }
print(kept)

// whether this `Stop` is the value or the case beside it, nothing tells
twice = Got<int | Stop>(one, 1) else { Stop s => s.At }
print(1)
```

### O2 (decided, §5) The unwrap rule

Calling such a function yields the success value directly. Every other case leaves the calling
function at that point and becomes its result. Of a function that writes a type parameter as its
success the value is the whole type argument, so that no case of it leaves (O1).

Case: [outcomes/unwrap.kz](../corpus/outcomes/unwrap.kz)

Case: [outcomes/union-argument-whole.kz](../corpus/outcomes/union-argument-whole.kz)

Case: [outcomes/union-argument-of-a-member.kz](../corpus/outcomes/union-argument-of-a-member.kz)

Case: [outcomes/item-is-no-outcome.kz](../corpus/outcomes/item-is-no-outcome.kz)
```kurz
data Wrong(int N)

int | Wrong First(List<int | Wrong> kept) {
    one = kept[0] // an item is no call: the case `Wrong` stays in the function
    int | Wrong two = kept[1]
    print("read {one}, {two} and {kept[0]}")
    return 7
}

match First([Wrong(3), 4]) {
    int n => print("number {n}")
    Wrong w => print("wrong {w.N}")
}

List<int | Wrong> all = [1, 1, Wrong(1)]
print("{all[0] == all[1]} {all[0] == all[2]}")
```

Case: [outcomes/void-case-passed-on.kz](../corpus/outcomes/void-case-passed-on.kz)
```kurz
data Bad

int | void F(int i) {
    if i == 1 {
        return
    }

    return i
}

// the `void` case of F leaves G as G's `void` case, with no `else`, and carries no value
int | void G(int i) {
    x = F(i)
    return x + 1
}

int | Bad | void H(int i) {
    if i == 1 {
        return
    }

    if i == 2 {
        return Bad
    }

    return i
}

// the `void` case no arm takes leaves K as K's `void` case
int | void K(int i) {
    x = H(i) else {
        Bad => 0
    }

    return x + 1
}

for i in 1..2 {
    match G(i) {
        int n => print(n)
        void => print("none")
    }
}

for i in 1..3 {
    match K(i) {
        int n => print(n)
        void => print("none")
    }
}
```

### O3 (decided, §5) Honest signatures

A case that can leave a function this way has to be listed in that function's own return type.
Otherwise the call is the compile error `unlisted-case`.

Case: [outcomes/unlisted-case.kz](../corpus/outcomes/unlisted-case.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

int Twice(int id) {
    value = Find(id)
    return value * 2
}

print(Twice(1))
```

It is listed as a case after the first one, which is the success case (O1): a return type that is no
union lists none, so `NotFound Lost()` whose body calls an `int | NotFound Find()` and lets the
`NotFound` leave is `unlisted-case`, as Rust's `?` fills only the `Err` side. It was chosen against
a case leaving as the success of the calling function, which a return type that is the case itself,
or that names it first, would let it do; the cost is that such a function needs a `match` on the
call to return the case. A case after the first lists a case that is its type and one that widens
into it (T8, T23). This goes with the rule on the success type below, whose propagated
`short` widens into `int`, against the same alternatives and at the same cost.
It also lists a case that derives from it (D6) *(assumed: the derivation)*.

Case: [outcomes/case-as-success.kz](../corpus/outcomes/case-as-success.kz)

A propagated case that would go to two of the cases after the first, a `byte` under the return type
`string | short | int`, is `unlisted-case`, and a `match` on the call picks the case. It was chosen
against the nearest case, the most derived base or the narrowest type, as C#'s better-conversion
rule picks it, under which propagation would answer differently from widening (T8, D9); the cost is
that such code needs that `match`. A propagated case that is one of the cases after the first goes
there, and no other fit is looked for, so a propagated `short` under `string | short | int` is
listed by its `short`. It was chosen as for a value (T8), against two fits being `unlisted-case`
even beside an exact case, under which such a function needs a `match` on the call; the cost is that
adding a case to a return type can change without a word which case an existing propagated case
leaves as, as a propagated `short` leaves as the `int` under `string | int` and as the `short` under
`string | int | short`, while under the alternative that addition is a compile error.

Case: [outcomes/case-fits-two-cases.kz](../corpus/outcomes/case-fits-two-cases.kz)
```kurz
string | byte Get(int id) {
    if id == 1 {
        return "one"
    }
    return byte(id)
}

string | short | int Load(int id) {
    got = Get(id)
    return got
}

match Load(1) {
    string s => print(s)
    short n => print(n)
    int i => print(i)
}
```

Case: [outcomes/case-is-its-case.kz](../corpus/outcomes/case-is-its-case.kz)
```kurz
string | short Get(int id) {
    if id == 1 {
        return "one"
    }
    return short(id)
}

string | short | int Load(int id) {
    got = Get(id)
    return got
}

match Load(2) {
    string s => print(s)
    short n => print("short {n}")
    int i => print("int {i}")
}
```

A propagated case is looked for among the cases after the first only, so in `short | int F()`
calling `bool | short G()` the `short` widens into `int` and leaves as `F`'s `int` case. It was
chosen against `unlisted-case`, with a `match` on the call picking the case; Rust's `?` converts
the error into the error type of the calling function and never looks at its success type; the cost
is that a propagated case that is exactly the success type leaves as another case, by widening,
without a word.

Case: [outcomes/success-case-takes-no-part.kz](../corpus/outcomes/success-case-takes-no-part.kz)

### O4 (decided, §5) Keeping all cases

A call is not unwrapped when it is the subject of a `match`, or when its result goes into a variable with a written union type. A written union type holds every case the call can return:
`int | NotFound result = Find(id)` with a `Find` that can also return `Invalid` is `type-mismatch` (T1), as an assignment in C# must fit its type; the other cases are kept by naming them, or
handled by a `match` (against a written type as a filter that lets the missing cases leave the function as O2 says, under which a declaration ends the function on some paths without a word;
the cost is that a function with five cases forces a five-case type on every variable that keeps its result). A written type that is the success case itself, `User?` for a call that returns
`User? | DbError`, names no other case and is unwrapped as O2 says; one that names any case beyond the success case names them all.
A written type the success case converts to, `long` for an `int` success or `User?` for a `User` success, counts as the success case itself: the call unwraps and the value widens as in
an assignment. A call passed as an argument to a parameter whose written type is a union keeps its cases as such a variable
keeps them, so that `Show(long.Parse(s))` with `void Show(long | ParseError x)` passes the whole union (§5); so does a call passed to a parameter of a constructor, which a field of a written
union holds (§5), and an item of a list literal whose written item type is a union (§5). Of two functions of one name, one that takes the union and one that takes the success case, such a
call runs the one that takes the union, its exact fit (F13) (§5); that pick is made among the functions that fit exactly, so of `Show(int n)` and `Show(long | NotFound x)`, `Show(Find(1))`
runs `Show(int n)` and the other cases leave the caller (§5). A parameter whose type is a type parameter the call infers, `Same(Find(1))`, is no written union: the call unwraps, and the type
parameter is the success case (§5). A parameter whose written union holds a type parameter, `void F<T>(T | NotFound x)`, keeps the cases where it names one beyond the success, as a variable
of that type, and `T` is inferred from the success (§5). A parameter whose union names some of the call's cases beyond the success and not all is `type-mismatch` where the name of the
function that takes the argument has one function, as for a variable; a parameter of the success case or of a type it converts to unwraps the call, a union that names no case of the call
beyond the success, `int | string` for an `int | NotFound` call, among them, at a parameter as at a variable; a lambda's and a function value's parameter and a named argument follow the same
rule; and a call inside an expression, `Show(Find(1) + 1)`, unwraps; a list literal takes its written item type from the type that stands where it does, a declaration's, a parameter's or a
result's (M11); an exact fit of a call whose cases a parameter keeps or unwraps (F13) is its whole union at a parameter that keeps the cases and its success case at one that unwraps it, so
that a function of each kind both fit exactly; two functions that fit with a widening, neither exactly, are `ambiguous-call` (F13), both of them keeping the cases or one keeping
them and one unwrapping the call, `Show(long n)` beside `Show(long | NotFound x)`; and a call that fits none of two or more functions of its name is `argument-mismatch` (F13), and one with
an argument of a type the one function of its name does not take `type-mismatch` (T1), each alone, with no `unlisted-case` for a case of a call among its arguments beside it (E1) *(assumed, §5)*.
A parameter whose type is a union by a type argument written at the call, `Same<int | NotFound>(Find(1))`,
or by the type of the list a method is called on, `xs.Add(Find(1))` on a `List<int | NotFound>`, is a written union and keeps the cases, so that a call unwraps at a type parameter where the
arguments infer it (§5). A parameter whose union holds a type parameter takes from a call that keeps the cases its success alone, so that `Report(Find(2))` with `void Report<T>(T | NotFound
found)` and a `Find` of `int | NotFound | Rejected` gives `T` = `int`, and `Rejected`, which the union does not name, makes the call `type-mismatch` (T1), as for a variable of `int |
NotFound` (§5); an argument that is no call binds the type parameter to its own type less the cases the union names, a variable of `int | NotFound | Rejected` giving `T` = `int | Rejected`
(§5). Where another case of the union holds the type parameter, an argument of that case's shape is read through it, before the readings of an argument that is no call above and of a literal
below, so that `void Wide<T>(T | List<T> x)` with a `List<int>` gives `T` = `int` (§5). A union with a type parameter that names no case of the call beyond the success unwraps the call, and
a literal of a type the union does not name binds the type parameter to its own type, as at a bare type parameter (T27), so that `F(Find(1))` and `F(5)` with `void F<T>(T | string x)` both
give `T` = `int` (§5, asked of `F(Find(1))` and `F(5)` alone). A list literal of calls is read as such a call is: of `Show(List<int> xs)` and `Show(List<int | NotFound> xs)`,
`Show([Find(1)])` runs the one whose item type keeps the cases (§5). The shapes are the four that the inference reads inside a type, and no other: a list, a map, a `data` type of the same
name and a function type of the same count of parameters; an argument union with cases of both shapes gives each case of a shape to the case of that shape and the rest to the bare type
parameter, and where the two give the type parameter different types, `string | List<int>` for `T | List<T>`, the call is `cannot-infer` (T27); a literal of a case the union names, `F("a")`,
is `cannot-infer`, as a variable of `string` is; a variable of `int | bool` passed to `F` gives `T` = `int | bool`; two type parameters in one union, `void G<T, U>(T | U | NotFound x)`, are
`cannot-infer` (T27); a list literal fits a parameter exactly by the whole union of each item call whose cases the item type keeps, and by the literal's own item type for every other item, a
call the item type unwraps among them, so that `[Find(1), 2]` runs `Show(List<int> xs)`; among the functions a list literal of calls fits, exactness decides first and keeping the cases only
among those that fit exactly, as for a call passed directly; and two functions whose item types keep the cases with a widening are `ambiguous-call` (F13) *(assumed, §5)*.

A side of `c ? a : b` (T40) and an arm of a `match` used as a value (C9) keep the cases of a call wherever
the call alone would keep them: at a variable, a field, an item or an entry of a map of a written union, at a
`return`, at a parameter and an item of a list literal as said of a call, and as the subject of a `match`, so
that `string | TooLong s = n > 5 ? Cut(text) : "short"` holds the `TooLong` and goes on. An argument that is
a conditional or a `match` is read with the parameter's type (§5). *(assumed, §5: a
field after `with` keeps the cases, of the call alone as of a side and an arm; the
right side of `??` is an operand, where a call, a side and an arm are all unwrapped (O2, N4); with several
functions of the name, or a parameter whose type hangs on the argument, the sides and the arms give the type
by themselves, the one type of their successes and then every other case of their calls, and the function is
picked by it; where a value does not go into that union, each call stands for its success and its other cases
leave the function; and an `attempt` (U46) or a use of a keyword (J11) on a side or in an arm is read as it
is alone in that place.)*

Case: [outcomes/match-call.kz](../corpus/outcomes/match-call.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

match Find(2) {
    int n => print(n)
    NotFound => print("none")
}
```

Case: [outcomes/keep-explicit-type.kz](../corpus/outcomes/keep-explicit-type.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

int | NotFound result = Find(1)
match result {
    int n => print(n)
    NotFound => print("none")
}
```

Case: [outcomes/keep-partial-type.kz](../corpus/outcomes/keep-partial-type.kz)
```kurz
data NotFound

int | NotFound | Invalid Find(int id) {
    if id == 1 {
        return 10
    }
    if id == 2 {
        return Invalid
    }
    return NotFound
}

int | NotFound result = Find(1)
match result {
    int n => print(n)
    NotFound => print("none")
}
```

Case: [outcomes/keep-argument.kz](../corpus/outcomes/keep-argument.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

void Show(long | ParseError x) {
    match x {
        long n => print(n)
        ParseError e => print(e)
    }
}

void Report(int | NotFound found) {
    match found {
        int n => print(n)
        NotFound => print("none")
    }
}

// a parameter whose written type is a union takes the call's cases, as a variable of that type does
Show(long.Parse("42"))
Show(long.Parse("4x"))
Report(found: Find(1))
Report(Find(2))
```

Case: [outcomes/keep-argument-overload.kz](../corpus/outcomes/keep-argument-overload.kz)
```kurz
void Show(long n) {
    print("a long: {n}")
}

void Show(long | ParseError x) {
    print("the union")
}

// the union is the call's whole type, so the function that takes it is the exact fit
Show(long.Parse("1"))
Show(5L)
```

Case: [outcomes/keep-field.kz](../corpus/outcomes/keep-field.kz)
```kurz
data NotFound

data Box(int | NotFound Value)

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

void Report(int | NotFound found) {
    match found {
        int n => print(n)
        NotFound => print("none")
    }
}

// a constructor's parameter is a field of a written union, which holds the call's cases
Report(Box(Find(1)).Value)
Report(Box(Find(2)).Value)
```

Case: [outcomes/keep-side.kz](../corpus/outcomes/keep-side.kz)
```kurz
data TooLong

string | TooLong Cut(string text) => text.Bytes.Count > 5 ? TooLong : text

void Show(string | TooLong shown) {
    match shown {
        string s => print(s)
        TooLong => print("too long")
    }
}

class Page(mut string | TooLong Title)

// a side of `c ? a : b` keeps the cases of its call wherever the call alone would: here at a `return`
string | TooLong Titled(bool cut) => cut ? Cut("longer") : "whole"

void Tell(bool cut) {
    string | TooLong title = cut ? Cut("longer") : "whole"
    Show(title)

    page = Page(cut ? Cut("longer") : "whole")
    Show(page.Title)
    page.Title = cut ? Cut("cut") : Cut("cut")
    Show(page.Title)

    Show(Titled(cut))
    Show(cut ? Cut("longer") : "whole")

    List<string | TooLong> titles = [cut ? Cut("longer") : "whole", "last"]
    Show(titles[0])

    mut named = Map<int, string | TooLong>()
    named[1] = cut ? Cut("longer") : "whole"
    match named[1] {
        string s => print(s)
        TooLong => print("too long")
        null => print("none")
    }

    match cut ? Cut("longer") : "whole" {
        string s => print(s)
        TooLong => print("too long")
    }
}

Tell(true)
Tell(false)
```

Case: [outcomes/keep-arm.kz](../corpus/outcomes/keep-arm.kz)
```kurz
data TooLong

string | TooLong Cut(string text) => text.Bytes.Count > 5 ? TooLong : text

void Show(string | TooLong shown) {
    match shown {
        string s => print(s)
        TooLong => print("too long")
    }
}

// an arm of a `match` used as a value keeps the cases of its call wherever the call alone would
string | TooLong Titled(int n) => match n {
    1 => Cut("longer")
    else => "whole"
}

void Tell(int n) {
    string | TooLong title = match n {
        1 => Cut("longer")
        else => "whole"
    }
    Show(title)
    Show(Titled(n))
    Show(match n {
        1 => Cut("longer")
        else => "whole"
    })

    List<string | TooLong> titles = ["first", match n {
        1 => Cut("longer")
        else => "whole"
    }]
    Show(titles[1])

    // a side whose value is a `match`: the arm keeps them through both
    Show(n < 3 ? match n {
        1 => Cut("longer")
        else => "whole"
    } : "none")
}

Tell(1)
Tell(2)
```

Case: [outcomes/keep-side-overload.kz](../corpus/outcomes/keep-side-overload.kz)
```kurz
data TooLong

string | TooLong Cut(string text) => text.Bytes.Count > 5 ? TooLong : text

void Show(string shown) => print("plain {shown}")

void Show(string | TooLong shown) {
    match shown {
        string s => print("kept {s}")
        TooLong => print("kept too long")
    }
}

void Any<T>(T | TooLong shown) {
    match shown {
        TooLong => print("too long")
        else => print("some")
    }
}

// with two functions of the name the sides give the type by themselves, a `string`, and the function is picked by
// the cases of all their calls together, as for one call with these cases: the one whose parameter names them
void Tell(string text) {
    Show(text == "" ? "none" : Cut(text))
}

Tell("longer")
Tell("whole")
Show(1 == 2 ? "none" : "whole") // no side is a call with cases

// and so where the parameter's type hangs on the argument
for text in ["whole", "longer"] {
    Any(text == "" ? "none" : Cut(text))
}
```

Case: [outcomes/keep-side-own-success.kz](../corpus/outcomes/keep-side-own-success.kz)
```kurz
data Small(int N)

data Name(string Text)

data Fault

Name | Fault Named(int k) => k == 1 ? Fault : Name("name")

// the call's success is a `Name`, and the success of the type written is a `Small`: the call alone does not fit there, and so no side does
Small | Name | Fault x = 1 == 2 ? Small(7) : Named(3)
match x {
    Small s => print(s.N)
    Name n => print(n.Text)
    Fault => print("fault")
}
```

Case: [outcomes/side-unwraps.kz](../corpus/outcomes/side-unwraps.kz)
```kurz
data TooLong

string | TooLong Cut(string text) => text.Bytes.Count > 5 ? TooLong : text

int Size(string text) => text.Bytes.Count

// where the call alone is unwrapped, a side is too: its other case leaves the function
void | TooLong Measured(string text) {
    print(Size(text == "" ? "none" : Cut(text)))
}

void | TooLong Joined(string text) {
    print("{(text == "" ? "none" : Cut(text))}!")
}

// the right side of `??` is an operand
void | TooLong Given(string? given, string text) {
    print(given ?? (text == "" ? "none" : Cut(text)))
}

for text in ["whole", "longer"] {
    Measured(text) else {
        TooLong => print("left")
    }
}

for text in ["whole", "longer"] {
    Joined(text) else {
        TooLong => print("left")
    }
}

for text in ["whole", "longer"] {
    Given(null, text) else {
        TooLong => print("left")
    }
}

Given("given", "longer") else {
    TooLong => print("left")
}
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

Case: [outcomes/keep-items.kz](../corpus/outcomes/keep-items.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

void Report(int | NotFound found) {
    match found {
        int n => print(n)
        NotFound => print("none")
    }
}

// the list's written item type is a union, which each item of the literal holds
List<int | NotFound> items = [Find(1), Find(2)]
for f in items {
    Report(f)
}
```

Case: [outcomes/keep-argument-partial.kz](../corpus/outcomes/keep-argument-partial.kz)
```kurz
data NotFound

// `Invalid` is the case of an enum's `From` that every file sees without declaring it (D18)
int | NotFound | Invalid Find(int id) {
    if id == 1 {
        return 10
    }
    if id == 2 {
        return Invalid
    }
    return NotFound
}

void Report(int | NotFound found) {
    print(found)
}

// the parameter names `NotFound` and not `Invalid`, so it does not hold the call's cases
// `Report` is the one function of its name, so the call is `type-mismatch`, not `argument-mismatch` (F13)
Report(Find(1))
```

Case: [outcomes/generic-argument-unwraps.kz](../corpus/outcomes/generic-argument-unwraps.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

T Same<T>(T x) => x

// a type parameter the call infers is no written union, so the call unwraps: `T` is `int`, and the match lists no `NotFound`
int | NotFound Doubled(int id) {
    mut doubled = 0
    match Same(Find(id)) {
        int n => doubled = n * 2
    }
    return doubled
}

match Doubled(1) {
    int n => print(n)
    NotFound => print("none")
}
match Doubled(2) {
    int n => print(n)
    NotFound => print("none")
}
```

Case: [outcomes/union-without-the-cases-unwraps.kz](../corpus/outcomes/union-without-the-cases-unwraps.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

void Report(int | string value) {
    match value {
        int n => print(n)
        string s => print(s)
    }
}

// `int | string` names no case of the call beyond its success, so the call unwraps and `NotFound` leaves `Shown`
int | NotFound Shown(int id) {
    Report(Find(id))
    int | string kept = Find(id)
    Report(kept)
    return 0
}

match Shown(1) {
    int n => print("done")
    NotFound => print("none")
}
match Shown(2) {
    int n => print("done")
    NotFound => print("none")
}
```

Case: [outcomes/keep-argument-exact-fit-first.kz](../corpus/outcomes/keep-argument-exact-fit-first.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

void Show(int n) {
    print("the success")
}

void Show(long | NotFound x) {
    print("the union")
}

// `Show(int)` fits the success exactly, and the union needs a widening: the exact fit runs, and `NotFound` leaves `Shown`
int | NotFound Shown(int id) {
    Show(Find(id))
    return 0
}

match Shown(1) {
    int n => print("done")
    NotFound => print("none")
}
match Shown(2) {
    int n => print("done")
    NotFound => print("none")
}
```

Case: [outcomes/keep-argument-ambiguous.kz](../corpus/outcomes/keep-argument-ambiguous.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

void Show(long | NotFound x) {
    print("long")
}

void Show(double | NotFound x) {
    print("double")
}

// both functions keep the cases with a widening, and neither fits exactly
Show(Find(1))
```

Case: [outcomes/keep-argument-ambiguous-widening.kz](../corpus/outcomes/keep-argument-ambiguous-widening.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

void Show(long n) {
    print("the success")
}

void Show(long | NotFound x) {
    print("the union")
}

// one function takes the success with a widening and one keeps the cases with a widening: neither fits exactly, in a
// function whose result lists `NotFound`, where the one that unwraps the call would pass the case on
int | NotFound Run() {
    Show(Find(1))
    return 0
}
```

Case: [outcomes/keep-argument-generic-union.kz](../corpus/outcomes/keep-argument-generic-union.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

void Report<T>(T | NotFound found) {
    match found {
        NotFound => print("none")
        else => print("found")
    }
}

// `T | NotFound` names a case of the call beyond its success, so it keeps the cases, and `T` is `int`
Report(Find(1))
Report(Find(2))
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

Case: [outcomes/generic-union-takes-the-success.kz](../corpus/outcomes/generic-union-takes-the-success.kz)
```kurz
data NotFound
data Rejected

int | NotFound | Rejected Find(int id) {
    if id == 1 {
        return 10
    }
    if id == 2 {
        return Rejected
    }
    return NotFound
}

void Report<T>(T | NotFound found) {
    match found {
        NotFound => print("none")
        else => print("found")
    }
}

// `T` is the success alone, `int`, and `Rejected`, which the union does not name, does not fit `int | NotFound`
Report(Find(2))
```

Case: [outcomes/generic-union-variable-binds-the-rest.kz](../corpus/outcomes/generic-union-variable-binds-the-rest.kz)
```kurz
data NotFound
data Rejected

int | NotFound | Rejected Find(int id) {
    if id == 1 {
        return 10
    }
    if id == 2 {
        return Rejected
    }
    return NotFound
}

List<T> Wrap<T>(T | NotFound found) => List<T>()

int | NotFound | Rejected got = Find(2)
// a variable is no call: `T` is its type less the case the union names, `int | Rejected`
List<int | Rejected> kept = Wrap(got)
print(kept)
```

Case: [outcomes/generic-union-same-shape-first.kz](../corpus/outcomes/generic-union-same-shape-first.kz)
```kurz
List<T> Wide<T>(T | List<T> x) => List<T>()

List<int> xs = [1, 2]
// the list is read through the case of its shape, `List<T>`: `T` is `int`, and the result a `List<int>`
List<int> ys = Wide(xs)
print(ys)
```

Case: [outcomes/generic-union-same-shape-conflict.kz](../corpus/outcomes/generic-union-same-shape-conflict.kz)
```kurz
void Wide<T>(T | List<T> x) {
    print(1)
}

string | List<int> v = "a"
// the list's case gives `T` = `int` through `List<T>`, and the rest gives `T` = `string`: two types for one type parameter
Wide(v)
```

Case: [outcomes/generic-union-unwraps-a-call.kz](../corpus/outcomes/generic-union-unwraps-a-call.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

List<T> F<T>(T | string x) => List<T>()

int | NotFound Run() {
    // `T | string` names no case of the call beyond its success: the call unwraps, and `T` is `int`
    List<int> got = F(Find(1))
    print(got)
    return 1
}

match Run() {
    int n => print(n)
    NotFound => print("none")
}
```

Case: [outcomes/generic-union-literal.kz](../corpus/outcomes/generic-union-literal.kz)
```kurz
List<T> F<T>(T | string x) => List<T>()

// the literal binds `T` to its own type, as at a bare `T`: `int`
List<int> got = F(5)
print(got)
```

Case: [outcomes/keep-items-the-union-one.kz](../corpus/outcomes/keep-items-the-union-one.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

void Show(List<int> xs) {
    print("the items")
}

void Show(List<int | NotFound> xs) {
    print("the union")
}

int | NotFound Run() {
    // a list literal of calls is read as such a call: the function whose item type keeps the cases fits it exactly, and wins
    Show([Find(1)])
    return 1
}

match Run() {
    int n => print(n)
    NotFound => print("none")
}
```

Case: [outcomes/keep-written-type-argument.kz](../corpus/outcomes/keep-written-type-argument.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

T Same<T>(T x) => x

// a type argument written as a union keeps the cases of the call
match Same<int | NotFound>(Find(2)) {
    int n => print(n)
    NotFound => print("none")
}
```

Case: [outcomes/keep-list-item-type.kz](../corpus/outcomes/keep-list-item-type.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

// the item type of the list a method is called on is a written union, and keeps the cases of the call
mut List<int | NotFound> ys = []
ys.Add(Find(1))
ys.Add(Find(2))
print(ys)
```

Case: [outcomes/generic-union-two-parameters.kz](../corpus/outcomes/generic-union-two-parameters.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

void G<T, U>(T | U | NotFound x) {
    print("g")
}

// two type parameters in one union: neither is inferred, so the call is `cannot-infer` unless it writes them
G(Find(1))
```

Case: [outcomes/generic-union-variable-own-type.kz](../corpus/outcomes/generic-union-variable-own-type.kz)
```kurz
List<T> F<T>(T | string x) => List<T>()

int | bool got = 1
// a variable binds `T` to its own type, which names no case of the union: `int | bool`
List<int | bool> kept = F(got)
print(kept)
```

Case: [outcomes/generic-union-literal-of-a-named-case.kz](../corpus/outcomes/generic-union-literal-of-a-named-case.kz)
```kurz
List<T> F<T>(T | string x) => List<T>()

// a literal of the case the union names leaves `T` nothing, as a variable of `string` does
got = F("a")
print(got)
```

### O5 (decided, §5) Postfix `else`

`call else { Case => ... }` handles the listed cases at the call. A case that is not listed still propagates (O2, O3). An arm either recovers with a value, which takes the place of the success value; or returns another case from the
calling function; or throws; or does a `break` or a `continue` of the loop around the call, as a `break` in an arm of Rust's `match` has the type `!` and C#'s `catch` can `break` (§5); with no loop around the call, either is
`break-outside-loop`, as a jump with no loop around it in its function or its lambda is (C7, C12; §8). A call in a `for`'s collection stands outside that loop, which reads it once before its first round, as Rust lowers a `for`'s head,
and in a `while`'s condition, which each round reads, a `break` or a `continue` with no label in an arm is `break-outside-loop` at the jump, as Rust refuses one (E0590), and one with a label leaves the loop it names *(assumed, §5: the
reading of a loop's header)*. When the success case is `void` (O10) there is no value to recover with, and an arm is a statement, or a block of statements between braces, after which the program goes on
after the call; `print("none")` in O10's case is such an arm. A block of statements is allowed in every arm; its last statement is what the arm does. *(proposed: the record shows one statement per arm)* An arm is read as an arm of
`match` (C4): one that names an interface the call's cases implement, or a class or a `data` type they derive from, covers those cases, as C#'s `catch (IOException e)` catches the exceptions derived from its type (§5, against
`type-mismatch` as built); one that names a type the call cannot return beside its success is `type-mismatch` (T1), as such an arm of `match` is. An arm `void =>` over a call whose success is another case takes the call's `void` case,
which has no payload and gives the arm nothing to hold, as the `void` arm of `match` does (O10) *(assumed: §5's `void` case read with C4)*. An arm `else v` binds the cases no arm before it handled, as it binds them in `match` (C9; §5).
An arm that opens with `match` has that `match` as its value, as an arm of a `match` used as a value has (C9; §5); where the call's success is `void` (O10), or where no arm of that `match` is an expression, each arm a statement, a block
or such a `match` in turn, the `match` is a `match` used as a statement, and so is a `match` that opens an arm of it, at every depth (§5, against the first depth alone, a deeper one `not supported`). Where the success is `void`, an arm
of such a `match` that is a value is `syntax` at that arm, a value on its own being no statement (F5, E4), whatever its other arms are; and where the success is another type and no arm of the `match` is an expression, the arm of `else`
completes with none, `syntax` at the line of the `match` (O5). Where the success is another type and one arm of the `match` is an expression, the `match` is a value, and an arm of it that gives none is `syntax` at that arm: a block or a
statement, a `return` among them (C9), and a call with a `void` success (O10), so that a `match` whose every arm is such a call is `syntax` at each arm *(assumed, §5: the build's reading)*.

Case: [outcomes/else-binds.kz](../corpus/outcomes/else-binds.kz)
```kurz
// in a postfix `else`, `else v` binds the cases no arm before it handled, here the one case `Denied`
data NotFound
data Denied(string Who)

int | NotFound | Denied Find(int id) {
    if id == 1 {
        return 10
    }

    if id == 2 {
        return NotFound
    }

    return Denied("Ann")
}

int OrZero(int id) {
    value = Find(id) else {
        NotFound => 0
        else v => {
            print("denied to {v.Who}")
            return -1
        }
    }
    return value
}

print(OrZero(1))
print(OrZero(2))
print(OrZero(3))
```

Case: [outcomes/else-recover.kz](../corpus/outcomes/else-recover.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

int OrZero(int id) {
    value = Find(id) else {
        NotFound => 0
    }
    return value
}

print(OrZero(1))
print(OrZero(2))
```

Case: [outcomes/else-transform.kz](../corpus/outcomes/else-transform.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

data Missing(int Id)

int | Missing Need(int id) {
    value = Find(id) else {
        NotFound => return Missing(id)
    }
    return value
}

match Need(2) {
    int n => print(n)
    Missing m => print("missing {m.Id}")
}
```

Case: [outcomes/else-arm-break.kz](../corpus/outcomes/else-arm-break.kz)
```kurz
data Bad(int N)

int | Bad F(int i) {
    if i == 2 {
        return Bad(i)
    }

    return i
}

// an arm of a postfix `else` may `break` or `continue` the loop around the call (O5)
for i in 0..<5 {
    n = F(i) else {
        Bad => break
    }

    print(n)
}

for i in 0..<5 {
    n = F(i) else {
        Bad => continue
    }

    print(n)
}

print("after")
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

Case: [outcomes/else-arm-break-for-collection.kz](../corpus/outcomes/else-arm-break-for-collection.kz)
```kurz
data Bad(int N)

List<int> | Bad Items(int i) {
    if i == 1 {
        return Bad(i)
    }

    return [i, i]
}

// a call in a `for`'s collection stands outside that loop, which reads it once before its first round, so that a `break` in an arm
// of its postfix `else` leaves the loop around the `for` (O5)
for i in 0..<3 {
    for x in Items(i) else {
        Bad => break
    } {
        print(x)
    }

    print("round {i}")
}

print("after")
```

Case: [outcomes/else-arm-break-while-condition.kz](../corpus/outcomes/else-arm-break-while-condition.kz)
```kurz
data Bad(int N)

int | Bad F(int i) {
    if i == 2 {
        return Bad(i)
    }

    return i
}

// a `while`'s condition is read at each round, so a `break` with no label in an arm of a postfix `else` there is
// `break-outside-loop` at the jump, as Rust refuses one (O5, C7)
for i in 0..<3 {
    mut k = 0
    while F(k) else {
        Bad => break
    } < 5 {
        print(k)
        k = k + 1
    }

    print(i)
}

print("after")
```

Case: [outcomes/else-arm-break-after-loop.kz](../corpus/outcomes/else-arm-break-after-loop.kz)
```kurz
data Bad(int N)

int | Bad F(int i) {
    if i == 2 {
        return Bad(i)
    }

    return i
}

int Two(int a, int b) => a * 10 + b

// a loop in the block of an arm of a postfix `else` leaves no label of its own to an `else` after it in the same statement, whose
// `break` leaves the loop around the call (O5)
int G() {
    for i in 0..<4 {
        n = Two(F(i + 5) else {
            Bad => {
                while true {
                    return 100
                }
            }
        }, F(i) else {
            Bad => break
        })
        print(n)
    }

    return -1
}

print(G())
```

Case: [outcomes/else-arm-match.kz](../corpus/outcomes/else-arm-match.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }

    return NotFound
}

int Look(int id, int mode) {
    return Find(id) else {
        NotFound => match mode {
            2 => 1
            else => 0
        }
    }
}

print(Look(3, 2))
print(Look(3, 5))
print(Look(1, 2))
```

Case: [outcomes/else-arm-match-nested.kz](../corpus/outcomes/else-arm-match-nested.kz)
```kurz
// a `match` that opens an arm of `else` and gives no arm a value, each arm a `return` or such a `match` in turn, is a statement
data NotFound

int | NotFound Find(int n) {
    if n == 0 {
        return 7
    }

    return NotFound
}

int Get(int n, int k, int j) {
    v = Find(n) else {
        NotFound => match k {
            1 => match j {
                1 => return 0
                else => return 1
            }
            else => return -1
        }
    }

    return v
}

print(Get(1, 1, 1))
print(Get(1, 1, 2))
print(Get(1, 2, 1))
print(Get(0, 1, 1))
```

Case: [outcomes/else-arm-match-leaves.kz](../corpus/outcomes/else-arm-match-leaves.kz)
```kurz
// a `match` that opens an arm of `else` and gives no arm a value, each arm a `return`, is a `match` used as a statement
data NotFound

int | NotFound Find(int n) {
    if n == 0 {
        return 7
    }

    return NotFound
}

int Get(int n, int k) {
    v = Find(n) else {
        NotFound => match k {
            1 => return 0
            else => return -1
        }
    }

    return v
}

print(Get(1, 1))
print(Get(0, 1))
```

Case: [outcomes/else-arm-match-void.kz](../corpus/outcomes/else-arm-match-void.kz)
```kurz
// where the call's success is `void`, a `match` that opens an arm of `else` is a `match` used as a statement
data NotFound

void | NotFound Save(int n) {
    if n == 0 {
        return
    }

    return NotFound
}

Save(1) else {
    NotFound => match 1 {
        1 => print("one")
        else => print("other")
    }
}
```

Case: [outcomes/else-arm-match-mixed.kz](../corpus/outcomes/else-arm-match-mixed.kz)
```kurz
// where the call's success is another type and one arm of the `match` that opens an arm of `else` is an expression, the `match` is a value, and an arm of it that gives none is `syntax` at that arm
data Bad

int | Bad Get(int n) {
    if n == 1 {
        return Bad
    }

    return n
}

x = Get(1) else {
    Bad => match 1 {
        1 => 5
        else => print(2)
    }
}
print(x)
```

Case: [outcomes/else-partial.kz](../corpus/outcomes/else-partial.kz)
```kurz
data NotFound

int | NotFound | Invalid Find(int id) {
    if id < 0 {
        return Invalid
    }
    if id == 1 {
        return 10
    }
    return NotFound
}

int | Invalid OrZero(int id) {
    value = Find(id) else {
        NotFound => 0
    }
    return value
}

match OrZero(2) {
    int n => print(n)
    Invalid => print("invalid")
}
match OrZero(-1) {
    int n => print(n)
    Invalid => print("invalid")
}
```

Case: [outcomes/else-throw.kz](../corpus/outcomes/else-throw.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

print("before")
value = Find(2) else {
    NotFound => throw
}
print(value)
```

An `else` with no arms handles no case: after a call with cases each of them propagates, as a case no
arm lists does, so that in top-level code each is `unlisted-case` (O9); after a call with no case beside
its success nothing can reach it, which is `unreachable-arm` at the line of the `else`, the error an
`else` arm gets there (§5).

Case: [outcomes/else-empty-propagates.kz](../corpus/outcomes/else-empty-propagates.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

// an `else` with no arms after a call with cases handles none of them: each propagates
int | NotFound Pass(int id) {
    value = Find(id) else {
    }
    return value
}

match Pass(1) {
    int n => print(n)
    NotFound => print("not found")
}
match Pass(2) {
    int n => print(n)
    NotFound => print("not found")
}
```

Case: [outcomes/else-empty-no-case.kz](../corpus/outcomes/else-empty-no-case.kz)
```kurz
int Plain() => 1

// an `else` with no arms after a call with no case beside its success: nothing can reach it
y = Plain() else {
}
print(y)
```

Case: [outcomes/else-interface-arm.kz](../corpus/outcomes/else-interface-arm.kz)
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

data NotFound

int | Dot | Square | NotFound Find(int id) {
    if id == 1 {
        return Dot()
    }
    if id == 2 {
        return Square(3)
    }
    if id == 3 {
        return NotFound
    }
    return id
}

int Size(int id) {
    value = Find(id) else {
        Shape s => s.Area()
        NotFound => 0
    }
    return value
}

print(Size(1))
print(Size(2))
print(Size(3))
print(Size(7))
```

Case: [outcomes/else-arm-no-case.kz](../corpus/outcomes/else-arm-no-case.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

value = Find(2) else {
    string s => 0
    NotFound => 0
}
print(value)
```

Case: [outcomes/else-void-arm.kz](../corpus/outcomes/else-void-arm.kz)
```kurz
data Circle(int R)
data NotFound

Circle | void | NotFound Find(int id) {
    if id == 1 {
        return Circle(1)
    }
    return NotFound
}

int R(int id) {
    Circle c = Find(id) else {
        void => return 0
        NotFound => {
            print("not found")
            Circle(5)
        }
    }
    return c.R
}

print(R(1))
print(R(2))
```

Case: [outcomes/else-void-block.kz](../corpus/outcomes/else-void-block.kz)
```kurz
data NotFound

void | NotFound Remove(int id) {
    if id != 1 {
        return NotFound
    }

    print("removed")
}

Remove(1) else {
    NotFound => {
        print("none")
    }
}
Remove(2) else {
    NotFound => {
        print("none")
    }
}
print("after")
```

### O6 (decided, §5, §6) Exceptions

An exception is for a situation the function cannot recover from. There is no `catch`. An
exception ends the actor it happens in; top-level code is the root actor, so an exception there
ends the program with the exit code 1 (against a distinct code such as 70). On AVR an exception in
any actor ends the program, since nothing there walks the actor's frames (§6). What was printed
before stays printed. A case names the exception it expects (E3); a `throw` of the program is the
run-time error `thrown`.

Case: [outcomes/else-throw.kz](../corpus/outcomes/else-throw.kz)

### O7 (decided, §5) What `throw` takes

`throw` takes a value or a text: `throw ConfigMissing(path)`, or `throw "no config"` as the short form. It is a statement and can
stand wherever one can. As an arm of `else` it can also stand alone (O5): a bare `throw` there throws the case value that reached
the arm, so the arm `NotFound => throw` throws the `NotFound`. A bare `throw` anywhere else is the compile error
`throw-needs-value`: there is no value it could mean. So is one in the arm of a `void` case, which holds no value to throw, "a
bare `throw` throws the case its arm took, and a `void` case holds none (O7)" *(assumed: §5)*. So is one in an arm `else` that
takes a `void` case no arm before it handled, "a bare `throw` throws the case its arm took, and `else` here takes the `void`
case, which holds none (O7)", while an arm `void =>` before it leaves `else` the other cases *(assumed: §5)*. *(proposed)* A bare
`throw` in a lambda is one of these, a lambda inside an arm of `else` too, since the lambda's body is not the arm *(assumed: as
§5 marks it)*. When a supervisor reads what was thrown as the `Reason` of a crashed child, its type is the union of everything
the child's code can throw, found over the whole program (against a fixed type that carries the text and the place, and against
limiting `throw` to `data` values and text). Where that code makes the text of a value whose type has a generic `data` type
derived from it (A3, D6, T19), the union holds what the text of each instantiation of the derived type that the program builds
can throw, and an instantiation the program does not build adds nothing, as Rust's monomorphization takes every instance a
program builds (§5, against what the text of every type that meets the type parameter's limit throws, and against `no-text` at
the derivation for a type parameter no limit gives a `Text()`). An instantiation the program builds is one with every type
argument named that code reached from the top-level code or from a `pub` function constructs, a generic one and each `pub` method
of an actor among them, but in a function that reads its type and that no call copies, which runs nowhere (§5), with the code the
text of such an instantiation runs *(proposed: §5 does not say what the program builds)*. The run-time errors of chapter 12 are
values of one `data` type of the runtime, a member of every such union in every build; the place and the chain id are fields of
the `Crashed` case beside `Reason`, which is this reference's reading of the record's *(assumed)* sentence that the runtime adds
them to what was thrown: they travel with the crash, not inside the thrown value; a thrown class instance is moved out of the
dying child's heap into the supervisor's with everything it reaches, which is the cost, paid once per such crash (against a
compile error for a thrown class instance). The block that reads the crash, its `Reason` among it, is U28 to U34 of chapter 19,
with the names of the runtime's type, its kinds and the order of the union's cases (U30) *(assumed: as §5 marks it)*. The bare
`throw` of an `else` arm is the `throw` that raised (E3): it throws the case value that reached the arm, and nothing is raised a
second time, because nothing catches.

A bare `throw` is a use of the arm's name, the case it throws being that name's value: after a `move`
that may have ended the name on a path that reaches the `throw`, it is `used-after-move` at the
`throw`, naming the line of the `move`, as U12 has it for every use and as rustc refuses a use of a
value after its move (E0382) (§5). It holds for every type of the name, on every path on which the name
may have moved, with U12's message, and an arm's name is declared without `mut` (V7), so that no
assignment makes it live again *(assumed, §5)*. A thrown instance of
a class that neither declares nor inherits a `Text()` (A9) is allowed, and the error line of `thrown`
prints its class's name where a thrown value's text stands (chapter 12), for a `throw` of the instance
and for a bare `throw` of such a case alike (§5). The name is the bare name of the instance's own
class, a derived instance thrown as its base giving its own, and a `print` of a `Reason` whose union
holds such a class stays `no-text`, as A7 has it (§5). A thrown value that holds such an instance, a
`data` value or a list, is allowed and has the text A3 and A4 derive from what it holds, the instance's
part of it being its class's name (§5). An instance thrown as a base that has no `Text()`, whose own
class or a base between the two declares one (A9), shows what that `Text()` gives, found when the
program runs from the instance's class, as C#'s virtual `ToString()` is, while a `print` of a value of
that base stays `no-text` (A4) (§5). An instance that a thrown `data` value or list holds as such a
base takes its text by the same rule (§5), and a `Text()` declared without `pub` is called there as one
with it (§5). A value thrown as an interface that declares no `Text()` (A10) takes the text of a thrown
class instance, what the `Text()` of the instance's own class gives, found when the program runs, else
that class's name, while a `print` of it stays `no-text` (A10) (§5). One that a thrown `data` value or
list holds takes its text by the same rule, and a `Text()` declared without `pub` is called there
*(assumed, §5: F1 and F2 read for such a value)*.

A `throw` that nothing takes shows the text of its value, and a `void` case has none (A7): a `throw` of a value of a union with a `void`
case, or of a list, a map or a `data` value whose text would show one, is `no-text` at the `throw`, as a `print` of the value is (§5).
The type of the value and those derived from it decide, since a value of a derived type may stand there (D6), and a `data` type that
declares a `Text()` shows that text and none of its fields (A4). A bare `throw` throws the case its arm took, so in the arm of a `data`
type with a field of such a union it is `no-text` too, and in the arm of the `void` case itself it is `throw-needs-value`. An instance
shows its class's `Text()` or the class's name and none of its fields, so one that holds such a value is thrown as any other *(assumed,
§5: which types decide, the bare `throw` and the instance are a reading)*.

Case: [outcomes/throw-void-case.kz](../corpus/outcomes/throw-void-case.kz)
```kurz
data NotFound

void | NotFound Remove(int id) {
    return NotFound
}

void | NotFound done = Remove(1)
throw done
```

Case: [outcomes/else-throw-after-move.kz](../corpus/outcomes/else-throw-after-move.kz)
```kurz
data Missing

int | List<int> | Missing Plain(int id) {
    if id == 1 {
        return [id, 7, 9]
    }

    if id == 2 {
        return Missing
    }

    return id
}

int Use(move List<int> l) => l.Count

int Rethrown(int id) {
    v = Plain(id) else {
        List<int> n => {
            c = Use(move n)
            print("used {c}")
            throw
        }
        Missing => 0
    }

    return v
}

print(Rethrown(3))
print(Rethrown(1))
```

Case: [outcomes/else-throw-after-move-other-path.kz](../corpus/outcomes/else-throw-after-move-other-path.kz)
```kurz
data Missing

int | List<int> | Missing Plain(int id) {
    if id == 1 {
        return [id, 7, 9]
    }

    if id == 2 {
        return Missing
    }

    return id
}

int Use(move List<int> l) => l.Count

int Rethrown(int id, bool give) {
    v = Plain(id) else {
        List<int> n => {
            if give {
                return Use(move n)
            } else {
                throw
            }
        }
        Missing => 0
    }

    return v
}

print(Rethrown(3, true))
print(Rethrown(1, true))
print(Rethrown(1, false))
```

Case: [outcomes/else-throw-after-read.kz](../corpus/outcomes/else-throw-after-read.kz)
```kurz
data Missing

int | List<int> | Missing Plain(int id) {
    if id == 1 {
        return [id, 7, 9]
    }

    if id == 2 {
        return Missing
    }

    return id
}

int Rethrown(int id) {
    v = Plain(id) else {
        List<int> n => {
            print("seen {n.Count}")
            throw
        }
        Missing => 0
    }

    return v
}

print(Rethrown(3))
print(Rethrown(1))
```

Case: [outcomes/throw-instance-without-text.kz](../corpus/outcomes/throw-instance-without-text.kz)
```kurz
data Missing

class Note(string Body, List<int> Marks)

int | Note | Missing Find(int id) {
    if id == 1 {
        return Note("note {id}", [id, id])
    }

    if id == 2 {
        return Missing
    }

    return id
}

int Rethrown(int id) {
    v = Find(id) else {
        Note n => {
            print("seen {n.Body}")
            throw n
        }
        Missing => 0
    }

    return v
}

print(Rethrown(3))
print(Rethrown(2))
print(Rethrown(1))
```

Case: [outcomes/else-throw-instance-without-text.kz](../corpus/outcomes/else-throw-instance-without-text.kz)
```kurz
data Missing

class Note(string Body, List<int> Marks)

int | Note | Missing Find(int id) {
    if id == 1 {
        return Note("note {id}", [id, id])
    }

    if id == 2 {
        return Missing
    }

    return id
}

int Rethrown(int id) {
    v = Find(id) else {
        Note n => {
            print("seen {n.Body}")
            throw
        }
        Missing => 0
    }

    return v
}

print(Rethrown(3))
print(Rethrown(2))
print(Rethrown(1))
```

Case: [outcomes/throw-derived-instance-without-text.kz](../corpus/outcomes/throw-derived-instance-without-text.kz)
```kurz
class Animal(string Name)

class Dog(int Legs) : Animal

void Fail(Animal a) {
    throw a
}

print("before")
Fail(Dog("rex", 4))
```

Case: [outcomes/throw-interface-without-text.kz](../corpus/outcomes/throw-interface-without-text.kz)
```kurz
interface Sized {
    int Size()
}

class Dot : Sized {
    pub int Size() => 1
}

void Fail(Sized s) {
    throw s
}

Fail(Dot())
```

Case: [outcomes/bare-throw.kz](../corpus/outcomes/bare-throw.kz)
```kurz
void Fail() {
    throw
}

Fail()
```

Case: [outcomes/else-throw-void-case.kz](../corpus/outcomes/else-throw-void-case.kz)
```kurz
data Circle(int R)

Circle | void Find(bool b) {
    return Circle(1)
}

// the arm of a `void` case holds no value a bare `throw` could throw
Circle | void Take(bool b) {
    Circle c = Find(b) else {
        void => throw
    }
    return c
}

print("unreached")
```

Case: [outcomes/else-throw-catchall-void.kz](../corpus/outcomes/else-throw-catchall-void.kz)
```kurz
data Circle(int R)
data NotFound

Circle | void | NotFound Find(bool b) {
    return Circle(1)
}

// the arm `else` takes the `void` case and `NotFound`, and the `void` case holds no value a bare `throw` could throw
Circle Get(bool b) {
    return Find(b) else {
        else => throw
    }
}

print("unreached")
```

Where an arm before it handles every other case, the arm `else` takes the `void` case alone, and its
bare `throw` is the same error:

Case: [outcomes/else-throw-void-alone.kz](../corpus/outcomes/else-throw-void-alone.kz)
```kurz
data Circle(int R)
data NotFound

Circle | void | NotFound Find(bool b) {
    return Circle(1)
}

// an arm of `NotFound` stands before the arm `else`, which takes the `void` case alone, and the `void` case holds no value a bare `throw` could throw
Circle Get(bool b) {
    return Find(b) else {
        NotFound => Circle(0)
        else => throw
    }
}

print("unreached")
```

Case: [outcomes/else-throw-after-void-arm.kz](../corpus/outcomes/else-throw-after-void-arm.kz)
```kurz
data Circle(int R)
data NotFound

Circle | void | NotFound Find(int id) {
    if id == 1 {
        return Circle(1)
    }
    return NotFound
}

// the arm `void =>` takes the `void` case, so the arm `else` takes `NotFound` alone, which its bare `throw` throws
Circle Get(int id) {
    return Find(id) else {
        void => return Circle(0)
        else => throw
    }
}

print(Get(1).R)
print("before")
print(Get(2).R)
```

Case: [outcomes/throw-text.kz](../corpus/outcomes/throw-text.kz)
```kurz
void Check(int n) {
    if n < 0 {
        throw "negative"
    }
}

print("before")
Check(-1)
print("after")
```

Case: [outcomes/throw-value.kz](../corpus/outcomes/throw-value.kz)
```kurz
data ConfigMissing(string Path)

print("before")
throw ConfigMissing("app.json")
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

Case: [outcomes/else-throw-void.kz](../corpus/outcomes/else-throw-void.kz)
```kurz
data NotFound

void | NotFound Find(int id) {
    if id == 1 {
        return NotFound
    }
}

void Run(int id) {
    Find(id) else {
        else => throw
    }
}

Run(2)
print("ok")
Run(1)
```

Case: [outcomes/else-throw-void-attempt.kz](../corpus/outcomes/else-throw-void-attempt.kz)
```kurz
data Big(int N)

void Work(int n) {
    if n > 1 {
        throw Big(n)
    }

    print("worked {n}")
}

// a bare `throw` in the arm `else` over a block whose value is `void` throws the case `Crashed` that reached the arm
void Run(int n) {
    attempt { Work(n) } else {
        else => throw
    }
}

// the throw is a crash of the outer child, whose `Reason` holds that case
void Read(int n) {
    attempt { Run(n) } else {
        Crashed c => {
            match c.Reason {
                Crashed<Big | RuntimeError> d => print("inner {d.Reason} at {d.Place.Line}, outer at {c.Place.Line}")
                else => print("other {c.Reason}")
            }
        }
    }
}

Read(1)
Read(2)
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

### O8 (decided, §5) `match` covers every case

A `match` on a union lists every case of the union, or ends in an `else` arm (C9). A missing case is the compile error `match-not-exhaustive`,
reported at the `match`, whose text names up to three of the cases that are missing, as an arm writes them, and counts the others *(assumed)*. A
generic type under a `closed` one, of which no arm takes every instance, is named with its type parameters, `Many<T>`, and the text asks for
`else` alone *(assumed)*. Without this, a new case in a signature would pass silently through every `match` that was written before. An arm of an
interface or of a base class covers every case whose class implements it or derives from it (C4), so a new such case goes to that arm, as a case
goes to `else`. The arms of the direct descendants of a `closed` type cover it, so that a new direct descendant is a missing case of every `match`
that lists them (K21; §4). An arm whose own type or value is an error, as `unknown-name` is at a misspelled case, holds `match-not-exhaustive`
back, and `kind-not-read` in a `match` on the kind of a type (T33), since it may be the arm that is missing: one mistake gives one error (E1), and
a case that is left out beside it is named once that arm is right. An error in the body of an arm holds neither back *(proposed, issue K1226)*.

Case: [outcomes/match-arm-unknown-type.kz](../corpus/outcomes/match-arm-unknown-type.kz)
```kurz
data Found
data Missing

int Of(Found | Missing x) => match x {
    Found => 1
    Mising => 2
}

print(Of(Missing))
```

Case: [data/enum-match-unknown-value.kz](../corpus/data/enum-match-unknown-value.kz)
```kurz
enum Plan { Free, Paid }

int Of(Plan plan) => match plan {
    Plan.Free => 0
    Plan.Payed => 9
}

print(Of(Plan.Paid))
```

Case: [outcomes/match-not-exhaustive.kz](../corpus/outcomes/match-not-exhaustive.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

match Find(2) {
    int n => print(n)
}
```

Case: [outcomes/match-implementing-arm-no-else.kz](../corpus/outcomes/match-implementing-arm-no-else.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

void Show(Shape s) {
    match s {
        Square q => print("square {q.Side}")
    }
}

Show(Square(3))
```

A `match` that lists every case of a named union (D22) covers it with no `else`.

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

### O9 (decided, §5) Top-level code has no caller

Top-level code has no signature to list a case in, so a call there has to handle every case that
is not success. Letting one propagate is the compile error `unlisted-case`.

Case: [outcomes/top-level-unlisted.kz](../corpus/outcomes/top-level-unlisted.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

value = Find(2)
print(value)
```

An `else` with no arms handles none of a call's cases (O5), so in top-level code it is this error too,
at the line of the `else`.

Case: [outcomes/else-empty-top-level.kz](../corpus/outcomes/else-empty-top-level.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

// an `else` with no arms handles no case, and top-level code has no caller to pass `NotFound` to
value = Find(1) else {
}
print(value)
```

### O10 (decided, §5) A success case without a value

`void` can be the success case: `void | NotFound Remove(int id)`. The call is then a statement, and its other cases
propagate or are handled as those of any call (O2, O5). It is a statement where nothing reads its cases: a `match`
reads them, and a variable, a parameter or a field of its union holds them (§5), and so does a parameter where the
call is written as its argument, `Show(Remove(1))`, as O4 has it for every other success (§5), but for a parameter
whose union holds a type parameter that the call would infer as `void` *(assumed: §5)*. A parameter whose union names
some of the call's cases and not all is `type-mismatch`, as such a variable is (O4), and among functions of one name
the one that keeps every case runs (F13) *(assumed: §5)*. Every other use of the call as a value is `syntax`, "a call
with a `void` success used as a value (O10)" *(assumed: the text, a reading of the build)*.

A `void` case is a case with no payload: a value of a union with a `void` case holds it, and a
`match` reads it with a `void` arm, `void =>`, which binds no name (F4), over such a value or over a call whose success is `void`, as
a `match` over any call reads the call's cases (O4, O8), and as Rust's `Ok(())` matches the `()` of
a `Result<(), E>` (§5). A function gives its `void` case with a bare `return` (F3).

A call with a `void` success and an `else` stands as the body after `=>` of a lambda whose result is `void`, and means
what the block with that one statement means (§4). So it does where `void` is the first case of the result, and as the
body of a function and of a method, and so does an `attempt` whose block gives nothing, with its `else` (U46) *(assumed:
§4)*. Under a result that is a value such a body is `syntax`, as every other use of the call as a value is.

Case: [outcomes/void-else-body.kz](../corpus/outcomes/void-else-body.kz)
```kurz
data Refused(int Code)

void | Refused Send(int code) {
    if code > 1 {
        return Refused(code)
    }

    print("sent {code}")
}

() => void Sender(int code) => () => Send(code) else { Refused r => print("refused {r.Code}") }

void Say(int code) => Send(code) else { Refused r => print("refused {r.Code}") }

void | Refused Pass(int code) => Send(code) else { Refused r => return Refused(r.Code + 1) }

Sender(1)()
Sender(2)()
Say(1)
Say(3)
Pass(1) else { Refused r => print("passed on {r.Code}") }
Pass(3) else { Refused r => print("passed on {r.Code}") }
```

Case: [outcomes/void-argument.kz](../corpus/outcomes/void-argument.kz)
```kurz
data NotFound

void | NotFound Remove(int id) {
    if id != 1 {
        return NotFound
    }
}

void Show(void | NotFound done) {
    match done {
        void => print("void")
        NotFound => print("none")
    }
}

Show(Remove(1))
Show(Remove(2))

void | NotFound kept = Remove(1)
Show(kept)
```

Case: [outcomes/void-success.kz](../corpus/outcomes/void-success.kz)
```kurz
data NotFound

void | NotFound Remove(int id) {
    if id != 1 {
        return NotFound
    }
    print("removed")
}

Remove(1) else {
    NotFound => print("none")
}
Remove(2) else {
    NotFound => print("none")
}
```

Case: [outcomes/void-arm-call.kz](../corpus/outcomes/void-arm-call.kz)
```kurz
data Circle(int R)

void | Circle Make(bool b) {
    if b {
        return Circle(1)
    }
}

string D(bool b) {
    return match Make(b) {
        Circle c => "circle {c.R}"
        void => "none"
    }
}

print(D(true))
print(D(false))
```

Case: [outcomes/void-arm-value.kz](../corpus/outcomes/void-arm-value.kz)
```kurz
data Circle(int R)
data NotFound

string Describe(Circle | void s) {
    return match s {
        Circle c => "circle {c.R}"
        void => "none"
    }
}

void | NotFound Remove(int id) {
    if id < 0 {
        return NotFound
    }
}

void Show(void | NotFound v) {
    match v {
        void => print("removed")
        NotFound => print("not found")
    }
}

print(Describe(Circle(2)))
void | NotFound kept = Remove(1)
Show(kept)
void | NotFound lost = Remove(-1)
Show(lost)
```

The name of an arm `else v` whose cases hold `void` is `syntax` as well, since no name holds a `void` case (C9;
§5), and so it is, at the arm `else v`, where `void` is one of the cases it binds beside others, since a name of
them would hold the `void` one (§5, against `v` holding the other cases, the `void` one taking
an arm `void =>` before it, else `unlisted-case`).

Case: [control/match-else-binds-void-beside.kz](../corpus/control/match-else-binds-void-beside.kz)
```kurz
// the cases `else v` takes are `void` and `Gone`: a name of them would hold the `void` one, so it is `syntax` as well
data NotFound
data Gone

void | NotFound | Gone Remove(int id) {
    if id == 1 {
        return
    }

    if id == 2 {
        return Gone
    }

    return NotFound
}

match Remove(1) {
    NotFound => print("not found")
    else v => print("other")
}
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

### O11 (decided, §2, §6) A child's stack and the process's heap

An actor that exhausts its stack on Linux or on Windows dies as it does for any exception (O6), with a `Reason` of the runtime's `data` type (O7); its parent lives under `on crash
restart` and `on crash stop`, and crashes too under `on crash escalate`, as for any crash (O6), while at the top level, the root actor, the process exits with the exit code 1 (O6);
on WebAssembly an exhausted stack ends the program, as the engine's trap does (§2), the engine's own call stack on both of its targets, which no check covers (§2, a
cost), and on the target with §6's state machine the one stack in linear memory too, a trap that the stack's place before the static data makes certain (§2, an
assumption there), with no error line of the program's, since no code of it runs after a trap (§2, from the WebAssembly specification it checks), and with the exit code each engine
gives of its own, which that specification does not define, while on the WebAssembly target that takes the host's switch an actor's stack in linear memory, 64 KiB by default, is
checked at each function that moves its pointer, so that its overflow is that actor's `stack-overflow`, as on Linux and on Windows (§2), the root actor's stack there, 1 MiB (§2,
against 64 KiB for the root actor too, as each waiting actor has, at the cost of top-level code held to 64 KiB of linear stack with no clause to
raise it; the cost is 1 MiB of linear memory in every program on that target, once), checked too, so that its overflow ends the process with the exit code 1 (O6) *(assumed, §2: the
root actor's check)*, and the error line of such a crash names the line of the call that did not fit and its trace is walked along the chain of frames the compiler keeps in the
linear stack, as for any crash on that target (§2, against the line of the function whose check failed, with no trace); on the ESP32 models, where no actor has a stack of its own,
every actor running on the stack of the scheduler thread that runs it (§6), a watchpoint that FreeRTOS sets at each switch of its tasks on the last 32 bytes of the stack of the task
it switches to, each scheduler thread a task of FreeRTOS *(assumed, §6: one thread for each core, and the place of the watchpoint, which FreeRTOS's end-of-stack
watchpoint, turned on in the build, sets at each switch, at the cost of the call that sets it at each switch, which writes the chip's debug registers, two on the Xtensa models, the
watched address into one and its mask into the other, and four on the RISC-V models (one of which holds the address and its mask), the debugger's last watchpoint and up to 60 bytes
of each task's stack)*, catches an overflow at a write into those 32 bytes, inside the stack and before its end, a write there counting as an overflow even from a frame that still
fits, so that a task's usable stack is its size less those 32 bytes, and up to 28 bytes more where the stack's start is not a multiple of 32, up to 60 bytes in all, while an overflow
whose frame jumps over the watched 32 bytes goes uncaught *(assumed, §6: with the place of the watchpoint, from `vPortSetStackWatchpoint` of ESP-IDF v6.1's Xtensa and RISC-V ports,
which it checks)*, and on AVR nothing checks the stack, so that an overflow there writes over memory unnoticed (§6), and a caught overflow on the ESP32 models ends the program as
ESP-IDF's panic handler ends it *(assumed)*. On Linux and on Windows the exception is `stack-overflow`, at the line of the call that did not fit,
read from the line tables for the call that did not fit (§6), the innermost frame outside the runtime and its call into the runtime
where that one was the runtime's (§6), the runtime being its primitives and not the allocator, the scheduler or a collection, which are the standard library's Kurz code above them
(§6, §3), so that the rule holds in whichever source that frame's function sits, a line of the standard library's source where that function was the
library's, whose file the error line names (§6, decided there) and whose function the trace's first line names (§6), so a case pins a line of the program only where that frame was
the program's, and every case of the corpus that pins a stack overflow pins a call of the program's own, with a recursion that calls nothing of the standard library and nothing that
reaches the runtime's primitives or the allocator's entry, over values that allocate nothing, as the case below does over an `int`, which the test build keeps as calls (§2), so that
the frame that does not fit is the program's in that build, its number is the program's line and the runner compares it as E3 says; the corpus holds no case whose overflow lands in
the standard library's source *(assumed: the name of a library file, which the naming of the standard library gives (§14), and the condition on the cases, as §6 marks it; the line's
reading from the tables is decided, as below)*; in a release build built without its line tables (§2, its reading an assumption) the error line names no
line and is `error: stack-overflow (no line tables: build with --lines)`, unless a note below comes first, and the `Crashed` value's place holds the line 0 (§6, the note's words
decided there, the line 0 an assumption there), since the line of a stack overflow comes from those tables (§6, decided there, with the assumptions its markers name), and no case
pins that, since a case's header names a line (E3). In either build, where the stack could not be walked, the file that holds the tables could not be read or the raising frame has no
entry in them, the error line carries in place of the line the note that the run-time paragraph of chapter 12 gives for that case, the first the crash path meets where more than one
holds, and the `Crashed` value's place holds the line 0 (§6, an assumption there as to the notes, their order and the line 0). An allocation that fails ends the whole process with
the exit code 1 and the line `error: allocation-failed (<n> bytes)` on standard error, with the size asked for, and no place and no trace (§6, as Rust's hook for an allocation error
names the size), because the memory the actors' heaps are carved from is the process's, and no actor can run on (against both ending the process, under which one runaway recursion in
a worker takes the server down, and against an allocation failure as a `Reason`, which would need a reserve to build the `Crashed` value when nothing can be allocated; the cost is a
guard page per actor stack and a program that cannot recover from memory pressure; the stack probe in every frame larger than that page, so that no frame steps past it, and the
signal stack per thread for the handler that turns the fault into the exception). On Linux and on Windows, a stack exhausted inside the
allocator or the scheduler ends the process the same way, with the exit code 1 and the error line, as an overflow with no actor does, which the handler tells by a count per thread
that the package's entry raises and its exit lowers, and that the switch saves and clears on its way to an actor and puts back on its way back, so that a fault in an actor's code
counts as none inside the package (§6, which has the saving at each switch), and the error line names the line of the innermost frame outside the runtime, as above, the
allocator's or the scheduler's own where the fault is there (§6), and no case pins that, since a case's recursion reaches neither (above). The case runs at the top level, which is
the root actor, so the exception ends the program (O6); the allocation failure has no case, since no case can ask for memory that does not exist.

Case: [outcomes/stack-overflow.kz](../corpus/outcomes/stack-overflow.kz)
```kurz
int Down(int n) => Down(n) + 1

print(Down(0))
```

### O12 (decided, §5) A case that stands only for some types

A method may say that a case of its result stands only for some types (§5, chosen for a table whose `Put` can say that a value is taken
where the row's type has a unique field alone). A call for any other type has no such case, and nothing has to handle it (O3, O9). A
field that becomes unique makes every call that does not handle the case an error of the build, and no other call. *(assumed, §5: the
form, `when (condition)` behind the case, `void | Taken when (V.Fields.Count(f => f.Has<UniqueAttribute>()) > 0)
Put<V>(V row)`, which a function takes as a method does, with the word `when` of a method that waits and its condition in parentheses,
since the `|` of the case after it would read as a part of it; the condition is read as that of a `const assert` is (T37), while the
program compiles and in each copy, and it has to read a type parameter of the function, one of the generic `data` type whose method it
is among them, or the case would stand for every call or for none: one that reads none, and one that reads a parameter, is
`case-condition`; a condition that cannot be answered for the types of a call, `T.Fields` of an `int` among them, is the error T33
gives it at that call; what a condition reads is looked at where the function stands, whether or not a call uses it, and its value is
worked out in each copy; an arm that names a case which the call does not have is `type-mismatch`, as one of any type that is no case
(O5, C4), and says where the case stands if the call itself stands before the arm, and not a variable with its result; the first case
takes no condition, `syntax`, since it is what the call gives where nothing went wrong (O1), and neither does a case of any other type
than a function's result; the function is checked in the copies its calls make, as one that reads its type is (T33), so that a copy
that returns the case where its condition is false is `type-mismatch` (F3), which says where the case stands; and generic code that
passes such a case on lists it as any other one (O3), with a condition of its own or for each of its callers, and a copy that meets the
case and does not list it is `unlisted-case`, at the call in that code)*

What a condition says on a case of a method of an interface, of a `virtual` or an `override` one, of a method of a generic class and of a message
of an actor is on the record's open list (§14), and this build says `not supported` to it.

Case: [outcomes/case-for-some-types.kz](../corpus/outcomes/case-for-some-types.kz)
```kurz
// `Put` can say `Taken` for a type with a `[Unique]` field alone, so a call for any other type has no such case to handle
data UniqueAttribute : Attribute
data User(int Id, [Unique] string Email)
data Product(int Id, string Name)
data Taken(string Field)

void | Taken when (V.Fields.Count(f => f.Has<UniqueAttribute>()) > 0) Put<V>(mut List<string> values, V row) {
    for f in V.Fields {
        match f.Has<UniqueAttribute>() {
            true => {
                text = "{f.Get(row)}"
                if values.Contains(text) {
                    return Taken(f.Name)
                }
                values.Add(text)
            }
            false => {}
        }
    }
}

mut emails = List<string>()
Put(mut emails, User(1, "ann@example.com")) else {
    Taken t => print("taken: {t.Field}")
}
print("Ann is in")
Put(mut emails, User(2, "ann@example.com")) else {
    Taken t => print("taken: {t.Field}")
}
Put(mut emails, Product(1, "chair"))
print("the chair is in")
```

Case: [outcomes/case-for-some-types-unhandled.kz](../corpus/outcomes/case-for-some-types-unhandled.kz)
```kurz
// `Email` is `[Unique]`, so the call for a `User` has the case `Taken`, which top-level code has to handle
data UniqueAttribute : Attribute
data User(int Id, [Unique] string Email)
data Product(int Id, string Name)
data Taken

void | Taken when (V.Fields.Count(f => f.Has<UniqueAttribute>()) > 0) Put<V>(V row) {}

Put(Product(1, "chair"))
Put(User(1, "ann@example.com"))
```

Case: [outcomes/case-for-some-types-absent.kz](../corpus/outcomes/case-for-some-types-absent.kz)
```kurz
// no field of a `Product` is `[Unique]`, so the call has no case `Taken` that an arm could take
data UniqueAttribute : Attribute
data Product(int Id, string Name)
data Taken

void | Taken when (V.Fields.Count(f => f.Has<UniqueAttribute>()) > 0) Put<V>(V row) {}

Put(Product(1, "chair")) else { Taken => print("taken") }
```

Case: [outcomes/case-for-types-in-use.kz](../corpus/outcomes/case-for-types-in-use.kz)
```kurz
data Table<K, V>(string Name)
data StillUsed

data User(string Name)
data Order(long Number, User Buyer)
data Item(string Name)

data Shop(Table<int, User> Users, Table<long, Order> Orders, Table<string, Item> Items)

// Only a row that a row of another table can hold is in use, here a `User`.
void | StillUsed when (Table.Uses.Count(t => t.V.Fields.Count(f => f.Is<V>()) > 0) > 0) Free<V>(V row, bool held) {
    match Table.Uses.Count(t => t.V.Fields.Count(f => f.Is<V>()) > 0) > 0 {
        true => {
            if held {
                return StillUsed
            }
        }
        false => { }
    }
}

Free(Item("chair"), true)
print("no row holds a chair")
Free(User("Ann"), true) else {
    StillUsed => print("in use")
}
```

Case: [outcomes/case-for-types-in-use-unhandled.kz](../corpus/outcomes/case-for-types-in-use-unhandled.kz)
```kurz
data Table<K, V>(string Name)
data StillUsed

data User(string Name)
data Order(long Number, User Buyer)

data Shop(Table<int, User> Users, Table<long, Order> Orders)

void | StillUsed when (Table.Uses.Count(t => t.V.Fields.Count(f => f.Is<V>()) > 0) > 0) Free<V>(V row) {
}

Free(Order(1, User("Ann")))
Free(User("Ann"))
```

Case: [outcomes/case-for-some-types-method.kz](../corpus/outcomes/case-for-some-types-method.kz)
```kurz
// a method of a generic `data` type reads the type parameters of its type, and code that passes such a case on writes the condition too
data UniqueAttribute : Attribute
data User([Unique] string Name)
data Product(string Name)
data Taken(string Value)

data Shelf<V>(List<string> Names) {
    // the place a new name gets
    pub int | Taken when (V.Fields.Count(f => f.Has<UniqueAttribute>()) > 0) PlaceFor(string name) {
        for f in V.Fields {
            match f.Has<UniqueAttribute>() {
                true => {
                    if Names.Contains(name) {
                        return Taken(name)
                    }
                }
                false => {}
            }
        }
        return Names.Count
    }
}

string | Taken when (V.Fields.Count(f => f.Has<UniqueAttribute>()) > 0) Placed<V>(Shelf<V> shelf, string name) => "{name} at {shelf.PlaceFor(name)}"

users = Shelf<User>(["ann"])
print(Placed(users, "ben") else { Taken t => "{t.Value} is taken" })
print(Placed(users, "ann") else { Taken t => "{t.Value} is taken" })
print(Placed(Shelf<Product>(["lamp", "lamp"]), "lamp"))
```

Case: [outcomes/case-condition-parameter.kz](../corpus/outcomes/case-condition-parameter.kz)
```kurz
data TooLong

// a condition is read while the program compiles, where no call has given `text`
int | TooLong when (T.Kind == TypeKind.String && text != "") Length<T>(string text, T value) => 1

print("not run")
```

Case: [outcomes/case-condition-no-type.kz](../corpus/outcomes/case-condition-no-type.kz)
```kurz
data NotFound

// the case would stand for every call or for none, whatever a program writes
int | NotFound when (1 < 2) Find(int id) => id

print("not run")
```

Case: [outcomes/case-condition-first.kz](../corpus/outcomes/case-condition-first.kz)
```kurz
// the first case is what a call gives where nothing went wrong, so it stands for every type
int when (T.Kind == TypeKind.Int) | string Read<T>(T value) => 1

print("not run")
```

Behind a case, `when` is that word where the token after the `)` that closes its parentheses is a `|` or the name of the function,
and a name everywhere else (L18), so that `int | Full when(int seats, int asked) { ... }` declares a function named `when` *(assumed,
§5: `within`, `when`, `requires` and `ensures` there are the words of a declaration's clauses, and no name of a function whose
result has such a case last)*.

A condition calls functions of the program, which run while the program compiles as those of a `const assert` do (T37) *(assumed, §5,
issue 67)*.

Case: [outcomes/case-condition-function.kz](../corpus/outcomes/case-condition-function.kz)
```kurz
// the condition of a case calls functions of the program, one of them generic
data Taken
data UniqueAttribute : Attribute
data Word(string Text)
data User(int Id, [Unique] string Mail)

bool AnyUnique<T>() => T.Fields.Count(f => f.Has<UniqueAttribute>()) > 0
bool Named(string name, List<string> names) => names.Contains(name.ToLowerAscii())

void | Taken when (AnyUnique<T>() && T.Fields.Count(f => Named(f.Name, ["mail", "phone"])) > 0) Put<T>(T row, bool again) {
    for f in T.Fields {
        match f.Has<UniqueAttribute>() {
            true => {
                if again {
                    return Taken
                }
            }
            false => print("put {f.Get(row)}")
        }
    }
}

Put(Word("a"), true)
Put(User(1, "a"), true) else {
    Taken => print("taken")
}
```

Case: [outcomes/case-condition-kind.kz](../corpus/outcomes/case-condition-kind.kz)
```kurz
// a condition can read the kind of a type, and any other member of a type that a copy knows
data TooLong

string | TooLong Cut(string text) => text.Bytes.Count > 5 ? TooLong : text

string | TooLong when (T.Kind == TypeKind.String) Short<T>(T value) => match T.Kind {
    TypeKind.String => Cut(value)
    else => "{value}"
}

print(Short(12))
print(Short("short") else { TooLong => "too long" })
print(Short("longer") else { TooLong => "too long" })
```

Case: [outcomes/case-condition-name.kz](../corpus/outcomes/case-condition-name.kz)
```kurz
// behind a case, `when` before a list of parameters and a body is the name of the function, as everywhere else
data Full

int | Full when(int seats, int asked) {
    if asked > seats {
        return Full
    }
    return asked
}

print("{when(4, 3) else { Full => 0 }} of 4")
print("{when(4, 5) else { Full => 0 }} of 4")
```
