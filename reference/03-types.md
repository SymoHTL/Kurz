# 3. Types and numbers

### T1 (decided, §4) Static types, inferred

Every variable has one type, fixed when it is declared. Without a written type it is the type of
the first value. Using a value where another type is required is the compile error
`type-mismatch`.

Case: [types/inferred.kz](../corpus/types/inferred.kz)
```kurz
mut x = 1
x = "one"
print(x)
```

Case: [values/list-literal-item-mismatch.kz](../corpus/values/list-literal-item-mismatch.kz)
```kurz
List<int> xs = [
    1, "a",
]
print(xs.Count)
```

Case: [functions/default-of-type-parameter-mismatch.kz](../corpus/functions/default-of-type-parameter-mismatch.kz)
```kurz
T Or<T>(T value, T other = 5) => value

print(Or(3))
```

### T2 (decided, §4) Number types

The integer types are `sbyte`, `byte`, `short`, `ushort`, `int` (32 bits), `uint`, `long` (64 bits) and `ulong`.
The others are `float`, `double` and `decimal`. Each has the size its name has in C#. C#'s `nint` and `nuint`
are not among them: a size or an index is an `int` or a `long` (against pointer-sized types whose width follows
the target, under which `constant-overflow` (T6) would depend on the target and a value of that type could not
be sent between machines without naming a width; the cost is that ported interop code writes `long`). Each
number type has C#'s `MaxValue` and `MinValue`, its largest and its smallest value: the ends of an integer
type's range (T3), an unsigned type's `MinValue` 0, the largest finite `float` or `double` and its negation, and
`decimal`'s (§4). *(assumed, §4: that each is a constant of the type whose member it is, `int.MaxValue` an
`int` and `ulong.MaxValue` a `ulong`, which folds as a literal does (T6), and stands where a constant does, a
parameter's default (F12) among them)* A limit of `float` or `double` in a constant expression whose result
leaves the type's range folds to the value IEEE 754 gives it, an infinity or NaN among them, as every
floating-point constant expression does and as C# folds it, so that `double.MaxValue * 2` is an infinity where
`int.MaxValue * 2` is `constant-overflow` *(assumed, §4: T6's fold for a limit, which rests on the reading of
each limit as a constant that folds as a literal does)*. Another type has no such limits: a member of a type's
name that it does not have is `unknown-name`, as any such member is.

Case: [types/number-limits.kz](../corpus/types/number-limits.kz)
```kurz
print(sbyte.MaxValue)
print(sbyte.MinValue)
print(byte.MaxValue)
print(byte.MinValue)
print(int.MaxValue)
print(int.MinValue)
print(ulong.MaxValue)
print(long.MinValue)
print(float.MaxValue)
print(double.MinValue)
print(decimal.MaxValue)
```

Case: [types/number-limit-default.kz](../corpus/types/number-limit-default.kz)
```kurz
void Show(int n = int.MaxValue) {
    print(n)
}

Show()
Show(5)
```

Case: [types/number-limit-infinity.kz](../corpus/types/number-limit-infinity.kz)
```kurz
print(double.MaxValue * 2)
print(double.MinValue * 2)
```

Case: [types/number-limit-unknown.kz](../corpus/types/number-limit-unknown.kz)
```kurz
print(bool.MaxValue)
```

Case: [types/long.kz](../corpus/types/long.kz)
```kurz
long big = 2147483647
print(big + 1)
```

### T3 (decided, §4) Signed and unsigned

`sbyte`, `short`, `int` and `long` are signed. `byte`, `ushort`, `uint` and `ulong` are unsigned.

Case: [types/unsigned.kz](../corpus/types/unsigned.kz)
```kurz
uint big = 4000000000
ulong most = 18446744073709551615
sbyte low = -100
print(big)
print(most)
print(low)
```

### T4 (decided, §4) Overflow wraps in a release build

Integer arithmetic that leaves the range of its type wraps around silently. A project keeps T5's
checks in its release build by a setting in its `project.kz` (§4) *(assumed, §4: the name
`overflow-checks`, and the whole program, its packages among it)*; a case of the corpus has no
`project.kz` and takes the default.

Case: [types/overflow-release.kz](../corpus/types/overflow-release.kz)
```kurz
mut int x = 2147483647
x = x + 1
print(x)
```

### T5 (decided, §4) Overflow throws in a test build

The same arithmetic raises the exception `overflow` in a test build (E3).

Case: [types/overflow-test.kz](../corpus/types/overflow-test.kz)
```kurz
mut int x = 2147483647
x = x + 1
print(x)
```

### T6 (decided, §4) A constant that overflows is an error

An expression made only of literals whose result leaves the range of its type is the compile error `constant-overflow`, and so is one with a
`MaxValue` or a `MinValue` (T2) among them, `int.MaxValue + 1` *(assumed, §4, issue K626: that each is a constant)*. Under
`+%`, `-%` and `*%` (T12) such an expression folds to the wrapped value instead, as the operator promises for every value: `2147483647 +% 1` is
`-2147483648`. A conversion (T10) to an integer type written on a constant that does not fit its target, `byte(300)`, is `constant-overflow`, as C#
refuses a constant cast that does not fit (against both being `constant-overflow`, under which a checksum written on literals does not compile, and
against both computing, under which `byte(300)` is `44` and a value is lost without a word, which T20 refuses when the program runs; the cost is a
constant folder that knows two kinds of operator). Each operator of a constant expression folds by its own rule, and the written or expected type
reaches the fold (L17): `2147483647 + 1 +% 0` is `constant-overflow` at the `+`, and `byte b = 255 +% 1` is `0`. An overflowing constant expression
is the error for the integer types and `decimal` alone: one of `float` or `double` folds to the value IEEE 754 gives it, an infinity or NaN
included, as C# folds it (T25). A literal whose value lies outside the range of the type it takes is the error whatever that type, a duration (T29)
included: `1e400` or `3.5e38f` is `constant-overflow`, as C# refuses such a literal, and one that rounds to zero or to a subnormal is that value, as
there (L11). A constant fits the target of a written integer conversion when its value, the fraction dropped, lies in the target's range: `int(2.5)`
is `2`, and `int(1e10)`, `int(1.0 / 0.0)` and a NaN are `constant-overflow`. A
written conversion to a floating-point type folds as IEEE 754 has it, to an infinity beyond the range and with rounding, never the error:
`float(1e300)` is an infinity. A constant expression of a time type (T13, T29), which counts nanoseconds in an integer, is the error as an integer
one is; a written conversion to `decimal` fits when the value, rounded to `decimal`'s precision, lies in its range, and `decimal(1e30)` is
`constant-overflow`.

Case: [source/exponent-literal-too-large.kz](../corpus/source/exponent-literal-too-large.kz)
```kurz
x = 1e400
print(x)
// a literal outside the range of the type it takes is the error whatever that type (T6, L11); a floating-point expression that overflows would fold to an infinity instead
```
Case: [types/conversion-float-infinity.kz](../corpus/types/conversion-float-infinity.kz)
```kurz
f = float(1e300)
print(f == f * 2)
```

Case: [types/constant-wrap-in-written-type.kz](../corpus/types/constant-wrap-in-written-type.kz)
```kurz
byte b = 255 +% 1
print(b)
```

Case: [types/constant-overflow.kz](../corpus/types/constant-overflow.kz)
```kurz
x = 2147483647 + 1
print(x)
```

Case: [types/constant-wrap.kz](../corpus/types/constant-wrap.kz)
```kurz
print(2147483647 +% 1)
```

Case: [types/constant-conversion-overflow.kz](../corpus/types/constant-conversion-overflow.kz)
```kurz
print(byte(300))
// 300 lies outside the range of byte, so the written conversion of the constant is the error (T6)
```

Case: [types/number-limit-overflow.kz](../corpus/types/number-limit-overflow.kz)
```kurz
print(int.MaxValue + 1)
```

### T7 (decided, §4) No implicit narrowing

Putting a value of a wider integer type into a narrower one without a conversion (T10) is the
compile error `narrowing-conversion`. The id says "conversion" because the null chapter calls a
checked nullable value "narrowed" (N3), and the two have nothing to do with each other.

Case: [types/narrowing.kz](../corpus/types/narrowing.kz)
```kurz
long big = 5
int small = big
print(small)
```

Case: [types/lambda-after-the-seed.kz](../corpus/types/lambda-after-the-seed.kz)
```kurz
// the seed `0` makes `A` an `int` before the lambda is read, so the `long` its body gives does not fit; `0L` does
A Fold<T, A>(List<T> items, A seed, (A, T) => A next) {
    mut sum = seed
    for item in items {
        sum = next(sum, item)
    }
    return sum
}

sizes = [5L, 7L]
print(Fold(sizes, 0, (sum, size) => sum + size))
```

Case: [values/list-literal-item-fixes.kz](../corpus/values/list-literal-item-fixes.kz)
```kurz
List<T> Pair<T>(T a, List<T> b) => b

x = 5
r = Pair(1L, [x])
print(r)
```

Case: [classes/static-narrowing.kz](../corpus/classes/static-narrowing.kz)
```kurz
class Level {
    pub static byte Small = Wide
    pub static int Wide = 7
}

print(Level.Small)
```

### T8 (decided, §4) Implicit widening

A value of a narrower integer type becomes a wider one without a word when the wider type holds
every value of the narrower: within one signedness, and across it where C# widens (T23).

Case: [types/widening.kz](../corpus/types/widening.kz)
```kurz
int small = 5
long big = small
print(big)
```

A constant that a copy passes on to a type parameter holding a constant of a wider integer type widens the same way
(§4). *(assumed, §4: one passed on to a narrower type is `type-mismatch` (T1), as T35 reads a value of a type that
does not widen where a constant stands)*

Case: [types/const-parameter-widening.kz](../corpus/types/const-parameter-widening.kz)
```kurz
void Wide<const long W>() {
    print(W + 1)
}

void Pass<const int L>() {
    Wide<L>()
}

Pass<7>()
```

Case: [types/const-parameter-narrowing.kz](../corpus/types/const-parameter-narrowing.kz)
```kurz
void Narrow<const int N>() {
    print(N)
}

void Pass<const long L>() {
    Narrow<L>()
}

Pass<7>()
```

Where a union is required (D9), a value that is no case of it stands there when it widens into
exactly one of its cases: a `byte` stands where `int | string` is required. One that would widen
into two of them, a `byte` where `short | int` is required, is the compile error `type-mismatch`
(T1), and a conversion (T10), `short(b)`, picks the case, as one picks the function of a call that
fits two through widening (F13). It was chosen against the narrowest case, under which the `byte`
becomes a `short` by C#'s better-conversion rule, and against no widening into unions, under which
the value must be one of the cases exactly, as Rust widens nothing implicitly; the cost is a
conversion at such places. A value that is one of the cases is that case, and no other fit by
widening or derivation is looked for, so a `short` where `short | int` is required is a `short`, and
so is a `data` value (D9). It was chosen against two fits being `type-mismatch` even beside an exact
case, under which a `User` where `User | Person` is required, with `User : Person`, is
`type-mismatch` too; C#'s better-conversion rule prefers the identity conversion, and Rust has only
the exact fit; the cost is that adding a case to a union can change without a word which case an
existing value goes to, as a `byte` goes to `int` where `int | string` is required and to `byte`
where `int | string | byte` is, while under the alternative that addition is a compile error.
A value that would go to two cases by
deriving from them is `type-mismatch` too (D9).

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

A literal where a union is required whose cases it would widen into twice has its own type (L10),
`int` for `5`, so `long | double x = 5` is `type-mismatch`, and `5L` or `5.0` picks the case, as a
literal argument has its own type for the choice between functions (F14), so that the case does not
depend on the order the cases are written in. It was chosen against the first case in the written
order that can hold it, as a written or expected type reaches a literal (L17), under which the case
depends on the order and on the value; the cost is a suffix at such places.

Case: [types/literal-into-two-cases.kz](../corpus/types/literal-into-two-cases.kz)
```kurz
long | double x = 5
match x {
    long n => print("long {n}")
    double d => print("double {d}")
}
```

A union with exactly one number case, a case of a number type (T2: an integer type, `float`,
`double` or `decimal`), reaches a number literal, an integer literal or one with a fraction or an
exponent (L10, L11), as a written type does (L17), so `byte | string x = 5` makes the `5` a `byte`;
where it has two or more number cases the literal has its own type, which goes to a case as a value
does, so `short | long x = 5`, whose `int` widens into the `long` alone, is a `long`, while `byte |
short x = 5`, whose `int` widens into neither case, is `type-mismatch` too, and `byte(5)` picks the
case. It was chosen against every number case the literal fits reaching it, with two fits the
error, under which `byte | short x = 300` is a `short` and the case depends on the literal's value,
and against the literal's own type even beside one number case, under which `byte | string x = 5`
needs a conversion; the cost is a conversion at such places, as for a literal whose own type would
widen into two cases.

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

The union's one time case, a case of a time type (`duration`, `timestamp`, `longduration` or
`longtimestamp`: T13, T29), reaches a duration literal (L14) as a written type does, whatever number
cases the union has, so `int | duration d = 5days` makes the literal a `duration` and `int |
duration d = 106752days` is `constant-overflow` (T29); with two or more time cases the literal keeps
its own type, a `duration`, or a `longduration` when its value does not fit one (T29). It was chosen
against the literal's own type always, under which `duration | string d = 106752days` is
`type-mismatch`; the cost is the same conversion at such places as for a number literal.

Case: [types/literal-one-time-case.kz](../corpus/types/literal-one-time-case.kz)
```kurz
int | duration d = 106752days
match d {
    int n => print("int {n}")
    duration t => print("duration {t}")
}
```

Case: [values/list-beside-a-list-of-another-type.kz](../corpus/values/list-beside-a-list-of-another-type.kz)
```kurz
// a list literal beside a list of another type of item is read with that type, and so is a lambda beside a function
xs = [1.5]
i = 3
ys = [xs, [i]]
print(ys[1][0])
print(ys.Count)
f = (int a) => a
fs = [f, a => a + i]
print(fs[1](4))
```

### T23 (decided, §4) Widening across signedness and into floating-point

As in C#: an unsigned type widens into every signed type that holds all its values, so `byte`
becomes `short`, `int` and `long`, `ushort` becomes `int` and `long`, and `uint` becomes `long`,
each without a word, and every integer type becomes `float`, `double` or `decimal` without a
word. Where `float` or `double` does not hold every value of the source (`float` above 2^24,
`double` above 2^53) the value is rounded to the nearest one the type holds, as in C#, and that
rounding is no loss in the sense of T20: `float f = n` rounds silently where `float(n)` is the
same conversion written out, and neither throws. A signed type never becomes unsigned without a
word. A value put where a type of the other signedness is required, into which it does not widen,
is the compile error `sign-mix` when the required type is at least as wide (`uint u = i`, `int i
= u`); when it is narrower the error is `narrowing-conversion` (T7), whatever the signedness, so
`byte c = a + b` with the `int` of T28 is T7's error. It was chosen against widening within one
signedness only, under which `int x = b` needs `int(b)`; the cost is that `b + i` with a `byte`
and an `int` is an `int` and not T9's error, so T9's case changed with it. *(assumed: the
rounding, which is C#'s, and which of the two ids a value gets when both would fit)*

Case: [types/widening-across-sign.kz](../corpus/types/widening-across-sign.kz)
```kurz
byte b = 200
int i = 5
print(b + i)
double d = i
print(d / 2)
```

Case: [types/unsigned-takes-no-signed.kz](../corpus/types/unsigned-takes-no-signed.kz)
```kurz
int i = 5
uint u = i
print(u)
```

Case: [types/conditional-widening.kz](../corpus/types/conditional-widening.kz)
```kurz
// a fraction literal beside an `int` side keeps its own type, which the `int` widens to
n = 7
half = n > 5 ? n / 2 : 0.5
print(half)
print(half / 2)
```

Case: [types/conditional-two-literals.kz](../corpus/types/conditional-two-literals.kz)
```kurz
// two sides of literals take the type one widens to
n = 7
one = n > 5 ? 1 : 2.5
print(one / 2)
```

### T9 (decided, §4) No mixing of signed and unsigned

An operation between a signed and an unsigned integer finds its common type as C# does (T18, T28):
two operands narrower than `int` are promoted to `int`, so `sb + b` with an `sbyte` and a `byte`
is an `int`, and a narrow operand beside a `uint` or a `ulong` takes that type, so `u + b` with a
`uint` and a `byte` is a `uint`, as there. Where C# joins the two through `long`, or refuses them,
Kurz reports the compile error `sign-mix`: that is `uint` with a signed type (`u + i`, a `long` in
C#) and `ulong` with a signed type (an error in C# too). The error is judged on the two operand
types as written, before the promotion of T28. It was chosen against C#'s `long` for `uint` with
`int`; the cost is that a ported program writes `long(u) + i`. A conversion (T10) puts both on one
side.

Case: [types/sign-mix.kz](../corpus/types/sign-mix.kz)
```kurz
// C# computes a long here; T9 keeps the error
uint u = 200
int i = 5
print(u + i)
```

### T10 (decided, §4) A conversion is written as a call of the type

`int(value)` converts a number to an `int`. The name of every number type can be used this way. It is how a value is put into a narrower type
(T7) and how a signed and an unsigned value meet (T9). A value of the type itself stays as it is, so `double(x)` of a `double` is `x`, with
no warning, as C#'s cast gives none *(assumed, §4: issue K1231)*.

Case: [types/conversion-reaches-literals.kz](../corpus/types/conversion-reaches-literals.kz)
```kurz
print(long(2147483647 + 1))
// the target of the conversion reaches the integer literals inside it (L17), so the sum is folded as a long
```

Case: [types/conversion-float-infinity.kz](../corpus/types/conversion-float-infinity.kz)

Case: [types/conversion.kz](../corpus/types/conversion.kz)
```kurz
long big = 5
int small = int(big)
print(small)

byte b = 200
int i = 5
print(int(b) + i)
```

### T20 (decided, §4) A conversion that loses the value

A conversion from an integer source whose value does not fit the target type behaves as overflow
does (T4, T5): in a release build the value wraps around, in a test build it raises the exception
`overflow` (E3). The cases below have an integer source. A `double`, `float` or `decimal` source
is T26: a dropped fraction is no loss, and a value that does not fit saturates instead of
wrapping. An integer into `float` or `double` is rounded and is no loss (T23).

Case: [types/conversion-release.kz](../corpus/types/conversion-release.kz)
```kurz
byte Low(int n) => byte(n)

print(Low(300))
```

Case: [types/conversion-test.kz](../corpus/types/conversion-test.kz)
```kurz
byte Low(int n) => byte(n)

print(Low(300))
```

### T26 (decided, §4) A conversion from a floating-point or `decimal` source

Into an integer type, dropping a fraction is not losing the value: `int(2.5)` is `2`, toward zero, as
in C#. A value outside the target's range, an infinity and NaN lose the value: a test build throws
`overflow` (T5, E3); a release build gives the target's largest or smallest value for an out-of-range
value and an infinity, and `0` for NaN. The saturation is Kurz's own definition: C# leaves the result
unspecified, .NET saturates on every platform since .NET 9, and for a `decimal` source C# throws in
every build. So an integer source wraps (T20) and a floating-point or `decimal` source saturates. It
was chosen against wrapping the integer part modulo the target's width, which means nothing to anyone
and costs a modulo on every such conversion, and against counting a dropped fraction as a loss, which
would have put a rounding call on every conversion. Into `float` or `double` the IEEE 754 rules of C#
hold: `float(d)` rounds a `double`, becomes an infinity beyond the range, and keeps NaN and an
infinity as they are; nothing of that is a loss *(assumed: the `float` and `double` targets)*.
Into `decimal`, which has neither, NaN, an infinity and a
value beyond its range raise `overflow` (E3) in every build, a release build too, as C# throws for
them (against saturating in a release build and throwing in a test build as an integer target does,
which this rule assumed before; the cost is a release program that ends with an error line instead of
a clamped amount). A `double` becomes its exact binary value rounded half to even at the largest
scale up to 28 whose digits fit `decimal`'s 96 bits, its zeros at the end removed down to the scale
0: `decimal(0.1)` is `0.1000000000000000055511151231` (against the shortest digits that read back as
the same `double`, `0.1`, as the Rust crate rust_decimal's `from_f64` gives them, and against the 15
significant digits C# keeps; the cost is surprising digits for almost every `double`; rust_decimal's
`from_f64_retain` comes near it and differs in the last digits, `123.456` giving
`123.45600000000000306954461843` where the exact value rounds to `123.45600000000000306954461848`,
checked on 2026-10-28 with rust_decimal 1.36) *(assumed: the rounding half to even, the largest scale
whose digits fit and the zeros removed at the end, readings of the rounding to 28 digits)*;
that rounding is no loss. A `float` becomes the `double` that holds it exactly, and then that
*(assumed: decided is the exact binary value, which the `double` holds; C# keeps 7 significant
digits of a `float`)*. A zero that comes of the conversion has no sign, `decimal(-0.0)` included
*(assumed: a reading, under which, as in `rust_decimal`, only the unary `-` gives a
zero its sign)*. A `decimal` becomes a `double` as C# computes it: the low 64 bits of its 96-bit
integer as a `double`, plus its high 32 bits times 2^64 as a `double`, divided by the `double`
nearest to 10 to the power of its scale, as .NET's `VarR8FromDec` computes it, so `double(1m / 3m)`
is `0.33333333333333337` (against the nearest `double`, `0.3333333333333333`; the cost is a last bit
that can differ from the nearest `double`), and a `float` as that `double` rounded, as C# computes it
*(assumed)*.

Case: [types/conversion-into-decimal.kz](../corpus/types/conversion-into-decimal.kz)
```kurz
double Tenth() => 0.1
decimal Third() => 1m / 3m

print(decimal(Tenth()))
print(decimal(0.1))
print(double(Third()))
print(decimal(-Tenth() * 1e-30))
```

Case: [types/conversion-into-decimal-raises.kz](../corpus/types/conversion-into-decimal-raises.kz)
```kurz
decimal Of(double x) => decimal(x)

print(Of(1e30))
```

Case: [types/conversion-drops-fraction.kz](../corpus/types/conversion-drops-fraction.kz)
```kurz
print(int(2.5))
print(int(-2.5))
```

Case: [types/conversion-saturates.kz](../corpus/types/conversion-saturates.kz)
```kurz
double big = 100000000000000000000.0
double zero = 0.0
print(int(big))
print(int(-big))
print(int(zero / zero))
```

Case: [types/conversion-float-test.kz](../corpus/types/conversion-float-test.kz)
```kurz
double big = 100000000000000000000.0
print(int(big))
```

Case: [types/conversion-to-its-own-type.kz](../corpus/types/conversion-to-its-own-type.kz)
```kurz
// a conversion that changes nothing gives the value back
half = 1.5
print(double(half))
narrow = float(2.25)
print(float(narrow))
count = 7
print(int(count))
share = decimal(0.5)
print(decimal(share))
```

### T30 (decided, §4) `decimal` arithmetic

A `decimal` is C#'s System.Decimal: an integer of 96 bits, a scale from 0 to 28 that counts its
digits after the point, and a sign, in 16 bytes. `+ - * / %` compute, round half to even and choose
the scale of their result as System.Decimal does, but for the remainders below, so `1.50m * 2` is
`3.00`, `1m / 3m` is `0.3333333333333333333333333333` and `5m / 2m` is `2.5`; `%` takes the sign of
the dividend, but for a zero, which has none (below); `/` and `%` by a zero, whatever its scale and
its sign, raise `divide-by-zero` in every build (T25); `==` and the comparisons compare the values,
so `1.5m == 1.50m` *(assumed: T2 names C#'s type; Rust has no `decimal`, and its crate rust_decimal
chooses other scales, `2.50m * 0` is `0` there where System.Decimal keeps `0.00`, so the two do not
agree, and Kurz takes C#'s)*. A result beyond ±79228162514264337593543950335 raises `overflow` (E3)
in every build, a release build too, as C# throws for it (against raising in a test build and
saturating in a release build; the cost is nothing at run time beyond what the rounding checks
anyway, and a release program ends with an error line instead of a wrong amount). A zero that `+`,
the binary `-`, `*`, `/` and `%` compute has no sign: `1.50m - 1.5m` shows `0.00` and `0m * -1m`
shows `0`; only the unary `-`, which turns the sign, gives a zero its sign, as `-(0.0m)` shows
`-0.0` (A8), and the digits and the scale stay System.Decimal's, `2.50m * 0` showing `0.00` (against
System.Decimal's sign bit, which it sets on `1.50m - 1.5m`, so that the text of A8 would show
`-0.00`, and against no sign on any zero, as C# shows none; the cost is a test for zero after each
operation, and a sign bit that differs from C#'s where no `==` and no text of C# shows it). `%`
gives the exact remainder at the larger of the two scales, also where System.Decimal throws
`OverflowException` for a remainder that fits: `4294967295m % 0.9999999999999999999999999999m` is
`0.0000000000000000004294967295` (against raising `overflow` where C# throws, under which the
runtime would mirror the widths System.Decimal computes in and a remainder that fits would raise;
the cost is nothing at run time, and the result differs from C#'s only where C# throws; rust_decimal
1.36 gives `0.9232812099469197934124335104` there).

Case: [types/decimal-arithmetic.kz](../corpus/types/decimal-arithmetic.kz)
```kurz
decimal Times(decimal a, decimal b) => a * b
decimal Over(decimal a, decimal b) => a / b
decimal Remainder(decimal a, decimal b) => a % b

print(Times(1.50m, 2m))
print(Over(1m, 3m))
print(Over(2m, 3m))
print(Over(5m, 2m))
print(Times(1.5m, 1m) == 1.50m)
print(Remainder(-7.5m, 2m))
```

Case: [types/decimal-overflow-release.kz](../corpus/types/decimal-overflow-release.kz)
```kurz
decimal Add(decimal a, decimal b) => a + b

print(Add(79228162514264337593543950335m, 1m))
```

Case: [types/decimal-zero-sign.kz](../corpus/types/decimal-zero-sign.kz)
```kurz
decimal Minus(decimal a, decimal b) => a - b
decimal Times(decimal a, decimal b) => a * b
decimal Negate(decimal a) => -a

print(Minus(1.50m, 1.5m))
print(Times(0m, -1m))
print(Minus(-1m, -1m))
print(Negate(0.0m))
```

Case: [types/decimal-remainder-exact.kz](../corpus/types/decimal-remainder-exact.kz)
```kurz
decimal Remainder(decimal a, decimal b) => a % b

print(Remainder(4294967295m, 0.9999999999999999999999999999m))
print(4294967295m % 0.9999999999999999999999999999m)
```

### T11 (decided, §4) Wrapping on purpose

Explicit wrapping operators (T12) exist for intended cases such as hashes. They wrap in every
build.

Case: [types/wrapping.kz](../corpus/types/wrapping.kz)
```kurz
int Next(int n) => n +% 1
int Twice(int n) => n *% 2
int Lower(int n) => n -% 2147483647

print(Next(2147483647))
print(Twice(2147483647))
print(Lower(-2))
```

### T12 (decided, §4) The wrapping operators

`+%`, `-%` and `*%` add, subtract and multiply as `+`, `-` and `*` do, and wrap around when the result leaves the range of its type. `+%` and `-%` have the precedence of `+` and `-`, and `*%` that of `*` *(assumed)*,
and the associativity of those operators as well. They take integer operands only: a floating-point or `decimal` operand, `d +% 1.0` or `sum +% 1.5` on a `byte`, whose `1.5` makes the sum a `double` (L17), is
`type-mismatch` (T1). What they do to a constant expression is T6.

Case: [types/wrapping.kz](../corpus/types/wrapping.kz)

Case: [types/multiply-high.kz](../corpus/types/multiply-high.kz)
```kurz
// the upper half and, by `*%`, the lower one: together the product of 128 bits
void Unsigned(ulong a, ulong b) {
    print("{ulong.MultiplyHigh(a, b)} {a *% b}")
}

void Signed(long a, long b) {
    print("{long.MultiplyHigh(a, b)} {a *% b}")
}

Unsigned(ulong.MaxValue, ulong.MaxValue)
// 2^32 times 2^32 is the first power of 2 that needs the upper half, and one less than it needs none
Unsigned(4294967296, 4294967296)
Unsigned(4294967295, 4294967297)
// with signs, the upper half of a small negative product is all ones
Signed(-1, 1)
Signed(-1, -1)
Signed(long.MinValue, long.MinValue)
Signed(long.MinValue, long.MaxValue)
// a shorter integer widens, as for every parameter
uint five = 5
print(ulong.MultiplyHigh(ulong.MaxValue, b: five))
```

Case: [types/wrapping-precedence.kz](../corpus/types/wrapping-precedence.kz)
```kurz
print(1 +% 2 * 3)
// +% has the precedence of + (T12), so the product is formed first; with one operator of each level the associativity plays no part
```

Case: [types/constant-limits.kz](../corpus/types/constant-limits.kz)
```kurz
// a constant type argument is any value of its type, the least `long` and a `ulong` past the range of a `long` among them, and a wrapping operator on a
// constant of fewer than 32 bits wraps in that type while the program compiles too
long Least<const long N>() {
    const assert(N < 0, "{N} is not below zero")
    return N
}

ulong Most<const ulong N>() => N

byte Two<const byte N>() {
    const assert((N +% 10) == 4, "{N +% 10}")
    const assert((N *% 2) == 244, "{N *% 2}")
    const assert((N -% 251) == 255, "{N -% 251}")
    const assert(((N +% 10) +% N) == 254, "{(N +% 10) +% N}")
    const assert((N +% 10) * 100 == 400, "the product is an `int`")
    return N
}

sbyte Low<const sbyte N>() {
    const assert((N -% 1) == 127, "{N -% 1}")
    return N
}

// a wrapping operator under `~` and `-` counts in the type of its own two sides, whatever the expression around it asks for
int Under<const byte N, const int X>() {
    const assert((X +% ~(N +% N)) == -140, "{X +% ~(N +% N)}")
    const assert((X +% -(N +% N)) == -139, "{X +% -(N +% N)}")
    return X +% ~(N +% N)
}

print(Least<-9223372036854775808>())
print(Most<18446744073709551615>())
print(Most<9223372036854775808>())
print(Two<250>())
print(Low<-128>())
print(Under<200, 5>())
```

### T13 (decided, §4) Durations and timestamps

Durations and timestamps are types of their own and never raw integers, `duration` and
`timestamp` with 64 bits (T24) and `longduration` and `longtimestamp` with 128 (T29): one of them
where an integer is required is the compile error `type-mismatch`. A duration is written with a
unit (L14). What one step of their bits is, and what the wide pair is for, are T24 and T29.

Case: [types/duration-not-integer.kz](../corpus/types/duration-not-integer.kz)
```kurz
int seconds = 30s
print(seconds)
```

### T24 (decided, §4) The names and the resolution of durations and timestamps

The two types are `duration` and `timestamp`, in lower case like the other built-in types, and one step of their 64 bits is one nanosecond: a
`duration` holds about 292 years, a `timestamp`, counted from 1970-01-01 *(assumed: the zero point)*, the years 1677 to 2262. It was chosen against
`Duration` and `Timestamp` like the types of the library, against a step of one millisecond, which holds 292 million years and nothing below a
millisecond, and against .NET's tick of 100 nanoseconds. The ranges are wide enough for a device and a server, and a nanosecond is what the clocks
of the operating systems give. The wider variant of the two types is T29.

Case: [types/duration-parameter.kz](../corpus/types/duration-parameter.kz)
```kurz
void Show(duration d) {
    print(d)
}

Show(90min)
```

Case: [values/text-timestamp.kz](../corpus/values/text-timestamp.kz)
```kurz
void Show(long nanoseconds) {
    long bits = nanoseconds
    raw {
        print(*Ptr<timestamp>(&bits))
    }
}

Show(0)
Show(1793179800000000000)
Show(1793179801500000000)
Show(1793179801000250000)
Show(-1)
```

Case: [values/text-longtimestamp.kz](../corpus/values/text-longtimestamp.kz)
```kurz
void Show(long nanoseconds) {
    long bits = nanoseconds
    raw {
        longtimestamp epoch = *Ptr<timestamp>(&bits)
        print(epoch + 2932897days)
        print(epoch - 719528days)
        print(epoch - 719528days - 1s)
    }
}

Show(0)
```

### T29 (decided, §4) The wider pair: `longduration` and `longtimestamp`

Beside the 64-bit pair of T24 stand `longduration` and `longtimestamp`: 128 bits with the same step
of one nanosecond, for a calendar or an archive that reaches before 1677 or after 2262. A `duration`
widens into a `longduration` and a `timestamp` into a `longtimestamp` without a word (T8), a
conversion the other way is written out and raises `overflow` in every build where the value does
not fit it (T31), and the texts are A12's and A16's. What T13
says of the narrow pair holds for the wide one, and an operation between the two pairs widens the
narrow operand and has the wide type, as `i + l` has `long` (T8), so that `longtimestamp -
timestamp` is a `longduration`. *(assumed: the mixed operations)* The
wide pair has the nanosecond step,
against a 64-bit
pair with a millisecond step, in which nothing below a millisecond exists, and against a
type of the library, which has no literal (L14); the cost is 128-bit arithmetic and a second name
for every operation on time in the library. The names stand to the narrow pair as `long` stands to
`int`, and the type of a literal follows the integer literal of L10: a duration literal is a
`duration`, or a `longduration` when its value does not fit one, and where a type is written or
expected it takes that type, and is `constant-overflow` (T6) when its value does not fit it, as an
integer literal is (L10), so that a literal beyond both ranges is that error too. *(assumed: the names and the type of a literal, the reference's readings under
T29)*

Case: [types/longduration-parameter.kz](../corpus/types/longduration-parameter.kz)
```kurz
void Show(longduration d) {
    print(d)
}

duration span = 90min
Show(span)
```

A `longduration` and a `longtimestamp` take 16 bytes aligned to 16, as Rust's `i128` from rustc 1.77
on, C's `__int128` on x86-64 and .NET's `Int128` on Linux, which keeps the 8 of a `long` on Windows,
and `SizeOf` gives 16 for them and 8 for the narrow pair (R14) (§4, against the 8 of a `decimal`,
under which a data value that holds one is laid out otherwise than C lays out a structure with an
`__int128`; the cost is up to 8 bytes of padding in a data value that holds one).

Case: [types/time-size.kz](../corpus/types/time-size.kz)
```kurz
print(SizeOf<duration>())
print(SizeOf<timestamp>())
print(SizeOf<longduration>())
print(SizeOf<longtimestamp>())
```

A `longduration` is narrowed to a `duration` only by a written conversion, which raises `overflow`
where the value does not fit, in a release build as well (T31): in the cases below the sum is two
hundred thousand days, beyond the narrow range, so `duration(l)` raises it in a test build and in a
release build.

Case: [types/longduration-wide.kz](../corpus/types/longduration-wide.kz)
```kurz
longduration a = 100000days
longduration l = a + a
print(duration(l))
```

Case: [types/longduration-wide-release.kz](../corpus/types/longduration-wide-release.kz)
```kurz
longduration a = 100000days
longduration l = a + a
print(duration(l))
```

A wide value shows as A12 says, its days beyond the narrow range as well.

Case: [values/text-longduration.kz](../corpus/values/text-longduration.kz)
```kurz
longduration Plus(longduration a, longduration b) => a + b

print(200000days)
print(Plus(200000days, 1ns))
print(-200000days)
```

Where a union is required, its one time case reaches a duration literal as a written type does (T8).

Case: [types/literal-one-time-case.kz](../corpus/types/literal-one-time-case.kz)

Case: [values/text-timestamp.kz](../corpus/values/text-timestamp.kz)

Case: [values/text-longtimestamp.kz](../corpus/values/text-longtimestamp.kz)

### T31 (decided, §4) Time arithmetic that leaves the range

`+` and `-` on durations and timestamps, of either pair, and the unary `-` on a duration of either
pair raise `overflow` (E3) where the result leaves the range of its type, in every build, a release
build too, as Rust's `Duration` and `SystemTime` panic and C#'s `TimeSpan` throws in a build without
checks; a written conversion from the wide pair into the narrow one raises it where the value does
not fit (T29), in every build as well (§4, for the operations and for the conversion, against
the rule of integer arithmetic, T4 and T5, under which a release build wraps, and against T20's wrap
in a release build for the conversion; the cost is a check and a branch on every such operation in a
release build). A constant expression that leaves the range of the type its literals take (T29) is
`constant-overflow` (T6).

Case: [types/duration-overflow-release.kz](../corpus/types/duration-overflow-release.kz)
```kurz
duration Add(duration a, duration b) => a + b

print(Add(100000days, 10000days))
```

Case: [types/duration-negate-release.kz](../corpus/types/duration-negate-release.kz)
```kurz
duration Negate(duration d) => -d

print(Negate(-9223372036854775808ns)) // one constant: the parameter's type takes the literal with its sign (L17)
```

### T38 (decided, §4) A time of a count

`duration.FromSeconds(n)` is the duration of `n` seconds, as C#'s `TimeSpan.FromSeconds`, and there is
one for each unit. `timestamp.FromUnixSeconds(n)` and `timestamp.FromUnixMilliseconds(n)` are the
timestamp `n` seconds or milliseconds after 1970-01-01 (T24), as C#'s
`DateTimeOffset.FromUnixTimeSeconds` and `FromUnixTimeMilliseconds`. `n * 1s` stays `type-mismatch`
under T18 (§4). The units are those of a duration literal (L14): `FromNanoseconds`,
`FromMicroseconds`, `FromMilliseconds`, `FromSeconds`, `FromMinutes`, `FromHours` and `FromDays`
*(assumed, §4)*. The count is a `long` or a
`double`, the double's value rounded to the nanosecond (§4). C#'s two Unix-time constructors take a
`long` alone, so the `double` form of the timestamp's two is Kurz's own, every `timestamp.FromUnixX`
as every `duration.FromX`. *(assumed, §4: a count of an integer type
that widens to `long` (T8) takes the `long` form, and any other number that widens to `double` takes
the `double` form, as C#'s better conversion picks `TimeSpan.FromSeconds(long)` for an integer, an
overload of .NET 9 on; a type that widens to neither is `type-mismatch`. So a `ulong` count is rounded
to the nearest `double` first, as every integer widens into a `double` (T23), and one above 2^53 can
lose its last units without a word, as C# rounds `TimeSpan.FromMicroseconds(9007199254740993UL)` to
9007199254740992 microseconds; that loss is the cost, and `long(u)` keeps every count whose time fits
exact. The double's exact value is rounded to the nearest nanosecond, ties to even, as Rust's
`Duration::from_secs_f64` rounds.)* A time that leaves the range of its type raises `overflow` (E3) in
every build, as T31's arithmetic does, NaN and an infinity among them, and a constant count whose time
does not fit is `constant-overflow` (T6), a constant NaN or infinity among them, as `int(1.0 / 0.0)`
is, and a `ulong` constant by the time of the `double` it is rounded to. No constructor stands on the
wide pair (T29), into which the narrow value widens. *(assumed, §4: the wide pair's own, and NaN
and an infinity read as Rust's
`try_from_secs_f64` reads them, one error with the overflow, and a constant one as T6 reads `int(1.0 /
0.0)`.)* A constructor of one time type called on the other, `timestamp.FromSeconds(5)`, is
`unknown-name` (V10). How a program reads a count back from a duration is T39's, and from a timestamp
open (§14).

Case: [types/duration-from-count.kz](../corpus/types/duration-from-count.kz)
```kurz
int n = 90
long big = 2
print(duration.FromNanoseconds(1500))
print(duration.FromMicroseconds(2000))
print(duration.FromMilliseconds(1500))
print(duration.FromSeconds(n))
print(duration.FromMinutes(n))
print(duration.FromHours(-3))
print(duration.FromDays(big))

// a `long` count takes the `long` form, exact beyond the 53 bits a `double` holds
long odd = 9007199254740993
print(duration.FromNanoseconds(odd))

// a `ulong` count takes the `double` form, rounded to the nearest double, ties to even: 2^53 + 3 is 2^53 + 4 there, where a
// cut would give 2^53 + 2, and `long(u)` keeps it exact; 2^63 - 513 is 2^63 - 1024, the largest double below 2^63
ulong u = 9007199254740995
print(duration.FromNanoseconds(u))
print(duration.FromNanoseconds(long(u)))
print(duration.FromNanoseconds(9223372036854775295UL))
```

Case: [types/duration-from-double.kz](../corpus/types/duration-from-double.kz)
```kurz
// each count is a `double`, its exact value rounded to the nearest nanosecond, ties to even; the sixth is a little under
// 309170819.5 ns, and its product in a `double` is 309170819.5, so that a rounding of that product alone would give 820ns
print(duration.FromSeconds(1.5))
print(duration.FromMilliseconds(0.25))
print(duration.FromSeconds(-0.25))
print(duration.FromNanoseconds(2.5))
print(duration.FromNanoseconds(3.5))
print(duration.FromSeconds(0.30917081949999997))
print(duration.FromSeconds(0.0000000001))
```

Case: [types/timestamp-from-unix.kz](../corpus/types/timestamp-from-unix.kz)
```kurz
long amzDate = 1369353600
print(timestamp.FromUnixSeconds(0))
print(timestamp.FromUnixSeconds(-1))
print(timestamp.FromUnixSeconds(amzDate))
print(timestamp.FromUnixMilliseconds(1793179801500))
print(timestamp.FromUnixSeconds(1.5))
print(timestamp.FromUnixSeconds(amzDate + 900) - timestamp.FromUnixSeconds(amzDate))
```

Case: [types/duration-from-overflow-release.kz](../corpus/types/duration-from-overflow-release.kz)
```kurz
duration Days(long n) => duration.FromDays(n)

print(Days(106751))
print(Days(106752))
```

Case: [types/duration-from-nan.kz](../corpus/types/duration-from-nan.kz)
```kurz
duration Seconds(double count) => duration.FromSeconds(count)

double z = 0.0
print(Seconds(1000000000.0))
print(Seconds(z / z))
```

Case: [types/duration-from-constant-overflow.kz](../corpus/types/duration-from-constant-overflow.kz)
```kurz
print(duration.FromDays(106752))
```

Case: [types/duration-from-ulong-constant.kz](../corpus/types/duration-from-ulong-constant.kz)
```kurz
// a `ulong` constant is decided by the `double` it is rounded to: 2^63 - 1 is 2^63 there, which no duration holds
print(duration.FromNanoseconds(9223372036854775807UL))
```

Case: [types/duration-from-constant-nan.kz](../corpus/types/duration-from-constant-nan.kz)
```kurz
// a constant NaN is no count of a time, as `int(1.0 / 0.0)` is no `int` (T6)
print(duration.FromSeconds(0.0 / 0.0))
```

Case: [types/duration-from-decimal.kz](../corpus/types/duration-from-decimal.kz)
```kurz
// a `decimal` widens to neither a `long` nor a `double` (T8, T23), so it takes neither form, as C# refuses `TimeSpan.FromSeconds(1.5m)`
print(duration.FromSeconds(1.5m))
```

Case: [types/duration-from-string.kz](../corpus/types/duration-from-string.kz)
```kurz
print(duration.FromSeconds("90"))
```

Case: [types/timestamp-from-seconds.kz](../corpus/types/timestamp-from-seconds.kz)
```kurz
// a timestamp counts from 1970 with `FromUnixSeconds`; `FromSeconds` is a duration's, and no member of `timestamp`
print(timestamp.FromSeconds(5))
```

### T39 (decided, §4) The count of a duration

`d.TotalSeconds` is the count of seconds in the duration `d`, a `double`, as C#'s
`TimeSpan.TotalSeconds`, and there is one for each unit of a duration literal (L14):
`TotalNanoseconds`, `TotalMicroseconds`, `TotalMilliseconds`, `TotalSeconds`, `TotalMinutes`,
`TotalHours` and `TotalDays`. Each is the count of nanoseconds as a `double` divided by the
nanoseconds of the unit, as `TimeSpan` divides its ticks, and a `double` holds a count of
nanoseconds exactly up to 2^53, about 104 days. `d.WholeNanoseconds` is the exact count, a `long`
(§4). The `TotalX` members stand on a `longduration` too (T29), and `WholeNanoseconds` on a
`duration` alone, since no integer type holds the count of a `longduration`, where the name is
`unknown-name` (V10). `d / 1ms` stays `type-mismatch` under T18, and so does a duration converted to
a number, `long(d)`, under T10, each with a help line that names `TotalMilliseconds` and, on a
`duration`, `WholeNanoseconds` (§4). *(assumed, §4: C#'s component
members, `d.Seconds` and the others that give the part of one unit, are no members of a duration,
and such a name is `unknown-name` (V10); a count past 2^53 nanoseconds is rounded without a word, no
warning and no raise; the texts of an unknown member and of a write to a member are the ones of a
member of any primitive; a write to a count, `d.TotalSeconds = 1.0`, is `assign-immutable`, as a
write to a list's `Count` is; a negative duration gives a negative count, and a zero one `0`. And
readings of the build: the division of `TimeSpan`'s ticks is read as the count converted to the
nearest `double`, ties to even, then divided, two roundings, and a `longduration`'s 128 bits are
rounded to the nearest `double` once, ties to even; the help line reads "read its count with a
member: `.TotalMilliseconds` or another unit's, a `double`", with ", or `.WholeNanoseconds`, the
exact `long`" where no operand is a `longduration`.)* A count read back from a timestamp is open
(§14).

Case: [types/duration-total.kz](../corpus/types/duration-total.kz)
```kurz
d = 1500000ns
print(d.TotalNanoseconds)
print(d.TotalMicroseconds)
print(d.TotalMilliseconds)
print(d.TotalSeconds)
print(90s.TotalMinutes)
print(90min.TotalHours)
print(36h.TotalDays)

// a negative duration gives a negative count, and a zero one 0
neg = -1500ms
print(neg.TotalSeconds)
print(neg.WholeNanoseconds)
z = 0ns
print(z.TotalSeconds)

// `WholeNanoseconds` is the exact `long`; a `double` holds a count of nanoseconds exactly up to 2^53, and 2^53 + 1 is
// rounded to 2^53
long n = d.WholeNanoseconds
print(n)
odd = duration.FromNanoseconds(9007199254740993)
print(odd.TotalNanoseconds)
print(odd.WholeNanoseconds)
```

Case: [types/longduration-total.kz](../corpus/types/longduration-total.kz)
```kurz
// the `TotalX` members stand on a `longduration` too, beyond the range of a `duration`
w = 110000days
print(w.TotalDays)
longduration nw = -1500ms
print(nw.TotalSeconds)

// the nearest `double` of the 128 bits, ties to even: 2^64 + 2^63 + 2049 is 2^64 + 2^63 + 4096, where a conversion of the
// two 64-bit halves, the lower one rounded to 2^63 + 2048 first, would make a tie and give 2^64 + 2^63; 2^64 + 2^63 + 2047
// is 2^64 + 2^63
big = 27670116110564329473ns
print(big.TotalNanoseconds)
print((-big).TotalNanoseconds)
low = 27670116110564329471ns
print(low.TotalNanoseconds)

// 2^63, the first count beyond 64 bits signed; 2^64 + 2048, a tie, to the even 2^64; 2^127 - 1, the largest, is 2^127
first = 9223372036854775808ns
print(first.TotalNanoseconds)
tie = 18446744073709553664ns
print(tie.TotalNanoseconds)
largest = 170141183460469231731687303715884105727ns
print(largest.TotalNanoseconds)
```

Case: [types/longduration-whole.kz](../corpus/types/longduration-whole.kz)
```kurz
// no integer type holds the count of a `longduration`, so it has no `WholeNanoseconds`
longduration w = 1s
print(w.WholeNanoseconds)
```

Case: [types/duration-total-write.kz](../corpus/types/duration-total-write.kz)
```kurz
// a count is read from a duration, never written into it
mut d = 1500ms
d.TotalSeconds = 1.0
print(d)
```

Case: [types/duration-component.kz](../corpus/types/duration-component.kz)
```kurz
// C#'s component members, the part of one unit such as `Seconds`, are no members of a duration
d = 1500ms
print(d.Seconds)
```

### T46 (decided, §4) The time a text names

`timestamp.Parse(s)` gives the instant that the text `s` names, `2026-10-28T09:30:00Z`, whatever offset the text has, since a `timestamp` is
an instant and keeps none (§4). *(assumed, §4: the result is a `timestamp | ParseError` (O1), as a number
type's `Parse` gives (X7), and `longtimestamp.Parse(s)` gives a `longtimestamp | ParseError`; the text is a `date-time` of RFC 3339,
`2026-10-28T09:30:00Z`, the date, the time of day to the second, a fraction of a second with one digit or more, and `Z` or an offset from
`-23:59` to `+23:59`; `t` and `z` are read as well, and a space in the place of the `T`, which the RFC leaves to an application, as Rust's
`chrono` reads them in `parse_from_rfc3339`. Digits past the ninth of a fraction are dropped, as `chrono` drops them. What the type shows
(A16) reads back as the same instant, so that a year may stand with its sign and four digits or more, `+10000-01-01T00:00:00Z`; one without a
sign has four. A second of 60 is the first of the minute behind it, as Unix time counts a leap second. Whitespace around the text is dropped,
as around a number. Nothing but whitespace is `Empty`. `InvalidDigit` is every other text that is no such `date-time`: one without an offset
and a date alone, which name no instant, where C#'s `DateTimeOffset.Parse` takes the offset of the machine's time zone; a day that its month
does not have; an hour past 23, a minute past 59, a second past 60; an offset whose hours are past 23 or whose minutes are past 59. An
instant past the last of the type is `TooLarge` and one before its first `TooSmall` (T13, T29), which is decided once the whole text was
read, as with a number. No argument names another form, and a `duration` has no `Parse`: the name is `unknown-name` (V10).)*

Case: [types/timestamp-parse.kz](../corpus/types/timestamp-parse.kz)
```kurz
timestamp Read(string s) => timestamp.Parse(s) else {
    ParseError => timestamp.FromUnixSeconds(0)
}

// one instant in UTC and with two offsets
print(Read("2026-10-28T09:30:00Z"))
print(Read("2026-10-28T11:30:00+02:00"))
print(Read("2026-10-28T02:30:00-07:00"))

// the digits of a second past the ninth are dropped
print(Read("2026-10-28T09:30:01.5Z"))
print(Read("2026-10-28T09:30:01.12345678999Z"))

// what RFC 3339 leaves open: lower case, and a space for the `T`
print(Read(" 2026-10-28 09:30:00z\n"))

// a leap second is the first of the minute behind it
print(Read("2016-12-31T23:59:60Z"))

// what a timestamp shows reads back as itself
before = timestamp.FromUnixSeconds(-1)
print(Read("{before}"))
print(Read("{before}") == before)
```

Case: [types/timestamp-parse-refused.kz](../corpus/types/timestamp-parse-refused.kz)
```kurz
void Show(string s) {
    match timestamp.Parse(s) {
        timestamp t => print(t)
        ParseError e => print(e)
    }
}

Show(" ")

// neither a place nor a time says which instant it is
Show("2026-10-28T09:30:00")
Show("2026-10-28")

// another order and another form
Show("28/10/2026 09:30:00Z")
Show("20261028T093000Z")
Show("2026-10-28T9:30:00Z")

// a day, an hour and an offset that do not exist
Show("2026-02-29T00:00:00Z")
Show("2026-10-28T24:00:00Z")
Show("2026-10-28T09:30:00+24:00")

// outside the years a `timestamp` holds, which is told once the whole text was read
Show("2262-04-12T00:00:00Z")
Show("1677-09-21T00:00:00Z")
Show("2262-04-12T00:00:00")
```

Case: [types/longtimestamp-parse.kz](../corpus/types/longtimestamp-parse.kz)
```kurz
// what a text says hangs on nothing but the text
pure longtimestamp | ParseError Read(string s) => longtimestamp.Parse(s)

void Show(string s) {
    match Read(s) {
        longtimestamp t => print(t)
        ParseError e => print(e)
    }
}

Show("9999-12-31T23:59:59Z")

// a year with its sign and four digits or more, as the type shows it
Show("+10000-01-01T00:00:00Z")
Show("-0001-12-31T23:59:59Z")
Show("0000-02-29T00:00:00Z")
Show("10000-01-01T00:00:00Z")
Show("+999-01-01T00:00:00Z")
Show("+99999999999999999999999-01-01T00:00:00Z")
```

### T41 (decided, §4) The bits of a number

`d.Bits` is the bits of the `double` `d` as a `ulong`, and `double.FromBits(n)` the `double` of the
bits `n`; `f.Bits` is a `uint` and `float.FromBits(n)` a `float`, as Rust's `to_bits` and `from_bits`.
Neither fails, since every pattern of bits is a value (§4). `m.Bits` of the `decimal` `m` is a value
of four `uint` in the order of C#'s `decimal.GetBits`: the three parts of its 96-bit number, the
lowest first, and the word that holds the scale in bits 16 to 23 and the sign in bit 31.
`decimal.FromBits(bits)` gives `decimal | Invalid`, since not every pattern is a `decimal` (§4).
*(assumed, §4: the names of that type and of its parts, `data DecimalBits(uint Low,
uint Middle, uint High, uint Flags)`, a type that every file sees without a declaration; and the bits of a constant
are no constant; `FromBits` keeps every bit of a
NaN, so that `double.FromBits(n).Bits` is `n` for every `n`; `decimal.FromBits` keeps the scale and
the sign, so that 1.50 stays 1.50 and a zero keeps its sign, and gives `Invalid` for a scale over 28
and for a bit of `Flags` that is neither the scale's nor the sign's. And readings of the build: a
write to the bits, `d.Bits = 0`, is `assign-immutable`, as a write to a list's `Count` is, and the
parameter of `FromBits` is `bits`.)* The bits are unsigned, so a `long` given to `double.FromBits` is
`sign-mix` (T23), and `ulong(n)` stands between. A `double` goes into a list of bytes by its bits,
`row.AddLittleEndian(d.Bits)` (X17).

Case: [types/number-bits.kz](../corpus/types/number-bits.kz)
```kurz
d = 1.5
f = 1.5f
print(d.Bits)
print(f.Bits)
// a negative zero equals 0.0 and has a bit of its own, the sign's
print((-0.0).Bits)
print(double.FromBits(d.Bits))
print(float.FromBits(1069547520U))
// a NaN keeps every bit, and `ulong` and `uint` are the types of the bits
nan = double.FromBits(9221120237041090561UL)
print(nan.Bits)
ulong wide = d.Bits
uint narrow = f.Bits
print(wide >> 52 == 1023UL && narrow >> 23 == 127U)
```

Case: [types/decimal-bits.kz](../corpus/types/decimal-bits.kz)
```kurz
void Show(DecimalBits b) {
    print("{b.Low} {b.Middle} {b.High} {b.Flags}")
}

void Back(DecimalBits b) {
    match decimal.FromBits(b) {
        decimal m => print(m)
        Invalid => print("invalid")
    }
}

// the integer's 96 bits in three parts, then the scale in bits 16 to 23 and the sign in bit 31
price = 1.50m
largest = 79228162514264337593543950335m
Show(price.Bits)
Show((-price).Bits)
Show(largest.Bits)
Back(price.Bits)
Back((-price).Bits)
Back(largest.Bits)
// the largest scale, 28, one past it, and a bit on each side of the scale's that no `decimal` has
Back(DecimalBits(1, 0, 0, 1835008))
Back(DecimalBits(1, 0, 0, 1900544))
Back(DecimalBits(1, 0, 0, 1))
Back(DecimalBits(1, 0, 0, 16777216))
```

Case: [types/number-bits-from-long.kz](../corpus/types/number-bits-from-long.kz)
```kurz
long n = 4609434218613702656
print(double.FromBits(ulong(n)))
print(double.FromBits(n))
```

Case: [types/number-bits-write.kz](../corpus/types/number-bits-write.kz)
```kurz
// the bits are read from a number, never written into it
mut d = 1.5
d.Bits = 0
print(d)
```

### T42 (assumed, §4) The upper half of a product

`ulong.MultiplyHigh(a, b)` is the upper 64 bits of the product of two `ulong`s, which 128 bits always hold, and
`long.MultiplyHigh(a, b)` those of the product of two `long`s with their signs, so that `long.MultiplyHigh(-1, 1)` is
`-1`. The lower half of either is `a *% b` (T12), and a program that writes both gets one multiplication on
x86-64 and two on 64-bit Arm. The name is C#'s for this half, `ArmBase.Arm64.MultiplyHigh`. Nothing fails when the call
runs, in any build.

A shorter integer widens as for every parameter (T23), a `uint` to a `long` among them, and an integer of the other
sign that does not widen is `sign-mix`, a secret one `type-mismatch` as every secret of another type is (H8). No other
type has the call (`unknown-name`, V10): `long(a) * b` holds the whole product of two `int`s, and `ulong(a) * b` that
of two `uint`s, whose upper half in 128 bits is always 0. The call is no constant (T6), as the bits of a constant are
none (T41). Where one or both numbers are secret, so is what the call gives, and its time follows no number (H8).
*(assumed, §4: this rule whole)*

Case: [types/multiply-high.kz](../corpus/types/multiply-high.kz)

Case: [types/multiply-high-signs.kz](../corpus/types/multiply-high-signs.kz)
```kurz
long n = 5
print(ulong.MultiplyHigh(n, 7))
```

Case: [hashing/secret-multiply-high.kz](../corpus/hashing/secret-multiply-high.kz)
```kurz
// one secret side makes the upper half a secret, as it makes that of `*%`
s = Secret(ulong.MaxValue)
Secret<ulong> high = ulong.MultiplyHigh(s, s)
print("{high.Declassify()} {(s *% s).Declassify()}")
print("{ulong.MultiplyHigh(s, 3).Declassify()} {ulong.MultiplyHigh(3, s).Declassify()}")
print(long.MultiplyHigh(Secret(-5), Secret(long.MaxValue)).Declassify())
print((ulong.MultiplyHigh(Secret(7U), s) == 6).Declassify())
```

### T43 (decided, §4) The functions of a number

A function of mathematics stands on the type it works on, `int.Max(a, b)` and `double.Sqrt(x)`, as `int.Parse` and `int.MaxValue` do, and not on a class `Math` nor on
the number itself (§4). *(assumed, §4: all of T43 from here on and T44, issue K1399.)*
Its arguments are values of that type, so that a shorter integer widens, a longer one is `narrowing-conversion` and a `double` given to `int.Max`
is `type-mismatch`, as at every parameter (T23, T7). A name that a type has no function of, `int.Floor` or `decimal.Sqrt`, is `unknown-name` (V10), and a function
without a call, `f = double.Sqrt`, is no value, `syntax` (F11). So is C#'s `Math.Max(1, 2)` `unknown-name`, with a help line, ``help: write `int.Max` or `double.Max`:
the functions C# has on `Math` stand on the type of the number (T43)``, for each name that a type here has. A secret is `type-mismatch`, since none of them is built to
take the same time for every number (H8), and a call is no constant (T6). A function reads its arguments and changes nothing, so that a `pure` function may call it
(F19).

Of every number type `N`:

| Function | What it gives |
|---|---|
| `N.Min(a, b)`, `N.Max(a, b)` | the smaller and the greater of two; of two equal `decimal`s the first |
| `N.Clamp(x, low, high)` | `x`, or the bound it lies beyond by `<`, which takes `-0` and `0` for equal, so that `x` stays; a `low` above `high`, by `>`, raises `invalid-input`, and a bound that is NaN bounds nothing |
| `N.Abs(x)` | `x` without its sign; not of a type without a sign |
| `N.Sign(x)` | -1, 0 or 1, an `int`; not of a type without a sign |

And of the integer types alone:

| Function | What it gives |
|---|---|
| `N.Pow(x, n)` | `x` to the power `n`, an `int`, `N.Pow(0, 0)` 1; an `n` below 0 raises `invalid-input` |
| `N.Sqrt(x)` | the root, its fraction dropped; an `x` below 0 raises `invalid-input` |
| `N.GreatestCommonDivisor(a, b)` | the greatest number that divides both, never below 0 where it is a number of the type (T5); of 0 and 0 it is 0 |
| `N.LeadingZeroCount(x)`, `N.TrailingZeroCount(x)` | the zeros above the highest 1 and below the lowest one, an `int`; of 0 as many as the type has bits |
| `N.PopCount(x)` | the bits that are 1, an `int` |
| `N.RotateLeft(x, bits)`, `N.RotateRight(x, bits)` | the bits turned by `bits` places, an `int` that goes by the type's width, so that one below 0 turns the other way |

`Abs`, `Pow` and `GreatestCommonDivisor` compute as T5 has it: a result outside the type, `int.Abs(int.MinValue)`,
`int.Pow(2, 31)` or `int.GreatestCommonDivisor(int.MinValue, 0)`, raises `overflow` in a test build and wraps in a release build. The counts and the turns go by the
bits of the type itself, so that `byte.LeadingZeroCount(1)` is 7, unlike an operator, which reads a `byte` as an `int`
(T28).

The line under the error line of `invalid-input` says what was wrong, where the text of a `throw` stands (O6):
``the low bound 2 of `Clamp` is above its high bound 1``, ``the exponent -1 of `Pow` is negative``,
``the number -4 of `Sqrt` is negative``, ``the number of `Sign` is NaN`` and ``the digits 16 of `Round` are not from 0 to 15`` (T44), the last with the type's own bound.

What is no number goes on: `double.Min` and `double.Max` give NaN where one of the two is NaN, `Clamp` gives it where
`x` is, and `Sign` of it, which has no answer, raises `invalid-input`. `-0` stands below `0` in `Min` and `Max`. So C#'s `Math` has
it, and against that a query's `max` orders its values as a sort does (Q8, X8), NaN below every number, as C#'s `Max()`
of a sequence does.

Case: [types/math-least-and-greatest.kz](../corpus/types/math-least-and-greatest.kz)
```kurz
// of two numbers of the type the call stands on
print("{int.Min(7, -3)} {int.Max(7, -3)}")
print("{byte.Max(200, 100)} {ulong.Max(1, ulong.MaxValue)}")
print("{double.Min(2.25, -0.5)} {double.Max(2.25, -0.5)}")
// two decimals that are equal keep the digits of the first
print("{decimal.Min(1.5m, 1.50m)} {decimal.Max(1.5m, 2)}")

// between two bounds, both of which the number may be
print("{int.Clamp(-4, 0, 10)} {int.Clamp(40, 0, 10)} {int.Clamp(5, 0, 10)}")
print("{double.Clamp(-7.0, -1.5, 1.5)} {double.Clamp(7.0, -1.5, 1.5)} {double.Clamp(0.25, -1.5, 1.5)}")
print("{decimal.Clamp(0.01m, 0.10m, 1)} {decimal.Clamp(3, 0.10m, 1)} {decimal.Clamp(0.5m, 0.10m, 1)}")

// the size of a number without its sign, and the sign alone
print("{int.Abs(-7)} {long.Abs(7)} {short.Abs(-128)}")
print("{double.Abs(-2.5)} {float.Abs(2.5f)} {decimal.Abs(-1.50m)}")
print("{int.Sign(-7)} {int.Sign(0)} {long.Sign(long.MaxValue)}")
print("{double.Sign(-0.1)} {double.Sign(-0.0)} {float.Sign(3.5f)}")
print("{decimal.Sign(-0.1m)} {decimal.Sign(0.00m)} {decimal.Sign(3)}")
```

Case: [types/math-whole-numbers.kz](../corpus/types/math-whole-numbers.kz)
```kurz
// a whole number to a power that is an `int` of 0 or more
print("{int.Pow(2, 10)} {int.Pow(7, 0)} {int.Pow(0, 0)} {int.Pow(-3, 3)}")
print("{ulong.Pow(3, 40)} {long.Pow(-2, 63)}")
print("{byte.Pow(255, 1)} {sbyte.Pow(-2, 7)}")

// the root, its fraction dropped
print("{int.Sqrt(15)} {int.Sqrt(16)} {int.Sqrt(0)}")
print("{ulong.Sqrt(ulong.MaxValue)} {long.Sqrt(long.MaxValue)} {int.Sqrt(int.MaxValue)}")

// the greatest number that divides both, never below 0; of 0 and 0 it is 0
print("{int.GreatestCommonDivisor(54, 24)} {int.GreatestCommonDivisor(-54, 24)} {int.GreatestCommonDivisor(0, -5)} {int.GreatestCommonDivisor(0, 0)}")
print("{byte.GreatestCommonDivisor(128, 0)} {ulong.GreatestCommonDivisor(ulong.MaxValue, 2)}")
```

Case: [types/math-bits-counted.kz](../corpus/types/math-bits-counted.kz)
```kurz
// the zeros above the highest 1 and below the lowest one, of as many bits as the type has
print("{int.LeadingZeroCount(1)} {byte.LeadingZeroCount(1)} {int.LeadingZeroCount(-1)} {ulong.LeadingZeroCount(0)}")
print("{int.TrailingZeroCount(8)} {long.TrailingZeroCount(-1)} {sbyte.TrailingZeroCount(0)} {uint.TrailingZeroCount(0)}")
print("{int.PopCount(-1)} {long.PopCount(4096)} {byte.PopCount(255)} {short.PopCount(0)}")

// the bits that leave at one end come in at the other; the count goes by the width, and one below 0 turns the other way
print("{int.RotateLeft(int.MinValue, 1)} {int.RotateRight(1, 1)} {byte.RotateLeft(192, 1)}")
print("{ushort.RotateLeft(0xEFBE, 8)} {ushort.RotateRight(0x3412, 24)}")
print("{long.RotateLeft(1, 64)} {ulong.RotateLeft(2, -1)} {sbyte.RotateRight(1, 9)}")
```

Case: [types/math-not-a-number.kz](../corpus/types/math-not-a-number.kz)
```kurz
// what is no number goes on through the smaller and the greater of two, and stays between two bounds
double none = double.FromBits(0x7FF8000000000000UL)
double endless = double.MaxValue * 2.0
print("{double.Min(none, 1)} {double.Max(1, none)} {double.Clamp(none, 0, 1)}")
// -0 stands below 0
print("{double.Min(0.0, -0.0)} {double.Max(-0.0, 0.0)}")
print("{float.Min(0.0f, -0.0f)} {float.Max(-0.0f, 0.0f)}")

print("{double.IsNaN(none)} {double.IsNaN(endless)} {double.IsNaN(1.5)}")
print("{double.IsInfinity(none)} {double.IsInfinity(-endless)} {double.IsInfinity(double.MaxValue)}")
print("{double.IsFinite(0.0)} {float.IsFinite(float.MaxValue)} {double.IsFinite(none)}")
```

Case: [types/math-pure.kz](../corpus/types/math-pure.kz)
```kurz
pure double Half(int a, int b) => double.Min(double(int.Max(a, b)) / 2.0, 0.5)

print(int.Max(3, 7))
print(Half(1, 2))
```

Case: [types/math-abs-overflow.kz](../corpus/types/math-abs-overflow.kz)
```kurz
int Size(int n) => int.Abs(n)

print(Size(-2147483647))
print(Size(int.MinValue))
```

Case: [types/math-pow-overflow.kz](../corpus/types/math-pow-overflow.kz)
```kurz
// the whole power counts, and one of an odd exponent may reach the smallest value
print(int.Pow(2147483647, 1))
print(int.Pow(-2, 31))
print(int.Pow(2, 31))
```

Case: [types/math-pow-negative.kz](../corpus/types/math-pow-negative.kz)
```kurz
// a whole number to a power below 0 is a fraction
print(int.Pow(2, -1))
```

Case: [types/math-root-negative.kz](../corpus/types/math-root-negative.kz)
```kurz
// a whole number has no root below 0
print(int.Sqrt(-4))
```

Case: [types/math-clamp-bounds.kz](../corpus/types/math-clamp-bounds.kz)
```kurz
double Held(double low, double high) => double.Clamp(1, low, high)
print(Held(2, 1))
```

Case: [types/math-sign-of-none.kz](../corpus/types/math-sign-of-none.kz)
```kurz
// what is no number has no sign
print(double.Sign(0.0 / 0.0))
```

Case: [types/math-of-another-type.kz](../corpus/types/math-of-another-type.kz)
```kurz
x = 2.5
print(int.Max(1, x))
```

Case: [types/math-function-as-value.kz](../corpus/types/math-function-as-value.kz)
```kurz
// a function of a number has no value of its own: `x => double.Sqrt(x)` is one that calls it
root = double.Sqrt
print(root)
```

Case: [types/math-no-such-function.kz](../corpus/types/math-no-such-function.kz)
```kurz
// a `decimal` has the functions that are exact on it, and no root
print(decimal.Sqrt(2m))
```

Case: [types/math-secret.kz](../corpus/types/math-secret.kz)
```kurz
// neither the greater of two secrets nor a function of one is built to take the same time for each
greatest = int.Max(Secret(1), 2)
print(greatest == 2)
```

### T44 (assumed, §4) Rounding, and the operations that are exact

`N.Floor(x)` is the nearest whole number not above `x`, `N.Ceiling(x)` the nearest one not below it, `N.Truncate(x)` the
one toward zero, and `N.Round(x)` the nearest one, a number halfway between two to the even one, for `double`, `float` and
`decimal`; each gives a value of its type, `-0` for `double.Round(-0.5)` among them. `N.Round(x, mode)` rounds the way of
a `MidpointRounding`, an `enum` every file sees with C#'s names and numbers: `ToEven`, `AwayFromZero`, `ToZero`,
`ToNegativeInfinity`, `ToPositiveInfinity`, of which the last three go toward zero, down or up whatever stands behind the
point; a declaration of a file that takes its name is `redeclared` (V9). `N.Round(x, digits)` and `N.Round(x, digits, mode)` keep so many digits after the point, 0 to 15 of a `double`, 0
to 6 of a `float` and 0 to 28 of a `decimal`; another number of digits raises `invalid-input`. A second argument that is neither
an `int`, to which a shorter integer widens (T23), nor a `MidpointRounding` is `argument-mismatch`, with the forms of `Round` listed (F13). NaN and an infinity stay what they are in each of these
functions, and a number below 0 that is rounded to 0 is `-0`, `double.Round(-0.001, 2)` among them. A `decimal` that has no more digits after the point than are
kept stays as it is, `1.50` for `decimal.Round(1.50m, 28)`, and another one has as many as are kept, `2.00` for `decimal.Round(1.999m, 2)`.

A `double` is rounded to digits by the number it is and not by the text it is written as: `2.675` is
2.67499999999999982236431605997495353221893310546875, so that `double.Round(2.675, 2)` is `2.67`. C#'s `Math.Round`
multiplies by 100, rounds and divides, and gives `2.68`. The result is the `double` nearest to the decimal number that
the rounding gives. So an `x` whose neighbours lie far enough apart stays as it is: from 2^53
units of the last digit kept on where it goes to the nearest, and from 2^55 on in the three ways that go in one direction; for a `float` from 2^24 and 2^26 of them on.

`double.Sqrt(x)`, `double.FusedMultiplyAdd(a, b, c)`, which is `a * b + c` rounded once, `double.Abs(x)` and
`double.CopySign(x, sign)`, the size of `x` with the sign of `sign`, are operations of IEEE 754, each the `double`
nearest to the true result, and so are those of `float`. The root of a number below 0 is NaN. `double.IsNaN(x)`,
`double.IsInfinity(x)` and `double.IsFinite(x)`, which is neither, give a `bool`. What the bits of a NaN are that an
operation gives is the processor's.

`double.Pi`, `double.E` and `double.Tau`, twice pi, are constants (T6), each the `double` nearest to the number, and
`float` has them as the nearest `float`.

Case: [types/math-rounded.kz](../corpus/types/math-rounded.kz)
```kurz
// down, up, toward zero, and to the nearest
print("{double.Floor(-2.5)} {double.Ceiling(-2.5)} {double.Truncate(-2.5)} {double.Round(-2.5)}")
// halfway between two, to the even one
print("{double.Round(2.5)} {double.Round(3.5)} {double.Round(-0.5)}")

// the way is C#'s
for x in [2.5, -2.5] {
    print("{double.Round(x, MidpointRounding.ToEven)} {double.Round(x, MidpointRounding.AwayFromZero)} {double.Round(x, MidpointRounding.ToZero)} {double.Round(x, MidpointRounding.ToNegativeInfinity)} {double.Round(x, MidpointRounding.ToPositiveInfinity)}")
}

// to so many digits after the point, by the number itself: 2.675 is a little less than it is written
print("{double.Round(2.675, 2)} {double.Round(1234.5678, 2)} {double.Round(0.125, 2)} {double.Round(0.125, 2, MidpointRounding.AwayFromZero)}")
print("{double.Round(-1.234, 2, MidpointRounding.ToNegativeInfinity)} {double.Round(-1.234, 2, MidpointRounding.ToPositiveInfinity)}")
print("{float.Round(0.15f, 1)} {float.Round(2.5f)} {double.Round(1e20, 15)}")

print("{decimal.Floor(-1.5m)} {decimal.Ceiling(-1.5m)} {decimal.Truncate(-1.5m)} {decimal.Round(2.5m)}")
print("{decimal.Round(2.345m, 2)} {decimal.Round(2.345m, 2, MidpointRounding.AwayFromZero)} {decimal.Round(1.45m, 1, MidpointRounding.AwayFromZero)} {decimal.Round(1.50m, 28)}")
```

Case: [types/math-exact-operations.kz](../corpus/types/math-exact-operations.kz)
```kurz
// the root is the nearest `double` to the true one
print("{double.Sqrt(2.0)} {float.Sqrt(2.0f)} {double.Sqrt(-1.0)} {double.Sqrt(-0.0)}")
// 0.1 is a little more than a tenth, which a product rounded before the sum loses
x = 0.1
print("{x * 10.0 - 1.0} {double.FusedMultiplyAdd(x, 10, -1)}")
print("{double.CopySign(3, -0.0)} {double.CopySign(-3, 1)} {float.CopySign(2.5f, -1f)}")
```

Case: [types/math-constants.kz](../corpus/types/math-constants.kz)
```kurz
print("{double.Pi} {double.E} {double.Tau}")
print("{float.Pi} {float.E} {float.Tau}")
print(double.Pi * 2.0 == double.Tau)

// a constant stands as a parameter's default
double Area(double radius, double pi = double.Pi) => pi * radius * radius

print(Area(2.0))
```

Case: [types/math-round-digits.kz](../corpus/types/math-round-digits.kz)
```kurz
// a `double` has no more than 15 digits that a rounding can keep
print(double.Round(1.5, 16))
```

Case: [types/math-rounding-declared.kz](../corpus/types/math-rounding-declared.kz)
```kurz
// `MidpointRounding` is a type that every file sees, as `string` is, and none declares it again
enum MidpointRounding { Nearest, Down }
print(1)
```

Case: [types/math-round-forms.kz](../corpus/types/math-round-forms.kz)
```kurz
// the second is the number of digits or the way
print(double.Round(2.5, "up"))
```

### T45 (decided, §4) The functions that a library calculates

No instruction gives these functions of `double` and `float` with the same bits on every processor *(assumed, §4: which functions there are, their names, which are C#'s, and angles in radians)*: the roots `Cbrt(x)` and `Hypot(x, y)`, the long side of a right triangle whose short sides are `x` and `y`; `Pow(x, y)`; `Exp(x)`,
`Exp2(x)`, `Exp10(x)` and `ExpM1(x)`, which is `Exp(x) - 1`; `Log(x)`, to the base `E`, `Log2(x)`, `Log10(x)` and
`LogP1(x)`, which is `Log(1 + x)`; `Sin(x)`, `Cos(x)`, `Tan(x)`, `Asin(x)`, `Acos(x)`, `Atan(x)` and `Atan2(y, x)`, with
angles in radians; and `Sinh(x)`, `Cosh(x)`, `Tanh(x)`, `Asinh(x)`, `Acosh(x)` and `Atanh(x)`.

Kurz calculates them with code of its own, so that a program gets the same bits on every system and on every processor (§4), where C# and Rust call the C library of the system. *(assumed, §4: what
follows, no question of the pass.)* Each of these functions, for every argument, gives a result less than one unit in its last place away from the true one, the unit being the distance from the result
to the next number of its type away from 0. That alone makes no result the exact one where the true one is a power of 2's neighbour towards 0, which stands half a unit away; `double.Log2(8)` is 3 and
`double.Pow(10, 2)` is 100. A `float` function calculates in a `double` and rounds once at the end, which keeps the bound in units of a `float`. The ends are those of IEEE 754 and of C's Annex F: NaN
goes on, but for `Pow(x, 0)` and `Pow(1, y)`, which are 1, and for `Hypot` with an infinity, which is infinity; `Log(0)` is `-Infinity`; a function outside its domain, `Log(-1)` or `Asin(2)`, gives
NaN and raises nothing; and a function that goes through 0 keeps the sign of `-0`. A NaN that one of them gives is `double.FromBits(0x7FF8000000000000UL)` whatever went in, and of a `float`
`float.FromBits(0x7FC00000U)`.

Case: [types/math-library.kz](../corpus/types/math-library.kz)
```kurz
print("{double.Exp(0)} {double.Exp(1)} {double.Exp2(3)} {double.Exp10(3)}")
// near 0, where `Exp(x) - 1` and `Log(1 + x)` lose the digits of `x`
print("{double.ExpM1(1e-10)} {double.LogP1(1e-10)}")
print("{double.Log(double.E)} {double.Log2(8)} {double.Log10(1000)} {double.Log(-1)}")
print("{double.Pow(2, 0.5)} {double.Pow(2, 10)} {double.Pow(10, -3)}")
print("{double.Cbrt(27)} {double.Hypot(3, 4)}")

// an angle is in radians
print("{double.Sin(double.Pi / 6.0)} {double.Cos(double.Pi / 3.0)} {double.Tan(double.Pi / 4.0)}")
// `Pi` is a little less than pi, and this is what is missing
print(double.Sin(double.Pi))
print("{double.Asin(1)} {double.Acos(-1)} {double.Atan(1)} {double.Atan2(1, -1)}")
print("{double.Sinh(1)} {double.Cosh(1)} {double.Tanh(1)}")
print("{double.Asinh(1)} {double.Acosh(2)} {double.Atanh(0.5)}")
print("{float.Sin(1f)} {float.Exp(2f)}")
```

Case: [types/math-ends.kz](../corpus/types/math-ends.kz)
```kurz
double endless = double.MaxValue * 2.0
double none = double.FromBits(0x7FF8000000000000UL)

print("{double.Exp(-endless)} {double.Exp(endless)} {double.Exp(-1000)} {double.Exp(1000)}")
print("{double.Log(0)} {double.Log(-0.1)} {double.Log(endless)} {double.Log(1)}")
// a function that goes through 0 keeps its sign
print("{double.Sin(-0.0)} {double.Tan(-0.0)} {double.ExpM1(-0.0)} {double.Cbrt(-0.0)}")
print("{double.Sin(endless)} {double.Asin(1.5)} {double.Acosh(0.5)}")

// a power of 0 is 1 whatever stands under it, and 1 to any power is 1
print("{double.Pow(none, 0)} {double.Pow(1, none)} {double.Pow(-2, 0.5)} {double.Pow(0, -1)}")
print("{double.Pow(-2, 2000)} {double.Pow(-2, 2001)} {double.Pow(-0.0, 2)} {double.Pow(-0.0, 3)}")
print("{double.Sin(none)} {double.Exp(none)} {double.Hypot(1, none)}")
print("{double.Atanh(1)} {double.Atanh(-1)} {double.Tanh(endless)} {double.Tanh(-endless)}")
print("{double.Atan2(0, -1)} {double.Atan2(-0.0, -1)} {double.Atan2(0, 1)} {double.Atan2(-0.0, 1)}")
print("{double.Hypot(endless, none)} {double.Hypot(double.MaxValue, double.MaxValue)}")
```

Case: [types/math-same-bits.kz](../corpus/types/math-same-bits.kz)
```kurz
// the bits of what each function gives for 2000 arguments, one after the other: the same on every system and every processor
ulong Mixed(ulong seed) {
    first = (seed ^ (seed >> 30)) *% 0xBF58476D1CE4E5B9UL
    second = (first ^ (first >> 27)) *% 0x94D049BB133111EBUL
    return second ^ (second >> 31)
}

// a number of either sign between 2 to the -20th and 2 to the 10th
double Argument(ulong n) {
    bits = Mixed(n *% 0x9E3779B97F4A7C15UL)
    power = 1003UL + ((bits >> 52) & 0x7FFUL) % 30UL
    return double.FromBits((bits & 0x800FFFFFFFFFFFFFUL) | (power << 52))
}

void Told(string name, (double) => double f) {
    mut ulong sum = 0
    for n in 1..2000 {
        sum = (sum ^ f(Argument(ulong(n))).Bits) *% 0x100000001B3UL
    }

    print("{name} {sum:x16}")
}

Told("Cbrt", x => double.Cbrt(x))
Told("Exp", x => double.Exp(x))
Told("Exp2", x => double.Exp2(x))
Told("Exp10", x => double.Exp10(x))
Told("ExpM1", x => double.ExpM1(x))
Told("Log", x => double.Log(double.Abs(x)))
Told("Log2", x => double.Log2(double.Abs(x)))
Told("Log10", x => double.Log10(double.Abs(x)))
Told("LogP1", x => double.LogP1(double.Abs(x)))
Told("Sin", x => double.Sin(x))
Told("Cos", x => double.Cos(x))
Told("Tan", x => double.Tan(x))
Told("Asin", x => double.Asin(x))
Told("Acos", x => double.Acos(x))
Told("Atan", x => double.Atan(x))
Told("Sinh", x => double.Sinh(x))
Told("Cosh", x => double.Cosh(x))
Told("Tanh", x => double.Tanh(x))
Told("Asinh", x => double.Asinh(x))
Told("Acosh", x => double.Acosh(1.0 + double.Abs(x)))
Told("Atanh", x => double.Atanh(x))
Told("Pow", x => double.Pow(double.Abs(x), 1.0 / 3.0))
Told("Hypot", x => double.Hypot(x, 1.0))
Told("Atan2", x => double.Atan2(x, -0.75))
// far from 0, where an angle needs more digits of pi than a `double` has
Told("Sin", x => double.Sin(x * 1e300))
```

### T36 (decided, §12) `instant`, a reading of the monotonic clock

`instant` is the type of a reading of the monotonic clock, which `instant.Now` gives (S25), and a
core word (L19) (§12, the monotonic clock). It is a time type with rules of its own, and
this rule and S25 state every form a reading takes: a rule that names the time types reaches a
reading only where one of them names it, so that T29's widening and its conversions and T31's unary
`-` take none *(assumed, §12: a reading has no wide variant, a default, below, and a negated
reading has no meaning)*. `b - a` of two readings is a `duration`, negative where
`a` is the later (§12), and it raises `overflow` (E3) where the difference
leaves the range of a `duration`, in every build, as T31 says of the time types (§12).
A reading plus or less a `duration` is an
`instant`, and `+` and `-` raise `overflow` where the result leaves the range, in every build, as
T31 says of the other time types, so that a bound is checked by what has passed, `instant.Now -
start >= limit`, and not by the sum `start + limit` (§12). *(assumed, §12:
the defaults: a reading holds 64 bits of nanoseconds, signed, counted
from the clock's zero, and has no wide variant; `<`, `<=`, `>`, `>=`, `==` and `!=` compare two
readings, inside a `data` value and as a map's key too; and a reading converts to no `timestamp` and
no integer, and from neither.)*

Of the operators, a reading takes these and no other: `-` with a reading, `+` and `-` with a
`duration` on its right, `+` with a `duration` on its left, and the six comparisons with a reading.
Every other operator and operand is `type-mismatch` (T18): two readings added, a `duration` less a
reading, `*`, `/` and `%` on a reading, a reading beside a `timestamp`, a `longduration`, a
`longtimestamp` or an integer, the unary `-` of a reading, and a reading where an integer or a
`timestamp` is required. A comparison of a reading with `null` is `type-mismatch` (N6), and a
conversion of one to `string` is `not supported` (T10), as for every time type. *(assumed, §12, each
from the forms of the other time types: a `duration` plus a reading is a reading, as `+` takes a
`timestamp` and a `duration` in either order, where C#'s `DateTime` and Rust's `Instant` take the
`duration` on the right alone; two readings added and a `duration` less a reading are refused, since
a sum of two points in time and a span less a point mean nothing, and C# and Rust take neither; a
reading beside the wide pair is refused, since a reading has no wide variant to widen into; and the
unary `-` of a reading is refused, since the round gives a negated reading no meaning.)*

A conversion written into `instant` from another type is `type-mismatch`, as one from a `duration`
into a `timestamp` is (T13) *(assumed, §12: a reading that no conversion from another type makes)*,
and `instant(t)` of a reading is that reading, as every time type converts into itself *(assumed,
§12: from the forms of the other time types)*. A `raw` block reads a reading's bits through a
pointer as it reads any value's (R10), and the bits are the nanoseconds since the clock's zero
*(assumed, §12: the 64 bits of nanoseconds, a default)*.

Case: [types/instant-difference.kz](../corpus/types/instant-difference.kz)
```kurz
instant Reading(long nanoseconds) {
    long bits = nanoseconds
    raw {
        return *Ptr<instant>(&bits)
    }
}

instant a = Reading(5000000000)
instant b = Reading(5405000000000)
print(b - a == 90min)
print(a - b == -90min)
print(a - a == 0s)
```

Case: [types/instant-sum.kz](../corpus/types/instant-sum.kz)
```kurz
instant Reading(long nanoseconds) {
    long bits = nanoseconds
    raw {
        return *Ptr<instant>(&bits)
    }
}

instant a = Reading(5000000000)
print(a + 90min == Reading(5405000000000))
print(a - 5s == Reading(0))
print(90min + a == Reading(5405000000000))
```

Case: [types/instant-comparison.kz](../corpus/types/instant-comparison.kz)
```kurz
instant Reading(long nanoseconds) {
    long bits = nanoseconds
    raw {
        return *Ptr<instant>(&bits)
    }
}

instant a = Reading(1)
instant b = Reading(2)
instant c = Reading(2)
print(a < b)
print(b <= c)
print(b > a)
print(a >= b)
print(b == c)
print(a != c)
```

Case: [types/instant-in-data.kz](../corpus/types/instant-in-data.kz)
```kurz
instant Reading(long nanoseconds) {
    long bits = nanoseconds
    raw {
        return *Ptr<instant>(&bits)
    }
}

data Mark(instant At)

print(Mark(Reading(7)) == Mark(Reading(7)))
print(Mark(Reading(7)) == Mark(Reading(8)))
```

Case: [types/instant-map-key.kz](../corpus/types/instant-map-key.kz)
```kurz
instant Reading(long nanoseconds) {
    long bits = nanoseconds
    raw {
        return *Ptr<instant>(&bits)
    }
}

mut seen = Map<instant, string>()
seen[Reading(7)] = "first"
seen[Reading(7)] = "again"
seen[Reading(8)] = "other"
print(seen.Count)
```

Case: [types/instant-identity.kz](../corpus/types/instant-identity.kz)
```kurz
instant Reading(long nanoseconds) {
    long bits = nanoseconds
    raw {
        return *Ptr<instant>(&bits)
    }
}

instant a = Reading(42)
print(instant(a) == a)
```

Case: [types/instant-difference-overflow.kz](../corpus/types/instant-difference-overflow.kz)
```kurz
duration Between(instant a, instant b) => b - a

long low = -9223372036854775807 - 1
long high = 9223372036854775807
raw {
    instant first = *Ptr<instant>(&low)
    instant last = *Ptr<instant>(&high)
    print(Between(first, last))
}
```

Case: [types/instant-overflow-release.kz](../corpus/types/instant-overflow-release.kz)
```kurz
instant Later(instant t, duration d) => t + d

long bits = 9223372036854775807
raw {
    instant last = *Ptr<instant>(&bits)
    print(Later(last, 1ns))
}
```

Case: [types/instant-overflow-lower.kz](../corpus/types/instant-overflow-lower.kz)
```kurz
instant Earlier(instant t, duration d) => t - d

long bits = -9223372036854775807 - 1
raw {
    instant first = *Ptr<instant>(&bits)
    print(Earlier(first, 1ns))
}
```

Case: [types/instant-not-integer.kz](../corpus/types/instant-not-integer.kz)
```kurz
int Count(instant t) => t
```

Case: [types/instant-not-timestamp.kz](../corpus/types/instant-not-timestamp.kz)
```kurz
timestamp At(instant t) => t
```

Case: [types/instant-plus-instant.kz](../corpus/types/instant-plus-instant.kz)
```kurz
instant Twice(instant t) => t + t
```

Case: [types/instant-duration-less-reading.kz](../corpus/types/instant-duration-less-reading.kz)
```kurz
duration Back(instant t) => 1s - t
```

Case: [types/instant-times-integer.kz](../corpus/types/instant-times-integer.kz)
```kurz
instant Twice(instant t) => t * 2
```

Case: [types/instant-conversion.kz](../corpus/types/instant-conversion.kz)
```kurz
print(instant(5s))
```

### T14 (assumed, §4) Out of range and division by zero

An index that is out of range raises the exception `index-out-of-range`, and a division by zero, of
integers or of `decimal`, `divide-by-zero` (E3). What `%` by zero, a floating-point division by zero and a division of
literals by the literal zero do is T25.

Case: [types/float-remainder-by-zero.kz](../corpus/types/float-remainder-by-zero.kz)
```kurz
double Rest(double a, double b) => a % b

r = Rest(1.0, 0.0)
print(r != r)
```
Case: [types/chars-item-outside.kz](../corpus/types/chars-item-outside.kz)
```kurz
// five bytes and two characters
s = "é€"
at = 2
print(s.Chars[at])
```

Case: [types/index-out-of-range.kz](../corpus/types/index-out-of-range.kz)
```kurz
xs = List<int>()
print(xs[0])
```

Case: [types/divide-by-zero.kz](../corpus/types/divide-by-zero.kz)
```kurz
int Divide(int a, int b) => a / b

print(Divide(10, 2))
print(Divide(10, 0))
```

### T25 (decided, §4) Division by zero, in detail

An integer `%` by zero raises `divide-by-zero`, as `/` by zero does: both are the same instruction of the machine, and C# throws the same exception
for both; `decimal` and the floating-point types follow below. A floating-point division by zero does not raise: it yields an infinity, or NaN for
`0.0 / 0.0`, as IEEE 754 and C# have it, and a floating-point `%` by zero yields NaN, as there; `decimal` raises as the integers do, as C# throws for
it. A division or a remainder of literals by the literal `0`, `10 / 0`, which T6 would otherwise fold at compile time, is the compile error
`constant-divide-by-zero`, because that division can never succeed. The error
is for a divisor that is a constant zero whatever the dividend, `x / 0` with
a run-time `x` and `1 / (1 - 1)` with a folded divisor included, as C# reports a constant divisor of zero; it is for the integer types and `decimal`,
as there, so `1m / 0m` is the error too; and a floating-point division by a constant zero, `1.0 / 0`, is no error and yields the infinity or NaN
above, as there.

Case: [types/float-remainder-by-zero.kz](../corpus/types/float-remainder-by-zero.kz)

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

Case: [types/decimal-divide-by-zero.kz](../corpus/types/decimal-divide-by-zero.kz)
```kurz
decimal Divide(decimal a, decimal b) => a / b

print(Divide(1m, 0m))
```

Case: [types/constant-zero-divisor.kz](../corpus/types/constant-zero-divisor.kz)
```kurz
int x = 5
print(x / 0)
// a constant zero divisor is the error whatever the dividend (T25)
```

Case: [types/constant-divide-by-zero.kz](../corpus/types/constant-divide-by-zero.kz)
```kurz
print(10 / 0)
```

Case: [types/remainder-by-zero.kz](../corpus/types/remainder-by-zero.kz)
```kurz
int Rest(int a, int b) => a % b

print(Rest(10, 3))
print(Rest(10, 0))
```

### T15 (decided, §4) Strings

A string is UTF-8 and immutable. It is indexed through `.Bytes` or `.Chars`; indexing the string itself is the compile error `string-index`.
No flag changes the encoding: text is converted at the edges. A string holds at most as many bytes as the largest `int`, so that
`s.Bytes.Count` is an `int` that holds every count; an operation that would make a longer string, an interpolation, `string.FromRaw(p, n)`
(R15) or `string.Join` (X6), raises `allocation-failed` with the count it asked for, as C#'s `new string('a', int.MaxValue)` throws
`OutOfMemoryException` (§4). A string has no `+` (T18). No case shows that sentence: a case would build a string of 2 GiB, and the error
line of `allocation-failed` names no line a header could expect.

`s.Bytes` is a `Bytes` (M9), a value of its own (M3): the bytes of a string made while the program
runs are shared with it, and those of a literal copied *(assumed: as §4 marks it)*.
`string.FromUtf8(b)` makes a string of the bytes of `b`, and its return type is `string |
InvalidUtf8` (O1), where `data InvalidUtf8(int At)` holds in `At` the count of the bytes in front of
the first sequence that is not UTF-8, as Rust's `valid_up_to` counts them; `string.FromUtf8Lossy(b)`
makes a string in which each such sequence reads U+FFFD; and where the bytes have a block, the string
shares it (§4). The lossy form writes one U+FFFD for each maximal part of a sequence, as Rust counts
them, and `InvalidUtf8` is a `data` type every file sees, declared before the file's own types, so
that a file's own `data InvalidUtf8` is `redeclared` (V9), as a file's own `data Invalid` is (D18)
*(assumed: as §4 marks them)*.

Case: [types/string-bytes.kz](../corpus/types/string-bytes.kz)
```kurz
s = "aä"
print(s.Bytes.Count)
print(s.Bytes[0])
```

Case: [types/string-byte-beside-change.kz](../corpus/types/string-byte-beside-change.kz)
```kurz
// the byte is one of the text that stood in `said` before the call in the brackets changed it
int Changed(mut string word) {
    word = "zz{word.Bytes.Count}"
    return 1
}

mut said = "abc{1}"
print("{said.Bytes[Changed(mut said)]} then {said}")
```

Case: [types/string-index.kz](../corpus/types/string-index.kz)
```kurz
s = "abc"
print(s[0])
```

Case: [types/string-chars.kz](../corpus/types/string-chars.kz)
```kurz
s = "aä😀"
print(s.Chars.Count)
print(s.Bytes.Count)
```

Case: [types/string-bytes-value.kz](../corpus/types/string-bytes-value.kz)
```kurz
s = "hé"
print(s.Bytes)
t = "{s}!"
mut b = t.Bytes
print(b)
b.Add(33)
print(b.Count)
print(t)

// the parts of a path are texts as any other (issue K1418)
print(Path.GetFileName("ab/a.kz").Bytes)
print(Path.GetDirectoryName(Path.Combine("a", "b")).Bytes)
print(Path.GetExtension("a.kz").Bytes)
print(Path.GetDirectoryName("a").Bytes)
```

Case: [keywords/into-bytes.kz](../corpus/keywords/into-bytes.kz)
```kurz
keyword letter <byte n> into letters {
    n
}

List<byte> letters

letter 104
letter 105

// the string shares the bytes of the executable, which nothing counts and nothing frees
s = string.FromUtf8Lossy(letters)
t = s
print("{s} {t} {letters.Count}")
match string.FromUtf8(letters) {
    string u => print("{u}!")
    InvalidUtf8 => print("no text")
}

print(s.Bytes.Count)
```

Case: [types/string-from-utf8.kz](../corpus/types/string-from-utf8.kz)
```kurz
mut b = Bytes()
b.Add(104)
b.Add(105)
match string.FromUtf8(b) {
    string s => print(s)
    InvalidUtf8 e => print(e.At)
}
b.Add(195)
b.Add(40)
b.Add(33)
match string.FromUtf8(b) {
    string s => print(s)
    InvalidUtf8 e => print(e.At)
}
print(string.FromUtf8Lossy(b))
```

Case: [types/invalid-utf8-redeclared.kz](../corpus/types/invalid-utf8-redeclared.kz)
```kurz
data InvalidUtf8(int At)

print(InvalidUtf8(1))
```

### T16 (decided, §4) What `.Chars` yields

`.Chars` yields the Unicode code points of the string, one element for each code point. It
yields neither UTF-16 units, as a C# string does, nor what a reader calls a character: grapheme
clusters are left to a library.

Case: [types/string-chars.kz](../corpus/types/string-chars.kz)

Case: [strings/text-builder-chars-changed.kz](../corpus/strings/text-builder-chars-changed.kz)
```kurz
mut tb = TextBuilder("aéb")

// the loop walks the characters the text held where it started
for c in tb.Chars {
    tb.Append("-{c}")
}
print(tb)
print("{tb.Chars.Count} {tb.Chars[1]}")
print(tb.Chars)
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

Case: [types/chars-item-outside.kz](../corpus/types/chars-item-outside.kz)

### T21 (decided, §4) `char`

The element type of `.Chars` is `char`: one Unicode code point, in 32 bits. It is not the `char`
of C#, which is one UTF-16 unit and cannot hold every code point. The string stays UTF-8
whatever its `.Chars` are used for: they are decoded one at a time while the string is walked,
and no second copy of the text is built. Four bytes are used only where a `char` is stored.

A `char` literal is one code point between single quotes, `'a'`, with the escapes of L7 and L16; more than one code point between the quotes is the compile error `syntax` (E4) (against no literal, under which every comparison
of a character goes through `.Chars` or `char(97)`; the cost is a second quote in the lexer). Anything but exactly one code point between the quotes is `syntax`, the empty `''` included, as C# refuses it; the quote itself is
written `\'`, as in C#, and a bare `'` between the quotes ends the literal, so `'''` is an empty literal followed by a quote that opens one that never closes, and `syntax`.
A `{` between the quotes is the character and needs no `\{`. A line break between the quotes is `syntax` too, since a literal of one line cannot hold one, as in C#; a tab and a bare `"` between them are one code
point and need no escape. The case of A8 walks the `.Chars` of a string and prints each one.

Case: [types/char-brace.kz](../corpus/types/char-brace.kz)
```kurz
c = '{'
print(c)
// a `{` between the quotes is the character and needs no escape (T21)
```

Case: [types/char-literal-triple.kz](../corpus/types/char-literal-triple.kz)
```kurz
c = '''
print(c)
```

Case: [types/char-literal-empty.kz](../corpus/types/char-literal-empty.kz)
```kurz
c = ''
print(c)
```

Case: [types/char-quote-escape.kz](../corpus/types/char-quote-escape.kz)
```kurz
c = '\''
print(c)
```

Case: [values/text-more.kz](../corpus/values/text-more.kz)
```kurz
flags Access { Read, Write, Run }

print(1.0)
print(0.5f)
print(1.50m)
print(90min)
print(Access.Read | Access.Write)
for c in "ab".Chars {
    print(c)
}
```

Case: [types/char-literal.kz](../corpus/types/char-literal.kz)
```kurz
c = 'a'
print(c)
print(c == 'a')
d = 'b'
print(d == c)
print(d == 'b')
```

Case: [types/char-literal-two.kz](../corpus/types/char-literal-two.kz)
```kurz
c = 'ab'
print(c)
```

### T32 (decided, §4) Comparing strings

`==` and `<` on two strings compare them by their code points, ordinal, as Rust compares two `str`
values; in UTF-8 that is the order of their bytes. A change of case and the reading of a number from
a string take no culture, and a sort for a reader's culture is a library's, which takes the culture
as an argument (§4, against the culture of the machine, as C#'s `string.Compare` takes it, and
against no `<` on strings). *(assumed, §4: that `!=`, `<=`, `>` and `>=` follow `==` and `<`)*

Case: [types/string-order.kz](../corpus/types/string-order.kz)
```kurz
void Show(string a, string b) {
    print("{a < b} {a <= b} {a > b} {a >= b}")
}

Show("", "a")
Show("a", "ab")
Show("ab", "b")
Show("b", "b")
Show("é", "z")
Show("😀", "\uFFFF")
Show("a\0", "a")
```

Case: [types/string-order-literals.kz](../corpus/types/string-order-literals.kz)
```kurz
print("\uFFFF" < "😀")
print("z" < "é")
print("b" > "b")
```

### T17 (decided, §4) Generics

Generic types are written as in C#: `List<int>`, `Map<int, User>`. `void` is no type argument:
`List<void>`, `Map<string, void>` and `Other<void>()` are the compile error `void-type-argument`
where `void` is written, as C# refuses it (CS1547), while the result of a function type inside a
type argument, `List<(int) => void>`, stands (§4). *(assumed, §4: the id, named for what it
refuses)*

Case: [values/list.kz](../corpus/values/list.kz)
```kurz
mut xs = List<int>()
xs.Add(4)
xs.Add(5)
print(xs.Count)
print(xs[1])
```

Case: [types/void-type-argument.kz](../corpus/types/void-type-argument.kz)
```kurz
fs = List<(int) => void>()
names = Map<string, void>()
print(fs.Count + names.Count)
```

### T19 (decided, §4) Declaring generic functions and types

A generic function or type lists its type parameters between `<` and `>` after its name. A type parameter is limited to
the types that implement an interface by naming the interface after a colon: `T Max<T: Comparable>(T a, T b)`. `where`
keeps its one meaning, the constraint on a value (record, section 13). A use names the type arguments, or leaves them to
be inferred (T27). A call of a function that writes a type parameter as the first case of its result gives the type
argument whole, a union too (O1). An argument whose type does not meet the limit is the compile error `type-mismatch`. An
interface may take type parameters too, and each list of type arguments gives each class that implements it a table of
its own (§4, against a compile error). Whether one class may implement such an interface with two lists of type
arguments, whether a generic class may implement it with its own type parameter, and what a class that names it without
type arguments is stand open (§14).

Issue K605 holds the questions behind the rest of this rule (§4), each part named by its question there, Qn, or as one of the six defaults the issue
states. Several limits are joined by `+`: `T: Shape + Named` limits `T` to the types that implement both, and `&` there is `syntax`, as any other token
there is. A limit names an interface, or a class that can have derived classes: every class, since Kurz has no `sealed` (K7), and no actor, since no
class derives from an actor (U1). A class of `std/` that the prelude brings, `HttpHeaders` (W1, W4), stands as a limit as any class does *(assumed: a reading,
under W1)*. A limit that names any other type, a `data` type, an `enum`, a number type, an actor, a type parameter or a nullable type, is the compile
error `limit-not-interface` at the limit, and so are a union and a function type there *(assumed: a reading)*. `Crosses`, a limit of the prelude
that is no interface and that a type meets by its structure (U1), passes there, and `+` joins it with other limits (§4, §6) *(assumed, §6: that a type meets it
by its structure, a reading)*; where the program declares a type of that name, the build says `not supported` to the limit,
"the limit `Crosses` of `T` beside a type of the program of that name (U1, T19)" *(assumed, §6: the build's reading)*. The types that meet `Crosses` are the
types that cross with no word (§6), and a type parameter meets it only where its own limits name it *(assumed, §6: the build's reading, for a type parameter)*.
A type that crosses only past a limit of the build, a `Sha256` or a class of `std/`, `HttpRequest` among them, or a type that reaches one, is `not supported`
where it is given to a parameter whose limit is `Crosses`, a generic function's or a generic class's, "a `Sha256`, given to `T` of `Send`, whose limit `Crosses`
the build does not meet with it (U12, T19)", and a handle of §12, which crosses with `move` alone (U12), does not meet the limit and is `type-mismatch`
*(assumed, §6: the build's reading)*. An interface or a class named twice in one list is `syntax`, and a name no declaration gives is `unknown-name` (V10,
a default of issue K605). The build says `not supported` to a second class in one list, "a second class, `Plant`, among the limits of `T` (T19)", and to a class
after an interface, "the class `Animal` after an interface among the limits of `T` (T19)" *(assumed: a reading of the build, proposed)*. A
parameter that holds a constant (T35) takes no limit (a default of issue K605). A generic interface whose type argument is the parameter itself, `T:
Comparable<T>`, stands as a limit, and the build says `not supported` to it, "a generic interface as a limit (T19)", as it does to a generic interface and
a method of an interface with type parameters of its own, with their limits, each by a text that names it, and to a generic class as a limit, by its name
alone or with its type arguments, "the generic class `Box` as a limit (T19)" *(assumed, §4: the build's reading)*.

A type parameter keys a map where its limits name `Key`, `int Of<K: Key>(K key)`, a limit of the prelude as `Crosses` is, joined by `+` with others, which every type that can be a key of a map (M9) meets with nothing written (§4, as Rust's `K: Eq +
Hash`, against a check at each use alone). A type argument that can be no key is `type-mismatch` at the use, "`Map<string, int>` does not meet `Key`, the limit of `K` of `Of`", with the reason M9 gives, and so is a map whose key is or holds a `K`
whose limits do not name it, at the line of the map, "`K` keys a map only where its limits name `Key`: write `K: Key` where it is declared (M9, T19)"; where the key holds the `K`, as `List<K>` does, the text names the `K` and says the same to
write, and a `data` type that takes a `K` and holds no value of it, `Tag<K>` of `data Tag<T>(int N)`, is a key without the limit. A class whose `equal by` names a `mut` field (K12) and a `TextBuilder` (X15) meet it not, and a type the build has no
hash for, a `decimal`, is `not supported` at the use. *(assumed, §4: the id of the second error; that an interface or a class as a limit makes no key, since a class that derives from it can be none, so that `K: Animal + Key` names both; that a
function that reads its type (T33) writes the limit for its map too; that in a program that declares a type `Key` the limit names that type, so that no type parameter keys a map there, and the second error's text says to rename the type; and that a
type slot of a keyword, which takes no limit (J2), keys no map, `not supported`.)* No operator reaches through `Key` either.

The body of a generic function is checked once, at its definition, on its text: a value of `T`
has the methods of its limits, the visible methods of a class limit and of its bases among them, and
a method no limit declares is `unknown-name` at its line, whether a call reaches the function or
not. A body reaches a limit's properties and its `static` members too, `T.Make()`, and the
build says `not supported` to a property of a class limit read through a value of `T`, "the property
`Count` of the limit `Bag` of `T`, read through a value of it (T19)", and to a `static` member of a
class limit reached through `T`, "the `static` member `Create` of the limit `Maker`, reached through
`T` (T19)". `T.Make` names T33's construction, so `T.Make()` is T33's `syntax` in a copy *(assumed:
a reading of the build: `T.Make()` is written for a `static` member too, and T33 gives that name to the
construction of a copy's type)*. A field of a class limit read through a value of `T` is `not
supported` too, "the field `Legs` of the limit `Animal` of `T`, read through a value of it (T19)"
*(assumed: a reading of the build: decided are methods, properties and `static` members, and no
field)*. A name through `T` that no limit declares as a `static` member is `unknown-name`,
"`T.Create` names no `static` member of a limit of `T` (V10, T19)" *(assumed: the wording of this
change, proposed)*. A method of a limit named without a call is `not supported`, as
a class's method named so is (K7, F11) *(assumed: a reading of the build, proposed)*.
A method that two limits declare with the same parameters is `ambiguous-call` at the call
(F13), as C#'s CS0121 (a default of issue K605), "`M` is declared with the same parameters by the
limits `A` and `B` of `T`, so the call fits both (F13, T19)" *(assumed: the wording of this change,
proposed)*, and a class limit and an interface that both declare it are two such
limits *(assumed: a reading of the build, where C# takes the class's member)*. No operator reaches
through a limit: `a < b` on two values of `T` is `type-mismatch` (T18), and `a.CompareTo(b) < 0`
compares them. A value of `T` stands where an interface among its limits is required, as C#
converts it, and a member of a `T?` needs its check (N2) (two defaults of issue K605); it stands
where its class limit, a base of the class or an interface the class implements is required, and has
the class's text (A10) *(assumed: a reading of the build, as C# converts a value of a type parameter
to its class constraint)*.

A function that reads its type (T33), which is checked in its copies alone, reaches in each copy the limits'
members alone through a value whose type its text writes `T`. A type argument meets the limit in its copies too, so such a
function writes the limits its calls need: a call that passes on a value whose type the function's text
writes with `T`, or that writes `T` as a type argument, to a function whose limit the function's own limits do
not meet, is `type-mismatch` at the call's line, with the text below for a type parameter of the caller, whatever
the copy binds. Such a value is one that a parameter, a local, a parameter of a lambda, the name of a loop, the
name of an arm, an item, a field, a call, `Id(item)`, `box.Get()`, `T.Make(f => ...)` and `T.From(n)` among
them, a `with`, a `??`, a list, a `match`, an `else` or an `attempt` gives, and one of `T?` that a check
narrowed to `T` (N2), since the limit is held for every value of `T`. A type that the text of such a function writes
with `T`, `Tag<T>` in a list, a nullable type or the type of a variable among them, meets the limits of `Tag`
by those of `T` too, whatever the copy binds, and is `type-mismatch` at its line with the same text, as the key
of a `Map<T, V>` needs the limit there (M9) *(assumed, §4, since what is decided is a call)*.
The type of a field in a loop over `T.Fields`, `f.Type`, and the value of `f.Get(value)` meet a limit by the
type each copy gives them *(assumed, §4: the same pass)*. In a copy that binds an interface type, which a
value whose type is the interface gives `T`, `T.Kind`, a loop over `T.Fields` and `T.Make` are `not supported`,
since T33 names no kind of an interface type *(assumed: a reading of the build, proposed)*.

A type argument, inferred or written, meets an interface limit where it is a class that names the
interface, itself or through a base (K6), or the interface itself, or a type parameter of
the caller whose own limits name the interface, or name a class that implements it; it meets a
class limit where it is the class or a class derived from it, itself or through a base (K6), or
a type parameter of the caller whose class limit is one of them. A `data` type, a built-in
type, a union and a nullable type meet no limit, but an interface whose only member is
`string Text()`, which every type with a text meets (A10). Through such a limit a call of its method
gives, in each copy, the text of the type the copy binds, and a value of `T` where the interface is
required is `not supported`, since a type without the interface meets it. Inference comes
first (T27): `cannot-infer` is reported before a limit, which takes no part in the inference (a
default of issue K605), and the type inferred, or written, is checked against it. An argument
whose type does not meet the limit is `type-mismatch` at the first line of the call, "`int` does not
implement `Shape`, the limit of `T` of `AreaOf` (T19)", and for a type parameter of the caller "`U`
has no limit `Shape`, which `T` of `AreaOf` requires (T19)"; for a class limit it says "`Rock`
does not derive from `Animal`, the limit of `T` of `Speak` (T19)" *(assumed: the wording of this
change, proposed)*. A function whose limit a call does not meet does not fit the
call (F13), so that another function of the name can take it, and a call that fits none of them is
`argument-mismatch`.

The limit of a generic `data` type's parameter, `data Box<T: Shape>(T Item)`, is checked at every
use that names the type with its arguments, written or inferred: a construction, and the type of a
parameter, a field or a variable, with the type's name in the text, "`int` does not implement
`Shape`, the limit of `T` of `Box` (T19)". It is never implied: a signature over `Box<U>`
writes the limit on its own `U`. Where a declaration writes the type, what a type argument's own
declaration says is read first, wherever it stands in the program, so the order of the two decides
nothing *(proposed, issue K1037, as the declarations of a file see each other in C#)*.

A class takes type parameters with their limits, and an actor takes them on the same mechanism (§4, against an actor's type parameters alone). A construction names the type arguments,
`Box<int>(5)`, or leaves them to be inferred from its arguments, `Box(5)`, as T27 infers a function's, and so does a `spawn` (U1) (§4), and each list of type
arguments gives the class a copy of its code (§4). The body of a generic class is checked once, on its text, as a generic function's is, and the limit of its parameter is checked at
every use that names the class with its arguments, written or inferred, as a generic `data` type's is, `type-mismatch` with the text "`int` does not implement `Shape`, the limit of `T` of
`Holder` (T19)", and for the limit `Crosses` `type-mismatch` too, with a text that starts "does not meet `Crosses`, the limit of `T` of `Cell`: it reaches" and names what the type reaches, but
for a type that crosses only past a limit of the build, one it reaches among them, `Cell<Sha256>` and a class that holds a `Sha256`, which are `not supported`, as for a generic function's
parameter, a type that reaches such a limit and something that does not cross being `type-mismatch`, its text naming what does not cross *(assumed, §6: the build's reading)*. The build says
`not supported` to a type parameter of a class that holds a constant, "a type parameter that holds a constant, of a class (T35, T19)", and to its default, "a default of a type parameter of a
class (T35, T19)", to a constructor in the body of a generic class, "a constructor in the body of a generic class (K14, T19)", to its `static` method, "a `static` method of a generic class (K7,
T19)", to a call in its body that gives its type parameter to a function that reads its type, "a call in the generic class `Box` that gives its type parameter to `NameOf`, which reads its type
(T19, T33)", to a generic class as a base, "the generic class `Box` as a base (K6, T19)", to a base of a generic class, "a base class of the generic class `Box` (K6, T19)", and to a generic
class whose members name it with ever larger type arguments, "the generic class `Node`, whose members name it with ever larger type arguments (T19, T34)", to an arm of one interface on a value
of another that a generic class implements beside the arm's, "an arm of the interface `Sized` on a value of the interface `Named`, which the generic class `Box` implements (C4, T19)", and to
the text of a thrown value of such an interface, "the text of a thrown value of the interface `Named`, which the generic class `Box` implements (O7, T19)" *(assumed, §4: the build's reading)*.
A `static` field whose type is or holds the type parameter of its generic class is K18's `static-state` (K18), as the row of that id in the error table says. A copy of a generic class does not
stand where another copy is required: a `Box<Square>` where a `Box<Shape>` is required is `type-mismatch` (T1), though `Square` implements `Shape` *(assumed, §4: the build's reading)*.

The methods in the body of a generic `data` type (D16) take and give the type's type parameters. A call names no type arguments: it reads them from the value it stands on, a field of
another value and an item of a list among them. The body is checked once, on its text, as a generic function's is, and each list of type arguments gives a method a copy of its code,
as it gives a generic class one. A method that reads its type, or passes a type parameter on to a function or a method that does, is checked in its copies alone (T33), and each
method stands in a cycle of T34 as a generic function does, by the name `Box.Deep` *(assumed, §4: T33 and T34 read for the body of a `data` type)*. The build says `not
supported` to a field in such a body, "a field in the body of a generic data type (D16, T19)", to a `static` method in it with type parameters of its own, "a `static` method with type
parameters of its own, of a generic data type (D16, K7, T19)", to a property in it and an interface the type names, as in every `data` type, "a property of a data type, which section 14
leaves open (D16, K7)" and "an interface a data type names (K10)", to a body where the type has a base, "the body of a generic data type with a base (D6, D16, T19)", to a `Text()` there
that reads its type, "a `Text()` of a generic data type that reads its type, whose copy no call of the program names (A5, D16, T33)", and to methods that name their type with ever larger
type arguments where no cycle of T34 shows it, "the generic data type `Box`, whose methods name it with ever larger type arguments (D16, T19, T34)", to a type whose fields name it so, "a
generic data type whose fields name it with ever larger type arguments, `Grow<int>` (T19, T34)", and, in a program with an `attempt` or a block of `on crash`, to a `throw` of a value of
a type that nests deeper than the build reads, "a thrown value whose type has a type argument nested more than 24 types deep (T19, T34)" *(assumed, §4: the build's reading)*. A `static`
method there has no value to read them from. A call finds the type's type arguments from its own arguments, as a call of a generic function does (T27), `Ref.To(ann)`, or names them after
the method's name, `Ref.To<User>(7)` (§4, whose sample writes both) *(assumed, §4, issue K1190: that this holds for each generic `data` type, and that the form `Ref<User>.To(7)`, which C#
has, is `not supported`, with a text that gives the one to write)*. In the type's own code a `static` method named alone has the type parameters that stand around the code, `Kept(One)`
in a method of `Pair<A, B>`, and its call names those alone that the method declares itself, as in C# *(assumed, §4, issue K1405)*: type arguments on a method that declares none,
`Kept<int>(3)`, are `syntax`, or `argument-mismatch` where the name has several functions (F13), an argument that does not fit what the parameters around the code stand for is
`type-mismatch` (T1), and the arguments in `Pair.Kept<int, string>(3)` are those of `Pair`, each of them, so that `Pair.Kept<int>(3)` is `syntax`.

A method declares type parameters of its own, one of a class, of a `data` type and of an interface (§4, against type
parameters on the methods of classes and `data` types alone and against none). A call names their type arguments after
the method's name, `shop.Within<int>(run)`, or leaves them to be inferred from its arguments (T27), while those of a
generic type around the method come from the value the call stands on. The body is checked once, on its text, as a
generic function's is, each list of type arguments gives the method a copy of its code, and the method is visible
(F9) and inherited (K7) as any other; it reads its type and stands in a cycle of T34 as a generic function does, by the
name `Box.Deep` *(assumed, §4: T27, T33 and T34 read for a method)*. Whether one of them may have the name of a
type parameter of its type is open (V9, §14), and the build refuses it as `redeclared` at the method's type parameter
*(assumed, §14: the build's reading)*. A method of a named union has none (D24). The build says `not supported` to a
method of an interface with type parameters of its own, "a method of an interface with type parameters of its own
(section 4, T19)", to a `virtual` or `override` one, "a method with `virtual` and type parameters of its own (section
4, K7, T19)", and to a
method of a generic class that reads one, "a method of the generic class `Box` that reads a type parameter of its own
(section 4, T19, T33)", or takes a constant (T35), "a method of the generic class `Box` that takes a constant among its type
arguments (section 4, T19, T35)" *(assumed, §4: the build's reading)*, a method of a generic actor among them. A message of an
actor has type parameters of its own too, with the limit `Crosses` on each that the message carries (U1) *(assumed, §4: that
limit read for a message's own, #K1154)*.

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

Case: [classes/generic-class-static.kz](../corpus/classes/generic-class-static.kz)
```kurz
// a `static` field whose type names no type parameter is one for every instance of the class, read by its name in a method
class Shelf<T>(T First) {
    pub static int Least = 3

    pub int Lowest() => Least
}

print("{Shelf(4).Lowest()} {Shelf("a").Lowest()} {Shelf.Least}")
```

Case: [classes/generic-class-virtual.kz](../corpus/classes/generic-class-virtual.kz)
```kurz
// a `virtual` method of a generic class, which nothing overrides, runs as any other
class Shelf<T>(T First, int Room) {
    pub virtual int Sum(int n) => n + Room
}

print("{Shelf("a", 4).Sum(3)} {Shelf(2.5, 5).Sum(3)}")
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
Case: [contracts/generic-class.kz](../corpus/contracts/generic-class.kz)
```kurz
interface Halves {
    int Half(int n) requires n % 2 == 0 ensures result * 2 == n
}

class Held<T>(T Item) : Halves {
    pub int Half(int m) ensures result >= 0 => m / 2

    pub T Checked(int least) requires least > 0 ensures least < 9 => Item
}

print("{Held(5).Checked(1)} {Held("b").Checked(8)}")
Halves h = Held("a")
print(h.Half(8))
print(h.Half(3))
```
Case: [actors/generic-clauses.kz](../corpus/actors/generic-clauses.kz)
```kurz
actor Queue<T: Crosses>(mut List<T> Items) {
    pub void Put(T item) {
        Items.Add(item)
    }

    pub T Take() within 60s when Items.Count > 1 => Items[Items.Count - 1]
    pub T Soon() within 50ms when Items.Count > 9 => Items[0]

    pub int Count(int more = 0) => Items.Count + more
}

// while it sleeps, something is left to run that could make a condition `true`
actor Sleeper {
    pub void Nap() => Environment.Sleep(5s)
}

// the condition is `false` until the second statement's message is through: the first one's waits for it where it comes first
words = spawn Queue(["a"])
parallel {
    taken = words.Take()
    words.Put("b")
}

print(taken)
print(words.Count())

// no message makes this one's condition `true`, so that its bound ends the call
sleeper = spawn Sleeper()
send sleeper.Nap()
late = attempt {
    return words.Soon()
} else {
    Crashed c => "{c.Reason.Kind}"
}
print(late)
```

Case: [classes/generic-class-limit.kz](../corpus/classes/generic-class-limit.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int side) : Shape {
    pub int Area() => side * side
}

class Holder<T: Shape>(T item) {
    pub int Area() => item.Area()
    pub T Item() => item
}

int AreaOf<T: Shape>(Holder<T> h) => h.Item().Area()

print(Holder(Square(3)).Area())
print(Holder<Square>(Square(2)).Area())
print(AreaOf(Holder(Square(3))))
```

Case: [classes/generic-class-limit-unmet.kz](../corpus/classes/generic-class-limit-unmet.kz)
```kurz
interface Shape {
    int Area()
}

class Holder<T: Shape>(T item)

h = Holder(5)
print(1)
```

Case: [actors/message-type-argument-class.kz](../corpus/actors/message-type-argument-class.kz)
```kurz
class Count(mut int n)

actor Worker() {
    pub R Run<R: Crosses>((int) => R block) => block(3)
}

w = spawn Worker()
c = w.Run(n => Count(n))
print(1)
```

Case: [actors/message-type-argument-function.kz](../corpus/actors/message-type-argument-function.kz)
```kurz
actor Worker() {
    pub R Run<R: Crosses>((int) => R block) => block(3)
}

w = spawn Worker()
f = w.Run<(int) => int>(n => (m => n + m))
print(1)
```

Case: [actors/generic-actor-spawn-not-crossing.kz](../corpus/actors/generic-actor-spawn-not-crossing.kz)
```kurz
class Bag(mut int n)

actor Cell<T: Crosses>(T start) {
    pub int Size() => 1
}

a = spawn Cell<Bag>(move Bag(1))
print(a.Size())
```

In each copy (§4), a call through a limit calls the method of the type the copy
binds: the class's method, the one a class derived from a class limit runs among them, directly, or
through the class's own table where the method is `virtual` and the class has derived classes (K7),
and through the interface's table where the copy binds the interface.

Case: [types/generic-function.kz](../corpus/types/generic-function.kz)
```kurz
T First<T>(List<T> items) => items[0]

mut xs = List<int>()
xs.Add(4)
mut names = List<string>()
names.Add("ok")
print(First(xs))
print(First(names))
```

Case: [types/generic-type.kz](../corpus/types/generic-type.kz)
```kurz
data Pair<A, B>(A First, B Second)

p = Pair<int, string>(1, "one")
print(p.First)
print(p.Second)
```

Case: [types/method-type-parameter.kz](../corpus/types/method-type-parameter.kz)
```kurz
class Shop(string name) {
    mut int runs = 0

    pub T Same<T>(T value) => value

    pub List<T> Two<T>(T value) => [Same(value), value]

    pub static List<T> Both<T>(T one, T other) => [one, other]

    pub T Within<T>(string what, () => T run) {
        runs = runs + 1
        print("{name} begin {what} {runs}")
        made = run()
        print("{name} end {what}")
        return made
    }
}

class Box<T>(T item) {
    pub U Map<U>((T) => U run) => run(item)

    pub Box<U> Put<U>(U other) => Box(other)
}

data Counter(int N) {
    pub static T Kept<T>(T value) => value

    pub mut T Step<T>(int more, T value) {
        N = N + more
        return value
    }
}

shop = Shop("s")
print(shop.Same("a"))
print(shop.Same<int>(4))
print(shop.Two(true).Count)
print(shop.Within<int>("sum", () => 4 + 5))
box = Box(3)
print(box.Map<string>(x => "n{x}"))
print(box.Put("x").Map<string>(x => x))
mut counter = Counter(3)
five = counter.Step(5, 5)
print(five)
print(counter.N)
print(Shop.Both("a", "b"))
print(Counter.Kept("k"))
```

Case: [types/method-type-parameter-table.kz](../corpus/types/method-type-parameter-table.kz)
```kurz
data User(string Id, int Age)

data Table<K, T>(string Name, List<K> Keys, List<T> Rows) {
    pub mut void Put(K key, T row) {
        mut keys = Keys
        mut rows = Rows
        keys.Add(key)
        rows.Add(row)
        Keys = keys
        Rows = rows
    }

    pub U Read<U>((K) => bool wanted, (T) => U found, U missing) {
        for i in 0..<Keys.Count {
            if wanted(Keys[i]) {
                return found(Rows[i])
            }
        }

        return missing
    }

    pub R Within<R>(() => R run) {
        print("begin {Name}")
        made = run()
        print("commit {Name}")
        return made
    }
}

data Shop(Table<string, User> Users)

mut shop = Shop(Table<string, User>("users", [], []))
shop.Users.Put("ann", User("ann", 41))
shop.Users.Put("bob", User("bob", 7))
print(shop.Users.Within<int>(() => 2))
print(shop.Users.Read(id => id == "bob", user => "{user.Id} is {user.Age}", "nobody"))
print(shop.Users.Read(id => id == "eve", user => "{user.Id} is {user.Age}", "nobody"))
print(shop.Users.Read(id => id == "ann", user => user.Age > 40, false))
```

Case: [types/method-type-parameter-inherited.kz](../corpus/types/method-type-parameter-inherited.kz)
```kurz
class Animal {
    pub T Echo<T>(T x) => x
}

class Dog : Animal {
    pub int Three() => Echo(3)
}

actor Desk {
    T Own<T>(T x) => x

    pub int Number() => Own(7)

    pub string Word() => Own("hi")
}

dog = Dog()
print(dog.Echo("woof"))
print(dog.Three())
desk = spawn Desk()
print(desk.Number())
print(desk.Word())
```

Case: [types/method-type-parameter-limit.kz](../corpus/types/method-type-parameter-limit.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int side) : Shape {
    pub int Area() => side * side
}

class Sum(int start) {
    pub int With<T: Shape>(T shape) => start + shape.Area()
}

print(Sum(3).With(Square(2)))
// `string` implements no `Shape`, the limit of the method's own `T`
print(Sum(3).With("a"))
```


Case: [types/method-type-parameter-unknown.kz](../corpus/types/method-type-parameter-unknown.kz)
```kurz
class Box(int n) {
    pub T Same<T>(T value) => value

    pub int Uncalled<T>(T value) => value
}

print(Box(1).Same("a"))
```

Case: [types/generic-type-methods.kz](../corpus/types/generic-type-methods.kz)
```kurz
data Pair<A, B>(A First, B Second) {
    pub A Left() => First

    pub Pair<B, A> Swap() => Pair(Second, First)

    pub B Right() => Swap().Left()

    pub mut void Set(A first) {
        First = first
    }

    pub List<Pair<A, B>> Twice() => [this, this]
}

data Line(Pair<int, string> Of, List<Pair<string, bool>> More)

mut line = Line(Pair(1, "a"), [Pair("x", true), Pair("y", false)])
print(line.Of.Left())
print(line.Of.Swap().Left())
print(line.Of.Right())
line.Of.Set(7)
print(line.Of)
print(line.More[0].Swap().Left())
print(line.Of.Twice().Count)
for p in line.More {
    print(p.Left())
}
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

Case: [types/generic-type-table.kz](../corpus/types/generic-type-table.kz)
```kurz
data User(string Id, int Age)

data Order(int Number, string By)

string KeyText<K>(K key) {
    kind = match K.Kind {
        TypeKind.String => "text"
        TypeKind.Int => "number"
        else => "other"
    }

    return "{kind} {key}"
}

data Table<K, T>(string Name, List<string> Keys, List<T> Rows) {
    pub mut void Put(K key, T row) {
        mut keys = Keys
        mut rows = Rows
        at = IndexOf(key)
        if at < 0 {
            keys.Add(KeyText(key))
            rows.Add(row)
        } else {
            rows[at] = row
        }

        Keys = keys
        Rows = rows
    }

    pub T? Get(K key) {
        at = IndexOf(key)
        if at < 0 {
            return null
        }

        return Rows[at]
    }

    pub int Count() => Rows.Count

    int IndexOf(K key) {
        text = KeyText(key)
        for i in 0..<Keys.Count {
            if Keys[i] == text {
                return i
            }
        }

        return -1
    }
}

data Shop(Table<string, User> Users, Table<int, Order> Orders)

mut shop = Shop(Table<string, User>("users", [], []), Table<int, Order>("orders", [], []))
shop.Users.Put("ann", User("ann", 41))
shop.Users.Put("bob", User("bob", 7))
shop.Users.Put("ann", User("ann", 42))
shop.Orders.Put(5, Order(5, "ann"))
print(shop.Users.Count())
print(shop.Orders.Count())
found = shop.Users.Get("ann")
if found != null {
    print(found.Age)
}

print(shop.Users.Get("eve") == null)
print(shop.Orders.Get(5))
print(shop.Orders.Keys)
```

Case: [types/generic-type-text.kz](../corpus/types/generic-type-text.kz)
```kurz
interface Shown {
    string Text()
}

data Box<T: Shown>(T Item) {
    pub string Text() => "<{Item}>"

    pub string Twice() => "{this}{this}"
}

print(Box(1))
print(Box(Box("a")))
print("{Box(2.5)} and {[Box(1), Box(2)]}")
print(Box(true).Twice())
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

Case: [types/generic-type-method-unknown.kz](../corpus/types/generic-type-method-unknown.kz)
```kurz
data Box<T>(T Item) {
    pub T Get() => Item

    pub T Uncalled() => Missing
}

print(Box(1).Get())
```

Case: [types/type-arguments-before-member.kz](../corpus/types/type-arguments-before-member.kz)
```kurz
data Box<T>(T Item) {
    pub T Get() => Item
}

print(Box<int>.Missing())
```

Case: [types/generic-type-method-argument.kz](../corpus/types/generic-type-method-argument.kz)
```kurz
data Box<T>(T Item) {
    pub bool Holds(T other, bool same) => same
}

print(Box(1).Holds(2, true))
print(Box(1).Holds("a", true))
```

Case: [types/generic-limit.kz](../corpus/types/generic-limit.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

print(AreaOf(Square(3)))
```

Case: [types/generic-limit-unmet.kz](../corpus/types/generic-limit-unmet.kz)
```kurz
interface Shape {
    int Area()
}

int AreaOf<T: Shape>(T item) => item.Area()

print(AreaOf(5))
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

Case: [types/generic-limit-several.kz](../corpus/types/generic-limit-several.kz)
```kurz
interface Shape {
    int Area()
}

interface Named {
    string Name()
}

class Square(int Side) : Shape, Named {
    pub int Area() => Side * Side
    pub string Name() => "square"
}

void Show<T: Shape + Named>(T item) {
    print(item.Area())
    print(item.Name())
}

Show(Square(3))
```

Case: [types/generic-limit-several-unmet.kz](../corpus/types/generic-limit-several-unmet.kz)
```kurz
interface Shape {
    int Area()
}

interface Named {
    string Name()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape + Named>(T item) => item.Area()

print(AreaOf(Square(3)))
```

Case: [types/generic-limit-ampersand.kz](../corpus/types/generic-limit-ampersand.kz)
```kurz
interface Shape {
    int Area()
}

interface Named {
    string Name()
}

int AreaOf<T: Shape & Named>(T item) => item.Area()

print(1)
```

Case: [types/generic-limit-twice.kz](../corpus/types/generic-limit-twice.kz)
```kurz
interface Shape {
    int Area()
}

int AreaOf<T: Shape + Shape>(T item) => item.Area()

print(1)
```

Case: [types/generic-limit-class.kz](../corpus/types/generic-limit-class.kz)
```kurz
class Animal {
    pub virtual string Sound() => "quiet"
}

class Dog : Animal {
    pub override string Sound() => "woof"
}

string Speak<T: Animal>(T a) => a.Sound()

Animal pet = Dog()
print(Speak(Dog()))
print(Speak(Animal()))
print(Speak(pet))
```

Case: [types/generic-limit-class-unmet.kz](../corpus/types/generic-limit-class-unmet.kz)
```kurz
class Animal {
    pub virtual string Sound() => "quiet"
}

class Dog : Animal {
    pub override string Sound() => "woof"
}

class Rock {
}

string Speak<T: Animal>(T a) => a.Sound()

print(Speak(Rock()))
```

Case: [types/generic-limit-std-class.kz](../corpus/types/generic-limit-std-class.kz)
```kurz
string Host<T: HttpHeaders>(T headers) => headers.Get("host") ?? "none"

void | HttpError Fill(HttpHeaders headers) {
    headers.Add("Host", "example.com")
}

h = HttpHeaders()
Fill(h) else {
    HttpError e => print(e.Detail)
}
print(Host(h))
```

Case: [types/generic-limit-type-parameter.kz](../corpus/types/generic-limit-type-parameter.kz)
```kurz
interface Shape {
    int Area()
}

U Pick<T: Shape, U: T>(U u) => u

print(1)
```

Case: [types/generic-limit-number.kz](../corpus/types/generic-limit-number.kz)
```kurz
int Twice<T: int>(T n) => 2

print(Twice(1))
```

Case: [types/generic-limit-member-missing.kz](../corpus/types/generic-limit-member-missing.kz)
```kurz
interface Shape {
    int Area()
}

int Perim<T: Shape>(T item) => item.Perimeter()

print(1)
```

Case: [types/generic-limit-static.kz](../corpus/types/generic-limit-static.kz)
```kurz
interface Shape {
    int Area()
}

int Fresh<T: Shape>() => T.Create()

print(1)
```

Case: [types/generic-limit-operator.kz](../corpus/types/generic-limit-operator.kz)
```kurz
interface Shape {
    int Area()
}

bool Before<T: Shape>(T a, T b) => a < b

print(1)
```

Case: [types/generic-limit-ambiguous.kz](../corpus/types/generic-limit-ambiguous.kz)
```kurz
interface A {
    int M()
}

interface B {
    int M()
}

int Both<T: A + B>(T x) => x.M()

print(1)
```

Case: [types/generic-limit-to-interface.kz](../corpus/types/generic-limit-to-interface.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int Describe(Shape s) => s.Area()

int Pass<T: Shape>(T item) => Describe(item)

print(Pass(Square(3)))
```

Case: [types/generic-limit-reader.kz](../corpus/types/generic-limit-reader.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
    pub int Perimeter() => 4 * Side
}

int Measure<T: Shape>(T item) {
    print(T.Kind)
    return item.Perimeter()
}

print(Measure(Square(3)))
```

Case: [types/generic-limit-reader-call.kz](../corpus/types/generic-limit-reader-call.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int Measure<T: Shape>(T item) {
    print(T.Kind)
    return item.Area()
}

print(Measure(Square(3)))
```

Case: [types/generic-limit-reader-passes.kz](../corpus/types/generic-limit-reader-passes.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

int Measure<T>(T item) {
    print(T.Kind)
    return AreaOf(item)
}

print(Measure(Square(3)))
```

Case: [types/generic-limit-reader-method.kz](../corpus/types/generic-limit-reader-method.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

class Rule(int Times) {
    pub int Measure<T>(T item) {
        print(T.Kind)
        return Times * AreaOf(item)
    }
}

print(Rule(2).Measure(Square(3)))
```

Case: [types/generic-limit-reader-key-member.kz](../corpus/types/generic-limit-reader-key-member.kz)
```kurz
// `Key` and `Crosses` name no member, so in an arm for a kind the value has the members of the type the copy is for, as without a limit
enum Size { Small = 1, Big = 2 }

int Of<K: Key + Crosses>(K key) {
    match K.Kind {
        TypeKind.Enum => return key.Number
        TypeKind.String => return key.Bytes.Count
        else => return 0
    }
}

print(Of(Size.Big))
print(Of("abc"))
print(Of(1.5))
```

Case: [types/generic-limit-reader-result.kz](../corpus/types/generic-limit-reader-result.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

T Id<T>(T x) => x

int Measure<T>(T item) {
    print(T.Kind)
    return AreaOf(Id(item))
}

print(Measure(Square(3)))
```

Case: [types/generic-limit-reader-result-member.kz](../corpus/types/generic-limit-reader-result-member.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
    pub int Perimeter() => 4 * Side
}

T Id<T>(T x) => x

int Measure<T: Shape>(T item) {
    print(T.Kind)
    return Id(item).Perimeter()
}

print(Measure(Square(3)))
```

Case: [types/generic-limit-reader-field.kz](../corpus/types/generic-limit-reader-field.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

data Box<T>(T Item)

int Measure<T>(Box<T> b) {
    print(T.Kind)
    return AreaOf(b.Item)
}

print(Measure(Box(Square(3))))
```

Case: [types/generic-limit-reader-made.kz](../corpus/types/generic-limit-reader-made.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

data Box<T>(T Item)

int Measure<T>(T item) {
    print(T.Kind)
    b = Box(item)
    return AreaOf(b.Item)
}

print(Measure(Square(3)))
```

Case: [types/generic-limit-reader-map.kz](../corpus/types/generic-limit-reader-map.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

int Opt<U: Shape>(U? v) {
    if v != null {
        return v.Area()
    }
    return 0
}

int Measure<T>(Map<string, T> m) {
    print(T.Kind)
    return Opt(m["a"])
}

mut squares = Map<string, Square>()
squares["a"] = Square(3)
print(Measure(squares))
```

Case: [types/generic-limit-reader-with.kz](../corpus/types/generic-limit-reader-with.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

data Box<T>(T Item)

int Measure<T>(Box<T> b) {
    print(T.Kind)
    return AreaOf((b with { Item = b.Item }).Item)
}

print(Measure(Box(Square(3))))
```

Case: [types/generic-limit-reader-function.kz](../corpus/types/generic-limit-reader-function.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

int Measure<T>(T item, (T) => T f) {
    print(T.Kind)
    return AreaOf(f(item))
}

print(Measure(Square(3), s => s))
```

Case: [types/generic-limit-reader-coalesce.kz](../corpus/types/generic-limit-reader-coalesce.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

int Measure<T>(T? item, T other) {
    print(T.Kind)
    return AreaOf(item ?? other)
}

print(Measure(null, Square(2)))
```

Case: [types/generic-limit-reader-narrowed.kz](../corpus/types/generic-limit-reader-narrowed.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

int Measure<T>(T? item) {
    print(T.Kind)
    if item != null {
        return AreaOf(item)
    }
    return 0
}

print(Measure(Square(3)))
```

Case: [types/generic-limit-reader-match.kz](../corpus/types/generic-limit-reader-match.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

int Measure<T>(T item) {
    print(T.Kind)
    return AreaOf(match T.Kind {
        TypeKind.Class => item
        else => item
    })
}

print(Measure(Square(3)))
```

Case: [types/generic-limit-reader-else.kz](../corpus/types/generic-limit-reader-else.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

data Missing(int Code)

T | Missing First<T>(List<T> items) {
    if items.Count == 0 {
        return Missing(1)
    }
    return items[0]
}

int Measure<T>(List<T> items, T other) {
    print(T.Kind)
    return AreaOf(First(items) else {
        Missing e => other
    })
}

print(Measure([Square(3)], Square(2)))
```

Case: [types/generic-limit-reader-attempt.kz](../corpus/types/generic-limit-reader-attempt.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

int Measure<T>(T item) {
    print(T.Kind)
    v = attempt { item } else {
        Crashed => item
    }
    return AreaOf(v)
}

print(Measure(Square(3)))
```

Case: [types/generic-limit-reader-list.kz](../corpus/types/generic-limit-reader-list.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

int Sum<U: Shape>(List<U> items) => items[0].Area()

int Measure<T>(T item) {
    print(T.Kind)
    return Sum([item, item])
}

print(Measure(Square(3)))
```

Case: [types/generic-limit-reader-list-member.kz](../corpus/types/generic-limit-reader-list-member.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

int Measure<T>(T item) {
    print(T.Kind)
    xs = [item]
    return (from x in xs select AreaOf(x))[0]
}

print(Measure(Square(3)))
```

Case: [types/generic-limit-reader-conditional.kz](../corpus/types/generic-limit-reader-conditional.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

data Box<T>(T Item)

int Measure<T>(Box<T>? b, T other) {
    print(T.Kind)
    return AreaOf(b?.Item ?? other)
}

print(Measure(Box(Square(3)), Square(2)))
```

Case: [types/generic-limit-reader-local.kz](../corpus/types/generic-limit-reader-local.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

int Measure<T>(List<T> items) {
    print(T.Kind)
    List<T> xs = items
    return AreaOf(xs[0])
}

print(Measure([Square(3)]))
```

Case: [types/generic-limit-reader-local-nullable.kz](../corpus/types/generic-limit-reader-local-nullable.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

int Measure<T>(T item) {
    print(T.Kind)
    T? x = item
    if x != null {
        return AreaOf(x)
    }
    return 0
}

print(Measure(Square(3)))
```

Case: [types/generic-limit-reader-local-map.kz](../corpus/types/generic-limit-reader-local-map.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

int Opt<U: Shape>(U? v) {
    if v != null {
        return v.Area()
    }
    return 0
}

int Measure<T>(Map<string, T> m) {
    print(T.Kind)
    Map<string, T> held = m
    return Opt(held["a"])
}

mut squares = Map<string, Square>()
squares["a"] = Square(3)
print(Measure(squares))
```

Case: [types/generic-limit-reader-local-data.kz](../corpus/types/generic-limit-reader-local-data.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

data Box<T>(T Item)

int Measure<T>(Box<T> b) {
    print(T.Kind)
    Box<T> held = b
    return AreaOf(held.Item)
}

print(Measure(Box(Square(3))))
```

Case: [types/generic-limit-reader-local-function.kz](../corpus/types/generic-limit-reader-local-function.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

int Measure<T>(T item, (T) => T f) {
    print(T.Kind)
    (T) => T g = f
    return AreaOf(g(item))
}

print(Measure(Square(3), s => s))
```

Case: [types/generic-limit-reader-lambda.kz](../corpus/types/generic-limit-reader-lambda.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

int Measure<T>(T item) {
    print(T.Kind)
    f = (T x) => AreaOf(x)
    return f(item)
}

print(Measure(Square(3)))
```

Case: [types/generic-limit-reader-lambda-inferred.kz](../corpus/types/generic-limit-reader-lambda-inferred.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

int Apply<U>(U v, (U) => int f) => f(v)

int Measure<T>(T item) {
    print(T.Kind)
    return Apply(item, x => AreaOf(x))
}

print(Measure(Square(3)))
```

Case: [types/generic-limit-reader-lambda-result.kz](../corpus/types/generic-limit-reader-lambda-result.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

int Measure<T>(T item) {
    print(T.Kind)
    f = () => item
    return AreaOf(f())
}

print(Measure(Square(3)))
```

Case: [types/generic-limit-reader-loop.kz](../corpus/types/generic-limit-reader-loop.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

int Measure<T>(List<T> items) {
    print(T.Kind)
    mut total = 0
    for x in items {
        total = total + AreaOf(x)
    }
    return total
}

print(Measure([Square(3)]))
```

Case: [types/generic-limit-reader-loop-entry.kz](../corpus/types/generic-limit-reader-loop-entry.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

int Measure<T>(Map<string, T> m) {
    print(T.Kind)
    mut total = 0
    for e in m {
        total = total + AreaOf(e.Value)
    }
    return total
}

mut squares = Map<string, Square>()
squares["a"] = Square(3)
print(Measure(squares))
```

Case: [types/generic-limit-reader-loop-map.kz](../corpus/types/generic-limit-reader-loop-map.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

int Measure<T>(Map<string, T> m) {
    print(T.Kind)
    mut total = 0
    for k, v in m {
        total = total + AreaOf(v)
    }
    return total
}

mut squares = Map<string, Square>()
squares["a"] = Square(3)
print(Measure(squares))
```

Case: [types/generic-limit-reader-type-argument.kz](../corpus/types/generic-limit-reader-type-argument.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

int Count<U: Shape>() => 1

int Measure<T>(T item) {
    print(T.Kind)
    return Count<T>()
}

print(Measure(Square(3)))
```

Case: [types/generic-limit-reader-data-type-argument.kz](../corpus/types/generic-limit-reader-data-type-argument.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

data Tag<U: Shape>(int Count)

int Measure<T>(T item) {
    print(T.Kind)
    t = Tag<T>(1)
    return t.Count
}

print(Measure(Square(3)))
```

Case: [types/generic-limit-reader-written-type.kz](../corpus/types/generic-limit-reader-written-type.kz)
```kurz
interface Shape {
    int Area()
}

data Tag<U: Shape>(int Count)

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int Measure<T>(T item) {
    print(T.Kind)
    tags = List<Tag<T>>()
    return tags.Count
}

print(Measure(Square(3)))
```

Case: [types/generic-limit-reader-written-types.kz](../corpus/types/generic-limit-reader-written-types.kz)
```kurz
interface Shape {
    int Area()
}

data Tag<U: Shape>(int Count)

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<U: Shape>(U item) => item.Area()

T | string Same<T>(T item) => item

// the limit that `Tag` and `AreaOf` ask for stands at the type parameter of the function that reads its type
int Measure<T: Shape>(T item) {
    print(T.Kind)
    mut tags = List<Tag<T>>()
    match Same(item) {
        T v => tags.Add(Tag<T>(AreaOf(v)))
        string => print("no shape")
    }
    match Same(item) {
        string => print("no shape")
        else v => tags.Add(Tag<T>(AreaOf(v)))
    }
    for tag in tags {
        print(tag.Count)
    }
    return tags.Count
}

print(Measure(Square(3)))
```

Case: [types/generic-limit-reader-make.kz](../corpus/types/generic-limit-reader-make.kz)
```kurz
data Point(int X, int Y)

int Count<U: Crosses>(U item) => 1

int Made<T>() => match T.Kind {
    TypeKind.Data => Count(T.Make(f => 0))
    else => 0
}

print(Made<Point>())
```

Case: [types/generic-limit-reader-arm.kz](../corpus/types/generic-limit-reader-arm.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<U: Shape>(U item) => item.Area()

T | string Same<T>(T item) => item

int Measure<T>(T item) {
    print(T.Kind)
    return match Same(item) {
        T v => AreaOf(v)
        string => 0
    }
}

print(Measure(Square(3)))
```

Case: [types/generic-limit-reader-arm-else.kz](../corpus/types/generic-limit-reader-arm-else.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<U: Shape>(U item) => item.Area()

T | string Same<T>(T item) => item

int Measure<T>(T item) {
    print(T.Kind)
    return match Same(item) {
        string => 0
        else v => AreaOf(v)
    }
}

print(Measure(Square(3)))
```

Case: [types/generic-limit-reader-given.kz](../corpus/types/generic-limit-reader-given.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

// a value of `T` that a lambda, a row of a query or an `attempt` gives meets the limit by that of `T`
int ByLambda<T: Shape>(T item) {
    print(T.Kind)
    f = () => item
    return AreaOf(f())
}

int BySelect<T: Shape>(T item) {
    print(T.Kind)
    xs = [item]
    return AreaOf((from x in xs select x)[0])
}

int ByRow<T: Shape>(T item) {
    print(T.Kind)
    xs = [item, item]
    return from x in xs where AreaOf(x) > 4 sum AreaOf(x)
}

int ByFold<T: Shape>(T item) {
    print(T.Kind)
    xs = [item]
    return from x in xs aggregate 0, (total, one) => total + AreaOf(one)
}

int ByCall<T: Shape>(T item) {
    print(T.Kind)
    return AreaOf(Then(item, x => x))
}

U Then<T, U>(T v, (T) => U f) => f(v)

int ByAttempt<T: Shape>(T item) {
    print(T.Kind)
    v = attempt { item } else {
        Crashed => item
    }
    return AreaOf(v)
}

print(ByLambda(Square(3)))
print(BySelect(Square(3)))
print(ByRow(Square(3)))
print(ByFold(Square(3)))
print(ByCall(Square(3)))
print(ByAttempt(Square(3)))
```

Case: [types/generic-limit-reader-values.kz](../corpus/types/generic-limit-reader-values.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

T Id<T>(T x) => x

data Box<T>(T Item)

data Missing(int Code)

T | Missing First<T>(List<T> items) {
    if items.Count == 0 {
        return Missing(1)
    }
    return items[0]
}

int Opt<U: Shape>(U? v) {
    if v != null {
        return v.Area()
    }
    return 0
}

int Sum<U: Shape>(List<U> items) => items[0].Area()

int Apply<U>(U v, (U) => int f) => f(v)

int Count<U: Shape>() => 1

data Tag<U: Shape>(int Count)

int ByResult<T: Shape>(T item) {
    print(T.Kind)
    return AreaOf(Id(item))
}

int ByField<T: Shape>(Box<T> b) {
    print(T.Kind)
    return AreaOf(b.Item)
}

int ByMade<T: Shape>(T item) {
    print(T.Kind)
    b = Box(item)
    return AreaOf(b.Item)
}

int ByMap<T: Shape>(Map<string, T> m) {
    print(T.Kind)
    return Opt(m["a"])
}

int ByWith<T: Shape>(Box<T> b) {
    print(T.Kind)
    return AreaOf((b with { Item = b.Item }).Item)
}

int ByFunction<T: Shape>(T item, (T) => T f) {
    print(T.Kind)
    return AreaOf(f(item))
}

int ByCoalesce<T: Shape>(T? item, T other) {
    print(T.Kind)
    return AreaOf(item ?? other)
}

int ByNarrowed<T: Shape>(T? item) {
    print(T.Kind)
    if item != null {
        return AreaOf(item)
    }
    return 0
}

int ByMatch<T: Shape>(T item) {
    print(T.Kind)
    return AreaOf(match T.Kind {
        TypeKind.Class => item
        else => item
    })
}

int ByElse<T: Shape>(List<T> items, T other) {
    print(T.Kind)
    return AreaOf(First(items) else {
        Missing e => other
    })
}

int ByList<T: Shape>(T item) {
    print(T.Kind)
    return Sum([item, item])
}

int ByConditional<T: Shape>(Box<T>? b, T other) {
    print(T.Kind)
    return AreaOf(b?.Item ?? other)
}

int ByLocal<T: Shape>(List<T> items) {
    print(T.Kind)
    List<T> xs = items
    return AreaOf(xs[0])
}

int ByLocalNullable<T: Shape>(T item) {
    print(T.Kind)
    T? x = item
    if x != null {
        return AreaOf(x)
    }
    return 0
}

int ByLocalMap<T: Shape>(Map<string, T> m) {
    print(T.Kind)
    Map<string, T> held = m
    return Opt(held["a"])
}

int ByLocalData<T: Shape>(Box<T> b) {
    print(T.Kind)
    Box<T> held = b
    return AreaOf(held.Item)
}

int ByLocalFunction<T: Shape>(T item, (T) => T f) {
    print(T.Kind)
    (T) => T g = f
    return AreaOf(g(item))
}

int ByLambda<T: Shape>(T item) {
    print(T.Kind)
    f = (T x) => AreaOf(x)
    return f(item)
}

int ByLambdaInferred<T: Shape>(T item) {
    print(T.Kind)
    return Apply(item, x => AreaOf(x))
}

int ByLoop<T: Shape>(List<T> items) {
    print(T.Kind)
    mut total = 0
    for x in items {
        total = total + AreaOf(x)
    }
    return total
}

int ByLoopEntry<T: Shape>(Map<string, T> m) {
    print(T.Kind)
    mut total = 0
    for e in m {
        total = total + AreaOf(e.Value)
    }
    return total
}

int ByLoopMap<T: Shape>(Map<string, T> m) {
    print(T.Kind)
    mut total = 0
    for k, v in m {
        total = total + AreaOf(v)
    }
    return total
}

int ByTypeArgument<T: Shape>(T item) {
    print(T.Kind)
    return Count<T>()
}

int ByDataTypeArgument<T: Shape>(T item) {
    print(T.Kind)
    t = Tag<T>(1)
    return t.Count
}

mut squares = Map<string, Square>()
squares["a"] = Square(3)
print(ByResult(Square(3)))
print(ByField(Box(Square(3))))
print(ByMade(Square(3)))
print(ByMap(squares))
print(ByWith(Box(Square(3))))
print(ByFunction(Square(3), s => s))
print(ByCoalesce(null, Square(2)))
print(ByNarrowed(Square(3)))
print(ByMatch(Square(3)))
print(ByElse([Square(3)], Square(2)))
print(ByList(Square(3)))
print(ByConditional(Box(Square(3)), Square(2)))
print(ByLocal([Square(3)]))
print(ByLocalNullable(Square(3)))
print(ByLocalMap(squares))
print(ByLocalData(Box(Square(3))))
print(ByLocalFunction(Square(3), s => s))
print(ByLambda(Square(3)))
print(ByLambdaInferred(Square(3)))
print(ByLoop([Square(3)]))
print(ByLoopEntry(squares))
print(ByLoopMap(squares))
print(ByTypeArgument(Square(3)))
print(ByDataTypeArgument(Square(3)))
```

Case: [types/generic-limit-interface-argument.kz](../corpus/types/generic-limit-interface-argument.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

Shape s = Square(3)
print(AreaOf(s))
```

Case: [types/generic-limit-caller-limited.kz](../corpus/types/generic-limit-caller-limited.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

int Wrap<U: Shape>(U item) => AreaOf(item)

print(Wrap(Square(3)))
```

Case: [types/generic-limit-caller-unlimited.kz](../corpus/types/generic-limit-caller-unlimited.kz)
```kurz
interface Shape {
    int Area()
}

int AreaOf<T: Shape>(T item) => item.Area()

int Wrap<U>(U item) => AreaOf(item)

print(1)
```

Case: [types/generic-limit-union.kz](../corpus/types/generic-limit-union.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

class Dot : Shape {
    pub int Area() => 0
}

int AreaOf<T: Shape>(T item) => item.Area()

int Use(Square | Dot u) => AreaOf(u)

print(Use(Dot()))
```

Case: [types/generic-limit-nullable.kz](../corpus/types/generic-limit-nullable.kz)
```kurz
interface Shape {
    int Area()
}

class Square(int Side) : Shape {
    pub int Area() => Side * Side
}

int AreaOf<T: Shape>(T item) => item.Area()

int Use(Square? s) => AreaOf(s)

print(Use(Square(3)))
```

Case: [types/generic-limit-written.kz](../corpus/types/generic-limit-written.kz)
```kurz
interface Shape {
    int Area()
}

int AreaOf<T: Shape>(T item) => item.Area()

print(AreaOf<int>(5))
```

Case: [types/generic-limit-unmet-line.kz](../corpus/types/generic-limit-unmet-line.kz)
```kurz
interface Shape {
    int Area()
}

int AreaOf<T: Shape>(T item) => item.Area()

print(AreaOf(
    5))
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

Case: [types/generic-limit-data.kz](../corpus/types/generic-limit-data.kz)
```kurz
interface Shape {
    int Area()
}

data Box<T: Shape>(T Item)

b = Box(5)
print(b.Item)
```

Case: [types/generic-limit-data-use.kz](../corpus/types/generic-limit-data-use.kz)
```kurz
interface Shape {
    int Area()
}

data Box<T: Shape>(T Item)

int Count(Box<int> b) => 1

print(1)
```

Case: [types/generic-limit-data-not-implied.kz](../corpus/types/generic-limit-data-not-implied.kz)
```kurz
interface Shape {
    int Area()
}

data Box<T: Shape>(T Item)

int Count<U>(Box<U> b) => 1

print(1)
```

Case: [types/generic-limit-virtual.kz](../corpus/types/generic-limit-virtual.kz)
```kurz
interface Shape {
    int Area()
}

class Base : Shape {
    pub virtual int Area() => 1
}

class Big : Base {
    pub override int Area() => 4
}

int AreaOf<T: Shape>(T item) => item.Area()

Base b = Big()
print(AreaOf(b))
```

Case: [classes/text-through-limit.kz](../corpus/classes/text-through-limit.kz)
```kurz
interface Texty {
    string Text()
}

void Show<T: Texty>(T item) {
    print(item)
}

Show(1)
```

Case: [classes/text-through-limit-union.kz](../corpus/classes/text-through-limit-union.kz)
```kurz
interface Texty {
    string Text()
}

void Show<T: Texty>(T item) {
    print(item)
}

void Use(int | string u) {
    Show(u)
}

Use("hi")
```

Case: [classes/text-limit-in-signature.kz](../corpus/classes/text-limit-in-signature.kz)
```kurz
interface Texty {
    string Text()
}

data Box<T: Texty>(T Value)

// a type argument meets the limit by its text alone where a signature writes the type, as where a construction does
Box<int> Made(int n) => Box(n)

string Shown(Box<Dot> box) => box.Value.Text()

int Size(List<Box<int>> boxes) => boxes.Count

int Take(int n, (Box<int>) => int run) => run(Box(n))

print(Made(3).Value)
print(Shown(Box(Dot("red"))))
print(Size([Box(1), Box(2)]))
print(Take(4, box => box.Value + 5))

class Dot(string color) {
    pub string Text() => "{color} dot"
}
```

Case: [classes/text-limit-in-field.kz](../corpus/classes/text-limit-in-field.kz)
```kurz
// a type argument meets the limit by its text alone where a field, a parameter of a class and a method of an interface write the
// type, before the declarations of the limit and of the type or after them
data Line(Box<int> Of, Cell<Dot> To)

class Row(Box<int> first) {
    Box<int> last = Box(5)

    pub int First() => first.Value
    pub int Last() => last.Value
}

interface Maker {
    Box<int> Make()
}

class Sevens : Maker {
    pub Box<int> Make() => Box(7)
}

interface Texty {
    string Text()
}

data Box<T: Texty>(T Value)
class Cell<T: Texty>(T Item)
data Dot(int X)

print(Line(Box(1), Cell(Dot(4))).Of.Value)
row = Row(Box(2))
print(row.First())
print(row.Last())
Maker maker = Sevens()
print(maker.Make().Value)
```

Case: [classes/text-limit-unmet-in-field.kz](../corpus/classes/text-limit-unmet-in-field.kz)
```kurz
interface Texty {
    string Text()
}

data Box<T: Texty>(T Value)

// an instance of a class has the text its class declares and no other, so `Node` does not meet the limit
data Line(Box<Node> Of)

class Node(int Id)

print(1)
```

Case: [types/generic-limit-before-its-class.kz](../corpus/types/generic-limit-before-its-class.kz)
```kurz
interface Shape {
    int Area()
}

data Box<T: Shape>(T Item)
class Holder<T: Animal>(T item) {
    pub T Item() => item
}

// the order of the declarations decides nothing: `Square` and `Dog` name what the limits ask of them after these fields
data Line(Box<Square> Of)
class Kennel(Holder<Dog> holder) {
    pub string Sound() => holder.Item().Sound()
}

class Square(int side) : Shape {
    pub int Area() => side * side
}

class Dog : Animal {
    pub override string Sound() => "woof"
}

class Animal {
    pub virtual string Sound() => "quiet"
}

print(Line(Box(Square(3))).Of.Item.Area())
print(Kennel(Holder(Dog())).Sound())
```

Case: [classes/text-call-through-limit-actor.kz](../corpus/classes/text-call-through-limit-actor.kz)
```kurz
// a limit whose one method is `string Text()` is met by the text a value has, an actor's reference by the one `print` gives, and the
// call through it is no message; a call on the reference itself, and one through the interface, is

interface Shown {
    string Text()
}

actor A : Shown {
    pub string Text() => "shown"
}

string Of<T : Shown>(T x) => x.Text()

string Asked<T : Shown>(T x, A it) => it.Text()

a = spawn A()
Shown s = a
print(Of(a))
print(a)
print(Asked(a, a))
print(s.Text())
```

Case: [classes/text-call-through-limit.kz](../corpus/classes/text-call-through-limit.kz)
```kurz
interface Texty {
    string Text()
}

class Tag {
    pub string Text() => "tag"
}

data Point(int X, int Y)

string Show<T: Texty>(T item) => item.Text()

print(Show(1))
print(Show("ok"))
print(Show(Point(1, 2)))
print(Show(Tag()))
n = 4
s = "n={n}"
print(Show(s))
print(s)
```

Case: [actors/generic-reference.kz](../corpus/actors/generic-reference.kz)
```kurz
actor Counter {
    mut int count = 0

    pub int Bump() {
        count = count + 1
        return count
    }
}

T Same<T>(T x) => x

c = spawn Counter()
print(Same(c).Bump())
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

Case: [data/inherit-generic-key-limit.kz](../corpus/data/inherit-generic-key-limit.kz)
```kurz
data Plain(int N)

data Sub<U>(U X) : Plain // `U: Key` is what a key of the base asks for, whatever values the program makes

mut m = Map<Plain, int>()
m[Plain(1)] = 1
print(m.Count)
```

Case: [memory/move-in-a-generic-loop.kz](../corpus/memory/move-in-a-generic-loop.kz)
```kurz
// a loop in generic code hands the items of its own list on with `move`
class Node(string Name, mut int Count)

int Eat(move Node it) => it.Count

int Sum<T>(T x, int n) {
    all = [Node("a", n), Node("b", n + 1)]
    mut sum = 0
    for a in all {
        sum = sum + Eat(move a)
    }

    return sum
}

int Size(move string s) => s.Bytes.Count

void Each<T>(List<T> all) {
    texts = ["a", "bcd"]
    for t in texts {
        print("{all.Count} {Size(move t)}")
    }
}

print(Sum("x", 3))
print(Sum(1, 4))
Each(["x", "y"])
```

Case: [functions/type-parameter-named-as-type.kz](../corpus/functions/type-parameter-named-as-type.kz)
```kurz
data Row(int N)

T First<T, Row>(T x, Row y) => x
print(First(1, 2))
```

### T27 (decided, §4) How type arguments are inferred

A type argument that a call does not write is inferred from the arguments: a type parameter takes the one type that every argument in its
positions has, after the conversions of this chapter (a literal takes the type the other arguments in its positions fix, below). When the
arguments in its positions have different types, or no argument stands in one of its positions, the call is the compile error `cannot-infer`,
and the type arguments are written. This is C#'s inference in Kurz's terms: C# would widen a `byte` to an `int` to make `Max(b, i)` an `int`,
which T8 and T9 do not allow here, and C#'s inference has changed between its versions, so no version of it is named.
*(assumed, §4: T27 reads a type parameter that holds a type; one that holds a constant is never inferred from the arguments, and a call
that writes no type arguments takes its default, or is `cannot-infer` where it has none (T35))* A literal argument takes the type the other
arguments in the parameter's positions fix, so `Pick(small, 1)` with a `byte` infers `byte`; two instances of different classes with one base
are `cannot-infer`, since no common base is searched for. When literals alone stand in a parameter's positions they take the type a constant
expression of them has (L10, L17), so `Pick(1, 2)` infers `int` and `Pick(1, 2.5)` `double`; a literal that does not fit the fixed type,
`Pick(small, 300)` with a `byte`, is `constant-overflow`, as a literal that does not fit the type it takes is wherever it stands (L17); the
items of a list literal of literals given to a parameter `List<T>` count as literal arguments of `T`, so `Pair(1L, [1])` with `Pair<T>(T a,
List<T> b)` infers `long` (M11), while `[]` gives `T` nothing, so `Take([])` with `Take<T>(List<T> xs)`, where no other argument gives `T`, is
`cannot-infer` *(assumed, §4: the items read as arguments of the parameter, of which `[]` has none)*; and where one argument's class is the
base of the other's, `Pick(Dog(), Animal())`, the parameter takes the base, which every argument has (K6).
The lambdas of the call come after every other argument, as in C# and as Rust reads its closures (§4): a lambda
whose parameters' types are known, from the arguments beside it, from the types it writes or because it has none, is read with them, and the
type its body gives (F7) infers the type parameters of its result that are open, so `Read(() => 5)` with `U Read<U>(() => U run)` infers `int`,
and in `Turn(4, x => "n{x}")` the `4` gives `T` and the body `U`; a parameter whose type the lambda does not write takes `move` from the
function type there too (U12). A lambda whose parameter waits for a type parameter that nothing gives, `Twice(x => x)`, leaves the call
`cannot-infer`, whose text names the parameter and both ways out, its type and the type arguments. *(assumed, §4: what one lambda gives can be
the parameter of another, in whatever order they stand; a type parameter that a literal gives a type has it before the lambdas are read, so
`Fold(sizes, 0, (sum, size) => sum + size)` over a list of `long` is `narrowing-conversion` in the lambda's body (T7), and `0L` is written; two
lambdas that give one type parameter two types are `cannot-infer`, whose text names both, where the literals of one take the type another
gives, whichever is read first, so that in `G(() => k, x => x, () => 5)` with `G<A, B>(() => A a, (A) => B b, () => B c)` the `5` is a `long`
where `k` is one, as in C#; of a body with several `return`s whose types differ the first one's type counts, a literal's too but where that
literal takes the type of the ones after it, as an integer takes that of any other number, `return 1` before the `return` of a `long`, and
another that does not fit it is the error of its line (F7); a value that can be `null`, `x > 4 ? "five" : null`, makes the result nullable,
`string?`, where it is the one value, the first or the one after a literal, while the `return` of a `string?` after that of a variable of the
type `string` is `nullable-unchecked`, and a `null` or a `[]` that a body gives alone has no type to give, and where nothing else gives the
type and no nullable type takes the `null`, the one error is that `null`'s (N6) or that `[]`'s (M11), and the call has none; a call with cases
gives its success, whose other cases leave the lambda where its result lists them (O3); and among functions of one name one whose type
parameters a lambda leaves open, or whose types make an error in its body, does not fit (F13), while one that a lambda completes takes the call
where it alone fits exactly, `Of<T>(int n, () => T run)` beside `Of(long n, () => int run)` for an `int`, as in C#.)* Two generic functions
that both fit are `ambiguous-call`, as they are without a lambda (F13; §4), so `Of<T, U>(T value, (T) => U run)` beside `Of<T>(T value, (T) =>
int run)` is for `Of("a", x => 5)`, which writes `Of<string>("a", x => 5)`, where C# takes the second without them. A type parameter inside of
a case of a union, `List<V>?` or `List<V> | Missing`, is given by the argument as one outside of a union is: each case of the argument that the
union does not write is read through the first case of its shape that holds a type parameter, a list, a map, a function or the same generic
type, so `Count(sizes)` with `Count<V>(List<V>? r)` infers `int` from a `List<int>?`, a `List<int>` and `[1, 2]` (§5). A list literal is read
through the first list among the cases that holds one. Where none does, in `T | List<string>`, a literal whose items fit no list that the union
writes is the `T`, a `List<int>` for `[1]`, while one whose items fit such a list, `["a"]`, and the empty `[]` are that list and give the `T`
nothing, so that the call is `cannot-infer` without its type argument and builds with it, `Of<int>(["a"])` *(assumed, §5)*. In a function that
calls itself the type parameters of the call are its own, whatever types of the function around it they take, so that `Count(sizes)` inside of
`Count<V>(List<V>? sizes)` gives its own `V` *(proposed, issue 45)*.

Case: [types/generic-infer-in-nullable.kz](../corpus/types/generic-infer-in-nullable.kz)
```kurz
data Missing

data Box<T>(T Item)

class Shelf<T>(T first) {
    pub T First() => first
}

int Count<V>(List<V>? r) => r == null ? 0 : r.Count

List<int>? Of(bool some) => some ? [1, 2] : null

V? Item<V>(Box<V>? b) => b == null ? null : b.Item

V Either<V>(Shelf<V>? s, V other) => s == null ? other : s.First()

string Sized<V>(List<V> | Missing r) => match r {
    List<V> l => "{l.Count}"
    Missing => "none"
}

int Lists<V>(List<List<V>?> r) => r.Count

// the type inside of the nullable type gives `V`, from a value that may be `null`, one that is not and a list literal
print(Count(Of(true)))
print(Count(Of(false)))
print(Count([1, 2]))
print(Item(Box("a")) ?? "b")
Shelf<int>? none = null
print(Either(none, 7))

// a case of a union gives it as well
List<int> | Missing gone = Missing
print(Sized(gone))
print(Sized([1, 2, 3]))
List<List<int>?> nested = [[1], null]
print(Lists(nested))

// a function that may be `null` takes what its lambda gives, and the literals of a list the type another argument fixes
V? Made<V>((() => V)? make) => make == null ? null : make()

int Both<V>(List<V>? r, V x) => r == null ? 0 : r.Count

long wide = 5
print(Made(() => "made") ?? "none")
print(Both([1, 2], wide))
print(Both(null, 3))
```

Case: [types/generic-calls-itself-with-lambda.kz](../corpus/types/generic-calls-itself-with-lambda.kz)
```kurz
data Pair<A, B>(A First, B Second)

// `T` of the call inside is the `U` of the function around it, and what the lambda gives is the call's own `U`
int Go<T, U>(T value, (T) => Pair<T, U> run, int depth) {
    p = run(value)
    return depth == 0 ? 1 : 1 + Go(p.Second, x => Pair(x, 5), depth - 1)
}

int Swapped<T, U>(T one, U two, (T) => Pair<U, T>? turn, int depth) {
    if depth == 0 {
        return 0
    }

    return 1 + Swapped(two, one, x => null, depth - 1)
}

print(Go("a", x => Pair(x, false), 3))
print(Swapped(1, "a", x => null, 3))
```

Case: [actors/lambda-takes-move.kz](../corpus/actors/lambda-takes-move.kz)
```kurz
// a lambda whose parameter is written without a type takes `move` from the function type, and what its body gives infers `U` with it
class Box(mut int N)

int Grow(move Box b, int more) {
    b.N = b.N + more
    return b.N
}

U Give<U>(Box b, (move Box) => U change) => change(copy b)

// two functions of one name, the first of which passes its box without the word
U Of<U>(string label, Box b, (Box) => U read) => read(b)

U Of<U>(int times, Box b, (move Box) => U change) => change(copy b)

box = Box(4)
print(Give(box, x => Grow(move x, 1)))
print(Give(box, (move Box x) => Grow(move x, 2)))
print(Give(box, x => {
    if x.N > 4 {
        return Grow(move x, 3)
    }
    return x.N - 1
}))
print(Of(1, box, x => "{Grow(move x, 5)}!"))
print(Of("read", box, x => x.N))
print(box.N)
```

Case: [types/generic-class-base.kz](../corpus/types/generic-class-base.kz)
```kurz
// one argument's class is the base of the other's, so the parameter takes the base, in either order, from the items of a list and from
// what two lambdas give
class Animal(string Name) {
    pub virtual string Sound() => "quiet"
}

class Dog(string Name, int Legs) : Animal(Name) {
    pub override string Sound() => "woof"
}

class Cat(string Name) : Animal(Name)

T First<T>(T a, T b) => a

U Either<U>(bool left, () => U a, () => U b) => left ? a() : b()

print(First(Dog("rex", 4), Animal("tom")).Name)
print(First(Animal("tom"), Dog("rex", 4)).Name)

pets = [Dog("rex", 4), Animal("tom"), Cat("kim")]
print(pets[0].Sound())
print(pets.Count)

print(Either(false, () => Animal("tom"), () => Cat("kim")).Name)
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

Case: [types/lambda-gives-type.kz](../corpus/types/lambda-gives-type.kz)
```kurz
// a lambda is read after the other arguments, and what its body gives infers the type parameters they leave open
data Fault(string Why)
data Box<T>(T Item)

U Read<U>(() => U run) => run()

U Turn<T, U>(T value, (T) => U change) => change(value)

U Chain<T, S, U>(T value, (T) => S first, (S) => U second) => second(first(value))

List<U> Each<T, U>(List<T> items, (T) => U change) {
    mut changed = List<U>()
    for item in items {
        changed.Add(change(item))
    }
    return changed
}

(T) => bool Not<T>((T) => bool test) => x => !test(x)

T | Fault Try<T>(() => T | Fault run) => run()

int | Fault Load(int id) => id > 0 ? id : Fault("disk")

print(Read(() => 5))
print(Turn(4, x => "n{x}!"))
print(Chain(100, x => "{x}", s => s.Bytes.Count))
print(Each([1, 2, 3], x => x * x))
print(Turn(4, x => Box(x)).Item)

// `"five"` or `null` is a `string?`, which the `string` of the other `return` fits: a body may have several
print(Turn(4, x => {
    if x > 5 {
        return "big"
    }
    return x > 4 ? "five" : null
}) ?? "none")

// the types a lambda writes for its parameters give a type parameter too
small = Not((int x) => x > 5)
print(small(4) ? "small" : "big")

print(Try(() => Load(0)) else { Fault f => f.Why.Bytes.Count })
print(Try(() => Load(7)) else { Fault f => f.Why.Bytes.Count })
```

Case: [types/lambda-gives-two-types.kz](../corpus/types/lambda-gives-two-types.kz)
```kurz
U Either<U>(bool first, () => U a, () => U b) => first ? a() : b()

print(Either(true, () => 5, () => "five"))
```

Case: [types/lambda-gives-no-type.kz](../corpus/types/lambda-gives-no-type.kz)
```kurz
// the lambda's `x` waits for a `T`, and nothing else gives it one: `Twice<int>(x => x)` or `Twice((int x) => x)`
int Twice<T>((T) => T change) => 2

print(Twice(x => x))
```

Case: [types/lambda-after-the-seed.kz](../corpus/types/lambda-after-the-seed.kz)

Case: [types/lambda-gives-null.kz](../corpus/types/lambda-gives-null.kz)
```kurz
// a body that gives `null` alone gives `U` nothing: the one error is that `null`'s, and the call has none beside it
U Read<U>(() => U run) => run()

x = Read(() =>
    null)
print(x)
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

Case: [types/lambda-nest.kz](../corpus/types/lambda-nest.kz)
```kurz
// each call takes its type from the lambda in it, five of them inside one another
U Read<U>(() => U run) => run()

U Turn<T, U>(T value, (T) => U change) => change(value)

U Either<U>(bool first, () => U a, () => U b) => first ? a() : b()

print(Read(() => Read(() => Read(() => Read(() => Read(() => 5))))))

// a parameter of each lambda, whose type the call around it gives
print(Turn(1, a => Turn(a + 2, b => Turn(b + 3, c => Turn(c + 4, d => Turn(d + 5, e => e))))))

// two lambdas beside each other in each call, whose types are one
print(Either(true, () => Either(true, () => Either(true, () => Either(true, () => Either(false,
    () => 6, () => 5), () => 4), () => 3), () => 2), () => 1))
```

Case: [types/lambda-nest-types.kz](../corpus/types/lambda-nest-types.kz)
```kurz
// what a lambda inside another gives is the type its own body has there
data Pair(int A, string B)

U Read<U>(() => U run) => run()

U Turn<T, U>(T value, (T) => U change) => change(value)

T Same<T>(T x) => Read(() => Read(() => x))

string Shown<T>(T x) {
    mut parts = List<string>()
    for f in T.Fields {
        value = Read(() => Read(() => f.Get(x)))
        parts.Add(Read(() => Read(() => "{f.Name.ToLower()} {value}")))
    }
    return string.Join(", ", parts)
}

// two lambdas of one line, which nothing but their bodies tells apart, and two of one body, which see a `v` of another type each
print(Read(() => Read(() => 1) + Read(() => "ab").Bytes.Count))
print(Read(() => Turn(1, v => Read(() => v)) + Turn("ab", v => Read(() => v)).Bytes.Count))

// each copy of a generic function has its own types, and each round of a loop over the fields its field's
print(Same(4) + 1)
print(Same("abc").Bytes.Count)
print(Shown(Pair(4, "b")))

// a `long` two lambdas down is a `long`
long six = Read(() => Read(() => 6L))
print(six)
```

Case: [types/lambda-nest-overload.kz](../corpus/types/lambda-nest-overload.kz)
```kurz
// the outer lambda is read with a `string` for the one function and with an `int` for the other, and the lambda inside gives what `v` is there
U Read<U>(() => U run) => run()

int Of(long n, (string) => int run) => run("abc")

U Of<U>(int n, (int) => U run) => run(n)

int k = 4
long l = 4
print(Of(k, v => Read(() => v)) + 1)
print(Of(l, v => Read(() => v.Bytes.Count)))
```

Case: [types/lambda-nest-error.kz](../corpus/types/lambda-nest-error.kz)
```kurz
// an error in the innermost of five lambdas stands once, at its line, though the body is read for what it gives and then under its type
U Read<U>(() => U run) => run()

U Either<U>(bool first, () => U a, () => U b) => first ? a() : b()

int count = 4

print(Read(() => Read(() => Read(() => Read(() =>
    Either(count > 3, () => 5, () => "five"))))))
```

Case: [types/generic-cannot-infer-classes.kz](../corpus/types/generic-cannot-infer-classes.kz)
```kurz
class Animal {
    pub string Text() => "animal"
}

class Dog : Animal {
    pub int Legs() => 4
}

class Cat : Animal {
    pub int Lives() => 9
}

T Pick<T>(T a, T b) => a

print(Pick(Dog(), Cat()))
```

Case: [types/generic-literal-argument.kz](../corpus/types/generic-literal-argument.kz)
```kurz
T Pick<T>(T a, T b) => a

byte small = 7
byte r = Pick(small, 1)
print(r)
```

Case: [types/generic-cannot-infer.kz](../corpus/types/generic-cannot-infer.kz)
```kurz
T Pick<T>(T a, T b) => a

byte small = 1
int i = 2
print(Pick(small, i))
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

Case: [values/list-literal-item-fixes.kz](../corpus/values/list-literal-item-fixes.kz)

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

Case: [types/lambda-gives-in-generic.kz](../corpus/types/lambda-gives-in-generic.kz)
```kurz
class Box<T>(T Item) {
    pub U Turn<U>((T) => U f) => f(Item)
}

int Count<J>(List<J> xs) => xs.Count

// the lambda's parameter has the type parameter of the code around the call, and its result gives the method's own
string Told<T>(T item) {
    box = Box(item)
    once = [box.Turn(x => 5)]
    twice = [box.Turn(x => "a"), box.Turn(x => "b")]
    return "{Count(once)} {Count(twice)}"
}

List<int> Kept<T>(T item) => [Box(item).Turn(x => 5)]

string Last<T>(T item, (T) => string say) => Box(item).Turn(x => Box(say(x)).Turn(s => "{s}!"))

print(Told(true))
print(Kept("k"))
print(Last(1, n => "b"))
```

### T33 (decided, §4) Reading a type in generic code

A generic function (T19) reads the type each of its copies is made for, while the program compiles, through members of a type parameter, as Zig's `@typeInfo` reads a type. `T.Kind` is the kind of the type: a number type, `string`,
`bool`, a list, a map, a nullable form, a `data` type, an `enum` or a union, and a `match` on it tells the kinds apart; a `flags` type is of the kind `TypeKind.Enum`, as C#'s `[Flags]` type is an enum (§4). `T.IsFlags` tells the two apart: a constant `bool`, true in a copy for a flags type and false in every other, and a `match` on it reads its one arm in each copy, as one on `T.Kind` does *(assumed, §4, issue 71)*. A `TextBuilder` is of
the kind `TypeKind.List`, the kind of its layout, a block as a `Bytes` (M9, X15) (§12), so that a `match` on `T.Kind` takes its list arm in a copy for a builder; that arm is checked with the builder's own members, as any arm of a
copy is checked with its type's, so that an index of the value there is `string-index`, its `Count` `unknown-name` and a `for` over it `type-mismatch`, a builder being no list, range or map (C6), at the arm's line, and `T.Fields`
there `kind-not-read`, as in every copy whose type is no `data` type, while an arm that reads what a builder has, `value.Bytes` or a hole `{value}`, builds *(assumed, §12: the build's reading of the cost, a builder
has no index, which a list's arm may read)*. A copy for a `flags` type is checked as any copy, so that `<` on two `T` values in its arm `TypeKind.Enum` is `type-mismatch` at the `<` (D13), where the copy for an `enum`
value builds (§4, against a refusal of a set at a generic call whose copy compares with `<`, at the cost of a change of the checker and a text of its own). A loop over `T.Fields` walks a `data` type's fields in the order of their
declaration, unrolled in each copy: `f.Name` is a constant `string`, `f.Type` stands as a type argument, and `f.Get(value)` is the field's value, typed as the field. `f.HasDefault` says whether the field has a default value (D11),
and `f.Default` is that value, typed as the field, as C#'s `HasDefaultValue` and `DefaultValue` give a parameter's (§4). A `bool` beside `f.Name` says whether the constructor takes the field, true for the primary constructor's and
false for the body's, while `T.Fields` stays one list (§4): `f.InConstructor` *(assumed, §4: the name, left to the change that builds it)*. *(assumed, §4: `f.HasDefault` and `f.InConstructor` are constants
of the pass, as `f.Name` is; each read of `f.Default` evaluates the default anew, in the declaration that writes it, as a call that leaves the argument out does (D11); a field of the body has an initializer (D16) and no default
value; a field that a `data` type inherits (D7) has the default its own constructor gives it; and `f.Default` of a field that has no default value is `unknown-name` at the read, which names the field, since that field has no such
member)* *(assumed, §4: a pass does not check what `f.HasDefault` or `f.InConstructor` excludes, a block of an `if`, a side of `c ? a : b` (T40) or the right side of `&&` or `||` (T18), as a copy does not check an arm of a `match`
on `T.Kind` for another kind: so `f.HasDefault ? f.Default : other` and `if f.HasDefault { print(f.Default) }` build for a type with fields of both kinds. The condition is made of the two, `!`, `&&` and `||`, and is read from the
left as far as it decides itself: `f.HasDefault && all` excludes in a pass whose field has no default, and `all && f.HasDefault` excludes in none; no other condition excludes, an `if` on `f.Name` or on `T.Kind` among them, and no
`while`, no `match` on `f.HasDefault` and no jump out of the pass before the read; a variable that excluded code names counts as read, as in an arm that a copy does not read; and a conditional that a pass decides fits the type
around it (T40) and has the type of the side it takes, so that `text ?? (f.HasDefault ? f.Default : "?")` is a `string` (N4))* `T.Make(f => ...)` makes a value of a `data` type: it is unrolled into one call of the type's primary
constructor, with one argument for each field in order, so that its constraints are checked as at any construction. `T.From(n)` in an arm for `TypeKind.Enum` is the value of the `enum` whose number is `n`, `T | Invalid`: the call
and the result that the `enum` has by its own name (D18), the way back from `value.Number` (§4, against a member of its own on the type parameter and against the form refused). *(assumed, §4: in a copy for a
`flags` type it is the set of that number or `Invalid` (D19); an `enum` that numbers none of its values is `enum-number` at `T.From` in its copy (D20); in a copy whose type is neither it is `kind-not-read`, as `T.Make` is in one
whose type is no `data` type; it makes no function one that is checked in its copies (below), so that in a function that neither reads its type nor passes its type parameter to one that does it is `unknown-name` at its text (V10);
with no call it is `syntax` (F11); and in a copy for an `enum` or a `flags` type the name is that type's own, which meets no limit that declares a `static` member (T19))* *(assumed, §4, with the build: it stands outside such an
arm too, in a copy for an `enum` or a `flags` type of a function that reads its type or passes its type parameter to one that does, as `T.Make` does)* Passing a type argument grants its reading, whatever package declared the type.
`T.Fields` holds the primary constructor's fields (D14), then the `pub` fields the body declares (F9, D16), in the order of their declaration, and never a field the body keeps private; `T.Make` sets the primary constructor's
fields alone (§4). In a copy whose type has constraints (record, section 13) `T.Make` gives `T | Invalid`, and `T` in any other copy; a generic function lists every outcome that the copies its calls make can give, and a copy that
gives one its function does not list is `unlisted-case` at the call that made the copy (§4, for the copies that calls make); each copy is checked at the
call that made it, as each copy is checked alone, so that a function whose calls make no copy that gives `Invalid` need not list it, `Remake` below among them, while that call can be a caller's in another package than the function
(§4). A variable, a parameter, a loop's variable, a binding of a `match` arm or a lambda's parameter named like a type parameter of the function around it, one that holds a constant among them (T35), is `redeclared` (V9), as C#'s
CS0412 refuses a parameter, a local variable and a `foreach` variable named like a method's type parameter, and as C# refused, up to its language version 7.3, the three forms its later versions let hide the type parameter, a
lambda's parameter, a variable inside a lambda and a local function's parameter (§4, one reading for both with a constant): a parameter of the function, part of its signature, from its text in every case, where no call
reaches the function too (§4) *(assumed, §4, with the build: what follows reads only a program that the parameter's `redeclared` refused, so that `T.Kind`, `T.Fields` and `T.Make` always read the type a copy binds, and the name of
a constant its value, in every program the checker accepts (§4); in a copy such a parameter stands with no type, and the name reads it, not the type the copy binds, in `T.Make`, in a loop over `T.Fields`, in a `match` on `T.Kind`
and in `T.Kind` read as a value, so that none of them reports anything more, the parameter's `redeclared` being the one error of its cause, E1, and the name of a constant reads such a parameter in the same way, not the constant's
value, `void F<const int N>(int N)`; the name in a type position, `T r`, `Other<T>(x)` or `T?`, reads the type parameter, as it does in the same program without the parameter, and the body of that loop and the bodies of the
`match`'s arms are checked as any block is, so that each reports the errors it reports without the parameter)*, and each other such declaration where the body is checked (below): once from its text, or in each copy a call makes
for a function checked in its copies alone, so not at all where no call reaches such a function. *(assumed, §4, with the build: each is reported once, at the declaration, however many copies give it (below))* *(assumed, §4:
`T.Kind` is a value of `enum TypeKind`, a name every file sees, so that a file's own `TypeKind` is `redeclared` (V9); it has a value for each built-in type, named as the type, `TypeKind.Int` and `TypeKind.Char` among them, and one
for each other kind, `TypeKind.Data` and `TypeKind.List` among them, a file, a socket, a hasher, a command and a child being of the kind `TypeKind.Class`; an arm of a `match` on `T.Kind` is checked only in the copies whose kind it
names; `Kind`, `Fields` and `Make` are members of a type parameter alone; `f.Get(value)` reads as `value.Field`; `f` stands in `f.Name`, `f.Type`, `f.Get(value)`, `f.HasDefault`, `f.Default`, `f.InConstructor`, `f.Attribute<A>()`
and the two questions below, and anywhere else is `syntax`; what they give is no place, so that an assignment to one is `assign-immutable`; `f.Get` takes a value of `T` or of a type derived from it, and one of another type is
`type-mismatch`)* The parts of the other kinds are `T.Item`, the type of a list's items, `T.Key` and `T.Value`, those of a map's keys and values, `T.Inner`, a nullable type without its `null`, and `T.Cases`, the cases of a union
(§4; *(assumed, §4: their names, and the cases)*). *(assumed, §4, with the build: the first four are types, and stand in the body of a function wherever a type does, `List<T.Item>()`, `T.Key
key = ...` and `T.Inner inner =>` in an arm of a `match` among them; where a value stands each is `syntax`, as with type arguments after it; one that the type of a copy does not have is `kind-not-read` at the call that made the
copy, as `T.Fields` in a copy for no `data` type is, a `TextBuilder`, of the kind `TypeKind.List`, having no `T.Item`; and the build says `not supported` to one in a signature, in a field and in a generic class or actor, whose
text is read once for every type. No type argument is found through one (T27). A loop over `T.Cases` is unrolled as one over `T.Fields` is, once for each case: `c.Name` is the name of the case's type, `c.Type` that type, so that
`match value { c.Type held => ...  else => { } }` reads the value where it is of the case, and `c.Has<A>()`, `c.Attribute<A>()` and `c.Is<V>()` ask the case what they ask a field; `c` in any other place is `syntax`.
`T.Cases.Count(c => ...)` is a constant as `T.Fields.Count(f => ...)` is. The cases of a named union come in the order of its declaration (D22), those of a union written with `|` the first and then the others by their names, since
the order of these is no part of the type (D9); a nullable type is of the kind `TypeKind.Nullable` and has no `T.Cases`, its `T.Inner` has them)* The values of an `enum` are `T.Values` (§4; *(assumed, §4: the name)*). *(assumed, §4, with the build: the names of a flags type are its `T.Values` too; a loop over it is unrolled as one over `T.Fields` is, once for each value of an `enum` in the order of its declaration, and once for each name of a flags type, neither for `None` nor for a set of several (D17): `v.Name` is the name, a constant `string`, `v.Value` the value itself, of the type `T`, so that `v.Value == value` asks for it and `return v.Value` gives it, as .NET's `Enum.GetValues<T>()` has them, and `v.Number` its number (D18, D19), a constant `int`, which is `enum-number` in a copy for an `enum` that numbers none of its values (D20); `v.Has<A>()` and `v.Attribute<A>()` ask the value what they ask a field, and `T.Values.Count(v => ...)` is a constant as `T.Fields.Count(f => ...)` is; `v` in any other place is `syntax`, `v.Type` and `v.Is<A>()` among them, since the type of each value is `T`; and a copy for a type of another kind is `kind-not-read`)* `f.Attribute<A>()` is the attribute `A` that the field carries, or `null`, of the
type `A?` and known while the program compiles (§4), where C#'s `GetCustomAttribute<A>()` reads it as the program runs. *(assumed, §4, with the build: an attribute derived from `A` is given too, two of them before one field are
`type-mismatch`, as C#'s throws for two, and so is an `A` that is no attribute, and it takes one type and no value, else `syntax`; each read makes the value anew, and what `== null`, `?.` and `??` give of it is known while the
program compiles too, so that a condition of `T.Fields.Count` and a `const assert` take it (T37), and a `match` on such a condition reads its one arm, as one on `f.Has<A>()` does; one on the value itself is a `match` as any other,
of which every arm is checked)* *(assumed, §4, with the build of attributes (D25): `f.Has<A>()` says whether the field carries the attribute `A` or one derived from it, as C#'s `IsDefined` does, and `f.Is<A>()` whether the field's
type is `A`; each is a constant `bool`, takes one type and no value, else `syntax`, and `f.Has` of a type that is no attribute is `type-mismatch`; a `match` on one of them reads its one arm in each pass, as a `match` on `T.Kind`
does in each copy, and is `match-not-exhaustive` where it has no arm for the answer of a pass, while an `if` on one narrows nothing, so that `match f.Has<KeyAttribute>() { true => ..., false => ... }` reads a key's field in a form
that no other field's type has to take; `T.Fields.Count(f => ...)` is a constant `int`, how many of the fields a loop over `T.Fields` walks the condition holds for, the lambda's body being read once for each field: a `bool` that
the build knows while the program compiles, from `f.Name`, `f.HasDefault`, `f.InConstructor`, the two questions, `T.Kind`, a count of its own, literals, the operators on them and the functions that T37 runs; a body of another type is `type-mismatch`, a call
with anything but one lambda of one parameter with no type is `syntax`, and the build says `not supported` to a body that reads what is known only as the program runs; and a `const assert` takes all three (T37), so that a package
stops the build at the call that gives it a type with no key, or with two)* *(assumed, §4, issue K1190: `T.FieldType<A>` is a type, that of the one field of `T` that has the attribute `A` or one derived from it, as Zig's
`@FieldType` is the type of a field, so that `data Ref<V>(V.FieldType<KeyAttribute> Key)` holds what a `V` has as its key; it stands in the signatures of generic code and in its bodies, but in no generic class or actor, whose text
is checked once for all its types, where the build says `not supported`. No type argument is found through it, since many types can have a key of one type (T27): an argument for it is held to the type that the others gave. A type
argument with no such field, or with more than one, is `type-mismatch`, and one that is no `data` type `kind-not-read`, where the type that takes the field's is written, or, in a copy, at the call outside every copy that made it;
a field whose type takes its own type so, a key of `User` that is a `Ref<User>`, is `type-mismatch` at that field, and so is a circle of several types, a key of `User` that is a `Ref<Town>` where the key of `Town` is a
`Ref<User>`: once, at the first field of the circle in the order of the declarations; an `A` that is no attribute is `type-mismatch`, and none, or more than one, `syntax`)* *(assumed, §4, issue K1190: `Table.Uses.Count(t => ...)`
of a generic `data` type `Table<K, V>` is a constant `int`: how many of the types that the fields of the program's `data` types write with `Table` the condition holds for, each type once, one inside another type among them,
`Table<int, User>?` or a list of them. `t.K` and `t.V` in the condition are the type arguments of the one looked at, and read as the type parameters of a copy do, so that `Table.Uses.Count(t => t.V.Fields.Count(f =>
f.Is<Ref<V>>()) > 0)` is how many tables have rows that name a `V`; `t` in any other place is `syntax`, and a name for it that is visible already, that of a count around this one among them, `redeclared` (V9). A name in the
condition that nothing has, and a condition that is no `bool`, are errors where no field has the type too. A field of a class and a variable of the type count for nothing, so that the count is known before a body is read and no
answer depends on another one, and neither does a field of a generic `data` type by itself: it counts with each list of type arguments that another field gives that type, `Shelf<User>` for `data Shelf<V>(Table<long, V> Rows)`. It
is asked in a function that is checked in its copies, which it makes one, in a `const assert` there (T37) and in the condition behind a case (O12), and elsewhere the build says `not supported`, as it does to the uses of a type
that another package declares. A `match` on a condition made of these counts and of the questions to a field, `match V.Fields.Count(f => f.Has<UniqueAttribute>()) > 0 { true => return Taken  false => ... }`, reads its one arm, as
one on `f.Has<A>()` does, so that the body of a function returns a case that stands only for some types where it stands. One with a kind beside such a question, `V.Kind == TypeKind.Data && V.Fields.Count(...) > 0`, reads its one
arm too, but a `V` that is no `data` type is `kind-not-read` there, since the question is asked whatever stands before it; and one on a comparison of kinds alone reads both of its arms)* A `match` on `T.Kind` is not held to name
every kind or end in an `else` arm, unlike one on a union or an `enum` (O8, D12): it is checked in each copy, and where it has no arm for the kind of a copy's type argument, the call that made the copy is the compile error
`kind-not-read`, which names the generic function, the type, its kind and the path of fields that led to it (§4). Only a `match` with `T.Kind` as its subject narrows: an `if` on `T.Kind` narrows nothing, so that `T.Fields` in its
branch, in a copy whose type is not a `data` type, is that error too (§4). *(assumed, §4: the id; that `T.Fields` and `T.Make` in a copy whose type is not a `data` type are the same error)* *(assumed, §4: `T.Make` takes one lambda
of one parameter with no type, and any other argument is `syntax`; in the lambda's body `f` stands as in a loop over `T.Fields`, `f.InConstructor` true for every field; a type with no fields gives its value, and a variable the
body names counts as read in a copy of such a type, as in an arm of a `match` on `T.Kind` that a copy does not read; a case that a call in a body gives beside the field's type leaves the function that holds `T.Make`, as one of any
argument of a call does (§5), the bodies running in the order of the fields, as F12 evaluates arguments)* Where that function does not list such a case, it is `unlisted-case` at that call's line in the body, with O3's text; the
call that made the copy, where a copy that gives an outcome its function does not list is `unlisted-case` above, is the place of an outcome the type gives, `Invalid` (§4, against moving the report to the call that made the copy).
*(assumed, §4, with the build: it is reported once for each case the copies give, the same case of several copies once)* A generic function that reads its type, and one that passes its type parameter to such a function, is checked
only in the copies that calls make, in its body: an error in its body shows at its first copy, and the body of one that no call reaches is never checked (§4). Its signature, its type parameters among them, is checked from the text
in every case, so that F16 refuses a type parameter of a function no call reaches too (§4; the cost is that a misnamed type parameter in a function nobody calls is an error, where). *(§4, read from Zig's source on 2026-11-07
and not checked with a Zig compiler: Zig's AstGen refuses a parameter that shadows a declaration in a function nobody references too, a `comptime` type parameter among them, and only its analysis of the body waits for
a reference)* A copy is made at the first call that names its type arguments in the order the checker reads a file: the bodies of its functions, in the order of their declarations, the overloads of one name at the first of them,
then the methods of its classes, class by class and method by method in the order of their declarations, the overloads of one name at the first of them, then the top-level code, the calls of a copy's body before the calls that
follow the call that made it. A later call with the same type arguments reads that copy, so that an error of the copy is reported once, and one reported at the call, `kind-not-read` or the `unlisted-case` of an outcome the type
gives, shows at that first call, the call that made it (§4, against the first call in the order of the text and against a report at every call that names the copy; the cost is that the line named is not always the first in the
file). Where that copy was made inside another copy, the call is the one outside every copy that made the outermost copy (§4, against the call inside a copy that made it). The order is stated for one file, and the order across the
files of a program is open (§14, which names its options). *(assumed, §4, with the build: a call that infers its type arguments makes a copy as one that writes them; a fault of the function's text that several copies give,
`redeclared` (V9) among them, is reported once, at its line, and one that differs between copies, `kind-not-read` for each kind, once for each copy)* *(assumed, §4: a variable that an arm of a `match` on `T.Kind` names counts as
read in a copy that does not read that arm; the copies are made depth first: the copies that the calls of a copy ask for are made after its body is checked, in the order of those calls in its text, each with its own copies before
the copy of the call after it, and the copies that calls outside every copy ask for are made after the code outside the copies is checked, the calls in the bodies of functions first, then those in the bodies of methods, then those
of the top-level code, each body's calls in the order of its text, each call with its whole chain before the call after it makes a copy, so that which copies a build made where a chain stopped at the bound, and so which errors it
shows, depends on the order of those calls, and a swap of two of those calls can change them, where their chains share a copy; a later call that reads a copy already made (§4) makes no chain of
its own, so that the copy is in the chain of the outer call that made it first; the outer call of a chain of copies is the call outside every copy that made its first copy, and for a copy made inside another copy the build stops,
and an error reported at the call shows, at the outer call of its chain, not at the call inside a copy that made it, so that for such a copy its first call is read as that outer call; the bound
stops the chains of one outer call alone: another outer call still makes its copies, and each outer call whose chain reaches the bound reports its own `not supported`, so that one build can report more than one; a build in which a
chain of copies stopped at the bound of 64 copies (the record, section 14) reports the errors outside the copies, those of the copies that other outer calls make, before that chain or after it, the `not supported` of that bound
and the errors of the copies made before it, while a copy of the same outer call that the chain asks for after the bound is not made, so that, where no other outer call asks for that copy, its errors show only in a build where the
chain is ended, and another outer call that asks for it makes it and reports its errors in the same build)*

Case: [actors/attempt-in-copies.kz](../corpus/actors/attempt-in-copies.kz)
```kurz
data Two(int A, string B)

T Thrown<T>(T x, bool on) {
    if on {
        throw x
    }

    return x
}

int Work(int n) {
    if n < 3 {
        throw "small {n}"
    }

    return n * 10
}

// each copy of a function that reads its type has a `Reason` of its own: the block throws the copy's `T`
string Tried<T>(T x) => attempt { "{T.Kind}: {Thrown(x, true)}" } else {
    Crashed c => match c.Reason {
        T t => "{T.Kind}: threw {t}"
        RuntimeError r => r.Detail
    }
}

// and so has each pass of a loop over the fields of a type
void Each<T>(T x) {
    for f in T.Fields {
        n = attempt { Work(1) } else {
            Crashed c => match c.Reason {
                string s => s.Bytes.Count
                RuntimeError r => 0
            }
        }
        print("{f.Name} {n}")
    }
}

print(Tried(1))
print(Tried("a"))
Each(Two(1, "b"))
```

Case: [functions/fields-made-in-lambda.kz](../corpus/functions/fields-made-in-lambda.kz)
```kurz
data Pair(int A, string B)

P Added<P>(mut List<int> all, P part) {
    all.Add(1)
    return part
}

// `Make` asks the lambda once for each field, whose call changes a list of the code around it
string Fields<K>(K key) {
    mut all = List<int>()
    same = K.Make(f => Added(mut all, f.Get(key))) == key
    return "{all.Count} {same}"
}

print(Fields(Pair(1, "a")))
```

Case: [types/type-fields.kz](../corpus/types/type-fields.kz)
```kurz
data Order(string Id, int Count)

void ShowFields<T>(T value) {
    for f in T.Fields {
        print("{f.Name} = {f.Get(value)}")
    }
}

ShowFields(Order("a1", 3))
```

Case: [types/type-fields-given.kz](../corpus/types/type-fields-given.kz)
```kurz
data Order(string Id, List<int> Parts)

data Count(int Of, int? Seen)

string Shown<T>(T value) {
    match T.Kind {
        TypeKind.Int => return "whole"
        TypeKind.String => return "text"
        else => return "other"
    }
}

T Same<T>(T value) => value

string Fields<T>(T value) {
    mut text = ""
    for f in T.Fields {
        // the value of the field gives `Shown` its type, and so it does through `Same`
        shown = "{f.Name}={Shown(Same(f.Get(value)))}"
        text = text == "" ? shown : "{text}, {shown}"
    }

    return text
}

int Twice<T>(T value) {
    mut count = 0
    for f in T.Fields {
        count = count + [f.Get(value)].Count
    }

    return count
}

print("Order: {Fields(Order("a1", [1, 2]))}")
print("Count: {Fields(Count(3, null))}")
print("Count: {Twice(Count(3, null))} of it")
```

Case: [types/type-fields-type.kz](../corpus/types/type-fields-type.kz)
```kurz
data Point(int X, int Y)
data Shape(string Name, Point Corner)

string Show<T>(T value) => match T.Kind {
    TypeKind.Data => Fields(value)
    else => "{value}"
}

string Fields<T>(T value) {
    mut text = ""
    for f in T.Fields {
        f.Type part = f.Get(value)
        shown = Show<f.Type>(part)
        text = "{text}{f.Name}=({shown});"
    }
    return text
}

print(Show(Shape("box", Point(1, 2))))
```

Case: [types/type-kind.kz](../corpus/types/type-kind.kz)
```kurz
data Order(string Id, int Count)

void ShowKind<T>() {
    match T.Kind {
        TypeKind.Data => print("data")
        TypeKind.String => print("string")
        else => print("other")
    }
}

ShowKind<Order>()
ShowKind<string>()
ShowKind<bool>()
```

Case: [types/type-make.kz](../corpus/types/type-make.kz)
```kurz
data Point(int X, int Y)

T Zero<T>() => T.Make(f => 0)

print(Zero<Point>())
```

Case: [types/type-make-get.kz](../corpus/types/type-make-get.kz)
```kurz
data Order(string Id, int Count)
data Label(string Name, string Tag)
data Empty

T Remake<T>(T value) => T.Make(f => f.Get(value))

T Names<T>() => T.Make(f => "{f.Name}!")

T Lazy<T>() => T.Make(f => (() => f.Name)())

void Twin<T>(T value) {
    for g in T.Fields {
        print("{g.Name}: {T.Make(f => f.Get(value))}")
    }
}

print(Remake(Order("a1", 3)))
print(Remake(Empty))
print(Names<Label>())
print(Lazy<Label>())
Twin(Order("b2", 4))
```

Case: [types/field-type.kz](../corpus/types/field-type.kz)
```kurz
data KeyAttribute : Attribute

data User([Key] int Id, string Name)
data Town([Key] string Name, int People)

// holds what `V` has as its key: an `int` of a `User`, a `string` of a `Town`
data Tag<V>(V.FieldType<KeyAttribute> Key, string Note)

bool IsAt<V>(V.FieldType<KeyAttribute> key, Tag<V> tag) => tag.Key == key

ann = Tag<User>(7, "Ann")
print(ann)
print(ann.Key + 1)
print(Tag<Town>("Graz", "a town"))
print("{IsAt(7, ann)} {IsAt(8, ann)}")
```

Case: [types/field-type-none.kz](../corpus/types/field-type-none.kz)
```kurz
data KeyAttribute : Attribute
data Note(string Text)

data Tag<V>(V.FieldType<KeyAttribute> Key)

data Page(Tag<Note> Of)
```

Case: [types/field-type-two.kz](../corpus/types/field-type-two.kz)
```kurz
data KeyAttribute : Attribute
data Pair([Key] int One, [Key] int Other)

data Tag<V>(V.FieldType<KeyAttribute> Key)

void Show<V>(V row, Tag<V>? tag) {
}

Show(Pair(1, 2), null)
```

Case: [types/field-type-kind.kz](../corpus/types/field-type-kind.kz)
```kurz
data KeyAttribute : Attribute

data Tag<V>(V.FieldType<KeyAttribute> Key)

data Page(Tag<int> Of)
```

Case: [types/field-type-itself.kz](../corpus/types/field-type-itself.kz)
```kurz
data KeyAttribute : Attribute

data Tag<V>(V.FieldType<KeyAttribute> Key)

data User([Key] Tag<User> Id)
```

Case: [types/field-type-circle.kz](../corpus/types/field-type-circle.kz)
```kurz
data KeyAttribute : Attribute

data Tag<V>(V.FieldType<KeyAttribute> Key)

data User([Key] Tag<Town> Id)
data Town([Key] Tag<User> Id)
```

Case: [types/field-type-inside.kz](../corpus/types/field-type-inside.kz)
```kurz
data KeyAttribute : Attribute

data Town([Key] string Name, int People)
data Trip([Key] Town To, int Days)

data Tag<V>(V.FieldType<KeyAttribute> Key)

// the key of a `Trip` is a `Town`, so `At` holds what a `Town` has as its key, a `string`
data Stay<V>(Tag<V.FieldType<KeyAttribute>> At)

bool IsAt<V>(Tag<V.FieldType<KeyAttribute>> a, Tag<V.FieldType<KeyAttribute>> b, V row) => a.Key == b.Key

stay = Stay<Trip>(Tag<Town>("Graz"))
print(stay.At.Key)
print(stay)

trip = Trip(Town("Wien", 2), 3)
print("{IsAt(stay.At, Tag<Town>("Graz"), trip)} {IsAt(stay.At, Tag<Town>("Wien"), trip)}")
```

Case: [types/field-type-form.kz](../corpus/types/field-type-form.kz)
```kurz
data Tag<V>(V.FieldType Key)
```

Case: [types/type-uses-count.kz](../corpus/types/type-uses-count.kz)
```kurz
data Table<K, V>(string Name)

data User(string Name)
data Order(long Number, User Buyer)
data Item(string Name)

data Shop(Table<int, User> Users, Table<long, Order> Orders, Table<string, Item> Items)

// how many tables have rows with a field of the type of this row
int Holders<T>(T row) => Table.Uses.Count(t => t.V.Fields.Count(f => f.Is<T>()) > 0)

string Told<T>(T row) =>
    "{Table.Uses.Count(t => true)} tables, {Table.Uses.Count(t => t.K.Kind == TypeKind.Int || t.K.Kind == TypeKind.Long)} with a number as their key"

print(Told(1))
print("{Holders(User("Ann"))} {Holders(Item("chair"))}")
```

Case: [types/type-uses-assert.kz](../corpus/types/type-uses-assert.kz)
```kurz
data Table<K, V>(string Name)
data User(string Name)
data Order(long Number, User Buyer)
data Shop(Table<int, User> Users, Table<long, Order> Orders)

void Free<V>(V row) {
    // a row of `Order` holds a `User`
    const assert(Table.Uses.Count(t => t.V.Fields.Count(f => f.Is<V>()) > 0) == 0, "a table's rows hold a {V}")
}

Free(User("Ann"))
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

Case: [types/type-uses-form.kz](../corpus/types/type-uses-form.kz)
```kurz
data Table<K, V>(string Name)
data Shop(Table<int, string> Names)

int Tables<T>(T row) => Table.Uses.Count(t => t)

print(Tables(1))
```

Case: [types/type-fields-questions-actor.kz](../corpus/types/type-fields-questions-actor.kz)
```kurz
data KeyAttribute : Attribute

data User([Key] int Id, string Name)

// the questions are constants, so the errors of a call, which `attempt` and the calls between actors ask for, have none of theirs
string Keys<T>() {
    const assert(T.Fields.Count(f => f.Has<KeyAttribute>()) == 1, "{T} has no key")
    mut names = ""
    for f in T.Fields {
        match f.Has<KeyAttribute>() {
            true => names = "{names}{f.Name}"
            false => { }
        }

        if f.Is<string>() {
            names = "{names}+"
        }
    }

    return "{names}{T.Fields.Count(f => f.Is<int>())}"
}

actor Worker {
    pub string Ask() => Keys<User>()
}

w = spawn Worker()
print(w.Ask())
said = attempt { Keys<User>() } else {
    Crashed c => "a crash"
}
print(said)
```

Case: [types/type-fields-questions.kz](../corpus/types/type-fields-questions.kz)
```kurz
data KeyAttribute : Attribute

data User([Key] int Id, string Name, string Town)

// takes no text, so that a copy that read it for a `string` would not build
string Whole(int n) => "id {n}"

void Show<T>(T row) {
    for f in T.Fields {
        match f.Has<KeyAttribute>() {
            true => print(Whole(f.Get(row)))
            false => print("text {f.Get(row)}")
        }
    }

    print("{T.Fields.Count(f => f.Has<KeyAttribute>())} {T.Fields.Count(f => f.Is<string>())} {T.Fields.Count(f => f.Is<long>())}")
}

Show(User(7, "Ann", "Graz"))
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

Case: [types/type-fields-has-form.kz](../corpus/types/type-fields-has-form.kz)
```kurz
data KeyAttribute : Attribute
data User([Key] int Id, string Name)

void Show<T>() {
    for f in T.Fields {
        print(f.Has("Key"))
    }
}

Show<User>()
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

Case: [types/type-make-default.kz](../corpus/types/type-make-default.kz)
```kurz
data User(string Name, string Role = "guest", string City = "Vienna")

// A field that the map does not hold takes its default value, and one without a default a text of its own
T Read<T>(Map<string, string> known) => T.Make(f => known[f.Name] ?? (f.HasDefault ? f.Default : "?"))

mut written = Map<string, string>()
written["Name"] = "Ada"
written["City"] = "Graz"
print(Read<User>(written))
print(Read<User>(Map<string, string>()))
```

Case: [types/type-make-default-missing.kz](../corpus/types/type-make-default-missing.kz)
```kurz
data User(string Name, string Role = "guest")

// `Name` has no default value, so its argument has no `f.Default`
T Fresh<T>() => T.Make(f => f.Default)

print(Fresh<User>())
```

Case: [types/type-fields-default-condition.kz](../corpus/types/type-fields-default-condition.kz)
```kurz
data User(string Name, string Role = "guest")

// The condition is read from the left: `all` is not known while the program compiles, so nothing excludes the block
void Show<T>(bool all) {
    for f in T.Fields {
        if all && f.HasDefault {
            print(f.Default)
        }
    }
}

Show<User>(true)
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

Case: [types/type-fields-assigned.kz](../corpus/types/type-fields-assigned.kz)
```kurz
data Point(int X, int Y = 2)

void Rename<T>() {
    for f in T.Fields {
        f.Name = "Z"
    }
}

Rename<Point>()
```

Case: [types/type-make-kind-not-read.kz](../corpus/types/type-make-kind-not-read.kz)
```kurz
T Zero<T>() => T.Make(f => 0)

print(Zero<int>())
```

Case: [types/type-make-form.kz](../corpus/types/type-make-form.kz)
```kurz
data Point(int X, int Y)

T Zero<T>() => T.Make((int f) => 0)

print(Zero<Point>())
```

Case: [types/type-from.kz](../corpus/types/type-from.kz)
```kurz
enum Size { Small = 1, Big = 2 }
flags Access { Read, Write }

int NumberOf<T>(T value) {
    match T.Kind {
        TypeKind.Int => return value
        TypeKind.Enum => return value.Number
        else => const assert(false, "{T} has no number")
    }
}

T | Invalid Of<T>(int n) {
    match T.Kind {
        TypeKind.Int => return n
        TypeKind.Enum => return T.From(n)
        else => const assert(false, "{T} has no number")
    }
}

void Show<T>(int n) {
    match Of<T>(n) {
        T value => print(value)
        Invalid => print("no value {n}")
    }
}

print(NumberOf(Size.Big))
print(NumberOf(Access.Read | Access.Write))
Show<Size>(2)
Show<Size>(7)
Show<Access>(3)
```

Case: [types/type-from-kind-not-read.kz](../corpus/types/type-from-kind-not-read.kz)
```kurz
enum Size { Small = 1, Big = 2 }

T Of<T>(int n) => match T.Kind {
    TypeKind.String => "{n}"
    else => T.From(n) else {
        Invalid => throw "no value {n}"
    }
}

print(Of<Size>(1))
print(Of<bool>(1))
```

Case: [types/type-from-kind-unread.kz](../corpus/types/type-from-kind-unread.kz)
```kurz
enum Size { Small = 1, Big = 2 }

T | Invalid Of<T>(int n) => T.From(n)

p = Of<Size>(1) else {
    Invalid => throw "no value"
}

print(p)
```

Case: [types/type-kind-redeclared.kz](../corpus/types/type-kind-redeclared.kz)
```kurz
enum TypeKind { Data }

print(1)
```

Case: [types/type-kind-passed.kz](../corpus/types/type-kind-passed.kz)
```kurz
data Order(string Id)

string Describe<T>() => match T.Kind {
    TypeKind.Data => "Data"
    else => "other: {T.Kind}"
}

void Show<U>(U value) {
    print(Describe<U>())
}

Show(Order("a1"))
Show(3)
Show([1, 2])
```

Case: [types/type-kind-not-read-passed.kz](../corpus/types/type-kind-not-read-passed.kz)
```kurz
data Order(string Id)

void ShowKind<T>() {
    match T.Kind {
        TypeKind.Data => print("data")
    }
}

void Outer<U>() {
    ShowKind<U>()
}

Outer<Order>()
Outer<bool>()
```

Case: [types/type-kind-not-read.kz](../corpus/types/type-kind-not-read.kz)
```kurz
data Order(string Id)

void ShowKind<T>() {
    match T.Kind {
        TypeKind.Data => print("data")
    }
}

ShowKind<Order>()
ShowKind<bool>()
```

Case: [types/type-kind-if-not-read.kz](../corpus/types/type-kind-if-not-read.kz)
```kurz
data Point(int X, int Y)

void Show<T>(T value) {
    if T.Kind == TypeKind.Data {
        for f in T.Fields {
            print(f.Name)
        }
    }
}

Show(Point(1, 2))
Show(true)
```

Case: [types/type-parts.kz](../corpus/types/type-parts.kz)
```kurz
// A value of each type, made of values of the types inside of it
T Sample<T>() {
    match T.Kind {
        TypeKind.Int => return 7
        TypeKind.String => return "one"
        TypeKind.Nullable => {
            T.Inner inner = Sample<T.Inner>()
            return inner
        }
        TypeKind.List => {
            mut items = List<T.Item>()
            items.Add(Sample<T.Item>())
            items.Add(Sample<T.Item>())
            return items
        }
        TypeKind.Map => {
            mut entries = Map<T.Key, T.Value>()
            entries[Sample<T.Key>()] = Sample<T.Value>()
            return entries
        }
    }
}

print(Sample<List<Map<string, int?>>>())
print(Sample<Map<int, List<string>>>())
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

Case: [types/type-cases-kind-not-read.kz](../corpus/types/type-cases-kind-not-read.kz)
```kurz
string Names<T>() {
    mut names = ""
    for c in T.Cases {
        names = "{names}{c.Name} "
    }
    return names
}

print(Names<int?>()) // a nullable type is of a kind of its own
```

Case: [types/type-is-flags.kz](../corpus/types/type-is-flags.kz)
```kurz
enum Plan { Free, Pro, Team }
flags Rights { Read, Write, Run }

// the names of a value: one for an enum, each of its parts for a flags type
List<string> NamesOf<T>(T value) {
    mut names = List<string>()
    for v in T.Values {
        match T.IsFlags {
            true => {
                if value.Has(v.Value) {
                    names.Add(v.Name)
                }
            }
            false => {
                if value == v.Value {
                    names.Add(v.Name)
                }
            }
        }
    }

    return names
}

string Said<T>() {
    const assert(T.Kind == TypeKind.Enum, "`{T}` has no values to name")
    return T.IsFlags ? "a set of {T.Values.Count(v => true)}" : "one of {T.Values.Count(v => true)}"
}

// each arm is read in its own copies alone, so that `|` stands where a flags type is given
T Joined<T>(T a, T b) {
    match T.IsFlags {
        true => return a | b
        false => return a
    }
}

print("Plan: {NamesOf(Plan.Pro)}")
print("Rights: {NamesOf(Rights.Read | Rights.Run)}")
print(Said<Plan>())
print(Said<Rights>())
print(Joined(Rights.Read, Rights.Run))
print(Joined(1, 2))
```

Case: [types/type-values.kz](../corpus/types/type-values.kz)
```kurz
data NoteAttribute(string Text) : Attribute

enum State { Open, [DataId(Name: "in_progress")] InProgress, Closed }
flags Rights { Read, [Note("may destroy")] Write, Admin }

string TextOf<T>(T value) {
    for v in T.Values {
        if v.Value == value {
            return v.Attribute<DataIdAttribute>()?.Name ?? v.Name
        }
    }
    return "none"
}

T? Named<T>(string text) {
    for v in T.Values {
        if (v.Attribute<DataIdAttribute>()?.Name ?? v.Name) == text {
            return v.Value
        }
    }
    return null
}

void Describe<T>() {
    const assert(T.Values.Count(v => v.Has<NoteAttribute>()) > 0, "no value of {T} has a note")
    for v in T.Values {
        print("{v.Name} = {v.Number} ({v.Attribute<NoteAttribute>()?.Text ?? "no note"})")
    }
    print("{T.Values.Count(v => true)} values, {T.Values.Count(v => v.Has<NoteAttribute>())} with a note")
}

print(TextOf(State.InProgress))
print(TextOf(State.Open))
print(Named<State>("in_progress") == State.InProgress)
print(Named<State>("InProgress") == null)
Describe<Rights>()
```

Case: [types/type-values-kind-not-read.kz](../corpus/types/type-values-kind-not-read.kz)
```kurz
string Names<T>() {
    mut names = ""
    for v in T.Values {
        names = "{names}{v.Name} "
    }
    return names
}

print(Names<string>()) // no `enum` and no flags type
```

Case: [types/type-values-no-number.kz](../corpus/types/type-values-no-number.kz)
```kurz
enum Plan { Free, Pro }

int Sum<T>() {
    mut sum = 0
    for v in T.Values {
        sum += v.Number // `Plan` writes no number for its values
    }
    return sum
}

print(Sum<Plan>())
```

Case: [types/type-values-form.kz](../corpus/types/type-values-form.kz)
```kurz
enum Plan { Free, Pro }

void Show<T>() {
    for v in T.Values {
        print(v) // the value is `v.Value`
    }
}

Show<Plan>()
```

Case: [types/type-part-kind-not-read.kz](../corpus/types/type-part-kind-not-read.kz)
```kurz
int Count<T>() {
    return List<T.Item>().Count
}

print(Count<int>())
```

Case: [types/type-part-value.kz](../corpus/types/type-part-value.kz)
```kurz
void Show<T>() {
    print(T.Item) // a type, and no value
}

Show<List<int>>()
```

Case: [types/type-fields-kind-not-read.kz](../corpus/types/type-fields-kind-not-read.kz)
```kurz
void ShowFields<T>(T value) {
    for f in T.Fields {
        print(f.Name)
    }
}

ShowFields(3)
```

Case: [types/type-fields-value.kz](../corpus/types/type-fields-value.kz)
```kurz
data Order(string Id)

void Show<T>(T value) {
    for f in T.Fields {
        print(f)
    }
}

Show(Order("a1"))
```

Case: [types/type-fields-get-mismatch.kz](../corpus/types/type-fields-get-mismatch.kz)
```kurz
data Order(string Id)
data Invoice(string Id)

void Show<T>(T value, Invoice other) {
    for f in T.Fields {
        print(f.Get(other))
    }
}

Show(Order("a1"), Invoice("b2"))
```

Case: [types/method-type-parameter-kind.kz](../corpus/types/method-type-parameter-kind.kz)
```kurz
data User(string Id, int Age)

class Codec(int version) {
    pub string Kind<T>(T value) => "{version} {Name<T>()}"

    pub string Columns<T>() {
        mut line = ""
        for f in T.Fields {
            line = line == "" ? f.Name : "{line} {f.Name}"
        }

        return line
    }

    string Name<T>() => match T.Kind {
        TypeKind.Int => "number"
        else => "other"
    }
}

data Key<K>(K Value) {
    pub string Both<T>(T other) => "{Of<K>()} {Of<T>()}"

    string Of<T>() => match T.Kind {
        TypeKind.Int => "number"
        else => "other"
    }
}

data Note(int Size) {
    pub static string Named<T>(T value) => match T.Kind {
        TypeKind.String => "text"
        else => "other"
    }

    pub string Line() => "{Named("a")} of {Size}"
}

print(Codec(1).Kind(2))
print(Codec(1).Kind("a"))
print(Codec(1).Columns<User>())
print(Key("k").Both(3))
print(Note(3).Line())
```

Case: [types/type-kind-default.kz](../corpus/types/type-kind-default.kz)
```kurz
data Unit(string Name)

int Sort<T>(T x, int more = 0) {
    match T.Kind {
        TypeKind.Int => return 1 + more
        else => return 3 + more
    }
}

class Desk {
    pub int Sort<T>(T x, int more = 0) {
        match T.Kind {
            TypeKind.Int => return 1 + more
            else => return 3 + more
        }
    }
}

data Pair<A>(A Left) {
    pub string Shown(string after = "", Unit unit = Unit("!")) => match A.Kind {
        TypeKind.Int => "{Left}{after}"
        else => "{Left}{after}{unit.Name}"
    }
}

// a call that leaves an argument out takes the default of the copy it calls
print("{Sort(1)} {Sort(1, 10)}")
desk = Desk()
print("{desk.Sort("a")} {desk.Sort("a", 10)}")
print("{Pair(2).Shown()} {Pair("a").Shown()} {Pair("a").Shown("-", Unit("?"))}")
```

Case: [actors/message-type-parameter-kind.kz](../corpus/actors/message-type-parameter-kind.kz)
```kurz
// a message that asks for the kind of its type has code of its own for each type, a `send` of it and a call that waits alike
actor Desk {
    mut int noted = 0

    pub int Sort<T: Crosses>(T x, int more) {
        match T.Kind {
            TypeKind.Int => return 1 + more
            TypeKind.String => return 2 + more
            else => return 3 + more
        }
    }

    pub void Note<T: Crosses>(T x) {
        match T.Kind {
            TypeKind.String => { noted = noted + 1 }
            else => { }
        }
    }

    pub int Noted() => noted

    pub string Line<T: Crosses>(List<T> items) => Joined(items)
}

string Joined<T>(List<T> items) {
    mut text = ""
    for item in items {
        match T.Kind {
            TypeKind.Int => { text = text == "" ? "{item}" : "{text} {item}" }
            else => { text = "{text}." }
        }
    }
    return text
}

desk = spawn Desk()
print("{desk.Sort(1, 0)} {desk.Sort("a", 10)} {desk.Sort([1], 0)}")
send desk.Note("a")
send desk.Note(1)
desk.Note("b")
print(desk.Noted())
print(desk.Line([7, 7, 7]))
```

Case: [types/generic-type-table.kz](../corpus/types/generic-type-table.kz)

Case: [types/generic-type-method-reads-fields.kz](../corpus/types/generic-type-method-reads-fields.kz)
```kurz
data User(string Id, int Age)

int Width<T>(T row) {
    mut width = 0
    for f in T.Fields {
        width = width + "{f.Get(row)}".Bytes.Count
    }

    return width
}

data Table<K, T>(string Name) {
    pub int Put(K key, T row) => "{key}".Bytes.Count + Width<T>(row)

    pub int Fields() {
        mut n = 0
        for f in T.Fields {
            n = n + 1
        }

        return n
    }
}

users = Table<string, User>("users")
print(users.Put("a", User("a", 41)))
print(users.Fields())
```

Case: [types/generic-reader-attempt.kz](../corpus/types/generic-reader-attempt.kz)
```kurz
// a function that reads its type runs in its copies alone, so what an `attempt` can throw is read from the lambdas of the copies, and
// those of its text, where `f` stands for no field and `T` for no type, run nowhere
data Pair(int A, string B)

void Each(() => void run) => run()

int Show<T>(T x) {
    mut n = 0
    for f in T.Fields {
        Each(() => print(f.Get(x)))
        n = n + 1
    }
    return n
}

// one that hands its type to a function that reads it is such a function too
int Pass<T>(T x) {
    Each(() => {
        print(Count<T>())
        print(x)
    })
    return Count<T>()
}

int Count<T>() {
    mut n = 0
    for f in T.Fields {
        n = n + 1
    }
    return n
}

shown = attempt { Show(Pair(4, "b")) } else {
    Crashed => 0
}
print(shown)
passed = attempt { Pass(Pair(4, "b")) } else {
    Crashed => 0
}
print(passed)
```

Case: [types/type-kind-flags-order.kz](../corpus/types/type-kind-flags-order.kz)
```kurz
flags Access { Read, Write }

bool Before<T>(T a, T b) => match T.Kind {
    TypeKind.Enum => a < b
    else => false
}

print(Before(Access.Read, Access.Write))
```

Case: [types/kind-with-equality.kz](../corpus/types/kind-with-equality.kz)
```kurz
data Pair<T>(T A, int B)

// a function that reads its type is judged in each copy, so `==` asks what the type it stands for compares
string Seen<T>(List<T> xs, T x) {
    found = "{xs.Contains(x)} {xs.IndexOf(x) ?? -1}"
    return match T.Kind {
        TypeKind.Bool => "a bool"
        else => found
    }
}

print(Seen([1, 2], 2))
print(Seen(["a"], "b"))
print(Seen([Pair(1, 2)], Pair(1, 2)))

int Weigh<J>(J v) => match J.Kind {
    TypeKind.Int => 3
    else => 0
}

// and a body of a parallel view takes what crosses there
int All<T>(T item, List<T> xs) => match T.Kind {
    TypeKind.Int => from x in xs.Parallel() sum Weigh(item)
    else => 0
}

print("{All(5, [5, 6])} {All("a", ["b"])}")

bool Same<T: Key>(T a, T b) => match T.Kind {
    TypeKind.String => a == b
    else => false
}

print(Same("k", "k"))
```

### T34 (decided, §4) A cycle of generic calls whose type argument grows

A generic function becomes one copy of its code for each list of type arguments it is called with
(§4). A call in a generic function's body whose type argument holds a type parameter of that
function inside a list, as `[x]`, a `List<T>` for `T`, makes a copy for a larger type than the copy
it stands in. Where such a call lies on a cycle of calls among generic
functions, directly or through others, so that the type argument comes back to the type parameter
it grew from, each copy makes a larger one without end, and the call is the compile error
`growing-type-argument`, whatever values end the cycle while the program runs. A call that passes a
type parameter unchanged, swaps two of them, or gives one to a function that takes it back out of
a list, `Up<U>(List<U> ys)` called with `[x]` for `U = T`, makes no larger copy. The cycle is
refused where it is written, whether or not a call reaches it. A generic function that reads its
type (T33) keeps its check in the copies, but for the calls this paragraph reads on its text: an
arm of a `match` on `T.Kind` can end its chain, and a chain of more than 64 copies stays
`not supported`. Of its calls, those in a loop over `T.Fields` are read for such a cycle on its
text, and a cycle that grows there is refused at that call. The chain of copies stops at that
call, so that it does not reach that bound, and the copies a call made before it report every
other error of the function's body in the same build; a function that no call reaches has no copy,
so the refusals of its cycle are the only errors it reports, as T33 reads such a function. A call
in an arm of a `match` on `T.Kind` takes no part where no loop over `T.Fields` is opened between the
call and the nearest such arm around it, in an arm inside such a loop as in one outside it, since
each copy takes the one arm of its kind; a call in a loop opened inside the nearest such arm is the
case of the assumed reading below. A type argument of a call in a loop over `T.Fields` that is the
field's type takes no part either. One that holds the
field's type beside a type parameter of the calling function inside a form of a type, as
`Map<f.Type, T>` for `T`, grows by that parameter, and the call is refused at its line: the walk
types `f.Type` on the text as a type of its own, which is no type parameter of the function. A
cycle that grows in such an arm, at a call with no such loop between it and the nearest such arm
around it, or that leaves the loop through a call outside it, shows only at that bound. *(assumed,
§4: the id; a type argument grows where it holds a type parameter of the calling function inside
any other form of a type, a map, a `data` type and a function type among them, and not where it is
a case of a union, which holds each case once, so that a `T | string` for `T` makes no larger copy;
a type argument that holds the field's type inside a form of a type with no type parameter of the
calling function, `List<f.Type>` and `Pair<f.Type, int>`, takes no part, as the field's type
itself; one that holds the field's type and a type parameter of the calling function grows by that
parameter wherever the form holds it, `List<Pair<f.Type, T>>` and `Pair<f.Type, List<T>>` among
them, and the error names it as the call gives it, written or inferred, with the field's type as
the loop's variable writes it, `List<Pair<f.Type, T>>` for `Deep([Pair(f.Get(x), x)], n - 1)`; a
type argument inferred from `f.Get(value)`, a value of the field's type, holds that type as a
written one does, `Pair(f.Get(x), x)` as `Pair<f.Type, T>`; the field's type stands on the text
where a type must meet a condition, as a map's key, and each copy checks the field's real type
with the error that the condition's own rule gives (T33), `type-mismatch` for a map's key whose
type takes no `==` (M9); the field's type alone takes no part since on the text it is a type of its
own, no type parameter of the function, and each copy reads the field's real type: the walk does
not refuse such a call, and each copy checks it as any call, `Deep(f.Get(x), n - 1)` for a `Point`
being `kind-not-read` at the outer call, where the copy `Deep<int>` walks the fields of an `int`;
an inference on the text where the field's type meets another type reports no error there, and
each copy infers the call with the field's real type and reports as any call of its body does, at
the call's own line, unlike an error reported at the call, which shows at the outer call of its
chain (T33): `Choose(f.Get(x), "s")` for `A Choose<A>(A a, A b)` is `type-mismatch` (T1) where the
field is an `int`, the literal taking the type the field fixes (T27); the walk reads no type
argument where such an inference gives none on the text, which is where the field's type, a type
of its own there, meets another type that is no literal in the positions of one type parameter
(T27), as `T` does in `Choose(f.Get(x), x)`, so that the call takes no part, and neither does a
call whose argument holds it, `Deep(Pair(Choose(f.Get(x), x), x), n - 1)` among them; each copy
infers such a call, `Deep(Choose(f.Get(x), x), n - 1)` and `Deep([Choose(f.Get(x), x)], n - 1)`
for a `Point` being `cannot-infer` (T27), where the field's `int` meets `Point`, no literal; and a
function no call reaches is not refused for a cycle there where it holds such a call, as one that
holds `Deep([Choose(f.Get(x), x)], n - 1)`, the walk not telling from the text whether such a call
lies on a growing cycle, which narrows the rule that a growing cycle is
refused whether or not a call reaches it (§4); a call in a loop over `T.Fields` opened inside the
nearest arm of a `match` on `T.Kind` around it is read as a call of that loop;
every call of the cycle where a type argument grows is
refused, each one time, a written type argument as an inferred one, a call in a lambda of the body
as one of the body)*

Case: [types/generic-growing-cycle.kz](../corpus/types/generic-growing-cycle.kz)
```kurz
void Deep<T>(T x, int n) {
    if n > 0 {
        Deep([x], n - 1)
    }
}

Deep(1, 3)
print("done")
```

Case: [types/generic-growing-cycle-through.kz](../corpus/types/generic-growing-cycle-through.kz)
```kurz
void Ping<T>(T x, int n) {
    if n > 0 {
        Pong([x], n - 1)
    }
}

void Pong<U>(U y, int n) {
    Ping(y, n)
}

Ping(1, 3)
print("done")
```

Case: [types/method-type-parameter-growing.kz](../corpus/types/method-type-parameter-growing.kz)
```kurz
class Box(int n) {
    pub int Deep<T>(T value, int more) => more == 0 ? n : Deep([value], more - 1)
}

print(Box(1).Deep("a", 3))
```

Case: [types/generic-type-method-growing.kz](../corpus/types/generic-type-method-growing.kz)
```kurz
data Box<T>(T Item) {
    pub int Deep(int n) => n == 0 ? 0 : Box([Item]).Deep(n - 1)
}

print(Box(1).Deep(3))
```

Case: [types/generic-growing-no-cycle.kz](../corpus/types/generic-growing-no-cycle.kz)
```kurz
void Same<T>(T x, int n) {
    if n > 0 {
        Same(x, n - 1)
    }
}

void Swap<A, B>(A a, B b, int n) {
    if n > 0 {
        Swap(b, a, n - 1)
    }
}

void Widen<T>(T x, int n) {
    if n > 0 {
        T | string y = x
        Widen(y, n - 1)
    }
}

void Down<T>(T x, int n) {
    if n > 0 {
        Up([x], n - 1)
    }
}

void Up<U>(List<U> ys, int n) {
    Down(ys[0], n)
}

List<T> Wrap<T>(T x) => [x]

Same(1, 3)
Swap(1, "a", 3)
Widen(1, 3)
Down(1, 3)
print(Wrap(Wrap(1)).Count)
print("done")
```

Case: [types/generic-growing-cycle-fields.kz](../corpus/types/generic-growing-cycle-fields.kz)
```kurz
data Box<T>(T A)

// `Deep` reads its type, and the call in its loop over `T.Fields` is read on its text: the chain of copies stops at it, after `Deep<Box<int>>`
void Deep<T>(T x, int n) {
    for f in T.Fields {
        if n > 0 {
            Deep(Box(x), n - 1)
        }
    }
}

Deep(Box(1), 3)
print("done")
```

Case: [types/generic-growing-cycle-fields-arm.kz](../corpus/types/generic-growing-cycle-fields-arm.kz)
```kurz
data Box(int A)

// a call in an arm of a `match` on `T.Kind` takes no part in the walk inside a loop over `T.Fields` too: no copy takes the `TypeKind.List` arm
void Deep<T>(T x, int n) {
    for f in T.Fields {
        match T.Kind {
            TypeKind.List => Deep([x], n - 1)
            else => print(n)
        }
    }
}

Deep(Box(1), 3)
print("done")
```

Case: [types/generic-growing-cycle-fields-type.kz](../corpus/types/generic-growing-cycle-fields-type.kz)
```kurz
data Point(int X, int Y)
data Shape(string Name, Point Corner)

// `Show` calls itself in its loop over `T.Fields` with the field's type, which takes no part in a cycle that grows
string Show<T>(T value) {
    match T.Kind {
        TypeKind.Data => {
            mut text = ""
            for f in T.Fields {
                f.Type part = f.Get(value)
                shown = Show<f.Type>(part)
                text = "{text}{f.Name}=({shown});"
            }
            return text
        }
        else => return "{value}"
    }
}

print(Show(Shape("box", Point(1, 2))))
```

Case: [types/generic-growing-cycle-fields-beside.kz](../corpus/types/generic-growing-cycle-fields-beside.kz)
```kurz
data Point(int X, int Y)
data Pair<A, B>(A First, B Second)

// `Deep` gives `Pair<f.Type, T>` for `T` in its loop over `T.Fields`: the field's type is a type of its own on the text, and the `T` beside it grows
void Deep<T>(T x, int n) {
    for f in T.Fields {
        if n > 0 {
            Deep(Pair<f.Type, T>(f.Get(x), x), n - 1)
        }
    }
}

Deep(Point(1, 2), 3)
print("done")
```

Case: [types/generic-growing-cycle-fields-inferred.kz](../corpus/types/generic-growing-cycle-fields-inferred.kz)
```kurz
data Point(int X, int Y)
data Pair<A, B>(A First, B Second)

// `Deep` gives `Pair(f.Get(x), x)` for `T` in its loop over `T.Fields`: the type arguments of `Pair` are inferred, `f.Get(x)` is of the field's type, and the `T` beside it grows
void Deep<T>(T x, int n) {
    for f in T.Fields {
        if n > 0 {
            Deep(Pair(f.Get(x), x), n - 1)
        }
    }
}

Deep(Point(1, 2), 3)
print("done")
```

### T35 (decided, §4) A type parameter that holds a constant

A type parameter can hold a constant, as Rust's `const` parameter does: `const`, the constant's type and the parameter's name, `T | JsonError | Invalid Parse<T, const JsonKeys K = JsonKeys.AsWritten>(string text)` (§12
gives `K` its default). A call writes the constant among its type arguments, `Json.Parse<Order, JsonKeys.SnakeCase>(text)`; each constant makes a copy of the function of its own (T19), and the function's code reads the
parameter as a value known while the program compiles (§4). *(assumed, §4: such a parameter may have a default, `const Mode M = Mode.Plain`, which a call that leaves it out takes; the types it holds are the integer types,
`bool`, `char` and an `enum`)* A default is a constant expression, as a parameter's default value is (F12), of one operand: a literal with its `-`, an `enum`'s value, or an expression in brackets, `const int N = (1 + 2)`,
as Rust takes `{ 1 + 2 }` there, and `const int N = 1 + 2` is `syntax`; it is checked against the parameter's type as a parameter's default value is (F12), so `const byte N = 300` is `constant-overflow` (T6), `const Mode M
= Color.Red` is `type-mismatch` (T1) and `const int N = (F())` is `default-not-constant` (F12); the name of an earlier parameter there is `unknown-name` (V10); a type outside the list, a type parameter that holds a type
among them, `<T, const T N>`, is `syntax` *(assumed, §4, with the build: the function is still read, with the constant of no type, so that its body's own errors are reported while the constant's uses and the type argument a
call gives it report nothing more, the `syntax` being the one error of its cause, and the type argument is not read at all, so that its own errors, `unknown-name` among them, are not reported either, `Name<Missing>()`; and
a call's count of type arguments (T19) and its arguments are read as for any call, so that a call that writes none, `Name()`, takes the constant's default, and with none is `cannot-infer` (T27), E1)* *(assumed, §4, with the
build: the name of an earlier constant parameter as the type, `const Mode M, const M N`, is `unknown-name`, as `M value` is (below), and no type outside the list)*; a call that writes at least one type argument but fewer
than the parameters without a default, or more than all of them, is T19's count, `syntax`, which names each count the call may write, while a call that writes none infers them or takes their defaults, and is `cannot-infer`
(T27) where it can do neither, as C# reports CS0411 where it can infer none (§4). The parameter's name as the type of a declaration, `M value`, is `unknown-name` (V10), and among type arguments where a type stands it is a
constant, `type-mismatch` (T1) as a literal and an `enum`'s value are there, inside a declaration's type too, `List<M> values`, where it stands among type arguments; a constant passed on to a parameter of a wider integer
type widens as a value of its type does (T8) (§4, with C#'s widening). *(assumed, §4: `const` is that word before the type of a type parameter, as it is before `assert(` (T37) and among the words of an
`asm`, and a name elsewhere (L18); a type parameter with a default comes after every one without, and one without after one with is `syntax`; the parameter's name stands as a value of its type; a value of a type that does
not widen to the constant's (T8), or a type, where the constant stands is `type-mismatch` (T1); no argument's type carries a constant, so a constant is never inferred, and a call that writes no type arguments infers each
parameter that holds a type and takes each constant's default, `F("a")` for `void F<T, const int N = 4>(T x)`, and a constant with none is `cannot-infer` (T27); a function with such a parameter is checked in each copy a
call makes, as one that reads its type is (T33))* *(proposed: its name after `mut` at a call is `mut-required` (M7), as a name a use declares is (J17))* *(proposed: its name before a `*` is a value where a statement starts
too, so `N * N` is a product there, while any other name that starts with a capital starts the declaration of a pointer, `Node* p = x` (R10); with a second name and `=` after the star it is read as such a declaration, whose
type is the constant's name and an error)* A variable, a parameter, a loop's variable, a binding of a `match` arm or a lambda's parameter named like that type parameter in the function is `redeclared`, as for any type
parameter: a parameter of the function from its text in every case (§4), and each other in each copy a call makes, so not at all where no call reaches the function (V9, T33; §4); `M = Mode.Loud` with that name is such a
declaration (V8, V9). The type parameter itself takes no name of a variable at the outermost level of the top-level code, whether or not a call makes a copy (F16).

A constant of an integer type, `bool` or `char` is a bare literal among a call's type arguments where `(` follows the list, `Buffer<64>()`, as Rust
reads `f::<64>()`; `f(a < 64, c > (d))` is then the call `a<64, c>(d)`, and two comparisons take parentheses, `f((a < 64), c > (d))` (§4).
*(assumed, §4: an integer takes its `-`, `Count<-1>()`, as Rust takes `f::<-1>()`; the literal is checked against the parameter's type as an
argument is, so one that does not fit an integer type is `constant-overflow` (T6) and one of another type `type-mismatch` (T1); a list that holds a
literal is kept before `(` alone, so `List<64>.FromRaw(p, 0)` is `syntax`)* An integer literal of every form, with its suffix and its base, starts
the list, `f(a < 64L, c > (d))`, and so do `true`, `false` and a `char` literal, while a `double`, a string, a literal with a unit and `null` keep
the comparisons, since no such parameter holds one (§4).

*(proposed, issue K938)* The name of such a parameter is no place: after `mut` at a call, `Add(mut N)`, it is `mut-required`, as
an immutable variable is (M7).

*(assumed, §4, issue 75)* A method with type parameters of its own (T19), of a class, of a `data` type and of an actor, `static` or not, takes such a
parameter as a function does, `buffer.At<4>()`, and is checked in each copy a call makes; a trace and an error name that copy, `Buffer.At<4>`.
Case: [types/const-parameter.kz](../corpus/types/const-parameter.kz)
```kurz
enum Mode { Plain, Loud }

void Say<const Mode M>(string text) {
    match M {
        Mode.Plain => print(text)
        Mode.Loud => print("{text}!")
    }
}

void Twice<T, const Mode M = Mode.Plain>(T value) {
    Say<M>("{value}")
    Say<M>("{value}")
}

void Shout<const Mode M>(string text) {
    Say<M>(text)
}

void Report<const Mode M>() {
    f = () => M
    print("{M} {f()}")
    Shout<M>("c")
}

Say<Mode.Loud>("a")
Twice(1)
Twice<string, Mode.Loud>("b")
Report<Mode.Loud>()
```

Case: [types/const-parameter-of-a-method.kz](../corpus/types/const-parameter-of-a-method.kz)
```kurz
enum Case { Plain, Upper, Lower }
data User(int UserId, string Name)

class Json {
    pub static string Keys<T, const Case K = Case.Plain>(T row) {
        mut text = ""
        for f in T.Fields {
            match K {
                Case.Plain => text = "{text}{f.Name};"
                Case.Upper => text = "{text}{f.Name.ToUpperAscii()};"
                Case.Lower => text = "{text}{f.Name.ToLowerAscii()};"
            }
        }

        return text
    }
}

class Counter(mut int n) {
    pub int Add<const int N>() {
        n += N
        return n
    }

    pub int Twice<const int N>() => Add<N>() + this.Add<N>()

    pub List<T> Many<T, const int N>(T item) {
        mut made = List<T>()
        for i in 0..<N {
            made.Add(item)
        }

        return made
    }
}

class Loud(int k) : Counter {
    pub int Louder() => Add<5>() + k
}

data Vec(int X, int Y) {
    pub Vec Turned<const bool Left>() => Left ? Vec(Y, X) : Vec(X, Y)
    pub static Vec Of<const int N, const char C>() => Vec(N, "{C}".Bytes.Count)
}

ann = User(1, "ann")
print(Json.Keys(ann))
print(Json.Keys<User, Case.Upper>(ann))
print(Json.Keys<User, Case.Lower>(ann))
c = Counter(1)
print(c.Add<4>())
print(c.Twice<10>())
print(c.Many<string, 3>("x"))
print(Loud(1, 2).Louder())
print(Vec(6, 2).Turned<true>())
print(Vec.Of<3, 'é'>())
```

Case: [types/const-parameter-of-a-message.kz](../corpus/types/const-parameter-of-a-message.kz)
```kurz
actor Store(mut int n) {
    pub int Grow<const int N>() {
        n += N
        return n
    }

    int Times<const int N>() => n * N
    pub int Both() => Times<3>() + Times<4>()
}

s = spawn Store(1)
print(s.Grow<4>())
print(s.Both())
```

Case: [types/const-parameter-char-copies.kz](../corpus/types/const-parameter-char-copies.kz)
```kurz
// each constant makes a copy of its own, for the characters a name in the build cannot hold as they are too, and so does its lambda
void Show<const char C>(int n) {
    quote = C == '"'
    mark = C == '\''
    zero = C == '\0'
    f = () => "{n} {quote} {mark} {zero}"
    print(f())
}

Show<'"'>(1)
Show<'\''>(2)
Show<'\0'>(3)
Show<'\\'>(4)
Show<'/'>(5)
```


Case: [types/const-parameter-mismatch.kz](../corpus/types/const-parameter-mismatch.kz)
```kurz
enum Mode { Plain, Loud }
enum Color { Red }

void Say<const Mode M>(string text) {
    print("{M} {text}")
}

Say<Color.Red>("a")
```

Case: [types/const-parameter-default-order.kz](../corpus/types/const-parameter-default-order.kz)
```kurz
enum Mode { Plain, Loud }

void Late<const Mode M = Mode.Plain,
    T>(T value) {
    print("{M} {value}")
}

Late<Mode.Loud, int>(1)
```

Case: [types/const-parameter-name-as-type-argument.kz](../corpus/types/const-parameter-name-as-type-argument.kz)
```kurz
enum Mode { Plain, Loud }

void Other<T>() {
}

void Outer<const Mode M>() {
    Other<M>()
}

Outer<Mode.Plain>()
```

Case: [types/const-parameter-other-type.kz](../corpus/types/const-parameter-other-type.kz)
```kurz
void Name<const string S>() {
    print(S)
}

print(1)
```

Case: [types/const-parameter-as-type.kz](../corpus/types/const-parameter-as-type.kz)
```kurz
enum Mode { Plain, Loud }

void Keep<const Mode M>(M value) {
    print(value)
}

Keep<Mode.Plain>(Mode.Plain)
```

Case: [types/const-parameter-redeclared.kz](../corpus/types/const-parameter-redeclared.kz)
```kurz
enum Mode { Plain, Loud }

void Say<const Mode M>(string text) {
    M = Mode.Loud
    print("{text} {M}")
}

Say<Mode.Plain>("a")
```

Case: [types/const-parameter-twice.kz](../corpus/types/const-parameter-twice.kz)
```kurz
// `{N}` would have two values
void Say<const int N, const int N>(string text) {
    print("{text} {N}")
}

Say<1, 2>("a")
```

Case: [types/const-parameter-not-inferred.kz](../corpus/types/const-parameter-not-inferred.kz)
```kurz
enum Mode { Plain, Loud }

void Say<const Mode M>(string text) {
    print("{M} {text}")
}

Say("a")
```

Case: [types/const-parameter-literal.kz](../corpus/types/const-parameter-literal.kz)
```kurz
int Scaled<const int N>(int x) => x * N
bool Flag<const bool B>() => B
char Mark<const char C>() => C

void Show<const int N = 4>() {
    print("{N}")
}

void Pass<const int L>() {
    Show<L>()
}

print(Scaled<64>(2))
print(Flag<true>())
print(Mark<'x'>())
Show()
Show<-3>()
Pass<7>()
```

Case: [types/const-parameter-widening.kz](../corpus/types/const-parameter-widening.kz)

Case: [types/const-parameter-narrowing.kz](../corpus/types/const-parameter-narrowing.kz)

Case: [types/const-parameter-in-declaration-type.kz](../corpus/types/const-parameter-in-declaration-type.kz)
```kurz
enum Mode { Plain, Loud }

void Keep<const Mode M>(List<M> values) {
    print(values)
}

Keep<Mode.Plain>([Mode.Plain])
```

Case: [types/const-parameter-literal-mismatch.kz](../corpus/types/const-parameter-literal-mismatch.kz)
```kurz
int Size<const int N>() => N
print(Size<true>())
```

Case: [types/const-parameter-comparisons.kz](../corpus/types/const-parameter-comparisons.kz)
```kurz
bool Both(bool x, bool y) => x && y

a = 1
c = 5
d = 3
print(Both((a < 64), c > (d)))
```

Case: [types/const-parameter-product.kz](../corpus/types/const-parameter-product.kz)
```kurz
int Area<const int N>(bool square) => match square {
    true => N * N
    false => N
}

int Sum<const int N, const int M>(List<int> items) {
    mut total = 0
    for n in items {
        part = match n > 1 {
            true => N * M
            false => n
        }
        total = total + part
    }

    return total
}

print(Area<3>(true))
print(Area<3>(false))
print(Sum<2, 3>([1, 2, 3]))
```

Case: [types/const-parameter-as-mut.kz](../corpus/types/const-parameter-as-mut.kz)
```kurz
void Add(mut int x) {
    x = x + 1
}

void Count<const int N>() {
    Add(mut N)
}

Count<1>()
```

Case: [types/const-parameter-quote.kz](../corpus/types/const-parameter-quote.kz)
```kurz
void Show<const char C>() {
    show = () => {
        print(C)
    }
    show()
}

void IsBreak<const char C>() {
    print(C == '\n')
}

// each constant has a copy of its own, a quote and a control character too
Show<'"'>()
Show<'\''>()
Show<'\\'>()
IsBreak<'\n'>()
Show<'a'>()
```

Case: [types/constant-limits.kz](../corpus/types/constant-limits.kz)

### T37 (decided, §4) `const assert`

Generic code stops the build on a fault it finds in a type it reads with `const assert(condition, text)`: a condition over values known while the program compiles, a
copy's reading of its type (T33) and its constant type arguments (T35) among them, checked in each copy. Where it is false, the build stops at the call that made the
copy, with the text of the code that holds it: `const assert(T.Kind == TypeKind.Data, "{T} is no data type")` stops `Need(1)` with `int is no data type` at that call,
as Rust's `const { assert!(condition, "text") }` stops a build in a copy of generic code. Any generic code can use it (§4). A variable or a parameter in its condition
or in a hole of its text, whose value is not known while the program compiles, is `const-assert-failed`, as a false condition is (§4). *(assumed, §4: the one id
for what the evaluation of a `const assert` refuses, a condition that is not a `bool` and a text that is not a string literal keeping
their own ids (below); the spelling `const assert(condition, text)`, a statement; the text interpolates values known while the program compiles as a string literal
interpolates values, a type giving its name and an `enum` value its name; the compiler evaluates literals, constants, operators, a copy's reading of its type, its
constant type arguments, the standard library's functions on strings, and a function of the program or of a package whose body uses nothing else besides its own
variables, loops and branches, while a call that has no result while the program compiles is `const-assert-failed`, naming that call; an evaluation that has not ended
after a fixed count of steps is the same error)* *(assumed, §4: `const` followed by the name `assert` and `(` at the start of a statement starts it, unless a
function's body follows (below), and both are names everywhere else (L18); a line break may stand inside its parentheses, as inside a call's; the statement stands
where any statement stands, and outside a generic function it is checked once where it stands, the build stopping at the statement where it is false; a generic
function that holds one is checked in each copy a call makes, as one that reads its type is (T33); its condition is a `bool` (C3); the text is a string literal, and a
text of another kind is `syntax`; a hole that names a type parameter gives the name of the type the copy binds, and any other hole the text of its value (A2, A4); a
variable or a parameter in the condition or in a hole is that error at its name; what a `const assert` names counts as read, so that a variable read there alone is no
`unused-variable` (V5); the error names the copy the call made and the function that holds the `const assert`, as `kind-not-read` does)*. Where a copy is made inside
another copy, the call the build stops at is the one that made the outermost copy, and the error names that copy (§4). Where the `)` that closes the `(` after `const
assert` is followed by `=>` or `{`, the shape of a function's body, the line declares a function named `assert` whose type is named `const`, as before the statement
existed (L18); an `=>` inside the parentheses decides nothing (§4). *(assumed, §4: read as the token after the `)` on its line, which L2 makes the line's end, so that
an `=>` or a `{` on the next line decides nothing either, and such a line is a `const assert` and its `syntax`)* *(assumed, §4: no path goes on after a `const assert`
that is false, so that a function whose last arm holds one has no `missing-return` beside it (F3))* What no path of a copy reaches because of one is not checked, so
that the copy has no error of a type its author refused and makes no copy of what is called there; an error that stands before it stays, and in a function that is not
generic the code behind it is checked as behind a `return` (§4).

*(assumed, §4, issue 67, with the build of the evaluation: a function that a `const assert` calls runs while the program compiles, and
what the run comes to counts, not what the body holds: one that prints on a way the run does not take gives its value. A run works with
whole numbers of every width, `bool`, `char`, `string`, the values of an `enum`, the sets of a `flags` type, `null` and lists of these. It runs the functions at the top
of a file, those of a folder of the project (F10) and the `static` ones of a class, a generic one as the copy of its types (T19, T33); their declarations,
assignments, conditions, loops, `match`es and interpolations; the functions of chapter 15 on strings but those that take a pattern or a
format; and the methods of a list that add, remove, reverse and find items. What else it meets in a body, a `double`, a `decimal`, a time and a
read of the clock, a value of a `data` type, a map, a `static` field or a call with more than one case, as
those on a file are, among it, the build says `not supported` to. `const-assert-failed` is a call that prints or asks for the program's
arguments, a `raw` block (R7), in which a body calls C and reads state (R16, R13), and the error names it, its function and its line; a run that ends with an error that would end the program (E2), or with a value thrown, whose error names it; one of
more than 1,000,000 steps, a statement, a round of a loop and a call being one step each, 16 bytes of a text and 16 items of a list that are
read one more, and 16 bytes of a text and an item of a list that are made one more; and one with more than 128 calls inside one another.
Each condition and each hole is a run of its own. The error stands where that of a false condition does, in a copy at the call that made the
outermost one. The condition behind a case (O12) and that of `Count` over the fields, the cases and the uses of a type (T33) run functions in
the same way)*

Case: [types/const-assert-function.kz](../corpus/types/const-assert-function.kz)
```kurz
// a `const assert` calls functions of the program: what they make of texts, lists and loops is known while the program compiles
data User(int Id, string UserName, string Mail)

string Plain(string name) {
    mut plain = ""
    for c in name.ToLowerAscii().Chars {
        if c != '_' {
            plain = "{plain}{c}"
        }
    }

    return plain
}

int Longest(List<string> words) {
    mut longest = 0
    for w in words {
        if w.Bytes.Count > longest {
            longest = w.Bytes.Count
        }
    }

    return longest
}

bool IsDigit(char c) => c >= '0' && c <= '9' || c >= 'a' && c <= 'f'
// a name like `x1f`: an `x` and two digits
bool IsCode(string name) => name.Bytes.Count == 3 && name.StartsWith('x') && IsDigit(name.Chars[1]) && IsDigit(name.Chars[2])

void Named<T>(T row, string name) {
    const assert(T.Fields.Count(f => Plain(f.Name) == "username") == 1, "`{T}` has no user name")
    for f in T.Fields {
        const assert(f.Name.Bytes.Count <= Longest(["Id", "UserName"]), "`{f.Name}` is longer than {Longest(["Id", "UserName"])} bytes")
    }

    print(name)
}

const assert(Longest(["a", "abcde", "abc"]) == 5, "the longest of them has {Longest(["a", "abcde", "abc"])} bytes")
const assert(IsCode("x1f") && !IsCode("aacute") && !IsCode("x1g"), "a name that is no code")
print("{Longest(["a", "abcde"])} {Plain("A_b_C").Bytes.Count}")
Named(User(1, "a", "b"), "aacute x1f")
```

Case: [types/const-assert-function-copy.kz](../corpus/types/const-assert-function-copy.kz)
```kurz
// two fields that one key names stop the build at the call that gives the type, with what the functions make of their names
data User(int Id, string UserId, string Name)
data Twice(int UserId, string User_Id)

string Plain(string name) {
    mut plain = ""
    for c in name.ToLowerAscii().Chars {
        if c != '_' {
            plain = "{plain}{c}"
        }
    }

    return plain
}

string Keys<T>(T row) {
    mut keys = ""
    for f in T.Fields {
        const assert(T.Fields.Count(g => Plain(g.Name) == Plain(f.Name)) == 1, "two fields of `{T}` have the key `{Plain(f.Name)}`")
        keys = "{keys}{Plain(f.Name)} "
    }

    return keys
}

print(Keys(User(1, "a", "b")))
print("a type with one key for two fields:")
print(Keys(Twice(1, "a")))
```

Case: [types/const-assert-function-prints.kz](../corpus/types/const-assert-function-prints.kz)
```kurz
// what a function does counts where the run of it comes there: `Half(6)` prints nothing, and `Half(7)` would print
int Half(int n) {
    if n % 2 == 1 {
        print("{n} has no half")
        return n / 2
    }

    return n / 2
}

const assert(Half(6) == 3, "half of 6 is {Half(6)}")
print(Half(7))

const assert(Half(7) == 3, "half of 7 is 3")
```

Case: [types/const-assert-function-ends.kz](../corpus/types/const-assert-function-ends.kz)
```kurz
// an error that would end the program ends the build, at the `const assert`
int Last(List<int> of, int count) {
    mut sum = 0
    for i in 1..count {
        sum += of[of.Count - i]
    }

    return sum
}

const assert(Last([1, 2, 3], 2) == 5, "the sum is {Last([1, 2, 3], 2)}")
const assert(Last([1, 2, 3], 4) == 6, "there are three")
print(Last([1, 2, 3], 3))
```

Case: [types/const-assert-function-steps.kz](../corpus/types/const-assert-function-steps.kz)
```kurz
// the steps of the sequence from `n` to 1, and a loop that never comes there: the build stops after a count of steps
int Steps(int from) {
    mut n = from
    mut steps = 0
    while n != 1 {
        n = n % 2 == 0 ? n / 2 : 3 * n + 1
        steps += 1
    }

    return steps
}

const assert(Steps(27) == 111, "27 takes {Steps(27)} steps")
print(Steps(27))

// from 0 on it stays at 0
const assert(Steps(0) == 0, "0 takes no step")
```

Case: [types/const-assert-stops-copy.kz](../corpus/types/const-assert-stops-copy.kz)
```kurz
data Point(int X, int Y)

string Kinds<T>(T value) {
    mut names = ""
    for f in T.Fields {
        names = "{names}{f.Name} "
    }
    return names
}

// what stands behind the `const assert` is no error of the copy it refuses: the fields of an `int`, and a second `const assert`
string Names<T>(T value, string before) {
    const assert(T.Kind == TypeKind.Data, "{T} is no data type")
    mut names = before
    for f in T.Fields {
        names = "{names}{f.Name} "
    }

    const assert(T.Kind == TypeKind.Data, "{T} has no names")
    return "{names}{Kinds(value)}"
}

print(Names(Point(1, 2), "a point: "))
print(Names(1, "a number: "))
```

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

Case: [types/type-uses-assert.kz](../corpus/types/type-uses-assert.kz)

Case: [types/type-fields-count-assert.kz](../corpus/types/type-fields-count-assert.kz)
```kurz
data KeyAttribute : Attribute

data User([Key] int Id, string Name)
data Note([Key] int Id, [Key] string Text)

string KeyName<T>() {
    const assert(T.Fields.Count(f => f.Has<KeyAttribute>()) == 1, "{T} has {T.Fields.Count(f => f.Has<KeyAttribute>())} keys, and a row has one")
    for f in T.Fields {
        if f.Has<KeyAttribute>() { return f.Name }
    }
    return ""
}
print(KeyName<User>())
print(KeyName<Note>())
```

Case: [types/const-assert.kz](../corpus/types/const-assert.kz)
```kurz
enum Mode { Plain, Loud }
data Point(int X, int Y)

void Names<T>(T value) {
    const assert(T.Kind == TypeKind.Data, "{T} is no data type")
    for f in T.Fields {
        const assert(f.Name != "Id", "{T} has a field {f.Name}")
        print(f.Name)
    }
}

void Say<const Mode M>(string text) {
    const assert(M == Mode.Plain, "{M} is not plain")
    print(text)
}

const assert(1 + 1 == 2, "one and one")
Names(Point(1, 2))
Say<Mode.Plain>("a")
```

Case: [types/const-assert-failed.kz](../corpus/types/const-assert-failed.kz)
```kurz
data Point(int X, int Y)

void Need<T>(T value) {
    const assert(T.Kind == TypeKind.Data, "{T} is no data type")
}

Need(Point(1, 2))
Need(1)
```

Case: [types/const-parameter-of-a-method-assert.kz](../corpus/types/const-parameter-of-a-method-assert.kz)
```kurz
class Buffer(List<byte> bytes) {
    pub byte At<const int N>() {
        const assert(N >= 0, "no byte stands at {N}")
        return bytes[N]
    }
}

print(Buffer([1, 2]).At<1>())
print(Buffer([1, 2]).At<-1>())
```

Case: [types/const-assert-variable.kz](../corpus/types/const-assert-variable.kz)
```kurz
n = 2
const assert(n > 1, "n is small")
```

Case: [types/const-assert-function-named-assert.kz](../corpus/types/const-assert-function-named-assert.kz)
```kurz
// `=>` after the `)` makes the line a function named `assert` whose type is named `const`, as before the statement existed (L18)
data const(int A)

const assert(int x) => const(x)

print(assert(1).A)
```

Case: [types/const-assert-constant.kz](../corpus/types/const-assert-constant.kz)
```kurz
void Buffer<const int N>() {
    const assert(N > 0, "a buffer of {N} items")
    print(N)
}

Buffer<64>()
Buffer<0>()
```

Case: [types/constant-limits.kz](../corpus/types/constant-limits.kz)

### T18 (assumed, §4) Operators

`+ - * / %` on numbers, `== != < <= > >=` for comparison, on two strings as T32 says and on two `Uuid`s as H12 says, and `&& || !` on `bool`, with the
meaning and the precedence they have in C#. Integer division drops the fraction, toward zero. A string has no `+`, where C# joins two strings with it:
strings join by interpolation or `string.Join`, and `"a" + "b"` is `type-mismatch` (§4, against `+` as in C#). An operand narrower than `int` is
promoted to `int` first, as C# does (T28). An operator on two values it does not take, `<` on two `bool`s among them, as C#'s `<` takes none (CS0019),
is `type-mismatch` *(assumed, §4: the meaning the operators have in C#)*.

Case: [types/arithmetic.kz](../corpus/types/arithmetic.kz)
```kurz
print(1 + 2 * 3)
print(7 / 2)
print(-7 / 2)
print(7 % 3)
print(1 < 2 && 2 < 3)
print(!(1 == 1) || 3 >= 3)
```

Case: [types/compare-bools.kz](../corpus/types/compare-bools.kz)
```kurz
// `<` orders no `bool`, as in C#
print(true < false)
```

Case: [types/equal-void-case.kz](../corpus/types/equal-void-case.kz)
```kurz
// `==` takes no value of a union with a `void` case, which holds no value to compare
data NotFound

void | NotFound Remove(int id) {
    if id < 0 {
        return NotFound
    }
}

void | NotFound a = Remove(1)
void | NotFound b = Remove(2)
print(a == b)
```

Case: [types/string-plus.kz](../corpus/types/string-plus.kz)
```kurz
// a string has no `+`: strings join by interpolation or `string.Join`
print("a" + "b")
```

### T28 (decided, §4) Arithmetic and shifts on types narrower than `int`

An operand of type `sbyte`, `byte`, `short` or `ushort` is promoted to `int` before `+ - * / %`, unary `-`, `~`, `& | ^`, `<<`, `>>` and the comparisons, as in C#: `a + b` on two `byte`s is an `int`, `print(a + b)` prints `300` for 200 and 100,
`a & b` is an `int`, and `byte c = a + b` is `narrowing-conversion` (T7). A shift on such an operand has the width 32, and a negative count is masked as in C#, so `1 << -1` is `1 << 31`. Where the other operand, of an operator other than a shift,
whose count takes no part in this (T22), is a `uint`, a `long` or a `ulong`, the narrow operand takes that type instead of `int`, as C#'s binary numeric promotion does (T9). It was chosen against computing in the operands' type, under which a
program ported from C# computes other values without a word; the cost is that `byte c = a + b` needs `byte(a + b)`, and that no operator but `+%` and its kin (T12) wraps at 8 or 16 bits as T4 has it outside a compound assignment to a target
narrower than `int`, `b += 10`, which computes in the target's type (M12), while `ushort * ushort` is computed in a signed `int` and can overflow it. The wrapping operators `+%`, `-%` and `*%` (T12) do not promote: they compute in the wider of
their operand types and wrap there, so that an 8-bit checksum is `a +% b` on two `byte`s, where a promoted `+%` would need a mask on every narrow checksum (against promoting them; C# has no such operators). The cost: `a + b` and `a +% b` differ
in type. Under the wrapping operators, which do not promote, operands of different signedness are `sign-mix` (T9) whatever their widths, and a literal operand takes the other operand's type, so that `sum +% 1` on a `byte` computes in `byte`. A
literal that does not fit that type, `sum +% 300` on a `byte`, is `constant-overflow` (T6), as a literal that does not fit the type it takes is wherever it stands (L17).

Case: [types/wrap-literal-too-big.kz](../corpus/types/wrap-literal-too-big.kz)
```kurz
byte sum = 1
print(sum +% 300)
```

Case: [types/wrapping-narrow.kz](../corpus/types/wrapping-narrow.kz)
```kurz
byte a = 200
byte b = 100
ushort c = 65500
print(a +% b)
print(c +% a)
```

Case: [types/promotion.kz](../corpus/types/promotion.kz)
```kurz
byte a = 200
byte b = 100
print(a + b)
print(a << 1)
print(1 << 32)
print(1 << -1)
```

Case: [types/promotion-narrows.kz](../corpus/types/promotion-narrows.kz)
```kurz
byte a = 200
byte b = 100
byte c = a + b
print(c)
```

Case: [types/constant-limits.kz](../corpus/types/constant-limits.kz)

### T22 (decided, §4) Operators on bits

`&`, `|`, `^`, `~`, `<<` and `>>` work on the bits of integers, with the meaning and the precedence
they have in C#. `>>` on a signed integer keeps the sign. A shift is not arithmetic in the sense of
T4 to T6: bits that leave the type are dropped in every build, and the count of a shift is taken
modulo the width of the type, so `1 << 33` on an `int` is `1 << 1`. The count may be of any integer
type, `1u << 3L` among them, as Rust's `Shl` and `Shr` take a count of every integer type, where C#
takes an `int` or a type that widens into one (§4); the modulo is C#'s mask of the count, the
meaning the operators have in C#, where Rust's `Shl` and `Shr` panic at a count at or past the width
in a build that checks overflow. A literal count with no suffix is reached by `int`, as L10 reaches
a literal where an integer type is expected, so that `1L << 5000000000` is `constant-overflow` (T6)
and `1 << 3UL` is 8 (§4, assumed there: the reading both compilers build). The result has the type
of the left operand after its promotion: the count's type joins no other and takes no part in T28's
promotion, so that a `byte` 1 shifted by `40L` is the `int` 256 (§4, assumed there: C#'s shift
operators type a shift by its left operand, as both compilers read it). `|` also separates the cases
of a union type (D9). The two meanings never meet: one stands between types, the other between
values. An operand narrower than `int` is promoted to `int` first, so its width is 32, and a
negative count is masked (T28).

Case: [types/bit-operators.kz](../corpus/types/bit-operators.kz)
```kurz
print(6 & 3)
print(6 | 3)
print(6 ^ 3)
print(~6)
print(1 << 4)
print(-16 >> 2)
print(1 << 31)
print(1 << 33)
```

Case: [types/promotion.kz](../corpus/types/promotion.kz)

### T40 (decided, §4) The conditional operator `c ? a : b`

`c ? a : b` is `a` where the condition `c` holds and `b` where it does not, as C#'s conditional operator: the condition is a `bool` (C3), and each side
runs on its branch alone (§4). Its type is the type of the side the other widens to (T8, T23), so that an `int` and a `double` give a `double`, and
beside `null` the other side's nullable type (N1), so that `c ? 1 : null` is an `int?`; two sides neither of which widens to the other, an `int` and a
`string`, are `type-mismatch` (§4). *(assumed, §4: a type written or expected around it is its type, which each side fits (T1), as a written type
reaches an operand (L17), so `long x = c ? 1 : 2` is a `long` and a side of another type is `type-mismatch` at that side. The places that give it its
type so are a declaration's written type, the type of the variable, the field or the place an assignment or a `with` writes, the function's result at a
`return` and in an expression body, a lambda's among them, a field's type at its initial value, `bool` at a condition and at an operand of `&&` and `||`
(C3), an index's type, `int` for a list's and the key's for a map's, the type of the left side of `??` at its right side (N4), the parameter's type at
an argument and the item type at an item of a list literal (issue K1184), and the type around a `match`, a `loop`'s `break`, a keyword's use as an
expression (J11) or another conditional, which reaches the arms, the breaks, the value and the sides. Everywhere else the widening decides, a
conversion's argument, `print`'s and an operand of an arithmetic operator or a comparison among them, so `print(n > 5 ? n / 2 : 0.5)` is a `double`. Two
sides of `null` with none of those types around them are `type-mismatch` at the `null` after the `?`, as a `null` that no nullable type takes is (N6).
The error of two sides stands at the side after the `:`, at the line where that side starts (E1))* At the right side of `??` the conditional has the
left side's type without `null` where both of its sides fit that, as in C#, and the nullable type otherwise, so that `name ?? (short ? "a" : "b")` is a
`string` and `name ?? (short ? "a" : null)` a `string?` (§4) *(assumed, §4: a side that is such a conditional itself fits where both of its own sides
do; a `match` there, a `loop` and a keyword's use follow the same rule by the values they give, the arms' that give one (C9), the breaks' (C11) and the
use's own (J11), issue K1200)*. An argument is of its parameter's type so, and an item of a list literal of the list's item type, as in C# (§4), and so
is each arm of a `match` that stands there: each side and each arm only has to fit it, so that `Show(ready ? Name(1) : Truth(false))` stands where
`Show` takes the interface both classes implement. Where several functions have the name, it holds once the other arguments decide which one is meant
(F13) *(assumed, §4: a conditional whose sides have a type in common takes part in the pick by that type, as any argument does, one without takes none,
and neither does one whose type fits none of the functions that the arguments of other forms leave, so that `Of(ready ? 1 : 2, 1)` calls `Of(byte b, int
m)` beside `Of(string s, string m)`, and `Of(ready ? 1 : 2, ready ? "a" : "b")` calls `Of(byte b, string m)` beside `Of(byte b, int m)`; the pick among
the functions that are left is F13's; where the call infers the parameter's type the other arguments give it (T27), and the other items where no list
type stands around the list (M11); where they leave no function or more than one that F13 does not choose between, or give no type, the call has the
error it has by its arguments' own types, `argument-mismatch` at the call where the sides have a type in common and it fits no function, and the
conditional's own where they have none, `type-mismatch` at the side after the `:`, or, of a `match`, at the arm whose type is not the first arm's, where
C# would try each function; a `match` takes part in the pick as a conditional does, and a `loop` and a keyword's use follow the whole rule by the values
they give, the breaks' (C11) and the use's own (J11); a template that ends in two values with no type in common is `type-mismatch` at its declaration,
which reads it with no type around it (J11), so that a use gives only values that have one)*. *(assumed, §4: a default, with the spaces as
the build reads them: it binds less tightly than `??` and groups to the right, as in C#, so `a ?? b ? c : d` is `(a ?? b) ? c : d` and `c ? x : d ? y :
z` is `c ? x : (d ? y : z)`; a `?` that `.` or `?` follows with no space between is N5's `?.` or N4's `??`, and one that a space parts from them is the
conditional's, so `c ? .5 : 1.5` is a conditional of the fraction literal `.5` (L11); and the line goes on after the `?` and after the `:`, as after an
operator at a line's end (L4), so that a `?` at a line's end before a `[` on the line after it is the conditional's, `c ?` and then `[1] : [2]` a
conditional of the list `[1]`)* *(assumed, §4: issue K1061, as C# reads it since version 12 gave it list literals, against the reading that
such a `?` is N5's `?[` alone: a `?` that `[` follows, with a space between or none, starts the first side of a conditional, a list literal
(M11), where the expression holds a `:` after it that is left once each conditional after it, and each one whose first side it stands in, has its own,
and is N5's `?[` where none is left. So `c ? [1] : [2]` and `c ?[1] : [2]` are conditionals of two lists, `a ? [1] : b ? [2] : [3]` holds two, and `c ?
xs?[0] : y` reads an item of `xs` on its first side. What stands in brackets of its own, a named argument after a `,` and the format of a hole hold no
such `:`)* *(assumed, §4: a conditional that is the whole expression of a hole of an interpolation is `syntax`, as
in C#, where a `:` there starts the hole's format, nested conditionals among them, and one anywhere else in the hole stands, in parentheses, `{(c ? a :
b)}`, or in a call's, an index's or a list's brackets, `{f(c ? a : b)}`)* *(assumed, §4: the readings C# takes, and for a side of literals the reach a
literal operand has: each side is read with what the condition shows on its branch (N3) and with what was moved before the conditional (U12), so `s !=
null ? s.Bytes.Count : 0` reads `s` as not null after the `?`; after the conditional a variable stays narrowed where both sides narrow it (N3), and a
value moved on either side counts as moved (U12); a side of a fraction literal beside a side of an integer type keeps its own type, which that side
widens to, as a fraction literal operand does (L17), so `n > 5 ? n / 2 : 0.5` is a `double`; two sides of literals alone each keep their own type and
take the type one widens to (T8, T23), so `c ? 1 : 2.5` is a `double`; a side of no value, a call with a `void` success, is `syntax` (O10); and a
conditional on its own is no statement (F5))* An integer literal on one side beside a side of a number type takes that side's type, as a literal operand
does (L17): `u > 1 ? 1 : u` on a `uint` is a `uint`, and `b > 1 ? 300 : b` on a `byte` is `constant-overflow`, where C# gives an `int` (§2).

Case: [types/conditional.kz](../corpus/types/conditional.kz)
```kurz
// the side after the `?` where the condition holds, the side after the `:` where it does not
n = 7
print(n > 5 ? "big" : "small")
print(n > 10 ? "big" : "small")
```

Case: [types/conditional-runs.kz](../corpus/types/conditional-runs.kz)
```kurz
// each side runs on its branch alone: `Loud(2)` does not run
int Loud(int v) {
    print("ran {v}")
    return v
}

n = 7
print(n > 5 ? Loud(1) : Loud(2))
```

Case: [types/conditional-nested.kz](../corpus/types/conditional-nested.kz)
```kurz
// a conditional groups to the right, as in C#: the side after the first `:` is a conditional of its own
n = 7
print(n < 0 ? "negative" : n == 0 ? "zero" : "positive")
z = 0
print(z < 0 ? "negative" : z == 0 ? "zero" : "positive")
```

Case: [types/conditional-narrowing.kz](../corpus/types/conditional-narrowing.kz)
```kurz
// each side is read with what the condition shows on its branch: `name` is not null after the `?`
mut string? name = null
print(name != null ? name.Bytes.Count : 0)
name = "kurz"
print(name != null ? name.Bytes.Count : 0)
```

Case: [types/conditional-widening.kz](../corpus/types/conditional-widening.kz)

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

Case: [types/conditional-after-null-checked-twice.kz](../corpus/types/conditional-after-null-checked-twice.kz)
```kurz
// The value of the `??` is a `string` whichever side it takes, so there is nothing for a second one to give.
string? Missing() => null

bool on = Missing() == null
name = Missing() ?? (on ? "a" : "b")
print(name ?? "c")
```

Case: [types/conditional-two-literals.kz](../corpus/types/conditional-two-literals.kz)

Case: [types/conditional-literal-reach.kz](../corpus/types/conditional-literal-reach.kz)
```kurz
// an integer literal beside a `uint` side takes `uint`, as a literal operand does, so the conditional is a `uint`
uint u = 7
x = u > 1 ? 1 : u
uint y = x
print(y)
```

Case: [types/conditional-byte-reach.kz](../corpus/types/conditional-byte-reach.kz)
```kurz
// an integer literal beside a `byte` side takes the `byte`'s type, as a literal operand does, and 300 does not fit it
byte b = 2
print(b > 1 ? 300 : b)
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

Case: [types/conditional-lines.kz](../corpus/types/conditional-lines.kz)
```kurz
// the line goes on after the `?` and after the `:`
n = 7
size = n > 5 ?
    "big" :
    "small"
print(size)
other = n > 10 ?
    "big" :
    "small"
print(other)
```

Case: [types/conditional-list.kz](../corpus/types/conditional-list.kz)
```kurz
// a `?` that `[` follows starts a conditional whose first side is a list literal, as in C#, with a space between or none, and with the
// literal in parentheses
n = 7
xs = n > 5 ? [1] : [2, 3]
print(xs.Count)
print(n == 3 ?[1] : [1, 2])
print(n < 5 ? [1] : n < 8 ? [3] : [2, 3])
print(n > 5 ? ([4]) : [2, 3])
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

Case: [types/conditional-list-next-line.kz](../corpus/types/conditional-list-next-line.kz)
```kurz
// a `?` at the end of its line is the conditional's, though a `[` starts the line after it
c = true
x = c ?
    [1] : [2]
print(x)
```

Case: [types/conditional-dot.kz](../corpus/types/conditional-dot.kz)
```kurz
// a space parts the `?` from the `.` of the fraction literal `.5`, so the `?` is the conditional's and not `?.`
n = 7
print(n > 5 ? .5 : 1.5)
```

Case: [types/conditional-hole-brackets.kz](../corpus/types/conditional-hole-brackets.kz)
```kurz
// a conditional stands in a hole inside parentheses or a call's brackets, where its `:` starts no format
int Twice(int v) {
    return v * 2
}

n = 7
print("half: {(n > 5 ? n / 2 : 0)}")
print("twice: {Twice(n > 5 ? n : 0)}")
```

Case: [types/conditional-sides.kz](../corpus/types/conditional-sides.kz)
```kurz
// neither side widens to the other's type, an `int` and a `string`: the error stands at the line where the side after the `:` starts
n = 7
x = n > 5 ?
    1 :
    "one"
print(x)
```

Case: [types/conditional-argument.kz](../corpus/types/conditional-argument.kz)

Case: [types/conditional-argument-calls.kz](../corpus/types/conditional-argument-calls.kz)

Case: [types/conditional-argument-side.kz](../corpus/types/conditional-argument-side.kz)
```kurz
interface Node {
    int Kind()
}

class Name(int N) : Node {
    pub int Kind() => N
}

int Kind(Node n) => n.Kind()

named = 1 + 1 == 2

// the side that does not fit the parameter's type is the error
print(Kind(named ? Name(4) : "none"))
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

Case: [types/conditional-written-type.kz](../corpus/types/conditional-written-type.kz)
```kurz
// a written type reaches each side, which fits it: `2.5` does not fit an `int`, and the error stands at that side
n = 7
int x = n > 5 ?
    1 :
    2.5
print(x)
```

Case: [types/conditional-argument-forms.kz](../corpus/types/conditional-argument-forms.kz)
```kurz
data Nothing

void All(List<long> xs) => print(xs)

void Said(string | Nothing said) {
    match said {
        string s => print(s)
        Nothing => print("nothing")
    }
}

void Run((int) => int change) => print(change(3))

// a parameter's type reaches both sides, as the written type of a variable does
for n in 1..2 {
    All(n == 1 ? [1] : [])
}

for n in 1..2 {
    Said(n == 1 ? "a" : Nothing)
}

for n in 1..2 {
    Run(n == 1 ? (x) => x + 1 : (x) => x * 3)
}
```

Case: [types/conditional-argument-overflow.kz](../corpus/types/conditional-argument-overflow.kz)
```kurz
void Small(byte b) => print(b)

n = 2
// the literal is read under the parameter's type, as `Small(300)` is
Small(n == 1
    ? 1 : 300)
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

Case: [types/conditional-condition.kz](../corpus/types/conditional-condition.kz)
```kurz
// the condition is a `bool`: an `int` is no condition
n = 7
print(n ? 1 : 2)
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

Case: [types/conditional-no-value.kz](../corpus/types/conditional-no-value.kz)
```kurz
// a side of no value, a call with a `void` success, gives the conditional no value
void Note() {
    print("note")
}

n = 7
x = n > 5 ? Note() : 2
print(x)
```

Case: [types/conditional-statement.kz](../corpus/types/conditional-statement.kz)
```kurz
// a conditional on its own is no statement: its value goes nowhere
n = 7
n > 5 ? n : 0
```

Case: [types/conditional-in-hole.kz](../corpus/types/conditional-in-hole.kz)
```kurz
// a `:` in a hole starts its format in C#, so a conditional stands there in parentheses, `{(n > 5 ? 1 : 2)}`
n = 7
print("{n > 5 ? 1 : 2}")
```
