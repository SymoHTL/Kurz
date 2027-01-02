"""Shared by every tool here: process calls that never read a failure as a pass, the GitHub CLI
wrapper, the patterns for strings that must not be in a public tree, the count of a pull request's
review rounds against the cap, and the self-test reporter. `--self-test` covers the calls,
the count and the reporter; the patterns have their cases in tools/tree_gate.py."""
import contextlib
import io
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

# label -> pattern; an error names the label, never the value it matched.
SECRETS = {
    "gitlab-token": r"glpat-[A-Za-z0-9_\-]{10,}",
    "github-token": r"(?:gh[pousr]_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{22,})",
    # anchored on the left: kebab names such as "task-tracking-..." contain "sk-". The letter of a
    # \n, \t or \r escape is no anchor: in JSON and in string literals a value begins a line after one.
    "api-key": r"(?:(?<![A-Za-z0-9])|(?<=\\[ntr]))sk-[A-Za-z0-9_\-]{20,}",
    "aws-key": r"AKIA[A-Z0-9]{12,}",
    "private-key": r"BEGIN [A-Z ]*PRIVATE KEY",
    "bearer": r"Bearer [A-Za-z0-9_\-\.]{25,}",
}
# Facts bound to one machine or one person. The repository is public, so none of them belongs in it.
MACHINE = {
    # a drive letter and its separator, also the doubled backslash of JSON and of string literals;
    # `x://` is left alone, it starts a URL
    "drive-path": r"(?<![A-Za-z0-9])[A-Za-z]:[\\/](?!/)",
    # a user's directory: Windows seen from a POSIX shell, from WSL or from Cygwin, macOS, Linux, root's.
    # /home/runner is the hosted CI runner's and names nobody.
    "profile-path": r"(?:(?<![A-Za-z0-9])|(?<=\\[ntr]))(?:(?:/(?:mnt|cygdrive))?/(?:[a-z]/)?Users/|/home/(?!runner\b)|/root/)[A-Za-z0-9]",
    # four dotted numbers that are not loopback, also at the end of a sentence; write a four-part
    # version as v1.0.0.0
    "ip-address": r"(?:(?<![\w.])|(?<=\\[ntr]))(?!127\.)(?!0\.0\.0\.0(?!\d))(?:\d{1,3}\.){3}\d{1,3}(?!\w|\.\d)",
    # the private ranges of IPv6: unique local and link-local addresses
    "ip6-address": r"(?i:(?<![\w:])(?:f[cd][0-9a-f]{2}|fe[89ab][0-9a-f]):[0-9a-f]{0,4}:)",
    # not the documentation domains, not the public no-reply address of Claude's commit trailers,
    # and not the user part of an SSH remote. A GitHub no-reply address names an account: it passes
    # only in a trailer line of a commit or tag message (message_text below)
    "email": r"(?<![A-Za-z0-9._%+-])(?!noreply@anthropic\.com\b)(?!git@github\.com:)[A-Za-z0-9._%+-]+"
             r"@(?!example\.(?:com|org|net)\b)(?:[A-Za-z0-9-]+\.)+[A-Za-z]{2,}",
}
# Who decided, when and in which words stands in no public text (CLAUDE.md, "Who decided, when and in which words stands
# nowhere."). A clause ends at a full stop, a semicolon, a quotation mark or an empty line; it runs over the end of a line.
_OWNER = r"\b[Tt]he owner\b"
_CLAUSE = r"(?:(?!\n[ \t]*\n)[^.;\"\u201c\u201d]){0,200}?"
_DAY = r"\b20\d\d-[01]\d-[0-3]\d\b"
TOLD = {
    # a quoted text behind the role in one clause: words that were typed, or those of an answer. The mark that opens it
    # stands behind a space or a bracket and in front of a word, so a string that ends in tool code opens none
    "owner-quote": _OWNER + _CLAUSE + r"(?<=[\s(\[])[\"\u201c](?=[^\s\"\u201c\u201d])[^\"\u201c\u201d\n]*[\"\u201d]",
    # the role and a day in one clause, either first: when something was decided
    "owner-date": _OWNER + _CLAUSE + _DAY + "|" + _DAY + _CLAUSE + _OWNER,
    # the number the forge gave a comment, as a word or in its address. One of the form 1000000NNN is made up: the
    # payloads under tools/fixtures/ hold those in the place of the captured ones
    "comment-number": r"(?:\b[Cc]omments?[ \t\n]+|#issuecomment-|/issues/comments/)(?!1000000\d{3}\b)\d{7,}",
    # the mark a question puts behind the option it leans to
    "dialog-option": r"\(Recommended\)",
}
CONFLICT = re.compile(r"^(<<<<<<< |>>>>>>> )", re.M)
# Programs of the C# tests with what each compiler says to them (issue 31): the tree gate admits files of this shape alone in
# compiler/programs/, the programs its tests run with what each prints in compiler/runs/ and the starts of the command with what each says
# and leaves in compiler/sessions/ (issue K1436), of which the compiler's suites hold every line, and the reviewer names them and reads none.
DATA = r"compiler/(?:programs|runs|sessions)/[0-9]{2}\.txt"
# A trailer line that names a co-author or a signer by the GitHub no-reply address of an account. The
# forge writes such lines into a squash, and the line publishes no more than the author line of the
# same commit may (PUBLIC_ADDRESS). Anywhere else the address is machine-bound.
# Only the address is taken out (message_text); the rest of the line is scanned like the message.
NOREPLY_TRAILER = re.compile(r"(?im)^((?:co-authored-by|signed-off-by):[^<\n]*<)[A-Za-z0-9+._-]+@users\.noreply\.github\.com(>[ \t]*)$")


def message_text(message):
    """A commit or tag message as the patterns read it: the GitHub no-reply address is taken out of
    every trailer line of NOREPLY_TRAILER, and the rest of the line stays, so that a machine-bound
    string in the name part is still found."""
    return NOREPLY_TRAILER.sub(r"\1\2", message)


# A commit is published with the name and the address of its author and of its committer, and an annotated tag with its
# tagger's. The address may be the one GitHub gives an account for that, or the one GitHub commits with itself: every other is a person's own.
PUBLIC_ADDRESS = re.compile(r"[^@\s]+@users\.noreply\.github\.com|noreply@github\.com")
PERSON = re.compile(r"^ ?(author|committer|tagger) ([^<\n]*)<(.*)>", re.M)


def people(header, roles):
    """(role, name, address) of everyone the header of a commit or of a tag names. The tagger of a tag that a merge
    commit took in stands in its header too, one space in (`mergetag`). A role of `roles` that the header does not name
    has an empty address, so that a header nothing was read from is refused."""
    named = PERSON.findall(header)
    return named + [(role, "", "") for role in roles if role not in {n[0] for n in named}]


def address_errors(where, named):
    """An error for everyone of `named`, (role, name, address) each, whose address is not PUBLIC_ADDRESS, or whose name
    holds an address. The error names the role alone: what it refuses is not repeated in a public log."""
    return [f"{where}: the {role} has another address than a no-reply one of GitHub's, which alone may be published: set user.email, "
            "and GIT_AUTHOR_EMAIL and GIT_COMMITTER_EMAIL where the shell holds them, and make the commit or the tag anew"
            for role, name, address in named if "@" in name or not PUBLIC_ADDRESS.fullmatch(address)]


# The copyright line of a notice in `LICENSE` whose author wrote an address into it: the license asks for
# the notice as the project publishes it, and that project publishes the address. Only the address is
# taken out (notice_text); the rest of the line and every other line is scanned like any file.
NOTICE_LINE = re.compile(r"(?m)^(Copyright \(c\) \d{4}[^<\n]*<)[A-Za-z0-9._%+-]+@(?:[A-Za-z0-9-]+\.)+[A-Za-z]{2,}(>)$")


def notice_text(text):
    """The text of `LICENSE` as the patterns read it: the author's address is taken out of every
    copyright line of NOTICE_LINE, and the rest of the line stays."""
    return NOTICE_LINE.sub(r"\1\2", text)


# What makes the forge start no workflow for a commit. On main that is a commit nothing gated.
SKIP_LITERALS = [r"\[skip ci\]", r"\[ci skip\]", r"\[no ci\]", r"\[skip actions\]", r"\[actions skip\]",
                 r"^skip-checks:[ \t]*true[ \t]*$"]
# Exit code of a gate that found nothing wrong in what it could read and named what it could not
# read. The runner shows it as PARTLY, never as a pass, and turns red unless the gate is listed with
# the issue that records the unread part (PARTLY_OK in tools/gates.py).
PARTLY = 5
# The cap on review rounds: a pull request gets at most ROUND_CAP of them, the
# rounds before the cap counted. A round is a review run that labelled the pull request: a run with files to review puts
# ROUND_LABEL plus the round's number on before its first pass, so it is a round whatever follows, a cancel or a failure before
# any pass included, but for a run that the usage limit ends before any paid pass and the first run of a head that runs out of
# time, `budget`, each of which takes its own label off again and is no round, while the second such run of that head is the
# round; a dry run and a count of the batches put none on. The count is the highest such number: a lower label taken off changes
# nothing, and one label put on by hand counts the rounds no reviewer labelled. What a pull request at the cap still holds goes on
# the collection ticket, an open issue labelled LEFTOVERS_LABEL.
ROUND_LABEL, ROUND_CAP, LEFTOVERS_LABEL = "review-round-", 1, "review-leftovers"
# the jobs of .github/workflows/gates.yml whose ends the job `gates` reads, in the order of the file: tools/lint_ci.py holds the workflow
# to them, and tools/merge_pr.py reads a `gates` that began before one of them ended as still running (issues K1182, K1366)
GATES_READS = ("self-tests", "suite", "speed")


def review_rounds(labels):
    """The review rounds a pull request has had, from the names of its labels: the highest n of a
    label `review-round-<n>`, 0 when it carries none. The forge holds label names without regard to
    case, so a label spelled `Review-Round-3` is the reviewer's own write of `review-round-3`."""
    numbers = [re.fullmatch(re.escape(ROUND_LABEL) + r"([1-9][0-9]*)", name, re.I) for name in labels]
    return max((int(m.group(1)) for m in numbers if m), default=0)


def lows_header(number, head):
    """The first line of a comment on the issue that collects low findings: the pull request and the head
    the findings were made on. The reviewer writes it (tools/review/review.py); the cap walk finds the
    comments of a head by it (tools/pr_gates.py)."""
    return f"**Automated review: low findings of pull request #{number} at `{head[:8]}`**"


class Refused(Exception):
    """A command the tool depends on failed. The caller treats it as a refusal, never as a pass."""


class Unanswered(Refused):
    """A command that ran out of time, or a write whose answer cannot be read. What it was sent to
    do may have happened: a caller that sent a write must not report it as refused."""


def run(cmd, cwd=None, stdin=None, timeout=120, binary=False):
    """stdout of a command that exited 0, as text, or as the bytes it wrote when `binary`. A failed
    command raises Refused; one that ran out of time raises Unanswered."""
    text = {} if binary else {"text": True, "encoding": "utf-8", "errors": "replace"}
    try:
        p = subprocess.run(cmd, cwd=cwd or ROOT, input=stdin, capture_output=True, timeout=timeout, **text)
    except subprocess.TimeoutExpired:
        raise Unanswered(f"{cmd[0]}: no answer within {timeout} s") from None
    except OSError as e:
        raise Refused(f"{cmd[0]}: {type(e).__name__}: {e}") from None
    if p.returncode != 0:
        said = p.stderr or p.stdout
        said = said.decode("utf-8", "replace") if binary else said
        raise Refused(f"`{' '.join(cmd[:5])}` exited {p.returncode}: {said.strip()[:400]}")
    return p.stdout


def answer(out, what, write=False):
    """The parsed JSON of an answer. One that cannot be read is a refusal for a read. For a write it
    is Unanswered: the command exited 0, so the write landed, and only its answer is missing."""
    try:
        return json.loads(out)
    except ValueError:
        raise (Unanswered if write else Refused)(f"{what}: answer is not JSON") from None


WRITE_FLAGS = {"-X", "--method", "-f", "--raw-field", "-F", "--field", "--input"}  # what makes a gh api call a write
GATEWAY = re.compile(r"\(HTTP 50[234]\)")  # the forge's answer when it may have carried the write out, and gh exits 1


def gh_json(*args, stdin=None):
    """One GitHub API answer as parsed JSON, through the gh CLI (its login locally, GH_TOKEN in CI).
    A call that carries a body, names a method or sets a field is a write: an answer to it that
    cannot be read is Unanswered, not Refused (answer)."""
    return answer(run(["gh", "api", *args], stdin=stdin), f"gh api {args[0]}", write=stdin is not None or any(a in WRITE_FLAGS for a in args))


def gh_send(method, path, payload):
    """One write to the forge, as parsed JSON; an empty answer (204) is {}. A 502, 503 or 504 is
    Unanswered: the forge may have carried the write out, so a caller must not send it again before
    reading back. Every other refusal is the caller's."""
    what = f"gh api -X {method} {path}"
    try:
        out = run(["gh", "api", "-X", method, path, "--input", "-"], stdin=json.dumps(payload))
    except Refused as e:
        if GATEWAY.search(str(e)):
            raise Unanswered(f"{what}: {e}") from None
        raise
    return answer(out or "{}", what, write=True)


def gh_pages(path):
    """Every item of a paginated list endpoint."""
    pages = gh_json("--paginate", "--slurp", path)
    return [item for page in pages for item in page]


def repo():
    """owner/name of the repository the tool runs for."""
    name = os.environ.get("GITHUB_REPOSITORY") or run(
        ["gh", "repo", "view", "--json", "nameWithOwner", "--jq", ".nameWithOwner"]).strip()
    if not re.fullmatch(r"[\w.-]+/[\w.-]+", name):
        raise Refused(f"cannot tell the repository: {name!r}")
    return name


def skip_literal(text):
    """The workflow-skip literal a text carries, or None."""
    return next((p for p in SKIP_LITERALS if re.search(p, text or "", re.I | re.M)), None)


def read(path):
    with open(path, encoding="utf-8", newline="") as f:
        return f.read().replace("\r\n", "\n")


def writable_then_retry(function, path, exc):
    """shutil.rmtree's onexc for scratch: a read-only file, as git stores its objects, is made writable
    and the removal tried once more; what still fails is left to the check after the removal. Only a
    removal is retried: on POSIX the walk calls this for os.open or os.scandir too, on a directory it
    cannot open, and those take other arguments, so they are left to that check as well."""
    if function not in (os.unlink, os.remove, os.rmdir):
        return
    try:
        os.chmod(path, 0o700)
        function(path)
    except OSError:
        pass


@contextlib.contextmanager
def scratch(prefix):
    """A temporary directory for a suite or a replay, in the temporary directory of the system (which
    the red-proof replay points beside its copy), removed on exit, on the way out of a block that
    raises as well. A removal that fails
    (Windows holds a file of a fresh git repository open for a moment) is said on stderr with the
    path, never raised: a leftover copy must not turn a green run red or hide a red one, and must
    not stay unseen."""
    path = tempfile.mkdtemp(prefix=prefix)
    try:
        yield path
    finally:
        if sys.version_info >= (3, 12):
            shutil.rmtree(path, onexc=writable_then_retry)
        else:  # before 3.12 the handler is onerror, called with (function, path, exc_info); nothing here runs there
            shutil.rmtree(path, onerror=lambda function, where, info: writable_then_retry(function, where, info[1]))
        if os.path.exists(path):
            print(f"WARNING: could not remove {path}: left behind", file=sys.stderr)


def load_yaml(text):
    """YAML as data. A key that occurs twice in one mapping is an error: the plain loader keeps the
    last value and drops the first without a word, and a dropped rule or fact looks like none."""
    import yaml  # PyYAML is needed only by the tools that read YAML, not by the hooks

    class Strict(yaml.SafeLoader):
        def construct_mapping(self, node, deep=False):
            keys = [self.construct_object(key, deep=True) for key, _ in node.value]
            twice = sorted({str(k) for k in keys if keys.count(k) > 1})
            if twice:
                raise yaml.constructor.ConstructorError(None, None, f"a key occurs twice: {', '.join(twice)}", node.start_mark)
            return super().construct_mapping(node, deep)

    return yaml.load(text, Loader=Strict)


def report(cases):
    """Print one line per self-test case and return the exit code.
    cases: [(name, passed, detail)]. No case at all fails: a self-test that tested nothing is not a pass."""
    failed = 0
    for name, passed, detail in cases:
        print("ok  " if passed else "FAIL", name, "" if passed else detail)
        failed += not passed
    if not cases:
        print("FAIL no self-test cases ran")
        failed = 1
    print(f"{len(cases)} cases, {failed} failed")
    return 1 if failed else 0


def self_test():
    py, cases = sys.executable, []

    def got(fn):
        """What fn returned, or the exception it raised, as a value."""
        try:
            return fn()
        except Exception as e:
            return e

    out = got(lambda: run([py, "-c", "print('x')"]))
    cases.append(("run: the output of a command that exited 0", str(out).strip() == "x", repr(out)))
    out = got(lambda: run([py, "-c", "import sys; sys.exit(3)"]))
    cases.append(("run: a failed command is refused", type(out) is Refused and "exited 3" in str(out), repr(out)))
    out = got(lambda: run(["kurz-no-such-command"]))
    cases.append(("run: a command that is not there is refused", type(out) is Refused, repr(out)))
    out = got(lambda: run([py, "-c", "import time; time.sleep(30)"], timeout=1))
    cases.append(("run: a command that ran out of time is unanswered, not refused", type(out) is Unanswered, repr(out)))
    out = got(lambda: run([py, "-c", "import sys; sys.stdout.buffer.write(bytes([255, 254, 10]))"], binary=True))
    cases.append(("run: binary output comes back as the bytes that were written", out == bytes([255, 254, 10]), repr(out)))
    out = got(lambda: run([py, "-c", "import sys; sys.stderr.buffer.write(bytes([255])); sys.exit(1)"], binary=True))
    cases.append(("run: a failed binary command is refused with its exit code", type(out) is Refused and "exited 1" in str(out), repr(out)))
    cases.append(("answer: JSON is parsed", got(lambda: answer('{"a": 1}', "x")) == {"a": 1}, ""))
    out = got(lambda: answer("", "x"))
    cases.append(("answer: an unreadable answer to a read is refused", type(out) is Refused, repr(out)))
    out = got(lambda: answer("<html>", "x", write=True))
    cases.append(("answer: an unreadable answer to a write is unanswered, because the write landed", type(out) is Unanswered, repr(out)))
    said_by_run = {}

    def stub(answer_or_error):
        """run() replaced by what the forge is to answer, recording the command."""
        def fake(cmd, cwd=None, stdin=None, timeout=120, binary=False):
            said_by_run["cmd"] = cmd
            if isinstance(answer_or_error, Exception):
                raise answer_or_error
            return answer_or_error
        return fake
    real_run = globals()["run"]
    try:
        globals()["run"] = stub(Refused("`gh api -X POST repos/o/r/issues/1/comments` exited 1: gh: Bad Gateway (HTTP 502)"))
        out = got(lambda: gh_send("POST", "repos/o/r/issues/1/comments", {"body": "x"}))
        cases.append(("gh_send: a 5xx answer to a write is unanswered, not refused: the forge may have carried it out",
                      type(out) is Unanswered and "502" in str(out), repr(out)))
        globals()["run"] = stub(Refused("`gh api -X POST repos/o/r/issues/1/comments` exited 1: gh: Validation Failed (HTTP 422)"))
        out = got(lambda: gh_send("POST", "repos/o/r/issues/1/comments", {"body": "x"}))
        cases.append(("gh_send: a 4xx answer to a write is refused", type(out) is Refused and "422" in str(out), repr(out)))
        globals()["run"] = stub("")
        out = got(lambda: gh_send("DELETE", "repos/o/r/issues/comments/1", {}))
        cases.append(("gh_send: an empty answer to a write landed, and is {}", out == {} and said_by_run["cmd"][:4] == ["gh", "api", "-X", "DELETE"],
                      (repr(out), said_by_run.get("cmd"))))
        globals()["run"] = stub("<html>")
        out = got(lambda: gh_json("-X", "POST", "repos/o/r/issues"))
        cases.append(("gh_json: a call that names a method is a write, so its unreadable answer is unanswered", type(out) is Unanswered, repr(out)))
        out = got(lambda: gh_json("repos/o/r/issues", "-f", "title=x"))
        cases.append(("gh_json: a call that sets a field is a write", type(out) is Unanswered, repr(out)))
        out = got(lambda: gh_json("repos/o/r/issues"))
        cases.append(("gh_json: a call with neither is a read, so its unreadable answer is refused", type(out) is Refused, repr(out)))
    finally:
        globals()["run"] = real_run
    with contextlib.redirect_stdout(io.StringIO()) as said:
        codes = (report([]), report([("a", True, "")]), report([("a", True, ""), ("b", False, "why")]))
    cases.append(("report: no case at all is a failure, and so is one failed case", codes == (1, 0, 1), codes))
    cases.append(("report: the summary line counts cases and failures", "2 cases, 1 failed" in said.getvalue(), said.getvalue()[-80:]))
    counted = (review_rounds([]), review_rounds(["bug", "review-round-1", "review-round-2"]), review_rounds(["review-round-3"]))
    cases.append(("rounds: no round label is no round, and the rounds are the highest number, so one label counts the rounds before it",
                  counted == (0, 2, 3), counted))
    counted = (review_rounds(["review-round-12", "review-round-3"]), review_rounds(["review-round-0", "review-round-x", "review-round-7b", "review-rounds-4"]))
    cases.append(("rounds: the numbers are compared as numbers, and a label that only looks like one counts nothing",
                  counted == (12, 0), counted))
    counted = review_rounds(["Review-Round-5", "REVIEW-ROUND-2"])
    cases.append(("rounds: a label in another case is the same label on the forge, so it counts", counted == 5, counted))
    cases.append(("rounds: the cap is one round, and its labels carry the names the tools read",
                  (ROUND_CAP, ROUND_LABEL, LEFTOVERS_LABEL) == (1, "review-round-", "review-leftovers"), (ROUND_CAP, ROUND_LABEL, LEFTOVERS_LABEL)))
    with scratch("kit-scratch-") as path:
        there = os.path.isdir(path)
    cases.append(("scratch: the directory is there inside the block and gone after it", there and not os.path.exists(path), path))
    try:
        with scratch("kit-scratch-") as raised:
            raise ValueError("inside")
    except ValueError as e:
        escaped = e
    cases.append(("scratch: a block that raises has its directory removed too, and the exception goes on",
                  isinstance(escaped, ValueError) and not os.path.exists(raised), raised))
    real_rmtree, warned, raised = shutil.rmtree, io.StringIO(), None
    try:
        shutil.rmtree = lambda path, ignore_errors=False, **kw: None  # a removal that does nothing: the directory stays
        with contextlib.redirect_stderr(warned), scratch("kit-scratch-") as kept:
            pass
    except Exception as e:  # the block must end quietly: a removal that failed is said, never raised
        raised = e
    finally:
        shutil.rmtree = real_rmtree
    stayed = os.path.isdir(kept)
    real_rmtree(kept, ignore_errors=True)
    handled, probe = None, tempfile.mkdtemp(prefix="kit-scratch-")  # a directory that exists, as the walk names one
    try:
        writable_then_retry(os.open, probe, PermissionError("cannot open"))
    except Exception as e:  # the handler must raise nothing, whatever the walk called it for
        handled = e
    finally:
        os.rmdir(probe)
    cases.append(("scratch: the retry handler leaves a call that is no removal alone (os.open, for a directory the walk cannot open), and raises nothing",
                  handled is None, repr(handled)))
    locked = tempfile.mkdtemp(prefix="kit-scratch-")
    stored = os.path.join(locked, "object")
    with open(stored, "w", encoding="utf-8") as f:
        f.write("x")
    os.chmod(stored, 0o400)  # read-only, as git stores its objects
    retried = None
    try:
        writable_then_retry(os.unlink, stored, PermissionError("read-only"))
    except Exception as e:
        retried = e
    removed = not os.path.exists(stored)
    if not removed:  # under a mutation: leave nothing behind
        os.chmod(stored, 0o600)
        os.unlink(stored)
    os.rmdir(locked)
    cases.append(("scratch: the retry handler makes a read-only file writable and removes it, as git stores its objects, and raises nothing",
                  removed and retried is None, (removed, repr(retried))))
    cases.append(("scratch: a removal that fails is said on stderr with the path, and nothing is raised",
                  stayed and f"WARNING: could not remove {kept}" in warned.getvalue() and raised is None, (warned.getvalue(), repr(raised))))
    return report(cases)


if __name__ == "__main__":
    if "--self-test" in sys.argv:
        sys.exit(self_test())
    sys.exit("usage: kit.py --self-test")
