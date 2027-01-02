using System.Globalization;
using System.Numerics;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using FunctionType = Kurz.Compiler.Semantics.FunctionType;
using PointerType = Kurz.Compiler.Semantics.PointerType;
using UnionType = Kurz.Compiler.Semantics.UnionType;

namespace Kurz.Compiler.Emit;

public sealed partial class Emitter
{
    /// <summary>
    /// The IR value of an expression, of the layout of its own type (<see cref="TypeOf"/>); the site converts it to where it goes. Its
    /// instructions carry its line in the line tables, and what the expression around it emits after it carries that one's again.
    /// </summary>
    private string EmitExpression(Expression e)
    {
        var f = fn;
        var around = f.Location;
        At(e.Line);
        if (coverage is not null && Model.IsMadeArgument(e))
        {
            Count(e.Span); // Y26
        }

        if (borrowing == f)
        {
            var read = EmitExpressionAt(e);
            f.Location = around;
            return read;
        }

        var first = reads.Count;
        var made = regions is [.., var open] ? open.Count : 0; // a helper's call has no region, and nothing to let go of
        var value = Borrows(e) ? EmitBorrowed(e) : ReadsPart(e) ? EmitPart(e) : EmitExpressionAt(e);
        LetGoOfReads(e, value, first);
        if (regions.Count > 0 && Model.HasType(e) && TypeOf(e) is PointerType)
        {
            HoldForAddress(made);
        }
        value = Model.IsCopied(e)
            ? Copied(e, value, Sub(Model.TypeOf(e).Type)) // U12: an argument after `copy`
            : Settled(e, value); // M3: a copy of what a call that runs changes (issue K891)
        f.Location = around;
        return value;
    }

    /// <summary>The IR value of an argument after <c>copy</c> before its copy, which its call makes (<see cref="CopiedLate"/>).</summary>
    private string EmitUncopied(Expression e)
    {
        var f = fn;
        var around = f.Location;
        At(e.Line);
        var value = EmitExpressionAt(e);
        f.Location = around;
        return value;
    }

    private string EmitExpressionAt(Expression e)
    {
        var typed = Model.TypeOf(e);
        var type = Sub(typed.Type);
        RequireSupported(type, e.Line);
        if (typed.Constant is not null)
        {
            return Constant(typed.Constant, type, e.Line);
        }

        if (Model.IsStaticField(e, out var staticField))
        {
            return staticField switch
            {
                { First: not null } => EmitFirstRead(staticField, type, e.Line), // K20: the value its first read computed
                { Case: { } held } => Narrowed(Convert(Constant(staticField.Value!, held, e.Line), held, staticField.Type, e.Line), staticField.Type, type),
                _ => Constant(staticField.Value!, type, e.Line), // K18: the constant a `static` field holds, which each read gives
            };
        }

        if (Model.IsDeclaredName(e, out var declaredName))
        {
            // J17: a name a use at the top level declares holds a constant, which each read gives, or the value the code that made it put
            // in its global before the top-level code, a read in a function or an actor before that code put it ending with
            // `unknown-name` at its line
            if (declaredName.Value is { } held)
            {
                return Constant(held, type, e.Line);
            }

            if (fn != topLevel)
            {
                MadeOrRaise(declaredName, e.Line);
            }

            return fn.Value($"load {Ir(type)}, ptr {declaredGlobals[declaredName]}");
        }

        switch (e)
        {
            case MemberAccess when Model.SecretReadOf(e) is { } count:
                return EmitExpression(count); // H8: the count of a secret list, a plain `int`
            case IndexExpression when Model.SecretReadOf(e) is { } item:
                return HeldCopy(e, Make((DataType)type, [Hidden(EmitExpression(item), ((DataType)type).TypeArguments[0])]), type); // H8: an item or a part of a secret list, a secret
            case StringLiteral s:
                return EmitInterpolation(s);
            case MemberAccess or NameExpression when Model.PropertyCallOf(e) is { } property:
                return EmitPropertyRead(property, type); // K7
            case NameExpression n when Model.IsImplicitField(n, out _, out var field) && field is not null:
                return ImplicitField(n, field, type); // K7
            case ThisExpression t:
                return type is ActorType ? Reference(This(t, t.Line)) : This(t, t.Line); // K7: borrowed, as a parameter is; U10: inside an actor, as a value, its reference
            case SpawnExpression s:
                return EmitActorSpawn(s); // U2's reference, with no count: a reference whose actor ended finds no actor (section 6)
            case AttemptExpression a:
                return Temp(EmitAttempt(a) ?? throw new InvalidOperationException($"an `attempt` whose block gives no value stands as a value at line {a.Line}: the checker reports it"), type);
            case NameExpression n when Model.IsVariable(n):
                {
                    var stored = Sub(Model.VariableOf(n).Type);
                    var loaded = fn.Value($"load {Ir(stored)}, ptr {Place(Model.VariableOf(n), n.Line)}");
                    if (stored is WeakRefType weak)
                    {
                        return Upgrade(loaded, weak); // R3: a strong `T?`, held to the end of the statement
                    }

                    return HeldCopy(n, Narrowed(loaded, stored, type), type);
                }

            case NameExpression n:
                return FunctionAddress(Model.FunctionNameOf(n)); // R17: a function of the C calling convention as a value
            case MemberAccess m when Model.SupportTestOf(m) is { } tested:
                return EmitSupportTest(tested); // R18
            case MemberAccess m when Model.IsChainMember(m, out var member):
                return Temp(EmitChainMember(m, Sub(member), (UnionType)type), type);
            case MemberAccess m when Model.IsClockRead(m):
                return EmitNow();
            case MemberAccess m when Model.IsMonotonicRead(m):
                return EmitMonotonicNow();
            case MemberAccess m when Model.IsProcessorRead(m):
                return fn.Value($"call i32 {SysFunction("Cores")}()"); // S34: the count of the worker threads (U35), taken anew at each read
            case MemberAccess m when Model.TerminalReadOf(m) is { } stream:
                return fn.Value($"call i1 {SysFunction("IsTerminal")}(i32 {Number(stream)})"); // S42
            case MemberAccess m:
                return HeldCopy(m, EmitMember(m, type), type);
            case ChainValue v:
                return chainPayloads[v]; // N5: the value the chain's call is called on, where the chain did not stop
            case DefaultRead d:
                {
                    var (written, declaredIn) = FieldDefault(d.Walked.Symbol, d.Slot);
                    return Temp(EmitDefault(declaredIn, written, type, owned: true), type); // T33, D11: evaluated anew at each read
                }

            case AttributeRead a:
                return Model.AttributeOf(a) is { } before
                    ? Temp(EmitDefault(typeOwners[before.Declaring], before.Value, type, owned: true), type) // T33, D25: made anew at each read, in the file that writes it
                    : Convert(Constant(new NullConstant(), Types.Null, a.Line), Types.Null, type, a.Line);

            case CallExpression c when Model.IsChainCall(c, out _):
                return Temp(EmitCall(c) ?? throw new InvalidOperationException($"a `void` call stands as a value at line {c.Line}: the checker reports it"), type);
            case CallExpression c when !Model.IsMade(c, out _) && Model.CallOf(c).Result is WeakRefType weak: // `T.Make` is its construction, no call (T33)
                return Upgrade(Temp(EmitCall(c)!, weak), weak); // R3: a `weak T?` result, read as a strong `T?`
            case CallExpression c:
                return Temp(EmitCall(c) ?? throw new InvalidOperationException($"a `void` call stands as a value at line {c.Line}: the checker reports it"), type);
            case IndexExpression { Conditional: true } i:
                return Temp(EmitConditionalIndex(i, (UnionType)type), type);
            case IndexExpression i when TypeOf(i.Target) is PointerType p:
                return HiddenRead(fn.Value($"load {Ir(type)}, ptr {ElementPointer(EmitExpression(i.Target), p.Pointee, i.Index)}"), type);
            case IndexExpression i when TypeOf(i.Target) is ListType { Element: WeakRefType weak } list:
                return Upgrade(EmitListIndex(i, list), weak); // R3: a strong `T?`, held to the end of the statement
            case IndexExpression i when TypeOf(i.Target) is ListType list:
                return HeldCopy(i, EmitListIndex(i, list), type);
            case IndexExpression i when TypeOf(i.Target) is MapType map:
                return EmitMapRead(i, map);
            case ListLiteral l:
                return Temp(EmitListLiteral(l, (ListType)type), type);
            case UnaryExpression u:
                return EmitUnary(u, type);
            case BinaryExpression b:
                return EmitBinary(b, type);
            case ConditionalExpression c:
                return Temp(EmitConditional(c, type), type);
            case ParenthesizedExpression p:
                return EmitExpression(p.Inner);
            case WithExpression w:
                return Temp(EmitWith(w), type);
            case MatchExpression m:
                return Temp(EmitMatch(m.Subject, m.Arms, type)!, type);
            case LoopExpression l:
                return Temp(EmitLoop(l) ?? throw new InvalidOperationException($"a `loop` whose breaks give no value stands as a value at line {l.Line}: the checker reports it"), type);
            case ElseExpression el:
                return Temp(EmitElse(el, asValue: true) ?? throw new InvalidOperationException($"`else` with a `void` success stands as a value at line {el.Line}: the checker reports it"), type);
            case LambdaExpression l:
                return EmitLambda(l, (FunctionType)type);
            case KeywordExpression k:
                return Temp(EmitKeywordValue(k, type), type);
            case CachedExpression c:
                return Temp(EmitCached(c), type); // J16: the entry's value, a copy the use owns
            default:
                throw Unsupported(e.Line, ExpressionName(e));
        }
    }

    /// <summary>
    /// J11: a keyword's use as an expression, the block its use fills emitted where the use is evaluated, its variables held to the block's
    /// end: the statements before the last as statements, and the last, the expression, converted to the use's type into a slot that the
    /// code after the block reads, as an arm's value of a <c>match</c> is (C9); a jump among the statements leaves the block as it leaves
    /// any (J6), and the slot is then read by no path.
    /// </summary>
    private string EmitKeywordValue(KeywordExpression k, KurzType type)
    {
        Count(k.Expansion.Declared); // Y26
        var statements = k.Expansion.Statements;
        var last = (ExpressionStatement)statements[^1];
        var slot = fn.Alloca(Ir(type), "keyword");
        var done = fn.Label("expanded");
        InScope(() =>
        {
            for (var i = 0; i < statements.Count - 1 && !fn.Terminated; i++)
            {
                EmitStatement(statements[i]);
            }

            if (!fn.Terminated)
            {
                Count(last.Span);
                InBranch(type, () => fn.Emit($"store {Ir(type)} {Convert(Owned(last.Expression), TypeOf(last.Expression), type, last.Line)}, ptr {slot}"));
            }
        });

        if (!fn.Terminated)
        {
            fn.Branch(done);
        }

        fn.Block(done);
        return fn.Value($"load {Ir(type)}, ptr {slot}");
    }

    /// <summary> A read the checker found its expression holds while a call in it changes the place it was read from, of a type it
    /// copies (M7): a value of its own, a temporary of the region, so that the function values in it keep their environments past
    /// the change.
    /// </summary>
    private string HeldCopy(Expression e, string value, KurzType type)
    {
        if (!Model.IsHeldCopy(e) || !Counted(type) || borrowing == fn)
        {
            return value;
        }

        Retain(value, type);
        return Read(value, type);
    }

    /// <summary>
    /// K7: a read of a property, <c>h.Count</c> or <c>Count</c> inside its class, the call of its method, the instance before the dot or
    /// <c>this</c> borrowed for it as for any method; its result is a temporary of the statement, as a call's is.
    /// </summary>
    private string EmitPropertyRead(CallExpression call, KurzType type)
    {
        if (Model.CallOf(call).Result is WeakRefType weak)
        {
            return Upgrade(Temp(EmitCall(call)!, weak), weak); // R3: a `weak T?` result, read as a strong `T?`
        }

        return Temp(EmitCall(call) ?? throw new InvalidOperationException($"a `void` property is read at line {call.Line}: the checker reports it"), type);
    }

    /// <summary>What an expression the emitter does not lay out is, for its <c>not supported</c>.</summary>
    private static string ExpressionName(Expression e) => e switch
    {
        LambdaExpression => "a lambda (F7)",
        IndexExpression => "an index into a list (M9)",
        MemberAccess m => $"the member `{m.Member}`",
        ParenthesizedExpression p => ExpressionName(p.Inner),
        _ => $"the expression `{e.GetType().Name}`",
    };

    // ---- constants -------------------------------------------------------------------------------

    private string Constant(Constant constant, KurzType type, int line)
    {
        Searched(constant); // Y26
        switch (constant)
        {
            case IntegerConstant i when Types.IsInteger(type) || Types.IsTime(type):
                return IntegerText(i.Value, type);
            case IntegerConstant i when type is PrimitiveType { Kind: Primitive.Char }:
                return IntegerText(i.Value, Types.Int);
            case RealConstant r when type is PrimitiveType { Kind: Primitive.Double }:
                return RealText(r.Value);
            case RealConstant r when type is PrimitiveType { Kind: Primitive.Float }:
                return RealText((float)r.Value);
            case DecimalConstant m when Types.IsDecimal(type):
                return DecimalText(m.Value);
            case BoolConstant b:
                return b.Value ? "true" : "false";
            case CharConstant c:
                return c.Value.ToString(CultureInfo.InvariantCulture);
            case StringConstant s:
                return StringValue(s.Value);
            case NullConstant when type is PointerType or CFunctionType:
                return "null";
            case NullConstant when type is NullType:
                return "zeroinitializer"; // N1: the value of a nullable type's case `null`, of no size
            case UnitConstant when type is DataType d && layout.IsBlock(d):
                {
                    // D8: the one value of a type without fields, a block that is never written, since a write copies a block first, whose
                    // count carries the highest bit, held for ever, which a count's change tests for (RetainBlock)
                    var name = $"@\"unit.{Lower.Mangle(d)}\"";
                    if (helpers.Add(name))
                    {
                        module.Global($"{name} = private unnamed_addr constant {layout.Block(d)} {{ i64 {long.MinValue.ToString(CultureInfo.InvariantCulture)}, i32 {Number(layout.Number(d))} }}");
                    }

                    return name;
                }

            case UnitConstant when type is DataType:
                return "zeroinitializer"; // D8: a structure of no fields
            case EnumConstant e when type is EnumType enumType:
                return IntegerText(Lower.EnumStored(enumType.Symbol, e.Index), type); // D12, D18: its number, or its place
            case FlagsConstant f when type is FlagsType:
                return IntegerText(f.Bits, Types.Int); // D13, D19: the bits of the names it holds
            default:
                throw Unsupported(line, $"a constant of type `{type}`");
        }
    }

    /// <summary>The LLVM literal of an integer of the type: the two's complement bits, written as the signed number LLVM reads.</summary>
    private static string IntegerText(BigInteger value, KurzType type)
    {
        var width = Lower.Size(type) * 8;
        var modulus = BigInteger.One << width;
        var bits = ((value % modulus) + modulus) % modulus;
        if (bits >= modulus >> 1)
        {
            bits -= modulus;
        }

        return bits.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The LLVM literal of a <c>double</c>, and of a <c>float</c>, which a <c>double</c> holds exactly: its 64 bits as a <c>double</c>, in hexadecimal.</summary>
    private static string RealText(double value) => "0x" + BitConverter.DoubleToInt64Bits(value).ToString("X16", CultureInfo.InvariantCulture);

    /// <summary>A <c>%kz.str</c> constant, written as an operand is, without its type: the pointer to the bytes of the text and their count; an empty text points at a constant of no bytes, never at <c>null</c> (R15).</summary>
    private string StringValue(string text)
    {
        var (pointer, length) = module.String(text);
        return $"{{ ptr {pointer}, i64 {Number(length)} }}";
    }

    /// <summary>The name of a type or a function as a program shows it, without the folder of the project that declares it (F10).</summary>
    private string NameValue(string name) => StringValue(Folders.Bare(name));

    // ---- strings and members ---------------------------------------------------------------------

    /// <summary>
    /// L6: the pieces of the segments, written into one block that holds their bytes together (<see cref="InOneBlock"/>); each text a
    /// hole made is a temporary of the region, and so is the block. A hole that reads a string from a place borrows its bytes with no
    /// count of its own, kept while the holes after it run by M7: the checker refuses a change of a local variable in a hole after it
    /// (<c>changed-while-held</c>), and the read of a <c>mut</c> parameter before a hole that calls, or whose text a <c>Text()</c> of the
    /// program makes, takes a count held to the statement's end (<c>Calls</c> and <c>RecordHeldCopy</c> in
    /// <c>Semantics/Checker.Reads.cs</c>, <see cref="HeldCopy"/>; issue K811). A field of an instance takes a count of its own where a hole
    /// reads it (K1, K2, <c>InstanceField</c>), so that the call of a hole after it that assigns the field frees no block the first hole
    /// holds.
    /// </summary>
    private string EmitInterpolation(StringLiteral s)
    {
        var pieces = new List<InterpolationPiece>();
        foreach (var segment in s.Segments)
        {
            pieces.Add(segment switch
            {
                TextSegment t => LiteralPiece(t.Text),
                HoleSegment h => Hole(h.Expression, h.Format),
                _ => throw new InvalidOperationException(segment.GetType().Name),
            });
        }

        // one hole of a string is the string itself, and the interpolation a new value with a count of its own, as Rust's `format!`
        // makes a new `String`, so that a call around it holds nothing of the place the hole read (M7)
        if (s.Segments is [HoleSegment { Expression: var only }] && TypeOf(only) is PrimitiveType { Kind: Primitive.String })
        {
            Retain(pieces[0].Value, Types.String);
            return Temp(pieces[0].Value, Types.String);
        }

        return pieces switch
        {
            [] => StringValue(string.Empty),
            [{ Signed: null, Here: false } text] => AloneAt(s, text),
            _ => Temp(InBlockAt(s, pieces), Types.String),
        };
    }

    /// <summary>The text of the one value an interpolation holds, which is the interpolation, and a site of the report where the text is made and no literal.</summary>
    private string AloneAt(StringLiteral s, InterpolationPiece text)
    {
        if (s.Segments is [HoleSegment { Format: var format, Expression: var only }] && (format is not null || MakesText(TypeOf(only)))
            && TypeOf(only) is not (EnumType or DataType { Symbol: { Fields.Count: 0, TextMethod: null } }))
        {
            Site(s.Line, "allocation", "a `string`: a text with holes");
        }

        return text.Value;
    }

    private string InBlockAt(StringLiteral s, List<InterpolationPiece> pieces)
    {
        Site(s.Line, "allocation", "a `string`: a text with holes");
        return InOneBlock(pieces);
    }

    /// <summary> <c>s = "{s}{piece}"</c>: an assignment to a <c>string</c> variable, a <c>mut</c> parameter among them, of an interpolation whose first part is a hole of
    /// that variable and which has a part after it, appended in place where no other value holds the variable's block, as Rust's <c>String::push_str</c> appends (section
    /// 12). Every piece is made first, in the order written, the first hole as the interpolation makes it, with the interpolation's measure and writer (<see
    /// cref="Measured"/>, <see cref="WritePieces"/>). The first piece borrows the variable's bytes with no count of its own, kept while the pieces after it run by M7: the
    /// checker refuses a change of a local variable in a part after the first (<c>changed-while-held</c>), and the read of a <c>mut</c> parameter before a part that calls,
    /// or whose text a <c>Text()</c> of the program makes, takes a count (<c>Calls</c> and <c>RecordHeldCopy</c> in <c>Semantics/Checker.Reads.cs</c>, <see
    /// cref="HeldCopy"/>; issue K811), which this append takes from the region: the block is the variable's alone where its count is 2, and it lets go of that count before
    /// the block grows (issue K1288). A field of an instance takes a count of its own where a hole reads it (K1, K2, <c>InstanceField</c>), so that the call of a hole after
    /// it that assigns the field frees no block the first hole holds. Then, where the variable holds a block, the first hole read that block, no other value holds it (M3)
    /// and no piece after the first holds its bytes, which a growth could free under that piece, the pieces after the first are written after its bytes, in its room or in
    /// the room the helper of a builder's write and of a list's <c>AddRange</c> makes, twice the room or what the pieces need, as a list grows (<see cref="BuilderRoom"/>,
    /// M9), and the variable keeps its one count of the block. Else the interpolation is made in a block of its own and assigned, as built: from a literal or the empty
    /// string, which holds no block, and from a block another value holds, which that value keeps. False, with nothing emitted, where the value is no such interpolation.
    /// </summary>
    private bool EmitAppendInPlace(Expression assigned, VariableSymbol variable, KurzType type, string place)
    {
        if (type is not PrimitiveType { Kind: Primitive.String }
            || Unwrap(assigned) is not StringLiteral { Segments: [HoleSegment { Format: null } first, _, ..] } s
            || Unwrap(first.Expression) is not NameExpression n
            || !Model.IsVariable(n)
            || !ReferenceEquals(Model.VariableOf(n), variable))
        {
            return false;
        }

        Site(s.Line, "allocation", "a `string`: a text with holes, added to the variable's own block where that has room");
        var pieces = s.Segments.Select(segment => segment switch
        {
            TextSegment t => LiteralPiece(t.Text),
            HoleSegment h => Hole(h.Expression, h.Format),
            _ => throw new InvalidOperationException(segment.GetType().Name),
        }).ToList();
        var counted = Take(pieces[0].Value); // of a `mut` parameter where a hole runs code (HeldCopy): this append lets go of the count, not the region
        var tail = pieces.Skip(1).ToList();
        var measured = Measured(tail);
        var bytes = fn.Value($"extractvalue %kz.str {pieces[0].Value}, 0");
        var check = fn.Label("append.check");
        var append = fn.Label("append");
        var built = fn.Label("append.built");
        var done = fn.Label("appended");
        fn.CondBranch(fn.Value($"icmp slt i64 {fn.Value($"extractvalue %kz.str {pieces[0].Value}, 1")}, 0"), check, built); // the mark: a block
        fn.Block(check);
        var block = fn.Value($"getelementptr i8, ptr {bytes}, i64 -16");
        var alone = fn.Value($"icmp eq i64 {fn.Value($"load i64, ptr {block}")}, {(counted ? 2 : 1)}");
        var same = fn.Value($"icmp eq ptr {fn.Value($"extractvalue %kz.str {fn.Value($"load %kz.str, ptr {place}")}, 0")}, {bytes}"); // the block the variable holds
        var test = fn.Value($"and i1 {alone}, {same}");
        foreach (var piece in tail.Where(p => p is { Signed: null, Here: false } && !IsLiteral(p.Value)))
        {
            test = fn.Value($"and i1 {test}, {fn.Value($"icmp ne ptr {fn.Value($"extractvalue %kz.str {piece.Value}, 0")}, {bytes}")}"); // `s = "{s}{s}"`
        }

        fn.CondBranch(test, append, built);
        fn.Block(append);
        if (counted)
        {
            Release(pieces[0].Value, type); // before the block grows, which takes it from the variable alone
        }

        var slot = fn.Alloca("ptr", "appended");
        fn.Emit($"store ptr {block}, ptr {slot}");
        fn.Emit($"call void {BuilderRoom()}(ptr {slot}, i64 {measured.Total})");
        var room = fn.Value($"load ptr, ptr {slot}");
        WritePieces(fn.Value($"call ptr {StdFunction("BytesEnd")}(ptr {room})"), tail, measured);
        fn.Emit($"call void {StdFunction("BytesAdded")}(ptr {room}, i64 {measured.Total})");
        var count = fn.Value($"zext i32 {ListCount(room)} to i64");
        fn.Emit($"store %kz.str {MakeString(fn.Value($"call ptr {StdFunction("ListItems")}(ptr {room})"), fn.Value($"or i64 {count}, -9223372036854775808"))}, ptr {place}");
        fn.Branch(done);
        fn.Block(built);
        StorePlain(InOneBlock(pieces), type, place);
        if (counted)
        {
            Release(pieces[0].Value, type);
        }

        fn.Branch(done);
        fn.Block(done);
        return true;
    }

    /// <summary>
    /// A piece of an interpolation, or of a text the emitted code joins in one block: a text, or an integer whose digits the block takes
    /// without a text of their own, as a 64-bit value and whether it is signed; <paramref name="Bytes"/> says whether it holds a byte
    /// whatever the program does, as a literal that is not empty and an integer's digits do, <paramref name="Held"/> whether the
    /// caller holds a count of the text, which it lets go of after the block is written (<see cref="Joined"/>), and <paramref name="Here"/>
    /// whether it is a <c>char</c>, whose bytes may stand in room of this function, so that it is read here and is the text of no value.
    /// </summary>
    private sealed record InterpolationPiece(string Value, bool? Signed, bool Bytes, bool Held = false, bool Here = false);

    /// <summary>
    /// The piece of a hole (<see cref="PieceOf"/>), or of a hole with a format that of <see cref="FormattedPiece"/> (X13); a text it made
    /// a temporary of the region.
    /// </summary>
    private InterpolationPiece Hole(Expression e, string? format = null) =>
        RegionPiece(format is null ? PieceOf(EmitExpression(e), TypeOf(e), e.Line) : FormattedPiece(EmitExpression(e), TypeOf(e), format));

    /// <summary>The piece, with a text the caller holds a count of made a temporary of the region, which lets go of it.</summary>
    private InterpolationPiece RegionPiece(InterpolationPiece piece) =>
        piece.Held ? piece with { Value = Temp(piece.Value, Types.String), Held = false } : piece;

    /// <summary> X13: the piece of a number with its format, which holds a byte whatever the number is: the text of <see
    /// cref="FormattedText"/>, and of a nullable number <c>null</c> where it is null, as its hole without a format writes it (A4).
    /// </summary>
    private InterpolationPiece FormattedPiece(string value, KurzType type, string format)
    {
        if (type is not UnionType union || Types.NonNull(type) is not { } number)
        {
            return new InterpolationPiece(FormattedText(value, type, format), null, true, true);
        }

        var slot = fn.Alloca("%kz.str", "formatted");
        var none = fn.Label("null");
        var some = fn.Label("number");
        var done = fn.Label("formatted");
        fn.CondBranch(IsCase(Tag(value, union), union, Types.Null), none, some);
        fn.Block(none);
        fn.Emit($"store %kz.str {StringValue("null")}, ptr {slot}");
        fn.Branch(done);
        fn.Block(some);
        fn.Emit($"store %kz.str {FormattedText(Payload(value, union, number), number, format)}, ptr {slot}");
        fn.Branch(done);
        fn.Block(done);
        return new InterpolationPiece(fn.Value($"load %kz.str, ptr {slot}"), null, true, true);
    }

    /// <summary>
    /// X13: the text of a number with its format, made by the runtime's <c>Format</c> functions from the value, the letter as written and
    /// the precision, -1 where the format writes none: an integer as a 64-bit value, and for <c>X</c> its bits at its own width, so that
    /// a negative one shows its two's complement at that width, as .NET shows it.
    /// </summary>
    private string FormattedText(string value, KurzType type, string format)
    {
        var precision = format.Length > 1 ? int.Parse(format[1..], System.Globalization.CultureInfo.InvariantCulture) : -1;
        var tail = $"i64 {Number(format[0])}, i64 {Number(precision)}";
        switch (type)
        {
            case PrimitiveType p when Types.IsInteger(p) && format[0] is 'X' or 'x':
                {
                    var bits = Ir(type) == "i64" ? value : fn.Value($"zext {Ir(type)} {value} to i64");
                    return fn.Value($"call %kz.str {RuntimeFunction("FormatHex")}(i64 {bits}, {tail})");
                }

            case PrimitiveType p when Types.IsInteger(p):
                {
                    var signed = Types.IsSigned(type);
                    var wide = Resize(value, type, signed ? Types.Long : Types.ULong);
                    return fn.Value($"call %kz.str {RuntimeFunction(signed ? "FormatLong" : "FormatULong")}(i64 {wide}, {tail})");
                }

            case PrimitiveType { Kind: Primitive.Double }:
                return fn.Value($"call %kz.str {RuntimeFunction("FormatDouble")}(i64 {fn.Value($"bitcast double {value} to i64")}, {tail})");
            case PrimitiveType { Kind: Primitive.Float }:
                return fn.Value($"call %kz.str {RuntimeFunction("FormatFloat")}(i32 {fn.Value($"bitcast float {value} to i32")}, {tail})");
            case PrimitiveType { Kind: Primitive.Decimal }:
                {
                    var (low, high) = DecimalWords(value);
                    return fn.Value($"call %kz.str {RuntimeFunction("FormatDecimal")}(i64 {low}, i64 {high}, {tail})");
                }

            default:
                throw new InvalidOperationException($"a format on {type.Text}, which the checker refuses (X13)");
        }
    }

    /// <summary>
    /// The piece of a value: an integer as its 64-bit value, a <c>char</c> as its bytes, a literal's where the program is built with the
    /// character known and else in room of this function, copied as any text's are, with no block made for them (issue 81), and every other value as its
    /// text (<see cref="TextOf"/>), held where the caller holds a count of it (<see cref="MakesText"/>).
    /// </summary>
    private InterpolationPiece PieceOf(string value, KurzType type, int line)
    {
        if (type is PrimitiveType p && Types.IsInteger(p))
        {
            var signed = Types.IsSigned(type);
            return NumberPiece(Resize(value, type, signed ? Types.Long : Types.ULong), signed);
        }

        if (type is PrimitiveType { Kind: Primitive.Char })
        {
            if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var point))
            {
                return new InterpolationPiece(StringValue(char.ConvertFromUtf32(point)), null, true, Here: true);
            }

            var (bytes, count) = Needle(value, type);
            return new InterpolationPiece(MakeString(bytes, count), null, true, Here: true);
        }

        return new InterpolationPiece(TextOf(value, type, line), null, false, MakesText(type));
    }

    /// <summary>The piece of a literal, which holds a byte where it is not empty.</summary>
    private InterpolationPiece LiteralPiece(string text) => new(StringValue(text), null, text.Length > 0);

    /// <summary>The piece of a 64-bit integer, whose digits the block takes.</summary>
    private static InterpolationPiece NumberPiece(string value, bool signed) => new(value, signed, true);

    /// <summary>The piece of a text the caller holds no count of.</summary>
    private static InterpolationPiece TextPiece(string text) => new(text, null, false);

    /// <summary>
    /// The pieces in one block of <c>string.Allocate</c> that holds their bytes together, each written after the one before, as Rust's
    /// <c>format!</c> writes its pieces into one <c>String</c>, and C#'s interpolation into a rented buffer that it grows where a hole
    /// does not fit and copies into the string once, with no text made of the pieces before the last: a text copied, and an integer's
    /// digits counted first and written in place by the runtime's <c>WriteDigits</c>, a <c>-</c> before those of a negative one, as its
    /// text has them (A2), so that no text of it is made, where Rust's <c>Display</c> of an integer writes them into a buffer of its own
    /// on the stack and copies them; more bytes than the largest <c>int</c> end the process with the count asked for (T15). Pieces of
    /// no bytes together are the empty string, with no block, as Rust's <c>format!</c> asks for none. A hole of a string read from a
    /// place holds no count of it until the block is written, and nothing changes that place before then: the checker refuses a later
    /// hole that changes it (M7, <c>changed-while-held</c>).
    /// </summary>
    private string InOneBlock(List<InterpolationPiece> pieces)
    {
        var measured = Measured(pieces);
        var total = measured.Total;
        if (pieces.Any(p => p.Bytes))
        {
            return Written();
        }

        // no piece holds a byte whatever the program does: a total of 0 is the empty string, with no block, as Rust's `format!` asks
        // for none, its `String::with_capacity(0)` allocating nothing
        var joined = fn.Alloca("%kz.str", "joined");
        var block = fn.Label("block");
        var done = fn.Label("joined");
        fn.Emit($"store %kz.str {StringValue(string.Empty)}, ptr {joined}");
        fn.CondBranch(fn.Value($"icmp eq i64 {total}, 0"), done, block);
        fn.Block(block);
        fn.Emit($"store %kz.str {Written()}, ptr {joined}");
        fn.Branch(done);
        fn.Block(done);
        return fn.Value($"load %kz.str, ptr {joined}");

        string Written()
        {
            var bytes = fn.Value($"call ptr {RuntimeFunction("AllocateString")}(i64 {total})");
            WritePieces(bytes, pieces, measured);
            return TakenOver(bytes, total);
        }
    }

    /// <summary>The bytes each piece takes, a text's count or an integer's digits with its <c>-</c>, the digits' own, and their total (<see cref="InOneBlock"/>).</summary>
    private sealed record PieceCounts(List<string> Counts, List<(string Magnitude, string Count, string? Negative)> Digits, string Total);

    /// <summary>
    /// The count of the bytes of each piece, as <see cref="WritePieces"/> writes them: a text's count, and an integer's digits counted by the
    /// runtime's <c>DigitCount</c>, one more for the <c>-</c> of a negative one, and the total of them. The one measure of the pieces of an
    /// interpolation's block and of a builder's write (X15).
    /// </summary>
    private PieceCounts Measured(List<InterpolationPiece> pieces)
    {
        var counts = new List<string>();
        var digits = new List<(string Magnitude, string Count, string? Negative)>();
        foreach (var piece in pieces)
        {
            if (piece.Signed is null)
            {
                // the count of a text's bytes, without the highest bit, which marks a text that holds a block (T15)
                counts.Add(fn.Value($"and i64 {fn.Value($"extractvalue %kz.str {piece.Value}, 1")}, 9223372036854775807"));
                digits.Add((string.Empty, string.Empty, null));
                continue;
            }

            // the magnitude of a negative number as an unsigned one, which holds that of the smallest `long`
            var negative = piece.Signed.Value ? fn.Value($"icmp slt i64 {piece.Value}, 0") : null;
            var magnitude = negative is null ? piece.Value : fn.Value($"select i1 {negative}, i64 {fn.Value($"sub i64 0, {piece.Value}")}, i64 {piece.Value}");
            var count = fn.Value($"call i64 {RuntimeFunction("DigitCount")}(i64 {magnitude})");
            counts.Add(negative is null ? count : fn.Value($"add i64 {count}, {fn.Value($"zext i1 {negative} to i64")}"));
            digits.Add((magnitude, count, negative));
        }

        return new PieceCounts(counts, digits, counts.Aggregate((sum, count) => fn.Value($"add i64 {sum}, {count}")));
    }

    /// <summary>
    /// The pieces written from <paramref name="bytes"/> on, each after the one before: a text copied, an integer's digits written in place by
    /// the runtime's <c>WriteDigits</c>, a <c>-</c> before those of a negative one (A2). The one writer of an interpolation's block and of a
    /// builder's bytes (X15).
    /// </summary>
    private void WritePieces(string bytes, List<InterpolationPiece> pieces, PieceCounts measured)
    {
        var (counts, digits, _) = measured;
        var at = "0";
        for (var i = 0; i < pieces.Count; i++)
        {
            var to = fn.Value($"getelementptr i8, ptr {bytes}, i64 {at}");
            if (pieces[i].Signed is null)
            {
                CopyPiece(to, fn.Value($"extractvalue %kz.str {pieces[i].Value}, 0"), counts[i]);
            }
            else if (digits[i].Negative is { } negative)
            {
                // the `-` written where a number that is not negative writes its first digit over it
                fn.Emit($"store i8 45, ptr {to}");
                var after = fn.Value($"getelementptr i8, ptr {to}, i64 {fn.Value($"zext i1 {negative} to i64")}");
                fn.Emit($"call void {RuntimeFunction("WriteDigits")}(ptr {after}, i64 {digits[i].Magnitude}, i32 {fn.Value($"trunc i64 {digits[i].Count} to i32")})");
            }
            else
            {
                fn.Emit($"call void {RuntimeFunction("WriteDigits")}(ptr {to}, i64 {digits[i].Magnitude}, i32 {fn.Value($"trunc i64 {digits[i].Count} to i32")})");
            }

            at = fn.Value($"add i64 {at}, {counts[i]}");
        }
    }

    /// <summary>
    /// The <paramref name="count"/> bytes at <paramref name="from"/> written at <paramref name="to"/>, two places that share none, where
    /// most copies are of a few: a piece of a text, a list appended (issue K1345). 4 to 16 bytes are two halves that share bytes where the
    /// count is below 16, read before any is written, as the standard library's <c>Copy</c> has them, and 1 to 3 are three bytes.
    /// The helper is marked <c>inlinehint</c>, so that LLVM puts it into each caller but a cold one: kept a call it was no faster than
    /// <c>memcpy</c>. More bytes are a call of a second helper, kept out of line, with two halves up to 64 and the C library's
    /// <c>memcpy</c> for more: up to 64 in every caller made stage 1's code 16 percent larger.
    /// </summary>
    private void CopyPiece(string to, string from, string count)
    {
        var rest = Helper("piece.rest", "void", ["ptr", "ptr", "i64"], () =>
        {
            module.Declare("declare void @llvm.memcpy.p0.p0.i64(ptr, ptr, i64, i1)");
            var over32 = fn.Label("over.32");
            var over64 = fn.Label("over.64");
            Halves("<16 x i8>", 16, "ule i64 %a2, 32", over32);
            Halves("<32 x i8>", 32, "ule i64 %a2, 64", over64);
            fn.Emit("call void @llvm.memcpy.p0.p0.i64(ptr %a0, ptr %a1, i64 %a2, i1 false)");
            fn.Return(null);
        }, "noinline");
        var copy = Helper("piece.copy", "void", ["ptr", "ptr", "i64"], () =>
        {
            var most16 = fn.Label("most.16");
            var most7 = fn.Label("most.7");
            var most3 = fn.Label("most.3");
            var some = fn.Label("some");
            var none = fn.Label("none");
            var over16 = fn.Label("over.16");
            fn.CondBranch(fn.Value("icmp ule i64 %a2, 16"), most16, over16);
            fn.Block(most16);
            Halves("i64", 8, "uge i64 %a2, 8", most7);
            Halves("i32", 4, "uge i64 %a2, 4", most3);
            fn.CondBranch(fn.Value("icmp eq i64 %a2, 0"), none, some);
            fn.Block(some);
            var places = new[] { "0", fn.Value("lshr i64 %a2, 1"), fn.Value("sub i64 %a2, 1") };
            var bytes = places.Select(p => fn.Value($"load i8, ptr {fn.Value($"getelementptr i8, ptr %a1, i64 {p}")}")).ToList();
            foreach (var (place, taken) in places.Zip(bytes))
            {
                fn.Emit($"store i8 {taken}, ptr {fn.Value($"getelementptr i8, ptr %a0, i64 {place}")}");
            }

            fn.Branch(none);
            fn.Block(over16);
            fn.Emit($"call void {rest}(ptr %a0, ptr %a1, i64 %a2)");
            fn.Branch(none);
            fn.Block(none);
            fn.Return(null);
        }, "inlinehint");
        fn.Emit($"call void {copy}(ptr {to}, ptr {from}, i64 {count})");

        // where `test` holds, the first and the last `size` bytes as one value each; what follows stands where it does not
        void Halves(string value, int size, string test, string other)
        {
            var halves = fn.Label("halves");
            fn.CondBranch(fn.Value($"icmp {test}"), halves, other);
            fn.Block(halves);
            var back = fn.Value($"sub i64 %a2, {Number(size)}");
            var first = fn.Value($"load {value}, ptr %a1, align 1");
            var last = fn.Value($"load {value}, ptr {fn.Value($"getelementptr i8, ptr %a1, i64 {back}")}, align 1");
            fn.Emit($"store {value} {first}, ptr %a0, align 1");
            fn.Emit($"store {value} {last}, ptr {fn.Value($"getelementptr i8, ptr %a0, i64 {back}")}, align 1");
            fn.Return(null);
            fn.Block(other);
        }
    }
    /// <summary>
    /// A field of a data value (D1), a string's <c>Pointer</c> and the count of its <c>Bytes</c> (R15, T15), read from the string itself,
    /// a string's <c>Bytes</c> as a list (T15), the <c>Chars</c> of a string or of a builder as a list and their count (T16, X15), a list's <c>Count</c> (M9) and <c>Pointer</c> (R15), a duration's counts (T39), and a
    /// listener's <c>Port</c> (S9);
    /// every other member is not emitted.
    /// </summary>
    private string EmitMember(MemberAccess m, KurzType type) => MemberOf(m, () => EmitPath(m.Target), TypeOf(m.Target), type);

    /// <summary>The member of the value <paramref name="target"/> gives, of the type <paramref name="targetType"/>, as <paramref name="type"/>: a field of a nullable type read where its path is known not null is its value (N3).</summary>
    private string MemberOf(MemberAccess m, Func<string> target, KurzType targetType, KurzType type)
    {
        switch (targetType)
        {
            case DataType d:
                {
                    var index = Layout.FieldIndex(d, m.Member);
                    if (Layout.Fields(d)[index] is WeakRefType weak)
                    {
                        return Upgrade(Field(target(), d, index), weak); // R3: a strong `T?`, held to the end of the statement
                    }

                    return Narrowed(Field(target(), d, index), Layout.Fields(d)[index], type);
                }

            case ClassType c:
                {
                    var index = c.Symbol.FieldIndex(m.Member);
                    return Narrowed(InstanceField(target(), c.Symbol, index), c.Symbol.Fields[index].Type, type); // K1, K2
                }

            case PrimitiveType { Kind: Primitive.String } when m.Member == "Pointer":
                return fn.Value($"extractvalue %kz.str {target()}, 0");
            case ListType when m.Member == "Count" && Unwrap(m.Target) is MemberAccess { Member: "Bytes" } bytes && TypeOf(bytes.Target) is PrimitiveType { Kind: Primitive.String }:
                {
                    // the count of a string's bytes, which the string holds, without the list of them
                    var count = fn.Value($"extractvalue %kz.str {EmitExpression(bytes.Target)}, 1");
                    return fn.Value($"trunc i64 {count} to i32");
                }

            case ListType when m.Member == "Count" && Characters(m.Target) is { } text:
                return CharacterCount(text); // T16: counted in the text, without the list of them
            case PrimitiveType { Kind: Primitive.String } when m.Member == "Bytes":
                return Temp(StringBytes(target()), new ListType(Types.Byte));
            case PrimitiveType { Kind: Primitive.String } or TextBuilderType when m.Member == "Chars":
                return CharacterList(target(), targetType); // T15, X15
            case ListType when m.Member == "Count" && Unwrap(m.Target) is MemberAccess { Member: "Bytes" } built && TypeOf(built.Target) is TextBuilderType:
                return ListCount(EmitExpression(built.Target)); // X15: the count of a builder's bytes, read from its block
            case TextBuilderType when m.Member == "Bytes":
                {
                    // X15: its block, held once more, which a write of the builder after it copies first (M3)
                    var block = target();
                    Retain(block, BuilderBytes);
                    return Temp(block, BuilderBytes);
                }

            case TextBuilderType when m.Member == "Capacity":
                return fn.Value($"call i32 {StdFunction("ListRoom")}(ptr {target()})"); // X15: the room of its block, 0 with none
            case ListType when m.Member == "Count":
                return ListCount(target());
            case MapType when m.Member == "Count":
                return fn.Value($"call i32 {StdFunction("MapCount")}(ptr {target()})"); // M9
            case ListType list when m.Member == "Pointer":
                return ListPointer(target(), list.Element);
            case EnumType e when m.Member == "Number":
                return EnumNumber(target(), e); // D18
            case FlagsType when m.Member == "Number":
                return target(); // D19: the sum of the bits it holds, which is the set itself
            case PrimitiveType { Kind: Primitive.Duration or Primitive.LongDuration } when Checker.TotalScale(m.Member) is { } scale:
                return DurationTotal(target(), targetType, scale); // T39
            case PrimitiveType { Kind: Primitive.Duration } when m.Member == "WholeNanoseconds":
                return target(); // T39: the count of nanoseconds a duration is
            case PrimitiveType { Kind: Primitive.Double or Primitive.Float or Primitive.Decimal } when m.Member == "Bits":
                return NumberBits(target(), targetType, type); // T41
            case PrimitiveType { Kind: Primitive.Instant } when m.Member == "Elapsed":
                return Elapsed(target(), m.Line); // S25
            case HandleType when m.Member == "Port":
                return fn.Value($"load i32, ptr {HandleField(target(), 12)}"); // S9
            case ChildProcessType when m.Member == "Id":
                return fn.Value($"load i32, ptr {HandleField(target(), ChildPid)}"); // S19
            case ChildProcessType:
                return Narrowed(ChildStream(target(), m.Member), Types.Nullable(Types.File), type); // S19, N3

            default:
                throw Unsupported(m.Line, $"the member `{m.Member}` of {Lower.Refusal(targetType)}");
        }
    }

    /// <summary>R10: the address of the element at <paramref name="index"/> of the memory a pointer points to, counted in elements of the pointee.</summary>
    private string ElementPointer(string pointer, KurzType pointee, Expression index)
    {
        var offset = Convert(EmitExpression(index), TypeOf(index), Types.Long, index.Line);
        return fn.Value($"getelementptr {Ir(pointee)}, ptr {pointer}, i64 {offset}");
    }

    // ---- operators -------------------------------------------------------------------------------

    private string EmitUnary(UnaryExpression u, KurzType type)
    {
        if (Types.SecretOf(type) is not null && u.Operator == TokenKind.Tilde)
        {
            return EmitSecretNot(u, (DataType)type); // H8
        }

        switch (u.Operator)
        {
            case TokenKind.Minus:
                {
                    var x = Convert(EmitExpression(u.Operand), TypeOf(u.Operand), type, u.Line);
                    if (Types.IsFloating(type))
                    {
                        return fn.Value($"fneg {Ir(type)} {x}"); // the sign turned, of a zero, an infinity and NaN as well
                    }

                    if (Types.IsDecimal(type))
                    {
                        return DecimalNegate(x);
                    }

                    return Arithmetic("sub", IntegerText(BigInteger.Zero, type), x, type, u.Line, checkedBuild: test || Types.IsTime(type)); // T31: a duration in every build
                }

            case TokenKind.Bang:
                return fn.Value($"xor i1 {EmitExpression(u.Operand)}, true");
            case TokenKind.Tilde:
                {
                    var x = Convert(EmitExpression(u.Operand), TypeOf(u.Operand), type, u.Line);
                    var flipped = fn.Value($"xor {Ir(type)} {x}, -1");
                    // D17: of a set, the names of the type it does not hold, and no bit that no name has
                    return type is FlagsType flags ? fn.Value($"and i32 {flipped}, {Number(flags.Symbol.All)}") : flipped;
                }

            case TokenKind.Star:
                return HiddenRead(fn.Value($"load {Ir(type)}, ptr {EmitExpression(u.Operand)}"), type); // R10: the read through a pointer
            case TokenKind.Ampersand:
                return PlaceHidden(AddressOf(u.Operand), TypeOf(u.Operand)); // R10: the address of a variable, of a field of an instance, of state or of an element
            default:
                throw Unsupported(u.Line, $"the operator `{u.Operator}`");
        }
    }

    /// <summary>
    /// R10: `&amp;x` takes a variable or state outside a function (R13), `&amp;p[i]` an element, and `&amp;count`, `&amp;this.count` and `&amp;box.Count`
    /// the field of an instance in its block, for which the pointer takes no count (issue K1236); the address of a field of a `data` value is
    /// not emitted.
    /// </summary>
    private string AddressOf(Expression operand)
    {
        if (InstanceFieldPlace(operand) is { } field)
        {
            return field;
        }

        switch (Unwrap(operand))
        {
            case NameExpression n:
                return NarrowedPlace(n);
            case IndexExpression i when TypeOf(i.Target) is PointerType p:
                return ElementPointer(EmitExpression(i.Target), p.Pointee, i.Index);
            default:
                throw Unsupported(operand.Line, $"the address of {ExpressionName(operand)}");
        }
    }

    private string EmitBinary(BinaryExpression b, KurzType type)
    {
        if (Types.SecretOf(type) is not null && b.Operator != TokenKind.QuestionQuestion)
        {
            return EmitSecretBinary(b, (DataType)type); // H8
        }

        var op = b.Operator;
        var leftType = TypeOf(b.Left);
        var rightType = TypeOf(b.Right);
        if (b.Compound && Types.IsNarrow(type))
        {
            return EmitInTarget(b, rightType, type); // M12
        }

        switch (op)
        {
            case TokenKind.AmpersandAmpersand or TokenKind.BarBar when ConstantTest(b) is bool known:
                return known ? "true" : "false"; // R18: tests the CPU or the function's sets answer
            case TokenKind.AmpersandAmpersand or TokenKind.BarBar when (op == TokenKind.AmpersandAmpersand ? "true" : "false") is var open && (BuildTest(b.Left) == open || BuildTest(b.Right) == open):
                return EmitExpression(BuildTest(b.Left) == open ? b.Right : b.Left); // Y14: the side the build answered leaves the answer to the other
            case TokenKind.AmpersandAmpersand or TokenKind.BarBar:
                {
                    // T18: the right side runs only when the left leaves the answer open
                    var isAnd = op == TokenKind.AmpersandAmpersand;
                    var slot = fn.Alloca("i1", isAnd ? "and" : "or");
                    var left = EmitExpression(b.Left);
                    fn.Emit($"store i1 {left}, ptr {slot}");
                    var right = fn.Label("rhs");
                    var done = fn.Label("logic");
                    fn.CondBranch(left, isAnd ? right : done, isAnd ? done : right);
                    fn.Block(right);
                    EmitLogicalRight(b.Right, slot);

                    fn.Branch(done);
                    fn.Block(done);
                    return fn.Value($"load i1, ptr {slot}");
                }

            case TokenKind.Plus or TokenKind.Minus when leftType is PointerType pointer:
                return PointerArithmetic(b, pointer, rightType);
            case TokenKind.Plus when rightType is PointerType pointer:
                {
                    // R10: `n + p` is `p + n`, its sides run in the order they are written
                    var count = Convert(EmitExpression(b.Left), leftType, Types.Long, b.Left.Line);
                    return fn.Value($"getelementptr {Ir(pointer.Pointee)}, ptr {EmitExpression(b.Right)}, i64 {count}");
                }

            case TokenKind.Plus or TokenKind.Minus when Types.IsTime(type):
                return TimeArithmetic(op, EmitExpression(b.Left), leftType, EmitExpression(b.Right), rightType, type, b.Line);
            case TokenKind.Plus or TokenKind.Minus or TokenKind.Star or TokenKind.Slash or TokenKind.Percent:
                {
                    if (!Types.IsNumber(type))
                    {
                        throw Unsupported(b.Line, $"`{op}` on {Types.A(type)}");
                    }

                    var l = Convert(EmitExpression(b.Left), leftType, type, b.Line);
                    var r = Convert(EmitExpression(b.Right), rightType, type, b.Line);
                    if (Types.IsDecimal(type))
                    {
                        return DecimalArithmetic(op, l, r, b.Line);
                    }

                    if (Types.IsFloating(type))
                    {
                        // T18, T25: IEEE 754's operations, as C# has them: by zero `/` gives an infinity or NaN and `%` NaN, and `%` is the
                        // remainder of the division toward zero
                        var instruction = op switch
                        {
                            TokenKind.Plus => "fadd",
                            TokenKind.Minus => "fsub",
                            TokenKind.Star => "fmul",
                            TokenKind.Slash => "fdiv",
                            _ => "frem",
                        };
                        if (instruction == "frem")
                        {
                            FirstRemainder(type);
                        }

                        return fn.Value($"{instruction} {Ir(type)} {l}, {r}");
                    }

                    return op switch
                    {
                        TokenKind.Plus => Arithmetic("add", l, r, type, b.Line, checkedBuild: test),
                        TokenKind.Minus => Arithmetic("sub", l, r, type, b.Line, checkedBuild: test),
                        TokenKind.Star => Arithmetic("mul", l, r, type, b.Line, checkedBuild: test),
                        _ => Divide(op == TokenKind.Slash, l, r, type, b.Line),
                    };
                }

            case TokenKind.PlusPercent or TokenKind.MinusPercent or TokenKind.StarPercent:
                {
                    // T12: wraps in every build
                    var l = Convert(EmitExpression(b.Left), leftType, type, b.Line);
                    var r = Convert(EmitExpression(b.Right), rightType, type, b.Line);
                    var instruction = op == TokenKind.PlusPercent ? "add" : op == TokenKind.MinusPercent ? "sub" : "mul";
                    return Arithmetic(instruction, l, r, type, b.Line, checkedBuild: false);
                }

            case TokenKind.QuestionQuestion:
                return Temp(EmitCoalesce(b, type), type);
            case TokenKind.EqualEqual or TokenKind.NotEqual when leftType is NullType || rightType is NullType:
                return EmitNullTest(leftType is NullType ? b.Right : b.Left, op == TokenKind.EqualEqual);
            case TokenKind.EqualEqual or TokenKind.NotEqual or TokenKind.Less or TokenKind.LessEqual or TokenKind.Greater or TokenKind.GreaterEqual:
                return EmitComparison(b, leftType, rightType);
            case TokenKind.Ampersand or TokenKind.Bar or TokenKind.Caret:
                {
                    var l = Convert(EmitExpression(b.Left), leftType, type, b.Line);
                    var r = Convert(EmitExpression(b.Right), rightType, type, b.Line);
                    var instruction = op == TokenKind.Ampersand ? "and" : op == TokenKind.Bar ? "or" : "xor";
                    return fn.Value($"{instruction} {Ir(type)} {l}, {r}");
                }

            case TokenKind.LessLess or TokenKind.GreaterGreater:
                {
                    // T22, T28: the count is taken modulo the width of the type; `>>` keeps the sign of a signed integer
                    var l = Convert(EmitExpression(b.Left), leftType, type, b.Line);
                    return Shifted(op, l, EmitExpression(b.Right), rightType, type);
                }

            default:
                throw Unsupported(b.Line, $"the operator `{op}`");
        }
    }

    /// <summary>
    /// M12: the value of <c>b += 10</c> on a target narrower than <c>int</c>, calculated in its type, so that what leaves it is an overflow (T5); a shift
    /// drops the bits that leave the type and takes its count modulo 32, as one on the promoted value does (T22, T28).
    /// </summary>
    private string EmitInTarget(BinaryExpression b, KurzType rightType, KurzType type)
    {
        var l = EmitExpression(b.Left);
        var r = EmitExpression(b.Right);
        if (b.Operator is TokenKind.LessLess or TokenKind.GreaterGreater)
        {
            return Resize(Shifted(b.Operator, Resize(l, type, Types.Int), r, rightType, Types.Int), Types.Int, type);
        }

        r = Resize(r, rightType, type);
        return b.Operator switch
        {
            TokenKind.Plus => Arithmetic("add", l, r, type, b.Line, checkedBuild: test),
            TokenKind.Minus => Arithmetic("sub", l, r, type, b.Line, checkedBuild: test),
            TokenKind.Star => Arithmetic("mul", l, r, type, b.Line, checkedBuild: test),
            TokenKind.PlusPercent => Arithmetic("add", l, r, type, b.Line, checkedBuild: false),
            TokenKind.MinusPercent => Arithmetic("sub", l, r, type, b.Line, checkedBuild: false),
            TokenKind.StarPercent => Arithmetic("mul", l, r, type, b.Line, checkedBuild: false),
            TokenKind.Ampersand => fn.Value($"and {Ir(type)} {l}, {r}"),
            TokenKind.Bar => fn.Value($"or {Ir(type)} {l}, {r}"),
            TokenKind.Caret => fn.Value($"xor {Ir(type)} {l}, {r}"),
            _ => Divide(b.Operator == TokenKind.Slash, l, r, type, b.Line),
        };
    }

    /// <summary>T22, T28: the value of the type shifted by a count of <paramref name="countType"/>, modulo the type's width.</summary>
    private string Shifted(TokenKind op, string value, string by, KurzType countType, KurzType type)
    {
        var count = Resize(by, countType, type);
        var width = Lower.Size(type) * 8;
        var masked = fn.Value($"and {Ir(type)} {count}, {Number(width - 1)}");
        var instruction = op == TokenKind.LessLess ? "shl" : Types.IsSigned(type) ? "ashr" : "lshr";
        return fn.Value($"{instruction} {Ir(type)} {value}, {masked}");
    }

    /// <summary>
    /// T40: <c>c ? a : b</c>, a value of its own that the caller makes a temporary of: the condition, then <c>a</c> where it holds and
    /// <c>b</c> where it does not, each run there alone, owned and converted to the conditional's type, and letting go of what it makes
    /// there, as the right side of <c>??</c> does.
    /// </summary>
    private string EmitConditional(ConditionalExpression c, KurzType type)
    {
        var slot = fn.Alloca(Ir(type), "conditional");
        var test = EmitExpression(c.Condition);
        var then = fn.Label("then");
        var other = fn.Label("otherwise");
        var done = fn.Label("conditioned");
        fn.CondBranch(test, then, other);
        fn.Block(then);
        EmitSide(c.Then, type, slot);
        fn.Branch(done);
        fn.Block(other);
        EmitSide(c.Else, type, slot);
        fn.Branch(done);
        fn.Block(done);
        return fn.Value($"load {Ir(type)}, ptr {slot}");
    }

    /// <summary>
    /// T40: a side of a conditional into <paramref name="slot"/>: in place, or, where a test in the condition guards it for sets the
    /// function lacks, as a guarded block's function, as the right side of <c>&amp;&amp;</c> is (R18), which carries the line of the
    /// statement that queued it, since a side can stand on a line after the statement's (L4).
    /// </summary>
    private void EmitSide(Expression side, KurzType type, string slot)
    {
        void Store(string target)
        {
            Count(side.Span); // Y26
            InBranch(type, () => fn.Emit($"store {Ir(type)} {Convert(Owned(side), TypeOf(side), type, side.Line)}, ptr {target}"));
        }

        if (side is ExcludedSide)
        {
            fn.Unreachable(); // T33: the condition is a constant that takes the other side
            return;
        }

        var guards = NewGuards(side);
        if (guards.Count == 0)
        {
            Store(slot);
        }
        else if (guards.Any(g => Known(g) == false))
        {
            fn.Unreachable(); // the condition showed a set the target cannot have
        }
        else
        {
            EmitGuarded(guards, origin, [slot], given => Store(given[0]));
        }
    }

    /// <summary>R10: `p + n` and `p - n` count elements of the pointee and wrap, as Rust's <c>wrapping_add</c>; `p - q` is the count of elements from `q` to `p`.</summary>
    private string PointerArithmetic(BinaryExpression b, PointerType pointer, KurzType rightType)
    {
        var left = EmitExpression(b.Left);
        var size = Number(layout.Measure(pointer.Pointee).Size);
        if (rightType is PointerType)
        {
            var from = fn.Value($"ptrtoint ptr {EmitExpression(b.Right)} to i64");
            var to = fn.Value($"ptrtoint ptr {left} to i64");
            var bytes = fn.Value($"sub i64 {to}, {from}");
            return fn.Value($"sdiv exact i64 {bytes}, {size}");
        }

        var count = Convert(EmitExpression(b.Right), rightType, Types.Long, b.Right.Line);
        if (b.Operator == TokenKind.Minus)
        {
            count = fn.Value($"sub i64 0, {count}");
        }

        return fn.Value($"getelementptr {Ir(pointer.Pointee)}, ptr {left}, i64 {count}");
    }

    /// <summary>`add`, `sub` or `mul` on an integer type: in a test build the overflow is the exception `overflow` (T5); otherwise it wraps (T4). A time type is signed, and checked in every build (T31).</summary>
    private string Arithmetic(string instruction, string l, string r, KurzType type, int line, bool checkedBuild)
    {
        var ir = Ir(type);
        if (!checkedBuild)
        {
            return fn.Value($"{instruction} {ir} {l}, {r}");
        }

        var intrinsic = $"llvm.{(Types.IsUnsigned(type) ? "u" : "s")}{instruction}.with.overflow.{ir}";
        module.Declare($"declare {{ {ir}, i1 }} @{intrinsic}({ir}, {ir})");
        var pair = fn.Value($"call {{ {ir}, i1 }} @{intrinsic}({ir} {l}, {ir} {r})");
        var overflow = fn.Value($"extractvalue {{ {ir}, i1 }} {pair}, 1");
        var fail = fn.Label("overflow");
        var ok = fn.Label("ok");
        fn.CondBranch(overflow, fail, ok);
        fn.Block(fail);
        Raise(ErrorIds.Overflow, line);
        fn.Block(ok);
        return fn.Value($"extractvalue {{ {ir}, i1 }} {pair}, 0");
    }

    /// <summary>T14, T25, T18: a division or a remainder, toward zero; by zero the exception `divide-by-zero`; the smallest value by -1 overflows (T4, T5).</summary>
    private string Divide(bool quotient, string l, string r, KurzType type, int line)
    {
        var ir = Ir(type);
        var zero = fn.Value($"icmp eq {ir} {r}, 0");
        var fail = fn.Label("divzero");
        var ok = fn.Label("divide");
        fn.CondBranch(zero, fail, ok);
        fn.Block(fail);
        Raise(ErrorIds.DivideByZero, line);
        fn.Block(ok);
        if (!Types.IsSigned(type))
        {
            return fn.Value($"{(quotient ? "udiv" : "urem")} {ir} {l}, {r}");
        }

        var min = IntegerText(Types.Range(type).Min, type);
        var isMin = fn.Value($"icmp eq {ir} {l}, {min}");
        var isMinusOne = fn.Value($"icmp eq {ir} {r}, -1");
        var edge = fn.Value($"and i1 {isMin}, {isMinusOne}");
        if (quotient && test)
        {
            var overflow = fn.Label("divoverflow");
            var fine = fn.Label("divok");
            fn.CondBranch(edge, overflow, fine);
            fn.Block(overflow);
            Raise(ErrorIds.Overflow, line);
            fn.Block(fine);
        }

        // the machine traps on the smallest value by -1: the divisor 1 gives what wrapping gives, the smallest value for `/` and 0 for `%`
        var divisor = fn.Value($"select i1 {edge}, {ir} 1, {ir} {r}");
        return fn.Value($"{(quotient ? "sdiv" : "srem")} {ir} {l}, {divisor}");
    }

    private string EmitComparison(BinaryExpression b, KurzType leftType, KurzType rightType)
    {
        var left = EmitExpression(b.Left);
        var right = EmitExpression(b.Right);
        return Compared(b, left, leftType, right, rightType);
    }

    /// <summary>
    /// The comparison <paramref name="b"/> of two values its sides gave, each evaluated once, which a <c>check</c> shows on its failure too
    /// (Y6): a side <c>null</c> tests the other's case, as <see cref="EmitNullTest"/> does, a nullable side is lifted
    /// (<see cref="LiftedEquality"/>), and two other values compare as their types do.
    /// </summary>
    private string Compared(BinaryExpression b, string left, KurzType leftType, string right, KurzType rightType)
    {
        if (b.Operator is TokenKind.EqualEqual or TokenKind.NotEqual && (leftType is NullType || rightType is NullType))
        {
            var (other, otherType) = leftType is NullType ? (right, rightType) : (left, leftType);
            var test = otherType is UnionType union ? IsCase(Tag(other, union), union, Types.Null) : "true";
            return b.Operator == TokenKind.EqualEqual ? test : fn.Value($"xor i1 {test}, true");
        }

        return Types.NonNull(leftType) is not null || Types.NonNull(rightType) is not null
            ? LiftedEquality(b, left, leftType, right, rightType)
            : Compare(b.Operator, left, leftType, right, rightType, b.Line);
    }

    /// <summary> <c>==</c> and <c>!=</c> with a nullable value on a side, lifted as C#'s (section 4): <c>null</c> equals <c>null</c>
    /// alone, and two values compare as their types do.
    /// </summary>
    private string LiftedEquality(BinaryExpression b, string left, KurzType leftType, string right, KurzType rightType)
    {
        string IsNull(string value, KurzType type) => type is UnionType union && Types.NonNull(union) is not null ? IsCase(Tag(value, union), union, Types.Null) : "false";
        var leftNull = IsNull(left, leftType);
        var rightNull = IsNull(right, rightType);
        var slot = fn.Alloca("i1", "equal");
        var nulls = fn.Label("null");
        var values = fn.Label("values");
        var done = fn.Label("compared");
        fn.CondBranch(fn.Value($"or i1 {leftNull}, {rightNull}"), nulls, values);
        fn.Block(nulls);
        fn.Emit($"store i1 {fn.Value($"and i1 {leftNull}, {rightNull}")}, ptr {slot}");
        fn.Branch(done);
        fn.Block(values);
        var l = Types.NonNull(leftType) is { } li ? (WithoutNull(left, (UnionType)leftType), li) : (left, leftType);
        var r = Types.NonNull(rightType) is { } ri ? (WithoutNull(right, (UnionType)rightType), ri) : (right, rightType);
        fn.Emit($"store i1 {Compare(TokenKind.EqualEqual, l.Item1, l.Item2, r.Item1, r.Item2, b.Line)}, ptr {slot}");
        fn.Branch(done);
        fn.Block(done);
        var equal = fn.Value($"load i1, ptr {slot}");
        return b.Operator == TokenKind.EqualEqual ? equal : fn.Value($"xor i1 {equal}, true");
    }

    /// <summary>T18, D3: two values that are not nullable, compared as their types are.</summary>
    private string Compare(TokenKind op, string left, KurzType leftType, string right, KurzType rightType, int line)
    {
        if (Types.IsFloating(leftType) || Types.IsFloating(rightType))
        {
            // T18, T23: both sides as the wider floating-point type, an integer side widened into it; NaN is equal to nothing and
            // unequal to everything, itself among them, and 0 equals -0, as in C#
            var common = leftType is PrimitiveType { Kind: Primitive.Double } || rightType is PrimitiveType { Kind: Primitive.Double } ? Types.Double : Types.Float;
            var l = Convert(left, leftType, common, line);
            var r = Convert(right, rightType, common, line);
            return fn.Value($"fcmp {FloatingCondition(op)} {Ir(common)} {l}, {r}");
        }

        if (Types.IsDecimal(leftType) || Types.IsDecimal(rightType))
        {
            // T18, T23: by their values, an integer side widened into a `decimal`
            var order = DecimalOrder(Convert(left, leftType, Types.Decimal, line), Convert(right, rightType, Types.Decimal, line));
            return fn.Value($"icmp {Condition(op, signed: true)} i32 {order}, 0");
        }

        if (Types.IsInteger(leftType) && Types.IsInteger(rightType))
        {
            var common = Types.CommonInteger((PrimitiveType)leftType, (PrimitiveType)rightType) ?? throw Unsupported(line, $"a comparison of {Types.A(leftType)} and {Types.A(rightType)}");
            var l = Convert(left, leftType, common, line);
            var r = Convert(right, rightType, common, line);
            return fn.Value($"icmp {Condition(op, Types.IsSigned(common))} {Ir(common)} {l}, {r}");
        }

        if (leftType is PrimitiveType { Kind: Primitive.Char } && rightType is PrimitiveType { Kind: Primitive.Char })
        {
            return fn.Value($"icmp {Condition(op, signed: false)} i32 {left}, {right}");
        }

        if (leftType is PrimitiveType { Kind: Primitive.String } && op is not (TokenKind.EqualEqual or TokenKind.NotEqual))
        {
            // T32: in the order of their bytes, which in UTF-8 is the order of their code points
            var order = fn.Value($"call i32 {RuntimeFunction("Order")}(%kz.str {left}, %kz.str {right})");
            return fn.Value($"icmp {Condition(op, signed: true)} i32 {order}, 0");
        }

        if (Types.IsTime(leftType) && Types.IsTime(rightType))
        {
            return TimeComparison(op, left, leftType, right, rightType);
        }

        if (op is not (TokenKind.EqualEqual or TokenKind.NotEqual) && Types.IsUuid(leftType) && Types.IsUuid(rightType))
        {
            return fn.Value($"icmp {Condition(op, signed: false)} i128 {UuidBits(left, (DataType)leftType)}, {UuidBits(right, (DataType)rightType)}"); // H12: by their 16 bytes
        }

        if (leftType is EnumType e)
        {
            return fn.Value($"icmp {Condition(op, Lower.EnumSigned(e.Symbol))} {Ir(leftType)} {left}, {right}"); // D12, D18: by their numbers
        }

        if (leftType is FlagsType)
        {
            return fn.Value($"icmp {Condition(op, signed: false)} {Ir(leftType)} {left}, {right}"); // D13: `==` and `!=` by the names held, the bits; the checker gives no order
        }

        if (leftType is PointerType or CFunctionType && rightType is PointerType or CFunctionType)
        {
            return fn.Value($"icmp {Condition(op, signed: false)} ptr {left}, {right}"); // R10: the addresses, compared as numbers that are never negative
        }

        if (op is not (TokenKind.EqualEqual or TokenKind.NotEqual))
        {
            throw Unsupported(line, $"`{op}` on {Types.A(leftType)}");
        }

        // the two sides as the type the other stands in: a derived value beside its base compares as the base, and is never equal to one (D15)
        var shared = Types.Assignable(leftType, rightType) ? rightType : leftType;
        // M9: two lists by IEEE's `==`, and two values of a union, whose `double` or `float` case compares as such values alone do (section
        // 4)
        var equal = Equal(Convert(left, leftType, shared, line), Convert(right, rightType, shared, line), shared, line, ieee: shared is ListType or UnionType);
        return op == TokenKind.EqualEqual ? equal : fn.Value($"xor i1 {equal}, true");
    }

    /// <summary>H12: the 16 bytes of a <c>Uuid</c> as one number, <c>High</c> above <c>Low</c>.</summary>
    private string UuidBits(string value, DataType type)
    {
        var high = fn.Value($"zext i64 {Field(value, type, 0)} to i128");
        var low = fn.Value($"zext i64 {Field(value, type, 1)} to i128");
        return fn.Value($"or i128 {fn.Value($"shl i128 {high}, 64")}, {low}");
    }

    private static string Condition(TokenKind op, bool signed) => op switch
    {
        TokenKind.EqualEqual => "eq",
        TokenKind.NotEqual => "ne",
        TokenKind.Less => signed ? "slt" : "ult",
        TokenKind.LessEqual => signed ? "sle" : "ule",
        TokenKind.Greater => signed ? "sgt" : "ugt",
        _ => signed ? "sge" : "uge",
    };

    private static string FloatingCondition(TokenKind op) => op switch
    {
        TokenKind.EqualEqual => "oeq",
        TokenKind.NotEqual => "une",
        TokenKind.Less => "olt",
        TokenKind.LessEqual => "ole",
        TokenKind.Greater => "ogt",
        _ => "oge",
    };

    // ---- conversions -----------------------------------------------------------------------------

    /// <summary>
    /// A value of <paramref name="from"/> where a <paramref name="to"/> is required (T1): the same type; an integer widened (T23); an
    /// integer or a <c>float</c> into a floating-point type (T23); an integer into a <c>decimal</c> (T23); a narrow time value into
    /// the wide pair (T29); a
    /// derived data value as its base (D6), the same block, and no data value as a type it does not derive from; a value into the one
    /// case of a union it goes to (D9, T8 with D9); a union into a union (D9 with O1); a <c>T</c>, a <c>T?</c> or <c>null</c> into a
    /// <c>weak T?</c> (R3, <see cref="Weaken"/>), which the place holds unless <paramref name="owned"/> says the callee borrows it.
    /// </summary>
    private string Convert(string value, KurzType from, KurzType to, int line, bool owned = true)
    {
        if (Types.Same(from, to) || (from is PointerType or CFunctionType && to is PointerType or CFunctionType))
        {
            return value;
        }

        if (Types.SecretOf(from) is { } held && Types.SecretOf(to) is null && (Types.Same(held, to) || (Types.IsInteger(held) && Types.IsInteger(to))))
        {
            return Convert(Field(value, (DataType)from, 0), held, to, line, owned); // H8: a secret key, or a side of T42, where a parameter takes one beside the plain value
        }

        if (from is FunctionType ff && to is FunctionType tf && !Types.SameMoves(ff, tf))
        {
            // U12: the function would borrow an argument its caller hands over as the callee's; a nullable function type or a
            // union that holds one reaches this check through its case: a function value given for `((move Cart) => void)?` is
            // converted into that case below (`Convert` of the value for the case), and a nullable one through `ConvertUnion`, which
            // converts each case
            throw Unsupported(line, "a function value whose parameter is not written `move` where its type writes `move`, which the build does not wrap (U12, F11)");
        }

        if (from is FunctionType && to is FunctionType)
        {
            return value; // F19: a `pure` function where one without the word is wanted, which nothing tells apart when the program runs
        }

        if (from is ClassType fc && to is ClassType tc)
        {
            return Layout.Fat(tc.Symbol) && !Layout.Fat(fc.Symbol) ? Pair(value, Table(fc.Symbol)) : value; // K6: an instance of a derived class with its class's table
        }

        if (from is ClassType ic && to is InterfaceType face)
        {
            return AsInterface(value, ic.Symbol, face.Symbol); // K6: the instance with its class's table for the interface
        }

        if (from is ActorType ia && to is InterfaceType actorFace)
        {
            return ActorAsInterface(value, ia.Symbol, actorFace.Symbol); // U1: the reference in a block of its own with the actor's table for the interface
        }

        if (from is WeakRefType fw && to is WeakRefType tw)
        {
            return Layout.Fat(tw.Target.Symbol) && !Layout.Fat(fw.Target.Symbol) ? Pair(value, Table(fw.Target.Symbol)) : value; // R3 with K6: the same weak count
        }

        if (to is WeakRefType weak)
        {
            return Weaken(value, from, weak, owned); // R3: a value the place holds, unless the callee borrows it
        }

        if (Types.IsInteger(from) && Types.IsInteger(to))
        {
            return Resize(value, from, to);
        }

        if ((Types.IsInteger(from) || Types.IsFloating(from)) && Types.IsFloating(to))
        {
            return ToFloating(value, from, to);
        }

        if (Types.IsInteger(from) && Types.IsDecimal(to))
        {
            return DecimalFromInteger(value, from);
        }

        if (Types.IsTime(from) && Types.IsTime(to))
        {
            return TimeBits(value, from, Types.IsWideTime(to)); // T29: the narrow pair widens
        }

        if (from is DataType && to is DataType && Types.Assignable(from, to))
        {
            return value; // D6: a block of the derived type reads as a block of its base
        }

        if (to is UnionType union)
        {
            if (from is UnionType { Named: null } source)
            {
                return ConvertUnion(value, source, union, line);
            }

            // D23: a value of a case goes into its case, a named union whole into the case that is it, as Rust's `From` wraps it

            var c = Types.CasesFor(from, union.Cases).Single();
            return MakeUnion(union, c, Convert(value, from, c, line));
        }

        throw Unsupported(line, $"{Types.A(from)} where {Types.A(to)} is required");
    }

    /// <summary>The bits of an integer in another width: extended by its own sign, or cut.</summary>
    private string Resize(string value, KurzType from, KurzType to)
    {
        var fromWidth = Lower.Size(from);
        var toWidth = Lower.Size(to);
        if (fromWidth == toWidth)
        {
            return value;
        }

        if (fromWidth < toWidth)
        {
            return fn.Value($"{(Types.IsSigned(from) ? "sext" : "zext")} {Ir(from)} {value} to {Ir(to)}");
        }

        return fn.Value($"trunc {Ir(from)} {value} to {Ir(to)}");
    }

    /// <summary>
    /// T10, T23, T26: an integer as the nearest value a floating-point type holds, a <c>float</c> as the <c>double</c> that holds it, a
    /// <c>double</c> as the nearest <c>float</c>, an infinity beyond its range, NaN and the infinities kept, and a value of the type itself as it is.
    /// </summary>
    private string ToFloating(string value, KurzType from, KurzType to)
    {
        if (Types.IsInteger(from))
        {
            return fn.Value($"{(Types.IsSigned(from) ? "sitofp" : "uitofp")} {Ir(from)} {value} to {Ir(to)}");
        }

        var (held, wanted) = (Lower.Size(from), Lower.Size(to));
        return held == wanted ? value : fn.Value($"{(held < wanted ? "fpext" : "fptrunc")} {Ir(from)} {value} to {Ir(to)}");
    }

    /// <summary>
    /// T26: a floating-point value into an integer type, its fraction dropped toward zero. A value beyond the type's range, an
    /// infinity and NaN raise <c>overflow</c> in a test build; in a release build they give the type's largest or smallest value,
    /// and NaN 0, as LLVM's saturating conversion does.
    /// </summary>
    private string FromFloating(string value, KurzType from, KurzType to, int line)
    {
        var ir = Ir(from);
        var instruction = Types.IsSigned(to) ? "fptosi" : "fptoui";
        if (!test)
        {
            var intrinsic = $"llvm.{instruction}.sat.{Ir(to)}.{(ir == "float" ? "f32" : "f64")}";
            module.Declare($"declare {Ir(to)} @{intrinsic}({ir})");
            return fn.Value($"call {Ir(to)} @{intrinsic}({ir} {value})");
        }

        // it fits above the smallest value minus one and below the largest plus one, which no NaN is; where the floating-point
        // type cannot hold the smallest minus one, it holds nothing between that and the smallest
        var (min, max) = Types.Range(to);
        var low = Holds(from, min - 1)
            ? fn.Value($"fcmp ogt {ir} {value}, {RealText((double)(min - 1))}")
            : fn.Value($"fcmp oge {ir} {value}, {RealText((double)min)}");
        var high = fn.Value($"fcmp olt {ir} {value}, {RealText((double)(max + 1))}");
        var fail = fn.Label("overflow");
        var ok = fn.Label("fits");
        fn.CondBranch(fn.Value($"and i1 {low}, {high}"), ok, fail);
        fn.Block(fail);
        Raise(ErrorIds.Overflow, line);
        fn.Block(ok);
        return fn.Value($"{instruction} {ir} {value} to {Ir(to)}");
    }

    /// <summary>Whether the floating-point type holds the integer exactly.</summary>
    private static bool Holds(KurzType type, BigInteger value) =>
        type is PrimitiveType { Kind: Primitive.Float } ? new BigInteger((float)value) == value : new BigInteger((double)value) == value;

    // ---- the text of a value (A2, A3, A8) --------------------------------------------------------

    /// <summary>The text of a value as <see cref="TextOf"/> makes it, a temporary of the region where it made one.</summary>
    private string Text(string value, KurzType type, int line) => MakesText(type) ? Temp(TextOf(value, type, line), Types.String) : TextOf(value, type, line);

    /// <summary>
    /// Whether <see cref="TextOf"/> makes a text for a value of the type, which holds a count its caller lets go of: for every type but a
    /// string, which is its own text, and a <c>bool</c>, <c>null</c> and a hasher, whose texts are literals; an enum's text is a
    /// literal but for a value no case names, whose number is made (A4), and the count let go of a literal changes nothing.
    /// </summary>
    private static bool MakesText(KurzType type) => type is not (PrimitiveType { Kind: Primitive.String or Primitive.Bool } or NullType or HasherType);

    /// <summary>
    /// The text of a value as `print` and an interpolation show it (A1, L6), as a <c>%kz.str</c>, made by the runtime: a string as it
    /// is, a <c>bool</c> as a literal, and for every other type a text whose count the caller holds (<see cref="MakesText"/>).
    /// </summary>
    private string TextOf(string value, KurzType type, int line)
    {
        switch (type)
        {
            case PrimitiveType { Kind: Primitive.String }:
                return value;
            case PrimitiveType p when Types.IsInteger(p):
                {
                    var signed = Types.IsSigned(type);
                    var wide = Resize(value, type, signed ? Types.Long : Types.ULong);
                    return fn.Value($"call %kz.str {RuntimeFunction(signed ? "TextOfLong" : "TextOfULong")}(i64 {wide})");
                }

            case PrimitiveType { Kind: Primitive.Bool }:
                return fn.Value($"select i1 {value}, %kz.str {StringValue("true")}, %kz.str {StringValue("false")}");
            case PrimitiveType { Kind: Primitive.Char }:
                return fn.Value($"call %kz.str {RuntimeFunction("TextOfChar")}(i32 {value})");
            case PrimitiveType { Kind: Primitive.Double }:
                return fn.Value($"call %kz.str {RuntimeFunction("TextOfDouble")}(i64 {fn.Value($"bitcast double {value} to i64")})"); // A4, A14: from its bits
            case PrimitiveType { Kind: Primitive.Float }:
                return fn.Value($"call %kz.str {RuntimeFunction("TextOfFloat")}(i32 {fn.Value($"bitcast float {value} to i32")})"); // A8, A11
            case PrimitiveType { Kind: Primitive.Decimal }:
                {
                    var (low, high) = DecimalWords(value);
                    return fn.Value($"call %kz.str {RuntimeFunction("TextOfDecimal")}(i64 {low}, i64 {high})"); // A8
                }

            case PrimitiveType p when Types.IsTime(p):
                return TimeText(value, type); // A12, A16

            case DataType or UnionType:
                return DerivedText(value, type, line);
            case ClassType c:
                return InstanceText(value, c); // A5
            case InterfaceType face:
                return face.Symbol.TextMethod is { } faceText ? CallThrough(faceText, value, face.Symbol, [], line) // A10
                    : namesClasses ? FaceText(value, face.Symbol) // O7: in the text of a thrown value, that of the instance's class
                    : throw new InvalidOperationException($"`{face}` declares no `Text()`: `no-text`, which the checker reports (A10)");
            case WeakRefType w:
                {
                    // A4 with R3: the text of what its read gives, the target's `Text()` or `null`
                    var strong = Upgraded(value, w);
                    var text = TextOf(strong, Types.Read(w), line);
                    Release(strong, Types.Read(w));
                    return text;
                }

            case EnumType e:
                return EnumText(value, e); // A4
            case FlagsType f:
                return FlagsText(value, f); // A13
            case NullType:
                return StringValue("null"); // A4
            case HasherType:
                return NameValue(type.Text); // H6: the name of its type and nothing of its state
            case ActorType:
                return fn.Value($"call %kz.str {RuntimeFunction("ActorText")}(%kz.str {NameValue(type.Text)}, i64 {fn.Value($"extractvalue %kz.actor {value}, 1")})"); // U2: `Counter#1`, of the number
            case TextBuilderType:
                return SharedText(value, fn.Value($"sext i32 {ListCount(value)} to i64")); // X15: the text it holds, its block shared as `ToString()` shares it
            case ListType list:
                return ListText(value, list, line);
            case MapType map:
                return MapText(value, map, line);
            default:
                throw Unsupported(line, $"the text of {Types.A(type)}");
        }
    }
}
