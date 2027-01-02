using System.Globalization;
using Kurz.Compiler.Text;

namespace Kurz.Compiler.Build;

/// <summary>
/// Y23: what <c>kurz test</c> asks Git. Each question is one process with fixed arguments and no shell, and nothing a repository's own
/// settings name runs: no monitor of the file system, no filter of <c>.gitattributes</c>, no hook, since no question writes the index, and
/// no transport, so that a commit cut short is not fetched.
/// </summary>
internal sealed class Git(string executable, bool submodule = false)
{
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(2);

    private string? top;

    private static readonly Dictionary<string, string?> Variables = new()
    {
        ["LC_ALL"] = "C", // the words a missing repository is told by
        ["GIT_OPTIONAL_LOCKS"] = "0",
        ["GIT_ALLOW_PROTOCOL"] = "none",
        ["GIT_NO_LAZY_FETCH"] = "1",
        ["GIT_TERMINAL_PROMPT"] = "0",
    };

    private sealed class Failed(string message, string? help = null) : Exception(message)
    {
        /// <summary>What the person can do.</summary>
        public string Help { get; } = help ?? "run `git status` in the program's folder";
    }

    /// <summary>
    /// The <c>git</c> of <c>PATH</c>, null where none is there: by its whole path, since Windows looks for a bare name in the current
    /// folder first, which can hold a <c>git.exe</c> of the repository.
    /// </summary>
    public static string? Find(string? path) => (path ?? string.Empty).Split(Path.PathSeparator)
        .Where(Path.IsPathFullyQualified)
        .Select(d => Path.Combine(d, OperatingSystem.IsWindows() ? "git.exe" : "git"))
        .FirstOrDefault(File.Exists);

    /// <summary>The state of <c>HEAD</c> for <paramref name="program"/>, whose text is <paramref name="source"/>; null with the failure written.</summary>
    public static HeadState? Read(ProgramPath program, SourceText source, string? path, TextWriter error)
    {
        if (Find(path) is not { } executable)
        {
            error.Write("error: changed (git was not found)\n  note: no folder of PATH holds it\n  help: install Git, or run `kurz test` without --changed\n");
            return null;
        }

        var git = new Git(executable);
        try
        {
            var asked = git.Ask(program.Home, ["rev-parse", "--show-prefix"]);
            if (asked.Code != 0 && asked.Error.Contains("not a git repository", StringComparison.OrdinalIgnoreCase))
            {
                error.Write("error: changed (no Git repository)\n  note: --changed runs the tests that reach what differs from HEAD\n  help: run it on a program in a Git repository, or run `kurz test` without --changed\n");
                return null;
            }

            _ = Said(asked);
            if (git.Ask(program.Home, ["rev-parse", "--verify", "--quiet", "HEAD^{commit}"]).Code != 0)
            {
                return new HeadState(false, null, [], []);
            }

            var (differing, untold) = git.Differing(program.Home);
            var (others, kept) = (Beside(differing), Beside(untold));
            foreach (var folder in source.Outside)
            {
                // S43: a folder outside is asked where it stands, in a repository of its own where it has one, and every file of it is one beside the program
                var (there, hidden) = git.Differing(folder.Path);
                others = [.. others, .. Outside(folder, there)];
                kept = [.. kept, .. Outside(folder, hidden)];
            }

            return new HeadState(true, git.Program(program, source, [.. differing, .. untold]), others, kept);
        }
        catch (Failed e)
        {
            error.Write($"error: changed (git failed)\n  note: {e.Message.Trim().Replace("\n", "\n    ", StringComparison.Ordinal)}\n  help: {e.Help}, or run `kurz test` without --changed\n");
            return null;
        }

        static IEnumerable<string> Outside(OutsideFolder folder, HashSet<string> names) =>
            names.Where(ProgramPath.SeenOutside).Order(StringComparer.Ordinal).Select(n => $"{folder.Name}/{n}");

        IReadOnlyList<string> Beside(HashSet<string> names) => [.. names.Where(program.HasBeside).Order(StringComparer.Ordinal)];
    }

    /// <summary>
    /// Those of <paramref name="paths"/>, relative to <paramref name="folder"/>, that Git ignores; none where it cannot say. A path in a
    /// repository inside the folder, a submodule among them, is asked there, and one behind a link by the link alone.
    /// </summary>
    public static IReadOnlySet<string> Ignored(string folder, IReadOnlyList<string> paths, string? path) =>
        Find(path) is { } executable ? new Git(executable).Ignored(folder, paths) : new HashSet<string>();

    private HashSet<string> Ignored(string folder, IReadOnlyList<string> paths)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var part in paths.GroupBy(p => Inside(folder, p), StringComparer.Ordinal))
        {
            if (part.Key.Length == 0)
            {
                found.UnionWith(Asked([.. part]));
                continue;
            }

            var inner = Path.Combine(folder, part.Key);
            if (Asked([part.Key]).Any())
            {
                found.UnionWith(part);
            }
            else if (!IsLink(inner))
            {
                found.UnionWith(new Git(executable, submodule: true).Ignored(inner, [.. part.Select(p => p[(part.Key.Length + 1)..])]).Select(p => $"{part.Key}/{p}"));
            }
        }

        return found;

        IEnumerable<string> Asked(List<string> left)
        {
            while (left.Count > 0)
            {
                // this question refuses GIT_LITERAL_PATHSPECS; `./` in front keeps a name that starts with `:` from being read as more than a name
                var asked = Ask(folder, ["check-ignore", "-z", "--stdin"], string.Concat(left.Select(p => $"./{p}\0")), literal: false);
                if (asked.Code == 0)
                {
                    return Names(asked.Output).Select(n => n[2..]);
                }

                // it ends at a path it refuses, one of a submodule that is not checked out, with nothing said of those after it
                if (asked.Code == 1 || left.RemoveAll(p => asked.Error.Contains($"'./{p}'", StringComparison.Ordinal)) == 0)
                {
                    break;
                }
            }

            return [];
        }
    }

    /// <summary>The first folder on the way to <paramref name="path"/> from <paramref name="folder"/> that is a link or a repository of its own, empty where none is.</summary>
    private static string Inside(string folder, string path)
    {
        for (var at = path.IndexOf('/', StringComparison.Ordinal); at >= 0; at = path.IndexOf('/', at + 1))
        {
            var there = Path.Combine(folder, path[..at]);
            if (IsLink(there) || Path.Exists(Path.Combine(there, ".git")))
            {
                return path[..at];
            }
        }

        return string.Empty;
    }

    private static bool IsLink(string folder) => new DirectoryInfo(folder).LinkTarget is not null;

    /// <summary>
    /// The files under <paramref name="folder"/> that differ from <c>HEAD</c> in the index or the working tree, or are untracked and not
    /// ignored, by their paths from it, and beside them those whose changes Git was told not to look for (<c>update-index
    /// --assume-unchanged</c>, <c>--skip-worktree</c>), which count as files that differ. A submodule is asked on its own, since its settings
    /// are its own.
    /// </summary>
    private (HashSet<string> Differing, HashSet<string> Untold) Differing(string folder)
    {
        var untold = new HashSet<string>(StringComparer.Ordinal);
        List<string> settings = [];
        var filters = Ask(folder, ["config", "-z", "--name-only", "--get-regexp", @"^filter\..*\.(clean|smudge|process|required)$"]);
        if (filters.Code != 1) // 1 where no setting has such a name
        {
            _ = Said(filters);
        }

        foreach (var name in Names(filters.Output).Distinct())
        {
            if (name.Contains('=', StringComparison.Ordinal))
            {
                throw new Failed($"the setting `{name}` names a program, and no option of git can leave it out", "give that filter a name with no `=` in the settings of Git");
            }

            if (name.Contains(NoText))
            {
                throw new Failed($"the setting `{name}` names a program, and its name is no UTF-8", "give that filter a name in UTF-8 in the settings of Git");
            }

            settings.AddRange(["-c", name + (name.EndsWith(".required", StringComparison.OrdinalIgnoreCase) ? "=false" : "=")]);
        }

        var prefix = Said(Ask(folder, ["rev-parse", "--show-prefix"])).TrimEnd('\n');
        var status = Said(Ask(folder, [.. settings, "status", "--porcelain=v1", "-z", "--untracked-files=all", "--no-renames", "--ignore-submodules=dirty", "--", "."]));
        var found = Names(status).Where(l => l.Length > 3).Select(l => l[3..]).Where(p => p.StartsWith(prefix, StringComparison.Ordinal)).Select(p => p[prefix.Length..]).ToHashSet(StringComparer.Ordinal);
        foreach (var line in Names(Said(Ask(folder, ["ls-files", "-z", "-v", "-s", "--", "."]))))
        {
            // `H 100644 <hash> 0<tab>name`
            var name = line[(line.IndexOf('\t', StringComparison.Ordinal) + 1)..];
            var full = Path.Combine(folder, name);
            var skipped = line[0] is 'S' or 's'; // a file that `--skip-worktree` marks need not be there, as in a sparse checkout
            if ((skipped || char.IsAsciiLetterLower(line[0])) && (!skipped || Path.Exists(full)))
            {
                untold.Add(name);
            }

            if (line[2..].StartsWith(Submodule, StringComparison.Ordinal) && name.Contains(NoText))
            {
                throw new Failed($"the name of the submodule `{name}` is no UTF-8", "give the folder of that submodule a name in UTF-8");
            }

            if (line[2..].StartsWith(Submodule, StringComparison.Ordinal) && Path.Exists(Path.Combine(full, ".git")))
            {
                var inner = new Git(executable, submodule: true).Differing(full);
                found.UnionWith(inner.Differing.Select(p => $"{name}/{p}"));
                untold.UnionWith(inner.Untold.Select(p => $"{name}/{p}"));
            }
        }

        untold.ExceptWith(found);
        return (found, untold);
    }

    private const string Submodule = "160000 ";

    /// <summary>What an answer of Git holds in place of bytes that are no UTF-8, so that a name with it leads to no file and to no setting.</summary>
    private const char NoText = (char)0xFFFD;

    /// <summary>The mode of a file that is no link; what a link leads to, no commit holds under its name.</summary>
    private const string Regular = "100";

    /// <summary>The program at <c>HEAD</c>, null where it holds none; a file that does not differ is taken from <paramref name="source"/>.</summary>
    private SourceText? Program(ProgramPath program, SourceText source, HashSet<string> differing)
    {
        var there = new Dictionary<string, (string Mode, string Hash)>(StringComparer.Ordinal);
        string[] inside = program.Folder ? ["-r"] : []; // F10: with the files of the folders inside it
        foreach (var line in Names(Said(Ask(program.Home, ["ls-tree", "-z", .. inside, "HEAD"]))))
        {
            // `100644 blob <hash><tab>name`
            var tab = line.IndexOf('\t', StringComparison.Ordinal);
            var words = line[..tab].Split(' ');
            if (words[1] == "blob") // no folder or submodule whose name ends with `.kz`
            {
                there[line[(tab + 1)..]] = (words[0], words[2]);
            }
        }

        if (program.Folder && !there.ContainsKey(ProgramPath.ProjectFile))
        {
            return null;
        }

        var files = new List<SourceText>();
        foreach (var name in program.Folder ? ProgramPath.Sources(there.Keys) : there.Keys.Where(program.Reads))
        {
            var shown = program.In(name);
            files.Add(SourceText.FromString(shown, TextOf(name, source.Files.FirstOrDefault(f => f.Name == shown) is { } same ? source.Text[same.Start..same.End] : null))
                .From(Path.Combine(program.Home, name)).In(ProgramPath.FolderIn(name))); // S43: the files it takes in stand where the program's do
        }

        if (files.Count == 0 || !program.Folder)
        {
            return files.FirstOrDefault();
        }

        var project = SourceText.FromString(ProgramPath.ProjectFile, TextOf(ProgramPath.ProjectFile, source.Project));
        return ProgramPath.LinesOf(project, program.Home, out _) is { } lines ? SourceText.FromFiles(source.Name, files, lines.Grants, project.Text, lines.Outside) : null;

        // `now` is the text of the file in the working tree
        string TextOf(string name, string? now) => !differing.Contains(name) && there[name].Mode.StartsWith(Regular, StringComparison.Ordinal) && now is not null
            ? now
            : Said(Ask(program.Home, ["cat-file", "blob", there[name].Hash]));
    }

    private (int Code, string Output, string Error) Ask(string folder, IReadOnlyList<string> arguments, string? input = null, bool literal = true)
    {
        // a hook of Git names its repository by paths from the folder it runs in, which is this command's and not `folder`; none is a submodule's
        var variables = new Dictionary<string, string?>(Variables) { ["GIT_PREFIX"] = null, ["GIT_LITERAL_PATHSPECS"] = literal ? "1" : null };
        foreach (var name in new[] { "GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_COMMON_DIR", "GIT_OBJECT_DIRECTORY" })
        {
            variables[name] = submodule || Environment.GetEnvironmentVariable(name) is not { Length: > 0 } path ? null : Path.GetFullPath(path);
        }

        if (variables["GIT_DIR"] is not null)
        {
            variables["GIT_WORK_TREE"] ??= top ??= Top(variables);
        }

        return Processes.Capture(executable, ["--no-pager", "-c", "core.fsmonitor=false", .. arguments], folder, Limit, variables, input);
    }

    // the work tree of the repository of `GIT_DIR` where that is set alone: the one its settings name, as those of a submodule do, else the current folder
    private string Top(Dictionary<string, string?> variables) =>
        Processes.Capture(executable, ["--no-pager", "-c", "core.fsmonitor=false", "rev-parse", "--show-toplevel"], Environment.CurrentDirectory, Limit, variables, null) is { Code: 0 } asked
            ? asked.Output.TrimEnd('\n') : Environment.CurrentDirectory;

    private static string Said((int Code, string Output, string Error) asked) => asked.Code == 0 ? asked.Output
        : throw new Failed(asked.Error.Trim().Length > 0 ? asked.Error : string.Create(CultureInfo.InvariantCulture, $"git ended with exit code {asked.Code}"));

    private static string[] Names(string output) => output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
}
