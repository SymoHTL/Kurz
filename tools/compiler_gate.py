#!/usr/bin/env python3
"""Gate `compiler-tests`: builds the compiler under compiler/ and runs its unit tests, from inside
compiler/, where the dotnet host reads the SDK pin of compiler/global.json (the host reads the
working directory and its parents, not the directory of the solution it is given), with the
packages that the lock files pin (a restore in locked mode refuses a package the lock files do not
name), from the one package source compiler/NuGet.config names, and with the build servers off, so
that no MSBuild node or compiler server outlives the command and holds its output open past the
timeout. After the tests it runs the command it built, `kurz --version`, and prints what the
command wrote, one line: the compiler's version, the major release of LLVM the compiler pins and
the clang it found with that clang's release (design record, section 2, round 20, and the owner's
one line of 2026-10-23).

  compiler_gate.py               build, test and ask the command; exit 0 when every check passed
  compiler_gate.py --arm         the same for the tests ARM_FILTER names alone, held to ARM_FLOOR: the run of the
                                 workflow compiler-arm on the forge's Arm runner
  compiler_gate.py --self-test

Each call alone: any other, `--help` among them, is refused with the usage and exit 2 before
anything is built (tools/calls.py).

Red when: compiler/NuGet.config is missing, is not well-formed XML, does not open its package
sources with `<clear />` (the first child of `<packageSources>`, so that a clear inside a comment
or inside another element does not count) or maps no package pattern to a source under
`<packageSourceMapping>` (knowledge/one-package-source-per-restore.md); the dotnet command is
missing or the build fails (the output names the first errors); a test fails; a test was skipped (a
skipped test is work nobody checked that reads as green); fewer tests passed than FLOOR, or no
summary line was printed at all, so that a run that tested nothing cannot pass; the test command
exited non-zero although no test failed (a project that did not build beside one that did); the
test command ran out of time; `kurz --version` exited with another code than 0, which the command
does where it refused the clang it found or found none, did not start or ran out of time, or exited
with 0 and wrote no line that names a clang release in the command's form. The summary line is the one the test runner prints,
`Passed! - Failed: 0, Passed: N, Skipped: 0, Total: N`, one per test project, and the counts are
summed over them. On a red run the gate prints the block of every failed test, each cut to BLOCK_BOUND
characters, then the last 6000 characters of the output, into a log that takes every character
(knowledge/a-windows-log-takes-the-ansi-code-page.md): the last 6000 alone held the names of most failed
tests and not their messages, and on the job compiler-windows the log is the one copy of the output
(issue 803)."""
import io
import os
import re
import subprocess
import sys
import xml.etree.ElementTree as ET

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import kit  # noqa: E402
import calls  # noqa: E402

CWD = "compiler"  # the working directory of the command: the dotnet host reads global.json from here and its parents, never from beside the solution
SOLUTION = "Kurz.sln"  # relative to CWD
CONFIG = "compiler/NuGet.config"
FLOOR = 1000  # below the tests the suites hold, above what is left without either corpus theory (over 300 cases each): a run that lost a project or a corpus theory cannot pass
TIMEOUT = 4500  # seconds for restore, build and tests together: the gate's part of the Windows job took up to 3395 s in a run that passed, against 3600, on 2026-12-25 (runs 51704649041, 51719885269 and 51712494328: 3395, 3289 and 3193 s), after up to 1918 s, against 2700, on 2026-12-12 (pull requests 779, 776 and 777: 1918, 1639 and 1495 s, runs 48983192994, 48981435686 and 48987726799) and 2263 s in a run of 777 that failed (run 48974506816), while each change of issue 775 runs more tests on Windows and those changes stack in main, after up to 1916 s, with a budget of 2700, and 1800 met twice on 2026-12-02 (runs 46976241813; 46937105718 and 46966783186), after up to 1178 s and 1200 met three times on 2026-11-24 (runs 45473510913; 45465952795, 45471979520 and 45472163974), and up to 864 s and 900 met twice on 2026-11-17 (runs 43985873704 and 43999911148)
# the workflows whose job runs this gate, each with the seconds that job spends outside it: compiler-windows and compiler-arm run it
# alone, after the checkout, the cache of LLVM's archive and the SDK (about 100 s on 2026-11-17); gates runs it among every other
# gate, in its container, and spent about 1000 s outside it, 958 s of them in the replay of the red proofs (run 51719885127,
# 2026-12-25), after 681 s and 641 s (run 43999911205, 2026-11-17)
JOBS = {"compiler-windows.yml": 120, "compiler-arm.yml": 120, "gates.yml": 1200}
COMMAND = ["dotnet", "test", SOLUTION, "--nologo", "-c", "Release", "-p:RestoreLockedMode=true", "--disable-build-servers"]
# the tests of the actors' stacks and of `naked` on 64-bit Arm, which the workflow compiler-arm runs natively (design record,
# section 2; the owner, 2026-11-15, #519, comment 6892835500, Q8, "GitHub Arm runner job"): the actors, the check of the runtime
# for every target and architecture, the naked function and the switch of every pair, the actors' corpus cases and the gate of the
# compiler written in Kurz, SelfHostTests, with its floor for Arm (the owner, 2026-12-11, issue 763, Q1, "Floor per system"); the floor is
# the count of those tests but SelfHostTests, taken on x86-64 on 2026-11-19, which no test of them skips on Arm: the compiler-arm run 44440771989
# of pull request 592, on its commit 8222f973, printed "compiler tests: 347 passed, 0 failed, 0 skipped, 347 total, 0 errors", and the twelve cases
# of layer 2 that expect a run (U56 to U58) add 24 rows of RunTests, counted in the suite's log on x86-64 on 2026-11-20, and the nine
# cases of layer 3 (U60 to U65) add 18 rows of RunTests and the test of its log line one of ActorTests, and its case of a call
# that got in and runs 2 rows and its test one, counted so on 2026-11-21, which no run on Arm has read
ARM_FILTER = ("FullyQualifiedName~ActorTests|FullyQualifiedName~RuntimeTests|FullyQualifiedName~EmitterTests.On_an_arm"
              "|FullyQualifiedName~EmitterTests.The_switch|(FullyQualifiedName~RunTests&DisplayName~actors/)"
              "|FullyQualifiedName~SelfHostTests")
ARM_FLOOR = 537  # 169 of ActorTests, 32 of RuntimeTests, 2 of EmitterTests and 334 rows of the actors' cases of RunTests, each case run twice
ARM_COMMAND = COMMAND + ["--filter", ARM_FILTER]
# the command the test run built, run without a build of its own; the dotnet host reads global.json from CWD as for the tests
VERSION_COMMAND = ["dotnet", "run", "--project", "Kurz", "-c", "Release", "--no-build", "--", "--version"]
VERSION_TIMEOUT = 120  # seconds: the command starts and asks one clang for its version
CLANG_RELEASE = re.compile(r"^kurz \S+ \(LLVM \d+, clang \d+\.\d+\.\d+ at .+\)$", re.M)
SUMMARY = re.compile(r"^(Passed|Failed)!\s+-\s+Failed:\s+(\d+),\s+Passed:\s+(\d+),\s+Skipped:\s+(\d+),\s+Total:\s+(\d+)", re.M)
ERROR_LINE = re.compile(r"^.*(?:error [A-Z]+\d+|error MSB\d+|error NU\d+).*$", re.M)
# the line that opens a failed test's block in the output of `dotnet test`: two spaces, `Failed`, the test's name with its
# arguments and its time in brackets, `  Failed Kurz.Compiler.Tests.ListTests.A_name [493 ms]`
FAILED_TEST = re.compile(r"^  Failed .+ \[[^\]\n]+\]$", re.M)
# characters of one failed test's block: the largest block the logs of the Windows runs of issue 803 hold whole, a link error
# of 25 lines with its stack trace (run 49053336179), is about 2300; a block opens with its message, so a cut keeps the
# message and drops the deepest frames, and a test that writes a long message or much standard output fills no more of the
# log than this
BLOCK_BOUND = 4000


def config_errors(root):
    """What is wrong with the package-source config under root: missing, not well-formed XML, without
    the `<clear />` that opens `<packageSources>` and drops the machine's own sources, or without a
    package pattern mapped to a source. The file is read as XML, so that a clear inside a comment
    or inside another element, and a mapping with nothing in it, do not pass. An allowlist of paths
    cannot see a deleted file, so the gate reads it."""
    path = os.path.join(root, CONFIG)
    if not os.path.isfile(path):
        return [f"{CONFIG} is missing: a restore would read the machine's own package sources"]
    try:
        config = ET.fromstring(kit.read(path).encode("utf-8"))  # bytes: a text with an XML declaration is refused as a str
    except ET.ParseError as e:
        return [f"{CONFIG} is not well-formed XML: {e}"]
    errors = []
    sources = config.find("packageSources")
    first = None if sources is None else next(iter(sources), None)
    if first is None or first.tag != "clear":
        errors.append(f"{CONFIG} does not open its package sources with <clear />: the inherited sources would stay")
    mapping = config.find("packageSourceMapping")
    patterns = [] if mapping is None else mapping.findall("packageSource/package[@pattern]")
    if not patterns:
        errors.append(f"{CONFIG} maps no package to its source")
    return errors


def run_tests(cwd=None, timeout=TIMEOUT, run=subprocess.run, command=COMMAND):
    """(exit code, combined output) of the test command, run inside compiler/ unless cwd says
    otherwise. A command that cannot start or ran out of time is a refusal (kit.Unanswered is a
    kit.Refused): nothing was proven."""
    try:
        p = run(command, cwd=cwd or os.path.join(kit.ROOT, CWD), capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=timeout)
    except subprocess.TimeoutExpired:
        raise kit.Unanswered(f"dotnet test: no answer within {timeout} s") from None
    except OSError as e:
        raise kit.Refused(f"dotnet: {type(e).__name__}: {e}") from None
    return p.returncode, p.stdout + p.stderr


def run_version(cwd=None, timeout=VERSION_TIMEOUT, run=subprocess.run):
    """(exit code, standard output, standard error) of `kurz --version`, run inside compiler/ unless
    cwd says otherwise. A command that cannot start or ran out of time is a refusal."""
    try:
        p = run(VERSION_COMMAND, cwd=cwd or os.path.join(kit.ROOT, CWD), capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=timeout)
    except subprocess.TimeoutExpired:
        raise kit.Unanswered(f"kurz --version: no answer within {timeout} s") from None
    except OSError as e:
        raise kit.Refused(f"kurz --version: {type(e).__name__}: {e}") from None
    return p.returncode, p.stdout, p.stderr


def judge_version(code, output, error):
    """The errors of a `kurz --version` run: an exit code other than 0, with what the command wrote on
    standard error, or a 0 with no line that names the release of the clang it found, which would
    pass a command that asked no clang."""
    if code != 0:
        return [f"kurz --version exited {code}: " + " | ".join(line.strip() for line in error.splitlines() if line.strip())[:600]]
    if not CLANG_RELEASE.search(output):
        return ["kurz --version exited 0 and named no clang release: nothing was proven"]
    return []


def job_limit(text):
    """The seconds of the one `timeout-minutes` a workflow holds, or 0 where it holds none or more than one: a second job's
    limit or a step's could stand in for the limit of the job that runs this gate, so the budget case reads neither."""
    found = re.findall(r"^\s+timeout-minutes:\s*(\d+)\s*$", text, re.M)
    return int(found[0]) * 60 if len(found) == 1 else 0


def judge(code, output, floor=FLOOR):
    """(errors, counts) from the test command's exit code and output. counts = (failed, passed, skipped, total)."""
    summaries = SUMMARY.findall(output)
    failed = sum(int(s[1]) for s in summaries)
    passed = sum(int(s[2]) for s in summaries)
    skipped = sum(int(s[3]) for s in summaries)
    total = sum(int(s[4]) for s in summaries)
    errors = []
    if not summaries:
        first = ERROR_LINE.findall(output)[:5]
        errors.append("no test summary line: nothing was proven" + (" - " + " | ".join(line.strip()[:200] for line in first) if first else f" (exit {code})"))
        return errors, (failed, passed, skipped, total)
    if failed:
        errors.append(f"{failed} tests failed")
    if skipped:
        errors.append(f"{skipped} tests skipped: a skipped test is unchecked work")
    if passed < floor:
        errors.append(f"only {passed} tests passed, floor is {floor}")
    if code != 0 and not failed:
        errors.append(f"dotnet test exited {code} although no test failed")
    return errors, (failed, passed, skipped, total)


def failed_blocks(output, bound=BLOCK_BOUND):
    """The block of every failed test in the test command's output, in its order: the test's `  Failed <name> [<time>]`
    line through the line before the `Failed` line of the test after it or before a summary line, each cut to its first
    `bound` characters with a line that says how many it had past them."""
    marks = sorted([(m.start(), True) for m in FAILED_TEST.finditer(output)] + [(m.start(), False) for m in SUMMARY.finditer(output)]
                   + [(len(output), False)])
    blocks = []
    for (start, opens), (end, _) in zip(marks, marks[1:]):
        if opens:
            block = output[start:end].rstrip()
            blocks.append(block if len(block) <= bound else block[:bound] + f"\n  [the block goes on for {len(block) - bound} characters past its bound of {bound}]")
    return blocks


def readable_log():
    # a log redirected to a pipe or a file takes the ANSI code page on Windows, and xunit marks a difference with an arrow
    # that cp1252 lacks: the print of a red run's output ended the gate before it named the failing test; every stdout
    # the gate runs with is a TextIOWrapper, which has reconfigure, and a stream without it is a caller's own
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8", errors="backslashreplace")


def main(root=kit.ROOT, run=subprocess.run, arm=False):
    readable_log()
    errors = config_errors(root)
    if errors:
        for e in errors:
            print("ERROR:", e)
        print(f"compiler tests: 0 passed, {len(errors)} errors")
        return 1
    try:
        code, output = run_tests(run=run, command=ARM_COMMAND if arm else COMMAND)
    except kit.Refused as e:  # a run out of time (kit.Unanswered) as much as a command that cannot start
        print(f"ERROR: {e}")
        print("compiler tests: 0 passed, 1 errors")
        return 1
    errors, (failed, passed, skipped, total) = judge(code, output, ARM_FLOOR if arm else FLOOR)
    if errors:
        for block in failed_blocks(output):
            print(block)
        print(output[-6000:])
    try:
        version_code, version_output, version_error = run_version(run=run)
        print("kurz --version:")
        print((version_output + version_error).rstrip())
        errors += judge_version(version_code, version_output, version_error)
    except kit.Refused as e:
        errors.append(str(e))
    for e in errors:
        print("ERROR:", e)
    print(f"compiler tests: {passed} passed, {failed} failed, {skipped} skipped, {total} total, {len(errors)} errors")
    return 1 if errors else 0


GREEN = ("Passed!  - Failed:     0, Passed:  1263, Skipped:     0, Total:  1263, Duration: 2 s - Kurz.Compiler.Tests.dll (net10.0)\n")
RED = ("Failed!  - Failed:     5, Passed:    77, Skipped:     0, Total:    82, Duration: 107 ms - Kurz.Compiler.Tests.dll (net10.0)\n")
BUILD_ERROR = ("  Determining projects to restore...\n"
               "compiler/Kurz.Compiler/Syntax/Lexer.cs(710,46): error CS0019: Operator '+' cannot be applied [compiler/Kurz.Compiler/Kurz.Compiler.csproj]\n"
               "Build FAILED.\n")
CONFIG_TEXT = ("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<!-- one source -->\n<configuration>\n  <packageSources>\n    <clear />\n"
               "    <add key=\"one\" value=\"https://example.invalid/v3/index.json\" />\n"
               "  </packageSources>\n  <packageSourceMapping>\n    <packageSource key=\"one\">\n      <package pattern=\"*\" />\n    </packageSource>\n"
               "  </packageSourceMapping>\n</configuration>\n")


VERSION_OUTPUT = "kurz 0.1.0 (LLVM 23, clang 23.1.4 at /usr/bin/clang-23)\n"
NO_CLANG_LINE = "kurz 0.1.0 (LLVM 23)\n"
NO_CLANG = "error: no clang found\n  note: looked for clang-23 and clang on the path\n  help: install LLVM 23\n"


def self_test():
    cases = []

    def case(name, code, output, needle, floor=FLOOR):
        errors, _ = judge(code, output, floor)
        cases.append((name, any(needle in e for e in errors) if needle else not errors, errors))

    case("a green run with enough tests passes", 0, GREEN, None)
    case("a failed test is red", 1, RED, "5 tests failed")
    case("a skipped test is red", 0, GREEN.replace("Skipped:     0", "Skipped:     1"), "skipped")
    case("fewer passed tests than the floor is red", 0, GREEN.replace("Passed:  1263", "Passed:   999"), "floor is")
    cases.append(("the floor is at least 1000 tests", FLOOR >= 1000, FLOOR))
    limits = {}
    for name in JOBS:
        path = os.path.join(kit.ROOT, ".github", "workflows", name)  # a workflow that is gone has no limit: red, not a crash
        limits[name] = job_limit(open(path, encoding="utf-8").read()) if os.path.exists(path) else 0
    cases.append(("the budget of the tests and of the version, with what a job spends outside the gate, ends before the limit of every job that runs it",
                  len(limits) == 3 and all(TIMEOUT + VERSION_TIMEOUT + JOBS[name] <= limit for name, limit in limits.items()), (TIMEOUT, VERSION_TIMEOUT, JOBS, limits)))
    one = "jobs:\n  gates:\n    runs-on: ubuntu-24.04\n    timeout-minutes: 40\n"
    two = one + "  other:\n    runs-on: ubuntu-24.04\n    timeout-minutes: 90\n"
    cases.append(("a workflow's one limit is read in seconds", job_limit(one) == 2400, job_limit(one)))
    cases.append(("a workflow with a second limit, of another job or of a step, has no limit the budget case reads", job_limit(two) == 0, job_limit(two)))
    case("no summary line is red: nothing was proven", 0, "Build succeeded.\n", "nothing was proven")
    case("a build failure names its first error", 1, BUILD_ERROR, "CS0019")
    case("a non-zero exit with no failed test is red", 3, GREEN, "exited 3")
    case("two projects' summaries are summed", 0, GREEN.replace("Passed:  1263", "Passed:   520") * 2, None)  # each alone is below the floor
    errors, counts = judge(0, GREEN + GREEN.replace("Passed:  1263", "Passed:    10").replace("Total:  1263", "Total:    10"))
    cases.append(("the counts are summed over the summaries", counts == (0, 1273, 0, 1273), counts))
    cases.append(("the command restores in locked mode and names the solution", "-p:RestoreLockedMode=true" in COMMAND and SOLUTION in COMMAND, COMMAND))
    cases.append(("the command runs inside compiler/, where the SDK pin is read", CWD == "compiler" and "/" not in SOLUTION, (CWD, SOLUTION)))
    cases.append(("the command disables the build servers, so that the timeout can end it", "--disable-build-servers" in COMMAND, COMMAND))
    try:
        run_tests(cwd=os.path.join(kit.ROOT, "no-such-directory-for-the-self-test"))
        cases.append(("a command that cannot start is refused", False, "no exception"))
    except kit.Refused as e:
        cases.append(("a command that cannot start is refused", True, str(e)))

    def out_of_time(*args, **kwargs):
        raise subprocess.TimeoutExpired(COMMAND, kwargs.get("timeout"))

    try:
        run_tests(timeout=1, run=out_of_time)
        cases.append(("a run out of time is refused", False, "no exception"))
    except kit.Unanswered as e:
        cases.append(("a run out of time is refused", "within 1 s" in str(e), str(e)))
    errors = judge_version(0, VERSION_OUTPUT, "")
    cases.append(("a version run that names the clang it found passes", not errors, errors))
    errors = judge_version(1, NO_CLANG_LINE, NO_CLANG)
    cases.append(("a version run that exits 1 is red and names the command's error", any("exited 1" in e and "no clang found" in e for e in errors), errors))
    errors = judge_version(0, NO_CLANG_LINE, "")
    cases.append(("a version run that exits 0 and names no clang release is red", any("named no clang release" in e for e in errors), errors))
    errors = judge_version(0, "kurz 0.1.0\nLLVM version: 23\nclang: /usr/bin/clang-23\nclang version: 23.1.4\n", "")
    cases.append(("a release outside the one line of `kurz --version` is red", any("named no clang release" in e for e in errors), errors))
    cases.append(("the version run asks the built command for its version, with no build of its own",
                  VERSION_COMMAND[-2:] == ["--", "--version"] and "--no-build" in VERSION_COMMAND and "Release" in VERSION_COMMAND, VERSION_COMMAND))

    def version_out_of_time(*args, **kwargs):
        raise subprocess.TimeoutExpired(VERSION_COMMAND, kwargs.get("timeout"))

    try:
        run_version(timeout=1, run=version_out_of_time)
        cases.append(("a version run out of time is refused", False, "no exception"))
    except kit.Unanswered as e:
        cases.append(("a version run out of time is refused", "within 1 s" in str(e), str(e)))
    saved = sys.stdout
    sys.stdout = io.TextIOWrapper(io.BytesIO(), encoding="cp1252")  # a redirected stdout on Windows
    try:
        readable_log()
        print("Assert.Equal() Failure: Collections differ\n           ↓ (pos 0)")
        sys.stdout.flush()
        said = sys.stdout.buffer.getvalue().decode("utf-8")
    except UnicodeError as e:
        said = f"the print raised {e}"
    finally:
        sys.stdout = saved
    cases.append(("a red run's output that quotes a character outside the log's code page is printed", "↓ (pos 0)" in said, said))

    def failed_test(n, time):
        """A failed test's block as `dotnet test` prints it, its message naming the test's number."""
        return (f"  Failed Kurz.Compiler.Tests.RunTests.A_built_case_runs_as_its_header_says(relativePath: \"case-{n}.kz\") [{time}]\n"
                "  Error Message:\n   Assert.Equal() Failure: Collections differ\n                        ↓ (pos 0)\n"
                f"Expected: List<string> [\"case {n} ran\"]\nActual:   string[]     [\"timed out\"]\n                        ↑ (pos 0)\n"
                "  Stack Trace:\n" + "     at Kurz.Compiler.Tests.RunTests.RunCase(String relativePath) in RunTests.cs:line 632\n" * 16)

    deep = failed_test(0, "1 s") + "   at a frame of a deep stack\n" * 100
    blocks = failed_blocks(deep + failed_test(1, "< 1 ms") + "\n" + RED
                           + "[xUnit.net 00:00:01.00]     Kurz.Compiler.Tests.RunTests.A_built_case_runs_as_its_header_says(relativePath: \"case-1.kz\") [FAIL]\n")
    cases.append(("a failed test's block runs to the Failed line of the test after it or to the summary, and one longer than its bound "
                  "is cut to it with a line that says how much it had past it",
                  len(deep) > BLOCK_BOUND + 100 and len(blocks) == 2 and blocks[0].startswith(deep[:BLOCK_BOUND])
                  and f"{len(deep.rstrip()) - BLOCK_BOUND} characters past" in blocks[0][BLOCK_BOUND:] and len(blocks[0]) < BLOCK_BOUND + 100
                  and blocks[1] == failed_test(1, "< 1 ms").rstrip(), [len(b) for b in blocks]))
    with kit.scratch("compiler-gate-") as root:
        cases.append(("a missing package config is red", any("missing" in e for e in config_errors(root)), config_errors(root)))
        os.makedirs(os.path.join(root, "compiler"))
        path = os.path.join(root, CONFIG)

        def config(text):
            with open(path, "w", encoding="utf-8") as f:
                f.write(text)
            return config_errors(root)

        errors = config(CONFIG_TEXT)
        cases.append(("a config that clears the sources and maps the packages passes", not errors, errors))
        errors = config(CONFIG_TEXT.replace("    <clear />\n", ""))
        cases.append(("a config without clear is red", any("clear" in e for e in errors), errors))
        errors = config(CONFIG_TEXT.replace("    <clear />\n", "").replace("</configuration>", "  <disabledPackageSources>\n    <clear />\n  </disabledPackageSources>\n</configuration>"))
        cases.append(("a clear outside packageSources is red", any("clear" in e for e in errors), errors))
        errors = config(CONFIG_TEXT.replace("<clear />", "<!-- <clear /> -->"))
        cases.append(("a clear inside a comment is red", any("clear" in e for e in errors), errors))
        errors = config(CONFIG_TEXT.replace("packageSourceMapping", "nothing"))
        cases.append(("a config without a source mapping is red", any("maps no package" in e for e in errors), errors))
        errors = config(re.sub(r"<packageSourceMapping>.*</packageSourceMapping>", "<packageSourceMapping></packageSourceMapping>", CONFIG_TEXT, flags=re.S))
        cases.append(("an empty source mapping is red", any("maps no package" in e for e in errors), errors))
        errors = config("<configuration>\n")
        cases.append(("a config that is not XML is red", any("well-formed" in e for e in errors), errors))
        config(CONFIG_TEXT)

        def red_run(command, **kwargs):
            if command is COMMAND:
                return subprocess.CompletedProcess(command, 1, "Assert.Equal() Failure: Collections differ\n           ↓ (pos 0)\n" + RED, "")
            return subprocess.CompletedProcess(command, 0, VERSION_OUTPUT, "")

        saved = sys.stdout
        sys.stdout = io.TextIOWrapper(io.BytesIO(), encoding="cp1252")  # the job's stdout on Windows: a pipe, in the ANSI code page
        try:
            code = main(root=root, run=red_run)
            sys.stdout.flush()
            said = sys.stdout.buffer.getvalue().decode("utf-8")
        except UnicodeError as e:
            code, said = None, f"the print raised {e}"
        finally:
            sys.stdout = saved
        cases.append(("the gate's own run prints a red run's output into a cp1252 log, and names its failing tests after it",
                      code == 1 and "↓ (pos 0)" in said and "ERROR: 5 tests failed" in said
                      and said.index("↓ (pos 0)") < said.index("ERROR: 5 tests failed"), said[-300:]))
        many = "".join(failed_test(n, time) for n, time in enumerate(["1 s", "639 ms", "< 1 ms", "1 m 3 s", "8 s"])) + "\n" + RED

        def many_failed(command, **kwargs):
            if command is COMMAND:
                return subprocess.CompletedProcess(command, 1, many, "")
            return subprocess.CompletedProcess(command, 0, VERSION_OUTPUT, "")

        saved = sys.stdout
        sys.stdout = io.TextIOWrapper(io.BytesIO(), encoding="cp1252")  # the job's stdout on Windows
        try:
            code = main(root=root, run=many_failed)
            sys.stdout.flush()
            said = sys.stdout.buffer.getvalue().decode("utf-8")
        except UnicodeError as e:
            code, said = None, f"the print raised {e}"
        finally:
            sys.stdout = saved
        cases.append(("a red run whose failed tests' blocks outgrow the last 6000 characters of its output prints the message of every "
                      "failed test, the first one's among them, before it names its errors",
                      code == 1 and '"case 0 ran"' not in many[-6000:] and all(f'"case {n} ran"' in said for n in range(5))
                      and "ERROR: 5 tests failed" in said and said.index('"case 0 ran"') < said.index("ERROR: 5 tests failed"), said[:300]))
    good = [[], ["--arm"], ["--self-test"]]
    odd = [["--help"], ["-h"], ["--slef-test"], ["compiler"], ["--self-test", "--self-test"], ["--self-test", "-v"], ["--arm", "--self-test"], ["--Arm"]]
    cases.append(("call: no argument, --arm and --self-test are its calls, each alone; --help, -h, a mistyped option, a positional "
                  "argument and a second argument are not, so none of them builds the compiler",
                  [calls.understood(a, CALLS) for a in good] == list(CALLS) and not any(calls.understood(a, CALLS) for a in odd),
                  ([calls.understood(a, CALLS) for a in good], [a for a in odd if calls.understood(a, CALLS)])))
    cases.append(("the Arm run is the gate's command with the actors' filter alone",
                  ARM_COMMAND == COMMAND + ["--filter", ARM_FILTER] and "ActorTests" in ARM_FILTER and "RunTests&DisplayName~actors/" in ARM_FILTER,
                  ARM_COMMAND))
    cases.append(("the Arm run holds SelfHostTests, the gate of stage 1, as an alternative of its filter",
                  "FullyQualifiedName~SelfHostTests" in ARM_FILTER.split("|"), ARM_FILTER))
    cases.append(("the Arm floor is at least 537 tests", ARM_FLOOR >= 537, ARM_FLOOR))
    with kit.scratch("compiler-gate-arm-") as root:
        os.makedirs(os.path.join(root, "compiler"))
        with open(os.path.join(root, CONFIG), "w", encoding="utf-8") as f:
            f.write(CONFIG_TEXT)
        asked = []

        def arm_run(command, **kwargs):
            asked.append(command)
            if command is ARM_COMMAND:
                below = f"{ARM_FLOOR - 1:5d}"
                return subprocess.CompletedProcess(command, 0, GREEN.replace(" 1263", below), "")
            return subprocess.CompletedProcess(command, 0, VERSION_OUTPUT, "")

        saved = sys.stdout
        sys.stdout = io.StringIO()
        try:
            code = main(root=root, run=arm_run, arm=True)
            said = sys.stdout.getvalue()
        finally:
            sys.stdout = saved
        cases.append(("the Arm run asks the Arm command and holds it to the Arm floor, not the gate's",
                      code == 1 and asked[:1] == [ARM_COMMAND] and f"floor is {ARM_FLOOR}" in said, (code, said[-300:])))
    return kit.report(cases)


# the calls this tool takes, each alone; any other is refused before anything runs (tools/calls.py)
CALLS = {"the gate": (), "the stacks on Arm": ("--arm",), "self-test": ("--self-test",)}


if __name__ == "__main__":
    if calls.refused(sys.argv[1:], CALLS, "tools/compiler_gate.py"):
        sys.exit(calls.REFUSED)
    if "--self-test" in sys.argv:
        sys.exit(self_test())
    sys.exit(main(arm="--arm" in sys.argv))
