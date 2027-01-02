# 15. Strings and lists

The members of a string and of a list take C#'s names with Rust's results, as a map's members do
(§4; §12). A position in a string counts bytes (X2).

### X1 (decided, §12) Searching a string

`s.Contains(x)`, `s.StartsWith(x)` and `s.EndsWith(x)` are each a `bool`; `s.IndexOf(x)` is the
position of the first `x` in `s`, an `int?` that is `null` where `s` holds no `x`, as Rust's `find`
gives an `Option` where C#'s gives -1 (§12). The position counts bytes (X2) and is at the start of
a code point. The comparison is ordinal (T32). `x` is a `string` or a `char`, and an empty `x` is
found at the position 0, so that `s.Contains("")`, `s.StartsWith("")` and `s.EndsWith("")` are
`true`, as in C# and Rust *(assumed, §12: the `char` form, a default of the question, and the empty
`x`)*.

Case: [strings/search.kz](../corpus/strings/search.kz)
```kurz
s = "hä, wörld"
print(s.Contains("wö"))
print(s.Contains('x'))
print(s.StartsWith("hä"))
print(s.EndsWith('d'))
print(s.IndexOf("wö"))
print(s.IndexOf('ö'))
print(s.IndexOf("x"))
print(s.IndexOf(""))
print("".EndsWith(""))
```

A call that fits neither form, a `string` or a `char`, is `argument-mismatch`, with a line for each form (F13).

Case: [strings/search-of-a-number.kz](../corpus/strings/search-of-a-number.kz)
```kurz
s = "ab"
print(s.Contains(5))
```

### X2 (decided, §12) A position counts bytes

A position in a string is an index into `s.Bytes` (T15), reached without a walk, as Rust's positions in a `str`
(§12). `s.Substring(startIndex, length)` is a new string of the `length` bytes from `startIndex`. A `Substring`
that reaches outside the string, a `startIndex` or a `length` below 0 among them, raises `index-out-of-range`,
as a list's index does (M9), and one whose start or end falls inside a code point raises `not-char-boundary`,
which names the position, as Rust's `&s[a..b]` panics (§12). A negative `startIndex` or `length` is outside, and
so is a `startIndex + length` past the largest `int`; the bounds are read before the code points, so that a
`Substring` both outside the string and inside a code point raises `index-out-of-range`, and the start's code
point before the end's, as Rust's `&s[a..b]` reads a cut *(assumed, §12)*. Where the error line names the
position is X10.

Case: [strings/substring.kz](../corpus/strings/substring.kz)
```kurz
// h is one byte, ä two, the comma and the space one each, w one, ö two: 11 bytes in all
s = "hä, wörld"
print(s.Substring(5, 3))
print(s.Substring(0, 3))
print(s.Substring(11, 0) == "")
```

Case: [strings/substring-outside.kz](../corpus/strings/substring-outside.kz)
```kurz
s = "abc"
print(s.Substring(1, 2))
print(s.Substring(2, 2))
```

Case: [strings/substring-inside-char.kz](../corpus/strings/substring-inside-char.kz)
```kurz
s = "hä"
print(s.Substring(0, 1))
print(s.Substring(0, 2))
```

Case: [strings/substring-outside-and-inside.kz](../corpus/strings/substring-outside-and-inside.kz)
```kurz
// the start, 2, falls inside `ä`, and the end, 7, past the string's 3 bytes: the bounds are read first
s = "hä"
print(s.Substring(2, 5))
```

### X3 (decided, §12) A change of case

`s.ToLower()` and `s.ToUpper()` change case by Unicode's full mapping, under which the length can change: `"ß".ToUpper()` is `"SS"`, and a
capital sigma at the end of a word lowers to the final form, as Rust's `to_lowercase` and `to_uppercase`. `s.ToLowerAscii()` and
`s.ToUpperAscii()` change the letters `A` to `Z` and `a` to `z` alone, as Rust's `to_ascii_lowercase` (§12). Under the Unicode form the
Kelvin sign U+212A lowers to `k`; under the ASCII form it stays. A change of case takes no culture (§4). The mapping is that of the Unicode
Character Database of the version Rust's stable release pins, 17.0.0, in tables generated from the database's files (§12). A capital sigma
lowers to `ς` where a cased character stands before it and none after it, past the case-ignorable characters on either side, as Unicode's
Final_Sigma and Rust's `to_lowercase` read it, so that `"ὈΔΥΣΣΕΎΣ".ToLower()` is `"ὀδυσσεύς"`; the mappings that hold for one language are
left out; and a change of case called with an argument, `s.ToLower(1)` among them, is `argument-mismatch` *(assumed, §12)*.

Case: [strings/case.kz](../corpus/strings/case.kz)
```kurz
print("straße".ToUpper())
print("ΣΑΣ".ToLower())
print("ὈΔΥΣΣΕΎΣ".ToLower())
print("\u212A".ToLower() == "k")
print("\u212A".ToLowerAscii() == "k")
print("http/1.1 äb".ToUpperAscii())
print("ÄB".ToLowerAscii())
```

Case: [strings/case-of-a-number.kz](../corpus/strings/case-of-a-number.kz)
```kurz
s = "Ab"
print(s.ToLower(1))
```

### X4 (decided, §12) Trimming

`s.Trim()`, `s.TrimStart()` and `s.TrimEnd()` take the characters of Unicode's White_Space from both
ends, the start or the end, as Rust's `trim` and C#'s `Trim()`; `s.TrimAscii()`, `s.TrimStartAscii()`
and `s.TrimEndAscii()` take ASCII's whitespace alone, as Rust's `trim_ascii` (§12). ASCII's whitespace
is the space, the tab, the line feed, the form feed and the carriage return, as Rust's
`is_ascii_whitespace`, and `s.Trim(c)` with a `char` takes that character from both ends, as C#'s
`Trim(char)` *(assumed, §12: the names `TrimStartAscii` and `TrimEndAscii`, the five characters and the
`char` form)*. `s.TrimStart(c)` and `s.TrimEnd(c)` take the `char` from the start or the end, as C#'s
`TrimStart(char)` and `TrimEnd(char)` (§12). A trim of a `char` takes every repeat of it at its end, as
C#'s does, so that `"xxaxx".TrimStart('x')` is `axx` and a string of that `char` alone gives `""`
*(assumed, §12)*. A block of a trim the system refuses raises `allocation-failed` by T15 and M9, as
every block of a string does. The forms, written as signatures and not as code a case runs, with C#'s
names for their parameters (§12):

```text
string Trim()
string TrimStart()
string TrimEnd()
string TrimAscii()
string TrimStartAscii()
string TrimEndAscii()
string Trim(char trimChar)
string TrimStart(char trimChar)
string TrimEnd(char trimChar)
```

Case: [strings/trim.kz](../corpus/strings/trim.kz)
```kurz
s = "\u00A0 a b\t\n"
print(s.Trim() == "a b")
print(s.TrimAscii() == "\u00A0 a b")
print(s.TrimStart() == "a b\t\n")
print(s.TrimEndAscii() == "\u00A0 a b")
print("xxaxx".Trim('x'))
print("xxaxx".TrimStart('x'))
print("xxaxx".TrimEnd('x'))
print("xxx".Trim('x') == "")
```

A call of `Trim`, `TrimStart` or `TrimEnd` that fits neither form, with no argument or a `char`, `s.Trim(5)` among them, is `argument-mismatch`, with a line for each form (F13).

Case: [strings/trim-of-a-number.kz](../corpus/strings/trim-of-a-number.kz)
```kurz
s = " a "
print(s.Trim(5))
```

### X5 (decided, §12) Splitting and replacing

`s.Split(separator)` gives a `List<string>` of the pieces between the separators, each a new string, an
empty piece kept, as C#'s `Split` and Rust's `split`; `s.Replace(oldValue, newValue)` replaces each
`oldValue` from the left, none overlapping the one before. The separator, and the value replaced, is a
`string` or a `char` *(assumed, §12: the list of new strings, the empty piece and the `char` form,
defaults of the question; the order of the replace)*. `s.Split("")` gives the whole string as its one
piece, and `s.Replace("", x)` gives the string as it is (§12). A `char` is replaced by a `char` too,
`s.Replace('-', '+')`, as C#'s `Replace(char, char)` (§12), so that `Replace` has three forms: a
`string` by a `string`, a `char` by a `string` and a `char` by a `char`; a `string` by a `char` is none
of them, since the record names no such form. A block of `Split` or `Replace` the system refuses, and a
result of more bytes than the largest `int`, raise `allocation-failed` by T15 and M9, as every block of
a string does. The forms, as signatures (X4), with C#'s names for their parameters (§12):

```text
List<string> Split(string separator)
List<string> Split(char separator)
string Replace(string oldValue, string newValue)
string Replace(char oldChar, string newValue)
string Replace(char oldChar, char newChar)
```

Case: [strings/split-replace.kz](../corpus/strings/split-replace.kz)
```kurz
print("a,b,,c".Split(","))
print("a, b".Split(", ").Count)
print("abc".Split("").Count)
print("a-b".Split('-'))
print("aaa".Replace("aa", "b"))
print("abc".Replace("", "x"))
print("a-b-c".Replace('-', '+'))
```

A call of `Split` that fits neither form, a `string` or a `char`, or of `Replace` that fits none of its three, is `argument-mismatch`, with a line for each form (F13).

Case: [strings/split-of-a-number.kz](../corpus/strings/split-of-a-number.kz)
```kurz
s = "a,b"
print(s.Split(5))
```

Case: [strings/replace-string-with-char.kz](../corpus/strings/replace-string-with-char.kz)
```kurz
// `Replace` takes a `string` by a `string`, a `char` by a `string` or a `char` by a `char`, and no `string` by a `char`
s = "a-b"
print(s.Replace("-", '+'))
```

### X6 (decided, §12) Joining

`string.Join(separator, values)` takes a list of any item type and writes the text of each item (A4) with the
separator between two items, as C#'s `Join` calls `ToString`; an item type that has no text is `no-text`
(§12). An item type whose text is a `Text()` without `pub`, of a class or a `data` type, is `not-visible` at
the call, inside the type too, as `print` of it is (A9, A15) (§12). The separator is a `string` or a `char`,
as C#'s `Join(char, ...)` (§12). A call that fits neither form, a separator of another type or values that
are no list, is `argument-mismatch`, with a line for each form (F13). An empty list literal,
`string.Join(",", [])`, is a list from which no item type is read: it gives `T` nothing, and no list type
stands where it does, so it is `cannot-infer` by M11, as `x = []` is. A block of `Join` the system refuses,
and a result of more bytes than the largest `int`, raise `allocation-failed` by T15 and M9, as every block of
a string does. The forms, as signatures (X4), with C#'s names for their parameters (§12):

```text
string Join<T>(string separator, List<T> values)
string Join<T>(char separator, List<T> values)
```

Case: [strings/join.kz](../corpus/strings/join.kz)
```kurz
print(string.Join(", ", ["a", "b", "c"]))
print(string.Join("-", [1, 2, 3]))
print(string.Join(", ", List<string>()) == "")
print(string.Join('/', ["a", "b"]))
```

Case: [strings/join-private-text.kz](../corpus/strings/join-private-text.kz)
```kurz
// `Point`'s `Text()` has no `pub`, so `string.Join` reaches no text of it, as `print` reaches none (A9)
data Point(int X, int Y) {
    string Text() => "({X}, {Y})"
}

print(string.Join(", ", [Point(1, 2)]))
```

Case: [strings/join-no-text.kz](../corpus/strings/join-no-text.kz)
```kurz
// `Counter` declares no `Text()`, so an instance has no text (A5), and a list of them has none (A7)
class Counter(mut int Count)

print(string.Join(", ", [Counter(0)]))
```

Case: [strings/join-no-text-file.kz](../corpus/strings/join-no-text-file.kz)
```kurz
// a `File` has no text (S5), so a list of them has none for `Join` to write
void Show(List<File> files) {
    print(string.Join(", ", files))
}
```

Case: [strings/join-of-a-number.kz](../corpus/strings/join-of-a-number.kz)
```kurz
// `5` is no list, so neither form, a `string` or a `char` separator, reads an item type from it
print(string.Join(", ", 5))
```

Case: [strings/join-separator-of-a-number.kz](../corpus/strings/join-separator-of-a-number.kz)
```kurz
// the separator is a `string` or a `char`, so `5` fits neither form
print(string.Join(5, ["a"]))
```

Case: [strings/join-empty-literal.kz](../corpus/strings/join-empty-literal.kz)
```kurz
// `[]` gives `T` nothing, and no list type stands where it does
print(string.Join(",", []))
```

### X7 (decided, §12) Reading a number

`long.Parse(s)`, and the same call on each number type, gives the number or a `ParseError`: `long | ParseError` (O1), as Rust's `parse` (§12).
`data ParseError(ParseKind Kind)` with `enum ParseKind { Empty, InvalidDigit, TooLarge, TooSmall }` holds none of the input, and its text is the
words of its kind in lower case, `too large` (§12). `double.Parse` gives the kinds `Empty` and `InvalidDigit` alone, and `double.Parse("1e999")` is
infinity (§12); `decimal.Parse` gives `TooLarge` and `TooSmall` as well, past the largest and below the smallest `decimal` (§12). A number is read
in C#'s invariant forms: whitespace around it and a leading sign, and for `double`, `float` and `decimal` a point and `,` as a separator of
thousands, and for `double` and `float` an exponent and the words `Infinity` and `NaN` (§12), so that `"1,5"` reads as 15; an integer reads no
separator and no point (§12); a `decimal` reads no sign after its digits and no exponent (§12). A string that holds a byte the form does not take
is `InvalidDigit` though its digits run past the range, the whole string read before the range, as C#'s `Parse` reads it, so that
`long.Parse("99999999999999999999x")` is `InvalidDigit` (§12). Whitespace is the tab, the line feed, the vertical tab, the form feed, the carriage
return and the space, and a string of whitespace alone is `Empty`, and a sign with no digits, `"+"` or `"-"`, is `InvalidDigit`; whitespace stands
before the sign and after the digits alone, so that `"- 5"` is `InvalidDigit`, as C#'s Integer style reads it under the invariant culture; `,`
stands among the digits before the point, its groups not checked, so that `"1,2,3"` reads as 123; `Infinity`, `-Infinity` and `NaN`, the words of
`double` and `float`, are read in any case; a number may start or end with its point; a sign before the digits of an unsigned type reads as C#'s
`Parse` reads it, `"-0"` as 0 and `"-1"` as `TooSmall`; `float.Parse` reads as `double.Parse` does, a number at or past the halfway point above the
largest finite `float` being infinity (below); and `ParseError` and `ParseKind` are types every file sees, so that a file's own declaration of one
is `redeclared` (V9), as a file's own `InvalidUtf8` is (T15) *(assumed, §12: the
two names)*. A `decimal` zero read with a sign keeps it, so that
`print(decimal.Parse("-0.00"))` shows `-0.00`, as C#'s `decimal.Parse` keeps the sign in the value's bits (§12). A `double` is the one nearest the
number its digits write, ties to the even one, and a `float` is rounded once, from the digits, as Rust's `parse` and C#'s `Parse` since .NET Core
3.0 read them, by Rust's mechanism: Clinger's fast path where the digits and the power of ten are exact in the type, that is, where the digits are
an integer of at most 2^53 and the power is from 10^-22 to 10^22 for a `double`, and the digits are at most 2^24 and the power from 10^-10 to 10^10
for a `float`, as Rust's limits are, with a power up to 10^37 or 10^17 first moved into the digits where they stay within that limit,
Eisel-Lemire's with a table of the 128-bit powers of five from 5^-342 to 5^308, and for the strings the two cannot settle a slow path over at most
768 of the digits on the stack, so that a parse asks the allocator for nothing; the digits count from the first that is not 0, and those past the
768th count as a remainder that is not 0 where one of them is not, so that a number at a halfway point with such a digit rounds up *(assumed, §12:
the nearest value, ties to the even one, a `float` rounded once, from the digits, and Rust's mechanism, with its limits, its table and its slow
path)*. The forms are .NET's: a `,` only after the first digit, as many as stand, so that `",5"` is
`InvalidDigit` and `"1,,2"` reads as 12; a sign before `Infinity` and `NaN`, and no `Inf`; a point with a digit beside it and an exponent with a
digit after its sign, so that `"."` and `"1e"` are `InvalidDigit`; no hexadecimal form and no `_` between digits. A `decimal` reads none of the
words, which are named for `double` and `float` alone, so that `decimal.Parse("NaN")` is `InvalidDigit`, as its exponent and a sign after its
digits are. A number at or past the halfway point above the largest finite `double` or `float` is an infinity and one at or below half the smallest
positive one a zero, each with the sign, so that `"-1e-999"` reads as `-0`, and `"NaN"` and `"-NaN"` read as the same NaN. A `decimal` keeps the
digits that fit in its 96 bits at a scale of at most 28 and rounds half to even at the cut, every digit after it counted; a carry of the rounding
past 96 bits makes the number one digit shorter, 2^96 / 10 rounded up, and lowers the scale by one, as .NET's `NumberToDecimal` does, so that
`"7922816251426433759354395033.55"` reads as 7922816251426433759354395034, and at a scale of 0 puts the number past the range. The number is held
to its range after the rounding, so that `"79228162514264337593543950335.5"` is `TooLarge` and `"-79228162514264337593543950335.5"` is `TooSmall`;
a zero keeps its scale, at most 28 *(assumed, §12)*. A NUL after the number is `InvalidDigit` for every
number type, as Rust's `parse` reads it, where .NET's `Parse` skips NUL characters after the digits, so that `"5\0"` is `InvalidDigit` (§12). The
reading takes no culture (§4).

Case: [strings/parse.kz](../corpus/strings/parse.kz)
```kurz
void Show(string s) {
    match long.Parse(s) {
        long n => print(n)
        ParseError e => print(e)
    }
}

Show("42")
Show("+5")
Show("")
Show("4x")
Show("9223372036854775808")
Show("-9223372036854775809")
match byte.Parse("-1") {
    byte b => print(b)
    ParseError e => print(e.Kind)
}
match double.Parse("1.5") {
    double d => print(d)
    ParseError e => print(e)
}
match double.Parse("1e999") {
    double d => print(d)
    ParseError e => print(e)
}
```

Case: [strings/parse-forms.kz](../corpus/strings/parse-forms.kz)
```kurz
void Show(string s) {
    match long.Parse(s) {
        long n => print(n)
        ParseError e => print(e)
    }
}

void ShowDouble(string s) {
    match double.Parse(s) {
        double d => print(d)
        ParseError e => print(e)
    }
}

void ShowDecimal(string s) {
    match decimal.Parse(s) {
        decimal m => print(m)
        ParseError e => print(e)
    }
}

// whitespace around the number, and no separator in an integer
Show(" 7\t")
Show("1,000")
Show("  ")
match byte.Parse("-0") {
    byte b => print(b)
    ParseError e => print(e)
}
// a separator of thousands, the words of an infinity in any case, and a point at the start
ShowDouble(" 1,000.5 ")
ShowDouble("-infinity")
ShowDouble(".5")
// a `decimal` keeps its scale, and reads no sign after its digits, no exponent and no word
ShowDecimal("+2.50")
ShowDecimal("5-")
ShowDecimal("1e5")
ShowDecimal("NaN")
ShowDecimal("79228162514264337593543950336")
ShowDecimal("-79228162514264337593543950336")
```

Case: [strings/parse-integers.kz](../corpus/strings/parse-integers.kz)
```kurz
// each integer type reads its own range: a number past it is `too large`, below it `too small`
match sbyte.Parse("-128") {
    sbyte n => print(n)
    ParseError e => print(e)
}
match sbyte.Parse("-129") {
    sbyte n => print(n)
    ParseError e => print(e)
}
match byte.Parse("-0") {
    byte n => print(n)
    ParseError e => print(e)
}
match byte.Parse("-1") {
    byte n => print(n)
    ParseError e => print(e)
}
match ushort.Parse("65535") {
    ushort n => print(n)
    ParseError e => print(e)
}
match int.Parse("2147483648") {
    int n => print(n)
    ParseError e => print(e)
}
match long.Parse("-9223372036854775808") {
    long n => print(n)
    ParseError e => print(e)
}
match ulong.Parse("18446744073709551615") {
    ulong n => print(n)
    ParseError e => print(e)
}
match ulong.Parse("18446744073709551616") {
    ulong n => print(n)
    ParseError e => print(e)
}
// a byte the form does not take is read before the range, whitespace alone is `empty`, and a sign with no digits is
// `invalid digit`
match long.Parse("99999999999999999999x") {
    long n => print(n)
    ParseError e => print(e)
}
match int.Parse("\t\r\n") {
    int n => print(n)
    ParseError e => print(e)
}
match long.Parse("-") {
    long n => print(n)
    ParseError e => print(e)
}
match long.Parse("+") {
    long n => print(n)
    ParseError e => print(e)
}
// a NUL is no whitespace, where .NET's `Parse` takes NUL characters after the digits
match int.Parse("5\0") {
    int n => print(n)
    ParseError e => print(e)
}
// whitespace stands before the sign and after the digits alone
match int.Parse("- 5") {
    int n => print(n)
    ParseError e => print(e)
}
```

Case: [strings/parse-floating.kz](../corpus/strings/parse-floating.kz)
```kurz
void ShowDouble(string s) {
    match double.Parse(s) {
        double d => print(d)
        ParseError e => print(e)
    }
}

void ShowFloat(string s) {
    match float.Parse(s) {
        float f => print(f)
        ParseError e => print(e)
    }
}

// a `,` after the first digit, as many as stand, and none before it
ShowDouble("1,")
ShowDouble("1,,2")
ShowDouble(",5")
// a point with a digit beside it, and an exponent with a digit after its sign
ShowDouble("1.e5")
ShowDouble(".")
ShowDouble("1e")
// a sign before the words, and no `Inf`
ShowDouble("-NaN")
ShowDouble("Inf")
// a NUL after the number, as Rust reads it
ShowDouble("1.5\0")
// below the smallest `double` a zero with the sign, and the nearest `double`, ties to the even one
ShowDouble("-1e-999")
ShowDouble("2.4703282292062327e-324")
ShowDouble("2.4703282292062328e-324")
ShowDouble("9007199254740993")
ShowDouble("-1e999")
// a `float` is rounded once, from the digits: the last number stands just above a halfway point of two `float` values,
// and its nearest `double` is that point
ShowFloat("16777217")
ShowFloat("3.4028236e38")
ShowFloat("1.00000005960464477539062501")
// the halfway point 1 + 2^-53 ties to the even `double`, and a digit that is not 0 past the 768th rounds it up
mut digits = "1.00000000000000011102230246251565404236316680908203125"
ShowDouble(digits)
for i in 0..<746 {
    digits = "{digits}0"
}

ShowDouble("{digits}1")
```

Case: [strings/parse-decimal.kz](../corpus/strings/parse-decimal.kz)
```kurz
void ShowDecimal(string s) {
    match decimal.Parse(s) {
        decimal m => print(m)
        ParseError e => print(e)
    }
}

// a zero read with a sign keeps it
ShowDecimal("-0.00")
// past 28 places the number rounds half to even, every digit after the cut counted
ShowDecimal("0.00000000000000000000000000015")
ShowDecimal("0.00000000000000000000000000005")
ShowDecimal("1.0000000000000000000000000000500001")
// past 29 digits the digits that fit, rounded
ShowDecimal("7922816251426433759354395033.55")
// the range is held after the rounding
ShowDecimal("79228162514264337593543950335.4")
ShowDecimal("79228162514264337593543950335.5")
ShowDecimal("-79228162514264337593543950335.5")
ShowDecimal("1,000.5")
```

Case: [strings/parse-error-redeclared.kz](../corpus/strings/parse-error-redeclared.kz)
```kurz
data ParseError(string Input)

print(1)
```

### X8 (decided, §12) Sorting a list

A list's calls that asked it something, `Select`, `OrderBy`, `ForEach`, `Sum`, `Min`, `Max`, `Any`, `All` and `Aggregate`, stood in a rule X12 of this chapter.
They went for the one form of every query (§12), which chapter 24 holds.

`xs.Sort()` sorts a list in place and stable, for the item types `<` orders and their nullable forms (below); `xs.SortBy(x => key)` sorts it by
a key of such a type; `xs.SortUnstable()` sorts it without the buffer of the stable sort, as Rust's `sort`, `sort_by_key` and `sort_unstable`.
Each changes the list and takes it through a `mut` variable, or a `mut` field of an instance (K2), as `Add` does (M5) (§12). A list of `double`
or `float` values sorts as C#'s `double.CompareTo` orders them: NaN first, `-0` equal to `0`, so that the stable sort keeps the order of `-0`
and `0` (§12). A buffer the system refuses, the keys `SortBy` keeps among them, raises `allocation-failed`, as a list's growth does (M9)
*(assumed, §12)*. The buffer of a list of more than 20 strings is 16 bytes for each of them, in which the sort keeps the first bytes that tell
them apart, so that most steps read no string (§12). `SortBy` counts keys that are whole numbers and lie less far apart than the list has
items, a length, an age or a month for example, and compares none of them; for this it takes a second block, of the size of the items and 4
bytes for each number from the lowest key to the highest. String keys take 32 bytes for each item, 16 of them for the first bytes that tell the
keys apart, as the sort of strings does (§12, for the memory of both) *(assumed, §12: how near the keys of the first lie)*. `SortBy` calls its
key once for each item and keeps the keys beside the list while it sorts, as C#'s `OrderBy` and Rust's `sort_by_cached_key` (§12), in the order
of the list, one call for a list of one item and none for an empty one *(assumed, §12)*. The key is the argument `keySelector`, the name C#'s
`OrderBy` gives it, a lambda or a function value of one item *(assumed, §12)*. A `SortBy` with no key, with two, with a key of another name or
with a lambda of another count of parameters than one is `argument-mismatch`, as a call that fits no form is (D11), and every other key that is
no function of one item, `xs.SortBy(1)`, a function value of another parameter type or count among them, or a function that gives nothing, is
`type-mismatch`, as an argument of a type its parameter does not take is (F11) (§12). A sort of the values of an enum that numbers none, as
items or as keys, is `enum-number`, as `<` on two of them is (D20) (§12), and so is a sort of the values of its nullable form, as items or as
keys *(assumed, §12)*; a sort on any other item type or key type `<` does not order, a nullable form of one it orders aside, is
`type-mismatch`, as `<` on two values of that type is (T18) *(assumed, §12)*. A list of nullable items, and a nullable key, sort with `null`
before every value, as C#'s `Comparer<T>.Default` and Rust's ordering of `Option`, though `<` takes no nullable operand (§12). A key that
changes the list it sorts, through an instance whose field holds the list (K2), leaves its change standing, and the sort of the list as it was
read is dropped (§12). C#'s `List.Sort` does the same where a comparer assigns the field another list: it sorts the list it read. Where a
comparer adds to the list, C#'s result depends on the list's capacity, the items it read sorted where the add finds room in their block and not
where it moves them to a new one (§12, .NET 10's `List<T>.Sort`, run 2026-11-03); Kurz drops the sort as for any change. Every key is made over
the items of the list as it was read *(assumed, §12)*. The list counts as changed where the field holds another list than the one read once the
keys are made, whatever items that list holds: a field assigned the list it held, or given it back, is unchanged and sorted (§12). The sort
holds the list as it was read while the keys are made, so a key's write into the list through the field, an `Add`, is not seen in the list the
sort read, as a later change on one side is not seen on the other (M3): the field then holds another list, and the sort is dropped, as the case
`sortby-key-adds-to-list.kz` below shows. Where a key gives a field on the way to the list another instance, `h.B.Items.SortBy(x => h.Swap(x))`
with a `Swap` that assigns `B`, the field read after the keys and written with the sort is the one of the instance read before them, which that
read holds to the end of its statement (R3), as C# evaluates a call's receiver once, before the call: the instance read has its list sorted,
and the new one keeps its own *(assumed, §12)*.

Case: [strings/sort.kz](../corpus/strings/sort.kz)
```kurz
data Person(string Name, int Age)

mut xs = [3, 1, 2]
xs.Sort()
print(xs)
// strings sort ordinal (T32): an upper-case letter before every lower-case one
mut words = ["pear", "Fig", "apple", "fig"]
words.Sort()
print(words)
mut people = [Person("Ann", 31), Person("Bo", 28), Person("Cy", 31), Person("Di", 28)]
people.SortBy(p => p.Age)
for p in people {
    print(p.Name)
}
mut ys = [3, 1, 2]
ys.SortUnstable()
print(ys)
// NaN first, and 0 before -0 as they stood, since the two are equal
double z = 0.0
mut ds = [2.5, z / z, 0.0, 1.0, -0.0]
ds.Sort()
print(ds)
```

Case: [strings/sort-without-mut.kz](../corpus/strings/sort-without-mut.kz)
```kurz
xs = [3, 1, 2]
xs.Sort()
print(xs)
```

Case: [strings/sort-by-key-once.kz](../corpus/strings/sort-by-key-once.kz)
```kurz
int Key(int x) {
    print("key {x}")
    return x
}

// the key is made once for each item, in the order of the list, and not at each comparison
mut xs = [3, 1, 2]
xs.SortBy(x => Key(x))
print(xs)
// a list of one item makes its one key too, and an empty one none
mut one = [7]
one.SortBy(x => Key(x))
print(one)
mut empty = List<int>()
empty.SortBy(x => Key(x))
```

Case: [strings/sort-strings-alike-at-the-start.kz](../corpus/strings/sort-strings-alike-at-the-start.kz)
```kurz
ulong Drawn(mut ulong state) {
    state = state *% 6364136223846793005UL +% 1442695040888963407UL
    return state >> 33
}

string Repeated(string part, int times) {
    mut text = TextBuilder()
    for i in 0..<times {
        text.Append(part)
    }

    return "{text}"
}

string Made(string shape, mut ulong state) {
    n = Drawn(mut state)
    few = int(n % 5UL)
    most = int(n % 150UL)
    return match shape {
        "short" => "{10000UL + n % 90000UL}".Substring(0, few)
        "addresses" => "https://www.example.com/{n % 1000UL}"
        "folders" => "/home/{few}/project/{(n >> 8) % 9UL}/file{(n >> 16) % 100UL}.kz"
        "few" => "status {few}"
        "nested" => "{Repeated("abcdefg", 22).Substring(0, most)}{(n >> 9) % 4UL}"
        "zero bytes" => "ab{Repeated("\0", few * 3)}{"x".Substring(0, int((n >> 8) % 2UL))}"
        else => "{Repeated("ä", few)}{Repeated("€", int((n >> 8) % 3UL))}{Repeated("z", int((n >> 16) % 9UL))}"
    }
}

// how many lists of the shape are not sorted as comparing their strings sorts them
int Wrong(string shape) {
    mut wrong = 0
    mut state = 7UL
    for count in [20, 21, 22, 64, 256, 257, 1500] {
        mut xs = List<string>()
        for i in 0..<count {
            xs.Add(Made(shape, mut state))
        }

        mut ys = xs
        xs.Sort()
        ys.SortUnstable()
        mut falls = 0
        for i in 1..<count {
            if xs[i] < xs[i - 1] {
                falls = falls + 1
            }
        }

        if falls > 0 || xs != ys {
            wrong = wrong + 1
        }
    }

    return wrong
}

for shape in ["short", "addresses", "folders", "few", "nested", "zero bytes", "letters of several bytes"] {
    print("{shape}: {Wrong(shape)} wrong")
}

mut parts = ["b", "ä", "a", "", "aa"]
parts.Sort()
print(parts)
```

Case: [strings/sort-by-text-keys.kz](../corpus/strings/sort-by-text-keys.kz)
```kurz
data Of32(string Name, int At, long Other)

data Of40(string Name, long At, long Other, long Third)

ulong Drawn(mut ulong state) {
    state = state *% 6364136223846793005UL +% 1442695040888963407UL
    return state >> 33
}

string Letters(mut ulong state, int count, int span) {
    mut text = TextBuilder()
    for i in 0..<count {
        at = int(Drawn(mut state) % ulong(span))
        text.Append("abcdefghijklmnopqrstuvwxyz".Substring(at, 1))
    }

    return "{text}"
}

string Repeated(string part, int count) {
    mut text = TextBuilder()
    for i in 0..<count {
        text.Append(part)
    }

    return "{text}"
}

string Made(string kind, int i, int count, mut ulong state) => match kind {
    "names" => Letters(mut state, 1 + int(Drawn(mut state) % 12UL), 26)
    "few names" => "name number {Drawn(mut state) % 5UL}"
    "names of 7 to 9 letters" => Letters(mut state, 7 + int(Drawn(mut state) % 3UL), 2)
    "one beginning" => "https://www.{Letters(mut state, 4, 5)}"
    "alike to a place of their own" => Repeated("a", int(Drawn(mut state) % 200UL))
    "with zeros behind" => "{Letters(mut state, 1, 3)}{Repeated("\0", int(Drawn(mut state) % 9UL))}"
    "one name" => "the one name of all"
    "in order already" => "{1000 + i / 3}"
    else => "{4000 + (count - i) / 3}"
}

// whether the positions stand in the order of their names, those of one name in the order of the list
bool InOrder(List<int> places, List<string> names) {
    for i in 1..<places.Count {
        before = names[places[i - 1]]
        here = names[places[i]]
        if before > here || (before == here && places[i - 1] > places[i]) {
            return false
        }
    }

    return places.Count == names.Count
}

List<string> Names(string kind, int count) {
    mut state = 17UL
    mut out = List<string>()
    for i in 0..<count {
        out.Add(Made(kind, i, count, mut state))
    }

    return out
}

bool Held(string kind) {
    for count in [2, 3, 20, 21, 33, 150, 1000] {
        names = Names(kind, count)
        mut places = List<int>()
        for i in 0..<count {
            places.Add(i)
        }

        places.SortBy(x => names[x])
        if !InOrder(places, names) {
            return false
        }
    }

    return true
}

for kind in ["names", "few names", "names of 7 to 9 letters", "one beginning", "alike to a place of their own", "with zeros behind", "one name", "in order already", "falling"] {
    print("{kind}: {Held(kind)}")
}

all = Names("names of 7 to 9 letters", 700)
mut narrow = List<int>()
mut middle = List<Of32>()
mut wide = List<Of40>()
for i in 0..<700 {
    narrow.Add(i)
    middle.Add(Of32(all[i], i, 1L))
    wide.Add(Of40(all[i], long(i), 1L, 2L))
}

narrow.SortBy(x => all[x])
middle.SortBy(x => x.Name)
wide.SortBy(x => x.Name)
mut second = List<int>()
mut third = List<int>()
for i in 0..<700 {
    second.Add(middle[i].Name == all[middle[i].At] ? middle[i].At : -1)
    third.Add(wide[i].Name == all[int(wide[i].At)] ? int(wide[i].At) : -1)
}

print("items of 4 bytes: {InOrder(narrow, all)}")
print("items of 32 bytes: {InOrder(second, all)}")
print("items of 40 bytes: {InOrder(third, all)}")
mut lines = ["c 1", "b 2", "a 3", "c 4", "b 5"]
lines.SortBy(x => "a long beginning, then {(x.StartsWith("a") ? 3 : x.StartsWith("b") ? 2 : 1)}")
print("a key made anew for each: {lines}")
```

Case: [strings/sort-by-keys-of-few-values.kz](../corpus/strings/sort-by-keys-of-few-values.kz)
```kurz
enum Level {
    Low = -1,
    Mid = 0,
    High = 7
}

data Two(long At, long Other)

data Three(long At, long Other, long Third)

ulong Drawn(mut ulong state) {
    state = state *% 6364136223846793005UL +% 1442695040888963407UL
    return state >> 33
}

// whether the positions stand in the order of their numbers, those of one number in the order of the list
bool InOrder(List<int> places, List<int> numbers) {
    for i in 1..<places.Count {
        before = numbers[places[i - 1]]
        here = numbers[places[i]]
        if before > here || (before == here && places[i - 1] > places[i]) {
            return false
        }
    }

    return places.Count == numbers.Count
}

List<int> Numbers(int count, int least, int span) {
    mut state = 11UL
    mut out = List<int>()
    for i in 0..<count {
        out.Add(least + int(Drawn(mut state) % ulong(span)))
    }

    return out
}

bool Held(string kind) {
    letters = ['a', 'k', 'z', 'ä', 'ö', 'ü', 'ω']
    levels = [Level.Low, Level.Mid, Level.High]
    mut times = [-20ns]
    while times.Count < 40 {
        times.Add(times[times.Count - 1] + 1ns)
    }

    for count in [2, 20, 21, 300, 2000] {
        numbers = match kind {
            "int" => Numbers(count, -9, 19)
            "short" => Numbers(count, -200, 400)
            "byte" => Numbers(count, 100, 156)
            "char" => Numbers(count, 0, 7)
            "enum" => Numbers(count, 0, 3)
            "keys far apart" => Numbers(count, -1000000000, 2000000000)
            else => Numbers(count, 0, 40)
        }
        mut xs = List<int>()
        for i in 0..<count {
            xs.Add(i)
        }

        match kind {
            "short" => xs.SortBy(x => short(numbers[x]))
            "byte" => xs.SortBy(x => byte(numbers[x]))
            "long at its least" => xs.SortBy(x => -9223372036854775807L + long(numbers[x]))
            "ulong past the largest long" => xs.SortBy(x => 9223372036854775790UL + ulong(numbers[x]))
            "the least and the largest long" => xs.SortBy(x => (numbers[x] < 20 ? long.MinValue : long.MaxValue - 40) + long(numbers[x]))
            "char" => xs.SortBy(x => letters[numbers[x]])
            "enum" => xs.SortBy(x => levels[numbers[x]])
            "duration" => xs.SortBy(x => times[numbers[x]])
            else => xs.SortBy(x => numbers[x])
        }
        if !InOrder(xs, numbers) {
            return false
        }
    }

    return true
}

for kind in ["int", "short", "byte", "long at its least", "ulong past the largest long", "char", "enum", "duration", "keys far apart", "the least and the largest long"] {
    print("{kind}: {Held(kind)}")
}

drawn = Numbers(500, 5, 30)
mut longs = List<long>()
mut twos = List<Two>()
mut threes = List<Three>()
for i in 0..<500 {
    longs.Add(long(i))
    twos.Add(Two(long(i), 1L))
    threes.Add(Three(long(i), 1L, 2L))
}

longs.SortBy(x => drawn[int(x)])
twos.SortBy(x => drawn[int(x.At)])
threes.SortBy(x => drawn[int(x.At)])
mut first = List<int>()
mut second = List<int>()
mut third = List<int>()
for i in 0..<500 {
    first.Add(int(longs[i]))
    second.Add(int(twos[i].At))
    third.Add(int(threes[i].At))
}

print("long items: {InOrder(first, drawn)}")
print("items of 16 bytes: {InOrder(second, drawn)}")
print("items of 24 bytes: {InOrder(third, drawn)}")

// more than 20 strings, of which the first two of each length are printed
mut words = List<string>()
for round in 0..<9 {
    words.AddRange(round == 0 ? ["ccc", "a", "bb"] : round == 1 ? ["d", "fff", "ee"] : ["g", "hh", "iii"])
}

words.SortBy(w => w.Bytes.Count)
print("strings by their length: {[words[0], words[1], words[9], words[10], words[18], words[19]]}")
mut rising = List<int>()
for i in 0..<100 {
    rising.Add(i)
}

rising.SortBy(x => x / 7)
print("in order already: {InOrder(rising, rising)}")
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

Case: [strings/sortby-key-replaces-list.kz](../corpus/strings/sortby-key-replaces-list.kz)
```kurz
class Bag(mut List<int> Items) {
    pub int Reset(int x) {
        Items = [0]
        return x
    }
}

// a key that replaces the list: the change stands, and the sort of the list it read is dropped
b = Bag([3, 1, 2])
b.Items.SortBy(x => b.Reset(x))
print(b.Items)
// a list of one item makes its one key too, and its change stands
one = Bag([7])
one.Items.SortBy(x => one.Reset(x))
print(one.Items)
// a key that changes nothing sorts
d = Bag([3, 1, 2])
d.Items.SortBy(x => x)
print(d.Items)
```

Case: [strings/sortby-key-adds-to-list.kz](../corpus/strings/sortby-key-adds-to-list.kz)
```kurz
class Bag(mut List<int> Items) {
    pub int Push(int x) {
        Items.Add(x * 10)
        return x
    }
}

// a key that adds to the list: the adds stand, and the list is not sorted
c = Bag([3, 1, 2])
c.Items.SortBy(x => c.Push(x))
print(c.Items)
// a key that changes nothing sorts
d = Bag([3, 1, 2])
d.Items.SortBy(x => x)
print(d.Items)
```

Case: [strings/sortby-key-assigns-same-list.kz](../corpus/strings/sortby-key-assigns-same-list.kz)
```kurz
class Bag(mut List<int> Items) {
    pub int Equal(int x) {
        Items = [3, 1, 2]
        return x
    }

    pub int Same(int x) {
        Items = Items
        return x
    }

    pub int Restore(int x) {
        saved = Items
        Items.Add(9)
        Items = saved
        return x
    }
}

// another list with the same items is a change: it stands, and the sort of the list it read is dropped
b = Bag([3, 1, 2])
b.Items.SortBy(x => b.Equal(x))
print(b.Items)
// the list the field holds, assigned to it, is no change, and the list is sorted
c = Bag([3, 1, 2])
c.Items.SortBy(x => c.Same(x))
print(c.Items)
// nor is the list given back after an add, which copied it
d = Bag([3, 1, 2])
d.Items.SortBy(x => d.Restore(x))
print(d.Items)
```

Case: [strings/sortby-key-replaces-instance.kz](../corpus/strings/sortby-key-replaces-instance.kz)
```kurz
class Bag(mut List<int> Items)

class Holder(mut Bag B) {
    pub int Swap(int x) {
        B = Bag([0])
        return x
    }
}

// a key that gives the field on the way to the list another instance: the instance read has its list sorted, and the new one keeps its own
h = Holder(Bag([3, 1, 2]))
old = h.B
h.B.Items.SortBy(x => h.Swap(x))
print(old.Items)
print(h.B.Items)
```

Case: [strings/sort-of-bools.kz](../corpus/strings/sort-of-bools.kz)
```kurz
mut xs = [true, false]
xs.Sort()
print(xs)
```

Case: [strings/sort-of-enums-without-numbers.kz](../corpus/strings/sort-of-enums-without-numbers.kz)
```kurz
enum Plan { Free, Pro }
mut plans = [Plan.Pro, Plan.Free]
plans.Sort()
print(plans)
```

Case: [strings/sort-of-nullables.kz](../corpus/strings/sort-of-nullables.kz)
```kurz
data Person(string Name, int? Age)

// `null` before every value, as C# and Rust order it
mut List<int?> xs = [3, null, 1, null]
xs.Sort()
print(xs)
mut people = [Person("Ann", 31), Person("Bo", 40), Person("Cy", null)]
people.SortBy(p => p.Age)
for p in people {
    print(p.Name)
}
```

Case: [strings/sort-of-ordered-items.kz](../corpus/strings/sort-of-ordered-items.kz)
```kurz
enum Level { High = 5, Low = -1, Mid = 0 }
data Person(string Name, string? Nick)

// an enum that numbers its values sorts by its numbers, not by its places (D18)
mut levels = [Level.High, Level.Low, Level.Mid]
levels.Sort()
print(levels)
mut letters = ['c', 'A', 'b']
letters.SortUnstable()
print(letters)
mut waits = [1h, 1s, 1min]
waits.Sort()
print(waits)
mut longs = [3000000000L, -1L, 2L]
longs.Sort()
print(longs)
float zero = float(0.0)
mut floats = [float(2.0), zero / zero, float(-1.5)]
floats.Sort()
print(floats)
mut List<string?> names = ["b", null, "a"]
names.Sort()
print(names)
mut people = [Person("Ann", "z"), Person("Bo", null), Person("Cy", "a")]
people.SortBy(p => p.Nick)
for p in people {
    print(p.Name)
}
```

Case: [strings/sort-by-two-keys.kz](../corpus/strings/sort-by-two-keys.kz)
```kurz
mut xs = [3, 1, 2]
xs.SortBy(x => x, x => -x)
print(xs)
```

### X9 (decided, §12) Searching and growing a list

`xs.IndexOf(item)` is the position of the first item equal to `item` (D3), an `int?` as in X1; `xs.IndexOf(run)`,
taking a list, is the position of the first run of items equal to the items of `run`, as C#'s
`MemoryExtensions.IndexOf` takes a span, an empty `run` found at the position 0; and `xs.AddRange(other)` appends the
items of `other`, as C#'s `List.AddRange` (§12). `xs.Reverse()` reverses a list in place, as C#'s `List.Reverse` and
Rust's `reverse`. `AddRange` and `Reverse` change the list and take it through a `mut` variable (M5) *(assumed, §12:
`Reverse`, a default of the question, and the empty `run`)*. `xs.AddRange(xs)` appends the items the list held before
the call, so that the list is followed by a copy of itself, as C#'s `List.AddRange` appends a list to itself:
`AddRange` stores the items of its argument before the list changes, and takes `Add`'s exception (M7; §4).

Case: [strings/list-search.kz](../corpus/strings/list-search.kz)
```kurz
// a request's head ends at the first empty line: 14 bytes of the request line, its line break, 7 of the header
b = "GET / HTTP/1.1\r\nHost: a\r\n\r\nbody".Bytes
print(b.IndexOf("\r\n\r\n".Bytes))
// `IndexOf` takes an item or a run, so a literal keeps its own type, `int`, and `byte(13)` is the item (F14)
print(b.IndexOf(byte(13)))
print(b.IndexOf("xyz".Bytes))
xs = [1, 2, 3, 2, 3]
print(xs.IndexOf([2, 3]))
print(xs.IndexOf(List<int>()))
mut ys = [1]
ys.AddRange([2, 3])
print(ys)
ys.Reverse()
print(ys)
```

Case: [strings/list-search-long.kz](../corpus/strings/list-search-long.kz)
```kurz
// a list of 64 bytes or more is searched many items at a time, and gives the first place a walk over its items finds: at every place
// of lists of up to 70 numbers, `char`s and bytes, with an equal item at each place behind it, and nowhere
int Wrong(int count) {
    mut shorts = List<short>()
    mut ints = List<int>()
    mut longs = List<long>()
    mut chars = List<char>()
    mut bytes = Bytes()
    for i in 0..<count {
        shorts.Add(short(i % 7))
        ints.Add(i % 7)
        longs.Add(4294967305L) // 9 in its lower half
        chars.Add('a')
        bytes.Add(byte(i % 7))
    }

    mut wrong = 0
    for back in 0..count {
        at = count - back
        if at < count {
            shorts[at] = short(9)
            ints[at] = 9
            longs[at] = 9
            chars[at] = 'ä'
            bytes[at] = byte(9)
        }

        first = at < count ? at : -1
        for found in [shorts.IndexOf(short(9)), ints.IndexOf(9), longs.IndexOf(9), chars.IndexOf('ä'), bytes.IndexOf(byte(9))] {
            if (found ?? -1) != first {
                wrong = wrong + 1
            }
        }

        if longs.Contains(9) != (at < count) || shorts.Contains(short(9)) != (at < count) {
            wrong = wrong + 1
        }
    }

    return wrong
}

mut searches = 0
mut others = 0
for count in 0..70 {
    searches = searches + 5 * (count + 1)
    others = others + Wrong(count)
}

print("{searches} searches, {others} wrong")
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

`IndexOf` has two forms, so that a literal argument keeps its own type (F14), and one that fits neither is
`argument-mismatch` (F13); items of a type `==` does not take give `type-mismatch`, as `==` on two such lists
does (M9).

Case: [strings/index-of-int-literal.kz](../corpus/strings/index-of-int-literal.kz)
```kurz
// `IndexOf` has two forms, so the literal keeps its own type, `int`, which fits neither (F14)
b = "ab".Bytes
print(b.IndexOf(97))
```

Case: [strings/index-of-functions.kz](../corpus/strings/index-of-functions.kz)
```kurz
mut fs = List<() => int>()
fs.Add(() => 1)
print(fs.IndexOf(() => 1))
```

Case: [strings/add-range-self.kz](../corpus/strings/add-range-self.kz)
```kurz
mut xs = [1, 2]
xs.AddRange(xs)
print(xs)
```

Case: [strings/add-range-without-mut.kz](../corpus/strings/add-range-without-mut.kz)
```kurz
xs = [1]
xs.AddRange([2])
print(xs)
```

### X14 (decided, §12) Whether a list holds an item

`xs.Contains(item)` is whether an item of `xs` equals `item`, a `bool`, as C#'s `List<T>.Contains(T item)`
(§12), by the `==` that `IndexOf` compares by (X9): a `data` value by its content (D3), a nullable item as
N10 lifts `==`, so that `null` is found in a list of a nullable type that holds a null item, and a
`double` or a `float` by IEEE's `==`, so that `Contains` finds no NaN, whatever the list holds, as Rust's
`contains` finds none, where C#'s `Contains` finds NaN by `Equals`. `Contains` has one form, so that a
literal argument takes the item's type (F14), `b.Contains(13)` on a `Bytes` among them; `null` beside a
list of a type that is not nullable is `type-mismatch`, as `s == null` beside a `string` is (N6), and
items of a type `==` does not take give `type-mismatch`, as `IndexOf`'s do (X9) *(assumed, §12: the
`type-mismatch` and the `null`; one form, as C#'s; and
NaN by `==`)*. Items whose `==` the build
does not read, of a type parameter among them, are `not supported`, as `==` on two of them is, and an
argument of another type than the item's converts as an argument to a parameter of the item's type does,
so that a `string?` beside a `List<string>` is `nullable-unchecked` (N2) and a `long` beside a `List<int>`
`narrowing-conversion` (T7) *(assumed, §12: the readings of the build)*.

Case: [strings/list-contains.kz](../corpus/strings/list-contains.kz)
```kurz
data P(int X, string Y)

xs = ["a", "b"]
print(xs.Contains("a"))
print(xs.Contains(item: "c"))
// a null item is found by `null`, a value by its own (N10)
List<string?> ys = ["a", null]
print(ys.Contains(null))
print(ys.Contains("b"))
// one form, so the literal takes the item's type, `byte` (F14)
b = "ab\r".Bytes
print(b.Contains(13))
print(b.Contains(10))
// a `data` value by its content (D3), and a list of lists by its items
ps = [P(1, "a")]
print(ps.Contains(P(1, "a")))
grid = [[1], [2]]
print(grid.Contains([2]))
// NaN is unequal to itself, so `Contains` finds none, though the list holds one, and `-0.0 == 0.0`
double z = 0.0
nan = z / z
ds = [nan, -z]
print(ds.Contains(nan))
print(ds.Contains(z))
// 100 items of `int`, which the standard library's search of their width searches
mut many = List<int>()
for i in 0..<100 {
    many.Add(i)
}

print(many.Contains(99))
print(many.Contains(100))
print(List<int>().Contains(0))
```

Case: [strings/contains-functions.kz](../corpus/strings/contains-functions.kz)
```kurz
mut fs = List<() => int>()
fs.Add(() => 1)
print(fs.Contains(() => 1))
```

Case: [strings/contains-null.kz](../corpus/strings/contains-null.kz)
```kurz
// `null` beside a list of a type that is not nullable, as `s == null` beside a `string` (N6)
xs = ["a"]
print(xs.Contains(null))
```

Case: [strings/contains-nullable-argument.kz](../corpus/strings/contains-nullable-argument.kz)
```kurz
string? Find(bool b) => b ? "a" : null

// the argument converts as an argument to a parameter of the item's type does, and a `string?` is no `string` (N2)
xs = ["a", "b"]
s = Find(true)
print(xs.Contains(s))
```

Case: [strings/list-contains-long.kz](../corpus/strings/list-contains-long.kz)
```kurz
// an argument of another type than the item's converts as an argument to the item's type does, and a `long` narrows to an `int`
// only through a conversion (T7)
xs = [1, 2]
long n = 1
print(xs.Contains(n))
```

### X10 (decided, §12) Where the error line of `not-char-boundary` names the position

The position of the cut stands on the line below the error line, where the text of a `throw` stands
(O6): `error: not-char-boundary at a.kz:5:`, then `byte 2 is inside a code point` (§12). The error
line ends with a colon, as the line of a `throw` does *(assumed, §12)*.

No case: a case pins the id and the line of the error (E3), and no case reads the lines below it.

### X11 (decided, §12) Inserting and removing an item

`xs.Insert(index, item)` puts `item` at the position `index` and moves the items from there one place on,
and `xs.RemoveAt(index)` takes the item at `index` out of the list, moves the items after it one place
back and gives the item, as C#'s `List.Insert` and `List.RemoveAt` name them and as Rust's `Vec::insert`
and `Vec::remove` work; `Insert` at `Count` appends the item, as `Add` does (§12). The item `RemoveAt`
gives may be dropped, as the map's `Remove` gives one (M9), and both take the list through a `mut`
variable (M5) *(assumed, §12)*. Their parameters are `int index` and `item`, as C#'s are, an index of
another type widened or refused as for any `int` parameter (T7), and a `Bytes` has both, as it has the
list's other members *(assumed, §12)*.

Case: [strings/list-insert-remove-at.kz](../corpus/strings/list-insert-remove-at.kz)
```kurz
mut xs = [1, 2, 4]
xs.Insert(2, 3)
print(xs)
// at `Count`, `Insert` appends
xs.Insert(4, 5)
print(xs)
xs.Insert(0, 0)
print(xs)
// `RemoveAt` gives the item it takes out, the first and then the last
print(xs.RemoveAt(0))
print(xs.RemoveAt(4))
// the item it gives may be dropped
xs.RemoveAt(1)
print(xs)
mut names = List<string>()
names.Insert(0, "a")
print(names)
mut b = "ac".Bytes
b.Insert(1, byte(98))
print(b)
```

A list whose storage another value holds is copied first, as a write copies it (M3; §12).
`Insert` stores its item before the list changes, as `Add` and `AddRange` store first (M7), so
that `xs.Insert(0, xs[1])` puts the second item before the first *(assumed, §12)*.

Case: [strings/list-insert-shared.kz](../corpus/strings/list-insert-shared.kz)
```kurz
mut xs = [1, 2]
ys = xs
// the item is read before the list changes, and the list another value holds is copied first
xs.Insert(0, xs[1])
print(xs)
print(ys)
mut zs = ys
print(zs.RemoveAt(1))
print(ys)
print(zs)
```

An index outside the list raises `index-out-of-range`, as a list's index does (M9; §12):
for `Insert` an index below 0 or past `Count`, for `RemoveAt` an index below 0 or at `Count` or past it
*(assumed, §12: below 0, and `Count` for `RemoveAt`, as C# throws and Rust panics there)*. The arguments
are read in the order written, as every call reads them (F12), and the index is then checked before the list
is copied or grows, so that an `Insert` or a `RemoveAt` outside the list leaves it, and every value that
shares its block, as it was, and an `Insert` past the largest `int` of items raises `allocation-failed`, as
`Add` does (M9) *(assumed, §12)*.

Case: [strings/list-insert-argument-order.kz](../corpus/strings/list-insert-argument-order.kz)
```kurz
string Item() {
    print("item")
    return "b"
}

mut xs = ["a"]
// the arguments are read in the order written, and the index is checked after them
xs.Insert(5, Item())
print(xs)
```

Case: [strings/list-insert-below-zero.kz](../corpus/strings/list-insert-below-zero.kz)
```kurz
mut xs = [1, 2]
xs.Insert(0, 0)
xs.Insert(-1, 9)
print(xs)
```

Case: [strings/list-insert-past-count.kz](../corpus/strings/list-insert-past-count.kz)
```kurz
mut xs = [1, 2]
// at `Count` the item is appended; one past it is outside the list
xs.Insert(2, 3)
xs.Insert(4, 9)
print(xs)
```

Case: [strings/list-remove-at-below-zero.kz](../corpus/strings/list-remove-at-below-zero.kz)
```kurz
mut xs = [1, 2]
print(xs.RemoveAt(1))
print(xs.RemoveAt(-1))
```

Case: [strings/list-remove-at-count.kz](../corpus/strings/list-remove-at-count.kz)
```kurz
mut xs = [1, 2]
print(xs.RemoveAt(1))
// the last item is at `Count - 1`; `Count` is outside the list
print(xs.RemoveAt(1))
```

On a list no `mut` variable holds, each is `mut-required`, as `Add` is (M5) *(assumed, §12)*.

Case: [strings/list-insert-without-mut.kz](../corpus/strings/list-insert-without-mut.kz)
```kurz
xs = [1]
xs.Insert(0, 2)
print(xs)
```

Case: [strings/list-remove-at-without-mut.kz](../corpus/strings/list-remove-at-without-mut.kz)
```kurz
xs = [1]
print(xs.RemoveAt(0))
```

### X17 (decided, §12) A whole number in a list of bytes

`row.AddLittleEndian(n)` puts the bytes of the whole number `n` after the items of the list of bytes
`row`, the lowest first, and `row.AddBigEndian(n)` the highest first. `long.FromLittleEndian(row, at)`
and `long.FromBigEndian(row, at)` give the `long` whose bytes stand in `row` from the position `at` on.
`n` is of one of the six types of whole numbers wider than a byte, `short`, `ushort`, `int`, `uint`,
`long` and `ulong`, each of which has the two functions, and its type says how many bytes it has (§12).
So `row.AddLittleEndian(3)` puts four bytes there, since a literal without a suffix is an `int` where
it fits one (L10).

Case: [strings/bytes-endian.kz](../corpus/strings/bytes-endian.kz)
```kurz
// an `int` is four bytes, the lowest first or the highest first
mut row = Bytes()
row.AddLittleEndian(16909060)
print(row)
row.AddBigEndian(16909060)
print(row)

// the number's type says how many bytes it adds
mut two = Bytes()
two.AddLittleEndian(short(-2))
two.AddBigEndian(ushort(65534))
print(two)
row.AddLittleEndian(uint(7))
row.AddBigEndian(-5000000000L)
row.AddLittleEndian(1.5.Bits)
print(row.Count)

// read back from a place in the list, in the order they were put there or in the other one
print(int.FromLittleEndian(row, 0))
print(int.FromBigEndian(row, 4))
print(int.FromBigEndian(row, 0))
print(short.FromLittleEndian(two, 0))
print(ushort.FromBigEndian(two, 2))
print(long.FromBigEndian(row, 12))
print(double.FromBits(ulong.FromLittleEndian(row, 20)))
```

Both methods work on the list as `Add` does (M9): they take it through a `mut` variable, else
`mut-required` (M5), a list whose storage another value holds is copied first (M3), the number is
read before the list changes, and past the largest `int` of bytes the process ends with
`allocation-failed` *(assumed, §12)*.

Case: [strings/bytes-endian-shared.kz](../corpus/strings/bytes-endian-shared.kz)
```kurz
// a list whose storage another value holds is copied first
first = "a".Bytes
mut second = first
second.AddLittleEndian(short(2))
print(first)
print(second)

// the number is read before the list changes, and `Bytes` is a list of `byte`
second.AddLittleEndian(second.Count)
print(second)
mut bytes = List<byte>()
bytes.AddBigEndian(7U)
print(bytes)
```

Case: [strings/bytes-endian-without-mut.kz](../corpus/strings/bytes-endian-without-mut.kz)
```kurz
row = "a".Bytes
row.AddLittleEndian(1)
print(row)
```

An argument of another type is `argument-mismatch`, a `byte` among them, whose one byte has no order
and goes by `Add`, and a `double`, which goes by its bits (T41). A list whose items are no bytes has
none of the two methods, `unknown-name` (V10) *(assumed, §12)*.

Case: [strings/bytes-endian-byte.kz](../corpus/strings/bytes-endian-byte.kz)
```kurz
mut row = Bytes()
row.Add(1)
// one byte has no order: `Add` takes it
row.AddLittleEndian(byte(1))
print(row)
```

Case: [strings/bytes-endian-other-list.kz](../corpus/strings/bytes-endian-other-list.kz)
```kurz
mut xs = List<int>()
// a list of other items has no such member
xs.AddLittleEndian(1)
print(xs)
```

A read that the list does not hold whole raises `index-out-of-range`, as `row[i]` does (M9; §12),
and so does a position below 0, in every build *(assumed, §12)*. The parameters are
`bytes` and `at`, and that of the two methods is `value`; the read takes a list of bytes and no string,
whose bytes `text.Bytes` gives *(assumed, §12)*.

Case: [strings/bytes-endian-past-count.kz](../corpus/strings/bytes-endian-past-count.kz)
```kurz
mut row = Bytes()
row.AddLittleEndian(5L)
print(long.FromLittleEndian(row, 0))
// the last seven bytes hold no `long`
print(long.FromLittleEndian(row, 1))
```

Case: [strings/bytes-endian-below-zero.kz](../corpus/strings/bytes-endian-below-zero.kz)
```kurz
mut row = Bytes()
row.AddBigEndian(5L)
print(int.FromBigEndian(row, 4))
print(int.FromBigEndian(row, -1))
```

### X13 (decided, §12) A format in a hole

A hole of an interpolated string takes a format after a colon, `{x:F2}`, `{n:D3}`, `{n:N0}`, `{n:X}`, as C# writes one (§12). A format is one of
the letters `D`, `E`, `F`, `G`, `N`, `P` and `X`, so that .NET's `R` and `B` stand outside
them, as `C` does, which needs a culture (§12), with a
precision of 0 to 99 digits after it or none (§12), in either case, `x` and `e` writing lower-case digits and exponent *(assumed, §12)*. It
writes what .NET 10 writes for that format with its invariant culture, the digits grouped by three with `,` and `.` before the decimals (§12,
measured on 2026-11-29, and on .NET 10.0.15) *(assumed, §12: `P` as that culture writes it, `12.50 %`)*: a `double` or a
`float` is formatted from its exact value, a tie at the cut going to the even digit, and a `decimal` or an integer takes a tie away from zero
(§12); `X` writes the bits of the value's own type; and `G` with no precision writes .NET 10's text, as .NET 10.0.15 writes it (§12; measured again
on 2026-12-02 with .NET 10.0.15 and with this build, identical for every value): for a `double`, the shortest digits that read back as the value,
in full where the decimal exponent of its first digit is from -4 to 16, `0.0001`, `10000000000000000` for `1e16` and `12345678901234568`, and
otherwise one digit, a point and the rest of the digits where there are more, then `E`, the exponent's sign, `+` or `-`, and at least two digits of
the exponent, `1E+17`, `1.2345678901234568E+17`, `1E-05`, `1.234E-05`, `1E+100` and `-2E+20`; and where a patch's text does not read back as the
value, as .NET 10.0.13 and 10.0.14 wrote 2^-958 and 2^-25, the shortest digits that do, as the text of a `double` does (A14) *(assumed, §12)*. A
format of a `decimal` keeps the sign of a result whose digits are all zero, `-0.001m` with `F2` as `-0.00`, as a `double`'s format does (§12).
The build says `not supported` to a format in a hole of a `const assert`'s text (T37), which it makes while the program compiles, "a format in a
hole of the text of a `const assert`, `D3`, which the build writes when the program runs (X13, T37)", as `compiler/README.md` lists among its
limits *(assumed, §12: a limit of the build)*.

Case: [strings/format-numbers.kz](../corpus/strings/format-numbers.kz)
```kurz
// a letter, then the count of digits it writes or none: groups of three with `,`, hexadecimal, lower case with a lower-case letter
n = 1234567
neg = -1234567
print("{n:N0}|{n:X8}|{neg:x}|{neg:E2}|{n:D9}|{neg:P0}")
// a `double` rounds its exact value, a tie to the even digit: 2.5 to 2, 0.125 to 0.12, and 2.675, a little less than 2.675, to 2.67
d = 2.5
e = 0.125
f = 2.675
print("{d:F0}|{e:F2}|{f:F2}|{d:E3}|{e:P1}")
// a `decimal` rounds a tie away from zero, and `G` without a count keeps its trailing zeros
m = 2.5m
k = 0.125m
z = 1.230m
print("{m:F0}|{k:F2}|{z:G}|{z:G0}|{m:N3}")
// a negative value whose digits round to zero keeps its sign, a `decimal` as a `double`
small = -0.001m
tiny = -0.001
print("{small:F2}|{tiny:F2}")
// `G` without a count writes .NET 10's text, a `double` in full up to 17 places before the point and with an exponent past them,
// and where that text does not read back as the value, the shortest digits that do
big = 1e16
bigger = 123456789012345678.0
print("{big:G}|{bigger:G}")
// `G` with a count writes at most that many digits, and `g` as `G` with a lower-case exponent
third = 1.0 / 3.0
print("{third:G5}|{third:g3}")
float h = 2.5
print("{h:F0}|{h:E1}")
// `X` writes the bits of the type's own width
sbyte s = -1
byte b = 255
print("{s:X}|{b:X4}|{s:D3}")
```

A format on a nullable number writes `null` where the value is null, as the hole without a format
writes it (A4), and the format otherwise (§12).

Case: [strings/format-nullable.kz](../corpus/strings/format-nullable.kz)
```kurz
// a nullable number writes `null` where it is null, as its hole without a format writes it, and its format otherwise
int? a = 5
int? b = null
double? c = 2.5
double? d = null
print("{a:D3}|{b:D3}|{c:F2}|{d:E1}")
```

The format of a hole runs from its first `:` token outside the hole's parentheses, brackets and braces to the hole's end, so that `{xs[i]:D3}` and `{F(a:
1):X}` take a format, a `:` in a string or a char literal, `{c == ':'}`, is a part of the literal's token and starts none, and a conditional in a hole stands
in parentheses, `{(c ? a : b)}`, or inside a call's, an index's or a list's brackets, `{f(c ? a : b)}`, one that is the hole's whole expression being `syntax`
(T40) *(assumed, §12)*. In a hole of a log call's template (P2) the message takes the format and the field the value's own text (§12).

A text after the colon that is no format is the compile error `unknown-format`, and a format on a value that is neither a number
nor a nullable number, or `D` or `X` on a number or a nullable number whose number is no integer, is the compile error
`format-mismatch` (§12) *(assumed, §12: the two ids and what each covers)*. A hole whose format is none and whose
value takes no format is `unknown-format` alone, as E1 puts an unknown name before the fit of an argument (§12). Each stands at
the line of the hole, which closes on the line it opens on (E4), so that its format and its value stand on that line too
*(assumed, §12: E1's smallest part that is wrong, the build's reading)*.

Case: [strings/format-precision-too-large.kz](../corpus/strings/format-precision-too-large.kz)
```kurz
n = 5
// a count of 0 to 99 digits
print("{n:F100}")
```

Case: [strings/format-letter-unknown.kz](../corpus/strings/format-letter-unknown.kz)
```kurz
n = 5
// `C` writes a currency, which takes a culture, and Kurz has none
print("{n:C}")
```

Case: [strings/format-not-a-number.kz](../corpus/strings/format-not-a-number.kz)
```kurz
name = "Ann"
print("{name:F2}")
```

Case: [strings/format-d-on-double.kz](../corpus/strings/format-d-on-double.kz)
```kurz
d = 2.5
print("{d:D}")
```

Case: [strings/format-unknown-on-text.kz](../corpus/strings/format-unknown-on-text.kz)
```kurz
name = "Ann"
// `Q` is no format, and a text takes none: the format is the one error
print("{name:Q}")
```

### X15 (decided, §12) A text built in place

`TextBuilder` builds a text in place (§12). A builder is a value, as `Bytes` is (M3, M9): `mut tb = TextBuilder()`, a member that changes it takes
it through a `mut` variable, parameter or field (M5), and `Append` gives nothing, as Rust's `push_str`, so that no call is chained on it (§12);
`AppendLine`, `AppendJoin`, `Insert`, `Remove`, `Replace` and `Clear` give nothing too, so that no call is chained on any of them
*(assumed, §12)*. `ToString()` gives a string that shares the builder's block, and the builder's own write after it copies the block
first, so that a build that ends in one `ToString()` copies nothing *(assumed, §12: by M3)*. Its block is a `Bytes`
that holds UTF-8 alone, as Rust's `String` holds a `Vec<u8>`, grown as a list grows (M9) *(assumed, §12)*. `tb.Bytes` reads that block and writes
nothing into it: `tb.Bytes.Add(b)` is `mut-required` and `tb.Bytes[i] = b` is `assign-immutable`, on a `mut` builder too, as on any value that is
no field of a data value (M5, M4), and a copy, `mut b = tb.Bytes`, changes the copy alone (M3), so that no byte that is not UTF-8 reaches the
block `ToString()` shares *(assumed, §12: by M3, M4 and M5)*.

`tb.Append(value)` writes the text of any value a hole of an interpolated string takes, as the hole writes it (A4, A5), at the end of the
builder, so that `tb.Append(n)` of an `int` writes its digits with no string made first (§12), and
`tb.Append(c)` of a `char` its bytes, in a builder and in an interpolated string (L6) *(assumed, §12: issue 81)*. A builder has
C#'s full set of members (§12): `tb.AppendLine()` writes one line feed and `tb.AppendLine(value)` the value's text and one line feed, on every
system, as `print` ends its line (A1); `tb.Insert(index, value)` writes the value's text at the byte `index` and moves the bytes from there
after it; `tb.Remove(startIndex, length)` takes out the `length` bytes from `startIndex` and moves the bytes after them back; `tb.Replace`
takes the three forms of a string's `Replace` (X5) and replaces each occurrence from the left, none overlapping the one before; `tb.Clear()`
empties the builder and keeps its room; `tb.ToString(startIndex, length)` gives what `Substring` gives of its text (X2); and
`TextBuilder(capacity)` makes a builder with room for `capacity` bytes, a capacity of 0 taking no block, as `TextBuilder()` takes none
*(assumed, §12: the line feed, the members' parameters, C#'s names, and the room)*; a negative capacity raises `index-out-of-range` at the
line of the call, as a read of a negative count does (S3) (§12), and the line under the error line names the capacity, as X10's names a
position: `error: index-out-of-range at a.kz:8:`, then `capacity -1 is negative` (§12) *(assumed, §12: the words
of the line, beside C#'s `capacity ('-1') must be a non-negative value.`, checked 2026-12-13 on .NET 10)*. A position counts bytes (X2): one
outside the text, a negative position or length among them, raises `index-out-of-range`, and one inside a code point `not-char-boundary`, with
X10's line, as `Substring` does, the bounds read first (X2), before the builder is copied or grows *(assumed, §12: by X2)*.
A member's arguments are made in the order written, before the builder is read, so that `tb.Append(tb.ToString())` appends
the text the builder held, as `xs.AddRange(xs)` appends the items the list held (X9) *(assumed, §12)*. A growth past T15's bound of a string,
or a growth or the room of `TextBuilder(capacity)` that the system refuses, ends the process with `allocation-failed`, as a list's growth does
(M9) *(assumed, §12)*; no case holds it, since a case cannot make memory run out (the row of `allocation-failed` in the table of errors).

The members are those of C#'s that mean something for a builder of UTF-8 (§12), `Append(value, repeatCount)` of a `char`, `AppendJoin`, `Insert(index, value,
count)`, the forms of `Replace` with a start and a count, `TextBuilder(value)`, `Capacity` and `EnsureCapacity`, beside the eight members before them (§12, against the eight members
alone and against the same with `Length`). `tb.Append(value, repeatCount)` writes the `char` `repeatCount` times; `tb.AppendJoin(separator, values)` writes what `string.Join` gives of the
same arguments, a `string` or a `char` separator and a list, with its errors (X6); `tb.Insert(index, value, count)` writes the `string` `count` times at the byte `index`;
`tb.Replace(oldValue, newValue, startIndex, count)` and `tb.Replace(oldChar, newChar, startIndex, count)` write the new value in place of each occurrence of the old one that stands whole
within the `count` bytes from `startIndex`, a part read as `Substring` reads it (X2), and leave one that crosses the end of the part as it stands, an empty old value changing nothing, as
in X5; `TextBuilder(value)` makes a builder that holds the text's block, as `s.Bytes` holds it, which the builder's first write copies (M3), with that block's room, and for a literal,
which holds no block (T15), a block of its bytes, so that `TextBuilder("hello").Capacity` is 5 and `TextBuilder("").Capacity` 0; `tb.Capacity` is an `int`, the count of bytes the builder's
block has room for, 0 with no block, and `tb.Capacity = n` gives the block room for exactly `n` bytes, a room under the count of its bytes raising `index-out-of-range` with no line under
the error line, a negative room read first, as C#'s setter refuses one under its `Length`; and `tb.EnsureCapacity(capacity)` sets `Capacity` to `capacity` where it is less and gives
`Capacity` after it. A negative `repeatCount` of `Append`, `count` of `Insert` or `capacity` of `Capacity` or `EnsureCapacity` raises `index-out-of-range` before the builder is copied or
grows, and the line under the error line names it with C#'s name of the parameter, `repeatCount -1 is negative`, and `capacity` for the setter, as a negative capacity of
`TextBuilder(capacity)` does; a negative `count` of the two forms with a start and a count is a part that reaches outside the text, `index-out-of-range` with no line under the error line,
as `Substring` reads a negative length (X2); `Insert(index, value, count)` reads its count before its position, as C#'s does *(assumed, §12: C#'s names and parameters, of `Replace` with a
start and a count C#'s two forms of a `string` and of a `char` alone, where .NET 10 has a third of a `ReadOnlySpan<char>`, the occurrence that crosses the end of the part and the order of
`Insert`'s reads as C#'s, checked 2026-12-13 on .NET 10, an empty old value as in X5 where C#'s throws, a negative count of `Append`, `Insert`, `Capacity` and `EnsureCapacity` read as a
negative capacity is, and of the two forms of `Replace` with a start and a count as a negative length of `Substring` is, where C#'s exception names `count`, `capacity` where C#'s setter
names `value`, an exact room, the line of a room under the count, none, and a negative room read first, the room of a text's block where C#'s takes at least 16, and `Capacity` set through
a path from a `mut` variable or parameter, as a field of a data value is set (M4), and through a field of an instance `not supported`, as an assignment into a value held there is (K2), a
limit of the build)*. `AppendFormat` stays out, the holes of an interpolation giving its formats (A4), and so do `CopyTo`, `MaxCapacity` and `Length` (§12). A call of any
other member is `unknown-name` (V10). Where UTF-8 differs from C#'s UTF-16, a position, a count and a capacity count bytes, a `char` writes the one to four bytes of its code point for each
of its copies, and a part whose start or end falls inside a code point is `not-char-boundary` (X2).

A builder has no index: `tb[i]` is `string-index`, as a string's index is (T15), `tb.Bytes[i]` reads a byte, `tb.Chars` walks its characters (T16), and the count of its
bytes is `tb.Bytes.Count` (§12); it has no `Length` (§12, against the same members with `Length`). `print(tb)` and a hole `{tb}` write the text the builder
holds, as `ToString()` gives it, with no copy of it (A4) (§12). `==` and `!=` between two builders compare the texts they hold, as two strings compare (T18), alone, in a
field (D3) and as items (M9), while `==` and `!=` between a builder and a string, and `<`, `<=`, `>` and `>=` between two builders, are `type-mismatch`, as an operator on
two values it does not take is (T18) *(assumed, §12: by T18)*; a builder is no key of a `Map`: `Map<TextBuilder, V>` is `mutable-key`, as a class whose `equal by` names a
`mut` field is (K12), and a key type that holds a builder is `not supported` (§12). `T.Kind` in a copy of a generic function made for a builder is
`TypeKind.List`, the kind of its layout (M9, T33) (§12), and the list arm of a `match` on it reads the builder's own members, an index of the value there being
`string-index`, its `Count` `unknown-name`, a `for` over it `type-mismatch` (C6) and `T.Fields` `kind-not-read` (T33) *(assumed, §12: the build's reading of the
cost, a builder has no index, which a list's arm may read)*.

Case: [strings/text-builder.kz](../corpus/strings/text-builder.kz)
```kurz
mut tb = TextBuilder()
tb.Append("ab")
// an integer's digits go into the builder as a hole writes them, with no string made of them
tb.Append(42)
tb.Append(-7)
tb.Append('c')
// one line feed, on every system
tb.AppendLine()
tb.Append(true)
tb.AppendLine(1.5)
tb.Append("x")
print(tb.ToString())
// the count of its bytes, and a byte
print(tb.Bytes.Count)
print(tb.Bytes[0])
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

Case: [strings/text-builder-edit.kz](../corpus/strings/text-builder-edit.kz)
```kurz
// `h` is one byte and `ä` two: a position counts bytes, as a string's
mut tb = TextBuilder(16)
tb.Append("hä")
tb.Insert(0, '<')
tb.Insert(4, ">")
print(tb.ToString())
print(tb.ToString(1, 3))
tb.Remove(0, 1)
print(tb.ToString())
// the three forms of a string's `Replace`
tb.Replace("h", "H")
tb.Replace('>', "!?")
tb.Replace('?', '.')
print(tb.ToString())
// one that finds nothing keeps the text
tb.Replace("x", "y")
print(tb.ToString())
tb.Insert(1, 42)
print(tb.ToString())
tb.Clear()
print(tb.Bytes.Count)
print(tb.ToString() == "")
// one that leaves no text
tb.Append("aa")
tb.Replace("a", "")
print(tb.Bytes.Count)
```

Case: [strings/text-builder-value.kz](../corpus/strings/text-builder-value.kz)
```kurz
void Ask(mut TextBuilder b) {
    b.Append("?")
}

class Notes(mut TextBuilder Lines)

mut tb = TextBuilder()
tb.Append("ab")
// the string `ToString()` gave stays as it was: the builder's write after it copies first
s = tb.ToString()
tb.Append("c")
print(s)
print(tb.ToString())
// a builder is a value, as `Bytes` is: each copy goes its own way
kept = tb
mut more = tb
more.Append("!")
tb.Remove(0, 1)
print(kept.ToString())
print(more.ToString())
print(tb.ToString())
Ask(mut tb)
print(tb.ToString())
notes = Notes(TextBuilder())
notes.Lines.Append("one")
print(notes.Lines.ToString())
// its bytes, taken as a value, are a copy: a write of the copy leaves the builder as it was
mut bytes = tb.Bytes
bytes.Add(byte(33))
print(bytes.Count)
print(tb.ToString())
```

Case: [strings/text-builder-nullable.kz](../corpus/strings/text-builder-nullable.kz)
```kurz
data User(string Name)
data Fault(string Why)
data P(int X)

// a value that may be null and one of several types, each written as a hole of an interpolation writes it
string Line(double? d, bool? b, User | Fault u, P? p, int? n, string? s) {
    mut tb = TextBuilder()
    tb.Append(b)
    tb.Append(' ')
    tb.Append(u)
    tb.Append(' ')
    tb.AppendLine(p)
    tb.Append(n)
    tb.Append(' ')
    tb.Append(s)
    tb.Insert(0, ' ')
    tb.Insert(0, d)
    return tb.ToString()
}

print(Line(1.5, null, User("Ann"), P(1), 1, "text"))
print(Line(null, false, Fault("no"), null, null, null))
```

Case: [strings/text-builder-text.kz](../corpus/strings/text-builder-text.kz)
```kurz
mut tb = TextBuilder()
tb.Append("ab")
tb.Append(1)
// the text it holds, as `ToString()` gives it
print(tb)
print("<{tb}>")
mut twice = TextBuilder()
twice.Append(tb)
twice.Append(tb)
print(twice)
```

Case: [strings/text-builder-equal.kz](../corpus/strings/text-builder-equal.kz)
```kurz
data Note(TextBuilder Body)

mut a = TextBuilder()
a.Append("ab")
mut b = TextBuilder(8)
b.Append('a')
b.Append("b")
// by the text each holds, as two strings compare
print(a == b)
print(Note(a) == Note(b))
b.Append("c")
print(a == b)
print(a != b)
print([a, b] == [a, b])
```

Case: [strings/text-builder-key.kz](../corpus/strings/text-builder-key.kz)
```kurz
// a builder is made to change in place: a map is keyed by the text `ToString()` gives
counts = Map<TextBuilder, int>()
print(counts.Count)
```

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

Case: [strings/text-builder-chars.kz](../corpus/strings/text-builder-chars.kz)
```kurz
mut tb = TextBuilder()
tb.Append("hä")
// a byte through `.Bytes`, the characters through `.Chars`
print(tb.Bytes[0])
for c in tb.Chars {
    print(c)
}
print(tb.Bytes.Count)
```

A member that changes a builder held without `mut` is `mut-required` (M5); `tb.Append(a).Append(b)` is `unknown-name`, as a
call on what `AppendLine`, `AppendJoin`, `Insert`, `Remove`, `Replace` or `Clear` gives is, `tb.Clear().Append(a)` among
them, the error a member of a call that gives nothing has (V10), with no id of its own; a value no hole takes is the error
that hole gives, `no-text` or `not-visible` (A4, A5); and `TextBuilder` is a name every file sees, as `List` and `Bytes` are
(W1), so that a file's own `TextBuilder` is `redeclared` (V9) *(assumed, §12)*.

Case: [strings/text-builder-without-mut.kz](../corpus/strings/text-builder-without-mut.kz)
```kurz
tb = TextBuilder()
tb.Append("a")
print(tb.ToString())
```

Case: [strings/text-builder-bytes-assign.kz](../corpus/strings/text-builder-bytes-assign.kz)
```kurz
mut tb = TextBuilder()
tb.Bytes[0] = byte(255)
print(tb.ToString())
```

Case: [strings/text-builder-index.kz](../corpus/strings/text-builder-index.kz)
```kurz
mut tb = TextBuilder()
tb.Append("a")
print(tb[0])
```

Case: [strings/text-builder-chained.kz](../corpus/strings/text-builder-chained.kz)
```kurz
mut tb = TextBuilder()
// `Append` hands back nothing, as Rust's `push_str`, so nothing follows it
tb.Append("a").Append("b")
print(tb.ToString())
```

Case: [strings/text-builder-no-text.kz](../corpus/strings/text-builder-no-text.kz)
```kurz
class Plain(int X)

mut tb = TextBuilder()
tb.Append(Plain(1))
print(tb.ToString())
```

Case: [strings/text-builder-private-text.kz](../corpus/strings/text-builder-private-text.kz)
```kurz
// `Point`'s `Text()` has no `pub`, so the builder reaches no text of it, as a hole reaches none (A9)
data Point(int X, int Y) {
    string Text() => "({X}, {Y})"
}

mut tb = TextBuilder()
tb.Append(Point(1, 2))
```

Case: [strings/text-builder-redeclared.kz](../corpus/strings/text-builder-redeclared.kz)
```kurz
data TextBuilder(int X)

print(1)
```

Case: [strings/text-builder-insert-outside.kz](../corpus/strings/text-builder-insert-outside.kz)
```kurz
mut tb = TextBuilder()
tb.Append("a")
tb.Insert(1, "b")
print(tb.ToString())
tb.Insert(3, "c")
print(tb.ToString())
```

Case: [strings/text-builder-remove-inside-char.kz](../corpus/strings/text-builder-remove-inside-char.kz)
```kurz
mut tb = TextBuilder()
tb.Append("hä")
tb.Remove(0, 1)
print(tb.ToString())
tb.Remove(0, 1)
print(tb.ToString())
```

Case: [strings/text-builder-negative-capacity.kz](../corpus/strings/text-builder-negative-capacity.kz)
```kurz
n = 0
tb = TextBuilder(n)
print(tb.Bytes.Count)
// the line under the error line names the capacity: `capacity -1 is negative`
less = TextBuilder(n - 1)
print(less.Bytes.Count)
```

Case: [strings/text-builder-append-repeat.kz](../corpus/strings/text-builder-append-repeat.kz)
```kurz
mut tb = TextBuilder()
tb.Append("a")
// a character written a number of times, as C#'s `Append(char, int)`
tb.Append('-', 3)
print(tb)
print(tb.Bytes.Count)
// `ä` is two bytes: each copy writes both
tb.Append('ä', 2)
print(tb)
print(tb.Bytes.Count)
// a count of 0 writes nothing
tb.Append('x', 0)
print(tb)
```

Case: [strings/text-builder-append-repeat-negative.kz](../corpus/strings/text-builder-append-repeat-negative.kz)
```kurz
n = 0
mut tb = TextBuilder()
tb.Append('a', n + 1)
print(tb)
// a negative count is read as a negative capacity is: the line under the error line names it, `repeatCount -1 is negative`
tb.Append('b', n - 1)
print(tb)
```

Case: [strings/text-builder-append-join.kz](../corpus/strings/text-builder-append-join.kz)
```kurz
mut tb = TextBuilder()
tb.Append('<')
// the texts of the items with the separator between two of them, as `string.Join` writes them
tb.AppendJoin(", ", [1, 2, 3])
tb.Append('>')
print(tb)
mut paths = TextBuilder()
paths.AppendJoin('/', ["a", "b"])
print(paths)
// an empty list writes nothing
mut none = TextBuilder()
none.AppendJoin(", ", List<int>())
print(none.Bytes.Count)
```

Case: [strings/text-builder-insert-repeat.kz](../corpus/strings/text-builder-insert-repeat.kz)
```kurz
mut tb = TextBuilder()
tb.Append("ab")
// the text written a number of times at a byte, as C#'s `Insert(int, string, int)`
tb.Insert(1, "<>", 3)
print(tb)
// a count of 0 writes nothing
tb.Insert(0, "x", 0)
print(tb)
// `ä` is two bytes, so the end of the text is at byte 10
tb.Append('ä')
tb.Insert(10, "!", 2)
print(tb)
```

Case: [strings/text-builder-insert-repeat-negative.kz](../corpus/strings/text-builder-insert-repeat-negative.kz)
```kurz
n = 0
mut tb = TextBuilder()
tb.Insert(0, "ab", n + 1)
print(tb)
// a negative count is read as a negative capacity is: the line under the error line names it, `count -1 is negative`
tb.Insert(0, "c", n - 1)
print(tb)
```

Case: [strings/text-builder-replace-range.kz](../corpus/strings/text-builder-replace-range.kz)
```kurz
mut tb = TextBuilder()
tb.Append("aXbXcXd")
// within the 4 bytes from byte 0 alone, as C#'s `Replace` with a start and a count
tb.Replace("X", "_", 0, 4)
print(tb)
// an occurrence that starts in the part and ends past it stays
tb.Replace("cX", "!", 3, 2)
print(tb)
tb.Replace("cX", "!", 4, 2)
print(tb)
// a `char` by a `char`
tb.Replace('_', '-', 0, 2)
print(tb)
// `ä` is two bytes: the part from byte 2 is `X` alone
mut text = TextBuilder()
text.Append("äXäX")
text.Replace('X', 'y', 2, 1)
print(text)
```

Case: [strings/text-builder-replace-range-inside-char.kz](../corpus/strings/text-builder-replace-range-inside-char.kz)
```kurz
mut tb = TextBuilder()
tb.Append("hä")
print(tb)
// the part starts at byte 2, inside `ä`: the position is read as `Substring` reads it
tb.Replace("a", "b", 2, 1)
print(tb)
```

Case: [strings/text-builder-of-text.kz](../corpus/strings/text-builder-of-text.kz)
```kurz
// a builder that starts with the text, as C#'s `StringBuilder(string)`
mut tb = TextBuilder("hello")
print(tb)
s = tb.ToString()
// it holds the text as a value: the builder's write leaves the text as it was
mut more = TextBuilder(s)
more.Append('!')
print(more)
print(s)
print(TextBuilder("").Bytes.Count)
```

Case: [strings/text-builder-capacity.kz](../corpus/strings/text-builder-capacity.kz)
```kurz
data Note(TextBuilder Body)

// no block, no room
mut tb = TextBuilder()
print(tb.Capacity)
tb.Capacity = 16
print(tb.Capacity)
tb.Append("abc")
// `EnsureCapacity` gives the room after it: 16 holds 10 bytes, and 50 grows it
print(tb.EnsureCapacity(10))
print(tb.EnsureCapacity(50))
// the room set to the count of its bytes, the text kept
tb.Capacity = 3
print(tb.Capacity)
print(tb)
mut none = TextBuilder(8)
none.Capacity = 0
print(none.Capacity)
// a builder in a field of a data value is set through the path, as the field is
mut note = Note(TextBuilder())
note.Body.Capacity = 4
print(note.Body.Capacity)
```

Case: [strings/text-builder-capacity-under-count.kz](../corpus/strings/text-builder-capacity-under-count.kz)
```kurz
mut tb = TextBuilder()
tb.Append("abc")
tb.Capacity = 3
print(tb.Capacity)
// a room under the count of its bytes, as C#'s setter refuses one under its `Length`
tb.Capacity = 2
print(tb.Capacity)
```

Case: [strings/text-builder-ensure-capacity-negative.kz](../corpus/strings/text-builder-ensure-capacity-negative.kz)
```kurz
n = 0
mut tb = TextBuilder()
print(tb.EnsureCapacity(n + 4))
// the line under the error line names the capacity: `capacity -1 is negative`
print(tb.EnsureCapacity(n - 1))
```

### X16 (decided, §12) An append grows a string in place

`s = "{s}{piece}"`, an assignment to a variable, a `mut` parameter among them, of an interpolation whose
first part is a hole of that variable and which has a part after it *(assumed, §12: the form
of an append)*, writes the parts after the first into the block the
variable holds, after its bytes, where no other value holds that block and the variable still holds it
once the parts are made, a part after the first that changes the variable through a `mut` parameter's
instance having given the read a count of its own (M7), as Rust's `String::push_str` writes into its
buffer (§12, with `TextBuilder` (X15)); where the block has no room for them, it grows to the larger of
twice its room and the count of the string's bytes after the append, as a list's block grows (M9)
*(assumed, §12)*. So a loop of such appends takes time in proportion to the text it
builds, where a new string at each append copies the whole text each time. The cost is a test of the
block's count at each such append, and memory: a string that grew keeps the room of its block while the
block lives, up to about twice its text *(assumed, §12)*.

What a program reads of its strings does not change (M3), but for the address a `raw` block reads through
`s.Pointer`, which an append that fits the room of the block keeps (R15, `strings/append-in-place.kz`): the
variable holds the text the interpolation makes, and every part is made first, in the order written, so
that `s = "{s}{s}"` doubles the text. Every other value that holds the block keeps its text: where a
variable, a field, an item, a key of a map, a lambda's capture, `s.Bytes`, a builder `TextBuilder(value)`
made of it (X15) or the string a builder's `ToString()` gave (X15) holds it too, the block is left as it is
and the append makes a block of its own for the text alone, as every other interpolation makes one (L6); so
does the first append to a literal or to the empty string, which hold no block (T15); a block made so has
the room of its text, no more, so that the first append to it grows it *(assumed, §12)*.
The growth is the one of a list's block and of a `TextBuilder`'s, at least 8 bytes *(assumed,
§12)*; a part after the first that holds the variable's bytes, `s = "{s}{s}"`, makes the text in
a block of its own, since a growth could free the bytes it reads *(assumed, §12: a reading of the build)*;
and an interpolation whose first part is no hole of the variable it is assigned to, `s = "{piece}{s}"`, is
made as built *(assumed, §12)*.

A growth past the largest `int` of bytes, or one the system refuses, ends the process with
`allocation-failed`, as a list's growth ends it, through the same helper, with the bytes a list's growth
names (M9, T15): the count of the bytes after the append past the limit, and the bytes the allocator was
asked for, the 16 of the block's counts among them, where the system refuses. The doubling stops at the
largest `int`, so it raises no error at the limit that a growth to the exact size would not (§12).

An append to a field of an instance or to an item of a list, `box.Text = "{box.Text}x"`, makes a block of
its own at every append, as built, where no other value holds the field's block too: a limit of the build
(§12). An append to a `mut` parameter writes in place whatever its caller passed, a `mut` field of the
instance named alone in its method and a path of `data` fields among them (M7), since the callee reads the
parameter alone *(assumed, §12)*.

Case: [strings/append.kz](../corpus/strings/append.kz)
```kurz
string Echo(string text) => text

mut s = ""
// each append writes after the bytes of the block `s` holds, which grows where it has no room
for i in 0..<5 {
    s = "{s}{i},"
}
print(s)
mut t = "a"
t = "{t}b"
print(t)
t = "{t}c"
print(t)
// the second part holds the bytes of `t`: every part is made first, the text is made in a block of its own, and it doubles
t = "{t}{t}"
print(t)
// and a part that reads the variable in a call reads its text before the append
t = "{t}{Echo(t)}"
print(t)
// all the parts after the first are appended, and a first part that is no hole of the variable makes a new string
mut w = "b"
w = "{w}c{1}d"
w = "a{w}"
print(w)
```

Case: [strings/char-in-texts.kz](../corpus/strings/char-in-texts.kz)

Case: [strings/append-holders.kz](../corpus/strings/append-holders.kz)
```kurz
class Box(string Text)

void Exclaim(mut string text) {
    text = "{text}!"
}

mut s = "a"
s = "{s}b"
// every other value that holds the block keeps its text: the append makes a block of its own
kept = s
s = "{s}c"
print(kept)
print(s)
box = Box(s)
items = [s]
mut keys = Map<string, int>()
keys[s] = 1
s = "{s}d"
print(box.Text)
print(items[0])
print(keys)
print(s)
// a literal holds no block: the first append makes one of its own
mut word = "x"
word = "{word}y"
print(word)
print("x")
// the string a builder's `ToString()` gave shares the builder's block, which each side keeps
mut tb = TextBuilder()
tb.Append("tb")
mut made = tb.ToString()
made = "{made}1"
tb.Append("2")
print(made)
print(tb.ToString())
// a `mut` parameter appends to the caller's variable
Exclaim(mut s)
print(s)
// the bytes of a string share its block
bytes = s.Bytes
s = "{s}?"
print(bytes.Count)
print(s)
// a lambda keeps the text it read
f = () => s
s = "{s}+"
print(f())
print(s)
```

Case: [strings/append-in-place.kz](../corpus/strings/append-in-place.kz)
```kurz
mut s = "a"
// the first append to a literal makes a block of the text's size, and the one after it grows the block to twice its room, at
// least 8 bytes
s = "{s}b"
s = "{s}c"
raw {
    before = s.Pointer
    s = "{s}d"
    // the bytes fit the room of the block: the same address
    print(s.Pointer == before)
    kept = s
    held = s.Pointer
    s = "{s}e"
    // another value holds the block: the append makes a block of its own
    print(s.Pointer == held)
    print(kept)
}

print(s)
```

Case: [strings/append-field.kz](../corpus/strings/append-field.kz)
```kurz
class Box(mut string Text)

box = Box("a")
box.Text = "{box.Text}b"
box.Text = "{box.Text}c"
mut items = ["a"]
items[0] = "{items[0]}b"
items[0] = "{items[0]}c"
raw {
    before = box.Text.Pointer
    // the append to a field makes a block of its own, though no other value holds the field's block
    box.Text = "{box.Text}d"
    print(box.Text.Pointer == before)
    held = items[0].Pointer
    // and so does the append to an item of a list
    items[0] = "{items[0]}d"
    print(items[0].Pointer == held)
}

print(box.Text)
print(items[0])
```
