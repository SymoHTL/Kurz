using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using UnionType = Kurz.Compiler.Semantics.UnionType;
using VoidType = Kurz.Compiler.Semantics.VoidType;

namespace Kurz.Compiler.Emit;

/// <summary> M9: a map is the address of its block, null for a map that never took one (<c>Clear</c> and the <c>Remove</c> of the last entry leave an empty map
/// that holds its block); the block's functions are the standard library's (<c>std/std.kz</c>), a control byte of it says whether a slot holds an entry, 255
/// where it holds none and a probe ends at its group, never filled or emptied in a group that holds a 255 still, and 128 where its entry was removed in a group
/// with no 255, which a probe passes, and a slot holds an entry as <c>{ i64, K, V }</c>, the hash of its key, the key and the value, or as <c>{ K, V }</c> for a
/// key of one word (<see cref="KeepsHash"/>). A key's hash is the fast hash, or SipHash-1-3 under the keys of the map's block once an insert's probe passed the
/// bound and the map switched (section 4; <see cref="SwitchBody"/>): of a string's UTF-8 bytes, of a time of 128 bits its 16 bytes, of a <c>double</c> or a
/// <c>float</c> the bits of its <c>double</c>, every NaN as one NaN and -0.0 as 0.0, of any other key of one value widened to 64 bits (<see cref="Word"/>), and
/// of the hashes of a <c>data</c> value's fields, of a list's items or of a union's tag and value, as words.
/// </summary>
public sealed partial class Emitter
{
    // the IR types of the entries defined in the module
    private readonly HashSet<string> entries = new(StringComparer.Ordinal);

    /// <summary>The map values a loop over a map holds, by the function they are values of: the end of their region ends the loop's hold of the block (<c>MapWalk</c>).</summary>
    private readonly HashSet<(IrFunction Function, string Value)> walkedMaps = [];

    /// <summary>
    /// The IR type of an entry in a slot of the map's block: the hash of its key, the key and the value where the map keeps the hash
    /// (<see cref="KeepsHash"/>), else the key and the value.
    /// </summary>
    private string EntryType(MapType type)
    {
        var name = $"%\"entry.{Lower.Mangle(type)}\"";
        if (entries.Add(name))
        {
            module.Global(KeepsHash(type.Key) ? $"{name} = type {{ i64, {Ir(type.Key)}, {Ir(type.Value)} }}" : $"{name} = type {{ {Ir(type.Key)}, {Ir(type.Value)} }}");
        }

        return name;
    }

    /// <summary> Whether a map of the key type keeps each entry's hash in its slot, the one definition every layout of an entry, every lookup and every move of an
    /// entry follows. A key of a kind whose hash can read more than one word keeps it, as .NET's <c>Dictionary</c> keeps each entry's hash code, so that a growth
    /// does not hash the key again: a string's bytes, a time of 128 bits, a <c>data</c> value's fields, a list's items, a union's tag and value, the fields of an
    /// instance that does not compare by identity, by its content (K4) or by the fields it names (K5), a value of an interface (K6); a <c>data</c> value of one
    /// <c>int</c> keeps it too. A key of one word, an integer, a <c>bool</c>, a <c>char</c>, an enum's value, a time of 64 bits, a <c>double</c>, a <c>float</c> or
    /// an instance that compares by identity, whose hash is the fast hash of the one word, its address for the instance, or SipHash-1-3 under the block's keys
    /// after the map switched (<see cref="KeyHash"/>), keeps none, as hashbrown's buckets keep none, and a growth hashes it again. Measured on issue 21 (item 14):
    /// without the hash a <c>Map&lt;int, int&gt;</c> of 1,000,000 entries took its million <c>Remove</c>s in half the time and its walk in three quarters, while
    /// maps of 200,000 keys of a <c>data</c> value of two strings and of a list of 4 <c>int</c>s grew 36% and 31% slower (the bytes <c>allocation-failed</c> names
    /// for a map's block follow the layout, whose speed goes before them; they are the one place a program sees it, <c>compiler/README.md</c>).
    /// </summary>
    internal static bool KeepsHash(KurzType key) => key switch
    {
        PrimitiveType { Kind: Primitive.String } => true,
        ClassType c => !c.Symbol.ComparesByIdentity, // K4: an instance that compares by identity is hashed by its address
        InterfaceType => true, // K6 with K13: hashed through its class's table, by the content of an instance whose class compares by it
        DataType or ListType or UnionType => true,
        _ => Lower.IrType(key) == "i128",
    };

    /// <summary>The address of the key of the entry in <paramref name="slot"/>.</summary>
    private string KeyAt(MapType type, string slot) =>
        fn.Value($"getelementptr {EntryType(type)}, ptr {slot}, i32 0, i32 {(KeepsHash(type.Key) ? 1 : 0)}");

    /// <summary>The address of the value of the entry in <paramref name="slot"/>.</summary>
    private string ValueAt(MapType type, string slot) =>
        fn.Value($"getelementptr {EntryType(type)}, ptr {slot}, i32 0, i32 {(KeepsHash(type.Key) ? 2 : 1)}");

    /// <summary>The bytes a slot of the map's block takes, as LLVM lays out its entry.</summary>
    private string EntrySize(MapType type)
    {
        var end = fn.Value($"getelementptr {EntryType(type)}, ptr null, i32 1");
        return fn.Value($"ptrtoint ptr {end} to i64");
    }

    /// <summary>
    /// The hash of a key under the hash of the map's block, the fast hash or SipHash-1-3 under its keys: of a string's bytes, of a time of 128 bits' 16 bytes, of any other value of
    /// one word's 8 bytes, and of a <c>data</c> value, a list or a union made of words by <see cref="HashBody"/>, so that two keys equal
    /// by <see cref="Equal"/> have one hash (D3).
    /// </summary>
    private string KeyHash(string block, string key, KurzType type)
    {
        switch (type)
        {
            case PrimitiveType { Kind: Primitive.String }:
                {
                    var bytes = fn.Value($"extractvalue %kz.str {key}, 0");
                    var count = fn.Value($"and i64 {fn.Value($"extractvalue %kz.str {key}, 1")}, 9223372036854775807"); // without the mark of a block
                    return fn.Value($"call i64 {StdFunction("MapHash")}(ptr {block}, ptr {bytes}, i64 {count})");
                }

            case ClassType c when c.Symbol.ComparesByIdentity:
                {
                    // K4: an instance that compares by identity hashes its address, which its count keeps while it is a key
                    var slot = fn.Alloca("i64", "key");
                    fn.Emit($"store i64 {fn.Value($"ptrtoint ptr {Address(key, c.Symbol)} to i64")}, ptr {slot}");
                    return fn.Value($"call i64 {StdFunction("MapHash")}(ptr {block}, ptr {slot}, i64 8)");
                }

            case ActorType:
                {
                    // U12: a reference hashes its actor's number, its second word, which reads no record, so that a reference whose actor
                    // ended hashes too (section 6)
                    var slot = fn.Alloca("i64", "key");
                    fn.Emit($"store i64 {fn.Value($"extractvalue %kz.actor {key}, 1")}, ptr {slot}");
                    return fn.Value($"call i64 {StdFunction("MapHash")}(ptr {block}, ptr {slot}, i64 8)");
                }

            case ClassType c when Layout.Fat(c.Symbol):
                return HashThroughTable(block, key, c.Symbol); // K13: by the hash of the instance's class
            case InterfaceType face:
                hashedThroughInterface.Add(face.Symbol);
                return HashPair(block, key); // K13 with K6: by the hash of the instance's class, which its table for the interface holds

            case DataType or ListType or UnionType or ClassType:
                {
                    var name = Helper($"hash.{Lower.Mangle(type)}", "i64", ["ptr", Ir(type)], () => HashBody(type));
                    return fn.Value($"call i64 {name}(ptr {block}, {Ir(type)} {key})");
                }

            case PrimitiveType p when Types.IsFloating(p):
                {
                    // section 4: a key compares as C#'s `double.Equals`, NaN equal to NaN and -0.0 to 0.0 (Equal), so every NaN hashes as
                    // the one NaN and -0.0 as 0.0, as .NET's `double.GetHashCode` does
                    var wide = p.Kind == Primitive.Double ? key : fn.Value($"fpext float {key} to double");
                    var bits = fn.Value($"bitcast double {wide} to i64");
                    var zero = fn.Value($"select i1 {fn.Value($"fcmp oeq double {wide}, 0.0")}, i64 0, i64 {bits}");
                    var one = fn.Value($"select i1 {fn.Value($"fcmp uno double {wide}, {wide}")}, i64 9221120237041090560, i64 {zero}");
                    var slot = fn.Alloca("i64", "key");
                    fn.Emit($"store i64 {one}, ptr {slot}");
                    return fn.Value($"call i64 {StdFunction("MapHash")}(ptr {block}, ptr {slot}, i64 8)");
                }

            case PrimitiveType p when Ir(p) == "i128":
                {
                    var wide = fn.Alloca("i128", "key");
                    fn.Emit($"store i128 {key}, ptr {wide}");
                    return fn.Value($"call i64 {StdFunction("MapHash")}(ptr {block}, ptr {wide}, i64 16)");
                }

            default:
                {
                    var slot = fn.Alloca("i64", "key");
                    fn.Emit($"store i64 {Word(key, type)}, ptr {slot}");
                    return fn.Value($"call i64 {StdFunction("MapHash")}(ptr {block}, ptr {slot}, i64 8)");
                }
        }
    }

    /// <summary>A key of one word as an <c>i64</c>: a signed integer widened by its sign, an unsigned one, a <c>bool</c>, a <c>char</c>, an enum's value and a set of flags by zeros.</summary>
    private string Word(string value, KurzType type) => type switch
    {
        _ when Ir(type) == "i64" => value,
        PrimitiveType { Kind: Primitive.Bool or Primitive.Char } or EnumType or FlagsType => fn.Value($"zext {Ir(type)} {value} to i64"),
        _ => Resize(value, type, Types.IsSigned(type) ? Types.Long : Types.ULong),
    };

    /// <summary>
    /// The helper of the hash of a <c>data</c> value, a list, a union or an instance that compares by its fields, the map's block in
    /// <c>%a0</c> and the value in <c>%a1</c>: the SipHash-1-3 of words, one for each field's hash, each item's hash, or the union's tag
    /// and its value's hash, and first the number of the type a block holds, as <see cref="EqualBody"/> compares them (D3, D15, K5).
    /// </summary>
    /// <summary>K13 with M9: the hash of an instance of the class by its address, <c>%a1</c>, under the keys of a map's block, <c>%a0</c>, as <see cref="KeyHash"/> gives it, which the class's table holds.</summary>
    private string ClassHash(ClassSymbol symbol) => symbol.ComparesByIdentity
        ? Helper("hash.identity", "i64", ["ptr", "ptr"], () =>
        {
            var slot = fn.Alloca("i64", "key");
            fn.Emit($"store i64 {fn.Value("ptrtoint ptr %a1 to i64")}, ptr {slot}");
            fn.Return($"i64 {fn.Value($"call i64 {StdFunction("MapHash")}(ptr %a0, ptr {slot}, i64 8)")}");
        })
        : Helper($"hash.class.{symbol.Linked}", "i64", ["ptr", "ptr"], () => HashBody(new ClassType(symbol)));

    private void HashBody(KurzType type)
    {
        var state = fn.Alloca("[5 x i64]", "hash");
        fn.Emit($"call void {StdFunction("HashStart")}(ptr %a0, ptr {state})");
        void Add(string word) => fn.Emit($"call void {StdFunction("HashWord")}(ptr {state}, i64 {word})");
        string End() => fn.Value($"call i64 {StdFunction("HashEnd")}(ptr {state})");
        switch (type)
        {
            case ListType list:
                EachItem("%a1", list.Element, item => Add(KeyHash("%a0", item, list.Element)));
                break;
            case UnionType union:
                {
                    var tag = Tag("%a1", union);
                    var bits = layout.TagBits(union);
                    Add(bits == 64 ? tag : fn.Value($"zext i{Number(bits)} {tag} to i64"));
                    ByCase(tag, union, union.Cases, c =>
                    {
                        if (c is not (NullType or VoidType))
                        {
                            Add(KeyHash("%a0", Payload("%a1", union, c), c));
                        }

                        fn.Return($"i64 {End()}");
                    });
                    return;
                }

            case DataType d when layout.IsBlock(d):
                {
                    Add(fn.Value($"zext i32 {BlockNumber("%a1", d)} to i64"));
                    ByNumber("%a1", d, held =>
                    {
                        if (Unbuilt(held))
                        {
                            return;
                        }

                        var block = layout.Block(held);
                        var types = Layout.Fields(held);
                        for (var i = 0; i < types.Count; i++)
                        {
                            Add(KeyHash("%a0", fn.Value($"load {Ir(types[i])}, ptr {FieldPointer(block, "%a1", i)}"), types[i]));
                        }

                        fn.Return($"i64 {End()}");
                    });
                    return;
                }

            case DataType d:
                {
                    var types = Layout.Fields(d);
                    for (var i = 0; i < types.Count; i++)
                    {
                        Add(KeyHash("%a0", fn.Value($"extractvalue {Ir(d)} %a1, {Number(i)}"), types[i]));
                    }

                    break;
                }

            case ClassType c:
                foreach (var field in c.Symbol.FieldsThatCount)
                {
                    // K5: the hash of the fields that count, so that two instances equal by them have one hash
                    var pointer = InstanceFieldPointer(c.Symbol, "%a1", c.Symbol.Fields.IndexOf(field));
                    Add(KeyHash("%a0", fn.Value($"load {Ir(field.Type)}, ptr {pointer}"), field.Type));
                }

                break;
        }

        fn.Return($"i64 {End()}");
    }

    /// <summary> The helper that finds the slot of a key's entry in a map's block, <c>%a0</c>, by the key, <c>%a1</c>, and its hash, <c>%a2</c>: the
    /// slot's address, or null where the map has no entry of the key. It reads a group's 8 control bytes as one word and marks the bytes equal to the
    /// hash's control byte as hashbrown's generic group does (a byte after a match can be marked too, which the comparison of the hash and the key
    /// settles); a group with a slot of 255, which holds no entry, ends the probe, and one of 128, whose entry was removed, does not. A probe that
    /// passes more than 512 slots, 65 groups without a slot of 255, in a block on the fast hash that no loop over a map and no text of a map holds,
    /// rehashes the block in place onto SipHash-1-3 and finds the key again under its new hash (section 4: a read's lookup, <c>map[key]</c>'s and
    /// <c>ContainsKey</c>'s; the bound, and the lookups of <c>m[k] = v</c> and <c>Remove</c>, assumed there; the loop's hold, and the text's assumed
    /// there): past the bound the lookup gives what <see cref="FarEntry"/> gives.
    /// </summary>
    private string FindEntry(MapType type) => Helper($"find.{Lower.Mangle(type)}", "ptr", ["ptr", Ir(type.Key), "i64"], () => ProbeBody(type, far: false));

    /// <summary>
    /// The helper a lookup past the bound hands its probe to, with the map's block, <c>%a0</c>, the key, <c>%a1</c>, and its hash,
    /// <c>%a2</c>, alone: where <c>MapLongLookup</c> says the block rehashes, it rehashes it and finds the key again under its new hash;
    /// where it does not, it probes again from the hash's first group with no bound, passing again the groups the lookup passed. It is
    /// out of line and cold, and the lookup returns what it gives, so that the lookup does not call itself, keeps neither the test nor a
    /// second hash in its body, and hands the call none of its loop's values: the lookup stays small enough for its callers to take it
    /// in.
    /// </summary>
    private string FarEntry(MapType type) =>
        Helper($"far.{Lower.Mangle(type)}", "ptr", ["ptr", Ir(type.Key), "i64"], () => ProbeBody(type, far: true), "noinline", "cold");

    /// <summary>The body of <see cref="FindEntry"/> or, where <paramref name="far"/> is set, of <see cref="FarEntry"/>.</summary>
    private void ProbeBody(MapType type, bool far)
    {
        if (far)
        {
            var rehash = fn.Label("rehash");
            var kept = fn.Label("kept");
            fn.CondBranch(fn.Value($"call i1 {StdFunction("MapLongLookup")}(ptr %a0)"), rehash, kept);
            fn.Block(rehash);
            fn.Emit($"call void {Rehash(type)}(ptr %a0)");
            fn.Return($"ptr {fn.Value($"call ptr {FindEntry(type)}(ptr %a0, {Ir(type.Key)} %a1, i64 {KeyHash("%a0", "%a1", type.Key)})")}");
            fn.Block(kept);
        }

        const string ones = "72340172838076673"; // 0x0101010101010101
        const string highs = "-9187201950435737472"; // 0x8080808080808080
        module.Declare("declare i64 @llvm.cttz.i64(i64, i1)");
        var entry = EntryType(type);
        var mask = fn.Value($"sub i64 {fn.Value($"sext i32 {fn.Value($"call i32 {StdFunction("MapRoom")}(ptr %a0)")} to i64")}, 1");
        var control = fn.Value($"call ptr {StdFunction("MapControl")}(ptr %a0)");
        var slots = fn.Value($"call ptr {StdFunction("MapSlots")}(ptr %a0)");
        var pattern = fn.Value($"mul i64 {fn.Value($"and i64 {fn.Value("lshr i64 %a2, 56")}, 127")}, {ones}");
        var at = fn.Alloca("i64", "group");
        var step = fn.Alloca("i64", "step");
        var marks = fn.Alloca("i64", "marks");
        fn.Emit($"store i64 {fn.Value($"and i64 {fn.Value($"and i64 %a2, {mask}")}, -8")}, ptr {at}");
        fn.Emit($"store i64 0, ptr {step}");
        var group = fn.Label("group");
        var check = fn.Label("marks");
        var mark = fn.Label("mark");
        var same = fn.Label("same.hash");
        var after = fn.Label("marks.done");
        var next = fn.Label("next");
        var none = fn.Label("none");
        fn.Branch(group);
        fn.Block(group);
        var position = fn.Value($"load i64, ptr {at}");
        var word = fn.Value($"load i64, ptr {fn.Value($"getelementptr i8, ptr {control}, i64 {position}")}");
        var differ = fn.Value($"xor i64 {word}, {pattern}");
        var zeros = fn.Value($"and i64 {fn.Value($"and i64 {fn.Value($"sub i64 {differ}, {ones}")}, {fn.Value($"xor i64 {differ}, -1")}")}, {highs}");
        fn.Emit($"store i64 {zeros}, ptr {marks}");
        fn.Branch(check);
        fn.Block(check);
        var left = fn.Value($"load i64, ptr {marks}");
        fn.CondBranch(fn.Value($"icmp eq i64 {left}, 0"), after, mark);
        fn.Block(mark);
        var i = fn.Value($"add i64 {position}, {fn.Value($"lshr i64 {fn.Value($"call i64 @llvm.cttz.i64(i64 {left}, i1 true)")}, 3")}");
        fn.Emit($"store i64 {fn.Value($"and i64 {left}, {fn.Value($"sub i64 {left}, 1")}")}, ptr {marks}");
        var slot = fn.Value($"getelementptr {entry}, ptr {slots}, i64 {i}");
        if (KeepsHash(type.Key))
        {
            fn.CondBranch(fn.Value($"icmp eq i64 {fn.Value($"load i64, ptr {slot}")}, %a2"), same, check);
        }
        else
        {
            fn.Branch(same); // the key compared where its byte matches, as hashbrown compares it
        }

        fn.Block(same);
        var key = fn.Value($"load {Ir(type.Key)}, ptr {KeyAt(type, slot)}");
        var equal = Equal(key, "%a1", type.Key, 0);
        var hit = fn.Label("hit");
        fn.CondBranch(equal, hit, check);
        fn.Block(hit);
        fn.Return($"ptr {slot}");
        fn.Block(after);
        var empty = fn.Value($"and i64 {fn.Value($"and i64 {word}, {fn.Value($"shl i64 {word}, 1")}")}, {highs}"); // the bytes of 255, as hashbrown's `match_empty`: 128 has bit 6 clear
        fn.CondBranch(fn.Value($"icmp ne i64 {empty}, 0"), none, next); // a slot of 255 ends the probe
        fn.Block(next);
        var stepped = fn.Value($"add i64 {fn.Value($"load i64, ptr {step}")}, 8");
        fn.Emit($"store i64 {stepped}, ptr {step}");
        var onward = fn.Value($"and i64 {fn.Value($"add i64 {position}, {stepped}")}, {mask}"); // the last group followed by the first
        if (!far)
        {
            var bound = fn.Label("bound");
            var on = fn.Label("onward");
            fn.CondBranch(fn.Value($"icmp eq i64 {stepped}, 520"), bound, on); // 65 groups without a slot of 255: past 512 slots (section 4)
            fn.Block(bound);
            fn.Return($"ptr {fn.Value($"call ptr {FarEntry(type)}(ptr %a0, {Ir(type.Key)} %a1, i64 %a2)")}");
            fn.Block(on);
        }

        fn.Emit($"store i64 {onward}, ptr {at}");
        fn.Branch(group);
        fn.Block(none);
        fn.Return("ptr null");
    }

    /// <summary>
    /// The helper that places every entry of the map's block <c>%a0</c> again under its key's hash, in place (<see cref="RehashBody"/>):
    /// a lookup's past the bound, onto SipHash-1-3, and a copy's of a map whose keys reach a class instance, under the hash the copy took
    /// from its source with its keys, once the run filled every key it copied (<see cref="FillMap"/>).
    /// </summary>
    private string Rehash(MapType type) => Helper($"rehash.{Lower.Mangle(type)}", "void", ["ptr"], () => RehashBody(type));

    /// <summary>
    /// The body of <see cref="Rehash"/>, which rehashes the map's block, <c>%a0</c>, in place under the hash it is on: onto SipHash-1-3,
    /// which <c>MapLongLookup</c> marked it as on, or, for a copy, under its source's (<see cref="FillMap"/>),
    /// as hashbrown's <c>rehash_in_place</c> does, so that every value that holds the block finds its entries: every entry marked as not
    /// yet placed (<c>MapRehashMark</c>), then, for each slot that holds such an entry, its key's hash under the block's keys, as
    /// hashbrown's <c>rehash_in_place</c> calls its hasher for the slot, written into the entry where the map keeps the hash
    /// (<see cref="KeepsHash"/>), and the entry put in the first slot of its probe whose control byte is 255 or 128, or left in its
    /// own slot where that one is in the same group of 8 (<c>MapRehashPlace</c>), until the slot holds no entry marked so: the one it
    /// changed places with is the next. A key of one word, whose slot keeps no hash, is so placed by the hash of its key, and every
    /// key is hashed once.
    /// </summary>
    private void RehashBody(MapType type)
    {
        var entry = EntryType(type);
        var size = EntrySize(type);
        fn.Emit($"call void {StdFunction("MapRehashMark")}(ptr %a0)");
        var room = fn.Value($"sext i32 {fn.Value($"call i32 {StdFunction("MapRoom")}(ptr %a0)")} to i64");
        var control = fn.Value($"call ptr {StdFunction("MapControl")}(ptr %a0)");
        var slots = fn.Value($"call ptr {StdFunction("MapSlots")}(ptr %a0)");
        var counter = fn.Alloca("i64", "slot");
        fn.Emit($"store i64 0, ptr {counter}");
        var check = fn.Label("slots");
        var body = fn.Label("slot");
        var held = fn.Label("entry");
        var next = fn.Label("slot.next");
        var done = fn.Label("slots.done");
        fn.Branch(check);
        fn.Block(check);
        var i = fn.Value($"load i64, ptr {counter}");
        fn.CondBranch(fn.Value($"icmp slt i64 {i}, {room}"), body, done);
        fn.Block(body);
        var mark = fn.Value($"load i8, ptr {fn.Value($"getelementptr i8, ptr {control}, i64 {i}")}");
        fn.CondBranch(fn.Value($"icmp eq i8 {mark}, -128"), held, next); // 128: an entry not yet placed under its new hash (MapRehashPlace)
        fn.Block(held);
        var slot = fn.Value($"getelementptr {entry}, ptr {slots}, i64 {i}");
        var hash = KeyHash("%a0", fn.Value($"load {Ir(type.Key)}, ptr {KeyAt(type, slot)}"), type.Key);
        if (KeepsHash(type.Key))
        {
            fn.Emit($"store i64 {hash}, ptr {slot}");
        }

        fn.Emit($"call void {StdFunction("MapRehashPlace")}(ptr %a0, i64 {size}, i64 {i}, i64 {hash})");
        fn.Branch(body); // the slot holds the entry placed, none, or the one it changed places with, marked 128
        fn.Block(next);
        fn.Emit($"store i64 {fn.Value($"add i64 {i}, 1")}, ptr {counter}");
        fn.Branch(check);
        fn.Block(done);
        fn.Return(null);
    }

    /// <summary><paramref name="each"/> for the key and the value of every entry of the map's block, in the order of its slots (M10) or <paramref name="backward"/>.</summary>
    private void EachEntry(string block, MapType type, Action<string, string> each, bool backward = false)
    {
        var entry = EntryType(type);
        var next = fn.Label("slot.next");
        var done = fn.Label("slots.done");
        EachSlot(block, entry, next, done, slot =>
        {
            var key = fn.Value($"load {Ir(type.Key)}, ptr {KeyAt(type, slot)}");
            var value = fn.Value($"load {Ir(type.Value)}, ptr {ValueAt(type, slot)}");
            each(key, value);
        }, backward);
        fn.Block(done);
    }

    /// <summary>
    /// The walk of the slots with an entry of a map's block, of entries of the IR type <paramref name="entry"/>, in the order of
    /// its slots (M10), as hashbrown's <c>RawIterRange</c> walks them, but 64 slots at a time: those of them with an entry are the bits of
    /// one number (<c>MapFull</c> of <c>std/</c>), taken lowest first by counting trailing zeros, each bit cleared before
    /// <paramref name="body"/> runs with the slot's address.
    /// <paramref name="onward"/>, where the body goes on to the next slot, is started here after the body; the walk ends at
    /// <paramref name="done"/>, which the caller starts. <paramref name="backward"/> walks the same slots in the reverse order: the
    /// 64 slots of the last number first, and of each the highest first, by counting leading zeros.
    /// </summary>
    private void EachSlot(string block, string entry, string onward, string done, Action<string> body, bool backward = false)
    {
        module.Declare(backward ? "declare i64 @llvm.ctlz.i64(i64, i1)" : "declare i64 @llvm.cttz.i64(i64, i1)");
        var room = fn.Value($"sext i32 {fn.Value($"call i32 {StdFunction("MapRoom")}(ptr {block})")} to i64");
        var control = fn.Value($"call ptr {StdFunction("MapControl")}(ptr {block})");
        var slots = fn.Value($"call ptr {StdFunction("MapSlots")}(ptr {block})");
        var group = fn.Alloca("i64", "group");
        var marks = fn.Alloca("i64", "full");
        fn.Emit($"store i64 {(backward ? fn.Value($"and i64 {fn.Value($"add i64 {room}, 63")}, -64") : "-64")}, ptr {group}"); // past the last group the forward walk reads
        fn.Emit($"store i64 0, ptr {marks}");
        var check = fn.Label("full");
        var load = fn.Label("group.next");
        var read = fn.Label("group");
        var take = fn.Label("slot");
        fn.Block(check);
        var left = fn.Value($"load i64, ptr {marks}");
        fn.CondBranch(fn.Value($"icmp eq i64 {left}, 0"), load, take);
        fn.Block(load);
        var at = fn.Value($"{(backward ? "sub" : "add")} i64 {fn.Value($"load i64, ptr {group}")}, 64");
        fn.Emit($"store i64 {at}, ptr {group}");
        fn.CondBranch(fn.Value(backward ? $"icmp sge i64 {at}, 0" : $"icmp slt i64 {at}, {room}"), read, done);
        fn.Block(read);
        var from = fn.Value($"getelementptr i8, ptr {control}, i64 {at}");
        fn.Emit($"store i64 {fn.Value($"call i64 {StdFunction("MapFull")}(ptr {from}, i64 {fn.Value($"sub i64 {room}, {at}")})")}, ptr {marks}");
        fn.Branch(check);
        fn.Block(take);
        string i;
        if (backward)
        {
            var high = fn.Value($"sub i64 63, {fn.Value($"call i64 @llvm.ctlz.i64(i64 {left}, i1 true)")}");
            i = fn.Value($"add i64 {fn.Value($"load i64, ptr {group}")}, {high}");
            fn.Emit($"store i64 {fn.Value($"xor i64 {left}, {fn.Value($"shl i64 1, {high}")}")}, ptr {marks}");
        }
        else
        {
            i = fn.Value($"add i64 {fn.Value($"load i64, ptr {group}")}, {fn.Value($"call i64 @llvm.cttz.i64(i64 {left}, i1 true)")}");
            fn.Emit($"store i64 {fn.Value($"and i64 {left}, {fn.Value($"sub i64 {left}, 1")}")}, ptr {marks}");
        }

        body(fn.Value($"getelementptr {entry}, ptr {slots}, i64 {i}"));
        fn.Block(onward);
        fn.Branch(check);
    }

    /// <summary>
    /// M9: <c>map[key]</c>, the value of the key's entry or <c>null</c>, a value of its own that the caller makes a temporary of: the
    /// entry's value counted once more, since the map keeps its count, so that nothing that changes the map afterwards reaches it. The
    /// map is read before its key and held without a count of its own while the key is made: a key that changes the map,
    /// <c>m[F(mut m)]</c> or <c>m[m.Remove(k) ?? d]</c>, is the checker's <c>changed-while-held</c> (M7; <c>CheckerTests</c>).
    /// </summary>
    private string EmitMapRead(IndexExpression index, MapType type)
    {
        var map = EmitPath(index.Target);
        var key = Convert(EmitExpression(index.Index), TypeOf(index.Index), type.Key, index.Index.Line);
        var result = type.Entry;
        var get = Helper($"get.{Lower.Mangle(type)}", Ir(result), ["ptr", Ir(type.Key)], () =>
        {
            var look = fn.Label("look");
            var absent = fn.Label("absent");
            var present = fn.Label("present");
            fn.CondBranch(fn.Value("icmp eq ptr %a0, null"), absent, look);
            fn.Block(look);
            var slot = fn.Value($"call ptr {FindEntry(type)}(ptr %a0, {Ir(type.Key)} %a1, i64 {KeyHash("%a0", "%a1", type.Key)})");
            fn.CondBranch(fn.Value($"icmp eq ptr {slot}, null"), absent, present);
            fn.Block(present);
            var value = fn.Value($"load {Ir(type.Value)}, ptr {ValueAt(type, slot)}");
            var read = type.Value is WeakRefType weak ? Upgraded(value, weak) : AsResult(result, type.Value, Retained(value, type.Value), index.Line); // R3
            fn.Return($"{Ir(result)} {read}");
            fn.Block(absent);
            fn.Return($"{Ir(result)} {MakeUnion(result, Types.Null, "zeroinitializer")}");
        });
        return Temp(fn.Value($"call {Ir(result)} {get}(ptr {map}, {Ir(type.Key)} {key})"), result);
    }

    /// <summary> An entry's value as the result of a read or a <c>Remove</c>: a value of the nullable type (<see cref="WithNull"/>), a
    /// union's cases among its cases (section 4), or as it is where the values are nullable (section 4). <paramref name="line"/> is the
    /// line of the read or the <c>Remove</c> that builds the helper of its map's type, the first of them, which a <c>not supported</c> of
    /// the conversion names.
    /// </summary>
    private string AsResult(UnionType result, KurzType value, string v, int line) => Types.Same(result, value) ? v : WithNull(result, value, v, line);

    /// <summary>
    /// M9, M4: <c>map[key] = value</c> on a <c>mut</c> variable or parameter, or on a path of fields from one: the value first, then
    /// the key, then the map the variable holds as they left it, as a path assignment reads its value first (M4). The map takes both
    /// over: a block other values hold is copied before the write (M3), the entry of the key takes the value and lets go of its old
    /// one and of the key given, and a new entry takes both, in the first slot of its probe without an entry, in a block made anew
    /// where that slot is of 255 and the block has no room left.
    /// </summary>
    private void EmitMapWrite(Assignment a, IndexExpression index, MapType type)
    {
        string value = null!;
        string key = null!;
        InRegion(() =>
        {
            value = Convert(Owned(a.Value), TypeOf(a.Value), type.Value, a.Value.Line);
            IndexesFirst(index.Target);
            key = Convert(Owned(index.Index), TypeOf(index.Index), type.Key, index.Index.Line);
        });
        var place = CollectionPlace(index.Target);
        CanSetNull(type.Value, TypeOf(a.Value));
        fn.Emit($"call void {SetEntry(type)}(ptr {place}, {Ir(type.Key)} {key}, {Ir(type.Value)} {value})");
    }

    /// <summary>The helper of <c>map[key] = value</c> (<see cref="SetBody"/>).</summary>
    private string SetEntry(MapType type) => Helper($"set.{Lower.Mangle(type)}", "void", ["ptr", Ir(type.Key), Ir(type.Value)], () => SetBody(type));

    /// <summary>The helper that adds an entry whose key the map has not, false with the map and the entry as they were where it has it (H13).</summary>
    private string AddEntry(MapType type) => Helper($"set.once.{Lower.Mangle(type)}", "i1", ["ptr", Ir(type.Key), Ir(type.Value)], () => SetBody(type, once: true));

    /// <summary>M9: the thread's keys taken for the block of a map without one, and the end of the program where the system gave no randomness for them.</summary>
    private void Keyed()
    {
        var keyed = fn.Label("keyed");
        var random = fn.Label("random");
        fn.CondBranch(fn.Value($"call i1 {StdFunction("MapKeys")}()"), keyed, random);
        fn.Block(random);
        fn.Emit($"call void {RuntimeFunction("RandomFailed")}()");
        fn.Unreachable();
        fn.Block(keyed);
    }

    /// <summary>The body of the helper of <c>map[key] = value</c>: the place of the map in <c>%a0</c>, the key in <c>%a1</c> and the value in <c>%a2</c>, both of which the map takes over.</summary>
    private void SetBody(MapType type, bool once = false)
    {
        var size = EntrySize(type);
        var asked = fn.Alloca("i64", "asked");
        fn.Emit($"store i64 0, ptr {asked}");
        var block = fn.Value("load ptr, ptr %a0");
        var first = fn.Label("first");
        var held = fn.Label("held");
        var copy = fn.Label("copy");
        var ready = fn.Label("ready");
        var failed = fn.Label("failed");
        fn.CondBranch(fn.Value($"icmp eq ptr {block}, null"), first, held);
        fn.Block(first);
        Keyed();
        var made = fn.Value($"call ptr {StdFunction("MapNew")}(i64 {size}, ptr {asked})");
        var keepMade = fn.Label("made");
        fn.CondBranch(fn.Value($"icmp eq ptr {made}, null"), failed, keepMade);
        fn.Block(keepMade);
        fn.Emit($"store ptr {made}, ptr %a0");
        fn.Branch(ready);
        fn.Block(held);
        if (ChangesInPlace(type))
        {
            // issue K1202: an entry that is there already is written in the block that calls on its entries hold beside this map alone, and a new one in a copy
            var others = fn.Label("others");
            var alone = fn.Label("alone");
            fn.CondBranch(fn.Value($"call i1 {StdFunction("MapShared")}(ptr {block})"), others, ready);
            fn.Block(others);
            fn.CondBranch(SharedForChange(block, type), copy, alone);
            fn.Block(alone);
            fn.CondBranch(fn.Value($"icmp eq ptr {fn.Value($"call ptr {EntryPeek(type)}(ptr {block}, {Ir(type.Key)} %a1)")}, null"), copy, ready);
        }
        else
        {
            fn.CondBranch(fn.Value($"call i1 {StdFunction("MapShared")}(ptr {block})"), copy, ready);
        }

        fn.Block(copy);
        var copied = fn.Value($"call ptr {StdFunction("MapCopy")}(ptr {block}, i64 {size}, ptr {asked})"); // which lowers the old block's count
        var keepCopy = fn.Label("copied");
        fn.CondBranch(fn.Value($"icmp eq ptr {copied}, null"), failed, keepCopy);
        fn.Block(keepCopy);
        KeepEntries(copied, type);
        fn.Emit($"store ptr {copied}, ptr %a0");
        fn.Branch(ready);
        fn.Block(ready);
        var current = fn.Value("load ptr, ptr %a0");
        var hash = KeyHash(current, "%a1", type.Key);
        var fast = fn.Value($"call i1 {StdFunction("MapFastHash")}(ptr {current})");
        var slot = fn.Value($"call ptr {FindEntry(type)}(ptr {current}, {Ir(type.Key)} %a1, i64 {hash})");
        var found = fn.Label("found");
        var absent = fn.Label("absent");
        fn.CondBranch(fn.Value($"icmp eq ptr {slot}, null"), absent, found);
        fn.Block(found);
        if (once)
        {
            fn.Return("i1 false");
        }
        else
        {
            StoreReached("%a2", type.Value, ValueAt(type, slot));
            if (Counted(type.Key))
            {
                Release("%a1", type.Key); // the entry keeps its own key
            }

            fn.Return(null);
        }

        fn.Block(absent);
        var hashed = fn.Alloca("i64", "hash");
        fn.Emit($"store i64 {hash}, ptr {hashed}");
        var rehashed = fn.Label("rehashed");
        var hashKept = fn.Label("hash.kept");
        var moved = fn.Value($"and i1 {fast}, {fn.Value($"xor i1 {fn.Value($"call i1 {StdFunction("MapFastHash")}(ptr {current})")}, true")}");
        fn.CondBranch(moved, rehashed, hashKept); // the lookup rehashed the block onto SipHash-1-3 (section 4): the key's hash under it
        fn.Block(rehashed);
        fn.Emit($"store i64 {KeyHash(current, "%a1", type.Key)}, ptr {hashed}");
        fn.Branch(hashKept);
        fn.Block(hashKept);
        hash = fn.Value($"load i64, ptr {hashed}");
        var grow = fn.Label("grow");
        var add = fn.Label("add");
        var at = fn.Alloca("ptr", "slot");
        var taken = fn.Value($"call ptr {StdFunction("MapEmpty")}(ptr {current}, i64 {hash}, i64 {size})"); // null where the block has no room left
        fn.Emit($"store ptr {taken}, ptr {at}");
        fn.CondBranch(fn.Value($"icmp eq ptr {taken}, null"), grow, add);
        fn.Block(grow);
        var grown = KeepsHash(type.Key)
            ? fn.Value($"call ptr {StdFunction("MapGrow")}(ptr {current}, i64 {size}, ptr {asked})")
            : fn.Value($"call ptr {Helper($"grow.{Lower.Mangle(type)}", "ptr", ["ptr", "ptr"], () => GrowBody(type))}(ptr {current}, ptr {asked})");
        var keepGrown = fn.Label("grown");
        fn.CondBranch(fn.Value($"icmp eq ptr {grown}, null"), failed, keepGrown);
        fn.Block(keepGrown);
        fn.Emit($"store ptr {grown}, ptr %a0");
        fn.Emit($"store ptr {fn.Value($"call ptr {StdFunction("MapEmpty")}(ptr {grown}, i64 {hash}, i64 {size})")}, ptr {at}");
        fn.Branch(add);
        fn.Block(add);
        var target = fn.Value("load ptr, ptr %a0");
        var empty = fn.Value($"load ptr, ptr {at}");
        Put(type, empty, hash, "%a1", "%a2");
        fn.Emit($"call void {StdFunction("MapAdded")}(ptr {target})");
        var tripped = fn.Label("tripped");
        var done = fn.Label("done");
        fn.CondBranch(fn.Value($"call i1 {StdFunction("MapTripped")}(ptr {target})"), tripped, done); // the probe passed the bound (section 4)
        fn.Block(tripped);
        var switched = Helper($"switch.{Lower.Mangle(type)}", "void", ["ptr"], () => SwitchBody(type));
        fn.Emit($"call void {switched}(ptr %a0)");
        fn.Branch(done);
        fn.Block(done);
        fn.Return(once ? "i1 true" : null);
        fn.Block(failed);
        fn.Emit($"call void {RuntimeFunction("AllocationFailed")}(i64 {fn.Value($"load i64, ptr {asked}")})");
        fn.Unreachable();
    }

    /// <summary> The helper that moves the map in the place <c>%a0</c>, whose insert's probe passed the bound on the fast hash, onto
    /// SipHash-1-3 under its block's keys, one time (section 4): a block of its slots under SipHash-1-3 (<c>MapSwitched</c>), every
    /// entry moved into it under its key's new hash, as .NET's <c>Resize</c> with new hash codes puts every entry again, and the old
    /// block freed without letting go of what the entries hold, which the new block holds now.
    /// </summary>
    private void SwitchBody(MapType type)
    {
        var size = EntrySize(type);
        var asked = fn.Alloca("i64", "asked");
        fn.Emit($"store i64 0, ptr {asked}");
        var block = fn.Value("load ptr, ptr %a0");
        var made = fn.Value($"call ptr {StdFunction("MapSwitched")}(ptr {block}, i64 {size}, ptr {asked})");
        var move = fn.Label("move");
        var failed = fn.Label("failed");
        fn.CondBranch(fn.Value($"icmp eq ptr {made}, null"), failed, move);
        fn.Block(move);
        MoveEntries(type, block, made);
        fn.Emit($"store ptr {made}, ptr %a0");
        fn.Return(null);
        fn.Block(failed);
        fn.Emit($"call void {RuntimeFunction("AllocationFailed")}(i64 {fn.Value($"load i64, ptr {asked}")})");
        fn.Unreachable();
    }

    /// <summary>
    /// The helper of a growth of a map that keeps no hash (<see cref="KeepsHash"/>), the block in <c>%a0</c> and the place of the bytes
    /// asked for in <c>%a1</c>: the block <c>MapGrown</c> makes, every entry moved into it under its key's hash taken again, as
    /// hashbrown's <c>reserve_rehash</c> hashes every key again, and the old block freed; null where the system refuses.
    /// </summary>
    private void GrowBody(MapType type)
    {
        var made = fn.Value($"call ptr {StdFunction("MapGrown")}(ptr %a0, i64 {EntrySize(type)}, ptr %a1)");
        var move = fn.Label("move");
        var failed = fn.Label("failed");
        fn.CondBranch(fn.Value($"icmp eq ptr {made}, null"), failed, move);
        fn.Block(move);
        MoveEntries(type, "%a0", made);
        fn.Return($"ptr {made}");
        fn.Block(failed);
        fn.Return("ptr null");
    }

    /// <summary>
    /// Every entry of the block <paramref name="from"/> moved into the block <paramref name="made"/>, which has room for them all, under
    /// its key's hash in that block, and <paramref name="from"/> freed without letting go of what the entries hold, which
    /// <paramref name="made"/> holds now: the move of a switch and of a growth that hashes its keys again.
    /// </summary>
    private void MoveEntries(MapType type, string from, string made)
    {
        var size = EntrySize(type);
        EachEntry(from, type, (key, value) =>
        {
            var hash = KeyHash(made, key, type.Key);
            var slot = fn.Value($"call ptr {StdFunction("MapEmpty")}(ptr {made}, i64 {hash}, i64 {size})"); // never null: the block has the slots the entries need
            Put(type, slot, hash, key, value);
        });
        fn.Emit($"call void {StdFunction("MapFree")}(ptr {from}, i64 {size})");
    }

    /// <summary>The entry of <paramref name="key"/> and <paramref name="value"/> written into <paramref name="slot"/>, with its hash where the map keeps it.</summary>
    private void Put(MapType type, string slot, string hash, string key, string value)
    {
        if (KeepsHash(type.Key))
        {
            fn.Emit($"store i64 {hash}, ptr {slot}");
        }

        fn.Emit($"store {Ir(type.Key)} {key}, ptr {KeyAt(type, slot)}");
        fn.Emit($"store {Ir(type.Value)} {value}, ptr {ValueAt(type, slot)}");
    }

    /// <summary>
    /// The helper that makes the block in the place <c>%a0</c> one no other value holds, before a write that takes an entry out (M3): a
    /// block other values hold is copied, with a count more of each entry's own blocks, the old block held by one value less.
    /// <paramref name="keepsLength"/>, for a change of an entry where it stands, leaves the block to the calls that run on another entry of it (<see cref="SharedForChange"/>).
    /// </summary>
    private void OwnBlock(MapType type, string asked, bool keepsLength = false)
    {
        var block = fn.Value("load ptr, ptr %a0");
        var copy = fn.Label("copy");
        var own = fn.Label("own");
        var failed = fn.Label("failed");
        fn.CondBranch(keepsLength ? SharedForChange(block, type) : fn.Value($"call i1 {StdFunction("MapShared")}(ptr {block})"), copy, own);
        fn.Block(copy);
        var copied = fn.Value($"call ptr {StdFunction("MapCopy")}(ptr {block}, i64 {EntrySize(type)}, ptr {asked})"); // which lowers the old block's count
        var keep = fn.Label("copied");
        fn.CondBranch(fn.Value($"icmp eq ptr {copied}, null"), failed, keep);
        fn.Block(failed);
        fn.Emit($"call void {RuntimeFunction("AllocationFailed")}(i64 {fn.Value($"load i64, ptr {asked}")})");
        fn.Unreachable();
        fn.Block(keep);
        KeepEntries(copied, type);
        fn.Emit($"store ptr {copied}, ptr %a0");
        fn.Branch(own);
        fn.Block(own);
    }

    /// <summary>The map a <c>mut</c> method changes, and its receiver, a variable or a path of fields from one, whose place it changes (M5).</summary>
    private (MapType Type, Expression Receiver) MutMap(CallExpression c)
    {
        var member = (MemberAccess)Unwrap(c.Callee);
        return ((MapType)TypeOf(member.Target), member.Target);
    }

    /// <summary> M9, M5: <c>map.Remove(key)</c> on a variable or a path of fields from one, the value of the key's entry, moved out of the map
    /// with the count the map held of it, or <c>null</c> where the map has no entry of the key, as Rust's <c>HashMap::remove</c> gives
    /// <c>Option&lt;V&gt;</c> (section 4). Only a map with the key's entry is written: a block other values hold is copied first (M3), the entry
    /// taken from the copy's slot at the offset the lookup found it at in the block, since the copy holds the block's bytes (<c>MapCopy</c>), the
    /// entry lets go of its own key, and its slot's control byte becomes 255 or 128 (<c>MapErase</c>, as hashbrown's <c>erase</c>). The key is
    /// made before the place and takes no count where it is read from a variable, a field or an item: what it was read from keeps it while the
    /// helper runs, since <c>CollectionPlace</c> copies a block on the path only where other values hold it (M3), and those keep the block the key
    /// was read from; <c>ListTests</c> holds <c>n.Counts.Remove(n.Name)</c>, the copy of a shared map block with a key read from a field, whose
    /// literal holds no block of its own, and <c>built.Counts.Remove(built.Name)</c>, the same with a key made while the program runs, which holds
    /// one.
    /// </summary>
    private string EmitMapRemove(CallExpression c)
    {
        var (type, receiver) = MutMap(c);
        var argument = c.Arguments[0].Value;
        var key = Convert(EmitExpression(argument), TypeOf(argument), type.Key, argument.Line);
        var result = type.Entry;
        var remove = Helper($"remove.{Lower.Mangle(type)}", Ir(result), ["ptr", Ir(type.Key)], () =>
        {
            var asked = fn.Alloca("i64", "asked");
            fn.Emit($"store i64 0, ptr {asked}");
            var block = fn.Value("load ptr, ptr %a0");
            var look = fn.Label("look");
            var found = fn.Label("found");
            var absent = fn.Label("absent");
            fn.CondBranch(fn.Value($"icmp eq ptr {block}, null"), absent, look);
            fn.Block(look);
            var hash = KeyHash(block, "%a1", type.Key);
            var slot = fn.Value($"call ptr {FindEntry(type)}(ptr {block}, {Ir(type.Key)} %a1, i64 {hash})");
            fn.CondBranch(fn.Value($"icmp eq ptr {slot}, null"), absent, found);
            fn.Block(found);
            OwnBlock(type, asked);
            var current = fn.Value("load ptr, ptr %a0");
            var copied = fn.Label("in.copy");
            var take = fn.Label("take");
            var at = fn.Alloca("ptr", "own");
            fn.Emit($"store ptr {slot}, ptr {at}");
            fn.CondBranch(fn.Value($"icmp eq ptr {current}, {block}"), take, copied); // the block found in, where no other value held it
            fn.Block(copied);
            var offset = fn.Value($"sub i64 {fn.Value($"ptrtoint ptr {slot} to i64")}, {fn.Value($"ptrtoint ptr {block} to i64")}");
            fn.Emit($"store ptr {fn.Value($"getelementptr i8, ptr {current}, i64 {offset}")}, ptr {at}"); // the same slot of the copy, at its offset in the block
            fn.Block(take);
            var own = fn.Value($"load ptr, ptr {at}");
            var value = fn.Value($"load {Ir(type.Value)}, ptr {ValueAt(type, own)}");
            if (Counted(type.Key))
            {
                Release(fn.Value($"load {Ir(type.Key)}, ptr {KeyAt(type, own)}"), type.Key);
            }

            fn.Emit($"call void {StdFunction("MapErase")}(ptr {current}, ptr {own}, i64 {EntrySize(type)})");
            if (type.Value is WeakRefType weak)
            {
                // R3: what the entry's reference reads as, whose weak count goes with the entry
                var strong = Upgraded(value, weak);
                Release(value, weak);
                fn.Return($"{Ir(result)} {strong}");
            }
            else
            {
                fn.Return($"{Ir(result)} {AsResult(result, type.Value, value, c.Line)}");
            }
            fn.Block(absent);
            fn.Return($"{Ir(result)} {MakeUnion(result, Types.Null, "zeroinitializer")}");
        });
        return fn.Value($"call {Ir(result)} {remove}(ptr {CollectionPlace(receiver)}, {Ir(type.Key)} {key})");
    }

    /// <summary>N5: the helper that gives the place of the value of the key's entry in the map's block in <c>%a0</c>, read in place, or null where the map has no entry of the key.</summary>
    private string EntryPeek(MapType type) => Helper($"peek.{Lower.Mangle(type)}", "ptr", ["ptr", Ir(type.Key)], () =>
    {
        var look = fn.Label("look");
        var absent = fn.Label("absent");
        var present = fn.Label("present");
        fn.CondBranch(fn.Value("icmp eq ptr %a0, null"), absent, look);
        fn.Block(look);
        var slot = fn.Value($"call ptr {FindEntry(type)}(ptr %a0, {Ir(type.Key)} %a1, i64 {KeyHash("%a0", "%a1", type.Key)})");
        fn.CondBranch(fn.Value($"icmp eq ptr {slot}, null"), absent, present);
        fn.Block(present);
        fn.Return($"ptr {ValueAt(type, slot)}");
        fn.Block(absent);
        fn.Return("ptr null");
    });

    /// <summary>
    /// N5, M3: the helper that gives the place of the value of the key's entry, the key in <c>%a1</c>, of the map at the place in
    /// <c>%a0</c>, for a <c>mut</c> call after <c>?.</c> that changes the value, as Rust's <c>get_mut</c> gives it: a block other values hold
    /// is copied first (<see cref="OwnBlock"/>), and the value is the copy's at the offset the lookup found it at in the block, as
    /// <see cref="EmitMapRemove"/> takes it; the entry is there, which the read before the call tested.
    /// </summary>
    private string EntryPlace(MapType type) => Helper($"entry.{Lower.Mangle(type)}", "ptr", ["ptr", Ir(type.Key)], () =>
    {
        var asked = fn.Alloca("i64", "asked");
        fn.Emit($"store i64 0, ptr {asked}");
        var block = fn.Value("load ptr, ptr %a0");
        var slot = fn.Value($"call ptr {FindEntry(type)}(ptr {block}, {Ir(type.Key)} %a1, i64 {KeyHash(block, "%a1", type.Key)})");
        OwnBlock(type, asked, keepsLength: true);
        var current = fn.Value("load ptr, ptr %a0");
        var copied = fn.Label("in.copy");
        var take = fn.Label("take");
        var at = fn.Alloca("ptr", "own");
        fn.Emit($"store ptr {slot}, ptr {at}");
        fn.CondBranch(fn.Value($"icmp eq ptr {current}, {block}"), take, copied); // the block found in, where no other value held it
        fn.Block(copied);
        var offset = fn.Value($"sub i64 {fn.Value($"ptrtoint ptr {slot} to i64")}, {fn.Value($"ptrtoint ptr {block} to i64")}");
        fn.Emit($"store ptr {fn.Value($"getelementptr i8, ptr {current}, i64 {offset}")}, ptr {at}"); // the same slot of the copy, at its offset in the block
        fn.Block(take);
        fn.Return($"ptr {ValueAt(type, fn.Value($"load ptr, ptr {at}"))}");
    });

    /// <summary>
    /// M9: <c>map.ContainsKey(key)</c>, whether the map has an entry of the key, as C#'s <c>Dictionary.ContainsKey</c>. The map is read
    /// before its key and held without a count of its own while the key is made: a key that changes the map,
    /// <c>m.ContainsKey(F(mut m))</c>, is the checker's <c>changed-while-held</c> (M7; <c>CheckerTests</c>).
    /// </summary>
    private string EmitMapContainsKey(CallExpression c)
    {
        var member = (MemberAccess)Unwrap(c.Callee);
        var type = (MapType)TypeOf(member.Target);
        var map = EmitExpression(member.Target);
        var argument = c.Arguments[0].Value;
        var key = Convert(EmitExpression(argument), TypeOf(argument), type.Key, argument.Line);
        return fn.Value($"call i1 {MapContains(type)}(ptr {map}, {Ir(type.Key)} {key})");
    }

    /// <summary>The helper of <c>map.ContainsKey(key)</c>: whether the map at <c>%a0</c>, which can be none, has an entry of the key.</summary>
    private string MapContains(MapType type) => Helper($"contains.{Lower.Mangle(type)}", "i1", ["ptr", Ir(type.Key)], () =>
    {
        var look = fn.Label("look");
        var absent = fn.Label("absent");
        fn.CondBranch(fn.Value("icmp eq ptr %a0, null"), absent, look);
        fn.Block(look);
        var slot = fn.Value($"call ptr {FindEntry(type)}(ptr %a0, {Ir(type.Key)} %a1, i64 {KeyHash("%a0", "%a1", type.Key)})");
        fn.Return($"i1 {fn.Value($"icmp ne ptr {slot}, null")}");
        fn.Block(absent);
        fn.Return("i1 false");
    });

    /// <summary>
    /// M9, M5: <c>map.Clear()</c>, through the place of the map's variable or of the field a path from one ends at: a block other
    /// values hold is let go of, and the map holds none (M3), as a list's <c>Clear</c> does; one it alone holds lets go of its entries'
    /// own blocks and keeps its slots (<c>MapClear</c>).
    /// </summary>
    private string? EmitMapClear(CallExpression c)
    {
        var (type, receiver) = MutMap(c);
        var clear = Helper($"clear.{Lower.Mangle(type)}", "void", ["ptr"], () =>
        {
            var block = fn.Value("load ptr, ptr %a0");
            var held = fn.Label("held");
            var shared = fn.Label("shared");
            var own = fn.Label("own");
            var none = fn.Label("none");
            fn.CondBranch(fn.Value($"icmp eq ptr {block}, null"), none, held);
            fn.Block(held);
            fn.CondBranch(fn.Value($"call i1 {StdFunction("MapShared")}(ptr {block})"), shared, own);
            fn.Block(shared);
            Release(block, type);
            fn.Emit("store ptr null, ptr %a0");
            fn.Return(null);
            fn.Block(own);
            if (Counted(type.Key) || Counted(type.Value))
            {
                EachEntry(block, type, (k, v) =>
                {
                    if (Counted(type.Key))
                    {
                        Release(k, type.Key);
                    }

                    if (Counted(type.Value))
                    {
                        Release(v, type.Value);
                    }
                });
            }

            fn.Emit($"call void {StdFunction("MapClear")}(ptr {block})");
            fn.Return(null);
            fn.Block(none);
            fn.Return(null);
        });
        fn.Emit($"call void {clear}(ptr {CollectionPlace(receiver)})");
        return null;
    }

    /// <summary> C6, M10: <c>for e in map</c> and <c>for key, value in map</c> run the block for each entry, in the order of the map's
    /// slots, over the map as it stands at the loop's start: the loop holds the map's block, so that a write to the variable inside the
    /// block, <c>Remove</c> and <c>Clear</c> among them, copies it first or lets go of it (M3), as a loop over a list holds its block. The
    /// names are the entry's key and value, borrowed from that block, or the entry, a value of <c>Entry&lt;K, V&gt;</c> of the two
    /// (section 4), borrowed as an item of a list is; the name of a <c>weak</c> value is what its read gives, a strong <c>T?</c> that the
    /// round holds (R3).
    /// </summary>
    private void EmitForInMap(ForInStatement f, MapType type)
    {
        var map = Owned(f.Collection);
        regions[^1].Add((map, type)); // the statement's end, a `return` or a `break` lets go of it
        TakeRoom(f, () => fn.Value($"sext i32 {fn.Value($"call i32 {StdFunction("MapCount")}(ptr {map})")} to i64"));
        var whole = f.Second is null ? (DataType)Sub(Model.DeclarationOf(f).Type) : null;
        string key = null!;
        string value = null!;
        if (whole is null)
        {
            key = fn.Alloca(Ir(type.Key), f.Variable);
            value = fn.Alloca(Ir(Types.Read(type.Value)), f.Second!.Name);
            slots[Model.DeclarationOf(f)] = key;
            slots[Model.DeclarationOf(f.Second)] = value;
        }
        else if (layout.IsBlock(whole))
        {
            // the built-in `Entry` is declared by no unit, so the layout never makes it a block, whatever its type arguments hold
            throw new InvalidOperationException($"{Types.A(whole)} laid out as a block (C6)");
        }
        else
        {
            slots[Model.DeclarationOf(f)] = fn.Alloca(Ir(whole), f.Variable);
        }

        var entry = EntryType(type);
        var walk = fn.Label("walk");
        var body = fn.Label("for");
        var onward = fn.Label("onward");
        var exit = fn.Label("endfor");
        fn.CondBranch(fn.Value($"icmp eq ptr {map}, null"), exit, walk);
        fn.Block(walk);
        fn.Emit($"call void {StdFunction("MapWalk")}(ptr {map}, i32 1)"); // a lookup inside the loop rehashes no block it holds (section 4)
        walkedMaps.Add((fn, map));
        EachSlot(map, entry, onward, exit, slot =>
        {
            var k = fn.Value($"load {Ir(type.Key)}, ptr {KeyAt(type, slot)}");
            var v = fn.Value($"load {Ir(type.Value)}, ptr {ValueAt(type, slot)}");
            if (whole is null)
            {
                fn.Emit($"store {Ir(type.Key)} {k}, ptr {key}");
                if (type.Value is not WeakRefType)
                {
                    fn.Emit($"store {Ir(type.Value)} {v}, ptr {value}");
                }
            }
            else
            {
                var pair = fn.Value($"insertvalue {Ir(whole)} {fn.Value($"insertvalue {Ir(whole)} poison, {Ir(type.Key)} {k}, 0")}, {Ir(type.Value)} {v}, 1");
                fn.Emit($"store {Ir(whole)} {pair}, ptr {slots[Model.DeclarationOf(f)]}");
            }
            fn.Branch(body);
            fn.Block(body);
            var turn = TurnLabel(onward); // Z15
            loops.Push((exit, turn, regions.Count, scopes.Count));
            if (whole is null && type.Value is WeakRefType weak)
            {
                InScope(() =>
                {
                    fn.Emit($"store {Ir(Types.Read(weak))} {Upgraded(v, weak)}, ptr {value}");
                    Declare(value, Types.Read(weak));
                    EmitBlock(f.Body);
                });
            }
            else
            {
                EmitBlock(f.Body);
            }

            loops.Pop();
            Turned(turn, onward, f.Line); // the walk's `onward` follows it
        });
        fn.Block(exit);
    }

    /// <summary>The helper that lets go of one holder of a map's block: the last lets go of its entries' own blocks and frees it.</summary>
    private void MapReleaseBody(MapType type)
    {
        var last = fn.Value($"call i1 {StdFunction("MapRelease")}(ptr %a0)");
        var free = fn.Label("free");
        var kept = fn.Label("kept");
        fn.CondBranch(last, free, kept);
        fn.Block(free);
        if (Holds(type.Key, Walk.Listed) || Holds(type.Value, Walk.Listed))
        {
            Hold(() => EntryWalks(type));
        }
        else if (Counted(type.Key) || Counted(type.Value))
        {
            EachEntry("%a0", type, (k, v) =>
            {
                if (Counted(type.Key))
                {
                    Release(k, type.Key);
                }

                if (Counted(type.Value))
                {
                    Release(v, type.Value);
                }
            });
        }

        fn.Emit($"call void {StdFunction("MapFree")}(ptr %a0, i64 {EntrySize(type)})");
        fn.Return(null);
        fn.Block(kept);
        fn.Return(null);
    }

    /// <summary>
    /// In a helper over a map's block <c>%a0</c> whose entries hold a part that puts a value on a work list: R1: the entries' parts that
    /// end at once in the order of the slots, then, back to front, the parts that put a value on a work list, then the split containers,
    /// freed.
    /// </summary>
    private void EntryWalks(MapType type)
    {
        foreach (var walk in Walks.Where(w => Holds(type.Key, w) || Holds(type.Value, w)))
        {
            EachEntry("%a0", type, (k, v) => EntryParts(k, v, type, walk), backward: walk == Walk.Listed);
        }
    }

    /// <summary>The parts of a map's entry that the walk lets go of (<see cref="ReleaseWalk"/>): the key's before the value's, and in the walk back to front the value's first.</summary>
    private void EntryParts(string k, string v, MapType type, Walk walk)
    {
        (string Value, KurzType Type)[] parts = walk == Walk.Listed ? [(v, type.Value), (k, type.Key)] : [(k, type.Key), (v, type.Value)];
        foreach (var (value, partType) in parts.Where(p => Holds(p.Type, walk)))
        {
            ReleasePart(value, partType, walk);
        }
    }

    /// <summary>
    /// A6: the text of a map, each entry as <c>key: value</c> between <c>[</c> and <c>]</c> with <c>, </c> between them, in the order
    /// of its slots (M10), joined by the runtime's <c>ListText</c> from a buffer of the entries' texts; <c>[]</c> without entries. The
    /// walk counts itself on the block as a loop over a map does (<c>MapWalk</c>), since a class's <c>Text()</c> it calls for a key or a
    /// value can look a key up in a map that holds the block, and a rehash under the walk would skip an entry or give one twice
    /// (section 4, assumed there).
    /// </summary>
    private string MapText(string value, MapType type, int line) =>
        TextFunction(value, type, line, () =>
        {
            var count = fn.Value($"call i32 {StdFunction("MapCount")}(ptr %a0)");
            var empty = fn.Label("empty");
            var texts = fn.Label("texts");
            fn.CondBranch(fn.Value($"icmp eq i32 {count}, 0"), empty, texts);
            fn.Block(empty);
            fn.Return($"%kz.str {StringValue("[]")}");
            fn.Block(texts);
            var wide = fn.Value($"sext i32 {count} to i64");
            var bytes = fn.Value($"mul i64 {wide}, 16");
            var buffer = fn.Value($"call ptr {RuntimeFunction("Allocate")}(i64 {bytes})");
            var at = fn.Alloca("i64", "at");
            fn.Emit($"store i64 0, ptr {at}");
            fn.Emit($"call void {StdFunction("MapWalk")}(ptr %a0, i32 1)"); // a lookup a `Text()` makes rehashes no block the text walks (section 4)
            EachEntry("%a0", type, (k, v) =>
            {
                var text = Joined([PieceOf(k, type.Key, line), LiteralPiece(": "), PieceOf(v, type.Value, line)]);
                var i = fn.Value($"load i64, ptr {at}");
                fn.Emit($"store %kz.str {text}, ptr {fn.Value($"getelementptr %kz.str, ptr {buffer}, i64 {i}")}");
                fn.Emit($"store i64 {fn.Value($"add i64 {i}, 1")}, ptr {at}");
            });
            fn.Emit($"call void {StdFunction("MapWalk")}(ptr %a0, i32 -1)");
            var joined = fn.Value($"call %kz.str {RuntimeFunction("ListText")}(ptr {buffer}, i64 {wide})");

            // the entries' texts, which the joined text holds no count of
            fn.Emit($"store i64 0, ptr {at}");
            var check = fn.Label("made");
            var each = fn.Label("made.text");
            var done = fn.Label("made.done");
            fn.Branch(check);
            fn.Block(check);
            var j = fn.Value($"load i64, ptr {at}");
            fn.CondBranch(fn.Value($"icmp slt i64 {j}, {wide}"), each, done);
            fn.Block(each);
            Release(fn.Value($"load %kz.str, ptr {fn.Value($"getelementptr %kz.str, ptr {buffer}, i64 {j}")}"), Types.String);
            fn.Emit($"store i64 {fn.Value($"add i64 {j}, 1")}, ptr {at}");
            fn.Branch(check);
            fn.Block(done);
            fn.Emit($"call void {StdFunction("Free")}(ptr {buffer}, i64 {bytes})");
            fn.Return($"%kz.str {joined}");
        });
}
