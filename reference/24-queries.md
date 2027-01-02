# 24. Queries

A query reads the rows of a collection, `from o in orders where o.Paid select o.Total`: it says which of
them count, in what order and in which groups, and gives a new list or one value. It is C#'s query
expression, LINQ, with words for what C# leaves to calls, and the one form for every query (§12). What
these rules cite as issue K1173 stands in section 12 of the
record, and a mark *(assumed)* with nothing beside it is
a default.

### Q1 (decided, §12) A query, and where it runs

`from`, a name, `in` and a source begin a query, and clauses follow (Q2 to Q6). `select` says what the query
gives (Q7), `take`, `skip` and `distinct` may follow it (Q5), and a word that gives one value (Q8) or
changes the rows (Q9) ends it. With no `select` and no such word a query gives the rows themselves, but for
one whose rows have several names, after a second `from`, a `join` or two names over a map, and one with a
`group by`, which are `syntax` *(assumed)*. A query runs where it is written and gives a `List<T>` of what
`select` gives (§12, issue K1173), so that no
value of the language is a query that has not run. A clause runs once for each row it reads, in the rows'
order, and no list stands between two of the clauses `from`, `where`, `let` and `select`; `order by`, `group
by` and `join` hold rows (Q3, Q4, Q6), and a parallel view gives its rows as they finish (Z11) *(assumed,
§12)*.

A `for` loop over a query runs its body for each row as the query reads it, and makes no list of them (§12);
the body sees the loop's own names and none of the query's. Where the source is a parallel view
the list is made first (Z10), and where a word ends the query the loop walks the one value it gives, so that
a number, `count` among them, is `type-mismatch` (C8) *(assumed: the build's reading)*.

The source is read as it stands when the query reads its first row: a change that a function of a clause makes
from then on, or the body of a `for` over the query, stands in the list, and the query does not read it *(assumed, §12)*. An error case
a clause gives ends the query and goes where the query stands (O1, O9): no `else` belongs to a query, and one
behind it, in parentheses or not, is `syntax` *(assumed: a query is an expression as every other)*.

**What is evaluated first.** The source, the source of a `join` (Q3), the numbers of `take` and `skip` (Q5)
and the start value and the function of `aggregate` (Q8) are each evaluated once, in the order they are
written in and before the first row is read, as C# evaluates what a call stands on and then its arguments;
behind an `order by` or a `group by` they are evaluated once the rows before it are read. A source that is a
variable, a field or a path of them has nothing to evaluate: its list is read when the first row is, with
what the others changed in it *(assumed: the build's reading, for a property on such a path too)*.

**Its words are names elsewhere.** `from` begins a query only where a name, or two with a comma between
them, and `in` follow it, and the words of the clauses mean something only where a clause can stand, so that
`where x > group` reads a variable `group`, which C# would have written `@group` in a query *(assumed)*. A
line that begins with a clause's word goes on with the query before it, unless an `=`, a `(` or a `.` follows
the word; after `where`, `select` and `aggregate` a `(` goes on too, since their value can begin with one. A
line that begins with `from` after a `select` is a query of its own, and one that begins with a keyword that
the file declares is a use of it (J1) *(assumed: the line's rule is the build's)*.

**Where it ends.** A query takes the longest expression it can, so that `sum x + 1` adds 1 for each row, and
parentheses end it *(assumed: C#'s reading)*. Inside a larger expression it stands in parentheses, else it
is `syntax`; and after `sum`, `min`, `max`, `average` and `any`, which can stand without a value, one that
begins with `-` stands in parentheses too, `max (-x)` *(assumed: the build's reading)*. A query whose value
nothing takes is `syntax`, as another value alone on its line is, but for one that ends in `delete` or
`update`. A `break` or `continue` in a clause names the loop around the query, `break outer` (C12), and is
`syntax` without a name *(assumed: the build's reading)*.

**The calls that went.** A list has no `Where`, `Select`, `OrderBy`, `ForEach`, `Sum`, `Min`, `Max`, `Any`,
`All` or `Aggregate`: a call of one is `unknown-name`, and the error's help writes the query in the program's
own names (§12), in parentheses where the call is a part of a larger expression *(assumed: the build's
reading)*. What works on the list itself stays a member of it, `Sort`, `Contains` and the property `Count`
among them (X8) *(assumed, §12)*, while a call of `Count` with a condition went with the others.

Case: [queries/select.kz](../corpus/queries/select.kz)
```kurz
xs = [1, 2, 3]

// a query reads its source from the first row to the last and gives a list, made where the query stands
print(from x in xs where x != 2 select x * 10)

// without `select` it gives the rows
print(from x in xs where x > 1)

// the list is a value like every other, and the type written for it is the one its items take
List<long> wide = from x in xs select x
print(wide.Count)
```

Case: [queries/lines.kz](../corpus/queries/lines.kz)
```kurz
xs = [3, 1, 2]

// a line that begins with a clause's word goes on with the query of the lines before it
ys = from x in xs
     where x > 1
     order by x descending
     select x * 10
print(ys)

// a line whose first word an `=` follows is a statement of its own
mut count = 1
zs = from x in [7]
count = 3
print(count)
print(zs)
```

Case: [queries/lines-with-parentheses.kz](../corpus/queries/lines-with-parentheses.kz)
```kurz
xs = [3, 1, 2]

// a line that begins with a clause's word and a `(` goes on with the query after `where`, `select` and `aggregate`, whose value can begin with one
ys = from x in xs
    where (x > 1)
    select (x + 1) * 2
print(ys)
total = from x in xs
    aggregate (a, b) => a + b
print(total)
```

Case: [queries/words-are-names.kz](../corpus/queries/words-are-names.kz)
```kurz
// a word of a clause is a name wherever no clause can stand
take = [1, 2]
sum = take.Count + 2
first = from x in take where x > 1 first
print(sum)
print(first)
```

Case: [queries/parentheses.kz](../corpus/queries/parentheses.kz)
```kurz
xs = [1, 2, 3]

// a query takes the longest expression it can, and parentheses end it
print(from x in xs sum x + 1)
print((from x in xs sum x) + 1)
print((from x in xs where x > 1).Count)
```

Case: [queries/inside-expression.kz](../corpus/queries/inside-expression.kz)
```kurz
xs = [1, 2, 3]
// inside a larger expression a query stands in parentheses
print(1 + from x in xs count)
```

Case: [queries/value-minus.kz](../corpus/queries/value-minus.kz)
```kurz
xs = [4, 1, 7]
// `max - x` reads as a subtraction, so a value that starts with `-` stands in parentheses, `max (-x)`
print(from x in xs max -x)
```

Case: [queries/value-unused.kz](../corpus/queries/value-unused.kz)
```kurz
xs = [1, 2]
// a query that changes nothing is no statement, since nothing takes its value
from x in xs select x
print(xs)
```

Case: [queries/nested.kz](../corpus/queries/nested.kz)
```kurz
xs = [5, 3, 9]
ys = [3, 5, 5]

// a query inside another one reads the names of the outer one's row
print(from x in xs where (from y in ys any y == x) select x)
print(from x in xs select { x, Near = from y in ys where y < x select y })
```

Case: [queries/for.kz](../corpus/queries/for.kz)
```kurz
int Seen(int x) {
    print("seen {x}")
    return x
}

// a loop over a query runs its body for each row as the query reads it, and makes no list of them
for x in from x in [1, 2, 3] where Seen(x) > 1 {
    print(x)
    if x == 2 {
        break
    }
}

xs = [3, 1, 2]
mut ys = List<int>()
for x in from x in xs {
    ys.Add(x)
}
print(ys)
```

Case: [queries/source-written.kz](../corpus/queries/source-written.kz)
```kurz
// a query gives a list of its own, which a write to its source does not reach, for a source of one item and of none
mut xs = [3]
ys = from x in xs order by x
xs[0] = 5
print(ys)
print(xs)
mut one = [7]
two = from x in one select x
one[0] = 8
print(two)
mut es = List<int>()
fs = from x in es
es.Add(4)
print(fs)
print(es)
```

Case: [queries/source-changes.kz](../corpus/queries/source-changes.kz)
```kurz
class Bag(mut List<int> Items) {
    pub int Push(int x) {
        Items.Add(x * 10)
        return x
    }

    pub int Drop(int x) {
        Items.RemoveAt(0)
        return x
    }
}

// a query reads its source as it was when the query began, and a change its own functions make stands in the list
a = Bag([1, 2])
print(from x in a.Items select a.Push(x))
print(a.Items)
b = Bag([1, 2, 3])
print(from x in b.Items select b.Drop(x))
print(b.Items)
```

Case: [queries/else.kz](../corpus/queries/else.kz)
```kurz
// an error case that a call in a clause gives goes to the `else` of that call, or it ends the query and leaves the function
print(from t in ["1", "x"] select (int.Parse(t) else { ParseError => 0 }))

List<int> | ParseError Read(List<string> texts) => from t in texts select int.Parse(t)

print(Read(["1"]) else { ParseError => [0] })
outer: for t in ["y"] {
    ys = from u in [t] select int.Parse(u) else {
        ParseError => {
            print("none")
            break outer
        }
    }
    print(ys)
}
print("end")
```

Case: [queries/break.kz](../corpus/queries/break.kz)
```kurz
for i in 1..3 {
    ys = from t in ["1"] select int.Parse(t) else {
        // a `break` in a query names the loop it ends, since the query reads its rows in a loop
        ParseError => break
    }
    print(ys.Count + i)
}
```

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

Case: [keywords/after-query.kz](../corpus/keywords/after-query.kz)
```kurz
keyword take <int n> {
    print("taken {n}")
}

xs = [1, 2, 3]

// a line that begins with a keyword of the file is a use of it, and no clause of the query before it
ys = from x in xs where x > 1
take 7
print(ys)
```

Case: [queries/generic.kz](../corpus/queries/generic.kz)
```kurz
// in a generic function a query reads and gives values of the type parameter
List<T> Twice<T>(List<T> xs) => from x in xs from i in 1..2 select x

List<List<T>> Groups<T: Key>(List<T> xs) => from x in xs group by K = x select list x

print(Twice([1, 2]))
print(Twice(["a"]))
print(Groups([1, 2, 1]))
```

Case: [queries/list-where.kz](../corpus/queries/list-where.kz)
```kurz
xs = [1, 2, 3]
// a list has no `Where` and no other of C#'s query calls: the error writes the query, `from x in xs where x > 1`
print(xs.Where(x => x > 1))
```

Case: [keywords/query-in-template.kz](../corpus/keywords/query-in-template.kz)
```kurz
// a query in a template reads the slots of its keyword, and its rows' names are the template's own
keyword each_big <List<int> list> <block do> {
    big = from x in list where x > 1
    for y in big { do }
    print(from x in big sum x)
}

each_big [1, 2, 3] { print("hi") }
x = 4
each_big [1, x] { print("ho {x}") }
```

Case: [keywords/query-as-value.kz](../corpus/keywords/query-as-value.kz)
```kurz
// the value a keyword gives may be a query's, and a query may be a value a keyword takes
keyword total_of <List<int> list> { from x in list sum x }

print(total_of [1, 2, 3])
xs = [3, 1]
print(total_of from x in xs select x * 2 + 1)
```

### Q2 (decided, §12) `from`, `where` and `let`

`from x in xs` reads the items of a list, the numbers of a range, the items of a parallel view (Z9) or the
entries of a map, each as `x`, whose `Key` and `Value` an entry has, and `from key, value in m` reads the two
parts of each entry; the order of a map's entries is none a program may rely on (M9). Two names over another
source are `type-mismatch`, and so is a source that is none of these, a `string` among them *(assumed: the
build's reading)*. A second `from` evaluates its source for each row before it and reads the list as it is
then, from its start, and that source may name the row, `from u in users from o in u.Orders` *(assumed,
§12)*.

`where` keeps the rows its condition holds for, a `bool` as an `if` takes it: another type is
`type-mismatch`, and no condition `syntax`. A check for `null` in it holds in the clauses after it, as one
holds after `&&` (N2) *(assumed)*. `let net = o.Total * 0.8m` names a value of the row, worked out once for
each *(assumed, §12)*. A name of a row is a new name, as a loop's is, and `redeclared` where the name is
taken (V9). It ends with the query, so that the loop in `for x in from x in xs` may take it again
*(assumed)*.

Case: [queries/source.kz](../corpus/queries/source.kz)
```kurz
mut ages = Map<string, int>()
ages["Ann"] = 3
ages["Bob"] = 5

// a range is a source too, and a map is one with two names; its entries have no order a program may rely on, so `order by` gives them one
print(from i in 1..10 where i % 4 == 0 select i * i)
print(from name, age in ages where age > 3 select name)
print(from name, age in ages order by name select { name, age })
```

Case: [queries/source-no-list.kz](../corpus/queries/source-no-list.kz)
```kurz
// a query reads a list, a range, a map or a parallel view, and a `string` is none of them
print(from c in "abc" select c)
```

Case: [queries/second-from.kz](../corpus/queries/second-from.kz)
```kurz
data User(string Name, List<int> Orders)

users = [User("Ann", [5, 7]), User("Bob", []), User("Cid", [9])]

// a second `from` reads its source from its start for each row before it, and the source may name that row
print(from u in users from o in u.Orders where o > 5 select "{u.Name} {o}")
print(from i in 1..3 from j in 1..3 where i < j select i * 10 + j)
```

Case: [queries/let.kz](../corpus/queries/let.kz)
```kurz
data Order(int Id, decimal Total)

orders = [Order(1, 10m), Order(2, 5m), Order(3, 1m)]

// `let` names a value of the row, worked out once, which the clauses after it read
print(from o in orders let net = o.Total * 0.8m where net >= 4m order by net select "{o.Id}: {net}")
```

Case: [queries/null-check.kz](../corpus/queries/null-check.kz)
```kurz
data User(string Name, string? City)

users = [User("Ann", "Wien"), User("Bob", null), User("Cid", "Linz")]

// a check in `where` holds in the clauses after it, as one holds after `&&`
List<string> cities = from u in users where u.City != null order by u.City select u.City
print(cities)
```

Case: [queries/where-no-bool.kz](../corpus/queries/where-no-bool.kz)
```kurz
data User(string Name, bool? Active)

users = [User("Ann", true)]

// `where` takes a `bool`, as an `if` does, and `u.Active` may be null
print(from u in users where u.Active select u.Name)
```

Case: [queries/where-empty.kz](../corpus/queries/where-empty.kz)
```kurz
xs = [1, 2]
print(from x in xs where)
```

Case: [queries/row-name-taken.kz](../corpus/queries/row-name-taken.kz)
```kurz
x = 3
// the name of a row is a new name, as a loop's is
print(from x in [1, 2] select x)
print(x)
```

### Q3 (assumed, §12) `join`

`join o in orders on o.Buyer == u.Id` gives each row before it with each row of `orders` whose value is equal, in
the order of the rows before it and for one of them in the order of `orders`; `join o? in orders on ...` keeps a
row with no partner too, its `o` `null`. The condition is one `==` with one side from each source, in either
order, else `syntax`. Its two sides have one type, or the joined source's is one the other widens to (T7)
*(assumed: the build's reading)*, and other types are `type-mismatch`, a joined side of the narrower type among
them, and so is a type that `==` does not take; a value that can change where it is held is `mutable-key` (K12). A
side that is `null` pairs with nothing. The joined source is one that `from` reads under one name, and two names
are `syntax`. It is evaluated once, when Q1 says, for all the rows, so that it names none, which is
`unknown-name`, and it is read once, into a map of its rows by their values, so that no row is compared with every
other *(assumed: the build's reading)*. That map has room for one entry of each row from the start (M9), whether
or not two rows share a value (§4), in 1 MiB of entries at most, past which it grows as any map does *(assumed:
§4)*.

Case: [queries/join.kz](../corpus/queries/join.kz)
```kurz
data User(int Id, string Name)

data Order(int Id, int Buyer)

users = [User(1, "Ann"), User(2, "Bob"), User(3, "Cid")]
orders = [Order(10, 1), Order(11, 3), Order(12, 1), Order(13, 9)]

// the pairs whose two values are equal, in the order of the first source and for one of its rows in the order of the second
print(from u in users join o in orders on o.Buyer == u.Id select "{u.Name} {o.Id}")

// `join o?` keeps a row with no partner too, its `o` null
print(from u in users join o? in orders on o.Buyer == u.Id select "{u.Name} {o?.Id ?? 0}")

// a source of numbers stands where a source of rows does
print(from a in [1, 2] join b? in [2, 3] on a == b select "{a} {b ?? 0}")

// the two sides of `==` stand in either order
print(from u in users join o in orders on u.Id == o.Buyer count)
```

Case: [queries/join-many-rows.kz](../corpus/queries/join-many-rows.kz)
```kurz
data Order(int Id, int? Buyer)

data Buyer(int Id, int Orders)

// a list as the second source, each of whose rows is the partner of one row
orders = from i in 0..<1000 select Order(i, 999 - i)
print("{from n in 0..<1000 join o in orders on o.Buyer == n count} {from n in 0..<1000 join o in orders on o.Buyer == n sum o.Id}")

// rows of one key, and rows with a key of `null`, which have no partner
few = [Order(20, 0), Order(21, 1), Order(22, 2), Order(31, 1), Order(40, null)]
print(from n in 0..2 join o in few on o.Buyer == n select "{n} {o.Id}")

// a map and a range as the second source
mut words = Map<int, string>()
words[1] = "one"
words[3] = "three"
print(from n in [3, 2, 1] join w in words on w.Key == n select "{n} {w.Value}")
print(from n in 0..9 join m in 2..4 on m == n select m)

// a second source with no row
print(from n in 0..9 join m in 5..<5 on m == n select m)
print(from n in 1..2 join o? in List<Order>() on o.Buyer == n select "{n} {o?.Id ?? 0}")

// a query as the second source
print(from n in 1..9 join b in (from o in few group by id = o.Buyer ?? -1 select Buyer(id, count)) on b.Id == n select "{n} {b.Orders}")
```

Case: [queries/join-widens.kz](../corpus/queries/join-widens.kz)
```kurz
data Order(long Buyer, int Id)

data Visit(int? Buyer, int Id)

ids = [1, 2, 3]
orders = [Order(1, 10), Order(3, 11), Order(1, 12)]
visits = [Visit(null, 20), Visit(2, 21), Visit(null, 22)]

// a value of the rows before the `join` widens to the type of the joined source's, an `int` to a `long`
print(from i in ids join o in orders on o.Buyer == i select "{i} {o.Id}")

// a side that is null pairs with nothing, with another null among it, and `join w?` keeps its row
print(from i in ids join v in visits on v.Buyer == i select "{i} {v.Id}")
print(from v in visits join w in visits on v.Buyer == w.Buyer select v.Id)
print(from v in visits join w? in visits on v.Buyer == w.Buyer select "{v.Id} {w?.Id ?? 0}")
```

Case: [queries/join-narrower-row.kz](../corpus/queries/join-narrower-row.kz)
```kurz
data Order(long Buyer, int Id)

orders = [Order(1, 10)]
// the joined source's value is not widened to the type of the rows before it: a conversion, `long(i)`, says so
print(from o in orders join i in [1, 2] on i == o.Buyer select i)
```

Case: [queries/join-no-equality.kz](../corpus/queries/join-no-equality.kz)
```kurz
xs = [1, 2]
ys = [2, 3]
// `join` pairs the rows by one `==`; another condition stands in a `where` after a second `from`
print(from x in xs join y in ys on x > y select x)
```

Case: [queries/join-evaluated.kz](../corpus/queries/join-evaluated.kz)
```kurz
List<int> Rows(string name) {
    print(name)
    return [3, 1, 2]
}

// the two sources are evaluated in the order they stand in
print(from x in Rows("left") join y in Rows("right") on x == y select x)

// the joined source is evaluated once, where no row reads it too
none = List<int>()
print(from x in none join y in Rows("right") on x == y select x)
```

Case: [queries/join-one-side.kz](../corpus/queries/join-one-side.kz)
```kurz
xs = [1, 2]
ys = [2, 3]
// one side of the `==` reads the row of the second source, the other the rows before it
print(from x in xs join y in ys on x == x select x + y)
```

Case: [queries/join-types.kz](../corpus/queries/join-types.kz)
```kurz
xs = [1]
ys = ["a"]
// both sides have one type, or the first one widens to the second's, which an `int` and a `string` do not
print(from x in xs join y in ys on x == y select x)
```

Case: [queries/join-mutable-key.kz](../corpus/queries/join-mutable-key.kz)
```kurz
class Tag(string Name) equal by Name, Weight {
    pub mut int Weight = 0
}

// a `join` holds the rows of its source by the hash of their values
print(from a in [Tag("a")] join b in [Tag("a")] on a == b count)
```

### Q4 (assumed, §12) `order by`

`order by p.Age descending, p.Name` sorts the rows by a key, or by several with commas between them, each of
which orders the rows that the keys before it leave equal, and each `descending` where that word follows it.
Rows of equal keys keep their order. `null` stands before every value, and with `descending` after every
one. A key has a type that `SortBy` orders (X8): another is `type-mismatch`, and an enum without numbers
`enum-number` (D20). The source stays as it is. With `take` right after it the sort keeps no more rows than
`take` asks for.

Case: [queries/order-by-many-rows.kz](../corpus/queries/order-by-many-rows.kz)
```kurz
enum Level { Low = 1, Mid = 5, High = 9 }

data Row(int Id, string Name, int Near, int Far, ulong Wide, char Letter, Level Level)

ulong Drawn(mut ulong state) {
    state = state *% 6364136223846793005UL +% 1442695040888963407UL
    return state >> 33
}

List<Row> Rows(int count) {
    letters = ['a', 'é', 'z', 'b', '界']
    levels = [Level.High, Level.Low, Level.Mid]
    names = ["", "a", "ab", "name number 1", "name number 2", "a name that goes on 1", "a name that goes on 2", "a name\0"]
    mut state = 3UL
    mut rows = List<Row>()
    for i in 0..<count {
        n = int(Drawn(mut state) % 1000000UL)
        far = int(Drawn(mut state)) - 1073741824
        rows.Add(Row(i, names[n % 8], n % 11 - 5, far, ulong(n % 7) +% 18446744073709551612UL, letters[n % 5], levels[n % 3]))
    }

    return rows
}

// whether the rows the ids name stand in the order `before` gives, those it does not tell apart in the order of the list
bool InOrder(List<int> ids, List<Row> rows, (Row, Row) => bool before) {
    mut i = 1
    while i < ids.Count {
        a = rows[ids[i - 1]]
        b = rows[ids[i]]
        if before(b, a) || (!before(a, b) && a.Id > b.Id) {
            return false
        }

        i = i + 1
    }

    return ids.Count == rows.Count
}

mut held = [true, true, true, true, true, true, true, true, true, true]
for count in [0, 1, 2, 20, 21, 300] {
    rows = Rows(count)
    names = from r in rows order by r.Name select r.Id
    held[0] = held[0] && InOrder(names, rows, (a, b) => a.Name < b.Name)
    held[1] = held[1] && InOrder(from r in rows order by r.Name descending select r.Id, rows, (a, b) => a.Name > b.Name)
    held[2] = held[2] && InOrder(from r in rows order by r.Near select r.Id, rows, (a, b) => a.Near < b.Near)
    held[3] = held[3] && InOrder(from r in rows order by r.Near descending select r.Id, rows, (a, b) => a.Near > b.Near)
    held[4] = held[4] && InOrder(from r in rows order by r.Far select r.Id, rows, (a, b) => a.Far < b.Far)
    held[5] = held[5] && InOrder(from r in rows order by r.Far descending select r.Id, rows, (a, b) => a.Far > b.Far)
    held[6] = held[6] && InOrder(from r in rows order by r.Wide descending select r.Id, rows, (a, b) => a.Wide > b.Wide)
    held[7] = held[7] && InOrder(from r in rows order by r.Letter select r.Id, rows, (a, b) => a.Letter < b.Letter)
    held[8] = held[8] && InOrder(from r in rows order by r.Level descending select r.Id, rows, (a, b) => a.Level > b.Level)
    held[9] = held[9] && (from r in rows order by r.Name select r.Id take 5) == names[0..<(count < 5 ? count : 5)]
}

print("a name: {held[0]}")
print("a name, falling: {held[1]}")
print("a number of few values: {held[2]}")
print("a number of few values, falling: {held[3]}")
print("a number of many values: {held[4]}")
print("a number of many values, falling: {held[5]}")
print("a `ulong`, falling: {held[6]}")
print("a letter: {held[7]}")
print("an enum, falling: {held[8]}")
print("the first of them: {held[9]}")
```

Case: [queries/order-by.kz](../corpus/queries/order-by.kz)
```kurz
data Person(string Name, int? Age)

people = [Person("Cy", 40), Person("Ann", 31), Person("Bo", null), Person("Di", 31)]

// rows of equal keys keep their order, and `null` stands before every value
print(from p in people order by p.Age select p.Name)

// `descending` turns the order of its key around, `null` last then, and rows of equal keys keep their order all the same
print(from p in people order by p.Age descending select p.Name)

// a key after a comma orders the rows that the keys before it leave equal
print(from p in people order by p.Age descending, p.Name descending select p.Name)

// the source stays as it was
print(people[0].Name)
```

Case: [queries/order-by-class.kz](../corpus/queries/order-by-class.kz)
```kurz
class Box(int V)

// a key has a type that `<` orders, and a class is none
print(from x in [1, 2] order by Box(x) select x)
```

Case: [queries/order-by-enum.kz](../corpus/queries/order-by-enum.kz)
```kurz
enum Plan { Free, Pro }

// the values of an enum are ordered by their numbers, and `Plan` numbers none
print(from p in [Plan.Pro, Plan.Free] order by p)
```

### Q5 (assumed, §12) `take`, `skip` and `distinct`

`take n` gives the first `n` rows and `skip n` the rows after them, each of the rows the clause before it
gave; a negative number is read as 0, as in C#. The number is an `int`, a `long` being `narrowing-conversion`
(T7), and it is evaluated once, when Q1 says, for all the rows, so that it names none, which is `unknown-name`
*(assumed: the build's reading)*. `take` reads no row past the last one it gives. `distinct` gives each value
once, where it stood first, two values being one where `==` says so; a type that `==` does not take is
`type-mismatch`, and one whose value can change where it is held `mutable-key` (K12). These three may also
follow `select`. Before a `select`, `distinct` compares what `from` reads, so that the value of a `let` tells
no two rows apart and the one of the first row stays, and where the rows have several names, after a second
`from`, a `join` or two names over a map, it is `syntax` *(assumed: the build's reading)*.

Case: [queries/take-skip.kz](../corpus/queries/take-skip.kz)
```kurz
xs = [1, 2, 3, 4]
print(from x in xs take 2)
print(from x in xs skip 3)
print(from x in xs skip 9)

// a negative number takes no row and leaves none out, as in C#
print(from x in xs take -1)
print(from x in xs skip -1 count)

// each clause reads the rows the one before it gave, so their order matters
print(from x in xs take 3 skip 1)
print(from x in xs order by -x take 2)
print(from x in xs take 2 order by -x)

// after `select` they count what it gives
print(from x in xs from y in xs select x * y take 5)
```

Case: [queries/take-evaluated.kz](../corpus/queries/take-evaluated.kz)
```kurz
List<int> Rows() {
    print("source")
    return [3, 1, 2]
}

int Count(int n) {
    print("count {n}")
    return n
}

int Read(int x) {
    print("read {x}")
    return x
}

// a count is evaluated once, after the source and before the first row
print(from x in Rows() skip Count(1) take Count(2))

// behind an `order by` it is evaluated once the rows are read
print(from x in Rows() order by Read(x) take Count(2))
```

Case: [queries/distinct.kz](../corpus/queries/distinct.kz)
```kurz
data P(int A, int B)

words = ["b", "a", "b", "cc", "a"]

// each value once, where it stood first; two values are one where `==` says so
print(from w in words distinct)
print(from w in words select w.Bytes.Count distinct)
print(from p in [P(1, 2), P(1, 2), P(0, 3)] distinct count)
// an order in front of it changes nothing of that
print(from w in words order by w distinct count)
```

Case: [queries/distinct-then-take.kz](../corpus/queries/distinct-then-take.kz)
```kurz
data Order(string City, int Total)

orders = [Order("b", 1), Order("a", 2), Order("a", 3), Order("a", 4), Order("c", 5)]

// `take` and `skip` count the values that `distinct` gives, so the sort before them keeps every row
print(from o in orders order by o.Total select o.City distinct take 2)
print(from o in orders order by o.Total select o.City distinct skip 1 first)
```

Case: [queries/distinct-of-functions.kz](../corpus/queries/distinct-of-functions.kz)
```kurz
List<(int) => int> steps = [x => x + 1, x => x * 2]
// `distinct` compares with `==`, which no function value takes
print((from s in steps distinct).Count)
```

Case: [queries/distinct-mutable-nullable.kz](../corpus/queries/distinct-mutable-nullable.kz)
```kurz
class Tag(mut int N) equal by N

List<Tag?> tags = [Tag(1), null, Tag(1)]

// a value that may be null is held by its hash too, which a change of `N` would change
print((from t in tags distinct).Count)
```

Case: [queries/distinct-mutable-key.kz](../corpus/queries/distinct-mutable-key.kz)
```kurz
class Tag(string Name) equal by Name, Weight {
    pub mut int Weight = 0
}

// `distinct` holds each value by its hash, which a change of `Weight` would change
print((from t in [Tag("a"), Tag("b")] distinct).Count)
```

### Q6 (decided, §12) `group by`

`group by o.City` puts the rows with equal values into groups, and after it the words read the rows of one
group: `count`, `sum`, `min`, `max`, `average`, `first`, `last`, `any` and `all`, as Q8 has them, and `list
o` for the rows themselves (§12, issue K1173). A query in such a clause
reads them in its first source, `from p in list o`, and names them nowhere else; the group's words are not
read inside it either, where `min o.Total` is `syntax`, so that a `let` before it names such a value
*(assumed: the build's reading)*. A value has the name of the variable or the member it reads, or one it is
given, `Big = o.Total > 4m`, else it is `syntax`; two of one name are `redeclared`, and several values with
commas between them group the rows in which all are equal *(assumed)*. A type that `==` does not take is
`type-mismatch`, and one whose value can change where it is held `mutable-key` (K12). A `where` after it
chooses among the groups, and so do the other clauses *(assumed, §12)*. The groups come in the order of their
first rows, and the rows whose value is `null` are one group *(assumed)*. A group has a row, so that `min`,
`max`, `average`, `first` and `last` of it are nullable only where the value they read is, as `first u.City`
of a `string?` is one; `min`, `max` and `average` of such a value are `type-mismatch` here too (Q8)
*(assumed)*.

A word that ends the query reads the groups, and not the rows of one: `count` gives their number and `max
City` the greatest of their names, while `sum o.Total` is `unknown-name` there and `first` is `syntax`, since
a group is no value *(assumed: the build's reading)*.

`o` alone has no one value in a group and is `unknown-name`. A query whose `group by` no `select` and no
ending word follows is `syntax`. Where a variable of the name of such a word is visible, `count` say, the
word is `redeclared`, since it could be read both ways *(assumed)*.

Case: [queries/group-no-equality.kz](../corpus/queries/group-no-equality.kz)
```kurz
List<(int) => int> steps = [x => x + 1, x => x * 2]
// `group by` finds the rows of one key with `==`, which no function value takes
print((from s in steps group by s select 1).Count)
```

Case: [queries/group.kz](../corpus/queries/group.kz)
```kurz
data Order(int Id, string City, decimal Total)

orders = [Order(1, "Wien", 5m), Order(2, "Linz", 7m), Order(3, "Wien", 2m)]

// the groups come in the order of their first rows, and a word such as `sum` reads the rows of one group
print(from o in orders group by o.City select { City, N = count, Sum = sum o.Total })
print(from o in orders group by o.City select { City, Ids = list o.Id, Most = max o.Total })

// two values group the rows in which both are equal, and `Big =` names one that has no name of its own
print(from o in orders group by o.City, Big = o.Total > 4m select { City, Big })

// a query over the rows of a group reads them as a list
print(from o in orders group by o.City select { City, Large = (from p in list o where p.Total > 4m count) })

// a `where` after it reads the groups, and `count` at the end counts them
print(from o in orders group by o.City where count > 1 select City)
print(from o in orders group by o.City count)
```

Case: [queries/group-null.kz](../corpus/queries/group-null.kz)
```kurz
data User(string Name, string? City)

users = [User("Ann", null), User("Bob", "Linz"), User("Cid", null)]

// the rows whose value is `null` are one group
print(from u in users group by u.City select { City, N = count })
```

Case: [queries/group-word-in-query.kz](../corpus/queries/group-word-in-query.kz)
```kurz
data Order(string City, int Total)

orders = [Order("a", 1), Order("a", 5), Order("b", 2)]

// a word of the group is read outside the query over its rows, so a `let` gives its value a name for that query
print(from o in orders
      group by o.City
      let least = min o.Total
      select { City, More = from p in list o where p.Total > least select p.Total })

// a word that ends the query reads the groups
print(from o in orders group by o.City count)
```

Case: [queries/group-row.kz](../corpus/queries/group-row.kz)
```kurz
data Order(int Id, string City)

orders = [Order(1, "Wien")]

// a group has many rows, so `o` has no one value after it; `list o` gives them all
print(from o in orders group by o.City select { City, o.Id })
```

Case: [queries/group-no-select.kz](../corpus/queries/group-no-select.kz)
```kurz
xs = [1, 1, 2]
// a group is no value of its own, so a `select` says what to give for it
print(from x in xs group by x)
```

Case: [queries/group-word-taken.kz](../corpus/queries/group-word-taken.kz)
```kurz
xs = [1, 1, 2]
count = 3
// where a variable `count` is visible, `count` would have two meanings in a group
print(from x in xs group by x select { x, N = count })
print(count)
```

Case: [queries/group-mutable-key.kz](../corpus/queries/group-mutable-key.kz)
```kurz
class Tag(string Name) equal by Name, Weight {
    pub mut int Weight = 0
}

// a group is held by the hash of its value, so a copy of the field, `Name = t.Name`, is what groups the rows
print(from t in [Tag("a"), Tag("a")] group by T = t select count)
```

### Q7 (decided, §12) `select` and fields in braces

`select` gives a value for each row that is left, and runs for no other *(assumed, §12)*. `select { o.Id,
City = o.Buyer.City }` gives a value with the fields in the braces, of a `data` type that has no name (§12,
issue K1173). A field takes the name of the variable or the
member it reads, and any other value needs one, `After = u.Age + 1`, else it is `syntax`; two fields of one
name are `redeclared` *(assumed)*. Such a value prints as `{ Id = 1, City = Wien }`, is equal field by
field, takes `with`, and goes into a list, a map and a generic function; the same names with the same types
in the same order are one type, in two queries too *(assumed)*. The type cannot be written, so that a place
that needs a declared type gets a value of that type, `select CityRow(...)`, else it is `type-mismatch`
*(assumed)*. After `select` stand only `take`, `skip`, `distinct` and a word that ends the query, else it
is `syntax`.

Case: [queries/select.kz](../corpus/queries/select.kz)

Case: [queries/fields.kz](../corpus/queries/fields.kz)
```kurz
data User(string Name, int Age)

users = [User("Ann", 31), User("Bob", 40)]

// fields in braces make a row of a type without a name; a field takes the name of what it reads, or the one before its `=`
rows = from u in users select { u.Name, After = u.Age + 1 }
print(rows)
print(rows[1].Name)

// the same fields in another query are the same type, whose values are equal field by field
others = from u in users where u.Age > 35 select { u.Name, After = 41 }
print(others[0] == rows[1])
print(rows[0] with { After = 0 })
```

Case: [queries/fields-in-generic.kz](../corpus/queries/fields-in-generic.kz)
```kurz
data User(string Name, int Age)

Map<string, V> Keyed<V>(string key, V value) {
    mut m = Map<string, V>()
    m[key] = value
    return m
}

users = [User("Ann", 31), User("Bob", 40)]
rows = from u in users select { u.Name, Older = u.Age + 1 }

// a row in braces is the type argument of a generic function, a value of a map and an item of a list
mut byName = Keyed("Ann", rows[0])
byName["Bob"] = rows[1]
print(byName["Bob"])
mut kept = [rows[0]]
kept.Add(rows[1])
print(kept[0] == byName["Ann"])
print(kept.Count)
```

Case: [queries/field-no-name.kz](../corpus/queries/field-no-name.kz)
```kurz
xs = [1, 2]
// `x + 1` has no name to take, so the field says its own, `Sum = x + 1`
print(from x in xs select { x + 1 })
```

Case: [queries/field-twice.kz](../corpus/queries/field-twice.kz)
```kurz
xs = [1, 2]
print(from x in xs select { A = x, A = 2 })
```

Case: [queries/fields-for-data.kz](../corpus/queries/fields-for-data.kz)
```kurz
data CityRow(int Id)

// a row in braces is no value of a declared type with the same fields: `select CityRow(x)` makes one
List<CityRow> Rows(List<int> xs) => from x in xs select { Id = x }

print(Rows([1]))
```

Case: [queries/after-select.kz](../corpus/queries/after-select.kz)
```kurz
xs = [1, 2, 3]
// the rows end at `select`, which only `take`, `skip`, `distinct` and an ending word follow
print(from x in xs select x * 2 where x > 1)
```

### Q8 (decided, §12) The words that give one value

A query that ends in `count`, `sum`, `min`, `max`, `average`, `first`, `last`, `any`, `all` or `aggregate` gives one
value, `from o in orders where o.Paid sum o.Total` (§12, issue K1173).
`count`, `first` and `last` take no value; `sum`, `min`, `max` and `average` take one worked out for each row, or read
the row itself where they have none, and after `select` what it gives; `any` and `all` take a condition on the row, and
`any` alone says whether there is a row. After `select` no name stands for its value, so that `all`, a condition after
`any` and a value after `sum`, `min`, `max` or `average` are `syntax` *(assumed)*. Nothing follows the word but its
value, else it is `syntax`. What `select` gives is made for each row `count` counts, as the function of C#'s `Select`
runs for a `Count()` after it, for each row where `last` ends the query, and for the row that settles `first` and `any`
*(assumed)*.

`aggregate (a, b) => a + b` folds the values from the first one on, and `aggregate 0m, (a, b) => a + b` from
a start value, two of C#'s three forms; a third argument, which makes the result out of what the fold gave,
has none here, since the query stands in an expression *(assumed)*. What the fold holds has the start value's type, or
the rows' where there is none, and the function gives a value that goes into it as an assignment's does, else
it is `type-mismatch` or `narrowing-conversion` (T7). The start value and a function that is written as a call
are evaluated once (Q1), however many rows there are, and a change the start value makes to the list of a
variable is one the query sees, as in C# *(assumed)*.

**With no row** `count` and `sum` are 0, `any` is `false`, `all` is `true`, and `aggregate` with a start
value gives that value. `min`, `max`, `average`, `first`, `last` and `aggregate` without a start value give
a `T?`, `null` for no row, and are `type-mismatch` for values that can be `null` themselves, since the
result could not tell the two apart *(assumed)*.

**Their types.** `count` is an `int`. `sum` adds as `+` does and overflows as it does (T5): integers narrower
than an `int` add up in an `int`, and `float` values in a `double`, which is rounded once at the end. The
`average` of integers is a `double`, and of `float` and `decimal` values their own type; it adds integers in
a `long`, whose `overflow` it has, and `ulong` and `float` values in a `double`. A type that cannot be added
is `type-mismatch` for both, a nullable number among them. `min` and `max` order what `SortBy` orders (X8),
`double` values as `Sort` orders them, give the first of the values that are equal, and an enum without
numbers is `enum-number` (D20) *(assumed)*.

**No row past the answer.** `any`, `all` and `first` read no row past the one that settles them, and `last`
reads every row *(assumed)*.

Case: [queries/select-then-count.kz](../corpus/queries/select-then-count.kz)
```kurz
int Read(int x) {
    print("read {x}")
    return x
}

xs = [1, 2]

// what `select` gives is made for each row that `count` counts, as C#'s `Count()` does after a `Select`
print(from x in xs select Read(x) count)

// `any` alone says whether there is a row, and the first one settles it
print(from x in xs select Read(x) any)

// a row that `take` leaves out is not read
print(from x in xs select Read(x) take 1 count)
```

Case: [queries/all-after-select.kz](../corpus/queries/all-after-select.kz)
```kurz
xs = [1, 2]
// `all` takes a condition on the row, and after `select` no name stands for it
print(from x in xs select x * 2 all x > 1)
```

Case: [queries/totals.kz](../corpus/queries/totals.kz)
```kurz
xs = [4, 1, 7]
print(from x in xs count)
print(from x in xs sum x)

// the sum has the type that `+` gives, so `long` values add up to a `long`
print(from x in xs sum long(x) * 1000000000)
print(from x in xs min x)
print(from x in xs max (-x))
print(from x in xs average x)
print(from x in xs any x > 5)
print(from x in xs all x > 5)
print(from x in xs first)
print(from x in xs last)

// a word after `select` reads what it gives
print(from x in xs where x > 4 select x * 2 first)
```

Case: [queries/totals-empty.kz](../corpus/queries/totals-empty.kz)
```kurz
none = List<int>()

// no rows add up to 0, and all of them pass a condition, since there is none that fails it
print(from x in none select x * 2)
print(from x in none count)
print(from x in none sum x)
print(from x in none any x > 2)
print(from x in none all x > 2)

// no row gives a least, a greatest, an average, a first, a last or a fold, so each of these words gives a value that may be null
print(from x in none min x)
print(from x in none max x)
print(from x in none average x)
print(from x in none first)
print(from x in none last)
print(from x in none aggregate (a, b) => a * b)

// a fold from a start value gives that value
print(from x in none aggregate 7, (a, b) => a + b)
```

Case: [queries/average-types.kz](../corpus/queries/average-types.kz)
```kurz
List<float> fs = [0.5f, 1.0f]
ds = [1.10m, 2.20m]

// the average of `float` values is a `float`, of `decimal` values a `decimal` and of integers a `double`
float? f = from x in fs average
decimal? d = from x in ds average
double? i = from x in [1, 2] average
print(f)
print(d)
print(i)
```

Case: [queries/calls.kz](../corpus/queries/calls.kz)
```kurz
bool Big(int x) {
    print("test {x}")
    return x > 1
}

int Key(int x) {
    print("key {x}")
    return -x
}

xs = [1, 2, 3]

// a clause runs once for each row it reads, in their order
print(from x in xs order by Key(x))

// `any`, `all`, `first` and `take` read no row past the one that settles what they give
print(from x in xs any Big(x))
print(from x in xs all Big(x))
print(from x in xs where Big(x) select x * 10 first)
print(from x in xs where Big(x) take 1)

// `select` runs for the rows that are left
print(from x in xs order by -x take 1 select Key(x))
```

Case: [queries/aggregate.kz](../corpus/queries/aggregate.kz)
```kurz
xs = [1, 2, 3, 4]

// from the first row on, so that one row is given back with no call
print(from x in xs aggregate (a, b) => a * 10 + b)
print(from x in [5] aggregate (a, b) => a * 10 + b)

// from a start value, whose type the result has
print(from x in xs aggregate "", (text, n) => "{text}{n}")
print(from x in xs select x * 2 aggregate 100, (a, b) => a - b)
```

Case: [queries/aggregate-seed.kz](../corpus/queries/aggregate-seed.kz)
```kurz
int Seed() {
    print("seed")
    return 0
}

int Row(int x) {
    print("row {x}")
    return x
}

// the start value is made before the first row is read
print(from x in [1, 2] select Row(x) aggregate Seed(), (a, b) => a + b)
```

Case: [queries/evaluated-once.kz](../corpus/queries/evaluated-once.kz)
```kurz
List<int> Rows() {
    print("source")
    return [1, 2, 3]
}

int Start() {
    print("start value")
    return 10
}

(int, int) => int Pick() {
    print("function")
    return (a, b) => a + b
}

// each is evaluated once, in the order it is written in, however many rows there are
print(from x in Rows() aggregate Start(), Pick())
print(from x in Rows() where x > 5 aggregate Start(), Pick())
```

Case: [queries/aggregate-seed-changes.kz](../corpus/queries/aggregate-seed-changes.kz)
```kurz
int Emptied(mut List<int> items) {
    items.Clear()
    return 10
}

mut xs = [1, 2]

// the start value is made before the query reads the list of the variable, as in C#, so the query finds no row in the list it emptied
print(from x in xs aggregate Emptied(mut xs), (a, b) => a + b)
print(xs)
```

Case: [queries/aggregate-of-nullables.kz](../corpus/queries/aggregate-of-nullables.kz)
```kurz
List<int?> xs = [1, null]
// a null result would not say whether there was no row or the fold gave null
print(from x in xs aggregate (a, b) => b)
```

Case: [queries/aggregate-type.kz](../corpus/queries/aggregate-type.kz)
```kurz
xs = [1, 2]
// the function gives a value of the start value's type, and this one gives an `int` for a `string`
print(from x in xs aggregate "", (text, n) => n)
```

Case: [queries/after-ending-word.kz](../corpus/queries/after-ending-word.kz)
```kurz
xs = [1, 2, 3]
// a word such as `count` ends the query: what it counts is said before it
print(from x in xs count where x > 1)
```

Case: [queries/sum-overflow.kz](../corpus/queries/sum-overflow.kz)
```kurz
xs = [2147483647, 1]
// the sum has the type that `+` gives, an `int` here, and leaves it as `+` does
print(from x in xs sum x)
```

Case: [queries/sum-narrow.kz](../corpus/queries/sum-narrow.kz)
```kurz
small = [byte(200), byte(100)]
// integers narrower than an `int` add up to an `int`, as two of them do with `+`
print(from b in small sum b)
```

Case: [queries/sum-float.kz](../corpus/queries/sum-float.kz)
```kurz
// `float` values are added in a `double`, as .NET's `Sum` adds them, and the sum made a `float`
xs = [float(16777216), float(1), float(1)]
print(from x in xs sum x)
print(from n in [16777216, 1, 1] sum float(n))

// added in a `float`, each step rounds back
mut float total = float(0)
for x in xs {
    total = total + x
}
print(total)
```

Case: [queries/sum-decimal.kz](../corpus/queries/sum-decimal.kz)
```kurz
xs = [1.5m, 2.25m]
// a `decimal` sum keeps the digits after the point, as `+` on two `decimal` values does
print(from x in xs sum x)
print((from x in xs sum x * 2m - 1m) + 1m)
```

Case: [queries/sum-decimal-overflow.kz](../corpus/queries/sum-decimal-overflow.kz)
```kurz
xs = [79228162514264337593543950335m, 1m]
// a `decimal` sum raises `overflow` in every build, as `+` on two `decimal` values does
print(from x in xs sum x)
```

Case: [queries/sum-of-nullables.kz](../corpus/queries/sum-of-nullables.kz)
```kurz
List<int?> xs = [1, null]
// a nullable number is no number the sum adds
print(from x in xs sum x)
```

Case: [queries/sum-of-strings.kz](../corpus/queries/sum-of-strings.kz)
```kurz
xs = ["a", "b"]
print(from x in xs sum x)
```

Case: [queries/min-of-enum.kz](../corpus/queries/min-of-enum.kz)
```kurz
enum Plan { Free, Pro }

// `min` and `max` compare the values of an enum by their numbers, and `Plan` numbers none
print(from p in [Plan.Pro, Plan.Free] min p)
```

Case: [queries/min-of-nullables.kz](../corpus/queries/min-of-nullables.kz)
```kurz
List<int?> xs = [1, null]
// a null result would not say whether there was no row
print(from x in xs min x)
```

Case: [queries/first-of-nullables.kz](../corpus/queries/first-of-nullables.kz)
```kurz
List<int?> xs = [null, 1]
// a null result would not say whether there was no row or its value was null
print(from x in xs first)
```

### Q9 (decided, §12) `delete` and `update`

`from s in sessions where s.Ends < now delete` takes the rows it finds out of the list, and `from i in items
where i.Price > 100m update i with { Price = i.Price * 0.9m }` puts the value after the word in the place of
each; both give the number of the rows, an `int` (§12, issue K1173),
which a program may drop. The list is one variable or one field that the code around the
query may change, `mut` as an assignment needs it (M5), else it is `mut-required`; a field of the instance
and of an actor's state is changed in its place, and so is a list of a nullable type where a check shows it
not to be `null` (N2) *(assumed)*.

Every condition and every new value is worked out before the first change, so that a crash or an error case
in one leaves the list as it was. The list the query made of the rows it read then takes the place of the
old one, and what a function called in a clause did to the old one is lost with it *(assumed)*.

Before the two words stand `where`, `let`, `take` and `skip` alone. After a second `from`, a `join`, a
`group by`, a `select` or a `distinct` a row is no longer one row of the list, after an `order by` the rows
have another order than the list, and a source that is no list, a range, a map or a view, has no rows to
change: each is `syntax`, but for a map read under one name, whose `delete` is `type-mismatch` *(assumed: the
build's reading)*. A table of a store has rows to change (Q15). The value of an `update` goes into the row's place as an assignment puts one there, with
the conversions of one (T7), and a value that no assignment takes is the error it is there, `type-mismatch`
or `narrowing-conversion`.

Case: [queries/delete.kz](../corpus/queries/delete.kz)
```kurz
mut xs = [1, 2, 3, 4, 5, 6]

// `delete` takes the rows that are left out of the list and gives their number
print(from x in xs where x % 2 == 0 take 2 delete)
print(xs)

// the number may be dropped
from x in xs where x > 4 delete
print(xs)
```

Case: [queries/update.kz](../corpus/queries/update.kz)
```kurz
data Item(string Name, int Price)

class Shop(mut List<int> Prices) {
    pub int Double() => from p in Prices update p * 2
}

mut items = [Item("pen", 2), Item("ink", 9)]

// `update` puts the value after it in the row's place and gives the number of rows it changed
print(from i in items where i.Price > 5 update i with { Price = i.Price - 1 })
print(items)

// a method changes a `mut` field of its instance so, as it changes it by an assignment
shop = Shop([2, 5])
print(shop.Double())
print(shop.Prices)
```

Case: [queries/update-error.kz](../corpus/queries/update-error.kz)
```kurz
data Odd(int Value)

int | Odd Half(int x) {
    if x % 2 != 0 {
        return Odd(x)
    }
    return x / 2
}

void | Odd HalveAll(mut List<int> items) {
    from x in items update Half(x)
}

mut xs = [2, 4, 5, 8]

// every new value is worked out before the first change, so an error case of one leaves the list as it was
HalveAll(mut xs) else {
    Odd o => print("odd {o.Value}")
}
print(xs)
```

Case: [queries/delete-nullable.kz](../corpus/queries/delete-nullable.kz)
```kurz
mut List<int>? xs = [1, 2, 3]

// a list that a check shows not to be null is changed as every other
if xs != null {
    print(from x in xs where x > 2 delete)
    print(from x in xs update x * 10)
    print(xs)
}
```

Case: [queries/update-type.kz](../corpus/queries/update-type.kz)
```kurz
mut xs = [1, 2]
// `update` puts the value in the row's place, so it has the row's type
from x in xs update "{x}"
print(xs)
```

Case: [queries/delete-not-mut.kz](../corpus/queries/delete-not-mut.kz)
```kurz
xs = [1, 2]
// `delete` changes the list, so its variable is `mut`
from x in xs where x > 1 delete
print(xs)
```

Case: [queries/delete-range.kz](../corpus/queries/delete-range.kz)
```kurz
// `delete` and `update` change the rows of one list that is a variable or a field, and a range is none
from i in 1..3 delete
```

Case: [queries/delete-view.kz](../corpus/queries/delete-view.kz)
```kurz
mut xs = [1, 2]
// a parallel view has no rows to change: `delete` stands in a query over the list itself
from x in xs.Parallel() where x > 1 delete
print(xs)
```

Case: [queries/update-join.kz](../corpus/queries/update-join.kz)
```kurz
mut xs = [1, 2]
// after a `join` a row is no longer one row of the list
from x in xs join y in [1] on x == y update y + 1
print(xs)
```

Case: [queries/delete-group.kz](../corpus/queries/delete-group.kz)
```kurz
mut xs = [1, 2]
// a group is many rows of the list and none of them
from x in xs group by x delete
print(xs)
```

Case: [queries/actor-field.kz](../corpus/queries/actor-field.kz)
```kurz
// an actor's method reads and changes a list of its state by queries as by every other statement
actor Desk(mut List<int> Jobs) {
    pub int Done(int id) => from j in Jobs where j == id delete

    pub List<int> Open() => from j in Jobs order by j

    pub int Count() => from j in Jobs count
}

desk = spawn Desk([9, 2, 4])
print(desk.Done(2))
print(desk.Open())
print(desk.Count())
```

### Q10 (decided, §12) A query over a table

A table of a store is a source of a query, `from u in shop.Users where u.Age < 30 select u.Name`, and every clause means what it means over a list (§12). A table is a value of the type that a package marks for it, a `data` type of a key and a row with one
field with `[Queried]` *(assumed, §12)*; another type of a package, such as the `Journal<T>` of `kurzdb`, is read by its own calls, and a query over it is `type-mismatch`. Where the query gives no whole row, a field that no clause names is not read
*(assumed, §12)*.

Outside of a block of the store the query runs in an actor of the store, on what the store held when it began, whatever other blocks change meanwhile, and in a block on the state of that block, and one that writes runs again
where another one changed what its queries read (§12, issue K1173). Every clause of it is `pure`, `not-pure` else (F19), and what a clause takes from the code around the
query is copied. A `pure` function asks the tables that it was handed, and a query over another one is `not-pure` *(assumed, §12)*.

A `for` loop over the query in a block runs its body for each row and makes no list of them (§12), so that a loop that ends early reads no row more. It goes over
the rows as they were when it began, whatever its body does to them, and a condition keeps the value that a variable had then. Outside of a block the rows come from an
actor of the store as a list, and the loop goes over that one *(assumed, §12)*.

A query reads one state of one store: all its tables, those of a query inside a clause among them, are fields of one value, `shop.Users` and `shop.Orders`,
`two-stores` else *(assumed, §12)*.

A read of the store can fail, so that the query has the outcome `StoreFailed` beside its value, as `Get` has; one that changes rows has more (Q15). It goes where that of a call goes, on to
the caller that lists it (O3, O9), into a value of a type that lists it, or to an `else` behind the query, which stands in parentheses there,
`(from u in shop.Users where u.Id == 3 first) else { StoreFailed => null }`, whose arms may leave the code around it by `return` or `continue` (O5) *(assumed, §12)*.
The block of a store lists `StoreFailed` itself, so that a query in it needs no `else`. An `else` behind a query over a list, which has no
outcome, is `syntax`.

Case: [queries/table-two-stores.kz](../corpus/queries/table-two-stores.kz)
```kurz
data KeyAttribute : Attribute
data IndexAttribute : Attribute
data StoreFailed
data Waits
data Ways

// what a query calls of the package of a store: these cursors have no rows
class Cursor<K, V> {
    pub bool Move() => false
    pub V Row() {
        throw "no row"
    }
    pub F Field<F>(int n) {
        throw "no row"
    }
    pub bool Is<F>(int n, F value) => false
}

class IndexCursor<K, V, P> {
    pub bool Move() => false
    pub P Value() {
        throw "no row"
    }
    pub F Field<F>(int n) {
        throw "no row"
    }
    pub bool Is<F>(int n, F value) => false
}

class Inside {
    pub pure Cursor<K, V> | StoreFailed RowsFrom<K, V>(string table, Ways ways, K? from, bool after, K? to, bool itself, bool back) {
        return Cursor<K, V>()
    }

    pub pure IndexCursor<K, V, P> | StoreFailed RowsFromBy<K, V, P, Q>(string table, string field, Ways ways, Q? from, bool after, Q? to, bool itself, bool back, int nulls) {
        return IndexCursor<K, V, P>()
    }
}

actor Worker {
    pub R | Waits | StoreFailed Ask<R: Crosses>(pure (Inside, Ways) => R | StoreFailed body) => body(Inside(), Ways)
}

class Place {
    pub Inside? Here() => null
    pub Ways? Known() => null
    pub Worker Asked(int tried) => spawn Worker()
}

data Table<K, V>([Queried] Place On, string Name)

data User([Key] int Id, string Name)
data Order([Key] int Id, [Index] int Buyer)
data Shop(Table<int, User> Users, Table<int, Order> Orders)

shop = Shop(Table<int, User>(Place(), "Users"), Table<int, Order>(Place(), "Orders"))
other = Shop(Table<int, User>(Place(), "Users"), Table<int, Order>(Place(), "Orders"))

// a query reads one store at one moment, and `other` is a store of its own
print((from u in shop.Users where u.Id == 3 join o in other.Orders on o.Buyer == u.Id select o.Id) else { StoreFailed => [] })
```

Case: [queries/table.kz](../corpus/queries/table.kz)
```kurz
data KeyAttribute : Attribute
data IndexAttribute : Attribute
data StoreFailed
data Waits
data Ways

// what a query calls of the package of a store: these cursors have no rows
class Cursor<K, V> {
    pub bool Move() => false
    pub V Row() {
        throw "no row"
    }
    pub F Field<F>(int n) {
        throw "no row"
    }
    pub bool Is<F>(int n, F value) => false
}

class IndexCursor<K, V, P> {
    pub bool Move() => false
    pub P Value() {
        throw "no row"
    }
    pub F Field<F>(int n) {
        throw "no row"
    }
    pub bool Is<F>(int n, F value) => false
}

class Inside {
    pub vouch pure Cursor<K, V> | StoreFailed RowsFrom<K, V>(string table, Ways ways, K? from, bool after, K? to, bool itself, bool back) {
        print("{table} by its key{(back ? ", backwards" : "")}")
        return Cursor<K, V>()
    }

    pub vouch pure IndexCursor<K, V, P> | StoreFailed RowsFromBy<K, V, P, Q>(string table, string field, Ways ways, Q? from, bool after, Q? to, bool itself, bool back, int nulls) {
        print("{table} by {field}{(back ? ", backwards" : "")}")
        return IndexCursor<K, V, P>()
    }
}

actor Worker {
    pub R | Waits | StoreFailed Ask<R: Crosses>(pure (Inside, Ways) => R | StoreFailed body) => body(Inside(), Ways)
}

class Place {
    pub Inside? Here() => null
    pub Ways? Known() => null
    pub Worker Asked(int tried) => spawn Worker()
}

data Table<K, V>([Queried] Place On, string Name)

data User([Key] int Id, string Name, [Index] int Age)
data Shop(Table<int, User> Users)

shop = Shop(Table<int, User>(Place(), "Users"))

// the key goes before an index, and a condition that no index answers is asked of the rows
print((from u in shop.Users where u.Age == 30 && u.Id == 1 first) else { StoreFailed => null })
print((from u in shop.Users where u.Age > 30 && u.Name == "Bob" order by u.Age select u.Name) else { StoreFailed => [] })
print((from u in shop.Users max u.Age) else { StoreFailed => null })
print((from u in shop.Users.Scan() where u.Name == "Bob" count) else { StoreFailed => 0 })
```

Case: [queries/table-not-pure.kz](../corpus/queries/table-not-pure.kz)
```kurz
data KeyAttribute : Attribute
data IndexAttribute : Attribute
data StoreFailed
data Waits
data Ways

// what a query calls of the package of a store: these cursors have no rows
class Cursor<K, V> {
    pub bool Move() => false
    pub V Row() {
        throw "no row"
    }
    pub F Field<F>(int n) {
        throw "no row"
    }
    pub bool Is<F>(int n, F value) => false
}

class IndexCursor<K, V, P> {
    pub bool Move() => false
    pub P Value() {
        throw "no row"
    }
    pub F Field<F>(int n) {
        throw "no row"
    }
    pub bool Is<F>(int n, F value) => false
}

class Inside {
    pub pure Cursor<K, V> | StoreFailed RowsFrom<K, V>(string table, Ways ways, K? from, bool after, K? to, bool itself, bool back) {
        return Cursor<K, V>()
    }

    pub pure IndexCursor<K, V, P> | StoreFailed RowsFromBy<K, V, P, Q>(string table, string field, Ways ways, Q? from, bool after, Q? to, bool itself, bool back, int nulls) {
        return IndexCursor<K, V, P>()
    }
}

actor Worker {
    pub R | Waits | StoreFailed Ask<R: Crosses>(pure (Inside, Ways) => R | StoreFailed body) => body(Inside(), Ways)
}

class Place {
    pub Inside? Here() => null
    pub Ways? Known() => null
    pub Worker Asked(int tried) => spawn Worker()
}

data Table<K, V>([Queried] Place On, string Name)

data User([Key] int Id, string Name, [Index] int Age)
data Shop(Table<int, User> Users)

shop = Shop(Table<int, User>(Place(), "Users"))

bool Told(string name) {
    print(name)
    return true
}

// `Told` prints, and a clause runs in the actor of the store
print((from u in shop.Users where u.Id == 1 && Told(u.Name) count) else { StoreFailed => 0 })
```

Case: [queries/else-list.kz](../corpus/queries/else-list.kz)
```kurz
data NotFound

// a query over a list has no outcome, so there is nothing that an `else` could take
print((from x in [1, 2] where x > 1 count) else { NotFound => 0 })
```

### Q11 (decided, §12) Which index a query over a table goes by

The build picks how a query over a table finds its rows, by a fixed rule (§12): the key asked for one value, then a field with `[Unique]` asked for
one, then one with `[Index]` asked for one, then the key asked for a range, then an index asked for a range; of two at one place it is the one that
the query names first *(assumed, §12: that a range of the key goes before one of an index, and what counts between two at one place)*.

A condition asks an index where it stands in a `where` in front of `take`, `skip`, `distinct` and `group by`, behind `any`, or behind the `on` of a `join` over the
table, as a part between two `&&`, and is one of these *(assumed, §12)*:

- the field alone on one side of `==`, `<`, `<=`, `>` or `>=`, and on the other a value that names no row or one that the query has read by then. A lower end and
  an upper end of one field are one range, of two lower ends or two upper ones it takes the one that the query names first, and the other one is asked of the rows. Under `==` a value that is `null` finds the rows that have none, as over a list; the other four take none (N2). A value of a wider type of
  whole numbers asks too. Where it lies past the values of the field's type, `==` finds nothing, and an end of a range finds nothing or every row that has a value in the field, as over a list;
- a `bool` field by itself, a field beside `null` under `==` and `!=`, and `StartsWith` of a text, which is a lower end and an upper one;
- `Contains` of a list, `ids.Contains(u.Id)`, and `==` of one field on each side of `||`, `u.Age == 30 || u.Age == 40`: one look for each value, which gives a
  row once. They count as asked for one value;
- a name that a `let` gave to such a field alone, and `o.Buyer.Key`, the key that a `Ref` of the row holds;
- `!` in front of a condition whose opposite is one of these, `!(u.Age < 30)`.

Every other condition is asked of the rows that the index gives. A value and a condition that name no row are worked out once, before the first row, and so for a
table without rows too, for which a list works nothing out *(assumed, §12)*. They are worked out in the order in which they are written, and a condition among them
that does not hold ends the query, so that `i < ids.Count && u.Id == ids[i]` reads no item past the end.

Behind a condition that names no row, `city == null || u.City == city`, a condition asks its index where the first one does not hold, which the query finds out as it
runs. Where it holds and no other condition asks an index, every row is read, so that the query needs `Scan()` (Q13) *(assumed, §12)*.

A table behind another source is asked by the same rule once for each row in front of it, and a `join` whose condition names no row in front of it reads its rows
once *(assumed, §12)*.

`By` behind the table names the index where the rule picks badly, `from u in shop.Users.By(u => u.Age) where u.City == city && u.Age == 99` (§12). Its lambda gives one
field of the row that is the key or has an index, and a condition of the query asks this one; the query is `no-index` else *(assumed, §12)*. It sorts nothing: the rows come
in the order that `order by` gives, and in none without one (Q12) *(assumed, §12)*.

What `queries/table.kz` (Q10) prints shows the key, an index and its order; `QueryTableTests` holds the place of each
condition in the rule, and the tests of the package `kurzdb` the rows against the same query over a list.

Case: [queries/table.kz](../corpus/queries/table.kz)
Case: [queries/table-change.kz](../corpus/queries/table-change.kz)
```kurz
data KeyAttribute : Attribute
data IndexAttribute : Attribute
data UniqueAttribute : Attribute
data StoreFailed
data Unsure
data Waits
data Ways

// what a query calls of the package of a store: these cursors have no rows
class Cursor<K, V> {
    pub bool Move() => false
    pub V Row() {
        throw "no row"
    }
    pub F Field<F>(int n) {
        throw "no row"
    }
    pub bool Is<F>(int n, F value) => false
}

class IndexCursor<K, V, P> {
    pub bool Move() => false
    pub K Key() {
        throw "no row"
    }
    pub P Value() {
        throw "no row"
    }
    pub F Field<F>(int n) {
        throw "no row"
    }
    pub bool Is<F>(int n, F value) => false
}

// a row that goes, or another one in its place, and what became of all that a query found
data RowChange(int Key, bool Stays)
data StillUsed
data Taken
data Said(int Rows) {
    // no cursor here has a row, so this says what a package says of a row that is still named (Q15)
    pub pure int | StillUsed Deleted<V>() => Rows > 0 ? Rows : StillUsed
    pub pure int | Taken when (V.Fields.Count(f => f.Has<UniqueAttribute>()) > 0) Updated<V>() => Rows
}
data Served<R>(R Said, int? Once)

class Inside {
    pub pure RowChange Goes<K>(int key) => RowChange(key, false)
    pub pure RowChange Comes<K, V>(string table, Ways ways, int key, V row) => RowChange(key, true)

    pub vouch pure Cursor<K, V> | StoreFailed RowsFrom<K, V>(string table, Ways ways, K? from, bool after, K? to, bool itself, bool back) {
        print("{table} by its key{(back ? ", backwards" : "")}")
        return Cursor<K, V>()
    }

    pub vouch pure IndexCursor<K, V, P> | StoreFailed RowsFromBy<K, V, P, Q>(string table, string field, Ways ways, Q? from, bool after, Q? to, bool itself, bool back, int nulls) {
        print("{table} by {field}{(back ? ", backwards" : "")}")
        return IndexCursor<K, V, P>()
    }
}

actor Worker {
    pub R | Waits | StoreFailed Ask<R: Crosses>(pure (Inside, Ways) => R | StoreFailed body) => body(Inside(), Ways)

    pub Served<Said> | Waits | StoreFailed | Unsure Change(string table, pure (Inside, Ways) => List<RowChange> | StoreFailed finds, bool wait) {
        them = finds(Inside(), Ways)
        print("{them.Count} rows of {table} change")
        return Served<Said>(Said(them.Count), null)
    }
}

class Place {
    pub Inside? Here() => null
    pub Ways? Known() => null
    pub Worker Asked(int tried) => spawn Worker()

    // in a block, which this store has none of, and whether the disk has what an answer stands on
    pub Said | StoreFailed Change(string table, List<RowChange> them) => Said(them.Count)
    pub bool | Unsure Lasts(int? once) => true
}

data Table<K, V>([Queried] Place On, string Name)

data User([Key] int Id, string Name, [Index] int Age)
data Shop(Table<int, User> Users)

shop = Shop(Table<int, User>(Place(), "Users"))

// a row goes, or every row that the query finds does; this store says that another row names one of them
match Left(shop, 90) {
    int n => print(n)
    StillUsed => print("still used")
    else => print("failed")
}

int | StillUsed | StoreFailed | Unsure Left(Shop from, int age) => from u in from.Users where u.Age > age delete

// no field has `[Unique]`, so that no `Taken` has to be handled
print((from u in shop.Users where u.Id < 10 update u with { Name = "{u.Name}!", Age = u.Age + 1 }) else {
    StoreFailed => -1
    Unsure => -2
})
```
Case: [queries/table-by.kz](../corpus/queries/table-by.kz)
```kurz
data KeyAttribute : Attribute
data IndexAttribute : Attribute
data StoreFailed
data Waits
data Ways

// what a query calls of the package of a store: these cursors have no rows
class Cursor<K, V> {
    pub bool Move() => false
    pub V Row() {
        throw "no row"
    }
    pub F Field<F>(int n) {
        throw "no row"
    }
    pub bool Is<F>(int n, F value) => false
}

class IndexCursor<K, V, P> {
    pub bool Move() => false
    pub P Value() {
        throw "no row"
    }
    pub F Field<F>(int n) {
        throw "no row"
    }
    pub bool Is<F>(int n, F value) => false
}

class Inside {
    pub pure Cursor<K, V> | StoreFailed RowsFrom<K, V>(string table, Ways ways, K? from, bool after, K? to, bool itself, bool back) {
        return Cursor<K, V>()
    }

    pub pure IndexCursor<K, V, P> | StoreFailed RowsFromBy<K, V, P, Q>(string table, string field, Ways ways, Q? from, bool after, Q? to, bool itself, bool back, int nulls) {
        return IndexCursor<K, V, P>()
    }
}

actor Worker {
    pub R | Waits | StoreFailed Ask<R: Crosses>(pure (Inside, Ways) => R | StoreFailed body) => body(Inside(), Ways)
}

class Place {
    pub Inside? Here() => null
    pub Ways? Known() => null
    pub Worker Asked(int tried) => spawn Worker()
}

data Table<K, V>([Queried] Place On, string Name)

data User([Key] int Id, string Name, [Index] int Age)
data Shop(Table<int, User> Users)

shop = Shop(Table<int, User>(Place(), "Users"))

// `By` names the key, and the one condition asks the index of `Age`
print((from u in shop.Users.By(u => u.Id) where u.Age == 30 select u.Name) else { StoreFailed => [] })
```

### Q12 (assumed, §12) The order that an index has

An `order by` a field sorts nothing where the query goes by the index of that field, or where no condition goes by one and the field has an index, and a `take 10`
behind it reads ten rows. An index that is asked for several values gives no such order, and the rows are sorted. Rows of one value stand in the order of their keys in an index, so `order by u.Age, u.Id` is such an order too, and for `descending` on all of its keys the index is read backwards. `min` and `max` of such a field read one row
where no condition is asked of the rows. Every other order is made in memory. A query over a table with no `order by` promises no order, and neither does one for the rows that its keys do not tell apart (§12).

Case: [queries/table.kz](../corpus/queries/table.kz)

### Q13 (decided, §12) `Scan()`

A query that would read every row of a table is `no-index` at the condition that no index answers (§12), and its text names the mark that the field lacks; in a query without a condition it stands at the
query. `Scan()` behind the table lets it: `from u in shop.Users.Scan() where u.Name == "Bob"`. A query that ends early, by `take`, `first` or `any`, or by `min` or `max` of a field that has an index, needs
none where no condition in front of that word drops rows and no order is made in memory, since it reads a few rows *(assumed, §12)*. An index that a condition goes by is used behind `Scan()` all the same
*(assumed, §12)*.

A `join` that no index answers reads the whole table behind it, once, and needs `Scan()` there *(assumed, §12)*.

Case: [queries/table.kz](../corpus/queries/table.kz)
Case: [queries/table-no-index.kz](../corpus/queries/table-no-index.kz)
```kurz
data KeyAttribute : Attribute
data IndexAttribute : Attribute
data StoreFailed
data Waits
data Ways

// what a query calls of the package of a store: these cursors have no rows
class Cursor<K, V> {
    pub bool Move() => false
    pub V Row() {
        throw "no row"
    }
    pub F Field<F>(int n) {
        throw "no row"
    }
    pub bool Is<F>(int n, F value) => false
}

class IndexCursor<K, V, P> {
    pub bool Move() => false
    pub P Value() {
        throw "no row"
    }
    pub F Field<F>(int n) {
        throw "no row"
    }
    pub bool Is<F>(int n, F value) => false
}

class Inside {
    pub pure Cursor<K, V> | StoreFailed RowsFrom<K, V>(string table, Ways ways, K? from, bool after, K? to, bool itself, bool back) {
        return Cursor<K, V>()
    }

    pub pure IndexCursor<K, V, P> | StoreFailed RowsFromBy<K, V, P, Q>(string table, string field, Ways ways, Q? from, bool after, Q? to, bool itself, bool back, int nulls) {
        return IndexCursor<K, V, P>()
    }
}

actor Worker {
    pub R | Waits | StoreFailed Ask<R: Crosses>(pure (Inside, Ways) => R | StoreFailed body) => body(Inside(), Ways)
}

class Place {
    pub Inside? Here() => null
    pub Ways? Known() => null
    pub Worker Asked(int tried) => spawn Worker()
}

data Table<K, V>([Queried] Place On, string Name)

data User([Key] int Id, string Name, [Index] int Age)
data Shop(Table<int, User> Users)

shop = Shop(Table<int, User>(Place(), "Users"))

// `Name` has no `[Index]`, so the query would read every row
print((from u in shop.Users where u.Name == "Bob" select u.Age) else { StoreFailed => [] })
```

### Q14 (assumed, §12) The row that a `Ref` names

In a query over a table a field or a method behind a `Ref`, `o.Buyer.Name`, is that of the row that the `Ref` names, `o.Buyer.Key` the key that the row itself holds. A `Ref`
that can be `null` takes `?.`, `p.Boss?.Name`, or a condition in front that says that it is there. The query looks the row up for each row that it has
found, but for the same one twice in a row. A condition on a field of that row asks no index (Q11), so that a query with no other one needs `Scan()` (Q13): one that starts at the
table of that row and has a `join` on the `Ref` asks the index of both.

`QueryTableTests` holds that such a field asks no index, and the tests of the package `kurzdb` hold the rows against the same query over lists.

Case: [queries/table-null-key.kz](../corpus/queries/table-null-key.kz)
```kurz
data KeyAttribute : Attribute
data IndexAttribute : Attribute
data StoreFailed
data Waits
data Ways
data Ref<V>(int Key)
data User([Key] int Id, Ref<User>? Boss)
data Shop(Table<int, User> Users)

// 1 for the first field of a row, and `null` for the other one
F FieldOf<F>(int n) => SameBuild.Read<F>(n == 0 ? SameBuild.Write(1) : SameBuild.Write<Ref<User>?>(null)) else {
    OtherBuild => throw "no field"
    Invalid => throw "no value of a field"
}

// what a query calls of the package of a store: this cursor has one row
class Cursor {
    mut int moved = 0
    pub bool Move() {
        moved = moved + 1
        return moved == 1
    }
    pub User Row() => User(1, null)
    pub F Field<F>(int n) => FieldOf<F>(n)
    pub bool Is<F>(int n, F value) => false
}

class IndexCursor<K, V, P> {
    pub bool Move() => false
}

class Inside {
    pub vouch pure Cursor | StoreFailed RowsFrom<K, V>(string table, Ways ways, K? from, bool after, K? to, bool itself, bool back) => Cursor()
    pub vouch pure IndexCursor<K, V, P> | StoreFailed RowsFromBy<K, V, P, Q>(string table, string field, Ways ways, Q? from, bool after, Q? to, bool itself, bool back, int nulls) => IndexCursor<K, V, P>()
}

actor Worker {
    pub R | Waits | StoreFailed Ask<R: Crosses>(pure (Inside, Ways) => R | StoreFailed body) => body(Inside(), Ways)
}

class Place {
    pub Inside? Here() => null
    pub Ways? Known() => null
    pub Worker Asked(int tried) => spawn Worker()
}

data Table<K, V>([Queried] Place On, string Name)

shop = Shop(Table<int, User>(Place(), "Users"))

print((from u in shop.Users.Scan() join b in shop.Users on b.Id == u.Id select "{u.Id} {b.Id}") else { StoreFailed => [] })
// the row names none, and `null` is the key of no row
print((from u in shop.Users.Scan() join b in shop.Users on b.Id == u.Boss?.Key select "{u.Id} {b.Id}") else { StoreFailed => [] })
print((from u in shop.Users.Scan() join b? in shop.Users on b.Id == u.Boss?.Key select "{u.Id} {b?.Id}") else { StoreFailed => [] })
```

### Q15 (assumed, §12) `delete` and `update` of the rows of a table

`from s in shop.Sessions where s.Ends < now delete` takes the rows that it finds out of the table, and `from u in shop.Users where u.Age > 30 update u with { Age = u.Age + 1 }`
puts the value after the word in the place of each. Both give the number of the rows, which a program may drop, and stand behind the clauses that they stand behind over a
list (Q9). Which index finds the rows is that of any other query (Q11), and a statement that reads every row needs `Scan()` (Q13).

The query finds all rows and works out all new ones first, and changes them then, so that no row is found again where its change puts it, and no new one is made of
another new one. The rows are changed together: all of them, or none. Beside
their number the statement has the outcomes that a call for one of the rows has, each where it is possible. A `delete` has `StillUsed`, where a `Ref` of a
row that stays names a row to delete. An `update` has, where the marks and the types of the row's fields let it be, `Taken` where two rows would have one value in a field with `[Unique]`, and `NoSuchRow` where a `Ref` names a row that is not there.
Then no row is changed. What counts is how the rows stand after the whole statement, so that rows that name each other go together, and two rows may exchange a value.

In a block the statement changes the state of that block. Outside of one it is a block of its own, whose answer comes once the disk has the change. In both it lists the
outcomes `StoreFailed` and `Unsure`, as a call that changes a row does; all of them go where those of a call go (Q10).

No row gets another key: `update u with { Id = 4 }` is `update-key` where `Id` is the key, and the program crashes where a function gives a row with another key.

Case: [queries/table-change.kz](../corpus/queries/table-change.kz)

Case: [queries/table-update-key.kz](../corpus/queries/table-update-key.kz)
```kurz
data KeyAttribute : Attribute
data IndexAttribute : Attribute
data StoreFailed
data Unsure
data Waits
data Ways

// what a query calls of the package of a store: these cursors have no rows
class Cursor<K, V> {
    pub bool Move() => false
    pub V Row() {
        throw "no row"
    }
    pub F Field<F>(int n) {
        throw "no row"
    }
    pub bool Is<F>(int n, F value) => false
}

class IndexCursor<K, V, P> {
    pub bool Move() => false
    pub P Value() {
        throw "no row"
    }
    pub F Field<F>(int n) {
        throw "no row"
    }
    pub bool Is<F>(int n, F value) => false
}

data RowChange(int Key, bool Stays)
data Said(int Rows) {
    pub pure int Deleted<V>() => Rows
    pub pure int Updated<V>() => Rows
}
data Served<R>(R Said, int? Once)

class Inside {
    pub pure RowChange Goes<K>(int key) => RowChange(key, false)
    pub pure RowChange Comes<K, V>(string table, Ways ways, int key, V row) => RowChange(key, true)

    pub pure Cursor<K, V> | StoreFailed RowsFrom<K, V>(string table, Ways ways, K? from, bool after, K? to, bool itself, bool back) {
        return Cursor<K, V>()
    }

    pub pure IndexCursor<K, V, P> | StoreFailed RowsFromBy<K, V, P, Q>(string table, string field, Ways ways, Q? from, bool after, Q? to, bool itself, bool back, int nulls) {
        return IndexCursor<K, V, P>()
    }
}

actor Worker {
    pub R | Waits | StoreFailed Ask<R: Crosses>(pure (Inside, Ways) => R | StoreFailed body) => body(Inside(), Ways)

    pub Served<Said> | Waits | StoreFailed | Unsure Change(string table, pure (Inside, Ways) => List<RowChange> | StoreFailed finds, bool wait) {
        return Served<Said>(Said(finds(Inside(), Ways).Count), null)
    }
}

class Place {
    pub Inside? Here() => null
    pub Ways? Known() => null
    pub Worker Asked(int tried) => spawn Worker()
    pub Said | StoreFailed Change(string table, List<RowChange> them) => Said(them.Count)
    pub bool | Unsure Lasts(int? once) => true
}

data Table<K, V>([Queried] Place On, string Name)

data User([Key] int Id, string Name, [Index] int Age)
data Shop(Table<int, User> Users)

shop = Shop(Table<int, User>(Place(), "Users"))

// a row keeps its key: another one is another row
print((from u in shop.Users where u.Id == 3 update u with { Id = 4, Age = 30 }) else {
    else => -1
})
```

### Q16 (decided, §12) The lint `unused-index`

A field with `[Index]` of a row of a table is the lint `unused-index` where no query of the program goes by that index: a warning at the field's line, which builds the
program, since each write of a row keeps the index up for nobody (§12, a mark on the field, and the compiler says which mark no query uses). A query goes by the index that
Q11 picks for it, one by several as it runs, and by no other that would fit. A field with `[Unique]` and a `Ref` hold the rows to something and are none; a program with an
error has no such warning *(assumed, §12: the id and these limits)*. `allow unused-index` before the `data` type silences it for the fields of that type, the one mark that
stands before a declaration (E5) *(assumed, §12)*.

No case: a warning changes neither what a program prints nor whether it compiles, and a corpus header cannot expect one (V12).
