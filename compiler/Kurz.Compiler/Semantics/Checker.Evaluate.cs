using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using Kurz.Compiler.Build;
using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary>
/// T37: a function that a <c>const assert</c>, the condition of a case (O12) or the condition of a count over a type's fields (D25) calls runs
/// while the program compiles, over the tree the checker read, as Rust runs a <c>const fn</c> and C++ a <c>constexpr</c> function (issue 67).
/// Its values are constants: whole numbers of every width, <c>bool</c>, <c>char</c>, <c>string</c>, the values of an <c>enum</c> and of a
/// <c>flags</c> type, <c>null</c> and lists of these. What the code that runs reaches counts, and not what its body holds beside that: a
/// <c>print</c> on a branch that is not taken is no error.
/// </summary>
public sealed partial class Checker
{
    /// <summary>
    /// T37: the steps one <c>const assert</c> takes at most: each statement, each round of a loop and each call is one, and a call or an expression
    /// that makes a text or a list takes one more for each 16 bytes or for each item it makes, and for each 16 bytes or items it reads.
    /// </summary>
    private const int EvaluatedSteps = 1_000_000;

    /// <summary>T37: how many calls stand inside one another at most while the program compiles.</summary>
    private const int EvaluatedCalls = 128;

    private enum BodyState
    {
        Reading,
        Read,
        Faulty,
    }

    /// <summary>The functions whose body was read, or is being read, and whether the reading found a fault in it: one with a fault is not run, and draws no second error (E1).</summary>
    private readonly Dictionary<FunctionSymbol, BodyState> bodies = new(ReferenceEqualityComparer.Instance);

    /// <summary>Set once every name and every signature of the file is known, from where on a body can be read before its turn.</summary>
    private bool bodiesReadable;

    /// <summary>The steps of the run under way.</summary>
    private long evaluatedSteps;

    /// <summary>
    /// T37, N9: reads what a <c>const assert</c>, a count or the condition of a case asks for. It runs while the program compiles, and nothing of it in
    /// the program, so that it ends nothing of what is known around it.
    /// </summary>
    private T WhileCompiling<T>(Func<T> read)
    {
        var (known, calls, code) = (frame.Known, callsRun, codeRun);
        var (ends, weak, changes) = (changeableEnds, weakEnds, changedPaths.Count);
        var value = read();
        (frame.Known, callsRun, codeRun) = (known, calls, code);
        (changeableEnds, weakEnds) = (ends, weak);
        changedPaths.RemoveRange(changes, changedPaths.Count - changes);
        return value;
    }

    /// <summary>Reads a body once, in its turn or before it, and keeps whether it has a fault.</summary>
    private void ReadBody(FunctionSymbol f, Action check)
    {
        if (!bodies.TryAdd(f, BodyState.Reading))
        {
            return; // code that runs while the program compiles called it before its turn
        }

        var start = diagnostics.Count;
        check();
        bodies[f] = modifiedFunctions.Contains(f) || diagnostics.FaultSince(start) ? BodyState.Faulty : BodyState.Read;
    }

    /// <summary>Reads the body of a function of this file before its turn; false for a function of another file's checker, which has no body here.</summary>
    private bool ReadFirst(FunctionSymbol f)
    {
        if (bodies.ContainsKey(f))
        {
            return true;
        }

        if (f.Owner is { } owner ? !classDeclared.Contains(owner) : !functions.Values.Any(list => list.Contains(f)))
        {
            return false;
        }

        Aside(() =>
        {
            if (f.Owner is null || f.IsGeneric)
            {
                CheckGeneric(f);
            }
            else
            {
                ReadBody(f, () => CheckMethodBody(f));
            }
        });
        return true;
    }

    /// <summary>
    /// Runs a reading of another body in the middle of the one being read: everything that says where that one stands is set aside, as it is at the
    /// start of a body, and comes back after it. What the reading reports goes to the file's own list, since the list open around it may be dropped.
    /// </summary>
    private void Aside(Action read)
    {
        var lists = sinks.Reverse().ToList();
        var drops = dropped.Reverse().ToList();
        Action[] backs = [Emptied(activePasses), Emptied(droppedNames), Emptied(stores), Emptied(slotsAroundUses)];
        var (variables, changes, uses) = (declared.Count, changedPaths.Count, usesBound.ToList());
        var (ownRefusals, ownEnds, ownWeakEnds) = (refusals, changeableEnds, weakEnds);
        var (ownMaking, ownLeftOut, ownReadByUse) = (makingNames, leftOutSlots, readByUse);
        var (ownFrame, ownChecking, ownTypes, ownSteps, ownDepth, ownPlace) = (frame, checking, typeContext, evaluatedSteps, expressionDepth, place);
        var (ownArm, ownArmName, ownArmVoid, ownArmTakesVoid, ownArmCases) = (inElseArm, elseArmName, elseArmVoid, elseArmTakesVoid, elseArmCases);
        var (ownSource, ownReal, ownRaw, ownInitializing, ownFieldsLoop) = (loopSource, realKeepsOwnType, rawDepth, initializing, fieldsLoopDepth);
        var (ownSending, ownSpawning, ownResult, ownReading, ownOnText, ownPick) = (sending, spawning, resultOf, reading, onText, pickReads);
        var (ownEnded, ownWeakEnded, ownCalls, ownCode) = (endedBy, weakEndedBy, callsRun, codeRun);
        var (ownParallel, ownItem, ownTables, ownClause) = (parallel, queryItem, queriesTables, clauseAround);
        var (ownConstant, ownState, ownCache, ownItems, ownHeld) = (readingConstant, stateRead, readingCacheValue, readItems, heldItems);
        sinks.Clear();
        dropped.Clear();
        usesBound.Clear();
        (makingNames, leftOutSlots, readByUse) = (null, null, null);
        (checking, typeContext, expressionDepth, place) = (null, null, 0, default);
        (inElseArm, elseArmName, elseArmVoid, elseArmTakesVoid, elseArmCases) = (false, null, false, false, ([], []));
        (loopSource, realKeepsOwnType, rawDepth, initializing, fieldsLoopDepth) = (null, false, 0, null, 0);
        (sending, spawning, resultOf, reading, onText, pickReads) = (null, null, null, null, null, null);
        (endedBy, weakEndedBy) = (null, null);
        (parallel, queryItem, queriesTables, clauseAround) = (null, null, null, null);
        (readingConstant, stateRead, readingCacheValue, readItems, heldItems) = (false, false, false, null, null);
        read();
        (readingConstant, stateRead, readingCacheValue, readItems, heldItems) = (ownConstant, ownState, ownCache, ownItems, ownHeld);
        (parallel, queryItem, queriesTables, clauseAround) = (ownParallel, ownItem, ownTables, ownClause);
        (endedBy, weakEndedBy, callsRun, codeRun) = (ownEnded, ownWeakEnded, ownCalls, ownCode);
        (sending, spawning, resultOf, reading, onText, pickReads) = (ownSending, ownSpawning, ownResult, ownReading, ownOnText, ownPick);
        (loopSource, realKeepsOwnType, rawDepth, initializing, fieldsLoopDepth) = (ownSource, ownReal, ownRaw, ownInitializing, ownFieldsLoop);
        (inElseArm, elseArmName, elseArmVoid, elseArmTakesVoid, elseArmCases) = (ownArm, ownArmName, ownArmVoid, ownArmTakesVoid, ownArmCases);
        (frame, checking, typeContext, evaluatedSteps, expressionDepth, place) = (ownFrame, ownChecking, ownTypes, ownSteps, ownDepth, ownPlace);
        (makingNames, leftOutSlots, readByUse) = (ownMaking, ownLeftOut, ownReadByUse);
        (refusals, changeableEnds, weakEnds) = (ownRefusals, ownEnds, ownWeakEnds); // T37, N9: what ended in the body read ended nothing around the call
        declared.RemoveRange(variables, declared.Count - variables); // a loop around the code counts the variables of its own rounds (V7)
        changedPaths.RemoveRange(changes, changedPaths.Count - changes);
        Array.ForEach(backs, back => back());
        uses.ForEach(u => usesBound.Add(u.Key, u.Value));
        lists.ForEach(sinks.Push);
        drops.ForEach(dropped.Push);
    }

    /// <summary>Empties a list of what stands around the code being read, and gives what puts its items back.</summary>
    private static Action Emptied<T>(List<T> list)
    {
        var items = list.ToList();
        list.Clear();
        return () =>
        {
            list.Clear();
            list.AddRange(items);
        };
    }

    /// <summary>
    /// The value of an expression the checker typed and folded no constant of, run while the program compiles; null where it has none, which was
    /// reported: at <paramref name="line"/> as <c>const-assert-failed</c> what runs in a program alone, a fault and the two bounds, and as
    /// <c>not supported</c> what the build does not evaluate; <paramref name="beyond"/> reports a part of the expression itself. Null without a
    /// report where the code is a template or the text of generic code, whose uses and copies ask again, and where a function it calls has a fault of its own (E1).
    /// </summary>
    private Typed? Evaluated(Expression part, string whole, int line, Action beyond)
    {
        if (standingIn is not null)
        {
            return null;
        }

        if (!bodiesReadable)
        {
            beyond();
            return null;
        }

        var steps = evaluatedSteps;
        evaluatedSteps = 0; // each is a run of its own, one in a body read in the middle of another too
        try
        {
            return new Evaluation(this).Value(part);
        }
        catch (EvaluationEnds e)
        {
            var (at, front) = (line, string.Empty); // where a condition that is false is told
            if (CurrentCopy() is { } copy)
            {
                whole = $"{whole} in `{copy.Symbol.FullName}`";
                (at, front) = (copy.Outermost.Origin.Line, $"`{copy.Outermost.Symbol.FullName}`: ");
            }

            var where = e.Function is null ? "" : $" in `{e.Function}` at {Lined(e.Line)}";
            switch (e.Why)
            {
                case Ended.Unread when e.Function is null:
                    beyond();
                    break;
                case Ended.Unread:
                    NotSupported(line, $"{e.Text}{where}, which {whole} runs: the build does not evaluate it while the program compiles (T37)");
                    break;
                case Ended.Refused:
                    Report(ErrorIds.ConstAssertFailed, at, $"{front}{whole} runs {e.Text}{where}, which has no result while the program compiles (T37)");
                    break;
                case Ended.Fault:
                    Report(ErrorIds.ConstAssertFailed, at, $"{front}{whole} ends with {e.Text}{where} (T37)");
                    break;
                case Ended.Bound:
                    Report(ErrorIds.ConstAssertFailed, at, $"{front}{whole} takes {e.Text}{where} while the program compiles (T37)");
                    break;
                default:
                    break;
            }

            return null;
        }
        finally
        {
            evaluatedSteps = steps;
        }
    }

    /// <summary>Why an evaluation ended without a value.</summary>
    private enum Ended
    {
        /// <summary>It reached what only a program that runs has: a call that prints, a file, state, a C function.</summary>
        Refused,

        /// <summary>It reached what could run while the program compiles and the build does not evaluate.</summary>
        Unread,

        /// <summary>It raised a run-time error or threw a value.</summary>
        Fault,

        /// <summary>It went past the bound of the steps or of the calls inside one another.</summary>
        Bound,

        /// <summary>What it reached was reported.</summary>
        Dropped,
    }

    private sealed class EvaluationEnds(Ended why, string text, int line, string? function) : Exception(text)
    {
        public Ended Why { get; } = why;

        public string Text { get; } = text;

        public int Line { get; } = line;

        /// <summary>The name of the function that ran, null where the expression itself did.</summary>
        public string? Function { get; } = function;
    }

    /// <summary>A <c>return</c>, a <c>break</c> or a <c>continue</c> inside an expression, which an arm of a <c>match</c> holds (C9).</summary>
    private sealed class EvaluationLeaves(Left left) : Exception
    {
        public Left Left { get; } = left;
    }

    private enum Way
    {
        On,
        Break,
        Continue,
        Return,
    }

    /// <summary>How a statement was left: the way, the label a <c>break</c> or a <c>continue</c> names (C12), and the value a <c>return</c> or a <c>break</c> gives.</summary>
    private readonly record struct Left(Way Way, string? Label = null, Typed? Value = null);

    private sealed class Evaluation(Checker checker)
    {
        /// <summary>A call that runs: its function, null for the expression itself, the types of its type parameters, its copy (T33) and its variables.</summary>
        private sealed record Running(FunctionSymbol? Function, IReadOnlyDictionary<TypeParameterSymbol, KurzType> Map, Copy? Copy)
        {
            public Dictionary<VariableSymbol, Typed> Values { get; } = new(ReferenceEqualityComparer.Instance);
        }

        /// <summary>A variable, or an item of the list it holds, at the positions behind it (M12).</summary>
        private sealed record Place(VariableSymbol Variable, IReadOnlyList<(int At, int Line)> Path);

        private static readonly Typed Nothing = new(Types.Void);

        private readonly SemanticModel model = checker.model;

        /// <summary>The bytes of the texts read by position, so that a loop over <c>s.Bytes[i]</c> makes them once.</summary>
        private readonly Dictionary<string, byte[]> encoded = new(ReferenceEqualityComparer.Instance);

        private Running here = new(null, NoMap, checker.CurrentCopy());
        private int depth;

        private EvaluationEnds Ends(Ended why, string text, int line) => new(why, text, line, here.Function is { } f ? Named(f, here.Map) : null);

        /// <summary>A function with the types of its type parameters, as its copy is named.</summary>
        private static string Named(FunctionSymbol f, IReadOnlyDictionary<TypeParameterSymbol, KurzType> map) =>
            f.IsGeneric && f.TypeParameters.All(map.ContainsKey) ? f.WithArguments(p => map[p].Text) : f.FullName;

        private EvaluationEnds Unread(Expression e, string? what = null) => Ends(Ended.Unread, what ?? Named(e), e.Line);

        private EvaluationEnds Raised(string id, int line) => Ends(Ended.Fault, $"`{id}`", line);

        private static string Named(Expression e) => SourceOf(e) is { } text ? $"`{text}`" : e switch
        {
            LambdaExpression => "a lambda",
            WithExpression => "a `with`",
            ElseExpression => "an `else` after a call",
            SpawnExpression => "a `spawn`",
            AttemptExpression => "an `attempt`",
            MatchExpression => "a `match`",
            CallExpression => "a call",
            _ => "an expression",
        };

        private void Step(long count, int line)
        {
            checker.evaluatedSteps += count;
            if (checker.evaluatedSteps > EvaluatedSteps)
            {
                throw Ends(Ended.Bound, $"more than {EvaluatedSteps.ToString(CultureInfo.InvariantCulture)} steps", line);
            }
        }

        private KurzType Sub(KurzType type) => Types.Substitute(type, here.Map);

        private KurzType TypeOf(Expression e) => Sub(model.TypeOf(e).Type);

        // ---- expressions -------------------------------------------------------------------------

        /// <summary>The value of an expression, of the type it has itself.</summary>
        public Typed Value(Expression e)
        {
            e = Unwrap(e);
            if (model.TryTypeOf(e) is { Constant: { } known } typed && known is not MadeConstant)
            {
                return Held(e, typed with { Type = Sub(typed.Type) });
            }

            if (model.TryTypeOf(e) is { IsError: true })
            {
                throw Ends(Ended.Dropped, "", e.Line); // E1: said where it was read
            }

            if (checker.KnownOf(e) is { } read and not MadeConstant) // T33, D25: a member read after `?.` from an attribute, whose type is nullable
            {
                var type = Sub(model.TypeOf(e).Type);
                return read is NullConstant ? new Typed(Types.Null, read) : Held(e, new Typed(Types.NonNull(type) ?? type, read));
            }

            return Held(e, e switch
            {
                NullLiteral => new Typed(Types.Null, new NullConstant()),
                NameExpression n => Variable(n),
                StringLiteral s => Written(s),
                UnaryExpression u => Unary(u),
                BinaryExpression b => Binary(b),
                ConditionalExpression c => Side(c),
                MatchExpression m => Match(m),
                LoopExpression l => Loop(l),
                ListLiteral l => List(l),
                IndexExpression { Conditional: false } i => Item(i),
                MemberAccess { Conditional: false } m => Member(m),
                CallExpression { Within: null } c => Call(c),
                _ => throw Unread(e),
            });
        }

        /// <summary>The value, where it is of a kind the build evaluates (T37): no number with a fraction, no time, no value of a type of the program but an <c>enum</c>'s.</summary>
        private Typed Held(Expression e, Typed value) => value.Constant switch
        {
            null => value.Type is VoidType ? value : throw Unread(e),
            IntegerConstant => Types.IsInteger(value.Type) ? value : throw Unread(e, $"{Types.A(value.Type)}, {Named(e)}"),
            BoolConstant or CharConstant or StringConstant or NullConstant or EnumConstant or FlagsConstant or ListConstant => value,
            _ => throw Unread(e, $"{Types.A(value.Type)}, {Named(e)}"),
        };

        /// <summary>A value where one of <paramref name="target"/> is wanted: an integer widens (T28), and a nullable or a union holds the value of its case.</summary>
        private Typed Into(Typed value, KurzType target, int line)
        {
            target = Sub(target);
            if (value.IsError || Types.Same(value.Type, target) || (value.Constant is NullConstant && Types.NonNull(target) is not null))
            {
                return value;
            }

            if (target is UnionType union)
            {
                return union.Cases.Any(c => Types.Same(c, value.Type)) ? value
                    : union.Cases.FirstOrDefault(c => Types.Assignable(value.Type, c) || Holds(value, c)) is { } taken ? Into(value, taken, line)
                    : throw Ends(Ended.Unread, $"{Types.A(value.Type)} as {Types.A(target)}", line);
            }

            if (value.Constant is IntegerConstant && Types.IsInteger(target))
            {
                return Holds(value, target) ? value with { Type = target } : throw Raised(ErrorIds.Overflow, line);
            }

            return value.Constant is ListConstant { Items: var items } && target is ListType list && !Types.Same(list, value.Type)
                ? new Typed(target, new ListConstant([.. items.Select(i => Into(i, list.Element, line))]))
                : throw Ends(Ended.Unread, $"{Types.A(value.Type)} as {Types.A(target)}", line);
        }

        private static bool Holds(Typed value, KurzType target) => value.Constant is IntegerConstant i && Types.IsInteger(target) && Types.Fits(i.Value, target);

        /// <summary>A value of an expression in the type the checker gave the expression, which a side of a conditional or an arm takes.</summary>
        private Typed As(Expression e, Typed value) => value.Type is VoidType || model.TryTypeOf(e) is not { IsError: false } typed ? value : Into(value, typed.Type, e.Line);

        private Typed Variable(NameExpression n)
        {
            if (model.IsVariable(n))
            {
                var variable = model.VariableOf(n);
                if (here.Values.TryGetValue(variable, out var value))
                {
                    return value;
                }

                throw here.Function is null ? Unread(n) : Ends(Ended.Refused, $"a read of `{n.Name}`", n.Line); // state, which the program that runs holds (R13)
            }

            throw Unread(n);
        }

        private bool Condition(Expression e) => Value(e).Constant is BoolConstant b ? b.Value : throw Unread(e);

        private Typed Written(StringLiteral s)
        {
            var text = new StringBuilder();
            foreach (var segment in s.Segments)
            {
                switch (segment)
                {
                    case TextSegment t:
                        text.Append(t.Text);
                        break;
                    case HoleSegment { Format: { } format } hole:
                        throw Unread(hole.Expression, $"the format `{format}` of a hole"); // X13
                    case HoleSegment hole:
                        text.Append(Text(Value(hole.Expression)));
                        break;
                    default:
                        throw Unread(s);
                }
            }

            return Made(new Typed(Types.String, new StringConstant(text.ToString())), s.Line);
        }

        /// <summary>The text of a value (A2, A4): of a list, its items' between brackets.</summary>
        public static string Text(Typed value) => value.Constant switch
        {
            IntegerConstant i => i.Value.ToString(CultureInfo.InvariantCulture),
            BoolConstant b => b.Value ? "true" : "false",
            StringConstant s => s.Value,
            CharConstant c => char.ConvertFromUtf32(c.Value),
            NullConstant => "null",
            EnumConstant e when value.Type is EnumType type => type.Symbol.Values[e.Index],
            FlagsConstant f when value.Type is FlagsType type => type.Symbol.Text(f.Bits),
            ListConstant l => $"[{string.Join(", ", l.Items.Select(Text))}]",
            _ => throw new InvalidOperationException($"a value of {value.Type} while the program compiles"),
        };

        private Typed Unary(UnaryExpression u)
        {
            if (u.Operator is TokenKind.Star or TokenKind.Ampersand)
            {
                throw Unread(u); // R10
            }

            var operand = Value(u.Operand);
            return Folded(u, u.Line, () => checker.Unary(u, operand, IsLiteralOnly(u.Operand)));
        }

        private Typed Binary(BinaryExpression b)
        {
            switch (b.Operator)
            {
                case TokenKind.AmpersandAmpersand:
                    return Bool(Condition(b.Left) && Condition(b.Right));
                case TokenKind.BarBar:
                    return Bool(Condition(b.Left) || Condition(b.Right));
                case TokenKind.QuestionQuestion:
                    var left = Value(b.Left);
                    return As(b, left.Constant is NullConstant ? Value(b.Right) : left); // N4
                default:
                    var first = Value(b.Left);
                    return Operated(b, first, Value(b.Right));
            }
        }

        private static Typed Bool(bool value) => new(Types.Bool, new BoolConstant(value));

        /// <summary>An operator on two values, as the checker folds it on two constants; <c>b += 10</c> on a narrow target stays in the target's type (M12).</summary>
        private Typed Operated(BinaryExpression b, Typed left, Typed right)
        {
            var cls = ClassOf(b.Operator);
            if (cls == OperatorClass.Comparison)
            {
                Reads(b.Line, left);
                if (b.Operator is TokenKind.EqualEqual or TokenKind.NotEqual)
                {
                    return Bool(Equal(left, right) == (b.Operator == TokenKind.EqualEqual));
                }

                return Folded(b, b.Line, () => checker.Comparison(b, left, right));
            }

            var value = Folded(b, b.Line, () => checker.Operation(b, cls, left, right));
            if (!b.Compound || !Types.IsNarrow(left.Type) || value.Constant is not IntegerConstant { Value: var number })
            {
                return value;
            }

            return cls is OperatorClass.Wrapping or OperatorClass.Shift ? new Typed(left.Type, new IntegerConstant(Wrap(number, (PrimitiveType)left.Type)))
                : Types.Fits(number, left.Type) ? new Typed(left.Type, value.Constant)
                : throw Raised(ErrorIds.Overflow, b.Line);
        }

        /// <summary><c>==</c> on two values (T18, N3): <c>null</c> equals <c>null</c> alone, and two lists are equal by their counts and their items (M9).</summary>
        private static bool Equal(Typed left, Typed right) => (left.Constant, right.Constant) switch
        {
            (ListConstant l, ListConstant r) => l.Items.Count == r.Items.Count && l.Items.Zip(r.Items).All(p => Equal(p.First, p.Second)),
            var (l, r) => Equals(l, r),
        };

        /// <summary>
        /// A fold of the checker's own, so that an operator has one meaning: a constant out of its type's range and a division by zero, compile
        /// errors of a constant expression (T6, T25), are the errors they raise when a program runs.
        /// </summary>
        private Typed Folded(Expression e, int line, Func<Typed> fold)
        {
            checker.Push();
            var value = fold();
            return checker.Pop(commit: false).Find(d => d.IsError || d.IsNotSupported) is not { } refused ? value
                : refused.Id == ErrorIds.ConstantOverflow ? throw Raised(ErrorIds.Overflow, line)
                : refused.Id == ErrorIds.ConstantDivideByZero ? throw Raised(ErrorIds.DivideByZero, line)
                : throw Unread(e);
        }

        private Typed Side(ConditionalExpression c) =>
            As(c, Value(c.Then is ExcludedSide ? c.Else : c.Else is ExcludedSide || Condition(c.Condition) ? c.Then : c.Else)); // T33: the side another copy takes is not read

        private Typed List(ListLiteral l)
        {
            if (TypeOf(l) is not ListType type)
            {
                throw Unread(l);
            }

            var items = ImmutableList.CreateBuilder<Typed>();
            foreach (var item in l.Items)
            {
                items.Add(Into(Value(item), type.Element, item.Line));
            }

            return Made(new Typed(type, new ListConstant(items.ToImmutable())), l.Line);
        }

        private byte[] Bytes(string text)
        {
            if (!encoded.TryGetValue(text, out var bytes))
            {
                if (encoded.Count == 64)
                {
                    encoded.Clear();
                }

                encoded[text] = bytes = Encoding.UTF8.GetBytes(text);
            }

            return bytes;
        }

        private static Typed Byte(byte b) => new(Types.Byte, new IntegerConstant(b));

        private static Typed Char(Rune r) => new(Types.Char, new CharConstant(r.Value));

        private static Typed Number(long value) => new(Types.Int, new IntegerConstant(value));

        /// <summary>The text whose bytes or characters an expression names, <c>s.Bytes</c> or <c>s.Chars</c> (T15, T16), which a loop, a count and an index read in place.</summary>
        private (string Text, bool Bytes)? Parts(Expression e) =>
            Unwrap(e) is MemberAccess { Member: ("Bytes" or "Chars") and var member, Conditional: false } m && model.HasType(m.Target) && TypeOf(m.Target) is PrimitiveType { Kind: Primitive.String }
                ? (((StringConstant)Value(m.Target).Constant!).Value, member == "Bytes")
                : null;

        private ListConstant Items(Expression e) => Value(e).Constant as ListConstant ?? throw Unread(e);

        private Typed Item(IndexExpression i)
        {
            if (i.Index is RangeExpression range)
            {
                return Part(i, range);
            }

            if (Parts(i.Target) is var (text, inBytes))
            {
                var at = Position(i);
                if (inBytes)
                {
                    var bytes = Bytes(text);
                    return at >= 0 && at < bytes.Length ? Byte(bytes[(int)at]) : throw Raised(ErrorIds.IndexOutOfRange, i.Line);
                }

                Reads(i.Line, new Typed(Types.String, new StringConstant(text)));
                return at >= 0 && at < text.Length && text.EnumerateRunes().Skip((int)at).Select(r => (Rune?)r).FirstOrDefault() is { } rune ? Char(rune) : throw Raised(ErrorIds.IndexOutOfRange, i.Line);
            }

            if (TypeOf(i.Target) is not ListType)
            {
                throw Unread(i);
            }

            var items = Items(i.Target).Items;
            var position = Position(i);
            return position >= 0 && position < items.Count ? items[(int)position] : throw Raised(ErrorIds.IndexOutOfRange, i.Line);
        }

        private BigInteger Position(IndexExpression i) => Integer(i.Index);

        private BigInteger Integer(Expression e) => Value(e).Constant is IntegerConstant n ? n.Value : throw Unread(e);

        /// <summary>M9: <c>xs[a..b]</c> and <c>xs[a..&lt;b]</c>, whose open ends are the list's own.</summary>
        private Typed Part(IndexExpression i, RangeExpression range)
        {
            var type = TypeOf(i.Target);
            if (type is not ListType)
            {
                throw Unread(i);
            }

            var items = Items(i.Target).Items;
            BigInteger? start = range.Start is { } from ? Integer(from) : null;
            BigInteger? end = range.End is { } to ? Integer(to) : null;
            if (end < start)
            {
                throw Raised(ErrorIds.ReversedRangeAtRunTime, i.Line);
            }

            var first = start ?? 0;
            var last = end is null ? items.Count : range.Inclusive ? end.Value + 1 : end.Value;
            if (first < 0 || first > items.Count || end < 0 || last > items.Count)
            {
                throw Raised(ErrorIds.IndexOutOfRange, i.Line);
            }

            return Made(new Typed(type, new ListConstant(items.GetRange((int)first, (int)(last - first)))), i.Line);
        }

        private Typed Member(MemberAccess m)
        {
            if (m.Member == "Count" && Parts(m.Target) is var (text, inBytes))
            {
                if (inBytes)
                {
                    return Number(Bytes(text).Length);
                }

                Reads(m.Line, new Typed(Types.String, new StringConstant(text)));
                return Number(text.EnumerateRunes().Count());
            }

            if (Parts(m) is var (whole, bytes))
            {
                var items = bytes ? Bytes(whole).Select(Byte) : whole.EnumerateRunes().Select(Char);
                return Made(new Typed(TypeOf(m), new ListConstant([.. items])), m.Line);
            }

            if (!model.HasType(m.Target))
            {
                throw Unread(m);
            }

            return TypeOf(m.Target) switch
            {
                ListType when m.Member == "Count" => Number(Items(m.Target).Items.Count),
                EnumType { Symbol: { Numbered: true } symbol } when m.Member == "Number" && Value(m.Target).Constant is EnumConstant e => // D20
                    new Typed(TypeOf(m), new IntegerConstant(symbol.Numbers[e.Index])),
                FlagsType when m.Member == "Number" && Value(m.Target).Constant is FlagsConstant set => Number(set.Bits), // D19
                _ => throw Unread(m),
            };
        }

        /// <summary>The items or the bytes of what a call or an expression made, which count as steps.</summary>
        private Typed Made(Typed value, int line)
        {
            Step(value.Constant switch
            {
                StringConstant s => Encoding.UTF8.GetByteCount(s.Value) / 16,
                ListConstant l => l.Items.Count,
                _ => 0,
            }, line);
            return value;
        }

        /// <summary>The items or the bytes that a call or an expression reads, which count as steps, 16 of them as one.</summary>
        private void Reads(int line, params IEnumerable<Typed> values) => Step(values.Sum(v => v.Constant switch
        {
            StringConstant s => Encoding.UTF8.GetByteCount(s.Value) / 16L,
            ListConstant l => l.Items.Count / 16L,
            _ => 0L,
        }), line);

        // ---- calls -------------------------------------------------------------------------------

        private Typed Call(CallExpression c)
        {
            Step(1, c.Line);
            if (model.TryCallOf(c) is not { } info)
            {
                throw Unread(c);
            }

            switch (info.Kind)
            {
                case CallKind.Function or CallKind.Method or CallKind.DataMethod when info.Function is { } f && (f.Owner is null && f.DataOwner is null || f.IsStatic):
                    return Function(c, info, f);
                case CallKind.Conversion when info.Target is PrimitiveType target:
                    var source = Value(c.Arguments[0].Value);
                    return Folded(c, c.Line, () => checker.ConvertKind(target, c, source));
                case CallKind.StringSearch or CallKind.StringTrim or CallKind.StringSplit or CallKind.StringReplace or CallKind.StringCase or CallKind.StringSubstring:
                    return OnString(c, info);
                case CallKind.FlagsHas:
                    var held = Value(((MemberAccess)Unwrap(c.Callee)).Target).Constant as FlagsConstant ?? throw Unread(c);
                    var asked = Arguments(c, info)[0].Constant as FlagsConstant ?? throw Unread(c);
                    return Bool((held.Bits & asked.Bits) == asked.Bits); // D17
                case CallKind.StringJoin:
                    return Join(c, info);
                case CallKind.ListNew:
                    return c.Arguments.Count > 0 && Integer(c.Arguments[0].Value) < 0 ? throw Unread(c) : new Typed(Sub(info.Result), new ListConstant([]));
                case CallKind.ListAdd or CallKind.ListAddRange or CallKind.ListInsert or CallKind.ListRemoveAt or CallKind.ListReverse or CallKind.ListClear:
                    return Changes(c, info);
                case CallKind.ListContains or CallKind.ListIndexOf or CallKind.ListIndexOfRun:
                    return Finds(c, info);
                default:
                    throw ThrowSets.Reaching.Contains(info.Kind) || ThrowSets.Trusted.Contains(info.Kind) ? Ends(Ended.Refused, Named(c), c.Line) : Unread(c);
            }
        }

        /// <summary>The arguments of a call, run in the order they are written, by the places of the parameters they fill (F13).</summary>
        private Typed[] Arguments(CallExpression c, CallInfo info)
        {
            var values = new Typed[Math.Max(info.SlotCount, c.Arguments.Count)];
            for (var i = 0; i < c.Arguments.Count; i++)
            {
                values[info.Binding[i]] = Value(c.Arguments[i].Value);
            }

            return values;
        }

        private Typed Function(CallExpression c, CallInfo info, FunctionSymbol f)
        {
            var map = info.Map.ToDictionary(p => p.Key, p => Sub(p.Value));
            if (map.Values.Any(NamesTypeParameter))
            {
                throw Ends(Ended.Unread, $"{Named(c)}, whose type arguments the generic code around it leaves open", c.Line); // T19: a class's body is checked once for all its types
            }

            var copy = checker.copies.GetValueOrDefault(f) ?? here.Copy;
            if (f.IsGeneric && checker.readers.Contains(f))
            {
                Copy? made = null;
                checker.Aside(() => made = checker.CopyOf(f, map, c, here.Copy, null)); // T33
                copy = made ?? throw Ends(Ended.Dropped, "", c.Line);
                f = copy.Method ?? copy.Symbol;
                map = [];
            }

            var d = f.Declaration;
            if (d is null || f.TakesC || (d.Modifiers & (Modifiers.Extern | Modifiers.Naked)) != 0)
            {
                throw Ends(Ended.Refused, Named(c), c.Line); // R16
            }

            if (d.Contracts is { Count: > 0 })
            {
                throw Unread(c, $"{Named(c)}, a function with contracts");
            }

            if (!checker.copies.ContainsKey(f) && !checker.ReadFirst(f))
            {
                throw Unread(c, $"{Named(c)}, a function of another package");
            }

            switch (checker.bodies.TryGetValue(f, out var state) ? state : BodyState.Faulty)
            {
                case BodyState.Reading:
                    throw Ends(Ended.Refused, $"`{Named(f, map)}`, whose body holds the code that asks", c.Line);
                case BodyState.Faulty:
                    throw Ends(Ended.Dropped, "", c.Line); // E1
                default:
                    break;
            }

            if (depth == EvaluatedCalls || !RuntimeHelpers.TryEnsureSufficientExecutionStack())
            {
                throw Ends(Ended.Bound, $"more than {EvaluatedCalls.ToString(CultureInfo.InvariantCulture)} calls inside one another, the last of `{Named(f, map)}`,", c.Line);
            }

            var running = new Running(f, map, copy);
            var places = new List<(VariableSymbol Variable, Place Place, int Line)>();
            var given = new HashSet<int>();
            for (var i = 0; i < c.Arguments.Count; i++)
            {
                var slot = info.Binding[i];
                var parameter = model.DeclarationOf(d.Parameters[slot]);
                var argument = c.Arguments[i].Value;
                given.Add(slot);
                if (f.Parameters[slot].Mut)
                {
                    var place = PlaceOf(argument);
                    places.Add((parameter, place, argument.Line));
                    running.Values[parameter] = Read(place);
                    continue;
                }

                var value = Value(argument);
                running.Values[parameter] = Types.Same(value.Type, parameter.Type) ? value : In(running, () => Into(value, parameter.Type, argument.Line));
            }

            var result = In(running, () =>
            {
                for (var slot = 0; slot < d.Parameters.Count; slot++)
                {
                    if (!given.Contains(slot))
                    {
                        var parameter = model.DeclarationOf(d.Parameters[slot]);
                        running.Values[parameter] = Into(Value(d.Parameters[slot].Default ?? throw Unread(c)), parameter.Type, c.Line); // F12
                    }
                }

                depth++;
                var left = Ran(d);
                depth--;
                return f.ReturnType is VoidType || left.Value is not { } value ? Nothing : Into(value, f.ReturnType, c.Line);
            });
            foreach (var (variable, place, _) in places)
            {
                Write(place, running.Values[variable]); // M7: what a `mut` parameter names is the caller's
            }

            return result;
        }

        private Left Ran(FunctionDeclaration d)
        {
            try
            {
                if (d.ExpressionBody is { } body)
                {
                    Step(1, body.Line); // a statement, as the `return` it stands for
                    return new Left(Way.Return, null, Value(body));
                }

                return Run(d.BlockBody!);
            }
            catch (EvaluationLeaves e)
            {
                return e.Left;
            }
        }

        private Typed In(Running running, Func<Typed> run)
        {
            var caller = here;
            here = running;
            var value = run();
            here = caller;
            return value;
        }

        // ---- strings -----------------------------------------------------------------------------

        private Typed OnString(CallExpression c, CallInfo info)
        {
            var member = (MemberAccess)Unwrap(c.Callee);
            var target = Value(member.Target);
            var text = target.Constant is StringConstant s ? s.Value : throw Unread(c);
            var arguments = Arguments(c, info);
            Reads(c.Line, arguments.Append(target));
            var first = arguments.Length > 0 && arguments[0].Constant is StringConstant or CharConstant ? Text(arguments[0]) : "";
            if (info.Kind == CallKind.StringReplace)
            {
                return Replaced(c, text, first, Text(arguments[1]));
            }

            return Made(info.Kind switch
            {
                CallKind.StringSearch => member.Member switch
                {
                    "StartsWith" => Bool(text.StartsWith(first, StringComparison.Ordinal)),
                    "EndsWith" => Bool(text.EndsWith(first, StringComparison.Ordinal)),
                    "Contains" => Bool(text.Contains(first, StringComparison.Ordinal)),
                    _ => text.IndexOf(first, StringComparison.Ordinal) is var at && at < 0 ? new Typed(Types.Null, new NullConstant())
                        : Number(Encoding.UTF8.GetByteCount(text.AsSpan(0, at))), // X1: a position among the bytes
                },
                CallKind.StringSubstring => Substring(c, text, ((IntegerConstant)arguments[0].Constant!).Value, ((IntegerConstant)arguments[1].Constant!).Value),
                CallKind.StringSplit => new Typed(Sub(info.Result), new ListConstant([.. (first.Length == 0 ? [text] : text.Split(first)).Select(String)])),
                CallKind.StringCase => String(member.Member switch
                {
                    "ToLower" => PinnedUnicode.Cased(text, upper: false),
                    "ToUpper" => PinnedUnicode.Cased(text, upper: true),
                    "ToLowerAscii" => string.Concat(text.Select(x => char.IsAsciiLetterUpper(x) ? (char)(x + 32) : x)),
                    _ => string.Concat(text.Select(x => char.IsAsciiLetterLower(x) ? (char)(x - 32) : x)),
                }),
                _ => String(Trimmed(text, member.Member, first)),
            }, c.Line);
        }

        private static Typed String(string text) => new(Types.String, new StringConstant(text));

        /// <summary>X4: a trim of whitespace, of Unicode's or of ASCII's five, or of the repeats of a character.</summary>
        private static string Trimmed(string text, string member, string repeated)
        {
            var (start, end) = (0, text.Length);
            bool IsSpace(char c) => member.EndsWith("Ascii", StringComparison.Ordinal) ? c is ' ' or '\t' or '\n' or '\f' or '\r' : char.IsWhiteSpace(c);
            var step = Math.Max(1, repeated.Length);
            bool Goes(int at) => repeated.Length > 0 ? string.CompareOrdinal(text, at, repeated, 0, step) == 0 : IsSpace(text[at]);
            while (!member.StartsWith("TrimEnd", StringComparison.Ordinal) && end - start >= step && Goes(start))
            {
                start += step;
            }

            while (!member.StartsWith("TrimStart", StringComparison.Ordinal) && end - start >= step && Goes(end - step))
            {
                end -= step;
            }

            return text[start..end];
        }

        /// <summary>X5: the text with each place of <paramref name="old"/> taken by <paramref name="by"/>; the size of a large one counts before it is made.</summary>
        private Typed Replaced(CallExpression c, string text, string old, string by)
        {
            if (old.Length == 0)
            {
                return String(text);
            }

            var places = 0L;
            for (var at = text.IndexOf(old, StringComparison.Ordinal); at >= 0; at = text.IndexOf(old, at + old.Length, StringComparison.Ordinal))
            {
                places++;
            }

            Step((Encoding.UTF8.GetByteCount(text) + (places * (Encoding.UTF8.GetByteCount(by) - Encoding.UTF8.GetByteCount(old)))) / 16, c.Line);
            return String(text.Replace(old, by, StringComparison.Ordinal));
        }

        /// <summary>X2: the part of <paramref name="length"/> bytes from the byte <paramref name="start"/> on, whose ends cut no character.</summary>
        private Typed Substring(CallExpression c, string text, BigInteger start, BigInteger length)
        {
            var bytes = Bytes(text);
            if (start < 0 || length < 0 || start + length > bytes.Length)
            {
                throw Raised(ErrorIds.IndexOutOfRange, c.Line);
            }

            var (from, to) = ((int)start, (int)(start + length));
            bool Cuts(int at) => at < bytes.Length && (bytes[at] & 0xC0) == 0x80;
            return Cuts(from) || Cuts(to) ? throw Raised(ErrorIds.NotCharBoundary, c.Line) : String(Encoding.UTF8.GetString(bytes, from, to - from));
        }

        /// <summary>X6: the texts of a list's items with the separator between them; their size counts before the text is made.</summary>
        private Typed Join(CallExpression c, CallInfo info)
        {
            var arguments = Arguments(c, info);
            var separator = Text(arguments[0]);
            var texts = (arguments[1].Constant as ListConstant ?? throw Unread(c)).Items.ConvertAll(Text);
            Step((texts.Sum(t => (long)Encoding.UTF8.GetByteCount(t)) + ((long)Encoding.UTF8.GetByteCount(separator) * Math.Max(0, texts.Count - 1))) / 16, c.Line);
            return String(string.Join(separator, texts));
        }

        // ---- lists -------------------------------------------------------------------------------

        /// <summary>X9, X14: <c>Contains</c>, and <c>IndexOf</c> of an item or of a run of items, by <c>==</c>.</summary>
        private Typed Finds(CallExpression c, CallInfo info)
        {
            var member = (MemberAccess)Unwrap(c.Callee);
            var list = Value(member.Target);
            var items = (list.Constant as ListConstant ?? throw Unread(c)).Items;
            var argument = Arguments(c, info)[0];
            Reads(c.Line, list, argument);
            var run = info.Kind == CallKind.ListIndexOfRun ? ((ListConstant)argument.Constant!).Items : [Into(argument, ((ListType)list.Type).Element, c.Line)];
            var at = Enumerable.Range(0, Math.Max(0, items.Count - run.Count + 1)).Select(i => (int?)i)
                .FirstOrDefault(i => run.Select((r, k) => Equal(items[i!.Value + k], r)).All(same => same));
            return info.Kind == CallKind.ListContains ? Bool(at is not null) : at is { } found ? Number(found) : new Typed(Types.Null, new NullConstant());
        }

        /// <summary>M5: a method that changes the list it is called on, a variable's or an item's of one.</summary>
        private Typed Changes(CallExpression c, CallInfo info)
        {
            var member = (MemberAccess)Unwrap(c.Callee);
            var place = PlaceOf(member.Target);
            var arguments = Arguments(c, info);
            var list = Read(place);
            var items = (list.Constant as ListConstant ?? throw Unread(c)).Items;
            var element = ((ListType)list.Type).Element;
            if (info.Kind != CallKind.ListAdd)
            {
                Reads(c.Line, list);
            }

            int At(int last) => arguments[0].Constant is IntegerConstant { Value: var at } && at >= 0 && at <= last ? (int)at : throw Raised(ErrorIds.IndexOutOfRange, c.Line);
            Typed? taken = null;
            switch (info.Kind)
            {
                case CallKind.ListAdd:
                    items = items.Add(Into(arguments[0], element, c.Line));
                    break;
                case CallKind.ListAddRange:
                    items = items.AddRange(((ListConstant)Made(arguments[0], c.Line).Constant!).Items);
                    break;
                case CallKind.ListInsert:
                    items = items.Insert(At(items.Count), Into(arguments[1], element, c.Line));
                    break;
                case CallKind.ListRemoveAt:
                    var at = At(items.Count - 1);
                    taken = items[at];
                    items = items.RemoveAt(at);
                    break;
                case CallKind.ListReverse:
                    items = items.Reverse();
                    break;
                default:
                    items = [];
                    break;
            }

            Write(place, list with { Constant = new ListConstant(items) });
            return taken ?? Nothing;
        }

        /// <summary>M12: the place an expression names, a variable or an item behind it, whose positions run once.</summary>
        private Place PlaceOf(Expression e)
        {
            e = Unwrap(e);
            if (e is NameExpression n)
            {
                Variable(n); // a name without a value is refused as a read of it
                return new Place(model.VariableOf(n), []);
            }

            if (e is not IndexExpression { Conditional: false, Index: not RangeExpression } i || TypeOf(i.Target) is not ListType)
            {
                throw Unread(e);
            }

            var around = PlaceOf(i.Target);
            var at = Position(i);
            return around with { Path = [.. around.Path, (at < 0 || at > int.MaxValue ? -1 : (int)at, i.Line)] };
        }

        private Typed Read(Place place) => place.Path.Aggregate(here.Values[place.Variable], (held, step) =>
            held.Constant is ListConstant { Items: var items } && step.At >= 0 && step.At < items.Count ? items[step.At] : throw Raised(ErrorIds.IndexOutOfRange, step.Line));

        private void Write(Place place, Typed value)
        {
            Typed Changed(Typed held, int from)
            {
                if (from == place.Path.Count)
                {
                    return value;
                }

                var (at, line) = place.Path[from];
                return held.Constant is ListConstant { Items: var items } && at >= 0 && at < items.Count
                    ? held with { Constant = new ListConstant(items.SetItem(at, Changed(items[at], from + 1))) }
                    : throw Raised(ErrorIds.IndexOutOfRange, line);
            }

            here.Values[place.Variable] = Changed(here.Values.GetValueOrDefault(place.Variable), 0);
        }

        // ---- statements --------------------------------------------------------------------------

        private static readonly Left On = new(Way.On);

        private Left Run(Statement s)
        {
            if (s is not Block)
            {
                Step(1, s.Line);
            }

            try
            {
                return Runs(s);
            }
            catch (EvaluationLeaves e)
            {
                return e.Left;
            }
        }

        private Left Runs(Statement s)
        {
            switch (s)
            {
                case Block b:
                    foreach (var inner in b.Statements)
                    {
                        if (Run(inner) is { Way: not Way.On } left)
                        {
                            return left;
                        }
                    }

                    return On;
                case VariableDeclaration { Modifiers: var modifiers } v when (modifiers & ~Modifiers.Mut) == 0:
                    if (v.Value is { } first)
                    {
                        var made = model.DeclarationOf(v);
                        here.Values[made] = Into(Value(first), made.Type, v.Line);
                    }

                    return On;
                case AssignOrDeclare { Query: null } a:
                    var variable = model.Assigns(a) ? model.AssignedVariableOf(a) : model.DeclarationOf(a);
                    here.Values[variable] = Into(Value(a.Value), variable.Type, a.Line);
                    return On;
                case Assignment a:
                    Assign(a);
                    return On;
                case ExpressionStatement { Expression: var e }:
                    return Unwrap(e) switch
                    {
                        LoopExpression l => Rounds(l) with { Value = null },
                        MatchExpression m => Taken(m.Subject, m.Arms, Run),
                        _ => Dropped(Value(e)),
                    };
                case MatchStatement m:
                    return Taken(m.Subject, m.Arms, Run);
                case IfStatement { Query: null } i:
                    return Condition(i.Condition) ? Run(i.Then) : i.Else is { } other ? Run(other) : On;
                case WhileStatement w:
                    while (Condition(w.Condition))
                    {
                        if (Round(w.Body, w.Label) is { } left)
                        {
                            return left;
                        }
                    }

                    return On;
                case ForInStatement { Query: false, Second: null, Arms: null } f:
                    return Each(f);
                case BreakStatement b:
                    return new Left(Way.Break, b.Label, b.Value is { } given ? Value(given) : null);
                case ContinueStatement c:
                    return new Left(Way.Continue, c.Label);
                case ReturnStatement r:
                    return new Left(Way.Return, null, r.Value is { } result ? Value(result) : null);
                case ThrowStatement:
                    throw Ends(Ended.Fault, "a `throw`", s.Line);
                case ConstAssertStatement or FunctionDeclaration:
                    return On; // no code of the function: the checker read the one (T37), and the other is a function of its own (F20)
                case RawBlock or AsmStatement or SendStatement or FailStatement or AdvanceStatement or MockStatement or WithinStatement:
                    throw Ends(Ended.Refused, $"{(s is AsmStatement or AdvanceStatement ? "an" : "a")} `{Word(s)}`", s.Line);
                default:
                    throw Ends(Ended.Unread, "a statement", s.Line);
            }
        }

        private static string Word(Statement s) => s switch
        {
            RawBlock => "raw",
            AsmStatement => "asm",
            SendStatement => "send",
            FailStatement => "fail",
            AdvanceStatement => "advance",
            MockStatement => "mock",
            _ => "within",
        };

        private static Left Dropped(Typed value) => value.IsError ? throw new InvalidOperationException("a value the checker refused") : On;

        /// <summary>A round of a loop: null where the next one follows, else how the loop was left, a <c>break</c> of its own as its end (C12).</summary>
        private Left? Round(Statement body, string? label)
        {
            Step(1, body.Line);
            var left = Run(body);
            var own = left.Label is null || left.Label == label;
            return left.Way switch
            {
                Way.On => null,
                Way.Continue when own => null,
                Way.Break when own => On with { Value = left.Value },
                _ => left,
            };
        }

        private Left Rounds(LoopExpression l)
        {
            while (true)
            {
                if (Round(l.Body, l.Label) is { } left)
                {
                    return left;
                }
            }
        }

        /// <summary>C11: a <c>loop</c> as a value, which its <c>break</c> gives.</summary>
        private Typed Loop(LoopExpression l)
        {
            var left = Rounds(l);
            return left.Way == Way.On ? left.Value is { } value ? As(l, value) : Nothing : throw new EvaluationLeaves(left);
        }

        /// <summary>C6, C8: a loop over a range, a list, the characters or the bytes of a text, and the passes of one over a type's fields (T33).</summary>
        private Left Each(ForInStatement f)
        {
            if (model.PassesOf(f) is { } passes)
            {
                foreach (var pass in passes)
                {
                    if (Round(pass, f.Label) is { } left)
                    {
                        return left;
                    }
                }

                return On;
            }

            var variable = model.DeclarationOf(f);
            foreach (var value in Walked(f))
            {
                here.Values[variable] = Into(value, variable.Type, f.Line);
                if (Round(f.Body, f.Label) is { } left)
                {
                    return left with { Value = left.Way == Way.On ? null : left.Value };
                }
            }

            return On;
        }

        private IEnumerable<Typed> Walked(ForInStatement f)
        {
            if (Unwrap(f.Collection) is RangeExpression { Start: { } from, End: { } to } range)
            {
                var (first, last) = (Integer(from), Integer(to));
                return last < first ? throw Raised(ErrorIds.ReversedRangeAtRunTime, range.Line) : Numbers(Sub(model.DeclarationOf(f).Type), first, range.Inclusive ? last : last - 1);
            }

            return Parts(f.Collection) is var (text, bytes) ? bytes ? Bytes(text).Select(Byte) : text.EnumerateRunes().Select(Char)
                : TypeOf(f.Collection) is ListType ? Items(f.Collection).Items
                : throw Unread(f.Collection);
        }

        private static IEnumerable<Typed> Numbers(KurzType type, BigInteger first, BigInteger last)
        {
            for (var i = first; i <= last; i++)
            {
                yield return new Typed(type, new IntegerConstant(i));
            }
        }

        /// <summary>M12: the value and then the positions of its place, each once; <c>xs[i] += 1</c> reads the place between them.</summary>
        private void Assign(Assignment a)
        {
            Place place;
            Typed value;
            if (a.Value is BinaryExpression { Compound: true } b)
            {
                place = PlaceOf(a.Target);
                var held = Read(place);
                value = Operated(b, held, Value(b.Right));
            }
            else
            {
                value = Value(a.Value);
                place = PlaceOf(a.Target);
            }

            Write(place, Into(value, model.TypeOf(a.Target).Type, a.Line));
        }

        // ---- match -------------------------------------------------------------------------------

        private Typed Match(MatchExpression m) => As(m, Taken(m.Subject, m.Arms, body =>
        {
            if (body is ExpressionStatement { Expression: var e })
            {
                Step(1, body.Line);
                return Value(e);
            }

            var left = Run(body);
            throw left.Way == Way.On ? Ends(Ended.Unread, "an arm without a value", body.Line) : new EvaluationLeaves(left);
        }));

        /// <summary>The first arm whose pattern takes the value (C9), its body read by <paramref name="run"/>; the one arm of a copy where the checker chose it (T33).</summary>
        private T Taken<T>(Expression subject, IReadOnlyList<MatchArm> arms, Func<Statement, T> run)
        {
            if (model.KindArmOf(subject) is { Pattern: not (TypePattern { Binding: not null } or ElsePattern { Binding: not null }) } decided)
            {
                return run(decided.Body);
            }

            var value = Value(subject);
            foreach (var arm in arms)
            {
                switch (arm.Pattern)
                {
                    case ElsePattern p:
                        if (p.Binding is not null)
                        {
                            here.Values[model.DeclarationOf(p)] = value;
                        }

                        return run(arm.Body);
                    case ValuePattern p:
                        var wanted = Value(p.Value);
                        if (Equal(value, wanted) && (value.Constant is not IntegerConstant || Types.Same(value.Type, wanted.Type) || TypeOf(subject) is not UnionType { Cases.Count: > 2 }))
                        {
                            return run(arm.Body);
                        }

                        break;
                    case TypePattern p when value.Constant is not NullConstant && Types.Same(Sub(model.PatternTypeOf(p)), value.Type):
                        if (p.Binding is not null)
                        {
                            here.Values[model.DeclarationOf(p)] = value;
                        }

                        return run(arm.Body);
                    default:
                        break;
                }
            }

            throw Ends(Ended.Unread, "a `match` none of whose arms takes the value", subject.Line);
        }
    }
}
