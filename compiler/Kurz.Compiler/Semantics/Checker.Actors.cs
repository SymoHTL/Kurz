using System.Collections.Immutable;
using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary>
/// Chapter 19: an <c>actor</c>, a class's body whose state nothing outside it reaches (U1, U8), made by <c>spawn</c> (U2), whose
/// reference, an <see cref="ActorType"/>, takes calls of its <c>pub</c> methods as messages: a call waits for its result (U4) and one
/// after <c>send</c> does not (U6), and a method with a result after <c>send</c> is <c>send-result</c> (U6, U7). Inside the actor its
/// own methods and fields are direct, as a class's are (U10), and <c>send</c> of its own method is a message (U11). What crosses into a
/// message and back out of it is read by its type, <c>send-needs-word</c> where it does not cross, <c>pointer-crosses</c> where it reaches
/// a pointer or a view of an atomic type (U12, <see cref="CrossingOf"/>). What
/// else an actor can write, and what the build does not make of it, is <c>not supported</c>, each naming its rule
/// (<c>compiler/README.md</c>).
/// </summary>
public sealed partial class Checker
{
    /// <summary>U6: the call after the <c>send</c> being checked, which no one waits for.</summary>
    private CallExpression? sending;

    /// <summary>U2: the call after the <c>spawn</c> being checked, the one place an actor's name makes its state.</summary>
    private CallExpression? spawning;

    /// <summary>U10: each <c>this</c> in an actor's methods that stands before a member, the one place it is read.</summary>
    private readonly HashSet<ThisExpression> actorMemberThis = new(ReferenceEqualityComparer.Instance);

    /// <summary>U1: each actor the checker does not read, whose one diagnostic <see cref="RefuseUnreadActors"/> gives once every type is resolved.</summary>
    private readonly List<TypeDeclaration> unreadActors = [];

    /// <summary>U1: the name of each actor the file declares, read or not, which no type after an actor's name may name.</summary>
    private readonly HashSet<string> actorNames = new(StringComparer.Ordinal);

    /// <summary>U1: the names of the interfaces the file declares, gathered before its declarations are read (<see cref="NamesReadInterface"/>).</summary>
    private readonly HashSet<string> fileInterfaces = new(StringComparer.Ordinal);

    /// <summary>U28, U30: each block of <c>on crash</c> the checker read, with the actor whose crash it decides and the <c>Reason</c> it read of it.</summary>
    private readonly List<(CrashPolicy Policy, ClassSymbol Child, IReadOnlyList<KurzType> Read)> crashBlocks = [];

    /// <summary>U30: the errors the blocks of <c>on crash</c> reported at a reading after the first, and the blocks that reported them.</summary>
    private readonly HashSet<Diagnostic> blockErrors = new(ReferenceEqualityComparer.Instance);

    private readonly HashSet<CrashPolicy> erringBlocks = new(ReferenceEqualityComparer.Instance);

    /// <summary>U46: each <c>attempt</c> the checker read, with the <c>Reason</c> of its <c>Crashed</c> it read and the function whose body holds it.</summary>
    private readonly List<(AttemptExpression Attempt, IReadOnlyList<KurzType> Read, FunctionSymbol? Function)> attemptReads = [];

    /// <summary>The <c>attempt</c>s that run: one on the text of a function that reads its type runs in its copies alone, each with its own (T33).</summary>
    private List<(AttemptExpression Attempt, IReadOnlyList<KurzType> Read)> AttemptsRun() =>
        attemptReads.Where(a => a.Function is null || !readers.Contains(a.Function)).Select(a => (a.Attempt, a.Read)).ToList();

    /// <summary>U46: the <c>attempt</c>s whose arms of <c>else</c> reported the errors of <see cref="blockErrors"/> at a reading after the first.</summary>
    private readonly HashSet<AttemptExpression> erringAttempts = new(ReferenceEqualityComparer.Instance);

    /// <summary>U46: the node that stands for each <c>attempt</c> this reading met, by its own, and the count of those met of one text in one function.</summary>
    private readonly Dictionary<AttemptExpression, AttemptExpression> placeOf = new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<AttemptExpression, Dictionary<string, int>> placesMet = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// U30: what stands for the actor at every reading of the program, whose symbols each reading makes anew: its declaration, and for an instance
    /// of a generic actor, whose <c>Reason</c> holds its type arguments (T19), the instance of the first reading that met it.
    /// </summary>
    private object PlaceOf(ClassSymbol actor)
    {
        if (actor.Generic is null)
        {
            return actor.Declaration;
        }

        var place = places.Instances.Find(i => ReferenceEquals(i.Declaration, actor.Declaration)
            && Translated(i.TypeArguments).Zip(actor.TypeArguments).All(pair => Types.Same(pair.First, pair.Second)));
        if (place is null)
        {
            places.Instances.Add(place = actor);
        }

        return place;
    }

    /// <summary>U46: the node that stands for <paramref name="a"/> at every reading of the program (<see cref="AttemptPlaces"/>).</summary>
    private AttemptExpression PlaceOf(AttemptExpression a)
    {
        if (!placeOf.TryGetValue(a, out var place))
        {
            var source = (AttemptExpression)a.Origin;
            var function = checking?.FullName ?? string.Empty;
            if (!placesMet.TryGetValue(source, out var functions))
            {
                placesMet.Add(source, functions = new Dictionary<string, int>(StringComparer.Ordinal));
            }

            var before = functions.GetValueOrDefault(function);
            functions[function] = before + 1;
            placeOf.Add(a, place = places.At(a, function, before));
        }

        return place;
    }

    /// <summary>U46: the <c>attempt</c>s of this reading that stand where those of <paramref name="other"/> stand whose arms reported errors.</summary>
    private HashSet<AttemptExpression> AtPlacesOf(Checker other)
    {
        var erring = other.erringAttempts.Select(other.PlaceOf).ToHashSet(ReferenceEqualityComparer.Instance);
        return placeOf.Where(p => erring.Contains(p.Value)).Select(p => p.Key).ToHashSet<AttemptExpression>(ReferenceEqualityComparer.Instance);
    }

    /// <summary>U46: the lambda of no parameter that the block of each <c>attempt</c> is read as, made once for its node.</summary>
    private readonly Dictionary<AttemptExpression, LambdaExpression> attemptBlocks = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// U1: an actor the checker reads is declared as a class is, its body read by the class's code; an actor with a part the build does
    /// not read, or with <c>equal by</c> or a constructor in its body, which no rule gives a meaning (U2), joins the types the checker does
    /// not read (E1), its one diagnostic given by <see cref="RefuseUnreadActors"/>.
    /// </summary>
    private void DeclareActor(TypeDeclaration d)
    {
        actorNames.Add(d.Name);
        if (UnreadActorPart(d) is not null || d.EqualBy.Count > 0 || (d.Members ?? []).OfType<ConstructorDeclaration>().Any())
        {
            unreadActors.Add(d);
            unsupportedTypes.Add(d.Name);
            unsupportedBases[d.Name] = "an actor a data type names (U1)";
            return;
        }

        if (!PerNodeParameters(d))
        {
            CheckStackClause(d);
        }

        DeclareClass(d);
        foreach (var member in d.Members ?? [])
        {
            switch (member)
            {
                case FunctionDeclaration { Property: true } p when (p.Modifiers & Modifiers.Pub) != 0:
                    Report(ErrorIds.ActorFieldPublic, p.Line, $"`{p.Name}` is a `pub` property of the actor `{d.Name}`, whose state nothing outside it reaches: a `pub` method gives it (U8)");
                    break;
                case FieldDeclaration f when (f.Modifiers & Modifiers.Pub) != 0:
                    Report(ErrorIds.ActorFieldPublic, f.Line, $"`{f.Name}` is a `pub` field of the actor `{d.Name}`, whose state nothing outside it reaches: a `pub` method gives it (U8)");
                    break;
            }
        }

        foreach (var f in (d.Members ?? []).OfType<FunctionDeclaration>())
        {
            SyntaxCopy.Walk(f, e =>
            {
                if (e is MemberAccess { Target: ThisExpression t })
                {
                    actorMemberThis.Add(t);
                }
            });
        }
    }

    /// <summary>U71: the reads of a lent field outside the blocks it is lent to, each reported once where it is found (<see cref="ReadLends"/>).</summary>
    private readonly HashSet<Expression> lentReads = new(ReferenceEqualityComparer.Instance);

    /// <summary> U71: the fields that an <c>attempt lend</c> in the code of the actor <paramref name="owner"/> lends to its block, found in
    /// its text, where no name hides a field's (V9), and every use of one outside those blocks but a comparison with <c>null</c> and an
    /// assignment of <c>null</c>, <c>lent-read</c>: the value stands in a heap of its own, which a crash of the block frees whole, so that
    /// nothing outside may hold a part of it. A field that cannot be lent (<see cref="Unlendable"/>) has the error of its <c>attempt
    /// lend</c> alone.
    /// </summary>
    private void ReadLends(ClassSymbol owner)
    {
        var d = owner.Declaration;
        var members = d.Members ?? [];
        void Walk(Action<Expression> visit, Action<Statement>? statements = null)
        {
            foreach (var m in members)
            {
                if (m is FunctionDeclaration f)
                {
                    SyntaxCopy.Walk(f, visit, statements);
                }
                else if (m is FieldDeclaration { Value: { } value })
                {
                    SyntaxCopy.Walk(new ExpressionStatement(m.Line, value), visit, statements);
                }
            }
        }

        var lends = new List<AttemptExpression>();
        Walk(e =>
        {
            if (e is AttemptExpression { Lend: not null } a)
            {
                lends.Add(a);
            }
        });
        var lines = lends.Where(a => owner.Field(a.Lend!) is { } field && !Types.IsError(field.Type) && Unlendable(owner, field) is null).GroupBy(a => a.Lend!, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Min(a => a.Line), StringComparer.Ordinal);
        if (lines.Count == 0)
        {
            return;
        }

        model.RecordLentFields(d, lines);
        static string? Named(Expression e) => Unwrap(e) switch
        {
            NameExpression n => n.Name,
            MemberAccess { Target: ThisExpression, Conditional: false } m => m.Member,
            _ => null,
        };
        var allowed = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (var a in lends)
        {
            SyntaxCopy.Walk(a.Body, e =>
            {
                if (Named(e) == a.Lend)
                {
                    allowed.Add(e);
                }
            }, s =>
            {
                if (s is AssignOrDeclare x && x.Name == a.Lend)
                {
                    allowed.Add(x);
                }
            });
        }

        Walk(e =>
        {
            if (e is BinaryExpression { Operator: TokenKind.EqualEqual or TokenKind.NotEqual } b)
            {
                foreach (var (side, other) in new[] { (b.Left, b.Right), (b.Right, b.Left) })
                {
                    if (Unwrap(other) is NullLiteral)
                    {
                        allowed.Add(Unwrap(side));
                    }
                }
            }
        }, s =>
        {
            if (s is Assignment { Target: var target } set && Unwrap(set.Value) is NullLiteral)
            {
                allowed.Add(Unwrap(target));
            }
        });
        Walk(e =>
        {
            if (e is NameExpression or MemberAccess && Named(e) is { } name && lines.TryGetValue(name, out var line) && !allowed.Contains(e) && lentReads.Add(e))
            {
                Report(ErrorIds.LentRead, e.Line, LentRefused(name, line));
            }
        }, s =>
        {
            if (s is AssignOrDeclare x && lines.TryGetValue(x.Name, out var line) && !allowed.Contains(x) && Unwrap(x.Value) is not NullLiteral)
            {
                Report(ErrorIds.LentRead, x.Line, LentRefused(x.Name, line));
            }
        });
    }

    /// <summary>U71: the text of <c>lent-read</c> for the field <paramref name="name"/>, first lent at <paramref name="line"/>.</summary>
    private string LentRefused(string name, int line) =>
        $"`{name}` is lent to the block of `attempt lend {name}` at {Lined(line)}, and outside such a block an actor only compares it with `null`, before an `attempt` and not in its block, and sets it to `null` (U71)";

    /// <summary>
    /// U71: the field that <c>attempt lend</c> of <paramref name="a"/> names, a <c>mut</c> field of the actor whose method runs the
    /// <c>attempt</c>, whose type is a class, a list or a map with <c>?</c> and which starts as <c>null</c>; null after <c>lend-target</c>,
    /// and with no error of its own where the field's type has one.
    /// </summary>
    private FieldSymbol? LendTarget(AttemptExpression a)
    {
        var name = a.Lend!;
        string why;
        if (CurrentClass() is not { IsActor: true } owner || InStaticMember())
        {
            why = "a field is lent by the code of the actor that holds it, and none runs here";
        }
        else if (frame.IsLambda || parallel is not null || Initializing() is not null)
        {
            why = $"a method of `{owner.Name}` lends its field in its own code, not in a lambda, in the block of an `attempt` or of `on crash`, in a statement of a `parallel` block or in a field's value";
        }
        else if (owner.Field(name) is not { } field)
        {
            why = $"`{owner.Name}` has no field `{name}`";
        }
        else if (Types.IsError(field.Type))
        {
            return null;
        }
        else if (Unlendable(owner, field) is { } refused)
        {
            why = refused;
        }
        else
        {
            return field;
        }

        Report(ErrorIds.LendTarget, a.Line, $"`attempt lend {name}`: {why} (U71)");
        return null;
    }

    /// <summary>U71: why the field <paramref name="field"/> of the actor <paramref name="owner"/>, whose type has no error, is not lent; null where it can be.</summary>
    private static string? Unlendable(ClassSymbol owner, FieldSymbol field)
    {
        if (!field.Mut || field.Body is null)
        {
            return $"the field `{field.Name}` is not a `mut` field of the body of `{owner.Name}`, and a crash in the block sets it to `null`";
        }

        if (Types.NonNull(field.Type) is not (ClassType { Symbol.IsActor: false } or ListType or MapType))
        {
            return $"the field `{field.Name}` is {Types.A(field.Type)}, and a field that is lent is a class, a list or a map with `?`, which a crash in the block sets to `null`";
        }

        return field.Body.Value is { } value && Unwrap(value) is NullLiteral
            ? null
            : $"the field `{field.Name}` does not start as `null`: the value it lends is made in the block, in a heap of its own";
    }

    /// <summary> U72: <c>fail c</c>, which ends the call that the <c>pub</c> method of an actor around it runs with the crash that <c>c</c>
    /// holds, the actor going on (the word assumed): <c>c</c> is a <c>Crashed</c> of <c>std/</c>, and it stands in the method's own code,
    /// since the code of a lambda, of the block of an <c>attempt</c> and of a statement of a <c>parallel</c> block runs apart from the call;
    /// else <c>fail-target</c>.
    /// </summary>
    private void CheckFail(FailStatement f)
    {
        var crash = CheckExpression(f.Crash, null);
        if (crash.IsError)
        {
            return;
        }

        string why;
        if (crash.Type is not DataType { Symbol: { } symbol } || !ReferenceEquals(symbol, StdType("Crashed")))
        {
            why = $"`{f.Crash.Name}` is {Types.A(crash.Type)}, and a call ends with the `Crashed` of an `attempt`";
        }
        else if (frame.IsLambda || parallel is not null || frame.Class is not { IsActor: true } || frame.Method is not { } method || (method.Modifiers & Modifiers.Pub) == 0)
        {
            why = "it ends the call of a `pub` method of an actor, and stands in that method's own code, not in a lambda, in the block of an `attempt` or of `on crash` or in a statement of a `parallel` block";
        }
        else
        {
            return;
        }

        Report(ErrorIds.FailTarget, f.Line, $"`fail {f.Crash.Name}`: {why} (U72)");
    }

    /// <summary> U1: whether the type after an actor's name names an interface without type arguments, and nothing after it, which the file or the prelude
    /// declares (<see cref="fileInterfaces"/>), whose table the actor takes as a class does (K7). The declarations of the file are read
    /// in their order, so that an interface written after the actor is known by its name alone here.
    /// </summary>
    private bool NamesReadInterface(BaseSpecifier b) =>
        b.Arguments is null && b.Type is NamedType { TypeArguments.Count: 0 } n && (interfaces.ContainsKey(n.Name) || fileInterfaces.Contains(n.Name));

    /// <summary> U1: the literal of bytes of the <c>stack</c> clause, read as a <c>long</c> (L14), whose error, <c>inexact-literal</c> or a
    /// size past a <c>long</c>, it reports; whether it reported one. The size is a lower bound the runtime rounds up to its page and raises
    /// to its floor with no message (section 6), so no size the literal can hold is an error of its own; and the values of the type's policy
    /// (U27, <see cref="CheckPolicy"/>), each clause in the order it is written.
    /// </summary>
    private bool CheckStackClause(TypeDeclaration d)
    {
        foreach (var clause in d.Clauses ?? [])
        {
            if (clause.Size is { } size && Types.IsError(CheckExpression(size, Types.Long).Type))
            {
                return true;
            }

            if (clause.Policy is { } policy && CheckPolicy(policy))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary> The first part of an actor's declaration that the build does not read beyond a class's, with its line and what it is; null where there is none: a clause
    /// but <c>stack</c>, a policy and the <c>per node</c> of an actor that writes it once (U51), <c>per cluster</c> with a text of its own, a modifier, type parameters
    /// of a <c>per node</c> actor (a generic actor is read as a generic class is), a type after its name that names no interface the build reads (<see
    /// cref="NamesReadInterface"/>) and a <c>static</c> member (U1), and a modifier of a method but <c>pub</c> (U9). Such a type after the name is named here as a
    /// generic interface, since <see cref="RefuseUnreadActors"/> reads every such type once the types are resolved and leaves an actor to this part only where each is an
    /// interface with no arguments after it; <c>equal by</c> and a constructor in the body are no part of it, being <c>syntax</c> (U2).
    /// </summary>
    private (int Line, string Construct)? UnreadActorPart(TypeDeclaration d)
    {
        if ((d.Clauses ?? []).Any(c => c.Word == "per") && (d.Clauses ?? []).FirstOrDefault(c => c.Policy is { Block: not null }) is { } block)
        {
            return (block.Line, "the block `on crash (c) { ... }` after the name of a `per` actor (U27, U28)");
        }

        var perNode = ClassSymbol.DeclaresPerNode(d);
        if ((d.Clauses ?? []).FirstOrDefault(c => c.Word != "stack" && c.Policy is null && !(perNode && c.Word == "per")) is { } clause)
        {
            return clause is { Word: "per", Words: ["cluster"] }
                ? (clause.Line, "the clause `per cluster` after an actor's name, one actor in the cluster, which needs the directory of section 7 (U1, U51)")
                : (clause.Line, $"the clause `{clause.Word}` after an actor's name (U1)");
        }

        if ((d.Modifiers & Modifiers.Internal) != 0)
        {
            return (d.Line, "the modifier `internal` of an actor (U1)"); // any other word but `pub` is `syntax` (DeclareType)
        }

        if (d.TypeParameters.Count > 0 && perNode)
        {
            // U51, T19: one actor per process, which no `spawn` makes and so no type argument reaches (assumed: the build's reading)
            return (d.Line, "a generic `per node` actor (U51, T19)");
        }

        if (d.Bases.FirstOrDefault(b => !NamesReadInterface(b)) is { } unread)
        {
            return (unread.Line, "a generic interface after an actor's name (U1, T19)"); // arguments after an interface are `syntax` (`ActorDeclarationError`)
        }

        foreach (var member in d.Members ?? [])
        {
            switch (member)
            {
                case FieldDeclaration f when (f.Modifiers & Modifiers.Static) != 0:
                    return (f.Line, "a `static` field of an actor (U1)");
                case FunctionDeclaration f when (f.Modifiers & Modifiers.Static) != 0:
                    return (f.Line, "a `static` method of an actor (U1)");
                case FunctionDeclaration f when (f.Modifiers & ~(Modifiers.Pub | Modifiers.Promise)) != 0:
                    return (f.Line, $"the modifier `{(f.Modifiers & ~(Modifiers.Pub | Modifiers.Promise)).ToString().ToLowerInvariant()}` of an actor's method (U9)");
                default:
                    break;
            }
        }

        return null;
    }

    /// <summary>
    /// U1, U16: once every type is resolved, the one diagnostic of each actor the checker does not read: the language's error of its
    /// declaration where it has one (<see cref="ActorDeclarationError"/>), else <c>not supported</c> at the first part the build does not
    /// read (<see cref="UnreadActorPart"/>), so that the build's limit hides no error of the language (E1). Its types are read with its
    /// type parameters in scope, as a data type's are (<see cref="ResolveData"/>), since T19 declares them for its whole declaration, so
    /// that one named in a type after its name or in a <c>static</c> field's type is no <c>unknown-name</c>; one that holds a constant
    /// names no type (T35).
    /// </summary>
    private void RefuseUnreadActors()
    {
        foreach (var d in unreadActors)
        {
            typeContext = [.. d.TypeParameters.Where(p => p.Constant is null).Select(p => new TypeParameterSymbol(p.Name, p.Line))];
            var error = ActorDeclarationError(d);
            typeContext = null;
            if (!error && UnreadActorPart(d) is { } part)
            {
                NotSupported(part.Line, part.Construct);
            }
        }
    }

    /// <summary> U1, U12: a call through an interface that the actor implements is a message to it, with no word at its
    /// arguments but the <c>move</c> of a parameter written <c>move</c>, which crosses with it, as <c>move-at-call</c> asks for it at the call, since the caller
    /// sees an interface and not an actor, so each method of each such interface takes parameters and gives a result that cross by their written types (<see
    /// cref="CrossingOf"/>), as a Rust trait implemented for an actor's handle takes and gives <c>Send</c> values. Each parameter and each result that does not
    /// cross gets its one error at the interface after the actor's name, and the actor's other methods stand: a pointer or a view <c>pointer-crosses</c> (R19),
    /// else a value that needs a word or never crosses <c>send-needs-word</c>, else a <c>mut</c> parameter <c>mut-in-message</c> (U9), as U16 orders an argument's
    /// errors, else the build's limit <c>not supported</c>, for a parameter written <c>move</c> the one that stands after <c>move</c> at a message's argument (<see
    /// cref="SharedByCount"/>, <see cref="CrossingErrors"/>) <i>(assumed: <c>mut-in-message</c> and <c>pointer-crosses</c> at that line, a reading of I3)</i>.
    /// </summary>
    private void CheckActorInterfaces(ClassSymbol actor)
    {
        foreach (var face in actor.Interfaces)
        {
            face.ByActor = true;
            var line = actor.Declaration.Bases.FirstOrDefault(b => b.Type is NamedType n && n.Name == face.Name)?.Line ?? actor.Line;
            foreach (var m in face.Methods)
            {
                if (Types.IsError(m.ReturnType) || m.Parameters.Any(p => Types.IsError(p.Type)))
                {
                    continue; // the signature carries its own error (E1)
                }

                var method = $"`{face.Name}.{m.Name}`";
                foreach (var p in m.Parameters)
                {
                    var (kind, why, limit, raw) = CrossingOf(p.Type);
                    if (raw is not null)
                    {
                        Report(ErrorIds.PointerCrosses, line, $"`{actor.Name}` implements `{face.Name}`, whose method `{m.Name}` takes {Types.A(p.Type)} at `{p.Name}`, which reaches {raw}, and no pointer or view crosses into an actor (U1, U12, R19)");
                    }
                    else if (kind == ActorCrossing.Never || (kind is ActorCrossing.NeedsWord or ActorCrossing.MoveAlone && !p.Move))
                    {
                        Report(ErrorIds.SendNeedsWord, line, CrossingText(actor, face, m, "takes", p.Type, kind, why));
                    }
                    else if (p.Mut)
                    {
                        Report(ErrorIds.MutInMessage, line, $"`{p.Name}` of {method} is a `mut` parameter, and a call through `{face.Name}` on the actor `{actor.Name}` is a message, which holds no place of its caller's (U1, U9)");
                    }
                    else if ((p.Move ? SharedByCount(p.Type) : limit) is { } unread)
                    {
                        NotSupported(line, $"{unread}{(p.Move ? " after `move`" : "")}, crossing into the actor `{actor.Name}` through {method} (U1, U12)");
                    }
                }

                var result = CrossingOf(m.ReturnType);
                if (result.Raw is not null)
                {
                    Report(ErrorIds.PointerCrosses, line, $"`{actor.Name}` implements `{face.Name}`, whose method `{m.Name}` gives {Types.A(m.ReturnType)}, which reaches {result.Raw}, and no pointer or view crosses back to the caller (U1, U12, R19)");
                }
                else if (result.Kind != ActorCrossing.Crosses)
                {
                    Report(ErrorIds.SendNeedsWord, line, CrossingText(actor, face, m, "gives", m.ReturnType, result.Kind, result.Why));
                }
                else if (result.Limit is not null)
                {
                    NotSupported(line, $"{result.Limit}, crossing out of the actor `{actor.Name}` as the result of {method} (U1, U12)");
                }
            }
        }
    }

    /// <summary> U1, U12 (against the text of <c>send-needs-word</c>): of an actor, a <c>pub</c> method, a message, whose parameter or
    /// result is or holds a value of a type parameter whose limits do not name <c>Crosses</c>, the actor's or one of the method's own
    /// <i>(assumed: the rule for the actor's, read for the method's too)</i>, is <c>param-not-crossing</c> at the line of that
    /// parameter, or of the method for its result, with a text that names the parameter and the limit, since no word at a call makes such
    /// a value cross: each parameter in its order, then the result <i>(assumed: the build's reading)</i>. A type parameter in a field
    /// alone needs no <c>Crosses</c>, and these errors come before the interface's, in U16's order.
    /// </summary>
    private void CheckGenericMessages(ClassSymbol actor)
    {
        foreach (var m in actor.Methods.Values.SelectMany(list => list).Where(f => !f.IsProperty && (f.Declaration!.Modifiers & Modifiers.Pub) != 0).OrderBy(f => f.Line))
        {
            foreach (var p in m.Parameters)
            {
                if (Uncrossing(actor, m, p.Type) is { } t)
                {
                    Report(ErrorIds.ParamNotCrossing, p.Line, $"`{p.Name}` of the message `{actor.Name}.{m.Name}` {(p.Type is TypeParameterType ? "is" : $"is `{p.Type}`, which holds")} a value of `{t.Name}`, and `{t.Name}` crosses into an actor only where its limits name `{CrossesLimit}` (U1, U12, T19)");
                }
            }

            if (Uncrossing(actor, m, m.ReturnType) is { } r)
            {
                Report(ErrorIds.ParamNotCrossing, m.Line, $"the result of the message `{actor.Name}.{m.Name}` {(m.ReturnType is TypeParameterType ? "is" : $"is `{m.ReturnType}`, which holds")} a value of `{r.Name}`, and `{r.Name}` crosses back to the caller only where its limits name `{CrossesLimit}` (U1, U12, T19)");
            }
        }
    }

    /// <summary>U1: the first type parameter of the actor, or of the message itself, whose limits do not name <c>Crosses</c> that the type is or holds; null for none, and for one whose limit was not read (E1).</summary>
    private static TypeParameterSymbol? Uncrossing(ClassSymbol actor, FunctionSymbol message, KurzType type) =>
        actor.TypeParameters.Concat(message.TypeParameters).FirstOrDefault(t => !t.Crosses && !t.LimitUnread && Types.Mentions(type, t, carried: true));

    /// <summary> The text of <c>send-needs-word</c> at the interface after an actor's name: for a type that crosses with <c>copy</c> or
    /// <c>move</c>, the words "`Cache` implements `Store`, whose method `Get` takes `List&lt;int&gt;`,
    /// which crosses into an actor only with `copy` or `move` (U12)", and the same with "gives" for a result;
    /// for a type that never crosses, the same head with the reason it never does, a result's text naming its way back to
    /// the caller, as the result's <c>pointer-crosses</c> does <i>(assumed: no text of the pass names that kind)</i>; for a handle and
    /// a type that reaches one, the first text with <c>move</c> alone (S5).
    /// </summary>
    private static string CrossingText(ClassSymbol actor, InterfaceSymbol face, FunctionSymbol m, string verb, KurzType type, ActorCrossing kind, string? why)
    {
        var head = $"`{actor.Name}` implements `{face.Name}`, whose method `{m.Name}` {verb} `{type}`";
        return kind == ActorCrossing.Never
            ? $"{head}, which never crosses {(verb == "gives" ? "back to the caller" : "into an actor")}: it reaches {why} (U1, U12)"
            : $"{head}, which crosses into an actor only with {(kind == ActorCrossing.MoveAlone ? "`move`" : "`copy` or `move`")} (U12)";
    }

    /// <summary> The language's error of an actor's declaration, the first in the order of its words (U16), reported; whether it has one. Each type after its name in
    /// turn: an actor the file declares, read or not, is <c>syntax</c> before the type is resolved, so that an actor that is its own base, and each of two actors
    /// that are each the other's, gets it, and so is any other type that is no interface, a base, which an actor has none of (U1, assumed: the id, a reading
    /// of the build), and so are arguments after an interface, as after a class's name (K10); then <c>equal by</c> and, in the body's order, a
    /// constructor (U2), a <c>pub</c> field's or property's <c>actor-field-public</c> (U8) and a <c>static</c> field's error (<see cref="StaticActorFieldError"/>).
    /// </summary>
    private bool ActorDeclarationError(TypeDeclaration d)
    {
        if (PerNodeParameters(d))
        {
            return true;
        }

        foreach (var b in d.Bases)
        {
            if (b.Type is NamedType n && actorNames.Contains(n.Name))
            {
                Report(ErrorIds.Syntax, b.Line, $"the actor `{n.Name}` after the name of the actor `{d.Name}`, which names interfaces alone and has no base, is text no rule gives a meaning (U1, E4)");
                return true;
            }

            var type = Resolve(b.Type);
            if (Types.IsError(type))
            {
                return true; // `unknown-name` (V10), where it is resolved, or a type of another kind the checker does not read, said `not supported` at its declaration; the actor's own base is not reported then
            }

            if (type is not InterfaceType)
            {
                Report(ErrorIds.Syntax, b.Line, $"`{type}` after the name of the actor `{d.Name}`, which names interfaces alone and has no base, is text no rule gives a meaning (U1, E4)");
                return true;
            }

            if (b.Arguments is not null)
            {
                Report(ErrorIds.Syntax, b.Line, $"arguments after the interface `{type}` after the name of the actor `{d.Name}`, where an interface has no constructor to take them, are text no rule gives a meaning (U1, K10, E4)");
                return true;
            }
        }

        if (CheckStackClause(d))
        {
            return true;
        }

        if (d.EqualBy.Count > 0)
        {
            Report(ErrorIds.Syntax, d.Line, "`equal by` on an actor, whose `==` is that of the actor its reference names, is text no rule gives a meaning (U2, E4)");
            return true;
        }

        foreach (var member in d.Members ?? [])
        {
            switch (member)
            {
                case ConstructorDeclaration c:
                    Report(ErrorIds.Syntax, c.Line, "a constructor in the body of an actor, whose constructor is its primary one, is text no rule gives a meaning (U2, E4)");
                    return true;
                case FunctionDeclaration { Property: true } p when (p.Modifiers & Modifiers.Pub) != 0:
                    Report(ErrorIds.ActorFieldPublic, p.Line, $"`{p.Name}` is a `pub` property of the actor `{d.Name}`, whose state nothing outside it reaches: a `pub` method gives it (U8)");
                    return true;
                case FieldDeclaration f when (f.Modifiers & (Modifiers.Pub | Modifiers.Static)) == Modifiers.Pub:
                    Report(ErrorIds.ActorFieldPublic, f.Line, $"`{f.Name}` is a `pub` field of the actor `{d.Name}`, whose state nothing outside it reaches: a `pub` method gives it (U8)");
                    return true;
                case FieldDeclaration f when (f.Modifiers & Modifiers.Static) != 0 && StaticActorFieldError(d, f):
                    return true;
                default:
                    break;
            }
        }

        return false;
    }

    /// <summary> U51, T31 and T32 (assumed, at their defaults): a parameter of the primary constructor of a <c>per node</c> actor is
    /// <c>syntax</c> at the first one, since its one actor starts at its first message, which gives it no argument, as a class's name
    /// where a value stands is (E4); <c>()</c> with none is read. It stands in the head, before the clauses and the body, so that it is
    /// the declaration's first error in the order of its words (U16); whether it reported it.
    /// </summary>
    private bool PerNodeParameters(TypeDeclaration d)
    {
        if (!ClassSymbol.DeclaresPerNode(d) || d.PrimaryConstructor is not [var first, ..])
        {
            return false;
        }

        Report(ErrorIds.Syntax, first.Line, $"`{d.Name}` is declared `per node`, and its one actor starts at its first message, `{d.Name}.M(...)`, with no argument: a parameter of its constructor is text no rule gives a meaning (U51, E4)");
        return true;
    }

    /// <summary> A <c>static</c> field of an actor the checker does not read: <c>pub</c> before it is <c>actor-field-public</c>, its word
    /// read before <c>static</c> (U8, U16), and <c>static mut</c>, or a type that is or holds a class, or an interface's type, a function
    /// type or a type parameter, read by its written type (<see cref="MayHoldClass"/>), is <c>static-state</c>, as K18 reads a class's field
    /// (<see cref="ResolveStaticField"/>; U1, assumed: K18's reading of <c>static</c> state); whether it has its error, reported here or,
    /// for a type that resolves to none, where the type is resolved. A field whose type is not written is a <c>static mut</c> one, the one
    /// field the front end reads without a type (K7 with V2), and is <c>static-state</c> by its <c>mut</c>, so that the type read here is
    /// always written, as K18 reads a class's.
    /// </summary>
    private bool StaticActorFieldError(TypeDeclaration d, FieldDeclaration f)
    {
        if ((f.Modifiers & Modifiers.Pub) != 0)
        {
            Report(ErrorIds.ActorFieldPublic, f.Line, $"`{f.Name}` is a `pub` field of the actor `{d.Name}`, whose state nothing outside it reaches: a `pub` method gives it (U8)");
            return true;
        }

        if ((f.Modifiers & Modifiers.Mut) != 0)
        {
            Report(ErrorIds.StaticState, f.Line, $"`{f.Name}` is a `static mut` field of the actor `{d.Name}`, which holds no `static` state (U1, K18)");
            return true;
        }

        if (f.Type is null)
        {
            return false;
        }

        var type = Resolve(f.Type);
        var held = new HashSet<ClassSymbol>();
        ClassesHeld(type, held, []);
        if (held.Count > 0)
        {
            Report(ErrorIds.StaticState, f.Line, $"the `static` field `{f.Name}` of the actor `{d.Name}` would hold an instance of `{held.First().Name}`, which lives in one actor's heap (U1, K18)");
            return true;
        }

        if (MayHoldClass(type))
        {
            Report(ErrorIds.StaticState, f.Line, $"the `static` field `{f.Name}` of the actor `{d.Name}` is of type `{type}`, which may hold a class instance whatever the program puts there: a `static` field is read by its written type (U1, K18)");
            return true;
        }

        return Types.IsError(type);
    }

    /// <summary>U12: what a value of a type does where it crosses into an actor or back out of it as a result.</summary>
    private enum ActorCrossing
    {
        /// <summary>It crosses with no word.</summary>
        Crosses,

        /// <summary>It reaches a mutable class instance, and crosses with <c>copy</c> or <c>move</c> alone.</summary>
        NeedsWord,

        /// <summary> It reaches a file, a listener, a stream or a half of one, and crosses with <c>move</c> alone, since two actors
        /// that held one would have no order for its bytes.
        /// </summary>
        MoveAlone,

        /// <summary>It reaches a value of an interface's type or a function value the checker does not see, which no word makes cross.</summary>
        Never,
    }

    /// <summary> U12: how a value of the type crosses, with why where it does not cross with no word, the build's limit it reaches, null where it reaches none, and the first pointer or view of an atomic type
    /// it reaches, null where it reaches none, which no word makes cross, <c>pointer-crosses</c>. A type is read through the items of a list, the keys and values of a map, the cases of a union, the fields of
    /// a data value and of a class, a type derived from it among them (D6, K6), an instance of a generic class's fields with its type arguments put in (T19), and the target of a <c>weak</c> reference, which
    /// crosses where its target does, as Rust's <c>Send</c> is structural: a <c>mut</c> field needs a word, and an interface's type and a function type are read by their written type and never cross. A value
    /// of a type parameter whose limits name <c>Crosses</c> crosses with no word (record section 6), and a file, a listener, a stream or a half of one with <c>move</c> alone (S5). A value of any other
    /// type parameter, a hasher, a command, a child process, a pointer, a view and a class of <c>std/</c>, which is no class of the file (W1), <c>HttpRequest</c> among them, are the build's limits, a
    /// pointer's and a view's standing where a call that is no message copies them or a block of <c>on crash</c> reads them; a map whose keys reach a class instance is none, since its copy hashes each key
    /// again.
    /// </summary>
    private (ActorCrossing Kind, string? Why, string? Limit, string? Raw) CrossingOf(KurzType type)
    {
        var (kind, why, limit, raw) = (ActorCrossing.Crosses, (string?)null, (string?)null, (string?)null);
        var classes = new HashSet<ClassSymbol>();
        var data = new HashSet<DataSymbol>();
        var named = new HashSet<UnionSymbol>();
        void Meet(ActorCrossing k, string reason)
        {
            if (k > kind)
            {
                (kind, why) = (k, reason);
            }
        }

        void Walk(KurzType t)
        {
            switch (t)
            {
                case FunctionType:
                    Meet(ActorCrossing.Never, $"a function value, `{t}`, which crosses only as a lambda the sending function shows, the argument itself or bound to an immutable local variable");
                    break;
                case InterfaceType:
                    Meet(ActorCrossing.Never, $"a value of the interface `{t}`, which may hold a mutable class instance whatever the program puts there");
                    break;
                case WeakRefType w:
                    Walk(w.Target);
                    break;
                case ClassType c when !classDeclared.Contains(c.Symbol.Declared): // T19: an instance of a generic class of the file is read by its fields
                    limit ??= $"an instance of `{c.Symbol.Name}`, a class of `std/`";
                    break;
                case ClassType c:
                    foreach (var k in classDeclared.Where(x => x.HasBaseOrIs(c.Symbol)).Prepend(c.Symbol).Where(classes.Add))
                    {
                        foreach (var f in k.Fields)
                        {
                            if (f.Mut)
                            {
                                Meet(ActorCrossing.NeedsWord, $"an instance of `{k.Name}`, whose field `{f.Name}` is `mut`");
                            }

                            Walk(f.Type);
                        }
                    }

                    break;
                case ListType l:
                    Walk(l.Element);
                    break;
                case MapType m:
                    Walk(m.Key);
                    Walk(m.Value);
                    break;
                case UnionType { Named: { } n } when !named.Add(n):
                    break; // D22: a named union entered already adds nothing, so one that holds itself through a list or a map ends here
                case UnionType u:
                    foreach (var c in u.Cases)
                    {
                        Walk(c);
                    }

                    break;
                case DataType d when data.Add(d.Symbol):
                    foreach (var held in PartsOf(d)) // D6: a derived type's value stands where its base's does
                    {
                        Walk(held);
                    }

                    break;
                case DataType d:
                    foreach (var a in HeldArguments(d))
                    {
                        Walk(a);
                    }

                    break;
                case TypeParameterType { Symbol.Crosses: true }:
                    break; // U1, T19: every type it stands for crosses with no word (record section 6)
                case TypeParameterType:
                    limit ??= $"a value of the type parameter `{t}`";
                    break;
                case PointerType or AtomicType: // R19: a view, as the pointer it holds
                    raw ??= $"{Types.A(t)}";
                    limit ??= $"{Types.A(t)}";
                    break;
                case HandleType:
                    Meet(ActorCrossing.MoveAlone, Types.A(t));
                    break;
                case HasherType or CommandType or ChildProcessType or CFunctionType:
                    limit ??= $"{Types.A(t)}";
                    break;
                default:
                    break; // a number, a `bool`, a `char`, a string, a time, an enum, a flags set, `null` and an actor's reference
            }
        }

        Walk(type);
        return (kind, why, limit, raw);
    }

    /// <summary> U12: how the argument crosses into the slot of the type <paramref name="slot"/>: a function value by what it captures where
    /// the checker sees its lambda (<see cref="SeenLambda"/>), and by its written type otherwise, so that any other value of a function type
    /// never crosses (a named function is no value, F11); every other argument by the slot's type, which a message holds (<see
    /// cref="CrossingOf"/>). What a lambda captures crosses with no word or it does not cross, since no word at the argument makes a function
    /// value cross (§6). Beside the build's limit, the limit that stands after <c>move</c> too (<see cref="SharedByCount"/>), and the
    /// pointer or view it reaches, a capture's among them.
    /// </summary>
    private (ActorCrossing Kind, string? Why, string? Limit, string? Shared, string? Raw) ArgumentCrossing(Argument a, KurzType slot)
    {
        if ((Types.NonNull(slot) ?? slot) is FunctionType)
        {
            if (SeenLambda(a.Value) is { } l)
            {
                model.RecordCrossingLambda(a.Value, l); // whose environment the crossing copies
                var (kind, why, limit, shared, raw) = (ActorCrossing.Crosses, (string?)null, (string?)null, (string?)null, (string?)null);
                foreach (var captured in model.LambdaOf(l).Captures)
                {
                    var (k, w, s, r) = CrossingOf(captured.Type);
                    if (k != ActorCrossing.Crosses && kind == ActorCrossing.Crosses)
                    {
                        (kind, why) = (ActorCrossing.Never, $"a lambda that captures `{captured.Name}`, {w}");
                    }

                    limit ??= s;
                    shared ??= SharedByCount(captured.Type);
                    raw ??= r is null ? null : $"a lambda that captures `{captured.Name}`, which reaches {r}";
                }

                return (kind, why, limit, shared, raw);
            }
        }

        var (crossing, reason, limited, pointer) = CrossingOf(slot);
        return (crossing, reason, limited, SharedByCount(slot), pointer);
    }

    /// <summary>
    /// U12: the first hasher, command or child process that a value of the type holds, or handle in a class of <c>std/</c>, or the first value of a type
    /// parameter whose limits do not name <c>Crosses</c>, read on the function's text, which the copy of its function for such a type
    /// argument makes one of them, read as <see cref="CrossingOf"/> reads a type, through a class of <c>std/</c>'s fields too,
    /// <c>HttpRequest</c>'s body among them, and an instance of a generic class's fields with its type arguments put in (T19); null where it
    /// holds none.
    /// The build copies none of them: its copy keeps the sender's block and counts it once more (<c>Emit/Emitter.Copies.cs</c>),
    /// so that the receiver would hold a count of a block of the sender's heap, which the sender's restart or end frees, and the build's
    /// <c>not supported</c> stands for such a value after <c>move</c> as with no word (<see cref="CrossingErrors"/>). A handle outside a class of
    /// <c>std/</c> crosses with <c>move</c> into a block of its own (S5), and one inside stays with its class, which does not cross
    /// <i>(assumed: S5 names a stream, a listener and a file)</i>.
    /// </summary>
    private string? SharedByCount(KurzType type)
    {
        var classes = new HashSet<ClassSymbol>();
        var data = new HashSet<DataSymbol>();
        var named = new HashSet<UnionSymbol>();
        var library = 0; // the classes of `std/` around the type being read
        string? First(IEnumerable<KurzType> types) => types.Select(Find).FirstOrDefault(s => s is not null);
        string? OfLibrary(ClassSymbol symbol)
        {
            library++;
            var found = First(symbol.Fields.Select(f => f.Type));
            library--;
            return found;
        }

        string? Find(KurzType t) => t switch
        {
            HandleType when library == 0 => null,
            HandleType or HasherType or CommandType or ChildProcessType => Types.A(t),
            WeakRefType w => Find(w.Target),
            ListType l => Find(l.Element),
            MapType m => First([m.Key, m.Value]),
            UnionType { Named: { } n } when !named.Add(n) => null, // D22: a named union entered already adds nothing, so one that holds itself through a list or a map ends here
            UnionType u => First(u.Cases),
            DataType d when data.Add(d.Symbol) => First(PartsOf(d)),
            DataType d => First(HeldArguments(d)),
            ClassType c when !classDeclared.Contains(c.Symbol.Declared) => classes.Add(c.Symbol) ? OfLibrary(c.Symbol) : null,
            ClassType c when classes.Add(c.Symbol) => First(classDeclared.Where(x => x.HasBaseOrIs(c.Symbol)).Prepend(c.Symbol).SelectMany(k => k.Fields).Select(f => f.Type)),
            TypeParameterType { Symbol.Crosses: true } => null, // U1, T19: every type it stands for meets `Crosses`, which no limit of the build meets (record section 6)
            TypeParameterType => $"a value of the type parameter `{t}`",
            _ => null,
        };
        return Find(type);
    }

    /// <summary>
    /// U12: the lambda the checker sees for a function value in the function that gives it: one written there, or
    /// the one an immutable local variable was declared with.
    /// </summary>
    private LambdaExpression? SeenLambda(Expression value) => Unwrap(value) switch
    {
        LambdaExpression l => l,
        NameExpression n when model.IsVariable(n) && model.VariableOf(n) is { Kind: VariableKind.Local, Mut: false } v => model.DeclaringNode(v) switch
        {
            AssignOrDeclare d => Unwrap(d.Value) as LambdaExpression,
            VariableDeclaration { Value: { } bound } => Unwrap(bound) as LambdaExpression,
            _ => null,
        },
        _ => null,
    };

    /// <summary> U12, U16: the stage of the arguments of a message or of an actor's constructor, after the own error of each argument (E1), in
    /// the order of U16: of the first argument that does not cross, at its argument, <c>pointer-crosses</c> where it reaches a pointer or a
    /// view, with a word or with none, before its <c>send-needs-word</c>, since no word makes it cross (U12, assumed), else
    /// <c>send-needs-word</c>, then in the order the arguments are written, the words of <c>move</c> (<see cref="MessageMove"/>:
    /// <c>move-at-call</c>, <c>move-reachable</c> and a later argument's <c>used-after-move</c>) and <c>mut-in-message</c> of a <c>mut</c>
    /// parameter, which <paramref name="mutInMessage"/> reports, and after every argument the build's <c>not supported</c> of the first value
    /// it does not make cross (<see cref="CrossingOf"/>; after <c>move</c>, <see cref="SharedByCount"/>), so that the build's limit hides no
    /// error of the language (E1); then each <c>move</c> ends what it sends. Whether it reported one.
    /// </summary>
    private bool CrossingErrors(CallExpression c, CallInfo info, Func<int, KurzType> slotType, Func<int, bool> slotMut, Func<int, bool> slotMove, string callee, Action<int> mutInMessage, string? subject = null)
    {
        for (var i = 0; i < c.Arguments.Count; i++)
        {
            if (info.Binding[i] is var bound && bound >= 0 && slotMut(bound) != c.Arguments[i].Mut)
            {
                return true; // E1, U16: the argument's own `mut-at-call` (M7), which the call's check reported, stands alone
            }
        }

        var limits = new string?[c.Arguments.Count];
        for (var i = 0; i < c.Arguments.Count; i++)
        {
            var slot = info.Binding[i];
            if (slot < 0 || slotMut(slot))
            {
                continue;
            }

            var a = c.Arguments[i];
            var (kind, why, limit, shared, raw) = ArgumentCrossing(a, slotType(slot));
            limits[i] = a.Word == ArgumentWord.Move ? shared : limit;
            if (raw is not null)
            {
                Report(ErrorIds.PointerCrosses, a.Line, $"{subject ?? $"{ArgumentText(a, i)} of `{callee}`"} reaches {raw}, which crosses into no actor, with a word or with none: a pointer and a view stand on memory the language does not follow (U12, R19)");
                return true;
            }

            if (kind == ActorCrossing.Never
                || (kind == ActorCrossing.NeedsWord && a.Word is not (ArgumentWord.Copy or ArgumentWord.Move))
                || (kind == ActorCrossing.MoveAlone && a.Word != ArgumentWord.Move))
            {
                var what = subject ?? $"{ArgumentText(a, i)} of `{callee}`";
                Report(ErrorIds.SendNeedsWord, a.Line, kind switch
                {
                    ActorCrossing.NeedsWord => $"{what} reaches {why}, and crosses into an actor only with `copy` before it, for a deep copy, or `move` (U12)",
                    ActorCrossing.MoveAlone => $"{what} {(slotType(slot) is HandleType ? "is" : "reaches")} {why}, and crosses into an actor only with `move` before it, which ends every path to it here: it has no copy, since two actors that held it would have no order for its bytes (U12, S5)",
                    _ => $"{what} reaches {why}, and no word makes it cross into an actor: pass a value, a `data` value or an immutable class instance in its place, or a lambda that captures only such values (U12)",
                });
                return true;
            }
        }

        var moves = new List<(Argument Argument, VariableSymbol? Variable, System.Collections.Immutable.ImmutableHashSet<int> Ends)>();
        for (var i = 0; i < c.Arguments.Count; i++)
        {
            var slot = info.Binding[i];
            if (slot < 0)
            {
                continue;
            }

            if (slotMut(slot))
            {
                mutInMessage(slot);
                return true;
            }

            if (MessageMove(c, i, slotMove(slot), moves))
            {
                return true;
            }
        }

        for (var i = 0; i < c.Arguments.Count; i++)
        {
            // the build's limit; after `move` it stands only for a hasher, a command, a child process or a handle in a class of `std/`, which the
            // copy would share by its count, a block of the sender's heap that the sender's restart or end frees (`SharedByCount`), and for a value
            // of a type parameter, which the copy of its function for such a type argument makes one of them, and is set aside for the
            // rest, which the move's copy brings whole into the receiver's heap or which holds no counted block
            if (limits[i] is { } limit)
            {
                NotSupported(c.Arguments[i].Line, c.Arguments[i].Word == ArgumentWord.Move
                    ? $"{limit} after `move`, crossing into an actor, which this build would share by its count with the sender's heap, as with `copy` or no word (U12)"
                    : $"{limit}, crossing into an actor (U12)");
                return true;
            }
        }

        foreach (var (a, variable, _) in moves)
        {
            HeldElsewhere(a.Value, variable);
        }

        EndMoved(moves);
        return false;
    }

    /// <summary>The text of an argument in an error: its name or <c>this</c>, else its place among the arguments.</summary>
    private static string ArgumentText(Argument a, int i) => Text(a.Value) is var text && text != "..."
        ? $"the argument `{text}`"
        : $"the argument {(i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)}";

    /// <summary>
    /// U2: <c>spawn Counter(1)</c> makes the actor's state with the arguments of its primary constructor, the call recorded as the
    /// class's construction (K1), which cross into the actor as a message's arguments do (U12, <see cref="CrossingErrors"/>), and gives
    /// its reference, wherever an expression stands; <c>spawn</c> of anything else is <c>type-mismatch</c> (U14).
    /// </summary>
    private Typed CheckSpawn(SpawnExpression s)
    {
        if (s.Call.Callee is MemberAccess { ByName: null, Target: var before } behind)
        {
            // F10: the actor of a folder that the file uses stands as a name alone here
            if (!CheckExpression(before, null).IsError)
            {
                Report(ErrorIds.Syntax, s.Line, $"`spawn` stands before the name of an actor, and `{behind.Member}` is behind a value: only a folder that a `use` line names stands before an actor's name (U2, F10)");
            }

            CheckArgumentsLoosely(s.Call);
            return Typed.Error;
        }

        var alone = NamedAlone(s.Call.Callee)!;
        var name = alone.AsType ?? alone.Name; // K7: behind `spawn` a name is the type, whatever member has it too
        ClassSymbol? symbol;
        if (std is not null && name.StartsWith(Parser.StdName, StringComparison.Ordinal))
        {
            std.classes.TryGetValue(name[Parser.StdName.Length..], out symbol); // J14: the job of `every`, an actor of `std/` that its template spawns
        }
        else
        {
            classes.TryGetValue(name, out symbol);
        }

        if (symbol is null || !symbol.IsActor)
        {
            if (IsUnreadName(name))
            {
                CheckArgumentsLoosely(s.Call); // its declaration was said `not supported` (E1)
            }
            else if (symbol is not null || dataTypes.ContainsKey(name) || interfaces.ContainsKey(name) || enums.ContainsKey(name) || flagsTypes.ContainsKey(name) || functions.ContainsKey(name) || Lookup(name).Variable is not null)
            {
                Report(ErrorIds.TypeMismatch, s.Line, $"`{name}` is no actor, and `spawn` makes an actor (U2, U14)");
                CheckArgumentsLoosely(s.Call);
            }
            else
            {
                Report(ErrorIds.UnknownName, s.Line, $"`{name}` is not declared (V10)");
                CheckArgumentsLoosely(s.Call);
            }

            return Typed.Error;
        }

        if (symbol.PerNode)
        {
            // U51, T31 and T32 (assumed): no `spawn` makes a `per node` actor, as U14 refuses one of what it cannot make
            Report(ErrorIds.TypeMismatch, s.Line, $"`{name}` is declared `per node`: its one actor stands per process and starts at its first message, `{name}.M(...)`, and `spawn` makes none (U51, U14)");
            CheckArgumentsLoosely(s.Call);
            return Typed.Error;
        }

        var outer = spawning;
        spawning = s.Call;
        Push();
        var state = CheckExpression(s.Call, null);
        var reported = Pop(commit: true).Exists(Fails);
        spawning = outer;
        // J15: the job of `every` takes the use's body as a lambda, so that an error of its crossing names the body, not the job's argument
        var subject = name.StartsWith(Parser.StdName, StringComparison.Ordinal) ? "the body of `every`, which its job runs," : null;
        var made = state.Type is ClassType { Symbol: var instance } ? instance : symbol; // T19: of a generic actor, the instance its type arguments give
        if (state.IsError || CrossingErrors(s.Call, model.CallOf(s.Call), j => made.Constructor[j].Field.Type, _ => false, _ => false, name, _ => { }, subject))
        {
            return Typed.Error; // U12: the constructor's arguments cross as a call's do
        }

        RecordWaits(s.Call); // section 6: the heap of a `spawn` made before an argument that can wait is freed at its builder's crash

        if (s.Policy is { } policy && !reported && CheckPolicy(policy))
        {
            return Typed.Error; // U25, U16: the policy is read after the arguments, as it is written after them
        }

        // T19: the child is the instance, and in generic code, whose type arguments a call gives, the generic actor
        if (RestartsWithout(s, made))
        {
            return Typed.Error;
        }

        if (s.Policy is { Block: not null } block && CheckCrashBlock(block, made.TypeArguments.Any(ThrowSets.Open) ? symbol : made))
        {
            return Typed.Error; // U28: the block is read after the arguments, as it is written after them
        }

        return new Typed(new ActorType(made));
    }

    /// <summary> U22, section 6: a <c>spawn</c> of an actor whose policy can restart it, the one after the <c>spawn</c>, else the type's, else
    /// <c>on crash restart</c> (U25, U27), a block that decides among them (U28), gives its constructor an argument that has no copy, a file, a
    /// listener, a stream or a value that reaches one: <c>restart-needs-copy</c> at the argument, since a restart gives the constructor its
    /// arguments again. Whether it reported one.
    /// </summary>
    private bool RestartsWithout(SpawnExpression s, ClassSymbol made)
    {
        var policy = s.Policy ?? made.Declaration.Clauses?.FirstOrDefault(c => c.Policy is not null)?.Policy;
        if (policy is not null && policy.Word is not ("restart" or "block"))
        {
            return false;
        }

        var info = model.CallOf(s.Call);
        for (var i = 0; i < s.Call.Arguments.Count; i++)
        {
            if (info.Binding[i] is var slot && slot >= 0 && CrossingOf(made.Constructor[slot].Field.Type) is { Kind: ActorCrossing.MoveAlone, Why: var why })
            {
                var a = s.Call.Arguments[i];
                Report(ErrorIds.RestartNeedsCopy, a.Line, $"{ArgumentText(a, i)} of `{made.Name}` {(made.Constructor[slot].Field.Type is HandleType ? "is" : "reaches")} {why}, which has no copy, and the policy of `{made.Name}` can restart it, which gives the constructor its arguments again: write `on crash stop` after the `spawn`, or give the actor {why} in a message (U22, U25)");
                return true;
            }
        }

        return false;
    }

    /// <summary> U28 to U31: the block of a policy, <c>on crash (c) { ... }</c>, of the actor <paramref name="child"/>, read as the body of a lambda of its one parameter, the crash, a <c>Crashed</c> of <c>std/</c> whose <c>Reason</c> is the child's
    /// (section 5): where it stands at <c>spawn</c>, it takes the variables around it by value and reads the fields of the actor whose code spawns, as a lambda there does (F15, K7; assumed: S7), and after a type's name it reads what a top-level
    /// function reads (F16; assumed: S6); each path of it ends with a decision or a <c>throw</c>, and one that ends with neither is <c>missing-return</c>, as for a lambda whose path ends with no value (F3). Whether it reported an
    /// error or a <c>not supported</c>, the one other diagnostic that reaches the block's list, a warning going to the lints. The <c>Reason</c> read is the one the reading before found (<see cref="Check(ProgramSyntax, DiagnosticBag)"/>): at the
    /// first reading it is the runtime's error type alone and what the block reports is dropped, as it is at a reading made only for the sets of one whose errors stand in blocks alone. A <c>Reason</c> with a type the crossing copy does not copy
    /// (U12) is <c>not supported</c>, as the copy that brings it into the supervisor's heap is not built.
    /// </summary>
    private bool CheckCrashBlock(CrashPolicy policy, ClassSymbol child)
    {
        var l = policy.Block!;
        var crashed = std?.Model.DataTypes.FirstOrDefault(d => d.Name == "Crashed");
        var error = std?.Model.DataTypes.FirstOrDefault(d => d.Name == "RuntimeError");
        if (crashed is null || error is null)
        {
            NotSupported(policy.Line, "the block `on crash (c) { ... }` in a file read without `std/`, which declares `Crashed` (U30)");
            return true;
        }

        // T19: an instance whose type arguments hold another block's `Reason` is one that the readings before did not meet
        IReadOnlyList<KurzType> reason = reasons is not null && reasons.TryGetValue(PlaceOf(child), out var found) ? Translated(found) : [new DataType(error, [])];
        if (reasons is not null && reason.FirstOrDefault(t => t is TypeParameterType || CrossingOf(t) is { Kind: ActorCrossing.Never or ActorCrossing.MoveAlone } or { Limit: not null }) is { } uncopied)
        {
            NotSupported(policy.Line, $"a block of `on crash` whose child can throw {Types.A(uncopied)}, which the crossing copy does not bring into the supervisor's heap (U30, U12)");
            return true;
        }

        crashBlocks.Add((policy, child, reason));
        var type = new DataType(crashed, [Types.Union(reason)]);
        var outer = frame;
        Push();
        frame = new Frame
        {
            IsLambda = true,
            Deciding = true,
            Outer = outer,
            CapturedScope = outer.Scope,
            ReturnType = Types.Void,
            Line = l.Line,
            TypeParameters = outer.TypeParameters,
            Reserved = outer.Reserved,
            Known = Unchangeable(outer.Known), // N3 with F15, as a lambda's
            Moves = MoveState.Empty.With(moved: outer.Moves.Moved), // U12, as a lambda's
        };
        var parameter = DeclareParameter(l.Parameters[0].Name, type, false, l.Parameters[0].Line, l.Parameters[0]);
        if (CheckBlock(l.BlockBody!) == Flow.Completes)
        {
            Report(ErrorIds.MissingReturn, l.Line, "a path of the block of `on crash` ends with no decision, `restart`, `stop` or `escalate` (U29, F3)");
        }

        ReportUnused(frame.Scope);
        var block = frame;
        frame = outer;
        var popped = Pop(commit: reasons is not null && !quietBlocks);
        if (reasons is not null && !quietBlocks && popped.Any(d => d.IsError))
        {
            blockErrors.UnionWith(popped.Where(d => d.IsError));
            erringBlocks.Add(policy);
        }

        model.RecordLambda(l, Lambda([parameter], block.Captures.ToList(), new FunctionType([type], Types.Void)), checking);
        model.RecordCrashReason(type.TypeArguments[0]);
        return popped.Exists(Fails) && reasons is not null && !quietBlocks;
    }

    /// <summary> U27, U28: the block of a policy after the name of each actor the checker reads, the type's default, read as the body of a
    /// top-level function reads (F16; assumed: S6), with no supervisor in scope.
    /// </summary>
    private void CheckTypeBlocks()
    {
        foreach (var symbol in classDeclared.Where(c => c.IsActor))
        {
            if (symbol.Declaration.Clauses?.FirstOrDefault(c => c.Policy is { Block: not null })?.Policy is { } policy)
            {
                frame = new Frame { ReturnType = Types.Void, Line = policy.Line, Reserved = ReservedAt(policy.Line) };
                CheckCrashBlock(policy, symbol);
            }
        }
    }

    /// <summary>
    /// U30: the types of a <c>Reason</c> the reading before found, with the symbols of this reading: a type of the file, of the built-in
    /// types among them, an actor's reference by its actor's class, which the file's classes hold, by the symbol this reading made of its
    /// declaration, and a type of <c>std/</c>, whose checker both readings share, as it is.
    /// </summary>
    private List<KurzType> Translated(IReadOnlyList<KurzType> types) => types.Select(Translated).ToList();

    private KurzType Translated(KurzType t) => t switch
    {
        DataType d => new DataType(dataTypes.TryGetValue(d.Symbol.Name, out var s) && ReferenceEquals(s.Declaration, d.Symbol.Declaration) ? s : d.Symbol, d.TypeArguments.Select(Translated).ToList()),
        ClassType { Symbol: { Generic: { } g } c } when classes.TryGetValue(g.Name, out var s) && ReferenceEquals(s.Declaration, g.Declaration) => new ClassType(s.Instance(Translated(c.TypeArguments))),
        ClassType c => new ClassType(classes.TryGetValue(c.Symbol.Name, out var s) && ReferenceEquals(s.Declaration, c.Symbol.Declaration) ? s : c.Symbol),
        ActorType { Symbol: { Generic: { } g } c } when classes.TryGetValue(g.Name, out var s) && ReferenceEquals(s.Declaration, g.Declaration) => new ActorType(s.Instance(Translated(c.TypeArguments))),
        ActorType a => new ActorType(classes.TryGetValue(a.Symbol.Name, out var s) && ReferenceEquals(s.Declaration, a.Symbol.Declaration) ? s : a.Symbol),
        EnumType e => new EnumType(enums.TryGetValue(e.Symbol.Name, out var s) && ReferenceEquals(s.Declaration, e.Symbol.Declaration) ? s : e.Symbol),
        FlagsType f => new FlagsType(flagsTypes.TryGetValue(f.Symbol.Name, out var s) && ReferenceEquals(s.Declaration, f.Symbol.Declaration) ? s : f.Symbol),
        InterfaceType i => new InterfaceType(interfaces.TryGetValue(i.Symbol.Name, out var s) && ReferenceEquals(s.Declaration, i.Symbol.Declaration) ? s : i.Symbol),
        ListType l => new ListType(Translated(l.Element)),
        MapType m => new MapType(Translated(m.Key), Translated(m.Value)),
        UnionType { Named: { } n } => unions.TryGetValue(n.Name, out var s) && ReferenceEquals(s.Declaration, n.Declaration) ? s.Type : t, // D22
        UnionType u => Types.Union(u.Cases.Select(Translated)),
        WeakRefType w => new WeakRefType((ClassType)Translated(w.Target)),
        _ => t, // a type that holds no symbol of the file; a function type, a pointer or a type parameter, which no copy brings over, is refused above
    };

    /// <summary>
    /// U26: the values of a policy's knobs, each a constant the emitter reads, reported; whether one has an error. <c>after</c> takes a duration
    /// above 0 and at most the cap of 30 s, <c>max</c> an <c>int</c> of at least 1 and its <c>in</c> a duration above 0, each written as a
    /// literal, with its sign where it has one (the parser's); a value past its bound and any other literal there are <c>type-mismatch</c>, as
    /// a value of one type where another is required (T1), and a literal's own error, <c>inexact-literal</c> or <c>constant-overflow</c> (L10,
    /// L14), stands as it does elsewhere (section 6, "Policy at <c>spawn</c>"; the bounds assumed, as Akka's backoff supervisor refuses a
    /// minimum of 0 or past its maximum and Erlang's a period below 1).
    /// </summary>
    private bool CheckPolicy(CrashPolicy p)
    {
        if (p.After is { } after && !Duration(after, "the first pause after `after`", 30_000_000_000))
        {
            return true;
        }

        if (p.Max is { } max)
        {
            if (max is not (IntegerLiteral or UnaryExpression { Operand: IntegerLiteral }))
            {
                Report(ErrorIds.TypeMismatch, max.Line, "the count after `max` is an `int`, `max 10 in 1min` (U26)");
                return true;
            }

            var count = CheckExpression(max, Types.Int);
            if (count.IsError)
            {
                return true;
            }

            if (max is UnaryExpression || count.Constant is IntegerConstant { Value: var n } && n < 1)
            {
                Report(ErrorIds.TypeMismatch, max.Line, "the count after `max` is at least 1: `on crash stop` ends the actor at its first crash (U26)");
                return true;
            }

            if (!Duration(p.Within!, "the window after `in`", long.MaxValue))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>U26: a knob's duration, a literal of a time unit (L14) above 0 and at most <paramref name="most"/> nanoseconds; whether it is one.</summary>
    private bool Duration(Expression literal, string what, long most)
    {
        var unit = literal switch
        {
            UnitLiteral u => u.Value.Unit,
            UnaryExpression { Operand: UnitLiteral u } => u.Value.Unit,
            _ => null,
        };
        if (unit is null || !CoreWords.IsDurationUnit(unit))
        {
            Report(ErrorIds.TypeMismatch, literal.Line, $"{what} is a duration, a number with a unit of time, `1s` (U26, L14)");
            return false;
        }

        var typed = CheckExpression(literal, Types.Duration);
        if (typed.IsError)
        {
            return false;
        }

        if (literal is UnaryExpression || typed.Constant is IntegerConstant { Value: var ns } && (ns <= 0 || ns > most))
        {
            Report(ErrorIds.TypeMismatch, literal.Line, most == long.MaxValue
                ? $"{what} is a duration above 0 (U26)"
                : $"{what} is a duration above 0 and at most 30 s, the cap of the growing pause (U26)");
            return false;
        }

        return true;
    }

    /// <summary> U2: an actor's name called without <c>spawn</c> is <c>spawn-required</c>, but a <c>per node</c> actor's, which no
    /// <c>spawn</c> makes (U51), and which the build says <c>not supported</c> to, since T27 to T33, name no id for it.
    /// </summary>
    private bool SpawnRequired(ClassSymbol symbol, CallExpression c)
    {
        if (!symbol.IsActor || ReferenceEquals(c, spawning))
        {
            return false;
        }

        if (symbol.PerNode)
        {
            NotSupported(c.Line, $"the name of the `per node` actor `{symbol.Name}` called as a function, which neither spawns it nor calls a method of it (U51, U2)");
            CheckArgumentsLoosely(c);
            return true;
        }

        Report(ErrorIds.SpawnRequired, c.Line, $"`{symbol.Name}` is an actor; make it with `spawn {symbol.Name}(...)` (U2)");
        CheckArgumentsLoosely(c);
        return true;
    }

    /// <summary>
    /// U6: <c>send c.Add(1)</c>, wherever a statement stands, a call of an actor's <c>pub</c> method through its reference, or of its own
    /// method inside it, a lambda in its methods among it, through the lambda's <c>this</c> (U11), recorded as
    /// <see cref="CallKind.ActorSend"/>; a method with a result is <c>send-result</c>, a <c>void</c> with cases beside it among
    /// them (U7), and anything else after <c>send</c> is <c>syntax</c> (U14). A message to its own method takes what one through a
    /// reference takes: its arguments cross (U12), and then a <c>mut</c> parameter is <c>mut-in-message</c> (U11, assumed: U11 read
    /// as it holds for a call through a reference, U9), in U16's order (<see cref="CallActor"/>).
    /// </summary>
    private void CheckSend(SendStatement s)
    {
        var outer = sending;
        sending = s.Call;
        var typed = CheckWhole(s.Call, () => CallResult(s.Call, null)); // U6: every case of the result, which nobody receives
        sending = outer;
        CallRan();
        RecordThrough(s.Call, typed);
        if (typed.IsError || model.TryCallOf(model.IsChainCall(s.Call, out var chain) ? chain.Call : s.Call) is not { } call) // N5: after `?.`, the call it is read as
        {
            return;
        }

        if (call.Kind == CallKind.Method && call.Function?.Owner is { IsActor: true } own)
        {
            var f = call.Function;
            if (CrossingErrors(s.Call, call, j => Types.Substitute(f.Parameters[j].Type, call.Map), j => f.Parameters[j].Mut, j => f.Parameters[j].Move, $"{own.Name}.{f.Name}", j =>
                Report(ErrorIds.MutInMessage, s.Line, $"`{f.Parameters[j].Name}` of `{own.Name}.{f.Name}` is a `mut` parameter, and a message, as this `send` makes, holds no place of the code that sent it (U9, U11)")))
            {
                return;
            }

            call = call with { Kind = CallKind.ActorSend, Target = new ActorType(own) }; // U11: the actor's own method, which `this` alone calls
            RecordWaits(s.Call);
            model.RecordCall(s.Call, call);
        }

        if (call.Kind != CallKind.ActorSend)
        {
            // U1: a call through an interface waits whatever the value holds, and the text names it
            Report(ErrorIds.Syntax, s.Line, call.Function?.Interface is { } face
                ? $"`send` stands before a call of an actor's method, `send c.Add(1)`, and `{face.Name}.{call.Function.Name}` is a call through an interface, which waits whatever the value holds (U1, U6, U14)"
                : "`send` stands before a call of an actor's method, `send c.Add(1)` (U6, U14)");
            return;
        }

        if (!Types.IsVoid(call.Function!.ReturnType))
        {
            var callee = s.Call.Callee is MemberAccess m ? $"{Text(m.Target)}.{m.Member}" : call.Function.Name;
            Report(ErrorIds.SendResult, s.Line, $"`{callee}` gives a result that a `send` would drop; call it, or have `{call.Function.Name}` give nothing ({(call.Function.ReturnType is UnionType ? "U6, U7" : "U6")})");
        }
    }

    /// <summary>The text of a receiver in a message, its name or <c>this</c>; <c>...</c> for any other expression.</summary>
    private static string Text(Expression e) => e switch
    {
        NameExpression n => n.Name,
        ThisExpression => "this",
        ParenthesizedExpression p => Text(p.Inner),
        _ => "...",
    };

    /// <summary> U4, U9: a call of an actor's method through its reference: a <c>pub</c> one alone is seen (U9), else <c>not-visible</c>;
    /// it waits for its result, wherever a call stands, and is <see cref="CallKind.ActorCall"/>, or <see cref="CallKind.ActorSend"/> after
    /// <c>send</c> (U6). Its arguments cross (U12), then a <c>mut</c> parameter is <c>mut-in-message</c> (U9), in U16's order (<see
    /// cref="CrossingErrors"/>), as rustc reads <c>Send</c> in its type check before its borrow check; then its result crosses where it
    /// waits, a <c>send</c> dropping it (U6): a result that does not cross with no word is <c>send-needs-word</c> at the call, since no
    /// word can stand at a result, as rustc asks <c>Send</c> of a task's output as of its input.
    /// </summary>
    private Typed CallActor(ActorType type, MemberAccess m, CallExpression c, KurzType? expected)
    {
        var symbol = type.Symbol;
        var send = ReferenceEquals(c, sending);
        if (MethodsOf(symbol, m.Member) is not { } methods)
        {
            if (symbol.Field(m.Member) is not null)
            {
                Report(ErrorIds.NotVisible, m.Line, $"`{m.Member}` is a field of the actor `{symbol.Name}`, which nothing outside it reaches (U8)");
            }
            else
            {
                Report(ErrorIds.UnknownName, m.Line, $"`{symbol.Name}` has no method `{m.Member}` (V10)");
            }

            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        var seen = methods.Where(f => (f.Declaration!.Modifiers & Modifiers.Pub) != 0).ToList();
        if (seen.Count == 0)
        {
            Report(ErrorIds.NotVisible, m.Line, $"`{m.Member}` of the actor `{symbol.Name}` is private to it: a method takes messages with `pub` (U9, F9)");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        var typed = ResolveCall(seen, c, expected, out var picked, CallKind.Method);
        if (typed.IsError || picked is null)
        {
            return typed;
        }

        var read = model.CallOf(c); // T19, section 4: with the type arguments the call gives the method's own type parameters
        if (CrossingErrors(c, read, j => Types.Substitute(picked.Parameters[j].Type, read.Map), j => picked.Parameters[j].Mut, j => picked.Parameters[j].Move, $"{symbol.Name}.{picked.Name}", j =>
            Report(ErrorIds.MutInMessage, m.Line, $"`{picked.Parameters[j].Name}` of `{symbol.Name}.{picked.Name}` is a `mut` parameter, and a message through a reference holds no place of its caller's (U9)")))
        {
            return Typed.Error;
        }

        if (!send) // U6: a `send` drops the result, so nothing of it crosses, and its result is `send-result`
        {
            var given = Types.Substitute(picked.ReturnType, read.Map);
            var (kind, why, limit, raw) = CrossingOf(given);
            if (raw is not null)
            {
                Report(ErrorIds.PointerCrosses, m.Line, $"`{symbol.Name}.{picked.Name}` gives {Types.A(given)}, which reaches {raw}, and no pointer or view crosses back to the caller (U12, R19)");
                return Typed.Error;
            }

            if (kind != ActorCrossing.Crosses)
            {
                var instead = kind == ActorCrossing.MoveAlone
                    ? "a handle goes to another actor as an argument of a message, with `move` before it (U12, S5)"
                    : "give a value, a `data` value or an immutable class instance (U12)";
                Report(ErrorIds.SendNeedsWord, m.Line, $"`{symbol.Name}.{picked.Name}` gives {Types.A(given)}, which {(picked.ReturnType is HandleType ? "is" : "reaches")} {why}, and no word can stand at a result to make it cross back to the caller: {instead}");
                return Typed.Error;
            }

            if (limit is not null)
            {
                NotSupported(m.Line, $"{limit}, crossing out of an actor as the result of `{symbol.Name}.{picked.Name}` (U12)");
                return Typed.Error;
            }
        }

        RecordWaits(c);
        model.RecordCall(c, model.CallOf(c) with { Kind = send ? CallKind.ActorSend : CallKind.ActorCall, Target = type });
        return typed;
    }

    /// <summary> U51, U55 (assumed: T31 and T33, at their defaults): a call of a method through the name of a <c>per node</c> actor,
    /// <c>Cache.Get(1)</c>, or after <c>send</c>, read as a call through a reference to its one actor is (<see cref="CallActor"/>; U4,
    /// U6, U9, U12), inside the actor's own methods too, where it is a message as one through the reference <c>this</c> gives is (U10),
    /// and recorded as <see cref="CallInfo.ByName"/>, so that the emitter finds or starts that actor (U52).
    /// </summary>
    private Typed CallByName(ClassSymbol symbol, MemberAccess m, CallExpression c, KurzType? expected)
    {
        var typed = CallActor(new ActorType(symbol), m, c, expected);
        if (!typed.IsError && model.TryCallOf(c) is { Kind: CallKind.ActorCall or CallKind.ActorSend } info)
        {
            model.RecordCall(c, info with { ByName = true });
        }

        return typed;
    }

    /// <summary>
    /// U4, U17: each argument of the message or the <c>spawn</c> <paramref name="c"/> that runs a call as it is evaluated (<see cref="Calls"/>),
    /// which can wait, recorded for the emitter, which builds the message in a heap of its own where any argument is such, and lists the
    /// heap of the <c>spawn</c> with its builder where such an argument is its first crossing one or comes after it (U12, U21; section
    /// 6, assumed there). The arguments written
    /// at the call are all: a parameter's default is a constant expression (F12), which runs no call and cannot wait.
    /// </summary>
    private void RecordWaits(CallExpression c)
    {
        foreach (var a in c.Arguments.Where(a => !a.Mut && Calls(a.Value)))
        {
            model.RecordWaitingArgument(a.Value);
        }
    }

    /// <summary> U39, U41: the clause <c>within d</c> on a call bounds a call of an actor's method through a reference that waits (U4), its bound read as a block's
    /// is (U40, <see cref="CheckBound"/>, <see cref="Positive"/>), after the call's arguments, and recorded as one that can wait where it runs a call, as an
    /// argument is (<see cref="RecordWaits"/>); on any other call, a <c>send</c>'s (U6), a function's, a class's method's or an actor's own method called inside
    /// it, it is <c>syntax</c>, as <c>send</c> before what is no call of an actor's method is (U14) (U41; assumed: T11), the bound then read with no diagnostic, as
    /// is that of a call that reported its own error (U41, E1; assumed: a reading of the build), so that a variable it reads counts as read.
    /// </summary>
    private void CallClause(CallExpression c, Expression bound, Typed result)
    {
        if (result.IsError)
        {
            CheckLoosely(bound);
            return;
        }

        var kind = model.TryCallOf(c)?.Kind;
        if (kind != CallKind.ActorCall)
        {
            Report(ErrorIds.Syntax, bound.Line, kind == CallKind.ActorSend
                ? "`within` bounds a call that waits, and a `send` waits for nothing (U41, U6)"
                : "`within` after a call bounds a call of an actor's method through a reference, which waits, and this call is none (U41, U4)");
            CheckLoosely(bound);
            return;
        }

        CheckBound(bound);
        Positive(bound, "the bound of the call's `within`", "U41, U40");
        if (Calls(bound))
        {
            model.RecordWaitingArgument(bound);
        }
    }

    /// <summary> U58: <c>vouch</c> stands before a call of an actor's method through a reference that waits (U4), whose edge it takes out of
    /// U56's graph (<see cref="CallLoops"/>); before any other call, a <c>send</c>'s (U6), a function's, a class's method's or an actor's own
    /// method called inside it (U10), it is <c>syntax</c>, as <c>within</c> on such a call is (U39); before a call through the name of a
    /// <c>per node</c> actor, which reaches its one actor, always the same instance, it is <c>syntax</c> too (U51, per node 1); before a call
    /// through an interface that an actor of the program implements (<see cref="InterfaceSymbol.ByActor"/>) it stands and takes the call's
    /// edges to every implementer out of U56's graph, and before one through an interface that only classes implement it is <c>syntax</c>, as
    /// before a plain call (U1); whether the call is one that waits, the <c>syntax</c> reported where it is none.
    /// </summary>
    private bool Vouched(CallExpression c)
    {
        var info = model.TryCallOf(c);
        if (info is { Kind: CallKind.ActorCall, ByName: false } or { Kind: CallKind.Method, Function.Interface.ByActor: true })
        {
            return true;
        }

        Report(ErrorIds.Syntax, c.Vouch, info?.Kind switch
        {
            CallKind.ActorSend => "`vouch` stands before a call that waits, and a `send` waits for nothing (U58, U6)",
            CallKind.ActorCall => "`vouch` stands before a call through the name of a `per node` actor, which reaches its one actor, always the same instance, and no other to vouch for (U58, U51)",
            _ => "`vouch` stands before a call of an actor's method through a reference, which waits, and this call is none (U58, U4)",
        });
        return false;
    }

    /// <summary> U39, U41: the clause <c>within d</c> on a declaration bounds every call through a reference of a message, a <c>pub</c> method of an
    /// actor (U4, U9), its number literal, its sign included, read as a block's bound is (U40, <see cref="CheckBound"/>, <see cref="Positive"/>; U41,
    /// assumed: a reading of the build); on any other declaration, a function's, a class's, a data type's or an interface's method, or an actor's
    /// method without <c>pub</c>, it is <c>syntax</c>, as <c>send</c> before what is no call of an actor's method is (U14) (U41; assumed: T11). An
    /// actor the checker does not read has its one diagnostic (<see cref="RefuseUnreadActors"/>; U41, E1; assumed: a reading of the build), and a
    /// <c>static</c> method of an actor its <c>not supported</c> (U1). The clause <c>when condition</c> stands on a message alone too, any other
    /// declaration <c>syntax</c> at its line (U67).
    /// </summary>
    private void CheckDeclarationClauses(IReadOnlyList<Statement> statements)
    {
        foreach (var s in statements)
        {
            var (declarations, actor) = s switch
            {
                FunctionDeclaration f => (new List<FunctionDeclaration> { f }, false),
                TypeDeclaration t when !unreadActors.Contains(t) => ((t.Members ?? []).OfType<FunctionDeclaration>().ToList(), t.Kind == TypeDeclarationKind.Actor),
                _ => (new List<FunctionDeclaration>(), false),
            };
            foreach (var f in declarations)
            {
                var message = actor && (f.Modifiers & Modifiers.Pub) != 0;
                if (f.When is { } when && !message)
                {
                    Report(ErrorIds.Syntax, when.Line, $"`when` on a declaration holds back the calls of a message, a `pub` method of an actor, and `{f.Name}` is none (U67, U4, U9): write it on such a method, or an `if` in the body");
                }

                if (f.Within is not { } bound)
                {
                    continue;
                }

                if (message)
                {
                    frame = new Frame { IsTopLevel = true, ReturnType = Types.Void, Line = f.Line };
                    CheckBound(bound);
                    Positive(bound, "the bound of the declaration's `within`", "U41, U40");
                    continue;
                }

                Report(ErrorIds.Syntax, bound.Line, $"`within` on a declaration bounds the calls of a message, a `pub` method of an actor, and `{f.Name}` is none (U41, U4, U9)");
            }
        }
    }

    /// <summary>U8: a member of an actor's reference read without a call: its fields are no one's outside it, and a method named without a call is no value (F11).</summary>
    private Typed ActorMember(ActorType type, string member, int line)
    {
        if (type.Symbol.Field(member) is not null)
        {
            Report(ErrorIds.NotVisible, line, $"`{member}` is a field of the actor `{type.Symbol.Name}`, which nothing outside it reaches (U8)");
            return Typed.Error;
        }

        if (MethodsOf(type.Symbol, member) is not null)
        {
            NotSupported(line, "a method of an actor as a value, named without a call (U4, F11)");
            return Typed.Error;
        }

        Report(ErrorIds.UnknownName, line, $"`{type.Symbol.Name}` has no member `{member}` (V10)");
        return Typed.Error;
    }

    /// <summary>U8: an assignment into a path through an actor's reference, <c>c.count = 1</c>, is <c>not-visible</c> at its field.</summary>
    private bool AssignsThroughActor(Assignment a, List<MemberAccess> members)
    {
        if (members.FirstOrDefault(m => PathType(m.Target) is ActorType) is not { } through)
        {
            return false;
        }

        var owner = (ActorType)PathType(through.Target)!;
        Report(ErrorIds.NotVisible, through.Line, $"`{through.Member}` of the actor `{owner.Symbol.Name}` is no one's outside it (U8)");
        CheckLoosely(a.Target, a.Value);
        return true;
    }

    /// <summary>U10: <c>this</c> as a value inside an actor, not before a member, is the actor's own reference.</summary>
    private bool ActorThisAsValue(ThisExpression t) => CurrentClass() is { IsActor: true } && !actorMemberThis.Contains(t);

    /// <summary> U46: <c>attempt { ... }</c> where it stands as a value or a statement: the union of its value (<see
    /// cref="AttemptResult"/>), read by section 5's rules as a call's union is, the block's value its success, which stands where the
    /// <c>attempt</c> stands, and its <c>Crashed</c> a case after it, which leaves the function, its return type listing it, or is kept
    /// where a written union type or a <c>match</c> keeps the cases (O2, O3, O9; assumed: T18).
    /// </summary>
    private Typed CheckAttempt(AttemptExpression a, KurzType? expected, bool keepCases)
    {
        var result = AttemptResult(a, expected);
        if (result.IsError || result.Type is not UnionType u || keepCases && (expected is null || Types.KeepsCases(expected, u)))
        {
            return result;
        }

        Propagate(u.Cases.Skip(1), a.Line);
        return new Typed(u.Cases[0]);
    }

    /// <summary> U46 to U48: the whole value of <c>attempt { ... }</c>, the union of the value its block gives and <c>Crashed</c> of std,
    /// whose <c>Reason</c> is every type the block's code can throw with the runtime's error type, as a block of <c>on crash</c> reads its
    /// child's (U30; assumed: the small defaults), the one the reading before found (<see cref="Check(ProgramSyntax, DiagnosticBag)"/>): at
    /// the first reading it is the <c>Reason</c> of a <c>Crashed</c> that the type expected of it or the return type of the function around it
    /// names, else the runtime's error type alone, so that a program whose <c>Reason</c> settles there reports nothing at that reading. The
    /// block is read as the body of a lambda of no parameter (U47, U48; assumed: T19 and T20): its one expression, where it is
    /// one, gives its value, else its <c>return</c>; it takes the variables around it by value where it starts, and each field of the class
    /// whose method runs it that it names through a variable of its own, which the field's value is taken into at its start, so that an
    /// assignment of either is <c>capture-assign</c> (F11); and what it takes crosses into the child as a message's arguments do (U12): a
    /// value whose type needs a word only after <c>copy</c> or <c>move</c>, as the argument of a call, else <c>capture-needs-word</c> at the
    /// name (<see cref="AttemptCaptures"/>), a variable it takes with <c>move</c> ending where it starts (<see cref="AttemptTakes"/>, <see
    /// cref="EndTaken"/>); a pointer or a view of an atomic type that it takes, or that its value reaches, is <c>pointer-crosses</c>, as for a
    /// message (U12). A value that may be <c>null</c> is the union's first case whole, as D9 keeps one (section 4), so that the <c>attempt</c>
    /// of an <c>int?</c> is an <c>int? | Crashed</c> and its success an <c>int?</c>. A block that holds one block alone, the block a keyword's
    /// use fills into its template's <c>attempt</c>, <c>retry</c>'s body among them, is read as that block, so that a body of one expression
    /// gives its value (J4, J14; assumed: the build's reading).
    /// </summary>
    private Typed AttemptResult(AttemptExpression a, KurzType? expected)
    {
        if (!retryFirsts.TryGetValue(a, out var first))
        {
            return AttemptRead(a, expected);
        }

        // J4, J14: the `loop` of a use of `retry` runs the body in its first `attempt` and a copy of it in the second, so that what the
        // second reports again of the first is dropped, each error of the body one error at its line (E1; assumed: the build's reading),
        // while two errors of the body that are alike stay two
        Push();
        var result = AttemptRead(a, expected);
        var found = Pop(commit: false);
        if (ReferenceEquals(first, a))
        {
            retryFound[a] = found;
        }
        else if (retryFound.TryGetValue(first, out var reported))
        {
            var again = new List<Diagnostic>(reported);
            found = [.. found.Where(d => !again.Remove(d))];
        }

        foreach (var d in found)
        {
            retryBody.Add(d);
            Add(d);
        }

        return result;
    }

    /// <summary> U46: the type <paramref name="name"/> of <c>std/</c>, <c>Crashed</c> or <c>RuntimeError</c>, as <c>std/</c>'s checker made
    /// it, or as this checker made it where it checks <c>std/</c> itself, whose templates the check at the declaration reads (J2, J14);
    /// null in another file read without <c>std/</c>.
    /// </summary>
    private DataSymbol? StdType(string name) => (std ?? (readsStd ? this : null))?.Model.DataTypes.FirstOrDefault(d => d.Name == name);

    /// <summary>The whole value of <c>attempt { ... }</c>, as <see cref="AttemptResult"/> gives it.</summary>
    private Typed AttemptRead(AttemptExpression a, KurzType? expected)
    {
        var crashed = StdType("Crashed");
        var error = StdType("RuntimeError");
        if (crashed is null || error is null)
        {
            NotSupported(a.Line, "`attempt { ... }` in a file read without `std/`, which declares `Crashed` (U46)");
            return Typed.Error;
        }

        IReadOnlyList<KurzType> reason = reasons is not null && reasons.TryGetValue(PlaceOf(a), out var found)
            ? Translated(found)
            : ProvisionalReason(expected, crashed) ?? [new DataType(error, [])];
        if (reasons is not null && reason.FirstOrDefault(t => t is TypeParameterType || CrossingOf(t) is { Kind: ActorCrossing.Never } or { Limit: not null }) is { } uncopied)
        {
            NotSupported(a.Line, $"an `attempt` whose block can throw {Types.A(uncopied)}, which the crossing copy does not bring into the heap of the code that waits (U50, U12)");
            return Typed.Error;
        }

        VariableSymbol? lent = null;
        FieldSymbol? lends = null;
        if (a.Lend is { } name)
        {
            if (LendTarget(a) is not { } target)
            {
                return Typed.Error;
            }

            lends = target;
            lent = new VariableSymbol(name, target.Type, true, VariableKind.Parameter, a.Line) { Read = true }; // U71: the field itself, as a `mut` parameter of the block
        }

        if (AttemptTakes(a) is not { } takes)
        {
            return Typed.Error;
        }

        if (!attemptBlocks.TryGetValue(a, out var block))
        {
            var body = a.Body;
            List<SourceSpan> texts = [body.Span];
            while (body.Statements is [Block { Parallel: false, Own: false, Expands: null } inner])
            {
                body = inner; // J4, J14: the block a use fills, alone in the block of its template's `attempt`
                texts.Add(body.Span);
            }

            attemptBlocks[a] = block = body.Statements is [ExpressionStatement only]
                ? new LambdaExpression(a.Line, [], only.Expression, null) { Texts = [.. texts, only.Span] }
                : new LambdaExpression(a.Line, [], null, a.Body);
        }

        model.RecordAttemptLambda(block);
        var names = new List<NameExpression>();
        SyntaxCopy.Walk(a.Body, e =>
        {
            if (e is NameExpression n)
            {
                names.Add(n);
            }
        });
        var fields = new List<(VariableSymbol Variable, FieldSymbol Field)>();
        var scope = frame.Scope;
        frame.Scope = new Scope { Parent = scope };
        foreach (var n in names)
        {
            if (n.Name != a.Lend && fields.All(f => f.Variable.Name != n.Name) && Lookup(n.Name, capture: false).Variable is null && ImplicitField(n.Name) is { } field)
            {
                if (CurrentClass() is { } holder && model.LentAt(holder, n.Name) is > 0 and var lentAt)
                {
                    if (!lentReads.Contains(n)) // U71: a comparison with `null`, which `ReadLends` lets pass in the actor's own code
                    {
                        Report(ErrorIds.LentRead, n.Line, LentRefused(n.Name, lentAt));
                    }

                    frame.Scope = scope;
                    return Typed.Error;
                }

                var taken = new VariableSymbol(n.Name, Types.Read(field.Type), false, VariableKind.Parameter, a.Line);
                frame.Scope.Variables[n.Name] = taken; // U47: the field by value at the block's start, through a variable the block captures
                fields.Add((taken, field));
            }
        }

        var typed = CheckLambda(block, null, attempt: a, takes: takes, lent: lent);
        frame.Scope = scope;
        if (typed.IsError)
        {
            return Typed.Error;
        }

        var info = model.LambdaOf(block);
        if (CurrentClass() is { } owner && info.Captures.Any(v => v.Name == "this"))
        {
            NotSupported(a.Line, $"an `attempt` whose block names `this`, a method or a property of `{owner.Name}`, which this build does not take into the child (U47)");
            return Typed.Error;
        }

        if (AttemptCaptures(a, info, names, fields))
        {
            return Typed.Error;
        }

        var value = info.Type.Result;
        if (value is UnionType && Types.NonNull(value) is null or UnionType)
        {
            NotSupported(a.Line, $"an `attempt` whose block gives {Types.A(value)}, a union, which the union of its value does not keep apart from `Crashed` (U46)");
            return Typed.Error;
        }

        if (!Types.IsVoid(value) && CrossingOf(value) is { Raw: { } pointer })
        {
            Report(ErrorIds.PointerCrosses, a.Line, $"the block of `attempt` gives {Types.A(value)}, which reaches {pointer}, and no pointer or view crosses back to the code that waits (U47, U12, R19)");
            return Typed.Error;
        }

        if (!Types.IsVoid(value) && CrossingOf(value) is { Kind: ActorCrossing.Never or ActorCrossing.MoveAlone } or { Limit: not null })
        {
            NotSupported(a.Line, $"an `attempt` whose block gives {Types.A(value)}, which this build does not bring back into the heap of the code that waits (U47, U12)");
            return Typed.Error;
        }

        var ended = retryFirsts.ContainsKey(a) ? [] : takes; // the body of a `retry` takes a copy for each run, and ends nothing
        if (!EndTaken(ended))
        {
            return Typed.Error;
        }

        attemptReads.Add((a, reason, checking));
        var crash = new DataType(crashed, [Types.Union(reason)]);
        var alike = Types.Same(Types.NonNull(value) ?? value, crash);
        if (alike && reasons is not null)
        {
            // a block that gives a `Crashed` of the same `Reason`, or one that may be `null`: the union would list the case once (N1, D9), and a
            // crash would not be told from the value (assumed); said where the `Reason` is known, the first reading
            // taking the two as two
            NotSupported(a.Line, $"an `attempt` whose block gives {Types.A(value)}, which the union of its value does not keep apart from the `Crashed` of its crash (U46)");
            return Typed.Error;
        }

        var union = alike ? new UnionType([value, crash]) : (UnionType)Types.Union([value, crash]);
        model.RecordAttempt(a, new AttemptInfo(block, union, fields, fields.Count > 0 || lends is not null ? ThisVariable() : null, [.. ended.Select(t => t.Variable)], lends)); // `this`, read where the block starts, by the lambdas around it too
        if (lent is not null)
        {
            model.RecordLent(block, lent);
        }

        model.RecordCrashReason(crash.TypeArguments[0]);
        RecordWritten(a, block, crash); // T19, T33 (issue K1095)
        return new Typed(union);
    }

    /// <summary>
    /// U46: the <c>Reason</c> an <c>attempt</c> is read with at the first reading, the start of the readings' fixed point and no rule of
    /// the language: the cases of the <c>Reason</c> of a <c>Crashed</c> that the type <paramref name="expected"/> of it names, else the
    /// return type of the function around it, which a <c>Crashed</c> that propagates goes to; null where neither names one.
    /// </summary>
    private IReadOnlyList<KurzType>? ProvisionalReason(KurzType? expected, DataSymbol crashed)
    {
        foreach (var type in new[] { expected, frame.IsTopLevel ? null : frame.ReturnType })
        {
            var cases = type is UnionType u ? u.Cases : type is null ? [] : [type];
            if (cases.OfType<DataType>().FirstOrDefault(d => ReferenceEquals(d.Symbol, crashed)) is { } named)
            {
                return named.TypeArguments[0] is UnionType r ? r.Cases : [named.TypeArguments[0]];
            }
        }

        return null;
    }

    /// <summary> U47 with Z5: the variables around the block of <paramref name="a"/> that a <c>move</c> in the block names, each with the first
    /// such argument, which the block takes as the statement of a <c>parallel</c> block does (<see cref="EndTaken"/>), a <c>move</c> in the
    /// block of an <c>attempt</c> or in a statement of a <c>parallel</c> block inside it among them, at any depth, to which the block hands the
    /// instance on, as a block that a statement of a <c>parallel</c> block or the block of an <c>attempt</c> holds takes it from them; the body
    /// of a <c>retry</c> takes each as <c>copy</c> for each run, with the warning <c>move-copies</c> at its <c>move</c>, from the code around
    /// it, a block that took the variable among it, and for a block inside the body, which takes that run's copy.
    /// A <c>move</c> in a lambda of the block is that
    /// lambda's, <c>move-reachable</c> as any lambda's of what it captures (U12). Null after a <c>not supported</c> at the first <c>move</c> of
    /// a form this build does not take: of a field of the class whose code runs the <c>attempt</c>, and those <see
    /// cref="MoveLimit"/> names. Where it says one, each variable around the block that the block names counts as read, so that the block left
    /// unread reports no <c>unused-variable</c> (V5) beside the build's limit.
    /// </summary>
    private List<(VariableSymbol Variable, Argument Argument)>? AttemptTakes(AttemptExpression a)
    {
        var moves = new List<Argument>();
        var named = new List<VariableSymbol>();
        var lambdas = new HashSet<NameExpression>(ReferenceEqualityComparer.Instance); // a `move` in a lambda of the block
        void Moved(Statement s, Action<NameExpression> found) => SyntaxCopy.Walk(s, e =>
        {
            if (e is CallExpression c)
            {
                foreach (var x in c.Arguments.Where(x => x.Word == ArgumentWord.Move && Unwrap(x.Value) is NameExpression))
                {
                    found((NameExpression)Unwrap(x.Value));
                }
            }
        });
        SyntaxCopy.Walk(a.Body, e =>
        {
            switch (e)
            {
                case NameExpression name when Lookup(name.Name, capture: false).Variable is { } variable:
                    named.Add(variable);
                    break;
                case CallExpression c:
                    moves.AddRange(c.Arguments.Where(x => x.Word == ArgumentWord.Move && Unwrap(x.Value) is NameExpression));
                    break;
                case LambdaExpression l:
                    Moved(new ExpressionStatement(l.Line, l), n => lambdas.Add(n));
                    break;
                default:
                    break;
            }
        });

        var takes = new List<(VariableSymbol Variable, Argument Argument)>();
        foreach (var x in moves.OrderBy(x => x.Line))
        {
            var n = (NameExpression)Unwrap(x.Value);
            if (n.Name == a.Lend)
            {
                continue; // U71: the lent field in the block, a `mut` parameter of its own, whose `move` the block's own check reads
            }

            string? limit;
            if (Lookup(n.Name, capture: false).Variable is not { } variable)
            {
                limit = lambdas.Contains(n) || ImplicitField(n.Name) is null ? null : $"of the field `{n.Name}` of `{CurrentClass()?.Name}`, whose code runs the `attempt`, which the block takes by value at its start and this build does not take out of the instance (U47)";
            }
            else if (lambdas.Contains(n) || Types.IsError(variable.Type))
            {
                continue;
            }
            else
            {
                limit = MoveLimit(a, variable);
                if (limit is null && retryFirsts.ContainsKey(a))
                {
                    retryMoves.Add(n);
                }

                if (limit is null && takes.All(t => !ReferenceEquals(t.Variable, variable)))
                {
                    takes.Add((variable, x));
                    if (retryFirsts.TryGetValue(a, out var first) && ReferenceEquals(first, a))
                    {
                        // once for the body, which the second `attempt` of the template copies (J4), and once for the text where the
                        // `retry` itself is copied; a text of its own where a block around the `retry` took the variable, which `copy`
                        // there would keep
                        lints[n.Origin] = Diagnostic.Warning(LintIds.MoveCopies, n.Line, TakersAround(variable) is > 0
                            ? $"`move {n.Name}` in the body of a `retry` copies the instance on every run, from the one the block around the `retry` took with `{n.Name}`: to end that copy, take the value the body needs out of `{n.Name}` before the block (J14, U47)"
                            : $"`move {n.Name}` in the body of a `retry` reads as `copy {n.Name}`, a copy of the instance for each run, since each run reads `{n.Name}` from outside the body: write `copy {n.Name}` (J14, U47)");
                    }
                }
            }

            if (limit is not null)
            {
                NotSupported(n.Line, $"`move {n.Name}` {limit}");
                named.ForEach(v => v.Read = true);
                return null;
            }
        }

        return takes;
    }

    /// <summary> U47 with Z5: why this build does not take <c>move</c> of <paramref name="variable"/> in the block of <paramref name="a"/>; null where it takes it. No block but the body of a
    /// <c>retry</c>, which takes a copy for each run, takes the variable of a loop, whose list holds the instance too (Z5), but a block inside the body of a <c>retry</c> that took it, which
    /// takes that run's copy (assumed for a loop's variable).
    /// </summary>
    private string? MoveLimit(AttemptExpression a, VariableSymbol variable) =>
        !retryFirsts.ContainsKey(a) && model.LoopOf(variable) is not null && !RetryCopies(variable)
            ? "of the variable of a loop in the block of an `attempt`, whose list holds the instance too (U47, Z5, U12)"
            : null;

    /// <summary> U47, J14: the last <c>move</c> in the body of a <c>retry</c> among the <paramref name="reads"/> of one variable in a
    /// block that stands before the read <paramref name="bare"/>, in the order of the block's <paramref name="names"/>; null where none
    /// does. A read with no word in the block after such a <c>retry</c> is <c>used-after-move</c>, as a read in the same run after the
    /// <c>move</c> is; a read after <c>copy</c> or <c>move</c> there stands as before it (assumed: the build's reading).
    /// </summary>
    private NameExpression? RetryMovedBefore(List<NameExpression> names, List<NameExpression> reads, NameExpression bare)
    {
        var at = names.FindIndex(n => ReferenceEquals(n, bare));
        return reads.LastOrDefault(n => retryMoves.Contains(n) && names.FindIndex(m => ReferenceEquals(m, n)) < at);
    }

    /// <summary>U47, J14: the text of <c>used-after-move</c> for a read of <paramref name="variable"/> in <paramref name="taker"/> after a <c>retry</c> inside it whose body wrote <paramref name="moved"/>.</summary>
    private string UsedAfterRetry(VariableSymbol variable, NameExpression moved, string taker) =>
        $"`{variable.Name}` is used after `move {moved.Name}` at {Lined(moved.Line)}, in the body of a `retry` inside {taker}, which takes `{variable.Name}` where it starts; take the value this use needs out of `{variable.Name}` before the block (U47, J14, U12)";

    /// <summary>J14 with U47: whether the body of a <c>retry</c> around the code being read took <paramref name="variable"/> from outside it, a copy for each run.</summary>
    private bool RetryCopies(VariableSymbol variable)
    {
        for (var f = frame; f.IsLambda && f.Outer is not null; f = f.Outer)
        {
            if (f.Attempt is { } a && retryFirsts.ContainsKey(a) && f.Takes?.Contains(variable) == true)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// U47 with Z5: the blocks around the code being read that hand <paramref name="variable"/> on to it with <c>move</c>: each statement of
    /// a <c>parallel</c> block that it is declared before, and each block of an <c>attempt</c> that captures it; null where a lambda of
    /// another kind captures it, whose <c>move</c> of it is <c>move-reachable</c> (U12).
    /// </summary>
    private int? TakersAround(VariableSymbol variable)
    {
        var count = 0;
        for (var p = parallel; p is not null; p = p.Outer)
        {
            if (p.Around.Contains(variable))
            {
                count++;
            }
        }

        var f = frame;
        var scope = f.Scope;
        while (true)
        {
            for (var s = scope; s is not null; s = s.Parent)
            {
                if (s.Variables.TryGetValue(variable.Name, out var v) && ReferenceEquals(v, variable))
                {
                    return count;
                }
            }

            if (!f.IsLambda || f.Outer is null)
            {
                return count;
            }

            if (f.Attempt is null)
            {
                return null;
            }

            count++;
            scope = f.CapturedScope;
            f = f.Outer;
        }
    }

    /// <summary>U47 with Z5: the regions the block of an <c>attempt</c> starts with, one of its own for each variable it <paramref name="takes"/> with <c>move</c>, none for a value that joins none.</summary>
    private ImmutableDictionary<VariableSymbol, ImmutableHashSet<int>>? TakenRegions(IReadOnlyList<(VariableSymbol Variable, Argument Argument)>? takes)
    {
        if (takes is null)
        {
            return null;
        }

        var tags = ImmutableDictionary<VariableSymbol, ImmutableHashSet<int>>.Empty;
        foreach (var (variable, argument) in takes)
        {
            tags = tags.SetItem(variable, JoinsRegion(variable.Type) ? [RegionTag(argument)] : []);
        }

        return tags;
    }

    /// <summary> U47 with Z5: each variable the block of an <c>attempt</c> <paramref name="takes"/> with <c>move</c> ends where the block starts, with
    /// every variable its region reaches, as at a <c>move</c> before a call's argument, so that a read of it in an arm of the <c>attempt</c>'s <c>else</c>
    /// or after the <c>attempt</c> is <c>used-after-move</c>, naming the line of the <c>move</c>; a <c>move</c> of what the region outside the function
    /// reaches, a parameter not written <c>move</c> among it, is <c>move-reachable</c>, as for a statement of a <c>parallel</c> block. Whether all of them
    /// ended.
    /// </summary>
    private bool EndTaken(List<(VariableSymbol Variable, Argument Argument)> takes)
    {
        var ending = new List<(Argument Argument, VariableSymbol Variable, ImmutableHashSet<int> Ends)>();
        foreach (var (variable, a) in takes)
        {
            if (MoveEnds(a, why => Report(ErrorIds.MoveReachable, a.Line, $"`move {MovedText(a.Value)}` cannot hand {AttemptWords.Taker} what it names: {why}; `copy` in place of `move` gives the {AttemptWords.Into} a copy ({AttemptWords.Rule}, U12)")) is not { } ends)
            {
                return false;
            }

            ending.Add((a, variable, ends.Ends));
        }

        foreach (var (a, variable, ends) in ending)
        {
            HeldElsewhere(a.Value, variable);
            var site = new MoveSite(a.Line, MovedText(a.Value), a.Value, false, Attempt: true);
            var moved = frame.Moves.Moved;
            foreach (var (v, tags) in frame.Moves.Tags)
            {
                if (ReferenceEquals(v, variable) || tags.Overlaps(ends))
                {
                    moved = moved.SetItem(v, moved.TryGetValue(v, out var sites) ? sites.Add(site) : [site]);
                }
            }

            frame.Moves = frame.Moves.With(moved: moved);
            model.RecordTaken(variable); // its place, which the `attempt` empties (`EmitAttemptValue`)
        }

        return true;
    }

    /// <summary>U47: the methods of actors with a parameter of a function type that the block of an <c>attempt</c> in the method's own code takes, by the parameter's place (<see cref="PassesOn"/>).</summary>
    private readonly Dictionary<FunctionDeclaration, HashSet<int>> passedOn = new(ReferenceEqualityComparer.Instance);

    /// <summary>U47: the calls of methods inside their actor with an argument of a function type, judged once every body is read (<see cref="JudgePassedOn"/>).</summary>
    private readonly List<(CallExpression Call, FunctionSymbol Method, IReadOnlyList<int> Binding)> functionPasses = [];

    /// <summary>
    /// U47, U12: whether the block of an <c>attempt</c> takes the function value that the parameter <paramref name="v"/> of the method
    /// around it holds, though its written type does not show what it captures: the method is a <c>pub</c> method of an actor, whose
    /// messages carry a lambda their sender showed and none else, so that the value crosses again with the copy its lambda's code makes of
    /// what it captured; a call of the method inside the actor shows such a lambda too (<see cref="JudgePassedOn"/>).
    /// </summary>
    private bool PassesOn(VariableSymbol v)
    {
        if ((Types.NonNull(v.Type) ?? v.Type) is not FunctionType || v.Mut || frame.IsLambda || parallel is not null || frame.Class is not { IsActor: true }
            || frame.Method is not { } method || (method.Modifiers & Modifiers.Pub) == 0)
        {
            return false;
        }

        var at = method.Parameters.ToList().FindIndex(p => p.Name == v.Name);
        if (at < 0 || v.Kind != VariableKind.Parameter)
        {
            return false;
        }

        if (!passedOn.TryGetValue(method, out var places))
        {
            passedOn[method] = places = [];
        }

        places.Add(at);
        return true;
    }

    /// <summary>
    /// U47, U12: whether <paramref name="v"/>, the variable through which the block of an <c>attempt</c> takes one of its
    /// <paramref name="fields"/>, holds the function value of a parameter of the actor that is not <c>mut</c>. A <c>spawn</c> brings it as
    /// a message brings an argument, a lambda whose variables cross, and no other code gives the field a value: an actor has its primary
    /// constructor alone (U2) and no base (U1), and nothing assigns the field (K1). So the value crosses again as a parameter's does
    /// (<see cref="PassesOn"/>).
    /// </summary>
    private bool BroughtBySpawn(VariableSymbol v, List<(VariableSymbol Variable, FieldSymbol Field)> fields) =>
        (Types.NonNull(v.Type) ?? v.Type) is FunctionType && !frame.IsLambda && parallel is null && frame.Class is { IsActor: true }
        && fields.Any(f => ReferenceEquals(f.Variable, v) && f.Field is { Mut: false, Body: null });

    /// <summary>
    /// U47: each call, inside its actor, of a method whose <c>attempt</c> takes a function value from a parameter (<see cref="PassesOn"/>):
    /// its argument there is a lambda the call shows, which captures nothing that needs a word, as a message's is, since the copy into the
    /// child is made by that lambda's code; any other value is <c>not supported</c>.
    /// </summary>
    private void JudgePassedOn()
    {
        foreach (var (call, method, binding) in functionPasses)
        {
            if (!passedOn.TryGetValue(method.Declaration!, out var places))
            {
                continue;
            }

            for (var i = 0; i < call.Arguments.Count && i < binding.Count; i++)
            {
                if (places.Contains(binding[i]) && Unwrap(call.Arguments[i].Value) is not NullLiteral
                    && (SeenLambda(call.Arguments[i].Value) is null || ArgumentCrossing(call.Arguments[i], method.Parameters[binding[i]].Type).Kind != ActorCrossing.Crosses))
                {
                    NotSupported(call.Arguments[i].Line, $"`{method.Name}` called inside its actor with a function value other than a lambda written there that captures values alone: the `attempt` in `{method.Name}` takes it into its child (U47, U12)");
                }
            }
        }
    }

    /// <summary> U47, U12: what the block of the <c>attempt</c> <paramref name="a"/> takes crosses into its child as a message's
    /// arguments do: a value, an immutable class instance and an actor's reference with no word, and a value that needs a word only
    /// where each read of it in the block, its <paramref name="names"/>, is the argument of a call after <c>copy</c> or <c>move</c>, or
    /// a read a <c>move</c> before it ended (<c>used-after-move</c>), else <c>capture-needs-word</c> at the first such name, whose text
    /// names <c>move</c> where this build takes it, not for one of the block's <paramref name="fields"/>, a read inside an
    /// <c>attempt</c> in the block reported by that block alone, whose error leaves this block unread (section 6, "What a body may
    /// change"; assumed: T19); a value that reaches a pointer or a view of an atomic type is <c>pointer-crosses</c> at its first read,
    /// with a word or with none, as a message's argument (U12); a value no word makes cross, and one the build does not copy, is <c>not
    /// supported</c>, after the language's error. Whether it reported one.
    /// </summary>
    private bool AttemptCaptures(AttemptExpression a, LambdaInfo info, List<NameExpression> names, List<(VariableSymbol Variable, FieldSymbol Field)> fields)
    {
        var worded = new HashSet<NameExpression>(ReferenceEqualityComparer.Instance);
        var movedNames = new HashSet<NameExpression>(ReferenceEqualityComparer.Instance);
        SyntaxCopy.Walk(a.Body, e =>
        {
            if (e is CallExpression c)
            {
                foreach (var x in c.Arguments.Where(x => x.Word is ArgumentWord.Copy or ArgumentWord.Move && Unwrap(x.Value) is NameExpression))
                {
                    worded.Add((NameExpression)Unwrap(x.Value));
                    if (x.Word == ArgumentWord.Move)
                    {
                        movedNames.Add((NameExpression)Unwrap(x.Value));
                    }
                }
            }
        });
        string? limit = null;
        var line = a.Line;
        foreach (var v in info.Captures)
        {
            if (PassesOn(v) || BroughtBySpawn(v, fields))
            {
                continue;
            }

            var reads = names.Where(n => model.IsVariable(n) && ReferenceEquals(model.VariableOf(n), v)).OrderBy(n => n.Line).ToList();
            var (kind, why, limited, raw) = CrossingOf(v.Type);
            if (raw is not null)
            {
                Report(ErrorIds.PointerCrosses, reads.FirstOrDefault()?.Line ?? a.Line, $"the block of `attempt` takes `{v.Name}`, which reaches {raw}, and no pointer or view crosses into an actor, with a word or with none: a pointer and a view stand on memory the language does not follow (U47, U12, R19)");
                return true;
            }

            if (kind == ActorCrossing.NeedsWord && reads.FirstOrDefault(n => !worded.Contains(n) && !readsAfterMove.Contains(n)) is { } bare)
            {
                if (!retryFirsts.ContainsKey(a) && RetryMovedBefore(names, reads, bare) is { } moved)
                {
                    Report(ErrorIds.UsedAfterMove, bare.Line, UsedAfterRetry(v, moved, "the block of an `attempt`"));
                    return true;
                }

                // `move` too, with a statement of a `parallel` block's words (Z5), where this build takes it: not for a field, taken through a
                // variable of the block's own, a variable a lambda around the `attempt` captures, one the body of a `retry` takes as `copy`,
                // and one `MoveLimit` names
                var hands = Hands(v) ? HandsWithMove : "";
                Report(ErrorIds.CaptureNeedsWord, bare.Line, $"the block of `attempt` takes `{v.Name}`, which reaches {why}, only with `copy` before it, for a deep copy{hands} (U47, U12)");
                return true;
            }

            if (kind == ActorCrossing.MoveAlone && Hands(v))
            {
                // U12, S5: a handle, which `move` alone takes into the block
                if (reads.FirstOrDefault(n => !movedNames.Contains(n) && !readsAfterMove.Contains(n)) is { } held)
                {
                    Report(ErrorIds.CaptureNeedsWord, held.Line, $"the block of `attempt` takes `{v.Name}`, which reaches {why}, only with `move` before it, which hands it over and ends the variable at the block (U47, U12)");
                    return true;
                }

                if (limited is null)
                {
                    continue; // else the value holds a part this build does not carry too, beside the handle
                }
            }

            if (limit is null && (kind is ActorCrossing.Never or ActorCrossing.MoveAlone || limited is not null))
            {
                (limit, line) = (limited ?? why, reads.FirstOrDefault()?.Line ?? a.Line);
            }
        }

        if (limit is not null)
        {
            NotSupported(line, $"{limit}, taken by the block of an `attempt` into its child (U47, U12)");
            return true;
        }

        return false;

        bool Hands(VariableSymbol v) => fields.All(f => !ReferenceEquals(f.Variable, v)) && TakersAround(v) is not null && !retryFirsts.ContainsKey(a) && MoveLimit(a, v) is null;
    }
}
