using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using UnionType = Kurz.Compiler.Semantics.UnionType;
using VoidType = Kurz.Compiler.Semantics.VoidType;

namespace Kurz.Compiler.Emit;

public sealed partial class Emitter
{
    // ---- data values (D1 to D11, D15) -------------------------------------------------------------

    /// <summary>
    /// D2, D7, D11: a data value of the fields in the order of their slots, the base's first, each the argument bound to it or its
    /// default; then the fields of its body, each computed by its initializer (D16, <see cref="BodyFields"/>). A base's fields of the body
    /// stand between its fields and the type's own (§4, H2 (b)), so the slots of the arguments are the fields of no body, in their order.
    /// </summary>
    private string EmitConstruction(CallExpression c, CallInfo info)
    {
        var type = (DataType)Sub(info.Result);
        var fields = Layout.Fields(type);
        var slots = Enumerable.Range(0, fields.Count).Where(i => type.Symbol.Fields[i].Body is null).ToList();
        var arguments = Arguments(c, info, j => fields[slots[j]], _ => false, j => FieldDefault(type.Symbol, j), cConvention: false, owned: true);
        var values = fields.Select(Zero).ToList(); // D16: the slots of the body, which no initializer reads before it set them
        for (var j = 0; j < arguments.Count; j++)
        {
            values[slots[j]] = arguments[j][(Ir(fields[slots[j]]).Length + 1)..];
        }

        return BodyFields(type, Make(type, values), release: false);
    }

    /// <summary>
    /// D16: the fields of the body of a value whose other fields are set, each computed in the order of the declarations by the function
    /// of its initializer, which borrows the value and reads the fields above it alone, so that an initializer reads the value of every
    /// field it names (§4, the owner, 2026-11-12), the type's own body first and then each base's up its chain, in a class's order (§4,
    /// issue 455, comment 6808456513, H4); a plain value is given back with them in place, a block holds them. With
    /// <paramref name="release"/> a block's slot lets go of the value it held, a copy's (<see cref="EmitWith"/>); else it held none.
    /// </summary>
    private string BodyFields(DataType type, string value, bool release)
    {
        var fields = Layout.Fields(type);
        foreach (var (i, owner) in type.Symbol.Chain.SelectMany(owner => Enumerable.Range(0, fields.Count).Where(i => type.Symbol.Fields[i].Body is not null && ReferenceEquals(type.Symbol.Declaring(type.Symbol.Fields[i]), owner)).Select(i => (i, owner))))
        {
            var initializer = owner.Initializers[type.Symbol.Fields[i].Name];
            var computed = fn.Value($"call {Ir(fields[i])} {Instance(initializer, NoMap)}({Ir(type)} {value})");
            if (!layout.IsBlock(type))
            {
                value = fn.Value($"insertvalue {Ir(type)} {value}, {Ir(fields[i])} {computed}, {Number(i)}");
            }
            else if (release)
            {
                Store(computed, fields[i], FieldPointer(layout.Block(type.Symbol), value, i));
            }
            else
            {
                fn.Emit($"store {Ir(fields[i])} {computed}, ptr {FieldPointer(layout.Block(type.Symbol), value, i)}");
            }
        }

        return value;
    }

    /// <summary>The default written for the field in the slot, in the declaration of the type that declares the field, and the file of that declaration (D7, D11).</summary>
    private (Expression Value, Unit File) FieldDefault(DataSymbol symbol, int slot)
    {
        var (value, declaring) = symbol.DefaultOf(slot);
        return (value ?? throw new InvalidOperationException($"the field {slot} of `{declaring.Name}` has no argument and no default"), dataOwners[declaring]);
    }

    /// <summary>A data value of these field values: a plain value built in registers, or a block from the allocator that starts with its one count, then the number of its type.</summary>
    private string Make(DataType type, List<string> values)
    {
        var fields = Layout.Fields(type);
        if (layout.IsBlock(type))
        {
            var block = layout.Block(type.Symbol);
            var p = Allocate(block);
            fn.Emit($"store i64 1, ptr {p}");
            fn.Emit($"store i32 {Number(layout.Number(type))}, ptr {fn.Value($"getelementptr {block}, ptr {p}, i32 0, i32 1")}");
            for (var i = 0; i < fields.Count; i++)
            {
                fn.Emit($"store {Ir(fields[i])} {values[i]}, ptr {FieldPointer(block, p, i)}");
            }

            return p;
        }

        var ir = Ir(type);
        var value = "poison";
        if (fields.Count == 0)
        {
            return "zeroinitializer";
        }

        for (var i = 0; i < fields.Count; i++)
        {
            value = fn.Value($"insertvalue {ir} {value}, {Ir(fields[i])} {values[i]}, {Number(i)}");
        }

        return value;
    }

    /// <summary>Memory for a value of the IR type, from the runtime's allocator, which the value's last count gives back to <c>Free</c> (section 3).</summary>
    private string Allocate(string irType)
    {
        var end = fn.Value($"getelementptr {irType}, ptr null, i32 1");
        var size = fn.Value($"ptrtoint ptr {end} to i64");
        return fn.Value($"call ptr {RuntimeFunction("Allocate")}(i64 {size})");
    }

    /// <summary>The address of field <paramref name="index"/> in a block: the count and the number of the value's type come first.</summary>
    private string FieldPointer(string block, string pointer, int index) =>
        fn.Value($"getelementptr {block}, ptr {pointer}, i32 0, i32 {Number(index + 2)}");

    /// <summary>The number of the type a block of the type or of a type derived from it holds, which follows its count.</summary>
    private string BlockNumber(string pointer, DataSymbol symbol) =>
        fn.Value($"load i32, ptr {fn.Value($"getelementptr {layout.Block(symbol)}, ptr {pointer}, i32 0, i32 1")}");

    /// <summary>D1: a field of a data value, read from the plain value or from the block.</summary>
    private string Field(string value, DataType type, int index)
    {
        var field = Layout.Fields(type)[index];
        return layout.IsBlock(type)
            ? fn.Value($"load {Ir(field)}, ptr {FieldPointer(layout.Block(type.Symbol), value, index)}")
            : fn.Value($"extractvalue {Ir(type)} {value}, {Number(index)}");
    }

    /// <summary>
    /// D5: a copy of the value with the fields replaced, the values read in the order written after the value; a block is copied
    /// whole, as the type of the value it holds, so that a derived value stays one. The copy holds its replaced fields' values and
    /// the counted values of the fields it keeps once more: a block's copy lets go of the value of a replaced field it took a count of.
    /// The fields of the body are computed again from the copy's (D16, the owner, 2026-11-12, B4), as a construction computes them.
    /// </summary>
    private string EmitWith(WithExpression w)
    {
        var type = (DataType)TypeOf(w.Target);
        var fields = Layout.Fields(type);
        var value = EmitExpression(w.Target);
        var replaced = w.Assignments.Select(a =>
        {
            var index = Layout.FieldIndex(type, a.Field);
            return (Index: index, Value: Convert(Owned(a.Value), TypeOf(a.Value), fields[index], a.Value.Line));
        }).ToList();
        if (layout.IsBlock(type))
        {
            var copy = CopyBlock(value, type.Symbol);
            foreach (var (index, v) in replaced)
            {
                Store(v, fields[index], FieldPointer(layout.Block(type.Symbol), copy, index));
            }

            if (!layout.Derived(type.Symbol).Any(d => !ReferenceEquals(d, type.Symbol) && d.Fields.Any(f => f.Body is not null)))
            {
                return BodyFields(type, copy, release: true);
            }

            // D16: the copy is of the type the block holds (§4, the owner, 2026-11-12, issue 455, comment 6819137865, H3 (a)), whose fields of
            // the body its own initializers compute again
            var again = Helper($"with.body.{Lower.Mangle(type)}", "void", ["ptr"], () => ByNumber("%a0", type.Symbol, held =>
            {
                BodyFields(new DataType(held, []), "%a0", release: true);
                fn.Return(null);
            }));
            fn.Emit($"call void {again}(ptr {copy})");
            return copy;
        }

        for (var i = 0; i < fields.Count; i++)
        {
            if (Counted(fields[i]) && !replaced.Exists(r => r.Index == i) && type.Symbol.Fields[i].Body is null)
            {
                Retain(fn.Value($"extractvalue {Ir(type)} {value}, {Number(i)}"), fields[i]); // D16: a field of the body is computed again below
            }
        }

        foreach (var (index, v) in replaced)
        {
            value = fn.Value($"insertvalue {Ir(type)} {value}, {Ir(fields[index])} {v}, {Number(index)}");
        }

        return BodyFields(type, value, release: false);
    }

    /// <summary>
    /// A new block with the bytes of a block of the type or of a type derived from it, as long as the block of the type it holds, whose
    /// one count the caller holds and which holds a count of each counted value in its fields.
    /// </summary>
    private string CopyBlock(string pointer, DataSymbol symbol)
    {
        var name = Helper($"copy.{symbol.Name}", "ptr", ["ptr"], () =>
        {
            module.Declare("declare void @llvm.memcpy.p0.p0.i64(ptr, ptr, i64, i1)");
            ByNumber("%a0", symbol, derived =>
            {
                var block = layout.Block(derived);
                var copy = Allocate(block);
                var end = fn.Value($"getelementptr {block}, ptr null, i32 1");
                var size = fn.Value($"ptrtoint ptr {end} to i64");
                fn.Emit($"call void @llvm.memcpy.p0.p0.i64(ptr {copy}, ptr %a0, i64 {size}, i1 false)");
                fn.Emit($"store i64 1, ptr {copy}");
                var types = Layout.Fields(new DataType(derived, []));
                for (var i = 0; i < types.Count; i++)
                {
                    if (Counted(types[i]))
                    {
                        Retain(fn.Value($"load {Ir(types[i])}, ptr {FieldPointer(block, copy, i)}"), types[i]);
                    }
                }

                fn.Return($"ptr {copy}");
            });
        });
        return fn.Value($"call ptr {name}(ptr {pointer})");
    }

    /// <summary>
    /// M7 (the owner, 2026-11-25, issue 646, "Copy if shared"): the block of the type or of a type derived from it that the place holds,
    /// made the place's own: a block with one count, which the place alone holds, as it is, and any other a copy stored into the place,
    /// the place letting go of the block it held, as an assignment into a path copies it (M4).
    /// </summary>
    private string OwnDataBlock(DataSymbol symbol) => Helper($"own.{symbol.Name}", "ptr", ["ptr"], () =>
    {
        var held = fn.Value("load ptr, ptr %a0");
        var count = fn.Value($"load i64, ptr {held}");
        var alone = fn.Label("alone");
        var shared = fn.Label("shared");
        fn.CondBranch(fn.Value($"icmp eq i64 {count}, 1"), alone, shared);
        fn.Block(alone);
        fn.Return($"ptr {held}");
        fn.Block(shared);
        var copy = CopyBlock(held, symbol);
        fn.Emit($"store ptr {copy}, ptr %a0");
        Release(held, new DataType(symbol, []));
        fn.Return($"ptr {copy}");
    });

    /// <summary>The type at the top of the relation of inheritance the type is in, or the type itself: the family whose blocks one helper counts and ends.</summary>
    private static DataSymbol Family(DataSymbol symbol) => symbol.Base is { } b ? Family(b) : symbol;

    /// <summary>
    /// One more holder of a block of the type or of a type derived from it: its count raised, except in the one value of a type
    /// without fields, a constant whose count carries the highest bit, held for ever (D8), as a literal's count of bytes carries its
    /// mark (section 4), which a family tests for only where one of its types has no fields.
    /// </summary>
    private string RetainBlock(DataSymbol symbol)
    {
        var family = Family(symbol);
        return Helper($"retain.block.{Lower.Mangle(new DataType(family, []))}", "void", ["ptr"], () =>
        {
            var count = fn.Value("load i64, ptr %a0");
            HeldForEver(family, count);
            fn.Emit($"store i64 {fn.Value($"add i64 {count}, 1")}, ptr %a0");
            fn.Return(null);
        });
    }

    /// <summary>
    /// One holder less of a block of the type or of a type derived from it, the constant of a type without fields left as it is
    /// (<see cref="RetainBlock"/>). The last puts the block on its family's work list, as the last count of an instance does
    /// (<see cref="ReleaseInstance"/>), so that a chain of any length is freed with no deeper stack than the nesting of the types in it
    /// (section 4, a reading of the owner's answer on classes, 2026-11-01, "Iterative, never crashes").
    /// </summary>
    private string ReleaseBlock(DataSymbol symbol)
    {
        var family = Family(symbol);
        var name = Lower.Mangle(new DataType(family, []));
        return Helper($"release.block.{name}", "void", ["ptr"], () =>
        {
            var list = WorkList($"block.{name}", () => DropBlock(family));
            var count = fn.Value("load i64, ptr %a0");
            HeldForEver(family, count);
            var left = fn.Value($"sub i64 {count}, 1");
            fn.Emit($"store i64 {left}, ptr %a0");
            var last = fn.Label("last");
            var held = fn.Label("held");
            fn.CondBranch(fn.Value($"icmp eq i64 {left}, 0"), last, held);
            fn.Block(last);
            Enlist(list);
            fn.Block(held);
            fn.Return(null);
        });
    }

    /// <summary>In a helper over a block of the family: the return where the count read carries the mark of the constant held for ever, if a block of the family can be one (<see cref="HoldsConstants"/>).</summary>
    private void HeldForEver(DataSymbol family, string count)
    {
        if (!HoldsConstants(family))
        {
            return;
        }

        var constant = fn.Label("constant");
        var counted = fn.Label("counted");
        fn.CondBranch(fn.Value($"icmp slt i64 {count}, 0"), constant, counted);
        fn.Block(constant);
        fn.Return(null);
        fn.Block(counted);
    }

    /// <summary>
    /// The end of a block of the family whose last count was let go of: by the number of the type it holds, the counted values in its
    /// fields let go of in their order, as Rust drops a value's fields, those that put a value on a work list in the reverse order,
    /// which ends those values in the fields' order (<see cref="ReleaseInOrder"/>), then the block given back to <c>Free</c> with that
    /// type's size.
    /// </summary>
    private string DropBlock(DataSymbol family) => Helper($"drop.block.{Lower.Mangle(new DataType(family, []))}", "void", ["ptr"], () =>
        ByNumber("%a0", family, held =>
        {
            var block = layout.Block(held);
            var types = Layout.Fields(new DataType(held, []));
            ReleaseInOrder(types, i => fn.Value($"load {Ir(types[i])}, ptr {FieldPointer(block, "%a0", i)}"));

            var end = fn.Value($"getelementptr {block}, ptr null, i32 1");
            fn.Emit($"call void {StdFunction("Free")}(ptr %a0, i64 {fn.Value($"ptrtoint ptr {end} to i64")})");
            fn.Return(null);
        }));

    /// <summary>
    /// In a helper over a block of the type: a branch on the number the block holds after its count to the code for each type the
    /// block may hold, the type and those derived from it; another number is no block of the type.
    /// </summary>
    private void ByNumber(string pointer, DataSymbol symbol, Action<DataSymbol> each)
    {
        var number = BlockNumber(pointer, symbol);
        var derived = layout.Derived(symbol);
        var labels = derived.Select(d => fn.Label("kind")).ToList();
        var other = fn.Label("other");
        fn.Terminate($"switch i32 {number}, label %{other} [ {string.Join(" ", derived.Select((d, i) => $"i32 {Number(layout.Number(new DataType(d, [])))}, label %{labels[i]}"))} ]");
        for (var i = 0; i < derived.Count; i++)
        {
            fn.Block(labels[i]);
            each(derived[i]);
        }

        fn.Block(other);
        fn.Unreachable();
    }

    /// <summary>Whether the block holds a value of the type or of a type derived from it (C4, D6).</summary>
    private string HoldsDerived(string pointer, DataSymbol symbol)
    {
        var number = BlockNumber(pointer, symbol);
        var result = "false";
        foreach (var d in layout.Derived(symbol))
        {
            var same = fn.Value($"icmp eq i32 {number}, {Number(layout.Number(new DataType(d, [])))}");
            result = result == "false" ? same : fn.Value($"or i1 {result}, {same}");
        }

        return result;
    }

    /// <summary>
    /// M4: an assignment into a path of a <c>mut</c> variable, short for nested <c>with</c>: the value is read first, then the path in
    /// the variable as the value left it (the owner, 2026-10-24, "Value first"); each data value on the path changes in place, a plain
    /// value in its variable or its field, and a block after it was copied into the place that held it, since another variable may
    /// hold the same block. The field lets go of its old value, of which a block copied here took a count.
    /// </summary>
    private void EmitPathAssignment(Assignment a)
    {
        var members = new List<MemberAccess>();
        var target = Unwrap(a.Target);
        while (target is MemberAccess m)
        {
            members.Insert(0, m);
            target = Unwrap(m.Target);
        }

        var value = Convert(Owned(a.Value), TypeOf(a.Value), TypeOf(a.Target), a.Value.Line);
        var (place, type) = WritablePath((NameExpression)target, members);
        Store(value, type, place);
    }

    /// <summary>
    /// M4: the place at the end of a path of fields from the <c>mut</c> variable <paramref name="root"/>, read as the code before it left
    /// the variable, and the type there: each data value on the path is changed in place, a plain value in its variable or its field,
    /// and a block after it was copied into the place that held it, since another variable may hold the same block, the place letting
    /// go of the block it held. A nullable step, which the checker read known not null or after <c>?.</c> (N3, N5, issue 630), is the room
    /// of its case (<see cref="NarrowedPlace(string, KurzType, KurzType, int)"/>). <paramref name="shared"/>, for a path passed as
    /// <c>mut</c> (M7, issue 646), copies a block only where another value holds it (<see cref="OwnDataBlock"/>), so that a place taken
    /// before on the same variable stays where it is. <paramref name="within"/> takes the last block on a path from a <c>mut</c>
    /// parameter, the one the place stands in, which the code the place is given to can replace through the instance that holds what
    /// the parameter names (issue 888); a path from a variable of the function adds none, since nothing else reaches it.
    /// </summary>
    private (string Place, KurzType Type) WritablePath(NameExpression root, List<MemberAccess> members, bool shared = false, List<(string Block, DataType Type)>? within = null)
    {
        var variable = Model.VariableOf(root);
        var place = Place(variable, root.Line);
        var type = Sub(variable.Type);
        (string Block, DataType Type)? last = null;
        foreach (var m in members)
        {
            if (Types.NonNull(type) is { } inner)
            {
                (place, type) = NarrowedPlace(place, type, inner, m.Line);
            }

            var data = (DataType)type;
            var index = Layout.FieldIndex(data, m.Member);
            if (layout.IsBlock(data) && shared)
            {
                var own = fn.Value($"call ptr {OwnDataBlock(data.Symbol)}(ptr {place})");
                place = FieldPointer(layout.Block(data.Symbol), own, index);
                last = (own, data);
            }
            else if (layout.IsBlock(data))
            {
                var old = fn.Value($"load ptr, ptr {place}");
                var copy = CopyBlock(old, data.Symbol);
                fn.Emit($"store ptr {copy}, ptr {place}");
                Release(old, data);
                place = FieldPointer(layout.Block(data.Symbol), copy, index);
                last = (copy, data);
            }
            else
            {
                place = fn.Value($"getelementptr {Ir(data)}, ptr {place}, i32 0, i32 {Number(index)}");
            }

            type = Layout.Fields(data)[index];
        }

        if (last is { } block && variable is { Kind: VariableKind.Parameter, Mut: true })
        {
            within?.Add(block);
        }

        return (place, type);
    }

    /// <summary>
    /// Issue 888: a count of each block a place of a call stands in, held to the end of the statement, so that a call that replaces the
    /// value the block belongs to writes into a block still alive. It is taken once the call has its last place, since a block with a
    /// second count is copied where a path runs through it (<see cref="OwnDataBlock"/>).
    /// </summary>
    private void HoldBlocks(List<(string Block, DataType Type)> within)
    {
        foreach (var (block, type) in within)
        {
            Retain(block, type);
            Temp(block, type);
        }
    }

    /// <summary>
    /// M5, M9: the place of the list or the map at the end of <paramref name="receiver"/>, a <c>mut</c> variable or a path of fields from
    /// one (M4), the room of its case where the checker read the variable or the last field known not null (N3), for a write that copies
    /// a block other values hold before it writes (M3). A list or a map in a block this copied is held by the copy and by every holder of
    /// the block it was copied from, each with a count of its own: the write copies it while another one holds it, and the value the old
    /// block holds stays as it was.
    /// </summary>
    private string CollectionPlace(Expression receiver)
    {
        if (Unwrap(receiver) is ChainValue chain)
        {
            return chainPlaces[chain](); // N5: the place the chain names, taken where the call takes it
        }

        if (InstanceFieldPlace(receiver, narrowed: true) is { } field)
        {
            return field; // K2: a field of an instance, which holds its list or map as a variable does
        }

        var members = new List<MemberAccess>();
        var target = Unwrap(receiver);
        while (target is MemberAccess m)
        {
            members.Insert(0, m);
            target = Unwrap(m.Target);
        }

        if (members.Count == 0)
        {
            return NarrowedPlace((NameExpression)target);
        }

        var (path, stored) = WritablePath((NameExpression)target, members);
        return NarrowedPlace(path, stored, TypeOf(receiver), receiver.Line).Place;
    }

    // ---- equality (D3, D15) and text (A3, A4) ----------------------------------------------------

    /// <summary>
    /// Whether two values of one type are equal: integers, <c>char</c> and <c>bool</c> by their bits, strings by their bytes (T18),
    /// data by their type and their fields (D3, D15), instances of a class by identity or by the fields that count (K4, K5), two
    /// references to actors by the actor they name (U2), and the
    /// values of a field of a union by their case and that case's values (D3, the owner, 2026-10-23); a <c>float</c> or a <c>double</c> here is a field's or a case's, which compares as C#'s
    /// <c>Equals</c> does, NaN equal to NaN and 0 to -0 (D3, the owner, 2026-10-09 and 2026-10-24); a <c>decimal</c> by its value,
    /// 1.5 equal to 1.50, as C#'s <c>Equals</c> compares it. <paramref name="ieee"/> is set for the two sides of a list's <c>==</c>,
    /// whose <c>double</c> and <c>float</c> items, the values of its <c>double?</c> and <c>float?</c> items, and those of the lists among
    /// its items, compare by IEEE's <c>==</c>, <c>null</c> equal to <c>null</c>, as Rust's <c>Vec&lt;Option&lt;f64&gt;&gt;</c> compares
    /// (section 4, the owner, 2026-10-30, "As plain double"), and for the two sides of a union's <c>==</c>, whose <c>double</c> or
    /// <c>float</c> case compares so too (section 4, the owner, 2026-10-30, "Case and value, as Rust"); a list or a union held in a
    /// <c>data</c> value or a key compares them as C#'s <c>Equals</c> does (section 4, the owner, 2026-10-30, "Equals inside data/keys",
    /// "As plain double").
    /// </summary>
    private string Equal(string left, string right, KurzType type, int line, bool ieee = false)
    {
        switch (type)
        {
            case NullType:
                return "true"; // N1: `null` is the one value of its case
            case PrimitiveType { Kind: Primitive.String }:
                return fn.Value($"call i1 {RuntimeFunction("Same")}(%kz.str {left}, %kz.str {right})");
            case PrimitiveType p when Types.IsInteger(p) || Types.IsTime(p) || p.Kind is Primitive.Char or Primitive.Bool:
                return fn.Value($"icmp eq {Ir(type)} {left}, {right}");
            case EnumType or FlagsType:
                return fn.Value($"icmp eq {Ir(type)} {left}, {right}"); // D12: the same value; D13: a set, the same names
            case ActorType:
                // U2: one actor, whose number no other actor of the process has, read alone, so that a reference whose actor ended compares
                // too (section 6, assumed there)
                return fn.Value($"icmp eq i64 {fn.Value($"extractvalue %kz.actor {left}, 1")}, {fn.Value($"extractvalue %kz.actor {right}, 1")}");
            case PrimitiveType p when Types.IsFloating(p):
                {
                    var same = fn.Value($"fcmp oeq {Ir(type)} {left}, {right}");
                    var bothNaN = fn.Value($"and i1 {fn.Value($"fcmp uno {Ir(type)} {left}, {left}")}, {fn.Value($"fcmp uno {Ir(type)} {right}, {right}")}");
                    return fn.Value($"or i1 {same}, {bothNaN}");
                }

            case PrimitiveType { Kind: Primitive.Decimal }:
                return fn.Value($"icmp eq i32 {DecimalOrder(left, right)}, 0");

            case UnionType union:
                {
                    // a nullable item of a list under `==`: `null` equal to `null` alone (N10), a `double?` or a `float?` one's value by
                    // IEEE's `==` (section 4, the owner, 2026-10-30, "As plain double"); a union alone or a list's item under `==`: its
                    // `double` or `float` case by IEEE's `==` (section 4, the owner, 2026-10-30, "Case and value, as Rust")
                    ieee = ieee && IeeeItem(union);
                    var name = Helper($"equal.{(ieee ? "ieee." : "")}{Lower.Mangle(type)}", "i1", [Ir(type), Ir(type)], () =>
                    {
                        var tag = Tag("%a0", union);
                        var same = fn.Value($"icmp eq i{Number(layout.TagBits(union))} {tag}, {Tag("%a1", union)}");
                        var cases = fn.Label("cases");
                        var differ = fn.Label("differ");
                        fn.CondBranch(same, cases, differ);
                        fn.Block(differ);
                        fn.Return("i1 false");
                        fn.Block(cases);
                        ByCase(tag, union, union.Cases, c =>
                        {
                            var (a, b) = c is VoidType or NullType ? ("", "") : (Payload("%a0", union, c), Payload("%a1", union, c));
                            fn.Return($"i1 {(c is VoidType or NullType ? "true" : ieee && c is PrimitiveType p && Types.IsFloating(p) ? fn.Value($"fcmp oeq {Ir(p)} {a}, {b}") : Equal(a, b, c, line, ieee))}");
                        });
                    });
                    return fn.Value($"call i1 {name}({Ir(type)} {left}, {Ir(type)} {right})");
                }

            case DataType:
                {
                    var name = Helper($"equal.{Lower.Mangle(type)}", "i1", [Ir(type), Ir(type)], () => EqualBody((DataType)type, line));
                    return fn.Value($"call i1 {name}({Ir(type)} {left}, {Ir(type)} {right})");
                }

            case ClassType c when c.Symbol.ComparesByIdentity:
                // K4: a class with a `mut` or a `weak` field, and no clause, by identity, as is every class derived from it (K13)
                return fn.Value($"icmp eq ptr {Address(left, c.Symbol)}, {Address(right, c.Symbol)}");

            case ClassType c when Layout.Fat(c.Symbol):
                return EqualThroughTable(left, right, c.Symbol); // K13: by the instances' classes, then by the equality of that class
            case InterfaceType face:
                comparedThroughInterface.Add(face.Symbol);
                return EqualPairs(left, right); // K13 with K6: by the instances' classes, which their tables for the interface tell, then by that class's equality

            case ClassType c:
                return fn.Value($"call i1 {ClassEqual(c.Symbol)}(ptr {left}, ptr {right})");

            case ListType list:
                {
                    // M9: `==` compares two lists by their counts and their items in order, each pair by `==`, as Rust's `Vec` does,
                    // a `double` item by IEEE's `==`, NaN unequal to NaN (section 4, the owner, 2026-10-30, "By items, as Rust"); a key
                    // of a map, which hashes a list over its items (section 4, "Any type with =="), and a field of a `data` value that
                    // holds one (D3) compare its `double` items as C#'s `Equals`, NaN equal to NaN (section 4, the owner, 2026-10-30,
                    // "Equals inside data/keys"), so that a value equals itself and a key is found again
                    ieee = ieee && FloatingItems(list);
                    var name = Helper($"equal.{(ieee ? "ieee." : "")}{Lower.Mangle(type)}", "i1", ["ptr", "ptr"], () =>
                    {
                        var count = ListCount("%a0");
                        var items = fn.Label("items");
                        var differ = fn.Label("differ");
                        fn.CondBranch(fn.Value($"icmp eq i32 {count}, {ListCount("%a1")}"), items, differ);
                        fn.Block(items);
                        var first = fn.Value($"call ptr {StdFunction("ListItems")}(ptr %a0)");
                        var second = fn.Value($"call ptr {StdFunction("ListItems")}(ptr %a1)");
                        var counter = fn.Alloca("i32", "item");
                        fn.Emit($"store i32 0, ptr {counter}");
                        var check = fn.Label("check");
                        var item = fn.Label("item");
                        var same = fn.Label("same");
                        fn.Block(check);
                        var i = fn.Value($"load i32, ptr {counter}");
                        fn.CondBranch(fn.Value($"icmp slt i32 {i}, {count}"), item, same);
                        fn.Block(item);
                        var wide = fn.Value($"sext i32 {i} to i64");
                        var a = fn.Value($"load {Ir(list.Element)}, ptr {fn.Value($"getelementptr {Ir(list.Element)}, ptr {first}, i64 {wide}")}");
                        var b = fn.Value($"load {Ir(list.Element)}, ptr {fn.Value($"getelementptr {Ir(list.Element)}, ptr {second}, i64 {wide}")}");
                        var more = fn.Label("more");
                        var equal = ieee && list.Element is PrimitiveType p ? fn.Value($"fcmp oeq {Ir(p)} {a}, {b}") : Equal(a, b, list.Element, line, ieee);
                        fn.CondBranch(equal, more, differ);
                        fn.Block(more);
                        fn.Emit($"store i32 {fn.Value($"add i32 {i}, 1")}, ptr {counter}");
                        fn.Branch(check);
                        fn.Block(same);
                        fn.Return("i1 true");
                        fn.Block(differ);
                        fn.Return("i1 false");
                    });
                    return fn.Value($"call i1 {name}(ptr {left}, ptr {right})");
                }

            case TextBuilderType:
                return Equal(left, right, BuilderBytes, line); // X15: by its text, the bytes of its block (the owner, 2026-12-13, issue 766, comment 7671177573, TB3, "== by text, key refused")

            default:
                throw Unsupported(line, $"`==` on {Types.A(type)}");
        }
    }

    /// <summary>Whether the list's items, or the items of the lists among them, are of a <c>double</c> or a <c>float</c>, or of a union one of whose cases is one, a nullable type of one among them.</summary>
    private static bool FloatingItems(ListType list) => IeeeItem(list.Element);

    /// <summary>Whether an item of the type compares by IEEE's <c>==</c> in a list under <c>==</c>: a <c>double</c>, a <c>float</c>, a list of them and a union one of whose cases is one of them, a nullable type of each among them.</summary>
    private static bool IeeeItem(KurzType item) => IeeeItem(item, []);

    /// <summary>The walk of <see cref="IeeeItem(KurzType)"/>: a named union entered already adds nothing, so one that holds itself through a list ends (D22).</summary>
    private static bool IeeeItem(KurzType item, HashSet<UnionSymbol> entered) => item switch
    {
        PrimitiveType p => Types.IsFloating(p),
        ListType inner => IeeeItem(inner.Element, entered),
        UnionType { Named: { } n } when !entered.Add(n) => false,
        UnionType u => u.Cases.Any(c => IeeeItem(c, entered)),
        _ => false,
    };

    private void EqualBody(DataType type, int line)
    {
        switch (type)
        {
            case DataType d when layout.IsBlock(d):
                {
                    var same = fn.Value($"icmp eq i32 {BlockNumber("%a0", d.Symbol)}, {BlockNumber("%a1", d.Symbol)}");
                    var fields = fn.Label("fields");
                    var differ = fn.Label("differ");
                    fn.CondBranch(same, fields, differ);
                    fn.Block(differ);
                    fn.Return("i1 false"); // D15: a value of one type never equals a value of another
                    fn.Block(fields);
                    ByNumber("%a0", d.Symbol, held =>
                    {
                        var heldType = new DataType(held, []);
                        var block = layout.Block(held);
                        var result = "true";
                        var types = Layout.Fields(heldType);
                        for (var i = 0; i < types.Count; i++)
                        {
                            var l = fn.Value($"load {Ir(types[i])}, ptr {FieldPointer(block, "%a0", i)}");
                            var r = fn.Value($"load {Ir(types[i])}, ptr {FieldPointer(block, "%a1", i)}");
                            result = And(result, Equal(l, r, types[i], line));
                        }

                        fn.Return($"i1 {result}");
                    });
                    break;
                }

            case DataType d:
                {
                    var result = "true";
                    var types = Layout.Fields(d);
                    for (var i = 0; i < types.Count; i++)
                    {
                        var l = fn.Value($"extractvalue {Ir(d)} %a0, {Number(i)}");
                        var r = fn.Value($"extractvalue {Ir(d)} %a1, {Number(i)}");
                        result = And(result, Equal(l, r, types[i], line));
                    }

                    fn.Return($"i1 {result}");
                    break;
                }
        }
    }

    private string And(string a, string b) => a == "true" ? b : fn.Value($"and i1 {a}, {b}");

    /// <summary>
    /// A3, A4: the text of a data value, the name its declaration gives and its fields, or that name alone without fields; of a
    /// block, of the type the block holds; of a union, the text of its case's value. The caller holds a count of the text.
    /// </summary>
    private string DerivedText(string value, KurzType type, int line)
    {
        var name = Helper($"text.{Lower.Mangle(type)}", "%kz.str", [Ir(type)], () =>
        {
            switch (type)
            {
                case DataType d when layout.IsBlock(d):
                    ByNumber("%a0", d.Symbol, held =>
                    {
                        if (held.TextMethod is { } own)
                        {
                            fn.Return($"%kz.str {fn.Value($"call %kz.str {Instance(own.Real!, NoMap)}(ptr %a0)")}"); // A5, D16: the `Text()` of the type the block holds, its own or a base's
                            return;
                        }

                        var heldType = new DataType(held, []);
                        var block = layout.Block(held);
                        var fields = Layout.Fields(heldType).Select((f, i) => fn.Value($"load {Ir(f)}, ptr {FieldPointer(block, "%a0", i)}")).ToList();
                        fn.Return($"%kz.str {RecordText(heldType, fields, line)}");
                    });
                    break;
                case DataType { Symbol.TextMethod: { } text } d:
                    fn.Return($"%kz.str {fn.Value($"call %kz.str {Instance(text.Real!, NoMap)}({Ir(d)} %a0)")}"); // A5, D16: the `Text()` its body declares
                    break;
                case DataType d when IsIoError(d):
                    IoErrorText(d); // S1: its words and its path, in place of A3's text of a data value
                    break;
                case DataType d when IsEnvError(d):
                    EnvErrorText(d); // S14: its words and its name, in the form of an `IoError`'s
                    break;
                case DataType d when IsExitError(d):
                    fn.Return($"%kz.str {fn.Value($"call %kz.str {RuntimeFunction("ExitErrorText")}({Ir(d)} %a0)")}"); // S18: what ended the child and the program
                    break;
                case DataType d when IsParseError(d):
                    ParseErrorText(d); // X7: its words alone, as it holds none of the input
                    break;
                case DataType d when IsHexError(d):
                    HexErrorText(d); // H7: its words and its position
                    break;
                case DataType d:
                    fn.Return($"%kz.str {RecordText(d, Layout.Fields(d).Select((_, i) => fn.Value($"extractvalue {Ir(d)} %a0, {Number(i)}")).ToList(), line)}");
                    break;
                case UnionType u when u.Cases.Any(c => c is VoidType):
                    throw new InvalidOperationException($"the text of {Types.A(u)} at line {line}: a success without a value has none, `no-text`, which the checker reports (A7)");
                case UnionType u:
                    ByCase(Tag("%a0", u), u, u.Cases, c =>
                    {
                        var text = TextOf(Payload("%a0", u, c), c, line);
                        if (c is PrimitiveType { Kind: Primitive.String })
                        {
                            Retain(text, c); // the case's string is its own text, of which the result holds a count
                        }

                        fn.Return($"%kz.str {text}");
                    });
                    break;
            }
        });
        return fn.Value($"call %kz.str {name}({Ir(type)} {value})");
    }

    /// <summary>
    /// A4: the name of an enum's value without the name of its type, a literal, chosen by the value's number or place; a value no case
    /// names, the zero of an enum that numbers no value 0 among them, has its number as its text, a text the caller holds a count of.
    /// </summary>
    private string EnumText(string value, EnumType type)
    {
        var name = Helper($"text.{Lower.Mangle(type)}", "%kz.str", [Ir(type)], () =>
        {
            var values = type.Symbol.Values;
            var labels = values.Select(_ => fn.Label("value")).ToList();
            var other = fn.Label("other");
            fn.Terminate($"switch {Ir(type)} %a0, label %{other} [ {string.Join(" ", values.Select((_, i) => $"{Ir(type)} {IntegerText(Lower.EnumStored(type.Symbol, i), type)}, label %{labels[i]}"))} ]");
            for (var i = 0; i < values.Count; i++)
            {
                fn.Block(labels[i]);
                fn.Return($"%kz.str {StringValue(values[i])}");
            }

            // a value no case names: `From` makes none (D18), and a name read before the code that makes it ends that read with
            // `unknown-name` (J17; the owner, 2026-12-13, issue 39, comment 7671176767, Q1 of the reading of pull request 792's
            // round), so that no program of this build reaches it, and its text is its number, as C#'s `((Mode)0).ToString()` gives
            // "0" (section 4, the owner, 2026-12-12, issue 791, comment 7659754588, "Its number, as C# (Recommended)")
            fn.Block(other);
            fn.Return($"%kz.str {TextOf(EnumNumber("%a0", type), Types.Int, 0)}");
        });
        return fn.Value($"call %kz.str {name}({Ir(type)} {value})");
    }

    /// <summary>D18: the number of an enum's value, the value itself widened to an <c>int</c>, by its sign where a number is negative.</summary>
    private string EnumNumber(string value, EnumType type) =>
        Ir(type) == "i32" ? value : fn.Value($"{(Lower.EnumSigned(type.Symbol) ? "sext" : "zext")} {Ir(type)} {value} to i32");

    /// <summary>
    /// D18: <c>Plan.From(n)</c>, the value whose number is <c>n</c>, chosen by a switch on the numbers the declaration writes, or the
    /// case <c>Invalid</c> for a number no value has.
    /// </summary>
    private string EmitEnumFrom(CallExpression c, CallInfo info)
    {
        var type = (EnumType)info.Target!;
        var number = Arguments(c, info, _ => Types.Int, _ => false, _ => null, cConvention: false, owned: false).Single()["i32 ".Length..];
        var union = (UnionType)Sub(info.Result);
        var slot = fn.Alloca(Ir(union), "from");
        var done = fn.Label("from.done");
        var values = type.Symbol.Values;
        var labels = values.Select(_ => fn.Label("value")).ToList();
        var invalid = fn.Label("invalid");
        fn.Terminate($"switch i32 {number}, label %{invalid} [ {string.Join(" ", values.Select((_, i) => $"i32 {IntegerText(type.Symbol.Numbers[i], Types.Int)}, label %{labels[i]}"))} ]");
        for (var i = 0; i < values.Count; i++)
        {
            fn.Block(labels[i]);
            fn.Emit($"store {Ir(union)} {MakeUnion(union, type, IntegerText(Lower.EnumStored(type.Symbol, i), type))}, ptr {slot}");
            fn.Branch(done);
        }

        fn.Block(invalid);
        fn.Emit($"store {Ir(union)} {MakeUnion(union, union.Cases.Single(c => !Types.Same(c, type)), "zeroinitializer")}, ptr {slot}");
        fn.Branch(done);
        fn.Block(done);
        return fn.Value($"load {Ir(union)}, ptr {slot}");
    }

    /// <summary>
    /// A13: the text of a set, its names in the order of the declaration with <c>" | "</c> between them, written in one block as an
    /// interpolation writes its pieces (<see cref="InOneBlock"/>), each name and each <c>" | "</c> a piece where the set holds it and the empty
    /// string where not; the set that holds nothing shows <c>None</c>, a literal.
    /// </summary>
    private string FlagsText(string value, FlagsType type)
    {
        var name = Helper($"text.{Lower.Mangle(type)}", "%kz.str", ["i32"], () =>
        {
            var symbol = type.Symbol;
            if (symbol.Names.Count == 0)
            {
                fn.Return($"%kz.str {StringValue("None")}"); // no name, so no set but the one that holds nothing
                return;
            }

            var none = fn.Label("none");
            var names = fn.Label("names");
            fn.CondBranch(fn.Value("icmp eq i32 %a0, 0"), none, names);
            fn.Block(none);
            fn.Return($"%kz.str {StringValue("None")}");
            fn.Block(names);
            var empty = StringValue(string.Empty);
            var pieces = new List<InterpolationPiece>();
            var before = 0;
            for (var i = 0; i < symbol.Names.Count; i++)
            {
                var holds = fn.Value($"icmp ne i32 {fn.Value($"and i32 %a0, {Number(symbol.Bits[i])}")}, 0");
                if (before != 0)
                {
                    // `" | "` before a name the set holds where it holds a name declared before it
                    var after = fn.Value($"and i1 {holds}, {fn.Value($"icmp ne i32 {fn.Value($"and i32 %a0, {Number(before)}")}, 0")}");
                    pieces.Add(TextPiece(fn.Value($"select i1 {after}, %kz.str {StringValue(" | ")}, %kz.str {empty}")));
                }

                pieces.Add(TextPiece(fn.Value($"select i1 {holds}, %kz.str {StringValue(symbol.Names[i])}, %kz.str {empty}")));
                before |= symbol.Bits[i];
            }

            fn.Return($"%kz.str {InOneBlock(pieces)}");
        });
        return fn.Value($"call %kz.str {name}(i32 {value})");
    }

    /// <summary>D13, D17: <c>set.Has(flag)</c>, whether the set holds every name of <c>flag</c>: the bits they share are those of <c>flag</c>.</summary>
    private string EmitFlagsHas(CallExpression c)
    {
        var member = (MemberAccess)Unwrap(c.Callee);
        var set = EmitExpression(member.Target);
        var flag = EmitExpression(c.Arguments[0].Value);
        return fn.Value($"icmp eq i32 {fn.Value($"and i32 {set}, {flag}")}, {flag}");
    }

    /// <summary>
    /// D19: <c>Access.From(n)</c>, the set whose number is <c>n</c>, where <c>n</c> holds no bit that no name has, the sign's among them,
    /// or the case <c>Invalid</c>.
    /// </summary>
    private string EmitFlagsFrom(CallExpression c, CallInfo info)
    {
        var type = (FlagsType)info.Target!;
        var number = Arguments(c, info, _ => Types.Int, _ => false, _ => null, cConvention: false, owned: false).Single()["i32 ".Length..];
        var union = (UnionType)Sub(info.Result);
        var named = fn.Value($"icmp eq i32 {fn.Value($"and i32 {number}, {Number(~type.Symbol.All)}")}, 0");
        var set = MakeUnion(union, type, number);
        var invalid = MakeUnion(union, union.Cases.Single(c => !Types.Same(c, type)), "zeroinitializer");
        return fn.Value($"select i1 {named}, {Ir(union)} {set}, {Ir(union)} {invalid}");
    }

    /// <summary>A3: `Name { Field = text, ... }`, or the name alone for a type without fields, its pieces in one block (<see cref="Joined"/>).</summary>
    private string RecordText(DataType type, List<string> values, int line)
    {
        var fields = type.Symbol.Fields;
        if (!type.Symbol.HasFields)
        {
            return StringValue(type.Symbol.Name);
        }

        var pieces = new List<InterpolationPiece>();
        var types = Layout.Fields(type);
        for (var i = 0; i < fields.Count; i++)
        {
            var before = i == 0 ? $"{type.Symbol.Name} {{ " : ", ";
            pieces.Add(LiteralPiece($"{before}{fields[i].Name} = "));
            pieces.Add(PieceOf(values[i], types[i], line));
        }

        pieces.Add(LiteralPiece(" }"));
        return Joined(pieces);
    }

    /// <summary>
    /// The pieces in one block (<see cref="InOneBlock"/>), as Rust's <c>Debug</c> writes a value's parts into one <c>String</c>, after
    /// which each text of them the caller held is let go of.
    /// </summary>
    private string Joined(List<InterpolationPiece> pieces)
    {
        var joined = InOneBlock(pieces);
        foreach (var piece in pieces.Where(p => p.Held))
        {
            Release(piece.Value, Types.String);
        }

        return joined;
    }

    /// <summary>
    /// A function of the module the emitted code calls for a type, emitted once: <paramref name="body"/> fills it with its arguments
    /// as <c>%a0</c>, <c>%a1</c> and so on, while the function being emitted waits; <paramref name="attributes"/> are its own function
    /// attributes.
    /// </summary>
    /// <summary>
    /// K4, K5: the equality of two instances of the class, by their addresses: by identity, or one instance equal to itself and two by
    /// the fields that count, each as a field of a <c>data</c> value compares (D3).
    /// </summary>
    private string ClassEqual(ClassSymbol symbol) => symbol.ComparesByIdentity
        ? Helper("equal.identity", "i1", ["ptr", "ptr"], () => fn.Return($"i1 {fn.Value("icmp eq ptr %a0, %a1")}"))
        : Helper($"equal.{Lower.Mangle(new ClassType(symbol))}", "i1", ["ptr", "ptr"], () =>
        {
            var fields = fn.Label("fields");
            var same = fn.Label("same");
            fn.CondBranch(fn.Value("icmp eq ptr %a0, %a1"), same, fields);
            fn.Block(same);
            fn.Return("i1 true");
            fn.Block(fields);
            var result = "true";
            foreach (var field in symbol.FieldsThatCount)
            {
                var index = symbol.Fields.IndexOf(field);
                var l = fn.Value($"load {Ir(field.Type)}, ptr {InstanceFieldPointer(symbol, "%a0", index)}");
                var r = fn.Value($"load {Ir(field.Type)}, ptr {InstanceFieldPointer(symbol, "%a1", index)}");
                result = And(result, Equal(l, r, field.Type, symbol.Line));
            }

            fn.Return($"i1 {result}");
        });

    private string Helper(string key, string result, IReadOnlyList<string> parameters, Action body, params string[] attributes)
    {
        var name = $"@\"{key}\"";
        if (!helpers.Add(name))
        {
            return name;
        }

        var saved = fn;
        var (savedRegions, savedScopes, savedFeatures) = (regions, scopes, features);
        fn = new IrFunction($"internal {result} {name}({string.Join(", ", parameters.Select((p, i) => $"{p} %a{Number(i)}"))})", attributes);
        (regions, scopes) = ([], []); // a helper makes no temporary and has no variable
        features = NoFeatures; // one helper serves every caller, so what it calls is compiled for the CPU alone (R18)
        try
        {
            body();
            emitted.Add(fn);
        }
        finally
        {
            fn = saved;
            (regions, scopes, features) = (savedRegions, savedScopes, savedFeatures);
        }

        return name;
    }
}
