using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Emit;

public sealed partial class Emitter
{
    // ---- the builder of text (X15) ------------------------------------------------------------------

    /// <summary>
    /// X15: the list a builder is laid out as, <c>Bytes</c>, whose block holds UTF-8 alone, as Rust's <c>String</c> holds a
    /// <c>Vec&lt;u8&gt;</c>: its counts, its copies (M3) and its crossings are those of a list of bytes.
    /// </summary>
    private static readonly ListType BuilderBytes = new(Types.Byte);

    /// <summary> X15: <c>TextBuilder()</c>, a builder with no block, as an empty list has none (M9), and <c>TextBuilder(capacity)</c>, a block with room for that many bytes, as
    /// Rust's <c>String::with_capacity</c>; a capacity of 0 takes no block, and a negative one raises <c>index-out-of-range</c> at the line of the call, as a read of a negative
    /// count does (S3), with the capacity on the line under the error line (<see cref="CapacityOf"/>). <c>TextBuilder(value)</c> holds the block of the text, as <c>s.Bytes</c>
    /// holds it (T15): a string's block held once more, which the builder's first write copies (M3), or a new block with the bytes of a literal, which holds none.
    /// </summary>
    private string EmitTextBuilderNew(CallExpression c, CallInfo info)
    {
        if (c.Arguments.Count == 0)
        {
            return "null";
        }

        if (TypeOf(c.Arguments[0].Value) is PrimitiveType { Kind: Primitive.String })
        {
            return StringBytes(Arguments(c, info, _ => Types.String, _ => false, _ => null, cConvention: false, owned: false).Single()["%kz.str ".Length..]);
        }

        return ListWithRoom(Types.Byte, CapacityOf(c, info));
    }

    /// <summary>The one argument of <c>TextBuilder(capacity)</c>, <c>List&lt;T&gt;(capacity)</c> or <c>Map&lt;K, V&gt;(capacity)</c> as an <c>i64</c>, refused where it is negative (<see cref="NotNegative"/>).</summary>
    private string CapacityOf(CallExpression c, CallInfo info)
    {
        var capacity = Arguments(c, info, _ => Types.Int, _ => false, _ => null, cConvention: false, owned: false).Single()["i32 ".Length..];
        NotNegative(capacity, "capacity", c.Line);
        return fn.Value($"sext i32 {capacity} to i64");
    }

    /// <summary>M9, X15: a list without items whose block has room for <paramref name="count"/>, an <c>i64</c>, or none where that is not above 0.</summary>
    private string ListWithRoom(KurzType element, string count) =>
        fn.Value($"call ptr {Helper("list.room", "ptr", ["i64", "i64"], () => RoomBody(asked =>
        {
            var items = fn.Value($"call ptr {StdFunction("ListAllocate")}(i64 %a0, i64 %a1, ptr {asked})");
            Refused(fn.Value($"icmp eq ptr {items}, null"), asked);
            return fn.Value($"call ptr {StdFunction("ListTakeOver")}(ptr {items}, i64 0)");
        }))}(i64 {count}, i64 {ItemSize(element)})");

    /// <summary>M9: a map without entries whose block takes <paramref name="count"/> of them, an <c>i64</c>, with no growth, or none where that is not above 0.</summary>
    private string MapWithRoom(MapType type, string count) =>
        fn.Value($"call ptr {Helper("map.room", "ptr", ["i64", "i64"], () => RoomBody(asked =>
        {
            Keyed();
            var block = fn.Value($"call ptr {StdFunction("MapSized")}(i64 %a0, i64 %a1, ptr {asked})");
            Refused(fn.Value($"icmp eq ptr {block}, null"), asked);
            return block;
        }))}(i64 {count}, i64 {EntrySize(type)})");

    /// <summary>The body of a helper that makes a block for the count in <c>%a0</c>: null where it is not above 0, and else what <paramref name="made"/> gives, which writes the bytes the system refused to the slot it is given.</summary>
    private void RoomBody(Func<string, string> made)
    {
        var some = fn.Label("some");
        var none = fn.Label("none");
        fn.CondBranch(fn.Value("icmp sgt i64 %a0, 0"), some, none);
        fn.Block(none);
        fn.Return("ptr null");
        fn.Block(some);
        var asked = fn.Alloca("i64", "asked");
        fn.Emit($"store i64 0, ptr {asked}");
        fn.Return($"ptr {made(asked)}");
    }

    /// <summary> Q3: room for one entry of each row of a <c>join</c>'s second source in the lists and the map in front of the loop over it, which
    /// hold nothing when it starts (section 4); <paramref name="rows"/> writes the count of the source's rows, an <c>i64</c>. The map takes <see
    /// cref="JoinRoom"/> bytes of entries at most. Nothing for any other loop.
    /// </summary>
    private void TakeRoom(ForInStatement f, Func<string> rows)
    {
        if (Model.FilledBy(f) is not { } cells)
        {
            return;
        }

        var count = rows();
        foreach (var cell in cells)
        {
            var made = Sub(cell.Type) is MapType map ? MapWithRoom(map, AtMost(count, fn.Value($"udiv i64 {JoinRoom}, {EntrySize(map)}"))) : ListWithRoom(((ListType)Sub(cell.Type)).Element, count);
            fn.Emit($"store ptr {made}, ptr {slots[cell]}");
        }
    }

    /// <summary>
    /// The bytes of entries a <c>join</c>'s map takes before its first row, 1 MiB: rows of one value share an entry, and a table made for a
    /// million rows of which ten share each value reads twice as long as one that grew to its values, since it leaves the processor's caches.
    /// </summary>
    private const int JoinRoom = 1 << 20;

    private string AtMost(string count, string most) => fn.Value($"select i1 {fn.Value($"icmp slt i64 {count}, {most}")}, i64 {count}, i64 {most}");

    /// <summary> X15: <c>tb.Append(value)</c>, <c>tb.AppendLine()</c> and <c>tb.AppendLine(value)</c>: the value's text written at the end
    /// of the builder's bytes as an interpolation's hole writes it, an integer's digits in place with no text made of them, and after it
    /// for <c>AppendLine</c> one line feed, on every system, as <c>print</c> ends its line (A1). The value is read first and held, then the
    /// builder its place holds, as a list's <c>Add</c> reads its item first (M4, M7), so that <c>tb.Append(tb.ToString())</c> appends the
    /// text the builder held.
    /// </summary>
    private string? EmitBuilderAppend(CallExpression c, CallInfo info)
    {
        var member = (MemberAccess)Unwrap(c.Callee);
        var (value, type, line) = c.Arguments.Count == 0 ? (null, Types.Void, c.Line) : BuilderValue(c, info, out _);
        var pieces = new List<InterpolationPiece>();
        if (value is not null)
        {
            pieces.Add(PieceOf(value, type, line));
        }

        if (info.Kind == CallKind.TextBuilderAppendLine)
        {
            pieces.Add(LiteralPiece("\n"));
        }

        var place = CollectionPlace(member.Target);
        var measured = Measured(pieces);
        fn.Emit($"call void {BuilderRoom()}(ptr {place}, i64 {measured.Total})");
        var block = fn.Value($"load ptr, ptr {place}");
        WritePieces(fn.Value($"call ptr {StdFunction("BytesEnd")}(ptr {block})"), pieces, measured);
        fn.Emit($"call void {StdFunction("BytesAdded")}(ptr {block}, i64 {measured.Total})");
        LetGoOfPieces(pieces, value, type);
        return null;
    }

    /// <summary> X15: <c>tb.Append(value, repeatCount)</c>, the UTF-8 bytes of the <c>char</c> written <c>repeatCount</c> times at the end of the
    /// builder's bytes, as C#'s <c>Append(char, int)</c> writes the character; a negative count raises <c>index-out-of-range</c> with the count on
    /// the line under the error line, as a negative capacity does (<see cref="NotNegative"/>), before the builder is copied or grows. The arguments
    /// are made first, then the builder its place holds (M4, M7). A total past the largest <c>int</c> ends the process with
    /// <c>allocation-failed</c> in the room helper, as a string past its bound does (T15, M9).
    /// </summary>
    private string? EmitBuilderAppendRepeated(CallExpression c, CallInfo info)
    {
        var member = (MemberAccess)Unwrap(c.Callee);
        List<string> arguments = null!;
        InRegion(() => arguments = Arguments(c, info, slot => slot == 0 ? Types.Char : Types.Int, _ => false, _ => null, cConvention: false, owned: true));
        var value = arguments[0][(arguments[0].IndexOf(' ', StringComparison.Ordinal) + 1)..];
        var count = arguments[1]["i32 ".Length..];
        NotNegative(count, "repeatCount", c.Line);
        var (bytes, m) = Needle(value, Types.Char);
        var times = fn.Value($"sext i32 {count} to i64");
        var total = fn.Value($"mul i64 {m}, {times}");
        var place = CollectionPlace(member.Target);
        fn.Emit($"call void {BuilderRoom()}(ptr {place}, i64 {total})");
        var block = fn.Value($"load ptr, ptr {place}");
        fn.Emit($"call void {StdFunction("CopyRepeated")}(ptr {fn.Value($"call ptr {StdFunction("BytesEnd")}(ptr {block})")}, ptr {bytes}, i64 {m}, i64 {times})");
        fn.Emit($"call void {StdFunction("BytesAdded")}(ptr {block}, i64 {total})");
        return null;
    }

    /// <summary> X15: <c>tb.AppendJoin(separator, values)</c>, the text <c>string.Join</c> gives of the same arguments (X6) written at the
    /// end of the builder's bytes, as C#'s <c>AppendJoin</c> writes what <c>string.Join</c> joins: the joined text is made first, by <see
    /// cref="EmitStringJoin"/>, then the builder its place holds (M4, M7), and the text is let go of once its bytes are written.
    /// </summary>
    private string? EmitBuilderAppendJoin(CallExpression c, CallInfo info)
    {
        var member = (MemberAccess)Unwrap(c.Callee);
        var joined = EmitStringJoin(c, info);
        var pieces = new List<InterpolationPiece> { PieceOf(joined, Types.String, c.Line) };
        var place = CollectionPlace(member.Target);
        var measured = Measured(pieces);
        fn.Emit($"call void {BuilderRoom()}(ptr {place}, i64 {measured.Total})");
        var block = fn.Value($"load ptr, ptr {place}");
        WritePieces(fn.Value($"call ptr {StdFunction("BytesEnd")}(ptr {block})"), pieces, measured);
        fn.Emit($"call void {StdFunction("BytesAdded")}(ptr {block}, i64 {measured.Total})");
        LetGoOfPieces(pieces, joined, Types.String);
        return null;
    }

    /// <summary> X15: <c>tb.Insert(index, value)</c>, the value's text written at the byte <c>index</c>, as <c>Append</c> writes it at the
    /// end, the bytes from there on moved after it by a memmove, as Rust's <c>String::insert_str</c> moves them. A position outside the
    /// text raises <c>index-out-of-range</c>, and one inside a code point <c>not-char-boundary</c>, as a cut of <c>Substring</c> at it
    /// would (X2, assumed there), before the builder is copied or grows.
    /// </summary>
    private string? EmitBuilderInsert(CallExpression c, CallInfo info)
    {
        var member = (MemberAccess)Unwrap(c.Callee);
        var (value, type, line) = BuilderValue(c, info, out var index);
        var pieces = new List<InterpolationPiece> { PieceOf(value!, type, line) };
        var place = CollectionPlace(member.Target);
        var at = fn.Value($"sext i32 {index} to i64");
        var block = fn.Value($"load ptr, ptr {place}");
        CutStands(fn.Value($"call ptr {StdFunction("ListItems")}(ptr {block})"), fn.Value($"sext i32 {ListCount(block)} to i64"), at, "0", c.Line);
        var measured = Measured(pieces);
        fn.Emit($"call void {BuilderRoom()}(ptr {place}, i64 {measured.Total})");
        var grown = fn.Value($"load ptr, ptr {place}");
        var from = fn.Value($"getelementptr i8, ptr {fn.Value($"call ptr {StdFunction("ListItems")}(ptr {grown})")}, i64 {at}");
        var tail = fn.Value($"sub i64 {fn.Value($"sext i32 {ListCount(grown)} to i64")}, {at}");
        module.Declare("declare void @llvm.memmove.p0.p0.i64(ptr, ptr, i64, i1)");
        fn.Emit($"call void @llvm.memmove.p0.p0.i64(ptr {fn.Value($"getelementptr i8, ptr {from}, i64 {measured.Total}")}, ptr {from}, i64 {tail}, i1 false)");
        WritePieces(from, pieces, measured);
        fn.Emit($"call void {StdFunction("BytesAdded")}(ptr {grown}, i64 {measured.Total})");
        LetGoOfPieces(pieces, value, type);
        return null;
    }

    /// <summary> X15: <c>tb.Insert(index, value, count)</c>, the string's bytes written <c>count</c> times at the byte <c>index</c>, as
    /// C#'s <c>Insert(int, string, int)</c> inserts its copies, the bytes from there on moved after them by a memmove, as <c>Insert(index,
    /// value)</c> moves them. The count is read first, as C#'s <c>Insert</c> reads it: a negative one raises <c>index-out-of-range</c> with
    /// the count on the line under the error line (<see cref="NotNegative"/>); then the position, as <c>Insert(index, value)</c> reads it
    /// (X2), each before the builder is copied or grows. A total past the largest <c>int</c> ends the process with <c>allocation-failed</c>
    /// in the room helper, as a string past its bound does (T15, M9).
    /// </summary>
    private string? EmitBuilderInsertRepeated(CallExpression c, CallInfo info)
    {
        var member = (MemberAccess)Unwrap(c.Callee);
        List<string> arguments = null!;
        InRegion(() => arguments = Arguments(c, info, slot => slot == 1 ? Types.String : Types.Int, _ => false, _ => null, cConvention: false, owned: true));
        var index = arguments[0]["i32 ".Length..];
        var text = arguments[1]["%kz.str ".Length..];
        var count = arguments[2]["i32 ".Length..];
        NotNegative(count, "count", c.Line);
        var place = CollectionPlace(member.Target);
        var at = fn.Value($"sext i32 {index} to i64");
        var block = fn.Value($"load ptr, ptr {place}");
        CutStands(fn.Value($"call ptr {StdFunction("ListItems")}(ptr {block})"), fn.Value($"sext i32 {ListCount(block)} to i64"), at, "0", c.Line);
        var (bytes, m, _) = StringParts(text);
        var times = fn.Value($"sext i32 {count} to i64");
        var total = fn.Value($"mul i64 {m}, {times}");
        fn.Emit($"call void {BuilderRoom()}(ptr {place}, i64 {total})");
        var grown = fn.Value($"load ptr, ptr {place}");
        var from = fn.Value($"getelementptr i8, ptr {fn.Value($"call ptr {StdFunction("ListItems")}(ptr {grown})")}, i64 {at}");
        var tail = fn.Value($"sub i64 {fn.Value($"sext i32 {ListCount(grown)} to i64")}, {at}");
        module.Declare("declare void @llvm.memmove.p0.p0.i64(ptr, ptr, i64, i1)");
        fn.Emit($"call void @llvm.memmove.p0.p0.i64(ptr {fn.Value($"getelementptr i8, ptr {from}, i64 {total}")}, ptr {from}, i64 {tail}, i1 false)");
        fn.Emit($"call void {StdFunction("CopyRepeated")}(ptr {from}, ptr {bytes}, i64 {m}, i64 {times})");
        fn.Emit($"call void {StdFunction("BytesAdded")}(ptr {grown}, i64 {total})");
        Release(text, Types.String);
        return null;
    }

    /// <summary>
    /// X15: <c>tb.Remove(startIndex, length)</c>, the <c>length</c> bytes from <c>startIndex</c> taken out and the bytes after them moved
    /// back by a memmove, as Rust's <c>String::replace_range</c> with nothing moves them; the block keeps its room. A part that reaches
    /// outside the text raises <c>index-out-of-range</c>, and one whose start or end falls inside a code point <c>not-char-boundary</c>, as
    /// <c>Substring</c> of that part would (X2), before a block other values hold is copied (M3).
    /// </summary>
    private string? EmitBuilderRemove(CallExpression c, CallInfo info)
    {
        var member = (MemberAccess)Unwrap(c.Callee);
        List<string> arguments = null!;
        InRegion(() => arguments = Arguments(c, info, _ => Types.Int, _ => false, _ => null, cConvention: false, owned: true));
        var start = fn.Value($"sext i32 {arguments[0]["i32 ".Length..]} to i64");
        var length = fn.Value($"sext i32 {arguments[1]["i32 ".Length..]} to i64");
        var place = CollectionPlace(member.Target);
        var block = fn.Value($"load ptr, ptr {place}");
        var count = fn.Value($"sext i32 {ListCount(block)} to i64");
        CutStands(fn.Value($"call ptr {StdFunction("ListItems")}(ptr {block})"), count, start, length, c.Line);
        var remove = fn.Label("remove");
        var done = fn.Label("removed");
        fn.CondBranch(fn.Value($"icmp eq i64 {length}, 0"), done, remove); // nothing taken out, nothing copied
        fn.Block(remove);
        fn.Emit($"call void {BuilderRoom()}(ptr {place}, i64 0)"); // a block no other value holds (M3)
        var own = fn.Value($"load ptr, ptr {place}");
        var at = fn.Value($"getelementptr i8, ptr {fn.Value($"call ptr {StdFunction("ListItems")}(ptr {own})")}, i64 {start}");
        var tail = fn.Value($"sub i64 {fn.Value($"sub i64 {count}, {start}")}, {length}");
        module.Declare("declare void @llvm.memmove.p0.p0.i64(ptr, ptr, i64, i1)");
        fn.Emit($"call void @llvm.memmove.p0.p0.i64(ptr {at}, ptr {fn.Value($"getelementptr i8, ptr {at}, i64 {length}")}, i64 {tail}, i1 false)");
        fn.Emit($"call void {StdFunction("BytesAdded")}(ptr {own}, i64 {fn.Value($"sub i64 0, {length}")})");
        fn.Branch(done);
        fn.Block(done);
        return null;
    }

    /// <summary> X15: <c>tb.Replace(old, new)</c> in the three forms of a string's (X5), each occurrence of <c>old</c>, found from the
    /// left, none overlapping the one before, replaced by <c>new</c>, through the standard library's <c>Replace</c>, as Rust's
    /// <c>replace</c>: the builder takes the new block it makes, and lets go of its own; where nothing is found it keeps its block. The
    /// arguments are read and held first, then the builder its place holds (M4, M7). A block the system refuses ends the process (M9). The
    /// forms with a start and a count, C#'s <c>Replace(string, string, int, int)</c> and <c>Replace(char, char, int, int)</c>, write
    /// <c>new</c> in place of the occurrences that stand whole within the <c>count</c> bytes from <c>startIndex</c>, as C#'s do, through
    /// the library's <c>ReplaceWithin</c>, after the part is checked as <c>Substring</c>'s is (X2).
    /// </summary>
    private string? EmitBuilderReplace(CallExpression c, CallInfo info)
    {
        var member = (MemberAccess)Unwrap(c.Callee);
        var types = Enumerable.Range(0, 2).Select(slot => TypeOf(c.Arguments[info.Binding.ToList().IndexOf(slot)].Value)).ToList();
        List<string> arguments = null!;
        InRegion(() => arguments = Arguments(c, info, slot => slot < 2 ? types[slot] : Types.Int, _ => false, _ => null, cConvention: false, owned: true));
        var values = arguments.Select(a => a[(a.IndexOf(' ', StringComparison.Ordinal) + 1)..]).ToList();
        var (old, m) = Needle(values[0], types[0]);
        var (replacement, k) = Needle(values[1], types[1]);
        var place = CollectionPlace(member.Target);
        var block = fn.Value($"load ptr, ptr {place}");
        var items = fn.Value($"call ptr {StdFunction("ListItems")}(ptr {block})");
        var n = fn.Value($"sext i32 {ListCount(block)} to i64");
        var made = fn.Alloca("i64", "made");
        var asked = fn.Alloca("i64", "asked");
        fn.Emit($"store i64 0, ptr {asked}");
        string result;
        if (info.SlotCount == 4)
        {
            var start = fn.Value($"sext i32 {values[2]} to i64");
            var length = fn.Value($"sext i32 {values[3]} to i64");
            CutStands(items, n, start, length, c.Line);
            result = fn.Value($"call ptr {StdFunction("ReplaceWithin")}(ptr {items}, i64 {n}, i64 {start}, i64 {length}, ptr {old}, i64 {m}, ptr {replacement}, i64 {k}, ptr {made}, ptr {asked})");
        }
        else
        {
            result = fn.Value($"call ptr {StdFunction("Replace")}(ptr {items}, i64 {n}, ptr {old}, i64 {m}, ptr {replacement}, i64 {k}, ptr {made}, ptr {asked})");
        }

        Refused(fn.Value($"icmp ne i64 {fn.Value($"load i64, ptr {asked}")}, 0"), asked);
        var count = fn.Value($"load i64, ptr {made}");
        var changed = fn.Label("replaced");
        var done = fn.Label("replace.done");
        fn.CondBranch(fn.Value($"icmp eq i64 {count}, -1"), done, changed);
        fn.Block(changed);
        Release(block, BuilderBytes);
        var some = fn.Label("replaced.some");
        var none = fn.Label("replaced.none");
        fn.CondBranch(fn.Value($"icmp eq i64 {count}, 0"), none, some);
        fn.Block(none);
        fn.Emit($"store ptr null, ptr {place}"); // an empty text, which takes no block, as an empty list (M9)
        fn.Branch(done);
        fn.Block(some);
        fn.Emit($"store ptr {fn.Value($"call ptr {StdFunction("ListTakeOver")}(ptr {result}, i64 {count})")}, ptr {place}"); // the string's block, laid out as a list's (T15)
        fn.Branch(done);
        fn.Block(done);
        for (var i = 0; i < 2; i++)
        {
            if (Counted(types[i]))
            {
                Release(values[i], types[i]);
            }
        }

        return null;
    }

    /// <summary> X15: <c>tb.ToString()</c>, a string that shares the builder's block, held once more, as <c>string.FromUtf8</c> shares a
    /// list's with no check, since a builder holds UTF-8 alone; the builder's write after it copies the block first (M3, assumed there), so
    /// that a build that ends in one <c>ToString()</c> copies nothing. <c>tb.ToString(startIndex, length)</c> is the part of that text
    /// <c>Substring</c> gives, with its errors (X2). The builder is held without a count of its own while the arguments are made: an argument
    /// that changes it is <c>changed-while-held</c> (M7).
    /// </summary>
    private string EmitBuilderToString(CallExpression c, CallInfo info)
    {
        var member = (MemberAccess)Unwrap(c.Callee);
        var block = EmitExpression(member.Target);
        if (c.Arguments.Count == 0)
        {
            return SharedText(block, fn.Value($"sext i32 {ListCount(block)} to i64"));
        }

        var arguments = Arguments(c, info, _ => Types.Int, _ => false, _ => null, cConvention: false, owned: false);
        var start = fn.Value($"sext i32 {arguments[0]["i32 ".Length..]} to i64");
        var length = fn.Value($"sext i32 {arguments[1]["i32 ".Length..]} to i64");
        var count = fn.Value($"sext i32 {ListCount(block)} to i64");
        CutStands(fn.Value($"call ptr {StdFunction("ListItems")}(ptr {block})"), count, start, length, c.Line);
        var text = SharedText(block, count);
        var part = Piece(text, start, length);
        Release(text, Types.String);
        return part;
    }

    /// <summary>
    /// X15: the value of a builder's member that takes one, in the last slot, read after the arguments before it and held, each argument
    /// made in the order it is written (D11), with its type and its line; the index of <c>Insert</c>, an <c>i32</c>, where it has one.
    /// </summary>
    private (string? Value, KurzType Type, int Line) BuilderValue(CallExpression c, CallInfo info, out string index)
    {
        var slot = info.SlotCount - 1;
        var argument = c.Arguments[info.Binding.ToList().IndexOf(slot)].Value;
        var type = TypeOf(argument);
        List<string> arguments = null!;
        InRegion(() => arguments = Arguments(c, info, j => j == slot ? type : Types.Int, _ => false, _ => null, cConvention: false, owned: true));
        index = slot == 0 ? string.Empty : arguments[0]["i32 ".Length..];
        return (arguments[slot][(Ir(type).Length + 1)..], type, argument.Line); // the type of a nullable value and of a union has spaces of its own
    }

    /// <summary> X15: <c>tb.EnsureCapacity(capacity)</c>, as C#'s: where the builder's block has room for fewer bytes than
    /// <c>capacity</c>, the room becomes <c>capacity</c>, as the setter of <c>Capacity</c> makes it (<see cref="SetRoom"/>), and the call
    /// gives the room after it, <c>tb.Capacity</c>; a block with that room is kept as it is, whether other values hold it or not. A
    /// negative capacity raises <c>index-out-of-range</c> with the capacity on the line under the error line, as
    /// <c>TextBuilder(capacity)</c> does (<see cref="NotNegative"/>).
    /// </summary>
    private string EmitBuilderEnsureCapacity(CallExpression c, CallInfo info)
    {
        var member = (MemberAccess)Unwrap(c.Callee);
        List<string> arguments = null!;
        InRegion(() => arguments = Arguments(c, info, _ => Types.Int, _ => false, _ => null, cConvention: false, owned: true));
        var capacity = arguments[0]["i32 ".Length..];
        NotNegative(capacity, "capacity", c.Line);
        var place = CollectionPlace(member.Target);
        var grow = fn.Label("ensure.grow");
        var done = fn.Label("ensure.done");
        fn.CondBranch(fn.Value($"icmp slt i32 {fn.Value($"call i32 {StdFunction("ListRoom")}(ptr {fn.Value($"load ptr, ptr {place}")})")}, {capacity}"), grow, done);
        fn.Block(grow);
        SetRoom(place, capacity);
        fn.Branch(done);
        fn.Block(done);
        return fn.Value($"call i32 {StdFunction("ListRoom")}(ptr {fn.Value($"load ptr, ptr {place}")})");
    }

    /// <summary> X15: <c>tb.Capacity = capacity</c>, C#'s setter of <c>Capacity</c>: the value is read first, as an assignment into a path
    /// reads it (M4), then the builder its place holds; a negative capacity raises <c>index-out-of-range</c> with the capacity on the line
    /// under the error line (<see cref="NotNegative"/>), and one under the count of the builder's bytes <c>index-out-of-range</c>, as C#'s
    /// setter throws for one under its <c>Length</c>, before the block changes; else the block takes room for that many bytes (<see
    /// cref="SetRoom"/>).
    /// </summary>
    private void EmitBuilderCapacity(Assignment a, MemberAccess m)
    {
        var capacity = Convert(Owned(a.Value), TypeOf(a.Value), Types.Int, a.Value.Line);
        IndexesFirst(m.Target);
        NotNegative(capacity, "capacity", a.Line);
        var place = CollectionPlace(m.Target);
        var room = fn.Label("capacity.room");
        var under = fn.Label("capacity.under");
        fn.CondBranch(fn.Value($"icmp slt i32 {capacity}, {ListCount(fn.Value($"load ptr, ptr {place}"))}"), under, room);
        fn.Block(under);
        Raise(ErrorIds.IndexOutOfRange, a.Line);
        fn.Block(room);
        SetRoom(place, capacity);
    }

    /// <summary>
    /// X15: the builder at <paramref name="place"/> given a block with room for <paramref name="capacity"/> bytes, no fewer than it holds, by
    /// the standard library's <c>BytesRoom</c>: its block where it has that room, no block for a room of 0, else a new block with its bytes,
    /// as C#'s setter of <c>Capacity</c> allocates one; a block the system refuses ends the process with <c>allocation-failed</c> (M9).
    /// </summary>
    private void SetRoom(string place, string capacity)
    {
        var asked = fn.Alloca("i64", "asked");
        fn.Emit($"store i64 0, ptr {asked}");
        var block = fn.Value($"call ptr {StdFunction("BytesRoom")}(ptr {fn.Value($"load ptr, ptr {place}")}, i64 {fn.Value($"sext i32 {capacity} to i64")}, ptr {asked})");
        Refused(fn.Value($"icmp ne i64 {fn.Value($"load i64, ptr {asked}")}, 0"), asked);
        fn.Emit($"store ptr {block}, ptr {place}");
    }

    /// <summary> X15: the end of the process where the <c>int</c> <paramref name="value"/> is negative, the capacity of
    /// <c>TextBuilder(capacity)</c> and the count or capacity of another member, read as the capacity is (assumed): the runtime's
    /// <c>NegativeCount</c> writes <c>index-out-of-range</c> at <paramref name="line"/> with <c>&lt;name&gt; &lt;value&gt; is negative</c> on
    /// the line under the error line, as X10's position stands, <paramref name="name"/> the name C# gives the
    /// parameter, and <c>capacity</c> for the setter of <c>Capacity</c>, whose parameter C# names <c>value</c> (assumed, as the record has
    /// it).
    /// </summary>
    private void NotNegative(string value, string name, int line)
    {
        var fine = fn.Label("not.negative");
        var negative = fn.Label("negative");
        fn.CondBranch(fn.Value($"icmp sge i32 {value}, 0"), fine, negative);
        fn.Block(negative);
        fn.Emit($"call void {RuntimeFunction("NegativeCount")}(%kz.str {StringValue(name)}, i64 {fn.Value($"sext i32 {value} to i64")}, {Site(line)})");
        fn.Unreachable();
        fn.Block(fine);
    }

    /// <summary>X15: the texts of the pieces a write made and the value it held, let go of once the bytes are written.</summary>
    private void LetGoOfPieces(List<InterpolationPiece> pieces, string? value, KurzType type)
    {
        foreach (var piece in pieces.Where(p => p.Held))
        {
            Release(piece.Value, Types.String);
        }

        if (value is not null && Counted(type))
        {
            Release(value, type);
        }
    }

    /// <summary>
    /// X15: the helper that makes room for <c>%a1</c> bytes more in the builder at the place in <c>%a0</c>, and a block no other value
    /// holds for a write of none: in line where its block has the room and no other value holds it (<c>ListHasRoomFor</c>), else by the
    /// helper of a list's <c>AddRange</c> that the optimiser keeps out of line (<see cref="AddRoomBody"/>), given no argument whose block it
    /// shares: the standard library's <c>ListReserve</c>, a copy of a block other values hold (M3) or a larger block, grown as a list's
    /// (M9); more bytes than the largest <c>int</c> (T15) or a block the system refuses raise <c>allocation-failed</c>. A write of no bytes
    /// into a builder with no block takes none, as an empty list takes none.
    /// </summary>
    private string BuilderRoom() => Helper("builder.room", "void", ["ptr", "i64"], () =>
    {
        var enough = fn.Label("enough");
        var check = fn.Label("check");
        var reserve = fn.Label("reserve");
        var block = fn.Value("load ptr, ptr %a0");
        fn.CondBranch(fn.Value($"call i1 {StdFunction("ListHasRoomFor")}(ptr {block}, i64 %a1)"), enough, check);
        fn.Block(check);
        fn.CondBranch(fn.Value($"and i1 {fn.Value($"icmp eq ptr {block}, null")}, {fn.Value("icmp eq i64 %a1, 0")}"), enough, reserve);
        fn.Block(reserve);
        var grow = Helper($"addroom.{Lower.Mangle(BuilderBytes)}", "ptr", ["ptr", "i64", "ptr"], () => AddRoomBody(Types.Byte), "noinline", "cold");
        fn.Emit($"call ptr {grow}(ptr %a0, i64 %a1, ptr null)");
        fn.Branch(enough);
        fn.Block(enough);
        fn.Return(null);
    });
}
