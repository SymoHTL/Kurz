namespace Kurz.Compiler.Build;

/// <summary>What a quiet moment of a watched folder holds: nothing that counts, another text of the program, another file beside it, or both.</summary>
[Flags]
internal enum Saved
{
    Nothing = 0,
    Program = 1,
    Beside = 2,
}

/// <summary>
/// One change the system told of: a path from the folder of the program, null where it lost count of them; whether the file was not there
/// before; and whether the tests ran then.
/// </summary>
internal readonly record struct Change(string? Path, bool Made, bool Running);

/// <summary>
/// Y23: reads the changes of a watched folder by contents, so that a save that writes the same text is none. <paramref name="text"/> gives
/// the text of the program as it stands, <paramref name="content"/> what the file at a path holds, null where none is, and
/// <paramref name="ignored"/> those of some paths that version control ignores. It holds no file and no clock of its own.
/// </summary>
internal sealed class Saves(Func<string> text, Func<string, bool> beside, Func<string, string?> content, Func<IReadOnlyList<string>, IReadOnlySet<string>> ignored)
{
    private readonly Dictionary<string, string?> known = new(StringComparer.Ordinal); // what a file held when it was read last
    private readonly SortedSet<string> during = new(StringComparer.Ordinal);
    private string last = text();

    /// <summary>
    /// What <paramref name="changes"/> come to, in the order they came. A file beside the program that changed while the tests ran is one a
    /// test can have written: it is kept for <see cref="During"/> and starts no run, so that such a test starts no endless loop. A file is
    /// read when it changes first, so a first change counts whatever it holds, but for a file made and gone since.
    /// </summary>
    public Saved Read(IReadOnlyList<Change> changes)
    {
        var now = text();
        var saved = now == last ? Saved.Nothing : Saved.Program;
        last = now;
        var files = changes.Where(c => c.Path is { } path && beside(path)).GroupBy(c => c.Path!, StringComparer.Ordinal)
            .Where(g => Differs(g.Key, g.First().Made)).Select(g => (Path: g.Key, Running: g.Any(c => c.Running))).ToList();
        if (files.Count > 0)
        {
            var left = ignored([.. files.Select(f => f.Path)]);
            foreach (var (path, running) in files.Where(f => !left.Contains(f.Path)))
            {
                if (running)
                {
                    during.Add(path);
                }
                else
                {
                    saved |= Saved.Beside;
                }
            }
        }

        foreach (var lost in changes.Where(c => c.Path is null))
        {
            if (lost.Running)
            {
                during.Add("more files than the system told of");
            }
            else
            {
                saved |= Saved.Beside;
            }
        }

        return saved;
    }

    /// <summary>The files that changed while the tests ran, once.</summary>
    public IReadOnlyList<string> During()
    {
        string[] files = [.. during];
        during.Clear();
        return files;
    }

    private bool Differs(string path, bool made)
    {
        var now = content(path);
        var differs = known.TryGetValue(path, out var before) ? before != now : !made || now is not null;
        known[path] = now;
        return differs;
    }
}
