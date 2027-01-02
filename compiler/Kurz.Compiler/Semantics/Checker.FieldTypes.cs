using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary>
/// T33, D25: <c>V.FieldType&lt;KeyAttribute&gt;</c>, the type of the one field of <c>V</c> with the attribute (section 4; issue K1190, assumed), as Rust's
/// associated type and Zig's <c>@FieldType</c>. In generic code it is a type parameter that <c>V</c>'s type decides
/// (<see cref="TypeParameterSymbol.FieldType"/>), and for a type without one such field it is no type: that is reported where a type is
/// written or made that needs it, <c>Ref&lt;Note&gt;</c>, and in the copy of a function that names one with its type parameter, so that no
/// other place has to ask.
/// </summary>
public sealed partial class Checker
{
    /// <summary>The types that were written before the attributes of the fields were known, and the attributes written so, each with its line.</summary>
    private readonly List<(KurzType Type, bool Mark, int Line)> unjudgedFieldTypes = [];

    /// <summary>Whether the attributes of every field of the file are known (<see cref="ResolveAttributes"/>).</summary>
    private bool attributesKnown;

    /// <summary>The type <c>V.FieldType&lt;A&gt;</c> of a type parameter, or of the type that a copy binds to it; null for any other dotted name.</summary>
    private KurzType? FieldTypeWritten(NamedType n)
    {
        var dot = n.Name.LastIndexOf('.');
        var name = n.Name[..dot];
        if (n.Name[(dot + 1)..] != "FieldType"
            || (onText?.Original.TypeParameters.FirstOrDefault(p => p.Name == name) is { Constant: null } own ? new TypeParameterType(own)
                : BoundType(name) ?? (TypeParameter(name) is { Constant: null } p ? new TypeParameterType(p) : null)) is not { } of)
        {
            return null;
        }

        if (n.TypeArguments.Count != 1)
        {
            Report(ErrorIds.Syntax, n.Line, $"`{n.Name}` takes the type of one attribute, `{n.Name}<KeyAttribute>` (T33, D25)");
            return Types.Error;
        }

        var written = Resolve(n.TypeArguments[0]);
        if (Types.IsError(written) || written is not DataType { Symbol: var mark })
        {
            if (!Types.IsError(written))
            {
                AttributeOf(written, n.Line); // no `data` type is no attribute, which this reports
            }

            return Types.Error;
        }

        if (!attributesKnown)
        {
            unjudgedFieldTypes.Add((written, true, n.Line)); // the base of the attribute's type may stand behind this line
        }
        else if (AttributeOf(written, n.Line) is null)
        {
            return Types.Error;
        }

        if (of is TypeParameterType)
        {
            NameInText(Types.FieldType(of, mark), n.Line);
            return Types.FieldType(of, mark);
        }

        if (WhyNoFieldType(of, mark, n.Name) is { } why)
        {
            ReportNoFieldType(why, n.Line);
            return Types.Error;
        }

        return Types.FieldType(of, mark);
    }

    /// <summary>
    /// A <c>data</c> type as it is written or made: false, and reported, where the type of one of its fields, or of a field that one of these
    /// holds, is <c>V.FieldType&lt;A&gt;</c> of a type that has no one such field. In generic code, the function that names the type is
    /// checked in its copies.
    /// </summary>
    private bool HoldsFieldTypes(DataType type, int line)
    {
        if (!attributesKnown)
        {
            unjudgedFieldTypes.Add((type, false, line));
            return true;
        }

        if (!type.Symbol.IsGeneric)
        {
            return true; // its fields were written with their types, each judged at its line
        }

        if (type.TypeArguments.Any(NamesTypeParameter))
        {
            NameInText(type, line);
            return true;
        }

        if (FaultIn(type, []) is { } why)
        {
            ReportNoFieldType(why, line);
            return false;
        }

        return true;
    }

    /// <summary>What was written before the attributes of the fields were known.</summary>
    private void JudgeFieldTypes()
    {
        attributesKnown = true;
        foreach (var (type, mark, line) in unjudgedFieldTypes)
        {
            if (mark)
            {
                AttributeOf(type, line);
            }
            else
            {
                HoldsFieldTypes((DataType)type, line);
            }
        }

        unjudgedFieldTypes.Clear();
    }

    /// <summary>The types that a copy's call gave its parameters and its result, which nothing of the copy's text names: false, and reported, where one has a field with no type.</summary>
    private bool JudgeSignature(Copy copy)
    {
        foreach (var type in copy.Symbol.Parameters.Select(p => p.Type).Append(copy.Symbol.ReturnType))
        {
            foreach (var held in DataTypesIn(type))
            {
                if (!HoldsFieldTypes(held, copy.Outermost.Origin.Line))
                {
                    return false; // one error for the copy
                }
            }
        }

        return true;
    }

    /// <summary>
    /// T33: a function that names such a type with its own type parameter is checked in the copies its calls make, as one that reads its type
    /// is. A generic class is checked once for all its types, so the build does not read one there.
    /// </summary>
    private void NameInText(KurzType type, int line)
    {
        if (!HoldsType(type, NeedsFieldType))
        {
            return;
        }

        if (classDeclared.FirstOrDefault(c => c.TypeParameters.Any(p => Types.Mentions(type, p))) is { } owner)
        {
            NotSupported(line, $"`{type.Text}` in the generic {(owner.IsActor ? "actor" : "class")} `{owner.Name}`, whose text is checked once for all its types (T33, T19)");
        }
        else if ((checking ?? resultOf) is { IsGeneric: true, Copied: false } f)
        {
            readers.Add(f);
        }
    }

    /// <summary>Whether the type is the type of a field of a type parameter, or a <c>data</c> type with a field that is or holds one.</summary>
    private static bool NeedsFieldType(KurzType type) =>
        type is TypeParameterType { Symbol.FieldOf: not null }
        || (type is DataType { Symbol: { IsGeneric: true } symbol } && NeedsFieldType(symbol, []));

    private static bool NeedsFieldType(DataSymbol symbol, HashSet<DataSymbol> seen) =>
        seen.Add(symbol) && symbol.Fields.Any(f => HoldsType(f.Type, t => t is TypeParameterType { Symbol.FieldOf: not null } || (t is DataType { Symbol: { IsGeneric: true } inner } && NeedsFieldType(inner, seen))));

    /// <summary>Whether the type, or one written inside of it, is one that <paramref name="wanted"/> takes.</summary>
    private static bool HoldsType(KurzType type, Func<KurzType, bool> wanted) => wanted(type) || type switch
    {
        ListType l => HoldsType(l.Element, wanted),
        MapType m => HoldsType(m.Key, wanted) || HoldsType(m.Value, wanted),
        DataType d => d.TypeArguments.Any(t => HoldsType(t, wanted)),
        UnionType { Named: null } u => u.Cases.Any(c => HoldsType(c, wanted)),
        ConditionalType c => HoldsType(c.Case, wanted),
        FunctionType f => f.Parameters.Append(f.Result).Any(t => HoldsType(t, wanted)),
        ClassType c => Types.ClassArguments(c.Symbol).Any(t => HoldsType(t, wanted)),
        ActorType a => Types.ClassArguments(a.Symbol).Any(t => HoldsType(t, wanted)),
        WeakRefType w => Types.ClassArguments(w.Target.Symbol).Any(t => HoldsType(t, wanted)),
        PointerType p => HoldsType(p.Pointee, wanted),
        AtomicType { Pointee: { } pointee } => HoldsType(pointee, wanted),
        CFunctionType f => f.Parameters.Append(f.Result).Any(t => HoldsType(t, wanted)),
        _ => false,
    };

    /// <summary>The first field of a <c>data</c> type that holds a value of its type parameter (<see cref="ParametersIn"/>).</summary>
    private static string FieldOf(DataSymbol symbol, TypeParameterSymbol parameter) =>
        symbol.Fields.First(f => HoldsType(f.Type, t => t is TypeParameterType { Symbol: var held } && held == parameter)).Name;

    /// <summary>The type parameters that the fields of a <c>data</c> type name, each once: the type of a parameter's field is one of its own (T33).</summary>
    private static List<TypeParameterSymbol> ParametersIn(DataSymbol symbol)
    {
        var found = new List<TypeParameterSymbol>();
        foreach (var field in symbol.Fields)
        {
            HoldsType(field.Type, t =>
            {
                if (t is TypeParameterType { Symbol: var p } && !found.Contains(p))
                {
                    found.Add(p);
                }

                return false;
            });
        }

        return found;
    }

    /// <summary>The <c>data</c> types with type arguments that are written inside of a type, itself among them.</summary>
    private static List<DataType> DataTypesIn(KurzType type)
    {
        var found = new List<DataType>();
        HoldsType(type, t =>
        {
            if (t is DataType { TypeArguments.Count: > 0 } d)
            {
                found.Add(d);
            }

            return false;
        });
        return found;
    }

    /// <summary>
    /// Why a field that <paramref name="type"/> holds has no type, null where each has one: the first field of a type parameter's field type
    /// whose type argument has no one field with the attribute, or whose type is reached again through itself, which no value ends.
    /// <paramref name="seen"/> holds the types the walk came to, each asked once, so that one that holds itself ends it; one that holds itself with
    /// other type arguments each time has no last one, and is asked up to <see cref="LongestHeld"/> and <see cref="MostHeld"/>.
    /// </summary>
    private static (string Id, string Text)? FaultIn(DataType type, HashSet<string> seen)
    {
        if (!type.Symbol.IsGeneric || type.Text.Length > LongestHeld || seen.Count > MostHeld || !seen.Add(type.Text))
        {
            return null;
        }

        var map = type.Symbol.TypeParameters.Zip(type.TypeArguments).ToDictionary(p => p.First, p => p.Second);
        foreach (var field in type.Symbol.Fields)
        {
            (string Id, string Text)? fault = null;
            HoldsType(field.Type, t =>
            {
                fault ??= t is TypeParameterType { Symbol.FieldOf: var (of, mark) } && map.TryGetValue(of, out var given) ? WhyNoFieldType(given, mark, type.Text) ?? Circle(type, field, given, mark)
                    : t is DataType { TypeArguments.Count: > 0 } d && Types.Substitute(d, map) is DataType inner ? FaultIn(inner, seen) : null;
                return fault is not null;
            });
            if (fault is not null)
            {
                return fault;
            }
        }

        return null;
    }

    /// <summary>
    /// The error of a field that takes the type of a field which holds the type that takes it. That field's type is the error type from here on,
    /// so that the circle is said once and a walk over the types ends.
    /// </summary>
    private static (string Id, string Text)? Circle(DataType type, FieldSymbol field, KurzType given, DataSymbol mark)
    {
        if (given is not DataType { Symbol: var symbol } || !Reaches(Types.FieldType(given, mark), type, []))
        {
            return null;
        }

        symbol.InCircle = true;
        return (ErrorIds.TypeMismatch, $"the type of `{type.Text}.{field.Name}` needs itself: it is the type of the field of `{given.Text}` with `[{Bracketed(mark)}]`, which holds `{type.Text}` (T33, D25)");
    }

    /// <summary>Whether a value of the type holds one of <paramref name="wanted"/> itself, through the fields of its <c>data</c> types and the cases of its unions, or a larger type each time.</summary>
    private static bool Reaches(KurzType type, DataType wanted, HashSet<string> seen) => type switch
    {
        DataType d when Types.Same(d, wanted) => true,
        DataType d => d.Text.Length > LongestHeld || (seen.Add(d.Text) && d.Symbol.Fields.Any(f => Reaches(SubstituteData(d, f.Type), wanted, seen))),
        UnionType { Named: { } n } when !seen.Add(n.Name) => false,
        UnionType u => u.Cases.Any(c => Reaches(c, wanted, seen)),
        _ => false,
    };

    /// <summary>The longest name of a type that <see cref="Reaches"/> looks into: a type that holds itself with a larger type argument each time has no last one, and the work of the walk is the cube of this.</summary>
    private const int LongestHeld = 600;

    /// <summary>How many types <see cref="FaultIn"/> asks: with two such type arguments their number doubles with each, long before a name is too long.</summary>
    private const int MostHeld = 1000;

    /// <summary>Why <paramref name="of"/> has no one field with the attribute, as the error of <paramref name="needed"/>, the type that takes its type; null where it has.</summary>
    private static (string Id, string Text)? WhyNoFieldType(KurzType of, DataSymbol mark, string needed) => of switch
    {
        TypeParameterType => null, // generic code, whose copies ask again
        ErrorType => null, // said where it is written (E1)
        DataType d => Types.MarkedFields(d.Symbol, mark).Count switch
        {
            1 => null,
            0 => (ErrorIds.TypeMismatch, $"`{of.Text}` has no field with `[{Bracketed(mark)}]`, whose type `{needed}` takes (T33, D25)"),
            var many => (ErrorIds.TypeMismatch, $"`{of.Text}` has {many} fields with `[{Bracketed(mark)}]`, and `{needed}` takes the type of the one that has it (T33, D25)"),
        },
        _ => (ErrorIds.KindNotRead, $"`{of.Text}` has no fields, and `{needed}` takes the type of the field of a `data` type with `[{Bracketed(mark)}]` (T33, D25)"),
    };

    /// <summary>D25: an attribute's name as the brackets take it, <c>Key</c> of <c>KeyAttribute</c>.</summary>
    private static string Bracketed(DataSymbol mark) =>
        mark.Name.Length > AttributeBase.Length && mark.Name.EndsWith(AttributeBase, StringComparison.Ordinal) ? mark.Name[..^AttributeBase.Length] : mark.Name;

    /// <summary>The error at the line that writes or makes the type, and in a copy at the call that made the outermost one, as for a kind that no arm takes.</summary>
    private void ReportNoFieldType((string Id, string Text) why, int line)
    {
        if (CurrentCopy() is { } copy)
        {
            Report(why.Id, copy.Outermost.Origin.Line, $"`{copy.Outermost.Symbol.FullName}`: {why.Text}");
        }
        else
        {
            Report(why.Id, line, why.Text);
        }
    }
}
