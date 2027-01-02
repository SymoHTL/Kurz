using System.Globalization;
using System.Text;
using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Tests;

/// <summary>
/// Writes a syntax tree as one line of nested brackets, so that a test states the whole shape it
/// expects: <c>(declare x (int 1))</c>. Lines are not printed; tests that are about a line read it
/// from the node.
/// </summary>
internal static class SyntaxPrinter
{
    public static string Print(ProgramSyntax program) => string.Join(" ", program.Statements.Select(Print));

    public static string Print(Statement statement) => statement switch
    {
        Block { Parallel: true } p => $"(parallel {Print(p with { Parallel = false })})",
        Block b => $"{{{string.Join(" ", b.Statements.Select(Print))}}}",
        VariableDeclaration v => $"({(v.Mut ? "mut-" : "")}declare {Mods(v.Modifiers & ~Modifiers.Mut)}{Type(v.Type)}{v.Name}{(v.Value is null ? "" : " " + Print(v.Value))})",
        AssignOrDeclare a => $"(assign-or-declare {a.Name} {Print(a.Value)})",
        Assignment a => $"(assign {Print(a.Target)} {Print(a.Value)})",
        ExpressionStatement e => Print(e.Expression),
        SendStatement s => $"(send {Print(s.Call)})",
        WithinStatement w => w.Bound is null ? $"(without-deadline {Print(w.Body)})" : $"(within {Print(w.Bound)} {Print(w.Body)})",
        DecisionStatement d => $"(decide {d.Word})",
        IfStatement i => $"(if {Print(i.Condition)} {Print(i.Then)}{(i.Else is null ? "" : " else " + Print(i.Else))})",
        WhileStatement w => $"({Label(w.Label)}while {Print(w.Condition)} {Print(w.Body)})",
        ForInStatement f => $"({Label(f.Label)}for {f.Variable}{(f.Second is null ? "" : ", " + f.Second.Name)} in {Print(f.Collection)} {Print(f.Body)}{(f.Arms is null ? "" : " else " + Arms(f.Arms))})",
        MatchStatement m => $"(match {Print(m.Subject)} {Arms(m.Arms)})",
        BreakStatement b => $"(break{Jump(b.Label)}{(b.Value is null ? "" : " " + Print(b.Value))})",
        ContinueStatement c => $"(continue{Jump(c.Label)})",
        ReturnStatement r => r.Value is null ? "(return)" : $"(return {Print(r.Value)})",
        ThrowStatement t => t.Value is null ? "(throw)" : $"(throw {Print(t.Value)})",
        FailStatement f => $"(fail {f.Crash.Name})",
        RawBlock r => $"(raw {Print(r.Body)})",
        ConstAssertStatement c => $"(const-assert {Print(c.Condition)} {Print(c.Text)})",
        TestDeclaration t => t.Cluster ? $"(test-cluster {Print(t.Body)})" : $"(test {t.Written} {(t.Parameters is null ? "" : $"({Parameters(t.Parameters)}) ")}{string.Concat((t.Rows ?? []).Select(r => $"(row {Arguments(r.Arguments)}) "))}{Print(t.Body)})",
        RunValueDeclaration r => $"(per-run {Print(r.Declaration)})",
        AssertionStatement a => $"(check {Print(a.Condition)} {Quote(a.Text)})",
        SnapshotStatement s => $"(check-snapshot {Print(s.Value)}{(s.Stored is null ? "" : " " + Print(s.Stored))} {Quote(s.Text)})",
        MockStatement m => $"(mock {Type(m.Target).TrimEnd()} with {Type(m.Replacement).TrimEnd()})",
        AdvanceStatement a => $"(advance {Print(a.Duration)})",
        UseStatement u => $"(use {u.Target})",
        AsmStatement a => $"(asm {string.Join(" ", a.Templates.Select(x => Quote(x.Text)))}{string.Concat(a.Operands.Select(o => " " + Operand(o)))})",
        ExternBlock e => $"(extern{(e.Library is null ? "" : " in " + Quote(e.Library))} {{{string.Join(" ", e.Functions.Select(CFunction))}}})",
        FunctionDeclaration f => Function(f),
        FieldDeclaration f => $"(field {Mods(f.Modifiers)}{Type(f.Type)}{f.Name}{(f.Value is null ? "" : " " + Print(f.Value))})",
        ConstructorDeclaration c => $"(constructor {Mods(c.Modifiers)}{c.Name}({Parameters(c.Parameters)}){(c.ThisArguments is null ? "" : " this(" + Arguments(c.ThisArguments) + ")")}{(c.BaseArguments is null ? "" : " base(" + Arguments(c.BaseArguments) + ")")} {Print(c.Body)})",
        TypeDeclaration t => TypeDeclaration(t),
        _ => throw new InvalidOperationException(statement.GetType().Name),
    };

    /// <summary>An operand of an <c>asm</c> as the parser split it: <c>[r = inout(reg) count]</c>, <c>[out("eax") x =&gt; y]</c>.</summary>
    private static string Operand(AsmOperand o)
    {
        var arguments = o.Arguments is null ? "" : "(" + string.Join(", ", o.Arguments.Select(a => a.Quoted ? Quote(a.Text) : a.Text)) + ")";
        var value = o.Value is null ? "" : " " + Print(o.Value) + (o.Output is null ? "" : " => " + Print(o.Output));
        var body = o.Body is null ? "" : " " + Print(o.Body);
        return $"[{(o.Name is null ? "" : o.Name + " = ")}{o.Word}{arguments}{value}{body}]";
    }

    private static string CFunction(ExternFunction f) =>
        $"(c-function {Mods(f.Modifiers)}{Type(f.ReturnType)}{f.Name}({Parameters(f.Parameters)}{(f.Variadic ? (f.Parameters.Count == 0 ? "..." : ", ...") : "")}))";

    private static string Function(FunctionDeclaration f)
    {
        var typeParameters = TypeParameters(f.TypeParameters);
        var body = f.ExpressionBody is not null ? " => " + Print(f.ExpressionBody) : f.BlockBody is not null ? " " + Print(f.BlockBody) : "";
        var within = f.Within is null ? "" : $" (within {Print(f.Within)})";
        return $"(function {Mods(f.Modifiers)}{Type(f.ReturnType)}{f.Name}{typeParameters}({Parameters(f.Parameters)}){within}{body})";
    }

    /// <summary>
    /// Type parameters with their limits, <c>&lt;T, U: Shape, V: Shape &amp; Named&gt;</c>, and one that holds a constant with its type and default,
    /// <c>&lt;const Mode M = (. Mode Plain)&gt;</c>, so that a limit or a default the parser dropped shows; nothing for none.
    /// </summary>
    private static string TypeParameters(IReadOnlyList<TypeParameter> parameters) =>
        parameters.Count == 0 ? "" : "<" + string.Join(", ", parameters.Select(TypeParameter)) + ">";

    private static string TypeParameter(TypeParameter p) => p switch
    {
        { Constant: { } constant } => $"const {Type(constant)}{p.Name}{(p.Default is null ? "" : " = " + Print(p.Default))}",
        { Limits.Count: > 0 } => $"{p.Name}: {string.Join(" + ", p.Limits.Select(l => Type(l).TrimEnd()))}",
        _ => p.Name,
    };

    private static string TypeDeclaration(TypeDeclaration t)
    {
        var sb = new StringBuilder("(").Append(t.Kind.ToString().ToLowerInvariant()).Append(' ').Append(Mods(t.Modifiers)).Append(t.Name).Append(TypeParameters(t.TypeParameters));

        if (t.PrimaryConstructor is not null)
        {
            sb.Append('(').Append(Parameters(t.PrimaryConstructor)).Append(')');
        }

        if (t.Cases is not null)
        {
            sb.Append('(').Append(string.Join(", ", t.Cases.Select(c => Type(c).TrimEnd()))).Append(')'); // D22: the cases of a named union
        }

        if (t.Bases.Count > 0)
        {
            // one list after the colon, so that `: A, B` and a chain of colons the parser might accept print differently
            sb.Append(" : ").Append(string.Join(", ", t.Bases.Select(b => Type(b.Type).TrimEnd() + (b.Arguments is null ? "" : "(" + Arguments(b.Arguments) + ")"))));
        }

        if (t.Target is not null)
        {
            sb.Append(" for ").Append(Type(t.Target).TrimEnd()); // section 4: the type an `impl` block is for
        }

        if (t.EqualBy.Count > 0)
        {
            sb.Append(" equal by ").Append(string.Join(", ", t.EqualBy));
        }

        if (t.Values.Count > 0)
        {
            sb.Append(" {").Append(string.Join(", ", t.Values.Select(v => v.Number is null ? v.Name : $"{v.Name} = {Print(v.Number)}"))).Append('}');
        }

        if (t.Clauses is { Count: > 0 } clauses)
        {
            sb.Append(' ').Append(string.Join(" ", clauses.Select(c => c.Policy is { } policy ? Policy(policy) : c.Size is { } size ? $"[{c.Word} {c.Line} {Print(size)}]" : $"[{string.Join(" ", new[] { c.Word, $"{c.Line}" }.Concat(c.Words ?? []))}]"))); // U1: each clause's word with its line, `stack`'s size, the type's policy (U27), the words of `per` (U51)
        }

        if (t.Members is not null)
        {
            sb.Append(" {").Append(string.Join(" ", t.Members.Select(Print))).Append('}'); // `{}` for a body with nothing in it, nothing for no body
        }

        return sb.Append(')').ToString();
    }

    private static string Mods(Modifiers modifiers) => modifiers == Modifiers.None ? "" : modifiers.ToString().ToLowerInvariant().Replace(", ", " ", StringComparison.Ordinal) + " ";

    private static string Parameters(IReadOnlyList<Parameter> parameters) =>
        string.Join(", ", parameters.Select(p => $"{(p.Mut ? "mut " : "")}{(p.Move ? "move " : "")}{Type(p.Type)}{p.Name}{(p.Default is null ? "" : " = " + Print(p.Default))}"));

    private static string Arguments(IReadOnlyList<Argument> arguments) =>
        string.Join(", ", arguments.Select(a => $"{(a.Name is null ? "" : a.Name + ": ")}{(a.Word == ArgumentWord.None ? "" : a.Word.ToString().ToLowerInvariant() + " ")}{Print(a.Value)}"));

    /// <summary>C12: the label a loop carries, printed before its word.</summary>
    private static string Label(string? label) => label is null ? string.Empty : label + ": ";

    /// <summary>C12: the label a <c>break</c> or a <c>continue</c> names, in a form of its own, so that a label and a value that is a name print apart.</summary>
    private static string Jump(string? label) => label is null ? string.Empty : " label:" + label;

    private static string Arms(IReadOnlyList<MatchArm> arms) => "[" + string.Join(" ", arms.Select(a => $"({Pattern(a.Pattern)} => {Print(a.Body)})")) + "]";

    private static string Pattern(Pattern pattern) => pattern switch
    {
        ElsePattern e => e.Binding is null ? "else" : "else " + e.Binding,
        ValuePattern v => Print(v.Value),
        // a type pattern without a binding is marked, so that it never prints as the value pattern of a name
        TypePattern t => t.Binding is null ? "(type " + Type(t.Type).TrimEnd() + ")" : Type(t.Type).TrimEnd() + " " + t.Binding,
        _ => throw new InvalidOperationException(pattern.GetType().Name),
    };

    /// <summary>A type followed by a space, or nothing for an absent type.</summary>
    public static string Type(TypeSyntax? type) => type switch
    {
        null => "",
        NamedType n => n.Name + (n.TypeArguments.Count == 0 ? "" : "<" + string.Join(", ", n.TypeArguments.Select(a => Type(a).TrimEnd())) + ">") + " ",
        // a union, a function type or a weak type inside another type is parenthesized, so that each tree prints as itself:
        // `(A | B)?` against `A | B?`, `((int) => int) | B` against `(int) => (int | B)`, `(A | B) | C` against `A | (B | C)`,
        // `weak (A | B)` against `weak A | B`
        NullableType { Inner: FunctionType or UnionType or WeakType or ExternFunctionType } n => "(" + Type(n.Inner).TrimEnd() + ")? ",
        NullableType n => Type(n.Inner).TrimEnd() + "? ",
        UnionType u => string.Join(" | ", u.Cases.Select(c => c is FunctionType or UnionType or ExternFunctionType ? "(" + Type(c).TrimEnd() + ")" : Type(c).TrimEnd())) + " ",
        ConditionalCase c => (c.Case is FunctionType or UnionType or ExternFunctionType ? "(" + Type(c.Case).TrimEnd() + ")" : Type(c.Case).TrimEnd()) + " when (" + Print(c.Condition) + ") ", // O12
        FunctionType f => "(" + string.Join(", ", f.Parameters.Select((p, i) => (f.Moves?[i] == true ? "move " : "") + Type(p).TrimEnd())) + ") => " + (f.Result is UnionType ? "(" + Type(f.Result).TrimEnd() + ") " : Type(f.Result)),
        WeakType { Inner: UnionType } w => "weak (" + Type(w.Inner).TrimEnd() + ") ",
        WeakType w => "weak " + Type(w.Inner),
        VoidType => "void ",
        ConstantTypeArgument c => Print(c.Value) + " ",
        // a pointer to a union, a function type or a weak type is parenthesized as a nullable one is: `(A | B)*` against `A | B*`
        PointerType { Pointee: FunctionType or UnionType or WeakType or ExternFunctionType } p => "(" + Type(p.Pointee).TrimEnd() + ")* ",
        PointerType p => Type(p.Pointee).TrimEnd() + "* ",
        ExternFunctionType f => "extern \"C\" (" + string.Join(", ", f.Parameters.Select(p => Type(p).TrimEnd())) + ") => " + (f.Result is UnionType ? "(" + Type(f.Result).TrimEnd() + ") " : Type(f.Result)),
        _ => throw new InvalidOperationException(type.GetType().Name),
    };

    public static string Print(Expression expression) => expression switch
    {
        IntegerLiteral i => $"(int {i.Value.Digits}{(i.Value.Radix == 10 ? "" : "r" + i.Value.Radix.ToString(CultureInfo.InvariantCulture))}{i.Value.Suffix})",
        RealLiteral r => $"(real {r.Value.Text}{r.Value.Suffix})",
        UnitLiteral u => $"(unit {u.Value.Number}{u.Value.Unit})",
        StringLiteral s => "(string " + string.Join(" ", s.Segments.Select(seg => seg is TextSegment t ? Quote(t.Text) : Print(((HoleSegment)seg).Expression))) + ")",
        CharLiteral c => $"(char {c.CodePoint})",
        BoolLiteral b => b.Value ? "true" : "false",
        NullLiteral => "null",
        NameExpression n => n.Name,
        ThisExpression => "this",
        MemberAccess m => $"({(m.Conditional ? "?." : ".")} {Print(m.Target)} {m.Member})",
        TypeMemberAccess m => $"(. {Type(m.Type).TrimEnd()} {m.Member})",
        CallExpression { Vouch: > 0 } c => $"(vouch {c.Vouch} {Print(c with { Vouch = 0 })})",
        CallExpression c => $"(call {Print(c.Callee)}{(c.TypeArguments.Count == 0 ? "" : "<" + string.Join(", ", c.TypeArguments.Select(t => Type(t).TrimEnd())) + ">")}{(c.Arguments.Count == 0 ? "" : " " + Arguments(c.Arguments))}{(c.Within is null ? "" : $" (within {Print(c.Within)})")})",
        IndexExpression i => $"(index {Print(i.Target)} {Print(i.Index)})",
        ListLiteral l => "(list" + string.Concat(l.Items.Select(item => " " + Print(item))) + ")",
        UnaryExpression u => $"({Op(u.Operator)} {Print(u.Operand)})",
        BinaryExpression b => $"({Op(b.Operator)} {Print(b.Left)} {Print(b.Right)})",
        ConditionalExpression c => $"(?: {Print(c.Condition)} {Print(c.Then)} {Print(c.Else)})",
        RangeExpression r => $"({(r.Inclusive ? ".." : "..<")} {(r.Start is null ? "open" : Print(r.Start))} {(r.End is null ? "open" : Print(r.End))})",
        AttemptExpression a => $"({a.Word}{(a.Lend is null ? "" : " lend " + a.Lend)} {Print(a.Body)})",
        LoopExpression l => $"({Label(l.Label)}loop {Print(l.Body)})",
        LambdaExpression l => $"(lambda ({Parameters(l.Parameters)}) {(l.ExpressionBody is not null ? Print(l.ExpressionBody) : Print(l.BlockBody!))})",
        MatchExpression m => $"(match-expression {Print(m.Subject)} {Arms(m.Arms)})",
        WithExpression w => $"(with {Print(w.Target)} {string.Join(", ", w.Assignments.Select(a => a.Field + " = " + Print(a.Value)))})",
        ElseExpression e => $"(else {Print(e.Call)} {Arms(e.Arms)})",
        ParenthesizedExpression p => $"(paren {Print(p.Inner)})",
        SpawnExpression s => $"(spawn {Print(s.Call)}{(s.Policy is { } policy ? " " + Policy(policy) : "")})",
        _ => throw new InvalidOperationException(expression.GetType().Name),
    };

    /// <summary>U25, U26: the words of a policy with the line of its <c>on crash</c>, each knob with its value.</summary>
    private static string Policy(CrashPolicy p) =>
        $"[on crash {p.Line} {p.Word}{(p.After is null ? "" : $" after {Print(p.After)}")}{(p.Max is null ? "" : $" max {Print(p.Max)} in {Print(p.Within!)}")}{(p.Block is null ? "" : " " + Print(p.Block))}]";

    private static string Quote(string text) => "\"" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    private static string Op(TokenKind kind) => kind switch
    {
        TokenKind.Plus => "+",
        TokenKind.Minus => "-",
        TokenKind.Star => "*",
        TokenKind.Slash => "/",
        TokenKind.Percent => "%",
        TokenKind.PlusPercent => "+%",
        TokenKind.MinusPercent => "-%",
        TokenKind.StarPercent => "*%",
        TokenKind.EqualEqual => "==",
        TokenKind.NotEqual => "!=",
        TokenKind.Less => "<",
        TokenKind.LessEqual => "<=",
        TokenKind.Greater => ">",
        TokenKind.GreaterEqual => ">=",
        TokenKind.AmpersandAmpersand => "&&",
        TokenKind.BarBar => "||",
        TokenKind.Bang => "!",
        TokenKind.Ampersand => "&",
        TokenKind.Bar => "|",
        TokenKind.Caret => "^",
        TokenKind.Tilde => "~",
        TokenKind.LessLess => "<<",
        TokenKind.GreaterGreater => ">>",
        TokenKind.QuestionQuestion => "??",
        _ => kind.ToString(),
    };
}
