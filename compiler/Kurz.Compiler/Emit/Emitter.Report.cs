using System.Globalization;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;

namespace Kurz.Compiler.Emit;

/// <summary>
/// Section 3: a place in the source where the program's own code makes a block, copies a value, hands one to another actor or takes one into a
/// lambda, as <c>kurz build --report copies</c> lists it: its line, its kind and what stands there.
/// </summary>
public sealed record CopySite(int Line, string Kind, string Text)
{
    /// <summary>The kinds, in the order in which the sites of one line are written.</summary>
    internal static readonly string[] Kinds = ["copy", "crossing", "capture", "allocation"];

    /// <summary>The site as the command writes it, named by the file of <paramref name="source"/> that holds its line, and by the line there, as an error is.</summary>
    internal string At(SourceText source)
    {
        var (file, line) = source.Place(Line);
        return string.Create(CultureInfo.InvariantCulture, $"{file}:{line}: {Kind}: {Text}");
    }
}

/// <summary> The sites of <c>kurz build --report copies</c> (section 3): each is noted where its code is written, so
/// that code no call reaches, a function with type parameters that nothing calls among it, has none, and a function with type parameters has one
/// for each set of types it is called with. The code of <c>std/</c> and of the runtime has none, and neither has what a call of it makes.
/// </summary>
public sealed partial class Emitter
{
    // noted once, whichever copy of a statement the compiler writes twice notes it first
    private readonly HashSet<CopySite> copySites = [];

    private List<CopySite> SitesInOrder() => [.. copySites.OrderBy(s => s.Line).ThenBy(s => Array.IndexOf(CopySite.Kinds, s.Kind)).ThenBy(s => s.Text, StringComparer.Ordinal)];

    private void Site(int line, string kind, string text)
    {
        if (!unit.Runtime)
        {
            copySites.Add(new CopySite(line, kind, text));
        }
    }

    /// <summary>
    /// M3: a change of a list, a map, a builder or a hasher, whose block a write copies first where another value holds it, which the program knows when it
    /// runs. The list or the map that a query fills, whose name the parser gave it (Q1), is held by the query alone, and is an allocation.
    /// </summary>
    private void WriteSite(Expression receiver)
    {
        var type = TypeOf(receiver);
        type = Types.NonNull(type) ?? type;
        if (Unwrap(receiver) is NameExpression { Name: var name } && name.Contains('$'))
        {
            Site(receiver.Line, "allocation", $"{Types.A(type)}: made by a query");
        }
        else if (type is ListType or MapType or TextBuilderType or HasherType)
        {
            Site(receiver.Line, "copy", $"{Types.A(type)}: a write copies it first where something else still holds it");
        }
    }

    /// <summary>
    /// Z5, U47: what a statement of a <c>parallel</c> block or the block of an <c>attempt</c> takes, which crosses into a heap of its own; one it takes
    /// with <c>move</c> that reaches a class instance is a copy where something else still holds it (U12), as the argument of a message is.
    /// </summary>
    private void TakenSites(int line, IEnumerable<VariableSymbol> captures, IReadOnlyCollection<VariableSymbol> moves, string into)
    {
        foreach (var v in captures)
        {
            var type = Sub(v.Type);
            if (Counted(type))
            {
                var moved = moves.Contains(v) && ReachesInstance(type);
                Site(line, moved ? "copy" : "crossing", $"`{v.Name}`, {Types.A(type)}: {(moved ? "`move` copies what something else still holds" : $"written into the heap of {into}")}");
            }
        }
    }

    /// <summary>
    /// An argument that crosses into an actor's heap, a message's or a <c>spawn</c>'s: one written <c>move</c> that reaches a class instance is a
    /// copy where another variable, a field, a list or a <c>weak</c> reference still holds what it reaches (U12), any other a crossing.
    /// </summary>
    private void CrossingSite(Expression argument, CallInfo info, int slot, KurzType type)
    {
        var actor = Sub(info.Target!) switch { ActorType a => a.Symbol, ClassType k => k.Symbol, _ => info.Function!.Owner! };
        var parameter = info.Function?.Parameters[slot].Name ?? info.Constructor?.Parameters[slot].Name ?? actor.Constructor[slot].Field.Name;
        var callee = info.Function is { } f ? TraceName(MethodOf(actor, f), FormOf(MethodOf(actor, f), info.Map).Own) : actor.Name; // as the lines of a trace name the method
        var what = $"the argument `{parameter}` of `{callee}`, {Types.A(type)}";
        if (Model.IsMove(argument) && ReachesInstance(type))
        {
            Site(argument.Line, "copy", $"{what}: `move` copies what something else still holds");
            return;
        }

        Site(argument.Line, "crossing", $"{what}: written into the heap of `{actor.Name}`");
    }
}
