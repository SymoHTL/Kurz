using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Kurz.Compiler.Text;

namespace Kurz.Compiler.Build;

/// <summary>The terminal a watch is shown on: <paramref name="Clear"/> empties it, and <paramref name="Key"/> waits for a key and gives its letter, a line feed for Enter, null where it reads none.</summary>
internal sealed record Terminal(Action Clear, Func<char>? Key)
{
    public static Terminal OfConsole() => new(Console.Clear, Console.IsInputRedirected ? null : () =>
    {
        var key = Console.ReadKey(intercept: true);
        return key.Key == ConsoleKey.Enter ? '\n' : key.KeyChar;
    });
}

/// <summary>Whether the run it stands for was ended, so that nothing more of it is shown.</summary>
internal sealed class Shutter
{
    private volatile bool closed;

    public bool Closed => closed;

    public void Close() => closed = true;
}

/// <summary>Writes on <paramref name="to"/> until <paramref name="shutter"/> closes.</summary>
internal sealed class Shut(TextWriter to, Shutter shutter) : TextWriter(CultureInfo.InvariantCulture)
{
    public override Encoding Encoding => to.Encoding;

    public override void Write(char value) => Write(value.ToString());

    public override void Write(char[] buffer, int index, int count) => Write(new string(buffer, index, count));

    public override void Write(string? value)
    {
        if (!shutter.Closed)
        {
            to.Write(value);
        }
    }

    public override void Flush() => to.Flush();
}

/// <summary>
/// The loop of <c>kurz test --watch</c> (chapter 20, Y23): a run, then a wait for a save, a key or a signal. The runs stand on the calling
/// thread; the changes of the folder are read on a thread of their own (<see cref="Saves"/>), which ends the run under way where the program
/// has another text (<see cref="Processes.Halt"/>), what that run still writes going nowhere. Which tests a run has is
/// <see cref="WatchedTests"/>' to say.
/// </summary>
internal sealed class Watch : IDisposable
{
    /// <summary>How long no change comes before the changes are read, since an editor writes one save in several steps.</summary>
    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(100);

    /// <summary>How long changes that go on without a pause wait at most.</summary>
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(1);

    private enum Wake
    {
        Program,
        All,
        Quit,
        Signal,
        Broken,
    }

    private readonly BlockingCollection<Change?> changes = []; // null asks for the ones before it to be read now
    private readonly BlockingCollection<Wake> wakes = [];
    private readonly AutoResetEvent read = new(false);
    private readonly object turn = new();
    private readonly string folder;
    private readonly string named; // the folder as the command line names it
    private readonly Saves saves;
    private readonly ProgramPath program;
    private readonly FileSystemWatcher watcher;
    private readonly FileSystemWatcher? above; // the folder it stands in, null for the root of the system
    private readonly List<FileSystemWatcher> others = []; // S43: of the folders outside
    private volatile IReadOnlyList<OutsideFolder> outside = []; // those `others` watches
    private List<DateTime> born = []; // when each of them was made: one made again at its path is another folder, which the watcher of the first does not see
    private volatile bool lost; // whether the system ended the watch of one of them, as where it was removed
    private Shutter? shutter; // of the run under way
    private volatile bool running;
    private volatile int signal;
    private volatile string? broken;

    private Watch(ProgramPath program)
    {
        this.program = program;
        named = program.Folder ? program.Name : Path.GetDirectoryName(program.Path) is { Length: > 0 } home ? home : ".";
        folder = new DirectoryInfo(program.Home).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? program.Home;
        watcher = Watcher(folder, string.Empty);
        above = Above();
        watcher.EnableRaisingEvents = true; // before the text is read, so that no save between the two is missed
        Follow();
        saves = new Saves(() => TextOf(program), path => OutsideOf(path) is { } o ? ProgramPath.SeenOutside(path[(o.Name.Length + 1)..]) : program.HasBeside(path), ContentOf, Ignored);
    }

    /// <summary>Tells of every change in <paramref name="watched"/> once its events are raised; its files stand under <paramref name="under"/>, empty for the program's own folder.</summary>
    private FileSystemWatcher Watcher(string watched, string under)
    {
        var made = new FileSystemWatcher(watched)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
            InternalBufferSize = 65536,
        };
        made.Created += (_, e) => Add(e.FullPath, true);
        made.Changed += (_, e) =>
        {
            if (!Directory.Exists(e.FullPath)) // Windows tells of a folder too when a file in it comes or goes
            {
                Add(e.FullPath, false);
            }
        };
        made.Deleted += (_, e) => Add(e.FullPath, false);
        made.Renamed += (_, e) =>
        {
            Add(e.OldFullPath, false);
            Add(e.FullPath, true);
        };
        made.Error += (_, e) =>
        {
            if (e.GetException() is InternalBufferOverflowException)
            {
                Post(new Change(null, false, running));
                return;
            }

            if (under.Length > 0)
            {
                lost = true; // one made again at its path by now needs a new watch too
                Post(new Change(null, false, running)); // the run that starts tells of one that is gone
                return;
            }

            if (!Directory.Exists(watched)) // Windows tells of the end of the folder so
            {
                Gone();
                return;
            }

            broken = e.GetException().Message;
            Interrupt(Wake.Broken);
        };
        return made;

        void Add(string path, bool created) => Post(new Change(under + Path.GetRelativePath(watched, path).Replace('\\', '/'), created, running));
    }

    /// <summary>S43: watches the folders outside that <c>project.kz</c> names now, before a run reads them; one that is gone is the run's to tell.</summary>
    private void Follow()
    {
        var now = program.Outside();
        var made = now.Select(o => Directory.GetCreationTimeUtc(o.Path)).ToList();
        if (now.SequenceEqual(outside) && made.SequenceEqual(born) && !lost)
        {
            return;
        }

        lost = false;
        outside = now;
        born = made;
        others.ForEach(w => w.Dispose());
        others.Clear();
        foreach (var o in now)
        {
            var one = Watcher(o.Path, o.Name + "/");
            others.Add(one);
            one.EnableRaisingEvents = true;
        }
    }

    private OutsideFolder? OutsideOf(string path) => outside.FirstOrDefault(o => path.StartsWith(o.Name + "/", StringComparison.Ordinal));

    private HashSet<string> Ignored(IReadOnlyList<string> paths)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var part in paths.GroupBy(OutsideOf))
        {
            var under = part.Key is { } o ? o.Name + "/" : string.Empty;
            found.UnionWith(Git.Ignored(part.Key?.Path ?? folder, [.. part.Select(p => p[under.Length..])], Environment.GetEnvironmentVariable("PATH")).Select(p => under + p));
        }

        return found;
    }

    /// <summary>
    /// Y23: the watch of the folder above, for the end of the watched one, of which .NET tells nothing on Linux: the system's watch belongs to
    /// the folder that is gone, so one that is made again at its path is not seen either. A folder that gets another name, or is moved into another
    /// one, which is told as deleted, is gone from its path too, but for a command that stands in it, whose files are where they were. Null where
    /// nothing above can be watched.
    /// </summary>
    private FileSystemWatcher? Above()
    {
        var (home, name) = (Path.TrimEndingDirectorySeparator(folder), Path.GetFileName(Path.TrimEndingDirectorySeparator(folder)));
        if (Path.GetDirectoryName(home) is not { Length: > 0 } parent)
        {
            return null;
        }

        FileSystemWatcher? watch = null;
        try
        {
            var stands = Directory.GetCurrentDirectory() == home;
            watch = new FileSystemWatcher(parent) { NotifyFilter = NotifyFilters.DirectoryName };
            watch.Deleted += (_, e) =>
            {
                if (IsIt(e.Name) && !(stands && Stands()))
                {
                    Gone();
                }
            };
            watch.Renamed += (_, e) =>
            {
                if (IsIt(e.OldName) && !IsIt(e.Name) && !(stands && Stands()))
                {
                    Gone();
                }
            };
            watch.Error += (_, _) => // more changes than it holds
            {
                if (!Directory.Exists(folder))
                {
                    Gone();
                }
            };
            watch.EnableRaisingEvents = true;
            return watch;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            watch?.Dispose();
            return null;
        }

        bool IsIt(string? other) => string.Equals(other, name, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

        static bool Stands()
        {
            try
            {
                return Directory.GetCurrentDirectory().Length > 0;
            }
            catch (IOException) // the folder the command stands in is gone
            {
                return false;
            }
        }
    }

    private void Gone()
    {
        broken = $"not found: {named}";
        Interrupt(Wake.Broken);
    }

    /// <summary>
    /// Runs the tests of <paramref name="program"/> by <paramref name="run"/>, which writes on the two writers it gets, at the start and at
    /// each save, until a key or a signal ends the watch; <paramref name="terminal"/> is null where the output is none. The exit code:
    /// <see cref="WatchedTests.Code"/>, or 128 and the number of the signal.
    /// </summary>
    public static int Run(ProgramPath program, WatchedTests tests, TestOptions options, Terminal? terminal, TextWriter output, TextWriter error, Action<TextWriter, TextWriter> run)
    {
        if (!File.Exists(program.Folder ? program.In(ProgramPath.ProjectFile) : program.Path))
        {
            _ = program.Read(error); // says that it is not there
            return 1;
        }

        Watch watch;
        try
        {
            watch = new Watch(program);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or PlatformNotSupportedException)
        {
            error.Write(Unwatched(e.Message));
            return 1;
        }

        using (watch)
        using (Processes.Stops(number =>
        {
            watch.signal = number;
            watch.Interrupt(Wake.Signal);
        }))
        {
            return watch.Loop(program, tests, options, terminal, output, error, run);
        }
    }

    public void Dispose()
    {
        watcher.Dispose();
        above?.Dispose();
        others.ForEach(w => w.Dispose());
        changes.CompleteAdding();
    }

    private static string Unwatched(string why) =>
        $"error: watch (the folder cannot be watched)\n  note: {why}\n  help: run `kurz test` after each change; on Linux, fs.inotify.max_user_watches bounds how many folders can be watched\n";

    private int Loop(ProgramPath program, WatchedTests tests, TestOptions options, Terminal? terminal, TextWriter output, TextWriter error, Action<TextWriter, TextWriter> run)
    {
        new Thread(Listen) { IsBackground = true }.Start();
        if (terminal?.Key is { } key)
        {
            new Thread(() => Keys(key)) { IsBackground = true }.Start();
        }

        var asked = new HashSet<Wake> { Wake.All };
        while (true)
        {
            var own = new Shutter();
            lock (turn)
            {
                while (wakes.TryTake(out var more))
                {
                    asked.Add(more); // the run that starts here reads what they tell of
                }

                if (signal is not 0 and var number)
                {
                    return 128 + number;
                }

                if (asked.Contains(Wake.Broken))
                {
                    error.Write(Unwatched(broken ?? string.Empty));
                    return 1;
                }

                if (asked.Contains(Wake.Quit))
                {
                    return tests.Code(options);
                }

                Processes.Go();
                (shutter, running) = (own, true);
            }

            try
            {
                Follow();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or PlatformNotSupportedException)
            {
                error.Write(Unwatched(e.Message));
                return 1;
            }

            tests.Begin(asked.Contains(Wake.All));
            terminal?.Clear();
            run(new Shut(output, own), new Shut(error, own));
            Thread.Sleep(Quiet); // the system can tell of a file after the test that wrote it ended
            lock (turn)
            {
                running = false;
            }

            Post(null);
            read.WaitOne();
            if (wakes.Count == 0)
            {
                Tell();
            }

            asked = [wakes.Take()];
        }

        void Tell()
        {
            if (saves.During() is { Count: > 0 } files)
            {
                error.Write($"note: written while the tests ran, so no run starts for {(files.Count == 1 ? "it" : "them")}: {string.Join(", ", files.Take(3))}{(files.Count > 3 ? string.Create(CultureInfo.InvariantCulture, $" and {files.Count - 3} more") : string.Empty)}\n");
            }

            if (terminal is not null)
            {
                output.Write(Status(program.Name, tests, terminal.Key is not null));
                output.Flush();
            }
        }
    }

    /// <summary>The line a watch on a terminal waits under.</summary>
    internal static string Status(string name, WatchedTests tests, bool keys)
    {
        var state = !tests.Ran ? "no test ran"
            : string.Create(CultureInfo.InvariantCulture, $"{tests.Failing} failing{(tests.Skipped > 0 ? $", {tests.Skipped} skipped" : string.Empty)}");
        return $"watching {name}: {state}{(keys ? "; Enter runs all, q ends" : string.Empty)}\n";
    }

    private void Keys(Func<char> key)
    {
        while (true)
        {
            switch (key())
            {
                case '\n':
                    Interrupt(Wake.All);
                    break;
                case 'q' or 'Q':
                    Interrupt(Wake.Quit);
                    return;
            }
        }
    }

    /// <summary>Ends the run under way, if one is, and wakes the loop.</summary>
    private void Interrupt(Wake wake)
    {
        lock (turn)
        {
            if (running && shutter is { } under)
            {
                under.Close();
                Processes.Halt();
            }

            wakes.Add(wake);
        }
    }

    private void Post(Change? change)
    {
        try
        {
            changes.Add(change);
        }
        catch (InvalidOperationException)
        {
            // the watch ended as the system told of it
        }
    }

    /// <summary>Gathers the changes up to a quiet moment and has <see cref="Saves"/> read them.</summary>
    private void Listen()
    {
        while (changes.TryTake(out var change, Timeout.Infinite))
        {
            var clock = Stopwatch.StartNew();
            var batch = new List<Change>();
            var asked = change is null;
            while (true)
            {
                if (change is { } one)
                {
                    batch.Add(one);
                }

                if (asked || clock.Elapsed > Longest || !changes.TryTake(out change, Quiet))
                {
                    break;
                }

                asked = change is null;
            }

            var saved = saves.Read(batch);
            if (saved != Saved.Nothing)
            {
                Interrupt(saved.HasFlag(Saved.Beside) ? Wake.All : Wake.Program);
            }

            if (asked)
            {
                read.Set();
            }
        }
    }

    /// <summary>The names and the bytes of the program's files, as one hash; what keeps them from being read, where something does.</summary>
    private static string TextOf(ProgramPath program)
    {
        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (var file in program.Files())
            {
                hash.AppendData(Encoding.UTF8.GetBytes(file + "\0"));
                hash.AppendData(SHA256.HashData(File.ReadAllBytes(file)));
            }

            return Convert.ToHexString(hash.GetHashAndReset());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return e.Message;
        }
    }

    private string? ContentOf(string path)
    {
        if (OutsideOf(path) is not { } o)
        {
            return Held(Path.Combine(folder, path));
        }

        var held = Held(Path.Combine(o.Path, path[(o.Name.Length + 1)..]));
        return held is null ? null : o.Path + "\0" + held; // S43: a file of another folder under the same name is another file
    }

    private static string? Held(string path)
    {
        var file = new FileInfo(path);
        try
        {
            if (!file.Exists)
            {
                return Directory.Exists(file.FullName) ? "folder" : null;
            }

            if (file.Length == 0)
            {
                return string.Empty; // a pipe shows as a file of no bytes, and a read of it waits
            }

            using var bytes = file.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return Convert.ToHexString(SHA256.HashData(bytes));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return e.Message;
        }
    }
}
