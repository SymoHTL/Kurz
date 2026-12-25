# 21. Keywords

A keyword that transforms code is declared in Kurz, with a pattern and a template, and each use of it
stands as the code its template fills (§9; issue 667, the owner's answers of 2026-11-27, comment
7215318330, and the forms of comment 7229158580 at their leans, the owner, 2026-11-28, comment
7236862510, "Keep all ten leans (Recommended)", and the answers Q20 to Q28 of the owner, 2026-11-28, comment
7240123573, each rule marked as it stands). This chapter holds the
declaration of a file, its pattern, a use where a statement stands, a use as an expression and what each
fills, and the list that uses add to. J16 holds two forms of the language, `cache` and `cached`, which the compiler reads and
which are no keywords (§9, the owner, 2026-12-09, issue 713, comment 7543506436, "Both core"). `kurz expand`, a package's keywords and those of `std/` are rules
the build answers `not supported` or holds no case of (J13, J14).

### J1 (assumed, §9) `keyword word <pattern> { template }`, at the top level

A keyword is declared at the top level of a file: the word `keyword` first on its line, the keyword's
word, its pattern (J2), and its template, a block that opens on that line (C1) (§9, rules 1 and 3; the
form of the declaration was said back on issue 667 and not objected to in comment 7215318330). `keyword`
is a word only there, where a name and the rest of the declaration follow it on its line (L18); a
`keyword` and a name inside a declaration or a block are `syntax` at that line (E4). A file's
declarations are read before its statements, so that a use can stand before its declaration and in
another keyword's template (§9, Q7). A declaration is no statement of the program and runs no code where
it stands.

Case: [keywords/nested-and-before.kz](../corpus/keywords/nested-and-before.kz)
```kurz
twice {
    print("a")
}

keyword twice <block body> {
    once {
        body
    }

    body
}

keyword once <block body> {
    body
}
```

Case: [keywords/declared-in-a-block.kz](../corpus/keywords/declared-in-a-block.kz)
```kurz
void Run() {
    keyword twice <block body> {
        body
        body
    }
}

Run()
```

### J2 (decided, §9) The pattern

A pattern is a row of fixed words, quoted tokens, slots and optional parts (§9, rule 1). A fixed word is a name or a
core word, which a use writes as it stands. A quoted token is a string of the pattern, `"["`, that holds one
token of the language, which a use writes bare, as Rust's `macro_rules!` matches the tokens its matcher
writes, in the row of the pattern and in an optional part (§9, the owner, 2026-12-03, issue 713, comment
7384769342, Q10, "Quoted tokens"); a quoted name or core word, `"times"`, is that fixed word *(assumed:
issue 713, Q31, comment 7399211727)*. A slot stands between `<` and `>`: `<int times>`, a type and
a name, takes an expression of that type (J5); `<block body>` takes a block (J6); `<detached block job>`
takes a block the template runs apart (J6; §9, Q10 (a)); and `<name attempt>` takes a name the use gives
(J7; §9, Q6). A type slot, `<type K>`, takes no expression: it names a type that the use writes nowhere and
that the expression slots whose types name it give at each use (J5) (§9, the owner, 2026-12-03, issue 713,
comment 7383735208, Q9, "Grow mechanism") *(assumed: the defaults of comment 7383088207)*, `type` being a
word as the first word of a slot followed by a name, `<type K>`, whatever stands after that name, so that
`<type K: Shape>` reads `type` as the word and is `not supported` as a limit on the slot *(assumed: the
build's reading, for what stands after the name)*, and a name everywhere else, as L18
reads `union` and `closed` in their forms (§9, the owner, 2026-12-04, issue 713, comment 7406714338, Q13,
"Only as a slot's first word"). An optional part stands between `[` and `]` and starts with a fixed word, by which a use
shows that it writes the part, and its slots are block slots, detached block slots, name slots and expression slots (§9, the owner,
2026-12-03, issue 713, comment 7383735208, Q9, "Grow mechanism"), while a type slot there is `not supported`
(§9, the owner, 2026-12-04, issue 713, comment 7406714338, Q17, "`not supported`"). The template names a slot by its name alone, as a function's body names
its parameters (§9, Q9 (a)), and a block slot stands alone as a statement of the template, where it runs.
A pattern may be empty, as `keyword k0 { ... }`'s, whose use is its word alone (J3) *(assumed: the build's
reading)*. A slot the template names nowhere, a block slot that stands anywhere else, two slots of the
pattern with one name, two expression slots with no fixed word between them, an expression slot followed
by `else` or `with`, which go on from an expression, the closed list of the fixed words refused after an expression
slot, whether the slot stands in an optional part or not, and an optional part that does not start with a fixed
word are `syntax` at the line of the pattern (E4) *(assumed: readings of the build, said back on issue
667)*. A type slot is named where the type of an expression slot names it, `<K x>` or `<List<K> keys>`, and
the template need not write `K` (§9, the owner, 2026-12-04, issue 713, comment 7406714338, Q24, "Counts as
named"), and one with no default that the type of no expression slot names is `syntax` at the line of the pattern
too, since a use gives it no type (§9, the same comment, Q14, "`syntax` at the declaration, `cannot-infer` at the use")
*(assumed, §9: Q14 held to a type slot with no default, Q10 of the product pass of issue 39, comment 7631800525)*, and a
default on a type slot is the parser's `syntax`, a limit of this build (J2); a
use writes nothing for a type slot, so that two expression slots on its two sides follow each other with no
fixed word between them, `syntax` at the line of the pattern as any two such slots are (§9, the build's
error, stated, issue 39, comment 7406616704, Q3 of comment 7404855596, "The build's error, stated", and the
owner, 2026-12-09, comment 7543506745, which takes Q-B2 (a) of comment 7535242988). A string of the pattern that holds no token, `""`, or more than one, `"[ ]"`, is `syntax` at the
line of the pattern, its text saying what to write *(assumed: the defaults of issue 713, comment
7384769342)*. A quoted token right after an expression slot that goes on from the expression, as `else`
does, joins that closed list: `"("` as a call, `"."` and `"?."` as a member, `"["` as an index and each
binary operator, the 23 tokens `||`, `&&`, `|`, `^`, `&`, `==`, `!=`, `<`, `<=`, `>`, `>=`, `..`, `..<`, `<<`, `>>`, `+`,
`-`, `+%`, `-%`, `*`, `/`, `%` and `*%`, and `"??"` *(assumed, §9: the build's list of the tokens, which with `"?"` holds
29)*, are `syntax` at the line of the pattern (§9, the owner, 2026-12-04, issue
713, comment 7406714338, Q49, "J2's list takes every token that continues an expression"), and `"?"`,
which goes on as `c ? a : b`, is too *(assumed: the build's reading of Q49)*; each text names how the
token goes on and says to put a fixed word between, as the text of `"["` did; a quoted core word right after an expression slot is `syntax` at the line of the pattern
where the bare word is, `"else"` and `"with"` alone, and "right after" reads across a type slot and across an optional
part, whose first element and what stands past the part both count, for a quoted token as for a second expression slot
*(assumed, §9: the build's reading, not probed)*; and a quoted token that
goes on from no expression stands between two expression slots as a fixed word, `<int a> "," <int b>`
*(assumed: issue 713, Q33, comment 7399211727)*. An optional part that starts with a quoted token that is no word is
`syntax` there too, a part starting with a word, and a quoted word, `"note"`, is the fixed word it holds *(assumed, §9: a
reading of the build, not probed, for the quoted word)* (§9, the owner, 2026-12-04, issue 713, comment
7406714338, Q30, "No, a part starts with a word"). A use of a keyword whose pattern is not read, for two slots of one name, two expression slots with
no fixed word between them, an expression slot before `else` or `with`, an optional part without its fixed
word, a quoted token so refused or a form `not supported`, reports nothing more and stands as an empty block, to the end of its
statement (E1) *(assumed: the build's reading)*. A repeated part (§9, Q18 (a)),
an optional part inside another, a type slot inside an optional part and a limit written on a type slot,
`<type K: Shape>`, as T19 writes one on a type parameter, are `not supported`, the last two at the line of the
pattern where the slot stands (§9, the owner, 2026-12-04, issue 713, comment 7406714338, Q17,
"`not supported`", for a type slot inside an optional part). A type slot takes T19's limits and a default type (§9, the
owner, 2026-12-04, issue 713, comment 7406714338, Q16, "Limits and defaults"), and a default, `<type K = int>`, gives `K` the
type `int` where no expression slot names it (§9, the owner, 2026-12-11, issue 39, comment 7618949822, "Defaults decided, build
limit (Recommended)", which takes Q20 (a) of comment 7529862319). This build reads neither on a type slot, a limit of this
build: the limit is the `not supported` of this paragraph, and a default is the parser's `syntax` (§9, Q25 of comment
7398321535, "As built", and comment 7618949822).

A template writes the code of an optional part between `[` and `]`, a group, which a use that wrote that
part fills and a use that left it out does not, as Rust's `$( ... )?` in a macro's transcriber (§9, the
owner, 2026-11-29, issue 667, comment 7253278614, Q31 (a)), as `retry`'s template in §9 wrote
`[else { Crashed => fallback }]` while its part `else` was optional (required since 2026-12-02, issue
667, comment 7349234951). The group's code runs from its first word, the part's first fixed word,
to the `]` that closes its `[`, each `[` and `]` of a list or an index inside it skipped as a pair, so that
`} [else { ... }]` after the block of an `if` is that `if`'s `else` where the use wrote the part.
A `[` whose first word is the first fixed word of an optional part of the pattern starts a group, which
names that part, one level, but for a `[` right after, on the same line, an expression, a name, a literal,
`)`, `]`, `this`, `true`, `false` or `null`, or a `?` after one, which is an index, as the parser reads one
(§9, the owner, 2026-12-02, issue 39, comment 7338240726, Q-G1 (a), "An index stays an index"); any other `[` whose first
word starts an expression is a list or an index, as anywhere *(assumed: the product pass's defaults,
comment 7258061080, Q7 and Q8, for where a group starts and ends, the `]` of a pair inside it the build's
reading)*. A slot of one part read inside the group of another keeps the reading it has outside a group
(J7), at a use that wrote the group's part and left the slot's out among them (§9, the owner, 2026-12-02,
the same comment, Q-G2 (a), "J7's reading"). A group that names no optional part of the pattern is
`syntax` at its line, and a group inside a group is `not supported`, as an optional part inside another
*(assumed: the product pass's default, comment 7258061080, item 5)*. A slot of the part keeps its reading
outside a group, an empty block for a block slot, the template's own variable for a name slot and no name
for an expression slot (J5) where the part is left out (J7); a `[` whose first word is one of `if`, `while`, `for`, `else`, `return`,
`throw`, `break`, `continue`, `data`, `class`, `interface`, `enum`, `flags`, `raw`, `use`, `with` and
`in`, the closed list of the core words that the build refuses as `syntax` where an expression stands
(L12, L18), names no part where no part starts with that word, and a group that no `]` closes is `syntax`
at its line, while a `[` whose first word is any other word that no part starts with, a core word outside
that list such as `pub` or `static` among them, though it starts no expression either, is a list or
an index, read as it is outside a template; and the template is read at its declaration with the code of every group in it
(J8), so that an error that read finds in that code is the declaration's *(assumed: the build's readings)*.
A word that two parts start with names no one part, `syntax` at the group (§9, the owner, 2026-12-02, issue
667, comment 7338241330, "`syntax` at the group"). The template is also read and
checked at its declaration with each set of the n parts that groups name or that hold an expression slot left
out, as a use that leaves them out fills it, each of the 2^n - 1 nonempty sets of those parts (§9,
the owner, 2026-12-03, issue 713, comment 7385487426, Q12, "At the declaration") or a name slot the
template reads (§9, the owner, 2026-12-04, issue 713, comment 7406714338, Q50, "Read where the use gives
the part"): an error such code has and the code
with every group has not is the declaration's, at its line in the template, once, its text naming the
parts of the smallest set that has it, and each use of the keyword reports nothing more (E1) (§9, the
owner, 2026-12-02, issue 39, comment 7338240726, Q-G3 (a), "Every combination"). The language sets no
bound on those parts, as Rust's macros set none, and this build says `not supported` at a
declaration with more than 8 of them, at most 256 checks, at the line of the keyword's word, a
limit of this build (§9, the owner, 2026-12-02, issue 39, comment 7348389166, "Build limit at 8
(Recommended)"; Q12 counts the parts that hold an expression slot among them, and Q50 those that hold a
read name slot). The check reads each expression slot as a parameter of its type,
but a slot of a part the set leaves out, which it reads as no name, so that the template's read of it outside a group of
its part is `unknown-name` at its line (Q12), a read name slot of such a part so too (Q50), and each block slot as an
empty block, so that neither an expression slot's parameter nor a name slot's variable is `unused-variable`
there (V13), and a template that ends in an expression as ending in its value (J11), but for a `loop` at its
end, or a use of another keyword whose template ends in one, read as a statement, since the values of its
breaks can be the values of the blocks a use writes, as `retry`'s are (C11) (§9, the owner, 2026-12-03, issue 39,
comment 7372015498, QB1, "As a statement"); the check with a set of
groups left out reports no error of the read (J8) a second time; and where sets of one size have one error,
its text names the first of them, the sets of one size taken in the order of the numbers their parts make,
each part a bit, the part that a group of the template names first the lowest *(assumed: the build's
readings)*. The read of a slot of a part the set leaves out is `unknown-name` at its line in the template
(§9, the owner, 2026-12-03, issue 713, comment 7385487426, Q12, "At the declaration"), whatever the file
declares of that name, a function, a variable of the top-level code, a type or nothing, and wherever the
template reads it, in a value or a block it gives a use of another keyword among them, though that keyword's
template calls a function of the file of its name, as Rust's `$g` names the fragment (§9, the owner,
2026-12-04, issue 713, comment 7406714338, Q29, "The slot's name always", against the name the template
sees). An error that the check of the code with every group finds, such as a type error in the
template's own code, is the declaration's too, once, at its line in the template, whether a file uses the
keyword or not, and each use reports nothing more (E1): the check takes all 2^n sets of the parts, the set
with every group among them (§9, the owner, 2026-12-02, issue 39, comment 7352165437, "The declaration's,
once (Recommended)"), and a template with no group its one set *(assumed: the build's reading of 2^n with
n = 0)*. A template of `std/` is checked so too, once, at its declaration, the check of `std/` reading the
`Crashed` that `std/` declares (U46), and each file that uses its keyword (J14) reports nothing more (§9,
the owner, 2026-12-02, issue 39, comment 7359178582, "At declaration (Recommended)").

Case: [keywords/slot-named-nowhere.kz](../corpus/keywords/slot-named-nowhere.kz)
```kurz
// `<block body> <int times>` is a pattern J2 admits: its one defect is `times`, which the template names nowhere
keyword twice <block body> <int times> {
    body
    body
}
```

Case: [keywords/repeat.kz](../corpus/keywords/repeat.kz)
```kurz
keyword repeat <int times> <block body> {
    mut i = 0
    while i < times {
        body
        i = i + 1
    }
}

mut k = 0
repeat 3 {
    print(k)
    k = k + 1
}
```

Case: [keywords/optional-group.kz](../corpus/keywords/optional-group.kz)
```kurz
keyword unless <bool ok> <block body> [else <block other>] {
    if !ok {
        body
    } [else {
        print("else")
        other
    }]
}

unless 1 > 2 {
    print("a")
} else {
    print("b")
}

unless 2 > 1 {
    print("c")
} else {
    print("d")
}

// this use writes no `else`, so its expansion holds nothing of the group, and prints nothing
unless 2 > 1 {
    print("e")
}

print("end")
```

Case: [keywords/group-two-parts.kz](../corpus/keywords/group-two-parts.kz)
```kurz
// two optional parts of the pattern start with `note`, so the group `[note` of the template names no one part, where a list
// `[note(1)]` would parse
int note(int n) => n

keyword pick <block body> [note <block a>] [note <block b>] {
    body
    a
    print([note(1)].Count)
    b
}
```

Case: [keywords/group-left-out.kz](../corpus/keywords/group-left-out.kz)
```kurz
// the group declares `total`, which the code after it reads, so a use that leaves out the part `note` fills code that reads a name
// it never declares: the declaration's error, at its line in the template, and the use reports nothing more
void note(string s) {
    print(s)
}

keyword act <block body> [note <block extra>] {
    [note("a")
    total = 2]
    print(total)
    body
    extra
}

act {
    print(1)
}
```

Case: [keywords/group-not-closed.kz](../corpus/keywords/group-not-closed.kz)
```kurz
// no `]` closes the group `[note` of the template, at the line of its `[`, where a list left open would fail at the line after it
void note(int n) {
    print(n)
}

keyword act <block body> [note <block extra>] {
    [note(1)
    extra
    body
}
```

Case: [keywords/group-holds-brackets.kz](../corpus/keywords/group-holds-brackets.kz)
```kurz
// the group's code holds a list and an index, each `[` and `]` of them skipped as a pair, so the group ends at the `]` after its block
keyword unless <bool ok> <block body> [else <block other>] {
    if !ok {
        body
    } [else {
        xs = [3, 4]
        print("else {xs[0]}")
        other
    }]
}

unless false {
    print(1)
}

unless true {
    print(2)
} else {
    print("c")
}
```

Case: [keywords/group-after-line-break.kz](../corpus/keywords/group-after-line-break.kz)
```kurz
void note(int n) {
    print(n)
}

void then(int n) {
    print(n)
}

// a `[` first on its line starts a group though a `]` ends the line before it: a line break between them makes no index
keyword act <block body> [note <block a>] [then <block b>] {
    [note(1)
    a]
    [then(2)
    b]
    body
}

act {
    print(3)
} note {
    print("a")
} then {
    print("b")
}
```

Case: [keywords/optional-slot.kz](../corpus/keywords/optional-slot.kz)
```kurz
void idle(int gap) {
    print("idle {gap}")
}

// the first use writes the part `idle`, which binds its slot `gap` and fills the group; the second leaves it out, which binds nothing
// and fills nothing of the group
keyword hold <int total> [idle <int gap>] <block body> {
    print("total {total}")
    [idle(gap)]
    body
}

hold 5 idle 2 {
    print("a")
}

hold 6 {
    print("b")
}
```

Case: [keywords/optional-slot-type.kz](../corpus/keywords/optional-slot-type.kz)
```kurz
void idle(int gap) {
    print("idle {gap}")
}

keyword hold <int total> [idle <int gap>] <block body> {
    print("total {total}")
    [idle(gap)]
    body
}

hold 5 idle "two" {
    print("a")
}
```

Case: [keywords/optional-slot-outside.kz](../corpus/keywords/optional-slot-outside.kz)
```kurz
keyword show <int a> [gap <int g>] {
    print(a + g)
}

show 1
```

Case: [keywords/optional-slot-file-name.kz](../corpus/keywords/optional-slot-file-name.kz)
```kurz
int g() => 10

// read with the part `gap` left out, the template's `g` outside a group of `gap` binds no slot, and is `unknown-name` at its line in
// the template whatever the file declares of that name, its function `g` among them: the declaration's error (Q12 and Q29, issue 713)
keyword show <int a> [gap <int g>] {
    print(a + g)
}

show 2 gap 3
```

Case: [keywords/type-slot.kz](../corpus/keywords/type-slot.kz)
```kurz
// `K` takes the type of the value at each use, `int` at the first and `string` at the second; the template ends in an expression,
// so a use gives its value, a `List<K>` (J11)
keyword twice <type K> <K x> {
    List<K> xs = [x, x]
    xs
}

ys = twice 3
print(ys[0] + 1)
zs = twice "a"
print("{zs[1]}!")
print(ys.Count + zs.Count)
```

Case: [keywords/type-slot-unnamed.kz](../corpus/keywords/type-slot-unnamed.kz)
```kurz
keyword show <type K> <int x> {
    List<K> xs = []
    print(x + xs.Count)
}

show 1
```

Case: [keywords/type-slot-named-by-slot.kz](../corpus/keywords/type-slot-named-by-slot.kz)
```kurz
// the type of `<K x>` names `K`, so the template need not write `K` itself
keyword show <type K> <K x> {
    xs = [x]
    print(xs.Count)
}

show 1
show "a"
```

Case: [keywords/type-slot-between.kz](../corpus/keywords/type-slot-between.kz)
```kurz
// a use writes nothing for the type slot, so the expression slots `a` and `b` on its two sides follow each other with no
// fixed word between them, `syntax` at the line of the pattern
keyword show <K a> <type K> <K b> {
    List<K> xs = [a, b]
    print(xs.Count)
}
```

Case: [keywords/name-slot-read-optional.kz](../corpus/keywords/name-slot-read-optional.kz)
```kurz
void note(int v) {
    print("note {v}")
}

// the slot `c` of the part `note` reads the use's name where the use writes the part, inside the group of its part
keyword show <int n> [note <name c>] {
    print(n)
    [note(c)]
}

x = 5
show 1 note x
show 2
```

Case: [keywords/name-slot-read-optional-outside.kz](../corpus/keywords/name-slot-read-optional-outside.kz)
```kurz
void note(int v) {
    print("note {v}")
}

// read inside the group of its part, the slot `c` reads the use's name; read outside it, `c` names nothing where a use leaves the part `note` out: the declaration's error, at its line in the template
keyword show <int n> [note <name c>] {
    print(n)
    [note(c)]
    print(c)
}

x = 5
show 1 note x
```

Case: [keywords/quoted-token.kz](../corpus/keywords/quoted-token.kz)
```kurz
// `"["` and `"]"` are quoted tokens, which a use writes bare
keyword at "[" <int i> "]" <block body> {
    print(i * 2)
    body
}

at [3] {
    print("x")
}
```

Case: [keywords/quoted-word.kz](../corpus/keywords/quoted-word.kz)
```kurz
// `"times"` holds a word, which is the fixed word `times`
keyword run <int n> "times" <block body> {
    mut k = 0
    while k < n {
        body
        k = k + 1
    }
}

run 2 times {
    print("r")
}
```

Case: [keywords/quoted-token-none.kz](../corpus/keywords/quoted-token-none.kz)
```kurz
// `""` holds no token of the language, so it stands for nothing a use can write
keyword at "" <block body> {
    body
}
```

Case: [keywords/quoted-token-two.kz](../corpus/keywords/quoted-token-two.kz)
```kurz
// `"[ ]"` holds two tokens, where a quoted token holds one: the pattern writes `"[" "]"`
keyword at "[ ]" <block body> {
    body
}
```

Case: [keywords/quoted-token-after-expression.kz](../corpus/keywords/quoted-token-after-expression.kz)
```kurz
// `"["` right after the expression slot `a` would go on from its expression as an index, as `else` goes on from one
keyword pair <int a> "[" <int b> "]" {
    print(a + b)
}
```

Case: [keywords/quoted-token-goes-on.kz](../corpus/keywords/quoted-token-goes-on.kz)
```kurz
// `"("` right after the expression slot `a` would go on from its expression as a call, so that the slot would read `1 (2)` whole
keyword call <int a> "(" <int b> ")" {
    print(a + b)
}

call 1 (2)
```

Case: [keywords/quoted-token-starts-part.kz](../corpus/keywords/quoted-token-starts-part.kz)
```kurz
// an optional part starts with a fixed word, and a quoted token `"["` is none
keyword pick <block body> ["[" <int i> "]"] {
    body
    [print(i)]
}
```

### J3 (decided, §9) A use

A use stands where a statement does: the keyword's word first, then what its pattern asks, in its order,
to the end of the line or the closing brace of the pattern's last block (§9, rule 1). A fixed word is
written as it stands, and a quoted token bare, as the one token it holds, so that the token written in
quotes, `"["`, is a string and no `[`, and the use leaves the pattern there, `keyword-no-match` at its line (§9, the owner, 2026-12-03,
issue 713, comment 7384769342, Q10) *(assumed, §9: the token written in quotes and its id are J3's reading of that answer, which names no id
for it)*. An expression slot takes an expression, read as the condition of an `if` is, so
that a `{` after it opens the pattern's block. A block slot takes a block that opens on the line (C1), a
name slot takes a name, and an optional part is written where the use writes its first word, on the line
of the brace that closes the slot before it, as an `if`'s `else` is *(assumed: the build's reading)*. A
keyword's word that `=` follows starts no use: it is `reserved-word` (J9). Nor does a word where the token after it on its line is none that starts a use, a word that ends its line among them: it stands as a name, and is `reserved-word` too (J9). A use starts where that token is `{`, a name, a core word, a literal, `(`, `[` or a prefix operator, `-`, `!`, `~`, `*` or `&`, and no other, `+` and every operator that is no prefix one among them, so that `x = retry + 1` and `x = retry == 1` start no use, and `x = retry - 1` starts one, which lacks its parts, `keyword-no-match` (§9, the owner, 2026-12-04, issue 39, comment 7406616704, Q12 of the product pass, comment 7394845821, read in comment 7396567255, "The build's list", against `-` starting no use, the product pass's default). A word that no keyword of the file
names starts no use, and is an unknown name where it names nothing (V10; §9, the owner, 2026-11-28, issue 667,
comment 7240123573, Q22 (b)). A use that
its pattern does not match is `keyword-no-match` at the line where it leaves the pattern (§9, Q16 (a)).

Case: [keywords/no-match.kz](../corpus/keywords/no-match.kz)
```kurz
keyword repeat <int times> <block body> {
    mut i = 0
    while i < times {
        body
        i = i + 1
    }
}

repeat {
    print(1)
}
```

Case: [keywords/retry-no-else.kz](../corpus/keywords/retry-no-else.kz)
```kurz
// a use with no `else` leaves the pattern where the word `else` was expected, after the body's `}`, at that line (J3)
x = retry 2 {
    1
}
print(x)
```

Case: [keywords/retry-ends-its-line.kz](../corpus/keywords/retry-ends-its-line.kz)
```kurz
// the word `retry` that ends its line starts no use, since neither `{` nor anything that starts an expression follows it on its line: it stands as a name, which a keyword's word cannot be
x = retry
print(x)
```

Case: [keywords/quoted-token-bare.kz](../corpus/keywords/quoted-token-bare.kz)
```kurz
// the pattern holds the quoted token `","`, and the use writes the comma bare at its place
keyword sum <int a> "," <int b> {
    print(a + b)
}

sum 1, 2
```

Case: [keywords/quoted-token.kz](../corpus/keywords/quoted-token.kz)

Case: [keywords/quoted-token-no-match.kz](../corpus/keywords/quoted-token-no-match.kz)
```kurz
keyword at "[" <int i> "]" <block body> {
    print(i * 2)
    body
}

// the use writes the token `[` in quotes, a string, where the pattern's quoted token stands for `[` written bare
at "[" 3 "]" {
    print("x")
}
```

### J4 (decided, §9) A template for each use

At each use the template is filled with what the use wrote and checked as code written by hand (§9, Q1,
"Template per use"). The filled template stands in the use's place as a block, so that the variables it
declares live in that block. An error inside it points at the use's line, and names each name of the template
as the template wrote it, not as the expansion took it, since an error points at the developer's source and
not at the expansion (§9, rule 4); this build does not add the line of the expansion that rule 4 adds to the
error, and names the use's line alone. An error of the template's own code that the check at its declaration
finds (J2) is the declaration's, at its line in the template, and no use reports it (§9, the owner,
2026-12-02, issue 39, comment 7352165437, "The declaration's, once (Recommended)").

Case: [keywords/repeat.kz](../corpus/keywords/repeat.kz)

Case: [keywords/type-error-at-the-use.kz](../corpus/keywords/type-error-at-the-use.kz)
```kurz
keyword repeat <int times> <block body> {
    mut i = 0
    while i < times {
        body
        i = i + 1
    }
}

repeat "two" {
    print(1)
}
```

### J5 (decided, §9) An expression slot, once

An expression slot is evaluated once, where the keyword stands, before the template's code runs, into a
variable of the slot's type, as a function's argument is, the slots in the pattern's order (§9, Q2, "Once,
at the use"). A value of another type gets the error a variable of the slot's type gets (J4), and the
template cannot assign the variable (V7) *(assumed: the build's reading, said back on issue 667, comment 7230457821)*.
The variable is never `unused-variable` (V5), whatever groups a use leaves out, the group that alone reads it
among them, and its value is still evaluated once (§9, the owner, 2026-12-02, issue 39, comment 7352165437,
"No error at the use (Recommended)"). An expression slot of an optional part (J2) is evaluated so where a use
writes the part *(assumed: the build's reading)*, and not at all where the use leaves the part out, which binds
no variable for it, so that the template reads it inside a group of its own part, and a read anywhere else is
`unknown-name` at its line in the template, where the keyword is declared, once, and each use reports nothing
more (E1) (§9, the owner, 2026-12-03, issue 713, comment 7385487426, Q12, "At the declaration").

The type of a type slot (J2) at a use is inferred from the values of the expression slots whose types name it,
`<K key>` and `<List<K> keys>`, as T27 infers the type arguments of a call from its arguments, so that a
literal takes the type another slot fixes, and each slot's variable has the type inferred (§9, the owner,
2026-12-03, issue 713, comment 7383735208, Q9, "Grow mechanism"), every slot whose type names it unified (§9,
the owner, 2026-12-04, issue 713, comment 7406714338, Q15, "Unify, as T27"). Two types that the slots give one
type slot are `type-mismatch` at the use's line, as a value of another type in an expression slot is, an
instance of a class and one of its base, `Dog(...)` and `Animal(...)`, among them, and two instances of
two classes of one base too *(assumed: a reading of the build, not probed for two classes of one base)*,
and not their base (§9, the same
comment, Q27, "`type-mismatch`, as built"); and a use whose slots give a type slot no type, `[]` or `null`,
alone or inside a list, `[null]` or `[[]]`, is `cannot-infer` there, as T27 and M11 give it, the use reporting
nothing more (E1) (§9, the same comment, Q14, "`syntax` at the declaration, `cannot-infer` at the use"; issue
39, comment 7406616704, Q2 of comment 7404855596, "The bare refusal's id", read from the type the values give);
so is a use that leaves out the optional part whose expression slot alone gives the type slot its type, while
the declaration builds (§9, issue 713, comment 7406714338, Q26, "Builds, `cannot-infer`"). A list that holds
`null` beside values, `[null, 1]`, gives the slot the list's own type, the type of its values made nullable,
`List<int?>`, so that `K` is `int?` for `<List<K> keys>` and `int` for `<List<K?> keys>`, as C# infers `int?`
for `new[] { null, (int?)1 }`, where C# needs the cast, CS0826 without it (§9, the owner, 2026-12-09, issue 39, comment 7543506745, "lets do the
recommended for all questions", which takes Q-A3 (a) of comment 7533471023, against `not supported`, as the
build gave).

Case: [keywords/slot-once.kz](../corpus/keywords/slot-once.kz)
```kurz
keyword repeat <int times> <block body> {
    mut i = 0
    while i < times {
        body
        i = i + 1
    }
}

int Count() {
    print("counted")
    return 3
}

mut total = 0
repeat Count() {
    total = total + 1
}
print(total)
```

Case: [keywords/type-error-at-the-use.kz](../corpus/keywords/type-error-at-the-use.kz)

Case: [keywords/optional-slot.kz](../corpus/keywords/optional-slot.kz)

Case: [keywords/optional-slot-type.kz](../corpus/keywords/optional-slot-type.kz)

Case: [keywords/optional-slot-outside.kz](../corpus/keywords/optional-slot-outside.kz)

Case: [keywords/optional-slot-once.kz](../corpus/keywords/optional-slot-once.kz)
```kurz
void idle(int gap) {
    print("idle {gap}")
}

int Gap() {
    print("gap")
    return 2
}

// the use writes the part `idle`, so its slot `gap` is evaluated once, where the keyword stands, before the template's code, and the
// group reads it twice: `Gap()` prints once; the group's code runs from its first word, the part's word (J2), so its first statement
// is the call `idle(gap)` of the function `idle`
keyword hold <int total> [idle <int gap>] <block body> {
    print("total {total}")
    [idle(gap)
    idle(gap + 1)]
    body
}

hold 5 idle Gap() {
    print("a")
}
```

Case: [keywords/type-slot.kz](../corpus/keywords/type-slot.kz)

Case: [keywords/type-slot-two-types.kz](../corpus/keywords/type-slot-two-types.kz)
```kurz
keyword both <type K> <K a> and <K b> {
    List<K> xs = [a, b]
    print(xs.Count)
}

both 1 and "a"
```

Case: [keywords/type-slot-cannot-infer.kz](../corpus/keywords/type-slot-cannot-infer.kz)
```kurz
keyword count <type K> <List<K> keys> {
    List<K> all = keys
    print(all.Count)
}

count []
```

### J6 (decided, §9) Jumps out of a block slot

A `return`, `break` or `continue` in a block slot acts on the function and the loop around the use, as in
C#'s `lock` (§9, Q3, "The enclosing function"). In a block the template runs apart, written `<detached
block job>` (§9, Q10 (a)), a `return`, `break` or `continue`
that would leave the block is `keyword-jump` at its line (§9, Q3). In a plain block slot that the template
puts inside a loop of its own, a `break` or `continue` that would leave the block ends the loop around the
use, as Q3 says, and this build says `not supported` at it, since its expansion would make the jump act on
the template's loop (§9, the owner, 2026-11-28, issue 667, comment 7240123573, Q21 (b)). A plain block slot
that the template puts inside an `attempt`, whose `return` ends its block (§6), is `keyword-jump` at the
slot's line in the pattern (§9, Q24 (a)), and so is one inside a lambda or a function of the template, since
a `return` in it would leave that code *(assumed: the build's reading of Q3, said back on issue 667)*.

Case: [keywords/return-leaves-the-function.kz](../corpus/keywords/return-leaves-the-function.kz)
```kurz
keyword unless <bool ok> <block body> {
    if !ok {
        body
    }
}

int Positive(int x) {
    unless x > 0 {
        return -1
    }

    return x
}

print(Positive(5))
print(Positive(-2))
```

No case: a `break` or `continue` that a template's loop would take is `not supported` by this build, which no
case can expect.

Case: [keywords/return-from-a-detached-block.kz](../corpus/keywords/return-from-a-detached-block.kz)
```kurz
void Run(() => void f) {
    f()
}

keyword apart <detached block job> {
    Run(() => {
        job
    })
}

int F() {
    apart {
        return 1
    }

    return 0
}

print(F())
```

### J7 (decided, §9) Names

A name the template declares is its own, in a string's hole too (L6): no name of the use reaches it, and the use's block reads the
use's variables, as the hygiene of `macro_rules!` gives it (§9, rule 6 *(assumed: said back on issue 667,
not objected to in comment 7215318330)*).
A name slot gives the template's variable of its name the name the use writes, so that the use's block
reads that variable (§9, Q6, "The use names it"); where the optional part that holds the slot is not
written, the variable is the template's own *(assumed: the build's reading, said back on issue 667, comment
7229762585)*. A name the template uses and does not declare reads a function or a type of the file, and
no variable (§9, the owner, 2026-11-28, issue 667, comment 7240123573, Q26 (a)): a variable of the file
that it names, one at the outermost level of the top-level code or state outside a function (R13), is
`unknown-name` at the line where the template writes it, and each use of that keyword reports nothing more
(E1); a variable or a member around a use that it names is `unknown-name` at that line too, since a
function's or a type's name is no variable's (V9), found by the check at the declaration, once, whether a
file uses the keyword or not (J2, J4; §9, the owner, 2026-12-02, issue 39, comment 7352165437, "The
declaration's, once") *(assumed: the build's reading, the id F16's)*. A member after `.` or `?.`, a parameter's name before
`:` in a call and a field's name in the braces of `with` are no variables of the template *(assumed: the build's reading, said back on issue 667, comment 7230457821)*.
The name of a type slot (J2) is the template's own: at each use it takes a fresh name, bound to the type the
use's slots give (J5), so that it hides no type of the use's code, whose block reads its types by their own
names, and the use's code after the use reads them so too (§9, the owner, 2026-12-04, issue 713, comment
7406714338, Q18, "The template's own, hiding nothing", against `redeclared` for a type the template declares
with its name); a variable of the template that takes its name is `redeclared` at its line, as one that takes
the name of a generic function's type parameter is (V9), the text naming the function around it as for that
parameter (§9, the same comment, Q28, "As built"). A type slot named like a type of the file hides that
type in the template's own code alone, where its name is the slot's, and a built-in type's name, `<type int>`,
is a core word, which no slot takes as its name, `reserved-word` at the pattern's line (L12) *(assumed: the
build's reading, which no answer names)*.

A name slot that the template reads and does not declare is the exception to Q26 (a) of issue 667, that a name the
template uses and does not declare reads no variable: at each use it reads what the use's name names
where the use stands, a variable, a parameter, a function or an actor, as Rust's `$c:ident` resolves
where the macro is called (§9, the owner, 2026-12-03, issue 713, comment 7384769342, Q11, "Name slot
reads it"), every name an expression can read there (§9, the owner, 2026-12-04, issue 713, comment
7406714338, Q35, "Whatever an expression reads"), and in the code that runs a detached block apart too
*(assumed: issue 713, Q36, comment 7399211727)*.
The template tells the two readings apart: a slot it declares, as `c = 0` before any read of `c` or
`mut c = 0` does, is its own variable (Q6), and a slot it reads and declares nowhere is read (§9, the
owner, 2026-12-04, issue 713, comment 7406714338, Q32, "From the template"); `c = ...` declares where no
read of `c` comes before it in the template and assigns after one (§9, the same comment, Q51, "The order
rule, kept"). A template that reads a slot and declares it with a type or with `mut`, `print(c)` before
`int c = 1`, reads it as a declaration (§9, the cost named with Q32 of that comment), and the read before that
declaration is `unknown-name` at its line in the template, as a read before a declaration is in any code (V10)
*(assumed, §9: the sentence held to a declaration with a type or `mut`, and the read's error, the build's,
taken by the owner's instruction of 2026-12-09, issue 39, comment 7543506745, for Q-b of comment
7537849984)*; a `c = ...` after a read of `c` assigns, the form Q34 refuses. A template that assigns a slot it reads, `c = 1` after a read of `c`, is `syntax` at that
line in the template (§9, the same comment, Q34, "No, `syntax` at the declaration"). So is an assignment
to an item or to a field through such a slot, `c[0] = 1` or `c.f = 1`, and such a slot handed to a `mut`
parameter, each at its line in the template (§9, the owner, 2026-12-08, issue 39, comment 7521864534, "No
change at all"). A call of a method that changes the value it is called on (M5) through such a slot, `c.Add(1)`, is `syntax` at the template too: the parser holds no types at the declaration, so the checker reports it at the first use whose expansion shows the change, once for the template whatever the count of its uses, and a template stays unreported while no use shows it (§9, the owner, 2026-12-09, issue 39, comment 7543506745, Q-A2, "Checker, at first use (Recommended)").
The error stands at the line of the declaration where the template's own text does not write the call, and a method of a class that assigns the `mut` fields of its instance, which carries no `mut` (K7), is not refused, through an interface either, the reach the cost of the question's option (b) named, "through an interface every implementation" (comment 7544526254) (§9, the owner, 2026-12-09, issue 39, comment 7544707088, "Template's declaration (Recommended)" and "Keep, as built (Recommended)"). Where the template's text writes the call, the error stands at the call's line; a changing method is one that carries `mut`, called on the use's variable or on a value that a path of fields from it reaches; and the value and the block a use gives are the use's own code, which changes the use's variable as any code does
*(assumed, §9: the call's line, the reading of a changing method, and the code around the use)*. A name slot of an
optional part that the template reads and does not declare reads the use's name where the use writes the
part, inside a group of that part, and a read of it outside such a group is `unknown-name` at its line in
the template, once, as an expression slot of a left-out part is (J2; §9, the same comment, Q50, "Read
where the use gives the part"). A name a use gives a read slot that names nothing where the use stands is
`unknown-name` at the use, once, its text V10's with the slot's name *(assumed: issue 713, Q37, comment
7399211727)*; the check at the declaration reads the slot as a name of no type, so that what the use's
name names is checked at each use (J4), as Rust reports an error in each expansion of a macro (§9, the
same comment, Q53, "Kept"): at the declaration no error follows on what such a name names, and every check that hangs on
its type waits for each use *(assumed, §9: the build's reading of Q53)*.

A use whose name for a slot the template declares, `c = 1` with no read of `c` before it, names a
variable where the use stands, a parameter among them, is `redeclared` at the use (V9), its text naming
the keyword and the slot, as C#'s `out var x` is CS0128 where `x` is declared already (§9, the owner,
2026-12-04, issue 713, comment 7406714338, Q52, "`redeclared` at the use"), and so is one that names a
field K7 reads by its name alone *(assumed: the build's reading of Q52)*; a slot declared with a type,
`int c = 1`, is `redeclared` there with V9's own text.
At a use at the top level of a file, a name slot that a template declares at its outermost level names no
variable of the template but a name of the top level (J17; §9, the owner, 2026-12-04, issue 713, comment
7406714338, Q54), which is no top-level variable either (F16; §9, Q40 of that comment), but for the
templates J17 keeps a block *(assumed, §9: the build's readings of Q54)*. Such a template with no block
slot is no block anywhere else: a use of it in a block of the top-level code, a function, a method, a
lambda or an actor is `keyword-place`, one at the outermost level of another template is `not supported`,
and one with `into` is `not supported` at its declaration, whatever uses it (J17).

Case: [keywords/names-kept-apart.kz](../corpus/keywords/names-kept-apart.kz)
```kurz
keyword repeat <int times> <block body> {
    mut i = 0
    while i < times {
        body
        i = i + 1
    }
}

data P(int size)

keyword show <P p> {
    size = p.size + 1
    q = p with { size = size }
    print("size {size} {q.size}")
}

mut i = 100
repeat 2 {
    i = i + 1
}
print(i)

size = 7
show P(1)
print(size)
```

Case: [keywords/name-slot.kz](../corpus/keywords/name-slot.kz)
```kurz
keyword each <int count> [as <name index>] <block body> {
    mut index = 0
    while index < count {
        body
        index = index + 1
    }
}

each 2 as n {
    print(n)
}

each 2 {
    print("x")
}
```

Case: [keywords/free-name-not-captured.kz](../corpus/keywords/free-name-not-captured.kz)
```kurz
keyword show {
    print(x)
}

for x in [1, 2] {
    show
}
```

Case: [keywords/type-slot-own-name.kz](../corpus/keywords/type-slot-own-name.kz)
```kurz
data K(int n)

// the template's `K` is its own: the block of the use reads the file's `K`, as a type and as a constructor, while the
// template's is `int` there; after the use `K` is the file's as everywhere
keyword keep <type K> <K x> <block body> {
    List<K> xs = [x]
    body
    print(xs.Count)
}

keep 5 {
    K k = K(7)
    print(k.n)
}
K after = K(8)
print(after.n)
```

Case: [keywords/type-slot-variable-name.kz](../corpus/keywords/type-slot-variable-name.kz)
```kurz
// a variable of the template that takes the name of its type slot is `redeclared` at its line, as one that takes a generic
// function's type parameter's name is
keyword show <type K> <K x> {
    K = 1
    List<K> xs = [x]
    print(xs.Count + K)
}

show 1
```

Case: [keywords/name-slot-read.kz](../corpus/keywords/name-slot-read.kz)
```kurz
int Twice(int n) => n * 2

void Run(() => void f) {
    f()
}

// each template reads its name slot and does not declare it, so the slot reads what the use's name names where the use stands: a
// variable, a parameter or a function; the template's own `i` takes a fresh name, so a use that gives `i` reads its own `i`
keyword show <name c> {
    i = 0
    print(c + i)
}

keyword call <name f> {
    print(f(6))
}

keyword get <name c> at <int key> {
    print(c[key])
}

// a read in the lambda the template runs apart reads where the use stands too
keyword apart <name c> <detached block job> {
    Run(() => {
        print(c)
        job
    })
}

void Report(int count) {
    show count
}

x = 7
show x
i = 3
show i
call Twice
Report(5)
xs = [10, 20]
get xs at 1
apart x {
    print("job")
}
```

Case: [keywords/name-slot-read-quoted.kz](../corpus/keywords/name-slot-read-quoted.kz)
```kurz
// the name slot `c` is read as a list, and the use writes its index between the quoted tokens `"["` and `"]"`, bare
keyword get <name c> "[" <int key> "]" {
    print(c[key])
}

xs = [10, 20]
get xs[1]
```

Case: [keywords/name-slot-read-nothing.kz](../corpus/keywords/name-slot-read-nothing.kz)
```kurz
keyword show <name c> {
    print(c)
    print(c + 1)
}

// `missing` names nothing where the use stands, so the slot `c` reads nothing: one error, at the use
show missing
```

Case: [keywords/name-slot-read-item-assigned.kz](../corpus/keywords/name-slot-read-item-assigned.kz)
```kurz
// the template reads `c` and does not declare it, so `c` stands for the use's name, and an assignment to an item through it would change the use's list
keyword first <name c> {
    c[0] = 1
}

mut xs = [7]
first xs
print(xs)
```

Case: [keywords/name-slot-read-mut-argument.kz](../corpus/keywords/name-slot-read-mut-argument.kz)
```kurz
void Fill(mut int n) {
    n = 1
}

// the template reads `c` and does not declare it, so `c` stands for the use's name, and `mut c` would hand the use's variable to a parameter that changes it
keyword fill <name c> {
    Fill(mut c)
}

mut x = 7
fill x
print(x)
```

Case: [keywords/name-slot-read-changing-call.kz](../corpus/keywords/name-slot-read-changing-call.kz)
```kurz
// the template reads `c` and does not declare it, so `c` stands for the use's name, and `Add` would change the use's list: the use shows it, and the error stands at the template's line
keyword push <name c> {
    c.Add(1)
}

mut xs = [7]
push xs
print(xs)
```

Case: [keywords/name-slot-read-assigned.kz](../corpus/keywords/name-slot-read-assigned.kz)
```kurz
// the template reads `c` before any declaration of it, so `c` reads the use's name, and `c = 1` after it would assign that name
keyword bump <name c> {
    print(c)
    c = 1
}

mut x = 7
bump x
print(x)
```

Case: [keywords/name-slot-read-optional.kz](../corpus/keywords/name-slot-read-optional.kz)

Case: [keywords/name-slot-read-optional-outside.kz](../corpus/keywords/name-slot-read-optional-outside.kz)

Case: [keywords/name-slot-declared-visible.kz](../corpus/keywords/name-slot-declared-visible.kz)
```kurz
// the template declares its slot `c`, and the use's `x` names a variable where the use stands, which the template's `c = 1` would assign
keyword k <name c> <block body> {
    c = 1
    body
}

void Run() {
    mut x = 5
    k x {
        print("in")
    }
    print(x)
}

Run()
```

### J8 (decided, §9) Keywords inside templates

A template may use keywords, its own among them (§9, Q7, "Yes, depth 64"). Each template is read once, where
it is declared, as a use one level deep: the template is the first level, and a keyword used inside a
template fills its own template one level deeper (§9, the owner, 2026-11-28, issue 667, comment 7240123573,
Q20 (a)). A use that would fill a template at a level past 64 is `keyword-depth` at the line of the use in
the template read at its declaration, the line every token of the expansions inside it takes (J4), whether
or not the file uses the keyword; a use written by hand fills its template at the first level, as the read
at the declaration does, so that it reaches no level that read did not (§9, Q20 (a)). A keyword whose
template uses it again, itself or through another keyword's template, is `keyword-depth` at that use in the
template, since its expansions have no end: no template that reaches its own keyword builds, since nothing
in a template stops its expansion (§9, Q20 (a)).

The read of a template at its declaration takes each type slot (J2) as a type parameter with no limit, as T19
reads the body of a generic function once on its text, so that a member of its type that the template reads is
`unknown-name` at that line, the declaration's error, whatever type a use gives the slot *(assumed: a limit of this build, which reads no limit on a type slot; §9, the owner, 2026-12-04, issue 713,
comment 7406714338, Q16, "Limits and defaults")*. So `==` takes no two values of it, `type-mismatch` (T18), `print` and a string's
hole take none (A4), `no-text`, and a map keyed by it is `not supported` (M9), each at its line in the
template, while a list of it and a generic call that takes it as a type argument are read as in a generic
function *(assumed: the build's readings)*.

Case: [keywords/own-template.kz](../corpus/keywords/own-template.kz)
```kurz
keyword forever <block body> {
    forever {
        body
    }
}
```

Case: [keywords/depth-chain.kz](../corpus/keywords/depth-chain.kz)
```kurz
// a chain of 65 keywords, each template using the one after it: the template of `k0` holds `k1` to `k64` inside each other, a
// depth of 65 with the template itself, past 64, and the error stands at the line of the use that starts it, `k1`; the template
// of `k1` holds a depth of 64 and raises nothing
keyword k0 {
    k1
}
keyword k1 {
    k2
}
keyword k2 {
    k3
}
keyword k3 {
    k4
}
keyword k4 {
    k5
}
keyword k5 {
    k6
}
keyword k6 {
    k7
}
keyword k7 {
    k8
}
keyword k8 {
    k9
}
keyword k9 {
    k10
}
keyword k10 {
    k11
}
keyword k11 {
    k12
}
keyword k12 {
    k13
}
keyword k13 {
    k14
}
keyword k14 {
    k15
}
keyword k15 {
    k16
}
keyword k16 {
    k17
}
keyword k17 {
    k18
}
keyword k18 {
    k19
}
keyword k19 {
    k20
}
keyword k20 {
    k21
}
keyword k21 {
    k22
}
keyword k22 {
    k23
}
keyword k23 {
    k24
}
keyword k24 {
    k25
}
keyword k25 {
    k26
}
keyword k26 {
    k27
}
keyword k27 {
    k28
}
keyword k28 {
    k29
}
keyword k29 {
    k30
}
keyword k30 {
    k31
}
keyword k31 {
    k32
}
keyword k32 {
    k33
}
keyword k33 {
    k34
}
keyword k34 {
    k35
}
keyword k35 {
    k36
}
keyword k36 {
    k37
}
keyword k37 {
    k38
}
keyword k38 {
    k39
}
keyword k39 {
    k40
}
keyword k40 {
    k41
}
keyword k41 {
    k42
}
keyword k42 {
    k43
}
keyword k43 {
    k44
}
keyword k44 {
    k45
}
keyword k45 {
    k46
}
keyword k46 {
    k47
}
keyword k47 {
    k48
}
keyword k48 {
    k49
}
keyword k49 {
    k50
}
keyword k50 {
    k51
}
keyword k51 {
    k52
}
keyword k52 {
    k53
}
keyword k53 {
    k54
}
keyword k54 {
    k55
}
keyword k55 {
    k56
}
keyword k56 {
    k57
}
keyword k57 {
    k58
}
keyword k58 {
    k59
}
keyword k59 {
    k60
}
keyword k60 {
    k61
}
keyword k61 {
    k62
}
keyword k62 {
    k63
}
keyword k63 {
    k64
}
keyword k64 {
    print(1)
}
```

Case: [keywords/nested-and-before.kz](../corpus/keywords/nested-and-before.kz)

Case: [keywords/type-slot-member.kz](../corpus/keywords/type-slot-member.kz)
```kurz
// at the declaration `K` is a type parameter with no limit, which has no member, though the use's `string` has `ToUpper`
keyword shout <type K> <K x> {
    K y = x
    print(y.ToUpper())
}

shout "abc"
```

Case: [keywords/type-slot-equals.kz](../corpus/keywords/type-slot-equals.kz)
```kurz
// at the declaration `K` is a type parameter with no limit, so `==` takes no two values of it, though the use's `int` has `==`
// (assumed)
keyword same <type K> <K x> {
    K y = x
    print(y == x)
}

same 1
```

Case: [keywords/type-slot-text.kz](../corpus/keywords/type-slot-text.kz)
```kurz
// at the declaration `K` is a type parameter with no limit, which has no text to print, though the use's `int` has one
// (assumed)
keyword say <type K> <K x> {
    K y = x
    print(y)
}

say 1
```

### J9 (decided, §9) No redefinition

A keyword cannot be declared as a built-in keyword, nor as another keyword (§9, rule 8). A built-in
keyword is a core word of L18, a type's name of L19 or a word of a form that stands where a statement
starts: `keyword`, `within`, `test`, `check`, `advance`, `mock`, `const`, `attempt`, `restart`, `stop`,
`escalate`, `parallel` (Z1) and `allow` (E5); `retry` and `every`, the keywords of `std/` (J14; §9, Q19 (a), and the owner, 2026-11-28,
issue 667, comment 7240123573, Q25 (a)), are other keywords, which no file declares again; a keyword is
declared once in a file. Each of these is `keyword-redefined` at the word. The words `retry` and `every`
are no names in any file (§9, Q25 (a)), and a keyword's word is no name in its file, in the same places
(§9, the owner, 2026-11-28, issue 667, comment 7243136952, Q30 (a)): before `=`, where an expression
stands, and as the name a declaration, a parameter or a lambda's parameter gives,
each is `reserved-word` at its line (L12); so is either word, and a keyword in its file, as the name of
a member after `.` or `?.` and of a field after `with` or `equal by`, `s.retry` among it (§9, the owner,
2026-11-29, issue 39, comment 7253278867, Q1); where an expression stands, a file's keyword is so only
where no use of it as an expression starts (J11), so that `twice(3)` of a keyword `twice <int n>` is a use
*(assumed, §9: Q30 (a) and Q2 of 2026-11-29 read together)*.
Since `std/` declares `retry` (J14) and `every` (J15), each word starts a use where a use of a file's keyword starts (J3,
J11), so that where an expression stands it is `reserved-word` only where no use of it starts, as a
file's keyword is: `retry(3)` and `every(3)` at the start of a statement, and `while retry {`, where a
`{` follows the word in the condition before the block of an `if`, a `while`, a `for` or a `match`, are
uses that lack their parts, `keyword-no-match` (J3), as a use of a file's keyword is, and the word stays
`reserved-word` where a name is declared *(assumed: §9, R3 of the product pass, issue 667, comment
7342498754, read for `every` as for `retry`)*.

Case: [keywords/core-word.kz](../corpus/keywords/core-word.kz)
```kurz
keyword while <block body> {
    body
}
```

Case: [keywords/word-is-no-name.kz](../corpus/keywords/word-is-no-name.kz)
```kurz
keyword twice <block body> {
    body
}

twice = 2
```

Case: [keywords/std-word.kz](../corpus/keywords/std-word.kz)
```kurz
keyword every <block body> {
    body
}
```

Case: [keywords/std-word-is-no-name.kz](../corpus/keywords/std-word-is-no-name.kz)
```kurz
long retry = 3
```

Case: [keywords/std-word-is-no-member.kz](../corpus/keywords/std-word-is-no-member.kz)
```kurz
string s = "a"
print(s.retry)
```

### J10 (decided, §9) The grant

A keyword is declared by a package that has the grant `keywords`, and a package that uses its keywords
needs nothing (§9, the owner, 2026-10-30, "Definer, `allow keywords`"). While the build reads no
`project.kz`, only `std/` and a case whose header grants `keywords`, `// allow: keywords` as `raw`'s is
(R7), may declare a keyword (§9, Q15 (a)); the build grants it to `std/`, which declares `retry` (J14),
and a case's header line is the one grant it reads for a program. A declaration without the grant is
`keyword-grant` at its line.

Case: [keywords/no-grant.kz](../corpus/keywords/no-grant.kz)
```kurz
keyword twice <block body> {
    body
    body
}

twice {
    print(1)
}
```

### J11 (decided, §9) A keyword as an expression

A keyword can stand as an expression, whose value is its expansion's (§9, Q4, "Yes"), and where it may
stand is read from its template's shape (§9, Q11 (a)): a template of declarations stands where declarations
do, a template whose last statement is an expression may also stand as an expression, with that
expression's value, and any other template stands as a statement (§9, Q11 (a) of issue 667, comment
7229158580). A template whose last statement is a use of another keyword, written there as a statement,
ends in an expression where that keyword's template does, and a use as an expression of it has the value
of that use, as a block's last expression gives its value (§9, the owner, 2026-12-01, issue 39, comment
7306828735, point 1, "Its value, as built (Recommended)"). A use as an expression whose template ends in
no expression is `keyword-place` at the use (§9, Q16 (a)); a use inside a template is so at the line
where the template writes it, once, since each template is read once at its declaration, whether or not
the file uses its keyword, and each use of that keyword reports nothing more (§9, Q20 (a); E1). The use's
type is that expression's, read at each use as the rest of its expansion is (J4). *(assumed, §9: the
build's reading: a template ends in an expression where its last statement is an expression alone, with
no `=` after it, a value, a name, a call, an operator or a `loop` (C11) among them, or such a use of
another keyword; every other last statement, a declaration, an assignment, a `return`, a `break`, a
`continue`, a `throw`, an `if`, a `match` that starts its statement, a `while` or a `for` loop or a block
slot among them, ends it in no expression)* *(assumed, §9: the build's reading: a use as an expression
starts where a `{`, or an expression on the word's line, follows the word, and it ends where its pattern
ends, so that an expression slot at the pattern's end takes the whole expression after it (J3); where no use starts, the word alone of a keyword
whose pattern is not empty among them, `x = twice`, the word is `reserved-word` (J9).)* A use of a keyword
whose pattern is empty starts and ends at its word alone (J2), and an operator after a use that ends in
a block goes on from its value, `timed { ... } + 1` (§9, the owner, 2026-12-01, issue 39, comment
7313102556, Q-A, "Keep as built (Recommended)" for each). The expansion runs
where the use is evaluated, after the operands on its left, where `&&` or `||` reaches it, and at each
round of a loop; a use stands wherever an expression stands that starts no statement, and a place that
takes no such expression, a parameter's default or a `const`, refuses it with that place's own error, as
it refuses a `match`, a parameter's default with `default-not-constant` (F12); and a template that ends in
a call with no value gives a use with no value, which a place of a value refuses as it refuses such a
call, with `syntax` (O10) (§9, the owner, 2026-11-29, issue 667, comment 7253278614, Q1, Q2 and Q4 of
comment 7248104738, the option of Q4 naming O10). *(assumed, §9: the build's reading: a `const` is the
default of a constant type parameter, `<const int N = seven>`, which refuses it with `default-not-constant`
(F12, T35), as a parameter's default does, each at the line of the default, and the condition of a
`const assert`, which refuses it with `not supported` at the `const assert`'s line, as a condition beyond
what the build evaluates while the program compiles (T37); a use with no value is `syntax` at the line where
the use starts.)* A template that ends in a `loop` none of whose breaks gives a value gives a use with no
value too, a `loop` with no value used as a value (C11, O10), `syntax` at the line where each use whose
value is used starts, and nothing at its declaration or where no use stands (§9, the owner, 2026-12-04,
issue 39, comment 7406616704, Q11 of the product pass, comment 7394845821, "`syntax` at each use whose
value is used", against `keyword-place` at the declaration); a `loop` with no `break` at all is such a
`loop`, and a use written in another keyword's template is `syntax` at the line where that template
writes it, once, at that template's declaration, whether or not the file uses that keyword (J8)
*(assumed, §9: the build's reading)*. A use as an expression whose statements end on every path, as F3 reads a block that
ends, a `return` and a `throw` among its endings, ends the statement that holds it where
the build reads that statement as running the use on every path, as a block statement that ends does (F3)
*(assumed, §9: the build's reading: it reads a use in an expression statement's expression, a
declaration's value, an assignment's target and value and the condition of an `if` and of a `while`,
through a parenthesis, the operand of an operator, a conditional's condition, a call's callee and
arguments, a member's target and an index; it does not read one in a `match`'s subject, a `for` loop's
collection, a list's items and a string's holes, which run on every path too, nor in what runs on some
paths alone, the right side of `&&`, `||` and `??`, the sides of a conditional, what a chain of `?.` or
`?[` skips and a lambda's body, so that a use that ends in any of those places leaves its statement
completing)*.

Case: [keywords/expression-value.kz](../corpus/keywords/expression-value.kz)
```kurz
// the use's value is the template's last statement, an expression, after the statements before it
keyword twice <int n> {
    m = n * 2
    m
}

print(twice 3)
```

Case: [keywords/expression-string.kz](../corpus/keywords/expression-string.kz)
```kurz
// a `string` the template makes is the use's value after the block of the expansion ends
keyword greet <string who> {
    s = "hi {who}"
    s
}

print(greet "ann")
```

Case: [keywords/expression-after-block.kz](../corpus/keywords/expression-after-block.kz)
```kurz
// a use ends where its pattern ends, at the `}` of its block, so `+ 1` goes on from its value
keyword timed <block body> {
    body
    1
}

v = timed {
    print("in")
} + 1
print(v)
```

Case: [keywords/expression-word-alone.kz](../corpus/keywords/expression-word-alone.kz)
```kurz
// a keyword whose pattern is empty starts a use at its word alone (J11; the owner, 2026-12-01, issue 39, comment 7313102556, Q-A,
// "Keep as built")
keyword seven {
    7
}

print(seven + 1)
```

Case: [keywords/expression-place.kz](../corpus/keywords/expression-place.kz)
```kurz
keyword twin <block body> {
    body
    body
}

x = twin {
    print(1)
}
print(x)
```

Case: [keywords/expression-no-value.kz](../corpus/keywords/expression-no-value.kz)
```kurz
// a use as an expression whose template ends in a call with no value is a `void` success used as a value (O10)
keyword hi <block body> {
    body
    print(1)
}

x = hi {
    print(2)
}
print(x)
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

### J12 (decided, §9) The list that uses add to

Each use of a keyword whose pattern names a list adds an entry to it, and the program reads the list at its
start (§9, Q5, "A list read at start"). The list is named by a clause after the pattern, `keyword route
<verb v> <string path> <method handler> into routes { Route(v, path, handler) }`, where `routes` is a list
declared at the top level of the keyword's package and the template's value is the entry; a use that
adds an entry stands at the top level of a file, and the entries are read in the order of the files'
paths, then of the uses in each file (§9, Q12 (a), Q13 (a), Q14 (a)). The list is a top-level variable of
the keyword's package, a list of the template value's type, which code reads as any list, and the build
fills it from the uses it reads (§9, the owner, 2026-11-28, issue 667, comment 7240123573, Q27 (a)).
While the build reads no package, the one file it reads is the keyword's package (§9, the owner, 2026-11-29, issue 667,
comment 7253278614, Q32 (a)), and the files of a folder that is a program (F10) are together *(assumed, §9)*. The author declares the list at the top level with its type and no value,
`List<Route> routes`, and it is read-only, so that a change of it is the error a change of a variable
without `mut` is (§9, Q33 (a), Q39 (a), and Q40 of comment 7255855111). That form declares a list only
where an `into` names it, and elsewhere it is an error (§9, Q40, "else an error"): `List<int> xs` that no
`into` names is `syntax` at its line, as a declaration with a type and no value is wherever no rule gives
it a meaning (§8, E4; the owner, 2026-12-02, issue 696, comment 7342054272, "syntax naming J12"). A list an `into` names that the
file declares with `mut` or as another type than a `List` is `keyword-entry` at the declaration, and one
that the file declares with a value, or does not declare at all, is `keyword-entry` at the `into` *(assumed: the build's
reading, its id that of the list J12 names)*.

Each entry is a value the build computes: what a parameter's default holds (F12), and a lambda that
captures nothing (§9, Q34 (a), and Q41 of comment 7255907243). An entry takes one of these forms and no
other: a constant, a literal or literals T6 folds, `-1` and `2 * 3` among them; a `data` value made of
such values, `Route("/a", x => x)`, whose fields of its primary constructor take each argument or default;
a name the use's expansion bound to such a value, a slot's value among them; and a lambda that captures
nothing, one that reads no variable outside its parameters, since a lambda captures every variable around
it that it reads, a top-level variable of the file among them (F11). Any other entry is
`keyword-entry-value` at its use: a call of a function, a lambda that captures a variable, an operator on
a name the use's expansion binds, `n * 2` and `-n` of a slot `n`, since such a name, a slot's among them,
takes no part in T6's fold, whatever value the use writes for it, a string with a hole, `"/{p}"`, and
a member read that T6 does not fold, `r.Path`, while `int.MaxValue - 1` is a constant T6 folds (T2)
*(assumed: the build's reading of where a value the build computes ends)*. An entry of another type than
the list's items is `type-mismatch` at its use, as a value of one type where another is required is (T1;
§9, Q37 (a), each entry held to the list's type; assumed: the id and the line). The build lays the list
out as constant data, as `linkme` lays out its static array: one block that is never freed, its count
marked as D8's constant is, its entries' `data` values constants beside it and a lambda's entry the
address of its code with no environment, so that nothing runs at the program's start and the list costs
nothing at run time but its bytes (§9, Q27 (a); the owner, 2026-12-01, issue 39, comment 7326739204, "Build
it as data now"). A copy of the list that code changes is the program's, made where the change copies the
list, as for any list other values hold (M3), and a loop that takes the list (U12) empties the places of
such a copy *(assumed: the build's reading)*. A value of a case of a union that keeps its tag, `"a"` where
the item is a `string?`, is laid out as the case's number and the value at the room's offset, and a `data`
value whose type has fields in its body (D16) is laid out with each field the constant its initializer folds to, read
with the fields before it bound to their constants, as a copy binds a constant parameter (T35) (§9, the
owner, 2026-12-02, issue 39, comment 7338240726, on comment 7328350851, "Lay out both as data"). An
initializer that folds to no constant, one that calls a function among them, makes its entry
`keyword-entry-value` at its use, as a call is (Q34 (a)), and this build says
`not supported` to a value of a union where another union is required, at its use, and to a `data` value
that an entry makes through a field's default written in another file, whose type has fields of its body
(D16), at the use, a limit of this build *(assumed: the build's readings)*. A generic `data` type in a
relation of inheritance, which this build says `not supported` to where code makes or lays out a value of
it, and not at its declaration (D6, T19), is so in an entry too, as the list's item type or as the type of
the value an entry makes, at the use *(assumed: a limit of this build)*.

A use anywhere but the top level of the file, in a function, a block, a loop or another keyword's
template, and a use as an expression, which has no value, are `keyword-entry` at the use, never J11's
`keyword-place` there (§9, Q35 (a), Q36 (a), "J11 does not apply"); two keywords may add to one list, each
entry held to its type (§9, Q37 (a)). A template with `into` that ends in no expression, in any ending J11
reads as none, a declaration, an assignment, an `if` and a `while` or a `for` loop among them,
or in a call with no value is `keyword-place` at its declaration, with J11's
text (§9, Q38 (a) of comment 7249420175, which names the call with no value; for the `while`
and the `for` loop, §9, the owner, 2026-12-03, issue 39, comment 7372015498, B2, "Entry-value at use",
which reads Q38 (a)'s "loop" as those two), once for each keyword,
whether or not the file uses the keyword, as J8 reads a template at its declaration (§9, the owner,
2026-11-28, issue 667, comment 7240123573, Q20 (a), "At declaration, as now"). A use as an expression of
a keyword whose template ends in one of these endings is then `keyword-entry` at the use beside it, each
error at its line, for each of these endings (§9, the owner, 2026-12-02, issue 39, comment 7348389166,
"Both, each at its line (Recommended)"), and a use as a statement reports nothing more (E1)
*(assumed: the build's reading)*. A `loop` at the template's end is an expression J11 reads as a value
and none of these endings. Where its breaks give values, a `break` with a value counting where it has no label and stands
in no `loop`, `while` or `for` inside the template's `loop`, or where its label names that `loop` *(assumed, §9: the
build's reading)*, the entry it makes is `keyword-entry-value` at
its use, as the build computes no loop (§9, the owner, 2026-12-03, issue 39, comment 7372015498, B2,
"Entry-value at use", against `keyword-place` at the declaration for such a `loop`). Where none of its
breaks gives a value, the entry is `syntax` at the line of each use as a statement, and nothing where no use
stands (§9, the owner, 2026-12-04, issue 39, comment 7406616704, Q11 of the product pass, comment
7394845821, "`syntax` at each use whose value is used", against `keyword-place` at the declaration, once,
which the owner's answer of 2026-11-28, issue 667, comment 7240123573, Q20 (a), "At declaration, as now",
gives the endings before it), since the template's value is the entry the use adds, so that the value of
each such use is used, a `loop` with no value used as a value (C11, O10) *(assumed, §9: a reading of Q11,
the build's, taken by the owner's instruction of 2026-12-09, issue 39, comment 7543506745, for Q-a of
comment 7537849984)*. A use as an expression of a keyword whose `loop` gives values at its breaks is
`keyword-entry` beside `keyword-entry-value`, both at the line of the use, the use's two mistakes, as B2 gives the entry
`keyword-entry-value` at each use and comment 7348389166 reports both mistakes *(assumed, §9: Q11 of the product pass of
issue 39, comment 7631800525, taken at its default by the owner's instruction of 2026-12-09, issue 39, comment
7543506745)*, and one
whose `loop` gives no value at its breaks is `keyword-entry` beside `syntax`, each at the line of the use, the
use's two mistakes, as comment 7348389166 reports both (§9, the owner, 2026-12-13, issue 39, comment 7671176767, Q2 of the reading of pull request 792's round, "Both errors").

Case: [keywords/into-list.kz](../corpus/keywords/into-list.kz)
```kurz
data Route(string Path, (int) => int Handler)

keyword route <string path> to <(int) => int handler> into routes {
    Route(path, handler)
}

route "/double" to x => x * 2

List<Route> routes

route "/square" to x => x * x
route "/neg" to x => -x

for r in routes {
    h = r.Handler
    print("{r.Path} {h(3)}")
}

print(routes.Count)
```

Case: [keywords/into-rooms.kz](../corpus/keywords/into-rooms.kz)
```kurz
// `"a"` and `3` stand in the rooms of a `string?` and an `int?`, and `Twice` is the constant its initializer folds to
data Tag(string? Text, int? Count, int Base) {
    pub int Twice = Base * 2
}

keyword tag <string t> count <int n> into tags {
    Tag(t, n, n)
}

keyword bare <int n> into tags {
    Tag(null, null, n)
}

List<Tag> tags

tag "a" count 3
bare 5

for t in tags {
    text = t.Text ?? "-"
    count = t.Count ?? -1
    print("{text} {count} {t.Twice}")
}

print(tags.Count)
```

Case: [keywords/into-away-from-top-level.kz](../corpus/keywords/into-away-from-top-level.kz)
```kurz
data Route(string Path, (int) => int Handler)

keyword route <string path> to <(int) => int handler> into routes {
    Route(path, handler)
}

List<Route> routes

void Add() {
    // an entry is added at the top level of the file alone
    route "/f" to x => x
}
```

Case: [keywords/into-entry-value.kz](../corpus/keywords/into-entry-value.kz)
```kurz
data Route(string Path, (int) => int Handler)

keyword route <string path> to <(int) => int handler> into routes {
    Route(path, handler)
}

factor = 2

List<Route> routes

route "/times" to x => x * factor

print(routes.Count)
```

Case: [keywords/into-entry-type.kz](../corpus/keywords/into-entry-type.kz)
```kurz
keyword name <string n> into names {
    n
}

keyword num <int n> into names {
    n
}

List<string> names

num 3

print(names.Count)
```

Case: [keywords/into-read-only.kz](../corpus/keywords/into-read-only.kz)
```kurz
data Route(string Path, (int) => int Handler)

keyword route <string path> to <(int) => int handler> into routes {
    Route(path, handler)
}

List<Route> routes

route "/one" to x => x

routes.Add(Route("/two", x => x + 1))
```

Case: [keywords/into-template-without-value.kz](../corpus/keywords/into-template-without-value.kz)
```kurz
keyword note <string text> into notes {
    string t = text
}

List<string> notes

note "a"
```

Case: [keywords/into-folded-limit.kz](../corpus/keywords/into-folded-limit.kz)
```kurz
// a member of a type that T6 folds is a constant, and an operator over it folds too, so both are values the build computes
keyword lim into xs {
    int.MaxValue - 1
}

keyword top into xs {
    int.MaxValue
}

List<int> xs

lim
top

for x in xs {
    print(x)
}
```

Case: [variables/typed-no-value.kz](../corpus/variables/typed-no-value.kz)
```kurz
// a type and a name with no value, a list that no keyword's `into` names, is one `syntax` at its line, naming J12
List<int> xs

print(1)
```

### J13 (decided, §9) `kurz expand`

A command shows what each use expands to (§9, rule 4, "kurz expand + editor"): `kurz expand FILE` prints
the file with each use replaced by its expansion, each expansion under a comment that names the use's line,
and exits with 1 and the errors where the file does not check (§9, Q17 (a)). A use inside an expansion is
printed expanded, and the printed file holds the fresh names J7 takes, so that it checks as it stands (§9,
the owner, 2026-11-28, issue 667, comment 7240123573, Q28 (a) and (a)). No expansion it prints holds a group of a
template (J2), only the code of the parts the use wrote, while a declaration it prints keeps its template as written (§9, rule 4) *(assumed: the product pass's default,
comment 7258061080, Q11)*. An expansion it prints writes the types a use gave its type slots, `List<int>`
where the template writes `List<K>`, in the place of the fresh name a type slot takes, unlike the fresh names of
the template's variables, which it holds *(assumed: Q20 of the product pass, issue 713, comment 7397062869)*. An expansion it prints holds no quoted token of the pattern, since an expansion is the
template filled (J4) and holds no token of the pattern *(assumed: issue 713, Q38, comment 7399211727, read by the default of
the product pass of issue 39, comment 7529862319, which no answer names)*, and it prints a name slot the template reads as
the use's name (J2, J7) *(assumed: issue 713, Q38, comment 7399211727)*. The command `kurz` has no `expand` in this build.

No case: no command of the build prints an expansion.

### J14 (decided, §9) The keywords of `std/` and of a package

The keywords of `std/` come with the prelude, and a package's keywords are named in the file's `use`
line (§9, Q8, "In the prelude"); `pub keyword` makes a keyword visible outside its package (§9
*(assumed: said back on issue 667, not objected to in comment 7215318330)*). `retry` is one of them,
`keyword retry <int times> [as <name n>] <detached block body> else <detached block fallback>`, its template a
loop over `attempt`, and the one `retry`, §6's form with no count retired (§9, the owner, 2026-11-28, issue
667, comment 7236862510, Q19 (a) of comment 7229762585; its name slot and its detached body, the owner,
2026-11-28, comment 7240123573, Q23 (a) and Q24 (a); its part `else` required, the owner, 2026-12-02,
comment 7349234951; its detached fallback, the owner, 2026-12-02, issue 39, comment 7355261565, so that a
`break`, `continue` or `return` in the fallback is `keyword-jump` at its line (J6), as one in the body is). The build's `std/` declares `retry` and `every` (J15), which every
file uses with no grant and no `use` line, as it sees the types of the prelude (W1); it reads no package. Its `every`
retired, by the owner's answers of 2026-12-02 (§10, issue 667, comment 7350253807, E4, and comment 7350292767, E11), the
`not supported` that a use of `every` was while `std/` declared it not (§9, the owner, 2026-11-28, issue 667, comment
7243136952, Q29 (a)).

A use of `retry` runs its body in an `attempt` (U46) at most `times` times in all, with no pause between
the runs; a run fails where its `attempt` gives `Crashed`, a throw of the body, `callee-crashed`,
`actor-gone` and `call-timeout` among them, and once the chain's deadline passed a further run is
dropped at once; `as n` counts the runs from 1; the value is the body's or the fallback's, and the
fallback reads nothing of the crash; a count under 1, a literal among them, is `retry-count` at the use,
before the body runs; and each failed run writes its own `Error` log line, as an `attempt` does (U50) (§9,
the owner, 2026-11-29, issue 667, comment 7247937713, rules 1 to 5, 7 and 8). Its rule 6, a use with no
`else` giving the last run's union, is retired: the part `else` is required, and a use with no `else`
matches no pattern, `keyword-no-match` (J3) (§9, the owner, 2026-12-02, issue 667, comment 7349234951,
"Strict check; `else` required", since the check of the template with its groups left out (J2) refused
the declaration of `std/` with no `else`, `unlisted-case`), at the line where the word `else` was
expected, the line of the body's `}` (J3, E1) (§9, the owner, 2026-12-02, issue 39, comment 7358749269
(Q5), "Where else is missing"). The value has the body's type: the fallback is
the arm of the `else` of the template's `attempt`, and a fallback whose value that type does not take is
`type-mismatch` at the fallback's value (O5, T1), a fallback that gives no value being no value this
clause reads, while an `int` fallback after a `double` body stands as a `double` (T1) *(assumed: §9, Q2
of the product pass, comment 7355629429)*. A body and a fallback of which one gives a value and the other
none are `syntax`: a body with none makes a use as a value `syntax` at the use's line, an `attempt` whose
block gives no value used as a value (U46, O10), and at a use as a statement makes a fallback that is a
value on its own, no call, `syntax` at that value, a value on its own being no statement (F5, E4), while a
fallback that is a call with a value runs there as a statement does; a body with a value makes a fallback
with none `syntax` at a use as a value and as a statement alike, at its call where it ends in a call with
a `void` success, used where the body's type is (O10), at its last statement where it ends in a
declaration, an assignment or another statement, an arm of `else` that completes with no value (O5),
and at the line where its block opens, the line of `else`, where it is empty
*(assumed: §9, the build's reading of O5 and O10)*. The count is read once, before its check and the first run, as an expression slot
is (J5) *(assumed: §9, Q1 of the product pass, comment 7355629429)*, and a count that is no `int` is `type-mismatch` at the use (J5, T1)
*(assumed: §9, Q6 of the product pass, comment 7355629429)*. A body
that calls an actor or sends to one, in the body or through a function or a method of the file that it
calls, at any depth, is `not supported` at the body's call (§9, the owner, 2026-11-29, issue 667, comment
7247937713, "No actor messages in body"), and so is a call of a lambda value in the body (§9, the owner,
2026-12-02, issue 39, comment 7355261565, "Refuse the call") and in such a function *(assumed: §9, the
build's reading of that answer's "with no gap the walk leaves")*, so that of
the crashes rule 1 names, `callee-crashed`, `actor-gone` and the `call-timeout` of a call that waits
reach no run through the body or a function of the file in this build, while a function of `std/` that
the body calls is not walked for messages *(assumed: §9, the build's reading)*. A lambda literal that the body defines and does not call is not read; a
literal passed to a call of `std/` or of the build is read as the body is, and a lambda value passed to
such a call, which calls it, is `not supported` at the body's call, as a call of it is *(assumed: §9,
the build's readings)*. A use of `retry` in a keyword's template is read where the template is declared
(J2): a message that the template's own code sends is `not supported` there, once, at its line in the
template, whether a file uses the keyword or not, and at no use, while one that a block a use writes sends
is the use's, at its line (§9, the owner, 2026-12-03, issue 39, comment 7372015498, QB2, "Declaration,
once"). The count is checked by a function of `std/` with no `pub`, which no file names and the
expansion reaches (§9, the owner, 2026-12-02, issue 667, comment 7338241330, Q9). The error line of
`retry-count` names the use's file and line, with no text after it, a crash inside that function names
the use's line, and a run past the chain's deadline is dropped by its `attempt`'s own check, `call-timeout`
at the use (U49), which is no `Crashed` that the `else` takes, so that the fallback does not run
*(assumed: §9, R1, R2 and R4 of the product pass, comment 7342498754)*. A file the build checks without
`std/` reads no template of `std/`, and a use of `retry` there is `not supported` at the use, as an
`attempt` is there *(assumed: §9, Q7 of the product pass, comment 7355629429)*. The template
breaks out of a `loop` (C11) with the `attempt` of the last run and, at every other run, with an
`attempt` whose `else` starts another run, so that the body stands in two `attempt`s, the second a copy
(J4), each error of the body reported once for each place the body has it, the copy adding none; a body
of one expression gives its value, a body of more statements none (U46); and the two `attempt`s are
found by their place in the template's `loop`, so that an `attempt` or a use of `retry` in the fallback
is the fallback's code *(assumed: §9, the build's readings)*. `move` in the body of a variable from outside
it reads as `copy`, a copy of the instance for each run, which leaves the variable as it was, and draws the
warning `move-copies` at the `move` (U47) (§6, the owner, 2026-12-04,
issue 519, comment 7406725057, AM4, "A copy for each run" and "The copy warning", against `not supported`
with a text that names the second run, the first run alone, and a compile error that asks for `copy x`
written; for the id: §6, the owner, 2026-12-08, issue 39, comment 7523432942, Q-a, "Decided by Q2/Q3"), once
for each `move` written, though the template holds the body twice, as an error of the body is reported
*(assumed: §9, the build's reading, which AM4's answer does not name)*. A body inside the block of an `attempt` or a statement of a `parallel` block copies so from the
instance the block took, and the block of an `attempt` or a statement of a `parallel` block inside the body
takes that run's copy with `move`, the warning at that `move` (§6, the owner, 2026-12-04, issue 519,
comment 7408462055, Q2, "Copy per run from the block", and Q3, "Copy per run, chain inward", each against
the refusal the build gave). A read of the variable in such a block after the `retry` whose body moved it
is `used-after-move` at the read, since the block took the variable where it starts, so that a read with no
word ends for the code after the `retry` though each run moved a copy of it (U47) (§6, the owner, 2026-12-08, issue 39, comment
7523432942, Q-b, "used-after-move at both"). The read so refused is a read with no word, and a `copy` or a `move` of the variable in that block after such a `retry`, or a second such `retry`, builds (§6, the owner, 2026-12-09, issue 39, comment 7543506745, "lets do the recommended for all questions", which takes Q-A1 (a) of comment 7532479003). A `move` in the body is the one site at which the build warns `move-copies`
*(assumed: §6, the build's reading of AM4's answer with issue 736's option)*.

Case: [keywords/retry-move-read-after.kz](../corpus/keywords/retry-move-read-after.kz)
```kurz
class Cart(mut int Items)

int Grow(move Cart c) {
    c.Items = c.Items + 1
    return c.Items
}

// the body of the `retry` writes `move cart` inside the block of an `attempt`, so the block took `cart` where it starts and each
// run copies from the instance the block took: the read of `cart` in the block after the `retry` reads what that `move` took
cart = Cart(2)
v = attempt {
    grown = retry 3 { Grow(move cart) } else { 0 }
    return grown + cart.Items
} else {
    Crashed c => 0
}
print(v)
```

Case: [keywords/retry-value.kz](../corpus/keywords/retry-value.kz)
```kurz
// a run that throws is a failed run, and the body runs again with the run's number, at most three times in all
int Work(int k) {
    print("work {k}")
    if k < 3 {
        throw "fail {k}"
    }

    return k * 10
}

x = retry 3 as k {
    Work(k)
} else {
    0
}
print(x)
```

Case: [keywords/retry-else.kz](../corpus/keywords/retry-else.kz)
```kurz
// the last run crashed too, and the value of `else` stands, which reads nothing of the crash
int Work(int k) {
    print("work {k}")
    if k < 3 {
        throw "fail {k}"
    }

    return k * 10
}

y = retry 2 as k {
    Work(k)
} else {
    -1
}
print(y)
```

Case: [keywords/retry-as-attempt.kz](../corpus/keywords/retry-as-attempt.kz)
```kurz
// `as attempt` names the run's number too, and a body with no value stands as a statement
retry 2 as attempt {
    print("try {attempt}")
} else {
    print("no")
}
```

Case: [keywords/retry-one-crash.kz](../corpus/keywords/retry-one-crash.kz)
```kurz
// a count of 1 runs the body once, and where that run crashes the value of `else` stands
int Work(int k) {
    print("work {k}")
    if k < 3 {
        throw "fail {k}"
    }

    return k * 10
}

x = retry 1 {
    Work(1)
} else {
    -1
}
print(x)
```

Case: [keywords/retry-one-run.kz](../corpus/keywords/retry-one-run.kz)
```kurz
// a count of 1 runs the body once, and where that run gives no `Crashed` its value stands
int Work(int k) {
    print("work {k}")
    if k < 3 {
        throw "fail {k}"
    }

    return k * 10
}

x = retry 1 {
    Work(3)
} else {
    -1
}
print(x)
```

Case: [keywords/retry-else-type.kz](../corpus/keywords/retry-else-type.kz)
```kurz
// the fallback is the arm of the `else` of the template's `attempt`, whose value has the type of the body's
x = retry 2 {
    5
} else {
    "five"
}
print(x)
```

Case: [keywords/retry-body-no-value.kz](../corpus/keywords/retry-body-no-value.kz)
```kurz
// a body with no value beside a fallback with one: the `attempt` of the body gives no value where the use stands as a value, at the use's line
x = retry 2 {
    print(1)
} else {
    5
}

print(x)
```

Case: [keywords/retry-fallback-no-value.kz](../corpus/keywords/retry-fallback-no-value.kz)
```kurz
// a body with a value beside a fallback with none: the fallback's call has a `void` success where the body's type is used, at that call
x = retry 2 {
    5
} else {
    print(0)
}

print(x)
```

Case: [keywords/retry-statement-mixed.kz](../corpus/keywords/retry-statement-mixed.kz)
```kurz
// a body with no value beside a fallback that is a value on its own, at a use as a statement: the value is no statement, at its line
retry 2 {
    print(1)
} else {
    5
}
```

Case: [keywords/retry-no-else.kz](../corpus/keywords/retry-no-else.kz)

Case: [keywords/retry-count.kz](../corpus/keywords/retry-count.kz)
```kurz
// a count under 1, a literal among them, is `retry-count` at the use, before the body runs
retry 0 {
    print("never")
} else {
    print("never either")
}
```

Case: [keywords/retry-deadline.kz](../corpus/keywords/retry-deadline.kz)
```kurz
// the thread held for `d`, with no call and no wait
void Hold(duration d) {
    instant start = instant.Now
    while start.Elapsed < d {
    }
}

// the chain's deadline passed before the first run, whose `attempt` drops it by its own check and raises `call-timeout` at the use
within 100ms {
    Hold(150ms)
    v = retry 3 {
        1
    } else {
        0
    }

    print(v)
}
```

Case: [keywords/retry-jump.kz](../corpus/keywords/retry-jump.kz)
```kurz
// the body is a detached block, run inside `attempt`, whose `return` would end the attempt's block
int First() {
    x = retry 2 {
        return 1
    } else {
        0
    }

    return x
}

print(First())
```

Case: [actors/attempt-move-retry.kz](../corpus/actors/attempt-move-retry.kz)
```kurz
class Cart(mut int Items)

int Grow(move Cart c, int run) {
    print("run {run} reads {c.Items}")
    c.Items = c.Items + 1
    if run < 3 {
        throw "run {run} fails"
    }

    return c.Items * 10
}

// `move` in the body of a `retry` of a variable from outside it reads as `copy`: each run takes a copy of the instance, so
// each run reads `cart` as it was, and `cart` stays; the build warns `move-copies` at the `move`
cart = Cart(2)
v = retry 3 as k {
    Grow(move cart, k)
} else {
    -1
}
print(v)
print(cart.Items)
```

Case: [actors/attempt-move-retry-in-block.kz](../corpus/actors/attempt-move-retry-in-block.kz)
```kurz
class Cart(mut int Items)

int Grow(move Cart c, int run) {
    print("run {run} reads {c.Items}")
    c.Items = c.Items + 1
    if run < 2 {
        throw "run {run} fails"
    }

    return c.Items * 100
}

// `move` in the body of a `retry` inside the block of an `attempt`, of a variable from around the block: the block takes
// `cart` where it starts, and each run copies from the instance the block took; the build warns `move-copies` at the `move`
cart = Cart(2)
v = attempt {
    w = retry 2 as k {
        Grow(move cart, k)
    } else {
        -1
    }

    return w
} else {
    Crashed c => 0
}
print(v)

// so too in a statement of a `parallel` block
other = Cart(4)
parallel {
    n = retry 2 as k {
        Grow(move other, k)
    } else {
        -1
    }
    m = 1
}
print(n + m)
```

Case: [actors/attempt-move-retry-in-statement.kz](../corpus/actors/attempt-move-retry-in-statement.kz)
```kurz
class Cart(mut int Items)

int Grow(move Cart c, int run) {
    print("run {run} reads {c.Items}")
    c.Items = c.Items + 1
    if run < 2 {
        throw "run {run} fails"
    }

    return c.Items * 100
}

int Take(move Cart c) {
    return c.Items
}

int Fail() {
    throw "fails"
}

// on one thread: a statement of a `parallel` block that takes `other` with `move`, in the top-level code with no copy, and whose
// `retry` crashes in its first run; the crash's copy stands in the statement's heap, which the code around the block takes over,
// and in no heap that the end of the statement's child frees
other = Cart(4)
parallel {
    n = retry 2 as k {
        Grow(move other, k)
    } else {
        -1
    }
    m = 1
}
print(n + m)

// so too the crash of the block of an `attempt` in a statement that takes `third` with `move`
third = Cart(6)
parallel {
    p = attempt { Fail() } else {
        Crashed c => 0
    } + Take(move third)
    q = 1
}
print(p + q)
```

Case: [actors/attempt-move-in-retry.kz](../corpus/actors/attempt-move-in-retry.kz)
```kurz
class Cart(mut int Items)

int Grow(move Cart c, int run) {
    print("run {run} reads {c.Items}")
    c.Items = c.Items + 1
    return c.Items
}

int Check(int n, int run) {
    if run < 2 {
        throw "run {run} fails"
    }

    return n * 100
}

// the block of an `attempt` inside the body of a `retry` takes with `move` the copy of `cart` that each run took; the build
// warns `move-copies` at the `move`, and `cart` stays
cart = Cart(2)
retry 2 as k {
    n = attempt { Grow(move cart, k) } else {
        Crashed c => 0
    }
    print(Check(n, k))
} else {
    print(-1)
}
print(cart.Items)

// so too a statement of a `parallel` block inside the body
other = Cart(4)
retry 2 as k {
    parallel {
        x = Grow(move other, k)
        y = 10
    }

    print(Check(x + y, k))
} else {
    print(-1)
}
print(other.Items)
```

### J15 (decided, §10) `every`

`std/` declares `every`, `keyword every <duration interval> [per node] <detached block body>` (J14), whose interval
is any `duration` expression, a literal or a variable *(assumed, §10: E9 of comment 7350230053)*, read once where the use
stands, before `every-interval` is checked and the job is spawned, as an expression slot is (J5) *(assumed, §10: the
build's reading, as `retry`'s count is read once, Q1 of the product pass, issue 39, comment 7355629429)*, and whose `per node`
is fixed words of its pattern, so that another word after `per`, `per cluster` among them, is `keyword-no-match`
(§10, the owner, 2026-12-02, issue 667, comment 7350292767, E11). A use spawns a job, an actor of its own, which runs
the body at each tick: the first tick one interval after the use (§10, the owner, 2026-12-02, issue 667, comment
7350253807, E2, against a first tick at once, as Tokio's `interval` gives), each tick after it a whole number of intervals
after the job's latest start, its first after the use or its last restart, the restart E3 decided *(assumed, §10: the
build's reading of U22, the restart making the job's fields again)*, a
tick skipped while the run before it goes, with no sign of it *(assumed, §10: E6 of comment 7350230053)*, and no run beside
another (§10; the owner, 2026-12-02, issue 667, comment 7350253807, E2). The tick that follows a run is whichever lies
further, one interval after the tick it ran or the first whole interval after the run's end, found at once, so that a sleep
that ends before its tick runs no tick twice; a tick that lies behind the clock when its run is due runs with no sleep
*(assumed, §10: the build's readings)*, and one past the largest `duration`, about 292 years after the job's latest
start, is `overflow` (T31), the job's crash (§10, the owner, 2026-12-03, issue 39, comment 7372015498, F2, "overflow
crash", against a job that stops ticking and does not crash). A crash of a run is the job's crash, with its log line (U24), which names the job
`EveryJob` and the line of the body that crashed *(assumed, §10: the build's reading)*, and the restart the root makes with
the type's default policy (U22, U27; §10, E3), and the job
ends with the top-level code, as every actor does (U13; §10, E1), and no handle stops it, since the template ends in no
value *(assumed, §10: E8 of comment 7350230053)*. `per node` runs the job on this machine, as a use
without it does, one process being the whole cluster while the build has no cluster (§10, E4, and the owner, 2026-12-02,
issue 667, comment 7350292767, E11, for the words `per node`). A use stands in the
top-level code alone, in a block of it too, an `if`'s or a loop's, in a loop, a `for`, a `while` or a `loop`, each pass
starting a job of its own, so that a loop of a thousand passes starts a thousand jobs (§10, the owner, 2026-12-03, issue 39, comment
7372015498, F1, "Builds"; *(assumed, §10: the build's reading for a `while` and a `loop`, which the answer does not name
apart from a `for`)*), and so does a use in a statement of a `parallel` block there, which the question of F1, comment
7359728864, did not name, and a use in `retry`'s fallback, the arm of the `else` of the template's `attempt`, which
runs in the code around the use as an arm of a postfix `else` does *(assumed, §10: the build's readings)*, a use in the block
of an `attempt` that stands where a use builds, and a use in a keyword's template where the keyword's use stands where a use
builds (§10, the same comment, B1, "Top-level code"). The job of each is the top-level code's, supervised by the root, so
that it outlives the block of an `attempt` whose code spawned it (§10, issue 39, comment 7372074277, "Root's job")
*(assumed, §10: the build's readings of B1, a use in the block of an `attempt` that stands in the block of another such
`attempt`, which builds, and the job of a use in a statement of a `parallel` block, which runs as a child, the root's as
well)*. A use in a function, a method or a lambda, in the body of another `every` or of `retry`, and in the block of an
`attempt` that stands in one of them *(assumed, §10: the build's reading of B1)*, is `not supported` at the line of the
use, and where a keyword's template holds it, at that line in the template where the template itself puts it in a lambda or in
the body of `every` or of `retry`, the template being read where it is declared (J2), once, whether a use of the keyword stands
or not, and at the line of each use of the keyword that stands in one of those places where the template's own code, a block
of it or the block of an `attempt` of it holds it *(assumed, §10: the build's reading of B1 with J2)*, and a use in a block a
use of another keyword gives its detached block slot (J6), which that template runs apart, a lambda's body among such places,
at the line of the use of `every` in that block *(assumed, §10: the build's reading)*, its text naming the top-level code (§10, the owner, 2026-12-02, issue 39, comment
7356547731, "Top level only", which retired the reading that a use in a function of the file runs as one at the top level
does), and so is a use inside an actor, whose job belongs to each instance (§10, E4), and a use in a file the build checks
without `std/`, which reads no template of `std/`, as a use of `retry` there is (J14) *(assumed, §10: the build's reading of
Q7 of the product pass, comment 7355629429, which answered it for `retry`)*. `after done`, `overlap queue`,
`catchup` or `on split run` where the block was expected, after the interval or after `per node` and on its line, are `not
supported` at the use (§10, E4). The body is a block the template runs apart (J6), so that a
`return`, `break` or `continue` that leaves it is `keyword-jump` *(assumed for `break` and `continue`, §10: E10 of
comment 7350230053)*, and what it captures crosses into the job as a message's argument does (U12), so that a mutable
class instance among it is `send-needs-word` at the line where the use of `every` starts, and where a keyword's template
holds that use, at the line where the keyword's use starts, the outermost use where templates hold one another, once for
each use, its text naming the first such capture
*(assumed, §10: what the job's actor reads of U12, and the build's reading of the place, as the error table states it)*, and is taken by value, as
a lambda takes it, so that an assignment of a variable it captures is `capture-assign` at the assignment (F11) *(assumed,
§10: the build's reading of the lambda the template passes to the job)*. An interval
of zero or less, a literal among them, is
`every-interval` at the use, before the job starts *(assumed, §10: E5 of comment 7350230053, as `retry-count` is
raised (J14))*.

Case: [keywords/every-ticks.kz](../corpus/keywords/every-ticks.kz)
```kurz
// the body runs by a job at every tick, its calls reaching another actor; `Count` prints the first three ticks alone, which keeps the
// output fixed however many ticks come before the program ends, and the program ends with the job still standing
actor Count {
    mut int n = 0

    pub void Add() {
        n = n + 1
        if n <= 3 {
            print("tick {n}")
        }
    }

    pub int Get() => n
}

c = spawn Count()
every 10ms {
    c.Add()
}

while c.Get() < 3 {
    Environment.Sleep(5ms)
}

print("done")
```

Case: [keywords/every-skips.kz](../corpus/keywords/every-skips.kz)
```kurz
// the first tick comes one interval after the use, and a run that outlasts its ticks skips them: the first run, at 30 ms or later,
// sleeps 100 ms, so that the ticks at 60, 90 and 120 ms pass while it runs, and the second run starts at 150 ms or later; each
// bound counts from before the use, which the job's own clock starts after, so that the case holds the lower bounds alone
actor Runs {
    mut int n = 0
    mut int shown = 0

    pub int Next() {
        n = n + 1
        return n
    }

    pub void Show(bool held) {
        shown = shown + 1
        print(held)
    }

    pub int Shown() => shown
}

r = spawn Runs()
start = instant.Now
every 30ms {
    at = start.Elapsed
    k = r.Next()
    if k == 1 {
        r.Show(at >= 30ms)
        Environment.Sleep(100ms)
    } else if k == 2 {
        r.Show(at >= 150ms)
    }
}

while r.Shown() < 2 {
    Environment.Sleep(5ms)
}
```

Case: [keywords/every-crash.kz](../corpus/keywords/every-crash.kz)
```kurz
// a crash of a run is the crash of the job's actor, which its supervisor restarts, and the ticks go on: the first run throws after
// `Count` printed it, and the runs after the restart print theirs
actor Count {
    mut int n = 0

    pub int Next() {
        n = n + 1
        if n <= 3 {
            print("run {n}")
        }

        return n
    }

    pub int Get() => n
}

c = spawn Count()
every 10ms {
    k = c.Next()
    if k == 1 {
        throw "first run"
    }
}

while c.Get() < 3 {
    Environment.Sleep(5ms)
}

print("done")
```

Case: [keywords/every-ends.kz](../corpus/keywords/every-ends.kz)
```kurz
// a job ends with the top-level code, as every actor does (U13): the program ends at its last statement, an hour before the first tick
every 1h {
    print("never")
}

print("ended")
```

Case: [keywords/every-interval.kz](../corpus/keywords/every-interval.kz)
```kurz
// an interval of zero or less is `every-interval` at the use, before the job starts: the body never runs, and the top-level code
// ends there
print("start")
d = 0ms
every d {
    print("never")
}

print("not reached")
```

Case: [keywords/every-jump.kz](../corpus/keywords/every-jump.kz)
```kurz
// the body is a block the job runs apart from the top-level code, so that a `return` in it cannot end the program there
every 10ms {
    return
}

print(1)
```

Case: [keywords/every-per-cluster.kz](../corpus/keywords/every-per-cluster.kz)
```kurz
// `per node` is fixed words of the pattern, so that another word after `per` matches no pattern of `every`
every 5min per cluster {
    print(1)
}
```

Case: [keywords/every-crosses.kz](../corpus/keywords/every-crosses.kz)
```kurz
// the body runs in the job's actor, so that what it captures crosses into it as a message's argument does: a mutable class instance
// does not
class Tally(mut int Count)

t = Tally(1)
every 10ms {
    t.Count = t.Count + 1
}
```

Case: [keywords/every-capture-assign.kz](../corpus/keywords/every-capture-assign.kz)
```kurz
// the body takes what it captures by value, as a lambda does, so that an assignment of a `mut` variable of the top-level code in it
// is the error, at the assignment
mut x = 0
every 10ms {
    x = x + 1
}

print(x)
```

Case: [keywords/every-per-node.kz](../corpus/keywords/every-per-node.kz)
```kurz
// `per node` runs the job on this machine, as a use without it does, one process being the whole cluster while the build has no cluster
actor Count {
    mut int n = 0

    pub void Add() {
        n = n + 1
        if n <= 2 {
            print("tick {n}")
        }
    }

    pub int Get() => n
}

c = spawn Count()
every 10ms per node {
    c.Add()
}

while c.Get() < 2 {
    Environment.Sleep(5ms)
}

print("done")
```

Case: [keywords/every-late.kz](../corpus/keywords/every-late.kz)
```kurz
// with an interval of one nanosecond, each tick lies behind the clock by the time its `Tick` runs, and the job runs one run after
// another: three runs at a 1 ns interval
actor Count {
    mut int n = 0

    pub void Add() {
        n = n + 1
        if n <= 3 {
            print("tick {n}")
        }
    }

    pub int Get() => n
}

c = spawn Count()
every 1ns {
    c.Add()
}

while c.Get() < 3 {
    Environment.Sleep(5ms)
}

print("done")
```

Case: [keywords/every-attempt.kz](../corpus/keywords/every-attempt.kz)
```kurz
// a use in the block of an `attempt` that stands in the top-level code starts a job that the root supervises, as a use beside the
// `attempt` would, so that the job outlives the block, whose end ends the block's own children (U13): the count is taken once the
// `attempt` ended, and three more ticks are waited for beyond it, which only a job that outlives the block gives, and the program
// ends with the job still standing
actor Count {
    mut int n = 0

    pub void Add() {
        n = n + 1
    }

    pub int Get() => n
}

c = spawn Count()
attempt {
    every 10ms {
        c.Add()
    }
} else {
    Crashed => print("crashed")
}

ended = c.Get()
while c.Get() < ended + 3 {
    Environment.Sleep(5ms)
}

print("ticked")
```

Case: [keywords/every-parallel.kz](../corpus/keywords/every-parallel.kz)
```kurz
// a use in a statement of a `parallel` block of the top-level code starts a job that the root supervises, so that the job outlives
// the statement, which runs as a child whose end ends its own children (U13): the count is taken once the block ended, and three
// more ticks are waited for beyond it, which only a job that outlives the block gives
actor Count {
    mut int n = 0

    pub void Add() {
        n = n + 1
    }

    pub int Get() => n
}

c = spawn Count()
parallel {
    every 10ms {
        c.Add()
    }

    print("started")
}

ended = c.Get()
while c.Get() < ended + 3 {
    Environment.Sleep(5ms)
}

print("ticked")
```

Case: [keywords/every-template.kz](../corpus/keywords/every-template.kz)
```kurz
// a use in a keyword's template builds where the keyword's use stands in the top-level code, its job the top-level code's, as a use
// written there is
keyword pulse <detached block body> {
    every 10ms {
        body
    }
}

actor Count {
    mut int n = 0

    pub void Add() {
        n = n + 1
    }

    pub int Get() => n
}

c = spawn Count()
pulse {
    c.Add()
}

while c.Get() < 3 {
    Environment.Sleep(5ms)
}

print("ticked")
```

### J16 (decided, §9) `cache` and `cached`

`cache` and `cached` are two forms of the language, which the compiler reads, and no keywords of `std/` (§9, the owner,
2026-12-09, issue 713, comment 7543506436, "Both core"): `cache`, written at a file's top level, `cache users<int, User> for
5min idle 1min max 5000`, declares the cache `users`, a name every function and actor of the machine reaches, and `cached`,
`cached users[id] { LoadUser(id) }`, is an expression whose value is the entry of the key `id`, the body run to fill it where
the cache holds none; `users.Remove(id)` drops the entry of a key and `users.Clear()` every entry (§9, issue 713, Q1). A user
of either needs no grant *(assumed, §9: comment 7544154434)*. The emitter lowers both to calls of the runtime's table of the caches,
and `std/` gains no function for them *(assumed, §9: the build's reading, against comment 7544154434's "the table's functions in
`std/`")*. Neither word is reserved: `cache` is the form only where a
statement starts with `cache`, a name and `<`, and `cached` only before a name and `[`, so that a
variable, a field or a function named `cache` or `cached` builds (§9, the owner, 2026-12-09, issue 713, comment 7544168498,
K2, "Contextual"). A keyword declared with the name `cache` or `cached` is `keyword-redefined` at its word, as one declared as
the word of another form is (J9), so that a file's keyword and the forms never meet (§9, the owner, 2026-12-11, issue 713,
comment 7618904107, "Refuse such a keyword"). In the condition, the collection or the subject before the block of an `if`, a `while`, a `for`
or a `match` `cached` is a name, as `attempt` is there (U28), and inside that header's parentheses, brackets, arms and blocks
it is the form again *(assumed, §9: a reading of U28)*.

The entries live in one table for each machine, outside every actor's heap: a fill copies the value in, and a hit copies it
into the reader's heap (§9, issue 713, Q2). An entry ends at its time to live from its fill, which the declaration writes after
`for` and must write; at its idle time, written after `idle`, none where the declaration writes no `idle`, counted from its
fill or its last hit, whichever came last, as C#'s `SlidingExpiration` and moka's `time_to_idle` count it (§9, the owner,
2026-12-11, issue 39, comment 7631804714, Q1 of the product pass of comment 7631800525, "Fill or last hit (Recommended)");
and when the count of entries passes the bound written after `max`, 10000 where it writes none, the entry used
least recently first (§9, issue 713, Q3, Q7), a fill counting as a use *(assumed, §9: the build's reading of Q3)*, the
eviction running at the fill that passes the bound, so that the count never
stays past it (§9, the owner, 2026-12-09, comment 7544168498, K4, "At the fill"). An `idle` longer than the time to live is
accepted, the earlier end winning *(assumed, §9: C3 (a))*. `for` and `idle` take any expression of the type `duration`, and
`max` any of the type `int` (§9, the owner, 2026-12-09, comment 7544168498, K1, "Any expression"): a literal, a `const` or a value
folded from them of zero or less is refused by the build, `cache-duration` for a duration and `cache-bound` for the bound
*(assumed, §9: C2 (a))*, a `const` being a name of J17 that a constant gives, the template's value folded (J17, Q59)
*(assumed, §9: the build's reading of K1)*,
and a computed value of zero or less at the program's start, before any top-level code and before the first test of a test
build, by the run-time error `invalid-input` at the line of the declaration *(assumed, §9: the id a computed bound of
`within` takes, U40, U41)*. The start computes and checks the values after the names of J17 are made, the declarations in
the order of the file and each declaration's `for`, `idle` and `max` in that order, each checked as it is computed, so that
the first of zero or less ends the program before any value after it is computed *(assumed, §9: Q-a of the reading of pull
request 758's round, taken at its lean by the instruction of issue 39, comment 7543506745)*. A computed value reads what a
function's body reads, so that a top-level variable is
`unknown-name` there *(assumed, §9)*. A duration written as a bare number is `type-mismatch` *(assumed, §9: C15)*; a
declaration with no `for` is `syntax`, its text naming the time to live *(assumed, §9: C4)*; a declaration that is no
statement of a file's top level, one in a function or in a block of the top-level code among them, is `syntax` at its line
*(assumed, §9)*; and a declaration whose name a cache, a function, a type, an actor, state outside a function, a top-level
variable, the program's `args` or a name of J17 takes already is `redeclared` at it, naming what takes the name, as a local, a
parameter, a loop variable or a lambda's parameter named as a cache is at its own line *(assumed, §9: C10)*. The key is refused as a `Map` key is (M9), and a value
type that is or holds a value that no word makes cross between heaps, a function value or an interface's, or a pointer or a
view (U12), by `cache-value-type`, its text naming the type and the reason *(assumed, §9: C6)*. A limit of this build: a value
type that holds a value whose copy into another heap the build does not make, a handle of §12 or a class of `std/` among them,
is `cache-value-type` too, and a key type that is or reaches a `weak` reference is `not supported` at the declaration, where
the rule gives `weak-key` (R3).

Two misses of one key at once run the body once, the others waiting for its value, but for a call made after a `Remove` of
the key while its fill runs (Q23), and a body that reads its own key is `deadlock` at the use (§9, issue 713, Q4); so is a fill
that waits on another actor which waits on the same entry, found by the runtime's walk of the chain of waits at each fill
that waits (§9, the owner, 2026-12-09, comment 7543506436, F4, "Runtime walks the chain"), the waiter whose wait closes the loop raising
it at the line of its use, as U62 has it for a call *(assumed, §9: the build's reading of F4)*. Under a `within` block a read that
waits for another reader's fill ends at the block's deadline with `call-timeout` (§9, §6, the owner, 2026-12-11, issue 750,
comment 7624109333, Q2, "Every within", which covers every wait under a `within` block, F5 (a) among them), and the fill runs
on and stores its value *(assumed, §9, §6: Q5 of that comment as the product pass asked it, comment 7624069407, taken at its
lean by the instruction of issue 39, comment 7543506745)*; in an actor's message such a read ends at its chain's deadline too
(U37), `call-timeout` at the read, the fill running on, and a fill's waits take no deadline of a reader that waits for it
*(assumed, §9, §6: issue 39, comment 7623210738, Q-c, and that Q5, each taken at its lean by the instruction of comment
7543506745)* *(assumed in §6: a fill's waits take the deadline of the code that runs the fill, as every wait of that code
does)*. A `Remove` of a key whose fill runs drops that fill when it lands: its waiters, which joined it
before the `Remove`, get its value, and nothing is stored (§9, issue 713, Q8); a call made after the `Remove` does not join
the dropped fill but starts one of its own, by a generation number of the entry, so that for a moment two fills of the key
run, and the new one's value alone is stored (§9, the owner, 2026-12-04, issue 713, comment 7406714338, Q23 of comment
7397531478, "A fill of its own"). `Remove` returns a `bool`, true where it dropped an entry that held a value and false for a
key with none, a key whose fill runs among them; `Clear` returns nothing and drops every running fill as `Remove` drops one
*(assumed, §9: C5 (b), C8 (a))*. A body that crashes or throws stores nothing: the crash or the throw reaches the use as the
body's own would, and one of the waiters runs the body in turn (§9, issue 713, Q5; assumed: C9). A body that passes a case
on (O3) stores nothing, as one that throws, the case leaving the use that ran the fill, and one of the waiters running the
body in turn, as after a throw *(assumed, §9: C9)*. A check in the body says nothing after the use, since a hit runs no
body: after it holds what held before the body and still holds at its end (N3) *(assumed: N3 read with this rule, issue
964)*.

A `cached` use whose name names nothing is `unknown-name`, and one whose name names no cache `cached-not-a-cache`
*(assumed, §9: C7)*; a key of another type is `type-mismatch` *(assumed, §9: C15)*; the body's last statement gives the
value, and a body whose last statement gives none is `syntax` *(assumed, §9)*; a `return`, `break` or `continue` that leaves
the body is `cached-jump` (§9, issue 713, Q6, under an id of the form's own, assumed there). A cache's name stands after
`cached` and before `.Remove(key)` and `.Clear()` alone: where a value stands it is `syntax`, and another member after it
`unknown-name` *(assumed, §9)*; `Remove` with another count of arguments than one, `Clear` with any, and an argument written
with a name or a word are `argument-mismatch`, and `Remove` with a key of another type is `type-mismatch`, as a `cached`
use's is *(assumed, §9)*. `kurz build --report` writes on standard output, after a build that succeeded, a line for each
declaration, `cache users (line 3): key int, value User, bound 5000 entries; a hit copies the value`, `bound computed at
start` for a computed bound; and the lint `cache-copies` warns at a `cached` use whose value type is or holds a list or a
map, which `allow` silences (E5) (§9, the owner, 2026-12-09, comment 7544168498, K3, "Report line + warning"; assumed there:
the lint's id, `cache-copies`, the flag, standard output and the line's form). A limit of this build: it writes none of the
report's other contents. The clock is the runtime's, so that `advance` in a test (Y10) ends an entry with no wait; every test starts with every
cache empty, and a declaration at the top level opens its cache in a test build before the first test *(assumed, §9: C13
(a), F3 (a))*. A cache of the cluster is `not supported` *(assumed, §9: C11)*.

Case: [keywords/cache-fill.kz](../corpus/keywords/cache-fill.kz)
```kurz
// a miss runs the body and a hit gives the stored value; `Remove` says whether it dropped a value, and `Clear` drops every entry;
// `cache` and `cached` are forms only where the declaration and the use stand, and name variables everywhere else
cache squares<int, int> for 60s max 10

int Fill(int k, int v) {
    print("fill {k}")
    return v
}

print(cached squares[7] { Fill(7, 70) })
print(cached squares[7] { Fill(7, 71) })
print(cached squares[8] { Fill(8, 80) })
print(squares.Remove(8))
print(squares.Remove(8))
squares.Clear()
print(cached squares[7] { Fill(7, 71) })
cache = 3
cached = cache + 1
print("{cache} {cached}")
```

Case: [keywords/cache-propagates.kz](../corpus/keywords/cache-propagates.kz)
```kurz
// a case the body propagates leaves the use as the body's own would, and the cache stores nothing, and a read after it fills the key
data NotFound

cache users<int, string> for 5min

string | NotFound Load(int id, bool found) {
    print("load {id}")
    if !found {
        return NotFound
    }

    return "user {id}"
}

string | NotFound Name(int id, bool found) {
    return cached users[id] { Load(id, found) }
}

match Name(1, false) {
    string n => print(n)
    NotFound => print("not found")
}

match Name(1, true) {
    string n => print(n)
    NotFound => print("not found")
}

match Name(1, false) {
    string n => print(n)
    NotFound => print("not found")
}
```

Case: [keywords/cache-own-key.kz](../corpus/keywords/cache-own-key.kz)
```kurz
// a body that reads its own key waits for its own fill
cache users<int, string> for 5min

string Name(int id) {
    return cached users[id] { Name(id) }
}

print(Name(1))
```

Case: [keywords/cache-no-for.kz](../corpus/keywords/cache-no-for.kz)
```kurz
// a declaration writes its time to live after `for`
cache users<int, string> max 100
print(1)
```

Case: [keywords/cache-bound.kz](../corpus/keywords/cache-bound.kz)
```kurz
// a bound the build knows, of zero or less, is refused by the build
cache users<int, string> for 5min max 0
print(1)
```

Case: [keywords/cache-duration.kz](../corpus/keywords/cache-duration.kz)
```kurz
// a time to live or an idle time the build knows, of zero or less, is refused by the build
cache users<int, string> for 5min idle 0s
print(1)
```

Case: [keywords/cache-bare-number.kz](../corpus/keywords/cache-bare-number.kz)
```kurz
// a duration written as a bare number is no duration
cache users<int, string> for 5
print(1)
```

Case: [keywords/cache-computed.kz](../corpus/keywords/cache-computed.kz)
```kurz
// a bound the program computes, of zero or less, is refused at the program's start, before any top-level code
int Bound() {
    return 0
}

cache users<int, string> for 5min max Bound()
print("never")
```

Case: [keywords/cache-value-type.kz](../corpus/keywords/cache-value-type.kz)
```kurz
// the table holds a copy of each value, and a function value crosses into no other heap
cache handlers<int, () => int> for 5min
print(1)
```

Case: [keywords/cache-redeclared.kz](../corpus/keywords/cache-redeclared.kz)
```kurz
// a cache's name is a name every function reads, which a function's name takes already
int users() {
    return 1
}

cache users<int, string> for 5min
print(users())
```

Case: [keywords/cache-as-value.kz](../corpus/keywords/cache-as-value.kz)
```kurz
// a cache is no value: its name stands after `cached` and before `Remove` and `Clear` alone
cache users<int, string> for 5min
all = users
print(1)
```

Case: [keywords/cached-unknown.kz](../corpus/keywords/cached-unknown.kz)
```kurz
// a name that names nothing
print(cached nothing[1] { "a" })
```

Case: [keywords/cached-not-a-cache.kz](../corpus/keywords/cached-not-a-cache.kz)
```kurz
// `cached` reads a cache, and a map is none
names = Map<int, string>()
print(cached names[1] { "a" })
```

Case: [keywords/cached-key-type.kz](../corpus/keywords/cached-key-type.kz)
```kurz
// the key is of the cache's key type
cache users<int, string> for 5min
print(cached users["7"] { "a" })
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

Case: [keywords/cached-jump.kz](../corpus/keywords/cached-jump.kz)
```kurz
// the body gives the cache its value, and a `return` would leave it with none
cache users<int, string> for 5min

string Name(int id) {
    return cached users[id] {
        if id < 0 {
            return "none"
        }

        "user {id}"
    }
}

print(Name(1))
```

Case: [keywords/cached-within.kz](../corpus/keywords/cached-within.kz)
```kurz
// a read that waits under `within` for another reader's fill ends at the deadline, and the fill runs on; on one thread the top-level
// code's wait runs the ready actors first in, first out (U35), so that `Load` starts its fill before `Ping` answers
cache users<int, string> for 5min

string Slow(int id) {
    Environment.Sleep(1s)
    return "user {id}"
}

actor Loader {
    pub void Load(int id) {
        print(cached users[id] { Slow(id) })
    }
}

actor Pinger {
    pub int Ping() => 1
}

loader = spawn Loader()
pinger = spawn Pinger()
send loader.Load(1)
n = pinger.Ping()
within 50ms {
    print(cached users[1] { "never {n}" })
}
```

Case: [keywords/cache-mutable-key.kz](../corpus/keywords/cache-mutable-key.kz)
```kurz
// the key is refused as a map's key is: a class whose `equal by` names a `mut` field changes its hash
class Tag(mut string Name) equal by Name

cache counts<Tag, int> for 5min
print(cached counts[Tag("a")] { 1 })
```

Case: [keywords/cache-weak-key.kz](../corpus/keywords/cache-weak-key.kz)
```kurz
// the key is refused as a map's key is: a `weak` reference compares by its target, which can go (R3)
class Owner(string Name)

cache seen<weak Owner?, int> for 5min
print(1)
```

Case: [keywords/cache-remove-arguments.kz](../corpus/keywords/cache-remove-arguments.kz)
```kurz
// `Remove` takes the key alone
cache users<int, string> for 5min
print(users.Remove())
```

Case: [keywords/cached-in-condition.kz](../corpus/keywords/cached-in-condition.kz)
```kurz
// before the block of an `if` or a `for` `cached` is a name, as `attempt` is there, and the form again inside the header's
// parentheses and brackets
cache users<int, int> for 5min

if (cached users[1] { 2 }) == 2 {
    print("two")
}

for n in [cached users[1] { 3 }] {
    print(n)
}
```

Case: [keywords/cache-keyword.kz](../corpus/keywords/cache-keyword.kz)
```kurz
// `cache` and `cached` are the words of forms of the language, and no keyword is declared as either
keyword cache <name n> from <int start> {
    int n = start
}
```

### J17 (decided, §9) A use that declares a name at the top level

A use written as a statement (§9, the owner, 2026-12-09, issue 39, comment 7543506745, which takes Q-e (a) of comment
7533279169) at the outermost level of a file's top-level code whose template declares a name
slot at its own outermost level, a declaring template, declares the name it gives that slot at the top level of the program,
a declaring use, as a Rust macro stands as an item, a name every function and actor reaches (§9, the owner, 2026-12-03, issue 713, comment
7383735208, Q9, "Grow mechanism"). Only the name a name slot gives is declared there, and every other name
of the template stays its own (J7) (§9, the owner, 2026-12-04, issue 713, comment 7406714338, Q39). Every
template with a name slot so declares, one with a block slot among them, whose block slot's statements run
where the name is made (§9, Q54 of that comment); a template with a block slot whose declared slot is
written `mut`, stands in an optional part or is declared in the code of a group, as `retry`'s `as n` (J14)
and `each ... as n` (J7) are, stays a block at every use, as J7 reads it (§9, the owner, 2026-12-09, issue
39, comment 7543506745, "lets do the recommended for all questions", which takes Q-d (a) of comment
7533279169, as built), and a name slot that a template with `into` declares at its outermost level is
`not supported` at the declaration, a limit of this build; a use whose template declares no name slot
stays a block *(assumed, §9: issue 713, Q46, comment 7399823155)*. The name holds an immutable value of plain
data, made once and copied into each reader as a call's result is (U12), as a `static` field holds one
(K18): a function and an actor read it, pass it and call its methods, nothing assigns it, `users = 1` being
`assign-immutable` and `mut users` at a call `mut-required`, and a type that is or holds a class, an
interface's type, a function type or a type parameter is `static-state` at the use (§9, Q40). It is no
top-level variable, so no read of it in a function or an actor is `unknown-name` at that read (F16), while a
call of the code that makes a use's names that reaches a read of a name not made where the call runs, through calls the build
follows, is refused at the use (§9, the owner, 2026-12-09,
pull request 747, comment 7543424866, Q-b).

Every declaring use is made before any top-level code runs, in the order of the files' paths and then of
their lines (two paths compared by their bytes, as the package writes them, with `/` between their parts
*(assumed, §9: the owner's instruction of 2026-12-09, issue 39, comment 7543506745, which takes Q-f (a) of
comment 7533279169)*), so the top-level code reads the name before the use's line too (§9, Q41): the use's code runs
once there, the statements beside the declaration among them (§9, Q55), for any value of plain data (§9,
Q60), when the program starts and never in the build. A making that fails, a `throw` or a crash, stops the
program before the first line of the top-level code, with the exit and the text such a failure has in the
top-level code, at the declaring use's line (§9, Q63); a case no arm lists is `unlisted-case` at its line in the
template, which J2 checks as code at its declaration, and never reaches the run *(assumed, §9: the build's
reading of Q63)*. A parameter's default, a `static` field's
value and state outside a function read a declared name, which is made before them (§9, Q59), a name made by code too *(assumed, §9: the build's
reading of Q59)*. A
declared slot of a template with no block slot written `mut` is `syntax` at the declaration (§9, Q56), and
so is one of an optional part or one declared in the code of a group (§9, Q57), each at a line of the
declaration: the `mut` slot at the statement that writes it, the slot of an optional part or of a group at
the line of the pattern, where the slot stands; code of a use that reads a variable of the top-level code,
or a name that a use after it declares, is `unknown-name` at the use (§9, Q58) *(assumed, §9: the ids and
the lines, the build's reading of Q56 to Q58)*. The use's own name is read where the statement that
declares it ran, by the statements after it and a block slot's statements among them, and a read before
that statement is `unknown-name` at the use (§9, the owner, 2026-12-09, issue 39, comment 7543506745, which
takes Q-a (a) of comment 7533279169, as built). A function that code of a use calls, or one it reaches
through the calls of that function, reads no name made by code that is not made where the call runs, the
use's own before its code ended or one of a use after it, since a function reads the value the end of the use's code
stores, where the use's statements read their own variable *(assumed, §9: the build's reading of Q-b)*: the build follows
those calls and refuses such a
read at the use *(assumed, §9: the id, `unknown-name`, and the line, the use's, the build's reading of Q-b)*, whether or not the call reaches it at run time (§9, the owner, 2026-12-09, pull request
747, comment 7543424866, Q-b, "Build-time refusal", and issue 39, comment 7543506745), the cost the answer names; a call
through a lambda's value or an interface's method is not followed, and such a read raises `unknown-name` at the read's
line, at run time, the id the owner's answer gives this stop in its words, "ends the code with `unknown-name` at the
read's line" (comment 7671176767, Q1), the refusal at the use taking the same id as the build's reading of Q-b *(assumed,
§9)*, the two told apart by their time, a refusal of the build at the use against a stop of the run at the read's line, as an exception of the
run-time table is raised: the crash of the actor whose message reads it (U19), a
`RuntimeError` of the kind `UnknownName` to an `attempt` around the read and to a block of `on crash` (U30, U46) *(assumed,
§5: the kind's name, `UnknownName`, and its place after `InvalidArgument`, as U30 marks them)*, and in the top-level code, which the code of a use that makes its names runs in, the end of the process with `error: unknown-name at
<file>:<n>` on standard error, the trace and the exit code 1 (§6) (§9, the owner, 2026-12-13, issue 39, comment 7671176767, Q1 of the reading of pull request 792's round, "unknown-name crash", for the read through a call not followed). `move` of a declared name is `move-reachable` with a text of
J17's own that names the declaring use and its line (§9, Q62).

A name that a function, a type, a top-level variable, an actor or another use takes, whichever line
declares it, is `redeclared` at the use, and so are the program's `args` and a name of state outside a
function, as V9 refuses a name that is visible, and a local, a parameter, a loop variable or a lambda's
parameter of that name is `redeclared` as F16 reserves a top-level variable's name (§9, Q42, "as F16 and V9
read"). A field of a class that takes the name hides it inside its class, where the name alone reads the
field (K7) *(assumed, §9: the build's reading)*. Two uses of one keyword declare two names, and the second
of two uses that give one name is `redeclared` naming the first's line *(assumed, §9: issue 713, Q45,
comment 7399823155)*. Every file of the program sees the name, made in Q41's order (§9, Q43), and this build reads
a program from one file (F10), a limit of this build. A declaring use that stands elsewhere, in a block
of the top-level code, a function, a method, a lambda or an actor, is `keyword-place` at the use, and in a
template it is found once at the declaration, at the line the template writes it, `keyword-place` inside a
block of the template and `not supported` at the template's own outermost level (§9, Q44); a use elsewhere
of a template with a block slot stays a block, as J7 reads its name slot there *(assumed, §9: the build's
reading, which Q44 and Q54 leave open together)*. A use as an expression of a declaring template at the
outermost level of the top-level code, `x = twice other from 1`, gives its value as J11 reads it, its name
slot a variable of the use's block, and declares no name (§9, the owner, 2026-12-09, issue 39, comment
7543506745, which takes Q-e (a) of comment 7533279169, as built). A free name of a template that reads a declared name is
`unknown-name`, as J7 reads a free name (§9, Q61). The name's type is the template's, written there or the
type of its value *(assumed, §9: issue 713, Q47, comment 7399823155)*. `kurz expand` prints the expansion with
no mark of the declared name *(assumed, §9: issue 713, Q48, comment 7399823155)*, and this build has no
`kurz expand` (J13), a limit of this build.

This build makes a value by code at run time for a number, a `bool`, a `char`, a time and a value of an
enum, and a `string` from constants alone, the values of the slots and of the template's names bound before
it folded as J12 folds an entry's, and says `not supported` at the use to any other value of plain data, a limit of this
build. A parameter's default, a `static` field's value and state outside a function read a declared name
that a constant gives, and one made by code is there what any value that is no constant is,
`default-not-constant` (F12), `not supported` (K18) and `static-state` (R13) *(assumed, §9: the build's
reading of Q59)*. A declaring template reads its type slots, as every other template does (J2, J5), and a declared name whose type
is a type slot's that a use gives a class, an interface or a function type is `static-state` at the use, as
such a type is (§9, the owner, 2026-12-09, issue 39, comment 7543506745, which takes Q1 (a) of comment
7531555680, against `unknown-name` at the declaration, as the build gave).

Case: [keywords/declares-name.kz](../corpus/keywords/declares-name.kz)
```kurz
keyword table <name n> from <int start> {
    int n = start * 2
}

keyword label <name n> <string text> {
    n = text
}

// every declaring use is made before any top-level code runs, so this line reads `users` too
print(users)

table users from 21
label greeting "hi"

int Twice() => users * 2

actor Box {
    pub int Get() => users + 1
}

print(users)
print(Twice())
b = spawn Box()
print(b.Get())
print("{greeting} {users}")
```

Case: [keywords/declares-name-place.kz](../corpus/keywords/declares-name-place.kz)
```kurz
keyword table <name n> from <int start> {
    int n = start
}

// a use that declares a name stands at the outermost level of a file's top-level code alone
void Fill() {
    table users from 1
}

Fill()
```

Case: [keywords/declares-name-clash.kz](../corpus/keywords/declares-name-clash.kz)
```kurz
keyword table <name n> from <int start> {
    int n = start
}

int users() => 1

// a function of the file takes the name already: the use is `redeclared`
table users from 2

print(users())
```

Case: [keywords/declares-name-assign.kz](../corpus/keywords/declares-name-assign.kz)
```kurz
keyword table <name n> from <int start> {
    int n = start
}

table users from 1

// `users` is visible, so this line assigns it, and nothing assigns a declared name
void Reset() {
    users = 0
}

Reset()
print(users)
```

Case: [keywords/declares-name-mut.kz](../corpus/keywords/declares-name-mut.kz)
```kurz
keyword table <name n> from <int start> {
    int n = start
}

table users from 1

void Bump(mut int x) {
    x = x + 1
}

// a declared name holds a value nothing changes, so it is no `mut` argument
Bump(mut users)
print(users)
```

Case: [keywords/declares-name-local.kz](../corpus/keywords/declares-name-local.kz)
```kurz
keyword table <name n> from <int start> {
    int n = start
}

table users from 1

// the declared name is reserved in every function, as a top-level variable's is (F16)
int Count() {
    int users = 3
    return users
}

print(Count())
```

Case: [keywords/declares-name-static-state.kz](../corpus/keywords/declares-name-static-state.kz)
```kurz
class Box {
    pub int V = 1
}

keyword boxed <name n> {
    n = Box()
}

// a class instance lives in one actor's heap, and a declared name holds a value no actor owns
boxed shared

print(shared.V)
```

Case: [keywords/declares-name-made.kz](../corpus/keywords/declares-name-made.kz)
```kurz
int Compute() => 5

keyword table <name n> from <int start> {
    int n = start
    print("made {n}")
}

// a template with a block slot declares its name slot too, and the use's block runs where the name is made
keyword k <name c> <block body> {
    c = 1
    body
}

// the code of each declaring use runs once, in the order of the lines, before the first line of the top-level code
print("first")
table users from Compute()
k y {
    print("in {y}")
}

void Show() {
    print("{users} {y}")
}

Show()
```

Case: [keywords/declares-name-fails.kz](../corpus/keywords/declares-name-fails.kz)
```kurz
data NotFound

int | NotFound Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

keyword k <name c> <int id> {
    c = Find(id) else {
        NotFound => throw
    }
}

// the making of `y` fails before the first line of the top-level code runs, at the line of the use, so nothing is printed
print("first")
k y 2
print(y)
```

Case: [keywords/declares-name-unlisted-case.kz](../corpus/keywords/declares-name-unlisted-case.kz)
```kurz
data NotFound

data Gone

int | NotFound | Gone Find(int id) {
    if id == 1 {
        return 10
    }
    return NotFound
}

// the making code of a declaring use passes no case on: a case no arm lists is refused at its line in the template
keyword k <name c> <int id> {
    c = Find(id) else {
        NotFound => throw
    }
}

k y 2
print(y)
```

Case: [keywords/declares-name-expression.kz](../corpus/keywords/declares-name-expression.kz)
```kurz
keyword twice <name n> from <int start> {
    n = start * 2
    n + 1
}

// a use as an expression of a template that declares a name slot gives its value, and its name slot is a variable of the use's
// block, so `other` stays a name the top-level code declares after it
x = twice other from 1
print(x)
other = 5
print(other)
```

Case: [keywords/declares-name-mut-slot.kz](../corpus/keywords/declares-name-mut-slot.kz)
```kurz
// the name a use at the top level declares is immutable, so a template declares its name slot without `mut`
keyword table <name n> from <int start> {
    mut int n = start
}

table users from 1
print(users)
```

Case: [keywords/declares-name-reads-top.kz](../corpus/keywords/declares-name-reads-top.kz)
```kurz
keyword table <name n> <block body> {
    n = 1
    body
}

// the code of a use runs before the top-level code, where `x` holds no value
x = 3
table users {
    print(x)
}
print(users)
print(x)
```

Case: [keywords/declares-name-move.kz](../corpus/keywords/declares-name-move.kz)
```kurz
keyword label <name n> <string text> {
    n = text
}

label greeting "hi"

void Take(move string s) {
    print(s)
}

// a declared name is an immutable value of the top level, which `move` cannot end
Take(move greeting)
```
