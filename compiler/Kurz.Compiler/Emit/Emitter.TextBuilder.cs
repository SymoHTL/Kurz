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

    /// <summary>
    /// X15: <c>TextBuilder()</c>, a builder with no block, as an empty list has none (M9), and <c>TextBuilder(capacity)</c>, a block with
    /// room for that many bytes, as Rust's <c>String::with_capacity</c>; a capacity of 0 takes no block, and a negative one raises
    /// <c>index-out-of-range</c> at the line of the call, as a read of a negative count does (S3) (the owner, 2026-12-13, issue 766, comment 7671177573, TB1, "index-out-of-range"),
    /// which the runtime's <c>NegativeCapacity</c> writes with the capacity on the line under the error line, as X10's position stands
    /// (the owner, 2026-12-13, issue 766, comment 7671177573, TB1b, "Plus a capacity line").
    /// </summary>
    private string EmitTextBuilderNew(CallExpression c, CallInfo info)
    {
        if (c.Arguments.Count == 0)
        {
            return "null";
        }

        var capacity = Arguments(c, info, _ => Types.Int, _ => false, _ => null, cConvention: false, owned: false).Single()["i32 ".Length..];
        var room = fn.Label("capacity");
        var negative = fn.Label("no.capacity");
        fn.CondBranch(fn.Value($"icmp sge i32 {capacity}, 0"), room, negative);
        fn.Block(negative);
        fn.Emit($"call void {RuntimeFunction("NegativeCapacity")}(i64 {fn.Value($"sext i32 {capacity} to i64")}, %kz.str {StringValue(unit.File)}, i32 {Number(c.Line)})");
        fn.Unreachable();
        fn.Block(room);
        var made = Helper("builder.new", "ptr", ["i32"], () =>
        {
            var some = fn.Label("some");
            var none = fn.Label("none");
            fn.CondBranch(fn.Value("icmp sgt i32 %a0, 0"), some, none);
            fn.Block(none);
            fn.Return("ptr null");
            fn.Block(some);
            var asked = fn.Alloca("i64", "asked");
            fn.Emit($"store i64 0, ptr {asked}");
            var items = fn.Value($"call ptr {StdFunction("ListAllocate")}(i64 {fn.Value("sext i32 %a0 to i64")}, i64 1, ptr {asked})");
            Refused(fn.Value($"icmp eq ptr {items}, null"), asked);
            fn.Return($"ptr {fn.Value($"call ptr {StdFunction("ListTakeOver")}(ptr {items}, i64 0)")}");
        });
        return fn.Value($"call ptr {made}(i32 {capacity})");
    }

    /// <summary>
    /// X15: <c>tb.Append(value)</c>, <c>tb.AppendLine()</c> and <c>tb.AppendLine(value)</c>: the value's text written at the end of the
    /// builder's bytes as an interpolation's hole writes it, an integer's digits in place with no text made of them (the owner, 2026-12-11,
    /// issue 766, answer 3), and after it for <c>AppendLine</c> one line feed, on every system, as <c>print</c> ends its line (A1). The
    /// value is read first and held, then the builder its place holds, as a list's <c>Add</c> reads its item first (M4, M7), so that
    /// <c>tb.Append(tb.ToString())</c> appends the text the builder held.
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

    /// <summary>
    /// X15: <c>tb.Insert(index, value)</c>, the value's text written at the byte <c>index</c>, as <c>Append</c> writes it at the end, the
    /// bytes from there on moved after it by a memmove, as Rust's <c>String::insert_str</c> moves them. A position outside the text raises
    /// <c>index-out-of-range</c>, and one inside a code point <c>not-char-boundary</c>, as a cut of <c>Substring</c> at it would (X2; the
    /// owner, 2026-12-11, issue 766, answer 4, assumed there), before the builder is copied or grows.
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

    /// <summary>
    /// X15: <c>tb.Replace(old, new)</c> in the three forms of a string's (X5), each occurrence of <c>old</c>, found from the left, none
    /// overlapping the one before, replaced by <c>new</c>, through the standard library's <c>Replace</c>, as Rust's <c>replace</c>: the
    /// builder takes the new block it makes, and lets go of its own; where nothing is found it keeps its block. The arguments are read
    /// and held first, then the builder its place holds (M4, M7). A block the system refuses ends the process (M9).
    /// </summary>
    private string? EmitBuilderReplace(CallExpression c, CallInfo info)
    {
        var member = (MemberAccess)Unwrap(c.Callee);
        var types = Enumerable.Range(0, 2).Select(slot => TypeOf(c.Arguments[info.Binding.ToList().IndexOf(slot)].Value)).ToList();
        List<string> arguments = null!;
        InRegion(() => arguments = Arguments(c, info, slot => types[slot], _ => false, _ => null, cConvention: false, owned: true));
        var values = arguments.Select(a => a[(a.IndexOf(' ', StringComparison.Ordinal) + 1)..]).ToList();
        var (old, m) = Needle(values[0], types[0]);
        var (replacement, k) = Needle(values[1], types[1]);
        var place = CollectionPlace(member.Target);
        var block = fn.Value($"load ptr, ptr {place}");
        var items = fn.Value($"call ptr {StdFunction("ListItems")}(ptr {block})");
        var made = fn.Alloca("i64", "made");
        var asked = fn.Alloca("i64", "asked");
        fn.Emit($"store i64 0, ptr {asked}");
        var result = fn.Value($"call ptr {StdFunction("Replace")}(ptr {items}, i64 {fn.Value($"sext i32 {ListCount(block)} to i64")}, ptr {old}, i64 {m}, ptr {replacement}, i64 {k}, ptr {made}, ptr {asked})");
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

    /// <summary>
    /// X15: <c>tb.ToString()</c>, a string that shares the builder's block, held once more, as <c>string.FromUtf8</c> shares a list's with
    /// no check, since a builder holds UTF-8 alone; the builder's write after it copies the block first (M3; the owner, 2026-12-11, issue 766,
    /// answer 1, assumed there), so that a build that ends in one <c>ToString()</c> copies nothing. <c>tb.ToString(startIndex, length)</c>
    /// is the part of that text <c>Substring</c> gives, with its errors (X2). The builder is held without a count of its own while the
    /// arguments are made: an argument that changes it is <c>changed-while-held</c> (M7).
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
        var value = arguments[slot];
        return (value[(value.IndexOf(' ', StringComparison.Ordinal) + 1)..], type, argument.Line);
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
