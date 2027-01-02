namespace Kurz.Compiler.Semantics;

/// <summary>
/// K20, section 4 (issue K1299): what the initial value of a <c>static</c> field reaches that is computed at the field's first read. The
/// walk of the sets reads its function as any other, and a read of the field is an edge to it, so that a path of calls that leads back
/// to the field, and one that leads to a wait, are paths of the units. An edge that the compiler cannot be sure of, to a method that a
/// <c>virtual</c> call or a call through an interface may pick, to a lambda or a function that a function value may be, is on no such
/// path: what it reaches is judged when it runs, <c>static-reentry</c> and <c>static-wait-at-run-time</c>.
/// </summary>
public sealed partial class ThrowSets
{
    /// <summary>K20: the built-in calls that wait for another actor, a file, a child, the network, the clock or the pieces of a <c>parallel</c> form, each one of <see cref="Reaching"/>.</summary>
    public static IReadOnlySet<CallKind> Waiting { get; } = new HashSet<CallKind>
    {
        CallKind.ActorCall, CallKind.ViewOpen, CallKind.ViewForEach,
        CallKind.FileOpen, CallKind.FileCreate, CallKind.FileReadAll, CallKind.FileReadAllLines, CallKind.FileWriteAll, CallKind.FileDelete,
        CallKind.FileRename, CallKind.FileSize, CallKind.FileExists, CallKind.FileModified, CallKind.FileRead, CallKind.FileFill,
        CallKind.FileConsume, CallKind.FileSeek, CallKind.FileOpenOrCreate, CallKind.FileCreateOne, CallKind.FileFlush, CallKind.FileLock, CallKind.FileTryLock,
        CallKind.FileSetLength, CallKind.FileWrite, CallKind.FileClose, CallKind.FileLines,
        CallKind.FileKindOf, CallKind.FileLinkTarget, CallKind.FileCreateLink, CallKind.FileGetMode, CallKind.FileSetMode,
        CallKind.DirectoryCreate, CallKind.DirectoryCreateOne, CallKind.DirectoryList, CallKind.DirectoryDelete, CallKind.DirectoryFlush, CallKind.DirectoryCreateLink,
        CallKind.DirectoryWatchNew, CallKind.DirectoryWatchAdded, CallKind.DirectoryWatchTaken, CallKind.DirectoryWatchEnded,
        CallKind.StdinLines, CallKind.StdinRead, CallKind.StdinReadLine, CallKind.StdinReadAll, CallKind.StdinReadKey,
        CallKind.CommandOutput, CallKind.CommandStatus, CallKind.CommandSpawn, CallKind.ChildWait, CallKind.ChildWaitWithOutput, CallKind.ChildKill,
        CallKind.TcpBind, CallKind.TcpConnect, CallKind.TcpAccept, CallKind.TcpShutdownWrite, CallKind.TcpWriteWithin,
        CallKind.EnvironmentSleep, CallKind.EnvironmentNextSignal,
    };

    /// <summary>
    /// K20: one <c>static-cycle</c> for each cycle through fields computed at their first read, with or without a call in it, at the field
    /// of the cycle that comes first in the file, naming the shortest path back to it, and one <c>static-wait</c> at each other field whose
    /// initial value reaches a wait, naming the path to it; a cycle of constants is found where the checker folds them. A cycle through a
    /// field of one reported already is that one's, and what another field's initial value reaches is said at that field alone (E1).
    /// </summary>
    public IReadOnlyList<Diagnostic> Statics()
    {
        var fields = program.Model.Classes.SelectMany(c => c.StaticFields).Where(f => f.First is not null).OrderBy(f => f.Line).ToList();
        var firsts = fields.Select(f => f.First!).ToHashSet<FunctionSymbol>(ReferenceEqualityComparer.Instance);
        Instantiations();
        foreach (var first in firsts)
        {
            Discover(first);
        }

        var errors = new List<Diagnostic>();
        var refused = new HashSet<object>(new UnitKeys()); // the fields of the cycles reported
        foreach (var field in fields)
        {
            var first = field.First!;
            if (refused.Contains(first))
            {
                continue;
            }

            if (Path(first, key => !refused.Contains(key), key => ReferenceEquals(key, first)) is { } circle)
            {
                refused.UnionWith(circle.Where(key => key is FunctionSymbol f && firsts.Contains(f)));
                errors.Add(Diagnostic.Error(ErrorIds.StaticCycle, field.Line, circle.All(key => key is FunctionSymbol f && firsts.Contains(f))
                    ? $"{Told(circle, firsts)}: the initial values of `static` fields read each other in a cycle (K20)"
                    : $"{Told(circle, firsts)}: the initial value of a `static` field leads back to the field through the calls it makes (K20)"));
            }
            else if (Path(first, key => key is not FunctionSymbol f || !firsts.Contains(f), key => units[key].Waits.Count > 0) is { } way)
            {
                var (line, what) = units[way[^1]].Waits[0];
                var library = way.FindIndex(key => key is FunctionSymbol f && Site(f) is { File: 1 });
                if (library > 0)
                {
                    // the program calls a function of the library that waits, whose own calls are none of the program's
                    (line, way) = (0, way[..(library + 1)]);
                }

                var last = way.Count == 1 ? $"{NameOf(first)} {what}" : library > 0 ? Told(way, firsts) : $"{Told(way, firsts)}, which {what}";
                errors.Add(Diagnostic.Error(ErrorIds.StaticWait, field.Line,
                    $"{last}{(line > 0 && line != field.Line ? $" at {program.Lined(line)}" : "")}: the initial value of a `static` field only computes, and waits for nothing (K20)"));
            }
        }

        return errors;
    }

    // `A` reads `B`, which calls `F`, which reads `A`
    private static string Told(List<object> path, HashSet<FunctionSymbol> firsts) =>
        NameOf(path[0]) + string.Concat(path.Skip(1).Select((key, i) =>
            $"{(i == 0 ? "" : ", which")} {(key is not FunctionSymbol f ? "runs" : firsts.Contains(f) ? "reads" : "calls")} {NameOf(key)}"));

    // the shortest path of sure edges from the unit to one that `ends` holds of, over the units that `follows` holds of: from the unit itself
    // where it holds of that, as the start of a path to a wait, and else by at least one edge, so that a path to `from` is a circle
    private List<object>? Path(object from, Func<object, bool> follows, Func<object, bool> ends)
    {
        var before = new Dictionary<object, object?>(new UnitKeys());
        var pending = new Queue<object>([from]);
        List<object> To(object last, object? at)
        {
            var path = new List<object> { last };
            for (var key = at; key is not null; key = before.GetValueOrDefault(key))
            {
                path.Insert(0, key);
            }

            return path;
        }

        if (units[from].Waits.Count > 0 && ends(from) && !follows(from))
        {
            return [from];
        }

        while (pending.TryDequeue(out var at))
        {
            foreach (var edge in units[at].Edges.Where(e => e.Runs && e.Sure && e.Unit is not Root && units.ContainsKey(e.Unit)))
            {
                if (ends(edge.Unit) && (ReferenceEquals(edge.Unit, from) || follows(edge.Unit)))
                {
                    return To(edge.Unit, at);
                }

                if (!ReferenceEquals(edge.Unit, from) && follows(edge.Unit) && before.TryAdd(edge.Unit, at))
                {
                    pending.Enqueue(edge.Unit);
                }
            }
        }

        return null;
    }
}
