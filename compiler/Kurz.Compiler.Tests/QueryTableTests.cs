using System.Reflection;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary> Q10 to Q13 (the rest assumed): what a query asks a table of a store for. The table here is no store: it has no rows and prints
/// how it is asked, so that a row of a test is a query and the way the build gave it. That the rows come out right stands in the tests of
/// the package, against the same query over a list.
/// </summary>
public sealed class QueryTableTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    // the calls of a package that the compiler writes (Q10), and a table by them; `shop` is outside of a block and `block` in one
    private const string Table = """
        data KeyAttribute : Attribute
        data UniqueAttribute : Attribute
        data IndexAttribute : Attribute

        data StoreFailed(string Why)
        data Waits
        data TableWays(int Version)

        // the key of a row, which a store has an index of wherever it stands
        data Ref<V>(int Key)

        class AnyCursor<K, V> {
            pub bool Move() => false
            pub V Row() {
                throw "no row"
            }
            pub F Field<F>(int n) {
                throw "no row"
            }
            pub bool Is<F>(int n, F value) => false
        }

        // a row that goes, or another one in its place, and what became of all that a query found
        data RowChange(string Key, bool Stays)
        data StillUsed(string Field)
        data Taken(string Field)
        data Unsure
        data Said(int Rows, string? Against) {
            pub vouch pure int | StillUsed Deleted<V>() {
                field = Against
                if field != null {
                    return StillUsed(field)
                }
                return Rows
            }
            pub vouch pure int | Taken when (V.Fields.Count(f => f.Has<UniqueAttribute>()) > 0) Updated<V>() => Rows
        }
        data Served<R>(R Said, int? Once)

        // the rows that a `Ref` names, one by one
        class NamedRows<K, V> {
            pub V Row(K key) {
                throw "no row"
            }
            pub F Field<F>(K key, int n) {
                throw "no row"
            }
        }

        class Cursor<K, V> {
            pub AnyCursor<K, V> Any() => AnyCursor<K, V>()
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
            pub AnyCursor<K, V> Any() => AnyCursor<K, V>()
            pub bool Move() => false
            pub V Row() {
                throw "no row"
            }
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

        string InText<T>(T value) {
            match T.Kind {
                TypeKind.Enum => return ""
                else => return "{value}"
            }
        }

        string Between<T>(T? from, bool after, T? to, bool itself, bool back) {
            mut said = ""
            if from != null {
                said = "{(after ? " after " : " from ")}{InText(from)}"
            }
            if to != null {
                said = "{said}{(itself ? " to " : " before ")}{InText(to)}"
            }
            return "{said}{(back ? " backwards" : "")}"
        }

        class Inside {
            pub vouch pure Cursor<K, V> | StoreFailed RowsFrom<K, V>(string table, TableWays ways, K? from, bool after, K? to, bool itself, bool back) {
                print("asked {table}{Between(from, after, to, itself, back)}")
                return Cursor<K, V>()
            }

            pub vouch pure IndexCursor<K, V, P> | StoreFailed RowsFromBy<K, V, P, Q>(string table, string field, TableWays ways, Q? from, bool after, Q? to, bool itself, bool back, int nulls) {
                print("asked {table} by {field}{Between(from, after, to, itself, back)}{(nulls == 1 ? " null" : "")}")
                return IndexCursor<K, V, P>()
            }

            pub vouch pure NamedRows<K, V> | StoreFailed Named<K, V>(string table, TableWays ways) {
                print("asked {table} by reference")
                return NamedRows<K, V>()
            }

            pub pure RowChange Goes<K>(K key) => RowChange(InText(key), false)
            pub pure RowChange Comes<K, V>(string table, TableWays ways, K key, V row) => RowChange(InText(key), true)
            pub pure string? EndOf(string start) => "{start}+"
            pub pure Ref<V>? RefOf<V>(int? key) => key == null ? null : Ref<V>(key)
        }

        actor Worker {
            pub R | Waits | StoreFailed Ask<R: Crosses>(pure (Inside, TableWays) => R | StoreFailed body) => body(Inside(), TableWays(1))
            pub Served<Said> | Waits | StoreFailed | Unsure Change(string table, pure (Inside, TableWays) => List<RowChange> | StoreFailed finds, bool wait) {
                them = finds(Inside(), TableWays(1))
                print("changed {table}, wait {wait}")
                return Served<Said>(Said(them.Count, null), 1)
            }
        }

        class Place(Inside? Block) {
            pub Inside? Here() => Block
            pub TableWays? Known() => Block == null ? null : TableWays(1)
            pub Worker Asked(int tried) => spawn Worker()
            pub Said | StoreFailed Change(string table, List<RowChange> them) {
                print("changed {table} in the block")
                return Said(them.Count, "Buyer")
            }
            pub bool | Unsure Lasts(int? once) {
                print("lasts")
                return once != null
            }
        }

        data Table<K, V>([Queried] Place On, string Name)

        data User([Key] int Id, [Unique] string Email, [Index] int Age, [Index] string? City, [Index] bool Active, string Name) {
            pub string Called() => Name
        }
        data Order([Key] int Id, Ref<User> Buyer, [Index] int Day, string Code, Ref<User>? Giver)
        data Shop(Table<int, User> Users, Table<int, Order> Orders)

        bool Adult(User u) => u.Age > 17

        shop = Shop(Table<int, User>(Place(null), "Users"), Table<int, Order>(Place(null), "Orders"))

        """;

    private const string Block = "block = Shop(Table<int, User>(Place(Inside()), \"Users\"), Table<int, Order>(Place(Inside()), \"Orders\"))\n";

    private static readonly int Before = Table.ReplaceLineEndings("\n").Count(c => c == '\n');

    // a query, and how it asks the table, one asking behind the other
    private static readonly (string Query, string Asked)[] Ways =
    [
        // Q11: the key for one value, a unique field for one, an index for one, the key for a range, an index for a range; of two the first
        ("from u in shop.Users where u.Age == 1 && u.Email == \"a\" && u.Id == 3", "Users from 3 to 3"),
        ("from u in shop.Users where u.Age == 1 && u.Email == \"a\" && u.Id > 3", "Users by Email from a to a"),
        ("from u in shop.Users where u.Id > 3 && u.Age == 1", "Users by Age from 1 to 1"),
        ("from u in shop.Users where u.Age > 1 where u.Id > 3", "Users after 3"),
        ("from u in shop.Users where u.City != null && u.City > \"a\" && u.Age > 1", "Users by City after a"),
        ("from u in shop.Users where u.Age == 1 && u.City == \"a\"", "Users by Age from 1 to 1"),

        // what a condition asks by
        ("from u in shop.Users where u.Age >= 1 && u.Age <= 9", "Users by Age from 1 to 9"),
        ("from u in shop.Users where u.Age < 9 && u.Name == \"b\" where 1 < u.Age", "Users by Age after 1 before 9"),
        ("from u in shop.Users where !(u.Age < 9)", "Users by Age from 9"),
        ("from u in shop.Users where !(u.Age != 9)", "Users by Age from 9 to 9"),
        ("from u in shop.Users where u.Age == low + 1", "Users by Age from 4 to 4"),
        ("from u in shop.Users let most = low * 2 where u.Age < most", "Users by Age before 6"),
        ("from u in shop.Users let a = u.Age where a == 3 count", "Users by Age from 3 to 3"), // the way answers all that reads `a`, whose name is read all the same (V5)
        ("from u in shop.Users let a = u.Age let b = a order by b take 3 select u.Id", "Users by Age"),
        ("from u in shop.Users let a = u.Age where a == 3 join o in shop.Orders on o.Id == a select o.Day", "Users by Age from 3 to 3"),
        ("from u in shop.Users where u.Active", "Users by Active from true to true"),
        ("from u in shop.Users where !u.Active", "Users by Active from false to false"),
        ("from u in shop.Users where u.City == null", "Users by City null"),
        ("from u in shop.Users where u.City == town", "Users by City null"),
        ("from u in shop.Users where u.City != null", "Users by City"),
        ("from u in shop.Users any u.Email == \"a\"", "Users by Email from a to a"),
        ("from u in shop.Users where u.Email.StartsWith(\"ab\")", "Users by Email from ab before ab+"),
        ("from u in shop.Users where u.Email >= \"a\" && u.Email.StartsWith(\"m\")", "Users by Email from a before m+"),
        ("from u in shop.Users where u.Email.StartsWith(\"m\") && u.Email < \"z\"", "Users by Email from m before m+"),
        ("from u in shop.Users where u.Email < \"mz\" && u.Email.StartsWith(\"m\")", "Users by Email from m before mz"),

        // Q11: one look for each of several values, and one alone for the same value twice
        ("from u in shop.Users where u.Age == 4 || 9 == u.Age", "Users by Age from 4 to 4; Users by Age from 9 to 9"),
        ("from u in shop.Users where u.Id == low || u.Id == 3", "Users from 3 to 3"),
        ("from u in shop.Users where [7, 8, 7].Contains(u.Id)", "Users from 7 to 7; Users from 8 to 8"),
        ("from u in shop.Users where (u.Age == 4 || u.Age == 9) && u.Id > 3", "Users by Age from 4 to 4; Users by Age from 9 to 9"),
        ("from u in shop.Users where (u.Age == 4 || u.Age == 9) && u.Id == 3", "Users from 3 to 3"),

        // Q11: a number of a wider type, inside of the field's and outside
        ("from u in shop.Users where u.Age == long(low)", "Users by Age from 3 to 3"),
        ("from u in shop.Users where u.Age < 5000000000L && u.Age > long(low)", "Users by Age after 3"),
        ("from u in shop.Users where [7L, 5000000000L].Contains(u.Id)", "Users from 7 to 7"),
        ("from u in shop.Users where [5, 3].Contains(u.Age) last", "Users by Age from 5 to 5; Users by Age from 3 to 3"), // in no one order, so all are read

        // Q11: a condition that a value from outside switches off
        ("from u in shop.Users.Scan() where town == null || u.City == town", "Users"),
        ("from u in shop.Users.Scan() where low < 3 || u.City == town", "Users by City null"),
        ("from u in shop.Users where low < 3 || u.City == town where u.Age > 4", "Users by City null"),
        ("from u in shop.Users where low == 3 || u.City == town where u.Age > 4", "Users by Age after 4"),

        // Q11: the index that the query names
        ("from u in shop.Users.By(u => u.Age) where u.City == \"a\" && u.Age > 4", "Users by Age after 4"),
        ("from u in shop.Users.By(x => x.Id) where u.Email == \"a\" && u.Id > 4", "Users after 4"),
        ("from u in shop.Users.By(u => u.City).Scan() where low == 3 || u.City == town where u.Age == 4", "Users"),
        ("from i in [3] join o in shop.Orders.By(o => o.Day) on o.Buyer.Key == i where o.Day == 5 select i", "Orders by Day from 5 to 5"),

        // Q11: a `Ref`, by itself and by its key
        ("from o in shop.Orders where o.Buyer.Key == 3", "Orders by Buyer from Ref { Key = 3 } to Ref { Key = 3 }"),
        ("from o in shop.Orders where o.Buyer == Ref<User>(low)", "Orders by Buyer from Ref { Key = 3 } to Ref { Key = 3 }"),
        ("from o in shop.Orders order by o.Buyer.Key take 3", "Orders by Buyer"),
        ("from o in shop.Orders let k = o.Buyer.Key where k == 3", "Orders by Buyer from Ref { Key = 3 } to Ref { Key = 3 }"),
        ("from o in shop.Orders where o.Giver?.Key == 3", "Orders by Giver from Ref { Key = 3 } to Ref { Key = 3 }"),
        ("from o in shop.Orders where o.Giver?.Key == null", "Orders by Giver null"),
        ("from i in [3] join o in shop.Orders on o.Giver?.Key == i select i", "Orders by Giver from Ref { Key = 3 } to Ref { Key = 3 }"),

        // Q14, L6: the hole of a string reads a row that a `Ref` names, what a group counts, and a query of its own
        ("from o in shop.Orders.Scan() select \"{o.Buyer.Name} {o.Giver?.Name ?? \"nobody\"}\"", "Users by reference; Orders"),
        ("from o in shop.Orders.Scan() select \"{(o.Id > 3 ? \"{o.Buyer.Name}\" : \"\")}\"", "Users by reference; Orders"),
        ("from o in shop.Orders.Scan() group by o.Buyer order by sum o.Day, Buyer.Key select \"{Buyer.Name} {sum o.Day}\"", "Users by reference; Orders"),
        ("from o in shop.Orders.Scan() order by o.Id select \"{o.Buyer.Called()} {o.Giver?.Called() ?? \"nobody\"}\"", "Users by reference; Orders"),
        ("from i in [3, 4] join o in shop.Orders on o.Id == i select \"{i} {(from u in shop.Users where u.Id == o.Buyer.Key count)}\"", "Orders from 3 to 3; Orders from 4 to 4"),

        // Q11: a table behind another source: one look for each row of that one, or all of its rows once
        ("from i in [3, 4] join u in shop.Users on u.Id == i select i", "Users from 3 to 3; Users from 4 to 4"),
        ("from i in [3, 4] join u? in shop.Users on u.Age == i select i", "Users by Age from 3 to 3; Users by Age from 4 to 4"),
        ("from i in [3, 4] from u in shop.Users where u.Age > i select i", "Users by Age after 3; Users by Age after 4"),
        ("from i in [3, 4] join o in shop.Orders on o.Buyer.Key == i select i", "Orders by Buyer from Ref { Key = 3 } to Ref { Key = 3 }; Orders by Buyer from Ref { Key = 4 } to Ref { Key = 4 }"),
        ("from i in [3, 4] join u in shop.Users.Scan() on u.Name == \"n{i}\" select i", "Users"),
        ("from i in [3, 4] join o in shop.Orders on o.Code == \"n{i}\" where o.Day == 5 select i", "Orders by Day from 5 to 5"),
        ("from u in shop.Users where u.Age == 4 join o in shop.Orders on o.Buyer.Key == u.Id select o.Code", "Users by Age from 4 to 4"),

        // Q12: an order that an index has, and the ends of one
        ("from u in shop.Users order by u.Age take 3", "Users by Age"),
        ("from u in shop.Users order by u.Age descending, u.Id descending take 3", "Users by Age backwards"),
        ("from u in shop.Users where u.Age > 3 order by u.Age descending take 3", "Users by Age after 3 backwards"),
        ("from u in shop.Users order by u.Id last", "Users backwards"),
        ("from u in shop.Users.Scan() where low == 4 || u.Age == 3 last", "Users by Age from 3 to 3 backwards"),
        ("from u in shop.Users.Scan() where low == 3 || u.Age == 3 last", "Users backwards"),
        ("from u in shop.Users min u.Age", "Users by Age"),
        ("from u in shop.Users max u.Age", "Users by Age backwards"),
        ("from u in shop.Users where u.Age < 9 max u.Age", "Users by Age before 9 backwards"),

        // Q13: every row, and an index all the same
        ("from u in shop.Users.Scan() where u.Name == \"a\"", "Users"),
        ("from u in shop.Users.Scan() where Adult(u)", "Users"),
        ("from u in shop.Users.Scan() where u.Age == 1", "Users by Age from 1 to 1"),
        ("from u in shop.Users take 3", "Users"),
        ("from u in shop.Users first", "Users"),
        ("from u in shop.Users any", "Users"),

        // Q10: in a block the same, with no actor asked
        ("from u in block.Users where u.Age == 1 select u.Name", "Users by Age from 1 to 1"),
        ("from u in block.Users where u.Id == 3 first", "Users from 3 to 3"),
    ];

    [Fact]
    public void A_query_asks_a_table_by_the_index_that_the_rule_picks()
    {
        var (code, output, error) = Ran(EveryWay, "query-ways");
        Assert.Equal((0, string.Empty), (code, error));
        AskedAsWritten(output);
    }

    internal static string EveryWay => Table + Block + "low = args.Count + 3\nstring? town = null\n" + string.Concat(Ways.Select(w => $"print(({w.Query}) else {{ StoreFailed f => throw f.Why }})\nprint(\"--\")\n"));

    /// <summary>Holds what <see cref="EveryWay"/> printed to the rows of the table above.</summary>
    internal static void AskedAsWritten(IEnumerable<string> output)
    {
        var asked = string.Join('\n', output).Split("\n--", StringSplitOptions.RemoveEmptyEntries).Select(o => o.Trim('\n').Split('\n')).ToList();
        Assert.Equal(Ways.Length, asked.Count);
        Assert.Equal(Ways.Select(w => $"{w.Query}: {w.Asked}"), Ways.Zip(asked, (w, lines) => $"{w.Query}: {string.Join("; ", lines.SkipLast(1)).Replace("asked ", string.Empty, StringComparison.Ordinal)}"));
    }

    [Theory]
    [InlineData("from u in shop.Users where u.Name == \"a\"", "no index of `Users` answers `u.Name == \"a\"`, so this query reads every row", "mark the field, `[Index] string Name`, or write `shop.Users.Scan()`")]
    [InlineData("from u in shop.Users where u.Age + 1 > 3", "`Age` has an index, but it does not answer `u.Age + 1 > 3`", "have the field alone on one side of `==`, `<`, `<=`, `>` or `>=`, or write `shop.Users.Scan()`")]
    [InlineData("from u in shop.Users where (u.Age + 1) * 2 > 3", "it does not answer `(u.Age + 1) * 2 > 3`", "have the field alone on one side of `==`, `<`, `<=`, `>` or `>=`, or write `shop.Users.Scan()`")]
    [InlineData("from u in shop.Users where (u.City ?? u.City ?? \"b\") == \"a\"", "it does not answer `(u.City ?? u.City ?? \"b\") == \"a\"`", "have the field alone on one side of `==`, `<`, `<=`, `>` or `>=`, or write `shop.Users.Scan()`")]
    [InlineData("from u in shop.Users where (u.City ?? \"b\").StartsWith(\"a\")", "it does not answer `(u.City ?? \"b\").StartsWith(\"a\")`", "have the field alone on one side of `==`, `<`, `<=`, `>` or `>=`, or write `shop.Users.Scan()`")]
    [InlineData("from u in shop.Users where (-duration.FromDays(u.Age)).TotalDays > 3.0", "it does not answer `(-duration.FromDays(u.Age)).TotalDays > 3.0`", "have the field alone on one side of `==`, `<`, `<=`, `>` or `>=`, or write `shop.Users.Scan()`")]
    [InlineData("from u in shop.Users where !(u.Name == \"a\")", "no index of `Users` answers `!(u.Name == \"a\")`", "write `shop.Users.Scan()`")]
    [InlineData("from u in shop.Users where u.Age != 3", "`Age` has an index, but it does not answer `u.Age != 3`, so this query reads every row of `Users`", "have the field alone on one side")]
    [InlineData("from u in shop.Users where u.Age == 3 || u.Id == 3", "does not answer `u.Age == 3 || u.Id == 3`", "compare one field with `==` on each side of `||`, or write `shop.Users.Scan()`")]
    [InlineData("from u in shop.Users where args.Count > 3 || u.City == \"a\"", "where `args.Count > 3` holds, this query reads every row of `Users`", "write `shop.Users.Scan()`, which goes by `City` all the same where it does not hold")]
    [InlineData("from u in shop.Users where (args.Count > 3 || u.City == \"a\") && (args.Count > 4 || u.Age == 3)", "where `args.Count > 3` and `args.Count > 4` hold, this query reads every row of `Users`", "write `shop.Users.Scan()`, which goes by `City` or `Age` all the same where one of them does not hold")]
    [InlineData("from u in shop.Users where (args.Count > 3 || u.City == \"a\") && (args.Count > 3 || u.Age == 3)", "where `args.Count > 3` holds, this query reads every row of `Users`", "write `shop.Users.Scan()`, which goes by `City` or `Age` all the same where it does not hold")]
    [InlineData("from u in shop.Users where (args.Count > 3 || u.Age > 1) && (args.Count > 4 || u.Age < 9)", "where `args.Count > 3` and `args.Count > 4` hold, this query reads every row of `Users`", "write `shop.Users.Scan()`, which goes by `Age` all the same where one of them does not hold")]
    [InlineData("from u in shop.Users where u.Name == \"a\\n\\\"b\"", "no index of `Users` answers the condition, so this query reads every row", "mark the field, `[Index] string Name`, or write `shop.Users.Scan()`")]
    [InlineData("from o in shop.Orders where o.Buyer.Email == \"a\"", "`o.Buyer.Email` is a field of the row that `o.Buyer` names and not of `Orders`", "start at the table of that row and `join` `shop.Orders` on its `Ref`")]
    [InlineData("from u in shop.Users.Scan() join o in shop.Orders on o.Code == u.Name select o.Id", "no index of `Orders` answers `o.Code == u.Name`, so this `join` reads every row", "mark the field, `[Index] string Code`, or write `shop.Orders.Scan()`")]
    [InlineData("from u in shop.Users join o in shop.Orders on o.Buyer.Key == u.Id where o.Day == 3 select o.Id", "no condition of this query asks for rows of `Users`, so it reads every one", "start at `shop.Orders`, whose `Day` the query asks for, or write `shop.Users.Scan()`")]
    [InlineData("from u in shop.Users where u.Id == 3 from o in shop.Orders select o.Id", "no condition of this query asks for rows of `Orders`", "write `shop.Orders.Scan()`")]
    [InlineData("from u in shop.Users.By(u => u.Name) where u.Age == 3", "`Name` of `shop.Users` has no index that `By` could name", "mark the field, `[Index] string Name`")]
    [InlineData("from u in shop.Users.By(u => u.City) where u.Age == 3", "no condition of this query goes by the index of `City`, which `By` names", "compare `u.City` with a value, or leave `By` out")]
    [InlineData("from u in shop.Users.By(u => u.Age) order by u.Age take 3", "no condition of this query goes by the index of `Age`", "leave `By` out")]
    [InlineData("from u in shop.Users.By(u => u.Age + 1) where u.Age == 3", "`By` takes a lambda that gives a field of the row alone", "write `shop.Users.By(u => u.Field)`")]
    [InlineData("from u in shop.Users.By(\"Age\") where u.Age == 3", "`By` takes a lambda that gives a field of the row alone", "write `shop.Users.By(u => u.Field)`")]
    [InlineData("from u in shop.Users.By(u => u.Age).By(u => u.Id) where u.Age == 3", "a query goes by one index of `shop.Users`, and `By` stands behind it 2 times", "leave one `By`")]
    [InlineData("from u in shop.Users where !Adult(u)", "the compiler does not look into `Adult`, so this query reads every row of `Users`", "write the condition into the query, or write `shop.Users.Scan()`")]
    [InlineData("from u in shop.Users select u.Name", "this query has no condition, so it reads every row of `Users`", "write `shop.Users.Scan()`")]
    [InlineData("from u in shop.Users order by u.Name take 3", "this query sorts every row of `Users`", "write `shop.Users.Scan()`")]
    [InlineData("from u in shop.Users where u.Name == \"a\" first", "no index of `Users` answers `u.Name == \"a\"`", "mark the field, `[Index] string Name`")]
    [InlineData("from u in shop.Users take 5 where u.Age == 3 count", null, null)] // five rows are read, and the condition behind them asks for none
    [InlineData("from u in shop.Users.By(u => u.Age) skip 5 where u.Age == 3 count", "no condition of this query goes by the index of `Age`", "leave `By` out")] // nor one behind a `skip`
    [InlineData("from u in shop.Users.By(u => u.Age) distinct where u.Age == 3 count", "no condition of this query goes by the index of `Age`", "leave `By` out")]
    [InlineData("from u in shop.Users.By(u => u.Age) group by City = u.City where City == \"a\" select City", "no condition of this query goes by the index of `Age`", "leave `By` out")]
    public void A_query_that_reads_every_row_without_a_word_is_an_error(string query, string? why, string? help)
    {
        var found = Found(EveryRow(query));
        if (why is null)
        {
            Assert.Empty(found);
            return;
        }

        var error = Assert.Single(found);
        Assert.Equal((ErrorIds.NoIndex, Before + 1), (error.Id, error.Line));
        Assert.Contains(why, error.Message, StringComparison.Ordinal);
        Assert.Contains(help!, error.OwnHelp, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("print((from u in shop.Users.Scan() where Tells(u) count) else { StoreFailed => -1 })\n\nbool Tells(User u) {\n    print(u.Name)\n    return true\n}\n", 1, ErrorIds.NotPure)]
    [InlineData("int Runs(pure (Shop) => int | StoreFailed of, Shop given) => of(given) else { StoreFailed => -1 }\nprint(Runs(s => (from u in shop.Users where u.Id == s.Users.Name.Bytes.Count count), shop))\n", 2, ErrorIds.NotPure)] // in a block, a table of its own alone
    [InlineData("print((from x in [1, 2] where x > 1 count) else { StoreFailed => -1 })\nprint(shop.Users.Name)\n", 1, ErrorIds.Syntax)]
    [InlineData("print((from u in shop.Users where u.Id == 3 count) else { Waits => -1 })\n", 1, ErrorIds.TypeMismatch)]
    [InlineData("print(from o in shop count)\n", 1, ErrorIds.TypeMismatch)] // no source of a query
    [InlineData("mut it = shop.Orders\nprint((from o in it.Scan() select o.Buyer.City.Length) else { StoreFailed => [] })\n", 2, "")] // Q14: `not supported`, once
    [InlineData("print((from u in shop.Users where u.Id == \"3\" count) else { StoreFailed => -1 })\n", 1, ErrorIds.TypeMismatch)]
    [InlineData("print((from u in shop.Users where u.Nothing == 3 count) else { StoreFailed => -1 })\n", 1, ErrorIds.UnknownName)]
    [InlineData("print((from u in shop.Users where u.Id == 3 update u with { Id = 4 }) else { else => -1 })\n", 1, ErrorIds.UpdateKey)] // Q15
    [InlineData("print((from u in shop.Users where u.Id == 3 update u.Age > 3 ? u : (u with { Age = 1 }) with { Id = 4 }) else { else => -1 })\n", 1, ErrorIds.UpdateKey)]
    [InlineData("print((from u in shop.Users where u.Id == 3 update u.Age) else { else => -1 })\n", 1, ErrorIds.TypeMismatch)]
    [InlineData("print((from u in shop.Users delete) else { else => -1 })\n", 1, ErrorIds.NoIndex)]
    [InlineData("print((from u in shop.Users where u.Name == \"a\" update u with { Age = 1 }) else { else => -1 })\n", 1, ErrorIds.NoIndex)]
    [InlineData("print((from u in shop.Users where u.Id == 3 delete) else { StillUsed => -1 })\n", 1, ErrorIds.UnlistedCase)]
    [InlineData("print((from u in shop.Users where u.Id == 3 delete) else {\n    Taken => -1\n    else => -2\n})\n", 2, ErrorIds.TypeMismatch)] // no case of a `delete`
    [InlineData("print((from o in shop.Orders where o.Id == 3 update o with { Day = 1 }) else {\n    Taken => -1\n    else => -2\n})\n", 2, ErrorIds.TypeMismatch)] // nor of an `update` of rows without `[Unique]`
    [InlineData("print((from u in shop.Users.Scan() select (from o in shop.Orders where o.Id == u.Id delete)) else { else => [] })\n", 1, "")] // `not supported`, which has no id
    [InlineData("int Runs(pure (Shop) => int of, Shop given) => of(given)\nprint(Runs(s => (from u in shop.Users where u.Id == s.Users.Name.Bytes.Count delete) else { else => -1 }, shop))\n", 2, ErrorIds.NotPure)] // in a block, a table of its own alone
    [InlineData("print((from u in shop.Users.By(u => u.Nothing) where u.Id == 3 count) else { StoreFailed => -1 })\n", 1, ErrorIds.UnknownName)]
    [InlineData("other = shop\nprint((from u in shop.Users where u.Id == 3 join o in other.Orders on o.Buyer.Key == u.Id count) else { StoreFailed => -1 })\n", 2, ErrorIds.TwoStores)]
    [InlineData("other = shop\nprint((from u in shop.Users.Scan() where (from o in other.Orders where o.Buyer.Key == u.Id any) count) else { StoreFailed => -1 })\n", 2, ErrorIds.TwoStores)]
    public void What_a_query_over_a_table_refuses(string program, int line, string? id)
    {
        var found = Found(program);
        Assert.NotEmpty(found);
        Assert.All(found, d => Assert.Equal(Before + line, d.Line));
        if (id is not null)
        {
            Assert.Equal(id, Assert.Single(found).Id);
        }
    }

    [Theory]
    [InlineData("print((from id, u in shop.Users.Scan() count) else { StoreFailed => -1 })\n", "two names over a table of a store: name the row alone, `Id` of it is the key (Q10)")]
    [InlineData("print((from u in shop.Users.Scan() select (from o in shop.Orders where o.Id == u.Id count) else { StoreFailed => -1 }) else { StoreFailed => [] })\n", "so write it behind the outer one (Q10)")]
    [InlineData("print((from u in shop.Users.Scan() select (from o in shop.Orders where o.Id == u.Id delete)) else { else => [] })\n", "write the change as a statement of its own, in a `for` over the outer one (Q15)")]
    [InlineData("data Pair<T>([Key] int Id, T One)\nprint(shop.Users.Name)\nprint((from p in Table<int, Pair<int>>(Place(null), \"Pairs\").Scan() count) else { StoreFailed => -1 })\n", "of the generic type `Pair<int>`: give them a `data` type of their own, without type parameters (Q10)")]
    [InlineData("print(from o in shop count)\n", "`from` cannot read a `Shop`: it reads a list, a range, a map, a parallel view or a table of a store (Q2, Q10)")]
    public void What_a_query_over_a_table_refuses_says_what_to_write(string program, string text) =>
        Assert.Contains(text, Assert.Single(Found(program)).Message, StringComparison.Ordinal);

    // O4, O2: a query where no type is known around it, an argument of a generic function or a side of a conditional there, stands for its
    // value and passes its case on, and a parameter with the cases has them, as with a call
    [Fact]
    public void A_query_is_an_argument_of_a_generic_function_as_a_call_is()
    {
        var program = Table + """
            string Counted<T>(List<T> rows) => "{rows.Count} rows"

            string Counted<T>(T row, int more) => "one, {more}"

            string Whole<T>(List<T> | StoreFailed rows) => match rows {
                List<T> => "read"
                StoreFailed => "failed"
            }

            string | StoreFailed Asks(Shop of, bool twice) {
                mut said = Counted(from u in of.Users where u.Id == 3 select u.Name)
                for i in 0..<2 {
                    said = "{said}, {Counted(from u in of.Users where u.Id == i select u.Name)}, {Counted((from u in of.Users where u.Id == i count), i)}"
                }

                said = "{said}, {Counted(twice ? (from u in of.Users where u.Id == 4 select u.Id) : [1])}"
                return "{said}, {Whole(from u in of.Users where u.Id == 5 select u.Id)}"
            }

            print(Asks(shop, true) else { StoreFailed => "failed" })

            """;
        var (code, output, error) = Ran(program, "query-argument");
        Assert.Equal((0, string.Empty), (code, error));
        Assert.Equal(["asked Users from 3 to 3", "asked Users from 0 to 0", "asked Users from 0 to 0", "asked Users from 1 to 1", "asked Users from 1 to 1",
            "asked Users from 4 to 4", "asked Users from 5 to 5", "0 rows, 0 rows, one, 0, 0 rows, one, 1, 0 rows, read"], output);

        var unlisted = Assert.Single(Found("string Counted<T>(List<T> rows) => \"{rows.Count}\"\nstring Asks(Shop of) => Counted(from u in of.Users where u.Id == 3 select u.Name)\nprint(Asks(shop))\n"));
        Assert.Equal((ErrorIds.UnlistedCase, Before + 2), (unlisted.Id, unlisted.Line));
        Assert.Contains("(from ...) else { StoreFailed f => ... }", unlisted.OwnHelp, StringComparison.Ordinal);
    }

    // Q15: a query that changes rows, and how it finds them
    private static readonly (string Query, string Asked)[] Changes =
    [
        ("from u in shop.Users where u.Id == 3 delete", "Users from 3 to 3"),
        ("from u in shop.Users where u.Age > 3 && u.Name == \"b\" delete", "Users by Age after 3"),
        ("from u in shop.Users.Scan() delete", "Users"),
        ("from u in shop.Users.Scan() where u.Name == \"b\" delete", "Users"),
        ("from u in shop.Users take 3 delete", "Users"),
        ("from u in shop.Users.By(u => u.City) where u.Age == 1 && u.City == \"a\" delete", "Users by City from a to a"),
        ("from u in shop.Users where u.Age > 3 let c = u.City where c != null skip 1 take 2 update u with { Name = c }", "Users by Age after 3"),
        ("from u in shop.Users where u.Age == 1 update Aged(u)", "Users by Age from 1 to 1"),
        ("from o in shop.Orders where o.Buyer.Key == 3 update o with { Buyer = Ref<User>(4) }", "Orders by Buyer from Ref { Key = 3 } to Ref { Key = 3 }"),
    ];

    [Fact]
    public void A_query_that_changes_rows_finds_them_as_any_other_does()
    {
        var (code, output, error) = Ran(EveryChange, "query-changes");
        Assert.Equal((0, string.Empty), (code, error));
        ChangedAsWritten(output);
    }

    internal static string EveryChange => Table + "User Aged(User u) => u with { Age = u.Age + 1 }\n" + string.Concat(Changes.Select(w => $"print(({w.Query}) else {{ else => -1 }})\nprint(\"--\")\n"));

    /// <summary>Holds what <see cref="EveryChange"/> printed to the rows of the table above.</summary>
    internal static void ChangedAsWritten(IEnumerable<string> output)
    {
        var said = string.Join('\n', output).Split("\n--", StringSplitOptions.RemoveEmptyEntries).Select(o => string.Join("; ", o.Trim('\n').Split('\n'))).ToList();
        Assert.Equal(Changes.Select(w => $"asked {w.Asked}; changed {w.Asked.Split(' ')[0]}, wait true; lasts; 0"), said);
    }

    [Fact]
    public void A_query_that_changes_rows_says_what_a_call_of_the_table_does()
    {
        var (code, output, error) = Ran(Table + Block + """
            int | StillUsed | StoreFailed | Unsure Gone(Shop of, int id) => from u in of.Users where u.Id == id delete

            // a statement of its own, whose cases go on to the caller as those of a call
            void | Taken | StoreFailed | Unsure Older(Shop of) {
                from u in of.Users where u.Age > 3 update u with { Age = u.Age + 1 }
            }

            // the arms behind the query handle some, and the others go on
            int | StoreFailed | Unsure Left(Shop of) {
                n = (from u in of.Users where u.Id == 5 delete) else {
                    StillUsed s => s.Field.Bytes.Count
                }
                return n * 2
            }

            print(Gone(shop, 1) else { else => -1 })
            match Gone(block, 2) {
                StillUsed s => print(s.Field)
                else => print("not used")
            }
            Older(shop) else {
                else => print("failed")
            }
            print(Left(block) else { else => -1 })

            """, "query-changes-said");
        Assert.Equal((0, string.Empty), (code, error));
        Assert.Equal(["asked Users from 1 to 1", "changed Users, wait true", "lasts", "0", "asked Users from 2 to 2", "changed Users in the block", "Buyer",
            "asked Users by Age after 3", "changed Users, wait true", "lasts", "asked Users from 5 to 5", "changed Users in the block", "10"], output);
    }

    // a cursor over two rows that says when it is moved, in the place of one over none
    private static readonly string TwoRows = Table.ReplaceLineEndings("\n").Replace("""
        class Cursor<K, V> {
            pub AnyCursor<K, V> Any() => AnyCursor<K, V>()
            pub bool Move() => false
        """.ReplaceLineEndings("\n"), """
        class Cursor<K, V> {
            mut int left = 2
            pub AnyCursor<K, V> Any() => AnyCursor<K, V>()
            pub vouch pure bool Move() {
                print("moved")
                left = left - 1
                return left >= 0
            }
        """.ReplaceLineEndings("\n"), StringComparison.Ordinal);

    [Fact]
    public void A_loop_over_a_query_runs_its_body_between_the_rows_in_a_block_and_over_a_list_outside_of_one()
    {
        Assert.NotEqual(Table, TwoRows);
        var (code, output, error) = Ran(TwoRows + Block + """
            void | StoreFailed Sees(Shop of) {
                mut least = 6
                // the condition keeps the number that stood there when the loop began
                for n in from u in of.Users.Scan() where least < 7 select 7 {
                    least = 9
                    print("body {n}")
                }
            }

            // the first row alone is read in a block, and the loop around it goes on where the body says so
            int | StoreFailed Leaves(Shop of) {
                mut rounds = 0
                around: for i in 0..<2 {
                    for n in from u in of.Users.Scan() select 7 {
                        rounds = rounds + 1
                        continue around
                    }
                }
                return rounds
            }

            Sees(block) else { else => print("failed") }
            print("--")
            Sees(shop) else { else => print("failed") }
            print("--")
            print(Leaves(block) else { else => -1 })

            """, "query-loop");
        Assert.Equal((0, string.Empty), (code, error));
        Assert.Equal(["asked Users", "moved", "body 7", "moved", "body 7", "moved", "--", "asked Users", "moved", "moved", "moved", "body 7", "body 7", "--",
            "asked Users", "moved", "asked Users", "moved", "2"], output);
    }

    [Fact]
    public void The_body_of_a_loop_over_a_table_stands_twice_and_no_more_in_loops_over_the_same_store()
    {
        Assert.Equal(2, Bodies("for u in from u in of.Users.Scan() { BodyRun(u.Id) }"));
        Assert.Equal(2, Bodies("for u in from u in of.Users.Scan() { for o in from o in of.Orders where o.Buyer.Key == u.Id { BodyRun(o.Id) } }"));
        Assert.Equal(4, Bodies("for u in from u in of.Users.Scan() { for o in from o in other.Orders where o.Buyer.Key == u.Id { BodyRun(o.Id) } }"));

        // a list has one place for it, and a path that a call makes is read once
        Assert.Equal(1, Bodies("for u in from i in [1, 2] { BodyRun(u) }"));
        Assert.Equal(1, Bodies("for u in from u in of.Users.Scan() {\n        void Runs(int n) {\n            BodyRun(n)\n        }\n        Runs(u.Id)\n    }")); // F20: taken out once
        Assert.Equal(1, Bodies("for u in from u in Same(of).Users.Scan() { BodyRun(u.Id) }"));

        int Bodies(string loop)
        {
            var compilation = Builder.Compile(SourceText.FromString("program.kz", Table + "void BodyRun(int n) {\n    print(n)\n}\nShop Same(Shop s) => s\n"
                + $"void | StoreFailed Loops(Shop of, Shop other) {{\n    print(other.Users.Name)\n    {loop}\n}}\nLoops(shop, shop) else {{ else => print(\"failed\") }}\n"), ["raw"], toolchain.Runtime, testBuild: true);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            return Regex.Count(compilation.Program.Ir, @"call [^\n]*@[^\n(]*BodyRun[^\n(]*\(");
        }
    }

    // the errors of a loop, each of which stands in both of its ways and is said once
    [Theory]
    [InlineData("for u in from u in of.Users.Scan() {\n        print(u.Nothing)\n    }", 2, "unknown-name")]
    [InlineData("for u in from u in of.Users.Scan() {\n        n = u.Id\n    }", 2, "unused-variable")]
    [InlineData("for u in from u in of.Users where u.Name == \"a\" {\n        print(u)\n    }", 1, "no-index")]
    [InlineData("for u in from u in of.Users.Scan() where Says(u.Id) {\n        print(u)\n    }", 1, "not-pure")]
    [InlineData("for u in from u in of.Users.Scan() {\n        for o in from o in of.Orders.Scan() {\n            print(o.Nothing)\n        }\n    }", 3, "unknown-name")]
    [InlineData("for u in from u in of.Users.Scan() {\n        for o in from o in of.Orders where o.Code == \"a\" {\n            print(o)\n        }\n    }", 2, "no-index")]
    [InlineData("for u in from u in of.Users.Scan() {\n        int G() => u.Id\n        print(G())\n    }", 2, "unknown-name")] // F20: a function of the body reads no row
    [InlineData("for u in from u in of.Users.Scan() {\n        bool G(int n) => n.Nothing\n        print(G(u.Id))\n    }", 2, "unknown-name")]
    public void What_a_loop_over_a_table_refuses(string loop, int line, string id)
    {
        var found = Assert.Single(Found(Looping(loop)));
        Assert.Equal((id, Before + 5 + line), (found.Id, found.Line));
    }

    [Fact]
    public void A_loop_over_a_table_hands_on_the_case_of_a_read_as_a_call_does()
    {
        var found = Assert.Single(Found("void Loops(Shop of) {\n    for u in from u in of.Users.Scan() {\n        print(u)\n    }\n}\nLoops(shop)\n"));
        Assert.Equal(("unlisted-case", Before + 2), (found.Id, found.Line));
    }

    // Q16: a query, and the fields with `[Index]` of the rows of `Users` that no query goes by then
    [Theory]
    [InlineData("print(shop.Users.Name)", "Age City Active")]
    [InlineData("print((from u in shop.Users where u.Age > 3 && u.City == \"a\" count) else { else => 0 })", "Age Active")]
    [InlineData("print((from u in shop.Users.By(u => u.Age) where u.Age > 3 && u.City == \"a\" count) else { else => 0 })", "City Active")]
    [InlineData("print((from u in shop.Users order by u.Age take 3 select u.Id) else { else => [] })", "City Active")]
    [InlineData("string? city = args.Count > 0 ? \"a\" : null\nprint((from u in shop.Users.Scan() where city == null || u.City == city count) else { else => 0 })", "Age Active")]
    [InlineData("print((from o in shop.Orders where o.Id == 1 join u in shop.Users on u.Age == o.Day count) else { else => 0 })", "City Active")]
    [InlineData("int | StoreFailed Unread(Shop s) => from i in [1] where i > 0 && (from u in s.Users where u.Active any) count\nprint(Unread(shop) else { else => 0 })", "Age City")]
    public void An_index_that_no_query_goes_by_is_a_lint(string query, string unused)
    {
        var row = Array.FindIndex(Table.ReplaceLineEndings("\n").Split('\n'), l => l.StartsWith("data User(", StringComparison.Ordinal)) + 1;
        var said = Said(Table + query + "\n").Where(d => d.Line == row).ToList();
        Assert.All(said, d => Assert.Equal((LintIds.UnusedIndex, false), (d.Id, d.IsError)));
        Assert.Equal(unused.Split(' '), said.Select(d => d.Message.Split('`')[1]));

        // a program with an error has a query that was not read, perhaps
        Assert.DoesNotContain(Said(Table + query + "\nprint(nothing)\n"), d => d.Id == LintIds.UnusedIndex);
    }

    [Fact]
    public void A_mark_before_the_type_silences_the_lint_of_its_indexes_and_no_other_one()
    {
        var silent = Table.Replace("data User(", "allow unused-index data User(", StringComparison.Ordinal) + "print(shop.Users.Name)\n";
        Assert.DoesNotContain(Said(silent), d => d.Message.Contains("`User`", StringComparison.Ordinal));
        Assert.Contains(Said(silent), d => d.Message.Contains("`Order`", StringComparison.Ordinal));
        Assert.Equal(LintIds.AllowUnneeded, Assert.Single(Said("allow unused-index data One(int Id)\nprint(One(1))\n")).Id);

        // Q16, E5: of the marks this one alone stands before a declaration, and before a `data` type alone
        foreach (var refused in new[] { "allow md5-insecure data One(int Id)\nprint(One(1))\n", "allow unused-index, md5-insecure data One(int Id)\nprint(One(1))\n", "allow unused-index enum Two { A, B }\nprint(Two.A)\n" })
        {
            Assert.Contains(Said(refused), d => d.IsNotSupported && d.Line == 1);
        }
    }

    [Fact]
    public void A_block_asks_the_tables_that_it_was_handed()
    {
        var (code, output, error) = Ran(Table + Block + """
            int Runs(pure (Shop) => int | StoreFailed of, Shop given) => of(given) else { StoreFailed => -1 }

            // a case goes on as that of a call: to the caller, into a value of both, and to the arms of a `match`
            List<string> | StoreFailed Names(Shop of) => from u in of.Users where u.Age > 3 select u.Name

            int Twice(int n) => n * 2
            print(Runs(s => Twice(from u in s.Users where u.Id == 3 count), block))
            print(Names(shop) else { StoreFailed => [] })
            int | StoreFailed both = from u in shop.Users where u.Id < 3 count
            match both {
                int n => print(n)
                StoreFailed f => print(f.Why)
            }
            print((from u in shop.Users where u.Id == 4 first) else { StoreFailed => null })

            // a query inside a clause runs once for each row that it is asked for, in the block as outside of it
            List<string?> | StoreFailed Each(Shop of, List<int> ids) => from i in ids select (from u in of.Users where u.Id == i select u.Name first)
            print(Each(block, [5, 6]) else { StoreFailed => [] })
            print(Each(shop, [7]) else { StoreFailed => [] })

            """, "query-block");
        Assert.Equal((0, string.Empty), (code, error));
        Assert.Equal(["asked Users from 3 to 3", "0", "asked Users by Age after 3", "[]", "asked Users before 3", "0", "asked Users from 4 to 4", "null",
            "asked Users from 5 to 5", "asked Users from 6 to 6", "[null, null]", "asked Users from 7 to 7", "[null]"], output);
    }

    // Q12, Q13: each cursor stands on up to twenty rows here, says when it is moved, and holds a 7 as the value of an index of `int`
    [Fact]
    public void A_query_that_ends_early_reads_no_row_more()
    {
        const string None = "pub bool Move() => false\n";
        const string Value = "pub P Value() {\n        throw \"no row\"\n    }\n";
        var table = Table.ReplaceLineEndings("\n");
        Assert.Equal((3, 1), (Regex.Count(table, Regex.Escape(None)), Regex.Count(table, Regex.Escape(Value))));
        var many = table.Replace(None, "mut int left = 20\n    pub vouch pure bool Move() {\n        print(\"moved\")\n        left = left - 1\n        return left >= 0\n    }\n", StringComparison.Ordinal)
            .Replace(Value, "pub P Value() => Held\n", StringComparison.Ordinal)
            .Replace("class IndexCursor<K, V, P> {", "class IndexCursor<K, V, P>(P Held) {", StringComparison.Ordinal)
            .Replace("return IndexCursor<K, V, P>()", "return IndexCursor<K, V, P>(Seven<P>())", StringComparison.Ordinal) + "T Seven<T>() {\n    match T.Kind {\n        TypeKind.Int => return 7\n        else => throw \"no row\"\n    }\n}\n";
        var asks = new (string Query, int Moves, string Gives)[]
        {
            ("from u in of.Users.Scan() count", 21, "20"),
            ("from u in of.Users where u.Age > 3 count", 21, "20"),
            ("from u in of.Users take 10 count", 10, "10"),
            ("from u in of.Users where u.Age > 3 order by u.Age take 10 count", 10, "10"),
            ("from u in of.Users order by u.Age descending take 2 count", 2, "2"),
            ("from u in of.Users any", 1, "true"),
            ("from u in of.Users where u.Age > 3 any", 1, "true"),
            ("from u in of.Users min u.Age", 1, "7"),
            ("from u in of.Users max u.Age", 1, "7"),
            ("from u in of.Users where u.Age > 3 min u.Age", 1, "7"),
        };
        var (code, output, error) = Ran(many + string.Concat(asks.Select((a, i) =>
            $"string Asks{i}(Shop of) => \"{{({a.Query}) else {{ StoreFailed => throw \"failed\" }}}}\"\nprint(Asks{i}(shop))\nprint(\"--\")\n")), "query-moves");
        Assert.Equal((0, string.Empty), (code, error));
        var said = string.Join('\n', output).Split("\n--", StringSplitOptions.RemoveEmptyEntries).Select(o => o.Trim('\n').Split('\n')).ToList();
        Assert.Equal(asks.Select(a => $"{a.Query}: {a.Moves}, {a.Gives}"), asks.Zip(said, (a, lines) => $"{a.Query}: {lines.Count(l => l == "moved")}, {lines[^1]}"));
    }

    // Q11: the value that an index is asked by, and a condition that names no row, are worked out before the first row, so in front of a table
    // without rows too; what stands beside a field in another condition is worked out with each row, and so not here
    [Fact]
    public void What_an_index_is_asked_by_is_worked_out_before_the_first_row()
    {
        var (code, output, error) = Ran(Table + """
            vouch pure int Told(int n) {
                print("told {n}")
                return n
            }

            print((from u in shop.Users where u.Age > Told(3) && u.Name.Bytes.Count > Told(4) && Told(5) > 4 count) else { StoreFailed => -1 })
            print(from x in List<int>() where x > Told(6) count)

            """, "query-once");
        Assert.Equal((0, string.Empty), (code, error));
        Assert.Equal(["told 3", "told 5", "asked Users by Age after 3", "0", "0"], output);
    }

    // Q10, O5: the arms behind a query are those behind a call
    [Fact]
    public void An_arm_behind_a_query_may_leave_the_code_around_it()
    {
        const string Made = "return Cursor<K, V>()";
        Assert.Equal(1, Regex.Count(Table, Regex.Escape(Made)));
        var (code, output, error) = Ran(Table.Replace(Made, "return StoreFailed(\"no disk\")", StringComparison.Ordinal) + """
            string Many(Shop of) {
                n = (from u in of.Users.Scan() count) else {
                    StoreFailed f => return f.Why
                }
                return "{n}"
            }

            string First(Shop of) {
                one = (from u in of.Users where u.Id == 3 first) else {
                    StoreFailed f => {
                        why = f.Why
                        return "{why}, no row"
                    }
                }
                return "{one == null}"
            }

            print(Many(shop))
            print(First(shop))
            mut rounds = 0
            for id in [1, 2] {
                rounds = rounds + 1
                one = (from u in shop.Users where u.Id == id first) else {
                    StoreFailed => continue
                }
                print(one == null)
            }
            print(rounds)

            """, "query-arms");
        Assert.Equal((0, string.Empty), (code, error));
        Assert.Equal(["asked Users", "no disk", "asked Users from 3 to 3", "no disk, no row", "asked Users from 1 to 1", "asked Users from 2 to 2", "2"], output);
    }

    // Q10: each cursor stands on one row here, and crashes where a query reads any of it
    [Fact]
    public void What_asks_only_whether_there_is_a_row_reads_nothing_of_it()
    {
        const string None = "pub bool Move() => false\n";
        Assert.Equal(3, Regex.Count(Table, Regex.Escape(None)));
        var one = Table.Replace(None, "mut int left = 1\n    pub bool Move() {\n        left = left - 1\n        return left >= 0\n    }\n", StringComparison.Ordinal);
        var asks = new (string Query, string Gives)[]
        {
            ("from u in of.Users where u.Id == 3 count", "1"),
            ("from u in of.Users where u.Age == 3 count", "1"),
            ("from u in of.Users.Scan() count", "1"),
            ("from u in of.Users where u.Age > 3 take 2 count", "1"),
            ("from u in of.Users where u.Age == 3 any", "true"),
            // what `select` gives is made for each row that is counted (Q8), and these ask for a value of the row
            ("from u in of.Users where u.Age == 3 select u.Name count", "read"),
            ("from u in of.Users where u.Age == 3 any u.Active", "read"),
            ("from u in of.Users where u.Age == 3 all u.Active", "read"),
            ("from u in of.Users where u.Age == 3 && u.Active count", "read"),
            ("from u in of.Users where u.Age == 3 first", "read"),
        };
        var (code, output, _) = Ran(one + string.Concat(asks.Select((a, i) =>
            $"string Asks{i}(Shop of) => attempt {{ \"{{(({a.Query}) else {{ StoreFailed => throw \"failed\" }})}}\" }} else {{\n    Crashed c => \"read\"\n}}\nprint(Asks{i}(shop))\n")), "query-unread");
        Assert.Equal(0, code);
        Assert.Equal(asks.Select(a => a.Gives), output.Where(l => !l.StartsWith("asked ", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_query_in_another_folder_than_the_package_asks_as_one_beside_it()
    {
        // F9, F10: the statements that the compiler writes name types that the package shows its own folder alone
        var (code, output, error) = Ran(EveryQuery, "query-beside");
        Assert.Equal((0, string.Empty), (code, error));
        Assert.Contains("changed Users in the block", output);
        var apart = Ran(Apart(EveryQuery), "query-apart");
        Assert.Equal((0, string.Empty), (apart.Code, apart.Error));
        Assert.Equal(output, apart.Output);
    }

    /// <summary>Every query of the tables above, a change in a block and a loop: a program that a folder beside the package's has to give what one in it gives.</summary>
    internal static string EveryQuery => EveryWay + EveryChange[Table.Length..] + $"print(({Changes[0].Query.Replace("shop.", "block.", StringComparison.Ordinal)}) else {{ else => -1 }})\n" + """
        void | StoreFailed Each(Shop of) {
            for n in from u in of.Users where u.Age >= 20 select u.Name {
                print(n)
            }
        }
        Each(block) else { else => print("failed") }
        Each(shop) else { else => print("failed") }

        """;

    [Theory]
    [InlineData("on = shop.Users.On\n")]
    [InlineData("rows = (from u in shop.Users.Scan() select shop.Users.On) else { StoreFailed f => throw f.Why }\nprint(rows.Count)\n")]
    [InlineData("print((from u in shop.Users where u.Id == 3 && shop.Users.On.Lasts(u.Id) == true count) else { else => -1 })\n")]
    public void What_the_package_keeps_to_its_folder_is_not_visible_to_a_program_that_asks_its_tables(string program)
    {
        var said = Builder.Compile(Apart(Table + program), ["raw"], toolchain.Runtime, testBuild: true).Diagnostics.Sorted.Where(d => d.IsError || d.IsNotSupported);
        Assert.All(said, d => Assert.Equal((ErrorIds.NotVisible, true), (d.Id, d.Message.Contains("and `On` gives one", StringComparison.Ordinal))));
        Assert.NotEmpty(said);
    }

    [Fact]
    public void An_attribute_of_the_program_with_the_name_of_a_mark_of_the_package_makes_no_index()
    {
        var program = Table + "data IndexAttribute : Attribute\n\nprint((from u in shop.Users where u.Age >= 3 count) else { else => -1 })\n";
        var said = Builder.Compile(Apart(program), ["raw"], toolchain.Runtime, testBuild: true).Diagnostics.Sorted.Where(d => d.IsError || d.IsNotSupported);
        Assert.Equal(ErrorIds.NoIndex, Assert.Single(said).Id);
    }

    /// <summary>The program as two folders: the package in <c>kept</c>, where <c>pub</c> stands before the names that <c>kurzdb</c> shows, and the rest beside it.</summary>
    internal static (string Name, string Text)[] ApartFiles(string program)
    {
        var at = Table.IndexOf("data User(", StringComparison.Ordinal);
        var kept = Regex.Replace(Table[..at], @"(?m)^(?=data ((Key|Unique|Index)Attribute|StoreFailed|Unsure|StillUsed|Taken|Ref|Table)\b)", "pub ")
            + "pub Table<K, V> Empty<K, V>(string name, bool inside) => Table<K, V>(Place(inside ? Inside() : null), name)\n";
        Assert.Equal(9, Regex.Count(kept, "(?m)^pub data "));
        var main = Regex.Replace(program[at..], @"Table<int, (\w+)>\(Place\((null|Inside\(\))\), (""\w+"")\)", m => $"kept.Empty<int, {m.Groups[1]}>({m.Groups[3]}, {(m.Groups[2].Value == "null" ? "false" : "true")})");
        return [("main.kz", "use kept\n\n" + main), ("kept/table.kz", kept)];
    }

    private static SourceText Apart(string program) =>
        SourceText.FromFiles("shop", [.. ApartFiles(program).Select(f => SourceText.FromString(f.Name, f.Text).In(Path.GetDirectoryName(f.Name)!))]);

    /// <summary>The programs that name what the package keeps to its folder, each as two folders, with the lines of the errors this compiler gives them.</summary>
    internal static IEnumerable<((string Name, string Text)[] Files, IReadOnlyList<string> Said)> KeptToItsFolder(CheckedRuntime runtime) =>
        Rows(nameof(What_the_package_keeps_to_its_folder_is_not_visible_to_a_program_that_asks_its_tables)).Select(p => (ApartFiles(Table + p),
            (IReadOnlyList<string>)[.. Builder.Compile(Apart(Table + p), ["raw"], runtime, testBuild: true).Diagnostics.Sorted.Where(d => d.IsError).Select(d => $"main.kz:{d.Line}: {d.Id}").Distinct()]));

    private (int Code, IReadOnlyList<string> Output, string Error) Ran(string program, string name) => Ran(SourceText.FromString("program.kz", program), name);

    private (int Code, IReadOnlyList<string> Output, string Error) Ran(SourceText program, string name)
    {
        var compilation = Builder.Compile(program, ["raw"], toolchain.Runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        return Toolchain.Run(toolchain.Build(compilation.Program, name));
    }

    private static string EveryRow(string query) => $"print(({query}) else {{ StoreFailed f => throw f.Why }})\n";

    private static string Looping(string loop) => $"bool Says(int n) {{\n    print(n)\n    return true\n}}\nvoid | StoreFailed Loops(Shop of) {{\n    {loop}\n}}\nLoops(shop) else {{ else => print(\"failed\") }}\n";

    /// <summary>
    /// The programs of the tests above that an error or a lint answers, whole, as their rows write them. Stage 1 is held to what this compiler says
    /// of each (<c>SelfHostTests</c>), so that a row here is one for both.
    /// </summary>
    internal static IReadOnlyList<string> Answered() =>
        [.. Rows(nameof(A_query_that_reads_every_row_without_a_word_is_an_error)).Select(EveryRow)
            .Concat(Rows(nameof(What_a_query_over_a_table_refuses)))
            .Concat(Rows(nameof(What_a_query_over_a_table_refuses_says_what_to_write)))
            .Concat(Rows(nameof(What_a_loop_over_a_table_refuses)).Select(Looping))
            .Concat(Rows(nameof(An_index_that_no_query_goes_by_is_a_lint)).Select(q => q + "\n"))
            .Select(p => Table + p)];

    /// <summary>The first value of each row of a test.</summary>
    private static IEnumerable<string> Rows(string test) =>
        typeof(QueryTableTests).GetMethod(test)!.CustomAttributes.Where(a => a.AttributeType == typeof(InlineDataAttribute))
            .Select(a => (string)((IReadOnlyCollection<CustomAttributeTypedArgument>)a.ConstructorArguments[0].Value!).First().Value!);

    private static List<Diagnostic> Found(string program) => Said(Table + program).Where(d => d.IsError || d.IsNotSupported || d.Id == "unused-variable").ToList();

    internal static List<Diagnostic> Said(string program)
    {
        var diagnostics = new DiagnosticBag();
        var tree = Parser.Parse(SourceText.FromString("test.kz", program), diagnostics);
        Assert.DoesNotContain(diagnostics.Items, d => !d.IsNotSupported);
        Checker.Check(tree, diagnostics, ["raw"], CorpusTests.StdChecker.Value);
        return [.. diagnostics.Sorted];
    }
}
