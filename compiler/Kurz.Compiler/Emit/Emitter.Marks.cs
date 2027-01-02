using System.Globalization;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using PointerType = Kurz.Compiler.Semantics.PointerType;
using UnionType = Kurz.Compiler.Semantics.UnionType;
using VoidType = Kurz.Compiler.Semantics.VoidType;

namespace Kurz.Compiler.Emit;

/// <summary> M3, D16: a copy that code makes, while a <c>mut</c> method or a <c>mut</c> parameter works on a place inside a value, of
/// that value, through an instance that holds it. It keeps the value it was made from, as the copy of a struct does in C#. A value whose
/// parts stand in blocks is copied by one more count of its block, and the place stands inside a block, so that the call marks each
/// block its place stands in, by a bit of the block's count, from its start to the end of its statement (<see cref="HoldBlocks"/>), and
/// a read that keeps such a value takes a copy of a marked block in place of a count (<see cref="Settled"/>). A read on the way to a
/// part of the value keeps nothing and copies nothing (<see cref="EmitPath"/>).
/// </summary>
public sealed partial class Emitter
{
    /// <summary>What a call adds to the count of a block its place stands in, above every count a program reaches; the calls of 2^23 depths fit above it.</summary>
    private const long Mark = 1L << 40;

    /// <summary>
    /// The types of the blocks the calls mark, by <see cref="MarkOf"/>, as the emission before this one found them: a read of a type that
    /// holds none of them tests nothing. None in the first emission of a program, which marks nothing and tests nothing, and finds the
    /// types a call would mark (<see cref="marks"/>) and those of the reads that would test them (<see cref="keeps"/>): only a program
    /// in which the two meet (<see cref="Meets"/>) is emitted once more, with its marks (<see cref="Emit"/>).
    /// </summary>
    private readonly IReadOnlySet<string> marked;

    private readonly HashSet<string> marks = new(StringComparer.Ordinal);

    private readonly Dictionary<string, KurzType> keeps = new(StringComparer.Ordinal);

    /// <summary>The types of the blocks a change that keeps the length is made in, by <see cref="MarkOf"/>, as the first emission finds them (<see cref="ChangesInPlace"/>).</summary>
    private readonly HashSet<string> changes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, bool> markable = new(StringComparer.Ordinal);

    private int markNames;

    /// <summary>
    /// The blocks the places of a call stand in, which the call holds to the end of its statement (<see cref="HoldBlocks"/>). Where the
    /// code it runs can reach an instance, <see cref="Leads"/>, and the emission marks, every block on the way to a place is among them,
    /// and the call marks them; else the block each place stands in alone, and none of <paramref name="around"/>, the way to the list or
    /// the map that holds the block.
    /// </summary>
    private sealed class PlaceBlocks(Lazy<bool> leads, bool marking, List<(string Block, KurzType Type)> blocks, bool around = false)
    {
        public bool Leads => leads.Value;

        public bool Marks => marking && Leads;

        /// <summary>Whether a block on the way is copied only where another value holds it, as for a place passed as <c>mut</c> (M7, issue K646).</summary>
        public bool Shared => !around || Marks;

        public List<(string Block, KurzType Type)> Blocks => blocks;

        /// <summary>The nullable places the places of the call lie in, with no block between them, and which it writes down (<see cref="HoldSteps"/>).</summary>
        public List<(string Place, UnionType Type)> Steps { get; } = [];

        /// <summary>The same blocks, for the way to the list or the map a place stands in, whose own nullable places hold nothing for the call: it holds the list or the map.</summary>
        public PlaceBlocks Around() => new(leads, marking, blocks, around: true);

        /// <summary>Whether the call holds a block on the way, <paramref name="last"/> the one the place stands in.</summary>
        public bool Holds(bool last) => Marks || (last && !around);
    }

    /// <summary>The blocks of a call whose code can reach an instance where <paramref name="leads"/> holds.</summary>
    private PlaceBlocks Blocks(Func<bool> leads) => new(new Lazy<bool>(leads), marked.Count > 0, []);

    /// <summary>
    /// Whether a change this emission found is made in a block of a type one of its calls would mark (<see cref="ChangesInPlace"/>), or a
    /// read it found keeps a value that can hold such a block.
    /// </summary>
    private bool Meets() => marks.Count > 0 && (marks.Overlaps(changes) || keeps.Values.Any(k => HoldsMarked(k, marks, [])));

    /// <summary> Whether a change that keeps the length of a list or a map, the write of an item, of an entry that is there already or of a part of
    /// one, and one of a part of a value in a block of its own, tells the calls that run on a place in the block from its other holders, so that it is
    /// made in the block itself where one value alone holds it beside them: where a call marks blocks of the type. The first emission writes the type
    /// down (<see cref="changes"/>).
    /// </summary>
    private bool ChangesInPlace(KurzType type)
    {
        var name = MarkOf(type);
        if (marked.Count == 0)
        {
            changes.Add(name);
            return false;
        }

        return marked.Contains(name);
    }

    /// <summary>Whether a value beside the one that is changed holds the block of the count, the calls that run on a place in it left out: each of them holds it once, with its mark.</summary>
    private string HeldByOthers(string count)
    {
        var all = fn.Value($"and i64 {count}, {(Mark - 1).ToString(CultureInfo.InvariantCulture)}");
        var calls = fn.Value($"ashr i64 {count}, 40");
        return fn.Value($"icmp ne i64 {fn.Value($"sub i64 {all}, {calls}")}, 1");
    }

    /// <summary>Whether a change that keeps the length copies the block of a list or a map first, one that is there: where another value holds it (M3).</summary>
    private string SharedForChange(string block, KurzType type) =>
        ChangesInPlace(type) ? HeldByOthers(fn.Value($"load i64, ptr {block}")) : fn.Value($"call i1 {StdFunction(type is MapType ? "MapShared" : "ListShared")}(ptr {block})");

    /// <summary>
    /// Issue K888: a count of each block a place of a call stands in, held to the end of the statement, so that a call that replaces the
    /// value the block belongs to writes into a block still alive. It is taken once the call has its last place, since a block with a
    /// second count is copied where a path runs through it (<see cref="OwnDataBlock"/>). Issue K891: of a call whose code can reach an
    /// instance, with the mark that a read of the value tests (<see cref="Settled"/>), which every way out of the statement takes off
    /// before it lets go of the count. The call counts itself on the block of a map too, as a loop over the map does, so that a lookup
    /// in the code it runs moves no entry of it (`MapWalk`, issue K1208).
    /// </summary>
    private void HoldBlocks(PlaceBlocks within)
    {
        foreach (var (block, type) in within.Blocks)
        {
            var walks = type is MapType;
            if (within.Marks)
            {
                AddCount(block, Mark + 1);
            }
            else
            {
                Retain(block, type);
                if (!walks)
                {
                    Temp(block, type);
                    continue;
                }
            }

            if (walks)
            {
                fn.Emit($"call void {StdFunction("MapWalk")}(ptr {block}, i32 1)");
            }

            var name = $"marked#{++markNames}";
            standIns[(fn, name)] = () =>
            {
                if (walks)
                {
                    fn.Emit($"call void {StdFunction("MapWalk")}(ptr {block}, i32 -1)");
                }

                if (within.Marks)
                {
                    AddCount(block, -Mark);
                }

                return block;
            };
            regions[^1].Add((name, type));
        }

        HoldSteps(within);
    }

    /// <summary>Changes the count at the start of a block that a place of a call stands in, one the place alone holds, so none of a constant.</summary>
    private void AddCount(string block, long change) =>
        fn.Emit($"store i64 {fn.Value($"add i64 {fn.Value($"load i64, ptr {block}")}, {change.ToString(CultureInfo.InvariantCulture)}")}, ptr {block}");

    /// <summary>The name a type of a block is marked by: of a data type that of its family, since a field of a base's type holds a derived type's block.</summary>
    private static string MarkOf(KurzType type) => Lower.Mangle(type is DataType data ? Family(data) : type);

    /// <summary>
    /// The value a read gives, kept from the changes of the calls that run (issue K891): of a read through an instance, whose field a
    /// place of a call that runs can stand in, or of a place that `mut` passed, which may be such a field, and of a type that holds a
    /// block some call marks, a value of its own, a temporary of the region, with a copy of each marked block. A variable of the function
    /// itself is reached by no code but its own, which the call it runs holds up, and what a call gives was read by its callee.
    /// </summary>
    private string Settled(Expression e, string value)
    {
        var type = TypeOf(e);
        if (type is not (ListType or MapType or DataType or UnionType) || !Counted(type) || !ReadsInstance(e) || !Markable(type))
        {
            return value;
        }

        if (!Take(value))
        {
            Retain(value, type);
        }

        return Temp(Kept(value, type), type);
    }

    /// <summary>
    /// Whether the expression reads a field of an instance or a place that <c>mut</c> passed, a <c>mut</c> parameter or what a <c>mut</c>
    /// method of a <c>data</c> value runs on, by <c>this</c> or by the name of a field, or a part of the value such a place holds by its
    /// fields, its items and its entries.
    /// </summary>
    private bool ReadsInstance(Expression e)
    {
        while (true)
        {
            switch (e)
            {
                case NameExpression n:
                    return Model.IsImplicitField(n, out _, out var field) ? field is not null : Model.IsVariable(n) && Model.VariableOf(n) is { Kind: VariableKind.Parameter, Mut: true };
                case MemberAccess m when Model.PropertyCallOf(m) is not null || !Model.HasType(m.Target): // a call's value, and a member of a type
                    return false;
                case MemberAccess m:
                    var target = TypeOf(m.Target);
                    if ((target is UnionType union ? Types.NonNull(union) : target) is not DataType)
                    {
                        return (target is UnionType held ? Types.NonNull(held) : target) is ClassType;
                    }

                    e = Unwrap(m.Target);
                    break;
                case ChainValue chained: // N5: what a chain's call is made on
                    e = Unwrap(chained.Of);
                    break;
                case IndexExpression { Index: not RangeExpression } i when TypeOf(i.Target) is ListType or MapType or UnionType:
                    e = Unwrap(i.Target);
                    break;
                default:
                    return false;
            }
        }
    }

    /// <summary>
    /// The value of a path that is read for a part of it, a field, an item, an entry, a count or whether it is <c>null</c>, which keeps
    /// nothing of the value and so copies no marked block (<see cref="Settled"/>).
    /// </summary>
    private string EmitPath(Expression e)
    {
        var read = Unwrap(e);
        return Model.IsCopied(e) || !ReadsInstance(read) || TypeOf(read) is ClassType ? EmitExpression(e) : EmitUncopied(read);
    }

    /// <summary>
    /// The value of a part of what a field of an instance holds, a field, an item, an entry or a count, as a value of its own, for which the
    /// way to it is held no longer than the read (issue K1211): a list held to the end of the statement, or of the loop whose bound is its
    /// count, would have two holders for that time, so that the first write of an item in the loop would copy it (M3), and beside a call that
    /// runs on an item a write would leave the list to that call (<see cref="ChangesInPlace"/>). What an address on the way may lead into
    /// stays with the statement (<see cref="HoldForAddress"/>).
    /// </summary>
    private string EmitPart(Expression e)
    {
        var type = TypeOf(e);
        var value = "";
        InRegion(() =>
        {
            value = EmitExpressionAt(e);
            if (Counted(type) && !Take(value))
            {
                Retain(value, type);
            }

            var way = regions[^1];
            foreach (var held in way.Where(t => addressed.Contains((fn, t.Value))).ToList())
            {
                way.Remove(held);
                regions[^2].Add(held);
            }
        });
        return Read(value, type);
    }

    /// <summary>The loose values that <see cref="HoldForAddress"/> leaves to their statement, each with its function.</summary>
    private readonly HashSet<(IrFunction Function, string Value)> addressed = [];

    /// <summary>
    /// R15: leaves to the statement what an expression that gives an address read and made on its way, the loose values of the region from
    /// <paramref name="first"/> on: the address may lead into a block one of them holds, as a list's <c>Pointer</c> does, and the value of a
    /// larger read may keep the address, <c>Made(h.Buf.Pointer).Root.W</c>, which lets go of its own way as it ends (<see cref="EmitPart"/>).
    /// </summary>
    private void HoldForAddress(int first)
    {
        foreach (var (value, _) in regions[^1].Skip(first))
        {
            if (!standIns.ContainsKey((fn, value)))
            {
                addressed.Add((fn, value));
            }
        }
    }

    /// <summary>
    /// R15 (issue K1281): the region of a branch whose value, of the type <paramref name="given"/>, the code behind the branch reads: a side of a
    /// conditional, an arm, the right side of <c>??</c>, what stands behind <c>?.</c> and the last expression of a keyword's use. What an address
    /// that was read there may lead into goes on to the region around the branch (<see cref="Outlive"/>).
    /// </summary>
    private void InBranch(KurzType given, Action body) => InRegion(() =>
    {
        body();
        Outlive(given, regions.Count - 2);
    });

    /// <summary>
    /// R15: at the end of a branch whose value has the type <paramref name="given"/>, hands what <see cref="HoldForAddress"/> left to the statement on to the region
    /// <paramref name="around"/>, or, where the branch is a guarded function of its own (<see cref="EmitGuarded"/>), whose regions end with it, to the
    /// region around its call. Each value goes into a place of that function which says whether it holds one: it holds none where another way was
    /// taken, and none once its region let go of it, so that a loop can take the statement again. A value that can hold no address leaves nothing
    /// to the statement, so that such a branch lets go of all it read at its end, as any does.
    /// </summary>
    private void Outlive(KurzType given, int around)
    {
        if (fn.Terminated || !Reaches(given, [], addresses: true))
        {
            return;
        }

        var way = regions[^1];
        foreach (var held in way.Where(t => addressed.Contains((fn, t.Value))).ToList())
        {
            way.Remove(held);
            if (around >= 0 && outlived.Contains((fn, held.Value)))
            {
                regions[around].Add(held); // a branch inside this one gave it a place of this function
                continue;
            }

            var (owner, region) = around >= 0 ? (fn, regions[around]) : (outline!.Function, outline.Regions[^1]);
            var place = OutlivedPlace(held.Type);
            var slot = owner.Alloca(place, "outlived", "zeroinitializer");
            var into = slot;
            if (around < 0)
            {
                into = $"%c{Number(outline!.Captures.Count)}";
                outline.Captures.Add((slot, into));
            }

            if (outlived.Contains((fn, held.Value)))
            {
                fn.Emit($"store {place} {fn.Value($"load {place}, ptr {held.Value}")}, ptr {into}");
            }
            else
            {
                fn.Emit($"store i1 true, ptr {into}");
                fn.Emit($"store {Ir(held.Type)} {held.Value}, ptr {fn.Value($"getelementptr {place}, ptr {into}, i32 0, i32 1")}");
            }

            region.Add((slot, held.Type));
            addressed.Add((owner, slot));
            outlived.Add((owner, slot));
            standIns[(owner, slot)] = () =>
            {
                LetGoOfOutlived(slot, held.Type);
                return null;
            };
        }
    }

    /// <summary>The places <see cref="Outlive"/> made, each with its function.</summary>
    private readonly HashSet<(IrFunction Function, string Slot)> outlived = [];

    /// <summary>The IR type of such a place: whether it holds a value, and the value.</summary>
    private string OutlivedPlace(KurzType type) => $"{{ i1, {Ir(type)} }}";

    private void LetGoOfOutlived(string slot, KurzType type)
    {
        var held = fn.Label("outlived");
        var done = fn.Label("ended");
        fn.CondBranch(fn.Value($"load i1, ptr {slot}"), held, done);
        fn.Block(held);
        fn.Emit($"store i1 false, ptr {slot}");
        Release(fn.Value($"load {Ir(type)}, ptr {fn.Value($"getelementptr {OutlivedPlace(type)}, ptr {slot}, i32 0, i32 1")}"), type);
        fn.Branch(done);
        fn.Block(done);
    }

    /// <summary>
    /// The function of the expression under emission in which no code of the program runs (<see cref="Borrows"/>), whose reads of such places take no
    /// count: nothing gives the place another value before the last of them, as nothing changes what Rust borrows.
    /// </summary>
    private IrFunction? borrowing;

    /// <summary>The value of such an expression: with a count of its own where it keeps one, a temporary of the region.</summary>
    private string EmitBorrowed(Expression e)
    {
        borrowing = fn;
        try
        {
            return EmitPart(e);
        }
        finally
        {
            borrowing = null;
        }
    }

    /// <summary>
    /// Whether the expression reads a place through a path or an operator of numbers in which no code of the program runs, and gives a value
    /// without a count, or a part of what a field of an instance holds.
    /// </summary>
    private bool Borrows(Expression e) =>
        e is MemberAccess or IndexExpression or BinaryExpression or UnaryExpression && Model.HasType(e) && (Counted(TypeOf(e)) ? ReadsPart(e, Counted) : true) && RunsNoCode(e);

    /// <summary>
    /// Whether no code of the program runs in the expression, and what it reads is read by the emitted code itself: names, fields, items, entries
    /// whose key is a number, a text or a name of an enum, counts, the operators of numbers, texts and flags, and a test for <c>null</c>. A call, a property, a
    /// <c>weak</c> field, <c>?.</c>, an address and a conditional are none.
    /// </summary>
    private bool RunsNoCode(Expression e)
    {
        e = Unwrap(e);
        if (!Model.HasType(e) || Model.IsCopied(e) || Model.SecretReadOf(e) is not null || Model.PropertyCallOf(e) is not null || TypeOf(e) is PointerType)
        {
            return false;
        }

        if (Model.IsStaticField(e, out var staticField))
        {
            return staticField.First is null; // K20: a first read runs the code of the initial value
        }

        if (Model.TypeOf(e).Constant is not null || e is NullLiteral)
        {
            return true;
        }

        switch (e)
        {
            case ThisExpression:
                return TypeOf(e) is ClassType or DataType;
            case NameExpression n when Model.IsDeclaredName(n, out _):
                return false;
            case NameExpression n when Model.IsImplicitField(n, out _, out var field) && field is not null:
                return field.Type is not WeakRefType;
            case NameExpression n:
                return Model.IsVariable(n) && Model.VariableOf(n).Type is not WeakRefType;
            case MemberAccess { Conditional: false } m when Model.SupportTestOf(m) is null && !Model.IsChainMember(m, out _) && Model.HasType(m.Target):
                return TypeOf(m.Target) switch
                {
                    ClassType c => c.Symbol.Fields[c.Symbol.FieldIndex(m.Member)].Type is not WeakRefType,
                    DataType d => Layout.Fields(d)[Layout.FieldIndex(d, m.Member)] is not WeakRefType,
                    ListType or MapType => m.Member == "Count",
                    PrimitiveType { Kind: Primitive.String } or TextBuilderType => m.Member == "Bytes",
                    _ => false,
                } && RunsNoCode(m.Target);
            case IndexExpression { Conditional: false, Index: not RangeExpression } i when Model.HasType(i.Target):
                return TypeOf(i.Target) switch
                {
                    ListType list => list.Element is not WeakRefType,
                    MapType map => IsPlain(map.Key),
                    _ => false,
                } && RunsNoCode(i.Target) && RunsNoCode(i.Index);
            case UnaryExpression u:
                return Model.HasType(u.Operand) && IsPlain(TypeOf(u.Operand)) && RunsNoCode(u.Operand);
            case BinaryExpression { Operator: TokenKind.EqualEqual or TokenKind.NotEqual } b when Unwrap(b.Left) is NullLiteral || Unwrap(b.Right) is NullLiteral:
                return RunsNoCode(b.Left) && RunsNoCode(b.Right);
            case BinaryExpression b when b.Operator != TokenKind.QuestionQuestion && Model.HasType(b.Left) && Model.HasType(b.Right):
                return IsPlain(TypeOf(b.Left)) && IsPlain(TypeOf(b.Right)) && RunsNoCode(b.Left) && RunsNoCode(b.Right);
            default:
                return false;
        }
    }

    /// <summary>Whether the operators of the type, and its equality as a key, are the emitted code's own: a number, a text, a time, a name of an enum or flags.</summary>
    private static bool IsPlain(KurzType type) => type is PrimitiveType or EnumType or FlagsType;

    /// <summary>
    /// What the open regions read of places other code reaches, a field of an instance and a place a <c>mut</c> parameter names, each with a
    /// count its region lets go of, of the types a write copies (<see cref="CopiesAtWrite"/>), in the order the emission read them.
    /// </summary>
    private readonly List<(IrFunction Function, string Value)> reads = [];

    /// <summary>The value read of such a place, a count of which was taken for its region.</summary>
    private string Read(string value, KurzType type)
    {
        if (CopiesAtWrite(type))
        {
            reads.Add((fn, value));
        }

        return Temp(value, type);
    }

    /// <summary>
    /// Lets go of what the expression read of such places from <paramref name="first"/> on, where its value needs none of it:
    /// what a call or an interpolation gives is a value of its own, and one of no counted type holds nothing. A loop whose bound
    /// asks a list where an item stands, or a <c>match</c> on such a call, then holds the list no longer than the call (issue K1211), as
    /// a part does (<see cref="EmitPart"/>). A list whose <c>Pointer</c> was read is held to the end of the statement.
    /// </summary>
    private void LetGoOfReads(Expression e, string value, int first)
    {
        if (reads.Count > first && Model.HasType(e)
            && (TypeOf(e) is PointerType || !Counted(TypeOf(e)) || e is CallExpression or StringLiteral))
        {
            LetGoOfReads(TypeOf(e), value, first);
        }
    }

    /// <summary>The same where <paramref name="value"/>, of the type, needs none of what was read: also of a call before <c>else</c>, whose arms run after it.</summary>
    private void LetGoOfReads(KurzType type, string value, int first)
    {
        if (reads.Count == first)
        {
            return;
        }

        var region = regions[^1];
        for (var i = reads.Count - 1; type is not PointerType && !fn.Terminated && i >= first; i--)
        {
            var at = reads[i].Function == fn && reads[i].Value != value ? region.FindLastIndex(t => t.Value == reads[i].Value) : -1;
            if (at >= 0)
            {
                var (held, of) = region[at];
                region.RemoveAt(at);
                Release(held, of);
            }
        }

        reads.RemoveRange(first, reads.Count - first);
    }

    /// <summary>
    /// Whether the expression reads a part of the value a field of an instance holds, of a type with a block that a write copies where it
    /// has another holder (<see cref="CopiesAtWrite"/>), and no address in the block, which a list's <c>Pointer</c> gives.
    /// </summary>
    private bool ReadsPart(Expression e) => ReadsPart(e, CopiesAtWrite);

    /// <summary>The same for what the field holds of a type <paramref name="counts"/> names.</summary>
    private bool ReadsPart(Expression e, Func<KurzType, bool> counts)
    {
        if (e is not (MemberAccess or IndexExpression) || !Model.HasType(e) || TypeOf(e) is PointerType)
        {
            return false;
        }

        for (var part = false; ; part = true)
        {
            switch (e)
            {
                case NameExpression n:
                    return part && Model.IsImplicitField(n, out _, out var field) && field is not null && counts(TypeOf(n));
                case MemberAccess m when Model.PropertyCallOf(m) is not null || !Model.HasType(m.Target):
                    return false;
                case MemberAccess m:
                    if ((TypeOf(m.Target) is UnionType union ? Types.NonNull(union) : TypeOf(m.Target)) is ClassType)
                    {
                        return part && counts(TypeOf(m));
                    }

                    e = Unwrap(m.Target);
                    break;
                case ChainValue chained:
                    e = Unwrap(chained.Of);
                    break;
                case IndexExpression i:
                    e = Unwrap(i.Target);
                    break;
                default:
                    return false;
            }
        }
    }

    /// <summary>M3, X15, D7: whether a value of the type holds a block that a write copies where the block has another holder: a list's, a map's, a builder's or a tree's.</summary>
    private bool CopiesAtWrite(KurzType type) => type switch
    {
        ListType or MapType or TextBuilderType => true,
        DataType data => layout.IsBlock(data) || Layout.Fields(data).Any(CopiesAtWrite),
        UnionType union => union.Cases.Any(CopiesAtWrite),
        _ => false,
    };

    /// <summary>Whether a value of the type, which a read keeps, can hold a block that some call of the program marks; the first emission writes the type down (<see cref="keeps"/>).</summary>
    private bool Markable(KurzType type)
    {
        var name = Lower.Mangle(type);
        if (marked.Count == 0)
        {
            keeps[name] = type;
            return false;
        }

        if (!markable.TryGetValue(name, out var holds))
        {
            markable[name] = holds = HoldsMarked(type, marked, []);
        }

        return holds;
    }

    private bool HoldsMarked(KurzType type, IReadOnlySet<string> found, HashSet<string> seen) => type switch
    {
        ListType list => found.Contains(MarkOf(list)) || HoldsMarked(list.Element, found, seen),
        MapType entries => found.Contains(MarkOf(entries)) || HoldsMarked(entries.Value, found, seen), // no place stands in a key
        DataType data => (layout.IsBlock(data) && found.Contains(MarkOf(data))) || (seen.Add(Lower.Mangle(data)) && Parts(data).Any(f => HoldsMarked(f, found, seen))),
        UnionType { Named: not null } union when !seen.Add(Lower.Mangle(union)) => false, // D22: one that holds itself through a list or a map ends
        UnionType union => union.Cases.Any(c => HoldsMarked(c, found, seen)),
        _ => false,
    };

    /// <summary>The types of the fields a value of the data type holds, those of the types derived from it among them.</summary>
    private IEnumerable<KurzType> Parts(DataType data) => layout.IsBlock(data) ? layout.Derived(data).SelectMany(Layout.Fields) : Layout.Fields(data);

    /// <summary>
    /// The value <paramref name="value"/>, a count of whose blocks the caller gives: itself where no block in it is marked, and otherwise with a
    /// copy of each marked one, whose count is let go of; the caller holds one count of what it gets.
    /// </summary>
    private string Kept(string value, KurzType type)
    {
        var helper = Helper($"kept.{Lower.Mangle(type)}", Ir(type), [Ir(type)], () =>
        {
            switch (type)
            {
                case ListType or MapType:
                    KeptBlock(type, nullable: true, () =>
                    {
                        var place = fn.Alloca("ptr", "held");
                        fn.Emit($"store ptr %a0, ptr {place}");
                        fn.Emit($"call void {Helper($"kept.copy.{Lower.Mangle(type)}", "void", ["ptr"], () =>
                        {
                            if (type is ListType list)
                            {
                                OwnItems(list);
                            }
                            else
                            {
                                OwnBlock((MapType)type, fn.Alloca("i64", "asked"));
                            }

                            fn.Return(null);
                        })}(ptr {place})");
                        return fn.Value($"load ptr, ptr {place}");
                    });
                    break;
                case DataType data when layout.IsBlock(data):
                    KeptBlock(type, nullable: false, () =>
                    {
                        var copy = CopyBlock("%a0", data);
                        Release("%a0", data);
                        return copy;
                    });
                    break;
                case DataType data:
                    {
                        var result = "%a0";
                        var fields = Layout.Fields(data);
                        for (var i = 0; i < fields.Count; i++)
                        {
                            if (Markable(fields[i]))
                            {
                                var field = Kept(fn.Value($"extractvalue {Ir(data)} %a0, {Number(i)}"), fields[i]);
                                result = fn.Value($"insertvalue {Ir(data)} {result}, {Ir(fields[i])} {field}, {Number(i)}");
                            }
                        }

                        fn.Return($"{Ir(data)} {result}");
                        break;
                    }

                case UnionType union:
                    ByCase(Tag("%a0", union), union, union.Cases, c =>
                        fn.Return($"{Ir(union)} {(Markable(c) ? MakeUnion(union, c, Kept(Payload("%a0", union, c), c)) : "%a0")}"));
                    break;
                default:
                    throw new InvalidOperationException($"{Types.A(type)} holds no block a call marks");
            }
        });
        return fn.Value($"call {Ir(type)} {helper}({Ir(type)} {value})");
    }

    /// <summary>In a helper over the block <c>%a0</c>: the block itself where no call marks it, and else what <paramref name="copy"/> gives.</summary>
    private void KeptBlock(KurzType type, bool nullable, Func<string> copy)
    {
        var plain = fn.Label("plain");
        if (nullable)
        {
            var some = fn.Label("some"); // a list or a map of no block
            fn.CondBranch(fn.Value("icmp eq ptr %a0, null"), plain, some);
            fn.Block(some);
        }

        var stands = fn.Label("marked");
        fn.CondBranch(fn.Value($"icmp sge i64 {fn.Value("load i64, ptr %a0")}, {Mark.ToString(CultureInfo.InvariantCulture)}"), stands, plain);
        fn.Block(stands);
        fn.Return($"{Ir(type)} {copy()}");
        fn.Block(plain);
        fn.Return($"{Ir(type)} %a0");
    }

    /// <summary>
    /// One more holder of the value <paramref name="held"/> in a place of a copied block, which holds the bytes of the block it was copied
    /// from: a count more of each block the value holds, and in place of each marked one a copy (issue K891).
    /// </summary>
    private void KeepAt(string place, string held, KurzType type)
    {
        if (!Counted(type))
        {
            return;
        }

        Retain(held, type);
        if (Markable(type))
        {
            fn.Emit($"store {Ir(type)} {Kept(held, type)}, ptr {place}");
        }
    }

    /// <summary>The copy of a list's block holds the blocks of its items too.</summary>
    private void KeepItems(string copied, KurzType element)
    {
        if (Counted(element))
        {
            EachPlaceUntil(copied, element, (place, _) => KeepAt(place, fn.Value($"load {Ir(element)}, ptr {place}"), element));
        }
    }

    /// <summary>The copy of a map's block holds the blocks of its entries too.</summary>
    private void KeepEntries(string copied, MapType type)
    {
        if (!Counted(type.Key) && !Counted(type.Value))
        {
            return;
        }

        var next = fn.Label("slot.next");
        var done = fn.Label("slots.done");
        EachSlot(copied, EntryType(type), next, done, slot =>
        {
            var keyAt = KeyAt(type, slot);
            var key = fn.Value($"load {Ir(type.Key)}, ptr {keyAt}");
            var valueAt = ValueAt(type, slot);
            var value = fn.Value($"load {Ir(type.Value)}, ptr {valueAt}");
            if (Counted(type.Key))
            {
                Retain(key, type.Key); // no place stands in a key
            }

            KeepAt(valueAt, value, type.Value);
        });
        fn.Block(done);
    }

    /// <summary>
    /// A block a place of a call stands in, or one on the way to it, which other code reaches, put into <paramref name="within"/> where the
    /// call holds it (<see cref="PlaceBlocks.Holds"/>), and its type among those the calls mark where the code it runs leads to an instance.
    /// </summary>
    private void StandsOn(PlaceBlocks within, Func<string> block, KurzType type, bool last)
    {
        if (within.Leads)
        {
            marks.Add(MarkOf(type));
        }

        if (within.Holds(last))
        {
            within.Blocks.Add((block(), type));
        }
    }

    /// <summary>
    /// Whether the code a call runs can reach an instance whose field holds what a place of the call stands in: as a method of one, through
    /// an instance, an interface, a function value or an actor in the value before the dot or in an argument, or, in a program with an
    /// actor <c>per node</c> (U51) or a name that a use at the top level makes by code (J17), through a name.
    /// </summary>
    private bool ReachesInstances(CallExpression c, CallInfo info, Func<int, KurzType> slotType) =>
        info.Kind == CallKind.Method
        || (info.Kind == CallKind.DataMethod && Reaches(TypeOf(((MemberAccess)Unwrap(c.Callee)).Target), []))
        || Enumerable.Range(0, info.SlotCount).Any(j => Reaches(Sub(slotType(j)), []))
        || program.Model.Makings.Count > 0
        || program.Model.Classes.Any(k => k.PerNode);

    /// <summary>
    /// Whether a value of the type can lead to an instance, or, with <paramref name="addresses"/>, to an address: a pointer in the value, or whatever an
    /// instance or a function value keeps, whose fields and captures are not asked (<see cref="Outlive"/>).
    /// </summary>
    private bool Reaches(KurzType type, HashSet<string> seen, bool addresses = false) => type switch
    {
        PointerType => addresses,
        ListType list => Reaches(list.Element, seen, addresses),
        MapType entries => Reaches(entries.Key, seen, addresses) || Reaches(entries.Value, seen, addresses),
        DataType data => seen.Add(Lower.Mangle(data)) && Parts(data).Any(f => Reaches(f, seen, addresses)),
        UnionType { Named: not null } union when !seen.Add(Lower.Mangle(union)) => false, // D22: one that holds itself through a list or a map ends
        UnionType union => union.Cases.Any(c => Reaches(c, seen, addresses)),
        PrimitiveType or VoidType or NullType or EnumType or FlagsType or HandleType or HasherType or TextBuilderType or CommandType or ChildProcessType or VectorType => false,
        _ => true,
    };
}
