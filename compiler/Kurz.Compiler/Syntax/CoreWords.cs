namespace Kurz.Compiler.Syntax;

/// <summary>The words a declared name may not be (L12): the core words of L18 and the names of the built-in types of L19. What a use of one is, where no declaration drew the error, is the reading on L12 the README lists.</summary>
public static class CoreWords
{
    /// <summary>L18, the closed list of the sequential core, with the words of actors, <c>actor</c>, <c>spawn</c> and <c>send</c> (U1), and <c>impl</c>, the word of section 4's block.</summary>
    public static readonly IReadOnlySet<string> Syntax = new HashSet<string>(StringComparer.Ordinal)
    {
        "if", "else", "match", "for", "in", "while", "break", "continue", "return", "throw",
        "mut", "data", "class", "interface", "enum", "flags", "with", "equal", "by", "impl",
        "pub", "prot", "internal", "static", "this", "virtual", "override", "weak", "raw", "use", "void",
        "true", "false", "null", "asm", "naked", "extern", "Ptr", "SizeOf",
        "actor", "spawn", "send",
    };

    /// <summary>L19, the built-in types, in the order of T2, T13 and T24, and the reading of the monotonic clock (T36).</summary>
    public static readonly IReadOnlySet<string> TypeNames = new HashSet<string>(StringComparer.Ordinal)
    {
        "sbyte", "byte", "short", "ushort", "int", "uint", "long", "ulong",
        "float", "double", "decimal", "bool", "string", "char",
        "duration", "timestamp", "longduration", "longtimestamp", "instant",
    };

    /// <summary>L14, the units a number can carry, with their meaning as nanoseconds or bytes.</summary>
    public static readonly IReadOnlyDictionary<string, long> Units = new Dictionary<string, long>(StringComparer.Ordinal)
    {
        ["ns"] = 1L,
        ["us"] = 1_000L,
        ["ms"] = 1_000_000L,
        ["s"] = 1_000_000_000L,
        ["min"] = 60_000_000_000L,
        ["h"] = 3_600_000_000_000L,
        ["days"] = 86_400_000_000_000L,
        ["kb"] = 1024L,
        ["mb"] = 1024L * 1024L,
        ["gb"] = 1024L * 1024L * 1024L,
    };

    public static bool IsDurationUnit(string unit) => unit is "ns" or "us" or "ms" or "s" or "min" or "h" or "days";

    public static bool IsReserved(string word) => Syntax.Contains(word) || TypeNames.Contains(word);
}
