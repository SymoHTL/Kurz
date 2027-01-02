using Kurz.Compiler.Text;

namespace Kurz.Compiler.Syntax;

/// <summary>
/// The syntax tree. Every node carries the 1-based line a diagnostic about it names (E1): for a
/// binary operator the line of the operator, for an argument its own line, for a statement the
/// line it starts on.
/// </summary>
public abstract record Node(int Line)
{
    /// <summary>
    /// Y21: where <c>kurz test --mutate</c> changes the node, the offset in the text of its operator, its literal, its condition or its
    /// statement; <see cref="SourcePlace.None"/> for a node it does not change. A copy of the node, in a keyword's expansion or of a
    /// generic function, keeps it, so that one place of the source is one change.
    /// </summary>
    internal SourcePlace At { get; init; }

    /// <summary>
    /// Y26: the text of the node, whose runs <c>kurz test --coverage</c> counts: a statement, a declaration of a function or of a keyword outside
    /// <c>std/</c>, the body of a lambda that is an expression, a side of <c>c ? a : b</c>; <see cref="SourceSpan.None"/> for another node. A copy of the node keeps it, as
    /// <see cref="At"/>, so that one place of the source is one count.
    /// </summary>
    internal SourceSpan Span { get; set; }
}

/// <summary>The offsets of the first character of a text and of the one after its last, which take no part in the equality of the node that holds them.</summary>
internal readonly struct SourceSpan(int start, int end) : IEquatable<SourceSpan>
{
    private readonly int next = start + 1; // 0, the default, for no text

    public static SourceSpan None => default;

    /// <summary>The offset of the first character, -1 where there is none.</summary>
    public int Start => next - 1;

    public int End { get; } = end;

    public bool Equals(SourceSpan other) => true;

    public override bool Equals(object? obj) => obj is SourceSpan;

    public override int GetHashCode() => 0;
}

/// <summary>An offset in the source, which takes no part in the equality of the node that holds it: two nodes with one text on one line are equal.</summary>
internal readonly struct SourcePlace(int offset) : IEquatable<SourcePlace>
{
    private readonly int next = offset + 1; // 0, the default, for no place

    public static SourcePlace None => default;

    /// <summary>The offset, -1 where there is none.</summary>
    public int Offset => next - 1;

    public bool Equals(SourcePlace other) => true;

    public override bool Equals(object? obj) => obj is SourcePlace;

    public override int GetHashCode() => 0;
}

// ---- types -------------------------------------------------------------------------------------

public abstract record TypeSyntax(int Line) : Node(Line);

/// <summary>A type by name, a built-in one (L19) or a declared one, with its type arguments (T17): <c>int</c>, <c>List&lt;int&gt;</c>.</summary>
public sealed record NamedType(int Line, string Name, IReadOnlyList<TypeSyntax> TypeArguments) : TypeSyntax(Line);

/// <summary><c>T?</c> (N1).</summary>
public sealed record NullableType(int Line, TypeSyntax Inner) : TypeSyntax(Line);

/// <summary><c>A | B</c> (D9).</summary>
public sealed record UnionType(int Line, IReadOnlyList<TypeSyntax> Cases) : TypeSyntax(Line);

/// <summary>
/// O12: <c>Taken when (V.Fields.Count(f => f.Has&lt;UniqueAttribute&gt;()) > 0)</c>, a case of a function's result that stands only for the
/// type arguments its condition holds for, with the condition's text as written. It stands among the cases of a <see cref="UnionType"/>
/// after its first, in the result of a function or a method alone.
/// </summary>
public sealed record ConditionalCase(int Line, TypeSyntax Case, Expression Condition, string Text) : TypeSyntax(Line);

/// <summary>
/// <c>(int) => bool</c> (F11), with <c>move</c> before a parameter's type where <paramref name="Moves"/> says so, <c>(move Cart) => void</c> (U12); null where no parameter has it.
/// <paramref name="Pure"/> where <c>pure</c> stands in front, <c>pure (int) => bool</c> (F19).
/// </summary>
public sealed record FunctionType(int Line, IReadOnlyList<TypeSyntax> Parameters, TypeSyntax Result, IReadOnlyList<bool>? Moves = null, bool Pure = false) : TypeSyntax(Line);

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

public abstract record Expression(int Line) : Node(Line)
{
    private Expression? origin;

    /// <summary>
    /// The expression of the text this one comes from, itself where it is no copy: the compiler reads some code of a text more than
    /// once, a keyword's block that its template holds twice, a pass of a loop over <c>T.Fields</c> and a copy of a generic function that
    /// reads its type among it (J4, T33), and what a text gets once, a lint, is kept by this.
    /// </summary>
    internal Expression Origin => origin ?? this;

    /// <summary>Two expressions are equal by their text, whatever each was copied from.</summary>
    public virtual bool Equals(Expression? other) => base.Equals(other);

    public override int GetHashCode() => base.GetHashCode();

    /// <summary>Makes this copy of <paramref name="e"/> come from what <paramref name="e"/> comes from.</summary>
    internal void ComesFrom(Expression e) => origin = e.Origin;
}

/// <summary>An integer literal (L10, L11).</summary>
public sealed record IntegerLiteral(int Line, IntegerLiteralValue Value) : Expression(Line);

/// <summary>
/// T33: an expression with none inside it that the checker writes into its own copy of a body, a pass over the fields of a type, where no
/// text writes it: a copy of that copy takes it as it takes a literal (<see cref="SyntaxCopy"/>).
/// </summary>
internal abstract record PassExpression(int Line) : Expression(Line);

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

    /// <summary>S43: the line of the keyword whose template writes the literal, which stands on the line of a use (J4); 0 for any other.</summary>
    public int Home { get; init; }
}

/// <summary>A <c>char</c> literal (T21).</summary>
public sealed record CharLiteral(int Line, int CodePoint) : Expression(Line);

/// <summary><c>true</c> or <c>false</c> (L8).</summary>
public sealed record BoolLiteral(int Line, bool Value) : Expression(Line);

/// <summary><c>null</c> (N1).</summary>
public sealed record NullLiteral(int Line) : Expression(Line);

/// <summary>A name: a variable, a function, a type used as a value (D8) or as a conversion (T10).</summary>
public sealed record NameExpression(int Line, string Name) : Expression(Line)
{
    /// <summary>Q1: a variable of a query's loops read for the last time, whose value goes on with the count it holds; the parser marks one alone.</summary>
    public bool Last { get; init; }

    /// <summary>F10, K7: the type that the name means where a member of the type around it hides it, by the name that the whole program gives that type; null where that is <see cref="Name"/>.</summary>
    public string? AsType { get; init; }
}

/// <summary><c>this</c>: the instance inside a class body (K7, as in C#). The <c>: this(...)</c> of a further constructor (K14) is no expression; its arguments are <see cref="ConstructorDeclaration.ThisArguments"/>.</summary>
public sealed record ThisExpression(int Line) : Expression(Line);

/// <summary><c>a.B</c>, or <c>a?.B</c> when <paramref name="Conditional"/> (N5). The line is the line of the dot.</summary>
public sealed record MemberAccess(int Line, Expression Target, string Member, bool Conditional) : Expression(Line)
{
    /// <summary>
    /// K7: whether a method of a <c>data</c> type names the member alone: <c>M</c> of a value read as <c>this.M</c>, where the type has a <c>static</c> method of the
    /// name too, which such a call can pick and one written <c>this.M(...)</c> cannot (K19), and <c>M</c> of the type read as <c>T.M</c>, whose type parameters are those
    /// of the code around it (T19).
    /// </summary>
    public bool Alone { get; init; }

    /// <summary>D16, K7: the name that the source writes where the checker reads a member of the type around it, <c>Status</c> read as <c>this.Status</c>; null for one written with its <c>.</c>.</summary>
    public NameExpression? ByName { get; init; }

    /// <summary>Q10: a read that the checker wrote for a query over a table, of what the table's package keeps to its own folder.</summary>
    internal bool OfQuery { get; init; }
}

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
/// call, as its clause is, and no node of its own. <paramref name="Read"/> is true for <c>Environment.CurrentDirectory</c> (S36), a value that is
/// read without <c>()</c> and gives its cases as a call does, the one such name, so that all that holds for a call's cases holds for it.
/// </summary>
public sealed record CallExpression(int Line, Expression Callee, IReadOnlyList<TypeSyntax> TypeArguments, IReadOnlyList<Argument> Arguments, Expression? Within = null, int Vouch = 0, bool Read = false) : Expression(Line)
{
    /// <summary>
    /// Q10: a call that the checker wrote to run the code of a query over a table, on the state of the block around it or in an actor of the store. Code that has to
    /// be <c>pure</c> (F19) may hold it: it counts as a change of the table alone.
    /// </summary>
    internal bool OfQuery { get; init; }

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
public sealed record BinaryExpression(int Line, TokenKind Operator, Expression Left, Expression Right) : Expression(Line)
{
    /// <summary>M12: the value of <c>target += right</c>, whose left side is the target read, and which has the target's type.</summary>
    public bool Compound { get; init; }
}

/// <summary>T40: C#'s conditional, <c>c ? a : b</c>, <c>a</c> where the condition holds and <c>b</c> where it does not; the line is the <c>?</c>'s (E1).</summary>
public sealed record ConditionalExpression(int Line, Expression Condition, Expression Then, Expression Else) : Expression(Line);

/// <summary>
/// <c>a..b</c> or <c>a..&lt;b</c> (C8); the line is the operator's. In an index alone one end can be open (M9): <c>xs[a..]</c> has no
/// <see cref="End"/>, and <c>xs[..&lt;b]</c> and <c>xs[..b]</c> have no <see cref="Start"/>; every other range has both.
/// </summary>
public sealed record RangeExpression(int Line, Expression? Start, Expression? End, bool Inclusive) : Expression(Line);

/// <summary>A lambda (F7): parameters with or without types, and an expression or a block as its body.</summary>
public sealed record LambdaExpression(int Line, IReadOnlyList<Parameter> Parameters, Expression? ExpressionBody, Block? BlockBody) : Expression(Line)
{
    /// <summary>Y26: for the block of an <c>attempt</c> that is one expression, the texts of the block and of that statement, which the lambda made of it runs; none for any other lambda.</summary>
    internal IReadOnlyList<SourceSpan> Texts { get; init; } = [];
}

/// <summary><c>match</c> used as an expression (C9).</summary>
public sealed record MatchExpression(int Line, Expression Subject, IReadOnlyList<MatchArm> Arms) : Expression(Line)
{
    /// <summary>
    /// Issue K709: whether the body of an arm is an expression, one that is a <c>match</c> which gives no value, at any depth, left out. A
    /// <c>match</c> that opens an arm of a postfix <c>else</c> is the arm's value where one is; where no arm's body is one, each a statement, a
    /// block or such a <c>match</c>, it stays the statement a build of <c>main</c> read it as, so that a program that built before builds as it
    /// did. A use of a keyword that leaves the program (S23) gives none either, its call being the one a template can end in that no arm
    /// goes on after (J11, issue K1093). It says nothing of whether the arms leave.
    /// </summary>
    public bool GivesValue => Arms.Any(a => a.Body is ExpressionStatement { Expression: not (MatchExpression { GivesValue: false } or KeywordExpression { Exits: true }) });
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
/// <c>attempt { ... }</c> (<see cref="Word"/>), the block that runs a piece of code with its crash kept to it (section 6, U46), and
/// <c>attempt lend reader { ... }</c> with the field <paramref name="Lend"/> of the actor that it lends to the block (U71).
/// </summary>
public sealed record AttemptExpression(int Line, string Word, Block Body, string? Lend = null) : Expression(Line);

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
/// statement is an expression, the use's value (record section 9); an empty block where the use's error was reported (E1).
/// </summary>
public sealed record KeywordExpression(int Line, Block Expansion) : Expression(Line)
{
    /// <summary> J12: the word of a keyword with <c>into</c> whose use stands here as an expression, which
    /// adds to a list and has no value, so that the checker reports its <c>keyword-entry</c> beside the
    /// declaration's <c>keyword-place</c> (record section 9); null for every other use. Its expansion is
    /// empty.
    /// </summary>
    public string? Entry { get; init; }

    /// <summary>Q1: a query, whose expansion is the loops its clauses stand for and the value they end in.</summary>
    public bool Query { get; init; }

    /// <summary>Q10: the clauses of a query as its text has them, from which the checker writes it for a table of a store; null for any other use.</summary>
    internal WrittenQuery? Written { get; init; }

    /// <summary>Q10: the <c>else</c> behind a query in parentheses, <c>(from ...) else { ... }</c>, as the parser read it; null for any other use.</summary>
    internal ElseExpression? Handled => Written is not null && Expansion.Parsed is [ExpressionStatement { Expression: ElseExpression { Call: ParenthesizedExpression { Inner: KeywordExpression } } handled }] ? handled : null;

    /// <summary>Q9: <c>delete</c> or <c>update</c> for a query that changes rows, which may stand as a statement; null for any other.</summary>
    public string? Changes { get; init; }

    /// <summary>S23: whether the statement the use ends in is a call of <c>Environment.Exit</c>, after which no path goes on.</summary>
    public bool Exits => Expansion.Statements is [.., ExpressionStatement last] && last.Expression switch
    {
        CallExpression { Callee: MemberAccess { Member: "Exit", Target: NameExpression { Name: "Environment" } } } => true,
        KeywordExpression k => k.Exits,
        _ => false,
    };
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
/// took: <c>else v</c> (issue K706).</summary>
public sealed record ElsePattern(int Line, string? Binding = null) : Pattern(Line);

/// <summary>One arm. Its body is a statement: an expression, a block, <c>break</c>, <c>return</c> or <c>throw</c>.</summary>
public sealed record MatchArm(int Line, Pattern Pattern, Statement Body)
{
    /// <summary>Y26: the text of the arm, its pattern and its body, as <see cref="Node.Span"/>.</summary>
    internal SourceSpan Span { get; init; }
}

// ---- statements --------------------------------------------------------------------------------

public abstract record Statement(int Line) : Node(Line);

/// <summary>Statements between braces. <paramref name="EndLine"/> is the line of the closing brace.</summary>
public sealed record Block(int Line, IReadOnlyList<Statement> Statements, int EndLine) : Statement(Line)
{
    /// <summary>C13: a block that stands as a statement of its own, which gives no value, in an arm of <c>else</c> and in an <c>attempt</c> too.</summary>
    public bool Own { get; init; }

    private readonly IReadOnlyList<Statement> parsed = Statements;
    private IReadOnlyList<Statement>? over;

    /// <summary>The statements, for the loops of a query over a table those that <see cref="ReadsAs"/> put in the place of the parser's.</summary>
    public IReadOnlyList<Statement> Statements
    {
        get => over ?? parsed;
        init => (parsed, over) = (value, null);
    }

    /// <summary>The statements as the parser wrote them, which a copy takes.</summary>
    internal IReadOnlyList<Statement> Parsed => parsed;

    /// <summary>
    /// Q10: what the checker wrote for a query once it knew a source as a table of a store, which every pass after it reads; null for the
    /// parser's statements again. It is the one part of the tree that changes after the parser, since only a type tells a table from a list.
    /// </summary>
    internal void ReadsAs(IReadOnlyList<Statement>? statements) => over = statements;

    /// <summary>Q10: for the loops of a <c>for</c> over a query, that loop with its query's clauses; null for any other block.</summary>
    internal WrittenLoop? Loop { get; init; }

    /// <summary>Q10: for one of the two ways of a <c>for</c> over a table, that loop; null for any other block.</summary>
    internal LoopOverTable? WayOf { get; set; }

    /// <summary>J4, J7: the word of the keyword whose use this block fills, whose template's free names the checker reads; null for any other block.</summary>
    public string? Expands { get; init; }

    /// <summary> J7: each name the use gives a name slot that its template
    /// reads and does not declare, to that slot's name, which the checker names
    /// where the use's name names nothing (record section 9); null for any
    /// other block.
    /// </summary>
    public IReadOnlyDictionary<string, string>? Reads { get; init; }

    /// <summary> J17: the names a use at the top level of a file declares there, the names
    /// it gives the name slots its template declares at its own outermost level, which
    /// every function and actor of the file reads (record section 9); null for any other
    /// block.
    /// </summary>
    public IReadOnlyList<string>? Declares { get; init; }

    /// <summary> J7: each name the use gives a name slot that its template declares, to that slot's name,
    /// which the checker holds to name nothing where the use stands (record section 9); null for any other
    /// block.
    /// </summary>
    public IReadOnlyDictionary<string, string>? Gives { get; init; }

    /// <summary>Y26: for a block that a use of a keyword fills, the text of the keyword's declaration, which each use runs, while <see cref="Node.Span"/> is the use's; <see cref="SourceSpan.None"/> for a keyword of <c>std/</c> and for any other block.</summary>
    internal SourceSpan Declared { get; init; }

    /// <summary>J7: for a block that a use of a keyword fills, how many templates deep its template's statements stand (<see cref="AssignOrDeclare.Depth"/>).</summary>
    public int Depth { get; init; }

    /// <summary>J12: the empty block that stands where a use added an entry to its keyword's list, which is no code that runs there (F5); false for any other block.</summary>
    public bool Entry { get; init; }

    /// <summary>Q1: for the body of a loop over a query, which runs for each row inside the query's own loop, the names of the row it does not see; null for any other block.</summary>
    public HiddenRow? Hides { get; init; }

    /// <summary>Z1: the block <c>parallel { ... }</c>, whose statements run at once and which is no scope, the names its statements declare standing after it (Z2); false for any other block.</summary>
    public bool Parallel { get; init; }

    /// <summary> J14: a block that a use writes in code read from its own text, the file's own or a keyword's template
    /// read where it is declared, outside every expansion, placed where its slot stands in the use's expansion, so that
    /// a message its code sends inside a use of <c>retry</c> is that code's, the use's or the declaration's, and one an
    /// expanded template's own code sends is that template's declaration's (record section 9); false for any other
    /// block.
    /// </summary>
    public bool Written { get; init; }

    /// <summary>
    /// J5: the fresh names the type slots of the keyword take in the block a use fills, <c>K_3</c> for <c>&lt;type K&gt;</c>, each the type the
    /// checker infers there from the expression slots whose types name it (record section 9, issue K713); empty for any other block.
    /// A diagnostic names such a name as the template wrote it, <c>K</c>, as it does every fresh name (the parser's <c>HandTaken</c>, J7).
    /// </summary>
    public IReadOnlyList<string> TypeSlots { get; init; } = [];

    /// <summary> J7: a block a use gives its keyword, placed where its block slot stands in the
    /// expansion, which is code around the use and not the template's own, so that it reads a slot of a
    /// part left out of the template around the use as that template does (record section 9); false for
    /// any other block.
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

    /// <summary>Q1: a variable in front of a query's loop, with no value: it starts empty, and the first value that feeds it gives its type (<see cref="QueryFeed"/>).</summary>
    public bool Cell { get; init; }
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

    /// <summary>Q1: the clause of a query the variable stands for; null for every statement a program writes.</summary>
    public QueryLet? Query { get; init; }
}

/// <summary>Q1: a variable of a query's row: the word of the clause that gives it its value, and the variables in front of the loop the value feeds.</summary>
public sealed record QueryLet(string Word, IReadOnlyList<QueryFeed> Feeds)
{
    /// <summary>Q15: the type of the rows of the table that the value takes the place in; null for every other variable.</summary>
    public TypeSyntax? Type { get; init; }
}

/// <summary>Q1: the names of a query's row that the body of the loop over the query does not see, and whether they are those of a group (<see cref="ForInStatement.Dropped"/>).</summary>
public sealed record HiddenRow(IReadOnlyList<string> Names, bool Grouped);

/// <summary>Q1: a variable in front of a query's loop, by its name, and what it holds of the value that feeds it.</summary>
public sealed record QueryFeed(string Cell, QueryShape Shape);

/// <summary>Q1: what a variable in front of a query's loop holds of a value of type <c>T</c>.</summary>
public enum QueryShape
{
    /// <summary>A <c>List&lt;T&gt;</c>.</summary>
    List,

    /// <summary>A <c>T?</c>, null while no row came.</summary>
    Value,

    /// <summary>A sum, in the type <c>T</c> is added in.</summary>
    Sum,

    /// <summary>A sum for each group.</summary>
    Sums,

    /// <summary>A place for each value, <c>Map&lt;T, int&gt;</c>.</summary>
    Places,

    /// <summary>Nothing: the value is looked up in the places of another one, whose type it has.</summary>
    Asks,
}

/// <summary>An assignment into a path or an index (M4, M9): <c>a.B = v</c>, <c>xs[i] = v</c>.</summary>
public sealed record Assignment(int Line, Expression Target, Expression Value) : Statement(Line);

/// <summary>An expression, a call as a rule, as a statement (F5: statements at the top level, F3: in a body).</summary>
public sealed record ExpressionStatement(int Line, Expression Expression) : Statement(Line);

/// <summary><c>if</c> with its block and, after the block's brace, <c>else</c> or <c>else if</c> (C1, C2). <paramref name="Else"/> is a <see cref="Block"/> or an <see cref="IfStatement"/>.</summary>
public sealed record IfStatement(int Line, Expression Condition, Block Then, Statement? Else) : Statement(Line)
{
    /// <summary>Q1: the clause of a query whose condition it tests, <c>where</c>, <c>any</c>, <c>all</c> or <c>join</c>; null for every <c>if</c> a program writes.</summary>
    public string? Query { get; init; }
}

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

    /// <summary>Q2: the loop of a query's <c>from</c> or <c>join</c>.</summary>
    public bool Query { get; init; }

    /// <summary> Q3: for the loop over the second source of a <c>join</c>, the lists and the map in front of it that
    /// hold its rows, which get room for one entry of each row before the first round (section 4); null for any other
    /// loop.
    /// </summary>
    public IReadOnlyList<string>? Fills { get; init; }

    /// <summary>Q6: for the loop over the groups of a query, the names of the rows before <c>group by</c>, which have no one value in it; null for any other loop.</summary>
    public IReadOnlyList<string>? Dropped { get; init; }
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

/// <summary><c>fail c</c> (U72): the end of the call that runs with the crash <paramref name="Crash"/> names, the actor going on.</summary>
public sealed record FailStatement(int Line, NameExpression Crash) : Statement(Line);

/// <summary>A <c>raw</c> block (R7).</summary>
public sealed record RawBlock(int Line, Block Body) : Statement(Line);

/// <summary><c>use folder</c> (F10).</summary>
public sealed record UseStatement(int Line, string Target, string? As = null) : Statement(Line)
{
    /// <summary>F10: the name that stands before the <c>.</c> of what the file reaches through the line, the one after <c>as</c> or the last of the path.</summary>
    public string Qualifier => As ?? Target[(Target.LastIndexOf('/') + 1)..];
}

/// <summary><c>send c.Add(1)</c> (U6): a call of an actor's method that does not wait, which <paramref name="Call"/> holds.</summary>
public sealed record SendStatement(int Line, CallExpression Call) : Statement(Line);

/// <summary>
/// <c>within 2s { ... }</c> (U38): one deadline, <paramref name="Bound"/> from the block's entry, for every call that waits, made in the
/// block or in the functions it calls, a <c>send</c> carrying its chain's deadline; or, with no bound, <c>without deadline { ... }</c>
/// (U70), whose code runs under none of the deadlines around it.
/// </summary>
public sealed record WithinStatement(int Line, Expression? Bound, Block Body) : Statement(Line);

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
/// <paramref name="Parameters"/> are the parameters after its name, null where it writes no parentheses, and <paramref name="Rows"/> the
/// rows after its word <c>rows</c>, null where it writes none (Y17).
/// </summary>
public sealed record TestDeclaration(int Line, string? Name, string? Written, Block Body, bool Cluster = false, Expression? Bound = null, IReadOnlyList<string>? Tags = null,
    string? Skip = null, IReadOnlyList<Parameter>? Parameters = null, IReadOnlyList<TestRow>? Rows = null) : Statement(Line);

/// <summary>
/// Y17: a row of a test with parameters, <c>(1, 2)</c>, its values the arguments of the test, and <paramref name="Written"/> its text as the
/// source writes it, on one line, which the row's result line shows.
/// </summary>
public sealed record TestRow(int Line, IReadOnlyList<Argument> Arguments, string Written);

/// <summary>Y15: a value for the run, <c>per run Config config = Load()</c>, the declaration after the words with its value and no modifier, its type null where it writes none.</summary>
public sealed record RunValueDeclaration(int Line, VariableDeclaration Declaration) : Statement(Line);

/// <summary>
/// <c>check condition</c> (Y6): a <c>bool</c> that crashes the actor that runs it with the run-time error <c>check-failed</c> where it is
/// false. <paramref name="Text"/> is the condition as written, from its first token to its last, each run of spaces, line breaks and comments
/// between two tokens one space. Named neither <c>CheckStatement</c> nor <c>CheckCondition</c>, the names of two methods of the checker, which
/// a type pattern inside that class would bind to.
/// </summary>
public sealed record AssertionStatement(int Line, Expression Condition, string Text) : Statement(Line);

/// <summary>
/// <c>check snapshot(value)</c> and <c>check snapshot(value, "text")</c> (Y20), the form where that call is the whole operand of
/// <c>check</c>: the value whose text is held to the stored one, and the stored one of the source, null where it writes none.
/// <paramref name="Text"/> is the value as written, as an <see cref="AssertionStatement"/> holds its condition. <paramref name="After"/> is
/// the offset in the source text after the value, and <paramref name="Start"/> and <paramref name="End"/> are those of the second argument as
/// written, or, where none stands, both <paramref name="After"/>, where <c>kurz test --accept</c> writes one.
/// </summary>
public sealed record SnapshotStatement(int Line, Expression Value, Expression? Stored, string Text, int After, int Start, int End) : Statement(Line);

/// <summary><c>mock X with Y</c> (Y9, record section 11): the type <paramref name="Target"/> and the one that stands in for it in the code the test reaches.</summary>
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
    Pure = 2048, // F19: a function that promises to reach nothing outside of it
    Vouched = 4096, // F19: `vouch pure`, a promise that nobody checks, always beside `Pure`
    Promise = Pure | Vouched, // F19: the words of a promise, which every kind of a function takes
}

/// <summary>
/// A parameter of a function, a lambda or a primary constructor: <c>mut</c> (M7), a type (absent on an untyped lambda parameter), a name
/// and a default (D11); <paramref name="Move"/> where <c>move</c> stands before its type, or before the name of an untyped lambda
/// parameter, a parameter the function may send (U12; section 6, a parameter written <c>move</c>).
/// </summary>
public sealed record Parameter(int Line, bool Mut, TypeSyntax? Type, string Name, Expression? Default, bool Move = false)
{
    /// <summary>D25: the attributes before a field of a <c>data</c> type's primary constructor, <c>[Key] Uuid Id</c>, in the order they are written.</summary>
    public IReadOnlyList<AttributeSyntax> Attributes { get; init; } = [];
}

/// <summary>
/// D25: an attribute of a field or of a union's case by the name in the brackets, <c>Key</c> of <c>[Key]</c>, and the values in the parentheses after it, <c>"email", 3</c> of
/// <c>[DataId("email", 3)]</c>, which its type's primary constructor takes; null where no parentheses follow the name.
/// </summary>
public sealed record AttributeSyntax(int Line, string Name, IReadOnlyList<Argument>? Arguments);

/// <summary>
/// A type parameter with its limits (T19): <c>T</c>, <c>T: Shape</c>, <c>T: Shape &amp; Named</c>; or one that holds a constant of a
/// type, with its default (T35): <c>const JsonKeys K</c>, <c>const Mode M = Mode.Plain</c>.
/// </summary>
public sealed record TypeParameter(int Line, string Name, IReadOnlyList<TypeSyntax> Limits, TypeSyntax? Constant = null, Expression? Default = null);

/// <summary>
/// A function or a method (F1 to F4, K7). Both bodies are null for the signature of an interface method. <paramref name="Property"/>
/// marks a read-only property of a type body, <c>pub int Count => names.Count</c> (K7): a method without parameters, read without a call.
/// <paramref name="Within"/> is the literal of the declaration clause <c>pub T M(...) within d</c> (U39; U41, assumed: T13,
/// the literal alone), a number literal, its sign included, whose type the checker holds to <c>duration</c> as U40 reads a
/// bound (U41; assumed: a reading of the build, any number literal and its sign), null where the declaration writes none.
/// <paramref name="Contracts"/> are its clauses <c>requires</c> and <c>ensures</c> in the order written (I1), null where it writes none.
/// <paramref name="When"/> is the clause <c>when condition</c> of a message (U67), null where it writes none.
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
    IReadOnlyList<ContractClause>? Contracts = null,
    WhenClause? When = null) : Statement(Line)
{
    /// <summary>F20: where a function declared inside a block stood, which the parser puts beside the declaration around it (<see cref="InnerFunctions"/>); null for any other.</summary>
    internal InnerPlace? Inner { get; init; }
}

/// <summary>
/// F20: the place of a function declared inside a block, whose name in the tree is one that no source holds (<see cref="InnerFunctions"/>).
/// </summary>
/// <param name="Name">Its name as the block writes it.</param>
/// <param name="Type">The type whose member's code holds the block, whose <c>static</c> members it names alone (K19), of an <c>impl</c> block the type it is for; null outside a type.</param>
/// <param name="Around">F16: the names that the variables, the parameters and the loops of the code around it bind, none of which it reads.</param>
/// <param name="Met">What around its block has its name already, <c>a variable</c>, <c>a function</c> or <c>a type parameter</c>, for the text of its error (V9); null where nothing has.</param>
/// <param name="TypeParameters">The names of the type parameters of the declarations around it, which it reads: those of the function in the tree stand after its own.</param>
/// <param name="Own">T19: how many type parameters it declares itself.</param>
/// <param name="Template">J7: whether it stands in the template of a keyword as declared, which is checked there and runs in no program.</param>
internal sealed record InnerPlace(string Name, string? Type, IReadOnlySet<string> Around, string? Met, IReadOnlySet<string> TypeParameters, int Own, bool Template)
{
    /// <summary>K21: the interface whose <c>impl</c> block for <see cref="Type"/> holds the method around it, whose code names no member of the type; null outside one.</summary>
    public string? Impl { get; init; }

    /// <summary>F12: a number of its own among those of the file: every token of a template stands on the line of its use (J4), so that no line tells two overloads there apart.</summary>
    public required int Number { get; init; }

    /// <summary>J4, Y19: whether the template of a keyword gave it to a use, whose line is the one it stands on, and a sample before that line is of the use.</summary>
    public bool OfUse { get; init; }

    /// <summary>Y21, Y26: whether a <c>test</c> holds it, whose code is no code of the program that a change or a count is for.</summary>
    public bool InTest { get; init; }

    /// <summary>Y2: whether the top-level code holds it, which no test runs.</summary>
    public bool InTopLevel { get; init; }
}

/// <summary><c>when condition</c> after a message's parameters and its <c>within</c> (U67): the call waits until the condition holds; at the line of its word.</summary>
public sealed record WhenClause(int Line, Expression Condition);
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
public sealed record EnumMember(int Line, string Name, Expression? Number)
{
    /// <summary>D25: the attributes before the value, <c>[DataId(Name: "in_progress")] InProgress</c>.</summary>
    public IReadOnlyList<AttributeSyntax> Attributes { get; init; } = [];
}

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
    TypeSyntax? Target = null) : Statement(Line)
{
    /// <summary>D25: the attributes before each case of a named union (D22), <c>union Payment([DataId(Number: 1)] Card, Cash)</c>, a list for each of its cases; null where no case has one.</summary>
    public IReadOnlyList<IReadOnlyList<AttributeSyntax>>? CaseAttributes { get; init; }
}

/// <summary>A part of a keyword's pattern (J2): a fixed word, a slot, or an optional part.</summary>
public abstract record KeywordElement(int Line);

/// <summary>A fixed word of a pattern (J2), which a use writes as it stands.</summary>
public sealed record KeywordWord(int Line, string Word) : KeywordElement(Line);

/// <summary> A quoted token of a pattern, <c>"["</c> (J2): a string that holds one token of the language other than a word, which a use
/// writes bare (record section 9); a quoted word is a <see cref="KeywordWord"/>.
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

    /// <summary> J7: the name slots the template reads and does not declare, each reading what the use's name names where the use
    /// stands (record section 9).
    /// </summary>
    public IReadOnlySet<string> Reads { get; init; } = new HashSet<string>();

    /// <summary>J12: whether the keyword names a list after its pattern, <c>into routes</c>, so that its template's value is each use's entry.</summary>
    public bool Fills { get; init; }

    /// <summary> J2: the template read with each set of its parts left out, the parts a group names or that hold an expression slot, the
    /// parts that set leaves out named as an error names them, for each set whose read found no error; the checker reads each as it reads the
    /// template (record section 9), binding no expression slot of a part the set leaves out, <c>Unbound</c>.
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

    /// <summary>
    /// Y23: each statement and declaration of the top level as it was read, a keyword's among them, with the offset of its first token, in
    /// the order of the source; nodes that <see cref="Statements"/> or, for a keyword's declaration, <see cref="Keywords"/> holds, so out of a walk over its nodes.
    /// </summary>
    internal IReadOnlyList<(int Offset, Statement Statement)> Tops { get; init; } = [];

    /// <summary>F16: the names of variables around a function declared inside a block that such a function reads, each an error there and no variable left unread (V5).</summary>
    internal IReadOnlySet<string> ReadInside { get; init; } = new HashSet<string>();
}

/// <summary>
/// E5: <c>allow md5-insecure print(x)</c> or <c>allow md5-insecure { ... }</c>, the mark that silences the lints of <paramref name="Ids"/>
/// raised at a line from <paramref name="Line"/>, the line of the word, to <paramref name="EndLine"/>, the last line of its statement or
/// the line of its block's closing brace; <paramref name="Block"/> says which form it is. The parser keeps a mark that shares no line
/// with code outside it, so that a line of the mark is a line of its statement or its block alone.
/// </summary>
public sealed record AllowMark(int Line, int EndLine, IReadOnlyList<string> Ids, bool Block);
