using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Kurz.Compiler.Build;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using UnionType = Kurz.Compiler.Semantics.UnionType;
using VoidType = Kurz.Compiler.Semantics.VoidType;

namespace Kurz.Compiler.Emit;

/// <summary>
/// H13: a value written for the same build of the program and read back. The runtime's one writer and one reader
/// (<c>runtime/common/runtime.kz</c>, <c>LayoutWritten</c> and <c>LayoutRead</c>) serve every type by the words that describe how a value of
/// it stands in memory, which the emitter writes here once for a type, so that a check of the bytes stands in one place.
/// </summary>
public sealed partial class Emitter
{
    /// <summary>The types the module holds a description of, by the name of its global.</summary>
    private readonly Dictionary<string, string> described = new(StringComparer.Ordinal);

    /// <summary>The 32 bytes that name this build, computed at the first description.</summary>
    private byte[]? identity;

    /// <summary><c>SameBuild.Write(value)</c>: the runtime reads the value where a slot holds it and gives the block of a list of bytes.</summary>
    private string EmitLayoutWrite(CallExpression c, CallInfo info)
    {
        var type = Sub(info.Map.Values.Single());
        var value = Arguments(c, info, _ => type, _ => false, _ => null, cConvention: false, owned: false).Single()[(Ir(type).Length + 1)..];
        var slot = fn.Alloca(Ir(type), "written");
        fn.Emit($"store {Ir(type)} {value}, ptr {slot}");
        var (about, _) = Description(type);
        return fn.Value($"call ptr {RuntimeFunction("LayoutWritten")}(ptr {slot}, ptr {about})");
    }

    /// <summary>
    /// <c>SameBuild.Read&lt;T&gt;(bytes)</c>: the runtime writes the value into a slot and says what the bytes were, 0 for a value, 1 for bytes of
    /// another build and 2 for bytes that are no value's.
    /// </summary>
    private string EmitLayoutRead(CallExpression c, CallInfo info)
    {
        var type = Sub(info.Map.Values.Single());
        var union = (UnionType)Sub(info.Result);
        var bytes = Arguments(c, info, _ => new ListType(Types.Byte), _ => false, _ => null, cConvention: false, owned: false).Single()["ptr ".Length..];
        var into = fn.Alloca(Ir(type), "read");
        var result = fn.Alloca(Ir(union), "outcome");
        var (about, maps) = Description(type);
        var said = fn.Value($"call i32 {RuntimeFunction("LayoutRead")}(ptr {bytes}, ptr {about}, ptr {maps}, ptr {into})");
        var good = fn.Label("read");
        var other = fn.Label("other.build");
        var invalid = fn.Label("invalid");
        var done = fn.Label("read.done");
        fn.Terminate($"switch i32 {said}, label %{invalid} [ i32 0, label %{good} i32 1, label %{other} ]");
        fn.Block(good);
        fn.Emit($"store {Ir(union)} {Convert(fn.Value($"load {Ir(type)}, ptr {into}"), type, union, c.Line)}, ptr {result}");
        fn.Branch(done);
        foreach (var (label, name) in new[] { (other, "OtherBuild"), (invalid, "Invalid") })
        {
            var fault = union.Cases.OfType<DataType>().Single(d => d.Symbol.Name == name); // H14: a type with a case of that name is read by no call
            fn.Block(label);
            fn.Emit($"store {Ir(union)} {MakeUnion(union, fault, Make(fault, []))}, ptr {result}");
            fn.Branch(done);
        }

        fn.Block(done);
        return fn.Value($"load {Ir(union)}, ptr {result}");
    }

    /// <summary>
    /// The global that describes the type to the runtime, and the one that holds the functions of its maps, <c>null</c> where it has none: the 32
    /// bytes that name the build and the 16 that name the type, then the words <c>runtime/common/runtime.kz</c> lists. The name of the type is
    /// made of its text and of those words, so that a compiler that lays the type out in another way gives it another name.
    /// </summary>
    private (string About, string Maps) Description(KurzType type)
    {
        var name = Lower.Mangle(type);
        var about = $"@\"layout.{name}\"";
        if (!described.TryGetValue(about, out var maps))
        {
            var description = new LayoutWords(layout, type);
            maps = description.Maps.Count == 0 ? "null" : $"@\"layout.maps.{name}\"";
            described[about] = maps;
            var words = description.Words;
            var text = Encoding.UTF8.GetBytes(type.Linked);
            var named = new byte[text.Length + (words.Count * 4)];
            text.CopyTo(named, 0);
            for (var i = 0; i < words.Count; i++)
            {
                BinaryPrimitives.WriteInt32LittleEndian(named.AsSpan(text.Length + (i * 4)), words[i]);
            }

            byte[] front = [.. identity ??= BuildIdentity(), .. SHA256.HashData(named).AsSpan(0, 16)];
            int[] all = [.. Enumerable.Range(0, front.Length / 4).Select(i => BinaryPrimitives.ReadInt32LittleEndian(front.AsSpan(i * 4))), .. words];
            module.Global($"{about} = private unnamed_addr constant [{Number(all.Length)} x i32] [{string.Join(", ", all.Select(w => $"i32 {Number(w)}"))}], align 16");
            if (description.Maps.Count > 0)
            {
                module.Global($"{maps} = private unnamed_addr constant [{Number(description.Maps.Count)} x ptr] [{string.Join(", ", description.Maps.Select(m => $"ptr {LayoutPut(m)}"))}]");
            }
        }

        return (about, maps);
    }

    /// <summary>
    /// H13: an entry a reader checked put into the map it makes: 1, or 0 with the map and the entry as they were where the map has the key, since a
    /// written map holds each key once. The hash of the key is made here, whatever the bytes held.
    /// </summary>
    private string LayoutPut(MapType type) => Helper($"layout.put.{Lower.Mangle(type)}", "i32", ["ptr", "ptr"], () =>
    {
        var key = fn.Value($"load {Ir(type.Key)}, ptr {KeyAt(type, "%a1")}");
        var value = fn.Value($"load {Ir(type.Value)}, ptr {ValueAt(type, "%a1")}");
        var added = fn.Value($"call i1 {AddEntry(type)}(ptr %a0, {Ir(type.Key)} {key}, {Ir(type.Value)} {value})");
        fn.Return($"i32 {fn.Value($"zext i1 {added} to i32")}");
    });

    /// <summary>
    /// H13: the 32 bytes that name a build of the program: a SHA-256 of the compiler and its version, of the system and the processor, of
    /// whether it is a test build, of the text of the runtime and of the standard library, and of each file of the program by its name in the
    /// folder and its text. No path and no time goes in, so that the same sources built in two folders are one build (issue 34, assumed).
    /// </summary>
    private byte[] BuildIdentity()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Add(string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            hash.AppendData(BitConverter.GetBytes((long)bytes.Length)); // so that two texts in a row are no other two
            hash.AppendData(bytes);
        }

        Add($"kurz {Command.CompilerVersion}");
        Add(string.Create(CultureInfo.InvariantCulture, $"{target} {(cpu.X86 ? "x86-64" : "arm64")} {(test ? "test" : "release")}"));
        foreach (var unit in units.Where(u => u.Runtime))
        {
            Add(unit.Tree.Source?.Text ?? string.Empty);
        }

        if (program.Tree.Source is { } source)
        {
            Add(source.Project ?? string.Empty);
            foreach (var file in source.Files)
            {
                Add(source.Folder ? file.Name[(file.Name.LastIndexOfAny(['/', '\\']) + 1)..] : string.Empty); // one file alone is one build under any name
                Add(source.Text[file.Start..file.End]);
            }
        }

        return hash.GetHashAndReset();
    }

    /// <summary>The words that describe a type (H13), without the name of the build and of the type in front of them.</summary>
    private sealed class LayoutWords
    {
        /// <summary>A run of bytes of a value: its kind, where it starts and what it takes, and the two numbers its kind needs.</summary>
        private readonly record struct Part(int Kind, int At, int Size, int A = 0, int B = 0);

        private readonly Layout layout;
        private readonly List<ListType> lists = [];
        private readonly List<DataType> blocks = [];
        private readonly Dictionary<string, int> shapes = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> tables = new(StringComparer.Ordinal);

        /// <summary>The words, in the order the runtime reads them.</summary>
        public List<int> Words { get; } = [];

        /// <summary>The maps a value reaches, in the order of their functions.</summary>
        public List<MapType> Maps { get; } = [];

        public LayoutWords(Layout layout, KurzType type)
        {
            this.layout = layout;
            Reach(type);
            var labels = 1 + lists.Count + Maps.Count + blocks.Count;
            Words.AddRange(Enumerable.Repeat(0, 2 + (labels * 4)));
            Words[1] = labels;
            Words[0] = ShapeOf(type);
            Label(0, 0, Append([new Part(1, 0, 1)], 0, 1), 0, 0); // a string's bytes
            for (var i = 0; i < lists.Count; i++)
            {
                Label(1 + i, 1, ShapeOf(lists[i].Element), 0, 0);
            }

            for (var i = 0; i < Maps.Count; i++)
            {
                Label(1 + lists.Count + i, 2, EntryShape(Maps[i]), 0, i);
            }

            for (var i = 0; i < blocks.Count; i++)
            {
                Label(1 + lists.Count + Maps.Count + i, 3, BlockShape(blocks[i]), layout.Number(blocks[i]), 0);
            }
        }

        private void Label(int label, int kind, int shape, int number, int map)
        {
            var at = 2 + (label * 4);
            (Words[at], Words[at + 1], Words[at + 2], Words[at + 3]) = (kind, shape, number, map);
        }

        /// <summary>
        /// The lists, maps and data blocks a value of the type reaches, each once, read in the order they are met with no walk deeper than the
        /// types are; a block of a type stands beside those of the types derived from it, a generic one as each of its instances
        /// (<see cref="Layout.Derived"/>), which a value of the type can be (D6), so that the labels of a type and of all that derive from
        /// it are one run.
        /// </summary>
        private void Reach(KurzType type)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var held = new List<DataType>();
            var next = new Queue<KurzType>([type]);
            void Meet(IEnumerable<KurzType> types)
            {
                foreach (var t in types)
                {
                    next.Enqueue(t);
                }
            }

            while (next.TryDequeue(out var t))
            {
                switch (t)
                {
                    case ListType l when seen.Add(Lower.Mangle(l)):
                        lists.Add(l);
                        Meet([l.Element]);
                        break;
                    case MapType m when seen.Add(Lower.Mangle(m)):
                        Maps.Add(m);
                        Meet([m.Key, m.Value]);
                        break;
                    case UnionType u when seen.Add(Lower.Mangle(u)):
                        Meet(u.Cases);
                        break;
                    case DataType d when layout.IsBlock(d):
                        foreach (var kind in layout.Derived(d).Where(x => seen.Add(Lower.Mangle(x))))
                        {
                            held.Add(kind);
                            Meet(Layout.Fields(kind));
                        }

                        break;
                    case DataType d when seen.Add(Lower.Mangle(d)):
                        Meet(Layout.Fields(d));
                        break;
                }
            }

            void Order(DataType kind)
            {
                blocks.Add(kind);
                foreach (var derived in held.Where(d => ReferenceEquals(d.Symbol.Base, kind.Symbol)))
                {
                    Order(derived);
                }
            }

            foreach (var first in held.Where(d => !held.Any(x => ReferenceEquals(x.Symbol, d.Symbol.Base))))
            {
                Order(first);
            }
        }

        private int ShapeOf(KurzType type)
        {
            var name = Lower.Mangle(type);
            if (!shapes.TryGetValue(name, out var shape))
            {
                var parts = new List<Part>();
                Add(parts, type, 0);
                shapes[name] = shape = Append(parts, 0, layout.Measure(type).Size);
            }

            return shape;
        }

        /// <summary>The shape of an entry of the map as its slot holds it, the hash in front of the key left out where the map keeps one.</summary>
        private int EntryShape(MapType type)
        {
            var parts = new List<Part>();
            var size = AddFields(parts, [type.Key, type.Value], 0, KeepsHash(type.Key) ? 8 : 0);
            return Append(parts, 0, size);
        }

        /// <summary>The shape of a block of the data type: the number of the type after the count of its holders, which the bytes hold too, and the fields.</summary>
        private int BlockShape(DataType type)
        {
            var parts = new List<Part> { new(1, 8, 4) };
            var size = AddFields(parts, Layout.Fields(type), 0, 12, align: 8);
            return Append(parts, 8, size);
        }

        /// <summary>The fields as LLVM lays out a structure of them that starts at <paramref name="at"/> and holds <paramref name="used"/> bytes in front of them: its size.</summary>
        private int AddFields(List<Part> parts, IEnumerable<KurzType> fields, int at, int used, int align = 1)
        {
            align = used == 8 ? 8 : align;
            foreach (var field in fields)
            {
                var (size, own) = layout.Measure(field);
                used = Layout.RoundUp(used, own);
                Add(parts, field, at + used);
                used += size;
                align = Math.Max(align, own);
            }

            return Layout.RoundUp(used, align);
        }

        private void Add(List<Part> parts, KurzType type, int at)
        {
            var size = layout.Measure(type).Size;
            switch (type)
            {
                case PrimitiveType { Kind: Primitive.Bool }:
                    parts.Add(new Part(3, at, size));
                    break;
                case PrimitiveType { Kind: Primitive.Char }:
                    parts.Add(new Part(4, at, size));
                    break;
                case PrimitiveType { Kind: Primitive.Decimal }:
                    parts.Add(new Part(8, at, size));
                    break;
                case PrimitiveType { Kind: Primitive.String }:
                    parts.Add(new Part(9, at, size));
                    break;
                case PrimitiveType:
                    parts.Add(new Part(1, at, size, size));
                    break;
                case EnumType e:
                    AddEnum(parts, e.Symbol, at, size);
                    break;
                case FlagsType f:
                    parts.Add(new Part(7, at, size, ~f.Symbol.All));
                    break;
                case ListType l:
                    parts.Add(new Part(10, at, size, LabelOf(l)));
                    break;
                case MapType m:
                    parts.Add(new Part(11, at, size, 1 + lists.Count + Maps.FindIndex(x => Types.Same(x, m))));
                    break;
                case DataType d when layout.IsBlock(d):
                    parts.Add(BlockPart(12, at, size, d));
                    break;
                case DataType d:
                    AddFields(parts, Layout.Fields(d), at, 0);
                    break;
                case UnionType u when layout.Niche(u) is not null:
                    parts.Add(Types.NonNull(u) switch
                    {
                        ListType l => new Part(10, at, size, LabelOf(l), 1),
                        DataType d => BlockPart(13, at, size, d),
                        var other => throw new InvalidOperationException($"`{other}` has no bytes (H14)"),
                    });
                    break;
                case UnionType u:
                    parts.Add(new Part(14, at, size, TableOf(u)));
                    break;
                case NullType or VoidType:
                    break;
                default:
                    throw new InvalidOperationException($"`{type}` has no bytes (H14)");
            }
        }

        private int LabelOf(ListType type) => 1 + lists.FindIndex(x => Types.Same(x, type));

        private Part BlockPart(int kind, int at, int size, DataType type)
        {
            var first = 1 + lists.Count + Maps.Count + blocks.FindIndex(b => Types.Same(b, type));
            return new Part(kind, at, size, first, first + layout.Derived(type).Count);
        }

        private void AddEnum(List<Part> parts, EnumSymbol symbol, int at, int size)
        {
            var mask = (BigInteger.One << (size * 8)) - 1;
            var numbers = symbol.Numbered ? symbol.Numbers.Select(n => n & mask).Distinct().Order().ToList() : [.. Enumerable.Range(0, symbol.Values.Count).Select(n => new BigInteger(n))];
            if (numbers.Count > 0 && numbers[^1] == numbers.Count - 1)
            {
                parts.Add(new Part(5, at, size, numbers.Count, size));
                return;
            }

            var set = Words.Count;
            Words.Add(numbers.Count);
            Words.AddRange(numbers.Select(n => unchecked((int)(uint)n)));
            parts.Add(new Part(6, at, size, set, size));
        }

        private int TableOf(UnionType type)
        {
            var name = Lower.Mangle(type);
            if (!tables.TryGetValue(name, out var table))
            {
                var tag = layout.TagBits(type) / 8;
                var room = layout.Room(type);
                var cases = type.Cases.Select(c => (Number: layout.Number(c), Shape: ShapeOf(c))).ToList();
                tables[name] = table = Words.Count;
                Words.AddRange([tag, Layout.RoundUp(tag, room.Align), layout.Measure(type).Size - Layout.RoundUp(tag, room.Align), cases.Count, .. cases.SelectMany(c => new[] { c.Number, c.Shape })]);
            }

            return table;
        }

        /// <summary>
        /// The shape of these parts, the bytes between them and up to <paramref name="size"/> as bytes that are 0, and two parts of any bytes beside each
        /// other as one, so that a list of plain values is one run.
        /// </summary>
        private int Append(List<Part> parts, int from, int size)
        {
            var all = new List<Part>();
            void Join(Part part)
            {
                if (part.Kind <= 2 && all.Count > 0 && all[^1].Kind == part.Kind)
                {
                    var joined = all[^1].Size + part.Size;
                    all[^1] = all[^1] with { Size = joined, A = joined };
                }
                else
                {
                    all.Add(part.Kind <= 2 ? part with { A = part.Size } : part);
                }
            }

            foreach (var part in parts)
            {
                if (part.At > from)
                {
                    Join(new Part(2, from, part.At - from));
                }

                Join(part);
                from = part.At + part.Size;
            }

            if (size > from)
            {
                Join(new Part(2, from, size - from));
            }

            var plain = all.Count == 0 || all is [{ Kind: 1 }];
            var names = all.Any(p => p.Kind is >= 9 and < 14 || (p.Kind == 14 && Enumerable.Range(0, Words[p.A + 3]).Any(i => Words[Words[p.A + 5 + (i * 2)] + 2] == 1)));
            var shape = Words.Count;
            Words.AddRange([size, plain ? 1 : 0, names ? 1 : 0, all.Count, .. all.SelectMany(p => new[] { p.Kind, p.At, p.A, p.B })]);
            return shape;
        }
    }
}
