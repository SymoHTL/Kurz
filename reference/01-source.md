# 1. Source text

### L1 (decided, §1, §8) Files

A source file has the extension `.kz`. It is read as UTF-8, and a string literal holds the code points written in it, as they are written, without normalization: the case below prints such a literal
as written, and the string cases of T15 and T16 count its characters and bytes. A file that is not valid UTF-8 is one compile error, `invalid-source`, at the line of the first bad byte; an encoded
surrogate is one, since it is not valid UTF-8. A byte-order mark at the start of the file is skipped, because some Windows editors and tools write one (against refusing the mark too, under which a
file saved with the mark does not compile; the cost is one accepted leading code point that is not part of the text). The two-byte line break that Windows editors write is read as one line break
wherever it stands, inside a `"""` block too, so the same program compiles and prints the same text whether its lines end in a line feed or in the two-byte break (against reading the two bytes as
written, under which the text of a block depends on the editor; the cost is that a literal holds the two-byte line break only through its escapes). A carriage return that no line feed follows is read
as L13 says: an ordinary character inside a literal, dropped at the end of a line of a `"""` block, and whitespace outside a literal. The error `invalid-source` has no case: the lint and every gate
read a corpus file as UTF-8, so a case that is not would be refused by the tools as they stand, and the id stands here and not in the table of chapter 12, which lists the ids cases expect. The line
break has no case either: the repository stores every file with line feeds alone, and checks them out so on every platform (`.gitattributes`, `* text=auto eol=lf`), the Windows runner of the
compiler's job included.

Case: [source/utf8-literal.kz](../corpus/source/utf8-literal.kz)
```kurz
print("aä")
```

### L2 (decided, §8) A newline ends a statement

There are no semicolons. A statement ends where its line ends.

Case: [source/newline-ends-statement.kz](../corpus/source/newline-ends-statement.kz)
```kurz
a = 1
print(a)
print(a + 1)
```

### L3 (assumed, §8, §13) Comments

`//` starts a comment that runs to the end of the line. Every sample in the record uses it. `///` starts a comment of documentation, whose
fenced blocks `kurz test` builds and runs (Y19; §13); to every other command it is a comment as any other *(assumed, §13)*.

Case: [source/comment.kz](../corpus/source/comment.kz)
```kurz
// a comment takes the rest of its line
a = 1    // also after code
print(a)
```

### L4 (decided, §8) A statement that continues on the next line

L2 has three exceptions. A statement continues on the next line while a `(` or a `[` is open; when its line ends in a binary operator, a comma or `=>`; and when the next line
starts with `.`, so that a chain of calls can be broken before the dot. Nothing else continues a statement. A block between braces holds statements of its own, each on its line,
also when the block stands inside an open bracket, as the body of a lambda does. The record marks as *(assumed)* that the `=` of an assignment counts as a binary operator here.
In detail, each a reading of one of the three exceptions: a line that starts with `?.` continues the statement as one that starts with `.` does, and empty lines and comment
lines between the statement and that line do not end it; a line break inside the braces of an `enum`, `flags` or `with` body and inside the `< >` of type arguments or type
parameters does not end the statement, as one inside parentheses does not; a line break after the `:` of a base list continues the declaration; a line that ends in the `|` of a
type or in `..` or `..<` continues on the next; and a trailing comma is accepted in an `enum` or `flags` body and between the brackets of a list (M11), and refused in the braces
of `with`, where it is `syntax` (E4). A line that starts with `.` directly followed by a digit starts a statement with a fraction literal (L11) and continues nothing.

Case: [source/type-arguments-over-lines.kz](../corpus/source/type-arguments-over-lines.kz)
```kurz
class Pair<
    A,
    B
>(A First, B Second)

mut Map<int,
    string> names = Map<
    int,
    // what each number is called
    string
>()
names[1] = "a"
names[2] = "b"
print(names.Count)

Pair<int
    , string> p = Pair<int,
    string>(2, "b")
print(p.Second)

mut rows = List<Map<int,
    string>>()
rows.Add(names)
print(rows.Count)
```
Case: [source/with-trailing-comma.kz](../corpus/source/with-trailing-comma.kz)
```kurz
data User(int Id, string Name)

a = User(1, "Ann")
b = a with { Name = "Bea", }
print(b.Name)
```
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

Case: [source/continuation.kz](../corpus/source/continuation.kz)
```kurz
int Add(int a, int b) =>
    a + b

total = 1 +
    2 +
    3
print(total)

letters = "a-b-c"
text = letters
    .Replace("-", "")
    .Substring(1, 2)
print(text)

print(Add(
    total,
    total
))
```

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

### L5 (decided, §8) No `;`

There is no `;`: not at the end of a line and not between two statements. A `;` that ends, starts or follows a statement, outside a
string and a comment, is the compile error `semicolon`, one for a run of them, and the statement after it parses on its own; a `;`
anywhere else, inside parentheses, brackets or an interpolation, or where an operand, a name, a member, a parameter or an arm is
expected, is `syntax` (E4), the three-part `for` of C8 included. A line holds one statement, and a block that is written on one line
holds at most one.

Case: [source/semicolon-inside.kz](../corpus/source/semicolon-inside.kz)
```kurz
print(1; 2)
```

Case: [source/semicolon.kz](../corpus/source/semicolon.kz)
```kurz
a = 1
print(a); print(a + 1)
```

### L6 (decided, §8) Interpolation is on in every string that is not raw, but an `asm` template

Inside a string literal that is not raw (L20), `{expression}` is replaced by the text (A2 to A15) of the expression's value.
The template of an `asm` statement is the one exception: there `{name}` names an operand (R11, §3).

Case: [source/interpolation.kz](../corpus/source/interpolation.kz)
```kurz
name = "Kurz"
count = 3
print("hello {name}")
print("{count} items")
print("next {count + 1}")
```

Case: [strings/char-in-texts.kz](../corpus/strings/char-in-texts.kz)
```kurz
// a `char` in a text stands there as its bytes in UTF-8, one to four, and the text keeps them when the variable has another character
data Mark(char Sign, int Count)

mut c = '€'
alone = "{c}"
c = 'a'
print(alone)

signs = "aé€😀"
mut all = ""
mut texts = List<string>()
mut into = TextBuilder()
for sign in signs.Chars {
    all = "{all}{sign}"
    texts.Add("{sign}")
    into.Append(sign)
}

print("{texts[0]} {texts[1]} {texts[2]} {texts[3]} {c}")
print(all)
into.AppendLine(", done")
print(into.ToString().TrimEnd())

mut around = TextBuilder("xy")
around.Insert(1, '😀')
print(around)
print(Mark('€', 2))

mut counts = Map<char, int>()
counts['€'] = 1
print(counts)
print(texts)
```

Case: [source/block-hole-literal-brace.kz](../corpus/source/block-hole-literal-brace.kz)
```kurz
// a brace in a literal inside a hole of a `"""` block is text of that literal and closes nothing
string Around(string inner) => "[{inner}]"

s = "x}y"
print("""
    open {'}'} and shut {"\{"}
    {s.Contains("}")} {r"}"}
    {Around("{"}"}")}
    """)
```

Case: [source/interpolation-in-a-hole.kz](../corpus/source/interpolation-in-a-hole.kz)
```kurz
// a string in a hole has holes of its own, and a quote or a brace in a literal of theirs closes nothing around it
name = "it's"
print("{"{name.Replace("'", "}")}"}")
print("{"<{"{name == "it's"} {'"'}b\"".Replace("\"", "'")}>"}")
```

Case: [keywords/template-holes.kz](../corpus/keywords/template-holes.kz)
```kurz
// a hole of a template's string reads a slot and a name the template declares with a format, in a string inside the hole and beside one, and in a
// string over several lines; the name before a `:` is the argument's and stays
data Named(int n) {
    pub string Text() => "n {n}"
}

keyword show <int x> {
    n = x + 1
    print("{x:D3} is {x}")
    print("[{"in {n} {"(deep {n})"}"}] {(n > 2 ? "big" : "small")}")
    print("""
          {x:D3}
          "{n}" \{
        """)
}

show 7
show 1

keyword named <int x> {
    print("{Named(n: x).Text()}")
}

named 3
```

Case: [keywords/use-in-a-hole.kz](../corpus/keywords/use-in-a-hole.kz)
```kurz
// a use of a keyword that gives a value stands in a hole of a string as it stands anywhere in an expression: with a format, in a method, among
// arguments, in a string inside the hole and in the template of another keyword
keyword twice <int n> {
    m = n
    m * 2
}

int Same(int n) => n

data P(int A) {
    pub string Text() => "P {twice A}"
}

keyword show <int x> {
    print("{twice x + 5}")
}

print("{twice 4} and {twice 6:D3}")
print(P(3).Text())
print("{Same(twice 0)} {twice 1} {"[{twice 2}]"}")
show 5
```

### L7 (assumed, §8) Escapes

Inside a string literal that is not raw (L20), `\n`, `\t`, `\"` and `\\` mean what they mean in C#, and `\{` is a brace that
does not start an interpolation. A `}` outside an interpolation is an ordinary character, and `\}` writes the same one, so
that both braces of a text may be written alike (§8, against C#, where `\}` is no escape; the cost is a second spelling of
one character). A `char` takes both, `'\{'` and `'\}'` *(assumed, §8)*. The other escapes of C#, and a backslash before any
other character, are L16.

Case: [source/escapes.kz](../corpus/source/escapes.kz)
```kurz
print("a \{b}")
print("say \"hi\"")
```

Case: [source/escape-closing-brace.kz](../corpus/source/escape-closing-brace.kz)
```kurz
print("\{ {1} \}")
print("}{'\}'}")
```

### L16 (decided, §8) The other escapes

The other escapes of C# 12 mean what they mean there: `\'`, `\0`, `\a`, `\b`, `\f`, `\r`, `\v`, `\u` followed by four hex digits, `\U` followed by eight
that name a code point up to U+10FFFF, and `\x` followed by one to four. A backslash before any other character (`\q`), or before a `u`, `U` or `x` that
is not followed by the digits it takes (`\u12`, `\xg`, `\U00110000`), is the compile error `unknown-escape`, as each is in C# 12. It was chosen against
the five that L7 had then, without `\}`, which would have put `\r` and `\0` into the library; the cost is one more thing a lexer has to carry.
*(assumed: the version; the `\e` that C# 13 added is `unknown-escape` under it)* A `\u`, `\U` or `\x` whose digits name a surrogate, U+D800 to U+DFFF,
or a value beyond U+10FFFF is `unknown-escape` too, since a string holds code points and not UTF-16 units (L1, T16); a pair of such escapes that C#
would join, `\uD83D\uDE00`, is the error at the first, and `\U0001F600` writes the code point.

Case: [source/escape-surrogate.kz](../corpus/source/escape-surrogate.kz)
```kurz
s = "\uD800"
print(s)
// a string holds code points and not UTF-16 units, so an escape that names a surrogate is the error (L16)
```

Case: [source/escapes-of-c-sharp.kz](../corpus/source/escapes-of-c-sharp.kz)
```kurz
print("\u0041\x42|\U00000043")
```

Case: [source/escape-too-short.kz](../corpus/source/escape-too-short.kz)
```kurz
print("\u12")
```

Case: [source/unknown-escape.kz](../corpus/source/unknown-escape.kz)
```kurz
print("a\q")
```

### L8 (assumed, §8) `true` and `false`

`true` and `false` are the two values of the type `bool`. `null` is covered by N1.

Case: [source/bool-literals.kz](../corpus/source/bool-literals.kz)
```kurz
yes = true
no = false
print(yes)
print(no)
```

### L9 (assumed, §8) Names

A name starts with a letter or `_` and continues with letters, digits and `_`. A letter is one of
ASCII's, `a` to `z` and `A` to `Z`: a name that holds any other character, an umlaut included, is
the compile error `syntax` (E4), and C#'s `@` names do not exist (against any Unicode letter as C#
allows, under which a Latin and a Cyrillic `a` are two names nobody can tell apart, and against
`@keyword` names, a second spelling C# has for interop, which Kurz has no rule for; the cost is that
a C# program with an umlaut in a name is edited). Upper and lower case are different. The letter
set is decided; the rest of the form, the start with a letter or `_`, the letters, digits and
`_` after it and the two cases, is the record's assumption, so the rule is assumed.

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

Case: [source/names.kz](../corpus/source/names.kz)
```kurz
total = 1
Total = 2
print(total + Total)
_count2 = 7
print(_count2)
```

Case: [source/name-non-ascii.kz](../corpus/source/name-non-ascii.kz)
```kurz
zähler = 1
print(1)
```

Case: [source/name-at.kz](../corpus/source/name-at.kz)
```kurz
@total = 1
print(1)
```

### L10 (assumed, §4) The type of an integer literal

An integer literal without a suffix has the type `int`, or `long` when its value does not fit an `int`,
or `ulong` when it does not fit a `long`, without C#'s step through `uint`; a
literal that fits no integer type is the compile error `constant-overflow` (T6). A suffix (L11) gives
the literal the type the suffix names. Where an integer type is written or expected, the literal takes
that type, as a constant does in C# (the record marks this sentence *(assumed)*, which keeps the rule
assumed), and is `constant-overflow` (T6) when its value does not fit it, `byte c = 300`, never an
`int` narrowed (T7); where the written type is no number type, `string s = 300`, the literal is
`type-mismatch` (T1), and a floating-point or `decimal` written type reaches it as L17 says. How far a
written or expected type reaches is L17, which also carries the reading that a literal which does not
fit the type it takes is that error wherever it stands.
How a literal is written is L11.

Case: [source/literal-ulong.kz](../corpus/source/literal-ulong.kz)
```kurz
print(9223372036854775808)
```

Case: [source/literal-does-not-fit.kz](../corpus/source/literal-does-not-fit.kz)
```kurz
byte c = 300
print(c)
```

Case: [source/literal-too-large.kz](../corpus/source/literal-too-large.kz)
```kurz
print(99999999999999999999)
```

Case: [source/integer-literal.kz](../corpus/source/integer-literal.kz)
```kurz
byte b = 200
long big = 5
huge = 4000000000
print(b)
print(big)
print(huge)
```

### L17 (decided, §4) How far an expected type reaches

A type that is written or expected reaches every literal of an expression that is made only of literals and the operators of T18 and T22, so `long big = 2147483647 + 1` is a `long` and not `constant-overflow` (T6); C# folds `2147483647 + 1` as an `int` and refuses it
whatever the written type, so Kurz departs from C# here. It also reaches a literal that is one operand of such an operator whose other operand has a type: with `uint u`, the `1` of `u + 1` is a `uint`, which keeps T9 out of ordinary arithmetic, and the `100` of `sbyte
low = -100` takes `sbyte` with its sign. C# converts the constant `int` instead, which Kurz cannot do across signedness (T9); this is the smallest rule that lets the cases of T3 and T9 stand. The promotion of narrow operands (chapter 3) is
for the operands of a run-time operation. A constant expression is folded in the type its literals take, one operation at a time, each operation by the rule of its own operator: under `+ - * / %` an operation whose result leaves an integer or `decimal` type is
`constant-overflow` (T6), where a floating-point one folds to its IEEE 754 value (T6), and under `+%`, `-%` and `*%` it wraps in that type (T12). So `sbyte low = -100` and `byte c = 200 + 50` compile, `byte c = 200 + 100` is the error, and so is `byte c = 200 + 100 -
100`, whose result would fit but whose first sum does not; `byte b = 255 +% 1` is `0`, and `2147483647 + 1 +% 0`, with no written type and so in `int`, is the error at the `+`. A literal that does not fit the type it takes is `constant-overflow` wherever it stands:
`byte c = 300` (L10), never an `int` narrowed (T7), and `b + 300` with a `byte` `b`, whose `300` takes `byte` by the sentence above, as much as `sum +% 300` (T28); the cost is that `b * 1000` on a `byte` is written `int(b) * 1000`.
A written conversion (T10) reaches the integer literals inside it, so `long(2147483647 + 1)` is `2147483648`, while a fraction or exponent literal inside it keeps its own type and the conversion applies to the folded value, so `float(1e300)` is
an infinity (T6) and `int(2.5)` is `2`; a `-` written directly before a literal, with no operand before the `-`, belongs to the literal, so `sbyte x = -128` and `int x = -2147483648` compile and `n-1` stays
a subtraction; a written floating-point or `decimal` type reaches integer literals too, so `double d = 1 / 2` is `0.5`, where C# divides the integers first; a fraction or exponent literal beside an operand of an integer type keeps its type, and the operand widens to it
(T8), so `b + 1.5` with a `byte` is a `double`; and literals of different types in one constant expression fold in the type `+` finds for them at run time (T8, T9), so `1 + 2.5` is `3.5`. Under a written or expected type every literal takes it first (above), so `float
f = 1 + 2.5` is `3.5` as a `float` and `float f = 1e300` is `constant-overflow` (T6), and a fraction literal under a written integer type, `int i = 1 + 2.5`, is `type-mismatch` (T1), as `string s = 300` is (L10).

Case: [types/constant-wrap-in-written-type.kz](../corpus/types/constant-wrap-in-written-type.kz)
```kurz
byte b = 255 +% 1
print(b)
```
Case: [types/constant-mixed-fold.kz](../corpus/types/constant-mixed-fold.kz)
```kurz
print(1 + 2.5)
print(10 / 4.0)
```

Case: [types/fraction-beside-narrow.kz](../corpus/types/fraction-beside-narrow.kz)
```kurz
byte b = 1
print(b + 1.5)
```

Case: [types/constant-double-division.kz](../corpus/types/constant-double-division.kz)
```kurz
double d = 1 / 2
print(d)
```

Case: [types/conversion-reaches-literals.kz](../corpus/types/conversion-reaches-literals.kz)
```kurz
print(long(2147483647 + 1))
// the target of the conversion reaches the integer literals inside it (L17), so the sum is folded as a long
```

Case: [source/literal-minimum.kz](../corpus/source/literal-minimum.kz)
```kurz
sbyte x = -128
int y = -2147483648
print(x)
print(y)
```

Case: [source/constant-intermediate-overflow.kz](../corpus/source/constant-intermediate-overflow.kz)
```kurz
byte c = 200 + 100 - 100
print(c)
// folded one operation at a time in byte (L17): 200 + 100 leaves the type before the - would bring the result back
```

Case: [source/literal-operand-too-big.kz](../corpus/source/literal-operand-too-big.kz)
```kurz
byte b = 1
print(b + 300)
// the 300 takes byte from b (L17) and does not fit it: the error, as a literal that does not fit the type it takes is wherever it stands
```

Case: [source/constant-does-not-fit.kz](../corpus/source/constant-does-not-fit.kz)
```kurz
byte c = 200 + 100
print(c)
```

Case: [source/literal-takes-operand-type.kz](../corpus/source/literal-takes-operand-type.kz)
```kurz
uint u = 5
print(u + 1)
long big = 2147483647 + 1
print(big)
```

Where a union is required, its one number case reaches a number literal as a written type does, so
`byte | string x = 5` makes the `5` a `byte`; with two or more number cases the union reaches none,
and the literal has its own type, so `long | double x = 5` and `byte | short x = 5` are
`type-mismatch`, and `short | long x = 5`, whose `int` widens into the `long` alone, is a `long`.
Its one time case reaches a duration literal, whatever number cases it has, so `int | duration d =
106752days` is `constant-overflow` (T8, which gives and their costs).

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

Case: [types/literal-into-two-cases.kz](../corpus/types/literal-into-two-cases.kz)
```kurz
long | double x = 5
match x {
    long n => print("long {n}")
    double d => print("double {d}")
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

Case: [values/list-literal-byte-overflow.kz](../corpus/values/list-literal-byte-overflow.kz)
```kurz
Bytes b = [1, 300]
print(b.Count)
```

Case: [values/list-literal-bytes.kz](../corpus/values/list-literal-bytes.kz)
```kurz
Bytes b = [104, 105]
print(string.FromUtf8Lossy(b))
List<long> big = [2147483647 + 1]
print(big)
```

Case: [types/conditional-literal-reach.kz](../corpus/types/conditional-literal-reach.kz)
```kurz
// an integer literal beside a `uint` side takes `uint`, as a literal operand does, so the conditional is a `uint`
uint u = 7
x = u > 1 ? 1 : u
uint y = x
print(y)
```

Case: [types/conditional-argument-overflow.kz](../corpus/types/conditional-argument-overflow.kz)
```kurz
void Small(byte b) => print(b)

n = 2
// the literal is read under the parameter's type, as `Small(300)` is
Small(n == 1
    ? 1 : 300)
```

Case: [types/conditional-byte-reach.kz](../corpus/types/conditional-byte-reach.kz)
```kurz
// an integer literal beside a `byte` side takes the `byte`'s type, as a literal operand does, and 300 does not fit it
byte b = 2
print(b > 1 ? 300 : b)
```

### L11 (decided, §4) Number literals

Number literals take every form C# gives them: decimal digits; hexadecimal digits after `0x` or `0X` and binary digits after
`0b` or `0B`, where `_` may also stand directly after the prefix (`0x_FF`); `_` between digits, which changes nothing; a
fraction after a `.`, with or without digits before it (`.5`), and an exponent after `e` or `E` (`1e3`, `2.5E-3`), each of which
makes a literal without a suffix a `double`; and the suffixes of C# (`L`, `U`, `UL` in either order, `f`, `d`, `m`), each letter
in upper or lower case, so `7uL` is a `ulong` and `1e3f` a `float`, with the meaning they have there, except that a suffix
holding a lower-case `l` is the compile error `syntax` (E4), because `1l` reads as `11`, where C# only warns (against the forms
listed before this round alone, under which `1e-9` is written out in full; the cost is that the lexer is C#'s). An integer
suffix after a fraction or an exponent, `1.5U`, is no form C# gives, so it is `syntax` (E4). A floating-point literal whose
value lies outside its type's range, `1e400`, is `constant-overflow`, and one that rounds to zero or a subnormal is that value
(T6).

Case: [source/exponent-literal-too-large.kz](../corpus/source/exponent-literal-too-large.kz)
```kurz
x = 1e400
print(x)
// a literal outside the range of the type it takes is the error whatever that type (T6, L11); a floating-point expression that overflows would fold to an infinity instead
```

Case: [source/number-literal-fraction-suffix.kz](../corpus/source/number-literal-fraction-suffix.kz)
```kurz
x = 1.5U
print(x)
```

Case: [source/number-literal-ul-suffix.kz](../corpus/source/number-literal-ul-suffix.kz)
```kurz
x = 1ul
print(x)
// a suffix with a lower-case l is syntax (L11), since 1l reads as 11; the other letters take either case
```

Case: [source/number-literal-suffix-cases.kz](../corpus/source/number-literal-suffix-cases.kz)
```kurz
print(1L)
print(1UL)
print(7uL)
```

Case: [source/number-literals.kz](../corpus/source/number-literals.kz)
```kurz
print(0xFF)
print(0b101)
print(1_000_000)
print(4_000_000_000L)
half = 0.5
print(half < 1.0)
```

Case: [source/number-literal-forms.kz](../corpus/source/number-literal-forms.kz)
```kurz
print(1e3 == 1000.0)
print(2.5E-3 == 0.0025)
print(0x_FF)
print(0b_101)
print(1.5e2 == 150.0)
print(7u)
print(0XFF)
print(0B11)
print(.5)
```

Case: [source/number-literal-l-suffix.kz](../corpus/source/number-literal-l-suffix.kz)
```kurz
x = 1l
print(x)
```

### L12 (decided, §8) Reserved words

Only the core words are reserved: the words that the language itself uses as syntax, such as `if`,
`match`, `mut`, `data` and `class`. Using one as a name is the compile error `reserved-word`. A
user-defined keyword (record, section 9) is reserved in the files that import it and is an ordinary
name in every other file. The core words are listed in L18. A core word used as a name reports the
one error at its declaration, and a use of it afterwards none; a core word where an expression
stands, `print(if)`, an untyped lambda parameter that is a core word, `by => by.Id`, and a core word
as the name of a named argument, `f(by: 1)`, are `syntax` (E4), where the typed parameter `(int by)`
is `reserved-word`; and `match` starts a match when a token that can start a value follows it, and is
read as a name otherwise, so `match.Add(1)` and `print(match)` parse as a call and a name, with the
`reserved-word` error at the declaration of that name, or `unknown-name` (V10) where none declared
it.

Case: [source/core-word-in-expression.kz](../corpus/source/core-word-in-expression.kz)
```kurz
print(if)
```

Case: [source/reserved-word.kz](../corpus/source/reserved-word.kz)
```kurz
data Job(int match)

print(Job(1) == Job(2))
```

### L18 (decided, §8) The list of core words

The core words are the words this reference uses as syntax, and the list is closed here: `if`, `else`, `match`, `for`, `in`, `while`, `break`,
`continue`, `return`, `throw`, `mut`, `data`, `class`, `interface`, `enum`, `flags`, `with`, `equal`, `by`, `pub`, `prot`, `static`, `this`,
`virtual`, `override`, `weak`, `raw`, `use`, `void`, `true`, `false` and `null`, plus the words the parts outside this reference add, each
listed where that part is specified. It was chosen against the keywords of C#, which would take `goto`, `unsafe` and `checked` from programs
for nothing; the cost is that the list has to be kept. Four words came to the list afterwards: `equal` and `by` are core words by K8,
`this` is the call of the primary constructor (K14) and `virtual` the marker of K7 (both). The names of the built-in types are core words as
well (L19). `asm` and `naked`, which R11 and R12 use as syntax, and `extern`, which the boundary with C uses (§2, §13, R16, R17), are core
words too, and `out`, `inout`, `lateout`, the register classes and `clobber_abi`, the other words of an `asm`'s operands (R11), are words
inside an `asm` alone (§3), as are `inlateout`, `const`, `sym`, `label` and `options` *(assumed: as §3 marks them)*; `in` is a core word
already. `thread` is a word only before `static` in R13's declaration and a name everywhere else (§3). `closed` is a word only right before
`class`, `data` or `interface` (K21) and a name everywhere else (§4). `union` is a word only at the start of a declaration of a named union,
before its name (D22), and a name everywhere else, as `thread` is before `static` (§4, against a core word). The word `union` stands at the
start of its line or after a `pub` there (§4, against each under Open), and the parentheses after the name list types
alone, a case being a type and a parameter a type and a name, so that a line whose parentheses hold a parameter or nothing, `union Make(int v)
=> union(v)` or `union Pet() => union(2)`, declares a function whose type is named `union` (§4, against a refusal before `(`, at the cost of a
rule, an id and a program that names a type `union` broken; the cost is a reader who may take such a line for a union of no cases). Parentheses
that hold a type alone first and a parameter after it make the line a named union, and ones that hold a parameter first make it a function, the
later item being text no rule gives a meaning there, `syntax` (E4) *(assumed, §4: the build's reading)*. `const` is a
word only before the type of a type parameter that holds a constant (T35) and before `assert(` at the start of a statement, where `assert` is a
word too (T37), but not where the `)` that closes that `(` is followed by `=>` or `{`, the shape of a function's body, so that `const
assert(int x) => const(x)` declares a function named `assert` whose type is named `const` (§4), while an `=>` or a `{` on the next line after
that `)` makes no function *(assumed, §4: the line ends at the `)`, L2)*, beside the words of an `asm`, and both are names everywhere else
*(assumed, §4: as `thread` is before `static`)*. `Ptr` and `SizeOf`, which R14 uses as syntax, are core words too (§3). `as` is a word of a
`use` line alone, after the folder it renames (F10), and a name everywhere else *(assumed, §13)*. `internal`, which F9 uses as syntax for a
member visible to its folder (§8), is a core word too *(assumed, §8: as C# reserves it)*. `base` is a word right after a constructor's `:`
(K14) and a name everywhere else (§4). `actor`, `spawn` and `send`, which chapter 19 uses as syntax, are core words too (U1). `when` is a word
behind a case of a function's result, before the condition of the case (O12), and among the clauses after the parameters of a method (U67), and
is no name behind the `)` of a declaration, where the words of its clauses stand; it is a name everywhere else *(assumed, §5 and §6: as
`thread` is before `static`)*. `without` and `deadline` are words only where the two stand before a `{` at the start of a statement (U70), and
names everywhere else *(assumed, §6: as `within` is)*. `lend` is a word only between `attempt` and a name with a `{` after it (U71), and `fail`
only where a name that ends its statement follows it (U72), and both are names everywhere else *(assumed, §6: as `within` is)*. `pure` is a
word before a function type and before a function alone (F19), and a name everywhere else *(assumed, §12: as `closed` is)*, and so is `vouch`
right before that `pure`, beside its place before a call that waits (U58). `impl`, the word of an `impl` block (K21), is a core word too
*(assumed, §4: as `equal` and `by` became with their clause)*. `test`, `check`, `mock` and `advance`, which chapter 20 uses as syntax, are
words only where its forms stand, `check(x)` among them, and names everywhere else, a variable named so among them, but for a call of a
variable named `check` or `advance` at the start of a statement, which is the statement, as every other `const assert(` there is, so that a
function value so named is not called there and `check x = 1` is a `check` with `= 1` after it, `syntax` (Y1; §11, assumed there: a reading
of the build, for `advance(d)` and the declaration; for `check(x)` §11, said it back stands).

Case: [source/core-word-as-name.kz](../corpus/source/core-word-as-name.kz)
```kurz
equal = 1
print(equal)
```

Case: [source/core-word-naked.kz](../corpus/source/core-word-naked.kz)
```kurz
naked = 1
print(naked)
```

Case: [source/thread-as-name.kz](../corpus/source/thread-as-name.kz)
```kurz
thread = 1
print(thread)
```

Case: [source/closed-as-name.kz](../corpus/source/closed-as-name.kz)
```kurz
closed = true
print(closed)
```

Case: [source/union-as-name.kz](../corpus/source/union-as-name.kz)
```kurz
union = 1
print(union)
```

Case: [source/union-as-type-name.kz](../corpus/source/union-as-type-name.kz)
```kurz
data union(int V)

union Make(int v) => union(v)

union Pet() => union(2)

print(Make(1))
print(Pet())
```

Case: [source/core-word-sizeof.kz](../corpus/source/core-word-sizeof.kz)
```kurz
SizeOf = 1
print(SizeOf)
```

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

Case: [source/test-words-as-names.kz](../corpus/source/test-words-as-names.kz)
```kurz
test = 1
check = 2
mock = 3
advance = 4
print(test + check + mock + advance)
```

Case: [source/check-call-is-the-statement.kz](../corpus/source/check-call-is-the-statement.kz)
```kurz
// `check(x)` at the start of a statement is the statement, a `check` of `(x)`, so that the function value the variable
// `check` holds is not called there, and is called by another name
check = (bool b) => print("called {b}")
check(true)
f = check
f(false)
```

Case: [source/check-before-bracket-and-dot.kz](../corpus/source/check-before-bracket-and-dot.kz)
```kurz
// before `[` and `.` at the start of a statement the word `check` is a name, so that a variable named so keeps its meaning there
mut check = [1, 2, 3]
check[0] = 7
check.Add(4)
print(check[0])
print(check.Count)
```

Case: [source/test-and-mock-as-type-names.kz](../corpus/source/test-and-mock-as-type-names.kz)
```kurz
// `test` before `cluster` and `=`, and `mock` before a name and `=`, start declarations of variables whose types are named so
data test(int N)
data mock(int N)

test cluster = test(1)
mock x = mock(2)
print(cluster.N + x.N)
```

Case: [source/check-declaration-is-a-check.kz](../corpus/source/check-declaration-is-a-check.kz)
```kurz
// `check` before a name at the start of a statement is the statement, so that a declaration of a variable whose type is
// named `check` is a `check` of `x` with `= check(1)` after it
data check(int N)

check x = check(1)
print(x.N)
```

### L19 (decided, §8) The names of the built-in types are core words

The names of the built-in types are core words beside L18's list: `sbyte`, `byte`, `short`, `ushort`, `int`, `uint`, `long`,
`ulong`, `float`, `double`, `decimal`, `bool`, `string`, `char`, `duration`, `timestamp`, `longduration`, `longtimestamp` and
`instant`; `longduration` and `longtimestamp` are T29's names, which T29 marks as assumed, and
`instant` is T36's, the built-in type of the monotonic clock (§12, the monotonic clock). Using one as a
name is `reserved-word` (L12), as it is in C# for the first fourteen, which are keywords there; the five time types C# does not
reserve. It was chosen against ordinary names that a declaration hides in its block, under which `long(x)` (T10) would have two
readings in one program; the cost is that nothing can be called `string`, and that a ported program with a local called
`duration` or `timestamp` has to rename it.

Case: [source/type-name-as-name.kz](../corpus/source/type-name-as-name.kz)
```kurz
int = 1
print(1)
```

Case: [source/instant-as-name.kz](../corpus/source/instant-as-name.kz)
```kurz
int instant = 1
print(instant)
```

### L13 (decided, §8) A string over several lines

A string that holds line breaks is written as a raw string literal is in C# 11. It opens with `"""` at the end of a line and closes with `"""` on a line of its own. The text starts on the line after the opening
and ends before the closing line; neither of those two line breaks belongs to it. The indentation of the closing line is removed from every line of the text. A line of the text that does not start with that
indentation is the compile error `block-indentation`; a line that holds only whitespace is exempt and is an empty line of the text, as in C# 11. An ordinary literal ends on the line it starts on. `"""` opens a
block only at the end of a line: `"""abc"""` on one line, text after an opening `"""` and text before a closing one are the compile error `syntax` (E4) (against a one-line form holding `abc`, in which a `"` is an
ordinary character, as C# 11 has it, and against an id of its own for the malformed shapes; what the one-line form would buy, a `"` without a backslash, the escape of L7 gives). What `{` and `\` mean inside the
block is L15; the cases hold neither. Only characters other than whitespace count as text beside a `"""`, as in C# 11: trailing spaces after the opening and the indentation before the closing are no error. Code
may follow the closing `"""` on its line, `""")` closing a call, as C# 11 allows: "on a line of its own" is about what stands before it. There is no
block that opens with four or more quotes, which C# 11 allows: `""""` at the end of a line is `syntax` (E4). A lone carriage return, one that no line feed follows, is an ordinary character inside a literal, except
at the end of a line of the block, where every trailing one is dropped with the line's end, and whitespace outside a literal, so a file whose lines end in a carriage return alone is one line, which does not
compile as its writer meant; the cost is nothing, since no current editor writes those line ends.

Case: [source/multi-line-string-four-quotes.kz](../corpus/source/multi-line-string-four-quotes.kz)
```kurz
text = """"
    abc
    """"
print(text)
```

Case: [source/multi-line-string-in-call.kz](../corpus/source/multi-line-string-in-call.kz)
```kurz
print("""
    hello
    """)
// code may follow the closing quotes on their line (L13): the ) closes the call
```

Case: [source/multi-line-string.kz](../corpus/source/multi-line-string.kz)
```kurz
text = """
    SELECT name
      FROM users
    """
print(text)
```

Case: [source/multi-line-string-indentation.kz](../corpus/source/multi-line-string-indentation.kz)
```kurz
text = """
        SELECT name
    FROM users
        """
print(text)
```

Case: [source/multi-line-string-one-line.kz](../corpus/source/multi-line-string-one-line.kz)
```kurz
text = """abc"""
print(text)
```

Case: [source/multi-line-string-blank-line.kz](../corpus/source/multi-line-string-blank-line.kz)
```kurz
text = """
    a
  
    b
    """
print(text)
```

Case: [keywords/template-holes.kz](../corpus/keywords/template-holes.kz)

### L14 (decided, §4) Literals with a unit

A number directly followed by a unit is a duration or a size. The list of units is fixed: `ns`, `us`, `ms`, `s`, `min`, `h` and
`days` make a duration (T13), `ns` and `us`, against the units as they were, under which the units that the text of a duration
(A12) writes below a millisecond were no units of a literal; `kb`, `mb` and `gb` make a number of bytes, an integer literal (L10)
in steps of 1024. The number is a decimal integer or a decimal fraction in the forms of L11, `.5h` included, with `_` between its
digits: `1.5s` is 1500 ms, `0.5h` is 30 min and `1.5kb` is 1536. A fraction that does not fall on a whole nanosecond, or on a whole
byte before `kb`, `mb` and `gb`, is the compile error `inexact-literal`; a hexadecimal, a binary or a suffixed literal before a
unit is `syntax` (E4) (against a decimal integer alone, under which one and a half seconds is written `1500ms`; the cost is a row
in the error table and a decimal-to-nanosecond conversion in the compiler). The type of a duration literal is T29's. A number with
an exponent (L11) before a unit is `syntax` as well, since the number is a decimal integer or a decimal fraction and nothing else;
and the unit is read before any suffix of L11, the longest unit that matches, so `1ms` is a millisecond and not `1m` followed by
`s`, and only a suffix the writer spells before a unit, `1Ums`, is `syntax`.
By that reading `1us` is a microsecond and not `1u` followed by `s`.

Case: [source/unit-literal-micro.kz](../corpus/source/unit-literal-micro.kz)
```kurz
print(250us)
print(1500ns)
print(0.5us)
print(1us)
```

Case: [values/text-duration-sub-millisecond.kz](../corpus/values/text-duration-sub-millisecond.kz)
```kurz
print(1.00025s)
print(0.0000015s)
// with no formatting chosen, the remainder below a millisecond shows in microseconds and nanoseconds (A12)
```

Case: [source/unit-literal-inexact-bytes.kz](../corpus/source/unit-literal-inexact-bytes.kz)
```kurz
print(1.3kb)
```

Case: [source/unit-literal-exponent.kz](../corpus/source/unit-literal-exponent.kz)
```kurz
print(1e3ms)
```

Case: [source/unit-literals.kz](../corpus/source/unit-literals.kz)
```kurz
print(2kb)
print(1mb)
```

Case: [source/unit-literal-fraction.kz](../corpus/source/unit-literal-fraction.kz)
```kurz
print(1.5s)
print(0.5h)
print(1.5kb)
```

Case: [source/unit-literal-inexact.kz](../corpus/source/unit-literal-inexact.kz)
```kurz
print(0.0000000001s)
```

Case: [source/unit-literal-hex.kz](../corpus/source/unit-literal-hex.kz)
```kurz
print(0x10ms)
```

### L15 (decided, §8) What is special inside a `"""` block

Inside a `"""` block (L13) that is not raw (L20), `{expression}` is replaced (L6) and `\` starts an escape (L7), as in
every other literal. A brace that starts no interpolation is written `\{`. This is where the block leaves the raw
string of C#, which never treats `\` as an escape and replaces `{expression}` only when it is marked with `$`. A `"`
inside the block is an ordinary character, as it is there, and needs no `\`. A literal inside `{expression}` is read
as in the hole of any other string, and a `}` in it closes nothing *(assumed)*.

Case: [source/block-hole-literal-brace.kz](../corpus/source/block-hole-literal-brace.kz)

Case: [source/multi-line-string-interpolation.kz](../corpus/source/multi-line-string-interpolation.kz)
```kurz
table = "users"
text = """
    \{ "table": "{table}" }
    a\\b
    """
print(text)
```

### L20 (decided, §8) Raw literals

A raw literal, `r"\d{2,4}"`, holds its text as it is written, with no escape and no interpolation, as
Rust's raw string literal does: `\` and `{` are ordinary characters in it. `r#"say "hi""#` holds a `"`:
the literal opens with `r`, one or more `#` and a `"`, and closes at a `"` followed by as many `#`. A raw
block stands beside the `"""` block, with no escape and no interpolation in its text (§8...\""): it opens
with `r"""` at the end of a line and takes every rule of L13. Every literal that is not raw keeps its
escapes (L7, L16) and its interpolation (L6, L15). A raw literal takes at most 255 `#`, as Rust's lexer
does; it ends on the line it starts on, as an ordinary literal does (L13), and one that does not is
`syntax` (E4); a raw block has no `#` form, and one of a wrong shape is the error L13 gives that shape;
an `r` directly before `"`, or before `#` and a `"`, starts a raw literal wherever a name could start;
and a raw literal stands wherever a literal does, an interpolation's hole (L6) and an `asm` template
(R11) among them, where its `{name}` names an operand as in any template. *(assumed, §8: the spelling
`r"""` and the rules of L13 for the raw block, the count of `#`, the end on its line, no `#` form of the
block, the `r` and where a raw literal stands)*

Case: [source/block-hole-literal-brace.kz](../corpus/source/block-hole-literal-brace.kz)

Case: [source/raw-literal.kz](../corpus/source/raw-literal.kz)
```kurz
print(r"\d{2,4}")
print(r"a\nb\tc")
print(r#"say "hi""#)
print(r##"a "# b"##)
print(r"" == "")
```

Case: [source/raw-block.kz](../corpus/source/raw-block.kz)
```kurz
text = r"""
    { "pattern": "\d+" }
      {indented}
    """
print(text)
```

Case: [source/raw-in-interpolation.kz](../corpus/source/raw-in-interpolation.kz)
```kurz
print("got {r"a\"}")
```

Case: [source/raw-literal-unclosed.kz](../corpus/source/raw-literal-unclosed.kz)
```kurz
print(r"abc)
```

Case: [source/raw-hash-unclosed.kz](../corpus/source/raw-hash-unclosed.kz)
```kurz
print(r#"a"b")
```

Case: [source/raw-block-one-line.kz](../corpus/source/raw-block-one-line.kz)
```kurz
text = r"""abc"""
print(text)
```
