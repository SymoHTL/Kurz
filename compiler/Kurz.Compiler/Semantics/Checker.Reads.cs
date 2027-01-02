using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

public sealed partial class Checker
{
    // how deep the expression being checked stands in the expression around it; a statement starts again at 0 (M7)
    private int expressionDepth;

    // the expression being checked and the one it is a part of, none for a statement's; a help line asks where its text would stand (Q1). The
    // body of a lambda ends where the lambda does: Held is the outermost lambda it is the body of, or the expression itself, and Holder what that is a part of
    private (Expression? Read, Expression? Around, Expression? Held, Expression? Holder) place;

    /// <summary>Q1: the place of an expression read as a part of the one that is being checked.</summary>
    private void Enter(Expression e) =>
        place = place is { Read: LambdaExpression { ExpressionBody: not null }, Holder: not null } ? (e, place.Read, place.Held, place.Holder) : (e, place.Read, e, place.Read);
    // the expressions the checker read as parts of the expression around them, the value of an arm among them (M7)
    private readonly HashSet<Expression> inline = new(ReferenceEqualityComparer.Instance);

    // what changes a variable within an expression, by its node: an argument after `mut` the checker took, the call of a `mut`
    // method on a variable and an assignment, with the variable and the path of fields each one changes (M7)
    private readonly Dictionary<object, Change> changes = new(ReferenceEqualityComparer.Instance);

    // the changes reported, so that each one is reported once, however many reads and statements meet it (E1)
    private readonly HashSet<object> reported = new(ReferenceEqualityComparer.Instance);

    /// <summary>A change of a variable or of a path of fields from it, at its line, and how the error names it.</summary>
    private readonly record struct Change(VariableSymbol Variable, string Path, int Line, string Text);

    /// <summary>
    /// A value of a variable that an expression holds: the variable, the path of fields it was read through, which stops at an item of
    /// a list, the type of the value, how the read is named, and the read itself, none for a lambda's. <c>Place</c> is a value that a
    /// <c>mut</c> method after <c>?.</c> changes where it stands, so that no copy of it stands for it, and <c>Holder</c> an instance in whose
    /// block such a place stands, which the call holds by a count whatever takes its variable (D16, issue K1282).
    /// </summary>
    private readonly record struct Held(VariableSymbol Variable, string Path, KurzType Type, string Text, Expression? Read, bool Item = false, bool Place = false, bool Holder = false);

    /// <summary>M7: two paths reach one value when they are the same or one is a prefix of the other; two fields of one variable are two values.</summary>
    private static bool Overlaps(string path, string other) =>
        other == path || other.StartsWith(path + ".", StringComparison.Ordinal) || path.StartsWith(other + ".", StringComparison.Ordinal);

    /// <summary> M7: within one expression, a read of what a call takes as <c>mut</c>, an argument after <c>mut</c> or the
    /// receiver of a <c>mut</c> method, of a value that holds it or of one it holds, whose value the expression still holds when
    /// that call runs, or when an assignment or a <c>mut</c> method in a statement of an arm changes it, is
    /// <c>changed-while-held</c>, once for each change (E1). A read that makes a new value first, a read after the call, a read of
    /// a type that is copied and a read of <c>Add</c>'s receiver in its own argument, against <c>Add</c>'s change of it, hold no
    /// such value, unless a lambda that the argument's value can keep makes the read. The lambdas of the expression are
    /// expressions of their own, read when they are called, and change nothing they read (F11).
    /// </summary>
    private void CheckReads(Expression expression) => Reads(expression);

    /// <summary>A statement's expression read by the check of its own form, with its parts read as parts of it, and then its reads (M7).</summary>
    private Typed CheckWhole(Expression e, Func<Typed> check)
    {
        var outside = place;
        place = (Unwrap(e), null, null, null);
        expressionDepth++;
        var typed = check();
        expressionDepth--;
        place = outside;
        CheckReads(e);
        return typed;
    }

    private void Reads(Expression e)
    {
        foreach (var part in Parts(e))
        {
            Reads(part);
        }

        if (e is LambdaExpression { ExpressionBody: { } body })
        {
            Reads(body);
        }

        // the parts the expression holds while the next ones run, in the order they run: a call's receiver or the value it calls
        // first, then its arguments as written (D11); a string's holes as written, a hole of a `string` holding what it read until
        // the interpolation is made, as Rust's `format!` borrows its arguments, and a hole of any other type made text where it
        // stands; and a `match` or an `else` gives its arms nothing of its subject or its call but the names they bind, which are
        // variables of their own (M3); a list literal holds nothing of an item, which the list counts as it is made, as `Add`
        // counts its item (M11, M7)
        List<(IReadOnlyList<Held> Held, Expression Part)> ordered = e switch
        {
            CallExpression c => [(Callee(c), c.Callee), .. c.Arguments.Where(a => !a.Mut).Select(a => (HeldBy(a.Value), a.Value)), .. c.Clause().Select(b => (HeldBy(b), b))],
            IndexExpression or RangeExpression or WithExpression or BinaryExpression { Operator: not TokenKind.QuestionQuestion } =>
                Parts(e).Select(p => (HeldBy(p), p)).ToList(),
            StringLiteral => Parts(e).Select(p => (IsString(p) ? HeldBy(p) : [], p)).ToList(),
            _ => [],
        };

        // a call's own changes: an argument after `mut` against all it holds; `Add` changes its receiver after its argument ran, so
        // against nothing of its own but a lambda the argument's value can keep, which holds what it reads past the call; a receiver's
        // change is recorded for every `mut` method the checker reads, each through `MutReceiver`
        if (e is CallExpression call)
        {
            foreach (var a in call.Arguments.Where(a => a.Mut))
            {
                if (changes.TryGetValue(a, out var change))
                {
                    foreach (var (held, part) in ordered)
                    {
                        // the receiver of a `mut` method is no copy but the item itself, in the list the argument gives the method to replace
                        Conflict(held, a, change, place: ReferenceEquals(part, call.Callee) && model.ChangesReceiver(call));
                    }
                }
            }

            if (changes.TryGetValue(call, out var receiver))
            {
                // D16: a `mut` method of a data type changes its receiver while it holds its arguments, as an argument after `mut` does; of an
                // item, or an entry after `?.`, or a value in one, an argument can be another one, which the program knows when it runs, so its read
                // takes a count
                var target = ((MemberAccess)call.Callee).Target;
                var item = Unwrap(target) is IndexExpression || (!model.IsChainCall(call, out _) && PlaceSteps(target).Any(s => s is IndexExpression));
                foreach (var (held, part) in ordered.Skip(1))
                {
                    Conflict(dataReceivers.Contains(call) ? held : Kept(part), call, receiver, item);
                }
            }
        }

        for (var j = 1; j < ordered.Count; j++)
        {
            foreach (var (node, change) in Muts(ordered[j].Part))
            {
                for (var i = 0; i < j; i++)
                {
                    Conflict(ordered[i].Held, node, change);
                }
            }

            // a read of a `mut` parameter, the place of its caller's it names, held while a later part calls: any call can wait, and
            // while its actor's message is parked the calls of its chain run its methods (U17), which change a field such a parameter
            // names as a direct call of the actor's own method does, so the read takes a count of its own, as a copied read does
            // (knowledge/a-borrow-outlives-its-source.md)
            if (Calls(ordered[j].Part, hole: e is StringLiteral))
            {
                CountPlaces(ordered.Take(j).SelectMany(o => o.Held));
            }
        }

        // the same read held while the code it is given to runs: a call's receiver, the value it calls and its arguments, the instance a
        // property is read from and a hole whose text a method of the program makes, since that code can replace the place through the
        // instance that holds it (issue K888)
        CountPlaces(e switch
        {
            CallExpression c when RunsCode(c) => ordered.SelectMany(o => o.Held),
            MemberAccess m when model.PropertyCallOf(m) is not null => HeldBy(m.Target),
            StringLiteral => Parts(e).Where(MadeByText).SelectMany(HeldBy),
            _ => [],
        });
    }

    /// <summary>M7: each read of a <c>mut</c> parameter, the place of its caller's it names, among <paramref name="held"/> takes a count of its own.</summary>
    private void CountPlaces(IEnumerable<Held> held)
    {
        foreach (var h in held)
        {
            if (h is { Variable: { Kind: VariableKind.Parameter, Mut: true }, Read: { } read })
            {
                model.RecordHeldCopy(read);
            }
        }
    }

    /// <summary>
    /// Whether a call can run code of the program, or wait, while it holds what it was given: every call but one of a member the
    /// compiler writes that takes no function and does neither, which runs a <c>Text()</c> of the program alone where it makes an
    /// argument text (A4, A5).
    /// </summary>
    private bool RunsCode(CallExpression c) => !model.HasCall(c) || (model.CallOf(c).Kind switch
    {
        CallKind.Print or CallKind.ErrorPrint or CallKind.Log or CallKind.Conversion or CallKind.PointerConversion or CallKind.SizeOf or CallKind.ListNew or CallKind.MapNew
            or CallKind.AtomicFromPtr or CallKind.Atomic or CallKind.Fence or CallKind.FromRaw or CallKind.StringAllocate or CallKind.ListAllocate
            or CallKind.FromUtf8 or CallKind.FromUtf8Lossy or CallKind.EnumFrom or CallKind.FlagsFrom or CallKind.FlagsHas or CallKind.Parse or CallKind.TimeFrom
            or CallKind.FromBits or CallKind.MultiplyHigh or CallKind.Math or CallKind.FromEndian or CallKind.ListAddEndian
            or CallKind.ListAdd or CallKind.ListAddRange or CallKind.ListInsert or CallKind.ListRemoveAt or CallKind.ListReverse or CallKind.ListClear
            or CallKind.ListIndexOf or CallKind.ListIndexOfRun or CallKind.ListContains or CallKind.ListSort or CallKind.ListSortUnstable
            or CallKind.MapContainsKey or CallKind.MapRemove or CallKind.MapClear
            or CallKind.StringSearch or CallKind.StringTrim or CallKind.StringSplit or CallKind.StringReplace or CallKind.StringCase or CallKind.StringSubstring or CallKind.StringJoin
            or CallKind.TextBuilderNew or CallKind.TextBuilderAppend or CallKind.TextBuilderAppendLine or CallKind.TextBuilderAppendJoin or CallKind.TextBuilderInsert
            or CallKind.TextBuilderRemove or CallKind.TextBuilderReplace or CallKind.TextBuilderClear or CallKind.TextBuilderToString or CallKind.TextBuilderEnsureCapacity
            or CallKind.Hash or CallKind.HmacHash or CallKind.HexEncode or CallKind.HexDecode or CallKind.HasherNew or CallKind.HmacNew or CallKind.HasherUpdate
            or CallKind.QueryOrder or CallKind.QueryBefore or CallKind.QuerySum or CallKind.QueryMean or CallKind.QueryAverage or CallKind.QueryAt
            or CallKind.HasherFinish or CallKind.HmacVerify or CallKind.FixedTimeEqual or CallKind.Intrinsic or CallKind.BlackBox or CallKind.LayoutWrite or CallKind.LayoutRead or CallKind.SecretSelect or CallKind.SecureRandom
            or CallKind.PathDirectoryName or CallKind.PathFileName or CallKind.PathExtension or CallKind.PathCombine => c.Arguments.Any(a => MadeByText(a.Value)),
        CallKind.DataNew when model.CallOf(c).Result is DataType { IsRow: true } => c.Arguments.Any(a => MadeByText(a.Value)), // Q7: a row's fields in braces, no call written
        _ => true,
    });

    /// <summary>
    /// Whether the expression runs a call as it runs: a call, a <c>spawn</c>, an <c>attempt</c>, which waits for its child as a call waits
    /// (U49), a property's read, a <c>match</c> with a statement in an arm, a <c>loop</c>, whose body is statements (C11), a keyword's use with a statement before its value (J11), a
    /// hole of a string (<paramref name="hole"/>) whose text runs a <c>Text()</c> method of the program (<see cref="MadeByText"/>), which
    /// runs as a property's read runs, with no call written, an append's part among them (X16), or a
    /// part
    /// that does (U17, M7).
    /// </summary>
    private bool Calls(Expression e, bool hole = false) =>
        e is CallExpression or SpawnExpression or AttemptExpression or LoopExpression
        || model.PropertyCallOf(e) is not null
        || (e is MatchExpression m && m.Arms.Any(a => a.Body is Block))
        || e is KeywordExpression { Expansion.Statements.Count: > 1 }
        || e is CachedExpression // J16: its fill runs its body, and its read can wait for another's fill
        || (hole && MadeByText(e)) // A4, A5: the method runs where the hole is made text, and can change what an earlier hole read (issue K811)
        || (e is StringLiteral s ? s.Segments.OfType<HoleSegment>().Any(h => Calls(h.Expression, hole: true)) : Parts(e).Any(p => Calls(p)));

    /// <summary>
    /// Whether a hole holding the value of <paramref name="e"/> runs a <c>Text()</c> method of the program as it is made text: an
    /// instance of a class, or a value of a data type, an interface or a type parameter whose type declares one (A5, A9, A10, D16), and
    /// a value whose text holds the text of such a value, a list, a map, a nullable, a weak reference (A4 with R3) or a <c>data</c>
    /// value whose fields hold one (A3, A4), its type arguments read at each use and its fields once for each data type, with those of
    /// every type derived from it, since a value of a base can be of any of them (D6, D16).
    /// </summary>
    private bool MadeByText(Expression e) => model.HasType(e) && TextRuns(model.TypeOf(e).Type, [], []);

    /// <summary>The walk of <see cref="MadeByText"/>: a named union entered already adds nothing, so one that holds itself through a list or a map ends (D22).</summary>
    private bool TextRuns(KurzType type, HashSet<DataSymbol> seen, HashSet<UnionSymbol> entered) => type switch
    {
        ClassType c => c.Symbol.TextMethod is not null,
        DataType d => d.Symbol.TextMethod is not null || d.TypeArguments.Any(a => TextRuns(a, seen, entered))
            || (seen.Add(d.Symbol) && (d.Symbol.Fields.Any(f => TextRuns(f.Type, seen, entered)) || DerivedFrom(d.Symbol).Any(x => TextRuns(x, seen, entered)))),
        InterfaceType face => face.Symbol.TextMethod is not null,
        TypeParameterType p => p.Symbol.ClassLimit?.TextMethod is not null || p.Symbol.Limits.Any(face => face.TextMethod is not null),
        ListType l => TextRuns(l.Element, seen, entered),
        MapType m => TextRuns(m.Key, seen, entered) || TextRuns(m.Value, seen, entered),
        UnionType { Named: { } n } when !entered.Add(n) => false,
        UnionType u => u.Cases.Any(c => TextRuns(c, seen, entered)),
        WeakRefType w => TextRuns(w.Target, seen, entered),
        _ => false,
    };

    // with `item`, the change is one of an item or an entry, and a read that is held takes a count of the value it gave whatever its type; with
    // `place`, the values held are the place that the call changes, of which no copy stands for an item
    private void Conflict(IReadOnlyList<Held> held, object node, Change change, bool item = false, bool place = false)
    {
        foreach (var h in held)
        {
            if (!ReferenceEquals(h.Variable, change.Variable) || !Overlaps(h.Path, change.Path))
            {
                continue;
            }

            var copied = Copied(h.Type);
            if (h.Holder || (copied && !h.Place && !(place && h.Item)) || (item && h.Read is not null))
            {
                if (h.Read is { } read)
                {
                    model.RecordHeldCopy(read); // the code generator copies it, or counts the instance
                }
            }
            else if (reported.Add(node))
            {
                var why = copied ? "a `mut` method changes it where it stands: make the change on a line before" : $"{Types.A(h.Type)} is not copied: copy it into a variable of its own on a line before";
                Report(ErrorIds.ChangedWhileHeld, change.Line, $"{h.Text} is still in use while {change.Text}, and {why} (M7)");
            }
        }
    }

    /// <summary>
    /// The expressions directly inside one that the checker read as its parts, as they run with it; a lambda's body runs when the
    /// lambda is called, what stands after <c>mut</c> is passed, not read, a statement of an arm or of a keyword's expansion is read on its
    /// own, and the call <c>T.Make</c> became stands for <c>T.Make</c> (T33).
    /// </summary>
    private IEnumerable<Expression> Parts(Expression e) => e switch
    {
        ParenthesizedExpression p => [p.Inner],
        MemberAccess m => [m.Target],
        CallExpression c when model.IsMade(c, out var construction) => construction is null ? [] : [construction],
        CallExpression c => [c.Callee, .. c.Arguments.Where(a => !a.Mut).Select(a => a.Value), .. c.Clause()],
        IndexExpression i => [i.Target, i.Index],
        UnaryExpression u => [u.Operand],
        BinaryExpression b => [b.Left, b.Right],
        ConditionalExpression c => [c.Condition, c.Then, c.Else], // T40
        RangeExpression r => [.. new[] { r.Start, r.End }.OfType<Expression>()], // M9: one end of a part can be open
        WithExpression w => [w.Target, .. w.Assignments.Select(a => a.Value)],
        ListLiteral l => l.Items,
        StringLiteral s => s.Segments.OfType<HoleSegment>().Select(h => h.Expression),
        MatchExpression m => [m.Subject, .. ArmValues(m.Arms)],
        ElseExpression x => [x.Call, .. ArmValues(x.Arms)],
        SpawnExpression s => [s.Call],
        KeywordExpression k => ValueOf(k.Expansion), // J11: its value, the last statement of the block it fills
        CachedExpression c => [c.Key], // J16: its key; its body's statements are read on their own, and its value is a copy of the entry's
        _ => [],
    };

    /// <summary>The values of arms that the checker read as parts of the <c>match</c> or the <c>else</c>: an expression, or the last statement of a block (O5).</summary>
    private IEnumerable<Expression> ArmValues(IReadOnlyList<MatchArm> arms) => arms.SelectMany(a => ValueOf(a.Body));

    private IEnumerable<Expression> ValueOf(Statement body) => body switch
    {
        ExpressionStatement es when inline.Contains(es.Expression) => [es.Expression],
        Block { Statements: [.., var last] } => ValueOf(last),
        _ => [],
    };

    /// <summary>
    /// The changes made while the expression runs: the arguments after <c>mut</c> and the <c>mut</c> methods of its calls, and the
    /// assignments and the calls in the statements of its arms and of a keyword's expansion (J11).
    /// </summary>
    private IEnumerable<(object Node, Change Change)> Muts(Expression e)
    {
        var own = e is CallExpression c
            ? c.Arguments.Where(a => a.Mut).Prepend<object>(c).SelectMany(ChangeOf)
            : [];
        return e switch
        {
            MatchExpression m => Muts(m.Subject).Concat(m.Arms.SelectMany(a => Muts(a.Body))),
            ElseExpression x => Muts(x.Call).Concat(x.Arms.SelectMany(a => Muts(a.Body))),
            LoopExpression l => Muts(l.Body), // C11: the statements of its body
            KeywordExpression k => Muts(k.Expansion),
            CachedExpression cached => Muts(cached.Key).Concat(Muts(cached.Body)), // J16
            _ => own.Concat(Parts(e).SelectMany(Muts)),
        };
    }

    private IEnumerable<(object Node, Change Change)> Muts(Statement s) => s switch
    {
        ExpressionStatement es => Muts(es.Expression),
        Block b => b.Statements.SelectMany(Muts),
        VariableDeclaration { Value: { } v } => Muts(v),
        AssignOrDeclare a => ChangeOf(a).Concat(Muts(a.Value)),
        Assignment a => ChangeOf(a).Concat(Muts(a.Value)),
        IfStatement i => Muts(i.Condition).Concat(Muts(i.Then)).Concat(i.Else is null ? [] : Muts(i.Else)),
        WhileStatement w => Muts(w.Condition).Concat(Muts(w.Body)),
        ForInStatement f => Muts(f.Collection).Concat(model.PassesOf(f) is { } passes ? passes.SelectMany(Muts) : Muts(f.Body)).Concat((f.Arms ?? []).SelectMany(a => Muts(a.Body))), // T33: an unrolled loop's passes
        MatchStatement m => Muts(m.Subject).Concat(m.Arms.SelectMany(a => Muts(a.Body))),
        ReturnStatement { Value: { } v } => Muts(v),
        ThrowStatement { Value: { } v } => Muts(v),
        BreakStatement { Value: { } v } => Muts(v),
        RawBlock r => Muts(r.Body),
        WithinStatement w => (w.Bound is null ? [] : Muts(w.Bound)).Concat(Muts(w.Body)),
        AssertionStatement a => Muts(a.Condition),
        SnapshotStatement c => Muts(c.Value), // Y20: the stored text is a literal with no hole
        AdvanceStatement a => Muts(a.Duration),
        _ => [], // `fail c` among them, which takes a name alone and so changes nothing (U72)
    };

    private IEnumerable<(object Node, Change Change)> ChangeOf(object node) =>
        changes.TryGetValue(node, out var change) ? [(node, change)] : [];

    /// <summary>Whether the checker found the expression a <c>string</c>, which a hole holds as it is (M7).</summary>
    private bool IsString(Expression e) => model.HasType(e) && model.TypeOf(e).Type is PrimitiveType { Kind: Primitive.String };

    /// <summary>
    /// What a call holds while its arguments run: the receiver of a method, or the value of a variable or a field it calls (F11), and of a
    /// <c>mut</c> method of a data type the instance in whose block its place stands (<see cref="Holder"/>).
    /// </summary>
    private IReadOnlyList<Held> Callee(CallExpression c)
    {
        if (model.IsChainCall(c, out _))
        {
            var chained = (MemberAccess)c.Callee;
            var place = placeCalls.Contains(c);
            return place ? [.. ChainHeld(chained, place), .. Holder(chained.Target)] : ChainHeld(chained, place);
        }

        if (c.Callee is not MemberAccess { Conditional: false } m || (FieldOf(m) is not null && !(model.HasCall(c) && model.CallOf(c).Kind == CallKind.DataMethod)))
        {
            return HeldBy(c.Callee);
        }

        return dataReceivers.Contains(c) ? [.. HeldBy(m.Target), .. Holder(m.Target)] : HeldBy(m.Target);
    }

    /// <summary>
    /// D16, M5: the instance that <paramref name="place"/>, a field of one that a <c>mut</c> method changes, stands in, read by a variable or by a
    /// path of data fields from one: the call writes into its block to the end of the statement, so it holds a count of it where an argument
    /// gives the variable another instance, or where code the call runs can (<see cref="CountPlaces"/>), as a read of an instance through
    /// another one's field holds one always (K2).
    /// </summary>
    private IEnumerable<Held> Holder(Expression place) =>
        Unwrap(place) is MemberAccess { Conditional: false } field && model.HasType(field.Target) && model.TypeOf(field.Target).Type is ClassType
            ? HeldBy(field.Target).Select(h => h with { Holder = true })
            : [];

    /// <summary>
    /// N5: what a call after <c>?.</c> or <c>?[</c> holds while its arguments run: the value it is called on, of an entry of a map the
    /// map and the key, and after a member, an item or a call of the chain the value the chain started from. With <paramref name="place"/>, the
    /// call changes that value, but the key, where it stands (<see cref="Held"/>).
    /// </summary>
    private List<Held> ChainHeld(MemberAccess m, bool place)
    {
        var target = Unwrap(m.Target);
        if (!m.Conditional)
        {
            while (target is MemberAccess { Conditional: false } or CallExpression { Callee: MemberAccess { Conditional: false } })
            {
                target = Unwrap(target is MemberAccess member ? member.Target : ((MemberAccess)((CallExpression)target).Callee).Target);
            }

            target = Unwrap(target switch
            {
                MemberAccess member => member.Target,
                IndexExpression index => index.Target,
                CallExpression call => ((MemberAccess)call.Callee).Target,
                _ => target,
            });
        }
        else if (target is IndexExpression i && model.HasType(i.Target) && model.TypeOf(i.Target).Type is MapType)
        {
            return [.. HeldBy(i.Target), .. HeldBy(i.Index)];
        }

        return HeldBy(target).Select(h => h with { Place = place }).ToList();
    }

    /// <summary>The field of a data value a member names, or null for any other member.</summary>
    private FieldSymbol? FieldOf(MemberAccess m) =>
        !m.Conditional && model.HasType(m.Target) && model.TypeOf(m.Target).Type is DataType d ? d.Symbol.Field(m.Member) : null;

    /// <summary>
    /// The values of variables the expression's value is: a variable, a path of fields from one, an item of a list it holds, either
    /// side of <c>??</c>, the value of an arm, the variables a lambda reads (F15), and the list a parallel view reads with the variables
    /// its bodies read (Z9, Z10); any other expression makes a new value.
    /// </summary>
    private IReadOnlyList<Held> HeldBy(Expression e)
    {
        switch (e)
        {
            case ParenthesizedExpression p:
                return HeldBy(p.Inner);
            case NameExpression n when model.IsVariable(n) && model.HasType(n):
                return [new Held(model.VariableOf(n), n.Name, model.TypeOf(n).Type, $"`{n.Name}`", n)];
            case MemberAccess m when FieldOf(m) is not null && model.HasType(m):
                return HeldBy(m.Target).Select(h => h.Item
                    ? h with { Type = model.TypeOf(m).Type, Read = m }
                    : h with { Path = h.Path + "." + m.Member, Type = model.TypeOf(m).Type, Text = $"`{h.Path}.{m.Member}`", Read = m }).ToList();
            case IndexExpression i when model.HasType(i.Target) && model.TypeOf(i.Target).Type is ListType && model.HasType(i):
                return HeldBy(i.Target).Select(h => h with { Type = model.TypeOf(i).Type, Text = $"an item of `{h.Path}`", Read = i, Item = true }).ToList();
            case BinaryExpression { Operator: TokenKind.QuestionQuestion } b:
                return [.. HeldBy(b.Left), .. HeldBy(b.Right)];
            case ConditionalExpression c:
                return [.. HeldBy(c.Then), .. HeldBy(c.Else)]; // T40: the value of either side
            case MatchExpression m:
                return ArmValues(m.Arms).SelectMany(HeldBy).ToList();
            case ElseExpression x:
                return ArmValues(x.Arms).SelectMany(HeldBy).ToList();
            case LoopExpression l:
                return LoopValues(l).SelectMany(HeldBy).ToList(); // C11: the values its breaks give, as a `match` holds its arms'
            case KeywordExpression k:
                return ValueOf(k.Expansion).SelectMany(HeldBy).ToList(); // J11: its value, as an arm's
            case LambdaExpression l:
                return Captured(l);
            case CallExpression { Callee: MemberAccess { Conditional: false } v } c when model.HasCall(c)
                && model.CallOf(c).Kind is CallKind.ViewOpen:
                // Z9, Z10, M7: a parallel view reads the list it was opened on where the read that ends it runs, after the read's own
                // argument, as the list's own member reads its list; a view made or read through `?.` is
                // `not supported` where it stands (Z10, `ViewPlace`), so the plain member access is the one form a hold meets
                return HeldBy(v.Target);
            default:
                return [];
        }
    }

    /// <summary>The variables a lambda reads, which it holds from the moment it is made (F15).</summary>
    private List<Held> Captured(LambdaExpression l) =>
        model.HasLambda(l) ? model.LambdaOf(l).Captures.Select(v => new Held(v, v.Name, v.Type, $"a lambda that reads `{v.Name}`", null)).ToList() : [];

    /// <summary> The variables that the lambdas in an expression read and that its value can keep: a lambda's own, and those of the parts of a value of a type that can hold
    /// a function value, a call's result, a <c>with</c>, a field, an arm's value and the value of a <c>loop</c>'s <c>break</c> among them. A value of another type keeps
    /// none, as Rust's borrow of a closure ends with a call whose result does not hold it.
    /// </summary>
    private IReadOnlyList<Held> Kept(Expression e) =>
        e is LambdaExpression l ? Captured(l)
        : model.HasType(e) && HoldsFunction(model.TypeOf(e).Type, []) ? Parts(e).Concat(LoopValues(e)).SelectMany(Kept).ToList()
        : [];

    /// <summary>C11: the values the breaks of a <c>loop</c> give, which the checker read as statements of its body; none for any other expression.</summary>
    private List<Expression> LoopValues(Expression e) => e is LoopExpression l && loopExits.TryGetValue(l, out var exits) ? exits.Given : [];

    /// <summary>
    /// Whether a value of the type can hold a function value: a function type, a type parameter, which may stand for one, a list or
    /// a union that holds one, a <c>data</c> type when one of its type arguments holds one, or a field of it or of a type derived
    /// from it does, a class when a field of it or of a class derived from it does, a class of the file, of a folder it uses or of
    /// <c>std/</c> (M7, K6), and an interface when such a class that implements it does; an actor's reference holds none (issue K1121). A type the checker could
    /// not tell holds none (E1). <paramref name="met"/> holds the data types, the classes, the interfaces and the named unions the question met: one met again adds
    /// nothing, its fields read at its first meeting, so each is read once per question, as rustc's query cache answers
    /// <c>needs_drop</c> once per type, where a walk of every path took factorial time over a union (issue K821).
    /// </summary>
    private bool HoldsFunction(KurzType type, HashSet<object> met) => type switch
    {
        FunctionType or TypeParameterType => true,
        ListType l => HoldsFunction(l.Element, met),
        MapType m => HoldsFunction(m.Value, met),
        UnionType { Named: { } n } when !met.Add(n) => false, // D22: one that holds itself through a list or a map ends
        UnionType u => u.Cases.Any(c => HoldsFunction(c, met)),
        DataType d => DataHoldsFunction(d, met),
        ClassType c => ClassHoldsFunction(c.Symbol, met),
        InterfaceType i => met.Add(i.Symbol) && ClassesInReach.Any(x => !x.IsActor && x.Interfaces.Contains(i.Symbol) && ClassHoldsFunction(x, met)),
        _ => false, // a number, a string, a pointer, a C function
    };

    /// <summary>The classes of the folders the file uses and of <c>std/</c>, whose checkers ended before the file's began: read once.</summary>
    private List<ClassSymbol>? classesOfTheFolders;

    // a class of std/ or of a folder is in no table of the file's classes (W1): the classes derived from one, and those that implement an
    // interface, are read from the file's table and from the models of the folders it uses and of std/
    private IEnumerable<ClassSymbol> ClassesInReach =>
        classDeclared.Concat(classesOfTheFolders ??= [.. used.Values.SelectMany(u => u.model.Classes), .. std?.model.Classes ?? []]);
    // M7, R9: an instance holds what its fields hold, a field of a function type among them (section 4 assumes a class can hold
    // one where a field of it can), and a value of its type what an instance of a class derived from it holds too, as K6 lets one
    // stand where its base does; a class that reaches itself through its fields ends the walk
    private bool ClassHoldsFunction(ClassSymbol c, HashSet<object> met)
    {
        if (!met.Add(c))
        {
            return false;
        }

        var holds = ClassesInReach.Where(x => x.HasBaseOrIs(c)).Append(c).Distinct()
            .Any(x => x.Fields.Any(f => HoldsFunction(f.Type, met)));
        return holds;
    }

    // a type holds what its type arguments hold, whether a field stores them or not, as Rust's `PhantomData<T>` keeps the borrow of
    // its argument, so `Q<() => int>` holds one for any `data Q<T>`; a type met again in the question has its fields read at the
    // first meeting, so it answers by its type arguments alone, read before `met`, `Q<() => int>` through the field `N` of a `data
    // Q<T>(int X, List<Q<() => int>> N)` read at `Q<int>`; each argument is smaller than the type, so a type that holds itself with
    // other arguments, `P<List<T>>` in a `P<T>`, ends the walk
    private bool DataHoldsFunction(DataType d, HashSet<object> met)
    {
        if (d.TypeArguments.Any(a => HoldsFunction(a, met)))
        {
            return true;
        }

        if (!met.Add(d.Symbol))
        {
            return false;
        }

        var holds = d.Symbol.Fields.Any(f => HoldsFunction(SubstituteData(d, f.Type), met))
            || DerivedFrom(d.Symbol).Any(x => HoldsFunction(x, met));
        return holds;
    }

    /// <summary>
    /// M7, the types Rust's `Copy` stands for, and what is copied beside them: whether the
    /// expression holds a copy of a value of the type: a number, a <c>bool</c>, a <c>char</c>, a pointer, a time, the type of a C
    /// function, a function value, a value of an enum or a set of a <c>flags</c> type, as C# copies the value of an enum, a <c>[Flags]</c> one
    /// too (Rust copies one only under <c>#[derive(Clone, Copy)]</c>),
    /// and a <c>data</c> value or a union made only of such types that holds no value of its own type, as Rust's <c>Copy</c> types; a <c>data</c>
    /// type only where every type derived from it is too (the record's assumption,
    /// section 4). <c>null</c> holds nothing, so that a value that may be <c>null</c> is copied where the type beside it is, as Rust's
    /// <c>Option&lt;i32&gt;</c> is <c>Copy</c> (issue K947). A type the checker could not tell is copied, so that its error stays the one reported (E1).
    /// </summary>
    private bool Copied(KurzType type) => Copied(type, [], []);

    private bool Copied(KurzType type, HashSet<DataSymbol> path, HashSet<DataType> read) => type switch
    {
        PrimitiveType p => p.Kind != Primitive.String,
        PointerType or AtomicType or CFunctionType or FunctionType or VoidType or NullType or ErrorType or EnumType or FlagsType => true, // R19: a view is the pointer it holds
        UnionType u => u.Cases.All(c => Copied(c, path, read)),
        DataType d => CopiedData(d, path, read),
        _ => false, // a list, a string, a type parameter
    };

    // the data types on the way to this one: a type met again holds a value of its own type, as a Rust type does through a `Box`,
    // which is not `Copy`; one read already is copied, since one that is not ends the question, so that each is read once (issue K928)
    private bool CopiedData(DataType d, HashSet<DataSymbol> path, HashSet<DataType> read)
    {
        if (!path.Add(d.Symbol))
        {
            return false;
        }

        var copied = !read.Add(d) || (d.Symbol.Fields.All(f => Copied(SubstituteData(d, f.Type), path, read))
            && DerivedFrom(d.Symbol).All(x => Copied(x, path, read)));
        path.Remove(d.Symbol);
        return copied;
    }
}
