using System.Collections.Immutable;
using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

public sealed partial class Checker
{
    private readonly record struct MatchResult(KurzType Type, bool Exhaustive, bool AllArmsEnd);

    /// <summary> C4, C9, O8: a <c>match</c> over a union or a single type: each arm names a case type, a literal or <c>else</c>, or an interface that
    /// cases implement or a class they derive from, which covers those cases; an arm an earlier one covers is <c>unreachable-arm</c>, a type that is no
    /// case is <c>type-mismatch</c>, and a <c>match</c> that lists neither every case nor <c>else</c> is <c>match-not-exhaustive</c>. As an expression its
    /// arms share one type. An arm after <c>else</c> never reaches the checker: C9 puts <c>else</c> last, and the parser reports one as <c>syntax</c> (the
    /// test <c>An_arm_after_else_is_syntax_at_its_line</c> of the parser's suite). <paramref name="keeping"/> is the <c>match</c> used as a value whose
    /// place keeps a call's cases, null elsewhere: a call in an arm keeps them there as it does alone (O4; section 5).
    /// </summary>
    private MatchResult CheckMatch(Expression subject, IReadOnlyList<MatchArm> arms, bool isExpression, KurzType? expected, int line, MatchExpression? keeping = null)
    {
        var untyped = keeping is not null && expected is null;
        var values = new List<(Expression Value, KurzType Type)>();
        // N3: a `null` arm tests the subject's case, as `x == null` does, so a variable known not null is read as its nullable type
        var typed = arms.Any(a => a.Pattern is ValuePattern { Value: var v } && Unwrap(v) is NullLiteral) ? CheckNullable(subject, keepCases: true) : CheckExpression(subject, null, keepCases: true);
        var subjectType = typed.Type;
        var known = !typed.IsError;
        if (Types.IsVoid(subjectType))
        {
            Report(ErrorIds.Syntax, subject.Line, "a call with a `void` success used as a value (O10)");
            known = false; // the arms name cases of nothing: as for a subject the checker could not type (E1)
        }
        else if (RefusesSecret(typed, subject.Line, "as the subject of a `match`"))
        {
            known = false; // H8: the arms are read as for a subject the checker could not type (E1)
        }
        else if (subjectType is FlagsType flags)
        {
            // D13: a set is not one case, so a `match` cannot list it case by case, the error for text no rule gives a meaning at the line
            // of the `match` (E4; section 4)
            Report(ErrorIds.Syntax, line, $"a set of `{flags}` holds any of its names, not one case, so a `match` cannot list it: test a name with `Has` (D13)");
            known = false; // the arms are read as for a subject the checker could not type (E1)
        }
        else if (Types.LateNullable(subjectType) is { } late)
        {
            NotSupported(line, late); // D9: a field of a generic type, whose type argument is nullable
            subjectType = Types.Error;
            known = false;
        }

        var opened = subjectType is UnionType whole ? Types.ArmCases(whole) : subjectType; // D9: of a nullable success the arms name what it holds
        var cases = opened is UnionType u ? u.Cases.ToList() : known ? [subjectType] : [];
        var success = Types.NullableSuccess(subjectType);
        var wholly = new List<KurzType>(); // the cases of a nullable success that one arm took with it
        var covered = new List<KurzType>();
        var literals = new List<(KurzType Type, Constant Value)>();
        var armTypes = new List<(KurzType Type, int Line)>();
        var hasElse = false;
        var armWrong = false;
        var armReported = false;
        var allEnd = true;
        var start = frame.Known; // N3: each arm starts with what held after the subject, and after the match holds what every arm that completes keeps
        var reaching = new List<ImmutableHashSet<NullPath>>();
        var startMoves = frame.Moves; // U12: each arm is a branch
        var movesReaching = new List<MoveState>();
        var subjectPath = Types.NonNull(subjectType) is not null ? PathOf(subject) : null; // N3: a nullable variable or path of fields the arms test
        var nullNamed = false;
        var kind = KindMatch(subject, typed); // T33: a `match` on `T.Kind` in a copy reads the one arm that takes the copy's kind, and one on `f.Has<A>()` or `f.Is<A>()` in a pass that of its answer
        var loops = fieldsLoopDepth; // T34: a call in an arm of a `match` on `T.Kind` of a function's text is read in the copies alone, the `match` inside a loop over `T.Fields` too; a loop opened in the arm counts again
        fieldsLoopDepth = KindOfTypeParameter(subject) ? 0 : loops;
        MatchArm? taken = null;
        foreach (var arm in arms)
        {
            PushScope();
            frame.Known = start;
            frame.Moves = startMoves;
            var reached = reaching.Count;
            KurzType? patternType = null;
            var (coveredBefore, literalsBefore) = (covered.Count, literals.Count);
            switch (arm.Pattern)
            {
                case ElsePattern ep:
                    if (known && Covers(cases, covered, literals))
                    {
                        Report(ErrorIds.UnreachableArm, arm.Line, covered.Count == 0 && literals.Count == 0 ? $"`else` where `{subjectType}` has no values to reach it: a `match` with no arms covers it (C4, D12)" : "`else` after arms that cover every case (C4, C9)");
                    }

                    hasElse = true;
                    if (ep.Binding is not null)
                    {
                        DeclareElseName(ep, known ? cases.Where(c => !CaseCovered(c, covered, literals)).ToList() : [Types.Error], arm.Line, success, subject);
                        BindRegion(model.DeclarationOf(ep), subject, ep); // U12: a binding joins its subject's region, as an arm's type's does
                    }

                    break;
                case TypePattern tp:
                    {
                        // a subject the checker could not type: the arms name cases of a type it does not know, so nothing is resolved
                        var type = known ? Resolve(tp.Type) : Types.Error;
                        patternType = type;
                        model.RecordPattern(tp, type);
                        if (known && success is not null && Types.Same(type, success))
                        {
                            // D9: `User? u` over a `User? | IoError` takes the success whole, its `null` with it (assumed)
                            var left = success.Cases.Where(c => !CaseCovered(c, covered, literals)).ToList();
                            if (left.Count == 0)
                            {
                                Report(ErrorIds.UnreachableArm, arm.Line, $"the arms above cover what `{type}` holds (C4)");
                            }

                            covered.AddRange(left);
                            wholly.AddRange(left);
                        }
                        else if (known && !Types.IsError(type))
                        {
                            var (namesCase, below) = ArmOver(type, cases);
                            if (ImplCaseArm(type, below, arm.Line))
                            {
                                armWrong = true; // said at the arm, which carries the one diagnostic (E1)
                            }
                            else if (!namesCase && below.Count == 0)
                            {
                                // over an interface case, an arm's class can also implement it; an arm of an interface, of a class or of a
                                // `data` type takes the cases that implement it or derive from it, and an arm of an interface tests an interface case
                                Report(ErrorIds.TypeMismatch, arm.Line, cases.OfType<UnionType>().FirstOrDefault(c => c.Named is not null && c.Cases.Any(x => Types.Same(x, type))) is { } holder
                                    ? $"`{type}` is a case of `{holder}`, which is one case of `{subjectType}`: an arm of `{holder}` takes it, and a `match` on that arm's value reaches `{type}` (C4, D23)" // issue K720: a union inside a union is one case of it, as Rust nests an enum
                                    : type is InterfaceType && cases.Any(c => c is InterfaceType)
                                    ? $"`{type}` is no case of `{subjectType}`, no case implements it, and no class implements both it and an interface that is a case (C4, K6, T1){WhyAbsent(subject, type)}"
                                    : type is InterfaceType
                                    ? $"`{type}` is no case of `{subjectType}`, and no case implements it (C4, K6, T1){WhyAbsent(subject, type)}"
                                    : type is ClassType && cases.Any(c => c is InterfaceType)
                                    ? $"`{type}` is no case of `{subjectType}`, derives from none and implements none, and no case derives from it (C4, K6, T1){WhyAbsent(subject, type)}"
                                    : type is ClassType
                                    ? $"`{type}` is no case of `{subjectType}` and derived from none, and no case derives from it (C4, K6, T1){WhyAbsent(subject, type)}"
                                    : type is DataType
                                    ? $"`{type}` is no case of `{subjectType}` and derived from none, and no case derives from it (C4, D6, T1){WhyAbsent(subject, type)}"
                                    : $"`{type}` is no case of `{subjectType}` and derived from none (C4, T1){WhyAbsent(subject, type)}");
                                armWrong = true;
                            }
                            else if (covered.Any(c => IsCaseOf(type, c)) || ClosedCovered(type, covered) || (!namesCase && below.All(c => Handled(c, covered))))
                            {
                                // an arm that every case it covers reached above, as C# reads a pattern earlier ones subsume, or whose type an
                                // earlier arm's type subsumes, also where it tests a case at run time, or a `closed` type whose direct descendants
                                // the arms above cover (K21)
                                Report(ErrorIds.UnreachableArm, arm.Line, !covered.Any(c => IsCaseOf(type, c)) && ClosedCovered(type, covered)
                                    ? model.DirectDescendants(type) is [] ? $"no type derives from the `closed` `{type}`, so no value reaches its arm (C4, K21)" : $"the arms above cover every direct descendant of the `closed` `{type}` (C4, K21)"
                                    : namesCase || !below.All(c => Handled(c, covered)) ? $"an earlier arm covers `{type}` (C4)"
                                    : below.Any(c => c is InterfaceType) ? $"the arms above cover every case of `{subjectType}` that `{type}` covers or tests (C4, K6)"
                                    : $"the arms above cover every case of `{subjectType}` that {(type is InterfaceType ? "implements" : "derives from")} `{type}` (C4, K6)");
                            }
                            else if (type is EnumType e && EveryValueNamed(e, literals))
                            {
                                // an enum without values: no value reaches the arm, as Rust 1.82 warns that such an arm matches no values
                                Report(ErrorIds.UnreachableArm, arm.Line, e.Symbol.Values.Count == 0 ? $"`{type}` has no values, so no arm of it is reached{(Types.Same(subjectType, e) ? ": a `match` with no arms covers it" : "")} (C4, D12)" : $"the arms above name every value of `{type}` (C4, D12)");
                            }
                            else
                            {
                                covered.Add(type);
                            }
                        }
                        else if (known)
                        {
                            armWrong = true; // the type carries its own diagnostic, and which case the arm meant is unknown (E1, issue K1226)
                        }

                        if (tp.Binding is not null)
                        {
                            DeclareArmName(tp, type, arm.Line);
                            BindRegion(model.DeclarationOf(tp), subject, tp); // U12: a binding joins its subject's region
                        }

                        break;
                    }

                case ValuePattern vp:
                    {
                        if (!known)
                        {
                            CheckLoosely(vp.Value); // the arms name values of a type the checker does not know: nothing is judged
                            break;
                        }

                        // C9: an arm names a literal, D12 a value of an enum; a folded expression or a name is neither, text no rule gives a meaning (E4)
                        if (!IsLiteralPattern(vp.Value) && !IsEnumValuePattern(vp.Value))
                        {
                            Report(ErrorIds.Syntax, arm.Line, "an arm names a case type, a literal, a value of an enum or `else` (C4, C9, D12)");
                            CheckLoosely(vp.Value);
                            armWrong = true; // said at the arm (E1)
                            break;
                        }

                        // N1: a `null` arm over a subject whose type has no `null` is an arm no value reaches, with no
                        // diagnostic, as C# compiles `case null` on a `string`; a second one is `unreachable-arm`, as on a `T?` (section 4,
                        // assumed)
                        if (Unwrap(vp.Value) is NullLiteral && Types.NullArmReachesNothing(cases))
                        {
                            RecordThrough(vp.Value, new Typed(Types.Null, new NullConstant()));
                            if (nullNamed)
                            {
                                Report(ErrorIds.UnreachableArm, arm.Line, "an earlier arm names the same literal (C4)");
                            }

                            break;
                        }

                        var value = CheckExpression(vp.Value, opened); // each literal reads its reach from the type, a union's by its kind (T8 with D9)
                        if (value.IsError || value.Constant is null)
                        {
                            armWrong = true; // the value carries its own diagnostic, as a type nothing has does (E1, issue K1226)
                            break;
                        }

                        if (!cases.Any(c => IsCaseOf(value.Type, c)))
                        {
                            Report(ErrorIds.TypeMismatch, arm.Line, $"{Types.A(value.Type)} is no value of `{subjectType}` (C9, T1)");
                            armWrong = true;
                        }
                        else if (covered.Any(c => IsCaseOf(value.Type, c)))
                        {
                            Report(ErrorIds.UnreachableArm, arm.Line, $"the arm of `{(wholly.Any(c => Types.Same(c, value.Type)) ? success! : value.Type)}` above takes every value (C4, C9)");
                        }
                        else if (literals.Any(l => Types.Same(l.Type, value.Type) && l.Value == value.Constant))
                        {
                            Report(ErrorIds.UnreachableArm, arm.Line, value.Type is EnumType ? "an earlier arm names the same value (C4, D12)" : "an earlier arm names the same literal (C4)");
                        }
                        else
                        {
                            literals.Add((value.Type, value.Constant));
                        }

                        break;
                    }

                default:
                    throw new InvalidOperationException(arm.Pattern.GetType().Name);
            }

            // N3, as C# reads a pattern: in an arm no `null` reaches, a type's, a literal's or an `else` after the `null` arm, the subject's
            // path is known not null
            var namesNull = arm.Pattern is ValuePattern { Value: var named } && Unwrap(named) is NullLiteral;
            var notNull = arm.Pattern switch
            {
                ElsePattern => nullNamed,
                TypePattern => patternType is { } t && !Types.IsError(t) && t is not NullType && Types.NonNull(t) is null,
                _ => !namesNull,
            };
            if (subjectPath is { } path && notNull)
            {
                frame.Known = frame.Known.Add(path);
            }

            nullNamed |= namesNull;
            if (kind is not null)
            {
                var takes = taken is null && (arm.Pattern is ElsePattern || covered.Count > coveredBefore
                    || (literals.Count > literalsBefore && literals[^1].Value == kind.Value.Constant));
                if (!takes)
                {
                    CountNamesRead(arm.Body); // an arm another copy reads: what it names counts as read in this one too
                    PopScope();
                    continue;
                }

                taken = arm;
            }

            if (isExpression)
            {
                switch (arm.Body)
                {
                    case ExpressionStatement es:
                        {
                            var t = CheckExpression(es.Expression, expected, keepCases: untyped || (keeping is not null && Types.KeepsCases(expected)));
                            if (Types.IsVoid(t.Type))
                            {
                                Report(ErrorIds.Syntax, es.Line, "a call with a `void` success used as a value (O10)");
                                armReported = true;
                            }
                            else
                            {
                                armTypes.Add(((untyped ? SuccessOf(es.Expression, t) : t).Type, es.Line));
                                values.Add((es.Expression, t.Type));
                            }

                            break;
                        }

                    case ThrowStatement { Value: not null } or FailStatement:
                        CheckStatement(arm.Body);
                        break;
                    default:
                        // C9 gives the arms of a `match` used as a value a value each: a statement or a block there is text no rule gives a
                        // meaning, E4's `syntax` (the reading in compiler/README.md); what it holds is still checked
                        Report(ErrorIds.Syntax, arm.Line, "an arm of a `match` used as a value is an expression (C9)");
                        armReported = true;
                        CheckStatement(arm.Body);
                        break;
                }

                if (arm.Body is not (ThrowStatement or FailStatement))
                {
                    reaching.Add(frame.Known);
                }
            }
            else if (CheckStatement(arm.Body) == Flow.Completes)
            {
                allEnd = false;
                reaching.Add(frame.Known);
            }

            PopScope();
            if (reaching.Count > reached)
            {
                movesReaching.Add(frame.Moves);
            }
        }

        fieldsLoopDepth = loops;
        frame.Known = Join(reaching, start);
        frame.Moves = MoveState.Join(movesReaching, startMoves);

        void NotExhaustive() => Report(ErrorIds.MatchNotExhaustive, line, MissingArms(cases, covered, literals));
        if (kind is { } k)
        {
            if (taken is not null)
            {
                model.RecordKindArm(subject, taken);
            }
            else if (armWrong)
            {
                return new MatchResult(isExpression ? Types.Error : Types.Void, true, false); // an arm that named no case was reported, and may be the one that is missing (E1)
            }

            if (k.Type is { } of)
            {
                // T33, F-R7: not held to name every kind or end in `else`, unlike O8 and D12; a copy whose kind no arm takes stops the build
                if (taken is null)
                {
                    if (!armWrong)
                    {
                        ReportKindNotRead(k.Copy, k.Name, of);
                    }

                    return new MatchResult(isExpression ? Types.Error : Types.Void, true, true); // nothing is read after it, so the end of a function behind it is no `missing-return` (E1)
                }

                hasElse = true;
            }
            else if (taken is null)
            {
                if (!armWrong)
                {
                    NotExhaustive(); // the pass whose answer no arm takes, with the text of the passes that found theirs
                }

                return new MatchResult(isExpression ? Types.Error : Types.Void, true, false);
            }
        }

        var exhaustive = !known || hasElse || armWrong || Covers(cases, covered, literals); // an arm that named no case was reported; the match is not reported again for it (E1)
        if (!exhaustive)
        {
            NotExhaustive();
        }

        if (!isExpression)
        {
            return new MatchResult(Types.Void, exhaustive, allEnd);
        }

        if (armTypes.Count == 0 && !armWrong && !armReported && known)
        {
            Report(ErrorIds.Syntax, line, "a `match` used as a value has an arm that is a value (C9)"); // every arm throws: text no rule gives a meaning (E4); an arm reported above is the one error (E1)
            return new MatchResult(Types.Error, exhaustive, allEnd);
        }

        if (untyped && armTypes.Any(a => Types.IsVoid(a.Type)) && !armTypes.All(a => Types.IsVoid(a.Type) || Types.IsError(a.Type)))
        {
            Report(ErrorIds.Syntax, armTypes.First(a => Types.IsVoid(a.Type)).Line, "a call with a `void` success used as a value (O10)");
            return new MatchResult(Types.Error, exhaustive, allEnd);
        }

        var given = ArmsType(arms, armTypes, expected);
        return new MatchResult(untyped ? Joined(keeping!, given, values) : given, exhaustive, allEnd);
    }

    /// <summary>
    /// T33: the subject <c>T.Kind</c> in a copy, with the copy, the type it binds to <c>T</c> and the constant of its kind, or a question to a
    /// pass's field, <c>f.Has&lt;A&gt;()</c> or <c>f.Is&lt;A&gt;()</c> (D25), or a condition made of these, of <c>T.IsFlags</c> and of the counts, <c>T.Fields.Count(...) > 0</c>,
    /// with no type and the constant of its answer; null for any other subject.
    /// </summary>
    private (Copy Copy, string Name, KurzType? Type, Constant Constant)? KindMatch(Expression subject, Typed typed) => Unwrap(subject) switch
    {
        MemberAccess { Target: NameExpression n, Member: "Kind", Conditional: false } when TypeParameter(n.Name) is null
            && BoundType(n.Name) is { } bound && CurrentCopy() is { } copy && typed.Constant is { } constant => (copy, n.Name, bound, constant),
        CallExpression { Callee: MemberAccess { Target: NameExpression n, Member: "Has" or "Is", Conditional: false } }
            when PassOf(n.Name) is not null && CurrentCopy() is { } copy && typed.Constant is { } constant => (copy, n.Name, null, constant),
        var asked when typed.Constant is BoolConstant constant && CurrentCopy() is { } copy && AsksTypes(asked) => (copy, "", null, constant),
        _ => null,
    };

    /// <summary>T33: whether an expression holds a question to a field, <c>T.IsFlags</c>, a read of an attribute or a count of fields or of uses, whose answer a copy's types give.</summary>
    private bool AsksTypes(Expression e)
    {
        var asks = false;
        SyntaxCopy.Walk(new ExpressionStatement(e.Line, e), x => asks |= x is AttributeRead || (x is MemberAccess { Target: NameExpression n, Member: "IsFlags" } && BoundType(n.Name) is not null) || (x is CallExpression c && (c.TypeArguments.Count > 0 || c.Callee is MemberAccess { Member: "Count" }) && ReadsFields(c)));
        return asks;
    }

    /// <summary> C4: whether an arm's type names a case: the case itself, a data type derived from it (D6), or a class derived from the
    /// case's class or that implements the case's interface, whose arm tests the instance's class at run time, as C#'s <c>is</c> (K6);
    /// no widening (T8) makes a case. Such an arm covers no case (O8), where the arms take every class of the program derived from the
    /// class or implementing the interface too, as in C# (§5), and one after an arm of its case's type, or of an interface its class
    /// implements or a class it derives from, is <c>unreachable-arm</c>. Read the other way round, a case is covered by an arm of its
    /// type, of an interface its class implements or of a class it derives from (<see cref="Covers"/>).
    /// </summary>
    private static bool IsCaseOf(KurzType type, KurzType c) => Types.Same(type, c) || (type is DataType && c is DataType && Types.Assignable(type, c))
        || BelowArm(type, c) || (type is ClassType arm && c is ClassType b && arm.Symbol.HasBaseOrIs(b.Symbol));

    /// <summary> K6 with C4: whether <paramref name="type"/> is a class that implements the interface <paramref name="arm"/>, naming it or
    /// through a base, or that derives from the class <paramref name="arm"/>, which it is not, or a <c>data</c> type derived from the
    /// <c>data</c> type <paramref name="arm"/> (D6). An arm of the interface or of the base takes every value of such a case, which the
    /// program compiled whole decides, and counts for completeness (O8); an arm of such a class over the interface or the base tests the
    /// instance.
    /// </summary>
    private static bool BelowArm(KurzType type, KurzType arm) => (type is ClassType k
        && ((arm is InterfaceType i && k.Symbol.Implements(i.Symbol)) || (arm is ClassType b && !ReferenceEquals(k.Symbol, b.Symbol) && k.Symbol.HasBaseOrIs(b.Symbol))))
        || (type is ActorType a && arm is InterfaceType face && a.Symbol.Implements(face.Symbol)) // U1: an actor's arm tests the reference a value of its interface holds
        || (type is DataType && arm is DataType && !Types.Same(type, arm) && Types.Assignable(type, arm));

    /// <summary> C4 with K6: whether an arm of the interface <paramref name="type"/> tests the instance of a case that is another
    /// interface, whose class can implement both, at run time, as C#'s <c>is</c> (section 5): a class of the program implements both. Such
    /// an arm covers no case (O8), as an arm of a class over an interface case.
    /// </summary>
    private bool TestsFace(KurzType type, KurzType c) => type is InterfaceType arm && c is InterfaceType face && !Types.Same(type, c)
        && classDeclared.Any(k => k.Implements(arm.Symbol) && k.Implements(face.Symbol));

    /// <summary> C4, O5: what an arm of <paramref name="type"/> does over <paramref name="cases"/>: whether it names a case or
    /// narrows one (<see cref="IsCaseOf"/>), and the cases it covers below it (<see cref="BelowArm"/>) or tests as another
    /// interface (<see cref="TestsFace"/>), the same for an arm of a postfix <c>else</c> (section 5).
    /// </summary>
    private (bool Names, List<KurzType> Below) ArmOver(KurzType type, IReadOnlyList<KurzType> cases) =>
        (cases.Any(c => IsCaseOf(type, c)), cases.Where(c => BelowArm(c, type) || TestsFace(type, c)).ToList());

    /// <summary>
    /// Section 14 with K21: an arm of an interface over a case whose class implements it by an <c>impl</c> block, which the record leaves
    /// open, is <c>not supported</c> at the arm; true where it was said. The arm of such a class over the <c>closed</c> interface is K21's.
    /// </summary>
    private bool ImplCaseArm(KurzType type, List<KurzType> below, int line)
    {
        if (type is InterfaceType face && below.OfType<ClassType>().FirstOrDefault(k => implBlocks.ContainsKey((k.Symbol, face.Symbol))) is { } byBlock)
        {
            NotSupported(line, $"an arm of `{face}` over the case `{byBlock}`, which implements it by an `impl` block, where what such an arm takes stands open (C4, §14)");
            return true;
        }

        return false;
    }

    /// <summary>C9: what an arm may name beside a type and <c>else</c>: a literal, with its sign where it is a number (L17), and <c>null</c>, the case of a nullable value (N1, C9; section 4).</summary>
    private static bool IsLiteralPattern(Expression e) => Unwrap(e) switch
    {
        IntegerLiteral or RealLiteral or UnitLiteral or CharLiteral or BoolLiteral or NullLiteral => true,
        StringLiteral s => s.IsPlain,
        UnaryExpression { Operator: TokenKind.Minus, Operand: IntegerLiteral or RealLiteral or UnitLiteral } => true,
        _ => false,
    };

    /// <summary>D12: an arm's value of an enum, <c>Plan.Free</c>, the type's name and one of its members.</summary>
    private bool IsEnumValuePattern(Expression e) =>
        Unwrap(e) is MemberAccess { Conditional: false } m && (AsItsType(m.Target, m.Member) is { } type ? enums.ContainsKey(type.Name) // K7: a field `Plan` beside its type
            : m.Target is NameExpression n && enums.ContainsKey(n.Name) && Lookup(n.Name).Variable is null);

    /// <summary>D12: whether the arms name every value of the enum, inside a union too (section 4).</summary>
    private static bool EveryValueNamed(EnumType e, List<(KurzType Type, Constant Value)> literals) =>
        Enumerable.Range(0, e.Symbol.Values.Count).All(i => literals.Any(l => Types.Same(l.Type, e) && l.Value is EnumConstant { Index: var named } && named == i));

    /// <summary>O8, C9: every case is covered by an arm of its type or a base's, for <c>bool</c> by the arms of both its literals, for an enum by the arms of all its values (D12), for <c>null</c> by its arm (N1), and for a <c>closed</c> type by the arms of its direct descendants (K21).</summary>
    private bool Covers(List<KurzType> cases, List<KurzType> covered, List<(KurzType Type, Constant Value)> literals) =>
        cases.Count > 0 && cases.All(c => CaseCovered(c, covered, literals));

    /// <summary>O8, C9: whether the arms cover the one case <paramref name="c"/>, as <see cref="Covers"/> reads every case.</summary>
    private bool CaseCovered(KurzType c, List<KurzType> covered, List<(KurzType Type, Constant Value)> literals) =>
        covered.Any(t => IsCaseOf(c, t)) || (c is PrimitiveType { Kind: Primitive.Bool } && literals.Count(l => l.Value is BoolConstant) == 2) || (c is EnumType e && EveryValueNamed(e, literals))
            || (c is NullType && literals.Any(l => l.Value is NullConstant)) || ClosedCovered(c, covered);

    /// <summary>
    /// O8, C9: the text of <c>match-not-exhaustive</c>, which names up to three of the cases no arm takes as an arm writes them, and counts
    /// the others, as Rust's E0004 (issue K1415). Arms that name some values of a type with no list of them, an <c>int</c>'s, leave the others to <c>else</c>.
    /// </summary>
    private string MissingArms(List<KurzType> cases, List<KurzType> covered, List<(KurzType Type, Constant Value)> literals)
    {
        var left = cases.Where(c => !CaseCovered(c, covered, literals)).ToList();
        if (cases.Count == 1 && literals.Count > 0 && cases[0] is not (EnumType or PrimitiveType { Kind: Primitive.Bool }))
        {
            return $"the arms name some values of `{cases[0]}`, and none takes the others: end the `match` in `else` (O8, C9)";
        }

        var arms = left.Select(c => LeftOf(c, cases.Count == 1, covered, literals)).ToList();
        var names = arms.SelectMany(a => a.Names).Distinct().Select(n => $"`{n}`").ToList();
        var listed = names.Count switch
        {
            1 => names[0],
            2 or 3 => $"{string.Join(", ", names[..^1])} and {names[^1]}",
            _ => $"{string.Join(", ", names[..3])} and {names.Count - 3} more",
        };
        var write = arms.SelectMany(a => a.Open).FirstOrDefault() is { } open ? $", and no arm takes every `{open}`: write `else`" : $": write {(names.Count == 1 ? "one" : "them")}, or `else`";
        return $"the `match` has no arm for {listed}{write} (O8, C9)";
    }

    /// <summary>
    /// The arms that would take what is left of a case (<see cref="MissingArms"/>): the values of an enum and of <c>bool</c> and the direct
    /// descendants of a <c>closed</c> type (K21), where it is the one case of the subject or an arm takes one of them or something under one, or
    /// else its type; the generic types among them, of which no arm takes every instance (T19); and whether an arm takes something of the case.
    /// </summary>
    private (List<string> Names, List<string> Open, bool Taken) LeftOf(KurzType c, bool alone, List<KurzType> covered, List<(KurzType Type, Constant Value)> literals)
    {
        var named = literals.Where(l => Types.Same(l.Type, c)).Select(l => l.Value).ToList();
        List<string> names = [], open = [];
        var taken = named.Count > 0;
        if (c is EnumType e)
        {
            names.AddRange(Enumerable.Range(0, e.Symbol.Values.Count).Where(i => !named.Any(v => v is EnumConstant { Index: var at } && at == i)).Select(i => $"{c}.{e.Symbol.Values[i]}"));
        }
        else if (c is PrimitiveType { Kind: Primitive.Bool })
        {
            bool[] both = [true, false];
            names.AddRange(both.Where(b => !named.Any(v => v is BoolConstant { Value: var given } && given == b)).Select(b => b ? "true" : "false"));
        }
        else
        {
            foreach (var below in model.DirectDescendants(c) ?? [])
            {
                if (CaseCovered(below, covered, literals))
                {
                    taken = true;
                    continue;
                }

                var inner = LeftOf(below, false, covered, literals);
                names.AddRange(inner.Names);
                open.AddRange(below is DataType { Symbol.TypeParameters.Count: > 0 } ? [$"{below}"] : inner.Open);
                taken |= inner.Taken;
            }
        }

        return names.Count > 0 && (alone || taken) ? (names, open, taken) : ([$"{c}"], [], taken);
    }

    /// <summary> K21 with O8: whether the arms cover the <c>closed</c> type <paramref name="c"/> through its direct descendants, each by an
    /// arm of its type or a base's, or, where it is <c>closed</c> too, through its own, as C# 15 reads an arm for each direct descendant of
    /// a closed class; a type that is not <c>closed</c> is covered by no arm of a type derived from it (§5).
    /// </summary>
    private bool ClosedCovered(KurzType c, List<KurzType> covered) =>
        model.DirectDescendants(c) is { } below && below.All(d => covered.Any(t => IsCaseOf(d, t)) || ClosedCovered(d, covered));

    /// <summary>
    /// K21: a value made of a <c>closed</c> class or <c>data</c> type itself, by its name, a call of it or <c>T.Make</c>, is
    /// <c>closed-made</c>, as C# 15 makes a closed class abstract and refuses an instance of it (CS0144), so that the arms of its direct
    /// descendants take every value of it; the arguments of <paramref name="call"/> are checked loosely. True where it is refused.
    /// </summary>
    private bool ClosedMade(string name, bool closed, CallExpression? call, int line = 0)
    {
        if (!closed)
        {
            return false;
        }

        Report(ErrorIds.ClosedMade, call?.Line ?? line, $"`{name}` is `closed`, so a value of it is made by a type derived from it (K21)");
        if (call is not null)
        {
            CheckArgumentsLoosely(call);
        }

        return true;
    }

    /// <summary>
    /// C9: the type the arms of a <c>match</c> expression share, or the one written or expected around it; an arm of another type is
    /// reported at that arm (E1). C11 holds the values of a <c>loop</c>'s <c>break</c>s to the same rule (<paramref name="breaks"/>).
    /// <paramref name="form"/> is what <see cref="FormOf"/> gives for the <c>match</c> or the <c>loop</c>.
    /// </summary>
    private KurzType ArmsType(object form, List<(KurzType Type, int Line)> armTypes, KurzType? expected, bool breaks = false)
    {
        if (armTypes.Count == 0 || armTypes.Any(a => Types.IsError(a.Type)))
        {
            return Types.Error;
        }

        if (expected is not null && !Types.IsError(expected))
        {
            foreach (var (type, armLine) in armTypes)
            {
                if (!Types.Assignable(type, expected))
                {
                    ReportMismatch(type, expected, armLine, breaks
                        ? $"the `break` gives {Types.A(type)} where {Types.A(expected)} is required"
                        : $"the arm is {Types.A(type)} where {Types.A(expected)} is required", breaks ? "C11" : "C9");
                }
            }

            return expected;
        }

        var first = armTypes[0].Type;
        foreach (var (type, armLine) in armTypes)
        {
            if (!Types.Same(type, first))
            {
                ReportApart(form, armLine, breaks
                    ? $"the `break` gives {Types.A(type)} where the breaks before it give `{first}`: the breaks of a `loop` give one type (C11)"
                    : $"the arm is {Types.A(type)} where the arms above are `{first}`: the arms of a `match` used as a value have one type (C9)");
                return Types.Error;
            }
        }

        return first;
    }

    /// <summary>
    /// C11: <c>loop { ... }</c>, read as a <c>while true</c> is (<see cref="CheckLoop(Expression?, Block, Action?, bool, KurzType?, out LoopExits)"/>),
    /// its type the one type of its <c>break</c>s' values, as the arms of a <c>match</c> used as a value have one (C9); a <c>break</c> with
    /// no value beside them is <c>break-value</c>, and a loop that gives no value where one stands is the error a call with a <c>void</c>
    /// success is there (O10). Returns its type, <c>void</c> where it gives none as a <paramref name="statement"/>, and whether it can end.
    /// </summary>
    private (Typed Type, bool Ends) CheckLoopExpression(LoopExpression l, KurzType? expected, bool statement)
    {
        CheckLabel(l.Label, l.Line); // C12
        var ends = CheckLoop(null, l.Body, round: null, endless: true, expected: statement ? null : expected, out var exits, dropped: statement, label: l.Label, text: TakeText(l));
        loopExits[l] = exits;
        if (exits.Reported)
        {
            return (Typed.Error, ends);
        }

        if (exits.Values.Count == 0)
        {
            if (!statement)
            {
                Report(ErrorIds.Syntax, l.Line, "a `loop` none of whose breaks gives a value, used as a value (C11, O10)");
                return (Typed.Error, ends);
            }

            return (new Typed(Types.Void), ends);
        }

        foreach (var bare in exits.Bare.Distinct()) // C12: a `break outer` in a loop inside, met by each reading of that loop's body (N3), is one `break`
        {
            Report(ErrorIds.BreakValue, bare, "a `break` with no value in a `loop` whose other breaks give one: each `break` of it gives a value (C11)");
        }

        var type = ArmsType(l, exits.Values, statement ? null : expected, breaks: true);
        return (exits.Bare.Count > 0 ? Typed.Error : new Typed(type), ends);
    }

    /// <summary> C12: a label that a loop around it carries already, in the function or the lambda being read, is <c>duplicate-label</c>,
    /// as C#'s CS0158 refuses a label that one of a scope around it has (assumed); a loop around a lambda is none
    /// of the lambda's, as for a <c>break</c> (C7). A label that shares its name with a variable in scope or a function is
    /// <c>label-shares-name</c> at the label, so that <c>break outer - 1</c> reads one way (record section 8).
    /// </summary>
    private void CheckLabel(string? label, int line)
    {
        if (label is not null && frame.Loops.Any(l => l.Label == label))
        {
            Report(ErrorIds.DuplicateLabel, line, $"a loop around this one carries the label `{label}` already (C12)");
        }
        else if (label is not null && (Lookup(label, capture: false).Variable is not null || functions.ContainsKey(label)))
        {
            var what = functions.ContainsKey(label) ? "function" : "variable";
            Report(ErrorIds.LabelSharesName, line, $"the label `{label}` shares its name with a {what}, so that `break {label} - 1` would read two ways: give the label a name of its own (C12)");
        }
    }

    /// <summary>
    /// C7, C12: the loop a <c>break</c> or a <c>continue</c> leaves or goes on with, among the loops around it in the function or the lambda
    /// being read: the innermost, or the one that carries <paramref name="label"/>; null where none carries it, <c>unknown-label</c>, and
    /// where the jump leaves a loop over <c>T.Fields</c>, which is unrolled, <c>not supported</c> (T33). The model keeps how many loops the
    /// jump crosses, which the emitter reads.
    /// </summary>
    private LoopExits? Jumped(Statement jump, string? label, string word)
    {
        var at = label is null ? frame.Loops.Count - 1 : frame.Loops.FindLastIndex(l => l.Label == label);
        if (at < 0)
        {
            Report(ErrorIds.UnknownLabel, jump.Line, $"`{word} {label}` names a label that no loop around it carries (C12)");
            return null;
        }

        if (frame.Loops.Skip(at).Any(l => l.Unrolled))
        {
            NotSupported(jump.Line, $"`{word}` in a loop over `T.Fields` or `T.Cases`, which is unrolled (T33)");
            return null;
        }

        model.RecordJumpDepth(jump, frame.Loops.Count - 1 - at);
        return frame.Loops[at];
    }

    /// <summary> C11: the value of <c>break v</c>, checked against what is written or expected around the <c>loop</c> it leaves, <paramref
    /// name="loop"/>; a <c>break v</c> that leaves a <c>while</c> or a <c>for</c> is <c>break-value</c>, as Rust's E0571 is, and a value of no
    /// type, a call with a <c>void</c> success, is O10's error where the <c>loop</c> stands as a value; where it stands as a statement, which
    /// drops its value, such a call, an <c>attempt</c> or an <c>else</c> after one is read as a statement and gives the loop no value, as an
    /// arm of <c>else</c> with a <c>void</c> success is a statement (O10), so that <c>retry</c>'s template takes a body with no value (C11,
    /// J14; record section 9). The <c>else</c> so read follows a call or an <c>attempt</c>, and a <c>Crashed</c>
    /// that such an <c>attempt</c> leaves with no <c>else</c> stays a case no arm lists, at the <c>break</c>, where the code around the
    /// <c>loop</c> does not pass it on (O9, O3, O1, O2; assumed beyond the top level and a <c>void</c> function: the build's reading). A
    /// <c>break</c> with no value in a <c>loop</c> is kept for the loop to read.
    /// </summary>
    private void CheckBreakValue(BreakStatement b, LoopExits loop)
    {
        if (b.Value is null)
        {
            if (loop.Valued)
            {
                loop.Bare.Add(b.Line);
            }

            return;
        }

        if (!loop.Valued)
        {
            Report(ErrorIds.BreakValue, b.Line, "`break` with a value leaves a `loop` alone: a `while` or a `for` gives no value (C11)");
            CheckExpression(b.Value, null); // its names are read all the same (E1)
            return;
        }

        if (loop.Dropped && Unwrap(b.Value) is CallExpression or AttemptExpression or ElseExpression)
        {
            var whole = CheckWhole(b.Value, () => Unwrap(b.Value) switch
            {
                CallExpression c => CheckCall(c, null, keepCases: false),
                AttemptExpression a => CheckAttempt(a, null, keepCases: false),
                _ => CheckElse((ElseExpression)Unwrap(b.Value), isStatement: true, expected: null),
            });
            RecordThrough(b.Value, whole);
            if (whole.IsError)
            {
                loop.Reported = true;
            }
            else if (!Types.IsVoid(whole.Type))
            {
                loop.Values.Add((whole.Type, b.Line));
                loop.Given.Add(b.Value);
                loop.Regions = loop.Regions.Union(RegionOf(b.Value));
            }

            return;
        }

        GiveText(b.Value, loop.Text); // T19, T33 (issue K1095)
        var t = CheckExpression(b.Value, loop.Expected, keepCases: Types.KeepsCases(loop.Expected));
        if (Types.IsVoid(t.Type))
        {
            Report(ErrorIds.Syntax, b.Line, "a call with a `void` success used as a value (O10)");
            loop.Reported = true;
        }
        else if (t.IsError)
        {
            loop.Reported = true;
        }
        else
        {
            loop.Values.Add((t.Type, b.Line));
            loop.Given.Add(b.Value);
            loop.Regions = loop.Regions.Union(RegionOf(b.Value)); // U12: read where the `break` stands, with the tags its variables hold there
        }
    }

    /// <summary>
    /// O5: <c>call else { Case => ... }</c> handles the listed cases at the call. An arm recovers with a
    /// value of the success type, returns another case from the calling function, or throws; with a
    /// <c>void</c> success (O10) an arm is a statement. A case not listed propagates (O2, O3, O9).
    /// </summary>
    private Typed CheckElse(ElseExpression e, bool isStatement, KurzType? expected)
    {
        if (Unwrap(e.Call) is AttemptExpression attempt)
        {
            return CheckAttemptElse(e, attempt, isStatement, expected);
        }

        if (e.Call is not CallExpression call)
        {
            // O5 gives the postfix `else` to a call, and the parser reads it after a call only, so that after anything else it is the parser's
            // `syntax` (E4; the reading in compiler/README.md); a tree built another way gets the same id here
            Report(ErrorIds.Syntax, e.Line, "`else` follows a call (O5)");
            CheckExpression(e.Call, null);
            CheckArmsLoosely(e.Arms);
            return Typed.Error;
        }

        var result = CallResult(call, expected);
        Ran(call); // N9: before the arms, which run behind it
        model.RecordType(call, result); // the call's whole result: the arms take its cases after the success (O5)
        if (result.IsError)
        {
            CheckArmsLoosely(e.Arms);
            return Typed.Error;
        }

        var outcomes = Types.Outcomes(result.Type); // N8: a `T?` is no outcome list; D23: nor is a named union
        var success = outcomes?.Success ?? result.Type;
        CheckElseArms(e.Arms, success, [.. outcomes?.Others ?? []], e.Line, e.Line, "a call with no case beside its success (O5, C4)", "the call can return beside its success (O5, T1)", e.Call); // `e.Line` is the `else` keyword's

        if (!isStatement && Types.IsVoid(success))
        {
            Report(ErrorIds.Syntax, e.Line, "a call with a `void` success used as a value (O10)");
            return Typed.Error;
        }

        return new Typed(success);
    }

    /// <summary> U46, O5: <c>attempt { ... } else { Crashed c =&gt; ... }</c>, the arms over the cases of the <c>attempt</c>'s whole value
    /// beside its block's value, as after a call (assumed: T18), in which <c>Crashed</c> written with no type arguments names the
    /// <c>Crashed</c> case, as the record's sample of section 6 writes it (assumed: a reading of the build, proposed). The
    /// arms are the code of the function around the <c>attempt</c>, whose <c>Reason</c> the reading before found (<see
    /// cref="AttemptResult"/>): what they report is dropped at the first reading, and at each reading after it an error among it stands with
    /// the errors of the blocks of <c>on crash</c>, as theirs (<see cref="CheckCrashBlock"/>).
    /// </summary>
    private Typed CheckAttemptElse(ElseExpression e, AttemptExpression attempt, bool isStatement, KurzType? expected)
    {
        var result = AttemptResult(attempt, expected);
        RecordThrough(e.Call, result); // the whole value: the arms take its cases after the success (O5)
        if (result.IsError)
        {
            CheckArmsLoosely(e.Arms, afterAttempt: true);
            return Typed.Error;
        }

        var union = (UnionType)result.Type;
        var success = union.Cases[0];
        Push();
        CheckElseArms(e.Arms, success, union.Cases.Skip(1).ToList(), e.Line, e.Line, "an `attempt` (U46, O5)", "the `attempt` can give beside its block's value (U46, O5)", e.Call, (DataType)union.Cases[^1]);
        var popped = Pop(commit: reasons is not null && !quietBlocks);
        if (reasons is not null && !quietBlocks && popped.Any(d => d.IsError))
        {
            blockErrors.UnionWith(popped.Where(d => d.IsError));
            erringAttempts.Add(attempt);
        }

        if (!isStatement && Types.IsVoid(success))
        {
            Report(ErrorIds.Syntax, e.Line, "an `attempt` whose block gives no value, used as a value (U46, O10)");
            return Typed.Error;
        }

        return new Typed(success);
    }

    /// <summary> O5: the arms of an <c>else</c> over the cases of <paramref name="rest"/>, beside the success, of a call or of a loop's
    /// collection (S16); a case no arm handles leaves the function at <paramref name="line"/> (O2, O3, O9). An <c>else</c> with no arms
    /// where there is no case, after what <paramref name="after"/> names, is <c>unreachable-arm</c> at <paramref name="elseLine"/>, as
    /// an <c>else =&gt;</c> arm there is (section 5). An arm of a type that is none of the cases is <c>type-mismatch</c>, "is no case"
    /// followed by <paramref name="wrong"/>, which names the call (O5) or the loop (S16). After an <c>attempt</c>, an arm's
    /// <c>Crashed</c> with no type arguments names its case <paramref name="crashed"/> (U46).
    /// </summary>
    private void CheckElseArms(IReadOnlyList<MatchArm> arms, KurzType success, List<KurzType> rest, int line, int elseLine, string after, string wrong, Expression? subject = null, DataType? crashed = null)
    {
        if (arms.Count == 0 && rest.Count == 0)
        {
            Report(ErrorIds.UnreachableArm, elseLine, $"an `else` with no arms after {after}");
            return;
        }

        var handled = new List<KurzType>();
        var hasElse = false;
        var armWrong = false;
        var elseTakesVoid = false; // O7: the arm `else` takes a `void` case no arm before it handled, whose bare `throw` has no value (issue K650)
        var start = frame.Known; // N3: the success goes on with what held after the call, an arm with that too, and after both holds what each keeps
        var reaching = new List<ImmutableHashSet<NullPath>> { start };
        var startMoves = frame.Moves; // U12: each arm is a branch
        var movesReaching = new List<MoveState> { startMoves };
        GiveArms(arms, subject is not null && View(subject) is { } whole ? SuccessOf(whole) ?? whole : null); // T19, T33 (issue K1095): the success, which an arm gives (O5)
        foreach (var arm in arms)
        {
            PushScope();
            frame.Known = start;
            frame.Moves = startMoves;
            var reached = reaching.Count;
            var left = rest.Where(c => !Handled(c, handled)).ToList();
            switch (arm.Pattern)
            {
                case ElsePattern ep:
                    if (rest.All(c => Handled(c, handled)))
                    {
                        Report(ErrorIds.UnreachableArm, arm.Line, "`else` after arms that handle every case (O5, C4)"); // a call with no case beside its success among them
                    }

                    hasElse = true;
                    elseTakesVoid = rest.Any(c => Types.IsVoid(c) && !handled.Any(h => IsCaseOf(c, h)));
                    if (ep.Binding is not null)
                    {
                        // read as an arm of `match` (O5): `else v` binds the cases no arm before it handled
                        DeclareElseName(ep, rest.Where(c => !Handled(c, handled)).ToList(), arm.Line, subject: subject);
                        if (subject is not null)
                        {
                            BindRegion(model.DeclarationOf(ep), subject, ep); // U12, section 6: "An `else` binding joins the region of the call it takes a case of" (assumed: the checker's readings), as the name of an arm's type joins it
                        }
                    }

                    break;
                case TypePattern tp:
                    {
                        var type = crashed is not null && tp.Type is NamedType { Name: "Crashed", TypeArguments.Count: 0 } ? crashed : Resolve(tp.Type);
                        model.RecordPattern(tp, type);
                        if (Types.IsError(type))
                        {
                            armWrong = true; // the type carries its own diagnostic, and which case the arm meant is unknown (E1)
                        }
                        else
                        {
                            var (namesCase, below) = ArmOver(type, rest); // read as an arm of `match` (section 5)
                            if (ImplCaseArm(type, below, arm.Line))
                            {
                                armWrong = true; // said at the arm, which carries the one diagnostic (E1)
                            }
                            else if (!namesCase && below.Count == 0)
                            {
                                Report(ErrorIds.TypeMismatch, arm.Line, $"`{type}` is no case {wrong}{WhyAbsent(subject, type)}");
                                armWrong = true;
                            }
                            else if (handled.Any(h => IsCaseOf(type, h)) || ClosedCovered(type, handled) || (!namesCase && below.All(c => Handled(c, handled))))
                            {
                                // as an arm of `match`: also an arm whose type an earlier arm's type subsumes, and an arm of a `closed` type whose
                                // direct descendants the arms above handle (K21)
                                Report(ErrorIds.UnreachableArm, arm.Line, !handled.Any(h => IsCaseOf(type, h)) && ClosedCovered(type, handled)
                                    ? model.DirectDescendants(type) is [] ? $"no type derives from the `closed` `{type}`, so no value reaches its arm (O5, C4, K21)" : $"the arms above handle every direct descendant of the `closed` `{type}` (O5, C4, K21)"
                                    : namesCase || !below.All(c => Handled(c, handled)) ? $"an earlier arm handles `{type}` (O5, C4)"
                                    : below.Any(c => c is InterfaceType) ? $"the arms above handle every case of the call that `{type}` covers or tests (O5, C4, K6)"
                                    : $"the arms above handle every case of the call that {(type is InterfaceType ? "implements" : "derives from")} `{type}` (O5, C4, K6)");
                            }
                            else
                            {
                                handled.Add(type);
                            }
                        }

                        if (tp.Binding is not null)
                        {
                            DeclareArmName(tp, type, arm.Line);
                            if (subject is not null)
                            {
                                BindRegion(model.DeclarationOf(tp), subject, tp); // U12 (assumed): a binding joins the region of the call it takes a case of, as a `match` binding joins its subject's
                            }
                        }

                        break;
                    }

                case ValuePattern vp:
                    // O5 gives an arm of `else` a case type: a value there is text no rule gives a meaning, E4's `syntax` (the reading in
                    // compiler/README.md), the one error of a `null` there (E1)
                    Report(ErrorIds.Syntax, arm.Line, "an arm of `else` names a case type (O5)");
                    CheckExpression(vp.Value, Untyped(vp.Value));
                    armWrong = true;
                    break;
                default:
                    throw new InvalidOperationException(arm.Pattern.GetType().Name);
            }

            // O7: what a bare `throw` throws in an arm without a name: the case of the arm's type, or after `else` what the emitter's `ElseArms` gives
            (List<KurzType> Reaching, List<KurzType> Thrown) cases = arm.Pattern switch
            {
                TypePattern tp => ([model.PatternTypeOf(tp)], []),
                ElsePattern => (left, Types.IsVoid(success) ? rest : rest.Any(Types.IsVoid) ? left : [success, .. rest]),
                _ => ([], []),
            };
            if (CheckElseArm(arm, success, arm.Pattern is ElsePattern && elseTakesVoid, cases) == Flow.Completes)
            {
                reaching.Add(frame.Known); // an arm that returns or throws reaches nothing after the call (N3)
            }

            PopScope();
            if (reaching.Count > reached)
            {
                movesReaching.Add(frame.Moves);
            }
        }

        frame.Known = Join(reaching, start);
        frame.Moves = MoveState.Join(movesReaching, startMoves);
        if (!hasElse && !armWrong)
        {
            // E1: an arm that names no case was reported at the arm; which case it meant is unknown, so no case is reported as unlisted
            // beside it, the one defect carrying the one error
            Propagate(rest.Where(c => !Handled(c, handled)), line);
        }
    }

    /// <summary>O5 with K21: whether the arms of an <c>else</c> handle the case <paramref name="c"/>, by an arm of its type or a base's, or, a <c>closed</c> type, by arms of its direct descendants, as an arm of <c>match</c> covers it.</summary>
    private bool Handled(KurzType c, List<KurzType> handled) => handled.Any(h => IsCaseOf(c, h)) || ClosedCovered(c, handled);

    /// <summary>C4 and O5: the name an arm binds, of its case's type. A name of the <c>void</c> case is F4's <c>syntax</c> at the arm, as C# refuses a
    /// variable of type <c>void</c> (CS1547), and the arm is written <c>void =&gt;</c>; the name is declared as an error, so that a read of it carries no
    /// second one (E1).</summary>
    private void DeclareArmName(TypePattern tp, KurzType type, int line)
    {
        if (Types.IsVoid(type))
        {
            Report(ErrorIds.Syntax, line, "`void` is no type of a name an arm binds: write `void =>` (F4)");
            type = Types.Error;
        }

        DeclareChecked(tp.Binding!, type, false, VariableKind.Binding, line, tp);
        ViewLocal(tp.Binding!, tp.Type, null); // T19, T33: `T v` in a copy, a value of `T`
    }

    /// <summary> C9 and O5: the name of <c>else v</c>, of the cases <paramref name="left"/> that no arm before it took, one case being that
    /// case, as an arm's <c>int i</c> binds its case, in a <c>match</c> and in a postfix <c>else</c> (section 5). A <c>void</c> among them,
    /// which no name holds, is <c>syntax</c> at the arm, as a call with a <c>void</c> success used as a value is (O10);
    /// where no case is left, the arm is <c>unreachable-arm</c> already. In both the name is declared as an error, so that a read of it carries
    /// no second one (E1). A nullable <paramref name="success"/> that no arm took a part of is one case of the name's type, as it is of the
    /// subject's (D9).
    /// </summary>
    private void DeclareElseName(ElsePattern ep, List<KurzType> left, int line, UnionType? success = null, Expression? subject = null)
    {
        KurzType type;
        if (left.Any(Types.IsVoid))
        {
            Report(ErrorIds.Syntax, line, "`else` here takes the `void` case, which holds no value for a name: write `else =>` (O10, C9)");
            type = Types.Error;
        }
        else
        {
            if (success is not null && success.Cases.All(c => left.Any(l => Types.Same(l, c))))
            {
                left = [success, .. left.Skip(success.Cases.Count)]; // D9: a success no arm took a part of is the one case it is
            }
            else if (left is [NullType, _, ..])
            {
                left = [.. left.Skip(1), left[0]]; // N1: the `null` of a success whose value an arm took makes what is left with it nullable
            }

            type = left.Count == 0 || left.Any(Types.IsError) ? Types.Error : left.Count == 1 ? left[0] : new UnionType(left);
        }

        DeclareChecked(ep.Binding!, type, false, VariableKind.Binding, line, ep);
        ViewElseName(ep.Binding!, subject);
    }

    /// <summary>The arms of an <c>else</c> after a call that did not type: what does not depend on the call's cases is still checked, with the success unknown (E1); after an <c>attempt</c>, <paramref name="afterAttempt"/>, an arm's <c>Crashed</c> with no type arguments names the case unknown too (U46).</summary>
    private void CheckArmsLoosely(IReadOnlyList<MatchArm> arms, bool afterAttempt = false)
    {
        foreach (var arm in arms)
        {
            PushScope();
            switch (arm.Pattern)
            {
                case TypePattern tp:
                    {
                        var type = afterAttempt && tp.Type is NamedType { Name: "Crashed", TypeArguments.Count: 0 } ? Types.Error : Resolve(tp.Type);
                        if (tp.Binding is not null)
                        {
                            DeclareArmName(tp, type, arm.Line);
                        }

                        break;
                    }

                case ValuePattern vp:
                    Report(ErrorIds.Syntax, arm.Line, "an arm of `else` names a case type (O5)");
                    CheckExpression(vp.Value, Untyped(vp.Value));
                    break;
                case ElsePattern { Binding: not null } ep:
                    DeclareElseName(ep, [Types.Error], arm.Line); // the cases left are unknown with the call's (E1)
                    break;
                default:
                    break;
            }

            CheckElseArm(arm, Types.Error);
            PopScope();
        }
    }

    /// <summary>O5: what the arm does (<see cref="CheckElseArmBody"/>), with the name its pattern binds as the one its bare <c>throw</c> reads (O7, U12);
    /// <paramref name="takesVoid"/> is an arm <c>else</c> that takes a <c>void</c> case, whose bare <c>throw</c> has no value either (O7, issue K650);
    /// <paramref name="cases"/> is what a bare <c>throw</c> in an arm without a name throws (<see cref="CheckBareThrow"/>).</summary>
    private Flow CheckElseArm(MatchArm arm, KurzType success, bool takesVoid = false, (List<KurzType> Reaching, List<KurzType> Thrown)? cases = null)
    {
        var (outer, outerVoid, outerElse, outerCases) = (elseArmName, elseArmVoid, elseArmTakesVoid, elseArmCases);
        elseArmName = arm.Pattern switch
        {
            TypePattern { Binding: not null } named => model.DeclarationOf(named),
            ElsePattern { Binding: not null } named => model.DeclarationOf(named), // issue K706: the name of `else v`, as an arm's type's name
            _ => null,
        };
        elseArmVoid = arm.Pattern is TypePattern { Type: Syntax.VoidType }; // the arm of a `void` case, whose bare `throw` has no value (O7)
        elseArmTakesVoid = takesVoid;
        elseArmCases = cases ?? ([], []);
        var flow = CheckElseArmBody(arm.Body, success);
        (elseArmName, elseArmVoid, elseArmTakesVoid, elseArmCases) = (outer, outerVoid, outerElse, outerCases);
        return flow;
    }

    /// <summary>
    /// O5: what an arm does; in a block, its last statement. With a success that is not <c>void</c> the
    /// arm recovers with a value, returns or throws; a last statement that does none of these and can
    /// complete leaves the call without a value, text no rule gives a meaning (E4). The bare <c>throw</c>
    /// of O7 stands in the arm's last statement, not in the statements before it. The arm ends where
    /// every path leaves it.
    /// </summary>
    private Flow CheckElseArmBody(Statement body, KurzType success)
    {
        var flow = Flow.Completes;
        var wasInElseArm = inElseArm;
        inElseArm = true;
        switch (body)
        {
            case ExpressionStatement es when !Types.IsVoid(success) && es.Expression is not MatchExpression { GivesValue: false }:
                {
                    // issue K709: a `match` that opens the arm and gives a value is the arm's value, as in an arm of a `match` used as a value
                    var t = CheckExpression(es.Expression, success, keepCases: Types.KeepsCases(success));
                    if (Types.IsVoid(t.Type) && !Types.IsError(success)) // after a call that did not type, the success may be `void`, and the arm a statement (O10, E1)
                    {
                        Report(ErrorIds.Syntax, es.Line, "a call with a `void` success used as a value (O10)");
                    }
                    else if (!t.IsError && !Types.IsError(success) && !Types.Assignable(t.Type, success))
                    {
                        ReportMismatch(t.Type, success, es.Line, $"the arm recovers with {Types.A(t.Type)} where the success is {Types.A(success)}", "O5");
                    }

                    break;
                }

            case Block { Parallel: false, Own: false } b:
                PushScope();
                if (b.Statements.Count == 0 && !Types.IsVoid(success) && !Types.IsError(success))
                {
                    Report(ErrorIds.Syntax, b.Line, "an arm of `else` recovers with a value of the success type, returns or throws; an empty block does none (O5)");
                }

                var refused = false;
                for (var i = 0; i < b.Statements.Count; i++)
                {
                    var before = refusals;
                    if (refused)
                    {
                        CountNamesRead(b.Statements[i]); // T37: behind a `const assert` that refused the copy, as in any block
                    }
                    else if (i == b.Statements.Count - 1)
                    {
                        if (CheckElseArmBody(b.Statements[i], success) == Flow.Ends)
                        {
                            flow = Flow.Ends;
                        }
                    }
                    else
                    {
                        inElseArm = false;
                        if (CheckStatement(b.Statements[i]) == Flow.Ends)
                        {
                            flow = Flow.Ends;
                            refused = refusals > before;
                        }

                        inElseArm = true;
                    }
                }

                PopScope();
                break;
            default:
                flow = CheckStatement(body);
                if (flow == Flow.Completes && !Types.IsVoid(success) && !Types.IsError(success))
                {
                    Report(ErrorIds.Syntax, body.Line, "an arm of `else` recovers with a value of the success type, returns or throws; a statement that completes does none (O5)");
                }

                break;
        }

        inElseArm = wasInElseArm;
        return flow;
    }
}
