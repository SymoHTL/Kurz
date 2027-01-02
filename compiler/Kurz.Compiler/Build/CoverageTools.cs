using System.Globalization;
using System.Text.RegularExpressions;

namespace Kurz.Compiler.Build;

/// <summary> Y26: the two tools of LLVM that <c>kurz test --coverage</c> runs, <c>llvm-profdata</c>, which adds the counts of the tests up,
/// and <c>llvm-cov</c>, which reads them against the mapping in the program. Each is looked for beside the clang of the build, where LLVM's
/// installer and its packages put it, then on the path, with the name that holds the major before the plain one, and the first found has to be
/// of the major the compiler pins, as clang is (assumed), since the counts and the mapping are LLVM's own formats, which change
/// between two majors.
/// </summary>
public sealed partial record CoverageTools(string Profdata, string Cov)
{
    /// <summary>
    /// The tools for <paramref name="clang"/>, or null with everything that is missing written, the profile runtime that clang links into the
    /// program among it, so that a person installs once. <paramref name="path"/> is the variable of the system's search path, and
    /// <paramref name="ask"/> gives what a program writes to its standard output and to its standard error when it is run with these arguments.
    /// </summary>
    public static CoverageTools? Find(Clang clang, string? path, bool windows, Func<string, string[], string> ask, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(clang);
        ArgumentNullException.ThrowIfNull(ask);
        ArgumentNullException.ThrowIfNull(error);
        var missing = false;
        var profdata = Tool("llvm-profdata");
        var cov = Tool("llvm-cov");
        var runtime = RuntimeText().Matches(ask(clang.Path, [Clang.Instrumented[0], "-###", "-x", "ir", "-", "-o", "program"])).Select(m => m.Groups[1].Value.Replace(@"\\", @"\", StringComparison.Ordinal)).FirstOrDefault(Path.IsPathRooted);
        if (runtime is not null && !File.Exists(runtime))
        {
            Missing("the profile runtime of clang was not found", $"{clang.Path} links {runtime}, which does not exist");
        }

        if (missing)
        {
            var major = Clang.PinnedMajor.ToString(CultureInfo.InvariantCulture);
            error.Write(windows ? $"  help: install LLVM {major} with LLVM's installer, which holds its tools and the profile runtime\n"
                : $"  help: install LLVM {major}'s tools and profile runtime, on Debian and Ubuntu the packages llvm-{major} and libclang-rt-{major}-dev\n");
        }

        return missing ? null : new CoverageTools(profdata!, cov!);

        // each piece with its own error, so that a person installs once, and the one help after the last
        void Missing(string what, string note)
        {
            missing = true;
            error.Write($"error: coverage ({what})\n  note: {note}\n");
        }

        string? Tool(string name)
        {
            var beside = Path.GetDirectoryName(clang.Path) ?? string.Empty;
            var extension = windows ? ".exe" : string.Empty;
            string[] names = [$"{name}-{Clang.PinnedMajor.ToString(CultureInfo.InvariantCulture)}", name];
            var found = new[] { beside }.Concat((path ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
                .SelectMany(d => names.Select(n => Path.Combine(d, n + extension))).FirstOrDefault(File.Exists);
            if (found is null)
            {
                Missing($"{name} was not found", $"looked beside {clang.Path}, then for {names[0]} and {name} on the path");
                return null;
            }

            var version = VersionText().Match(ask(found, ["--version"])) is { Success: true } v ? v.Groups[1].Value : null;
            if (version?.Split('.')[0] != Clang.PinnedMajor.ToString(CultureInfo.InvariantCulture))
            {
                Missing($"{name}{(version is null ? string.Empty : " " + version)} is not LLVM {Clang.PinnedMajor.ToString(CultureInfo.InvariantCulture)}", $"found at {found}");
                return null;
            }

            return found;
        }
    }

    /// <summary>What a program writes when it is run, on both of its streams; nothing where it does not start.</summary>
    internal static string Ask(string file, string[] arguments)
    {
        try
        {
            var (_, output, error) = Processes.Capture(file, arguments, null, TimeSpan.FromSeconds(30), input: string.Empty);
            return output + error;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return string.Empty;
        }
    }

    [GeneratedRegex(@"LLVM version (\d+\.\d+\.\d+)")]
    private static partial Regex VersionText();

    /// <summary>The profile runtime in the command clang says it links with, a quoted path whose backslashes are doubled.</summary>
    [GeneratedRegex(@"""([^""]*clang_rt\.profile[^""]*)""")]
    private static partial Regex RuntimeText();
}
