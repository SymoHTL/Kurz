#!/usr/bin/env python3
"""Gate `compiler-speed`: the compiler written in Kurz of a change takes at most LIMIT times as long as that of
`main` to check the same source on the same machine.

  speed_gate.py              build both compilers, let them check one source in turns; exit 0 where the change's is within the limit
  speed_gate.py --equal      the same with main's compiler on both sides, and no verdict: how far two equal compilers lie apart
                             on this machine, which LIMIT rests on
  speed_gate.py --self-test

Each call alone: any other, `--help` among them, is refused with the usage and exit 2 before anything is built
(tools/calls.py).

`main` is the first parent of the commit CI checks out: the merge commit of a pull request has the head of main there, and
a commit on main the one before it, so the job fetches two commits. Elsewhere it is the commit the branch left origin/main at. Its
tree is unpacked beside the checkout, the C# compiler of each tree builds the `compiler/kz` of the same tree as `kurz build
compiler/kz` does, and the two check one source in turns, main's first in every second pair, so that a machine that gets
slower is slower for both. The source is main's `compiler/kz` with its library and its runtime. A change to the language can
leave it a program the change's compiler refuses; the change's source is taken then, and where main's compiler refuses that one, each
checks its own, which the gate says.

Held is the time of the processor, user and system together, where the system tells a child's, and the clock's elsewhere: the
middle one of ROUNDS runs of each. What it finds is a compiler that one change makes slower by more than the limit, whatever the cause. What
it does not find is a small loss of each of many changes, and a compiler that waits where it does not work.

Red when: a compiler does not build; there is no source that both take, and one of them refuses its own; main cannot be found or unpacked; a check runs out of
time; the change's compiler takes more than LIMIT times as long as main's. Not seen here: a compiler of the change that takes main's source and
refuses its own, which the suite finds, since it builds that compiler by itself. A change that has to be slower needs the owner's approval: a
merge over a red check, for that one pull request (CLAUDE.md, "Merging over a red or missing check")."""
import contextlib
import io
import os
import statistics
import subprocess
import sys
import tarfile
import threading
import time
from concurrent.futures import ThreadPoolExecutor

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import kit  # noqa: E402
import calls  # noqa: E402

# Two equal compilers were 0.996 to 1.012 times as fast as each other on eight hosted runners, and none of the last ten merges of main took more than 1.05
# times as long as the one before it (2027-01-01, runs 53130925388 and 53132096447, issue K1427).
LIMIT = 1.10
ROUNDS = 3  # checks of each compiler
BUILD_TIMEOUT = 900  # seconds for one step of a build
CHECK_TIMEOUT = 300  # seconds for one check
SOURCE = "compiler/kz"
# The first program of dotnet in a home makes its files there under a mutex, whose directory two programs at once can take from each other: one of them ends
# with `mkdirat ... ENOENT` (run 53134387354). Any one that ran before leaves the two builds nothing to make.
FIRST_USE = ["dotnet", "nuget", "locals", "temp", "--list"]
BUILD = ["dotnet", "build", "Kurz/Kurz.csproj", "--nologo", "-v", "quiet", "-c", "Release", "-p:RestoreLockedMode=true", "--disable-build-servers"]
KURZ = "compiler/Kurz/bin/Release/net10.0/kurz.dll"


class Side:
    """One compiler: its name in what the gate prints, its tree, and the program and the runtime's text built from that tree."""

    def __init__(self, name, tree, place):
        self.name, self.tree = name, tree
        self.program, self.runtime = os.path.join(place, name), os.path.join(place, name + ".ll")


def main_commit(run=kit.run, env=os.environ):
    """The commit whose compiler stands for main."""
    if env.get("GITHUB_ACTIONS") != "true":
        head, left = run(["git", "rev-parse", "HEAD"]).strip(), run(["git", "merge-base", "HEAD", "origin/main"]).strip()
        if left != head:
            return left
    commits = run(["git", "rev-list", "--parents", "-n", "1", "HEAD"]).split()
    if len(commits) < 2:
        raise kit.Refused("the commit checked out has no parent here: the job fetches two commits (fetch-depth: 2)")
    return commits[1]


def unpack(commit, to, clone=kit.ROOT):
    with tarfile.open(fileobj=io.BytesIO(kit.run(["git", "archive", "--format=tar", commit], cwd=clone, binary=True))) as tar:
        tar.extractall(to, filter="data")


def first_use():
    kit.run(FIRST_USE)


def build(side, run=kit.run):
    """Builds the C# compiler of a tree and, with it, the runtime's text and the compiler written in Kurz."""
    run(BUILD, cwd=os.path.join(side.tree, "compiler"), timeout=BUILD_TIMEOUT)
    kurz = ["dotnet", os.path.join(side.tree, KURZ)]
    run([*kurz, "runtime-ir", "-o", side.runtime], cwd=side.tree, timeout=BUILD_TIMEOUT)
    run([*kurz, "build", SOURCE, "-o", side.program], cwd=side.tree, timeout=BUILD_TIMEOUT)


def check(side, source, timeout=CHECK_TIMEOUT):
    """(exit code, the seconds that count, seconds of the clock, what it wrote) of one check of `source`'s compiler by the compiler of `side`."""
    command = [side.program, "check", "--std", "std/std.kz", "--runtime", source.runtime, SOURCE]
    before, began = os.times(), time.perf_counter()
    try:
        p = subprocess.run(command, cwd=source.tree, capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=timeout)
    except subprocess.TimeoutExpired:
        raise kit.Unanswered(f"{side.name}'s compiler: no answer within {timeout} s") from None
    except OSError as e:
        raise kit.Refused(f"{side.name}'s compiler: {type(e).__name__}: {e}") from None
    wall, after = time.perf_counter() - began, os.times()
    spent = after.children_user + after.children_system - before.children_user - before.children_system
    return p.returncode, wall if os.name == "nt" else spent, wall, (p.stdout + p.stderr).strip()[:400]


def sources(main, change, ask):
    """(the side whose source main's compiler checks, the side whose source the change's checks, the time of each check): one source for both
    where both take one, main's before the change's, and else each its own. Raises Refused where a compiler takes no source of the three."""
    said = []
    for of_main, of_change in ((main, main), (change, change), (main, change)):
        checks = [(side, source, *ask(side, source)) for side, source in ((main, of_main), (change, of_change))]
        wrong = [f"{side.name}'s compiler refuses {source.name}'s source: {text}" for side, source, code, _, _, text in checks if code != 0]
        if not wrong:
            return of_main, of_change, [(spent, wall) for _, _, _, spent, wall, _ in checks]
        said = wrong
        print("\n".join(said), flush=True)
    raise kit.Refused("; ".join(said))


def turns(main, change, ask, rounds=ROUNDS):
    """(the side whose source each checked, main's times, the change's times), the times each a list of (seconds of the processor, seconds of the clock):
    the checks that chose the source are the first turn, and the compiler that checked last in a turn checks first in the next."""
    of_main, of_change, (first, second) = sources(main, change, ask)
    times = {main: [first], change: [second]}
    for n in range(1, rounds):
        pair = [(main, of_main), (change, of_change)]
        for side, source in pair if n % 2 == 0 else reversed(pair):
            code, spent, wall, text = ask(side, source)
            if code != 0:
                raise kit.Refused(f"{side.name}'s compiler ended with {code} on a source it took before: {text}")
            times[side].append((spent, wall))
    return (of_main, of_change), times[main], times[change]


def middle(times):
    return statistics.median(spent for spent, _ in times)


def shown(name, times):
    return f"{name:<11} middle {middle(times):.2f} s of " + " ".join(f"{spent:.2f}" for spent, _ in times) \
        + "; by the clock " + " ".join(f"{wall:.2f}" for _, wall in times)


def gate(equal=False, find=main_commit, take=unpack, alone=first_use, make=build, ask=check, limit=LIMIT):
    """Builds, measures and prints; the exit code."""
    began = time.perf_counter()
    try:
        with kit.scratch("compiler-speed-") as place:
            tree = os.path.join(place, "tree")
            commit = find()
            take(commit, tree)
            main = Side("main", tree, place)
            change = Side("the change", kit.ROOT, place)
            sides = (main,) if equal else (main, change)
            alone()
            with ThreadPoolExecutor(len(sides)) as both:
                list(both.map(make, sides))
            if equal:
                change = Side("main again", tree, place)
                change.program, change.runtime = main.program, main.runtime
            built = time.perf_counter() - began
            (of_main, of_change), first, second = turns(main, change, ask)
            whose = f"{of_main.name}'s source" if of_main is of_change else "each its own source, since neither takes the other's"
    except kit.Refused as e:
        print(f"ERROR: nothing was compared: {e}")
        return 1
    ratio = middle(second) / middle(first)
    print(f"compiler speed: main is {commit[:9]}; both check {whose}; built in {built:.0f} s, measured in {time.perf_counter() - began - built:.0f} s")
    print(shown(main.name, first))
    print(shown(change.name, second))
    if equal:
        print(f"two equal compilers: {ratio:.3f} times")
        return 0
    print(f"the change's compiler takes {ratio:.3f} times as long as main's, the limit is {limit:.2f}")
    if ratio > limit:
        print(f"ERROR: the compiler written in Kurz of this change is slower than main's by more than the limit ({ratio:.3f} > {limit:.2f})")
        return 1
    return 0


def self_test():
    cases = []

    def git(answers):
        """kit.run with git's answers by the word after `git`, and the commands it was asked."""
        asked = []

        def run(command, **kwargs):
            asked.append(" ".join(command[1:]))
            return answers[command[1]]
        return run, asked

    def refusal(act):
        try:
            return f"no refusal: {act()}"
        except kit.Refused as e:
            return str(e)

    ci = {"GITHUB_ACTIONS": "true"}
    run, asked = git({"rev-list": "merged main0 head0\n"})
    found = main_commit(run, ci)
    cases.append(("main: in CI it is the first parent of the commit checked out, the merge of main and the change", found == "main0" and len(asked) == 1, (found, asked)))
    said = refusal(lambda: main_commit(git({"rev-list": "merged\n"})[0], ci))
    cases.append(("main: a checkout of one commit alone, whose parent is not there, is refused", "fetches two commits" in said, said))
    found = [main_commit(git({"rev-parse": "head0\n", "merge-base": left + "\n", "rev-list": "head0 before0\n"})[0], {}) for left in ("left0", "head0")]
    cases.append(("main: elsewhere it is the commit the branch left origin/main at, and on main the one before it", found == ["left0", "before0"], found))

    with kit.scratch("speed-gate-tree-") as place:
        there, to = os.path.join(place, "repository"), os.path.join(place, "to")
        os.makedirs(os.path.join(there, "compiler", "kz"))
        with open(os.path.join(there, "compiler", "kz", "a.kz"), "w", encoding="utf-8") as f:
            f.write("old\n")
        who = ["-c", "user.name=t", "-c", "user.email=t@example.com"]
        for command in (["init", "-q"], ["add", "-A"], [*who, "commit", "-q", "-m", "a"]):
            kit.run(["git", *command], cwd=there)
        with open(os.path.join(there, "compiler", "kz", "a.kz"), "w", encoding="utf-8") as f:
            f.write("new\n")
        unpack("HEAD", to, there)
        text = kit.read(os.path.join(to, "compiler", "kz", "a.kz"))
        cases.append(("unpack: the tree holds the files of the commit, not those of the checkout", text == "old\n", text))

        # a compiler of the self-test is Python itself, which reads its first argument, `check`, as the script of the tree it runs in
        side, source = Side("the change", to, place), Side("main", there, place)
        side.program = sys.executable
        with open(os.path.join(to, "check"), "w", encoding="utf-8") as f:
            f.write("print('the tree of the compiler, and not of the source')\n")

        def ran(script, **limit):
            with open(os.path.join(there, "check"), "w", encoding="utf-8") as f:
                f.write(script)
            return check(side, source, **limit)
        code, spent, wall, text = ran("import sys, time\ntime.sleep(2)\nprint(' '.join(sys.argv))\nsys.exit(3)\n")
        cases.append(("check: a compiler checks the source of another tree in that tree, with the library and the runtime's text of that tree, and its exit code and its words come back",
                      (code, text) == (3, f"check --std std/std.kz --runtime {source.runtime} {SOURCE}"), (code, text)))
        cases.append(("check: its time is that of the processor where the system tells it, so that a wait of two seconds is none of it, and the clock's beside it",
                      wall >= 2 and (spent < 1.5 or os.name == "nt"), (spent, wall)))
        _, spent, wall, _ = ran("import time\nwhile time.process_time() < 1:\n    pass\n")
        cases.append(("check: the work of a compiler on the processor is its time", spent >= 0.9, (spent, wall)))
        said = refusal(lambda: ran("import time\ntime.sleep(60)\n", timeout=1))
        cases.append(("check: a compiler that does not end is refused", "no answer within 1 s" in said, said))

    main, change = Side("main", "a", "p"), Side("the change", "b", "p")
    steps = []
    build(change, lambda command, cwd, timeout: steps.append((cwd, *command[1:3], *[word for word in command if word in (change.program, change.runtime)])))
    cases.append(("build: the C# compiler, the runtime's text and the compiler written in Kurz are built in the tree of the side, by the C# compiler of that tree",
                  steps == [(os.path.join("b", "compiler"), "build", "Kurz/Kurz.csproj"), ("b", os.path.join("b", KURZ), "runtime-ir", change.runtime), ("b", os.path.join("b", KURZ), "build", change.program)], steps))

    def refusing(*pairs):
        return lambda side, source: (1, 0.0, 0.0, "no") if (side.name, source.name) in pairs else (0, 1.0, 1.0, "")

    def chosen(*pairs):
        with contextlib.redirect_stdout(io.StringIO()):
            return tuple(side.name for side in sources(main, change, refusing(*pairs))[:2])
    taken = [chosen(), chosen(("the change", "main")), chosen(("the change", "main"), ("main", "the change"))]
    cases.append(("sources: both check main's source; the change's where the change's compiler refuses main's; each its own where neither takes the other's",
                  taken == [("main", "main"), ("the change", "the change"), ("main", "the change")], taken))
    said = refusal(lambda: chosen(("the change", "main"), ("the change", "the change")))
    cases.append(("sources: a compiler that refuses its own source too is an error", "the change's compiler refuses the change's source: no" in said, said))

    order = []

    def noting(side, source):
        order.append(side.name)
        return 0, 1.0, 1.0, ""
    _, first, second = turns(main, change, noting, rounds=3)
    cases.append(("turns: the two check in turns, main's compiler first in every second pair, and the checks that chose the source are the first",
                  order == ["main", "the change", "the change", "main", "main", "the change"] and (len(first), len(second)) == (3, 3), order))
    left = [(0, 1.0, 1.0, "")] * 2 + [(1, 0.0, 0.0, "no")] * 2
    said = refusal(lambda: turns(main, change, lambda side, source: left.pop(0), rounds=2))
    cases.append(("turns: a check that fails is no time", "the change's compiler ended with 1" in said, said))

    def whole(times, equal=False, **steps):
        """(exit code, the output, what ran before the builds and the sides built, where each came from) of the gate over the times each compiler takes."""
        left, built, came = {name: list(given) for name, given in times.items()}, [], {}
        both = threading.Barrier(1 if equal else 2)

        def make(side):
            try:
                both.wait(5)  # the builds run at once, or the first of them waits for the other in vain
            except threading.BrokenBarrierError:
                built.append("no other build beside " + side.name)
            built.append(side.name)
            came[side.name] = side.tree

        def ask(side, source):
            spent = left[side.name].pop(0)
            return 0, spent, spent + 100, ""
        with contextlib.redirect_stdout(io.StringIO()) as out:
            code = gate(equal, **{"find": lambda: "0123456789ab", "take": lambda commit, to: came.update({commit: to}), "alone": lambda: built.append("dotnet"),
                                    "make": make, "ask": ask, **steps})
        return code, out.getvalue(), built[:1] + sorted(built[1:]), came
    even = [1.0] * ROUNDS
    at = whole({"main": even, "the change": [LIMIT] * ROUNDS})
    cases.append(("gate: a compiler that takes as much as the limit passes, both are built, and the commit of main is named",
                  at[0] == 0 and at[2][-2:] == ["main", "the change"] and "main is 012345678;" in at[1] and f"takes {LIMIT:.3f} times" in at[1], at))
    cases.append(("gate: main is built from the commit found, unpacked, and the change from the tree of this tool",
                  at[3]["main"] == at[3]["0123456789ab"] != kit.ROOT and at[3]["the change"] == kit.ROOT, at[3]))
    cases.append(("gate: one program of dotnet runs alone before the two builds, which run at once", at[2] == ["dotnet", "main", "the change"], at))
    over = whole({"main": even, "the change": [LIMIT + 0.002] * ROUNDS})
    cases.append(("gate: one that takes more is red, and the line says both numbers", over[0] == 1 and f"({LIMIT + 0.002:.3f} > {LIMIT:.2f})" in over[1], over))
    spread = whole({"main": even, "the change": [50.0] * (ROUNDS // 2) + [1.0] * (ROUNDS - ROUNDS // 2)})
    cases.append(("gate: the middle time counts, so that fewer than half of the checks on a machine that was busy turn nothing red", spread[0] == 0, spread))

    def broken(side):
        raise kit.Refused("`dotnet build` exited 1: no")
    lost = whole({}, make=broken)
    cases.append(("gate: a compiler that does not build is red, and no time is told", lost[0] == 1 and lost[1] == "ERROR: nothing was compared: `dotnet build` exited 1: no\n", lost))
    same = whole({"main": even, "main again": [2.0] * ROUNDS}, equal=True)
    cases.append(("equal: main's compiler alone is built and stands on both sides, and the number is told and holds nothing",
                  same[0] == 0 and same[2] == ["dotnet", "main"] and "two equal compilers: 2.000 times" in same[1], same))

    good = [[], ["--equal"], ["--self-test"]]
    odd = [["--help"], ["-h"], ["--eqaul"], ["main"], ["--equal", "--equal"], ["--equal", "--self-test"]]
    cases.append(("call: no argument, --equal and --self-test are its calls, each alone; --help, -h, a mistyped option and a positional argument build nothing",
                  [calls.understood(a, CALLS) for a in good] == list(CALLS) and not any(calls.understood(a, CALLS) for a in odd),
                  ([calls.understood(a, CALLS) for a in good], [a for a in odd if calls.understood(a, CALLS)])))
    return kit.report(cases)


# the calls this tool takes, each alone; any other is refused before anything runs (tools/calls.py)
CALLS = {"the gate": (), "two equal compilers": ("--equal",), "self-test": ("--self-test",)}


if __name__ == "__main__":
    if calls.refused(sys.argv[1:], CALLS, "tools/speed_gate.py"):
        sys.exit(calls.REFUSED)
    if "--self-test" in sys.argv:
        sys.exit(self_test())
    sys.exit(gate(equal="--equal" in sys.argv))
