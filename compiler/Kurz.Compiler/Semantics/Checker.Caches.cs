using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary> J16: <c>cache</c> and <c>cached</c>, two forms of the language and no keywords of <c>std/</c> (record section 9): a
/// declaration at a file's top level, <c>cache users&lt;int, User&gt; for 5min idle 1min max 5000</c>, which declares a name every
/// function and actor reaches, and a use, <c>cached users[id] { LoadUser(id) }</c>, whose value is the entry of the key, the body run to
/// fill it where the cache holds none; <c>users.Remove(id)</c> and <c>users.Clear()</c> drop entries. The emitter lowers each to the
/// runtime's table of the caches.
/// </summary>
public sealed partial class Checker
{
    /// <summary>J16: the bound of a cache whose declaration writes no <c>max</c> (record section 9).</summary>
    internal const int DefaultCacheBound = 10000;

    private readonly Dictionary<string, CacheSymbol> caches = new(StringComparer.Ordinal); // J16: the caches the file declares and the checker took, by name

    // J16, K1: a time or the bound of a cache is being read, in which a name a use at the top level declares from a constant gives that
    // constant, as a default value's read gives it (J17), so that the build refuses it as it refuses a literal (assumed: the build's
    // reading of K1's "a `const`", which no declaration of Kurz declares)
    private bool readingCacheValue;

    /// <summary> J16: registers the caches the statements of the file's top level declare, in the order of the file, once the functions,
    /// the types, the state outside a function and the names of J17 are declared: a name that one of them, a top-level variable or a cache
    /// before it takes already is <c>redeclared</c> at the declaration, naming what takes it, and the declaration declares nothing (record
    /// section 9, assumed: C10 of's names are).
    /// </summary>
    private void RegisterCaches(IReadOnlyList<Statement> statements)
    {
        var variables = new HashSet<string>(StringComparer.Ordinal);
        TopLevelDeclarations(statements, variables);
        TopLevelInferred(statements, variables);
        foreach (var d in statements.OfType<CacheDeclaration>())
        {
            if ((DeclaredNameClash(d.Name, variables) ?? (caches.TryGetValue(d.Name, out var before) ? $"that the cache at {Lined(before.Line)} declares" : null)) is { } clash)
            {
                Report(ErrorIds.Redeclared, d.Line, $"`{d.Name}` is already declared: the cache at {Lined(d.Line)} declares a name {clash} (J16, V9)");
                continue;
            }

            caches[d.Name] = new CacheSymbol(d);
        }
    }

    /// <summary>J16, F16, Z2: the names a declaration without its type, <c>users = 1</c>, makes at the outermost level of the top-level code, a statement of a <c>parallel</c> block's among them.</summary>
    private static void TopLevelInferred(IEnumerable<Statement> statements, HashSet<string> names)
    {
        foreach (var s in statements)
        {
            if (s is AssignOrDeclare a)
            {
                names.Add(a.Name);
            }
            else if (s is Block { Parallel: true } p)
            {
                TopLevelInferred(p.Statements, names);
            }
        }
    }

    /// <summary>J16: the end of <c>redeclared</c> for a name a cache takes, which no variable and no parameter takes (F16).</summary>
    private string CacheTaken(CacheSymbol cache) => $"`{cache.Name}` is the cache declared at {Lined(cache.Line)}, and no variable takes its name (J16, F16)";

    /// <summary> J16: the types of each cache's declaration, read before any value and any template of the file's keywords, since the
    /// initial value of a <c>static</c> field and a template (J2) can hold a use, which is checked against them (issue K1116): the key a
    /// type a <c>Map</c> takes as a key (M9) and the value a type whose values the table copies between heaps (U12), else
    /// <c>cache-value-type</c> (assumed: C6). A cache whose types report an error is taken all the same, so that its uses report nothing
    /// more (E1).
    /// </summary>
    private void ResolveCaches()
    {
        foreach (var cache in caches.Values.OrderBy(c => c.Line))
        {
            var d = cache.Declaration;
            cache.Key = Resolve(d.Key);
            cache.Value = Resolve(d.Value);
            if (!Types.IsError(cache.Key) && RefusesKey(cache.Key, d))
            {
                cache.Key = Types.Error;
            }

            if (!Types.IsError(cache.Value) && ValueRefusal(cache.Value) is { } why)
            {
                Report(ErrorIds.CacheValueType, d.Line, $"the values of the cache `{d.Name}` are `{cache.Value}`, which {why}: the table holds a copy of each value and a hit copies it into the reader's heap (J16, U12)");
                cache.Value = Types.Error;
            }
        }
    }

    /// <summary> J16: the values of each cache's declaration, read once the names of J17 are made and before the bodies: <c>for</c> and
    /// <c>idle</c> a <c>duration</c> and <c>max</c> an <c>int</c>, any expression of its type read in a frame of its own, as a
    /// function's body reads (F16), a literal or one folded from literals of zero or less refused here, <c>cache-duration</c> and
    /// <c>cache-bound</c>, and any other value read at the program's start (record section 9; assumed). A cache whose
    /// values report an error is taken all the same, so that its uses report nothing more (E1).
    /// </summary>
    private void CheckCaches()
    {
        foreach (var cache in caches.Values.OrderBy(c => c.Line))
        {
            var d = cache.Declaration;
            var around = frame;
            frame = new Frame { ReturnType = Types.Void, Line = d.Line, Reserved = ReservedAt(d.Line) };
            PushScope();
            try
            {
                readingCacheValue = true;
                CacheDuration(d.Life, $"the time to live of the cache `{d.Name}`");
                if (d.Idle is { } idle)
                {
                    CacheDuration(idle, $"the idle time of the cache `{d.Name}`");
                }

                if (d.Max is { } max)
                {
                    CacheBound(max, d.Name);
                }
            }
            finally
            {
                readingCacheValue = false;
                PopScope();
                frame = around;
            }

            model.RecordCache(cache);
        }
    }

    /// <summary> J16, C6: a key of a cache is refused as a <c>Map</c>'s key is (M9): a class whose <c>equal by</c> names a <c>mut</c> field
    /// is <c>mutable-key</c> (K12), a type that takes no <c>==</c> <c>type-mismatch</c> (T18), one that is or reaches a <c>weak</c>
    /// reference <c>weak-key</c> (R3), and a key the build does not read <c>not supported</c> (assumed: C6); whether it refused it.
    /// </summary>
    private bool RefusesKey(KurzType key, CacheDeclaration d)
    {
        if (key is ClassType { Symbol: var tag } && tag.EqualBy.FirstOrDefault(f => f.Mut) is { } changing)
        {
            Report(ErrorIds.MutableKey, d.Line, $"`{key}` names the `mut` field `{changing.Name}` in its `equal by`, so a key's hash changes where the field is assigned: key the cache `{d.Name}` by a copy of the field (J16, K12)");
            return true;
        }

        switch (KeyOf(key))
        {
            case (KeyFault.Mismatch, var why):
                Report(ErrorIds.TypeMismatch, d.Line, $"a key of the cache `{d.Name}` is compared with `==`, which `{key}` does not take: {why} (J16, M9, T18)");
                return true;
            case (KeyFault.Weak, var why):
                Report(ErrorIds.WeakKey, d.Line, $"{why}, so the cache `{d.Name}` would not find its entry again: key it by a value of the instance (J16, R3)");
                return true;
            case (KeyFault.Unbuilt, var why):
                NotSupported(d.Line, $"a cache with keys of type `{key}`: {why} (J16, M9)");
                return true;
            default:
                return false;
        }
    }

    /// <summary>J16, K1: a time of a cache, a <c>duration</c> as a bound of <c>within</c> is (U40), a constant of zero or less <c>cache-duration</c>.</summary>
    private void CacheDuration(Expression e, string of)
    {
        CheckBound(e, of, "J16");
        if (ConstantBound(model, e) && ((IntegerConstant)model.TypeOf(e).Constant!).Value <= 0)
        {
            Report(ErrorIds.CacheDuration, BoundLine(e), $"{of} is {DefaultText(e)}; a duration of a cache is positive (J16)");
        }
    }

    /// <summary>J16, K1: the bound of a cache, an <c>int</c>, a constant of zero or less <c>cache-bound</c>.</summary>
    private void CacheBound(Expression e, string name)
    {
        var t = CheckExpression(e, Types.Int);
        if (Types.IsVoid(t.Type))
        {
            Report(ErrorIds.Syntax, e.Line, "a call with a `void` success used as a value (O10)");
        }
        else if (!t.IsError && !Types.Assignable(t.Type, Types.Int))
        {
            Report(ErrorIds.TypeMismatch, e.Line, $"the bound of the cache `{name}` is an `int`, not {Types.A(t.Type)} (J16)");
        }
        else if (ConstantCacheBound(model, e) && ((IntegerConstant)model.TypeOf(e).Constant!).Value <= 0)
        {
            Report(ErrorIds.CacheBound, BoundLine(e), $"the bound of the cache `{name}` is {DefaultText(e)}; a bound is positive (J16)");
        }
    }

    /// <summary>J16, K1: whether the bound of a cache is a constant the build knows, which the program's start reads with no check.</summary>
    internal static bool ConstantCacheBound(SemanticModel model, Expression bound) =>
        model.HasType(bound) && model.TypeOf(bound) is { Constant: IntegerConstant };

    /// <summary>
    /// J16, U12: why the table cannot hold values of the type, null where it can: a value that no word makes cross between heaps, a
    /// function value or an interface's, a handle, which crosses with <c>move</c> alone, where the table gives each reader a copy, a
    /// pointer or a view, and a limit of the build's crossing.
    /// </summary>
    private string? ValueRefusal(KurzType value)
    {
        if (Types.IsVoid(value))
        {
            return "is no type of a value";
        }

        var (kind, why, limit, raw) = CrossingOf(value);
        return kind is ActorCrossing.Never or ActorCrossing.MoveAlone ? $"holds {why}"
            : raw is not null ? $"reaches {raw}, which crosses into no other heap"
            : limit is not null ? $"holds {limit}, which the build copies into no other heap"
            : null;
    }

    /// <summary> J16: <c>cached users[id] { ... }</c>. A name that names nothing is <c>unknown-name</c>, one that names no cache
    /// <c>cached-not-a-cache</c> (assumed: C7); a key of another type than the cache's is <c>type-mismatch</c> (C15); the body's last
    /// statement gives the value, of the cache's value type, and a body that ends in no value is <c>syntax</c>, as <c>retry</c>'s is
    /// (J14); a <c>return</c>, <c>break</c> or <c>continue</c> that leaves the body is <c>cached-jump</c>, under an id of the
    /// form's own (assumed). A use whose value type is or holds a list or a map gets the lint <c>cache-copies</c>, since each hit copies
    /// it.
    /// </summary>
    private Typed CheckCached(CachedExpression c, KurzType? expected)
    {
        if (!caches.TryGetValue(c.Name, out var cache) || IsMemberName(c.Name))
        {
            if (Lookup(c.Name).Variable is { } named)
            {
                named.Read = true; // E1: the use's one error, and no `unused-variable` for the name it stands before
            }

            if (NamesSomething(c.Name))
            {
                Report(ErrorIds.CachedNotACache, c.Line, $"`{c.Name}` names no cache: `cached` reads a cache that a `cache` declaration at a file's top level declares (J16)");
            }
            else
            {
                Report(ErrorIds.UnknownName, c.Line, $"`{c.Name}` is not declared (J16)");
            }

            Push(drops: true);
            CheckExpression(c.Key, null);
            CheckCachedBody(c, null);
            Pop(commit: false);
            return Typed.Error;
        }

        model.RecordCached(c, cache);
        var key = CheckExpression(c.Key, cache.Key);
        if (!key.IsError && !Types.IsError(cache.Key) && !Types.Assignable(key.Type, cache.Key))
        {
            ReportMismatch(key.Type, cache.Key, c.Key.Line, $"the key of the cache `{c.Name}` is {Types.A(cache.Key)}, not {Types.A(key.Type)}", "J16");
        }

        new KeywordWalk((s, loops, lambda) =>
        {
            var jump = lambda ? null : s switch
            {
                ReturnStatement => "return",
                FailStatement => "fail",
                BreakStatement when loops == 0 => "break",
                ContinueStatement when loops == 0 => "continue",
                _ => null,
            };
            if (jump is not null)
            {
                Report(ErrorIds.CachedJump, s.Line, $"`{jump}` cannot leave the body of `cached`, which gives the cache its value or fails (J16)");
            }
        }).Statements(c.Body.Statements);

        var known = frame.Known;
        CheckCachedBody(c, cache.Value);
        frame.Known = known.Intersect(frame.Known); // N3: a hit runs no body, so what a check in it shows says nothing after the use (issue K964)
        if (!Types.IsError(cache.Value) && HoldsCollection(cache.Value, []))
        {
            lints[c.Origin] = Diagnostic.Warning(LintIds.CacheCopies, c.Line,
                $"each hit of the cache `{c.Name}` copies its value, {Types.A(cache.Value)}, which holds a list or a map, into the reader's heap (J16)");
        }

        return new Typed(cache.Value);
    }

    /// <summary>J16: the body of <c>cached</c>, its statements in a scope of their own and its last statement the value, of <paramref name="value"/> where it is given.</summary>
    private void CheckCachedBody(CachedExpression c, KurzType? value)
    {
        var statements = c.Body.Statements;
        PushScope();
        var unreached = frame.Unreached;
        foreach (var s in statements.SkipLast(1))
        {
            if (CheckStatement(s) == Flow.Ends)
            {
                frame.Unreached = true; // F3, N3: what follows it is never reached
            }
        }

        if (statements is [.., ExpressionStatement last])
        {
            var typed = CheckExpression(last.Expression, value, keepCases: value is not null && Types.KeepsCases(value));
            if (Types.IsVoid(typed.Type))
            {
                Report(ErrorIds.Syntax, last.Line, "the body of `cached` ends in a call with a `void` success, and the cache takes a value (J16, O10)");
            }
            else if (value is not null && !typed.IsError && !Types.IsError(value) && !Types.Assignable(typed.Type, value))
            {
                ReportMismatch(typed.Type, value, last.Line, $"{Types.A(typed.Type)} where the cache's value, {Types.A(value)}, is required", "J16");
            }
        }
        else
        {
            if (statements is [.., var other])
            {
                CheckStatement(other);
            }

            Report(ErrorIds.Syntax, statements.Count > 0 ? statements[^1].Line : c.Body.EndLine, "the body of `cached` ends in the value it gives the cache, an expression (J16)");
        }

        frame.Unreached = unreached;
        PopScope();
    }

    /// <summary>
    /// J16, K3: whether a value of the type is or holds a list or a map, read through nullable types, unions, data values and the types
    /// derived from theirs (<see cref="PartsOf"/>), classes and weak references; a data type met again is read through its type arguments alone (<see cref="HeldArguments"/>), so that a second field of
    /// one generic data type with other arguments, <c>Pair&lt;List&lt;int&gt;, int&gt;</c> beside <c>Pair&lt;int, int&gt;</c>, is read.
    /// </summary>
    private bool HoldsCollection(KurzType type, HashSet<object> seen) => type switch
    {
        ListType or MapType => true,
        WeakRefType w => HoldsCollection(w.Target, seen),
        UnionType u => u.Cases.Any(c => HoldsCollection(c, seen)),
        DataType d when seen.Add(d.Symbol) => PartsOf(d).Any(t => HoldsCollection(t, seen)),
        DataType d => HeldArguments(d).Any(a => HoldsCollection(a, seen)),
        ClassType c => seen.Add(c.Symbol) && classDeclared.Where(x => x.HasBaseOrIs(c.Symbol)).Prepend(c.Symbol).SelectMany(k => k.Fields).Any(f => HoldsCollection(f.Type, seen)), // K6: an instance of a derived class stands where its base does
        _ => false,
    };

    /// <summary>J16, C7: whether the name names anything a <c>cached</c> use can stand before, a variable, a member, a function, a type, state or a name of J17.</summary>
    private bool NamesSomething(string name) =>
        Lookup(name, capture: false).Variable is not null || IsDeclaredName(name) || declaredNames.ContainsKey(name) || (frame.Reserved?.Contains(name) ?? false) || name == "args";

    /// <summary> J16: a cache's <c>Remove(key)</c>, which gives whether it dropped an entry that held a value, and <c>Clear()</c>, which
    /// drops every entry and gives nothing (assumed); a key of another type is <c>type-mismatch</c>, other arguments
    /// <c>argument-mismatch</c>, and another member <c>unknown-name</c>.
    /// </summary>
    private Typed CheckCacheCall(CallExpression c, MemberAccess m, CacheSymbol cache)
    {
        model.RecordCacheCall(c, cache);
        var plain = c.Arguments.All(a => a.Name is null && a.Word == ArgumentWord.None) && c.TypeArguments.Count == 0 && c.Within is null;
        switch (m.Member)
        {
            case "Remove" when plain && c.Arguments.Count == 1:
                {
                    var key = CheckExpression(c.Arguments[0].Value, cache.Key);
                    if (!key.IsError && !Types.IsError(cache.Key) && !Types.Assignable(key.Type, cache.Key))
                    {
                        ReportMismatch(key.Type, cache.Key, c.Arguments[0].Value.Line, $"the key of the cache `{cache.Name}` is {Types.A(cache.Key)}, not {Types.A(key.Type)}", "J16");
                    }

                    model.RecordCall(c, new CallInfo(CallKind.CacheRemove, null, null, null, NoMap, [0], 1, Types.Bool));
                    return new Typed(Types.Bool);
                }

            case "Clear" when plain && c.Arguments.Count == 0:
                model.RecordCall(c, new CallInfo(CallKind.CacheClear, null, null, null, NoMap, [], 0, Types.Void));
                return new Typed(Types.Void);
            case "Remove" or "Clear":
                Report(ErrorIds.ArgumentMismatch, c.Line, $"`{cache.Name}.{m.Member}` takes {(m.Member == "Remove" ? "the key alone" : "no argument")}, written with no name and no word (J16)");
                break;
            default:
                Report(ErrorIds.UnknownName, m.Line, $"`{cache.Name}` is a cache, whose members are `Remove(key)` and `Clear()`, and `{m.Member}` is none (J16)");
                break;
        }

        Push(drops: true);
        foreach (var a in c.Arguments)
        {
            CheckExpression(a.Value, null);
        }

        Pop(commit: false);
        return Typed.Error;
    }
}
