# 8. Functions and program structure

### F1 (decided, §8) Signatures

A function is declared with its return type first, then its name and its parameters, each with
its type first: `int Add(int a, int b)`. A call writes the function's name and its arguments in
parentheses, separated by commas, `Add(2, 3)`, as C# writes one *(assumed, §8: the reading of the
section's signatures, which its cases call so)*.

Case: [functions/expression-body.kz](../corpus/functions/expression-body.kz)
```kurz
int Add(int a, int b) => a + b

print(Add(2, 3))
```

### F2 (decided, §8) Expression body

`=> expression` after the signature makes the expression the function's result. Where the result is `void` or
its first case is, the expression is a call, with an `else` after it or without one, or an `attempt` whose block
gives nothing, with its `else` *(assumed: the `attempt`)* (O10). A `void` function
drops the value of its call; under a result whose first case is `void` a call that gives nothing gives that
case, and the value of another call is the result, or `type-mismatch` where it fits no case, as in a lambda's body (F11)
*(proposed: issue K1035)*. An `attempt` whose block gives nothing gives that case too, after a crash its `else` handled as
well, where the value of the arm is dropped; one whose block gives a value stands there too, and that value or its arm's
is the result, or `type-mismatch` where it fits no case, and a `void` function drops it *(proposed: issue K1035)*.

Case: [functions/void-first-body.kz](../corpus/functions/void-first-body.kz)
```kurz
data Bad(int N)

Bad Refuse(int n) => Bad(n)

void Send() {
    print("sent")
}

void | Bad Pass() => Send()

void | Bad Fail(int n) => Refuse(n)

int Say(int n) {
    print("said {n}")
    return n
}

void Drop(int n) => Say(n)

Pass() else { Bad b => print("no") }
Fail(2) else { Bad b => print("bad {b.N}") }
Drop(3)
print("end")
```

Case: [functions/void-first-body-mismatch.kz](../corpus/functions/void-first-body-mismatch.kz)
```kurz
data Bad(int N)

int Take(int n) => n

void | Bad Send(int n) => Take(n)

Send(1) else { Bad b => print("bad {b.N}") }
```

Case: [functions/void-first-attempt.kz](../corpus/functions/void-first-attempt.kz)
```kurz
data Bad(int N)

void | Bad Show(int n) => attempt { print(9 / n) } else { Crashed c => Bad(7) }

void | Bad Make(int n) => attempt { Bad(9 / n) } else { Crashed c => Bad(7) }

void Drop(int n) => attempt { 9 / n } else { Crashed c => 7 }

Show(3) else { Bad b => print("bad {b.N}") }
// the crash is handled, and the arm's value is dropped
Show(0) else { Bad b => print("bad {b.N}") }
Make(3) else { Bad b => print("bad {b.N}") }
Make(0) else { Bad b => print("bad {b.N}") }
Drop(0)
print("end")
```

Case: [functions/expression-body.kz](../corpus/functions/expression-body.kz)

### F3 (assumed, §8) Block body and `return`

A body between braces holds statements. `return expression` ends the function with that result, as in
C#. As there, a function with a result whose end can be reached without a `return` is the compile
error `missing-return`; `return` with a value in a `void` function (F4), and a value of another type
than the result, are `type-mismatch`. A bare `return` gives the result's `void` case, the success or
another (O10), in a lambda's body the `void` case of the lambda's result (F11), so it is
`missing-return` only where the result holds no `void` case, "a bare `return` in a function whose
result holds no `void` case (F3)"; the end of a function whose result holds a `void` case beside
another success stays `missing-return` *(assumed: §5)*. Whether the end can be reached is read as N3
reads a block that always leaves, its `while true` form included, and none is reached past a `const
assert` that is false, which stops the build (T37) *(assumed, §4)*. *(proposed: C#'s rules with Kurz's
ids; the reading of the end is N3's, which the record marks as assumed)*

Case: [types/const-assert-ends.kz](../corpus/types/const-assert-ends.kz)
```kurz
// the last arm stops the build, so no path of `Size` ends without a value, and its one error stands at the call
int Size<T>(T value) {
    match T.Kind {
        TypeKind.Int => return 4
        TypeKind.Long => return 8
        else => const assert(false, "{T} has no size")
    }
}

print(Size(1) + Size(1L))
print(Size("a"))
```

Case: [functions/block-body.kz](../corpus/functions/block-body.kz)
```kurz
int Max(int a, int b) {
    if a > b {
        return a
    }
    return b
}

print(Max(2, 3))
```

Case: [functions/missing-return.kz](../corpus/functions/missing-return.kz)
```kurz
int Sign(int n) {
    if n < 0 {
        return -1
    }
}

print(Sign(3))
```

Case: [functions/void-case-return.kz](../corpus/functions/void-case-return.kz)
```kurz
data Circle(int R)

// a bare `return` gives the result's `void` case, which is not its success here
Circle | void Find(bool b) {
    if b {
        return Circle(1)
    }
    return
}

string Show(bool b) {
    return match Find(b) {
        Circle c => "circle {c.R}"
        void => "none"
    }
}

print(Show(true))
print(Show(false))
```

Case: [functions/void-case-return-lambda.kz](../corpus/functions/void-case-return-lambda.kz)
```kurz
data Circle(int R)

string Show((bool) => Circle | void f, bool b) {
    return match f(b) {
        Circle c => "circle {c.R}"
        void => "none"
    }
}

// a lambda's bare `return` gives the `void` case of the lambda's result, as a function's does
(bool) => Circle | void find = (b) => {
    if b {
        return Circle(2)
    }

    return
}

print(Show(find, true))
print(Show(find, false))
```

Case: [functions/bare-return-no-void-case.kz](../corpus/functions/bare-return-no-void-case.kz)
```kurz
data Circle(int R)

// a result with no `void` case has nothing a bare `return` gives
Circle | string Find(bool b) {
    if b {
        return Circle(1)
    }
    return
}

print("unreached")
```

Case: [functions/while-true-end.kz](../corpus/functions/while-true-end.kz)
```kurz
int First(List<int> xs) {
    mut i = 0
    while true {
        if xs[i] > 2 {
            return xs[i]
        }

        i = i + 1
    }
}

class C(int N) {
    pub int Get() {
        mut k = 0
        while true {
            k = k + 1
            if k == N {
                return k * 10
            }
        }
    }
}

f = (int n) => {
    while true {
        return n + 1
    }
}

string Pick(bool b) {
    if b {
        while true {
            return "loop"
        }
    } else {
        return "else"
    }
}

print(First([1, 2, 3, 4]))
print(C(4).Get())
print(f(1))
print(Pick(true))
print(Pick(false))
```

Case: [functions/while-true-break-not-reached.kz](../corpus/functions/while-true-break-not-reached.kz)
```kurz
int Once() {
    while true {
        return 5
        break
    }
}

print(Once())
```

A `while true` with a `break` of its own that can be reached ends that way, so the end of the
function after it can be reached, and a function that has no `return` there is `missing-return` at
the function's line:

Case: [functions/while-true-break-missing-return.kz](../corpus/functions/while-true-break-missing-return.kz)
```kurz
int First(List<int> xs) {
    mut i = 0
    while true {
        if i == xs.Count {
            break
        }

        if xs[i] > 2 {
            return xs[i]
        }

        i = i + 1
    }
}

print(First([1, 2, 3, 4]))
```

A `while` whose condition is no constant, a parameter `go` here, can end at its condition, so a
function whose only `return` stands in its body is `missing-return` at the function's line:

Case: [functions/while-not-constant-missing-return.kz](../corpus/functions/while-not-constant-missing-return.kz)
```kurz
int First(List<int> xs, bool go) {
    mut i = 0
    while go {
        if xs[i] > 2 {
            return xs[i]
        }

        i = i + 1
    }
}

print(First([1, 2, 3, 4], true))
```

Case: [functions/constant-condition-end.kz](../corpus/functions/constant-condition-end.kz)
```kurz
int One() {
    if true {
        return 1
    }
}

int Two() {
    while !false {
        return 2
    }
}

int Three(List<int> xs) {
    mut i = 0
    while true {
        if false {
            break
        }

        if xs[i] == 3 {
            return xs[i]
        }

        i = i + 1
    }
}

print(One())
print(Two())
print(Three([1, 2, 3]))
```

Case: [functions/constant-condition-compare.kz](../corpus/functions/constant-condition-compare.kz)
```kurz
// a comparison of constants and an `||` of constants are constants too, so neither `while` can end at its condition, and the end
// of neither function can be reached
int Same() {
    while 1 == 1 {
        return 1
    }
}

int Either() {
    while false || true {
        return 2
    }
}

print(Same())
print(Either())
```

### F4 (assumed, §8) `void`

A function that has no result is declared with `void`, as in C# and in the record's samples. `void` is no type of a value: a parameter a function or a method declares, `static` or not, a field or a variable of type `void` is
`syntax`, as C# refuses each (CS1536, CS0670, CS1547), while a case of a union may be `void`, the success case or another, a case with no payload (§5), and so may the result of a function type (F11) (§8). A name an arm of a `match`
binds (C4) is no exception: an arm of a `void` case binds none and is written `void =>`, and `void v =>` is `syntax` at the arm (§8), "`void` is no type of a name an arm binds: write `void =>` (F4)" *(assumed: the text, a reading of
the build)*, and so is a name an arm of `else` after a call binds (O5) *(assumed: that such an arm is one too, §8)*. A parameter of a function type, `(void) => int`, is read as it is (§8): the type has one
parameter, a lambda with no type on its parameter, `(v) => 1`, is a value of it, and no call of it can be written, since `f()` gives that parameter no argument (D11) and a call of a `void` function is no value to pass (E4). A lambda
that writes `void` on its parameter, `(void v) => 2`, is read against the function type it is passed for (F11): it is a value of `(void) => int`, as `(v) => 1` is, and `type-mismatch` where the function type's parameter is no
`void`, `(int) => int`.

Case: [functions/void.kz](../corpus/functions/void.kz)
```kurz
void Greet(string name) {
    print("hello {name}")
}

Greet("Ann")
```

Case: [functions/void-parameter.kz](../corpus/functions/void-parameter.kz)
```kurz
// `void` is no type of a parameter
void Show(void v) {
    print("shown")
}
```

Case: [functions/void-field.kz](../corpus/functions/void-field.kz)
```kurz
// `void` is no type of a field
data Box(void Content)

print("boxed")
```

Case: [functions/void-variable.kz](../corpus/functions/void-variable.kz)
```kurz
// `void` is no type of a variable: the case pins that refusal, and the value `1` is not checked against `void`
void done = 1
```

Case: [functions/void-arm-name.kz](../corpus/functions/void-arm-name.kz)
```kurz
// an arm of the `void` case binds no name: `void v =>` is refused as a variable of type `void` is, and the arm is written `void =>`
data Circle(int R)

string Describe(Circle | void s) {
    return match s {
        Circle c => "circle {c.R}"
        void v => "none"
    }
}

print(Describe(Circle(2)))
```

Case: [functions/void-else-arm-name.kz](../corpus/functions/void-else-arm-name.kz)
```kurz
// an arm of `else` of the `void` case binds no name either: `void v =>` is refused at the arm
data Circle(int R)

Circle | void Find(bool b) {
    return Circle(1)
}

int R(bool b) {
    Circle c = Find(b) else {
        void v => return 0
    }
    return c.R
}

print(R(true))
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

Case: [functions/void-in-function-type.kz](../corpus/functions/void-in-function-type.kz)
```kurz
int Run((void) => int f) => 1
print(1)
```

### F5 (decided, §8) Top-level statements

There is no `Main`. Statements at the top level of a file run in order when the program starts. One file of a program has them, whatever its name, and
the program starts there; top-level code in a second file is a compile error, as in C#, because nothing says in which order two files would run (§8).
*(assumed, §8: its id, `second-top-level`, once for each further file, at its first statement of such code; that a declaration, that of a list which uses
fill (J12) among them, state outside a function, a `test` block, a `use` line, and a use of a keyword that declares names or only adds an entry to a list
are no top-level code; and that a folder with none is refused by `kurz build` and `kurz run`, `error: no top-level code in shop`, while `kurz test` runs
its tests)* The id is not in the error table: a case of the corpus is a single file, so no case can expect it, and of the compile errors the table lists
the ids a case can expect.

Case: [functions/top-level.kz](../corpus/functions/top-level.kz)
```kurz
print("first")
print("second")
```

### F6 (assumed, §8) Use before declaration

A function or a type can be used above the line that declares it, as in C#.

Case: [functions/use-before-declaration.kz](../corpus/functions/use-before-declaration.kz)
```kurz
print(Double(4))

int Double(int n) => n * 2
```

### F7 (decided, §4, §8) Lambdas

A lambda is written as in C#: `x => x * 2`. A lambda has a type of its own, written as F11
writes function types, when its parameters are typed and its body has a type: `() => n` with an
`int` `n` is a `() => int`, so `first = () => n` declares a variable of that type (V1); where a
type is written or expected (a parameter of F11's type, a typed variable), the lambda takes it and
its parameters need no types; where that parameter's type names type parameters of the call, the other
arguments give its parameters' types and its body the result's (T27). A lambda whose parameters have no type and no type to take, as `f =
x => x * 2`, is the compile error `cannot-infer` (T27). This is what C# 10 does with a lambda's
natural type, written down because C# before 10 had none. *(proposed)*

*(proposed, issue K996)* Where a union is required, a lambda whose parameters all have written types has its own type there, and
is a value of the union where that type is a case of it (D9), in a declaration, a `return`, an argument, an item of a list
literal and wherever else a value of a case's type is; among functions of one name it fits a union's parameter so, a conversion as that of any value of
a case is, and one of a function type by the count of its parameters, as any lambda does (F13). A lambda without
those types takes none from the union, and is `type-mismatch` (T1).

Case: [functions/lambda-cannot-infer.kz](../corpus/functions/lambda-cannot-infer.kz)
```kurz
f = x => x * 2
print(f(2))
```

Case: [functions/lambda.kz](../corpus/functions/lambda.kz)
```kurz
int Apply(int x, (int) => int change) => change(x)

print(Apply(3, x => x * 2))
print(Apply(3, x => {
    return x * x
}))
```

Case: [functions/lambda-in-union.kz](../corpus/functions/lambda-in-union.kz)
```kurz
union Step((int) => int, string)

data Pair(Step One, Step Two)

void Show(Step step) {
    match step {
        string s => print(s)
        else => print("a function")
    }
}

// a lambda with written parameter types has a type of its own, a case of the union, wherever the union is required
Show((int n) => n + 1)
pair = Pair((int n) => n + 2, "none")
Show(pair.One)
Show(pair.Two)
mut steps = List<Step>()
steps.Add((int n) => n + 3)
Show(steps[0])
List<Step> more = [(int n) => n, "text"]
Show(more[0])
Show(more[1])
```

Case: [functions/lambda-in-union-called.kz](../corpus/functions/lambda-in-union-called.kz)
```kurz
union Step((int) => int, string)

void Run(Step step, int n) {
    match step {
        (int) => int f => print(f(n))
        string s => print(s)
    }
}

class Machine(Step first) {
    pub void Go(int n) {
        Run(first, n)
    }
}

void Show(Step step) {
    Run(step, 9)
}

void Show(int n) {
    print(n)
}

Run((int n) => n + 1, 1)
Machine((int n) => n + 1).Go(2)
mut steps = List<Step>()
steps.Add((int n) => n + 4)
Run(steps[0], 4)
Show((int n) => n + 1) // of the two functions, the one whose parameter's type has the lambda's
```

Case: [functions/lambda-in-union-overloads.kz](../corpus/functions/lambda-in-union-overloads.kz)
```kurz
union Step((int) => int, string)
union Outer(Step, bool)

void Show(Step step) {
    print("a step")
}

void Show(int n) {
    print(n)
}

void Call(Step step) {
    print("a step")
}

void Call((int) => int f) {
    print(f(3))
}

class Machine(int N) {
    pub void Run(int n) {
        print(n + N)
    }

    pub void Run(Outer? step) {
        print("an outer step")
    }
}

Show((int n) => n + 1) // of the two functions, the one whose parameter's type has the lambda's
Show(5)
Call((int n) => n + 1) // the function that takes the lambda's type itself fits exactly (F13)
Machine(1).Run((int n) => n + 1)
```

Case: [functions/lambda-in-union-without-types.kz](../corpus/functions/lambda-in-union-without-types.kz)
```kurz
union Step((int) => int, string)

void Run(Step step) {
    match step {
        string s => print(s)
        else => print(0)
    }
}

// a lambda whose parameters have no written type has no type of its own, and the union gives it none
Run(n => n + 1)
```

Case: [keywords/function-slot.kz](../corpus/keywords/function-slot.kz)
```kurz
// an expression slot of a function type gives the lambda of a use its types, whatever the name of the slot, and a name with a capital is a slot's
// as any other is
keyword ask <() => int f> {
    print(f())
}

keyword apply <(int) => int f> "to" <int Count> {
    print(f(Count + 1))
}

keyword tell <(int, string) => string f> {
    print(f(1, "small"))
}

n = 4
ask () => 3
ask () => n + 1
apply x => x * 3 to 2
tell (i, s) => i > 1 ? "big" : s
```

Case: [memory/lambda-in-raw.kz](../corpus/memory/lambda-in-raw.kz)
```kurz
// a lambda in a `raw` block reads the code around it as any lambda does, and a place through a pointer, which it can change, and the block of an
// `attempt` is code there too
int Apply((int) => int g) => g(3)

mut a = 3
raw {
    add = () => a + 1
    print(add())
    p = &a
    print(Apply(n => n * *p + 3))
    put = (int n) => {
        *p = n
    }
    put(9)
    print(*p)
    x = attempt {
        7
    } else {
        Crashed => 0
    }
    print(x)
}
```

### F8 (assumed, §4) Parameters are immutable

Inside a function a parameter is an immutable variable, unless it is marked `mut` (M7).
Assigning to it is the compile error `assign-immutable`.

Case: [functions/parameter-immutable.kz](../corpus/functions/parameter-immutable.kz)
```kurz
int Next(int n) {
    n = n + 1
    return n
}

print(Next(1))
```

### F9 (decided, §8) Private by default

A member is private to its type. A top-level type or function is private to its folder. `pub`
exposes it; `prot` exposes a member to inheriting types. The fields of a primary constructor
are the exception (D14). Using a member that is not visible from where it is used is the compile
error `not-visible` *(proposed id)*.

A member marked `internal` is visible to the files of its folder and to nothing outside it, as C#'s
`internal` is visible in its assembly and Rust's `pub(crate)` in its crate (§8). *(assumed, §8:
`internal` is a core word (L18); `pub` and `internal` before one declaration are `syntax`, as C#
refuses two access modifiers; before a top-level type or function `internal` says what no modifier
says.)*

Case: [classes/private-member.kz](../corpus/classes/private-member.kz)
```kurz
class Counter {
    mut int count = 0

    void Add() {
        count = count + 1
    }
}

c = Counter()
c.Add()
```

Case: [classes/internal-member.kz](../corpus/classes/internal-member.kz)
```kurz
class Counter {
    internal mut int count = 0

    internal void Add() {
        count = count + 1
    }

    internal static int Twice(int n) => n * 2
}

c = Counter()
c.Add()
c.Add()
print(c.count)
print(Counter.Twice(5))
```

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

No case shows the folder part, a member without `pub` or one marked `internal` used from another
folder: it takes several folders, and a case of the corpus is a single file. The tests of the compiler show it (`FolderTests`).

### F10 (decided, §8, §13) Folders and `use`

A folder is a namespace; there is no `namespace` line. Files in one folder see each other without imports. A folder that holds `project.kz` is one program of its own `.kz` files and those of the folders inside it, `kurz build shop`, and a file named alone is a program of its own (§2). *(assumed, §2, §8: the files are those whose names end in `.kz`, but for `project.kz` and a name that starts with a dot, read in the order
of their paths, compared code point by code point; two of one folder that declare one name get the error one file gets, at the second; an error names its file, `shop/users.kz:3`; and the build reads of `project.kz` the lines `allow raw` (R7), `allow native` (R16) and `allow keywords` (J10), one grant to a line, which the folder's own files then have, in any order and a line written twice as one grant, and `embed
"../pages" as "pages"`, the name of a folder outside (S43), and any other that holds more than comments is `not supported`; a named folder without `project.kz` is refused, `error: no project.kz in the folder`, and `kurz build`, `kurz run` and `kurz test` that name nothing take the current folder where it holds `project.kz`, and print the usage of `kurz` and end with 1 where it does not; the name `project.kz` is matched as
the file system finds it, so that `Project.kz` is the file of the project on Windows and a source on Linux)* `use` brings in another folder or a package: a folder of the project by its path from the folder of `project.kz`, `use a/util`, and a package by the name of its line in `project.kz`, `use json`. A type it holds is visible unqualified, `Json.Parse<T>(text)`, and is named through the folder too, `json.Json`; a
function at the top of the folder is reached through the folder's last name, `util.Trim(s)`, `sys.Write(...)`; `use fastjson as fj` gives the folder another name in the file, `fj.Json`, `fj.Parse(text)`. Two folders a file uses that both hold a type of one name are the compile error `ambiguous-name` at the bare use of that name, and two whose last names agree are `redeclared` at the second `use` line, which `as` fixes,
`use b/util as butil` (§8, §13). A `use` line whose name is both a folder at the top of the project and a line of `project.kz`, `use json` beside a folder `json`, is `ambiguous-name` at that line, in every file of the project, those of the folder `json` included, and with `as` too, `use json as j` (§8). The reading reads a project's files: the runtime's `use sys` and `use std` stand as §2 makes them, and in a program's
file they are paths like any other, which a folder at the top or a line of `project.kz` of that name answers, `unknown-name` where the project has neither (§8). A `.` or `..` where a name of the path stands, `use ../util`, is `syntax` (§8). A path longer than a package's line name reaches that package's folder: with a line `json` of `project.kz` and no folder `json` at the top, `use json/schema` reaches the folder
`schema` of that package (§8, §13). *(assumed, §8, §13: the two ids; a type of the file's own folder is the one its bare name means; every name at the top of a folder that is no type is reached through the folder's name; a package's qualifier is the name of its line, and that of a longer path into it its last name, `schema` in `use json/schema`, as for a project's folder; `as` takes the place of the qualifier the path
gives in the file, a path's last name or, for a package's line alone, the line's name, the old name reaching nothing through that line and being `unknown-name` where no other `use` line of the file, and no declaration the place sees, gives it; the names `redeclared` compares are the qualifiers the `use` lines give, and a qualifier that a name at the top of the file's own folder has, or that every file sees, `use util as
File`, is `redeclared` at the `use` line; a path that names no folder of the project and no line of `project.kz`, a path longer than a package's line name whose folder the package lacks, `use json/nosuch` where no folder `json` stands at the top (beside one, the sentence below), and a path that, after its first name, reaches or passes through a folder, of the project or of a package, that holds a `project.kz` of its own,
which that package's line alone reaches, are `unknown-name` at the `use` line; a space beside a `/` reads as one between any two tokens, `use a / util` being `use a/util`, and a line break ends the path; a longer path whose first name is both a folder at the top and a line of `project.kz`, `use json/schema`, is `ambiguous-name` at its `use` line too; a folder at the top that holds a `project.kz` of its own is no folder of
the project, so that `use json` beside it names the line)* A longer path whose first name is both a folder at the top and a line of `project.kz`, and whose rest neither holds, `use json/nosuch`, is `ambiguous-name` at its `use` line too, not `unknown-name`: the path's first name is read before the rest (§8).

Every folder inside the project is read and checked, and `kurz test` runs its tests, whether a `use` names it or not (§8); one that holds a `project.kz` of its own, one whose name
starts with a dot and one that is a link are passed over *(assumed, §8: the link)*. Two folders may use each other (§8). *(assumed, §8: the rest of this paragraph, but for what
it says is decided)* No path names the project's own folder, so what stands there is reached from no folder inside the project, `unknown-name`, and the program starts there: a
statement at the top of a file further inside is `second-top-level` (F5). A `pub` declaration may name a type without `pub`; where another folder would get a value of that type, by
a call or a member, the error is `not-visible` (§8), but for a value that a generic function holds for its caller, by a type argument or a field of one; a value of several cases
(O1), the `Reason` of a crash among them, is one only where such a case is taken out of it. A variable takes no name of a type of a folder that its file uses, `redeclared` (V9), and
may take that of a function there, which its file reaches through the folder's name alone:

```text
// shop/text/tickets.kz
data Ticket(int N)

pub Ticket Fresh() => Ticket(1)

// shop/start.kz
use text

t = text.Fresh()      // not-visible
```

*(assumed, §8: this paragraph)* An overload without `pub` is no candidate of a call in another folder. A type that a test puts in the place of another (Y9) is seen wherever that other one is, and a sample of
documentation (Y19) sees the `use` lines of its file, before which its own go. An attribute is named through its folder too, `[util.Key]` (D25). What a running program says of a name, in a printed value, a trace and
the text of a contract, has no folder; a compile error writes `util.Word` where the project declares the name `Word` twice. The line `allow raw` of `project.kz` is the grant of every folder of the project (R7).

Case: [functions/use-names-nothing.kz](../corpus/functions/use-names-nothing.kz)
```kurz
use nothing_here

print(1)
```

Case: [functions/use-sys-in-a-program.kz](../corpus/functions/use-sys-in-a-program.kz)
```kurz
use sys

print(1)
```

Case: [functions/use-path-with-dots.kz](../corpus/functions/use-path-with-dots.kz)
```kurz
use ../util

print(1)
```

No case: the forms that take several files or a `project.kz`, since a case of the corpus is a single
file with none; `FolderTests` holds them.

### F11 (decided, §4) Function types and what a lambda captures

The type of a function value is written with an arrow: the parameter types between brackets, `=>`, and the result type, as in `(int) => bool`. A lambda reads the
variables around it and cannot assign them: assigning one is the compile error `capture-assign`. The lambda holds a copy of each (F15), and a class instance is no part
of the copy: the lambda holds a reference to the same instance. So every change of the copy is `capture-assign` too, since it would be lost: an assignment into a path
from a captured variable that reaches no instance (M4), a `mut` method called on the variable or on such a path (M5), and passing the variable or such a path as a
`mut` argument (M7). *(proposed: the record speaks of assigning)* A path reaches an instance where a field of an instance lies on it, whatever the path does after that
field, the field it assigns, one whose list or map it writes into or one whose `data` value it writes into: `() => { b.Xs[0] = 2 }` and `() => { b.Data.X = 1 }`, with
`Data` a `mut` field of a `data` type, reach the instance `b`, while `() => { d.Item = Counter(2) }`, with a `data` value `d` whose field `Item` holds an instance,
assigns a field of the copy and is `capture-assign` *(proposed: as the sentence before)*. An instance changes through every reference (K2), so the lambda may change
what an instance it captured holds, a `mut` field by an assignment, `() => { c.Count = 5 }`, or through a method, `() => c.Add(1)`, while `() => { c = Counter(1) }`
and `() => { d.X = 1 }` with a `data` value `d` stay `capture-assign` (§4, against a method call alone and against neither). It may also write into the list or the map
that a `mut` field of the instance holds, `() => { b.Xs[0] = 2 }` and `() => b.Xs.Add(3)`, as M5's reading of K2 takes the same write outside a lambda (§4), and pass a
`mut` field of the instance as a `mut` argument, `() => Fill(mut Items)` inside a method (M7; §4). A field without `mut` of a class instance changes in a lambda no
more than outside it: assigning it is `assign-immutable` (K1), and writing into what it holds, a `mut` method on it and passing it as `mut` by its name inside a method
are `mut-required` (M5, M7, K1). An instance that a captured `data` value holds is one the lambda may change too, `() => { d.Item.Count = 1 }` *(assumed)*.
The result type of a function type may be `void`, `(int) => void` (C#'s `Action<int>`); `(int) => int?` is a function that returns an `int?`, and a nullable
function type is written `((int) => int)?`. *(assumed)* A lambda whose body is a call with a `void` success, `x => print(x)`, is a lambda with
a `void` result and no use of the call as a value (O10). The `=>` of a function type reaches to the end of the type, so `(int) => int | NotFound` returns the union,
and a union of a function type and another type is written `((int) => int) | NotFound`, as the nullable one is; such a lambda under a function type whose result is not
`void` and whose first case is not `void` (O10), `(int) => int`, is `type-mismatch` (T1) at the lambda, since its result is `void` where an `int` is required.
Under a result whose first case is `void`, `() => void | IoError`, it fits, as its block form `() => {
print("x") }` does (O10), and gives that case; a function value of type `() => void` stays `type-mismatch` (T1) there (§4).

Case: [functions/function-type.kz](../corpus/functions/function-type.kz)
```kurz
int Apply((int) => int f, int n) => f(n)

print(Apply(x => x + 1, 4))
print(Apply(x => x * x, 4))
```

Case: [functions/capture-read.kz](../corpus/functions/capture-read.kz)
```kurz
bool Test(int x, (int) => bool test) => test(x)

limit = 1
print(Test(2, x => x > limit))
print(Test(1, x => x > limit))
```

Case: [functions/capture-assign.kz](../corpus/functions/capture-assign.kz)
```kurz
bool Test(int x, (int) => bool test) => test(x)

mut total = 0
print(Test(1, x => {
    total = total + x
    return x > 0
}))
print(total)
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

Case: [functions/capture-writes-field.kz](../corpus/functions/capture-writes-field.kz)
```kurz
class Box(mut List<int> Items)

b = Box([1, 0])
first = () => { b.Items[0] = 2 }
first()
print(b.Items)
```

Case: [functions/function-type-void.kz](../corpus/functions/function-type-void.kz)
```kurz
void Run((int) => void f) {
    f(1)
}

Run(x => print(x))
// the lambda's body is a call with a void success: a void lambda, and no use of the call as a value (F11)
```

Case: [functions/function-type-void-union.kz](../corpus/functions/function-type-void-union.kz)
```kurz
data Oops

void | Oops Run(() => void | Oops f) {
    f()
}

Run(() => print("x")) else {
    Oops => print("oops")
}
// the lambda's body is a call with a void success, under a result whose first case is void: it gives that case, as its block form does (F11, O10)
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

Case: [functions/library-function-no-value.kz](../corpus/functions/library-function-no-value.kz)
```kurz
// a function of the library is called, and its name alone stands for no value (F11)
read = File.ReadAll
print(1)
```

### F12 (decided, §8) Overloads, default values, named arguments

Functions may share a name when their parameters differ: in their number, or in the type of a parameter at the same place. Names, default values and the `mut` marker (M7) make no difference, so `Fill(List<int>)` next to `Fill(mut List<int>)` is the compile error `duplicate-function`, and a call of one of them without `mut` is M7's `mut-at-call`, never a quiet pick of the other. A parameter can have a default value, and an argument can be passed by name (D11). Which function a call picks when more than one fits is F13. *(proposed: what "differ" is, and the id)* Arguments are evaluated from left to right, as in C# *(assumed)*, in the order written at the call, named arguments included. A method's receiver is evaluated before its arguments: its value, or for a `mut` method the place of its value, so that an argument that assigns the variable the receiver of a method without `mut` reads leaves that call with the value the receiver read, as
Rust evaluates a method's receiver first, and as C# evaluates the target of a call first where it is an instance of a class; for a struct C# passes the variable as `ref this`, which its method reads after the arguments ran, so that `c.Show(Set(ref c))` gives `901` there where Kurz gives `101`, and a `mut` method works on what its place holds when its body runs (D16) (§8, which kept the value read first for a `data` value against C#'s order for a struct). A parameter's default value is a constant expression, as C# requires of it: a literal, `null`, a value of an `enum` or `flags`, a `data` value without fields, or an expression of literals that T6 folds, and a `data` value made by its name whose every argument is such a constant, `Rate(240, 5s)`, which goes beyond C#, where `new S()` is a default only for a value type `S` and only without arguments (CS1736), while `Rate(n, 1s)` with a variable `n`
stays no constant (§8, against any expression evaluated at each call that leaves it out, as Kotlin evaluates one) *(assumed, §8: such a value as an argument of another, a field it leaves out taking its own default (D11), which this rule holds to a constant where the field is declared, an instance of a class being no such value, and the cost, that such a value is made at each call that leaves the argument out)* (C# also takes `default`, which the record does not name); one that is not is the compile error `default-not-constant`, at the parameter (against `type-mismatch` (T1) and `syntax` (E4); the spelling of the id and its line are *(assumed)*). The default of a field of a class body may be any expression (K7). The default of a parameter of a method, `static` or not, is read with the members of its class in sight, as C# reads it: a field, a `static` field or a method of the class named there is no constant, so
it is `default-not-constant`, as C# gives CS1736 for a `static readonly` field (§8). *(assumed, §8: `this` in the default of an instance method is no constant either, and `this` or a member of an instance, a field or a method, in the default of a `static` method is K19's `static-mismatch`, as in its body, in place of `default-not-constant`)* A call of a `virtual` method or of its override takes the default of the method its receiver's static type names, and runs the body the object's type gives, as C# does, so one object's call passes different values by the type of the variable it is read through; an override without a default has none of its own, and a call on the derived type that leaves the argument out is `argument-mismatch` (D11) (§8).

Case: [functions/named-argument-order.kz](../corpus/functions/named-argument-order.kz)
```kurz
int Show(string s, int v) {
    print(s)
    return v
}

int Add(int a, int b) => a + b

print(Add(b: Show("b", 2), a: Show("a", 1)))
```

Case: [functions/receiver-first.kz](../corpus/functions/receiver-first.kz)
```kurz
data P(int N) {
    pub int Show(int k) => N * 100 + k
}

int Set(mut P p) {
    p = P(9)
    return 1
}

mut c = P(1)
print(c.Show(Set(mut c)))
print(c.N)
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

Case: [functions/default-not-constant.kz](../corpus/functions/default-not-constant.kz)
```kurz
string Pick() => "hi"

void Greet(string name, string word = Pick()) {
    print("{word} {name}")
}

Greet("Ann")
```

Case: [functions/default-data-of-constants.kz](../corpus/functions/default-data-of-constants.kz)
```kurz
data Rate(int BytesPerSecond, int GraceSeconds)

data Limits(int MaxLine = 8192, Rate BodyRate = Rate(240, 5))

data Pair(Rate First, Rate Second)

int PerSecond(Rate r = Rate(1, 1)) => r.BytesPerSecond

int Sum(Pair p = Pair(Rate(1, 1), Rate(2, 2))) => p.First.BytesPerSecond + p.Second.BytesPerSecond

a = Limits()
print("{a.MaxLine} {a.BodyRate.BytesPerSecond} {a.BodyRate.GraceSeconds}")
b = Limits(1000)
print("{b.MaxLine} {b.BodyRate.BytesPerSecond} {b.BodyRate.GraceSeconds}")
print(PerSecond())
print(PerSecond(Rate(7, 2)))
print(Sum())
```

Case: [functions/default-data-call-argument.kz](../corpus/functions/default-data-call-argument.kz)
```kurz
data Rate(int BytesPerSecond, int GraceSeconds)

int One() => 1

int PerSecond(Rate r = Rate(One(), 1)) => r.BytesPerSecond

print(PerSecond())
```

Case: [functions/default-class-instance.kz](../corpus/functions/default-class-instance.kz)
```kurz
class Counter(int Count)

int Read(Counter c = Counter(1)) => c.Count

print(Read())
```

Case: [functions/default-empty-list.kz](../corpus/functions/default-empty-list.kz)
```kurz
int Size(List<int> xs = []) => xs.Count

print(Size())
```

Case: [functions/duplicate-function.kz](../corpus/functions/duplicate-function.kz)
```kurz
void Fill(List<int> xs) {
    print(xs.Count)
}

void Fill(mut List<int> xs) {
    xs.Add(1)
}

Fill(List<int>())
```

Case: [functions/duplicate-method.kz](../corpus/functions/duplicate-method.kz)
```kurz
data Shelf<T>(T First) {
    pub int Find(T item) => 1
    pub int Find(T other) => 2
}

print(Shelf(4).Find(0))
```

Case: [functions/overload.kz](../corpus/functions/overload.kz)
```kurz
void Show(int n) {
    print("int {n}")
}

void Show(string s) {
    print("text {s}")
}

void Show(int a, int b) {
    print("pair {a} {b}")
}

Show(4)
Show("four")
Show(4, 5)
```

Case: [classes/generic-class-default.kz](../corpus/classes/generic-class-default.kz)
```kurz
// the defaults of a generic class's constructor and of its methods, two of them of types that name the type parameter
class Shelf<T>(T First, int Room = 2, List<T>? More = null) {
    pub T? Given(T? other = null) => other
    pub int Sum(int n, int add = 4) => n + add
    pub int Held() => More?.Count ?? 0
}

numbers = Shelf(4)
print("{numbers.First} {numbers.Room} {numbers.Sum(3)} {numbers.Held()}")
words = Shelf("a", 1, ["b"])
print("{words.First} {words.Room} {words.Held()}")
print("{words.Given() ?? "none"} {words.Given("c") ?? "none"} {words.Sum(1, add: 5)}")
```

Case: [functions/overload-static-beside.kz](../corpus/functions/overload-static-beside.kz)
```kurz
data Money(int Cents) {
    pub int More(int cents) => Cents + cents

    // a value of the type is one parameter more
    pub static int More(Money first, int cents) => first.Cents + cents + 1
}

class Shop(int N) {
    pub int Open(int n) => N + n

    pub static int Open(Shop shop, int n) => shop.N * n
}

data Pair<V>(V First) {
    pub int Count() => 7

    pub static V Count(Pair<V> pair) => pair.First
}

print("{Money(1).More(2)} {Money.More(Money(1), 2)}")
print("{Shop(3).Open(2)} {Shop.Open(Shop(3), 3)}")
print("{Pair("a").Count()} {Pair.Count(Pair("b"))}")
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

Case: [functions/default-folded.kz](../corpus/functions/default-folded.kz)
```kurz
flags Rights { Read, Write, Run }

void Whole(int a = -(3 + 4), int b = 7 / 2, long c = 1L << 10, bool d = 1 < 2 && !false, bool e = 'b' < 'a') {
    print("{a} {b} {c} {d} {e}")
}

void Real(double a = 1.5 * 2, double b = 3.0 / 4.0, decimal c = 1.5m + 0.25m) {
    print("{a} {b} {c}")
}

void Time(duration a = 2s, duration b = 1s - 500ms) {
    print("{a} {b}")
}

void Set(Rights r = Rights.Read | Rights.Write) {
    print(r)
}

Whole()
Real()
Time()
Set()
Whole(a: -1)
```

Case: [functions/default-of-type-parameter.kz](../corpus/functions/default-of-type-parameter.kz)
```kurz
// a default of a parameter whose type names a type parameter is one constant for every type: `null` where the parameter takes it
data Bounds<K>(K? From = null, bool After = false, K? To = null)

T? Or<T>(T? value = null) => value

class Shelf<T>(T First, List<T>? More = null) {
    pub int Count() => 1 + (More == null ? 0 : More.Count)
}

print(Bounds<int>(3))
print(Bounds<string>(To: "z"))
print(Bounds(2, true).From ?? 0)
print("{Or(3) ?? 4} {Or<int>() ?? 4}")
print("{Shelf(1).Count()} {Shelf("a", ["b", "c"]).Count()}")
```

Case: [functions/default-of-type-parameter-mismatch.kz](../corpus/functions/default-of-type-parameter-mismatch.kz)
```kurz
T Or<T>(T value, T other = 5) => value

print(Or(3))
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

Case: [classes/overloads-in-a-chain.kz](../corpus/classes/overloads-in-a-chain.kz)
```kurz
interface Shape {
    int Area()
    int Area(int times)
}

class Plate(int W, int H) : Shape {
    pub virtual int Area() => W * H
    pub virtual int Area(int times) => W * H * times
    pub string Both() => "{Area()} {Area(2)}"
}

class Hole() : Plate(0, 0) {
    pub override int Area(int times) => 50 * times
    pub int Area(string of) => of.Bytes.Count
}

int Thrice<T: Shape>(T shape) => shape.Area() * 3
int Twice<T: Shape>(T shape) => shape.Area(2)

print(Plate(3, 4).Both())
print(Hole().Both())
Shape s = Hole()
print(s.Area(2))
print(Hole().Area("rim"))
print(Thrice(Plate(3, 4)))
print(Twice(Hole()))
```

Case: [classes/method-default-virtual.kz](../corpus/classes/method-default-virtual.kz)
```kurz
class A {
    pub virtual int F(int x = 1) => x
}

class B : A {
    pub override int F(int x = 2) => x * 10
}

A a = B()
print(a.F())
print(B().F())
```

Case: [classes/method-default-field.kz](../corpus/classes/method-default-field.kz)
```kurz
class Counter(int Start) {
    pub int Next(int from = Start) => from + 1
}

print(Counter(1).Next(2))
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

Case: [control/label-named-argument.kz](../corpus/control/label-named-argument.kz)
```kurz
// `outer:` in a call's parentheses names an argument, not a label (C12), and `Twice` has no parameter `outer` (F12)
int Twice(int n) => n * 2

print(Twice(outer: loop {
    break 3
}))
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

Case: [functions/move-default.kz](../corpus/functions/move-default.kz)
```kurz
// a parameter written `move` has a default as any other, which the call that leaves the argument out gives
class Cart(mut int Items)

data Place(int X)

string Take(move Cart? cart = null) => cart == null ? "nothing" : "{cart.Items}"
string Name(move string name = "abc") => name
string At(int n, move Place at = Place(7)) => "{n} and {at.X}"

c = Cart(2)
print(Take())
print(Take(move c))
print(Name())
print(At(0))
```

### F13 (decided, §8) Which overload a call picks

A call can fit more than one function of its name: through widening (T8), when `Show(int)` and `Show(long)` both take a `short`, and through a
default value (F12), when `Show(int a)` and `Show(int a, int b = 0)` both take one `int`. A function whose parameters have exactly the types of
the arguments, with no default value used, wins. When a generic function (T19) and a function without type parameters both fit exactly, the one
without type parameters wins, as in C#: `Show<T>(T x)` and `Show(int n)` are not ambiguous for an `int` *(proposed)*. Any other call that fits
more than one function is the compile error `ambiguous-call`; a conversion (T10) at the call picks one. Two methods of a generic type whose
parameters differ as written and are the same with the type's arguments, `Find(T item)` and `Find(int place)` of a `Shelf<int>`, both fit an
`int` exactly, so the call is this error too, and an argument by name (D11) picks one *(assumed, §4: C# takes the one whose written type is no
type parameter)*. In generic code the call picks where the body is checked: on its text, where a value of a type parameter `T` has the type `T`
and, where `T` has a limit, the limit's type too (T19), so that a copy for `int` calls the function that the text picked, or in each copy in a
function that reads its type, or that may hand it to one that does (T33). A literal argument has the type F14 gives it. An argument `c ? a : b`
whose sides have no type in common, or have one that fits none of the functions the arguments of other forms leave, leaves the pick to the
others, and T40 names the error where these pick none *(assumed, §4)*.

Case: [functions/overload-nested.kz](../corpus/functions/overload-nested.kz)
```kurz
string Kind(int n) => "number"
string Kind(string s) => "text"

int Next(int n) => n + 1
string Next(string s) => "{s}."

class Scale(int By) {
    pub int Of(int n) => n * By
    pub string Of(string s) => "{s}{By}"

    pub static int Down(int n) => n - 1
    pub static string Down(string s) => s

    pub string Both() => "{Kind(Of(1))} {Kind(Down("a"))}"
}

print("{Kind(Next("a"))} {Kind(Next(Next(1)))}")
print(Scale(2).Both())
print("{Next(Next(Scale.Down(2)))} {Kind(Scale(3).Of("a"))}")
```

Case: [functions/overload-in-generic.kz](../corpus/functions/overload-in-generic.kz)
```kurz
string Of(int n) => "plain {n}"
string Of<T>(T x) => "any"

// picked on the text, where `x` is a `T` and no `int`
string Both<T>(T x) => "{Of(x)} {Of(3)}"

string Held(int n) => "plain {n}"
string Held<T>(List<T> xs) => "list"
string Listed<T>(T x) => Held([x])

string Kind<T>(T x) => match T.Kind {
    TypeKind.Int => "int"
    else => "other"
}

string Told(int n) => "plain {n}"
string Told<T>(T x) => "any {Kind(x)}"
int Told(int a, int b) => a + b

// `Told` can hand the type to a function that reads it, so each copy picks by its own type
string Tell<T>(T x) => "{Told(x)}, other {Told(1, 3)}"

print(Both(1))
print(Both("a"))
print(Listed(1))
print(Tell(1))
print(Tell("a"))
print(Kind(3))
```

Case: [functions/overload-over-fields.kz](../corpus/functions/overload-over-fields.kz)
```kurz
data Row(int A, List<string> B, bool C)

string Told<V>(V of, int item) => "int {item}"
string Told<V>(V of, bool item) => "bool {item}"
string Told<V, I>(V of, List<I> items) => "{items.Count} items"

// in a loop over the fields each pass has a field of its own type, and picks by it
string All<V, P>(V of, P row) {
    mut s = ""
    for f in P.Fields {
        s = "{s}{f.Name}: {Told(of, f.Get(row))}\n"
    }

    return s.Trim()
}

print(All(1, Row(4, ["a", "b"], true)))
print(All("x", Row(5, [], false)))
```

Case: [functions/overload-exact.kz](../corpus/functions/overload-exact.kz)
```kurz
void Show(int n) {
    print("int {n}")
}

void Show(long n) {
    print("long {n}")
}

void Show(int a, int b = 0) {
    print("two {a} {b}")
}

int i = 4
int j = 5
long big = 4
Show(i)
Show(big)
Show(i, j)
```

Case: [types/conditional-argument.kz](../corpus/types/conditional-argument.kz)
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

int Kind(Node n) => n.Kind()
string Show(Node n, int m) => "{n.Kind()} and {m}"
string Show(Node n, string s) => "{n.Kind()} or {s}"
T Second<T>(T a, T b) => b

named = 1 + 1 == 2
Node node = Truth(true)

// neither side widens to the other, and each fits the parameter's type
print(Kind(named ? Name(4) : Truth(false)))

// where two functions have the name, the other argument decides which one is meant
print(Show(named ? Truth(true) : Name(4), 1))
print(Show(match named {
    true => Truth(true)
    false => Name(4)
}, "b"))

// the other argument gives `T`
print(Second(node, named ? Name(5) : Truth(false)).Kind())

// a literal on each side takes it too
byte Given(byte b) => b
print(Given(named ? 6 : 7))

// and beside a function that takes no `int` there either, where the other argument decides
byte Either(byte b, int m) => b
string Either(string s, string t) => s
print(Either(named ? 8 : 9, 1))

// one whose own type fits a function beside the others decides as any argument does, on either side of one whose type fits none
string Both(byte b, int m) => "int {b} {m}"
string Both(byte b, string m) => "text {b} {m}"
string Back(int n, byte b) => "int {n} {b}"
string Back(string s, byte b) => "text {s} {b}"
print(Both(named ? 1 : 2, named ? "a" : "b"))
print(Back(named ? "c" : "d", named ? 1 : 2))

// of two functions that the others leave, the one without type parameters wins, as for any call
string Plain(byte b, int m) => "plain {b} {m}"
string Plain<P>(byte b, P m) => "generic {b}"
print(Plain(named ? 1 : 2, 5))

// a lambda's body decides beside a conditional whose sides have no type in common, and so does an argument beside such a one and one of another type
string Ran(Node n, () => int f) => "int {f()}"
string Ran(Node n, () => string f) => "text {f()}"
print(Ran(named ? Name(1) : Truth(false), () => 5))

string Three(Node n, byte b, int m) => "int {n.Kind()} {b} {m}"
string Three(Node n, byte b, string m) => "text {n.Kind()} {b} {m}"
print(Three(named ? Name(4) : Truth(false), named ? 1 : 2, 5))
```

Case: [types/conditional-argument-calls.kz](../corpus/types/conditional-argument-calls.kz)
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

data Shape(int Size)
data Round(int R) : Shape
data Square(int W) : Shape

actor Shelf {
    pub int Put(Shape s, int more) => s.Size + more
}

class Held(Node N, int M) {
    pub int All() => N.Kind() + M
    pub int With(Node other, string s) => other.Kind() + s.Bytes.Count
    pub int With(Node other, int m) => other.Kind() + m
}

string Three(Node a, Node b, int c = 1) => "{a.Kind()} {b.Kind()} {c}"
int Used<T>(T a, T b, (T) => int run) => run(b)

yes = 1 + 1 == 2
Node node = Name(8)

// an argument by its name, in another order
print(Three(yes ? Name(1) : Truth(false), node, c: 4))
print(Three(c: 5, b: yes ? Name(2) : Truth(false), a: yes ? Truth(true) : Name(1)))

// a lambda after it takes the type the other argument gave
print(Used(node, yes ? Name(5) : Truth(false), n => n.Kind() * 2))

// a constructor, and a method with a second one of its name
held = Held(yes ? Name(6) : Truth(false), 1)
print(held.All())
print(held.With(yes ? Name(6) : Truth(false), "abc"))
print(held.With(match yes {
    true => !yes ? Name(6) : Truth(true)
    false => Name(9)
}, 7))

// a function value, and a message of an actor
(Node, int) => int f = (n, m) => n.Kind() * m
print(f(yes ? Name(7) : Truth(false), 2))
shelf = spawn Shelf()
print(shelf.Put(yes ? Round(7, 7) : Square(4, 2), 3))
```

Case: [types/conditional-argument-undecided.kz](../corpus/types/conditional-argument-undecided.kz)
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

string Show(Node n) => "node {n.Kind()}"
string Show(Name n) => "name {n.Kind()}"

named = 1 + 1 == 2

// no other argument decides which function is meant, so the two sides have no type in common
print(Show(named ? Name(4) : Truth(false)))
```

Case: [functions/overload-method-type-parameters.kz](../corpus/functions/overload-method-type-parameters.kz)
```kurz
class Shop(int N) {
    pub string One<T>(T item) => "one"

    pub string One<T>(T item, int count) => "two {count}"

    pub string One<T, U>(T item, U other, string word) => "{word} {N}"

    pub string Many<T>(List<T> items) => "list {items.Count}"

    pub static string Made(int n) => "made {n}"

    pub string Made(string s) => "{N} {s}"
}

shop = Shop(5)
print(shop.One("a"))
print(shop.One("a", 3))
print(shop.One("a", true, "pair"))
print(shop.Many([1, 2]))
print(Shop.Made(7))
print(shop.Made("a"))
```

Case: [functions/overload-ambiguous.kz](../corpus/functions/overload-ambiguous.kz)
```kurz
void Show(int n) {
    print("int {n}")
}

void Show(long n) {
    print("long {n}")
}

short s = 4
Show(s)
```

Case: [functions/overload-method-ambiguous.kz](../corpus/functions/overload-method-ambiguous.kz)
```kurz
class Shelf<T>(T First) {
    pub int Find(T item) => 1
    pub int Find(int place) => 2
}

print(Shelf("a").Find("b") + Shelf("a").Find(0))
print(Shelf(4).Find(place: 0) + Shelf(4).Find(item: 0))
print(Shelf(4).Find(0))
```

A lambda fits a function by its body as well as by the count and the written types of its parameters: where the functions' types
differ at the lambda, one whose body does not build under a function's type does not fit that function, so `Show(x => x.Name)`
rules out the function that takes an `(Order) => int`. Of two functions that differ in nothing an argument lands on but in the
lambda's result, the one that takes a value wins over the one whose result is `void`: `Do(1, () => Four())` runs the `Do` that
takes a `() => int` and not the one that drops the 4, and a body that only throws, which fits both, runs it too. This goes
before the preference for the function without type parameters, so that `Run<T>(() => T f)` wins over `Run(() => void f)` where
the body gives a value; it does not go before a function that uses no default value. A block that gives no value, `() => {
Four() }`, fits the function whose result is `void` alone, and so does a variable whose type is written so. A body whose first
error is the same under each function, the same id on the same line with the same text, has that error, and the call none beside
it (E1); one that is refused for another reason under each, a `string` that is no `int` and no `bool`, makes the call
`argument-mismatch`. The name of a function in place of the lambda, `Do(Four)`, is `syntax` as anywhere (F11). *(assumed: an
exception for a lambda alone to the rule that a call no function fits exactly is an error, as C# picks but for two
shapes: C# takes the function with a default value where its lambda gives the value, and finds a call ambiguous whose other
argument is exact for one function and whose lambda is better for the other, where the exact one wins here as in any call. The
cost is that a body is read up to twice for each function type its place has among the functions, which such calls inside one
another multiply, that an error in a body can change the pick, and that two calls that built run another function: one that
dropped a value beside a generic function that takes it, and `Of(() => 5)` with a `() => long` beside a `() => T`, which run the
generic one)*

Case: [functions/overload-lambda-value.kz](../corpus/functions/overload-lambda-value.kz)
```kurz
void Do(int n, () => void f) {
    print("no value: {n}")
    f()
}

void Do(int n, () => int f) {
    print("a value: {f()}")
}

int Four() => 4

void Nothing() {
}

Do(1, () => Nothing())
Do(1, () => Four()) // a call that gives a value fits both, and the function that takes the value wins
Do(2, () => {
    Four()
})
Do(2, () => {
    return 6
})
() => void quiet = () => Four()
Do(3, quiet) // a variable has its type, whatever its lambda calls
```

Case: [functions/overload-lambda-generic.kz](../corpus/functions/overload-lambda-generic.kz)
```kurz
void Run(() => void f) {
    f()
    print("dropped")
}

T Run<T>(() => T f) => f()

int Four() => 4
void Nothing() {
}

Run(() => Nothing())
print(Run(() => Four())) // the value goes before the preference for the function without type parameters
print(Run(() => "four"))
```

Case: [functions/overload-lambda-no-fit.kz](../corpus/functions/overload-lambda-no-fit.kz)
```kurz
void Do(() => int f) {
    print(f())
}

void Do(() => bool f) {
    print(f())
}

Do(() => "four")
```

Of several functions that fit exactly by the other arguments, the one wins whose result for the lambda is the very type its body gives, or has it
as its success case beside error cases, before one that the value widens to, and that before one that a literal, or a list of them, takes only
because the result asks for it, each value having the type it has on its own (F14): `() => 5` picks `() => int` before `() => long`, `() => long`
before `() => short`, and `() => [5]` picks `() => List<int>` before `() => List<long>`. Where no function is nearer for every lambda, or two are
equally near, as `() => int` and `() => int | NotFound` are for a body that gives an `int`, the preference for the function without type
parameters decides, and else the call is `ambiguous-call`; a variable of a written function type in place of the lambda picks one where the
functions left take different function types there, which the error then says. *(assumed: the cost is two more differences from C#: `() => 5`
picks `() => long` beside `() => short`, where C# picks `short`, and is `ambiguous-call` with `() => long` beside `() => double`, as `Show(5)` is,
where C# picks `long`)*

Case: [functions/overload-lambda-body.kz](../corpus/functions/overload-lambda-body.kz)
```kurz
data User(string Name)
data Order(int Number)

void Show((User) => string f) {
    print("user {f(User("Ada"))}")
}

void Show((Order) => int f) {
    print("order {f(Order(7))}")
}

void Count(() => string f) {
    print("text {f()}")
}

void Count(() => long f) {
    print("long {f()}")
}

void Size(() => int f) {
    print("int {f()}")
}

void Size(() => long f) {
    print("long {f()}")
}

Show(x => x.Name) // an `Order` has no `Name`
Show(x => x.Number)
int five = 5
Count(() => five) // an `int` widens to a `long` and to no `string`
Size(() => 6)
Size(() => 7L)
```

Case: [functions/overload-lambda-ambiguous.kz](../corpus/functions/overload-lambda-ambiguous.kz)
```kurz
data NotFound

void Do(() => int f) {
    print(f())
}

void Do(() => int | NotFound f) {
    match f() {
        int n => print(n)
        NotFound => print("none")
    }
}

// the body gives an `int` to both, and neither result is `void`
Do(() => 4)
```

A call of a name that has more than one function and fits none of them is the compile error
`argument-mismatch`, at the call, with a message that names each function and why it does not fit.
It was chosen against the error of the first function, in the order of declaration, that the
arguments bind to, under which the error changes when two declarations swap places; the cost is a
longer message, and an id that no longer names the argument's own fault, such as
`narrowing-conversion` (T7). The line is the first line of the call, as E1 reports an error of the
whole construct *(assumed: which line of the call)*.

Case: [functions/overload-no-fit.kz](../corpus/functions/overload-no-fit.kz)
```kurz
void Show(int n) {
    print("int {n}")
}

void Show(string s) {
    print("text {s}")
}

long big = 5
Show(big)
```

A method or a property that the place of the call does not see (F9) is no candidate of the call
where the place sees one of its name: a call from a class that fits only a method or a property of a
base the class does not see gets the error of the methods of that name the place sees, a base's it
sees among them *(assumed: a reading:
a base's method the place sees stays a candidate)*, as C# leaves an inaccessible member out of
overload resolution (CS7036, CS1501). This stands against keeping such a member
a candidate and refusing the call with `not-visible`, as Rust reports a private method its
lookup found (E0624); the cost is a filter of the candidates by what the class sees, and an error
that does not name the base's method. The candidates are counted after the filter: where the place
sees one method of the name, a call that does not fit it is that method's own error, as a call of a
name with one function is (below), `type-mismatch` (T1) for an argument of a type its parameter does
not take; where it sees more than one, the call is `argument-mismatch`, whose message names each
method the place sees and no other *(assumed: a reading)*.
A call outside every class, through an instance, picks among the methods its
place sees too *(assumed: a reading)*.

Where the place sees no method of the name, the call is `not-visible` (F9) whatever its arguments,
as C#'s CS0122 and Rust's E0624 report a hidden method before its arguments. This stands against
`not-visible` only where the call fits a member the place does not see, under
which a call that fits none got the error of a call that fits none. The cost is an error that does
not say what the arguments lack while the method is hidden *(assumed: that cost)*.
The arguments are checked for their own errors beside it *(assumed: the reading of E1 for such a
call)*. The error names the nearest of those methods, the first along the chain of the class whose
method is called *(assumed: which of them)*.

Case: [classes/call-hidden-base-method.kz](../corpus/classes/call-hidden-base-method.kz)
```kurz
class Counter(int Start) {
    int Next() => Start + 1
}

class Ticket(int Seat) : Counter {
    pub int Next(int step) => Seat + step

    // `Next()` fits only the `Next` of `Counter`, which `Ticket` does not see: it is no candidate, and the call is `Next(int)`'s
    pub int Take() => Next()
}

print(Ticket(1, 2).Take())
```

Case: [classes/call-hidden-base-method-instance.kz](../corpus/classes/call-hidden-base-method-instance.kz)
```kurz
class Counter(int Start) {
    int Next() => Start + 1
}

class Ticket(int Seat) : Counter {
    pub int Next(int step) => Seat + step
}

print(Ticket(1, 2).Next()) // `Next()` fits only the `Next` of `Counter`, which the top level does not see: the call is `Next(int)`'s
```

Case: [classes/call-hidden-base-method-unseen.kz](../corpus/classes/call-hidden-base-method-unseen.kz)
```kurz
class Counter(int Start) {
    int Next(int step) => Start + step
}

class Ticket(int Seat) : Counter {
    // `Ticket` sees no `Next`: the call is `not-visible`, though its argument fits no `Next` of the chain
    pub int Take() => Next("one")
}

print(Ticket(1, 2).Take())
```

A call of a name that has one function, with an argument of a type its parameter does not take, is
`type-mismatch` (T1), a value of one type where another is required, and not `argument-mismatch`,
and so is a call of such a name whose argument is a call with a case the parameter's union does not
list (O4) *(assumed, §5: as the outcomes chapter reads both)*.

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

Case: [types/generic-limit-overload.kz](../corpus/types/generic-limit-overload.kz)
```kurz
interface Shape {
    int Area()
}

string F<T: Shape>(T x) => "generic"

string F(long n) => "long"

print(F(5))
```

Case: [types/generic-limit-overload-none.kz](../corpus/types/generic-limit-overload-none.kz)
```kurz
interface Shape {
    int Area()
}

string F<T: Shape>(T x) => "generic"

string F(bool b) => "bool"

print(F(5))
```

Case: [functions/overload-generic-union.kz](../corpus/functions/overload-generic-union.kz)

### F14 (decided, §8) A literal as an argument of an overloaded function

For the pick of an overload (F13), a literal argument has the type it has on its own (L10, L11):
`int` for `4`, `long` for `4000000000` and for `4L`. So `Show(4)` picks `Show(int)` over
`Show(long)`, as in C#. Its own type also decides which functions fit at all: `Show(4)` with
`Show(short)` and `Show(long)` fits `Show(long)` only, through widening, and picks it; the literal
does not take `short` here, although `short s = 4` lets it (L10), because the pick would otherwise
depend on the value of the literal. This differs from C#, which picks `Show(short)`. *(proposed)*

Case: [functions/overload-literal.kz](../corpus/functions/overload-literal.kz)
```kurz
void Show(int n) {
    print("int {n}")
}

void Show(long n) {
    print("long {n}")
}

Show(4)
Show(4000000000)
Show(4L)
```

### F15 (decided, §4) A `mut` variable that a lambda reads

A lambda takes the value each variable it reads (F11) has when the lambda is made, as an assignment does (M3). What its function assigns to a `mut`
variable after that is not seen inside the lambda, and what a check had shown about the variable at that point (N3) holds inside it. This is not
what C# does: there the lambda reads the variable itself and sees every later assignment. A function declared at the top level (F5) reads no
top-level variable (F16). A lambda made while an instance is built, in the `=` of a field (K7) or in a constructor (K14), takes the value of a
field it reads by its name, and not the instance, where every path to the lambda gave the field its value and that value cannot change, the field
having no `mut` and being no `weak` reference; where it reads another field, `this` or a method it takes the instance, as a lambda in a method does,
and a field that can hold it counts in the cycle rule (R9, `reference-cycle`). *(assumed, §3: an actor's takes the actor's state)*

Case: [functions/capture-value.kz](../corpus/functions/capture-value.kz)
```kurz
mut n = 1
first = () => n
n = 2
print(first())
print(n)
```

Case: [null/lambda-keeps-narrowing.kz](../corpus/null/lambda-keeps-narrowing.kz)
```kurz
string? Email(int id) {
    if id == 1 {
        return "a@example.com"
    }
    return null
}

mut email = Email(1)
if email != null {
    length = () => email.Bytes.Count
    email = Email(2)
    print(length())
}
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

Case: [memory/cycle-through-field-value-lambda.kz](../corpus/memory/cycle-through-field-value-lambda.kz)
```kurz
// the lambda reads a `mut` field and so takes the instance, whose field is given the lambda once it is made: no field of the ring is
// `mut`, and nothing would free it (issue K1085)
class Counter(mut int Count) {
    pub () => int Get = () => Count
}

print(Counter(1).Get())
```

### F16 (decided, §4) A top-level function that reads a top-level variable

A function declared at the top level (F5) reads no top-level variable: what it needs comes through its parameters, and a top-level variable's name read in its body is `unknown-name` (V10), as if the variable were declared in
another block. The name stays reserved inside the function: on the left of `=`, or in any other declaration there, it is `redeclared` (V9), so a function meant to reset the program's counter does not declare a local instead
(against a local that `unused-variable` (V5) reports unless the body reads it afterwards, and that compiles when it does; the cost is that the function cannot reuse the name, and that a top-level variable added later turns
every top-level function that already declares that name into a compile error). A parameter of the function may have the name, with `mut` or without: its type is written, so it cannot be an assignment that was meant for the
variable, and the function reads no top-level variable that it could hide (§4, against `redeclared` for a parameter too, under which a program with `jobs = Jobs()` had no function `Fill(Jobs jobs)`; the cost is that one name
means two things in one file). A parameter of a lambda inside the function and a loop variable are declarations as a local is and `redeclared` *(assumed, §4: decided are parameters, and a lambda's reads as a local of the
function)*, and so is a parameter with the name of a value for the run (Y15), which the function reads *(assumed, §4)*, and a variable reserves its name whether it is declared above or below the function (F6). *(assumed: the
reference's reading)* Only a variable at the outermost level of the top-level code reserves its name, since it lives for the whole program; a loop variable, a variable
inside a block of the top-level code and a parameter of a lambda there do not, since no function can mean them (against every variable declared outside a function reserving its name at any depth of the top-level code, as
this rule had it, and against every name of the top-level code reserving it, the parameter of a lambda there as well; Rust reserves none, as an inner `fn` may declare any name of the function around it, and
Kurz keeps those of the outermost level; the cost is that a local of a top-level function may share its name with a loop variable, a variable of a block or a parameter of a lambda of the top-level code, so that a reader may
take one for the other, and that the compiler tells the outermost level of the top-level code from the blocks inside it; Rust's way is a parameter's, too, as stated above). That the lambda is one of
the top-level code, so that inside a top-level function a lambda's parameter stays such a declaration, is *(assumed: decided is a lambda's parameter, and not where the lambda stands)*. A name that an arm of
a `match` of the top-level code binds reserves nothing either, as a variable of a block there *(assumed: decided are a loop variable, a variable inside a block and a lambda's parameter)*. In `count = count + 1` inside
such a function the one error is `redeclared`, for the declaration on the left, which the compiler reads first to learn whether the line declares; the read on the right reports nothing more (against reporting `unknown-name`
for the read first, whose message points at the read while the fix is the whole line); `count += 1` declares nothing in any place (M12), so there the one error is `unknown-name`, for the read *(assumed, §4)*. The rule stands
against reading the variable at the call as a C# local function does, which would have given two kinds of function two views of a captured variable (F15), and against taking the value at the function's
declaration as a lambda does, which a function declared above the variable (F6) could never see; the cost is that a counter or a table of the program is passed into every function, or made a field of a class. A type parameter
of the function, one that holds a constant among them (T35), takes no such name either: it is `redeclared` at the parameter, whether or not a call makes a copy of the function, since a function's signature is checked from its
text in every case (T33; §4), so that a body never has to choose which of the two it reads (§4, against the parameter hiding the variable inside its function, as C# and Rust let it; the cost is that a generic function cannot
reuse a top-level name). The parameter stands for the rest of the function, so a read of its name in the body reports nothing more, and `redeclared` at the parameter is the one error (E1). A name a use at the top level of a
file declares (J17) is no top-level variable, by its kind: an immutable value every function reads, which nothing assigns, so no read of it in a function or an actor is the compile error `unknown-name` at that read, and a
declaration of its name in a function is `redeclared`, as a top-level variable reserves its name (§9); a use whose code calls a function that reads, itself or through the functions it calls, a name the use's code has not made
when the call runs, the use's own before its code ended or one of a use after it, is `unknown-name` at the use (J17; §9; the id and the line *(assumed, §9: the build's reading)*), but for a
call through a lambda's value or an interface's method, which the build does not follow, which is the cost, a read of a name not made so far there raising `unknown-name`
at the read's line, at run time, and the refusal at the use taking the same id *(assumed, §9: the build's
reading)*, the two told apart by their time, a refusal of the build at the use against a stop of the run at the read's line, as an exception of the run-time table is raised: the crash of the actor whose message
reads it (U19), a `RuntimeError` of the kind `UnknownName` to an `attempt` around the read and to a block of `on crash` (U30, U46) *(assumed, §5: the kind's name, `UnknownName`, and its place after `InvalidArgument`, as U30
marks them)*, and in the top-level code, which the code of a use that makes its names runs in, the end of the process with `error: unknown-name at <file>:<n>` on standard error, the trace and the exit code 1 (§6) (§9).
Such a name holds, in this build, a number, a `bool`, a `char`, a time, `duration`, `longduration`, `timestamp`, `longtimestamp` or `instant`, a value of an enum, or
a `string` from a constant alone, which a function reads wherever the use stands; a name of a type that is or holds a class is `static-state` at the use (§9), and a `string` whose value needs code at run time and a name
of another type are `not supported` at the use, limits of this build *(assumed, §9: the build's reading)* (J17, K18).

Case: [functions/top-level-function-reads-no-variable.kz](../corpus/functions/top-level-function-reads-no-variable.kz)
```kurz
mut count = 0

int Next() => count + 1

count = Next()
print(count)
```

Case: [functions/top-level-name-reserved.kz](../corpus/functions/top-level-name-reserved.kz)
```kurz
mut count = 0

void Reset() {
    count = 0
}

Reset()
print(count)
```

Case: [functions/top-level-name-as-parameter.kz](../corpus/functions/top-level-name-as-parameter.kz)
```kurz
mut count = 0

int Next(int count) => count + 1

void Raise(mut int count, int more) {
    count += more
}

count = Next(count)
mut other = 2
Raise(mut other, 3)
print("{count} {other}")
```

Case: [functions/top-level-name-as-loop-variable.kz](../corpus/functions/top-level-name-as-loop-variable.kz)
```kurz
count = 3

void Show() {
    for count in 1..2 {
        print(count)
    }
}

Show()
print(count)
```

Case: [functions/top-level-name-as-lambda-parameter.kz](../corpus/functions/top-level-name-as-lambda-parameter.kz)
```kurz
count = 3

int Twice(int n) {
    f = (int count) => count * 2
    return f(n)
}

print(Twice(count))
```

Case: [functions/top-level-name-added-to.kz](../corpus/functions/top-level-name-added-to.kz)
```kurz
mut count = 0

void Bump() {
    count += 1
}

Bump()
print(count)
```

Case: [functions/top-level-name-as-type-parameter.kz](../corpus/functions/top-level-name-as-type-parameter.kz)
```kurz
int N = 3

int Thrice<const int N>() => N * 3

print(N)
```

Case: [functions/top-level-name-assigned-and-read.kz](../corpus/functions/top-level-name-assigned-and-read.kz)
```kurz
mut count = 0

void Bump() {
    count = count + 1
}

Bump()
print(count)
```

Case: [functions/top-level-loop-reserves-nothing.kz](../corpus/functions/top-level-loop-reserves-nothing.kz)
```kurz
int Twice(int n) {
    i = n * 2
    return i
}

for i in 1..2 {
    print(Twice(i))
}
```

Case: [functions/top-level-block-reserves-nothing.kz](../corpus/functions/top-level-block-reserves-nothing.kz)
```kurz
int Twice(int n) => n * 2

if true {
    n = 3
    print(Twice(n))
}
```

Case: [functions/top-level-lambda-reserves-nothing.kz](../corpus/functions/top-level-lambda-reserves-nothing.kz)
```kurz
int Twice(int n) => n * 2

f = (int n) => Twice(n)
print(f(4))
```

### F17 (decided, §12) A top-level `return` with a value

A `return` with a value among the top-level statements, `return 2`, ends the program with that value as
its exit code, and the end of the top-level code, and a bare `return` among its statements, end it with
0, whether or not a `return` with a value stands beside them (§12). The value is held to `int` as
anywhere an `int` is required: a narrower integer widens into it, `byte`, `short` and `ushort` (T23); a
wider integer is `narrowing-conversion`, whatever its signedness (T7); a `uint` is `sign-mix` (T23); and
a value of any other type is `type-mismatch` (T1) (§12). Linux takes the low 8 bits of the value, as of
`Environment.Exit`'s (S23), and Windows its 32 bits (§12). *(assumed, §12: the low 8 bits, and a
negative value's bits on Windows)*

No case for a code other than 0: a case that expects output ends with 0.

Case: [functions/top-level-return.kz](../corpus/functions/top-level-return.kz)
```kurz
print("a")
if args.Count == 0 {
    return 0
}
print("b")
```

Case: [functions/top-level-return-end.kz](../corpus/functions/top-level-return-end.kz)
```kurz
print("a")
if args.Count > 0 {
    return 3
}
if args.Count > 1 {
    return
}
print("b")
```

Case: [functions/top-level-return-mismatch.kz](../corpus/functions/top-level-return-mismatch.kz)
```kurz
print("a")
if args.Count == 0 {
    return "stop"
}
```

Case: [functions/top-level-return-narrowing.kz](../corpus/functions/top-level-return-narrowing.kz)
```kurz
long code = 3
if args.Count == 0 {
    return code
}
```

### F18 (decided, §12) `Hint.BlackBox`

`Hint.BlackBox(value)` gives back its argument, a value of any type, `T BlackBox<T>(T value)` with
`T` inferred from the argument, as Rust's `std::hint::black_box` does (§12). An argument with no
type of its own is refused as for any generic function: `Hint.BlackBox([])` is `cannot-infer` (M11,
T27). `Hint` is a name every file sees, so a file's own declaration of it is `redeclared`. Every
program may call it, without `raw`. The optimiser knows nothing of the value the call gives back
and makes the argument before the call, as best effort, the way Rust's does, with no promise of
constant time (§12). *(assumed, §12: `Hint.BlackBox(null)` is `type-mismatch`, as N6 assumes of a
`null` with no nullable type, and a call with another count of arguments than one is
`argument-mismatch`, the id D11 proposes; type arguments are refused with `syntax` (E4), as
`string.Join` refuses them, and a member of `Hint` other than `BlackBox` is `unknown-name` (V10),
as a function `Sha256` lacks is)*

No case for what the optimiser sees: a case sees only the value the call gives back.

Case: [functions/black-box.kz](../corpus/functions/black-box.kz)
```kurz
data Point(int X, int Y)

n = Hint.BlackBox(1000)
print(n + 1)
hay = Hint.BlackBox("a haystack of {n}")
print(hay)
xs = Hint.BlackBox([3, 1, 2])
mut ys = Hint.BlackBox(xs)    // the list the variable holds, which the change of `ys` leaves as it is (M3)
ys.Add(4)
print(xs.Count)
print(ys.Count)
p = Hint.BlackBox(Point(1, 2))
print(p.X + p.Y)
```

Case: [functions/black-box-redeclared.kz](../corpus/functions/black-box-redeclared.kz)
```kurz
// a hint of the program's own, under a name every file sees
data Hint(string Text)

print(1)
```

Case: [functions/black-box-unknown-member.kz](../corpus/functions/black-box-unknown-member.kz)
```kurz
x = Hint.Opaque(1)
print(x)
```

Case: [functions/black-box-type-arguments.kz](../corpus/functions/black-box-type-arguments.kz)
```kurz
x = Hint.BlackBox<int>(1)
print(x)
```

Case: [functions/black-box-two-arguments.kz](../corpus/functions/black-box-two-arguments.kz)
```kurz
x = Hint.BlackBox(1, 2)
print(x)
```

Case: [functions/black-box-empty-list.kz](../corpus/functions/black-box-empty-list.kz)
```kurz
x = Hint.BlackBox([])
print(x)
```

Case: [functions/black-box-null.kz](../corpus/functions/black-box-null.kz)
```kurz
x = Hint.BlackBox(null)
print(x)
```

### F19 (decided, §12) `pure`

`pure` before a function type, `pure (int) => int`, says that the code of the function reaches nothing outside of it: no
file, no network, no other program, no environment, no `print` and no log, no clock and no random number, no message to
an actor and no wait, no change of a variable outside, and no `raw`. To calculate, to make lists, to call functions that
do none of this and to crash is allowed (§12). A lambda that stands where such a type is wanted is held to it with
everything it calls, and one that reaches outside is a compile error that names the calls on the way (§12). `pure` before
a function, `pure int Area(int a, int b)`, is a promise, and then the error stands in that function (§12). A function
held in a variable is refused where its type does not say `pure` (§12): `Both(f)` with an `(int) => int` is
`type-mismatch` (T1), and a call of a function value from outside in code that has to be `pure` is `not-pure`, one that
the code wrote itself being looked into *(assumed, §12)*. The error `not-pure` stands at the line of the lambda's or the
function's own code that leads outside *(assumed, §12)*.

What stands outside is told by where an instance comes from. The code may change an instance that it made itself, and
one that it was handed as a parameter or reaches through one, so that a caller who hands an instance to a `pure`
function lets it change that instance; where the compiler cannot tell where an instance comes from, it counts as one
from outside (§12).

Code that is `pure` may call a function that takes a function, `ys.SortBy(...)` on a list of its own or a program's own `Apply(f, x)`: what is
passed is looked into where it is passed (§12), so a lambda that the `pure` code writes there is held to the word as the rest of the code is,
and a function value from outside is refused where its type does not say `pure`: the call is `not-pure`. A parameter of a function type
without the word is no value from outside for the function that calls it, as the caller's code is looked into with what it passes.

`vouch pure` before a function, `pub vouch pure Row? Get(int id)`, says that it is `pure` where the compiler cannot see it: its own code is held to nothing, and a package that writes it
needs the grant `allow raw` (R7), since nobody checks the promise (§12). A false one is not found: the code that relies on it runs where it must not, a block of a store twice. *(assumed,
§12: a method with these words counts as one that changes what it is called on and all that this reaches, one that only reads among them, so that `pure` code calls it on what it was
handed, and neither on what stands outside nor on an instance that it made around an actor from there; a function value that it is handed is looked into where it is passed, and an instance
that it is handed is changed where its own code changes it, as with any function; a method that overrides it is held to `pure`, unless it says `vouch pure` itself; and without the grant
the declaration is `raw-not-allowed`. `vouch` is this word right before such a `pure` alone; before a call that waits it is U58's)*

*(assumed, §12, each of what follows: but for a `Regex` from outside, an actor behind an interface, `spawn`, `every`,
`cached`, a method that overrides a `pure` one, the word before another declaration, a `pure` function that goes where one
without the word is wanted and a function value that leaves the code)* A `pure (int) =>
int` goes where an `(int) => int` is wanted, and never the other way round. It stays a function that can change what it is
handed: after `(Total) => void plain = grow`, a call `plain(total)` with a `total` from outside is `not-pure`, as
`grow(total)` is, and so is handing both to a function that calls the one with the other. A lambda takes the word from the
place where it stands and never writes it.

The code may read an instance that stands outside, which a variable it captured holds,
and a change of one is `not-pure`; a `Regex` from outside is free to match, though it keeps what it compiled. A variable that the lambda reads is a
copy (F15), `args` as any other, and a function value that the code wrote itself is looked into, one that leaves the code,
as its result or in an instance, as one that anybody calls with anything, so that a change of what it is handed is
`not-pure`, unless the type that it leaves with says `pure` as well: a function of the type `pure (int) => pure (Total) => int`
can give one that changes the `Total`, and the call of that one is held to what it hands over. A `static` field holds
an immutable value alone (K18) and can be read where that value is made without reaching outside.

The code is read whole, with each side of a condition. A call through an interface or of a `virtual` method counts as a
call of each method of the program that can stand for it, and one that an actor implements as a message. What the
language runs without a call written there counts too: the `Text()` of a value in a hole (A5), a constructor, a default, a
`requires` and an `ensures`. `spawn`, `send`, `attempt`, `parallel`, `within`, `retry`, `every` and `cached` are refused,
since a wait, a message, a clock or what another call left is in each, and so are all of `Environment` and `raw` code, in
which alone a function of a C library is called (R16). The library is known by what its calls do, not by the raw memory
it is written with. A method that overrides a `pure` one is held to the word as well, unless it says `vouch pure` itself.

`pure` is a word before a function type and before a function alone, and a name everywhere else (L18); before a variable,
a field, a constructor or a type it is `syntax` (E4).

Case: [functions/pure.kz](../corpus/functions/pure.kz)
```kurz
int Both(pure (int) => int f) => f(1) + f(2)

class Total {
    mut int count = 0

    pub void Add(int more) {
        count = count + more
    }

    pub int Count => count
}

int Square(int x) => x * x

int Apply((int) => int f, int x) => f(x)

void Change(pure (Total) => void f) {
    t = Total()
    f(t)
    print(t.Count)
}

n = 3
print(Both(x => x * 2))
// a list and an instance that the lambda makes are its own
print(Both(x => {
    mut xs = [x, 2]
    xs.Add(4)
    mine = Total()
    for i in xs {
        mine.Add(i)
    }
    return mine.Count
}))
// a variable it reads is a copy, and a function that takes a function is looked into with the lambda that is written there
print(Both(x => Apply(i => Square(i) + n, x) + x / 3) + 1)
// what it was handed it can change
Change(t => {
    t.Add(4)
    t.Add(5)
})
total = Total()
total.Add(2)
print(Both(x => total.Count + x))
// the function that it gives can change what that one is handed, since the type of what it gives says `pure` too
pure (int) => pure (Total) => int adding = (int i) => (Total t) => {
    t.Add(i)
    return t.Count
}
print(Both(x => adding(x)(Total())))
```

Case: [functions/pure-word.kz](../corpus/functions/pure-word.kz)
```kurz
pure int Area(int a, int b) => a * b

data Box(int Side) {
    pub pure int Size() => Area(Side, Side)
}

int Of(pure (Box) => int f, Box b) => f(b)

print(Area(3, 4))
// a name everywhere else
pure = 5
print(pure)
print(Of(b => b.Size(), Box(3)))
```

Case: [functions/pure-is-a-function.kz](../corpus/functions/pure-is-a-function.kz)
```kurz
int Apply((int) => int f, int x) => f(x)

int Ten(pure (int) => int f) => Apply(f, 10)

print(Ten(x => x + 1))
```

Case: [functions/pure-prints.kz](../corpus/functions/pure-prints.kz)
```kurz
void Twice(pure () => void f) {
    f()
    f()
}

void Greets() {
    print("hi")
}

Twice(() => {
    Greets()
})
```

Case: [functions/pure-changes-outside.kz](../corpus/functions/pure-changes-outside.kz)
```kurz
class Total {
    mut int count = 0

    pub void Add(int n) {
        count = count + n
    }
}

void Twice(pure () => void f) {
    f()
    f()
}

total = Total()
Twice(() => {
    total.Add(1)
})
```

Case: [functions/pure-clock.kz](../corpus/functions/pure-clock.kz)
```kurz
int Both(pure (int) => int f) => f(1) + f(2)

int Late(int n) {
    start = instant.Now
    return start.Elapsed > 1s ? n : 0
}

// the lambda is read whole, with the side that neither call takes
print(Both(x => x > 2 ? Late(x) : x))
```

Case: [functions/pure-message.kz](../corpus/functions/pure-message.kz)
```kurz
actor Counter {
    mut int n = 0

    pub int Next() {
        n = n + 1
        return n
    }
}

int Both(pure (int) => int f) => f(1) + f(2)

c = spawn Counter()
print(Both(x => c.Next() + x))
```

Case: [functions/pure-interface.kz](../corpus/functions/pure-interface.kz)
```kurz
interface Priced {
    int Price(int n)
}

class Plain : Priced {
    pub int Price(int n) => n * 2
}

class Loud : Priced {
    pub int Price(int n) {
        print("asked")
        return n
    }
}

int Both(pure (int) => int f) => f(1) + f(2)

print(Loud().Price(1))
Priced p = Plain()
// any class of the program that is a `Priced` can stand for it
print(Both(x => {
    return p.Price(x)
}))
```

Case: [functions/pure-text.kz](../corpus/functions/pure-text.kz)
```kurz
class Loud(int N) {
    pub string Text() {
        print("asked")
        return "{N}"
    }
}

int Both(pure (int) => int f) => f(1) + f(2)

// a hole runs the `Text()` of its value
print(Both(x => {
    s = "{Loud(x)}"
    return s.Bytes.Count
}))
```

Case: [functions/pure-promise.kz](../corpus/functions/pure-promise.kz)
```kurz
int Logged(int n) {
    print("{n}")
    return n
}

pure int Area(int a, int b) {
    return Logged(a) * b
}

print(Area(2, 3))
```

Case: [functions/pure-type.kz](../corpus/functions/pure-type.kz)
```kurz
int Both(pure (int) => int f) => f(1) + f(2)

// the type of a variable's function says nothing of what it reaches
more = (int x) => x + 1
print(Both(more))
```

Case: [functions/pure-plain-type.kz](../corpus/functions/pure-plain-type.kz)
```kurz
class Total {
    mut int count = 0

    pub void Add(int n) {
        count = count + n
    }
}

void Twice(pure () => void f) {
    f()
    f()
}

total = Total()
Twice(() => {
    pure (Total) => void grow = t => t.Add(1)
    (Total) => void plain = grow
    plain(total)
})
```

Case: [functions/pure-vouched.kz](../corpus/functions/pure-vouched.kz)
```kurz
actor Kept {
    mut int n = 0

    pub int Next(int more) {
        print("asked")
        n = n + more
        return n
    }
}

// it asks another actor, which nobody looks into, and the package promises that the answer is all a caller needs to know
class Tally(Kept In) {
    pub vouch pure int Next(int more) => In.Next(more)
}

void Write(Tally to, pure (Tally) => int f) {
    print(f(to))
}

tally = Tally(spawn Kept())
Write(tally, t => t.Next(3))
Write(tally, t => t.Next(4))
```

Case: [functions/pure-vouched-outside.kz](../corpus/functions/pure-vouched-outside.kz)
```kurz
actor Kept {
    mut int n = 0

    pub int Next(int more) {
        n = n + more
        return n
    }
}

class Tally(Kept In) {
    pub vouch pure int Next(int more) => In.Next(more)
}

void Write(Tally to, pure (Tally) => int f) {
    print(f(to))
}

tally = Tally(spawn Kept())
other = Tally(spawn Kept())
Write(tally, t => t.Next(3))
// the promise covers what the lambda was handed, and a call on what stands outside counts as a change there
Write(tally, t => other.Next(4))
```

Case: [functions/pure-vouched-grant.kz](../corpus/functions/pure-vouched-grant.kz)
```kurz
vouch pure int Twice(int n) => n * 2

print(Twice(3))
```

Case: [functions/pure-variable.kz](../corpus/functions/pure-variable.kz)
```kurz
pure int x = 3
print(x)
```

### F20 (decided, §8) A function declared in a block

A function declared inside a block, `int Twice(int n) => n * 2` in the body of `Total`, belongs to that block, as C#'s `static` local function and
Rust's inner `fn` do. The whole block sees it, the lines before its declaration among them (F6), it calls itself, and outside the block its name is
`unknown-name` (V10). It reads functions, types and constants, and no variable around it: what it needs comes through its parameters, and a lambda
is there for reading the variables around it (F11). A read of such a variable is `unknown-name` at the read, as F16 has it for a top-level
function, and a declaration of such a name inside the function, an assignment or a parameter among them, is `redeclared` (V9) (§8, against a
function that reads the variables around it as a C# local function does, and against no function in a block at all; the cost is a longer list of
parameters). A type stands outside of blocks, as in C#: a type, an `impl` block or a `use` inside a block is `syntax`, with a text that says where
one stands (the id and the two forms beside a type *(assumed)*).

It reads the type parameters of the code around it, as C#'s local function does: the `T` of `F<T>`, a constant `N` (T35) and the `T` of a class or
a `data` type. A call of it, which stands in that code or in the function itself, gives it those of the code it stands in (§8, against Rust's
E0401, where such a function needs a type parameter of its own with another name; the cost is that programs depend on it from then on, so that it
cannot be taken back). A call writes type arguments for the function's own type parameters alone, and none for those around it *(assumed)*.

What the record leaves to a reading, *(assumed, §8, the pass)*:

- It stands in every block: of a function, a method, a lambda, a `test`, an `if`, a loop, an arm of a `match`, a statement of a
  `parallel` block (Z1), a block of its own (C13), and of another such function. At the outermost level of a file it is a top-level function (F5).
- A variable around it reserves its name inside the function whether the variable is declared before the function or after it. The
  read that is `unknown-name` counts as one, so that no `unused-variable` (V5) stands beside it.
- A parameter may have the name of a top-level variable, as that of any function may (F16, issue K1400), unless the function stands in the top-level
  code, where that variable is one around it *(assumed)*.
- Two of one block may share a name where their parameters differ (F12), where C# takes no overloads of local functions, and are
  `duplicate-function` where they do not.
- Its own name hides none: a type, a variable or a function of another place that the block sees, whatever that function's parameters are,
  makes it `redeclared`.
- It takes the modifier `pure` (F19), parameters with `mut`, `move` and default values, type parameters of its own (T19), several result
  types and the clauses of a contract, as a top-level function does. A type parameter of its own with the name of one around it is
  `redeclared`. `pub`, `extern`, `vouch`, `static`, `naked` (R12) and the modifiers of a method have no meaning before it and are `syntax`.
- In a method it names the `static` members of its type alone, as a `static` method does; a field or a method of the instance, and
  `this`, are `static-mismatch` (K19). In a method of an actor the same holds for the actor's fields.
- It is no value (F11), and `x => Twice(x)` is one.
- One that nothing calls gets no warning, as a top-level function gets none.
- A trace (U22) names it behind the function around it, `Total.Twice`, in a method `Counter.Up.By` and in the top-level code `main.Twice`.
- In the template of a keyword it is a name of the template's own (J7): each use has a function of its own, and `--coverage` (Y26) counts
  them as one behind the keyword's word, `gives.Of`, as it counts the template at its lines.
- One that a `test` holds is code of the test, which `--coverage` counts nowhere (Y26) and `--mutate` leaves as it is (Y21), as it leaves one of
  the top-level code. A sample in a comment of documentation before one (Y19) is a test named as a trace names the function, and it sees
  the function no more than the rest of the file does.

Case: [functions/local-function.kz](../corpus/functions/local-function.kz)
```kurz
int Total(List<int> of) {
    int Twice(int n) => n * 2

    mut sum = 0
    for n in of {
        sum = sum + Twice(n)
    }
    return sum
}

string Both() {
    string Show(int n) => "int {n}"
    string Show(string s) => "string {s}"
    return "{Show(1)}, {Show("a")}"
}

print(Total([1, 2, 3]))
if true {
    // the whole block sees it, and it calls itself
    print(Factorial(5))

    int Factorial(int n) => n < 2 ? 1 : n * Factorial(n - 1)
}
print(Both())
```

Case: [functions/local-function-scope.kz](../corpus/functions/local-function-scope.kz)
```kurz
void Run() {
    if true {
        int Twice(int n) => n * 2
        print(Twice(1))
    }
    print(Twice(2))
}

Run()
```

Case: [functions/local-function-reads.kz](../corpus/functions/local-function-reads.kz)
```kurz
int Next(int n) {
    int More() => n + 1
    return More()
}

print(Next(1))
```

Case: [functions/local-function-redeclares.kz](../corpus/functions/local-function-redeclares.kz)
```kurz
int Next(int n) {
    int More(int step) {
        n = step + 1
        return n
    }
    return More(n)
}

print(Next(1))
```

Case: [functions/local-function-name.kz](../corpus/functions/local-function-name.kz)
```kurz
int Twice(int n) => n * 2

int Run() {
    int Twice() => 2
    return Twice()
}

print(Run())
```

Case: [functions/local-function-method.kz](../corpus/functions/local-function-method.kz)
```kurz
class Counter(mut int Count) {
    static int Step() => 3

    pub int Up() {
        int By(int from) => from + Step()

        Count = By(Count)
        return Count
    }
}

print(Counter(11).Up())
```

Case: [functions/local-function-instance.kz](../corpus/functions/local-function-instance.kz)
```kurz
class Counter(mut int Count) {
    pub int Up() {
        int More() => Count + 1

        Count = More()
        return Count
    }
}

print(Counter(11).Up())
```

Case: [functions/local-function-type.kz](../corpus/functions/local-function-type.kz)
```kurz
int Run() {
    data Pair(int A, int B)
    return 1
}

print(Run())
```

Case: [functions/local-function-pub.kz](../corpus/functions/local-function-pub.kz)
```kurz
int Run() {
    pub int More(int n) => n + 1
    return More(1)
}

print(Run())
```

Case: [functions/local-function-type-parameter.kz](../corpus/functions/local-function-type-parameter.kz)
```kurz
T Largest<T>(List<T> of, T least, (T, T) => bool above) {
    T Pick(T a, T b, bool first) => first ? a : b
    U Other<U>(U one, T two) => one

    mut top = least
    for x in of {
        top = Pick(x, top, above(x, top))
    }
    return Other(top, least)
}

data Pair<A, B>(A One, B Two) {
    pub Pair<B, A> Turned() {
        Pair<B, A> Of(B b, A a) => Pair(b, a)
        return Of(Two, One)
    }
}

print(Largest([3, 9, 4], 0, (a, b) => a > b))
print(Largest(["b", "abc"], "", (a, b) => a.Bytes.Count > b.Bytes.Count))
print(Pair(1, "a").Turned())
```
