using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Emit;

/// <summary>
/// H8: what a program computes with a <c>Secret&lt;T&gt;</c>. A secret is laid out as the data value it is, with one field. An integer and a
/// <c>bool</c> pass a barrier where they become a secret, where a secret list gives an item and where an operation on a secret gives a
/// result: an <c>asm</c> with no instruction that takes the value in a register and gives it back. LLVM knows
/// nothing of what comes out, so that it cannot tell a mask of zeros or ones from any other number and turn code without a branch into one.
/// A vector passes none: the instructions a program calls on one are its own, and no branch is made of 128 bits.
/// </summary>
public sealed partial class Emitter
{
    /// <summary>The value in a register the optimiser knows nothing of; a <c>bool</c> passes as a byte.</summary>
    private string Barrier(string value, KurzType type)
    {
        var ir = Ir(type);
        if (ir == "i1")
        {
            var widened = fn.Value($"zext i1 {value} to i8");
            return fn.Value($"trunc i8 {fn.Value($"call i8 asm \"\", \"=r,0\"(i8 {widened}) nounwind")} to i1");
        }

        return fn.Value($"call {ir} asm \"\", \"=r,0\"({ir} {value}) nounwind");
    }

    /// <summary>The value behind a barrier where it is an integer or a <c>bool</c>; a value of another type as it is.</summary>
    private string Hidden(string value, KurzType type) => Types.IsInteger(type) || Types.Same(type, Types.Bool) ? Barrier(value, type) : value;

    /// <summary>H8, R10: what is read through a pointer, a secret behind a barrier, since LLVM can know what was written there; any other value as it is.</summary>
    private string HiddenRead(string value, KurzType type) => Types.SecretOf(type) is null ? value : SecretResult(Plain(value, type).Value, type)!;

    /// <summary>
    /// H8, R10: a secret integer that an assignment only copies from one address to another, <c>*p = *q</c>, without a barrier: nothing is computed
    /// of it, and a read through a pointer at its new place passes one, so that LLVM may copy a whole run of them at once; where the place is a
    /// variable or a field that is read by its name as well, LLVM does not know that the pointer leads there (<see cref="PlaceHidden"/>). Null of any
    /// other assignment, one to a field among them, whose read passes no barrier.
    /// </summary>
    private string? SecretCopied(Assignment a)
    {
        var type = TypeOf(a.Value);
        if (Types.SecretOf(type) is not { } held || !Types.IsInteger(held) || !Types.Same(type, TypeOf(a.Target)) || !ThroughPointer(a.Target))
        {
            return null;
        }

        return Unwrap(a.Value) switch
        {
            UnaryExpression { Operator: TokenKind.Star } u => fn.Value($"load {Ir(type)}, ptr {EmitExpression(u.Operand)}"),
            IndexExpression { Conditional: false } i when TypeOf(i.Target) is Semantics.PointerType p => fn.Value($"load {Ir(type)}, ptr {ElementPointer(EmitExpression(i.Target), p.Pointee, i.Index)}"),
            _ => null,
        };
    }

    /// <summary>R10: whether an expression is a place that a pointer leads to, <c>*p</c> or <c>p[i]</c>.</summary>
    private bool ThroughPointer(Expression e) => Unwrap(e) switch
    {
        UnaryExpression { Operator: TokenKind.Star } => true,
        IndexExpression { Conditional: false } i => TypeOf(i.Target) is Semantics.PointerType,
        _ => false,
    };

    /// <summary>
    /// H8, R10: the address of a place whose type is or holds a secret, behind a barrier, so that LLVM cannot tell what a write through the pointer
    /// leaves in the place, which a read by its name gives without one; the address of any other place as it is.
    /// </summary>
    private string PlaceHidden(string place, KurzType type) => SecretIn(type) ? fn.Value($"call ptr asm \"\", \"=r,0\"(ptr {place}) nounwind") : place;

    /// <summary>H8: whether a value of the type is a secret, or is laid out with one in it.</summary>
    private bool SecretIn(KurzType type) => type switch
    {
        DataType d => Types.SecretOf(d) is not null || (!layout.IsBlock(d) && Layout.Fields(d).Any(SecretIn)),
        Semantics.UnionType u => u.Cases.Any(SecretIn),
        _ => false,
    };

    /// <summary>H8, R18: what an instruction gives, a secret where one of its values was one: a lane's number behind a barrier; null of one that gives nothing.</summary>
    private string? SecretResult(string? value, KurzType type) =>
        value is not null && Types.SecretOf(type) is { } held ? Make((DataType)type, [Hidden(value, held)]) : value;

    /// <summary>A side of an operation on secrets: the value a secret holds, or the plain value as it is, with its type.</summary>
    private (string Value, KurzType Type) PlainSide(Expression e)
    {
        var type = TypeOf(e);
        return Plain(EmitExpression(e), type);
    }

    /// <summary>What a secret holds, with its type, or a plain value as it is.</summary>
    private (string Value, KurzType Type) Plain(string value, KurzType type) =>
        Types.SecretOf(type) is { } held ? (Field(value, (DataType)type, 0), held) : (value, type);

    /// <summary>H8: an operator the checker takes on a secret, on the plain values, its result a secret behind a barrier.</summary>
    private string EmitSecretBinary(BinaryExpression b, DataType secret)
    {
        var type = secret.TypeArguments[0];
        if (Rotation(b, type) is var (rotated, count))
        {
            var ir = Ir(type);
            module.Declare($"declare {ir} @llvm.fshl.{ir}({ir}, {ir}, {ir})");
            var turned = PlainSide(rotated).Value;
            return Make(secret, [Barrier(fn.Value($"call {ir} @llvm.fshl.{ir}({ir} {turned}, {ir} {turned}, {ir} {Number(count)})"), type)]);
        }

        var (left, leftType) = PlainSide(b.Left);
        var (right, rightType) = PlainSide(b.Right);
        var value = b.Operator switch
        {
            TokenKind.PlusPercent => Wrapped("add"),
            TokenKind.MinusPercent => Wrapped("sub"),
            TokenKind.StarPercent => Wrapped("mul"),
            TokenKind.Ampersand => Wrapped("and"),
            TokenKind.Bar => Wrapped("or"),
            TokenKind.Caret => Wrapped("xor"),
            TokenKind.LessLess or TokenKind.GreaterGreater => Shifted(b.Operator, Convert(left, leftType, type, b.Line), right, rightType, type),
            _ => Compared(b, left, leftType, right, rightType),
        };
        return Make(secret, [Barrier(value, type)]);

        string Wrapped(string instruction)
        {
            var l = Convert(left, leftType, type, b.Line);
            return fn.Value($"{instruction} {Ir(type)} {l}, {Convert(right, rightType, type, b.Line)}");
        }
    }

    /// <summary>
    /// H8: the variable and the places to the left of <c>x &lt;&lt; n | x &gt;&gt; (w - n)</c>, in either order, of one variable of an integer without a
    /// sign and two constant counts that add up to its <c>w</c> bits: one instruction, which the barrier behind each of the three operations
    /// would keep LLVM from finding, and which moves the bits and joins none, so that nothing of the value is known after it.
    /// </summary>
    private (NameExpression Variable, int Left)? Rotation(BinaryExpression b, KurzType type)
    {
        if (b.Operator != TokenKind.Bar || !Types.IsUnsigned(type) || Unwrap(b.Left) is not BinaryExpression one || Unwrap(b.Right) is not BinaryExpression two
            || one.Operator is not (TokenKind.LessLess or TokenKind.GreaterGreater) || two.Operator is not (TokenKind.LessLess or TokenKind.GreaterGreater) || one.Operator == two.Operator
            || Unwrap(one.Left) is not NameExpression x || Unwrap(two.Left) is not NameExpression y || !Model.IsVariable(x) || !Model.IsVariable(y) || !ReferenceEquals(Model.VariableOf(x), Model.VariableOf(y))
            || !Types.Same(TypeOf(x), TypeOf(b)) || Model.TypeOf(one.Right).Constant is not IntegerConstant { Value: var first } || Model.TypeOf(two.Right).Constant is not IntegerConstant { Value: var second }
            || first <= 0 || second <= 0 || first + second != Types.Width(type))
        {
            return null;
        }

        return (x, (int)(one.Operator == TokenKind.LessLess ? first : second));
    }

    /// <summary>H8: <c>~s</c>, the bits of the value a secret holds turned over, a secret again.</summary>
    private string EmitSecretNot(UnaryExpression u, DataType secret)
    {
        var type = secret.TypeArguments[0];
        var (value, from) = PlainSide(u.Operand);
        return Make(secret, [Barrier(fn.Value($"xor {Ir(type)} {Convert(value, from, type, u.Line)}, -1"), type)]);
    }

    /// <summary>H8: <c>Secret.Select(condition, a, b)</c>: both sides, and a mask of ones or zeros from the condition that keeps the bits of one.</summary>
    private string EmitSecretSelect(CallExpression c, CallInfo info)
    {
        var secret = (DataType)Sub(info.Result);
        var type = secret.TypeArguments[0];
        var sides = Arguments(c, info, i => i == 0 ? new DataType(secret.Symbol, [Types.Bool]) : secret, _ => false, _ => null, cConvention: false, owned: false);
        var plain = sides.Select((side, i) =>
        {
            var held = i == 0 ? Types.Bool : type;
            var given = i == 0 ? new DataType(secret.Symbol, [Types.Bool]) : secret;
            return Field(side[(Ir(given).Length + 1)..], given, 0) is var value && Ir(held) == "i1" ? fn.Value($"zext i1 {value} to i8") : value;
        }).ToList();
        var ir = Ir(type) == "i1" ? "i8" : Ir(type);
        var condition = fn.Value($"call i8 asm \"\", \"=r,0\"(i8 {plain[0]}) nounwind");
        var wide = ir == "i8" ? condition : fn.Value($"zext i8 {condition} to {ir}");
        var mask = fn.Value($"call {ir} asm \"\", \"=r,0\"({ir} {fn.Value($"sub {ir} 0, {wide}")}) nounwind");
        var kept = fn.Value($"and {ir} {plain[1]}, {mask}");
        var other = fn.Value($"and {ir} {plain[2]}, {fn.Value($"xor {ir} {mask}, -1")}");
        var chosen = fn.Value($"or {ir} {kept}, {other}");
        return Make(secret, [Barrier(Ir(type) == "i1" ? fn.Value($"trunc i8 {chosen} to i1") : chosen, type)]);
    }
}
