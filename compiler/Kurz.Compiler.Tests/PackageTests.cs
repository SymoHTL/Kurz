using Kurz.Compiler.Build;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// The packages this repository holds (design record, section 13, "The first-party packages"): each is a folder of <c>.kz</c> files with
/// its tests among them, which <c>kurz test</c> runs as a program's own.
/// </summary>
public sealed class PackageTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("kurz-package-").FullName;

    public void Dispose() => Directory.Delete(root, recursive: true);

    /// <summary>
    /// The limit of <c>kurz test --release</c> on a package (issue K1290), whose time grows with every test: the call of clang alone has a bound of
    /// nine minutes for the 28 MiB of IR that 266 tests of <c>kurzdb</c> come to (<see cref="Clang.LimitFor"/>). It ends a hang and measures no speed.
    /// </summary>
    internal static readonly TimeSpan PackageLimit = TimeSpan.FromMinutes(20);

    /// <summary>Each package with the number of its tests, which this command and the compiler written in Kurz both have to run.</summary>
    public static TheoryData<string, int> Packages() => new() { { "kurzdb", 423 }, { "json", 30 } };

    [Theory]
    [MemberData(nameof(Packages))]
    public void The_tests_of_a_package_pass(string package, int tests)
    {
        // the count is each package's own, so that a file that no build reads, or a test that is gone, is seen here. They run from a folder of
        // their own, since those of kurzdb make files, and in the release build, which is the shorter run of the two
        var (code, output, error) = Processes.Capture(
            CommandTests.Host, [CommandTests.Dll, "test", "--release", Path.Combine(CorpusTests.Root, package)], root, PackageLimit);
        Assert.True(code == 0, FailedTests(output) + error); // the gate shows the first 4000 characters of a failed test, and the lines of 214 tests that passed filled them
        Assert.EndsWith($"\n{tests} tests: {tests} passed, 0 failed, 0 not run\n", output.Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFileSystemEntries(root));
    }

    /// <summary>Of what <c>kurz test</c> wrote, the tests that failed with the lines under them, and every line of no test, an error and the summary among them.</summary>
    internal static string FailedTests(string output)
    {
        var kept = new List<string>();
        var shown = true;
        foreach (var line in output.Split('\n'))
        {
            if (line.StartsWith("test \"", StringComparison.Ordinal))
            {
                shown = line.Contains(" ... FAILED", StringComparison.Ordinal);
            }
            else if (line.Length > 0 && !char.IsWhiteSpace(line[0]))
            {
                shown = true;
            }

            if (shown)
            {
                kept.Add(line);
            }
        }

        return string.Join('\n', kept);
    }

    [Fact]
    public void A_package_whose_tests_fail_is_shown_by_the_tests_that_failed()
    {
        const string output = "test \"a\" ... ok\n    1 Error A\ntest \"b\" ... FAILED (seed 7)\n    check-failed \"n == 1 (2 == 1)\" at t.kz:3\n\ntest \"c\" ... ok\n    2 Error C\n\n3 tests: 2 passed, 1 failed, 0 not run\n";
        Assert.Equal("test \"b\" ... FAILED (seed 7)\n    check-failed \"n == 1 (2 == 1)\" at t.kz:3\n\n3 tests: 2 passed, 1 failed, 0 not run\n", FailedTests(output));
        Assert.Equal("t.kz:1: syntax: x\n", FailedTests("t.kz:1: syntax: x\n"));
    }

    [Theory]
    [InlineData("double", "print(KeyBytes(1.5))")]
    [InlineData("decimal", "print(KeyBytes(Price(\"a\", 1.50m)))")]
    [InlineData("Size", "print(KeyBytes(Size.Big))")]
    [InlineData("int?", "print(KeyBytes(Maybe(1)))")]
    [InlineData("List<int>", "print(KeyBytes([1]))")]
    [InlineData("float", "KeyFrom<float>(Bytes()) else {\n    NoKey => throw \"none\"\n}")]
    public void A_type_that_is_no_key_of_kurzdb_is_refused_where_the_program_is_built(string type, string call)
    {
        // a test block of the package cannot hold a program that does not build
        foreach (var file in new[] { "project.kz", "keys.kz" })
        {
            File.Copy(Path.Combine(CorpusTests.Root, "kurzdb", file), Path.Combine(root, file));
        }

        File.WriteAllText(Path.Combine(root, "start.kz"), $"enum Size {{ Small, Big }}\ndata Price(string Name, decimal Of)\ndata Maybe(int? Of)\n\n{call}\n");
        var (code, _, error) = Processes.Capture(CommandTests.Host, [CommandTests.Dll, "build", root], root, TimeSpan.FromMinutes(1));
        Assert.Equal(1, code);
        var line = Assert.Single(error.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("start.kz:5: const-assert-failed: `", line, StringComparison.Ordinal);
        Assert.Contains($": {type} is no key, and no part of one: ", line, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("char stands in no row: ", "print(LayoutBytes<Letter>())")]
    [InlineData("Size stands in no row: ", "print(LayoutBytes<Sizes>())")]
    [InlineData("Map<string, int> stands in no row: ", "print(LayoutBytes<Counts>())")]
    [InlineData("int | string stands in no row: ", "print(LayoutBytes<Either>())")]
    [InlineData("int is no row: a row is a data type", "TypedRows<int> | Misfit | IoError | Damaged Numbers(Tables tables) => RowsIn<int>(tables, \"Numbers\")")]
    public void A_type_that_is_no_row_of_kurzdb_is_refused_where_the_program_is_built(string said, string call)
    {
        CopyKurzdb();
        const string Types = "enum Size { Small, Big }\ndata Letter(char Of)\ndata Sizes(List<Size?> Of)\ndata Counts(Map<string, int> Of)\ndata Either(int | string Of)\n";
        File.WriteAllText(Path.Combine(root, "start.kz"), $"{Types}\n{call}\n");
        var (code, _, error) = Processes.Capture(CommandTests.Host, [CommandTests.Dll, "build", root], root, TimeSpan.FromMinutes(1));
        Assert.Equal(1, code);
        var line = Assert.Single(error.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("start.kz:7: const-assert-failed: `", line, StringComparison.Ordinal);
        Assert.Contains($": {said}", line, StringComparison.Ordinal);
    }

    [Theory]

    [InlineData("Shop has no table of User, whose rows a Ref<User> names", "data User([Key] int Id)\ndata Order([Key] int Id, Ref<User> Buyer)", "Table<int, Order> Orders")]
    [InlineData("Shop has more than one table of User, ", "data User([Key] int Id)\ndata Order([Key] int Id, Ref<User> Buyer)",
        "Table<int, Order> Orders, Table<int, User> Users, Table<int, User> Old")]
    [InlineData("Order has a Ref<User> where the store does not look for it: ", "data User([Key] int Id)\ndata Order([Key] int Id, List<Ref<User>> Buyers)",
        "Table<int, Order> Orders, Table<int, User> Users")]
    [InlineData("Order has a Ref<User> where the store does not look for it: ", "data User([Key] int Id)\ndata Paid(Ref<User> By)\ndata Order([Key] int Id, Paid Paid)",
        "Table<int, Order> Orders, Table<int, User> Users")]
    [InlineData("Sale has a Ref<User> where the store does not look for it: ", "data User([Key] int Id)\ndata Sale(Ref<User> By)", "Journal<Sale> Sales, Table<int, User> Users")]
    public void A_Ref_that_no_store_can_keep_is_refused_where_the_program_opens_it(string said, string types, string tables)
    {
        var error = SaidOf($"{types}\ndata Shop({tables})\n\nKurzDb.Open<Shop>(\"a.db\", Plain) else {{\n    else => throw \"no store\"\n}}\n");
        Assert.Contains($"start.kz:{types.Count(c => c == '\n') + 4}: const-assert-failed: `KurzDb.Open<Shop>`: {said}", error, StringComparison.Ordinal);
    }

    [Theory]

    [InlineData(ErrorIds.UnlistedCase, "NoSuchRow", "Ref<Town> In", "shop.Users.Put(User(1, Ref.To<Town>(1)))", "")]
    [InlineData(ErrorIds.TypeMismatch, "NoSuchRow", "Ref<Town> In", "shop.Towns.Put(Town(1))", "    NoSuchRow => throw \"a\"\n")]
    [InlineData(ErrorIds.UnlistedCase, "StillUsed", "Ref<Town>? In", "shop.Towns.Delete(1)", "")]
    [InlineData(ErrorIds.TypeMismatch, "StillUsed", "Ref<Town> In", "shop.Users.Delete(1)", "    StillUsed => throw \"a\"\n")]
    public void A_call_of_a_table_has_the_cases_that_a_Ref_of_the_rows_makes_possible(string id, string name, string field, string call, string arm)
    {
        var error = SaidOf($"data Town([Key] int Id)\ndata User([Key] int Id, {field})\ndata Shop(Table<int, User> Users, Table<int, Town> Towns)\n\n" +
            "shop = (KurzDb.Open<Shop>(\"a.db\", Plain) else {\n    else => throw \"no store\"\n}).Tables()\n" +
            $"{call} else {{\n{arm}    StoreFailed => throw \"b\"\n    Unsure => throw \"c\"\n}}\n");
        // a case that has no arm is said at the call, and an arm without its case where it stands
        Assert.Contains(error.Split('\n'), l => l.Contains($"start.kz:{(arm.Length == 0 ? 8 : 9)}: {id}: ", StringComparison.Ordinal) && l.Contains($"`{name}`", StringComparison.Ordinal));
    }

    /// <summary>
    /// A program that uses <c>kurzdb</c> from another folder, as the programs of other people do, and what it prints: the forms of a query over its tables, one
    /// of them over two tables and one in a loop, and an <c>update</c> and a <c>delete</c> with the same queries behind them; then a store with a journal and
    /// with blocks, one of which is given up, a copy of it, and a store that is encrypted. Both compilers build and run it.
    /// </summary>
    internal static readonly (string Text, string Prints) BesideKurzdb = ("""
        use kurzdb

        data User([Key] int Id, [Index] int Age, [Index] string City, string Name)
        data Order([Key] int Id, [Index] Ref<User> Buyer, [Index] int Day, int Cents)
        data Shop(Table<int, User> Users, Table<int, Order> Orders)

        void | StoreFailed Asked(Shop shop) {
            print(from u in shop.Users where u.Age > 3 order by u.Age, u.Id select u.Id)
            print(from u in shop.Users where u.City == "Graz" order by u.Id select u.Name)
            print((from u in shop.Users where u.Id == 4 first)?.Name ?? "none")
            print(from o in shop.Orders where o.Day >= 2 order by o.Day descending, o.Id take 2 select o.Cents)
            print(from o in shop.Orders where o.Day >= 1 join u in shop.Users on o.Buyer.Key == u.Id order by o.Id select "{o.Id} {u.Name}")
            for u in from u in shop.Users where u.Age >= 4 order by u.Age, u.Id {
                print("{u.Name} {u.Age}")
            }
        }

        void Filled(Shop shop) {
            for i in 1..8 {
                shop.Users.Put(User(i, 2 + i % 4, i % 2 == 0 ? "Graz" : "Linz", "n{i}")) else { else => throw "user" }
            }
            for i in 1..6 {
                shop.Orders.Put(Order(i, Ref.To<User>(1 + i % 3), i % 4, i * 100)) else { else => throw "order" }
            }
        }

        data Account([Key] int Id, [Unique] string Name, [Index] long Cents)
        data Moved(int From, int To, long Cents)
        data Bank(Table<int, Account> Accounts, Journal<Moved> Moves)

        // a class of the program with members named as types of the package and of its own
        class Desk(Store<Bank> Store, Moved Moved) {
            pub string Last() => "{Moved.Cents} {Moved(1, 2, 7).Cents}"

            pub long | StoreFailed Total() => Store.Begin().Read(b => from a in b.Accounts.Scan() sum a.Cents)
        }

        Store<Bank> Opened(string path, Secret<Bytes> | Plain key) => KurzDb.Open<Bank>(path, key) else { else => throw "no store" }

        void Filled(Store<Bank> store) {
            bank = store.Tables()
            for i in 1..3 {
                bank.Accounts.Insert(Account(i, "n{i}", 100L * long(i))) else { else => throw "insert" }
            }
        }

        string Move(Store<Bank> store, int from, int to, long cents) {
            store.Begin().Write(b => {
                one = b.Accounts.Get(from)
                two = b.Accounts.Get(to)
                if one == null || two == null || one.Cents < cents {
                    return GivenUp
                }

                b.Accounts.Put(one with { Cents = one.Cents - cents }) else { Taken => return GivenUp }
                b.Accounts.Put(two with { Cents = two.Cents + cents }) else { Taken => return GivenUp }
                b.Moves.Add(Moved(from, to, cents))
                return 0
            }) else {
                GivenUp => return "given up"
                else => return "failed"
            }
            return "moved"
        }

        store = KurzDb.Open<Shop>("rows.db", Plain) else { else => throw "no store" }
        shop = store.Tables()
        Filled(shop)
        Asked(shop) else { else => throw "read" }
        older = (from u in shop.Users where u.City == "Graz" update u with { Age = u.Age + 10 }) else { else => throw "update" }
        gone = (from o in shop.Orders where o.Day == 1 delete) else { else => throw "delete" }
        print("{older} {gone}")
        Asked(shop) else { else => throw "read again" }

        held = Opened("bank.db", Plain)
        Filled(held)
        print(Move(held, 3, 1, 250L))
        print(Move(held, 3, 1, 250L))
        ours = held.Tables()
        print((from a in ours.Accounts where a.Cents >= 100L order by a.Cents descending select "{a.Name} {a.Cents}") else { else => throw "read" })
        print((from a in ours.Accounts where a.Name == "n2" first) else { else => throw "read" })
        moves = ours.Moves.From(0) else { else => throw "journal" }
        for m in moves {
            print("{m.Number} {m.Value}")
        }
        total = Desk(held, Moved(3, 1, 250L)).Total() else { else => throw "total" }
        print(total)
        print(Desk(held, Moved(3, 1, 250L)).Last())
        print(match ours.Accounts.Insert(Account(9, "n1", 0L)) {
            Taken t => "taken {t.Field}"
            bool b => "in {b}"
            else => "failed"
        })
        held.CopyTo("copy.db", Plain) else { else => throw "copy" }
        print((from a in Opened("copy.db", Plain).Tables().Accounts where a.Id == 1 select a.Cents) else { else => throw "read the copy" })
        key = SecureRandom.Key(32)
        sealed = Opened("sealed.db", key)
        Filled(sealed)
        print((from a in sealed.Tables().Accounts where a.Cents > 100L count) else { else => -1 })

        """, """
        [2, 6, 3, 7]
        [n2, n4, n6, n8]
        n4
        [300, 200]
        [1 n2, 2 n3, 3 n1, 5 n3, 6 n1]
        n2 4
        n6 4
        n3 5
        n7 5
        4 2
        [3, 7, 4, 8, 2, 6]
        [n2, n4, n6, n8]
        n4
        [300, 200]
        [2 n3, 3 n1, 6 n1]
        n3 5
        n7 5
        n4 12
        n8 12
        n2 14
        n6 14
        moved
        given up
        [n1 350, n2 200]
        Account { Id = 2, Name = n2, Cents = 200 }
        1 Moved { From = 3, To = 1, Cents = 250 }
        600
        250 7
        taken Name
        [350]
        2

        """);

    /// <summary>Writes the program above into a folder with the files of <c>kurzdb</c> in a folder of their own beside it, without its tests.</summary>
    internal static void WriteBesideKurzdb(string folder)
    {
        var package = Directory.CreateDirectory(Path.Combine(folder, "kurzdb")).FullName;
        CopyKurzdbTo(package);
        File.Delete(Path.Combine(package, "project.kz")); // a folder with one is a program of its own
        File.WriteAllText(Path.Combine(folder, "project.kz"), "allow raw\n"); // the grant that the package's own file gives it
        File.WriteAllText(Path.Combine(folder, "main.kz"), BesideKurzdb.Text);
    }

    [Fact]
    public void A_program_in_another_folder_than_kurzdb_asks_and_changes_its_tables()
    {
        // F9, F10, Q10 to Q15: no name that the package keeps to its folder stands in the program's way
        WriteBesideKurzdb(root);
        var (code, output, error) = Processes.Capture(CommandTests.Host, [CommandTests.Dll, "run", root], root, TimeSpan.FromMinutes(5));
        Assert.True(code == 0, output + error);
        Assert.Equal(BesideKurzdb.Prints, output.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    /// <summary>The one line the command writes of a program beside the package that does not build.</summary>
    private string SaidOf(string program, string package = "kurzdb")
    {
        var (code, lines) = BuiltBeside(program, package);
        Assert.Equal(1, code);
        return Assert.Single(lines);
    }

    private (int Code, string[] Lines) BuiltBeside(string program, string package)
    {
        CopyPackage(package, root);
        File.WriteAllText(Path.Combine(root, "start.kz"), program);
        var (code, _, error) = Processes.Capture(CommandTests.Host, [CommandTests.Dll, "build", root], root, TimeSpan.FromMinutes(1));
        return (code, error.Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    /// The actors of kurzdb with callers on four threads, since a test's actors run on one (Y12): eight that add to three rows by four workers, first each
    /// in a chain of its own, then all in the chain of one message, each in the branch that its `send` started, whose calls wait for each other at an actor
    /// as those of chains of their own do (U17, issue K1114). A block that went in twice or was lost shows in the sum of the rows. Then eight with rows of their own, by eight workers, on a disk
    /// whose force takes 20 ms: those that come while it is busy share the next force, so 320 blocks take fewer than half as many.
    /// </summary>
    [Fact]
    public void The_actors_of_kurzdb_take_each_block_once_on_several_threads()
    {
        CopyKurzdb();
        File.WriteAllText(Path.Combine(root, "start.kz"), """
            class NoAdding : Adder {
                pub Bytes | TooFar | OlderRow | Damaged After(Bytes change, Bytes row) => TooFar
            }

            // runs blocks that read and write bytes, as the store's own workers run those of a program
            actor Worker(Keeper Of, int Who, () => Pages | IoError | Damaged | WrongKey | NotEncrypted | KeyNeeded Reads, () => Adder Adds) {
                BlockRunner runs = BlockRunner(Of, Who, Reads, Adds)

                pub Bytes | Unsure | Waits | Stopped | IoError | Damaged Write((Tx) => Bytes | Stopped | IoError | Damaged body, bool force) {
                    mut tx = runs.Begin()
                    while true {
                        given = body(tx) else {
                            Stopped => {
                                tx = runs.Fails(Stopped)
                                continue
                            }
                            IoError e => {
                                tx = runs.Fails(e)
                                continue
                            }
                            Damaged d => {
                                tx = runs.Fails(d)
                                continue
                            }
                        }
                        tx = runs.End(force) else {
                            Through => return given
                        }
                    }
                }
            }

            Bytes | Stopped | IoError | Damaged OneMore(Tx tx, int row) {
                rows = tx.In("t")
                n = KeyFrom<long>(rows.Get(KeyBytes(row)) else {
                    Missing => KeyBytes(0L)
                }) else {
                    NoKey w => throw w.Why
                }
                rows.Put(KeyBytes(row), KeyBytes(n + 1L))
                return KeyBytes(n)
            }

            actor Caller(Worker By, int First, int Rows) {
                mut int wentIn = 0
                mut bool done = false

                pub void Go(int count) {
                    pause = Pause()
                    mut i = 0
                    while i < count {
                        row = First + i % Rows
                        // one that comes back after its pauses can find the store busy with others again and again
                        By.Write(tx => OneMore(tx, row), true) within 60s else {
                            Waits => {
                                pause.Once()
                                continue
                            }
                            else => throw "a block failed"
                        }
                        i = i + 1
                        wentIn = wentIn + 1
                    }

                    done = true
                }

                pub bool Done() => done

                pub int WentIn() => wentIn
            }

            actor Starter(List<Caller> All) {
                pub void Go(int count) {
                    for c in All {
                        send c.Go(count)
                    }
                }
            }

            // Waits for all of them and gives how many blocks went in.
            int WentIn(List<Caller> callers) {
                mut wentIn = 0
                for c in callers {
                    // a caller that is at work answers once it is done, and where no force is shared that takes longer than the time a call has
                    mut done = false
                    while !done {
                        Environment.Sleep(5ms)
                        done = c.Done() within 25s
                    }

                    wentIn = wentIn + c.WentIn()
                }

                return wentIn
            }

            actor ForceTally {
                mut int count = 0

                pub void One() {
                    count = count + 1
                }

                pub int Count() => count
            }

            class SlowDisk(Disk On, ForceTally Of) : Disk {
                pub Bytes | IoError Read(long at, int count) => On.Read(at, count)

                pub void | IoError Write(long at, Bytes bytes) {
                    On.Write(at, bytes)
                }

                pub void | IoError Force() {
                    Of.One()
                    Environment.Sleep(20ms)
                    On.Force()
                }

                pub long | IoError Size() => On.Size()

                pub void | IoError Cut(long at) {
                    On.Cut(at)
                }
            }

            string Shared(string path) {
                forces = spawn ForceTally()
                keeper = spawn Keeper(() => {
                    pages = Pages(SlowDisk(FileAt(path, UsualPage()), forces), UsualPage())
                    pages.Open()
                    return pages
                }, () => NoAdding())
                keeper.Open() else {
                    else => throw "the store does not open"
                }
                mut callers = List<Caller>()
                for who in 0..<8 {
                    callers.Add(spawn Caller(spawn Worker(keeper, who, () => Reading(path), () => NoAdding()), 10 * who, 10))
                }

                before = forces.Count()
                for c in callers {
                    send c.Go(40)
                }

                wentIn = WentIn(callers)
                taken = forces.Count() - before
                return "{wentIn} went in, {(taken >= 40 && taken < 160 ? "in shared forces" : "in {taken} forces")}"
            }

            string Ran(string path, bool oneChain) {
                keeper = spawn Keeper(() => {
                    pages = Pages(FileAt(path, UsualPage()), UsualPage())
                    pages.Open()
                    return pages
                }, () => NoAdding())
                keeper.Open() else {
                    else => throw "the store does not open"
                }
                mut callers = List<Caller>()
                // each worker of a keeper has a number of its own
                mut last = spawn Worker(keeper, 4, () => Reading(path), () => NoAdding())
                for who in 0..<4 {
                    last = spawn Worker(keeper, who, () => Reading(path), () => NoAdding())
                    callers.Add(spawn Caller(last, 0, 3))
                    callers.Add(spawn Caller(last, 0, 3))
                }

                if oneChain {
                    starter = spawn Starter(callers)
                    send starter.Go(40) // a call would give all of them its time limit
                } else {
                    for c in callers {
                        send c.Go(40)
                    }
                }

                wentIn = WentIn(callers)
                sum = last.Write(tx => Sum(tx), false) else {
                    else => throw "the rows are not read"
                }
                n = KeyFrom<long>(sum) else {
                    NoKey w => throw w.Why
                }
                return "{wentIn} went in, {n} in the rows"
            }

            Pages | IoError | Damaged | WrongKey | NotEncrypted | KeyNeeded Reading(string path) {
                pages = Pages(FileToRead(path), UsualPage())
                pages.OpenToRead(Plain)
                return pages
            }

            Bytes | Stopped | IoError | Damaged Sum(Tx tx) {
                mut sum = 0L
                for row in 0..<3 {
                    sum = sum + (KeyFrom<long>(tx.In("t").Get(KeyBytes(row)) else {
                        Missing => throw "no row"
                    }) else {
                        NoKey w => throw w.Why
                    })
                }

                return KeyBytes(sum)
            }

            print(Ran("own.db", false))
            print(Ran("one.db", true))
            print(Shared("shared.db"))

            """);
        var (code, output, error) = Processes.Capture(
            CommandTests.Host, [CommandTests.Dll, "run", "--release", root], root, TimeSpan.FromMinutes(2), new Dictionary<string, string?> { ["KURZ_THREADS"] = "4" });
        Assert.True(code == 0, output + error);
        Assert.Equal("320 went in, 320 in the rows\n320 went in, 320 in the rows\n320 went in, in shared forces\n", output.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    /// <summary>
    /// What a program has of kurzdb: a type that lists two tables, a store of it in a file, and eight actors on four threads that each count in three rows they
    /// share, a block each time, and put a row of their own beside it by a call outside of a block. First each in a chain of its own, then all in the chain of
    /// one message. A block that went in twice or was lost shows in the sum, and a call that was lost in the count of the rows.
    /// </summary>
    [Fact]
    public void The_store_of_kurzdb_takes_each_block_and_each_call_once_on_several_threads()
    {
        CopyKurzdb();
        File.WriteAllText(Path.Combine(root, "start.kz"), """
            data Count([Key] int Row, long N)
            data Shop(Table<int, Count> Counts, Table<int, Count> Own)

            // Counts in three rows that all callers share, in blocks, and writes a row of its own beside each, in a call of its own.
            actor Caller(Store<Shop> Of, int Who) {
                mut int wentIn = 0
                mut bool done = false

                pub void Go(int count) {
                    shop = Of.Tables()
                    for i in 0..<count {
                        row = i % 3
                        Of.Begin().Write(tx => {
                            n = tx.Counts.Get(row)?.N ?? 0L
                            tx.Counts.Put(Count(row, n + 1L))
                            return n
                        }) within 60s else {
                            else => throw "a block failed"
                        }
                        shop.Own.Put(Count(Who * 1000 + i, long(i))) else {
                            else => throw "a row failed"
                        }
                        wentIn = wentIn + 1
                    }

                    done = true
                }

                pub bool Done() => done

                pub int WentIn() => wentIn
            }

            actor Starter(List<Caller> All) {
                pub void Go(int count) {
                    for c in All {
                        send c.Go(count)
                    }
                }
            }

            string Ran(string path, bool oneChain) {
                store = KurzDb.Open<Shop>(path, Plain) else {
                    else => throw "the store does not open"
                }
                mut callers = List<Caller>()
                for who in 0..<8 {
                    callers.Add(spawn Caller(store, who))
                }

                if oneChain {
                    starter = spawn Starter(callers)
                    send starter.Go(40) // a call would give all of them its time limit
                } else {
                    for c in callers {
                        send c.Go(40)
                    }
                }

                mut wentIn = 0
                for c in callers {
                    mut done = false
                    while !done {
                        Environment.Sleep(5ms)
                        done = c.Done() within 25s
                    }

                    wentIn = wentIn + c.WentIn()
                }

                return store.Begin().Read(s => {
                    mut sum = 0L
                    for c in s.Counts.Range(0, 3) {
                        sum = sum + c.N
                    }

                    return "{wentIn} went in, {sum} in the rows, {s.Own.Range(0, 8000).Count} of their own"
                }) else {
                    StoreFailed f => f.Why
                }
            }

            print(Ran("own.db", false))
            print(Ran("one.db", true))

            """);
        var (code, output, error) = Processes.Capture(
            CommandTests.Host, [CommandTests.Dll, "run", "--release", root], root, TimeSpan.FromMinutes(2), new Dictionary<string, string?> { ["KURZ_THREADS"] = "4" });
        Assert.True(code == 0, output + error);
        const string Each = "320 went in, 320 in the rows, 320 of their own\n";
        Assert.Equal(Each + Each, output.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    [Fact]
    public void A_program_in_another_folder_marks_its_fields_and_asks_the_tables_of_kurzdb()
    {
        // the marks and what the compiler writes for a query are used there, and the tests of the package stand in its own folder
        var package = Directory.CreateDirectory(Path.Combine(root, "kurzdb")).FullName;
        CopyKurzdb(package);
        File.Move(Path.Combine(package, "project.kz"), Path.Combine(root, "project.kz"));
        File.WriteAllText(Path.Combine(root, "start.kz"), """
            use kurzdb

            data User([Key] int Id, [Unique] string Email, [Index] int Age, string Name)
            data Order([Key] int Id, Ref<User> Buyer, int Total)
            data Shop(Table<int, User> Users, Table<int, Order> Orders)

            void | StoreFailed Asks(Shop shop) {
                ann = from u in shop.Users where u.Email == "ann@x" first
                young = from u in shop.Users where u.Age < 30 order by u.Age take 10
                spent = from o in shop.Orders where o.Buyer.Key == 2 sum o.Total
                named = from u in shop.Users.Scan() where u.Name == "Bob" count
                byAge = from u in shop.Users.By(u => u.Age) where u.Age > 20 && u.Id > 1 select u.Name
                both = from o in shop.Orders.Scan() join u in shop.Users on o.Buyer.Key == u.Id where o.Total > 5 order by o.Id select "{u.Name} {o.Total}"
                print("{ann?.Name ?? "nobody"} {young.Count} {spent} {named} {byAge.Count} {string.Join(", ", both)}")
                mut sum = 0
                for u in from u in shop.Users where u.Age >= 20 order by u.Age {
                    sum = sum + u.Age
                }

                print("{sum}")
            }

            void | StoreFailed Runs(Store<Shop> of) {
                shop = of.Tables()
                for u in [User(1, "ann@x", 25, "Ann"), User(2, "bob@x", 31, "Bob"), User(3, "eve@x", 19, "Eve")] {
                    shop.Users.Put(u) else {
                        Taken t => throw t.Field
                        Unsure => throw "nobody knows"
                        StoreFailed f => return f
                    }
                }

                for o in [Order(1, Ref.To<User>(2), 7), Order(2, Ref.To<User>(2), 4), Order(3, Ref.To<User>(1), 9)] {
                    shop.Orders.Put(o) else {
                        NoSuchRow => throw "no buyer"
                        Unsure => throw "nobody knows"
                        StoreFailed f => return f
                    }
                }

                Asks(shop)
            }

            store = KurzDb.Open<Shop>("a.db", Plain) else {
                else => throw "no store"
            }
            Runs(store) else {
                StoreFailed f => throw f.Why
            }

            """);
        var (code, output, error) = Processes.Capture(CommandTests.Host, [CommandTests.Dll, "run", root], root, TimeSpan.FromMinutes(2));
        Assert.True(code == 0, output + error);
        Assert.Equal("Ann 2 11 1 1 Bob 7, Ann 9\n56\n", output.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Table<int, Person> People, int Count", "Shop", "int is no table: ")]
    [InlineData("Table<int, Person> People, Person Boss", "Shop", "Person is no table: ")]
    [InlineData("Table<int, Person> People, Label Name", "Shop", "Label is no table: ")]
    [InlineData("Table<int, int> Numbers", "Shop", "int is no row: ")]
    [InlineData("Table<int, Person> People", "string", "string lists no tables: ")]
    [InlineData("Table<string, Person> People", "Shop", "the key of Person is no string, ")]
    [InlineData("Table<int, NoKeyed> People", "Shop", "NoKeyed has no key: ")]
    [InlineData("Table<int, TwoKeyed> People", "Shop", "TwoKeyed has more than one [Key]: ")]
    [InlineData("Journal<int> Numbers", "Shop", "int is no value of a journal: ")]
    [InlineData("Table<int, Scored> People", "Shop", "Scored has a mark on a field of the type double, which no index holds: ")]
    [InlineData("Table<int, Tagged> People", "Shop", "Tagged has a mark on a field of the type List<int>, which no index holds: ")]
    [InlineData("Table<int, KeyUnique> People", "Shop", "KeyUnique has [Unique] on Id, which is its key: ")]
    [InlineData("Table<int, KeyIndex> People", "Shop", "KeyIndex has [Index] on Id, which is its key: ")]
    [InlineData("Table<int, Both> People", "Shop", "Both has [Unique] and [Index] on Name: ")]
    public void A_type_that_lists_no_tables_of_kurzdb_is_refused_where_the_program_is_built(string fields, string opened, string said)
    {
        CopyKurzdb();
        const string Types = "data Person([Key] int Id, string Name)\ndata NoKeyed(int Id)\ndata TwoKeyed([Key] int Id, [Key] int Other)\ndata Label(string Name)\n"
            + "data Scored([Key] int Id, [Index] double Score)\ndata Tagged([Key] int Id, [Unique] List<int> Marks)\ndata KeyUnique([Key, Unique] int Id)\n"
            + "data KeyIndex([Key, Index] int Id)\ndata Both([Key] int Id, [Unique, Index] string Name)\n";
        File.WriteAllText(
            Path.Combine(root, "start.kz"), $"{Types}data Shop({fields})\n\nKurzDb.Open<{opened}>(\"a.db\", Plain) else {{\n    else => throw \"none\"\n}}\n");
        var (code, _, error) = Processes.Capture(CommandTests.Host, [CommandTests.Dll, "build", root], root, TimeSpan.FromMinutes(1));
        Assert.Equal(1, code);
        var line = Assert.Single(error.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains($"start.kz:12: const-assert-failed: `KurzDb.Open<{opened}>`: {said}", line, StringComparison.Ordinal);
    }

    [Fact]
    public void A_put_of_kurzdb_has_the_case_of_a_value_that_is_taken_only_where_the_row_has_a_unique_field()
    {
        CopyKurzdb();
        File.WriteAllText(
            Path.Combine(root, "start.kz"),
            """
            data Person([Key] int Id, [Unique] string Mail)
            data Product([Key] int Id, string Name)
            data Shop(Table<int, Person> People, Table<int, Product> Products)

            store = KurzDb.Open<Shop>("a.db", Plain) else {
                else => throw "none"
            }
            shop = store.Tables()
            shop.People.Put(Person(1, "ann")) else {
                Taken t => throw t.Field
                StoreFailed => throw "none"
                Unsure => throw "none"
            }
            shop.People.Put(Person(1, "ann")) else {
                StoreFailed => throw "none"
                Unsure => throw "none"
            }
            shop.Products.Insert(Product(1, "tea")) else {
                Taken t => throw t.Field
                StoreFailed => throw "none"
                Unsure => throw "none"
            }

            """);
        var (code, _, error) = Processes.Capture(CommandTests.Host, [CommandTests.Dll, "build", root], root, TimeSpan.FromMinutes(1));
        Assert.Equal(1, code);
        var lines = error.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        Assert.Contains(lines, l => l.Contains("start.kz:14: unlisted-case: ", StringComparison.Ordinal) && l.Contains("Taken", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains("start.kz:19: type-mismatch: ", StringComparison.Ordinal) && l.Contains("Taken", StringComparison.Ordinal));
    }

    [Fact]
    public void A_block_that_uses_the_tables_from_outside_of_it_is_refused_where_the_program_is_built()
    {
        CopyKurzdb();
        const string Program = """
            data Person([Key] int Id, string Name)
            data Shop(Table<int, Person> People)

            void | Misfit | StoreFailed | WrongKey | NotEncrypted | KeyNeeded | Unsure | GivenUp Go() {
                store = KurzDb.Open<Shop>("a.db", Plain)
                shop = store.Tables()
                shop.People.Delete(1)
                store.Begin().Write(tx => {
                    PLACE.People.Put(Person(1, "Ann"))
                    return true
                })
            }

            Go() else {
                else => throw "none"
            }

            """;
        // F19: the tables that the block was handed, those that it took with it, which cannot cross to its worker either (U12), and those that it asks the store for
        foreach (var (place, ids) in new (string, string[])[] { ("tx", []), ("shop", ["not-pure", "send-needs-word"]), ("store.Tables()", ["not-pure"]) })
        {
            File.WriteAllText(Path.Combine(root, "start.kz"), Program.Replace("PLACE", place, StringComparison.Ordinal));
            var (code, _, error) = Processes.Capture(CommandTests.Host, [CommandTests.Dll, "build", root], root, TimeSpan.FromMinutes(1));
            Assert.True(code == (ids.Length > 0 ? 1 : 0), error);
            var lines = error.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(ids.Length, lines.Length);
            Assert.All(ids, id => Assert.Contains(lines, l => l.Contains($": {id}: ", StringComparison.Ordinal)));
            Assert.Equal(ids.Contains("not-pure"), lines.Any(l => l.Contains("start.kz:9: not-pure: ", StringComparison.Ordinal) && l.Contains("`Table<int, Person>.Put`", StringComparison.Ordinal)));
        }
    }

    [Theory]
    [InlineData("None", "Person has no field with NoneAttribute: ")]
    [InlineData("Twice", "Person has more than one field with TwiceAttribute: ")]
    [InlineData("Id", "the field of Person with IdAttribute is its key, ")]
    [InlineData("Name", "the field of Person with NameAttribute is of the type string: ")]
    [InlineData("Rank", "the field of Person with RankAttribute has an index, ")]
    public void A_field_that_an_Add_of_kurzdb_cannot_change_is_refused_where_the_program_is_built(string mark, string said)
    {
        CopyKurzdb();
        const string Marks = "data NoneAttribute : Attribute\ndata TwiceAttribute : Attribute\ndata IdAttribute : Attribute\ndata NameAttribute : Attribute\ndata RankAttribute : Attribute\n";
        const string Types = "data Person([Key, Id] int Id, [Twice] int Coins, [Twice] int Debts, [Name] string Name, [Rank, Index] int Rank)\ndata Shop(Table<int, Person> People)\n";
        File.WriteAllText(
            Path.Combine(root, "start.kz"),
            $"{Marks}{Types}\nstore = KurzDb.Open<Shop>(\"a.db\", Plain) else {{\n    else => throw \"none\"\n}}\nstore.Tables().People.Add<{mark}Attribute>(1, 1) else {{\n    else => throw \"none\"\n}}\n");
        var (code, _, error) = Processes.Capture(CommandTests.Host, [CommandTests.Dll, "build", root], root, TimeSpan.FromMinutes(1));
        Assert.Equal(1, code);
        var line = Assert.Single(error.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains($"start.kz:12: const-assert-failed: `Table<int, Person>.Add<{mark}Attribute>`: {said}", line, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("tx.Gone.CutBefore(1)", "`Journal.CutBefore`")]
    [InlineData("store.Compact()", "`Store.Compact`")]
    public void A_call_of_kurzdb_that_is_no_part_of_a_block_is_refused_in_one_where_the_program_is_built(string call, string named)
    {
        // F19: neither says `vouch pure`, so nothing is left that a run of the program could meet
        CopyKurzdb();
        File.WriteAllText(
            Path.Combine(root, "start.kz"),
            $"data Person([Key] int Id)\ndata Shop(Table<int, Person> People, Journal<Person> Gone)\n\nstore = KurzDb.Open<Shop>(\"a.db\", Plain) else {{\n    else => throw \"none\"\n}}\nstore.Begin().Write(tx => {{\n    {call}\n    return 0\n}}) else {{\n    else => throw \"none\"\n}}\n");
        var (code, _, error) = Processes.Capture(CommandTests.Host, [CommandTests.Dll, "build", root], root, TimeSpan.FromMinutes(1));
        Assert.Equal(1, code);
        var line = Assert.Single(error.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("start.kz:8: not-pure: ", line, StringComparison.Ordinal);
        Assert.Contains(named, line, StringComparison.Ordinal);
    }

    /// <summary>
    /// What the package <c>json</c> refuses while the program compiles (design record, section 12, issue 22): a type that a document has no form for, one that a read could not
    /// give back, and one whose document would say two things at one place. Each at the call, which is the last line of the program, and each once.
    /// </summary>
    [Theory]
    [InlineData("class Box(int N)", "print(Json.Write(Box(1)))", "Json.Write<Box, JsonKeys.AsWritten>", "a document has no form for the type `Box`")]
    [InlineData("class Box(int N)\ndata Held(List<Box?> All)", "Json.Parse<Held>(\"1\") else { else => throw \"a\" }", "Json.Parse<Held, JsonKeys.AsWritten>", "a document has no form for the type `Box`")]
    [InlineData("data Calls((int) => int Of)", "print(Json.Write(Calls(n => n)))", "Json.Write<Calls, JsonKeys.AsWritten>", "a document has no form for the type `(int) => int`")]
    [InlineData("", "print(Json.Write(instant.Now))", "Json.Write<instant, JsonKeys.AsWritten>", "a document has no form for the type `instant`")]
    [InlineData("data Held(int* Of)", "Json.Parse<Held>(\"1\") else { else => throw \"a\" }", "Json.Parse<Held, JsonKeys.AsWritten>", "a document has no form for the type `int*`")]
    [InlineData("data Held(File Of)", "Json.Parse<Held>(\"1\") else { else => throw \"a\" }", "Json.Parse<Held, JsonKeys.AsWritten>", "a document has no form for the type `File`")]
    [InlineData("data Long(longduration Of)", "print(Json.Write(Long(1s)))", "Json.Write<Long, JsonKeys.AsWritten>", "a document has no form for the type `longduration`")]
    [InlineData("data Seen(int N) {\n    pub int Twice = N * 2\n}", "print(Json.Write(Seen(1)))", "Json.Write<Seen, JsonKeys.AsWritten>", "`Seen` has a field in its body, ")]
    [InlineData("data Seen(int N) {\n    pub int Twice = N * 2\n}", "Json.Parse<Seen>(\"1\") else { else => throw \"a\" }", "Json.Parse<Seen, JsonKeys.AsWritten>", "`Seen` has a field in its body, ")]
    [InlineData("data Wide([DataValue] int N, int M)", "print(Json.Write(Wide(1, 2)))", "Json.Write<Wide, JsonKeys.AsWritten>", "`Wide` has another field beside the one with `[DataValue]`, ")]
    [InlineData("data Maybe([DataValue] int? N)", "print(Json.Write(Maybe(1)))", "Json.Write<Maybe, JsonKeys.AsWritten>", "the field of `Maybe` with `[DataValue]` has the type `int?`, ")]
    [InlineData("data Maybe([DataValue] int? N)", "Json.Parse<Maybe>(\"1\") else { else => throw \"a\" }", "Json.Parse<Maybe, JsonKeys.AsWritten>", "the field of `Maybe` with `[DataValue]` has the type `int?`, ")]
    [InlineData("data U(int UserId, int UserID)", "print(Json.Write<U, JsonKeys.SnakeCase>(U(1, 2)))", "Json.Write<U, JsonKeys.SnakeCase>", "`U.UserID` and `U.UserId` both read the key `user_id` under `SnakeCase`")]
    [InlineData("data U(int UserId, [DataId(Name: \"user_id\")] int Other)", "Json.Parse<U, JsonKeys.SnakeCase>(\"1\") else { else => throw \"a\" }", "Json.Parse<U, JsonKeys.SnakeCase>", "`U.Other` and `U.UserId` both read the key `user_id` under `SnakeCase`")]
    [InlineData("union Both(int, double)\nBoth both = 1", "print(Json.Write(both))", "Json.Write<Both, JsonKeys.AsWritten>", "two cases of `Both` are written as the same kind of value, ")]
    [InlineData("union Few(int, string)\nunion More(Few, bool)", "Json.Parse<More>(\"1\") else { else => throw \"a\" }", "Json.Parse<More, JsonKeys.AsWritten>", "a document has no form of its own for a case of `More`")]
    [InlineData("", "Json.Parse<Map<double, int>>(\"1\") else { else => throw \"a\" }", "Json.Parse<Map<double, int>, JsonKeys.AsWritten>", "the type `double` is no key of an object: ")]
    [InlineData("data Point(int X, int Y)", "print(Json.Write(Map<Point, int>()))", "Json.Write<Map<Point, int>, JsonKeys.AsWritten>", "the type `Point` is no key of an object: ")]
    [InlineData("enum E { A, [DataId(Name: \"A\")] B }", "print(Json.Write(E.A))", "Json.Write<E, JsonKeys.AsWritten>", "two values of `E` have one name in a document: ")]
    [InlineData("data A(int X)\ndata B(int X)\nunion U(A, [DataId(Name: \"A\")] B)", "Json.Parse<U>(\"1\") else { else => throw \"a\" }", "Json.Parse<U, JsonKeys.AsWritten>", "two cases of `U` have one tag in a document: ")]
    public void A_type_that_a_document_has_no_form_for_is_refused_where_the_program_is_built(string types, string call, string copy, string said)
    {
        var (program, wanted) = Refused(types, call, copy, said);
        Assert.Contains(wanted, SaidOf(program, "json"), StringComparison.Ordinal);
    }

    private static (string Program, string Said) Refused(string types, string call, string copy, string said)
    {
        var program = types.Length == 0 ? call : $"{types}\n{call}";
        return (program + "\n", $"start.kz:{program.Count(c => c == '\n') + 1}: const-assert-failed: `{copy}`: {said}");
    }

    /// <summary>The programs of the two tests around this line, with what both compilers say: a secret is refused by the compiler written in Kurz too.</summary>
    internal static List<(string Program, string Said)> RefusedBesideJson()
    {
        static IEnumerable<string[]> Rows(string test) =>
            typeof(PackageTests).GetMethod(test)!.GetCustomAttributes(typeof(InlineDataAttribute), false).Cast<InlineDataAttribute>().Select(a => a.GetData(null!).Single().Cast<string>().ToArray());

        return [
            .. Rows(nameof(A_type_that_a_document_has_no_form_for_is_refused_where_the_program_is_built)).Select(r => Refused(r[0], r[1], r[2], r[3])),
            .. Rows(nameof(A_secret_and_the_error_of_the_read_itself_stand_in_no_document)).Select(r => (r[0] + "\n", r[1]))];
    }

    /// <summary>T33 names no kind for an actor and a vector, so that the package's own lines are <c>not supported</c> for them beside the error at the call.</summary>
    [Theory]
    [InlineData("actor Counter(int N) {\n    pub int Get() => N\n}\ndata Held(Counter Of)\nJson.Parse<Held>(\"1\") else { else => throw \"a\" }\n", "start.kz:5: const-assert-failed: `Json.Parse<Held, JsonKeys.AsWritten>`: a document has no form for the type `Counter` ")]
    [InlineData("print(Json.Write(Vector128.Create(1, 2, 3, 4)))\n", "start.kz:1: const-assert-failed: `Json.Write<Vector128<int>, JsonKeys.AsWritten>`: a document has no form for the type `Vector128<int>` ")]
    public void A_type_that_has_no_kind_is_refused_at_the_call_too(string program, string said)
    {
        var (code, lines) = BuiltBeside(program, "json");
        Assert.Equal(1, code);
        Assert.Single(lines, line => line.Contains(said, StringComparison.Ordinal));
    }

    /// <summary>The names of an <c>enum</c> have an assert for each value, whose steps (T37) grow with the count of the values and not with its square.</summary>
    [Fact]
    public void The_names_of_an_enum_of_400_values_are_held_apart()
    {
        static string Program(string last) =>
            $"enum E {{ {string.Join(", ", Enumerable.Range(0, 400).Select(i => i % 2 == 0 ? $"Value{i}" : $"[DataId(Name: \"{(i == 399 ? last : $"name_{i}")}\")] Value{i}"))} }}\nprint(Json.Write(E.Value1))\n";

        Assert.Contains("start.kz:2: const-assert-failed: `Json.Write<E, JsonKeys.AsWritten>`: two values of `E` have one name in a document: ", SaidOf(Program("Value0"), "json"), StringComparison.Ordinal);
        Assert.Equal(0, BuiltBeside(Program("name_399"), "json").Code);
    }

    [Theory]
    [InlineData("data User(string Name, Secret<string> Key)\nprint(Json.Write(User(\"a\", Secret(\"b\"))))", "start.kz:2: secret-logged: `Json.Write<User, JsonKeys.AsWritten>`: `User` holds a secret, ")]
    [InlineData("data User(string Name, Secret<string> Key)\nJson.Parse<User>(\"1\") else { else => throw \"a\" }", "start.kz:2: secret-logged: `Json.Parse<User, JsonKeys.AsWritten>`: `User` holds a secret, ")]
    [InlineData("print(Json.Write(Secret(\"b\")))", "start.kz:1: secret-logged: `Json.Write<Secret<string>, JsonKeys.AsWritten>`: `Secret<string>` is a secret, ")]
    [InlineData("Json.Parse<int | JsonError>(\"1\") else { else => throw \"a\" }", "start.kz:1: type-mismatch: `JsonError` is a case of this call's success, ")]
    public void A_secret_and_the_error_of_the_read_itself_stand_in_no_document(string program, string said) =>
        Assert.Contains(said, SaidOf(program + "\n", "json"), StringComparison.Ordinal); // one line: each of the package's functions that asks a secret's type for its fields would be refused

    /// <summary>A program in another folder than <c>json</c>, with what it prints. Both compilers build and run it.</summary>
    internal static readonly (string Text, string Prints) BesideJson = (""""
        use json

        enum State { Open, [DataId(Name: "in_progress")] InProgress, Done }
        data UserId([DataValue] long Value)
        data Issue(int Number, string Title, State State, UserId Author, timestamp CreatedAt, List<string> Labels, string? Body)
        data Opened(Issue Issue, string Action)
        data Closed(Issue Issue, timestamp At)
        union Event(Opened, Closed)

        text = "\{'number': 7, 'title': 'A text', 'state': 'in_progress', 'author': 5, 'created_at': '2026-10-28T11:30:00+02:00', 'labels': ['a', 'b']}".Replace("'", "\"")
        issue = Json.Parse<Issue, JsonKeys.SnakeCase>(text) else {
            JsonError e => throw e.Text()
            Invalid => throw "invalid"
        }
        print(issue)
        Event event = Opened(issue, "opened")
        print(Json.Write<Event, JsonKeys.SnakeCase>(event))
        match Json.Parse<Issue, JsonKeys.SnakeCase>(text.Replace("\"title\": \"A text\", ", "")) {
            JsonError e => print(e.Text())
            Invalid => print("invalid")
            Issue read => print(read)
        }

        """",
        "Issue { Number = 7, Title = A text, State = InProgress, Author = UserId { Value = 5 }, CreatedAt = 2026-10-28T09:30:00Z, Labels = [a, b], Body = null }\n"
        + "{\"$type\":\"Opened\",\"issue\":{\"number\":7,\"title\":\"A text\",\"state\":\"in_progress\",\"author\":5,\"created_at\":\"2026-10-28T09:30:00Z\",\"labels\":[\"a\",\"b\"],\"body\":null},\"action\":\"opened\"}\n"
        + "missing key: $.title at 114\n");

    /// <summary>Writes the program above into a folder with the files of <c>json</c> in a folder of their own beside it, without its tests.</summary>
    internal static void WriteBesideJson(string folder)
    {
        var package = Directory.CreateDirectory(Path.Combine(folder, "json")).FullName;
        CopyPackage("json", package);
        File.Move(Path.Combine(package, "project.kz"), Path.Combine(folder, "project.kz")); // a folder with one is a program of its own
        File.WriteAllText(Path.Combine(folder, "start.kz"), BesideJson.Text);
    }

    [Fact]
    public void A_program_in_another_folder_reads_and_writes_its_own_types_by_json()
    {
        WriteBesideJson(root);
        var (code, output, error) = Processes.Capture(CommandTests.Host, [CommandTests.Dll, "run", root], root, TimeSpan.FromMinutes(2));
        Assert.True(code == 0, output + error);
        Assert.Equal(BesideJson.Prints, output.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    /// <summary>A package without its tests, in the folder of the test, for a program that uses it.</summary>
    private void CopyKurzdb(string? folder = null) => CopyKurzdbTo(folder ?? root);

    private static void CopyKurzdbTo(string folder) => CopyPackage("kurzdb", folder);

    internal static void CopyPackage(string name, string folder)
    {
        var package = Directory.EnumerateFiles(Path.Combine(CorpusTests.Root, name)).Where(f => !Path.GetFileName(f).StartsWith("tests-", StringComparison.Ordinal));
        foreach (var file in package)
        {
            File.Copy(file, Path.Combine(folder, Path.GetFileName(file)), overwrite: true);
        }
    }
}
