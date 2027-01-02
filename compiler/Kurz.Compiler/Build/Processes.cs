using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Kurz.Compiler.Build;

/// <summary>Runs the programs the compiler needs: clang, the program <c>kurz run</c> and <c>kurz exec</c> built, and in the tests the command itself.</summary>
public static class Processes
{
    private static int signalled;

    /// <summary>Y21: the number of the signal that ends a run which finishes its own work first (<see cref="Stops"/>), 0 before one; set before a test's process gets the signal, so that its end is not read as the test's.</summary>
    internal static int Signalled => Volatile.Read(ref signalled);

    /// <summary>
    /// Holds the first interrupt, hangup, quit or request to end off this process, which reads <see cref="Signalled"/>, ends its run and
    /// removes what it made; a second one ends it as any does. Inside another hold it holds nothing of its own. <paramref name="then"/>
    /// gets the number of the signal held off.
    /// </summary>
    internal static IDisposable Stops(Action<int>? then = null)
    {
        if (Interlocked.CompareExchange(ref stopping, 1, 0) != 0)
        {
            return new Stopping([], false);
        }

        Volatile.Write(ref signalled, 0);
        return new Stopping([.. new[] { (PosixSignal.SIGINT, 2), (PosixSignal.SIGQUIT, 3), (PosixSignal.SIGHUP, 1), (PosixSignal.SIGTERM, 15) }.Select(s => PosixSignalRegistration.Create(s.Item1, c =>
        {
            c.Cancel = Interlocked.Increment(ref held) == 1;
            Volatile.Write(ref signalled, s.Item2);
            then?.Invoke(s.Item2);
        }))], true);
    }

    private static int stopping;

    private static int held;

    /// <summary>Y23: what <see cref="Signalled"/> gives once <see cref="Halt"/> ended a run, the number of the signal its processes get.</summary>
    internal const int Halted = 9;

    private static readonly HashSet<Child> Children = [];

    /// <summary>Y23: ends every program that <see cref="Bounded"/> runs, with the processes it started, and each one that starts before <see cref="Go"/>.</summary>
    internal static void Halt()
    {
        Volatile.Write(ref signalled, Halted);
        if (OperatingSystem.IsLinux())
        {
            Group.Forward(Halted);
        }

        lock (Children)
        {
            foreach (var child in Children)
            {
                try
                {
                    child.Kill();
                }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException)
                {
                    // it ended first
                }
            }
        }
    }

    /// <summary>Y23: lets programs run again after <see cref="Halt"/>.</summary>
    internal static void Go() => Volatile.Write(ref signalled, 0);

    private sealed class Stopping(IReadOnlyList<PosixSignalRegistration> registrations, bool holds) : IDisposable
    {
        public void Dispose()
        {
            foreach (var registration in registrations)
            {
                registration.Dispose();
            }

            if (holds)
            {
                Volatile.Write(ref held, 0);
                Volatile.Write(ref stopping, 0);
            }
        }
    }

    /// <summary>The time the streams of a program get to end once it has ended, when its limit has passed.</summary>
    private static readonly TimeSpan Drain = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Runs a program to its end with both of its streams captured, or ends it when the time is up;
    /// the exit code with what it wrote. Its standard input is an empty pipe whose writing end is closed, so that it
    /// runs with nothing on it, as chapter 0 runs a case, and a read of it ends at once, wherever the
    /// caller's own input comes from (S22); where <paramref name="input"/> is given, the pipe carries that text in UTF-8, written
    /// while the program runs and its streams are read, and is closed after it, so that clang reads a program's IR from it and the
    /// IR reaches no file. A program that ends, or closes its input, before it read the whole text ends the write, and what it
    /// wrote says why. A program that is not there or does not start answers with
    /// the code -1 and says so on its error stream. The variables given are set for it, a null one
    /// taken away. The streams are waited for within what remains of the limit: a child the program
    /// left running holds them past the program's end, and no end of the program's tree reaches it once
    /// its new parent has taken it over, the nearest ancestor marked as a subreaper or else the first
    /// process of the system, so on Linux each process that holds the write end of one of them then is
    /// found by the pipes it holds and ended, and the run answers -1 with each one's pid on the error
    /// stream, and whether it was ended (knowledge/an-orphan-holds-the-output-of-its-program.md).
    /// </summary>
    public static (int Code, string Output, string Error) Capture(string file, IReadOnlyList<string> arguments, string? workingDirectory, TimeSpan limit, IReadOnlyDictionary<string, string?>? environment = null, string? input = null)
    {
        var run = Bounded(file, arguments, workingDirectory, limit, environment, input);
        return (run.Code, run.Output, run.Error + run.Note);
    }

    /// <summary>
    /// What <see cref="Bounded"/> gives of a run: the exit code, -1 as <see cref="Capture"/> gives it, what the program wrote on its two
    /// streams, whether it ended within its limit, and what <see cref="Capture"/> adds to its error stream, empty where the program ended
    /// within its limit and its streams with it.
    /// </summary>
    public sealed record BoundedRun(int Code, string Output, string Error, bool Answered, string Note)
    {
        /// <summary>Y21: whether the system started the program.</summary>
        public bool Started { get; init; } = true;
    }

    /// <summary> Runs a program as <see cref="Capture"/> does, and gives what the program wrote apart from what the run says of its end, and whether
    /// the program ended within its limit, which the runner of <c>kurz test</c> reads as a test's end at its bound (Y16). Where <paramref
    /// name="whole"/> is set, the end at the limit reaches the processes the program started, those whose parent ended before it among them, which no
    /// walk of its tree finds once their new parent took them over, as cargo-nextest ends a test's (assumed): on Linux the program starts in a process
    /// group of its own, which the limit ends whole (<see cref="Group"/>), and on Windows it is put into a job object, which the limit ends whole and
    /// which ends what is left in it when the run ends (<see cref="Job"/>). A process that left the group, or that the program started before it joined
    /// its job, is not reached, and a program that ended before it joined its job ran without one (<see cref="Joined"/>). A run of the whole takes no
    /// <paramref name="input"/>, which the group gives no pipe to write (<see cref="Group"/>): the two together are refused before any start. Where
    /// <paramref name="at"/> says what the program is at, the limit holds each of its answers in place of the whole run, read four times a second, so
    /// that a program that goes on from one piece of work to the next runs on, and of each stream the last 65536 characters are kept (Y26).
    /// </summary>
    public static BoundedRun Bounded(string file, IReadOnlyList<string> arguments, string? workingDirectory, TimeSpan limit, IReadOnlyDictionary<string, string?>? environment = null, string? input = null, bool whole = false, Func<long>? at = null)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        if (whole && input is not null)
        {
            throw new ArgumentException("a run of the whole group or job takes no input", nameof(input));
        }

        try
        {
            using IStarted? process = whole && OperatingSystem.IsLinux()
                ? Group.Start(file, arguments, workingDirectory, environment)
                : Child.Start(file, arguments, workingDirectory, environment, input is not null, whole);
            if (process is null)
            {
                return new BoundedRun(-1, string.Empty, string.Empty, true, $"`{file}` did not start") { Started = false };
            }

            if (Signalled == Halted)
            {
                process.End(); // it started as the run was ended
            }

            var clock = Stopwatch.StartNew();
            var pipes = Pipes(process.Output.BaseStream, process.Error.BaseStream);
            var output = at is null ? process.Output.ReadToEndAsync() : Tail(process.Output);
            var error = at is null ? process.Error.ReadToEndAsync() : Tail(process.Error);
            var fed = input is null ? Task.CompletedTask : Feed(process.Input!, input);
            var answered = at is null ? process.Exited(limit) : Moves(process, limit, at);
            var stood = string.Empty;
            if (!answered)
            {
                // read before the end, which takes the program's entry away
                stood = OperatingSystem.IsLinux() ? Stood("/proc", process.Id) : string.Empty;
                process.End();
            }

            fed.Wait(Drain); // a write the program's end broke has ended by now; one it did not end is left to its task
            var ending = answered ? "ended" : $"gave no answer within {limit.TotalSeconds} s and was ended{stood}";
            var rest = limit - clock.Elapsed;
            if (!Task.WaitAll([output, error], rest > Drain ? rest : Drain))
            {
                var orphans = Holders("/proc", pipes, Environment.ProcessId);
                var ended = End("/proc", orphans);
                var drained = Task.WaitAll([output, error], Drain);
                var held = Held(orphans, ended);
                return new BoundedRun(-1, drained ? output.Result : string.Empty, drained ? error.Result : string.Empty, answered, $"\n`{file}` {ending}, and an orphan holds its output: {held}");
            }

            if (!answered)
            {
                return new BoundedRun(-1, output.Result, error.Result, answered, $"\n`{file}` {ending}");
            }

            return new BoundedRun(process.Code, output.Result, error.Result, answered, string.Empty);
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            return new BoundedRun(-1, string.Empty, string.Empty, true, $"`{file}` did not start: {e.Message}") { Started = false };
        }
    }

    /// <summary>Whether the program ended before <paramref name="at"/> gave one answer for as long as <paramref name="limit"/>.</summary>
    private static bool Moves(IStarted process, TimeSpan limit, Func<long> at)
    {
        var clock = Stopwatch.StartNew();
        var pause = limit < Look ? limit : Look;
        var (seen, since) = (at(), TimeSpan.Zero);
        while (!process.Exited(pause))
        {
            var now = at();
            if (now != seen)
            {
                (seen, since) = (now, clock.Elapsed);
            }
            else if (clock.Elapsed - since >= limit)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The time between two looks at what a program is at (<see cref="Moves"/>).</summary>
    private static readonly TimeSpan Look = TimeSpan.FromMilliseconds(250);

    /// <summary>The last 65536 characters of a stream, read to its end, so that a program that writes for hours fills no memory here.</summary>
    private static async Task<string> Tail(StreamReader stream)
    {
        const int Kept = 65536;
        var text = new StringBuilder();
        var piece = new char[4096];
        while (await stream.ReadAsync(piece).ConfigureAwait(false) is var read and > 0)
        {
            text.Append(piece, 0, read);
            if (text.Length > 2 * Kept)
            {
                text.Remove(0, text.Length - Kept);
            }
        }

        return text.Length > Kept ? text.ToString(text.Length - Kept, Kept) : text.ToString();
    }

    /// <summary>
    /// Writes <paramref name="text"/> on a program's standard input and closes it, on a task of its own, so that a program that writes
    /// while it reads is read meanwhile. A write the program's end or its close of its input breaks ends the task, and the run answers
    /// with what the program wrote.
    /// </summary>
    private static Task Feed(StreamWriter input, string text) => Task.Run(() =>
    {
        try
        {
            input.Write(text);
            input.Close();
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException)
        {
            // the program ended, or closed its input, before it read the whole text: what it wrote says why
        }
    });

    /// <summary>
    /// The pipes of the program's two streams as Linux names them, <c>pipe:[inode]</c>, read from this process's own ends of
    /// them, which the same name stands for; none elsewhere, where no list of a process's handles is read.
    /// </summary>
    private static HashSet<string> Pipes(Stream output, Stream error)
    {
        var pipes = new HashSet<string>(StringComparer.Ordinal);
        if (!OperatingSystem.IsLinux())
        {
            return pipes;
        }

        foreach (var stream in new[] { output, error })
        {
            if (stream is PipeStream pipe && new FileInfo($"/proc/self/fd/{pipe.SafePipeHandle.DangerousGetHandle()}").LinkTarget is { } name)
            {
                pipes.Add(name);
            }
        }

        return pipes;
    }

    /// <summary>
    /// A process that holds the write end of one of a run's pipes, with its start as <c>/proc/&lt;pid&gt;/stat</c> gives it (its 22nd
    /// field, in clock ticks after the boot), by which its end tells it from a process that took its id since.
    /// </summary>
    internal readonly record struct Holder(int Pid, ulong Start);

    /// <summary>
    /// Each process under <paramref name="proc"/> other than <paramref name="self"/> that holds the write end of one of the
    /// <paramref name="pipes"/>, read from its handles: <c>fd/&lt;n&gt;</c> names the pipe, which both of its ends share, and
    /// <c>fdinfo/&lt;n&gt;</c> says which end it is, by the access mode of its flags. A child that another thread of this process
    /// forked holds this process's read ends until its exec, and is no holder.
    /// </summary>
    internal static List<Holder> Holders(string proc, HashSet<string> pipes, int self)
    {
        var found = new List<Holder>();
        if (pipes.Count == 0)
        {
            return found;
        }

        foreach (var entry in Directory.EnumerateDirectories(proc))
        {
            if (!int.TryParse(Path.GetFileName(entry), NumberStyles.None, CultureInfo.InvariantCulture, out var pid) || pid == self)
            {
                continue;
            }

            try
            {
                if (Directory.EnumerateFileSystemEntries(Path.Combine(entry, "fd")).Any(fd => HoldsWriteEnd(fd, Path.Combine(entry, "fdinfo", Path.GetFileName(fd)), pipes))
                    && Start(entry) is { } start)
                {
                    found.Add(new Holder(pid, start));
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // a process that ended while it was read, or one whose handles this user may not read: neither holds the pipes
            }
        }

        return found;
    }

    /// <summary>
    /// Whether the handle <paramref name="fd"/> is one of the <paramref name="pipes"/>, open for writing as its <c>fdinfo</c> file at
    /// <paramref name="info"/> says. A handle that closed while it was read is no writer, and the process's other handles are read.
    /// </summary>
    internal static bool HoldsWriteEnd(string fd, string info, HashSet<string> pipes)
    {
        try
        {
            return new FileInfo(fd).LinkTarget is { } name && pipes.Contains(name) && Writes(info);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Whether the handle that the <c>fdinfo</c> file at <paramref name="info"/> describes is open for writing: the access mode of its
    /// flags, written in octal, is 1 or 2, which their last digit holds. Flags that are no octal number are no writer's.
    /// </summary>
    private static bool Writes(string info)
    {
        foreach (var line in File.ReadLines(info))
        {
            if (line.StartsWith("flags:", StringComparison.Ordinal))
            {
                var flags = line["flags:".Length..].Trim();
                return flags.Length > 0 && flags.All(c => c is >= '0' and <= '7') && ((flags[^1] - '0') & 3) is 1 or 2;
            }
        }

        return false;
    }

    /// <summary>
    /// The start of the process whose <c>/proc</c> entry is <paramref name="entry"/>: the 22nd field of its <c>stat</c>, counted from
    /// the end of its name in brackets, which may hold a space; none where the field is not a number, or the text ends first.
    /// </summary>
    private static ulong? Start(string entry)
    {
        var stat = File.ReadAllText(Path.Combine(entry, "stat"));
        var close = stat.LastIndexOf(')');
        if (close < 0 || close + 2 > stat.Length)
        {
            return null;
        }

        var fields = stat[(close + 2)..].Split(' ');
        return fields.Length > 19 && ulong.TryParse(fields[19], NumberStyles.None, CultureInfo.InvariantCulture, out var start) ? start : null;
    }

    /// <summary>
    /// Ends each of the <paramref name="holders"/>, where its entry under <paramref name="proc"/> still gives the start it was found
    /// with, and gives back the ones it ended; one that ended first, or whose id another process took since, is passed over. It ends
    /// the holder alone and not its tree: a process of the tree that holds a write end is a holder of its own, and one that holds
    /// none holds nothing the run waits on.
    /// </summary>
    internal static List<Holder> End(string proc, List<Holder> holders)
    {
        var ended = new List<Holder>();
        foreach (var holder in holders)
        {
            try
            {
                if (Start(Path.Combine(proc, holder.Pid.ToString(CultureInfo.InvariantCulture))) != holder.Start)
                {
                    continue;
                }

                using var orphan = Process.GetProcessById(holder.Pid);
                orphan.Kill();
                ended.Add(holder);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // IOException and UnauthorizedAccessException: its entry was gone or could not be read; ArgumentException and
                // InvalidOperationException: it ended; Win32Exception: it could not be ended. The run answers with what it has.
            }
        }

        return ended;
    }

    /// <summary>
    /// Where the process <paramref name="pid"/> stood when its run's limit passed, as Linux shows it under <paramref name="proc"/>, for the
    /// error of a run that ends a program at its limit: its state, the first field after the name in its <c>stat</c>; the kernel function
    /// it sleeps in, its <c>wchan</c>; and its <c>syscall</c>, the number of the call it is in with the call's six arguments, without the
    /// stack pointer and the program counter that follow them, or <c>-1</c> alone for a process that waits outside a call, or
    /// <c>running</c> (proc(5)). An argument that can be an address is given as <c>addr</c> (<see cref="Address"/>), so that the error
    /// names the call and its descriptors, counts and flags, and not where the program's memory lies. Where an entry cannot be read, it
    /// says so.
    /// </summary>
    internal static string Stood(string proc, int pid)
    {
        var entry = Path.Combine(proc, pid.ToString(CultureInfo.InvariantCulture));
        try
        {
            var stat = File.ReadAllText(Path.Combine(entry, "stat"));
            var close = stat.LastIndexOf(')');
            var state = close < 0 || close + 2 >= stat.Length ? string.Empty : stat[(close + 2)..].Split(' ')[0];
            var wchan = File.ReadAllText(Path.Combine(entry, "wchan")).Trim();
            var words = File.ReadAllText(Path.Combine(entry, "syscall")).Trim().Split(' ');
            var call = words[0] == "-1" ? "-1" : string.Join(' ', words.Take(7).Select((word, i) => i > 0 && Address(word) ? "addr" : word));
            return state.Length == 0 || call.Length == 0
                ? "; where it stood could not be read"
                : $"; where it stood, as /proc gave it: state {state}, wchan {wchan}, syscall {call}";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // an entry gone, the process having ended at the limit, or one this user may not read
            return "; where it stood could not be read";
        }
    }

    /// <summary>
    /// Whether an argument of <c>syscall</c> can be an address: 0x10000 or more. Below that Linux maps no program's memory (the default
    /// of <c>vm.mmap_min_addr</c>), so a smaller value is a descriptor, a count or a flag; a count of 0x10000 or more is given as
    /// <c>addr</c> too.
    /// </summary>
    private static bool Address(string word) =>
        word.StartsWith("0x", StringComparison.Ordinal)
        && ulong.TryParse(word.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value)
        && value >= 0x10000;

    /// <summary>
    /// What the error stream of a run says of the <paramref name="found"/> holders: each one's pid, and whether it is among the
    /// <paramref name="ended"/>, as <c>pid 100, ended; pid 101, not ended</c>.
    /// </summary>
    internal static string Held(List<Holder> found, List<Holder> ended) =>
        found.Count == 0 ? "no process that holds it was found" : string.Join("; ", found.Select(h => $"pid {h.Pid}, {(ended.Contains(h) ? "ended" : "not ended")}"));

    /// <summary> How <c>kurz run</c> and <c>kurz exec</c> start the program: in the caller's directory, with the words after
    /// <c>--</c> as its arguments, each as it was given, and with the command's standard input, output and error as they are,
    /// nothing redirected.
    /// </summary>
    public static ProcessStartInfo Inheriting(string file, IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        var info = new ProcessStartInfo(file) { UseShellExecute = false };
        foreach (var a in arguments)
        {
            info.ArgumentList.Add(a);
        }

        return info;
    }

    /// <summary> Runs the program to its end, as <see cref="Inheriting"/> starts it, and gives its exit code: on Linux 128 and the
    /// signal's number where a signal ended it, as .NET reports it. While it runs, the terminal's interrupt, and on Linux its
    /// quit, which the terminal sends to the command and the program alike, do not end this process, so that the program alone
    /// ends by them (as cargo does on Windows and C's <c>system()</c> does). A program that does not start throws <see
    /// cref="System.ComponentModel.Win32Exception"/>.
    /// </summary>
    public static int Run(string file, IReadOnlyList<string> arguments)
    {
        using var interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, c => c.Cancel = true);
        using var quit = OperatingSystem.IsWindows() ? null : PosixSignalRegistration.Create(PosixSignal.SIGQUIT, c => c.Cancel = true);
        using var process = Process.Start(Inheriting(file, arguments)) ?? throw new System.ComponentModel.Win32Exception($"`{file}` did not start");
        process.WaitForExit();
        return process.ExitCode;
    }

    /// <summary>A program <see cref="Bounded"/> started, its two streams read and its end waited for.</summary>
    private interface IStarted : IDisposable
    {
        /// <summary>The id of the program's process.</summary>
        public int Id { get; }

        /// <summary>What the program writes on its standard output.</summary>
        public StreamReader Output { get; }

        /// <summary>What the program writes on its standard error.</summary>
        public StreamReader Error { get; }

        /// <summary>The program's standard input where the caller writes on it, null where it was closed at the start (S22).</summary>
        public StreamWriter? Input { get; }

        /// <summary>The program's exit code once it ended: on Linux 128 and the signal's number where a signal ended it, as .NET gives it.</summary>
        public int Code { get; }

        /// <summary>Whether the program ended within <paramref name="limit"/>.</summary>
        public bool Exited(TimeSpan limit);

        /// <summary>Ends the program at its limit, with what of its work the end reaches, and waits for the program's end.</summary>
        public void End();
    }

    /// <summary> Puts a started <paramref name="process"/> into a job by <paramref name="hold"/> (<see cref="Job.Hold"/> on Windows),
    /// which joins it only after it started, and so possibly after it ended: a process that has ended where the join is refused ran whole,
    /// and stays without a job, the processes it started outside it as those a program starts before it joins are, in place of a program
    /// read as one that did not start, as processkit, a crate of Rust, reads a child that exited before its assignment (assumed). Any
    /// other refusal ends the process and its tree, waits for its end and throws again, the process left to its caller.
    /// </summary>
    internal static TJob? Joined<TJob>(Process process, Func<Process, TJob> hold)
        where TJob : class
    {
        try
        {
            return hold(process);
        }
        catch (System.ComponentModel.Win32Exception) when (process.HasExited)
        {
            return null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
            throw;
        }
    }

    /// <summary>
    /// A program started as .NET starts a process, whose end at its limit ends its tree, the processes that are its children and theirs;
    /// on Windows, where <see cref="Bounded"/> ends its work whole, its job too (<see cref="Job"/>).
    /// </summary>
    private sealed class Child(Process process, Job? job) : IStarted
    {
        public int Id => process.Id;

        public StreamReader Output => process.StandardOutput;

        public StreamReader Error => process.StandardError;

        public StreamWriter? Input => process.StandardInput;

        public int Code => process.ExitCode;

        /// <summary>
        /// Starts the program with its three streams redirected, its input closed where <paramref name="fed"/> is not set, and on Windows
        /// in a job of its own where <paramref name="whole"/> is; null where .NET started none. A job that cannot be made or taken by a
        /// program that still runs ends the program it started and throws <see cref="System.ComponentModel.Win32Exception"/>, which
        /// <see cref="Bounded"/> answers as a program that did not start; a program that ended before it joined runs without one
        /// (<see cref="Joined"/>).
        /// </summary>
        public static Child? Start(string file, IReadOnlyList<string> arguments, string? workingDirectory, IReadOnlyDictionary<string, string?>? environment, bool fed, bool whole)
        {
            var info = new ProcessStartInfo(file)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = workingDirectory ?? string.Empty,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, // what clang and the command write, whatever the console's page
                StandardErrorEncoding = Encoding.UTF8,
                StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), // the text alone, with no mark of its order before it
            };
            foreach (var a in arguments)
            {
                info.ArgumentList.Add(a);
            }

            foreach (var (name, value) in environment ?? new Dictionary<string, string?>())
            {
                info.Environment[name] = value;
            }

            var process = Process.Start(info);
            if (process is null)
            {
                return null;
            }

            Job? job = null;
            if (whole && OperatingSystem.IsWindows())
            {
                try
                {
                    job = Joined(process, Job.Hold);
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    process.Dispose();
                    throw;
                }
            }

            if (!fed)
            {
                process.StandardInput.Close(); // nothing on its standard input (S22)
            }

            var child = new Child(process, job);
            lock (Children)
            {
                Children.Add(child);
            }

            return child;
        }

        public bool Exited(TimeSpan limit) => process.WaitForExit((int)limit.TotalMilliseconds);

        /// <summary>Ends the program and what of its work <see cref="End"/> reaches, and waits for nothing.</summary>
        public void Kill()
        {
            process.Kill(entireProcessTree: true);
            job?.End();
        }

        public void End()
        {
            Kill();
            process.WaitForExit();
        }

        public void Dispose()
        {
            lock (Children)
            {
                Children.Remove(this);
            }

            process.Dispose();
            job?.Dispose();
        }
    }

    /// <summary>
    /// A job object of Windows that a program's process is put into once it started, made to end the processes in it when its last
    /// handle closes, so that the end at the limit, and the end of the run, reach every process the program started after it joined,
    /// whatever ended between them (<c>JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE</c>).
    /// </summary>
    private sealed class Job : IDisposable
    {
        private readonly JobHandle handle;

        private Job(JobHandle handle) => this.handle = handle;

        /// <summary>Puts <paramref name="process"/> into a new job; a job that cannot be made, set or joined throws.</summary>
        public static Job Hold(Process process)
        {
            var handle = Native.CreateJob(IntPtr.Zero, IntPtr.Zero);
            var limits = Marshal.AllocHGlobal(Native.LimitsSize);
            try
            {
                Marshal.Copy(new byte[Native.LimitsSize], 0, limits, Native.LimitsSize);
                Marshal.WriteInt32(limits, Native.LimitFlagsOffset, Native.KillOnJobClose);
                if (handle.IsInvalid || !Native.SetJobLimits(handle, Native.ExtendedLimits, limits, Native.LimitsSize) || !Native.AssignToJob(handle, process.SafeHandle))
                {
                    var error = Marshal.GetLastPInvokeError();
                    handle.Dispose();
                    throw new System.ComponentModel.Win32Exception(error);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(limits);
            }

            return new Job(handle);
        }

        /// <summary>Ends every process in the job.</summary>
        public void End() => _ = Native.TerminateJob(handle, 1);

        public void Dispose() => handle.Dispose();
    }

    /// <summary>The handle of a <see cref="Job"/>, closed with the handle's own call.</summary>
    private sealed class JobHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public JobHandle()
            : base(ownsHandle: true)
        {
        }

        protected override bool ReleaseHandle() => Native.CloseHandle(handle);
    }

    /// <summary>
    /// A program started on Linux in a process group of its own, through <c>posix_spawn</c>, since .NET's start of a process makes no group
    /// there: the end at its limit ends the group whole. The terminal sends its interrupt and its quit to its own group alone, so this process
    /// passes them, a hangup and a request to end on to every group a run holds (<see cref="Forward"/>), and a test's process ends with the
    /// command as it did in the command's group. A thread of its own waits for the program's end and leaves it unreaped, so that no other
    /// process takes the group's id while the group is ended; the code is read once the program ended. Its standard input is an empty pipe
    /// whose writing end is closed (S22), and every signal starts at its default, unblocked, as .NET starts a process.
    /// </summary>
    internal sealed class Group : IStarted
    {
        /// <summary>The groups of the runs under way.</summary>
        private static readonly HashSet<int> Live = [];

        /// <summary>The handlers that pass a signal on, made at the first start.</summary>
        private static readonly Lazy<PosixSignalRegistration[]> Passing = new(() =>
            [Pass(PosixSignal.SIGINT, 2), Pass(PosixSignal.SIGQUIT, 3), Pass(PosixSignal.SIGHUP, 1), Pass(PosixSignal.SIGTERM, 15)]);

        private readonly int pid;
        private readonly ManualResetEventSlim exited = new();
        private int? code;

        private Group(int pid, StreamReader output, StreamReader error)
        {
            this.pid = pid;
            Output = output;
            Error = error;
        }

        public int Id => pid;

        public StreamReader Output { get; }

        public StreamReader Error { get; }

        public StreamWriter? Input => null;

        public int Code => Reap();

        /// <summary>
        /// Starts <paramref name="file"/>, found as <c>execvp</c> finds it, with <paramref name="arguments"/>, in
        /// <paramref name="workingDirectory"/> where it is given, with this process's variables and <paramref name="environment"/>'s, a
        /// null one taken away; an error of the start throws <see cref="System.ComponentModel.Win32Exception"/>.
        /// </summary>
        public static Group Start(string file, IReadOnlyList<string> arguments, string? workingDirectory, IReadOnlyDictionary<string, string?>? environment)
        {
            _ = Passing.Value;
            var opened = new List<int>();
            var buffers = new List<IntPtr>();
            var texts = new List<IntPtr>();
            try
            {
                var input = Pipe(opened);
                var output = Pipe(opened);
                var error = Pipe(opened);
                var actions = Buffer(buffers);
                var attributes = Buffer(buffers);
                var signals = Buffer(buffers);
                Check(Native.ActionsInit(actions));
                try
                {
                    Check(Native.AttributesInit(attributes));
                    try
                    {
                        Check(Native.AddDup2(actions, input[0], 0));
                        Check(Native.AddDup2(actions, output[1], 1));
                        Check(Native.AddDup2(actions, error[1], 2));
                        if (!string.IsNullOrEmpty(workingDirectory))
                        {
                            Check(Native.AddDirectory(actions, workingDirectory));
                        }

                        Check(Native.SetFlags(attributes, Native.SpawnGroup | Native.SpawnDefaults | Native.SpawnMask));
                        Check(Native.SetGroup(attributes, 0));
                        _ = Native.FillSet(signals);
                        Check(Native.SetDefaults(attributes, signals));
                        _ = Native.EmptySet(signals);
                        Check(Native.SetMask(attributes, signals));
                        // a path with a directory is read from this process's directory, before the child's change of its own
                        var path = file.Contains('/', StringComparison.Ordinal) ? Path.GetFullPath(file) : file;
                        Check(Native.Spawn(out var pid, path, actions, attributes, Texts(texts, [file, .. arguments]), Texts(texts, Variables(environment))));
                        lock (Live)
                        {
                            Live.Add(pid);
                        }

                        var started = new Group(pid, Reader(opened, output[0]), Reader(opened, error[0]));
                        new Thread(started.Wait) { IsBackground = true }.Start();
                        return started;
                    }
                    finally
                    {
                        _ = Native.AttributesDestroy(attributes);
                    }
                }
                finally
                {
                    _ = Native.ActionsDestroy(actions);
                }
            }
            finally
            {
                foreach (var descriptor in opened)
                {
                    _ = Native.Close(descriptor); // the child's ends, and the writing end of its input, which nothing writes on
                }

                buffers.ForEach(Marshal.FreeHGlobal);
                texts.ForEach(Marshal.FreeCoTaskMem);
            }
        }

        /// <summary>Passes the signal numbered <paramref name="number"/> on to every group of a run under way.</summary>
        internal static void Forward(int number)
        {
            lock (Live)
            {
                foreach (var group in Live)
                {
                    _ = Native.Kill(-group, number);
                }
            }
        }

        public bool Exited(TimeSpan limit) => exited.Wait(limit);

        public void End()
        {
            _ = Native.Kill(-pid, Native.KillSignal);
            exited.Wait();
        }

        public void Dispose()
        {
            if (!exited.IsSet)
            {
                End();
            }

            _ = Reap();
            exited.Dispose();
            Output.Dispose();
            Error.Dispose();
        }

        private static PosixSignalRegistration Pass(PosixSignal signal, int number) => PosixSignalRegistration.Create(signal, _ =>
        {
            Volatile.Write(ref signalled, number);
            Forward(number);
        });

        private static void Check(int error)
        {
            if (error != 0)
            {
                throw new System.ComponentModel.Win32Exception(error);
            }
        }

        private static int[] Pipe(List<int> opened)
        {
            var ends = new int[2];
            if (Native.Pipe(ends, Native.CloseOnExec) != 0)
            {
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());
            }

            opened.AddRange(ends);
            return ends;
        }

        private static IntPtr Buffer(List<IntPtr> buffers)
        {
            var buffer = Marshal.AllocHGlobal(Native.Opaque);
            buffers.Add(buffer);
            return buffer;
        }

        /// <summary>The texts as C reads a list of them: each in UTF-8 with a zero after it, and a null pointer after the last.</summary>
        private static IntPtr[] Texts(List<IntPtr> texts, IEnumerable<string> values)
        {
            var pointers = values.Select(Marshal.StringToCoTaskMemUTF8).ToList();
            texts.AddRange(pointers);
            return [.. pointers, IntPtr.Zero];
        }

        private static IEnumerable<string> Variables(IReadOnlyDictionary<string, string?>? environment)
        {
            var variables = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (System.Collections.DictionaryEntry variable in Environment.GetEnvironmentVariables())
            {
                variables[(string)variable.Key] = (string?)variable.Value ?? string.Empty;
            }

            foreach (var (name, value) in environment ?? new Dictionary<string, string?>())
            {
                if (value is null)
                {
                    variables.Remove(name);
                }
                else
                {
                    variables[name] = value;
                }
            }

            return variables.Select(v => $"{v.Key}={v.Value}");
        }

        /// <summary>A reader of the reading end <paramref name="descriptor"/>, which it owns from then on.</summary>
        private static StreamReader Reader(List<int> opened, int descriptor)
        {
            opened.Remove(descriptor);
            return new StreamReader(new AnonymousPipeClientStream(PipeDirection.In, new SafePipeHandle(descriptor, ownsHandle: true)), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        }

        /// <summary>Waits for the program's end, which it leaves to <see cref="Reap"/>.</summary>
        private void Wait()
        {
            var info = Marshal.AllocHGlobal(Native.InfoSize);
            try
            {
                while (Native.WaitId(Native.ById, pid, info, Native.ExitedOnly | Native.NoWait) != 0 && Marshal.GetLastPInvokeError() == Native.Interrupted)
                {
                    // a signal broke the wait: wait again
                }
            }
            finally
            {
                Marshal.FreeHGlobal(info);
                exited.Set();
            }
        }

        /// <summary>The program's code, read once it ended; its group leaves the groups a signal is passed on to then.</summary>
        private int Reap()
        {
            if (code is { } known)
            {
                return known;
            }

            lock (Live)
            {
                Live.Remove(pid);
            }

            int status, reaped;
            while ((reaped = Native.WaitPid(pid, out status, 0)) < 0 && Marshal.GetLastPInvokeError() == Native.Interrupted)
            {
                // a signal broke the wait: wait again
            }

            code = reaped != pid ? -1 : (status & 0x7f) == 0 ? (status >> 8) & 0xff : 128 + (status & 0x7f);
            return code.Value;
        }
    }

    /// <summary>
    /// The calls of <see cref="Group"/> and <see cref="Job"/>, with the numbers of Linux on x86-64 and on 64-bit Arm, which are alike for
    /// these, and the layout of Windows' <c>JOBOBJECT_EXTENDED_LIMIT_INFORMATION</c> on a 64-bit system.
    /// </summary>
    private static class Native
    {
        /// <summary>The bytes given to each of <c>posix_spawn_file_actions_t</c>, <c>posix_spawnattr_t</c> and <c>sigset_t</c>, more than glibc and musl take.</summary>
        public const int Opaque = 1024;

        /// <summary>The bytes of a <c>siginfo_t</c>.</summary>
        public const int InfoSize = 128;

        public const int CloseOnExec = 0x80000;
        public const short SpawnGroup = 0x02;
        public const short SpawnDefaults = 0x04;
        public const short SpawnMask = 0x08;
        public const int ById = 1;
        public const int ExitedOnly = 4;
        public const int NoWait = 0x01000000;
        public const int Interrupted = 4;
        public const int KillSignal = 9;

        public const int LimitsSize = 144;
        public const int LimitFlagsOffset = 16;
        public const int KillOnJobClose = 0x2000;
        public const int ExtendedLimits = 9;

        [DllImport("libc", EntryPoint = "pipe2", SetLastError = true)]
        public static extern int Pipe(int[] ends, int flags);

        [DllImport("libc", EntryPoint = "posix_spawn_file_actions_init")]
        public static extern int ActionsInit(IntPtr actions);

        [DllImport("libc", EntryPoint = "posix_spawn_file_actions_destroy")]
        public static extern int ActionsDestroy(IntPtr actions);

        [DllImport("libc", EntryPoint = "posix_spawn_file_actions_adddup2")]
        public static extern int AddDup2(IntPtr actions, int descriptor, int target);

        [DllImport("libc", EntryPoint = "posix_spawn_file_actions_addchdir_np")]
        public static extern int AddDirectory(IntPtr actions, [MarshalAs(UnmanagedType.LPUTF8Str)] string path);

        [DllImport("libc", EntryPoint = "posix_spawnattr_init")]
        public static extern int AttributesInit(IntPtr attributes);

        [DllImport("libc", EntryPoint = "posix_spawnattr_destroy")]
        public static extern int AttributesDestroy(IntPtr attributes);

        [DllImport("libc", EntryPoint = "posix_spawnattr_setflags")]
        public static extern int SetFlags(IntPtr attributes, short flags);

        [DllImport("libc", EntryPoint = "posix_spawnattr_setpgroup")]
        public static extern int SetGroup(IntPtr attributes, int group);

        [DllImport("libc", EntryPoint = "posix_spawnattr_setsigdefault")]
        public static extern int SetDefaults(IntPtr attributes, IntPtr signals);

        [DllImport("libc", EntryPoint = "posix_spawnattr_setsigmask")]
        public static extern int SetMask(IntPtr attributes, IntPtr signals);

        [DllImport("libc", EntryPoint = "sigfillset")]
        public static extern int FillSet(IntPtr signals);

        [DllImport("libc", EntryPoint = "sigemptyset")]
        public static extern int EmptySet(IntPtr signals);

        [DllImport("libc", EntryPoint = "posix_spawnp")]
        public static extern int Spawn(out int pid, [MarshalAs(UnmanagedType.LPUTF8Str)] string file, IntPtr actions, IntPtr attributes, IntPtr[] arguments, IntPtr[] environment);

        [DllImport("libc", EntryPoint = "kill", SetLastError = true)]
        public static extern int Kill(int pid, int signal);

        [DllImport("libc", EntryPoint = "waitid", SetLastError = true)]
        public static extern int WaitId(int type, int id, IntPtr info, int options);

        [DllImport("libc", EntryPoint = "waitpid", SetLastError = true)]
        public static extern int WaitPid(int pid, out int status, int options);

        [DllImport("libc", EntryPoint = "close", SetLastError = true)]
        public static extern int Close(int descriptor);

        [DllImport("kernel32", EntryPoint = "CreateJobObjectW", SetLastError = true)]
        public static extern JobHandle CreateJob(IntPtr attributes, IntPtr name);

        [DllImport("kernel32", EntryPoint = "SetInformationJobObject", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetJobLimits(JobHandle job, int kind, IntPtr information, int length);

        [DllImport("kernel32", EntryPoint = "AssignProcessToJobObject", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool AssignToJob(JobHandle job, SafeProcessHandle process);

        [DllImport("kernel32", EntryPoint = "TerminateJobObject", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool TerminateJob(JobHandle job, uint code);

        [DllImport("kernel32", EntryPoint = "CloseHandle", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool CloseHandle(IntPtr handle);
    }
}
