# 4. Null

### N1 (decided, §4) `T?`

`null` exists. `T?` is short for `T | null`: a value of that type is a `T` or `null`. Every type has
its nullable form, a union's and a function type's among them: `(int | string)?` is `int | string |
null`, and `((int) => int)?` holds a function value or `null`, as Rust's `Option` takes every type and
a C# delegate is nullable (§4). `void` and a pointer, which takes `null` itself (R10), have no nullable
form, and a build says `not supported` to both *(assumed, §4: the two, a reading)*.

A union keeps a nullable first case whole: `User? | IoError` has two cases, a `User?`, its success (O1), and an `IoError`, as Rust's
`Result<Option<User>, IoError>` nests one in the other, in generic code too, where a `T | E` with an `int?` for `T` is an `int? | E` (§4,
against the flat cases `User | null | IoError`). The first case alone can be nullable: `User | IoError?` is the compile error
`nullable-case`, `int | (User? | IoError)`, whose later case holds one, is too, and `(User | IoError)?`, whose `null` stands beside both
cases, is another type *(assumed, §4: the id, and the case that holds one)*. A `match` over a `User? | IoError` reaches into the success,
whose arms are `User u` and `null`, and one arm `User? u` takes both, `unreachable-arm` after arms that took each (C4); `else v` after an
arm of `IoError` holds the `User?` (C9). A `User`, a `null`, a `User?` and a `User | IoError` each stand where a `User? | IoError` is
required (D9), and a case the success holds, `User? | User`, is listed once, so that `(User? | IoError)?`, whose `null` the success holds,
is that union itself, as a `T?` of an `int?` is an `int?`. A type argument that makes a case after the first nullable, `IoError | T` with an
`int?` for `T`, is `not supported` *(assumed, §4: the readings of this paragraph from "A `match`" on)*.

An arm of a `match` may name `null`, which matches the `null` of a `T?` value, as C#'s `case null` and Rust's `None =>`
do (C9; §4), and a `match` over a `T?` covers `null` by that arm or by `else` (O8). An arm that no `null` reaches, one
of a type, one of a literal, or an `else` after the `null` arm, knows the variable or the path of fields the `match`
tests not null, as C#'s analysis reads a pattern (N3). *(assumed, §4: the coverage of `null` by the arm or by `else`,
and the arm no `null` reaches knowing the subject not null)* A
`null` arm over a subject whose type has no `null` and is no number type, a `string` or a union without `null`, builds
as an arm no value reaches, with no diagnostic, and covers nothing, as C# compiles `case null` on a `string` (§4,
against `type-mismatch`, as Rust refuses `None =>` on an `i32`, and against `unreachable-arm`), and so
after an arm that covers the subject's type, `string t` over a `string`, where C4's `unreachable-arm` for an arm after
the arm of its type does not reach it, since `null` is no `string` *(assumed, §4, §5: C4 read for the
arm)*. Over a subject of a type parameter, which a nullable type can fill (N11), N6 makes it
`type-mismatch`, as `null` where a `T` is required is, while §14 holds whether it builds: as C# builds `case null` on a
`T` without a constraint, or `type-mismatch`. Whether it builds over a number type, an `int`, whose `case null` C#
refuses (CS0037), stands open (§14), since C# and Rust's `i32` point two ways there:
it builds as over a `string`, an arm no value reaches, or it is refused, as C# refuses it. An arm after `else`,
a `null` arm among them, is `syntax` (C9). A second `null` arm is `unreachable-arm`, as a second arm of one literal is
(C4), over a `T?` and over a subject with no `null` alike. *(assumed, §4: the second `null` arm)*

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

Case: [null/nullable-success-generic.kz](../corpus/null/nullable-success-generic.kz)
```kurz
// `T | Fault` with an `int?` for `T` is an `int? | Fault`, and a `T? | Fault` gives its caller a `T?`
data Fault(string Why)

T | Fault Checked<T>(T value, bool ok) {
    if ok {
        return value
    }
    return Fault("no")
}

T? | Fault First<T>(List<T> items, bool ok) {
    if !ok {
        return Fault("no items")
    }
    return items.Count == 0 ? null : items[0]
}

void Show(int? | Fault x) {
    match x {
        int n => print(n)
        null => print("null")
        Fault f => print(f.Why)
    }
}

int? seven = 7
int? none = null
Show(Checked(seven, true))
Show(Checked(none, true))
Show(Checked(seven, false))
Show(First([4, 5], true))
List<string> empty = []
name = First(empty, true) else {
    Fault f => f.Why
}
print(name ?? "none")
Show(First([4, 5], false))
```

Case: [null/nullable-case-after-first.kz](../corpus/null/nullable-case-after-first.kz)
```kurz
// the first case of a union, its success, is the one that can be nullable: `User? | Fault`, or `(User | Fault)?` for a `null` beside both
data User(string Name)
data Fault(string Why)

User | Fault? Find(int id) => User("Ada")

print(Find(1))
```

Case: [null/coalesce.kz](../corpus/null/coalesce.kz)
```kurz
string? Email(int id) {
    if id == 1 {
        return "a@example.com"
    }
    return null
}

print(Email(1) ?? "none")
print(Email(2) ?? "none")
```

Case: [null/match-null-arm.kz](../corpus/null/match-null-arm.kz)
```kurz
string? Email(int id) {
    if id == 1 {
        return "a@example.com"
    }
    return null
}

void Show(int id) {
    match Email(id) {
        null => print("none")
        string s => print(s.Bytes.Count)
    }
}

Show(1)
Show(2)
```

Case: [null/match-null-arm-not-nullable.kz](../corpus/null/match-null-arm-not-nullable.kz)
```kurz
void Show(string s) {
    match s {
        null => print("none")
        string t => print(t.Bytes.Count)
    }
}

Show("ab")
Show("abc")
```

Case: [null/match-null-arm-twice.kz](../corpus/null/match-null-arm-twice.kz)
```kurz
void Show(string s) {
    match s {
        null => print("none")
        null => print("again")
        string t => print(t.Bytes.Count)
    }
}

Show("ab")
```

Case: [null/nullable-union.kz](../corpus/null/nullable-union.kz)
```kurz
// `(int | string)?` is `int | string | null` (N1): a `match` takes its `null` in an arm, and a test leaves the union, whose `match`
// needs no `null` arm (N3)
(int | string)? Find(int id) {
    if id == 1 {
        return 7
    }
    if id == 2 {
        return "text"
    }
    return null
}

void Show(int id) {
    match Find(id) {
        null => print("none")
        int n => print(n)
        string s => print(s)
    }
}

Show(1)
Show(2)
Show(3)
x = Find(1)
if x != null {
    match x {
        int n => print(n + 1)
        string s => print(s)
    }
}
print(Find(3) == null)
print(Find(2) == null)
```

Case: [null/nullable-function.kz](../corpus/null/nullable-function.kz)
```kurz
// `((int) => int)?` holds a function value or `null` (N1): a call after a test (N3), and `??` with a lambda for its `null` (N4)
((int) => int)? Pick(bool twice) {
    if twice {
        return x => x * 2
    }
    return null
}

f = Pick(true)
if f != null {
    print(f(4))
}
print(Pick(false) == null)
g = Pick(false) ?? (x => x + 1)
print(g(4))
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

Case: [types/conditional-null.kz](../corpus/types/conditional-null.kz)
```kurz
// `null` after the `:`, beside a side of a type, is that type's `null`
n = 7
found = n > 5 ? n : null
print(found ?? -1)
missing = n > 10 ? n : null
print(missing ?? -1)
```

Case: [types/conditional-null-first.kz](../corpus/types/conditional-null-first.kz)
```kurz
// `null` after the `?`, beside a side of a type, is that type's `null`
n = 7
first = n > 5 ? null : n
print(first ?? -1)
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

### N2 (decided, §4) No use without a check

Using a value of type `T?` where a `T` is needed, or reaching a member through it, without a check
is the compile error `nullable-unchecked`. The error writes a second line below it, indented by
two spaces, ``help: check it with `!= null`, or give a value for null with `??` `` (§4); the
record marks the two spaces as *(assumed)*. A case pins an error's id and line (E2), so the second
line has no case here.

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

Case: [values/path-past-entry.kz](../corpus/values/path-past-entry.kz)
```kurz
data Point(int X, int Y)

mut named = Map<string, Point>()
named["a"] = Point(1, 2)
named["a"].X = 7
print(named)
```

Case: [null/unchecked.kz](../corpus/null/unchecked.kz)
```kurz
string? Email(int id) {
    if id == 1 {
        return "a@example.com"
    }
    return null
}

email = Email(1)
print(email.Bytes.Count)
```

Case: [null/nullable-function-unchecked.kz](../corpus/null/nullable-function-unchecked.kz)
```kurz
// a call of a nullable function value without a check uses it where a function value is needed (N2)
((int) => int)? Pick(bool twice) {
    if twice {
        return x => x * 2
    }
    return null
}

f = Pick(true)
print(f(4))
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

Case: [keywords/cached-known-after.kz](../corpus/keywords/cached-known-after.kz)
```kurz
class Name(string Text)

cache lengths<int, int> for 5min

Name? Found(int n) => n > 5 ? null : Name("a")

// a hit runs no body, so what a check in the body shows says nothing after the use
int Length(int n) {
    got = Found(n)
    length = cached lengths[1] {
        if got == null {
            throw "none"
        }
        got.Text.Bytes.Count
    }
    return length + got.Text.Bytes.Count
}

print(Length(1))
print(Length(9))
```

Case: [hashing/secret-nullable-operand.kz](../corpus/hashing/secret-nullable-operand.kz)
```kurz
int? Given(bool some) => some ? 3 : null

hidden = Secret(4)
n = Given(true)
// an operator that takes a secret and a plain value asks for the check of the nullable one, on either side
print((hidden +% n).Declassify())
```

### N3 (decided, §4) What a check is

What counts as a check follows the flow of the code, as the nullable analysis of C# does: what
that analysis proves about a variable holds here, with the one difference this chapter states
(N9). The record marks the version as *(assumed)*: C# 12. The list that follows shows the forms
the corpus covers; it is not the rule, and a form C# narrows that it leaves out, such as the block
of `if name != null && other { }` or the code after `if name != null { } else { return }`,
narrows here too. A variable of the type
`T?` is known not null, and stands where a `T` is needed (N4 and N5 say how `??`, `?.` and `?[`
read it):

- in the block of `if name != null { }`, and in the `else` block of `if name == null { }`;
- after an `if name == null { }` whose block always leaves, for the rest of the block that holds
  the `if`;
- in the body of `while name != null { }`;
- on the right of `name != null && ...` and of `name == null || ...`;
- in the block of `if name == value { }` and of `if value == name { }`, where the type of `value`
  is not nullable or `value` is a variable or a path known not null at that point, and in the
  `else` block of `if name != value { }` and of `if value != name { }` (N10);
- after an assignment of a value whose type is not nullable (N7).

A `mut` call on a path of fields through a variable, a field or a `mut` parameter known not null, `if cfg != null { cfg.Items.Add(1) }`, changes the field's place: the value without its `null`, written where it
stands, and through a class instance the instance's field, as the same call after `?.` does (N5; §4: the build of both forms, and the place) *(the record marks the readings as assumed)*. A
field assigned through such a path, `cfg.Items = [2]`, an item or an entry written into one, `cfg.Items[0] = 3`, and such a path through `data` values alone passed as `mut`, `Grow(mut cfg.Items)`, reach the same
place (through an instance the argument is `not supported`, "a path through a class instance passed as `mut`", M7), the value of an assignment first and then the path (M4), so that a call in the value that can set a
step to `null` makes the write `nullable-unchecked` (N9). Through a `weak` reference known not null, `if pet.Keeper != null { pet.Keeper.Count = 5 }`, a field is assigned, an item or an entry written and a `mut`
method called in the instance it names (R3). Such a write ends what the test showed, as each assignment ends it for a path with a `weak` reference (N9): more than one takes a strong variable, `keeper = pet.Keeper`,
and a call in the value, a constructor among them, runs on a line before the test *(the record marks these as assumed, issues K639 and K1311)*.

`!` turns a test around, and a test of `a?.b != null` shows that `a` is not null either. A block always leaves
when its end cannot be reached, as C# decides reachability: it ends in `return` or `throw`, in `break` or
`continue` inside a loop, in an `if` with `else` or a `match` whose every arm leaves, or in a `while true` with no
`break` of its own that can be reached, as C#'s `while (true)`, or in one of the forms of a constant condition
below; a `break` or a `continue` after a statement whose end cannot be reached is never reached, as in C#. The
record marks that definition as *(assumed)*. A condition whose value is a constant is read as that value, in an
`if` as in a `while`, as C# reads it (§4): the `then` of `if false` and the `else` of `if true` are never reached,
nor the end of an `if true` whose block leaves, nor the body of `while false`, and a `while` whose condition is
the constant `true`, `while (true)`, `while !false` or `while 1 == 1` among them, ends only through a `break` of
its own that can be reached. *(assumed, §4: the constants are the ones the checker folds, the ones a default takes
(F12), and in a copy of a function a `const` type parameter, the constant its call gave (T35), so that its
condition is read per copy; a named constant, which C# also reads, Kurz does not have.)* A branch that is never
reached adds nothing to what holds after it. *(assumed, §4: a `break` or a `continue` that is never reached, after
a statement whose end cannot be reached or in a branch that is never reached, adds nothing to what holds after its
loop or at its loop's head.)* A branch that is never reached is checked as any other code, with what held before
the statement, as Rust checks code it never reaches, so that a use of a nullable value there is
`nullable-unchecked`, where C# reports nothing (§4). Where the analysis proves nothing, the variable is nullable,
and N2 applies.

A path of fields such as `u.Email` is narrowed as a variable is. An index (`map[key]`) and the
result of a call are not, as in C#: they take `??` (N4), `?.` (N5) or a variable of their own.
A path that a call or an assignment can change behind the function's back is narrowed for a
shorter stretch (N9). Inside a lambda, what was known about a variable, or about a path through
`data` values, where the lambda was made holds, because the lambda takes the value the variable
has there (F15). What was known about a path N9 covers does not hold inside a lambda: the lambda
takes the reference, not the field, and the field can be null when the lambda runs. *(the record
marks the last sentence as assumed)*

Case: [null/capital-in-a-condition.kz](../corpus/null/capital-in-a-condition.kz)
```kurz
enum Mode { Slow, Fast }

data Box(string Text = "", Mode Way = Mode.Slow)

string? Read(string s) => s.Bytes.Count > 0 ? s : null

// a parameter with a capital is a variable, and a condition on its field one on a value the run finds
int Has(Box Its) {
    mut n = 0
    if Its.Text != "" {
        added = Read(Its.Text)
        if added == null {
            return 1
        }

        n = added.Bytes.Count
    }

    return n
}

class Reader(Box Options, bool On) {
    // so is a field, alone or before a `.`, compared with a value of an `enum` too
    pub int Length(string? given) {
        if Options.Way == Mode.Fast {
            if given == null {
                return 4
            }
        } else if On {
            if given == null {
                return 5
            }
        } else {
            return 0
        }

        return given.Bytes.Count
    }
}

print(Has(Box("abc")))
print(Has(Box()))
print(Reader(Box("a", Mode.Fast), false).Length(null))
print(Reader(Box("a"), true).Length(null))
print(Reader(Box("a"), true).Length("ab"))
```

Case: [null/checked.kz](../corpus/null/checked.kz)
```kurz
string? Email(int id) {
    if id == 1 {
        return "a@example.com"
    }
    return null
}

email = Email(1)
if email != null {
    print(email.Bytes.Count)
}
```

Case: [null/else-narrows.kz](../corpus/null/else-narrows.kz)
```kurz
string? Email(int id) {
    if id == 1 {
        return "a@example.com"
    }
    return null
}

void Show(int id) {
    email = Email(id)
    if email == null {
        print("none")
    } else {
        print(email.Bytes.Count)
    }
}

Show(1)
Show(2)
```

Case: [null/early-return-narrows.kz](../corpus/null/early-return-narrows.kz)
```kurz
string? Email(int id) {
    if id == 1 {
        return "a@example.com"
    }
    return null
}

int Length(int id) {
    email = Email(id)
    if email == null {
        return 0
    }
    return email.Bytes.Count
}

print(Length(1))
print(Length(2))
```

Case: [null/early-continue-narrows.kz](../corpus/null/early-continue-narrows.kz)
```kurz
string? Email(int id) {
    if id == 1 {
        return "a@example.com"
    }
    return null
}

for n in 0..2 {
    email = Email(n)
    if email == null {
        continue
    }
    print(email.Bytes.Count)
}
```

Case: [null/while-narrows.kz](../corpus/null/while-narrows.kz)
```kurz
data Node(int Value, Node? Next)

mut Node? node = Node(1, Node(2, null))
while node != null {
    print(node.Value)
    node = node.Next
}
print("done")
```

Case: [null/condition-narrows.kz](../corpus/null/condition-narrows.kz)
```kurz
string? Email(int id) {
    if id == 1 {
        return "a@example.com"
    }
    return null
}

email = Email(1)
if email != null && email.Bytes.Count > 5 {
    print("long")
}
other = Email(2)
if other == null || other.Bytes.Count == 0 {
    print("empty")
}
```

Case: [null/test-forms.kz](../corpus/null/test-forms.kz)
```kurz
data User(string Name, string? Email)

User? Find(int id) {
    if id == 1 {
        return User("Ann", "a@example.com")
    }
    return null
}

u = Find(1)
if u?.Email != null {
    print(u.Name)
    print(u?.Email.Bytes.Count ?? 0)
}
if !(u == null) {
    print(u.Name)
}
```

Case: [null/path-narrows.kz](../corpus/null/path-narrows.kz)
```kurz
data User(string Name, string? Email)

u = User("Ann", "a@example.com")
if u.Email != null {
    print(u.Email.Bytes.Count)
}
```

Case: [null/narrowing-ends-with-the-block.kz](../corpus/null/narrowing-ends-with-the-block.kz)
```kurz
string? Email(int id) {
    if id == 1 {
        return "a@example.com"
    }
    return null
}

email = Email(1)
if email != null {
    print(email.Bytes.Count)
}
print(email.Bytes.Count)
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

Case: [null/assignment-narrows.kz](../corpus/null/assignment-narrows.kz)
```kurz
string? Email(int id) {
    if id == 1 {
        return "a@example.com"
    }
    return null
}

mut email = Email(2)
email = "b@example.com"
print(email.Bytes.Count)
```

Case: [null/equality-narrows.kz](../corpus/null/equality-narrows.kz)
```kurz
string? Email(int id) {
    if id == 1 {
        return "a@example.com"
    }
    return null
}

email = Email(1)
if email == "a@example.com" {
    print(email.Bytes.Count)
}
if "a@example.com" == email {
    print(email.Bytes.Count)
}
other = Email(1)
if other != null {
    if email == other {
        print(email.Bytes.Count)
    }
}
```

Case: [memory/c-function-type-nullable.kz](../corpus/memory/c-function-type-nullable.kz)
```kurz
// the nullable form of a C function type holds `null` where C may give none (R17), and a call through
// it is read where a test knows it not null, as any nullable value is (N3)
extern "C" long Twice(long x) {
    return x * 2
}

(extern "C" (long) => long)? none = null
print(none == null)
(extern "C" (long) => long)? f = Twice
raw {
    if f != null {
        print(f(4))
    }
}
```

Case: [null/nullable-union.kz](../corpus/null/nullable-union.kz)

Case: [null/nullable-function.kz](../corpus/null/nullable-function.kz)

Case: [null/checked-function-field.kz](../corpus/null/checked-function-field.kz)
```kurz
// a nullable field of a class that holds a function is called through an instance where a test has shown it is not null (N3): it is
// not `mut`, so that nothing can change it between the test and the call (N9)
class Timer((() => int)? OnEnd)

void End(Timer t) {
    if t.OnEnd != null {
        print(t.OnEnd())
    } else {
        print("none")
    }
}

End(Timer(() => 5))
End(Timer(null))
```

Case: [values/map-function-value.kz](../corpus/values/map-function-value.kz)

Case: [null/constant-false-adds-nothing.kz](../corpus/null/constant-false-adds-nothing.kz)
```kurz
// the `then` of `if false` is never reached, so the `null` it assigns adds nothing to what holds after it, and `s` stays not null
mut string? s = "a"
if false {
    s = null
}

print(s.Bytes.Count)
```

Case: [null/unreached-continue-adds-nothing.kz](../corpus/null/unreached-continue-adds-nothing.kz)
```kurz
// the `continue` after the `return` is never reached, so the `null` it saw adds nothing at the loop's head, and `s` stays not
// null after the loop
int Length(int stop) {
    mut string? s = "abc"
    mut n = 0
    while n < 3 {
        n = n + 1
        if n == stop {
            s = null
            return 0
            continue
        }
    }

    return s.Bytes.Count
}

print(Length(5))
```

Case: [null/constant-false-branch-checked.kz](../corpus/null/constant-false-branch-checked.kz)
```kurz
// the `then` of `if false` is never reached, and it is checked as any other code, with what held before the `if`, so the use
// of the nullable `email` there is `nullable-unchecked`
string? Email(int id) {
    if id == 1 {
        return "a@example.com"
    }
    return null
}

email = Email(2)
if false {
    print(email.Bytes.Count)
}
```

Case: [null/mut-path-through-nullable-narrowed.kz](../corpus/null/mut-path-through-nullable-narrowed.kz)
```kurz
// a `mut` call on a path of fields through a nullable value changes the field's place where a test's branch knows the value not
// null, through a nullable variable, a nullable field and a nullable `mut` parameter; each output is read in a branch of its own
// that knows the value not null; `before`, a copy of `kept` taken before the call, is the control of a place the call does not
// write, and keeps what it held, as every copy does (M3)
data Config(List<int> Items)
data Box(Config? Cfg)

Config? Find(int id) {
    if id == 1 {
        return Config([1])
    }
    return null
}

void Grow(mut Config? c) {
    if c != null {
        c.Items.Add(2)
    }
}

mut cfg = Find(1)
if cfg != null {
    cfg.Items.Add(2)
}
if cfg != null {
    print(cfg.Items)
}

mut kept = Find(1)
before = kept
if kept != null {
    kept.Items.Add(2)
}
if before != null {
    print(before.Items)
}
if kept != null {
    print(kept.Items)
}

mut b = Box(Find(1))
if b.Cfg != null {
    b.Cfg.Items.Add(2)
}
if b.Cfg != null {
    print(b.Cfg.Items)
}

mut p = Find(1)
Grow(mut p)
if p != null {
    print(p.Items)
}
```

Case: [null/mut-path-through-nullable-instance-narrowed.kz](../corpus/null/mut-path-through-nullable-instance-narrowed.kz)
```kurz
// a `mut` call on a `mut` field of an instance held by a nullable variable or field changes the instance's field where a test's
// branch knows it not null, in a method through a field named alone and through `this`; the variable that holds the reference
// need not be `mut`, as for an instance that is not nullable; each output is read in a branch of its own that knows the value
// not null
class Box {
    pub mut List<int> Items = [1]
}

class Shelf {
    pub mut Box? B = null

    pub void Fill() {
        if B != null {
            B.Items.Add(2)
        }
        if this.B != null {
            this.B.Items.Add(3)
        }
    }
}

Box? Find(int id) {
    if id == 1 {
        return Box()
    }
    return null
}

c = Find(1)
if c != null {
    c.Items.Add(2)
}
if c != null {
    print(c.Items)
}

s = Shelf()
s.B = Find(1)
s.Fill()
if s.B != null {
    s.B.Items.Add(4)
}
if s.B != null {
    print(s.B.Items)
}
```

Case: [null/mut-path-through-nullable-narrowed-not-copied.kz](../corpus/null/mut-path-through-nullable-narrowed-not-copied.kz)
```kurz
// a `mut` call on a path of fields through a nullable value, in a branch where a test knows the value not null, writes a list no
// other value holds where it stands, the reading N3 marks as assumed, through a variable and through a field: the test holds no
// count of the list, so `Clear` empties the block the list stands in, and keeps its room (M9), where a list that shared its
// block would let go of it; `true` reads the block's address before and after the call, which `allow: raw` lets the case read
data Config(List<int> Items)
data Box(Config? Cfg)

Config? Find(int id) {
    if id == 1 {
        return Config([1, 2, 3, 4])
    }
    return null
}

mut cfg = Find(1)
if cfg != null {
    raw {
        own = cfg.Items.Pointer
        cfg.Items.Clear()
        print(cfg.Items.Pointer == own)
    }
}
mut b = Box(Find(1))
if b.Cfg != null {
    raw {
        held = b.Cfg.Items.Pointer
        b.Cfg.Items.Clear()
        print(b.Cfg.Items.Pointer == held)
    }
}
if cfg != null {
    print(cfg.Items)
}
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

Case: [null/assign-through-weak.kz](../corpus/null/assign-through-weak.kz)
```kurz
// a field of the instance a `weak` reference names is assigned, an item written and a `mut` method called behind a test that shows
// the reference not null, each behind a test of its own, since each assignment and each call ends what the test showed (N9); a strong
// reference made of it holds the instance for as many writes as follow
class Till {
    pub mut int Count = 0
    pub mut List<int> Sums = [1]
}

class Clerk(mut weak Till? At) {
    pub void Close(int sum) {
        held = At
        if held != null {
            held.Count = held.Count + 1
            held.Sums.Add(sum)
        }
    }
}

mut Till? till = Till()
weak Till? near = till
if near != null {
    near.Count = 5
}
if near != null {
    near.Sums.Add(0)
}
if near != null {
    near.Sums[1] = 7
}
print("{till?.Count ?? 0} {till?.Sums ?? []}")

clerk = Clerk(till)
clerk.Close(8)
print("{till?.Count ?? 0} {till?.Sums ?? []} {clerk.At != null}")
```

Case: [types/conditional-narrowing.kz](../corpus/types/conditional-narrowing.kz)
```kurz
// each side is read with what the condition shows on its branch: `name` is not null after the `?`
mut string? name = null
print(name != null ? name.Bytes.Count : 0)
name = "kurz"
print(name != null ? name.Bytes.Count : 0)
```

### N4 (decided, §4) `??`

`a ?? b` is `a` when `a` is not null, and `b` otherwise, as in C#. `??` on a value whose type is not nullable is
`type-mismatch`, as Rust has no `unwrap_or` on an `i32` (§4). A variable or a path of fields that N3 or N7 shows not
null is no such value: `??` reads it as the nullable type it is declared with, as C# reads `??` on a variable its
analysis knows not null, so `??` on it is no `type-mismatch`, and N5's `?.` and `?[` read it the same way;
`memory/tree-value.kz` rests on that, with `root.Left?.Key ?? 0` after an assignment narrowed `root.Left`. *(this
reading is proposed: §4 makes the error of a value whose type is not nullable, and a check makes a value known not
null without changing the type it is declared with)* Where `b` is of `a`'s type without `null`, so is the whole, and
so it is where `b` is a conditional both sides of which fit that type (T40), or a `match`, a `loop` or a keyword's
use each value of which fits it *(assumed, §4: issue K1200)*. Where `a` is a call whose result lists outcomes, `??`
reads its success, and its other cases leave the function (O1).

Case: [null/coalesce-outcomes.kz](../corpus/null/coalesce-outcomes.kz)
```kurz
data NoBill(int Id)

string? | NoBill Title(int id) {
    if id > 2 {
        return NoBill(id)
    }

    return id == 1 ? "Anna's bill" : null
}

// `??` takes the success of the call; its other case leaves this function
string | NoBill Shown(int id) {
    return Title(id) ?? "no title"
}

for id in [1, 2, 9] {
    title = Shown(id) else {
        NoBill b => "no bill {b.Id}"
    }
    print(title)
}
```

Case: [null/coalesce.kz](../corpus/null/coalesce.kz)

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

Case: [null/coalesce-keeps-cases.kz](../corpus/null/coalesce-keeps-cases.kz)
```kurz
// the left side of a `??` is a call whose function has an error case beside `null`: the `??` takes the place of the `null` alone, and the case goes on to
// whoever called
data Gone(int Id)

int? | Gone Get(int id) => id > 3 ? Gone(id) : id == 3 ? null : id
string? | Gone Name(int id) => id > 3 ? Gone(id) : id == 3 ? null : "n{id}"

int | Gone Same(int id) => Get(id) ?? 9
int? | Gone Either(int id) => Get(id) ?? Get(id + 1)
string | Gone Said(int id) => "<{Name(id) ?? "none"}>"

for i in 1..4 {
    same = Same(i) else {
        Gone g => -g.Id
    }
    either = Either(i) else {
        Gone g => -g.Id
    }
    said = Said(i) else {
        Gone g => "gone {g.Id}"
    }
    print("{same} {either} {said}")
}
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

Case: [null/coalesce-not-nullable.kz](../corpus/null/coalesce-not-nullable.kz)
```kurz
n = 5
print(n ?? 0)
```

Case: [null/nullable-function.kz](../corpus/null/nullable-function.kz)

Case: [types/conditional-after-null.kz](../corpus/types/conditional-after-null.kz)
```kurz
// A conditional on the right of `??` is of the left side's type without `null` where both of its sides fit that.
string? Missing(bool there) => there ? "there" : null

void Shown(bool on, bool there) {
    string text = Missing(there) ?? (on ? "a" : "b")
    long? count = there ? 7L : null
    long n = count ?? (on ? 1 : 2)
    // one inside the other, on either side
    string deep = Missing(there) ?? (on ? (there ? "y" : "x") : there ? "z" : "w")
    // a side that may be `null` keeps the nullable type
    string? open = Missing(there) ?? (on ? "a" : null)
    string checked = Missing(there) ?? (Missing(on) != null ? "yes" : "no")
    print("{text} {n} {deep} {open} {checked}")
}

Shown(true, true)
Shown(true, false)
Shown(false, false)

// a side of a derived type fits its base
data Shape(int N)
data Circle(int R) : Shape
data Square(int Side) : Shape

Shape? NoShape() => null

string Told(Shape s) => match s {
    Circle => "circle {s.N}"
    else => "shape {s.N}"
}

mut told = List<string>()
for on in [true, false] {
    Shape s = NoShape() ?? (on ? Circle(2, 3) : Square(1, 4))
    told.Add(Told(s))
}
print("{told[0]} {told[1]}")

// among functions of one name the call takes the one for the type without `null`
int Size(string s) => s.Bytes.Count
int Size(string? s) => -1

string? gone = Missing(false)
print(Size(gone ?? (told.Count > 5 ? "a" : "abc")))
```

Case: [types/conditional-after-null-checked-twice.kz](../corpus/types/conditional-after-null-checked-twice.kz)
```kurz
// The value of the `??` is a `string` whichever side it takes, so there is nothing for a second one to give.
string? Missing() => null

bool on = Missing() == null
name = Missing() ?? (on ? "a" : "b")
print(name ?? "c")
```

### N5 (decided, §4) `?.`

`a?.Member` is null when `a` is null and the member otherwise, as in C#. `a?[i]` is null when the list `a` is null, without running the index,
and its item at `i` otherwise, as C#'s `?[]` (§4); where a `:` of the expression is left for the `?`, it starts a conditional whose first side
is a list literal, `c ? [1] : [2]` (T40) *(assumed, §4: issue K1061)*. The rest of the chain is skipped with either. `?.` on a value whose type
is not nullable is `type-mismatch` (§4), and so is `?[` *(the record marks this as assumed)*. A variable
or a path that N3 or N7 shows not null is read as the nullable type it is declared with, so `?.` and `?[` on it are no `type-mismatch`, as C#
reads them, by the reading N4 proposes; `memory/tree-value.kz` reads `root.Left?.Key` after an assignment narrowed `root.Left`.

A call after `?.` or `?[`, `a?.M(x)`, is null where `a` is, the call and its arguments not run, and the call's result otherwise, made nullable: an
`int` is an `int?`, a `T?` stays a `T?` and a union gains `null` among its cases; the rest of the chain is skipped at null (§4). A `void` call there
is a statement, and as a value it is O10's `syntax` (E4). A call through a nullable reference to an actor waits as U4 says, and `send` before one
sends where the chain did not stop, while `else` after one meets a `T?`, which is no outcome list *(the record marks these two as assumed)*. A call
there that changes the value it is called on changes the place the chain names, a variable, a path of fields from one, or an item of a list or an
entry of a map such a path holds, so that `groups[key]?.Add(n)` adds to the map's list, as Rust's `get_mut` and `push`; on a value that is no place, a
call's result, it is the error the same call gets without `?.`, `mut-required` (M5) (§4). A `mut` method on an item or an entry changes it in the list
or the map as its call took it: a copy an argument's call stored stays as it was (M3), and where the method's own body has the field that held the
list or the map given another one, or one of another length, the method goes on in the one its call took, as it does in an instance the path no longer
holds (D16) *(the record marks this as assumed)*; where code the method runs sets the place itself to `null`, the method goes on in the value it was
called on, and what it writes after that is lost, with no error (D16; §4), until the place is given a new value, in which it goes on *(assumed, §4;
D16)*. The place can stand past an item of a list too, `rows[0].Left?.Up(1)`, or in a `data` value a field of an instance holds,
`desk.Both.Left?.Up(1)`, and `desk.Both.Ns?.Add(2)` changes a list there as the library's own `mut` method: each position on the way is made once,
before the test for `null`, and the place is found and copied as the same call without `?.` finds it (M4, M5, M9). More than one `?.` can stand on the
way, `desk?.Both.Left?.Up(1)`, and a member after the last one, `rows[0].In?.Deep.Up(1)` *(the record marks these as assumed, issue K1303)*. A path
through the chain's value, `cfg?.Items.Add(1)`, changes the field's place where the chain did not stop, as the same call in a test's branch, `if cfg
!= null { cfg.Items.Add(1) }`, changes it where the test knows the value not null: the value without its `null`, written where it stands, through a
variable, a field or a `mut` parameter, and through a class instance the instance's field (§4: the build of both forms, and the place)
*(the record marks the readings as assumed)*; a path through a nullable entry or call's result, `groups[key]?.Items.Add(1)`, stays
`not supported`, "a `mut` method on a path through a nullable entry or call's result (N5, M5)", and so does an assignment after `?.`, `c?.Items =
[1]`, "an assignment through `?.` (N5)". An assignment into a path through a nullable variable or field, `c.Items[0] = 3`, and such a path passed as
`mut`, `Grow(mut c.Items)`, where no instance stands on it (M7), are built where the value is known not null (N3), and on a value nothing knows not
null each is `nullable-unchecked`, as N2 reads every member of a `T?` (§4). Such a call on a path a call can change (N9), whose arguments, index or
key run a call, is `nullable-unchecked`, the error the same call gets with that call on the line before it, with the help line N9 gives it (§4); a
local variable, a path of `data` fields from one and a map one holds stay allowed, and so does a way past an item from a local variable that passes no
instance and no `weak` reference *(the record marks this as assumed, issue K1303)*.

Case: [null/conditional-access.kz](../corpus/null/conditional-access.kz)
```kurz
string? Email(int id) {
    if id == 1 {
        return "a@example.com"
    }
    return null
}

print(Email(1)?.Bytes.Count ?? 0)
print(Email(2)?.Bytes.Count ?? 0)
```

Case: [types/chars-item.kz](../corpus/types/chars-item.kz)
```kurz
s = "aé😀b"
last = s.Chars.Count - 1
print("{s.Chars[1]} {s.Chars[2]} {s.Chars[last]}")
print(s.Chars)

// a list of its own, which a `mut` variable changes
mut turned = s.Chars
turned.Add('!')
turned.Reverse()
print(turned)

string? nothing = null
print("{s.Chars.Count} {"".Chars.Count} {nothing?.Chars.Count ?? 7}")
```

Case: [null/conditional-index.kz](../corpus/null/conditional-index.kz)
```kurz
List<int>? Scores(bool some) {
    if some {
        mut xs = List<int>()
        xs.Add(1)
        xs.Add(2)
        return xs
    }
    return null
}

int At(int i) {
    print("index {i}")
    return i
}

print(Scores(true)?[At(1)])
print(Scores(false)?[At(1)])
```

Case: [types/conditional-list-index.kz](../corpus/types/conditional-list-index.kz)
```kurz
// a `?` before a `[` reads an item where the `:` after it is another conditional's, and starts a list literal where one is left for it
List<int>? some = [4, 5]
n = 7
print(n > 5 ? some?[1] : 0)
print(n > 5 ? n > 6 ? some?[0] : 1 : 2)
print(some?[0] == 4 ? [1] : [2])
print(n > 5 ? n > 9 ? [1] : [2] : [3])
print(n > 5 ? [n > 6 ? [9] : [8], [7]][0][0] : 6)
```

Case: [types/conditional-list-no-colon.kz](../corpus/types/conditional-list-no-colon.kz)
```kurz
// with no `:` after it a `?` before a `[` is `?[`, an index of what stands before it, and `5` has no items
n = 7
x = n > 5 ? [1]
print(x)
```

Case: [null/conditional-access-not-nullable.kz](../corpus/null/conditional-access-not-nullable.kz)
```kurz
data User(string Name)

u = User("Ann")
print(u?.Name)
```

Case: [null/conditional-call.kz](../corpus/null/conditional-call.kz)
```kurz
// a call after `?.` is null where the value is, and the call's result otherwise; the chain goes on after the call, and a call
// after `?[` reads the item
string? s = " a "
string? t = null
print(s?.Trim() ?? "-")
print(t?.Trim() ?? "-")
print(s?.Trim().ToUpper() ?? "-")
print(t?.Trim().ToUpper() ?? "-")
List<string>? xs = [" b "]
List<string>? ys = null
print(xs?[0].Trim().Bytes.Count ?? 0)
print(ys?[0].Trim().Bytes.Count ?? 0)
```

Case: [null/conditional-call-arguments.kz](../corpus/null/conditional-call-arguments.kz)
```kurz
// the arguments of a call after `?.` run only where the value is not null
string Say(string x) {
    print("ran {x}")
    return x
}

string? s = "abc"
string? t = null
print(s?.Replace(Say("b"), "x") ?? "-")
print(t?.Replace(Say("c"), "x") ?? "-")
```

Case: [null/conditional-call-void.kz](../corpus/null/conditional-call-void.kz)
```kurz
// a `void` call after `?.` is a statement; a call with a result gives it made nullable
class Note(string Name) {
    pub void Say(string text) {
        print("{Name}: {text}")
    }

    pub int Size() => 3
}

Note? a = Note("a")
Note? b = null
a?.Say("one")
b?.Say("two")
print(a?.Size() ?? -1)
print(b?.Size() ?? -1)
```

Case: [null/conditional-call-void-value.kz](../corpus/null/conditional-call-void-value.kz)
```kurz
class Note(string Name) {
    pub void Say(string text) {
        print(text)
    }
}

Note? a = Note("a")
x = a?.Say("one")
```

Case: [null/conditional-call-union.kz](../corpus/null/conditional-call-union.kz)
```kurz
// a call after `?.` whose union `match` takes whole gives that union with `null` among its cases
data Failed(string Why)

class Parser(int Limit) {
    pub int | Failed Read(int n) {
        if n > Limit {
            return Failed("too big")
        }
        return n
    }
}

void Show(Parser? p, int n) {
    match p?.Read(n) {
        int got => print("got {got}")
        Failed f => print("failed {f.Why}")
        null => print("none")
    }
}

Show(Parser(5), 3)
Show(Parser(5), 9)
Show(null, 3)
```

Case: [null/conditional-call-actor.kz](../corpus/null/conditional-call-actor.kz)
```kurz
// a call after `?.` on a nullable reference to an actor waits as any call through a reference does, and `send` sends one where
// the reference is not null
actor Counter {
    mut int count = 0

    pub void Add(int n) {
        count = count + n
    }

    pub int Get() => count
}

Counter? a = spawn Counter()
Counter? b = null
a?.Add(2)
b?.Add(2)
send a?.Add(3)
send b?.Add(3)
print(a?.Get() ?? -1)
print(b?.Get() ?? -1)
```

Case: [null/conditional-call-place.kz](../corpus/null/conditional-call-place.kz)
```kurz
// a `mut` call after `?.` changes the place the chain names: a variable, a path of fields from one, an entry of a map and an
// item of a list it holds, and a list that another value holds is copied first, as `Add` copies it
data Box(List<int>? Items)

data Counter(int Count) {
    pub mut void Bump(int n) {
        Count = Count + n
    }
}

mut List<int>? xs = [1]
mut List<int>? none = null
xs?.Add(2)
none?.Add(2)
print(xs ?? [])
print(none ?? [])

mut Box b = Box([1])
b.Items?.Add(2)
print(b.Items ?? [])

mut Map<string, List<int>> groups = Map<string, List<int>>()
groups["a"] = [1]
before = groups
groups["a"]?.Add(2)
groups["b"]?.Add(2)
print(groups["a"] ?? [])
print(groups.ContainsKey("b"))
print(before["a"] ?? [])

mut List<List<int>?> lists = [[1], null]
kept = lists
lists[0]?.Add(2)
lists[1]?.Add(2)
print(lists[0] ?? [])
print(kept[0] ?? [])

mut Counter? c = Counter(1)
c?.Bump(2)
print(c?.Count ?? 0)
```

Case: [null/conditional-call-past-item.kz](../corpus/null/conditional-call-past-item.kz)
```kurz
// a `mut` call after `?.` changes a value past an item of a list, or in a value a field of an instance holds, where it stands: a copy made before keeps
// what it had, the index runs once, before the test of `null`, and at `null` no argument runs
data Seat(int N) {
    pub mut void Up(int n) {
        N = N + n
    }
}

data Row(Seat? Left, List<int>? Ns)

class Desk {
    pub mut Row Both = Row(Seat(1), [1])
    pub mut List<Row> All = [Row(Seat(10), [10]), Row(null, null)]
}

int Said(int n) {
    print("ran {n}")
    return n
}

mut rows = [Row(Seat(1), [1]), Row(null, null)]
kept = rows
rows[Said(0)].Left?.Up(Said(2))
rows[0].Ns?.Add(2)
rows[Said(1)].Left?.Up(Said(3))
rows[1].Ns?.Add(3)
print(rows)
print(kept)

desk = Desk()
row = desk.Both
desk.Both.Left?.Up(2)
desk.Both.Ns?.Add(2)
desk.All[0].Left?.Up(3)
desk.All[0].Ns?.Add(3)
desk.All[1].Left?.Up(3)
print(desk.Both)
print(row)
print(desk.All)
```

Case: [null/conditional-call-item-replaced.kz](../corpus/null/conditional-call-item-replaced.kz)
```kurz
// a `mut` method after `?.` on an item or an entry changes it in the list or the map as its call took it: a copy an argument's call
// stored stays as it was, and where the method's own body has the field that held the list or the map given another one, or a longer
// one, the method goes on in the one its call took
data Leaf(int N) {
    pub mut void Add(int n) {
        N = N + n
    }

    pub mut int Dropped(Shelf s) {
        s.Drop()
        N = N + 5
        return N
    }

    pub mut void Grown(Shelf s) {
        N = N + 1
        s.More()
        N = N + 5
    }
}

class Shelf {
    pub mut List<Leaf?> Items = [Leaf(1), null]
    pub mut Map<string, Leaf> Named = Map<string, Leaf>()

    pub int Take(List<Leaf?> given) {
        Items = given
        return 7
    }

    pub int TakeMap(Map<string, Leaf> given) {
        Named = given
        return 8
    }

    pub void Drop() {
        Items = [Leaf(70), null]
        Named = Map<string, Leaf>()
    }

    pub void More() {
        for i in 0..<100 {
            Items.Add(Leaf(i))
        }
    }
}

shelf = Shelf()
mut List<Leaf?> xs = [Leaf(1), null]
xs[0]?.Add(shelf.Take(xs))
xs[1]?.Add(shelf.Take(xs))
print("{xs[0]?.N} {shelf.Items[0]?.N}")
mut m = Map<string, Leaf>()
m["a"] = Leaf(1)
m["a"]?.Add(shelf.TakeMap(m))
print("{m["a"]?.N} {shelf.Named["a"]?.N}")
shelf.Items = [Leaf(1), null]
item = shelf.Items[0]?.Dropped(shelf)
print("{shelf.Items[0]?.N} {item}")
shelf.Items = [Leaf(1), null]
shelf.Items[0]?.Grown(shelf)
print("{shelf.Items[0]?.N} {shelf.Items.Count}")
shelf.Named["a"] = Leaf(1)
entry = shelf.Named["a"]?.Dropped(shelf)
print("{shelf.Named["a"]?.N} {entry}")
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

Case: [null/conditional-call-item.kz](../corpus/null/conditional-call-item.kz)
```kurz
// a `mut` call after `?.` on an item changes the item where it stands, after its argument was read: in a map a field holds, in a list
// the argument kept a copy of and in a list of lists; an item that is `null` is left as it is
class Shop(mut Map<string, List<int>> Groups) {
    pub mut List<List<int>?> Kept = List<List<int>?>()

    pub int Keep(List<List<int>?> given) {
        Kept = given
        return 7
    }
}

data Counter(int Count) {
    pub mut void Bump(int n) {
        Count = Count + n
    }
}

s = Shop(Map<string, List<int>>())
s.Groups["a"] = [1, 2]
s.Groups["a"]?.Add(5)
s.Groups["b"]?.Add(5)
print("{s.Groups["a"]}")
mut List<List<int>?> lists = [[1], null]
lists[0]?.Add(s.Keep(lists))
print(lists)
print(s.Kept)
mut List<List<List<int>?>?> deep = [[[1]], null]
deep[0]?.Add([2])
deep[1]?.Add([2])
print(deep)
mut List<Counter?> counters = [Counter(1), null]
counters[0]?.Bump(2)
counters[1]?.Bump(2)
print("{counters[0]?.Count} {counters[1]?.Count}")
```

Case: [null/conditional-call-place-not-copied.kz](../corpus/null/conditional-call-place-not-copied.kz)
```kurz
// a `mut` call after `?.` writes a list no other value holds where it stands, an entry's, a field's of an instance and a
// variable's, as Rust's `get_mut` reaches it (N5): the chain's test holds no count of the list, so `Clear` empties the block
// the list stands in, and keeps its room (M9), where a list that shared its block would let go of it; `true` reads the block's
// address before and after the call, which `allow: raw` lets the case read
class Bag(mut List<int>? Items)

mut m = Map<string, List<int>>()
m["a"] = [1, 2, 3, 4]
b = Bag([1, 2, 3, 4])
mut List<int>? xs = [1, 2, 3, 4]
raw {
    before = (m["a"] ?? []).Pointer
    m["a"]?.Clear()
    print((m["a"] ?? []).Pointer == before)
    held = (b.Items ?? []).Pointer
    b.Items?.Clear()
    print((b.Items ?? []).Pointer == held)
    own = (xs ?? []).Pointer
    xs?.Clear()
    print((xs ?? []).Pointer == own)
}
print(m["a"] ?? [])
```

Case: [null/conditional-call-no-place.kz](../corpus/null/conditional-call-no-place.kz)
```kurz
// a `mut` call after `?.` on a value that is no place is the error the same call gets without `?.`
List<int>? Make() {
    return [1]
}

Make()?.Add(2)
```

Case: [null/conditional-call-changeable.kz](../corpus/null/conditional-call-changeable.kz)
```kurz
// a `mut` call after `?.` on a path a call can change, whose arguments run a call, is the error the same call gets with that
// call on the line before it
class Bag(mut List<int>? Items)

int Drop(Bag b) {
    b.Items = null
    return 5
}

c = Bag([1])
c.Items?.Add(Drop(c))
```

Case: [null/conditional-call-last-value.kz](../corpus/null/conditional-call-last-value.kz)
```kurz
// after `?.` a call reads the last value of its path where a test showed it not `null`, and a call in its own arguments can set that value to `null`
// first: the error the same call gets without `?.`
class Bag(mut List<int>? Items)

int Drop(Bag b) {
    b.Items = null
    return 1
}

bag = Bag([1])
Bag? far = bag
if far?.Items != null {
    far?.Items.Add(2)
    print(bag.Items)
    far?.Items.Add(Drop(bag))
}
```

Case: [null/conditional-call-past-item-changeable.kz](../corpus/null/conditional-call-past-item-changeable.kz)
```kurz
// a `mut` call after `?.` on a value past an item is held to what a call in its arguments can change, as one on a path is: the list a field of an
// instance holds, and not the list of a variable, which no function reaches
data Seat(int N) {
    pub mut void Up(int n) {
        N = N + n
    }
}

data Row(Seat? Left)

class Desk {
    pub mut List<Row> All = [Row(Seat(10))]
}

int Emptied(Desk d) {
    d.All[0] = Row(null)
    return 5
}

desk = Desk()
mut rows = [Row(Seat(1))]
rows[0].Left?.Up(Emptied(desk))
desk.All[0].Left?.Up(Emptied(desk))
```

Case: [null/mut-path-through-nullable.kz](../corpus/null/mut-path-through-nullable.kz)
```kurz
// a `mut` call after `?.` on a path of fields through a nullable value changes the field's place where the chain did not stop,
// through a nullable variable, a nullable field and a nullable `mut` parameter, and a value another variable holds keeps what it
// held
data Config(List<int> Items)
data Box(Config? Cfg)

Config? Find(int id) {
    if id == 1 {
        return Config([1])
    }
    return null
}

void Grow(mut Config? c) {
    c?.Items.Add(3)
}

mut cfg = Find(1)
cfg?.Items.Add(3)
print(cfg?.Items ?? [])

mut none = Find(2)
none?.Items.Add(3)
print(none?.Items ?? [])

mut kept = Find(1)
before = kept
kept?.Items.Add(2)
print(before?.Items ?? [])
print(kept?.Items ?? [])

mut b = Box(Find(1))
b.Cfg?.Items.Add(3)
print(b.Cfg?.Items ?? [])

mut p = Find(1)
Grow(mut p)
print(p?.Items ?? [])
```

Case: [null/mut-path-through-nullable-instance.kz](../corpus/null/mut-path-through-nullable-instance.kz)
```kurz
// a `mut` call after `?.` on a `mut` field of an instance held by a nullable variable or field changes the instance's field,
// in a method through a field named alone and through `this`; the variable that holds the reference need not be `mut`, as for
// an instance that is not nullable
class Box {
    pub mut List<int> Items = [1]
}

class Shelf {
    pub mut Box? B = null

    pub void Fill() {
        B?.Items.Add(2)
        this.B?.Items.Add(3)
    }
}

Box? Find(int id) {
    if id == 1 {
        return Box()
    }
    return null
}

c = Find(1)
c?.Items.Add(3)
print(c?.Items ?? [])

s = Shelf()
s.B = Find(1)
s.Fill()
s.B?.Items.Add(4)
print(s.B?.Items ?? [])
```

Case: [null/mut-path-through-nullable-not-copied.kz](../corpus/null/mut-path-through-nullable-not-copied.kz)
```kurz
// a `mut` call after `?.` on a path of fields through a nullable value writes a list no other value holds where it stands, the
// reading N5 marks as assumed, through a variable and through a field: the chain's test holds no count of the list, so
// `Clear` empties the block the list stands in, and keeps its room (M9), where a list that shared its block would let go of it;
// `true` reads the block's address before and after the call, which `allow: raw` lets the case read
data Config(List<int> Items)
data Box(Config? Cfg)

Config? Find(int id) {
    if id == 1 {
        return Config([1, 2, 3, 4])
    }
    return null
}

mut cfg = Find(1)
mut b = Box(Find(1))
raw {
    before = (cfg?.Items ?? []).Pointer
    cfg?.Items.Clear()
    print((cfg?.Items ?? []).Pointer == before)
    held = (b.Cfg?.Items ?? []).Pointer
    b.Cfg?.Items.Clear()
    print((b.Cfg?.Items ?? []).Pointer == held)
}
print(cfg?.Items ?? [])
```

Case: [null/mut-path-through-nullable-changeable.kz](../corpus/null/mut-path-through-nullable-changeable.kz)
```kurz
// a `mut` call after `?.` on a path through a nullable field a call can change, whose arguments run a call, is the error the
// same call gets in a test's branch with that call on the line before it
class Box {
    pub mut List<int> Items = [1]
}

class Shelf(mut Box? B)

int Drop(Shelf s) {
    s.B = null
    return 5
}

shelf = Shelf(Box())
shelf.B?.Items.Add(Drop(shelf))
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

Case: [null/sort-behind-question.kz](../corpus/null/sort-behind-question.kz)
```kurz
mut List<int>? xs = [3, 1, 2]
xs?.Sort()
print(xs ?? [])
xs?.SortBy(x => 0 - x)
print(xs ?? [])

mut List<List<int>?> groups = [[3, 1], null, [0, 2]]
groups[0]?.Sort()
groups[1]?.Sort()
groups[2]?.SortBy(x => 0 - x)
print(groups)

class Shop(mut Map<string, List<int>> Named) {
    pub void Order(string key) {
        Named[key]?.Sort()
    }
}

shop = Shop(Map<string, List<int>>())
shop.Named["a"] = [2, 1]
shop.Order("a")
shop.Order("b")
print(shop.Named)

mut List<int>? nothing = null
nothing?.Sort()
print(nothing == null ? "none" : "some")
```

### N6 (assumed, §4) `null` needs a nullable type

`null` is a value of nullable types only, and of pointer types (R10, §3). Giving it to another
type without `?` is the compile error `type-mismatch`, and never N2's `nullable-unchecked`: N2 is
about a value of a type `T?`, and the literal `null` has no such type until a nullable type takes
it.

Case: [null/not-nullable.kz](../corpus/null/not-nullable.kz)
```kurz
string name = null
print(name)
```

Case: [values/list-literal-null-item.kz](../corpus/values/list-literal-null-item.kz)
```kurz
x = [1, null]
print(x.Count)
```

Case: [values/list-literal-nullable-items.kz](../corpus/values/list-literal-nullable-items.kz)
```kurz
List<int?> maybe = [1, null]
print(maybe.Count)
print(maybe)
```

Case: [types/conditional-two-nulls.kz](../corpus/types/conditional-two-nulls.kz)
```kurz
// two sides of `null` with no type around them: the `null` after the `?` has no nullable type to take
n = 7
x = n > 5 ?
    null :
    null
print(x)
```

Case: [types/lambda-gives-null.kz](../corpus/types/lambda-gives-null.kz)
```kurz
// a body that gives `null` alone gives `U` nothing: the one error is that `null`'s, and the call has none beside it
U Read<U>(() => U run) => run()

x = Read(() =>
    null)
print(x)
```

### N7 (decided, §4) An assignment to a narrowed variable

An assignment replaces what is known about a variable, as in C#. Assigning a value whose type is not nullable narrows the variable from that line on, and past the end of the block that holds the assignment where every way that
reaches the code after that block keeps it: where the branches of an `if` or the paths around a loop meet, the variable is nullable when any of them leaves it nullable, the join C# makes. So after `if f == null { f = "x" }` the
variable `f` is not null, since the way through the block assigned it and the way around the block found it not null, while `if c { e = "x" }` narrows an `e` that may be null inside the block and not after it, since the way
around the block leaves it as it was (§4). A `weak` reference (R3) is never narrowed by an assignment: nothing need hold its new target, which can be freed before the next line. Assigning a nullable value to a narrowed `mut`
variable is allowed and makes it nullable again from that line on, so a use after it needs a new check (N2). That is what lets a loop walk a chain: `node = node.Next` assigns a nullable value to the variable the loop has just
checked. The record marks as *(assumed)* what else counts as such an assignment: handing the variable to a `mut` parameter (M7), as `ref` does in C#, and a call of a `mut` method (M5) on a value that a narrowed path runs
through, `n.Cut()` after `if n.Tail != null`, which ends what was known of every path through `n` and leaves `n` itself as it was, but where `n` is a `mut` parameter and the call runs code of the program, which ends the check
of `n` too (N9). The order counts inside a test too: a `mut` argument that the test runs after it read the variable ends what the test would show of it, as in `a?.Email == Clear(mut a)`, and after an assignment in an arm the
value assigned says what is known of the variable, so that one that is not `null` keeps it narrowed *(assumed, §4: this rule's reading of an assignment, applied inside a test)*. The cases assign, two hand the variable to a
`mut` parameter inside a test, and one calls a `mut` method.

Case: [null/mut-method-ends-narrowing.kz](../corpus/null/mut-method-ends-narrowing.kz)
```kurz
data N(int V, N? Tail) {
    pub mut void Cut() {
        Tail = null
    }
}

mut n = N(1, N(2, null))
if n.Tail != null {
    n.Cut()
    print(n.Tail.V)
}
```

Case: [null/while-narrows.kz](../corpus/null/while-narrows.kz)

Case: [null/assignment-narrows.kz](../corpus/null/assignment-narrows.kz)

Case: [null/assignment-join.kz](../corpus/null/assignment-join.kz)
```kurz
string? Email(int id) {
    if id == 1 {
        return "a@example.com"
    }
    return null
}

void Show(int id) {
    mut f = Email(id)
    if f == null {
        f = "x"
    }
    print(f.Bytes.Count)
}

Show(2)
Show(1)
```

Case: [null/assignment-join-around.kz](../corpus/null/assignment-join-around.kz)
```kurz
string? Email(int id) {
    if id == 1 {
        return "a@example.com"
    }
    return null
}

void Show(int id, bool c) {
    mut f = Email(id)
    if c {
        f = "x"
    }
    print(f.Bytes.Count)
}

Show(2, false)
```

Case: [null/assignment-ends-narrowing.kz](../corpus/null/assignment-ends-narrowing.kz)
```kurz
string? Email(int id) {
    if id == 1 {
        return "a@example.com"
    }
    return null
}

mut email = Email(1)
if email != null {
    print(email.Bytes.Count)
    email = Email(2)
    print(email.Bytes.Count)
}
```

Case: [null/chain-mut-argument-ends-narrowing.kz](../corpus/null/chain-mut-argument-ends-narrowing.kz)
```kurz
// a chain of `?.` makes a value of its own, so the `mut` argument beside it is no error, and it changes the variable the chain
// started from after the chain was read
data Account(string? Email)

string Clear(mut Account? account) {
    account = null
    return "a@example.com"
}

mut Account? a = Account("a@example.com")
if a?.Email == Clear(mut a) {
    // the two were equal, and `a` is null here
    print(a.Email.Bytes.Count)
}
```

Case: [null/chain-arm-assignment-ends-narrowing.kz](../corpus/null/chain-arm-assignment-ends-narrowing.kz)
```kurz
// an arm of `else` on the right side assigns the variable that the chain on the left side started from
data NotFound

int | NotFound Find(int id) => NotFound

data Point(int? X)

mut Point? p = Point(7)
if p?.X == (Find(1) else {
    NotFound => {
        p = null
        7
    }
}) {
    print(p.X + 1)
}
```

Case: [null/chain-mut-argument-keeps-narrowing.kz](../corpus/null/chain-mut-argument-keeps-narrowing.kz)
```kurz
// a `mut` argument ends nothing of a variable it does not change, nor of a path that the test reads after the call, an assignment
// in a loop's body nothing of what the loop's last test shows, and an arm's on the right side of `&&` nothing where the value it
// gives the variable is not `null` either
data NotFound

data Point(int? X)

int | NotFound Find(int id) => NotFound

Point? Make(int x) => Point(x)

int Drop(mut Point? point) {
    point = null
    return 7
}

int Fill(mut Point? point) {
    point = Point(8)
    return 8
}

mut Point? p = Point(7)
mut Point? other = Point(1)
if p?.X == Drop(mut other) {
    print(p.X + 1)
}

if Fill(mut p) == p?.X {
    print(p.X + 1)
}

while p?.X != 9 {
    p = Point(9)
}

print(p.X + 1)
mut last = Make(1)
if last?.X == 1 && (Find(1) else {
    NotFound => {
        last = Point(11)
        1
    }
}) == 1 {
    print(last.X ?? 0)
}
```

### N8 (decided, §4) A nullable result is not unwrapped

`T?` is the union `T | null` (N1), and the unwrap rule (O2) is about unions. It does not apply
here: a call of a function that returns `T?` yields a nullable value, which N2 to N5 handle, and
`null` never leaves the calling function by itself. Without this N2 could never apply to the
result of a call, and the cases of this chapter that call `Email` rely on it. O2 applies to a
written outcome list (O1) and to nothing else: not to `T?`, not to an `enum` (D12), which is a
union in its declaration only, and not to a union written as the type of a value. A function that
returns `Plan` yields a `Plan`. *(this reading of O2's reach is proposed)*

Case: [null/unchecked.kz](../corpus/null/unchecked.kz)

### N9 (decided, §4) A narrowed path that something else can change

N3 narrows a path of fields. A path whose every step is a field of a `data` value, or a field that is neither `mut` nor `weak`, changes only through what the function itself does to it (N7),
where it starts at no `mut` parameter and at no `this` of a `mut` method of a `data` type: no call the path is not handed to ends a check of one from a variable of the function's own or from
a parameter without `mut`. Three kinds of path can change behind its back: one through a `mut` field of a class instance, which a call can assign through another reference (K2), one through a
`weak` reference, whose target a call or an assignment can free (R3), and one read through a `mut` parameter, `this` of a `mut` method of a `data` type among them, which names a place of the
caller's that a call can assign through the instance that holds it (§4, against ending it only at a call whose types reach the value, and against exclusive access as Rust's `&mut`), the
parameter itself among them *(assumed, §4: decided is a field read through it)*. Such a path is narrowed by a test (N7); a path with no `weak` reference in it, and only such a
path, also by an assignment of a value whose type has no `null`, `acc.Email = "x"`, as C#'s flow analysis reads it (against narrowing by a test only, under which a line that just set the
field cannot use it); a path with a `weak` reference anywhere in it, the reference itself or a `weak mut` field assigned as `node.Parent = Node()`, is narrowed by a test only (R3) (against
narrowing such a field by the assignment as a `mut` field is, after which nothing strong need hold the target). The narrowing lasts only up to the next call and the next assignment, in the
order the program runs them: a test directly followed by the use is fine, and a second use after a call takes a variable of its own. On a path with no `weak` reference in it, a call that runs
no code of the program and assigns no field, `print(1)` or `xs.Add(1)`, and an assignment of a plain variable that the path does not start at, `n = 1`, are no such end (one of the variable it
starts at ends it, N7), while a call of a function the program declares is one whatever its body does (§4, against ending it at every one and against reading each called body). A call with a
function value, an instance of a class or a value that holds one among its arguments is an end, since it can run the function or the instance's `Text()` or `==`, and so is one with an
argument whose type is a type parameter or holds one, `ts.Add(t)`, which can be an instance; a plain variable is one the function declares itself, and an assignment of a `mut` parameter,
which names a place of the caller's that can be the field the path reads, is an end; and a path with a `weak` reference in it ends at each of them, since a count let go of there can free the
target *(assumed, §4: these four readings)*. A path with a `weak` reference in it stops being narrowed at two more ends, since a count let go of there runs code the function does not see and
can free the target: the end of a statement or of a condition in which a call ran, and the end of a block that declares a variable; a use after such an end takes a variable of its own too, so
a test after a call in the same condition does not narrow the block (§4, against a narrowed read that checks the target and ends the program with an error at run time where it was freed since
the test). A call is every expression that runs code the function does not see: a call of a function or a method, a constructor, an interpolation or `print` of a class instance (its `Text()`,
A5), `==` and `!=` on class instances that name their fields (K5) and on values that hold such an instance, whose `==` runs theirs, a `data` value among them (§4) and a list or a nullable
*(assumed: as a `data` value)*, and a read or a write of a map's entry whose key's `==` runs such a clause, which runs that `==` and the key's hash (§4: such an `==` is a call everywhere). A
comparison with the literal `null`, `k != null` with `k` a `K?`, runs no `==` of a class and is no call (N10) *(proposed: the record names no such comparison)*. A declaration is not an
assignment; an assignment into any path is one, apart from the write this rule takes out below, and one that assigns a value whose type has no `null` narrows a path with no `weak` reference
in it again, as this rule says above, while the case `null/narrowed-field-after-assignment.kz` assigns a value that may be null. One assignment into a path is no end for a path with no `weak`
reference in it: a write into an item of a list or an entry of a map that a variable holds, itself or through fields of `data` values, `xs[0] = 2` and `m[k] = 2`, keeps its narrowing, since
the write runs no code of the program and the count it lets go of frees nothing that a path of strong references holds; a path with a `weak` reference in it is narrowed no more after such a
write, since that count can be the target's last; a write into what a field of an instance holds, `h.Xs[0] = 2`, ends the narrowing of both (§4). On a path with no `weak` reference in it, a
write into an item of a list a variable holds keeps it whatever the item's type. The write into a map's entry that this exception keeps, `m[k] = 2` into a map a variable holds, keeps it only
where the key's `==` runs no clause: a key that compares as a value, by its content (K4) or by identity, and holds no instance of a class that names its fields. A key whose type compares by
an `equal by` clause, or that holds an instance of such a class, `Pair<K>`, runs that `==` and the key's hash, a call, so `m[k] = 2` with `class K(int Id) equal by Id` ends the narrowing, as
`m[k]` does (§4). Reading a field, `.Bytes` and `.Count` on a value, `==` on values that hold no instance of a class that names its fields, and a read of a map's entry by a key whose `==`
runs no clause are none of them. *(this list is proposed)* A property is no field: its body runs at every read, so a read of one is a call, in a test of `null` too, and a test of a path
through a property, `b.P.S != null`, narrows no other read of that path *(assumed, §4: K7's reading of a property's read)*. The order counts inside a test too: a call that the test runs after
it read the path, the right side's in `a.Email == Clear(a)` or the index's in `b.Items?[Drop(b)] != null`, ends what the test would show of it *(assumed, §4: this rule's reading of a call,
applied inside a test)*. `print` and a hole of a string run code of the program where the text they show is made by a `Text()` of it: of an instance, of a `data` value whose type, or one
derived from it, declares one (D16), of a type parameter whose limit does (A10), and of a value that holds one of these; the text of any other value runs none *(assumed, §4: as of an
instance)*. C# keeps such a path narrowed across the call (the .NET SDK 10.0.204, 2026-10-08: no warning for a use after a call that sets the field to null, CS8602 for an unchecked use),
which its analysis can afford because it only warns; here an unchecked use is an error (N2), so the narrowing ends where the promise would end.

A write into such a path whose arguments or value run a call, a `mut` method on it, `c.Items.Add(Drop(c))` after `if c.Items != null`, is a use of the path after that call, which
ends the narrowing for it: `nullable-unchecked`, the error it gets with `Drop(c)` on the line before it, as N5 reads the same call after `?.` (§4), where the build wrote into the
`null` the call left. An item or an entry written into such a path, `x.L[0] = Clear(x)` and `x.M["k"] = Clear(x)`, is read so too, and so is a `mut` method on a variable known not
null, or on a path from one, where an argument passes the variable as `mut`, `one.Up(Cleared(mut one))`, but where the expression holds the value it is called on, which is
`changed-while-held` (M7) *(the record marks this as assumed)*. After `?.` a call on a place past an item of a list, `desk.All[0].Left?.Up(Emptied(desk))`, is held to it as well,
though no test shows anything of such a place (N5) *(the record marks this as assumed, issue K1303)*. A call inside a lambda among the arguments is none of them, `xs?.SortBy(x => x +
Drop(b))`: the lambda is made there, and what calls it runs once the place is taken *(the record marks this as assumed, issue K1303)*. The help line of that error, and of the same
call after `?.` (N5), says that the call can set the path to `null` and to run it into a variable first, ``help: `Drop(c)` can set `c.Items` to `null`: run it into a variable before
this line``, in place of N2's (§4); a call that is no call of a function or a method, an interpolation or an `==`, is "a call in this line" there, and where the method's own
argument after `mut` takes the path, `one.In(mut one)`, the line names that argument and says to call the method on a variable that holds the value *(the record marks the words as
assumed)*. A case pins an error's id and line (E2), so the help line has no case here.

Case: [null/narrowed-field.kz](../corpus/null/narrowed-field.kz)
```kurz
class Account(mut string? Email)

a = Account("a@example.com")
if a.Email != null {
    print(a.Email.Bytes.Count)
}
```

Case: [null/narrowed-field-call-in-arguments.kz](../corpus/null/narrowed-field-call-in-arguments.kz)
```kurz
// a `mut` method on a narrowed path through a `mut` field of an instance, whose arguments run a call, uses the path after that
// call: the error the same call gets with the call on the line before it
class Bag(mut List<int>? Items)

int Drop(Bag b) {
    b.Items = null
    return 5
}

c = Bag([1])
if c.Items != null {
    c.Items.Add(Drop(c))
}
```

Case: [null/narrowed-through-property.kz](../corpus/null/narrowed-through-property.kz)
```kurz
// a property's body runs at every read, so a test of a path through one shows nothing of the next read, which here gives another box
class Box(string? S)

class Turn(mut int N) {
    pub Box P => Fresh()

    pub Box Fresh() {
        N = N + 1
        if N % 2 == 0 {
            return Box(null)
        }

        return Box("abc")
    }
}

b = Turn(0)
if b.P.S != null {
    // the second read of `b.P` gives a box with no string
    print(b.P.S.Bytes.Count)
}
```

Case: [null/narrowed-field-after-property.kz](../corpus/null/narrowed-field-after-property.kz)
```kurz
// a read of a property is a call, a read that a test of `null` makes among them: it can set the field a test before it showed
class Account(mut string? Email) {
    pub string? Last => Take()

    pub string? Take() {
        was = Email
        Email = null
        return was
    }
}

a = Account("a@example.com")
if a.Email != null {
    if a.Last != null {
        print(a.Email.Bytes.Count)
    }
}
```

Case: [null/mut-this-call-ends-narrowing.kz](../corpus/null/mut-this-call-ends-narrowing.kz)
```kurz
data N(int V, N? Tail) {
    pub mut int Peek(Box x) {
        if Tail != null {
            Touch(x)
            return Tail.V
        }

        return 0
    }
}

class Box(mut N Item)

void Touch(Box y) {
    y.Item = N(0, null)
}

box = Box(N(1, N(2, null)))
print(box.Item.Peek(box))
```

Case: [null/mut-parameter-call-ends-narrowing.kz](../corpus/null/mut-parameter-call-ends-narrowing.kz)
```kurz
class Bag(mut List<int>? Items) {
    pub void Fill() {
        Grow(mut Items, this)
    }
}

int Drop(Bag b) {
    b.Items = null
    return 5
}

void Grow(mut List<int>? xs, Bag b) {
    if xs != null {
        xs.Add(Drop(b))
    }
}

bag = Bag([1, 2, 3])
bag.Fill()
print(bag.Items == null)
```

Case: [null/mut-this-variable-keeps-narrowing.kz](../corpus/null/mut-this-variable-keeps-narrowing.kz)
```kurz
data N(int V, N? Tail) {
    pub mut int Peek(Box x) {
        tail = Tail
        if tail != null {
            Touch(x)
            return tail.V
        }

        return 0
    }
}

class Box(mut N Item)

void Touch(Box y) {
    y.Item = N(0, null)
}

box = Box(N(1, N(2, null)))
print(box.Item.Peek(box))
print(box.Item.V)
```

Case: [null/equality-call-ends-narrowing.kz](../corpus/null/equality-call-ends-narrowing.kz)
```kurz
// the right side of the test runs after the left side was read, and its call sets the field the test would show
class Account(mut string? Email)

string Clear(Account account) {
    account.Email = null
    return "a@example.com"
}

a = Account("a@example.com")
if a.Email == Clear(a) {
    // `Email` was equal when it was read, and is null here
    print(a.Email.Bytes.Count)
}
```

Case: [null/conditional-index-call-ends-narrowing.kz](../corpus/null/conditional-index-call-ends-narrowing.kz)
```kurz
// the index of `?[` runs after the list was read, and its call sets the field that holds the list
class Bag(mut List<int>? Items)

int Drop(Bag bag) {
    bag.Items = null
    return 0
}

b = Bag([7])
if b.Items?[Drop(b)] != null {
    // `Items` was a list when it was read, and is null here
    print(b.Items.Count)
}
```

Case: [null/equality-call-keeps-narrowing.kz](../corpus/null/equality-call-keeps-narrowing.kz)
```kurz
// a call in a test ends nothing of a variable no call can change, nor of a path that the test reads after the call

class Account(mut string? Email)

int? Maybe() => 5

int Five() => 5

string Clear(Account account) {
    account.Email = "abc"
    return "abc"
}

x = Maybe()
if x == Five() {
    int y = x
    print(y)
}

a = Account(null)
if Clear(a) == a.Email {
    print(a.Email.Bytes.Count)
}
```

Case: [null/conditional-call-changeable.kz](../corpus/null/conditional-call-changeable.kz)

Case: [null/conditional-call-last-value.kz](../corpus/null/conditional-call-last-value.kz)

Case: [null/conditional-call-past-item-changeable.kz](../corpus/null/conditional-call-past-item-changeable.kz)

Case: [null/mut-path-through-nullable-changeable.kz](../corpus/null/mut-path-through-nullable-changeable.kz)

Case: [null/narrowed-field-instance-after-call.kz](../corpus/null/narrowed-field-instance-after-call.kz)
```kurz
// a `mut` call on a narrowed path through a nullable `mut` field of an instance, whose arguments run a call, reads the path
// after that call, which ends the narrowing: the error it gets with that call on the line before it
class Box {
    pub mut List<int> Items = [1]
}

class Shelf(mut Box? B)

int Drop(Shelf s) {
    s.B = null
    return 5
}

shelf = Shelf(Box())
if shelf.B != null {
    shelf.B.Items.Add(Drop(shelf))
}
```

Case: [null/narrowed-variable-mut-method.kz](../corpus/null/narrowed-variable-mut-method.kz)
```kurz
// a `mut` method on a variable known not null, whose argument passes the variable as `mut`, takes its place after that call, which can set
// it to `null`: the error it gets with the call on the line before it
data P(int X) {
    pub mut void Up(int n) {
        X = X + n
    }
}
int Cleared(mut P? p) {
    p = null
    return 3
}

mut P? one = P(1)
if one != null {
    one.Up(Cleared(mut one))
}
```

Case: [null/narrowed-variable-item-after-mut.kz](../corpus/null/narrowed-variable-item-after-mut.kz)
```kurz
// an item written into a variable known not null, whose value passes the variable as `mut`, is written after that call, which can
// set it to `null`: the error the write gets with the call on the line before it (issue K951)
int Drop(mut List<int>? it) {
    it = null
    return 3
}

mut List<int>? xs = [1, 2]
if xs != null {
    xs[0] = Drop(mut xs)
}
print(xs)
```

Case: [null/narrowed-field-after-handled-call.kz](../corpus/null/narrowed-field-after-handled-call.kz)
```kurz
// a call whose other cases an `else` handles, at once or in an arm that leaves, is a call like every other: what a test showed of a
// path that it can change needs a check again behind it
data Full(int N)
class Box(mut List<int>? L)

int | Full Take(Box b, int n) {
    b.L = null
    if n > 5 {
        return Full(n)
    }

    return n
}

x = Box([1, 2, 3])
if x.L != null {
    n = Take(x, 1) else {
        Full f => f.N
    }
    print(x.L.Count + n)
}
```

Case: [null/narrowed-field-item-after-call.kz](../corpus/null/narrowed-field-item-after-call.kz)
```kurz
// an item written into a narrowed path through a `mut` field of an instance, whose value runs a call, is written after that
// call: the error the write gets with the call on the line before it
class Box(mut List<int>? L)

int Clear(Box b) {
    b.L = null
    return 7
}

x = Box([1, 2, 3])
if x.L != null {
    x.L[0] = Clear(x)
}
```

Case: [null/narrowed-list-ended-by-its-index.kz](../corpus/null/narrowed-list-ended-by-its-index.kz)
```kurz
// a field of an item, whose index runs a call: the item is found once the index ran, and the call can set the field of the instance
// that holds the list, so that the list needs a check again
data Row(int N)
class Desk(mut List<Row>? All)

int Empty(Desk d) {
    d.All = null
    return 0
}

desk = Desk([Row(1)])
if desk.All != null {
    desk.All[Empty(desk)].N = 1
}
```

Case: [null/narrowed-field-entry-after-call.kz](../corpus/null/narrowed-field-entry-after-call.kz)
```kurz
// an entry written into a narrowed path through a `mut` field of an instance, whose value runs a call, is written after that
// call: the error the write gets with the call on the line before it
class Box(mut Map<string, int>? M)

int Clear(Box b) {
    b.M = null
    return 7
}

x = Box(Map<string, int>())
if x.M != null {
    x.M["k"] = Clear(x)
}
```

Case: [null/narrowed-field-after-call.kz](../corpus/null/narrowed-field-after-call.kz)
```kurz
class Account(mut string? Email)

void Clear(Account a) {
    a.Email = null
}

acc = Account("a@example.com")
if acc.Email != null {
    print(acc.Email.Bytes.Count)
    Clear(acc)
    print(acc.Email.Bytes.Count)
}
```

Case: [null/narrowed-field-kept-by-plain-calls.kz](../corpus/null/narrowed-field-kept-by-plain-calls.kz)
```kurz
// neither `print` of a string, `Add` on a list a variable holds nor an assignment of a variable the function declares can set
// the field to null, so what the test shows holds after each of them
class Account(mut string? Email)

void Show(Account a) {
    mut n = 0
    mut xs = [1]
    if a.Email != null {
        print("log")
        n = a.Email.Bytes.Count
        xs.Add(n)
        print(a.Email.Bytes.Count)
        n = 1
        if a.Email.Bytes.Count == 3 && xs.Contains(3) && a.Email != "" {
            print(xs.Count)
        }
    }

    print(n)
}

Show(Account("abc"))
```

Case: [null/instance-argument-ends-narrowing.kz](../corpus/null/instance-argument-ends-narrowing.kz)
```kurz
// `Contains` on a list of instances whose class names its fields runs that `==`, which is code of the program, so a call that is
// given an instance ends what the test shows
class Tag(int Id) equal by Id

class Account(mut string? Email)

tags = [Tag(1)]
tag = Tag(1)
numbers = [1]
acc = Account("a")
if acc.Email != null {
    if numbers.Contains(1) {
        print(acc.Email.Bytes.Count)
    }
}

if acc.Email != null {
    found = tags.Contains(tag)
    print(acc.Email.Bytes.Count)
    print(found)
}
```

Case: [null/data-text-ends-narrowing.kz](../corpus/null/data-text-ends-narrowing.kz)
```kurz
// a hole that shows a `data` value whose type declares `Text()` calls that method, so it ends what the test shows, while one whose
// type declares none runs no code of the program
data Plain(int N)

data Marked(int N) {
    pub string Text() => "marked"
}

class Account(mut string? Email)

plain = Plain(1)
marked = Marked(1)
acc = Account("a")
if acc.Email != null {
    print("{plain}")
    print(acc.Email.Bytes.Count)
    print("{marked}")
    print(acc.Email.Bytes.Count)
}
```

Case: [null/mut-parameter-assignment-ends-narrowing.kz](../corpus/null/mut-parameter-assignment-ends-narrowing.kz)
```kurz
// the parameter `s` names the caller's place, which here is the field the test read, so its assignment sets that field to null
class Account(mut string? Email) {
    pub void Drop() {
        Clear(mut Email, this)
    }
}

void Clear(mut string? s, Account a) {
    if a.Email != null {
        print(a.Email.Bytes.Count)
        s = null
        print(a.Email.Bytes.Count)
    }
}

acc = Account("a")
acc.Drop()
```

Case: [null/weak-path-after-print.kz](../corpus/null/weak-path-after-print.kz)
```kurz
// `print` runs no code of the program, but a path through a `weak` reference ends at every call and every assignment
class Owner(string Name)
class Pet(weak Owner? Keeper)

owner = Owner("Ann")
pet = Pet(owner)
if pet.Keeper != null {
    print("log")
    print(pet.Keeper.Name)
}

print(owner.Name)
```

Case: [null/nullable-field-changes.kz](../corpus/null/nullable-field-changes.kz)
```kurz
// a list or a map in a nullable field is changed by the field's name where a test showed it is not null
class Both<T>(T first) {
    mut List<T>? items = null
    mut Map<string, T>? entries = null

    pub void Fill() {
        items = [first]
        entries = Map<string, T>()
        if items != null {
            items.Add(first)
        }

        if entries != null {
            entries["a"] = first
        }
    }

    pub List<T>? Items() => items

    pub Map<string, T>? Entries() => entries
}

class Node(mut int N)

// a change that hands over no instance ends nothing a test showed of another field
class Tree(mut List<Node?> nodes, mut List<Node | int> mixed, mut Node? top) {
    pub int Fill() {
        if top != null {
            nodes.Add(null)
            nodes.Insert(0, null)
            mixed.Insert(0, 5)
            return top.N
        }

        return 0
    }
}

ones = Both(1)
ones.Fill()
print("{ones.Items()} {ones.Entries()}")
words = Both("x")
words.Fill()
print("{words.Items()} {words.Entries()}")
print(Tree([], [], Node(4)).Fill())
```

Case: [null/narrowed-field-after-unrelated-call.kz](../corpus/null/narrowed-field-after-unrelated-call.kz)
```kurz
class Account(mut string? Email)

void Note() {
    print("log")
}

acc = Account("a")
if acc.Email != null {
    n = acc.Email.Bytes.Count
    Note()
    m = acc.Email.Bytes.Count
    print(n + m)
}
```

Case: [null/narrowed-field-after-assignment.kz](../corpus/null/narrowed-field-after-assignment.kz)
```kurz
class Account(mut string? Email)

string? other = null
mut acc = Account("a")
if acc.Email != null {
    n = acc.Email.Bytes.Count
    acc.Email = other
    m = acc.Email.Bytes.Count
    print(n + m)
}
```

Case: [memory/weak-narrowed.kz](../corpus/memory/weak-narrowed.kz)
```kurz
class Owner(string Name)
class Pet(weak Owner? Keeper)

o = Owner("Ann")
p = Pet(o)
if p.Keeper != null {
    print(p.Keeper.Name)
}
```

Case: [memory/weak-narrowed-after-call-in-condition.kz](../corpus/memory/weak-narrowed-after-call-in-condition.kz)
```kurz
class Owner(string Name)
class Pet(mut weak Owner? Keeper)

bool Keep(Pet pet, Owner o) {
    pet.Keeper = o
    return true
}

p = Pet(null)
if Keep(p, Owner("Ann")) && p.Keeper != null {
    print(p.Keeper.Name)
}
```

Case: [memory/weak-narrowed-after-block-with-variable.kz](../corpus/memory/weak-narrowed-after-block-with-variable.kz)
```kurz
class Owner(string Name)
class Pet(weak Owner? Keeper)

void Show(Pet pet) {
    if pet.Keeper != null {
        if pet.Keeper.Name != "" {
            name = pet.Keeper.Name
            if name == "x" {
                return
            }
        }

        print(pet.Keeper.Name)
    }
}

o = Owner("Ann")
Show(Pet(o))
```

Case: [memory/weak-narrowed-after-block-without-variable.kz](../corpus/memory/weak-narrowed-after-block-without-variable.kz)
```kurz
class Owner(string Name)
class Pet(weak Owner? Keeper)

void Show(Pet pet) {
    if pet.Keeper != null {
        if pet.Keeper.Name == "x" {
            return
        }

        print(pet.Keeper.Name)
    }
}

o = Owner("Ann")
Show(Pet(o))
```

Case: [null/narrowed-field-by-assignment.kz](../corpus/null/narrowed-field-by-assignment.kz)
```kurz
class Account(mut string? Email)

mut acc = Account(null)
acc.Email = "x"
print(acc.Email.Bytes.Count)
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

Case: [null/assign-through-weak-call.kz](../corpus/null/assign-through-weak-call.kz)
```kurz
// the value of a write runs before the way to its place is read, and a call in it can free the instance a `weak` reference names, so
// that the write is one through a reference nothing shows not null; the call runs into a variable before the test, or the write goes
// through a strong reference, which holds the instance
class Till {
    pub mut int Count = 0
}

int Next(int n) => n + 1

till = Till()
weak Till? near = till
next = Next(4)
if near != null {
    near.Count = next
}
if near != null {
    strong = near
    strong.Count = Next(strong.Count)
}
if near != null {
    near.Count = Next(1)
}
print(till.Count)
```

Case: [null/assign-through-weak-twice.kz](../corpus/null/assign-through-weak-twice.kz)
```kurz
// each assignment ends what a test showed of a path with a `weak` reference, so that the second write behind one test is a write
// through a reference nothing shows not null; one through a strong reference is not
class Till {
    pub mut int Count = 0
    pub mut int Sum = 0
}

till = Till()
weak Till? near = till
if near != null {
    strong = near
    strong.Count = 1
    strong.Sum = 2
}

if near != null {
    near.Count = 1
    near.Sum = 2
}
print(till.Sum)
```

### N10 (decided, §4) `==` and `!=` with a nullable value

`==` and `!=` with a nullable value on either side are lifted, as C#'s are: `null` equals `null`
alone, two values compare as their types do, the `null` taken off each side first (D3, T18), so
`(int | string)? a == 1` reads an `int | string` beside an `int`, which D3 refuses, and `b == 1` is
`false` for an `int? b` that is null. `<`, `<=`, `>` and `>=` with a nullable value stay `nullable-unchecked` (N2). A test
`a == b` or `b == a`, with a nullable `a` and a `b` whose type is not nullable or that is a
variable or a path known not null at that point (N3), shows that `a` is not null where it is true,
and `a != b` or `b != a` where it is false, so `"x" == email` narrows `email` as `email == "x"`
does. That is C#'s analysis, which reads what is known of `b` at that point and not its declared
type; beside a `b` that may be null, the test shows nothing of `a`, since both can be null.

Case: [null/lifted-equality.kz](../corpus/null/lifted-equality.kz)
```kurz
int? Find(string text, string part) {
    if text == part {
        return 0
    }
    return null
}

a = Find("b", "b")
b = Find("b", "c")
print(a == 0)
print(b == 0)
print(b == null)
print(a == b)
print(b != 0)
print(b == Find("x", "y"))
```

Case: [null/order-not-lifted.kz](../corpus/null/order-not-lifted.kz)
```kurz
int? Find(string text, string part) {
    if text == part {
        return 0
    }
    return null
}

a = Find("b", "b")
print(a < 1)
```

Case: [null/equality-narrows.kz](../corpus/null/equality-narrows.kz)

### N11 (decided, §4) A nullable type parameter

`T?` of a type parameter `T` is the type that fills the parameter where that type is nullable
already, since `T??` is `T?`, as C# reads `T?` of a type parameter without a constraint that is
filled with a nullable type, `int?`: a missing value and a value that is `null` read alike. Where
the type that fills the parameter is not nullable, `T?` is that type's nullable type, so `First`
on a `List<int>` gives an `int?` and its `return null` gives `null`. C# from version 9 on differs
there: it reads `T?` of such a parameter as `T` where a value type fills it, so that `First<int>`
gives an `int`, and it refuses the `return null` of the generic function itself, whatever fills `T`
(CS0403, "Cannot convert null to type parameter 'T' because it could be a non-nullable value type";
checked 2026-10-30 by a build of `static T? First<T>(List<T> xs)` with the .NET SDK 10.0.402).

Case: [null/nullable-type-parameter.kz](../corpus/null/nullable-type-parameter.kz)
```kurz
T? First<T>(List<T> xs) {
    if xs.Count == 0 {
        return null
    }
    return xs[0]
}

mut some = List<int?>()
some.Add(7)
none = List<int?>()
mut nulls = List<int?>()
nulls.Add(null)
print(First(some))
print(First(none))
print(First(nulls))
ints = List<int>()
print(First(ints))
```
