using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Emit;

/// <summary>
/// J16: <c>cache</c> and <c>cached</c>, forms of the language (record section 9, the owner, 2026-12-09, issue 713, comment 7543506436,
/// "Both core"), lowered to the runtime's table of the caches: a declaration to a global that holds the cache's number, which
/// <c>CacheMade</c> gives at the program's start, before the first statement and, in a test build, before the first test (assumed: F3 (a)
/// of comment 7544154434); a <c>cached</c> use to <c>CacheJoined</c> and, where it runs the body, <c>CacheLanded</c>; <c>Remove</c> and
/// <c>Clear</c> to <c>CacheDropped</c> and <c>CacheEmptied</c>. The runtime knows no type: the emitted code hashes the key, as it hashes a
/// map's key, and hands the runtime a table of its types, the sizes of a key and of a value, the equality of two keys and the copy of a key
/// and of a value into a heap, each copy the one a value makes when it crosses to another actor (U12), so that the table, outside every
/// actor's heap, holds copies and a hit gives the reader a copy in its own heap (Q2 of comment 7372016737).
/// </summary>
public sealed partial class Emitter
{
    private readonly Dictionary<CacheSymbol, string> cacheGlobals = new(ReferenceEqualityComparer.Instance); // J16: the global of each cache's number

    // J16: the region of the body of a `cached` use whose fill runs, with the slot of its entry: a case the body propagates out of the use
    // leaves the region (`Leaving`), and its exit fails the fill there (`EndFill`)
    private readonly Dictionary<List<(string Value, KurzType Type)>, string> regionFills = new(ReferenceEqualityComparer.Instance);

    /// <summary>J16: the global of each cache of the program, its number, 0 before its opening at the start sets it.</summary>
    private void DeclareCaches()
    {
        foreach (var cache in Model.Caches)
        {
            var global = $"@\"cache.{unit.Prefix}.{cache.Name}\"";
            module.Global($"{global} = internal global i64 0");
            cacheGlobals[cache] = global;
        }
    }

    /// <summary>
    /// J16: the opening of each cache, in the order of the file, at the program's start, after the names of J17 its values may read are made
    /// and before the first statement and the first test: its time to live, its idle time, 0 where it has none, and its bound, 10000 where
    /// it has none (Q7), each read as written, any expression of its type (the owner, 2026-12-09, issue 713, comment 7544168498, K1, "Any
    /// expression"), and one that is no constant and comes out zero or less the run-time error <c>invalid-input</c> at the line of the
    /// declaration, which the runtime's <c>CacheRefused</c> writes (assumed: the run-time id of a computed bound of <c>within</c>, U40, U41).
    /// </summary>
    private void EmitCacheOpenings()
    {
        foreach (var cache in Model.Caches)
        {
            var d = cache.Declaration;
            var f = fn;
            var around = f.Location;
            var outer = origin;
            origin = d.Line; // the trace of a refusal, and of a call its values make, names the declaration's line, as a statement's does
            At(d.Line);
            try
            {
                InRegion(() =>
                {
                    var life = CacheDuration(d.Life, 0, cache);
                    var idle = d.Idle is { } i ? CacheDuration(i, 1, cache) : "0";
                    var bound = d.Max is { } max ? CacheBound(max, cache) : Number(Checker.DefaultCacheBound);
                    var id = fn.Value($"call i64 {RuntimeFunction("CacheMade")}(i64 {life}, i64 {idle}, i32 {bound})");
                    fn.Emit($"store i64 {id}, ptr {cacheGlobals[cache]}");
                });
            }
            finally
            {
                f.Location = around;
                origin = outer;
            }
        }
    }

    private string CacheDuration(Expression e, int kind, CacheSymbol cache)
    {
        var value = Convert(EmitExpression(e), TypeOf(e), Types.Duration, e.Line);
        if (!Checker.ConstantBound(Model, e))
        {
            CachePositive(fn.Value($"icmp sgt i64 {value}, 0"), kind, value, cache);
        }

        return value;
    }

    private string CacheBound(Expression e, CacheSymbol cache)
    {
        var value = Convert(EmitExpression(e), TypeOf(e), Types.Int, e.Line);
        if (!Checker.ConstantCacheBound(Model, e))
        {
            CachePositive(fn.Value($"icmp sgt i32 {value}, 0"), 2, fn.Value($"sext i32 {value} to i64"), cache);
        }

        return value;
    }

    private void CachePositive(string positive, int kind, string value, CacheSymbol cache)
    {
        var refused = fn.Label("cache.refused");
        var taken = fn.Label("cache.positive");
        fn.CondBranch(positive, taken, refused);
        fn.Block(refused);
        fn.Emit($"call void {RuntimeFunction("CacheRefused")}(i32 {kind}, i64 {value}, %kz.str {StringValue(cache.Name)}, %kz.str {StringValue(unit.File)}, i32 {Number(cache.Line)})");
        fn.Unreachable();
        fn.Block(taken);
    }

    /// <summary>
    /// J16: <c>cached users[id] { ... }</c>. <c>CacheJoined</c> gives 1 where it copied the entry's value into the result's slot, a hit or the
    /// value of a fill the use waited for, and 0 where the use runs the fill: the body then runs where the use stands, as a block whose last
    /// statement gives the value, which <c>CacheLanded</c> copies into the entry, waking its waiters. A case the body propagates out of the
    /// use fails the fill (<see cref="EndFill"/>), so that nothing is stored and a waiter runs the body in turn (the owner, 2026-12-03, issue
    /// 713, comment 7372016737, Q5); a crash fails it at the actor's fall (the runtime's <c>CacheFell</c>).
    /// </summary>
    private string EmitCached(CachedExpression c)
    {
        var cache = Model.CacheOf(c);
        var (key, value) = (cache.Key, cache.Value);
        var (slot, hash) = CacheKey(Convert(EmitExpression(c.Key), TypeOf(c.Key), key, c.Key.Line), key);
        var types = CacheTypes(key, value);
        var result = fn.Alloca(Ir(value), "cache.value");
        var fill = fn.Alloca("ptr", "cache.fill", "null");
        var id = fn.Value($"load i64, ptr {cacheGlobals[cache]}");
        var given = fn.Value($"call i32 {RuntimeFunction("CacheJoined")}(i64 {id}, ptr {types}, i64 {hash}, ptr {slot}, ptr {result}, ptr {fill}, %kz.str {StringValue(unit.File)}, i32 {Number(c.Line)})");
        var run = fn.Label("cache.fill");
        var done = fn.Label("cache.given");
        fn.CondBranch(fn.Value($"icmp ne i32 {given}, 0"), done, run);
        fn.Block(run);
        List<(string Value, KurzType Type)>? body = null;
        InRegion(() =>
        {
            body = regions[^1];
            regionFills[body] = fill;
            var statements = c.Body.Statements;
            var last = (ExpressionStatement)statements[^1];
            InScope(() =>
            {
                for (var i = 0; i < statements.Count - 1 && !fn.Terminated; i++)
                {
                    EmitStatement(statements[i]);
                }

                if (!fn.Terminated)
                {
                    InRegion(() => fn.Emit($"store {Ir(value)} {Convert(Owned(last.Expression), TypeOf(last.Expression), value, last.Line)}, ptr {result}"));
                }
            });

            regionFills.Remove(body);
            if (!fn.Terminated)
            {
                fn.Emit($"call void {RuntimeFunction("CacheLanded")}(ptr {fn.Value($"load ptr, ptr {fill}")}, ptr {types}, ptr {result})");
            }
        });

        regionFills.Remove(body!);
        if (!fn.Terminated)
        {
            fn.Branch(done);
        }

        fn.Block(done);
        return fn.Value($"load {Ir(value)}, ptr {result}");
    }

    /// <summary>J16: at a jump out of the region of a fill's body, a case it propagates, the fill failed (<c>CacheAbandoned</c>).</summary>
    private void EndFill(List<(string Value, KurzType Type)> temporaries)
    {
        if (regionFills.TryGetValue(temporaries, out var fill))
        {
            fn.Emit($"call void {RuntimeFunction("CacheAbandoned")}(ptr {fn.Value($"load ptr, ptr {fill}")})");
        }
    }

    /// <summary>J16: a cache's <c>Remove(key)</c>, whether it dropped an entry that held a value (assumed: C5 (b) of comment 7544154434).</summary>
    private string EmitCacheRemove(CallExpression c)
    {
        var cache = Model.CacheOf(c);
        var argument = c.Arguments[0].Value;
        var (slot, hash) = CacheKey(Convert(EmitExpression(argument), TypeOf(argument), cache.Key, argument.Line), cache.Key);
        var id = fn.Value($"load i64, ptr {cacheGlobals[Model.CacheOf(c)]}");
        return fn.Value($"call i1 {RuntimeFunction("CacheDropped")}(i64 {id}, ptr {CacheTypes(cache.Key, null)}, i64 {hash}, ptr {slot})");
    }

    /// <summary>J16: a cache's <c>Clear()</c>, which drops every entry and every fill that runs (assumed: C8 (a) of comment 7544154434).</summary>
    private string? EmitCacheClear(CallExpression c)
    {
        fn.Emit($"call void {RuntimeFunction("CacheEmptied")}(i64 {fn.Value($"load i64, ptr {cacheGlobals[Model.CacheOf(c)]}")})");
        return null;
    }

    /// <summary>The key in a slot of the frame, which the runtime reads during its call alone, and its hash under the block of the caches, the fast hash, equal for two keys equal by <see cref="Equal"/>.</summary>
    private (string Slot, string Hash) CacheKey(string key, KurzType type)
    {
        var slot = fn.Alloca(Ir(type), "cache.key");
        fn.Emit($"store {Ir(type)} {key}, ptr {slot}");
        return (slot, KeyHash(fn.Value($"call ptr {RuntimeFunction("CacheHashed")}()"), key, type));
    }

    /// <summary>
    /// The table of a cache's types that the runtime's entries take: the size of a key and of a value, the function that says whether
    /// the keys in two slots are equal, and the copy of a key and of a value from a slot into a slot, in a heap; a <c>Remove</c>, which
    /// reads no value, names none. Declared once for each pair of types, by its text.
    /// </summary>
    private string CacheTypes(KurzType key, KurzType? value)
    {
        var same = Helper($"cache.same.{Lower.Mangle(key)}", "i32", ["ptr", "ptr"], () =>
        {
            var l = fn.Value($"load {Ir(key)}, ptr %a0");
            var r = fn.Value($"load {Ir(key)}, ptr %a1");
            fn.Return($"i32 {fn.Value($"zext i1 {Equal(l, r, key, 0)} to i32")}");
        });
        var name = $"@\"cache.types.{Lower.Mangle(key)}{(value is null ? "" : "." + Lower.Mangle(value))}\"";
        module.Declare($"{name} = private unnamed_addr constant {{ i64, i64, ptr, ptr, ptr }} {{ i64 {CacheSize(key)}, i64 {(value is null ? "0" : CacheSize(value))}, ptr {same}, ptr {CacheCopy(key)}, ptr {(value is null ? "null" : CacheCopy(value))} }}");
        return name;
    }

    private string CacheSize(KurzType type) => $"ptrtoint (ptr getelementptr ({Ir(type)}, ptr null, i32 1) to i64)";

    /// <summary>The copy of a value of the type from the slot <c>%a1</c> into the slot <c>%a0</c>, made in the heap <c>%a2</c>, as a value that crosses to another actor is copied (U12).</summary>
    private string CacheCopy(KurzType type) => Helper($"cache.copy.{Lower.Mangle(type)}", "void", ["ptr", "ptr", "ptr"], () =>
    {
        CrossInto("%a0", fn.Value($"load {Ir(type)}, ptr %a1"), type, null, "%a2");
        fn.Return(null);
    });
}
