# 2. Variables

### V1 (decided, §8) An immutable variable

`name = expression` declares a variable that keeps its value.

Case: [variables/declare.kz](../corpus/variables/declare.kz)
```kurz
x = 4
print(x + 5)
```

### V2 (decided, §8) A mutable variable

`mut name = expression` declares a variable that can be assigned again.

Case: [variables/mut.kz](../corpus/variables/mut.kz)
```kurz
mut x = 4
x = x + 5
print(x)
```

### V3 (decided, §8) A written type

The type may be written in front of the name: `int x = 5`.

*(proposed, issues K971 and K975)* A line, or the value of an arm of a `match` (C4), that starts with a name whose first letter
is small and a `*` is a product, `n * n`, `n * F(x)`, `n * m < 7`, and no declaration whose type is a pointer (R10), but where
`=`, or the signature of a function with its body, follow the second name, which no product has before them: `node* p = q`.
A name that starts with a capital, `Node* p`, starts a declaration there, whatever follows, but in an arm that gives a value,
where it is read as a name with a small letter is, with the same two exceptions, so that `N * N` of a type parameter that holds a
constant (T35) is a product; a built-in type's name, `int* p`, starts one in
both places. *(proposed, issue K1168)* A dotted name is read as its first name is: `q.Count * n` is a product, and `q.Node* p = r` a declaration.
*(proposed, issue K1222)* In the same places and by the same letters `yes ? F(3) : 1` and `yes ? n < 3 : false` are conditionals (T40), and no
function whose result may be `null`, but where the signature of a function with its body follows: `node? First() => null`.

Case: [variables/typed.kz](../corpus/variables/typed.kz)
```kurz
int x = 4
string s = "ok"
print(x)
print(s)
```

Case: [variables/product-of-a-member.kz](../corpus/variables/product-of-a-member.kz)
```kurz
data Basket(int Count)

data Line(Basket Goods, int Rows)

int Twice(int k) => k * 2

int Pick(string op, Basket b, Line line, int n) => match op {
    "call" => b.Count * Twice(n)
    "less" => b.Count * n < 7 ? 1 : 0
    "far" => line.Goods.Count * line.Rows
    else => 0
}

// a line whose first name starts with a small letter is a product where names of members follow it, the value of an `attempt` too
print(Pick("call", Basket(3), Line(Basket(3), 3), 2))
print(Pick("less", Basket(3), Line(Basket(3), 3), 2))
print(Pick("far", Basket(3), Line(Basket(3), 3), 2))

goods = Basket(7)
rows = 3
total = attempt {
    goods.Count * rows
} else {
    Crashed => 0
}

print(total)
```

Case: [control/match-arm-conditional-call.kz](../corpus/control/match-arm-conditional-call.kz)
```kurz
data Answer(bool Yes)

int Twice(int k) => k * 2

T Same<T>(T value) => value

int Pick(string op, Answer a, bool yes) => match op {
    "call" => yes ? Twice(3) : 1
    "member" => a.Yes ? Twice(3) : 1
    "generic" => yes ? Same<int>(5) : Twice(1)
    else => 0
}

bool Below(string op, bool yes, int n) => match op {
    "less" => yes ? n < 3 : false
    else => false
}

// `yes ? Twice(3) : 1` is a conditional, and no function `Twice` whose result is a `yes` that may be `null`
print(Pick("call", Answer(false), true))
print(Pick("member", Answer(false), true))
print(Pick("generic", Answer(false), true))
print(Below("less", true, 2))

ready = args.Count == 0
made = attempt {
    ready ? Twice(4) : 1
} else {
    Crashed => 0
}

print(made)
```

Case: [variables/product-of-names.kz](../corpus/variables/product-of-names.kz)
```kurz
int Twice(int n) => n + n

int Pick(string op, int m, int n) => match op {
    "*" => m * n
    "<" => m * n < 7 ? 1 : 0
    "f" => m * Twice(m)
    else => 0
}

// a line whose first name starts with a small letter is a product; `int* p = ...` declares a pointer
print(Pick("*", 2, 3))
print(Pick("<", 2, 3))
print(Pick("f", 2, 3))

mut number = 12
int* p = &number
raw {
    print(*p)
}

int Square(int n) {
    return retry 2 {
        n * n
    } else {
        0
    }
}

print(Square(5))
```

### V4 (assumed, §4) `mut` with a written type

`mut` comes first: `mut int x = 5`. A primary constructor in section 4 of the record puts it
there (`mut int Age`).

Case: [variables/mut-typed.kz](../corpus/variables/mut-typed.kz)
```kurz
mut int x = 4
x = 5
print(x)
```

### V5 (decided, §8) An unused variable is an error in a release build

A variable that is never used is a warning in a test build, the default one, and the compile error
`unused-variable` in a release build (§8, against the error in every build and against a warning
in every build). Either catches a mistyped name, which would otherwise declare a new variable. A
case that expects the error reads the release build: its header carries `// build: release`.

The warning is the lint `unused-variable`, in the words of the error, and the program builds and runs: `allow unused-variable` silences it (E5), and over a variable that is read is
`allow-unneeded` (E6); `--warnings-as-errors` makes it an error (E8), while no mark silences the error of a release build. It stands beside the compile errors of its program too, since a
name written wrong leaves one variable unread and another unknown *(assumed, §8: the pass)*. Each declaration in the text has one warning, whatever reads the text more than once: the
copies of a generic function (T19), a keyword that places its block twice (J4) and the uses of a keyword, whose template's own variable is named where the keyword is declared and at no
use (J7). The variable of a name slot has its warning at the use, at one that names it and at one that leaves the slot out, where it is the template's own (J7): each such use has one,
where neither the template nor the block reads it. A file of the library has the error in every build *(assumed, §8)*.

Case: [variables/unused.kz](../corpus/variables/unused.kz)
```kurz
x = 1
y = 2
print(x)
```

### V6 (decided, §8) What "used" means

A variable is used when it is read at least once. Being assigned again does not count. A call of
a `mut` method on the variable (M5), an assignment into a path that starts at it (M4) and passing
it as a `mut` argument (M7) read it as well as change it: `mut xs = List<int>()` followed only by
`xs.Add(1)` is not `unused-variable`, because the add reads the list it adds to. *(this reading is
proposed: the record speaks of reading only)* A parameter and the variable of a `for` loop do not
fall under V5 (V13).

Case: [variables/unused-written.kz](../corpus/variables/unused-written.kz)
```kurz
mut x = 1
x = 2
```

Case: [variables/used-by-own-value.kz](../corpus/variables/used-by-own-value.kz)
```kurz
mut c = Command.New("true")
c = c.Arg("x")
mut n = 1
n = n + 1
mut s = "a"
s = "{s}b"
print("built")
```

### V13 (decided, §8) Unused parameters and loop variables

A parameter that its function never reads, and the variable of a `for ... in` loop (C6) whose
body never reads it, are no error, as in C#,
against making both `unused-variable` like a variable, which
would have needed a name for a value that is meant to be ignored; so a function that has to match
a type (F11) can ignore a parameter.

Case: [variables/unused-parameter.kz](../corpus/variables/unused-parameter.kz)
```kurz
int Three(int ignored) => 3

for i in 0..<2 {
    print(Three(1))
}
```

### V7 (decided, §4, §8) No second assignment without `mut`

Assigning to a variable that was declared without `mut` is the compile error `assign-immutable`,
reported at the assignment.

Case: [variables/assign-immutable.kz](../corpus/variables/assign-immutable.kz)
```kurz
x = 1
print(x)
x = 2
```

### V8 (decided, §8) Declaration or assignment

`name = expression` assigns when a variable of that name is visible, and declares one when none
is. A variable therefore cannot hide another one: inside a block, the same line is an assignment
to the outer variable.

Case: [variables/no-shadowing.kz](../corpus/variables/no-shadowing.kz)
```kurz
x = 1
if x > 0 {
    x = 2
}
print(x)
```

### V9 (assumed, §8) A written type always declares

`int x = 5` is a declaration, and so is every other form that declares (V2, V4): `mut x = 5` and `mut int x =
5`. When a variable named `x` is already visible, each of them is the compile error `redeclared`; none of
them assigns, and none hides the outer variable. *(the two `mut` forms are a proposed reading of V8, whose
argument covers only `x = 5`)* A declaration whose name is a type parameter of the function around it, one
that holds a constant among them (T35), is `redeclared` too, in each of the forms T33 lists, a parameter, a
loop's variable, a binding of a `match` arm and a lambda's parameter among them, so that `T.Kind`, `T.Fields`
and `T.Make` read the type a copy binds and the name of such a constant its value (T33). C# refuses a
parameter, a local variable and a `foreach` variable named like a method's type parameter (CS0412), and lets
a lambda's parameter, a variable inside a lambda and a local function's parameter so named hide it, all three
of which it refused up to its language version 7.3; Kurz refuses a lambda's parameter and a variable inside a
lambda so named, as C# did up to 7.3 (§4, one reading for both with a constant). A parameter of the
function is part of its signature and is refused from its text in every case, where no call reaches the
function too (T33; §4). Each other such declaration is refused where the body is checked (T33): once from its
text, or in each copy a call makes where T33 or T35 checks the function in its copies alone, so not at all
where no call reaches such a function. *(assumed, §4, with the build: each is reported once, at the
declaration, however many copies give it (T33))* `M = 3` with the name `M` of such a type parameter is a
declaration, since no variable of that name is visible to assign (V8), and so it is `redeclared`. A
declaration in a method of a generic type, a type parameter of the method's own among them, named like a type
parameter of that type, is `redeclared` too *(assumed, §4: issue K1036)*. A type
parameter with the name of an earlier one of its list, one that holds a constant among them (T35), is
`redeclared` at its own line, as C# (CS0692) and Rust (E0403) refuse it, in the list of a function, of a type
and of a method; in the whole declaration the name is the first one's, and a call reports nothing more (E1)
*(proposed)*.

Case: [variables/redeclared-type-parameter-of-type.kz](../corpus/variables/redeclared-type-parameter-of-type.kz)
```kurz
// `T` is the box's already, so that no name means two types in one body
class Box<T>(T Item) {
    pub T Put<T>(T other) => other
}

print(Box(1).Item)
```

Case: [variables/redeclared-type-parameter-called.kz](../corpus/variables/redeclared-type-parameter-called.kz)
```kurz
// `T` is the box's already: the declaration's error is the one error (E1), and the call, whose argument gives the method's `T` no type, reports
// nothing more
class Box<T>(T Item) {
    pub T Put<T>(T other) => other
}

print(Box(1).Put(2))
```

Case: [variables/redeclared-type-parameter-twice.kz](../corpus/variables/redeclared-type-parameter-twice.kz)
```kurz
// one list declares a name once: the second `T` is the one error, and the call, whose argument gives it no type, reports nothing more (E1)
T Pick<T, T>(T value) => value

print(Pick(1))
```

Case: [variables/redeclared.kz](../corpus/variables/redeclared.kz)
```kurz
x = 1
int x = 2
print(x)
```

Case: [types/const-parameter-twice.kz](../corpus/types/const-parameter-twice.kz)
```kurz
// `{N}` would have two values
void Say<const int N, const int N>(string text) {
    print("{text} {N}")
}

Say<1, 2>("a")
```

Case: [types/type-parameter-twice.kz](../corpus/types/type-parameter-twice.kz)
```kurz
void Say<T, T>(T text) {
    print(1)
}

Say<string, string>("a")
```

Case: [types/type-parameter-twice-in-class.kz](../corpus/types/type-parameter-twice-in-class.kz)
```kurz
class Box<T, T> {
    pub int Count = 0
}

print(Box<int, int>().Count)
```

Case: [data/inherit-generic-redeclared.kz](../corpus/data/inherit-generic-redeclared.kz)
```kurz
data Plain(int N)

data Sub<U>(U N) : Plain // the base's `N` is a field of `Sub` already

print(Plain(1).N)
```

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

Case: [functions/parameter-over-lines.kz](../corpus/functions/parameter-over-lines.kz)
```kurz
// an error of a parameter names the line its name stands on, where its type stands over several lines
int Size() => 1
int Count(List<
    int> Size) => 1

print(Count([Size()]))
```

Case: [functions/type-parameter-named-as-type.kz](../corpus/functions/type-parameter-named-as-type.kz)
```kurz
data Row(int N)

T First<T, Row>(T x, Row y) => x
print(First(1, 2))
```

### V10 (assumed, §8) Scope

A variable is visible from its declaration to the end of the block that holds the declaration. A name that is not visible is the compile error `unknown-name`. This differs from C#, where a local is in
scope in its whole block, the text before its declaration included, so that a `y` declared inside an inner block and a `y` declared after it in the outer block collide; here they are two variables, because
the first is no longer visible when the second is declared. A name every file sees that is called on and is no value, `Stdin` (S22) and the thirteen of §12, `File` among them, written as a value is
`unknown-name` with a text of its own, not this one, that says so and names the rules of its functions, "`File` is no value: its functions are called on it (S2, S6 to S9, S15, V10)". Every name of a group
gets the same parenthesis, which §12 gives for each of the thirteen: "(S2, S6 to S9, S15, V10)" for `File`, `Directory`, `TcpListener` and `TcpStream`, "(S13, S14, V10)" for `Environment`, "(P1, V10)" for
`Log`, "(F18, V10)" for `Hint`, "(H1 to H4, V10)" for `Sha256`, `Md5`, `Crc32` and `Hmac`, "(H2, H7, V10)" for `Hex` and "(H4, V10)" for `FixedTime` *(decided, §12)*, and `Path`, with "(S35, V10)", and
`Stdout` and `Stderr`, with "(S42, V10)", are three more such names. `Stdin`'s text names its five calls too, the same list as its text for a function it does not have, and ends with "(S22, V10)": "`Stdin`
is no value: its functions are called on it, `Stdin.Lines()` as the collection of a `for` loop, `Stdin.ReadLine()`, `Stdin.Read(mut into, max)`, `Stdin.ReadAll()` and `Stdin.ReadKey()` (S22, V10)"
*(decided, §12, but for `ReadKey`, which S41 added)*.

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

Case: [types/member-of-core-type.kz](../corpus/types/member-of-core-type.kz)
```kurz
// a core type's name is no value, and what it has no member for is named with it
print(Bytes.Missing())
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

Case: [variables/block-scope.kz](../corpus/variables/block-scope.kz)
```kurz
x = 1
if x > 0 {
    y = x + 1
    print(y + 1)
}
print(y)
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

### V11 (assumed, §8) Every declaration has a value

There is no way to declare a variable without giving it a value.

No case: there is no syntax to write one with.

### V12 (decided, §8) `mut` that is never needed

A variable that is declared `mut` and that nothing changes is a warning, not an error. Changing
it is assigning it again, assigning into it through a path (M4), calling a `mut` method on it
(M5) or passing it as a `mut` argument (M7). An unneeded `mut` is noise, not a bug, and an error
would get in the way while a function is half written.

No case: a warning changes neither what a program prints nor whether it compiles, and a corpus
header cannot expect one.
