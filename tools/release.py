#!/usr/bin/env python3
"""A release of Kurz: the compiler written in Kurz, built for each system from one commit of main, tried and
published as a release of this repository (design record, section 2, "Releases"; issue 70). It is what
.github/workflows/release.yml runs, one call a job:

  release.py --ready           refuse a release that may not go out, before a build starts
  release.py --build SYSTEM    build `kurz` for SYSTEM on a machine of that system, try it and pack it into release/
  release.py --publish         publish the archives in release/ and read the release back
  release.py --self-test

Each call alone: any other, `--help` among them, is refused with the usage and exit 2 before anything is read
(tools/calls.py). Exit 0: done, and the last line says what. Exit 1: refused or failed, each reason on a line
of its own; nothing is published then, but where something failed once --publish had asked the forge for the release: the
last line says that the release is out and differs, or that it may be out.

--ready   The version comes from the source, which names it twice: `CompilerVersion` in compiler/kz/run.kz and
          `<Version>` in compiler/Directory.Build.props, which have to agree. On a manual start EVENT is
          `workflow_dispatch`, and then VERSION, typed by who starts it, has to be that version; REF is main;
          no tag `v<version>` exists, since a release that is out stays as it is; and each check of CHECKS has
          ended green on SHA, the newest run of each counting. Where EVENT is `pull_request` the version alone is
          read, since nothing is published from one; any other EVENT, a missing one too, is refused.
--build   1. `compiler/Kurz`, the compiler in C#, is built and builds `compiler/kz`: the first compiler.
          2. The first compiler builds `compiler/kz` with `--release`: the file that goes out.
          3. Both write the LLVM IR of `compiler/kz`, and the two texts have to be the same: what goes out
             compiles its own source as the compiler that the gates tested does.
          4. The file is packed beside LICENSE, and the archive is unpacked in an empty directory: from there
             `kurz --version` has to name the version, `kurz run` has to run a small program, and `kurz corpus`
             has to pass every case of this repository's corpus/ that is for the system and the build.
          5. On Linux, the newest version of glibc that the file asks for is at most GLIBC.
--publish release/ has to hold exactly the archive of each system, and the tag must still be free. SHA256SUMS is written in a scratch folder and goes up with them, the tag
          `v<version>` is made at SHA with the release, marked as a pre-release under 1.0.0, and the release is
          read back: each file has to stand there with the hash it has here."""
import hashlib
import io
import os
import re
import subprocess
import sys
import tarfile
import zipfile

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import kit  # noqa: E402
import calls  # noqa: E402

SYSTEMS = {"linux-x86-64": "tar.gz", "linux-arm64": "tar.gz", "windows-x86-64": "zip"}  # by the names of `kurz build --target`
CHECKS = ("gates", "compiler-windows", "compiler-arm")
VERSIONS = (("compiler/kz/run.kz", re.compile(r'(?m)^string CompilerVersion\(\) => "([^"]*)"$')),
            ("compiler/Directory.Build.props", re.compile(r"<Version>([^<]*)</Version>")))
LLVM = ("compiler/kz/runtime-text.kz", re.compile(r'(?m)^string PinnedClang\(\) => "(\d+)"$'))  # the major release whose clang `kurz` calls
GLIBC = (2, 34)  # of 2021, which the start of a program and its threads ask for (issue K1458; section 2 of the design record)
SUMS = "SHA256SUMS"
PROGRAM = 'names = ["Ada", "Grace"]\nfor name in names {\n    print("Hello, {name}")\n}\n'
SAYS = "Hello, Ada\nHello, Grace\n"
COUNTS = re.compile(r"(?m)^(\d+) tests: (\d+) passed, (\d+) failed, (\d+) not run$")
STEP = 3000  # seconds for one command; the jobs of release.yml have limits of their own


def versions(read):
    """(the version the source names, the errors): each file of VERSIONS names it once, and all name one."""
    found, errors = {}, []
    for path, pattern in VERSIONS:
        names = pattern.findall(read(path))
        if len(names) != 1:
            errors.append(f"{path} names the compiler's version {len(names)} times, expected once")
        else:
            found[path] = names[0]
    if len(set(found.values())) > 1:
        errors.append("the source names two versions: " + ", ".join(f"{v} in {p}" for p, v in found.items()))
    version = next(iter(found.values()), "")
    if not errors and not re.fullmatch(r"(?:0|[1-9]\d*)(?:\.(?:0|[1-9]\d*)){2}", version):
        errors.append(f"the version {version!r} is not three numbers, as 0.1.0 is")
    return version, errors


def newest(check, runs):
    """What the newest run of a check ended with: its conclusion, `running` while it is at work, `absent` where there is none."""
    runs = [r for r in runs if r["name"] == check]
    if not runs:
        return "absent"
    run = max(runs, key=lambda r: r["id"])
    return run["conclusion"] if run["status"] == "completed" else "running"


def refusals(version, asked, ref, tags, runs):
    """Every reason a release started by hand may not go out."""
    errors = []
    if asked != version:
        errors.append(f"{asked!r} was asked for, and the source of this commit is {version}: start it with that version, or raise the source's in a pull request")
    if ref != "refs/heads/main":
        errors.append(f"a release is built from main, and this run is of {ref}")
    if f"v{version}" in tags:
        errors.append(f"v{version} is out, and a release that is out stays as it is: raise the version in {' and '.join(p for p, _ in VERSIONS)}")
    for check in CHECKS:
        state = newest(check, runs)
        if state != "success":
            errors.append(f"the check {check} of this commit is {state}, not success")
    return errors


def folder(version, system):
    return f"kurz-{version}-{system}"


def archive(version, system):
    return f"{folder(version, system)}.{SYSTEMS[system]}"


def packed(version, system, files):
    """The bytes of the archive of {name: bytes}, in one folder: the same bytes for the same files, with no time and no
    owner of the machine in them, and `kurz` marked as a program."""
    out = io.BytesIO()
    top = folder(version, system)
    if SYSTEMS[system] == "zip":
        with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
            for name, data in files.items():
                z.writestr(zipfile.ZipInfo(f"{top}/{name}", (2027, 1, 1, 0, 0, 0)), data, zipfile.ZIP_DEFLATED, compresslevel=9)  # the archive's own level is not an entry's
        return out.getvalue()
    # gzip's header holds a time of its own, which the mode string of tarfile would take from the clock
    import gzip
    with gzip.GzipFile(filename="", mode="wb", fileobj=out, compresslevel=9, mtime=0) as g, tarfile.open(fileobj=g, mode="w") as t:
        for name, data in files.items():
            entry = tarfile.TarInfo(f"{top}/{name}")
            entry.size, entry.mode = len(data), 0o755 if name == "kurz" else 0o644
            t.addfile(entry, io.BytesIO(data))
    return out.getvalue()


def unpack(path, target):
    """Unpacks an archive this tool packed into `target`, as a person's `tar` or `unzip` does."""
    if path.endswith(".zip"):
        with zipfile.ZipFile(path) as z:
            z.extractall(target)
    else:
        with tarfile.open(path) as t:
            t.extractall(target, filter="data")


def corpus_errors(output, code, cases):
    """What is wrong with a run of the corpus: every case was met, none failed, and most of them ran."""
    counts = COUNTS.findall(output)
    if not cases:
        return ["the corpus holds no case, so a run of it says nothing"]
    if code or len(counts) != 1:
        return [f"`kurz corpus` ended with {code} and {len(counts)} lines of counts, expected 0 and one"]
    tests, passed, failed, left = map(int, counts[0])
    errors = []
    if failed:
        errors.append(f"{failed} cases of the corpus failed")
    if tests != cases or passed + failed + left != tests:
        errors.append(f"the corpus has {cases} cases, and the run counted {tests}: {passed} passed, {failed} failed, {left} not run")
    if passed * 10 < tests * 9:
        errors.append(f"{passed} of {tests} cases ran, expected nine in ten")
    return errors


def told_of(output, most=200):
    """What the log shows of a run of the corpus: each case that failed by its name, the counts, and the first lines of what the cases wrote."""
    lines = output.splitlines()
    told = [line for line in lines if "... ok" not in line and "... not run" not in line]
    return [line for line in lines if line.endswith("... FAILED") or COUNTS.search(line)] + told[:most]


def glibc_errors(text):
    """What is wrong with the versions of glibc that `objdump -p` names in the file."""
    asked = {tuple(map(int, v.split("."))) for v in re.findall(r"\bGLIBC_(\d+(?:\.\d+)+)", text)}
    if not asked:
        return ["the file names no version of glibc: what it needs of a system was not read"]
    if max(asked) > GLIBC:
        return [f"the file asks for glibc {'.'.join(map(str, max(asked)))}, and a release runs on {'.'.join(map(str, GLIBC))}"]
    return []


def sums(hashes):
    """SHA256SUMS, as `sha256sum -c` reads it."""
    return "".join(f"{h}  {name}\n" for name, h in hashes.items())


def llvm(read):
    """The major release of LLVM that the source names."""
    path, pattern = LLVM
    names = pattern.findall(read(path))
    if len(names) != 1:
        raise kit.Refused(f"{path} names the major release of LLVM {len(names)} times, expected once")
    return names[0]


def notes(version, sha, hashes, major):
    """The text of the release's page."""
    rows = "\n".join(f"| `{name}` | `{h}` |" for name, h in hashes.items())
    return f"""The Kurz compiler {version}, one file, built by itself from {sha}.

1. Unpack the archive of your system and put `kurz` on your path.
2. Install clang of LLVM {major}, which `kurz` calls for each build: the first `clang-{major}` on the path, else the first `clang`, and on Windows the one that LLVM's installer puts under the program files after them.
3. `kurz --version` names the compiler and the clang it found, and `kurz run hello.kz` runs a program.

Linux needs glibc {'.'.join(map(str, GLIBC))} or a newer one, and the linker and the C library's files that clang links a program with (`build-essential` on Ubuntu). Windows needs the C++ build tools and the Windows SDK for it.

| File | SHA-256 |
|---|---|
{rows}

`gh attestation verify FILE --repo {os.environ.get("GITHUB_REPOSITORY", "SymoHTL/Kurz")}` checks that a file was built by this repository's workflow.
{"Under 1.0.0 a release may change the language." if version.startswith("0.") else ""}""".rstrip() + "\n"


def unpublishable(version, held, tags):
    """What stands against publishing: release/ holds anything but the archive of each system, or the version went out since the builds began."""
    expected = sorted(archive(version, system) for system in SYSTEMS)
    errors = [] if sorted(held) == expected else [f"release/ holds {sorted(held)}, expected {expected}"]
    return errors + ([f"v{version} is out: a release is never changed"] if f"v{version}" in tags else [])


def create(repo, version, sha, files, text):
    """The command that publishes: `gh` uploads the files to a draft first and publishes it with all of them, or not at all."""
    return ["gh", "release", "create", f"v{version}", *files, "--repo", repo, "--target", sha, "--title", f"Kurz {version}",
            "--notes-file", text] + (["--prerelease"] if version.startswith("0.") else [])


def published_errors(release, hashes, sha):
    """What differs between the release as the forge gives it and the files here."""
    there = {a["name"]: a.get("digest") for a in release.get("assets") or []}
    errors = [f"{name} is not on the release" for name in hashes if name not in there]
    errors += [f"{name} is on the release and was not built here" for name in there if name not in hashes]
    errors += [f"{name} has another hash on the release: {there[name]}" for name, h in hashes.items() if name in there and there[name] != f"sha256:{h}"]
    if release.get("draft") is not False:
        errors.append("the release is a draft")
    if release.get("target_commitish") != sha:
        errors.append(f"the release names {release.get('target_commitish')}, not {sha}")
    return errors


def say(errors, done):
    for e in errors:
        print("ERROR:", e)
    print(f"{len(errors)} errors: nothing is published" if errors else done)
    return 1 if errors else 0


def source(path):
    return kit.read(os.path.join(kit.ROOT, path))


def tags_of(repo, version):
    return {t["ref"].removeprefix("refs/tags/") for t in kit.gh_json(f"repos/{repo}/git/matching-refs/tags/v{version}")}


def started(event):
    """(whether someone started a release, the errors): a pull request starts none, and an event that is neither is refused."""
    if event == "pull_request":
        return False, []
    return True, [] if event == "workflow_dispatch" else [f"EVENT is {event!r}, expected workflow_dispatch or pull_request"]


def ready():
    version, errors = versions(source)
    asked, odd = started(os.environ.get("EVENT", ""))
    if errors + odd or not asked:
        return say(errors + odd, f"READY: {version}, tried and not published, since no one started a release")
    repo, sha = os.environ["GITHUB_REPOSITORY"], os.environ["SHA"]
    runs = kit.gh_json(f"repos/{repo}/commits/{sha}/check-runs?per_page=100")["check_runs"]
    return say(refusals(version, os.environ.get("VERSION", ""), os.environ.get("REF", ""), tags_of(repo, version), runs), f"READY: {version} at {sha}")


def step(words, cwd=kit.ROOT, show=True):
    """Runs a command with its output on the log, where one that fails ends the build, or with `show` off gives back its exit code and its
    output, which the caller judges."""
    print("$", " ".join(words), flush=True)
    done = subprocess.run(words, cwd=cwd, timeout=STEP, text=True, encoding="utf-8", stdout=None if show else subprocess.PIPE, stderr=None if show else subprocess.STDOUT)
    if done.returncode and show:
        raise kit.Refused(f"`{' '.join(words[:3])}` ended with {done.returncode}")
    return done.returncode, done.stdout or ""


def build(system):
    version, errors = versions(source)
    if errors:
        return say(errors, "")
    windows, end = system.startswith("windows"), ".exe" if system.startswith("windows") else ""
    out = os.path.join(kit.ROOT, "release")
    os.makedirs(out, exist_ok=True)
    with kit.scratch("release-") as work:
        first, kurz = os.path.join(work, "first" + end), os.path.join(work, "kurz" + end)
        step(["dotnet", "build", "compiler/Kurz/Kurz.csproj", "-c", "Release", "-p:RestoreLockedMode=true"])
        step([os.path.join(kit.ROOT, "compiler", "Kurz", "bin", "Release", "net10.0", "kurz" + end), "build", "-o", first, "compiler/kz"])
        step([first, "build", "--release", "-o", kurz, "compiler/kz"])
        texts = []
        for name, compiler in (("first", first), ("kurz", kurz)):
            path = os.path.join(work, name + ".ll")
            step([compiler, "ir", "-o", path, "compiler/kz"])
            with open(path, "rb") as f:
                texts.append(f.read())
        if texts[0] != texts[1] or not texts[0]:
            errors.append(f"the release writes another IR of compiler/kz than the first compiler: {len(texts[1])} bytes against {len(texts[0])}")
        with open(kurz, "rb") as f:
            files = {"kurz" + end: f.read(), "LICENSE": source("LICENSE").encode("utf-8")}
        path = os.path.join(out, archive(version, system))
        with open(path, "wb") as f:
            f.write(packed(version, system, files))

        there = os.path.join(work, "as unpacked")
        os.makedirs(there)
        unpack(path, there)
        tried = os.path.join(there, folder(version, system), "kurz" + end)
        code, told = step([tried, "--version"], there, show=False)
        if code or not told.startswith(f"kurz {version} (LLVM "):
            errors.append(f"`kurz --version` ended with {code}: {told[:300]!r}")
        with open(os.path.join(there, "hello.kz"), "w", encoding="utf-8", newline="\n") as f:
            f.write(PROGRAM)
        code, told = step([tried, "run", "hello.kz"], there, show=False)
        if code or told.replace("\r\n", "\n") != SAYS:
            errors.append(f"`kurz run hello.kz` ended with {code}: {told[:300]!r}")
        code, told = step([tried, "corpus", "--release", os.path.join(kit.ROOT, "corpus")], there, show=False)
        print("\n".join(told_of(told)))
        cases = sum(name.endswith(".kz") for _, _, names in os.walk(os.path.join(kit.ROOT, "corpus")) for name in names)
        errors += corpus_errors(told, code, cases)
        if not windows:
            code, needs = step(["objdump", "-p", tried], show=False)
            errors += [f"`objdump -p` ended with {code}"] if code else glibc_errors(needs)
    return say(errors, f"BUILT: {os.path.basename(path)}, {os.path.getsize(path)} bytes")


def landed(send, read, hashes, sha):
    """(the errors, the last line) of a release once the forge is asked for it. Whatever fails from here on, the release may be out, so it is read
    back all the same, and the line says so where it cannot be."""
    errors = []
    try:
        send()
    except (kit.Refused, OSError, subprocess.SubprocessError) as e:
        errors.append(f"the call that publishes failed: {e}")
    try:
        there = read()
    except (kit.Refused, OSError, subprocess.SubprocessError) as e:
        return errors + [f"the release was not read back: {e}"], "MAYBE PUBLISHED: look at the releases of the repository before another start"
    errors += published_errors(there, hashes, sha)
    return errors, f"PUBLISHED, and {len(errors)} errors" if errors else f"PUBLISHED: {len(hashes)} files, read back"


def publish():
    version, errors = versions(source)
    repo, sha, out = os.environ["GITHUB_REPOSITORY"], os.environ["SHA"], os.path.join(kit.ROOT, "release")
    expected = [archive(version, system) for system in SYSTEMS]
    errors += unpublishable(version, os.listdir(out), tags_of(repo, version))
    if errors:
        return say(errors, "")
    hashes = {}
    for name in expected:
        with open(os.path.join(out, name), "rb") as f:
            hashes[name] = hashlib.sha256(f.read()).hexdigest()
    written = sums(hashes)
    with kit.scratch("release-") as work:
        for name, text in ((SUMS, written), ("notes.md", notes(version, sha, hashes, llvm(source)))):
            with open(os.path.join(work, name), "w", encoding="utf-8", newline="\n") as f:
                f.write(text)
        files = [os.path.join(out, name) for name in expected] + [os.path.join(work, SUMS)]
        hashes[SUMS] = hashlib.sha256(written.encode("utf-8")).hexdigest()
        errors, last = landed(lambda: step(create(repo, version, sha, files, os.path.join(work, "notes.md"))),
                              lambda: kit.gh_json(f"repos/{repo}/releases/tags/v{version}"), hashes, sha)
    for e in errors:
        print("ERROR:", e)
    print(last)
    return 1 if errors else 0


def self_test():
    cases = []
    run_kz, props = (p for p, _ in VERSIONS)
    tree = {run_kz: 'int A() => 1\nstring CompilerVersion() => "0.1.0"\n', props: "<Project><Version>0.1.0</Version></Project>"}
    real, errors = versions(source)
    cases.append(("version: the source names one", not errors and bool(real), (real, errors)))
    cases.append(("version: both files of a tree are read", versions(tree.get) == ("0.1.0", []), versions(tree.get)))
    for name, path, text, needle in [("version: two versions", props, "<Version>0.2.0</Version>", "two versions"),
                                     ("version: a file that names none", run_kz, "int A() => 1\n", "0 times"),
                                     ("version: a file that names it twice", props, "<Version>0.1.0</Version>" * 2, "2 times")]:
        errors = versions({**tree, path: text}.get)[1]
        cases.append((name, any(needle in e for e in errors), errors))
    for odd in ("0.1", "0.1.0-rc1", "01.0.0", ""):
        errors = versions({p: t.replace("0.1.0", odd) for p, t in tree.items()}.get)[1]
        cases.append((f"version: {odd!r} is no version", any("not three numbers" in e for e in errors), errors))

    def runs(**ended):
        return [dict(id=n, name=name.replace("_", "-"), status="completed", conclusion=c) for n, (name, c) in enumerate(ended.items())]

    green = runs(gates="success", compiler_windows="success", compiler_arm="success", other="failure")
    good = ("0.1.0", "0.1.0", "refs/heads/main", {"v0.0.9"}, green)
    cases.append(("ready: a green commit of main whose version is not out", refusals(*good) == [], refusals(*good)))
    for name, at, value, needle in [
            ("ready: another version than the source's", 1, "0.2.0", "'0.2.0' was asked for"), ("ready: no version typed", 1, "", "'' was asked for"),
            ("ready: another branch", 2, "refs/heads/words", "built from main"), ("ready: a tag for a branch", 2, "refs/tags/main", "built from main"),
            ("ready: a version that is out", 3, {"v0.1.0"}, "stays as it is"),
            ("ready: a red check", 4, green[:2] + [dict(green[2], conclusion="failure")], "compiler-arm of this commit is failure"),
            ("ready: a check that did not run", 4, green[1:], "the check gates of this commit is absent"),
            ("ready: a check at work", 4, [dict(green[0], status="in_progress", conclusion=None)] + green[1:], "gates of this commit is running"),
            ("ready: a skipped check", 4, [dict(green[0], conclusion="skipped")] + green[1:], "gates of this commit is skipped"),
            ("ready: the newest run of a check counts, not a green one before it", 4, green + [dict(green[0], id=9, conclusion="cancelled")], "gates of this commit is cancelled")]:
        errors = refusals(*(value if k == at else v for k, v in enumerate(good)))
        cases.append((name, len(errors) == 1 and needle in errors[0], errors))
    again = green + [dict(green[0], id=9)]
    cases.append(("ready: a red run before the newest green one", refusals(*good[:4], [dict(green[0], id=-1, conclusion="failure")] + again) == [], ""))

    cases.append(("archive: its name holds the version and the name of the target", archive("0.1.0", "linux-arm64") == "kurz-0.1.0-linux-arm64.tar.gz" and
                  archive("0.1.0", "windows-x86-64") == "kurz-0.1.0-windows-x86-64.zip", archive("0.1.0", "windows-x86-64")))
    with kit.scratch("release-") as work:
        for system, program in (("linux-x86-64", "kurz"), ("windows-x86-64", "kurz.exe")):
            files = {program: b"\x7fELF\0 of a program", "LICENSE": b"a licence\n"}
            path, target = os.path.join(work, archive("0.1.0", system)), os.path.join(work, system)
            with open(path, "wb") as f:
                f.write(packed("0.1.0", system, files))
            unpack(path, target)
            back = {}
            for top, _, names in os.walk(target):
                for name in names:
                    with open(os.path.join(top, name), "rb") as f:
                        back[os.path.relpath(f.name, target).replace(os.sep, "/")] = f.read()
            cases.append((f"archive: {system} unpacks into one folder with each file as it was", back == {f"{folder('0.1.0', system)}/{n}": b for n, b in files.items()}, back))
            if SYSTEMS[system] != "zip":
                with tarfile.open(path) as t:
                    modes = {os.path.basename(m.name): m.mode for m in t.getmembers()}
                cases.append(("archive: kurz may be run, the licence not", modes == {"kurz": 0o755, "LICENSE": 0o644}, modes))
    files = {"kurz": b"x" * 1000, "LICENSE": b"y"}
    import unittest.mock
    with unittest.mock.patch("time.time", lambda: 1e9):
        early = [packed("0.1.0", s, files) for s in SYSTEMS]
    cases.append(("archive: the same files give the same bytes at another time", early == [packed("0.1.0", s, files) for s in SYSTEMS], ""))

    line = "test \"a.kz\" ... ok\n2989 tests: 2947 passed, 0 failed, 42 not run\n"
    cases.append(("corpus: every case met and none failed", corpus_errors(line, 0, 2989) == [], corpus_errors(line, 0, 2989)))
    for name, output, code, count, needle in [
            ("corpus: a failed case", line.replace("2947 passed, 0", "2946 passed, 1"), 0, 2989, "1 cases of the corpus failed"),
            ("corpus: a run that ended red", line, 1, 2989, "ended with 1"), ("corpus: no counts", "", 0, 2989, "0 lines of counts"),
            ("corpus: no case at all", "0 tests: 0 passed, 0 failed, 0 not run\n", 0, 0, "holds no case"),
            ("corpus: fewer cases than the tree holds", line, 0, 2990, "has 2990 cases"),
            ("corpus: counts that do not add up", line.replace("42 not", "41 not"), 0, 2989, "counted 2989"),
            ("corpus: most cases left out", line.replace("2947", "47").replace("42", "2942"), 0, 2989, "nine in ten")]:
        errors = corpus_errors(output, code, count)
        cases.append((name, any(needle in e for e in errors), errors))

    long = "".join(f'test "{n}.kz" ... {"FAILED" if n in "ac" else "ok"}\n' + "  why\n" * 150 * (n in "ac") for n in "abc") + line.splitlines()[1] + "\n"
    shown = told_of(long)
    cases.append(("corpus: the log names each failed case and the counts, whatever it cuts off",
                  shown[:3] == ['test "a.kz" ... FAILED', 'test "c.kz" ... FAILED', line.splitlines()[1]] and len(shown) == 203 and "ok" not in "".join(shown[3:]), shown[:5]))

    needs = "  required from libc.so.6:\n    0x0 0x00 05 GLIBC_2.34\n    0x0 0x00 04 GLIBC_2.2.5\n  required from libm.so.6:\n    0x0 0x00 03 GLIBC_2.29\n"
    cases.append(("glibc: versions up to the bound", glibc_errors(needs) == [], glibc_errors(needs)))
    cases.append(("glibc: the `fmod` of 2.38 is refused (issue K1458)", any("asks for glibc 2.38, and a release runs on 2.34" in e for e in glibc_errors(needs + "GLIBC_2.38\n")), glibc_errors(needs + "GLIBC_2.38\n")))
    cases.append(("glibc: a newer one is named, by its numbers and not its letters", any("asks for glibc 2.100" in e for e in glibc_errors(needs + "GLIBC_2.100\n")), glibc_errors(needs + "GLIBC_2.100\n")))
    cases.append(("glibc: a file that names none was not read", any("was not read" in e for e in glibc_errors("file format elf64")), glibc_errors("")))

    sha = "a" * 40
    hashes = {archive("0.1.0", s): str(n) * 64 for n, s in enumerate(SYSTEMS)}
    text = notes("0.1.0", sha, hashes, "24")
    cases.append(("notes: each file with its hash, the commit and the word under 1.0.0", all(f"| `{n}` | `{h}` |" in text for n, h in hashes.items()) and sha in text and "may change the language" in text, text))
    cases.append(("notes: from 1.0.0 on no word that the language may change", "may change" not in notes("1.0.0", sha, hashes, "24"), ""))
    cases.append(("notes: the major release of LLVM that the source names", "clang of LLVM 24," in text and llvm(source).isdigit(), llvm(source)))
    try:
        unnamed = llvm(lambda path: "")
    except kit.Refused as e:
        unnamed = str(e)
    cases.append(("notes: a source that names no major release of LLVM is refused", "0 times" in unnamed, unnamed))
    whole = [archive("0.1.0", s) for s in SYSTEMS]
    cases.append(("publish: the archive of each system under a tag that is free", unpublishable("0.1.0", whole, {"v0.2.0"}) == [], unpublishable("0.1.0", whole, {"v0.2.0"})))
    for name, held, tags, needle in [("an archive is missing", whole[1:], set(), "release/ holds"), ("a file nobody built", whole + ["x"], set(), "release/ holds"), ("a version that went out meanwhile", whole, {"v0.1.0"}, "is out")]:
        errors = unpublishable("0.1.0", held, tags)
        cases.append((f"publish: {name}", len(errors) == 1 and needle in errors[0], errors))
    cases.append(("sums: a line as sha256sum writes it", sums({"a.zip": "0" * 64}) == "0" * 64 + "  a.zip\n", sums({"a.zip": "0" * 64})))
    words = create("o/r", "0.1.0", sha, ["x.zip"], "n.md")
    cases.append(("publish: the tag at the commit, as a pre-release", words[:5] == ["gh", "release", "create", "v0.1.0", "x.zip"] and words[words.index("--target") + 1] == sha and "--prerelease" in words, words))
    cases.append(("publish: 1.0.0 is no pre-release", "--prerelease" not in create("o/r", "1.0.0", sha, [], "n.md"), ""))
    # written by hand from the fields that a public release of the forge shows, and no recorded answer
    out = {"draft": False, "target_commitish": sha, "assets": [{"name": n, "digest": f"sha256:{h}"} for n, h in hashes.items()]}
    cases.append(("read back: the release as it was built", published_errors(out, hashes, sha) == [], published_errors(out, hashes, sha)))
    for name, change, needle in [("read back: a file is missing", {"assets": out["assets"][1:]}, "is not on the release"),
                                 ("read back: another file", {"assets": out["assets"] + [{"name": "x", "digest": ""}]}, "was not built here"),
                                 ("read back: another hash", {"assets": [dict(out["assets"][0], digest="sha256:0")] + out["assets"][1:]}, "another hash"),
                                 ("read back: a draft", {"draft": True}, "is a draft"), ("read back: another commit", {"target_commitish": "main"}, "names main")]:
        errors = published_errors({**out, **change}, hashes, sha)
        cases.append((name, len(errors) == 1 and needle in errors[0], errors))

    def refuse():
        raise kit.Refused("gone")
    for name, send, read, count, needle in [
            ("landed: published and read back", lambda: None, lambda: out, 0, "PUBLISHED: 3 files"),
            ("landed: a call that fails on a release that is out is an error on a published one", refuse, lambda: out, 1, "PUBLISHED, and 1 errors"),
            ("landed: a release that cannot be read back may be out", lambda: None, refuse, 1, "MAYBE PUBLISHED"),
            ("landed: another release than the one built", lambda: None, lambda: {**out, "draft": True}, 1, "PUBLISHED, and 1 errors")]:
        errors, last = landed(send, read, hashes, sha)
        cases.append((name, len(errors) == count and needle in last, (errors, last)))
    cases.append(("event: a start by hand and a pull request", started("workflow_dispatch") == (True, []) and started("pull_request") == (False, []), ""))
    for event in ("", "workflow_dispatched", "push"):
        cases.append((f"event: {event!r} is refused", any("expected workflow_dispatch" in e for e in started(event)[1]), started(event)))

    good = [["--ready"], ["--build", "linux-arm64"], ["--publish"], ["--self-test"]]
    odd = [[], ["--help"], ["--build"], ["--build", "linux-x64"], ["--publish", "--ready"], ["--ready", "0.1.0"]]
    cases.append(("call: each call alone, and --build with a system of the list", [calls.understood(a, CALLS) for a in good] == list(CALLS) and not any(calls.understood(a, CALLS) for a in odd),
                  ([calls.understood(a, CALLS) for a in good], [a for a in odd if calls.understood(a, CALLS)])))
    return kit.report(cases)


# the calls this tool takes, each alone; any other is refused before anything runs (tools/calls.py)
CALLS = {"ready": ("--ready",), "build": ("--build", calls.Value("SYSTEM", "one of " + ", ".join(SYSTEMS), lambda s: s in SYSTEMS)),
         "publish": ("--publish",), "self-test": ("--self-test",)}


if __name__ == "__main__":
    if calls.refused(sys.argv[1:], CALLS, "tools/release.py"):
        sys.exit(calls.REFUSED)
    try:
        sys.exit({"--ready": ready, "--publish": publish, "--self-test": self_test}[sys.argv[1]]() if sys.argv[1] != "--build" else build(sys.argv[2]))
    except kit.Refused as e:
        print("ERROR:", e)
        sys.exit(1)
