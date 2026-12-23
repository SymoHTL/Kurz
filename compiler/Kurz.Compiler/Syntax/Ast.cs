using Kurz.Compiler.Text;

namespace Kurz.Compiler.Syntax;

/// <summary>
/// The syntax tree. Every node carries the 1-based line a diagnostic about it names (E1): for a
/// binary operator the line of the operator, for an argument its own line, for a statement the
/// line it starts on.
/// </summary>
public abstract record Node(int Line);

// ---- types -------------------------------------------------------------------------------------

public abstract record TypeSyntax(int Line) : Node(Line);

/// <summary>A type by name, a built-in one (L19) or a declared one, with its type arguments (T17): <c>int</c>, <c>List&lt;int&gt;</c>.</summary>
public sealed record NamedType(int Line, string Name, IReadOnlyList<TypeSyntax> TypeArguments) : TypeSyntax(Line);

/// <summary><c>T?</c> (N1).</summary>
public sealed record NullableType(int Line, TypeSyntax Inner) : TypeSyntax(Line);

/// <summary><c>A | B</c> (D9).</summary>
public sealed record UnionType(int Line, IReadOnlyList<TypeSyntax> Cases) : TypeSyntax(Line);

/// <summary><c>(int) => bool</c> (F11), with <c>move</c> before a parameter's type where <paramref name="Moves"/> says so, <c>(move Cart) => void</c> (U12); null where no parameter has it.</summary>
public sealed record FunctionType(int Line, IReadOnlyList<TypeSyntax> Parameters, TypeSyntax Result, IReadOnlyList<bool>? Moves = null) : TypeSyntax(Line);

/// <summary><c>weak T?</c> (R3, R5). The inner type is what was written after <c>weak</c>, with or without its <c>?</c>.</summary>
public sealed record WeakType(int Line, TypeSyntax Inner) : TypeSyntax(Line);

/// <summary><c>void</c> (F4), as a result type.</summary>
public sealed record VoidType(int Line) : TypeSyntax(Line);

/// <summary>
/// T35: a literal among a call's type arguments, the constant a type parameter that holds one takes: <c>Buffer&lt;64&gt;()</c>,
/// <c>Pick&lt;T, true&gt;(x)</c>, an integer with its <c>-</c>, a <c>bool</c> or a <c>char</c>.
/// </summary>
public sealed record ConstantTypeArgument(int Line, Expression Value) : TypeSyntax(Line);

/// <summary><c>int*</c>, a raw pointer to what <paramref name="Pointee"/> names, <c>void*</c> among them (R10, R14).</summary>
public sealed record PointerType(int Line, TypeSyntax Pointee) : TypeSyntax(Line);

/// <summary><c>extern "C" (int) => void</c>, the type of a function that takes the C calling convention (R17).</summary>
public sealed record ExternFunctionType(int Line, IReadOnlyList<TypeSyntax> Parameters, TypeSyntax Result) : TypeSyntax(Line);

// ---- expressions -------------------------------------------------------------------------------

public abstract record Expression(int Line) : Node(Line);

/// <summary>An integer literal (L10, L11).</summary>
public sealed record IntegerLiteral(int Line, IntegerLiteralValue Value) : Expression(Line);

/// <summary>A literal with a fraction, an exponent or a floating-point or decimal suffix (L11).</summary>
public sealed record RealLiteral(int Line, RealLiteralValue Value) : Expression(Line);

/// <summary>A number with a unit (L14).</summary>
public sealed record UnitLiteral(int Line, UnitLiteralValue Value) : Expression(Line);

public abstract record StringSegment;

public sealed record TextSegment(string Text) : StringSegment;

/// <summary>An interpolation (L6), with the text between its braces, which names the field of a log call's template (P2).</summary>
public sealed record HoleSegment(Expression Expression, string Source = "", string? Format = null) : StringSegment;

/// <summary>A string literal, one line or a <c>"""</c> block, as text and holes (L6, L7, L13).</summary>
public sealed record StringLiteral(int Line, IReadOnlyList<StringSegment> Segments) : Expression(Line)
{
    public bool IsPlain => Segments.All(s => s is TextSegment);
}

/// <summary>A <c>char</c> literal (T21).</summary>
public sealed record CharLiteral(int Line, int CodePoint) : Expression(Line);

/// <summary><c>true</c> or <c>false</c> (L8).</summary>
public sealed record BoolLiteral(int Line, bool Value) : Expression(Line);

/// <summary><c>null</c> (N1).</summary>
public sealed record NullLiteral(int Line) : Expression(Line);

/// <summary>A name: a variable, a function, a type used as a value (D8) or as a conversion (T10).</summary>
public sealed record NameExpression(int Line, string Name) : Expression(Line);

/// <summary><c>this</c>: the instance inside a class body (K7, as in C#). The <c>: this(...)</c> of a further constructor (K14) is no expression; its arguments are <see cref="ConstructorDeclaration.ThisArguments"/>.</summary>
public sealed record ThisExpression(int Line) : Expression(Line);

/// <summary><c>a.B</c>, or <c>a?.B</c> when <paramref name="Conditional"/> (N5). The line is the line of the dot.</summary>
public sealed record MemberAccess(int Line, Expression Target, string Member, bool Conditional) : Expression(Line);

/// <summary><c>List&lt;T&gt;.FromRaw</c>: a member of a type with type arguments, which R15 writes before a call. The line is the line of the dot.</summary>
public sealed record TypeMemberAccess(int Line, TypeSyntax Type, string Member) : Expression(Line);

/// <summary>
/// An argument of a call: by position or by name (D11), with the word in front of it: <c>mut</c> for a <c>mut</c> parameter (M7), <c>copy</c>
/// for a deep copy and <c>move</c> for a value whose sender's paths end (U12), or none.
/// </summary>
public sealed record Argument(int Line, string? Name, ArgumentWord Word, Expression Value)
{
    /// <summary>M7: whether <c>mut</c> stands in front of the argument.</summary>
    public bool Mut => Word == ArgumentWord.Mut;
}

/// <summary>The word in front of an argument (<see cref="Argument"/>): none, <c>mut</c> (M7), <c>copy</c> or <c>move</c> (U12).</summary>
public enum ArgumentWord
{
    None,
    Mut,
    Copy,
    Move,
}

/// <summary>
/// A call, a construction (D2) or a conversion (T10); type arguments where the call writes them (T19). <paramref name="Within"/> is the
/// bound of the call clause <c>x.M() within d</c> (U39, record section 6), null where the call writes none. <paramref name="Vouch"/> is
/// the line of the word <c>vouch</c> before the call, <c>vouch c.Size()</c> (U58, record section 6), 0 where none stands: a word of the
/// call, as its clause is, and no node of its own.
/// </summary>
public sealed record CallExpression(int Line, Expression Callee, IReadOnlyList<TypeSyntax> TypeArguments, IReadOnlyList<Argument> Arguments, Expression? Within = null, int Vouch = 0) : Expression(Line)
{
    /// <summary>
    /// The bound of the call's clause, none or one, a part of the call that runs after its arguments, as it is written after them; a
    /// method, so that a walk of a node's properties meets the bound once, as <see cref="Within"/>.
    /// </summary>
    public IReadOnlyList<Expression> Clause() => Within is null ? [] : [Within];
}

/// <summary><c>[1, 2, 3]</c> and <c>[]</c>: a list written by its items (M11); the line is the opening bracket's.</summary>
public sealed record ListLiteral(int Line, IReadOnlyList<Expression> Items) : Expression(Line);

/// <summary><c>list[i]</c> or <c>map[key]</c> (M9), and <c>list?[i]</c> (N5); the line is the bracket's.</summary>
public sealed record IndexExpression(int Line, Expression Target, Expression Index, bool Conditional = false) : Expression(Line);

/// <summary><c>-x</c> and <c>!x</c> (T18), <c>~x</c> (T22), and of a raw pointer the read <c>*p</c> and the address <c>&amp;x</c> (R10).</summary>
public sealed record UnaryExpression(int Line, TokenKind Operator, Expression Operand) : Expression(Line);

/// <summary>A binary operator of T18, T22 or T12, or N4's <c>??</c>; the line is the operator's (E1).</summary>
public sealed record BinaryExpression(int Line, TokenKind Operator, Expression Left, Expression Right) : Expression(Line);

/// <summary>T40: C#'s conditional, <c>c ? a : b</c>, <c>a</c> where the condition holds and <c>b</c> where it does not; the line is the <c>?</c>'s (E1).</summary>
public sealed record ConditionalExpression(int Line, Expression Condition, Expression Then, Expression Else) : Expression(Line);

/// <summary><c>a..b</c> or <c>a..&lt;b</c> (C8); the line is the operator's.</summary>
public sealed record RangeExpression(int Line, Expression Start, Expression End, bool Inclusive) : Expression(Line);

/// <summary>A lambda (F7): parameters with or without types, and an expression or a block as its body.</summary>
public sealed record LambdaExpression(int Line, IReadOnlyList<Parameter> Parameters, Expression? ExpressionBody, Block? BlockBody) : Expression(Line);

/// <summary><c>match</c> used as an expression (C9).</summary>
public sealed record MatchExpression(int Line, Expression Subject, IReadOnlyList<MatchArm> Arms) : Expression(Line)
{
    /// <summary>
    /// Issue 709: whether the body of an arm is an expression, one that is a <c>match</c> which gives no value, at any depth, left out. A
    /// <c>match</c> that opens an arm of a postfix <c>else</c> is the arm's value where one is; where no arm's body is one, each a statement, a
    /// block or such a <c>match</c>, it stays the statement a build of <c>main</c> read it as, so that a program that built before builds as it
    /// did. It says nothing of whether the arms leave.
    /// </summary>
    public bool GivesValue => Arms.Any(a => a.Body is ExpressionStatement { Expression: not MatchExpression { GivesValue: false } });
}

public sealed record FieldAssignment(int Line, string Field, Expression Value);

/// <summary><c>value with { Field = expression }</c> (D5).</summary>
public sealed record WithExpression(int Line, Expression Target, IReadOnlyList<FieldAssignment> Assignments) : Expression(Line);

/// <summary>The postfix <c>else</c> of a call (O5).</summary>
public sealed record ElseExpression(int Line, Expression Call, IReadOnlyList<MatchArm> Arms) : Expression(Line);

/// <summary>An expression in parentheses, which is an expression like any other (C1).</summary>
public sealed record ParenthesizedExpression(int Line, Expression Inner) : Expression(Line);

/// <summary>
/// <c>spawn Counter(1)</c> (U2): an actor made by its name and the arguments of its constructor, which <paramref name="Call"/> holds.
/// <paramref name="Policy"/> is the policy written after the call, <c>on crash stop</c> or the block <c>on crash (c) { ... }</c> (U25,
/// U28), null without one.
/// </summary>
public sealed record SpawnExpression(int Line, CallExpression Call, CrashPolicy? Policy = null) : Expression(Line);

/// <summary>
/// <c>attempt { ... }</c> (<see cref="Word"/>), the block that runs a piece of code with its crash kept to it (section 6, U46).
/// </summary>
public sealed record AttemptExpression(int Line, string Word, Block Body) : Expression(Line);

/// <summary>
/// <c>loop { ... }</c>, the block that repeats until a <c>break</c> leaves it, whose <c>break</c> may give it a value (C11), as Rust's
/// <c>loop</c>; it stands as a statement and where a value does.
/// </summary>
public sealed record LoopExpression(int Line, Block Body) : Expression(Line)
{
    /// <summary>The label written before it on its line, <c>outer: loop { }</c>, which a <c>break</c> or a <c>continue</c> names (C12); null without one.</summary>
    public string? Label { get; init; }
}

/// <summary>
/// J16: <c>cached users[id] { LoadUser(id) }</c>, the entry of the key <paramref name="Key"/> in the cache <paramref name="Name"/>, the
/// block <paramref name="Body"/> run to fill it where the cache holds none, whose last statement gives the value (record section 9).
/// </summary>
public sealed record CachedExpression(int Line, string Name, Expression Key, Block Body) : Expression(Line);

/// <summary>
/// J11: a use of a keyword where an expression stands, <paramref name="Expansion"/> the block its template fills (J4), whose last
/// statement is an expression, the use's value (record section 9, Q4, Q11 (a)); an empty block where the use's error was reported (E1).
/// </summary>
public sealed record KeywordExpression(int Line, Block Expansion) : Expression(Line)
{
    /// <summary>
    /// J12: the word of a keyword with <c>into</c> whose use stands here as an expression, which adds to a list and has no value, so
    /// that the checker reports its <c>keyword-entry</c> beside the declaration's <c>keyword-place</c> (record section 9, the owner,
    /// 2026-12-02, issue 39, comment 7348389166, "Both, each at its line"); null for every other use. Its expansion is empty.
    /// </summary>
    public string? Entry { get; init; }
}

/// <summary>
/// The words of a policy after <c>on crash</c> (section 6, U25, U26, U28): <paramref name="Word"/> is <c>restart</c>, <c>stop</c> or
/// <c>escalate</c>, or <c>block</c> for the block that decides, <c>on crash (c) { ... }</c>, which <paramref name="Block"/> holds as a
/// lambda of its one parameter, the crash, whose body decides; after <c>restart</c>, <paramref name="After"/> is the literal after
/// <c>after</c>, the first pause, and <paramref name="Max"/> and <paramref name="Within"/> the literals of <c>max N in &lt;duration&gt;</c>,
/// the limit, each null where it is not written.
/// </summary>
public sealed record CrashPolicy(int Line, string Word, Expression? After = null, Expression? Max = null, Expression? Within = null, LambdaExpression? Block = null);

// ---- match -------------------------------------------------------------------------------------

public abstract record Pattern(int Line) : Node(Line);

/// <summary>An arm that names a case type, optionally binding the value as that type (C4): <c>Circle c</c>, <c>NotFound</c>, <c>int n</c>.</summary>
public sealed record TypePattern(int Line, TypeSyntax Type, string? Binding) : Pattern(Line);

/// <summary>An arm that names a value (C9, D12): a literal, or a value such as <c>Plan.Free</c>.</summary>
public sealed record ValuePattern(int Line, Expression Value) : Pattern(Line);

/// <summary>The <c>else</c> arm, which matches whatever no arm before it matched (C9), optionally binding it as the cases no arm before it
/// took: <c>else v</c> (issue 706).</summary>
public sealed record ElsePattern(int Line, string? Binding = null) : Pattern(Line);

/// <summary>One arm. Its body is a statement: an expression, a block, <c>break</c>, <c>return</c> or <c>throw</c>.</summary>
public sealed record MatchArm(int Line, Pattern Pattern, Statement Body);

// ---- statements --------------------------------------------------------------------------------

public abstract record Statement(int Line) : Node(Line);

/// <summary>Statements between braces. <paramref name="EndLine"/> is the line of the closing brace.</summary>
public sealed record Block(int Line, IReadOnlyList<Statement> Statements, int EndLine) : Statement(Line)
{
    /// <summary>J4, J7: the word of the keyword whose use this block fills, whose template's free names the checker reads; null for any other block.</summary>
    public string? Expands { get; init; }

    /// <summary>
    /// J7: each name the use gives a name slot that its template reads and does not declare, to that slot's name, which the checker names
    /// where the use's name names nothing (record section 9, the owner, 2026-12-03, issue 713, comment 7384769342, Q11); null for any
    /// other block.
    /// </summary>
    public IReadOnlyDictionary<string, string>? Reads { get; init; }

    /// <summary>
    /// J17: the names a use at the top level of a file declares there, the names it gives the name slots its template declares at its own
    /// outermost level, which every function and actor of the file reads (record section 9, the owner, 2026-12-03, issue 713, comment
    /// 7383735208, Q9); null for any other block.
    /// </summary>
    public IReadOnlyList<string>? Declares { get; init; }

    /// <summary>
    /// J7: each name the use gives a name slot that its template declares, to that slot's name, which the checker holds to name nothing
    /// where the use stands (record section 9, the owner, 2026-12-04, issue 713, comment 7406714338, Q52); null for any other block.
    /// </summary>
    public IReadOnlyDictionary<string, string>? Gives { get; init; }

    /// <summary>J7: for a block that a use of a keyword fills, how many templates deep its template's statements stand (<see cref="AssignOrDeclare.Depth"/>).</summary>
    public int Depth { get; init; }

    /// <summary>J12: the empty block that stands where a use added an entry to its keyword's list, which is no code that runs there (F5); false for any other block.</summary>
    public bool Entry { get; init; }

    /// <summary>Z1: the block <c>parallel { ... }</c>, whose statements run at once and which is no scope, the names its statements declare standing after it (Z2); false for any other block.</summary>
    public bool Parallel { get; init; }

    /// <summary>
    /// J14: a block that a use writes in code read from its own text, the file's own or a keyword's template read where it is declared,
    /// outside every expansion, placed where its slot stands in the use's expansion, so that a message its code sends inside a use of
    /// <c>retry</c> is that code's, the use's or the declaration's, and one an expanded template's own code sends is that template's
    /// declaration's (record section 9, the owner, 2026-12-03, issue 39, comment 7372015498, QB2); false for any other block.
    /// </summary>
    public bool Written { get; init; }

    /// <summary>
    /// J5: the fresh names the type slots of the keyword take in the block a use fills, <c>K_3</c> for <c>&lt;type K&gt;</c>, each the type the
    /// checker infers there from the expression slots whose types name it (record section 9, issue 713, Q9 (a)); empty for any other block.
    /// A diagnostic names such a name as the template wrote it, <c>K</c>, as it does every fresh name (the parser's <c>HandTaken</c>, J7).
    /// </summary>
    public IReadOnlyList<string> TypeSlots { get; init; } = [];

    /// <summary>
    /// J7: a block a use gives its keyword, placed where its block slot stands in the expansion, which is code around the use and not the
    /// template's own, so that it reads a slot of a part left out of the template around the use as that template does (record section 9,
    /// the owner, 2026-12-04, issue 713, comment 7406714338, Q29); false for any other block.
    /// </summary>
    public bool Given { get; init; }
}

/// <summary>
/// A declaration with <c>mut</c> or a written type (V2, V3, V4, V9): <c>mut x = 1</c>, <c>int x = 1</c>, <c>mut int x = 1</c>. Every
/// modifier written in front of it stays on the node: which of them a variable may carry is the checker's to say. <paramref name="Value"/>
/// is null on a <c>static mut</c> written without one, which R13 makes <c>static-state</c>.
/// </summary>
public sealed record VariableDeclaration(int Line, Modifiers Modifiers, TypeSyntax? Type, string Name, Expression? Value) : Statement(Line)
{
    public bool Mut => (Modifiers & Modifiers.Mut) != 0;

    /// <summary>
    /// J12: the list a keyword's <c>into</c> names, declared at the top level with its type and no value, <c>List&lt;Route&gt; routes</c>;
    /// the parser gives it a <see cref="ListLiteral"/> of the entries its uses add, each a <see cref="KeywordExpression"/>, in the order of
    /// the uses, which the checker holds to values the build computes.
    /// </summary>
    public bool Filled { get; init; }

    /// <summary>J5: the variable the parser binds an expression slot of a keyword's use to, which no use reports as <c>unused-variable</c>.</summary>
    public bool Slot { get; init; }
}

/// <summary><c>name = expression</c>: a declaration or an assignment, which V8 decides by the names in scope.</summary>
public sealed record AssignOrDeclare(int Line, string Name, Expression Value) : Statement(Line)
{
    /// <summary>
    /// J7: how many templates deep the statement was written: 0 in the file's own text, and in a template's text one more than the use
    /// that fills it, so that a template's declaration of its name slot is told from an assignment in a block the use gives
    /// (<see cref="Block.Depth"/>).
    /// </summary>
    public int Depth { get; init; }
}

/// <summary>An assignment into a path or an index (M4, M9): <c>a.B = v</c>, <c>xs[i] = v</c>.</summary>
public sealed record Assignment(int Line, Expression Target, Expression Value) : Statement(Line);

/// <summary>An expression, a call as a rule, as a statement (F5: statements at the top level, F3: in a body).</summary>
public sealed record ExpressionStatement(int Line, Expression Expression) : Statement(Line);

/// <summary><c>if</c> with its block and, after the block's brace, <c>else</c> or <c>else if</c> (C1, C2). <paramref name="Else"/> is a <see cref="Block"/> or an <see cref="IfStatement"/>.</summary>
public sealed record IfStatement(int Line, Expression Condition, Block Then, Statement? Else) : Statement(Line);

/// <summary><c>while condition { }</c> (C5).</summary>
public sealed record WhileStatement(int Line, Expression Condition, Block Body) : Statement(Line)
{
    /// <summary>The label written before it on its line, <c>outer: while ... { }</c> (C12); null without one.</summary>
    public string? Label { get; init; }
}

/// <summary>
/// <c>for name in collection { }</c> (C6, C8), and <c>for key, value in map { }</c>, whose second name is <paramref name="Second"/> (C6);
/// <paramref name="Arms"/> are those of an <c>else</c> after the block, which handles the cases its collection fails with (S16), null without one,
/// and <paramref name="ElseLine"/> is the line of that <c>else</c> keyword, 0 without one.
/// </summary>
public sealed record ForInStatement(int Line, string Variable, int VariableLine, Expression Collection, Block Body, LoopName? Second = null, IReadOnlyList<MatchArm>? Arms = null, int ElseLine = 0) : Statement(Line)
{
    /// <summary>The label written before it on its line, <c>outer: for ... in ... { }</c> (C12); null without one.</summary>
    public string? Label { get; init; }
}

/// <summary>The second name of <c>for key, value in map { }</c>, which takes an entry's value (C6).</summary>
public sealed record LoopName(int Line, string Name) : Node(Line);

/// <summary><c>match value { }</c> as a statement (C4, C9).</summary>
public sealed record MatchStatement(int Line, Expression Subject, IReadOnlyList<MatchArm> Arms) : Statement(Line);

/// <summary><c>break</c> (C7), or <c>break v</c>, which gives the <c>loop</c> it leaves the value <see cref="Value"/> (C11).</summary>
public sealed record BreakStatement(int Line) : Statement(Line)
{
    /// <summary>The value of <c>break v</c>, written on the line of <c>break</c>; null for a <c>break</c> alone.</summary>
    public Expression? Value { get; init; }

    /// <summary>The label of <c>break outer</c>, the loop around it that carries it, which it leaves (C12); null for the innermost loop.</summary>
    public string? Label { get; init; }
}

/// <summary><c>continue</c> (C7), or <c>continue outer</c>, which goes on with the loop around it that carries <see cref="Label"/> (C12).</summary>
public sealed record ContinueStatement(int Line) : Statement(Line)
{
    /// <summary>The label of <c>continue outer</c>; null for the innermost loop.</summary>
    public string? Label { get; init; }
}

/// <summary><c>return</c> with or without a value (F3).</summary>
public sealed record ReturnStatement(int Line, Expression? Value) : Statement(Line);

/// <summary><c>throw</c> with a value, or bare in an arm of <c>else</c> (O7).</summary>
public sealed record ThrowStatement(int Line, Expression? Value) : Statement(Line);

/// <summary>A <c>raw</c> block (R7).</summary>
public sealed record RawBlock(int Line, Block Body) : Statement(Line);

/// <summary><c>use folder</c> (F10).</summary>
public sealed record UseStatement(int Line, string Target) : Statement(Line);

/// <summary><c>send c.Add(1)</c> (U6): a call of an actor's method that does not wait, which <paramref name="Call"/> holds.</summary>
public sealed record SendStatement(int Line, CallExpression Call) : Statement(Line);

/// <summary>
/// <c>within 2s { ... }</c> (U38): one deadline, <paramref name="Bound"/> from the block's entry, for every call that waits, made in the
/// block or in the functions it calls, a <c>send</c> carrying its chain's deadline.
/// </summary>
public sealed record WithinStatement(int Line, Expression Bound, Block Body) : Statement(Line);

/// <summary>
/// <c>restart</c>, <c>stop</c> or <c>escalate</c> as a statement of the block <c>on crash (c) { ... }</c> (U29): the decision the block
/// gives, <paramref name="Word"/>, which ends its path as <c>return</c> ends a function's.
/// </summary>
public sealed record DecisionStatement(int Line, string Word) : Statement(Line);

/// <summary>
/// An <c>asm</c> statement (R11): its templates, each a string literal whose <c>{name}</c> names an operand and is no
/// interpolation (L6), then its operands.
/// </summary>
public sealed record AsmStatement(int Line, IReadOnlyList<AsmTemplate> Templates, IReadOnlyList<AsmOperand> Operands) : Statement(Line);

/// <summary>
/// <c>const assert(condition, text)</c> (T37): a condition known while the program compiles, checked then, in each copy of a generic
/// function; where it is false, the build stops with the text.
/// </summary>
public sealed record ConstAssertStatement(int Line, Expression Condition, StringLiteral Text) : Statement(Line);

/// <summary>
/// <c>test "name" { ... }</c> (Y1, record section 11): a test of the program, which <c>kurz test</c> runs and no other command runs (Y2,
/// Y7). <paramref name="Name"/> is the value of its plain string literal and <paramref name="Written"/> that literal as written, its quotes
/// included, which the command prints (Y3). <paramref name="Cluster"/> marks section 13's <c>test cluster N seed S { ... }</c>, whose words
/// and body the parser passes over, so that it has no name and an empty body, and which the checker says <c>not supported</c> to (Y8).
/// <paramref name="Bound"/> is the test's own bound of time, <c>test "x" within 10min { ... }</c>, null where it writes none (Y16).
/// <paramref name="Tags"/> are the names after its word <c>tags</c>, in the order written, none where it writes none, and
/// <paramref name="Skip"/> the value of the string literal after its word <c>skip</c>, its reason, null where it writes none (Y18, Y27).
/// </summary>
public sealed record TestDeclaration(int Line, string? Name, string? Written, Block Body, bool Cluster = false, Expression? Bound = null, IReadOnlyList<string>? Tags = null,
    string? Skip = null) : Statement(Line);

/// <summary>
/// <c>check condition</c> (Y6): a <c>bool</c> that crashes the actor that runs it with the run-time error <c>check-failed</c> where it is
/// false. <paramref name="Text"/> is the condition as written, from its first token to its last, each run of spaces, line breaks and comments
/// between two tokens one space. Named neither <c>CheckStatement</c> nor <c>CheckCondition</c>, the names of two methods of the checker, which
/// a type pattern inside that class would bind to.
/// </summary>
public sealed record AssertionStatement(int Line, Expression Condition, string Text) : Statement(Line);

/// <summary><c>mock X with Y</c> (Y9, record section 11): read, and said <c>not supported</c> to by the checker, while what it accepts is open.</summary>
public sealed record MockStatement(int Line, TypeSyntax Target, TypeSyntax Replacement) : Statement(Line);

/// <summary>
/// <c>advance d</c> (Y10, record section 11): read, its duration read as any expression is, and said <c>not supported</c> to by the checker,
/// while where it stands is open.
/// </summary>
public sealed record AdvanceStatement(int Line, Expression Duration) : Statement(Line);

/// <summary>
/// J16: <c>cache users&lt;int, User&gt; for 5min idle 1min max 5000</c> at a file's top level, the cache <paramref name="Name"/> with keys
/// of <paramref name="Key"/> and values of <paramref name="Value"/>, its time to live <paramref name="Life"/>, its idle time
/// <paramref name="Idle"/> and its bound <paramref name="Max"/>, each of the last two null where the declaration writes none (record
/// section 9).
/// </summary>
public sealed record CacheDeclaration(int Line, string Name, TypeSyntax Key, TypeSyntax Value, Expression Life, Expression? Idle, Expression? Max) : Statement(Line);

/// <summary>
/// A template of an <c>asm</c>, its text with the escapes of a string literal read and its braces as written; for a <c>"""</c> block (L13),
/// <paramref name="LineStarts"/> holds the offset in the text at which each line of the block starts, the first on the line after
/// <paramref name="Line"/>, which is the opening quotes'.
/// </summary>
public sealed record AsmTemplate(int Line, string Text, IReadOnlyList<int>? LineStarts = null)
{
    /// <summary>The line of the program that holds the character of the text at <paramref name="offset"/>.</summary>
    public int LineAt(int offset) => LineStarts is null ? Line : Line + LineStarts.Count(start => start <= offset);
}

/// <summary>
/// An operand of an <c>asm</c> as Rust writes one (R11): an optional <c>name =</c>, a word, then the list in parentheses of
/// <c>in(reg)</c>, <c>out("eax")</c>, <c>clobber_abi("C")</c> or <c>options(nomem, nostack)</c>, then the value, with the place
/// after <c>=&gt;</c> where it is split (<c>inout(reg) x =&gt; y</c>); <c>const</c> and <c>sym</c> take the value alone, and
/// <c>label</c> takes a block. A discarded output, Rust's <c>_</c>, is the name <c>_</c>. Which words, register classes and shapes
/// are Rust's is the checker's (<c>asm-operand</c>).
/// </summary>
public sealed record AsmOperand(int Line, string? Name, string Word, IReadOnlyList<AsmArgument>? Arguments, Expression? Value, Expression? Output, Block? Body);

/// <summary>A word or a string in the parentheses of an operand: a register class, a register (<paramref name="Quoted"/>), an ABI or an option.</summary>
public sealed record AsmArgument(int Line, string Text, bool Quoted);

/// <summary>
/// A block of the functions of a C library (R16): <c>extern "C" { long write(int fd, byte* buf, long n) }</c>, with the library
/// after <c>in</c> where one is named, <c>extern "C" in "dbghelp" { ... }</c>.
/// </summary>
public sealed record ExternBlock(int Line, string? Library, IReadOnlyList<ExternFunction> Functions) : Statement(Line);

/// <summary>A function a block of R16 declares, with no body; <paramref name="Variadic"/> where its last parameter is <c>...</c>.</summary>
public sealed record ExternFunction(int Line, Modifiers Modifiers, TypeSyntax ReturnType, string Name, IReadOnlyList<Parameter> Parameters, bool Variadic);

// ---- declarations ------------------------------------------------------------------------------

/// <summary>The modifiers a declaration can carry, as flags: K7's <c>pub</c>, <c>prot</c>, <c>static</c>, <c>virtual</c> and <c>override</c>, F9's <c>pub</c>, V2's and M6's <c>mut</c>, R12's <c>naked</c>, R13's <c>thread</c>, K21's <c>closed</c>, and <c>extern "C"</c>, the C calling convention of a function (R16) and the C layout of a data type (R17).</summary>
[Flags]
public enum Modifiers
{
    None = 0,
    Pub = 1,
    Prot = 2,
    Static = 4,
    Mut = 8,
    Virtual = 16,
    Override = 32,
    Naked = 64,
    Thread = 128,
    Extern = 256,
    Internal = 512, // F9: visible to the files of the folder that declares it
    Closed = 1024, // K21: a class, a `data` type or an interface whose direct descendants a `match` lists in full
}

/// <summary>
/// A parameter of a function, a lambda or a primary constructor: <c>mut</c> (M7), a type (absent on an untyped lambda parameter), a name
/// and a default (D11); <paramref name="Move"/> where <c>move</c> stands before its type, or before the name of an untyped lambda
/// parameter, a parameter the function may send (U12; section 6, a parameter written <c>move</c>).
/// </summary>
public sealed record Parameter(int Line, bool Mut, TypeSyntax? Type, string Name, Expression? Default, bool Move = false);

/// <summary>
/// A type parameter with its limits (T19): <c>T</c>, <c>T: Shape</c>, <c>T: Shape &amp; Named</c>; or one that holds a constant of a
/// type, with its default (T35): <c>const JsonKeys K</c>, <c>const Mode M = Mode.Plain</c>.
/// </summary>
public sealed record TypeParameter(int Line, string Name, IReadOnlyList<TypeSyntax> Limits, TypeSyntax? Constant = null, Expression? Default = null);

/// <summary>
/// A function or a method (F1 to F4, K7). Both bodies are null for the signature of an interface method. <paramref name="Property"/>
/// marks a read-only property of a type body, <c>pub int Count => names.Count</c> (K7): a method without parameters, read without a call.
/// <paramref name="Within"/> is the literal of the declaration clause <c>pub T M(...) within d</c> (U39; U41, assumed: T13 of comment
/// 6967625156, the literal alone), a number literal, its sign included, whose type the checker holds to <c>duration</c> as U40 reads a
/// bound (U41; assumed: a reading of the build, any number literal and its sign), null where the declaration writes none.
/// <paramref name="Contracts"/> are its clauses <c>requires</c> and <c>ensures</c> in the order written (I1), null where it writes none.
/// </summary>
public sealed record FunctionDeclaration(
    int Line,
    Modifiers Modifiers,
    TypeSyntax ReturnType,
    string Name,
    IReadOnlyList<TypeParameter> TypeParameters,
    IReadOnlyList<Parameter> Parameters,
    Expression? ExpressionBody,
    Block? BlockBody,
    bool Property = false,
    Expression? Within = null,
    IReadOnlyList<ContractClause>? Contracts = null) : Statement(Line);

/// <summary>
/// A contract after a function's parameters (I1, record section 13): <c>requires condition</c> or <c>ensures condition</c>, its condition
/// and its text as written held as a <c>check</c>'s are (<see cref="AssertionStatement"/>, Y6), at the line of its word.
/// </summary>
public sealed record ContractClause(int Line, bool Ensures, AssertionStatement Check)
{
    /// <summary>The word that opens the clause, which the text of <c>contract-failed</c> names (I2).</summary>
    public string Word => Ensures ? "ensures" : "requires";
}

/// <summary>A field written in a type body (K7): <c>mut int count = 0</c>, <c>pub static int Step = 2</c>, <c>int x</c>, or <c>mut count = 0</c> without a written type, the reading on K7 with V2 (K7 shows a field as <c>Type name</c>; V2 declares a variable without one, and the record's actor bodies write the form).</summary>
public sealed record FieldDeclaration(int Line, Modifiers Modifiers, TypeSyntax? Type, string Name, Expression? Value) : Statement(Line);

/// <summary>
/// A further constructor (K14): <c>pub Counter() : this(0) { }</c>, or one that passes the arguments of its base,
/// <c>pub Dog(string n) : base(n) { }</c>; at most one of the two lists is set. <paramref name="Contracts"/> are the clauses
/// before its body (I4), null where none stands.
/// </summary>
public sealed record ConstructorDeclaration(int Line, Modifiers Modifiers, string Name, IReadOnlyList<Parameter> Parameters, IReadOnlyList<Argument>? ThisArguments, IReadOnlyList<Argument>? BaseArguments, Block Body, IReadOnlyList<ContractClause>? Contracts = null) : Statement(Line);

public enum TypeDeclarationKind
{
    Data,
    Class,
    Interface,
    Enum,
    Flags,
    Actor, // U1: a class's body behind `actor`
    Union, // D22: `union Pet(Cat, Dog, Bird)`, a named union of existing types
    ImplBlock, // section 4: `impl Shape for Circle { ... }`, the block that declares that a type meets an interface, with its methods
}

/// <summary>
/// A word that starts a clause after an actor's name (section 6): <c>per</c>, <c>yield</c>, <c>inbox</c>, <c>stack</c> or <c>on crash</c>,
/// with its line. The parser keeps the word and passes over what follows it, which the checker says <c>not supported</c> to, but for
/// <c>stack</c>, whose <paramref name="Size"/> is the literal of bytes after it (U1), for an <c>on crash</c>, whose words of a
/// policy or block, the type's default, <paramref name="Policy"/> holds (U27, U28), and for <c>per</c>, whose words before the clause
/// after it or the body <paramref name="Words"/> holds, <c>node</c> alone for <c>per node</c> (U51).
/// </summary>
public sealed record ActorClause(int Line, string Word, UnitLiteral? Size = null, CrashPolicy? Policy = null, IReadOnlyList<string>? Words = null);

/// <summary>A base class or an interface after the colon (K6, K10), with the arguments of the explicit form.</summary>
public sealed record BaseSpecifier(int Line, TypeSyntax Type, IReadOnlyList<Argument>? Arguments);

/// <summary>A value of an <c>enum</c> or a name of a <c>flags</c> type, with its number where written (D18, D19).</summary>
public sealed record EnumMember(int Line, string Name, Expression? Number);

/// <summary>
/// <c>data</c>, <c>class</c>, <c>interface</c>, <c>enum</c>, <c>flags</c>, <c>actor</c> or <c>union</c>. The primary constructor is
/// null when none is written (a class without one, D8's bare <c>data</c> name). Members are the
/// fields, methods and constructors of the body, null where no body is written and an empty list
/// for <c>{ }</c>; values are the members of an enum or flags type. The modifiers written in
/// front of the declaration stay on it for the checker to judge. <paramref name="Clauses"/> are the
/// clauses an actor writes after its name and before its body (U1), null for every other kind.
/// <paramref name="Cases"/> are the types a named union lists in its parentheses (D22), null for every other kind.
/// An <c>impl</c> block (section 4) has no name of its own: its one base is the interface it names, <paramref name="Target"/> the
/// type after <c>for</c>, null for every other kind, and its members the methods of the block.
/// </summary>
public sealed record TypeDeclaration(
    int Line,
    Modifiers Modifiers,
    TypeDeclarationKind Kind,
    string Name,
    IReadOnlyList<TypeParameter> TypeParameters,
    IReadOnlyList<Parameter>? PrimaryConstructor,
    IReadOnlyList<BaseSpecifier> Bases,
    IReadOnlyList<string> EqualBy,
    IReadOnlyList<Statement>? Members,
    IReadOnlyList<EnumMember> Values,
    IReadOnlyList<ActorClause>? Clauses = null,
    IReadOnlyList<TypeSyntax>? Cases = null,
    TypeSyntax? Target = null) : Statement(Line);

/// <summary>A part of a keyword's pattern (J2): a fixed word, a slot, or an optional part.</summary>
public abstract record KeywordElement(int Line);

/// <summary>A fixed word of a pattern (J2), which a use writes as it stands.</summary>
public sealed record KeywordWord(int Line, string Word) : KeywordElement(Line);

/// <summary>
/// A quoted token of a pattern, <c>"["</c> (J2): a string that holds one token of the language other than a word, which a use writes bare
/// (record section 9, the owner, 2026-12-03, issue 713, comment 7384769342, Q10); a quoted word is a <see cref="KeywordWord"/>.
/// </summary>
public sealed record KeywordToken(int Line, TokenKind Kind, string Text) : KeywordElement(Line);

/// <summary>What a slot of a pattern takes (J2).</summary>
public enum KeywordSlotKind
{
    /// <summary><c>&lt;int times&gt;</c>: an expression of the type, evaluated once at the use (J5).</summary>
    Expression,

    /// <summary><c>&lt;block body&gt;</c>: a block whose jumps act on the function and the loop around the use (J6).</summary>
    Block,

    /// <summary><c>&lt;detached block job&gt;</c>: a block the template runs apart, where no jump leaves it (J6).</summary>
    DetachedBlock,

    /// <summary><c>&lt;name attempt&gt;</c>: a name the use gives to a variable of the template (J7).</summary>
    Name,

    /// <summary><c>&lt;type K&gt;</c>: a type the use writes nowhere, which the expression slots whose types name it give at each use (J2, J5).</summary>
    Type,
}

/// <summary>A slot of a pattern (J2); <paramref name="Type"/> is the type of an expression slot, and null for the other kinds.</summary>
public sealed record KeywordSlot(int Line, KeywordSlotKind Kind, TypeSyntax? Type, string Name) : KeywordElement(Line);

/// <summary>An optional part of a pattern, <c>[as &lt;name attempt&gt;]</c>, whose first element is a fixed word (J2).</summary>
public sealed record KeywordOptional(int Line, IReadOnlyList<KeywordElement> Elements) : KeywordElement(Line);

/// <summary>
/// <c>keyword repeat &lt;int times&gt; &lt;block body&gt; { ... }</c> (J1, record section 9): the keyword's word, its pattern and its template,
/// which the parser fills at each use (J4). The declaration stands in <see cref="ProgramSyntax.Keywords"/> and in no list of statements.
/// </summary>
public sealed record KeywordDeclaration(int Line, string Word, IReadOnlyList<KeywordElement> Pattern, Block Template) : Statement(Line)
{
    /// <summary>J7: each name the template reads and does not declare, at the line where the template first writes it.</summary>
    public IReadOnlyDictionary<string, int> Free { get; init; } = new Dictionary<string, int>();

    /// <summary>
    /// J7: the name slots the template reads and does not declare, each reading what the use's name names where the use stands (record
    /// section 9, the owner, 2026-12-03, issue 713, comment 7384769342, Q11).
    /// </summary>
    public IReadOnlySet<string> Reads { get; init; } = new HashSet<string>();

    /// <summary>J12: whether the keyword names a list after its pattern, <c>into routes</c>, so that its template's value is each use's entry.</summary>
    public bool Fills { get; init; }

    /// <summary>
    /// J2: the template read with each set of its parts left out, the parts a group names or that hold an expression slot, the parts that set
    /// leaves out named as an error names them, for each set
    /// whose read found no error; the checker reads each as it reads the template (record section 9, Q-G3 (a)), binding no expression slot
    /// of a part the set leaves out, <c>Unbound</c> (the owner, 2026-12-03, issue 713, comment 7385487426, Q12, "At the declaration").
    /// </summary>
    public IReadOnlyList<(string LeftOut, IReadOnlySet<string> Unbound, Block Template)> Omissions { get; init; } = [];

    /// <summary>E1: an error of the declaration was reported, so that the checker reads its template no further and a use stands as an empty block.</summary>
    public bool Broken { get; init; }
}

/// <summary>
/// One file, or the files of one folder in their order (F10): its statements and declarations in source order (F5), and the keywords it
/// declares (J1).
/// </summary>
public sealed record ProgramSyntax(IReadOnlyList<Statement> Statements)
{
    /// <summary>The text the program was parsed from, which names the file and the line of each of its lines; null for a tree no text gave.</summary>
    internal SourceText? Source { get; init; }

    public IReadOnlyList<KeywordDeclaration> Keywords { get; init; } = [];

    /// <summary>
    /// J14: the keywords of <c>std/</c>, which the file uses as its own and does not declare; empty for the file of <c>std/</c>. Their
    /// templates are no nodes of the file, so the property is internal, out of a walk over the file's public properties.
    /// </summary>
    internal IReadOnlyList<KeywordDeclaration> StdKeywords { get; init; } = [];

    /// <summary>J14: the file of <c>std/</c> itself, as the parser was told, never a file that declares a keyword of one of its words.</summary>
    internal bool Std { get; init; }

    /// <summary>E5: the file's <c>allow</c> marks, in the order of their lines; no node of the file, so out of a walk over its nodes.</summary>
    internal IReadOnlyList<AllowMark> Allows { get; init; } = [];
}

/// <summary>
/// E5: <c>allow md5-insecure print(x)</c> or <c>allow md5-insecure { ... }</c>, the mark that silences the lints of <paramref name="Ids"/>
/// raised at a line from <paramref name="Line"/>, the line of the word, to <paramref name="EndLine"/>, the last line of its statement or
/// the line of its block's closing brace; <paramref name="Block"/> says which form it is. The parser keeps a mark that shares no line
/// with code outside it, so that a line of the mark is a line of its statement or its block alone.
/// </summary>
public sealed record AllowMark(int Line, int EndLine, IReadOnlyList<string> Ids, bool Block);
