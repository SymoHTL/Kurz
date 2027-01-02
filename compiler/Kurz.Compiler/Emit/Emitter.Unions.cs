using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using FunctionType = Kurz.Compiler.Semantics.FunctionType;
using PointerType = Kurz.Compiler.Semantics.PointerType;
using UnionType = Kurz.Compiler.Semantics.UnionType;
using VoidType = Kurz.Compiler.Semantics.VoidType;

namespace Kurz.Compiler.Emit;

public sealed partial class Emitter
{
    // the case value that reached the arm of `else` being emitted, which a bare `throw` there throws (O7)
    private (string Value, KurzType Type)? elseCase;

    // ---- unions (D9) -----------------------------------------------------------------------------

    /// <summary>The tag of a union value: the number of its case's type in the program, which a union with a niche makes from its address (<see cref="Layout.Niche"/>).</summary>
    private string Tag(string union, UnionType type)
    {
        if (layout.Niche(type) is not { } niche)
        {
            return fn.Value($"extractvalue {Ir(type)} {union}, 0");
        }

        var bits = Number(layout.TagBits(type));
        var isNull = Layout.NicheIr(type) is var pair && pair != "ptr"
            ? fn.Value($"icmp eq ptr {fn.Value($"extractvalue {pair} {union}, 0")}, null") // N1: no code is the function value's `null`, and K6: no address an instance's
            : fn.Value($"icmp eq ptr {union}, {niche}");
        return fn.Value($"select i1 {isNull}, i{bits} {Number(layout.Number(Types.Null))}, i{bits} {Number(layout.Number(Types.NonNull(type)!))}");
    }

    private string IsCase(string tag, UnionType type, KurzType c) =>
        fn.Value($"icmp eq i{Number(layout.TagBits(type))} {tag}, {Number(layout.Number(c))}");

    /// <summary>The value of a union's case, read from its room as the case's type; of a union with a niche, its address, and of its <c>null</c>, no value.</summary>
    private string Payload(string union, UnionType type, KurzType c)
    {
        if (layout.Niche(type) is not null)
        {
            return c is NullType ? "zeroinitializer" : union;
        }

        var slot = UnionRoom(type);
        fn.Emit($"store {Ir(type)} {union}, ptr {slot}");
        var room = fn.Value($"getelementptr {Ir(type)}, ptr {slot}, i32 0, i32 1");
        return fn.Value($"load {Ir(c)}, ptr {room}");
    }

    /// <summary>A union value of the case <paramref name="c"/>: the number of the case's type as its tag, and the value in its room; of a union with a niche, the value's address, or the niche for its <c>null</c>.</summary>
    private string MakeUnion(UnionType type, KurzType c, string? value)
    {
        if (c is NullType && Types.NullableSuccess(type) is { } success)
        {
            return MakeUnion(type, success, MakeUnion(success, c, value)); // D9: the `null` of a `User? | IoError` is its success's
        }

        if (layout.Niche(type) is { } niche)
        {
            return c is NullType ? niche : value ?? throw new InvalidOperationException($"the case `{c}` without a value");
        }

        var slot = UnionRoom(type);
        fn.Emit($"store i{Number(layout.TagBits(type))} {Number(layout.Number(c))}, ptr {slot}");
        if (c is not VoidType)
        {
            var room = fn.Value($"getelementptr {Ir(type)}, ptr {slot}, i32 0, i32 1");
            fn.Emit($"store {Ir(c)} {value ?? throw new InvalidOperationException($"the case `{c}` without a value")}, ptr {room}");
        }

        return fn.Value($"load {Ir(type)}, ptr {slot}");
    }

    /// <summary>
    /// Where a union's value stands while it is made from its tag and its case, or while a case is read from it: written, read and left by instructions
    /// that follow each other, so that one place for each type does for a whole function. A test build has that one, since nothing merges the places of
    /// its code, and each call whose outcome leaves the function needs one (issue K1439). The optimiser of a release build and of the library's object
    /// takes a place of each use apart, and would keep in a common one what the use before left there.
    /// </summary>
    private string UnionRoom(UnionType type) => test && !library ? fn.Room(Ir(type)) : fn.Alloca(Ir(type), "union");

    /// <summary>A branch on the tag to the code for each of <paramref name="cases"/>, which ends its block; another tag is none of them.</summary>
    private void ByCase(string tag, UnionType type, IEnumerable<KurzType> cases, Action<KurzType> each)
    {
        var list = cases.ToList();
        var labels = list.Select(_ => fn.Label("case")).ToList();
        var other = fn.Label("other");
        var bits = Number(layout.TagBits(type));
        fn.Terminate($"switch i{bits} {tag}, label %{other} [ {string.Join(" ", list.Select((c, i) => $"i{bits} {Number(layout.Number(c))}, label %{labels[i]}"))} ]");
        for (var i = 0; i < list.Count; i++)
        {
            fn.Block(labels[i]);
            each(list[i]);
        }

        fn.Block(other);
        fn.Unreachable();
    }

    /// <summary>
    /// D9 with O1: a union where a union is required, case by case: the first case to the first case, and each other case to the one
    /// case after the first it is, widens into or derives from, with its value converted and that case's number as its tag; one that the
    /// nullable success of the other takes goes into it whole (<see cref="Types.IntoSuccess"/>).
    /// </summary>
    private string ConvertUnion(string value, UnionType from, UnionType to, int line)
    {
        if (Types.IntoSuccess(from, to) is { } success)
        {
            return MakeUnion(to, success, Convert(value, from, success, line)); // D9: a `User?` is the success of a `User? | IoError`
        }

        var result = fn.Alloca(Ir(to), "union");
        var done = fn.Label("converted");
        var rest = to.Cases.Skip(1).ToList();
        ByCase(Tag(value, from), from, from.Cases, c =>
        {
            var target = Types.Same(c, from.Cases[0]) ? to.Cases[0] : Types.CasesFor(c, rest).Single();
            var converted = c is VoidType ? null : Convert(Payload(value, from, c), c, target, line);
            fn.Emit($"store {Ir(to)} {MakeUnion(to, target, converted)}, ptr {result}");
            fn.Branch(done);
        });
        fn.Block(done);
        return fn.Value($"load {Ir(to)}, ptr {result}");
    }

    /// <summary> C4: whether an arm of <paramref name="armType"/> takes every value of the case: the case is the type or derived from it
    /// (D6), or a class that implements the arm's interface or derives from the arm's class, which the tag decides with no test of the
    /// instance's class. The symbols are compared without type arguments, here and in <see cref="FaceArm"/>, since a generic interface
    /// and a generic class are refused, <c>not supported</c> (T19), before a <c>match</c> is read. An arm of a nullable type, <c>User?
    /// u</c>, takes each case the type holds (D9, <see cref="Types.ArmCases"/>).
    /// </summary>
    private static bool TakesCase(KurzType c, KurzType armType) =>
        Types.Same(c, armType) || (armType is UnionType { Named: null } nullable && nullable.Cases.Any(n => Types.Same(c, n))) || (c is DataType && armType is DataType && Types.Assignable(c, armType))
        || (c is ClassType k && ((armType is InterfaceType face && k.Symbol.Implements(face.Symbol)) || (armType is ClassType b && k.Symbol.HasBaseOrIs(b.Symbol))));

    /// <summary>O5 with K21: whether the arms of an <c>else</c> took the case: one takes it whole, or it is <c>closed</c> and they take each of its direct descendants, as the checker reads them.</summary>
    private bool Taken(KurzType c, List<KurzType> taken) =>
        taken.Any(t => TakesCase(c, t)) || (Model.DirectDescendants(c) is { } below && below.All(d => Taken(d, taken)));

    // ---- `match` (C4, C9) ------------------------------------------------------------------------

    /// <summary>
    /// C4, C9: the arms tested in order, the first that takes the value runs; as an expression each arm's value is the match's,
    /// converted to its type. The arms cover every case (O8), which the checker holds.
    /// </summary>
    private string? EmitMatch(Expression subject, IReadOnlyList<MatchArm> arms, KurzType? result)
    {
        if (Model.KindArmOf(subject) is { } taken)
        {
            arms = [taken]; // T33: a `match` on `T.Kind` in a copy, whose other arms the checker did not read
        }

        var type = TypeOf(subject);
        var value = EmitExpression(subject);
        if (type is UnionType nested && Types.NullableSuccess(nested) is { } success)
        {
            (value, type) = Opened(value, nested, success); // D9: the arms name what the nullable success holds
        }

        var union = type as UnionType;
        var tag = union is null ? null : Tag(value, union);
        var slot = result is null ? null : fn.Alloca(Ir(result), "match");
        var done = fn.Label("matched");
        foreach (var arm in arms)
        {
            var body = fn.Label("arm");
            var next = fn.Label("next");
            var bound = Test(arm.Pattern, value, type, tag, union?.Cases ?? [type], body, next);
            fn.Block(body);
            Count(arm.Span); // Y26
            InScope(() =>
            {
                if (arm.Pattern is TypePattern { Binding: not null } tp)
                {
                    // the name holds the value as a variable does, so that the arm can change the subject's variable (M3)
                    HeldByArm(bound!, Sub(Model.PatternTypeOf(tp)), counted: true);
                }
                else if (arm.Pattern is ElsePattern { Binding: not null } ep)
                {
                    HeldByArm(bound!, Sub(Model.DeclarationOf(ep).Type), counted: true); // the name of `else v` too (issue K706)
                }

                if (slot is null)
                {
                    EmitStatement(arm.Body);
                }
                else
                {
                    InBranch(result!, () => ArmValue(arm.Body, result!, slot));
                }
            });

            if (!fn.Terminated)
            {
                fn.Branch(done);
            }

            fn.Block(next);
        }

        fn.Unreachable();
        fn.Block(done);
        return slot is null ? null : fn.Value($"load {Ir(result!)}, ptr {slot}");
    }

    /// <summary>
    /// D9: a value of a union whose success is nullable as one of the union of the cases its arms name (<see cref="Types.ArmCases"/>), the
    /// one tag of which stands for the two; it holds what the value holds and takes no count of its own.
    /// </summary>
    private (string Value, UnionType Type) Opened(string value, UnionType from, UnionType success)
    {
        var to = Types.ArmCases(from);
        var slot = fn.Alloca(Ir(to), "opened");
        var done = fn.Label("opened");
        ByCase(Tag(value, from), from, from.Cases, c =>
        {
            if (!Types.Same(c, success))
            {
                fn.Emit($"store {Ir(to)} {MakeUnion(to, c, c is VoidType ? null : Payload(value, from, c))}, ptr {slot}");
                fn.Branch(done);
                return;
            }

            var held = Payload(value, from, success);
            ByCase(Tag(held, success), success, success.Cases, inner =>
            {
                fn.Emit($"store {Ir(to)} {MakeUnion(to, inner, Payload(held, success, inner))}, ptr {slot}");
                fn.Branch(done);
            });
        });
        fn.Block(done);
        return (fn.Value($"load {Ir(to)}, ptr {slot}"), to);
    }

    /// <summary>
    /// C4, O5: the value an arm took, in <paramref name="slot"/>, held as a variable of the arm's block, which the block's end and every
    /// jump out of it let go of, through the test for the empty value where a <c>move</c> of the name emptied the place
    /// (<see cref="LetGoOf"/>), as Rust drops the variables a <c>match</c> arm's pattern binds when the arm's scope ends and drops none a
    /// move left uninitialized (the Rust Reference, "Destructors", <c>destructors.scope.bindings.match-arm</c> and
    /// <c>destructors.intro</c>). A <c>match</c> binds a count of its own, <paramref name="counted"/>, since its subject's place keeps
    /// the one it holds (M3); the arm of a postfix <c>else</c> takes over the count of the call's result, which no place holds, as a
    /// binding by value moves out of the temporary a <c>match</c> evaluates its value into (the Rust Reference, "Match expressions",
    /// <c>expr.match.scrutinee-value</c>).
    /// </summary>
    private void HeldByArm(string slot, KurzType type, bool counted)
    {
        if (!Counted(type))
        {
            return;
        }

        if (counted)
        {
            Retain(fn.Value($"load {Ir(type)}, ptr {slot}"), type);
        }

        Declare(slot, type);
    }

    /// <summary>C9: an arm of a <c>match</c> used as a value: its value converted to the match's type, which the match's value holds, or its <c>throw</c>.</summary>
    private void ArmValue(Statement body, KurzType result, string slot)
    {
        switch (body)
        {
            case ExpressionStatement es:
                Count(es.Span);
                fn.Emit($"store {Ir(result)} {Convert(Owned(es.Expression), TypeOf(es.Expression), result, es.Line)}, ptr {slot}");
                break;
            default:
                EmitStatement(body);
                break;
        }
    }

    /// <summary>
    /// Branches to <paramref name="body"/> when the arm's pattern takes the value and to <paramref name="next"/> when it does not.
    /// <c>else</c> takes every value; a literal (C9) a value equal to it, of its case in a union; a type every value of a case
    /// that is the type or derived from it, or whose class implements it or derives from it, and of a case it derives from the values whose block holds it
    /// or a type derived from it, and of an interface case, as another interface, the values whose class implements it too (C4, D6, K6). A type's arm
    /// binds the value, as the arm's type, to its name; the slot it is in is returned, null for the others.
    /// </summary>
    private string? Test(Pattern pattern, string value, KurzType type, string? tag, IReadOnlyList<KurzType> cases, string body, string next)
    {
        switch (pattern)
        {
            case ElsePattern { Binding: not null } ep:
                {
                    // C9: `else v` binds the cases no arm before it took, which only the values of those cases reach (issue K706)
                    var variable = Model.DeclarationOf(ep);
                    var bound = Sub(variable.Type);
                    var slot = fn.Alloca(Ir(bound), ep.Binding);
                    slots[variable] = slot;
                    fn.Emit($"store {Ir(bound)} {Left(value, type, tag, bound, ep.Line)}, ptr {slot}");
                    fn.Branch(body);
                    return slot;
                }

            case ElsePattern:
                fn.Branch(body);
                return null;
            case ValuePattern { Value: var named } when Unwrap(named) is NullLiteral && Types.NullArmReachesNothing(cases):
                fn.Branch(next); // N1: a `null` arm over a subject whose type has no `null`, which no value reaches, by the checker's test
                return null;
            case ValuePattern vp:
                {
                    var literalType = TypeOf(vp.Value);
                    var literal = EmitExpression(vp.Value);
                    if (type is not UnionType union)
                    {
                        fn.CondBranch(Equal(value, Convert(literal, literalType, type, vp.Line), type, vp.Line), body, next);
                        return null;
                    }

                    var c = cases.First(k => Types.Same(k, literalType));
                    var check = fn.Label("literal");
                    fn.CondBranch(IsCase(tag!, union, c), check, next);
                    fn.Block(check);
                    fn.CondBranch(Equal(Payload(value, union, c), literal, c, vp.Line), body, next);
                    return null;
                }

            case TypePattern tp when type is UnionType voidUnion && Sub(Model.PatternTypeOf(tp)) is VoidType:
                // the `void` case has no payload: its arm takes the value whose tag is the case's, with no slot (issue K625)
                fn.CondBranch(IsCase(tag!, voidUnion, voidUnion.Cases.First(c => c is VoidType)), body, next);
                return null;
            case TypePattern tp:
                {
                    var armType = Sub(Model.PatternTypeOf(tp));
                    var slot = fn.Alloca(Ir(armType), tp.Binding ?? "case");
                    if (tp.Binding is not null)
                    {
                        slots[Model.DeclarationOf(tp)] = slot;
                    }

                    if (type is not UnionType union)
                    {
                        if (Types.Assignable(type, armType))
                        {
                            fn.Emit($"store {Ir(armType)} {Convert(value, type, armType, tp.Line)}, ptr {slot}");
                            fn.Branch(body);
                            return slot;
                        }

                        var take = fn.Label("derived");
                        if (armType is ActorType actorArm)
                        {
                            ActorArm(value, ((InterfaceType)type).Symbol, actorArm.Symbol, slot, take, next); // the value holds the actor's reference (U1, C4)
                            fn.Branch(body);
                            return slot;
                        }

                        if (armType is ClassType or InterfaceType)
                        {
                            var (holds, held) = armType is ClassType armClass ? ClassArm(value, type, armClass.Symbol) // the instance's class is the arm's or derives from it (K6)
                                : FaceArm(value, ((InterfaceType)type).Symbol, ((InterfaceType)armType).Symbol); // the instance's class implements the arm's interface too (C4)
                            fn.CondBranch(holds, take, next);
                            fn.Block(take);
                            fn.Emit($"store {Ir(armType)} {held}, ptr {slot}");
                            fn.Branch(body);
                            return slot;
                        }

                        fn.CondBranch(HoldsDerived(value, (DataType)armType), take, next); // the arm's type derives from the value's (D6)
                        fn.Block(take);
                        fn.Emit($"store ptr {value}, ptr {slot}");
                        fn.Branch(body);
                        return slot;
                    }

                    foreach (var c in cases)
                    {
                        var takes = TakesCase(c, armType);
                        if (!takes && !(armType is DataType or ClassType && c is DataType or ClassType or InterfaceType && Types.Assignable(armType, c)) && !(armType is InterfaceType && c is InterfaceType) && !(armType is ActorType && c is InterfaceType && Types.Assignable(armType, c))) // U1: an actor's arm tests a case of an interface the actor implements, as a class's does
                        {
                            continue;
                        }

                        var candidate = fn.Label("candidate");
                        var other = fn.Label("try");
                        fn.CondBranch(IsCase(tag!, union, c), candidate, other);
                        fn.Block(candidate);
                        var payload = Payload(value, union, c);
                        if (takes)
                        {
                            fn.Emit($"store {Ir(armType)} {Convert(payload, c, armType, tp.Line)}, ptr {slot}");
                        }
                        else if (armType is ActorType actorArm)
                        {
                            ActorArm(payload, ((InterfaceType)c).Symbol, actorArm.Symbol, slot, fn.Label("derived"), other); // the case's value holds the actor's reference (U1, C4)
                        }
                        else if (armType is ClassType or InterfaceType)
                        {
                            var take = fn.Label("derived");
                            var (holds, held) = armType is ClassType armClass ? ClassArm(payload, c, armClass.Symbol) // the instance's class is the arm's or derives from it (K6)
                                : FaceArm(payload, ((InterfaceType)c).Symbol, ((InterfaceType)armType).Symbol); // the instance's class implements the arm's interface too (C4)
                            fn.CondBranch(holds, take, other);
                            fn.Block(take);
                            fn.Emit($"store {Ir(armType)} {held}, ptr {slot}");
                        }
                        else
                        {
                            var take = fn.Label("derived");
                            fn.CondBranch(HoldsDerived(payload, (DataType)armType), take, other);
                            fn.Block(take);
                            fn.Emit($"store ptr {payload}, ptr {slot}");
                        }

                        fn.Branch(body);
                        fn.Block(other);
                    }

                    fn.Branch(next);
                    return slot;
                }

            default:
                throw new InvalidOperationException(pattern.GetType().Name);
        }
    }

    // ---- outcomes (O2 to O10) --------------------------------------------------------------------

    /// <summary>O2, O3: the success of a call's result, its value; every other case leaves the function being emitted.</summary>
    private string? Propagate(string value, UnionType union, int line)
    {
        var success = fn.Label("success");
        var leave = fn.Label("leave");
        fn.CondBranch(IsSuccess(Tag(value, union), union), success, leave);
        fn.Block(leave);
        Leave(value, union, union.Others, line);
        fn.Block(success);
        return SuccessOf(value, union);
    }

    /// <summary>O1: whether the value with this tag is the success of a call: its first case, or one of those a type argument gave for it (issue 76).</summary>
    private string IsSuccess(string tag, UnionType union) =>
        union.Cases.Take(union.Successes).Select(c => IsCase(tag, union, c)).Aggregate((a, b) => fn.Value($"or i1 {a}, {b}"));

    /// <summary>O1: the success of a call, read from its whole value where the tag says it is that; null for a <c>void</c>.</summary>
    private string? SuccessOf(string value, UnionType union) =>
        union.Cases[0] is VoidType ? null : Reached(value, union, Tag(value, union), [.. union.Cases.Take(union.Successes)]).Value;

    /// <summary>O3: returns from the function being emitted with the union's value, whose case is one of <paramref name="cases"/>, as the one case after the first of the function's result it is, widens into or derives from.</summary>
    private void Leave(string value, UnionType union, IReadOnlyList<KurzType> cases, int line)
    {
        var result = returnType as UnionType ?? throw new InvalidOperationException($"a case leaves a function whose result is no union at line {line}: the checker reports it (O3)");
        var rest = result.Others;
        Leaving(0, 0); // the case's value goes to the result, which holds it
        ByCase(Tag(value, union), union, cases, c =>
        {
            var target = Types.CasesFor(c, rest).Single();
            ReturnRaw(MakeUnion(result, target, c is VoidType ? null : Convert(Payload(value, union, c), c, target, line)));
        });
    }

    /// <summary>
    /// O5: <c>call else { Case => ... }</c>. The success is the value; each arm takes the cases its pattern takes and recovers with a
    /// value of the success type, returns or throws; a case no arm takes leaves the function (O2, O3).
    /// </summary>
    private string? EmitElse(ElseExpression e, bool asValue)
    {
        UnionType union;
        string value;
        var first = reads.Count;
        if (Unwrap(e.Call) is AttemptExpression attempt)
        {
            union = (UnionType)Sub(Model.AttemptOf(attempt).Type); // U46: the whole value of the `attempt`, its block's value and `Crashed`
            value = EmitAttemptValue(attempt);
        }
        else
        {
            var call = (CallExpression)Unwrap(e.Call);
            union = Sub(Model.CallOf(call).Result) as UnionType ?? throw new InvalidOperationException($"`else` after a call whose result is no union at line {e.Line}: the checker reports it (O5)");
            value = EmitCall(call) ?? throw new InvalidOperationException($"the call before `else` at line {e.Line} has no value");
        }

        LetGoOfReads(union, value, first);
        var success = union.Success;
        var tag = Tag(value, union);
        var slot = asValue && success is not VoidType ? fn.Alloca(Ir(success), "recovered") : null;
        var done = fn.Label("recovered");
        var ok = fn.Label("success");
        var cases = fn.Label("cases");
        fn.CondBranch(IsSuccess(tag, union), ok, cases);
        fn.Block(ok);
        if (slot is not null)
        {
            fn.Emit($"store {Ir(success)} {SuccessOf(value, union)}, ptr {slot}");
        }
        else if (success is not VoidType && Counted(success))
        {
            Release(SuccessOf(value, union)!, success); // a success nothing holds
        }

        fn.Branch(done);
        fn.Block(cases);
        ElseArms(e.Arms, value, union, slot, done, e.Line);
        fn.Block(done);
        return slot is null ? null : fn.Value($"load {Ir(success)}, ptr {slot}");
    }

    /// <summary>
    /// O5: the arms of an <c>else</c> over the union's value, whose case is not its success, of a call or of a loop's collection (S16): each
    /// arm takes the cases its pattern takes, holds the case it took as a variable of its block, which its end lets go of
    /// (<see cref="HeldByArm"/>), and recovers into <paramref name="slot"/>, returns or throws, and goes on at
    /// <paramref name="done"/>; a case no arm takes leaves the function (O2, O3).
    /// </summary>
    private void ElseArms(IReadOnlyList<MatchArm> arms, string value, UnionType union, string? slot, string done, int line)
    {
        var success = union.Success;
        var rest = union.Others.ToList();
        var tag = Tag(value, union);
        var taken = new List<KurzType>();
        var hasElse = false;
        foreach (var arm in arms)
        {
            var body = fn.Label("arm");
            var next = fn.Label("next");
            var caseSlot = Test(arm.Pattern, value, union, tag, rest, body, next);
            fn.Block(body);
            Count(arm.Span); // Y26
            var outer = elseCase;
            (string Slot, KurzType Type)? held = null;
            if (arm.Pattern is TypePattern tp)
            {
                var armType = Sub(Model.PatternTypeOf(tp));
                taken.Add(armType);
                if (armType is VoidType)
                {
                    // the `void` case has no payload, so `Test` made no slot: the arm holds nothing and loads nothing, as a `match` arm of it
                    // (issue K625), and a bare `throw` in it reaches the text of a `void`, which is not supported
                    elseCase = (string.Empty, armType);
                }
                else
                {
                    elseCase = (fn.Value($"load {Ir(armType)}, ptr {caseSlot}"), armType);
                    held = (caseSlot!, armType);
                }
            }
            else if (arm.Pattern is ElsePattern { Binding: not null } ep)
            {
                // issue K706: `Test` put the cases no arm before it took into the name's slot, which takes over the count of what reached the
                // arm, as an arm's type's name does, and a bare `throw` there throws them; the checker refuses a `void` among them (O10)
                hasElse = true;
                var bound = Sub(Model.DeclarationOf(ep).Type);
                elseCase = (fn.Value($"load {Ir(bound)}, ptr {caseSlot}"), bound);
                held = Counted(bound) ? (caseSlot!, bound) : null;
            }
            else if (arm.Pattern is ElsePattern)
            {
                hasElse = true;
                elseCase = success is VoidType ? Reached(value, union, tag, rest)
                    : rest.FirstOrDefault(c => c is VoidType) is { } none ? Beside(value, union, tag, none, taken, rest.Where(c => !Taken(c, taken)).ToList())
                    : (value, union);
                if (Counted(union))
                {
                    held = (fn.Alloca(Ir(union), "case"), union);
                    fn.Emit($"store {Ir(union)} {value}, ptr {held.Value.Slot}");
                }
            }
            else
            {
                throw new InvalidOperationException($"an arm of `else` that names no case type at line {arm.Line}: the checker reports it (O5)");
            }

            InScope(() =>
            {
                if (held is { } h)
                {
                    HeldByArm(h.Slot, h.Type, counted: false); // the case the result gave, which the arm holds, a name bound or not
                }

                InBranch(slot is null ? Types.Void : success, () => ElseArm(arm.Body, success, slot));
            });
            elseCase = outer;
            if (!fn.Terminated)
            {
                fn.Branch(done);
            }

            fn.Block(next);
        }

        var left = hasElse ? [] : rest.Where(c => !Taken(c, taken)).ToList();
        if (left.Count == 0)
        {
            fn.Unreachable();
        }
        else
        {
            Leave(value, union, left, line);
        }
    }

    /// <summary>
    /// C9, O5: the value of <c>else v</c> over <paramref name="value"/> of <paramref name="type"/>, of <paramref name="bound"/>, the cases no
    /// arm before it took (issue K706): the value itself where the arms before it took no case, the payload of the one case left, or a union
    /// of the cases left, by the tag, as <see cref="Reached"/> makes it. Only a value of those cases reaches the arm.
    /// </summary>
    private string Left(string value, KurzType type, string? tag, KurzType bound, int line)
    {
        if (bound is UnionType whole && Types.NullableSuccess(whole) is not null && type is UnionType opened)
        {
            // D9: the subject's nullable success, no part of which an arm took, is one case of the name's type again
            var slot = fn.Alloca(Ir(whole), "left");
            var done = fn.Label("left");
            ByCase(tag!, opened, Types.ArmCases(whole).Cases, c =>
            {
                fn.Emit($"store {Ir(whole)} {Convert(Payload(value, opened, c), c, whole, line)}, ptr {slot}");
                fn.Branch(done);
            });
            fn.Block(done);
            return fn.Value($"load {Ir(whole)}, ptr {slot}");
        }

        return Types.Same(bound, type) || type is not UnionType union ? value : Reached(value, union, tag!, bound is UnionType { Named: null } left ? [.. left.Cases] : [bound]).Value; // D23: a named union left is one case
    }

    /// <summary>
    /// O7 with A7: the case value that reached the arm <c>else</c> over a union whose success is <c>void</c>, which has no text, as a value
    /// of the cases beside the success, which a bare <c>throw</c> there throws: of one case, its value; of more, a union of them, by the
    /// tag. A union whose success has a value has a text, the text of its case, and is thrown as it is.
    /// </summary>
    private (string Value, KurzType Type) Reached(string value, UnionType union, string tag, List<KurzType> rest)
    {
        if (rest.Count == 1)
        {
            return (Payload(value, union, rest[0]), rest[0]);
        }

        var cases = new UnionType(rest);
        var slot = fn.Alloca(Ir(cases), "case");
        var done = fn.Label("reached");
        ByCase(tag, union, rest, c =>
        {
            fn.Emit($"store {Ir(cases)} {MakeUnion(cases, c, Payload(value, union, c))}, ptr {slot}");
            fn.Branch(done);
        });
        fn.Block(done);
        return (fn.Value($"load {Ir(cases)}, ptr {slot}"), cases);
    }

    /// <summary>
    /// O7 with A7: the case value that reached the arm <c>else</c> over a union whose success has a value and which holds a <c>void</c> case
    /// beside it, which has no text, so that the union has none either. Where an arm before it <paramref name="taken"/> took the <c>void</c>
    /// case, the <paramref name="reached"/> cases, those no arm before it took, are the cases that reach the arm, and its value is theirs, as
    /// <see cref="Reached"/> gives it, which the throw sets read too. Where none took it, the <c>void</c> case reaches the arm, whose bare
    /// <c>throw</c> the checker refuses (O7, issue K650), so nothing reads its case: the <c>void</c> case, which holds nothing, and no code,
    /// since <see cref="Reached"/> branches to nothing on a tag outside its cases.
    /// </summary>
    private (string Value, KurzType Type) Beside(string value, UnionType union, string tag, KurzType none, List<KurzType> taken, List<KurzType> reached) =>
        !taken.Any(t => t is VoidType) || reached.Count == 0 ? (string.Empty, none) : Reached(value, union, tag, reached);

    /// <summary>O5: what an arm of <c>else</c> does; in a block, its last statement: the value it recovers with, or what it does.</summary>
    private void ElseArm(Statement body, KurzType success, string? slot)
    {
        switch (body)
        {
            case ExpressionStatement es when success is not VoidType && es.Expression is not MatchExpression { GivesValue: false }:
                {
                    // issue K709: a `match` that gives no value is a statement, as the checker read it (Checker.CheckElseArmBody)
                    Count(es.Span);
                    var value = Convert(Owned(es.Expression), TypeOf(es.Expression), success, es.Line);
                    if (slot is not null)
                    {
                        fn.Emit($"store {Ir(success)} {value}, ptr {slot}");
                    }
                    else
                    {
                        Temp(value, success); // a recovered value nothing holds: the arm's end lets go of it
                    }

                    break;
                }

            case Block { Parallel: false, Own: false } b when b.Statements.Count > 0:
                Count(b.Span);
                Count(b.Declared); // Y26: a use of a keyword as the arm's body
                for (var i = 0; i < b.Statements.Count - 1 && !fn.Terminated; i++)
                {
                    EmitStatement(b.Statements[i]);
                }

                if (!fn.Terminated)
                {
                    ElseArm(b.Statements[^1], success, slot);
                }

                break;
            default:
                EmitStatement(body);
                break;
        }
    }
}
