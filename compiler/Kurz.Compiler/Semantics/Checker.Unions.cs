using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary>
/// D22 to D24: a named union, <c>union Pet(Cat, Dog, Bird) { ... }</c>, one type by its name, whose value is a value of one of the types
/// it lists, as C# 15's union declaration (section 4, the owner, 2026-12-03, issue 720). Its type is the <see cref="UnionType"/> of its
/// cases with its symbol, which <see cref="Types"/> keeps apart from every other type: a value of a case goes in, the union goes only where
/// it or a union that lists it is required, and it is one value, never an outcome list (D23). A method of its body is checked and emitted
/// as a data type's (D16): a function of the file named <c>Union.Method</c> whose first parameter is the union's value, <c>this</c>, which
/// it reads, by a <c>match</c>, and never changes (D24).
/// </summary>
public sealed partial class Checker
{
    // D22: the named unions of the file by name, and every declaration in source order, one whose name was declared already among them
    private readonly Dictionary<string, UnionSymbol> unions = new(StringComparer.Ordinal);
    private readonly List<UnionSymbol> unionDeclared = [];

    // D24: each method of a union's body the checker reads: the function it is checked as, and the method as written
    private readonly List<(FunctionSymbol Real, FunctionDeclaration Written)> unionMethods = [];

    /// <summary>D24: the named union whose method is being checked, inside its lambdas too; null anywhere else.</summary>
    private UnionSymbol? CurrentUnion() => checking?.UnionOwner;

    /// <summary>D24: whether the body of the union declares a method of the name, one the checker refused among them.</summary>
    private static bool UnionDeclares(UnionSymbol symbol, string name) => (symbol.Declaration.Members ?? []).OfType<FunctionDeclaration>().Any(m => m.Name == name);

    /// <summary>E1, D24: whether the body of the union declares a field of the name, which its declaration reported as <c>syntax</c>.</summary>
    private static bool UnionDeclaresField(UnionSymbol symbol, string name) => (symbol.Declaration.Members ?? []).OfType<FieldDeclaration>().Any(f => f.Name == name);

    /// <summary>
    /// D22: the name of a named union, declared with every type's name before any type is resolved (F6); a union with type parameters is
    /// <c>not supported</c>, and a use of its name carries no error of its own (E1), and one whose name was declared already has its cases
    /// checked all the same, but for one with type parameters, whose cases are read nowhere.
    /// </summary>
    private void DeclareUnion(TypeDeclaration d, bool clash)
    {
        if ((d.Modifiers & Modifiers.Extern) != 0)
        {
            Report(ErrorIds.Syntax, d.Line, "`extern \"C\"` before a `union` is text no rule gives a meaning (D22, E4)");
        }

        var symbol = new UnionSymbol(d.Name, d);
        model.RecordUnion(d, symbol);
        if (d.TypeParameters.Count > 0)
        {
            if (!clash)
            {
                NotSupported(d.TypeParameters[0].Line, "a named union with type parameters, whose reading follows T17's (D22)");
                unsupportedTypes.Add(d.Name);
            }

            symbol.Refused = true;
            return;
        }

        unionDeclared.Add(symbol);
        if (clash)
        {
            symbol.Refused = true; // its cases are checked all the same; no type names it
            return;
        }

        unions[d.Name] = symbol;
    }

    /// <summary>
    /// D22: the cases of every named union, in the order written, once every type is declared and before any type that names a union is
    /// resolved: each a type (an unknown name is <c>unknown-name</c>, V10), none listed twice (<c>union-case-twice</c>), two or more of them
    /// (<c>union-one-case</c>), and no union that lists itself, directly or through other named unions (<c>union-cycle</c>). A union with
    /// such a defect, or one that lists such a union, is refused: its name is the error type (E1).
    /// </summary>
    private void ResolveUnions()
    {
        foreach (var symbol in unionDeclared)
        {
            var cases = new List<KurzType>();
            var defect = false;
            foreach (var written in symbol.Declaration.Cases!)
            {
                var type = Resolve(written);
                if (Types.IsError(type))
                {
                    defect = true; // its own error is reported (E1)
                }
                else if (UnreadCase(type) is { } construct)
                {
                    NotSupported(written.Line, construct);
                    defect = true;
                }
                else if (cases.Any(c => Types.Same(c, type)))
                {
                    Report(ErrorIds.UnionCaseTwice, written.Line, $"`{type}` is a case of `{symbol.Name}` already: a union lists each type once (D22)");
                    defect = true;
                }
                else
                {
                    cases.Add(type);
                }
            }

            // a declaration lists one case or more: the parser reads `union Pet()` as no union, a function whose type is named `union` (L18)
            if (!defect && cases.Count == 1)
            {
                Report(ErrorIds.UnionOneCase, symbol.Line, $"`{symbol.Name}` lists one case, `{cases[0]}`, and a union lists two or more: `{cases[0]}` stands for itself (D22)");
                defect = true;
            }

            symbol.Refused |= defect;
            symbol.Cases.AddRange(cases);
        }

        RefuseUnionCycles();
    }

    /// <summary>D22: the part of a case of a named union that the checker does not read, or null where it reads it.</summary>
    private static string? UnreadCase(KurzType type) => type switch
    {
        VoidType => "`void` as a case of a named union (D22, O10)",
        WeakRefType => $"a nullable case of a union, `{type}` (N1, D9)",
        UnionType { Named: null } when Types.NonNull(type) is not null => $"a nullable case of a union, `{type}` (N1, D9)",
        UnionType { Named: null } => $"a union written with `|`, `{type}`, as a case of a named union (D22, D9)",
        _ => null,
    };

    /// <summary>
    /// D22: a named union that lists itself, directly or through other named unions, is <c>union-cycle</c>, once per cycle, at the union of
    /// the cycle declared last, as <c>base-cycle</c> is read (D6); a union reached through a data type's field is no such case, since the
    /// data value holds it in a block of its own. Every union of a cycle and every union that lists one is refused, its cases emptied.
    /// </summary>
    private void RefuseUnionCycles()
    {
        var reported = new HashSet<UnionSymbol>();
        foreach (var symbol in Enumerable.Reverse(unionDeclared).Where(s => !reported.Contains(s)))
        {
            if (PathBack(symbol, symbol, []) is not { } path)
            {
                continue;
            }

            Report(ErrorIds.UnionCycle, symbol.Line, path.Count == 0
                ? $"`{symbol.Name}` lists itself as a case, and a value of it would hold itself in place (D22)"
                : $"`{symbol.Name}` lists itself as a case through {string.Join(" and ", path.Select(p => $"`{p.Name}`"))}, and a value of it would hold itself in place (D22)");
            reported.Add(symbol);
            reported.UnionWith(path);
        }

        foreach (var symbol in reported)
        {
            symbol.Refused = true;
        }

        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var symbol in unionDeclared.Where(s => !s.Refused && s.Cases.Any(c => c is UnionType { Named.Refused: true })))
            {
                symbol.Refused = true; // the union it lists has the error (E1)
                changed = true;
            }
        }

        foreach (var symbol in unionDeclared.Where(s => s.Refused))
        {
            symbol.Cases.Clear();
        }
    }

    /// <summary>D22: the named unions on a way from <paramref name="from"/> back to <paramref name="target"/> through cases alone, without either; null where there is none.</summary>
    private static List<UnionSymbol>? PathBack(UnionSymbol from, UnionSymbol target, HashSet<UnionSymbol> visited)
    {
        foreach (var next in from.Cases.OfType<UnionType>().Select(c => c.Named).OfType<UnionSymbol>())
        {
            if (ReferenceEquals(next, target))
            {
                return [];
            }

            if (visited.Add(next) && PathBack(next, target, visited) is { } rest)
            {
                return [next, .. rest];
            }
        }

        return null;
    }

    /// <summary>
    /// D24: the bodies of the file's named unions, declared as a data type's are (D16): a method a function of the file whose first
    /// parameter is the union's value, <c>this</c>; a field is <c>syntax</c>, since the union holds one value of its cases and no field
    /// (assumed, section 4); a part the checker does not read is <c>not supported</c>.
    /// </summary>
    private void DeclareUnionBodies()
    {
        foreach (var symbol in unionDeclared.Where(s => s.Declaration.Members is not null && unions.TryGetValue(s.Name, out var named) && ReferenceEquals(named, s)))
        {
            foreach (var member in symbol.Declaration.Members!)
            {
                switch (member)
                {
                    case FieldDeclaration f:
                        Report(ErrorIds.Syntax, f.Line, $"a named union holds one value of its cases and no field, so `{f.Name}` is no member of its body: a method reads the value with `match this` (D24)");
                        break;
                    case FunctionDeclaration f when UnreadUnionMethod(f) is { } construct:
                        NotSupported(f.Line, construct);
                        break;
                    case FunctionDeclaration f:
                        DeclareUnionMethod(symbol, f);
                        break;
                    case ConstructorDeclaration c:
                        NotSupported(c.Line, "a constructor in the body of a named union, whose value is a value of a case (D24, K14)");
                        break;
                    default:
                        NotSupported(member.Line, "a member of the body of a named union other than a method (D24)");
                        break;
                }
            }
        }
    }

    /// <summary>The part of a method of a named union's body that the checker does not read, or null where it reads all of it.</summary>
    private static string? UnreadUnionMethod(FunctionDeclaration f) => f switch
    {
        { Property: true } => "a property of a named union (D24, K7)",
        { Name: "Equals" or "GetHashCode" or "Text" } => $"a method named `{f.Name}` of a named union, whose value compares and reads as its case's (D24, D9, A4)",
        _ when (f.Modifiers & Modifiers.Static) != 0 => "a `static` method of a named union (D24, K19)",
        _ when (f.Modifiers & ~Modifiers.Pub) == Modifiers.Mut => "the modifier `mut` of a method of a named union, whose methods read its value and never change it (D24)",
        _ when (f.Modifiers & ~Modifiers.Pub) != 0 => $"{ModifierWords(f.Modifiers & ~Modifiers.Pub)} of a method of a named union, which takes no word but `pub` (D24)",
        _ when f.TypeParameters.Count > 0 => "a method with type parameters of its own (section 4, T19)",
        _ => null,
    };

    /// <summary>Each modifier of the set by the word the source writes, <c>the modifier `mut`</c> or <c>the modifiers `virtual` and `override`</c>.</summary>
    private static string ModifierWords(Modifiers set)
    {
        var words = Enum.GetValues<Modifiers>().Where(m => m != Modifiers.None && (set & m) == m).Select(m => $"`{m.ToString().ToLowerInvariant()}`").ToList();
        return words.Count == 1 ? $"the modifier {words[0]}" : $"the modifiers {string.Join(" and ", words)}";
    }

    /// <summary>
    /// D24: a method of a named union's body, declared as a function of the file named <c>Union.Method</c>, which no name a program writes
    /// can call, with the union's value first, <c>this</c>, which it reads alone.
    /// </summary>
    private void DeclareUnionMethod(UnionSymbol symbol, FunctionDeclaration f)
    {
        if (f.ExpressionBody is null && f.BlockBody is null)
        {
            Report(ErrorIds.Syntax, f.Line, "a method of a named union has a body, as one of a class body has (K7, F2)");
            return;
        }

        var self = new Parameter(f.Line, false, new NamedType(f.Line, symbol.Name, []), "this", null);
        var real = f with
        {
            Modifiers = Modifiers.None,
            Name = $"{symbol.Name}.{f.Name}",
            Parameters = [self, .. f.Parameters],
            ExpressionBody = f.ExpressionBody is null ? null : SyntaxCopy.Copy(f.ExpressionBody, (e, _) => OnUnionThis(symbol, e)),
            BlockBody = f.BlockBody is null ? null : SyntaxCopy.Copy(f.BlockBody, (e, _) => OnUnionThis(symbol, e)),
            Contracts = f.Contracts?.Select(c => c with { Check = c.Check with { Condition = SyntaxCopy.Copy(c.Check.Condition, (e, _) => OnUnionThis(symbol, e)) } }).ToList(),
        };

        DeclareFunction(real);
        var function = model.FunctionOf(real);
        function.UnionOwner = symbol;
        unionMethods.Add((function, f));
    }

    /// <summary>D24: in a method's copy of its body, <c>this</c>, and a method of the union named alone, called on the parameter <c>this</c> (K7).</summary>
    private static Expression? OnUnionThis(UnionSymbol symbol, Expression e) => e switch
    {
        ThisExpression t => new NameExpression(t.Line, "this"),
        NameExpression n when UnionDeclares(symbol, n.Name) => new MemberAccess(n.Line, new NameExpression(n.Line, "this"), n.Name, false),
        _ => null,
    };

    /// <summary>D24: once the signatures are resolved and a duplicate is taken out (F12), each method a call can pick, as a data type's (D16).</summary>
    private void MakeUnionMethodViews()
    {
        foreach (var (real, written) in unionMethods.Where(pair => functions.TryGetValue(pair.Real.Name, out var list) && list.Contains(pair.Real)))
        {
            var symbol = real.UnionOwner!;
            var view = new FunctionSymbol(written.Name, written) { UnionOwner = symbol, Real = real, ReturnType = real.ReturnType };
            view.Parameters.AddRange(real.Parameters.Skip(1));
            if (!symbol.Methods.TryGetValue(written.Name, out var methods))
            {
                methods = [];
                symbol.Methods[written.Name] = methods;
            }

            methods.Add(view);
        }
    }

    /// <summary>
    /// D24, F13: a call of a method of a named union on a value of it, the one of its name whose parameters fit; a method without
    /// <c>pub</c> is visible inside its union alone (F9). A member its body does not declare is no member of the union: a member common to
    /// every case is reached through a <c>match</c> (the owner, 2026-12-03, issue 720, comment 7374070073, Q2, "match on this").
    /// </summary>
    private Typed CallUnionMethod(UnionSymbol symbol, MemberAccess m, CallExpression c, KurzType? expected)
    {
        if (!symbol.Methods.TryGetValue(m.Member, out var methods))
        {
            CheckArgumentsLoosely(c);
            return Typed.Error; // the body declares it and no method of it is read: its declaration reported the error (E1), as for the access without a call
        }

        var seen = methods.Where(f => (f.Declaration!.Modifiers & Modifiers.Pub) != 0 || ReferenceEquals(CurrentUnion(), symbol)).ToList();
        if (seen.Count == 0)
        {
            Report(ErrorIds.NotVisible, m.Line, $"`{m.Member}` of `{symbol.Name}` is private to its union: a method is visible outside it with `pub` (F9, D24)");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        return ResolveCall(seen, c, expected, out _, CallKind.DataMethod);
    }
}
