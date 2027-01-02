using System.Collections.Immutable;
using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary>
/// Chapter 7: a <c>class</c> with its primary constructor or none, its fields with and without <c>mut</c>, of the primary constructor
/// (K1) and of its body with their defaults (K7), its methods (K7, K9),
/// <c>this</c>, the visibility of its members (F9), its text (A4, A5, A9, A15), the instance as a reference with identity whose
/// <c>mut</c> fields change through every reference (K2, K3), the narrowing of a path through such a field (N9), and the cycle rule
/// judged by the types of the fields (R2, R4), its <c>static</c> methods and fields (K7, K18), and its equality and hash, by identity or
/// by content (K4) or by the fields an <c>equal by</c> clause names (K5, K8, K12, K15), across inheritance (K13); its base class, in the
/// short form and the explicit one (K6, K10, K11, K16, K17), and its <c>virtual</c>, <c>override</c> and <c>prot</c> methods (K7, F9);
/// the interfaces it names, which it implements with <c>pub</c> methods (K6, K7); the constructors of its body (K14,
/// <c>Checker.Constructors.cs</c>). What else a class can write, a field of its body without a written type, a field in its body or a
/// <c>static</c> member of a class with a base or with classes derived from it (K6, K7, K18) and type parameters, is <c>not
/// supported</c> (<c>compiler/README.md</c>).
/// </summary>
public sealed partial class Checker
{
    private readonly Dictionary<string, ClassSymbol> classes = new(StringComparer.Ordinal);
    private readonly List<ClassSymbol> classDeclared = [];
    private readonly HashSet<ClassSymbol> classesCompared = new(ReferenceEqualityComparer.Instance); // K4: the classes a walk of `==` is inside of
    private readonly HashSet<ClassSymbol> classesResolving = new(ReferenceEqualityComparer.Instance); // K6: the classes whose bases are being resolved
    private readonly Dictionary<string, InterfaceSymbol> interfaces = new(StringComparer.Ordinal);
    private readonly List<InterfaceSymbol> interfaceDeclared = [];

    /// <summary>T19: the names of the generic interfaces, which the checker does not read (K6), so that one named as a limit is refused by its form.</summary>
    private readonly HashSet<string> genericInterfaces = new(StringComparer.Ordinal);

    /// <summary>Section 4: the <c>impl</c> blocks of the file, in the order written, read once every class is resolved (<see cref="DeclareImpls"/>).</summary>
    private readonly List<TypeDeclaration> impls = [];

    /// <summary>Section 4 with K21: the <c>impl</c> block the build read for a class and a <c>closed</c> interface, whose methods alone implement it.</summary>
    private readonly Dictionary<(ClassSymbol Class, InterfaceSymbol Face), TypeDeclaration> implBlocks = [];

    /// <summary>
    /// K1, K7: a class the checker reads is declared with its methods; one that writes what the checker does not read is <c>not
    /// supported</c> at that line, and its name joins the types the checker does not read, so that a use of it carries nothing more (E1).
    /// </summary>
    private void DeclareClass(TypeDeclaration d)
    {
        if (UnreadClassPart(d) is { } unread)
        {
            NotSupported(unread.Line, unread.Construct);
            unsupportedTypes.Add(d.Name);
            unsupportedBases[d.Name] = "a class a data type names (chapter 7)";
            return;
        }

        var symbol = new ClassSymbol(d.Name, d) { Linked = Linked(d.Name), DerivedData = derivedData };
        foreach (var p in d.TypeParameters)
        {
            symbol.TypeParameters.Add(DeclareTypeParameter(p, symbol.TypeParameters)); // T19: in scope in the whole declaration
        }

        unsupportedBases[d.Name] = "a class a data type names (chapter 7)"; // D6: a data type's base is a data type
        model.RecordClass(d, symbol);
        classes[d.Name] = symbol;
        classDeclared.Add(symbol);
        foreach (var f in (d.Members ?? []).OfType<FunctionDeclaration>())
        {
            var method = new FunctionSymbol(f.Name, f) { Owner = symbol };
            foreach (var p in f.TypeParameters)
            {
                var own = DeclareTypeParameter(p, method.TypeParameters); // section 4: its own, beside its class's
                if (!own.Redeclared && symbol.TypeParameters.Any(t => t.Name == p.Name))
                {
                    Report(ErrorIds.Redeclared, p.Line, $"`{p.Name}` is a type parameter of `{symbol.Name}` already, which its method `{f.Name}` names (V9, T19)");
                    own.Redeclared = true;
                }

                method.TypeParameters.Add(own);
            }

            model.RecordFunction(f, method);
            if (!symbol.Methods.TryGetValue(f.Name, out var list))
            {
                list = [];
                symbol.Methods[f.Name] = list;
            }

            list.Add(method);
        }

        foreach (var f in (d.Members ?? []).OfType<FieldDeclaration>().Where(f => (f.Modifiers & Modifiers.Static) != 0))
        {
            symbol.StaticFields.Add(new StaticFieldSymbol(f, symbol)); // K7, K18: the one field of a class body the checker reads
        }

        foreach (var c in (d.Members ?? []).OfType<ConstructorDeclaration>())
        {
            symbol.Constructors.Add(new ConstructorSymbol(c, symbol)); // K14
        }
    }

    /// <summary> K6, K7: an interface the checker reads is declared with its methods, each a signature; a body of one is
    /// <c>syntax</c>, at its line, and the signature stands (the id *(assumed)*, as text no rule gives a meaning, E4). One that
    /// writes what the checker does not read is <c>not supported</c> at that line, and its name joins the types the checker does not
    /// read (E1).
    /// </summary>
    private void DeclareInterface(TypeDeclaration d)
    {
        unsupportedBases[d.Name] = "an interface a data type names (K10)"; // D6: a data type's base is a data type
        foreach (var f in (d.Members ?? []).OfType<FunctionDeclaration>().Where(f => !f.Property && (f.ExpressionBody is not null || f.BlockBody is not null)))
        {
            Report(ErrorIds.Syntax, f.Line, $"a body of the method `{f.Name}` of an interface, which lists the signatures of its methods alone (K7)");
        }

        if (UnreadInterfacePart(d) is { } unread)
        {
            NotSupported(unread.Line, unread.Construct);
            unsupportedTypes.Add(d.Name);
            if (d.TypeParameters.Count > 0)
            {
                genericInterfaces.Add(d.Name); // T19: one named as a limit is refused there by its form, which section 14 leaves open
            }

            return;
        }

        var symbol = new InterfaceSymbol(d.Name, d) { Linked = Linked(d.Name) };
        interfaces[d.Name] = symbol;
        interfaceDeclared.Add(symbol);
        foreach (var f in (d.Members ?? []).OfType<FunctionDeclaration>())
        {
            var method = new FunctionSymbol(f.Name, f) { Interface = symbol };
            model.RecordFunction(f, method);
            symbol.Methods.Add(method);
        }
    }

    /// <summary>
    /// The first part of an interface's declaration that the checker does not read, with its line; null where it reads all of it. K7
    /// gives an interface the signatures of its methods: type parameters of the interface or of a method (T19, section 4), a
    /// modifier, a default of a parameter and any member that is no method, a property among them (section 14), are parts no rule gives an interface or the checker does not
    /// read; a body is <c>syntax</c> (<see cref="DeclareInterface"/>).
    /// </summary>
    private static (int Line, string Construct)? UnreadInterfacePart(TypeDeclaration d)
    {
        if (d.TypeParameters.Count > 0)
        {
            return (d.Line, "a generic interface (T19, K6)");
        }

        foreach (var member in d.Members ?? [])
        {
            switch (member)
            {
                case FunctionDeclaration { Property: true } f:
                    return (f.Line, "a property of an interface, which section 14 leaves open (K7)"); // K7: no signature, and its body is no syntax error
                case FunctionDeclaration f when f.Modifiers != Modifiers.None:
                    return (f.Line, "a modifier of a method of an interface (K7)");
                case FunctionDeclaration f when f.TypeParameters.Count > 0:
                    return (f.Line, "a method of an interface with type parameters of its own (section 4, T19)");
                case FunctionDeclaration f when f.Parameters.Any(p => p.Default is not null):
                    return (f.Line, "a default of a parameter of a method of an interface (K7, F12)");
                case FunctionDeclaration:
                    break;
                default:
                    return (member.Line, "a member of an interface other than a method (K7)");
            }
        }

        return null;
    }

    /// <summary> The first part of a class's declaration that the checker does not read, with its line; null where it reads all of it. Of a
    /// generic class (T19), the parts no answer reaches are refused by their form: a type parameter that holds a constant or has a default
    /// (T35), a constructor of its body (K14) and a <c>static</c> method (K7)
    /// <i>(assumed: the build's reading)</i>.
    /// </summary>
    private static (int Line, string Construct)? UnreadClassPart(TypeDeclaration d)
    {
        var generic = d.TypeParameters.Count > 0;
        if (d.TypeParameters.FirstOrDefault(p => p.Constant is not null) is { } holding)
        {
            return (holding.Line, "a type parameter that holds a constant, of a class (T35, T19)");
        }

        if (d.TypeParameters.FirstOrDefault(p => p.Default is not null) is { } defaulted)
        {
            return (defaulted.Line, "a default of a type parameter of a class (T35, T19)");
        }

        foreach (var member in d.Members ?? [])
        {
            switch (member)
            {
                case FieldDeclaration { Modifiers: var modifiers } f when (modifiers & Modifiers.Static) != 0 && (modifiers & ~(Modifiers.Pub | Modifiers.Internal | Modifiers.Static | Modifiers.Mut)) != 0:
                    return (f.Line, $"the modifier `{(modifiers & ~(Modifiers.Pub | Modifiers.Internal | Modifiers.Static | Modifiers.Mut)).ToString().ToLowerInvariant()}` of a `static` field (K7, K18, R13)");
                case FieldDeclaration { Modifiers: var modifiers } when (modifiers & Modifiers.Static) != 0:
                    break; // K7, K18: read with the class (ResolveStaticField)
                case FieldDeclaration { Type: null } f:
                    return (f.Line, "a field of a class body without a written type (K7, V2)");
                case FieldDeclaration { Modifiers: var modifiers } f when (modifiers & ~(Modifiers.Pub | Modifiers.Internal | Modifiers.Mut)) != 0:
                    return (f.Line, $"the modifier `{(modifiers & ~(Modifiers.Pub | Modifiers.Internal | Modifiers.Mut)).ToString().ToLowerInvariant()}` of a field (K7, F9)");
                case FieldDeclaration:
                    break; // K7: read with the class (ResolveClass)
                case ConstructorDeclaration c when (c.Modifiers & ~Modifiers.Pub) != 0:
                    return (c.Line, $"the modifier `{(c.Modifiers & ~Modifiers.Pub).ToString().ToLowerInvariant()}` of a constructor (K14, F9)");
                case ConstructorDeclaration c when c.Parameters.FirstOrDefault(p => p.Mut) is { } p:
                    return (p.Line, "a `mut` parameter of a constructor (K14, M7)");
                case ConstructorDeclaration c when generic:
                    return (c.Line, "a constructor in the body of a generic class (K14, T19)");
                case ConstructorDeclaration:
                    break; // K14: read with the class (ResolveConstructors, CheckConstructorBodies)
                case FunctionDeclaration { Property: true } f when (f.Modifiers & Modifiers.Static) != 0:
                    return (f.Line, "a `static` property (K7, K19)"); // section 14 of the record: open
                case FunctionDeclaration { Property: true } f when (f.Modifiers & (Modifiers.Virtual | Modifiers.Override | Modifiers.Prot)) != 0:
                    return (f.Line, $"the modifier `{(f.Modifiers & (Modifiers.Virtual | Modifiers.Override | Modifiers.Prot)).ToString().ToLowerInvariant()}` of a property, which section 14 leaves open (K7)");
                case FunctionDeclaration f when (f.Modifiers & Modifiers.Extern) != 0:
                    return (f.Line, $"the modifier `extern` of a {(f.Property ? "property" : "method")} (K7, R16)");
                case FunctionDeclaration f when UnreadTypeParameters(f) is { } construct:
                    return (f.Line, construct);
                case FunctionDeclaration f when generic && (f.Modifiers & Modifiers.Static) != 0:
                    return (f.Line, "a `static` method of a generic class (K7, T19)");
                case FunctionDeclaration:
                    break;
                default:
                    return (member.Line, "a type declared in the body of a class (K7)");
            }
        }

        return null;
    }

    /// <summary>
    /// Section 4: what the checker does not read of a method with type parameters of its own, in a class, an actor or a <c>data</c> type;
    /// null where it reads them. One that a value's table would hold, <c>virtual</c> or <c>override</c>, needs a place for each list of
    /// type arguments the program calls it with <i>(assumed: the build's reading)</i>; a message of an actor needs none, since the
    /// message itself names the function that runs it (U4).
    /// </summary>
    private static string? UnreadTypeParameters(FunctionDeclaration f) => f switch
    {
        { TypeParameters.Count: 0 } => null,
        _ when (f.Modifiers & (Modifiers.Virtual | Modifiers.Override)) != 0 => $"a method with `{((f.Modifiers & Modifiers.Virtual) != 0 ? "virtual" : "override")}` and type parameters of its own (section 4, K7, T19)",

        _ when f.TypeParameters.Any(p => p.Constant is not null) => "a type parameter of a method that holds a constant (T35, T19)",
        _ => null,
    };

    // ---- direct descendants of a `closed` interface (K21) -------------------------------------------------

    /// <summary> K21 (§4): an interface that names a <c>closed</c> interface after its <c>:</c> extends it and is a direct descendant of it.
    /// The build reads one <c>closed</c> interface of the file there, after an interface that is not <c>closed</c> itself; a second
    /// interface, a type that is no interface, an interface that is not <c>closed</c> and a <c>closed</c> interface that extends one are
    /// <c>not supported</c>, and arguments after the interface are <c>syntax</c>, as after an interface in a class's list (K10).
    /// </summary>
    private void ResolveInterfaceBases()
    {
        foreach (var symbol in interfaceDeclared)
        {
            var bases = symbol.Declaration.Bases;
            if (bases.Count == 0)
            {
                continue;
            }

            if (bases.Count > 1)
            {
                NotSupported(bases[1].Line, $"`{symbol.Name}` extends a second interface, where the build reads one `closed` interface after the `:` of an interface (K21)");
                continue;
            }

            var b = bases[0];
            if (b.Type is not NamedType { TypeArguments.Count: 0 } named || !interfaces.TryGetValue(named.Name, out var face))
            {
                var type = Resolve(b.Type); // a name that is no type is `unknown-name` there (V10), and a type the checker does not read carries its own diagnostic
                if (!Types.IsError(type))
                {
                    NotSupported(b.Line, $"`{type}` after the `:` of the interface `{symbol.Name}`, where the build reads a `closed` interface it extends (K21)");
                }

                continue;
            }

            if (b.Arguments is not null)
            {
                Report(ErrorIds.Syntax, b.Line, $"arguments after the interface `{face.Name}`, which has no constructor to take them, are text no rule gives a meaning (K10, E4)");
                continue;
            }

            if (!face.IsClosed)
            {
                NotSupported(b.Line, $"`{symbol.Name}` extends `{face.Name}`, which is not `closed`, where the build reads an interface that extends a `closed` one (K21)");
                continue;
            }

            if (symbol.IsClosed)
            {
                NotSupported(b.Line, $"the `closed` interface `{symbol.Name}` extends `{face.Name}`, where the build reads an extending interface that is not `closed` (K21)");
                continue;
            }

            symbol.Base = face;
            face.ExtendedBy.Add(symbol);
        }
    }

    /// <summary>
    /// K21: a class that names an interface which extends a <c>closed</c> one implements that <c>closed</c> interface too in the build, by
    /// naming it, through a base or by an <c>impl</c> block; one that does not, and an actor that names such an interface, are <c>not
    /// supported</c> at the interface it names, so that each value of the extending interface reaches a <c>match</c> over the
    /// <c>closed</c> one through a class the arm of the extending interface tests.
    /// </summary>
    private void RefuseUnnamedBases()
    {
        foreach (var symbol in classDeclared)
        {
            foreach (var face in symbol.Interfaces.Where(f => f.Base is not null))
            {
                var line = symbol.Declaration.Bases.FirstOrDefault(b => b.Type is NamedType n && n.Name == face.Name)?.Line ?? symbol.Line;
                if (symbol.IsActor)
                {
                    NotSupported(line, $"the actor `{symbol.Name}` names `{face.Name}`, which extends the `closed` `{face.Base!.Name}`, where the build reads a class that names it (K21, U1)");
                }
                else if (!symbol.Implements(face.Base!))
                {
                    NotSupported(line, $"`{symbol.Name}` names `{face.Name}` and does not implement `{face.Base!.Name}`, the `closed` interface `{face.Name}` extends, where the build reads a class that names both (K21)");
                }
            }
        }
    }

    /// <summary> §4 with K21: an <c>impl</c> block of a <c>closed</c> interface for a class makes the class a direct descendant of the
    /// interface, an arm of it, as a class that names the interface is; its methods implement the interface's and nothing else. The build
    /// reads the narrowest form of it (<see cref="ReadImpl"/>); what it does not read is <c>not supported</c> at its line, and the block
    /// adds nothing (E1).
    /// </summary>
    private void DeclareImpls()
    {
        foreach (var d in impls)
        {
            if (ReadImpl(d) is not { } read)
            {
                continue;
            }

            var (symbol, face) = read;
            symbol.Interfaces.Add(face);
            implBlocks[(symbol, face)] = d;
            foreach (var f in (d.Members ?? []).OfType<FunctionDeclaration>())
            {
                var method = new FunctionSymbol(f.Name, f) { Owner = symbol, ImplFace = face };
                model.RecordFunction(f, method);
                if (!symbol.Methods.TryGetValue(f.Name, out var list))
                {
                    list = [];
                    symbol.Methods[f.Name] = list;
                }

                list.Add(method);
            }
        }
    }

    /// <summary>
    /// §4 with K21: the class and the interface of an <c>impl</c> block the build reads, null where it is <c>not supported</c>, said at its
    /// line: a modifier before it; an interface that is not <c>closed</c>, a type that is no interface among them; a type after <c>for</c>
    /// that is no class of the file, an actor among them, or a class with a base or with classes derived from it; a class that implements the interface already,
    /// by naming it, through a base or by another block (§4: the whole-program build refuses two declarations of one pair); a member that
    /// is no method, a method with a modifier other than <c>pub</c>, type parameters of its own or a default; a method whose name the
    /// interface does not declare, and one whose name a member of the class has.
    /// </summary>
    private (ClassSymbol Class, InterfaceSymbol Face)? ReadImpl(TypeDeclaration d)
    {
        if (d.Modifiers != Modifiers.None)
        {
            NotSupported(d.Line, $"the modifier `{d.Modifiers.ToString().ToLowerInvariant().Replace(", ", " ", StringComparison.Ordinal)}` before an `impl` block (§4)");
            return null;
        }

        var faceType = Resolve(d.Bases[0].Type);
        if (faceType is not InterfaceType { Symbol: var face })
        {
            if (!Types.IsError(faceType))
            {
                NotSupported(d.Line, $"an `impl` block of `{faceType}`, which is no interface (§4)");
            }

            return null;
        }

        if (!face.IsClosed)
        {
            NotSupported(d.Line, $"an `impl` block of `{face.Name}`, which is not `closed`, where the build reads one of a `closed` interface (§4, K21)");
            return null;
        }

        var target = Resolve(d.Target!);
        if (Types.IsError(target))
        {
            return null;
        }

        if (target is not ClassType { Symbol: var symbol } || !IsOwn(symbol) || symbol.IsActor)
        {
            NotSupported(d.Line, $"an `impl` block of `{face.Name}` for `{target}`, where the build reads one for a class of the file (§4, K21)");
            return null;
        }

        if (symbol.Declared.IsGeneric)
        {
            NotSupported(d.Line, $"an `impl` block of `{face.Name}` for `{target}`, where the build reads one for a class without type parameters (§4, K21)");
            return null;
        }

        if (symbol.Base is not null || symbol.Derived)
        {
            NotSupported(d.Line, $"an `impl` block of `{face.Name}` for `{symbol.Name}`, a class with a base or with classes derived from it, where the build reads one for a class outside a chain of bases (§4, K21)");
            return null;
        }

        if (symbol.Implements(face))
        {
            NotSupported(d.Line, $"an `impl` block of `{face.Name}` for `{symbol.Name}`, which implements `{face.Name}` already, where the build reads one declaration of the pair (§4, K21)");
            return null;
        }

        foreach (var member in d.Members ?? [])
        {
            switch (member)
            {
                case FunctionDeclaration f when f.Property || (f.Modifiers & ~Modifiers.Pub) != 0 || f.TypeParameters.Count > 0 || f.Parameters.Any(p => p.Default is not null):
                    NotSupported(f.Line, $"`{f.Name}` of the `impl` block of `{face.Name}` for `{symbol.Name}`, where the build reads a method with no modifier but `pub`, no type parameters and no default (§4, K21)");
                    return null;
                case FunctionDeclaration f when face.Methods.All(m => m.Name != f.Name):
                    NotSupported(f.Line, $"`{f.Name}`, which `{face.Name}` does not declare, in the `impl` block of `{face.Name}` for `{symbol.Name}` (§4, K21)");
                    return null;
                case FunctionDeclaration f when symbol.Field(f.Name) is not null || symbol.StaticField(f.Name) is not null || symbol.Methods.ContainsKey(f.Name):
                    NotSupported(f.Line, $"`{f.Name}` of the `impl` block of `{face.Name}` beside the member `{f.Name}` of `{symbol.Name}` (§4, K21)");
                    return null;
                case FunctionDeclaration:
                    break;
                default:
                    NotSupported(member.Line, $"a member of the `impl` block of `{face.Name}` for `{symbol.Name}` that is no method (§4, K21)");
                    return null;
            }
        }

        return (symbol, face);
    }

    /// <summary>Section 4 with K21: the interface of the <c>impl</c> block whose method is being checked, with its class; null outside one.</summary>
    private (ClassSymbol Class, InterfaceSymbol Face)? CurrentImpl()
    {
        for (var f = frame; f is not null; f = f.Outer)
        {
            if (f.Impl is not null)
            {
                return f.Impl;
            }
        }

        return null;
    }

    /// <summary>The interface of an <c>impl</c> block for <paramref name="symbol"/> that holds a method named <paramref name="name"/>; null where none does.</summary>
    private static InterfaceSymbol? ImplFaceOf(ClassSymbol symbol, string name) =>
        symbol.Methods.TryGetValue(name, out var list) ? list.FirstOrDefault(m => m.ImplFace is not null)?.ImplFace : null;

    /// <summary>
    /// §4 with K21: a name read alone that the build does not read, said <c>not supported</c>: inside a method of an <c>impl</c> block, a
    /// member of its class, which reads the instance; inside a method of a class, a method of an <c>impl</c> block for it, which a value of
    /// the interface calls. True where it was said.
    /// </summary>
    private bool ImplNameRead(string name, int line)
    {
        if (CurrentImpl() is { } impl && (impl.Class.Field(name) is not null || impl.Class.StaticField(name) is not null || impl.Class.Methods.ContainsKey(name)))
        {
            NotSupported(line, $"`{name}`, a member of `{impl.Class.Name}`, in a method of the `impl` block of `{impl.Face.Name}` for it, which reads no instance in the build (§4, K21)");
            return true;
        }

        if (CurrentClass() is { } c && ImplFaceOf(c, name) is { } face)
        {
            NotSupported(line, OnTheClass(name, face, c));
            return true;
        }

        return false;
    }

    /// <summary>§4 with K21: the text of <c>not supported</c> for a method of an <c>impl</c> block read on its class, not through its interface.</summary>
    private static string OnTheClass(string name, InterfaceSymbol face, ClassSymbol symbol) =>
        $"`{name}` of the `impl` block of `{face.Name}` for `{symbol.Name}`, called on `{symbol.Name}`, where the build calls it through `{face.Name}` alone (§4, K21)";

    /// <summary>K21: the text of <c>not supported</c> for a method of a <c>closed</c> interface read through an interface that extends it.</summary>
    private static string ThroughExtending(string name, InterfaceSymbol face) =>
        $"`{name}` of `{face.Base!.Name}`, read through `{face.Name}`, the interface that extends it, where the build reads it on a value of `{face.Base.Name}` (K21)";

    // ---- weak (R3, R5) -----------------------------------------------------------------------------------

    /// <summary>
    /// R3, R5: <c>weak T?</c> of a class <c>T</c>. Before a type whose values are no instances of a class it is <c>weak-value</c>, and
    /// without its <c>?</c> <c>weak-not-nullable</c>; before a type parameter or a union of classes the checker does not read it (T19, D9).
    /// </summary>
    private KurzType ResolveWeak(WeakType w)
    {
        var target = Resolve(w.Inner is NullableType nullable ? nullable.Inner : w.Inner);
        if (target is ErrorType)
        {
            return Types.Error;
        }

        if (target is InterfaceType)
        {
            NotSupported(w.Line, $"`weak` before the interface `{target}`, which R3 and R5 do not name (K6)");
            return Types.Error;
        }

        if (target is TypeParameterType || (target is UnionType u && u.Cases.Any(c => c is ClassType)))
        {
            NotSupported(w.Line, $"`weak` before `{target}`, which the checker does not read as a class (R5, T19, D9)");
            return Types.Error;
        }

        if (target is not ClassType)
        {
            Report(ErrorIds.WeakValue, w.Line, $"`weak` stands before `{target}`, a value and no instance of a class, which has nothing to free (R5, M1)");
            return Types.Error;
        }

        if (w.Inner is not NullableType)
        {
            Report(ErrorIds.WeakNotNullable, w.Line, $"`weak {target}` is written without its `?`: a weak reference is null once its target is freed, `weak {target}?` (R5)");
            return Types.Error;
        }

        model.RecordWeakTarget(((ClassType)target).Symbol);
        return new WeakRefType((ClassType)target);
    }

    /// <summary>Whether one of the types is a <c>weak</c> reference, where it stands in a place the checker does not read one: said <c>not supported</c> there (R3, E1).</summary>
    private bool WeakUnread(int line, string where, params KurzType[] types)
    {
        if (!types.Any(t => t is WeakRefType))
        {
            return false;
        }

        NotSupported(line, $"a `weak` reference as {where} (R3)");
        return true;
    }

    /// <summary>
    /// K1, K6, K10, K11, K16, K17: the base of a class and its fields, the base's first, as a data type's (D7), then those of its primary
    /// constructor in their order, <c>mut</c> where written, and the parameters its constructor binds: in the short form the base's and
    /// then the class's own, in the explicit form those the class lists. A parameter with a base field's name is that field (K11, K16);
    /// with another type it is <c>base-field-clash</c> (K17), and so it is in the short form where it does not stand at the base's place
    /// for it (K16). A field and a method of one name, and a name two fields have, are <c>redeclared</c> (V9). The clause of the base is
    /// inherited and the class's own adds its fields to it (K13). Each class once, its base before it.
    /// </summary>
    private void ResolveClass(ClassSymbol symbol)
    {
        if (symbol.Resolved)
        {
            return;
        }

        symbol.Resolved = true;
        var outerContext = typeContext;
        try
        {
            typeContext = symbol.IsGeneric ? symbol.TypeParameters : null; // T19: the class's own, in its whole declaration
            ResolveClassIn(symbol);
        }
        finally
        {
            typeContext = outerContext;
        }
    }

    /// <summary>K1, K6, K7: <see cref="ResolveClass"/> with the class's type parameters in scope.</summary>
    private void ResolveClassIn(ClassSymbol symbol)
    {
        var d = symbol.Declaration;
        classesResolving.Add(symbol);
        var baseSpecifier = ResolveClassBase(symbol);
        classesResolving.Remove(symbol);
        var b = symbol.Base;
        var shortForm = b is not null && baseSpecifier!.Arguments is null && d.PrimaryConstructor is not null;
        if (b is not null && baseSpecifier is not null)
        {
            symbol.Fields.AddRange(b.Fields);
            if (d.PrimaryConstructor is null && baseSpecifier.Arguments is not null)
            {
                NotSupported(baseSpecifier.Line, $"arguments after the name of the base `{b.Name}` for a class without a primary constructor, whose constructors pass them with `: base(...)` (K10, K14)");
                baseArgumentsRefused.Add(symbol);
            }
            else if (d.PrimaryConstructor is null && symbol.Constructors.Count == 0 && RunsAConstructor(b))
            {
                // K14: the empty constructor runs the base's constructor that takes no arguments first, as C#'s implied `base()`; a
                // constructor of the body holds its own (CheckConstructorInitializer)
                if (TakesNoArguments(b))
                {
                    symbol.BaseCall = new CallExpression(baseSpecifier.Line, new NameExpression(baseSpecifier.Line, b.Name), [], []);
                }
                else
                {
                    Report(ErrorIds.ArgumentMismatch, baseSpecifier.Line, $"the empty constructor of `{symbol.Name}` runs the constructor of its base `{b.Name}` that takes no arguments, as C#'s implied `base()`, and `{b.Name}` has none: give `{symbol.Name}` a constructor that passes them with `: base(...)` (K14)");
                }
            }
            else if (shortForm && b.Declaration.PrimaryConstructor is null)
            {
                Report(ErrorIds.NoPrimaryConstructor, baseSpecifier.Line, $"`{b.Name}` has no primary constructor for the short form to follow: write its arguments after its name, `{b.Name}(...)` (K16)");
            }
        }

        var own = new List<ConstructorSlot>();
        var listed = d.PrimaryConstructor ?? [];
        for (var i = 0; i < listed.Count; i++)
        {
            var p = listed[i];
            var type = p.Type is null ? Types.Error : Resolve(p.Type);
            if (p.Move)
            {
                NotSupported(p.Line, "`move` before a field of a primary constructor, which section 6 writes before a parameter (U12)");
            }

            if (p.Type is null)
            {
                Report(ErrorIds.Syntax, p.Line, $"the field `{p.Name}` of a class names its type (K1)");
            }
            else if (Types.IsVoid(type))
            {
                Report(ErrorIds.Syntax, p.Line, "`void` is no type of a field (F4)");
                type = Types.Error;
            }

            if (b?.Field(p.Name) is { } inherited)
            {
                // K11, K16, K17: the parameter is the base's field, of its type, and in the short form at the base's place for it; one
                // of another type stays a parameter of its own type and no field, so that its calls carry no second error (E1)
                var place = b.Constructor.FindIndex(s => ReferenceEquals(s.Field, inherited));
                if (!Types.IsError(type) && !Types.IsError(inherited.Type) && !Types.Same(type, inherited.Type))
                {
                    Report(ErrorIds.BaseFieldClash, p.Line, $"`{p.Name}` is a field of the base `{b.Name}` already, {Types.A(inherited.Type)}, so the class would hold two fields of one name (K17)");
                    own.Add(new ConstructorSlot(new FieldSymbol(p.Name, type, p.Default is not null, p.Mut, p.Line), symbol, p));
                    continue;
                }

                if (shortForm && place != i)
                {
                    Report(ErrorIds.BaseFieldClash, p.Line, place < 0
                        ? $"`{p.Name}` is a field of the base `{b.Name}` that its constructor does not take, so the short form does not pass it on (K16, K17)"
                        : $"`{p.Name}` is a field of the base `{b.Name}`, whose constructor takes it as its parameter {place + 1}, and the short form keeps that place (K16, K17)");
                    if (place < 0)
                    {
                        own.Add(new ConstructorSlot(new FieldSymbol(p.Name, type, p.Default is not null, p.Mut, p.Line), symbol, p)); // no slot of the base stands for it
                    }

                    continue;
                }

                if (p.Mut != inherited.Mut)
                {
                    NotSupported(p.Line, $"`{p.Name}` {(p.Mut ? "with" : "without")} `mut`, unlike the field of the base `{b.Name}` it is (K11, {(shortForm ? "K16" : "K17")})");
                }
                else if (shortForm && p.Default is not null)
                {
                    NotSupported(p.Line, $"a default on `{p.Name}`, which in the short form is the field of the base `{b.Name}` with the base's default (K16)");
                }

                if (!shortForm)
                {
                    own.Add(new ConstructorSlot(inherited, symbol, p));
                }

                continue;
            }

            if (symbol.Field(p.Name) is not null)
            {
                Report(ErrorIds.Redeclared, p.Line, FieldTwice(p.Name, d.Name, b?.Field(p.Name) is not null));
            }

            var field = new FieldSymbol(p.Name, type, p.Default is not null, p.Mut, p.Line);
            symbol.Fields.Add(field);
            own.Add(new ConstructorSlot(field, symbol, p));
        }

        if (shortForm)
        {
            symbol.Constructor.AddRange(b!.Constructor);
        }

        symbol.Constructor.AddRange(own);
        if (b is not null && baseSpecifier!.Arguments is not null && d.PrimaryConstructor is not null)
        {
            symbol.BaseCall = new CallExpression(baseSpecifier.Line, new NameExpression(baseSpecifier.Line, b.Name), [], baseSpecifier.Arguments);
        }

        foreach (var f in (d.Members ?? []).OfType<FieldDeclaration>().Where(f => (f.Modifiers & Modifiers.Static) == 0))
        {
            var type = Resolve(f.Type!);
            if (Types.IsVoid(type))
            {
                Report(ErrorIds.Syntax, f.Line, "`void` is no type of a field (F4)");
                type = Types.Error;
            }

            if (symbol.Field(f.Name) is not null)
            {
                Report(ErrorIds.Redeclared, f.Line, FieldTwice(f.Name, d.Name, b?.Field(f.Name) is not null));
            }
            else if (f.Value is null && (d.PrimaryConstructor is not null || symbol.Constructors.Count == 0))
            {
                // K14: no constructor of the class assigns a field of its body, the primary one and the empty one of a class without one
                Report(ErrorIds.FieldUnassigned, f.Line, $"the field `{f.Name}` takes no value: it has no `=`, and the constructor of `{symbol.Name}` assigns no field of the body (K14)");
            }

            symbol.Fields.Add(new FieldSymbol(f.Name, type, f.Value is not null, (f.Modifiers & Modifiers.Mut) != 0, f.Line, f)); // K7: after the primary constructor's, in their order
        }

        ResolveConstructors(symbol); // K14

        foreach (var s in symbol.StaticFields)
        {
            ResolveStaticField(symbol, s);
        }

        foreach (var (name, methods) in symbol.Methods)
        {
            if (symbol.Field(name) is not null || symbol.StaticField(name) is not null)
            {
                Report(ErrorIds.Redeclared, methods[0].Line, $"`{name}` is a field of `{symbol.Name}` already (V9)");
            }

            for (var i = 1; i < methods.Count; i++)
            {
                if (methods[i].IsProperty || methods.Take(i).Any(f => f.IsProperty))
                {
                    // K7: a property is one member of its name, as a field is; a method of that name is no overload of it (V9)
                    var earlier = methods.Take(i).Any(f => f.IsProperty) ? "a property" : "a method";
                    Report(ErrorIds.Redeclared, methods[i].Line, $"`{name}` is {earlier} of `{symbol.Name}` already (V9)");
                }
            }

            if (name is "Equals" or "GetHashCode")
            {
                Report(ErrorIds.EqualsMethod, methods[0].Line, $"a method of a class is named `{name}`: `==` and the hash of an instance are K4's, or come from the fields an `equal by` clause names, `equal by Id` (K5, K8)");
            }
        }

        if (b is not null && b.EqualBy.Count > 0)
        {
            symbol.EqualBy.AddRange(b.EqualBy); // K13: the base's clause is inherited, and the class's own adds its fields to it
        }
        else if (b is not null && d.EqualBy.Count > 0 && b.Fields.Count > 0)
        {
            NotSupported(d.Line, $"`equal by` on a class whose base `{b.Name}` has fields and no clause, where K13 does not say whether the base's fields count");
        }

        foreach (var name in d.EqualBy)
        {
            if (symbol.Field(name) is not { } field)
            {
                Report(ErrorIds.EqualByUnknown, d.Line, $"`{name}` is no field of `{symbol.Name}`: `equal by` names fields of the class (K15)");
            }
            else if (Types.ReachesWeak(field.Type, derivedData))
            {
                Report(ErrorIds.EqualByWeak, d.Line, $"`equal by` names `{name}`, which {(field.Type is WeakRefType ? "is" : "holds")} a `weak` reference: it reads as `null` once its instance is gone, which would change what the instance equals (K8, R3)");
            }
            else if (!symbol.EqualBy.Contains(field))
            {
                symbol.EqualBy.Add(field);
            }
        }
    }

    /// <summary>
    /// K7, K18: a <c>static</c> field, which exists once for the program and so holds an immutable value: <c>static mut</c>, and a type
    /// that is or holds a class or may hold one by its written type (<see cref="JudgeStaticFieldType"/>), are <c>static-state</c>; a
    /// field of the name of another field is <c>redeclared</c> (V9). A field
    /// without a written type is a <c>static mut</c> one, the one field the front end reads without a type (K7 with V2), refused here
    /// by its <c>mut</c>, so that the type K18 reads is always written, as a field is written <c>Type name</c> (K7); the branch of
    /// <see cref="CheckStaticFields"/> that takes such a field's type from its initial value meets none.
    /// </summary>
    private void ResolveStaticField(ClassSymbol symbol, StaticFieldSymbol s)
    {
        var d = s.Declaration;
        if (symbol.Field(s.Name) is not null || symbol.StaticFields.TakeWhile(other => !ReferenceEquals(other, s)).Any(other => other.Name == s.Name))
        {
            Report(ErrorIds.Redeclared, d.Line, $"the field `{s.Name}` is declared already (V9)");
        }

        if ((d.Modifiers & Modifiers.Mut) != 0)
        {
            Report(ErrorIds.StaticState, d.Line, $"`{s.Name}` is a `static mut` field, state that every actor would reach: a `static` field holds an immutable value (K18)");
            s.Refused = true;
            return;
        }

        if (d.Type is not null)
        {
            s.Type = Resolve(d.Type);
            JudgeStaticFieldType(s);
        }
    }

    /// <summary>
    /// K18: the type of a <c>static</c> field: one that is or holds a class is <c>static-state</c>, since an instance lives in one actor's
    /// heap, and so is one that is or holds an interface's type, a function type or a type parameter, read by its written type
    /// (<see cref="MayHoldClass"/>); one that is or holds what <see cref="Unshared"/> names is <c>not supported</c>, and so is a union
    /// whose cases after the first are no value of a field but a failure (O2).
    /// </summary>
    private void JudgeStaticFieldType(StaticFieldSymbol s)
    {
        var held = new HashSet<ClassSymbol>();
        ClassesHeld(s.Type, held, []);
        if (Types.IsError(s.Type))
        {
            s.Refused = true;
        }
        else if (Types.IsVoid(s.Type))
        {
            Report(ErrorIds.Syntax, s.Line, "`void` is no type of a field (F4)");
            s.Refused = true;
        }
        else if (held.Count > 0)
        {
            Report(ErrorIds.StaticState, s.Line, $"the `static` field `{s.Name}` would hold an instance of `{held.First().Name}`, which lives in one actor's heap: a `static` field holds an immutable value no actor owns (K18)");
            s.Refused = true;
        }
        else if (MayHoldClass(s.Type))
        {
            Report(ErrorIds.StaticState, s.Line, $"the `static` field `{s.Name}` is of type `{s.Type}`, which may hold a class instance whatever the program puts there: a `static` field is read by its written type (K18)");
            s.Refused = true;
        }
        else if (Holds(s.Type, Unshared, []))
        {
            NotSupported(s.Line, $"a `static` field of type `{s.Type}`, which is or holds a handle, a hasher, a builder of texts, a command, a child, an actor's reference, a secret, a pointer, a vector or an atomic (K18)");
            s.Refused = true;
        }
        else if (s.Type is UnionType { Named: null } u && Types.NonNull(u) is null)
        {
            NotSupported(s.Line, $"a `static` field of type `{s.Type}`, a union that no declaration names, whose cases after the first are failures (K18, O2)");
            s.Refused = true;
        }
    }

    /// <summary>
    /// K18: whether the type is one whose value no <c>static</c> field holds in the build: a value of the system or of one actor, a
    /// secret, whose memory is cleared when its last copy goes (H8), which a value of the program's never does, and raw memory.
    /// </summary>
    private static bool Unshared(KurzType type) =>
        type is HandleType or HasherType or TextBuilderType or CommandType or ChildProcessType or ActorType or ParallelViewType or PointerType or CFunctionType or VectorType or AtomicType
        || Types.SecretOf(type) is not null;

    /// <summary> K18: whether a <c>static</c> field's type is or holds an interface's type, a function type or a type parameter, each of
    /// which may hold a class instance whatever the program puts there, as rustc asks <c>Sync</c> of a <c>static</c>'s written type; read
    /// through the items of a list, the keys and values of a map, the cases of a union and the fields of a data value, a class being
    /// <c>static-state</c> itself.
    /// </summary>
    private bool MayHoldClass(KurzType type) => Holds(type, t => t is InterfaceType or FunctionType or TypeParameterType, []);

    /// <summary>
    /// K18, K20, F12: the initial value of each <c>static</c> field, a constant as F12 counts one, in which a <c>static</c> field of any
    /// class, declared above or below, counts as the constant it holds, its own initial value read first, as Rust evaluates a static's
    /// (<see cref="ReadStaticField"/>): the values are read in the order their reads need, and a cycle among them is
    /// <c>static-cycle</c>. An initial value that is no constant is computed at the field's first read (section 4), by the function of
    /// <see cref="StaticFieldSymbol.First"/>, whose body is read with the bodies of the class's methods; a field without one is
    /// <c>field-unassigned</c>, since no type has a default value (K14).
    /// </summary>
    private void CheckStaticFields()
    {
        foreach (var symbol in classDeclared)
        {
            foreach (var s in symbol.StaticFields)
            {
                CheckStaticField(s);
                foreach (var found in staticErrors)
                {
                    Add(found);
                }

                staticErrors.Clear();
            }
        }
    }

    /// <summary>
    /// K20: whether the form of an initial value is one the checker folds where its parts are constants, a conversion of a core type among
    /// them; a value of any other form is computed at the field's first read, with no look at it as a constant.
    /// </summary>
    private static bool MayFold(Expression e) => e switch
    {
        IntegerLiteral or RealLiteral or UnitLiteral or CharLiteral or BoolLiteral or NullLiteral or NameExpression or TypeMemberAccess => true,
        StringLiteral s => s.Segments.All(p => p is not HoleSegment h || MayFold(h.Expression)),
        MemberAccess m => MayFold(m.Target),
        UnaryExpression u => MayFold(u.Operand),
        BinaryExpression b => MayFold(b.Left) && MayFold(b.Right),
        ParenthesizedExpression p => MayFold(p.Inner),
        CallExpression { Callee: NameExpression n, TypeArguments.Count: 0, Within: null } c => Types.ByName.ContainsKey(n.Name) && c.Arguments.All(a => MayFold(a.Value)),
        _ => false,
    };

    /// <summary>K20: the field's initial value is no constant, so that the function of <see cref="StaticFieldSymbol.First"/> computes it.</summary>
    private void ComputeAtFirstRead(StaticFieldSymbol s)
    {
        var d = s.Declaration;
        if (s.Owner.IsGeneric)
        {
            NotSupported(d.Value!.Line, $"the initial value of the `static` field `{s.Name}` of the generic class `{s.Owner.Name}`, which is no constant (K18, T19)");
            s.Refused = true;
            return;
        }

        var declaration = new FunctionDeclaration(d.Line, (d.Modifiers & (Modifiers.Pub | Modifiers.Internal)) | Modifiers.Static, d.Type!, s.Name, [], [], d.Value, null);
        s.First = new FunctionSymbol(s.Name, declaration) { Owner = s.Owner, ReturnType = s.Type };
        model.RecordFunction(declaration, s.First);
    }

    /// <summary>
    /// K18, K20: the initial value of one <c>static</c> field, read once, at the top level of the file or from the initial value of
    /// another field that reads it; the place the reading of that other value stands at is kept and given back. All it finds goes
    /// to <c>staticErrors</c>, since the value of the other field, and the errors with it, may be read once more as the body of a function.
    /// </summary>
    private void CheckStaticField(StaticFieldSymbol s)
    {
        if (s.Refused || s.Value is not null || s.First is not null || readingStatics.Contains(s))
        {
            return;
        }

        Push();
        CheckInitialValue(s);
        staticErrors.AddRange(Pop(commit: false));
    }

    private void CheckInitialValue(StaticFieldSymbol s)
    {
        if (s.Declaration.Value is not { } value)
        {
            Report(ErrorIds.FieldUnassigned, s.Line, $"the `static` field `{s.Name}` takes no value: it has no `=`, and no constructor assigns a `static` field (K14, K18)");
            s.Refused = true;
            return;
        }

        if (!MayFold(value))
        {
            ComputeAtFirstRead(s);
            return;
        }

        var outer = (frame, typeContext, inElseArm, loopSource, realKeepsOwnType, rawDepth, readingConstant, stateRead, initializing);
        frame = new Frame { IsTopLevel = true, ReturnType = Types.Void, Line = s.Line, Class = s.Owner, Static = true };
        (typeContext, inElseArm, loopSource, realKeepsOwnType, rawDepth) = (null, false, null, false, 0);
        (readingConstant, stateRead, initializing) = (true, false, s);
        readingStatics.Add(s);
        Push();
        var t = CheckExpression(value, s.Declaration.Type is null ? null : s.Type);
        var found = Pop(commit: false);
        readingStatics.RemoveAt(readingStatics.Count - 1);
        (frame, typeContext, inElseArm, loopSource, realKeepsOwnType, rawDepth, readingConstant, stateRead, initializing) = outer;
        if (!t.IsError && (t.Constant is null || t.Type is UnionType))
        {
            Dropped(found); // the value, another field's of a nullable type among them, is read as the body of the function
            ComputeAtFirstRead(s);
            return;
        }

        staticErrors.AddRange(found);
        if (t.IsError)
        {
            s.Refused = true; // E1: refused inside its value, a cycle it stands in among it (K20)
            return;
        }
        if (s.Declaration.Type is null)
        {
            s.Type = t.Type;
            JudgeStaticFieldType(s);
            if (s.Refused)
            {
                return;
            }
        }

        if (!Types.Assignable(t.Type, s.Type))
        {
            ReportMismatch(t.Type, s.Type, value.Line, $"{Types.A(t.Type)} where {Types.A(s.Type)} is required");
            s.Refused = true;
        }
        else
        {
            s.Value = AsField(t.Constant!, s.Type); // T7: the constant of another `static` field widens to the field's type
            s.Case = s.Type is UnionType ? t.Type : null;
        }
    }

    /// <summary>
    /// K20: a cycle of initial values, each reading the next and the last reading the first, reported once, at the field of the cycle
    /// that stands first in the file, its message naming the fields from there in the order they read each other; every field of the
    /// cycle is refused, so that it and a field that reads it carry nothing more (E1). It goes to <c>staticErrors</c>, as all that
    /// <see cref="CheckStaticField"/> finds.
    /// </summary>
    private void ReportStaticCycle(List<StaticFieldSymbol> cycle)
    {
        var first = cycle.IndexOf(cycle.MinBy(f => f.Line)!);
        var names = cycle.Skip(first).Concat(cycle.Take(first)).Select(f => $"`{f.Owner.Name}.{f.Name}`").ToList();
        var path = string.Concat(names.Skip(1).Select((name, i) => i == 0 ? $" reads {name}" : $", which reads {name}"));
        var text = names.Count == 1 ? $"{names[0]} reads {names[0]}" : $"{names[0]}{path}, which reads {names[0]}";
        staticErrors.Add(Diagnostic.Error(ErrorIds.StaticCycle, cycle[first].Line, $"{text}: the initial values of `static` fields read each other in a cycle (K20)"));
        foreach (var field in cycle)
        {
            field.Refused = true;
        }
    }

    /// <summary>
    /// K6, K7, K18: a field in the body or a <c>static</c> member of a class in a chain, one with a base or with classes derived from
    /// it, is <c>not supported</c>, at the first such member of the class: how a derived class sees a field of the base without
    /// <c>pub</c>, where its construction gives the base's fields of the body their defaults, and how it names the base's
    /// <c>static</c> members, the meaning section 4 assumes from C#, the checker and the emitter do not read.
    /// </summary>
    private void RefuseChainMembers()
    {
        foreach (var symbol in classDeclared.Where(c => c.Base is not null || c.Derived))
        {
            var member = (symbol.Declaration.Members ?? []).FirstOrDefault(m => m is FieldDeclaration || (m is FunctionDeclaration f && (f.Modifiers & Modifiers.Static) != 0));
            if (member is not null)
            {
                NotSupported(member.Line, $"a field in the body or a `static` member of `{symbol.Name}`, a class with a base or with classes derived from it (K6, K7, K18)");
            }
        }
    }

    /// <summary> K6, K10: the base class a class names after <c>:</c>, resolved before the class, with the part of the declaration that names
    /// it; null where it names none; and the interfaces it names there, in their order (K6, K7). What the checker does not read there is
    /// <c>not supported</c>: a type that is neither a class nor an interface, a second class, a class that is its own base, a class after an
    /// interface, where K7 names the base class first, and an interface named twice; arguments after an interface are <c>syntax</c>, as after
    /// an actor's name.
    /// </summary>
    private BaseSpecifier? ResolveClassBase(ClassSymbol symbol)
    {
        BaseSpecifier? taken = null;
        foreach (var b in symbol.Declaration.Bases)
        {
            if (b.Type is NamedType { TypeArguments.Count: 0 } namedFace && interfaces.TryGetValue(namedFace.Name, out var face))
            {
                if (b.Arguments is not null)
                {
                    Report(ErrorIds.Syntax, b.Line, $"arguments after the interface `{face.Name}`, which has no constructor to take them, are text no rule gives a meaning (K10, E4)");
                }
                else if (symbol.Interfaces.Contains(face))
                {
                    NotSupported(b.Line, $"the interface `{face.Name}` named twice after `:` (K6)");
                }
                else
                {
                    symbol.Interfaces.Add(face);
                }

                continue;
            }

            if (b.Type is NamedType { Name: var name } && classes.TryGetValue(name, out var chained) && !chained.IsActor && (chained.IsGeneric || symbol.IsGeneric))
            {
                // T19 with K6: a chain of a generic class, which no answer reaches, refused by its form (assumed: the build's reading)
                NotSupported(b.Line, chained.IsGeneric ? $"the generic class `{name}` as a base (K6, T19)" : $"a base class of the generic class `{symbol.Name}` (K6, T19)");
                continue;
            }

            if (b.Type is not NamedType { TypeArguments.Count: 0 } named || !classes.TryGetValue(named.Name, out var baseSymbol))
            {
                var type = Resolve(b.Type); // a name that is no type is `unknown-name` there (V10), and an interface the checker does not read was said `not supported` at its declaration
                if (!Types.IsError(type))
                {
                    NotSupported(b.Line, $"`{type}` after `:`, where a class names its base class and its interfaces (K6, K7)");
                }

                continue;
            }

            if (!IsOwn(baseSymbol))
            {
                // W1 with K6: `std/`'s checker judged the class with no class derived from it, so the refusals of a class in a chain did not
                // run on it, and its symbol is `std/`'s own, which the file's reading leaves as it is
                NotSupported(b.Line, $"`{named.Name}` after `:`, a class of `std/` the prelude brings into the file (K6, W1)");
                continue;
            }

            if (baseSymbol.IsActor)
            {
                Report(ErrorIds.Syntax, b.Line, $"the actor `{named.Name}` after `:`, which no class derives from, is text no rule gives a meaning (U1, E4)");
                continue;
            }

            if (symbol.Interfaces.Count > 0)
            {
                NotSupported(b.Line, $"the base class `{named.Name}` after an interface, where a class names its base class first (K7)");
                continue;
            }

            if (taken is not null)
            {
                NotSupported(b.Line, $"a second base class, `{named.Name}`, where a class inherits from one class (K6)");
                continue;
            }

            taken = b;
            if (classesResolving.Contains(baseSymbol))
            {
                NotSupported(b.Line, $"the base `{named.Name}`, which closes a cycle of bases (K6)");
                return null;
            }

            ResolveClass(baseSymbol);
            symbol.Base = baseSymbol;
            baseSymbol.Derived = true;
        }

        return taken;
    }

    /// <summary>
    /// K7, F1: the parameter and result types of each method. A method takes no <c>mut</c> marker, which is for values (K9, M5): one
    /// written is text no rule gives a meaning (E4), and so is <c>naked</c> before a method (R12). Two methods of one name with the same
    /// parameters are <c>duplicate-function</c>, as two functions are (F12).
    /// </summary>
    private void ResolveMethods()
    {
        foreach (var face in interfaceDeclared)
        {
            foreach (var method in face.Methods)
            {
                ResolveTypes(method, method.Declaration!);
            }

            for (var i = 1; i < face.Methods.Count; i++)
            {
                var later = face.Methods[i];
                if (face.Methods.Take(i).Any(earlier => earlier.Name == later.Name && SameParameters(earlier, later)))
                {
                    Report(ErrorIds.DuplicateFunction, later.Line, $"`{face.Name}` has a method `{later.Name}` with these parameter types already (F12)");
                }
            }
        }

        foreach (var symbol in classDeclared)
        {
            foreach (var method in symbol.Methods.Values.SelectMany(list => list))
            {
                var d = method.Declaration!;
                if ((d.Modifiers & Modifiers.Mut) != 0)
                {
                    Report(ErrorIds.Syntax, d.Line, d.Property
                        ? "a property takes no `mut` marker: it has no setter, and its body assigns the `mut` fields of its instance without one (K7, K9; E4)"
                        : $"a method of a class takes no `mut` marker: it assigns the `mut` fields of its instance without one (K9, M5; E4)");
                }

                if ((d.Modifiers & Modifiers.Naked) != 0)
                {
                    Report(ErrorIds.Syntax, d.Line, "`naked` stands before a function at the top level of a file alone (R12; E4)");
                }

                typeContext = NamedIn(symbol, method) is { Count: > 0 } named ? named : null; // T19: the class's and the method's own
                foreach (var (p, parameter) in d.TypeParameters.Zip(method.TypeParameters))
                {
                    ResolveLimits(p, parameter);
                }

                ResolveTypes(method, d);
                typeContext = null;
                if (method.IsProperty && (Types.IsVoid(method.ReturnType) || method.ReturnType is UnionType { Named: null } u && Types.NonNull(u) is null))
                {
                    // K7: a read gives a value; a `void` success (O10) and cases beside the success (O2) are section 14's, open
                    NotSupported(d.Line, "a property of `void` or of a type that lists cases beside its success (K7, O2, O10)");
                }
            }

            foreach (var list in symbol.Methods.Values.Where(list => !list.Any(f => f.IsProperty))) // a property's name: `redeclared` above
            {
                for (var i = 1; i < list.Count; i++)
                {
                    if (list.Take(i).Any(earlier => SameParameters(earlier, list[i])))
                    {
                        Report(ErrorIds.DuplicateFunction, list[i].Line, $"`{symbol.Name}` has a method `{list[i].Name}` with these parameter types already (F12)");
                    }
                }
            }
        }

        foreach (var symbol in classDeclared.Where(c => c.IsGeneric))
        {
            symbol.Refill(); // T19: an instance named before the class's fields and methods were resolved takes them now
        }

        foreach (var symbol in classDeclared)
        {
            foreach (var method in symbol.Methods.Values.SelectMany(list => list))
            {
                CheckOverride(symbol, method);
            }

            foreach (var field in symbol.Fields.Skip(symbol.Base?.Fields.Count ?? 0))
            {
                HidesProperty(symbol, field.Name, false, field.Line); // K7: a field of the class's own, its bases' fields coming first (K6)
            }
        }

        foreach (var symbol in classDeclared)
        {
            if (symbol.IsActor)
            {
                CheckGenericMessages(symbol); // U1: before the interface's errors
            }

            CheckImplementations(symbol);
            if (symbol.IsActor)
            {
                CheckActorInterfaces(symbol); // U1, U12: what crosses through each interface the actor implements
            }
        }

        CheckTakenContracts(); // I4: once every method has the methods it implements and overrides
    }

    /// <summary> K7: each method of each interface a class names has a <c>pub</c> method of the same name, parameter types in their order and
    /// return type, the class's own or one it inherits; one the class declares without <c>pub</c> is <c>interface-method-private</c> at the
    /// method, and none, an inherited one without <c>pub</c> not counting, is <c>missing-member</c> at the class. <c>mut</c> is part of the
    /// signature: a method whose <c>mut</c> parameters are not the interface method's implements nothing, and the class is
    /// <c>missing-member</c> (against <c>mut</c> ignored, under which a call through the interface passes a value where the method takes a
    /// place, M7), and so is <c>move</c>, under which the method takes what its caller holds on to (U12, issue K1004). A property is no method
    /// and implements none, its own or inherited, as a call of its name calls the value it gives (K7).
    /// </summary>
    private void CheckImplementations(ClassSymbol symbol)
    {
        foreach (var face in symbol.Interfaces)
        {
            // §4 with K21: the methods of an `impl` block implement its interface alone, and the interface of one the class's own methods
            var block = implBlocks.GetValueOrDefault((symbol, face));
            if (block is not null && symbol.Methods.Values.SelectMany(list => list).FirstOrDefault(x => ReferenceEquals(x.ImplFace, face)
                && !Types.IsError(x.ReturnType) && x.Parameters.All(p => !Types.IsError(p.Type))
                && !face.Methods.Any(m => m.Name == x.Name && (Types.IsError(m.ReturnType) || m.Parameters.Any(p => Types.IsError(p.Type)) // the signature carries its own error (E1)
                    || (SameParameters(x, m) && SameWords(x, m) && Types.Same(x.ReturnType, m.ReturnType))))) is { } extra)
            {
                NotSupported(extra.Line, $"`{extra.Name}` of the `impl` block of `{face.Name}` for `{symbol.Name}`, whose signature no method of `{face.Name}` has (§4, K21)");
                continue;
            }

            foreach (var m in face.Methods)
            {
                if (Types.IsError(m.ReturnType) || m.Parameters.Any(p => Types.IsError(p.Type)))
                {
                    continue; // the signature carries its own error (E1)
                }

                var candidates = symbol.Chain.SelectMany(c => c.Methods.TryGetValue(m.Name, out var list) ? list : [])
                    .Where(x => ReferenceEquals(x.ImplFace, block is null ? null : face))
                    .Where(x => !x.IsProperty && !x.IsStatic && SameParameters(x, m) && SameWords(x, m) && x.TypeParameters.Count == 0 && Types.Same(x.ReturnType, m.ReturnType)).ToList();
                var own = candidates.FirstOrDefault(x => ReferenceEquals(x.Owner, symbol));
                var found = own ?? candidates.FirstOrDefault(x => (x.Declaration!.Modifiers & Modifiers.Pub) != 0);
                if (own is not null && (own.Declaration!.Modifiers & Modifiers.Pub) == 0)
                {
                    Report(ErrorIds.InterfaceMethodPrivate, own.Line, $"`{own.Name}` implements the method of `{face.Name}` and has no `pub`: a method that implements one of an interface is written `pub` (K7)");
                    continue;
                }

                if (found is null)
                {
                    var signature = $"{m.ReturnType} {m.Name}({string.Join(", ", m.Parameters.Select(p => (p.Mut ? "mut " : p.Move ? "move " : "") + p.Type))})";
                    if (block is not null)
                    {
                        NotSupported(block.Line, $"the `impl` block of `{face.Name}` for `{symbol.Name}` without a `pub` method `{signature}`, where the build reads one that holds every method of the interface (§4, K21)");
                        continue;
                    }

                    Report(ErrorIds.MissingMember, symbol.Line, $"`{symbol.Name}` names `{face.Name}` and has no `pub` method `{signature}`, its own or inherited (K7)");
                    continue;
                }

                if (own is not null)
                {
                    RefuseAddedRequires(own.Declaration!, $"implements the method of `{face.Name}`");
                    model.RecordInherits(own, m); // I4: the method checks the interface's clauses where it runs
                }
                else
                {
                    inheritedImplementations.Add((symbol, face, m, found)); // I4: judged once every class's methods have their sources
                }
            }
        }
    }

    /// <summary>
    /// K7 with M7 and U12: whether the two methods mark the same parameters <c>mut</c> and <c>move</c>, words that say how the call passes the
    /// argument and so are part of the signature of an interface's method and of one that is overridden (issue K1004).
    /// </summary>
    internal static bool SameWords(FunctionSymbol a, FunctionSymbol b) => a.Parameters.Zip(b.Parameters).All(p => p.First.Mut == p.Second.Mut && p.First.Move == p.Second.Move);

    /// <summary>
    /// K7 <i>(assumed)</i>: a property has no override (section 14: open), so a member of a derived class with the name of a property of a
    /// base that the class sees (F9), a field or a method whatever its parameters, is <c>hides-member</c>, as a method of a property's name
    /// is no overload of it in one class (V9); so is a property with the name of a method of a base that the class sees.
    /// </summary>
    private bool HidesProperty(ClassSymbol symbol, string name, bool isProperty, int line)
    {
        if (symbol.Base?.Chain.FirstOrDefault(c => c.Methods.TryGetValue(name, out var list) && list.Any(m => SeenByDerived(m, symbol))) is not { } b)
        {
            return false;
        }

        var ofProperty = b.Methods[name].Any(f => f.IsProperty);
        if (!ofProperty && !isProperty)
        {
            return false;
        }

        Report(ErrorIds.HidesMember, line, ofProperty
            ? $"`{name}` has the name of a property of `{b.Name}`: a derived class gives no member of its own the name of a property it inherits (K7)"
            : $"`{name}` is a property, and `{b.Name}` has a method of this name: a derived class gives no property the name of a method it inherits (K7)");
        return true;
    }

    /// <summary> K7: a method with the name and the parameter types, in order, of a method of a base class that the class can see, the
    /// nearest such, is marked <c>override</c>, and that method <c>virtual</c> or <c>override</c>; without the mark it is
    /// <c>hides-member</c>. <c>override</c> where no such method is, or where it carries neither mark, is <c>override-without-virtual</c>,
    /// and an override whose return type differs is <c>override-return-type</c>. The class sees a base method with <c>pub</c> or
    /// <c>prot</c>, and one marked <c>internal</c> where its folder declared the base (F9); a base method the class cannot see, a private
    /// one, is hidden by nothing (F9). An override is as visible as it writes, whatever the method it overrides writes: one without
    /// <c>pub</c> is private to its class, which a call through the base reaches and a call on the derived type outside it is refused (F9).
    /// The checker does not read <c>virtual</c> on a private method, which no derived class sees, <c>virtual</c> and <c>override</c> on one
    /// method, or either on a <c>static</c> method, which has no instance to dispatch on, as C# refuses it (CS0112): <c>not supported</c>. A
    /// <c>static</c> method overrides and hides nothing; in a class with a base or with classes derived from it, the checker refused it
    /// already (<see cref="RefuseChainMembers"/>).
    /// </summary>
    private void CheckOverride(ClassSymbol symbol, FunctionSymbol method)
    {
        var d = method.Declaration!;
        var marks = d.Modifiers & (Modifiers.Virtual | Modifiers.Override);
        if (method.IsStatic)
        {
            if (marks != 0 && symbol.Base is null && !symbol.Derived)
            {
                NotSupported(d.Line, $"`{((marks & Modifiers.Virtual) != 0 ? "virtual" : "override")}` on a `static` method, which has no instance to dispatch on (K7)");
            }

            return;
        }

        var visibility = d.Modifiers & (Modifiers.Pub | Modifiers.Prot | Modifiers.Internal);
        if (marks == (Modifiers.Virtual | Modifiers.Override) || (marks == Modifiers.Virtual && visibility == 0))
        {
            NotSupported(d.Line, marks == (Modifiers.Virtual | Modifiers.Override) ? "`virtual` and `override` on one method (K7)" : "`virtual` on a private method, which no derived class sees (K7, F9)");
            return;
        }

        if (HidesProperty(symbol, method.Name, method.IsProperty, d.Line))
        {
            return;
        }

        var overridden = symbol.Base?.Chain
            .Select(c => c.Methods.TryGetValue(method.Name, out var list) ? list.FirstOrDefault(m => SameParameters(m, method) && SeenByDerived(m, symbol)) : null)
            .FirstOrDefault(m => m is not null);
        method.Overridden = JudgeOverride(method, overridden, $"class of `{symbol.Name}`", "K7");
    }

    /// <summary>
    /// K7, D16: what the marks of a method of a derived type say against the method of a base it would override, the nearest one with its
    /// name and parameter types that the type sees: without <c>override</c> such a method is <c>hides-member</c>; with it, no such method,
    /// one marked neither <c>virtual</c> nor <c>override</c>, or one that marks other parameters <c>mut</c> or <c>move</c>, under which a call
    /// through the base passes an argument another way than the method takes it (issue K1004), is <c>override-without-virtual</c>, and another
    /// return type <c>override-return-type</c>. The method it overrides, or null where it overrides none or was refused.
    /// </summary>
    private FunctionSymbol? JudgeOverride(FunctionSymbol method, FunctionSymbol? overridden, string bases, string rules)
    {
        var d = method.Declaration!;
        if ((d.Modifiers & Modifiers.Override) == 0)
        {
            if (overridden is not null)
            {
                Report(ErrorIds.HidesMember, d.Line, $"`{method.Name}` has the name and the parameter types of a method of `{OwnerName(overridden)}`: an override is marked `override`, and the method it overrides `virtual` ({rules})");
            }

            return null;
        }

        if (overridden is null || !overridden.IsVirtual)
        {
            Report(ErrorIds.OverrideWithoutVirtual, d.Line, overridden is null
                ? $"`{method.Name}` overrides nothing: no base {bases} has a method of this name and these parameter types that it sees ({rules})"
                : $"`{method.Name}` of `{OwnerName(overridden)}` is marked neither `virtual` nor `override`, so nothing overrides it ({rules})");
            return null;
        }

        if (!Types.IsError(method.ReturnType) && !Types.IsError(overridden.ReturnType) && !Types.Same(method.ReturnType, overridden.ReturnType))
        {
            if (!Types.HasConditions(method.ReturnType)) // O12: that an override has no condition on a case is said there
            {
                Report(ErrorIds.OverrideReturnType, d.Line, $"`{method.Name}` returns `{method.ReturnType}`, and the method of `{OwnerName(overridden)}` it overrides `{overridden.ReturnType}`: an override has the return type of the method it overrides ({rules})");
            }

            return null;
        }

        if (!SameWords(method, overridden))
        {
            Report(ErrorIds.OverrideWithoutVirtual, d.Line, $"`{method.Name}` marks other parameters `mut` or `move` than the method of `{OwnerName(overridden)}`, so it overrides nothing ({rules}, M7, U12)");
            return null;
        }

        RefuseAddedRequires(d, $"overrides the method of `{OwnerName(overridden)}`");
        return overridden;
    }

    /// <summary>The name of the class or the data type whose method this is.</summary>
    private static string OwnerName(FunctionSymbol method) => method.Owner?.Name ?? method.DataOwner?.Name ?? method.UnionOwner!.Name;

    /// <summary>F9: whether <paramref name="derived"/>, a class derived from the class of <paramref name="method"/>, sees it: with <c>pub</c> or <c>prot</c>, or <c>internal</c> in its folder.</summary>
    private bool SeenByDerived(FunctionSymbol method, ClassSymbol derived) =>
        (method.Declaration!.Modifiers & (Modifiers.Pub | Modifiers.Prot)) != 0
        || ((method.Declaration.Modifiers & Modifiers.Internal) != 0 && IsOwn(method.Owner!) && Folders.Of(method.Owner!.Name) == Folders.Of(derived.Name));

    /// <summary>
    /// F12, D11: the default of a parameter of a primary constructor is a constant expression, as a parameter's is. K10, K11, K17: the
    /// explicit form's arguments of the base are a construction of the base over the class's parameters, and a parameter with a base
    /// field's name and type is what the base receives for that field, else <c>base-field-clash</c>.
    /// </summary>
    private void CheckClassDefaults()
    {
        foreach (var symbol in classDeclared)
        {
            frame = new Frame { IsTopLevel = true, ReturnType = Types.Void, Line = symbol.Line, TypeParameters = symbol.TypeParameters };
            foreach (var slot in symbol.Constructor.Where(s => ReferenceEquals(s.Owner, symbol)))
            {
                if (slot.Declaration.Default is not null)
                {
                    CheckDefault(slot.Declaration.Default, slot.Field.Type, slot.Declaration.Line);
                }
            }

            if (symbol.BaseCall is { } call && symbol.Base is { } b)
            {
                frame = new Frame { ReturnType = Types.Void, Line = symbol.Line, Reserved = ReservedAt(symbol.Line) };
                foreach (var slot in symbol.Constructor)
                {
                    DeclareParameter(slot.Declaration.Name, slot.Field.Type, false, slot.Declaration.Line, slot.Declaration);
                }

                if (!CheckClassConstruction(b, call, null).IsError && !PlainCallWords(call))
                {
                    var info = model.CallOf(call);
                    var binding = info.Binding;
                    foreach (var slot in symbol.Constructor.Where(s => b.Fields.Contains(s.Field)))
                    {
                        // K11, K17: the parameter is the base's field, so the base receives it for that field; a constructor of the base's
                        // body receives no field, which its body or the constructor it calls assigns (K14)
                        var place = info.Constructor is null ? b.Constructor.FindIndex(s => ReferenceEquals(s.Field, slot.Field)) : -1;
                        var argument = binding.Select((j, i) => (j, i)).Where(x => x.j == place && place >= 0).Select(x => call.Arguments[x.i]).FirstOrDefault();
                        if (argument is null || argument.Word == ArgumentWord.Copy || Unwrap(argument.Value) is not NameExpression n || n.Name != slot.Declaration.Name)
                        {
                            Report(ErrorIds.BaseFieldClash, slot.Declaration.Line, $"`{slot.Declaration.Name}` has the name and the type of the field of the base `{b.Name}`, and the base receives {(argument is null ? "nothing" : "something else")} for it, so the field would hold another value than the parameter (K11, K17)");
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// K7: the default of each field of a class body, in declaration order, which may be any expression: it reads the fields of the
    /// primary constructor and the fields declared above it through the instance being built, and functions outside the class, as C#
    /// reads a field's initializer before the constructor's body; a field below it, a method of the class and <c>this</c> are no names
    /// there (V10).
    /// </summary>
    private void CheckFieldDefaults()
    {
        foreach (var symbol in classDeclared)
        {
            VariableSymbol? receiver = null;
            foreach (var field in symbol.Fields.Where(f => f.Body?.Value is not null))
            {
                receiver ??= new VariableSymbol("this", new ClassType(symbol), false, VariableKind.Parameter, symbol.Line) { Read = true };
                frame = new Frame { ReturnType = Types.Void, Line = field.Line, Reserved = ReservedAt(field.Line), Class = symbol, Initializing = field, TypeParameters = symbol.TypeParameters };
                frame.Scope.Variables[receiver.Name] = receiver;
                var value = field.Body!.Value!;
                var t = CheckExpression(value, field.Type, keepCases: Types.KeepsCases(field.Type));
                if (t.IsError || Types.IsError(field.Type))
                {
                    continue;
                }

                if (Types.IsVoid(t.Type))
                {
                    Report(ErrorIds.Syntax, value.Line, "a call with a `void` success used as a value (O10)");
                }
                else if (!Types.Assignable(t.Type, field.Type))
                {
                    ReportMismatch(t.Type, field.Type, value.Line, $"{Types.A(t.Type)} where {Types.A(field.Type)} is required");
                }
            }

            if (receiver is not null)
            {
                model.RecordFieldsThis(symbol, receiver);
            }
        }
    }

    /// <summary> F12, D11: the default of a parameter of a method, <c>static</c> or not, is a constant expression that fits the parameter,
    /// read with the members of its class in sight, as C# reads it: a field, a <c>static</c> field or a method of the class named there, or
    /// <c>this</c>, is no constant, so it is <c>default-not-constant</c>, as C# gives CS1736, and a field of an instance in a <c>static</c>
    /// method's default is the <c>static-mismatch</c> of K19, as in its body.
    /// </summary>
    private void CheckMethodDefaults()
    {
        foreach (var symbol in classDeclared)
        {
            foreach (var method in symbol.Methods.Values.SelectMany(list => list))
            {
                frame = new Frame { IsTopLevel = true, ReturnType = Types.Void, Line = method.Line, Class = symbol, Static = method.IsStatic, TypeParameters = NamedIn(symbol, method) };
                if (!method.IsStatic)
                {
                    // K7: the members of the instance are read through `this`, as in the body, so that a read of one types and is no constant
                    var receiver = new VariableSymbol("this", new ClassType(symbol), false, VariableKind.Parameter, method.Line) { Read = true };
                    frame.Scope.Variables[receiver.Name] = receiver;
                }

                foreach (var (p, parameter) in method.Declaration!.Parameters.Zip(method.Parameters))
                {
                    if (p.Default is not null)
                    {
                        CheckDefault(p.Default, parameter.Type, p.Line);
                    }
                }
            }
        }
    }

    /// <summary>K7: the body of each method, one with type parameters of its own as a generic function's (section 4, T19, T33).</summary>
    private void CheckMethodBodies()
    {
        foreach (var s in classDeclared.SelectMany(c => c.StaticFields).Where(s => s.First is not null))
        {
            CheckMethodBody(s.First!); // K20: the initial value a first read computes
        }
        foreach (var method in classDeclared.SelectMany(c => c.Methods.Values.SelectMany(list => list)))
        {
            if (method.IsGeneric)
            {
                CheckGeneric(method);
            }
            else
            {
                CheckMethodBody(method);
            }
        }
    }

    /// <summary>T19: the type parameters a method's signature and body name: its class's and its own.</summary>
    private static List<TypeParameterSymbol> NamedIn(ClassSymbol symbol, FunctionSymbol method) =>
        method.IsGeneric ? [.. symbol.TypeParameters, .. method.TypeParameters] : symbol.TypeParameters;

    /// <summary>K7: the body of a method, with its instance as the variable <c>this</c>, through which its fields and methods are read by their names.</summary>
    private void CheckMethodBody(FunctionSymbol method)
    {
        var symbol = method.Owner!;
        var d = method.Declaration!;
        var impl = method.ImplFace is { } face ? (symbol, face) : ((ClassSymbol, InterfaceSymbol)?)null;
        frame = new Frame
        {
            ReturnType = method.ReturnType, Line = d.Line, Reserved = ReservedAt(d.Line), Class = impl is null ? symbol : null, Method = d, Impl = impl, Static = method.IsStatic,
            TypeParameters = NamedIn(symbol, method), Copy = copies.GetValueOrDefault(method),
        };
        if (!method.IsStatic)
        {
            var receiver = new VariableSymbol("this", new ClassType(symbol), false, VariableKind.Parameter, d.Line) { Read = true };
            if (impl is null)
            {
                frame.Scope.Variables[receiver.Name] = receiver; // §4 with K21: a method of an `impl` block takes the instance and reads none in the build (CheckThis)
            }

            model.RecordThis(method, receiver);
        }

        foreach (var (p, node) in method.Parameters.Zip(d.Parameters))
        {
            DeclareParameter(p.Name, p.Type, p.Mut, p.Line, node, p.Move);
        }

        ViewParameters(method);
        var shown = frame.Known;
        if (symbol.IsActor && d.When is { } when)
        {
            // U67: read once the parameters are declared, before the contracts; what it shows holds in the body, which runs in one
            // turn with it, as after an `if` (N3), and not in the contracts, each clause of which is read by itself: an `ensures`
            // is asked once the body has changed what the condition read
            var calls = callsRun;
            CheckCondition(when.Condition);
            shown = shown.Union(ConditionTests(when.Condition, calls).True);
        }

        CheckContracts(method, d); // I1 to I4
        frame.Known = shown;
        if (d.ExpressionBody is not null)
        {
            CheckExpressionBody(d.ExpressionBody, method.ReturnType, d.Line);
        }
        else if (d.BlockBody is not null)
        {
            var flow = CheckBlock(d.BlockBody);
            if (flow == Flow.Completes && !SuccessIsVoid(method.ReturnType) && !Types.IsError(method.ReturnType))
            {
                Report(ErrorIds.MissingReturn, d.Line, $"the end of `{d.Name}` can be reached without a `return` (F3)");
            }
        }
        else
        {
            Report(ErrorIds.Syntax, d.Line, "a method of a class has a body (K7, F2)");
        }

        ReportUnused(frame.Scope);
    }

    // ---- names inside a class ----------------------------------------------------------------------

    /// <summary>The class whose method is being checked, through the lambdas around the place; null outside a method.</summary>
    private ClassSymbol? CurrentClass()
    {
        for (var f = frame; f is not null; f = f.Outer)
        {
            if (f.Class is not null)
            {
                return f.Class;
            }
        }

        return null;
    }

    /// <summary>
    /// K7: whether the code being checked stands in a <c>static</c> method of its class, in the initial value of a <c>static</c>
    /// field, or in the arguments of a constructor's <c>: this(...)</c> or <c>: base(...)</c> (K14), where no instance is.
    /// </summary>
    private bool InStaticMember()
    {
        for (var f = frame; f is not null; f = f.Outer)
        {
            if (f.Class is not null)
            {
                return f.Static;
            }
        }

        return false;
    }

    /// <summary> K7, K19, K14: why no instance is where the code being checked stands, the text that opens its <c>static-mismatch</c>, and
    /// the rules it names: a <c>static</c> member, or the arguments of a constructor's <c>: this(...)</c> or <c>: base(...)</c>, which
    /// read the constructor's parameters while no instance exists yet, as C# names the member in CS0120 (§4).
    /// </summary>
    private (string Why, string Rules) NoInstance()
    {
        for (var f = frame; f is not null; f = f.Outer)
        {
            if (f.Inside is not null)
            {
                return ("a function declared in a block has no instance", "F20, K19");
            }

            if (f.Class is not null)
            {
                return f.Chain is { } chain
                    ? ($"the arguments of `{chain}` read the constructor's parameters, and no instance exists yet", "K14")
                    : ("a `static` member has no instance", "K7, K19");
            }
        }

        return ("a `static` member has no instance", "K7, K19");
    }

    /// <summary>
    /// K7: inside a method of the instance, a name that is a field of its class, read through <c>this</c>; a lambda that reads it captures
    /// <c>this</c> (F15). A <c>static</c> member has no instance, so none is found there (<see cref="InstanceFieldInStatic"/>). In a
    /// field's default only the fields declared above it are names (V10).
    /// </summary>
    private FieldSymbol? ImplicitField(string name) =>
        !InStaticMember() && CurrentClass() is { } c && c.Field(name) is { } field && (Initializing() is not { } being || c.Fields.IndexOf(field) < c.Fields.IndexOf(being)) ? field : null;

    /// <summary> K7: whether a name before a member reads a member of the class around the place rather than a name every file sees, as
    /// C#'s lookup of a simple name finds a member of the enclosing type first: a field the place reaches (§4), a <c>static</c> field and,
    /// where the place has an instance, a property of the class. For a name every file sees, <c>Log</c> among them, a property hides it in
    /// a <c>static</c> member too, and in a field's default a field declared after it or a property does, which is <c>unknown-name</c>
    /// there as the name alone is (assumed).
    /// </summary>
    private bool MemberBeforeName(string name) =>
        ImplicitField(name) is not null || CurrentClass()?.StaticField(name) is not null
        || ((!InStaticMember() || IsBuiltInName(name)) && ImplicitPropertyOf(name) is not null)
        || (IsBuiltInName(name) && ((Initializing() is not null && CurrentClass() is { } c && (c.Field(name) is not null || Property(c, name) is not null))));

    /// <summary> K7, W1: the type of its name that a member of the class around the place stands for beside its value, as C# reads a name that is a member and that
    /// member's type both (its specification, "Identical simple names and type names"; design record, section 4): a field or a property whose type, a nullable
    /// one's without its <c>?</c>, is the type the name means where no member has it. <c>P(1)</c> makes a value of it, <paramref name="member"/> being null, and
    /// <c>Mode.Plain</c> is its member where a value of the type has none of that name. The name of the type is given as a name of its own, which no member hides;
    /// null where the member alone is meant.
    /// </summary>
    private NameExpression? AsItsType(Expression e, string? member)
    {
        if (NamedAlone(e) is not { } n || (Lookup(n.Name, capture: false).Variable?.Type ?? (CurrentClass() is { } c
            ? c.Field(n.Name)?.Type ?? c.StaticField(n.Name)?.Type ?? Property(c, n.Name)?.ReturnType : CurrentData()?.Field(n.Name)?.Type)) is not { } held)
        {
            return null;
        }

        var name = n.AsType ?? n.Name;
        var type = Types.NonNull(Types.Read(held)) ?? Types.Read(held);
        var (own, declares) = type switch
        {
            DataType d => (d.Symbol.Declaration.Name, member is not null && (name == "Secret" ? member == "Select" : d.Symbol.Field(member) is null && DeclaresStatic(d.Symbol, member) && !DeclaresOfValue(d.Symbol, member))),
            ClassType k => (k.Symbol.Declaration.Name, member is not null && HasStatic(k.Symbol, member)),
            ActorType a => (a.Symbol.Declaration.Name, member is not null && HasStatic(a.Symbol, member)),
            EnumType v => (v.Symbol.Name, member is not null && (v.Symbol.Values.Contains(member) || member == "From")),
            FlagsType f => (f.Symbol.Name, member is not null && (f.Symbol.Names.Contains(member) || member is "None" or "From")),
            ListType l => (name == "Bytes" && Types.Same(l.Element, Types.Byte) ? name : "List", name == "Bytes" && member is "FromRaw" or "Allocate"),
            MapType => ("Map", false),
            HandleType => (type.Text, member is not null && (IsEmbed(name, member) || FileFunction(name, member) is not null)),
            HasherType => (type.Text, member is not null && HashFunction(name, member) is not null),
            CommandType => (type.Text, member == "New"),
            TextBuilderType => (type.Text, false),
            _ => (null, false),
        };
        return own == name && (member is null || declares) ? new NameExpression(n.Line, name) { At = n.At } : null;
    }

    /// <summary>The name alone that stands at a place of the source, a member of a <c>data</c> type that its method names among them (D16).</summary>
    private static NameExpression? NamedAlone(Expression e) => e as NameExpression ?? (e as MemberAccess)?.ByName;

    /// <summary>K7, F10: the name before written type arguments or behind <c>spawn</c>, where a type alone can stand, so that no field, property or variable of the class hides it; null where it names no type.</summary>
    private NameExpression? AsAnyType(NameExpression n) =>
        (n.AsType ?? n.Name) is var name && (dataTypes.ContainsKey(name) || classes.ContainsKey(name) || name is "List" or "Map") ? new NameExpression(n.Line, name) { At = n.At } : null;

    private static bool HasStatic(ClassSymbol symbol, string member) =>
        symbol.StaticField(member) is not null || (symbol.Name == "Regex" && member == "New") || (MethodsOf(symbol, member) is { Count: > 0 } methods && methods.TrueForAll(f => f.IsStatic));

    /// <summary>K7, K19: inside a <c>static</c> member, a name that is a field of an instance of its class, which is <c>static-mismatch</c>.</summary>
    private bool InstanceFieldInStatic(string name, int line)
    {
        if (!InStaticMember() || CurrentClass()?.Field(name) is null)
        {
            return false;
        }

        var (why, rules) = NoInstance();
        Report(ErrorIds.StaticMismatch, line, $"{why}: `{name}` is a field of an instance of `{CurrentClass()!.Name}` ({rules})");
        return true;
    }

    /// <summary>K19: a method of an instance named through its class, <c>Counter.Next()</c> or <c>Counter.Next</c>.</summary>
    private void InstanceMethodThroughClass(ClassSymbol symbol, string name, int line) =>
        Report(ErrorIds.StaticMismatch, line, Property(symbol, name) is not null
            ? $"`{name}` is a property of an instance of `{symbol.Name}`, not of the class: read it from an instance (K7, K19)"
            : $"`{name}` is a method of an instance of `{symbol.Name}`, not of the class: call it on an instance (K7, K19)");

    /// <summary>K19: a method of an instance named alone, with a call or without one, in a <c>static</c> member, which has no instance.</summary>
    private void InstanceMethodInStatic(string name, int line)
    {
        var (why, rules) = NoInstance();
        Report(ErrorIds.StaticMismatch, line, $"{why}: `{name}` is a {(Property(CurrentClass()!, name) is not null ? "property" : "method")} of an instance of `{CurrentClass()!.Name}` ({rules})");
    }

    /// <summary>K7, K18: inside the class, a name that is one of its <c>static</c> fields.</summary>
    private StaticFieldSymbol? ImplicitStaticField(string name) => CurrentClass()?.StaticField(name);

    /// <summary>
    /// K7: inside a method, the methods of its class of a name a call names alone, its bases' among them (<see cref="MethodsOf"/>), of
    /// the instance and <c>static</c>; a field's default names the <c>static</c> ones alone, as C# refuses an instance member in an
    /// initializer and no <c>static</c> one (V10).
    /// </summary>
    private List<FunctionSymbol>? ImplicitMethods(string name) =>
        CurrentClass() is { } c && MethodsOf(c, name) is { } list
        && (Initializing() is null ? list : list.Where(f => f.IsStatic).ToList()) is { Count: > 0 } reached ? reached : null;

    /// <summary>
    /// K6, K7: the methods of a name a call on an instance of the class picks from (F13): its own, and those of each base up the chain
    /// that no method nearer the class has the parameter types of, so that an override stands for what it overrides; null where the
    /// chain has none.
    /// </summary>
    private static List<FunctionSymbol>? MethodsOf(ClassSymbol symbol, string name) =>
        NearestMethods(symbol.Chain.Select(c => c.Methods), name) is { } found && found.Where(f => f.ImplFace is null).ToList() is { Count: > 0 } own ? own : null; // §4 with K21: a method of an `impl` block is called through its interface alone (ImplNameRead)

    /// <summary>
    /// K7, D16: of the tables of methods of a type and of each base up its chain, in that order, the methods of a name: each one that no
    /// method of a table before it has the parameter types of; null where no table has the name. Two of one table with the same ones are
    /// `duplicate-function`, which the first stands for, or methods of a generic class whose type's arguments alone make them the same: a
    /// call fits both (F13, T19).
    /// </summary>
    private static List<FunctionSymbol>? NearestMethods(IEnumerable<Dictionary<string, List<FunctionSymbol>>> chain, string name)
    {
        List<FunctionSymbol>? found = null;
        foreach (var methods in chain)
        {
            if (!methods.TryGetValue(name, out var list))
            {
                continue;
            }

            var nearer = found?.Count ?? 0;
            foreach (var m in list)
            {
                if (found is null || !found.Where((f, i) => i < nearer || SameParameters(f.Original ?? f, m.Original ?? m)).Any(f => SameParameters(f, m)))
                {
                    (found ??= []).Add(m);
                }
            }
        }

        return found;
    }

    /// <summary>K7: the field of a class body whose default is being read, through the lambdas around the place; null elsewhere.</summary>
    private FieldSymbol? Initializing()
    {
        for (var f = frame; f is not null; f = f.Outer)
        {
            if (f.Class is not null)
            {
                return f.Initializing;
            }
        }

        return null;
    }

    /// <summary>
    /// K7, V10: in a field's default, a field of the class not declared above it, the field itself among them, or a method of the class
    /// is no name, which the report says; false where the name is neither, and for every name outside a default.
    /// </summary>
    private bool OutOfReachInDefault(string name, int line)
    {
        if (Initializing() is not { } being || CurrentClass() is not { } c)
        {
            return false;
        }

        if (c.Field(name) is not null)
        {
            Report(ErrorIds.UnknownName, line, $"`{name}` is not declared above `{being.Name}`: a field's default reads the fields declared above it (K7, V10)");
            return true;
        }

        if (c.Methods.ContainsKey(name))
        {
            Report(ErrorIds.UnknownName, line, $"`{name}` is a method of `{c.Name}`: a field's default reads no method of its instance (K7, V10)");
            return true;
        }

        return false;
    }

    /// <summary>The variable <c>this</c> of the method around the place, read and, from a lambda, captured (F15), but where <paramref name="capture"/> is false, as for the name of a path.</summary>
    private VariableSymbol ThisVariable(bool capture = true)
    {
        var (receiver, _) = Lookup("this", capture);
        return receiver ?? throw new InvalidOperationException("no `this` inside a method");
    }

    /// <summary>K7, V9, D16: inside a method of a class or of a data type, whether a name is a member of its type, which a declaration of the name would hide.</summary>
    private bool IsMemberName(string name) =>
        (CurrentClass() is { } c && (c.Field(name) is not null || c.StaticField(name) is not null || c.Chain.Any(x => x.Methods.ContainsKey(name))))
        || (CurrentImpl() is { } impl && (impl.Class.Field(name) is not null || impl.Class.StaticField(name) is not null || impl.Class.Methods.ContainsKey(name))) // §4 with K21: the class's members, which the method of its `impl` block reads none of
        || (CurrentData() is { } d && (d.Field(name) is not null || BodyDeclares(d, name))) // D16: a data type's fields and methods and its bases', as a class's
        || (CurrentUnion() is { } u && UnionDeclares(u, name)); // D24: a named union's methods

    /// <summary>K7: <c>this</c>, the instance a method was called on; outside a method no <c>this</c> is visible (V10), and a <c>static</c> member has none (K19).</summary>
    private Typed CheckThis(ThisExpression t)
    {
        if (InnerPlaceHere() is { Type: not null })
        {
            Report(ErrorIds.StaticMismatch, t.Line, "a function declared in a block has no `this`: give it a parameter, or write a lambda (F20, K19)");
            return Typed.Error;
        }

        if (checking?.DataField is not null)
        {
            Report(ErrorIds.UnknownName, t.Line, "a field's default reads no `this`: its value is being built (D16, K7, V10)");
            return Typed.Error;
        }

        if (CurrentImpl() is { } impl)
        {
            NotSupported(t.Line, $"`this` in a method of the `impl` block of `{impl.Face.Name}` for `{impl.Class.Name}`, which reads no instance in the build (§4, K21)");
            return Typed.Error;
        }

        if (InStaticData())
        {
            Report(ErrorIds.StaticMismatch, t.Line, "a `static` member has no value, and so no `this`; take the value as a parameter, or leave out `static` (D16, K19)");
            return Typed.Error;
        }

        if (CurrentClass() is null)
        {
            Report(ErrorIds.UnknownName, t.Line, "`this` is the instance inside a method of a class, and no method is around it (K7, V10)");
            return Typed.Error;
        }

        if (InStaticMember())
        {
            var (why, rules) = NoInstance();
            Report(ErrorIds.StaticMismatch, t.Line, $"{why}, and so no `this` ({rules})");
            return Typed.Error;
        }

        if (Initializing() is not null)
        {
            Report(ErrorIds.UnknownName, t.Line, "a field's default reads no `this`: its instance is being built (K7, V10)");
            return Typed.Error;
        }

        if (!InstanceUsable("`this`", t.Line))
        {
            return Typed.Error; // K14
        }

        model.RecordImplicitField(t, ThisVariable(), null);
        return new Typed(ActorThisAsValue(t) ? new ActorType(CurrentClass()!) : new ClassType(CurrentClass()!)); // U10: inside an actor, as a value, its own reference
    }

    /// <summary>
    /// K7, K6: the read-only property of that name of the class or, as C# reads an inherited property, of the nearest base up the chain
    /// that declares a method or a property of the name; null where that class's members of the name are methods, where a field has the
    /// name, or where the chain has none.
    /// </summary>
    private static FunctionSymbol? Property(ClassSymbol symbol, string name) =>
        symbol.Field(name) is not null ? null
        : symbol.Chain.FirstOrDefault(c => c.Methods.ContainsKey(name)) is { } declaring ? declaring.Methods[name].Find(f => f.IsProperty) : null;

    /// <summary> K7: <c>h.Count</c>, a read of a property, the call of its method that takes no arguments (section 4), recorded as that call
    /// with the read as its callee; its body runs at every read, so no test of an earlier read narrows it (N9). A property without
    /// <c>pub</c> read from outside its class is <c>not-visible</c> (F9).
    /// </summary>
    private Typed ReadProperty(MemberAccess m, ClassType owner, FunctionSymbol property)
    {
        if (!Visible(property))
        {
            Report(ErrorIds.NotVisible, m.Line, Hidden(property.Name, owner.Symbol, (property.Declaration!.Modifiers & Modifiers.Internal) != 0, "a property"));
            return Typed.Error;
        }

        var call = new CallExpression(m.Line, m, [], []);
        var typed = StrongRead(ResolveCall([property], call, null, out _, CallKind.Method));
        CallRan(); // N9: the body can assign a `mut` field through another reference (K2) and free the target of a `weak` one (R3)
        model.RecordType(call, typed); // the call is no expression of the source, so nothing else records its type (issue K894)
        model.RecordPropertyRead(m, call);
        return typed;
    }

    /// <summary>K7: <c>Count</c>, a property of the class read by its name inside a method, the property of <c>this</c>, read as <see cref="ReadProperty"/> reads it.</summary>
    private Typed ReadImplicitProperty(NameExpression n, FunctionSymbol property)
    {
        var call = new CallExpression(n.Line, n, [], []);
        var typed = StrongRead(CallImplicitMethod([property], n, call, null));
        CallRan(); // N9, as ReadProperty
        model.RecordType(call, typed); // as ReadProperty
        model.RecordPropertyRead(n, call);
        return typed;
    }

    /// <summary>R3: the result of a call as its caller reads it, a method's and a property's (K7, issue K900): a <c>weak T?</c> as a strong <c>T?</c>.</summary>
    private static Typed StrongRead(Typed result) => result.Type is WeakRefType ? new Typed(Types.Read(result.Type)) : result;

    /// <summary>K7: an assignment of a property, which has no setter.</summary>
    private void AssignProperty(ClassSymbol owner, string name, int line) =>
        Report(ErrorIds.AssignImmutable, line, $"`{name}` is a property of `{owner.Name}`, which has no setter (K7)");

    /// <summary>K7: a read of a field by its name inside a method, the field of <c>this</c>.</summary>
    private Typed ReadImplicitField(NameExpression n, FieldSymbol field)
    {
        if (HeldField(field) is { } held)
        {
            model.RecordName(n, held); // F15, K14: in a lambda made while the instance is built, the field's value
        }
        else
        {
            model.RecordImplicitField(n, ThisVariable(), field);
        }

        ReadInConstruction(field, n.Line); // K14
        return Narrowed(n, new Typed(Types.Read(field.Type))); // N3, N9; R3
    }

    /// <summary>
    /// K1, K2, K7: an assignment to a field by its name inside a method: the field of <c>this</c>, which takes a value only where it is
    /// <c>mut</c>; inside a lambda too, which holds a reference to the same instance (F11, K2).
    /// </summary>
    private void AssignImplicitField(AssignOrDeclare a, FieldSymbol field)
    {
        var receiver = ThisVariable(capture: field.Mut); // a refused assignment gives a lambda no instance, which would be a second error (R9)
        model.RecordImplicitField(a, receiver, field);
        var marks = MarksOf(field); // K14: a field a constructor's body assigns, once without `mut`
        var built = marks is not null && ReferenceEquals(Constructing(), frame);
        if (!field.Mut && !built)
        {
            Report(ErrorIds.AssignImmutable, a.Line, $"`{a.Name}` is a field without `mut`, which nothing assigns (K1)");
        }

        var value = CheckExpression(a.Value, field.Type, keepCases: Types.KeepsCases(field.Type));
        EndChangeableNarrowing(); // N9: the assignment, which runs after its value, ends what was known of a path through a `mut` field
        var first = false; // K14: the one assignment a constructor makes to a field without `mut`, which none follows
        if (marks is { } m)
        {
            first = built && frame.Known.Contains(m.Unassigned);
            AssignInConstruction(a, field, m);
        }

        if (value.IsError)
        {
            return;
        }

        if (Types.IsVoid(value.Type))
        {
            Report(ErrorIds.Syntax, a.Line, "a call with a `void` success used as a value (O10)");
        }
        else if (!Types.Assignable(value.Type, field.Type))
        {
            ReportMismatch(value.Type, field.Type, a.Value.Line, $"{Types.A(value.Type)} where {Types.A(field.Type)} is required");
        }
        else if (field.Mut || first)
        {
            Assigned(new NullPath(receiver, field.Name), field.Type, value); // N9: a path with no `weak` reference is narrowed by its assignment
        }

        Merge([Outside, RegionOf(a.Value)]); // U12 (assumed): a value stored in a field of `this` joins the region outside the function
    }

    // ---- static members ------------------------------------------------------------------------------

    /// <summary>
    /// K18, K20: a read of a <c>static</c> field, by its name inside the class or as <c>T.F</c>. In the initial value of a <c>static</c>
    /// field it is the constant the field holds, of any class and declared above or below, whose own initial value is read first; a
    /// field whose initial value is being read closes a cycle, <c>static-cycle</c>. Elsewhere it is a value of its type, which the
    /// emitter gives as the constant the field holds, and no constant itself, as a C# <c>static readonly</c> field is none. A read of a
    /// field computed at its first read is recorded as the call of its function too, as a property's is, so that all that follows calls,
    /// what it throws, whether it is <c>pure</c> (F19) and what a <c>when</c> asks (U69) among it, follows the first read; the value stays
    /// the same after it, so that a test of the field narrows it (N3).
    /// </summary>
    private Typed ReadStaticField(Expression node, StaticFieldSymbol field)
    {
        if (!field.Refused && (initializing is not null || !field.IsRead))
        {
            var at = readingStatics.IndexOf(field);
            if (at >= 0)
            {
                var cycle = readingStatics.GetRange(at, readingStatics.Count - at);
                if (!cycle.Any(f => f.Refused))
                {
                    ReportStaticCycle(cycle); // a cycle through a field a reported cycle refused is that error's, in any order of the fields (E1)
                }

                return Typed.Error;
            }

            CheckStaticField(field); // K20: its own initial value first
        }

        if (field.Refused || Types.IsError(field.Type))
        {
            return Typed.Error; // E1: refused at its declaration, or in a cycle
        }

        model.RecordStaticField(node, field);
        if (field.First is { } first && !readingConstant)
        {
            var call = new CallExpression(node.Line, node, [], []);
            var typed = ResolveCall([first], call, null, out _, CallKind.Method);
            model.RecordType(call, typed); // as ReadProperty
            model.RecordPropertyRead(node, call);
            return Narrowed(node, typed);
        }

        return readingConstant && initializing is not null ? new Typed(field.Type, field.Value) : Narrowed(node, new Typed(field.Type));
    }

    /// <summary>
    /// K7, K18, K19: <c>T.F</c>, a member of a class reached by its name: a <c>static</c> field, <c>not-visible</c> where it is private and
    /// the read stands outside the class (F9); a member of an instance is <c>static-mismatch</c>.
    /// </summary>
    private Typed ClassStaticMember(ClassSymbol symbol, MemberAccess m)
    {
        if (symbol.StaticField(m.Member) is { } field)
        {
            if (!field.IsPub && !ReferenceEquals(CurrentClass(), symbol) && !(field.IsInternal && InFolder(symbol)))
            {
                Report(ErrorIds.NotVisible, m.Line, Hidden(field.Name, symbol, field.IsInternal, "a field"));
                return Typed.Error;
            }

            return ReadStaticField(m, field);
        }

        if (symbol.Field(m.Member) is not null)
        {
            Report(ErrorIds.StaticMismatch, m.Line, $"`{m.Member}` is a field of an instance of `{symbol.Name}`, not of the class: read it from an instance (K7, K19)");
            return Typed.Error;
        }

        if (symbol.Methods.TryGetValue(m.Member, out var methods))
        {
            if (!methods.Any(f => f.IsStatic))
            {
                InstanceMethodThroughClass(symbol, m.Member, m.Line); // K19, with a call or without one
                return Typed.Error;
            }

            NotSupported(m.Line, "a method as a value, named without a call (K7, F11)");
            return Typed.Error;
        }

        Report(ErrorIds.UnknownName, m.Line, $"`{symbol.Name}` has no member `{m.Member}` (V10)");
        return Typed.Error;
    }

    /// <summary>
    /// K7, K19: <c>T.M(args)</c>, a call of a <c>static</c> method by its class's name, the one of its name whose parameters fit (F13);
    /// a method of an instance called so is <c>static-mismatch</c>, as C#'s CS0120 refuses it.
    /// </summary>
    private Typed CallStatic(ClassSymbol symbol, MemberAccess m, CallExpression c, KurzType? expected)
    {
        if (symbol.Methods.TryGetValue(m.Member, out var methods))
        {
            var statics = methods.Where(f => f.IsStatic).ToList();
            if (statics.Count > 0)
            {
                return PickMethod(statics, c, expected, m.Line, out _);
            }

            InstanceMethodThroughClass(symbol, m.Member, m.Line);
        }
        else if (symbol.StaticField(m.Member) is not null || symbol.Field(m.Member) is not null)
        {
            var value = ClassStaticMember(symbol, m);
            if (!value.IsError)
            {
                model.RecordType(m, value);
                return CallValue(value.Type, c); // F11: what a call of a value of another type says
            }
        }
        else
        {
            Report(ErrorIds.UnknownName, m.Line, $"`{symbol.Name}` has no member `{m.Member}` (V10)");
        }

        CheckArgumentsLoosely(c);
        return Typed.Error;
    }

    /// <summary>
    /// K18: the <c>static</c> field at the start of a path of fields, items and entries, by its name alone inside its class or through the
    /// class's name; null where another value stands there. Nothing on such a path changes, since no value the field holds is an instance.
    /// </summary>
    private StaticFieldSymbol? StaticStart(Expression path)
    {
        for (var e = Unwrap(path); ;)
        {
            switch (e)
            {
                case NameExpression n:
                    return Lookup(n.Name).Variable is null && ImplicitField(n.Name) is null ? ImplicitStaticField(n.Name) : null;
                case MemberAccess { Target: NameExpression at } m when Lookup(at.Name).Variable is null && ImplicitField(at.Name) is null
                    && classes.TryGetValue(at.Name, out var named) && named.StaticField(m.Member) is { } field:
                    return field;
                case MemberAccess m:
                    e = Unwrap(m.Target);
                    break;
                case IndexExpression i:
                    e = Unwrap(i.Target);
                    break;
                default:
                    return null;
            }
        }
    }

    /// <summary>K18: an assignment of a <c>static</c> field, or of a path that starts at one, which holds one value for the program.</summary>
    private void AssignStaticField(StaticFieldSymbol field, int line)
    {
        if (!field.Refused)
        {
            Report(ErrorIds.AssignImmutable, line, $"`{field.Name}` is a `static` field, which holds one immutable value for the program: nothing assigns it (K18)");
        }
    }

    // ---- members of an instance ----------------------------------------------------------------------

    /// <summary>
    /// K1, F9, D14: a field of an instance, which every code reads, the fields of a primary constructor being visible wherever the
    /// class is; a method named without a call is no value (F11).
    /// </summary>
    private Typed ClassMember(ClassType type, string member, int line)
    {
        if (type.Symbol.Field(member) is { } field)
        {
            return FieldVisible(field, type.Symbol, line) ? new Typed(Types.Read(field.Type)) : Typed.Error; // R3: a `weak` field reads as a strong `T?`
        }

        if (Property(type.Symbol, member) is not null)
        {
            NotSupported(line, "a property read where the checker reads a field alone (K7)");
            return Typed.Error;
        }

        if (MethodsOf(type.Symbol, member) is not null)
        {
            NotSupported(line, "a method as a value, named without a call (K7, F11)");
            return Typed.Error;
        }

        if (type.Symbol.StaticField(member) is not null)
        {
            Report(ErrorIds.StaticMismatch, line, $"`{member}` is a `static` field of `{type.Symbol.Name}`: read it as `{type.Symbol.Name}.{member}` (K7, K19)");
            return Typed.Error;
        }

        if (ImplFaceOf(type.Symbol, member) is { } face)
        {
            NotSupported(line, OnTheClass(member, face, type.Symbol));
            return Typed.Error;
        }

        Report(ErrorIds.UnknownName, line, $"`{type.Symbol.Name}` has no member `{member}` (V10)");
        return Typed.Error;
    }

    /// <summary>
    /// F9: a field of a class body without <c>pub</c> is private to its class, and one marked <c>internal</c> to the folder that declares
    /// its class; a use of it from outside is <c>not-visible</c>.
    /// </summary>
    private bool FieldVisible(FieldSymbol field, ClassSymbol owner, int line)
    {
        if (Visible(field, owner))
        {
            return true;
        }

        Report(ErrorIds.NotVisible, line, Hidden(field.Name, owner, field.IsInternal, "a field"));
        return false;
    }

    /// <summary>F9: whether a field of <paramref name="owner"/> is visible at the place the checker reads: one with <c>pub</c>, any inside its class, and one marked <c>internal</c> in the folder that declares its class.</summary>
    private bool Visible(FieldSymbol field, ClassSymbol owner) =>
        field.IsPub || ReferenceEquals(CurrentClass(), owner.Declared) || (field.IsInternal && InFolder(owner)); // T19: inside a generic class, an instance of it is its own

    /// <summary>F9: a method without <c>pub</c> is private to its class, one marked <c>internal</c> to the folder that declares its class, and one with <c>prot</c> visible in the classes derived from it too; a call of it from elsewhere is <c>not-visible</c>.</summary>
    private bool Visible(FunctionSymbol method) =>
        (method.Declaration!.Modifiers & Modifiers.Pub) != 0 || ReferenceEquals(CurrentClass(), method.Owner?.Declared)
        || ((method.Declaration.Modifiers & Modifiers.Prot) != 0 && CurrentClass() is { } current && current.HasBaseOrIs(method.Owner!))
        || ((method.Declaration.Modifiers & Modifiers.Internal) != 0 && InFolder(method.Owner!));

    /// <summary> F9: whether the folder of the code being checked declared <paramref name="owner"/>, so that its <c>internal</c> members are
    /// visible here, as C#'s <c>internal</c> is in its assembly.
    /// </summary>
    private bool InFolder(ClassSymbol owner) => IsOwn(owner) && (swapped || Folders.Of(owner.Name) == FolderHere || (slotsAroundUses.Count > 0 && Folders.Of(owner.Name).Length == 0));

    /// <summary>Whether what this checker reads declares the class, and not <c>std/</c>, whose classes the prelude brings into a file as the symbols its own checker made (W1).</summary>
    private bool IsOwn(ClassSymbol owner) => std is null || !ReferenceEquals(std.classes.GetValueOrDefault(owner.Name), owner);

    /// <summary>F9: the text of <c>not-visible</c> for a member of <paramref name="owner"/> used where it is not visible.</summary>
    private static string Hidden(string member, ClassSymbol owner, bool isInternal, string kind) => isInternal
        ? $"`{member}` of `{owner.Name}` is `internal` to the folder that declares its class: {kind} is visible outside that folder with `pub` (F9)"
        : $"`{member}` of `{owner.Name}` is private to its class: {kind} is visible outside it with `pub` (F9)";

    /// <summary>K7, F13: a call of a method on an instance, <c>c.Add(1)</c>, the one of its name whose parameters fit; a private one from outside its class is <c>not-visible</c> (F9).</summary>
    private Typed CallMethod(ClassType type, MemberAccess m, CallExpression c, KurzType? expected)
    {
        if (Property(type.Symbol, m.Member) is { } property)
        {
            var read = ReadProperty(m, type, property);
            if (read.IsError)
            {
                CheckArgumentsLoosely(c);
                return Typed.Error;
            }

            model.RecordType(m, read);
            return CallValue(read.Type, c, property); // K7, F11: the property's value is called, as a field's value is
        }

        if (BesideField(MethodsOf(type.Symbol, m.Member), type.Symbol.Field(m.Member) is not null) is not { } methods)
        {
            if (type.Symbol.Field(m.Member) is { } field)
            {
                if (!FieldVisible(field, type.Symbol, m.Line))
                {
                    CheckArgumentsLoosely(c);
                    return Typed.Error;
                }

                var value = Narrowed(m, new Typed(field.Type)); // N3: a nullable field a test showed is not null (issue K940)
                model.RecordType(m, value);
                return CallValue(value.Type, c); // F11: a field of function type is called as any function value
            }

            if (type.Symbol.StaticField(m.Member) is not null)
            {
                ClassMember(type, m.Member, m.Line); // K19: a `static` field reached through an instance
            }
            else if (ImplFaceOf(type.Symbol, m.Member) is { } face)
            {
                NotSupported(m.Line, OnTheClass(m.Member, face, type.Symbol));
            }
            else
            {
                Report(ErrorIds.UnknownName, m.Line, $"`{type.Symbol.Name}` has no method `{m.Member}` (V10)");
            }

            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        var instance = methods.Where(f => !f.IsStatic).ToList();
        if (instance.Count == 0)
        {
            Report(ErrorIds.StaticMismatch, m.Line, $"`{m.Member}` is a `static` method of `{type.Symbol.Name}`: call it as `{type.Symbol.Name}.{m.Member}(...)` (K7, K19)");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        return PickMethod(instance, c, expected, m.Line, out _, type);
    }

    /// <summary>K6, K7: a member of a value of an interface read without a call: the interface has methods alone, and a method named without a call is no value (F11).</summary>
    private Typed InterfaceMember(InterfaceType face, string member, int line)
    {
        if (face.Symbol.Methods.Any(f => f.Name == member))
        {
            NotSupported(line, "a method as a value, named without a call (K7, F11)");
            return Typed.Error;
        }

        if (face.Symbol.Base is { } closed && closed.Methods.Any(f => f.Name == member))
        {
            NotSupported(line, ThroughExtending(member, face.Symbol));
            return Typed.Error;
        }

        Report(ErrorIds.UnknownName, line, $"`{face.Symbol.Name}` has no member `{member}` (V10)");
        return Typed.Error;
    }

    /// <summary>K6, K7: a call of a method of an interface on a value of it, the one of its name whose parameters fit (F13), visible wherever the interface is.</summary>
    private Typed CallInterfaceMethod(InterfaceType face, MemberAccess m, CallExpression c)
    {
        var methods = face.Symbol.Methods.Where(f => f.Name == m.Member).ToList();
        if (methods.Count == 0)
        {
            if (face.Symbol.Base is { } closed && closed.Methods.Any(f => f.Name == m.Member))
            {
                NotSupported(m.Line, ThroughExtending(m.Member, face.Symbol));
            }
            else
            {
                Report(ErrorIds.UnknownName, m.Line, $"`{face.Symbol.Name}` has no method `{m.Member}` (V10)");
            }

            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        return ResolveCall(methods, c, null, out _, CallKind.Method);
    }

    /// <summary>
    /// The method of the candidates a call picks (F13), recorded as a call of a method, or of a function where it is <c>static</c>;
    /// <c>not-visible</c> where it is private and the call stands outside its class, or <c>prot</c> and outside the classes derived from
    /// its class (F9). A <c>prot</c> method called in a derived class through a reference whose type is not that class or one derived
    /// from it, which C# refuses (CS1540), is <c>not supported</c>. A method or a property the place of the call does not see is no
    /// candidate where it sees one of the name (F13), so that a call that fits only a base's method or property the class does not see
    /// gets the error of the methods the place sees, as C# leaves an inaccessible member out of overload resolution; where it sees none,
    /// the call is <c>not-visible</c> whatever its arguments, at the nearest of them, as C#'s CS0122 and Rust's E0624 report a hidden
    /// method before its arguments, and its arguments are checked for their own defects.
    /// </summary>
    private Typed PickMethod(List<FunctionSymbol> methods, CallExpression c, KurzType? expected, int line, out FunctionSymbol? picked, ClassType? receiver = null)
    {
        var seen = methods.Where(Visible).ToList();
        if (seen.Count == 0)
        {
            var hidden = methods[0];
            Report(ErrorIds.NotVisible, line, (hidden.Declaration!.Modifiers & Modifiers.Prot) != 0
                ? $"`{hidden.Name}` of `{hidden.Owner!.Name}` is `prot`, visible in its class and the classes derived from it (F9)"
                : Hidden(hidden.Name, hidden.Owner!, (hidden.Declaration!.Modifiers & Modifiers.Internal) != 0, hidden.IsProperty ? "a property" : "a method"));
            CheckArgumentsLoosely(c);
            picked = null;
            return Typed.Error;
        }

        var typed = ResolveCall(seen, c, expected, out picked, CallKind.Method);
        if (picked is { Owner.IsActor: true, Declaration.When: not null } && (picked.Declaration.Modifiers & Modifiers.Pub) != 0 && !typed.IsError && !ReferenceEquals(sending, c))
        {
            // U67: a call inside the actor is no message, so nothing can hold it back, and the actor that waited would keep the condition from changing
            Report(ErrorIds.WhenDirectCall, line, $"`{picked.Name}` waits for its `when`, and a call inside the actor holds the actor, so that nothing could change what it waits for: `send {picked.Name}(...)`, or a method without `when` that both call (U67)");
        }

        if (picked is { Owner.IsActor: true } && !typed.IsError && !ReferenceEquals(sending, c) && picked.Parameters.Any(p => (Types.NonNull(p.Type) ?? p.Type) is FunctionType)
            && model.TryCallOf(c) is { } passes)
        {
            functionPasses.Add((c, picked, passes.Binding)); // U47: judged once the method's own `attempt`s are read
        }

        if (picked is not null && receiver is not null && (picked.Declaration!.Modifiers & (Modifiers.Pub | Modifiers.Prot)) == Modifiers.Prot
            && !ReferenceEquals(CurrentClass(), picked.Owner?.Declared) && !receiver.Symbol.HasBaseOrIs(CurrentClass()!))
        {
            NotSupported(line, $"the `prot` method `{picked.Name}` called through {Types.A(receiver)}, which is not the calling class or derived from it (F9)");
            return Typed.Error;
        }

        return typed;
    }

    /// <summary>
    /// K7: a call that names a method of the class alone, inside one of its methods: a method of <c>this</c>, or a <c>static</c> one; inside
    /// a <c>static</c> member, which has no instance, a <c>static</c> one alone, and a method of an instance is <c>static-mismatch</c> (K19).
    /// </summary>
    private Typed CallImplicitMethod(List<FunctionSymbol> methods, NameExpression n, CallExpression c, KurzType? expected)
    {
        var candidates = InStaticMember() ? methods.Where(f => f.IsStatic).ToList() : methods;
        if (candidates.Count == 0)
        {
            InstanceMethodInStatic(n.Name, n.Line);
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        var typed = PickMethod(candidates, c, expected, n.Line, out var picked);
        if (picked is { IsStatic: false })
        {
            if (!InstanceUsable($"a call of the method `{n.Name}`", n.Line))
            {
                return Typed.Error; // K14
            }

            model.RecordImplicitField(n, ThisVariable(), null);
        }

        return typed;
    }

    /// <summary>
    /// K1, K10: an instance made by the class's name, with the arguments of its primary constructor, bound as D11 binds them; a class
    /// without one takes none. K14: with the constructors of its body, the one whose parameters fit, as a call picks an overload
    /// (F13): the primary one among them, and no empty one where the class has no primary constructor, as C# makes none once a class
    /// declares one; a constructor without <c>pub</c> picked outside its class is <c>not-visible</c> (F9). <paramref name="insideOf"/>
    /// is the class a constructor's <c>: this(...)</c> stands in, and <paramref name="primaryOnly"/> keeps its call to the primary one.
    /// </summary>
    private Typed CheckClassConstruction(ClassSymbol symbol, CallExpression c, KurzType? expected, ClassSymbol? insideOf = null, bool primaryOnly = false)
    {
        if (symbol.IsGeneric)
        {
            return CheckGenericConstruction(symbol, c, expected);
        }

        var candidates = new List<Candidate>();
        if (symbol.Declaration.PrimaryConstructor is not null || symbol.Constructors.Count == 0)
        {
            candidates.Add(new Candidate
            {
                Slots = symbol.Constructor.Select(s => new Slot(s.Declaration.Name, s.Field.Type, false, s.Declaration.Default is not null, false)).ToList(),
                Result = Types.Void,
                Form = ConstructorText(symbol, symbol.Constructor.Select(s => (false, s.Field.Type, s.Declaration.Name, s.Declaration.Default))),
            });
        }

        var bodies = primaryOnly ? [] : symbol.Constructors.Where(k => !duplicateConstructors.Contains(k)).ToList();
        candidates.AddRange(bodies.Select(k => new Candidate
        {
            Slots = k.Parameters.Select(p => new Slot(p.Name, p.Type, p.Mut, p.HasDefault, false)).ToList(),
            Result = Types.Void,
            Form = ConstructorText(symbol, k.Parameters.Select((p, i) => (p.Mut, p.Type, p.Name, k.Declaration.Parameters.ElementAtOrDefault(i)?.Default))),
        }));
        if (c.TypeArguments.Count > 0)
        {
            Report(ErrorIds.Syntax, c.Line, $"`{symbol.Name}` takes no type arguments (T19; E4)");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        var typed = Call(candidates, c, expected, out var picked);
        if (typed.IsError || picked is null)
        {
            return typed.IsError ? typed : Typed.Error;
        }

        var at = candidates.IndexOf(picked) - (candidates.Count - bodies.Count);
        var constructor = at >= 0 ? bodies[at] : null;
        if (constructor is { IsPub: false } && !ReferenceEquals(CurrentClass() ?? insideOf, symbol))
        {
            Report(ErrorIds.NotVisible, c.Line, $"the constructor of `{symbol.Name}` at {DeclaredAt(constructor.Line, std is not null && std.model.Classes.Contains(symbol))} is private to its class: a constructor is visible outside it with `pub` (F9, K14)");
            return Typed.Error;
        }

        var made = new ClassType(symbol);
        model.RecordCall(c, new CallInfo(CallKind.ClassNew, null, null, made, NoMap, picked.Binding, picked.Slots.Count, made) { Constructor = constructor });
        return new Typed(made);
    }

    /// <summary>F13: a constructor for a message, <c>A(long n, int b = 0)</c>, as <see cref="Signature"/> writes a function.</summary>
    private static string ConstructorText(ClassSymbol symbol, IEnumerable<(bool Mut, KurzType Type, string Name, Expression? Default)> parameters) =>
        $"{symbol.Name}({string.Join(", ", parameters.Select(p => $"{(p.Mut ? "mut " : "")}{p.Type} {p.Name}{(p.Default is { } d ? " = " + DefaultText(d) : "")}"))})";

    /// <summary>
    /// T19, T34: a generic class whose members name it with ever larger type arguments, <c>Node&lt;List&lt;T&gt;&gt;</c> in
    /// <c>Node&lt;T&gt;</c>, past the instances the build makes of one class, is <c>not supported</c> at its declaration (assumed: the
    /// build's reading, as T34 refuses a function's growing type argument).
    /// </summary>
    private void RefuseRunawayClasses()
    {
        foreach (var symbol in classDeclared.Where(c => c.Runaway))
        {
            NotSupported(symbol.Line, $"the generic class `{symbol.Name}`, whose members name it with ever larger type arguments (T19, T34)");
        }
    }

    /// <summary> T19, K1, U2: an instance of a generic class or the state of a generic actor made by its name, read as a generic data
    /// type's construction is (D2, T19): its type arguments written, <c>Box&lt;int&gt;(5)</c>, or inferred from the arguments as T27
    /// infers a function's, <c>Box(5)</c>, each meeting its limits at the call, and the instance for them made. A generic class has
    /// its primary constructor alone (<see cref="UnreadClassPart"/>).
    /// </summary>
    private Typed CheckGenericConstruction(ClassSymbol symbol, CallExpression c, KurzType? expected)
    {
        var slots = symbol.Constructor.Select(s => new Slot(s.Declaration.Name, s.Field.Type, false, s.Declaration.Default is not null, symbol.TypeParameters.Any(p => Types.Mentions(s.Field.Type, p)))).ToList();
        var candidate = new Candidate { Slots = slots, TypeParameters = symbol.TypeParameters, Result = Types.Void, Of = symbol.Name }; // the result is built below from the type arguments
        if (c.TypeArguments.Count > 0)
        {
            if (c.TypeArguments.Count != symbol.TypeParameters.Count)
            {
                Report(ErrorIds.Syntax, c.Line, $"`{symbol.Name}` takes {symbol.TypeParameters.Count} type arguments (T19; E4 for another count)");
                CheckArgumentsLoosely(c);
                return Typed.Error;
            }

            var written = c.TypeArguments.Select(t => ResolveTypeArgument(t, $"`{symbol.Name}`")).ToList();
            if (WeakUnread(c.Line, $"a type argument of {(symbol.IsActor ? "an actor" : "a class")}", [.. written]))
            {
                CheckArgumentsLoosely(c);
                return Typed.Error;
            }

            candidate.Map = symbol.TypeParameters.Zip(written).ToDictionary(p => p.First, p => p.Second);
            candidate.WrittenTypeArguments = WrittenTypeArguments(c, symbol.TypeParameters, written); // T19, T33
        }

        var typed = Call([candidate], c, expected);
        if (typed.IsError)
        {
            return typed;
        }

        var arguments = symbol.TypeParameters.Select(p => candidate.Map.TryGetValue(p, out var t) ? t : Types.Error).ToList();
        if (arguments.Any(Types.IsError))
        {
            return Typed.Error;
        }

        var made = new ClassType(symbol.Instance(arguments));
        model.RecordCall(c, new CallInfo(CallKind.ClassNew, null, null, made, candidate.Map, candidate.Binding, candidate.Slots.Count, made));
        RecordWritten(c, candidate, new ClassType(symbol), NoMap); // T19, T33
        return new Typed(made);
    }

    // ---- writes through an instance ----------------------------------------------------------------

    /// <summary>
    /// The type a path of a name and fields has without reading it, where every step is a variable, <c>this</c>, a field by its name
    /// inside a method, or a field of a data value or an instance; null for any other expression.
    /// </summary>
    private KurzType? PathType(Expression e)
    {
        switch (Unwrap(e))
        {
            case NameExpression n when Lookup(n.Name).Variable is { } v:
                return v.Type;
            case NameExpression n when ImplicitField(n.Name) is { } field:
                return field.Type;
            case ThisExpression when CurrentClass() is { } c:
                return new ClassType(c);
            case MemberAccess { Conditional: false } m when PathType(m.Target) is { } target:
                return target switch
                {
                    DataType d when d.Symbol.Field(m.Member) is { } field => SubstituteData(d, field.Type),
                    ClassType c when c.Symbol.Field(m.Member) is { } field => field.Type,
                    _ => null,
                };
            default:
                return null;
        }
    }

    /// <summary>
    /// N3, N5: the type a path of a name and fields has as <see cref="PathType"/> reads it, where a nullable step was read known not null
    /// or after <c>?.</c>: each member is read from the case other than <c>null</c> of the step before it, and the type is the last
    /// member's as declared; null for any other expression (issue K630).
    /// </summary>
    private KurzType? NarrowedPathType(Expression e)
    {
        if (Unwrap(e) is not MemberAccess m)
        {
            return PathType(e);
        }

        return NarrowedPathType(m.Target) is { } target ? (Behind(target) ?? target) switch
        {
            DataType d when d.Symbol.Field(m.Member) is { } field => SubstituteData(d, field.Type),
            ClassType c when c.Symbol.Field(m.Member) is { } field => field.Type,
            _ => null,
        } : null;
    }

    /// <summary>K7, M4: an assignment into a path that a property stands on, through an instance or by its name alone (issue K1022).</summary>
    private const string ThroughProperty = "an assignment through the value a property gives (K7, M4)";

    /// <summary>K2, M5: a <c>mut</c> method on a path past a field of an instance that <see cref="ChangesPlace"/> does not read.</summary>
    private const string PastField = "a `mut` method on a value that a field of an instance holds, through a `weak` reference or a property (K2, K7, M5)";

    /// <summary>Whether the path runs through an instance of a class before its last member, one behind a nullable value or a <c>weak</c> reference among them.</summary>
    private bool RunsThroughInstance(IReadOnlyList<MemberAccess> members) =>
        members.Any(m => PlaceHeld(m.Target) is ClassType);

    /// <summary>
    /// K1, K2: an assignment of a field of an instance, <c>c.Count = 1</c>: the field is <c>mut</c>, the variable that holds the
    /// reference need not be, since the reference does not change; a lambda that captured the instance, or a value that holds it, assigns
    /// it too (F11). A path that goes on into a data value after the instance's field is <see cref="AssignsIntoValue"/>'s. The value is read before
    /// the path, as M4 reads an assignment into a path (the emitter's order). A step that is no field is a property, <c>not supported</c>,
    /// or an error of the member (issue K1022).
    /// </summary>
    private void AssignThroughInstance(Assignment a, List<MemberAccess> members)
    {
        var lastInstance = members.FindLastIndex(m => PlaceHeld(m.Target) is ClassType);
        if (lastInstance < members.Count - 1)
        {
            if (lastInstance >= 0 && members[lastInstance] is var step && PlaceHeld(step.Target) is ClassType holder && holder.Symbol.Field(step.Member) is null)
            {
                if (CheckExpression(step, null).IsError)
                {
                    CheckExpression(a.Value, Untyped(a.Value)); // V10, N2: the member's own reading reports what it is
                    return;
                }

                NotSupported(step.Line, ThroughProperty);
                CheckLoosely(a.Target, a.Value);
                return;
            }

            // a step after the instance's field that is no field either: its own reading reports it, or a property gives a value (V10, K7)
            if (CheckExpression(members[^1].Target, null).IsError)
            {
                CheckExpression(a.Value, Untyped(a.Value));
                return;
            }

            NotSupported(members[^1].Line, ThroughProperty);
            CheckLoosely(a.Value);
            return;
        }

        var last = members[^1];
        var target = CheckExpression(last.Target, null);
        if (target.IsError || target.Type is not ClassType owner)
        {
            CheckExpression(a.Value, Untyped(a.Value));
            return;
        }

        var field = owner.Symbol.Field(last.Member);
        if (field is null && Property(owner.Symbol, last.Member) is not null)
        {
            AssignProperty(owner.Symbol, last.Member, a.Line);
            CheckExpression(a.Value, Untyped(a.Value));
            return;
        }

        if (field is null)
        {
            ClassMember(owner, last.Member, last.Line);
            CheckExpression(a.Value, Untyped(a.Value));
            return;
        }

        if (!FieldVisible(field, owner.Symbol, last.Line))
        {
            CheckExpression(a.Value, Untyped(a.Value));
            return;
        }

        model.RecordType(last, new Typed(field.Type));
        if (!field.Mut)
        {
            Report(ErrorIds.AssignImmutable, a.Line, FieldAssigned(last.Member));
        }

        GiveText(a.Value, View(a.Target, field.Type)); // T19, T33 (issue K1095)
        var value = CheckExpression(a.Value, field.Type, keepCases: Types.KeepsCases(field.Type));
        EndChangeableNarrowing(); // N9: the assignment, which runs after its value, ends what was known of a path through a `mut` field
        if (value.IsError)
        {
            return;
        }

        if (Types.IsVoid(value.Type))
        {
            Report(ErrorIds.Syntax, a.Line, "a call with a `void` success used as a value (O10)");
        }
        else if (!Types.Assignable(value.Type, field.Type))
        {
            ReportMismatch(value.Type, field.Type, a.Value.Line, $"{Types.A(value.Type)} where {Types.A(field.Type)} is required");
        }
        else if (field.Mut)
        {
            Assigned(PathOf(a.Target), field.Type, value); // N9: a path with no `weak` reference is narrowed by its assignment
        }

        Merge([RegionOf(last.Target), RegionOf(a.Value)]); // U12 (assumed): the value joins the region of the instance it is stored in
        PutAt(last.Target, a.Value, a.Line);
    }

    /// <summary>
    /// M5 with K2: the receiver of a <c>mut</c> method that is a <c>mut</c> field of an instance, <c>node.Children.Add(x)</c>, which every
    /// reference reaches (M5's reading of K2 for paths); a field without <c>mut</c> is <c>mut-required</c>, a path that goes on into a
    /// data value after the field is <see cref="ChangesPlace"/>'s, and a lambda that captured the instance changes the field too (F11).
    /// <paramref name="narrowed"/> reads an instance held by a nullable variable or field as the checker read it known not null or after
    /// <c>?.</c> (<see cref="NarrowedPathType"/>, N3, N5), so that <c>if cfg != null { cfg.Items.Add(2) }</c> changes the instance's field
    /// (issue K630). Returns false where the receiver is no such field.
    /// </summary>
    private bool MutReceiverThroughInstance(Expression receiver, List<MemberAccess> members, int line, string what, bool narrowed = false)
    {
        KurzType? Step(MemberAccess m) => narrowed ? NarrowedPathType(m.Target) is { } t ? Behind(t) ?? t : null : PathType(m.Target);
        if (members.Count == 0 || !members.Any(m => Step(m) is ClassType))
        {
            if (Unwrap(receiver) is NameExpression n && Lookup(n.Name).Variable is null && ImplicitField(n.Name) is { } implicitField)
            {
                return MutField(implicitField, line, what);
            }

            if (members.Count > 0 && Unwrap(members[0].Target) is NameExpression root && Lookup(root.Name).Variable is null && ImplicitField(root.Name) is not null)
            {
                NotSupported(line, PastField); // K7: a field named alone is a step through `this`
                return true;
            }

            return false;
        }

        var lastInstance = members.FindLastIndex(m => Step(m) is ClassType);
        if (lastInstance < members.Count - 1)
        {
            NotSupported(line, PastField); // a path of fields alone is ChangesPlace's
            return true;
        }

        var owner = (ClassType)Step(members[^1])!;
        if (owner.Symbol.Field(members[^1].Member) is not { } field)
        {
            if (Property(owner.Symbol, members[^1].Member) is not null)
            {
                PropertyReceiver(members[^1].Member, line, what); // K7: read without an error, so reported here
            }

            return true; // reported where the receiver was read
        }

        return MutField(field, line, what);
    }

    /// <summary>
    /// K2 with M4 and M5: an item or an entry written into a collection a <c>mut</c> field of an instance holds, <c>note.Counts[k] = v</c>,
    /// read as a <c>mut</c> method on that field is (<see cref="MutReceiverThroughInstance"/>); a path that goes on into a data value
    /// after the field is <see cref="AssignsIntoValue"/>'s, as an assignment into one is. Returns whether the checker takes the write.
    /// </summary>
    private bool WrittenThroughInstance(Assignment a, IndexExpression index, List<MemberAccess> fields)
    {
        if (fields.Count > 0 && fields.FindLastIndex(m => PathType(m.Target) is ClassType) < fields.Count - 1)
        {
            NotSupported(a.Line, ThroughProperty); // a path of fields alone is AssignsIntoValue's
            CheckLoosely(index.Index, a.Value);
            return false;
        }

        var what = PathType(index.Target) is MapType ? "an entry is written into the map" : "an item is written into the list";
        MutReceiverThroughInstance(index.Target, fields, a.Line, what);
        return true;
    }

    /// <summary>K7: inside a method, whether a name without a variable and without a field is a property of the class.</summary>
    private bool ImplicitProperty(string name) => ImplicitPropertyOf(name) is not null;

    /// <summary>
    /// K7: the property a name alone stands for inside a method of the class, which every reading of such a name takes from here: the
    /// one a read through an instance reads (<see cref="Property"/>), of the nearest class in the chain that declares the name and none
    /// beside a field of it, where the method reaches it (no property is static, so none in a field's default). A base's property the
    /// class does not see stands behind a field or a method of the class's own of its name, which a name alone reads or calls (F9).
    /// </summary>
    private FunctionSymbol? ImplicitPropertyOf(string name) =>
        CurrentClass() is { } c && Property(c, name) is { } property && ImplicitMethods(name) is { } reached && reached.Contains(property) ? property : null;

    /// <summary>
    /// K7: the methods a call of a name picks from where a field of the class has the name too. A property of a base stands beside such
    /// a field only where the class does not see it (F9), since a member with the name of a property it sees is <c>hides-member</c>, and
    /// the field stands before it, as a read takes the field and <see cref="Property"/> finds no property beside one. So the property is
    /// no candidate of the call, and null is left where it was the only one.
    /// </summary>
    private static List<FunctionSymbol>? BesideField(List<FunctionSymbol>? methods, bool field) =>
        field && methods is not null ? (methods.Where(f => !f.IsProperty).ToList() is { Count: > 0 } rest ? rest : null) : methods;

    /// <summary>K7, M5: a change of the value a property gives, which is a call's value: no place holds it, so no change reaches it.</summary>
    private void PropertyReceiver(string name, int line, string what) =>
        Report(ErrorIds.MutRequired, line, $"{what}, and `{name}` is a property, whose value no change reaches: only a value reachable through a `mut` variable changes (M5, K7)");

    private bool MutField(FieldSymbol field, int line, string what)
    {
        if (!field.Mut)
        {
            Report(ErrorIds.MutRequired, line, $"{what}, and `{field.Name}` is a field without `mut` (M5, K1)");
        }

        return true;
    }

    // ---- N9: paths that a call can change ---------------------------------------------------------

    /// <summary> N9: whether a path known not null runs through a <c>mut</c> field of an instance, which a call can assign through
    /// another reference (K2), or through a <c>weak</c> reference, whose target a call can free (R3), or starts at a <c>mut</c>
    /// parameter, <c>this</c> of a <c>mut</c> method of a data type among them, which names a place of the caller's that a call can
    /// assign through the instance holding it (§4), so that what is known of it lasts up to the next call and the next assignment.
    /// </summary>
    private static bool Changeable(NullPath path) => path.Root is { Kind: VariableKind.Parameter, Mut: true } || Steps(path).Any(s => s.Mut || s.Type is WeakRefType);

    /// <summary>N9: whether a path runs through a <c>weak</c> reference, the variable itself or a field on the way.</summary>
    private static bool ThroughWeak(NullPath path) => Steps(path).Any(s => s.Type is WeakRefType);

    /// <summary>N9: the root of a path and each field it reads, with its type and whether it is a <c>mut</c> field of an instance.</summary>
    private static IEnumerable<(KurzType Type, bool Mut)> Steps(NullPath path)
    {
        var current = path.Root.Type;
        yield return (current, false);
        foreach (var name in path.Fields.Length == 0 ? [] : path.Fields.Split('.'))
        {
            switch (Types.NonNull(current) ?? current)
            {
                case ClassType c when c.Symbol.Field(name) is { } field:
                    current = field.Type;
                    yield return (current, field.Mut);
                    break;
                case DataType d when d.Symbol.Field(name) is { } field:
                    current = SubstituteData(d, field.Type);
                    yield return (current, false);
                    break;
                default:
                    yield break;
            }
        }
    }

    // N9: the calls read so far, so that a condition knows whether one ran in it
    private int callsRun;

    // N9: the call of a function or a method that ended what was known last, which a help line names, null where something else did, and the
    // one that ended what was known of the paths through a `weak` reference, which more calls end (EndWeakNarrowing)
    private CallExpression? endedBy;
    private CallExpression? weakEndedBy;

    // N9: those of them that can assign a field, which a write into a path reads (RanOver)
    private int codeRun;

    /// <summary>N9: a call ran, <paramref name="by"/> where it is a call of a function or a method, which ends what was known of every path a call can change, and counts for the end of a condition.</summary>
    private void CallRan(CallExpression? by = null)
    {
        callsRun++;
        codeRun++;
        EndChangeableNarrowing(by);
    }

    /// <summary>
    /// N9: the call was read and ran: it can assign a <c>mut</c> field through another reference (K2) and free the target of a <c>weak</c> one
    /// (R3), or it assigns nothing (<see cref="AssignsNothing"/>). A call alone and one before <c>else</c> (O5) come here.
    /// </summary>
    private void Ran(CallExpression c)
    {
        if (AssignsNothing(c))
        {
            QuietCallRan(c);
        }
        else
        {
            CallRan(c);
        }
    }

    /// <summary> N9: a call that runs no code of the program and assigns no field ran (<see cref="AssignsNothing"/>), <c>print(1)</c> among them:
    /// it keeps what was known of a path with no <c>weak</c> reference in it (section 4) and ends it for the others, whose target a count it lets
    /// go of can free (assumed there).
    /// </summary>
    private void QuietCallRan(CallExpression by)
    {
        callsRun++;
        EndWeakNarrowing(by);
    }

    /// <summary>
    /// N9: whether a call runs no code of the program and assigns no field: one of a member or a function the compiler writes that runs
    /// none (<see cref="RunsCode"/>), with no function value, no instance of a class and no other value whose type names one or hides
    /// one among its arguments (section 4, assumed there).
    /// </summary>
    private bool AssignsNothing(CallExpression c) =>
        !RunsCode(c) && c.Arguments.All(a => model.HasType(a.Value) && !HandsOver(model.TypeOf(a.Value).Type, [], []));

    /// <summary>
    /// The walk of <see cref="AssignsNothing"/>: whether a value of the type can hold an instance, a function value or a pointer; the type
    /// arguments of a data type are read at each use, and its fields once, with those of every type derived from it (D6); a named union
    /// entered already adds nothing (D22).
    /// </summary>
    private bool HandsOver(KurzType type, HashSet<DataSymbol> seen, HashSet<UnionSymbol> entered) => type switch
    {
        ClassType or InterfaceType or WeakRefType or FunctionType or CFunctionType or TypeParameterType or PointerType => true,
        ListType l => HandsOver(l.Element, seen, entered),
        MapType m => HandsOver(m.Key, seen, entered) || HandsOver(m.Value, seen, entered),
        UnionType { Named: { } n } when !entered.Add(n) => false,
        UnionType u => u.Cases.Any(c => HandsOver(c, seen, entered)),
        DataType d => HeldArguments(d).Any(a => HandsOver(a, seen, entered))
            || (seen.Add(d.Symbol) && (d.Symbol.Fields.Any(f => HandsOver(SubstituteData(d, f.Type), seen, entered)) || DerivedFrom(d.Symbol).Any(x => HandsOver(x, seen, entered)))),
        _ => false,
    };

    /// <summary> D6: the data types of the file whose base is the type, a value of each of which can stand where one of the type does: a
    /// generic one as each instance that the program builds (<see cref="Built"/>), so that what a value of the base can hold is what the
    /// program puts there (section 5, for the text; its <c>==</c> and that it crosses the same). A map's key asks the declaration alone,
    /// whose limit <c>Key</c> holds for whatever instance is built (<see cref="KeyOf"/>, M9).
    /// </summary>
    private IEnumerable<DataType> DerivedFrom(DataSymbol symbol) =>
        dataTypes.Values.Where(x => x.Base == symbol && !x.IsGeneric).Select(x => new DataType(x, [])).Concat(Built.Where(x => x.Symbol.Base == symbol));

    /// <summary>
    /// Section 5, D6: the instances of the generic data types with a base that the program builds, as the readings before this one found
    /// them, by the symbols of this one; none at the first reading, whose errors are none that an instance brings.
    /// </summary>
    internal IReadOnlyList<DataType> Built => builtHere ??= found.Select(d => (DataType)Translated(d)).ToList();

    private IReadOnlyList<DataType>? builtHere;

    /// <summary>
    /// D6, T19: the types of what a value of the data type holds itself: its fields, with its type arguments put in, and, since a value of a
    /// derived type stands where its base does, each type derived from it (<see cref="DerivedFrom"/>), whose fields the walk that asks reads
    /// in turn, as one over a class reads those of the classes derived from it (K6; issue K1007).
    /// </summary>
    private IEnumerable<KurzType> PartsOf(DataType d) =>
        d.Symbol.Fields.Select(f => SubstituteData(d, f.Type)).Concat(DerivedFrom(d.Symbol));

    /// <summary>
    /// N9: whether an assignment of the variable by its name can assign no field and no place of a caller's: a variable the function
    /// declares, a query's own among them, whose name no program can write, no slot of a keyword's use. A <c>mut</c> parameter names a
    /// place of the caller's, a field that a path reads among them, and state outside a function is what a <c>mut</c> parameter can name too.
    /// </summary>
    private static bool AssignsOwn(VariableSymbol variable) => variable.Kind == VariableKind.Local && (!variable.Slot || variable.Name.Contains('$'));

    /// <summary>N9: whether a call that can change the path ran since <paramref name="before"/>, what <see cref="callsRun"/> and <see cref="codeRun"/> were.</summary>
    private bool RanOver(NullPath path, (int Calls, int Code) before) => ThroughWeak(path) ? callsRun > before.Calls : Changeable(path) && codeRun > before.Code;

    /// <summary> N9: what a condition shows where it is true and where it is false, less every path through a <c>weak</c> reference where
    /// a call ran in it since <paramref name="callsBefore"/>: a count let go of at the end of the condition can free the target before
    /// the block runs.
    /// </summary>
    private (ImmutableHashSet<NullPath> True, ImmutableHashSet<NullPath> False) ConditionTests(Expression condition, int callsBefore)
    {
        var (whenTrue, whenFalse) = Tests(condition);
        return callsRun == callsBefore ? (whenTrue, whenFalse) : (Unweak(whenTrue), Unweak(whenFalse));
    }

    /// <summary>N9: what is known of paths with no <c>weak</c> reference in them, which the end of a block that declares a variable keeps.</summary>
    private static ImmutableHashSet<NullPath> Unweak(ImmutableHashSet<NullPath> known) =>
        known.Any(ThroughWeak) ? known.Where(p => !ThroughWeak(p)).ToImmutableHashSet() : known;

    /// <summary>N9: a call or an assignment ends what was known of every path through a <c>mut</c> field of an instance; <paramref name="by"/> is the call of a function or a method that did.</summary>
    private void EndChangeableNarrowing(CallExpression? by = null)
    {
        frame.Known = Unchangeable(frame.Known);
        changeableEnds++;
        weakEnds++;
        endedBy = by;
        weakEndedBy = by;
    }

    /// <summary>N9, R3: what lets go of a count and assigns no field, a variable's assignment or a call that runs no code of the program, ends what was known of the paths through a <c>weak</c> reference alone; <paramref name="by"/> is that call.</summary>
    private void EndWeakNarrowing(CallExpression? by = null)
    {
        var kept = Unweak(frame.Known);
        if (kept.Count < frame.Known.Count)
        {
            weakEndedBy = by; // a help line names the call that ended what it speaks of
        }

        frame.Known = kept;
        weakEnds++;
    }

    /// <summary>N9: what is known of paths that no call can change.</summary>
    private static ImmutableHashSet<NullPath> Unchangeable(ImmutableHashSet<NullPath> known) =>
        known.Any(Changeable) ? known.Where(p => !Changeable(p)).ToImmutableHashSet() : known;

    // ---- the cycle rule ----------------------------------------------------------------------------

    /// <summary> R2, R4, R9: judged by types, over the file: a class that reaches itself through strong fields, one of them <c>mut</c>, is
    /// <c>reference-cycle</c>. A field reaches every class its type holds, through lists, maps, unions, nullable types and the fields of data
    /// values, and a field whose type can hold a function value reaches every class an instance of which a lambda of the program captures besides,
    /// of a lambda whose type the field's can hold, of the lambdas a function value such a lambda captures can be, and of every lambda where a type
    /// on the way names a type parameter (R9), in turn until no lambda is added, the types on the way being a lambda's own and those of the values
    /// it captures (R9, assumed), so the rule runs after every body, when the lambdas are known. A field that can hold a lambda which takes an
    /// instance while it is built counts as a <c>mut</c> one, since that instance's fields take their values after it (issue K1085, assumed). Each
    /// ring is reported once, at the class of the ring declared first, the first class on the path (R9's case), and its message cites R8 where a
    /// step of it reaches its class through an interface's type alone, else R2, and R9 besides where a step's field can hold a function value; a
    /// ring of classes of <c>std/</c> or of a folder alone, which a lambda of the file closes through a field of a function type, at the first
    /// lambda of the file that a field of the ring counts and that captures a class of the ring (assumed), and one that a lambda of <c>std/</c> or
    /// of a folder closes through a type argument only a call of the file gives, at the first such call. That lambda of the file may also be one
    /// through whose captured function value alone a field of the ring counts a lambda of <c>std/</c> or of a folder that captures a class of the
    /// ring (R9, assumed), and a call counts only where it gives such an argument to a lambda a field of the ring counts, a reading of that answer
    /// (assumed). A ring that a lambda of <c>std/</c> or of a folder closes because a lambda of the file that a field of the ring counts captures a
    /// value whose type names a type parameter, so that the field counts every lambda, is reported at that lambda of the file, refused by the
    /// clause on a type parameter on the way (R9) under the reading of a captured value's type as on the way (R9, assumed).
    /// </summary>
    private void CheckReferenceCycles()
    {
        var firstUse = new Dictionary<ClassSymbol, int>();
        var byLambda = new List<CapturingLambda>();
        var captured = CapturedClasses(firstUse, byLambda);
        var edges = new Dictionary<ClassSymbol, List<(ClassSymbol To, FieldSymbol Field, string Rule, bool Built)>>();
        var counted = new Dictionary<FieldSymbol, List<(CapturingLambda Lambda, int Line)>>(ReferenceEqualityComparer.Instance);
        List<(ClassSymbol To, FieldSymbol Field, string Rule, bool Built)> EdgesOf(ClassSymbol c)
        {
            if (!edges.TryGetValue(c, out var list))
            {
                // W1: a class of std/ or of a folder is read here too, since a field of a function type of it reaches the classes the
                // file's lambdas capture
                list = [];
                foreach (var field in c.Fields)
                {
                    var reached = new HashSet<ClassSymbol>();
                    var faces = new HashSet<ClassSymbol>();
                    ClassesHeld(field.Type, reached, [], faces: faces);
                    if (HoldsFunctionValue(field.Type, []))
                    {
                        // R9: a field holds only the functions its type can hold, so it reaches what a lambda of such a type captures, and
                        // what the lambdas capture that a function value it captures can be, and where a type on the way names a type
                        // parameter, what every lambda captures. R9 (assumed): in turn, until no lambda is added; the types on the way are
                        // a lambda's own and those of the values it captures, since a lambda whose type, or a value it captures, names a
                        // type parameter can be or hold a lambda of any type a use gives that parameter, and no field's type names one,
                        // since a class takes none. Each lambda counted keeps the least line of the file it came through: its own where the
                        // file holds it, else that of the lambda of the file whose function value it can be, 0 where the field's type or
                        // its own counts it, as the checker of its own file counts it, a line a later pass finds lower replacing the one it
                        // had and passed on in turn, until no line falls
                        var own = new List<FunctionType>();
                        FunctionTypesHeld(field.Type, own, []);
                        var held = own.Select(f => (Type: f, Line: 0)).ToList();
                        int? any = null;
                        var lines = new int[byLambda.Count];
                        Array.Fill(lines, -1);
                        for (var changed = true; changed;)
                        {
                            changed = false;
                            for (var i = 0; i < byLambda.Count; i++)
                            {
                                // a lambda of the file keeps its own line, and none falls below 0
                                var lambda = byLambda[i];
                                if (lines[i] == 0 || (lines[i] > 0 && lambda.Line > 0))
                                {
                                    continue;
                                }

                                var ways = held.Where(f => Types.Assignable(lambda.Type, f.Type)).Select(f => f.Line).ToList();
                                if (NamesTypeParameter(lambda.Type))
                                {
                                    ways.Add(0);
                                }

                                if (any is { } every)
                                {
                                    ways.Add(every);
                                }

                                if (ways.Count == 0)
                                {
                                    continue;
                                }

                                var came = lambda.Line > 0 ? lambda.Line : ways.Min();
                                if (lines[i] >= 0 && came >= lines[i])
                                {
                                    continue;
                                }

                                lines[i] = came;
                                changed = true;
                                held.AddRange(lambda.Functions.Select(f => (f, came)));
                                if (lambda.Open || lambda.Functions.Any(NamesTypeParameter))
                                {
                                    any = Math.Min(any ?? int.MaxValue, came);
                                }
                            }
                        }

                        var took = counted[field] = [];
                        for (var i = 0; i < byLambda.Count; i++)
                        {
                            if (lines[i] >= 0)
                            {
                                took.Add((byLambda[i], lines[i]));
                                reached.UnionWith(byLambda[i].Classes);
                                if (byLambda[i].Built is { } built)
                                {
                                    list.Add((built, field, "R2", true)); // issue K1085: a field given its value after the lambda was made can hold it
                                }
                            }
                        }
                    }

                    list.AddRange(reached.Select(r => (r, field, "R2", false)));
                    list.AddRange(faces.Except(reached).Select(r => (r, field, "R8", false))); // R8: reached through an interface's type alone
                }

                edges[c] = list;
            }

            return list;
        }

        // the field of a step, and the fields of the `data` values on the way from it to the next class
        IEnumerable<string> WayTo(ClassSymbol from, FieldSymbol field, ClassSymbol to) =>
            (DataWay(field.Type, to, f => counted.GetValueOrDefault(field, []).Any(t => (t.Lambda.Classes.Contains(to) || ReferenceEquals(t.Lambda.Built, to)) && Types.Assignable(t.Lambda.Type, f)), [], []) ?? [])
                .Prepend($"`{from.Name}.{field.Name}`{(field.Mut ? " (mut)" : "")}");

        var reported = new HashSet<ClassSymbol>();
        var made = ClassesMade().ToHashSet();
        foreach (var start in classDeclared.Concat(classDeclared.SelectMany(c => c.Instances).ToList())
            .Concat(captured.Where(c => !made.Contains(c)).OrderBy(c => firstUse.GetValueOrDefault(c, int.MaxValue))))
        {
            // T19: a ring that the declaration of a generic class closes is each instance's too, and one error (issue K1381)
            if (reported.Contains(start) || reported.Contains(start.Declared))
            {
                continue;
            }

            if (RingThroughMut(start, EdgesOf) is { } ring)
            {
                var members = ring.Select(step => step.From).Distinct().ToList();
                // and it is told as that one alone where an instance on its way is of such a class, `Left<Right<int>>` with `Right<int>` behind it
                if (start.TypeArguments.Count > 0 && members.Any(m => m.TypeArguments.Count > 0 && reported.Contains(m.Declared)))
                {
                    continue;
                }

                reported.UnionWith(members);
                reported.UnionWith(members.Where(m => m.TypeArguments.All(a => a is TypeParameterType)).Select(m => m.Declared)); // `Right<T>` on the way from `Left<T>` as declared
                var path = string.Join(", ", ring.SelectMany((step, i) => WayTo(step.From, step.Field, i + 1 < ring.Count ? ring[i + 1].From : start)));
                var rules = (ring.Any(step => step.Rule == "R8") ? "R8" : "R2") + (ring.Any(step => HoldsFunctionValue(step.Field.Type, [])) ? ", R9" : "");
                // E1: the class of the ring declared first; an instance stands at its generic class's line where no other class is on the way
                var first = members.Where(classDeclared.Contains).MinBy(classDeclared.IndexOf) ?? members.Where(made.Contains).MinBy(m => classDeclared.IndexOf(m.Declared));
                var line = first?.Line ?? ring.SelectMany(step => counted.GetValueOrDefault(step.Field, []))
                    .SelectMany(t => t.Lambda.Calls.Where(c => members.Contains(c.Key)).Select(c => c.Value)
                        .Append(t.Lambda.Classes.Overlaps(members) ? t.Line : 0))
                    .Where(l => l > 0).DefaultIfEmpty(0).Min();
                if (line > 0)
                {
                    // a ring of classes of std/ or of a folder alone that neither a lambda nor a call of the file closes is theirs, which
                    // their own checker judged
                    Report(ErrorIds.ReferenceCycle, line, $"`{(first ?? members[0]).Name}` can reach itself through strong fields, {path}, {(ring.Any(step => step.Field.Mut) ? "one of them `mut`" : "one of them holding a lambda that takes the instance while it is built")}, and nothing would free such a ring ({rules})");
                }
            }
        }
    }

    /// <summary>
    /// R9: the classes an instance of which a lambda of the program captures, the file's, std/'s and those of the folders the file uses:
    /// every class the type of a captured variable holds (<see cref="ClassesHeld"/>), and of a type parameter every class a type argument
    /// that a call of the program gives it holds. <paramref name="firstUse"/> gets the line in the file where each class is first
    /// captured: the file's first lambda that captures it, or, where a lambda of <c>std/</c> or of a folder captures it only through a
    /// type argument a call of the file gives, the first call of the file that gives a type parameter on that way such an argument,
    /// since the checker of <c>std/</c> or of the folder does not see the file's calls; and each such lambda in
    /// <paramref name="byLambda"/> keeps, in its <c>Calls</c>, the line of that first call for each class it captures that way, the calls
    /// that open it.
    /// </summary>
    private HashSet<ClassSymbol> CapturedClasses(Dictionary<ClassSymbol, int> firstUse, List<CapturingLambda> byLambda)
    {
        var models = new List<SemanticModel> { model };
        models.AddRange(used.Values.Select(u => u.model));
        if (std is not null)
        {
            models.Add(std.model);
        }

        var arguments = TypeArguments(models.SelectMany(m => m.Calls));
        var theirs = TypeArguments(models.Where(m => !ReferenceEquals(m, model)).SelectMany(m => m.Calls));
        var all = new HashSet<ClassSymbol>();
        foreach (var m in models)
        {
            foreach (var (lambda, info) in m.Lambdas)
            {
                var met = new HashSet<TypeParameterSymbol>(ReferenceEqualityComparer.Instance);
                var reached = CapturedBy(info, arguments, met);
                all.UnionWith(reached);
                var functions = new List<FunctionType>();
                foreach (var v in info.Captures)
                {
                    FunctionTypesHeld(v.Type, functions, []);
                }

                var calls = new Dictionary<ClassSymbol, int>();
                byLambda.Add(new CapturingLambda(info.Type, new HashSet<ClassSymbol>(reached), functions, info.Captures.Any(v => NamesTypeParameter(v.Type)), ReferenceEquals(m, model) ? lambda.Line : 0, calls, info.Built));
                if (ReferenceEquals(m, model))
                {
                    foreach (var c in reached)
                    {
                        firstUse[c] = Math.Min(firstUse.GetValueOrDefault(c, int.MaxValue), lambda.Line);
                    }

                    continue;
                }

                // a lambda of std/ or of a folder: the classes it captures only through the type arguments the file's calls give
                reached.ExceptWith(CapturedBy(info, theirs, new HashSet<TypeParameterSymbol>(ReferenceEqualityComparer.Instance)));
                if (reached.Count == 0)
                {
                    continue;
                }

                foreach (var (call, given) in model.Calls)
                {
                    foreach (var argument in given.Map.Where(p => met.Contains(p.Key)).Select(p => p.Value))
                    {
                        var held = new HashSet<ClassSymbol>();
                        var seen = new HashSet<TypeParameterSymbol>(ReferenceEqualityComparer.Instance);
                        ClassesHeld(argument, held, [], p => seen.Add(p) && arguments.TryGetValue(p, out var list) ? list : []);
                        foreach (var c in held.Where(reached.Contains))
                        {
                            firstUse[c] = Math.Min(firstUse.GetValueOrDefault(c, int.MaxValue), call.Line);
                            calls[c] = Math.Min(calls.GetValueOrDefault(c, int.MaxValue), call.Line);
                        }
                    }
                }
            }
        }

        return all;
    }

    /// <summary>R9b: every type argument the calls give each type parameter.</summary>
    private static Dictionary<TypeParameterSymbol, List<KurzType>> TypeArguments(IEnumerable<(CallExpression Call, CallInfo Info)> calls)
    {
        var arguments = new Dictionary<TypeParameterSymbol, List<KurzType>>(ReferenceEqualityComparer.Instance);
        foreach (var (parameter, argument) in calls.SelectMany(c => c.Info.Map))
        {
            if (!arguments.TryGetValue(parameter, out var list))
            {
                arguments[parameter] = list = [];
            }

            list.Add(argument);
        }

        return arguments;
    }

    /// <summary>R9: the classes the variables a lambda captures hold, a type parameter's through <paramref name="arguments"/>, each type parameter read once, into <paramref name="met"/>.</summary>
    private HashSet<ClassSymbol> CapturedBy(LambdaInfo info, Dictionary<TypeParameterSymbol, List<KurzType>> arguments, HashSet<TypeParameterSymbol> met)
    {
        var reached = new HashSet<ClassSymbol>();
        foreach (var v in info.Captures)
        {
            ClassesHeld(v.Type, reached, [], p => met.Add(p) && arguments.TryGetValue(p, out var list) ? list : []);
        }

        return reached;
    }

    /// <summary>
    /// A ring of fields from <paramref name="start"/> back to it with a <c>mut</c> field on it, or a field that can hold a lambda which
    /// takes an instance while it is built (issue K1085, assumed); null where there is none.
    /// </summary>
    private static List<(ClassSymbol From, FieldSymbol Field, string Rule)>? RingThroughMut(ClassSymbol start, Func<ClassSymbol, List<(ClassSymbol To, FieldSymbol Field, string Rule, bool Built)>> edges)
    {
        // a search over (class, such a field met yet) from the start, back to the start with one met
        var queue = new Queue<(ClassSymbol At, bool Mut)>();
        var cameFrom = new Dictionary<(ClassSymbol, bool), ((ClassSymbol, bool) From, FieldSymbol Field, string Rule)>();
        queue.Enqueue((start, false));
        var seen = new HashSet<(ClassSymbol, bool)> { (start, false) };
        while (queue.Count > 0)
        {
            var (at, mut) = queue.Dequeue();
            foreach (var (to, field, rule, built) in edges(at))
            {
                var next = (to, mut || field.Mut || built);
                if (ReferenceEquals(to, start) && next.Item2)
                {
                    var ring = new List<(ClassSymbol, FieldSymbol, string)> { (at, field, rule) };
                    for (var step = (at, mut); cameFrom.TryGetValue(step, out var back); step = back.From)
                    {
                        ring.Insert(0, (back.From.Item1, back.Field, back.Rule));
                    }

                    return ring;
                }

                if (seen.Add(next))
                {
                    cameFrom[next] = ((at, mut), field, rule);
                    queue.Enqueue(next);
                }
            }
        }

        return null;
    }

    /// <summary>
    /// The type arguments of a data type a field reaches, as <see cref="HasText"/> judges them: a data type met again in a walk is read
    /// through these alone, so that the walk of a type that holds itself with other arguments, <c>data Node&lt;T&gt;(int V,
    /// Node&lt;List&lt;T&gt;&gt;? Next)</c>, ends, and what it holds through its arguments is still found. Of a type argument of which a field takes
    /// only the type of a field (T33), it holds a value of that type and none of the argument.
    /// </summary>
    private static IEnumerable<KurzType> HeldArguments(DataType d) => ParametersIn(d.Symbol).Select(p => SubstituteData(d, new TypeParameterType(p)));

    /// <summary>
    /// R2, T19: the instances of the file's generic classes that generic code alone makes, <c>Box&lt;Shape&gt;</c> of a <c>Box&lt;T&gt;</c> in the body
    /// of <c>Keep&lt;T&gt;</c> that the program calls as <c>Keep&lt;Shape&gt;</c>, or in a method of <c>Outer&lt;T&gt;</c> that it names as
    /// <c>Outer&lt;Shape&gt;</c>, so that a ring one of them closes is found (<see cref="CheckReferenceCycles"/>; issue K1382): each instance that
    /// names a type parameter, with the type arguments put in that a call or an instance gives, until none is new. An instance or a call gives
    /// its type arguments once on the way to an instance, so that <c>Wrap&lt;List&lt;T&gt;&gt;</c> in a method of <c>Wrap&lt;T&gt;</c> is read for
    /// <c>Wrap&lt;int&gt;</c> and not again for the instance that makes. A program whose type arguments grow without end has its error already.
    /// </summary>
    private void MakeInstancesOfGenericCode()
    {
        if (classDeclared.Any(c => c.Runaway) || diagnostics.Items.Any(d => d.Id == ErrorIds.GrowingTypeArgument))
        {
            return;
        }

        static HashSet<object> Way(IEnumerable<object> givers) => new(givers, ReferenceEqualityComparer.Instance);
        var calls = model.Calls.Select(c => c.Info.Map).Where(m => m.Count > 0).Select(m => (Map: m, Way: Way([m]))).ToList();
        var ways = classDeclared.SelectMany(c => c.Instances).ToDictionary(i => i, i => Way([i])); // the instances and calls that gave each its type arguments
        for (var made = 0; made != ways.Count;)
        {
            made = ways.Count;
            var given = calls.Concat(ways.Select(w => (w.Key.Map, Way: w.Value))).SelectMany(g => g.Map.Keys.Select(p => (Parameter: p, Giver: g))).ToLookup(g => g.Parameter, g => g.Giver);
            foreach (var (open, way) in ways.ToList())
            {
                foreach (var giver in given.Where(g => open.TypeArguments.Any(a => Types.Mentions(a, g.Key))).SelectMany(g => g).Where(g => !way.Overlaps(g.Way)).ToList())
                {
                    if (ways.TryAdd(open.Declared.Instance([.. open.TypeArguments.Select(a => Types.Substitute(a, giver.Map))]), Way(way.Concat(giver.Way))))
                    {
                        foreach (var member in classDeclared.SelectMany(c => c.Instances).ToList()) // an instance its fields and methods name
                        {
                            ways.TryAdd(member, Way(way.Concat(giver.Way)));
                        }
                    }
                }
            }
        }
    }

    /// <summary>T19: every class of the program that the file declares, and of a generic one each instance made of it, <c>Box&lt;Shape&gt;</c>, a class of its own.</summary>
    private IEnumerable<ClassSymbol> ClassesMade() => classDeclared.SelectMany(c => c.Instances.Prepend(c));

    /// <summary>
    /// The classes a value of the type holds strongly: itself and every class derived from it, the items of a list, the keys and values
    /// of a map, the cases of a union and the fields of a data value and of the types derived from it (<see cref="PartsOf"/>), and where <paramref name="arguments"/> is given, what the types it
    /// gives a type parameter hold (R9); it gives a type parameter met before none; where <paramref name="faces"/> is given, the classes
    /// it holds through an interface's type go there instead (R8); a named union in <paramref name="entered"/> adds nothing, so one that
    /// holds itself through a list or a map ends (D22).
    /// </summary>
    private void ClassesHeld(KurzType type, HashSet<ClassSymbol> reached, HashSet<DataSymbol> path, Func<TypeParameterSymbol, IEnumerable<KurzType>>? arguments = null, HashSet<ClassSymbol>? faces = null, HashSet<UnionSymbol>? entered = null)
    {
        entered ??= [];
        switch (type)
        {
            case ClassType c:
                reached.Add(c.Symbol); // a class of std/ or of a folder is in no table of the file's classes (W1)
                reached.UnionWith(ClassesMade().Where(x => x.HasBaseOrIs(c.Symbol))); // K6: an instance of a derived class stands where its base does
                break;
            case InterfaceType face:
                (faces ?? reached).UnionWith(ClassesMade().Where(x => x.Implements(face.Symbol))); // R8: any class of the program that implements it
                break;
            case ListType l:
                ClassesHeld(l.Element, reached, path, arguments, faces, entered);
                break;
            case MapType m:
                ClassesHeld(m.Key, reached, path, arguments, faces, entered);
                ClassesHeld(m.Value, reached, path, arguments, faces, entered);
                break;
            case UnionType { Named: { } n } when !entered.Add(n):
                break;
            case UnionType u:
                foreach (var c in u.Cases)
                {
                    ClassesHeld(c, reached, path, arguments, faces, entered);
                }

                break;
            case DataType d when path.Add(d.Symbol):
                foreach (var held in PartsOf(d))
                {
                    ClassesHeld(held, reached, path, arguments, faces, entered);
                }

                break;
            case DataType d:
                foreach (var a in HeldArguments(d))
                {
                    ClassesHeld(a, reached, path, arguments, faces, entered);
                }

                break;
            case TypeParameterType p when arguments is not null:
                foreach (var a in arguments(p.Symbol))
                {
                    ClassesHeld(a, reached, path, arguments, faces, entered);
                }

                break;
            default:
                break;
        }
    }

    /// <summary>
    /// R2: the fields of the <c>data</c> values on the way from a value of the type to an instance of <paramref name="to"/>, or to a function
    /// value of which <paramref name="takes"/> says that a lambda with such an instance can be one, for the text of a ring, in the order
    /// <see cref="ClassesHeld"/> walks them; null where no way leads there.
    /// </summary>
    private List<string>? DataWay(KurzType type, ClassSymbol to, Func<FunctionType, bool> takes, HashSet<DataSymbol> path, HashSet<UnionSymbol> entered)
    {
        List<string>? First(IEnumerable<KurzType> types) => types.Select(t => DataWay(t, to, takes, path, entered)).FirstOrDefault(w => w is not null);
        switch (type)
        {
            case ClassType c:
                return to.HasBaseOrIs(c.Symbol) ? [] : null;
            case InterfaceType face:
                return to.Implements(face.Symbol) ? [] : null;
            case FunctionType f:
                return takes(f) ? [] : null;
            case ListType l:
                return First([l.Element]);
            case MapType m:
                return First([m.Key, m.Value]);
            case UnionType { Named: { } n } when !entered.Add(n):
                return null;
            case UnionType u:
                return First(u.Cases);
            case DataType d when path.Add(d.Symbol):
                foreach (var field in d.Symbol.Fields)
                {
                    if (First([SubstituteData(d, field.Type)]) is { } way)
                    {
                        return [$"`{d}.{field.Name}`", .. way];
                    }
                }

                return First(DerivedFrom(d.Symbol));
            case DataType d:
                // met again with other arguments, `Box<Node>` inside `Box<Box<Node>>`: read through these alone (HeldArguments), each by the field that holds it
                foreach (var p in ParametersIn(d.Symbol))
                {
                    if (First([SubstituteData(d, new TypeParameterType(p))]) is { } way)
                    {
                        return [$"`{d}.{FieldOf(d.Symbol, p)}`", .. way];
                    }
                }

                return null;
            default:
                return null;
        }
    }

    /// <summary> R9: a lambda of the program, its type, the classes its captures hold and the function types its captures can hold; R9
    /// (assumed): whether the type of a capture names a type parameter, which a call can make any function type; its line where the file
    /// holds it, 0 where <c>std/</c> or a folder does; and where <c>std/</c> or a folder holds it, each class it captures only through a
    /// type argument a call of the file gives, with the line of the first such call; and the class of the instance it takes while that
    /// instance is built (issue K1085, assumed; <see cref="LambdaInfo"/>).
    /// </summary>
    private sealed record CapturingLambda(FunctionType Type, HashSet<ClassSymbol> Classes, List<FunctionType> Functions, bool Open, int Line,
        Dictionary<ClassSymbol, int> Calls, ClassSymbol? Built);

    /// <summary>R9: the function types a value of the type can hold, at any depth, as <see cref="HoldsFunctionValue"/> finds them.</summary>
    private void FunctionTypesHeld(KurzType type, List<FunctionType> into, HashSet<DataSymbol> path) => FunctionTypesHeld(type, into, path, []);

    /// <summary>The walk of <see cref="FunctionTypesHeld(KurzType, List{FunctionType}, HashSet{DataSymbol})"/>: a named union entered already adds nothing, so one that holds itself through a list or a map ends (D22).</summary>
    private void FunctionTypesHeld(KurzType type, List<FunctionType> into, HashSet<DataSymbol> path, HashSet<UnionSymbol> entered)
    {
        switch (type)
        {
            case FunctionType f:
                into.Add(f);
                break;
            case ListType l:
                FunctionTypesHeld(l.Element, into, path, entered);
                break;
            case MapType m:
                FunctionTypesHeld(m.Key, into, path, entered);
                FunctionTypesHeld(m.Value, into, path, entered);
                break;
            case UnionType { Named: { } n } when !entered.Add(n):
                break;
            case UnionType u:
                foreach (var c in u.Cases)
                {
                    FunctionTypesHeld(c, into, path, entered);
                }

                break;
            case DataType d when path.Add(d.Symbol):
                foreach (var held in PartsOf(d))
                {
                    FunctionTypesHeld(held, into, path, entered);
                }

                break;
            case DataType d:
                foreach (var a in HeldArguments(d))
                {
                    FunctionTypesHeld(a, into, path, entered);
                }

                break;
        }
    }

    /// <summary>R9 (assumed): whether a type names a type parameter at any depth, so that a lambda of it, or a value of it that a lambda
    /// captures, can be or hold a lambda of any type.</summary>
    private static bool NamesTypeParameter(KurzType type) => type switch
    {
        TypeParameterType => true,
        ListType l => NamesTypeParameter(l.Element),
        MapType m => NamesTypeParameter(m.Key) || NamesTypeParameter(m.Value),
        DataType d => d.TypeArguments.Any(NamesTypeParameter),
        UnionType { Named: not null } => false, // D22: one the build reads holds no type parameter (Types.Substitute), and one that holds itself through a list ends here
        UnionType u => u.Cases.Any(NamesTypeParameter),
        FunctionType f => f.Parameters.Any(NamesTypeParameter) || NamesTypeParameter(f.Result),
        _ => false,
    };

    /// <summary>Whether a value of the type holds a function value, outside the instances of classes, whose own fields are judged as theirs.</summary>
    private bool HoldsFunctionValue(KurzType type, HashSet<DataSymbol> path) => HoldsFunctionValue(type, path, [], PartsOf);

    /// <summary>
    /// The walk of <see cref="HoldsFunctionValue(KurzType, HashSet{DataSymbol})"/>: a named union entered already adds nothing, so one that
    /// holds itself through a list or a map ends (D22); a type parameter holds one where <paramref name="open"/> says that a call can make
    /// it a function type (<see cref="Lambda"/>); <paramref name="parts"/> gives what a data value holds itself (<see cref="PartsOf"/>).
    /// </summary>
    private static bool HoldsFunctionValue(KurzType type, HashSet<DataSymbol> path, HashSet<UnionSymbol> entered, Func<DataType, IEnumerable<KurzType>> parts, bool open = false) => type switch
    {
        FunctionType => true,
        TypeParameterType => open,
        ListType l => HoldsFunctionValue(l.Element, path, entered, parts, open),
        MapType m => HoldsFunctionValue(m.Key, path, entered, parts, open) || HoldsFunctionValue(m.Value, path, entered, parts, open),
        UnionType { Named: { } n } when !entered.Add(n) => false,
        UnionType u => u.Cases.Any(c => HoldsFunctionValue(c, path, entered, parts, open)),
        DataType d when path.Add(d.Symbol) => parts(d).Any(t => HoldsFunctionValue(t, path, entered, parts, open)),
        DataType d => HeldArguments(d).Any(a => HoldsFunctionValue(a, path, entered, parts, open)),
        _ => false,
    };

    /// <summary>A lambda as the checker read it (<see cref="LambdaInfo"/>).</summary>
    private static LambdaInfo Lambda(IReadOnlyList<VariableSymbol> parameters, IReadOnlyList<VariableSymbol> captures, FunctionType type, ClassSymbol? built = null) => new(parameters, captures, type, built);

    /// <summary> Whether a variable of one of <paramref name="types"/>, the types of a closure's captures, can hold a function value: a
    /// function value, or a type parameter, which a call can make a function type *(assumed)*, held directly or through a field of a
    /// <c>data</c> value, a case of a union, an item of a list or a key or a value of a map (R1; section 3, "A long chain"). The emitter
    /// asks it of each instantiation of a lambda with the types its type arguments give, so that a closure of a generic function takes the
    /// work list only where those arguments can make a capture hold a function value, the closure of <c>Keep&lt;int&gt;</c>, which holds
    /// an int alone, none (the reading). An instance of a class ends the walk, as its release puts it on a work list of its own
    /// *(assumed)*. One question for all the captures: a named union met once adds nothing when met again, and a data type met once adds
    /// only its type arguments when met again (<see cref="HeldArguments"/>), its fields being read once, so each declaration's fields and
    /// cases are read once, as rustc's query cache answers <c>needs_drop</c> once per type (issue K821). A type derived from one read is
    /// not asked: its value is a block, whose release has a work list of its own.
    /// </summary>
    internal static bool CapturesFunction(IEnumerable<KurzType> types)
    {
        HashSet<DataSymbol> path = [];
        HashSet<UnionSymbol> entered = [];
        return types.Any(t => HoldsFunctionValue(t, path, entered, d => d.Symbol.Fields.Select(f => SubstituteData(d, f.Type)), open: true));
    }

    // ---- what the checker does not read of instances ------------------------------------------------

    /// <summary>Whether a value of the type holds an instance of a class at any depth, outside the instances themselves.</summary>
    private bool HoldsInstance(KurzType type, HashSet<DataSymbol> path) => HoldsInstance(type, path, []);

    /// <summary>The walk of <see cref="HoldsInstance(KurzType, HashSet{DataSymbol})"/>: a named union entered already adds nothing, so one that holds itself through a list or a map ends (D22).</summary>
    private bool HoldsInstance(KurzType type, HashSet<DataSymbol> path, HashSet<UnionSymbol> entered) => type switch
    {
        ClassType or InterfaceType or WeakRefType => true,
        ListType l => HoldsInstance(l.Element, path, entered),
        MapType m => HoldsInstance(m.Key, path, entered) || HoldsInstance(m.Value, path, entered),
        UnionType { Named: { } n } when !entered.Add(n) => false,
        UnionType u => u.Cases.Any(c => HoldsInstance(c, path, entered)),
        DataType d when path.Add(d.Symbol) => PartsOf(d).Any(t => HoldsInstance(t, path, entered)),
        DataType d => HeldArguments(d).Any(a => HoldsInstance(a, path, entered)),
        _ => false,
    };

    /// <summary> A5, A9, A15: a class instance's text is its <c>pub Text()</c>; one without <c>pub</c> is <c>not-visible</c> wherever <c>print</c>,
    /// an interpolation or <c>string.Join</c> (X6) uses it, inside the class too; <paramref name="join"/> names the call that joins,
    /// <c>string.Join</c> or a builder's <c>AppendJoin</c> (X15).
    /// </summary>
    private bool PrivateText(KurzType type, int line, string? join = null)
    {
        if (PrivateTextClass(type, []) is not { } c)
        {
            return false;
        }

        Report(ErrorIds.NotVisible, line, join is not null
            ? $"the `Text()` of `{c}` has no `pub`, and {join} reaches it from outside the type, inside it too (X6, A9, A15, D16)"
            : $"the `Text()` of `{c}` has no `pub`, and `print` and an interpolation reach it from outside the type, inside it too (A9, A15, D16)");
        return true;
    }

    private string? PrivateTextClass(KurzType type, HashSet<DataSymbol> path) => PrivateTextClass(type, path, []);

    /// <summary>The walk of <see cref="PrivateTextClass(KurzType, HashSet{DataSymbol})"/>: a named union entered already adds nothing, so one that holds itself through a list or a map ends (D22).</summary>
    private string? PrivateTextClass(KurzType type, HashSet<DataSymbol> path, HashSet<UnionSymbol> entered) => type switch
    {
        ClassType c when c.Symbol.TextMethod is { } text && (text.Declaration!.Modifiers & Modifiers.Pub) == 0 => c.Symbol.Name,
        DataType when Types.SecretOf(type) is not null => null, // H8: its text is `[secret]`
        DataType { Symbol.TextMethod: { } text } d => (text.Declaration!.Modifiers & Modifiers.Pub) == 0 ? d.Symbol.Name : null, // A5, D16: its own text, and not its fields'

        WeakRefType w => PrivateTextClass(w.Target, path, entered), // A4 with R3: the text of what its read gives
        ListType l => PrivateTextClass(l.Element, path, entered),
        MapType m => PrivateTextClass(m.Key, path, entered) ?? PrivateTextClass(m.Value, path, entered),
        UnionType { Named: { } n } when !entered.Add(n) => null,
        UnionType u => u.Cases.Select(c => PrivateTextClass(c, path, entered)).FirstOrDefault(c => c is not null),
        DataType d when path.Add(d.Symbol) => PartsOf(d).Select(t => PrivateTextClass(t, path, entered)).FirstOrDefault(c => c is not null),
        DataType d => HeldArguments(d).Select(a => PrivateTextClass(a, path, entered)).FirstOrDefault(c => c is not null),
        _ => null,
    };
}
