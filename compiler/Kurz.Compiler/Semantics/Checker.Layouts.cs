using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary>
/// H13, H14: a value as the bytes of the same build of the program (section 12 of the record, "The binary format", the layout form):
/// <c>SameBuild.Write(value)</c> and <c>SameBuild.Read&lt;T&gt;(bytes)</c>.
/// </summary>
public sealed partial class Checker
{
    /// <summary> H13: the two functions of <c>SameBuild</c>, <c>Bytes Write&lt;T&gt;(T value)</c> and <c>T | OtherBuild | Invalid
    /// Read&lt;T&gt;(Bytes bytes)</c> (section 12, assumed).
    /// </summary>
    private Typed CheckSameBuildFunction(MemberAccess m, CallExpression c)
    {
        if (m.Member is not ("Write" or "Read"))
        {
            Report(ErrorIds.UnknownName, m.Line, $"`SameBuild` has no function `{m.Member}`: its functions are `SameBuild.Write(value)` and `SameBuild.Read<T>(bytes)` (H13, V10)");
            CheckArgumentsLoosely(c);
            return Typed.Error;
        }

        var parameter = new TypeParameterSymbol("T", c.Line);
        var value = new TypeParameterType(parameter);
        var bytes = new ListType(Types.Byte);
        var write = m.Member == "Write";
        var candidate = write
            ? new Candidate { Slots = [new Slot("value", value, false, false, true)], TypeParameters = [parameter], Result = bytes, Form = "Bytes Write<T>(T value)" }
            : new Candidate
            {
                Slots = [new Slot("bytes", bytes, false, false, false)],
                TypeParameters = [parameter],
                Result = new UnionType([value, new DataType(dataTypes["OtherBuild"], []), new DataType(dataTypes["Invalid"], [])]),
                Form = "T | OtherBuild | Invalid Read<T>(Bytes bytes)",
                RefusesTwice = true,
            };
        if (c.TypeArguments.Count == 1)
        {
            var written = new[] { ResolveTypeArgument(c.TypeArguments[0], $"`SameBuild.{m.Member}`") };
            candidate.Map = new Dictionary<TypeParameterSymbol, KurzType> { [parameter] = written[0] };
            candidate.WrittenTypeArguments = WrittenTypeArguments(c, [parameter], written); // T19, T33
        }
        else if (c.TypeArguments.Count > 1)
        {
            candidate.BindingError = $"`SameBuild.{m.Member}` takes one type argument (T19; E4 for another count)";
            candidate.BindingErrorId = ErrorIds.Syntax;
        }

        var typed = Record(c, write ? CallKind.LayoutWrite : CallKind.LayoutRead, Call([candidate], c, null, out var picked), picked);
        if (picked is null || typed.IsError || !picked.Map.TryGetValue(parameter, out var type))
        {
            return typed;
        }

        if (!write && NamesFault(type))
        {
            var (at, callee) = OfCopy("`SameBuild.Read`", c.Line);
            Report(ErrorIds.NoBytes, at, $"{callee} of `{type}`, whose own `OtherBuild` or `Invalid` the outcome would not tell from the one of the read (H14)");
            return Typed.Error;
        }

        return LacksBytes(type, $"`SameBuild.{m.Member}`", c.Line) ? Typed.Error : typed;

        static bool NamesFault(KurzType t) =>
            t is UnionType { Named: null } u ? u.Cases.Any(NamesFault) : t is DataType { Symbol.Name: "OtherBuild" or "Invalid" };
    }

    /// <summary>
    /// H14: reports the first part of the type that has no bytes, named by the path of fields that leads to it: <c>no-bytes</c> for a part that
    /// means nothing to another process or must not leave this one, and <c>not supported</c> for one the build does not write (<see cref="OfCopy"/>).
    /// </summary>
    private bool LacksBytes(KurzType type, string callee, int line)
    {
        if (WithoutBytes(type) is not { } part)
        {
            return false;
        }

        var (at, named) = OfCopy(callee, line);
        var held = HeldWithout(type, part.Path, part.What);
        if (part.Written)
        {
            Report(ErrorIds.NoBytes, at, $"{named} has no bytes for `{type}`: {held} (H14)");
        }
        else
        {
            NotSupported(at, $"{callee} of `{type}`, where {held} (H14)");
        }

        return true;
    }

    /// <summary>Where in a value of the type the part without bytes stands, and what it is.</summary>
    private static string HeldWithout(KurzType type, string? path, string what) =>
        path is not null ? $"`{path}` holds {what}"
        : type is ListType or MapType or UnionType ? $"a part of the value is {what}"
        : $"the value is {what}";

    /// <summary>
    /// H15: reports a type that <c>Binary.Write</c> or <c>Binary.Read</c> is called with and that has no numbered form, <c>no-bytes</c> with the
    /// path of fields to the part that has none, at the call that made the outermost copy; the copy's body, the library's, is not read then.
    /// </summary>
    private bool LacksForm(Copy copy)
    {
        if (copy.Original is not { Owner.Name: "Binary", TypeParameters: [var parameter] } || !OfLibraryPart(copy.Original.Declaration!.Line))
        {
            return false;
        }

        var type = copy.Map[parameter];
        if (WithoutBytes(type, numbered: true) is not { } part)
        {
            return false;
        }

        var outermost = copy.Outermost;
        ReportOnce(Diagnostic.Error(
            ErrorIds.NoBytes,
            outermost.Origin.Line,
            $"`{outermost.Symbol.FullName}`: {HeldWithout(type, part.Path, part.What)}, so that `{type.Text}` has no numbered form (H15)"));
        return true;
    }

    /// <summary>
    /// H14: the line an error on the type of a call stands at and the call's name in it: in a copy of a generic function the call that made the
    /// outermost one, with the function's name in front, since the text of the function is right for other types (T33).
    /// </summary>
    private (int Line, string Callee) OfCopy(string callee, int line) =>
        CurrentCopy()?.Outermost is { } copy ? (copy.Origin.Line, $"`{copy.Symbol.FullName}`: {callee}") : (line, callee);

    /// <summary>
    /// H14: the first part of the type that has no bytes, with the path of fields to it, null where the value itself is one, and whether the
    /// reference refuses it (<c>no-bytes</c>) or the build alone does; null where every part has bytes. A type is read as <see cref="CrossingOf"/>
    /// reads one, a type derived from a field's among them (D6), each data type and named union once, another instance of a generic data type by
    /// its arguments alone, each under the first field whose type names it, so that a type whose fields name ever larger instances ends the walk.
    /// For the numbered form (H15) an <c>instant</c> and a field of a type's body have none, and a derived type is left to the error of the type it derives from.
    /// </summary>
    private (string? Path, string What, bool Written)? WithoutBytes(KurzType type, bool numbered = false)
    {
        var data = new HashSet<DataSymbol>();
        var named = new HashSet<UnionSymbol>();
        return Find(type, null);

        (string? Path, string What, bool Written)? First(IEnumerable<(KurzType Type, string? Path)> parts) =>
            parts.Select(p => Find(p.Type, p.Path)).FirstOrDefault(found => found is not null);

        IEnumerable<(KurzType Type, string? Path)> Fields(DataType d, string? path) =>
            d.Symbol.Fields.Select(f => (SubstituteData(d, f.Type), (string?)$"{path ?? d.Symbol.Name}.{f.Name}"));

        static string FieldOf(DataSymbol symbol, TypeParameterSymbol parameter) =>
            symbol.Fields.First(f => HoldsType(f.Type, t => t is TypeParameterType { Symbol: var held } && held == parameter)).Name;

        (string? Path, string What, bool Written)? Find(KurzType t, string? path)
        {
            switch (t)
            {
                case ListType l:
                    return Find(l.Element, path);
                case MapType m:
                    return First([(m.Key, path), (m.Value, path)]);
                case UnionType { Named: { } n } when !named.Add(n):
                    return null; // D22: a named union entered already adds nothing, so one that holds itself through a list or a map ends here
                case UnionType u:
                    return First(u.Cases.Select(c => (c, path)));
                case DataType when Types.SecretOf(t) is not null:
                    return (path, $"{Types.A(t)}, which the bytes would show", true);
                case DataType d when numbered && d.Symbol.Fields.FirstOrDefault(f => f.Body is not null) is { } own:
                    return ($"{path ?? d.Symbol.Name}.{own.Name}", $"{Types.A(SubstituteData(d, own.Type))} of the type's body, which a read could not give back (D16)", true);
                case DataType d when data.Add(d.Symbol):
                    return First(Fields(d, path).Concat(numbered ? [] : DerivedFrom(d.Symbol).Select(x => ((KurzType)x, (string?)null))));
                case DataType d:
                    return First(ParametersIn(d.Symbol).Select(p => (SubstituteData(d, new TypeParameterType(p)), (string?)$"{path ?? d.Symbol.Name}.{FieldOf(d.Symbol, p)}")));
                case PrimitiveType { Kind: Primitive.Instant } when numbered:
                    return (path, $"{Types.A(t)}, which means nothing in another process", true);
                case ActorType:
                    return (path, $"{Types.A(t)}, whose actor lives in this process", true);
                case FunctionType or CFunctionType:
                    return (path, $"a function value, `{t}`, whose code lives in this process", true);
                case InterfaceType:
                    return (path, $"a value of the interface `{t}`, which may hold a mutable class instance whatever the program puts there", true);
                case PointerType or AtomicType:
                    return (path, $"{Types.A(t)}, whose memory is this process's", true);
                case HandleType or ChildProcessType:
                    return (path, $"{Types.A(t)}, which the system gave this process", true);
                case HasherType or CommandType:
                    return (path, $"{Types.A(t)}, whose state lives in this process", true);
                case ClassType or WeakRefType when CrossingOf(t) is { Kind: not ActorCrossing.Crosses } crossing: // U12: with a word alone, or never
                    return (path, crossing.Kind == ActorCrossing.NeedsWord ? crossing.Why! : $"{Types.A(t)}, which reaches a function value or a value of an interface", true);
                case ClassType or WeakRefType or TextBuilderType or TypeParameterType or VectorType or ParallelViewType:
                    return (path, $"{Types.A(t)}", false);
                default:
                    return null; // a number, a `bool`, a `char`, a string, a time, an enum, a flags set and `null`
            }
        }
    }
}
