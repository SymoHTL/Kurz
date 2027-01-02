using System.Collections;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;
using Xunit;
using VoidType = Kurz.Compiler.Syntax.VoidType;

namespace Kurz.Compiler.Tests;

/// <summary>
/// T33: the copy of a function's syntax that each copy of a generic function that reads its type is checked on. The checker's model
/// keys a node by its reference, so a node the copy shares with the parser's tree, or with another copy, would carry the types of
/// whichever copy was checked last.
/// </summary>
public sealed class SyntaxCopyTests
{
    /// <summary>A function whose body holds every kind of expression, statement, pattern and type syntax a body can hold.</summary>
    private const string Program = """
        data Point(int X, int Y)

        int Every<T, const Mode M = Mode.Plain>(T value, mut List<int> xs, int step = 1) within 2s {
            a = 1
            mut int b = 2
            b = a + -b
            xs[0] = 3
            c = 1.5
            d = 5s
            e = 'x'
            g = true
            h = "text {a} and {b}"
            n = Point(1, 2)
            m = n with { X = 4 }
            k = n.X
            q = w.Get(a) within 2s
            lambda = (int x) => x * 2
            other = (int x) => {
                return x
            }
            r = 0..3
            s = 0..<3
            p = (a)
            check a == (1)
            advance 1s
            mock Point with Point
            int? maybe = null
            List<int?> list = [1, null]
            Map<string, int | bool> map = Map<string, int | bool>()
            (int) => int f = lambda
            if g {
                print(1)
            } else if b > 0 {
                print(2)
            } else {
                print(3)
            }

            while b < 10 {
                b = b + 1
                if b == 5 {
                    continue
                }

                break
            }

            for i in xs {
                print(i)
            }

            for key, entry in map {
                print(key)
            }

            for i in Read(xs) {
                print(i)
            } else {
                Late l => { return l.At }
            }

            worker = spawn Worker(a) on crash restart after 1ms max 2 in 1min
            other2 = spawn Worker(a) on crash (c) {
                stop
            }

            match T.Kind {
                TypeKind.Int => print(value)
                else => print(0)
            }

            label = match maybe {
                int v => v
                null => 0
            }

            raw {
                print(1)
            }

            print("{h} {m} {k} {other(1)} {r} {s} {p} {list} {f(1)} {label} {c} {d} {e} {step}")
            if a > 100 {
                throw 1
            }

            return a
        }
        """;

    private static FunctionDeclaration Parse()
    {
        var diagnostics = new DiagnosticBag();
        var tree = Parser.Parse(SourceText.FromString("copy.kz", Program), diagnostics);
        Assert.Empty(diagnostics.Items);
        return tree.Statements.OfType<FunctionDeclaration>().Single();
    }

    [Fact]
    public void A_copy_shares_no_node_with_its_original()
    {
        var original = Parse();
        var copy = SyntaxCopy.Copy(original);
        var before = Nodes(original);
        var after = Nodes(copy);

        // the walk reached the whole body, every kind of node the program holds, and the copy has the same shape
        Assert.True(before.Count > 240, $"the walk reached {before.Count} nodes");
        var kinds = before.Select(n => n.GetType().Name).Distinct().Count();
        Assert.True(kinds > 45, $"the walk reached {kinds} kinds of node");
        Assert.Equal(before.Select(n => n.GetType()), after.Select(n => n.GetType()));
        Assert.Equal(original.ToString(), copy.ToString(), StringComparer.Ordinal);
        var shared = before.Intersect(after, ReferenceEqualityComparer.Instance).ToList();
        Assert.True(shared.Count == 0, $"shared: {string.Join(", ", shared.Select(n => n!.GetType().Name).Distinct())}");
    }

    [Fact]
    public void The_walk_shows_every_expression_once()
    {
        var original = Parse();
        var seen = new List<Expression>();
        SyntaxCopy.Walk(original, seen.Add);
        var expressions = Nodes(original).OfType<Expression>().ToList();
        Assert.Equal(expressions.Count, seen.Count);
        Assert.Empty(expressions.Except(seen, ReferenceEqualityComparer.Instance));
    }

    [Fact]
    public void A_copy_of_a_block_puts_what_the_rewrite_gives_in_place_of_an_expression_and_copies_the_rest()
    {
        // T33: a pass of a loop over `T.Fields` is such a copy, in which `f.Get(value)` becomes `(value).Field`; the rewrite is shown
        // every expression, in a hole, a lambda and an arm too, and copies what it keeps with the copier
        var body = Parse().BlockBody!;
        var copy = SyntaxCopy.Copy(body, (e, copyOf) => e is NameExpression { Name: "a" } n ? new ParenthesizedExpression(n.Line, copyOf(new NameExpression(n.Line, "z"))) : null);
        var before = Nodes(body);
        var after = Nodes(copy);
        var named = before.OfType<NameExpression>().Count(n => n.Name == "a");
        Assert.True(named >= 5, $"the body names `a` {named} times");
        Assert.DoesNotContain(after.OfType<NameExpression>(), n => n.Name == "a");
        Assert.Equal(named, after.OfType<NameExpression>().Count(n => n.Name == "z"));
        Assert.Equal(before.OfType<ParenthesizedExpression>().Count() + named, after.OfType<ParenthesizedExpression>().Count());
        Assert.Empty(before.Intersect(after, ReferenceEqualityComparer.Instance));
        Assert.Equal(body.ToString(), SyntaxCopy.Copy(body, (_, _) => null).ToString(), StringComparer.Ordinal); // a rewrite that gives nothing copies

        // what the checker wrote into a pass, `f.Default` and a side it excludes, a copy of the pass takes as it takes a literal: a loop
        // inside the loop copies its body once more
        var pass = SyntaxCopy.Copy(body, (e, _) => e is NameExpression { Name: "a" } n ? new ExcludedSide(n.Line) : null);
        var nested = Nodes(SyntaxCopy.Copy(pass, (_, _) => null)).OfType<ExcludedSide>().ToList();
        Assert.Equal(named, nested.Count);
        Assert.Empty(nested.Intersect(Nodes(pass).OfType<ExcludedSide>(), ReferenceEqualityComparer.Instance));
    }

    [Fact]
    public void Each_expression_of_a_copy_comes_from_the_expression_of_the_text_and_so_does_a_copy_of_a_copy()
    {
        // a lint and a refused call are kept by the text's expression (T33, T34, J4), which every copy names; what a rewrite makes itself
        // comes from nothing, while the expressions it copies inside it do; two expressions are equal by their text all the same
        var original = Parse();
        var copy = SyntaxCopy.Copy(original);
        var written = Nodes(original).OfType<Expression>().ToList();
        Assert.All(written, e => Assert.Same(e, e.Origin));
        Assert.All(written.Zip(Nodes(copy).OfType<Expression>()), p => Assert.Same(p.First, p.Second.Origin));
        Assert.All(written.Zip(Nodes(SyntaxCopy.Copy(copy)).OfType<Expression>()), p => Assert.Same(p.First, p.Second.Origin));

        var name = new NameExpression(1, "a");
        var inside = new NameExpression(2, "z");
        var made = Assert.IsType<ParenthesizedExpression>(SyntaxCopy.Copy(name, (e, copyOf) => ReferenceEquals(e, name) ? new ParenthesizedExpression(2, copyOf(inside)) : null));
        Assert.Same(made, made.Origin);
        Assert.NotSame(inside, made.Inner);
        Assert.Same(inside, made.Inner.Origin);
        var again = SyntaxCopy.Copy(name, (_, _) => null);
        Assert.NotSame(name, again);
        Assert.Equal(name, again);
        Assert.Equal(name.GetHashCode(), again.GetHashCode());
        Assert.NotEqual(name, new NameExpression(1, "b"));
    }

    [Fact]
    public void A_copy_of_a_whole_declaration_shows_each_type_and_each_name_it_holds_and_leaves_the_tree_as_it_is()
    {
        // Y9: the copy of a program in which `X` is `Y`; a type's members are copied one by one by the caller
        const string source = "class Old(Old a, int n = Old.One) : Base(Old.One), Face {\n    Old field = Old.One\n    pub Old(Old x) : this(x, Old.One) {\n        Old y = x\n    }\n    pub Old F<T: Old>(List<Old> l) requires Old.One > 0 => Old.One\n}\n"
            + "union U(Old, int)\ncache c<int, Old> for 5min max Old.One\nper run Old r = Old.One\nimpl Face for Old {\n}\n"
            + "actor W on crash (e) {\n    print(Old.One)\n    stop\n} {\n}\nint L() {\n    for x in Old.All() {\n    } else {\n        Old o => { return Old.One }\n    }\n    return 1\n}\ntest \"t\" (Old a) rows (Old.One) {\n    Old? z = a\n}\n";
        var bag = new DiagnosticBag();
        var tree = Parser.Parse(SourceText.FromString("a.kz", source), bag);
        Assert.False(bag.HasErrors, string.Join("; ", bag.Sorted));
        var before = tree.ToString();
        foreach (var s in tree.Statements.SelectMany(s => s is TypeDeclaration { Members: { } members } t ? [t with { Members = null }, .. members] : new[] { s }))
        {
            var copy = SyntaxCopy.CopyWhole(s, (e, _) => e is NameExpression { Name: "Old" } n ? n with { Name = "New" } : null, _ => null, t => t is NamedType { Name: "Old" } n ? n with { Name = "New" } : null);
            Assert.DoesNotContain(Nodes(copy), n => n is NamedType { Name: "Old" } or NameExpression { Name: "Old" });
            Assert.Equal(Nodes(s).Count, Nodes(copy).Count);
            Assert.Contains(Nodes(copy), n => n is NamedType { Name: "New" } or NameExpression { Name: "New" });
        }

        Assert.Equal(before, tree.ToString(), StringComparer.Ordinal);
    }

    /// <summary>
    /// Every kind of node, made with something in each place that holds one, shares none with its copy: the copier keeps what it does not name, as
    /// it kept the arms of a loop, <c>for line in f.Lines() { } else { ... }</c>, which no program of these tests held.
    /// </summary>
    [Fact]
    public void A_copy_of_each_kind_of_node_leaves_out_no_place_that_holds_another()
    {
        var kinds = typeof(Node).Assembly.GetTypes().Where(t => t is { IsAbstract: false } && new[] { typeof(Expression), typeof(Statement), typeof(Pattern), typeof(TypeSyntax) }.Any(t.IsSubclassOf)).ToList();
        Type[] declarations = [typeof(FunctionDeclaration), typeof(FieldDeclaration), typeof(ConstructorDeclaration), typeof(TestDeclaration), typeof(RunValueDeclaration), typeof(CacheDeclaration)];
        Type[] kept = [typeof(TypeDeclaration), typeof(ExternBlock), typeof(UseStatement), typeof(KeywordDeclaration)]; // a file alone holds them, and their copy keeps nodes by what CopyWhole says
        Assert.True(kinds.Count > 60, $"{kinds.Count} kinds of node");
        var shared = new List<string>();
        foreach (var kind in kinds.Except(kept))
        {
            var node = Made(kind, 0)!;
            object copy = node switch
            {
                Statement s when declarations.Contains(kind) => SyntaxCopy.CopyWhole(s, (_, _) => null, _ => null, _ => null),
                Statement s => SyntaxCopy.Copy(new Block(1, [s], 1), (_, _) => null).Statements[0],
                Expression e => SyntaxCopy.Copy(e, (_, _) => null),
                Pattern p => ((MatchStatement)SyntaxCopy.Copy(new Block(1, [new MatchStatement(1, new NameExpression(1, "x"), [new MatchArm(1, p, new ContinueStatement(1))])], 1), (_, _) => null).Statements[0]).Arms[0].Pattern,
                _ => ((VariableDeclaration)SyntaxCopy.Copy(new Block(1, [new VariableDeclaration(1, default, (TypeSyntax)node, "x", null)], 1), (_, _) => null).Statements[0]).Type!,
            };
            var before = Nodes(node);
            Assert.Equal(before.Select(n => n.GetType()), Nodes(copy).Select(n => n.GetType()));
            shared.AddRange(before.OfType<Node>().Intersect(Nodes(copy).OfType<Node>(), ReferenceEqualityComparer.Instance).Select(n => $"{kind.Name}: {n!.GetType().Name}"));
        }

        Assert.Equal("", string.Join(", ", shared.Distinct()));
    }

    // a value of the type, with one in each of its places: a leaf where the place takes any expression, statement, type or pattern
    private static object? Made(Type type, int depth)
    {
        Assert.True(depth < 20, $"a `{type.Name}` holds itself");
        if (type == typeof(string))
        {
            return "x";
        }

        if (type.IsValueType)
        {
            return Activator.CreateInstance(type);
        }

        if (type.IsGenericType && type.GetGenericArguments() is [var item] && type.IsAssignableFrom(item.MakeArrayType()))
        {
            var items = Array.CreateInstance(item, 1);
            items.SetValue(Made(item, depth + 1), 0);
            return items;
        }

        var kind = type == typeof(Expression) ? typeof(NameExpression) : type == typeof(Statement) ? typeof(ContinueStatement) : type == typeof(TypeSyntax) ? typeof(VoidType)
            : type == typeof(Pattern) ? typeof(ElsePattern) : type == typeof(StringSegment) ? typeof(HoleSegment) : type;
        if (kind.Namespace != typeof(Node).Namespace || kind.IsAbstract)
        {
            return null;
        }

        var made = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(kind);
        foreach (var place in kind.GetProperties().Where(p => p.CanWrite))
        {
            place.SetValue(made, Made(place.PropertyType, depth + 1));
        }

        return made;
    }

    /// <summary>Every syntax record under the declaration, in a fixed order: the nodes, and the arms, arguments, parameters and holes that hold them.</summary>
    private static List<object> Nodes(object root)
    {
        var found = new List<object>();
        Visit(root, found);
        return found;
    }

    private static void Visit(object? value, List<object> found)
    {
        switch (value)
        {
            case null or string or Token or IntegerLiteralValue or RealLiteralValue or UnitLiteralValue or TextSegment:
                return; // values, which no model keys
            case IEnumerable items:
                foreach (var item in items)
                {
                    Visit(item, found);
                }

                return;
        }

        var type = value.GetType();
        if ((type.Namespace != typeof(Node).Namespace && value is not Node) || type.IsEnum || type.IsPrimitive)
        {
            return;
        }

        found.Add(value);
        foreach (var property in type.GetProperties().Where(p => p.GetIndexParameters().Length == 0 && p.Name != "EqualityContract"))
        {
            Visit(property.GetValue(value), found);
        }
    }
}
