using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary>
/// D16: the body of a <c>data</c> type, in the form of a class body (K7): its methods, <c>mut</c> ones among them (M5, M6), and a
/// <c>Text()</c> that gives a value its text in place of A3's (A5). A method is checked and emitted as a function of the file whose
/// first parameter is the value it was called on, <c>this</c>, <c>mut</c> in a <c>mut</c> method, as Rust's <c>self</c> and
/// <c>&amp;mut self</c>: in its copy of the body a field named alone reads <c>this</c>'s field, an assignment of a field's name assigns
/// it, and a method named alone is called on <c>this</c>. A call picks the method by the symbol whose parameters are the written ones
/// (<see cref="FunctionSymbol.Real"/>), so that its arguments are matched as a class method's are (F13).
/// </summary>
public sealed partial class Checker
{
    // D16: the data types of the file that write a body, in the order of their declaration, each declared once every base is known
    private readonly List<DataSymbol> dataBodies = [];

    // D16: each method of a data body the checker reads: the function it is checked as, and the method as written
    private readonly List<(FunctionSymbol Real, FunctionDeclaration Written)> dataMethods = [];

    // M7, D16: the calls of a `mut` method of a data type, whose receiver changes while the arguments the call holds are in use
    private readonly HashSet<CallExpression> dataReceivers = new(ReferenceEqualityComparer.Instance);

    // E1, D16: the methods of a data body that their declaration reported as an error, a method without a body, so that a use of one
    // carries no further diagnostic
    private readonly HashSet<(DataSymbol Type, string Name)> dataMethodErrors = [];

    /// <summary>D16: the data type whose method is being checked, inside its lambdas and the functions its blocks declare (F20) too; null anywhere else.</summary>
    private DataSymbol? CurrentData() => checking?.DataOwner ?? checking?.AroundData;

    /// <summary>
    /// D16, F9: a field of a data type read or assigned where the checker stands: one of the primary constructor wherever the type is,
    /// one of the body without <c>pub</c> inside the type whose body declares it alone, its methods and the initializers of its fields,
    /// as a class's (K1), so that a type derived from it does not see it (F9); else <c>not-visible</c>, reported, and false.
    /// </summary>
    private bool DataFieldVisible(FieldSymbol field, DataSymbol owner, int line)
    {
        if (field.IsPub || ReferenceEquals(CurrentData(), owner.Declaring(field)))
        {
            return true;
        }

        Report(ErrorIds.NotVisible, line, $"`{field.Name}` of `{owner.Name}` is private to its type: a field of the body is visible outside it with `pub` (F9, D16)");
        return false;
    }

    /// <summary>D16: the names a data type's body declares, a member the checker refused among them.</summary>
    private static IEnumerable<string> BodyNames(DataSymbol symbol) => (symbol.Declaration.Members ?? []).Select(m => m switch
    {
        FunctionDeclaration f => f.Name,
        FieldDeclaration f => f.Name,
        _ => string.Empty,
    }).Where(name => name.Length > 0);

    /// <summary>
    /// D16, F9: whether the body of <paramref name="b"/> or of a base of it declares a <c>pub</c> method of the name, which a derived type
    /// sees; a private one it does not see, so that a member of a derived type's body may take its name, as a class's may (K7).
    /// </summary>
    private static bool SeenBaseMethod(DataSymbol b, string name) =>
        b.Chain.Any(s => (s.Declaration.Members ?? []).OfType<FunctionDeclaration>().Any(m => m.Name == name && (m.Modifiers & Modifiers.Pub) != 0));

    /// <summary> D16, F9: whether a field of the chain of <paramref name="symbol"/> is a private one of a base's body, which only that base
    /// sees, so that a method of the type's body may take its name, as C# lets a method of a derived class take the name of a base's private
    /// field (§4); a field of that name stays <c>redeclared</c> (V9).
    /// </summary>
    private static bool BasePrivateField(DataSymbol symbol, FieldSymbol field) =>
        field.Body is not null && !field.IsPub && !ReferenceEquals(symbol.Declaring(field), symbol);

    /// <summary>
    /// D16, F9: whether a member of the name on a value of the type is the method a type of its chain declares in the name of a base's
    /// private field (<see cref="BasePrivateField"/>): outside the body of the base that declares the field, which alone sees it, the name
    /// is the method of a type derived from that base; inside that body it is the field.
    /// </summary>
    private bool MethodOverPrivateField(DataSymbol symbol, string name) =>
        symbol.Field(name) is { } field && BasePrivateField(symbol, field) && symbol.Declaring(field) is var owner && !ReferenceEquals(CurrentData(), owner)
        && symbol.Chain.TakeWhile(s => !ReferenceEquals(s, owner)).Any(s => (s.Declaration.Members ?? []).OfType<FunctionDeclaration>().Any(m => m.Name == name));

    /// <summary>
    /// D16, K7: the methods of a name a call on a value of the data type picks from (F13): its own, and those of each base up the chain
    /// that no method nearer the type has the parameter types of, so that an override stands for what it overrides; null where none has one.
    /// </summary>
    private static List<FunctionSymbol>? DataMethodsOf(DataSymbol symbol, string name) => NearestMethods(symbol.Chain.Select(s => s.Methods), name);

    /// <summary>
    /// D25: the attributes before the fields of a type's primary constructor.
    /// </summary>
    private void ResolveAttributes(DataSymbol symbol)
    {
        foreach (var p in symbol.Declaration.PrimaryConstructor ?? [])
        {
            ResolveAttributes(p.Attributes, symbol.Field(p.Name)?.Attributes, $"the field `{p.Name}`", symbol.Declaration);
        }
    }

    /// <summary>D25: the attributes before the cases of the file's named unions, once the base of every <c>data</c> type is known.</summary>
    private void ResolveCaseAttributes()
    {
        foreach (var symbol in unionDeclared)
        {
            for (var i = 0; i < symbol.Declaration.Cases!.Count; i++)
            {
                symbol.CaseAttributes.Add([]);
                if (symbol.Declaration.CaseAttributes is { } written)
                {
                    ResolveAttributes(written[i], symbol.CaseAttributes[i], symbol.Refused ? "a case" : $"the case `{symbol.Cases[i].Text}`", symbol.Declaration);
                }
            }
        }

        foreach (var (names, marks, declaration) in Enumerations())
        {
            model.RecordEnumeration(declaration);
            marks.AddRange(names.Select(_ => new List<AttributeMark>()));
            foreach (var value in declaration.Values)
            {
                var at = names.IndexOf(value.Name); // the first of two values of one name has the attributes of both, which its declaration reported (D20)
                ResolveAttributes(value.Attributes, at < 0 ? null : marks[at], $"the value `{value.Name}`", declaration);
            }
        }
    }

    private readonly List<EnumSymbol> enumsDeclared = [];

    private readonly List<FlagsSymbol> flagsDeclared = [];

    /// <summary>
    /// D25: the names of each <c>enum</c> and each flags type the file declares, with the attributes before each and the declaration. Those of a type that
    /// every file sees the checker of <c>std/</c> read, whose symbol this file shares.
    /// </summary>
    private IEnumerable<(List<string> Names, List<List<AttributeMark>> Marks, TypeDeclaration Declaration)> Enumerations() =>
        enumsDeclared.Select(e => (e.Values, e.Attributes, e.Declaration)).Concat(flagsDeclared.Select(f => (f.Names, f.Attributes, f.Declaration)));

    /// <summary>
    /// D25: the attributes before a field or a union's case, which <paramref name="of"/> names, into <paramref name="marks"/>, null of a field that is no
    /// field of its type. <c>[Key]</c> names the <c>data</c> type <c>KeyAttribute</c>, which derives from <c>Attribute</c> of <c>std/</c>, as C#
    /// reads the name. Its value is the construction its parentheses write, checked with the defaults of the fields (<see cref="CheckAttributeValue"/>).
    /// </summary>
    private void ResolveAttributes(IReadOnlyList<AttributeSyntax> written, List<AttributeMark>? marks, string of, TypeDeclaration declaring)
    {
        foreach (var a in written)
        {
            var name = a.Name + AttributeBase;
            if (!dataTypes.ContainsKey(name) && !classes.ContainsKey(name))
            {
                // C# reads the type's whole name in the brackets too, so the text gives the name they take
                var whole = a.Name.Length > AttributeBase.Length && a.Name.EndsWith(AttributeBase, StringComparison.Ordinal) && dataTypes.ContainsKey(a.Name);
                Report(ErrorIds.UnknownName, a.Line, $"no attribute `[{a.Name}]` is visible here: " + (whole
                    ? $"the brackets take the type's name without its end, `[{a.Name[..^AttributeBase.Length]}]` (D25, V10)"
                    : $"it names a type `data {name} : {AttributeBase}` (D25, V10)"));
                continue;
            }

            var type = Resolve(new NamedType(a.Line, name, []));
            if (Types.IsError(type) || AttributeOf(type, a.Line) is not { } attribute || marks is null)
            {
                continue;
            }

            if (marks.Any(x => ReferenceEquals(x.Type, attribute)))
            {
                Report(ErrorIds.Redeclared, a.Line, $"{of} has the attribute `[{a.Name}]` already (D25, V9)");
                continue;
            }

            var named = new NameExpression(a.Line, name);
            marks.Add(new AttributeMark(a.Line, a.Name, attribute,
                a.Arguments is null && !attribute.HasFields ? named : new CallExpression(a.Line, named, [], a.Arguments ?? []), declaring)); // D8: a type without fields has its bare name as its value
        }
    }

    /// <summary>D25: the type of <c>std/</c> every attribute derives from, and the end of the name of each.</summary>
    private const string AttributeBase = "Attribute";

    /// <summary>D25: the type as one of an attribute, a <c>data</c> type that is <c>Attribute</c> or derives from it; <c>type-mismatch</c> and null for any other.</summary>
    private DataSymbol? AttributeOf(KurzType type, int line)
    {
        if (type is DataType { Symbol: var symbol } && dataTypes.TryGetValue(AttributeBase, out var root) && symbol.Chain.Contains(root))
        {
            return symbol;
        }

        Report(ErrorIds.TypeMismatch, line, $"`{type.Text}` is no attribute: one is a `data` type that derives from `{AttributeBase}` (D25, D6)");
        return null;
    }

    /// <summary>
    /// D16: the bodies of the file's data types, declared once every data type is resolved, so that a base is known, and each after its
    /// base's, so that a type derived from one whose chain declares fields in a body takes them (<see cref="TakeBaseBodyFields"/>). A body
    /// the checker does not read in full is <c>not supported</c> at the part it does not read, and the rest of the body is still declared.
    /// </summary>
    private void DeclareDataBodies()
    {
        foreach (var symbol in dataDeclared.OrderBy(s => s.Chain.Count()))
        {
            ResolveAttributes(symbol);
            if (symbol.Base is { } b)
            {
                TakeBaseBodyFields(symbol, b);
                if (!dataDeclared.Any(s => ReferenceEquals(s, b)) && b.Chain.FirstOrDefault(HasStatic) is { } fixedToType)
                {
                    NotSupported(symbol.Declaration.Line, $"a data type derived from `{fixedToType.Name}`, whose body has `static` methods (D6, D16, K7)"); // H12: a type of `std/`, whose own line says nothing to this file
                }

                // a field of the type's primary constructor named like a `pub` method of a base's body is `redeclared`, as a field of its
                // body is; a private one it does not see (V9, F9, D16)
                foreach (var p in (symbol.Declaration.PrimaryConstructor ?? []).Where(p => SeenBaseMethod(b, p.Name)))
                {
                    Report(ErrorIds.Redeclared, p.Line, $"`{p.Name}` is a method of a base of `{symbol.Name}` already (V9, D16)");
                }
            }

            if (!dataBodies.Contains(symbol))
            {
                continue;
            }

            var members = symbol.Declaration.Members!;
            if (symbol is { IsGeneric: true, Base: not null })
            {
                NotSupported(members[0].Line, "the body of a generic data type with a base (D6, D16, T19)");
                continue;
            }

            // D16: the fields first, so that a method named like a field below it is `redeclared` as one named like a field above it (V9)
            foreach (var field in members.OfType<FieldDeclaration>())
            {
                DeclareDataField(symbol, field);
            }

            foreach (var member in members.Where(m => m is not FieldDeclaration))
            {
                if (member is FunctionDeclaration { Modifiers: var marks } related && (marks & Modifiers.Static) != 0 && (symbol.Base is not null || dataDeclared.Any(s => ReferenceEquals(s.Base, symbol))))
                {
                    NotSupported(member.Line, $"a `static` method of `{symbol.Name}`, a data type with a base or with types derived from it (D6, D16, K7)"); // as a class's (RefuseChainMembers)
                    dataMethodErrors.Add((symbol, related.Name));
                }
                else if (member is FunctionDeclaration f && UnreadDataMethod(symbol, f) is not { } construct)
                {
                    DeclareDataMethod(symbol, f);
                }
                else
                {
                    NotSupported(member.Line, member is FunctionDeclaration refused ? UnreadDataMethod(symbol, refused)! : member switch
                    {
                        ConstructorDeclaration => "a constructor in the body of a data type (D16, K14)",
                        _ => "a member of the body of a data type other than a method or a field (D16)",
                    });
                    if (member is FunctionDeclaration s && (s.Modifiers & Modifiers.Static) != 0)
                    {
                        dataMethodErrors.Add((symbol, s.Name)); // a call by the type's name adds nothing to it, as a class's
                    }
                }
            }
        }
    }

    /// <summary> D6, D16: the fields of a type derived from a base whose chain declares fields in its body: the base's fields as the
    /// base holds them, its fields of the body among them, then the type's own, so that a block of the type starts as a block of its
    /// base does and each type's fields of the primary constructor and of the body stand together, the base's first (§4). The
    /// resolution copied the base's fields before any body was declared; a field of the type's primary constructor named like a field
    /// of a base's body is <c>redeclared</c> (V9), and one named like a <c>pub</c> method of a base's body is refused where the bodies
    /// are declared (<see cref="DeclareDataBodies"/>).
    /// </summary>
    private void TakeBaseBodyFields(DataSymbol symbol, DataSymbol b)
    {
        var copied = b.ConstructorFields.Count;
        if (b.Fields.Count == copied || symbol.Fields.Count < copied)
        {
            return;
        }

        var own = symbol.Fields.Skip(copied).ToList();
        symbol.Fields.Clear();
        symbol.Fields.AddRange(b.Fields);
        foreach (var field in own)
        {
            if (b.Field(field.Name) is { Body: not null } taken)
            {
                Report(ErrorIds.Redeclared, field.Line, $"the field `{field.Name}` is declared already, in the body of `{b.Declaring(taken).Name}` (V9, D16)");
            }

            symbol.Fields.Add(field);
        }
    }

    /// <summary>The part of a field of a data body that the checker does not read, or null where it reads all of it.</summary>
    private static string? UnreadDataField(DataSymbol symbol, FieldDeclaration f) => f switch
    {
        _ when symbol.IsGeneric => "a field in the body of a generic data type (D16, T19)",
        _ when symbol.Declaration.PrimaryConstructor is null => "a field in the body of a data type without a primary constructor (D8, D16)",
        _ when (f.Modifiers & Modifiers.Static) != 0 => "a `static` field of a data type (D16, K18)",
        _ when (f.Modifiers & ~(Modifiers.Pub | Modifiers.Mut)) != 0 => $"the modifier `{(f.Modifiers & ~(Modifiers.Pub | Modifiers.Mut)).ToString().ToLowerInvariant()}` of a field of a data type (D16, F9)",
        { Type: null } => "a field of a data body without a written type (D16, V2)",
        _ => null,
    };

    /// <summary> D16: a field declared in a data body, after the fields of the primary constructor in the order of the declarations, given
    /// by its initializer alone, which no construction and no <c>with</c> gives (§4): one without <c>=</c> is <c>field-unassigned</c>, as a
    /// field of a class body that no constructor assigns is (K7, K14), and one named like a field above it is <c>redeclared</c> (V9). Its
    /// initializer is checked as a function of the file, named <c>Type.Field</c>, which no name a program writes can call, whose one
    /// parameter is the value being made, <c>this</c>: in its copy of the initializer a field of the primary constructor or of the body
    /// above it, named alone, reads <c>this</c>'s field, as a default of a class reads its primary fields and the fields above it (K7); a
    /// field below it, a method of the type and <c>this</c> are no names there (V10, as K7).
    /// </summary>
    private void DeclareDataField(DataSymbol symbol, FieldDeclaration f)
    {
        if (UnreadDataField(symbol, f) is { } construct)
        {
            NotSupported(f.Line, construct);
            return;
        }

        var type = Resolve(f.Type!);
        if (Types.IsVoid(type))
        {
            Report(ErrorIds.Syntax, f.Line, "`void` is no type of a field (F4)");
            type = Types.Error;
        }

        if (symbol.Field(f.Name) is not null)
        {
            Report(ErrorIds.Redeclared, f.Line, FieldTwice(f.Name, symbol.Name, symbol.Base?.Field(f.Name) is not null));
            return;
        }

        if (symbol.Base is { } b && SeenBaseMethod(b, f.Name))
        {
            Report(ErrorIds.Redeclared, f.Line, $"`{f.Name}` is a method of a base of `{symbol.Name}` already (V9, D16)");
            return;
        }

        // the fields of every primary constructor of the chain, which a construction gives, and those of the type's own body above it: the
        // initializers of a derived type's body run before its base's, in a class's order (§4)
        var above = symbol.Fields.Where(field => field.Body is null || ReferenceEquals(symbol.Declaring(field), symbol)).Select(field => field.Name).ToHashSet();
        var field = new FieldSymbol(f.Name, type, f.Value is not null, (f.Modifiers & Modifiers.Mut) != 0, f.Line, f);
        symbol.Fields.Add(field);
        if (f.Value is null)
        {
            Report(ErrorIds.FieldUnassigned, f.Line, $"the field `{f.Name}` takes no value: it has no `=`, and no construction of `{symbol.Name}` gives a field of its body (D16)");
            return;
        }

        var self = new Parameter(f.Line, false, new NamedType(f.Line, symbol.Name, []), "this", null);
        // `Total = value` of such a field, in a lambda's block, assigns the field of `this`, as in a lambda of a method (K7, F11); a `static`
        // method of the type is a name there, as in the default of a class's field (K7)
        var value = SyntaxCopy.Copy(
            f.Value,
            (e, _) => e is not NameExpression n ? null
                : above.Contains(n.Name) ? new MemberAccess(n.Line, new NameExpression(n.Line, "this"), n.Name, false) { ByName = n }
                : DeclaresStatic(symbol, n.Name) ? OfType(symbol, n) : null,
            (s, copy) => s is AssignOrDeclare a && above.Contains(a.Name) ? new Assignment(a.Line, new MemberAccess(a.Line, new NameExpression(a.Line, "this"), a.Name, false), copy(a.Value)) { Span = a.Span } : null);
        var real = new FunctionDeclaration(f.Line, Modifiers.None, f.Type!, $"{symbol.Name}.{f.Name}", [], [self], value, null);
        DeclareFunction(real);
        var function = model.FunctionOf(real);
        function.DataOwner = symbol;
        function.DataField = field;
        symbol.Initializers[f.Name] = function;
    }

    /// <summary>The part of a method of a data body that the checker does not read, or null where it reads all of it.</summary>
    private static string? UnreadDataMethod(DataSymbol symbol, FunctionDeclaration f) => f switch
    {
        { Property: true } => "a property of a data type, which section 14 leaves open (D16, K7)",
        { Name: "Equals" or "GetHashCode" } => $"a method named `{f.Name}` of a data type, which section 14 leaves open (D16, K5)",
        _ when (f.Modifiers & ~(Modifiers.Pub | Modifiers.Mut | Modifiers.Virtual | Modifiers.Override | Modifiers.Static | Modifiers.Promise)) != 0 => $"the modifier `{(f.Modifiers & ~(Modifiers.Pub | Modifiers.Mut | Modifiers.Virtual | Modifiers.Override | Modifiers.Static | Modifiers.Promise)).ToString().ToLowerInvariant()}` of a method of a data type (D16, F9)",
        _ when (f.Modifiers & Modifiers.Static) != 0 && (f.Modifiers & (Modifiers.Virtual | Modifiers.Override)) != 0 => $"`{((f.Modifiers & Modifiers.Virtual) != 0 ? "virtual" : "override")}` on a `static` method, which has no value to dispatch on (D16, K7)",
        _ when (f.Modifiers & Modifiers.Static) != 0 && symbol.IsGeneric && f.TypeParameters.Count > 0 => "a `static` method with type parameters of its own, of a generic data type (D16, K7, T19)",
        { Name: "Text" } when (f.Modifiers & (Modifiers.Mut | Modifiers.Static)) == Modifiers.Mut => "a `mut` method named `Text` of a data type (D16, A5)",
        _ => UnreadTypeParameters(f),
    };

    /// <summary> D16: a method of a data body, declared as a function of the file named <c>Type.Method</c>, which no name a program writes
    /// can call, with the value first; a method named like a field is <c>redeclared</c> (V9, as C# refuses a member named like another),
    /// but for a private field of a base's body, which the type does not see (<see cref="BasePrivateField"/>). A method of a generic type
    /// is a generic function (T19): its type parameters have the names and the limits of the type's, which a body names, and its value is
    /// of the type with them, so that the body is checked once on its text and each list of type arguments has a copy of the code, as Rust
    /// reads <c>impl&lt;T&gt; Pair&lt;T&gt;</c> (section 4).
    /// </summary>
    private void DeclareDataMethod(DataSymbol symbol, FunctionDeclaration f)
    {
        if (symbol.Field(f.Name) is { } field && !BasePrivateField(symbol, field))
        {
            Report(ErrorIds.Redeclared, f.Line, $"`{f.Name}` is a field of `{symbol.Name}` already (V9, D16)");
            return;
        }

        if (f.ExpressionBody is null && f.BlockBody is null)
        {
            Report(ErrorIds.Syntax, f.Line, "a method of a data type has a body, as one of a class body has (K7, F2)");
            dataMethodErrors.Add((symbol, f.Name));
            return;
        }

        foreach (var p in f.TypeParameters.DistinctBy(p => p.Name).Where(p => symbol.TypeParameters.Any(t => t.Name == p.Name))) // the later one of two in the method's own list is `redeclared` there (DeclareTypeParameter)
        {
            Report(ErrorIds.Redeclared, p.Line, $"`{p.Name}` is a type parameter of `{symbol.Name}` already, which its method `{f.Name}` names (V9, T19)");
        }

        var mut = (f.Modifiers & Modifiers.Mut) != 0;
        var fixedToType = (f.Modifiers & Modifiers.Static) != 0;
        if (mut && fixedToType)
        {
            Report(ErrorIds.Syntax, f.Line, "a `static` method takes no `mut` marker: it has no value to change (K7, M5; E4)");
            dataMethodErrors.Add((symbol, f.Name));
            return;
        }

        var self = new Parameter(f.Line, mut, AsItself(symbol, f.Line), "this", null);
        bool OwnParameter(string name) => fixedToType && f.Parameters.Any(p => p.Name == name); // one named as a member is `redeclared` where it stands (V9), and a read or an assignment of it is its own
        Func<Expression, Func<Expression, Expression>, Expression?> named = (e, _) =>
            e is NameExpression n && OwnParameter(n.Name) ? null : NamedAlone(symbol, fixedToType, e);
        Func<Statement, Func<Expression, Expression>, Assignment?> assigned = (s, copy) =>
            s is AssignOrDeclare a && OwnParameter(a.Name) ? null : AssignedAlone(symbol, fixedToType, s, copy);
        var real = f with
        {
            Modifiers = f.Modifiers & Modifiers.Promise, // F19: the promise is held on the function
            Name = $"{symbol.Name}.{f.Name}",
            Parameters = fixedToType ? f.Parameters : [self, .. f.Parameters], // K7: a `static` method takes no value
            ExpressionBody = f.ExpressionBody is null ? null : SyntaxCopy.Copy(f.ExpressionBody, named, assigned),
            BlockBody = f.BlockBody is null ? null : SyntaxCopy.Copy(f.BlockBody, named, assigned),
            Contracts = f.Contracts?.Select(c => c with { Check = c.Check with { Condition = SyntaxCopy.Copy(c.Check.Condition, named) } }).ToList(), // I4: a field named alone, read on `this`
        };

        DeclareFunction(real);
        var function = model.FunctionOf(real);
        function.DataOwner = symbol;
        foreach (var p in function.TypeParameters)
        {
            p.Redeclared |= symbol.TypeParameters.Any(t => t.Name == p.Name);
        }

        function.TypeParameters.AddRange(symbol.TypeParameters.Select(p => p.ForMethod())); // T19: after the method's own; its type's limits are resolved
        dataMethods.Add((function, f));
    }

    /// <summary>
    /// T19, D16: a method as a call on a value of <paramref name="type"/> picks it: of a generic type, its parameters and its result with the
    /// value's type arguments put in, so that the arguments are matched against <c>int</c> and not against <c>T</c>; else the method itself.
    /// </summary>
    private static FunctionSymbol OnValue(FunctionSymbol method, DataType type)
    {
        if (method.Real is not { IsGeneric: true } real || type.TypeArguments.Count == 0)
        {
            return method;
        }

        var map = real.MapOf(type);
        var made = new FunctionSymbol(method.Name, method.Declaration) { DataOwner = method.DataOwner, Real = real, ReturnType = Types.Substitute(method.ReturnType, map), Original = method, Filled = map };
        made.TypeParameters.AddRange(real.Own); // of a `static` method called on no value, which its type's own code calls by its name alone, the type arguments are the value's
        made.Parameters.AddRange(method.Parameters.Select(p => p with { Type = Types.Substitute(p.Type, map) }));
        return made;
    }
    /// <summary>
    /// D16: in a method's copy of its body, <c>this</c> and a member of the type or of a base named alone, read on the parameter
    /// <c>this</c> (K7). In a <c>static</c> method, which has none, a member named alone is read on the type, where one of a value is
    /// <c>static-mismatch</c> (K19), and <c>this</c> stays, which <see cref="CheckThis"/> refuses; a name of <c>static</c> methods alone is
    /// read on the type in every method.
    /// </summary>
    private static Expression? NamedAlone(DataSymbol symbol, bool fixedToType, Expression e)
    {
        if (e is ThisExpression t)
        {
            return fixedToType ? null : new NameExpression(t.Line, "this");
        }

        if (e is not NameExpression n || (symbol.Field(n.Name) is null && !BodyDeclares(symbol, n.Name)))
        {
            return null;
        }

        var ofType = DeclaresStatic(symbol, n.Name);
        if (fixedToType || (ofType && !DeclaresOfValue(symbol, n.Name)))
        {
            return OfType(symbol, n) with { Alone = true };
        }

        return new MemberAccess(n.Line, new NameExpression(n.Line, "this"), n.Name, false) { Alone = ofType, ByName = n };
    }

    /// <summary>D16: in a method's copy of its body, <c>Count = value</c> of a field, which assigns the field of <c>this</c> (K7), or in a <c>static</c> method names it on the type (K19).</summary>
    private static Assignment? AssignedAlone(DataSymbol symbol, bool fixedToType, Statement s, Func<Expression, Expression> copy) => s switch
    {
        AssignOrDeclare a when symbol.Field(a.Name) is not null => new Assignment(a.Line, new MemberAccess(a.Line, new NameExpression(a.Line, fixedToType ? symbol.Name : "this"), a.Name, false), copy(a.Value)) { Span = a.Span },
        _ => null,
    };

    /// <summary>T19: a type as its own code means it, <c>Pair&lt;A, B&gt;</c>, with the type parameters that stand around the code.</summary>
    private static NamedType AsItself(DataSymbol symbol, int line) => new(line, symbol.Name, [.. symbol.TypeParameters.Select(p => (TypeSyntax)new NamedType(line, p.Name, []))]);

    /// <summary>K7: a name alone inside a type, <c>Rate</c>, as the member of the type it is, <c>Money.Rate</c>.</summary>
    private static MemberAccess OfType(DataSymbol symbol, NameExpression n) => new(n.Line, new NameExpression(n.Line, symbol.Name), n.Name, false) { ByName = n };

    /// <summary>D16, K7: whether the body of the type declares a <c>static</c> method of the name.</summary>
    private static bool DeclaresStatic(DataSymbol symbol, string name) =>
        (symbol.Declaration.Members ?? []).OfType<FunctionDeclaration>().Any(f => f.Name == name && (f.Modifiers & Modifiers.Static) != 0);

    /// <summary>D16, K7: whether the body of the type declares a <c>static</c> method.</summary>
    private static bool HasStatic(DataSymbol symbol) =>
        (symbol.Declaration.Members ?? []).OfType<FunctionDeclaration>().Any(f => (f.Modifiers & Modifiers.Static) != 0);

    /// <summary>D16: whether the body of the type declares a method of a value of the name.</summary>
    private static bool DeclaresOfValue(DataSymbol symbol, string name) =>
        (symbol.Declaration.Members ?? []).OfType<FunctionDeclaration>().Any(f => f.Name == name && (f.Modifiers & Modifiers.Static) == 0);

    /// <summary>K7, K19: whether the code being checked stands in a <c>static</c> method of a data type, or in a function a block of any of its methods declares (F20), which take no value as <c>this</c>.</summary>
    private bool InStaticData() => CurrentData() is not null && !TakesThis(checking!);

    private static bool TakesThis(FunctionSymbol f) => f.Parameters is [{ Name: "this" }, ..];

    /// <summary>
    /// D16: once the signatures are resolved and a duplicate is taken out (F12), each method a call can pick: the method as written,
    /// its parameters the function's after <c>this</c>, its result the function's.
    /// </summary>
    private void MakeDataMethodViews()
    {
        foreach (var (real, written) in dataMethods.Where(pair => functions.TryGetValue(pair.Real.Name, out var list) && list.Contains(pair.Real)))
        {
            var symbol = real.DataOwner!;
            var view = new FunctionSymbol(written.Name, written) { DataOwner = symbol, Real = real, ReturnType = real.ReturnType };
            view.TypeParameters.AddRange(real is { IsGeneric: true } && !TakesThis(real) ? real.TypeParameters : real.Own); // section 4: the method's own, which a call gives; its type's are the value's, and a `static` method has none, so its call gives them, `Ref.To<User>(id)` (T19, T27)
            view.Parameters.AddRange(TakesThis(real) ? real.Parameters.Skip(1) : real.Parameters);
            if (!symbol.Methods.TryGetValue(written.Name, out var methods))
            {
                methods = [];
                symbol.Methods[written.Name] = methods;
            }

            methods.Add(view);
        }

        foreach (var symbol in dataDeclared)
        {
            foreach (var view in symbol.Methods.Values.SelectMany(list => list))
            {
                CheckDataOverride(symbol, view);
            }
        }
    }

    /// <summary> D16, K7: a method of a data type, judged as a class's against the nearest method of a base with its name and its
    /// parameter types, one with <c>pub</c>, which a derived type sees (F9); a private one is hidden by nothing (F9), and in a type
    /// without a base an <c>override</c> overrides nothing, <c>override-without-virtual</c>, as in a class without one. An override is
    /// <c>mut</c> exactly when the method it overrides is, else <c>override-mut</c> (§4). <c>virtual</c> and <c>override</c> on one
    /// method, and <c>virtual</c> on a private method, are <c>not supported</c>, as a class's (K7).
    /// </summary>
    private void CheckDataOverride(DataSymbol symbol, FunctionSymbol method)
    {
        var d = method.Declaration!;
        if (method.IsStatic)
        {
            return; // K7: it overrides and hides nothing, in a type with no base and none derived from it
        }

        var marks = d.Modifiers & (Modifiers.Virtual | Modifiers.Override);
        if (marks == (Modifiers.Virtual | Modifiers.Override) || (marks == Modifiers.Virtual && (d.Modifiers & Modifiers.Pub) == 0))
        {
            NotSupported(d.Line, marks == (Modifiers.Virtual | Modifiers.Override) ? "`virtual` and `override` on one method (D16, K7)" : "`virtual` on a private method, which no derived type sees (D16, K7, F9)");
            return;
        }

        var overridden = symbol.Base?.Chain
            .Select(s => s.Methods.TryGetValue(method.Name, out var list) ? list.FirstOrDefault(m => SameParameters(m, method) && (m.Declaration!.Modifiers & Modifiers.Pub) != 0) : null)
            .FirstOrDefault(m => m is not null);
        if (JudgeOverride(method, overridden, $"type of `{symbol.Name}`", "D16, K7") is not { } taken)
        {
            return;
        }

        if (((d.Modifiers ^ taken.Declaration!.Modifiers) & Modifiers.Mut) != 0)
        {
            Report(ErrorIds.OverrideMut, d.Line, (d.Modifiers & Modifiers.Mut) != 0
                ? $"`{method.Name}` is `mut`, and the method of `{OwnerName(taken)}` it overrides is not: an override is `mut` exactly when the method it overrides is (D16, K7)"
                : $"`{method.Name}` of `{OwnerName(taken)}` is `mut`, and its override here is not: an override is `mut` exactly when the method it overrides is (D16, K7)");
            return;
        }

        method.Overridden = taken;
    }

    /// <summary>
    /// D16, F13: a call of a method of a data type on a value of it, the one of its name whose parameters fit; a method without
    /// <c>pub</c> is visible inside its type alone (F9), and a <c>mut</c> one takes a value reachable through a <c>mut</c> variable (M5).
    /// </summary>
    private Typed CallDataMethod(DataType type, MemberAccess m, CallExpression c, KurzType? expected)
    {
        var all = DataMethodsOf(type.Symbol, m.Member);
        var methods = m.Alone ? all : all?.Where(f => !f.IsStatic).ToList(); // K7: `M(1)` in a method of a value picks a `static` one too
        if (all is not null && methods is { Count: 0 })
        {
            StaticDataMethodOnValue(type.Symbol, m.Member, m.Line);
        }

        return PickDataMethod(type.Symbol, methods?.Select(f => OnValue(f, type)).ToList(), m, c, expected);
    }

    /// <summary>
    /// D16, K7, K19: <c>T.M(args)</c>, a call of a <c>static</c> method of a data type by the type's name, as <see cref="CallStatic"/> reads a
    /// class's; a method of a value called so is <c>static-mismatch</c>.
    /// </summary>
    private Typed CallStaticData(DataSymbol symbol, MemberAccess m, CallExpression c)
    {
        var all = DataMethodsOf(symbol, m.Member);
        var methods = all?.Where(f => f.IsStatic).ToList();
        if (all is not null && methods is { Count: 0 })
        {
            Report(ErrorIds.StaticMismatch, m.Line, OfValue(symbol, m.Member));
        }

        if (symbol.TypeParameters.Count > 0 && m.Alone && ReferenceEquals(CurrentData(), symbol) && Resolve(AsItself(symbol, m.Line)) is DataType own)
        {
            methods = methods?.Select(f => ReferenceEquals(f.DataOwner, symbol) ? OnValue(f, own) : f).ToList(); // T19, K7: the type parameters are the type's own there, and the call gives none
        }

        return PickDataMethod(symbol, methods, m, c, null);
    }

    /// <summary>K19: a <c>static</c> method of a data type named through a value.</summary>
    private void StaticDataMethodOnValue(DataSymbol symbol, string name, int line) =>
        Report(ErrorIds.StaticMismatch, line, $"`{name}` is a `static` method of `{symbol.Name}`: call it as `{symbol.Name}.{name}(...)` (D16, K19)");

    /// <summary>K19: the text of a method of a value of a data type, named through the type or in a <c>static</c> method.</summary>
    private string OfValue(DataSymbol symbol, string name) => InnerPlaceHere() is { Type: not null } && ReferenceEquals(CurrentData(), symbol)
        ? $"a function declared in a block has no value of `{symbol.Name}`, and `{name}` is a method of one: give it a parameter, or write a lambda (F20, K19)"
        : InStaticData() && ReferenceEquals(CurrentData(), symbol)
        ? $"a `static` member has no value: `{name}` is a method of a value of `{symbol.Name}`; take the value as a parameter, or leave out `static` (D16, K19)"
        : $"`{name}` is a method of a value of `{symbol.Name}`, not of the type: call it on a value (D16, K19)";

    /// <summary>
    /// D16, K7, K19: a member of a data type named through the type and not called, <c>T.M</c>, or a member named alone in a <c>static</c>
    /// method, which <see cref="NamedAlone"/> reads so: a field or a method of a value is <c>static-mismatch</c>, and a <c>static</c> method
    /// named without a call no value (F11). A field named through the type anywhere else is no member of it (D1).
    /// </summary>
    private Typed StaticDataMember(DataSymbol symbol, MemberAccess m)
    {
        if (symbol.Field(m.Member) is not null && InStaticData() && ReferenceEquals(CurrentData(), symbol))
        {
            Report(ErrorIds.StaticMismatch, m.Line, InnerPlaceHere() is { Type: not null }
                ? $"a function declared in a block has no value of `{symbol.Name}`, and `{m.Member}` is a field of one: give it a parameter, or write a lambda (F20, K19)"
                : $"a `static` member has no value: `{m.Member}` is a field of a value of `{symbol.Name}`; take the value as a parameter, or leave out `static` (D16, K19)");
        }
        else if (symbol.Field(m.Member) is not null || !BodyDeclares(symbol, m.Member))
        {
            Report(ErrorIds.UnknownName, m.Line, $"`{symbol.Name}` is a type and has no member `{m.Member}` (D1, V10)");
        }
        else if (DataMethodsOf(symbol, m.Member) is not { } methods)
        {
            RefusedDataMember(symbol, m);
        }
        else if (methods.Any(f => f.IsStatic))
        {
            NotSupported(m.Line, "a method as a value, named without a call (D16, F11)");
        }
        else
        {
            Report(ErrorIds.StaticMismatch, m.Line, OfValue(symbol, m.Member));
        }

        return Typed.Error;
    }

    /// <summary>D16: a member of a body that has no symbol to call: its declaration reported the error (E1), or the checker does not read it.</summary>
    private void RefusedDataMember(DataSymbol symbol, MemberAccess m)
    {
        if (!symbol.Chain.Any(s => dataMethodErrors.Contains((s, m.Member))))
        {
            NotSupported(m.Line, "a member of the body of a data type that the checker does not read (D16)"); // refused where it is declared
        }
    }

    /// <summary>D16, F13, F9: the call of one of the methods of a data type a name gives, those of a value or the <c>static</c> ones; none, where the error is reported, or null, where the body has none it reads.</summary>
    private Typed PickDataMethod(DataSymbol symbol, List<FunctionSymbol>? methods, MemberAccess m, CallExpression c, KurzType? expected)
    {
        if (methods is not { Count: > 0 })
        {
            if (methods is null)
            {
                RefusedDataMember(symbol, m);
            }

            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        var seen = methods.Where(f => (f.Declaration!.Modifiers & Modifiers.Pub) != 0 || ReferenceEquals(CurrentData(), f.DataOwner)).ToList();
        if (seen.Count == 0)
        {
            Report(ErrorIds.NotVisible, m.Line, $"`{m.Member}` of `{OwnerName(methods[0])}` is private to its type: a method is visible outside it with `pub` (F9, D16)");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        var typed = ResolveCall(seen, c, expected, out var picked, CallKind.DataMethod);
        if (picked is not null && (picked.Declaration!.Modifiers & Modifiers.Mut) != 0)
        {
            MutReceiver(c, m.Target, c.Line, $"`{m.Member}` changes the value it is called on");
            dataReceivers.Add(chainCalls.TryGetValue(c, out var chain) ? chain.Chain : c); // N5: after `?.` the change is the chain's
        }

        return typed;
    }

    /// <summary>D16: whether a variable is the value a method of a data type was called on, which a method without <c>mut</c> does not change (M5).</summary>
    private bool IsDataThis(VariableSymbol variable) => variable.Name == "this" && variable.Kind == VariableKind.Parameter && CurrentData() is not null;

    /// <summary>
    /// D4, M4: the text of a write through a variable without <c>mut</c>. The value a method of a data type was called on is declared by no
    /// line, so a write through it names the method, whose <c>mut</c> is the way out (M5, M6, D16).
    /// </summary>
    private string NothingChanges(VariableSymbol variable) => IsDataThis(variable)
        ? "a method without `mut` changes no field of the value it was called on: mark it `mut` (M5, M6, D16)"
        : $"`{variable.Name}` was declared without `mut`: nothing reachable through it changes (D4, M4)";
}
