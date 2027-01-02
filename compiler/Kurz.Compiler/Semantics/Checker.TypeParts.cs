using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary> T33: the parts of a type beyond its fields, in generic code: <c>T.Item</c>, the type of a list's items, <c>T.Key</c> and <c>T.Value</c>
/// of a map, <c>T.Inner</c>, a nullable type without its <c>null</c>, each a type that stands where a type does, and <c>T.Cases</c>, the cases of a
/// union, which a loop walks as it walks <c>T.Fields</c> (section 4, the parts assumed).
/// </summary>
public sealed partial class Checker
{
    /// <summary>A part of a type on the text of a generic function, a type of its own that is no type parameter of the function, as <c>f.Type</c> is there (<see cref="KeepFieldTypeOfText"/>).</summary>
    private readonly Dictionary<(TypeParameterSymbol Of, string Part), TypeParameterType> partsOnText = [];

    /// <summary>T33: the members of a type parameter that are types.</summary>
    private static bool IsTypePart(string member) => member is "Item" or "Key" or "Value" or "Inner";

    /// <summary>
    /// The type <c>T.Item</c>, <c>T.Key</c>, <c>T.Value</c> or <c>T.Inner</c> of the type a copy binds to <c>T</c>, which is <c>kind-not-read</c> for a type
    /// of another kind; null for any other dotted name. A function that names one is checked in its copies alone. It stands in the body of a
    /// function: a signature, a field and a generic class are read once for every type, and say <c>not supported</c>.
    /// </summary>
    private KurzType? PartWritten(NamedType n)
    {
        var dot = n.Name.LastIndexOf('.');
        var (name, part) = (n.Name[..dot], n.Name[(dot + 1)..]);
        if (!IsTypePart(part))
        {
            return null;
        }

        var inCopy = onText?.Original.TypeParameters.FirstOrDefault(p => p.Name == name && p.Constant is null);
        var bound = inCopy is null ? BoundType(name) : null;
        var parameter = inCopy ?? (bound is null && TypeParameter(name) is { Constant: null } p ? p : null);
        if (bound is null && parameter is null)
        {
            return null;
        }

        if (n.TypeArguments.Count > 0)
        {
            Report(ErrorIds.Syntax, n.Line, $"`{n.Name}` takes no type arguments (T33, T17)");
            return Types.Error;
        }

        if (bound is not null)
        {
            return CurrentCopy() is { } copy ? PartOf(copy, name, part, bound, n.Line) : null;
        }

        if (inCopy is null && !ReadsPart(parameter!, n))
        {
            return Types.Error;
        }

        if (!partsOnText.TryGetValue((parameter!, part), out var onItsText))
        {
            partsOnText[(parameter!, part)] = onItsText = new TypeParameterType(new TypeParameterSymbol(n.Name, n.Line));
        }

        return onItsText;
    }

    /// <summary>Whether the text being read takes a part of the type parameter, the body of a generic function, which then reads its type; reported where it does not.</summary>
    private bool ReadsPart(TypeParameterSymbol parameter, NamedType n)
    {
        if (classDeclared.FirstOrDefault(c => c.TypeParameters.Contains(parameter)) is { } owner)
        {
            NotSupported(n.Line, $"`{n.Name}` in the generic {(owner.IsActor ? "actor" : "class")} `{owner.Name}`, whose text is checked once for all its types (T33, T19)");
            return false;
        }

        if (checking is not { IsGeneric: true, Copied: false } f)
        {
            NotSupported(n.Line, $"`{n.Name}` outside the body of a function: in a signature, a field or a limit (T33)");
            return false;
        }

        readers.Add(f);
        return true;
    }

    private KurzType PartOf(Copy copy, string name, string part, KurzType bound, int line)
    {
        if (HasNoKind(name, part, bound, line) || SecretInCopy(copy, bound, name, part))
        {
            return Types.Error;
        }

        var (read, what) = part switch
        {
            "Item" => ((bound as ListType)?.Element, "the type of an item of a `List<V>`"),
            "Key" => ((bound as MapType)?.Key, "the type of a key of a `Map<K, V>`"),
            "Value" => ((bound as MapType)?.Value, "the type of a value of a `Map<K, V>`"),
            _ => (Types.NonNull(bound), "a nullable type without its `null`"),
        };
        if (read is null)
        {
            ReportOtherKind(copy, bound, $"`{name}.{part}` in `{copy.Original.FullName}` is {what}");
        }

        return read ?? Types.Error;
    }

    /// <summary>
    /// T33: a part of a type that a copy's type does not have, <c>kind-not-read</c> at the call that made the outermost copy, as a <c>match</c> on
    /// <c>T.Kind</c> with no arm for it is (<see cref="ReportKindNotRead"/>); into the copy's own list.
    /// </summary>
    private void ReportOtherKind(Copy copy, KurzType bound, string read)
    {
        var outermost = copy.Outermost;
        Report(
            ErrorIds.KindNotRead,
            outermost.Origin.Line,
            $"`{outermost.Symbol.FullName}`: {Named(copy, bound)} is of the kind `TypeKind.{KindOf(bound)}`, and {read} alone (T33)");
    }

    /// <summary> T33: a pass for each field that a loop over <c>T.Fields</c> walks, the primary constructor's, then the <c>pub</c> fields of the body
    /// (section 4), or for each case that one over <c>T.Cases</c> does, or each value that one over <c>T.Values</c> does; null, and reported, for a type of
    /// another kind.
    /// </summary>
    private List<FieldPass>? PassesOver(string variable, string name, string member, KurzType bound, Copy copy, int line)
    {
        if (member == "Fields")
        {
            return WalkedBy(name, bound, copy, line) is { } walked
                ? [.. walked.Symbol.Fields.Where(f => f.IsPub).Select(f => new FieldPass(variable, name, walked, f, SubstituteData(walked, f.Type)))]
                : null;
        }

        if (member == "Values")
        {
            return ValuesWalked(variable, name, bound, copy, line);
        }

        var union = Types.NonNull(bound) is null ? bound as UnionType : null;
        if (HasNoKind(name, member, bound, line) || ((union is not null || Types.SecretOf(bound) is not null) && SecretInCopy(copy, bound, name, member)))
        {
            return null;
        }

        if (union is null)
        {
            ReportOtherKind(copy, bound, $"`{name}.Cases` in `{copy.Original.FullName}` walks the cases of a union");
            return null;
        }

        return [.. CasesOf(union).Select(c => new FieldPass(variable, name, null, c, c.Type))];
    }

    /// <summary>
    /// The cases of a union as the fields a pass reads, each by its type's name with the attributes before it: of a named union in the order of its
    /// declaration (D22), of one written with <c>|</c> its first case and then the others by their names, since the order of those is no part of
    /// the type (D9).
    /// </summary>
    private static IEnumerable<FieldSymbol> CasesOf(UnionType union)
    {
        var cases = union.Named is null ? union.Cases.Take(1).Concat(union.Cases.Skip(1).OrderBy(c => c.Linked, StringComparer.Ordinal)) : union.Cases;
        return cases.Select((type, i) =>
        {
            var read = new FieldSymbol(type.Text, type, false, false, union.Named?.Line ?? 0);
            read.Attributes.AddRange(union.Named?.CaseAttributes[i] ?? []);
            return read;
        });
    }

    /// <summary>T33: the members of a type parameter that a loop walks, one pass for each part, and that <c>Count</c> counts.</summary>
    private static bool IsWalked(string member) => member is "Fields" or "Cases" or "Values";

    /// <summary> T33: a pass for each value of an <c>enum</c> and each name of a flags type, in the order of the declaration (section 4: "<c>T.Values</c> with a
    /// <c>Name</c> and a <c>Number</c> for each value"; the pass, assumed); null, and reported, for a type of another kind.
    /// </summary>
    private List<FieldPass>? ValuesWalked(string variable, string name, KurzType bound, Copy copy, int line)
    {
        if (HasNoKind(name, "Values", bound, line) || (Types.SecretOf(bound) is not null && SecretInCopy(copy, bound, name, "Values")))
        {
            return null;
        }

        var (names, marks, declaration) = bound switch
        {
            EnumType { Symbol: var e } => (e.Values, e.Attributes, e.Declaration),
            FlagsType { Symbol: var f } => (f.Names, f.Attributes, f.Declaration),
            _ => (null, null, null),
        };
        if (names is null)
        {
            ReportOtherKind(copy, bound, $"`{name}.Values` in `{copy.Original.FullName}` walks the values of an `enum` or the names of a `flags` type");
            return null;
        }

        return [.. names.Select((of, i) =>
        {
            var read = new FieldSymbol(of, bound, false, false, declaration!.Line);
            read.Attributes.AddRange(marks!.ElementAtOrDefault(i) ?? []);
            return new FieldPass(variable, name, null, read, bound, i);
        })];
    }

    /// <summary>
    /// T33: <c>v.Value</c> of a pass over values, a constant of the copy's type, and <c>v.Number</c>, its number, a constant <c>int</c> (D18, D19), which is
    /// <c>enum-number</c> where the declaration writes none, as <c>value.Number</c> is (D20).
    /// </summary>
    private Typed ValueMember(FieldPass pass, MemberAccess m)
    {
        if (pass.Type is FlagsType { Symbol: var flags })
        {
            var bit = flags.Bits.ElementAtOrDefault(pass.At); // the numbers of a declaration that breaks D19 are not read, and its error was reported
            return m.Member == "Value" ? new Typed(pass.Type, new FlagsConstant(bit)) : new Typed(Types.Int, new IntegerConstant(bit));
        }

        return m.Member == "Value" ? new Typed(pass.Type, new EnumConstant(pass.At))
            : pass.Type is EnumType { Symbol: { Numbered: true, Refused: false } numbered } ? new Typed(Types.Int, new IntegerConstant(numbered.Numbers[pass.At]))
            : MemberOf(pass.Type, "Number", m.Line);
    }
}
