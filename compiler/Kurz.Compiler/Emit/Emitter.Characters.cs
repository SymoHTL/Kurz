using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Emit;

/// <summary>
/// T15, T16, T21 and X15: the characters of a string and of a <c>TextBuilder</c>, <c>s.Chars</c>. A loop over them decodes one code point at
/// a time from the text's bytes, their count and one at a position walk those bytes, and none of the three makes a list; <c>s.Chars</c>
/// anywhere else is a <c>List&lt;char&gt;</c>, four bytes for each code point (section 4 of the design record).
/// </summary>
public sealed partial class Emitter
{
    /// <summary>The text whose characters the expression names, <c>s</c> of <c>s.Chars</c>, a string or a <c>TextBuilder</c>; null for any other expression.</summary>
    private Expression? Characters(Expression e) =>
        Unwrap(e) is MemberAccess { Member: "Chars" } m && TypeOf(m.Target) is PrimitiveType { Kind: Primitive.String } or TextBuilderType ? m.Target : null;

    /// <summary>The address of the text's bytes and the count of them, of a string or of a builder, whose block is a list of bytes (X15).</summary>
    private (string Bytes, string Count) TextBytes(string value, KurzType type)
    {
        if (type is TextBuilderType)
        {
            var count = fn.Value($"zext i32 {ListCount(value)} to i64");
            return (fn.Value($"call ptr {StdFunction("ListItems")}(ptr {value})"), count);
        }

        var (bytes, length, _) = StringParts(value);
        return (bytes, length);
    }

    /// <summary>T16: <c>s.Chars.Count</c>, the code points of the text, counted in its bytes.</summary>
    private string CharacterCount(Expression text)
    {
        var (bytes, count) = TextBytes(EmitExpression(text), TypeOf(text));
        return fn.Value($"trunc i64 {fn.Value($"call i64 {StdFunction("CodePoints")}(ptr {bytes}, i64 {count})")} to i32");
    }

    /// <summary>T15, T21: <c>s.Chars</c> as a value, a list of the code points of the text <paramref name="value"/>.</summary>
    private string CharacterList(string value, KurzType type)
    {
        var (bytes, count) = TextBytes(value, type);
        var asked = fn.Alloca("i64", "asked");
        fn.Emit($"store i64 0, ptr {asked}");
        var list = fn.Value($"call ptr {StdFunction("CodePointList")}(ptr {bytes}, i64 {count}, ptr {asked})");
        Refused(fn.Value($"icmp ne i64 {fn.Value($"load i64, ptr {asked}")}, 0"), asked);
        return Temp(list, new ListType(Types.Char));
    }

    /// <summary>
    /// T15, T16: <c>s.Chars[i]</c>, the code point at the position counted from 0, found by a walk from the start of the text; a position
    /// outside them raises <c>index-out-of-range</c> at the line. The text is held to the end of the statement, since the index is read
    /// after it.
    /// </summary>
    private string Character(IndexExpression index, Expression target)
    {
        var type = TypeOf(target);
        var text = Temp(Owned(target), type);
        var indexType = TypeOf(index.Index);
        var position = Resize(EmitExpression(index.Index), indexType, Types.IsSigned(indexType) ? Types.Long : Types.ULong);
        var (bytes, count) = TextBytes(text, type);
        var start = fn.Value($"call i64 {StdFunction("CodePointStart")}(ptr {bytes}, i64 {count}, i64 {position})"); // a position past every `long` reads as a negative one, which no text has
        var inside = fn.Label("character");
        var outside = fn.Label("out.of.range");
        fn.CondBranch(fn.Value($"icmp slt i64 {start}, {count}"), inside, outside);
        fn.Block(outside);
        Raise(ErrorIds.IndexOutOfRange, index.Line);
        fn.Block(inside);
        return fn.Value($"call i32 {StdFunction("CodePointAt")}(ptr {bytes}, i64 {start}, ptr {fn.Alloca("i64", "width")})");
    }

    /// <summary>
    /// C6, T16: <c>for c in s.Chars</c> runs its block for each code point, in order, over the text as it stands at the loop's start:
    /// the loop holds the string, or the builder's block, which a write to the builder inside the block copies first (M3). Each is decoded
    /// where its round starts, and no list of them is made.
    /// </summary>
    private void EmitForInCharacters(ForInStatement f, Expression target)
    {
        var type = TypeOf(target);
        var text = Owned(target);
        regions[^1].Add((text, type)); // the statement's end, a `return` or a `break` lets go of it
        var slot = fn.Alloca("i32", f.Variable);
        slots[Model.DeclarationOf(f)] = slot;
        var (bytes, count) = TextBytes(text, type);
        var at = fn.Alloca("i64", "at");
        var width = fn.Alloca("i64", "width");
        fn.Emit($"store i64 0, ptr {at}");
        var check = fn.Label("check");
        var body = fn.Label("for");
        var next = fn.Label("next");
        var exit = fn.Label("endfor");
        fn.Block(check);
        var start = fn.Value($"load i64, ptr {at}");
        fn.CondBranch(fn.Value($"icmp slt i64 {start}, {count}"), body, exit);
        fn.Block(body);
        fn.Emit($"store i32 {fn.Value($"call i32 {StdFunction("CodePointAt")}(ptr {bytes}, i64 {start}, ptr {width})")}, ptr {slot}");
        fn.Emit($"store i64 {fn.Value($"add i64 {start}, {fn.Value($"load i64, ptr {width}")}")}, ptr {at}");
        loops.Push((exit, next, regions.Count, scopes.Count));
        EmitBlock(f.Body);
        loops.Pop();
        fn.Block(next);
        Turn(f.Line); // Z15
        fn.Branch(check);
        fn.Block(exit);
    }
}
