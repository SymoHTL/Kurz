using Kurz.Compiler.Emit;

namespace Kurz.Compiler.Semantics;

/// <summary> Y17: the types a test with parameters gets generated inputs of (assumed: pass): the numbers, <c>bool</c>, <c>char</c>, <c>string</c>,
/// <c>duration</c>, enums, lists, maps, unions, a nullable type among them, and <c>data</c> types, each of types that have them too. The checker
/// refuses any other as <c>no-generator</c> in a test without rows, and one with rows runs on them alone; the emitter draws the values
/// (<c>Emitter.Inputs.cs</c>).
/// </summary>
internal static class InputTypes
{
    /// <summary>
    /// The type for which no value is made, <paramref name="type"/> or one inside it, null where each has values: a type of another kind, a <c>closed</c>
    /// one, an enum without values, and one whose every value holds another of it, so that none ends.
    /// </summary>
    public static KurzType? Refused(KurzType type) => Refused(type, []);

    private static KurzType? Refused(KurzType type, List<KurzType> seen)
    {
        if (Types.IsError(type) || seen.Any(t => Types.Same(t, type)))
        {
            return null; // an error of its own, or a type under way
        }

        seen.Add(type);
        return IsMade(type)
            ? Parts(type).Select(part => Refused(part, seen)).FirstOrDefault(part => part is not null) ?? (Depth(type) is null ? type : null)
            : type;
    }

    private static bool IsMade(KurzType type) => type switch
    {
        PrimitiveType p => p.Kind is not (Primitive.Timestamp or Primitive.LongDuration or Primitive.LongTimestamp or Primitive.Instant),
        EnumType e => e.Symbol.Values.Count > 0,
        ListType or MapType or NullType or UnionType => true,
        DataType d => !d.Symbol.IsClosed && Types.SecretOf(d) is null,
        _ => false,
    };

    /// <summary>The types whose values a value of the type is made of: a list's items, a map's keys and values, a union's cases, and the fields a construction of a <c>data</c> type gives.</summary>
    public static IEnumerable<KurzType> Parts(KurzType type) => type switch
    {
        ListType list => [list.Element],
        MapType map => [map.Key, map.Value],
        UnionType union => union.Cases,
        DataType data => Given(data).Select(f => f.Type),
        _ => [],
    };

    /// <summary>D16: the fields of a <c>data</c> type a construction gives, each with its place among all of them and its type.</summary>
    public static IEnumerable<(int Slot, KurzType Type)> Given(DataType data) =>
        Layout.Fields(data).Index().Where(f => data.Symbol.Fields[f.Index].Body is null);

    /// <summary>Whether a value of the type can hold another of it.</summary>
    public static bool HoldsItself(KurzType type) => Reached(type).Any(t => Types.Same(t, type));

    /// <summary>The types a value of the type can hold at any depth, itself where it can hold another of it.</summary>
    public static IReadOnlyList<KurzType> Reached(KurzType type)
    {
        var reached = new List<KurzType>();
        var pending = new Queue<KurzType>(Parts(type));
        while (pending.TryDequeue(out var next))
        {
            if (reached.Any(t => Types.Same(t, next)))
            {
                continue;
            }

            reached.Add(next);
            foreach (var part in Parts(next))
            {
                pending.Enqueue(part);
            }
        }

        return reached;
    }

    /// <summary>
    /// The cases of a union in the order of their draws, the simplest first, which an input of draws of 0 takes, so that such a value ends: <c>null</c>, or
    /// else the first case that can hold no value of the union, or else the first of those that take the fewest values inside another.
    /// </summary>
    public static IReadOnlyList<KurzType> Cases(UnionType union)
    {
        var first = union.Cases.FirstOrDefault(c => c is NullType)
            ?? union.Cases.FirstOrDefault(c => !Reached(c).Prepend(c).Any(t => Types.Same(t, union)))
            ?? union.Cases.MinBy(c => Depth(c) ?? int.MaxValue)!;
        return [first, .. union.Cases.Where(c => !ReferenceEquals(c, first))];
    }

    /// <summary>
    /// Whether the text of a case could stand for another case of the union: a list beside a list, whose empty ones read the same, a named union
    /// beside another, and one that holds, however many named unions down, a type that stands beside it or a list where one does.
    /// </summary>
    public static bool IsAmbiguous(UnionType union, KurzType one)
    {
        var others = union.Cases.Where(c => !ReferenceEquals(c, one)).ToList();
        return one is ListType && others.SelectMany(Texts).Any(t => t is ListType)
            || one is UnionType && (others.Any(c => c is UnionType) || Texts(one).Any(t => others.Any(o => Types.Same(t, o) || t is ListType && o is ListType)));
    }

    /// <summary>The types whose text a value of the type can have: its own, and for a union those of its cases, of the unions among them too.</summary>
    private static IEnumerable<KurzType> Texts(KurzType type) => type is UnionType union ? union.Cases.SelectMany(Texts) : [type];

    /// <summary>
    /// How many values of <c>data</c> types stand one inside another in the smallest value of the type, null where every value of it holds another of
    /// its own or of a type that has none: found for the types inside it too, from those that hold none on, as often as one more or a smaller one is found.
    /// </summary>
    private static int? Depth(KurzType type)
    {
        var types = Reached(type).Prepend(type).ToList();
        var depths = types.Select(t => t is UnionType or DataType ? (int?)null : 0).ToList(); // an empty list or map holds none
        for (var more = true; more;)
        {
            more = false;
            for (var i = 0; i < types.Count; i++)
            {
                var parts = Parts(types[i]).Select(part => depths[types.FindIndex(t => Types.Same(t, part))]).ToList();
                var depth = types[i] switch
                {
                    UnionType => parts.Min(), // smaller once a case of less depth is found
                    DataType => parts.Contains(null) ? null : 1 + (parts.Max() ?? 0),
                    _ => depths[i],
                };
                more |= depth != depths[i];
                depths[i] = depth;
            }
        }

        return depths[0];
    }
}
